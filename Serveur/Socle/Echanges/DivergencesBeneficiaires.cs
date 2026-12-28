using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES DIVERGENCES SIGNALÉES AU PORTAIL DES BÉNÉFICIAIRES EFFECTIFS (EDI BE_DIVERGENCE de RIG v2, BeDivergenceEdiEntrant.cs ; lot 15 du plan-9ec7f16d, 24/12/2026).
/// Le zip que RIG v2 fait d'un signalement (« BEDIV_3801_1234.zip » : divergence_be.json, le message complet, les pièces « pj_… ») devient un flux. L'intégration ouvre l'affaire, la demande
/// DBEN qualifiée et l'action du dossier, puis écrit la divergence, son point contesté, ce que le contrôle automatique en dit et ses pièces, dont la synthèse.
/// Une absence de bénéficiaire déjà signalée sur un dossier sans déclaration est acceptée d'office, comme dans RIG v2.
///
/// Lire le portail et lui répondre : DivergencesPortail.cs. Décider d'un signalement (accepter, refuser) : EcransGeneres/DecisionsSignalementV2.cs. La déclaration DIBE d'Infogreffe
/// (codes 7 et 9 du rapport) : DeclarationsDibe.cs. RESTE, nommé : la version 1 du portail, que RIG v2 envoyait au greffe par courriel. Éteint par défaut : <see cref="CleGreffes"/>.
/// </summary>
public static class DivergencesBeneficiaires
{
    public const string Code = "BE_DIVERGENCE", CleGreffes = "Echanges:DivergencesBeneficiaires:Greffes";
    internal const string DejaRecu = "Signalement déjà reçu.", Message = "divergence_be.json", Complet = "divergence_be_json_complet.json", Technique = "XML-TECHNIQUE", Justificatif = "PJ";
    internal const string Absence = "BE_DIV_ABS";
    private const string BaseGed = "BE_DIVERGENCE";

    public static IEnumerable<string> Attente(string dossier, string greffe)
        => Directory.Exists(Path.Combine(dossier, Code)) ? Directory.EnumerateFiles(Path.Combine(dossier, Code), $"BEDIV_{greffe}_*.zip").Order(StringComparer.OrdinalIgnoreCase) : [];

    public static Task<bool> EnAttenteAsync(SqlConnection cn, string greffe, CancellationToken ct) => FluxEntrants.FluxAIntegrerAsync(cn, Code, greffe, ct);

    // ------------------------------------------------------------------------------------------------ LE MESSAGE (BeDivergences.Json.cs, Reporting)

    internal sealed record Signalement(string Id, string Emetteur, string SirenEmetteur, string CourrielEmetteur, string Siren, string Denomination, string Nature, string CodeNature, string Description, string CreeLe, string Nom,
        string Prenoms, string Version, int Pieces, int Avertissements, int Historiques)
    {
        public bool SansBeneficiaire => string.IsNullOrWhiteSpace(Nom) && string.IsNullOrWhiteSpace(Prenoms);
        public string Beneficiaire => string.Join(" ", new[] { Nom.Trim(), Prenoms.Trim() }.Where(x => x.Length > 0));

        public ParametresV2 References()
        {
            var nomme = (Prenoms.Replace("Non defini", "") + " " + Nom.Replace("Non defini", "")).Trim();
            return new ParametresV2().Fixer("NumSignalement", Id).Fixer("Siren", Siren).Fixer("Beneficiaire", nomme.Length == 0 ? "???" : nomme).Fixer("Natures", CodeNature).Fixer("Emetteur", $"{Emetteur} ({SirenEmetteur})")
                .Fixer("Version", Version).Fixer("NbPjs", N(Pieces)).Fixer("NbWarings", N(Avertissements)).Fixer("NbHistories", N(Historiques));
        }
    }

    private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    internal static Signalement Lire(byte[] json)
    {
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(json).TrimStart('\uFEFF'));
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Le signalement n'est pas un message du portail.");
        // RIG v2 passe le message par un XML, qui ne garde que « \n » comme retour à la ligne.
        string T(string champ) => r.TryGetProperty(champ, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? v.ToString().Replace("\r\n", "\n").Replace('\r', '\n') : "";
        int Nombre(string champ) => r.TryGetProperty(champ, out var v) && v.ValueKind == JsonValueKind.Array ? v.GetArrayLength() : 0;
        if (T("id").Length == 0) throw new InvalidDataException("Le signalement n'a pas de numéro.");
        return new(T("id"), T("transmitter"), T("transmitterSiren"), T("transmitterEmail"), T("siren"), T("denomination"), T("nature"), T("codeNature"), T("description"), T("createdAt"), T("beneficiaryName"),
            T("beneficiaryFirstname"), T("version") is { Length: > 0 } v2 ? v2 : "1.0", Nombre("documents"), Nombre("warnings"), Nombre("reportingHistories"));
    }

    // ------------------------------------------------------------------------------------------------ RECEVOIR

    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] zip, string? origine, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) 1 FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @c AND Nom = @n AND Etat IN (1, 2)", commune, tx))
        {
            deja.Parameters.AddWithValue("@c", Code);
            deja.Parameters.AddWithValue("@n", nom);
            if (await deja.ExecuteScalarAsync(ct) is not null) return new(nom, null, 0, DejaRecu);
        }
        var id = await FluxEntrants.InscrireFichierAsync(commune, tx, Code, nom, "ZIP", zip, EtatsFichierEntrant.Recu, DateTime.Now, origine, null, null, ct);
        await tx.SaveAsync("flux", ct);
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            var message = InpiFormalites.Extraire(archive, Message);
            var s = Lire(message);
            if (nom != $"BEDIV_{greffe}_{s.Id}.zip") throw new InvalidDataException("Le nom du fichier ne dit pas ce greffe et ce signalement.");
            // Les contrôles que RIG v2 fait avant d'accepter le signalement du portail (_CreateZipFile).
            if (s.Version != "1.0" && s.Siren.Trim().Length == 0) throw new InvalidDataException("Le siren de la société concernée par le signalement de divergence BE n'est pas renseigné.");
            if (s.Version != "1.0" && s.Emetteur.Trim().Length == 0) throw new InvalidDataException("L'émetteur du signalement de divergence BE n'est pas renseigné.");
            if (s.CodeNature.Trim().Length == 0) throw new InvalidDataException("Le bénéficiaire effectif concerné par le signalement de divergence BE n'a aucune nature renseignée.");
            var justificatifs = archive.Entries.Where(e => e.FullName.StartsWith("pj_", StringComparison.Ordinal)).ToList();
            foreach (var e in justificatifs)
                if (Path.GetExtension(e.Name).ToUpperInvariant() is not (".PDF" or ".PNG" or ".JPG" or ".JPEG")) throw new InvalidDataException("L'extension d'une pièce est invalide : PDF, PNG ou JPG attendus.");
            if (justificatifs.Count != s.Pieces) throw new InvalidDataException($"{s.Pieces} pièce(s) annoncée(s), {justificatifs.Count} dans le fichier.");
            var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, id, Code, greffe, "TXT", message, null, FluxEntrants.Couper(s.References().ToString(), FluxEntrants.LongueurReference), DateTime.Now, ct);
            await FluxEntrants.AjouterPieceAsync(commune, tx, flux, Message, "TXT", Technique, message, DateTime.Now, ct);
            if (archive.GetEntry(Complet) is not null) await FluxEntrants.AjouterPieceAsync(commune, tx, flux, Complet, "TXT", "", InpiFormalites.Extraire(archive, Complet), DateTime.Now, ct);
            foreach (var e in justificatifs)
                await FluxEntrants.AjouterPieceAsync(commune, tx, flux, e.Name[3..], Path.GetExtension(e.Name).ToUpperInvariant() switch { ".PNG" => "PNG", ".PDF" => "PDF", _ => "JPG" }, Justificatif, InpiFormalites.Extraire(archive, e.FullName), DateTime.Now, ct);
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.Traite, null, DateTime.Now, message, "divergence_be.txt", ct);
            await tx.CommitAsync(ct);
            return new(nom, id, 1, null);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException)
        {
            await tx.RollbackAsync("flux", CancellationToken.None);
            var motif = e is InvalidDataException ? e.Message : "Message JSON illisible.";
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.ErreurTraitement, motif, DateTime.Now, null, null, ct);
            await tx.CommitAsync(ct);
            return new(nom, null, 0, motif);
        }
    }

    // ------------------------------------------------------------------------------------------------ INTÉGRER

    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection greffe, string codeGreffe, DistributeurNumeros numeros, CancellationToken ct, Func<DateTime>? maintenant = null,
        DeclarationsDibe? declarations = null)
    {
        var erreurs = new List<string>();
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, Code, codeGreffe, ct))
        {
            var le = (maintenant ?? (() => DateTime.Now))();
            var (id, reference, erreur) = ((int?)null, flux.Reference, (string?)null);
            await using var tx = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
            var g = new GesteEnCours(greffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), le, numeros);
            try
            {
                DateTime recuLe;
                await using (var cmd = new SqlCommand("SELECT CreeLe FROM edi.FluxEntrant WHERE Id = @f", commune))
                {
                    cmd.Parameters.AddWithValue("@f", flux.Id);
                    recuLe = (DateTime)(await cmd.ExecuteScalarAsync(ct))!;
                }
                (id, reference) = await CreerAsync(g, flux, recuLe, declarations, m => erreurs.Add($"Divergence d'un bénéficiaire effectif, flux {flux.Id} : {m}"), ct);
                await tx.CommitAsync(ct);
            }
            catch (Exception e) when (e is SqlException or InvalidDataException or InvalidOperationException or JsonException)
            {
                if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
                erreur = e is SqlException sql ? $"Écriture de la divergence impossible (SQL {sql.Number})." : e is JsonException ? "Message JSON illisible." : e.Message;
                erreurs.Add($"Divergence d'un bénéficiaire effectif, flux {flux.Id} : {erreur}");
            }
            await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, id, reference, erreur, le, ct);
        }
        return erreurs;
    }

    /// <summary><paramref name="AvecDeclaration"/> : HasDeclarationBe ; <paramref name="EstDibe"/> : IsDibe, une déclaration est déposée mais le greffe n'en a aucun bénéficiaire.</summary>
    internal sealed record Dossier(int Id, string TypeRcs, string NumeroGestion, string Societe, bool AvecDeclaration, bool EstDibe, string Siren);

    /// <summary>_IntegrerRigDivergenceBeV2.</summary>
    private static async Task<(int Id, string? Reference)> CreerAsync(GesteEnCours g, FluxEntrantAIntegrer flux, DateTime recuLe, DeclarationsDibe? declarations, Action<string> dire, CancellationToken ct)
    {
        var s = Lire(flux.Flux!);
        if (s.Version != "2.0") throw new InvalidDataException(s.Version == "1.0" ? "Signalement à l'ancienne version du portail (1.0) : à traiter à la main, RIG v2 l'envoyait au greffe par courriel."
            : $"La version {s.Version} de la divergence ne correspond pas à une version reconnue.");
        if (s.Siren.Trim().Length == 0) throw new InvalidDataException("Le siren du dossier concerné par le signalement de divergence n'est pas renseigné.");
        await using (var r = await g.LireAsync("SELECT TOP (1) DIVDMT_ID_DIVDMT, DIVDMT_ID_DIVER, DIVDMT_DATE_RECEP FROM v2.DIVERGENCE_DEMAT WITH (UPDLOCK, HOLDLOCK) WHERE DIVDMT_NUM_DIV = @n", ct, new SqlParameter("@n", s.Id)))
            if (await r.ReadAsync(ct))
            {
                // Écrite par ce même flux avant une coupure : il ne reste qu'à le dire intégré.
                if (!r.IsDBNull(2) && Math.Abs((r.GetDateTime(2) - recuLe).TotalSeconds) < 1) return (r.GetInt32(1), flux.Reference);
                throw new InvalidDataException($"Il existe déjà une démat de signalement de divergence avec le numéro de signalement {s.Id}. Id démat : {r.GetInt32(0)}");
            }
        var d = await DossierAsync(g, s.Siren, ct) ?? throw new InvalidDataException($"Aucun dossier vivant portant le siren {s.Siren} n'a pu être trouvé");
        var (type, synonyme) = await NatureAsync(g, s, ct);
        var complet = flux.Piece(Complet)?.Contenu is { Length: > 0 } c ? Encoding.UTF8.GetString(c).TrimStart('\uFEFF') : "";
        if (complet.Trim().Length == 0) throw new InvalidDataException("La création de la démat du signalement de divergence a échoué car le json complet est absent des pièces jointes du flux ou est vide");

        // L'affaire, la demande DBEN et l'action du dossier (_CreateDemande).
        var (demande, refus) = await CreationV2.CreerDemandeAsync(g, "DBEN", CreationV2.EtatQualifiee, ct);
        if (demande is null) throw new InvalidOperationException(refus);
        var (_, motif) = await CreationV2.EnregistrerDemandeAsync(g, demande.Id, "DBEN", CreationV2.EtatQualifiee, ct, modeArrivee: "EDI");
        if (motif is not null) throw new InvalidOperationException(motif);
        var action = await g.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?> { ["IdDossier"] = d.Id, ["DateArrivee"] = g.Maintenant, ["CodeProcessus"] = "DBEN", ["EtatAction"] = "1" }, ct);
        await g.InsererAsync("rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            { ["IdAction"] = action, ["Ordre"] = 1, ["TypeEvenement"] = "DBEN", ["DateEffet"] = g.Maintenant.Date, ["Texte"] = "Création d'un signalement de divergences" }, ct);

        var divergence = await g.InsererAsync("rcs.Divergence", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = d.Id, ["IdAction"] = action, ["IdDemande"] = demande.Id, ["Demandeur"] = FluxEntrants.Couper(s.Emetteur, 50), ["SirenDemandeur"] = s.SirenEmetteur, ["CourrielDemandeur"] = s.CourrielEmetteur,
            ["Description"] = s.Description, ["Statut"] = -1, ["Origine"] = "Signalement", ["Emetteur"] = "Infogreffe", ["EtatAvancement"] = "Enregistre", ["CreeLe"] = g.Maintenant, ["ModifieLe"] = g.Maintenant,
        }, ct);
        var beneficiaire = string.IsNullOrWhiteSpace(s.Nom) || string.IsNullOrWhiteSpace(s.Prenoms) ? null : await BeneficiaireAsync(g, d, s.Nom, s.Prenoms, ct);
        var signale = new ParametresV2().Fixer("Nom", s.Nom).Fixer("Prenoms", s.Prenoms).Fixer("IsTrouve", beneficiaire is null ? "0" : "1").Fixer("IsTous", s.SansBeneficiaire ? "1" : "0").ToString();
        var rattache = type == Absence ? null : beneficiaire;
        var detail = await g.InsererAsync("rcs.DivergenceDetail", "Id", new Dictionary<string, object?>
            { ["IdDivergence"] = divergence, ["TypeDivergence"] = type, ["IdBeneficiaireEffectif"] = rattache, ["NomSignale"] = FluxEntrants.Couper(signale, 200) }, ct);
        await g.InsererAsync("v2.DIVERGENCE_DEMAT", "DIVDMT_ID_DIVDMT", new Dictionary<string, object?>
            { ["DIVDMT_ID_DIVER"] = divergence, ["DIVDMT_NUM_DIV"] = s.Id, ["DIVDMT_JSON"] = complet, ["DIVDMT_DATE_CREATION"] = g.Maintenant, ["DIVDMT_DATE_RECEP"] = recuLe }, ct);

        // Une déclaration DIBE injoignable ne retient pas le signalement, comme dans RIG v2, qui n'en dit rien ; la V3 le dit au journal.
        var declare = false;
        if (declarations is not null && d.EstDibe && beneficiaire is null && !string.IsNullOrWhiteSpace(s.Nom) && !string.IsNullOrWhiteSpace(s.Prenoms))
            try { declare = await declarations.DeclareAsync(d.Siren, s.Nom, s.Prenoms, ct); }
            catch (InpiInjoignable e) { dire($"signalement {s.Id} reçu sans le contrôle de la déclaration DIBE. {e.Message}"); }
        var rapport = await RapportAsync(g, d, s, divergence, type, synonyme, beneficiaire, rattache, declare, ct);
        foreach (var (genre, code, texte) in rapport)
            await g.InsererAsync("rcs.DivergenceRapport", "Id", new Dictionary<string, object?>
                { ["IdDivergenceDetail"] = detail, ["TypeRapport"] = genre, ["CodeRapport"] = code, ["Description"] = texte.Length >= 4096 ? texte[..4090] + "\r\n..." : texte }, ct);
        var acceptee = rapport.Any(l => l.Code == 6);
        if (acceptee)
            await g.EcrireAsync("UPDATE rcs.Divergence SET EtatAvancement = 'Accepte', Statut = 2, MotifDivergence = 'DPABSBE', EtatTraitement = 'AEnvoyer' WHERE Id = @d", ct, new SqlParameter("@d", divergence));

        var nom = NomDemande(d.Societe, s.Id, s.Emetteur, s.SirenEmetteur);
        await g.EcrireAsync("""
            DECLARE @idAgent int = (SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id);
            UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = 'Signalement de divergence BE Demat', AFFRE_ID_UTLST_CREATION = @idAgent WHERE AFFRE_ID_AFFRE = @affaire;
            UPDATE rcs.Demande SET Nom = LEFT(@nom, 255), NumeroIndicatif = LEFT(@numero, 14), EstArriveeSaisie = 1, EstEnCours = 0, Etat = @etat,
                IdCompte = (SELECT TOP (1) Id FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id),
                NomAgent = ISNULL((SELECT TOP (1) Nom FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id), @agent) WHERE Id = @id;
            """, ct, new SqlParameter("@agent", DematComptesAnnuels.AgentEdi), new SqlParameter("@affaire", demande.IdAffaire), new SqlParameter("@nom", nom), new SqlParameter("@numero", d.NumeroGestion),
            new SqlParameter("@etat", acceptee ? "V" : CreationV2.EtatQualifiee), new SqlParameter("@id", demande.Id));
        await DemandesRcs.LierAsync(g, demande.Id, ct, ("IdDossier", d.Id), ("IdAction", action)); // la divergence dit elle-meme sa demande (rcs.Divergence.IdDemande)

        if (acceptee) await CreationV2.DaterValidationAsync(g, demande.Id, ct);

        // Les pièces : la synthèse en premier, puis les justificatifs, tous en PDF.
        var pieces = flux.Pieces.Where(p => p.Reference == Justificatif).Select(p => (Nom: Path.GetFileNameWithoutExtension(p.Nom) + ".pdf", Type: "Justif", Pdf: EnPdf(p)))
            .Prepend((Nom: $"Synthese_Signalement_Divergence_Be_{s.Id}.pdf", Type: "Synthese", Pdf: Synthetiser(s, rapport)));
        var ordre = 0;
        foreach (var p in pieces)
        {
            var guid = await NotificationsReponses.RangerAsync(g, p.Nom, "pdf", p.Pdf, ct, BaseGed);
            await g.InsererAsync("doc.Piece", "Id", new Dictionary<string, object?>
            {
                ["IdDivergence"] = divergence, ["Ordre"] = ++ordre, ["TypePiece"] = p.Type, ["NomFichier"] = FluxEntrants.Couper(p.Nom, 128), ["GuidDocument"] = guid, ["NombrePages"] = Plieuse.VerifierPdf(p.Pdf),
                ["Taille"] = p.Pdf.Length, ["EstDematerialisee"] = true, ["CreeLe"] = g.Maintenant,
            }, ct);
        }
        return (divergence, FluxEntrants.Couper(new ParametresV2(flux.Reference).Fixer("Demande", demande.Numero).Fixer("Dossier", d.NumeroGestion).Fixer("Deno", d.Societe).ToString(), FluxEntrants.LongueurReference));
    }

    /// <summary>Divergence.BuildNomDemande.</summary>
    internal static string NomDemande(string societe, string numero, string demandeur, string siren) => $"{societe} - Signalement n° {numero} ({demandeur}{(string.IsNullOrWhiteSpace(siren) ? "" : " " + siren)})";

    /// <summary>Le point qu'un signalement reçu conteste, contrôlé aujourd'hui. <paramref name="Retrouve"/> : le bénéficiaire qu'il nomme, déclaré au dossier depuis ; <paramref name="Erreur"/> : ce qui empêche de l'accepter.</summary>
    internal sealed record PointConteste(int Detail, bool Absence, int? Rattache, int? Retrouve, string? Erreur, bool AvecDeclaration);

    /// <summary>
    /// Divergence.CheckDetail rejoué au moment de la décision : le dossier a pu changer depuis la réception. L'avis d'Infogreffe (code 7) est celui de la réception : le redemander à chaque lecture ferait dépendre
    /// l'écran d'un service extérieur. Null : la divergence n'a pas de point contesté.
    /// </summary>
    internal static async Task<PointConteste?> ControlerAsync(GesteEnCours g, int divergence, CancellationToken ct)
    {
        int detail, dossier;
        int? rattache;
        string type, synonyme;
        ParametresV2 signale;
        string? dibe;
        await using (var r = await g.LireAsync("""
            SELECT TOP (1) t.Id, v.IdDossier, t.IdBeneficiaireEffectif, t.TypeDivergence, ISNULL(n.LibelleAbrege, ''), ISNULL(t.NomSignale, ''), (SELECT TOP (1) x.Description FROM rcs.DivergenceRapport x WHERE x.IdDivergenceDetail = t.Id AND x.CodeRapport = 7)
            FROM rcs.Divergence v JOIN rcs.DivergenceDetail t ON t.IdDivergence = v.Id LEFT JOIN rcs.TypeDivergence n ON n.Code = t.TypeDivergence WHERE v.Id = @d ORDER BY t.Id
            """, ct, new SqlParameter("@d", divergence)))
        {
            if (!await r.ReadAsync(ct)) return null;
            (detail, dossier, rattache, type, synonyme, signale, dibe) = (r.GetInt32(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2), r.GetString(3).Trim(), r.GetString(4), new ParametresV2(r.GetString(5)), r.IsDBNull(6) ? null : r.GetString(6));
        }
        if (await DossierAsync(g, "d.Id = @v", dossier, ct) is not { } d) return null;
        var s = new Signalement("", "", "", "", d.Siren, "", "", "", "", "", signale.Lire("Nom") ?? "", signale.Lire("Prenoms") ?? "", "2.0", 0, 0, 0);
        var nomme = string.IsNullOrWhiteSpace(s.Nom) || string.IsNullOrWhiteSpace(s.Prenoms) ? null : await BeneficiaireAsync(g, d, s.Nom, s.Prenoms, ct);
        var absence = type == Absence;
        var retrouve = absence || rattache is not null ? null : nomme;
        var erreur = Erreurs(d, s, type, synonyme, nomme, rattache ?? retrouve, false).Where(l => l.Genre == "Erreur").Select(l => l.Texte).FirstOrDefault();
        return new(detail, absence, rattache, retrouve, retrouve is not null ? null : erreur ?? (absence && nomme is null ? dibe : null), d.AvecDeclaration);
    }

    /// <summary>Les bénéficiaires présents de ces dossiers, comme l'écran de décision les nomme ; deux homonymes nés le même jour se distinguent par leur numéro.</summary>
    internal static async Task<List<(int Dossier, int Id, string Libelle)>> PresentsAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> dossiers, CancellationToken ct)
    {
        var lus = new List<(int Dossier, int Id, string Libelle)>();
        if (dossiers.Count == 0) return lus;
        await using (var cmd = new SqlCommand("""
            SELECT b.IdDossier, b.Id, ISNULL(RTRIM(b.Patronyme), ''), ISNULL(RTRIM(b.Prenoms), ''), b.DateNaissance FROM rcs.BeneficiaireNomme b JOIN OPENJSON(@ids) j ON CONVERT(int, j.value) = b.IdDossier
            WHERE b.EstSupprime = 0 ORDER BY b.IdDossier, b.Patronyme, b.Prenoms, b.Id
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@ids", JsonSerializer.Serialize(dossiers.Distinct()));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lus.Add((r.GetInt32(0), r.GetInt32(1), DecisionsSignalementV2.Nommer(r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetDateTime(4))));
        }
        var doubles = lus.GroupBy(b => (b.Dossier, b.Libelle)).Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet();
        return [.. lus.Select(b => doubles.Contains((b.Dossier, b.Libelle)) ? (b.Dossier, b.Id, $"{b.Libelle}, n° {N(b.Id)}") : b)];
    }

    /// <summary>GetDossierRCSLastByNumSiren : le dossier vivant d'abord, puis le plus récent ; et si une déclaration de bénéficiaires y est (HasDeclarationBe : un bénéficiaire présent, ou un acte « BEN » déposé).</summary>
    private static Task<Dossier?> DossierAsync(GesteEnCours g, string siren, CancellationToken ct) => DossierAsync(g, "d.Siren = @v AND d.TypeRcs <> 'AC'", siren, ct);

    private static async Task<Dossier?> DossierAsync(GesteEnCours g, string lequel, object valeur, CancellationToken ct)
    {
        const string present = "EXISTS (SELECT 1 FROM rcs.BeneficiaireEffectif b WHERE b.IdDossier = d.Id AND b.EstSupprime = 0)",
            depose = "EXISTS (SELECT 1 FROM rcs.Action a JOIN rcs.Depot x ON x.Id = a.IdDepot JOIN rcs.ActeDepose y ON y.IdDepot = x.Id WHERE a.IdDossier = d.Id AND x.CategorieDepot NOT IN ('B', 'K') AND (x.CategorieDepot = 'N' OR y.TypeActe = 'BEN'))";
        await using var r = await g.LireAsync($"""
            SELECT TOP (1) d.Id, d.TypeRcs, d.NumeroGestion, COALESCE(m.Denomination, CONCAT(COALESCE(NULLIF(p.NomUsage, ''), p.Patronyme), ' ', COALESCE(NULLIF(p.Prenom, ''), p.Prenoms)), ''),
                CASE WHEN (d.TypeRcs = 'AC' OR SUBSTRING(d.TypeRcs, 2, 1) = '1') AND {present} OR {depose} THEN 1 ELSE 0 END,
                CASE WHEN {depose} AND NOT ((d.TypeRcs = 'AC' OR SUBSTRING(d.TypeRcs, 2, 1) = '1') AND {present}) THEN 1 ELSE 0 END, ISNULL(d.Siren, '')
            FROM rcs.Dossier d LEFT JOIN rcs.InscritMoral m ON m.IdDossier = d.Id LEFT JOIN rcs.InscritPhysique p ON p.IdDossier = d.Id
            WHERE {lequel} ORDER BY CASE WHEN d.DateRadiation IS NULL THEN 1 ELSE 2 END, d.DateImmatriculation DESC
            """, ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct) ? new(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3).Trim(), r.GetInt32(4) == 1, r.GetInt32(5) == 1, r.GetString(6).Trim()) : null;
    }

    private static async Task<(string Type, string Synonyme)> NatureAsync(GesteEnCours g, Signalement s, CancellationToken ct)
    {
        var trouvees = new List<(string, string)>();
        var code = int.TryParse(s.CodeNature, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
        await using (var r = await g.LireAsync("SELECT Code, ISNULL(LibelleAbrege, '') FROM rcs.TypeDivergence WHERE ISNULL(CodeInfogreffe, 0) = @n ORDER BY Ordre", ct, new SqlParameter("@n", code)))
            while (await r.ReadAsync(ct)) trouvees.Add((r.GetString(0), r.GetString(1)));
        return trouvees.Count == 1 ? trouvees[0] : throw new InvalidDataException(trouvees.Count == 0
            ? $"Il a été signalé une nature de divergence inconnue pour le bénéficiaire {(s.SansBeneficiaire ? "sans identification" : s.Beneficiaire)} : {s.Nature} (code {s.CodeNature}). À ajouter à la liste des types de divergence."
            : $"{trouvees.Count} types de divergence ont le code {s.CodeNature} d'Infogreffe : la liste est à corriger.");
    }

    /// <summary>_IsSameBe : les noms comparés sans accents ni ponctuation (AmiString.NoAccentPourCompareSql), le nom signalé contre le nom de naissance ou d'usage.</summary>
    private static async Task<int?> BeneficiaireAsync(GesteEnCours g, Dossier d, string nomSignale, string prenomsSignales, CancellationToken ct)
    {
        if (d.TypeRcs != "AC" && (d.TypeRcs.Length < 2 || d.TypeRcs[1] != '1')) return null;
        await using var r = await g.LireAsync("SELECT Id, Patronyme, NomUsage, Prenoms FROM rcs.BeneficiaireNomme WHERE IdDossier = @d AND EstSupprime = 0 ORDER BY Id", ct, new SqlParameter("@d", d.Id));
        var (nom, prenoms) = (Comparable(nomSignale), Comparable(prenomsSignales));
        while (await r.ReadAsync(ct))
        {
            string C(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
            if (MemePersonne(C(1), C(2), C(3), nom, prenoms)) return r.GetInt32(0);
        }
        return null;
    }

    /// <summary>_IsSameBe : la personne déclarée (nom de naissance, nom d'usage, prénoms) est celle du signalement ; <paramref name="nom"/> et <paramref name="prenoms"/> déjà comparables.</summary>
    internal static bool MemePersonne(string patronyme, string nomUsage, string prenomsDeclares, string nom, string prenoms)
        => !string.IsNullOrWhiteSpace(prenoms) && prenoms == Comparable(prenomsDeclares) && !string.IsNullOrWhiteSpace(nom) && (nom == Comparable(patronyme) || nom == Comparable(nomUsage));

    internal static string Comparable(string texte)
    {
        var sb = new StringBuilder();
        foreach (var c in texte)
        {
            if (c is 'œ' or 'Œ') { sb.Append(c == 'Œ' ? "oe" : " "); continue; }
            var lettre = c switch { 'ð' => 'o', 'Ð' => 'd', 'Æ' or 'æ' => 'a', 'Ø' => 'o', 'ø' => ' ', _ => c < 256 ? c.ToString().Normalize(NormalizationForm.FormD)[0] : ' ' };
            sb.Append(char.IsAsciiLetterOrDigit(lettre) ? char.ToLowerInvariant(lettre) : c == '_' ? '_' : ' ');
        }
        return sb.ToString();
    }

    private sealed record Autre(int Id, DateTime CreeLe, string Texte, bool Attend);

    /// <summary>DetailDivergence.CheckDetail et GetMessageFromCodeLigneRapport : ce que le contrôle automatique dit du signalement. <paramref name="declare"/> : la déclaration DIBE d'Infogreffe nomme ce bénéficiaire (codes 7 et 9).</summary>
    private static async Task<List<(string Genre, int Code, string Texte)>> RapportAsync(GesteEnCours g, Dossier d, Signalement s, int divergence, string type, string synonyme, int? beneficiaire, int? rattache, bool declare, CancellationToken ct)
    {
        var lignes = Erreurs(d, s, type, synonyme, beneficiaire, rattache, declare);
        var identiques = await IdentiquesAsync(g, d.Id, divergence, type, rattache, s, ct);
        if (identiques.Count == 0) return lignes;
        var (pluriel, ont) = (identiques.Count > 1 ? "s" : "", identiques.Count > 1 ? "ont" : "a");
        lignes.Add(("Avertissement", 5, $"{N(identiques.Count)} divergence{pluriel} portant sur \"{synonyme}\"{(type == Absence ? "" : $" pour le bénéficiaire effectif \"{s.Beneficiaire}\"")} {ont} déjà été signalée{pluriel} pour ce dossier :"
            + string.Concat(identiques.OrderByDescending(a => a.CreeLe).ThenByDescending(a => a.Id).Select(a => "\r\n- " + a.Texte))));
        if (type == Absence && !d.AvecDeclaration && identiques.Any(a => a.Attend))
            lignes.Add(("Information", 6, $"Le signalement a été automatiquement accepté car il indique une divergence portant sur \"{synonyme}\" pour un dossier pour lequel :\r\n- il n'y a pas de déclaration de bénéficiaire effectif\r\n- cette divergence a déjà été signalée et est en attente de la société."));
        return lignes;
    }

    /// <summary>Le contrôle du point contesté lui-même, sans les signalements identiques.</summary>
    private static List<(string Genre, int Code, string Texte)> Erreurs(Dossier d, Signalement s, string type, string synonyme, int? beneficiaire, int? rattache, bool declare)
    {
        var lignes = new List<(string Genre, int Code, string Texte)>();
        void Erreur(int code, string texte) => lignes.Add(("Erreur", code, texte.Replace("\n", "\r\n")));
        var partiel = string.IsNullOrWhiteSpace(s.Nom) || string.IsNullOrWhiteSpace(s.Prenoms);
        if (type == Absence)
        {
            if (s.SansBeneficiaire)
            {
                if (d.AvecDeclaration) Erreur(8, $"Le signalement indique une divergence portant sur \"{synonyme}\" de tous les bénéficiaires effectifs.\nCependant une déclaration de bénéficiaire effectif a été trouvé pour ce dossier.");
            }
            else if (beneficiaire is not null)
                Erreur(4, $"Le signalement indique une divergence portant sur \"{synonyme}\" pour le bénéficiaire effectif \"{s.Beneficiaire}\".\nCependant un bénéficiaire portant la même identification a été trouvé sur le dossier.");
            else if (declare)
                Erreur(7, $"Le signalement indique une divergence portant sur \"{synonyme}\" pour le bénéficiaire effectif \"{s.Beneficiaire}\".\nCependant ce bénéficiaire a été trouvé dans les données DIBE d'Infogreffe.");
        }
        else if (rattache is null)
        {
            if (s.SansBeneficiaire) Erreur(1, $"Le signalement n'indique pas l'identification du bénéficiaire effectif.\nCependant il indique une divergence propre à un bénéficiaire et portant sur \"{synonyme}\"");
            else if (partiel)
                Erreur(2, $"Le signalement indique une identification partielle du bénéficiaire effectif \"{s.Beneficiaire}\" ({(string.IsNullOrWhiteSpace(s.Prenoms) ? "prénoms manquants" : "nom manquant")}).\nCependant il indique une divergence portant sur \"{synonyme}\"");
            else
            {
                Erreur(3, $"Le signalement indique une divergence portant sur \"{synonyme}\" pour le bénéficiaire effectif \"{s.Beneficiaire}\".\nCependant ce bénéficiaire n'a pas pu être trouvé sur le dossier.");
                if (declare) lignes.Add(("Avertissement", 9, $"Le bénéficiaire effectif \"{s.Beneficiaire}\" n'a pas pu être trouvé sur le dossier .\r\nCependant ce bénéficiaire a été trouvé dans les données DIBE d'Infogreffe."));
            }
        }

        return lignes;
    }

    /// <summary>LesDetailsDivergenceIdentique : la même nature, sur le même bénéficiaire (ou le même nom signalé), déjà signalée sur le dossier ; chacune décrite par Divergence.Description.</summary>
    private static async Task<List<Autre>> IdentiquesAsync(GesteEnCours g, int dossier, int divergence, string type, int? rattache, Signalement s, CancellationToken ct)
    {
        var autres = new List<Autre>();
        await using var r = await g.LireAsync("""
            SELECT x.CreeLe, ISNULL(x.Demandeur, ''), ISNULL(x.SirenDemandeur, ''), x.Statut, ISNULL(x.EtatAvancement, ''), t.IdBeneficiaireEffectif, ISNULL(t.NomSignale, ''),
                (SELECT TOP (1) m.DIVDMT_NUM_DIV FROM v2.DIVERGENCE_DEMAT m WHERE m.DIVDMT_ID_DIVER = x.Id), x.Id
            FROM rcs.Divergence x JOIN rcs.DivergenceDetail t ON t.IdDivergence = x.Id WHERE x.IdDossier = @d AND x.Id <> @s AND t.TypeDivergence = @t ORDER BY x.Id, t.Id
            """, ct, new SqlParameter("@d", dossier), new SqlParameter("@s", divergence), new SqlParameter("@t", type));
        while (await r.ReadAsync(ct))
        {
            if ((r.IsDBNull(5) ? null : (int?)r.GetInt32(5)) != rattache) continue;
            var signale = new ParametresV2(r.GetString(6));
            if (type != Absence && rattache is null && !(string.Equals(signale.Lire("Nom") ?? "", s.Nom, StringComparison.OrdinalIgnoreCase) && string.Equals(signale.Lire("Prenoms") ?? "", s.Prenoms, StringComparison.OrdinalIgnoreCase))) continue;
            var (statut, etat) = (Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture), r.GetString(4));
            var libelleStatut = statut switch { -1 => "Réceptionné", 0 => "En attente de la société", 1 => "Traité", _ => "Terminé" };
            var libelleEtat = etat switch { "Enregistre" => "Enregistré", "Accepte" => "Accepté", "Refuse" => "Refusé", "EnReclamation" => "En réclamation", _ => "Aucun" };
            autres.Add(new(r.GetInt32(8), r.GetDateTime(0), $"{r.GetDateTime(0):dd/MM/yyyy} - Demandeur : {r.GetString(1)}{(string.IsNullOrWhiteSpace(r.GetString(2)) ? " " : "")} - Signalement {(r.IsDBNull(7) ? "non démat" : "n° " + r.GetValue(7))} - "
                + $"Statut Rig : {libelleStatut} - Statut Infogreffe : {libelleEtat}", statut == 0 && etat is ("" or "Aucun" or "Accepte")));
        }
        return autres;
    }

    // ------------------------------------------------------------------------------------------------ LES PIÈCES

    private static byte[] EnPdf(PieceEntrante p)
    {
        if (p.Type == "PDF")
        {
            Plieuse.VerifierPdf(p.Contenu);
            return p.Contenu;
        }
        try
        {
            using var image = XImage.FromStream(new MemoryStream(p.Contenu));
            using var document = new PdfDocument();
            var page = document.AddPage();
            (page.Width, page.Height) = (XUnit.FromPoint(image.PointWidth), XUnit.FromPoint(image.PointHeight));
            using (var dessin = XGraphics.FromPdfPage(page)) dessin.DrawImage(image, 0, 0, image.PointWidth, image.PointHeight);
            using var ms = new MemoryStream();
            document.Save(ms, false);
            return ms.ToArray();
        }
        catch (Exception e) when (e is not OutOfMemoryException) { throw new InvalidDataException($"La pièce jointe {p.Nom} n'a pas pu être transformée en PDF", e); }
    }

    /// <summary>Le document de synthèse (_GenererDocumentSynthese) : le signalement, le bénéficiaire visé, le rapport d'intégration, et le rappel de la loi en bas de page.</summary>
    private static byte[] Synthetiser(Signalement s, IReadOnlyList<(string Genre, int Code, string Texte)> rapport)
    {
        using var pdf = new DocumentPdf("Document de synthèse", $"Signalement {s.Id}");
        var (normal, gras, petit) = (DocumentPdf.Police(10), DocumentPdf.Police(10, gras: true), DocumentPdf.Police(8));
        const double gauche = 40, milieu = 220, droite = 555, bas = 740;
        double y = 0;
        void Page()
        {
            pdf.NouvellePage();
            pdf.Paragraphe(gauche, bas + 15, droite - gauche, "L'article L. 561-47-1, créé par l'ordonnance n° 2020-115 du 12 février 2020, prévoit une obligation de signalement des divergences relatives aux bénéficiaires effectifs. En effet, les "
                + "personnes mentionnées à l'article L. 561-2 ainsi que les autorités mentionnées au I de l'article L. 561-36 doivent signaler au greffier du tribunal de commerce toute divergence qu'elles constatent entre les informations "
                + "inscrites dans le registre des bénéficiaires et les informations dont elles disposent, y compris l'absence d'enregistrement de ces informations.", petit, 9.5);
            y = 50;
        }
        void Tableau(string titre, IEnumerable<(string Nom, string Valeur)> lignes)
        {
            if (y + 40 > bas) Page();
            pdf.Texte(gauche, y, titre, gras);
            y += 16;
            foreach (var (nom, valeur) in lignes)
            {
                var coupees = new Queue<string>(pdf.Couper(valeur, normal, droite - milieu - 8));
                var premiere = true;
                while (coupees.Count > 0)
                {
                    if (y + 16 > bas) Page();
                    var n = Math.Min(coupees.Count, Math.Max(1, (int)((bas - y - 4) / 12)));
                    pdf.Cadre(gauche, y, droite - gauche, 4 + 12 * n);
                    pdf.Trait(milieu, y, milieu, y + 4 + 12 * n);
                    if (premiere) pdf.Texte(gauche + 4, y + 2, nom, gras);
                    for (var i = 0; i < n; i++) pdf.Texte(milieu + 4, y + 2 + 12 * i, coupees.Dequeue(), normal);
                    y += 4 + 12 * n;
                    premiere = false;
                }
            }
            y += 14;
        }
        Page();
        pdf.Texte(gauche, y, "DOCUMENT DE SYNTHESE", DocumentPdf.Police(14, gras: true), droite - gauche, XStringAlignment.Center);
        pdf.Texte(gauche, y + 22, "Signalement de divergence(s) relative(s) au registre des bénéficiaires effectifs", normal, droite - gauche, XStringAlignment.Center);
        y += 52;
        var signaleLe = DateTimeOffset.TryParse(s.CreeLe, CultureInfo.InvariantCulture, DateTimeStyles.None, out var le) ? le.ToString("dd/MM/yyyy à HH:mm:ss", CultureInfo.InvariantCulture) : s.CreeLe;
        Tableau("Informations du signalement", [("Numéro du signalement", s.Id), ("Date du signalement", signaleLe), ("Documents justificatifs transmis", N(s.Pieces)), ("Nom de l'émetteur", s.Emetteur),
            ("Siren de l'émetteur", s.SirenEmetteur), ("Email de l'émetteur", s.CourrielEmetteur), ("Siren société visé", s.Siren), ("Dénomination société visé", s.Denomination)]);
        Tableau("Informations du bénéficiaire", [("Nom du bénéficiaire", s.Nom), ("Prénom du bénéficiaire", s.Prenoms), ("Nature de la divergence", s.Nature), ("Description complémentaire", s.Description)]);
        Tableau("Rapport d'intégration", rapport.Count == 0 ? [("Aucun", "Rien à signaler")] : rapport.OrderBy(l => l.Genre switch { "Erreur" => 0, "Avertissement" => 1, _ => 2 }).Select(l => (l.Genre, l.Texte)));
        return pdf.Enregistrer();
    }
}

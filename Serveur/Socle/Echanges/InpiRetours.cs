using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES RETOURS DE L'INPI A NOS TRANSMISSIONS DE DEPOTS ET D'INSCRIPTIONS (EdiINPISupDoubleOrig de RIG v2, lot 15 du plan-9ec7f16d). Trois fichiers XML, un sous-dossier chacun :
///   - INPI_SUPDOUBLE_AR (FW_ARFIC) : la plateforme a recu notre zip : etat 5 et date d'accuse de chaque acte du zip ;
///   - INPI_SUPDOUBLE_CT (FW_CTFIC) : elle l'a traite : etat 7, ou 6 et le motif pour chaque acte rejete ;
///   - INPI_SUPDOUBLE (DBOR_ETAT_DOCUMENT) : l'INPI dit ou en est chaque document (4 envoye, 5 recu, 9 valide, 8 rejete) ; l'acte ne suit que si
///     c'est sa derniere transmission. L'accuse que RIG v2 rend a ce troisieme fichier est PREPARE dans le dossier de sortie, pas envoye.
/// Un retour d'un zip envoye par RIG v2 n'a pas son fichier dans la V3 : il est refuse en le disant. RIG v2 envoie aussi par courriel a l'administrateur les
/// actes introuvables ; ici, l'erreur du flux et le journal technique. Eteint par defaut : <see cref="CleGreffes"/>.
/// </summary>
public sealed class InpiRetours(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration)
    : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-inpi-retours", CleGreffes = "Echanges:InpiRetours:Greffes", CleDossierReception = "Echanges:InpiRetours:DossierReception",
        CodeAr = "INPI_SUPDOUBLE_AR", CodeCt = "INPI_SUPDOUBLE_CT", CodeEtat = "INPI_SUPDOUBLE";

    // FichierSortantEtat.EnvoiErreur de RIG v2.
    private const int EnvoiErreur = 7;
    private const string Envoye = "4", Recu = "5", RejetePlateforme = "6", ValidePlateforme = "7", Rejete = "8", Valide = "9";

    private readonly string[] greffes = (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string Nom => NomTraitement;
    string ITachePlanifiee.Traitement => NomTraitement;

    public bool EstActif(string greffe) => greffes.Contains("*") || greffes.Contains(greffe, StringComparer.OrdinalIgnoreCase);

    /// <summary>L'accuse, puis le compte rendu, puis l'etat des documents : l'ordre ou l'INPI les rend, et celui qui donne l'etat final.</summary>
    public IReadOnlyList<string> FichiersEnAttente()
        => configuration[CleDossierReception] is { Length: > 0 } racine
            ? [.. new[] { CodeAr, CodeCt, CodeEtat }.Select(c => Path.Combine(racine.Trim(), c)).Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*.xml").Order(StringComparer.OrdinalIgnoreCase))] : [];

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        if (FichiersEnAttente().Count > 0) return [DematReception.ChargeRecevoir, DematReception.ChargeIntegrer];
        await using var cn = await commune.OuvrirAsync(ct);
        foreach (var code in new[] { CodeAr, CodeCt, CodeEtat })
            if (await FluxEntrants.FluxAIntegrerAsync(cn, code, greffe.Code, ct)) return [DematReception.ChargeIntegrer];
        return [];
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var (greffe, erreurs) = (element.CodeGreffe ?? "", new List<string>());
        try
        {
            await using var cn = await commune.OuvrirAsync(ct);
            if (element.Charge == DematReception.ChargeRecevoir)
                foreach (var chemin in FichiersEnAttente())
                {
                    var dossier = Path.GetDirectoryName(chemin)!;
                    var bilan = await RecevoirAsync(cn, Path.GetFileName(dossier), Path.GetFileName(chemin), await File.ReadAllBytesAsync(chemin, ct), chemin, EstActif, ct);
                    if (bilan.Erreur is not null) erreurs.Add($"{bilan.Fichier} : {bilan.Erreur}");
                    var rangement = Directory.CreateDirectory(Path.Combine(dossier, bilan.IdFichier is null ? DematControlePieces.DossierRejetes : DematControlePieces.DossierTraites)).FullName;
                    File.Move(chemin, Path.Combine(rangement, Path.GetFileName(chemin)), overwrite: true);
                }
            else
            {
                await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
                erreurs.AddRange(await IntegrerAsync(cn, baseGreffe, greffe, ct));
                erreurs.AddRange(await AccuserAsync(cn, commune.OuvrirAsync, greffe, configuration[$"Echanges:Inpi:{greffe}:CodeClient"], configuration[$"Echanges:Inpi:{greffe}:CodeAbonne"],
                    configuration[EnvoiAvisRcsBanqueDeFrance.CleDossierSortie], DateTime.Now, ct));
            }
        }
        catch (Exception e) when (e is InvalidOperationException or SqlException or IOException) { erreurs.Add(e.Message); }
        foreach (var erreur in erreurs)
            await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site, $"traitement {NomTraitement}", null, erreur, null,
                DateTime.UtcNow), CancellationToken.None);
    }

    // ------------------------------------------------------------------------------------------------ RECEVOIR

    private static string T(XElement? e, string champ) => e?.Element(champ)?.Value.Trim() ?? "";

    private static XElement Lire(byte[] xml)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return XElement.Load(lecteur);
    }

    private static async Task<(int Id, string Greffe)?> NotreFichierAsync(SqlConnection commune, SqlTransaction? tx, string nom, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) f.Id, x.CodeGreffe FROM edi.FichierSortant f JOIN edi.FluxSortant x ON x.IdFichier = f.Id WHERE f.Nom = @n AND f.CodeEdi IN (@c, @i) ORDER BY f.Id DESC", commune, tx);
        cmd.Parameters.AddWithValue("@n", nom);
        cmd.Parameters.AddWithValue("@c", DepotsInpi.CodeEdi);
        cmd.Parameters.AddWithValue("@i", DepotsInpi.CodeEdiInscriptions);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.GetString(1)) : null;
    }

    /// <summary>Un accuse ou un compte rendu devient un flux du greffe dont il nomme le zip ; un etat des documents, un flux par document.</summary>
    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection commune, string code, string nom, byte[] xml, string? origine, Func<string, bool> estActif, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) 1 FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @c AND Nom = @n AND Etat IN (1, 2)", commune, tx))
        {
            deja.Parameters.AddWithValue("@c", code);
            deja.Parameters.AddWithValue("@n", nom);
            if (await deja.ExecuteScalarAsync(ct) is not null) return new(nom, null, 0, "Retour déjà reçu.");
        }
        var id = await FluxEntrants.InscrireFichierAsync(commune, tx, code, nom, "XML", xml, EtatsFichierEntrant.Recu, DateTime.Now, origine, null, null, ct);
        await tx.SaveAsync("flux", ct);
        try
        {
            var racine = Lire(xml);
            var attendue = code switch { CodeAr => "FW_ARFIC", CodeCt => "FW_CTFIC", CodeEtat => "DBOR_ETAT_DOCUMENT", _ => throw new ArgumentOutOfRangeException(nameof(code)) };
            if (racine.Name != attendue) throw new InvalidDataException($"« {attendue} » attendu, « {racine.Name.LocalName} » reçu.");
            var nombre = 1;
            if (code != CodeEtat)
            {
                var recu = T(racine, "nomFichierRecu");
                var etat = T(racine, "etatTraitementFichier");
                if (code == CodeCt && etat is not ("TC" or "RP" or "RT")) throw new InvalidDataException($"L'état du traitement reçu {etat} est inconnu (valeurs attendues : TC, RP, RT)");
                if (!DateTime.TryParse(T(racine, "dateHeureFichierRecu"), CultureInfo.InvariantCulture, out _)) throw new InvalidDataException("La date de réception du fichier est absente ou illisible.");
                var (fichier, greffe) = await NotreFichierAsync(commune, tx, recu, ct) ?? throw new InvalidDataException($"Impossible de trouver le fichier sortant correspondant au fichier {recu}");
                if (!estActif(greffe)) throw new InvalidDataException($"Retour d'un greffe que la V3 ne reçoit pas : {greffe}.");
                await using (var double_ = new SqlCommand("SELECT TOP (1) 1 FROM edi.FluxEntrant WHERE CodeEdi = @c AND RigId = @f AND Etat IN (1, 2)", commune, tx))
                {
                    double_.Parameters.AddWithValue("@c", code);
                    double_.Parameters.AddWithValue("@f", fichier);
                    if (await double_.ExecuteScalarAsync(ct) is not null) throw new InvalidDataException($"Le fichier {recu} a déjà eu ce retour.");
                }
                await FluxEntrants.AjouterFluxAsync(commune, tx, id, code, greffe, "XML", xml, fichier, code == CodeCt ? $"{recu}  ({etat})" : recu, DateTime.Now, ct);
            }
            else
            {
                var documents = racine.Elements("document").ToList();
                if (documents.Count == 0) throw new InvalidDataException("Aucun document dans le fichier.");
                foreach (var d in documents)
                {
                    var (versement, emetteur) = (T(d.Element("referenceVersementOrigine"), "identifiantVersement"), T(d.Element("referenceVersementOrigine"), "emetteurVersement"));
                    if (!estActif(emetteur)) throw new InvalidDataException($"Retour d'un greffe que la V3 ne reçoit pas : {emetteur}.");
                    // L'identifiant de versement est un prefixe de trois chiffres suivi de celui de l'acte (_GetIdRig).
                    var acte = versement.Length > 3 && int.TryParse(versement[3..], NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : (int?)null;
                    var etats = string.Join(", ", d.Elements("etatDocument").Select(e => T(e, "codeEtatTraitement")));
                    await FluxEntrants.AjouterFluxAsync(commune, tx, id, code, emetteur, "XML", DematActes.Octets(d), acte, $"{DepotsInpi.CodeEdi}  ({etats})", DateTime.Now, ct);
                }
                nombre = documents.Count;
            }
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.Traite, null, DateTime.Now, null, null, ct);
            await tx.CommitAsync(ct);
            return new(nom, id, nombre, null);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            await tx.RollbackAsync("flux", CancellationToken.None);
            var motif = e is InvalidDataException ? e.Message : "XML illisible.";
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.ErreurTraitement, motif, DateTime.Now, null, null, ct);
            await tx.CommitAsync(ct);
            return new(nom, null, 0, motif);
        }
    }

    // ------------------------------------------------------------------------------------------------ INTEGRER

    /// <summary>Un envoi : l'acte déposé, ou l'inscription (Rcsi.IntegrerRig, INPISupDoubleOrigImrAREdiEntrant et CTEdiEntrant), et sa ligne INPI_TRANS_DEPOT_IMR.</summary>
    private sealed record Envoi(int Flux, int Acte, int Transmission, bool Inscription);

    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection greffe, string codeGreffe, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var code in new[] { CodeAr, CodeCt, CodeEtat })
            foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, code, codeGreffe, ct))
            {
                var erreur = (string?)null;
                await using var tx = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
                try
                {
                    var xml = Lire(flux.Flux!);
                    var rejets = code == CodeCt ? await RejetsAsync(commune, flux.RigId!.Value, xml, ct) : [];
                    if (code == CodeEtat) await DocumentAsync(commune, greffe, tx, flux, xml, ct);
                    else
                    {
                        var le = DateTime.Parse(T(xml, "dateHeureFichierRecu"), CultureInfo.InvariantCulture);
                        foreach (var e in await EnvoisAsync(commune, "IdFichier = @id", flux.RigId!.Value, ct))
                        {
                            var motif = rejets.GetValueOrDefault(e.Flux);
                            await EcrireAsync(greffe, tx, e, code == CodeAr ? Recu : motif is null ? ValidePlateforme : RejetePlateforme,
                                code == CodeAr ? "AccuseeLe = @le" : "ControleeLe = @le, MotifRejet = NULLIF(@motif, N'')", le, motif ?? "", toujours: true, ct);
                        }
                    }
                    await tx.CommitAsync(ct);
                    foreach (var (envoi, motif) in rejets.Where(r => r.Key != 0))
                        await SuiteAsync(commune, "UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @m WHERE Id = @id", envoi, EtatsFluxSortant.ErreurIntegration, motif, ct);
                    if (rejets.TryGetValue(0, out var orphelin)) await SuiteAsync(commune, "UPDATE edi.FichierSortant SET Etat = @etat, Erreur = @m WHERE Id = @id", flux.RigId!.Value, EnvoiErreur, orphelin, ct);
                }
                catch (Exception e) when (e is SqlException or InvalidDataException or XmlException or FormatException)
                {
                    if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
                    erreur = e is SqlException sql ? $"Écriture du retour impossible (SQL {sql.Number})." : e.Message;
                    erreurs.Add($"Retour de l'INPI, flux {flux.Id} : {erreur}");
                }
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, flux.RigId, flux.Reference, erreur, DateTime.Now, ct);
            }
        return erreurs;
    }

    private static async Task SuiteAsync(SqlConnection commune, string sql, int id, int etat, string motif, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, commune);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@etat", etat);
        cmd.Parameters.AddWithValue("@m", motif);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<List<Envoi>> EnvoisAsync(SqlConnection commune, string filtre, int id, CancellationToken ct)
    {
        var lus = new List<Envoi>();
        await using var cmd = new SqlCommand($"SELECT Id, RigId, Reference, CodeEdi FROM edi.FluxSortant WHERE CodeEdi IN (@c, @i) AND {filtre} ORDER BY Id", commune);
        cmd.Parameters.AddWithValue("@c", DepotsInpi.CodeEdi);
        cmd.Parameters.AddWithValue("@i", DepotsInpi.CodeEdiInscriptions);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lus.Add(new(r.GetInt32(0), r.IsDBNull(1) ? 0 : r.GetInt32(1), int.TryParse(new ParametresV2(r[2] as string).Lire("Itdi"), NumberStyles.None, CultureInfo.InvariantCulture, out var t) ? t : 0, r.GetString(3) == DepotsInpi.CodeEdiInscriptions));
        return lus;
    }

    // Le seul ecrivain des deux lignes du greffe. « toujours » : l'accuse et le compte rendu touchent l'acte sans regarder si l'envoi est le dernier.
    private static async Task EcrireAsync(SqlConnection greffe, SqlTransaction tx, Envoi e, string etat, string dates, DateTime le, string? motif, bool toujours, CancellationToken ct)
    {
        var table = e.Inscription ? "rcs.InscriptionRegistre" : "rcs.ActeDepose";
        await using var cmd = new SqlCommand($"""
            UPDATE edi.Transmission SET {dates} WHERE Id = @t AND Partenaire = N'Inpi';
            IF @@ROWCOUNT = 0 THROW 50001, 'transmission introuvable', 1;
            UPDATE edi.Transmission SET Etat = CASE WHEN RejeteeLe IS NOT NULL OR MotifRejet IS NOT NULL THEN N'Rejetee' WHEN AccepteeLe IS NOT NULL THEN N'Acceptee' ELSE N'Envoyee' END WHERE Id = @t;
            UPDATE a SET EtatInpi = @etat FROM {table} a WHERE a.Id = @a AND (@toujours = 1 OR EXISTS (SELECT 1 FROM edi.Transmission t WHERE t.Id = @t AND t.EstDerniere = 1));
            SELECT COUNT(*) FROM {table} WHERE Id = @a;
            """, greffe, tx);
        cmd.Parameters.AddWithValue("@t", e.Transmission);
        cmd.Parameters.AddWithValue("@a", e.Acte);
        cmd.Parameters.AddWithValue("@etat", etat);
        cmd.Parameters.AddWithValue("@toujours", toujours);
        cmd.Parameters.AddWithValue("@le", le);
        cmd.Parameters.AddWithValue("@motif", (object?)motif ?? DBNull.Value);
        try
        {
            if (await cmd.ExecuteScalarAsync(ct) is not 1) throw new InvalidDataException(e.Inscription ? $"L'inscription RCS d'id. {e.Acte} n'a pas pu être récupérée." : $"L'acte déposé d'id. {e.Acte} n'a pas pu être récupéré.");
        }
        catch (SqlException x) when (x.Number == 50001) { throw new InvalidDataException($"L'enregistrement d'id. {e.Transmission} n'a pas pu être récupéré dans la table INPI_TRANS_DEPOT_IMR."); }
    }

    /// <summary>Les erreurs du compte rendu, par flux (« 00070031-181867315 » : la fin est notre flux) ; la cle 0 : celles d'aucun flux, qui restent au fichier.</summary>
    private static async Task<Dictionary<int, string>> RejetsAsync(SqlConnection commune, int fichier, XElement xml, CancellationToken ct)
    {
        var rejets = new Dictionary<int, string>();
        var siens = (await EnvoisAsync(commune, "IdFichier = @id", fichier, ct)).Select(e => e.Flux).ToHashSet();
        foreach (var enErreur in xml.Elements("fichierEnErreur"))
        {
            var orphelines = new List<string>();
            foreach (var index in enErreur.Elements("indexEnErreur"))
            {
                var texte = string.Join("\r\n", index.Elements("erreur").Select((e, i) => $"Erreur CT n°{i + 1} : {T(e, "rubriqueEnErreur")} ({T(e, "valeurEnErreur")}) - {T(e, "codeErreur")} ({T(e, "libelleErreur")})"));
                var valeur = T(index, "valeurIndex");
                if (T(index, "index") != "" && int.TryParse(valeur[(valeur.LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var f) && siens.Contains(f)) rejets.TryAdd(f, texte);
                else orphelines.Add(texte);
            }
            if (orphelines.Count == 0) continue;
            // Une piece nommee : l'erreur est a son flux.
            await using var cmd = new SqlCommand("SELECT TOP (1) f.Id FROM edi.FluxSortant f JOIN edi.PieceJointeSortant p ON p.IdFlux = f.Id WHERE f.IdFichier = @f AND p.Nom = @n", commune);
            cmd.Parameters.AddWithValue("@f", fichier);
            cmd.Parameters.AddWithValue("@n", T(enErreur, "nomFichier"));
            var cle = await cmd.ExecuteScalarAsync(ct) as int? ?? 0;
            rejets[cle] = string.Join("\r\n", orphelines.Prepend(rejets.GetValueOrDefault(cle)).Where(t => !string.IsNullOrEmpty(t)));
        }
        return rejets;
    }

    /// <summary>INPISupDoubleOrigEdiEntrant.IntegrerRig et Depot.IntegrerRig : chaque etat du document, dans l'ordre recu.</summary>
    private static async Task DocumentAsync(SqlConnection commune, SqlConnection greffe, SqlTransaction tx, FluxEntrantAIntegrer flux, XElement xml, CancellationToken ct)
    {
        var origine = T(xml.Element("referenceCentralisationOrigine"), "identifiantOrigine");
        var envoi = int.TryParse(origine, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? (await EnvoisAsync(commune, $"CodeGreffe = '{flux.CodeGreffe.Replace("'", "''")}' AND Id = @id", id, ct)).FirstOrDefault() : null;
        if (envoi is null) throw new InvalidDataException($"Le flux sortant d'id. {origine} n'a pas pu être récupéré pour le greffe {flux.CodeGreffe} (envoyé par RIG v2 ?).");
        if (envoi.Transmission == 0) throw new InvalidDataException("L'id. itdi contenu dans la référence du flux sortant associé est égal à zéro.");
        foreach (var e in xml.Elements("etatDocument"))
        {
            var code = T(e, "codeEtatTraitement");
            var (etat, colonne) = code switch
            {
                "ENVOI_INPI" => (Envoye, "RemiseLe"), "RECU_INPI" => (Recu, "RecueLe"), "INTGR_INPI" => (Valide, "AccepteeLe"), "ANO_INPI" => (Rejete, "RejeteeLe"),
                _ => throw new InvalidDataException($"L'état de traitement reçu {code} n'est pas géré dans les réponses ETDOC des actes et bilans.")
            };
            await EcrireAsync(greffe, tx, envoi with { Acte = flux.RigId ?? envoi.Acte }, etat, colonne + " = @le, MotifRejet = NULLIF(@motif, N'')", DateTime.Parse(T(e, "dateEtat"), CultureInfo.InvariantCulture),
                etat == Rejete ? T(e, "libelleComplementaireEtatTraitement") : null, toujours: false, ct);
        }
    }

    // ------------------------------------------------------------------------------------------------ ACCUSER

    /// <summary>L'accuse de chaque fichier d'etats recu (ExteliaAREdiSortant), une seule fois, depose dans <paramref name="sortie"/>. Rien n'est envoye.</summary>
    public static async Task<IReadOnlyList<string>> AccuserAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe, string? client, string? abonne, string? sortie,
        DateTime maintenant, CancellationToken ct)
    {
        var recus = new List<(int Id, string Nom, DateTime Le, string Emetteur)>();
        await using (var cmd = new SqlCommand("""
            SELECT f.Id, f.Nom, f.CreeLe, f.Contenu FROM edi.FichierEntrant f WHERE f.CodeEdi = @etat AND f.Etat = 2 AND EXISTS (SELECT 1 FROM edi.FluxEntrant x WHERE x.IdFichier = f.Id AND x.CodeGreffe = @g)
              AND NOT EXISTS (SELECT 1 FROM edi.FluxSortant s WHERE s.CodeEdi = @ar AND s.CodeGreffe = @g AND s.RigId = f.Id) ORDER BY f.Id
            """, commune))
        {
            cmd.Parameters.AddWithValue("@etat", CodeEtat);
            cmd.Parameters.AddWithValue("@ar", CodeAr);
            cmd.Parameters.AddWithValue("@g", greffe);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) recus.Add((r.GetInt32(0), r.GetString(1), r.GetDateTime(2), T(Lire((byte[])r[3]), "emetteur")));
        }
        if (recus.Count == 0) return [];
        if (string.IsNullOrWhiteSpace(client) || string.IsNullOrWhiteSpace(abonne) || string.IsNullOrWhiteSpace(sortie))
            return [$"{recus.Count} fichier(s) de l'INPI à accuser : Echanges:Inpi:{greffe}:CodeClient, :CodeAbonne et {EnvoiAvisRcsBanqueDeFrance.CleDossierSortie} doivent être renseignés."];
        foreach (var (id, nom, le, emetteur) in recus)
        {
            var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, "ARFICDBOR", greffe, ct);
            XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
            var xml = DematActes.Octets(new XElement("FW_ARFIC", new XAttribute(XNamespace.Xmlns + "xsi", xsi), new XAttribute(xsi + "noNamespaceSchemaLocation", "fw_accuse_reception_fichier.xsd"), new XElement("version", "V2008.01"),
                new XElement("emetteur", client + abonne), new XElement("destinataire", emetteur), new XElement("dateHeureGenerationXml", maintenant.ToString("s", CultureInfo.InvariantCulture)),
                new XElement("nomFichierRecu", nom), new XElement("dateHeureFichierRecu", le.ToString("s", CultureInfo.InvariantCulture))));
            var accuse = DepotsInpi.NomExtelia(client, abonne, numero, maintenant, "ARFIC", -1, "DBOR", "xml");
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = await FluxSortants.EcrireAsync(commune, tx, CodeAr, greffe, id, EtatsFluxSortant.Extrait, xml, "XML", nom, null, maintenant, ct);
            var fichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeAr, "XML", null, maintenant, ct);
            await FluxSortants.FinirFichierAsync(commune, tx, fichier, accuse, xml, Path.Combine(sortie, accuse), [flux], maintenant, ct);
            Directory.CreateDirectory(sortie);
            await File.WriteAllBytesAsync(Path.Combine(sortie, accuse), xml, ct);
            await tx.CommitAsync(ct);
        }
        return [];
    }
}

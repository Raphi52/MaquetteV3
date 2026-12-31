using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// NOS NOTIFICATIONS AU REGISTRE VERS LES AUTRES GREFFES, ET NOS REPONSES AUX LEURS (EdiNotification de RIG v2, lot 15 du plan-9ec7f16d) :
///   - la notification (NotificationSESRCS.NotificationExtraireRig) : une ligne NOTIFICATION_RCS_XML « à envoyer », son Kbis et sa lettre ;
///   - la reponse (NotificationReponseExtraireRig) : une ligne DEMAT_NOTIF « à envoyer », le Kbis et la facture, ou la lettre de refus.
/// Chacune devient un flux et UN zip Extelia dans le dossier de sortie. RIEN N'EST ENVOYE, et la ligne du greffe reste « à envoyer » : c'est
/// l'envoi reel qui la passera « envoyée » (RIG v2 la marque des l'extraction). Un flux deja prepare n'est pas prepare deux fois.
/// Les pieces editees viennent de la GED du greffe : tant que la lettre (ou la facture) n'est pas produite, la notification attend et le dit.
/// Les notifications judiciaires et nos reponses aux leurs suivent le meme chemin : NotificationsEmisesJudiciaires.cs.
/// Eteint par defaut : <see cref="CleGreffes"/> vide.
/// </summary>
public sealed partial class NotificationsEmises(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration)
    : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-notifications", Charge = "preparer", CleGreffes = "Echanges:Notifications:Emission:Greffes",
        CleDelai = "Echanges:Notifications:Emission:DelaiHeures";

    private const string Transmission = "NOTIF", Plateforme = "NIGD", Destinataire = "10100001", Version = "V2013.01", AEnvoyer = "2";

    /// <summary>Les codes Extelia du greffe (CodeClientExperian et CodeAbonneExperian de CODE_GREFFE, base EDI de RIG v2).</summary>
    public sealed record Codes(string Client, string Abonne);

    internal sealed record Piece(string Type, string Libelle, byte[] Contenu);

    private readonly string[] greffes = (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string Nom => NomTraitement;
    string ITachePlanifiee.Traitement => NomTraitement;
    public bool EstActif(string greffe) => greffes.Contains("*") || greffes.Contains(greffe, StringComparer.OrdinalIgnoreCase);

    private int Delai => int.TryParse(configuration[CleDelai], NumberStyles.None, CultureInfo.InvariantCulture, out var h) ? h : 0;

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        await using var cn = await commune.OuvrirAsync(ct);
        await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        return (await APreparerAsync(baseGreffe, cn, greffe.Code, Delai, DateTime.Now, ct)).Count > 0 ? [Charge] : [];
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        IReadOnlyList<string> erreurs;
        try
        {
            string Exiger(string cle) => configuration[cle] is { Length: > 0 } v ? v.Trim() : throw new InvalidOperationException($"{CleGreffes} vise le greffe {greffe} : {cle} doit être renseigné.");
            var codes = new Codes(Exiger($"Echanges:Notifications:{greffe}:CodeClient"), Exiger($"Echanges:Notifications:{greffe}:CodeAbonne"));
            var sortie = Exiger(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie);
            await using var cn = await commune.OuvrirAsync(ct);
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
            erreurs = await PreparerAsync(baseGreffe, cn, commune.OuvrirAsync, greffe, codes, sortie, Delai, () => DateTime.Now, ct);
        }
        catch (Exception e) when (e is InvalidOperationException or SqlException) { erreurs = [e.Message]; }
        foreach (var erreur in erreurs)
            await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
    }

    // ------------------------------------------------------------------------------------------------ PREPARER

    /// <summary>Les lignes « à envoyer » du greffe qui n'ont pas encore leur zip (NotificationsAExtraire, NotificationReponseRcsAExtraire).</summary>
    public static async Task<IReadOnlyList<(string CodeEdi, int Id)>> APreparerAsync(SqlConnection greffe, SqlConnection commune, string codeGreffe, int delaiHeures, DateTime maintenant, CancellationToken ct)
    {
        var lignes = new List<(string, int)>();
        var prets = await PretsAsync(commune, codeGreffe, ct);
        await using (var cmd = new SqlCommand("""
            SELECT @rcs, n.NTFXML_ID_NTFXML FROM v2.NOTIFICATION_RCS_XML n WHERE n.NTFXML_ETAT_TRAITMENT = @etat AND n.NTFXML_DATE_GENERATION <= DATEADD(hour, -@delai, @maintenant)
            UNION ALL SELECT @rep, d.DMTNTF_ID_DMTNTF FROM v2.DEMAT_NOTIF d WHERE d.DMTNTF_ETAT_TRAITEMENT = @etat AND d.DMTNTF_TYPE_NOTIF = 'RCS' ORDER BY 1, 2
            """, greffe) { CommandTimeout = 120 })
        {
            cmd.Parameters.AddWithValue("@rcs", NotificationsGreffes.Rcs);
            cmd.Parameters.AddWithValue("@rep", NotificationsReponses.Rcs);
            cmd.Parameters.AddWithValue("@etat", AEnvoyer);
            cmd.Parameters.AddWithValue("@delai", delaiHeures);
            cmd.Parameters.AddWithValue("@maintenant", maintenant);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lignes.Add((r.GetString(0), r.GetInt32(1)));
        }
        await using (var cmd = new SqlCommand(JudiciairesAPreparer, greffe) { CommandTimeout = 120 })
        {
            cmd.Parameters.AddWithValue("@jud", NotificationsGreffes.Judiciaire);
            cmd.Parameters.AddWithValue("@repjud", NotificationsReponses.Judiciaire);
            cmd.Parameters.AddWithValue("@etat", AEnvoyer);
            cmd.Parameters.AddWithValue("@maintenant", maintenant);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                if (r.IsDBNull(2) || prets.Contains((r.GetString(0), r.GetInt32(2)))) lignes.Add((r.GetString(0), r.GetInt32(1)));
        }
        return [.. lignes.Where(l => !prets.Contains(l))];
    }

    /// <summary>Les lignes de ce greffe qui ont deja leur zip.</summary>
    private static async Task<HashSet<(string CodeEdi, int Id)>> PretsAsync(SqlConnection commune, string codeGreffe, CancellationToken ct)
    {
        var prets = new HashSet<(string, int)>();
        await using var deja = new SqlCommand("SELECT CodeEdi, RigId FROM edi.FluxSortant WHERE CodeGreffe = @g AND CodeEdi IN (@rcs, @rep, @jud, @repjud) AND Etat = @dans AND RigId IS NOT NULL", commune);
        deja.Parameters.AddWithValue("@jud", NotificationsGreffes.Judiciaire);
        deja.Parameters.AddWithValue("@repjud", NotificationsReponses.Judiciaire);
        deja.Parameters.AddWithValue("@g", codeGreffe);
        deja.Parameters.AddWithValue("@rcs", NotificationsGreffes.Rcs);
        deja.Parameters.AddWithValue("@rep", NotificationsReponses.Rcs);
        deja.Parameters.AddWithValue("@dans", EtatsFluxSortant.DansFichier);
        await using var p = await deja.ExecuteReaderAsync(ct);
        while (await p.ReadAsync(ct)) prets.Add((p.GetString(0), p.GetInt32(1)));
        return prets;
    }

    public static async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection greffe, SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string codeGreffe,
        Codes codes, string sortie, int delaiHeures, Func<DateTime> maintenant, CancellationToken ct, Func<string, Task<byte[]?>>? kbis = null)
    {
        kbis ??= gestion => Kbis.PdfAsync(greffe, gestion, maintenant(), ct);
        var erreurs = new List<string>();
        await CloturerSansEnvoiAsync(greffe, commune, codeGreffe, ct);
        foreach (var (codeEdi, id) in await APreparerAsync(greffe, commune, codeGreffe, delaiHeures, maintenant(), ct))
            try
            {
                var (reponse, judiciaire) = (EstReponse(codeEdi), codeEdi is NotificationsGreffes.Judiciaire or NotificationsReponses.Judiciaire);
                var (demande, dossier, refusee) = judiciaire && !reponse ? (0, null, false) : await DemandeAsync(greffe, id, reponse, ct);
                var pieces = !judiciaire ? await PiecesAsync(greffe, demande, dossier, reponse, refusee, kbis, ct)
                    : reponse ? await PiecesReponseJudiciaireAsync(greffe, id, refusee, kbis, ct) : await PiecesJudiciairesAsync(greffe, id, kbis, ct);
                var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, Transmission, codeGreffe, ct);
                var le = maintenant();
                string NomDe(string type, string extension) => DepotsInpi.NomExtelia(codes.Client, codes.Abonne, numero, le, type, -1, Plateforme, extension);
                await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
                var flux = await FluxSortants.EcrireAsync(commune, tx, codeEdi, codeGreffe, id, EtatsFluxSortant.Extrait, null, "XML", null, null, le, ct);
                var nommees = pieces.Select((p, i) => (p, Nom: NomDe($"PIJTES{i + 2:D3}", "pdf"))).ToList();
                (string, string)[] joints = [.. nommees.Select(n => (n.p.Type, n.Nom))];
                static (XElement, string) Texte((XElement Xml, ParametresV2 Reference) n) => (n.Xml, n.Reference.ToString());
                var (corps, reference) = (judiciaire, reponse) switch
                {
                    (true, true) => await ReponseJudiciaireAsync(greffe, commune, tx, codeGreffe, id, refusee, joints, ct),
                    (true, false) => await NotificationJudiciaireAsync(greffe, codeGreffe, id, flux, joints, ct),
                    (false, true) => Texte(await ReponseAsync(greffe, commune, tx, codeGreffe, id, refusee, joints, ct)),
                    _ => Texte(await NotificationAsync(greffe, codeGreffe, id, flux, joints, ct))
                };
                var xml = Octets(Enveloppe(reponse ? "NI_ARREP" : "DEMAT_NOTIF_XML", codes, le, corps));
                await using (var maj = new SqlCommand("UPDATE edi.FluxSortant SET Flux = @x, Reference = @r WHERE Id = @f; DELETE FROM edi.PieceJointeSortant WHERE IdFlux = @f;", commune, tx))
                {
                    maj.Parameters.AddWithValue("@x", xml);
                    maj.Parameters.AddWithValue("@r", (object?)FluxEntrants.Couper(reference, FluxEntrants.LongueurReference) ?? DBNull.Value);
                    maj.Parameters.AddWithValue("@f", flux);
                    await maj.ExecuteNonQueryAsync(ct);
                }
                foreach (var (p, nom) in nommees)
                {
                    await using var ajout = new SqlCommand("INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, Contenu, CreeLe) VALUES (@f, @n, 'PDF', @c, @le)", commune, tx);
                    ajout.Parameters.AddWithValue("@f", flux);
                    ajout.Parameters.AddWithValue("@n", nom);
                    ajout.Parameters.AddWithValue("@c", p.Contenu);
                    ajout.Parameters.AddWithValue("@le", le);
                    await ajout.ExecuteNonQueryAsync(ct);
                }
                using var zip = new MemoryStream();
                using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
                    foreach (var (nom, octets) in nommees.Select(n => (n.Nom, n.p.Contenu)).Prepend((NomDe("XMLTCS001", "xml"), xml)))
                    {
                        await using var s = await archive.CreateEntry(nom).OpenAsync(ct);
                        await s.WriteAsync(octets, ct);
                    }
                var fichier = NomDe(reponse ? "ARREP" : "NOTIF", "zip");
                var chemin = Path.Combine(sortie, fichier);
                var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, codeEdi, "ZIP", null, le, ct);
                await FluxSortants.FinirFichierAsync(commune, tx, idFichier, fichier, zip.ToArray(), chemin, [flux], le, ct);
                Directory.CreateDirectory(sortie);
                await File.WriteAllBytesAsync(chemin + ".tmp", zip.ToArray(), ct);
                File.Move(chemin + ".tmp", chemin, overwrite: true);
                await tx.CommitAsync(ct);
            }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or SqlException or IOException or UnauthorizedAccessException)
            {
                erreurs.Add($"{(EstReponse(codeEdi) ? "Réponse à la notification" : "Notification")} {(codeEdi is NotificationsGreffes.Judiciaire or NotificationsReponses.Judiciaire ? "judiciaire " : "")}{id} : {(e is SqlException sql ? $"SQL {sql.Number}" : e.Message)}");
            }
        return erreurs;
    }

    private static async Task<(int Demande, int? Dossier, bool Refusee)> DemandeAsync(SqlConnection greffe, int id, bool reponse, CancellationToken ct)
    {
        // La demande de l'inscription (_GetDemandeFromNotif) ; celle que la notification recue a ouverte.
        await using var cmd = new SqlCommand(reponse ? "SELECT d.Id AS DMND_ID_DMND, d.IdDossier AS DMND_ID_DSRCS, RTRIM(d.Etat) FROM v2.DEMAT_NOTIF n JOIN rcs.DemandeLiee d ON d.Id = n.DMTNTF_ID_DMND WHERE n.DMTNTF_ID_DMTNTF = @id"
            : "SELECT TOP (1) d.Id AS DMND_ID_DMND, d.IdDossier AS DMND_ID_DSRCS, RTRIM(d.Etat) FROM v2.NOTIFICATION_RCS_XML n JOIN rcs.DemandeLiee d ON d.IdAction = n.NTFXML_ID_ACTRC WHERE n.NTFXML_ID_NTFXML = @id ORDER BY d.NumeroDemande", greffe);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new InvalidDataException("la demande correspondante est introuvable.");
        return (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), !r.IsDBNull(2) && r.GetString(2) == DemandeRefusee);
    }

    // Demande.eEtatDemande.Refusee.
    private const string DemandeRefusee = "O";

    private static async Task<List<Piece>> PiecesAsync(SqlConnection greffe, int demande, int? dossier, bool reponse, bool refusee, Func<string, Task<byte[]?>> kbis, CancellationToken ct)
    {
        var pieces = new List<Piece>();
        if (!refusee)
        {
            await using var cmd = new SqlCommand("SELECT RTRIM(NumeroGestion) FROM rcs.Dossier WHERE Id = @d", greffe);
            cmd.Parameters.AddWithValue("@d", (object?)dossier ?? DBNull.Value);
            var gestion = await cmd.ExecuteScalarAsync(ct) as string ?? throw new InvalidDataException("la demande n'a pas de dossier : pas de Kbis.");
            pieces.Add(new("KB", "Kbis", await kbis(gestion) ?? throw new InvalidDataException("le Kbis ne se compose pas.")));
        }
        // La lettre (ANOTIF_1_IMP), la facture si la demande en a une, ou la lettre de refus (ARECLARET sauf _2_IMP) : le document produit de la demande.
        var (type, libelle, filtre) = refusee ? ("CO", "Lettre de refus", "e.DMNED_CODE_MAQUETTE LIKE '%ARECLARET%' AND e.DMNED_CODE_MAQUETTE <> 'ARECLARET_2_IMP'")
            : reponse ? ("FA", "Facture", "EXISTS (SELECT 1 FROM fac.Facture f JOIN rcs.Demande d ON d.NumeroDemande = f.NumeroDemande WHERE d.Id = e.DMNED_ID_DMND) AND e.DMNED_CODE_MAQUETTE LIKE '%FACT%'")
            : ("NOT", "Lettre de notification", "e.DMNED_CODE_MAQUETTE LIKE '%ANOTIF_1_IMP%'");
        await using var edition = new SqlCommand($"SELECT TOP (1) ISNULL(e.DMNED_NUM_DOCUMENT_EDITION, '') FROM v2.DEMANDE_EDITION e WHERE e.DMNED_ID_DMND = @d AND {filtre} ORDER BY e.DMNED_ID_DMNED DESC", greffe);
        edition.Parameters.AddWithValue("@d", demande);
        if (await edition.ExecuteScalarAsync(ct) is not string numero) return reponse ? pieces : throw new InvalidDataException("la lettre de notification n'est pas demandée.");
        var pdf = await DonneesEdition.FichierGedAsync(greffe, null, numero, ct);
        pieces.Add(new(type, libelle, pdf is not null && FichierGed.Type(pdf) == "application/pdf" ? pdf : throw new InvalidDataException($"{libelle} : le document n'est pas encore produit en PDF.")));
        return pieces;
    }

    // ------------------------------------------------------------------------------------------------ LE XML

    private static readonly XNamespace Xsd = "http://www.w3.org/2001/XMLSchema", Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    /// <summary>NotificationXmlSES et NotificationXmlSESReponse : la meme enveloppe.</summary>
    internal static XElement Enveloppe(string racine, Codes codes, DateTime le, XElement notification)
        => new(racine, new XAttribute(XNamespace.Xmlns + "xsd", Xsd), new XAttribute(XNamespace.Xmlns + "xsi", Xsi), new XElement("version", Version),
            new XElement("emetteur", codes.Client + codes.Abonne), new XElement("destinataire", Destinataire),
            new XElement("dateHeureGenerationXml", le.ToString("s", CultureInfo.InvariantCulture)), new XElement("commentaire", ""), notification);

    /// <summary>Le XML en octets. RIG v2 ecrit nos reponses avec l'encodage dans la declaration, nos notifications sans (AmiSerialisation, relu dans EDI_GREFFE_2025).</summary>
    internal static byte[] Octets(XElement racine)
    {
        foreach (var vide in racine.DescendantsAndSelf().Where(e => !e.IsEmpty && !e.HasElements && e.Value == "").ToList()) vide.RemoveAll();   // « <commentaire /> »
        var octets = DematActes.Octets(racine);
        return racine.Name == "NI_ARREP" ? octets : [.. "<?xml version=\"1.0\"?>"u8, .. octets.AsSpan(octets.AsSpan().IndexOf("?>"u8) + 2)];
    }

    private static XElement? Si(string nom, string? valeur, int longueur = int.MaxValue)
        => string.IsNullOrEmpty(valeur) ? null : new XElement(nom, valeur.Length > longueur ? valeur[..longueur] : valeur);

    private static IEnumerable<XElement> Joints(IReadOnlyList<(string Type, string Nom)> pieces)
        => pieces.Select(p => new XElement("documentJoint", new XElement("typeDocument", p.Type), new XElement("nomFichier", p.Nom), new XElement("formatFichier", "PDF")));

    private static string Jour(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<List<Dictionary<string, object?>>> LireAsync(SqlConnection cn, string sql, object id, CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lignes = new List<Dictionary<string, object?>>();
        while (await r.ReadAsync(ct)) lignes.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r[i] is string s ? s.TrimEnd() : r[i]));
        return lignes;
    }

    /// <summary>NotificationXmlSES._RemplirAdresse.</summary>
    private static async Task<XElement?> AdresseAsync(SqlConnection greffe, string balise, object? idAdresse, CancellationToken ct)
    {
        if (idAdresse is not int id || (await LireAsync(greffe, "SELECT a.*, p.CodeInfogreffe FROM rcs.Adresse a LEFT JOIN ref.Pays p ON p.Code = ISNULL(a.Pays, '') WHERE a.Id = @id", id, ct)).FirstOrDefault() is not { } a) return null;
        var complement = (a["ComplementNumero"] as string)?.ToUpperInvariant() switch { "B" or "BIS" => "B", "T" or "TER" => "T", "Q" or "QUATER" => "Q", "C" or "QUIQUIES" => "C", _ => null };
        return new XElement(balise, Si("numeroVoie", a["NumeroVoie"] as string), Si("complementNumeroVoie", complement), Si("typeVoie", a["TypeVoie"] as string), Si("libelleVoie", a["NomVoie"] as string),
            new XElement("codeInseeCommune", a["CodeInsee"] as string ?? ""), Si("localite", a["Localite"] as string, 50) ?? new XElement("localite", ""), Si("preAdresse", a["PreAdresse"] as string, 200),
            Si("complementAdresse", a["SuiteAdresse"] as string, 200), Si("codePostal", a["CodePostal"] as string), new XElement("codePays", a["CodeInfogreffe"] as string ?? ""),
            Si("boitePostale", a["BoitePostale"] as string), Si("cedex", a["Cedex"] as string));
    }

    // CIVILITE.R_CIVILITE_NIGD de RIG_DEV (lu le 23/12/2026) : la reprise des civilites ne garde pas cette colonne.
    private static string? Civilite(string? c) => c is "M" or "MR" ? "M" : c is "ME" or "MLLE" or "MME" ? c : null;

    /// <summary>NotificationXmlSES.AddNotification : la notification <paramref name="id"/>, identifiee par son flux <paramref name="flux"/>.</summary>
    internal static async Task<(XElement Xml, ParametresV2 Reference)> NotificationAsync(SqlConnection greffe, string codeGreffe, int id, int flux, IReadOnlyList<(string Type, string Nom)> pieces, CancellationToken ct)
    {
        var n = (await LireAsync(greffe, """
            SELECT n.*, a.IdDossier, b.NumeroChrono, b.DateFormalite, d.Siren, d.NumeroGestion, d.TypeRcs, x.NTXDT_DESCRIPTIF,
                (SELECT TOP (1) e.Nom FROM rcs.DemandeLiee e WHERE e.IdAction = a.Id ORDER BY e.NumeroDemande) AS NomDemande
            FROM v2.NOTIFICATION_RCS_XML n JOIN rcs.Action a ON a.Id = n.NTFXML_ID_ACTRC JOIN rcs.Dossier d ON d.Id = a.IdDossier
            LEFT JOIN rcs.InscriptionRegistre b ON b.Id = a.IdInscriptionRegistre LEFT JOIN v2.NOTIFICATION_RCS_XML_DETAIL x ON x.NTXDT_ID_NTXDT = n.NTFXML_ID_NTXDT
            WHERE n.NTFXML_ID_NTFXML = @id
            """, id, ct)).FirstOrDefault() ?? throw new InvalidDataException("aucune inscription reliée à la notification.");
        var destinataire = NotificationsGreffes.GreffeEchange((string)n["NTFXML_CODE_GREFFE"]!);
        if (destinataire == codeGreffe) throw new InvalidDataException($"le greffe destinataire ({destinataire}) est le greffe émetteur.");
        var xml = new XElement("notification", new XElement("identificationNotification", new XElement("codeGreffeEmetteur", codeGreffe), new XElement("identifiant", flux), new XElement("codeGreffeDestinataire", destinataire)));
        if (n["NumeroChrono"] is string chrono)
            xml.Add(new XElement("referenceFormalite", chrono), new XElement("typeDestinataire", n["NTFXML_TYPE_DESTINATAIRE"]), new XElement("dateFormalite", Jour((DateTime)n["DateFormalite"]!)));
        foreach (var e in await LireAsync(greffe, "SELECT * FROM v2.TYPE_NOTIFICATION_RCS_XML WHERE TYPNXL_ID_NTFXML = @id ORDER BY TYPNXL_ID_TYPNXL", id, ct))
            xml.Add(new XElement("typeNotification", new XElement("evenement", e["TYPNXL_TYPE_NOTIFICATION_EDI"]), new XElement("dateEffet", Jour((DateTime)e["TYPNXL_DATE_EFFET"]!)),
                Si("typeEtablissement", e["NTFXML_TYPE_ETABLISSEMENT"] as string), Si("sortActivite", e["TYPNXL_SORT_ACTIVITE"] as string),
                e["TYPNXL_GREFFE_ETAB_ORIGINE"] is string { Length: > 0 } origine ? new XElement("etablissementOrigine", new XElement("greffe", origine), await AdresseAsync(greffe, "adresse", e["TYPNXL_ID_ADRBS_ETAB_ORIGINE"], ct)) : null));
        xml.Add(await DossierAsync(greffe, (int)n["IdDossier"]!, n["Siren"] as string, (string)n["NumeroGestion"]!, ct), Si("texteMention", n["NTFXML_TEXTE_MENTION"] as string), Si("commentaire", n["NTXDT_DESCRIPTIF"] as string, 500));
        if (n["NTFXML_ID_NTXMDT"] is int mandataire && (await LireAsync(greffe, "SELECT * FROM v2.NOTIFICATION_RCS_XML_MANDATAIRE WHERE NTXMDT_ID_NTXMDT = @id", mandataire, ct)).FirstOrDefault() is { } m)
            xml.Add(new XElement("mandataire", m["NTXMDT_NOM"] is string { Length: > 0 } nom
                        ? new XElement("mandatairePersonnePhysique", Si("civilite", Civilite(m["NTXMDT_CIVILITE"] as string)), new XElement("nom", nom), new XElement("prenom", m["NTXMDT_PRENOM"] ?? ""))
                        : new XElement("mandatairePersonneMorale", new XElement("denomination", m["NTXMDT_NOM_MANDATAIRE"] ?? "")),
                    await AdresseAsync(greffe, "adresseMandataire", m["NTXMDT_ID_ADRBS"], ct)),
                new XElement("destinatairePaiement", m["NTXMDT_DESTINATAIRE_PAIEMENT"]));
        xml.Add(Joints(pieces));
        return (xml, new ParametresV2().Fixer("GreffeDesti", destinataire).Fixer("IdGroupNotif", Convert.ToString(n["NTFXML_ID_ACTRC"], CultureInfo.InvariantCulture)).Fixer("Deno", n["NomDemande"] as string ?? "")
            .Fixer("NumGestion", (string)n["NumeroGestion"]!).Fixer("Siren", n["Siren"] as string ?? "???"));
    }

    private static async Task<XElement> DossierAsync(SqlConnection greffe, int dossier, string? siren, string gestion, CancellationToken ct)
    {
        var xml = new XElement("dossier", new XElement("siren", siren ?? ""));
        async Task<XElement> Adresse(string balise, string sql) => await AdresseAsync(greffe, balise, (await LireAsync(greffe, sql, dossier, ct)).FirstOrDefault()?["Adresse"], ct)
            ?? throw new InvalidDataException($"le dossier {gestion} n'a pas d'adresse.");
        if ((await LireAsync(greffe, "SELECT TOP (1) p.*, f.CodeInfogreffe FROM rcs.InscritMoral p LEFT JOIN ref.FormeJuridique f ON f.Code = p.FormeJuridique WHERE p.IdDossier = @id", dossier, ct)).FirstOrDefault() is { } pm)
            xml.Add(new XElement("personneMorale", new XElement("denomination", pm["Denomination"] ?? ""), string.IsNullOrWhiteSpace(pm["Sigle"] as string) ? null : new XElement("sigle", pm["Sigle"]),
                new XElement("formeJuridique", pm["CodeInfogreffe"] ?? ""),
                await Adresse("adresseSiege", "SELECT TOP (1) IdAdresse AS Adresse FROM rcs.Etablissement WHERE TypeAdresse IN ('SPM', 'HRM') AND EstSupprime = 0 AND IdDossier = @id")));
        else if ((await LireAsync(greffe, "SELECT TOP (1) * FROM rcs.InscritPhysique WHERE IdDossier = @id", dossier, ct)).FirstOrDefault() is { } pp)
            xml.Add(new XElement("personnePhysique", new XElement("nom", pp["Patronyme"] ?? ""), new XElement("prenoms", pp["Prenoms"] ?? ""), Si("nomUsage", pp["NomUsage"] as string),
                Si("pseudonyme", pp["Pseudonyme"] as string),
                // EtablissementPremierEtblsRessort : le referent d'une personne physique.
                await Adresse("adresseEtablissement", """
                    SELECT TOP (1) IdAdresse AS Adresse FROM rcs.Etablissement WHERE TypeAdresse IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM') AND EstSupprime = 0
                    AND (CodeGreffe IS NULL OR CodeGreffe = (SELECT CodeGreffePourAdresse FROM ref.InformationGreffe)) AND IdDossier = @id
                    ORDER BY CASE WHEN TypeAdresse IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN TypeAdresse = 'EC' THEN 2 ELSE 3 END, Ordre
                    """)));
        else throw new InvalidDataException($"le dossier {gestion} n'a pas d'inscrit.");
        return xml;
    }

    /// <summary>NotificationXmlSESReponse.AddNotifCT : « T » traitee ou « R » refusee, avec la facture de la demande.</summary>
    internal static async Task<(XElement Xml, ParametresV2 Reference)> ReponseAsync(SqlConnection greffe, SqlConnection commune, SqlTransaction? tx, string codeGreffe, int id, bool refusee,
        IReadOnlyList<(string Type, string Nom)> pieces, CancellationToken ct, string origine = NotificationsGreffes.Rcs)
    {
        var n = (await LireAsync(greffe, """
            SELECT n.*, d.Nom AS DMND_NOM, f.NumeroFacture AS FACTU_NUMERO_FACTURE, f.DateFacture AS FACTU_DATE_CREATION, f.MontantTtc AS FACTU_MONTANT_TTC FROM v2.DEMAT_NOTIF n JOIN rcs.Demande d ON d.Id = n.DMTNTF_ID_DMND
            OUTER APPLY (SELECT TOP (1) * FROM fac.Facture x WHERE x.NumeroDemande = d.NumeroDemande) f WHERE n.DMTNTF_ID_DMTNTF = @id
            """, id, ct)).FirstOrDefault() ?? throw new InvalidDataException("la demande de la notification est introuvable.");
        var destinataire = NotificationsGreffes.GreffeEchange(n["DMTNTF_CODE_GREFFE_EMETTEUR"] as string ?? "");
        // La notification d'origine doit etre celle de ce greffe : on ne repond pas a la place d'un autre (NotificationReponseExtraireRig).
        var recue = (await LireAsync(commune, $"SELECT Flux FROM edi.FluxEntrant WHERE CodeEdi = '{origine}' AND Etat = 2 AND RigId = @id AND CodeGreffe = '" + codeGreffe.Replace("'", "''") + "'", id, ct, tx)).FirstOrDefault()?["Flux"] as byte[]
            ?? throw new InvalidDataException("le flux reçu de la notification initiale est introuvable (reçue par RIG v2 ?).");
        if (XElement.Load(new MemoryStream(recue)).Element("notification")?.Element("identificationNotification")?.Element("codeGreffeEmetteur")?.Value is var emetteur && emetteur != destinataire)
            throw new InvalidDataException($"le greffe émetteur de la notification initiale ({emetteur}) n'est pas le destinataire de la réponse ({destinataire}).");
        var rejet = n["DMTNTF_MOTIF_REJET"] as string;
        var xml = new XElement("notification", new XElement("identificationNotification", new XElement("codeGreffeEmetteur", destinataire), new XElement("identifiant", n["DMTNTF_IDENTIFIANT"]), new XElement("codeGreffeDestinataire", codeGreffe)),
            new XElement("statutNotification", refusee ? "R" : "T"), Si("LibelleRejet", rejet, 200), Joints(pieces),
            n["FACTU_NUMERO_FACTURE"] is string facture ? new XElement("facture", new XElement("numeroFacture", facture), new XElement("dateFacture", Jour((DateTime)n["FACTU_DATE_CREATION"]!)),
                new XElement("montantFacture", Convert.ToDecimal(n["FACTU_MONTANT_TTC"] ?? 0m, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.GetCultureInfo("fr-FR")))) : null);
        var reference = new ParametresV2().Fixer("GreffeDesti", destinataire).Fixer("Statut", refusee ? "R" : "T");
        if (refusee) reference.Fixer("Rejet", rejet ?? "");
        return (xml, reference.Fixer("Deno", (n["DMND_NOM"] as string ?? "").Replace("Notification ", "")).Fixer("NumGestion", n["DMTNTF_NUM_GESTION"] as string ?? "").Fixer("Siren", n["DMTNTF_SIREN"] as string ?? "")
            .Fixer("NumForma", n["DMTNTF_REFERENCE_FORMALITE"] as string ?? ""));
    }
}

using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES DEPOTS DES ADMINISTRATEURS ET MANDATAIRES JUDICIAIRES (EDI AJMJ, AjmjEdiEntrant.cs de RIG v2 ; lot 15 du plan-9ec7f16d).
/// Le zip du coffre-fort (« infoWebService.xml », puis chaque document et sa description) devient un flux par document. L'integration ouvre l'affaire
/// « DOC COFFRE » et sa demande DCOFFRE qualifiee, que l'ecran « Dépôts au coffre-fort » traite, la fiche DEMAT_CFEC_AJMJ, et range le document dans
/// la GED. Un document en zip porte une fiche de depot (type, numero du deposant) ; son SIREN doit etre celui du coffre.
/// Un depot Word ou image attend en erreur : RIG v2 le convertit avec Word sur le poste, le serveur V3 n'a pas de convertisseur.
/// La lecture du coffre (service web Infogreffe : AJMJ_WSINFOG_NONLU, _VERIF) est dans <see cref="CoffreMandataires"/> ; un zip depose dans le dossier de reception est pris aussi.
/// Eteint par defaut : <see cref="CleGreffes"/>.
/// </summary>
public static class DematMandataires
{
    public const string Code = "AJMJ", CleGreffes = "Echanges:DepotsMandataires:Greffes";
    private const string Infos = "infoWebService.xml";

    public static IEnumerable<string> Attente(string dossier, string greffe)
        => Directory.Exists(Path.Combine(dossier, Code)) ? Directory.EnumerateFiles(Path.Combine(dossier, Code), greffe + "*.zip").Order(StringComparer.OrdinalIgnoreCase) : [];

    public static Task<bool> EnAttenteAsync(SqlConnection cn, string greffe, CancellationToken ct) => FluxEntrants.FluxAIntegrerAsync(cn, Code, greffe, ct);

    private static string? T(XElement? e, string champ) => e?.Element(champ)?.Value;

    private static string? Meta(XElement document, string code)
        => document.Elements("metadonnee").FirstOrDefault(m => T(m, "codeMetadonnees") == code) is { } m ? T(m, "valeurMetadonnees") ?? "" : null;

    private static XElement Lire(byte[] xml)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return XElement.Load(lecteur);
    }

    private static DateTime Jour(string? v)
        => DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw new InvalidDataException("Date de dépôt absente ou illisible.");

    // ------------------------------------------------------------------------------------------------ RECEVOIR

    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] zip, string? origine, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) 1 FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @c AND Nom = @n AND Etat IN (1, 2)", commune, tx))
        {
            deja.Parameters.AddWithValue("@c", Code);
            deja.Parameters.AddWithValue("@n", nom);
            if (await deja.ExecuteScalarAsync(ct) is not null) return new(nom, null, 0, "Dépôt déjà reçu.");
        }
        var id = await FluxEntrants.InscrireFichierAsync(commune, tx, Code, nom, "ZIP", zip, EtatsFichierEntrant.Recu, DateTime.Now, origine, null, null, ct);
        await tx.SaveAsync("flux", ct);
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            var infos = InpiFormalites.Extraire(archive, Infos);
            // <listeDocuments> est une liste d'elements « document » ou une liste a plat, selon le serialiseur : le document est ce qui a un docId.
            var documents = Lire(infos).Descendants().Where(e => e.Element("docId") is not null).ToList();
            if (documents.Count == 0) throw new InvalidDataException("Aucun document dans le fichier.");
            foreach (var d in documents)
            {
                var docId = T(d, "docId")!;
                var description = Lire(InpiFormalites.Extraire(archive, $"{Path.GetFileNameWithoutExtension(T(d, "nom"))}_{docId}_description.xml")).Elements("document").ToList();
                if (description.Count != 1) throw new InvalidDataException("On ne gère qu'un document par dépôt.");
                var extension = Path.GetExtension(T(description[0], "nomDocumentReel") ?? "").ToLowerInvariant();
                var contenu = InpiFormalites.Extraire(archive, T(description[0], "nomDocumentZip") ?? "");
                var affaire = Meta(d, "NUMERO_AFF") is { } a ? $" ({a})" : "";
                var reference = $"déposant : {T(d, "nomCoffreEmetteur")}{affaire}, date dépôt : {Jour(T(d, "dateDepot")).ToString(CultureInfo.GetCultureInfo("fr-FR"))}";
                var seul = new XElement("type_document", d.Elements());
                var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, id, Code, greffe, "XML", DematActes.Octets(seul), null, FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), DateTime.Now, ct);
                await FluxEntrants.AjouterPieceAsync(commune, tx, flux, docId + extension, extension == ".zip" ? "ZIP" : extension == ".pdf" ? "PDF" : "AUTRE", null, contenu, DateTime.Now, ct);
                if (extension is not (".zip" or ".pdf"))
                    await FluxEntrants.ModifierFluxAsync(commune, tx, flux, EtatsFluxEntrant.ErreurIntegration, null, AConvertir(extension), ct);
            }
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.Traite, null, DateTime.Now, infos, Infos, ct);
            await tx.CommitAsync(ct);
            return new(nom, id, documents.Count, null);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            // Un document illisible refuse tout le fichier, comme la transaction « T_EDI_AJMJ_FL » de RIG v2.
            await tx.RollbackAsync("flux", CancellationToken.None);
            var motif = e is InvalidDataException ? e.Message : "XML illisible.";
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.ErreurTraitement, motif, DateTime.Now, null, null, ct);
            await tx.CommitAsync(ct);
            return new(nom, null, 0, motif);
        }
    }

    private static string AConvertir(string extension) => $"Le dépôt « {extension} » doit être converti en PDF avant d'être intégré.";

    // ------------------------------------------------------------------------------------------------ INTEGRER

    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection greffe, string codeGreffe, DistributeurNumeros numeros, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, Code, codeGreffe, ct))
        {
            var maintenant = DateTime.Now;
            var (id, reference, erreur) = ((int?)null, flux.Reference, (string?)null);
            await using var tx = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
            var g = new GesteEnCours(greffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant, numeros);
            try
            {
                (id, reference) = await CreerAsync(g, flux, ct);
                await tx.CommitAsync(ct);
            }
            catch (Exception e) when (e is SqlException or InvalidDataException or InvalidOperationException or XmlException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                erreur = e is SqlException sql ? $"Écriture du dépôt impossible (SQL {sql.Number})." : e is XmlException ? "XML illisible." : e.Message;
                erreurs.Add($"Dépôt d'un mandataire, flux {flux.Id} : {erreur}");
            }
            await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, id, reference, erreur, maintenant, ct);
        }
        return erreurs;
    }

    private static async Task<(int Id, string? Reference)> CreerAsync(GesteEnCours g, FluxEntrantAIntegrer flux, CancellationToken ct)
    {
        var d = Lire(flux.Flux!);
        var docId = T(d, "docId")!;
        await using (var r = await g.LireAsync("SELECT TOP (1) CFECAJ_ID_CFECAJ FROM v2.DEMAT_CFEC_AJMJ WITH (UPDLOCK, HOLDLOCK) WHERE CFECAJ_ID_DOC_COFFRE = @i", ct, new SqlParameter("@i", docId)))
            if (await r.ReadAsync(ct)) throw new InvalidDataException($"Impossible d'intégrer le document AJMJ car il existe déjà un enregistrement pour le document d'id coffre {docId} (id RIG {r.GetInt32(0)}).");
        var piece = flux.Pieces.SingleOrDefault() ?? throw new InvalidDataException("Impossible de traiter le flux car il n'y a pas de pièce jointe");
        var (nom, contenu) = (T(d, "nom") ?? "", piece.Contenu);
        var (affaire, siren, deposeLe) = (Meta(d, "NUMERO_AFF"), Meta(d, "NUM_SIREN"), Jour(T(d, "dateDepot")));
        string? type = null, numeroDeposant = null;
        if (piece.Type == "ZIP") (nom, contenu, type, numeroDeposant) = Fiche(piece.Contenu, siren);
        else if (piece.Type != "PDF") throw new InvalidDataException(AConvertir(Path.GetExtension(piece.Nom)));
        Plieuse.VerifierPdf(contenu);
        var guid = await NotificationsReponses.RangerAsync(g, piece.Type == "ZIP" ? nom : piece.Nom, "pdf", contenu, ct);

        var (demande, refus) = await CreationV2.CreerDemandeAsync(g, "DCOFFRE", CreationV2.EtatQualifiee, ct);
        if (demande is null) throw new InvalidOperationException(refus);
        var (_, motif) = await CreationV2.EnregistrerDemandeAsync(g, demande.Id, "DCOFFRE", CreationV2.EtatQualifiee, ct, modeArrivee: "EDI");
        if (motif is not null) throw new InvalidOperationException(motif);
        await g.EcrireAsync("""
            DECLARE @idAgent int = (SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id);
            UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = 'DOC COFFRE', AFFRE_ID_UTLST_CREATION = @idAgent WHERE AFFRE_ID_AFFRE = @affaire;
            UPDATE rcs.Demande SET Nom = LEFT(@nom, 255), NumeroIndicatif = LEFT(@numero, 14), EstArriveeSaisie = 1, EstEnCours = 0, Etat = 'Q', IdCompte = (SELECT TOP (1) Id FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id),
                NomAgent = ISNULL((SELECT TOP (1) Nom FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id), @agent) WHERE Id = @id;
            """, ct, new SqlParameter("@agent", DematComptesAnnuels.AgentEdi), new SqlParameter("@affaire", demande.IdAffaire), new SqlParameter("@id", demande.Id), new SqlParameter("@numero", affaire ?? ""),
            new SqlParameter("@nom", $"{affaire} réception dépôt coffre : {nom}, {Meta(d, "NOM_AFF")}"));
        var id = await g.InsererAsync("v2.DEMAT_CFEC_AJMJ", "CFECAJ_ID_CFECAJ", new Dictionary<string, object?>
        {
            ["CFECAJ_DATE_CREATION"] = g.Maintenant, ["CFECAJ_DEMAT_ETAT"] = "1", ["CFECAJ_ID_DOC_COFFRE"] = docId, ["CFECAJ_NOM_DOCUMENT"] = nom, ["CFECAJ_DATE_DEPOT"] = deposeLe,
            ["CFECAJ_NOM_DEPOSANT"] = T(d, "userTag"), ["CFECAJ_COFFRE_DEPOSANT"] = T(d, "nomCoffreEmetteur"), ["CFECAJ_NUMERO_AFF"] = affaire, ["CFECAJ_NUM_SIREN"] = siren, ["CFECAJ_TYPE_DOC"] = Meta(d, "TYPE_DOC"),
            ["CFECAJ_NOM_AFF"] = Meta(d, "NOM_AFF"), ["CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT"] = type, ["CFECAJ_NUM_AFF_DEPOSANT"] = numeroDeposant, ["CFECAJ_ID_DMND"] = demande.Id, ["CFECAJ_GUID_VIDIGED"] = guid.ToString("D")
        }, ct);
        var reference = $"{demande.Numero}, {flux.Reference}{(type is null ? "" : ", type : " + type)}{(numeroDeposant is null ? "" : ", n°aff déposant : " + numeroDeposant)}";
        return (id, FluxEntrants.Couper(reference, FluxEntrants.LongueurReference));
    }

    /// <summary>Le document et sa fiche de depot (_IntegrationDepot) : un XML et un PDF, pas davantage.</summary>
    private static (string Nom, byte[] Contenu, string? Type, string? Numero) Fiche(byte[] zip, string? siren)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        List<ZipArchiveEntry> De(string extension) => [.. archive.Entries.Where(e => Path.GetExtension(e.Name).Equals(extension, StringComparison.OrdinalIgnoreCase))];
        var (xml, pdf, word) = (De(".xml"), De(".pdf"), De(".docx"));
        if (xml.Count != 1 || pdf.Count + word.Count != 1)
            throw new InvalidDataException($"Le zip d'un dépôt doit contenir une fiche XML et un document : {xml.Count} XML et {pdf.Count + word.Count} document(s) reçus.");
        if (word.Count == 1) throw new InvalidDataException(AConvertir(".docx"));
        var fiche = Lire(InpiFormalites.Extraire(archive, xml[0].FullName));
        var (identification, depot) = (fiche.Element("identification"), fiche.Element("depot"));
        var sienne = T(identification, "numeroSiren") ?? "";
        if (sienne != (siren ?? "")) throw new InvalidDataException($"Le n° siren du coffre ({siren}) est différent du n° siren de la fiche de dépôt ({sienne}).");
        return (pdf[0].Name, InpiFormalites.Extraire(archive, pdf[0].FullName), T(depot, "typeDepot"), T(identification, "numeroProcedureAjMj"));
    }
}

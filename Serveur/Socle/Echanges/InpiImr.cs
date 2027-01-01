using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Schema;
using System.Xml.Serialization;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Echanges.InpiXsd;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LA TRANSMISSION DES DEPOTS A L'INPI (« suppression des doubles originaux », EDI INPI_SUPDOUBLE_DEPOT) -- lot 7 du plan-e9308773,
// 19/12/2026. C'est elle qui ecrit INPI_TRANS_DEPOT_IMR (25 879 transmissions depuis 2025 dans RIG_DEV) : chaque acte ou bilan depose
// au greffe part a l'INPI, son PDF et son bordereau, par la plateforme Extelia. EdiImrINPI (fichiers CSV « IMR ») n'a jamais marque un
// depot envoye dans la copie de dev (ACTDP_INPI_ETAT_DATA = 2 : 0 ligne, 1 205 restent a 1 depuis 2019) : ce n'est pas ce flux-la qui part.
//
// La V2 (D:\RigApplication\Source\Edi\DLL\EdiMetier\EdiINPISupDoubleOrig) :
//   - EXTRAIRE (InpiSupdoubleDepot\INPISupDoubleOrigDepotEdiSortant.cs:29-180) : chaque acte depose « a envoyer » (ACTDP_INPI_ETAT = 1,
//     requete :201-226) devient un FLUX_SORTANT dont le contenu est la demande d'archivage (Xsd\INPISupDoubleOrigDemandeArchivageXml.cs),
//     avec deux pieces : le bordereau XML (Xsd\INPISupDoubleOrigBordereauXml.cs) et la REFERENCE du PDF dans VidiGED (base DEPOT) ; une
//     ligne INPI_TRANS_DEPOT_IMR est ecrite dans la base du greffe et l'acte passe « envoye » (2) ;
//   - CONSTRUIRE (:296-442) : par paquets de 100 flux, un zip Extelia (le XML technique, puis par flux son bordereau et son PDF, page de
//     garde otee) ; ENVOYER (:444-455) : CFT.
// La V3 fait les deux premieres etapes depuis la base V3 du greffe (rcs.ActeDepose, rcs.Depot, rcs.Action, rcs.Dossier,
// rcs.InscritMoral, rcs.InscritPhysique, ref.Civilite, rcs.Etablissement, rcs.Adresse...) et la base commune (edi.FluxSortant, edi.PieceJointeSortant, edi.FichierSortant,
// edi.NumTransmission : Base\migrations\EDI-067_inpi-depots.sql). Elle n'ENVOIE rien : le zip est depose dans Echanges:DossierSortie.
// La V3 conserve la référence DEPOT, mais attend la construction complète avant d'inscrire la transmission.
// Les inscriptions (INPI_SUPDOUBLE_IMR) : InpiInscriptions.cs ; les retours : InpiRetours.cs. NON REPRIS : la reprise d'historique (INPI_SUPDOUBLE_HISTO).
// ============================================================

/// <summary>Les reglages de l'EDI tels que la base EDI de la V2 les porte (EDI_SORTANT, EDI_SORTANT_PARAMETRE, EXTELIA_FICHIER_TYPE,
/// EXTELIA_PLATEFORME_TYPE) ; ceux de chaque greffe : <see cref="GreffeInpi"/>.</summary>
public sealed record ReglagesDepotsInpi(string CodeNumTransmission, string TypeFichier, string Plateforme, string? IdfCft, string Version,
                                        string CodeDestinataire, string SchemaBordereau, string SchemaDemande,
                                        IReadOnlyDictionary<string, GreffeInpi> Greffes);

/// <summary>Un greffe pour Extelia : ses codes client et abonne (CODE_GREFFE de la base EDI : CodeClientExperian, CodeAbonneExperian),
/// son code greffe Extelia, et son identifiant et sa cle de demandeur (EDI_SORTANT_GREFFE : EDSOGR_IDENTIFIANT, EDSOGR_CLE_CRYPTAGE).</summary>
public sealed record GreffeInpi(string CodeClient, string CodeAbonne, string CodeGreffeExtelia, string Identifiant, string CleCryptage);

public sealed record BilanDepotsInpi(int AExtraire, int Extraits, IReadOnlyList<string> Erreurs);

public sealed record FichierInpiConstruit(int Id, string Nom, int Flux, string? Chemin, IReadOnlyList<string> Erreurs);

public static partial class DepotsInpi
{
    public const string CodeEdi = "INPI_SUPDOUBLE_DEPOT";

    /// <summary>Les types de fichier Extelia des pieces (INPISupDoubleOrigDepotEdiSortant.cs:14-15) et du XML technique (ExteliaZip.cs:19).</summary>
    public const string TypePieceJointe = "PIJTE", TypeBordereauXml = "PIJTX", TypeXmlTechnique = "XMLTC";

    /// <summary>MAX_PAQUET_FLUX_SORTANTS (:16) et NB_JOURS_ATTENTE_DEPOT_INPI (:17).</summary>
    public const int FluxParFichier = 100, JoursAttente = 5;

    /// <summary>Le parametre du greffe qui prefixe l'identifiant de versement (_GetIdentifiantVersement, INPISupDoubleOrigBordereauXml.cs:417-431).</summary>
    public const string ParametreVersement = "INPI_SUPDOUBLE_ID_VERSEMENT_ACTES_DEPOSES";

    /// <summary>Le dossier des schemas de la V2 (RigSystem.GetXsdOrXsl(nom, « INPISupDoubleOriginal »)).</summary>
    public const string DossierSchemasParDefaut = @"\\ged2\Schema_RIG_XSD$\INPISupDoubleOriginal";

    // ------------------------------------------------------------------------------------------------------------- EXTRAIRE

    /// <summary>
    /// Les actes a envoyer, _ActeDeposeAExtraire de la V2 (:198-226) : commandables, d'un dossier inscrit, dont le PDF est dans VidiGED,
    /// « a envoyer » (ACTDP_INPI_ETAT = 1), d'un depot non remplace, ni exclu de l'envoi, depuis le 01/09/2012 ; les actes, statuts,
    /// declarations de beneficiaires et prorogations attendent <see cref="JoursAttente"/> jours, les bilans non ; par date de depot.
    /// </summary>
    public static async Task<IReadOnlyList<int>> AExtraireAsync(SqlConnection baseGreffe, DateTime maintenant, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var cmd = new SqlCommand("""
            SELECT a.Id AS ACTDP_ID_ACDPS
            FROM rcs.Depot AS d
            INNER JOIN rcs.Action AS r ON d.Id = r.IdDepot
            INNER JOIN rcs.Dossier AS s ON r.IdDossier = s.Id
            INNER JOIN rcs.ActeDepose AS a ON d.Id = a.IdDepot
            WHERE (a.EstCommandable = 1)
              AND ((d.CategorieDepot IN ('a', 'p', 'd', 'n') AND (@maintenant >= DATEADD(d, @attente, d.DateDepot)))
                   OR (d.CategorieDepot IN ('b', 'k') AND (@maintenant >= d.DateDepot)))
              AND (a.GuidDocument IS NOT NULL)
              AND (d.EstEnvoyeInpi = 0)
              AND (a.EtatInpi = '1')
              AND (d.NumeroDepotRemplace IS NULL)
              AND (d.DateDepot >= '20120901')
            ORDER BY d.DateDepot, a.IdDepot;
            """, baseGreffe) { CommandTimeout = 300 };
        cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
        cmd.Parameters.Add(new SqlParameter("@attente", SqlDbType.Int) { Value = JoursAttente });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    // L'acte reste à 1 jusqu'au ZIP. Un flux prêt attend sa construction, sans seconde extraction.
    internal static async Task<IReadOnlyList<int>> RestantsAsync(SqlConnection baseGreffe, SqlConnection commune,
        string greffe, DateTime maintenant, CancellationToken ct)
        => await SansFluxPretAsync(commune, CodeEdi, greffe, await AExtraireAsync(baseGreffe, maintenant, ct), ct);

    private static async Task<IReadOnlyList<int>> SansFluxPretAsync(SqlConnection commune, string codeEdi, string greffe, IReadOnlyList<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return ids;
        await using var cmd = new SqlCommand("""
            SELECT RigId FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g
              AND Etat = @extrait AND IdFichier IS NULL AND RigId IS NOT NULL
            """, commune);
        cmd.Parameters.AddWithValue("@edi", codeEdi);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@extrait", EtatsFluxSortant.Extrait);
        var prets = new HashSet<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) prets.Add(r.GetInt32(0));
        return [.. ids.Except(prets)];
    }

    /// <summary>
    /// ExtraireRig(greffe) de la V2 (:23-40) : chaque acte a envoyer devient un flux (<see cref="ExtraireActeAsync"/>). Un acte en echec
    /// n'arrete pas les autres ; ses erreurs sont rendues (la V2 les journalise et les envoie par courriel a l'administrateur de l'EDI).
    /// </summary>
    public static async Task<BilanDepotsInpi> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune,
                                                            string greffe, ReglagesDepotsInpi reglages, Func<DateTime> maintenant, CancellationToken ct)
    {
        var ids = await RestantsAsync(baseGreffe, commune, greffe, maintenant(), ct);
        var erreurs = new List<string>();
        var extraits = 0;
        foreach (var id in ids)
            if (await ExtraireActeAsync(baseGreffe, commune, ouvrirCommune, greffe, id, reglages, maintenant, erreurs, ct)) extraits++;
        if (extraits != ids.Count)
            erreurs.Add($"Le nombre de documents traités {extraits} est différent du nombre à traiter {ids.Count} pour le greffe {greffe}");
        return new BilanDepotsInpi(ids.Count, extraits, erreurs);
    }

    /// <summary>
    /// ExtraireRig(greffe, idActeDepose) de la V2 (:41-180), dans l'ordre : le flux (repris s'il en reste un d'un essai precedent, pieces
    /// effacees : FluxSortant.CreateFluxSortant), un numero de transmission, le bordereau valide par son schema, la reference du PDF, la
    /// demande d'archivage dans le flux. La transmission attend le PDF et le ZIP valides. Une erreur
    /// est ECRITE dans le flux (etat 6, comme SetErreurExtraction) ; une exception annule tout (aucun flux), l'acte reste a envoyer.
    /// </summary>
    public static async Task<bool> ExtraireActeAsync(SqlConnection baseGreffe, SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune,
                                                     string greffe, int idActe, ReglagesDepotsInpi reglages,
                                                     Func<DateTime> maintenant, List<string> erreurs, CancellationToken ct)
    {
        var acte = await LireActeAsync(baseGreffe, idActe, ct);
        if (acte is null)
        {
            erreurs.Add($"Impossible de charger l'acte déposé d'id {idActe} sur le greffe {greffe}");
            return false;
        }
        return await ExtraireDocumentAsync(commune, ouvrirCommune, Depots, greffe, new(idActe, $"Acte déposé {idActe}", acte.GuidVidiged, $"Le GUID de l'acte déposé d'id. {idActe} est null.",
            () => BordereauAsync(baseGreffe, acte, greffe, reglages, ct),
            (idFlux, bordereau, pdf, le) => (Demande(acte, Codes(reglages, greffe), reglages, idFlux, bordereau, pdf, greffe, le), null),
            // Les references du flux (FDDA 16523, :138-145).
            r => r.Fixer("Depot", acte.NumeroDepot).Fixer("Dossier", acte.NumeroGestion).Fixer("Siren", acte.Siren).Fixer("Piece", acte.AbregePiece + " (" + acte.LibelleAbregePiece + ")")),
            reglages, maintenant, erreurs, ct);
    }

    /// <summary>Un document à transmettre : ses trois morceaux propres (bordereau, demande, références) ; le reste est commun aux dépôts et aux inscriptions.</summary>
    private sealed record DocumentInpi(int Id, string Nom, string Guid, string SansGuid, Func<Task<(type_fichierBordereau? Bordereau, string? Message)>> Bordereau,
        Func<int, string, string, DateTime, (type_fichierDemandeArchivageCentralisationDocument? Demande, string? Message)> Demande, Action<ParametresV2> References);

    /// <summary>Ce qui distingue les deux transmissions : l'EDI, la base de la GED, la lecture du PDF, l'état « envoyé » dans la base du greffe et la colonne de INPI_TRANS_DEPOT_IMR.</summary>
    private sealed record GenreInpi(string CodeEdi, string BaseGed, string Colonne, string SqlEnvoye,
        Func<SqlConnection, int, Guid, type_demandeArchivageCentralisation, CancellationToken, Task<byte[]>> LirePdf);

    private static readonly GenreInpi Depots = new(CodeEdi, "DEPOT", "IdActeDepose", """
        UPDATE rcs.ActeDepose SET EtatInpi = '2'
        WHERE Id = @a AND GuidDocument = @guid AND EtatInpi = '1';
        IF @@ROWCOUNT <> 1 THROW 50001, 'Acte modifié depuis son extraction.', 1;
        """, async (baseGreffe, idActe, guid, _, ct) =>
        {
            var (original, garde) = await ReprisePiecesDepot.LireAsync(baseGreffe, idActe, guid, ct);
            return garde ? SansPremierePage(original) : original;
        });

    private static async Task<bool> ExtraireDocumentAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, GenreInpi genre, string greffe, DocumentInpi document,
        ReglagesDepotsInpi reglages, Func<DateTime> maintenant, List<string> erreurs, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        try
        {
            var creeLe = maintenant();
            var idFlux = await FluxSortants.EcrireAsync(commune, tx, genre.CodeEdi, greffe, document.Id, EtatsFluxSortant.Extrait, null, "XML", null, null, creeLe, ct);
            await ExecuterAsync(commune, tx, "DELETE FROM edi.PieceJointeSortant WHERE IdFlux = @f;", ct, ("@f", idFlux));
            // Le flux repris garde son contenu d'avant tant qu'aucun n'est ecrit (la V2 ne le touche pas) ; la reference est ecrite a la fin.
            var codes = Codes(reglages, greffe);
            var numero = await GenererNumeroTransmissionAsync(ouvrirCommune, reglages.CodeNumTransmission, greffe, ct);
            var dateGeneration = maintenant();
            var fichier = NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, dateGeneration, reglages.TypeFichier, -1, reglages.Plateforme, "pdf");
            string? erreur = null;
            var references = new ParametresV2();
            var (bordereau, messageBordereau) = await document.Bordereau();
            if (bordereau is not null)
            {
                var nomBordereau = Sequence(fichier, 1, TypeBordereauXml, "xml");
                var (octets, invalide) = DocumentBordereau(bordereau, reglages.SchemaBordereau);
                await AjouterPieceAsync(commune, tx, idFlux, nomBordereau, "XML", octets, null, null, null, ct);
                if (invalide is null)
                {
                    if (document.Guid != "")
                    {
                        var nomPdf = Sequence(fichier, 1, TypePieceJointe, "pdf");
                        await AjouterPieceAsync(commune, tx, idFlux, nomPdf, "PDF", null, genre.BaseGed, document.Guid, greffe, ct, dateGeneration: maintenant());
                        // Le constructeur de INPISupDoubleOrigDemandeXml (:18-46) : le schema, l'identifiant et la cle du greffe.
                        var technique = !File.Exists(reglages.SchemaDemande) ? "Le schéma validateur XSD de la demande de centralisation pour archivage est inaccessible ou introuvable."
                            : codes.Identifiant == "" ? $"L'identifiant du greffe {greffe} est vide."
                            : codes.CleCryptage == "" ? $"La clé de cryptage du greffe {greffe} est vide." : null;
                        if (technique is null)
                        {
                            (var demande, erreur) = document.Demande(idFlux, nomBordereau, nomPdf, maintenant());
                            if (demande is not null)
                            {
                                (var flux, erreur) = DocumentDemandeFlux(demande, reglages.SchemaDemande);
                                await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Flux = @x WHERE Id = @f;", ct, ("@x", flux), ("@f", idFlux));
                            }
                        }
                        else erreur = $"Erreur durant la création du document technique correspondant au flux sortant d'id. {idFlux} : {technique}";
                    }
                    else erreur = document.SansGuid;
                }
                else erreur = invalide;
            }
            else erreur = "Erreur de création du bordereau XML : " + messageBordereau;
            document.References(references);
            await ExecuterAsync(commune, tx, """
                UPDATE edi.FluxSortant SET Reference = @ref, Etat = @etat, Erreur = @err WHERE Id = @f;
                """, ct, ("@ref", FluxEntrants.Couper(references.ToString(), FluxEntrants.LongueurReference)),
                ("@etat", erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction), ("@err", erreur), ("@f", idFlux));
            await tx.CommitAsync(ct);
            if (erreur is not null) erreurs.Add($"{document.Nom} : {erreur}");
            return true;
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or NullReferenceException or FormatException or ArgumentException or XmlException
                                     or XmlSchemaException or IOException)
        {
            await tx.RollbackAsync(CancellationToken.None);
            erreurs.Add($"Greffe : {greffe} - {document.Nom} : {e.Message}");
            return false;
        }
    }

    // ------------------------------------------------------------------------------------------------------------- CONSTRUIRE

    /// <summary>
    /// ConstruireFichier(greffe) de la V2 (:283-442) : tant qu'il reste des flux extraits du greffe, un zip Extelia par paquet de
    /// <see cref="FluxParFichier"/> : par flux (sequence 2, 3...), son bordereau et son PDF de la GED du greffe, sa page de
    /// garde otee ; puis le XML technique (sequence 1) qui reunit les demandes ; le zip est inscrit, ses flux passent « dans un fichier »
    /// et il est depose dans <paramref name="dossierSortie"/>. Rien n'est envoye.
    /// </summary>
    public static Task<IReadOnlyList<FichierInpiConstruit>> ConstruireAsync(SqlConnection baseGreffe, SqlConnection commune,
        Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe,
        ReglagesDepotsInpi reglages, string? dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
        => ConstruireAsync(Depots, baseGreffe, commune, ouvrirCommune, greffe, reglages, dossierSortie, maintenant, ct);

    private static async Task<IReadOnlyList<FichierInpiConstruit>> ConstruireAsync(GenreInpi genre, SqlConnection baseGreffe, SqlConnection commune,
        Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe,
        ReglagesDepotsInpi reglages, string? dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var fichiers = new List<FichierInpiConstruit>();
        while (true)
        {
            var flux = await AReunirAsync(commune, genre.CodeEdi, greffe, ct);
            if (flux.Count == 0) break;
            fichiers.Add(await ConstruirePaquetAsync(genre, baseGreffe, commune, ouvrirCommune, greffe, reglages, flux, dossierSortie, maintenant, ct));
        }
        return fichiers;
    }

    private static async Task<FichierInpiConstruit> ConstruirePaquetAsync(GenreInpi genre, SqlConnection baseGreffe, SqlConnection commune,
        Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe, ReglagesDepotsInpi reglages,
        IReadOnlyList<(int Id, int? RigId, byte[] Flux)> flux, string? dossierSortie,
        Func<DateTime> maintenant, CancellationToken ct)
    {
        var codes = Codes(reglages, greffe);
        var document = Enveloppe(codes, reglages, maintenant());
        var numero = await GenererNumeroTransmissionAsync(ouvrirCommune, reglages.CodeNumTransmission, greffe, ct);
        var dateGeneration = maintenant();
        var zip = NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, dateGeneration, reglages.TypeFichier, -1, reglages.Plateforme, "zip");
        var entrees = new List<(string Nom, byte[] Octets)>();
        var complets = new List<(int Flux, int Acte, Guid Guid)>();
        var refus = new Dictionary<int, string>();
        var renommees = new List<(int IdPiece, string Nom)>();
        var demandes = new List<type_demandeArchivageCentralisation>();
        var sequence = 2;
        foreach (var (idFlux, rigId, octetsFlux) in flux)
        {
            try
            {
                var pieces = await PiecesAsync(commune, idFlux, ct);
                if (rigId is not int idActe || pieces is not [{ Type: "XML", Contenu: { Length: > 0 } bordereau } xml,
                        { Type: "PDF", Contenu: null } piece]
                    || piece.Base != genre.BaseGed || piece.Greffe != greffe || !Guid.TryParse(piece.GuidVidiged, out var guid))
                    throw new InvalidDataException($"Bordereau ou référence {genre.BaseGed} du greffe absent ou incohérent.");
                if (Valider(bordereau, reglages.SchemaBordereau) is { } motif)
                    throw new InvalidDataException($"Bordereau invalide : {motif}");
                var nomBdxXml = Sequence(zip, sequence, TypeBordereauXml, "XML");
                var nomBdxPdf = Sequence(zip, sequence, TypePieceJointe, "PDF");
                var demande = Lire<type_fichierDemandeArchivageCentralisationDocument>(octetsFlux).demandeArchivageCentralisation[0];
                var pdf = await genre.LirePdf(baseGreffe, idActe, guid, demande, ct);
                demande.infoArchivageCentralisation.infoArchivage.fichierBordereauXml = nomBdxXml;
                demande.infoArchivageCentralisation.infoArchivage.fichierDocument = nomBdxPdf;
                // Ne rien ajouter avant que la paire soit complète, même au milieu d'un paquet.
                demandes.Add(demande);
                entrees.Add((nomBdxXml, bordereau));
                entrees.Add((nomBdxPdf, pdf));
                renommees.Add((xml.Id, nomBdxXml));
                renommees.Add((piece.Id, nomBdxPdf));
                complets.Add((idFlux, idActe, guid));
                sequence++;
            }
            catch (Exception e) when (e is InvalidDataException or IOException or XmlException or ArgumentException or InvalidOperationException or NullReferenceException or IndexOutOfRangeException or PdfReaderException or SqlException)
            {
                var message = $"Erreur lors de l'intégration du flux sortant d'id. {idFlux} dans la construction du fichier sortant : {e.Message}";
                refus[idFlux] = message;
            }
        }
        foreach (var (id, message) in refus)
            await ExecuterAsync(commune, null, """
                UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @message WHERE Id = @id AND IdFichier IS NULL;
                """, ct, ("@etat", EtatsFluxSortant.ErreurIntegration), ("@message", message), ("@id", id));
        if (complets.Count == 0) throw new InvalidDataException(string.Join(Environment.NewLine, refus.Values));
        document.demandeArchivageCentralisation = [.. demandes];
        var nomXmlt = Sequence(zip, 1, TypeXmlTechnique, "xml");
        var (xmlt, invalide) = DocumentTechnique(document, reglages.SchemaDemande);
        if (invalide is not null) throw new InvalidDataException($"XML technique {nomXmlt} invalide : {invalide}");
        entrees.Add((nomXmlt, xmlt));
        var contenu = Zipper(entrees);
        var chemin = dossierSortie is null ? null : Path.Combine(dossierSortie, zip);
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, genre.CodeEdi, "ZIP", reglages.IdfCft, dateGeneration, ct);
        await ExecuterAsync(commune, tx, """
            UPDATE edi.FichierSortant SET Nom = @nom, Contenu = @contenu, Chemin = @chemin, Etat = @etat, NomXmlt = @nomXmlt, Xmlt = @xmlt WHERE Id = @id;
            """, ct, ("@nom", zip), ("@contenu", contenu), ("@chemin", chemin), ("@etat", EtatsFichierSortant.Construit), ("@nomXmlt", nomXmlt),
            ("@xmlt", xmlt), ("@id", idFichier));
        foreach (var (idPiece, nom) in renommees)
            await ExecuterAsync(commune, tx, "UPDATE edi.PieceJointeSortant SET Nom = @n WHERE Id = @p;", ct, ("@n", nom), ("@p", idPiece));
        foreach (var (idFlux, idActe, guid) in complets)
        {
            await ExecuterAsync(baseGreffe, txGreffe, genre.SqlEnvoye, ct, ("@a", idActe), ("@guid", guid));
            var transmission = await TransmissionAsync(baseGreffe, txGreffe, genre.Colonne, idActe, dateGeneration, ct);
            await ExecuterAsync(commune, tx, """
                UPDATE edi.FluxSortant SET Etat = @etat, Erreur = NULL, FichierLe = @le, IdFichier = @fichier,
                       Reference = LEFT(CONCAT('Itdi=', @itdi, ';', Reference), @longueur)
                WHERE Id = @f AND IdFichier IS NULL AND Etat = @extrait;
                IF @@ROWCOUNT <> 1 THROW 50001, 'Flux déjà traité ou modifié.', 1;
                """, ct, ("@etat", EtatsFluxSortant.DansFichier), ("@le", dateGeneration), ("@fichier", idFichier),
                ("@itdi", transmission), ("@longueur", FluxEntrants.LongueurReference), ("@f", idFlux), ("@extrait", EtatsFluxSortant.Extrait));
        }
        if (chemin is not null)
        {
            Directory.CreateDirectory(dossierSortie!);
            var provisoire = chemin + ".tmp";
            await File.WriteAllBytesAsync(provisoire, contenu, ct);
            File.Move(provisoire, chemin, overwrite: true);
        }
        await tx.CommitAsync(ct);
        await txGreffe.CommitAsync(ct);
        return new FichierInpiConstruit(idFichier, zip, complets.Count, chemin, [.. refus.Values]);
    }

    /// <summary>FluxAConcatener(greffe, 100) : les flux extraits de l'EDI pour ce greffe, par date de creation.</summary>
    private static async Task<IReadOnlyList<(int Id, int? RigId, byte[] Flux)>> AReunirAsync(SqlConnection commune, string codeEdi, string greffe, CancellationToken ct)
    {
        var lus = new List<(int, int?, byte[])>();
        await using var cmd = new SqlCommand("""
            SELECT TOP (@n) Id, RigId, Flux FROM edi.FluxSortant WHERE CodeEdi = @edi AND Etat = @extrait AND CodeGreffe = @g ORDER BY CreeLe, Id;
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.Int) { Value = FluxParFichier });
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@extrait", SqlDbType.Int) { Value = EtatsFluxSortant.Extrait });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lus.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? [] : (byte[])r[2]));
        return lus;
    }

    public static async Task<bool> AReunirExisteAsync(SqlConnection commune, string greffe, CancellationToken ct, string codeEdi = CodeEdi)
        => (await AReunirAsync(commune, codeEdi, greffe, ct)).Count > 0;

    // ------------------------------------------------------------------------------------------------------------- L'ACTE ET SON DOSSIER

    /// <summary>Ce que l'echange lit d'un acte depose, de son depot, de son action et de son dossier (ActeDepose, DepotRcs, ActionRcs et
    /// DossierRCS de RigMetier).</summary>
    public sealed record Acte(int Id, int NumOrdre, string AbregePiece, string LibelleAbregePiece, string? AbregeInfogreffe,
        string Description, string GuidVidiged, DateTime DateDepot, string NumeroDepot, string Categorie, bool Confidentiel, bool ResultatConfidentiel,
        bool PresentationSimplifiee, DateTime? DateCloture, int? IdAction, int IdDossier, string NumeroGestion, string? Siren, string TypeRcs);

    private static async Task<Acte?> LireActeAsync(SqlConnection baseGreffe, int idActe, CancellationToken ct)
    {
        // ActeDepose.GetActeDepose, DepotRCS (ACTDP_ID_DPTRC), AbregePiece (ABREGE_PIECE par sa valeur), ActionRCS (GetActionRcsByDepotRcs :
        // ACTION_RCS du depot, ActionRcs.cs:83-94), Dossier (ACTRC_ID_DSRCS), Exercice (DPTRC_ID_EXRCC, DepotRcs.cs:283-295).
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) a.Id AS ACTDP_ID_ACDPS, a.Ordre AS ACTDP_NUM_ORDRE, ISNULL(a.TypeActe, ''), ISNULL(p.Libelle, ''), p.CodeInfogreffe AS R_ABREGEPIEC_INFOGREFFE,
                   ISNULL(a.Description, ''), a.GuidDocument AS ACTDP_GUID_VIDIGED, d.DateDepot AS DPTRC_DATE, ISNULL(d.NumeroDepot, ''), ISNULL(d.CategorieDepot, ''),
                   ISNULL(d.EstConfidentiel, 0), ISNULL(d.EstResultatConfidentiel, 0), ISNULL(d.EstPresentationSimplifiee, 0),
                   e.DateCloture AS EXRCC_DATE_CLOTURE, r.Id, s.Id, s.NumeroGestion, s.Siren, s.TypeRcs, CASE WHEN p.Code IS NULL THEN 0 ELSE 1 END
            FROM rcs.ActeDepose AS a
            INNER JOIN rcs.Depot AS d ON d.Id = a.IdDepot
            INNER JOIN rcs.Action AS r ON r.IdDepot = d.Id
            INNER JOIN rcs.Dossier AS s ON s.Id = r.IdDossier
            LEFT JOIN rcs.TypeActe AS p ON p.Code = a.TypeActe
            LEFT JOIN rcs.Exercice AS e ON e.Id = d.IdExercice
            WHERE a.Id = @a
            ORDER BY r.Id;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.Int) { Value = idActe });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!;
        bool B(int i) => !r.IsDBNull(i) && Convert.ToBoolean(r.GetValue(i), CultureInfo.InvariantCulture);
        // ACTDP_GUID_VIDIGED est un uniqueidentifier : son texte, comme le lit la V2 (Guid.ToString, en minuscules).
        string Guid(int i) => r.IsDBNull(i) ? "" : r.GetValue(i) is System.Guid g ? g.ToString() : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!;
        return new Acte(r.GetInt32(0), r.IsDBNull(1) ? 0 : Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), T(2),
            r.GetInt32(19) == 1 ? T(3) : "", r.GetInt32(19) == 1 ? T(4) : null, T(5), Guid(6), r.GetDateTime(7), T(8), T(9), B(10), B(11), B(12),
            r.IsDBNull(13) ? null : r.GetDateTime(13), r.GetInt32(14), r.GetInt32(15), T(16), r.IsDBNull(17) ? null : r.GetString(17), T(18));
    }

    /// <summary>Le dossier pour le bordereau : PM (INSCRIT_PM) ou PP (INSCRIT_PP), sa denomination, sa forme juridique, son etablissement
    /// referent et l'adresse de celui-ci (DossierRCS.EtablissementReferent, DossierRCS.cs:868-893).</summary>
    private sealed record Dossier(InscritPp? Pp, bool EstPm, string DenominationPm, string? CodeFormeJuridique, string? LibelleFormeJuridique,
                                  bool FormeJuridiqueConnue, AdresseV2? Adresse);

    // RigMetier\_Dossier\DossierRCS.cs:599,615,686-703 et InscritPP.cs:88-117 ; RigMetier\Divers\Metier.cs:329-350.
    // L'abrégé vide d'une civilité connue (ND ou PM) conserve l'espace. Une civilité absente n'a pas de préfixe.
    private sealed record InscritPp(string Nom, string Patronyme, string Prenom, string? Abrege, string Ne)
    {
        public string DesignationAvecCivilite()
        {
            var naissance = Patronyme.Length > 0 && Patronyme != Nom ? Ne + Patronyme : "";
            return (Abrege is null ? "" : Abrege + " ") + (Nom + " " + Prenom + naissance).Trim();
        }
    }

    private static async Task<InscritPp?> LireInscritPpAsync(SqlConnection baseGreffe, int idDossier, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT p.NomUsage AS INSPP_NOM_USAGE, p.Patronyme AS INSPP_PATRONYME, p.Prenom AS INSPP_PRENOM_USAGE, p.Prenoms AS INSPP_PRENOMS_ETAT_CIVIL,
                   c.Code, c.LibelleAbrege, c.EstSexeMasculin, c.EstSexeFeminin
            FROM rcs.InscritPhysique AS p
            LEFT JOIN ref.Civilite AS c ON c.Code = NULLIF(p.Civilite, '')
            WHERE p.IdDossier = @d;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.Int) { Value = idDossier });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        // DBString (RigTools\SQL\DBObject.cs:158-174) traite la chaîne vide comme NULL.
        string Texte(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
        string UsageOu(int usage, int etatCivil) => Texte(usage) is { Length: > 0 } valeur ? valeur : Texte(etatCivil);
        // TableRef\CIVILITE.cs:59-63,109-121. Si les deux indicateurs sont vrais, le masculin est testé en premier.
        var abrege = Texte(4) switch { "" => null, "PM" or "ND" => "", _ => Texte(5) };
        var ne = r[6] is true ? " né " : r[7] is true ? " née " : " né(e) ";
        return new InscritPp(UsageOu(0, 1), Texte(1), UsageOu(2, 3), abrege, ne);
    }

    /// <summary>AdresseBase de RigMetier (ADRESSE\AdresseBase.cs:850-883) : ses lignes et son bureau distributeur.</summary>
    private sealed record AdresseV2(string CodePostal, string Ligne1, string Ligne2, string BureauDistributeur, string Pays);

    private static async Task<Dossier> LireDossierAsync(SqlConnection baseGreffe, int idDossier, string typeRcs, CancellationToken ct)
    {
        var pp = await LireInscritPpAsync(baseGreffe, idDossier, ct);
        string? denomination = null, codeFj = null, libelleFj = null, siegeEtranger = null;
        var fjConnue = false;
        var estPm = false;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) i.Denomination AS INSPM_DENOMINATION_USAGE, f.CodeInfogreffe, f.LibelleDeveloppe, f.SiegeEtranger,
                   CASE WHEN f.Code IS NULL THEN 0 ELSE 1 END
            FROM rcs.InscritMoral AS i LEFT JOIN ref.FormeJuridique AS f ON f.Code = i.FormeJuridique
            WHERE i.IdDossier = @d;
            """, baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.Int) { Value = idDossier });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                estPm = true;
                denomination = r.IsDBNull(0) ? "" : r.GetString(0);
                fjConnue = r.GetInt32(4) == 1;
                codeFj = r.IsDBNull(1) ? "" : r.GetString(1);
                libelleFj = r.IsDBNull(2) ? "" : r.GetString(2);
                siegeEtranger = r.IsDBNull(3) ? "" : Convert.ToString(r.GetValue(3), CultureInfo.InvariantCulture);
            }
        }
        // L'etablissement referent : le siege d'une PM de type 1 dont le siege n'est pas a l'etranger, le premier etablissement du ressort
        // sinon (et pour une PP, un AC, une PM de type 2).
        var type1 = typeRcs == "AC" || (typeRcs.Length > 1 && typeRcs.Substring(1, 1) == "1");
        int? idAdresse = null;
        if (typeRcs != "AC" && estPm && type1)
        {
            var siege = await EtablissementAsync(baseGreffe, """
                SELECT TOP (1) IdAdresse AS IdAdresse, CodeGreffe AS CodeGreffe, CASE WHEN IdAdresse IS NULL THEN 0 ELSE 1 END FROM rcs.Etablissement
                WHERE TypeAdresse IN ('SPM', 'HRM') AND EstSupprime = 0 AND IdDossier = @d;
                """, idDossier, ct);
            // InscritPM.IsSiegeEtranger (InscritPM.cs:124-136) : forme juridique « 1 » (toujours), ou « 2 » et le siege hors de France ou au greffe 9999.
            var etranger = fjConnue && (siegeEtranger == "1" || (siegeEtranger == "2" && siege is not null
                && ((siege.Value.IdAdresse is int ia && await AdresseEtrangereAsync(baseGreffe, ia, ct)) || siege.Value.CodeGreffe == "9999")));
            if (!etranger) idAdresse = siege?.IdAdresse;
            else idAdresse = (await PremierEtablissementRessortAsync(baseGreffe, idDossier, ct))?.IdAdresse;
        }
        else idAdresse = (await PremierEtablissementRessortAsync(baseGreffe, idDossier, ct))?.IdAdresse;
        var adresse = idAdresse is int id ? await AdresseAsync(baseGreffe, id, ct) : null;
        return new Dossier(pp, estPm, denomination ?? "", codeFj, libelleFj, fjConnue, adresse);
    }

    private static async Task<(int? IdAdresse, string? CodeGreffe)?> EtablissementAsync(SqlConnection baseGreffe, string sql, int idDossier, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.Int) { Value = idDossier });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        (int?, string?)? trouve = null;
        while (await r.ReadAsync(ct))   // la V2 garde la DERNIERE ligne lue (DossierRCS.cs:942-945)
            trouve = (r.IsDBNull(0) ? null : Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), r.IsDBNull(1) ? null : r.GetString(1));
        return trouve;
    }

    /// <summary>_LoadEtablissementPremierEtblsRessort (DossierRCS.cs:934-950), sa requete telle quelle sur rcs.Etablissement et ref.InformationGreffe.</summary>
    private static Task<(int? IdAdresse, string? CodeGreffe)?> PremierEtablissementRessortAsync(SqlConnection baseGreffe, int idDossier, CancellationToken ct)
        => EtablissementAsync(baseGreffe, """
            SELECT TOP 1 IdAdresse AS IdAdresse, CodeGreffe AS CodeGreffe FROM rcs.Etablissement WHERE TypeAdresse IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM')
            AND EstSupprime = 0 AND (CodeGreffe IS NULL OR CodeGreffe = (SELECT CodeGreffePourAdresse FROM ref.InformationGreffe))
            AND IdDossier = @d
            ORDER BY CASE WHEN TypeAdresse IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN TypeAdresse = 'EC' THEN 2 ELSE 3 END, Ordre;
            """, idDossier, ct);

    /// <summary>AdresseBase.isEtrangere (AdresseBase.cs:842-846) : un pays connu autre que la France (le pays vide est la France).</summary>
    private static async Task<bool> AdresseEtrangereAsync(SqlConnection baseGreffe, int idAdresse, CancellationToken ct)
        => !await ExisteAsync(baseGreffe, """
            SELECT 1 FROM rcs.Adresse AS a JOIN ref.Pays AS p ON p.Code = a.Pays WHERE a.Id = @d AND (p.Code = 'FRA' OR p.Code = '');
            """, idAdresse, ct);

    private static async Task<AdresseV2?> AdresseAsync(SqlConnection baseGreffe, int idAdresse, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT a.NumeroVoie, a.ComplementNumero, a.TypeVoie, t.Libelle, CASE WHEN t.Code IS NULL THEN 0 ELSE 1 END,
                   a.NomVoie, a.BoitePostale, a.SuiteAdresse, a.Localite, a.Cedex, a.CodePostal, a.Pays
            FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie WHERE a.Id = @a;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.Int) { Value = idAdresse });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string T(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
        // Ligne1 (:860-868) : numero, complement, type de voie (son libelle ecran s'il est connu), nom ; les blancs multiples reduits a un.
        var ligne1 = (T(0) + " " + T(1) + " " + (r.GetInt32(4) == 1 ? T(3) : T(2)) + " " + T(5)).Trim();
        ligne1 = System.Text.RegularExpressions.Regex.Replace(ligne1, "[ ]{2,}", " ");
        // Ligne2 (:872-876) et BureauDistributeur (:879-883).
        var ligne2 = ((T(6).Length > 0 ? "BP " + T(6) + " " : "") + T(7)).Replace("  ", " ").Trim();
        var bureau = T(8) + (T(9).Length > 0 ? " CEDEX" + (T(9) != "." ? " " + T(9) : "") : "");
        return new AdresseV2(T(10), ligne1, ligne2, bureau, T(11));
    }

    // ------------------------------------------------------------------------------------------------------------- LE BORDEREAU

    /// <summary>GetBordereauXml(ediSor, acteDepose, greffe) de la V2 (INPISupDoubleOrigBordereauXml.cs:36-197), pour un acte d'un dossier
    /// inscrit (la selection n'en prend pas d'autre). Rend (bordereau, null) ou (null, message de la V2).</summary>
    private static async Task<(type_fichierBordereau? Bordereau, string? Message)> BordereauAsync(SqlConnection baseGreffe, Acte acte, string greffe,
        ReglagesDepotsInpi reglages, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(reglages.SchemaBordereau) || !File.Exists(reglages.SchemaBordereau))
            return (null, "Le schéma validateur XSD du bordereau XML est inaccessible ou introuvable.");
        var b = new type_fichierBordereau
        {
            version = reglages.Version,
            referenceVersement = new type_referenceVersement { emetteurVersement = greffe, identifiantVersement = await IdentifiantVersementAsync(baseGreffe, greffe, ParametreVersement, acte.Id, ct) },
        };
        if (string.IsNullOrWhiteSpace(b.referenceVersement.identifiantVersement)) return (null, "L'identifant de versement n'a pas pu être déterminé.");
        var (identification, estPm, refus) = await IdentificationAsync(baseGreffe, acte.IdDossier, acte.TypeRcs, acte.NumeroGestion, acte.Siren, ct);
        if (identification is null) return (null, refus ?? $"Impossible de déterminer si c'est une personne physique ou une personne morale concernant le dossier d'id. {acte.IdDossier} de l'acte déposé d'id. {acte.Id}");
        b.identificationDossier = identification;
        b.infoDocument = new type_infoDocument
        {
            dateDepot = acte.DateDepot.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            chronoDepot = Couper(acte.NumeroDepot, 50),
            montantRedevance = new type_montantRedevance { typeRedevance = "N" },
            profilDocument = new type_profilDocument(),
        };
        if (acte.Categorie is "B" or "K")
        {
            var consolide = acte.IdAction is int idAction && await ExisteAsync(baseGreffe,
                "SELECT 1 FROM rcs.EvenementRegistre WHERE IdAction = @d AND TypeEvenement = 'DCACO';", idAction, ct);
            var p = new type_profilComptesAnnuels();
            p.codeNatureComptesAnnuels =
                acte.Confidentiel && acte.AbregePiece == "CONFI" ? "DECL_CONF"
                : acte.ResultatConfidentiel && acte.AbregePiece == "RESUL" ? "COMPTE_RES"
                : acte.ResultatConfidentiel && acte.AbregePiece == "CONFI" ? "DECL_CF_CR"
                : acte.PresentationSimplifiee && acte.AbregePiece == "BILA" ? "COMPLET_CF"
                : acte.PresentationSimplifiee && acte.AbregePiece == "SIMPL" ? "DECL_SIMPL"
                : consolide ? "B-C" : "B-S";
            p.dateCloture = (acte.DateCloture ?? throw new InvalidOperationException($"Le dépôt {acte.NumeroDepot} n'a pas d'exercice.")).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            b.infoDocument.profilDocument.profilComptesAnnuels = p;
        }
        else
        {
            var p = new type_profilActe
            {
                codeNatureActe = acte.Categorie == "P" ? "R" : acte.Categorie == "N" ? "E" : estPm ? "A" : "P",
            };
            if (string.IsNullOrEmpty(acte.AbregeInfogreffe))
                return (null, $"Le type d'acte est vide. Dossier {b.identificationDossier.numeroGestion} - ACTDP_ABREGE_PIECE = {acte.AbregePiece} - ACTDP_DESCRIPTION = {acte.Description}");
            p.typeActe = acte.Categorie == "N" ? "AUTRE" : Couper(acte.AbregeInfogreffe, 10)[..2].ToUpperInvariant() switch
            {
                "ST" => "STATUTS",
                "PV" => "PV",
                _ => "AUTRE",
            };
            b.infoDocument.profilDocument.profilActe = p;
        }
        return (b, null);
    }

    /// <summary>L'entreprise du bordereau, la même pour un dépôt et pour une inscription. Sans identification ni message : le dossier n'a pas d'inscrit.</summary>
    private static async Task<(type_identificationDossier? Identification, bool EstPm, string? Message)> IdentificationAsync(SqlConnection baseGreffe, int idDossier, string typeRcs, string numeroGestion,
        string? siren, CancellationToken ct)
    {
        var dossier = await LireDossierAsync(baseGreffe, idDossier, typeRcs, ct);
        var identification = new type_identificationDossier
        {
            numeroGestion = Couper(numeroGestion, 10),
            numeroSiren = string.IsNullOrEmpty(siren) ? null : siren,   // DSSRC_SIREN.ValeurNullable : vide = absent
            infoEntreprise = new type_infoEntreprise(),
        };
        var info = identification.infoEntreprise;
        if (dossier.Pp is { } pp)
        {
            // INPISupDoubleOrigBordereauXml.cs:68-80,233-243. Le XSD accepte une dénomination libre :
            // refuser ici une identité incomplète avant d'écrire le bordereau ou la transmission.
            if (dossier.EstPm) return (null, false, "Le dossier comporte à la fois un inscrit personne physique et un inscrit personne morale.");
            if (string.IsNullOrWhiteSpace(pp.Nom)) return (null, false, "Personne physique sans nom d’usage ni nom de naissance.");
            if (string.IsNullOrWhiteSpace(pp.Prenom)) return (null, false, "Personne physique sans prénom d’usage ni prénoms d’état civil.");
            info.denomination = Couper(pp.DesignationAvecCivilite(), 500);
            info.natureEntreprise = type_natureEntreprise.A;
            info.formeJuridique = new type_infoFormeJuridique { codeFormeJuridique = "", libelleFormeJuridique = "" };
        }
        else if (dossier.EstPm)
        {
            info.denomination = Couper(dossier.DenominationPm, 500);
            switch (typeRcs[..1])
            {
                case "B": info.natureEntreprise = type_natureEntreprise.B; break;
                case "C": info.natureEntreprise = type_natureEntreprise.C; break;
                case "D": info.natureEntreprise = type_natureEntreprise.D; break;
            }
            if (!dossier.FormeJuridiqueConnue) throw new InvalidOperationException($"La forme juridique du dossier {numeroGestion} est inconnue (FORME_JURIDIQUE_UTI).");
            info.formeJuridique = new type_infoFormeJuridique { codeFormeJuridique = dossier.CodeFormeJuridique, libelleFormeJuridique = Couper(dossier.LibelleFormeJuridique ?? "", 400) };
        }
        else
            return (null, false, null);
        if (dossier.Adresse is { } a)
        {
            info.codePostal = Couper(a.CodePostal, 5);
            info.adresseLigne = [Couper(a.Ligne1, 38), Couper(a.Ligne2, 38)];
            info.bureauDistributeur = Couper(a.BureauDistributeur, 30);
            info.codePays = Couper(a.Pays, 10);
        }
        return (identification, dossier.EstPm, null);
    }

    /// <summary>_GetIdentifiantVersement (INPISupDoubleOrigBordereauXml.cs:417-431) : PARAM_VALEUR_INT du parametre du greffe suivi de
    /// l'identifiant de l'acte ; vide sans parametre.</summary>
    private static async Task<string> IdentifiantVersementAsync(SqlConnection baseGreffe, string greffe, string parametre, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) PARAM_VALEUR_INT FROM commun.RIG_PARAMETRE WHERE PARAM_NOM = @n AND (PARAM_CODE_GREFFE = @g OR PARAM_CODE_GREFFE IS NULL)
            ORDER BY CASE WHEN PARAM_CODE_GREFFE = @g THEN 0 ELSE 1 END, PARAM_ID;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.NVarChar, 80) { Value = parametre });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 40) { Value = greffe });
        var v = await cmd.ExecuteScalarAsync(ct);
        if (v is null) return "";
        return (v is DBNull ? "0" : Convert.ToString(v, CultureInfo.InvariantCulture)) + id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>PjSetFile (INPISupDoubleOrigBordereauXml.cs:401-416) : le bordereau serialise (XmlSerializer sur un flux, comme
    /// AmiSerialisation.SerializeObjet), son attribut xsi:noNamespaceSchemaLocation, reecrit par XmlDocument.Save ; puis valide. Rend
    /// les octets et l'erreur de validation (null : valide).</summary>
    internal static (byte[] Octets, string? Erreur) DocumentBordereau(type_fichierBordereau b, string schema)
        => AvecSchema(Serialiser(b), "dbor_bordereau.xsd", schema);

    // ------------------------------------------------------------------------------------------------------------- LA DEMANDE D'ARCHIVAGE

    /// <summary>Le constructeur de INPISupDoubleOrigDemandeXml (:18-46) : version, emetteur (client + abonne), destinataire de la
    /// plateforme, date de generation « s ».</summary>
    private static type_fichierDemandeArchivageCentralisationDocument Enveloppe(GreffeInpi codes, ReglagesDepotsInpi reglages, DateTime maintenant)
        => new()
        {
            version = reglages.Version,
            emetteur = codes.CodeClient + codes.CodeAbonne,
            destinataire = reglages.CodeDestinataire,
            dateHeureGenerationXml = maintenant.ToString("s", CultureInfo.InvariantCulture),
            commentaire = "",
            demandeArchivageCentralisation = null,
        };

    /// <summary>AddDemandeArchivageCentralisation(flusor, acteDepose, ...) (:48-136) : la demande d'un acte ou d'un bilan.</summary>
    private static type_fichierDemandeArchivageCentralisationDocument Demande(Acte acte, GreffeInpi codes, ReglagesDepotsInpi reglages, int idFlux,
                                                                               string nomBordereau, string nomPdf, string greffe, DateTime maintenant)
    {
        var identifiant = new type_identifiantDocumentEtendu();
        var numeroDepot = acte.NumeroDepot.Substring(6, 6);
        if (acte.Categorie is "B" or "K")
        {
            var bilan = new type_identifiantBilan
            {
                codeGreffe = greffe,
                millesime = (acte.DateCloture ?? throw new InvalidOperationException($"Le dépôt {acte.NumeroDepot} n'a pas d'exercice.")).Year.ToString(CultureInfo.InvariantCulture),
                numeroDepot = numeroDepot,
                numeroGestion = acte.NumeroGestion,
                codeComposante = "COMPLET",
            };
            if (acte.Confidentiel && acte.AbregePiece == "CONFI") bilan.codeComposante = "DECL_CONF";
            else if (acte.ResultatConfidentiel)
            {
                if (acte.AbregePiece == "RESUL") bilan.codeComposante = "COMPTE_RES";
                else if (acte.AbregePiece == "CONFI") bilan.codeComposante = "DECL_CF_CR";
            }
            else if (acte.PresentationSimplifiee)
            {
                bilan.codeComposante = "COMPLET_CF";
                if (acte.AbregePiece == "BILAS") bilan.codeComposante = "COMPLET";
                else if (acte.AbregePiece == "SIMPL") bilan.codeComposante = "DECL_SIMPL";
            }
            if (acte.Confidentiel) { bilan.ConfidentialiteChoice = ItemChoiceType.confidentialite; bilan.ConfidentialiteValeur = true; }
            else if (acte.ResultatConfidentiel) { bilan.ConfidentialiteChoice = ItemChoiceType.confidentialiteCompteResultat; bilan.ConfidentialiteValeur = true; }
            else if (acte.PresentationSimplifiee) { bilan.ConfidentialiteChoice = ItemChoiceType.publicationSimplifiee; bilan.ConfidentialiteValeur = true; }
            identifiant.identifiantBilan = bilan;
        }
        else
            identifiant.identifiantActe = new type_identifiantActe
            {
                chronoActe = acte.NumOrdre.ToString(CultureInfo.InvariantCulture),
                codeGreffe = greffe,
                millesime = acte.DateDepot.Year.ToString(CultureInfo.InvariantCulture),
                numeroDepot = numeroDepot,
                numeroGestion = acte.NumeroGestion,
            };
        return Demande(identifiant, codes, reglages, idFlux, nomBordereau, nomPdf, maintenant);
    }

    /// <summary>L'enveloppe et la demande d'un document déjà identifié : la fin commune des deux AddDemandeArchivageCentralisation.</summary>
    private static type_fichierDemandeArchivageCentralisationDocument Demande(type_identifiantDocumentEtendu identifiant, GreffeInpi codes, ReglagesDepotsInpi reglages, int idFlux,
                                                                               string nomBordereau, string nomPdf, DateTime maintenant)
    {
        var document = Enveloppe(codes, reglages, maintenant);
        var d = new type_demandeArchivageCentralisation
        {
            referenceCentralisation = new type_referenceCentralisation { emetteurCentralisation = document.emetteur, identifiantCentralisation = idFlux.ToString(CultureInfo.InvariantCulture) },
            dateHeureDemande = document.dateHeureGenerationXml,
            codeGreffeEdiDepositaire = "G" + codes.CodeGreffeExtelia,
            identifiantDocument = identifiant,
        };
        d.infoArchivageCentralisation = new type_infoArchivageCentralisation
        {
            typeDestinataire = "INPI",
            infoArchivage = new type_infoArchivage
            {
                codeActionArchivage = "VERSEMENT",
                fichierBordereauXml = nomBordereau,
                fichierDocument = nomPdf,
                signatureParDelegation = new type_signatureParDelegation
                {
                    identifiantDemandeur = codes.Identifiant,
                    cleDemande = CleDemande(codes.Identifiant, d.referenceCentralisation.identifiantCentralisation, codes.CleCryptage),
                },
            },
        };
        d.commentaire = "";
        document.demandeArchivageCentralisation = [d];
        return document;
    }

    /// <summary>_EncryptToSHA256 (:331-335) : le SHA-256 de l'identifiant, de la reference et de la cle (UTF-8), en hexadecimal minuscule.</summary>
    public static string CleDemande(string identifiant, string reference, string cle)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identifiant + reference + cle))).ToLowerInvariant();

    /// <summary>SaveXml(flusor) (:299-314) : AmiSerialisation.SerializeObjetToMemoryStream(document, true, true, true) -- declaration,
    /// espaces xsi et xsd, indente, UTF-8 sans BOM -- puis la validation ; le flux est ecrit meme invalide.</summary>
    internal static (byte[] Octets, string? Erreur) DocumentDemandeFlux(type_fichierDemandeArchivageCentralisationDocument document, string schema)
    {
        var parametres = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), OmitXmlDeclaration = false };
        using var ms = new MemoryStream();
        using (var ecrivain = XmlWriter.Create(ms, parametres))
            Serialiseur(document.GetType()).Serialize(ecrivain, document, EspacesV2());
        var octets = ms.ToArray();
        return (octets, Valider(octets, schema));
    }

    /// <summary>SaveXml(fullName) (:281-297) : le XML technique du fichier, comme le bordereau (SerializeObjet, attribut, XmlDocument.Save).</summary>
    private static (byte[] Octets, string? Erreur) DocumentTechnique(type_fichierDemandeArchivageCentralisationDocument document, string schema)
        => AvecSchema(Serialiser(document), "geid_demande_archivage_centralisation_document.xsd", schema);

    // ------------------------------------------------------------------------------------------------------------- OUTILS

    /// <summary>
    /// AmiSerialisation.SerializeObjet(objet) (AmiSerialisation.cs:88-107) : XmlSerializer.Serialize(Stream), relu en texte UTF-8. Sous .NET
    /// Framework (la V2), ce texte commence par « &lt;?xml version="1.0"?&gt; » SANS encodage, et XmlDocument.Save le recopie sans BOM ; .NET 10
    /// y ecrirait « encoding="utf-8" », d'ou un BOM a l'enregistrement : la declaration de la V2 est donc ecrite ici telle quelle (mesure par
    /// le banc, tests\EchangesCheck\Inpi.cs).
    /// </summary>
    private static string Serialiser(object objet)
    {
        var parametres = new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, Encoding = new UTF8Encoding(false) };
        using var ms = new MemoryStream();
        using (var ecrivain = XmlWriter.Create(ms, parametres))
            Serialiseur(objet.GetType()).Serialize(ecrivain, objet, EspacesV2());
        return "<?xml version=\"1.0\"?>\r\n" + Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>Les espaces de noms par defaut du XmlSerializer de .NET Framework, dans SON ordre (xsd puis xsi) ; .NET 10 ecrit xsi d'abord.</summary>
    private static XmlSerializerNamespaces EspacesV2()
    {
        var ns = new XmlSerializerNamespaces();
        ns.Add("xsd", "http://www.w3.org/2001/XMLSchema");
        ns.Add("xsi", "http://www.w3.org/2001/XMLSchema-instance");
        return ns;
    }

    private static (byte[] Octets, string? Erreur) AvecSchema(string xml, string nomSchema, string schema)
    {
        var dom = new XmlDocument();
        dom.LoadXml(xml);
        var attribut = dom.CreateAttribute("xsi", "noNamespaceSchemaLocation", "http://www.w3.org/2001/XMLSchema-instance");
        attribut.Value = nomSchema;
        dom.DocumentElement!.SetAttributeNode(attribut);
        using var ms = new MemoryStream();
        dom.Save(ms);
        var octets = ms.ToArray();
        return (octets, Valider(octets, schema));
    }

    private static readonly Dictionary<Type, XmlSerializer> Serialiseurs = [];

    private static XmlSerializer Serialiseur(Type type)
    {
        lock (Serialiseurs)
        {
            if (!Serialiseurs.TryGetValue(type, out var s)) Serialiseurs[type] = s = new XmlSerializer(type);
            return s;
        }
    }

    private static T Lire<T>(byte[] octets)
    {
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(octets)));   // AmiStream.WriteMemoryStreamToString puis DeserializeObjet
        return (T)Serialiseur(typeof(T)).Deserialize(ms)!;
    }

    /// <summary>RigXml.VerifierSchema (RigTools\XML\RigXml.cs:69-97) : null si valide ; un schema absent rend le document invalide. Le texte d'une
    /// erreur est celui du runtime (.NET 10 en anglais, .NET Framework en francais dans la V2) : ecart nomme dans traitements.md.</summary>
    internal static string? Valider(byte[] xml, string schema)
    {
        if (string.IsNullOrEmpty(schema) || !File.Exists(schema)) return $"Le schéma {schema} est introuvable : le document ne peut pas être validé.";
        return Valider(xml, Schemas(schema));
    }

    /// <summary>Un schema et ceux qu'il inclut, prets a controler plusieurs documents.</summary>
    internal static XmlSchemaSet Schemas(string schema)
    {
        var schemas = new XmlSchemaSet { XmlResolver = XmlResolver.FileSystemResolver };
        schemas.Add(null, schema);
        return schemas;
    }

    internal static string? Valider(byte[] xml, XmlSchemaSet schemas)
    {
        var erreurs = new StringBuilder();
        var parametres = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = schemas };
        parametres.ValidationEventHandler += (_, e) =>
        {
            if (e.Severity == XmlSeverityType.Error) erreurs.Append(Environment.NewLine).Append(" - ").Append(e.Message).Append(" (ligne ").Append(e.Exception.LineNumber).Append(')');
        };
        using (var lecteur = XmlReader.Create(new MemoryStream(xml), parametres))
            while (lecteur.Read()) { }
        return erreurs.Length == 0 ? null : "RIG.XML.RigXml" + erreurs;
    }

    /// <summary>ExteliaFichier.GetExteliaFichier(client, abonne, numero, date, type, sequence, plateforme, extension) (EdiTools\Extelia\
    /// ExteliaFichier.cs:85-117) : « C » client « A » abonne « L » numero sur 6 « D » date « H » heure « T » type [« S » sequence sur 3]
    /// [« P » plateforme] « . » extension.</summary>
    public static string NomExtelia(string client, string abonne, int numero, DateTime date, string type, int sequence, string? plateforme, string extension)
    {
        var sb = new StringBuilder().Append('C').Append(client).Append('A').Append(abonne).Append('L')
            .Append(numero.ToString(CultureInfo.InvariantCulture).PadLeft(6, '0')).Append('D').Append(date.ToString("yyyyMMdd", CultureInfo.InvariantCulture))
            .Append('H').Append(date.ToString("HHmmss", CultureInfo.InvariantCulture)).Append('T').Append(type);
        if (sequence >= 0) sb.Append('S').Append(sequence.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0'));
        if (!string.IsNullOrEmpty(plateforme)) sb.Append('P').Append(plateforme);
        return sb.Append('.').Append(extension).ToString();
    }

    /// <summary>GetExteliaFichierSequence (ExteliaFichier.cs:121-123) : le meme nom, avec une sequence, un type et une extension.</summary>
    internal static string Sequence(string nom, int sequence, string type, string extension)
    {
        var m = System.Text.RegularExpressions.Regex.Match(nom, @"^C(\d{4})A(\d{4})L?(\d{6})?D(\d{8})H(\d{6})L?(\d*)?T?([a-zA-Z]{5})?S?(\d{3})?P?([a-zA-Z0-9]{3,4})?\.(.*)");
        if (!m.Success) throw new InvalidOperationException($"Le nom Extelia {nom} ne se décode pas.");
        var date = DateTime.ParseExact(m.Groups[4].Value + m.Groups[5].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var numero = m.Groups[3].Value != "" ? m.Groups[3].Value : m.Groups[6].Value;
        return NomExtelia(m.Groups[1].Value, m.Groups[2].Value, int.Parse(numero, CultureInfo.InvariantCulture), date, type, sequence, m.Groups[9].Value, extension);
    }

    private static GreffeInpi Codes(ReglagesDepotsInpi reglages, string greffe)
        => reglages.Greffes.TryGetValue(greffe, out var c) ? c
           : throw new InvalidOperationException($"Le greffe {greffe} n'a pas ses codes Extelia ({EnvoiDepotsInpi.CleGreffes}, section Echanges:Inpi:{greffe}).");

    /// <summary>NumTransmission.GenererNumTransmission (EdiTools\NumTransmission.cs:17-45) : le numero suivant du code pour ce greffe (1 au
    /// premier), dans sa propre transaction comme la V2 (connexion a part).</summary>
    internal static async Task<int> GenererNumeroTransmissionAsync(Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string code, string greffe, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(code)) return 1;
        await using var cn = await ouvrirCommune(ct);
        await using var cmd = new SqlCommand("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @n int = (SELECT Numero FROM edi.NumTransmission WITH (UPDLOCK, HOLDLOCK) WHERE CodeNumTransmission = @c AND CodeGreffe = @g);
            IF @n IS NULL BEGIN SET @n = 1; INSERT INTO edi.NumTransmission (CodeNumTransmission, CodeGreffe, Numero) VALUES (@c, @g, 1); END
            ELSE BEGIN SET @n = @n + 1; UPDATE edi.NumTransmission SET Numero = @n WHERE CodeNumTransmission = @c AND CodeGreffe = @g; END
            COMMIT;
            SELECT @n;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.NVarChar, 20) { Value = code });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>Au jour J, les numeros de transmission continuent ceux de la base EDI de la V2 (NUM_TRANSMISSION) : jamais en arriere.</summary>
    public static async Task ReprendreNumeroTransmissionAsync(SqlConnection commune, string code, string greffe, int dernierV2, CancellationToken ct)
        => await ExecuterAsync(commune, null, """
            IF NOT EXISTS (SELECT 1 FROM edi.NumTransmission WHERE CodeNumTransmission = @c AND CodeGreffe = @g)
                INSERT INTO edi.NumTransmission (CodeNumTransmission, CodeGreffe, Numero) VALUES (@c, @g, @n);
            ELSE UPDATE edi.NumTransmission SET Numero = @n WHERE CodeNumTransmission = @c AND CodeGreffe = @g AND Numero < @n;
            """, ct, ("@c", code), ("@g", greffe), ("@n", dernierV2));

    /// <summary>InpiTransDepotImr.CreateInpiTransDepotImr(cnx, acteDepose, dateEnvoi, greffe) (RigMetier\_Dossier\InpiTransDepotImr.cs:52-66) :
    /// les envois deja faits de l'acte deviennent de l'historique, puis la nouvelle transmission est la derniere ; rend son identifiant.</summary>
    private static async Task<int> TransmissionAsync(SqlConnection baseGreffe, SqlTransaction tx, string colonne, int id, DateTime dateEnvoi, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            UPDATE edi.Transmission SET EstDerniere = 0 WHERE {colonne} = @a AND Partenaire = N'Inpi';
            INSERT INTO edi.Transmission (Partenaire, {colonne}, EstDerniere, Etat, EnvoyeeLe) VALUES (N'Inpi', @a, 1, N'Envoyee', @d);
            SELECT CONVERT(int, SCOPE_IDENTITY());
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.DateTime) { Value = dateEnvoi });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    private sealed record Piece(int Id, string Type, byte[]? Contenu, string? GuidVidiged, string? Base, string? Greffe);

    private static async Task<List<Piece>> PiecesAsync(SqlConnection commune, int idFlux, CancellationToken ct)
    {
        var pieces = new List<Piece>();
        await using var cmd = new SqlCommand("SELECT Id, Type, Contenu, GuidVidiged, BaseVidiged, GreffeBaseVidiged FROM edi.PieceJointeSortant WHERE IdFlux = @f ORDER BY Id;", commune);
        cmd.Parameters.Add(new SqlParameter("@f", SqlDbType.Int) { Value = idFlux });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            pieces.Add(new Piece(r.GetInt32(0), r[1] as string ?? "", r[2] as byte[], r[3] as string, r[4] as string, r[5] as string));
        return pieces;
    }

    private static async Task AjouterPieceAsync(SqlConnection commune, SqlTransaction tx, int idFlux, string nom, string type, byte[]? contenu,
                                                string? baseVidiged, string? guid, string? greffeVidiged, CancellationToken ct, DateTime? dateGeneration = null)
        => await ExecuterAsync(commune, tx, """
            INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, Contenu, BaseVidiged, GuidVidiged, GreffeBaseVidiged, ArchiveLe, CreeLe)
            VALUES (@f, @n, @t, CONVERT(varbinary(max), @c), @b, @g, @gr, @le, GETDATE());
            """, ct, ("@f", idFlux), ("@n", nom), ("@t", type), ("@c", contenu), ("@b", baseVidiged), ("@g", guid), ("@gr", greffeVidiged), ("@le", dateGeneration));

    /// <summary>AmiAsposePdf.RemoveFirstPage : le PDF sans sa premiere page (PDFsharp ; la V2 passe par Aspose, les octets different, les pages non).</summary>
    public static byte[] SansPremierePage(byte[] pdf)
    {
        using var entree = new MemoryStream(pdf);
        using var document = PdfReader.Open(entree, PdfDocumentOpenMode.Modify);
        if (document.PageCount > 0) document.Pages.RemoveAt(0);
        using var sortie = new MemoryStream();
        document.Save(sortie, false);
        return sortie.ToArray();
    }

    /// <summary>Le zip Extelia : les fichiers du repertoire de travail, a plat (AmiArchive.InsertDirectory puis MakeArchive).</summary>
    private static byte[] Zipper(List<(string Nom, byte[] Octets)> entrees)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (nom, octets) in entrees.OrderBy(e => e.Nom, StringComparer.Ordinal))
            {
                using var flux = zip.CreateEntry(nom, CompressionLevel.Optimal).Open();
                flux.Write(octets);
            }
        return ms.ToArray();
    }

    /// <summary>InpiTools.FormatData (InpiTools.cs:9-14) : coupe a la longueur.</summary>
    private static string Couper(string chaine, int longueur) => chaine.Length > longueur ? chaine[..longueur] : chaine;

    private static async Task<bool> ExisteAsync(SqlConnection cn, string sql, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.Int) { Value = id });
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    private static async Task ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (n, v) in p)
            cmd.Parameters.Add(v switch
            {
                byte[] o => new SqlParameter(n, SqlDbType.VarBinary, -1) { Value = o },
                null => new SqlParameter(n, SqlDbType.NVarChar, -1) { Value = DBNull.Value },
                _ => new SqlParameter(n, v),
            });
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>
/// La TRANSMISSION DES DEPOTS A L'INPI planifiee la nuit, comme <see cref="EnvoiAnnoncesBodacc"/> : « extraire » a partir de <see cref="CleHeure"/>
/// (20:00 heure du greffe par defaut) s'il y a un acte a envoyer, « construire » a partir de <see cref="CleHeureFichier"/> (20:05) s'il y a
/// des flux extraits, jusqu'a <see cref="CleFin"/> (06:00). Heures par defaut : celles des avis Banque de France, la planification de la V2
/// (taches Windows d'EdiAdmin) n'etant dans aucune table lue.
///
/// ACTIF : seulement les greffes de <see cref="CleGreffes"/> (« 3801,6901 » ou « * ») ; vide (defaut) : rien ne part. Chaque greffe actif
/// doit avoir ses codes Extelia : Echanges:Inpi:&lt;greffe&gt;:CodeClient, :CodeAbonne, :CodeGreffeExtelia, :Identifiant, :CleCryptage (la cle
/// est un secret : le coffre de configuration, jamais le depot) ; et l'EDI ses reglages Echanges:Inpi:CodeNumTransmission, :TypeFichier,
/// :Plateforme, :IdfCft, :Version, :CodeDestinataire, :Schemas (traitements.md, « Mise en service »).
/// </summary>
public sealed class EnvoiDepotsInpi(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                    IConfiguration configuration, ILogger<EnvoiDepotsInpi> log, TimeProvider? horloge = null)
    : ITraitementDeFond, ITachePlanifiee
{
    private readonly TimeProvider temps = horloge ?? TimeProvider.System;

    private DateTime Maintenant() => temps.GetLocalNow().DateTime;

    public const string NomTraitement = "echanges-inpi";

    public const string ChargeExtraire = "extraire", ChargeConstruire = "construire";

    /// <summary>Les greffes dont la V3 transmet les depots a l'INPI : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:Inpi:Greffes";

    public const string CleHeure = "Echanges:Inpi:Heure", CleHeureFichier = "Echanges:Inpi:HeureFichier", CleFin = "Echanges:Inpi:Fin";

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    private readonly TimeSpan heure = Heure(configuration[CleHeure], CleHeure, new TimeSpan(20, 0, 0));
    private readonly TimeSpan heureFichier = Heure(configuration[CleHeureFichier], CleHeureFichier, new TimeSpan(20, 5, 0));
    private readonly TimeSpan fin = Heure(configuration[CleFin], CleFin, new TimeSpan(6, 0, 0));
    private readonly string? dossierSortie = DossierSortie(configuration);

    private static string? DossierSortie(IConfiguration configuration)
    {
        var dossier = configuration[EnvoiAvisRcsBanqueDeFrance.CleDossierSortie];
        if (string.IsNullOrWhiteSpace(dossier) && !string.IsNullOrWhiteSpace(configuration[CleGreffes]))
            throw new InvalidOperationException($"{CleGreffes} = « {configuration[CleGreffes]} » : {EnvoiAvisRcsBanqueDeFrance.CleDossierSortie} doit dire où déposer les fichiers construits.");
        return string.IsNullOrWhiteSpace(dossier) ? null : dossier.Trim();
    }

    private static TimeSpan Heure(string? brut, string cle, TimeSpan defaut)
    {
        if (string.IsNullOrWhiteSpace(brut)) return defaut;
        if (!TimeSpan.TryParseExact(brut.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out var h) || h >= TimeSpan.FromDays(1))
            throw new InvalidOperationException($"{cle} = « {brut} » : une heure « hh:mm » est attendue.");
        return h;
    }

    /// <summary>Les reglages de l'EDI et des greffes actifs, lus de la configuration (aucun defaut pour un code Extelia : il vient de la base EDI de la V2).</summary>
    public ReglagesDepotsInpi Reglages() => Lire(configuration, "Echanges:Inpi");

    /// <summary>Les réglages d'un des deux EDI : ceux de sa <paramref name="section"/>, sinon ceux des dépôts (Echanges:Inpi), qui portent aussi les codes de chaque greffe.</summary>
    internal static ReglagesDepotsInpi Lire(IConfiguration configuration, string section)
    {
        string? Valeur(string nom) => configuration[$"{section}:{nom}"] is { Length: > 0 } propre ? propre : configuration[$"Echanges:Inpi:{nom}"];
        string Exige(string nom) => Valeur(nom) is { Length: > 0 } v ? v.Trim()
            : throw new InvalidOperationException($"{section}:{nom} est vide : il vient de la base EDI de RIG v2 (traitements.md, ligne INPI, « Mise en service »).");
        var schemas = string.IsNullOrWhiteSpace(Valeur("Schemas")) ? DepotsInpi.DossierSchemasParDefaut : Valeur("Schemas")!.Trim();
        var codes = new Dictionary<string, GreffeInpi>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in configuration.GetSection("Echanges:Inpi").GetChildren().Where(s => s.Key.All(char.IsDigit)))
            codes[g.Key] = new GreffeInpi(g["CodeClient"] ?? "", g["CodeAbonne"] ?? "", g["CodeGreffeExtelia"] ?? "",
                                                g["Identifiant"] ?? "", g["CleCryptage"] ?? "");
        return new ReglagesDepotsInpi(Exige("CodeNumTransmission"), Exige("TypeFichier"), Exige("Plateforme"),
            Valeur("IdfCft"), Exige("Version"), Exige("CodeDestinataire"),
            Path.Combine(schemas, Valeur("SchemaBordereau") ?? "dbor_bordereau.xsd"),
            Path.Combine(schemas, Valeur("SchemaDemande") ?? "geid_demande_archivage_centralisation_document.xsd"), codes);
    }

    public bool EstActif(string code) => greffes.Contains("*") || greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    private static bool Dans(TimeSpan t, TimeSpan debut, TimeSpan finFenetre)
        => debut <= finFenetre ? t >= debut && t < finFenetre : t >= debut || t < finFenetre;

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        var tz = TimeZoneInfo.FindSystemTimeZoneById(greffe.Fuseau ?? "Romance Standard Time");
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(maintenantUtc, DateTimeKind.Utc), tz).TimeOfDay;
        var charges = new List<string>();
        if (Dans(local, heure, fin))
        {
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe.Code, ct);
            await using var cn = await commune.OuvrirAsync(ct);
            if ((await DepotsInpi.RestantsAsync(baseGreffe, cn, greffe.Code, Maintenant(), ct)).Count > 0) charges.Add(ChargeExtraire);
        }
        if (Dans(local, heureFichier, fin))
        {
            await using var cn = await commune.OuvrirAsync(ct);
            if (await DepotsInpi.AReunirExisteAsync(cn, greffe.Code, ct)) charges.Add(ChargeConstruire);
        }
        return charges;
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            await using var cn = await commune.OuvrirAsync(ct);
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
            var erreurs = new List<string>();
            if (element.Charge == ChargeExtraire)
            {
                var bilan = await DepotsInpi.ExtraireAsync(baseGreffe, cn, commune.OuvrirAsync, greffe, Reglages(), Maintenant, ct);
                if (bilan.AExtraire > 0) log.LogInformation("INPI, greffe {Greffe} : {Extraits} dépôts extraits sur {AExtraire}", greffe, bilan.Extraits, bilan.AExtraire);
                erreurs.AddRange(bilan.Erreurs);
            }
            else if (element.Charge == ChargeConstruire)
            {
                foreach (var f in await DepotsInpi.ConstruireAsync(baseGreffe, cn, commune.OuvrirAsync, greffe, Reglages(), dossierSortie, Maintenant, ct))
                {
                    log.LogInformation("INPI : fichier {Nom} construit ({Flux} flux), déposé dans {Chemin}", f.Nom, f.Flux, f.Chemin);
                    erreurs.AddRange(f.Erreurs);
                }
            }
            else throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} » (attendu « {ChargeExtraire} » ou « {ChargeConstruire} »).");
            foreach (var erreur in erreurs)
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {NomTraitement}"), CancellationToken.None);
        }
    }
}

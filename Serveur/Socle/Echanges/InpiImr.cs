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
using RigV3.Serveur.Socle.Echanges.InpiXsd;
using RigV3.Serveur.Socle.EcransGeneres;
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
// La V3 fait les deux premieres etapes depuis la base V3 du greffe (v2.ACTE_DEPOSE, v2.DEPOT_RCS, rec.ActionRegistre, rec.DossierRcs,
// v2.INSCRIT_PM, v2.INSCRIT_PP, v2.CIVILITE, v2.ETABLISSEMENT, rec.Adresse...) et la base commune (edi.FluxSortant, edi.PieceJointeSortant, edi.FichierSortant,
// edi.NumTransmission : Base\migrations\EDI-067_inpi-depots.sql). Elle n'ENVOIE rien : le zip est depose dans Echanges:DossierSortie.
// NON REPRIS : les inscriptions (INPI_SUPDOUBLE_IMR), l'historique (INPI_SUPDOUBLE_HISTO), le RCSI et les retours de
// l'INPI (AR/CT, ETDOC) restent dans RIG v2.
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

public static class DepotsInpi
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
            SELECT a.ACTDP_ID_ACDPS
            FROM v2.DEPOT_RCS AS d
            INNER JOIN rec.ActionRegistre AS r ON d.DPTRC_ID_DPTRC = r.IdDepot
            INNER JOIN rec.DossierRcs AS s ON r.IdDossier = s.Id
            INNER JOIN v2.ACTE_DEPOSE AS a ON d.DPTRC_ID_DPTRC = a.ACTDP_ID_DPTRC
            WHERE (a.ACTDP_COMMANDABLE = 1)
              AND ((d.DPTRC_CATEGORIE_DEPOT IN ('a', 'p', 'd', 'n') AND (@maintenant >= DATEADD(d, @attente, d.DPTRC_DATE)))
                   OR (d.DPTRC_CATEGORIE_DEPOT IN ('b', 'k') AND (@maintenant >= d.DPTRC_DATE)))
              AND (a.ACTDP_GUID_VIDIGED IS NOT NULL)
              AND (d.DPTRC_ENVOI_INPI = 0)
              AND (a.ACTDP_INPI_ETAT = '1')
              AND (d.DPTRC_NUM_DEPOT_REMPLACE IS NULL)
              AND (d.DPTRC_DATE >= '20120901')
            ORDER BY d.DPTRC_DATE, a.ACTDP_ID_DPTRC;
            """, baseGreffe) { CommandTimeout = 300 };
        cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
        cmd.Parameters.Add(new SqlParameter("@attente", SqlDbType.Int) { Value = JoursAttente });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    /// <summary>
    /// ExtraireRig(greffe) de la V2 (:23-40) : chaque acte a envoyer devient un flux (<see cref="ExtraireActeAsync"/>). Un acte en echec
    /// n'arrete pas les autres ; ses erreurs sont rendues (la V2 les journalise et les envoie par courriel a l'administrateur de l'EDI).
    /// </summary>
    public static async Task<BilanDepotsInpi> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune,
                                                            string greffe, ReglagesDepotsInpi reglages, Func<DateTime> maintenant, CancellationToken ct)
    {
        var ids = await AExtraireAsync(baseGreffe, maintenant(), ct);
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
    /// demande d'archivage dans le flux, puis -- tout etant valide -- la ligne INPI_TRANS_DEPOT_IMR et l'acte « envoye » (2). Une erreur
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
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        try
        {
            var creeLe = maintenant();
            var idFlux = await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, idActe, EtatsFluxSortant.Extrait, null, "XML", null, null, creeLe, ct);
            await ExecuterAsync(commune, tx, "DELETE FROM edi.PieceJointeSortant WHERE IdFlux = @f;", ct, ("@f", idFlux));
            // Le flux repris garde son contenu d'avant tant qu'aucun n'est ecrit (la V2 ne le touche pas) ; la reference est ecrite a la fin.
            var codes = Codes(reglages, greffe);
            var numero = await GenererNumeroTransmissionAsync(ouvrirCommune, reglages.CodeNumTransmission, greffe, ct);
            var dateGeneration = maintenant();
            var fichier = NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, dateGeneration, reglages.TypeFichier, -1, reglages.Plateforme, "pdf");
            string? erreur = null;
            var references = new ParametresV2();
            var (bordereau, messageBordereau) = await BordereauAsync(baseGreffe, acte, greffe, reglages, ct);
            if (bordereau is not null)
            {
                var nomBordereau = Sequence(fichier, 1, TypeBordereauXml, "xml");
                var (octets, invalide) = DocumentBordereau(bordereau, reglages.SchemaBordereau);
                await AjouterPieceAsync(commune, tx, idFlux, nomBordereau, "XML", octets, null, null, null, ct);
                if (invalide is null)
                {
                    if (acte.GuidVidiged != "")
                    {
                        var nomPdf = Sequence(fichier, 1, TypePieceJointe, "pdf");
                        await AjouterPieceAsync(commune, tx, idFlux, nomPdf, "PDF", null, "DEPOT", acte.GuidVidiged, greffe, ct, dateGeneration: maintenant());
                        // Le constructeur de INPISupDoubleOrigDemandeXml (:18-46) : le schema, l'identifiant et la cle du greffe.
                        var technique = !File.Exists(reglages.SchemaDemande) ? "Le schéma validateur XSD de la demande de centralisation pour archivage est inaccessible ou introuvable."
                            : codes.Identifiant == "" ? $"L'identifiant du greffe {greffe} est vide."
                            : codes.CleCryptage == "" ? $"La clé de cryptage du greffe {greffe} est vide." : null;
                        if (technique is null)
                        {
                            var demande = Demande(acte, codes, reglages, idFlux, nomBordereau, nomPdf, greffe, maintenant());
                            var (flux, demandeInvalide) = DocumentDemandeFlux(demande, reglages.SchemaDemande);
                            await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Flux = @x WHERE Id = @f;", ct, ("@x", flux), ("@f", idFlux));
                            if (demandeInvalide is null)
                            {
                                // Mise a jour de Rig (:96-114) : la transmission et l'acte, dans la base du greffe.
                                await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
                                var idTransmission = await TransmissionAsync(baseGreffe, txGreffe, idActe, dateGeneration, ct);
                                references.Fixer("Itdi", idTransmission.ToString(CultureInfo.InvariantCulture));
                                await ExecuterAsync(baseGreffe, txGreffe, "UPDATE v2.ACTE_DEPOSE SET ACTDP_INPI_ETAT = '2' WHERE ACTDP_ID_ACDPS = @a;", ct, ("@a", idActe));
                                await txGreffe.CommitAsync(ct);
                            }
                            else erreur = demandeInvalide;
                        }
                        else erreur = $"Erreur durant la création du document technique correspondant au flux sortant d'id. {idFlux} : {technique}";
                    }
                    else erreur = $"Le GUID de l'acte déposé d'id. {idActe} est null.";
                }
                else erreur = invalide;
            }
            else erreur = "Erreur de création du bordereau XML : " + messageBordereau;
            // Les references du flux (FDDA 16523, :138-145), coupees a la colonne.
            references.Fixer("Depot", acte.NumeroDepot).Fixer("Dossier", acte.NumeroGestion).Fixer("Siren", acte.Siren)
                      .Fixer("Piece", acte.AbregePiece + " (" + acte.LibelleAbregePiece + ")");
            await ExecuterAsync(commune, tx, """
                UPDATE edi.FluxSortant SET Reference = @ref, Etat = @etat, Erreur = @err WHERE Id = @f;
                """, ct, ("@ref", FluxEntrants.Couper(references.ToString(), FluxEntrants.LongueurReference)),
                ("@etat", erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction), ("@err", erreur), ("@f", idFlux));
            await tx.CommitAsync(ct);
            if (erreur is not null) erreurs.Add($"Acte déposé {idActe} : {erreur}");
            return true;
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or NullReferenceException or FormatException or ArgumentException or XmlException
                                     or XmlSchemaException or IOException)
        {
            await tx.RollbackAsync(CancellationToken.None);
            erreurs.Add($"Greffe : {greffe} - Id Acte Déposé : {idActe} : {e.Message}");
            return false;
        }
    }

    // ------------------------------------------------------------------------------------------------------------- CONSTRUIRE

    /// <summary>
    /// ConstruireFichier(greffe) de la V2 (:283-442) : tant qu'il reste des flux extraits du greffe, un zip Extelia par paquet de
    /// <see cref="FluxParFichier"/> : par flux (sequence 2, 3...), son bordereau et son PDF renommes, le PDF lu dans VidiGED et sa page de
    /// garde otee ; puis le XML technique (sequence 1) qui reunit les demandes ; le zip est inscrit, ses flux passent « dans un fichier »
    /// et il est depose dans <paramref name="dossierSortie"/>. Rien n'est envoye.
    /// </summary>
    public static async Task<IReadOnlyList<FichierInpiConstruit>> ConstruireAsync(SqlConnection baseGreffe, SqlConnection commune,
        Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe,
        ReglagesDepotsInpi reglages, Func<string, CancellationToken, Task<byte[]?>> lirePdf, string? dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var fichiers = new List<FichierInpiConstruit>();
        while (true)
        {
            var flux = await AReunirAsync(commune, greffe, ct);
            if (flux.Count == 0) break;
            fichiers.Add(await ConstruirePaquetAsync(baseGreffe, commune, ouvrirCommune, greffe, reglages, flux, lirePdf, dossierSortie, maintenant, ct));
        }
        return fichiers;
    }

    private static async Task<FichierInpiConstruit> ConstruirePaquetAsync(SqlConnection baseGreffe, SqlConnection commune,
        Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe, ReglagesDepotsInpi reglages,
        IReadOnlyList<(int Id, int? RigId, byte[] Flux)> flux, Func<string, CancellationToken, Task<byte[]?>> lirePdf, string? dossierSortie,
        Func<DateTime> maintenant, CancellationToken ct)
    {
        var codes = Codes(reglages, greffe);
        var document = Enveloppe(codes, reglages, maintenant());
        var numero = await GenererNumeroTransmissionAsync(ouvrirCommune, reglages.CodeNumTransmission, greffe, ct);
        var dateGeneration = maintenant();
        var zip = NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, dateGeneration, reglages.TypeFichier, -1, reglages.Plateforme, "zip");
        var entrees = new List<(string Nom, byte[] Octets)>();
        var etats = new Dictionary<int, (int Etat, string? Erreur, DateTime? FichierLe)>();
        var renommees = new List<(int IdPiece, string Nom)>();
        var demandes = new List<type_demandeArchivageCentralisation>();
        var erreurs = new List<string>();
        var sequence = 2;
        foreach (var (idFlux, rigId, octetsFlux) in flux)
        {
            try
            {
                string? nomBdxXml = null, nomBdxPdf = null;
                foreach (var piece in await PiecesAsync(commune, idFlux, ct))
                {
                    string nom;
                    if (piece.Type.Equals("XML", StringComparison.OrdinalIgnoreCase))
                    {
                        nomBdxXml = Sequence(zip, sequence, TypeBordereauXml, piece.Type);
                        nomBdxPdf = Sequence(zip, sequence, TypePieceJointe, "PDF");
                        nom = nomBdxXml;
                    }
                    else nom = Sequence(zip, sequence, TypePieceJointe, piece.Type);
                    renommees.Add((piece.Id, nom));
                    var octets = piece.Contenu ?? (piece.GuidVidiged is { } guid ? await lirePdf(guid, ct) : null);
                    if (Path.GetExtension(nom).Equals(".pdf", StringComparison.OrdinalIgnoreCase) && rigId is int idActe && await PageDeGardeAsync(baseGreffe, idActe, ct))
                        // FDDA 16218 : AmiAsposePdf.RemoveFirstPage (:358-364) ; sur un PDF absent, l'exception met le flux en erreur.
                        octets = SansPremierePage(octets ?? throw new FileNotFoundException($"Le fichier {nom} (VidiGED {piece.GuidVidiged}) est introuvable."));
                    if (octets is not null) entrees.Add((nom, octets));
                    // Defaut de la V2, reproduit et dit : un PDF absent SANS page de garde ne leve rien, le flux part sans lui (:351-354).
                    else erreurs.Add($"Flux sortant d'id. {idFlux} : la pièce {nom} est introuvable (VidiGED {piece.GuidVidiged}) ; comme RIG v2, le flux part sans elle.");
                }
                if (nomBdxXml is null) throw new InvalidOperationException("Object reference not set to an instance of an object.");   // ficBdxXml.NomFichier (:401)
                var demande = Lire<type_fichierDemandeArchivageCentralisationDocument>(octetsFlux).demandeArchivageCentralisation[0];
                demande.infoArchivageCentralisation.infoArchivage.fichierBordereauXml = nomBdxXml;
                demande.infoArchivageCentralisation.infoArchivage.fichierDocument = nomBdxPdf;
                demandes.Add(demande);
                etats[idFlux] = (EtatsFluxSortant.DansFichier, null, dateGeneration);
                sequence++;
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or NullReferenceException or IndexOutOfRangeException or PdfReaderException or SqlException)
            {
                var message = $"Erreur lors de l'intégration du flux sortant d'id. {idFlux} dans la construction du fichier sortant : {e.Message}";
                etats[idFlux] = (EtatsFluxSortant.ErreurIntegration, message, null);
                erreurs.Add(message);
            }
        }
        document.demandeArchivageCentralisation = [.. demandes];
        var nomXmlt = Sequence(zip, 1, TypeXmlTechnique, "xml");
        var (xmlt, invalide) = DocumentTechnique(document, reglages.SchemaDemande);
        entrees.Insert(0, (nomXmlt, xmlt));
        var etatFichier = invalide is null ? EtatsFichierSortant.Construit : EtatsFichierSortant.ErreurConstruction;
        string? erreurFichier = invalide is null ? null : $"Erreur d'enregistrement du document technique xml {nomXmlt} : {invalide}";
        if (erreurFichier is not null) erreurs.Add(erreurFichier);
        var contenu = Zipper(entrees);
        string? chemin = null;
        if (dossierSortie is not null)
        {
            Directory.CreateDirectory(dossierSortie);
            chemin = Path.Combine(dossierSortie, zip);
            var provisoire = chemin + ".tmp";
            await File.WriteAllBytesAsync(provisoire, contenu, ct);
            File.Move(provisoire, chemin, overwrite: true);
        }
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEdi, "ZIP", reglages.IdfCft, dateGeneration, ct);
        await ExecuterAsync(commune, tx, """
            UPDATE edi.FichierSortant SET Nom = @nom, Contenu = @contenu, Chemin = @chemin, Etat = @etat, Erreur = @err, NomXmlt = @nomXmlt, Xmlt = @xmlt WHERE Id = @id;
            """, ct, ("@nom", zip), ("@contenu", contenu), ("@chemin", chemin), ("@etat", etatFichier), ("@err", erreurFichier), ("@nomXmlt", nomXmlt),
            ("@xmlt", xmlt), ("@id", idFichier));
        foreach (var (idPiece, nom) in renommees)
            await ExecuterAsync(commune, tx, "UPDATE edi.PieceJointeSortant SET Nom = @n WHERE Id = @p;", ct, ("@n", nom), ("@p", idPiece));
        foreach (var (idFlux, (etat, erreur, fichierLe)) in etats)
            await ExecuterAsync(commune, tx, """
                UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @err, FichierLe = ISNULL(@le, FichierLe),
                       IdFichier = CASE WHEN @etat = @dansFichier THEN @fichier ELSE IdFichier END
                WHERE Id = @f;
                """, ct, ("@etat", etat), ("@err", erreur), ("@le", fichierLe), ("@dansFichier", EtatsFluxSortant.DansFichier), ("@fichier", idFichier), ("@f", idFlux));
        await tx.CommitAsync(ct);
        return new FichierInpiConstruit(idFichier, zip, flux.Count, chemin, erreurs);
    }

    /// <summary>FluxAConcatener(greffe, 100) : les flux extraits de l'EDI pour ce greffe, par date de creation.</summary>
    private static async Task<IReadOnlyList<(int Id, int? RigId, byte[] Flux)>> AReunirAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        var lus = new List<(int, int?, byte[])>();
        await using var cmd = new SqlCommand("""
            SELECT TOP (@n) Id, RigId, Flux FROM edi.FluxSortant WHERE CodeEdi = @edi AND Etat = @extrait AND CodeGreffe = @g ORDER BY CreeLe, Id;
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.Int) { Value = FluxParFichier });
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.VarChar, 20) { Value = CodeEdi });
        cmd.Parameters.Add(new SqlParameter("@extrait", SqlDbType.Int) { Value = EtatsFluxSortant.Extrait });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 20) { Value = greffe });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lus.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? [] : (byte[])r[2]));
        return lus;
    }

    public static async Task<bool> AReunirExisteAsync(SqlConnection commune, string greffe, CancellationToken ct)
        => (await AReunirAsync(commune, greffe, ct)).Count > 0;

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
            SELECT TOP (1) a.ACTDP_ID_ACDPS, a.ACTDP_NUM_ORDRE, ISNULL(a.ACTDP_ABREGE_PIECE, ''), ISNULL(p.R_ABREGEPIEC_LIBELLE_ECRAN, ''), p.R_ABREGEPIEC_INFOGREFFE,
                   ISNULL(a.ACTDP_DESCRIPTION, ''), a.ACTDP_GUID_VIDIGED, d.DPTRC_DATE, ISNULL(d.DPTRC_NUM_DEPOT, ''), ISNULL(d.DPTRC_CATEGORIE_DEPOT, ''),
                   ISNULL(d.DPTRC_DIFFUSABILITE_CONFIDENTIELLE, 0), ISNULL(d.DPTRC_RESULTAT_CONFIDENTIEL, 0), ISNULL(d.DPTRC_PRESENTATION_SIMPLIFIEE, 0),
                   e.EXRCC_DATE_CLOTURE, r.Id, s.Id, s.NumeroGestion, s.Siren, s.TypeRcs, CASE WHEN p.R_ABREGEPIEC_VALEUR IS NULL THEN 0 ELSE 1 END
            FROM v2.ACTE_DEPOSE AS a
            INNER JOIN v2.DEPOT_RCS AS d ON d.DPTRC_ID_DPTRC = a.ACTDP_ID_DPTRC
            INNER JOIN rec.ActionRegistre AS r ON r.IdDepot = d.DPTRC_ID_DPTRC
            INNER JOIN rec.DossierRcs AS s ON s.Id = r.IdDossier
            LEFT JOIN v2.ABREGE_PIECE AS p ON p.R_ABREGEPIEC_VALEUR = a.ACTDP_ABREGE_PIECE
            LEFT JOIN v2.EXERCICE AS e ON e.EXRCC_ID_EXRCC = d.DPTRC_ID_EXRCC
            WHERE a.ACTDP_ID_ACDPS = @a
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
            SELECT p.INSPP_NOM_USAGE, p.INSPP_PATRONYME, p.INSPP_PRENOM_USAGE, p.INSPP_PRENOMS_ETAT_CIVIL,
                   c.R_CIVILITE_VALEUR, c.R_CIVILITE_ABREGE_EDIT, c.R_CIVILITE_SEXE_MASCULIN, c.R_CIVILITE_SEXE_FEMININ
            FROM v2.INSCRIT_PP AS p
            LEFT JOIN v2.CIVILITE AS c ON c.R_CIVILITE_VALEUR = NULLIF(p.INSPP_CIVILITE, '')
            WHERE p.INSPP_ID_DSRCS = @d;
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

    private static async Task<Dossier> LireDossierAsync(SqlConnection baseGreffe, Acte acte, CancellationToken ct)
    {
        var pp = await LireInscritPpAsync(baseGreffe, acte.IdDossier, ct);
        string? denomination = null, codeFj = null, libelleFj = null, siegeEtranger = null;
        var fjConnue = false;
        var estPm = false;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) i.INSPM_DENOMINATION_USAGE, f.R_FORMEJURID_INFOGREFFE, f.R_FORMEJURID_DEVELOPPE_EDIT, f.R_FORMEJURID_SIEGE_ETRANGER,
                   CASE WHEN f.R_FORMEJURID_VALEUR IS NULL THEN 0 ELSE 1 END
            FROM v2.INSCRIT_PM AS i LEFT JOIN v2.FORME_JURIDIQUE_UTI AS f ON f.R_FORMEJURID_VALEUR = i.INSPM_FORME_JURIDIQUE_UTI
            WHERE i.INSPM_ID_DSRCS = @d;
            """, baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.Int) { Value = acte.IdDossier });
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
        var type1 = acte.TypeRcs == "AC" || (acte.TypeRcs.Length > 1 && acte.TypeRcs.Substring(1, 1) == "1");
        int? idAdresse = null;
        if (acte.TypeRcs != "AC" && estPm && type1)
        {
            var siege = await EtablissementAsync(baseGreffe, """
                SELECT TOP (1) ETBLS_ID_ADRBS, ETBLS_CODE_GREFFE, CASE WHEN ETBLS_ID_ADRBS IS NULL THEN 0 ELSE 1 END FROM v2.ETABLISSEMENT
                WHERE ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM') AND ETBLS_SUPPRIME = 0 AND ETBLS_ID_DSRCS = @d;
                """, acte.IdDossier, ct);
            // InscritPM.IsSiegeEtranger (InscritPM.cs:124-136) : forme juridique « 1 » (toujours), ou « 2 » et le siege hors de France ou au greffe 9999.
            var etranger = fjConnue && (siegeEtranger == "1" || (siegeEtranger == "2" && siege is not null
                && ((siege.Value.IdAdresse is int ia && await AdresseEtrangereAsync(baseGreffe, ia, ct)) || siege.Value.CodeGreffe == "9999")));
            if (!etranger) idAdresse = siege?.IdAdresse;
            else idAdresse = (await PremierEtablissementRessortAsync(baseGreffe, acte.IdDossier, ct))?.IdAdresse;
        }
        else idAdresse = (await PremierEtablissementRessortAsync(baseGreffe, acte.IdDossier, ct))?.IdAdresse;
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

    /// <summary>_LoadEtablissementPremierEtblsRessort (DossierRCS.cs:934-950), sa requete telle quelle sur v2.ETABLISSEMENT et v2.INFO_GREFFE.</summary>
    private static Task<(int? IdAdresse, string? CodeGreffe)?> PremierEtablissementRessortAsync(SqlConnection baseGreffe, int idDossier, CancellationToken ct)
        => EtablissementAsync(baseGreffe, """
            SELECT TOP 1 ETBLS_ID_ADRBS, ETBLS_CODE_GREFFE FROM v2.ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM')
            AND ETBLS_SUPPRIME = 0 AND (ETBLS_CODE_GREFFE IS NULL OR ETBLS_CODE_GREFFE = (SELECT CODE_GREFFE_POURADRESSE FROM v2.INFO_GREFFE))
            AND ETBLS_ID_DSRCS = @d
            ORDER BY CASE WHEN ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN ETBLS_TYPE_ADRESSE = 'EC' THEN 2 ELSE 3 END, ETBLS_NUM_ORDRE;
            """, idDossier, ct);

    /// <summary>AdresseBase.isEtrangere (AdresseBase.cs:842-846) : un pays connu autre que la France (le pays vide est la France).</summary>
    private static async Task<bool> AdresseEtrangereAsync(SqlConnection baseGreffe, int idAdresse, CancellationToken ct)
        => !await ExisteAsync(baseGreffe, """
            SELECT 1 FROM rec.Adresse AS a JOIN v2.PAYS AS p ON p.R_PAYS_VALEUR = a.Pays WHERE a.Id = @d AND (p.R_PAYS_VALEUR = 'FRA' OR p.R_PAYS_VALEUR = '');
            """, idAdresse, ct);

    private static async Task<AdresseV2?> AdresseAsync(SqlConnection baseGreffe, int idAdresse, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT a.NumeroVoie, a.ComplementNumero, a.TypeVoie, t.R_TYPEVOIE_LIBELLE_ECRAN, CASE WHEN t.R_TYPEVOIE_VALEUR IS NULL THEN 0 ELSE 1 END,
                   a.NomVoie, a.BoitePostale, a.SuiteAdresse, a.Localite, a.Cedex, a.CodePostal, a.Pays
            FROM rec.Adresse AS a LEFT JOIN v2.TYPE_VOIE AS t ON t.R_TYPEVOIE_VALEUR = a.TypeVoie WHERE a.Id = @a;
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
            referenceVersement = new type_referenceVersement { emetteurVersement = greffe, identifiantVersement = await IdentifiantVersementAsync(baseGreffe, greffe, acte.Id, ct) },
        };
        if (string.IsNullOrWhiteSpace(b.referenceVersement.identifiantVersement)) return (null, "L'identifant de versement n'a pas pu être déterminé.");
        var dossier = await LireDossierAsync(baseGreffe, acte, ct);
        b.identificationDossier = new type_identificationDossier
        {
            numeroGestion = Couper(acte.NumeroGestion, 10),
            numeroSiren = string.IsNullOrEmpty(acte.Siren) ? null : acte.Siren,   // DSSRC_SIREN.ValeurNullable : vide = absent
            infoEntreprise = new type_infoEntreprise(),
        };
        var info = b.identificationDossier.infoEntreprise;
        if (dossier.Pp is { } pp)
        {
            // INPISupDoubleOrigBordereauXml.cs:68-80,233-243. Le XSD accepte une dénomination libre :
            // refuser ici une identité incomplète avant d'écrire le bordereau ou la transmission.
            if (dossier.EstPm) return (null, "Le dossier comporte à la fois un inscrit personne physique et un inscrit personne morale.");
            if (string.IsNullOrWhiteSpace(pp.Nom)) return (null, "Personne physique sans nom d’usage ni nom de naissance.");
            if (string.IsNullOrWhiteSpace(pp.Prenom)) return (null, "Personne physique sans prénom d’usage ni prénoms d’état civil.");
            info.denomination = Couper(pp.DesignationAvecCivilite(), 500);
            info.natureEntreprise = type_natureEntreprise.A;
            info.formeJuridique = new type_infoFormeJuridique { codeFormeJuridique = "", libelleFormeJuridique = "" };
        }
        else if (dossier.EstPm)
        {
            info.denomination = Couper(dossier.DenominationPm, 500);
            switch (acte.TypeRcs[..1])
            {
                case "B": info.natureEntreprise = type_natureEntreprise.B; break;
                case "C": info.natureEntreprise = type_natureEntreprise.C; break;
                case "D": info.natureEntreprise = type_natureEntreprise.D; break;
            }
            if (!dossier.FormeJuridiqueConnue) throw new InvalidOperationException($"La forme juridique du dossier {acte.NumeroGestion} est inconnue (FORME_JURIDIQUE_UTI).");
            info.formeJuridique = new type_infoFormeJuridique { codeFormeJuridique = dossier.CodeFormeJuridique, libelleFormeJuridique = Couper(dossier.LibelleFormeJuridique ?? "", 400) };
        }
        else
            return (null, $"Impossible de déterminer si c'est une personne physique ou une personne morale concernant le dossier d'id. {acte.IdDossier} de l'acte déposé d'id. {acte.Id}");
        if (dossier.Adresse is { } a)
        {
            info.codePostal = Couper(a.CodePostal, 5);
            info.adresseLigne = [Couper(a.Ligne1, 38), Couper(a.Ligne2, 38)];
            info.bureauDistributeur = Couper(a.BureauDistributeur, 30);
            info.codePays = Couper(a.Pays, 10);
        }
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
                "SELECT 1 FROM v2.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @d AND EVNRC_CODE_EVENEMENT_RCS = 'DCACO';", idAction, ct);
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
                codeNatureActe = acte.Categorie == "P" ? "R" : acte.Categorie == "N" ? "E" : dossier.EstPm ? "A" : "P",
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

    /// <summary>_GetIdentifiantVersement (INPISupDoubleOrigBordereauXml.cs:417-431) : PARAM_VALEUR_INT du parametre du greffe suivi de
    /// l'identifiant de l'acte ; vide sans parametre.</summary>
    private static async Task<string> IdentifiantVersementAsync(SqlConnection baseGreffe, string greffe, int idActe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) PARAM_VALEUR_INT FROM commun.RIG_PARAMETRE WHERE PARAM_NOM = @n AND (PARAM_CODE_GREFFE = @g OR PARAM_CODE_GREFFE IS NULL)
            ORDER BY CASE WHEN PARAM_CODE_GREFFE = @g THEN 0 ELSE 1 END, PARAM_ID;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 80) { Value = ParametreVersement });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 40) { Value = greffe });
        var v = await cmd.ExecuteScalarAsync(ct);
        if (v is null) return "";
        return (v is DBNull ? "0" : Convert.ToString(v, CultureInfo.InvariantCulture)) + idActe.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>PjSetFile (INPISupDoubleOrigBordereauXml.cs:401-416) : le bordereau serialise (XmlSerializer sur un flux, comme
    /// AmiSerialisation.SerializeObjet), son attribut xsi:noNamespaceSchemaLocation, reecrit par XmlDocument.Save ; puis valide. Rend
    /// les octets et l'erreur de validation (null : valide).</summary>
    private static (byte[] Octets, string? Erreur) DocumentBordereau(type_fichierBordereau b, string schema)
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
        var document = Enveloppe(codes, reglages, maintenant);
        var d = new type_demandeArchivageCentralisation
        {
            referenceCentralisation = new type_referenceCentralisation { emetteurCentralisation = document.emetteur, identifiantCentralisation = idFlux.ToString(CultureInfo.InvariantCulture) },
            dateHeureDemande = document.dateHeureGenerationXml,
            codeGreffeEdiDepositaire = "G" + codes.CodeGreffeExtelia,
            identifiantDocument = new type_identifiantDocumentEtendu(),
        };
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
            d.identifiantDocument.identifiantBilan = bilan;
        }
        else
            d.identifiantDocument.identifiantActe = new type_identifiantActe
            {
                chronoActe = acte.NumOrdre.ToString(CultureInfo.InvariantCulture),
                codeGreffe = greffe,
                millesime = acte.DateDepot.Year.ToString(CultureInfo.InvariantCulture),
                numeroDepot = numeroDepot,
                numeroGestion = acte.NumeroGestion,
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
    private static (byte[] Octets, string? Erreur) DocumentDemandeFlux(type_fichierDemandeArchivageCentralisationDocument document, string schema)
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
    private static string? Valider(byte[] xml, string schema)
    {
        if (string.IsNullOrEmpty(schema) || !File.Exists(schema)) return $"Le schéma {schema} est introuvable : le document ne peut pas être validé.";
        var schemas = new XmlSchemaSet { XmlResolver = XmlResolver.FileSystemResolver };
        schemas.Add(null, schema);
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
    private static string Sequence(string nom, int sequence, string type, string extension)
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
    private static async Task<int> GenererNumeroTransmissionAsync(Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string code, string greffe, CancellationToken ct)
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
        cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.VarChar, 20) { Value = code });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 20) { Value = greffe });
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
    private static async Task<int> TransmissionAsync(SqlConnection baseGreffe, SqlTransaction tx, int idActe, DateTime dateEnvoi, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE v2.INPI_TRANS_DEPOT_IMR SET ITDI_IS_LAST = 0 WHERE ITDI_ID_ACDPS = @a;
            INSERT INTO v2.INPI_TRANS_DEPOT_IMR (ITDI_ID_ACDPS, ITDI_IS_LAST, ITDI_DATE_ENVOI) VALUES (@a, 1, @d);
            SELECT CONVERT(int, SCOPE_IDENTITY());
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.Int) { Value = idActe });
        cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.DateTime) { Value = dateEnvoi });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    private sealed record Piece(int Id, string Nom, string Type, byte[]? Contenu, string? GuidVidiged);

    private static async Task<List<Piece>> PiecesAsync(SqlConnection commune, int idFlux, CancellationToken ct)
    {
        var pieces = new List<Piece>();
        await using var cmd = new SqlCommand("SELECT Id, Nom, Type, Contenu, GuidVidiged FROM edi.PieceJointeSortant WHERE IdFlux = @f ORDER BY Id;", commune);
        cmd.Parameters.Add(new SqlParameter("@f", SqlDbType.Int) { Value = idFlux });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            pieces.Add(new Piece(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? null : (byte[])r[3],
                                 r.IsDBNull(4) ? null : r.GetString(4)));
        return pieces;
    }

    private static async Task AjouterPieceAsync(SqlConnection commune, SqlTransaction tx, int idFlux, string nom, string type, byte[]? contenu,
                                                string? baseVidiged, string? guid, string? greffeVidiged, CancellationToken ct, DateTime? dateGeneration = null)
        => await ExecuterAsync(commune, tx, """
            INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, Contenu, BaseVidiged, GuidVidiged, GreffeBaseVidiged, ArchiveLe, CreeLe)
            VALUES (@f, @n, @t, CONVERT(varbinary(max), @c), @b, @g, @gr, @le, GETDATE());
            """, ct, ("@f", idFlux), ("@n", nom), ("@t", type), ("@c", contenu), ("@b", baseVidiged), ("@g", guid), ("@gr", greffeVidiged), ("@le", dateGeneration));

    private static async Task<bool> PageDeGardeAsync(SqlConnection baseGreffe, int idActe, CancellationToken ct)
        => await ExisteAsync(baseGreffe, "SELECT 1 FROM v2.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS = @d AND ACTDP_PAGE_GARDE = 1;", idActe, ct);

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
            foreach (var (nom, octets) in entrees)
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
                                    IConfiguration configuration, ILogger<EnvoiDepotsInpi> log, TimeProvider? horloge = null,
                                    Func<string, string, CancellationToken, Task<byte[]?>>? lirePdf = null)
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
    public ReglagesDepotsInpi Reglages()
    {
        string Exige(string cle) => configuration[cle] is { Length: > 0 } v ? v.Trim()
            : throw new InvalidOperationException($"{cle} est vide : il vient de la base EDI de RIG v2 (traitements.md, ligne INPI, « Mise en service »).");
        var schemas = string.IsNullOrWhiteSpace(configuration["Echanges:Inpi:Schemas"]) ? DepotsInpi.DossierSchemasParDefaut : configuration["Echanges:Inpi:Schemas"]!.Trim();
        var codes = new Dictionary<string, GreffeInpi>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in configuration.GetSection("Echanges:Inpi").GetChildren().Where(s => s.Key.All(char.IsDigit)))
            codes[section.Key] = new GreffeInpi(section["CodeClient"] ?? "", section["CodeAbonne"] ?? "", section["CodeGreffeExtelia"] ?? "",
                                                section["Identifiant"] ?? "", section["CleCryptage"] ?? "");
        return new ReglagesDepotsInpi(Exige("Echanges:Inpi:CodeNumTransmission"), Exige("Echanges:Inpi:TypeFichier"), Exige("Echanges:Inpi:Plateforme"),
            configuration["Echanges:Inpi:IdfCft"], Exige("Echanges:Inpi:Version"), Exige("Echanges:Inpi:CodeDestinataire"),
            Path.Combine(schemas, configuration["Echanges:Inpi:SchemaBordereau"] ?? "dbor_bordereau.xsd"),
            Path.Combine(schemas, configuration["Echanges:Inpi:SchemaDemande"] ?? "geid_demande_archivage_centralisation_document.xsd"), codes);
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
            if ((await DepotsInpi.AExtraireAsync(baseGreffe, Maintenant(), ct)).Count > 0) charges.Add(ChargeExtraire);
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
                Func<string, CancellationToken, Task<byte[]?>> pdf = lirePdf is null ? (guid, c) => LirePdfVidigedAsync(baseGreffe, greffe, guid, c) : (guid, c) => lirePdf(greffe, guid, c);
                foreach (var f in await DepotsInpi.ConstruireAsync(baseGreffe, cn, commune.OuvrirAsync, greffe, Reglages(), pdf, dossierSortie, Maintenant, ct))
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

    /// <summary>
    /// Le PDF d'un acte dans la base VidiGED DEPOT du greffe (PieceJointeSortant.PIJOSO_PIECE_JOINTEGetFile -> EdiArchive.GetFileInVidiged) : le
    /// catalogue commun.VIDIGED_BASE (Base\migrations\REC-013_vidiged-base.sql), puis l'emplacement du document dans son support -- la lecture
    /// de Serveur\Socle\EcransGeneres\TitreExecutoireV2.cs (LirePdfAsync, base JUDICIAIRE), ici sur la base DEPOT. Null si absent.
    /// </summary>
    private static async Task<byte[]?> LirePdfVidigedAsync(SqlConnection baseGreffe, string greffe, string guid, CancellationToken ct)
    {
        string? serveur = null, nomBase = null, compte = null, motDePasse = null;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) VIDB_SERVEUR_BD, VIDB_NOMBASE_BD, VIDB_USER_DIRECT, VIDB_PWD_DIRECT FROM commun.VIDIGED_BASE
            WHERE VIDB_CODE_GREFFE = @g AND VIDB_NOM = 'DEPOT' ORDER BY VIDB_ID_VIDB;
            """, baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 16) { Value = greffe });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                serveur = r.GetString(0).Trim();
                nomBase = r.GetString(1).Trim();
                compte = r.IsDBNull(2) ? "" : r.GetString(2).Trim();
                motDePasse = TitreExecutoireV2.Dechiffrer(r.IsDBNull(3) ? "" : r.GetString(3));
            }
        }
        if (serveur is null) throw new InvalidOperationException($"La base VidiGED DEPOT du greffe {greffe} n'est pas au catalogue commun.VIDIGED_BASE.");
        var cs = new SqlConnectionStringBuilder
        {
            DataSource = serveur, InitialCatalog = nomBase, UserID = compte, Password = motDePasse ?? "", ApplicationName = "Vidiged",
            TrustServerCertificate = true, ConnectTimeout = 15,
        };
        string? chemin = null;
        int offset = 0, longueur = 0;
        var compression = false;
        await using (var cn = new SqlConnection(cs.ConnectionString))
        {
            await cn.OpenAsync(ct);
            await using var cmd = new SqlCommand("""
                SELECT CODE_FORMAT_DOCUMENT.EXTENSION, CD.CHEMIN, FORMAT_DOCUMENT.COMPRESSION, FORMAT_DOCUMENT.OFFSET, FORMAT_DOCUMENT.LONGUEUR, DOCUMENT.NOM_DOC_SOURCE
                FROM CD INNER JOIN FORMAT_DOCUMENT ON CD.ID_CD = FORMAT_DOCUMENT.ID_CD INNER JOIN [DOCUMENT] ON FORMAT_DOCUMENT.ID_DOC = [DOCUMENT].ID_DOC
                INNER JOIN CODE_FORMAT_DOCUMENT ON FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT = CODE_FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT
                WHERE [DOCUMENT].GUID = @guid ORDER BY ISNULL(DATE_SUPPRESSION, GETDATE() + 1) DESC;
                """, cn);
            cmd.Parameters.Add(new SqlParameter("@guid", SqlDbType.VarChar, 40) { Value = guid });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                chemin = Convert.ToString(r["CHEMIN"], CultureInfo.InvariantCulture)?.Trim();
                offset = Convert.ToInt32(r["OFFSET"], CultureInfo.InvariantCulture) + 71;
                longueur = Convert.ToInt32(r["LONGUEUR"], CultureInfo.InvariantCulture) - 1;
                compression = r["COMPRESSION"] is bool c ? c : Convert.ToInt32(r["COMPRESSION"], CultureInfo.InvariantCulture) != 0;
                var source = Convert.ToString(r["NOM_DOC_SOURCE"], CultureInfo.InvariantCulture) ?? "";
                if (string.Equals((Convert.ToString(r["EXTENSION"], CultureInfo.InvariantCulture) ?? "").Trim(), Path.GetExtension(source), StringComparison.OrdinalIgnoreCase)) break;
            }
        }
        if (chemin is null || compression || longueur <= 0) return null;
        await using var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        f.Seek(offset, SeekOrigin.Begin);
        var octets = new byte[longueur];
        await f.ReadExactlyAsync(octets, ct);
        return octets;
    }
}

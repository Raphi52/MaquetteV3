using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES COMPTES ANNUELS DEPOSES A L'INPI (EDI « INPI_DCA ») recus et integres par la V3 (lot 8 du plan-e9308773, 19/12/2026).
//
// Ce qui arrive vraiment : les 23 804 depots DEMAT_DCA de RIG_DEV depuis 2025 sont TOUS d'origine INPI_DCA (SQL-DEV\DEV, lu le
// 19/12/2026) ; l'ancien chemin Infogreffe (EdiDematDCA, DematDCAEdiEntrant.cs, EDI « DEMAT_DCA ») n'a plus aucun flux dans
// EDI_GREFFE_2025. La V2 : Edi\DLL\EdiMetier\EdiFluxGenerique\InpiDca\ (InpiDcaEdiEntrant.cs, EdiInpiDca.cs) et Dca\FluxGeneriqueDca.cs :
//   1. RECUPERER (EdiInpiDca.TraiterDcas, :238-318) : l'automate lit l'API du guichet unique de l'INPI (DCA « VALIDATION_PENDING »),
//      telecharge les pieces et les met dans un zip <greffe>_DCA_<id>.zip (CreateZipFile, :16-217 : dca_inpi.xml, le JSON complet,
//      annual_account.xml, pieces_jointes.xml et les PDF « <id piece>-<nom> »), puis ACQUITTE le depot aupres de l'INPI ;
//   2. TRAITER (EdiInpiDca.TraiterFichier, :320-488) : le zip devient UN flux avec ses pieces, et sa reference « IdRequest=...;NumLiasse=... » ;
//   3. INTEGRER (FluxGeneriqueDca.IntegrerRigInpiDca, :372-516) : dans la base du greffe, une affaire « DCA Demat », une demande DCADEMAT
//      qualifiee, une ligne DEMAT_DCA, les pieces deposees dans le dossier du depot (bilan et declarations assembles, :1342-1497).
// La V3 fait 2 et 3 depuis SA base (edi.* de la base commune, v2.* et rec.* de la base V3 du greffe). Elle NE FAIT PAS 1 : elle n'appelle
// pas l'INPI et n'acquitte rien (aucun envoi) ; elle prend les zips deposes dans le dossier de reception (DematReception.cs).
// Banc de preuve, rejoue sur des depots reels de la copie de dev et compare a ce que RIG v2 en a fait : tests\EchangesCheck\Demat.cs.
// ============================================================

/// <summary>Ce que la reception d'un zip a fait : le fichier inscrit, ses flux, et l'erreur s'il n'a pas pu etre traite.</summary>
public sealed record BilanReceptionDemat(string Fichier, int? IdFichier, int Flux, string? Erreur);

/// <summary>Ce que l'integration d'un greffe a fait : flux a integrer, flux traites (integres, annules ou mis en erreur), et les erreurs.</summary>
public sealed record BilanIntegrationDemat(string Greffe, int AIntegrer, int Traites, IReadOnlyList<string> Erreurs);

public static class DematComptesAnnuels
{
    /// <summary>Le code de l'EDI (EDI_ENTRANT.EDIENT_CODE_EDI de la V2).</summary>
    public const string CodeEdi = "INPI_DCA";

    /// <summary>La regularisation d'un depot deja recu (« 3801_DCA_MAJ_2953114.zip », 117 487 flux integres par la V2 en 2025) : le depot remplace,
    /// une ligne DEMAT_MAJFO_DCA (_CreerInpiDematMajfoDca) et le dossier des pieces refait (DeposerPiecesDcaInpi, isMaj).</summary>
    public const string CodeMaj = "INPI_DCA_MAJ";

    /// <summary>Le processus de la demande creee (FluxGeneriqueDca.cs:627) et l'origine de la ligne DEMAT_DCA (:441).</summary>
    public const string Processus = "DCADEMAT", Origine = "INPI_DCA";

    /// <summary>Les fichiers du zip (RigServiceWeb\InpiDca.cs:12-16).</summary>
    public const string FichierDca = "dca_inpi.xml", FichierJsonComplet = "dca_inpi_json_complet.json", FichierAnnualAccount = "annual_account.xml",
                        FichierPieces = "pieces_jointes.xml";

    /// <summary>L'agent de RIG v2 au nom duquel l'EDI cree la demande (Utilisateur.GetUtilisateurByName("AMISERVICE"), FluxGeneriqueDca.cs:651).</summary>
    public const string AgentEdi = "AMISERVICE";

    /// <summary>Etat de la ligne DEMAT_DCA a sa creation : eDematEtatTraitement.IntegreSucces (RigMetier\RCS\Demat\Demat.cs:28 ; DematDCA.cs:106).</summary>
    public const string EtatDematIntegre = "1";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    // ------------------------------------------------------------------------------------------------ 2. TRAITER LE ZIP RECU

    /// <summary>
    /// EdiInpiDca.TraiterFichier de la V2 (:320-488) : le zip <paramref name="nom"/> (« 3801_DCA_2841034.zip » : le greffe est ses 4 premiers
    /// caracteres) est inscrit dans la base commune, puis decoupe en UN flux et ses pieces ; la reference du flux est ecrite en dernier
    /// (FDDA 18009 : un flux sans reference n'est pas integre). Un zip deja recu sous ce nom n'est pas repris (Inpi.CheckCreateFicent).
    /// En erreur, le fichier reste inscrit avec son erreur et aucun flux (la V2 gardait le flux commence, sans reference : jamais integre).
    /// </summary>
    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection commune, string nom, byte[] zip, string? origine, DateTime maintenant,
                                                               CancellationToken ct, string code = CodeEdi)
    {
        // Plusieurs regularisations d'un depot portent le meme nom (Inpi.CheckCreateFicent) : seule la copie a l'octet pres est ecartee.
        await using (var deja = new SqlCommand("""
            SELECT TOP (1) Id FROM edi.FichierEntrant WHERE CodeEdi = @edi AND Nom = @nom AND Etat <> 0 AND (@edi = 'INPI_DCA' OR Contenu = @zip) ORDER BY Id;
            """, commune))
        {
            deja.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = code });
            deja.Parameters.Add(new SqlParameter("@zip", SqlDbType.VarBinary, -1) { Value = zip });
            deja.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 128) { Value = nom });
            if (await deja.ExecuteScalarAsync(ct) is int idDeja)
                return new BilanReceptionDemat(nom, null, 0, $"Le fichier \"{nom}\" a déjà été réceptionné (fichier entrant d'id {idDeja}) : il n'est pas repris.");
        }
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, code, nom, "ZIP", zip, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        string? erreur = null;
        byte[]? xmlt = null;
        var flux = 0;
        if (nom.Length < 4)
            erreur = $"Impossible de récupérer le code greffe dans le nom fichier entrant d'id {idFichier}";
        else
        {
            var greffe = nom[..4];
            await using (var point = new SqlCommand("SAVE TRANSACTION decoupe;", commune, tx)) await point.ExecuteNonQueryAsync(ct);
            try
            {
                using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
                var octetsDca = Entree(archive, FichierDca);
                if (DcaInpiRecu.Lire(octetsDca) is not { } dca)
                    erreur = $"Erreur de chargement du fichier '{FichierDca}' dans le fichier entrant {nom}";
                else
                {
                    var idFlux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, code, greffe, "XML", null, null, null, maintenant, ct);
                    flux = 1;
                    await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, FichierDca, "XML", "XML-TECHNIQUE", octetsDca, maintenant, ct);
                    xmlt = octetsDca;
                    if (archive.GetEntry(FichierJsonComplet) is not null)
                        await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, FichierJsonComplet, "TXT", "", Entree(archive, FichierJsonComplet), maintenant, ct);
                    await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, FichierAnnualAccount, "XML", "XML-FONCTIONNEL", Entree(archive, FichierAnnualAccount), maintenant, ct);
                    var catalogue = Entree(archive, FichierPieces);
                    await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, FichierPieces, "XML", "XML-METADATA", catalogue, maintenant, ct);
                    string? erreurFlux = null;
                    foreach (var piece in PieceInpi.Lire(catalogue))
                    {
                        var nomZip = piece.Id.ToString(CultureInfo.InvariantCulture) + "-" + piece.NomDocument;
                        if (archive.GetEntry(nomZip) is { } entree)
                            await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, entree.Name, TypeFichier(piece.Extension), piece.TypeDocument,
                                Octets(entree), maintenant, ct);
                        else
                            erreurFlux = $"Impossible de trouver la pièce jointe {nomZip} dans le fichier entrant {nom}";   // SetErreurIntegration : le flux passe en erreur
                    }
                    var reference = new ParametresV2()
                        .Fixer("IdRequest", dca.Id.ToString(CultureInfo.InvariantCulture))
                        .Fixer("NumLiasse", dca.T("annualAccount/liasseNumber"))
                        .Fixer("Siren", dca.T("annualAccount/siren"))
                        .Fixer("Deno", string.IsNullOrEmpty(dca.T("annualAccount/companyName")) ? dca.T("annualAccount/referenceMandataire") : dca.T("annualAccount/companyName"))
                        .Fixer("NumNational", dca.T("annualAccount/numNat"))
                        // FDDA 17329 : modeExpert != null ? (bool)depotModeExpert : false ; bool.ToString() de .NET : « True » / « False ».
                        .Fixer("ModeExpert", (dca.E("annualAccount/content/comptesAnnuels/modeExpert") is not null
                                              && dca.B("annualAccount/content/comptesAnnuels/depotModeExpert") == true) ? "True" : "False");
                    await FluxEntrants.ModifierFluxAsync(commune, tx, idFlux, erreurFlux is null ? null : EtatsFluxEntrant.ErreurIntegration,
                        reference.ToString(), erreurFlux, ct);
                }
            }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or XmlException or IOException or FormatException)
            {
                await using (var retour = new SqlCommand("ROLLBACK TRANSACTION decoupe;", commune, tx)) await retour.ExecuteNonQueryAsync(ct);
                flux = 0;
                xmlt = null;
                erreur = $"Impossible d'enregistrer le flux entrant correspondant au fichier '{nom}' : {e.Message}";
            }
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur,
            maintenant, xmlt, xmlt is null ? null : FichierDca, ct);
        await tx.CommitAsync(ct);
        return new BilanReceptionDemat(nom, idFichier, flux, erreur);
    }

    private static byte[] Entree(ZipArchive archive, string nom)
        => archive.GetEntry(nom) is { } e ? Octets(e) : throw new InvalidOperationException($"le fichier {nom} manque dans le zip");

    private static byte[] Octets(ZipArchiveEntry entree)
    {
        using var s = entree.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    /// <summary>FichierType de la V2 (Enum.Parse de documentExtension, EdiInpiDca.cs:448) : PDF, XML, TXT, ZIP...</summary>
    private static string TypeFichier(string? extension)
    {
        var t = (extension ?? "").Trim().ToUpperInvariant();
        return t is "PDF" or "XML" or "TXT" or "ZIP" or "TIF" or "JPG" or "PNG" or "DOC" or "RTF"
            ? t : throw new InvalidOperationException($"type de pièce inconnu : « {extension} »");
    }

    // ------------------------------------------------------------------------------------------------ 3. INTEGRER DANS LE GREFFE

    /// <summary>
    /// IntegrerRig(greffe) de la V2 (InpiDcaEdiEntrant.cs:59-71) : chaque flux « extrait » de ce greffe est integre (un flux sans
    /// reference attend, FDDA 18009). <paramref name="dossierPieces"/> : le dossier des depots, un sous-dossier par greffe puis par
    /// ligne DEMAT_DCA (RigGreffe.GetDematDCAPath de la V2 : partage INTEGRATION_BILANS_DEMAT$). <paramref name="horloge"/> date les
    /// ecritures (DateTime.Now de la V2).
    /// </summary>
    public static async Task<BilanIntegrationDemat> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, string dossierPieces,
                                                                 DistributeurNumeros numeros, Func<DateTime> horloge, CancellationToken ct)
    {
        var erreurs = new List<string>();
        // Les depots d'abord : une regularisation peut etre recue dans le meme passage que son depot.
        List<FluxEntrantAIntegrer> flux = [.. await FluxEntrants.AIntegrerAsync(commune, CodeEdi, greffe, ct), .. await FluxEntrants.AIntegrerAsync(commune, CodeMaj, greffe, ct)];
        var traites = 0;
        foreach (var f in flux)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(f.Reference))
            {
                erreurs.Add($"FluxGeneriqueDca.IntegrerRigInpiDca : le flux entrant {f.Id} n'est pas encore prêt pour être traité");
                continue;
            }
            if (await IntegrerAsync(commune, baseGreffe, f, dossierPieces, numeros, horloge(), erreurs, ct)) traites++;
        }
        if (traites != flux.Count)
            erreurs.Add($"InpiDcaEdiEntrant.IntegrerRig : le nombre de flux entrants intégrés {traites} est différent du nombre à intégrer {flux.Count} pour le greffe {greffe}");
        return new BilanIntegrationDemat(greffe, flux.Count, traites, erreurs);
    }

    /// <summary>La demande ecrite ou retrouvee : ce que la reference du flux en dit.</summary>
    private sealed record DemandeDuFlux(int Id, string Numero, string? Nom, string? Processus);

    /// <summary>FluxGeneriqueDca.IntegrerRigInpiDca de la V2 (:372-516), pour un flux. Rend faux si le flux n'a pas pu etre note.</summary>
    private static async Task<bool> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, FluxEntrantAIntegrer f, string dossierPieces,
                                                  DistributeurNumeros numeros, DateTime le, List<string> erreurs, CancellationToken ct)
    {
        var dca = f.Piece(FichierDca) is { } p ? DcaInpiRecu.Lire(p.Contenu) : null;
        if (dca is null)
        {
            // La V2 leve sur dcaInpi.id (:415) : son try global annule et journalise, le flux reste « extrait » (repris au passage suivant).
            erreurs.Add($"FluxGeneriqueDca.IntegrerRigInpiDca : flux entrant {f.Id} sans {FichierDca} lisible");
            return false;
        }
        var catalogue = f.Piece(FichierPieces) is { } c ? PieceInpi.Lire(c.Contenu) : [];
        var etat = EtatsFluxEntrant.Integre;
        string? erreur = null;
        DemandeDuFlux? demande = null;
        var maj = false;
        var depot = new DossierDepot();
        await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
        {
            var geste = new GesteEnCours(baseGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                new Appelant(0, AgentEdi, AgentEdi, false, false, false), le, numeros);
            try
            {
                var origine = await DematParIdRequestAsync(geste, dca.Id, ct);
                maj = origine is not null;
                var deja = origine is not null && await DejaIntegreAsync(geste, origine.Id, f, ct);
                if (origine is null)
                {
                    if (f.CodeEdi == CodeMaj) throw new InvalidOperationException("mise à jour d'un DCA jamais reçu.");
                    if (await DoublonAsync(geste, dca.T("annualAccount/numNat"), ct) is { } doublon)
                        (etat, erreur) = (EtatsFluxEntrant.ErreurIntegration, doublon);   // #395
                    else
                    {
                        demande = await CreerAsync(geste, f, dca, catalogue, dossierPieces, depot, ct);
                    }
                }
                else
                {
                    // Mise a jour d'un DCA (regularisation, :453-479).
                    demande = origine.Demande;
                    if (deja) maj = f.CodeEdi == CodeMaj;   // coupure entre les deux bases : le greffe l'a deja, on ne finit que le flux
                    else if (origine.Etat is "V" or "O" or "T")
                        (etat, erreur) = (EtatsFluxEntrant.Annule,
                            "Motif d'annulation : Réception d'une mise à jour de DCA sur une demande " + (origine.Etat switch { "V" => "Validee", "O" => "Refusee", _ => "Terminee" }));
                    else if (origine.Etat == "Y")
                        throw new InvalidOperationException("La demande est en attente de dépot de pièces.\r\n\r\nVérifiez dans l'edi entrant 'INPI_PJ_DEPOT' que les pièces du DCA ont bien été déposés puis remettre ce flux en 'Extrait avec succès'.");
                    else
                        await RegulariserAsync(geste, f, dca, catalogue, origine, dossierPieces, depot, ct);
                }
                await tx.CommitAsync(ct);
                depot.Valider();
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                depot.Annuler();
                demande = null;   // :483 : les infos de la demande ne vont pas dans la reference
                (etat, erreur) = (EtatsFluxEntrant.ErreurIntegration, $"Erreur d'intégration du flux entrant d'id {f.Id} sur le greffe {f.CodeGreffe} : {e.Message}");
                erreurs.Add("FluxGeneriqueDca.IntegrerRig : " + erreur);
            }
        }
        var reference = new ParametresV2(f.Reference);
        if (demande is not null)
        {
            reference.Fixer("CreateDemat", maj ? "Non" : "Oui").Fixer("NumDemande", demande.Numero);
            if (!string.IsNullOrWhiteSpace(demande.Processus)) reference.Fixer("Proc", demande.Processus);
            reference.Fixer("NomDemande", demande.Nom);
        }
        try
        {
            await FluxEntrants.FinirFluxAsync(commune, f.Id, etat, demande?.Id, reference.ToString(), erreur, le, ct);
            return true;
        }
        catch (SqlException e)
        {
            erreurs.Add($"FluxGeneriqueDca.IntegrerRigInpiDca : le flux entrant {f.Id} n'a pas pu être noté : {e.Message}");
            return false;
        }
    }

    private sealed record DematExistante(int Id, string? Etat, DemandeDuFlux Demande);

    /// <summary>La ligne DEMAT_DCA deja creee pour ce depot de l'INPI (DematDCA.ClauseSelect("DMTDCA_IDREQUEST", ..., 1, origine INPI_DCA), :414).</summary>
    private static async Task<DematExistante?> DematParIdRequestAsync(GesteEnCours geste, int idRequest, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMTDCA_ID_DMTDCA, m.DMND_ID_DMND, m.DMND_NUM_DEMANDE, m.DMND_NOM, m.DMND_CODE_PROSS, m.DMND_ETAT_DEMANDE
            FROM v2.DEMAT_DCA AS d LEFT JOIN v2.DEMANDE AS m ON m.DMND_ID_DMND = d.DMTDCA_ID_DMND
            WHERE d.DMTDCA_IDREQUEST = @id AND d.DMTDCA_ORIGINE = @origine ORDER BY d.DMTDCA_ID_DMTDCA
            """, ct, new SqlParameter("@id", idRequest.ToString(CultureInfo.InvariantCulture)), new SqlParameter("@origine", Origine));
        if (!await r.ReadAsync(ct)) return null;
        string? T(int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);
        return new DematExistante(r.GetInt32(0), T(5), new DemandeDuFlux(r.IsDBNull(1) ? 0 : r.GetInt32(1), T(2) ?? "", T(3), T(4)));
    }

    /// <summary>EdiInpiDca.ExistDcaAvecNumeroNational (:490-499, #395) : le message si un DCA porte deja ce numero national, null sinon.</summary>
    private static async Task<string?> DoublonAsync(GesteEnCours geste, string? numNat, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) DMTDCA_ID_DMTDCA, DMTDCA_IDREQUEST, DMTDCA_DATE_CREATION FROM v2.DEMAT_DCA WHERE DMTDCA_NUMERO_NATIONAL_INPI = @n ORDER BY DMTDCA_ID_DMTDCA
            """, ct, new SqlParameter("@n", (object?)numNat ?? DBNull.Value));
        if (!await r.ReadAsync(ct)) return null;
        return $"Le numéro national INPI {numNat} est déjà associée au DCA d'id request {(r.IsDBNull(1) ? "" : r.GetString(1))} qui a été créé dans RIG le " +
               $"{r.GetDateTime(2).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} (id DEMAT_DCA : {r.GetInt32(0).ToString(CultureInfo.InvariantCulture)})";
    }

    /// <summary>Le dossier du depot : DossierRCS.GetDossierRCSLastByNumSiren(siren, greffe, false, true) (_Dossier\DossierRCS.cs:415-421).</summary>
    internal sealed record DossierDuDepot(int Id, string NumeroGestion, string Designation);

    internal static async Task<DossierDuDepot?> DossierAsync(GesteEnCours geste, string? siren, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(siren)) return null;
        var avecPm = await TableAsync(geste, "v2.INSCRIT_PM", ct);
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) s.Id, s.NumeroGestion, {(avecPm ? "(SELECT TOP (1) p.INSPM_DENOMINATION_USAGE FROM v2.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.Id ORDER BY p.INSPM_ID_INSPM)" : "NULL")} AS Pm,
                   {(avecPm ? "CASE WHEN EXISTS (SELECT 1 FROM v2.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.Id) THEN 1 ELSE 0 END" : "0")} AS EstPm,
                   RTRIM(e.Patronyme) AS Patronyme, RTRIM(e.NomUsage) AS NomUsage, RTRIM(e.Prenom) AS Prenom
            FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            WHERE s.Siren = @siren AND s.TypeRcs <> 'AC'
            ORDER BY CASE WHEN s.DateRadiation IS NULL THEN 1 ELSE 2 END, s.DateImmatriculation DESC, s.Id DESC
            """, ct, new SqlParameter("@siren", siren));
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => r[c] is DBNull ? "" : Convert.ToString(r[c], CultureInfo.InvariantCulture) ?? "";
        // DesignationSansCivilite (:604) : la denomination d'usage de l'inscrit PM ; une personne physique : nom d'usage (sinon patronyme) et
        // prenom -- la V2 ajoute « né(e) <patronyme> » quand il differe (Metier.DesignationSansCivilite), ce que rcs.Identite ne dit pas.
        var designation = Convert.ToInt32(r["EstPm"], CultureInfo.InvariantCulture) == 1 ? T("Pm")
            : T("Patronyme").Length > 0 ? string.Join(' ', new[] { T("NomUsage").Length > 0 ? T("NomUsage") : T("Patronyme"), T("Prenom") }.Where(x => x.Length > 0))
            : "";
        return new DossierDuDepot(r.GetInt32(0), T("NumeroGestion"), designation);
    }

    private static async Task<bool> TableAsync(GesteEnCours geste, string table, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT CASE WHEN OBJECT_ID(@t, 'U') IS NULL THEN 0 ELSE 1 END", ct, new SqlParameter("@t", table));
        return await r.ReadAsync(ct) && r.GetInt32(0) == 1;
    }

    /// <summary>
    /// La creation d'un DCA (:423-450) : l'affaire « DCA Demat » et son montant INPI, la demande DCADEMAT qualifiee (_CreerDemandeArriveeInpi,
    /// :626-660), la ligne DEMAT_DCA (_CreerInpiDematDca, :685-730) et les pieces deposees (DeposerPiecesDcaInpi, :1342-1497). Tout ou rien :
    /// la transaction du greffe, et le dossier des pieces efface si elle est annulee.
    /// </summary>
    private static async Task<DemandeDuFlux> CreerAsync(GesteEnCours geste, FluxEntrantAIntegrer f, DcaInpiRecu dca,
        IReadOnlyList<PieceInpi> catalogue, string dossierPieces, DossierDepot depot, CancellationToken ct)
    {
        var siren = dca.T("annualAccount/siren");
        var dossier = await DossierAsync(geste, siren, ct);

        // L'affaire (Affaire.CreateAffaire, Facture\Affaire.cs:122-144) : « DCA Demat » + la designation du payeur, vide pour un flux de l'INPI
        // (FluxGeneriqueDca.DesignationPayeur, :88-98 : fluxGen est null hors CREFO/MAJFO), coupee a 70 ; le montant facture au deposant par
        // l'INPI pour le greffe (FDDA 17734) : greffesCarts.total, sinon la somme des paniers moins les 5,45 de l'INPI.
        var (cree, refus) = await CreationV2.CreerDemandeAsync(geste, Processus, CreationV2.EtatQualifiee, ct);
        if (cree is null) throw new InvalidOperationException(refus ?? "la demande n'a pas pu être créée");
        var montantInpi = MontantInpi(dca);
        var agent = await AgentEdiAsync(geste, ct);
        await geste.EcrireAsync("""
            UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = LEFT(@libelle, 70), AFFRE_INPI_MONTANT_TTC = ISNULL(@inpi, AFFRE_INPI_MONTANT_TTC),
                   AFFRE_ID_UTLST_CREATION = @agent WHERE AFFRE_ID_AFFRE = @id
            """, ct, new SqlParameter("@libelle", "DCA Demat "), new SqlParameter("@inpi", SqlDbType.Money) { Value = (object?)montantInpi ?? DBNull.Value },
            new SqlParameter("@agent", (object?)agent?.IdV2 ?? DBNull.Value), new SqlParameter("@id", cree.IdAffaire));

        // La demande : nom « <designation> <id INPI> <liasse> (<cloture>) » (fiche 17488), le numero de gestion du dossier, l'arrivee EDI
        // (Demande.CreateDemande, Demande.cs:476-517 ; ModeArrivee « EDI »), qualifiee et cloturee « Q » (Cloturer, :738-760 : ligne du
        // rapport fermee, affaire deverrouillee), « arrivee saisie » (pour qu'elle ne soit pas supprimee), l'agent AMISERVICE, la liasse.
        string? nom = null, numGestion = null;
        if (dossier is not null)
        {
            nom = dossier.Designation + " " + dca.Id.ToString(CultureInfo.InvariantCulture);
            if (dca.T("annualAccount/liasseNumber") is { } liasse) nom += " " + liasse;
            if (Date(dca.T("annualAccount/content/comptesAnnuels/dateCloture")) is { } cloture)
                nom += " (" + cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + ")";
            numGestion = dossier.NumeroGestion;
        }
        var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, cree.Id, Processus, CreationV2.EtatQualifiee, ct);
        if (refusArrivee is not null) throw new InvalidOperationException(refusArrivee);
        await geste.EcrireAsync("""
            UPDATE v2.ARRIVEE SET ARRV_MODE_ARRIVEE = 'EDI' WHERE ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_DMND = @d)
            """, ct, new SqlParameter("@d", cree.Id));
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = NULLIF(LEFT(@nom, 255), ''), DMND_NUM_INDICATIF = NULLIF(@gestion, ''), DMND_ID_DSRCS = @dossier,
                   DMND_ARRIVEE_SAISIE = 1, DMND_NUM_LIAISON = @liasse, DMND_EN_COURS = 0, DMND_ETAT_DEMANDE = @etat,
                   DMND_ID_UTLST = ISNULL(@agent, DMND_ID_UTLST), DMND_NOM_UTILISATEUR = ISNULL(@nomAgent, DMND_NOM_UTILISATEUR)
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", (object?)nom ?? ""), new SqlParameter("@gestion", (object?)numGestion ?? ""),
            new SqlParameter("@dossier", (object?)dossier?.Id ?? DBNull.Value), new SqlParameter("@liasse", (object?)dca.T("annualAccount/liasseNumber") ?? DBNull.Value),
            new SqlParameter("@etat", CreationV2.EtatQualifiee), new SqlParameter("@agent", (object?)agent?.IdV2 ?? DBNull.Value),
            new SqlParameter("@nomAgent", (object?)agent?.Nom ?? DBNull.Value), new SqlParameter("@id", cree.Id));

        // La ligne DEMAT_DCA (_CreerInpiDematDca) : NOM_FICHIER « tmp » jusqu'au depot des pieces ; chaines coupees a leur colonne (TronqueChaines).
        var comptes = dca.E("annualAccount/content/comptesAnnuels")
                      ?? throw new InvalidOperationException("annualAccount.content.comptesAnnuels absent du DCA");
        var idDemat = await geste.InsererAsync("v2.DEMAT_DCA", "DMTDCA_ID_DMTDCA", new Dictionary<string, object?>
        {
            ["DMTDCA_DATE_CREATION"] = geste.Maintenant, ["DMTDCA_ETAT_TRAITEMENT"] = EtatDematIntegre, ["DMTDCA_DATE_RECEPTION_AT"] = geste.Maintenant,
            ["DMTDCA_NOM_FICHIER"] = "tmp", ["DMTDCA_CODE_IDENTIFIANT"] = Vide(FluxEntrants.Couper(siren, 9)),
            ["DMTDCA_NUM_GESTION"] = Vide(FluxEntrants.Couper(numGestion, 10)),
            ["DMTDCA_RAISON_SOCIALE"] = Vide(FluxEntrants.Couper(dca.T("annualAccount/companyName"), 50)), ["DMTDCA_DEPOT_EMETTEUR"] = "INPI",
            ["DMTDCA_NUMERO_NATIONAL_INPI"] = Vide(FluxEntrants.Couper(dca.T("annualAccount/numNat"), 50)),
            ["DMTDCA_IDREQUEST"] = dca.Id.ToString(CultureInfo.InvariantCulture), ["DMTDCA_ID_DMND"] = cree.Id,
            ["DMTDCA_CONFIDENTIALITE"] = Booleen(Fils(Sous(comptes, "compteBilan"), "confidentiel")) ?? false,
            ["DMTDCA_RESULTAT_CONFI"] = Booleen(Fils(Sous(comptes, "compteResultat"), "confidentiel")) ?? false,
            ["DMTDCA_PRESENTATION_SIMPLIFIEE"] = Booleen(Fils(comptes, "depotSimplifie")) ?? false,   // FDDA 17310
            ["DMTDCA_ORIGINE"] = Origine,
            ["DMTDCA_XML"] = XmlFonctionnel(dca, f.CodeGreffe, numGestion ?? ""), ["DMTDCA_XML_PAIEMENT"] = XmlPaiement(dca),
            ["DMTDCA_XMLT"] = Encoding.UTF8.GetString(f.Piece(FichierDca)!.Contenu).TrimStart('\uFEFF'),
            ["DMTDCA_DISPENSE_ANNEXE"] = false, ["DMTDCA_PURGE"] = false,
        }, ct);

        // Les pieces (metropole : depot synchrone ; l'asynchrone des greffes delocalises, INPI_PJ_DEPOT, n'est pas repris).
        depot.Chemin = Path.Combine(dossierPieces, f.CodeGreffe, idDemat.ToString("D10", CultureInfo.InvariantCulture));
        await NommerPiecesAsync(geste, idDemat, await DeposerPiecesAsync(geste, f, comptes, catalogue, depot.Chemin, false, ct), ct);
        return new DemandeDuFlux(cree.Id, cree.Numero, nom, Processus);
    }

    // « Mise à jour des noms de fichiers dans la table DEMAT_DCA » (fin de DeposerPiecesDcaInpi) : un nom vide laisse celui d'avant.
    private static async Task NommerPiecesAsync(GesteEnCours geste, int idDemat, NomsDesPieces noms, CancellationToken ct)
        =>
        await geste.EcrireAsync("""
            UPDATE v2.DEMAT_DCA SET DMTDCA_NOM_FICHIER = NULLIF(@bilan, ''),
                   DMTDCA_NOM_FICHIER_DECLA_CONFI = ISNULL(NULLIF(@confi, ''), DMTDCA_NOM_FICHIER_DECLA_CONFI),
                   DMTDCA_NOM_FICHIER_RESULTAT_CONFI = ISNULL(NULLIF(@resultat, ''), DMTDCA_NOM_FICHIER_RESULTAT_CONFI),
                   DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE = ISNULL(NULLIF(@simplifie, ''), DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE),
                   DMTDCA_NOM_FICHIER_RAPPORT_CAC = ISNULL(NULLIF(@cac, ''), DMTDCA_NOM_FICHIER_RAPPORT_CAC),
                   DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE = ISNULL(NULLIF(@synthese, ''), DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE)
            WHERE DMTDCA_ID_DMTDCA = @id
            """, ct, new SqlParameter("@bilan", noms.Bilan), new SqlParameter("@confi", noms.Confi), new SqlParameter("@resultat", noms.Resultat),
            new SqlParameter("@simplifie", noms.BilanSimplifie), new SqlParameter("@cac", noms.Cac), new SqlParameter("@synthese", noms.Synthese),
            new SqlParameter("@id", idDemat));

    // Un depot rejoue apres une coupure (memes octets que la ligne DEMAT_DCA), ou une regularisation deja notee pour ce flux.
    private static async Task<bool> DejaIntegreAsync(GesteEnCours geste, int idDemat, FluxEntrantAIntegrer f, CancellationToken ct)
    {
        await using var r = f.CodeEdi == CodeMaj
            ? await geste.LireAsync("SELECT 1 FROM v2.DEMAT_MAJFO_DCA WHERE MAJFO_ID_DMTDCA = @d AND MAJFO_ID_FLUENT = @f AND MAJFO_SENS = 'E'", ct,
                new SqlParameter("@d", idDemat), new SqlParameter("@f", f.Id))
            : await geste.LireAsync("SELECT 1 FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMTDCA = @d AND DMTDCA_XMLT = @x", ct, new SqlParameter("@d", idDemat),
                new SqlParameter("@x", SqlDbType.VarChar, -1) { Value = Encoding.UTF8.GetString(f.Piece(FichierDca)!.Contenu).TrimStart('\uFEFF') });
        return await r.ReadAsync(ct);
    }

    /// <summary>La regularisation d'un depot encore ouvert (:461-479) : une ligne DEMAT_MAJFO_DCA, le montant de l'affaire, et les pieces deposees de
    /// nouveau dans un dossier refait. Le dossier d'avant est garde a cote jusqu'a la validation du greffe : annulee, elle le remet en place.</summary>
    private static async Task RegulariserAsync(GesteEnCours geste, FluxEntrantAIntegrer f, DcaInpiRecu dca, IReadOnlyList<PieceInpi> catalogue, DematExistante origine,
        string dossierPieces, DossierDepot depot, CancellationToken ct)
    {
        int ordre;
        string? gestion;
        await using (var r = await geste.LireAsync("""
            SELECT (SELECT ISNULL(MAX(m.MAJFO_NUM_ORDRE), 1) + 1 FROM v2.DEMAT_MAJFO_DCA m WHERE m.MAJFO_ID_DMTDCA = d.DMTDCA_ID_DMTDCA AND m.MAJFO_SENS = 'E'), d.DMTDCA_NUM_GESTION
            FROM v2.DEMAT_DCA d WHERE d.DMTDCA_ID_DMTDCA = @d
            """, ct, new SqlParameter("@d", origine.Id)))
        {
            await r.ReadAsync(ct);
            (ordre, gestion) = (Convert.ToInt32(r[0], CultureInfo.InvariantCulture), r.IsDBNull(1) ? null : r.GetString(1).TrimEnd());
        }
        await geste.InsererAsync("v2.DEMAT_MAJFO_DCA", "MAJFO_ID_MAJFO", new Dictionary<string, object?>
        {
            ["MAJFO_ID_DMTDCA"] = origine.Id, ["MAJFO_SENS"] = "E", ["MAJFO_DATE_CREATION"] = geste.Maintenant, ["MAJFO_NUM_ORDRE"] = ordre, ["MAJFO_ID_DMND"] = origine.Demande.Id,
            ["MAJFO_ID_FLUENT"] = f.Id, ["MAJFO_EMETTEUR"] = "INPI", ["MAJFO_INDICE_TRANS"] = dca.T("annualAccount/id"),
            ["MAJFO_XML_FONCTIONNEL"] = XmlFonctionnel(dca, f.CodeGreffe, gestion ?? ""), ["MAJFO_XML_PAIEMENT"] = XmlPaiement(dca),
            ["MAJFO_XML_TECHNIQUE"] = Encoding.UTF8.GetString(f.Piece(FichierDca)!.Contenu).TrimStart('\uFEFF'),
        }, ct);
        if (MontantInpi(dca) is { } montant)
            await geste.EcrireAsync("""
                UPDATE v2.AFFAIRE SET AFFRE_INPI_MONTANT_TTC = @m WHERE AFFRE_ID_AFFRE = (SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_ID_DMND = @d)
                """, ct, new SqlParameter("@m", montant), new SqlParameter("@d", origine.Demande.Id));
        var comptes = dca.E("annualAccount/content/comptesAnnuels") ?? throw new InvalidOperationException("annualAccount.content.comptesAnnuels absent du DCA");
        depot.Remplacer(Path.Combine(dossierPieces, f.CodeGreffe, origine.Id.ToString("D10", CultureInfo.InvariantCulture)));
        await geste.EcrireAsync("""
            UPDATE v2.DEMAT_DCA SET DMTDCA_NOM_FICHIER_DECLA_CONFI = NULL, DMTDCA_NOM_FICHIER_RESULTAT_CONFI = NULL, DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE = NULL
            WHERE DMTDCA_ID_DMTDCA = @d
            """, ct, new SqlParameter("@d", origine.Id));
        await NommerPiecesAsync(geste, origine.Id, await DeposerPiecesAsync(geste, f, comptes, catalogue, depot.Chemin!, true, ct), ct);
    }

    /// <summary>Le montant facture au deposant pour le greffe (FDDA 17734) : greffesCarts.total, sinon les paniers moins les 5,45 de l'INPI.</summary>
    private static decimal? MontantInpi(DcaInpiRecu dca) => dca.E("annualAccount/greffesCarts") is not null
        ? Convert.ToDecimal(Entier(dca.T("annualAccount/greffesCarts/total")), CultureInfo.InvariantCulture) / 100
        : dca.E("annualAccount/carts") is { } carts
            ? Convert.ToDecimal(carts.Elements().Sum(x => Reel(Fils(x, "total"))) - 545, CultureInfo.InvariantCulture) / 100
            : null;

    /// <summary>Le dossier des pieces d'un depot, connu des sa creation : efface si la transaction du greffe est annulee, celui d'avant remis.</summary>
    private sealed class DossierDepot
    {
        public string? Chemin;
        private string? avant;

        public void Remplacer(string chemin)
        {
            Chemin = chemin;
            if (!Directory.Exists(chemin)) return;
            avant = chemin + ".avant-" + Guid.NewGuid().ToString("N");
            Directory.Move(chemin, avant);
        }

        public void Annuler()
        {
            if (Chemin is not null && Directory.Exists(Chemin)) Directory.Delete(Chemin, true);
            if (avant is not null) Directory.Move(avant, Chemin!);
        }

        public void Valider() { if (avant is not null) Directory.Delete(avant, true); }
    }

    private sealed record AgentV2(int? IdV2, string Nom);

    /// <summary>AMISERVICE dans les comptes de la base du greffe (soc.Compte repris de UTILISATEUR) ; null s'il n'y est pas (la V2 garde alors l'agent courant).</summary>
    private static async Task<AgentV2?> AgentEdiAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) IdV2, Nom FROM soc.Compte WHERE CompteWindows = @c ORDER BY Id", ct, new SqlParameter("@c", AgentEdi));
        return await r.ReadAsync(ct) ? new AgentV2(r.IsDBNull(0) ? null : r.GetInt32(0), r.IsDBNull(1) ? AgentEdi : r.GetString(1)) : null;
    }

    // ------------------------------------------------------------------------------------------------ LES PIECES DU DEPOT

    /// <summary>Les noms des fichiers deposes, ceux que DEMAT_DCA retient (vide : pas de fichier).</summary>
    public sealed record NomsDesPieces(string Bilan, string Confi, string Resultat, string BilanSimplifie, string Cac, string Synthese);

    private sealed record TypePieceCrefo(string Categorie, string Valeur, string InpiPj, int? Ordre);

    /// <summary>
    /// DeposerPiecesDcaInpi de la V2 (:1342-1497), cas d'un greffe de metropole : selon le niveau de confidentialite du depot, le bilan, la
    /// declaration de confidentialite, le compte de resultat, le rapport du commissaire et le document de synthese sont ASSEMBLES (un PDF
    /// fait des pieces de leurs types, TYPE_PJ_CREFO, _FusionnerPdf :1018-1072) et numerotes « 1-Bilan Complet.pdf »... ; puis chaque PDF
    /// recu est depose sous « <type>-<nom> » (_DeposerAttachmentsInpi, :1250-1272). Un assemblage sans piece ne depose rien et son nom est vide.
    /// </summary>
    private static async Task<NomsDesPieces> DeposerPiecesAsync(GesteEnCours geste, FluxEntrantAIntegrer f, XElement comptes, IReadOnlyList<PieceInpi> catalogue,
                                                               string dossier, bool maj, CancellationToken ct)
    {
        var types = new List<TypePieceCrefo>();
        await using (var r = await geste.LireAsync("""
            SELECT R_TYPEPJCREF_CATEG_PJ, R_TYPEPJCREF_VALEUR, R_TYPEPJCREF_INPI_PJ, R_TYPEPJCREF_NUM_ORDRE FROM v2.TYPE_PJ_CREFO
            """, ct))
            while (await r.ReadAsync(ct))
                types.Add(new TypePieceCrefo(r.IsDBNull(0) ? "" : r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2),
                    r.IsDBNull(3) ? null : Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture)));
        Directory.CreateDirectory(dossier);
        var pdf = f.Pieces.Where(p => string.Equals(p.Type, "PDF", StringComparison.OrdinalIgnoreCase)).ToList();
        // « isCacConfi » : une declaration de confidentialite du rapport du commissaire (PJ_148) parmi les PDF recus.
        var cacConfi = pdf.Any(p => p.Reference == "PJ_148");

        IEnumerable<TypePieceCrefo> Bilan(Func<TypePieceCrefo, bool> filtre) => types.Where(t => t.Categorie == "BILAN" && filtre(t));
        static Func<TypePieceCrefo, bool> Dans(params string[] valeurs) => t => valeurs.Contains(t.Valeur);
        static Func<TypePieceCrefo, bool> Hors(params string[] valeurs) => t => !valeurs.Contains(t.Valeur);
        string Assembler(string nom, IEnumerable<TypePieceCrefo> typesPj, bool synthese = false)
        {
            // L'ordre de la V2 : ORDER BY R_TYPEPJCREF_NUM_ORDRE (NULL d'abord), et dans un type, les pieces dans l'ordre recu.
            var sources = new List<byte[]>();
            foreach (var t in synthese ? typesPj.OrderByDescending(t => t.Categorie, StringComparer.Ordinal).ThenBy(t => t.Ordre ?? int.MinValue).ThenBy(t => t.Valeur, StringComparer.Ordinal)
                                       : typesPj.OrderBy(t => t.Ordre ?? int.MinValue).ThenBy(t => t.Valeur, StringComparer.Ordinal))
                foreach (var p in f.Pieces)
                    if (!string.IsNullOrWhiteSpace(p.Reference)
                        && (p.Reference.ToUpperInvariant() == t.Valeur || t.InpiPj.Contains(p.Reference.ToUpperInvariant(), StringComparison.Ordinal))
                        && !RemplaceeOuRetiree(catalogue, p))
                        sources.Add(p.Contenu);
            if (sources.Count == 0) return "";
            File.WriteAllBytes(Path.Combine(dossier, nom), AssemblerPdf(sources));
            return nom;
        }

        string bilan = "", confi = "", resultat = "", simplifie = "", cac = "", synthese;
        var confidentialite = Fils(comptes, "niveauConfidentialite");
        switch (confidentialite)
        {
            case "1":   // toutes les pieces sont confidentielles
                bilan = Assembler("1-Bilan Complet.pdf", Bilan(_ => true));
                confi = Assembler("2-Déclaration de confidentialité.pdf", types.Where(t => t.Categorie == "CONFI"));
                synthese = Assembler("3-Document de synthèse.pdf", Synthese(types), true);
                break;
            case "2":   // le compte de resultat (PJ_103, PJ_123) et sa declaration (PJ_149) sont confidentiels
                bilan = Assembler("1-Bilan Annuel.pdf", Bilan(cacConfi ? Hors("PJ_103", "PJ_123", "PJ_151", "PJ_129", "PJ_130", "PJ_131", "PJ_235") : Hors("PJ_103", "PJ_123", "PJ_151")));
                confi = Assembler("2-Déclaration de confidentialité.pdf", types.Where(t => t.Categorie == "CONFI"));
                resultat = Assembler("3-Compte de résultat.pdf", Bilan(cacConfi ? Dans("PJ_103", "PJ_123", "PJ_151", "PJ_129", "PJ_130", "PJ_131", "PJ_235") : Dans("PJ_103", "PJ_123", "PJ_151")));
                synthese = Assembler("4-Document de synthèse.pdf", Synthese(types), true);
                break;
            case "3":   // presentation simplifiee : le bilan simplifie public, le bilan complet et le CR confidentiels
                simplifie = Assembler("1-Bilan Simplifié.pdf", Bilan(cacConfi ? Hors("PJ_102", "PJ_104", "PJ_122", "PJ_123", "PJ_231", "PJ_232", "PJ_233", "PJ_129", "PJ_130", "PJ_131", "PJ_235")
                                                                       : Hors("PJ_102", "PJ_104", "PJ_122", "PJ_123", "PJ_231", "PJ_232", "PJ_233")));
                bilan = Assembler("2-bilan confidentiel.pdf", Bilan(cacConfi ? Dans("PJ_102", "PJ_104", "PJ_122", "PJ_123", "PJ_231", "PJ_232", "PJ_233", "PJ_129", "PJ_130", "PJ_131", "PJ_235")
                                                                     : Dans("PJ_102", "PJ_104", "PJ_122", "PJ_123", "PJ_231", "PJ_232", "PJ_233")));
                confi = Assembler("3-Déclaration de confidentialité.pdf", types.Where(t => t.Categorie == "CONFI"));
                synthese = Assembler("4-Document de synthèse.pdf", Synthese(types), true);
                break;
            case "4":   // le compte de resultat et les rapports du commissaire sont confidentiels
                bilan = Assembler("1-Bilan Complet.pdf", Bilan(Hors("PJ_103", "PJ_123", "PJ_151", "PJ_129", "PJ_130", "PJ_235")));
                confi = Assembler("2-Déclaration de confidentialité.pdf", types.Where(t => t.Categorie == "CONFI"));
                resultat = Assembler("3-Compte de résultat.pdf", Bilan(cacConfi ? Dans("PJ_103", "PJ_123", "PJ_151", "PJ_129", "PJ_130", "PJ_131", "PJ_235") : Dans("PJ_103", "PJ_123", "PJ_151")));
                if (!cacConfi)
                {
                    cac = Assembler("4-Rapport du commissaire au comptes.pdf", Bilan(Dans("PJ_129", "PJ_130", "PJ_131", "PJ_235")));
                    synthese = Assembler("5-Document de synthèse.pdf", Synthese(types), true);
                }
                else synthese = Assembler("4-Document de synthèse.pdf", Synthese(types), true);
                break;
            default:    // « 0 » ou absent : pas de confidentialite
                bilan = Assembler("1-Bilan Complet.pdf", Bilan(_ => true));
                synthese = Assembler("2-Document de synthèse.pdf", Synthese(types), true);
                break;
        }
        // Chaque PDF recu, sous « <type>-<nom> », prefixe de sa conformite s'il a ete remplace ou retire, ou s'il est neuf dans une regularisation.
        foreach (var p in pdf)
        {
            var nom = p.Reference + "-" + p.Nom;
            if (catalogue.FirstOrDefault(a => nom.Contains(a.Id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)) is { } a
                && (a.Conformite is "REPLACED" or "REMOVED" || maj && a.Conformite == "NEW"))
                nom = a.Conformite + "-" + nom;
            File.WriteAllBytes(Path.Combine(dossier, nom), p.Contenu);
        }
        return new NomsDesPieces(bilan, confi, resultat, simplifie, cac, synthese);
    }

    /// <summary>Le document de synthese : les types des categories SYNTH et 3-JUSTIF (Bug 17454 : ORDER BY categorie DESC, ordre).</summary>
    private static IEnumerable<TypePieceCrefo> Synthese(List<TypePieceCrefo> types) => types.Where(t => t.Categorie is "SYNTH" or "3-JUSTIF");

    /// <summary>_IsPjReplacedOrRemoved (:1004-1017) : la piece du catalogue dont l'id est dans son nom est « REPLACED » ou « REMOVED ».</summary>
    private static bool RemplaceeOuRetiree(IReadOnlyList<PieceInpi> catalogue, PieceEntrante p)
        => catalogue.FirstOrDefault(a => p.Nom.Contains(a.Id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)) is { Conformite: "REPLACED" or "REMOVED" };

    /// <summary>Les PDF mis bout a bout, dans l'ordre (la V2 : service de fusion, iTextSharp ou Aspose, :1046-1066).</summary>
    public static byte[] AssemblerPdf(IReadOnlyList<byte[]> sources)
    {
        using var sortie = new PdfDocument();
        foreach (var source in sources)
        {
            using var lu = PdfReader.Open(new MemoryStream(source), PdfDocumentOpenMode.Import);
            foreach (var page in lu.Pages) sortie.AddPage(page);
        }
        using var m = new MemoryStream();
        sortie.Save(m);
        return m.ToArray();
    }

    // ------------------------------------------------------------------------------------------------ LES XML DE LA LIGNE DEMAT_DCA

    /// <summary>
    /// DMTDCA_XML : RenseignerXmlDmtdca de la V2 (:875-994), serialise comme AmiSerialisation.SerializeObjetToString(objet, false, true, true)
    /// (XmlSerializer, declaration utf-8, indentation, sans espaces de noms). Les ecarts de la V2 sont gardes : la fin d'exercice ecrase son
    /// debut (:957-961, dateFin reste 0001-01-01), une date illisible vaut 0001-01-01.
    /// </summary>
    public static string XmlFonctionnel(DcaInpiRecu dca, string codeGreffe, string numGestion)
    {
        var comptes = dca.E("annualAccount/content/comptesAnnuels");
        var declarant = dca.E("annualAccount/content/declarant");
        var individu = Sous(declarant, "individu");
        var x = new DmatFonctionnelDpca
        {
            version = "V2015.01",
            identifiantDepot = new TypeIdentifiantDepot
            {
                codeGreffe = codeGreffe, siren = dca.T("annualAccount/siren"),
                typeDeCompte = Booleen(Fils(comptes, "comptesConsolides")) == true ? TypeDeCompte.CONSO : TypeDeCompte.SOLO,
                dateDeCloture = Date(Fils(comptes, "dateCloture")) ?? default,
            },
            infoEntreprise = new TypeInfoEntreprise
            {
                Item = individu is not null
                    ? new TypePersonnePhysique
                    {
                        nom = Sous(individu, "descriptionPersonne") is { } d ? Fils(d, "nom") : null,
                        prenom = Left(Prenoms(Sous(individu, "descriptionPersonne")) ?? "", 60),
                    }
                    : new TypePersonneMorale { denomination = Fils(Sous(declarant, "entrepriseMandataire"), "denomination") },
                adresseEmail = Fils(Sous(individu, "contact"), "mail"),
            },
            infoDepot = new TypeInfoDepot
            {
                numeroDeGestion = numGestion,
                periodeDeLExercice = new TypePeriode
                {
                    dateDebut = Date(Fils(comptes, "dateFinExerciceComptable")) ?? Date(Fils(comptes, "dateDebutExerciceComptable")) ?? default,
                },
                dateDeRemise = Date(dca.T("annualAccount/signedDate")) ?? default,
                dispenseAnnexe = Booleen(Fils(comptes, "dispenseDepotAnnexes")) ?? false,
                redepose = Booleen(Fils(comptes, "nouveauDepot")) ?? false,   // « nouveau depot » de l'INPI = « redepose » de la V2
            },
        };
        (x.infoDepot.Item, x.infoDepot.ItemElementName) = Fils(comptes, "niveauConfidentialite") switch
        {
            "1" => (true, ChoixConfidentialite.confidentialite),
            "2" or "4" => (true, ChoixConfidentialite.confidentialiteCompteResultat),
            "3" => (true, ChoixConfidentialite.publicationSimplifiee),
            _ => (false, ChoixConfidentialite.confidentialite),
        };
        return Serialiser(x);
    }

    /// <summary>DMTDCA_XML_PAIEMENT : RenseignerXmlPaiement de la V2 (:784-874) -- toujours une « carte bleue », le payeur etant le declarant.</summary>
    public static string XmlPaiement(DcaInpiRecu dca)
        // « temporairement, en attendant GreffeCarts, on enleve manuellement le montant INPI de 5.45 ».
        => XmlPaiement(dca.E("annualAccount/content/declarant"),
            dca.E("annualAccount/carts") is { } carts ? (carts.Elements().Sum(c => Reel(Fils(c, "total"))) - 545) / 100 : null,
            dca.T("annualAccount/referenceMandataire"), dca.T("annualAccount/signedDate"));

    /// <summary>Le paiement d'un depot de l'INPI ; le meme code dans la V2 pour les comptes et pour les actes (FluxGeneriqueDas.RenseignerXmlPaiement),
    /// au montant et a la date pres. Le montant s'ecrit comme double.ToString() sur un poste francais.</summary>
    internal static string XmlPaiement(XElement? declarant, double? montant, string? reference, string? le)
    {
        var individu = Sous(declarant, "individu");
        var carte = new TypePaiementCarteBleue { identitePayeur = new TypeIdentitePayeur() };
        static TypeAdresse Adresse(XElement a, XElement? individu) => new()
        {
            adresseEmail = Sous(individu, "contact") is { } c ? Fils(c, "mail") : null,
            numeroDeVoie = Fils(a, "numVoie"), typeDeVoie = Fils(a, "typeVoie"), libelleDeVoie = Fils(a, "voie"), localite = Fils(a, "commune"),
            complementDeLocalisation = Fils(a, "complementLocalisation"), codePostal = Fils(a, "codePostal"), codePays = Fils(a, "codePays"),
        };
        if (Fils(Sous(declarant, "lienEntreprise"), "typeDePersonne") == "ENTREPRISE")
        {
            if (Fils(Sous(declarant, "entrepriseMandataire"), "denomination") is { } denomination) carte.identitePayeur.nomPayeur = denomination;
            if (Sous(Sous(declarant, "entreprise"), "adresse") is { } a) carte.adressePayeur = Adresse(a, individu);
        }
        else
        {
            if (Sous(individu, "descriptionPersonne") is { } d)
            {
                carte.identitePayeur.nomPayeur = Fils(d, "nom");
                if (Sous(d, "prenoms") is not null) carte.identitePayeur.prenomPayeur = Left(Prenoms(d) ?? "", 60);
            }
            if (Sous(individu, "adresseDomicile") is { } a) carte.adressePayeur = Adresse(a, individu);
        }
        if (montant is { } m) carte.montantPaiement = m.ToString(Fr);
        carte.referencePaiement = reference;
        carte.dateHeurePaiement = Date(le, avecHeure: true) ?? default;
        return Serialiser(new DmatPaiement { version = "V2014.01", Item = carte });
    }

    internal static string? Prenoms(XElement? descriptionPersonne)
        => Sous(descriptionPersonne, "prenoms") is { } p ? string.Join(" ", p.Elements().Select(e => e.Value)) : null;

    private static string Serialiser<T>(T objet)
    {
        var ns = new XmlSerializerNamespaces();
        ns.Add("", "");
        using var m = new MemoryStream();
        using (var w = XmlWriter.Create(m, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
            new XmlSerializer(typeof(T)).Serialize(w, objet, ns);
        m.Position = 0;
        using var r = new StreamReader(m);
        return r.ReadToEnd();
    }

    // ------------------------------------------------------------------------------------------------ LECTURES

    internal static XElement? Sous(XElement? e, string nom) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == nom);

    /// <summary>La valeur d'un fils feuille ; null s'il manque ou s'il est xsi:nil.</summary>
    internal static string? Fils(XElement? e, string nom)
        => Sous(e, nom) is { } f && !f.HasElements && f.Attributes().All(a => a.Name.LocalName != "nil" || a.Value != "true") ? f.Value : null;

    internal static bool? Booleen(string? s) => bool.TryParse(s, out var b) ? b : null;

    private static int Entier(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;

    private static double Reel(string? s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

    private static string Left(string s, int n) => s.Length <= n ? s : s[..n];

    private static object? Vide(string? s) => string.IsNullOrEmpty(s) ? null : s;

    /// <summary>DateTime.TryParse de la V2 : la date seule (dates XSD « date »), ou avec l'heure locale (une date avec decalage passe a l'heure du poste).</summary>
    internal static DateTime? Date(string? s, bool avecHeure = false)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return null;
        return avecHeure ? d : d.Date;
    }

    // ------------------------------------------------------------------------------------------------ LES FORMES XML (EdiClassXSD de la V2)

    // EdiClassXSD\EdiFluxGenerique\dmat_fonctionnel_dpca.cs et dmat_paiement.cs : memes elements, meme ordre, memes types (le rendu en depend).
    [XmlRoot("DMAT_FONCTIONNEL_DPCA", Namespace = "")]
    public sealed class DmatFonctionnelDpca
    {
        [XmlElement(DataType = "token")] public string? version;
        public TypeIdentifiantDepot? identifiantDepot;
        public TypeInfoEntreprise? infoEntreprise;
        public TypeInfoDepot? infoDepot;
    }

    public enum TypeDeCompte { SOLO, CONSO }

    public sealed class TypeIdentifiantDepot
    {
        [XmlElement(DataType = "token")] public string? codeGreffe;
        [XmlElement(DataType = "token")] public string? siren;
        public TypeDeCompte typeDeCompte;
        [XmlElement(DataType = "date")] public DateTime dateDeCloture;
        [XmlElement(DataType = "token")] public string? libelleDAP;
    }

    public sealed class TypeInfoEntreprise
    {
        [XmlElement("personneMorale", typeof(TypePersonneMorale)), XmlElement("personnePhysique", typeof(TypePersonnePhysique))] public object? Item;
        public string? adresseEmail;
        public TypeAdresse? adresseDeCorrespondance;
    }

    public sealed class TypePersonnePhysique
    {
        [XmlElement(DataType = "token")] public string? nom;
        [XmlElement(DataType = "token")] public string? prenom;
    }

    public sealed class TypePersonneMorale
    {
        [XmlElement(DataType = "token")] public string? formeJuridique;
        [XmlElement(DataType = "token")] public string? denomination;
    }

    public enum ChoixConfidentialite { confidentialite, confidentialiteCompteResultat, publicationSimplifiee }

    public sealed class TypePeriode
    {
        [XmlElement(DataType = "date")] public DateTime dateDebut;
        [XmlElement(DataType = "date")] public DateTime dateFin;
    }

    public sealed class TypeInfoDepot
    {
        [XmlElement(DataType = "token")] public string? numeroDeGestion;
        public TypePeriode? periodeDeLExercice;
        [XmlElement(DataType = "date")] public DateTime dateDeRemise;
        [XmlElement("confidentialite", typeof(bool)), XmlElement("confidentialiteCompteResultat", typeof(bool)), XmlElement("publicationSimplifiee", typeof(bool)),
         XmlChoiceIdentifier("ItemElementName")]
        public bool Item;
        [XmlIgnore] public ChoixConfidentialite ItemElementName;
        [System.ComponentModel.DefaultValue(false)] public bool dispenseAnnexe;   // [DefaultValue(false)] de la V2 (:328) : absent du XML s'il est faux
        [XmlElement("donneeDepotIncoherente")] public TypeInfoDepotIncoherente[]? donneeDepotIncoherente;
        public bool redepose;
    }

    public sealed class TypeInfoDepotIncoherente
    {
        [XmlElement(DataType = "token")] public string? typeDonneeIncoherente;
        [XmlElement(DataType = "token")] public string? commentaireDonneeIncoherente;
    }

    [XmlRoot("DMAT_PAIEMENT", Namespace = "")]
    public sealed class DmatPaiement
    {
        [XmlElement(DataType = "token")] public string? version;
        [XmlElement("paiementCarteBleue", typeof(TypePaiementCarteBleue))] public object? Item;
    }

    public sealed class TypePaiementCarteBleue
    {
        public TypeIdentitePayeur? identitePayeur;
        public TypeAdresse? adressePayeur;
        [XmlElement(DataType = "token")] public string? montantPaiement;
        [XmlElement(DataType = "token")] public string? referencePaiement;
        public DateTime dateHeurePaiement;
    }

    public sealed class TypeIdentitePayeur
    {
        [XmlElement(DataType = "token")] public string? nomPayeur;
        [XmlElement(DataType = "token")] public string? prenomPayeur;
    }

    public sealed class TypeAdresse
    {
        [XmlElement(DataType = "token")] public string? numeroDeVoie;
        [XmlElement(DataType = "token")] public string? typeDeVoie;
        [XmlElement(DataType = "token")] public string? libelleDeVoie;
        [XmlElement(DataType = "token")] public string? localite;
        [XmlElement(DataType = "token")] public string? complementDeLocalisation;
        [XmlElement(DataType = "token")] public string? codePostal;
        [XmlElement(DataType = "token")] public string? bureauDistributeur;
        [XmlElement(DataType = "token")] public string? codePays;
        [XmlElement(DataType = "token")] public string? adresseEmail;
    }
}

/// <summary>Le DCA recu de l'INPI : dca_inpi.xml (InpiDca.DcaInpi de la V2, serialise par XmlSerializer), lu element par element.</summary>
public sealed class DcaInpiRecu
{
    private DcaInpiRecu(XElement racine, int id) { Racine = racine; Id = id; }

    public XElement Racine { get; }

    /// <summary>L'id request de l'INPI (DcaInpi.id).</summary>
    public int Id { get; }

    /// <summary>Lit le XML ; null s'il est illisible ou sans id (InpiDca.GetDca rend alors null).</summary>
    public static DcaInpiRecu? Lire(byte[] xml)
    {
        try
        {
            var doc = XDocument.Load(new MemoryStream(xml));
            if (doc.Root is not { } r || !int.TryParse(DematComptesAnnuels.Fils(r, "id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) return null;
            return new DcaInpiRecu(r, id);
        }
        catch (XmlException) { return null; }
    }

    /// <summary>L'element au chemin « a/b/c » sous la racine, null s'il manque.</summary>
    public XElement? E(string chemin)
    {
        XElement? e = Racine;
        foreach (var nom in chemin.Split('/')) e = DematComptesAnnuels.Sous(e, nom);
        return e;
    }

    /// <summary>La valeur d'une feuille au chemin « a/b/c », null si elle manque ou est xsi:nil.</summary>
    public string? T(string chemin)
    {
        var i = chemin.LastIndexOf('/');
        return i < 0 ? DematComptesAnnuels.Fils(Racine, chemin) : DematComptesAnnuels.Fils(E(chemin[..i]), chemin[(i + 1)..]);
    }

    public bool? B(string chemin) => DematComptesAnnuels.Booleen(T(chemin));
}

/// <summary>Une piece du catalogue pieces_jointes.xml (InpiForma.Attachment de la V2 : id, nomDocument, typeDocument, documentExtension, compliance).</summary>
public sealed record PieceInpi(int Id, string NomDocument, string TypeDocument, string? Extension, string? Conformite)
{
    /// <summary>Lit ArrayOfAttachment/Attachment ; leve sur un XML illisible (la V2 : XmlSerializer.Deserialize).</summary>
    public static IReadOnlyList<PieceInpi> Lire(byte[] xml)
    {
        var doc = XDocument.Load(new MemoryStream(xml));
        return [.. (doc.Root?.Elements() ?? []).Where(e => e.Name.LocalName == "Attachment").Select(a => new PieceInpi(
            int.TryParse(DematComptesAnnuels.Fils(a, "id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0,
            DematComptesAnnuels.Fils(a, "nomDocument") ?? "", DematComptesAnnuels.Fils(a, "typeDocument") ?? "",
            DematComptesAnnuels.Fils(a, "documentExtension"), DematComptesAnnuels.Fils(a, "compliance")))];
    }
}

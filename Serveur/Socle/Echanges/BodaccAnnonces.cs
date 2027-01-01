using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using System.Xml.Serialization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES ANNONCES BODACC VERS LA DILA (EDI « BODACC_A », « BODACC_B », « BODACC_PCL », « BODACC_C ») refaites par la V3 (lot 6 du
// plan-e9308773, 19/12/2026).
//
// La V2 : Edi\DLL\EdiMetier\EdiBodacc\Bodacc{A,B,Pcl,C}EdiSortant.cs et leurs enveloppes Xsd\Bodacc{A,B,Pcl,C}.cs (« Lot 3, fiche
// #1167 », juillet 2026 : elles remplacent l'ancien pipeline Source\EdiOld\ExtracteurEDI_BODACC_XML). RIG v2 ecrit l'annonce XML de
// chaque avis dans BODACC.BDCCR_FLUX_XML (le VB6 modFctBodaccXML, a la creation du bordereau) -- ou, pour les procedures collectives,
// toutes les annonces du bordereau dans BORDEREAU.BRDRC_DONNEES_XML (PROC_ENV_BOD). L'automate EDI, pour chaque famille :
//   1. EXTRAIT chaque annonce « a envoyer » (BDCCR_ETAT_XML = 1) d'un bordereau valide ou envoye (BRDRC_ETAT_XML 2 ou 3) de ses types --
//      PCL : chaque bordereau valide (« 2 ») pas encore transmis -- en un flux : un document XML du schema DILA (numero de
//      transmission « 0 »), relu par le XmlSerializer des classes generees du schema (BodaccXsd*.cs), valide par le schema ; l'annonce
//      passe « envoyee » (BDCCR_ETAT_XML = 2), son bordereau « envoye » (BRDRC_ETAT_XML = 3, date et flux de transmission) ;
//   2. CONSTRUIT un fichier par famille avec les flux de TOUS les greffes actifs : le meme document, numero de transmission = numero du
//      fichier, toutes les annonces, puis « xsi:noNamespaceSchemaLocation », valide, zippe : IT{RCI,RCM,PCL,DPC}<aaaammjj><4 chiffres>.XML.zip ;
//   3. ENVOIE le fichier (CFT). La V3 ne fait aucun envoi. Contrairement a la V2, les etats du greffe
//      ne changent qu'apres un retour positif du transport pour le ZIP exact. Sans lecteur, attente durable.
// La V3 lit et ecrit la base V3 du greffe (v2.BODACC, v2.BORDEREAU, v2.TYPE_BODACC, rcs.InscriptionRegistre, rcs.Action,
// rcs.Dossier) et la base commune (edi.*). Banc de preuve, qui compare au code V2 joue sur les memes annonces de la copie de dev :
// tests\EchangesCheck\Bodacc.cs. Planification : EnvoiAnnoncesBodacc (fin de ce fichier).
//
// BodaccBordereau prépare les nouvelles annonces avant l'extraction. Les retours de la DILA et de la Polynésie :
// BodaccRetours.cs ; l'envoi à Infogreffe des annonces publiées : sans objet (arrêté dans RIG v2 le 08/03/2022) ; le dépôt chez le partenaire et
// son accusé : TransportFichiers.cs (lot 14 du plan-9ec7f16d).
// ============================================================

/// <summary>
/// Une famille d'annonces : son EDI, ses types de bordereau, le prefixe de son fichier, son schema DILA et la classe racine generee
/// de ce schema. <paramref name="Nom"/> est le nom que la V2 cite dans ses messages (« du BODACC_A ») ; <paramref name="ParBordereau"/> :
/// l'unite extraite est le bordereau (PCL), pas l'annonce.
/// </summary>
public sealed record FamilleBodacc(string Nom, string CodeEdi, string Libelle, IReadOnlyList<string> TypesBordereau, string PrefixeFichier,
                                   string Schema, Type Document, bool ParBordereau)
{
    /// <summary>L'element qui porte les avis : « listeAvis » (DILA), « AnnoncesBOPF » (journal officiel de Polynesie).</summary>
    public string Liste { get; init; } = "listeAvis";

    /// <summary>La Polynesie (lot 14 du plan-9ec7f16d) : un fichier XML par greffe, sans zip, nomme par le numero entier du fichier (BodaccPFImmatEdiSortant.cs, ConstruireFichier).</summary>
    public bool EstPolynesie => Liste != "listeAvis";

    internal string NomFichier(DateTime le, int id) => PrefixeFichier + le.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
        + (EstPolynesie ? id.ToString(CultureInfo.InvariantCulture) : id.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0')[^4..]);

    internal FieldInfo ChampListe => Document.GetField(Liste)!;
    internal FieldInfo Champ(string nom) => ChampListe.FieldType.GetField(nom)!;
    internal Type Avis(string nom) => Champ(nom).FieldType.GetElementType()!;
}

/// <summary>Un schema de validation absent ou illisible (partage coupe) : ni l'annonce ni le fichier recu n'y sont pour rien, rien n'est refuse.</summary>
public sealed class SchemaIllisibleException(string chemin, Exception? cause)
    : InvalidOperationException($"Le schéma {chemin} ne se lit pas ({(cause is null ? "fichier absent ou partage inaccessible" : cause.Message)}). Rien n'est refusé : nouvel essai au passage suivant.", cause);

/// <summary>Les parametres EDI d'une famille (EDI_SORTANT_PARAMETRE de la V2 : SchemaValidateur, SchemaLocation, VersionSchema).</summary>
public sealed record SchemaBodacc(string Validateur, string Localisation, string Version);

public static class AnnoncesBodacc
{
    public static readonly FamilleBodacc A = new("BODACC_A", "BODACC_A", "immatriculations", ["A", "AU", "AP", "AUI", "ANU", "AUIP"], "ITRCI",
        "Bodacc_RCI_ent_v180.xsd", typeof(BodaccXsd.Rci.SchemaRCS_Immat_Type), false);
    public static readonly FamilleBodacc B = new("BODACC_B", "BODACC_B", "modifications et radiations", ["B", "BR", "B_R"], "ITRCM",
        "Bodacc_RCM_ent_v180.xsd", typeof(BodaccXsd.Rcm.SchemaRCS_Modif_Radia_Type), false);
    public static readonly FamilleBodacc Pcl = new("BODACC_PCL", "BODACC_PCL", "procédures collectives", ["A_PCL"], "ITPCL",
        "Bodacc_PCL_ent_v230.xsd", typeof(BodaccXsd.Pcl.SchemaPCL_Type), true);
    public static readonly FamilleBodacc C = new("BODACC_C", "BODACC_C", "dépôts des comptes", ["C"], "ITDPC",
        "Bodacc_DPC_ent_v150.xsd", typeof(BodaccXsd.Dpc.DPC_Bilan), false);

    /// <summary>
    /// Le rapport relatif a l'impot sur les benefices (WI 1156 ; BodaccCbcEdiSortant.cs, ajoute a RIG v2 le 13/11/2026) : redige comme un depot de comptes, mais seul dans son bordereau « CBC »,
    /// avec son schema et son fichier. Son type d'annonce (<see cref="TypeCbc"/>) est un « C » dans TYPE_BODACC : c'est lui qui le separe (SelectionBodaccRcs.cs:44-54).
    /// </summary>
    public static readonly FamilleBodacc Cbc = new("BODACC_CBC", "BODACC_CBC", "rapports sur l'impôt sur les bénéfices", ["CBC"], "ITCBC",
        "Bodacc_CBC_ent_v020.xsd", typeof(BodaccXsd.Cbc.CBC_Rapport), false);
    public const string TypeCbc = "C0399";

    /// <summary>Les quatre familles d'origine, dans l'ordre ou la V3 construit leurs fichiers.</summary>
    public static IReadOnlyList<FamilleBodacc> Familles { get; } = [A, B, Pcl, C];

    /// <summary>
    /// Les trois familles de Polynesie (BodaccPF{Immat,ModifRad,Procedure}EdiSortant.cs) : le journal officiel de Polynesie, pas la DILA. Memes types de bordereau,
    /// memes etats ; un document de meme forme. La V2 n'a jamais extrait une procedure collective de Polynesie : sa requete colle « is null » a « AND »
    /// (BodaccPFProcedureEdiSortant.cs, _BodaccAExtraire), SQL Server la refuse, et EDI_GREFFE_2025 n'a aucun flux BOPF_PROCEDURE. La V3 les extrait.
    /// </summary>
    public static IReadOnlyList<FamilleBodacc> FamillesPolynesie { get; } =
    [
        new("BOPF_Immat", "BOPF_IMMAT", "immatriculations de Polynésie", A.TypesBordereau, "ITImmat", "BOPF_Immat_v01.xsd", typeof(BopfXsd.Immat.SchemaImmat_RCS_Type), false) { Liste = "AnnoncesBOPF" },
        new("BOPF_ModifRad", "BOPF_MODIF_RAD", "modifications et radiations de Polynésie", B.TypesBordereau, "ITModifRad", "BOPF_ModifRad_v01.xsd", typeof(BopfXsd.ModifRad.SchemaModifRad_RCS_Type), false) { Liste = "AnnoncesBOPF" },
        new("BOPF_Procedure", "BOPF_PROCEDURE", "procédures collectives de Polynésie", Pcl.TypesBordereau, "ITProcedure", "BOPF_Procedure_v01.xsd", typeof(BopfXsd.Procedure.SchemaProcedure_Type), true) { Liste = "AnnoncesBOPF" },
    ];

    /// <summary>Tout ce qu'un greffe envoie a la DILA : les quatre familles, puis les rapports sur l'impot.</summary>
    public static IReadOnlyList<FamilleBodacc> FamillesDila { get; } = [.. Familles, Cbc];

    /// <summary>Un greffe de Polynesie (9871 Papeete, 9879).</summary>
    public static bool EstPolynesie(string greffe) => greffe.StartsWith("987", StringComparison.Ordinal);

    /// <summary>Les familles des annonces d'un greffe : celles de la DILA, ou celles de la Polynesie.</summary>
    public static IReadOnlyList<FamilleBodacc> FamillesDe(string greffe) => EstPolynesie(greffe) ? FamillesPolynesie : FamillesDila;

    /// <summary>Cet EDI est-il un envoi d'annonces, DILA ou Polynesie ?</summary>
    public static bool EstUnEnvoi(string codeEdi) => FamillesDila.Concat(FamillesPolynesie).Any(f => f.CodeEdi == codeEdi);

    /// <summary>Les schemas du journal officiel de Polynesie, a cote de ceux de la DILA (EDI_SORTANT_PARAMETRE, « SchemaValidateur »).</summary>
    public const string DossierSchemasPolynesieParDefaut = @"\\ged2\Schema_RIG_XSD$\BOPF";

    /// <summary>Les schemas de production de la V2 (EdiClassXSD\EdiBodacc\Metropole\_readme.txt) : le dossier par defaut.</summary>
    public const string DossierSchemasParDefaut = @"\\ged2\Schema_RIG_XSD$\BODACC";

    private static string Types(FamilleBodacc f) => "(" + string.Join(", ", f.TypesBordereau.Select(t => "'" + t + "'")) + ")";

    /// <summary>
    /// La V2 sélectionne aussi l'état 3. Des milliers de bordereaux déjà envoyés ont encore des avis à 1.
    /// Exclure les transmissions dès la sélection, sans réécrire les lignes historiques.
    /// </summary>
    private static string SqlAExtraire(FamilleBodacc f) => f.ParBordereau
        ? $"SELECT BRDRC_ID_BRDRC, BRDRC_ID_BRDRC FROM v2.BORDEREAU WHERE BRDRC_ETAT_XML = '2' AND BRDRC_ID_TRANSMISSION_XML IS NULL AND BRDRC_TYPE_BODACC IN {Types(f)}"
        : $"SELECT BDCCR_ID_BDCRC, BRDRC_ID_BRDRC FROM v2.BODACC INNER JOIN v2.BORDEREAU ON BDCCR_ID_BRDRC = BRDRC_ID_BRDRC WHERE BRDRC_ETAT_XML = '2' AND BRDRC_ID_TRANSMISSION_XML IS NULL AND BDCCR_ETAT_XML = '1' AND BRDRC_TYPE_BODACC IN {Types(f)}"
          // Le depot de comptes sans le rapport sur l'impot, ni une vieille annonce sans type : le « <> » de RIG v2 les ecarte toutes les deux (BodaccCEdiSortant.cs:127).
          + (f == C ? $" AND BDCCR_TYPE_BODACC <> '{TypeCbc}'" : "");

    /// <summary>
    /// Y a-t-il, pour cette famille dans ce greffe, une annonce a extraire qui n'a pas eu de flux depuis <paramref name="debutSoiree"/> ?
    /// La V2 extrait une fois par soiree ; une annonce en erreur reste « a envoyer » et revient le soir suivant. Le planificateur de la V3
    /// redepose une charge toutes les 30 minutes : sans cette date, il reprendrait toute la nuit les memes annonces en erreur.
    /// </summary>
    public static async Task<bool> AExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, FamilleBodacc f, string greffe, DateTime debutSoiree,
                                                  CancellationToken ct)
        => (await IdentifiantsAExtraireAsync(baseGreffe, commune, f, greffe, debutSoiree, ct)).Count != 0;

    /// <summary>
    /// Une annonce que le partenaire a rejetee et que l'agent renvoie repart dans un AUTRE bordereau : son envoi precedent, confirme et applique, ne la retient plus (lot 28 du
    /// plan-9ec7f16d). Dans le meme bordereau, ou tant que l'ancien fichier attend sa confirmation, elle ne part jamais deux fois. @b ou b.Bordereau : le bordereau d'aujourd'hui.
    /// </summary>
    private static string RenvoyeeAilleurs(string flux, string bordereau) => $"""
        EXISTS (SELECT 1 FROM edi.BodaccSource s JOIN edi.BodaccTransmission t ON t.IdFichier = s.IdFichier AND t.Applique = 1 WHERE s.IdFlux = {flux} AND s.IdBordereau <> {bordereau})
        """;

    // Une ligne en attente de confirmation est encore « a envoyer » dans le greffe.
    // L'ecarter avant de charger le schema et de serialiser de nouveau son XML.
    private static async Task<List<int>> IdentifiantsAExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, FamilleBodacc f, string greffe,
                                                        DateTime? debutSoiree, CancellationToken ct)
    {
        var ids = new List<int>();
        var bordereaux = new List<string>();
        await using (var cmd = new SqlCommand(SqlAExtraire(f) + " ORDER BY 1;", baseGreffe))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                ids.Add(r.GetInt32(0));
                bordereaux.Add($"{r.GetInt32(0)}:{r.GetInt32(1)}");
            }
        if (ids.Count == 0) return ids;
        await using var deja = new SqlCommand($"""
            SELECT f.RigId FROM edi.FluxSortant f
            JOIN (SELECT CONVERT(int, LEFT(value, CHARINDEX(':', value) - 1)) AS RigId, CONVERT(int, STUFF(value, 1, CHARINDEX(':', value), '')) AS Bordereau FROM STRING_SPLIT(@ids, ',')) b ON b.RigId = f.RigId
            WHERE f.CodeEdi = @edi AND f.CodeGreffe = @g AND (f.CreeLe >= @debut OR f.Etat IN (1, 2) OR f.IdFichier IS NOT NULL)
              AND NOT {RenvoyeeAilleurs("f.Id", "b.Bordereau")}
              AND NOT EXISTS (SELECT 1 FROM edi.BodaccEnAttenteDeReprise h
                              WHERE h.IdFlux = f.Id AND h.JustificatifNonEnvoi IS NOT NULL);
            """, commune);
        deja.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = f.CodeEdi });
        deja.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        deja.Parameters.Add(new SqlParameter("@debut", SqlDbType.DateTime2) { Value = (object?)debutSoiree ?? DBNull.Value });
        deja.Parameters.Add(new SqlParameter("@ids", SqlDbType.NVarChar, -1) { Value = string.Join(',', bordereaux) });
        var traites = new HashSet<int>();
        await using (var r = await deja.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) traites.Add(r.GetInt32(0));
        ids.RemoveAll(traites.Contains);
        return ids;
    }

    /// <summary>
    /// ExtraireRig(greffe) de la V2 (BodaccAEdiSortant.cs:26-38) : un flux par annonce (PCL : par bordereau) a extraire, ecrit dans la base
    /// commune. Une annonce en echec n'arrete pas les autres : elle reste « a envoyer », son flux porte l'erreur, l'erreur est rendue.
    /// </summary>
    public static async Task<BilanExtraction> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, FamilleBodacc f,
                                                            SchemaBodacc schema, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        var ids = await IdentifiantsAExtraireAsync(baseGreffe, commune, f, greffe, null, ct);
        XmlSchemaSet? schemas = null;
        try { if (ids.Count > 0 && !string.IsNullOrEmpty(schema.Validateur)) schemas = ChargerSchema(schema.Validateur); }
        // Un partage coupe n'est pas un refus : rien n'est ecrit sur les annonces, elles repartent au passage suivant.
        catch (SchemaIllisibleException e) { return new BilanExtraction(greffe, ids.Count, 0, [$"{Classe(f)}.ExtraireRig : {e.Message} {ids.Count} {(f.ParBordereau ? "bordereau(x)" : "annonce(s)")} du greffe {greffe} en attente."]); }
        var extraits = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            if (await ExtraireAsync(baseGreffe, commune, greffe, f, schema, schemas, id, maintenant(), erreurs, ct)) extraits++;
        }
        if (extraits != ids.Count)
            erreurs.Add($"{Classe(f)}.ExtraireRig : Le nombre de demandes traitées {extraits} est différent du nombre à traiter {ids.Count} pour le greffe {greffe}");
        return new BilanExtraction(greffe, ids.Count, extraits, erreurs);
    }

    private static string Classe(FamilleBodacc f) => f == A ? "BodaccAEdiSortant" : f == B ? "BodaccBEdiSortant" : f == C ? "BodaccCEdiSortant" : f == Cbc ? "BodaccCbcEdiSortant"
        : f == Pcl ? "BodaccPclEdiSortant" : f.CodeEdi == "BOPF_IMMAT" ? "BodaccPFImmatEdiSortant" : f.CodeEdi == "BOPF_MODIF_RAD" ? "BodaccPFModifRadEdiSortant" : "BodaccPFProcedureEdiSortant";

    // Meme verrou pour l'extraction, l'affectation a un fichier et la reprise, y compris entre serveurs.
    private static Task VerrouillerAsync(SqlConnection cn, SqlTransaction tx, FamilleBodacc f, CancellationToken ct) =>
        EcrireAsync(cn, tx, ct, """
            DECLARE @r int;
            EXEC @r = sp_getapplock @Resource = @cle, @LockMode = 'Exclusive', @LockOwner = 'Transaction';
            IF @r < 0 THROW 51000, 'Verrou de la famille BODACC indisponible', 1;
            """, ("@cle", $"edi-construire-{f.CodeEdi}"));

    private static string EmpreinteSource(FamilleBodacc f) => f.ParBordereau
        ? "HASHBYTES('SHA2_256', CONVERT(nvarchar(max), BRDRC_DONNEES_XML))"
        : "HASHBYTES('SHA2_256', CONCAT(BDCCR_TYPE_ANNONCE, N':', CONVERT(nvarchar(max), BDCCR_FLUX_XML)))";

    /// <summary>
    /// ExtraireRig(greffe, id) de la V2 (BodaccAEdiSortant.cs:39-116 ; PCL : BodaccPclEdiSortant.cs:39-108). Vrai si l'annonce est traitee
    /// (meme en erreur : son flux la porte), faux si elle n'a pas pu l'etre (introuvable, base injoignable).
    /// </summary>
    private static async Task<bool> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, FamilleBodacc f, SchemaBodacc schema,
                                                  XmlSchemaSet? schemas, int id, DateTime dateTraitement, List<string> erreurs, CancellationToken ct)
    {
        try
        {
            // L'annonce (PCL : le bordereau), ou rien : « Impossible de charger le bodacc d'id {0} sur le greffe {1} » (:43-46).
            var ligne = await LireAsync(baseGreffe, f.ParBordereau
                ? $"SELECT {EmpreinteSource(f)} AS Empreinte, BRDRC_DONNEES_XML AS Xml, BRDRC_NUMERO_BORDEREAU AS Numero, BRDRC_NOMBRE AS Nombre FROM v2.BORDEREAU WHERE BRDRC_ID_BRDRC = @id;"
                : $"SELECT {EmpreinteSource(f)} AS Empreinte, BDCCR_TYPE_ANNONCE AS TypeAnnonce, BDCCR_FLUX_XML AS Xml, BDCCR_ID_BRDRC AS Bordereau, BDCCR_IDENTIFIANT_CLIENT AS Identifiant, BDCCR_TYPE_BODACC AS TypeBodacc FROM v2.BODACC WHERE BDCCR_ID_BDCRC = @id;",
                ct, ("@id", id));
            if (ligne is null)
            {
                erreurs.Add($"{Classe(f)}.ExtraireRig : Impossible de charger le {(f.ParBordereau ? "bordereau" : "bodacc")} d'id {id} sur le greffe {greffe}");
                return false;
            }

            // Le document a un avis (numero de transmission « 0 », :64-65), relu par le XmlSerializer, puis valide (:66-69).
            // L'erreur de la V2 est un format et ses arguments, formates par SetErreurExtraction quand le flux a son identifiant
            // (FluxSortant.cs:145-151) : « {0} » est l'identifiant du flux, le message d'origine n'est qu'un argument.
            var etat = EtatsFluxSortant.Extrait;
            Func<int, string>? erreur = null;
            byte[]? flux = null;
            const string Absent = "Le schéma validateur (SchemaValidateur) ou la localisation du schéma (SchemaLocation) du {0} est absent(e).";
            if (string.IsNullOrEmpty(schema.Validateur) || string.IsNullOrEmpty(schema.Localisation))
                erreur = idFlux => Formater("Erreur durant la création du document XML correspondant au flux sortant d'id. {0} : {1}", idFlux, string.Format(CultureInfo.InvariantCulture, Absent, f.Nom));
            else
            {
                var document = Nouveau(f, schema.Version, "0", dateTraitement);
                var ajout = f.ParBordereau ? AjouterBordereau(f, document, Texte(ligne["Xml"])) : AjouterAnnonce(f, document, Texte(ligne["TypeAnnonce"]), Texte(ligne["Xml"]));
                if (ajout is not null)
                    erreur = idFlux => Formater(f.EstPolynesie ? "Erreur lors de l'ajout du noeud 'demandeArchivageCentralisation' correspondant au flux sortant d'id. {0} dans le doc technique XML : {1}"
                                                               : f.ParBordereau ? "Erreur lors de l'ajout des annonces du bordereau du flux sortant d'id. {0} : {1}"
                                                               : "Erreur lors de l'ajout de l'annonce du flux sortant d'id. {0} : {1}", idFlux, ajout);
                else
                {
                    flux = Serialiser(document);
                    var validation = Valider(flux, schemas!);
                    if (validation is not null) erreur = _ => Formater(validation);   // SetErreurExtraction(..., messError) sans argument (:79)
                }
            }
            if (erreur is not null) etat = EtatsFluxSortant.ErreurExtraction;

            var reference = f.ParBordereau
                ? new ParametresV2().Fixer("Numero de Bordereau", Texte(ligne["Numero"])).Fixer("Nombre annonces", Texte(ligne["Nombre"])).ToString()
                : await ReferenceAsync(baseGreffe, id, Texte(ligne["TypeBodacc"]), Texte(ligne["Identifiant"]), ct);
            if (reference.Length > FluxEntrants.LongueurReference) reference = reference[..FluxEntrants.LongueurReference];   // VerifieLongueurMax(true), :103

            int idFlux;
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
            {
                await VerrouillerAsync(commune, tx, f, ct);
                // La selection des annonces precede la transaction. Un autre passage a pu terminer entre-temps.
                await using var deja = new SqlCommand($"""
                    SELECT 1 FROM edi.FluxSortant f WHERE CodeEdi = @edi AND CodeGreffe = @g AND RigId = @id
                      AND (Etat IN (1, 2) OR IdFichier IS NOT NULL) AND NOT {RenvoyeeAilleurs("f.Id", "@b")};
                    """, commune, tx);
                deja.Parameters.AddWithValue("@b", f.ParBordereau ? id : ligne["Bordereau"]!);
                deja.Parameters.AddWithValue("@edi", f.CodeEdi);
                deja.Parameters.AddWithValue("@g", greffe);
                deja.Parameters.AddWithValue("@id", id);
                if (await deja.ExecuteScalarAsync(ct) is not null)
                {
                    // Reprise explicite seulement. Jamais de source reconstituee : le greffe
                    // a fourni a nouveau un avis eligible et valide. Garder l'ancien XML dans
                    // le releve, meme apres la reutilisation du numero par FluxSortants.EcrireAsync.
                    await using var reprise = new SqlCommand("""
                        UPDATE h SET ReprisLe = SYSUTCDATETIME() OUTPUT inserted.Flux
                        FROM edi.BodaccAnterieur h JOIN edi.BodaccEnAttenteDeReprise a ON a.IdFlux = h.IdFlux
                        WHERE a.CodeEdi = @edi AND a.CodeGreffe = @g AND a.RigId = @id AND a.JustificatifNonEnvoi IS NOT NULL
                          AND NOT EXISTS (SELECT 1 FROM edi.BodaccSource WHERE IdFlux = h.IdFlux)
                          AND NOT EXISTS (SELECT 1 FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g
                                          AND RigId = @id AND Id <> h.IdFlux);
                        """, commune, tx);
                    reprise.Parameters.AddWithValue("@edi", f.CodeEdi);
                    reprise.Parameters.AddWithValue("@g", greffe);
                    reprise.Parameters.AddWithValue("@id", id);
                    var ancien = await reprise.ExecuteScalarAsync(ct);
                    if (ancien is null) return true;
                    if (erreur is not null || ancien is not byte[] original || !MemesAvis(original, flux!))
                        throw new InvalidDataException("Reprise BODACC refusée : les avis ne correspondent pas au flux antérieur.");
                }
                idFlux = await FluxSortants.EcrireAsync(commune, tx, f.CodeEdi, greffe, id, etat, flux, "XML", reference, null, dateTraitement, ct);
                if (erreur is not null)
                {
                    var message = erreur(idFlux);
                    await using var maj = new SqlCommand("UPDATE edi.FluxSortant SET Erreur = @err WHERE Id = @id;", commune, tx);
                    maj.Parameters.Add(new SqlParameter("@err", SqlDbType.NVarChar, -1) { Value = message.Length == 0 ? DBNull.Value : message });   // DBString : vide = null
                    maj.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFlux });
                    await maj.ExecuteNonQueryAsync(ct);
                    erreurs.Add($"{Classe(f)}.ExtraireRig : {message}");
                }
                else
                    await EcrireAsync(commune, tx, ct, """
                        UPDATE edi.BodaccSource SET IdBordereau = @b, Empreinte = @empreinte, EmpreinteFlux = @xml
                        WHERE IdFlux = @flux AND IdFichier IS NULL;
                        IF @@ROWCOUNT = 0
                            INSERT edi.BodaccSource (IdFlux, CodeEdi, CodeGreffe, RigId, IdBordereau, Empreinte, EmpreinteFlux)
                            VALUES (@flux, @edi, @g, @id, @b, @empreinte, @xml);
                        """, ("@flux", idFlux), ("@edi", f.CodeEdi), ("@g", greffe), ("@id", id),
                             ("@b", f.ParBordereau ? id : ligne["Bordereau"]!), ("@empreinte", ligne["Empreinte"]!),
                             ("@xml", SHA256.HashData(flux!)));
                await tx.CommitAsync(ct);
            }
            return true;
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or IOException or InvalidDataException or XmlException)
        {
            // La V2 annule sa transaction EDI et journalise (:105-113) : l'annonce reste « a envoyer ».
            erreurs.Add($"{Classe(f)}.ExtraireRig : Greffe : {greffe} - Id {(f.ParBordereau ? "Bordereau" : "Bodacc")} : {id} : {e.Message}");
            return false;
        }
    }

    // Seule la date de la nouvelle extraction peut changer. Le numero de transmission
    // des deux documents est encore 0. Aucun des deux XML n'est modifie en base.
    private static bool MemesAvis(byte[] ancien, byte[] nouveau)
    {
        static XElement Lire(byte[] xml)
        {
            using var lecteur = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            return XElement.Load(lecteur);
        }
        var a = Lire(ancien);
        var b = Lire(nouveau);
        if (a.Element("dateHeureEmission") is not { } date || b.Element("dateHeureEmission") is not { } autre) return false;
        date.Value = autre.Value;
        return XNode.DeepEquals(a, b);
    }

    /// <summary>
    /// La reference du flux (:89-101) : « TypeBodacc » (R_TYPEBODACC_ISO du type de l'annonce), puis, si l'action du registre de l'annonce
    /// a un dossier, « NumDossier » et « Processus », puis « NumChrono » de son inscription, enfin « Identifiant » (BDCCR_IDENTIFIANT_CLIENT).
    /// L'action : la premiere ligne d'ACTION_RCS de l'annonce (Bodacc._LoadActionRCS, RigMetier\Bodacc\Bodacc.cs:308-316), ici
    /// rcs.Action par identifiant ; le dossier, rcs.Dossier (DossierRCS.GetDossierRCS) ; l'inscription, rcs.InscriptionRegistre.
    /// </summary>
    private static async Task<string> ReferenceAsync(SqlConnection baseGreffe, int id, string? typeBodacc, string? identifiant, CancellationToken ct)
    {
        var reference = new ParametresV2();
        var iso = typeBodacc is null ? null
            : await LireAsync(baseGreffe, "SELECT R_TYPEBODACC_ISO AS Iso FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = @t;", ct, ("@t", typeBodacc));
        reference.Fixer("TypeBodacc", iso is null ? "" : Texte(iso["Iso"]) ?? "");
        var action = await LireAsync(baseGreffe, """
            SELECT TOP (1) a.CodeProcessus, d.NumeroGestion, i.NumeroChrono AS Chrono, CASE WHEN i.Id IS NULL THEN 0 ELSE 1 END AS AInscription
            FROM rcs.Action AS a
            LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
            LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
            WHERE a.IdAnnonceBodacc = @id ORDER BY a.Id;
            """, ct, ("@id", id));
        if (action is not null && action["NumeroGestion"] is not null)
        {
            reference.Fixer("NumDossier", Texte(action["NumeroGestion"]) ?? "");
            reference.Fixer("Processus", Texte(action["CodeProcessus"]) ?? "");
        }
        if (action is not null && Convert.ToInt32(action["AInscription"], CultureInfo.InvariantCulture) == 1)
            reference.Fixer("NumChrono", Texte(action["Chrono"]) ?? "");
        reference.Fixer("Identifiant", identifiant ?? "");
        return reference.ToString();
    }

    /// <summary>Le document de la famille (constructeur de Xsd\BodaccA.cs:22-41) : version, numero de transmission, emission a la
    /// seconde (« le pattern DateHeure_Type du XSD DILA refuse fractions et fuseau »), emetteur « Intergreffe », liste d'avis vide.</summary>
    private static object Nouveau(FamilleBodacc f, string version, string numero, DateTime maintenant)
    {
        var document = Activator.CreateInstance(f.Document)!;
        f.Document.GetField("versionSchema")!.SetValue(document, version);
        var champNumero = f.Document.GetField("numeroTransmission")!;
        champNumero.SetValue(document, Convert.ChangeType(numero, champNumero.FieldType, CultureInfo.InvariantCulture));
        var emission = f.Document.GetField("dateHeureEmission")!;   // un texte dans le schema de Polynesie, une date dans ceux de la DILA
        emission.SetValue(document, emission.FieldType == typeof(string) ? maintenant.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)
            : new DateTime(maintenant.Year, maintenant.Month, maintenant.Day, maintenant.Hour, maintenant.Minute, maintenant.Second));
        var emetteur = f.Document.GetField("emetteurTransmission")!;
        emetteur.SetValue(document, Enum.Parse(emetteur.FieldType, "Intergreffe"));
        f.ChampListe.SetValue(document, Activator.CreateInstance(f.ChampListe.FieldType));
        return document;
    }

    /// <summary>Ajoute un avis a la liste de son genre (les listes _annonces, _rectificatifs, _annulations de Xsd\BodaccA.cs).</summary>
    private static void Ajouter(FamilleBodacc f, object document, string genre, IEnumerable<object> avis)
    {
        var liste = f.ChampListe.GetValue(document)!;
        var champ = f.Champ(genre);
        var avant = (Array?)champ.GetValue(liste);
        var tous = (avant?.Cast<object>() ?? []).Concat(avis).ToList();
        if (tous.Count == 0) return;   // _FinaliserListeAvis : une liste vide reste absente
        var tableau = Array.CreateInstance(f.Avis(genre), tous.Count);
        for (var i = 0; i < tous.Count; i++) tableau.SetValue(tous[i], i);
        champ.SetValue(liste, tableau);
    }

    private static readonly string[] Genres = ["annonce", "rectificatif", "annulation"];

    /// <summary>AddAnnonce(Bodacc) de Xsd\BodaccA.cs:46-79 : « C » une annonce, « M » un rectificatif, « S » une annulation, relus depuis
    /// BDCCR_FLUX_XML ; un autre type est refuse. Rend le message d'erreur, ou null.</summary>
    private static string? AjouterAnnonce(FamilleBodacc f, object document, string? typeAnnonce, string? xml)
    {
        var genre = typeAnnonce switch { "C" => "annonce", "M" => "rectificatif", "S" => "annulation", _ => null };
        if (genre is null) return $"Le type d'annonce '{typeAnnonce}' du Bodacc n'est pas géré pour le {f.Nom}";
        try
        {
            if (xml is null) throw new ArgumentNullException("s");   // new StringReader(null) de la V2
            using var lecteur = new StringReader(xml);
            Ajouter(f, document, genre, [Serialiseur(f.Avis(genre), genre).Deserialize(lecteur)!]);
            return null;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentNullException)
        {
            return e.Message;
        }
    }

    /// <summary>Accepte les fragments historiques et la liste complète de PROC_ENV_BOD, une seule fois.</summary>
    private static string? AjouterBordereau(FamilleBodacc f, object document, string? xml)
    {
        try
        {
            // PROC_ENV_BOD fournit deja listeAvis. Une double enveloppe serait deserialisee
            // sans erreur en une liste vide, y compris si l'avis interne est invalide.
            var enveloppe = xml?.TrimStart().StartsWith("<" + f.Liste, StringComparison.Ordinal) == true;
            using var lecteur = new StringReader(enveloppe ? xml! : $"<{f.Liste}>{xml}</{f.Liste}>");
            var liste = Serialiseur(f.ChampListe.FieldType, f.Liste).Deserialize(lecteur)!;
            if (!Genres.Any(genre => f.Champ(genre).GetValue(liste) is Array { Length: > 0 }))
                return "Le bordereau ne contient aucun avis.";
            foreach (var genre in Genres)
                if (f.Champ(genre).GetValue(liste) is Array avis) Ajouter(f, document, genre, avis.Cast<object>());
            return null;
        }
        catch (InvalidOperationException e)
        {
            return e.Message;
        }
    }

    /// <summary>AddAnnonce(FluxSortant) de Xsd\BodaccA.cs:83-98 : le flux relu en document ; A, B, C n'en prennent que le premier avis de
    /// chaque genre, PCL tous (Xsd\BodaccPcl.cs:73-90).</summary>
    private static string? AjouterFlux(FamilleBodacc f, object document, byte[] flux)
    {
        try
        {
            using var lecteur = new MemoryStream(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(flux)));   // AmiStream / AmiSerialisation : UTF-8
            var relu = Serialiseur(f.Document, null).Deserialize(lecteur)!;
            var liste = f.ChampListe.GetValue(relu);
            if (liste is null || !Genres.Any(genre => f.Champ(genre).GetValue(liste) is Array { Length: > 0 }))
                return "Le flux ne contient aucun avis.";
            foreach (var genre in Genres)
                if (f.Champ(genre).GetValue(liste) is Array avis)
                    Ajouter(f, document, genre, f.ParBordereau ? avis.Cast<object>() : [avis.GetValue(0)!]);
            return null;
        }
        catch (InvalidOperationException e)
        {
            return e.Message;
        }
    }

    // Les XmlSerializer a racine nommee ne sont pas mis en cache par .NET (la V2 en cree un par annonce) : un par type et racine ici.
    private static readonly ConcurrentDictionary<(Type, string?), XmlSerializer> Serialiseurs = new();

    private static XmlSerializer Serialiseur(Type type, string? racine)
        => Serialiseurs.GetOrAdd((type, racine), c => c.Item2 is null ? new XmlSerializer(c.Item1) : new XmlSerializer(c.Item1, new XmlRootAttribute(c.Item2)));

    /// <summary>AmiSerialisation.SerializeObjetToMemoryStream(document, false, true, true) de la V2 (AmiSystem\AmiSerialisation.cs:11-28) :
    /// sans xmlns:xsi / xmlns:xsd, avec la declaration, indente, UTF-8 sans BOM.</summary>
    private static byte[] Serialiser(object document)
    {
        var parametres = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), OmitXmlDeclaration = false };
        using var ms = new MemoryStream();
        using (var ecrivain = XmlWriter.Create(ms, parametres))
            Serialiseur(document.GetType(), null).Serialize(ecrivain, document, new XmlSerializerNamespaces([XmlQualifiedName.Empty]));
        return ms.ToArray();
    }

    /// <summary>SaveXml(fichier) de Xsd\BodaccA.cs:107-122 : le document serialise, relu en XmlDocument, l'attribut
    /// « xsi:noNamespaceSchemaLocation », reecrit par XmlDocument.Save (UTF-8 avec BOM, indente par le DOM).</summary>
    private static byte[] Fichier(object document, string localisation)
    {
        var dom = new XmlDocument();
        dom.LoadXml(Encoding.UTF8.GetString(Serialiser(document)));
        var attribut = dom.CreateAttribute("xsi", "noNamespaceSchemaLocation", "http://www.w3.org/2001/XMLSchema-instance");
        attribut.Value = localisation;
        dom.DocumentElement!.SetAttributeNode(attribut);
        using var ms = new MemoryStream();
        dom.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Les schemas d'une famille, lus du fichier (le schema et ceux qu'il inclut). ECART VOULU : quand il manque ou ne se lit pas, la V2 rend
    /// chaque document invalide (RigXml.cs:75, ou l'exception de XmlReader.Create attrapee par SaveXml) -- une coupure du partage refusait toutes les
    /// annonces du soir (mesure le 23/12/2026 : 150 sur 150). La V3 leve <see cref="SchemaIllisibleException"/> : une seule erreur, aucune annonce touchee.</summary>
    internal static XmlSchemaSet ChargerSchema(string chemin)
    {
        if (!File.Exists(chemin)) throw new SchemaIllisibleException(chemin, null);
        try { return Compiler(chemin); }
        catch (Exception e) when (e is XmlSchemaException or XmlException or IOException or UnauthorizedAccessException) { throw new SchemaIllisibleException(chemin, e); }
    }

    // Vérifier l'avis brut avant de consommer un numéro. Le sérialiseur ignorerait les balises inconnues.
    internal static Func<XElement, string?> ValidateurAvis(FamilleBodacc f, SchemaBodacc schema, DateTime date)
    {
        var schemas = ChargerSchema(schema.Validateur);
        var enveloppe = XElement.Parse(Encoding.UTF8.GetString(Serialiser(Nouveau(f, schema.Version, "0", date))));
        return avis =>
        {
            enveloppe.Element(f.Liste)!.ReplaceNodes(avis);
            return Valider(Encoding.UTF8.GetBytes(enveloppe.ToString()), schemas);
        };
    }

    private static XmlSchemaSet Compiler(string chemin)
    {
        // Les schemas DILA s'incluent (DilaGestion_v002.xsd, DilaType_v003.xsd...) : .NET 10 ne resout un xs:include qu'avec un resolveur
        // donne (.NET Framework en avait un par defaut, RigXml.cs:77). Celui des fichiers seulement : aucun acces reseau autre que le partage.
        var schemas = new XmlSchemaSet { XmlResolver = XmlResolver.FileSystemResolver };
        // Un schema inclus introuvable n'est qu'un avertissement, que .NET tait : la validation manquerait de ses types.
        schemas.ValidationEventHandler += (_, e) => throw e.Exception;
        schemas.Add(null, chemin);
        schemas.Compile();
        return schemas;
    }

    /// <summary>
    /// RigXml.VerifierSchema de la V2 (RigTools\XML\RigXml.cs:69-96) : les erreurs de validation (pas les avertissements), chacune avec sa
    /// ligne ; null si le document est valide. Le texte de chaque erreur est celui du runtime : .NET Framework en francais dans la
    /// V2, .NET 10 en anglais ici (l'ecart est nomme dans traitements.md).
    /// </summary>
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

    /// <summary>String.Format(message, args) de FluxSortant._SetErreur (FluxSortant.cs:147-151) : un message qui ne se formate pas est
    /// garde tel quel, suivi de l'erreur de format.</summary>
    private static string Formater(string message, params object[] args)
    {
        try { return string.Format(CultureInfo.InvariantCulture, message, args); }
        catch (FormatException e) { return message + " (" + e.Message + ")"; }
    }

    /// <summary>
    /// ConstruireFichier() de la V2 (BodaccAEdiSortant.cs:141-235) : les flux extraits de la famille, de tous les greffes actifs, reunis
    /// dans UN document (numero de transmission = numero du fichier), zippe, inscrit dans la base commune et depose dans
    /// <paramref name="dossierSortie"/> ; rien n'est envoye. Rien a reunir : aucun fichier (null).
    /// </summary>
    public static async Task<FichierConstruit?> ConstruireAsync(SqlConnection commune, FamilleBodacc f, SchemaBodacc schema,
                                                                IReadOnlyCollection<string> greffesActifs, string? dossierSortie,
                                                                Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        if (!string.IsNullOrWhiteSpace(dossierSortie))
            await DeposerAsync(commune, f, greffesActifs, dossierSortie, maintenant, ct);
        // Garder les flux lus stables jusqu'au controle de leur empreinte dans la meme transaction.
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await VerrouillerAsync(commune, tx, f, ct);
        var flux = await FluxSortants.AReunirAsync(commune, tx, f.CodeEdi, greffesActifs, ct);
        if (flux.Count == 0) return null;
        var dateTraitement = maintenant();
        if (string.IsNullOrEmpty(schema.Validateur) || string.IsNullOrEmpty(schema.Localisation))
            throw new InvalidOperationException($"Le schéma validateur (SchemaValidateur) ou la localisation du schéma (SchemaLocation) du {f.Nom} est absent(e).");
        var schemas = ChargerSchema(schema.Validateur);   // avant d'inscrire le fichier : illisible, il ne reste rien a reprendre

        // Le fichier est inscrit d'abord « en erreur de construction », comme FichierSortant.CreateFichierSortant puis Sauve(null) de la V2
        // (FichierSortant.cs:58-64 ; BodaccAEdiSortant.cs:163-165) : son numero fait le numero de transmission et le nom.
        var id = await FluxSortants.InscrireFichierAsync(commune, tx, f.CodeEdi, f.EstPolynesie ? "XML" : "ZIP", null, maintenant(), ct);
        await EcrireAsync(commune, tx, ct, "UPDATE edi.FichierSortant SET Etat = @etat WHERE Id = @id;", ("@etat", EtatsFichierSortant.ErreurConstruction), ("@id", id));
        var document = Nouveau(f, schema.Version, id.ToString(CultureInfo.InvariantCulture), maintenant());
        var integres = new List<int>();
        var enErreur = new List<(int Id, string Erreur)>();
        foreach (var fl in flux)
        {
            var erreur = AjouterFlux(f, document, fl.Flux);
            if (erreur is null) integres.Add(fl.Id);
            else enErreur.Add((fl.Id, Formater("Erreur lors de l'intégration du flux sortant d'id. {0} dans la construction du fichier sortant : {1}", fl.Id, erreur)));
        }

        // Le nom de la V2 (:182-186) : prefixe + aaaammjj + les 4 derniers chiffres du numero ; le XML dans un zip, sous son nom « .xml ».
        var nomBase = f.NomFichier(dateTraitement, id);
        var nom = nomBase + (f.EstPolynesie ? ".xml" : ".XML.zip");
        var xml = Fichier(document, schema.Localisation);
        var validation = Valider(xml, schemas);
        if (validation is not null || integres.Count == 0)
        {
            // Document invalide : la V2 ne fait pas le zip, l'enregistrement du fichier leve et annule SA transaction (:187-234) -- il ne
            // reste que la ligne « en erreur de construction » de Sauve(null), sans nom ni message ; les flux restent a reunir (meme ceux qui
            // n'ont pas pu etre relus : leur erreur n'est ecrite que dans la transaction annulee). La V3 laisse le meme etat ; le message
            // va au journal technique.
            await tx.CommitAsync(ct);
            erreurs.Add($"{Classe(f)}.ConstruireFichier : Erreur d'enregistrement du bodacc xml/zip : {validation ?? "aucun flux intégrable"}");
            erreurs.Add($"{Classe(f)}.ConstruireFichier : La construction du fichier sortant a échoué");
            return new FichierConstruit(id, nom, [], 0, null, erreurs);
        }
        foreach (var (idFlux, erreur) in enErreur)
        {
            erreurs.Add($"{Classe(f)}.ConstruireFichier : {erreur}");
            await EcrireAsync(commune, tx, ct, "UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @err WHERE Id = @id;",
                ("@etat", EtatsFluxSortant.ErreurIntegration), ("@err", erreur), ("@id", idFlux));
        }
        await EcrireAsync(commune, tx, ct, "UPDATE edi.FichierSortant SET Etat = @etat WHERE Id = @id;", ("@etat", EtatsFichierSortant.Construit), ("@id", id));
        var contenu = xml;
        if (!f.EstPolynesie)
        {
            using var zip = new MemoryStream();
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
            {
                var entree = archive.CreateEntry(nomBase + ".xml", CompressionLevel.Optimal);
                entree.LastWriteTime = dateTraitement;
                await using var s = entree.Open();
                await s.WriteAsync(xml, ct);
            }
            contenu = zip.ToArray();
        }

        // Valider les octets et la composition AVANT le premier acces au disque. Chemin reste NULL
        // jusqu'au renommage. Une panne n'oblige ainsi ni a reextraire, ni a renumeroter.
        await FluxSortants.FinirFichierAsync(commune, tx, id, nom, contenu, null, integres, dateTraitement, ct);
        await EcrireAsync(commune, tx, ct, """
            INSERT edi.BodaccTransmission (IdFichier, Empreinte, NombreFlux) VALUES (@id, @empreinte, @nombre);
            UPDATE s SET IdFichier = @id FROM edi.BodaccSource s JOIN edi.FluxSortant f ON f.Id = s.IdFlux
              AND f.CodeGreffe = s.CodeGreffe AND f.CodeEdi = s.CodeEdi AND f.RigId = s.RigId
              AND HASHBYTES('SHA2_256', f.Flux) = s.EmpreinteFlux
            WHERE f.IdFichier = @id AND s.IdFichier IS NULL;
            IF @@ROWCOUNT <> @nombre THROW 51000, 'Flux BODACC manquant ou modifie depuis son extraction', 1;
            """, ("@id", id), ("@empreinte", SHA256.HashData(contenu)), ("@nombre", integres.Count));
        await tx.CommitAsync(ct);
        string? chemin = null;
        if (!string.IsNullOrWhiteSpace(dossierSortie))
        {
            await DeposerAsync(commune, f, greffesActifs, dossierSortie, maintenant, ct);
            chemin = Path.Combine(dossierSortie, nom);
        }
        return new FichierConstruit(id, nom, contenu, integres.Count, chemin, erreurs);
    }

    // Un redemarrage entre le renommage et la seconde transaction retrouve exactement les memes octets.
    // Un ancien nom reutilise pour un autre contenu reste intact, l'erreur est visible et la reprise reste due.
    private static async Task DeposerAsync(SqlConnection cn, FamilleBodacc f, IReadOnlyCollection<string> actifs,
                                           string dossier, Func<DateTime> maintenant, CancellationToken ct)
    {
        while (true)
        {
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
            await VerrouillerAsync(cn, tx, f, ct);
            await using var cmd = new SqlCommand("""
                SELECT TOP (1) a.Id, a.Nom, a.Contenu, t.Empreinte, t.NombreFlux
                FROM edi.FichierSortant a WITH (UPDLOCK) JOIN edi.BodaccTransmission t WITH (UPDLOCK) ON t.IdFichier = a.Id
                WHERE a.CodeEdi = @edi AND a.Etat = @construit AND a.Chemin IS NULL AND t.DeposeLe IS NULL
                ORDER BY a.Id;
                """, cn, tx);
            cmd.Parameters.AddWithValue("@edi", f.CodeEdi);
            cmd.Parameters.AddWithValue("@construit", EtatsFichierSortant.Construit);
            int id, nombre;
            string nom;
            byte[] contenu;
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct)) return;
                id = r.GetInt32(0);
                nombre = r.GetInt32(4);
                if (r.IsDBNull(1) || r.IsDBNull(2)) throw new InvalidDataException($"Archive BODACC {id} absente.");
                nom = r.GetString(1);
                contenu = (byte[])r[2];
                if (Path.GetFileName(nom) != nom || !SHA256.HashData(contenu).SequenceEqual((byte[])r[3]))
                    throw new InvalidDataException($"Archive BODACC {id} alteree.");
            }
            await SourcesVerifieesAsync(cn, tx, f, id, nombre, actifs.Contains, ct);
            Directory.CreateDirectory(dossier);
            var chemin = Path.Combine(dossier, nom);
            if (!File.Exists(chemin))
            {
                var provisoire = chemin + "." + Guid.NewGuid().ToString("N") + ".encours";
                try
                {
                    await File.WriteAllBytesAsync(provisoire, contenu, ct);
                    File.Move(provisoire, chemin, overwrite: false);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new IOException($"Dépôt BODACC {id} ({nom}) impossible. L'archive est conservée pour reprise.", e);
                }
                finally { File.Delete(provisoire); }
            }
            else if (!(await File.ReadAllBytesAsync(chemin, ct)).SequenceEqual(contenu))
                throw new IOException($"Un autre fichier occupe le nom {nom}.");
            await EcrireAsync(cn, tx, ct, """
                UPDATE edi.FichierSortant SET Chemin = @chemin, Etat = @depose WHERE Id = @id;
                UPDATE edi.BodaccTransmission SET DeposeLe = @le WHERE IdFichier = @id;
                """, ("@id", id), ("@depose", EtatsFichierSortant.Depose), ("@chemin", chemin), ("@le", maintenant()));
            await tx.CommitAsync(ct);
        }
    }

    internal static async Task<List<int>> EnAttenteAsync(SqlConnection cn, FamilleBodacc f, string greffe,
                                                       bool depot, bool lecteur, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT a.Id FROM edi.BodaccTransmission t JOIN edi.FichierSortant a ON a.Id = t.IdFichier
            WHERE a.CodeEdi = @edi AND t.Applique = 0
              AND ((@depot = 1 AND t.DeposeLe IS NULL) OR
                   (@depot = 0 AND t.DeposeLe IS NOT NULL AND (@lecteur = 1 OR t.ConfirmeLe IS NOT NULL)))
              AND EXISTS (SELECT 1 FROM edi.BodaccSource s WHERE s.IdFichier = a.Id AND s.CodeGreffe = @g)
            ORDER BY a.Id;
            """, cn);
        cmd.Parameters.AddWithValue("@edi", f.CodeEdi);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@depot", depot);
        cmd.Parameters.AddWithValue("@lecteur", lecteur);
        var ids = new List<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    // Le seul point d'entree de la confirmation est le lecteur du transport configure sur le serveur.
    // Lire le retour hors transaction. Un fichier deja confirme se reprend sans contacter le transport.
    internal static async Task ConfirmerAsync(SqlConnection cn, FamilleBodacc f, int id, CatalogueGreffes catalogue,
                                               Func<string, bool> actif, ILecteurResultatsCft? lecteur, DateTime maintenant, CancellationToken ct)
    {
        var retour = lecteur is not null && await LireAsync(cn,
            "SELECT 1 AS Attente FROM edi.BodaccTransmission WHERE IdFichier = @id AND ConfirmeLe IS NULL;", ct, ("@id", id)) is not null
            ? await lecteur.LireAsync(id, ct) : null;

        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await VerrouillerAsync(cn, tx, f, ct);
        await using var cmd = new SqlCommand("""
            SELECT a.Nom, a.Etat, t.Empreinte, t.DeposeLe, t.ConfirmeLe, t.NombreFlux, a.IdfCft, t.IdtCft,
                   HASHBYTES('SHA2_256', a.Contenu)
            FROM edi.FichierSortant a WITH (UPDLOCK) JOIN edi.BodaccTransmission t WITH (UPDLOCK) ON t.IdFichier = a.Id
            WHERE a.Id = @id AND a.CodeEdi = @edi AND t.Applique = 0 AND t.DeposeLe IS NOT NULL AND a.Chemin IS NOT NULL;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@edi", f.CodeEdi);
        int nombre;
        byte[] empreinte;
        DateTime? confirme;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return;
            var nom = r.GetString(0);
            var etat = r.GetInt32(1);
            empreinte = (byte[])r[2];
            confirme = r.IsDBNull(4) ? null : r.GetDateTime(4);
            nombre = r.GetInt32(5);
            if (r.IsDBNull(8) || !empreinte.SequenceEqual((byte[])r[8]))
                throw new InvalidDataException($"Archive BODACC {id} modifiee apres le depot.");
            if (confirme is null)
            {
                if (retour is null) return;
                if (etat is not (EtatsFichierSortant.Depose or EtatsFichierSortant.EnvoiCftErreur)
                    || retour.IdFichier != id || retour.CodeEdi != f.CodeEdi || retour.Nom != nom
                    || !string.Equals(retour.Sha256, Convert.ToHexString(empreinte), StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(retour.IdEnvoi) || retour.IdEnvoi.Length > 128
                    || string.IsNullOrWhiteSpace(retour.InfosEnvoi) || retour.InfosEnvoi.Length > 128
                    || retour.RecuLe < r.GetDateTime(3) || retour.RecuLe > maintenant)
                    throw new InvalidDataException($"Retour CFT invalide pour le fichier BODACC {id}.");
                if (!retour.Resultat && etat == EtatsFichierSortant.EnvoiCftErreur && r.GetString(7) == retour.IdEnvoi) return;
            }
            else if (etat != EtatsFichierSortant.EnvoiCftSucces || r.IsDBNull(6) || r.IsDBNull(7))
                throw new InvalidDataException($"Confirmation CFT incomplete pour le fichier BODACC {id}.");
        }
        var sources = await SourcesVerifieesAsync(cn, tx, f, id, nombre, actif, ct);
        if (confirme is null)
        {
            // Le retour positif doit survivre a l'indisponibilite d'un greffe, meme si le
            // transport ne le represente jamais. Une relecture concurrente observe le premier succes.
            await EcrireAsync(cn, tx, ct, """
                UPDATE edi.BodaccTransmission SET IdtCft = @idt, ConfirmeLe = CASE WHEN @ok = 1 THEN @le END WHERE IdFichier = @id;
                UPDATE edi.FichierSortant SET Etat = @etat, IdfCft = @idf,
                    Erreur = CASE WHEN @ok = 0 THEN 'L''envoi CFT a échoué.' END WHERE Id = @id;
                """, ("@id", id), ("@ok", retour!.Resultat), ("@idt", retour.IdEnvoi), ("@idf", retour.InfosEnvoi),
                     ("@etat", retour.Resultat ? EtatsFichierSortant.EnvoiCftSucces : EtatsFichierSortant.EnvoiCftErreur), ("@le", retour.RecuLe));
            await tx.CommitAsync(ct);
            if (!retour.Resultat) return;
            confirme = retour.RecuLe;
        }
        else await tx.CommitAsync(ct);

        foreach (var groupe in sources.GroupBy(s => s.Greffe))
        {
            await using var greffe = await catalogue.OuvrirBaseV3Async(groupe.Key, ct);
            await AppliquerAsync(greffe, f, id, empreinte, confirme.Value, groupe, ct);
        }
        await EcrireAsync(cn, ct, "UPDATE edi.BodaccTransmission SET Applique = 1 WHERE IdFichier = @id AND Applique = 0;", ("@id", id));
    }

    private sealed record Source(int IdFlux, string Greffe, int RigId, int Bordereau, byte[] Empreinte);

    // Même composition au dépôt (y compris après renommage) et au retour. La jointure complète
    // révèle aussi un flux ou une source en trop. HOLDLOCK protège les deux ensembles jusqu'au commit.
    private static async Task<List<Source>> SourcesVerifieesAsync(SqlConnection cn, SqlTransaction tx, FamilleBodacc f,
        int id, int nombre, Func<string, bool> actif, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT s.IdFlux, s.CodeGreffe, s.RigId, s.IdBordereau, s.Empreinte, x.Id
            FROM (SELECT * FROM edi.BodaccSource WITH (HOLDLOCK) WHERE IdFichier = @id) s
            FULL JOIN (SELECT * FROM edi.FluxSortant WITH (HOLDLOCK) WHERE IdFichier = @id) x
              ON x.Id = s.IdFlux AND x.CodeEdi = s.CodeEdi AND s.CodeEdi = @edi
             AND x.CodeGreffe = s.CodeGreffe AND x.RigId = s.RigId AND x.Etat = @integre
             AND HASHBYTES('SHA2_256', x.Flux) = s.EmpreinteFlux
            ORDER BY s.CodeGreffe, s.IdFlux;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@edi", f.CodeEdi);
        cmd.Parameters.AddWithValue("@integre", EtatsFluxSortant.DansFichier);
        var sources = new List<Source>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            if (r.IsDBNull(0) || r.IsDBNull(5) || !actif(r.GetString(1))
                || (f.ParBordereau && r.GetInt32(2) != r.GetInt32(3)))
                throw new InvalidDataException($"Flux manquant, modifie ou greffe inactif pour le fichier BODACC {id}.");
            sources.Add(new Source(r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), (byte[])r[4]));
        }
        if (sources.Count != nombre)
            throw new InvalidDataException($"Fichier BODACC {id} : {sources.Count} flux au lieu de {nombre}.");
        return sources;
    }

    // Chaque greffe est autonome, y compris si les deux serveurs SQL sont distincts.
    // Le recu local empêche de rejouer un greffe deja valide si le suivant est indisponible.
    private static async Task AppliquerAsync(SqlConnection cn, FamilleBodacc f, int fichier, byte[] empreinte,
                                             DateTime confirmeLe, IGrouping<string, Source> sources, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using var recu = new SqlCommand("""
            SELECT CodeGreffe, Empreinte FROM edi.BodaccApplication WITH (UPDLOCK, HOLDLOCK) WHERE IdFichier = @id;
            """, cn, tx);
        recu.Parameters.AddWithValue("@id", fichier);
        await using (var r = await recu.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
            {
                if (r.GetString(0) != sources.Key || !empreinte.SequenceEqual((byte[])r[1]))
                    throw new InvalidDataException($"Autre fichier BODACC deja applique sous le numero {fichier}.");
                return;
            }

        await EcrireAsync(cn, tx, ct, "INSERT edi.BodaccApplication (IdFichier, CodeGreffe, Empreinte) VALUES (@id, @g, @empreinte);",
                           ("@id", fichier), ("@g", sources.Key), ("@empreinte", empreinte));
        foreach (var s in sources)
        {
            // PCL : le flux designe directement le bordereau. A/B/C : ne clore que le dernier avis
            // d'un bordereau entierement transmis. Conserver toute transmission historique.
            var sql = f.ParBordereau
                ? $"""
                    UPDATE v2.BORDEREAU SET BRDRC_ETAT_XML = '3', BRDRC_DATE_TRANSMISSION = @le, BRDRC_ID_TRANSMISSION_XML = @flux
                    WHERE BRDRC_ID_BRDRC = @id AND @id = @b AND BRDRC_TYPE_BODACC IN {Types(f)}
                      AND BRDRC_ETAT_XML = '2' AND BRDRC_ID_TRANSMISSION_XML IS NULL AND {EmpreinteSource(f)} = @source;
                    IF @@ROWCOUNT <> 1 THROW 51000, 'Bordereau PCL absent, modifie ou deja transmis', 1;
                    """
                : $"""
                    UPDATE a SET BDCCR_ETAT_XML = '2'
                    FROM v2.BODACC a JOIN v2.BORDEREAU b WITH (UPDLOCK, HOLDLOCK) ON b.BRDRC_ID_BRDRC = a.BDCCR_ID_BRDRC
                    WHERE a.BDCCR_ID_BDCRC = @id AND a.BDCCR_ID_BRDRC = @b AND a.BDCCR_ETAT_XML = '1'
                      AND b.BRDRC_TYPE_BODACC IN {Types(f)} AND b.BRDRC_ETAT_XML IN ('2','3') AND {EmpreinteSource(f)} = @source;
                    IF @@ROWCOUNT <> 1 THROW 51000, 'Annonce BODACC absente, modifiee ou deja transmise', 1;
                    UPDATE v2.BORDEREAU SET BRDRC_ETAT_XML = '3', BRDRC_DATE_TRANSMISSION = @le, BRDRC_ID_TRANSMISSION_XML = @flux
                    WHERE BRDRC_ID_BRDRC = @b AND BRDRC_ETAT_XML = '2' AND BRDRC_ID_TRANSMISSION_XML IS NULL
                      AND NOT EXISTS (SELECT 1 FROM v2.BODACC WITH (UPDLOCK, HOLDLOCK) WHERE BDCCR_ID_BRDRC = @b
                                      AND (BDCCR_ETAT_XML IS NULL OR BDCCR_ETAT_XML <> '2'));
                    """;
            await EcrireAsync(cn, tx, ct, sql, ("@id", s.RigId), ("@b", s.Bordereau), ("@source", s.Empreinte),
                ("@flux", s.IdFlux), ("@le", confirmeLe.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)));
            // Un bordereau A/B/C peut être transmis en plusieurs fois. Sa date de clôture
            // ne date pas chaque avis. Conserver le retour sans toucher à la date prévue.
            await EcrireAsync(cn, tx, ct, """
                INSERT edi.BodaccEnvoi (IdFichier, IdBordereau, IdAnnonce, ConfirmeLe) VALUES (@fichier, @b, @annonce, @date);
                """, ("@fichier", fichier), ("@b", s.Bordereau), ("@annonce", f.ParBordereau ? DBNull.Value : s.RigId), ("@date", confirmeLe));
        }
        await tx.CommitAsync(ct);
    }

    private static string? Texte(object? v) => v switch { null => null, string s => s, _ => Convert.ToString(v, CultureInfo.InvariantCulture) };

    private static async Task<Dictionary<string, object?>?> LireAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return ligne;
    }

    private static Task EcrireAsync(SqlConnection cn, CancellationToken ct, string sql, params (string Nom, object Valeur)[] p) => EcrireAsync(cn, null, ct, sql, p);

    private static async Task EcrireAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (n, v) in p)
            if (v is DateTime date) cmd.Parameters.Add(n, SqlDbType.DateTime2).Value = date;
            else cmd.Parameters.AddWithValue(n, v);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>
/// LES ANNONCES BODACC, LE SOIR (lot 6 du plan-e9308773) : planifiees comme les avis de la Banque de France (EnvoiAvisRcsBanqueDeFrance.cs :
/// une ITachePlanifiee et l'ITraitementDeFond du meme nom). Pour chaque greffe ACTIF : « extraire » (les quatre familles) est du a partir
/// de <see cref="CleHeure"/> (21:00 heure du greffe) s'il y a une annonce a extraire sans flux de la soiree (une fois par soiree, comme la V2) ; « construire » (un fichier par famille, avec les
/// flux de TOUS les greffes actifs) a partir de <see cref="CleHeureFichier"/> (21:05) s'il a des flux extraits ; jusqu'a <see cref="CleFin"/>
/// (06:00). Heures par defaut : celles des transmissions des bordereaux de la copie de dev (BRDRC_DATE_TRANSMISSION, 21:00 a 21:31).
///
/// ACTIF : seulement les greffes de <see cref="CleGreffes"/> (« 3801,6901 » ou « * »). Vide par défaut.
/// Les bordereaux déjà envoyés par EdiOld sont exclus même si leurs annonces sont restées à 1.
/// </summary>
public sealed class EnvoiAnnoncesBodacc(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                        IConfiguration configuration, ILogger<EnvoiAnnoncesBodacc> log, TimeProvider? horloge = null,
                                        ILecteurResultatsCft? lecteurCft = null)
    : ITraitementDeFond, ITachePlanifiee
{
    /// <summary>L'heure du serveur (TimeProvider.System ; un banc joue la soiree a l'heure qu'il choisit) : elle date les flux et les fichiers.</summary>
    private readonly TimeProvider temps = horloge ?? TimeProvider.System;

    private DateTime Maintenant() => temps.GetLocalNow().DateTime;

    public const string NomTraitement = "echanges-bodacc";

    public const string ChargeExtraire = "extraire", ChargeConstruire = "construire", ChargeConfirmer = "confirmer";

    /// <summary>Les greffes dont la V3 envoie les annonces : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:Bodacc:Greffes";

    public const string CleHeure = "Echanges:Bodacc:Heure", CleHeureFichier = "Echanges:Bodacc:HeureFichier", CleFin = "Echanges:Bodacc:Fin";

    /// <summary>Le dossier des schemas DILA (\\ged2\Schema_RIG_XSD$\BODACC par defaut, celui de la V2 en production).</summary>
    public const string CleSchemas = "Echanges:Bodacc:Schemas", CleSchemasPolynesie = "Echanges:Bodacc:SchemasPolynesie";

    /// <summary>Les parametres EDI d'une famille, comme EDI_SORTANT_PARAMETRE de la V2 : « Echanges:Bodacc:BODACC_A:SchemaValidateur »
    /// (defaut : le schema de la famille dans <see cref="CleSchemas"/>), « :SchemaLocation » (defaut : son nom de fichier), « :VersionSchema »
    /// (defaut : vide, l'element est « [obsolete] » dans les quatre schemas).</summary>
    public static string Cle(FamilleBodacc f, string parametre) => $"Echanges:Bodacc:{f.Nom}:{parametre}";

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    private readonly TimeSpan heure = Heure(configuration[CleHeure], CleHeure, new TimeSpan(21, 0, 0));
    private readonly TimeSpan heureFichier = Heure(configuration[CleHeureFichier], CleHeureFichier, new TimeSpan(21, 5, 0));
    private readonly TimeSpan fin = Heure(configuration[CleFin], CleFin, new TimeSpan(6, 0, 0));
    private readonly string? dossierSortie = DossierSortie(configuration);

    /// <summary>Les parametres de la famille (configuration, sinon les defauts).</summary>
    public SchemaBodacc Schema(FamilleBodacc f)
    {
        var (cle, defaut) = f.EstPolynesie ? (CleSchemasPolynesie, AnnoncesBodacc.DossierSchemasPolynesieParDefaut) : (CleSchemas, AnnoncesBodacc.DossierSchemasParDefaut);
        var dossier = string.IsNullOrWhiteSpace(configuration[cle]) ? defaut : configuration[cle]!.Trim();
        return new SchemaBodacc(configuration[Cle(f, "SchemaValidateur")] ?? Path.Combine(dossier, f.Schema),
                                configuration[Cle(f, "SchemaLocation")] ?? (f.EstPolynesie ? "https://www.amitel.fr/bopf/schemabook/" : "") + f.Schema,
                                configuration[Cle(f, "VersionSchema")] ?? (f.EstPolynesie ? "V01" : ""));
    }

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
            // Le debut de la soiree du greffe (hier soir apres minuit), dans l'heure du serveur, celle des dates des flux.
            var localComplet = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(maintenantUtc, DateTimeKind.Utc), tz);
            var debutLocal = localComplet.Date.Add(heure).AddDays(local >= heure ? 0 : -1);
            var debutSoiree = TimeZoneInfo.ConvertTimeFromUtc(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(debutLocal, DateTimeKind.Unspecified), tz), temps.LocalTimeZone);
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe.Code, ct);
            await using var cn = await commune.OuvrirAsync(ct);
            if (await BodaccBordereau.APreparerAsync(baseGreffe, greffe.Code, localComplet, ct)) charges.Add(ChargeExtraire);
            else
                foreach (var f in AnnoncesBodacc.FamillesDe(greffe.Code))
                    if (await AnnoncesBodacc.AExtraireAsync(baseGreffe, cn, f, greffe.Code, debutSoiree, ct)) { charges.Add(ChargeExtraire); break; }
        }
        if (Dans(local, heureFichier, fin))
        {
            await using var cn = await commune.OuvrirAsync(ct);
            foreach (var f in AnnoncesBodacc.FamillesDe(greffe.Code))
                if ((await FluxSortants.AReunirAsync(cn, null, f.CodeEdi, [greffe.Code], ct)).Count > 0 ||
                    (await AnnoncesBodacc.EnAttenteAsync(cn, f, greffe.Code, true, false, ct)).Count > 0)
                { charges.Add(ChargeConstruire); break; }
        }
        await using (var cn = await commune.OuvrirAsync(ct))
        {
            foreach (var f in AnnoncesBodacc.FamillesDe(greffe.Code))
                if ((await AnnoncesBodacc.EnAttenteAsync(cn, f, greffe.Code, false, lecteurCft is not null, ct)).Count > 0)
                { charges.Add(ChargeConfirmer); break; }
        }
        return charges;
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        if (!EstActif(greffe)) return;
        try
        {
            await using var cn = await commune.OuvrirAsync(ct);
            var erreurs = new List<string>();
            if (element.Charge == ChargeExtraire)
            {
                await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
                await BodaccBordereau.PreparerAsync(baseGreffe, greffe, Maintenant(), Schema, erreurs, ct);
                foreach (var f in AnnoncesBodacc.FamillesDe(greffe))
                {
                    var bilan = await AnnoncesBodacc.ExtraireAsync(baseGreffe, cn, greffe, f, Schema(f), Maintenant, ct);
                    if (bilan.AExtraire > 0) log.LogInformation("BODACC {Famille}, greffe {Greffe} : {Extraits} extraits sur {AExtraire}", f.Nom, greffe, bilan.Extraits, bilan.AExtraire);
                    erreurs.AddRange(bilan.Erreurs);
                }
            }
            else if (element.Charge == ChargeConstruire)
            {
                var actifs = (await catalogue.ListerAsync(ct)).Where(g => g.BaseV3CreeeLe is not null && EstActif(g.Code)).Select(g => g.Code)
                    // La DILA recoit un fichier de tous les greffes ; la Polynesie, un fichier par greffe (IEdiSortantConstructionFichierMonoGreffe).
                    .Where(g => AnnoncesBodacc.EstPolynesie(greffe) ? g == greffe : !AnnoncesBodacc.EstPolynesie(g)).ToList();
                await using (var attente = new SqlCommand("""
                    SELECT CodeEdi, CodeGreffe, COUNT(*), MIN(IdFlux) FROM edi.BodaccEnAttenteDeReprise
                    WHERE CodeGreffe IN (SELECT value FROM STRING_SPLIT(@actifs, ','))
                    GROUP BY CodeEdi, CodeGreffe;
                    """, cn))
                {
                    attente.Parameters.AddWithValue("@actifs", string.Join(',', actifs));
                    await using var r = await attente.ExecuteReaderAsync(ct);
                    while (await r.ReadAsync(ct))
                        erreurs.Add($"{r.GetString(0)}, greffe {r.GetString(1)} : {r.GetInt32(2)} flux antérieur(s) à rapprocher du transport " +
                                    $"dans edi.BodaccEnAttenteDeReprise (premier flux {r.GetInt32(3)}). Aucun renvoi automatique.");
                }
                foreach (var f in AnnoncesBodacc.FamillesDe(greffe))
                {
                    // Chaque famille a sa transaction et sa reprise. Une cible occupee ne
                    // doit ni bloquer les autres archives, ni faire perdre leur diagnostic.
                    try
                    {
                        var fichier = await AnnoncesBodacc.ConstruireAsync(cn, f, Schema(f), actifs, dossierSortie, Maintenant, ct);
                        if (fichier is null) continue;
                        if (fichier.Chemin is not null)
                            log.LogInformation("BODACC {Famille} : fichier {Nom} déposé dans {Chemin}, en attente du retour CFT", f.Nom, fichier.Nom, fichier.Chemin);
                        erreurs.AddRange(fichier.Erreurs);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or SqlException or InvalidOperationException)
                    {
                        erreurs.Add($"BODACC {f.Nom}, construction ou dépôt à reprendre : {e.Message}");
                    }
                }
            }
            else if (element.Charge == ChargeConfirmer)
            {
                foreach (var f in AnnoncesBodacc.FamillesDe(greffe))
                    foreach (var id in await AnnoncesBodacc.EnAttenteAsync(cn, f, greffe, false, lecteurCft is not null, ct))
                    {
                        try { await AnnoncesBodacc.ConfirmerAsync(cn, f, id, catalogue, EstActif, lecteurCft, Maintenant(), ct); }
                        catch (Exception e) when (e is not OperationCanceledException)
                        {
                            erreurs.Add($"BODACC {f.Nom}, fichier {id} en attente de reprise : {e.Message}");
                        }
                    }
            }
            else throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} » (attendu « {ChargeExtraire} », « {ChargeConstruire} » ou « {ChargeConfirmer} »).");

            // Une annonce en echec n'arrete pas les autres : la V2 la journalise et l'envoie par courriel a l'administrateur de l'EDI
            // (FluxSortant._SetErreur) ; la V3 l'ecrit au journal technique, que la supervision alerte.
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

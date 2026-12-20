using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Xml;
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
//   3. ENVOIE le fichier (CFT) : PAS refait ici, la V3 depose le fichier dans le dossier de sortie, rien ne part.
// La V3 lit et ecrit la base V3 du greffe (v2.BODACC, v2.BORDEREAU, v2.TYPE_BODACC, v2.INSCRIPTION_RCS, rec.ActionRegistre,
// rec.DossierRcs) et la base commune (edi.*). Banc de preuve, qui compare au code V2 joue sur les memes annonces de la copie de dev :
// tests\EchangesCheck\Bodacc.cs. Planification : EnvoiAnnoncesBodacc (fin de ce fichier).
//
// PAS ICI (docs\reconstruction\couverture-v2\traitements.md, ligne BODACC) : l'annonce XML elle-meme (BDCCR_FLUX_XML) et le bordereau,
// faits en amont par le VB6 modFctBodaccXML et PROC_ENV_BOD -- la V3 (BodaccV2.cs) pose l'annonce sans son XML ; les retours de la DILA
// (BodaccEdiEntrant) ; l'envoi a Infogreffe des annonces publiees (EdiInfogBodacc).
// ============================================================

/// <summary>
/// Une famille d'annonces : son EDI, ses types de bordereau, le prefixe de son fichier, son schema DILA et la classe racine generee
/// de ce schema. <paramref name="Nom"/> est le nom que la V2 cite dans ses messages (« du BODACC_A ») ; <paramref name="ParBordereau"/> :
/// l'unite extraite est le bordereau (PCL), pas l'annonce.
/// </summary>
public sealed record FamilleBodacc(string Nom, string CodeEdi, string Libelle, IReadOnlyList<string> TypesBordereau, string PrefixeFichier,
                                   string Schema, Type Document, bool ParBordereau)
{
    internal FieldInfo ChampListe => Document.GetField("listeAvis")!;
    internal FieldInfo Champ(string nom) => ChampListe.FieldType.GetField(nom)!;
    internal Type Avis(string nom) => Champ(nom).FieldType.GetElementType()!;
}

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

    /// <summary>Les quatre familles, dans l'ordre ou la V3 construit leurs fichiers.</summary>
    public static IReadOnlyList<FamilleBodacc> Familles { get; } = [A, B, Pcl, C];

    /// <summary>Les schemas de production de la V2 (EdiClassXSD\EdiBodacc\Metropole\_readme.txt) : le dossier par defaut.</summary>
    public const string DossierSchemasParDefaut = @"\\ged2\Schema_RIG_XSD$\BODACC";

    private static string Types(FamilleBodacc f) => "(" + string.Join(", ", f.TypesBordereau.Select(t => "'" + t + "'")) + ")";

    /// <summary>
    /// Les annonces (ou bordereaux PCL) a extraire, la requete de la V2 telle quelle (_BodaccAExtraire, BodaccAEdiSortant.cs:119-139 ;
    /// BodaccPclEdiSortant.cs:111-132) : « BDCCR_ETAT_XML = 1 » compare au NOMBRE 1, comme la V2.
    /// </summary>
    private static string SqlAExtraire(FamilleBodacc f) => f.ParBordereau
        ? $"SELECT BRDRC_ID_BRDRC FROM v2.BORDEREAU WHERE BRDRC_ETAT_XML = '2' AND BRDRC_ID_TRANSMISSION_XML IS NULL AND BRDRC_TYPE_BODACC IN {Types(f)}"
        : $"SELECT BDCCR_ID_BDCRC FROM v2.BODACC INNER JOIN v2.BORDEREAU ON BDCCR_ID_BRDRC = BRDRC_ID_BRDRC WHERE BRDRC_ETAT_XML in ('2','3') and BDCCR_ETAT_XML = 1 AND BRDRC_TYPE_BODACC IN {Types(f)}";

    /// <summary>
    /// Y a-t-il, pour cette famille dans ce greffe, une annonce a extraire qui n'a pas eu de flux depuis <paramref name="debutSoiree"/> ?
    /// La V2 extrait une fois par soiree ; une annonce en erreur reste « a envoyer » et revient le soir suivant. Le planificateur de la V3
    /// redepose une charge toutes les 30 minutes : sans cette date, il reprendrait toute la nuit les memes annonces en erreur.
    /// </summary>
    public static async Task<bool> AExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, FamilleBodacc f, string greffe, DateTime debutSoiree,
                                                  CancellationToken ct)
    {
        var ids = new List<int>();
        await using (var cmd = new SqlCommand(SqlAExtraire(f) + ";", baseGreffe))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        if (ids.Count == 0) return false;
        await using var deja = new SqlCommand("""
            SELECT COUNT(DISTINCT RigId) FROM edi.FluxSortant
            WHERE CodeEdi = @edi AND CodeGreffe = @g AND CreeLe >= @debut AND RigId IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ','));
            """, commune);
        deja.Parameters.Add(new SqlParameter("@edi", SqlDbType.VarChar, 20) { Value = f.CodeEdi });
        deja.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 20) { Value = greffe });
        deja.Parameters.Add(new SqlParameter("@debut", SqlDbType.DateTime) { Value = debutSoiree });
        deja.Parameters.Add(new SqlParameter("@ids", SqlDbType.VarChar, -1) { Value = string.Join(',', ids) });
        return Convert.ToInt32(await deja.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) < ids.Count;
    }

    /// <summary>
    /// ExtraireRig(greffe) de la V2 (BodaccAEdiSortant.cs:26-38) : un flux par annonce (PCL : par bordereau) a extraire, ecrit dans la base
    /// commune. Une annonce en echec n'arrete pas les autres : elle reste « a envoyer », son flux porte l'erreur, l'erreur est rendue.
    /// </summary>
    public static async Task<BilanExtraction> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, FamilleBodacc f,
                                                            SchemaBodacc schema, Func<DateTime> maintenant, CancellationToken ct)
    {
        var ids = new List<int>();
        var erreurs = new List<string>();
        await using (var cmd = new SqlCommand(SqlAExtraire(f) + (f.ParBordereau ? " ORDER BY BRDRC_ID_BRDRC ASC;" : " ORDER BY BDCCR_ID_BDCRC ASC;"), baseGreffe))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        var schemas = ids.Count == 0 ? null : ChargerSchema(schema.Validateur);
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

    private static string Classe(FamilleBodacc f) => f == A ? "BodaccAEdiSortant" : f == B ? "BodaccBEdiSortant" : f == C ? "BodaccCEdiSortant" : "BodaccPclEdiSortant";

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
                ? "SELECT BRDRC_DONNEES_XML AS Xml, BRDRC_NUMERO_BORDEREAU AS Numero, BRDRC_NOMBRE AS Nombre FROM v2.BORDEREAU WHERE BRDRC_ID_BRDRC = @id;"
                : "SELECT BDCCR_TYPE_ANNONCE AS TypeAnnonce, BDCCR_FLUX_XML AS Xml, BDCCR_ID_BRDRC AS Bordereau, BDCCR_IDENTIFIANT_CLIENT AS Identifiant, BDCCR_TYPE_BODACC AS TypeBodacc FROM v2.BODACC WHERE BDCCR_ID_BDCRC = @id;",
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
            var valide = false;
            const string Absent = "Le schéma validateur (SchemaValidateur) ou la localisation du schéma (SchemaLocation) du {0} est absent(e).";
            if (string.IsNullOrEmpty(schema.Validateur) || string.IsNullOrEmpty(schema.Localisation))
                erreur = idFlux => Formater("Erreur durant la création du document XML correspondant au flux sortant d'id. {0} : {1}", idFlux, string.Format(CultureInfo.InvariantCulture, Absent, f.Nom));
            else
            {
                var document = Nouveau(f, schema.Version, "0", dateTraitement);
                var ajout = f.ParBordereau ? AjouterBordereau(f, document, Texte(ligne["Xml"])) : AjouterAnnonce(f, document, Texte(ligne["TypeAnnonce"]), Texte(ligne["Xml"]));
                if (ajout is not null)
                    erreur = idFlux => Formater(f.ParBordereau ? "Erreur lors de l'ajout des annonces du bordereau du flux sortant d'id. {0} : {1}"
                                                               : "Erreur lors de l'ajout de l'annonce du flux sortant d'id. {0} : {1}", idFlux, ajout);
                else
                {
                    flux = Serialiser(document);
                    var validation = Valider(flux, schemas, schema.Validateur);
                    valide = validation is null;
                    if (!valide) erreur = _ => Formater(validation!);   // SetErreurExtraction(..., messError) sans argument (:79)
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
                idFlux = await FluxSortants.EcrireAsync(commune, tx, f.CodeEdi, greffe, id, etat, flux, "XML", reference, null, dateTraitement, ct);
                if (erreur is not null)
                {
                    var message = erreur(idFlux);
                    await using var maj = new SqlCommand("UPDATE edi.FluxSortant SET Erreur = @err WHERE Id = @id;", commune, tx);
                    maj.Parameters.Add(new SqlParameter("@err", SqlDbType.VarChar, -1) { Value = message.Length == 0 ? DBNull.Value : message });   // DBString : vide = null
                    maj.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFlux });
                    await maj.ExecuteNonQueryAsync(ct);
                    erreurs.Add($"{Classe(f)}.ExtraireRig : {message}");
                }
                await tx.CommitAsync(ct);
            }

            // Valide : l'annonce passe « envoyee », son bordereau « envoye » avec la date et le flux de transmission (:71-80 ; PCL :74-79),
            // apres le flux (la V2 les ecrit juste avant de valider sa transaction EDI ; meme etat final, et une annonce n'est jamais
            // marquee envoyee sans flux).
            if (valide)
                await EcrireAsync(baseGreffe, ct, f.ParBordereau
                    ? "UPDATE v2.BORDEREAU SET BRDRC_ETAT_XML = '3', BRDRC_DATE_TRANSMISSION = @le, BRDRC_ID_TRANSMISSION_XML = @flux WHERE BRDRC_ID_BRDRC = @id;"
                    : """
                      UPDATE v2.BODACC SET BDCCR_ETAT_XML = '2' WHERE BDCCR_ID_BDCRC = @id;
                      UPDATE v2.BORDEREAU SET BRDRC_ETAT_XML = '3', BRDRC_DATE_TRANSMISSION = @le, BRDRC_ID_TRANSMISSION_XML = @flux
                      WHERE BRDRC_ID_BRDRC = (SELECT BDCCR_ID_BRDRC FROM v2.BODACC WHERE BDCCR_ID_BDCRC = @id);
                      """,
                    ("@id", id), ("@flux", idFlux), ("@le", dateTraitement.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)));
            return true;
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or IOException)
        {
            // La V2 annule sa transaction EDI et journalise (:105-113) : l'annonce reste « a envoyer ».
            erreurs.Add($"{Classe(f)}.ExtraireRig : Greffe : {greffe} - Id {(f.ParBordereau ? "Bordereau" : "Bodacc")} : {id} : {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// La reference du flux (:89-101) : « TypeBodacc » (R_TYPEBODACC_ISO du type de l'annonce), puis, si l'action du registre de l'annonce
    /// a un dossier, « NumDossier » et « Processus », puis « NumChrono » de son inscription, enfin « Identifiant » (BDCCR_IDENTIFIANT_CLIENT).
    /// L'action : la premiere ligne d'ACTION_RCS de l'annonce (Bodacc._LoadActionRCS, RigMetier\Bodacc\Bodacc.cs:308-316), ici
    /// rec.ActionRegistre par identifiant ; le dossier, rec.DossierRcs (DossierRCS.GetDossierRCS) ; l'inscription, v2.INSCRIPTION_RCS.
    /// </summary>
    private static async Task<string> ReferenceAsync(SqlConnection baseGreffe, int id, string? typeBodacc, string? identifiant, CancellationToken ct)
    {
        var reference = new ParametresV2();
        var iso = typeBodacc is null ? null
            : await LireAsync(baseGreffe, "SELECT R_TYPEBODACC_ISO AS Iso FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = @t;", ct, ("@t", typeBodacc));
        reference.Fixer("TypeBodacc", iso is null ? "" : Texte(iso["Iso"]) ?? "");
        var action = await LireAsync(baseGreffe, """
            SELECT TOP (1) a.CodeProcessus, d.NumeroGestion, i.INSRC_NUM_CHRONO AS Chrono, CASE WHEN i.INSRC_ID_INSRC IS NULL THEN 0 ELSE 1 END AS AInscription
            FROM rec.ActionRegistre AS a
            LEFT JOIN rec.DossierRcs AS d ON d.Id = a.IdDossier
            LEFT JOIN v2.INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.IdInscriptionRegistre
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
        f.Document.GetField("dateHeureEmission")!.SetValue(document,
            new DateTime(maintenant.Year, maintenant.Month, maintenant.Day, maintenant.Hour, maintenant.Minute, maintenant.Second));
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

    /// <summary>AddAnnonce(Bordereau) de Xsd\BodaccPcl.cs:51-67 : BRDRC_DONNEES_XML enveloppe dans « listeAvis » et relu d'un coup.</summary>
    private static string? AjouterBordereau(FamilleBodacc f, object document, string? xml)
    {
        try
        {
            using var lecteur = new StringReader("<listeAvis>" + xml + "</listeAvis>");
            var liste = Serialiseur(f.ChampListe.FieldType, "listeAvis").Deserialize(lecteur)!;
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
            if (liste is null) return f.ParBordereau ? null : new NullReferenceException().Message;   // doc.listeAvis.annonce sur un null (A, B, C)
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

    /// <summary>Les schemas d'une famille, lus du fichier (le schema et ceux qu'il inclut) ; null s'il manque ou ne se lit pas (la V2 rend
    /// alors chaque document invalide : RigXml.cs:75, ou l'exception de XmlReader.Create attrapee par SaveXml).</summary>
    private static XmlSchemaSet? ChargerSchema(string chemin)
    {
        if (string.IsNullOrEmpty(chemin) || !File.Exists(chemin)) return null;
        try { return Compiler(chemin); }
        catch (Exception e) when (e is XmlSchemaException or XmlException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static XmlSchemaSet Compiler(string chemin)
    {
        // Les schemas DILA s'incluent (DilaGestion_v002.xsd, DilaType_v003.xsd...) : .NET 10 ne resout un xs:include qu'avec un resolveur
        // donne (.NET Framework en avait un par defaut, RigXml.cs:77). Celui des fichiers seulement : aucun acces reseau autre que le partage.
        var schemas = new XmlSchemaSet { XmlResolver = XmlResolver.FileSystemResolver };
        schemas.Add(null, chemin);
        schemas.Compile();
        return schemas;
    }

    /// <summary>
    /// RigXml.VerifierSchema de la V2 (RigTools\XML\RigXml.cs:69-96) : les erreurs de validation (pas les avertissements), chacune avec sa
    /// ligne ; null si le document est valide. Un schema introuvable rend le document invalide, comme la V2 (RigXml.cs:75) -- la V2 n'ecrit
    /// alors aucun message, la V3 dit lequel manque. Le texte de chaque erreur est celui du runtime : .NET Framework en francais dans la
    /// V2, .NET 10 en anglais ici (l'ecart est nomme dans traitements.md).
    /// </summary>
    private static string? Valider(byte[] xml, XmlSchemaSet? schemas, string chemin)
    {
        if (schemas is null) return $"Le schéma {chemin} est introuvable ou illisible : le flux ne peut pas être validé.";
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
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await using (var verrou = new SqlCommand($"EXEC sp_getapplock @Resource = N'edi-construire-{f.CodeEdi}', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = -1;", commune, tx))
            await verrou.ExecuteNonQueryAsync(ct);
        var flux = await FluxSortants.AReunirAsync(commune, tx, f.CodeEdi, greffesActifs, ct);
        if (flux.Count == 0) return null;
        var dateTraitement = maintenant();
        if (string.IsNullOrEmpty(schema.Validateur) || string.IsNullOrEmpty(schema.Localisation))
            throw new InvalidOperationException($"Le schéma validateur (SchemaValidateur) ou la localisation du schéma (SchemaLocation) du {f.Nom} est absent(e).");

        // Le fichier est inscrit d'abord « en erreur de construction », comme FichierSortant.CreateFichierSortant puis Sauve(null) de la V2
        // (FichierSortant.cs:58-64 ; BodaccAEdiSortant.cs:163-165) : son numero fait le numero de transmission et le nom.
        var id = await FluxSortants.InscrireFichierAsync(commune, tx, f.CodeEdi, "ZIP", null, maintenant(), ct);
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
        var numero = id.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0');
        var nomBase = f.PrefixeFichier + dateTraitement.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + numero[^4..];
        var xml = Fichier(document, schema.Localisation);
        var validation = Valider(xml, ChargerSchema(schema.Validateur), schema.Validateur);
        if (validation is not null)
        {
            // Document invalide : la V2 ne fait pas le zip, l'enregistrement du fichier leve et annule SA transaction (:187-234) -- il ne
            // reste que la ligne « en erreur de construction » de Sauve(null), sans nom ni message ; les flux restent a reunir (meme ceux qui
            // n'ont pas pu etre relus : leur erreur n'est ecrite que dans la transaction annulee). La V3 laisse le meme etat ; le message
            // va au journal technique.
            await tx.CommitAsync(ct);
            erreurs.Add($"{Classe(f)}.ConstruireFichier : Erreur d'enregistrement du bodacc xml/zip : {validation}");
            erreurs.Add($"{Classe(f)}.ConstruireFichier : La construction du fichier sortant a échoué");
            return new FichierConstruit(id, nomBase + ".XML.zip", [], 0, null, erreurs);
        }
        foreach (var (idFlux, erreur) in enErreur)
        {
            erreurs.Add($"{Classe(f)}.ConstruireFichier : {erreur}");
            await EcrireAsync(commune, tx, ct, "UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @err WHERE Id = @id;",
                ("@etat", EtatsFluxSortant.ErreurIntegration), ("@err", erreur), ("@id", idFlux));
        }
        await EcrireAsync(commune, tx, ct, "UPDATE edi.FichierSortant SET Etat = @etat WHERE Id = @id;", ("@etat", EtatsFichierSortant.Construit), ("@id", id));
        byte[] contenu;
        using (var zip = new MemoryStream())
        {
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
            {
                var entree = archive.CreateEntry(nomBase + ".xml", CompressionLevel.Optimal);
                entree.LastWriteTime = dateTraitement;
                await using var s = entree.Open();
                await s.WriteAsync(xml, ct);
            }
            contenu = zip.ToArray();
        }
        var nom = nomBase + ".XML.zip";

        // Ecrit sous un nom provisoire, renomme une fois la base a jour (comme AvisRcsBanqueDeFrance) : un fichier du dossier de sortie est
        // toujours un fichier inscrit.
        string? chemin = null, provisoire = null;
        if (!string.IsNullOrWhiteSpace(dossierSortie))
        {
            Directory.CreateDirectory(dossierSortie);
            chemin = Path.Combine(dossierSortie, nom);
            provisoire = chemin + ".encours";
            await File.WriteAllBytesAsync(provisoire, contenu, ct);
        }
        try
        {
            await FluxSortants.FinirFichierAsync(commune, tx, id, nom, contenu, chemin, integres, dateTraitement, ct);
            await tx.CommitAsync(ct);
        }
        catch when (provisoire is not null)
        {
            File.Delete(provisoire);
            throw;
        }
        if (provisoire is not null) File.Move(provisoire, chemin!, overwrite: false);
        return new FichierConstruit(id, nom, contenu, integres.Count, chemin, erreurs);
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
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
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
/// ACTIF : seulement les greffes de <see cref="CleGreffes"/> (« 3801,6901 » ou « * »). Vide (defaut) : rien ne part. ATTENTION avant
/// d'activer un greffe : l'ancien pipeline de la V2 (EdiOld) clot le BORDEREAU sans passer l'annonce a BDCCR_ETAT_XML = 2 -- dans la copie
/// de dev, 2 235 annonces deja envoyees (bordereaux « 3 » de 2006 a 2021) sont encore a 1 : la regle de la V2, reprise telle quelle, les
/// renverrait toutes. Elles doivent etre passees a 2 avant (traitements.md, ligne BODACC).
/// </summary>
public sealed class EnvoiAnnoncesBodacc(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                        IConfiguration configuration, ILogger<EnvoiAnnoncesBodacc> log, TimeProvider? horloge = null)
    : ITraitementDeFond, ITachePlanifiee
{
    /// <summary>L'heure du serveur (TimeProvider.System ; un banc joue la soiree a l'heure qu'il choisit) : elle date les flux et les fichiers.</summary>
    private readonly TimeProvider temps = horloge ?? TimeProvider.System;

    private DateTime Maintenant() => temps.GetLocalNow().DateTime;

    public const string NomTraitement = "echanges-bodacc";

    public const string ChargeExtraire = "extraire", ChargeConstruire = "construire";

    /// <summary>Les greffes dont la V3 envoie les annonces : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:Bodacc:Greffes";

    public const string CleHeure = "Echanges:Bodacc:Heure", CleHeureFichier = "Echanges:Bodacc:HeureFichier", CleFin = "Echanges:Bodacc:Fin";

    /// <summary>Le dossier des schemas DILA (\\ged2\Schema_RIG_XSD$\BODACC par defaut, celui de la V2 en production).</summary>
    public const string CleSchemas = "Echanges:Bodacc:Schemas";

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
        var dossier = string.IsNullOrWhiteSpace(configuration[CleSchemas]) ? AnnoncesBodacc.DossierSchemasParDefaut : configuration[CleSchemas]!.Trim();
        return new SchemaBodacc(configuration[Cle(f, "SchemaValidateur")] ?? Path.Combine(dossier, f.Schema),
                                configuration[Cle(f, "SchemaLocation")] ?? f.Schema, configuration[Cle(f, "VersionSchema")] ?? "");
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
            foreach (var f in AnnoncesBodacc.Familles)
                if (await AnnoncesBodacc.AExtraireAsync(baseGreffe, cn, f, greffe.Code, debutSoiree, ct)) { charges.Add(ChargeExtraire); break; }
        }
        if (Dans(local, heureFichier, fin))
        {
            await using var cn = await commune.OuvrirAsync(ct);
            foreach (var f in AnnoncesBodacc.Familles)
                if ((await FluxSortants.AReunirAsync(cn, null, f.CodeEdi, [greffe.Code], ct)).Count > 0) { charges.Add(ChargeConstruire); break; }
        }
        return charges;
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            await using var cn = await commune.OuvrirAsync(ct);
            var erreurs = new List<string>();
            if (element.Charge == ChargeExtraire)
            {
                await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
                foreach (var f in AnnoncesBodacc.Familles)
                {
                    var bilan = await AnnoncesBodacc.ExtraireAsync(baseGreffe, cn, greffe, f, Schema(f), Maintenant, ct);
                    if (bilan.AExtraire > 0) log.LogInformation("BODACC {Famille}, greffe {Greffe} : {Extraits} extraits sur {AExtraire}", f.Nom, greffe, bilan.Extraits, bilan.AExtraire);
                    erreurs.AddRange(bilan.Erreurs);
                }
            }
            else if (element.Charge == ChargeConstruire)
            {
                var actifs = (await catalogue.ListerAsync(ct)).Where(g => g.BaseV3CreeeLe is not null && EstActif(g.Code)).Select(g => g.Code).ToList();
                foreach (var f in AnnoncesBodacc.Familles)
                {
                    var fichier = await AnnoncesBodacc.ConstruireAsync(cn, f, Schema(f), actifs, dossierSortie, Maintenant, ct);
                    if (fichier is null) continue;
                    log.LogInformation("BODACC {Famille} : fichier {Nom} construit ({Flux} flux), déposé dans {Chemin}", f.Nom, fichier.Nom, fichier.Flux, fichier.Chemin);
                    erreurs.AddRange(fichier.Erreurs);
                }
            }
            else throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} » (attendu « {ChargeExtraire} » ou « {ChargeConstruire} »).");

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

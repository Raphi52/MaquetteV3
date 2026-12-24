using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES GABARITS D'EN-TETE ET DE FIN DES DOCUMENTS REDA, repris dans la base V3 (migration SOC-064, soc.GabaritReda ; lot 4 du plan-e9308773,
/// 19/12/2026, decision de Raphael Vilain conv-2904). RIG v2 encadre le jugement redige de « $edi_Entete_&lt;Type&gt;.doc » et
/// « $edi_Fin_&lt;Type&gt;.doc » (RigEditionLot2\REDA\TemplateDocumentREDA.cs:268-288) : d'abord ceux de sa base (PARAMETRE_EDITION « Entete_&lt;Type&gt; »
/// et « Fin_&lt;Type&gt; », LES DEUX avec leur maquette en GED, :278), sinon les fichiers du dossier &lt;REDA_MAIN_PATH&gt;\&lt;greffe&gt;\Editions du
/// serveur qui fabrique les minutes. La V3 garde le meme ordre : la base V2 reprise (v2.PARAMETRE_EDITION, v2.MAQUETTE, v2.GED_RIG), puis la
/// reprise de ces fichiers (<see cref="ReprendreAsync"/>, soc.GabaritReda).
/// </summary>
public static class GabaritsReda
{
    /// <summary>Les types d'edition de RIG v2 (eTypeEdition) ; chacun a son en-tete et sa fin.</summary>
    public static readonly IReadOnlyList<string> Types = ["Projet", "Minute", "Grosse", "Expedition", "Copie"];

    private static readonly string[] Parties = ["Entete", "Fin"];

    /// <summary>Le dossier des gabarits d'un greffe dans RIG v2 (REDA_MAIN_PATH par defaut, C:\RIG\Reda\, puis le code du greffe, puis Editions).</summary>
    public static string DossierParDefaut(string greffe) => Path.Combine(@"C:\RIG\Reda", greffe, "Editions");

    /// <summary>Ce que la reprise a fait : fichiers lus, versions ajoutees, fichiers deja repris tels quels ; le motif quand le dossier manque.</summary>
    public sealed record Bilan(int Lus, int Ajoutes, int Inchanges, string? Motif);

    /// <summary>
    /// Reprend dans <paramref name="baseV3"/> les gabarits du dossier <paramref name="dossier"/> (« $edi_Entete_Minute.doc »…). Un dossier absent
    /// n'ecrit rien et le dit (jamais un gabarit d'un autre greffe a sa place) ; un fichier deja repris avec les memes octets n'ajoute rien ; un
    /// fichier change ajoute une version, l'ancienne reste.
    /// </summary>
    public static async Task<Bilan> ReprendreAsync(SqlConnection baseV3, string dossier, CancellationToken ct)
    {
        if (!Directory.Exists(dossier)) return new Bilan(0, 0, 0, $"Le dossier « {dossier} » n'existe pas : aucun gabarit REDA repris.");
        int lus = 0, ajoutes = 0, inchanges = 0;
        var fichiers = Types.SelectMany(t => Parties.Select(p => (Type: t, Partie: p, Chemin: Path.Combine(dossier, NomFichier(p, t))))).ToList();
        if (ModeleLettreEnvoi(dossier) is { } lettre) fichiers.Add((LettreEnvoiReda.TypeGabarit, LettreEnvoiReda.Partie, lettre));
        foreach (var (type, partie, chemin) in fichiers)
        {
            var nom = Path.GetFileName(chemin);
            if (!File.Exists(chemin)) continue;
            var octets = await File.ReadAllBytesAsync(chemin, ct);
            lus++;
            var empreinte = Convert.ToHexString(MD5.HashData(octets)).ToLowerInvariant();
            await using var tx = (SqlTransaction)await baseV3.BeginTransactionAsync(ct);
            await using var lire = new SqlCommand("""
                SELECT TOP (1) Version, Empreinte FROM soc.GabaritReda WITH (UPDLOCK, HOLDLOCK)
                WHERE TypeEdition = @t AND Partie = @p ORDER BY Version DESC
                """, baseV3, tx);
            lire.Parameters.AddWithValue("@t", type);
            lire.Parameters.AddWithValue("@p", partie);
            int version = 0;
            string? derniere = null;
            await using (var r = await lire.ExecuteReaderAsync(ct))
                if (await r.ReadAsync(ct)) { version = r.GetInt32(0); derniere = r.GetString(1); }
            if (derniere == empreinte) { inchanges++; await tx.CommitAsync(ct); continue; }
            await using var ecrire = new SqlCommand("""
                INSERT INTO soc.GabaritReda (TypeEdition, Partie, Version, NomFichier, Fichier, Empreinte, Origine)
                VALUES (@t, @p, @v, @n, @f, @e, @o)
                """, baseV3, tx);
            ecrire.Parameters.AddWithValue("@t", type);
            ecrire.Parameters.AddWithValue("@p", partie);
            ecrire.Parameters.AddWithValue("@v", version + 1);
            ecrire.Parameters.AddWithValue("@n", nom);
            ecrire.Parameters.Add("@f", System.Data.SqlDbType.VarBinary, -1).Value = octets;
            ecrire.Parameters.AddWithValue("@e", empreinte);
            ecrire.Parameters.AddWithValue("@o", chemin);
            await ecrire.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            ajoutes++;
        }
        return new Bilan(lus, ajoutes, inchanges, lus == 0 ? $"Le dossier « {dossier} » n'a aucun gabarit REDA ($edi_Entete_<Type>.doc, $edi_Fin_<Type>.doc)." : null);
    }

    /// <summary>Le modele de la lettre d'envoi, a cote des gabarits du greffe (LettreAccompagnementREDA._Init, :23-44) : <c>&lt;REDA&gt;\Modeles\LettreEnvoiAspose_&lt;greffe&gt;.docx</c>,
    /// sinon le commun ; <paramref name="dossier"/> est <c>&lt;REDA&gt;\&lt;greffe&gt;\Editions</c>. Null sans modele.</summary>
    private static string? ModeleLettreEnvoi(string dossier)
    {
        if (Directory.GetParent(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dossier))) is not { Parent: { } reda } greffe) return null;
        return new[] { $"LettreEnvoiAspose_{greffe.Name}.docx", "LettreEnvoiAspose.docx" }.Select(n => Path.Combine(reda.FullName, "Modeles", n)).FirstOrDefault(File.Exists);
    }

    /// <summary>La derniere version reprise d'un gabarit d'un seul document (la lettre d'envoi) ; null si elle n'est pas reprise.</summary>
    internal static async Task<byte[]?> DocumentEntierAsync(SqlConnection cn, string type, string partie, CancellationToken ct)
    {
        try { return (await RepriseAsync(cn, type, partie, ct))?.Fichier; }
        catch (SqlException e) when (e.Number == 208) { return null; }
    }

    /// <summary>Le nom du fichier dans RIG v2 : « $edi_Entete_Minute.doc ».</summary>
    public static string NomFichier(string partie, string type) => $"$edi_{partie}_{type}.doc";

    /// <summary>Les deux gabarits d'un type d'edition et leur origine.</summary>
    public sealed record Paire(byte[] Entete, byte[] Fin, string Origine);

    /// <summary>
    /// Les gabarits d'en-tete et de fin de <paramref name="type"/> : ceux de la base V2 reprise s'ils y sont TOUS LES DEUX (comme RIG v2), sinon
    /// la derniere version reprise de chacun (soc.GabaritReda). Null : <paramref name="motif"/> dit lequel manque (RIG v2 echoue alors sur la
    /// copie du fichier absent, Ecriture Word\GenerationReda.cs:1090-1094).
    /// </summary>
    public static async Task<Paire?> LireAsync(SqlConnection cn, string type, CancellationToken ct, Action<string>? motif = null)
    {
        byte[]? enteteV2 = await MaquetteV2Async(cn, $"Entete_{type}", ct), finV2 = await MaquetteV2Async(cn, $"Fin_{type}", ct);
        if (enteteV2 is not null && finV2 is not null) return new Paire(enteteV2, finV2, $"base du greffe : PARAMETRE_EDITION Entete_{type} et Fin_{type}");
        (byte[] Fichier, string Origine)? entete = null, fin = null;
        try
        {
            entete = await RepriseAsync(cn, type, "Entete", ct);
            fin = await RepriseAsync(cn, type, "Fin", ct);
        }
        catch (SqlException e) when (e.Number == 208)
        {
            motif?.Invoke("La base V3 n'a pas la table des gabarits REDA (migration SOC-064_gabarits-reda) : la minute ne se fabrique pas.");
            return null;
        }
        if (entete is null || fin is null)
        {
            var manquants = string.Join(" et ", new[] { entete is null ? NomFichier("Entete", type) : null, fin is null ? NomFichier("Fin", type) : null }.OfType<string>());
            motif?.Invoke($"Gabarit REDA absent pour ce greffe : {manquants}. Reprendre les gabarits du greffe (RigV3.Repetition gabarits-reda) avant d'imprimer.");
            return null;
        }
        var origines = entete.Value.Origine == fin.Value.Origine ? entete.Value.Origine : $"{entete.Value.Origine} ; {fin.Value.Origine}";
        return new Paire(entete.Value.Fichier, fin.Value.Fichier, origines);
    }

    private static async Task<(byte[] Fichier, string Origine)?> RepriseAsync(SqlConnection cn, string type, string partie, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) Fichier, Origine, Version FROM soc.GabaritReda WHERE TypeEdition = @t AND Partie = @p ORDER BY Version DESC
            """, cn);
        cmd.Parameters.AddWithValue("@t", type);
        cmd.Parameters.AddWithValue("@p", partie);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return ((byte[])r[0], $"{r.GetString(1)} (version {r.GetInt32(2)})");
    }

    /// <summary>La maquette Word d'un parametre d'edition de la base V2 reprise (PRMED_CODE_MAQUETTE, MQTT_NUM_DOCUMENT, GED_RIG), extraite.</summary>
    private static async Task<byte[]?> MaquetteV2Async(SqlConnection cn, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) g.GDRG_FICHIER, ISNULL(g.GDRG_NOM_FICHIER, '') FROM v2.PARAMETRE_EDITION AS p
            JOIN v2.MAQUETTE AS m ON m.MQTT_CODE_MAQUETTE = p.PRMED_CODE_MAQUETTE
            JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT
            WHERE p.PRMED_CODE = @c AND g.GDRG_FICHIER IS NOT NULL
            """, cn);
        cmd.Parameters.AddWithValue("@c", code);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return FichierGed.Extraire((byte[])r[0], r.GetString(1), out _);
    }
}

/// <summary>
/// LA MINUTE D'UNE DECISION (« Impression des minutes (REDA) », type de document JGTM ; lot 4 du plan-e9308773, 19/12/2026). RIG v2 la fabrique
/// sur son serveur d'editions (RigEditionLot2\REDA\TemplateDocumentREDA.cs:117-156, GenererEditionREDA) : le jugement redige
/// (DOCUMENT_DOSSIER « REDA_DECI_JUD », DCMDS_NUM_DOCUMENT_1), son en-tete de page, ses gabarits d'en-tete et de fin, le DataMatrix de debut, les
/// sections d'edition valorisees (SectionREDA.cs), le DataMatrix de fin. Le serveur V3 n'appelle jamais Word : il prepare ici, depuis SA base,
/// tout ce qu'il faut (<see cref="PaquetMinuteReda"/>), et le Word du poste l'assemble (Pont\AssemblageMinuteReda.cs).
///
/// LES SECTIONS D'EDITION (SECTION_MAQUETTE au niveau de fusion 2) : leurs requetes appellent des fonctions de la base de RIG v2
/// (dbo.DateEnLettres, dbo.FirstUpper, dbo.UniqueSpace) que la base V3 n'a pas, et visent ses tables sans le schema v2. La V3 les refait
/// (<see cref="Requetes"/>) : le meme SQL sur v2.*, les trois fonctions en C#. Chaque refonte porte l'empreinte du texte de RIG v2 dont elle part
/// (blancs reduits, majuscules, SHA-256) : une section que la base du greffe porte autrement est refusee, jamais calculee a tort.
///
/// NON REPRIS, NOMMES : les pieces numerisees mises en annexe (REDA_PRINT_PIECES_NUM, _AjouterAnnexesDocument : un PDF de la minute et des
/// pieces de VidiGED, base externe) ; la fusion des champs de signature (_FusionnerSignature : aucun champ de fusion dans les minutes de
/// reference) ; une variable cherchee dans une section parente de niveau « valorisation » (seules les sections d'edition sont calculees).
/// </summary>
public static class MinutesAudience
{
    /// <summary>Le type de document des minutes dans DEMANDE_EDITION.</summary>
    public const string TypeDocument = "JGTM";

    /// <summary>Les types de document de l'impression legale et le gabarit de chacun (DocumentREDA.CreerDemandeEditionDecision, DocumentREDA.cs:2070-2100) :
    /// l'assemblage est celui de la minute (GenerationReda.cs), avec l'en-tete et la fin de son type et sans DataMatrix (:887, :918, minute seule).</summary>
    public static readonly IReadOnlyDictionary<string, string> Gabarits = new Dictionary<string, string>(StringComparer.Ordinal)
        { [TypeDocument] = "Minute", ["JGTG"] = "Grosse", ["JGTE"] = "Expedition", ["JGTC"] = "Copie" };

    /// <summary>Le code entite du document REDA d'une decision (DocumentREDA.cCodeEntite).</summary>
    public const string CodeEntite = "REDA_DECI_JUD";

    /// <summary>L'en-tete de page de RIG v2 sans reglage REDA_ENTETE_TEXTE (TemplateDocumentREDA._CreerEnTeteDocument).</summary>
    public const string EntetePageParDefaut = "NUM_ROLE - NUM_MINUTE/%PAGE%";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Une section d'edition refaite : l'empreinte du SQL de RIG v2 dont elle part, et sa requete sur la base V3.</summary>
    private sealed record Refonte(string Empreinte, string Sql);

    /// <summary>
    /// Les sept sections d'edition de RIG_DEV (SECTION_MAQUETTE, SCTMQ_NIVEAU_FUSION = 2, lues le 19/12/2026), refaites sur v2.*. @dj est
    /// $$ID_DECISION_JUDICIAIRE, @dd $$ID_DOCUMENT_DOSSIER. ENTETE_EDITION rend la date brute dans $DateEnteteEnLettres, ecrite en lettres
    /// ensuite (dbo.DateEnLettres) ; SIGNATAIRE_1 et _2 rendent le signataire saisi ou les noms du siege, assembles ensuite
    /// (dbo.UniqueSpace(dbo.FirstUpper(prenom + ' ') + nom)).
    /// </summary>
    private static readonly Dictionary<string, Refonte> Requetes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ENTETE_EDITION"] = new("518316361f614342", """
            SELECT dj.DCJDC_NUM_REPERTOIRE AS [$NumMinute], pe.PRMED_NOM_MAJ AS [$VilleGreffe], td.R_TYPEDECISI_NOM_DECISION AS [$NomDecision],
                   CONVERT(varchar(10), a.DateAudience, 103) AS [$DateEntete], CONVERT(varchar(10), a.DateAudience, 103) AS [$DateEnteteEnLettres]
            FROM v2.DECISION_JUDICIAIRE AS dj
            INNER JOIN pcol.AppelAffaire AS ap ON dj.DCJDC_ID_APPAF_PRONONCER = ap.Id
            INNER JOIN pcol.Audience AS a ON ap.IdAudience = a.Id
            INNER JOIN v2.TYPE_DECISION AS td ON dj.DCJDC_TYPE_DECISION = td.R_TYPEDECISI_VALEUR
            CROSS JOIN v2.PARAM_EDITIONS AS pe
            WHERE dj.DCJDC_ID_DCJDC = @dj
            GROUP BY a.DateAudience, pe.PRMED_NOM_MAJ, dj.DCJDC_NUM_REPERTOIRE, td.R_TYPEDECISI_NOM_DECISION
            """),
        ["FIN_EDITION"] = new("d090c11f9b3e693e", """
            SELECT (SELECT PRMED_VILLE_MAJ FROM v2.PARAM_EDITIONS) AS [$VilleGreffe],
                   CASE DCMDS_POUR_LE_PRESIDENT WHEN '0' THEN N'Le Président' ELSE N'Pour le Président' END AS [$MentionPresident],
                   CASE DCMDS_POUR_LE_PRESIDENT WHEN '0' THEN '' ELSE N'un juge en ayant délibéré' END AS [$TexteMentionPresident],
                   CASE DCMDS_POUR_LE_PRESIDENT WHEN '0' THEN N'Président' ELSE N'un juge en ayant délibéré' END AS [$TexteSignataire1],
                   CASE DCMDS_POUR_LE_GREFFIER WHEN '0' THEN 'Le Greffier' ELSE 'Pour le Greffier' END AS [$MentionGreffier],
                   CASE DCMDS_POUR_LE_GREFFIER WHEN '0' THEN '' ELSE N'un greffier en ayant assuré la mise à disposition' END AS [$TexteMentionGreffier],
                   CASE DCMDS_POUR_LE_GREFFIER WHEN '0' THEN 'Greffier' ELSE N'un greffier en ayant assuré la mise à disposition' END AS [$TexteSignataire2]
            FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @dd
            """),
        ["SIGNATAIRE_1"] = new("bb2363bc9246578d", """
            IF (SELECT ISNULL(DCMDS_SIGNATAIRE_1, '') FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @dd) = ''
                SELECT JUG_PRENOM AS Prenom, JUG_NOM AS Nom, CAST(1 AS bit) AS Siege
                FROM v2.SIEGER
                INNER JOIN v2.COMPOSITION ON SGR_ID_CMAUD = CMPST_ID_CMAUD
                INNER JOIN v2.JUGE ON SGR_ID_JUG = JUG_ID_JUG
                INNER JOIN pcol.AppelAffaire AS aa ON CMPST_ID_CMAUD = aa.IdComposition
                INNER JOIN v2.DECISION_JUDICIAIRE ON aa.Id = DCJDC_ID_APPAF_DELIBERER
                LEFT OUTER JOIN ref.Civilite AS cv ON JUG_CIVILITE = cv.Code
                WHERE DCJDC_ID_DCJDC = @dj AND SGR_TITRE_SIEGEANT = 'PAU'
            ELSE
                SELECT NULL AS Prenom, DCMDS_SIGNATAIRE_1 AS Nom, CAST(0 AS bit) AS Siege FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @dd
            """),
        ["SIGNATAIRE_2"] = new("3f4ddd89dbfc623d", """
            IF (SELECT ISNULL(DCMDS_SIGNATAIRE_2, '') FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @dd) = ''
                SELECT ga.Prenom AS Prenom, ga.Nom AS Nom, CAST(1 AS bit) AS Siege
                FROM ref.GreffierAssermente AS ga
                INNER JOIN ref.Civilite AS cv ON cv.Code = ga.Civilite
                INNER JOIN v2.COMPOSITION ON ga.Id = CMPST_ID_GRASS
                INNER JOIN pcol.AppelAffaire AS aa ON CMPST_ID_CMAUD = aa.IdComposition
                INNER JOIN v2.DECISION_JUDICIAIRE ON aa.Id = DCJDC_ID_APPAF_DELIBERER
                WHERE DCJDC_ID_DCJDC = @dj
            ELSE
                SELECT NULL AS Prenom, DCMDS_SIGNATAIRE_2 AS Nom, CAST(0 AS bit) AS Siege FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @dd
            """),
        ["PIECES_JOINTES"] = new("4912576c3aacd35e", """
            SELECT CASE WHEN DCMDS_PIECES_JOINTES = 0 THEN '' ELSE ' + ' + LTRIM(STR(DCMDS_PIECES_JOINTES)) + ' en annexe' END AS [$TextePiecesJointes]
            FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @dd
            """),
        ["ANNOTATION"] = new("fb8161a8ef371361", """
            SELECT '* ANNOTATION DU ' + CONVERT(varchar(10), ANNOT_DATE, 103) AS [$DateAnnotation], ANNOT_TEXTE AS [$LibelleAnnotation]
            FROM v2.ANNOTATION WHERE ANNOT_ID_DCJDC = @dj AND ANNOT_TYPE_ANNOTATION = 'U' ORDER BY ANNOT_DATE
            """),
        ["COPIE_EXECUTOIRE"] = new("0894f44d589aa21c", """
            SELECT N'Copie exécutoire envoyée le ' + CONVERT(varchar(10), ANNOT_DATE, 103) + N' à ' + ANNOT_TEXTE AS [$TexteCopieExecutoire]
            FROM v2.ANNOTATION WHERE ANNOT_ID_DCJDC = @dj AND ANNOT_TYPE_ANNOTATION = 'E' ORDER BY ANNOT_DATE
            """),
    };

    /// <summary>Les sections d'edition que la V3 sait calculer (le banc compare leurs colonnes a celles de RIG v2).</summary>
    public static IReadOnlyCollection<string> SectionsRefaites => Requetes.Keys;

    /// <summary>L'empreinte d'une requete de RIG v2 : blancs reduits a un espace, bords retires, majuscules, SHA-256 (16 premiers chiffres).</summary>
    public static string Empreinte(string sql)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Regex.Replace(sql, @"\s+", " ").Trim().ToUpperInvariant())))[..16].ToLowerInvariant();

    /// <summary>La minute preparee, ou pourquoi elle ne l'est pas.</summary>
    public sealed record Preparation(PaquetMinuteReda? Paquet, string? Motif);

    /// <summary>
    /// Ce qu'il faut au poste pour assembler la minute de la decision <paramref name="idDecision"/>. <paramref name="reglagesAu"/> : les reglages
    /// crees apres cette date sont ignores (null : tous) -- pour refaire une minute telle que RIG v2 l'a produite avant un reglage.
    /// </summary>
    public static async Task<Preparation> PreparerAsync(SqlConnection cn, int idDecision, CancellationToken ct, DateTime? reglagesAu = null, string gabarit = "Minute")
    {
        // 1. La decision et son instance (RIG v2 : « L'ID de décision judiciaire … ne correspond à aucune décision », GenerationReda.cs:1376).
        int idInstance;
        string numRole, numMinute;
        bool avecPieceNumerisee;
        await using (var cmd = new SqlCommand("""
            SELECT dj.DCJDC_ID_INSTN, ISNULL(i.INSTN_NUM_ROLE, ''), ISNULL(dj.DCJDC_NUM_REPERTOIRE, ''), ISNULL(dj.DCJDC_AVEC_PIECE_NUMERISE, 0)
            FROM v2.DECISION_JUDICIAIRE AS dj LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = dj.DCJDC_ID_INSTN WHERE dj.DCJDC_ID_DCJDC = @dj
            """, cn))
        {
            cmd.Parameters.AddWithValue("@dj", idDecision);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return Refus($"L'ID de décision judiciaire {idDecision} ne correspond à aucune décision en base de données");
            idInstance = r.GetInt32(0);
            numRole = r.GetString(1).Trim();
            numMinute = r.GetString(2).Trim();
            avecPieceNumerisee = Convert.ToBoolean(r[3], CultureInfo.InvariantCulture);
        }

        // 2. Le jugement redige : son document REDA et le fichier de la GED.
        int idDocumentDossier;
        byte[]? jugement;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) dd.DCMDS_ID_DCMDS, g.GDRG_FICHIER, ISNULL(g.GDRG_NOM_FICHIER, ''), ISNULL(dd.DCMDS_NUM_DOCUMENT_1, '')
            FROM v2.DOCUMENT_DOSSIER AS dd LEFT JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = dd.DCMDS_NUM_DOCUMENT_1
            WHERE dd.DCMDS_CODE_ENTITE = @e AND dd.DCMDS_VALEUR_ID_METIER = @dj ORDER BY dd.DCMDS_ID_DCMDS DESC
            """, cn))
        {
            cmd.Parameters.AddWithValue("@e", CodeEntite);
            cmd.Parameters.AddWithValue("@dj", idDecision);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return Refus($"La décision {idDecision} n'a pas de jugement rédigé (aucun document REDA) : sa minute ne se fabrique pas.");
            idDocumentDossier = r.GetInt32(0);
            if (r.GetString(3).Trim().Length == 0) return Refus($"Le jugement rédigé de la décision {idDecision} n'a pas de document (DCMDS_NUM_DOCUMENT_1 vide).");
            if (r[1] is not byte[] { Length: > 0 } archive) return Refus($"Le jugement rédigé de la décision {idDecision} n'est pas dans la GED de la base ({r.GetString(3).Trim()}).");
            jugement = FichierGed.Extraire(archive, r.GetString(2), out var motifGed);
            if (jugement is not { Length: > 0 }) return Refus($"Le jugement rédigé de la décision {idDecision} ne s'ouvre pas : {motifGed ?? "fichier vide"}.");
        }

        // 3. Les gabarits.
        string? motifGabarit = null;
        if (await GabaritsReda.LireAsync(cn, gabarit, ct, m => motifGabarit = m) is not { } gabarits) return Refus(motifGabarit!);

        // 4. Les sections d'edition du greffe, chacune calculee par sa refonte.
        var sections = new List<SectionMinuteReda>();
        var definitions = new List<(string Code, int Occurrence, int Persistance, string Sql)>();
        await using (var cmd = new SqlCommand("""
            SELECT SCTMQ_CODE_SECTION_MAQUETTE, ISNULL(SCTMQ_NIVEAU_OCCURRENCE, 1), ISNULL(SCTMQ_NIVEAU_PERSISTANCE, 0), ISNULL(SCTMQ_REQUETE_SQL, '')
            FROM v2.SECTION_MAQUETTE WHERE SCTMQ_NIVEAU_FUSION = 2 ORDER BY SCTMQ_CODE_SECTION_MAQUETTE
            """, cn))
        {
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                definitions.Add((r.GetString(0).Trim(), Convert.ToInt32(r[1], CultureInfo.InvariantCulture), Convert.ToInt32(r[2], CultureInfo.InvariantCulture), r.GetString(3)));
        }
        foreach (var (code, occurrence, persistance, sqlV2) in definitions)
        {
            if (!Requetes.TryGetValue(code, out var refonte))
                return Refus($"La section d'édition « {code} » de ce greffe n'est pas reprise par RIG v3 : la minute ne se fabrique pas.");
            if (Empreinte(sqlV2) != refonte.Empreinte)
                return Refus($"La requête de la section d'édition « {code} » de ce greffe diffère de celle que RIG v3 a reprise : la minute ne se fabrique pas.");
            sections.Add(new SectionMinuteReda(code, occurrence, persistance, await LignesAsync(cn, code, refonte.Sql, idDecision, idDocumentDossier, ct)));
        }

        // 5. L'en-tete de page (REDA_ENTETE_TEXTE, sinon le defaut de RIG v2) : NUM_ROLE et NUM_MINUTE remplaces.
        var texteEntete = await ReglageAsync(cn, "REDA_ENTETE_TEXTE", reglagesAu, ct) is { Length: > 0 } t ? t : EntetePageParDefaut;
        texteEntete = texteEntete.Replace("NUM_ROLE", numRole, StringComparison.Ordinal).Replace("NUM_MINUTE", numMinute, StringComparison.Ordinal);

        // 6. Les DataMatrix d'une minute numerisee (REDA_NUMERISATION a 1 et decision avec piece numerisee, _InsererDataMatrixDebut / Fin).
        var numerisee = gabarit == "Minute" && avecPieceNumerisee && await ReglageAsync(cn, "REDA_NUMERISATION", reglagesAu, ct) == "1";

        // 7. Les mesures du tableau de tete (FormaterTableauPremierePage : 4 cm, 1 cm et 3 cm sans reglage).
        double[] mesures = [await CmAsync("REDA_TAILLE_LIGNE1_ENTETE", 4), await CmAsync("REDA_TAILLE_LIGNE2_ENTETE", 1), await CmAsync("REDA_LARGEUR_COL1_LIGNE2_ENTETE", 3)];

        // GenerationReda.cs:1519 : le greffe décide des annexes indépendamment des DataMatrix.
        var (annexes, motifPieces) = await PiecesMinuteReda.LireAsync(cn, idDecision, idInstance, numRole, numMinute,
            code => ReglageAsync(cn, code, reglagesAu, ct), ct);
        if (motifPieces is not null) return Refus(motifPieces);

        var paquet = new PaquetMinuteReda(idDecision, $"$doc_{idInstance}_{idDecision}.doc", jugement, gabarits.Entete, gabarits.Fin,
                                          texteEntete, sections,
                                          numerisee ? DataMatrix.Png("JUDO" + idDecision.ToString(CultureInfo.InvariantCulture)) : null,
                                          numerisee ? DataMatrix.Png("END/" + idDecision.ToString(CultureInfo.InvariantCulture)) : null,
                                          numRole, mesures, annexes);
        return new Preparation(paquet, null);

        async Task<double> CmAsync(string code, double parDefaut)
            => double.TryParse(await ReglageAsync(cn, code, reglagesAu, ct), NumberStyles.Float, Fr, out var v) ? v : parDefaut;

        static Preparation Refus(string motif) => new(null, motif);
    }

    /// <summary>Les lignes d'une section (SectionREDA.ConvertDataReader : une date sans heure en date courte, le reste en texte).</summary>
    private static async Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> LignesAsync(SqlConnection cn, string code, string sql, int idDecision,
                                                                                            int idDocumentDossier, CancellationToken ct)
    {
        var lignes = new List<IReadOnlyDictionary<string, string>>();
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@dj", idDecision);
        cmd.Parameters.AddWithValue("@dd", idDocumentDossier);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var ligne = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++)
            {
                var v = r.GetValue(i);
                ligne[r.GetName(i)] = v is DateTime d && d.TimeOfDay == TimeSpan.Zero ? d.ToString("d", Fr) : Convert.ToString(v, Fr) ?? "";
            }
            lignes.Add(Ajuster(code, ligne));
        }
        return lignes;
    }

    /// <summary>Les fonctions SQL de RIG v2, refaites : dbo.DateEnLettres pour l'en-tete, dbo.UniqueSpace(dbo.FirstUpper(prenom + ' ') + nom) pour
    /// un signataire pris au siege (FirstUpper retire l'espace final : RIG v2 colle le prenom au nom, « BernardGONON » -- refait tel quel).</summary>
    private static Dictionary<string, string> Ajuster(string code, Dictionary<string, string> ligne)
    {
        if (code.Equals("ENTETE_EDITION", StringComparison.OrdinalIgnoreCase))
            ligne["$DateEnteteEnLettres"] = DateEnLettres(ligne.GetValueOrDefault("$DateEnteteEnLettres")) ?? "";
        else if (code.Equals("SIGNATAIRE_1", StringComparison.OrdinalIgnoreCase) || code.Equals("SIGNATAIRE_2", StringComparison.OrdinalIgnoreCase))
        {
            var nom = ligne.GetValueOrDefault("Nom") ?? "";
            var siege = ligne.GetValueOrDefault("Siege") is "True" or "1";
            var valeur = !siege ? nom
                : nom.Length == 0 ? ""  // FirstUpper(...) + NULL vaut NULL en SQL
                : UniqueSpace(FluxModelesHtml.PremiereMajuscule(ligne.GetValueOrDefault("Prenom") is { Length: > 0 } p ? p + " " : "") + nom);
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [code.EndsWith('1') ? "$Signataire1" : "$Signataire2"] = valeur };
        }
        return ligne;
    }

    /// <summary>dbo.UniqueSpace : les espaces repetes reduits a un, aux bords retires.</summary>
    private static string UniqueSpace(string s) => Regex.Replace(s, " {2,}", " ").Trim(' ');

    private static readonly string[] Unites =
    [
        "", "un", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze", "treize", "quatorze", "quinze",
        "seize", "dix-sept", "dix-huit", "dix-neuf",
    ];

    private static readonly string[] Mois = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];

    /// <summary>
    /// dbo.DateEnLettres de RIG v2 (lue dans RIG_DEV le 19/12/2026) : « jj/mm/aaaa » -> « vingt-quatre mars deux mille vingt-six ». Le jour 1 est
    /// « premier » ; un jour ou un mois hors bornes est « indéfini » ; le siecle : 18 « mille huit cent(s) », 19 « mille neuf cent(s) »,
    /// 20 « deux mille », 21 « deux mille cent ». Null pour une date nulle (le SQL rend NULL).
    /// </summary>
    public static string? DateEnLettres(string? date)
    {
        if (date is null || date.Length < 10 || !int.TryParse(date[..2], out var jour) || !int.TryParse(date[3..5], out var mois)
            || !int.TryParse(date[^4..], out var annee)) return null;
        var jourLettres = jour == 1 ? "premier" : jour is >= 2 and <= 31 ? Nombre(jour) : "indéfini";
        var moisLettres = mois is >= 1 and <= 12 ? Mois[mois - 1] : "indéfini";
        var fin = annee % 100;
        var siecle = (annee / 100) switch
        {
            18 => fin == 0 ? "mille huit cents" : "mille huit cent",
            19 => fin == 0 ? "mille neuf cents" : "mille neuf cent",
            20 => "deux mille",
            21 => "deux mille cent",
            _ => "indéfini",
        };
        return $"{jourLettres} {moisLettres} {siecle}{(fin == 0 ? "" : " " + Nombre(fin))}";
    }

    /// <summary>Un nombre de 1 a 99 en lettres, comme les CASE de dbo.DateEnLettres (« vingt et un », « soixante et onze », « quatre-vingts »).</summary>
    private static string Nombre(int n)
    {
        if (n < 20) return Unites[n];
        string[] dizaines = ["", "", "vingt", "trente", "quarante", "cinquante", "soixante"];
        if (n < 70)
        {
            var (d, u) = (n / 10, n % 10);
            return u == 0 ? dizaines[d] : u == 1 ? dizaines[d] + " et un" : dizaines[d] + "-" + Unites[u];
        }
        if (n < 80) return n == 71 ? "soixante et onze" : "soixante-" + Unites[n - 60];
        if (n == 80) return "quatre-vingts";
        return "quatre-vingt-" + Unites[n - 80];
    }

    /// <summary>Un reglage du greffe (soc.Reglage, reprise du PARAMETRAGE de RIG v2) ; null s'il manque, ou s'il a ete cree apres
    /// <paramref name="au"/>.</summary>
    private static async Task<string?> ReglageAsync(SqlConnection cn, string code, DateTime? au, CancellationToken ct)
    {
        try
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) Valeur, DateCreation FROM soc.Reglage WHERE Code = @c", cn);
            cmd.Parameters.AddWithValue("@c", code);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            if (au is { } date && !r.IsDBNull(1) && r.GetDateTime(1) > date) return null;
            return r.IsDBNull(0) ? null : r.GetString(0).Trim();
        }
        catch (SqlException e) when (e.Number == 208) { return null; }
    }

    /// <summary>Les decisions prononcees a l'audience <paramref name="idAudience"/> (AUDIENCE_CABINET) qui ont un jugement redige.</summary>
    public static async Task<IReadOnlyList<int>> DecisionsAudienceAsync(SqlConnection cn, int idAudience, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var cmd = new SqlCommand("""
            SELECT DISTINCT dj.DCJDC_ID_DCJDC FROM v2.DECISION_JUDICIAIRE AS dj
            JOIN pcol.AppelAffaire AS ap ON ap.Id = dj.DCJDC_ID_APPAF_PRONONCER
            JOIN v2.DOCUMENT_DOSSIER AS dd ON dd.DCMDS_CODE_ENTITE = @e AND dd.DCMDS_VALEUR_ID_METIER = dj.DCJDC_ID_DCJDC
            WHERE ap.IdAudience = @a ORDER BY dj.DCJDC_ID_DCJDC
            """, cn);
        cmd.Parameters.AddWithValue("@e", CodeEntite);
        cmd.Parameters.AddWithValue("@a", idAudience);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    /// <summary>
    /// « Visualiser » une minute que RIG v2 n'a pas produite (DEMANDE_EDITION de type JGTM, source DECISION_JUD, sans document) : le paquet que le
    /// poste assemble (<see cref="PaquetMinuteReda.Type"/>), ou un document sans contenu avec le motif du refus ; null si ce n'est pas une minute.
    /// </summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int idEdition, CancellationToken ct)
    {
        string? source = null, gabarit = null;
        await using (var cmd = new SqlCommand("""
            SELECT DMNED_VALEUR_ID_SOURCE, DMNED_TYPE_DOCUMENT FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED = @id AND DMNED_TYPE_DOCUMENT IN ('JGTM', 'JGTG', 'JGTE', 'JGTC') AND DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD' AND DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, cn))
        {
            cmd.Parameters.AddWithValue("@id", idEdition);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (source, gabarit) = (r[0] as string, Gabarits.GetValueOrDefault((r[1] as string ?? "").Trim()));
        }
        if (source is null || gabarit is null || !int.TryParse(source.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var idDecision)) return null;
        var p = await PreparerAsync(cn, idDecision, ct, gabarit: gabarit);
        return p.Paquet is { } paquet
            ? new DocumentEdition(paquet.NomDocument, PaquetMinuteReda.Type, paquet.EnJson())
            : new DocumentEdition("", null, null, p.Motif);
    }

    /// <summary>Parmi <paramref name="ids"/>, les minutes non produites dont la decision a son jugement redige dans la GED de la base.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT de.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS de
            JOIN v2.DOCUMENT_DOSSIER AS dd ON dd.DCMDS_CODE_ENTITE = @c AND CAST(dd.DCMDS_VALEUR_ID_METIER AS varchar(20)) = LTRIM(RTRIM(de.DMNED_VALEUR_ID_SOURCE))
            JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = dd.DCMDS_NUM_DOCUMENT_1
            WHERE de.DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND de.DMNED_TYPE_DOCUMENT IN ('JGTM', 'JGTG', 'JGTE', 'JGTC') AND de.DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD'
              AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL AND g.GDRG_FICHIER IS NOT NULL
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        cmd.Parameters.AddWithValue("@c", CodeEntite);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }

    /// <summary>La demande d'edition de la minute d'une decision, telle que l'impression legale la pose (<see cref="DemandeMinuteAsync"/>) :
    /// <paramref name="Garder"/> faux quand RIG v2 ne l'enregistre pas ; <paramref name="Colonnes"/> : ses colonnes de DEMANDE_EDITION.</summary>
    public sealed record DemandeMinute(string Libelle, bool Imprimer, bool Garder, string? Imprimante, IReadOnlyDictionary<string, object?> Colonnes);

    /// <summary>
    /// LA MINUTE DE L'IMPRESSION LEGALE (PROC_IMPLEG, « Imprimer la sélection ») : la demande d'edition JGTM de la decision <paramref name="idDecision"/>,
    /// comme RIG v2 la cree (DocumentREDA._TraiterImpressionLégale, RigReda\Public\DocumentREDA.cs:1875-1911, puis _TraiterImpression :1817-1829
    /// et CreerDemandeEditionDecision :2093-2185). Lue dans la base du greffe, dans la transaction <paramref name="tx"/> du geste s'il y en a une.
    ///   - IMPRIMER : le reglage REDA_MINUTE_IMPLEG (:1879-1885 ; absent = imprimer), force a imprimer si REDA_VALIDATION_GREFFE_IMPRESSION_MINUTE et
    ///     _LEGALE valent 1 ; puis la signature dematerialisee du juge du document REDA (_PeuxImprimerSelonSignatureDematerialisee, :2267-2285 :
    ///     JUG_SIGNATURE_DEMAT_TYPE_INSTANCES contient le type de l'instance = ne pas imprimer).
    ///   - GARDER : une minute non imprimee part « a ne pas generer » (nePasGenerer, :1907), et le tableau des editions ne l'enregistre pas sauf
    ///     depot au Tribunal digital, courriel, coffre ou affichage (TableauEditionLot2Parametre.cs:363-367) ; son destinataire est un document interne,
    ///     qui n'a rien de cela (DemandeEdition.cs:500). Mesure dans RIG_DEV (REDA_MINUTE_IMPLEG = 0) : 0 minute gardee sur les 111 impressions
    ///     legales du greffe de 2025 et 2026, types de nature Tribunal digital « JUGEMENT » compris (lot 25 du plan-9ec7f16d, 24/12/2026). Les deux de D2623800018 (26/08/2026)
    ///     sont l'essai d'un developpeur sur une version posterieure : la V3 s'y etait calee a tort.
    ///   - LES COLONNES : type JGTM, libelle « role MINUTE », lecture seule, numeros « role repertoire », papier REDA_TYPE_PAPIER_MINUTE (SECURISE =
    ///     recto verso), recto verso REDA_MINUTE_RECTO_VERSO, agrafage REDA_AGRAFAGE, imprimante REDA_IMPRIMANTE_IMPLEG, source DECISION_JUD, code
    ///     CFE-CP et nature Tribunal digital du type de decision. Sans document (la V3 ne fabrique pas la minute sur le serveur) : phase C et type de
    ///     generation REDA_EDITION, comme RIG v2 quand le document manque (:2130-2133) ; « Visualiser » la fait assembler par le Word du poste.
    ///   - LA MINUTE SEULE (<paramref name="seule"/> ; « Rédaction d'une décision », TraiterImpression(MinuteSeule), ImpressionREDA.cs) : toujours gardee,
    ///     imprimee quel que soit REDA_MINUTE_IMPLEG (seule la signature dematerialisee du juge l'empeche), sans l'imprimante de l'impression legale.
    /// NON REPRIS, NOMMES : le document lui-meme range en GED au moment de l'impression (REDAGenererDoc.GenererEdition) ; le XML des parametres
    /// (DMNED_PARAMETRE_GENERATION, REDA_KEY « Minute ») ; ce que le tableau des editions de RIG v2 ecrit ensuite (destinataire « Document interne »,
    /// ordre de groupe, libelle source, imprimante choisie a l'ecran, affichage avant impression).
    /// </summary>
    public static async Task<DemandeMinute> DemandeMinuteAsync(SqlConnection cn, SqlTransaction? tx, int idDecision, CancellationToken ct, bool seule = false)
    {
        var reglages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("""
            IF OBJECT_ID(N'soc.Reglage') IS NOT NULL SELECT Code, Valeur FROM soc.Reglage WHERE Code LIKE 'REDA[_]%' ELSE SELECT CAST(NULL AS varchar(50)) AS Code, CAST(NULL AS varchar(50)) AS Valeur WHERE 1 = 0;
            """, cn, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            do
                while (await r.ReadAsync(ct))
                    if (!r.IsDBNull(0)) reglages.TryAdd(r.GetString(0).Trim(), r.IsDBNull(1) ? "" : (Convert.ToString(r.GetValue(1), CultureInfo.InvariantCulture) ?? "").Trim());
            while (await r.NextResultAsync(ct));
        bool? Booleen(string code) => reglages.TryGetValue(code, out var v) && short.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n != 0 : null;

        var imprimer = seule || (Booleen("REDA_MINUTE_IMPLEG") ?? true);
        if (!imprimer && reglages.GetValueOrDefault("REDA_VALIDATION_GREFFE_IMPRESSION_MINUTE") == "1" && reglages.GetValueOrDefault("REDA_VALIDATION_GREFFE_IMPRESSION_LEGALE") == "1")
            imprimer = true;

        // Les colonnes que la base porte : une base de banc n'a pas toutes celles de RIG v2.
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("""
            SELECT OBJECT_SCHEMA_NAME(object_id) + '.' + OBJECT_NAME(object_id) + '.' + name FROM sys.columns
            WHERE object_id IN (OBJECT_ID(N'v2.TYPE_DECISION'), OBJECT_ID(N'v2.DECISION_JUDICIAIRE'), OBJECT_ID(N'v2.DOCUMENT_DOSSIER'), OBJECT_ID(N'v2.JUGE'))
            """, cn, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        string Col(string table, string alias, string colonne) => colonnes.Contains($"v2.{table}.{colonne}") ? $"{alias}.{colonne}" : $"CAST(NULL AS varchar(10))";
        var avecDocument = colonnes.Contains("v2.DOCUMENT_DOSSIER.DCMDS_ID_JUG") && colonnes.Contains("v2.JUGE.JUG_SIGNATURE_DEMAT_TYPE_INSTANCES");
        string role = "", repertoire = "", typeInstance = "";
        object? natureTd = null, coffre = null;
        int? juge = null;
        string signatures = "";
        await using (var cmd = new SqlCommand($"""
            SELECT i.INSTN_NUM_ROLE, {Col("DECISION_JUDICIAIRE", "dj", "DCJDC_NUM_REPERTOIRE")} AS Repertoire, i.INSTN_TYPE_INSTANCE,
                   {Col("TYPE_DECISION", "td", "R_TYPEDECISI_TRIBUNAL_DIGITAL_NATURE_DOC")} AS NatureTd, {Col("TYPE_DECISION", "td", "R_TYPEDECISI_TYPE_DECISION_COFFRE")} AS Coffre,
                   {(avecDocument ? "dd.DCMDS_ID_JUG, j.JUG_SIGNATURE_DEMAT_TYPE_INSTANCES" : "CAST(NULL AS int) AS DCMDS_ID_JUG, CAST(NULL AS varchar(10)) AS JUG_SIGNATURE_DEMAT_TYPE_INSTANCES")}
            FROM v2.DECISION_JUDICIAIRE AS dj
            LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = dj.DCJDC_ID_INSTN
            LEFT JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = dj.DCJDC_TYPE_DECISION
            {(avecDocument ? """
            OUTER APPLY (SELECT TOP (1) x.DCMDS_ID_JUG FROM v2.DOCUMENT_DOSSIER AS x WHERE x.DCMDS_CODE_ENTITE = @c AND x.DCMDS_VALEUR_ID_METIER = dj.DCJDC_ID_DCJDC ORDER BY x.DCMDS_ID_DCMDS DESC) AS dd
            LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = dd.DCMDS_ID_JUG
            """ : "")}
            WHERE dj.DCJDC_ID_DCJDC = @dj
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@dj", idDecision);
            cmd.Parameters.AddWithValue("@c", CodeEntite);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                string T(int i) => r.IsDBNull(i) ? "" : (Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture) ?? "").Trim();
                (role, repertoire, typeInstance) = (T(0), T(1), T(2));
                natureTd = T(3) is { Length: > 0 } n ? n : null;
                coffre = T(4) is { Length: > 0 } c ? c : null;
                juge = r.IsDBNull(5) ? null : Convert.ToInt32(r.GetValue(5), CultureInfo.InvariantCulture);
                signatures = T(6);
            }
        }
        // La signature dematerialisee : RIG v2 ne la regarde que si la minute s'imprime et que la decision a son document REDA (:2146-2148).
        var imprimerMinute = imprimer && !(juge is { } && juge != -1 && signatures.Contains(typeInstance, StringComparison.Ordinal));

        var papier = reglages.GetValueOrDefault("REDA_TYPE_PAPIER_MINUTE") is { Length: > 0 } p ? p : null;
        var imprimante = !seule && reglages.GetValueOrDefault("REDA_IMPRIMANTE_IMPLEG") is { Length: > 0 } imp ? imp : null;
        var libelle = $"{role} MINUTE";
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_TYPE_DOCUMENT"] = TypeDocument, ["DMNED_LIBELLE_DOCUMENT"] = libelle, ["DMNED_READ_ONLY"] = true,
            ["DMNED_PHASE_TRAITEMENT"] = "C", ["DMNED_TYPE_GENERATION"] = "REDA_EDITION", ["DMNED_ETAT_EMISSION"] = "N", ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)1,
            ["DMNED_IMPRESSION"] = imprimerMinute, ["DMNED_AFF_AVANT_IMPRESSION"] = false, ["DMNED_LES_NUMEROS"] = $"{role} {repertoire}",
            ["DMNED_RECTO_VERSO"] = papier == "SECURISE" || (Booleen("REDA_MINUTE_RECTO_VERSO") ?? false), ["DMNED_TYPE_PAPIER"] = papier,
            ["DMNED_AGRAFAGE"] = Booleen("REDA_AGRAFAGE") ?? false, ["DMNED_IMPRIMANTE"] = imprimante,
            ["DMNED_CODE_ENTITE_SOURCE"] = "DECISION_JUD", ["DMNED_VALEUR_ID_SOURCE"] = idDecision.ToString(CultureInfo.InvariantCulture),
            ["DMNED_CODE_CFECP"] = coffre, ["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = natureTd, ["DMNED_GROUPAGE_AUTOMATIQUE"] = true,
        };
        return new DemandeMinute(libelle, imprimerMinute, imprimer, imprimante, valeurs);
    }
}

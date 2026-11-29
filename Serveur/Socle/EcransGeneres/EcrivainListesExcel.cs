using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Export Excel » (PROC_LISTEEXCEL, forme Etat) : « Lancer l'export Excel » rend le CLASSEUR EXCEL de RIG v2 sur la liste comptee, que
/// l'ecran enregistre sur le poste, et met l'export dans la FILE DES EDITIONS. Mode d'emploi : EcrivainEcran.cs ; le tableau et son
/// comptage : LecteurListesExcel.cs (Id d'une ligne comptee = son type, sa periode et ses criteres, LecteurListesExcel.Comptage) ; le
/// classeur : ClasseurExcel.cs. Plan « RIG v3 complet, mesure par le banc du parcours complet », lots 5 et 21, 28/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_LISTEEXCEL\UTIL\Operations\OPE_RECHERCHE.cs (proc_listeexcel.md) :
///   - le bouton « Excel » n'est actif qu'avec un compte de 1 a 65 536 lignes (TextNbOccurence_ChangementValeur, :465-499) : grise a 0
///     (:485), et au-dela de 65 536 RIG v2 le dit, au mot pres (:467-470, ses trois lignes jointes ici par une espace) ;
///   - l'ecran est ouvert sur UN type de liste (MetierParametres, le parametre du menu) : un clic exporte une liste ; la V3, qui compte
///     tous les types a la fois, refuse plusieurs types et demande d'en choisir un ;
///   - LanceEditionExcel (:440-463) lance EXECUTE_EXCEL avec trois parametres : la REQUETE, le TITRE et le greffe. Le titre : le libelle
///     de la liste (PARAMETRAGE_LISTE.PRMLS_LIBELLE du type, GetParametrageListeXls, :224) suivi de « du <debut> » et, si la fin est
///     saisie, « au <fin> » (:246) ; « jusqu'au <debut> » pour AFF (:257). Le compte est celui du dernier changement de critere
///     (:55-101) : la V3 recompte, dans la transaction du geste, par la meme requete que l'ecran.
/// LA REQUETE DU CLASSEUR (:444-452), reprise ici, TELLE QU'EN BASE (blancs compris : FormeLigne.Texte les couperait, lecon du lot 16) :
///   - la liste choisie dans la liste deroulante, que la V2 PRESELECTIONNE des que le compte est pose : la liste par defaut du type
///     (:487-491, GetListeParDefaut, ParametrageListeXlsListe.cs:62-73 -- la ligne « LISTE » du type nomme son code) ; sa requete est
///     « SELECT » + les textes SQL de sa composition, dans l'ordre, joints par « , », + le texte de la clause FROM du type (GetSqlOfListe,
///     :78-99 ; la clause FROM y commence par un blanc, GetParametrageListeXlsFromByTypeListe, ParametrageListeXls.cs:44-50) ;
///   - sans liste par defaut, la requete RANGEE du type, PARAMETRAGE_LISTE.PRMLS_REQUETE (:445-447, GetParametrageListeXls par la valeur,
///     ParametrageListe.cs:20-25 ; la ligne LISTEXLS_<type> d'abord, celle du compte) : la V2 y ecrit, a chaque enregistrement du
///     parametrage, la requete de la liste par defaut -- ses champs SELECT ordonnes sur sa clause FROM (OPE_LISTE_XLS_COMPOSITION.cs:351-353,
///     ParametrageListe.SetRequeteByTypeListe, :40-70). Le texte range fait foi, comme pour la V2 : RIG_DEV porte une requete pour SDJ sans
///     aucun champ (lu le 28/11/2026), et la copie de dev, dont l'anonymisation brouille les textes des champs (PRMLX_TEXTE, segment
///     « TEXTE », Outils/Anonymisation/Regles.cs:257), garde PRMLS_REQUETE intacte ;
///   - puis la clause WHERE du comptage (ExcelInstance.cs:38-101, LecteurListesExcel.Comptage.Clause : la periode, les types d'instance,
///     les codes et les cases, en PARAMETRES LIES) et « ORDER BY INSTN_NUM_ROLE » (:103) ; pour AFF, « ##DateExcel## » devient la date de
///     debut (:450 ; une date que la V3 ecrit elle-meme, jj/mm/aaaa) ;
///   - la base de RIG v3 range les tables de RIG v2 dans le schema v2 (Base/migrations/REC-001_transfert.sql:6) : les noms de ses tables
///     dans le texte lu prennent « v2. » (SchemaV2, plus bas) ;
///   - le texte lu s'execute en LECTURE SEULE : GesteEnCours.LireAsync n'admet qu'un SELECT seul (LectureV2.ExigerLecture), dans la
///     transaction du geste.
/// LE CLASSEUR : les noms des colonnes de la requete et ses valeurs (EXECUTE_EXCEL, Program.cs:43-68), mis en forme comme RIG v2
///   (ClasseurExcel.cs) ; le fichier porte le titre (« / » remplace par « - » : un nom de fichier n'en admet pas), l'ecran l'enregistre sur
///   le poste (decision du lot 16 : un export que la V2 fait sur le poste est un fichier rendu par le geste).
/// LA FILE DES EDITIONS (lot 5, decisions des lots 1 et 3 du plan, EditionsV2.SansParametre) : une demande d'edition REPORT_SQL (une
///   requete mise en tableau, DemandeEdition.eTypeGeneration, Edition\DemandeEdition.cs:188-190) par export, au titre de RIG v2, processus
///   LISTEEXCEL, source « Export Excel », sans demande V2 (VALIDER est cache, FORM_LISTEEXCEL.cs:20 : la demande du processus n'est jamais
///   validee). Le libelle de la liste : PRMLS_LIBELLE quand la base porte PARAMETRAGE_LISTE et la ligne du type (RIG_DEV : les sept) ; a
///   defaut celui du type que l'ecran montre (PARAMETRAGE_LISTE_XLS_TYPE_LISTE), comme le comptage, qui ne lit pas non plus PARAMETRAGE_LISTE.
/// REFUS DE LA V3, ou la V2 n'ouvre aucun classeur : une liste par defaut sans colonne (« SELECT  FROM », erreur SQL d'EXECUTE_EXCEL,
///   journalisee sans message, Program.cs:34-36) ; aucune requete rangee (sans ligne PARAMETRAGE_LISTE du type, le compte de la V2 rend -1 et
///   grise « Excel », ExcelInstance.cs:16 ; une requete vide fait echouer le compte, meme effet) ; une requete que SQL Server refuse
///   (gravite 15 ou 16 : syntaxe, table, colonne ou fonction de la V2 que la base de RIG v3 n'a pas, liste sans clause FROM) : l'erreur SQL
///   est nommee ; une requete sans ligne (les jointures du parametrage ecartent ce que le compte retenait) : le message du bouton grise.
/// NON REPRIS (nomme) : le choix d'une AUTRE liste parametree que celle que la V2 preselectionne (l'ecran de la V3 n'a pas de liste
///   deroulante) ; la largeur 17 et le tableau croise sont ceux de la V2, mais Excel n'est pas pilote : il ouvre le fichier enregistre.
/// Trace : famille « demande », l'edition creee, « a cree ».
/// </summary>
internal sealed class EcrivainListesExcel : IEcrivainEcran
{
    public string Procedure => "PROC_LISTEEXCEL";
    public string Ecran => "Export Excel";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur (ModifierEnvois.cs), au mot pres.</summary>
    internal const string Lancer = "Lancer l'export Excel";

    /// <summary>Le code du processus de RIG v2 et la source de la demande d'edition.</summary>
    internal const string Processus = "LISTEEXCEL", Source = "Export Excel";

    internal const string SansComptage =
        "« Lancer l'export Excel » n'est actif qu'après le comptage d'une période : RIG v2 le grise tant qu'aucune ligne n'est comptée.";
    internal const string UnType =
        "RIG v2 exporte une liste à la fois (son écran s'ouvre sur un type de liste) : choisissez le type de liste à exporter.";
    internal const string TropDeLignes =
        "Le nombre d'enregistrements dépasse 65536. L'affichage de ces enregistrements est impossible sous Excel. Veuillez changez vos critères de recherche.";

    internal static string AucuneLigne(string titre) => $"« {titre} » : aucune ligne à exporter, RIG v2 laisse « Excel » grisé.";

    internal static string AucuneColonne(string titre) =>
        $"« {titre} » : la liste par défaut n'a aucune colonne paramétrée (Listes Excel) : RIG v2 n'ouvre aucun classeur.";

    internal static string SansRequete(string titre) =>
        $"« {titre} » : aucune requête n'est paramétrée pour cette liste (Listes Excel) : RIG v2 laisse « Excel » grisé.";

    internal static string NonExecutable(string titre, string erreur) =>
        $"« {titre} » : la requête de la liste (Listes Excel) ne s'exécute pas sur la base de RIG v3 : {erreur}";

    /// <summary>Le nom du fichier : le titre du classeur, sans les caracteres qu'un nom de fichier refuse.</summary>
    internal static string Fichier(string titre) =>
        string.Concat(titre.Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '-' : c)) + ".xlsx";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Lancer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var comptages = geste.Demande.Ids.Select(LecteurListesExcel.Comptage.Lire).ToArray();
        if (comptages.Length == 0 || comptages.Any(c => c is null)) return IssueGeste.Refuser(SansComptage);
        if (comptages.Select(c => c!.Type).Distinct().Count() > 1) return IssueGeste.Refuser(UnType);
        var comptage = comptages[0]!;

        var titre = await TitreAsync(geste, comptage, ct);
        if (titre is null) return IssueGeste.Refuser(SansComptage);
        var (sql, parametres, _) = comptage.Requete();
        int nombre;
        await using (var r = await geste.LireAsync(sql, ct, parametres))
            nombre = await r.ReadAsync(ct) ? Convert.ToInt32(r["Nombre"], CultureInfo.InvariantCulture) : 0;
        if (nombre == 0) return IssueGeste.Refuser(AucuneLigne(titre));
        if (nombre > LecteurListesExcel.PlafondExcel) return IssueGeste.Refuser(TropDeLignes);

        // La requete du classeur (en tete, « LA REQUETE DU CLASSEUR »).
        // fix-ok: cause mesuree le 28/11/2026 -- la requete rebatie depuis les champs (PRMLX_TEXTE) rendait 500 sur la copie de dev
        // (« Incorrect syntax near 'Fmlf goo?r.' », serveur-dev-5121.log) : l'anonymisation y brouille PRMLX_TEXTE ; la V2 execute
        // PRMLS_REQUETE (OPE_RECHERCHE.cs:445-447), intacte dans la copie et seule presente pour SDJ dans RIG_DEV.
        var (requete, refus) = await RequeteAsync(geste, comptage.Type, titre, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var selection = SchemaV2(requete!, await TablesV2Async(geste, ct));
        if (comptage.Type == "AFF") selection = selection.Replace("##DateExcel##", Jour(comptage.Du), StringComparison.Ordinal);
        var (where, parametresWhere, _) = comptage.Clause();
        string[] entetes;
        var lignes = new List<object?[]>();
        try
        {
            await using var r = await geste.LireAsync($"{selection} {where} ORDER BY INSTN_NUM_ROLE", ct, parametresWhere);
            entetes = [.. Enumerable.Range(0, r.FieldCount).Select(r.GetName)];
            while (await r.ReadAsync(ct))
            {
                var valeurs = new object?[r.FieldCount];
                r.GetValues(valeurs!);
                lignes.Add(valeurs);
            }
        }
        catch (SqlException e) when (e.Class is 15 or 16)
        {
            // Le texte range que SQL Server refuse (syntaxe : gravite 15 ; table, colonne ou fonction de la V2 absente de la base de RIG
            // v3, alias sans clause FROM : 16) : refuse, la premiere erreur nommee ; rien n'est ecrit, le socle annule la transaction.
            return IssueGeste.Refuser(NonExecutable(titre, e.Errors[0].Message));
        }
        if (lignes.Count == 0) return IssueGeste.Refuser(AucuneLigne(titre));
        var classeur = ClasseurExcel.Ecrire(titre, entetes, lignes);

        var id = await EditionsV2.DemandeEditionAsync(geste, null, EditionsV2.SansParametre(titre, "REPORT_SQL"), titre, null, null, null, null, ct,
            new Dictionary<string, object?> { ["DMNED_CODE_PROCESSUS"] = Processus, ["DMNED_LIBELLE_SOURCE"] = Source });
        var texteLignes = lignes.Count == 1 ? "1 ligne" : $"{lignes.Count.ToString(CultureInfo.InvariantCulture)} lignes";
        var fichier = Fichier(titre);
        return new IssueGeste.Fait($"« {titre} » ({texteLignes}) : classeur Excel {fichier} enregistré sur le poste ; l'export est aussi placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'export Excel « {titre} »", EditionsV2.Texte(id), "a cree", null,
                new { Document = titre, Liste = comptage.Type, Lignes = lignes.Count, Colonnes = entetes.Length, Fichier = fichier,
                      Generation = "REPORT_SQL", File = "file des éditions" })],
            [EditionsV2.Texte(id)])
        { Fichier = new FichierGeste(fichier, Convert.ToBase64String(classeur)) { EnBase64 = true } };
    }

    /// <summary>
    /// La requete du classeur, texte brut tel qu'en base (en tete) : celle de la liste par defaut du type si elle existe (sa composition
    /// sur la clause FROM du type), sinon PRMLS_REQUETE ; ou le refus (liste par defaut sans colonne, aucune requete rangee).
    /// </summary>
    private static async Task<(string? Requete, string? Refus)> RequeteAsync(GesteEnCours geste, string type, string titre, CancellationToken ct)
    {
        int? liste = null;
        await using (var r = await geste.LireAsync("""
                         SELECT TOP (1) l.PRMLLXLIST_ID_PRMLLXLIST
                         FROM v2.PARAMETRAGE_LISTE_XLS_LISTE AS l
                         JOIN v2.PARAMETRAGE_LISTE_XLS AS d ON d.PRMLX_LIBELLE = l.PRMLLXLIST_CODE AND d.PRMLX_TYPE_LISTE = l.PRMLLXLIST_TYPE
                         WHERE d.PRMLX_TYPE_LISTE = @type AND d.PRMLX_TYPE_TEXTE = 'LISTE'
                         ORDER BY l.PRMLLXLIST_ID_PRMLLXLIST
                         """, ct, new SqlParameter("@type", type)))
            if (await r.ReadAsync(ct)) liste = Convert.ToInt32(r[0], CultureInfo.InvariantCulture);

        if (liste is { } idListe)
        {
            // GetSqlOfListe (ParametrageListeXlsListe.cs:78-99) : les textes des champs de la composition, dans l'ordre, puis la clause FROM.
            var champs = new List<string>();
            await using (var r = await geste.LireAsync("""
                             SELECT c.PRMLX_TEXTE FROM v2.PARAMETRAGE_LISTE_XLS_COMPOSITION AS k
                             JOIN v2.PARAMETRAGE_LISTE_XLS AS c ON c.PRMLX_CODE_CHAMP = k.PRMLLXCMP_CODE_CHAMPS
                             WHERE k.PRMLLXCMP_ID_LISTE = @liste
                             ORDER BY k.PRMLLXCMP_NUM_ORDRE, k.PRMLLXCMP_ID_PRMLLXCMP
                             """, ct, new SqlParameter("@liste", idListe)))
                while (await r.ReadAsync(ct)) champs.Add(r[0] as string ?? "");
            if (champs.Count == 0) return (null, AucuneColonne(titre));
            string? from = null;
            await using (var r = await geste.LireAsync("""
                             SELECT TOP (1) c.PRMLX_TEXTE FROM v2.PARAMETRAGE_LISTE_XLS AS c
                             WHERE c.PRMLX_TYPE_TEXTE = 'FROM' AND c.PRMLX_TYPE_LISTE = @type
                             """, ct, new SqlParameter("@type", type)))
                if (await r.ReadAsync(ct)) from = r[0] as string;
            return ("SELECT " + string.Join(", ", champs) + from, null);
        }

        // La requete rangee du type (OPE_RECHERCHE.cs:445-447).
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRAGE_LISTE", ct)).Contains("PRMLS_REQUETE")) return (null, SansRequete(titre));
        string? requete = null;
        await using (var r = await geste.LireAsync("""
                         SELECT TOP (1) PRMLS_REQUETE FROM v2.PARAMETRAGE_LISTE WHERE PRMLS_VALEUR = @type
                         ORDER BY CASE WHEN PRMLS_LISTE = @liste THEN 0 ELSE 1 END
                         """, ct, new SqlParameter("@type", type), new SqlParameter("@liste", "LISTEXLS_" + type)))
            if (await r.ReadAsync(ct)) requete = r[0] as string;
        return string.IsNullOrWhiteSpace(requete) ? (null, SansRequete(titre)) : (requete, null);
    }

    /// <summary>Les tables et vues du schema v2 de la base du greffe : celles de RIG v2 qu'elle a reprises.</summary>
    internal static async Task<HashSet<string>> TablesV2Async(GesteEnCours geste, CancellationToken ct)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync("SELECT o.name FROM sys.objects AS o WHERE o.schema_id = SCHEMA_ID(N'v2') AND o.type IN ('U', 'V')", ct);
        while (await r.ReadAsync(ct)) tables.Add(r.GetString(0));
        return tables;
    }

    /// <summary>
    /// Un texte SQL de RIG v2 sur la base de RIG v3, ou ses tables sont dans le schema v2 (REC-001_transfert.sql:6) : un nom de
    /// <paramref name="tables"/> -- ni apres un point, ni suivi d'un point ou d'une parenthese, ni apres AS (un alias) -- prend « v2. » ;
    /// « dbo.&lt;table de v2&gt; » devient « v2.&lt;table&gt; » (« dbo.APPEL_AFFAIRE.APPAF_ID_ADNC » aussi). Un nom suivi d'un point
    /// (« JUGE.JUG_NOM ») reste tel quel : il designe la table de la clause FROM, qui s'y nomme toujours ainsi. Litteraux, [noms], "noms" et
    /// commentaires ne changent pas ; un nom qui n'est pas une table de v2 non plus (une fonction dbo.* de la V2 reste introuvable : refus).
    /// </summary>
    internal static string SchemaV2(string sql, IReadOnlySet<string> tables)
    {
        var sb = new StringBuilder(sql.Length + 64);
        var motPrecedent = "";
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c is '\'' or '[' or '"')
            {
                var fin = c == '[' ? ']' : c;
                var j = i + 1;
                while (j < sql.Length)
                {
                    if (sql[j] != fin) { j++; continue; }
                    if (j + 1 < sql.Length && sql[j + 1] == fin) { j += 2; continue; }
                    break;
                }
                j = Math.Min(j + 1, sql.Length);
                sb.Append(sql, i, j - i);
                i = j;
                motPrecedent = "";
                continue;
            }
            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                var j = sql.IndexOf('\n', i);
                j = j < 0 ? sql.Length : j;
                sb.Append(sql, i, j - i);
                i = j;
                continue;
            }
            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var j = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                j = j < 0 ? sql.Length : j + 2;
                sb.Append(sql, i, j - i);
                i = j;
                continue;
            }
            if (char.IsLetter(c) || c is '_' or '@' or '#')
            {
                var j = i + 1;
                while (j < sql.Length && (char.IsLetterOrDigit(sql[j]) || sql[j] is '_' or '@' or '#' or '$')) j++;
                var mot = sql[i..j];
                var apresPoint = DernierVisible(sb) == '.';
                var suivant = j < sql.Length ? sql[j] : '\0';
                var prochain = ProchainVisible(sql, j);
                if (!apresPoint && suivant == '.' && string.Equals(mot, "dbo", StringComparison.OrdinalIgnoreCase)
                    && tables.Contains(MotA(sql, j + 1)))
                    sb.Append("v2");
                else if (!apresPoint && c is not ('@' or '#') && prochain != '.' && suivant != '(' && tables.Contains(mot)
                         && !string.Equals(motPrecedent, "AS", StringComparison.OrdinalIgnoreCase))
                    sb.Append("v2.").Append(mot);
                else
                    sb.Append(mot);
                motPrecedent = mot;
                i = j;
                continue;
            }
            sb.Append(c);
            if (!char.IsWhiteSpace(c)) motPrecedent = "";
            i++;
        }
        return sb.ToString();
    }

    private static char DernierVisible(StringBuilder sb)
    {
        for (var k = sb.Length - 1; k >= 0; k--) if (!char.IsWhiteSpace(sb[k])) return sb[k];
        return '\0';
    }

    private static char ProchainVisible(string s, int depuis)
    {
        for (var k = depuis; k < s.Length; k++) if (!char.IsWhiteSpace(s[k])) return s[k];
        return '\0';
    }

    private static string MotA(string s, int depuis)
    {
        var j = depuis;
        while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++;
        return s[depuis..j];
    }

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Le titre du classeur de RIG v2 (en tete) ; null si le type n'est declare nulle part dans la base.</summary>
    private static async Task<string?> TitreAsync(GesteEnCours geste, LecteurListesExcel.Comptage comptage, CancellationToken ct)
    {
        string? libelle = null;
        if ((await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRAGE_LISTE", ct)).Contains("PRMLS_LIBELLE"))
            await using (var r = await geste.LireAsync("SELECT TOP (1) PRMLS_LIBELLE FROM v2.PARAMETRAGE_LISTE WHERE PRMLS_VALEUR = @type", ct,
                             new SqlParameter("@type", comptage.Type)))
                if (await r.ReadAsync(ct) && r[0] is string lu && lu.Trim().Length > 0) libelle = lu.Trim();
        if (libelle is null)
            await using (var r = await geste.LireAsync("SELECT PRMLLXCMP_LIBELLE FROM v2.PARAMETRAGE_LISTE_XLS_TYPE_LISTE WHERE PRMLLXTYP_CODE = @type", ct,
                             new SqlParameter("@type", comptage.Type)))
                if (await r.ReadAsync(ct) && r[0] is string lu) libelle = lu.Trim();
        if (libelle is null) return null;
        return comptage.Type == "AFF" ? $"{libelle} jusqu'au {Jour(comptage.Du)}"
             : $"{libelle} du {Jour(comptage.Du)}{(comptage.FinSaisie ? $" au {Jour(comptage.Au)}" : "")}";
    }
}

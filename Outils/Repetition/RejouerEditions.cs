using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LES EDITIONS A LA DEMANDE DE RIG v2 DANS LA V3 (lot 24 du plan-9ec7f16d, 23/12/2026) : les registres du RCS (REGR), le certificat de parution au BODACC et sa liste (BODCP, LBODCP), le retour du
/// casier (TRCJNRET). Dans un jeu a soi (demandes-a-soi), le geste de l'ecran V3 est joue par la route du serveur sur les memes objets, et chaque ligne ecrite est comparee a celle de RIG v2.
/// Ce que RIG v2 n'a pas garde : les bornes d'un registre non certifie (la demande ne les porte pas ; elles ne changent aucune ligne) -- le rejeu prend la veille ; les casiers d'une liste (ils sont dans le
/// fichier du service) -- ceux revenus dans les dix minutes d'avant, a l'etat qu'ils avaient.
/// LA NOTE compte les demandes sans ecart ; chaque ecart est ecrit.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Ce que l'impression pose apres le geste sur une ligne d'edition et son lot, et les drapeaux du poste.</summary>
    private const string SansImpression = "LGEDT_CODE_MODELE_DOC, LGEDT_TRANSMISSION, LGEDT_NUM_ORDRE, LGEDT_NOMBRE, LGEDT_DIFFERE, LGEDT_SCEAU, LGEDT_RECTO_VERSO, LGEDT_IMP_BAC, LGEDT_REGLE_DESTINATAIRE, LGEDT_CERTIFICAT_ELECTRONIQUE, LGEDT_EST_PDF";

    // Des proprietes, pas des champs : l'ordre d'initialisation d'une classe « partial » suit celui des fichiers, et celui-ci passe avant RejouerFormalite.cs, dont il lit les tables.
    private static Table LignesPosees => Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_NUM_ORDRE") with
    {
        V2 = SansImpression + " FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d", V3 = SansImpression + " FROM {LIGNE_EDITION} WHERE LGEDT_ID_DMND = @d",
    };

    /// <summary>La file ou part le destinataire se compare par son nom ; « transmis » vient apres.</summary>
    private static string DestinataireEtFile(string s) => "i.*, (SELECT " + (s == "dbo" ? "f.FLEDT_NOM_RIG FROM dbo.TRAITEMENT_EDITION AS t JOIN dbo.FILE_EDITION AS f ON f.FLEDT_ID_FLEDT = t.TRTED_ID_FLEDT WHERE t.TRTED_ID_TRTED"
            : "f.Code FROM edi.Impression AS t JOIN edi.FileImpression AS f ON f.Id = t.IdFileImpression WHERE t.Id") + " = i.INFDS_ID_TRTED) AS NOM_FILE "
        + $"FROM {s}.INFO_DESTINATAIRE AS i WHERE i.INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM {s}.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d)";

    private static Table[] TablesEdition =>
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        // Ce que la demande vise : la comparaison des lignes ecarte les identifiants.
        Meme("VISE", "", "CATEGORIE") with
        {
            V2 = "DMND_ID_CTGR AS CATEGORIE, DMND_ID_ACTRC AS ACTION, DMND_ID_DSRCS AS DOSSIER, CASE WHEN DMND_CODE_PROSS = 'BODCP' THEN DMND_ID_AUTRE END AS NON_INSCRIT, CASE WHEN DMND_ID_AFFRE IS NULL THEN 0 ELSE 1 END AS AFFAIRE FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d",
            V3 = "DMND_ID_CTGR AS CATEGORIE, DMND_ID_ACTRC AS ACTION, DMND_ID_DSRCS AS DOSSIER, CASE WHEN DMND_CODE_PROSS = 'BODCP' THEN DMND_ID_AUTRE END AS NON_INSCRIT, CASE WHEN DMND_ID_AFFRE IS NULL THEN 0 ELSE 1 END AS AFFAIRE FROM {DEMANDE} WHERE DMND_ID_DMND = @d",
        },
        Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
        LignesPosees,
        Meme("INFO_DESTINATAIRE", "", "INFDS_ID_INFDS") with { V2 = DestinataireEtFile("dbo"), V3 = DestinataireEtFile("v2") },
    ];

    /// <summary>Le registre des procedures collectives : pas de ligne « lot 1 », sa demande d'edition porte la requete et le titre. Se retirent : le numero de demande ; DMNED_IMPRESSION, que
    /// l'apercu remplit apres le geste (vrai si et seulement si l'agent a imprime : 49 et 37 des 86 demandes depuis 2025) ; le nombre de procedures du titre, verifie a part (NombreDePcAsync). Les dates perdent leurs
    /// barres : celle du jour de la demande, sinon, se masque.</summary>
    private static string RegistrePc(string s) => $"""
        e.DMNED_CODE_MAQUETTE, e.DMNED_TYPE_GENERATION, e.DMNED_LIBELLE_DOCUMENT, e.DMNED_MEDIA, e.DMNED_LOT, e.DMNED_ETAT_EMISSION, e.DMNED_NOMBRE_EXEMPLAIRE, e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_PAPIER_TRAME, e.DMNED_TYPE_PAPIER,
        e.DMNED_AGRAFAGE, e.DMNED_RECTO_VERSO, e.DMNED_AFF_AVANT_IMPRESSION, e.DMNED_GROUPAGE_AUTOMATIQUE, e.DMNED_RESUME, e.DMNED_READ_ONLY, e.DMNED_ENVOI_PAR_MAIL,
        STUFF(x.P, CHARINDEX('Listedes', x.P) + 8, CHARINDEX('proc', x.P, CHARINDEX('Listedes', x.P)) - CHARINDEX('Listedes', x.P) - 8, '') AS PARAMETRES
        FROM {s}.DEMANDE_EDITION AS e JOIN {(s == "v2" ? "{DEMANDE}" : s + ".DEMANDE")} AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
        CROSS APPLY (SELECT REPLACE(REPLACE(REPLACE(REPLACE(CONVERT(nvarchar(max), e.DMNED_PARAMETRE_GENERATION), d.DMND_NUM_DEMANDE, ''), ' ', ''), '&gt;', '>'), '/', '') AS P) AS x WHERE e.DMNED_ID_DMND = @d
        """;

    private const string RegistreV2 = """
        r.RGAUT_MIN AS PREMIER, r.RGAUT_MAX AS DERNIER, CONVERT(varchar(30), r.RGAUT_DATE_MIN, 121) AS DEBUT, CONVERT(varchar(30), r.RGAUT_DATE_MAX, 121) AS FIN, LEN(r.RGAUT_NUM_REGISTRE) AS LONGUEUR_NUMERO,
        (SELECT COUNT(*) FROM dbo.INSCRIPTION_RCS WHERE INSRC_ID_RGAUT = r.RGAUT_ID_RGAUT) AS FORMALITES FROM dbo.REGISTRE_AUTHENTIQUE AS r
        WHERE r.RGAUT_ID_LGEDT IN (SELECT LGEDT_ID_LGEDT FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d)
        """,
        RegistreV3 = """
        r.Premier AS PREMIER, r.Dernier AS DERNIER, CONVERT(varchar(30), r.Du, 121) AS DEBUT, CONVERT(varchar(30), r.Au, 121) AS FIN, LEN(r.Numero) AS LONGUEUR_NUMERO,
        (SELECT COUNT(*) FROM rcs.InscriptionRegistre WHERE IdRegistreAuthentique = r.Id) AS FORMALITES FROM rcs.RegistreAuthentique AS r
        WHERE r.IdLigneEdition IN (SELECT LGEDT_ID_LGEDT FROM {LIGNE_EDITION} WHERE LGEDT_ID_DMND = @d)
        """;

    private static Table[] TablesRegistre =>
    [
        .. TablesEdition,
        new("REGISTRE_AUTHENTIQUE", RegistreV2, RegistreV3, "PREMIER"),
    ];

    /// <summary>Le processus : l'ecran V3 qui le fait, son droit, ses tables.</summary>
    private static Dictionary<string, (string Ecran, string Droit, Table[] Tables)> Editions => new()
    {
        ["REGR"] = ("PROC_REGR", "REGR", TablesRegistre), ["BODCP"] = ("PROC_BODCP", "BODCP", TablesEdition), ["LBODCP"] = ("PROC_BODCP", "BODCP", TablesEdition), ["TRCJNRET"] = ("PROC_TRCJNRET", "TRCJNRET", TablesEdition),
        ["REGE"] = ("PROC_REGR", "REGE", TablesEdition), ["VCJNETAT"] = ("PROC_REGR", "VCJNETAT", TablesEdition),
        ["LISTEPC"] = ("PROC_LISTEPC", "LISTEPC", [.. TablesEdition, new("DEMANDE_EDITION", RegistrePc("dbo"), RegistrePc("v2"), "DMNED_CODE_MAQUETTE")]),
        // Le courrier vide passe par la route des courriers d'un dossier, pas par un ecran genere.
        ["COURRIER"] = ("", "COURRIER", TablesEdition),
    };

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> EditionsAsync(IReadOnlyCollection<int> demandes, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (!File.Exists(fichier) || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI (demandes-a-soi), pas celui de tous.");
            return 2;
        }
        var jeu = JsonDocument.Parse(await File.ReadAllTextAsync(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur"))
        {
            sortie.WriteLine($"Refuse : le jeu est sur {J("serveur")}, RIGV3_SQL vise {chaine.DataSource} (un SQL Server de ce poste).");
            return 2;
        }
        // La source : RIG_DEV, lue seulement (la copie du jeu n'a ni les registres, ni les casiers).
        await using var v2 = new SqlConnection(source ?? "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.DonneesDev");
        await v2.OpenAsync();
        await using var v3 = new SqlConnection(new SqlConnectionStringBuilder(chaine.ConnectionString) { InitialCatalog = J("baseV3") }.ConnectionString);
        await v3.OpenAsync();
        // RIG_DEV porte le code du greffe d'essai d'Amitel (9995) ; ces demandes sont celles du greffe du jeu.
        await ExecuterSqlAsync(v3, "UPDATE ref.InformationGreffe SET CodeGreffe = @g WHERE CodeGreffe <> @g", ("@g", J("greffe")));
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var (pire, sansEcart, refusees, identiques, comparees) = (0, 0, 0, 0, 0);
        foreach (var id in demandes)
        {
            var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", id))).SingleOrDefault();
            if (d is null || !Editions.TryGetValue(T(d, "DMND_CODE_PROSS"), out var e)) { sortie.WriteLine($"{id} : absente de la source, ou pas une edition que cet outil rejoue"); pire = Math.Max(pire, 2); continue; }
            var code = T(d, "DMND_CODE_PROSS");
            var agent = (await LireAsync(v3, "SELECT TOP (1) c.CompteWindows AS n FROM soc.Compte AS c JOIN soc.Droit AS r ON r.IdCompte = c.Id WHERE r.Fonction = @f AND c.Desactive = 0 AND c.IdService IS NOT NULL ORDER BY c.CompteWindows", ("@f", e.Droit))).SingleOrDefault();
            if (agent is null) { sortie.WriteLine($"Refuse : aucun compte du jeu n'a {e.Droit}."); return 2; }
            http.DefaultRequestHeaders.Remove("X-RigV3-Compte");
            http.DefaultRequestHeaders.Add("X-RigV3-Compte", T(agent, "n"));
            var modeles = (await LireAsync(v2, "SELECT LGEDT_CODE_MODELE_DOC AS m FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d ORDER BY LGEDT_NUM_ORDRE", ("@d", id))).Select(x => T(x, "m")).ToList();
            sortie.WriteLine($"{code} {id} du {d["DMND_DATE_CREATION"]:dd/MM/yyyy HH:mm}, « {T(d, "DMND_NOM")} », {string.Join(" ", modeles)}");
            if (code == "COURRIER")
            {
                var ecrit = await http.PostAsJsonAsync(RigV3.Contrats.Socle.RoutesCourriers.EcrirePour(J("greffe")),
                    new RigV3.Contrats.Socle.DemandeCourrier(RigV3.Contrats.Socle.RoutesCourriers.EntiteDossierRcs, T(d, "DMND_ID_DSRCS"), RigV3.Contrats.Socle.RoutesCourriers.CodeCourrierVide, null, null), json);
                var lu = await ecrit.Content.ReadAsStringAsync();
                if (!ecrit.IsSuccessStatusCode || JsonSerializer.Deserialize<ResultatGeste>(lu, json) is not { Fait: true } fait) { sortie.WriteLine($"  REFUSE par la V3 ({(int)ecrit.StatusCode}) : {Regex.Unescape(lu)}"); refusees++; pire = Math.Max(pire, 1); continue; }
                sortie.WriteLine("  " + fait.Message);
                var posee = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND = @i", ("@i", int.Parse(fait.Ids[0], CultureInfo.InvariantCulture)))).Single();
                var (b, t) = await ComparerGuichetAsync(v2, v3, d, posee, e.Tables, sortie);
                sortie.WriteLine($"  {b} ligne(s) identique(s) sur {t}");
                (identiques, comparees) = (identiques + b, comparees + t);
                if (b == t) sansEcart++; else pire = Math.Max(pire, 4);
                continue;
            }
            var geste = code switch
            {
                "REGR" => await GesteRegistreAsync(v2, v3, d, modeles, sortie),
                "REGE" or "VCJNETAT" => await GesteSelectionAsync(v2, v3, d, code, sortie),
                "LISTEPC" => await GesteRegistrePcAsync(v2, v3, d, sortie),
                "TRCJNRET" => await GesteCasierAsync(v2, v3, d, modeles[0], sortie),
                _ => await GesteParutionAsync(v2, v3, d, code, sortie),
            };
            if (geste is null) { pire = Math.Max(pire, 2); continue; }
            var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), e.Ecran), geste, json);
            var texte = await reponse.Content.ReadAsStringAsync();
            var r = reponse.IsSuccessStatusCode ? JsonSerializer.Deserialize<ResultatGeste>(texte, json) : null;
            if (r is not { Fait: true }) { sortie.WriteLine($"  REFUSE par la V3 ({(int)reponse.StatusCode}) : {Regex.Unescape(texte)}"); refusees++; pire = Math.Max(pire, 1); continue; }
            sortie.WriteLine("  " + r.Message);
            if (code == "LISTEPC" && await NombreDePcAsync(v2, id) is var attendu && !r.Message.Contains($" : {attendu} procédure(s)", StringComparison.Ordinal))
            {
                sortie.WriteLine($"  ECART : la requete de RIG v2 rend aujourd'hui {attendu} procedure(s)");
                pire = Math.Max(pire, 4);
                continue;
            }
            if (code == "VCJNETAT" && (await LireAsync(v2, "SELECT s.SLCTN_NOMBRE AS n FROM dbo.LIGNE_EDITION AS l JOIN dbo.PRECISER_SELECTION AS x ON x.X_SLCTN_ID_LGEDT = l.LGEDT_ID_LGEDT JOIN dbo.SELECTION AS s ON s.SLCTN_ID_SLCTN = x.X_SLCTN_ID_SLCTN WHERE l.LGEDT_ID_DMND = @d", ("@d", id))).FirstOrDefault() is { } liste
                && !r.Message.Contains($", {T(liste, "n")} casier(s)", StringComparison.Ordinal))
            {
                sortie.WriteLine($"  ECART : la liste de RIG v2 a {T(liste, "n")} casier(s)");
                pire = Math.Max(pire, 4);
                continue;
            }
            // Le geste peut poser plusieurs demandes (les reponses et les agents commerciaux sans casier) : celle du meme modele.
            var ecrite = (await LireAsync(v3, $"SELECT TOP (1) d.* FROM {{DEMANDE}} AS d LEFT JOIN {{LIGNE_EDITION}} AS l ON l.LGEDT_ID_DMND = d.DMND_ID_DMND WHERE d.DMND_ID_DMND IN ({string.Join(", ", r.Ids)}) AND ISNULL(l.LGEDT_CODE_MODELE_DOC, '') = @m", ("@m", modeles.FirstOrDefault() ?? ""))).SingleOrDefault();
            if (ecrite is null) { sortie.WriteLine($"  ECART : aucune demande {modeles.FirstOrDefault() ?? code} posee par la V3"); pire = Math.Max(pire, 4); continue; }
            var (bonnes, total) = await ComparerGuichetAsync(v2, v3, d, ecrite, e.Tables, sortie);
            sortie.WriteLine($"  {bonnes} ligne(s) identique(s) sur {total}");
            (identiques, comparees) = (identiques + bonnes, comparees + total);
            if (bonnes == total) sansEcart++; else pire = Math.Max(pire, 4);
        }
        sortie.WriteLine(FormattableString.Invariant($"NOTE : {sansEcart} demande(s) sans ecart sur {demandes.Count}, {refusees} refusee(s) ; {identiques} ligne(s) identique(s) sur {comparees}"));
        return pire;
    }

    /// <summary>Le registre : le meme choix ; le certifie, sur les formalites de RIG v2 (toutes celles de la fin du precedent a la fin du dernier jour), le registre precedent remis en dernier.</summary>
    private static async Task<GesteEcran?> GesteRegistreAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, List<string> modeles, TextWriter sortie)
    {
        static string Jour(DateTime t) => t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        static GesteEcran Geste(string registre, params (string, string)[] etendue)
            => new(TypeGeste.Creer, [], etendue.Append(("Registre › Registre à éditer", registre)).ToDictionary(x => x.Item1, x => x.Item2));
        var veille = Jour(((DateTime)d["DMND_DATE_CREATION"]!).AddDays(-1));
        if (modeles.Contains("LCHRORC_1_IMP")) return Geste("Registre chronologique", ("Étendue › Date de début", veille));
        if (modeles.Contains("PDAS_1_IMP")) return Geste("Registre des dépôts d'actes", ("Étendue › Date de début", veille));
        if (modeles.Contains("PDCA_1_IMP")) return Geste("Registre des dépôts de comptes", ("Étendue › Date de début", veille));
        // Les arrivees des formalites : le nom de la demande dit ses dates.
        if (modeles.Contains("LRDADF_1_IMP") && Regex.Match(T(d, "DMND_NOM"), @"du (\d\d)/(\d\d)/(\d{4}) au (\d\d)/(\d\d)/(\d{4})") is { Success: true } m)
            return Geste("Registre des arrivées des formalités", ("Étendue › Date de début", $"{m.Groups[3]}-{m.Groups[2]}-{m.Groups[1]}"), ("Étendue › Date de fin", $"{m.Groups[6]}-{m.Groups[5]}-{m.Groups[4]}"));
        if (!modeles.Contains("LCHRORC_3_IMP")) { sortie.WriteLine("  ce registre n'est pas dans la V3"); return null; }
        var r = (await LireAsync(v2, "SELECT r.* FROM dbo.REGISTRE_AUTHENTIQUE AS r JOIN dbo.LIGNE_EDITION AS l ON l.LGEDT_ID_LGEDT = r.RGAUT_ID_LGEDT WHERE l.LGEDT_ID_DMND = @d", ("@d", d["DMND_ID_DMND"]))).SingleOrDefault();
        if (r is null) { sortie.WriteLine("  RIG v2 n'a plus le registre de cette demande"); return null; }
        var (debut, fin) = ((DateTime)r["RGAUT_DATE_MIN"]!, (DateTime)r["RGAUT_DATE_MAX"]!);
        // Le registre « precedent » recoit les formalites des registres suivants, retires, et celles que la V3 ne doit pas certifier.
        await ExecuterSqlAsync(v3, """
            IF NOT EXISTS (SELECT 1 FROM rcs.RegistreAuthentique WHERE Numero = 'precedent') INSERT INTO rcs.RegistreAuthentique (Numero) VALUES ('precedent');
            UPDATE rcs.RegistreAuthentique SET Du = @m, Au = @m WHERE Numero = 'precedent';
            DECLARE @p int = (SELECT Id FROM rcs.RegistreAuthentique WHERE Numero = 'precedent');
            UPDATE rcs.InscriptionRegistre SET IdRegistreAuthentique = @p WHERE (DateFormalite >= @m AND DateFormalite < @f AND IdRegistreAuthentique IS NULL)
                OR IdRegistreAuthentique IN (SELECT Id FROM rcs.RegistreAuthentique WHERE Au >= @m AND Id <> @p);
            DELETE FROM rcs.RegistreAuthentique WHERE Au >= @m AND Id <> @p;
            """, ("@m", debut), ("@f", fin.Date.AddDays(1)));
        // Les formalites de la periode, certifiees ou non par un autre registre ; leur dossier : un du jeu, du meme type (seul le type compte ici).
        var formalites = await LireAsync(v2, """
            SELECT i.INSRC_ID_INSRC AS i, i.INSRC_NUM_CHRONO AS n, i.INSRC_TYPE_INS_RCS AS t, CONVERT(varchar(30), i.INSRC_DATE_FORMALITE, 121) AS j, CASE WHEN i.INSRC_ID_RGAUT IS NULL OR i.INSRC_ID_RGAUT = @r THEN 1 ELSE 0 END AS libre, MIN(s.DSSRC_TYPE_RCS) AS rcs
            FROM dbo.INSCRIPTION_RCS AS i JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_INSRC = i.INSRC_ID_INSRC JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS
            WHERE i.INSRC_DATE_FORMALITE >= @m AND i.INSRC_DATE_FORMALITE < @f GROUP BY i.INSRC_ID_INSRC, i.INSRC_NUM_CHRONO, i.INSRC_TYPE_INS_RCS, i.INSRC_DATE_FORMALITE, i.INSRC_ID_RGAUT
            """, ("@r", r["RGAUT_ID_RGAUT"]), ("@m", debut), ("@f", fin.Date.AddDays(1)));
        foreach (var f in formalites)
            await ExecuterSqlAsync(v3, """
                DECLARE @p int = (SELECT Id FROM rcs.RegistreAuthentique WHERE Numero = 'precedent');
                IF EXISTS (SELECT 1 FROM rcs.InscriptionRegistre WHERE Id = @i) UPDATE rcs.InscriptionRegistre SET IdRegistreAuthentique = CASE WHEN @libre = 0 THEN @p END WHERE Id = @i;
                ELSE
                BEGIN
                    SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
                    INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite, IdRegistreAuthentique) VALUES (@i, @n, @t, CONVERT(datetime, @j, 121), CASE WHEN @libre = 0 THEN @p END);
                    SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
                    INSERT INTO rcs.Action (CodeProcessus, EtatAction, IdInscriptionRegistre, IdDossier) SELECT 'REJEU', '3', @i, MIN(Id) FROM rcs.Dossier WHERE TypeRcs = @s;
                END
                """, ("@i", f["i"]), ("@n", f["n"]), ("@t", f["t"]), ("@j", f["j"]), ("@libre", f["libre"]), ("@s", f["rcs"]));
        sortie.WriteLine($"  {formalites.Count} formalite(s) dans la periode, registre {T(r, "RGAUT_NUM_REGISTRE")}");
        return Geste("Registre des formalités certifié", ("Étendue › Date de fin", Jour(fin)));
    }

    /// <summary>Combien de procedures la requete de RIG v2, rejouee telle quelle, rend aujourd'hui : des procedures ont ete corrigees depuis la demande, le nombre de son titre ne se compare plus.</summary>
    private static async Task<int> NombreDePcAsync(SqlConnection v2, int demande)
    {
        var parametre = (await LireAsync(v2, "SELECT CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) AS p FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", demande))).Single();
        return (await LireAsync(v2, (string?)System.Xml.Linq.XElement.Parse(T(parametre, "p")).Attribute("SQL") ?? "")).Count;
    }

    /// <summary>Le registre des procedures collectives : le meme choix, lu dans la requete de RIG v2, sur ses procedures (la copie du jeu n'en a qu'une partie).</summary>
    private static async Task<GesteEcran?> GesteRegistrePcAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, TextWriter sortie)
    {
        var parametre = (await LireAsync(v2, "SELECT CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) AS p FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", d["DMND_ID_DMND"]))).SingleOrDefault();
        string P(string cle) => (string?)System.Xml.Linq.XElement.Parse(T(parametre!, "p")).Attribute(cle) ?? "";
        // Le titre dit les dates et le type ; la requete, l'organe.
        if (parametre is null || Regex.Match(P("TITREETAT"), @"collectives du (\d\d/\d\d/\d{4}) au (\d\d/\d\d/\d{4}).* - (.+?)\s*$", RegexOptions.Singleline) is not { Success: true } m)
        {
            sortie.WriteLine("  cette recherche n'est pas dans la V3");
            return null;
        }
        DateTime Jour(int n) => DateTime.ParseExact(m.Groups[n].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture);
        var organe = Regex.Match(P("SQL"), @"Fonction_PC = '(\w+)'( OR)?.*?_ABREGE = '((?:[^']|'')*)'", RegexOptions.Singleline);
        var c = (Type: m.Groups[3].Value, Du: Jour(1), Au: Jour(2), Fonction: !organe.Success ? "" : organe.Groups[2].Success ? "RDC-MDJ-LIQ" : organe.Groups[1].Value, Abrege: organe.Groups[3].Value.Replace("''", "'", StringComparison.Ordinal));
        // Toutes les procedures qui ont une date dans la periode, avec leurs organes : la V3 y choisit elle-meme.
        string[] dates = ["OUVERTURE", "SOLUTION", "SAUVEGARDE", "CLOTURE", "RETABL_PROF", "TRAITEMENT_SORTIE_CRISE"];
        var periode = string.Join(" OR ", dates.Select(x => $"PRCLL_DATE_{x} BETWEEN @du AND @au"));
        var pc = $"SELECT PRCLL_ID_PRCLL FROM dbo.PROCEDURE_COLLECTIVE WHERE {periode}";
        (string, object?)[] bornes = [("@du", c.Du), ("@au", c.Au)];
        await ApporterAsync(v2, v3, "PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", periode, bornes);
        await ApporterAsync(v2, v3, "JUGE", "JUG_ID_JUG", $"JUG_ID_JUG IN (SELECT ETJCM_ID_JUG FROM dbo.ETRE_JUGE_COMM WHERE ETJCM_ID_PRCLL IN ({pc}))", bornes);
        await ApporterAsync(v2, v3, "MANDATAIRE_PC", "MNDPC_ID_MNDPC", $"MNDPC_ID_MNDPC IN (SELECT GRRPC_ID_MNDPC FROM dbo.GERER_PC WHERE GRRPC_ID_PRCLL IN ({pc}))", bornes);
        await ApporterAsync(v2, v3, "ETRE_JUGE_COMM", "ETJCM_ID_ETJCM", $"ETJCM_ID_PRCLL IN ({pc})", bornes);
        await ApporterAsync(v2, v3, "GERER_PC", "GRRPC_ID_GRRPC", $"GRRPC_ID_PRCLL IN ({pc})", bornes);
        var evenements = c.Type switch
        {
            "Tous" => "Tous les événements", "Clôture" => "Clôtures", "RJ-LIJI" => "Ouvertures en redressement ou liquidation", "LJ" => "Liquidations après redressement", "RJ-LIJI-LJ" => "Ouvertures et liquidations",
            "RJ-LIJI-LJ-PLAN" => "Ouvertures, liquidations et plans", "Plans" => "Plans", "Sauvegarde" => "Sauvegardes", "RJ-LIJI-SAUV" => "Ouvertures et sauvegardes", "Rétablissement professionnel" => "Rétablissements professionnels", _ => "Traitements de sortie de crise",
        };
        var valeurs = new Dictionary<string, string>
        {
            ["Procédures › Événements"] = evenements, ["Procédures › Date de début"] = c.Du.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["Procédures › Date de fin"] = c.Au.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        if (c.Fonction.Length > 0)
        {
            valeurs["Juge ou mandataire › Fonction"] = c.Fonction switch { "JCT" => "Juge-commissaire titulaire", "JCS" => "Juge-commissaire suppléant", "ADJ" => "Administrateur judiciaire", "CEP" => "Commissaire à l'exécution du plan", "COP" => "Commissaire-priseur", _ => "Mandataire ou liquidateur" };
            valeurs["Juge ou mandataire › Nom ou abrégé"] = c.Abrege;
        }
        return new GesteEcran(TypeGeste.Creer, [], valeurs);
    }

    /// <summary>Les annonces : celle de l'action du certificat ; pour la liste, celles des certificats que le service a poses a sa suite.</summary>
    private static async Task<GesteEcran?> GesteParutionAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, string code, TextWriter sortie)
    {
        var annonces = await LireAsync(v2, code == "BODCP"
            ? "SELECT ACTRC_ID_BDCRC AS i, ACTRC_ID_ACTRC AS a FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a"
            : """
              SELECT a.ACTRC_ID_BDCRC AS i, a.ACTRC_ID_ACTRC AS a FROM dbo.DEMANDE AS b JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_ACTRC = b.DMND_ID_ACTRC
              WHERE b.DMND_CODE_PROSS = 'BODCP' AND b.DMND_NOM_UTILISATEUR = @u AND b.DMND_DATE_CREATION BETWEEN @j AND DATEADD(second, 120, @j) ORDER BY b.DMND_ID_DMND
              """, code == "BODCP" ? [("@a", d["DMND_ID_ACTRC"])] : [("@u", d["DMND_NOM_UTILISATEUR"]), ("@j", d["DMND_DATE_CREATION"])]);
        if (annonces.Count == 0) { sortie.WriteLine("  aucune annonce retrouvee"); return null; }
        foreach (var a in annonces)
        {
            // Ce qui a suivi le certificat de RIG v2, lui compris, mis de cote : son adresse ne doit pas servir de source au notre ; un certificat anterieur, lui, en est une pour RIG v2 aussi.
            await ExecuterSqlAsync(v3, "DELETE FROM rcs.DemandeObjet WHERE IdDemande >= @d AND IdAction = @a AND Role = 'Principal'", ("@d", d["DMND_ID_DMND"]), ("@a", a["a"]));
            // Un rejeu precedent a pu mettre de cote un certificat plus ancien de la meme annonce : il reprend son action, sinon le resultat depend de l'ordre des rejeux.
            foreach (var avant in await LireAsync(v2, "SELECT DMND_ID_DMND AS i FROM dbo.DEMANDE WHERE DMND_ID_ACTRC = @a AND DMND_ID_DMND < @d", ("@a", a["a"]), ("@d", d["DMND_ID_DMND"])))
                await ExecuterSqlAsync(v3, "INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, IdAction) SELECT @i, 'Action', 'Principal', @a WHERE NOT EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdDemande = @i AND Nature = 'Action' AND Role = 'Principal')", ("@a", a["a"]), ("@i", avant["i"]));
            // Les demandes d'edition de la formalite et leur destinataire, que la copie du jeu n'a pas : l'adresse du certificat s'y lit.
            const string editions = "DMNED_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_ACTRC = @a AND DMND_ID_DMND < @d)";
            await ApporterAsync(v2, v3, "INFO_DESTINATAIRE", "INFDS_ID_INFDS", $"INFDS_ID_INFDS IN (SELECT DMNED_ID_INFDS FROM dbo.DEMANDE_EDITION WHERE {editions})", ("@a", a["a"]), ("@d", d["DMND_ID_DMND"]));
            await ApporterAsync(v2, v3, "DEMANDE_EDITION", "DMNED_ID_DMNED", editions, ("@a", a["a"]), ("@d", d["DMND_ID_DMND"]));
        }
        return new GesteEcran(TypeGeste.Agir, [.. annonces.Select(a => T(a, "i"))], new Dictionary<string, string>()) { Nom = code == "BODCP" ? "Éditer les certificats" : "Éditer la liste" };
    }

    /// <summary>Les casiers revenus avant la demande ; ceux de la liste des rejets, a l'etat « rejet » qu'ils avaient (ils sont corriges depuis).</summary>
    private static async Task<GesteEcran?> GesteCasierAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, string modele, TextWriter sortie)
    {
        const string revenus = "CSRJD_RETOUR_CJN BETWEEN DATEADD(second, -600, @j) AND @j";
        var casiers = (await LireAsync(v2, $"SELECT CSRJD_ID_CSRJD AS i, CSRJD_CODE_MOTIF AS m FROM dbo.CASIER_JUDICIAIRE WHERE {revenus} ORDER BY CSRJD_ID_CSRJD", ("@j", d["DMND_DATE_CREATION"])))
            .Where(c => modele != "ACSCJN_1_IMP" || T(c, "m") == "IRAC").Take(modele == "ACJNREJET_1_IMP" ? 1 : int.MaxValue).ToList();
        if (casiers.Count == 0) { sortie.WriteLine("  aucun casier revenu retrouve"); return null; }
        // Ceux que la copie du jeu n'a pas : la demande et le nom qu'elle a envoye. Son action seulement si la copie l'a.
        foreach (var c in await LireAsync(v2, $"SELECT * FROM dbo.CASIER_JUDICIAIRE WHERE {revenus}", ("@j", d["DMND_DATE_CREATION"])))
            await ApporterCasierAsync(v3, c);
        var ids = casiers.Select(c => T(c, "i")).ToArray();
        await ExecuterSqlAsync(v3, $"UPDATE rcs.DemandeCasier SET Etat = @e WHERE Id IN ({string.Join(", ", ids)}) AND (@e = '2' OR Etat NOT IN ('3', '8'))", ("@e", modele == "ACJNREJET_1_IMP" ? "2" : "8"));
        sortie.WriteLine($"  {ids.Length} casier(s)");
        return new GesteEcran(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Éditer les listes" };
    }

    /// <summary>Un casier que la copie du jeu n'a pas : la demande et le nom qu'elle a envoye.</summary>
    private static Task ApporterCasierAsync(SqlConnection v3, Dictionary<string, object?> c) =>
            ExecuterSqlAsync(v3, """
                IF NOT EXISTS (SELECT 1 FROM rcs.DemandeCasier WHERE Id = @i)
                BEGIN
                    INSERT INTO rcs.Personne (Nature, EstEntreprise) VALUES (N'Physique', 0);
                    INSERT INTO rcs.Identite (IdPersonne, EstCourante, Patronyme, Prenoms) VALUES (SCOPE_IDENTITY(), 1, @nom, @prenoms);
                    DECLARE @identite int = SCOPE_IDENTITY();
                    SET IDENTITY_INSERT rcs.DemandeCasier ON;
                    INSERT INTO rcs.DemandeCasier (Id, IdAction, IdIdentite, Numero, Registre, Etat, RecueLe, RejeteeLe, CodesRejet, LibelleRejet)
                    VALUES (@i, (SELECT Id FROM rcs.Action WHERE Id = @a), @identite, @n, NULLIF(@m, ''), NULLIF(@e, ''), @le, @rejet, @codes, @libelle);
                    SET IDENTITY_INSERT rcs.DemandeCasier OFF;
                END
                """, ("@i", c["CSRJD_ID_CSRJD"]), ("@a", c["CSRJD_ID_ACTRC"]), ("@nom", c["CSRJD_PATRONYME"]), ("@prenoms", c["CSRJD_PRENOMS_ETAT_CIVIL"]), ("@n", c["CSRJD_NUM_CHRONO"]), ("@m", c["CSRJD_CODE_MOTIF"]),
                ("@e", c["CSRJD_ETAT_CJN"]), ("@le", c["CSRJD_RETOUR_CJN"]), ("@rejet", c["CSRJD_DATE_RECEP_REJET"]), ("@codes", c["CSRJD_CODE_REJET"]), ("@libelle", c["CSRJD_LIBELLE_REJET"]));

    /// <summary>Le registre general de l'endettement (REGE) et les casiers par etat (VCJNETAT) : les dates sont dans le libelle de la selection. Les casiers de la liste reprennent l'etat qu'ils avaient (corriges
    /// depuis) et leur date d'envoi ; les autres casiers rejetes de la periode, ceux que RIG v2 n'avait pas encore recus ce jour-la, sont mis de cote.</summary>
    private static async Task<GesteEcran?> GesteSelectionAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, string code, TextWriter sortie)
    {
        var choix = (await LireAsync(v2, """
            SELECT x.X_SLCTN_LIBELLE_ECRAN AS l, s.SLCTN_LIBELLE AS e, s.SLCTN_ID_SLCTN AS i FROM dbo.LIGNE_EDITION AS n JOIN dbo.PRECISER_SELECTION AS x ON x.X_SLCTN_ID_LGEDT = n.LGEDT_ID_LGEDT JOIN dbo.SELECTION AS s ON s.SLCTN_ID_SLCTN = x.X_SLCTN_ID_SLCTN
            WHERE n.LGEDT_ID_DMND = @d
            """, ("@d", d["DMND_ID_DMND"]))).FirstOrDefault();
        if (choix is null || Regex.Match(T(choix, "l"), @"(\d\d)/(\d\d)/(\d{4}).*?(\d\d)/(\d\d)/(\d{4})", RegexOptions.Singleline) is not { Success: true } m) { sortie.WriteLine("  RIG v2 n'a plus les dates de cette selection"); return null; }
        var valeurs = new Dictionary<string, string> { ["Étendue › Date de début"] = $"{m.Groups[3]}-{m.Groups[2]}-{m.Groups[1]}", ["Étendue › Date de fin"] = $"{m.Groups[6]}-{m.Groups[5]}-{m.Groups[4]}" };
        if (code == "REGE") valeurs["Registre › Registre à éditer"] = "Registre général de l'endettement";
        else
        {
            if (T(choix, "e").Trim() != "2") { sortie.WriteLine($"  etat {T(choix, "e")} : cet outil ne rejoue que les rejets"); return null; }
            var casiers = await LireAsync(v2, "SELECT c.* FROM dbo.ELEMENT_ID AS e JOIN dbo.CASIER_JUDICIAIRE AS c ON c.CSRJD_ID_CSRJD = e.ELMID_ID_ELEMENT WHERE e.ELMID_ID_SLCTN = @s", ("@s", choix["i"]));
            if (casiers.Count == 0) { sortie.WriteLine("  RIG v2 n'a plus les casiers de cette selection"); return null; }
            await ExecuterSqlAsync(v3, "UPDATE rcs.DemandeCasier SET Etat = '9' WHERE Etat = '2'");
            // Un rejet corrige repart au casier, et RIG v2 ne garde que ce dernier envoi : posterieur a la liste, il est remis au dernier jour de la periode, ou l'envoi rejete se trouvait forcement.
            var fin = new DateTime(int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture));
            foreach (var c in casiers)
            {
                if (c["CSRJD_ENVOI_CJN"] is not DateTime envoi || envoi.Date > fin) c["CSRJD_ENVOI_CJN"] = fin;
                await ApporterCasierAsync(v3, c);
                await ExecuterSqlAsync(v3, "UPDATE rcs.DemandeCasier SET Etat = '2', EnvoyeeLe = @e WHERE Id = @i", ("@i", c["CSRJD_ID_CSRJD"]), ("@e", c["CSRJD_ENVOI_CJN"]));
            }
            sortie.WriteLine($"  {casiers.Count} casier(s)");
            valeurs["Registre › Registre à éditer"] = "Casiers judiciaires par état";
            valeurs["Étendue › État des casiers"] = "rejet casier (à corriger)";
        }
        return new GesteEcran(TypeGeste.Creer, [], valeurs);
    }
}

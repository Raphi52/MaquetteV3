using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UN VRAI RÉSULTAT D'AUDIENCE (demande MJUDS de RIG v2) DANS LA V3 et comparer ce que les deux ont écrit (lot 21 du plan-9ec7f16d, 23/12/2026).
/// La référence est la COPIE de RIG v2 du jeu à soi (jamais RIG_DEV) ; l'appel rejoué est remis « à traiter » dans la base V3 du même jeu, puis « Renvoyer » ou
/// « Saisir le résultat » part par la route du serveur avec la saisie de l'agent de RIG v2 : le code, la prochaine audience, la date de l'événement, le calendrier.
/// Comparés : la demande et ses dossiers, l'appel traité et le prochain, les événements, les étapes du calendrier, les éditions nées à la validation.
/// À la forme, comme RejouerFormalite : un rang (« EP n° 6 ») et un numéro perdent leurs chiffres, un identifiant et ce que l'impression remplit ensuite sont ignorés.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Ce que l'impression, le tableau des éditions ou l'archivage de RIG v2 remplissent APRÈS la validation.</summary>
    private static readonly string[] PoseesApresAudience =
    [
        "NUM_DOCUMENT", "NUM_GROUPE", "NUM_ORDRE_GROUPE", "IMPRIMANTE", "DATE_EMISSION", "ETAT_EMISSION", "PHASE", "UTILISATEUR", "INTERLOCUTEUR", "GED", "DATE_CREATION", "LRAR", "NB_PAGE", "DATE_",
        "VALEUR_ID_SOURCE", "NUMERO_SOURCE", "AFF_AVANT_IMPRESSION", "NUM_LRAR", "TEXTE_CONVOC", "ETAT_ARCHIVAGE", "NB_TENTATIVES", "ID_", "NOM_COFFRE", "AFFICHAGE", "NUM_ORDRE",
    ];

    internal static async Task<int> AudienceAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur")
            || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI, sur le SQL Server que RIGV3_SQL vise.");
            return 2;
        }
        chaine.InitialCatalog = J("copie");
        await using var v2 = new SqlConnection(chaine.ConnectionString);
        await v2.OpenAsync();
        chaine.InitialCatalog = J("baseV3");
        await using var v3 = new SqlConnection(chaine.ConnectionString);
        await v3.OpenAsync();

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'MJUDS' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une demande MJUDS validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var i = (await LireAsync(v2, "SELECT * FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE = @r", ("@r", T(d, "DMND_NUM_INDICATIF")))).Single();
        var instance = i["INSTN_ID_INSTN"];
        // L'appel que la demande a traite : le dernier au resultat pose dont l'audience precede la validation ; le suivant est ne avec elle.
        var appels = await LireAsync(v2, """
            SELECT a.*, u.AUDNC_DATE, u.AUDNC_HEURE, c.R_CODEPLUMIT_RENVOI, c.R_CODEPLUMIT_CODE_EVE_PRO FROM dbo.APPEL_AFFAIRE AS a JOIN dbo.AUDIENCE_CABINET AS u ON u.AUDNC_ID_ADNC = a.APPAF_ID_ADNC
            LEFT JOIN dbo.CODE_PLUMITIF AS c ON c.R_CODEPLUMIT_VALEUR = a.APPAF_CODE_PLUMITIF WHERE a.APPAF_ID_INSTN = @i ORDER BY u.AUDNC_DATE, a.APPAF_NUM_ORDRE
            """, ("@i", instance));
        var rang = appels.FindLastIndex(a => T(a, "APPAF_CODE_PLUMITIF").Length > 0 && a["AUDNC_DATE"] is DateTime j && j.Date <= jour);
        // La decision que la demande a creee (son dossier 2W) ; sans appel traite, une decision seule sur le dernier appel.
        var decisions = await LireAsync(v2, """
            SELECT dj.*, j.JUG_ABREGE FROM dbo.DECISION_JUDICIAIRE AS dj LEFT JOIN dbo.JUGE AS j ON j.JUG_ID_JUG = dj.DCJDC_ID_JUG
            WHERE dj.DCJDC_ID_DCJDC IN (SELECT TRY_CAST(DSSDM_VALEUR_SEQUENCEUR AS int) FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = '2W')
            """, ("@d", idDemande));
        if (rang >= 0 && decisions.Count == 0)
            decisions = await LireAsync(v2, "SELECT dj.*, j.JUG_ABREGE FROM dbo.DECISION_JUDICIAIRE AS dj LEFT JOIN dbo.JUGE AS j ON j.JUG_ID_JUG = dj.DCJDC_ID_JUG WHERE dj.DCJDC_ID_APPAF_DELIBERER = @a",
                ("@a", appels[rang]["APPAF_ID_APPAF"]));
        if (rang < 0 && decisions.Count > 0) rang = appels.FindLastIndex(a => a["AUDNC_DATE"] is DateTime);
        if (rang < 0) { sortie.WriteLine($"{idDemande} : aucun appel traite dans la copie."); return 2; }
        var (traite, suivant) = (appels[rang], rang + 1 < appels.Count ? appels[rang + 1] : null);
        var audience = ((DateTime)traite["AUDNC_DATE"]!).Date;
        // Les evenements de la demande : ceux que citent ses editions et son dossier 2V, celui du code plumitif (a l'audience), la creation du calendrier.
        var calendrier = T(i, "INSTN_CALENDRIER").Length > 0 && i["INSTN_DATE_DEBUT_CAL"] is DateTime dc && dc.Date >= audience ? T(i, "INSTN_CALENDRIER") : "";
        var evenements = await LireAsync(v2, """
            SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 AND
              ((EVNPR_CODE_EVE_PRO = @code AND CAST(EVNPR_DATE AS date) = @audience) OR (@cal <> '' AND EVNPR_CODE_EVE_PRO = 'MCAL')
               OR EVNPR_ID_EVNPR IN (SELECT TRY_CAST(DSSDM_VALEUR_SEQUENCEUR AS int) FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = '2V')
               OR EVNPR_NUMERO_SOURCE IN (SELECT DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'))
            ORDER BY EVNPR_ID_EVNPR
            """, ("@i", instance), ("@code", T(traite, "R_CODEPLUMIT_CODE_EVE_PRO")), ("@audience", audience), ("@cal", calendrier), ("@d", idDemande));

        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal) { ["Résultat"] = T(traite, "APPAF_CODE_PLUMITIF") };
        if (suivant is not null)
        {
            valeurs["Prochaine audience"] = ((DateTime)suivant["AUDNC_DATE"]!).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            valeurs["Audience choisie"] = "n° " + suivant["APPAF_ID_ADNC"];
        }
        if (calendrier.Length > 0) (valeurs["Calendrier de procédure"], valeurs["Départ du calendrier"]) = (calendrier, ((DateTime)i["INSTN_DATE_DEBUT_CAL"]!).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (evenements.FirstOrDefault(e => T(e, "EVNPR_CODE_EVE_PRO") == T(traite, "R_CODEPLUMIT_CODE_EVE_PRO")) is { } duCode)
            valeurs["Pièce numérisée"] = Vrai(duCode["EVNPR_AVEC_PIECE_NUMERISE"]) ? "Oui" : "Non";
        valeurs["Événements ajoutés"] = string.Join(" ; ", evenements.Where(e => T(e, "EVNPR_CODE_EVE_PRO") != T(traite, "R_CODEPLUMIT_CODE_EVE_PRO") && !(calendrier.Length > 0 && T(e, "EVNPR_CODE_EVE_PRO") == "MCAL"))
            .Select(e => $"{T(e, "EVNPR_CODE_EVE_PRO")} = {(((DateTime)e["EVNPR_DATE"]!).Date == jour ? DateTime.Today : (DateTime)e["EVNPR_DATE"]!):dd/MM/yyyy}"));
        if (decisions.FirstOrDefault() is { } dj)
            (valeurs["Type de décision"], valeurs["Date prévue"], valeurs["Juge"]) = (T(dj, "DCJDC_TYPE_DECISION"), Jour(dj["DCJDC_DATE_PREVUE"]), T(dj, "JUG_ABREGE"));
        // Une affaire seule que l'agent a facturee : le meme client, facture ou tarif.
        var articles = await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_NUMERO_FACTURE FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_CODE_ARTICLE",
            ("@n", d["DMND_NUM_DEMANDE"]));
        if (articles.Count > 0) valeurs["Facturation"] = T(articles[0], "ARTUT_NUMERO_FACTURE").Length > 0 ? "Facturer" : "Tarifer";
        foreach (var vide in valeurs.Where(v => v.Value.Length == 0 && v.Key != "Résultat").Select(v => v.Key).ToList()) valeurs.Remove(vide);
        // L'appel redevient « à traiter », le prochain et le calendrier disparaissent : la base V3 du jeu d'avant le geste.
        var appel = traite["APPAF_ID_APPAF"];
        await ExecuterSqlAsync(v3, """
            UPDATE pcol.AppelAffaire SET CodePlumitif = NULL, EtatRetour = 'A' WHERE Id = @a;
            UPDATE pcol.Decision SET IdAppelDelibere = NULL WHERE IdAppelDelibere = @a;
            UPDATE pcol.Instance SET Calendrier = NULL, DateDebutCalendrier = NULL, NumeroEtapeCalendrier = NULL WHERE Id = @i AND @cal <> '';
            DELETE FROM v2.ETAPE_CALENDRIER WHERE ETPCA_ID_INSTN = @i AND @cal <> '';
            """, ("@a", appel), ("@i", instance), ("@cal", calendrier));
        var bornes = (await LireAsync(v3, """
            SELECT (SELECT ISNULL(MAX(DMND_ID_DMND), 0) FROM {DEMANDE}) AS d, (SELECT ISNULL(MAX(Id), 0) FROM pcol.Evenement) AS e,
                   (SELECT ISNULL(MAX(Id), 0) FROM pcol.AppelAffaire) AS a, (SELECT ISNULL(MAX(DCJDC_ID_DCJDC), 0) FROM {DECISION_JUDICIAIRE}) AS j
            """)).Single();

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        var nom = Vrai(traite["R_CODEPLUMIT_RENVOI"]) ? "Renvoyer" : "Saisir le résultat";
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), "PROC_RETAUD"),
            new GesteEcran(TypeGeste.Decider, [Convert.ToString(appel, CultureInfo.InvariantCulture)!], valeurs) { Nom = nom }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        sortie.WriteLine($"MJUDS {idDemande} (rôle {T(i, "INSTN_NUM_ROLE")}, {T(traite, "APPAF_CODE_PLUMITIF")}) -> {nom} : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
        var neuve = (await LireAsync(v3, "SELECT TOP (1) * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'MJUDS' ORDER BY DMND_ID_DMND", ("@n", bornes["d"]))).SingleOrDefault();
        if (!reponse.IsSuccessStatusCode || neuve is null) { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        var ecarts = 0;
        async Task ComparerAsync(string table, List<Dictionary<string, object?>> avant, List<Dictionary<string, object?>> apres)
            => ecarts += await ComparerLignesAsync(v2, v3, jour, table, avant, apres, sortie);
        await ComparerAsync("DEMANDE", [d], [neuve]);
        // Une copie d'avant ce lot n'a pas toujours les dossiers d'une demande : rien a comparer alors.
        if ((await LireAsync(v2, "SELECT TOP (1) 1 AS n FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", ("@d", idDemande))).Count > 0)
        await ComparerAsync("DOSSIER_DEMANDE", (await LireAsync(v2, "SELECT DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", idDemande))),
            await LireAsync(v3, "SELECT DSSDM_CODE_SEQUENCEUR FROM {DOSSIER_DEMANDE} WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", neuve["DMND_ID_DMND"])));
        const string lu = "SELECT APPAF_CODE_PLUMITIF AS Code, APPAF_ETAT_RETOUR AS Retour, APPAF_TYPE_CLASSEMENT AS Classement, APPAF_ID_ADNC AS Audience, APPAF_ID_CMAUD AS Compo FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_APPAF = @a";
        const string ecrit = "SELECT CodePlumitif AS Code, EtatRetour AS Retour, TypeClassement AS Classement, IdAudience AS Audience, IdComposition AS Compo FROM pcol.AppelAffaire WHERE ";
        await ComparerAsync("APPEL_AFFAIRE (traité)", await LireAsync(v2, lu, ("@a", appel)), await LireAsync(v3, ecrit + "Id = @a", ("@a", appel)));
        // Le prochain appel a pu etre traite ensuite : son etat de retour et sa composition d'alors ne se lisent plus.
        var prochains = suivant is null ? [] : await LireAsync(v2, lu, ("@a", suivant["APPAF_ID_APPAF"]));
        foreach (var p in prochains.Where(p => p["Code"] is not null || T(p, "Retour") != "A")) foreach (var c in new[] { "Code", "Retour", "Compo" }) p.Remove(c);
        await ComparerAsync("APPEL_AFFAIRE (prochain)", prochains, await LireAsync(v3, ecrit + "Id > @n AND IdInstance = @i", ("@n", bornes["a"]), ("@i", instance)));
        await ComparerAsync("EVENEMENT_PROCEDURE", evenements, await LireAsync(v3, "SELECT * FROM {EVENEMENT_PROCEDURE} WHERE EVNPR_ID_EVNPR > @n AND EVNPR_ID_INSTN = @i ORDER BY EVNPR_NUM_ORDRE",
            ("@n", bornes["e"]), ("@i", instance)));
        await ComparerAsync("ETAPE_CALENDRIER", calendrier.Length == 0 ? [] : await LireAsync(v2, "SELECT ETPCA_DATE, ETPCA_CODE_ETAPE_CALENDRIER FROM dbo.ETAPE_CALENDRIER WHERE ETPCA_ID_INSTN = @i ORDER BY ETPCA_NUM_ORDRE", ("@i", instance)),
            calendrier.Length == 0 ? [] : await LireAsync(v3, "SELECT ETPCA_DATE, ETPCA_CODE_ETAPE_CALENDRIER FROM v2.ETAPE_CALENDRIER WHERE ETPCA_ID_INSTN = @i ORDER BY ETPCA_NUM_ORDRE", ("@i", instance)));
        // Une decision redigee ou rendue par une demande SUIVANTE de la meme affaire (redaction, mise a jour, signature) a recu depuis sa date, son numero et ses etats : la demande rejouee ne les a pas ecrits.
        await using (var rigDev = new SqlConnection(Source))
        {
            await rigDev.OpenAsync();
            var suites = decisions.Count == 0 ? [] : await LireAsync(rigDev, """
                SELECT DISTINCT x.DMND_CODE_PROSS AS c, x.DMND_ID_DMND AS n FROM dbo.DOSSIER_DEMANDE AS l JOIN dbo.DEMANDE AS x ON x.DMND_ID_DMND = l.DSSDM_ID_DMND
                WHERE l.DSSDM_CODE_SEQUENCEUR = '2J' AND l.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @i) AND x.DMND_ID_DMND > @d AND x.DMND_CODE_PROSS IN ('REDA', 'IMPLEG', 'MJUD', 'ORDOSIGN')
                """, ("@i", instance), ("@d", idDemande));
            if (suites.Count > 0)
            {
                sortie.WriteLine($"  DECISION_JUDICIAIRE : date, minute et etats non compares, ecrits depuis par {string.Join(", ", suites.Select(x => $"{T(x, "c")} {T(x, "n")}"))}");
                foreach (var j in decisions)
                    foreach (var c in new[] { "DCJDC_DATE", "DCJDC_NUM_REPERTOIRE", "DCJDC_RESSORT", "DCJDC_CONTRADICTOIRE", "DCJDC_SENS_GENERAL", "DCJDC_ETAT_REDACTION", "DCJDC_ETAT_STABILITE", "DCJDC_ETAT_DIFFUSION" }) j.Remove(c);
            }
        }
        await ComparerAsync("DECISION_JUDICIAIRE", decisions, await LireAsync(v3, "SELECT * FROM {DECISION_JUDICIAIRE} WHERE DCJDC_ID_DCJDC > @n AND DCJDC_ID_INSTN = @i", ("@n", bornes["j"]), ("@i", instance)));
        await ComparerAsync("ARTICLE_UTILISE", articles, await LireAsync(v3, $"SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT FROM {Cote("ARTICLE_UTILISE")} WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_CODE_ARTICLE",
            ("@n", neuve["DMND_NUM_DEMANDE"])));
        // Les editions nees a la validation ; celles que RIG_DEV a refaites depuis (novembre 2026) n'en sont pas.
        var nees = await LireAsync(v2, "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION < DATEADD(day, 1, @j) ORDER BY DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_DESIGNATION_DESTINATAIRE",
            ("@d", idDemande), ("@j", d["DMND_DATE_VALIDATION"]));
        var faites = await LireAsync(v3, "SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_DESIGNATION_DESTINATAIRE", ("@d", neuve["DMND_ID_DMND"]));
        // Une edition que l'agent a decochee au tableau des editions perd sa source et son mode d'envoi (7029192, le document interne ; 7029191, le meme garde les siens) :
        // comparee sur ce qui la designe. Dans la V3, la meme coche se fait au tableau des editions.
        foreach (var n in nees.Where(n => !Vrai(n["DMNED_IMPRESSION"]) && T(n, "DMNED_CODE_ENTITE_SOURCE").Length == 0))
            foreach (var c in new[] { "DMNED_CODE_ENTITE_SOURCE", "DMNED_IMPRESSION", "DMNED_MODE_ENVOI", "DMNED_PARAMETRE_GENERATION" }) n.Remove(c);
        // Un courrier que l'agent a RETIRE du tableau des editions n'est pas chez RIG v2 (7029591 : l'avocat du demandeur, present sur 7029189) ; celui que la V3 n'aurait
        // pas fait reste un ecart. La coche et le retrait se font, dans la V3, au tableau des editions.
        static string Cle(Dictionary<string, object?> e) => $"{T(e, "DMNED_CODE_MAQUETTE")}|{T(e, "DMNED_CODE_ENTITE_DESTINATAIRE")}|{T(e, "DMNED_DESIGNATION_DESTINATAIRE")}|{Chiffres.Replace(T(e, "DMNED_LIBELLE_SOURCE"), "9")}";
        if (nees.Count > 0)
        {
            var gardees = nees.Select(Cle).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var retiree in faites.Where(f => !gardees.Contains(Cle(f))).ToList())
            {
                sortie.WriteLine($"  DEMANDE_EDITION : « {T(retiree, "DMNED_LIBELLE_DOCUMENT")} » -> {T(retiree, "DMNED_CODE_ENTITE_DESTINATAIRE")}, retirée par l'agent de RIG v2");
                faites.Remove(retiree);
            }
        }
        if (nees.Count == 0 && faites.Count > 0) sortie.WriteLine($"  DEMANDE_EDITION : aucune edition d'origine dans la copie ({faites.Count} en V3) : non comparee");
        else await ComparerAsync("DEMANDE_EDITION", nees, faites);
        sortie.WriteLine($"  MJUDS {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>Les lignes d'une table dans RIG v2 et dans la V3, colonne par colonne, à la forme ; rend le nombre d'écarts (écrits dans <paramref name="sortie"/>).</summary>
    private static async Task<int> ComparerLignesAsync(SqlConnection v2, SqlConnection v3, DateTime jour, string table, List<Dictionary<string, object?>> avant,
        List<Dictionary<string, object?>> apres, TextWriter sortie)
    {
        var ecarts = 0;
        if (avant.Count != apres.Count) { ecarts++; sortie.WriteLine($"  ECART {table} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
        for (var k = 0; k < Math.Min(avant.Count, apres.Count); k++)
            foreach (var c in avant[k].Keys.Where(c => apres[k].ContainsKey(c) && !c.Contains("_ID_", StringComparison.Ordinal) && !PoseesApres.Any(p => c.Contains(p, StringComparison.OrdinalIgnoreCase))
                                                       && !(table == "DEMANDE_EDITION" && PoseesApresAudience.Any(p => c.Contains("DMNED_" + p, StringComparison.Ordinal)))
                                                       && !c.EndsWith("_NUM_ORDRE", StringComparison.Ordinal) && c != "DMND_DATE_MODIFICATION"))
            {
                var (x, y) = (await NormaliserAsync(v2, "dbo", c, avant[k][c], jour), await NormaliserAsync(v3, "v3", c, apres[k][c], DateTime.Today));
                if (c is "DMNED_LIBELLE_SOURCE" or "DMNED_PARAMETRE_GENERATION")
                    (x, y) = (Chiffres.Replace(x, "9").Replace(" />", "/>", StringComparison.Ordinal), Chiffres.Replace(y, "9").Replace(" />", "/>", StringComparison.Ordinal));
                // Le numero de recommande est pose a l'impression (La Poste) : par l'envoi des recommandes dans la V3 (Echanges/LrarEnvoi.cs).
                if (c == "DMNED_PARAMETRE_GENERATION") x = NumeroLrar.Replace(x, "");
                // « 8 » (courrier simple) : une edition imprimee le portait tant que MODE_ENVOI_LRAR_ACTIF l'etait, plus depuis (RejouerSurveillance.cs) ; la V3 suit la regle d'aujourd'hui.
                if (c == "DMNED_MODE_ENVOI" && x == "8") x = "";
                if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
                // Une date ressaisie telle quelle (ou le texte qui la cite) est la meme des deux cotes, meme si elle etait alors « du jour ».
                if (Convert.ToString(avant[k][c], CultureInfo.InvariantCulture) is { Length: > 0 } brute && brute == Convert.ToString(apres[k][c], CultureInfo.InvariantCulture)) continue;
                ecarts++;
                sortie.WriteLine($"  ECART {table}[{k + 1}].{c} : V2 « {x} », V3 « {y} »");
            }
        if (avant.Count > 0) sortie.WriteLine($"  {table} : {avant.Count} ligne(s) comparee(s)");
        return ecarts;
    }

    private static readonly System.Text.RegularExpressions.Regex NumeroLrar = new(" NUMLRAR=\"[^\"]*\"");
    private static readonly System.Text.RegularExpressions.Regex Chiffres = new("[0-9]+");
}

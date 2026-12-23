using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UN VRAI CHANGEMENT DE JUGE-COMMISSAIRE (l'ordonnance d'une PC, demande CHJCM fille de RIG v2) DANS LA V3 et comparer (lot 21 du plan-9ec7f16d, 23/12/2026). Le nom de
/// la demande du processus donne la fonction et les deux juges (« … juge-commissaire titulaire 'A' par 'B' ») ; la PC reprend l'ancien juge le temps du rejeu, puis le sien.
/// Comparés : les deux demandes, les dossiers, l'instance, les parties, la décision, les articles et les éditions.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> ChangementJugeAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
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

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'CHJCM' AND DMND_ETAT_DEMANDE = 'V' AND DMND_ID_DMND_MERE IS NOT NULL", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas l'ordonnance d'un changement de juge de la copie."); return 2; }
        var mere = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", d["DMND_ID_DMND_MERE"]))).Single();
        var i = (await LireAsync(v2, "SELECT * FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE = @r", ("@r", T(d, "DMND_NUM_INDICATIF")))).SingleOrDefault();
        if (i is null) { sortie.WriteLine($"{idDemande} : son instance n'est pas dans la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var suppleant = T(mere, "DMND_NOM").Contains("suppléant", StringComparison.Ordinal);
        var noms = T(mere, "DMND_NOM").Split('\'');
        async Task<Dictionary<string, object?>> Juge(string nom) => (await LireAsync(v2, "SELECT TOP (1) JUG_ID_JUG, JUG_ABREGE FROM dbo.JUGE WHERE CONCAT(RTRIM(LTRIM(JUG_NOM)), ' ', RTRIM(JUG_PRENOM)) = @n ORDER BY JUG_ACTIF DESC, JUG_ID_JUG",
            ("@n", nom))).Single();
        var (ancien, nouveau) = (await Juge(noms[1]), await Juge(noms[3]));
        var (pc, fonction) = (i["INSTN_ID_PRCLL"], suppleant ? "JCS" : "JCT");
        var parties = await LireAsync(v2, "SELECT * FROM dbo.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE", ("@i", i["INSTN_ID_INSTN"]));
        var decisions = await LireAsync(v2, "SELECT dj.*, j.JUG_ABREGE, g.GRASS_ABREGE FROM dbo.DECISION_JUDICIAIRE AS dj LEFT JOIN dbo.JUGE AS j ON j.JUG_ID_JUG = dj.DCJDC_ID_JUG "
            + "LEFT JOIN dbo.GREFFIER_ASSERMENTE AS g ON g.GRASS_ID_GRASS = dj.DCJDC_ID_GRASS WHERE dj.DCJDC_ID_INSTN = @i ORDER BY dj.DCJDC_NUM_ORDRE", ("@i", i["INSTN_ID_INSTN"]));
        var articles = await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_NUMERO_FACTURE FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_CODE_ARTICLE", ("@n", d["DMND_NUM_DEMANDE"]));

        // La PC d'avant le geste : l'ancien juge dans sa fonction, sans changement en attente.
        var sienne = (await LireAsync(v3, "SELECT TOP (1) ETJCM_ID_ETJCM AS Id, ETJCM_ID_JUG AS Juge FROM v2.ETRE_JUGE_COMM WHERE ETJCM_ID_PRCLL = @p AND ETJCM_FONCTION_PC = @f AND ISNULL(ETJCM_FIN_MISSION, 0) = 0 ORDER BY ETJCM_ID_ETJCM DESC",
            ("@p", pc), ("@f", fonction))).Single();
        // Le client de la PC, mis en sommeil depuis, est actif comme au jour du geste.
        await ExecuterSqlAsync(v3, "UPDATE c SET Statut = 'A' FROM v2.PROCEDURE_COLLECTIVE AS p JOIN rec.Client AS c ON c.Id = p.PRCLL_ID_CLIEN WHERE p.PRCLL_ID_PRCLL = @p", ("@p", pc));
        await ExecuterSqlAsync(v3, "UPDATE v2.ETRE_JUGE_COMM SET ETJCM_ID_JUG = @j WHERE ETJCM_ID_ETJCM = @e; DELETE FROM v2.ETRE_JUGE_COMM_EN_ATTENTE WHERE ETJCMA_ID_PRCLL = @p;", ("@j", ancien["JUG_ID_JUG"]), ("@e", sienne["Id"]), ("@p", pc));
        try
        {
            var dj = decisions.First();
            var valeurs = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Juge à remplacer"] = T(ancien, "JUG_ABREGE"), ["Statut titulaire ou suppléant"] = suppleant ? "suppléant" : "titulaire",
                [GesteEcran.Cle("Nouveau juge", "Nouveau juge-commissaire")] = T(nouveau, "JUG_ABREGE"), [GesteEcran.Cle("Nouveau juge", "Date de l'acte")] = Jour(i["INSTN_DATE_ACTE"]),
                [GesteEcran.Cle("Décision", "Type de décision")] = T(dj, "DCJDC_TYPE_DECISION"), [GesteEcran.Cle("Décision", "Date prévue")] = Jour(dj["DCJDC_DATE_PREVUE"]),
                [GesteEcran.Cle("Décision", "Juge de la décision")] = T(dj, "JUG_ABREGE"), [GesteEcran.Cle("Décision", "Greffier de la décision")] = T(dj, "GRASS_ABREGE"),
                // Ce que l'ecran propose d'apres le type de decision, et que l'agent a laisse.
                [GesteEcran.Cle("Décision", "Nature doc GED")] = "ORDO", [GesteEcran.Cle("Décision", "Nom déposant GED")] = "Greffe du tribunal",
            };
            var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM v2.DEMANDE")).Single()["d"];
            using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
            http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
            var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), "PROC_CHM"),
                new GesteEcran(TypeGeste.Confirmer, [Convert.ToString(pc, CultureInfo.InvariantCulture)!], valeurs) { Nom = "Valider" }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            sortie.WriteLine($"CHJCM {idDemande} (rôle {T(d, "DMND_NUM_INDICATIF")}, {fonction} {T(ancien, "JUG_ABREGE")} -> {T(nouveau, "JUG_ABREGE")}) : {(int)reponse.StatusCode}");
            sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
            var neuves = await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'CHJCM' ORDER BY CASE WHEN DMND_ID_DMND_MERE IS NULL THEN 0 ELSE 1 END", ("@n", borne));
            if (!reponse.IsSuccessStatusCode || neuves.Count != 2) { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }
            var neuve = neuves[1];
            var instance = (await LireAsync(v3, "SELECT * FROM v2.INSTANCE WHERE INSTN_NUM_ROLE = @r", ("@r", neuve["DMND_NUM_INDICATIF"]))).Single();
            // Ce que la signature pose ensuite sur l'instance et la decision (comme RejouerOrdonnance.cs) ; le nombre d'ordonnances du lot est celui de l'agent.
            foreach (var c in new[] { "INSTN_ETAT_INSTANCE", "INSTN_ETAT_INFO", "INSTN_NUM_ROLE", "INSTN_NUM_REP_GENERAL", "INSTN_DATE_EXPERIAN", "INSTN_DATE_MAJ_INFOG", "INSTN_TOP_EXPERIAN", "INSTN_DATE_DERNIERE_MODIF" }) i.Remove(c);
            foreach (var dec in decisions)
                foreach (var c in new[] { "DCJDC_ETAT_REDACTION", "DCJDC_ETAT_DIFFUSION", "DCJDC_ETAT_STABILITE", "DCJDC_DATE", "DCJDC_NUM_REPERTOIRE", "JUG_ABREGE", "GRASS_ABREGE" }) dec.Remove(c);
            if (!T(mere, "DMND_NOM").StartsWith("Une ", StringComparison.Ordinal)) mere.Remove("DMND_NOM");
            var ecarts = 0;
            async Task Comparer(string table, List<Dictionary<string, object?>> avant, List<Dictionary<string, object?>> apres) => ecarts += await ComparerLignesAsync(v2, v3, jour, table, avant, apres, sortie);
            await Comparer("DEMANDE (processus)", [mere], [neuves[0]]);
            await Comparer("DEMANDE", [d], [neuve]);
            var dossiers = await LireAsync(v2, "SELECT DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", idDemande));
            if (dossiers.Count > 0) await Comparer("DOSSIER_DEMANDE", dossiers, await LireAsync(v3, "SELECT DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", neuve["DMND_ID_DMND"])));
            else sortie.WriteLine("  DOSSIER_DEMANDE : absents de la copie, non compares");
            await Comparer("INSTANCE", [i], [instance]);
            var id = instance["INSTN_ID_INSTN"];
            await Comparer("PARTIE", parties, await LireAsync(v3, "SELECT * FROM v2.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE", ("@i", id)));
            await Comparer("DECISION_JUDICIAIRE", decisions, await LireAsync(v3, "SELECT * FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i ORDER BY DCJDC_NUM_ORDRE", ("@i", id)));
            await Comparer("ARTICLE_UTILISE", articles, await LireAsync(v3, "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_CODE_ARTICLE", ("@n", neuve["DMND_NUM_DEMANDE"])));
            // Les editions nees a la validation ; les autres (signature, envoi) viennent ensuite.
            const string ordre = "ORDER BY DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_DESTINATAIRE";
            var nees = await LireAsync(v2, $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION < DATEADD(minute, 30, @j) {ordre}", ("@d", idDemande), ("@j", d["DMND_DATE_VALIDATION"]));
            foreach (var n in nees.Where(n => !Vrai(n["DMNED_IMPRESSION"]) && T(n, "DMNED_CODE_ENTITE_SOURCE").Length == 0)) foreach (var c in new[] { "DMNED_CODE_ENTITE_SOURCE", "DMNED_IMPRESSION", "DMNED_MODE_ENVOI" }) n.Remove(c);
            foreach (var n in nees) foreach (var c in n.Keys.Where(c => PoseesApresAudience.Any(p => c.Contains("DMNED_" + p, StringComparison.Ordinal))).ToList()) n.Remove(c);
            await Comparer("DEMANDE_EDITION", nees, await LireAsync(v3, $"SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d {ordre}", ("@d", neuve["DMND_ID_DMND"])));
            sortie.WriteLine($"  CHJCM {idDemande} : {ecarts} ecart(s)");
            return ecarts == 0 ? 0 : 4;
        }
        finally
        {
            await ExecuterSqlAsync(v3, "UPDATE v2.ETRE_JUGE_COMM SET ETJCM_ID_JUG = @j WHERE ETJCM_ID_ETJCM = @e", ("@j", sienne["Juge"]), ("@e", sienne["Id"]));
        }
    }
}

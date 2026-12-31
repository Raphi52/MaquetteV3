using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER DE VRAIES REMISES DE DECISION FAITES DEPUIS LA REDACTION (demande REDA de RIG v2) DANS LA V3 et comparer (lot 20 du plan-30d57fd7, 31/12/2026) : pour chaque decision
/// et chaque document (expedition, copie, grosse) que la demande a mis au coffre-fort, le bouton « Expédition », « Copie » ou « Première grosse » part par la route du serveur, avec
/// les destinataires que l'agent de RIG v2 avait choisis. Comparees : la decision et les editions de ces destinataires, colonne a colonne, coffre et nature du depot compris.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> RedactionAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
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

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'REDA' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"{idDemande} : pas une demande REDA validee de la copie."); return 2; }
        var nees = await LireAsync(v2, """
            SELECT e.* FROM dbo.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = @d AND e.DMNED_TYPE_DOCUMENT IN ('JGTE', 'JGTG', 'JGTC')
              AND NULLIF(e.DMNED_NOM_COFFRE_FORT, '') IS NOT NULL ORDER BY e.DMNED_ID_DMNED
            """, ("@d", idDemande));
        if (nees.Count == 0) { sortie.WriteLine($"{idDemande} : aucune edition au coffre dans la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        var (ecarts, partis) = (0, 0);
        foreach (var remise in nees.GroupBy(e => (Decision: T(e, "DMNED_VALEUR_ID_SOURCE"), Type: T(e, "DMNED_TYPE_DOCUMENT"))).ToList())
        {
            // Le mandataire remplace ou passe liquidateur depuis : RIG v2 ne le proposerait plus, la V3 non plus.
            var proposes = (await http.GetFromJsonAsync<DestinataireDecisionLu[]>(RoutesEcransMain.Pour(RemiseDecision.DestinatairesDe, J("greffe")).Replace("{id}", remise.Key.Decision)))!;
            var rejouees = remise.Where(e => proposes.Any(p => p.Cle == CleDe(e))).ToList();
            foreach (var e in remise.Except(rejouees)) { partis++; sortie.WriteLine($"  {remise.Key} : « {CleDe(e)} » n'est plus dans l'affaire"); }
            if (rejouees.Count == 0) continue;
            var borne = (await LireAsync(v3, "SELECT (SELECT ISNULL(MAX(DMND_ID_DMND), 0) FROM {DEMANDE}) AS d")).Single()["d"];
            var valeurs = new Dictionary<string, string>
            {
                [GesteEcran.Cle(RemiseDecision.Section, RemiseDecision.Document)] = remise.Key.Type switch
                { "JGTE" => RemiseDecision.Expedition, "JGTC" => RemiseDecision.Copie, _ => RemiseDecision.PremiereGrosse },
                [GesteEcran.Cle(RemiseDecision.Section, RemiseDecision.Destinataires)] =
                    string.Join('\n', rejouees.Select(CleDe).Distinct()),
            };
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RemiseDecision.Remettre, J("greffe")),
                new GesteEcran(TypeGeste.Agir, [remise.Key.Decision], valeurs), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var texte = await reponse.Content.ReadAsStringAsync();
            var neuves = await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'REDA'", ("@n", borne));
            if (!reponse.IsSuccessStatusCode || neuves is not [var neuve])
            {
                ecarts += rejouees.Count;
                sortie.WriteLine($"  ECART {remise.Key} : {(int)reponse.StatusCode} {(texte.Length > 300 ? texte[..300] + "…" : texte)}");
                continue;
            }
            // La seule autre edition attendue : la copie a jour d'une grosse, sans destinataire.
            var produites = await LireAsync(v3, "SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND NULLIF(DMNED_CODE_ENTITE_DESTINATAIRE, '') IS NOT NULL ORDER BY DMNED_ID_DMNED",
                ("@d", neuve["DMND_ID_DMND"]));
            foreach (var p in produites.Where(p => !Vrai(p["DMNED_ENVOI_AU_COFFRE"]))) { ecarts++; sortie.WriteLine($"  ECART : « {T(p, "DMNED_DESIGNATION_DESTINATAIRE")} » n'est pas au coffre"); }
            ecarts += await ComparerEditionsLegalesAsync(v2, v3, DateTime.MinValue, rejouees, produites, sortie) + produites.Count;
        }
        sortie.WriteLine($"  REDA {idDemande} : {ecarts} ecart(s) sur {nees.Count - partis} edition(s) au coffre, {partis} destinataire(s) parti(s) de l'affaire");
        return ecarts == 0 ? 0 : 4;

        static string CleDe(Dictionary<string, object?> e) => $"{T(e, "DMNED_CODE_ENTITE_DESTINATAIRE")}/{T(e, "DMNED_VALEUR_ID_DESTINATAIRE")}";
    }
}

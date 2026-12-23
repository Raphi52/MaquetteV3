using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LA CRÉATION D'UNE VRAIE AUDIENCE (demande GESTAUD « Création : Audience du … » de RIG v2) DANS LA V3 et comparer (lot 21 du plan-9ec7f16d, 23/12/2026) : la
/// demande nomme la date, l'heure et la chambre ou la section ; l'audience de la copie donne la saisie de l'agent. L'audience déjà reprise dans la V3 est écartée de son
/// heure le temps du rejeu (le doublon serait refusé), puis remise ; celle du rejeu est retirée. Comparés : la ligne d'audience et la demande.
/// </summary>
internal static partial class RejouerFormalite
{
    [GeneratedRegex(@"^Création : Audience du (\d\d)/(\d\d)/(\d{4}) à (\d\d:\d\d) - .*\(([^()]*)\)$")]
    private static partial Regex NomDeCreation();

    internal static async Task<int> CreationAudienceAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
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

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'GESTAUD' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null || NomDeCreation().Match(T(d, "DMND_NOM")) is not { Success: true } m) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une creation d'audience de la copie."); return 2; }
        var (date, heure, code) = (new DateTime(int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)),
                                   m.Groups[4].Value, m.Groups[5].Value);
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        const string colonnes = "AUDNC_TYPE_AUD_CAB AS TypeAudience, AUDNC_CHAMBRE AS Chambre, AUDNC_SECTION AS Section, AUDNC_DATE AS DateAudience, AUDNC_HEURE AS Heure, AUDNC_TYPE_CLASSEMENT_ADMIS AS Classements, "
                                + "AUDNC_PUBLIQUE AS Publique, AUDNC_NON_DISPONIBLE_WEB AS HorsWeb, AUDNC_AUDIENCE AS EstAudience, AUDNC_NOMBRE_APPELS AS NombreAppels";
        var a = (await LireAsync(v2, $"SELECT TOP (1) {colonnes} FROM dbo.AUDIENCE_CABINET WHERE AUDNC_AUDIENCE = 1 AND AUDNC_DATE = @j AND AUDNC_HEURE = @h AND @c IN (AUDNC_CHAMBRE, AUDNC_SECTION) ORDER BY AUDNC_ID_ADNC DESC",
            ("@j", date), ("@h", heure), ("@c", code))).SingleOrDefault();
        if (a is null) { sortie.WriteLine($"{idDemande} : son audience n'est pas dans la copie."); return 2; }

        await ExecuterSqlAsync(v3, "UPDATE pcol.Audience SET Heure = '~' + LEFT(Heure, 4) WHERE EstAudience = 1 AND DateAudience = @j AND Heure = @h", ("@j", date), ("@h", heure));
        string? cree = null;
        try
        {
            var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM v2.DEMANDE")).Single()["d"];
            using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
            http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCreationAudience.Creer, J("greffe")), new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
            {
                [RoutesCreationAudience.ChampDate] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), [RoutesCreationAudience.ChampHeure] = heure,
                [RoutesCreationAudience.ChampType] = T(a, "TypeAudience"), [RoutesCreationAudience.ChampChambre] = T(a, "Chambre"), [RoutesCreationAudience.ChampSection] = T(a, "Section"),
                [RoutesCreationAudience.ChampClassements] = T(a, "Classements"), [RoutesCreationAudience.ChampPublique] = Vrai(a["Publique"]) ? "oui" : "non",
                [RoutesCreationAudience.ChampNonDisponibleWeb] = Vrai(a["HorsWeb"]) ? "oui" : "non",
            }), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            sortie.WriteLine($"GESTAUD {idDemande} (audience du {date:dd/MM/yyyy} à {heure}, {code}) : {(int)reponse.StatusCode}");
            var corps = JsonDocument.Parse(await reponse.Content.ReadAsStringAsync()).RootElement;
            sortie.WriteLine("  " + corps.GetProperty("message").GetString());
            if (!reponse.IsSuccessStatusCode) { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }
            cree = corps.GetProperty("ids")[0].GetString();
            var ecarts = await ComparerLignesAsync(v2, v3, jour, "AUDIENCE_CABINET", [a], await LireAsync(v3, """
                SELECT TypeAudience, Chambre, Section, DateAudience, Heure, TypesClassementAdmis AS Classements, EstPublique AS Publique, EstNonDisponibleWeb AS HorsWeb, EstAudience, NombreAppels
                FROM pcol.Audience WHERE Id = @i
                """, ("@i", cree)), sortie);
            ecarts += await ComparerLignesAsync(v2, v3, jour, "DEMANDE", [d], await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'GESTAUD'", ("@n", borne)), sortie);
            sortie.WriteLine($"  GESTAUD {idDemande} : {ecarts} ecart(s)");
            return ecarts == 0 ? 0 : 4;
        }
        finally
        {
            await ExecuterSqlAsync(v3, "DELETE FROM pcol.Audience WHERE Id = @i; UPDATE pcol.Audience SET Heure = @h WHERE EstAudience = 1 AND DateAudience = @j AND Heure = '~' + LEFT(@h, 4)",
                ("@i", int.TryParse(cree, out var id) ? id : 0), ("@j", date), ("@h", heure));
        }
    }
}

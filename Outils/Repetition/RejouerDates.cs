using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER DE VRAIS CHANGEMENTS DE DATE DE TRAVAIL (demande GESTDATE de RIG v2) DANS LA V3 et comparer (lot 25 du plan-9ec7f16d, 24/12/2026) : la date de l'endettement
/// (WINS) reprend ses valeurs d'avant, puis « Valider » part par la route du serveur. Compares : la demande et son nom, l'absence de dossier et d'edition, les dates ecrites.
/// Avant la version de RIG v2 de decembre 2025 (FT 18252), la demande n'a pas de nom et RIG_DEV ne dit donc pas les dates saisies : le jour de la demande en tient lieu, et le
/// nom que la V3 ecrit en plus est dit, pas compte.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> DatesAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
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
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'GESTDATE' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une demande GESTDATE validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var nom = T(d, "DMND_NOM");
        (DateTime Avant, DateTime Apres) Lue(string quoi, DateTime defaut)
            => Regex.Match(nom, $@"{quoi} (\d\d/\d\d/\d{{4}}) => (\d\d/\d\d/\d{{4}})") is { Success: true } m
                ? (DateTime.ParseExact(m.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture), DateTime.ParseExact(m.Groups[2].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture))
                : (defaut.AddDays(-1), defaut);
        var (travail, fraicheur) = (Lue("Date travail", jour), Lue("Date fraicheur", jour.AddDays(-1)));
        var libelle = (await LireAsync(v2, "SELECT DTTRV_LIBELLE FROM dbo.DATE_TRAVAIL WHERE DTTRV_CODE_DATE_TRAVAIL = 'WINS'")).Single()["DTTRV_LIBELLE"];
        await ExecuterSqlAsync(v3, "UPDATE ref.DateTravail SET Libelle = @l, DateTravail = @t, DateFraicheur = @f, AncienneDateTravail = NULL, EstAutomatique = 0, EstAutomatiqueFraicheur = 0 WHERE Code = 'WINS'",
            ("@l", libelle), ("@t", travail.Avant), ("@f", fraicheur.Avant));
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM v2.DEMANDE")).Single()["d"];

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        static string Iso(DateTime x) => x.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), "PROC_GESTDATE"),
            new GesteEcran(TypeGeste.Modifier, ["WINS"], new Dictionary<string, string> { ["Date de travail"] = Iso(travail.Apres), ["Date de fraîcheur"] = Iso(fraicheur.Apres) }), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        sortie.WriteLine($"GESTDATE {idDemande} (travail {Iso(travail.Avant)} -> {Iso(travail.Apres)}, fraîcheur {Iso(fraicheur.Avant)} -> {Iso(fraicheur.Apres)}) : {(int)reponse.StatusCode}");
        var neuves = await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n ORDER BY DMND_ID_DMND", ("@n", borne));
        if (!reponse.IsSuccessStatusCode || neuves.Count == 0) { sortie.WriteLine("  REFUSEE par la V3 : " + await reponse.Content.ReadAsStringAsync()); return 1; }

        if (nom.Length == 0)
        {
            sortie.WriteLine($"  DMND_NOM : vide dans RIG v2 (version d'avant FT 18252), « {T(neuves[0], "DMND_NOM")} » en V3");
            d.Remove("DMND_NOM");
        }
        // Le nom cite les dates saisies : il se compare tel quel, sans la neutralisation des dates du jour.
        else if (nom != T(neuves[0], "DMND_NOM")) { sortie.WriteLine($"  ECART DEMANDE.DMND_NOM : V2 « {nom} », V3 « {T(neuves[0], "DMND_NOM")} »"); return 4; }
        else d.Remove("DMND_NOM");
        var ecarts = await ComparerLignesAsync(v2, v3, jour, "DEMANDE", [d], neuves, sortie);
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DOSSIER_DEMANDE", await LireAsync(v2, "SELECT DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", ("@d", idDemande)),
            await LireAsync(v3, "SELECT DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND > @n", ("@n", borne)), sortie);
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DEMANDE_EDITION", await LireAsync(v2, "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", idDemande)),
            await LireAsync(v3, "SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND > @n", ("@n", borne)), sortie);
        var ecrite = (await LireAsync(v3, "SELECT DateTravail, DateFraicheur, AncienneDateTravail FROM ref.DateTravail WHERE Code = 'WINS'")).Single();
        if (!travail.Apres.Equals(ecrite["DateTravail"]) || !fraicheur.Apres.Equals(ecrite["DateFraicheur"]) || !travail.Avant.Equals(ecrite["AncienneDateTravail"]))
        { ecarts++; sortie.WriteLine("  ECART DATE_TRAVAIL : les dates ecrites ne sont pas celles de l'agent"); }
        sortie.WriteLine($"  GESTDATE {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}

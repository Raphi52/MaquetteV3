using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LES RADIATIONS D'OFFICE LANCEES DE LA CONSOLE DES SURVEILLANCES (lot 23 du plan-9ec7f16d, 24/12/2026). Le lot 9 les rejouait par l'ecran « Radiation d'office », qui n'est pas le leur :
/// les 40 ROF tirees au sort viennent de la console. Les ROSS (31 sur 40, l'avis URSSAF) n'ont pas de reglage dans la nouvelle console de RIG v2 : la V3 les fait a l'ecran « Radiation d'office », et
/// rejouer-formalite les y rejoue ; les autres (RO442, RO43, RO421) se rejouent ici.
/// Les dossiers demandes reviennent a leur etat d'avant ; « Radiations d'office » est joue UNE fois sur leurs natures (la nature dont l'evenement d'office est le leur) ; chaque dossier est ensuite
/// compare. Un dossier que la recherche de la nature ne propose pas est dit : c'est un ecart de la recherche.
/// CE QUI NE PEUT PAS ETRE EGAL, et est retire de la comparaison : RIG v2 a change ce geste depuis ces demandes (source au 31/08/2026, PROC_ROFSURV.cs) -- la demande se nomme « Radiation d'Office
/// &lt;nature&gt;- X » et non plus « ROFSURV - Radiation d'Office - X », porte le numero de gestion et son lot ; ses editions sont celles des reglages de la nature.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> RadiationsConsoleAsync(IReadOnlyCollection<int> demandes, Terrain t)
    {
        var sortie = t.Sortie;
        if (await OuvrirJeuAsync(t.Jeu, sortie, t.Source) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        var aRejouer = new List<(Dictionary<string, object?> Demande, int Dossier, string Evenement)>();
        foreach (var id in demandes)
        {
            var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_ETAT_DEMANDE = 'V' AND DMND_CODE_PROSS IN ('ROF', 'MOF')", ("@d", id))).SingleOrDefault();
            if (d is null) { sortie.WriteLine($"Refuse : {id} n'est pas une ROF ni une MOF validee."); return 2; }
            _jourSource = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
            var dossier = Convert.ToInt32(d["DMND_ID_DSRCS"], CultureInfo.InvariantCulture);
            await RemettreAvantAsync(v2, v3, d, dossier, T(d, "DMND_CODE_PROSS"));
            aRejouer.Add((d, dossier, T((await LireAsync(v2, "SELECT TOP (1) EVNRC_CODE_EVENEMENT_RCS FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE", ("@a", d["DMND_ID_ACTRC"]))).Single(), "EVNRC_CODE_EVENEMENT_RCS")));
        }
        var natures = new List<string>();
        foreach (var evenement in aRejouer.Select(a => a.Evenement).Distinct())
            natures.AddRange((await LireAsync(v2, "SELECT DISTINCT RTRIM(NADIP_NATURE_DILIGENCE) AS n FROM dbo.NATURE_DILIGENCE_PARAM WHERE NADIP_CODE_PARAM = 'CodeEvenementOffice' AND RTRIM(NADIP_VALEUR_PARAM) = @e", ("@e", evenement))).Select(n => T(n, "n")));
        var debut = Convert.ToInt32((await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS n FROM {DEMANDE}")).Single()["n"], CultureInfo.InvariantCulture);
        using var http = new HttpClient { BaseAddress = new Uri(t.Serveur), Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
        foreach (var nature in natures.Distinct())
        {
            using var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(bases.Greffe, "PROC_SURV"), new GesteEcran(TypeGeste.Agir, [nature], new Dictionary<string, string> { ["Radier aussi les dossiers à vérifier"] = "Oui" }) { Nom = "Radiations d'office" },
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var texte = await reponse.Content.ReadAsStringAsync();
            sortie.WriteLine($"console, {nature} : {(int)reponse.StatusCode} {(texte.Length > 400 ? texte[..400] + "..." : texte)}");
        }
        var codes = new List<int>();
        foreach (var (d, dossier, evenement) in aRejouer)
        {
            _jourSource = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
            var code = T(d, "DMND_CODE_PROSS");
            sortie.WriteLine($"{code} {d["DMND_ID_DMND"]} ({evenement}) -> PROC_SURV, console :");
            var ecrite = (await LireAsync(v3, "SELECT TOP (1) * FROM {DEMANDE} WHERE DMND_ID_DMND > @i AND DMND_ID_DSRCS = @s AND DMND_CODE_PROSS = @c ORDER BY DMND_ID_DMND DESC", ("@i", debut), ("@s", dossier), ("@c", code))).SingleOrDefault();
            if (ecrite is null || T(ecrite, "DMND_ETAT_DEMANDE") != "V") { sortie.WriteLine("  REFUSEE par la V3 : la console n'a pas radie ce dossier."); codes.Add(1); continue; }
            codes.Add(await ComparerRadiationAsync(v2, v3, d, ecrite, code, await SuitesAsync(v2, d), console: true, null, sortie));
        }
        sortie.WriteLine($"{codes.Count(c => c == 0)} sans ecart sur {codes.Count} ({codes.Count(c => c == 4)} avec, {codes.Count(c => c == 1)} refusee(s), 0 non rejouee(s)).");
        return codes.Max();
    }
}

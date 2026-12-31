using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

/// <summary>Une liste de numéros collée dans « Numéro de gestion ou SIREN » : l'import de fichier des surveillances de RIG v2 (FichierImportSurveillance.cs, #1277 ; lot 23 du plan-30d57fd7),
/// sur les dossiers de Apres/PROC_RSURV.sql, avant leurs gestes.</summary>
static class ListeColleeSurveillances
{
    public static async Task Controler(SqlConnection cn, DateTime jour, Action<bool, string> exiger)
    {
        void Lit(string? colle, params string[] attendus)
        {
            var lus = LecteurSurveillancesDossiers.Numeros(colle);
            exiger(lus.SetEquals(attendus), $"liste collée « {colle} » : {string.Join(", ", attendus)} (lu : {string.Join(", ", lus)})");
        }
        Lit("N° SIRET\n514 310 010 00012\n514.310.036", "514310010", "514310036");
        Lit("12345678 1234567800012 514310010", "012345678", "514310010"); // 8 et 13 chiffres : le zéro de tête perdu par le tableur, deux fois le même
        Lit("2021 B 00001; 2019B2\t514310010", "2021B00001", "2019B2", "514310010");
        Lit("514 310 010");          // un seul numéro : la recherche ordinaire, par morceau
        Lit("2021 B 00001"); Lit("DUPONT, 38000"); Lit(null);

        async Task<string> Trouves(string numeros)
        {
            var r = new RechercheEcran(null, new Dictionary<string, string> { [LecteurSurveillancesDossiers.CritereDossier] = numeros });
            var lues = await new LecteurRelancesSurveillances().ChercherAsync(cn, r, jour, 200, CancellationToken.None);
            return string.Join(",", lues.Lignes.Select(l => l.Id!.Split(':')[^1]).Distinct().Order(StringComparer.Ordinal));
        }
        // 514310028 est le SIREN de 1431002, que d'autres surveillances proposent : colle, il sort ; ici un numero inconnu le remplace.
        var trouves = await Trouves("514310010 514 310 036 514319999");
        exiger(trouves == "1431001,1431003", $"relances : la liste collée ne rend que ses dossiers à relancer, pas 1431002 qui n'y est pas ({trouves})");
        var avecLui = await Trouves("514310010 514 310 036 514310028");
        exiger(avecLui == "1431001,1431002,1431003", $"relances : 1431002 sort dès que son numéro est collé ({avecLui})");
        exiger(await Trouves("514310010") == "1431001", "relances : un seul numéro cherche comme avant");
    }
}

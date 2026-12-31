using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;

/// <summary>LES LISTES ET LES REGLES DE L'ENDETTEMENT, par la vraie route (plan-502d009e, lot 1, 30/12/2026) : ce que l'ecran « Inscriptions d'endettement » recoit de la base du greffe
/// (EcranGenere.Choix) : les listes de choix en clair et la regle de chaque type. La regle elle-meme est comparee a RIG v2 dans tests/EcransGeneresCheck/ReglesParType.cs.</summary>
static class ChoixEndettement
{
    public static async Task Controler(HttpClient http, string greffe, JsonSerializerOptions json, Action<bool, string> exiger)
    {
        var choix = await http.GetFromJsonAsync<ChoixEcran>(RoutesEcransGeneres.ChoixPour(greffe, "PROC_CINS", null, null), json);
        CodeAChoisir[] Liste(string nom) => choix!.Listes.GetValueOrDefault(nom) ?? [];
        string Codes(string nom) => string.Join(",", Liste(nom).Select(c => c.Code).Order(StringComparer.Ordinal));
        var types = Liste("typesInscription");
        exiger(types.Any(c => c is { Code: "L", Libelle: "Location" }) && types.All(c => c.Libelle != c.Code) && !types.Any(c => c.Code is "H" or "SF" or "SM" or "JF")
            && Liste("typesEtat").Any(c => c.Code == "H") && Liste("ports").Length == 50, $"les types d'inscription se choisissent en clair, sans les types sur bateau ({Codes("typesInscription")}) ; un etat les porte ({Codes("typesEtat")})");
        exiger(Codes("actes L") == "NOT,SSP" && Liste("actes").Length >= 2, $"les actes d'une location sont ceux que son type admet, sans CPT ({Codes("actes L")} ; tous : {Codes("actes")})");
        exiger(Liste("typesMention").Any(c => c.Code == "REN1") && choix!.Listes.ContainsKey("motifsRadiation"), $"les types de mention et les motifs de radiation sont servis ({Codes("typesMention")} ; {Codes("motifsRadiation")})");
        var (l, t) = (choix!.Regles.GetValueOrDefault("L"), choix.Regles.GetValueOrDefault("T"));
        exiger(l is { Libelle: "Location", Validite: "5 ans" } && l.Champs["Bien concerné"].Etat == RegleDeChamp.Facultatif && l.Champs["Acte d'endettement › Code de l'acte"].Liste == "actes L"
            && t is { Validite: "4 ans" } && t.Champs["Bien concerné"].Etat == RegleDeChamp.Masque && t.Champs["Créance › Montant total"].Etat == RegleDeChamp.Facultatif,
            $"la regle d'une location et d'un privilege du tresor vient des reglages du greffe ({l?.Validite}, {t?.Validite})");
    }
}

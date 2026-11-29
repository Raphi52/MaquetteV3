using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// Une banque, telle que l'affiche web/src/ecrans/EcranBanques.tsx (Banque) : l'adresse en lignes (ligne, suite, « code postal
/// localité »), le compteur des lettres chèques en texte, les modes de paiement par leur code (Banque.GetListeModePaiementBanque).
/// </summary>
public sealed record BanqueVue(string Code, string Designation, string Compte, string Journal, string Adresse, string MaquetteCheque,
    string[] Modes, string NumLettreCheque, bool ChequeFournisseur, bool ChequeNotification, bool ChequeTropPercu,
    int Id = 0, string LigneAdresse = "", string SuiteAdresse = "", string CodePostal = "", string Localite = "")
{
    // L'id (BANQU_ID_BANQU) et l'adresse en ses quatre champs : ce que « Valider » de l'écran renvoie pour MODIFIER la banque choisie
    // (Enregistrer), lot 12 du plan du parcours complet, 29/11/2026 (réception : le geste ne se jouait que par le banc).
}

/// <summary>Le détail saisi d'une banque (« Valider » de RIG v2) : identité, adresse, compte, lettres chèques.</summary>
public sealed record BanqueSaisie(string Code, string Designation, string LigneAdresse, string SuiteAdresse, string CodePostal, string Localite,
    string Compte, string MaquetteCheque, string NumLettreCheque, bool ChequeFournisseur, bool ChequeNotification, bool ChequeTropPercu);

/// <summary>Ce que l'écran affiche, et d'où viennent les banques (Pont/LectureEcranMain.cs). Mode « demo » : aucune banque, l'écran
/// garde sa démonstration, marquée « exemple ».</summary>
public sealed record VueBanques(BanqueVue[] Banques, int Total, string Mode, string? Message);

/// <summary>
/// L'entrée de l'écran « Gestion des banques » (PROC_GESTBANQ, web/src/ecrans/EcranBanques.tsx). Plan « RIG v3 100 % fonctionnel »,
/// lot 12 (27/11/2026), sur la marche du lot 17 (Pont/LectureEcranMain.cs). L'écran ne lisait rien dans Metier/ : sa démonstration
/// vit dans le .tsx.
///
/// Branché au serveur, l'écran montre les banques du greffe (Serveur/Socle/EcransMain/LectureBanques.cs : BANQUE et ses modes de
/// paiement). SANS serveur : aucune banque, mode « demo » -- la démonstration reste celle de l'écran, marquée « exemple ». En panne :
/// le motif et aucune banque. « Valider » le détail (créer ou modifier une banque) s'écrit par le serveur (Enregistrer, plan « RIG v3
/// complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026) ; « Supprimer » n'est pas branché.
/// </summary>
public static class EcranBanques
{
    // fix-ok: pas un correctif a l'aveugle -- mesure le 28/11/2026 (tests/ParcoursCompletCheck, parcours-complet.md) : PROC_GESTBANQ
    // rouge, « geste non prouve : aucune sonde » ; les editions de ce fichier ajoutent le geste (Enregistrer, BanqueSaisie, en-tete).
    [JSInvokable("EcranBanques.Banques")]
    public static Task<VueBanques> Banques() => BanquesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>
    /// « Valider » le détail d'une banque (OPE_BANQDETAIL de RIG v2) : <paramref name="id"/> null la crée (« Ajouter »), sinon la
    /// modifie. Écrit par le serveur (Serveur/Socle/EcransMain/EcritureBanques.cs, plan « RIG v3 complet, mesuré par le banc du
    /// parcours complet », lot 12) ; le résultat porte l'id de la banque (Ids). Sans serveur : « Démonstration », rien d'écrit.
    /// </summary>
    [JSInvokable("EcranBanques.Enregistrer")]
    public static Task<ResultatGeste> Enregistrer(int? id, BanqueSaisie saisie) => EnregistrerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id, saisie);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/>.</summary>
    public static async Task<ResultatGeste> EnregistrerAsync(ClientServeur? serveur, string? greffe, int? id, BanqueSaisie saisie)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        static string Case(bool v) => v ? "1" : "0";
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesBanques.Enregistrer, greffe),
            new GesteEcran(TypeGeste.Enregistrer, id is { } i ? [i.ToString(System.Globalization.CultureInfo.InvariantCulture)] : [],
                new Dictionary<string, string>
                {
                    [RoutesBanques.ChampCode] = saisie.Code?.Trim() ?? "",
                    [RoutesBanques.ChampNom] = saisie.Designation?.Trim() ?? "",
                    [RoutesBanques.ChampLigneAdresse] = saisie.LigneAdresse?.Trim() ?? "",
                    [RoutesBanques.ChampSuiteAdresse] = saisie.SuiteAdresse?.Trim() ?? "",
                    [RoutesBanques.ChampCodePostal] = saisie.CodePostal?.Trim() ?? "",
                    [RoutesBanques.ChampLocalite] = saisie.Localite?.Trim() ?? "",
                    [RoutesBanques.ChampCompte] = saisie.Compte?.Trim() ?? "",
                    [RoutesBanques.ChampModeleLettreCheque] = saisie.MaquetteCheque?.Trim() ?? "",
                    [RoutesBanques.ChampCompteurLettreCheque] = saisie.NumLettreCheque?.Trim() ?? "",
                    [RoutesBanques.ChampPourTropPercu] = Case(saisie.ChequeTropPercu),
                    [RoutesBanques.ChampPourNotification] = Case(saisie.ChequeNotification),
                    [RoutesBanques.ChampPourFournisseur] = Case(saisie.ChequeFournisseur),
                }));
    }

    /// <summary>Les banques du greffe <paramref name="greffe"/> (null serveur : la démonstration de l'écran).</summary>
    public static async Task<VueBanques> BanquesAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les banques", (s, g) =>
            s.LireAsync<BanquesLues>(RoutesEcransMain.Pour(RoutesBanques.Banques, g)));
        if (lu.Valeur is not { } v) return new VueBanques([], 0, lu.Mode, lu.Message);
        return new VueBanques([.. v.Lignes.Select(Vue)], v.Total, lu.Mode, null);
    }

    private static BanqueVue Vue(BanqueLue b) => new(b.Code, b.Nom, b.Compte, b.Journal,
        string.Join("\n", new[] { b.LigneAdresse, b.SuiteAdresse, $"{b.CodePostal} {b.Localite}".Trim() }.Where(l => l.Length > 0)),
        b.ModeleLettreCheque, b.Modes, b.CompteurLettreCheque?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
        b.PourFournisseur, b.PourNotification, b.PourTropPercu, b.Id, b.LigneAdresse, b.SuiteAdresse, b.CodePostal, b.Localite);
}

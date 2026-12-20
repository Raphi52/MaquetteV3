using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

// fix-ok: pas un correctif a l'aveugle -- mesure le 28/11/2026 (tests/ParcoursCompletCheck, parcours-complet.md) : PROC_ENCAISS rouge,
// « geste non prouve : aucune sonde » ; les editions de ce fichier ajoutent le geste Enregistrer, sa saisie et les ids de la ventilation.

namespace RigV3Desktop.Pont;

/// <summary>Une ventilation de depart, telle que l'affiche web/src/ecrans/EcranEncaissements.tsx (Ventilation) : montants en CENTIMES,
/// soldes DUS (le solde de RIG v2 change de signe : positif = ce qui reste du, la convention de l'ecran).</summary>
public sealed record VentilationVue(string Identifiant, string Affaire, string Client, string Abrege, long Montant, long SoldeAffaire, long SoldeClient,
                                    int IdAffaire = 0, int IdClient = 0);

/// <summary>Une ventilation saisie : l'affaire, le client, le montant en CENTIMES.</summary>
public sealed record VentilationSaisie(int IdAffaire, int IdClient, long Montant);

/// <summary>La saisie d'un encaissement (« Valider » de RIG v2) : le mode par son CODE (CH, VI…), la date « aaaa-mm-jj » (vide : le
/// jour), le montant en CENTIMES, l'affaire de départ (null depuis l'accueil) et les ventilations.</summary>
public sealed record EncaissementSaisi(string Payeur, string Mode, string? Date, string Banque, string NumTitre, long Montant, string Commentaire,
                                       int? AffaireInitiale, VentilationSaisie[] Ventilations, bool RecuDemande = false, string? AdresseRecu = null);

/// <summary>L'encaissement de depart d'un dossier (payeur, montant en centimes, ses ventilations) et d'ou il vient
/// (Pont/LectureEcranMain.cs). Mode « demo » : rien, l'ecran garde sa demonstration, marquee « exemple ».</summary>
public sealed record VueEncaissement(string Payeur, long Montant, VentilationVue[] Ventilations, string Mode, string? Message,
                                    ModeEncaissement[]? Modes = null, string? AdresseRecu = null);

/// <summary>
/// Pont de l'ecran PROC_ENCAISS (web/src/ecrans/EcranEncaissements.tsx).
///
/// L'ecran lisait UNE chose dans Metier/ : la date du jour du jeu de demonstration, valeur de depart de la « Date de virement ». Ses
/// ventilations et sa saisie de demonstration etaient declarees dans le .razor lui-meme : elles ont suivi l'ecran dans le .tsx
/// (web/README.md, « ce qui passe par le pont »).
///
/// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 12, 27/11/2026 ; marche du lot 17, Pont/LectureEcranMain.cs) : avec un
/// serveur, la date du jour est celle du poste (RIG v2 : DateTime.Today, PROC_ENCAISS.cs:87, :102), et l'ecran ouvert pour un dossier
/// part de l'encaissement que RIG v2 prepare pour ses factures (Serveur/Socle/EcransMain/LectureEncaissements.cs : une ventilation par
/// couple affaire et client, au solde du). Ouvert depuis l'accueil, RIG v2 part d'un encaissement vide (:87) : aucune ventilation.
/// Sans serveur, la demonstration, inchangee. En panne : le motif et aucune ventilation.
/// </summary>
public static class EcranEncaissements
{
    /// <summary>La date du jour au format d'un &lt;input type="date"&gt; (aaaa-mm-jj) : celle du poste avec un serveur, sinon
    /// JeuDemo.Aujourdhui.</summary>
    [JSInvokable("EcranEncaissements.DateDuJour")]
    public static string DateDuJour() => EcranFactures.DateDuJour(ClientServeur.Actif, DateTime.Today);

    /// <summary>L'encaissement de depart, pour le dossier <paramref name="dossier"/> (vide ou null : depuis l'accueil).</summary>
    [JSInvokable("EcranEncaissements.Depart")]
    public static Task<VueEncaissement> Depart(string? dossier) => DepartAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, dossier);

    /// <summary>L'encaissement de depart du greffe <paramref name="greffe"/> (null serveur : la demonstration de l'ecran).</summary>
    public static async Task<VueEncaissement> DepartAsync(ClientServeur? serveur, string? greffe, string? dossier)
    {
        if (serveur is null) return new VueEncaissement("", 0, [], LectureEcransMain.Demo, null);
        if (string.IsNullOrWhiteSpace(dossier))
        {
            // Le mode « libre » de RIG v2 : rien a lire ; le greffe ouvert dit seulement si l'ecran est bien sur la base.
            var mode = string.IsNullOrWhiteSpace(greffe) ? "sans-greffe" : "serveur";
            return new VueEncaissement("", 0, [], mode,
                mode == "serveur" ? null : "Aucun greffe n'est ouvert dans cette session : l'encaissement se lit dans la base du greffe choisi à l'ouverture de RIG.");
        }
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les factures du dossier", (s, g) =>
            s.LireAsync<EncaissementDeDepart>(RoutesEcransMain.Pour(RoutesEncaissements.Depart, g).Replace("{dossier}", Uri.EscapeDataString(dossier.Trim()), StringComparison.Ordinal)));
        if (lu.Valeur is not { } v) return new VueEncaissement("", 0, [], lu.Mode, lu.Message);
        return new VueEncaissement(v.Payeur, Centimes(v.Montant),
            [.. v.Ventilations.Select(x => new VentilationVue($"{x.IdAffaire}/{x.IdClient}",
                x.Affaire.Length > 0 ? $"{x.IdAffaire} — {x.Affaire}" : x.IdAffaire.ToString(System.Globalization.CultureInfo.InvariantCulture),
                x.Client, x.Abrege, Centimes(x.Montant), Centimes(-x.SoldeAffaire), Centimes(-x.SoldeClient), x.IdAffaire, x.IdClient))],
            lu.Mode, null, v.Modes, v.AdresseRecu);
    }

    /// <summary>
    /// « Valider » la saisie d'un encaissement (PROC_ENCAISS de RIG v2) : l'encaissement et ses ventilations, écrits par le serveur
    /// (Serveur/Socle/EcransMain/EcritureEncaissements.cs, plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12,
    /// 28/11/2026) ; le résultat porte l'id de l'encaissement (Ids). Sans serveur : « Démonstration », rien d'écrit.
    /// </summary>
    [JSInvokable("EcranEncaissements.Enregistrer")]
    public static Task<ResultatGeste> Enregistrer(EncaissementSaisi saisie) => EnregistrerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, saisie);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/>.</summary>
    public static async Task<ResultatGeste> EnregistrerAsync(ClientServeur? serveur, string? greffe, EncaissementSaisi saisie)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        static string Euros(long centimes) => (centimes / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        var valeurs = new Dictionary<string, string>
        {
            [RoutesEncaissements.ChampPayeur] = saisie.Payeur?.Trim() ?? "",
            [RoutesEncaissements.ChampMode] = saisie.Mode?.Trim() ?? "",
            [RoutesEncaissements.ChampDate] = saisie.Date?.Trim() ?? "",
            [RoutesEncaissements.ChampBanque] = saisie.Banque?.Trim() ?? "",
            [RoutesEncaissements.ChampTitre] = saisie.NumTitre?.Trim() ?? "",
            [RoutesEncaissements.ChampMontant] = Euros(saisie.Montant),
            [RoutesEncaissements.ChampCommentaire] = saisie.Commentaire?.Trim() ?? "",
            [RoutesEncaissements.ChampRecu] = saisie.RecuDemande ? "oui" : "non",
            [RoutesEncaissements.ChampAdresseRecu] = saisie.RecuDemande ? saisie.AdresseRecu?.Trim() ?? "" : "",
            [RoutesEncaissements.ChampAffaireInitiale] = saisie.AffaireInitiale?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
        };
        for (var i = 0; i < saisie.Ventilations.Length; i++)
        {
            var v = saisie.Ventilations[i];
            valeurs[RoutesEncaissements.ChampVentilation(i + 1)] = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{v.IdAffaire}|{v.IdClient}|{Euros(v.Montant)}");
        }
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesEncaissements.Enregistrer, greffe),
            new GesteEcran(TypeGeste.Creer, [], valeurs), propagerPanne: true);
    }

    /// <summary>Un montant en centimes entiers, exact (decimal, arrondi au centime comme RIG v2 arrondit ses soldes).</summary>
    private static long Centimes(decimal montant) => (long)Math.Round(montant * 100m, MidpointRounding.ToEven);
}

namespace RigV3Desktop;

/// <summary>
/// Les affaires NEES pendant la demonstration : celles que l'ecran
/// « Ouvrir un dossier » vient de creer.
///
/// Pourquoi ici et pas dans l'ecran : un dossier ouvert qui ne serait connu
/// que de l'ecran qui l'a cree ne prouve rien. La recherche d'affaires et la
/// visionneuse doivent le retrouver, exactement comme une affaire du jeu de
/// demonstration. Ce registre est donc la SEULE source partagee, et le type
/// rendu est le <see cref="Dossier"/> deja utilise par la recherche.
///
/// Maquette : rien n'est ecrit en base, mais les dossiers ouverts sont
/// conserves dans accueil.json — comme la saisie guidee — pour survivre a la
/// fermeture de l'application.
///
/// LES DOSSIERS RCS DE LA BASE (plan-8b84ee34, lot 4, 03/12/2026) : avec le serveur, la palette « Rechercher partout »
/// trouve un dossier RCS de la base du greffe par son numero de gestion ou son SIREN (Pont/PlanTravailPalette.cs) et
/// l'ouvre dans la vue du dossier ; il est retenu ICI, marque du greffe qui l'a rendu (<see cref="DossierOuvert.Greffe"/>),
/// pour qu'un onglet ou une affaire recente le rouvre demain avec son numero, son SIREN et sa denomination reels. Ces
/// dossiers ne sont JAMAIS dans <see cref="Toutes"/> ni <see cref="Details"/> (la demonstration) : sans serveur, rien ne
/// change ; avec, seul <see cref="DeLaBase"/> les rend, pour le greffe de la session. Rien n'est ecrit en base.
/// </summary>
public static class AffairesOuvertes
{
    // Charge PARESSEUSEMENT depuis accueil.json : un dossier ouvert hier doit
    // etre la ce matin. Sans cela le travail de la veille disparaissait a la
    // fermeture, exactement comme la saisie guidee avant qu'elle soit ecrite.
    private static List<DossierOuvert>? _cache;

    private static List<DossierOuvert> Liste => _cache ??= AccueilEtat.Charger().DossiersOuverts;

    private static void Enregistrer() => AccueilEtat.MemoriserDossiersOuverts(Liste);

    /// <summary>Les dossiers nes de la demonstration (« Ouvrir un dossier » sans serveur) : ni greffe, ni base.</summary>
    private static IEnumerable<DossierOuvert> Demonstration => Liste.Where(d => d.Greffe.Length == 0);

    /// <summary>Le detail complet des dossiers ouverts (fiche de l'ecran).</summary>
    public static IReadOnlyList<DossierOuvert> Details => [.. Demonstration];

    /// <summary>Les affaires ouvertes, de la plus recente a la plus ancienne,
    /// vues comme des affaires ordinaires de la recherche.</summary>
    public static IReadOnlyList<Dossier> Toutes
        => Demonstration.Select(d => new Dossier(d.Numero, d.Objet, d.Siren, "RCS", d.Statut)).ToList();

    /// <summary>Les dossiers RCS lus dans la base du greffe <paramref name="greffe"/> et ouverts dans la vue, du plus recent
    /// au plus ancien. L'objet de l'affaire est sa denomination (l'onglet porte son nom) ; son numero est le numero de
    /// gestion tel que la base l'ecrit (« 2000B00131 ») et son SIREN ses neuf chiffres : les deux cles qui la rattachent a
    /// ses editions en attente (Contrats/Socle/EditionsAttente.cs).</summary>
    public static IReadOnlyList<Dossier> DeLaBase(string greffe)
        => [.. Liste.Where(d => d.Greffe.Length > 0 && d.Greffe == greffe)
                    .Select(d => new Dossier(d.Numero, d.Denomination, d.Siren, "RCS", d.Statut))];

    /// <summary>Un SIREN est fait de neuf chiffres ; la saisie peut les espacer.</summary>
    public static string SirenNormalise(string? siren)
        => new((siren ?? string.Empty).Where(char.IsDigit).ToArray());

    /// <summary>Le dossier deja ouvert pour ce SIREN, s'il existe.</summary>
    public static Dossier? ParSiren(string? siren)
    {
        var s = SirenNormalise(siren);
        return s.Length == 0
            ? null
            : Toutes.FirstOrDefault(d => SirenNormalise(d.Siren) == s);
    }

    /// <summary>
    /// Le numero de gestion attribue par le greffe : annee + « B » + compteur.
    /// Il est calcule ici pour que deux ouvertures successives ne puissent pas
    /// porter le meme numero, quel que soit l'ecran appelant.
    /// </summary>
    public static string ProchainNumeroGestion(int annee)
    {
        var prefixe = annee.ToString() + "B";
        var suivant = Demonstration.Count(d => d.Numero.StartsWith(prefixe, StringComparison.Ordinal)) + 1;
        return prefixe + suivant.ToString("00000");
    }

    /// <summary>
    /// Ouvre le dossier et le rend visible partout. Rend null si le SIREN est
    /// invalide, la denomination vide, ou si ce SIREN a deja un dossier :
    /// l'appelant affiche alors le refus.
    /// </summary>
    public static Dossier? Ouvrir(string siren, string denomination, DateTime immatriculation,
                                  string? numeroGestion = null, string forme = "",
                                  decimal capital = 0m, string monnaie = "EUR", string origine = "")
    {
        var s = SirenNormalise(siren);
        if (s.Length != 9) return null;
        if (string.IsNullOrWhiteSpace(denomination)) return null;
        if (ParSiren(s) is not null) return null;

        var numero = string.IsNullOrWhiteSpace(numeroGestion)
            ? ProchainNumeroGestion(immatriculation.Year)
            : numeroGestion!.Trim();

        var ne = new DossierOuvert
        {
            Numero = numero,
            Siren = s,
            Denomination = denomination.Trim(),
            Forme = forme,
            Immatriculation = immatriculation,
            Capital = capital,
            Monnaie = monnaie,
            Origine = origine,
            Statut = "action"
        };
        Liste.Insert(0, ne);
        Enregistrer();
        return new Dossier(ne.Numero, ne.Objet, ne.Siren, "RCS", ne.Statut);
    }

    /// <summary>
    /// Retient le dossier RCS que la base du greffe <paramref name="greffe"/> a rendu, pour l'ouvrir dans la vue (lecture
    /// seule : rien n'est ecrit en base, seulement dans accueil.json). Deja retenu (meme greffe, meme numero) : sa
    /// denomination et son SIREN sont repris de la base, il remonte en tete. Rend null sans greffe, sans numero ou sans
    /// denomination, et si ce numero est celui d'un dossier de la DEMONSTRATION : une affaire de demonstration n'est jamais
    /// rapprochee d'un dossier reel (l'appelant ecarte aussi les numeros du jeu de demonstration qu'il connait).
    /// </summary>
    public static Dossier? OuvrirDeLaBase(string greffe, string numeroGestion, string siren, string denomination)
    {
        var g = (greffe ?? "").Trim();
        var n = (numeroGestion ?? "").Trim();
        var nom = (denomination ?? "").Trim();
        if (g.Length == 0 || n.Length == 0 || nom.Length == 0) return null;
        if (Demonstration.Any(d => d.Numero == n)) return null;

        var s = SirenNormalise(siren);
        var deja = Liste.FirstOrDefault(d => d.Greffe == g && d.Numero == n);
        if (deja is null || deja.Siren != s || deja.Denomination != nom || Liste.IndexOf(deja) != 0)
        {
            if (deja is not null) Liste.Remove(deja);
            Liste.Insert(0, new DossierOuvert { Numero = n, Siren = s, Denomination = nom, Greffe = g, Statut = "action" });
            Enregistrer();
        }
        return new Dossier(n, nom, s, "RCS", "action");
    }

    /// <summary>Remise a zero — n'existe que pour les bancs de controle.</summary>
    public static void Oublier()
    {
        Liste.Clear();
        Enregistrer();
    }

    /// <summary>Oublie ce qui est EN MEMOIRE et relit le disque : c'est ainsi
    /// qu'un banc prouve qu'un dossier a bien survecu a la fermeture.</summary>
    public static void Relire() => _cache = null;
}

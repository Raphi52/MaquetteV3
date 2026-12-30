namespace RigV3.Contrats.EcransGeneres;

// UNE FICHE d'un ecran genere, lue dans la base du greffe (plan « RIG v3 100 % fonctionnel », lot 2, 26/11/2026) :
// l'objet d'une ligne (LigneLue.Id) avec la valeur de chacun de ses champs, section par section. Les sections et les
// champs portent les TITRES ET LIBELLES DU DESCRIPTEUR de la procedure (Pont/EcransGeneres/), au mot pres : l'ecran y
// prend le type du champ (date, liste, case...), la fiche n'apporte que la valeur et le droit de la changer. Le banc
// tests/EcransGeneresBaseCheck le verifie pour tout lecteur de fiche.
//
// Format des valeurs, le meme pour lire et pour ecrire (GesteEcran.Valeurs) : une date « 2026-03-31 » (celui d'un
// champ date de l'ecran), une case « oui » ou « », un nombre ou un montant en ecriture invariante (« 180.00 »), une
// liste le texte de l'option, un texte tel quel. Une sous-liste (Tableau) se lit en colonnes et lignes.

/// <summary>La reponse de <see cref="RoutesEcransGeneres.Fiche"/>.</summary>
/// <param name="Procedure">Le code de la procedure.</param>
/// <param name="Id">L'identifiant demande (<see cref="LigneLue.Id"/>).</param>
/// <param name="Nom">Ce qui nomme l'objet (le nom de sa ligne).</param>
/// <param name="Sections">Les sections lues, aux titres du descripteur ; une section absente n'est pas lue par la V3.</param>
public sealed record FicheEcran(string Procedure, string Id, string Nom, SectionFiche[] Sections)
{
    /// <summary>Vrai : la fiche s'ouvre en lecture seule, aucun geste ne l'ecrit ; <see cref="Motif"/> dit pourquoi
    /// (l'objet verrouille par un autre utilisateur, au message de RIG v2).</summary>
    public bool LectureSeule { get; init; }

    /// <summary>Pourquoi la fiche est en lecture seule ; null sinon.</summary>
    public string? Motif { get; init; }

    /// <summary>Les titres des sections dont le METIER de l'objet se sert (plan-2e5c5f29, lot 2, 21/12/2026 : « Modifier une instance »,
    /// LecteurInstanceJudiciaire.SectionsUtilesDe, choix mesure sur RIG_DEV) : l'ecran les montre d'abord, et replie les autres sous
    /// « Autres étapes », toujours atteignables (web/src/ecrans/formes/FicheSommaire.tsx). Null : toutes les sections sont utiles.</summary>
    public string[]? SectionsUtiles { get; init; }

    /// <summary>Les gestes que l'etat de l'objet interdit, et la raison montree sous les boutons (« Radier » : « Inscription radiée le 01/06/2023. »). L'ecran les
    /// grise ; l'ecrivain les refuse de meme (lot 3 du plan-502d009e, 30/12/2026, PROC_RECHERCHE_INSCRIPTIONS).
    /// Une raison VIDE : le geste n'a pas de sens sur cet objet (un jugement definitif, sur un credit-bail), une Fiche ne le montre pas.</summary>
    public IReadOnlyDictionary<string, string> GestesInactifs { get; init; } = new Dictionary<string, string>();

    /// <summary>Le numero dont la page montre les pieces et les editions a ouvrir (une inscription, un dossier) : la fiche a alors son bouton. Null : aucun.</summary>
    public string? NumeroDeLaPage { get; init; }

    /// <summary>Ce qui distingue l'objet, sous son nom (« Credit-bail · au profit de… · peremption le… ») : la fiche l'a meme ouverte par un autre ecran, sans ligne de liste.
    /// Null : les precisions de la ligne. Lot 4 du plan-502d009e, 30/12/2026.</summary>
    public string? Precisions { get; init; }

    /// <summary>Ce que l'enregistrement fera (« radie l'inscription au 30/12/2026… »), annonce au-dessus de la saisie avant de valider. Null : rien a annoncer.</summary>
    public string? Effet { get; init; }
}

/// <summary>Une section de la fiche : son titre (celui du descripteur) et ses champs lus.</summary>
public sealed record SectionFiche(string Titre, ChampFiche[] Champs);

/// <summary>Un champ lu : son libelle (celui du descripteur) et sa valeur dans la base.</summary>
public sealed record ChampFiche(string Libelle, string Valeur)
{
    /// <summary>Vrai : l'ecrivain de la procedure sait l'enregistrer (geste Enregistrer, cle « Section › Libelle ») ; dans une
    /// visionneuse (forme Document), il le prend avec son geste Agir (les pages et la rotation de « Pivoter des pages »).
    /// Faux : lu seulement.</summary>
    public bool Modifiable { get; init; }

    /// <summary>Une sous-liste (Tableau) : les titres de ses colonnes.</summary>
    public string[] Colonnes { get; init; } = [];

    /// <summary>Une sous-liste (Tableau) : ses lignes, une cellule par colonne.</summary>
    public string[][] Lignes { get; init; } = [];

    /// <summary>Une sous-liste (Tableau) dont une ligne se COCHE (lot 48 du plan-0b5d53ce, 10/12/2026 : l'objet a modifier se choisit dans la
    /// grille de la fiche, pas par un numero tape) : le libelle du champ de la meme section que la ligne cochee remplit de sa premiere cellule
    /// (son n°). Ce champ ne se tape plus a l'ecran ; l'ecrivain le lit comme avant. Null : un tableau en lecture.</summary>
    public string? Choix { get; init; }

    /// <summary>La liste de codes de CE champ pour CET objet (ChoixEcran.Listes) : « motifsRadiation C », les actes qui radient un credit-bail. Null : celle du descripteur.</summary>
    public string? ListeDeCodes { get; init; }

    /// <summary>Le texte propose selon la valeur d'un autre champ de la section : son libelle (<see cref="ProposeSelon"/>) et un texte par code. L'ecran le pose dans un champ vide, ou qui porte
    /// encore une proposition ; un texte de l'agent n'est jamais remplace.</summary>
    public string? ProposeSelon { get; init; }
    public IReadOnlyDictionary<string, string> Propositions { get; init; } = new Dictionary<string, string>();
}

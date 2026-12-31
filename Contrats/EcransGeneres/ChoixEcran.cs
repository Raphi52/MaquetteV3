namespace RigV3.Contrats.EcransGeneres;

// CE QUI EST DEJA INSCRIT AU DOSSIER, A CHOISIR AU LIEU DE LE RETAPER (lot 16 du plan-30d57fd7, 25/12/2026). RIG v2 charge les dirigeants du dossier et l'agent dit
// ce qui change pour chacun (ULT_CMPMNTOBS.cls:1553, MODIF_DIRIGEANT_CFE) ; une Saisie dont le lecteur implemente IChoixEcran (Serveur/Socle/EcransGeneres/InscritsDuDossier.cs)
// les montre de meme. Son descripteur dit ce que chaque ligne inscrite remplit (ChampEcran.Inscrits) et quelle liste donne les codes d'une colonne (ChampEcran.ListesColonnes).

/// <summary>Les lignes inscrites au dossier que vise une saisie, et les listes de codes de ses champs.</summary>
/// <param name="Dossier">Le dossier trouve (« 2020 B 00101 · DENOMINATION ») ; null tant que la demande ou le numero ne le donne pas.</param>
/// <param name="Inscrits">Par source : « dirigeants », « representants », « etablissements », « beneficiaires ».</param>
/// <param name="Listes">Par nom de liste : « fonctions », « formes », « pays »...</param>
public sealed record ChoixEcran(string? Dossier, IReadOnlyDictionary<string, InscritAuDossier[]> Inscrits, IReadOnlyDictionary<string, CodeAChoisir[]> Listes)
{
    /// <summary>Pourquoi rien n'est a choisir (pas de serveur, demande introuvable) ; null sinon.</summary>
    public string? Motif { get; init; }

    /// <summary>Ce que l'ecran montre et exige selon la valeur du champ DescripteurEcran.RegleSelon : par code (« C »), sa regle. Vide : le descripteur seul.</summary>
    public IReadOnlyDictionary<string, RegleDeSaisie> Regles { get; init; } = new Dictionary<string, RegleDeSaisie>();
}

/// <summary>Ce qu'une valeur choisie (un type d'inscription) impose a la saisie.</summary>
/// <param name="Libelle">Le nom clair de la valeur (« Crédit bail »).</param>
/// <param name="Champs">Par etape (« Créancier ») ou champ (« Créance › Montant total ») ; une cle absente garde ce que dit le descripteur.</param>
public sealed record RegleDeSaisie(string Libelle, IReadOnlyDictionary<string, RegleDeChamp> Champs)
{
    /// <summary>La duree de validite, en clair (« 2 ans et 6 mois ») ; null : aucune duree fixee.</summary>
    public string? Validite { get; init; }

    /// <summary>Les etapes qui admettent plusieurs lignes (plusieurs créanciers, plusieurs actes).</summary>
    public string[] Multiples { get; init; } = [];
}

/// <summary>Une etape ou un champ : <see cref="Masque"/>, <see cref="Facultatif"/> ou <see cref="Obligatoire"/>, et ce qui en change. Un champ obligatoire d'une etape facultative n'est
/// exige qu'une fois l'etape commencee.</summary>
public sealed record RegleDeChamp(string Etat)
{
    public const string Masque = "Masque", Facultatif = "Facultatif", Obligatoire = "Obligatoire";

    /// <summary>Montre seulement si cette condition est tenue ; null : toujours.</summary>
    public ConditionDeSaisie? MontreSi { get; init; }

    /// <summary>Exige des que cette condition est tenue (la date d'un acte, selon son code) ; null : aucune.</summary>
    public ConditionDeSaisie? ExigeSi { get; init; }

    /// <summary>N'est plus exige quand l'un de ces champs est rempli.</summary>
    public string[] SaufSi { get; init; } = [];

    /// <summary>La liste de codes du champ pour cette valeur (ChoixEcran.Listes) ; null : celle du descripteur.</summary>
    public string? Liste { get; init; }
}

/// <summary>Un champ (cle « Étape › Champ ») porte l'une de ces valeurs (le code seul, « » : vide) ; sans valeur : il est rempli.</summary>
public sealed record ConditionDeSaisie(string Champ, params string[] Valeurs);

/// <summary>Une ligne inscrite : ce qu'elle est (« Gerant »), son nom, ce qui la distingue, et ses donnees par cle (celles que GesteInscrit.Remplit nomme).</summary>
public sealed record InscritAuDossier(string Qualite, string Nom, string Detail, IReadOnlyDictionary<string, string> Donnees);

/// <summary>Un code de RIG v2 et son libelle.</summary>
public sealed record CodeAChoisir(string Code, string Libelle)
{
    /// <summary>L'écran ne montre que le libellé (« Acte notarié ») et non « Acte notarié (ANT) » ; taper le code marche toujours.</summary>
    public bool LibelleSeul { get; init; }

    /// <summary>Ces listes à leur seul libellé ; deux codes de même libellé gardent le leur, qui les distingue.</summary>
    public static Dictionary<string, CodeAChoisir[]> SansCodes(IEnumerable<KeyValuePair<string, CodeAChoisir[]>> listes)
        => listes.ToDictionary(l => l.Key, l =>
        {
            var doubles = l.Value.GroupBy(c => c.Libelle, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return l.Value.Select(c => c with { LibelleSeul = !doubles.Contains(c.Libelle) }).ToArray();
        }, StringComparer.Ordinal);
}

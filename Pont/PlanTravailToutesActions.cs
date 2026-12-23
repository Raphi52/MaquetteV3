using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// « TOUTES LES ACTIONS » DU DOSSIER, cote session (conv-3132, 23/12/2026 : « ils veulent vraiment que la vue du dossier soit centrale et
// pouvoir faire toutes les actions depuis cette vue, sans repasser par l'accueil et les boutons de la bottom barre »).
//
// La barre d'actions de l'entete (Pont/PlanTravailActions.cs) porte ce qu'on fait le plus souvent ; tout le reste -- les operations de la
// barre du bas de l'accueil et les ecrans hors operation -- obligeait a revenir a l'accueil, d'ou l'ecran s'ouvrait sans savoir pour quel
// dossier. Un bouton de l'entete (ou la touche +) ouvre maintenant TOUT le catalogue du greffe par-dessus la page
// (web/src/plan/ToutesActions.tsx) : d'abord ce qui se fait sur CE dossier, puis le reste.
//
// Un ecran choisi s'ouvre dans son onglet « pour ce dossier », comme ceux de la barre : la puce « ← Dossier » y ramene, fermer son onglet
// aussi. S'il sait designer un dossier (Pont/EcranSurDossier.cs), il s'ouvre SUR lui : ContexteDossierVue.Vise et .Champ. L'accueil et sa
// barre du bas ne changent pas ; ils ne sont plus un passage oblige.
//
// Les memes regles que l'accueil disent ce qui est montre : le perimetre du login (PerimetreProfil), et les ecrans que l'agent n'a pas le
// droit d'ouvrir, grises avec le refus de RIG v2 (TRA-019, ChiffresAccueil.Interdites).
// ============================================================

/// <summary>« Toutes les actions » ouvert : le catalogue du greffe vu depuis un dossier, dans l'ordre du menu.</summary>
public sealed record ToutesActionsVue(GroupeActionsVue[] Groupes);

/// <param name="Nom">L'operation du menu (« DCA »), qui choisit aussi le dessin de sa tete.</param>
/// <param name="Domaine">Sa teinte (rcs, jud, surv, compta).</param>
public sealed record GroupeActionsVue(string Nom, string Domaine, EcranActionVue[] Ecrans);

/// <param name="SurLeDossier">Il s'ouvre sur ce dossier (EcranSurDossier.Vise) ; sinon, l'ecran entier -- ou sa liste filtree sur le groupe de
/// l'entree (« Ordonnances présidentielles »), que le numero du dossier viderait.</param>
/// <param name="Refus">L'agent n'a pas le droit de l'ouvrir : le message de RIG v2 ; null sinon.</param>
public sealed record EcranActionVue(string Code, string Nom, string Detail, bool SurLeDossier, string? Refus);

public sealed partial class SessionPlanTravail
{
    /// <summary>Le groupe des ecrans qu'aucune operation ne range (MenuAccueil.HorsOperations).</summary>
    public const string AutresEcrans = "Autres écrans";

    /// <summary>L'affaire sur laquelle « Toutes les actions » est ouvert ; null, ferme. Une autre affaire, un ecran ou l'accueil montres le ferment :
    /// l'affaire retrouvee ne le montre plus.</summary>
    private string? ToutesActionsDe;

    private sealed record GesteEcranDuDossier(string Operation, string Code);

    private void OuvrirToutesActions() => ToutesActionsDe = ModeFenetreVue ? null : DossierOuvert?.Numero;

    private ToutesActionsVue? VueToutesActions(Dossier d)
    {
        if (ToutesActionsDe != d.Numero || ModeFenetreVue) ToutesActionsDe = null;
        if (ToutesActionsDe is null) return null;
        var nature = NatureDuDossier(d);
        // Ce que la barre d'actions montre deja y est en tete : pas une seconde fois dans les operations.
        var barre = (BarreMontree(Reel(d.Numero)) ? ActionsDisponibles(d) : []).Select(a => a.Ecran).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var interdites = EcransInterdits();
        GroupeActionsVue Groupe(string nom, string domaine, EntreeMenu[] entrees) => new(nom, domaine,
            [.. entrees.Where(e => !barre.Contains(e.Code) && PerimetreProfil.Visible(e.Code, Domaines))
                       .Select(e => new EcranActionVue(e.Code, e.Libelle, e.Detail, e.Groupe is null && EcranSurDossier.Vise(e.Code, nature),
                                                       interdites.Contains(e.Code) ? DroitsDuMenu.Refus(e.Code) : null))]);
        return new([.. MenuAccueil.Moments.Select(m => Groupe(m.Titre, m.Teinte, m.Ecrans)).Append(Groupe(AutresEcrans, "surv", MenuAccueil.HorsOperations))
                                  .Where(g => g.Ecrans.Length > 0)]);
    }

    /// <summary>TRA-019, depuis un dossier aussi : l'agent n'a pas le droit d'ouvrir <paramref name="code"/>, la page le dit avec le message de RIG v2
    /// (la bande sous les onglets, AvisOnglets).</summary>
    private bool RefuserEcran(string code)
    {
        if (!EcransInterdits().Contains(code)) return false;
        AvisOnglets = DroitsDuMenu.Refus(code);
        return true;
    }

    private HashSet<string> EcransInterdits() => new(Accueil.Donnees.Interdites, StringComparer.OrdinalIgnoreCase);

    /// <summary>Le clic sur un ecran de « Toutes les actions » : son onglet, comme depuis la barre du bas (une entree a groupe s'ouvre filtree sur
    /// son groupe), mais POUR ce dossier. Un ecran que l'agent n'a pas le droit d'ouvrir ne s'ouvre pas, et la page dit pourquoi.</summary>
    private void OuvrirEcranDuDossier(GesteEcranDuDossier g)
    {
        // L'affaire a ete fermee entre le clic et son traitement : il n'y a plus rien ou agir.
        if (DossierOuvert is not { } depuis || ModeFenetreVue) return;
        if (EntreeDeCode(g.Code) is null) throw new InvalidOperationException($"L'ecran {g.Code} n'est pas au menu.");
        if (!PerimetreProfil.Visible(g.Code, Domaines) || RefuserEcran(g.Code)) return;
        ToutesActionsDe = null;
        // La fiche qu'un geste avait fait ouvrir dans cet ecran (ResultatGeste.Ouvrir) est celle d'un autre objet.
        OuverturesDesEcrans.Remove(g.Code);
        OuvrirEntree(g.Operation, g.Code);
        AffaireDesEcrans[g.Code] = depuis;
        // Retenu avec l'agencement : l'onglet retrouve son affaire au demarrage suivant.
        RetenirAgencement();
    }

    /// <summary>Ce qu'est l'affaire, pour les ecrans qui la reconnaissent a son numero. Un dossier du greffe pas encore relu ici (un onglet restaure,
    /// ou sorti dans sa fenetre) est ce qu'une ouverture passee en a retenu, sinon peut-etre de toute nature ; un numero que la base ne connait pas
    /// n'en a aucune.</summary>
    private NatureDossier NatureDuDossier(Dossier d) => Reel(d.Numero) switch
    {
        { Etat: EtatDuGreffe.Lu or EtatDuGreffe.Judiciaire } lu => EcranSurDossier.NatureDe(lu.Affaire.Type),
        { Etat: EtatDuGreffe.Inconnu } => NatureDossier.Aucune,
        _ when !VientDuGreffe(d.Numero) => EcranSurDossier.NatureDe(d.Type),
        _ => EcranSurDossier.NatureDe(Etat.Consultations.FirstOrDefault(c => c.Numero == d.Numero)?.Type ?? "") is var retenue and not NatureDossier.Aucune ? retenue
            : NatureDossier.Rcs | NatureDossier.Instance | NatureDossier.ProcedureCollective | NatureDossier.Inscription,
    };
}

namespace RigV3Desktop.Pont;

// ============================================================
// LE PANNEAU DES EDITIONS de la vue du dossier (demandes du 03/12/2026, conv-2338 :
// « fais-en un right panel comme le right panel suivi », puis « essaye plutot en bottom
// panel que se deplie aussi » -- en colonne, il se serrait a cote du suivi). Le tableau des
// editions de RIG v2 (PROC_TABLEAU_LOT3\Processus\TreeviewEditions.cs, detail
// d'OPE_DESTINATAIRE) est un panneau en BAS de la vue, sous l'arbre, le document et le suivi :
// replie, une barre ; deplie, il monte a la hauteur glissee a sa poignee. La grille des
// colonnes (StyleCorps) ne le connait pas. Rendu : web/src/plan/Editions.tsx.
// Il remplace l'ecran « Tableau des editions » (web/src/ecrans/EcranTableauEditions.tsx),
// qu'aucun bouton n'ouvrait plus depuis le retrait de la barre du haut (15/09/2026).
//
// SAISIE (/draft du 03/12/2026, proposition « Confort » retenue) : une ligne par destinataire,
// une colonne par canal (impression, coffre-fort, courriel, Tribunal digital), et dans chaque
// case un CHAMP qui porte son interrupteur. Taper une valeur allume le canal, vider le champ
// l'eteint ; l'interrupteur bascule seul. Les changements tiennent pour l'affaire pendant la
// session (EditionsModifiees) ; ils ne sont PAS ecrits en base : les lignes sont encore celles
// de la demonstration (ArbreDemo.Editions), et la lecture de la file des editions de la base
// comme la validation de RIG v2 (groupe d'impression, numeros LR/LRAR, historique) ne sont pas
// branchees.
// ============================================================
public sealed partial class SessionPlanTravail
{
    /// <summary>Les editions de l'affaire ouverte, posees a son ouverture (OuvrirDossier).</summary>
    private LigneEdition[] Editions = [];

    /// <summary>Les editions changees a la main, par numero d'affaire : rouvrir l'affaire (onglet
    /// quitte puis repris) les retrouve telles qu'on les a laissees, pendant la session.</summary>
    private readonly Dictionary<string, LigneEdition[]> EditionsModifiees = new(StringComparer.Ordinal);

    /// <summary>Le panneau des editions est replie en bas (geste « editionsReplier ») : il n'en
    /// reste qu'une barre, qui le rouvre et garde le nombre d'editions. Replie au depart -- la vue
    /// a deja l'arbre, les donnees, le document et le suivi -- et d'une affaire a l'autre, comme
    /// le suivi.</summary>
    private bool EditionsReplie = true;

    /// <summary>La hauteur du panneau deplie, en pixels, poignee et barre comprises : glissee a sa
    /// poignee (geste « editionsHauteur »), elle tient d'une affaire a l'autre. Au depart, de quoi
    /// voir cinq editions aux lignes « Confort » (48 px).</summary>
    private double HauteurEditions = HauteurEditionsDepart;
    private const double HauteurEditionsDepart = 360;
    /// <summary>Assez pour la barre et deux editions ; au-dela du maximum, la feuille plafonne
    /// encore le panneau a une part de la fenetre (rig-accueil.css), que le C# ne connait pas.</summary>
    private const double HauteurEditionsMin = 160;
    private const double HauteurEditionsMax = 900;

    /// <summary>La hauteur glissee a la poignee du panneau, bornee.</summary>
    private void RegleHauteurEditions(double hauteur)
        => HauteurEditions = Math.Clamp(hauteur, HauteurEditionsMin, HauteurEditionsMax);

    /// <summary>Les editions d'une affaire a son ouverture : celles qu'on y a changees pendant la
    /// session, sinon celles de la demonstration.</summary>
    private LigneEdition[] EditionsDe(Dossier d)
        => EditionsModifiees.TryGetValue(d.Numero, out var lignes) ? lignes : ArbreDemo.Editions(d.Numero, d.Objet);

    /// <summary>Un changement dans une case du tableau (geste « editionModifier ») : la ligne, par sa
    /// place dans le tableau ; le canal (« imp », « cof », « mel », « trib ») ; et UN changement --
    /// l'interrupteur (<paramref name="Coche"/>), la valeur saisie (<paramref name="Valeur"/> : imprimante,
    /// coffre-fort, courriel ou tribunal) ou, pour l'impression, le nombre d'exemplaires.</summary>
    private sealed record GesteEdition(int Ligne, string Canal, bool? Coche = null, string? Valeur = null, int? Exemplaires = null);

    private void ModifierEdition(GesteEdition g)
    {
        if (g.Ligne < 0 || g.Ligne >= Editions.Length || Editions[g.Ligne] is not { EstGroupe: false } e) return;
        // Une valeur saisie decide de l'interrupteur quand il n'est pas donne : une valeur allume
        // le canal, un champ vide l'eteint (la regle de la proposition retenue).
        var coche = g.Coche ?? (g.Valeur is { } v ? v.Trim().Length > 0 : null);
        var detail = e.Detail ?? new DetailEdition(e.Destinataire, "", "", "", "", "", "", "", "", "", "", "", false, "");
        e = g.Canal switch
        {
            "imp" when g.Exemplaires is { } n => n > 0
                ? e with { Exemplaires = Math.Min(n, 99), Imprimer = true }
                : e with { Imprimer = false },
            "imp" => e with { Imprimer = coche ?? e.Imprimer, Imprimante = g.Valeur ?? e.Imprimante },
            "cof" => e with { CoffreFort = coche ?? e.CoffreFort, Detail = g.Valeur is null ? e.Detail : detail with { CoffreFort = g.Valeur } },
            "mel" => e with { EnvoiParMail = coche ?? e.EnvoiParMail, Detail = g.Valeur is null ? e.Detail : detail with { Courriel = g.Valeur } },
            "trib" => e with { TribunalDigital = coche ?? e.TribunalDigital, Detail = g.Valeur is null ? e.Detail : detail with { TribunalDigital = g.Valeur } },
            _ => e,
        };
        var lignes = (LigneEdition[])Editions.Clone();
        lignes[g.Ligne] = e;
        Editions = lignes;
        if (DossierOuvert is { } dossier) EditionsModifiees[dossier.Numero] = lignes;
    }
}

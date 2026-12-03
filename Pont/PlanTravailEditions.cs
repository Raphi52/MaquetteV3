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
    {
        AvisEditions = null;
        return EditionsModifiees.TryGetValue(d.Numero, out var lignes) ? lignes : ArbreDemo.Editions(d.Numero, d.Objet);
    }

    // ================= Valider / Annuler (barre du panneau, demande du 03/12/2026) =================
    // RIG v2 : la barre d'outils du tableau a « Valider » et « Annuler » (PROC_TABLEAU_LOT3.cs,
    // ButtonMoteurClick) ; Valider verifie le tableau (OPE_TAB_LOT3._VerifierLot2, :609-705) puis
    // ecrit les editions dans la file. ICI : la verification est reprise ; l'ECRITURE dans la file
    // (v2.DEMANDE_EDITION) n'est PAS branchee -- les lignes du panneau sont celles de la
    // demonstration, sans parametre d'edition, et la file declenche la chaine d'edition de RIG v2
    // (impressions, courriels). Valider le dit dans la barre au lieu de faire semblant.

    /// <summary>Ce que la barre dit apres Valider ; efface par un changement, Annuler ou une autre affaire.</summary>
    private string? AvisEditions;

    /// <summary>Le message de Valider tant que la file des editions de la base n'est pas branchee.</summary>
    internal const string AvisEnvoiNonBranche =
        "Non envoyé : ces éditions sont encore des exemples, la file des éditions de la base n'est pas branchée.";

    /// <summary>Des editions de l'affaire ouverte ont ete changees depuis son ouverture (Annuler a de quoi faire).</summary>
    private bool EditionsChangees => DossierOuvert is { } d && EditionsModifiees.ContainsKey(d.Numero);

    /// <summary>Une adresse de courriel, comme RegEx.Email de RIG v2 : plusieurs separees par « ; ».</summary>
    private static readonly System.Text.RegularExpressions.Regex Courriel =
        new(@"^[^@\s;]+@[^@\s;]+\.[^@\s;]+$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Les erreurs qui bloquent Valider, edition par edition, reprises d'OPE_TAB_LOT3._VerifierLot2 (RIG v2) :
    /// un courriel coche sans adresse, ou avec une adresse incorrecte (:645-663) ; une impression cochee sans
    /// imprimante ni file differee (:680-683). En plus, le Tribunal digital coche d'un destinataire dont la fiche
    /// porte une erreur Tribunal digital (OPE_DESTINATAIRE, « Tribunal digital : erreur »).
    /// </summary>
    private EditionErreur[] ErreursEditions()
    {
        var erreurs = new List<EditionErreur>();
        for (var i = 0; i < Editions.Length; i++)
        {
            if (Editions[i] is not { EstGroupe: false } e) continue;
            var d = e.Detail;
            if (e.EnvoiParMail)
            {
                var adresse = d?.Courriel.Trim() ?? "";
                if (adresse.Length == 0)
                    erreurs.Add(new(i, "mel", "L'envoi par courriel nécessite un courriel valide."));
                else if (adresse.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                                .FirstOrDefault(a => !Courriel.IsMatch(a)) is { } faux)
                    erreurs.Add(new(i, "mel", $"Le courriel ({faux}) n'est pas correct."));
            }
            if (e.Imprimer && e.Imprimante.Trim().Length == 0 && e.FileDifferee.Trim().Length == 0)
                erreurs.Add(new(i, "imp", "Imprimante incorrecte : ni imprimante ni file différée."));
            if (e.TribunalDigital && d is { ErreurTribunalDigital: { Length: > 0 } erreurTd })
                erreurs.Add(new(i, "trib", erreurTd));
        }
        return [.. erreurs];
    }

    /// <summary>Annuler : l'affaire retrouve ses editions d'ouverture (les changements de la session sont oublies).</summary>
    private void AnnulerEditions()
    {
        if (DossierOuvert is not { } d) return;
        EditionsModifiees.Remove(d.Numero);
        Editions = ArbreDemo.Editions(d.Numero, d.Objet);
        AvisEditions = null;
    }

    /// <summary>Valider : refuse tant qu'une erreur reste (le bouton est deja desactive) ; sinon dit que l'envoi
    /// n'est pas branche.</summary>
    private void ValiderEditions()
    {
        var erreurs = ErreursEditions();
        AvisEditions = erreurs.Length > 0
            ? $"{erreurs.Length} erreur{(erreurs.Length > 1 ? "s" : "")} à corriger avant de valider."
            : AvisEnvoiNonBranche;
    }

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
        AvisEditions = null;
        if (DossierOuvert is { } dossier) EditionsModifiees[dossier.Numero] = lignes;
    }
}

/// <summary>Une erreur du tableau des editions qui bloque Valider : la ligne (sa place dans le tableau, groupes
/// compris), le canal en faute (« imp », « cof », « mel », « trib ») et le message de RIG v2.</summary>
public sealed record EditionErreur(int Ligne, string Canal, string Message);

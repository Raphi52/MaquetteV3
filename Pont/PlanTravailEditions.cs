namespace RigV3Desktop.Pont;

// ============================================================
// LE PANNEAU DES EDITIONS de la vue du dossier (demande du 03/12/2026, conv-2338 :
// « fais-en un right panel comme le right panel suivi ») : le tableau des editions de
// RIG v2 (PROC_TABLEAU_LOT3\Processus\TreeviewEditions.cs, detail d'OPE_DESTINATAIRE)
// est une colonne a droite, juste avant la colonne de suivi. Comme elle, il se replie
// en un rail et se glisse a sa poignee (la quatrieme). Rendu : web/src/plan/Editions.tsx.
// Il remplace l'ecran « Tableau des editions » (web/src/ecrans/EcranTableauEditions.tsx),
// qu'aucun bouton n'ouvrait plus depuis le retrait de la barre du haut (15/09/2026).
// Lecture seule : les lignes sont encore celles de la demonstration (ArbreDemo.Editions) ;
// la lecture de la file des editions de la base et la validation de RIG v2 (groupe
// d'impression, numeros LR/LRAR, historique) ne sont pas branchees.
// ============================================================
public sealed partial class SessionPlanTravail
{
    /// <summary>Les editions de l'affaire ouverte, posees a son ouverture (OuvrirDossier).</summary>
    private LigneEdition[] Editions = [];

    /// <summary>Le panneau des editions est replie a droite (geste « editionsReplier ») : il n'en
    /// reste qu'un rail, son bouton pour le rouvrir et le nombre d'editions. Replie au depart -- la
    /// vue a deja l'arbre, les donnees, le document et le suivi -- et d'une affaire a l'autre,
    /// comme le suivi.</summary>
    private bool EditionsReplie = true;

    /// <summary>La largeur glissee a la quatrieme poignee (devant le panneau des editions), en
    /// pixels ; null tant que personne ne l'a glissee : le panneau garde la largeur souple du suivi.
    /// Memes bornes que le suivi (LargeurSuiviMin, LargeurSuiviMax).</summary>
    private double? LargeurEditionsReglee;

    /// <summary>La colonne du panneau dans StyleCorps : le rail du suivi replie, la largeur glissee,
    /// sinon la largeur souple du suivi.</summary>
    private string ColonneEditions
        => EditionsReplie ? LargeurSuiviReplie
         : LargeurEditionsReglee is { } l ? l.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "px"
         : LargeurSuiviSouple;

    /// <summary>
    /// Quatrieme poignee : la largeur du panneau des editions, mesuree par l'ecran comme celle du
    /// suivi (la largeur souple n'est pas connue du C#). Glisser a GAUCHE l'elargit.
    /// </summary>
    private void DebutRedimEditions(double clientX, double largeurRendue)
    {
        XDepart = clientX;
        LargeurDepart = largeurRendue > 0 ? largeurRendue : LargeurEditionsReglee ?? LargeurSuiviMin;
        ColonneRedim = 4;
        Redimensionne = true;
    }
}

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
// Lecture seule : les lignes sont encore celles de la demonstration (ArbreDemo.Editions) ;
// la lecture de la file des editions de la base et la validation de RIG v2 (groupe
// d'impression, numeros LR/LRAR, historique) ne sont pas branchees.
// ============================================================
public sealed partial class SessionPlanTravail
{
    /// <summary>Les editions de l'affaire ouverte, posees a son ouverture (OuvrirDossier).</summary>
    private LigneEdition[] Editions = [];

    /// <summary>Le panneau des editions est replie en bas (geste « editionsReplier ») : il n'en
    /// reste qu'une barre, qui le rouvre et garde le nombre d'editions. Replie au depart -- la vue
    /// a deja l'arbre, les donnees, le document et le suivi -- et d'une affaire a l'autre, comme
    /// le suivi.</summary>
    private bool EditionsReplie = true;

    /// <summary>La hauteur du panneau deplie, en pixels, poignee et barre comprises : glissee a sa
    /// poignee (geste « editionsHauteur »), elle tient d'une affaire a l'autre.</summary>
    private double HauteurEditions = HauteurEditionsDepart;
    private const double HauteurEditionsDepart = 280;
    /// <summary>Assez pour la barre et trois editions ; au-dela du maximum, la feuille plafonne
    /// encore le panneau a une part de la fenetre (rig-accueil.css), que le C# ne connait pas.</summary>
    private const double HauteurEditionsMin = 160;
    private const double HauteurEditionsMax = 900;

    /// <summary>La hauteur glissee a la poignee du panneau, bornee.</summary>
    private void RegleHauteurEditions(double hauteur)
        => HauteurEditions = Math.Clamp(hauteur, HauteurEditionsMin, HauteurEditionsMax);
}

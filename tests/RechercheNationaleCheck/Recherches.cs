// LES RECHERCHES DE LA RECHERCHE NATIONALE (plan-d1422f81), celles de docs/recherche-nationale.md : un seul jeu pour le
// banc de l'index (lot 1, RechercheNationaleCheck) et celui de la route du serveur (lot 2, RechercheNationaleRouteCheck,
// qui lie ce fichier).
//
// Chaque entree : (nature de la souplesse, texte tape, fiche attendue). Les fiches attendues sont des lignes reelles : leur
// libelle d'origine est relu dans l'index et affiche a cote.
internal static class Recherches
{
    public static readonly Cas[] Jeu =
    [
        // RIG_DEV (greffe de Grenoble)
        new("accent manquant", "SCI Generations de Fondaumiere", "DEV-ENTREPRISE-183385"),
        new("accent manquant", "union generale des achats de sante", "DEV-ENTREPRISE-193504"),
        new("mots inverses", "Ludovic Troesch", "DEV-ENTREPRISE-192567"),
        // « camisul mich » seul rend d'abord CAMISULI MICHEL (DEV-ENTREPRISE-88656), autre fiche de la meme personne, plus courte :
        // la recherche ajoute le debut du troisieme prenom pour viser « CAMISULI Michel Christophe ».
        new("debut de mot", "camisul mich christ", "DEV-ENTREPRISE-81983"),
        new("SIREN avec espaces", "421 760 612", "DEV-ENTREPRISE-93692"),
        new("St = Saint", "boucherie de st robert", "DEV-ETABLISSEMENT-230020"),
        new("une faute", "compagnie de saint hugin", "DEV-ENTREPRISE-153480"),
        new("accent manquant, mots inverses", "stephane girollet", "DEV-DIRIGEANT-228652"),
        new("numero avec espaces", "2020 OR 01152", "DEV-DOSSIER_JUDICIAIRE-6199"),
        // RIG_RECETTE
        new("accent manquant", "cabinet d'orthodontie du cedre", "RECETTE-ENTREPRISE-520787"),
        new("mots inverses, accent manquant", "therese brylinski", "RECETTE-DIRIGEANT-396904"),
        new("une faute", "rognart myriame", "RECETTE-DIRIGEANT-707475"),
        new("SIREN avec espaces", "922 091 145", "RECETTE-ENTREPRISE-550433"),
        new("St = Saint", "buron de st pierre", "RECETTE-ENTREPRISE-444619"),
        new("debut de mot, accent manquant", "aphe consul", "RECETTE-ENTREPRISE-526890"),
        // L'entreprise « DETTINGER ET FILS » passe devant le dossier judiciaire « La société DETTINGER ET FILS » (libelle plus long).
        new("mots inverses", "fils dettinger", "RECETTE-ENTREPRISE-162567"),
        // RIG_ST_ETIENNE_QUALIF
        new("accent manquant", "servissimmo drome ardeche", "ST_ETIENNE_QUALIF-ENTREPRISE-75329"),
        new("St = Saint", "manufacture de st etienne", "ST_ETIENNE_QUALIF-ENTREPRISE-95278"),
        new("mots inverses", "muriel santoro", "ST_ETIENNE_QUALIF-ENTREPRISE-20023"),
        new("une faute", "pourtoyen georges", "ST_ETIENNE_QUALIF-ENTREPRISE-2975"),
        // « imprim forez » seul rend d'abord « IMPRIMERIE DU FOREZ », ou « forez » est un mot entier : bonne reponse aussi.
        new("debut de mot", "imprim forezi", "ST_ETIENNE_QUALIF-ETABLISSEMENT-47253"),
        new("SIREN avec espaces", "517 528 204", "ST_ETIENNE_QUALIF-ENTREPRISE-65715"),
        new("une faute", "imprimerie foresienne", "ST_ETIENNE_QUALIF-ETABLISSEMENT-47253"),
        new("accent manquant, une faute", "frederique bonifase", "ST_ETIENNE_QUALIF-DIRIGEANT-215211"),
        new("ponctuation ignoree", "S.O.A saint etienne", "ST_ETIENNE_QUALIF-ENTREPRISE-48652"),
    ];
}

internal sealed record Cas(string Nature, string Texte, string Attendu);

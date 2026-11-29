namespace RigV3.Contrats.EcransMain;

// « Actualités » (PROC_ACTUALITES, web/src/ecrans/EcranActualites.tsx), écran fait main lu et écrit dans les tables communes de la base
// du greffe (commun.NEWS_RIG, commun.NEWS_RIG_GREFFE : Base/migrations/REC-001_base-commune.sql, reprises par RepriseCommune.cs). Lot 5
// du plan « Copie de dev de RIG v3 enrichie » (29/11/2026). Lecture : Serveur/Socle/EcransMain/LectureActualitesGreffe.cs ; gestes :
// Serveur/Socle/EcransMain/EcritureActualites.cs.

/// <summary>Les adresses de l'écran des actualités.</summary>
public static class RoutesActualites
{
    /// <summary>GET : les actualités du greffe à ce jour (<see cref="ActualitesLues"/>), celles que l'accueil de RIG v2 montre.</summary>
    public const string Actualites = "/ecrans-main/{greffe}/actualites";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>) : Type Creer (Ids vide) = « Ajouter une actualité » de RIG v2 ;
    /// Type Modifier (Ids = [NEWSR_ID_NEWS_RIG]) = « Modifier une actualité » (les champs changés seulement). Valeurs : les clés
    /// <see cref="ChampsActualite"/>. Rend un <c>ResultatGeste</c> (Ids = [la version écrite]) ; 422 : le refus de RIG v2.
    /// </summary>
    public const string Gestes = "/ecrans-main/{greffe}/actualites/gestes";
}

/// <summary>Les clés des valeurs d'un geste sur une actualité : les champs de la saisie de RIG v2 (OPE_SAISIE.cs, DoInitZoneSaisie).</summary>
public static class ChampsActualite
{
    /// <summary>NEWSR_TYPE_NEWS : INCIDENT, INFO ou ALERTE pour un greffe (TypeNewsRig.ListeTypeNewsGreffe).</summary>
    public const string Type = "Type";
    /// <summary>NEWSR_TITRE, le « Libellé » (obligatoire, 150 caractères).</summary>
    public const string Libelle = "Libellé";
    /// <summary>NEWSR_DESCRIPTION (obligatoire).</summary>
    public const string Description = "Description";
    /// <summary>NEWSR_LIEN (facultatif).</summary>
    public const string Lien = "Lien";
    /// <summary>NEWSR_DATE_DEBUT, « Du » (aaaa-mm-jj, obligatoire).</summary>
    public const string Du = "Du";
    /// <summary>NEWSR_DATE_FIN, « Au » (aaaa-mm-jj, vide = sans fin).</summary>
    public const string Au = "Au";
    /// <summary>NEWSR_ACTIF, « Actualité activée » : True ou False.</summary>
    public const string Activee = "Actualité activée";
}

/// <summary>
/// Une actualité de NEWS_RIG, aux colonnes de la grille de RIG v2 (OPE_RESULTAT.cs:94-195 : identifiant, origine, type, date de
/// création, auteur, dates de début et de fin, état, libellé, greffes, lien) et sa description. <paramref name="Modifiable"/> : la règle
/// du bouton « Modifier » de RIG v2 pour l'agent (OPE_RESULTAT.cs:265-311), <paramref name="PourquoiPas"/> son infobulle sinon.
/// </summary>
public sealed record ActualiteLue(int Id, int? IdOrigine, string Origine, string Type, DateTime DateCreation, string Auteur, DateTime DateDebut,
                                  DateTime? DateFin, bool Activee, string Libelle, string Description, string Lien, string[] Greffes,
                                  bool Modifiable, string PourquoiPas);

/// <summary>
/// Les actualités du greffe <paramref name="GreffeV2"/> (le greffe de la base, commun.Reprise ; null : la base n'a jamais reçu la reprise
/// des bases communes, rien à lire), dans l'ordre de RIG v2, et les types qu'un agent de ce profil peut saisir.
/// </summary>
public sealed record ActualitesLues(string? GreffeV2, ActualiteLue[] Lignes, string[] Types);

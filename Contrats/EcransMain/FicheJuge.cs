namespace RigV3.Contrats.EcransMain;

// LA FICHE D'UN JUGE (écran « Acteurs », web/src/ecrans/FicheJuge.tsx) : GJUGE de RIG v2 (PROC_ACTEUR_JUD\Edition\OPE_EDITION_GJUGE.cs), tous ses champs, la création et la
// suppression. Lot 25 du plan-9ec7f16d, 24/12/2026. Le serveur : Serveur/Socle/EcransMain/FichesJuge.cs.

/// <summary>Les adresses de la fiche d'un juge.</summary>
public static class RoutesFicheJuge
{
    /// <summary>GET -> <see cref="FicheJugeLue"/> : la fiche du juge {id} ; 0 : une fiche vierge, aux valeurs de départ de RIG v2.</summary>
    public const string Fiche = "/ecrans-main/{greffe}/juges/{id}";

    /// <summary>POST un geste (GesteEcran) : Créer (sans Ids), Modifier ou Supprimer (Ids = [numéro du juge]) ; Valeurs = les champs changés, par leur titre.</summary>
    public const string Gestes = "/ecrans-main/{greffe}/juges";

    /// <summary>La fonction de RIG v2 qui ouvre la fiche (PROC_ACTEUR.cs : typeActeur Juge -> « GJUGE »).</summary>
    public const string Fonction = "GJUGE";
}

/// <summary>Un champ de la fiche : son titre RIG v2, sa section, sa nature (« texte », « date », « case », « choix »), sa longueur, sa valeur (dates aaaa-mm-jj, cases « oui »), ses choix.</summary>
public sealed record ChampFicheJuge(string Titre, string Section, string Nature, int? Taille, bool Obligatoire, string Valeur, ChoixJuge[] Choix);

/// <summary>Un choix d'un champ : son code et son libellé.</summary>
public sealed record ChoixJuge(string Code, string Libelle);

/// <summary>La fiche lue ; <paramref name="Id"/> 0 : un juge à créer.</summary>
public sealed record FicheJugeLue(int Id, ChampFicheJuge[] Champs);

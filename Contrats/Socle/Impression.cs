namespace RigV3.Contrats.Socle;

// L'IMPRESSION DES DOCUMENTS DU GREFFE (plan « Reconstruction de RIG -- phase 3 », lot 13, 21/12/2026, fil chef conv-892), R\carnet\socle-editions.json :
//   SED-004 accumuler des documents dans une file (un lot differe) et l'imprimer en une fois ;
//   SED-005 regrouper les impressions par lot, suivre un lot et le relancer ;
//   SED-006 declarer les imprimantes du greffe et les noms que les documents utilisent ;
//   SED-007 liberer ses impressions en attente sur l'imprimante partagee du greffe (PaperCut).
// Le serveur : Serveur/Socle/Impression (ModuleImpression.cs) ; l'ecran « Impressions » (PROC_IMPRESSIONS, ecran NEUF de la V3) l'appelle par son
// pont (Pont/EcranImpressions.cs, web/src/ecrans/EcranImpressions.tsx). Mode d'emploi : docs/reconstruction/editions-impression.md.
// La file elle-meme (edi.Edition dans un groupe ouvert d'edi.Impression) est celle du panneau Éditions (EditionsAttente.cs, ChangementEditionAttente.Lot)
// et de l'ecran « Éditions différées » (PROC_EDT_DIFF) : ce contrat ne la double pas, il l'imprime.
//
// SOURCES V2 (D:\RigApplication\Source) : RIG\DLL\Processus\PROC_EDT_DIFF (les files differees et leur cloture), PROC_RELANCELOT (les lots, leurs
// groupes d'impression, la relance), Outils\Impression\PROC_IMP_WIN (les imprimantes logiques du greffe), PROC_PAPERCUT (les impressions retenues),
// Outils\DLL\RigMetier\Edition\GroupeImpression.cs, Lot.cs, ImprimanteLot2.cs, Outils\DLL\RigMetierService\RigTools\Papercut.cs et le service
// d'impression (Outils\Exe\SERVICES\ServiceImpression, Outils\DLL\ServiceImpression\RigPrint).

/// <summary>Les adresses de l'impression, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis, inconnu de la base du greffe ou sans
/// la fonction de RIG v2 de la partie appelee).</summary>
public static class RoutesImpression
{
    /// <summary>GET -> <see cref="FilesImpression"/> : les files differees ouvertes, leurs documents, les lots ou en accumuler, les imprimantes.</summary>
    public const string Files = "/socle/greffes/{greffe}/impression/files";

    /// <summary>POST <see cref="MiseEnFile"/> -> ResultatGeste (RigV3.Contrats.EcransGeneres) : les editions rangees dans la file ouverte du lot
    /// (le groupe d'impression en cours, cree s'il n'y en a pas) ; Ids = [le groupe].</summary>
    public const string MettreEnFile = "/socle/greffes/{greffe}/impression/files/ajouter";

    /// <summary>POST <see cref="ImpressionFile"/> -> ResultatGeste : la file cloturee (regles de RIG v2 : une imprimante, la file d'Amitel) puis
    /// IMPRIMEE EN UNE FOIS : ses documents produits par le moteur commun s'il le faut, assembles en un seul envoi sur l'imprimante.</summary>
    public const string ImprimerFile = "/socle/greffes/{greffe}/impression/files/imprimer";

    /// <summary>GET -> <see cref="LotsImpression"/> : les lots du greffe, leurs groupes d'impression recents et les derniers travaux.</summary>
    public const string Lots = "/socle/greffes/{greffe}/impression/lots";

    /// <summary>POST <see cref="RelanceLot"/> -> ResultatGeste : le groupe repasse « prêt à l'émission » et repart sur son imprimante.</summary>
    public const string Relancer = "/socle/greffes/{greffe}/impression/lots/relancer";

    /// <summary>GET -> <see cref="ImprimantesDuGreffe"/> ; POST <see cref="RedirectionImprimante"/> -> ResultatGeste (declarer ou modifier).</summary>
    public const string Imprimantes = "/socle/greffes/{greffe}/impression/imprimantes";

    /// <summary>POST <see cref="NomImprimante"/> -> ResultatGeste : l'imprimante retiree du greffe (refusee si un lot ou un groupe l'appelle).</summary>
    public const string SupprimerImprimante = "/socle/greffes/{greffe}/impression/imprimantes/supprimer";

    /// <summary>GET -> <see cref="ImpressionsEnAttente"/> : les impressions de l'agent retenues sur les imprimantes partagees.</summary>
    public const string EnAttente = "/socle/greffes/{greffe}/impression/attente";

    /// <summary>POST <see cref="LiberationImpressions"/> -> ResultatGeste : les impressions choisies sortent sur l'imprimante partagee.</summary>
    public const string Liberer = "/socle/greffes/{greffe}/impression/attente/liberer";

    /// <summary>Les fonctions de RIG v2 (le code de l'entree du menu qui ouvre l'ecran, MetierCodeProcessus) : « Éditions différées »
    /// (PROC_EDT_DIFF.Designer.cs:52), « Relancer un lot » (PROC_RELANCELOT.Designer.cs:92), « Imprimantes du greffe »
    /// (Outils\Impression\PROC_IMP_WIN\PROC_IMP_WIN.Designer.cs:98), « File d'impression » (PROC_PAPERCUT.Designer.cs:45).</summary>
    public const string FonctionFiles = "EDT_DIFF", FonctionLots = "RELANCELOT", FonctionImprimantes = "IMP_WIN", FonctionAttente = "PROC_PAPERCUT";

    /// <summary>La preference d'un agent qui RETIENT ses impressions sur une imprimante partagee (PARAMETRE_UTILISATEUR de RIG v2,
    /// ParametreUtilisateur.PARAMETRE_PAPERCUT, RigMetier\Divers\ParametreUtilisateur.cs:15) : « IMPRIMANTE_PAPERCUT_ » + le nom physique en
    /// majuscules, les espaces en « _ » (FORM_SKIN_ACCUEIL_PARAM.cs:319) ; valeur « 1 ». Ecrite par la route des preferences (RoutesPreferences).</summary>
    public static string PreferenceRetenue(string imprimantePhysique)
        => "IMPRIMANTE_PAPERCUT_" + (imprimantePhysique ?? "").Trim().ToUpperInvariant().Replace(" ", "_", StringComparison.Ordinal);

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Les mots que le serveur, l'ecran et les bancs partagent : le nom de l'ecran au journal des gestes, et les refus de RIG v2 au mot pres.</summary>
public static class MessagesImpression
{
    /// <summary>Le nom de l'ecran « Impressions » (PROC_IMPRESSIONS), celui des gestes au journal.</summary>
    public const string Ecran = "Impressions";

    /// <summary>La file d'Amitel (OPE_EDT_DIFF_LOT._ClotureAutorisee, :83-93).</summary>
    public const string FileAmitel = "Cette file est réservée à Amitel : seul un utilisateur Amitel peut la clôturer.";

    public const string ImprimanteAmitel = "La clôture d'une file Amitel ne peut pas imprimer sur l'imprimante d'Amitel. Choisissez une autre imprimante avant de clôturer.";

    /// <summary>PaperCut (FORM_PAPERCUT.cs:33, :112, :67-71).</summary>
    public const string PaperCutInactif = "Papercut n'est pas actif pour le moment.",
                        SansImprimante = "Le nom de l'imprimante n'est pas défini.",
                        DejaImprimee = "Un document déjà imprimé va l'être à nouveau, souhaitez-vous imprimer quand même la sélection ?";
}

/// <summary>Les phases d'un groupe d'impression de RIG v2 (DemandeEditionPourServices.cs, GroupeImpression.Phase :216-231) et leur libelle.</summary>
public static class PhasesImpression
{
    public const string Initial = "I", Pret = "P", EnCours = "PT", Emis = "E", Erreur = "PZ";

    /// <summary>Le libelle de RIG v2 (GroupeImpression.Phase) : toute phase inconnue est « Erreur ».</summary>
    public static string Libelle(string? phase) => (phase ?? "").Trim().ToUpperInvariant() switch
    {
        Emis => "Emis",
        Pret => "Prêt à l'émission",
        EnCours => "En cours d'émission",
        Initial => "Initial",
        _ => "Erreur",
    };
}

/// <summary>Une file differee ouverte (une ligne de MetierEdtDiff.GetLotEdtActifs) : son groupe d'impression, son lot, l'imprimante choisie
/// (vide : aucune), son ouverture, ses documents et ceux marques « Ne pas imprimer ».</summary>
public sealed record FileImpression(string Groupe, string Lot, string Imprimante, DateTime? Ouverte, int Documents, int NePasImprimer,
                                    DocumentEnFile[] Detail);

/// <summary>Un document de la file, dans l'ordre d'impression du groupe (DMNED_NUM_ORDRE_GROUPE) : <paramref name="Imprimer"/> faux quand il est
/// marque « Ne pas imprimer » ; <paramref name="Produit"/> : son document est deja fabrique (sinon le moteur commun le produira a l'impression).</summary>
public sealed record DocumentEnFile(int IdEdition, string Libelle, string Destinataire, int? Exemplaires, bool Imprimer, bool Produit, string Phase);

/// <summary>Les files ouvertes ; <paramref name="LotsDifferes"/> : les lots ou l'on peut accumuler (actifs, non directs) ; <paramref name="Imprimantes"/> :
/// les imprimantes logiques du greffe (la liste ULT_COMBO_IMPRIMANTE de la cloture).</summary>
public sealed record FilesImpression(FileImpression[] Files, string[] LotsDifferes, string[] Imprimantes);

/// <summary>Ranger les editions <paramref name="Editions"/> (DMNED_ID_DMNED) dans la file ouverte du lot <paramref name="Lot"/>.</summary>
public sealed record MiseEnFile(string Lot, int[] Editions);

/// <summary>Cloturer et imprimer la file du groupe <paramref name="Groupe"/> ; <paramref name="Imprimante"/> : l'imprimante logique choisie (null :
/// celle du groupe).</summary>
public sealed record ImpressionFile(string Groupe, string? Imprimante);

/// <summary>Un groupe d'impression d'un lot : phase (code et libelle de RIG v2), ouverture, cloture, ses editions et celles deja imprimees ;
/// <paramref name="Relancable"/> : « Imprimer » et « Tout réimprimer » s'y jouent (emis ou en erreur, OPE_EDITGRP._enabledButtons) ;
/// <paramref name="Motif"/> : la raison du dernier echec d'impression.</summary>
public sealed record GroupeImpressionLu(string Groupe, string Lot, string Imprimante, string Phase, string Etat, DateTime? Debut, DateTime? Fin,
                                        int Editions, int Imprimees, bool Relancable, string? Motif);

/// <summary>Un lot du greffe (edi.FileImpression) et ses groupes recents : les non emis, puis les cinq derniers emis (GroupeImpression.AFFICHAGE.TOP5).</summary>
public sealed record LotImpressionLu(string Nom, bool Direct, bool Actif, string Imprimante, int Erreurs, GroupeImpressionLu[] Groupes);

/// <summary>Un travail d'impression envoye (commun.TRAVAIL_IMPRESSION) : son statut (« Termine », « Retenu », « Erreur »), ce qu'il porte et, en
/// developpement, le fichier que l'imprimante simulee a ecrit (<paramref name="Sortie"/>).</summary>
public sealed record TravailImpressionLu(int Id, string Titre, string Imprimante, DateTime Soumis, DateTime? Fin, string Statut, int Fichiers, int Pages,
                                         string? Raison, string Utilisateur, string? Sortie);

/// <summary>Les lots, le nombre de groupes en erreur (le bouton « N erreurs » de RIG v2) et les derniers travaux du greffe.</summary>
public sealed record LotsImpression(LotImpressionLu[] Lots, int Erreurs, TravailImpressionLu[] Travaux);

/// <summary>Relancer le groupe <paramref name="Groupe"/> : « Imprimer » (les editions pas encore imprimees) ou « Tout réimprimer »
/// (<paramref name="ToutReimprimer"/>, toutes ses editions).</summary>
public sealed record RelanceLot(string Groupe, bool ToutReimprimer);

/// <summary>Une imprimante logique du greffe (v2.IMPRIMANTE_EDITION) : le nom que les documents et les lots utilisent, l'imprimante physique vers
/// laquelle il est redirige, ses types de papier (les etiquettes BAC_* de v2.TAG_POSTSCRIPT), reservee a Amitel, et combien de lots, de files et
/// d'editions en attente l'appellent.</summary>
public sealed record ImprimanteGreffe(string Nom, string Physique, string[] TypesPapier, bool ReserveeAmitel, int Appels);

/// <summary>Un nom d'imprimante qu'un document, un groupe ou un lot utilise sans que le greffe le declare : rien n'y sortirait.</summary>
public sealed record NomADeclarer(string Nom, int Editions, int Groupes, int Lots);

/// <summary>Les imprimantes declarees et les noms a declarer.</summary>
public sealed record ImprimantesDuGreffe(ImprimanteGreffe[] Imprimantes, NomADeclarer[] ADeclarer);

/// <summary>Declarer l'imprimante <paramref name="Nom"/> (le nom que les documents utilisent) redirigee vers <paramref name="Physique"/>, ou en
/// changer la redirection ; <paramref name="TypesPapier"/> : « NORMAL, LRAR » (null : ceux de RIG v2 a la creation, inchanges a la modification).</summary>
public sealed record RedirectionImprimante(string Nom, string Physique, string? TypesPapier = null);

/// <summary>L'imprimante logique <paramref name="Nom"/>.</summary>
public sealed record NomImprimante(string Nom);

/// <summary>Une impression retenue (commun.PAPERCUT) : l'imprimante physique, le lot et le titre, ses documents et ses feuilles, quand elle a ete
/// retenue et, si elle est deja sortie, quand ; <paramref name="NePasImprimer"/> : ecartee a la derniere liberation.</summary>
public sealed record ImpressionEnAttente(int Id, string Imprimante, string TitreLot, string Titre, DateTime Retenue, int Documents, int Feuilles,
                                         DateTime? Imprimee, bool NePasImprimer);

/// <summary>Une imprimante partagee ou l'agent peut retenir ses impressions : <paramref name="Retenir"/> (sa preference) et ce qui l'y attend.</summary>
public sealed record ImprimantePartagee(string Physique, bool Retenir, int EnAttente);

/// <summary>Les impressions de l'agent : <paramref name="Actif"/> faux quand PaperCut n'est pas actif pour le greffe (reglage PAPERCUT_ACTIF,
/// <paramref name="Motif"/> au mot pres de RIG v2) ; les imprimantes ou il peut retenir, et ses impressions (en attente, puis deja sorties).</summary>
public sealed record ImpressionsEnAttente(bool Actif, string? Motif, ImprimantePartagee[] Imprimantes, ImpressionEnAttente[] Impressions);

/// <summary>Liberer sur l'imprimante partagee <paramref name="Imprimante"/> les impressions <paramref name="Ids"/> ; <paramref name="Reimprimer"/> :
/// l'agent confirme qu'une impression deja sortie le sera a nouveau.</summary>
public sealed record LiberationImpressions(string Imprimante, int[] Ids, bool Reimprimer = false);

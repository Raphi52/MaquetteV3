namespace RigV3.Contrats.Socle;

// fix-ok: lot 14 (SED-008), fichier neuf ecrit en plusieurs temps ; derniere retouche sur cause mesuree (CommandesWebCheck, error CS0104) :
// le nom EnvoiDocument existait deja (RigV3.Contrats.EcransMain.EnvoiDocument), le corps des gestes s'appelle donc EnvoiParCourriel.
// ENVOYER UN DOCUMENT PRODUIT PAR COURRIEL ET RELANCER LES ENVOIS EN ECHEC (SED-008 ; plan « Reconstruction de RIG -- phase 3 », lot 14,
// 21/12/2026, fil chef conv-892). Le serveur : Serveur/Socle/EnvoiDocuments (ModuleEnvoiDocuments.cs) ; l'ecran « Documents produits »
// (PROC_DOCUMENTS_PRODUITS, lot 12) porte l'etat du courriel de chaque document et ses trois gestes (Pont/EcranDocumentsProduits.cs).
// Le courriel part par le socle des courriels (SOC-006 : ServiceCourriels ; hors production, range dans la boite de depot) ; le document est
// celui que le moteur commun du lot 1 a produit (v2.GED_RIG). Mode d'emploi : docs/reconstruction/editions-envoi.md.
//
// SOURCES V2 (D:\RigApplication\Source) : la file des courriels d'edition (DEMANDE_EDITION_EMAIL) et son envoi groupe,
// Outils\Exe\Batch\EditionLot2EmettreMails\Mail.cs (EnvoyerMails) ; ses regles, Outils\DLL\RigMetier\Edition\DemandeEditionEmail.cs
// (GetListeEmailsNonEnvoyes, NouvelEnvoiMailEnErreur, EnvoyerMail, AnnulerEnvoi, GetListeMemeMessage, GetPieceJointe) ; le lien du document,
// Outils\DLL\RigMetier\Mail\EmailEnvoye.cs (_getLienHttp) ; les gestes de la File des editions, RIG\EXE\Accueil\PROC_PoolEdition\OPE_POOL.cs
// (cmsPoolEdit_Opening, annulerEnvoiMailToolStripMenuItem_Click, renvoyerUnMailEnErreurToolStripMenuItem_Click).

/// <summary>Les adresses de l'envoi des documents, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis, inconnu de la base du
/// greffe ou sans la fonction <see cref="Fonction"/>). Chaque geste rend un ResultatGeste (RigV3.Contrats.EcransGeneres) : 200 fait (dont un
/// envoi tente qui n'est pas parti : Avertissement, la ligne garde l'erreur), 422 refuse (le motif, rien d'ecrit ni d'envoye).</summary>
public static class RoutesEnvoiDocuments
{
    /// <summary>POST <see cref="EnvoiParCourriel"/> : envoie maintenant le document produit de l'edition <c>Id</c> au destinataire de l'edition (ou a
    /// <c>Adresse</c>, reportee sur l'edition), au modele de courriel de l'edition. Le courriel deja prepare en file part ; sinon une ligne est
    /// preparee (v2.DEMANDE_EDITION_EMAIL) puis envoyee.</summary>
    public const string Envoyer = "/socle/greffes/{greffe}/editions/courriel/envoyer";

    /// <summary>POST <see cref="EnvoiParCourriel"/> : relance l'envoi en echec de l'edition <c>Id</c>, a l'adresse corrigee <c>Adresse</c> si elle est
    /// donnee (« Renvoyer un mail en erreur » de la File des editions).</summary>
    public const string Relancer = "/socle/greffes/{greffe}/editions/courriel/relancer";

    /// <summary>POST <see cref="EnvoiParCourriel"/> : annule l'envoi du courriel de l'edition <c>Id</c> tant qu'il n'est pas parti (« Annuler l'envoi
    /// du courriel »).</summary>
    public const string Annuler = "/socle/greffes/{greffe}/editions/courriel/annuler";

    /// <summary>POST (sans corps) -> <see cref="PassageEnvoi"/> : un passage de la file des courriels du greffe, celui que le serveur fait seul a
    /// intervalle (EditionLot2EmettreMails.EnvoyerMails) -- la relance automatique des envois en echec, puis l'envoi groupe de la file.</summary>
    public const string Passage = "/socle/greffes/{greffe}/editions/courriel/passage";

    /// <summary>La fonction de RIG v2 de la « File des éditions », ou ces gestes se font : POOL_EDIT (<see cref="RoutesEditionsSuivi.Fonction"/>).</summary>
    public const string Fonction = RoutesEditions.Fonction;

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>L'edition <paramref name="Id"/> (DMNED_ID_DMNED) ; <paramref name="Adresse"/> : l'adresse saisie par l'agent (« a;b » ou une liste de
/// diffusion du greffe), null pour garder celle de l'edition.</summary>
public sealed record EnvoiParCourriel(int Id, string? Adresse = null);

/// <summary>Ce qu'un passage de la file a fait : <paramref name="Relances"/> envois en echec remis en file, <paramref name="Groupes"/> courriels
/// tentes (un par groupe), <paramref name="Envoyes"/> partis, <paramref name="Erreurs"/> en echec, et pour chacun une phrase.</summary>
public sealed record PassageEnvoi(int Relances, int Groupes, int Envoyes, int Erreurs, string[] Messages);

/// <summary>L'etat du courriel d'un document produit, celui de sa derniere ligne de v2.DEMANDE_EDITION_EMAIL (colonnes « Mail », « Date d'envoi »
/// et teinte de la File des editions, OPE_POOL.GetItem).</summary>
public static class EtatsCourrielDocument
{
    /// <summary>Aucun courriel prepare.</summary>
    public const string Aucun = "aucun";

    /// <summary>En file : il partira au prochain passage (orange dans RIG v2).</summary>
    public const string AEnvoyer = "a-envoyer";

    /// <summary>Parti (DMEEE_DATE_ENVOI).</summary>
    public const string Envoye = "envoye";

    /// <summary>En echec (DMEEE_ERREUR, sans date d'envoi) : il se relance (orange-rouge dans RIG v2).</summary>
    public const string Erreur = "erreur";

    /// <summary>Annule (DMEEE_DATE_ANNULATION) : il ne partira plus (gris dans RIG v2).</summary>
    public const string Annule = "annule";
}

/// <summary>Le courriel d'un document produit, lu avec la liste des documents (DocumentProduit.Courriel).</summary>
/// <param name="Etat">Un de <see cref="EtatsCourrielDocument"/>.</param>
/// <param name="Libelle">L'etat en mots (« Envoyé le 21/12/2026 à … », « En erreur : … »).</param>
/// <param name="Destinataires">Les destinataires de la ligne (DMEEE_TO), sinon l'adresse de l'edition.</param>
/// <param name="MotifNonEnvoyable">Pourquoi « Envoyer par courriel » est grise ; null : il se fait.</param>
/// <param name="MotifNonRelancable">Pourquoi « Relancer l'envoi » est grise ; null : il se fait.</param>
/// <param name="MotifNonAnnulable">Pourquoi « Annuler l'envoi » est grise ; null : il se fait.</param>
public sealed record CourrielDuDocument(string Etat, string Libelle, string? Erreur, DateTime? EnvoyeLe, string? Destinataires,
                                        string? MotifNonEnvoyable, string? MotifNonRelancable, string? MotifNonAnnulable);

/// <summary>Les messages des gestes, ceux de RIG v2 au mot pres quand il en a un (source citee).</summary>
public static class MessagesEnvoiDocuments
{
    public static string Inconnue(int id) => $"Aucune édition ne porte l'identifiant {id} dans la base du greffe.";

    public const string SansFile = "La base du greffe n'a pas la file des courriels d'édition (v2.DEMANDE_EDITION_EMAIL) : aucun document ne s'y envoie.";

    public const string SansAnnulation = "La base du greffe ne garde pas l'annulation d'un envoi (colonne DMEEE_DATE_ANNULATION absente) : rien n'est annulé.";

    public static string SansAdresse(string libelle) => $"L'édition « {libelle} » n'a pas d'adresse de courriel : saisissez celle du destinataire.";

    public static string PasUnPdf(int id) => $"Le document de l'édition {id} n'est pas un PDF : seul un PDF part par courriel (à rééditer par le moteur commun).";

    public static string NonProduit(string libelle) => $"Le document de l'édition « {libelle} » n'est pas produit : il s'envoie une fois produit.";

    public static string SansModele(string libelle)
        => $"L'édition « {libelle} » n'a pas de modèle de courriel : choisissez le canal Courriel et son modèle dans le panneau Éditions.";

    /// <summary>EditionLot2EnvoieMail.EnvoyerMail : « Le modèle d'email X n'existe pas ».</summary>
    public static string ModeleInconnu(string type) => $"Le modèle d'email {type} n'existe pas";

    /// <summary>DemandeEditionEmail.EnvoyerMail : un champ necessaire (destinataire, objet, texte, expediteur) manque.</summary>
    public const string ChampsManquants = "Certains champs nécessaires à l'envoi du mail ne sont pas renseignés.";

    /// <summary>DemandeEditionEmail.EnvoyerMail : les adresses refusees apres le remplacement des listes de diffusion.</summary>
    public static string AdressesInvalides(IEnumerable<string> adresses) => "Adresse(s) mail invalide(s) : " + string.Join(", ", adresses);

    /// <summary>DemandeEditionEmail.GetPieceJointe : le document de l'edition introuvable.</summary>
    public static string FichierIntrouvable(int id) => $"Le fichier n'a pas été trouvé. Edition : {id}";

    public static string EnErreur(string libelle)
        => $"Le courriel de « {libelle} » est en erreur : relancez-le (« Relancer l'envoi »), il repartira à l'adresse que vous corrigez.";

    public static string EnFile(string libelle) => $"Le courriel de « {libelle} » est déjà en file : il part au prochain passage, ou maintenant par « Envoyer par courriel ».";

    /// <summary>OPE_POOL.renvoyerUnMailEnErreurToolStripMenuItem_Click : rien a relancer.</summary>
    public const string NonRelancable = "Cette édition ne peut être renvoyée par courriel";

    /// <summary>OPE_POOL.annulerEnvoiMailToolStripMenuItem_Click.</summary>
    public const string AucunCourriel = "Aucun courriel n'est rattaché à cette édition.";

    /// <summary>OPE_POOL.annulerEnvoiMailToolStripMenuItem_Click.</summary>
    public const string DejaAnnule = "L'envoi de ce courriel a déjà été annulé.";

    /// <summary>OPE_POOL.annulerEnvoiMailToolStripMenuItem_Click.</summary>
    public const string DejaParti = "Ce courriel est déjà parti : son envoi ne peut plus être annulé.";

    /// <summary>OPE_POOL.cmsPoolEdit_Opening : un envoi annule ne se renvoie pas (l'annulation prime sur l'erreur gardee en historique).</summary>
    public const string AnnuleNonRelancable = "L'envoi de ce courriel a été annulé : il ne se relance pas.";

    /// <summary>OPE_POOL.annulerEnvoiMailToolStripMenuItem_Click : d'autres editions partent dans le meme courriel groupe.</summary>
    public static string MemeMessage(int autres)
        => $"Attention : {autres} autre(s) édition(s) partent dans le MÊME courriel. Le message sera tout de même expédié pour celles-ci.";

    /// <summary>La question de RIG v2 avant d'annuler (OPE_POOL.cs:700-701).</summary>
    public const string QuestionAnnuler = "Annuler définitivement l'envoi de ce courriel ? Il sera retiré de la file d'expédition et ne pourra plus être renvoyé.";

    public static string Envoye(string libelle, string destinataires, string? fichier)
        => $"Le courriel de « {libelle} » est parti à {destinataires}" + (fichier is null ? "." : $" (hors production : rangé dans la boîte de dépôt, {fichier}).");

    public static string NonParti(string libelle, string erreur)
        => $"Le courriel de « {libelle} » n'est pas parti : {erreur.TrimEnd('.', ' ')}. Il est gardé en erreur et se relance par « Relancer l'envoi ».";

    public static string Annule(string libelle) => $"L'envoi du courriel de « {libelle} » est annulé : il ne partira plus.";
}

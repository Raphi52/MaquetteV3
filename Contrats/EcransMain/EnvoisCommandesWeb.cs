namespace RigV3.Contrats.EcransMain;

// « Commandes web » (PROC_COMMANDES_WEB) : CE QUI ACCOMPAGNE L'ÉDITION DE LA VALIDATION -- l'envoi par mail de chaque document avec son
// modèle, l'imprimante et « Garder par défaut », la file d'impression du greffe. Lot 2 du plan « Commandes web : parité complète avec
// NéoRIG à jour » (03/12/2026). Repris de NéoRIG (origin/dev de D:\RIG-V3) : IEnvoiEditionParMail et EnvoiEditionParMailErrors
// (src\RIG.Application\Rcs\CommandesWeb\Contracts\IEnvoiEditionParMail.cs), IModelesMailRepository et ModelesMail.cs, ISortieEditionRepository
// et EnregistrerImprimanteParDefautService ; le serveur : Serveur/Socle/EcransMain/EnvoisCommandesWeb.cs.

/// <summary>Les adresses de la lecture des réglages d'envoi et du geste « Garder par défaut », et les champs que Valider en reçoit.</summary>
public static class RoutesEnvoisCommandesWeb
{
    public const string Apercu = "/ecrans-main/{greffe}/commandes-web/apercu";
    public const string ChampPieces = "PiecesCommande";

    /// <summary>GET <see cref="EnvoisCommandesWebLus"/> : les modèles de mail proposés, les imprimantes, la sortie du greffe.</summary>
    public const string Reglages = "/ecrans-main/{greffe}/commandes-web/envois";

    /// <summary>
    /// POST un geste (Type = Agir, Nom = « GarderImprimante », Valeurs[<see cref="ChampImprimante"/>]) : l'imprimante devient celle du
    /// greffe (REQUI_PRINTER_DEFAULT), comme EnregistrerImprimanteParDefautService de NéoRIG ; rend un <c>ResultatGeste</c> (422 : refus).
    /// </summary>
    public const string GarderImprimante = "/ecrans-main/{greffe}/commandes-web/imprimante-par-defaut";

    /// <summary>Valider et « Garder par défaut » : l'imprimante choisie à l'écran ; absente, le paramétrage du greffe décide.</summary>
    public const string ChampImprimante = "Imprimante";

    /// <summary>Valider : l'adresse par défaut de la commande, reprise par tout document envoyé par mail sans adresse propre.</summary>
    public const string ChampAdresseMail = "AdresseMail";

    /// <summary>Valider : les documents qui partent AUSSI par mail, un <see cref="EnvoiDocument"/> par document, en JSON.</summary>
    public const string ChampEnvois = "Envois";
}

/// <summary>
/// Un document qui part aussi par mail : sa maquette (ce que le serveur édite), son libellé (nommé dans un refus), le type du modèle de
/// mail (EMAILMOD_TYPE) et son adresse propre -- vide, il prend celle de la commande (DocumentsValidation.AvecAdresse de NéoRIG).
/// </summary>
public sealed record EnvoiDocument(string Maquette, string Document, string Modele, string Adresse = "");

// Seuls les textes changent. La structure, les champs de fusion et le fichier restent au serveur.
public sealed record ChoixPieceCommande(int Commande, string Maquette, bool Retirer = false,
    string? Version = null, string[]? Textes = null);
public sealed record DemandeApercuCommande(ChoixPieceCommande Piece, Dictionary<string, string> Valeurs);
public sealed record ApercuPieceCommande(string? Refus, string? Version = null, string? Html = null, string[]? Textes = null);

/// <summary>Un modèle de mail du greffe proposé pour un document (ModeleMail de NéoRIG) : son type, son libellé d'écran, son objet.</summary>
public sealed record ModeleMailLu(string Type, string Libelle, string Sujet);

/// <summary>
/// Les réglages d'envoi des documents d'une commande : les modèles proposés et celui que le greffe pose par maquette (ModelesMailGreffe),
/// les imprimantes actives du REQUI, la sortie résolue (l'imprimante et la file d'impression, nulle en émission immédiate),
/// <c>EnvoiParDefaut</c> (le serveur est de production : les documents délivrés partent d'office, ReglagesEnvoiMail), et le motif d'une
/// sortie illisible (<c>Panne</c>, l'écran le dit).
/// </summary>
public sealed record EnvoisCommandesWebLus(ModeleMailLu[] Modeles, Dictionary<string, string> ParMaquette, string[] Imprimantes,
                                           string? Imprimante, string? File, bool EnvoiParDefaut, string? Panne = null);

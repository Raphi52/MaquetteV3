namespace RigV3.Contrats.EcransMain;

/// <summary>POST depuis le détail. Les valeurs vues servent à refuser une commande qui a changé.
/// Seul le SIREN relu en base est envoyé au service national. Réponse : DocumentEdition.</summary>
public sealed record ConsultationCommandeWeb(int Id, string Reference, string NumeroSuivi, string Etat, string Siren, string Source)
{
    public const string Route = RoutesCommandesWeb.Commandes + "/consultation";
    public const string Kbis = "KbisHorsRessort", Rne = "SyntheseRne";
}

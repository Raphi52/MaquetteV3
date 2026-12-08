namespace RigV3.Contrats.EcransGeneres;

// « COMPLÉTER » un champ d'un ecran genere (lot 21 du plan-0b5d53ce, 07/12/2026) : frmClient.frm, cmdCompleteCompte (:2006), propose le numero de
// compte d'un nouveau client a partir de ce que l'agent a tape. L'ecran demande a l'ecrivain de la procedure la valeur (RoutesEcransGeneres.Completer)
// ; rien n'est ecrit, et le champ prend la valeur rendue, ou passe en rouge avec le motif.

/// <summary>Une demande de complétion (corps de <see cref="RoutesEcransGeneres.Completer"/>).</summary>
/// <param name="Champ">Le libellé du champ (le descripteur : « N° de compte »).</param>
/// <param name="Saisie">Ce que l'agent a tapé dans le champ (le préfixe du numéro).</param>
public sealed record CompletionEcran(string Champ, string Saisie);

/// <summary>Ce que l'ecrivain calcule pour le champ.</summary>
/// <param name="Valeur">La valeur à mettre dans le champ ; null en cas de refus.</param>
/// <param name="Motif">Pourquoi le champ ne se complète pas (le message à écrire sous le champ) ; null quand il se complète.</param>
public sealed record ResultatCompletion(string? Valeur, string? Motif);

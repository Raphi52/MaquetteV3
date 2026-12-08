using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// « COMPLÉTER » un champ (lot 21 du plan-0b5d53ce, 07/12/2026 ; frmClient.frm, cmdCompleteCompte :2006). Un ecrivain qui sait calculer la valeur
// d'un champ qui se complete (ChampEcran.Completable, Pont/EcransGeneres/Descripteur.cs) implemente cette interface. Il lit la base du greffe et
// n'ecrit RIEN : la route l'appelle (ModuleEcransGeneres.cs, RoutesEcransGeneres.Completer), et l'ecran prend la valeur rendue.

/// <summary>Un ecrivain qui COMPLETE un champ : la valeur calculee a partir de ce que l'agent a tape, lue dans la base du greffe, sans rien ecrire.</summary>
public interface ICompleteurEcran
{
    /// <summary>La valeur que le champ <paramref name="champ"/> prend pour la saisie <paramref name="saisie"/> ; un motif si elle ne se complete pas.</summary>
    Task<ResultatCompletion> CompleterAsync(SqlConnection baseGreffe, string champ, string saisie, CancellationToken ct);
}

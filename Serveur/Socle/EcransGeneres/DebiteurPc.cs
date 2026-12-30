namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE DEBITEUR D'UNE PROCEDURE COLLECTIVE, en SQL (lot 20 du plan-ed72ac5b, 29/12/2026) : pcol.ProcedureCollective ne vise plus qu'un dossier (IdDossier), inscrit ou non. Ces deux
/// expressions rendent l'identifiant que les ecrans attendent : celui du dossier d'un inscrit, ou le numero d'un non-inscrit (rcs.NonInscrit.Id) ; NULL pour l'autre.
/// </summary>
internal static class DebiteurPc
{
    /// <param name="p">L'alias de pcol.ProcedureCollective.</param>
    public static string Dossier(string p) => $"(SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = {p}.IdDossier AND dos.Genre = N'Rcs')";

    /// <param name="p">L'alias de pcol.ProcedureCollective.</param>
    public static string NonInscrit(string p) => $"(SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = {p}.IdDossier)";
}

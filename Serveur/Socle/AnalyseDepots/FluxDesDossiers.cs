using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LES FLUX DCA DEMATERIALISES D'UN DOSSIER RCS (route <see cref="RoutesAnalyseDepots.Dossier"/>, lot 5 du plan-d1e0a60a). L'ecran DCA ne
/// connait que ce que l'agent saisit -- « Dossier RCS › Numéro de gestion » ou « SIREN » -- et les routes de l'analyse prennent l'identifiant
/// du flux (v2.DEMAT_DCA.DMTDCA_ID_DMTDCA) : cette lecture fait le lien, en lecture seule.
///
/// Le dossier : celui du numero de gestion (rcs.Dossier.NumeroGestion, comme DepotsRcsV2.TrouverAsync), sinon, pour neuf chiffres, le
/// DERNIER dossier de ce SIREN (« Siren=LAST » de RIG v2, PROC_DCA.cs:601 ; EcrivainComptesAnnuels.ParSirenAsync). Ses flux : les demandes
/// DCADEMAT du dossier (DMND_ID_DSRCS, comme LecteurComptesAnnuels), supprimees (etat X) exceptees, et leurs lignes v2.DEMAT_DCA, le plus
/// recent en tete. La cloture : DMTDCA_DATE_CLOTURE, sinon celle du JSON INPI (DossierDca.Cloture() : RIG v2 ne remplit la colonne que pour un
/// flux XBRL, PROC_DCA.cs:1687-1688). Une base sans table v2.DEMAT_DCA : aucun flux.
/// </summary>
internal static class FluxDesDossiers
{
    /// <summary>Le plafond des flux rendus : un dossier en a un par exercice, rarement plus de quelques-uns.</summary>
    internal const int Plafond = 50;

    /// <summary>La longueur maximale de ce que l'ecran envoie (numero de gestion ou SIREN, blancs compris).</summary>
    internal const int LongueurMax = 30;

    private const string ParNumero = "SELECT TOP (1) Id, NumeroGestion FROM rcs.Dossier WHERE Genre = 'Rcs' AND NumeroGestion = @cle ORDER BY Id";
    private const string ParSiren = "SELECT TOP (1) Id, NumeroGestion FROM rcs.Dossier WHERE Genre = 'Rcs' AND REPLACE(Siren, ' ', '') = @cle ORDER BY Id DESC";

    private static readonly string RequeteFlux = $"""
        SELECT TOP ({Plafond}) m.DMTDCA_ID_DMTDCA, d.DMND_ID_DMND, d.DMND_ETAT_DEMANDE, m.DMTDCA_ORIGINE, m.DMTDCA_DATE_CLOTURE,
               m.DMTDCA_DATE_CREATION, m.DMTDCA_XMLT
        FROM v2.DEMANDE AS d JOIN v2.DEMAT_DCA AS m ON m.DMTDCA_ID_DMND = d.DMND_ID_DMND
        WHERE d.DMND_ID_DSRCS = @dossier AND d.DMND_CODE_PROSS = 'DCADEMAT' AND d.DMND_ETAT_DEMANDE <> 'X'
        ORDER BY m.DMTDCA_ID_DMTDCA DESC
        """;

    /// <summary>Le refus de ce que l'ecran envoie (vide, trop long) ; null s'il se cherche.</summary>
    internal static string? Refus(string? dossier)
        => string.IsNullOrWhiteSpace(dossier) ? "dossier absent : le numéro de gestion ou le SIREN du dossier RCS est attendu"
         : dossier.Length > LongueurMax ? $"dossier « {dossier[..LongueurMax]}… » trop long : un numéro de gestion ou un SIREN est attendu"
         : null;

    /// <summary>Le dossier <paramref name="dossier"/> (numero de gestion ou SIREN) et ses flux ; null si aucun dossier RCS ne lui repond.</summary>
    internal static async Task<FluxDuDossier?> LireAsync(SqlConnection baseGreffe, string dossier, CancellationToken ct)
    {
        var cle = dossier.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        var trouve = (await Rangee.ToutesAsync(baseGreffe, ParNumero, ct, new SqlParameter("@cle", cle))).FirstOrDefault();
        if (trouve is null && cle.Length == 9 && cle.All(char.IsAsciiDigit))
            trouve = (await Rangee.ToutesAsync(baseGreffe, ParSiren, ct, new SqlParameter("@cle", cle))).FirstOrDefault();
        if (trouve?.N("Id") is not { } id) return null;

        var flux = new List<FluxDcaDuDossier>();
        if (await TableDematAsync(baseGreffe, ct))
            foreach (var r in await Rangee.ToutesAsync(baseGreffe, RequeteFlux, ct, new SqlParameter("@dossier", id)))
            {
                var cloture = r.D("DMTDCA_DATE_CLOTURE") ?? FluxInpi.Lire(r.T("DMTDCA_XMLT")) switch
                {
                    { Lu: true, DateCloture: { } c } => c,
                    { Lu: true, DateFin: { } f } => f,
                    _ => (DateTime?)null,
                };
                flux.Add(new FluxDcaDuDossier(r.N("DMTDCA_ID_DMTDCA") ?? 0, r.N("DMND_ID_DMND") ?? 0, r.T("DMND_ETAT_DEMANDE"), r.T("DMTDCA_ORIGINE"),
                                              cloture?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.D("DMTDCA_DATE_CREATION")));
            }
        return new FluxDuDossier(trouve.T("NumeroGestion"), flux);
    }

    private static async Task<bool> TableDematAsync(SqlConnection baseGreffe, CancellationToken ct)
        => (await Rangee.ToutesAsync(baseGreffe, "SELECT CONVERT(int, CASE WHEN OBJECT_ID(N'v2.DEMAT_DCA') IS NULL THEN 0 ELSE 1 END) AS Existe", ct))
           .FirstOrDefault()?.N("Existe") == 1;
}

using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Modification d'un commerçant » (PROC_MA1, processus MA1 et MAC de RIG v2), lot 4 du plan-30d57fd7, 26/12/2026 : les demandes de modification d'un commercant ou d'un
/// agent commercial, lues et etablies comme celles d'une societe (LecteurModificationRcs.cs : le filtre, l'ordre, la regle d'etat). Ce que le geste ecrit :
/// EcrivainModificationRcs.Commercant.cs. RIG_DEV depuis 2025 : 953 MA1 et 82 MAC validees, puis 2 MA2, 3 MI1 et 3 MA1A2 (lot 11, 30/12/2026).
/// </summary>
internal sealed class LecteurModificationCommercant : IChoixEcran
{
    internal const string CodeEcran = "PROC_MA1", CodeCommercant = "MA1", CodeAgent = "MAC", CodeSecondaire = "MA2", CodeEirl = "MI1";
    internal static readonly string[] Codes = [CodeCommercant, CodeAgent, CodeSecondaire, CodeEirl, "MA1A2"];

    /// <summary>Les marches faites d'une modification validee (la facturation est facultative : un micro-entrepreneur ne paie pas), et « Réclamation ou refus ».</summary>
    internal static readonly int[] Obligatoires = [0, 1, 2];
    internal const int MarcheReclamation = 12;

    public string Procedure => CodeEcran;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LecteurModificationRcs.LireAsync(baseGreffe, Codes, r => LecteurModificationRcs.Ligne(r, Obligatoires, MarcheReclamation), plafond, ct);

    /// <summary>L'etablissement a modifier se choisit au dossier ; les codes, a leur libelle.</summary>
    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
    {
        var listes = await InscritsDuDossier.ListesAsync(baseGreffe, ct);
        listes["evenements"] = await InscritsDuDossier.EvenementsAsync(baseGreffe, EcrivainModificationRcs.CodesAutresCommercant, ct);
        listes["evenementsEtablissement"] = await InscritsDuDossier.EvenementsAsync(baseGreffe, EcrivainModificationRcs.CodesEtablissementCommercant, ct);
        listes["mentions"] = await InscritsDuDossier.CodesAsync(baseGreffe, "SELECT Code, Libelle FROM rcs.TypeMention WHERE EstActif = 1 ORDER BY 2", ct);
        listes["locaux"] = [.. EcrivainModificationRcs.StatutsLocal.Select(s => new CodeAChoisir(s.Code, s.Libelle))];
        if (demande.Length + dossier.Length == 0 || await InscritsDuDossier.DossierAsync(baseGreffe, demande, dossier, ct) is not { } trouve)
            return await InscritsDuDossier.SansDossierAsync(baseGreffe, demande, dossier, listes, ct);
        return new ChoixEcran(trouve.Nom, new Dictionary<string, InscritAuDossier[]> { [InscritsDuDossier.Commercant] = await InscritsDuDossier.CommercantAsync(baseGreffe, trouve.Id, ct), [InscritsDuDossier.Etablissements] = await InscritsDuDossier.EtablissementsAsync(baseGreffe, trouve.Id, ct) }, listes);
    }
}

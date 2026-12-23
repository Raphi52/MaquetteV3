using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Injonctions des surveillances » (PROC_ISURV) : « Générer les injonctions » des dossiers coches. Lot 10 du plan-9ec7f16d, 23/12/2026.
///
/// SOURCE (RIG v2) : SURVEILLANCES\PROC_ISURV\PROC_ISURV.cs ; la liste : LecteurSurveillancesDossiers ; l'etape « Cabinet et décision » et ce qu'une injonction ecrit :
/// InjonctionsIsurv. SDCA : EcrivainInjonctionsComptesAnnuels (une par exercice) ; SDBE : EcrivainInjonctionsBeneficiaires (la diligence relancee, ou le dossier d'avant 2018
/// sans diligence) ; les autres, celles du juge commis (SAGREM, SPERT, SDUREE...) : une par dossier, le juge commis demandeur, la societe defenderesse, SANS intervenant
/// (PrepaParties, branche JugeCommis), sur la diligence en cours de la surveillance (DossierRCS.CreerRelanceInjonction).
/// Aucune injonction du juge commis depuis 2025 dans RIG_DEV (3 434 SDCA, 420 SDBE) : ce dernier cas est tenu par le banc, sans piece de RIG v2 a comparer.
/// </summary>
internal sealed class EcrivainInjonctionsSurveillances : IEcrivainEcran
{
    public string Procedure => "PROC_ISURV";
    public string Ecran => "Injonctions des surveillances";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (lots, refus) = await LecteurSurveillancesDossiers.CocheesAsync(geste, RechercheSurveillancesV2.Injonction, ct);
        if (lots is null) return refus!;
        return await EnjoindreAsync(geste, lots, ct);
    }

    /// <summary>Les injonctions des lignes <paramref name="lots"/>, surveillance par surveillance ; le recapitulatif de la premiere qui en rend un va au poste.</summary>
    internal static async Task<IssueGeste> EnjoindreAsync(GesteEnCours geste, IReadOnlyList<(ListeSurveillancesV2.Liste Liste, List<ListeSurveillancesV2.Ligne> Cochees)> lots, CancellationToken ct)
    {
        var faits = new List<IssueGeste.Fait>();
        foreach (var (liste, cochees) in lots.Where(l => l.Cochees.Count > 0))
        {
            var nature = liste.Nature.Code;
            var issue = nature switch
            {
                "SDCA" => await new EcrivainInjonctionsComptesAnnuels().JouerAsync(geste.Pour(geste.Demande with { Nom = null, Ids = [.. cochees.Select(DossierSeul)] }), ct),
                "SDBE" => await new EcrivainInjonctionsBeneficiaires().JouerAsync(geste.Pour(geste.Demande with { Nom = null, Ids = await DiligencesAsync(geste, nature, cochees, ct) }), ct),
                _ => await JugeCommisAsync(geste, nature, cochees, ct),
            };
            if (issue is IssueGeste.Refus r)
                return IssueGeste.Refuser(r.Motif, [.. cochees.Select(l => IssueGeste.Ligne(l.Id, r.Motif)), .. r.Erreurs.Where(e => e.Id is null && e.Champ.Length > 0)]);
            faits.Add((IssueGeste.Fait)issue);
        }
        return new IssueGeste.Fait(string.Join(" ", faits.Select(f => f.Message)), [.. faits.SelectMany(f => f.Traces)], [.. faits.SelectMany(f => f.Ids)])
        {
            Fichier = faits.Select(f => f.Fichier).FirstOrDefault(f => f is not null), Editions = [.. faits.SelectMany(f => f.Editions)], Avertissement = faits.Any(f => f.Avertissement),
        };
    }

    private static string DossierSeul(ListeSurveillancesV2.Ligne l) => LecteurInjonctionsComptesAnnuels.PrefixeDossier + l.Trouve.IdDossier.ToString(CultureInfo.InvariantCulture);

    /// <summary>La diligence en cours de chaque dossier (la derniere) ; « dossier:id » sans diligence.</summary>
    private static async Task<string[]> DiligencesAsync(GesteEnCours geste, string nature, IReadOnlyList<ListeSurveillancesV2.Ligne> lignes, CancellationToken ct)
    {
        var ids = new List<string>();
        foreach (var l in lignes) ids.Add((await DiligenceAsync(geste, nature, l.Trouve.IdDossier, ct))?.ToString(CultureInfo.InvariantCulture) ?? DossierSeul(l));
        return [.. ids];
    }

    private static async Task<int?> DiligenceAsync(GesteEnCours geste, string nature, int idDossier, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) g.Id FROM rcs.Diligence AS g JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
            WHERE a.IdDossier = @d AND g.NatureDiligence = @n AND g.EtatDiligence = '1' ORDER BY g.Id DESC
            """, ct, new SqlParameter("@d", idDossier), new SqlParameter("@n", nature)) is int id ? id : null;

    private static async Task<IssueGeste> JugeCommisAsync(GesteEnCours geste, string nature, IReadOnlyList<ListeSurveillancesV2.Ligne> lignes, CancellationToken ct)
    {
        var (contexte, refus) = await InjonctionsIsurv.PreparerAsync(geste, nature, ct);
        if (contexte is null) return refus!;
        var aEnjoindre = new List<(InjonctionsIsurv.Dossier Dossier, int Diligence)>();
        var fautives = new List<string>();
        foreach (var l in lignes)
        {
            var (dossier, refusDossier) = await InjonctionsIsurv.DossierAsync(geste, l.Trouve.IdDossier, ct, avecIntervenant: false);
            if (dossier is null) { fautives.Add(refusDossier!); continue; }
            // CreerRelanceInjonction (DossierRCS.cs) : une seule diligence en cours de la nature, sinon la sauvegarde est annulee.
            var enCours = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, """
                SELECT COUNT(*) FROM rcs.Diligence AS g JOIN rcs.Action AS a ON a.Id = g.IdActionRcs WHERE a.IdDossier = @d AND g.NatureDiligence = @n AND g.EtatDiligence = '1'
                """, ct, new SqlParameter("@d", l.Trouve.IdDossier), new SqlParameter("@n", nature)), CultureInfo.InvariantCulture);
            if (enCours != 1) { fautives.Add($"{dossier.Nom} : {enCours} diligences de type {nature} avec un état en cours trouvée(s). Sauvegarde annulée"); continue; }
            aEnjoindre.Add((dossier, (await DiligenceAsync(geste, nature, l.Trouve.IdDossier, ct))!.Value));
        }
        if (fautives.Count > 0) return IssueGeste.Refuser(string.Join(" ", fautives));
        var (lot, refusLot) = await InjonctionsIsurv.LotAsync(geste, nature, aEnjoindre.Count, ct);
        if (lot is null) return IssueGeste.Refuser(refusLot!);
        var faites = new List<InjonctionsIsurv.Enjointe>();
        var recapitulatif = new List<string[]>();
        foreach (var (dossier, diligence) in aEnjoindre)
        {
            var (faite, refusInjonction) = await InjonctionsIsurv.EnjoindreAsync(geste, contexte, dossier, diligence, null, null, lot.Value, ct);
            if (faite is null) return IssueGeste.Refuser(refusInjonction!);
            faites.Add(faite);
            recapitulatif.Add([faite.Role, dossier.NumeroGestion, dossier.Siren ?? "", dossier.Designation, faite.NumeroFacture]);
        }
        return new IssueGeste.Fait(InjonctionsIsurv.Message(faites, aEnjoindre.Count, contexte.Saisie) + " Récapitulatif des injonctions enregistré sur le poste.",
            [.. faites.SelectMany(f => f.Traces)], [.. faites.Select(f => f.IdInstance.ToString(CultureInfo.InvariantCulture))])
        { Fichier = EcrivainInjonctionsComptesAnnuels.FichierRecapitulatif(geste, recapitulatif, EcrivainInjonctionsComptesAnnuels.ColonnesRecapitulatifBeneficiaires) };
    }
}

using System.Globalization;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Relances des surveillances » (PROC_RSURV) : « Relancer » les dossiers coches, « Écarter sans courrier » ceux de S123-125. Lot 10 du plan-9ec7f16d, 23/12/2026.
///
/// SOURCE (RIG v2) : SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs. La liste : LecteurSurveillancesDossiers. CE QUI S'ECRIT, un lot par groupe :
///   - SDCA : EcrivainRelancesComptesAnnuels (la relance 1 des exercices du dossier) ; SDBE : EcrivainRelancesBeneficiaires -- les ecrivains de leurs ecrans, au nom de lot de
///     PROC_RSURV (« Relances du groupe ... ») ; les autres surveillances : RelancesSurveillancesV2.
/// CONTROLES : au moins une ligne, 1 500 au plus (DoVerifier) ; chaque ligne encore proposee par la recherche et non bloquee. Une seule fautive : rien n'est ecrit.
/// ECART (nomme) : dans un groupe qui melerait SDCA, SDBE et d'autres surveillances, RIG v2 fait un seul lot, la V3 un par moteur ; dans RIG_DEV, le groupe du president n'a
/// que SDCA et SDBE, et aucune relance SDBE depuis 2025.
/// </summary>
internal sealed class EcrivainRelancesSurveillances : IEcrivainEcran
{
    public string Procedure => "PROC_RSURV";
    public string Ecran => "Relances des surveillances";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (Pont/EcransGeneres/Surveillances.cs), au mot pres.</summary>
    internal const string Relancer = "Relancer", Ecarter = "Écarter sans courrier";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom is { Length: > 0 } n ? n : Relancer;
        if (nom is not (Relancer or Ecarter)) return IssueGeste.Refuser($"Geste « {nom} » inconnu des relances des surveillances.");
        var (lots, refus) = await LecteurSurveillancesDossiers.CocheesAsync(geste, RechercheSurveillancesV2.Relance, ct);
        if (lots is null) return refus!;
        var fautives = lots.SelectMany(l => l.Cochees.Select(c => (c.Id, Motif: nom == Ecarter && !RelancesSurveillancesV2.TraceLesEcartes(c.Surveillance.Nature)
            ? "RIG v2 n'écarte sans courrier que les dossiers de la surveillance S123-125 : laissez ce dossier décoché." : RelancesSurveillancesV2.NonReprise(c.Surveillance.Nature))))
            .Where(x => x.Motif is not null).Select(x => IssueGeste.Ligne(x.Id, x.Motif!)).ToArray();
        if (fautives.Length > 0) return IssueGeste.Refuser(fautives);

        var messages = new List<string>();
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var avertissement = false;
        async Task<IssueGeste.Refus?> AjouterAsync(IssueGeste issue, IEnumerable<ListeSurveillancesV2.Ligne> lignes)
        {
            if (issue is IssueGeste.Refus r) return (IssueGeste.Refus)IssueGeste.Refuser(r.Motif, [.. lignes.Select(l => IssueGeste.Ligne(l.Id, r.Motif))]);
            var f = (IssueGeste.Fait)issue;
            messages.Add(f.Message);
            traces.AddRange(f.Traces);
            editions.AddRange(f.Editions);
            avertissement |= f.Avertissement;
            return await Task.FromResult<IssueGeste.Refus?>(null);
        }
        foreach (var groupe in lots.Where(l => l.Cochees.Count > 0).GroupBy(l => l.Cochees[0].Surveillance.Groupe))
        {
            foreach (var (_, cochees) in groupe.Where(l => l.Liste.Nature.Code is "SDCA" or "SDBE"))
            {
                IEcrivainEcran ecrivain = cochees[0].Surveillance.Nature == "SDCA" ? new EcrivainRelancesComptesAnnuels { GroupeDuLot = groupe.Key, ExercicesDeLaListe = [.. cochees.SelectMany(l => l.Trouve.Exercices)] } : new EcrivainRelancesBeneficiaires();
                var ids = cochees.Select(l => LecteurRelancesComptesAnnuels.PrefixeDossier + l.Trouve.IdDossier.ToString(CultureInfo.InvariantCulture)).ToArray();
                if (await AjouterAsync(await ecrivain.JouerAsync(geste.Pour(new GesteEcran(TypeGeste.Agir, ids, new Dictionary<string, string>(StringComparer.Ordinal))), ct), cochees) is { } r) return r;
            }
            var autres = groupe.Where(l => l.Liste.Nature.Code is not ("SDCA" or "SDBE")).ToList();
            if (autres.Count == 0) continue;
            var natures = autres.Select(l => nom == Ecarter
                ? new RelancesSurveillancesV2.ParNature(l.Liste.Nature, l.Liste.Relance, [], [.. l.Cochees.Select(c => c.Trouve)])
                : new RelancesSurveillancesV2.ParNature(l.Liste.Nature, l.Liste.Relance, [.. l.Cochees.Select(c => c.Trouve)])).ToList();
            if (await AjouterAsync(await RelancesSurveillancesV2.RelancerAsync(geste, groupe.Key, natures, ct), autres.SelectMany(l => l.Cochees)) is { } refusLot) return refusLot;
        }
        return (IssueGeste.Fait)IssueGeste.Ecrit(string.Join(" ", messages), geste.Demande.Ids, [.. traces]) with { Editions = [.. editions], Avertissement = avertissement };
    }
}

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Relancer » les sociétés sans activité depuis deux ans (PROC_SSAC2A ; lot 32 du plan-30d57fd7, 02/01/2027). La liste : LecteurRelancesSansActivite.cs.
///
/// SOURCE (RIG v2, moteur VB6) : ULT_0DILCOL.cls (l'action, la diligence, la relance), ULT_9LIGNESURV.cs:291 et suivantes (les demandes et les éditions ; réglage AMDRO_3_IMP, LRSS, 3 mois), et les
/// 210 relances de RIG_DEV. CE QUI S'ÉCRIT :
///   - le lot : une demande validée, sans dossier, et sa liste (LDIL_1_IMP) ;
///   - par société : l'action SSAC2A, la diligence, la relance 1 et sa limite à trois mois ; une demande validée « Relance 1 par LRAR au SS », qui cite le lot (RIG v2 n'en fait pas la mère) ;
///     la lettre recommandée avec accusé, et deux éditions au siège : la lettre AMDRO_3_IMP et l'imprimé de La Poste ILRAR_2_IMP (bac LRAR).
/// Le libellé de la relance n'est pas gardé : la base V3 n'a plus cette colonne (RCS-002_modele-cible.sql).
/// </summary>
internal sealed class EcrivainRelancesSansActivite : IEcrivainEcran
{
    public string Procedure => "PROC_SSAC2A";
    public string Ecran => "Relances des sociétés sans activité";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Code = "SSAC2A", Relancer = "Relancer", ChampInterlocuteur = "Me nommer comme interlocuteur";
    private const int Maximum = 1500;

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is { Length: > 0 } nom && nom != Relancer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Cochez au moins une société à relancer.");
        if (ids.Length > Maximum) return IssueGeste.Refuser($"Relancez {Maximum} sociétés au plus à la fois ({ids.Length} cochées).");

        // ------------------------------------------------ LES SOCIÉTÉS, relues par la recherche de la liste ; une seule fautive : rien n'est écrit.
        var (sql, parametres, refus) = LecteurRelancesSansActivite.Requete(c => geste.Demande.Valeurs.GetValueOrDefault(c) is { } v && !string.IsNullOrWhiteSpace(v) ? v : null, null, geste.Maintenant, Maximum,
            [.. ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)]);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var societes = new List<LecteurRelancesSansActivite.Societe>();
        await using (var r = await geste.LireAsync(sql, ct, parametres))
            while (await r.ReadAsync(ct)) societes.Add(LecteurRelancesSansActivite.Lue(r));
        var fautives = ids.Where(i => societes.All(s => s.IdDossier.ToString(CultureInfo.InvariantCulture) != i))
            .Select(i => IssueGeste.Ligne(i, "Cette société n'est plus à relancer : déjà relancée, ou son dossier a changé. Rafraîchissez la liste.")).ToList();
        var adresses = new Dictionary<int, int>();
        foreach (var s in societes)
            if (await DestinataireDossierV2.AdresseReferentAsync(geste, s.IdDossier, ct) is { } adresse) adresses[s.IdDossier] = adresse;
            else fautives.Add(IssueGeste.Ligne(s.IdDossier.ToString(CultureInfo.InvariantCulture), $"{s.Designation} n'a pas d'adresse de siège : complétez son dossier."));
        if (fautives.Count > 0) return IssueGeste.Refuser([.. fautives]);

        // ------------------------------------------------ LE LOT
        var (jour, compte) = (geste.Maintenant.Date, await DemandesRcs.CompteAsync(geste, ct));
        var limite = jour.AddMonths(3);
        var affaire = await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant }, ct);
        var (lot, refusLot) = await DemandeClotureeV2.EcrireAsync(geste, Code, $"Surveillance créée sans activité + 2 ans - Relance 1 - Nombre d'occurrences : {societes.Count}", affaire, ct, modeArrivee: "PTT");
        if (lot is null) return IssueGeste.Refuser(refusLot!);
        var vide = await EditionsALaDemande.DestinataireAsync(geste, new Dictionary<string, object?> { ["EstAdresseLibre"] = true, ["EstClient"] = true }, ct);
        await LignesEditionV2.AjouterAsync(geste, lot.Id, "LDIL_1_IMP", 1, null, "sceau-et-signature", ct, idDestinataire: vide, idCompte: compte);

        // ------------------------------------------------ CHAQUE SOCIÉTÉ
        var parametre = $"IDDemandeSDCA={lot.Id}" + (EditionsRcsV2.Coche(geste.Demande.Valeurs.GetValueOrDefault(ChampInterlocuteur) ?? "") && compte is { } moi ? $";IDUtilisateur={moi}" : "");
        var traces = new List<TraceGeste>();
        foreach (var s in societes)
        {
            var action = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?> { ["IdDossier"] = s.IdDossier, ["CodeProcessus"] = Code, ["EtatAction"] = "2" }, ct);
            var diligence = await geste.InsererAsync("rcs.Diligence", "Id", new Dictionary<string, object?>
            {
                ["IdActionRcs"] = action, ["OrigineInformation"] = "G", ["NatureDiligence"] = Code, ["MotifDiligence"] = "MULTI", ["EtatDiligence"] = "1", ["EtatRelance"] = "2",
            }, ct);
            await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
            {
                ["IdDiligence"] = diligence, ["NumeroOrdre"] = (short)1, ["Auteur"] = "3", ["Intervenant"] = "1", ["DateRelance"] = jour, ["TypeRelance"] = "R", ["TypeDocument"] = "LRSS", ["DateLimite"] = limite,
                ["EstFacturee"] = false,
            }, ct);

            var (demande, refusDemande) = await DemandeClotureeV2.EcrireAsync(geste, Code, $"Relance 1 par LRAR au SS - {s.Designation}", null, ct);
            if (demande is null) return IssueGeste.Refuser(refusDemande!);
            await DemandesRcs.LierAsync(geste, demande.Id, ct, ("IdDossier", s.IdDossier), ("IdAction", action));
            await geste.EcrireAsync("UPDATE rcs.Demande SET NumeroIndicatif = @g, Parametre = @p WHERE Id = @d", ct, new SqlParameter("@g", s.Numero), new SqlParameter("@p", parametre), new SqlParameter("@d", demande.Id));

            var numero = await EditionsRcsV2.NumeroLrarAsync(geste, ct);
            await EditionsRcsV2.LettreAsync(geste, numero, new Dictionary<string, object?>
            {
                ["IdAdresse"] = adresses[s.IdDossier], ["IdDossier"] = s.IdDossier, ["DateEnvoi"] = jour, ["Denomination"] = s.Designation.Length > 70 ? s.Designation[..70] : s.Designation,
                ["Reference1"] = s.Numero, ["Reference2"] = "Surveillance", ["EstAvecAccuse"] = true, ["TauxRecommandation"] = "R1",
            }, ct);
            var siege = await EditionsALaDemande.DestinataireAsync(geste, new Dictionary<string, object?>
            {
                ["Nom"] = s.Designation, ["BlocAdresse"] = $"{s.Designation}|{await EditionsEvenement.BlocAdresseAsync(geste, adresses[s.IdDossier], ct)}", ["IdAdresse"] = adresses[s.IdDossier], ["TypeAdresse"] = "P",
            }, ct);
            await LignesEditionV2.AjouterAsync(geste, demande.Id, "AMDRO_3_IMP", 1, null, "sceau-et-signature", ct, idDestinataire: siege, idCompte: compte);
            await LignesEditionV2.AjouterAsync(geste, demande.Id, "ILRAR_2_IMP", 2, null, "sceau-et-signature", ct, bac: "LRAR", idDestinataire: siege, idCompte: compte);
            traces.Add(new TraceGeste("dossier", $"la relance de {s.Designation}, sans activité", s.IdDossier.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>
            {
                ["Relance"] = $"relance 1 {Code} du {FormeLigne.Date(jour)}, limite {FormeLigne.Date(limite)}", ["Diligence"] = diligence.ToString(CultureInfo.InvariantCulture), ["Demande"] = demande.Numero, ["Recommande"] = numero ?? "sans numéro",
            }));
        }
        var s1 = societes.Count > 1 ? "s" : "";
        return IssueGeste.Ecrit($"{societes.Count} société{s1} sans activité relancée{s1} par lettre recommandée : lot {lot.Numero}, réponse attendue avant le {FormeLigne.Date(limite)} ; lettre{s1}, imprimé{s1} de La Poste et liste mis dans la file des éditions.",
            ids, [.. traces]);
    }
}

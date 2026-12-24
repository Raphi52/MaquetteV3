using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Corriger une inscription » (PROC_XINS). Lot 11 du plan-9ec7f16d, 23/12/2026. Écran : Pont/EcransGeneres/InscriptionsExistantes.cs ; liste et fiche : LecteurInscriptionsExistantes.cs.
///
/// SOURCE : RIG\DLL\Processus\Inscriptions\PROC_XINS\PROC_XINS.cs. L'inscription se corrige en place, radiée ou non : ses dates (_RefreshUltXins, OPE_INSCRIPTION.cs:136-148), sa créance et chacune de ses listes
/// (ContenuInscriptionV2.cs), sa radiation (:93-104, :176-184) : posée, corrigée ou retirée. La demande naît validée, au nom de l'inscription (NomDemandeValidee), à son registre et à sa formalité (:164-187), SANS
/// facture (DoGetArticles vide, :83-85) ; une seule édition, le récépissé (DoGenererEditions sans bordereau), au client que l'écran propose ou nomme.
///
/// NON REPRIS : le numéro et le type d'une inscription (RIG v2 les montre sans les laisser changer) ; un bateau (voir DemandeInscriptionV2).
/// </summary>
internal sealed class EcrivainCorrectionInscription : IEcrivainEcran
{
    public string Procedure => "PROC_XINS";
    public string Ecran => "Corriger une inscription";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string Processus = "XINS", SectionRadiation = "Radiation", ChampDate = "Date de la radiation", ChampTexte = "Texte de la radiation", ChampSupprimer = "Supprimer la radiation";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (cible, refusCible) = await DemandeInscriptionV2.CibleAsync(geste, Processus, "de la correction de l'inscription", (i, _) => $"Correction de l'inscription {i.Numero}", ct);
        if (cible is null) return refusCible!;
        var (i, d) = cible;
        if (await DemandeInscriptionV2.RefusEntreeAsync(geste, cible, false, false, ct) is { } entree) return IssueGeste.Refuser(entree);

        var erreurs = new List<ChampEnErreur>();
        var changements = await ContenuInscriptionV2.ControlerAsync(geste, i.Id, i.IdCreance, ContenuInscriptionV2.Toutes, erreurs, ct);
        var radiation = await RadiationAsync(geste, i, erreurs, ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        var (client, _, refusClient) = await FacturationV2.ClientsAsync(geste, null, Processus, ct, await EcrivainMentionsEnMarge.CreancierAsync(geste, i.Id, ct));
        if (client is null) return refusClient!;
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? destinataire)
        {
            yield return new(EcrivainInscriptionsEndettement.SansRecepisse, "LOT2_RECEPISSE_INS", idDemande, EditionsRcsV2.TypeEdition.Immediat, i.Numero, destinataire) { Source = DemandeInscriptionV2.Source(i.Id) };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Écritures (aucun contrôle après).
        var creance = i.IdCreance;
        if (creance is null && changements.Any(c => c.Liste == ContenuInscriptionV2.Creance)) creance = await ContenuInscriptionV2.CreanceNeuveAsync(geste, i.Id, ct);
        if (await ContenuInscriptionV2.AppliquerAsync(geste, changements, i.Id, creance, travail, null, ct) is { } refusContenu) return IssueGeste.Refuser(refusContenu);
        if (radiation.Action is { } action) await action();
        await geste.EcrireAsync("UPDATE rec.Inscription SET DateMaj = @jour WHERE Id = @i", ct, new SqlParameter("@jour", geste.Maintenant.Date), new SqlParameter("@i", i.Id));
        await ContenuInscriptionV2.AssurerFormalitesAsync(geste, i.Id, travail, ct);
        int? formalite = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) FMEDT_ID_FMEDT FROM v2.FORMALITE_ENDETTEMENT WHERE FMEDT_ID_INSCR = @i ORDER BY FMEDT_ID_FMEDT", ct, new SqlParameter("@i", i.Id)))
            if (await r.ReadAsync(ct)) formalite = r.GetInt32(0);
        var (designation, _) = await EcrivainMentionsEnMarge.DebiteursAsync(geste, i.Id, ct);
        var (demande, refusDemande) = await DemandeInscriptionV2.ValiderAsync(geste, d, $"{designation} ({EcrivainInscriptionsEndettement.ProcessusDuType(i.Type)})", i.Id, i.Numero, i.Registre, formalite, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await EcrivainInscriptionsEndettement.EcrireChoixParDefautAsync(geste, demande.Id, i.Type, i.Id, ct);
        // Sans client nommé, le récépissé part au créancier TEL QU'IL VIENT D'ÊTRE CORRIGÉ.
        if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length == 0) client = await EcrivainMentionsEnMarge.CreancierAsync(geste, i.Id, ct) ?? client;
        var (idClient, _) = await FacturationV2.ClientAsync(geste, client, ct);
        var editions = await DemandeInscriptionV2.EcrireEditionsAsync(geste, Prevues(demande.Id, await EcrivainInscriptionsEndettement.DestinataireAsync(geste, idClient, ct)), parametres, demande.Numero, ct);
        var corrige = changements.Select(c => c.Liste.Champ.Length > 0 ? c.Liste.Champ : c.Liste.Section).Concat(radiation.Dit is { } dit ? [dit] : []).ToArray();
        return await EcrivainInscriptionsEndettement.AvecEditionsAsync(geste, demande.Id, ct, new IssueGeste.Fait(
            $"Inscription {i.Numero} {(corrige.Length == 0 ? "enregistrée sans changement" : $"corrigée ({string.Join(", ", corrige)})")}, demande {demande.Numero} validée ; {EditionsRcsV2.Message(editions)}.",
            [new TraceGeste("dossier", $"l'inscription {i.Numero}", i.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                 new { Demande = demande.Numero, Corrige = corrige, Details = changements.Select(c => new { c.Liste.Table, Lignes = c.Lignes.Select(l => new { l.Id, Colonnes = l.Colonnes.Keys }), Retirees = c.Supprimees }) }),
             .. EditionsRcsV2.Traces(editions)],
            [$"I{i.Id.ToString(CultureInfo.InvariantCulture)}"]));
    }

    /// <summary>La radiation, posée, corrigée ou retirée : contrôlée ici, écrite après. Retirer une radiation délie son acte (il reste à l'inscription) et supprime sa formalité.</summary>
    private static async Task<(Func<Task>? Action, string? Dit)> RadiationAsync(GesteEnCours geste, DemandeInscriptionV2.Inscription i, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        int? existante = null;
        DateTime? date = null;
        var texte = "";
        await using (var r = await geste.LireAsync("SELECT TOP (1) RDTTL_ID_RDTTL, RDTTL_DATE_RADIATION, RDTTL_TEXTE_RADIATION FROM v2.RADIATION_TOTALE WHERE RDTTL_ID_INSCR = @i", ct, new SqlParameter("@i", i.Id)))
            if (await r.ReadAsync(ct)) (existante, date, texte) = (r.GetInt32(0), r.GetDateTime(1), FormeLigne.Texte(r, "RDTTL_TEXTE_RADIATION"));
        var (dateSaisie, texteSaisi) = (geste.Valeur(SectionRadiation, ChampDate)?.Trim(), geste.Valeur(SectionRadiation, ChampTexte)?.Trim());
        if (DemandeInscriptionV2.Coche(geste.Valeur(SectionRadiation, ChampSupprimer)))
        {
            if (existante is null) erreurs.Add(IssueGeste.Champ(SectionRadiation, ChampSupprimer, "Cette inscription n'est pas radiée."));
            return (async () =>
            {
                await geste.EcrireAsync("DELETE FROM v2.FORMALITE_ENDETTEMENT WHERE FMEDT_ID_RDTTL = @r", ct, new SqlParameter("@r", existante));
                await geste.EcrireAsync("UPDATE v2.ACTE_ENDETTEMENT SET ACEND_ID_RDTTL = NULL WHERE ACEND_ID_RDTTL = @r", ct, new SqlParameter("@r", existante));
                await geste.EcrireAsync("DELETE FROM v2.RADIATION_TOTALE WHERE RDTTL_ID_RDTTL = @r", ct, new SqlParameter("@r", existante));
            }, "radiation retirée");
        }
        if (dateSaisie is null && texteSaisi is null) return (null, null);
        if (dateSaisie is not null)
        {
            var lue = CreationV2.Date(dateSaisie);
            if (dateSaisie.Length > 0 && lue is null) erreurs.Add(IssueGeste.Champ(SectionRadiation, ChampDate, $"« {ChampDate} » : date illisible ({dateSaisie})."));
            else if (lue is null && existante is not null) erreurs.Add(IssueGeste.Champ(SectionRadiation, ChampDate, $"Pour retirer la radiation, cochez « {ChampSupprimer} »."));
            date = lue;
        }
        if (texteSaisi is not null) texte = texteSaisi;
        if (date is null)
        {
            // Le texte sans la date : RIG v2 l'ignore sans le dire (IsRadiationTotaleSaisie, OPE_RADIATION_TOTALE.cs:36-40) ; la V3 le met en rouge.
            if (texte.Length > 0 && erreurs.Count == 0) erreurs.Add(IssueGeste.Champ(SectionRadiation, ChampDate, $"« {ChampDate} » est obligatoire pour radier l'inscription."));
            return (null, null);
        }
        if (existante is { } id)
            return (() => geste.EcrireAsync("UPDATE v2.RADIATION_TOTALE SET RDTTL_DATE_RADIATION = @d, RDTTL_TEXTE_RADIATION = @t, RDTTL_NUM_REGISTRE = @n WHERE RDTTL_ID_RDTTL = @r", ct,
                new SqlParameter("@d", date.Value), new SqlParameter("@t", texte.Length > 0 ? texte : DBNull.Value), new SqlParameter("@n", (object?)i.Registre ?? DBNull.Value), new SqlParameter("@r", id)), "radiation");
        return (async () => await DemandeInscriptionV2.RadierAsync(geste, i, date.Value, texte.Length > 0 ? texte : null, ct), "radiation posée");
    }
}

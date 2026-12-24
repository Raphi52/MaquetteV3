using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Retours du casier judiciaire » (PROC_TRCJNRET, « Edition du retour des demandes de B2 » de RIG v2 ; lot 24 du plan-9ec7f16d, 23/12/2026) : « Éditer les listes » range les casiers coches dans les trois listes de
/// RIG v2 -- les reponses, les demandes rejetees, les agents commerciaux sans casier (qui sont aussi dans les reponses) -- et pose une demande TRCJNRET par liste non vide. Dans RIG v2 le service EDI les pose
/// au retour du casier national (CasierJudiciaireEdiEntrant). Les regles et les ecritures : EditionsALaDemande.cs.
/// </summary>
internal sealed class EcrivainRetoursCasier : IEcrivainEcran
{
    public string Procedure => "PROC_TRCJNRET";
    public string Ecran => "Retours du casier judiciaire";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Editer = "Éditer les listes";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Editer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var casiers = new List<(int Id, string Etat, string Motif)>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var texte in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            await using var r = await geste.LireAsync("SELECT CSRJD_ETAT_CJN, CSRJD_CODE_MOTIF FROM v2.CASIER_JUDICIAIRE WHERE CSRJD_ID_CSRJD = @i AND CSRJD_RETOUR_CJN IS NOT NULL AND CSRJD_ETAT_CJN IN ('2', '3', '8')", ct,
                new Microsoft.Data.SqlClient.SqlParameter("@i", CriteresConsultation.Entier(texte) ?? 0));
            if (await r.ReadAsync(ct)) casiers.Add((CriteresConsultation.Entier(texte)!.Value, FormeLigne.Texte(r, "CSRJD_ETAT_CJN").Trim(), FormeLigne.Texte(r, "CSRJD_CODE_MOTIF").Trim()));
            else erreurs.Add(IssueGeste.Ligne(texte, "Ce casier n'est pas revenu du casier national."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (casiers.Count == 0) return IssueGeste.Refuser("Cochez au moins un casier revenu.");

        var (posees, traces, dit) = (new List<EditionsALaDemande.Posee>(), new List<TraceGeste>(), new List<string>());
        foreach (var (modele, nom, prend) in EditionsALaDemande.ListesDuCasier)
        {
            var pris = casiers.Where(c => prend(c.Etat, c.Motif)).Select(c => c.Id).ToList();
            if (pris.Count == 0) continue;
            var (posee, refus) = await EditionsALaDemande.RetourCasierAsync(geste, modele, nom, pris, ct);
            if (posee is null) return IssueGeste.Refuser(refus!);
            posees.Add(posee);
            traces.Add(EditionsALaDemande.Trace($"la liste « {nom} »", posee, new { Casiers = pris.Count }));
            dit.Add($"« {nom} » ({pris.Count}, demande {posee.Numero})");
        }
        return await EditionsALaDemande.EcritAsync(geste, $"{(dit.Count == 1 ? "Liste éditée" : $"{dit.Count} listes éditées")} : {string.Join(", ", dit)}.", posees, traces, ct);
    }
}

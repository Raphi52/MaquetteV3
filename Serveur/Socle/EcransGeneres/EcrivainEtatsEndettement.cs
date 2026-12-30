using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Éditer l'état » de « État d'endettement » (lot 8 du plan-502d009e, 30/12/2026) : l'état d'un débiteur sans panier, client ni facture. CE QUI S'ÉCRIT est ce que la réquisition de RIG v2 écrit pour
/// son état : la demande LPLURI validée, rattachée au débiteur, la commande d'état (rcs.CommandeEtatSurete) et l'édition ETAT_ENDETTEMENT (EcritureDocumentsRequi.SurLaLpluriAsync, le même code).
/// EN MOINS : la demande REQUI, son client, ses articles, sa facture, sa lettre : « Réquisitions » reste l'écran d'un client.
/// </summary>
internal sealed class EcrivainEtatEndettement : IEcrivainEcran
{
    public string Procedure => "PROC_ETATEND";
    public string Ecran => "État d'endettement";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Editer = "Éditer l'état";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Editer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de l'état d'endettement : « {Editer} ».");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return IssueGeste.Refuser("Cochez le débiteur dont vous voulez l'état.");
        bool Coche(string libelle) => CriteresConsultation.OuiNon(geste.Demande.Valeurs.GetValueOrDefault(libelle)) == true;
        // Rien de saisi : toutes, comme l'écran les coche au départ (DescripteurEcran.ChoixDeLAction) ; décochées par l'agent (« non ») sans autre type, le refus reste.
        var toutes = Coche(TypesInscription.Toutes)
            || string.IsNullOrWhiteSpace(geste.Demande.Valeurs.GetValueOrDefault(TypesInscription.Toutes)) && !TypesInscription.Cases.Any(c => Coche(c.Libelle));
        var choisies = TypesInscription.Cases.Where(c => Coche(c.Libelle) || toutes && c.Case != "X").Select(c => c.Case).ToHashSet(StringComparer.Ordinal);
        if (choisies.Count == 0) return IssueGeste.Refuser(new ChampEnErreur(TypesInscription.Toutes, "Choisissez les inscriptions de l'état : toutes, ou au moins un type."));

        var (sortie, refusSortie) = await EcritureDocumentsRequi.SortieAsync(geste, null, await EcritureCommandesWeb.OperateurAsync(geste, ct), ct);
        if (sortie is null) return IssueGeste.Refuser(refusSortie!);
        var (erreurs, traces, demandes, noms) = (new List<ChampEnErreur>(), new List<TraceGeste>(), new List<int>(), new List<string>());
        foreach (var id in ids)
        {
            if (LecteurEtatEndettement.Lire(id) is not { } fiche || await EcritureDocumentsRequi.LireCibleAsync(geste, fiche.NonInscrit, fiche.Id, ct) is not { Entreprise: not null } cible)
            { erreurs.Add(IssueGeste.Ligne(id, "Ce débiteur n'est plus dans la base : relancez la recherche.")); continue; }
            var (demande, numero, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, "LPLURI", $"État d'endettement - {cible.Nom}", ct);
            if (refus is not null) return IssueGeste.Refuser(refus);
            await geste.EcrireAsync("UPDATE rcs.Demande SET NumeroIndicatif = LEFT(@g, 14) WHERE Id = @d", ct, new SqlParameter("@g", cible.Gestion), new SqlParameter("@d", demande));
            await DemandesRcs.LierAsync(geste, demande, ct, ("IdDossier", cible.Dossier), ("IdNonInscrit", cible.NonInscrit), ("IdEntreprise", cible.Entreprise));
            var commande = new EcritureDocumentsRequi.Commande(1, cible) { Inscriptions = [.. EcritureDocumentsRequi.Cases.Where(c => choisies.Contains(c.Libelle)).Select(c => (c, 1))] };
            await EcritureDocumentsRequi.SurLaLpluriAsync(geste, sortie, demande, numero!, commande, ct);
            demandes.Add(demande);
            noms.Add(cible.Nom);
            traces.Add(new TraceGeste("demande", $"l'état d'endettement de {cible.Nom}", demande.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Demande = numero, Types = string.Join(", ", commande.Codes) }));
        }
        if (demandes.Count == 0) return IssueGeste.Refuser([.. erreurs]);
        return new IssueGeste.Fait($"{(noms.Count > 1 ? $"{noms.Count} états édités" : "État édité")} pour {string.Join(", ", noms)}, à visualiser avant l'impression."
                                   + (erreurs.Count > 0 ? $" {erreurs.Count} ligne{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. demandes.Select(d => d.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs], Editions = await EditionsV2.DuGesteAsync(geste, demandes, ct) };
    }
}

/// <summary>« Éditer le registre » (RRME de RIG v2) : la demande, sa ligne d'édition ARRME_1 et son document pour le greffe.</summary>
internal sealed class EcrivainRegistreRequisitions : IEcrivainEcran
{
    public string Procedure => "PROC_RRME";
    public string Ecran => "Registre des réquisitions";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Editer = "Éditer le registre";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Editer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du registre : « {Editer} ».");
        var (du, au, refus) = PeriodeEcran.Lire(geste.Demande.Valeurs.GetValueOrDefault(LecteurRegistreRequisitions.Periode), geste.Maintenant, PeriodeEcran.Mois);
        if (refus is not null) return IssueGeste.Refuser(new ChampEnErreur(LecteurRegistreRequisitions.Periode, refus));
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var (posee, refusPose) = await EditionsALaDemande.PoserAsync(geste, new EditionsALaDemande.Demande("RRME", "", Affaire: true, ModeArrivee: "PTT"), await EditionsALaDemande.AuGreffeAsync(geste, ct),
            [new("ARRME_1_IMP", 1, "sceau-et-signature", [(FluxEditionsRcs.ParamDu, Iso(du)), (FluxEditionsRcs.ParamAu, Iso(au))]) { Regle = "RREGR_1" }], ct);
        if (posee is null) return IssueGeste.Refuser(refusPose!);
        return await EditionsALaDemande.EcritAsync(geste, $"Registre des réquisitions du {PeriodeEcran.Jour(du)} au {PeriodeEcran.Jour(au)} édité, demande {posee.Numero}.", [posee],
            [EditionsALaDemande.Trace("le registre des réquisitions en matière d'endettement", posee, new { Du = du, Au = au })], ct);
    }
}

/// <summary>« Éditer les statistiques » (STATNANTI de RIG v2) : la demande et son édition ESTATNANTI, document interne (demandes 2114664 et 2152135 de RIG_DEV).</summary>
internal sealed class EcrivainStatistiquesNantissements : IEcrivainEcran
{
    public string Procedure => "PROC_STATNANTI";
    public string Ecran => "Statistiques des nantissements";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Editer = "Éditer les statistiques", Libelle = "Statistique nantissement";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Editer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des statistiques : « {Editer} ».");
        var (du, au, refus) = PeriodeEcran.Lire(geste.Demande.Valeurs.GetValueOrDefault(LecteurStatistiquesNantissements.Periode), geste.Maintenant, PeriodeEcran.Annee);
        if (refus is not null) return IssueGeste.Refuser(new ChampEnErreur(LecteurStatistiquesNantissements.Periode, refus));
        var (id, numero, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, "STATNANTI", null, ct);
        if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
        await EditionsV2.DemandeEditionAsync(geste, id, EditionsV2.SansParametre(Libelle, MoteurModelesHtml.TypeGeneration), Libelle, null, null, null, null, ct, new Dictionary<string, object?>
        {
            ["DMNED_CODE_MAQUETTE"] = EtatsEndettement.ModeleStatistiques, ["DMNED_CODE_PROCESSUS"] = EtatsEndettement.ProcessusStatistiques, ["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne",
            ["DMNED_PARAMETRE_GENERATION"] = $"<PARAMETRES {EtatsEndettement.ParamFin}=\"{PeriodeEcran.Jour(au)}\" {EtatsEndettement.ParamDebut}=\"{PeriodeEcran.Jour(du)}\" />",
        });
        return new IssueGeste.Fait($"Statistiques des nantissements du {PeriodeEcran.Jour(du)} au {PeriodeEcran.Jour(au)} éditées, demande {numero}.",
            [new TraceGeste("demande", "les statistiques des nantissements", id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Demande = numero, Du = du, Au = au })], [id.ToString(CultureInfo.InvariantCulture)])
        { Editions = await EditionsV2.DuGesteAsync(geste, [id], ct) };
    }
}

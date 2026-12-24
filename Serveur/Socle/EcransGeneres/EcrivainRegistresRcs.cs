using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Registres du RCS » (PROC_REGR, « Edition - Registres du RCS » de RIG v2 ; lot 24 du plan-9ec7f16d, 23/12/2026) : l'agent choisit un registre et son etendue ; la demande REGR, sa ligne d'edition et son
/// destinataire s'ecrivent (EditionsALaDemande.cs), le document s'ouvre par « Visualiser » (Editions\FluxEditionsALaDemande.cs).
/// SOURCE : le processus VB6 REGR (ses etapes et ses editions ne sont que dans la base : `RigV3.Repetition modele-processus REGR`). Trois registres font 864 demandes sur 878 depuis 2025 : le registre
/// chronologique (LCHRORC_1), celui des depots d'actes (PDAS_1), celui des formalites certifie (LCHRORC_3 et les corrections internes, CORRINT_1).
/// LE REGISTRE CERTIFIE commence a la fin du precedent : l'agent n'en choisit que la fin. Il prend le numero RGCH et ses formalites (EditionsALaDemande.CertifierAsync). La signature electronique du PDF
/// (RCS\Exe\Signature, Oodrive) reste un geste a part, comme dans RIG v2 : RGAUT_DATE_CERTIFICAT vide.
/// NON REPRIS, nomme a l'ecran : le document des corrections internes (CORRINT_1), qui compare deux Kbis successifs ; sa ligne d'edition est posee. Les registres LCHRORC_4, LARRIRC_2, LRDADF_1, PDCA_1 et LDASHF_1
/// (11 demandes depuis 2025) n'y sont pas.
/// </summary>
internal sealed class EcrivainRegistresRcs : IEcrivainEcran
{
    public string Procedure => "PROC_REGR";
    public string Ecran => "Registres du RCS";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string Registre = "Registre", Etendue = "Étendue";
    internal const string ChampRegistre = "Registre à éditer", ChampDu = "Date de début", ChampAu = "Date de fin", ChampDuNumero = "Du n°", ChampAuNumero = "Au n°";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string V(string section, string champ) => CreationV2.Saisi(geste, section, champ);
        var registre = V(Registre, ChampRegistre);
        if (registre is not (LecteurRegistresRcs.Chronologique or LecteurRegistresRcs.Depots or LecteurRegistresRcs.Certifie))
            return IssueGeste.Refuser(IssueGeste.Champ(Registre, ChampRegistre, "Choisissez le registre à éditer."));
        var (duTexte, auTexte, n1, n2) = (V(Etendue, ChampDu), V(Etendue, ChampAu), V(Etendue, ChampDuNumero).ToUpperInvariant(), V(Etendue, ChampAuNumero).ToUpperInvariant());
        var (du, au) = (CreationV2.Date(duTexte), CreationV2.Date(auTexte));
        var erreurs = new List<ChampEnErreur>();
        if (duTexte.Length > 0 && du is null) erreurs.Add(IssueGeste.Champ(Etendue, ChampDu, "Cette date n'est pas valide."));
        if (auTexte.Length > 0 && au is null) erreurs.Add(IssueGeste.Champ(Etendue, ChampAu, "Cette date n'est pas valide."));
        if (au > geste.Maintenant.Date) erreurs.Add(IssueGeste.Champ(Etendue, ChampAu, "Le registre s'édite jusqu'à aujourd'hui au plus."));
        if (registre == LecteurRegistresRcs.Certifie)
        {
            if (au is null && auTexte.Length == 0) erreurs.Add(IssueGeste.Champ(Etendue, ChampAu, "Choisissez le dernier jour du registre certifié."));
            if (du is not null || n1.Length + n2.Length > 0) erreurs.Add(IssueGeste.Champ(Etendue, du is not null ? ChampDu : ChampDuNumero, "Le registre certifié commence à la fin du précédent : choisissez seulement sa date de fin."));
            return erreurs.Count > 0 ? IssueGeste.Refuser([.. erreurs]) : await CertifieAsync(geste, au!.Value, ct);
        }
        var parDates = duTexte.Length + auTexte.Length > 0;
        if (parDates && n1.Length + n2.Length > 0) erreurs.Add(IssueGeste.Champ(Etendue, ChampDuNumero, "Choisissez des dates ou des numéros, pas les deux."));
        else if (!parDates && n1.Length + n2.Length == 0) erreurs.Add(IssueGeste.Champ(Etendue, ChampDu, "Choisissez des dates, ou des numéros."));
        else if (parDates)
        {
            // Un seul jour saisi : le registre de ce jour.
            (du, au) = (du ?? (duTexte.Length == 0 ? au : null), au ?? (auTexte.Length == 0 ? du : null));
            if (du > au) erreurs.Add(IssueGeste.Champ(Etendue, ChampAu, "La date de fin est avant la date de début."));
        }
        else
        {
            (n1, n2) = (n1.Length == 0 ? n2 : n1, n2.Length == 0 ? n1 : n2);
            if (string.CompareOrdinal(n1, n2) > 0) erreurs.Add(IssueGeste.Champ(Etendue, ChampAuNumero, "Le dernier numéro est avant le premier."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var chrono = registre == LecteurRegistresRcs.Chronologique;
        (string, string)[] etendue = parDates
            ? [(FluxEditionsRcs.ParamDu, du!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), (FluxEditionsRcs.ParamAu, au!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))]
            : [(FluxEditionsRcs.ParamDuNumero, n1), (FluxEditionsRcs.ParamAuNumero, n2)];
        var collection = await EditionsALaDemande.CollectionAsync(geste, ct);
        var (posee, refus) = await EditionsALaDemande.PoserAsync(geste, new EditionsALaDemande.Demande("REGR", chrono ? "registre chrono" : "registre des dépôts d'actes", Affaire: true, ModeArrivee: "PTT") { Autre = collection },
            await EditionsALaDemande.AuGreffeAsync(geste, ct), [new(chrono ? "LCHRORC_1_IMP" : "PDAS_1_IMP", (short)(chrono ? 2 : 3), "sceau-et-signature", etendue) { Regle = "RREGR_1" }], ct);
        if (posee is null) return IssueGeste.Refuser(refus!);
        var quoi = parDates ? du == au ? $"du {FormeLigne.Date(du)}" : $"du {FormeLigne.Date(du)} au {FormeLigne.Date(au)}" : $"du n° {n1} au n° {n2}";
        return await EditionsALaDemande.EcritAsync(geste, $"{registre} {quoi} édité, demande {posee.Numero} validée.", [posee], [EditionsALaDemande.Trace($"{registre} {quoi}", posee, new { Registre = registre, Etendue = quoi })], ct);
    }

    private static async Task<IssueGeste> CertifieAsync(GesteEnCours geste, DateTime jour, CancellationToken ct)
    {
        if (await EditionsALaDemande.RegistreACertifierAsync(geste, jour, ct) is not { } r)
            return IssueGeste.Refuser(IssueGeste.Champ(Etendue, ChampAu, $"Aucune formalité à certifier jusqu'au {FormeLigne.Date(jour)} : le registre est déjà certifié jusque-là."));
        geste.Calculer($"Le registre prendra {r.Formalites.Length} formalité(s), du {r.Premier} au {r.Dernier}.");
        var (id, numero, refus) = await EditionsALaDemande.CertifierAsync(geste, r, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        static string Instant(DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var collection = await EditionsALaDemande.CollectionAsync(geste, ct);
        var destinataire = await EditionsALaDemande.DestinataireAsync(geste, new Dictionary<string, object?> { ["INFDS_FORMAT_NON_STRUCTURE"] = true, ["INFDS_CLIENT"] = true }, ct);
        var (posee, refusDemande) = await EditionsALaDemande.PoserAsync(geste,
            new EditionsALaDemande.Demande("REGR", $"Registre des formalités certifié : du {r.Premier} au {r.Dernier}", Affaire: true, ModeArrivee: "PTT") { Autre = collection, Parametre = $"DateDebut={Instant(r.Debut)};DateFin={Instant(r.Fin)}" },
            destinataire,
            [
                new("LCHRORC_3_IMP", 15, "sceau-et-signature", [(FluxEditionsRcs.ParamRegistre, id.ToString(CultureInfo.InvariantCulture))]) { Certifie = true },
                new("CORRINT_1_IMP", 16, "sceau-et-signature", []),
            ], ct);
        if (posee is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("UPDATE v2.REGISTRE_AUTHENTIQUE SET RGAUT_ID_LGEDT = @l WHERE RGAUT_ID_RGAUT = @r", ct, new Microsoft.Data.SqlClient.SqlParameter("@l", posee.Lignes[0]), new Microsoft.Data.SqlClient.SqlParameter("@r", id));
        var avant = r.Anterieures > 0 ? $" {r.Anterieures} formalité(s) plus ancienne(s) ne sont dans aucun registre certifié." : "";
        var issue = (IssueGeste.Fait)await EditionsALaDemande.EcritAsync(geste, $"Registre n° {numero} certifié : {r.Formalites.Length} formalité(s), du {r.Premier} au {r.Dernier}, demande {posee.Numero} validée. "
            + "Le document des corrections internes, joint par RIG v2, n'est pas encore produit ici." + avant, [posee],
            [EditionsALaDemande.Trace($"le registre certifié n° {numero}", posee, new { Registre = numero, r.Premier, r.Dernier, Debut = Instant(r.Debut), Fin = Instant(r.Fin), Formalites = r.Formalites.Length })], ct);
        return issue with { Avertissement = true };
    }
}

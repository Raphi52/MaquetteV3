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
/// (RCS\Exe\Signature, Oodrive) reste un geste a part, comme dans RIG v2 : CertifieLe vide.
/// Le registre des corrections internes compare deux Kbis successifs (Editions\FluxCorrectionsInternes.cs).
/// Le registre des depots de comptes (PDCA_1) et celui des arrivees des formalites (LRDADF_1, Editions\FluxArriveesFormalites.cs) : 6 demandes depuis 2025.
/// LE REGISTRE GENERAL DE L'ENDETTEMENT (demande REGE, LENTREE_2) prend toutes les formalites des suretes de la periode ; les 15 editions depuis 2025 n'ont pris que ce registre-la, les autres choix du processus VB6 ne servent
/// pas. LES CASIERS PAR ETAT (demande VCJNETAT, ACJNETAT_1) : ceux envoyes dans la periode et qui ont l'etat choisi ; les 59 editions depuis 2025 portent toutes sur les rejets a corriger, l'etat propose d'office.
/// Lot 11 du plan-30d57fd7, 30/12/2026.
/// NON REPRIS, sans usage : LARRIRC_2, LCHRORC_4 et LDASHF_1, 5 demandes depuis 2025, toutes des essais du menu (docs/reconstruction/couverture-v2/ecrans.md, ligne REGR).
/// </summary>
internal sealed class EcrivainRegistresRcs : IEcrivainEcran
{
    public string Procedure => "PROC_REGR";
    public string Ecran => "Registres du RCS";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string Registre = "Registre", Etendue = "Étendue";
    internal const string ChampRegistre = "Registre à éditer", ChampDu = "Date de début", ChampAu = "Date de fin", ChampDuNumero = "Du n°", ChampAuNumero = "Au n°", ChampEtat = "État des casiers";

    /// <summary>Les registres non certifies : leur modele, son rang dans les editions de REGR (EDITION, NUM_ORDRE) et le nom de leur demande.</summary>
    private static readonly Dictionary<string, (string Modele, short Ordre, string Nom)> Editions = new()
    {
        [LecteurRegistresRcs.Chronologique] = ("LCHRORC_1_IMP", 2, "registre chrono"), [LecteurRegistresRcs.Depots] = ("PDAS_1_IMP", 3, "registre des dépôts d'actes"),
        [LecteurRegistresRcs.Comptes] = ("PDCA_1_IMP", 4, "registre des dépôts de comptes"), [LecteurRegistresRcs.Arrivees] = ("LRDADF_1_IMP", 14, LecteurRegistresRcs.Arrivees),
        [LecteurRegistresRcs.Endettement] = ("LENTREE_2_IMP", 5, "registre général"), [LecteurRegistresRcs.Casiers] = ("ACJNETAT_1_IMP", 1, ""),
    };

    private static readonly Dictionary<string, object?> ALAgent = new() { ["INFDS_FORMAT_NON_STRUCTURE"] = true, ["INFDS_CLIENT"] = true };

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string V(string section, string champ) => CreationV2.Saisi(geste, section, champ);
        var registre = V(Registre, ChampRegistre);
        if (registre != LecteurRegistresRcs.Certifie && !Editions.ContainsKey(registre))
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
        if (registre == LecteurRegistresRcs.Arrivees && n1.Length + n2.Length > 0) return IssueGeste.Refuser(IssueGeste.Champ(Etendue, ChampDuNumero, "Le registre des arrivées des formalités s'édite par dates d'arrivée."));
        if (registre is LecteurRegistresRcs.Endettement or LecteurRegistresRcs.Casiers && n1.Length + n2.Length > 0) return IssueGeste.Refuser(IssueGeste.Champ(Etendue, ChampDuNumero, $"« {registre} » s'édite par dates."));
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

        (string, string)[] etendue = parDates
            ? [(FluxEditionsRcs.ParamDu, du!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), (FluxEditionsRcs.ParamAu, au!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))]
            : [(FluxEditionsRcs.ParamDuNumero, n1), (FluxEditionsRcs.ParamAuNumero, n2)];
        // Les arrivees des formalites (etape 1RRDADF) : la demande dit ses dates, et le document va a l'agent, sans l'adresse du greffe.
        var arrivees = registre == LecteurRegistresRcs.Arrivees;
        var (modele, ordre, nom) = Editions[registre];
        var processus = registre switch { LecteurRegistresRcs.Endettement => "REGE", LecteurRegistresRcs.Casiers => "VCJNETAT", _ => "REGR" };
        // Un registre est une fonction de RIG v2 : l'ecran s'ouvre avec l'une des trois, chaque demande exige la sienne.
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, processus, ct)) return IssueGeste.Refuser(IssueGeste.Champ(Registre, ChampRegistre, EditionsEtatsV2.NonAutorise(processus)));
        var combien = "";
        if (registre == LecteurRegistresRcs.Casiers)
        {
            var choisi = V(Etendue, ChampEtat);
            var etat = choisi.Length == 0 ? FluxEditionsRcs.CasierRejete : await CodeEtatAsync(geste, choisi, ct);
            if (etat is null) return IssueGeste.Refuser(IssueGeste.Champ(Etendue, ChampEtat, "Choisissez l'état des casiers."));
            var casiers = await CasiersAsync(geste, etat, du!.Value, au!.Value, ct);
            if (casiers.Count == 0) return IssueGeste.Refuser(IssueGeste.Champ(Etendue, ChampEtat, $"Aucun casier à cet état envoyé du {FormeLigne.Date(du)} au {FormeLigne.Date(au)}."));
            combien = $", {casiers.Count} casier(s)";
            etendue = [(FluxEditionsRcs.ParamCasiers, string.Join(",", casiers)), (FluxEditionsRcs.ParamEtat, etat), .. etendue];
        }
        var destinataire = arrivees || registre == LecteurRegistresRcs.Casiers ? await EditionsALaDemande.DestinataireAsync(geste, ALAgent, ct) : await EditionsALaDemande.AuGreffeAsync(geste, ct);
        var (posee, refus) = await EditionsALaDemande.PoserAsync(geste, new EditionsALaDemande.Demande(processus, arrivees ? $"{nom} : du {FormeLigne.Date(du)} au {FormeLigne.Date(au)}" : nom, Affaire: true, ModeArrivee: "PTT"),
            destinataire, [new(modele, ordre, "sceau-et-signature", etendue) { Regle = arrivees || registre == LecteurRegistresRcs.Casiers ? null : "RREGR_1" }], ct);
        if (posee is null) return IssueGeste.Refuser(refus!);
        var quoi = parDates ? du == au ? $"du {FormeLigne.Date(du)}" : $"du {FormeLigne.Date(du)} au {FormeLigne.Date(au)}" : $"du n° {n1} au n° {n2}";
        return await EditionsALaDemande.EcritAsync(geste, $"{registre} {quoi}{combien} édité, demande {posee.Numero} validée.", [posee], [EditionsALaDemande.Trace($"{registre} {quoi}", posee, new { Registre = registre, Etendue = quoi })], ct);
    }

    private static async Task<string?> CodeEtatAsync(GesteEnCours geste, string libelle, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT e.Code FROM {ListeDeCodes.Fermees["ETAT_CJN"]} AS e WHERE e.Libelle = @l", ct, new Microsoft.Data.SqlClient.SqlParameter("@l", libelle));
        return await r.ReadAsync(ct) ? r.GetString(0) : null;
    }

    /// <summary>Les casiers envoyes dans la periode qui ont cet etat, au plus ancien d'abord : le document les garde, meme corriges depuis.</summary>
    private static async Task<List<int>> CasiersAsync(GesteEnCours geste, string etat, DateTime du, DateTime au, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var r = await geste.LireAsync("SELECT Id FROM rcs.DemandeCasier WHERE Etat = @e AND EnvoyeeLe >= @du AND EnvoyeeLe < DATEADD(day, 1, @au) ORDER BY Id", ct,
            new Microsoft.Data.SqlClient.SqlParameter("@e", etat), new Microsoft.Data.SqlClient.SqlParameter("@du", du), new Microsoft.Data.SqlClient.SqlParameter("@au", au));
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    private static async Task<IssueGeste> CertifieAsync(GesteEnCours geste, DateTime jour, CancellationToken ct)
    {
        if (await EditionsALaDemande.RegistreACertifierAsync(geste, jour, ct) is not { } r)
            return IssueGeste.Refuser(IssueGeste.Champ(Etendue, ChampAu, $"Aucune formalité à certifier jusqu'au {FormeLigne.Date(jour)} : le registre est déjà certifié jusque-là."));
        geste.Calculer($"Le registre prendra {r.Formalites.Length} formalité(s), du {r.Premier} au {r.Dernier}.");
        var (id, numero, refus) = await EditionsALaDemande.CertifierAsync(geste, r, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        static string Instant(DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var destinataire = await EditionsALaDemande.DestinataireAsync(geste, ALAgent, ct);
        var (posee, refusDemande) = await EditionsALaDemande.PoserAsync(geste,
            new EditionsALaDemande.Demande("REGR", $"Registre des formalités certifié : du {r.Premier} au {r.Dernier}", Affaire: true, ModeArrivee: "PTT") { Parametre = $"DateDebut={Instant(r.Debut)};DateFin={Instant(r.Fin)}" },
            destinataire,
            [
                new("LCHRORC_3_IMP", 15, "sceau-et-signature", [(FluxEditionsRcs.ParamRegistre, id.ToString(CultureInfo.InvariantCulture))]) { Certifie = true },
                new("CORRINT_1_IMP", 16, "sceau-et-signature", [(FluxEditionsRcs.ParamRegistre, id.ToString(CultureInfo.InvariantCulture))]),
            ], ct);
        if (posee is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("UPDATE rcs.RegistreAuthentique SET IdLigneEdition = @l WHERE Id = @r", ct, new Microsoft.Data.SqlClient.SqlParameter("@l", posee.Lignes[0]), new Microsoft.Data.SqlClient.SqlParameter("@r", id));
        var avant = r.Anterieures > 0 ? $" {r.Anterieures} formalité(s) plus ancienne(s) ne sont dans aucun registre certifié." : "";
        var issue = (IssueGeste.Fait)await EditionsALaDemande.EcritAsync(geste, $"Registre n° {numero} certifié : {r.Formalites.Length} formalité(s), du {r.Premier} au {r.Dernier}, demande {posee.Numero} validée." + avant, [posee],
            [EditionsALaDemande.Trace($"le registre certifié n° {numero}", posee, new { Registre = numero, r.Premier, r.Dernier, Debut = Instant(r.Debut), Fin = Instant(r.Fin), Formalites = r.Formalites.Length })], ct);
        return issue with { Avertissement = r.Anterieures > 0 };
    }
}

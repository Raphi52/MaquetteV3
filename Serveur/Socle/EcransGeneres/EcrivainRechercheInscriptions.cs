using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES QUATRE BOUTONS DE LA FICHE D'UNE INSCRIPTION (PROC_RECHERCHE_INSCRIPTIONS) : radier, renouveler, corriger, ajouter une mention. Chacun ouvre l'écran qui le fait, sur cette inscription.
/// Lot 3 du plan-502d009e, 30/12/2026.
///
/// L'état de l'inscription grise un bouton (<see cref="InactifsAsync"/>, lu avec la fiche) ; le geste revérifie la même règle, puis le droit de l'agent sur l'écran visé.
/// Radier, renouveler et corriger n'écrivent rien : la demande naît avec sa décision (DemandeInscriptionV2.cs). Une mention part d'une demande : celle qui attend déjà, sinon une neuve.
/// </summary>
internal sealed class EcrivainRechercheInscriptions : IEcrivainEcran
{
    internal const string Radier = "Radier", Renouveler = "Renouveler", Corriger = "Corriger", Mention = "Ajouter une mention";

    private const string Bateau = "Inscription sur un bateau : ce traitement n'est pas disponible ici.";

    public string Procedure => LecteurRechercheInscriptions.CodeProcedure;
    public string Ecran => "Rechercher une inscription";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>L'écran de chaque bouton et le droit qu'il demande.</summary>
    private static readonly Dictionary<string, (string Code, string Processus)> Ecrans = new(StringComparer.Ordinal)
    {
        [Radier] = ("PROC_RADINS", EcrivainRadiationInscription.Processus), [Renouveler] = ("PROC_REN", EcrivainRenouvellementInscription.Processus),
        [Corriger] = ("PROC_XINS", EcrivainCorrectionInscription.Processus), [Mention] = ("PROC_MMA", "MMA"),
    };

    /// <summary>Les boutons que l'état de l'inscription interdit, et pourquoi.</summary>
    internal static async Task<IReadOnlyDictionary<string, string>> InactifsAsync(DemandeInscriptionV2.Lecture lire, DemandeInscriptionV2.Inscription i, CancellationToken ct)
    {
        var inactifs = new Dictionary<string, string>();
        var mention = await MentionAttendueAsync(lire, i.Id, ct);
        foreach (var bouton in Ecrans.Keys)
            if (await RaisonAsync(lire, i, bouton, mention, ct) is { } raison) inactifs[bouton] = raison;
        return inactifs;
    }

    private static async Task<string?> RaisonAsync(DemandeInscriptionV2.Lecture lire, DemandeInscriptionV2.Inscription i, string bouton, int mention, CancellationToken ct)
        => bouton == Mention ? DemandeInscriptionV2.SurBateau(i) ? Bateau : await EtatMaritimeV2.RefusAsync(lire, i, EtatMaritimeV2.Geste.Modifier, ct) ?? await DemandeInscriptionV2.RefusEntreeAsync(lire, i, mention, false, false, DemandeInscriptionV2.LibelleTraitement, ct)
         : DemandeInscriptionV2.SurBateau(i) ? Bateau
         : await EtatMaritimeV2.RefusAsync(lire, i, bouton == Corriger ? EtatMaritimeV2.Geste.Modifier : EtatMaritimeV2.Geste.Radier, ct) is { } attente ? attente
         : bouton == Renouveler && i.Type == EcrivainInscriptionsEndettement.TypeTresor ? "Une inscription du Trésor se renouvelle en saisissant la nouvelle inscription."
         : await DemandeInscriptionV2.RefusEntreeAsync(lire, i, 0, bouton != Corriger, bouton == Renouveler, DemandeInscriptionV2.LibelleTraitement, ct);

    /// <summary>La demande de mention qui attend déjà sur cette inscription ; 0 sans elle.</summary>
    private static async Task<int> MentionAttendueAsync(DemandeInscriptionV2.Lecture lire, int inscription, CancellationToken ct)
    {
        await using var r = await lire("SELECT TOP (1) Id FROM rcs.DemandeLiee WHERE IdSurete = @i AND CodeFonction = 'MMA' AND Etat NOT IN ('V', 'T', 'O', 'X') ORDER BY Id DESC", ct, new SqlParameter("@i", inscription));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not { } bouton || !Ecrans.TryGetValue(bouton, out var ecran)) return IssueGeste.Refuser("Ce geste n'existe pas sur la fiche d'une inscription.");
        if (geste.Demande.Ids is not [{ Length: > 1 } texte] || texte[0] != 'I' || !int.TryParse(texte[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser("Choisissez une seule inscription dans la liste.");
        if (await DemandeInscriptionV2.LireAsync(geste.LireAsync, id, true, ct) is not { } i) return IssueGeste.Refuser("Cette inscription n'existe plus dans la base du greffe.");
        var mention = await MentionAttendueAsync(geste.LireAsync, id, ct);
        if (await RaisonAsync(geste.LireAsync, i, bouton, mention, ct) is { } raison) return IssueGeste.Refuser(raison);
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, ecran.Processus, ct)) return IssueGeste.Refuser($"Vous n'avez pas le droit d'ouvrir l'écran « {bouton} » : demandez-le à l'administrateur du greffe.");

        var nom = $"Inscription {i.Numero}";
        if (bouton != Mention)
            return IssueGeste.OuvrirEcran($"{nom} : l'écran s'ouvre déjà rempli.", [texte], new OuvertureEcran(ecran.Code, LecteurInscriptionsExistantes.GroupeInscriptions, texte, nom),
                new TraceGeste("dossier", $"l'inscription {i.Numero}", id.ToString(CultureInfo.InvariantCulture), "a ouvert", null, new { Pour = bouton }));

        var neuve = mention == 0;
        if (neuve)
        {
            var (creee, refus) = await EcrivainMentionsEnMarge.CreerAsync(geste, new(0, "", $"MMA sur l'inscription {i.Numero}", "A", "Arrivée", id, i.Numero, false), ct);
            if (creee is null) return IssueGeste.Refuser(refus!);
            mention = creee.Id;
        }
        var cle = mention.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.OuvrirEcran(neuve ? $"{nom} : la demande de mention est créée, son écran s'ouvre." : $"{nom} : la demande de mention qui attendait s'ouvre.", [texte],
            new OuvertureEcran(ecran.Code, LecteurMentionsEnMarge.Autres, cle, nom),
            new TraceGeste("dossier", $"la demande de mention en marge de l'inscription {i.Numero}", cle, neuve ? "a cree" : "a ouvert", null, new { Inscription = i.Numero, Processus = ecran.Processus }));
    }
}

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Radier une inscription » (PROC_RADINS, processus RAD_INS). Lot 11 du plan-9ec7f16d, 23/12/2026. Écran : Pont/EcransGeneres/InscriptionsExistantes.cs ; liste et fiche : LecteurInscriptionsExistantes.cs.
///
/// SOURCE : RIG\DLL\Processus\Inscriptions\PROC_RADINS\PROC_RADINS.cs. À la validation (DoSauveAfterEtape, :98-116) : l'ACTE de radiation (ACTE_ENDETTEMENT, lié à l'inscription et à sa radiation), la
/// RADIATION (date de travail, texte), sa FORMALITÉ, la demande validée au registre de l'inscription, la FACTURE (DoGetArticles, :194-272 : l'article de la formalité R -- CERT pour un type I -- puis les frais
/// postaux « Envoi des documents » : au poids pour S et T, 801 pour C et L, 802 sinon) et quatre éditions (lettre d'envoi, facture, certificat de radiation, bordereau).
///
/// LE NUMÉRO DE REGISTRE : RIG v2 en tire un neuf pour la radiation (:109), qu'Inscription.Sauve remplace aussitôt par celui de l'inscription (Inscription.cs:1787) : le numéro tiré est perdu. La V3 écrit
/// le même registre sans brûler de numéro. Mesuré sur RIG_DEV : RDTTL_NUM_REGISTRE = INEDT_NUM_REGISTRE sur les radiations tirées au sort.
/// </summary>
internal sealed class EcrivainRadiationInscription : IEcrivainEcran
{
    public string Procedure => "PROC_RADINS";
    public string Ecran => "Radier une inscription";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string Processus = "RAD_INS", SectionRadiation = "Radiation", ChampTexte = "Texte de la radiation", ChampRadieeLe = "Date de radiation", SansCertificat = "Sans certificat de radiation", Radier = "Radier";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (cible, refusCible) = await DemandeInscriptionV2.CibleAsync(geste, Processus, "de la radiation de l'inscription", (i, debiteur) => $"Radiation de l'inscription {i.Numero} prise à l'encontre de {debiteur}", ct);
        if (cible is null) return refusCible!;
        var (i, d) = cible;
        if (await DemandeInscriptionV2.RefusEntreeAsync(geste, cible, true, false, ct) is { } entree) return IssueGeste.Refuser(entree);

        var erreurs = new List<ChampEnErreur>();
        var choix = await EcrivainMentionsEnMarge.LireDecisionAsync(geste, d, erreurs, ct, Radier);
        if (choix.Decide)
            return erreurs.Count > 0 ? IssueGeste.Refuser([.. erreurs]) : await EcrivainMentionsEnMarge.DeciderAsync(geste, d, choix.Decision, choix.Motif!, choix.Recommande, choix.Reception, ct);
        // L'acte de radiation, un seul, exigé (OPE_ACTE_ENDETTEMENT.cs:75-84 : le code parmi ceux qui radient ce type).
        // Une formalité d'Infogreffe apporte les siens par ses pièces : celui de l'agent s'y ajoute s'il le saisit.
        var (actesRecus, refusActes) = await DemandeRsmV2.ActesAsync(geste, d, i.Type, i.Date, null, "", ct);
        if (refusActes is not null) return refusActes;
        var sansSaisie = actesRecus.Count > 0 && EcrivainMentionsEnMarge.ChampsActe.All(c => CreationV2.Saisi(geste, SectionRadiation, c).Length == 0);
        var acte = sansSaisie ? actesRecus[0] : await EcrivainInscriptionsEndettement.LireActeAsync(geste, i.Type, false, c => CreationV2.Saisi(geste, SectionRadiation, c),
            (c, message) => erreurs.Add(IssueGeste.Champ(SectionRadiation, c, message)), ct, radiation: true);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var texte = CreationV2.Saisi(geste, SectionRadiation, ChampTexte) is { Length: > 0 } saisi ? saisi : TexteParDefaut(acte!);

        // La facture et les éditions, lues avant toute écriture.
        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        var (debiteurs, _) = await EcrivainMentionsEnMarge.DebiteursAsync(geste, i.Id, ct);
        var articles = new List<FacturationV2.ArticleDemande>();
        if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0 && !DemandeInscriptionV2.Coche(geste.Valeur(FacturationV2.Etape, DemandeInscriptionV2.NePasFacturer)))
        {
            var (article, motif) = await EcrivainMentionsEnMarge.ArticleInscriptionAsync(geste, i.Id, null, i.Type == "I" ? "CERT" : "R", null, false, ct);
            if (article is null) return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampArticles, $"{motif} Saisissez les articles de la radiation (« code » ou « code x quantité », une ligne par article)."));
            articles.Add(new(article.Code, 1, DemandeInscriptionV2.Commentaire(i.Numero, debiteurs)));
            if (!DemandeInscriptionV2.Coche(geste.Valeur(FacturationV2.Etape, EcrivainMentionsEnMarge.SansFraisPostaux)))
                articles.Add(new(i.Type switch { "S" or "T" => await EcrivainInscriptionsEndettement.CodeFraisAuPoidsAsync(geste, i.Date, ct), "C" or "L" => "801", _ => "802" }, 1, EcrivainInscriptionsEndettement.EnvoiDocuments));
        }
        var (facturation, refusFacture) = await DemandeInscriptionV2.PreparerAsync(geste, Processus, i.Id, articles, travail, ct, d.Rsm?.Demande.IdCompteDeclarant);
        if (facturation is null) return refusFacture!;
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? client)
            => DemandeInscriptionV2.Editions(idDemande, client, DemandeInscriptionV2.Source(i.Id), i.Numero, SansCertificat, "LOT2_CRADINS_1_IMP", facturation.Preparation is not null);
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Écritures (aucun contrôle après).
        var radiation = await DemandeInscriptionV2.RadierAsync(geste, i, travail, texte, ct);
        foreach (var a in sansSaisie ? actesRecus : [.. actesRecus, acte!]) await EcrivainInscriptionsEndettement.EcrireActeAsync(geste, i.Id, a, ct, radiation);
        await SuretesRcs.ToucherAsync(geste, i.Id, ct);
        await EtatMaritimeV2.RadieeAsync(geste, i, ct);
        if (choix is { Reception: { } recue, Evenement: { } evenement }) await ReclamationRefusV2.ReceptionAsync(geste, evenement, recue, true, ct);
        var (demande, refusDemande) = await DemandeInscriptionV2.ValiderAsync(geste, d, d.Nom, i.Id, i.Numero, i.Registre, radiation, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        var (client, messageFacture, traces, refusEcriture) = await DemandeInscriptionV2.FacturerAsync(geste, facturation, demande, ct);
        if (refusEcriture is not null) return IssueGeste.Refuser(refusEcriture);
        var editions = await DemandeInscriptionV2.EcrireEditionsAsync(geste, Prevues(demande.Id, await EcrivainInscriptionsEndettement.DestinataireAsync(geste, client, ct)), parametres, demande.Numero, ct);
        var reponse = await DemandeRsmV2.RepondreAsync(geste, d, "V", null, ct);
        return await EcrivainInscriptionsEndettement.AvecEditionsAsync(geste, demande.Id, ct, new IssueGeste.Fait(
            $"Inscription {i.Numero} radiée le {FormeLigne.Date(travail)}, demande {demande.Numero} validée{reponse} ; {messageFacture} ; {EditionsRcsV2.Message(editions)}.",
            [new TraceGeste("dossier", $"l'inscription {i.Numero}", i.Id.ToString(CultureInfo.InvariantCulture), "a modifie", new { Radiee = "" }, new { Radiee = FormeLigne.Date(travail), Texte = texte, Demande = demande.Numero }),
             .. traces, .. EditionsRcsV2.Traces(editions)],
            [$"I{i.Id.ToString(CultureInfo.InvariantCulture)}"]));
    }

    /// <summary>Le texte que le bouton « Générer texte » de RIG v2 compose depuis l'acte (OPE_ACTE_ENDETTEMENT.cs:136-148).</summary>
    private static string TexteParDefaut(EcrivainInscriptionsEndettement.ActeSaisi a)
        => "Radiation entière et définitive suivant " + a.Designation + (a.DateActe is { } d ? $" en date du {FormeLigne.Date(d)}" : "") + (a.Auteur is { } auteur ? $" reçu par Maître {auteur}" : "") +
           (a.Localisation is { } l ? $" notaire à {l}" : "") + (a.DateEnregistrement is { } e ? $" enregistré le {FormeLigne.Date(e)}" : "") + (a.LieuEnregistrement is { } lieu ? $" à {lieu}" : "");
}

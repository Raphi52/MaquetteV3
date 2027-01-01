using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Renouveler une inscription » (PROC_REN). Lot 11 du plan-9ec7f16d, 23/12/2026. Écran : Pont/EcransGeneres/InscriptionsExistantes.cs ; liste et fiche : LecteurInscriptionsExistantes.cs.
///
/// SOURCE : RIG\DLL\Processus\Inscriptions\PROC_REN\PROC_REN.cs ; Inscription.DupliquerInscription (Inscription.cs:166-256) et RenouvelerInscription (:1392-1419).
///   - une inscription du Trésor (T) se renouvelle par la saisie (PROC_CINS), pas ici (:81) ;
///   - LA COPIE : l'inscription, sa créance, ses créanciers et leur domicile élu, ses débiteurs, ses actes, ses biens et leurs parts, ses mentions, ses seuls commentaires publiables. Ni warrant, ni acteur :
///     RIG v2 ne les copie pas. Son type change : G à un seul bien de catégorie 12 et Y deviennent NP, K et O deviennent G (:139-160) ;
///   - l'agent CORRIGE la copie avant de valider (l'étape « Inscription » de RIG v2) : ContenuInscriptionV2 ; l'ancienne garde son texte ;
///   - la mention REN2 sur la nouvelle, REN1 sur l'ancienne, l'ancienne non renouvelable et radiée « par caducité », le lien de la nouvelle vers l'ancienne ;
///   - la demande porte la NOUVELLE inscription, l'indicatif de l'ancienne, la formalité de la première mention REN2 (:219-222), sans numéros ;
///   - la facture : l'article de la formalité REN, « C » (par courrier) sauf « Sans frais postaux » ; son commentaire a le numéro vide, pas encore attribué quand RIG v2 le calcule (« |N°  : JMS ») ;
///   - quatre éditions, préparées avant l'enregistrement : source INSCRIPTION « -1 », libellé « Inscriptions ».
/// </summary>
internal sealed class EcrivainRenouvellementInscription : IEcrivainEcran
{
    public string Procedure => "PROC_REN";
    public string Ecran => "Renouveler une inscription";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string Processus = "REN", Renouveler = "Renouveler", SectionNouvelle = "Nouvelle inscription", Caducite = "Inscription radiée par caducité à la suite de son renouvellement";

    /// <summary>Ce que l'agent corrige de la copie : tout ce que RIG v2 duplique.</summary>
    internal static readonly ContenuInscriptionV2.Liste[] Listes =
    [
        ContenuInscriptionV2.Creance, ContenuInscriptionV2.Creanciers, ContenuInscriptionV2.Debiteurs, ContenuInscriptionV2.Biens, ContenuInscriptionV2.Parts, ContenuInscriptionV2.Actes,
        ContenuInscriptionV2.Mentions, ContenuInscriptionV2.Commentaires,
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (cible, refusCible) = await DemandeInscriptionV2.CibleAsync(geste, Processus, "du renouvellement de l'inscription", (i, debiteur) => $"Renouvellement de l'inscription {i.Numero} prise à l'encontre de {debiteur}", ct);
        if (cible is null) return refusCible!;
        var (i, d) = cible;
        if (await DemandeInscriptionV2.RefusEntreeAsync(geste, cible, true, true, ct) is { } entree) return IssueGeste.Refuser(entree);
        if (i.Type == EcrivainInscriptionsEndettement.TypeTresor)
            return IssueGeste.Refuser("Une inscription du privilège du Trésor ne se renouvelle pas ici : elle se renouvelle en saisissant la nouvelle (« Saisir une inscription »).");

        var erreurs = new List<ChampEnErreur>();
        var choix = await EcrivainMentionsEnMarge.LireDecisionAsync(geste, d, erreurs, ct, Renouveler);
        if (choix.Decide)
            return erreurs.Count > 0 ? IssueGeste.Refuser([.. erreurs]) : await EcrivainMentionsEnMarge.DeciderAsync(geste, d with { SourceNeuve = true }, choix.Decision, choix.Motif!, choix.Recommande, choix.Reception, ct);
        var changements = await ContenuInscriptionV2.ControlerAsync(geste, i.Id, Listes, erreurs, ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        var type = await TypeNeufAsync(geste.LireAsync, i, ct);
        // Les actes des pièces reçues d'Infogreffe s'ajoutent à ceux de la copie.
        var (actesRecus, refusActes) = await DemandeRsmV2.ActesAsync(geste, d, type, travail, "Le renouvellement", "renouvelée", ct);
        if (refusActes is not null) return refusActes;
        if (await DemandeRsmV2.UnSeulActeAsync(geste, actesRecus, i.Id, type, travail, ct) is { } deTrop) return deTrop;
        var serie = await EcrivainInscriptionsEndettement.ParametreAsync(geste, type, "TypeNumeroMetier", travail, ct);
        if (string.IsNullOrWhiteSpace(serie)) return IssueGeste.Refuser($"Le type {type} n'a pas de série de numéro d'inscription dans la base du greffe : l'inscription neuve ne peut pas être numérotée. Prévenez votre informaticien.");
        var peremption = Peremption(travail, await EcrivainInscriptionsEndettement.ParametreAsync(geste, type, "NbAnneeDeValidite", travail, ct),
            await EcrivainInscriptionsEndettement.ParametreAsync(geste, type, "NbMoisDeValidite", travail, ct));

        var (debiteurs, _) = await EcrivainMentionsEnMarge.DebiteursAsync(geste, i.Id, ct);
        var articles = new List<FacturationV2.ArticleDemande>();
        if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0 && !DemandeInscriptionV2.Coche(geste.Valeur(FacturationV2.Etape, DemandeInscriptionV2.NePasFacturer)))
        {
            var montant = changements.FirstOrDefault(c => c.Liste == ContenuInscriptionV2.Creance)?.Lignes[0].Colonnes.GetValueOrDefault("MontantTotal") as decimal?;
            var (article, motif) = await EcrivainMentionsEnMarge.ArticleInscriptionAsync(geste, i.Id, null, "REN", type, !DemandeInscriptionV2.Coche(geste.Valeur(FacturationV2.Etape, EcrivainMentionsEnMarge.SansFraisPostaux)), ct, montant);
            if (article is null) return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampArticles, $"{motif} Saisissez les articles du renouvellement (« code » ou « code x quantité », une ligne par article)."));
            articles.Add(new(article.Code, 1, DemandeInscriptionV2.Commentaire("", debiteurs)));
        }
        var (facturation, refusFacture) = await DemandeInscriptionV2.PreparerAsync(geste, Processus, i.Id, articles, travail, ct, d.Rsm?.Demande.IdCompteDeclarant);
        if (facturation is null) return refusFacture!;
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? client)
            => DemandeInscriptionV2.Editions(idDemande, client, new("INSCRIPTION", "-1"), EcrivainInscriptionsEndettement.Inscriptions, EcrivainMentionsEnMarge.SansCertificat, "LOT2_CMMA_1_IMP", facturation.Preparation is not null);
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Écritures (aucun contrôle après) : la copie et ses corrections, les deux mentions, l'ancienne radiée, la demande.
        var (numero, refusNumero) = await CreationV2.NumeroAsync(geste, serie, travail.Year, ct);
        if (numero is null) return IssueGeste.Refuser(refusNumero!);
        var (registre, refusRegistre) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, travail.Year, ct);
        if (registre is null) return IssueGeste.Refuser(refusRegistre!);
        var (neuve, copies) = await CopierAsync(geste, i, type, numero, registre, travail, peremption, ct);
        if (await ContenuInscriptionV2.AppliquerAsync(geste, changements, neuve, travail, copies, ct) is { } refusContenu) return IssueGeste.Refuser(refusContenu);
        foreach (var a in actesRecus) await EcrivainInscriptionsEndettement.EcrireActeAsync(geste, neuve, a, ct);
        if (type == EcrivainInscriptionsEndettement.TypeNantissementParts) await EmettriceAsync(geste, neuve, ct);
        if (await EcrivainInscriptionsEndettement.MentionRenouvellementAsync(geste, neuve, "REN2", $"Cette inscription renouvelle celle prise le {FormeLigne.Date(i.Date)} sous le numéro {i.Numero}", travail, ct) is { } refus2) return IssueGeste.Refuser(refus2);
        if (await EcrivainInscriptionsEndettement.MentionRenouvellementAsync(geste, i.Id, "REN1", $"Cette inscription est renouvelée par celle prise le {FormeLigne.Date(travail)} sous le numéro {numero}", travail, ct) is { } refus1) return IssueGeste.Refuser(refus1);
        await ContenuInscriptionV2.AssurerFormalitesAsync(geste, neuve, travail, ct);
        await SuretesRcs.ToucherAsync(geste, i.Id, ct, nonRenouvelable: true);
        await DemandeInscriptionV2.RadierAsync(geste, i, travail, Caducite, ct);
        await ContenuInscriptionV2.AssurerFormalitesAsync(geste, i.Id, travail, ct);
        await EtatMaritimeV2.NouvelleAsync(geste, neuve, type, travail, ct);
        await EtatMaritimeV2.RenouveleeAsync(geste, i, ct);
        if (choix is { Reception: { } recue, Evenement: { } evenement }) await ReclamationRefusV2.ReceptionAsync(geste, evenement, recue, true, ct);

        int? formalite = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Mention' AND TypeMention = 'REN2' ORDER BY Ordre, Id
            """, ct, new SqlParameter("@i", neuve)))
            if (await r.ReadAsync(ct)) formalite = r.GetInt32(0);
        var (designation, _) = await EcrivainMentionsEnMarge.DebiteursAsync(geste, neuve, ct);
        var nom = $"{designation} ({EcrivainInscriptionsEndettement.ProcessusDuType(type)}) inscription {i.Numero} renouvellée par {numero}";
        var (demande, refusDemande) = await DemandeInscriptionV2.ValiderAsync(geste, d, nom, neuve, i.Numero, null, formalite, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await EcrivainInscriptionsEndettement.EcrireChoixParDefautAsync(geste, demande.Id, type, neuve, ct);
        var (client, messageFacture, traces, refusEcriture) = await DemandeInscriptionV2.FacturerAsync(geste, facturation, demande, ct);
        if (refusEcriture is not null) return IssueGeste.Refuser(refusEcriture);
        var editions = await DemandeInscriptionV2.EcrireEditionsAsync(geste, Prevues(demande.Id, await EcrivainInscriptionsEndettement.DestinataireAsync(geste, client, ct)), parametres, demande.Numero, ct);
        var reponse = await DemandeRsmV2.RepondreAsync(geste, d, "V", null, ct);
        var texteNeuve = neuve.ToString(CultureInfo.InvariantCulture);
        return await EcrivainInscriptionsEndettement.AvecEditionsAsync(geste, demande.Id, ct, new IssueGeste.Fait(
            $"Inscription {i.Numero} renouvelée par {numero}{(type == i.Type ? "" : $", de type {type} (l'ancien type {i.Type} ne se prend plus)")}, " +
            $"{(peremption is { } p ? $"valable jusqu'au {FormeLigne.Date(p)}" : "sans date de péremption (durée de validité du type non paramétrée : vérifiez-la)")} ; demande {demande.Numero} validée{reponse} ; {messageFacture} ; {EditionsRcsV2.Message(editions)}.",
            [new TraceGeste("dossier", $"l'inscription {numero}", texteNeuve, "a cree", null, new { Numero = numero, Renouvelle = i.Numero, Type = type, Demande = demande.Numero }),
             new TraceGeste("dossier", $"l'inscription {i.Numero}", i.Id.ToString(CultureInfo.InvariantCulture), "a modifie", new { Renouvelable = true }, new { Renouvelable = false, Radiee = FormeLigne.Date(travail), RenouveleePar = numero }),
             .. traces, .. EditionsRcsV2.Traces(editions)],
            [$"I{texteNeuve}"]));
    }

    /// <summary>La péremption de la nouvelle : la date de travail et la durée de validité de son type ; null sans durée réglée. La fiche l'annonce, l'enregistrement l'écrit.</summary>
    internal static DateTime? Peremption(DateTime travail, string? annees, string? mois)
        => (EcrivainInscriptionsEndettement.Entier(annees), EcrivainInscriptionsEndettement.Entier(mois)) is var (a, m) && (a, m) != (0, 0) ? travail.AddYears(a).AddMonths(m) : null;

    /// <summary>Le type de la nouvelle (PROC_REN.cs:142-160) : G à UN bien de catégorie 12, et Y : NP ; K et O : G ; les autres gardent le leur.</summary>
    internal static async Task<string> TypeNeufAsync(DemandeInscriptionV2.Lecture lire, DemandeInscriptionV2.Inscription i, CancellationToken ct)
    {
        if (i.Type is "K" or "O") return EcrivainInscriptionsEndettement.TypeGage;
        if (i.Type == "Y") return EcrivainInscriptionsEndettement.TypeNantissementParts;
        if (i.Type != EcrivainInscriptionsEndettement.TypeGage) return i.Type;
        await using var r = await lire("SELECT COUNT(*), MAX(CategorieBien) FROM rcs.BienGreve WHERE IdSurete = @i", ct, new SqlParameter("@i", i.Id));
        return await r.ReadAsync(ct) && r.GetInt32(0) == 1 && !r.IsDBNull(1) && r.GetString(1).Trim() == EcrivainInscriptionsEndettement.CategoriePartsSociales
            ? EcrivainInscriptionsEndettement.TypeNantissementParts : i.Type;
    }

    /// <summary>La copie de l'inscription et de ce qu'elle porte (Inscription.DupliquerInscription). Rend la nouvelle, et la copie de chaque ligne.</summary>
    private static async Task<(int Neuve, Dictionary<(string, int), int> Copies)> CopierAsync(GesteEnCours geste, DemandeInscriptionV2.Inscription i, string type, string numero, string registre,
        DateTime travail, DateTime? peremption, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>
        {
            ["IdSuretePrecedente"] = i.Id, ["NumeroInscription"] = numero, ["NumeroRegistre"] = registre, ["TypeSurete"] = type, ["DateInscription"] = travail,
            ["DateEffet"] = travail, ["DateDiffusion"] = travail, ["DatePeremption"] = peremption, ["ModifieeLe"] = geste.Maintenant.Date,
        };
        // Ses clauses de warrant ne se copient pas (en-tête).
        foreach (var c in ContenuInscriptionV2.Warrant.Colonnes) valeurs[c.Nom] = c.Nature == ContenuInscriptionV2.Nature.Case && c.Nom != ContenuInscriptionV2.Warrant.Presence ? false : null;
        var neuve = (await ContenuInscriptionV2.CopierAsync(geste, "rcs.Surete", "Id = @i", i.Id, valeurs, ct))[0].Copie;
        await SuretesRcs.AEnvoyerAsync(geste, neuve, ct);
        var copies = new Dictionary<(string, int), int>();
        async Task<List<(int Ancienne, int Copie)>> ListeAsync(string table, string filtre, int id, Dictionary<string, object?> changees)
        {
            var lignes = await ContenuInscriptionV2.CopierAsync(geste, table, filtre, id, changees, ct);
            foreach (var (avant, apres) in lignes) copies[(table, avant)] = apres;
            return lignes;
        }
        // Les parties gardent leur identité : un nom ne se modifie jamais, celui que l'agent corrige sur la copie en fait une nouvelle.
        await ListeAsync("rcs.PartieSurete", $"IdSurete = @i AND Qualite IN (N'{SuretesRcs.Creancier}', N'{SuretesRcs.Debiteur}', N'{SuretesRcs.SocieteEmettrice}')", i.Id, new() { ["IdSurete"] = neuve });
        // L'acte copié n'annexe plus de certificat de dépôt au bordereau : la case se recoche à chaque saisie (mesuré : vrai sur 67807, faux sur sa copie 74180).
        await ListeAsync("rcs.ActeSurete", "IdSurete = @i", i.Id, new() { ["IdSurete"] = neuve, ["IdFormalite"] = null, ["AvecCertificatDepot"] = false, ["IdPieceDemat"] = null });
        foreach (var (avant, apres) in await ListeAsync("rcs.BienGreve", "IdSurete = @i", i.Id, new() { ["IdSurete"] = neuve }))
            await ListeAsync("rcs.PartsNanties", "IdBienGreve = @i", avant, new() { ["IdBienGreve"] = apres });
        // Les mentions copiées ne sont pas encore passées au registre, et leurs fichiers restent à l'ancienne.
        await ListeAsync("rcs.FormaliteSurete", $"IdSurete = @i AND Nature = N'{SuretesRcs.Mention}'", i.Id,
            new() { ["IdSurete"] = neuve, ["DateFormalite"] = null, ["GuidDocument"] = null, ["PagesDocument"] = null, ["GuidPieces"] = null, ["PagesPieces"] = null });
        // L'acte d'une mention suit la copie de SA mention (#2957 de RIG v2, Inscription.DupliquerInscription), et n'est plus la projection d'une pièce reçue.
        var actesDeMention = new List<(int Acte, int Mention)>();
        await using (var r = await geste.LireAsync("SELECT a.Id, m.Id FROM rcs.ActeSurete AS a JOIN rcs.FormaliteSurete AS m ON m.Id = a.IdFormalite WHERE a.IdSurete = @i AND m.Nature = N'Mention'", ct, new SqlParameter("@i", i.Id)))
            while (await r.ReadAsync(ct)) actesDeMention.Add((copies[("rcs.ActeSurete", r.GetInt32(0))], copies[("rcs.FormaliteSurete", r.GetInt32(1))]));
        foreach (var (acte, mention) in actesDeMention)
            await geste.EcrireAsync("UPDATE rcs.ActeSurete SET IdFormalite = @m WHERE Id = @a", ct, new SqlParameter("@m", mention), new SqlParameter("@a", acte));
        await ListeAsync("rcs.Note", "IdSurete = @i AND EstDiffusable = 1", i.Id, new() { ["IdSurete"] = neuve });
        return (neuve, copies);
    }

    /// <summary>Un nantissement de parts nomme la société ÉMETTRICE quand l'inscription n'en a pas, depuis les parts du premier bien (FT 17851, Inscription.cs:1815-1833, qui l'écrivait à chaque débiteur).</summary>
    private static async Task EmettriceAsync(GesteEnCours geste, int neuve, CancellationToken ct)
    {
        string? siren = null, denomination = null;
        int? dossier = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) p.Siren, p.Denomination, (SELECT MAX(d.Id) FROM rcs.Dossier AS d WHERE d.Siren = p.Siren) AS IdDossier
            FROM (SELECT TOP (1) Id FROM rcs.BienGreve WHERE IdSurete = @i ORDER BY Ordre, Id) AS b JOIN {SuretesRcs.PartsNanties} AS p ON p.IdBienGreve = b.Id
            WHERE NOT EXISTS (SELECT 1 FROM rcs.PartieSurete AS e WHERE e.IdSurete = @i AND e.Qualite = N'{SuretesRcs.SocieteEmettrice}') ORDER BY p.Id
            """, ct, new SqlParameter("@i", neuve)))
            if (await r.ReadAsync(ct)) (siren, denomination, dossier) = (FormeLigne.Texte(r, "Siren"), FormeLigne.Texte(r, "Denomination"), r["IdDossier"] is int x ? x : null);
        if (siren is not null) await EcrivainInscriptionsEndettement.EcrireEmettriceAsync(geste, neuve, siren, denomination, dossier, ct);
    }
}

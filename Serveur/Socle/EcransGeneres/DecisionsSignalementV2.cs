using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA DÉCISION DU GREFFE SUR UN SIGNALEMENT REÇU DU PORTAIL DES BÉNÉFICIAIRES EFFECTIFS (PROC_SIGNALEMENT de RIG v2 ; lot 32 du plan-9ec7f16d, 25/12/2026), depuis « Divergences BEN »
/// (EcrivainDivergencesBen.cs). La réponse au portail, la diligence et sa relance partent ensuite de DivergencesPortail.cs, qui lit EtatTraitement = « AEnvoyer ».
/// SOURCE (P = D:\RigApplication\Source\RIG\DLL\Processus\PROC_DBEN) :
///   - quels signalements : P\Signalements\OPE_SIGNALEMENTS.cs, _AllowAccepter, _AllowRefuser, _AllowModifier, _AllowRemettreEnVigueur ;
///   - RATTACHER (« Modifier ») : le bénéficiaire que le contrôle automatique n'a pas retrouvé (« Le bénéficiaire effectif n'a pas été trouvé sur le dossier »), choisi parmi ceux du dossier :
///     P\PROC_SIGNALEMENT\Detail divergence\OPEGS_DETAIL_DIVERGENCE.cs, DoBeforeSauve. RIG v2 offre d'accepter dans la foulée (OPTION_ACCEPTER) : le choix fait sur la ligne vaut donc aussi pour « Accepter »
///     et « Refuser ». 118 des 177 signalements acceptés de RIG_DEV ont été rattachés ainsi ;
///   - ACCEPTER : ETP_ACCEPTER._DoSauve et OPE_ACCEPTER ; un signalement qui a encore une erreur est refusé (Divergence.CheckDetail, OPE_SIGNALEMENTS._AccepterSignalement) ; la lettre de régularisation à la
///     société (PROC_SIGNALEMENT._GenererEdition), sauf « Pas de courrier de régularisation » (erreur matérielle, ou statut terminé : OPE_ACCEPTER._UpdateUltSansCourrierRegul) ; le Kbis XML ;
///   - REFUSER : ETP_REFUSER._DoSauve, motif obligatoire (OPE_REFUSER.Designer.cs:75), demande « O » ;
///   - REMETTRE EN VIGUEUR, tant que la décision n'est pas envoyée : OPE_SIGNALEMENTS._RemettreEnVigueurSignalement.
/// L'imprimé de La Poste (JLRAR) d'une lettre que la mise sous pli Amitel envoie n'est pas enregistré, comme dans RIG v2 (EditionsEvenementV2.ImprimeInutile) ; hors de cette file, il l'est.
/// </summary>
internal static class DecisionsSignalementV2
{
    internal const string Accepter = "Accepter le signalement", Refuser = "Refuser le signalement", Rattacher = "Rattacher au bénéficiaire", Remettre = "Remettre en vigueur",
        ChampBeneficiaire = "Bénéficiaire concerné", ChampMotifRefus = "Motif de refus", ChampErreurMaterielle = "Erreur matérielle";

    internal static readonly string[] Gestes = [Accepter, Refuser, Rattacher, Remettre];

    /// <summary>Un bénéficiaire du dossier tel que l'écran le nomme (OPE_DETAIL_DIVERGENCE._FormatTitre).</summary>
    internal static string Nommer(string patronyme, string prenoms, DateTime? naissance) => $"{patronyme} {prenoms}".Trim() + (naissance is { } n ? $" ({n:dd/MM/yyyy})" : "");

    private sealed record Signalement(int Id, int IdDossier, string Gestion, string Demandeur, string SirenDemandeur, string Numero, string Societe, int Statut, string Avancement, bool Envoye, int? IdDemande, string? Occupee, DateTime? ValideeLe);

    /// <summary>Ce que le geste écrira pour une ligne : tout est contrôlé avant la première écriture. <paramref name="Beneficiaire"/> : celui à rattacher, null si rien ne change.</summary>
    private sealed record Prevu(Signalement S, int? Detail, int? Beneficiaire, string? Nom, bool Absence, bool AvecDeclaration);

    public static async Task<IssueGeste> JouerAsync(GesteEnCours g, CancellationToken ct)
    {
        var nom = g.Demande.Nom!;
        var ids = g.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucun signalement n'est sélectionné.");
        string Saisi(string champ) => (g.Demande.Valeurs.GetValueOrDefault(champ) ?? "").Trim();
        var (commentaire, motif) = (Saisi(EcrivainDivergencesBen.ChampCommentaire), (string?)null);
        if (commentaire.Length > 1024) return IssueGeste.Refuser(new ChampEnErreur(EcrivainDivergencesBen.ChampCommentaire, "Le commentaire envoyé au demandeur tient en 1 024 caractères."));
        var (materielle, termine) = (false, false);
        if (nom == Refuser)
        {
            if (Saisi(ChampMotifRefus) is not { Length: > 0 } libelle) return IssueGeste.Refuser(new ChampEnErreur(ChampMotifRefus, CreationV2.Obligatoire(ChampMotifRefus)));
            motif = await RelancesRsurv.Scalaire(g, "SELECT TOP (1) Code FROM rcs.MotifDivergence WHERE Libelle = @l AND EstAccepte = 0 AND ISNULL(CodeInfogreffe, '') <> ''", ct, new SqlParameter("@l", libelle)) as string;
            if (motif is null) return IssueGeste.Refuser(new ChampEnErreur(ChampMotifRefus, $"« {libelle} » n'est pas un motif de refus de ce greffe."));
        }
        if (nom == Accepter)
        {
            materielle = Saisi(ChampErreurMaterielle) == "oui";
            if (Saisi(EcrivainDivergencesBen.ChampMotif) is { Length: > 0 } statut)
            {
                if (!EcrivainDivergencesBen.Motifs.TryGetValue(statut, out motif))
                    return IssueGeste.Refuser(new ChampEnErreur(EcrivainDivergencesBen.ChampMotif, $"« {statut} » n'est pas un motif de RIG v2 : {string.Join(", ", EcrivainDivergencesBen.Motifs.Keys)}."));
                termine = true;
            }
        }

        var (prevus, refus) = (new List<Prevu>(), new List<ChampEnErreur>());
        foreach (var id in ids)
        {
            var (prevu, pourquoi) = await PrevoirAsync(g, nom, id, ct);
            if (prevu is not null) prevus.Add(prevu); else refus.Add(IssueGeste.Ligne(id, pourquoi!));
        }
        if (prevus.Count == 0) return IssueGeste.Refuser([.. refus]);

        var (traces, demandes, gardees) = (new List<TraceGeste>(), new List<int>(), 0);
        foreach (var p in prevus)
        {
            if (p.Beneficiaire is { } b) await g.EcrireAsync("UPDATE rcs.DivergenceDetail SET IdBeneficiaireEffectif = @b WHERE Id = @d", ct, new SqlParameter("@b", b), new SqlParameter("@d", p.Detail));
            var (apres, echec) = nom switch
            {
                Accepter => await AccepterAsync(g, p, motif, commentaire, materielle, termine, ct),
                Refuser => (await RefuserAsync(g, p, motif!, commentaire, ct), null),
                Remettre => await RemettreAsync(g, p, ct),
                _ => (await RattacherAsync(g, p, ct), null),
            };
            if (echec is not null) return IssueGeste.Refuser(echec);
            if (apres.TryGetValue("Lettre", out var lettre) && nom == Remettre && lettre == DejaPartie) gardees++;
            if (p.Nom is not null) apres["Bénéficiaire concerné"] = "rattaché";   // le journal ne garde pas de nom
            demandes.Add(p.S.IdDemande!.Value);
            var texte = p.S.Id.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("dossier", $"le signalement de divergence n° {p.S.Numero} du dossier {FormeLigne.NumeroGestion(p.S.Gestion)}", texte, "a modifie",
                new Dictionary<string, string> { ["Statut"] = Libelle(p.S.Statut, p.S.Avancement) }, apres));
        }
        var n = prevus.Count;
        var (s, est) = (n > 1 ? "s" : "", n > 1 ? $"{n} signalements" : "Signalement");
        var message = nom switch
        {
            Accepter => $"{est} accepté{s}{(termine ? $" et terminé{s}" : "")} : la réponse part au portail au prochain passage{(termine || materielle ? "" : $", {(n > 1 ? "les lettres aux sociétés sont" : "la lettre à la société est")} dans la file des éditions")}.",
            Refuser => $"{est} refusé{s} : la réponse part au portail au prochain passage.",
            Remettre => $"{est} remis en vigueur : à étudier de nouveau.{(gardees > 0 ? " Attention, l'édition a été générée et imprimée, il est donc impossible de la supprimer. Elle sera en plus lors de la validation du nouveau traitement." : "")}",
            _ => $"{est} rattaché{s} au bénéficiaire du dossier.",
        };
        if (refus.Count > 0) message += refus.Count > 1 ? $" {refus.Count} lignes refusées en rouge : rien n'est écrit pour elles." : " 1 ligne refusée en rouge : rien n'est écrit pour elle.";
        return new IssueGeste.Fait(message, [.. traces], [.. prevus.Select(p => p.S.Id.ToString(CultureInfo.InvariantCulture))])
            { Erreurs = [.. refus], Avertissement = gardees > 0, Editions = nom == Accepter ? await EditionsV2.DuGesteAsync(g, demandes, ct) : [] };
    }

    private static string Libelle(int statut, string avancement) => avancement switch { "Accepte" => "accepté", "Refuse" => "refusé", _ when statut == -1 => "réceptionné", _ => "en attente de la société" };

    // ------------------------------------------------------------------------------------------------ CONTRÔLER

    private static async Task<(Prevu? Prevu, string? Refus)> PrevoirAsync(GesteEnCours g, string geste, string id, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var numero) || await LireAsync(g, numero, ct) is not { } s)
            return (null, $"Le signalement {id} n'est plus dans la base du greffe, ou n'est pas venu du portail : relisez la liste.");
        var quoi = $"Le signalement n° {s.Numero} du dossier {FormeLigne.NumeroGestion(s.Gestion)}";
        if (geste == Remettre)
        {
            if (s.Avancement is not ("Accepte" or "Refuse")) return (null, $"{quoi} n'est ni accepté ni refusé : il n'y a rien à remettre en vigueur.");
            if (s.Envoye) return (null, $"{quoi} : impossible, la décision est déjà envoyée au portail.");
            if (s.Statut == 1) return (null, $"{quoi} est déjà traité.");
        }
        else if (s.Avancement != "Enregistre" || s.Statut is 1 or 2) return (null, $"{quoi} a déjà été étudié : il est {Libelle(s.Statut, s.Avancement)}.");
        if (s.IdDemande is null) return (null, "Aucune demande n'est rattachée au signalement de divergences. Merci de contacter Amitel.");
        if (s.Occupee is not null) return (null, $"Vous ne pouvez pas traiter une demande qui est déjà en cours d'exécution{(s.Occupee.Length == 0 ? "" : " par " + s.Occupee)}.");
        if (geste == Remettre) return (new(s, null, null, null, false, false), null);

        if (await DivergencesBeneficiaires.ControlerAsync(g, s.Id, ct) is not { } point) return (null, $"{quoi} ne dit plus quel point il conteste : relisez la liste.");
        var choisi = (g.Demande.Valeurs.GetValueOrDefault(GesteEcran.Cle(ChampBeneficiaire, id)) ?? "").Trim();
        var (beneficiaire, nom) = ((int?)null, (string?)null);
        if (choisi.Length > 0)
        {
            var trouves = (await DivergencesBeneficiaires.PresentsAsync(g.Base, g.Transaction, [s.IdDossier], ct)).Where(b => b.Libelle == choisi).ToList();
            if (trouves.Count != 1) return (null, $"« {choisi} » n'est plus un bénéficiaire effectif de ce dossier : relisez la liste.");
            (beneficiaire, nom) = (trouves[0].Id, choisi);
        }
        // DivergenceSansBeAlorsQueBeTrouve : déclaré depuis, il se rattache seul, comme Divergence.MajDetail le fait à la validation d'une déclaration.
        else if (point.Retrouve is { } retrouve) (beneficiaire, nom) = (retrouve, "");
        if (beneficiaire is not null && point.Rattache is null && point.Absence)
            return (null, $"{quoi} porte sur l'absence d'un bénéficiaire : il ne se rattache pas à un bénéficiaire du dossier.");
        if (geste == Rattacher)
        {
            if (point.Erreur is null || point.Rattache is not null) return (null, $"{quoi} n'a aucun bénéficiaire à corriger.");
            if (beneficiaire is null) return (null, $"Choisissez sur la ligne le bénéficiaire que vise le signalement n° {s.Numero}.");
        }
        // Un seul détail par signalement du portail : le bénéficiaire rattaché corrige l'erreur ; une absence contredite par le dossier ne se corrige pas (« pas de correction possible »).
        if (geste == Accepter && point.Erreur is { } erreur && (beneficiaire is null || point.Absence))
            return (null, $"Impossible car le signalement comporte encore des erreurs qui n'ont pas été corrigées. {erreur.ReplaceLineEndings(" ")}");
        return (new(s, point.Detail, beneficiaire == point.Rattache ? null : beneficiaire, beneficiaire == point.Rattache ? null : nom, point.Absence, point.AvecDeclaration), null);
    }

    private static async Task<Signalement?> LireAsync(GesteEnCours g, int id, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT TOP (1) d.IdDossier, s.NumeroGestion, ISNULL(d.Demandeur, '') AS Demandeur, ISNULL(d.SirenDemandeur, '') AS Siren, ISNULL(RTRIM(m.DIVDMT_NUM_DIV), '') AS Numero, d.Statut, ISNULL(d.EtatAvancement, '') AS Avancement,
                CASE WHEN d.EtatTraitement = 'Envoye' OR d.DateTraitement IS NOT NULL THEN 1 ELSE 0 END AS Envoye, q.DMND_ID_DMND AS Demande, ISNULL(q.DMND_EN_COURS, 0) AS EnCours, ISNULL(q.DMND_NOM_UTILISATEUR, '') AS Qui,
                q.DMND_DATE_VALIDATION AS Validee, COALESCE(i.Denomination, CONCAT(COALESCE(NULLIF(p.NomUsage, ''), p.Patronyme), ' ', COALESCE(NULLIF(p.Prenom, ''), p.Prenoms)), '') AS Societe
            FROM rcs.Divergence AS d WITH (UPDLOCK) JOIN v2.DIVERGENCE_DEMAT AS m ON m.DIVDMT_ID_DIVER = d.Id JOIN rcs.Dossier AS s ON s.Id = d.IdDossier
            LEFT JOIN v2.DEMANDE AS q ON q.DMND_ID_DMND = d.IdDemande LEFT JOIN rcs.InscritMoral AS i ON i.IdDossier = s.Id LEFT JOIN rcs.InscritPhysique AS p ON p.IdDossier = s.Id
            WHERE d.Id = @id ORDER BY m.DIVDMT_ID_DIVDMT DESC
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => FormeLigne.Texte(r, c);
        int N(string c) => Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        return new(id, N("IdDossier"), T("NumeroGestion"), T("Demandeur"), T("Siren"), T("Numero"), T("Societe").Trim(), N("Statut"), T("Avancement"), N("Envoye") == 1, r["Demande"] is DBNull ? null : N("Demande"), N("EnCours") == 1 ? T("Qui") : null,
            r["Validee"] as DateTime?);
    }

    // ------------------------------------------------------------------------------------------------ ÉCRIRE

    /// <summary>ETP_SIGNALEMENT, mode Modifier : la demande reprend son nom (Divergence.BuildNomDemande) et reste « Qualifiée ».</summary>
    private static async Task<Dictionary<string, string>> RattacherAsync(GesteEnCours g, Prevu p, CancellationToken ct)
    {
        await g.EcrireAsync("UPDATE rcs.Divergence SET ModifieLe = @m WHERE Id = @i", ct, new SqlParameter("@m", g.Maintenant), new SqlParameter("@i", p.S.Id));
        await g.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@n, 255), DMND_DATE_MODIFICATION = @m WHERE DMND_ID_DMND = @d", ct,
            new SqlParameter("@n", DivergencesBeneficiaires.NomDemande(p.S.Societe, p.S.Numero, p.S.Demandeur, p.S.SirenDemandeur)), new SqlParameter("@m", g.Maintenant), new SqlParameter("@d", p.S.IdDemande));
        await CreationV2.LigneRapportAsync(g, p.S.IdDemande!.Value, "V", ct);   // la session se ferme à « V », puis la demande est rendue « Q » (DoAfterSauveAfterOperation)
        return new() { ["Statut"] = "réceptionné" };
    }

    private static async Task<(Dictionary<string, string> Apres, string? Echec)> AccepterAsync(GesteEnCours g, Prevu p, string? motif, string commentaire, bool materielle, bool termine, CancellationToken ct)
    {
        var sansCourrier = termine || materielle;
        await g.EcrireAsync("""
            UPDATE rcs.Divergence SET Statut = @s, EtatAvancement = 'Accepte', EtatTraitement = 'AEnvoyer', DateTraitement = NULL, ModifieLe = @m, MotifDivergence = NULLIF(@motif, ''), EstErreurMaterielle = @mat, EstSansCourrier = @sans,
                CommentaireMotif = NULLIF(@c, '') WHERE Id = @i
            """, ct, new SqlParameter("@s", termine ? 2 : 0), new SqlParameter("@m", g.Maintenant), new SqlParameter("@motif", motif ?? ""), new SqlParameter("@mat", materielle), new SqlParameter("@sans", sansCourrier),
            new SqlParameter("@c", commentaire), new SqlParameter("@i", p.S.Id));
        var lettre = sansCourrier ? null : await LettreAsync(g, p, ct);
        await CloreAsync(g, p.S.IdDemande!.Value, "V", ct);
        var (_, echec) = await MessagesBatchV2.EnfilerKbisAsync(g, p.S.IdDossier, ct);
        var apres = new Dictionary<string, string> { ["Statut"] = termine ? "accepté et terminé" : "accepté", ["Lettre"] = lettre ?? "aucune" };
        return (apres, echec);
    }

    private static async Task<Dictionary<string, string>> RefuserAsync(GesteEnCours g, Prevu p, string motif, string commentaire, CancellationToken ct)
    {
        await g.EcrireAsync("UPDATE rcs.Divergence SET Statut = 2, EtatAvancement = 'Refuse', EtatTraitement = 'AEnvoyer', DateTraitement = NULL, ModifieLe = @m, MotifDivergence = @motif, CommentaireMotif = NULLIF(@c, '') WHERE Id = @i", ct,
            new SqlParameter("@m", g.Maintenant), new SqlParameter("@motif", motif), new SqlParameter("@c", commentaire), new SqlParameter("@i", p.S.Id));
        await CloreAsync(g, p.S.IdDemande!.Value, "O", ct);
        return new() { ["Statut"] = "refusé", ["Motif"] = motif };
    }

    /// <summary>La demande DBEN close : validée, ou refusée (datée elle aussi : 71 refus sur 71 dans RIG_DEV), et la session de l'agent au rapport.</summary>
    private static async Task CloreAsync(GesteEnCours g, int demande, string etat, CancellationToken ct)
    {
        await g.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = @e, DMND_DATE_VALIDATION = @m, DMND_DATE_MODIFICATION = @m, DMND_EN_COURS = 0, DMND_NOM_UTILISATEUR = @q WHERE DMND_ID_DMND = @d", ct,
            new SqlParameter("@e", etat), new SqlParameter("@m", g.Maintenant), new SqlParameter("@q", g.Agent.NomAffiche), new SqlParameter("@d", demande));
        if (etat == "V") await CreationV2.DaterValidationAsync(g, demande, ct);
        await CreationV2.LigneRapportAsync(g, demande, etat, ct);
    }

    /// <summary>PROC_SIGNALEMENT._GenererEdition : la lettre du L. 561-47 si la société n'a rien déclaré, celle du L. 561-47-1 sinon ; en recommandé si le greffe le règle ainsi. Null : le greffe n'a pas cette lettre.</summary>
    private static async Task<string?> LettreAsync(GesteEnCours g, Prevu p, CancellationToken ct)
    {
        var code = p.Absence && !p.AvecDeclaration ? "LOT2_REL_DIVBE_47" : "LOT2_REGUL_BE_47_1";
        if (await EditionsV2.ParametreAsync(g, code, ct) is not { } parametre || await EditionsV2.RepriseParametreAsync(g, code, ct) is not { } reprise) return null;
        var recommandee = (await RelancesRsurv.Scalaire(g, "SELECT Valeur FROM soc.Reglage WHERE Code = 'DBEN_ENVOI_LETTRE_REGUL_LRAR'", ct) as string)?.Trim() == "1";
        var lot = recommandee ? await RelancesRsurv.Scalaire(g, "SELECT PRMED_LOT_LRAR FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c", ct, new SqlParameter("@c", code)) as string : null;
        var bloc = await DestinataireDossierV2.AdresseReferentAsync(g, p.S.IdDossier, ct) is { } adresse ? await EditionsEvenement.BlocAdresseAsync(g, adresse, ct) : "";
        var numero = await RelancesRsurv.Scalaire(g, "SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", p.S.IdDemande)) as string ?? "";
        var source = p.S.Id.ToString(CultureInfo.InvariantCulture);
        async Task Editer(EditionsV2.ParametreEdition quoi, string libelle, Dictionary<string, object?> valeurs)
        {
            foreach (var (colonne, valeur) in new Dictionary<string, object?>
            {
                ["DMNED_CODE_ENTITE_SOURCE"] = "DIVERGENCE", ["DMNED_VALEUR_ID_SOURCE"] = source, ["DMNED_LOT"] = lot, ["DMNED_LIBELLE_SOURCE"] = $"Demandeur : {p.S.Demandeur}", ["DMNED_TYPE_DESTINATAIRE"] = "LIBRE",
                ["DMNED_DESIGNATION_DESTINATAIRE"] = p.S.Societe, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = bloc.Length == 0 ? null : bloc, ["DMNED_GROUPAGE_AUTOMATIQUE"] = true,
            }) valeurs[colonne] = valeur;
            await EditionsV2.DemandeEditionAsync(g, p.S.IdDemande, quoi, libelle, "DIVERGENCE", source, lot, null, ct, valeurs);
        }
        reprise.Valeurs["DMNED_MODE_ENVOI"] = recommandee ? 64 : 8;
        reprise.Valeurs["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string> { ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(g, code, ct), ["NUM_DEMANDE"] = numero });
        await Editer(parametre, reprise.Libelle, reprise.Valeurs);
        if (recommandee && !EditionsEvenementV2.FileAmitel(lot) && await EditionsV2.ParametreAsync(g, "JLRAR", ct) is { } imprime && await EditionsV2.RepriseParametreAsync(g, "JLRAR", ct) is { } feuille)
            await Editer(imprime, feuille.Libelle + " - Imprimé LR La Poste", feuille.Valeurs);
        return reprise.Libelle;
    }

    private const string DejaPartie = "déjà imprimée, gardée";

    private static async Task<(Dictionary<string, string> Apres, string? Echec)> RemettreAsync(GesteEnCours g, Prevu p, CancellationToken ct)
    {
        await g.EcrireAsync("UPDATE rcs.Divergence SET Statut = -1, EtatAvancement = 'Enregistre', MotifDivergence = NULL, EtatTraitement = NULL, DateTraitement = NULL WHERE Id = @i", ct, new SqlParameter("@i", p.S.Id));
        // Une lettre imprimée, envoyée par courriel ou remise à la mise sous pli ne se retire plus.
        var colonnes = await EditionsV2.ColonnesAsync(g, "v2.DEMANDE_EDITION", ct);
        string Date(string c) => colonnes.Contains(c) ? $"OR {c} IS NOT NULL " : "";
        var editions = new List<(int Id, bool Partie)>();
        await using (var r = await g.LireAsync($"""
            SELECT DMNED_ID_DMNED, CASE WHEN DMNED_PHASE_TRAITEMENT = 'E' AND DMNED_IMPRESSION = 1 {Date("DMNED_ID_EMAIL_ENVOYE")}{Date("DMNED_PLIEUSE_DATE_IMPRESSION")}{Date("DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT")}THEN 1 ELSE 0 END
            FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d
            """, ct, new SqlParameter("@d", p.S.IdDemande)))
            while (await r.ReadAsync(ct)) editions.Add((r.GetInt32(0), r.GetInt32(1) == 1));
        var partie = editions.Any(e => e.Partie);
        if (!partie) foreach (var e in editions) await EcrivainEditionsAttente.SupprimerAsync(g, e.Id, colonnes, ct);
        else
            await g.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = 0 WHERE DMNED_ID_DMND = @d AND DMNED_PHASE_TRAITEMENT = 'P' AND DMNED_IMPRESSION = 1", ct, new SqlParameter("@d", p.S.IdDemande));
        await g.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'Q', DMND_DATE_VALIDATION = NULL, DMND_DATE_MODIFICATION = @m WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@m", g.Maintenant), new SqlParameter("@d", p.S.IdDemande));
        await CreationV2.LigneRapportAsync(g, p.S.IdDemande!.Value, "Q", ct);
        var (_, echec) = await MessagesBatchV2.EnfilerKbisAsync(g, p.S.IdDossier, ct);
        return (new() { ["Statut"] = "réceptionné", ["Lettre"] = partie ? DejaPartie : editions.Count > 0 ? "retirée" : "aucune" }, echec);
    }
}

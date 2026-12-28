using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EnvoiDocuments;

// fix-ok: lot 14 (SED-008), fichier neuf ; retouche sur cause mesuree (CommandesWebCheck, error CS0104) : EnvoiDocument existait deja dans
// RigV3.Contrats.EcransMain, le corps des gestes s'appelle EnvoiParCourriel. (La contre-epreuve du banc y a ete posee puis retiree : fichier
// compare a sa sauvegarde, identique.)

/// <summary>Ce qu'un envoi a donne : parti (vers <paramref name="Destinataires"/>, son courriel, ses liens par edition) ou l'erreur gardee.</summary>
internal sealed record IssueEnvoi(bool Parti, string? Erreur, string Destinataires, string? FichierDepot, int? IdCourriel,
                                  IReadOnlyDictionary<int, string> Liens)
{
    internal static IssueEnvoi Echec(string erreur) => new(false, erreur, "", null, null, new Dictionary<int, string>());
}

/// <summary>Un modele de courriel du greffe, ce que l'envoi d'un document en lit (soc.ModeleMessage, la reprise d'EMAIL_MODEL).</summary>
internal sealed record ModeleEnvoi(string Type, string Sujet, string Corps, bool CorpsHtml, string? Expediteur, string? Copie, bool SignatureActive, string? Signature);

/// <summary>
/// ENVOYER UN DOCUMENT PRODUIT PAR COURRIEL ET RELANCER LES ENVOIS EN ECHEC (SED-008, lot 14 du plan-78e3a1ea). La V3 envoie elle-meme la file
/// des courriels d'edition que RIG v2 laissait a son traitement EditionLot2EmettreMails ; les trois gestes de la File des editions de RIG v2
/// (OPE_POOL) sont sur l'ecran « Documents produits ».
///
/// UN ENVOI (<see cref="EnvoyerGroupeAsync"/>, DemandeEditionEmail.EnvoyerMail, DemandeEditionEmail.cs:549-647, et Mail.EnvoyerMails) :
///   1. les champs du courriel sont ceux de sa ligne, sinon de son modele (objet, texte + signature active du modele, expediteur, copie) ;
///      sans modele et sans objet, texte ou expediteur, ou sans destinataire : « Certains champs nécessaires à l'envoi du mail ne sont pas
///      renseignés. » ;
///   2. une adresse sans « @ » est le code d'une liste de diffusion du greffe : remplacee par ses adresses si elle est active et judiciaire,
///      sinon retiree (RemplacerListesDiffusions, :675-718) ; une adresse mal formee ensuite : « Adresse(s) mail invalide(s) : … », rien ne part ;
///   3. le document de chaque edition est son PDF produit par le moteur commun du lot 1 (v2.GED_RIG, DMNED_NUM_DOCUMENT_EDITION ; regle 8 du
///      plan : la V3 n'a pas d'autre fabrique), publie et donne par lien (<see cref="PublicationDocuments"/>) ; un document joint une fois ;
///   4. le courriel part par le socle des courriels (ServiceCourriels.EnvoyerDocumentsAsync : habillage du greffe, remise -- hors production,
///      la boite de depot --, trace, soc.CourrielEnvoye) ;
///   5. parti : chaque ligne datee, son erreur effacee, l'edition n'attend plus d'envoi (DMNED_ENVOI_PAR_MAIL = 0), le lien edition ↔ courriel
///      dans sed.CourrielDocument ; en echec : la premiere ligne garde l'erreur, les autres « Erreur lors de l'envoi » (Mail.cs:226-229), aucune
///      n'est datee -- l'edition garde sa phase (EditionLot2EmettreMails ne la touche pas : l'alerte d'accueil 252 la compte, LectureAlertes).
/// Toutes les lectures et ecritures d'un envoi sont dans UNE transaction de la base du greffe, ses lignes verrouillees : deux agents, ou un agent
/// et un passage, n'envoient pas le meme courriel deux fois. Le courriel et sa trace s'ecrivent hors de cette transaction (SOC-006 : un envoi
/// annule ne fait pas disparaitre la trace d'un courriel parti).
/// </summary>
public sealed class EnvoiDesDocuments(ServiceCourriels courriels, OptionsCourriels optionsCourriels, OptionsEnvoiDocuments options, CatalogueGreffes catalogue,
                                      ILogger<EnvoiDesDocuments> journal)
{
    /// <summary>Le nom de l'ecran au journal des gestes.</summary>
    internal const string Ecran = "Documents produits";

    /// <summary>Les modes gardes dans la trace : ceux de RIG v2 (ModeEnvoi.Manuel, le renvoi du pool « POOL_RENVOI », EmailEnvoiTrace.MODE_BATCH_EMETTRE).</summary>
    internal const string ModeGeste = "MANUEL", ModeRelance = "POOL_RENVOI", ModePassage = "BATCH_EMETTRE";

    /// <summary>Le nom garde dans la trace (EMTRC_APPLICATION ; RIG v2 : EditionLot2EmettreMails).</summary>
    internal const string Application = "RigV3.EnvoiDocuments";

    /// <summary>Les parametres de la relance automatique (EditionLot2EmettreMails\Mail.cs:17-34), lus dans commun.RIG_PARAMETRE.</summary>
    internal const string ParametreEssais = "NB_RETRY_ENVOI_MAIL", ParametreJours = "NB_JOUR_RETRY_ENVOI_MAIL";

    /// <summary>L'erreur des autres lignes d'un groupe en echec (Mail.cs:227).</summary>
    internal const string ErreurGroupe = "Erreur lors de l'envoi";

    // ================================================================ LES GESTES (agent, fonction POOL_EDIT verifiee par la route)

    /// <summary>
    /// « ENVOYER PAR COURRIEL » le document produit de l'edition : la ligne deja en file part maintenant ; sinon une ligne est preparee comme
    /// DemandeEditionEmail.CreateDemandeEditionEmail (DemandeEditionEmail.cs:242-269 : objet et texte de l'edition sinon du modele, expediteur,
    /// copie, type et HTML du modele, destinataire de l'edition) puis envoyee. L'adresse saisie remplace celle de l'edition et y est reportee.
    /// </summary>
    public async Task<ResultatGeste> EnvoyerAsync(SqlConnection cn, string greffe, Appelant agent, EnvoiParCourriel demande, DateTime maintenant, CancellationToken ct)
    {
        var c = await FileCourriels.ColonnesAsync(cn, null, FileCourriels.Table, ct);
        if (!FileCourriels.Presente(c)) return Refus(MessagesEnvoiDocuments.SansFile);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var editions = await FileCourriels.EditionsAsync(cn, tx, [demande.Id], ct);
        if (!editions.TryGetValue(demande.Id, out var e)) return Refus(MessagesEnvoiDocuments.Inconnue(demande.Id));
        var derniere = (await FileCourriels.DernieresAsync(cn, tx, c, [demande.Id], ct, verrouiller: true)).GetValueOrDefault(demande.Id);
        if (ReglesEnvoi.MotifNonEnvoyable(e, derniere, true) is { } motif) return Refus(motif);
        var adresse = HabillageCourriel.Nettoyer(demande.Adresse);

        LigneCourriel ligne;
        if (derniere?.Etat == EtatsCourrielDocument.AEnvoyer)
        {
            ligne = derniere;
            if (adresse.Length > 0 && adresse != derniere.A)
            {
                await FileCourriels.EcrireAsync(cn, tx, $"UPDATE {FileCourriels.Table} SET DMEEE_TO = @a WHERE DMEEE_ID_DMEEE = @id", ct, ("@a", adresse), ("@id", ligne.Id));
                ligne = ligne with { A = adresse };
            }
        }
        else
        {
            var modele = await ModeleAsync(cn, tx, e.TypeModele!, ct);
            if (modele is null) return Refus(MessagesEnvoiDocuments.ModeleInconnu(e.TypeModele!));
            var a = adresse.Length > 0 ? adresse : HabillageCourriel.Nettoyer(e.Adresse);
            if (a.Length == 0) return Refus(MessagesEnvoiDocuments.SansAdresse(e.Libelle));
            ligne = await PreparerAsync(cn, tx, c, e, modele, a, maintenant, ct);
        }
        if (adresse.Length > 0) await ReporterAdresseAsync(cn, tx, e.Id, adresse, ct);

        var issue = await EnvoyerGroupeAsync(cn, tx, greffe, [ligne], editions, ModeGeste, agent, maintenant, ct);
        await EnregistrerAsync(cn, tx, c, [ligne], issue, maintenant, agent, ct);
        await JournalGestes.EcrireAsync(cn, tx, agent, Ecran, "demande", Objet(e), Texte(e.Id), "a cree", null,
            new { courriel = ligne.Id, destinataires = issue.Parti ? issue.Destinataires : ligne.A, parti = issue.Parti, erreur = issue.Erreur }, ct);
        await tx.CommitAsync(ct);
        return Issue(e, issue);
    }

    /// <summary>
    /// ENVOIE EN UN SEUL COURRIEL les documents des editions <paramref name="ids"/>, que leur geste vient d'ecrire pour UN destinataire, au meme modele, au meme
    /// objet et au meme texte (les pieces d'un dossier, Serveur/Socle/EcransMain/SortiePieces.cs). En echec, chaque ligne garde l'erreur et se relance, comme
    /// un envoi de la file.
    /// </summary>
    internal async Task<IssueEnvoi> EnvoyerEnsembleAsync(SqlConnection cn, string greffe, Appelant agent, int[] ids, DateTime maintenant, CancellationToken ct)
    {
        var c = await FileCourriels.ColonnesAsync(cn, null, FileCourriels.Table, ct);
        if (!FileCourriels.Presente(c)) return IssueEnvoi.Echec(MessagesEnvoiDocuments.SansFile);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var editions = await FileCourriels.EditionsAsync(cn, tx, ids, ct);
        var lignes = new List<LigneCourriel>();
        foreach (var e in ids.Select(id => editions[id]))
        {
            if (await ModeleAsync(cn, tx, e.TypeModele ?? "", ct) is not { } modele) return IssueEnvoi.Echec(MessagesEnvoiDocuments.ModeleInconnu(e.TypeModele ?? ""));
            lignes.Add(await PreparerAsync(cn, tx, c, e, modele, HabillageCourriel.Nettoyer(e.Adresse), maintenant, ct));
        }
        var issue = await EnvoyerGroupeAsync(cn, tx, greffe, lignes, editions, ModeGeste, agent, maintenant, ct);
        await EnregistrerAsync(cn, tx, c, lignes, issue, maintenant, agent, ct);
        foreach (var l in lignes)
            await JournalGestes.EcrireAsync(cn, tx, agent, Ecran, "demande", Objet(editions[l.IdEdition]), Texte(l.IdEdition), "a cree", null,
                new { courriel = l.Id, destinataires = issue.Parti ? issue.Destinataires : l.A, parti = issue.Parti, erreur = issue.Erreur }, ct);
        await tx.CommitAsync(ct);
        return issue;
    }

    /// <summary>La ligne de la file d'une edition (DemandeEditionEmail.CreateDemandeEditionEmail) : son objet et son texte, sinon ceux du modele.</summary>
    private static async Task<LigneCourriel> PreparerAsync(SqlConnection cn, SqlTransaction tx, HashSet<string> c, EditionCourriel e, ModeleEnvoi modele, string adresse,
                                                           DateTime maintenant, CancellationToken ct)
    {
        var colonnes = new Dictionary<string, object?>
        {
            ["DMEEE_ID_DMNED"] = e.Id, ["DMEEE_TYPE"] = modele.Type, ["DMEEE_SUJET"] = e.Sujet ?? modele.Sujet, ["DMEEE_CORPS"] = e.Corps ?? modele.Corps,
            ["DMEEE_FROM"] = modele.Expediteur, ["DMEEE_COPY_TO"] = modele.Copie, ["DMEEE_CORPS_HTML"] = modele.CorpsHtml, ["DMEEE_TO"] = adresse,
            ["DMEEE_DATE_CREATION"] = maintenant,
        };
        // NOT NULL dans RIG_DEV (DEFAULT 0) et dans la base V3 de dev (sans DEFAULT) ; RIG v2 le prend de la maquette (CreateDemandeEditionEmail :265).
        if (c.Contains("DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE")) colonnes["DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE"] = false;
        var id = Convert.ToInt32(await FileCourriels.ValeurAsync(cn, tx,
            $"INSERT INTO {FileCourriels.Table} ({string.Join(", ", colonnes.Keys)}) OUTPUT INSERTED.DMEEE_ID_DMEEE VALUES ({string.Join(", ", colonnes.Keys.Select(k => "@" + k))})",
            ct, [.. colonnes.Select(kv => ("@" + kv.Key, kv.Value))]), CultureInfo.InvariantCulture);
        return (await FileCourriels.LignesAsync(cn, tx, c, [id], ct))[0];
    }

    /// <summary>
    /// « RELANCER L'ENVOI » d'un courriel en echec (« Renvoyer un mail en erreur » de la File des editions, OPE_POOL.cs:721-811 ; possible tant que
    /// la ligne est en erreur, jamais partie, non annulee et le document produit, cmsPoolEdit_Opening :296-305). L'adresse corrigee, controlee
    /// avant toute ecriture, remplace les destinataires de la ligne et l'adresse de l'edition ; l'edition sort de l'erreur (EZ -> E, PZ -> P,
    /// _RetirerPhaseErreur :944-952) ; puis le courriel repart MAINTENANT (RIG v2 le remet au passage suivant de son traitement).
    /// </summary>
    public async Task<ResultatGeste> RelancerAsync(SqlConnection cn, string greffe, Appelant agent, EnvoiParCourriel demande, DateTime maintenant, CancellationToken ct)
    {
        var c = await FileCourriels.ColonnesAsync(cn, null, FileCourriels.Table, ct);
        if (!FileCourriels.Presente(c)) return Refus(MessagesEnvoiDocuments.SansFile);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var editions = await FileCourriels.EditionsAsync(cn, tx, [demande.Id], ct);
        if (!editions.TryGetValue(demande.Id, out var e)) return Refus(MessagesEnvoiDocuments.Inconnue(demande.Id));
        var derniere = (await FileCourriels.DernieresAsync(cn, tx, c, [demande.Id], ct, verrouiller: true)).GetValueOrDefault(demande.Id);
        if (ReglesEnvoi.MotifNonRelancable(e, derniere) is { } motif) return Refus(motif);
        var ligne = derniere!;
        var adresse = HabillageCourriel.Nettoyer(demande.Adresse);
        if (adresse.Length > 0)
        {
            var invalides = ReglesEnvoi.Invalides(ReglesEnvoi.RemplacerListes(adresse, await ListesAsync(cn, tx, ct)));
            if (invalides.Count > 0) return Refus(MessagesEnvoiDocuments.AdressesInvalides(invalides));
        }
        var avant = new { erreur = ligne.Erreur, destinataires = ligne.A, phase = e.Phase };
        await FileCourriels.EcrireAsync(cn, tx, $"UPDATE {FileCourriels.Table} SET DMEEE_ERREUR = NULL{(adresse.Length > 0 ? ", DMEEE_TO = @a" : "")} WHERE DMEEE_ID_DMEEE = @id",
                                        ct, ("@a", adresse), ("@id", ligne.Id));
        ligne = ligne with { Erreur = null, A = adresse.Length > 0 ? adresse : ligne.A };
        if (adresse.Length > 0) await ReporterAdresseAsync(cn, tx, e.Id, adresse, ct);
        if (ReglesEnvoi.HorsErreur(e.Phase) is { } phase)
        {
            await FileCourriels.EcrireAsync(cn, tx, "UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT = @p WHERE DMNED_ID_DMNED = @id", ct, ("@p", phase), ("@id", e.Id));
            e = e with { Phase = phase };
            editions[e.Id] = e;
        }

        var issue = await EnvoyerGroupeAsync(cn, tx, greffe, [ligne], editions, ModeRelance, agent, maintenant, ct);
        await EnregistrerAsync(cn, tx, c, [ligne], issue, maintenant, agent, ct);
        await JournalGestes.EcrireAsync(cn, tx, agent, Ecran, "demande", Objet(e), Texte(e.Id), "a modifie", avant,
            new { erreur = issue.Erreur, destinataires = ligne.A, phase = e.Phase, parti = issue.Parti }, ct);
        await tx.CommitAsync(ct);
        return Issue(e, issue);
    }

    /// <summary>
    /// « ANNULER L'ENVOI DU COURRIEL » (OPE_POOL.annulerEnvoiMailToolStripMenuItem_Click, :681-719 ; DemandeEditionEmail.AnnulerEnvoi, :394-415) :
    /// tant qu'il n'est pas parti (en file ou en erreur) ; date et auteur de l'annulation ; ni le passage de la file ni la relance ne le reprennent.
    /// D'autres editions qui partiraient dans le meme courriel groupe le font quand meme : le message le dit (GetListeMemeMessage).
    /// </summary>
    public async Task<ResultatGeste> AnnulerAsync(SqlConnection cn, Appelant agent, EnvoiParCourriel demande, DateTime maintenant, CancellationToken ct)
    {
        var c = await FileCourriels.ColonnesAsync(cn, null, FileCourriels.Table, ct);
        if (!FileCourriels.Presente(c)) return Refus(MessagesEnvoiDocuments.SansFile);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var editions = await FileCourriels.EditionsAsync(cn, tx, [demande.Id], ct);
        if (!editions.TryGetValue(demande.Id, out var e)) return Refus(MessagesEnvoiDocuments.Inconnue(demande.Id));
        var derniere = (await FileCourriels.DernieresAsync(cn, tx, c, [demande.Id], ct, verrouiller: true)).GetValueOrDefault(demande.Id);
        if (ReglesEnvoi.MotifNonAnnulable(derniere, c.Contains("DMEEE_DATE_ANNULATION")) is { } motif) return Refus(motif);
        var ligne = derniere!;
        var autres = await FileCourriels.MemeMessageAsync(cn, tx, c, ligne, ct);
        await FileCourriels.EcrireAsync(cn, tx, $"""
            UPDATE {FileCourriels.Table} SET DMEEE_DATE_ANNULATION = @m{(c.Contains("DMEEE_AUTEUR_ANNULATION") ? ", DMEEE_AUTEUR_ANNULATION = @a" : "")}
            WHERE DMEEE_ID_DMEEE = @id
            """, ct, ("@m", maintenant), ("@a", FileCourriels.Couper(agent.CompteWindows, 50)), ("@id", ligne.Id));
        await JournalGestes.EcrireAsync(cn, tx, agent, Ecran, "demande", Objet(e), Texte(e.Id), "a desactive",
            new { courriel = ligne.Id, etat = ligne.Etat, erreur = ligne.Erreur }, new { courriel = ligne.Id, annuleLe = maintenant }, ct);
        await tx.CommitAsync(ct);
        var message = MessagesEnvoiDocuments.Annule(e.Libelle) + (autres > 0 ? " " + MessagesEnvoiDocuments.MemeMessage(autres) : "");
        return new ResultatGeste(true, message) { Ids = [Texte(e.Id)], Avertissement = autres > 0 };
    }

    // ================================================================ LE PASSAGE DE LA FILE (traitement sans agent)

    /// <summary>
    /// UN PASSAGE DE LA FILE DES COURRIELS DU GREFFE, EditionLot2EmettreMails\Mail.EnvoyerMails(codeGreffe) (Mail.cs:64-266) : d'abord la relance
    /// automatique des envois en echec (<see cref="FileCourriels.RelancerEnErreurAsync"/>, si le greffe a ses deux parametres), puis la file
    /// (<see cref="FileCourriels.AEnvoyerAsync"/>) envoyee UN COURRIEL PAR GROUPE -- memes destinataires, copie, objet et texte (Mail.cs:96-99) --,
    /// leurs documents reunis. Un groupe en panne n'arrete pas les autres. Rend ce qui a ete fait.
    /// </summary>
    public async Task<PassageEnvoi> PasserAsync(string greffe, DateTime maintenant, CancellationToken ct)
    {
        await using var cn = await catalogue.OuvrirBaseV3Async(greffe, ct);
        var c = await FileCourriels.ColonnesAsync(cn, null, FileCourriels.Table, ct);
        if (!FileCourriels.Presente(c)) return new PassageEnvoi(0, 0, 0, 0, [MessagesEnvoiDocuments.SansFile]);
        var messages = new List<string>();

        var relances = 0;
        var (essais, jours) = (await ParametreAsync(cn, greffe, ParametreEssais, ct), await ParametreAsync(cn, greffe, ParametreJours, ct));
        if (essais is null || jours is null)
            messages.Add($"Relance automatique éteinte : le paramètre {(essais is null ? ParametreEssais : ParametreJours)} n'existe pas pour ce greffe (commun.RIG_PARAMETRE).");
        else if (!c.Contains("DMEEE_RETRY") || !c.Contains("DMEEE_DATE_RETRY"))
            messages.Add("Relance automatique éteinte : la file du greffe n'a pas les colonnes DMEEE_RETRY et DMEEE_DATE_RETRY.");
        else
        {
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
            relances = (await FileCourriels.RelancerEnErreurAsync(cn, tx, c, maintenant, jours.Value, essais.Value, ct)).Length;
            await tx.CommitAsync(ct);
            if (relances > 0) messages.Add($"{relances} envoi(s) en échec remis en file.");
        }

        int groupes = 0, envoyes = 0, erreurs = 0;
        var file = await FileCourriels.AEnvoyerAsync(cn, c, maintenant, FileCourriels.PlafondPassage, ct);
        foreach (var groupe in file.GroupBy(l => l.Groupe, StringComparer.Ordinal))
        {
            try
            {
                await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
                // Relues et verrouillees : une ligne partie, annulee ou en erreur depuis la lecture de la file n'est plus envoyee.
                var lignes = (await FileCourriels.LignesAsync(cn, tx, c, [.. groupe.Select(l => l.Id)], ct))
                             .Where(l => l.Etat == EtatsCourrielDocument.AEnvoyer).ToList();
                if (lignes.Count == 0) { await tx.CommitAsync(ct); continue; }
                groupes++;
                var editions = await FileCourriels.EditionsAsync(cn, tx, [.. lignes.Select(l => l.IdEdition)], ct);
                var issue = await EnvoyerGroupeAsync(cn, tx, greffe, lignes, editions, ModePassage, null, maintenant, ct);
                await EnregistrerAsync(cn, tx, c, lignes, issue, maintenant, null, ct);
                await tx.CommitAsync(ct);
                if (issue.Parti) { envoyes += lignes.Count; messages.Add($"Courriel parti à {issue.Destinataires} ({lignes.Count} document(s)) ."); }
                else { erreurs += lignes.Count; messages.Add($"Courriel pour {groupe.First().A} en échec : {issue.Erreur}"); }
            }
            catch (SqlException ex)
            {
                erreurs += groupe.Count();
                messages.Add($"Courriel pour {groupe.First().A} non traité : {ex.Message}");
                journal.LogError(ex, "Envoi des documents du greffe {Greffe} : un groupe de la file n'est pas traite ({Cause}).", greffe, ex.Message);
            }
        }
        return new PassageEnvoi(relances, groupes, envoyes, erreurs, [.. messages]);
    }

    // ================================================================ L'ENVOI D'UN GROUPE ET SON ENREGISTREMENT

    private async Task<IssueEnvoi> EnvoyerGroupeAsync(SqlConnection cn, SqlTransaction tx, string greffe, IReadOnlyList<LigneCourriel> lignes,
                                                      IReadOnlyDictionary<int, EditionCourriel> editions, string mode, Appelant? agent, DateTime maintenant,
                                                      CancellationToken ct)
    {
        var premiere = lignes[0];
        var modele = premiere.Type is null ? null : await ModeleAsync(cn, tx, premiere.Type, ct);
        if (modele is null && (string.IsNullOrEmpty(premiere.Sujet) || string.IsNullOrEmpty(premiere.Corps) || string.IsNullOrEmpty(premiere.De)))
            return IssueEnvoi.Echec(MessagesEnvoiDocuments.ChampsManquants);
        if (string.IsNullOrWhiteSpace(premiere.A)) return IssueEnvoi.Echec(MessagesEnvoiDocuments.ChampsManquants);
        var sujet = premiere.Sujet ?? modele!.Sujet;
        var corps = ReglesEnvoi.AvecSignature(premiere.Corps ?? modele!.Corps, premiere.Html, modele);
        var de = premiere.De ?? modele!.Expediteur;
        var copie = premiere.Copie is null && modele is not null ? modele.Copie : premiere.Copie;

        var listes = await ListesAsync(cn, tx, ct);
        var a = ReglesEnvoi.RemplacerListes(premiere.A, listes);
        var cc = string.IsNullOrWhiteSpace(copie) ? "" : ReglesEnvoi.RemplacerListes(copie, listes);
        var invalides = ReglesEnvoi.Invalides(a + ";" + cc);
        if (invalides.Count > 0) return IssueEnvoi.Echec(MessagesEnvoiDocuments.AdressesInvalides(invalides));
        if (HabillageCourriel.Nettoyer(a).Length == 0) return IssueEnvoi.Echec(MessagesEnvoiDocuments.ChampsManquants);

        // Un document par edition, joint une fois (Mail.cs:118-128 : listePJ.Contains).
        var documents = new List<DocumentCourriel>();
        var parNumero = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var liens = new Dictionary<int, string>();
        foreach (var l in lignes)
        {
            var numero = editions.GetValueOrDefault(l.IdEdition)?.Document;
            if (numero is null) return IssueEnvoi.Echec(MessagesEnvoiDocuments.FichierIntrouvable(l.IdEdition));
            // Le tampon « copie conforme » fait un autre document du meme fichier.
            var tampon = await TamponCopieConforme.TypeAsync(cn, tx, l.IdEdition, ct);
            if (!parNumero.TryGetValue($"{numero}|{tampon}", out var lien))
            {
                var (pdf, refus) = await PdfAsync(cn, tx, numero, l.IdEdition, ct);
                if (pdf is not null) (pdf, refus) = await TamponCopieConforme.AppliquerAsync(cn, tx, tampon, pdf, ct);
                if (pdf is null) return IssueEnvoi.Echec(refus!);
                var (document, erreur) = await PublicationDocuments.PublierAsync(cn, tx, greffe, optionsCourriels.Production, options.Liens, pdf, maintenant, ct);
                if (document is null) return IssueEnvoi.Echec(erreur!);
                documents.Add(document);
                parNumero[$"{numero}|{tampon}"] = lien = document.Url;
            }
            liens[l.IdEdition] = lien;
        }

        var resultat = await courriels.EnvoyerDocumentsAsync(greffe, new CourrielDocuments(
            premiere.Type ?? "DOCUMENT", de, cc.Length == 0 ? null : cc, a, sujet, corps, premiere.Html, documents,
            string.Join(";", lignes.Select(l => Texte(l.IdEdition))), mode, agent is null ? "Passage de la file des courriels" : Ecran,
            agent?.CompteWindows, Application), ct);
        if (resultat.Etat == EtatsCourriel.Echec) return IssueEnvoi.Echec("Envoie Mail : " + resultat.Erreur);
        return new IssueEnvoi(true, null, HabillageCourriel.Nettoyer(a), resultat.FichierDepot, resultat.IdCourriel, liens);
    }

    private static async Task EnregistrerAsync(SqlConnection cn, SqlTransaction tx, HashSet<string> c, IReadOnlyList<LigneCourriel> lignes, IssueEnvoi issue,
                                               DateTime maintenant, Appelant? agent, CancellationToken ct)
    {
        var colonnesEdition = await FileCourriels.ColonnesAsync(cn, tx, "v2.DEMANDE_EDITION", ct);
        for (var i = 0; i < lignes.Count; i++)
        {
            var l = lignes[i];
            if (!issue.Parti)
            {
                await FileCourriels.EcrireAsync(cn, tx, $"UPDATE {FileCourriels.Table} SET DMEEE_ERREUR = @e WHERE DMEEE_ID_DMEEE = @id", ct,
                    ("@e", FileCourriels.Couper(i == 0 ? issue.Erreur : ErreurGroupe, 1000)), ("@id", l.Id));
                continue;
            }
            await FileCourriels.EcrireAsync(cn, tx, $"UPDATE {FileCourriels.Table} SET DMEEE_DATE_ENVOI = @m, DMEEE_ERREUR = NULL WHERE DMEEE_ID_DMEEE = @id", ct,
                ("@m", maintenant), ("@id", l.Id));
            if (colonnesEdition.Contains("DMNED_ENVOI_PAR_MAIL"))
                await FileCourriels.EcrireAsync(cn, tx, "UPDATE v2.DEMANDE_EDITION SET DMNED_ENVOI_PAR_MAIL = 0 WHERE DMNED_ID_DMNED = @id", ct, ("@id", l.IdEdition));
            if (issue.IdCourriel is { } idCourriel)
                await FileCourriels.EcrireAsync(cn, tx, """
                    INSERT INTO sed.CourrielDocument (IdCourriel, IdEdition, IdLigneCourriel, Lien, EnvoyeLe, Agent)
                    VALUES (@c, @e, @l, @lien, @m, @a)
                    """, ct, ("@c", idCourriel), ("@e", l.IdEdition), ("@l", l.Id), ("@lien", FileCourriels.Couper(issue.Liens.GetValueOrDefault(l.IdEdition, ""), 1000)),
                    ("@m", maintenant), ("@a", FileCourriels.Couper(agent?.NomAffiche, 80)));
        }
    }

    // ================================================================ LECTURES

    /// <summary>Le modele <paramref name="type"/> du greffe ; null s'il n'existe pas.</summary>
    internal static async Task<ModeleEnvoi?> ModeleAsync(SqlConnection cn, SqlTransaction? tx, string type, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT Type, Sujet, Corps, CorpsHtml, Expediteur, Copie, SignatureActive, Signature FROM soc.ModeleMessage WHERE Type = @t
            """, cn, tx);
        cmd.Parameters.AddWithValue("@t", type.Trim());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string? T(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return new ModeleEnvoi(r.GetString(0).Trim(), r.GetString(1), r.GetString(2), r.GetBoolean(3), T(4), T(5), r.GetBoolean(6), T(7));
    }

    /// <summary>Les listes de diffusion du greffe par code : leurs adresses, actives, judiciaires (soc.ListeDiffusion).</summary>
    internal static async Task<Dictionary<string, (string Adresses, bool Actif, bool Judiciaire)>> ListesAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        var listes = new Dictionary<string, (string, bool, bool)>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("SELECT Code, Adresses, Actif, Judiciaire FROM soc.ListeDiffusion", cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) listes.TryAdd(r.GetString(0).Trim(), (r.GetString(1), r.GetBoolean(2), r.GetBoolean(3)));
        return listes;
    }

    /// <summary>
    /// Le PDF du document <paramref name="numero"/> de la GED (l'archive decompressee comme GedRig.GetFile, sinon sa version PDF : FichierGed) ;
    /// sinon le motif. RIG v2 demande le PDF au service de fichiers, qui convertit un Word (DemandeEditionEmail.GetPieceJointe) : la V3 n'a pas
    /// de conversion, un document qui n'est pas un PDF ne part pas.
    /// </summary>
    private static async Task<(byte[]? Pdf, string? Refus)> PdfAsync(SqlConnection cn, SqlTransaction tx, string numero, int idEdition, CancellationToken ct)
    {
        byte[]? archive = null, versionPdf = null;
        var nom = "";
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) GDRG_FICHIER, GDRG_FICHIER_PDF, ISNULL(GDRG_NOM_FICHIER, '') FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@n", numero);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return (null, MessagesEnvoiDocuments.FichierIntrouvable(idEdition));
            archive = r.IsDBNull(0) ? null : (byte[])r[0];
            versionPdf = r.IsDBNull(1) ? null : (byte[])r[1];
            nom = r.GetString(2).Trim();
        }
        var fichier = archive is not null ? FichierGed.Extraire(archive, nom, out _) : null;
        if (fichier is not null && FichierGed.Type(fichier) != "application/pdf" && versionPdf is not null) fichier = versionPdf;
        fichier ??= versionPdf;
        if (fichier is null) return (null, MessagesEnvoiDocuments.FichierIntrouvable(idEdition));
        return FichierGed.Type(fichier) == "application/pdf" ? (fichier, null) : (null, MessagesEnvoiDocuments.PasUnPdf(idEdition));
    }

    /// <summary>Un parametre entier de RIG v2 (RigParametre.GetRigParametreByNom : celui du greffe, sinon le commun) ; null s'il n'existe pas.</summary>
    private static async Task<int?> ParametreAsync(SqlConnection cn, string greffe, string nom, CancellationToken ct)
    {
        if (await FileCourriels.ValeurAsync(cn, null, "SELECT OBJECT_ID('commun.RIG_PARAMETRE')", ct) is null) return null;
        var v = await FileCourriels.ValeurAsync(cn, null, """
            SELECT TOP (1) PARAM_VALEUR_INT FROM commun.RIG_PARAMETRE
            WHERE PARAM_NOM = @nom AND (PARAM_CODE_GREFFE = @g OR PARAM_CODE_GREFFE IS NULL OR PARAM_CODE_GREFFE = '')
            ORDER BY CASE WHEN PARAM_CODE_GREFFE = @g THEN 0 ELSE 1 END, PARAM_ID
            """, ct, ("@nom", nom), ("@g", greffe));
        return v is null ? null : Convert.ToInt32(v, CultureInfo.InvariantCulture);
    }

    private static Task ReporterAdresseAsync(SqlConnection cn, SqlTransaction tx, int idEdition, string adresse, CancellationToken ct)
        => FileCourriels.EcrireAsync(cn, tx, """
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ADRESSE_MAIL_DESTINATAIRE') IS NOT NULL
                UPDATE v2.DEMANDE_EDITION SET DMNED_ADRESSE_MAIL_DESTINATAIRE = @a WHERE DMNED_ID_DMNED = @id
            """, ct, ("@a", adresse), ("@id", idEdition));

    // ================================================================ OUTILS

    private static ResultatGeste Refus(string motif) => new(false, motif);

    private static ResultatGeste Issue(EditionCourriel e, IssueEnvoi issue)
        => issue.Parti
            ? new ResultatGeste(true, MessagesEnvoiDocuments.Envoye(e.Libelle, issue.Destinataires, issue.FichierDepot)) { Ids = [Texte(e.Id)] }
            : new ResultatGeste(true, MessagesEnvoiDocuments.NonParti(e.Libelle, issue.Erreur!)) { Ids = [Texte(e.Id)], Avertissement = true };

    private static string Objet(EditionCourriel e)
        => $"le courriel de l'édition « {e.Libelle} »" + (e.Destinataire.Length > 0 ? $" pour {e.Destinataire}" : "");

    private static string Texte(int id) => id.ToString(CultureInfo.InvariantCulture);
}

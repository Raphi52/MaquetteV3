using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Intégrer des créances » (PROC_INTEGCREANCE) : les creances transitoires en attente d'integration (LecteurCreancesTransitoires.cs,
/// CreancesTransitoires.Requete(true)), une File. Plan « RIG v3 100 % fonctionnel », lot 12, 27/11/2026.
/// GROUPES : le mode de la creance (Admissions, Contestations, Défauts de réponse : les trois onglets de la V2,
/// eModeIntegrationCreances). ETAT : sans erreur -> AFaire « À intégrer » ; avec CRTRA_NATURE_ERREUR -> EnCours « En erreur » (elle
/// se re-integre apres correction, IntegrationCreances.cs:83 remet l'erreur a vide) ; une creance integree sort de la liste.
/// </summary>
internal sealed class LecteurIntegrationCreances : ILecteurEcran
{
    public string Procedure => "PROC_INTEGCREANCE";

    internal static string GroupeDe(string mode) => mode switch
    {
        CreancesTransitoires.Contestation => "Contestations",
        CreancesTransitoires.DefautReponse => "Défauts de réponse",
        _ => "Admissions",
    };

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, CreancesTransitoires.Requete(enAttenteSeulement: true), r => new LigneLue(
                CreancesTransitoires.Nom(r), CreancesTransitoires.Precisions(r), GroupeDe(CreancesTransitoires.Groupe(r)),
                FormeLigne.Texte(r, "CRTRA_NATURE_ERREUR").Length > 0 ? "EnCours" : "AFaire", [])
            { Id = FormeLigne.Texte(r, "CRTRA_ID_CRTRA") }, ct, new SqlParameter("@plafond", plafond));
}

/// <summary>
/// « Intégrer des créances » (PROC_INTEGCREANCE) : les gestes Agir sur les creances cochees -- « Audience » (la saisie par créance, par lot),
/// « Intégrer les créances sélectionnées », « Supprimer le fichier » -- et l'import (Ajouter). Mode d'emploi : EcrivainEcran.cs ; l'admission :
/// CreancesPcV2.cs ; la contestation et le défaut de réponse : ContestationsCreancesV2.cs (lot 27).
///
/// SOURCE (ancien RIG) : IntegrationCreances.GenereCreances (INTCREA\1 Integration des Creances Transitoires\IntegrationCreances.cs:75-
/// 539), appelee sur la selection de l'onglet (une procedure collective par integration, Detail OPE de proc_integcreance.md) :
///   - une creance a la fois ; une erreur sur l'une n'arrete pas les autres (« continue », :111-516) : son erreur est ECRITE dans
///     CRTRA_NATURE_ERREUR (SauveImportation, CreanceTransitoire.cs:1065-1067) et le rapport final compte reussites et erreurs ;
///   - l'ADMISSION (CreancesPcV2) ; la CONTESTATION et le DEFAUT DE REPONSE (ContestationsCreancesV2 : instance numerotee, parties, appel au
///     cabinet, decision, evenements, facture, mots directeurs) ; ce qui cree encore une instance (etat 6, PC d'avant le 15/02/2009) est SAUTE
///     et nomme dans le message, sans rien ecrire pour lui (ce n'est pas une erreur de la V2) ;
///   - rien d'integre ni d'erreur ecrite : refus (le socle n'ecrit rien), champs et lignes en rouge.
/// LA SAISIE « AUDIENCE » (geste Agir sur les creances cochees) : cabinet de juge, heure, classement, lieu, date de l'acte, persistes sur
/// chaque contestation (ContestationsCreancesV2.EnregistrerAudienceAsync, SauvegardeTransitoire de la grille de RIG v2).
/// IMPORTER UN NOUVEAU FICHIER (geste Ajouter, sans ligne cochee ; OPE_INTEGRER_INTEGCREANCE.cs:79-91, :219-262) : le fichier choisi
/// sur le poste (« Fichier de créances », un champ Fichier de l'ecran) est lu comme RIG v2 (FichiersCreancesV2) puis chaque creance
/// est sauvee en creance transitoire (ImportFichierCreances.cs), tout le fichier dans la transaction du geste comme la V2
/// (BeginTransaction("IntegCreances"), :43-69). Les STATISTIQUES du fichier (la grille de la V2 : date, PC, admissions, contestations,
/// defauts de reponse, total ; CreanceTransitoireStat.GetFileList) sont rendues dans le message. Les refus de la V2 mettent le champ
/// « Fichier de créances » en rouge, avec son message : nom deja integre, format non reconnu, aucune creance ; un fichier que la V2 ne
/// sait pas lire (son Exception) ajoute le COURRIEL A LA HOTLINE JUDICIAIRE que la V2 envoie (Outils.SendMailJudHL, :248-252), rendu
/// tel quel (objet et texte) sans etre envoye -- la V3 n'appelle aucun service exterieur (contexte du plan-0b5d53ce).
/// SUPPRIMER LE FICHIER (menu de la grille des fichiers, _SupprimerMenuItem_Click, :398-424) : sur les creances cochees, toutes les
/// creances en attente de LEUR fichier (meme nom, meme PC, meme jour d'import ; GetCreancesAndContestationsEnAttenteByFileName,
/// CreanceTransitoire.cs:729-741) sont ignorees : CRTRA_NATURE_ERREUR « Créance ignorée le … à …h… par … » (Refusee, :227-238) et
/// CRTRA_DATE_INSERTION_RIG = maintenant ; elles sortent de la liste.
/// ECARTS MESURES (la V3 n'a pas ce que la V2 lit, rien d'invente a la place) : le fichier n'est pas deplace dans « Fichiers déjà
/// joués » du poste ni copie dans « Archive Créances intégrées » du repertoire commun du greffe (ArchiveFile, :271-305 : des dossiers
/// du poste et du reseau du greffe, que le serveur V3 ne voit pas) ; l'adresse creee n'est pas normalisee par MEDIA_POSTE (decoupage
/// de la voie, ville de la base postale, pays « ZZZ » des contestations : FIC_HEXCOM et la base Mediaposte ne sont pas dans la base
/// V3) -- la voie reste en une ligne, comme les autres adresses saisies de la V3 (EcrivainRepertoireCreanciers).
/// </summary>
internal sealed class EcrivainIntegrationCreances : IEcrivainEcran
{
    public string Procedure => "PROC_INTEGCREANCE";
    public string Ecran => "Intégrer des créances";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir, TypeGeste.Ajouter];

    /// <summary>Le geste « Supprimer le fichier » et le champ du fichier, ceux du descripteur (Pont/EcransGeneres/Facturer.cs, PROC_INTEGCREANCE) ;
    /// l'import est le geste Ajouter, l'integration tout autre geste Agir.</summary>
    internal const string Supprimer = "Supprimer le fichier", ChampFichier = "Fichier de créances";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Type == TypeGeste.Ajouter) return await ImportFichierCreances.ImporterAsync(geste, ct);
        var ids = geste.Demande.Ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
                                   .Where(n => n > 0).Distinct().Order().ToList();
        if (geste.Demande.Nom == ContestationsCreancesV2.GesteAudience)
            return ids.Count == 0 ? IssueGeste.Refuser("Aucune créance cochée : aucune audience n'est enregistrée.")
                                  : await ContestationsCreancesV2.EnregistrerAudienceAsync(geste, ids, ct);
        if (geste.Demande.Nom == Supprimer)
            return ids.Count == 0 ? IssueGeste.Refuser("Aucune créance cochée : aucun fichier n'est supprimé.") : await ImportFichierCreances.SupprimerAsync(geste, ids, ct);
        if (ids.Count == 0) return IssueGeste.Refuser("Aucune créance cochée : rien n'est intégré.");

        // Les créances lues AVANT toute écriture, dans l'ordre des identifiants (IntegrationCreances.cs:107) : les réglages et la saisie du défaut
        // se contrôlent d'abord, un refus n'écrit rien.
        var lues = new List<(int Id, CreancesPcV2.Transitoire? T)>();
        foreach (var id in ids) lues.Add((id, await CreancesPcV2.TransitoireAsync(geste, id, ct)));
        var contestations = lues.Any(l => l.T is { Contestee: true });
        var defauts = lues.Any(l => l.T is { DefautReponse: true });
        ContestationsCreancesV2.Reglages? reglages = null;
        var saisie = ContestationsCreancesV2.Saisie.Lire(geste);
        if (contestations || defauts)
        {
            var (lus, refusReglages) = await ContestationsCreancesV2.ReglagesAsync(geste, contestations, defauts, ct);
            if (refusReglages is not null) return refusReglages;
            reglages = lus;
            if (defauts && await ContestationsCreancesV2.ValiderDefautAsync(geste, saisie, ct) is { } refusDefaut) return refusDefaut;
        }

        var traces = new List<TraceGeste>();
        var integrees = new List<string>();
        var erreurs = new List<string>();
        var sautees = new List<string>();
        var rejets = new List<ChampEnErreur>();
        var admises = new List<(CreancesPcV2.Transitoire T, CreancesPcV2.CreanceIntegree C)>();
        foreach (var (id, t) in lues)
        {
            if (t is null) { sautees.Add($"n° {id} (déjà intégrée ou absente)"); continue; }
            var nom = t.Nom.Length > 0 ? t.Nom : $"la créance transitoire n° {id}";
            if (t.Contestee || t.DefautReponse)
            {
                var issue = await ContestationsCreancesV2.IntegrerAsync(geste, t, reglages!, saisie, ct);
                if (issue.Arret is { } arret) return arret;
                if (issue.Creee is { } c)
                {
                    await ValiderDemandeAsync(geste, c.IdDemande, ct);
                    // fix-ok: le message du geste nomme désormais les convocations et les éditions non reprises (mesuré au banc : le message réel
                    // ne disait rien des convocations ; Creee ne les portait pas). Le défaut n'a ni facture ni convocation : rien n'est ajouté.
                    integrees.Add($"{nom} ({(t.Contestee ? "contestation" : "défaut de réponse")} : instance {c.Role}" +
                                  (c.Facture is null ? "" : $", {c.Facture}") +
                                  (c.Convocations.Count == 0 ? "" : $", convocations : {string.Join(" ; ", c.Convocations)}") +
                                  (c.NonReprises.Count == 0 ? "" : $", éditions non reprises par la V3 : {string.Join(" ; ", c.NonReprises)}") + ")");
                    traces.AddRange(c.Traces);
                }
                else if (issue.Rejet is { } rejet)
                {
                    sautees.Add($"{nom} : {rejet.Motif}");
                    rejets.AddRange(rejet.Champs);
                }
                else if (issue.NatureErreur is { } natureErreur)
                {
                    await geste.EcrireAsync("UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_NATURE_ERREUR = @e WHERE CRTRA_ID_CRTRA = @id", ct,
                        new SqlParameter("@e", natureErreur), new SqlParameter("@id", id));
                    erreurs.Add($"{nom} : {natureErreur}");
                    traces.Add(new TraceGeste("affaire", $"la créance transitoire n° {id} ({nom})", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                        new { Erreur = (string?)null }, new { Erreur = natureErreur }));
                }
                continue;
            }
            var (creance, refus, natureErreurV2) = await CreancesPcV2.IntegrerAdmissionAsync(geste, t, ct);
            if (creance is not null)
            {
                // _CloturerDemandes (OPE_CREANCES_BASE.cs:373-380, apres SauveCreancesImportees : OPE_CREANCES_ADMISSION.cs:307-308) : la demande
                // de la creance passe validee ; sa ligne du rapport general reste ouverte. Mesure sur RIG_DEV le 03/12/2026 : demandes 7024785 et
                // 7024786, etat V, ligne sans heure de fin ni etat de sortie. « Ajouter une créance » (PROC_ADDCREANCE) ne le fait pas.
                await ValiderDemandeAsync(geste, creance.Demande.Id, ct);
                integrees.Add($"{nom} (créance n° {creance.NumeroOrdre} de la PC {creance.NumPc})");
                admises.Add((t, creance));
                traces.Add(CreancesPcV2.Trace(t, creance));
            }
            else if (natureErreurV2 is not null)
            {
                await geste.EcrireAsync("UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_NATURE_ERREUR = @e WHERE CRTRA_ID_CRTRA = @id", ct,
                    new SqlParameter("@e", natureErreurV2), new SqlParameter("@id", id));
                erreurs.Add($"{nom} : {natureErreurV2}");
                traces.Add(new TraceGeste("affaire", $"la créance transitoire n° {id} ({nom})", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Erreur = (string?)null }, new { Erreur = natureErreurV2 }));
            }
            else sautees.Add($"{nom} : {refus}");
        }
        if (traces.Count == 0)
        {
            var motif = "Aucune créance intégrée : " + string.Join(" ; ", sautees);
            return rejets.Count > 0 ? IssueGeste.Refuser(motif, rejets) : IssueGeste.Refuser(motif);
        }
        // Les avis d'admission (EditionCreances, OPE_CREANCES_ADMISSION.cs:447-487) : une demande du processus par PC, ses avis et son bordereau
        // dans la file des editions (CreancesPcV2.AvisAsync).
        var avis = new List<CreancesPcV2.AvisPoses>();
        foreach (var parPc in admises.GroupBy(a => a.C.IdPc))
        {
            var (poses, refusAvis) = await CreancesPcV2.AvisAsync(geste, [.. parPc], ct);
            if (refusAvis is not null) return IssueGeste.Refuser(refusAvis);
            if (poses is null) continue;
            avis.Add(poses);
            traces.Add(new TraceGeste("demande", $"la demande {poses.Demande.Numero} ({poses.Nom})", poses.Demande.Id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Pc = poses.NumPc, Editions = poses.Editions }));
        }
        var message = $"{integrees.Count} créance{(integrees.Count > 1 ? "s" : "")} intégrée{(integrees.Count > 1 ? "s" : "")} dans la base du greffe" +
                      (integrees.Count > 0 ? " : " + string.Join(", ", integrees) : "") +
                      $" ; {erreurs.Count} créance{(erreurs.Count > 1 ? "s" : "")} en erreur" + (erreurs.Count > 0 ? " : " + string.Join(", ", erreurs) : "") + ".";
        // _ShowErrorsAfterIntegration (OPE_CREANCES_BASE.cs:341-357) : des creances en erreur -> ce bilan part aussi en courriel a la hotline
        // judiciaire (« Echec intégration INTCREA », Outils.SendMailJudHL) ; la V3 n'appelle aucun service exterieur : il est nomme, non envoye.
        // fix-ok: ajouts du lot 8, pas des correctifs -- cause lue le 03/12/2026 : l'en-tete nommait comme non faits l'import du fichier, ses
        // statistiques et ce courriel, absents de cet ecrivain (grep SendMailJudHL dans INTCREA : OPE_INTEGRER_INTEGCREANCE.cs:310, OPE_CREANCES_BASE.cs:356).
        if (erreurs.Count > 0)
            message += " Courriel « Echec intégration INTCREA » à la hotline judiciaire (ce bilan) : non envoyé, la V3 n'appelle aucun service extérieur.";
        foreach (var a in avis)
            message += $" Avis d'admission de la PC {a.NumPc} : {a.Editions - 1} avis et le bordereau dans la file des éditions (demande {a.Demande.Numero}, « {a.Nom} »).";
        if (sautees.Count > 0) message += " Non intégrées par la V3 : " + string.Join(" ; ", sautees);
        // Le tableau des editions apres la validation (ResultatGeste.Editions, EditionsV2.DuGesteAsync ; modele : EcrivainComptesAnnuels).
        return new IssueGeste.Fait(message, [.. traces], [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [.. avis.Select(a => a.Demande.Id)], ct),
        };
    }

    /// <summary>La demande d'une créance intégrée passe validée (DMND_ETAT_DEMANDE « V », _CloturerDemandes, OPE_CREANCES_BASE.cs:373-380).</summary>
    private static Task ValiderDemandeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
        => geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V' WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", idDemande));
}

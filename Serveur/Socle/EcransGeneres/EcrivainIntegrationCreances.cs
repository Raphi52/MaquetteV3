using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Intégrer des créances » (PROC_INTEGCREANCE) : les creances transitoires en attente d'integration (LecteurCreancesTransitoires.cs,
/// CreancesTransitoires.Requete(true)), une File. Plan « RIG v3 100 % fonctionnel », lot 12, 27/11/2026.
/// GROUPES : le mode de la creance (Admissions, Contestations, Défauts de réponse : les trois onglets de la V2, eModeIntegrationCreances).
/// ETAT : sans erreur -> AFaire « À intégrer » ; avec CRTRA_NATURE_ERREUR -> EnCours « En erreur » (elle se re-integre apres correction,
/// IntegrationCreances.cs:83 remet l'erreur a vide) ; une creance integree sort de la liste.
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
/// « Intégrer des créances » (PROC_INTEGCREANCE) : INTEGRER_SELECTIONNEES, sur les creances cochees. Mode d'emploi : EcrivainEcran.cs ;
/// l'integration d'une creance : CreancesPcV2.cs (admission), ContestationsCreancesV2.cs (contestation et defaut de reponse, lot 27).
///
/// SOURCE (ancien RIG) : IntegrationCreances.GenereCreances (INTCREA\1 Integration des Creances Transitoires\IntegrationCreances.cs:75-
/// 539), appelee sur la selection de l'onglet (une procedure collective par integration, Detail OPE de proc_integcreance.md) :
///   - une creance a la fois ; une erreur sur l'une n'arrete pas les autres (« continue », :111-516) : son erreur est ECRITE dans
///     CRTRA_NATURE_ERREUR (SauveImportation, CreanceTransitoire.cs:1065-1067) et le rapport final compte reussites et erreurs ;
///   - LA CONTESTATION ET LE DEFAUT DE REPONSE (lot 27) : l'audience de chaque contestation s'ecrit SUR SA CREANCE par le geste « Saisir
///     l'audience » (ContestationsCreancesV2.SaisirAudienceAsync, comme UltDGV_Contestation.cs:901-908). L'integration CONTROLE avant toute ecriture
///     (ContestationsCreancesV2.PreparerAsync, comme OPE_CREANCES_CONTESTATION.cs:371-476) : une creance sans audience, sans acte, sans adresse ou
///     sans PC est rouge sur sa ligne ; un seul refus n'ecrit rien pour le lot. Puis chaque creance cree son instance (ContestationsCreancesV2.EcrireAsync) ;
///   - ce qui cree encore une instance sans etre pris par la V3 (etat 6, PC d'avant le 15/02/2009 : InstanceACreer, CreanceTransitoire.cs:
///     961-965) est SAUTE et nomme dans le message, sans rien ecrire pour lui (ce n'est pas une erreur de la V2) ;
///   - rien d'integre ni d'erreur ecrite : refus (le socle n'ecrit rien).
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
    internal const string Supprimer = "Supprimer le fichier", ChampFichier = "Fichier de créances", SaisirAudience = "Saisir l'audience", ChampMalgreNd = "Intégrer malgré une civilité ND";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Type == TypeGeste.Ajouter) return await ImportFichierCreances.ImporterAsync(geste, ct);
        var ids = geste.Demande.Ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
                                   .Where(n => n > 0).Distinct().Order().ToList();
        if (geste.Demande.Nom == Supprimer)
            return ids.Count == 0 ? IssueGeste.Refuser("Aucune créance cochée : aucun fichier n'est supprimé.") : await ImportFichierCreances.SupprimerAsync(geste, ids, ct);
        // Saisir l'audience : geste propre, qui ecrit l'audience
        // de chaque contestation cochee sur sa creance, avant son integration (ContestationsCreancesV2.SaisirAudienceAsync).
        if (geste.Demande.Nom == SaisirAudience)
            return ids.Count == 0 ? IssueGeste.Refuser("Aucune créance cochée : aucune audience n'est saisie.") : await ContestationsCreancesV2.SaisirAudienceAsync(geste, ids, ct);
        if (ids.Count == 0) return IssueGeste.Refuser("Aucune créance cochée : rien n'est intégré.");

        // Les controles de la contestation et du defaut AVANT toute ecriture (un refus n'ecrit rien) : la saisie d'audience de l'ecran,
        // commune a la selection ; ce qui manque est rouge (champ de la saisie, ou ligne de la creance).
        var audience = ContestationsCreancesV2.Audience.Lire(geste);
        var preparees = new Dictionary<int, ContestationsCreancesV2.Prevu>();
        var erreursControle = new List<ChampEnErreur>();
        var avertissements = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            if (await CreancesPcV2.TransitoireAsync(geste, id, ct) is not { } lue || !(lue.Contestee || lue.DefautReponse)) continue;
            var (prevu, erreurs) = await ContestationsCreancesV2.PreparerAsync(geste, lue, audience, ct);
            erreursControle.AddRange(erreurs);
            if (prevu is not null) preparees[id] = prevu;
            avertissements.AddRange(await ContestationsCreancesV2.AvertissementsAsync(geste, lue, ct));
        }
        ContestationsCreancesV2.RegrouperDatesManquantes(erreursControle);
        if (erreursControle.Count > 0)
            return IssueGeste.Refuser($"Intégration impossible : {erreursControle.Count} point{(erreursControle.Count > 1 ? "s" : "")} à compléter, en rouge. Rien n'est intégré.",
                erreursControle.DistinctBy(e => (e.Champ, e.Id, e.Message)).ToList());
        // Les avertissements ne se posent qu'une fois les erreurs corrigees, et se confirment (OPE_CREANCES_BASE.ConfirmerAvertissements).
        if (avertissements.Count > 0 && !DemandeInscriptionV2.Coche(geste.Demande.Valeurs.GetValueOrDefault(ChampMalgreNd)?.Trim() ?? ""))
        {
            var confirmer = $"Corrigez la civilité, ou cochez « {ChampMalgreNd} » pour intégrer quand même.";
            return IssueGeste.Refuser($"{avertissements.Count} civilité{(avertissements.Count > 1 ? "s" : "")} « ND » : Infogreffe rejettera ces affaires. {confirmer} Rien n'est intégré.",
                [.. avertissements, new ChampEnErreur(ChampMalgreNd, confirmer)]);
        }

        var traces = new List<TraceGeste>();
        var integrees = new List<string>();
        var erreursEcrites = new List<string>();
        var sautees = new List<string>();
        var admises = new List<(CreancesPcV2.Transitoire T, CreancesPcV2.CreanceIntegree C)>();
        var instances = new List<ContestationsCreancesV2.Integree>();
        // Un lot par procedure et par nature (RIG v2 integre une procedure a la fois) : la convocation du debiteur part une fois par lot, avec sa premiere contestation
        // (EditionCreances.cs:1138-1157), et les articles de ses evenements font une seule facture.
        var lots = new Dictionary<(int Pc, bool Defaut), (CreancesPcV2.Pc Pc, List<ContestationsCreancesV2.Integree> Integrees, List<FacturationV2.ArticleDemande> Articles)>();
        // Les acteurs de la procedure, lus une fois pour le lot : un lot de 149 contestations les relisait 149 fois, avec leurs 184 creanciers (mesure du 24/12/2026 : 143 s).
        geste.ActeursDePc = [];
        // Dans l'ordre des identifiants, comme la V2 (OrderBy CRTRA_ID_CRTRA, IntegrationCreances.cs:107).
        foreach (var id in ids)
        {
            if (await CreancesPcV2.TransitoireAsync(geste, id, ct) is not { } t) { sautees.Add($"n° {id} (déjà intégrée ou absente)"); continue; }
            if (t.Contestee || t.DefautReponse)
            {
                if (!preparees.TryGetValue(id, out var prevu)) { sautees.Add($"n° {id} (non contrôlée)"); continue; }
                if (!lots.TryGetValue((prevu.Pc.Id, prevu.Defaut), out var lot)) lots[(prevu.Pc.Id, prevu.Defaut)] = lot = (prevu.Pc, [], []);
                var (integree, refus) = await ContestationsCreancesV2.EcrireAsync(geste, prevu, editionDuDebiteur: lot.Integrees.Count == 0, ct, lot.Articles);
                if (refus is not null) return refus;
                if (integree is null) continue;
                lot.Integrees.Add(integree);
                // _CloturerDemandes (OPE_CREANCES_BASE.cs:373-380) : la demande de la creance passe validee, comme l'admission.
                await geste.EcrireAsync("UPDATE rcs.Demande SET Etat = 'V' WHERE Id = @id", ct,
                    new SqlParameter("@id", integree.Demande.Id));
                await CreationV2.DaterValidationAsync(geste, integree.Demande.Id, ct);
                instances.Add(integree);
                traces.Add(integree.Trace);
                continue;
            }
            var nom = t.Nom.Length > 0 ? t.Nom : $"la créance transitoire n° {id}";
            var (creance, refusAdmission, natureErreur) = await CreancesPcV2.IntegrerAdmissionAsync(geste, t, ct);
            if (creance is not null)
            {
                geste.ActeursDePc = []; // la creance admise ajoute son creancier aux acteurs de la procedure
                // _CloturerDemandes (OPE_CREANCES_BASE.cs:373-380, apres SauveCreancesImportees : OPE_CREANCES_ADMISSION.cs:307-308) : la demande
                // de la creance passe validee ; sa ligne du rapport general reste ouverte. Mesure sur RIG_DEV le 03/12/2026 : demandes 7024785 et
                // 7024786, etat V, ligne sans heure de fin ni etat de sortie. « Ajouter une créance » (PROC_ADDCREANCE) ne le fait pas.
                await geste.EcrireAsync("UPDATE rcs.Demande SET Etat = 'V' WHERE Id = @id", ct,
                    new SqlParameter("@id", creance.Demande.Id));
                await CreationV2.DaterValidationAsync(geste, creance.Demande.Id, ct);
                integrees.Add($"{nom} (créance n° {creance.NumeroOrdre} de la PC {creance.NumPc})");
                admises.Add((t, creance));
                traces.Add(CreancesPcV2.Trace(t, creance));
            }
            else if (natureErreur is not null)
            {
                await geste.EcrireAsync("UPDATE pcol.CreanceRecue SET NatureErreur = @e WHERE Id = @id", ct,
                    new SqlParameter("@e", natureErreur), new SqlParameter("@id", id));
                erreursEcrites.Add($"{nom} : {natureErreur}");
                traces.Add(new TraceGeste("affaire", $"la créance transitoire n° {id} ({nom})", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Erreur = (string?)null }, new { Erreur = natureErreur }));
            }
            else sautees.Add($"{nom} : {refusAdmission}");
        }
        if (traces.Count == 0)
            return IssueGeste.Refuser("Aucune créance intégrée : " + string.Join(" ; ", sautees));
        // La demande de chaque lot, avec sa facture et la liste des contestations jointe a la convocation du debiteur (EditionCreances.cs:1172-1208).
        var lotsEcrits = new List<(ContestationsCreancesV2.Lot Lot, int Nombre)>();
        foreach (var ((_, defaut), lot) in lots)
        {
            var (ecrit, refusLot) = await ContestationsCreancesV2.EcrireLotAsync(geste, lot.Pc, defaut, lot.Integrees, lot.Articles, ct);
            if (refusLot is not null) return refusLot;
            lotsEcrits.Add((ecrit!, lot.Integrees.Count));
            traces.Add(new TraceGeste("demande", $"la demande {ecrit!.Demande.Numero} ({ecrit.Nom})", ecrit.Demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Pc = lot.Pc.Numero, Creances = lot.Integrees.Count, ecrit.Listes }));
        }
        // Les avis d'admission (EditionCreances, OPE_CREANCES_ADMISSION.cs:447-487) : une demande du processus par PC, ses avis et son bordereau
        // dans la file des editions (CreancesPcV2.AvisAsync). Les admissions seulement : la contestation n'a pas d'avis.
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
        // fix-ok: cause mesurée sur la capture capture-C-resultat-contestation.png (lue) : la bannière ne comptait que les admissions (« integrees »),
        // si bien qu'une contestation integree s'affichait « 0 créance intégrée » a cote de son instance. Les contestations et defauts
        // (instances) entrent maintenant dans le compte et dans la liste.
        var nbIntegrees = integrees.Count + instances.Count;
        var listeIntegrees = integrees.Concat(instances.Select(i => $"{i.Nom} ({i.Mode.ToLowerInvariant()})"));
        var message = $"{nbIntegrees} créance{(nbIntegrees > 1 ? "s" : "")} intégrée{(nbIntegrees > 1 ? "s" : "")} dans la base du greffe" +
                      (nbIntegrees > 0 ? " : " + string.Join(", ", listeIntegrees) : "") +
                      $" ; {erreursEcrites.Count} créance{(erreursEcrites.Count > 1 ? "s" : "")} en erreur" + (erreursEcrites.Count > 0 ? " : " + string.Join(", ", erreursEcrites) : "") + ".";
        // _ShowErrorsAfterIntegration (OPE_CREANCES_BASE.cs:341-357) : des creances en erreur -> ce bilan part aussi en courriel a la hotline
        // judiciaire (« Echec intégration INTCREA », Outils.SendMailJudHL) ; la V3 n'appelle aucun service exterieur : il est nomme, non envoye.
        // fix-ok: ajouts du lot 8, pas des correctifs -- cause lue le 03/12/2026 : l'en-tete nommait comme non faits l'import du fichier, ses
        // statistiques et ce courriel, absents de cet ecrivain (grep SendMailJudHL dans INTCREA : OPE_INTEGRER_INTEGCREANCE.cs:310, OPE_CREANCES_BASE.cs:356).
        if (erreursEcrites.Count > 0)
            message += " Courriel « Echec intégration INTCREA » à la hotline judiciaire (ce bilan) : non envoyé, la V3 n'appelle aucun service extérieur.";
        foreach (var a in avis)
            message += $" Avis d'admission de la PC {a.NumPc} : {a.Editions - 1} avis et le bordereau dans la file des éditions (demande {a.Demande.Numero}, « {a.Nom} »).";
        // La contestation et le defaut (lot 27) : l'instance, ses evenements, ses editions, sa facture, sa decision.
        foreach (var i in instances)
        {
            message += $" {i.Mode} de {i.Nom} : instance {i.NumRole}" + (i.NumRepertoire is { Length: > 0 } rep ? $" (répertoire {rep})" : "") +
                       $", évènements {string.Join(", ", i.Evenements)}, {i.Editions} édition{(i.Editions > 1 ? "s" : "")} dans la file des éditions" +
                       (i.DebiteurSansEdition ? " (la convocation du débiteur part avec la première contestation du lot)" : "") + $", {i.Facture}" +
                       (i.Decision is { } d ? $", décision {d}" : "") + ".";
            if (i.NonRepris.Count > 0) message += $" Non repris : {string.Join(" ; ", i.NonRepris)}.";
        }
        foreach (var (l, n) in lotsEcrits)
        {
            message += $" Demande du lot {l.Demande.Numero} (« {l.Nom} »){(l.Facture.Length > 0 ? " : " + l.Facture : "")}.";
            if (l.Listes > 0) message += $" Avec la liste des contestations jointe à la convocation du débiteur ({n} créance{(n > 1 ? "s" : "")}).";
            else if (l.SansListe is not null) message += $" Non posée : la liste des contestations jointe à la convocation du débiteur. {l.SansListe}";
        }
        if (sautees.Count > 0) message += " Non intégrées par la V3 : " + string.Join(" ; ", sautees);
        // Le tableau des editions apres la validation (ResultatGeste.Editions, EditionsV2.DuGesteAsync ; modele : EcrivainComptesAnnuels).
        return new IssueGeste.Fait(message, [.. traces], [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [.. avis.Select(a => a.Demande.Id), .. lotsEcrits.Select(l => l.Lot.Demande.Id), .. instances.Select(i => i.Demande.Id)], ct),
        };
    }
}

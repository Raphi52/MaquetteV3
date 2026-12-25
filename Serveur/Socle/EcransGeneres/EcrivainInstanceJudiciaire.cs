using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurInstanceJudiciaire;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Instance judiciaire » (PROC_MJUD) : ENREGISTRER une instance corrigee dans sa fiche. Mode d'emploi des ecrivains :
/// EcrivainEcran.cs ; la fiche et ce qui s'y modifie : LecteurInstanceJudiciaire.cs (InstanceLue.Modifiables). Plan
/// « RIG v3 100 % fonctionnel », lot 2, 26/11/2026.
///
/// SOURCE (ancien RIG) : PROC_MJUD n'a pas d'operation propre (proc_mjud.md:188) ; l'instance se corrige dans l'etape
/// « Instance » (Rig_Etape_Instance\INSTANCE\Saisie\ETP_INSTANCE\OPE_INSTANCE.cs), sauvee par Instance.Sauve.
///
/// CONTROLES DE RIG v2, dans l'ordre, avant toute ecriture (un refus n'ecrit rien) :
///   1. l'instance existe et est une instance de MJUD (sinon « Instance introuvable ») ;
///   2. elle n'est pas verrouillee par une autre demande : le message de RIG v2 « Instance bloquée (n°), demande "…" : … par … »
///      (VerrouDemandeV2 ; PROC_MJUD.cs:126-133 n'entre pas en saisie) -- sauf par SA demande MJUD en reclamation quand l'agent la reprend
///      dans l'etape « Réclamation ou refus » (EtapesMjudV2.DemandeReclameeAsync, lot 42) ;
///   3. chaque champ envoye se modifie sur CETTE instance (InstanceLue.Modifiables, d'apres OPE_INSTANCE.cs:1681-1746) ;
///   4. Saisine tribunal et Date de l'acte sont obligatoires (MetierObligatoire, OPE_INSTANCE.Designer.cs:168, :180) ;
///   5. VerifierDates (OPE_INSTANCE.cs:1325-1350), avec les valeurs saisies : « La date de l'acte doit être inférieure ou
///      égale à la date d'enrôlement » ; « La date de saisine du Tribunal doit être inférieure ou égale à la date
///      d'enrôlement » ; « La date de l'acte doit être inférieure ou égale à la date de saisine du Tribunal ». Pour une
///      assignation, la date de l'acte controlee est celle des defendeurs (InstanceLue.DateActeControlee).
///
/// CE QUI S'ECRIT (lot 16 du plan-0b5d53ce, 04/12/2026 : la demande, le declencheur, le nom et la facture etaient « non repris ») :
///   - v2.INSTANCE : les champs modifies et ce qu'Instance.Sauve y ajoute (SauvegardeInstanceV2.SauverAsync : date de mise a jour
///     Infogreffe, puis l'effet du declencheur T_INSTANCE_MAJ_TOP_EXPERIAN -- INSTN_TOP_EXPERIAN et AUDNC_TOP_DIFFUSION des audiences a 0 --,
///     numero source, MAJNomInstance pour un nom courant vide ou « aucune partie ») ;
///   - LA DEMANDE MJUD que RIG v2 cree et valide a chaque modification (Instance.Lock, PROC_MJUD.cs:125-133 : indicatif = le role, numeros =
///     « role repertoire ») : etat V, l'affaire de l'instance, le nom DES PARTIES (Instance.NomDemande, donne par ETP_INFO_DEMANDE.cs:42 et
///     :61 ; pas le nom courant : RIG_DEV, 6 638 contre 11 sur une instance a PC), dossiers 2J puis 2P (sa PC) ou 2R, date de validation,
///     arrivee AUT, categorie et ligne du rapport general (SauvegardeInstanceV2.DemandeInstanceAsync) -- RIG_DEV : 15 964 demandes MJUD
///     validees depuis 2025, toutes avec 2J, arrivee et categorie (D2633000157 sur 2022J00002) ;
///   - LA FACTURE, quand l'etape « Facturation » est remplie : RIG v2 ne l'ouvre que lance avec « Facturer=1 » (une surveillance,
///     ULT_1BTMJUD.cs:40 ; un depot de comptes, PROC_DCA.cs:2087), mode « Facturer » impose (PROC_MJUD.cs:66-85) -- RIG_DEV : 2 305 demandes
///     MJUD validees depuis 2025 ont une facture. Les articles saisis (MJUD n'en calcule aucun), tarifes a la saisine (Instance.
///     DateReferenceFacturation, Instance.cs:408-415), au client saisi ou tire des parties (FacturationV2.ClientInstanceAsync), l'encaissement ;
///     references = le role (OPE_FACTU_GESTCOM.cs:1048-1055) ; FacturationV2.PreparerAsync AVANT toute ecriture (son champ en rouge),
///     EcrireAsync apres la demande. LA FORME DE RIG_DEV (lot 5 du plan-2e5c5f29, 22/12/2026 : les 2 260 factures des MJUD validees depuis
///     2025, tous types de role) : la facture SANS commentaire ni « a l'attention de » (NULL, 2 260/2 260) ; « role nom courant »
///     (Instance.CommentaireFacturation, :380-387) sur le PREMIER ARTICLE ; l'edition « Facture » FACT_3_IMP (24/24 hors JROP), la meme que le
///     geste par lot des ordonnances (FacturationV2.EditionFactureInstanceAsync).
///   - LA NOTE SUR L'INSTANCE (etape ETP_NOTE_INSTANCE, PROC_MJUD.Designer.cs:29, :81-88 ; Rig_Etape_Instance\INSTANCE\Saisie\
///     ETP_NOTE_INSTANCE) : une note ajoutee, modifiee ou supprimee dans v2.NOTE_PROCEDURE (Instance.Sauve, Instance.cs:4063-4070), voir
///     PreparerNoteAsync et EcrireNoteAsync (lot 16 du plan-0b5d53ce, 04/12/2026) ;
///   - LA REPONSE DU DEFENDEUR (etape ETP_REPONSE_DEFENDEUR, PROC_MJUD.Designer.cs:33, :128-134) : une reponse ajoutee, modifiee ou
///     supprimee dans v2.REPONSE_DEFENDEUR (Instance.cs:4091-4098), son code dans CODE_REPONSE, voir PreparerReponseAsync et
///     EcrireReponseAsync (meme lot) ;
///   - LES SIX SOUS-LISTES DE L'INSTANCE (lot 42 du plan-0b5d53ce, 09-10/12/2026 : le « MJUD complet » des lots 16 et 30) : parties
///     (demandeurs, defendeurs, intervenants : leurs zones d'OPE_PARTIE, avocats postulant et plaidant, adresse, partie repertoriee et
///     repertorier, naissance, aide juridictionnelle, assistants), appels d'affaire (heure d'appel, commentaire), decision judiciaire (juge,
///     greffier, relance des editions, voie de recours et ses controles CNG) et son edition, chef de demande, calendrier de procedure,
///     evenements survenus et futurs (auteur, texte) et leurs editions -- controles, ecritures et sources : EtapesInstanceV2.cs (en-tete),
///     ecrites apres l'instance comme les sous-listes d'Instance.Sauve (Instance.cs:3995-4084), editions rattachees a la demande MJUD ;
///   - LE COFFRE-FORT (ETP_COFFRE_FORT, PROC_MJUD.cs:267-274) : la liste de ses depots, en lecture comme OPE_COFFRE_FORT
///     (EtapesInstanceV2.CoffreFortAsync) ; RIG v2 n'y ecrit rien ;
///   - LE COURRIER DIVERS (ETP_COURRIER_RECLAMATION, PROC_MJUD.Designer.cs:28, :72-79 ; lot 42, 10/12/2026) : un modele de
///     COURRIER_JUDICIAIRE de l'instance (ou de sa PC, de sa prevention) et son destinataire, edite sur la demande MJUD (EtapesMjudV2.cs) ;
///   - LA RECLAMATION (ETP_RECLAM_REFUS, PROC_MJUD.Designer.cs:30, :90-99 ; lot 42) : « Réclamer » seulement (RIG v2 n'offre pas
///     « Refuser » sur une instance existante, ETP_RECLAM_REFUS.cs:104-108) ; la demande MJUD a l'etat N, l'evenement attendu JURECLAM, son
///     detail et son motif, la lettre MJUD_RECL (MJUD_RECL_LRAR et JLRAR en recommande) au postulant du demandeur ; rien d'autre (une
///     etape n'est traitee qu'a la validation, Etape.Moteur.cs:665-672). La demande reclamee se REPREND sur cet ecran : valider exige la
///     date de reception (les motifs passent survenus, la demande V), reclamer a nouveau ajoute un detail et une lettre (EtapesMjudV2.cs).
///   - LE TRIBUNAL DIGITAL (ETP_TRIBUNAL_DIGITAL, le mode MJUD_TRIDIG : PROC_MJUD.cs:55-60, :92-102 ; lot 60 du plan-0b5d53ce, 14-15/12/2026) :
///     l'opposition a injonction de payer que le flux EDI du Tribunal digital pose (DEMAT_TRIBUNAL_DIGITAL_CREFO TD_OPP_INJ_PAYER et sa demande
///     MJUD_TRIDIG, FluxGeneriqueJud.cs:191-193), designee par le numero de sa demande (la fiche lit celles de l'instance), acceptee ou
///     refusee comme OPE_TRIBUNAL_DIGITAL (DoVerifier :1107-1216, ValidationSauver :1251-1279) : la formalite traitee (etat demat 2, etat et
///     date de traitement, type et motif du rejet, l'instance) que le flux de RIG v2 relit pour repondre au tribunal ; la demande V (nom des
///     parties + son nom) ou O (« - REJET - Num Dossier : … ») ; acceptee, l'opposition attendue de l'IP survenue a l'arrivee de la
///     formalite (ETP_TRIBUNAL_DIGITAL.cs:89-117) et les autres etapes enregistrees sur cette demande -- EtapesMjudV2.cs, partie 3 ;
///   - LA PIECE SCANNEE D'UNE DECISION NEUVE (OPE_SCAN, « Import. » : un document oceriser de la base ; lot 60) : posee pour l'archivage
///     differe comme RIG v2 (VIDIGED_INDEX_TMP_OCR, son PDF en GED, son edition) -- EtapesInstanceV2.PieceDecisionAsync ;
///   - LES ARTICLES DE FACTURE D'UN EVENEMENT RENDU SURVENU (OPE_EVENEMENT.DoGenererLesArticles, :1780-1793 ; lot 60) : CEP_ARTICLE « I »
///     du code (FacturationV2.ArticlesEvenementAsync), proposes a la facture de la demande, qu'ils ouvrent comme RIG v2 (:879-896).
/// Trace : famille « affaire », « a modifie », avant et apres ; la note et la reponse (« a cree », « a modifie », « a supprime ») ; chaque
/// partie, appel, decision, voie de recours, chef de demande, calendrier et evenement ; le repertorie cree ; la demande ;
/// la facture ; le courrier ; la reclamation, sa lettre et son imprime JLRAR.
///
/// NON REPRIS (nommes, repetes dans le message du geste : NonRepris) -- des 23 etapes de PROC_MJUD (PROC_MJUD.Designer.cs:26-48), il ne reste
/// que deux colonnes du coffre-fort, hors de la base V3, signalees au chef du plan (lots 42 et 60) : la preuve de depot, que RIG v2 telecharge
/// a la demande par le service web Infogreffe (CoffreFortExtensions.GetSuiviDepot, :25-52 : aucune file, aucune table ne la garde), et la date
/// d'envoi, lue dans la base EDI du greffe (DematCFEC.DateEnvoieInfoGreffe, DematCFEC.cs:54-71 : FICHIER_SORTANT).
/// Et, pour toutes les factures de la V3 (socle FacturationV2, son en-tete) : le client de l'affaire et le dernier client facture que
/// PositionnerCombo propose avant les parties (OPE_FACTU_GESTCOM.cs:700-719), les references, « a l'attention de » et courriel saisis.
/// SANS OBJET ICI : la correction du code affaire, de la nature et de l'acte -- RIG v2 les grise sur une instance existante
/// (MAJControleSuivantLesCas, OPE_INSTANCE.cs:1683-1687) ; c'est PROC_XAFF qui les corrige (EcrivainNouvelleInstance, lot 16).
/// CHAMPS ROUGES (lot 16 du plan-0b5d53ce) : chaque date fautive est nommee (IssueGeste.Champ), le message de RIG v2 inchange ; pour la
/// note et la reponse : le n° inconnu ou manquant, la date illisible, l'origine trop longue, la note vide, le code non propose, les
/// arguments manquants ou trop longs.
/// </summary>
internal sealed class EcrivainInstanceJudiciaire : IEcrivainEcran
{
    /// <summary>Le nom de l'ecran au journal des gestes (le titre du descripteur) : le lecteur le relit pour l'etat « Modifiée ».</summary>
    internal const string NomEcran = "Instance judiciaire";

    public string Procedure => "PROC_MJUD";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Les champs ecrits, leur colonne de v2.INSTANCE.</summary>
    private static readonly (string Champ, string Colonne)[] Colonnes =
    [
        (ChampDateActe, "INSTN_DATE_ACTE"), (ChampSaisine, "INSTN_DATE_SAISINE_GREFFE"),
        (ChampIpEuropeenne, "INSTN_IP_EUROPEENNE"), (ChampNote, "INSTN_NOTE_AUDIENCE"),
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. L'instance, verrouillee en ecriture jusqu'a la fin de la transaction.
        if (geste.Demande.Ids is not [var idFiche] || !DeLaProcedure(idFiche, out var n, out var parProcedure)
            || await LireInstanceAsync(geste.Base, geste.Transaction, n, ct) is not { } i)
            return IssueGeste.Refuser($"Instance introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");
        var id = n.ToString(CultureInfo.InvariantCulture);
        // 1 bis. Ouverte depuis sa procedure (PROC_MPC.cs:140-151 : MPC sur une instance) : la demande sera celle de la procedure, qui se verrouille aussi.
        var procedure = parProcedure ? await ProcedureDeLInstanceAsync(geste, n, ct) : null;
        if (parProcedure && procedure is null)
            return IssueGeste.Refuser($"L'instance {i.Role} n'est plus liée à une procédure collective ni à une prévention : rouvrez-la par « Modifier une instance ».");
        if (procedure is { } deLaPc && await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, deLaPc.Pc ? "Procédure collective" : "Prévention",
                deLaPc.Pc ? LecteurProceduresCollectives.SequenceurPc : LecteurProceduresCollectives.SequenceurPrevention, deLaPc.Id.ToString(CultureInfo.InvariantCulture), ct) is { } verrouProcedure)
            return IssueGeste.Refuser(verrouProcedure);
        var codeProcessus = procedure is null ? CodeProcessus : procedure.Pc ? EcrivainProceduresCollectives.CodeProcessus : EcrivainProceduresCollectives.CodeProcessusPrevention;

        var mjud = (await EtapesMjudV2.InstanceAsync(geste.Base, geste.Transaction, n, ct))!;

        // 2. Le verrou de RIG v2, relu dans la transaction. Sa demande MJUD reclamee se reprend par l'etape « Réclamation ou refus » (lot 42 :
        // RIG v2 la rouvre depuis la liste des demandes) ; sans saisie dans cette etape, l'instance reste bloquee, au message de RIG v2.
        var reprise = default(EtapesMjudV2.DemandeReclamee);
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", VerrouDemandeV2.SequenceurInstance, id, ct) is { } verrou)
        {
            reprise = await EtapesMjudV2.DemandeReclameeAsync(geste.Base, geste.Transaction, n, ct);
            if (reprise is null || !geste.Demande.Valeurs.Keys.Any(EtapesMjudV2.SaisiesReclamation.Contains)) return IssueGeste.Refuser(verrou);
        }

        // 3. Ce que l'ecran envoie : des champs de la section Instance que CETTE instance laisse modifier.
        var modifiables = i.Modifiables;
        var saisis = new Dictionary<string, string>(StringComparer.Ordinal);
        // L'etape « Facturation » (lot 16 du plan-0b5d53ce) : remplie, elle facture ; vide, rien.
        var clesFacturation = ChampsFacturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)).ToHashSet(StringComparer.Ordinal);
        var facturer = false;
        // Les etapes « Note sur l'instance » et « Réponse du défendeur » (lot 16 du plan-0b5d53ce) : une note, une reponse.
        var note = new Dictionary<string, string>(StringComparer.Ordinal);
        var reponse = new Dictionary<string, string>(StringComparer.Ordinal);
        // Les six sous-listes de l'instance (lot 42 du plan-0b5d53ce : EtapesInstanceV2) : parties, appels, decision, chef de demande,
        // calendrier, evenements.
        var etapes = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        // Le courrier divers et la reclamation (lot 42 du plan-0b5d53ce : EtapesMjudV2), lus par leurs controles.
        var courrierSaisi = false;
        foreach (var (cle, valeur) in geste.Demande.Valeurs)
        {
            if (clesFacturation.Contains(cle)) { facturer |= valeur.Trim().Length > 0; continue; }
            if (CourrierJudiciairePcV2.Saisies.Contains(cle) || cle == PiecesAffaireV2.Clef) { courrierSaisi |= valeur.Trim().Length > 0; continue; }
            if (EtapesMjudV2.SaisiesReclamation.Contains(cle) || EtapesMjudV2.SaisiesTribunalDigital.Contains(cle)) continue;
            if (EtapesInstanceV2.Reconnaitre(cle) is { } etape)
            {
                if (!etapes.TryGetValue(etape.Section, out var champsEtape)) etapes[etape.Section] = champsEtape = new(StringComparer.Ordinal);
                champsEtape[etape.Champ] = valeur.Trim();
                continue;
            }
            if (Libelle(cle, SectionNote) is { } champNote && ChampsNote.Contains(champNote)) { note[champNote] = valeur.Trim(); continue; }
            if (Libelle(cle, SectionReponse) is { } champReponse && ChampsReponse.Contains(champReponse)) { reponse[champReponse] = valeur.Trim(); continue; }
            var libelle = cle.StartsWith(GesteEcran.Cle(SectionInstance, ""), StringComparison.Ordinal) ? cle[GesteEcran.Cle(SectionInstance, "").Length..] : null;
            if (libelle is null || !modifiables.Contains(libelle))
                return IssueGeste.Refuser($"« {cle} » ne se modifie pas sur l'instance {i.Role} dans RIG v2.");
            saisis[libelle] = valeur.Trim();
        }

        // 3 bis. La decision de l'etape « Réclamation ou refus » (lot 42) : « Réclamer » n'enregistre que la demande reclamee, son motif et sa
        // lettre -- une etape n'est traitee qu'a la validation (Etape.Moteur.cs:665-672) : d'autres saisies avec elle sont refusees.
        var erreursDecision = new List<ChampEnErreur>();
        var decision = EtapesMjudV2.Decision(geste, reprise, erreursDecision);
        if (erreursDecision.Count > 0) return IssueGeste.Refuser([.. erreursDecision]);
        // 3 ter. L'opposition recue du tribunal digital (lot 60 : le mode MJUD_TRIDIG, EtapesMjudV2.PreparerTribunalAsync), controlee.
        var (tribunal, erreursTribunal) = await EtapesMjudV2.PreparerTribunalAsync(geste, mjud, ct);
        if (erreursTribunal.Count > 0) return IssueGeste.Refuser([.. erreursTribunal]);
        var autresSaisies = saisis.Count > 0 || facturer || note.Count > 0 || reponse.Count > 0 || etapes.Count > 0 || courrierSaisi;
        if (tribunal is not null && (decision.Reclamer || reprise is not null))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapesMjudV2.EtapeTribunalDigital, EtapesMjudV2.ChampDemandeTribunalDigital,
                "La formalité du tribunal digital se traite par sa propre demande : RIG v2 ne l'ouvre pas avec une demande en réclamation."));
        if (tribunal is { Refus: true })
        {
            // Un refus : les autres etapes sont masquees et l'instance n'est pas sauvee (OPE_TRIBUNAL_DIGITAL.cs:646-664, :1239-1245).
            if (autresSaisies)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapesMjudV2.EtapeTribunalDigital, EtapesMjudV2.ChampReponseTribunal,
                    "Un refus au tribunal digital n'enregistre que la demande et la formalité : RIG v2 masque les autres étapes. Videz-les, ou acceptez."));
            var (refusee, refusEcriture, tracesRefus) = await EtapesMjudV2.EcrireTribunalAsync(geste, mjud, tribunal, ct);
            if (refusee is null) return IssueGeste.Refuser(refusEcriture!);
            return IssueGeste.Ecrit($"Instance {i.Role} : {EtapesMjudV2.Precision(tribunal)} ; demande {refusee.Numero} close sans suite (O). {NonRepris}",
                [id], [.. tracesRefus]);
        }
        if (decision.Reclamer)
        {
            if (autresSaisies)
                return IssueGeste.Refuser(IssueGeste.Champ(ReclamationRefusV2.Etape, ReclamationRefusV2.ChampDecision,
                    "Une réclamation n'enregistre que la demande, son motif et sa lettre : RIG v2 n'enregistre pas les autres étapes d'une demande " +
                    "réclamée (Etape.Moteur.cs:665-672). Videz-les, ou enregistrez-les sans réclamer."));
            return await ReclamerAsync(geste, i.Role, mjud, reprise, decision.Reception, ct);
        }

        // 4. Les valeurs saisies, lues ; les obligatoires.
        DateTime? dateActe = i.DateActe, saisine = i.Saisine;
        // Chaque champ fautif en rouge, sur la fiche (lot 16 du plan-0b5d53ce).
        var illisibles = new List<ChampEnErreur>();
        foreach (var (champ, valeur) in saisis.Where(s => s.Key is ChampDateActe or ChampSaisine))
        {
            if (valeur.Length == 0) { illisibles.Add(IssueGeste.Champ(SectionInstance, champ, $"« {champ} » est obligatoire.")); continue; }
            if (!DateTime.TryParseExact(valeur, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            {
                illisibles.Add(IssueGeste.Champ(SectionInstance, champ, $"« {champ} » : date illisible ({valeur})."));
                continue;
            }
            if (champ == ChampDateActe) dateActe = d; else saisine = d;
        }
        if (illisibles.Count > 0) return IssueGeste.Refuser([.. illisibles]);

        // 5. VerifierDates (OPE_INSTANCE.cs:1325-1350), sur les valeurs saisies.
        var controlee = i.DateActeControlee(dateActe);
        // Le message de RIG v2 tel quel ; chaque date saisissable en cause en rouge (la date de l'acte d'une assignation est celle des
        // defendeurs, qui ne se saisit pas sur cette fiche : son message reste sans champ).
        var erreurs = new List<(string? Champ, string Message)>();
        var champActe = i.Assignation ? null : ChampDateActe;
        if (controlee > i.Enrolement) erreurs.Add((champActe, "La date de l'acte doit être inférieure ou égale à la date d'enrôlement"));
        if (saisine > i.Enrolement) erreurs.Add((ChampSaisine, "La date de saisine du Tribunal doit être inférieure ou égale à la date d'enrôlement"));
        // L'acte apres la saisine : la date saisie des deux (celle de l'acte d'abord) ; pour une assignation, la saisine.
        if (saisine is not null && controlee > saisine)
            erreurs.Add((champActe is not null && saisis.ContainsKey(ChampDateActe) ? ChampDateActe : ChampSaisine,
                         "La date de l'acte doit être inférieure ou égale à la date de saisine du Tribunal"));
        if (erreurs.Count > 0)
            return IssueGeste.Refuser(string.Join(". ", erreurs.Select(e => e.Message)) + ".",
                [.. erreurs.Where(e => e.Champ is not null).Select(e => IssueGeste.Champ(SectionInstance, e.Champ!, e.Message + "."))]);

        // Ce qui change vraiment (une valeur egale a celle de la base ne s'ecrit pas).
        var avant = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ChampDateActe] = FormeLigne.DateFiche(i.DateActe), [ChampSaisine] = FormeLigne.DateFiche(i.Saisine),
            [ChampIpEuropeenne] = FormeLigne.Case(i.IpEuropeenne), [ChampNote] = i.Note ?? "",
        };
        var changes = saisis.Where(s => avant[s.Key] != s.Value).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);

        // 5 bis. La note et la reponse du defendeur, controlees avant toute ecriture ; chaque champ fautif en rouge.
        var erreursSaisie = new List<ChampEnErreur>();
        var notePrevue = note.Count > 0 ? await PreparerNoteAsync(geste, n, i.Role, note, erreursSaisie, ct) : null;
        var reponsePrevue = reponse.Count > 0 ? await PreparerReponseAsync(geste, n, i.Role, reponse, erreursSaisie, ct) : null;
        var cible = new EtapesInstanceV2.Cible(n, i.Role, i.TypeInstance, i.CodeAffaireBrut, Xaff: false);
        var planEtapes = await EtapesInstanceV2.PreparerAsync(geste, cible, etapes, erreursSaisie, ct);
        if (erreursSaisie.Count > 0) return IssueGeste.Refuser([.. erreursSaisie]);
        if (tribunal is not null) EtapesMjudV2.OppositionSurvenue(planEtapes, mjud, tribunal);
        // 5 ter. Les articles de facture des evenements que le geste rend survenus (lot 60 du plan-0b5d53ce) : OPE_EVENEMENT les genere
        // (DoGenererLesArticles, OPE_EVENEMENT.cs:1780-1793 : EvenementProcedure.CreateArticles, sans date) et allume la facture du processus
        // (RefreshProcessusFacturation_FromArticlesReels, :879-896 : MetierFacture = vrai des qu'il y a des articles, hors MJUDS) ; le premier
        // porte le commentaire de facturation de l'instance (CreateArticles :2495-2497 ; Instance.CommentaireFacturation, Instance.cs:380-387).
        var commentaireFacturation = FacturationV2.CommentaireInstance(i.Role, i.NomCourant);
        var articlesEvenements = new List<FacturationV2.ArticleDemande>();
        foreach (var codeEve in planEtapes.SurvenusFactures)
        {
            var (articles, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, n, codeEve, null, commentaireFacturation, ct);
            if (articles is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapesInstanceV2.SectionEvenements, EtapesInstanceV2.ChampCodeEvenement, refusArticles!));
            articlesEvenements.AddRange(articlesEvenements.Count == 0 ? articles : articles.Select(a => a with { Commentaire = null }));
        }
        // « Rien à facturer » (OPE_FACTU_JUD, le choix de l'agent) : l'evenement s'enregistre sans son article (RIG_DEV : COOJC, article 807).
        var rienAFacturer = CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampModeFacturation) == FacturationV2.ModeRien;
        if (rienAFacturer && CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0)
            return FacturationV2.Erreur(FacturationV2.ChampModeFacturation, "« Rien à facturer » avec des articles saisis : videz les articles, ou choisissez « Facturer » ou « Tarifer ».");
        facturer = !rienAFacturer && (facturer || articlesEvenements.Count > 0);
        // Le courrier divers (lot 42), controle avant toute ecriture (son champ en rouge).
        var courriers = new List<CourrierJudiciairePcV2.CourrierPrevu>();
        foreach (var ligne in CourrierJudiciairePcV2.Lignes(geste))
        {
            var (courrier, refusCourrier) = await EtapesMjudV2.PreparerCourrierAsync(geste, mjud, ct, ligne);
            if (refusCourrier is not null) return refusCourrier;
            if (courrier is not null) courriers.Add(courrier);
        }
        // Les pieces deja archivees de l'affaire, a envoyer avec la modification (PiecesAffaireV2.cs).
        var (pieces, refusPieces) = await PiecesAffaireV2.PreparerAsync(geste, await PiecesAffaireV2.DeLInstanceAsync(geste.Base, geste.Transaction, n, ct),
            () => EditionsEvenementV2.ListeAsync(geste, new EditionsEvenementV2.Instance(n, i.Role, null, null, null, null), new EditionsEvenementV2.Acteurs(true), ct), $"de l'instance {i.Role}", ct);
        if (pieces is null) return refusPieces!;
        // Les evenements de la PROCEDURE, dans la meme demande (AutresEvenementsPcV2) : seulement quand l'instance est ouverte depuis elle.
        var saisieProcedure = (geste.Valeur(EtapesInstanceV2.SectionEvenements, AutresEvenementsPcV2.ChampDeLInstance) ?? "").Trim();
        string TexteEvenement(string champ) => (geste.Valeur(EtapesInstanceV2.SectionEvenements, champ) ?? "").Trim();
        if (saisieProcedure.Length == 0 && new[] { MentionsOfficeV2.ChampTexte, DepotsPcV2.ChampJournal, DepotsPcV2.ChampTexteJal }.FirstOrDefault(c => TexteEvenement(c).Length > 0) is { } sansObjet)
            return IssueGeste.Refuser($"« {sansObjet} » accompagne un évènement de la procédure : saisissez-le dans « {AutresEvenementsPcV2.ChampDeLInstance} », ou videz ce texte.",
                [IssueGeste.Champ(EtapesInstanceV2.SectionEvenements, sansObjet, $"saisissez d'abord l'évènement dans « {AutresEvenementsPcV2.ChampDeLInstance} ».")]);
        if (saisieProcedure.Length > 0 && procedure is null)
            return IssueGeste.Refuser($"« {AutresEvenementsPcV2.ChampDeLInstance} » : ouvrez l'instance depuis sa procédure (« Instances liées ») pour y ajouter un évènement de la procédure.",
                [IssueGeste.Champ(EtapesInstanceV2.SectionEvenements, AutresEvenementsPcV2.ChampDeLInstance, "ouvrez l'instance depuis sa procédure.")]);
        var pcDeTravail = procedure is null ? null : new DepotsPcV2.Pc(procedure.Id, procedure.Numero, procedure.Nom, procedure.AuForfait, procedure.IdClient);
        List<AutresEvenementsPcV2.Prevu> evenementsProcedure = [];
        if (pcDeTravail is not null && saisieProcedure.Length > 0)
        {
            // La liste de la procedure et celle de l'instance de travail (DestinatairesEditionsLot2.cs:1912-1925).
            var (prevus, refusEvenements) = await AutresEvenementsPcV2.PreparerAsync(geste, EtapesInstanceV2.SectionEvenements, AutresEvenementsPcV2.ChampDeLInstance, pcDeTravail, !procedure!.Pc, saisieProcedure,
                async () => [.. procedure.Pc ? await EditionsEvenementV2.ListePcAsync(geste, procedure.Id, ct) : await EditionsEvenementV2.ListePreventionAsync(geste, procedure.Id, ct),
                             .. (await EditionsEvenementV2.ListeAsync(geste, new EditionsEvenementV2.Instance(n, i.Role, null, null, null, null), new EditionsEvenementV2.Acteurs(true), ct)).Where(d => d.Code.StartsWith("PART_", StringComparison.Ordinal))],
                $"de {procedure.EnMots}", ct, TexteEvenement(MentionsOfficeV2.ChampTexte), TexteEvenement(DepotsPcV2.ChampJournal), TexteEvenement(DepotsPcV2.ChampTexteJal));
            if (prevus is null) return refusEvenements!;
            evenementsProcedure = prevus;
        }
        if (changes.Count == 0 && !facturer && evenementsProcedure.Count == 0 && notePrevue is null && reponsePrevue is null && planEtapes.Vide && courriers.Count == 0 && pieces.Count == 0 && reprise is null
            && tribunal is null)
            return IssueGeste.Refuser($"Aucun champ n'est modifié : l'instance {i.Role} garde ses valeurs.");

        // 6. La facture, preparee et controlee AVANT toute ecriture (FacturationV2.PreparerAsync : articles saisis -- MJUD n'en calcule
        // aucun --, client, encaissement ; son champ en rouge). Le client propose : celui des parties (PositionnerCombo, OPE_FACTU_GESTCOM.cs:
        // 721-730 : FacturationV2.ClientInstanceAsync, sans rien ecrire ici) ; la date de reference : la saisine (Instance.
        // DateReferenceFacturation, Instance.cs:408-415), celle saisie dans ce geste s'il y en a une.
        FacturationV2.Preparation? preparation = null;
        if (facturer)
        {
            if (articlesEvenements.Count == 0 && CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
                return FacturationV2.Erreur(FacturationV2.ChampArticles,
                    "une instance ne calcule d'articles que pour un événement survenu qui en porte : saisissez ceux à facturer, un par ligne (« code » ou « code x quantité »).");
            var propose = (await FacturationV2.ClientInstanceAsync(geste, n, ct, recopier: false)).Client;
            // Ouverte depuis sa procedure, c'est le compte de la procedure que RIG v2 propose (PROC_MPC.cs:474-478).
            var (prep, refusFacture) = await FacturationV2.PreparerAsync(geste, null, codeProcessus, articlesEvenements, saisine ?? geste.Maintenant.Date,
                                                                         inpi: false, ct, clientPropose: procedure?.IdClient is null ? propose : null, clientParDefaut: procedure?.IdClient);
            if (prep is null) return refusFacture!;
            preparation = prep;
        }
        // Le mode de facturation (ULTGroupRadioModeFactu ; reglages MJUD_ ou MPC_TYPE_FACTURATION_CLIENT_EN_COMPTE et _DIVERS, OPE_FACTU_JUD.cs:356-385) : « Facturer », ou « Tarifer » -- les
        // articles restent sur l'affaire, sans facture, et la facture finale les reprend. Vide : le reglage « T » tarife, tout autre facture les articles saisis.
        var modeSaisi = CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampModeFacturation);
        if (modeSaisi.Length > 0 && modeSaisi is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer or FacturationV2.ModeRien))
            return FacturationV2.Erreur(FacturationV2.ChampModeFacturation, $"« {modeSaisi} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} », « {FacturationV2.ModeTarifer} » ou « {FacturationV2.ModeRien} ».");
        var tarifer = preparation is not null && (modeSaisi.Length > 0 ? modeSaisi == FacturationV2.ModeTarifer
            : await CreationPcV2.ParametreAsync(geste, $"{codeProcessus}_TYPE_FACTURATION_CLIENT_{(preparation.Client.Type == "C" ? "EN_COMPTE" : "DIVERS")}", ct) == "T");
        var impressionSaisie = CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampImpressionFacture);
        if (impressionSaisie.Length > 0 && impressionSaisie is not (FacturationV2.ImprimerFacture or FacturationV2.NePasImprimerFacture))
            return FacturationV2.Erreur(FacturationV2.ChampImpressionFacture, $"« {FacturationV2.ImprimerFacture} » ou « {FacturationV2.NePasImprimerFacture} ».");
        if (tarifer && impressionSaisie.Length > 0)
            return FacturationV2.Erreur(FacturationV2.ChampImpressionFacture, "des articles tarifés n'ont pas encore de facture à imprimer : videz ce champ, ou choisissez « Facturer ».");

        // Ecriture, comme Instance.Sauve (SauvegardeInstanceV2).
        var affectations = new List<string>();
        var parametres = new List<SqlParameter>();
        foreach (var (champ, colonne) in Colonnes.Where(c => changes.ContainsKey(c.Champ)))
        {
            affectations.Add($"{colonne} = @{colonne}");
            object valeur = champ switch
            {
                ChampDateActe or ChampSaisine => DateTime.ParseExact(changes[champ], "yyyy-MM-dd", CultureInfo.InvariantCulture),
                ChampIpEuropeenne => changes[champ] == "oui",
                _ => changes[champ].Length == 0 ? DBNull.Value : changes[champ],
            };
            parametres.Add(new SqlParameter($"@{colonne}", valeur));
        }
        var sauvegarde = await SauvegardeInstanceV2.SauverAsync(geste, n, affectations, parametres, ct);
        // Puis ses sous-listes, comme Instance.Sauve : les notes (Instance.cs:4063-4070), les reponses du defendeur (:4091-4098).
        var ecritesSousListes = new List<(string Precision, TraceGeste Trace)>();
        if (notePrevue is not null) ecritesSousListes.Add(await EcrireNoteAsync(geste, n, i.Role, notePrevue, ct));
        if (reponsePrevue is not null) ecritesSousListes.Add(await EcrireReponseAsync(geste, n, i.Role, reponsePrevue, ct));
        // Les sous-listes d'Instance.Sauve (parties, decisions, calendrier, appels, evenements, chefs de demande : Instance.cs:3995-4084).
        var ecritesEtapes = await EtapesInstanceV2.EcrireAsync(geste, cible, planEtapes, ct);

        // La demande MJUD validee (PROC_MJUD.cs:125-133 : Instance.Lock, numero indicatif = role, numeros = role et repertoire).
        // La demande reclamee reprise (lot 42) : validee, la date de reception sur son dernier detail, ses motifs survenus.
        // L'opposition du tribunal digital acceptee (lot 60) : la demande du processus est la MJUD_TRIDIG que le flux a posee, validee et
        // nommee par OPE_TRIDIG ValidationSauver (:1258-1271), sa formalite traitee ; editions, courrier et facture vont a elle.
        var tracesTribunal = new List<TraceGeste>();
        SauvegardeInstanceV2.DemandeValidee? demande;
        string? refusDemande;
        if (tribunal is not null)
            (demande, refusDemande, tracesTribunal) = await EtapesMjudV2.EcrireTribunalAsync(geste, mjud, tribunal, ct);
        else
            (demande, refusDemande) = reprise is not null
                ? await EtapesMjudV2.ValiderRepriseAsync(geste, reprise, decision.Reception!.Value, ct)
                : await SauvegardeInstanceV2.DemandeInstanceAsync(geste, codeProcessus, n, numerosAvecProcedure: procedure is not null,
                    SauvegardeInstanceV2.NomDemande.Parties, ct); // MJUD : le nom des parties (ETP_INFO_DEMANDE.cs:42, :61), pas le nom courant
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        // RIG v2 enregistre aussi la procedure (MPC charge ses etapes et la sauve) : son etat, son type et ses mots directeurs sont recalcules.
        if (procedure is { } sauvee && reprise is null && tribunal is null)
        {
            if (sauvee.Pc)
            {
                // « role repertoire » puis le numero de la procedure DEUX fois : Instance.Demande_LesNumeros le porte deja, PROC_MPC.cs:140-143 l'ajoute encore (RIG_DEV, toutes les demandes MPC d'une instance).
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = LEFT(DMND_LES_NUMEROS + ' ' + @n, 128) WHERE DMND_ID_DMND = @d", ct,
                    new SqlParameter("@n", sauvee.Numero), new SqlParameter("@d", demande.Id));
                await EcrivainProceduresCollectives.RecalculerAsync(geste, sauvee, ct);
                await MotsDirecteursV2.GenererPcAsync(geste, sauvee.Id, ct);
            }
            else await MotsDirecteursV2.GenererPreventionAsync(geste, sauvee.Id, ct);
        }

        var traces = new List<TraceGeste>();
        if (changes.Count > 0)
            traces.Add(new("affaire", $"l'instance {i.Role}", id, "a modifie", changes.Keys.ToDictionary(c => c, c => avant[c]), changes));
        traces.AddRange(ecritesSousListes.Select(e => e.Trace));
        traces.AddRange(ecritesEtapes.Traces);
        // Les editions des decisions neuves et des evenements survenus, rattachees a la demande (DoGenererLesDemandesEditions des etapes).
        var editions = await EtapesInstanceV2.EditionsAsync(geste, ecritesEtapes, demande.Id, demande.Numero, ct);
        if (tribunal is not null) traces.AddRange(tracesTribunal);
        else
            traces.Add(new("demande", $"la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), reprise is null ? "a cree" : "a modifie",
                reprise is null ? null : new { Etat = "N" }, new { Numero = demande.Numero, Processus = codeProcessus, Etat = "V", Instance = i.Role }));
        // Le courrier divers, edite sur la demande (lot 42).
        var courriersEcrits = new List<(string Precision, TraceGeste Trace)>();
        var numerosInstance = courriers.Count + pieces.Count == 0 ? "" : await EditionsEvenement.RoleEtRepertoireAsync(geste, n, i.Role, ct);
        foreach (var courrier in courriers) courriersEcrits.Add(await EtapesMjudV2.EcrireCourrierAsync(geste, courrier, demande.Id, demande.Numero, ct,
            courrier.CodeSource == "INSTANCE" ? numerosInstance : await EditionsEvenement.NumeroProcedureAsync(geste, n, ct)));
        traces.AddRange(courriersEcrits.Select(c => c.Trace));
        List<string> messagesProcedure = [];
        if (evenementsProcedure.Count > 0)
        {
            (messagesProcedure, var tracesProcedure) = await AutresEvenementsPcV2.EcrireAsync(geste, evenementsProcedure, pcDeTravail!, !procedure!.Pc, demande.Id, demande.Numero, ct);
            traces.AddRange(tracesProcedure);
            await DepotsInstanceV2.LierAuxSourcesAsync(geste, demande.Id, ct);
        }
        var precisionPieces = pieces.Count == 0 ? null : await PiecesAffaireV2.EcrireAsync(geste, demande.Id, numerosInstance, pieces, ct);

        // La facture de la demande (le mode « Facturer » impose, PROC_MJUD.cs:82-85), dans l'affaire de l'instance.
        string? facture = null;
        if (preparation is not null)
        {
            // La recopie de la partie dans son client existant (Client.CreateClientInstance, Client.cs:856-863), lue plus haut sans ecrire.
            await FacturationV2.ClientInstanceAsync(geste, n, ct);
            var idAffaire = demande.IdAffaire ?? await AffaireAsync(geste, demande.Id, ct);
            // « role nom courant » (Instance.CommentaireFacturation, :380-387) sur le PREMIER article, pas sur la facture (en-tete, LA FORME DE
            // RIG_DEV) ; celui d'un evenement survenu le porte deja (5 ter).
            var commentaire = FacturationV2.CommentaireInstance(i.Role, sauvegarde.NomCourantRefait ?? i.NomCourant);
            var commentee = preparation with
            {
                Lignes = [.. preparation.Lignes.Select((l, k) => k == 0 && l.Commentaire is null ? l with { Commentaire = commentaire } : l)],
            };
            var aFacturer = new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire);
            if (tarifer)
            {
                var (tarification, idClientTarife) = await FacturationV2.TarifierAsync(geste, commentee, aFacturer, ct);
                facture = tarification.Message();
                traces.AddRange(tarification.Traces(idClientTarife));
            }
            else
            {
            var (ecrite, idClientCree, refusEcrite) = await FacturationV2.EcrireAsync(geste, commentee, aFacturer, ct);
            if (ecrite is null) return IssueGeste.Refuser(refusEcrite!);
            // RefClient = le numero de role (OPE_FACTU_GESTCOM.cs:1048-1055 ; Instance.NumeroRole, :75).
            if (await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_REFERENCES_CLIENT", ct))
                await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_REFERENCES_CLIENT = @v WHERE FACTU_NUMERO_FACTURE = @f", ct,
                    new SqlParameter("@v", i.Role), new SqlParameter("@f", ecrite.Facture.Numero));
            // L'impression : au compte d'un client en compte, pour l'instance d'une procedure, le parametre du greffe decide (OPE_FACTU_JUD.cs:481-496 ; RIG_DEV : 1 600 factures non imprimees sur 1 602) ;
            // sinon elle s'imprime ; l'agent peut choisir.
            var imprimer = impressionSaisie.Length > 0 ? impressionSaisie == FacturationV2.ImprimerFacture
                : commentee.Client.Type != "C" || await ProcedureDeLInstanceAsync(geste, n, ct) is null || await EcrivainProceduresCollectives.ImprimerAuCompteAsync(geste, ct);
            var edition = await FacturationV2.EditionFactureInstanceAsync(geste, n, demande.Id, demande.Numero, ecrite.Facture.Numero,
                idClientCree ?? commentee.Client.Id, commentee.Client, ct, imprimer: imprimer, aUnePartie: parProcedure);
            facture = $"{ecrite.Message()} ; {edition}";
            traces.AddRange(ecrite.Traces(idClientCree));
            }
        }

        var champs = string.Join(", ", Colonnes.Where(c => changes.ContainsKey(c.Champ)).Select(c => $"« {c.Champ} »"));
        var precisions = new List<string>();
        if (champs.Length > 0) precisions.Add(champs);
        precisions.AddRange(ecritesSousListes.Select(e => e.Precision));
        precisions.AddRange(ecritesEtapes.Precisions);
        if (sauvegarde.NomCourantRefait is { } nomRefait) precisions.Add($"nom courant refait des parties : « {nomRefait} »");
        precisions.Add(tribunal is not null ? $"{EtapesMjudV2.Precision(tribunal)} ; demande {demande.Numero} validée"
                       : reprise is null ? $"demande {demande.Numero} validée"
                       : $"demande {demande.Numero} reprise et validée (réponse reçue le {decision.Reception!.Value:dd/MM/yyyy}, motifs survenus)");
        precisions.AddRange(editions);
        precisions.AddRange(courriersEcrits.Select(c => c.Precision));
        if (precisionPieces is not null) precisions.Add(precisionPieces);
        precisions.AddRange(messagesProcedure);
        if (facture is not null) precisions.Add(facture);
        return IssueGeste.Ecrit($"Instance {i.Role} enregistrée dans la base du greffe : {string.Join(" ; ", precisions)}. {NonRepris}", [idFiche], [.. traces]);
    }

    private const string CodeProcessus = "MJUD";

    /// <summary>La marque d'une instance ouverte DEPUIS SA PROCEDURE (« 491548@MPC », EcrivainProceduresCollectives) : meme fiche, mais la demande est une modification de la procedure
    /// (MPC, MODPR pour une prevention), comme RIG v2 quand MPC s'ouvre sur une instance (PROC_MPC.cs:140-151, :194-306 ; 9 283 des 14 318 demandes MPC depuis 2025). Lot 38, plan-9ec7f16d.</summary>
    internal const string MarqueProcedure = "@MPC";

    /// <summary>L'identifiant d'une ligne ou d'une fiche : l'instance, et si elle est ouverte depuis sa procedure.</summary>
    internal static bool DeLaProcedure(string id, out int instance, out bool parProcedure)
    {
        parProcedure = id.EndsWith(MarqueProcedure, StringComparison.Ordinal);
        return int.TryParse(parProcedure ? id[..^MarqueProcedure.Length] : id, NumberStyles.None, CultureInfo.InvariantCulture, out instance);
    }

    /// <summary>La procedure collective, sinon la prevention de l'instance, verrouillee jusqu'a la fin du geste ; null sans elle.</summary>
    private static async Task<LecteurProceduresCollectives.ProcedureLue?> ProcedureDeLInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        foreach (var (colonne, prefixe) in new[] { ("INSTN_ID_PRCLL", "P-"), ("INSTN_ID_PREVE", "R-") })
            if (col.Contains(colonne) && await RelancesRsurv.Scalaire(geste, $"SELECT {colonne} FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", idInstance)) is int id)
                return await LecteurProceduresCollectives.LireProcedureAsync(geste.Base, geste.Transaction, prefixe + id.ToString(CultureInfo.InvariantCulture), ct);
        return null;
    }

    /// <summary>Ce que l'ecran ne fait pas encore de PROC_MJUD (voir NON REPRIS), repete a chaque correction enregistree.</summary>
    internal const string NonRepris = "Non repris par la V3 : au coffre-fort, " +
        "la preuve de dépôt (service Infogreffe) et la date d'envoi (base EDI).";

    /// <summary>
    /// « Réclamer » (lot 42 du plan-0b5d53ce ; ETP_RECLAM_REFUS, Processus.Reclamer) : le motif et la lettre controles avant toute ecriture
    /// (EtapesMjudV2.PreparerReclamationAsync, champs en rouge) ; la demande MJUD a l'etat N -- neuve, ou la demande reclamee reprise qui le
    /// reste --, puis l'evenement attendu JURECLAM, son detail, son motif, la lettre (EtapesMjudV2.EcrireReclamationAsync).
    /// </summary>
    private static async Task<IssueGeste> ReclamerAsync(GesteEnCours geste, string role, EtapesMjudV2.InstanceMjud mjud, EtapesMjudV2.DemandeReclamee? reprise,
        DateTime? reception, CancellationToken ct)
    {
        var (prevue, erreurs) = await EtapesMjudV2.PreparerReclamationAsync(geste, mjud, reception, ct);
        if (prevue is null) return IssueGeste.Refuser([.. erreurs]);
        var (demande, refus) = reprise is not null
            ? await EtapesMjudV2.ReclamerARepriseAsync(geste, reprise, ct)
            : await SauvegardeInstanceV2.DemandeInstanceAsync(geste, CodeProcessus, mjud.Id, numerosAvecProcedure: false,
                SauvegardeInstanceV2.NomDemande.Parties, ct, etat: "N");
        if (demande is null) return IssueGeste.Refuser(refus!);
        var (precisions, traces) = await EtapesMjudV2.EcrireReclamationAsync(geste, mjud, prevue, demande.Id, demande.Numero, ct);
        traces.Insert(0, new("demande", $"la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), reprise is null ? "a cree" : "a modifie",
            null, new { Numero = demande.Numero, Processus = CodeProcessus, Etat = "N", Instance = role }));
        return IssueGeste.Ecrit($"Instance {role} : demande {demande.Numero} en réclamation ; {string.Join(" ; ", precisions)}. {NonRepris}",
            [mjud.Id.ToString(CultureInfo.InvariantCulture)], [.. traces]);
    }

    /// <summary>Le libelle d'une cle « Section › Libelle » de la section <paramref name="section"/>, sinon null.</summary>
    private static string? Libelle(string cle, string section)
    {
        var prefixe = GesteEcran.Cle(section, "");
        return cle.StartsWith(prefixe, StringComparison.Ordinal) ? cle[prefixe.Length..] : null;
    }

    // ------------------------------------------------------------ NOTE SUR L'INSTANCE ET REPONSE DU DEFENDEUR (lot 16, plan-0b5d53ce)
    // fix-ok: ajout, pas un correctif a l'aveugle -- cause mesuree : l'objection du juge du 04/12/2026 (2 des 20 etapes de PROC_MJUD) ;
    // banc Apres\PROC_MJUD.gestes blocs 4 a 14 rouges avant cet ajout (« ne se modifie pas sur l'instance »).

    /// <summary>La note a ajouter (Cible null), modifier ou supprimer ; <paramref name="Numero"/> = son n° (son rang).</summary>
    private sealed record NotePrevue(NoteLue? Cible, bool Supprimer, DateTime? Date, string Origine, string Texte, IReadOnlyList<NoteLue> Toutes,
                                     int Numero);

    /// <summary>La reponse a ajouter (Cible null), modifier ou supprimer ; <paramref name="Numero"/> = son n° (son rang).</summary>
    private sealed record ReponsePrevue(ReponseLue? Cible, bool Supprimer, string Code, string Arguments, int Numero);

    /// <summary>
    /// La note saisie (ETP_NOTE_INSTANCE ; OPE_NOTE_INSTANCE.cs:49-56, :77-121), controlee : le n° d'une note de l'instance ; une date
    /// lisible ; l'origine en 100 caracteres au plus (ultTxtOrigine.MetierMaxLength, OPE_NOTE_INSTANCE.Designer.cs:82) ; une note ni vide
    /// ni sans changement (Instance.Sauve n'ecrit pas une note sans date, origine ni texte, Instance.cs:4065). Null : rien a ecrire.
    /// </summary>
    private static async Task<NotePrevue?> PreparerNoteAsync(GesteEnCours geste, int idInstance, string role, Dictionary<string, string> saisie,
                                                            List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var notes = await NotesAsync(geste.Base, geste.Transaction, idInstance, ct);
        var supprimer = saisie.GetValueOrDefault(ChampSupprimerNote) == FormeLigne.Case(true);
        NoteLue? cible = null;
        var numero = notes.Count + 1;
        if (saisie.GetValueOrDefault(ChampNumNote, "") is { Length: > 0 } num)
        {
            if (!int.TryParse(num, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > notes.Count)
            {
                erreurs.Add(IssueGeste.Champ(SectionNote, ChampNumNote, $"L'instance {role} n'a pas de note n° {num}."));
                return null;
            }
            cible = notes[k - 1];
            numero = k;
        }
        else if (supprimer)
        {
            erreurs.Add(IssueGeste.Champ(SectionNote, ChampNumNote, "« N° de la note » : indiquez la note à supprimer."));
            return null;
        }
        if (supprimer) return new(cible, true, cible!.Date, cible.Origine, cible.Texte, notes, numero);

        // Les valeurs finales : celles saisies, sinon celles de la note modifiee.
        var date = cible?.Date;
        if (saisie.TryGetValue(ChampDateNote, out var d))
        {
            if (d.Length == 0) date = null;
            else if (DateTime.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue)) date = lue;
            else erreurs.Add(IssueGeste.Champ(SectionNote, ChampDateNote, $"« Date de la note » : date illisible ({d})."));
        }
        var origine = saisie.TryGetValue(ChampOrigineNote, out var o) ? o : cible?.Origine ?? "";
        if (origine.Length > 100)
            erreurs.Add(IssueGeste.Champ(SectionNote, ChampOrigineNote, $"« Origine de la note » : 100 caractères au plus ({origine.Length} saisis)."));
        var texte = saisie.TryGetValue(ChampTexteNote, out var t) ? t : cible?.Texte ?? "";
        var saisieNote = saisie.Keys.Any(c => c is ChampDateNote or ChampOrigineNote or ChampTexteNote);
        if (!saisieNote) return null; // un n° seul, ou la case « Supprimer » decochee : rien ne change
        if (date is null && origine.Length == 0 && texte.Length == 0)
        {
            erreurs.Add(IssueGeste.Champ(SectionNote, ChampTexteNote,
                "« Texte de la note » : une note vide ne s'enregistre pas (pour en effacer une, cochez « Supprimer la note »)."));
            return null;
        }
        if (cible is not null && date == cible.Date && origine == cible.Origine && texte == cible.Texte) return null;
        return new(cible, false, date, origine, texte, notes, numero);
    }

    /// <summary>
    /// La reponse saisie (ETP_REPONSE_DEFENDEUR ; OPE_REPONSE_DEFENDEUR.cs:37-121), controlee : le n° d'une reponse de l'instance ; un code
    /// que RIG v2 propose a la saisie (CODE_REPONSE, R_CODEREPONS_UTILISABLE_SAISIE) ; un code choisi donne ses arguments
    /// (SetArgumentsValeur, :109-113 : R_CODEREPONS_TEXTE_REPONSE), que l'agent peut remplacer ; les arguments obligatoires
    /// (txtmlArguments.MetierObligatoire, OPE_REPONSE_DEFENDEUR.Designer.cs:91), 8 000 caracteres au plus (RPNDF_ARGUMENT_DEFENSE
    /// varchar(8000) de RIG_DEV). Null : rien a ecrire.
    /// </summary>
    private static async Task<ReponsePrevue?> PreparerReponseAsync(GesteEnCours geste, int idInstance, string role, Dictionary<string, string> saisie,
                                                                  List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var reponses = await ReponsesAsync(geste.Base, geste.Transaction, idInstance, ct);
        var supprimer = saisie.GetValueOrDefault(ChampSupprimerReponse) == FormeLigne.Case(true);
        ReponseLue? cible = null;
        var numero = reponses.Count + 1;
        if (saisie.GetValueOrDefault(ChampNumReponse, "") is { Length: > 0 } num)
        {
            if (!int.TryParse(num, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > reponses.Count)
            {
                erreurs.Add(IssueGeste.Champ(SectionReponse, ChampNumReponse, $"L'instance {role} n'a pas de réponse du défendeur n° {num}."));
                return null;
            }
            cible = reponses[k - 1];
            numero = k;
        }
        else if (supprimer)
        {
            erreurs.Add(IssueGeste.Champ(SectionReponse, ChampNumReponse, "« N° de la réponse » : indiquez la réponse à supprimer."));
            return null;
        }
        if (supprimer) return new(cible, true, cible!.Code, cible.Arguments, numero);

        var code = cible?.Code ?? "";
        string? texteDuCode = null;
        if (saisie.TryGetValue(ChampCodeReponse, out var c))
        {
            code = c;
            if (c.Length > 0)
            {
                texteDuCode = await TexteCodeReponseAsync(geste, c, ct);
                if (texteDuCode is null)
                {
                    erreurs.Add(IssueGeste.Champ(SectionReponse, ChampCodeReponse, $"« {c} » n'est pas un code réponse proposé à la saisie dans RIG v2."));
                    return null;
                }
            }
        }
        var arguments = saisie.TryGetValue(ChampArguments, out var a) && a.Length > 0 ? a
            : texteDuCode is not null ? texteDuCode
            : a ?? cible?.Arguments ?? "";
        if (!saisie.Keys.Any(k => k is ChampCodeReponse or ChampArguments)) return null; // un n° seul, ou la case decochee : rien ne change
        if (arguments.Length == 0)
            erreurs.Add(IssueGeste.Champ(SectionReponse, ChampArguments, "« Arguments » est obligatoire."));
        else if (arguments.Length > 8000)
            erreurs.Add(IssueGeste.Champ(SectionReponse, ChampArguments, $"« Arguments » : 8000 caractères au plus ({arguments.Length} saisis)."));
        if (cible is not null && code == cible.Code && arguments == cible.Arguments) return null;
        return new(cible, false, code, arguments, numero);
    }

    /// <summary>Le texte de reponse du code <paramref name="code"/> si RIG v2 le propose a la saisie, sinon null.</summary>
    private static async Task<string?> TexteCodeReponseAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CODE_REPONSE')", ct) is null or DBNull) return null;
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(R_CODEREPONS_TEXTE_REPONSE, '') FROM v2.CODE_REPONSE
            WHERE R_CODEREPONS_VALEUR = @c AND R_CODEREPONS_UTILISABLE_SAISIE = 1
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? r.GetString(0) : null;
    }

    /// <summary>La note ecrite comme Instance.Sauve : ajoutee a la suite (NTPRC_NUM_ORDRE, non diffusable : NOTE_PROCEDURE.cs:120), modifiee,
    /// ou supprimee (DoDelete) ; un ajout ou une suppression renumerote les notes 1, 2, 3... (NumOrdreReel, OPE_NOTE_INSTANCE.cs:92-101).</summary>
    private static async Task<(string Precision, TraceGeste Trace)> EcrireNoteAsync(GesteEnCours geste, int idInstance, string role, NotePrevue p,
                                                                                    CancellationToken ct)
    {
        var objet = $"la note n° {p.Numero} de l'instance {role}";
        object Valeurs(DateTime? date, string origine, string texte) => new { Date = FormeLigne.DateFiche(date), Origine = origine, Texte = texte };
        if (p.Supprimer)
        {
            await geste.EcrireAsync("DELETE FROM v2.NOTE_PROCEDURE WHERE NTPRC_ID_NTPRC = @id", ct, new SqlParameter("@id", p.Cible!.Id));
            await RenumeroterNotesAsync(geste, p.Toutes.Where(x => x.Id != p.Cible.Id), ct);
            return ($"note n° {p.Numero} supprimée", new("affaire", objet, p.Cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                Valeurs(p.Cible.Date, p.Cible.Origine, p.Cible.Texte), null));
        }
        if (p.Cible is { } cible)
        {
            await geste.EcrireAsync("""
                UPDATE v2.NOTE_PROCEDURE SET NTPRC_DATE = @d, NTPRC_ORIGINE_NOTE = @o, NTPRC_TEXTE_NOTE = @t WHERE NTPRC_ID_NTPRC = @id
                """, ct, new SqlParameter("@d", (object?)p.Date ?? DBNull.Value), new SqlParameter("@o", Nul(p.Origine)),
                new SqlParameter("@t", Nul(p.Texte)), new SqlParameter("@id", cible.Id));
            return ($"note n° {p.Numero} modifiée", new("affaire", objet, cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                Valeurs(cible.Date, cible.Origine, cible.Texte), Valeurs(p.Date, p.Origine, p.Texte)));
        }
        await RenumeroterNotesAsync(geste, p.Toutes, ct);
        var idNote = await geste.InsererAsync("v2.NOTE_PROCEDURE", "NTPRC_ID_NTPRC", new Dictionary<string, object?>
        {
            ["NTPRC_ID_INSTN"] = idInstance, ["NTPRC_NUM_ORDRE"] = (short)p.Numero, ["NTPRC_DATE"] = p.Date,
            ["NTPRC_ORIGINE_NOTE"] = p.Origine.Length == 0 ? null : p.Origine, ["NTPRC_TEXTE_NOTE"] = p.Texte.Length == 0 ? null : p.Texte,
            ["NTPRC_DIFFUSABLE"] = false,
        }, ct);
        return ($"note n° {p.Numero} ajoutée", new("affaire", objet, idNote.ToString(CultureInfo.InvariantCulture), "a cree", null,
            Valeurs(p.Date, p.Origine, p.Texte)));
    }

    private static async Task RenumeroterNotesAsync(GesteEnCours geste, IEnumerable<NoteLue> notes, CancellationToken ct)
    {
        foreach (var (note, k) in notes.Select((x, k) => (x, k)))
            await geste.EcrireAsync("""
                UPDATE v2.NOTE_PROCEDURE SET NTPRC_NUM_ORDRE = @o WHERE NTPRC_ID_NTPRC = @id AND (NTPRC_NUM_ORDRE IS NULL OR NTPRC_NUM_ORDRE <> @o)
                """, ct, new SqlParameter("@o", (short)(k + 1)), new SqlParameter("@id", note.Id));
    }

    /// <summary>La reponse ecrite comme Instance.Sauve (ReponseDefendeur.Sauve) : ajoutee, modifiee ou supprimee (DoDelete).</summary>
    private static async Task<(string Precision, TraceGeste Trace)> EcrireReponseAsync(GesteEnCours geste, int idInstance, string role, ReponsePrevue p,
                                                                                       CancellationToken ct)
    {
        var objet = $"la réponse du défendeur n° {p.Numero} de l'instance {role}";
        var code = p.Code.Length == 0 ? "" : $" ({p.Code})";
        if (p.Supprimer)
        {
            await geste.EcrireAsync("DELETE FROM v2.REPONSE_DEFENDEUR WHERE RPNDF_ID_RPNDF = @id", ct, new SqlParameter("@id", p.Cible!.Id));
            return ($"réponse du défendeur n° {p.Numero} supprimée{code}", new("affaire", objet, p.Cible.Id.ToString(CultureInfo.InvariantCulture),
                "a supprime", new { p.Cible.Code, p.Cible.Arguments }, null));
        }
        if (p.Cible is { } cible)
        {
            await geste.EcrireAsync("UPDATE v2.REPONSE_DEFENDEUR SET RPNDF_CODE_REPONSE = @c, RPNDF_ARGUMENT_DEFENSE = @a WHERE RPNDF_ID_RPNDF = @id", ct,
                new SqlParameter("@c", Nul(p.Code)), new SqlParameter("@a", p.Arguments), new SqlParameter("@id", cible.Id));
            return ($"réponse du défendeur n° {p.Numero} modifiée{code}", new("affaire", objet, cible.Id.ToString(CultureInfo.InvariantCulture),
                "a modifie", new { cible.Code, cible.Arguments }, new { p.Code, p.Arguments }));
        }
        var idReponse = await geste.InsererAsync("v2.REPONSE_DEFENDEUR", "RPNDF_ID_RPNDF", new Dictionary<string, object?>
        {
            ["RPNDF_ID_INSTN"] = idInstance, ["RPNDF_CODE_REPONSE"] = p.Code.Length == 0 ? null : p.Code, ["RPNDF_ARGUMENT_DEFENSE"] = p.Arguments,
        }, ct);
        return ($"réponse du défendeur n° {p.Numero} ajoutée{code}", new("affaire", objet, idReponse.ToString(CultureInfo.InvariantCulture), "a cree",
            null, new { p.Code, p.Arguments }));
    }

    private static object Nul(string valeur) => valeur.Length == 0 ? DBNull.Value : valeur;

    /// <summary>Une instance sans affaire (une donnee ancienne) : l'affaire que Demande.CreateDemande lui donne, posee sur la demande.</summary>
    private static async Task<int> AffaireAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        var idAffaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AFFRE = @a WHERE DMND_ID_DMND = @d", ct,
            new SqlParameter("@a", idAffaire), new SqlParameter("@d", idDemande));
        return idAffaire;
    }
}

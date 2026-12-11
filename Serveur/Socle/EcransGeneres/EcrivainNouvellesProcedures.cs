using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Nouvelle proc. collective » (PROC_NPC, processus NPC) : CREER une procedure collective EXTERIEURE (jugee par une autre
/// juridiction) dans la base du greffe. Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurNouvellesProcedures.cs ; le
/// commun : CreationPcV2.cs. Plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026 ; organes, chiffres, evenements, note, facture,
/// notification CFEC : plan-0b5d53ce, lot 8, 03/12/2026.
///
/// SOURCE (ancien RIG) : PROC_NPC cree une PC vide pre-marquee exterieure (CreateProcedureCollective(CodeGreffe) puis
/// PRCLL_EXTERIEUR = true, PROC_NPC.cs:51-53 ; fiche proc_npc.md « Mode NPC »), saisie par l'etape « Procédure collective »
/// (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_PROCEDURE_COLLECTIVE) ; ses etapes (PROC_NPC.cs:55-93) : etablissements,
/// organes, dirigeants, chiffres, evenements survenus et a venir, note, notification CFEC, facturation.
///
/// CONTROLES DE RIG v2, avant toute ecriture (un refus n'ecrit rien ; le champ fautif passe en rouge) :
///   0. une saisie que l'ecrivain ne lit pas refuse le geste (un enregistrement qui l'ignorerait) ;
///   1. champs obligatoires de l'etape (OPE_PROCEDURE_COLLECTIVE.Designer.cs, MetierObligatoire, ceux qui s'affichent pour
///      une PC exterieure) : « Nom de l'affaire » (:185) et « Juridiction extérieure » (:592, visible quand la PC est
///      exterieure, OPE_PROCEDURE_COLLECTIVE.cs:468) ; le debiteur, sans lequel la PC n'a pas d'entreprise (PRCLL_ID_RPRTR,
///      NOT NULL sur RIG_DEV) ;
///   2. le debiteur designe un dossier RCS ou un non-inscrit de la base ; la juridiction est une de la liste
///      (ULT_COMBO_JURIDICTION_EXTERIEURE.cs:17, table JURIDICTION_EXTERIEURE) ;
///   3. la date du jugement remplit UNE des quatre dates de l'etape : la nature dit laquelle (une date sans nature est
///      illisible ; sans date, la PC s'enregistre sans numero, comme la V2, OPE_PROCEDURE_COLLECTIVE.cs:1094) ;
///   4. LES ORGANES (EtapeOrganePC, PROC_NPC.cs:58-59 ; GERER_PC et ETRE_JUGE_COMM) : chaque abrege designe un mandataire actif du
///      repertoire (MANDATAIRE_PC, MNDPC_ACTIF) ou un juge-commissaire actif (JUGE, JUG_JUGE_COMMISSAIRE / _SUPPLEANT) ; la mission de
///      l'administrateur est une de GERER_PC (ASS, SUR, ADM, GER, ASP) ;
///   5. LES CHIFFRES (EtapePCChiffresPC, ChiffresPc) : le chiffre d'affaires est un montant, l'effectif un entier ;
///   6. LES EVENEMENTS (EtapePCEvenementSurvenu / Futur, PROC_NPC.cs:67-74) : une ligne « code jj/mm/aaaa » par evenement ; le code
///      est un code d'evenement de la base (CODE_EVE_PRO) ; un survenu avec depot PC (EXTGRF « dépôt pièces greffe extérieur ») a une
///      serie de numeros de depot et son certificat (DepotsPcV2.CertificatPrevuAsync) ;
///   7. LA NOTIFICATION CFEC (EtapeNotifPC, OPE_NOTIF_JUD_INFO.cs ; PROC_NPC lance de VNOTIF avec idDematNotif, :24-26) : la
///      notification existe (DEMAT_NOTIF) et attend le greffe (etat 1, « Intégré avec succès », DematEtat.cs:17-18) ; « Refuser »
///      exige le motif du rejet (ult_textMotifRejet) ;
///   8. l'adresse du client a facturer (Client.cs:963) ; la numerotation JPCEX de l'annee (sinon refus, rien d'ecrit).
///
/// CE QUI S'ECRIT : (CreationPcV2.CreerAsync) la demande NPC validee sur la PC (2P), le client « compte PC » et son adresse (ou le
/// client qui porte deja l'abrege), la PC exterieure numerotee, ses ETABLISSEMENTS et DIRIGEANTS recopies du debiteur et leur nombre
/// (CreationPcV2.CopierDebiteurAsync) ; puis les ORGANES (GERER_PC : mandataire, fonction, ordre dans la fonction, mission ;
/// ETRE_JUGE_COMM : juge, JCT/JCS) ; les CHIFFRES (CHIFFRES_PC, en EUR, mesure sur RIG_DEV : une ligne seulement si l'agent en saisit) ;
/// la NOTE (NOTE_PROCEDURE, ordre 1, date du jour) ; les EVENEMENTS survenus (et leur texte, l'evenement a venir que leur code porte,
/// le depot et son certificat d'un code avec depot : DepotsPcV2) et a venir (date au plus tard) ; la FACTURE (MetierFacture =
/// !PRCLL_FORFAIT_FACTURE, PROC_NPC.cs:90 : les articles CEP_ARTICLE « P » des evenements survenus, EvenementProcedure.CreateArticles,
/// au compte PC -- sans article, pas de facture : mesure sur RIG_DEV, 0 facture sur les 15 dernieres NPC) ; la NOTIFICATION CFEC
/// traitee (OPE_NOTIF_JUD_INFO._ValidationSauverDematNotif, :149-170 : etat 2 « Traité par le greffe », date de traitement, demande),
/// que le service CFEC de RIG v2 reprend pour sa reponse (etat 3). Une notification REFUSEE (DoValider → Refuser, PROC_NPC.cs:161-167)
/// n'ecrit pas de PC : la demande NPC refusee (O) au nom « Notification <type> pour le siren <siren> rejeté (Référence formalitée :
/// <ref>) » et la notification traitee avec son motif. Enfin LES MOTS DIRECTEURS de la PC, que RIG v2 genere a la validation de l'etape
/// « Procédure collective » (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246 ; MotsDirecteursPcV2.cs). Trace : famille « affaire », « a cree ».
/// L'historique des etats (PC_ETAT_HISTO) n'est pas ecrit par une creation (ProcedureCollective.Sauve, :2988-3003 : seulement quand
/// l'etape d'etat pose un nouvel etat, PROC_MPCS ; mesure sur RIG_DEV : 0 ligne pour les 15 dernieres NPC).
///
/// LA PREVENTION (case « Prévention (NPR) », PROC_NPC.cs:96-144) : JouerPreventionAsync -- la demande NPR validee sur la prevention (2R), le
/// numero JPRV, la prevention, son client « compte » de groupe PR et son tiers payeur, ses etablissements et dirigeants recopies, son adresse
/// (premier etablissement), ses organes (CON, MAH, JCP), chiffres, note et evenements, puis ses mots directeurs (OPE_PREVENTION.cs:523-529 ;
/// MotsDirecteursPcV2.cs) ; pas de facture (MetierFacture = false, :136). Mesure sur
/// RIG_DEV (03/12/2026) : 5 demandes NPR en tout, la derniere en 2021 ; les preventions de 2026 viennent d'une instance (EPR, lot 16).
///
/// LA MENTION D'OFFICE (MentionsOfficeV2, l'etape « Evenement » de RIG v2 : RefreshAffichageMOF_BDF et ValidationSauver, OPE_EVENEMENT.cs) :
/// chaque evenement survenu dont le code a un masque narratif recoit son texte (EVNPR_TEXTE_NARRATIF) ; un code a mention (C, CR, R) pose
/// la mention d'office sur le dossier RCS du debiteur (EDI_MOF) ; l'envoi BDF n'est jamais fait pour une PC exterieure. Le texte saisi
/// (« Texte de la mention d'office ») remplace celui du premier evenement a masque ; un texte a completer, ou une PC sans date, est refuse
/// en rouge (DoVerifier, :1800-1816). Mesure sur RIG_DEV le 03/12/2026 : 183 des 187 PC creees par NPC depuis 2024 ont une mention.
///
/// LES EDITIONS DES EVENEMENTS SURVENUS (OPE_EVENEMENT, DoGenererLesEditions :1721-1735 : un evenement survenu nouveau), sur la PC comme sur la
/// prevention : le calcul unique des editions d'un evenement (EditionsEvenement.CreerPcAsync, EditionsEvenementV2.CalculerPcAsync -- lot 20
/// du plan-0b5d53ce, decision du chef msg-707bfd8e) : les maquettes CEP_EDITION « P » du code (l'avis au RCS « EVT_PROC » de RIG_DEV : demande
/// 7021106, « Publicité RCS (ouverture) » → INST_RCS), puis « B », « J », « C » par annonce BODACC, publicite et casier de l'evenement ; les
/// destinataires de la PC ou de la prevention (RecupDestEditLot2FROMProcedureCollective / FROMPrevention), une ligne par destinataire. La
/// publicite JAL elle-meme (OPE_PUBLICITE, l'etape de l'evenement) reste au lot 25 : sans publicite, aucune maquette « J » ne s'edite.
/// </summary>
internal sealed class EcrivainNouvellesProcedures : IEcrivainEcran
{
    internal const string NomEcran = "Nouvelle proc. collective";

    /// <summary>Les etapes et les champs du descripteur PROC_NPC (Ouvrir.cs), au mot pres.</summary>
    internal const string EtapeProcedure = "Procédure", EtapeOrganes = "Organes", EtapeChiffres = "Chiffres", EtapeEvenements = "Événements",
        EtapeNote = "Note", EtapeNotification = "Notification CFEC", EtapePrevention = "Prévention";

    internal const string ChampDebiteur = "Débiteur", ChampNom = "Nom de l'affaire", ChampNature = "Nature",
        ChampDate = "Date du jugement", ChampJuridiction = "Juridiction extérieure";

    internal const string ChampMandataire = "Mandataire judiciaire", ChampAdministrateur = "Administrateur judiciaire",
        ChampMission = "Mission de l'administrateur", ChampLiquidateur = "Liquidateur judiciaire", ChampJuge = "Juge-commissaire",
        ChampJugeSuppleant = "Juge-commissaire suppléant", ChampCa = "Chiffre d'affaires", ChampEffectif = "Effectif",
        ChampSurvenus = "Événements survenus", ChampAVenir = "Événements à venir", ChampNote = "Note sur la procédure",
        ChampNotification = "Notification", ChampDecision = "Décision", ChampMotif = "Motif du rejet", ChampModePrevention = "Prévention (NPR)";

    /// <summary>Les champs de la prevention (mode NPR) : l'etape « Prévention » (OPE_PREVENTION.Designer.cs : Type Prévention :240, Ouverture :232,
    /// Catégorie juridique :118) et ses organes (etape « Organes » sur la prevention, PROC_NPC.cs:113-114 : conciliateur CON, mandataire ad hoc
    /// MAH, juge JCP -- les seules fonctions des preventions de RIG_DEV : GERER_PC CON 590 / MAH 292, ETRE_JUGE_COMM JCP 2 358, mesure le
    /// 03/12/2026).</summary>
    internal const string ChampTypePrevention = "Type de prévention", ChampOuverture = "Date d'ouverture", ChampCategorie = "Catégorie juridique",
        ChampConciliateur = "Conciliateur", ChampMandataireAdHoc = "Mandataire ad hoc", ChampJugePrevention = "Juge chargé de la prévention";

    /// <summary>Les types de prevention (TYPE_PRV de RIG_DEV : R_TYPEPRV_VALEUR / R_TYPEPRV_LIBELLE_ECRAN, lus le 03/12/2026).</summary>
    internal static readonly (string Libelle, string Code)[] TypesPrevention =
        [("Prévention", "1"), ("Mandat ad hoc", "2"), ("Conciliation", "3"), ("À définir", "0")];

    /// <summary>Les organes saisis : le champ, la fonction PC (FONCTION_PC) qu'il pose.</summary>
    private static readonly (string Champ, string Fonction)[] Mandataires =
        [(ChampMandataire, "MDJ"), (ChampAdministrateur, "ADJ"), (ChampLiquidateur, "LIQ")];

    /// <summary>Les missions d'un administrateur (GERER_PC.GRRPC_CODE_MISSION, mesure sur RIG_DEV le 03/12/2026).</summary>
    internal static readonly string[] Missions = ["ASS", "SUR", "ADM", "GER", "ASP"];

    /// <summary>Les seules saisies que « Enregistrer la procédure » lit ; toute autre saisie remplie refuse le geste (controle 0).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        .. new[] { ChampDebiteur, ChampNom, ChampNature, ChampDate, ChampJuridiction }.Select(c => GesteEcran.Cle(EtapeProcedure, c)),
        .. new[] { ChampMandataire, ChampAdministrateur, ChampMission, ChampLiquidateur, ChampJuge, ChampJugeSuppleant }.Select(c => GesteEcran.Cle(EtapeOrganes, c)),
        GesteEcran.Cle(EtapeChiffres, ChampCa), GesteEcran.Cle(EtapeChiffres, ChampEffectif),
        GesteEcran.Cle(EtapeEvenements, ChampSurvenus), GesteEcran.Cle(EtapeEvenements, ChampAVenir), GesteEcran.Cle(EtapeNote, ChampNote),
        GesteEcran.Cle(EtapeEvenements, MentionsOfficeV2.ChampTexte),
        GesteEcran.Cle(EtapeNotification, ChampNotification), GesteEcran.Cle(EtapeNotification, ChampDecision), GesteEcran.Cle(EtapeNotification, ChampMotif),
        GesteEcran.Cle(EtapePrevention, ChampModePrevention), GesteEcran.Cle(EtapePrevention, ChampTypePrevention),
        GesteEcran.Cle(EtapePrevention, ChampOuverture), GesteEcran.Cle(EtapePrevention, ChampCategorie),
        .. new[] { ChampConciliateur, ChampMandataireAdHoc, ChampJugePrevention }.Select(c => GesteEcran.Cle(EtapeOrganes, c)),
        GesteEcran.Cle(FacturationV2.Etape, DepotsPcV2.ChampSansFacture), .. FacturationV2.Saisies,
    ];

    // fix-ok: ajout, pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : le refus « nom obligatoire » ne proposait aucun nom
    // (aucun appel de NomAvecFormeJuridiqueAsync dans la création de CreationPcV2, mesuré par grep) ; l'ancien RIG le pose, ProcedureCollective.cs:3621.
    // fix-ok: cause mesurée sur HEAD (git grep NomAvecFormeJuridiqueAsync) : aucun appel dans la création de PC ; le seul appel est InjonctionsIsurv.cs:397.
    /// <summary>
    /// LE NOM D'AFFAIRE LAISSE VIDE (lot 25 du plan-0b5d53ce) : RIG v2 le pose au choix du débiteur (ProcedureCollective.cs:3621, Prevention.cs:821,
    /// CreationPcV2.NomProposeAsync). La V3 le PROPOSE dans le refus, dans le champ vide (ResultatGeste.Propositions) ; le champ reste obligatoire :
    /// rien n'est enregistré tant que l'agent ne l'a pas validé. Sans débiteur reconnu (ou personne physique), le refus est le même qu'avant.
    /// </summary>
    private static async Task<IssueGeste> NomVideAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        var motif = Obligatoire($"{EtapeProcedure} › {ChampNom}");
        var debiteur = numero.Length > 0 ? await CreationPcV2.DebiteurAsync(geste, numero.Replace(" ", "", StringComparison.Ordinal), ct) : null;
        var nom = debiteur is null ? null : await CreationPcV2.NomProposeAsync(geste, debiteur, ct);
        if (nom is null) return IssueGeste.Refuser(motif, [IssueGeste.Champ(EtapeProcedure, ChampNom, motif)]);
        return (IssueGeste.Refus)IssueGeste.Refuser(motif, [IssueGeste.Champ(EtapeProcedure, ChampNom, motif)])
            with { Propositions = new Dictionary<string, string> { [GesteEcran.Cle(EtapeProcedure, ChampNom)] = nom } };
    }

    public string Procedure => "PROC_NPC";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private sealed record Organe(string Fonction, int IdMandataire, string Abrege, string? Mission);
    private sealed record JugePc(string Fonction, int IdJuge, string Abrege);
    private sealed record EvenementSaisi(DepotsPcV2.CodeAvecDepot Code, DateTime Date, EditionsV2.ParametreEdition? Certificat);
    internal sealed record Notif(int Id, string Type, string Siren, string Reference);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        static IssueGeste Rouge(string etape, string champ, string motif) => IssueGeste.Refuser(motif, [IssueGeste.Champ(etape, champ, motif)]);
        // 0. Ce que l'ecrivain ne lit pas.
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key) && v.Value is not ("false" or "0"))
                is { Key: { } nonLue })
            return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Enregistrer la procédure » de la V3 : l'enregistrement l'ignorerait, rien n'est enregistré.");
        if (S(EtapePrevention, ChampModePrevention) is "true" or "1" or "oui" or "Oui")
            return await JouerPreventionAsync(geste, ct);
        // Les champs de la prevention, hors mode NPR : l'etape « Prévention » est cachee en mode NPC (PROC_NPC.cs:42-47).
        foreach (var (etape, champ) in new[] { (EtapePrevention, ChampTypePrevention), (EtapePrevention, ChampOuverture), (EtapePrevention, ChampCategorie),
                                               (EtapeOrganes, ChampConciliateur), (EtapeOrganes, ChampMandataireAdHoc), (EtapeOrganes, ChampJugePrevention) })
            if (S(etape, champ).Length > 0)
                return Rouge(etape, champ, $"« {etape} › {champ} » est une saisie de prévention : cocher « {EtapePrevention} › {ChampModePrevention} », " +
                                           "sinon le laisser vide (l'étape est cachée pour une procédure collective, PROC_NPC.cs:42-47).");

        // 7. La notification CFEC : refusee, pas de PC.
        Notif? notif = null;
        if (S(EtapeNotification, ChampNotification) is { Length: > 0 } idNotif)
        {
            if (!int.TryParse(idNotif, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || await NotificationAsync(geste, id, ct) is not { } n)
                return Rouge(EtapeNotification, ChampNotification, $"Aucune notification CFEC n° « {idNotif} » n'attend le greffe (DEMAT_NOTIF à l'état 1).");
            notif = n;
            var decision = S(EtapeNotification, ChampDecision);
            if (decision is not ("Accepter" or "Refuser"))
                return Rouge(EtapeNotification, ChampDecision, $"« {EtapeNotification} › {ChampDecision} » : choisir « Accepter » ou « Refuser » la notification.");
            if (decision == "Refuser") return await RefuserNotificationAsync(geste, n, S(EtapeNotification, ChampMotif), ct);
        }
        else if (S(EtapeNotification, ChampDecision).Length > 0 || S(EtapeNotification, ChampMotif).Length > 0)
            return Rouge(EtapeNotification, ChampNotification, Obligatoire($"{EtapeNotification} › {ChampNotification}"));

        // 1-3. La procedure.
        foreach (var champ in new[] { ChampDebiteur, ChampNom, ChampJuridiction })
            if (S(EtapeProcedure, champ).Length == 0)
                return champ == ChampNom ? await NomVideAsync(geste, S(EtapeProcedure, ChampDebiteur), ct)
                                         : Rouge(EtapeProcedure, champ, Obligatoire($"{EtapeProcedure} › {champ}"));
        var dateSaisie = S(EtapeProcedure, ChampDate);
        var date = dateSaisie.Length > 0 ? Date(dateSaisie) : null;
        if (dateSaisie.Length > 0 && date is null)
            return Rouge(EtapeProcedure, ChampDate, $"« {EtapeProcedure} › {ChampDate} » : date illisible ({dateSaisie}).");
        var nature = CreationPcV2.Natures.FirstOrDefault(n => n.Libelle == S(EtapeProcedure, ChampNature));
        if (S(EtapeProcedure, ChampNature).Length > 0 && nature is null)
            return Rouge(EtapeProcedure, ChampNature, $"« {EtapeProcedure} › {ChampNature} » : « {S(EtapeProcedure, ChampNature)} » n'est pas une des dates de l'étape.");
        if ((nature is null) != (date is null))
            return Rouge(EtapeProcedure, nature is null ? ChampNature : ChampDate,
                $"« {EtapeProcedure} › {ChampNature} » et « {ChampDate} » vont ensemble : la nature dit quelle date de la procédure le jugement remplit.");
        var numero = S(EtapeProcedure, ChampDebiteur).Replace(" ", "", StringComparison.Ordinal);
        if (await CreationPcV2.DebiteurAsync(geste, numero, ct) is not { } debiteur)
            return Rouge(EtapeProcedure, ChampDebiteur, CreationPcV2.DebiteurIntrouvable(numero));
        var juridiction = S(EtapeProcedure, ChampJuridiction);
        if (!await CreationPcV2.JuridictionExisteAsync(geste, juridiction, ct))
            return Rouge(EtapeProcedure, ChampJuridiction, $"La juridiction extérieure « {juridiction} » n'existe pas dans la base du greffe.");

        // 4. Les organes.
        var organes = new List<Organe>();
        var mission = S(EtapeOrganes, ChampMission);
        if (mission.Length > 0 && !Missions.Contains(mission))
            return Rouge(EtapeOrganes, ChampMission, $"« {mission} » n'est pas une mission d'administrateur ({string.Join(", ", Missions)}).");
        if (mission.Length > 0 && S(EtapeOrganes, ChampAdministrateur).Length == 0)
            return Rouge(EtapeOrganes, ChampAdministrateur, "Une mission est saisie sans administrateur judiciaire.");
        foreach (var (champ, fonction) in Mandataires)
            foreach (var abrege in Liste(S(EtapeOrganes, champ)))
            {
                if (await DepotsPcV2.MandataireActifAsync(geste, abrege, ct) is not { } idM)
                    return Rouge(EtapeOrganes, champ, $"Aucun mandataire actif n'a l'abrégé « {abrege} » dans le répertoire du greffe (MANDATAIRE_PC).");
                organes.Add(new Organe(fonction, idM, abrege, fonction == "ADJ" ? (mission.Length > 0 ? mission : null) : null));
            }
        var juges = new List<JugePc>();
        foreach (var (champ, fonction) in new[] { (ChampJuge, "JCT"), (ChampJugeSuppleant, "JCS") })
            foreach (var abrege in Liste(S(EtapeOrganes, champ)))
            {
                if (await DepotsPcV2.JugeActifAsync(geste, abrege, fonction, ct) is not { } idJ)
                    return Rouge(EtapeOrganes, champ, $"Aucun juge actif n'a l'abrégé « {abrege} » comme {(fonction == "JCT" ? "juge-commissaire" : "juge-commissaire suppléant")} (JUGE).");
                juges.Add(new JugePc(fonction, idJ, abrege));
            }

        // 5. Les chiffres.
        var (chiffres, refusChiffres) = LireChiffres(geste);
        if (refusChiffres is not null) return refusChiffres;

        // 6. Les evenements.
        var (survenus, aVenir, refusEvenements) = await LireEvenementsAsync(geste, prevention: false, ct);
        if (refusEvenements is not null) return refusEvenements;

        // 6 bis. Le texte narratif et la mention d'office de chaque evenement survenu (MentionsOfficeV2), controles avant toute ecriture : la
        // PC telle qu'elle sera (exterieure, son tribunal, son debiteur, ses organes saisis, ouverte si sa date l'est) ; le texte saisi remplace
        // celui du PREMIER evenement survenu dont le code a un masque narratif (la grille de RIG v2 porte un texte par evenement).
        var pcMof = new MentionsOfficeV2.PcMof("", S(EtapeProcedure, ChampNom), Exterieure: true,
            await MentionsOfficeV2.TribunalAsync(geste, true, juridiction, ct), debiteur.EstDossier ? debiteur.Id : null, debiteur.EstDossier ? null : debiteur.Id,
            debiteur.IdEntreprise, Cessation: null, Solution: null, Cloture: null, CodeSolution: "", NonDiffusable: false, Ouverte: date is not null,
            NomDebiteurPrincipal: "", AutresDebiteurs: false, await MentionsOfficeV2.NumeroGestionAsync(geste, debiteur.EstDossier ? debiteur.Id : null, ct), "",
            await MentionsOfficeV2.OrganesAsync(geste, organes.Select(o => (o.Fonction, o.IdMandataire, o.Mission)), ct),
            await MentionsOfficeV2.JugesAsync(geste, juges.Select(j => (j.Fonction, j.IdJuge)), ct),
            aVenir.Where(a => a.Code.Code == "1RJFINPO").Select(a => (DateTime?)a.Date).Max());
        // Les balises de la PC (GetValeurTagMOF : son premier dirigeant, son activite, son RCS...) n'ont pas de valeur avant l'ecriture de la PC
        // (PcMof.Balises null) : elles sont relues apres, plus bas.
        async Task<(List<MentionsOfficeV2.Prevue?> Mentions, IssueGeste? Refus)> MentionsAsync(MentionsOfficeV2.PcMof pcLue)
        {
            var liste = new List<MentionsOfficeV2.Prevue?>();
            var texteSaisi = S(EtapeEvenements, MentionsOfficeV2.ChampTexte);
            foreach (var e in survenus)
            {
                var (prevue, refusMention) = await MentionsOfficeV2.PreparerAsync(geste, pcLue, e.Code.Code, e.Date, texteSaisi, EtapeEvenements, ct);
                if (refusMention is not null) return (liste, refusMention);
                if (prevue is not null) texteSaisi = "";
                liste.Add(prevue);
            }
            return texteSaisi.Length == 0 ? (liste, null)
                : (liste, Rouge(EtapeEvenements, MentionsOfficeV2.ChampTexte, survenus.Count == 0
                    ? $"« {MentionsOfficeV2.ChampTexte} » est saisi sans événement survenu : laissez-le vide."
                    : "Aucun événement survenu saisi n'a de masque narratif : RIG v2 n'y porte ni texte de mention, ni envoi Banque de France. Laissez « " +
                      MentionsOfficeV2.ChampTexte + " » vide."));
        }
        var (mentions, refusMentions) = await MentionsAsync(pcMof);
        if (refusMentions is not null) return refusMentions;

        // L'ecriture : la PC, son client, ses etablissements et dirigeants.
        var saisie = new CreationPcV2.PcSaisie(debiteur, S(EtapeProcedure, ChampNom), nature, date, Exterieure: true, juridiction);
        var (pc, refusPc) = await CreationPcV2.CreerAsync(geste, "NPC", saisie, ct);
        if (pc is null) return IssueGeste.Refuser(refusPc!);
        var traces = new List<TraceGeste> { CreationPcV2.Trace(pc, saisie) };

        // Les organes, les chiffres et la note.
        await EcrireOrganesAsync(geste, "PRCLL", pc.Id, organes, juges, ct);
        // Les balises de la PC dans le texte des evenements (lot 37 du plan-0b5d53ce ; GetValeurTagMOF, EvenementProcedure.cs:4162-4636) : RIG v2
        // les lit sur la PC en memoire, ses dirigeants et etablissements deja recopies du debiteur ; la V3 les lit sur la PC qu'elle vient d'ecrire
        // dans la transaction du geste, puis recalcule et recontrole le texte : un refus (une balise a completer) annule tout, rien n'est ecrit.
        if (mentions.Any(m => m is not null))
        {
            pcMof = pcMof with { Balises = (await MentionsOfficeV2.PcAsync(geste, pc.Id, ct))?.Balises };
            (mentions, refusMentions) = await MentionsAsync(pcMof);
            if (refusMentions is not null) return refusMentions;
        }
        var note = S(EtapeNote, ChampNote);
        await EcrireChiffresEtNoteAsync(geste, "PRCLL", pc.Id, chiffres, note, ct);

        // Les evenements : survenus (texte, a venir lie, depot et certificat), puis a venir.
        var pcDepot = new DepotsPcV2.Pc(pc.Id, pc.Numero ?? "", saisie.NomAffaire, Forfait: false, pc.IdClient);
        var depots = new List<string>();
        var mentionsPosees = new List<string>();
        var idSurvenus = new List<int>();
        for (var i = 0; i < survenus.Count; i++)
        {
            var e = survenus[i];
            var survenu = await DepotsPcV2.EcrireSurvenuAsync(geste, pc.Id, e.Code, e.Date, ct);
            idSurvenus.Add(survenu.Id);
            if (mentions[i] is { } prevue)
            {
                var mof = await MentionsOfficeV2.EcrireAsync(geste, prevue, pcMof, pc.Id, pc.Numero ?? "", survenu.Id, survenu.NumeroSource, e.Date,
                    pc.Demande.Id, ct);
                if (mof.Message() is { Length: > 0 } posees) mentionsPosees.Add($"{e.Code.Code} : {posees}");
                else if (prevue.SansMention is { } sans) mentionsPosees.Add($"{e.Code.Code} : {sans}");
                traces.AddRange(MentionsOfficeV2.Traces(mof, pc.Numero ?? "", e.Code.Code));
            }
            if (!e.Code.AvecDepot) continue;
            var (numDepot, refusNum) = await NumeroAsync(geste, e.Code.SerieDepot!, geste.Maintenant.Year, ct);
            if (numDepot is null) return Rouge(EtapeEvenements, ChampSurvenus, refusNum!);
            var (idDepot, source) = await DepotsPcV2.EcrireDepotPcAsync(geste, survenu.Id, numDepot, e.Code.Categorie, geste.Maintenant.Date, ct);
            var depot = new DepotsPcV2.DepotEcrit(survenu.Id, idDepot, numDepot, pc.Demande.Id, pc.Demande.Numero, pc.Demande.IdAffaire, source,
                survenu.IdFutur, survenu.CodeFutur);
            depots.Add(numDepot);
            if (e.Certificat is { } parametre)
            {
                var idEd = await DepotsPcV2.EcrireCertificatAsync(geste, parametre, depot, ct);
                traces.Add(new TraceGeste("demande", $"le certificat de dépôt PC - {numDepot}", idEd.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Edition = DepotsPcV2.ParametreCertificat, Depot = numDepot, Demande = pc.Demande.Numero }));
            }
        }
        foreach (var (code, maxi) in aVenir)
            await DepotsPcV2.EcrireAVenirAsync(geste, pc.Id, code, maxi, ct);

        // LES EDITIONS DES EVENEMENTS SURVENUS (OPE_EVENEMENT, DoGenererLesEditions :1721-1735 ; le calcul unique, lot 20 du plan-0b5d53ce) :
        // apres l'ecriture des organes et des evenements, que leurs destinataires et leurs conditions lisent (numero d'ordre renumerote).
        var contextePc = await DepotsPcV2.ContexteAsync(geste, pcDepot, ct);
        var bilans = new List<EditionsEvenement.Bilan>();
        foreach (var idSurvenu in idSurvenus)
            bilans.Add(await EditionsEvenement.CreerPcAsync(geste, pc.Demande.Id, pc.Demande.Numero, pc.Id, prevention: false, contextePc, idSurvenu, ct));

        // La facture : les articles des evenements survenus, au compte PC.
        var (facturation, idClientCree, sansFacture, refusFacture) = await FacturerAsync(geste, pcDepot, pc.Demande, survenus.Select(e => e.Code.Code), ct);
        if (refusFacture is not null) return refusFacture;
        if (facturation is not null) traces.AddRange(facturation.Traces(idClientCree));

        // La notification acceptee : traitee par le greffe, rattachee a la demande.
        if (notif is not null)
        {
            await TraiterNotificationAsync(geste, notif, pc.Demande.Id, null, ct);
            traces.Add(new TraceGeste("affaire", $"la notification CFEC n° {notif.Id}", notif.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = "1" }, new { Etat = "2", Demande = pc.Demande.Numero }));
        }

        // Les mots directeurs de la PC, a la validation de l'etape « Procédure collective » (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246).
        var motsPc = await MotsDirecteursV2.GenererPcAsync(geste, pc.Id, ct);
        traces.Add(new TraceGeste("affaire", $"les mots directeurs de la PC {pc.Numero}".TrimEnd(), motsPc.Id.ToString(CultureInfo.InvariantCulture), "a cree",
            null, new { Mots = motsPc.Apres }));

        var client = pc.ClientExistant ? $"client existant {pc.Abrege}" : (pc.Numero is null ? "client compte PC créé" : $"client compte PC {pc.Abrege} créé");
        var quoi = pc.Numero is null
            ? "Procédure collective extérieure enregistrée sans numéro (aucune date de jugement)"
            : $"Procédure collective extérieure {pc.Numero} enregistrée";
        var message = $"{quoi} dans la base du greffe pour {saisie.NomAffaire} ({debiteur.Numero}, juridiction {juridiction}), {client} ; " +
                      $"{pc.Etablissements} établissement{(pc.Etablissements > 1 ? "s" : "")} et {pc.Dirigeants} dirigeant{(pc.Dirigeants > 1 ? "s" : "")} recopiés du débiteur";
        if (organes.Count + juges.Count > 0)
            message += " ; organes " + string.Join(", ", organes.Select(o => $"{o.Abrege} ({o.Fonction}{(o.Mission is null ? "" : " " + o.Mission)})")
                                                        .Concat(juges.Select(j => $"{j.Abrege} ({j.Fonction})")));
        if (chiffres.Ca is not null || chiffres.Effectif is not null) message += " ; chiffres enregistrés";
        if (note.Length > 0) message += " ; note enregistrée";
        if (survenus.Count + aVenir.Count > 0)
            message += $" ; {survenus.Count} événement{(survenus.Count > 1 ? "s" : "")} survenu{(survenus.Count > 1 ? "s" : "")} et {aVenir.Count} à venir saisis";
        if (depots.Count > 0) message += $" ; dépôt{(depots.Count > 1 ? "s" : "")} {string.Join(", ", depots)}";
        message += " ; " + (facturation?.Message() ?? sansFacture);
        if (notif is not null) message += $" ; notification CFEC n° {notif.Id} traitée par le greffe";
        if (mentionsPosees.Count > 0) message += " ; " + string.Join(" ; ", mentionsPosees);
        message += ".";
        message += EditionsEvenement.Message(bilans);
        // Le tableau des editions apres la validation (ResultatGeste.Editions, EditionsV2.DuGesteAsync ; modele : EcrivainComptesAnnuels).
        return new IssueGeste.Fait(message, [.. traces], [pc.Demande.Id.ToString(CultureInfo.InvariantCulture)])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [pc.Demande.Id], ct),
        };
    }


    // ------------------------------------------------------------ CE QUE LA PC ET LA PREVENTION PARTAGENT (lot 8, plan-0b5d53ce, 03/12/2026)

    /// <summary>Les chiffres saisis (CHIFFRES_PC) : le chiffre d'affaires (montant) et l'effectif (entier) ; un refus en rouge s'ils sont illisibles.</summary>
    private static ((decimal? Ca, int? Effectif) Chiffres, IssueGeste? Refus) LireChiffres(GesteEnCours geste)
    {
        decimal? ca = null;
        int? effectif = null;
        if (Saisi(geste, EtapeChiffres, ChampCa) is { Length: > 0 } caSaisi)
        {
            if (!decimal.TryParse(caSaisi.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m))
                return ((null, null), RougeChamp(EtapeChiffres, ChampCa, $"« {EtapeChiffres} › {ChampCa} » : montant illisible ({caSaisi})."));
            ca = m;
        }
        if (Saisi(geste, EtapeChiffres, ChampEffectif) is { Length: > 0 } effSaisi)
        {
            if (!int.TryParse(effSaisi, NumberStyles.None, CultureInfo.InvariantCulture, out var e))
                return ((null, null), RougeChamp(EtapeChiffres, ChampEffectif, $"« {EtapeChiffres} › {ChampEffectif} » : un nombre entier de salariés ({effSaisi})."));
            effectif = e;
        }
        return ((ca, effectif), null);
    }

    /// <summary>Les evenements saisis, une ligne « code date [categorie] » chacun : les survenus (et le certificat d'un code avec depot) et les a
    /// venir. Une prevention (<paramref name="prevention"/>) n'a pas de depot a sa creation : RIG v2 ne l'exige que dans le depot sur prevention
    /// (PROC_DEPPRV.cs:38-42, MetierDepotPcObligatoire) ; un code avec depot y est refuse en rouge.</summary>
    private static async Task<(List<EvenementSaisi> Survenus, List<(DepotsPcV2.CodeAvecDepot Code, DateTime Date)> AVenir, IssueGeste? Refus)>
        LireEvenementsAsync(GesteEnCours geste, bool prevention, CancellationToken ct)
    {
        var survenus = new List<EvenementSaisi>();
        var aVenir = new List<(DepotsPcV2.CodeAvecDepot Code, DateTime Date)>();
        foreach (var ligne in DepotsPcV2.Lignes(Saisi(geste, EtapeEvenements, ChampSurvenus)))
        {
            var (code, dateEve, refus) = await DepotsPcV2.LigneEvenementAsync(geste, ligne, ct);
            if (refus is not null) return (survenus, aVenir, RougeChamp(EtapeEvenements, ChampSurvenus, refus));
            EditionsV2.ParametreEdition? certificat = null;
            if (code!.AvecDepot && prevention)
                return (survenus, aVenir, RougeChamp(EtapeEvenements, ChampSurvenus, $"Le code « {code.Code} » porte un dépôt : un dépôt sur une prévention se " +
                                                                                     "fait par « Dépôts d'événement PC » une fois la prévention créée (PROC_DEPPRV)."));
            if (code.AvecDepot)
            {
                if (code.SerieDepot is null)
                    return (survenus, aVenir, RougeChamp(EtapeEvenements, ChampSurvenus,
                        $"La catégorie de dépôt « {code.Categorie} » du code « {code.Code} » n'a pas de série de numéros dans la base du greffe."));
                var (c, refusCertificat) = await DepotsPcV2.CertificatPrevuAsync(geste, EtapeEvenements, code, ct);
                if (refusCertificat is not null) return (survenus, aVenir, refusCertificat);
                certificat = c;
            }
            survenus.Add(new EvenementSaisi(code, dateEve!.Value, certificat));
        }
        foreach (var ligne in DepotsPcV2.Lignes(Saisi(geste, EtapeEvenements, ChampAVenir)))
        {
            var (code, dateEve, refus) = await DepotsPcV2.LigneEvenementAsync(geste, ligne, ct);
            if (refus is not null) return (survenus, aVenir, RougeChamp(EtapeEvenements, ChampAVenir, refus));
            aVenir.Add((code!, dateEve!.Value));
        }
        return (survenus, aVenir, null);
    }

    /// <summary>Les organes (GERER_PC) et les juges (ETRE_JUGE_COMM) de la PC ou de la prevention (<paramref name="porteur"/> : PRCLL ou PREVE),
    /// numerotes par fonction.</summary>
    private static async Task EcrireOrganesAsync(GesteEnCours geste, string porteur, int id, List<Organe> organes, List<JugePc> juges, CancellationToken ct)
    {
        foreach (var groupe in organes.GroupBy(o => o.Fonction))
        {
            short ordre = 0;
            foreach (var o in groupe)
                await InsererAsync(geste, "v2.GERER_PC", "GRRPC_ID_GRRPC", new Dictionary<string, object?>
                {
                    ["GRRPC_ID_MNDPC"] = o.IdMandataire, ["GRRPC_ID_" + porteur] = id, ["GRRPC_NUM_ORDRE"] = ++ordre, ["GRRPC_FONCTION_PC"] = o.Fonction,
                    ["GRRPC_CODE_MISSION"] = o.Mission, ["GRRPC_FIN_MISSION"] = false,
                }, ct);
        }
        foreach (var groupe in juges.GroupBy(j => j.Fonction))
        {
            short ordre = 0;
            foreach (var j in groupe)
                await InsererAsync(geste, "v2.ETRE_JUGE_COMM", "ETJCM_ID_ETJCM", new Dictionary<string, object?>
                {
                    ["ETJCM_ID_JUG"] = j.IdJuge, ["ETJCM_ID_" + porteur] = id, ["ETJCM_FONCTION_PC"] = j.Fonction, ["ETJCM_FIN_MISSION"] = false,
                    ["ETJCM_NUM_ORDRE"] = ++ordre,
                }, ct);
        }
    }

    /// <summary>Les chiffres (CHIFFRES_PC, en EUR, une ligne seulement si l'agent en saisit) et la note (NOTE_PROCEDURE, ordre 1, date du jour)
    /// de la PC ou de la prevention (<paramref name="porteur"/>).</summary>
    private static async Task EcrireChiffresEtNoteAsync(GesteEnCours geste, string porteur, int id, (decimal? Ca, int? Effectif) chiffres, string note,
                                                       CancellationToken ct)
    {
        if (chiffres.Ca is not null || chiffres.Effectif is not null)
            await InsererAsync(geste, "v2.CHIFFRES_PC", "CHFPC_ID_CHFFP", new Dictionary<string, object?>
            {
                ["CHFPC_ID_" + porteur] = id, ["CHFPC_CHIFFRE_AFFAIRE"] = chiffres.Ca, ["CHFPC_SALARIES_OUVERTURE"] = chiffres.Effectif, ["CHFPC_MONNAIE"] = "EUR",
                ["CHFPC_POURSUITE_ACTIVITE"] = false, ["CHFPC_COMITE_ENTREPRISE"] = false, ["CHFPC_DELEGUES_PERSONNEL"] = false,
                ["CHFPC_DEMANDE_LJ"] = false, ["CHFPC_COMITE_CREANCIER"] = false,
            }, ct);
        if (note.Length > 0)
            await InsererAsync(geste, "v2.NOTE_PROCEDURE", "NTPRC_ID_NTPRC", new Dictionary<string, object?>
            {
                ["NTPRC_ID_" + porteur] = id, ["NTPRC_NUM_ORDRE"] = (short)1, ["NTPRC_DATE"] = geste.Maintenant.Date, ["NTPRC_TEXTE_NOTE"] = note,
                ["NTPRC_DIFFUSABLE"] = false,
            }, ct);
    }

    private static IssueGeste RougeChamp(string etape, string champ, string motif) => IssueGeste.Refuser(motif, [IssueGeste.Champ(etape, champ, motif)]);

    // ------------------------------------------------------------ LA PREVENTION (mode NPR ; lot 8, plan-0b5d53ce, 03/12/2026)
    // fix-ok: ajout, pas un correctif -- la prevention etait refusee « non reprise » ; elle s'ecrit ici (PROC_NPC.cs:96-144).

    /// <summary>
    /// LA PREVENTION (PROC_NPC mode NPR, PROC_NPC.cs:96-144) : les etapes « Procédure collective », événements PC et notification sont cachees
    /// (:98-104, :130) ; la facture n'est pas faite (:133-136, MetierFacture = false). Controles avant toute ecriture : le debiteur et le nom
    /// (Nom de l'affaire obligatoire, OPE_PREVENTION.Designer.cs:149), le type (:240, obligatoire), l'adresse de la prevention (OPE_PREVENTION.cs:
    /// 410-418, au mot pres), les organes (actifs, du repertoire), la categorie juridique (CATEGORIE_JURIDIQUE), les chiffres et les evenements
    /// (codes connus). Puis CreationPcV2.CreerPreventionAsync, les organes (GERER_PC.GRRPC_ID_PREVE, ETRE_JUGE_COMM.ETJCM_ID_PREVE), les
    /// chiffres (CHFPC_ID_PREVE), la note (NTPRC_ID_PREVE) et les evenements (EVNPR_ID_PREVE ; Prevention.Sauve, Prevention.cs:2405-2496).
    /// </summary>
    private static async Task<IssueGeste> JouerPreventionAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        static IssueGeste Rouge(string etape, string champ, string motif) => IssueGeste.Refuser(motif, [IssueGeste.Champ(etape, champ, motif)]);

        // Ce qui n'est pas une prevention : l'etape « Procédure collective » (sauf debiteur et nom), les organes de PC, la notification, la facture.
        foreach (var champ in new[] { ChampNature, ChampDate, ChampJuridiction })
            if (S(EtapeProcedure, champ).Length > 0)
                return Rouge(EtapeProcedure, champ, $"« {EtapeProcedure} › {champ} » ne se saisit pas pour une prévention (étape « Procédure collective » " +
                                                    $"cachée en mode NPR, PROC_NPC.cs:98-100) : sa date se saisit dans « {EtapePrevention} › {ChampOuverture} ».");
        foreach (var champ in new[] { ChampMandataire, ChampAdministrateur, ChampMission, ChampLiquidateur, ChampJuge, ChampJugeSuppleant })
            if (S(EtapeOrganes, champ).Length > 0)
                return Rouge(EtapeOrganes, champ, $"« {champ} » est un organe de procédure collective : une prévention a un conciliateur, un mandataire " +
                                                  "ad hoc et un juge chargé de la prévention.");
        foreach (var champ in new[] { ChampNotification, ChampDecision, ChampMotif })
            if (S(EtapeNotification, champ).Length > 0)
                return Rouge(EtapeNotification, champ, "Une prévention n'a pas de notification CFEC (étape cachée en mode NPR, PROC_NPC.cs:130).");
        foreach (var cle in FacturationV2.Saisies)
            if (geste.Demande.Valeurs.TryGetValue(cle, out var v) && !string.IsNullOrWhiteSpace(v))
                return Rouge(FacturationV2.Etape, cle[(FacturationV2.Etape.Length + 3)..],
                    "Une prévention ne se facture pas à sa création (PROC_NPC.cs:136 : MetierFacture = false) : laisser la facturation vide.");

        foreach (var champ in new[] { ChampDebiteur, ChampNom })
            if (S(EtapeProcedure, champ).Length == 0)
                return champ == ChampNom ? await NomVideAsync(geste, S(EtapeProcedure, ChampDebiteur), ct)
                                         : Rouge(EtapeProcedure, champ, Obligatoire($"{EtapeProcedure} › {champ}"));
        if (S(EtapePrevention, ChampTypePrevention).Length == 0)
            // Exige pour une prevention seulement (la case NPR cochee) : un champ toujours exige a l'ecran bloquerait la creation d'une PC.
            return Rouge(EtapePrevention, ChampTypePrevention, "Le type de prévention est obligatoire pour créer une prévention " +
                                                               "(Type Prévention, OPE_PREVENTION.Designer.cs:240).");
        var type = TypesPrevention.FirstOrDefault(t => t.Libelle == S(EtapePrevention, ChampTypePrevention)).Code;
        if (type is null)
            return Rouge(EtapePrevention, ChampTypePrevention, $"« {S(EtapePrevention, ChampTypePrevention)} » n'est pas un type de prévention " +
                                                               $"({string.Join(", ", TypesPrevention.Select(t => t.Libelle))}).");
        var ouvertureSaisie = S(EtapePrevention, ChampOuverture);
        var ouverture = ouvertureSaisie.Length > 0 ? Date(ouvertureSaisie) : null;
        if (ouvertureSaisie.Length > 0 && ouverture is null)
            return Rouge(EtapePrevention, ChampOuverture, $"« {EtapePrevention} › {ChampOuverture} » : date illisible ({ouvertureSaisie}).");
        var categorie = S(EtapePrevention, ChampCategorie) is { Length: > 0 } c ? c : null;
        if (categorie is not null && (await EditionsV2.ColonnesAsync(geste, "v2.CATEGORIE_JURIDIQUE", ct)).Contains("R_CATEGORIEJ_VALEUR"))
        {
            await using var r = await geste.LireAsync("SELECT 1 FROM v2.CATEGORIE_JURIDIQUE WHERE R_CATEGORIEJ_VALEUR = @c", ct, new SqlParameter("@c", categorie));
            if (!await r.ReadAsync(ct))
                return Rouge(EtapePrevention, ChampCategorie, $"« {categorie} » n'est pas une catégorie juridique de la base du greffe (CATEGORIE_JURIDIQUE).");
        }
        var numero = S(EtapeProcedure, ChampDebiteur).Replace(" ", "", StringComparison.Ordinal);
        if (await CreationPcV2.DebiteurAsync(geste, numero, ct) is not { } debiteur)
            return Rouge(EtapeProcedure, ChampDebiteur, CreationPcV2.DebiteurIntrouvable(numero));
        if (await CreationPcV2.AdressePreventionAsync(geste, debiteur, ct) is not { } adresse)
            return Rouge(EtapeProcedure, ChampDebiteur, "L'adresse de la prévention n'est pas renseignée. Veuillez saisir au moins un établissement avec une adresse.");

        var organes = new List<Organe>();
        foreach (var (champ, fonction) in new[] { (ChampConciliateur, "CON"), (ChampMandataireAdHoc, "MAH") })
            foreach (var abrege in Liste(S(EtapeOrganes, champ)))
            {
                if (await DepotsPcV2.MandataireActifAsync(geste, abrege, ct) is not { } idM)
                    return Rouge(EtapeOrganes, champ, $"Aucun mandataire actif n'a l'abrégé « {abrege} » dans le répertoire du greffe (MANDATAIRE_PC).");
                organes.Add(new Organe(fonction, idM, abrege, null));
            }
        var juges = new List<JugePc>();
        foreach (var abrege in Liste(S(EtapeOrganes, ChampJugePrevention)))
        {
            if (await DepotsPcV2.JugeActifAsync(geste, abrege, "JCP", ct) is not { } idJ)
                return Rouge(EtapeOrganes, ChampJugePrevention, $"Aucun juge actif n'a l'abrégé « {abrege} » comme juge chargé de la prévention (JUGE).");
            juges.Add(new JugePc("JCP", idJ, abrege));
        }
        var (chiffres, refusChiffres) = LireChiffres(geste);
        if (refusChiffres is not null) return refusChiffres;
        var (survenus, aVenir, refusEvenements) = await LireEvenementsAsync(geste, prevention: true, ct);
        if (refusEvenements is not null) return refusEvenements;

        // L'ecriture.
        var saisie = new CreationPcV2.PreventionSaisie(debiteur, S(EtapeProcedure, ChampNom), type, ouverture, categorie);
        var (prv, refusPrv) = await CreationPcV2.CreerPreventionAsync(geste, saisie, adresse, ct);
        if (prv is null) return IssueGeste.Refuser(refusPrv!);
        var traces = new List<TraceGeste> { CreationPcV2.TracePrevention(prv, saisie) };
        await EcrireOrganesAsync(geste, "PREVE", prv.Id, organes, juges, ct);
        await EcrireChiffresEtNoteAsync(geste, "PREVE", prv.Id, chiffres, S(EtapeNote, ChampNote), ct);
        var idSurvenus = new List<int>();
        foreach (var e in survenus) idSurvenus.Add((await DepotsPcV2.EcrireSurvenuAsync(geste, prv.Id, e.Code, e.Date, ct, DepotsPcV2.PorteurPrevention)).Id);
        foreach (var (code, maxi) in aVenir) await DepotsPcV2.EcrireAVenirAsync(geste, prv.Id, code, maxi, ct, DepotsPcV2.PorteurPrevention);
        // Les editions des evenements survenus de la prevention (le calcul unique, lot 20 : maquettes « P », liste de la prevention).
        var contextePrv = await DepotsPcV2.ContextePreventionAsync(geste, new DepotsPcV2.Pc(prv.Id, prv.Numero, saisie.NomAffaire, Forfait: false), ct);
        var bilans = new List<EditionsEvenement.Bilan>();
        foreach (var idSurvenu in idSurvenus)
            bilans.Add(await EditionsEvenement.CreerPcAsync(geste, prv.Demande.Id, prv.Demande.Numero, prv.Id, prevention: true, contextePrv, idSurvenu, ct));
        // Les mots directeurs de la prevention, a la validation de l'etape « Prévention » (OPE_PREVENTION.cs:523-529).
        var motsPrv = await MotsDirecteursV2.GenererPreventionAsync(geste, prv.Id, ct);
        traces.Add(new TraceGeste("affaire", $"les mots directeurs de la prévention {prv.Numero}", motsPrv.Id.ToString(CultureInfo.InvariantCulture), "a cree",
            null, new { Mots = motsPrv.Apres }));

        var client = prv.ClientExistant ? $"client existant {prv.Abrege}" : $"client compte {prv.Abrege} créé";
        var message = $"Prévention {prv.Numero} enregistrée dans la base du greffe pour {saisie.NomAffaire} ({debiteur.Numero}, " +
                      $"{TypesPrevention.First(t => t.Code == type).Libelle.ToLowerInvariant()}), {client} et son tiers payeur ; " +
                      $"{prv.Etablissements} établissement{(prv.Etablissements > 1 ? "s" : "")} et {prv.Dirigeants} dirigeant{(prv.Dirigeants > 1 ? "s" : "")} recopiés du débiteur";
        if (organes.Count + juges.Count > 0)
            message += " ; organes " + string.Join(", ", organes.Select(o => $"{o.Abrege} ({o.Fonction})").Concat(juges.Select(j => $"{j.Abrege} ({j.Fonction})")));
        if (chiffres.Ca is not null || chiffres.Effectif is not null) message += " ; chiffres enregistrés";
        if (S(EtapeNote, ChampNote).Length > 0) message += " ; note enregistrée";
        if (survenus.Count + aVenir.Count > 0)
            message += $" ; {survenus.Count} événement{(survenus.Count > 1 ? "s" : "")} survenu{(survenus.Count > 1 ? "s" : "")} et {aVenir.Count} à venir saisis";
        message += " ; sans facture (une prévention ne se facture pas à sa création)." + EditionsEvenement.Message(bilans);
        return IssueGeste.Ecrit(message, [prv.Demande.Id.ToString(CultureInfo.InvariantCulture)], [.. traces]);
    }

    /// <summary>
    /// LA FACTURE de la creation (PROC_NPC.cs:88-92 : MetierFacture = !PRCLL_FORFAIT_FACTURE ; type de facturation NPC) : les articles CEP_ARTICLE
    /// « P » de chaque evenement survenu (OPE_EVENEMENT.DoGenererLesArticles, :1780-1793), dans l'ordre de saisie, a la date de reference de la PC,
    /// au compte PC (FacturationV2) ; « Sans facture » coche, ou aucun article : pas de facture.
    /// </summary>
    private static async Task<(FacturationV2.Facturation? Facturation, int? IdClientCree, string SansFacture, IssueGeste? Refus)> FacturerAsync(
        GesteEnCours geste, DepotsPcV2.Pc pc, DemandeCreee demande, IEnumerable<string> codes, CancellationToken ct)
    {
        if (geste.Valeur(FacturationV2.Etape, DepotsPcV2.ChampSansFacture) is "true" or "1" or "oui" or "Oui")
            return (null, null, "sans facture (« Sans facture » coché)", null);
        var p = await DepotsPcV2.ContexteAsync(geste, pc, ct);
        var articles = new List<FacturationV2.ArticleDemande>();
        if ((geste.Valeur(FacturationV2.Etape, FacturationV2.ChampArticles) ?? "").Trim().Length == 0)
        {
            foreach (var code in codes)
            {
                var (calcules, refus) = await DepotsPcV2.ArticlesAsync(geste, code, p, ct);
                if (calcules is null) return (null, null, "", FacturationV2.Erreur(FacturationV2.ChampArticles, refus!));
                articles.AddRange(articles.Count == 0 ? calcules : calcules.Select(a => a with { Commentaire = null }));
            }
            if (articles.Count == 0) return (null, null, "sans facture (aucun article à facturer sur les événements saisis)", null);
        }
        var (preparation, refusPrep) = await FacturationV2.PreparerAsync(geste, null, "NPC", articles, p.DateReference, inpi: false, ct, clientParDefaut: pc.IdClient);
        if (preparation is null) return (null, null, "", refusPrep);
        var (f, cree, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
            new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
        return f is null ? (null, null, "", IssueGeste.Refuser(refusEcriture!)) : (f, cree, "", null);
    }

    private static IEnumerable<string> Liste(string texte)
        => texte.Split(['\n', ';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>La notification CFEC <paramref name="id"/> qui attend le greffe (etat 1, sans demande) ; null sinon.</summary>
    internal static async Task<Notif?> NotificationAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT DMTNTF_ID_DMTNTF, DMTNTF_TYPE_NOTIF, DMTNTF_SIREN, DMTNTF_REFERENCE_FORMALITE FROM v2.DEMAT_NOTIF
            WHERE DMTNTF_ID_DMTNTF = @n AND DMTNTF_ETAT_TRAITEMENT = '1' AND DMTNTF_ID_DMND IS NULL
            """, ct, new SqlParameter("@n", id));
        return await r.ReadAsync(ct)
            ? new Notif(id, FormeLigne.Texte(r, "DMTNTF_TYPE_NOTIF").Trim(), FormeLigne.Texte(r, "DMTNTF_SIREN").Trim(), FormeLigne.Texte(r, "DMTNTF_REFERENCE_FORMALITE").Trim())
            : null;
    }

    /// <summary>OPE_NOTIF_JUD_INFO._ValidationSauverDematNotif (:149-170) : etat 2 « Traité par le greffe », date de traitement, demande ; le motif
    /// d'un rejet.</summary>
    internal static Task TraiterNotificationAsync(GesteEnCours geste, Notif n, int idDemande, string? motif, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE v2.DEMAT_NOTIF SET DMTNTF_ETAT_TRAITEMENT = '2', DMTNTF_DATE_TRAITEMENT_RIG = @maintenant, DMTNTF_ID_DMND = @d,
                   DMTNTF_MOTIF_REJET = COALESCE(@motif, DMTNTF_MOTIF_REJET)
            WHERE DMTNTF_ID_DMTNTF = @n
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@d", idDemande),
            new SqlParameter("@motif", (object?)motif ?? DBNull.Value), new SqlParameter("@n", n.Id));

    /// <summary>
    /// LE REFUS D'UNE NOTIFICATION (PROC_NPC.DoValider → Refuser, :161-167 ; OPE_NOTIF_JUD_INFO.cs:151-156) : la demande NPC refusee (O), son nom
    /// complete de « Notification <type> pour le siren <siren> rejeté (Référence formalitée : <ref>) », la notification traitee avec son motif ;
    /// aucune PC. Le motif est exige (ult_textMotifRejet).
    /// </summary>
    private static async Task<IssueGeste> RefuserNotificationAsync(GesteEnCours geste, Notif n, string motif, CancellationToken ct)
    {
        if (motif.Length == 0)
            return IssueGeste.Refuser(Obligatoire($"{EtapeNotification} › {ChampMotif}"),
                [IssueGeste.Champ(EtapeNotification, ChampMotif, "Le motif du rejet est obligatoire pour refuser la notification.")]);
        var (demande, refus) = await CreerDemandeAvecArriveeAsync(geste, "NPC", "O", ct); // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande NPC creee ici n'avait ni arrivee ni ligne du rapport (CreationV2.cs:386)
        if (demande is null) return IssueGeste.Refuser(refus!);
        var nom = $"Notification {n.Type} pour le siren {n.Siren} rejeté (Référence formalitée : {n.Reference})";
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NOM = @nom WHERE DMND_ID_DMND = @d", ct,
            new SqlParameter("@nom", nom.Length > 255 ? nom[..255] : nom), new SqlParameter("@d", demande.Id));
        await TraiterNotificationAsync(geste, n, demande.Id, motif, ct);
        return IssueGeste.Ecrit($"Notification CFEC n° {n.Id} refusée : demande {demande.Numero} refusée (« {nom} »), motif « {motif} » ; aucune procédure créée.",
            [demande.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("affaire", $"la notification CFEC n° {n.Id}", n.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = "1" }, new { Etat = "2", Demande = demande.Numero, Motif = motif }));
    }
}

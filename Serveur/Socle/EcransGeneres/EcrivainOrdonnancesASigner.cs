using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurOrdonnancesASigner;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Ordonnances à signer » (PROC_ORDOSIGN) : « Signer la sélection » rend les decisions cochees et ECRIT ce que RIG v2 ecrit a la
/// signature, dans la base du greffe. Mode d'emploi : EcrivainEcran.cs ; la liste et sa regle d'etat : LecteurOrdonnancesASigner.cs.
/// Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_ORDOSIGN\ETP_ORDONNANCES\OPE_LISTE_ORDONNANCES.cs (proc_ordosign.md, Detail
/// OPE). Cocher « DJ_RENDUE » puis Valider : la generation (_DoGenererLignesEditionStandard, :2581-2960), puis la sauvegarde
/// (_DoSauver, :3311-3402). Par ordonnance cochee, dans l'ordre de RIG v2 :
///   1. LA DECISION -- la date de la cellule DATE_DJ de SA ligne, pre-remplie par la date prevue (DCJDC_DATE_PREVUE, :1000-1002), que l'agent
///      change, le jour sans date prevue (_date_choix_utilisateur, :134, :1671-1674) ; posee si DCJDC_DATE est vide (:2705) ; le numero de
///      minute « Numerotation.Generer(R_TYPEDECISI_NUM_REPERTOIRE, annee, quantieme) » de CETTE date s'il manque et que le type a une serie
///      (:2706-2708, :3324-3327) -- en V3 num.Attribuer, dans la transaction du geste. L'evenement et la formule executoire restent au jour
///      de la signature (:2540, :3655) ; le changement de juge, la mesure et le coffre suivent la date de la decision ;
///   2. L'EVENEMENT DE PROCEDURE du type de decision (R_TYPEDECISI_CODE_EVE_PRO, :2690) : _DoGenererEvenementsProcedure (:2538-2579) --
///      le survenu du jour sur l'instance, s'il n'y en a pas deja un du meme code ce jour (:2546-2551), et son futur
///      (AddEvenementProcedureSurvenu cree le futur, IEntiteJudiciaire.cs:132-152) : EvenementsProcedureV2.SurvenuAsync (lot 7) ;
///   3. SES EDITIONS (evePRo.CreateDemandeEdition, :2849 ; EvenementProcedure.cs:2607-2690) : le calcul unique d'EditionsEvenementV2
///      (lot 20 du plan-0b5d53ce, 04/12/2026) avec TOUS les destinataires de l'instance -- parties, leurs mandataires ET destinataires
///      institutionnels --, les envois LS, LR, LRAR et leurs imprimes, RMP, coffre, courriel, les files d'impression et les lots Amitel ;
///      puis le decoupage PAR DESTINATAIRE (DecouperDemandeEditionParDestinataire, :2850-2852) et L'ORDRE de RIG v2 (Ordonner, :2911-3060 :
///      demandeurs, defendeurs, intervenants avec copie de la decision, puis le reste ; DMNED_NUM_ORDRE_GROUPE de 1 en 1 sur toute la
///      selection) ; une ligne v2.DEMANDE_EDITION par destinataire, phase C, sur la demande de l'instance, comme RIG_DEV (DEMANDE_EDITION
///      4422843 a 4422849 de la demande D2607601113, 4436486 a 4436493 de D2627700031) ; une maquette que la V3 ne reprend pas REFUSE le
///      geste avec son nom (pas d'edition ecrite en silence : EditionsEvenementV2.cs, en tete) ;
///   4. LES MESURES LIEES (_DoSauver, :3365-3387) : pour chaque decision de l'instance dont le type porte une mesure liee
///      (R_TYPEDECISI_TYPE_MESURE_LIE), sa premiere mesure, creee sinon (DecisionJudiciaire.AddMesure, DecisionJudiciaire.cs:1075-1085 ;
///      Mesure.CreateMesure, Mesure.cs:488-496 : numero source GUID, rang 1, type ; l'instance, :3370), ouverte a la date de la decision
///      (:3379) et numerotee JMEXP de son annee si elle n'a pas de numero (:3380-3382) ;
///   5. LA DEMANDE de l'instance (Instance.CreateAndLockDemande(false, « ORDOSIGN »), Instance.cs:4718-4730 ; nommee du nom courant de
///      l'instance, :2681-2683) : ses numeros = le role, puis les minutes et les mesures de l'instance (:3361-3384), le dossier de la PC
///      ou de la prevention liee (DossierDemandeAddSequenceurLie, Instance.cs:4761-4767), sa demande mere (:3390), validee (:3391) ;
///      la demande mere est celle du processus, « Décision rendue » ou « Décisions rendues (n) » (:3348-3349) ;
///   6. LES COURRIELS -- le numero de minute a l'adresse du reglage REDA_MAIL_NUM_MINUTE_TO (Outils.GestionEnvoiMailMinuteAttributionOu-
///      Annulation, :3334 ; JUDICIAIRE\Fonctions diverses\Outils.cs:200-222) et la confirmation « Traitement de votre dossier concernant une
///      ordonnance » si MAIL_AUTO_ORDOSIGN vaut 1, son defaut (:3396-3401) : SIMULES, rien ne sort du poste ; le message le dit.
/// CONTROLES, avant toute ecriture, dans l'ordre de RIG v2 (un seul refus et rien n'est ecrit, pas meme pour les autres lignes) :
///   1. un geste connu, au moins une ordonnance cochee ;
///   2. chaque ordonnance est dans la liste a signer (une case de la recherche la charge, DCJDC_DATE IS NULL) ;
///   3. « Juge RCS » (4e passage du lot 10, 03/12/2026) : signe par le meme chemin -- sa generation (_DoGenererLignesEditionJugeRCS,
///      :1989-2537, choisie par _traitement, :1965) est la generation standard SANS ce qui suppose une PC ou une prevention (verrou de la
///      PC, :2639-2679 ; evenement de la PC, _DoGenererEvenementsProcedure ; changement de juge ; editions de la PC) et sans
///      l'exemption SURV_NO_FACT_BY_TYPE_DEC : une instance RC n'a ni PC ni prevention (_ChargerRC, :770-805), la V3 n'en lit donc
///      aucune ; le meme depot RCS induit (CreerDepotInduitOPE, :2181) ; le controle PROAG reste aux cases OP (:1237) ;
///   4. le verrou de RIG v2 sur l'instance (_DemandeEnCours, :1597-1602), au message de VerrouDemandeV2 ;
///   5. la date (_DoVerifierDate, :1161-1195) : si un numero de minute de 10 caracteres existe deja, la date doit tomber le jour qu'il
///      encode (_VerifierNumMinute, :1197-1214) ; sinon elle doit etre comprise entre la date de saisine du greffe et le jour ;
///   5b. les controles de la case « Décision rendue » (CocherAsync, lot 10 du plan-0b5d53ce) : le chef de demande PROAG d'une OP qui
///      depose un DPR, l'evenement « avec dépôt » que l'ORDOSIGN ne gere pas, le nombre d'intervenants factures -- la ligne en rouge ;
///      et l'alerte « ne pourra donc pas être imprimée » d'une ordonnance sans type ou sans evenement (:1613-1625) : RIG v2 la fait
///      confirmer, la V3 signe et la redit dans son message ;
///   6. ce que la signature intercale entre les editions, lu avant toute ecriture (IntercaleesAsync, lot 20 du plan-0b5d53ce, 3e passage) :
///      la piece numerisee de l'ordonnance (VIDIGED_INDEX de la decision : _NouvellePieceNumerisee, :3567-3587 -- une piece sans GUID
///      VidiGED refuse), la copie executoire du premier demandeur (_nouvellePieceFormuleExecutoire, :3651-3687 : le PDF relu dans VidiGED
///      -- un document illisible refuse --, revetu de la formule et du sceau, TitreExecutoireV2), la facture (:2730-2841 : aucune pour une
///      injonction des surveillances payee au depot, FT 18040 ; la REEDITION LOT2_FACTURE de la derniere demande facturee de l'affaire ;
///      des articles tarifes non factures : refus, voir NON REPRIS) ; l'evenement de la PC ou de la prevention liee
///      (R_CODEEVEPRO_CODE_EVE_PRO_PC, :2554-2574), refuse ici jusqu'au 4e passage du lot 20, s'ecrit avec ses editions (point 10) ;
///   6b. « OP (changement de juge) » (3e passage du lot 10, 03/12/2026) : les controles de la validation de RIG v2 (DoVerifier, :1767-1810,
///      au mot pres : aucun ou plusieurs changements en attente, deja traite, PC introuvable, juge a remplacer absent, en double ou d'une
///      autre fonction, nouveau juge deja present), la ligne en rouge.
/// Traces : famille « affaire », « a modifie », la date de decision, le numero de minute, et ce que la signature a ecrit.
///
///   7. LE DEPOT RCS INDUIT (lot 10 du plan-0b5d53ce ; :2884-2902, Instance.CreerDepotInduitOPE, Instance.cs:5008-5130) : pour une
///      ordonnance d'un type accepte dont le code affaire porte un processus de depot (CODE_AFFAIRE -> CODE_EVENEMENT_RCS ->
///      PARAMETRAGE_OP_RCS ; RIG_DEV : OPRAG -> TASS -> DPR, OPNC* -> DAS), sur le dossier RCS du premier demandeur, si l'instance n'a pas
///      deja son action du registre : la demande validee « <designation> - <processus> suite à OPE n° <role> », l'action RA1 rattachee a
///      l'instance, le depot (DPR : categorie P, serie RA4 ; DAS : celles du depot d'actes saisi, DepotsRcsV2), son evenement RCS (hors DPR :
///      date d'effet, objet de depot et texte « <libelle developpe du code> du <date> », EvenementRcs.GetTexteEvenement), ses pieces par
///      defaut (ABREGE_PIECE_DEFAUT ; hors DPR, leur description « <libelle de l'abrege> du <date> », ActeDepose.GetDescription), la prorogation d'un DPR (l'exercice clos a la 1re date du chef PROAG, AGO a la 2e), le
///      certificat de depot au demandeur et le Kbis d'un DPR ; l'action deja posee sur un AUTRE dossier : l'alerte de RIG v2, sans depot.
///      Compare au DPR D2607800751 de RIG_DEV (03/12/2026) : memes tables, memes valeurs (PROC_ORDOSIGN.gestes, bloc du depot induit) ; le
///      DAS (OPNC*) au banc (PROC_ORDOSIGN.gestes, bloc du DAS induit), texte et description au format du code de RIG v2 ;
///   8. LE CHANGEMENT DE JUGE-COMMISSAIRE (« OP (changement de juge) », :2786-2798, :3338-3345 ; la demande en attente est posee par
///      PROC_CHJCM de RIG v2 -- « Changer le juge-commissaire » est retire de la V3 le 03/12/2026, main 4beff5fb) : l'ancien juge finit sa mission a la date de la decision, le nouveau la
///      commence a la meme fonction, la PC renumerote ses juges (ListeJuges_PC, ProcedureCollective.cs:2170-2203), le changement en attente
///      recoit la date et l'auteur de la signature. Compare a RIG_DEV (ETRE_JUGE_COMM_EN_ATTENTE 1800 a 1802) et joue sur la copie de dev
///      (2026OP01717, 03/12/2026) : memes colonnes, memes valeurs ;
///   9. LA COLONNE LRAR (saisie « LRAR » de l'action, :1608-1611, :2692-2696) : pour une OP des affaires IPCADSO, IPCAD, IPNAVSO, la
///      signature prend l'evenement « <code>LR » du type (CODE_EVE_PRO.GetLREvePro) ; cochee pour une autre ordonnance, la saisie et la
///      ligne passent en rouge.
///  10. L'EVENEMENT LIE DE LA PC OU DE LA PREVENTION (lot 20, 04/12/2026 ; _DoGenererEvenementsProcedure, :2554-2577) : le code PC du code de
///      l'evenement (R_CODEEVEPRO_CODE_EVE_PRO_PC) survenu le jour de la signature sur la PC ou la prevention de l'instance, lie a
///      l'evenement de l'instance (EVNPR_NUMERO_SOURCE_EP_LIE), sauf s'il l'est deja ; SES EDITIONS (:2862-2885) sur la liste de la PC ou de
///      la prevention (le calcul unique : EditionsEvenementV2.CalculerPcAsync), fusionnees a celles de l'instance avant l'ordre (:2887-2888) ;
///      les maquettes de l'instance elle-meme lisent aussi les acteurs de la PC liee (RecupDestEditLot2FROMInstance, :1240-1264). Le
///      changement de juge : une edition a la fonction changee ne va qu'au nouveau juge (:3038-3049), la facture va a la PC (:3079-3093).
///
/// NON REPRIS (nomme, avec sa cause ; chaque cas REFUSE la signature avec son nom, rien n'est ecrit en silence) :
///   - la facture des ARTICLES TARIFES non factures de l'affaire (controle 6 ; :2747-2770 : Facture.CreateFactureFromTarification et
///     RattacherEncaissementNonAffect, Facture.cs:154-233, qui reporte les encaissements en attente de l'affaire sur le client et annule
///     puis recree leurs ventilations) : ce report manque au socle de facturation (EcritureFactures.FacturerDemandeAsync ne touche pas
///     aux encaissements ; lot 22 des encaissements) -- RIG_DEV : 1 893 des 6 779 factures intercalees depuis 2025 sont creees le jour de la
///     signature, les 4 886 autres sont des reeditions, faites ;
///   - le tri que l'agent fait au tableau des editions de RIG v2 (PROC_TABLEAU_LOT_2) pour une PARTIE : la signature y pose une edition
///     par destinataire du calcul et l'agent retire ceux qui ne servent pas. Pour les destinataires INSTITUTIONNELS (tous les huissiers d'une
///     maquette « H,CFEC » : GetSpecifiquesActeursJudiciaires, DestinatairesEditionsLot2.cs:171-253, aucune regle n'en garde un seul), c'est
///     FAIT au lot 50 par la saisie « Destinataires retirés » (leurs codes ; RIG_DEV, D2607601113 : H_ROM 222-223 et H_MEZ 226-227 retires,
///     H_LAPORTE 224-225 garde) : leurs lignes ne sont pas posees, leurs numeros restent des trous. Une partie ne se retire pas ainsi (son
///     identifiant est un GUID, pas un code saisissable) : NOMME AU CHEF ;
///   - une 12e edition NON EXPLIQUEE SUR RIG_DEV, NI LIGNE SUPPRIMEE NI DESTINATAIRE EN PLUS (lot 50 du plan-0b5d53ce, 12/12/2026 ; SELECT
///     du chef conv-687 sur RIG_DEV, msg-477b95b2 et msg-b3ec7c51) : les 19 ORDOSIGN du 17/03/2026 (D2607601095 a D2607601113) gardent
///     chacune 7 numeros sur un pas d'exactement 12 (1-9 : 1,2,3,4,5,8,9 ... 217-225 : 217-221, 224, 225 ; la suivante commence 12 plus
///     loin) : RIG v2 a donne 12 numeros par ordonnance et l'agent en a retire 5 au tableau, les 6e-7e et les 10e a 12e. La 12e existe en
///     numero, jamais en ligne gardee : DEMANDE_EDITION_SUPPRIMEE n'a rien pour D2607601112 et D2607601113 ; la liste des destinataires
///     de l'instance 493187 (DESTINATAIRES_EDITIONS_LOT2 527530) n'a que ses 3 parties et leurs « AV », aucun huissier ni prefet de plus ;
///     l'evenement DCAAASTR15 a les 4 maquettes de la replique (CEP_EDITION 1985, 1986, 1987, 2049, relu le 04/12/2026). La V3 pose 11
///     lignes a la reedition : les 7 gardees et les 4 des huissiers H_ROM et H_MEZ retires par l'agent (point precedent). La demande porte
///     aussi 4 REEDITIONS sans numero du 22/11/2026 (DMNED 4447674 a 4447677). Ecartes par le code : une notification (2 numeros avec sa
///     piece, :3059-3066) ; le code-barre (EvenementProcedure.cs:3172-3215, avant les maquettes) ; le depot induit (Instance.cs:5008-5190 : il
///     faut un demandeur a dossier RCS) ; une 2e facture (dejaFacturee, :2955-2958) ; la piece au document interne (AucunePieceNumAjouter,
///     :3095-3102) ; un imprime LRAR (aucune maquette en LRAR) ; la copie executoire (deux exemplaires, :2919-2925) ;
///   - le coffre : RIG v2 l'ecrit a la signature (DMNED_ENVOI_AU_COFFRE = 1, _RemplirDemandeEditionEtAjouter :3608-3613) et le service
///     d'envoi au coffre le remet a 0 apres le depot (Batch\EditionLot2EnvoiCoffreFort\EnvoiCoffreFort.cs:104) : RIG_DEV montre 0 sur les
///     lignes deja deposees, la V3 pose 1 comme la signature ;
///   - l'orphelin GED de RIG v2 : _NouvellePieceNumerisee range une ligne GED_RIG pour l'exemplaire greffe meme quand le depot induit
///     n'est pas cree (:2896 ; GedRig.CreateGedRigFromVidiged sauve aussitot) ; la V3 ne range que les pieces qu'elle met en file ;
///   - une decision de l'instance sans date ne recoit ni date d'ouverture ni numero de mesure : RIG v2 y lirait une date vide (DBDateTime
///     nul) et numeroterait sur l'annee 1 -- la V3 ne l'ecrit pas (ecart voulu, nomme).
/// </summary>
// fix-ok: pas un correctif -- lot 20 du plan-0b5d53ce (04/12/2026) : la signature refusait « Le destinataire « D » de l'édition OS20LR »
// (PROC_ORDOSIGN.gestes, bloc 2000114) parce que EditionsEvenementV2 ne calculait que les institutionnels et ecrivait une ligne a liste,
// alors que RIG_DEV montre une ligne par destinataire, dans l'ordre des parties (DEMANDE_EDITION 4422843 a 4422849, 4436486 a 4436493).
internal sealed class EcrivainOrdonnancesASigner : IEcrivainEcran
{
    public string Procedure => "PROC_ORDOSIGN";
    public string Ecran => "Ordonnances à signer";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur, au mot pres (le bouton Valider de FORM_ORDOSIGN).</summary>
    internal const string Signer = "Signer la sélection";

    /// <summary>
    /// Le geste de la REEDITION (2e passage du lot 10, 03/12/2026) : les ordonnances SIGNEES que la recherche « N° rôle d'une ordonnance
    /// à rééditer » liste (_ChargerInstanceDejaSigne, OPE_LISTE_ORDONNANCES.cs:807-860), rejouees par la meme validation que la
    /// signature (_DoGenererLignesEditionStandard, :2581-3180) : la date et la minute deja posees restent (« if (dj.DCJDC_DATE.isNull) »,
    /// :2705 ; minute seulement si DCJDC_NUM_REPERTOIRE est vide, :2706), l'evenement du jour s'il n'y est pas deja, ses editions, la
    /// demande de l'instance ; le depot induit ne se refait pas (l'instance a deja son action du registre, Instance.cs:5012-5026) ; pas
    /// de courriel de confirmation (« if (_dejaSigne == false) », :3396). Controles de RIG v2 : une ordonnance NON signee refuse
    /// (« L'instance <role> n'est pas signée. », :856-857) ; toutes du meme type d'instance que la premiere (:824-835).
    /// </summary>
    internal const string Reediter = "Rééditer la sélection";

    internal static async Task<List<EditionsEvenementV2.Edition>> ComposerAsync(GesteEnCours geste,
        List<EditionsEvenementV2.Edition> lettres, List<PartieOrdre> parties, Ordre ordre, Intercalage intercalage, CancellationToken ct)
    {
        // fix-ok: la pièce et la facture copient le mode de la notification pendant Ordonner.
        await ReglerLrarAsync(geste, lettres, ct);
        return Ordonner(lettres, parties, ordre, intercalage);
    }

    private static bool NotificationLrar(EditionsEvenementV2.Edition e) =>
        e.Parametres.GetValueOrDefault("CODE_MAQUETTE") is { Length: > 0 } && EditionsEvenementV2.FileAmitel(e.Lot) && e.Parametres.GetValueOrDefault("MODE_ENVOI") == "LRAR";

    internal static async Task ReglerLrarAsync(GesteEnCours geste, IEnumerable<EditionsEvenementV2.Edition> editions, CancellationToken ct)
    {
        // EvenementProcedure.cs:3459 et DemandeEdition.cs:1235. Le réglage du greffe
        // prime sur le réglage commun. L'imprimé et les copies ne sont jamais des envois.
        var lettres = editions.Where(NotificationLrar).ToList();
        if (lettres.Count == 0) return;
        await using var reglage = await geste.LireAsync("""
            SELECT TOP (1) PARAM_VALEUR_BOOL FROM commun.RIG_PARAMETRE
            WHERE PARAM_NOM='MODE_ENVOI_LRAR_ACTIF'
              AND (PARAM_CODE_GREFFE IS NULL OR PARAM_CODE_GREFFE=(SELECT TOP (1) CodeGreffe FROM ref.InformationGreffe))
            ORDER BY PARAM_CODE_GREFFE DESC, PARAM_ID DESC
            """, ct);
        var actif = await reglage.ReadAsync(ct) && reglage[0] is true;
        foreach (var e in lettres)
        {
            // OPE_TABLOT2._CreerNumGroupe : une réédition ne part jamais à la mise sous pli.
            // RIG_DEV, 21 rééditions de lettres Premium : aucune n'a de lot ni de numéro postal. Une copie dans AMIJUD empêcherait
            // la plieuse de trouver toutes les pièces prêtes de l'original.
            var reedition = geste.Demande.Nom == Reediter || e.Colonnes.GetValueOrDefault("DMNED_ID_DMNED_REEDITEE") is not null;
            if (reedition) e.Lot = null;
            if (actif || reedition)
                e.Colonnes["DMNED_MODE_ENVOI"] = !reedition && geste.Demande.Nom == Signer && e.Impression
                    && e.Cible is { EstDocumentInterne: false } ? 64 : 0;
        }
    }

    internal static async Task<List<int>> DeposerEditionsAsync(GesteEnCours geste, int idDemande, string? numeroDemande,
        string numeros, List<EditionsEvenementV2.Edition> editions, Intercalage? intercalage, CancellationToken ct)
    {
        var ids = new Dictionary<EditionsEvenementV2.Edition, int>();
        foreach (var e in editions)
        {
            if (intercalage is not null && intercalage.Ged.TryGetValue(e, out var ranger))
                e.Colonnes["DMNED_NUM_DOCUMENT_EDITION"] = await ranger(geste, ct);
            var id = await EditionsEvenementV2.EcrireParDestinataireAsync(geste, idDemande, numeroDemande, numeros, e, ct);
            ids.Add(e, id);
            if (intercalage is not null && intercalage.Notifications.TryGetValue(e, out var lettre))
                await geste.EcrireAsync("""
                    INSERT INTO rec.AnnexeOrdonnance(IdNotification, IdEdition, Nature) VALUES(@lettre,@id,@nature)
                    """, ct, new("@lettre", ids[lettre]), new("@id", id), new("@nature", e == intercalage.FacturePlacee ? "Facture" : "Scan"));
        }
        return [.. ids.Values];
    }

    /// <summary>La saisie de la LIGNE (ModifierEnvois.cs, SaisiesDeLigne) : la colonne LRAR de RIG v2, comme sa date de decision
    /// (<see cref="DateDecision"/>) ; cle « libelle › id de la decision » (GesteEcran.Cle).</summary>
    internal const string Lrar = LecteurOrdonnancesASigner.Lrar;

    /// <summary>La saisie de l'action (ModifierEnvois.cs) : les codes des destinataires institutionnels que l'agent decoche au tableau des
    /// editions de RIG v2 apres la signature (PROC_TABLEAU_LOT_2 ; un huissier d'une maquette « H,CFEC », que RIG v2 pose pour tous). Leurs
    /// lignes ne sont pas posees et leurs numeros d'ordre restent des trous, comme dans RIG_DEV (D2607601113 : 222-223, 226-227). Lot 50.</summary>
    internal const string DestinatairesRetires = "Destinataires retirés";

    /// <summary>Le titre de l'etape des ordonnances (OPE_LISTE_ORDONNANCES.cs:444, « Liste des ordonnances à signer ») : RIG v2
    /// l'ecrit en tete du refus de _VerifierNumMinute.</summary>
    private const string TitreEtape = "Liste des ordonnances à signer";

    /// <summary>Le geste nomme dans un refus de ce que la V3 ne reprend pas (« faire la signature dans RIG v2 »).</summary>
    private const string Objet = "la signature";

    /// <summary>Ce que la signature lit de l'instance et du type de decision d'une ordonnance.</summary>
    private sealed record Contexte(EditionsEvenementV2.Instance Instance, string Nom, int? IdAffaire, int? IdPc, int? IdPrevention, string CodeEve,
                                   string CodePc, bool SansType, string CodeAffaire, int? CopiesFacturees, string LesNumeros)
    {
        /// <summary>Le numero de la procedure collective ou de la prevention de l'instance (PRCLL_NUM_PC, PREVE_NUM_PRV) ; vide sans elle.</summary>
        public string NumeroPorteur { get; init; } = "";
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var reedition = geste.Demande.Nom == Reediter;
        if (geste.Demande.Nom != Signer && !reedition) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune ordonnance cochée : rien n'est signé.");

        var jour = geste.Maintenant.Date;
        // Les destinataires que l'agent decoche au tableau des editions de RIG v2 (voir DestinatairesRetires) : chacun est un destinataire
        // institutionnel du greffe, en rouge sinon, AVANT toute ecriture.
        var retires = (geste.Demande.Valeurs.GetValueOrDefault(DestinatairesRetires) ?? "")
            .Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var code in retires)
            if (await CompteAsync(geste, "SELECT COUNT(*) FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_CODE = @a", code, ct) == 0)
            {
                var refusCode = $"« {code} » n'est pas un destinataire institutionnel du greffe (le code d'un huissier, de la préfecture...).";
                return IssueGeste.Refuser(refusCode, [new ChampEnErreur(DestinatairesRetires, refusCode)]);
            }
        var retiresVus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var editionsRetirees = 0;
        var reglages = await ReglagesAsync((sql, p) => geste.LireAsync(sql, ct, p), ct);
        var aSigner = new List<(Ordonnance O, Contexte C, DepotInduit? Induit, Intercalees X, DateTime Date)>();
        var changements = new Dictionary<int, ChangementJuge>();
        var sansEdition = new List<string>();
        (string Code, string Libelle)? typeReedite = null;
        foreach (var id in ids)
        {
            Ordonnance? o = null;
            if (int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                o = (await OrdonnancesAsync((sql, p) => geste.LireAsync(sql, ct, p), reglages, jour, 1, n, ct, signees: reedition)).Lignes.FirstOrDefault();
            if (o is null && reedition && n > 0
                && (await OrdonnancesAsync((sql, p) => geste.LireAsync(sql, ct, p), reglages, jour, 1, n, ct)).Lignes.FirstOrDefault() is { } nonSignee)
            {
                var refusNonSignee = $"L'instance {nonSignee.Role} n'est pas signée.";
                return IssueGeste.Refuser(refusNonSignee, [IssueGeste.Ligne(id, refusNonSignee)]);
            }
            if (o is null) return IssueGeste.Refuser(reedition ? $"Ordonnance signée introuvable ({id}) : cherchez-la par « {LecteurOrdonnancesASigner.CritereReedition} »."
                                                               : $"Ordonnance introuvable dans la liste à signer ({id}).");
            if (!reedition && o.Date is { } signee) return IssueGeste.Refuser($"L'ordonnance du rôle {o.Role} est déjà signée (décision du {FormeLigne.Date(signee)}).");
            if (reedition)
            {
                // Toutes du type d'instance de la premiere (:824-835), au libelle de ConvertType (:864-876).
                var type = await TypeInstanceAsync(geste, o.IdInstance, ct);
                typeReedite ??= type;
                if (type.Code != typeReedite.Value.Code)
                {
                    var refusType = $"Le premier élément est de type {typeReedite.Value.Libelle}, vous ne pouvez donc pas ajouter un type {type.Libelle} à la liste";
                    return IssueGeste.Refuser(refusType, [IssueGeste.Ligne(id, refusType)]);
                }
            }
            if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", DemandesRcs.Instance,
                    o.IdInstance.ToString(CultureInfo.InvariantCulture), ct) is { } verrou)
                return IssueGeste.Refuser(verrou);
            if (!reedition && o.IpEuropeenne) return IssueGeste.Refuser(RefusIpEuropeenne, [IssueGeste.Ligne(id, RefusIpEuropeenne)]);
            var (date, refusDate) = reedition ? (o.Date!.Value, null) : DateSaisie(geste, o, jour);
            if (refusDate is not null) return IssueGeste.Refuser(refusDate, [IssueGeste.Ligne(id, refusDate)]);
            var c = await ContexteAsync(geste, o, ct);
            if (geste.Demande.Valeurs.GetValueOrDefault(GesteEcran.Cle(Lrar, id))?.Trim() is "1" or "true" or "True" or "oui" or "Oui")
            {
                // La cellule LRAR n'est modifiable que pour ces affaires des cases OP (:1608-1611) ; cochee, l'evenement est « <code>LR »
                // s'il existe (CODE_EVE_PRO.GetLREvePro, CODE_EVE_PRO.cs:135-141 ; :2692-2696), celui du type sinon.
                if (!o.AdmetLrar)
                {
                    var refusLrar = $"La colonne LRAR ne se coche que pour une OP des affaires IPCADSO, IPCAD ou IPNAVSO : l'ordonnance du rôle {o.Role} ({(c.CodeAffaire.Length == 0 ? "sans code affaire" : c.CodeAffaire)}) ne l'admet pas.";
                    return IssueGeste.Refuser(refusLrar, [IssueGeste.Ligne(id, refusLrar)]);
                }
                if (c.CodeEve.Length > 0 && await CompteAsync(geste, "SELECT COUNT(*) FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @a", c.CodeEve + "LR", ct) > 0)
                    c = c with { CodeEve = c.CodeEve + "LR" };
            }
            // Les controles de la case « Décision rendue » (_CocherDecision, :1590-1665), sur la ligne de l'ordonnance.
            if (await CocherAsync(geste, o, c, ct) is { } refusCase) return IssueGeste.Refuser(refusCase, [IssueGeste.Ligne(id, refusCase)]);
            if (c.CodeEve.Length == 0)
                sansEdition.Add($"Attention : l'ordonnance : {o.Role} {(c.SansType ? "n'a pas de type de décision" : "n'a pas de code d'événement de procédure")} et ne pourra donc pas être imprimée.");
            // « OP (changement de juge) » : le changement en attente et le juge a remplacer, lus AVANT toute ecriture.
            if (o.Groupe == OpChangementJuge && !reedition)
            {
                var (changement, refusChangement) = await ChangementJugeAsync(geste, o, ct);
                if (refusChangement is not null) return IssueGeste.Refuser(refusChangement, [IssueGeste.Ligne(id, refusChangement)]);
                changements[o.Id] = changement!;
            }
            // Le depot RCS que la signature induit (Instance.CreerDepotInduitOPE), lu et controle AVANT toute ecriture.
            var (induit, refusInduit) = await DepotInduitAsync(geste, o, c, ct);
            if (refusInduit is not null) return IssueGeste.Refuser(refusInduit, [IssueGeste.Ligne(id, refusInduit)]);
            // La piece numerisee, la copie executoire et la facture que la signature intercale entre les editions (:2734-2841, :2911-3105),
            // lues et controlees AVANT toute ecriture.
            var (intercalees, refusIntercalees) = await IntercaleesAsync(geste, o, c, date, ct);
            if (refusIntercalees is not null) return IssueGeste.Refuser(refusIntercalees, [IssueGeste.Ligne(id, refusIntercalees)]);
            aSigner.Add((o, c, induit, intercalees!, date));
        }

        // La demande du processus, mere des demandes par instance (:3348-3349).
        var (idMere, numeroMere, refusMere) = await EditionsV2.DemandeProcessusValideeAsync(geste, "ORDOSIGN",
            aSigner.Count == 1 ? "Décision rendue" : $"Décisions rendues ({aSigner.Count})", ct);
        if (refusMere is not null) return IssueGeste.Refuser(refusMere);

        var traces = new List<TraceGeste>();
        var minutes = new List<string>();
        var editions = 0;
        var ordre = new Ordre();                                                                 // « int ordre = 1 » pour toute la selection (:2610)
        var mesures = new List<string>();
        var demandes = new List<string>();
        var depotsInduits = new List<string>();
        foreach (var (o, c, induit, x, date) in aSigner)
        {
            // 1. La decision : sa date, sa minute.
            await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_DATE = @date WHERE DCJDC_ID_DCJDC = @id AND DCJDC_DATE IS NULL", ct,
                new SqlParameter("@date", date), new SqlParameter("@id", o.Id));
            var minute = o.Minute;
            if (minute.Length == 0 && o.SerieMinute.Length > 0)
            {
                var numero = await geste.AttribuerNumeroAsync(new DemandeNumero(o.SerieMinute, date.Year, date.DayOfYear), ct);
                if (numero.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(numero.Numero))
                    return IssueGeste.Refuser($"Numéro de minute {o.SerieMinute} du rôle {o.Role} : {numero.Message ?? "aucun numéro donné"} (code {numero.Code}).");
                minute = numero.Numero;
                await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_NUM_REPERTOIRE = @minute WHERE DCJDC_ID_DCJDC = @id AND DCJDC_NUM_REPERTOIRE IS NULL", ct,
                    new SqlParameter("@minute", minute), new SqlParameter("@id", o.Id));
                minutes.Add(minute);
            }

            // 1b. Le changement de juge-commissaire (:2786-2798), avant les editions « pour que les destinataires des éditions soient à
            // jours » : l'ancien juge finit sa mission a la date de la decision, le nouveau la commence, a la meme fonction, au rang suivant
            // (Juge_PC.CreateJugePCForPC : ListeJuges_PCFiltre(fonction).Count() + 1) ; puis la date et l'auteur de la signature sur le
            // changement en attente (_DoSauver, :3338-3345).
            if (changements.TryGetValue(o.Id, out var chg))
            {
                await geste.EcrireAsync("UPDATE v2.ETRE_JUGE_COMM SET ETJCM_FIN_MISSION = 1, ETJCM_DATE_FIN = @d WHERE ETJCM_ID_ETJCM = @e", ct,
                    new SqlParameter("@d", date), new SqlParameter("@e", chg.IdAncien));
                var rang = await CompteAsync(geste, $"""
                    SELECT COUNT(*) FROM v2.ETRE_JUGE_COMM AS e JOIN v2.JUGE AS j ON j.JUG_ID_JUG = e.ETJCM_ID_JUG
                    WHERE e.ETJCM_ID_PRCLL = {chg.IdPc} AND e.ETJCM_FONCTION_PC = @a
                    """, chg.Fonction, ct) + 1;
                var idNouveau = await geste.InsererAsync("v2.ETRE_JUGE_COMM", "ETJCM_ID_ETJCM", new Dictionary<string, object?>
                {
                    ["ETJCM_ID_JUG"] = chg.IdJugeNouveau, ["ETJCM_ID_PRCLL"] = chg.IdPc, ["ETJCM_FONCTION_PC"] = chg.Fonction, ["ETJCM_NUM_ORDRE"] = (short)rang,
                    ["ETJCM_DATE_DEBUT"] = date, ["ETJCM_FIN_MISSION"] = false,
                }, ct);
                // La sauvegarde de la PC relit ListeJuges_PC, qui RENUMEROTE ses juges (ProcedureCollective.cs:2170-2203) : ceux d'une fonction
                // contenue dans « JCT/JC », en mission d'abord puis en fin de mission, 1, 2, 3... ; de meme ceux d'une fonction contenue dans
                // « JCS » (un JC, contenu dans les deux, garde le second rang), dans l'ordre de la liste chargee (jointure JUGE, fonction
                // decroissante, rang, id, :2209) ou le nouveau juge est ajoute en dernier. RIG_DEV (ETRE_JUGE_COMM_EN_ATTENTE 1800 a 1802,
                // signes le 04/06/2025) : le nouveau juge au rang 1, l'ancien, en fin de mission, au rang 2.
                await geste.EcrireAsync("""
                    WITH r AS (
                        SELECT e.ETJCM_ID_ETJCM, e.ETJCM_FONCTION_PC AS f,
                               ROW_NUMBER() OVER (PARTITION BY CASE WHEN CHARINDEX(e.ETJCM_FONCTION_PC, 'JCT/JC') > 0 THEN 1 ELSE 0 END
                                                  ORDER BY e.ETJCM_FIN_MISSION, CASE WHEN e.ETJCM_ID_ETJCM = @n THEN 1 ELSE 0 END, e.ETJCM_FONCTION_PC DESC, e.ETJCM_NUM_ORDRE, e.ETJCM_ID_ETJCM) AS RangA,
                               ROW_NUMBER() OVER (PARTITION BY CASE WHEN CHARINDEX(e.ETJCM_FONCTION_PC, 'JCS') > 0 THEN 1 ELSE 0 END
                                                  ORDER BY e.ETJCM_FIN_MISSION, CASE WHEN e.ETJCM_ID_ETJCM = @n THEN 1 ELSE 0 END, e.ETJCM_FONCTION_PC DESC, e.ETJCM_NUM_ORDRE, e.ETJCM_ID_ETJCM) AS RangS
                        FROM v2.ETRE_JUGE_COMM AS e JOIN v2.JUGE AS j ON j.JUG_ID_JUG = e.ETJCM_ID_JUG
                        WHERE e.ETJCM_ID_PRCLL = @pc AND (CHARINDEX(e.ETJCM_FONCTION_PC, 'JCT/JC') > 0 OR CHARINDEX(e.ETJCM_FONCTION_PC, 'JCS') > 0)),
                    l AS (SELECT ETJCM_ID_ETJCM, CASE WHEN CHARINDEX(f, 'JCS') > 0 THEN RangS ELSE RangA END AS Rang FROM r)
                    UPDATE v2.ETRE_JUGE_COMM SET ETJCM_NUM_ORDRE = l.Rang FROM l WHERE l.ETJCM_ID_ETJCM = v2.ETRE_JUGE_COMM.ETJCM_ID_ETJCM
                    """, ct, new SqlParameter("@n", idNouveau), new SqlParameter("@pc", chg.IdPc));
                await geste.EcrireAsync("UPDATE v2.ETRE_JUGE_COMM_EN_ATTENTE SET ETJCMA_DATE_ORDOSIGN = @m, ETJCMA_AUTEUR_ORDOSIGN = @a WHERE ETJCMA_ID_ETJCMA = @x", ct,
                    new SqlParameter("@m", geste.Maintenant), new SqlParameter("@a", await AuteurSignatureAsync(geste, ct)),
                    new SqlParameter("@x", chg.IdAttente));
                traces.Add(new TraceGeste("affaire", $"le juge-commissaire de la procédure collective du rôle {o.Role}", chg.IdPc.ToString(CultureInfo.InvariantCulture),
                    "a modifie", new { Juge = chg.IdJugeAncien, Fonction = chg.Fonction }, new { Juge = chg.IdJugeNouveau, Fonction = chg.Fonction, Depuis = FormeLigne.Date(date) }));
            }

            // 2. et 3. L'evenement du type de decision et ses editions.
            List<EditionsEvenementV2.Edition> aDeposer = [];
            Intercalage? intercalage = null;
            string? evenement = null;
            EditionsEvenementV2.Evenement? eveInstance = null;
            if (c.CodeEve.Length > 0)
            {
                var eve = await EvenementDuJourAsync(geste, o.IdInstance, c.CodeEve, jour, ct);
                if (eve is null)
                {
                    var ecrits = await EvenementsProcedureV2.SurvenuAsync(geste, o.IdInstance, c.CodeEve, jour, avecFutur: true, ct);
                    eve = ecrits.Evenements[0] with { Id = ecrits.IdSurvenu };
                    evenement = ecrits.CodeFutur is { } futur ? $"{c.CodeEve} (futur {futur})" : c.CodeEve;
                }
                else evenement = $"{c.CodeEve} (déjà survenu ce jour)";
                eveInstance = eve;
                // CreateDemandeEdition (:2849) avec tous les destinataires de l'instance -- parties et institutionnels --, le code-barre
                // d'un evenement enregistre a piece numerisee (_GetEditionsCodeBarre, :3176-3177), puis DecouperDemandeEditionParDestinataire
                // (:2850-2852 ; le mode Lot 3, :2853-2858, n'est actif que pour le greffe 9995, IsModeLot3 :92-100) et l'ordre (:2911-3060).
                var calcul = await EditionsEvenementV2.CalculerAsync(geste, c.Instance, eve, Objet, ct,
                    new EditionsEvenementV2.Acteurs(Parties: true, CodeBarre: eve.AvecPieceNumerisee));
                if (calcul.NonRepris is { } nonRepris) return IssueGeste.Refuser(nonRepris);
                var decoupees = EditionsEvenementV2.Decouper(calcul.Editions);
                var parties = await PartiesAsync(geste, o.IdInstance, ct);
                // La copie executoire du premier demandeur (:2921-2925, :2943-2946 ; _nouvellePieceFormuleExecutoire, :3651-3687) : le PDF de
                // l'ordonnance relu dans VidiGED et revetu de la formule et du sceau (TitreExecutoireV2), quand une notification va a un
                // demandeur -- le seul cas ou RIG v2 le lit. Un document absent de VidiGED : pas de copie (RIG v2 rend null, :337-346).
                TitreExecutoireV2.Titre? copieExecutoire = null;
                if (x.CopieExecutoire && x.Piece is { } pieceCopie
                    && decoupees.Any(e => e.TypeDocument == "NOTIF" && parties.Any(p => p.Qualite == 'D' && Pour(e, p, 'D'))))
                {
                    var (lu, _, refusLu) = await TitreExecutoireV2.LireAsync(geste, pieceCopie.Id, ct);
                    if (refusLu is not null) return IssueGeste.Refuser(refusLu, [IssueGeste.Ligne(o.Id.ToString(CultureInfo.InvariantCulture), refusLu)]);
                    if (lu is not null)
                    {
                        var (titre, refusTitre) = await TitreExecutoireV2.ApposerAsync(geste, lu, o.IdInstance, TitreExecutoireV2.TexteSignature(jour), ct);
                        if (refusTitre is not null) return IssueGeste.Refuser(refusTitre, [IssueGeste.Ligne(o.Id.ToString(CultureInfo.InvariantCulture), refusTitre)]);
                        copieExecutoire = titre;
                    }
                }
                intercalage = new Intercalage(x, copieExecutoire);
                // L'evenement lie de la PC ou de la prevention (_DoGenererEvenementsProcedure, :2554-2577) et ses editions (:2862-2885), sur la
                // liste de la PC ou de la prevention, fusionnees a celles de l'instance avant l'ordre (:2887-2888).
                var (editionsPc, evenementPc) = await EvenementLieAsync(geste, c, eve, jour, ct);
                decoupees.AddRange(editionsPc);
                if (evenementPc is not null) evenement = $"{evenement} ; {evenementPc}";
                // Le changement de juge (:3038-3049) : une edition a la fonction changee (JCT ou JC pour un titulaire, JCS pour un suppleant) ne va
                // qu'au nouveau juge.
                if (changements.TryGetValue(o.Id, out var chgJuge))
                    decoupees.RemoveAll(e => e.Cible is { } d && (chgJuge.Fonction == "JCS" ? d.Code == "JCS" : d.Code is "JCT" or "JC")
                                             && d.Valeur != chgJuge.IdJugeNouveau.ToString(CultureInfo.InvariantCulture));
                // L'exemplaire greffe de la piece numerisee, que le depot RCS induit ajoute aux editions de l'instance (:2893-2902 ;
                // Instance.CreerDepotInduitOPE, Instance.cs:5191-5194) : dans le reste, a la fin.
                if (induit is not null && x.Accepte && intercalage.ExemplaireGreffe() is { } exemplaire) decoupees.Add(exemplaire);
                aDeposer = await ComposerAsync(geste, decoupees, parties, ordre, intercalage, ct);
                // Le tri de l'agent au tableau des editions (PROC_TABLEAU_LOT_2) : les lignes d'un destinataire retire -- sa notification et
                // sa piece numerisee -- ne sont pas posees ; leurs numeros, deja donnes par Ordonner comme par RIG v2 en memoire, restent des
                // trous (RIG_DEV, D2607601113 : 217-221, 224, 225).
                aDeposer.RemoveAll(EditionsEvenementV2.ImprimeInutile);
                foreach (var retiree in aDeposer.Where(e => e.Cible is { } d && d.Code.StartsWith("INST_", StringComparison.Ordinal) && retires.Contains(d.Valeur)).ToList())
                {
                    retiresVus.Add(retiree.Cible!.Valeur);
                    aDeposer.Remove(retiree);
                    editionsRetirees++;
                }
            }

            // GenererLesNumeros (Edition\DemandeEdition.cs:1494, :1536-1545) : l'edition d'un evenement porte aussi le numero de la procedure
            // collective ou de la prevention, celle de la PC (son evenement, elle-meme) ce seul numero ; les autres « role repertoire ».
            foreach (var e in aDeposer)
                if (Numeros(e, c, eveInstance) is { } lesNumeros) e.Colonnes["DMNED_LES_NUMEROS"] = lesNumeros;

            // 4. Les mesures liees des decisions de l'instance.
            var mesuresInstance = await MesuresLieesAsync(geste, o.IdInstance, ct);
            if (mesuresInstance.Refus is { } refusMesure) return IssueGeste.Refuser(refusMesure);
            mesures.AddRange(mesuresInstance.Nouvelles);

            // 5. La demande de l'instance : ses numeros, ses dossiers lies, sa mere ; validee.
            var numeros = await NumerosAsync(geste, o, ct);
            var (idDemande, numeroDemande, refusDemande) = await EditionsV2.DemandeValideeAsync(geste, "ORDOSIGN",
                new EditionsV2.ObjetDemande(c.IdAffaire, c.Nom, o.Role, numeros, DemandesRcs.Instance,
                                            o.IdInstance.ToString(CultureInfo.InvariantCulture)), ct);
            if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
            var lies = new List<(string, string)>();
            if (c.IdPc is { } pc) lies.Add((DemandesRcs.Procedure, pc.ToString(CultureInfo.InvariantCulture)));
            else if (c.IdPrevention is { } prv) lies.Add((DemandesRcs.Prevention, prv.ToString(CultureInfo.InvariantCulture)));
            // L'evenement de l'instance dont un courrier part : « 2V » (RIG_DEV, 12/2025 a 03/2026 : les 5 205 ORDOSIGN qui en ont un, l'evenement
            // de la PC jamais ; les 27 sans courrier d'evenement n'en ont pas).
            if (eveInstance is { Id: { } idEve } && aDeposer.Any(e => DeLEvenement(e, eveInstance)))
                lies.Add((DemandesRcs.Evenement, idEve.ToString(CultureInfo.InvariantCulture)));
            await EditionsV2.LierAsync(geste, idDemande, idMere, lies, ct);
            demandes.Add(numeroDemande!);
            // La facture reeditee (:2773-2783) : la demande facturee prend le nom de la demande de l'instance et son drapeau facture.
            if (intercalage?.FacturePlacee is not null && x.Facture is { } reeditee)
                await EcrireFactureReediteeAsync(geste, reeditee.NumeroDemande, idDemande, ct);
            await DeposerEditionsAsync(geste, idDemande, numeroDemande, c.LesNumeros, aDeposer, intercalage, ct);
            editions += aDeposer.Count;

            // 5b. Le depot RCS induit (:2884-2902, Instance.cs:5008-5130), apres la demande de l'instance.
            string? depotInduit = null;
            if (induit is not null)
            {
                var (ecrit, refusDepot) = await EcrireDepotInduitAsync(geste, o, c, induit, jour, ct);
                if (refusDepot is not null) return IssueGeste.Refuser(refusDepot, [IssueGeste.Ligne(o.Id.ToString(CultureInfo.InvariantCulture), refusDepot)]);
                depotInduit = ecrit;
                depotsInduits.Add(ecrit!);
            }
            else if (await AutreDepotInduitAsync(geste, o, ct) is { } alerte) depotsInduits.Add(alerte);

            traces.Add(new TraceGeste("affaire", $"l'ordonnance du rôle {o.Role}", o.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string> { ["Date de la décision"] = o.Date is { } avant ? FormeLigne.Date(avant) : "", ["Numéro de minute"] = o.Minute },
                new Dictionary<string, string>
                {
                    ["Date de la décision"] = FormeLigne.Date(o.Date ?? date), ["Numéro de minute"] = minute, ["Demande"] = numeroDemande!,
                    ["Demande mère"] = numeroMere!, ["Événement"] = evenement ?? "", ["Éditions"] = aDeposer.Count.ToString(CultureInfo.InvariantCulture),
                    ["Mesures"] = string.Join(" ", mesuresInstance.Nouvelles), ["Dépôt RCS induit"] = depotInduit ?? "",
                }));
        }

        // Un destinataire retire qu'aucune edition des ordonnances cochees ne vise : refuse en rouge (tout est annule avec le refus).
        if (retires.FirstOrDefault(r => !retiresVus.Contains(r)) is { } inutile)
        {
            var refusInutile = $"« {inutile} » n'est destinataire d'aucune édition des ordonnances cochées : rien n'est enregistré.";
            return IssueGeste.Refuser(refusInutile, [new ChampEnErreur(DestinatairesRetires, refusInutile)]);
        }
        var nombre = aSigner.Count;
        var envoiAuto = await ReglageAsync(geste, "MAIL_AUTO_ORDOSIGN", ct) ?? "1";
        var courriels = new List<string>();
        if (minutes.Count > 0) courriels.Add("le numéro de minute à l'adresse du réglage REDA_MAIL_NUM_MINUTE_TO");
        if (envoiAuto == "1" && !reedition) courriels.Add("la confirmation au demandeur (MAIL_AUTO_ORDOSIGN)");
        var message = (reedition ? (nombre > 1 ? $"{nombre} ordonnances rééditées" : "Ordonnance rééditée")
                                 : (nombre > 1 ? $"{nombre} ordonnances signées" : "Ordonnance signée")) + $" le {FormeLigne.Date(jour)}"
            + (reedition ? "" : ", " + DatesDites([.. aSigner.Select(x => x.Date)]))
            + (minutes.Count == 0 ? "" : minutes.Count == 1 ? $", minute {minutes[0]}" : $", minutes {string.Join(", ", minutes)}")
            + $". Demande{(demandes.Count > 1 ? "s" : "")} {string.Join(", ", demandes)}"
            + (editions == 0 ? "" : editions == 1 ? " ; 1 édition dans la file des éditions" : $" ; {editions} éditions dans la file des éditions")
            + (editionsRetirees == 0 ? "" : $" ; {editionsRetirees} retirée{(editionsRetirees > 1 ? "s" : "")} ({string.Join(", ", retiresVus.Order(StringComparer.OrdinalIgnoreCase))})")
            + (mesures.Count == 0 ? "" : $" ; mesure{(mesures.Count > 1 ? "s" : "")} {string.Join(", ", mesures)}") + "."
            + (depotsInduits.Count == 0 ? "" : " " + string.Join(" ", depotsInduits))
            + (courriels.Count == 0 ? "" : $" Courriels simulés, rien n'est envoyé : {string.Join(" ; ", courriels)}.")
            + (sansEdition.Count == 0 ? "" : " " + string.Join(" ", sansEdition));
        return IssueGeste.Ecrit(message, [.. aSigner.Select(x => x.O.Id.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>« décision du 03/03/2026 », « décisions du 03/03/2026 au 05/03/2026 » : la date que portent les ordonnances signees.</summary>
    private static string DatesDites(IReadOnlyList<DateTime> dates)
    {
        var (premiere, derniere) = (dates.Min(), dates.Max());
        return (dates.Count > 1 ? "décisions du " : "décision du ") + FormeLigne.Date(premiere) + (premiere == derniere ? "" : $" au {FormeLigne.Date(derniere)}");
    }

    /// <summary>L'edition vient-elle de l'evenement <paramref name="eve"/> (une maquette CEP_EDITION, source EVT_PROC).</summary>
    private static bool DeLEvenement(EditionsEvenementV2.Edition e, EditionsEvenementV2.Evenement eve)
        => e.Parametres.GetValueOrDefault("CODE_ENTITE_SOURCE") == "EVT_PROC" && e.Parametres.GetValueOrDefault("VALEUR_ENTITE_SOURCE") == eve.NumeroSource;

    /// <summary>Les numeros d'une edition qui ne sont pas « role repertoire » (Contexte.LesNumeros) ; null sinon.</summary>
    private static string? Numeros(EditionsEvenementV2.Edition e, Contexte c, EditionsEvenementV2.Evenement? eve)
    {
        if (c.NumeroPorteur.Length == 0 || eve is null) return null;
        if (DeLEvenement(e, eve)) return $"{c.Instance.Role} {c.NumeroPorteur}{c.LesNumeros[c.Instance.Role.Length..]}";
        return e.Parametres.GetValueOrDefault("CODE_ENTITE_SOURCE") is "EVT_PROC" or "PROC_COLL" or "PREVENTION" ? c.NumeroPorteur : null;
    }

    private const string RefusIpEuropeenne = LecteurOrdonnancesASigner.IpEuropeenneNonSignable;

    /// <summary>La date de la decision saisie sur la ligne (DATE_DJ) -- la date prevue, sinon le jour, quand l'agent n'y a pas touche -- et son
    /// controle (<see cref="Date"/>).</summary>
    private static (DateTime Date, string? Refus) DateSaisie(GesteEnCours geste, Ordonnance o, DateTime jour)
    {
        var saisie = geste.Demande.Valeurs.GetValueOrDefault(GesteEcran.Cle(DateDecision, o.Id.ToString(CultureInfo.InvariantCulture)))?.Trim() ?? "";
        var date = saisie.Length == 0 ? o.Prevue?.Date ?? jour : AudiencesV2.Date(saisie);
        return date is not { } d ? (jour, "Attention format de date incorrect") : (d, Date(o, d, jour));     // :1167-1170, :1191
    }

    /// <summary>Le type de l'instance (INSTN_TYPE_INSTANCE) et son libelle de ConvertType (OPE_LISTE_ORDONNANCES.cs:864-876 : « OP de
    /// PC », « OP », « IP », « Juge RCS », « JC », « Prévention »).</summary>
    private static async Task<(string Code, string Libelle)> TypeInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL, INSTN_ID_PREVE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct,
                                                  new SqlParameter("@i", idInstance));
        if (!await r.ReadAsync(ct)) return ("", "");
        var code = FormeLigne.Texte(r, "INSTN_TYPE_INSTANCE");
        var libelle = code switch
        {
            "RP" => r["INSTN_ID_PRCLL"] is DBNull ? "OP" : "OP de PC",
            "IP" => "IP",
            "RC" => "Juge RCS",
            "JC" => "JC",
            _ => r["INSTN_ID_PREVE"] is DBNull ? "" : "Prévention",
        };
        return (code, libelle);
    }

    /// <summary>L'instance et le type de decision de l'ordonnance, tels que la signature les lit.</summary>
    private static async Task<Contexte> ContexteAsync(GesteEnCours geste, Ordonnance o, CancellationToken ct)
    {
        // Lu AVANT la requete ci-dessous : la transaction du geste ne tient qu'un lecteur ouvert a la fois.
        var copies = await CopiesFactureesAsync(geste, o.Id, ct);
        var exterieure = await EditionsEvenement.OppositionExterieureAsync(geste, o.IdInstance, ct);
        var repertoire = (await EditionsV2.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains("INSTN_NUM_REP_GENERAL")
            ? "i.INSTN_NUM_REP_GENERAL" : "CAST(NULL AS varchar(20))";
        var numeroPc = (await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_NUM_PC")
            ? "(SELECT pc.PRCLL_NUM_PC FROM v2.PROCEDURE_COLLECTIVE AS pc WHERE pc.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL)" : "CAST(NULL AS varchar(20))";
        var numeroPrevention = (await EditionsV2.ColonnesAsync(geste, "v2.PREVENTION", ct)).Contains("PREVE_NUM_PRV")
            ? "(SELECT pv.PREVE_NUM_PRV FROM v2.PREVENTION AS pv WHERE pv.PREVE_ID_PREVE = i.INSTN_ID_PREVE)" : "CAST(NULL AS varchar(20))";
        await using var r = await geste.LireAsync($"""
            SELECT i.INSTN_NOM_COURANT, i.INSTN_ID_AFFRE, i.INSTN_ID_PRCLL, i.INSTN_ID_PREVE, i.INSTN_NUMERO_SOURCE, i.INSTN_NATURE_AFFAIRE,
                   i.INSTN_NAT_AFF_PART, i.INSTN_CODE_ACTE_PROCE, td.R_TYPEDECISI_CODE_EVE_PRO, ce.R_CODEEVEPRO_CODE_EVE_PRO_PC,
                   CONVERT(bit, CASE WHEN td.R_TYPEDECISI_VALEUR IS NULL THEN 1 ELSE 0 END) AS SansType, i.INSTN_CODE_AFFAIRE,
                   {repertoire} AS Repertoire, ISNULL({numeroPc}, {numeroPrevention}) AS NumeroPorteur
            FROM v2.DECISION_JUDICIAIRE AS d
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
            LEFT JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            LEFT JOIN v2.CODE_EVE_PRO AS ce ON ce.R_CODEEVEPRO_VALEUR = td.R_TYPEDECISI_CODE_EVE_PRO
            WHERE d.DCJDC_ID_DCJDC = @id
            """, ct, new SqlParameter("@id", o.Id));
        await r.ReadAsync(ct);
        string? Texte(string colonne) => FormeLigne.Texte(r, colonne) is { Length: > 0 } t ? t : null;
        int? Entier(string colonne) => r[colonne] is DBNull ? null : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
        return new Contexte(
            new EditionsEvenementV2.Instance(o.IdInstance, o.Role, Texte("INSTN_NUMERO_SOURCE"), Texte("INSTN_NATURE_AFFAIRE"), Texte("INSTN_NAT_AFF_PART"),
                                             Texte("INSTN_CODE_ACTE_PROCE"))
            { Exterieure = exterieure, PcOuPrevention = Entier("INSTN_ID_PRCLL") is not null || Entier("INSTN_ID_PREVE") is not null },
            FormeLigne.Texte(r, "INSTN_NOM_COURANT"), Entier("INSTN_ID_AFFRE"), Entier("INSTN_ID_PRCLL"), Entier("INSTN_ID_PREVE"),
            FormeLigne.Texte(r, "R_TYPEDECISI_CODE_EVE_PRO"), FormeLigne.Texte(r, "R_CODEEVEPRO_CODE_EVE_PRO_PC"), r["SansType"] is true,
            FormeLigne.Texte(r, "INSTN_CODE_AFFAIRE"), copies,
            // GenererLesNumeros (Edition\DemandeEdition.cs:1494) : « role repertoire » (RIG_DEV, DEMANDE_EDITION 4422843 : « 2025OP08173 2025020062 »).
            Texte("Repertoire") is { } rep ? $"{o.Role} {rep}" : o.Role)
        { NumeroPorteur = (Texte("NumeroPorteur") ?? "").Trim() };
    }

    /// <summary>DCJDC_NB_COPIE_FACT_INTERV de la decision (le nombre de copies facturees aux intervenants, :1009-1010) ; null sans la
    /// colonne (un banc) ou sans valeur.</summary>
    private static async Task<int?> CopiesFactureesAsync(GesteEnCours geste, int idDecision, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.DECISION_JUDICIAIRE", ct)).Contains("DCJDC_NB_COPIE_FACT_INTERV")) return null;
        await using var r = await geste.LireAsync("SELECT DCJDC_NB_COPIE_FACT_INTERV FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @a", ct,
                                                  new SqlParameter("@a", idDecision));
        return await r.ReadAsync(ct) && r[0] is not DBNull ? Convert.ToInt32(r[0], CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// Les controles de RIG v2 quand l'agent coche « Décision rendue » (_CocherDecision, OPE_LISTE_ORDONNANCES.cs:1590-1665), dans son ordre ;
    /// null si la case se coche :
    ///   1. le report d'assemblee generale (_DoVerifierCocher -> _DoVerifierReportAssembleeGenerale, :1216-1261) : pour une OP (avec ou
    ///      sans PC), si le parametrage OP RCS du code evenement RCS du code affaire depose un « DPR » (CODE_AFFAIRE.R_CODEAFFAIR_CODE_EVE_RCS
    ///      -> CODE_EVENEMENT_RCS.R_CODEEVENEM_PARAMETRE_OP_RCS -> PARAMETRAGE_OP_RCS.R_PARAMOPRCS_CODE_PROC_DEPOT_RCS) et que la premiere
    ///      decision de l'instance est d'un type accepte (R_TYPEDECISI_ACCEPTE) : le chef de demande PROAG de l'instance (CHEF_DEMANDE,
    ///      ChefDemande.GetListeChefsDemandeByInstance :185-190), ses deux dates renseignees ;
    ///   2. les parametres de l'evenement de procedure du type que l'ORDOSIGN ne gere pas (_verifierEvePro, :2482-2530) -- pour l'instance :
    ///      « avec dépôt Instance/Mesure = oui » (R_CODEEVEPRO_AVEC_DEPOT) ; l'evenement de la PC ou de la prevention liee est refuse plus
    ///      loin (NonReprisAsync) ;
    ///   3. le nombre d'intervenants factures (_GestionBoutonIntervenant, :1114-1137) : les copies facturees aux intervenants
    ///      (DCJDC_NB_COPIE_FACT_INTERV) au-dela des intervenants de l'instance qui recoivent une copie (PARTIE.PRT_QUALIF_PARTIE « I… »,
    ///      PRT_COPIE_DECISION ; Instance.ListePartiesIntervenant, Instance.cs:1280-1282) -- le bouton rouge, « le nombre d'intervenant
    ///      facturé est incorrect ».
    /// Les messages de RIG v2, au mot pres, sur une ligne (RIG v2 passe a la ligne : le message d'un geste tient sur une ligne).
    /// </summary>
    // fix-ok: pas un correctif -- lot 10 du plan-0b5d53ce (03/12/2026) ajoute ces controles en plusieurs passes ; cause de depart mesuree :
    // l'en-tete les nommait NON REPRIS (_DoVerifierReportAssembleeGenerale, _verifierEvePro, le bouton des intervenants).
    private static async Task<string?> CocherAsync(GesteEnCours geste, Ordonnance o, Contexte c, CancellationToken ct)
    {
        if (o.Groupe is Op or OpPc && await ProagAsync(geste, o, c, ct) is { } proag) return proag;
        if (c.CodeEve.Length > 0 && (await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct)).Contains("R_CODEEVEPRO_AVEC_DEPOT"))
        {
            await using var r = await geste.LireAsync(
                "SELECT R_CODEEVEPRO_LIBELLE_ECRAN FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @a AND R_CODEEVEPRO_AVEC_DEPOT = 1", ct,
                new SqlParameter("@a", c.CodeEve));
            if (await r.ReadAsync(ct))
                return $"Impossible de valider l'ordonnances {o.Role} car certains paramètres d'événement de procédure se sont pas géré par ORDOSIGN : "
                     + $"Paramètres non gérés pour l'événement de procédure {FormeLigne.Texte(r, "R_CODEEVEPRO_LIBELLE_ECRAN")} (sur l'instance) : avec dépôt Instance/Mesure = oui";
        }
        if (c.CopiesFacturees is > 0 and var copies && await TableAsync(geste, "v2.PARTIE", ct)
            && (await EditionsV2.ColonnesAsync(geste, "v2.PARTIE", ct)).Contains("PRT_COPIE_DECISION"))
        {
            var avecCopie = await CompteAsync(geste,
                "SELECT COUNT(*) FROM v2.PARTIE WHERE PRT_ID_INSTN = @a AND PRT_QUALIF_PARTIE LIKE 'I%' AND PRT_COPIE_DECISION = 1", o.IdInstance, ct);
            if (copies > avecCopie) return $"Impossible de traiter l'instance ¤{o.Role}¤ le nombre d'intervenant facturé est incorrect";
        }
        return null;
    }

    /// <summary>Le controle du chef de demande PROAG (_DoVerifierReportAssembleeGenerale, :1234-1261) ; null s'il passe ou ne s'applique
    /// pas (une base sans le parametrage OP RCS : la chaine de RIG v2 s'arrete sur un objet nul).</summary>
    private static async Task<string?> ProagAsync(GesteEnCours geste, Ordonnance o, Contexte c, CancellationToken ct)
    {
        if (c.CodeAffaire.Length == 0 || !await TableAsync(geste, "v2.PARAMETRAGE_OP_RCS", ct) || !await TableAsync(geste, "rcs.TypeEvenementRegistre", ct)
            || !await TableAsync(geste, "v2.CHEF_DEMANDE", ct))
            return null;
        bool depotDpr, accepte;
        await using (var r = await geste.LireAsync("""
            SELECT CONVERT(bit, CASE WHEN EXISTS (
                       SELECT 1 FROM v2.CODE_AFFAIRE AS ca
                       JOIN rcs.TypeEvenementRegistre AS ce ON ce.Code = ca.R_CODEAFFAIR_CODE_EVE_RCS
                       JOIN v2.PARAMETRAGE_OP_RCS AS p ON p.R_PARAMOPRCS_VALEUR = ce.ParametreOperation
                       WHERE ca.R_CODEAFFAIR_VALEUR = @a AND p.R_PARAMOPRCS_CODE_PROC_DEPOT_RCS = 'DPR') THEN 1 ELSE 0 END) AS Dpr,
                   CONVERT(bit, ISNULL((SELECT TOP (1) CONVERT(int, ISNULL(td.R_TYPEDECISI_ACCEPTE, 0)) FROM v2.DECISION_JUDICIAIRE AS d
                                        JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
                                        WHERE d.DCJDC_ID_INSTN = @i ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC), 0)) AS Accepte
            """, ct, new SqlParameter("@a", c.CodeAffaire), new SqlParameter("@i", o.IdInstance)))
        {
            await r.ReadAsync(ct);
            (depotDpr, accepte) = (r["Dpr"] is true, r["Accepte"] is true);
        }
        if (!depotDpr || !accepte) return null;
        await using var chef = await geste.LireAsync("""
            SELECT TOP (1) CONVERT(bit, CASE WHEN CHFDM_DATE_1 IS NULL OR CHFDM_DATE_2 IS NULL THEN 0 ELSE 1 END)
            FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i AND CHFDM_CODE_CHEF = 'PROAG' ORDER BY CHFDM_NUM_ORDRE
            """, ct, new SqlParameter("@i", o.IdInstance));
        if (!await chef.ReadAsync(ct))
            return $"Le Chef Demande PROAG pour l'instance {o.Role} est manquant. Veuillez le créer ou le modifier en cliquant sur le bouton de la colonne Intervenant.";
        return chef.GetBoolean(0) ? null
            : $"Une date est manquante sur le Chef Demande PROAG de l'instance {o.Role} Veuillez modifier la date incorrecte en cliquant sur le bouton de la colonne Intervenant.";
    }

    /// <summary>
    /// L'EVENEMENT LIE DE LA PC OU DE LA PREVENTION (_DoGenererEvenementsProcedure, OPE_LISTE_ORDONNANCES.cs:2554-2577) : le code PC du code
    /// de l'evenement de l'instance (R_CODEEVEPRO_CODE_EVE_PRO_PC), survenu le jour de la signature sur la PC ou la prevention de l'instance,
    /// lie a l'evenement de l'instance (EVNPR_NUMERO_SOURCE_EP_LIE) -- sauf s'il y est deja (la reedition) ; son texte, son a venir lie et la
    /// renumerotation (DepotsPcV2.EcrireSurvenuAsync, AddEvenementProcedureSurvenu). Puis SES EDITIONS (:2862-2885 :
    /// evePRoPCPrv.CreateDemandeEdition, decoupees sur la liste de la PC ou de la prevention -- EditionsEvenementV2.CalculerPcAsync). Rend
    /// les editions decoupees et le code ecrit (null : rien d'ecrit).
    /// </summary>
    private static async Task<(List<EditionsEvenementV2.Edition> Editions, string? Ecrit)> EvenementLieAsync(GesteEnCours geste, Contexte c,
        EditionsEvenementV2.Evenement eveInstance, DateTime date, CancellationToken ct)
    {
        if (c.CodePc.Length == 0 || (c.IdPc ?? c.IdPrevention) is not { } idPorteur
            || await DepotsPcV2.CodeAsync(geste, c.CodePc, ct, avecDepot: false) is not { } codePc)
            return ([], null);
        var prevention = c.IdPc is null;
        var (table, prefixe, numero) = prevention ? ("v2.PREVENTION", "PREVE", "PREVE_NUM_PRV") : ("v2.PROCEDURE_COLLECTIVE", "PRCLL", "PRCLL_NUM_PC");
        var numeroPorteur = await RelancesRsurv.Scalaire(geste, $"SELECT {numero} FROM {table} WHERE {prefixe}_ID_{prefixe} = @p", ct,
                                                         new SqlParameter("@p", idPorteur)) as string ?? "";
        var pc = prevention ? await DepotsPcV2.TrouverPreventionAsync(geste, numeroPorteur, ct) : await DepotsPcV2.TrouverAsync(geste, numeroPorteur, ct);
        if (pc is null) return ([], null);
        var porteur = prevention ? DepotsPcV2.PorteurPrevention : DepotsPcV2.PorteurPc;
        var colEve = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        var lie = colEve.Contains("EVNPR_NUMERO_SOURCE_EP_LIE");
        string? ecrit = null;
        var idEve = lie && eveInstance.NumeroSource.Length > 0
            ? await RelancesRsurv.Scalaire(geste, $"SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE WHERE {porteur} = @p AND EVNPR_SURVENU = 1 AND EVNPR_NUMERO_SOURCE_EP_LIE = @s ORDER BY EVNPR_ID_EVNPR DESC",
                                           ct, new SqlParameter("@p", idPorteur), new SqlParameter("@s", eveInstance.NumeroSource)) as int?
            : null;
        if (idEve is null)
        {
            var survenu = await DepotsPcV2.EcrireSurvenuAsync(geste, idPorteur, codePc, date, ct, porteur);
            if (lie)
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_NUMERO_SOURCE_EP_LIE = @s WHERE EVNPR_ID_EVNPR = @e", ct,
                    new SqlParameter("@s", eveInstance.NumeroSource), new SqlParameter("@e", survenu.Id));
            idEve = survenu.Id;
            ecrit = $"{codePc.Code} sur la {(prevention ? "prévention" : "procédure collective")} {pc.Numero}" + (survenu.CodeFutur is { } f ? $" (futur {f})" : "");
        }
        else ecrit = $"{codePc.Code} sur la {(prevention ? "prévention" : "procédure collective")} {pc.Numero} (déjà lié)";
        // L'evenement relu apres la renumerotation (son numero d'ordre), puis ses editions.
        EditionsEvenementV2.Evenement? evePc = null;
        string source = "";
        await using (var r = await geste.LireAsync($"""
            SELECT e.EVNPR_CODE_EVE_PRO, e.EVNPR_NUMERO_SOURCE, e.EVNPR_NUM_ORDRE, e.EVNPR_DATE, CONVERT(bit, ISNULL(e.EVNPR_AVEC_PIECE_NUMERISE, 0)) AS Piece,
                   p.{prefixe}_NUMERO_SOURCE AS Porteur
            FROM v2.EVENEMENT_PROCEDURE AS e CROSS JOIN {table} AS p WHERE e.EVNPR_ID_EVNPR = @e AND p.{prefixe}_ID_{prefixe} = @p
            """, ct, new SqlParameter("@e", idEve.Value), new SqlParameter("@p", idPorteur)))
            if (await r.ReadAsync(ct))
            {
                evePc = new EditionsEvenementV2.Evenement(FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO").Trim(), FormeLigne.Texte(r, "EVNPR_NUMERO_SOURCE"),
                    FormeLigne.DateDe(r, "EVNPR_DATE"), r["EVNPR_NUM_ORDRE"] is DBNull ? null : Convert.ToInt16(r["EVNPR_NUM_ORDRE"], CultureInfo.InvariantCulture),
                    r["Piece"] is true) { Id = idEve.Value };
                source = FormeLigne.Texte(r, "Porteur");
            }
        if (evePc is null) return ([], ecrit);
        var contexte = prevention ? await DepotsPcV2.ContextePreventionAsync(geste, pc, ct) : await DepotsPcV2.ContexteAsync(geste, pc, ct);
        var calcul = await EditionsEvenementV2.CalculerPcAsync(geste, new EditionsEvenementV2.Procedure(idPorteur, prevention, pc.Numero, source, contexte), evePc, ct);
        // Une maquette que la V3 ne lit pas : RIG v2 la poserait ; la signature est deja ecrite, elle est nommee dans le message.
        if (calcul.Manques.Count > 0) ecrit += " -- éditions non reprises : " + string.Join(" ; ", calcul.Manques.Select(m => m.Bilan));
        return (EditionsEvenementV2.Decouper(calcul.Editions), ecrit);
    }

    private static string NonReprisTexte(string quoi, bool feminin = false)
        => $"{quoi} n'est pas repris{(feminin ? "e" : "")} par RIG v3 : rien n'est enregistré, faire {Objet} dans RIG v2.";

    // ------------------------------------------------------------------------------------------------ LES EDITIONS INTERCALEES

    /// <summary>La piece numerisee de l'ordonnance (la cellule ID_VIDIGED, OPE_LISTE_ORDONNANCES.cs:1015-1026 : la ligne VIDIGED_INDEX de
    /// la decision) : son id, son GUID VidiGED, son extension (RigVidiged.GetVidigedIndexExtension : VGIDX_EXTENSION, « pdf » sinon), le
    /// libelle de l'edition (:3570-3575) et le libelle source (VGIDX_LIBELLE, RIG_DEV : DEMANDE_EDITION 4422845).</summary>
    internal sealed record PieceOrdonnance(int Id, Guid Guid, string Extension, string Libelle, string LibelleSource);

    /// <summary>La facture que la signature REEDITE (:2773-2783) : la derniere demande facturee de l'affaire, son client au compte d'une PC
    /// (CLIEN_IS_COMPTE_PC, :2829-2836 et _AjouterFacture :2816) et l'edition LOT2_FACTURE preparee (:2804-2826).</summary>
    internal sealed record FactureReeditee(string NumeroDemande, bool ComptePc, EditionsEvenementV2.Edition Edition)
    {
        /// <summary>Le destinataire impose : la PC d'une ordonnance de changement de juge (:3079-3093) ; null sinon.</summary>
        public EditionsEvenementV2.Destinataire? DestinatairePc { get; init; }
    }

    /// <summary>Ce que la signature intercale entre les editions d'une ordonnance, lu avant toute ecriture : la piece numerisee, sa copie
    /// conforme et son papier (GetCopieConforme, :3699-3741 ; GetTypePapierCopie, :3590-3604, reglages lus au chargement, :195-199), le
    /// papier de la copie executoire (:3663-3671), l'imprimante de l'agent, l'ordonnance en un seul exemplaire (_NbExemplaireOrdonnance,
    /// :3537-3550 : sinon le premier demandeur n'a pas la piece, :2919-2920), la copie executoire du premier demandeur (DCJDC_COPIE_EXECUTOIRE_
    /// DEMANDEUR, :2921-2925), la facture reeditee, le coffre de la decision et sa nature de document du Tribunal digital
    /// (_RemplirDemandeEditionEtAjouter, :3606-3618), les coffres ouverts des destinataires institutionnels, le type accepte (:2888).</summary>
    internal sealed record Intercalees(PieceOrdonnance? Piece, string? CopieConforme, string TypePapier, string TypePapierTitre, string? Imprimante,
                                      bool OrdoNumAAjoutee, bool CopieExecutoire, FactureReeditee? Facture, string? CoffreDecision, string? NatureDocTd,
                                      IReadOnlyDictionary<(string Genre, string Valeur), DateTime> CoffresOuverts, DateTime DateDecision, bool Accepte);

    /// <summary>
    /// Lit ce que la signature intercale (<see cref="Intercalees"/>) ; RIEN n'est ecrit. Refus : une piece numerisee sans GUID VidiGED (la
    /// reference GED est un uniqueidentifier, GedRig.cs:231-234 : RIG v2 echoue a l'enregistrement) ; la FACTURE des articles tarifes de
    /// l'affaire (:2747-2763, Facture.CreateFactureFromTarification et RattacherEncaissementNonAffect, Facture.cs:154-233 : les encaissements
    /// en attente de l'affaire reportes sur le client, ventilations annulees et recreees -- absent du socle de facturation de la V3, lot 22
    /// des encaissements) ; le reglage LOT2_FACTURE absent (RIG v2 s'arrete sur un objet nul, :2804) ; la facture d'un changement de
    /// juge-commissaire, qui va a la procedure collective (:3079-3093), dont la V3 ne lit pas les destinataires.
    /// </summary>
    private static async Task<(Intercalees? X, string? Refus)> IntercaleesAsync(GesteEnCours geste, Ordonnance o, Contexte c, DateTime date, CancellationToken ct)
    {
        // La decision et son type (colonnes absentes d'une base de banc partielle : vides).
        var dj = await EditionsV2.ColonnesAsync(geste, "v2.DECISION_JUDICIAIRE", ct);
        var td = await EditionsV2.ColonnesAsync(geste, "v2.TYPE_DECISION", ct);
        string D(string col, string type) => dj.Contains(col) ? "d." + col : $"CAST(NULL AS {type})";
        string T(string col, string type) => td.Contains(col) ? "t." + col : $"CAST(NULL AS {type})";
        string natureGed, paramEdition, typeCoffre, tdType, typeInstance;
        bool copieDemandeur, avecRedaction, accepte;
        DateTime dateDecision;
        await using (var r = await geste.LireAsync($"""
            SELECT {D("DCJDC_NATURE_DOC_GED", "varchar(50)")} AS NatureGed, CONVERT(bit, ISNULL({D("DCJDC_COPIE_EXECUTOIRE_DEMANDEUR", "bit")}, 0)) AS CopieDemandeur,
                   d.DCJDC_DATE, {T("R_TYPEDECISI_PARAMETRE_EDITION", "varchar(50)")} AS ParamEdition,
                   CONVERT(bit, ISNULL({T("R_TYPEDECISI_DECISION_AVEC_REDACTION", "bit")}, 0)) AS AvecRedaction,
                   {T("R_TYPEDECISI_TYPE_DECISION_COFFRE", "varchar(50)")} AS TypeCoffre, {T("R_TYPEDECISI_TRIBUNAL_DIGITAL_NATURE_DOC", "varchar(50)")} AS TdType,
                   CONVERT(bit, ISNULL({T("R_TYPEDECISI_ACCEPTE", "bit")}, 1)) AS Accepte, i.INSTN_TYPE_INSTANCE
            FROM v2.DECISION_JUDICIAIRE AS d JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
            LEFT JOIN v2.TYPE_DECISION AS t ON t.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            WHERE d.DCJDC_ID_DCJDC = @d
            """, ct, new SqlParameter("@d", o.Id)))
        {
            await r.ReadAsync(ct);
            natureGed = FormeLigne.Texte(r, "NatureGed").Trim();
            copieDemandeur = r["CopieDemandeur"] is true;
            dateDecision = FormeLigne.DateDe(r, "DCJDC_DATE") ?? date;                           // la date posee a la signature (:2705)
            paramEdition = FormeLigne.Texte(r, "ParamEdition").Trim();
            avecRedaction = r["AvecRedaction"] is true;
            typeCoffre = FormeLigne.Texte(r, "TypeCoffre").Trim();
            tdType = FormeLigne.Texte(r, "TdType").Trim();
            accepte = r["Accepte"] is true;
            typeInstance = FormeLigne.Texte(r, "INSTN_TYPE_INSTANCE").Trim();
        }

        // La piece numerisee de la decision.
        PieceOrdonnance? piece = null;
        if (await TableAsync(geste, "v2.VIDIGED_INDEX", ct))
        {
            var vi = await EditionsV2.ColonnesAsync(geste, "v2.VIDIGED_INDEX", ct);
            string V(string col, string type) => vi.Contains(col) ? col : $"CAST(NULL AS {type}) AS {col}";
            int? id = null;
            string guid = "", extension = "", libelleSource = "", nature = "";
            await using (var r = await geste.LireAsync($"""
                SELECT TOP (1) VGIDX_ID_VGIDX, CONVERT(varchar(40), {(vi.Contains("VGIDX_GUID_DOCUMENT") ? "VGIDX_GUID_DOCUMENT" : "NULL")}) AS VGIDX_GUID_DOCUMENT,
                       {V("VGIDX_EXTENSION", "varchar(10)")}, {V("VGIDX_LIBELLE", "varchar(255)")}, {V("VGIDX_NATURE_DOC", "varchar(50)")}
                FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_DCJDC = @d ORDER BY VGIDX_ID_VGIDX
                """, ct, new SqlParameter("@d", o.Id)))
                if (await r.ReadAsync(ct))
                {
                    id = Convert.ToInt32(r["VGIDX_ID_VGIDX"], CultureInfo.InvariantCulture);
                    (guid, extension, libelleSource, nature) = (FormeLigne.Texte(r, "VGIDX_GUID_DOCUMENT").Trim(), FormeLigne.Texte(r, "VGIDX_EXTENSION").Trim(),
                                                                FormeLigne.Texte(r, "VGIDX_LIBELLE"), FormeLigne.Texte(r, "VGIDX_NATURE_DOC").Trim());
                }
            if (id is { } idPiece)
            {
                if (!Guid.TryParse(guid, out var g))
                    return (null, $"La pièce numérisée de l'ordonnance du rôle {o.Role} (VIDIGED_INDEX {idPiece}) n'a pas de GUID VidiGED : RIG v2 ne peut pas la référencer en GED (GDRG_GUID_VIDIGED), rien n'est enregistré.");
                // VidigedParametrage.RecupLibelle (VidigedParametrage.cs:182-197) : le libelle de la nature ; « Document numérisé » s'il est
                // vide, « <libelle> numérisée » sinon -- et « numérisée » precede d'un espace sans ligne de parametrage (RecupLibelle rend
                // null, que « libelle_doc == "" » ne voit pas, :3571-3575), comme RIG v2.
                string? libelleNature = null;
                if (await TableAsync(geste, "v2.VIDIGED_PARAMETRAGE", ct))
                    await using (var r = await geste.LireAsync("SELECT VGPRM_LIBELLE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = @c", ct,
                                                               new SqlParameter("@c", nature)))
                        if (await r.ReadAsync(ct)) libelleNature = FormeLigne.Texte(r, "VGPRM_LIBELLE");
                var libelle = libelleNature == "" ? "Document numérisé" : libelleNature + " numérisée";
                piece = new PieceOrdonnance(idPiece, g, extension.Length > 0 ? extension : "pdf", libelle, libelleSource);
            }
        }

        // La copie conforme et le papier, selon le type de l'instance (la case de recherche de RIG v2 : IP, OP et ses variantes, RC, JC, PR).
        var prefixe = typeInstance switch { "IP" => "IP", "RP" => "OP", "RC" => "RC", "JC" => "JC", _ => c.IdPrevention is not null ? "PR" : "" };
        var copieConforme = prefixe.Length == 0 ? null : await CreationPcV2.ParametreAsync(geste, $"{prefixe}_TYPE_COPIE", ct);
        var papierType = typeInstance switch { "RP" => "OP", "IP" => "IP", "RC" => "RC", "JC" => "JC", "PR" => "PR", _ => "" };
        var typePapier = papierType.Length == 0 ? "NORMAL" : await CreationPcV2.ParametreAsync(geste, $"{papierType}_TYPE_COPIE_PAPIER", ct) is { Length: > 0 } tp ? tp : "NORMAL";
        var typePapierTitre = typeInstance == "IP" && await CreationPcV2.ParametreAsync(geste, "IP_EXECUTOIRE_PAPIER_SECURISE", ct) == "1" ? "SECURISE" : typePapier;

        // _NbExemplaireOrdonnance (:3537-3550) : 0 sans reglage d'edition au type, celui du reglage, 1 s'il n'existe pas.
        var exemplaires = 0;
        if (paramEdition.Length > 0)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) ISNULL(PRMED_NOMBRE_EXEMPLAIRES, 0) FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c", ct,
                                                      new SqlParameter("@c", paramEdition));
            exemplaires = await r.ReadAsync(ct) ? Convert.ToInt32(r[0], CultureInfo.InvariantCulture) : 1;
        }

        // Le coffre de la decision (DecisionJudiciaire.ADeposerCoffre, DecisionJudiciaire.cs:1908-1915) et sa nature de document du
        // Tribunal digital (GetTribunalDigitalNatureDoc, :1928-1948), par la nature de document GED de la decision.
        string? coffreNature = null, tdNature = null;
        if (natureGed.Length > 0 && await TableAsync(geste, "v2.VIDIGED_PARAMETRAGE", ct))
        {
            var vp = await EditionsV2.ColonnesAsync(geste, "v2.VIDIGED_PARAMETRAGE", ct);
            await using var r = await geste.LireAsync($"""
                SELECT {(vp.Contains("VGPRM_EXPERIAN_COFFRE") ? "VGPRM_EXPERIAN_COFFRE" : "CAST(NULL AS varchar(50))")} AS Coffre,
                       {(vp.Contains("VGPRM_TRIBUNAL_DIGITAL_NATURE_DOC") ? "VGPRM_TRIBUNAL_DIGITAL_NATURE_DOC" : "CAST(NULL AS varchar(50))")} AS Td
                FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = @c
                """, ct, new SqlParameter("@c", natureGed));
            if (await r.ReadAsync(ct)) (coffreNature, tdNature) = (FormeLigne.Texte(r, "Coffre").Trim(), r["Td"] is DBNull ? null : FormeLigne.Texte(r, "Td").Trim());
        }
        var coffreDecision = avecRedaction ? typeCoffre : coffreNature;
        var natureDocTd = avecRedaction || natureGed.Length == 0 || tdNature is null ? tdType : tdNature;
        var coffresOuverts = await CoffresOuvertsAsync(geste, c, ct);

        // La facture (:2730-2783), apres l'exemption FT 18040.
        var (facture, refusFacture) = await FactureAsync(geste, o, c, ct);
        if (refusFacture is not null) return (null, refusFacture);
        // Le changement de juge (:3079-3093) : la facture est adressee a la PC (son entite « PC » de la liste, PRCLL_NUMERO_SOURCE).
        if (facture is not null && o.Groupe == OpChangementJuge && c.IdPc is { } idPcFacture)
        {
            var sourcePc = await RelancesRsurv.Scalaire(geste, "SELECT PRCLL_NUMERO_SOURCE FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @p", ct,
                                                        new SqlParameter("@p", idPcFacture)) as string;
            if ((await EditionsEvenementV2.ListePcAsync(geste, idPcFacture, ct)).FirstOrDefault(e => e.Code == "PC" && e.Valeur == sourcePc) is { } entitePc)
                facture = facture with { DestinatairePc = entitePc };
        }

        var imprimante = await TitreExecutoireV2.ImprimanteAgentAsync(geste, ct);
        return (new Intercalees(piece, copieConforme is { Length: > 0 } cc ? cc : null, typePapier, typePapierTitre, imprimante, exemplaires <= 1,
                                exemplaires <= 1 && copieDemandeur, facture, coffreDecision is { Length: > 0 } cd ? cd : null,
                                natureDocTd is { Length: > 0 } nd ? nd : null, coffresOuverts, dateDecision, accepte), null);
    }

    /// <summary>Le genre de coffre qu'un code de destinataire designe (DecisionJudiciaire.ADeposerCoffre, DecisionJudiciaire.cs:1840-1876) : un
    /// destinataire institutionnel, un mandataire de la PC ; tout autre code, un intervenant de la PC.</summary>
    private static string GenreCoffre(string code) => code.StartsWith("INST_", StringComparison.Ordinal) ? "INST"
        : code is "MAH" or "CON" or "MDJ" or "MJ" or "RDC" or "LIQ" or "LQJ" or "CEP" or "COP" or "ADJ" ? "MANDATAIRE" : code;

    /// <summary>La date de demarrage de chaque coffre-fort qui peut recevoir la decision, par genre (<see cref="GenreCoffre"/>) et identifiant de
    /// destinataire (:1886-1906) : les destinataires institutionnels (DTINS_CODE), les mandataires de la PC ou de la prevention (MNDPC_ID_MNDPC), les
    /// intervenants repertories de la PC dont la fonction a un coffre (FONCTION_PC.GetCodesFonctionPcIntervenantCoffre : type « 0 », INTRP_NUMERO_SOURCE).</summary>
    private static async Task<Dictionary<(string Genre, string Valeur), DateTime>> CoffresOuvertsAsync(GesteEnCours geste, Contexte c, CancellationToken ct)
    {
        var ouverts = new Dictionary<(string, string), DateTime>();
        async Task Lire(string sql, params SqlParameter[] p)
        {
            await using var r = await geste.LireAsync(sql, ct, p);
            while (await r.ReadAsync(ct)) ouverts[(FormeLigne.Texte(r, "Genre").Trim(), FormeLigne.Texte(r, "Valeur").Trim())] = Convert.ToDateTime(r["Debut"], CultureInfo.InvariantCulture);
        }
        async Task<bool> Porte(string table, params string[] voulues)
        {
            var colonnes = await EditionsV2.ColonnesAsync(geste, table, ct);
            return voulues.All(colonnes.Contains);
        }
        if (await Porte("v2.DESTINATAIRE_INSTITUTIONNEL", "DTINS_DATE_DEMARRAGE_COFFRE"))
            await Lire("SELECT 'INST' AS Genre, DTINS_CODE AS Valeur, DTINS_DATE_DEMARRAGE_COFFRE AS Debut FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_DATE_DEMARRAGE_COFFRE IS NOT NULL");
        if ((c.IdPc ?? c.IdPrevention) is not { } porteur) return ouverts;
        var lien = c.IdPc is null ? "PREVE" : "PRCLL";
        if (await Porte("v2.MANDATAIRE_PC", "MNDPC_DATE_DEMARRAGE_COFFRE") && await Porte("v2.GERER_PC", "GRRPC_ID_MNDPC", "GRRPC_ID_" + lien))
            await Lire($"""
                SELECT 'MANDATAIRE' AS Genre, CONVERT(varchar(20), m.MNDPC_ID_MNDPC) AS Valeur, m.MNDPC_DATE_DEMARRAGE_COFFRE AS Debut FROM v2.MANDATAIRE_PC AS m
                WHERE m.MNDPC_DATE_DEMARRAGE_COFFRE IS NOT NULL AND m.MNDPC_ID_MNDPC IN (SELECT g.GRRPC_ID_MNDPC FROM v2.GERER_PC AS g WHERE g.GRRPC_ID_{lien} = @p)
                """, new SqlParameter("@p", porteur));
        if (c.IdPc is not null && await Porte("v2.INTERVENANT_PC", "INTRP_ID_INTRPR", "INTRP_ID_PRCLL", "INTRP_NUMERO_SOURCE", "INTRP_FONCTION_PC")
            && await Porte("v2.INTERVENANT_PC_REPER", "INTRPR_DATE_DEMARRAGE_COFFRE") && await Porte("v2.FONCTION_PC", "R_FONCTIONPC_TYPE_FONCTION", "R_FONCTIONPC_TYPE_COFFRE_EXPERIAN"))
            await Lire("""
                SELECT i.INTRP_FONCTION_PC AS Genre, i.INTRP_NUMERO_SOURCE AS Valeur, r.INTRPR_DATE_DEMARRAGE_COFFRE AS Debut
                FROM v2.INTERVENANT_PC AS i JOIN v2.INTERVENANT_PC_REPER AS r ON r.INTRPR_ID_INTRPR = i.INTRP_ID_INTRPR
                JOIN v2.FONCTION_PC AS f ON f.R_FONCTIONPC_VALEUR = i.INTRP_FONCTION_PC AND f.R_FONCTIONPC_TYPE_FONCTION = '0' AND f.R_FONCTIONPC_TYPE_COFFRE_EXPERIAN <> ''
                WHERE i.INTRP_ID_PRCLL = @p AND r.INTRPR_DATE_DEMARRAGE_COFFRE IS NOT NULL AND i.INTRP_NUMERO_SOURCE IS NOT NULL
                """, new SqlParameter("@p", porteur));
        return ouverts;
    }

    /// <summary>
    /// La facture de la signature (OPE_LISTE_ORDONNANCES.cs:2730-2841) : aucune pour une injonction des surveillances payee au depot
    /// (FT 18040 : la relance RCS de l'instance est de nature SDCA, le reglage SURV_NO_FACT_BY_TYPE_DEC vaut 1 et le type de decision est un
    /// type d'injonction des surveillances, NATURE_DILIGENCE_PARAM « CritereMetier/TypeDecision » : Surveillances.ChargerCodeTypeDecisionInjonction,
    /// Surveillances.cs:469-473) ; des articles tarifes non factures : refus (voir <see cref="IntercaleesAsync"/>) ; sinon la REEDITION de la
    /// derniere facture de l'affaire (Demande.GetListeDemandeByIdAffaire hors supprimees, Facturée, la plus recente validee).
    /// </summary>
    private static async Task<(FactureReeditee? Facture, string? Refus)> FactureAsync(GesteEnCours geste, Ordonnance o, Contexte c, CancellationToken ct)
    {
        if (c.IdAffaire is not { } affaire) return (null, null);
        string? nature = null;
        if (await TableAsync(geste, "rcs.Relance", ct) && await TableAsync(geste, "rcs.Diligence", ct)
            && (await EditionsV2.ColonnesAsync(geste, "rcs.Relance", ct)).Contains("IdInstance"))
            nature = (await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) g.NatureDiligence FROM rcs.Relance AS r LEFT JOIN rcs.Diligence AS g ON g.Id = r.IdDiligence
                WHERE r.IdInstance = @i ORDER BY r.Id
                """, ct, new SqlParameter("@i", o.IdInstance)) as string)?.Trim();
        if (nature == "SDCA" && await CreationPcV2.ParametreAsync(geste, "SURV_NO_FACT_BY_TYPE_DEC", ct) == "1" && await TableAsync(geste, "rcs.ReglageDiligence", ct)
            && await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) 1 FROM rcs.ReglageDiligence AS p JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = @d
                WHERE p.Niveau = 'Nature' AND p.TypeParametre = 'CritereMetier' AND p.Nom = 'TypeDecision' AND p.Valeur = d.DCJDC_TYPE_DECISION
                """, ct, new SqlParameter("@d", o.Id)) is not (null or DBNull))
            return (null, null);
        // :2747-2763 : des articles tarifes non factures d'un client.
        if (await TableAsync(geste, "v2.ARTICLE_UTILISE", ct)
            && await CompteAsync(geste, "SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_AFFRE = @a AND NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL AND ARTUT_ID_CLIEN IS NOT NULL", affaire, ct) > 0)
            return (null, NonReprisTexte($"La facture des articles tarifés de l'affaire du rôle {o.Role} (Facture.CreateFactureFromTarification et le report des encaissements en attente, RattacherEncaissementNonAffect, Facture.cs:154-233 : absent du socle de facturation, lot 22)", feminin: true));
        if (!await TableAsync(geste, "v2.FACTURE", ct)) return (null, null);
        var fac = await EditionsV2.ColonnesAsync(geste, "v2.FACTURE", ct);
        string? numero = null;
        int? client = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) d.NumeroDemande AS DMND_NUM_DEMANDE, {(fac.Contains("FACTU_ID_CLIEN") ? "f.FACTU_ID_CLIEN" : "CAST(NULL AS int)")} AS Client
            FROM rcs.Demande AS d JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.NumeroDemande
            WHERE d.IdAffaire = @a AND ISNULL(d.Etat, '') <> 'X'
            ORDER BY d.ValideeLe DESC, d.Id DESC
            """, ct, new SqlParameter("@a", affaire)))
            if (await r.ReadAsync(ct)) (numero, client) = (FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim(), r["Client"] is DBNull ? null : Convert.ToInt32(r["Client"], CultureInfo.InvariantCulture));
        if (numero is null) return (null, null);
        // Le reglage LOT2_FACTURE (ParametreEdition.GetParametreEdition, :2804), sa liste puis ses colonnes, comme le socle des editions.
        var (lus, _) = await EditionsRcsV2.ParametresAsync(geste, [new EditionsRcsV2.EditionPrevue("Facture", "LOT2_FACTURE", 0, default, null, null)], ct);
        if (lus?.GetValueOrDefault("LOT2_FACTURE") is not { } reglage)
            return (null, $"Le paramètre d'édition LOT2_FACTURE n'existe pas : la facture {numero} de l'affaire du rôle {o.Role} ne peut pas être rééditée, rien n'est enregistré.");
        var comptePc = client is { } idClient && await RelancesRsurv.Scalaire(geste, "SELECT CONVERT(int, ISNULL(EstComptePc, 0)) FROM rec.Client WHERE Id = @c", ct,
                                                                                new SqlParameter("@c", idClient)) is 1;
        // L'impression (:2828-2849) : au compte de la PC ou de la prevention, le reglage GRPAR_EDIT_FACT_COMPTE_PC du greffe ; sinon imprimee.
        var impression = true;
        if ((c.IdPc is not null || c.IdPrevention is not null) && comptePc)
            impression = await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) CONVERT(nvarchar(20), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_EDIT_FACT_COMPTE_PC'", ct)
                is string v && v.Trim() is "1" or "True" or "true";
        var p = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["CODE_ENTITE_SOURCE"] = "INSTANCE", ["VALEUR_ENTITE_SOURCE"] = c.Instance.NumeroSource ?? "", ["GROUPAGE_AUTOMATIQUE"] = "0",
            ["RECTO_VERSO"] = reglage.Valeurs.GetValueOrDefault("DMNED_RECTO_VERSO") is true ? "1" : "0",
        };
        // Recto verso pour une instance de relance SDCA ou SDBE (:2817-2821).
        if (nature is "SDCA" or "SDBE") p["RECTO_VERSO"] = "1";
        if (reglage.Valeurs.GetValueOrDefault("DMNED_TYPE_PAPIER") is string papier && papier.Length > 0) p["TYPE_PAPIER"] = papier;
        if (reglage.Valeurs.GetValueOrDefault("DMNED_NOMBRE_EXEMPLAIRE") is short nb) p["NOMBRE_EXEMPLAIRES"] = nb.ToString(CultureInfo.InvariantCulture);
        var edition = new EditionsEvenementV2.Edition
        {
            Parametres = p, TypeGeneration = reglage.TypeGeneration.Length > 0 ? reglage.TypeGeneration : "RIG_LOT_UN", LibelleImpose = "Facture",
            Impression = impression, LibelleSource = c.Nom, SansListeDestinataires = true,
        };
        // La maquette, le processus, l'affichage et l'agrafage du reglage, sur leurs colonnes (l'impression est celle de la signature).
        foreach (var colonne in new[] { "DMNED_CODE_MAQUETTE", "DMNED_CODE_PROCESSUS", "DMNED_AFF_AVANT_IMPRESSION", "DMNED_AGRAFAGE" })
            if (reglage.Valeurs.TryGetValue(colonne, out var v)) edition.Colonnes[colonne] = v;
        return (new FactureReeditee(numero, comptePc, edition), null);
    }

    /// <summary>La demande facturee reeditee prend le nom de la demande de l'instance et son drapeau facture (:2775-2777 :
    /// demandeFacture.Nom = nomDemande, facturee, Sauve).</summary>
    private static async Task EcrireFactureReediteeAsync(GesteEnCours geste, string numero, int idDemande, CancellationToken ct)
    {
        // Sur la table nommee : le socle n'admet que les ecritures dans une table nommee (GesteEnCours.ExigerEcritureV2).
        await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = (SELECT i.Nom FROM rcs.Demande AS i WHERE i.Id = @i), EstFacturee = 1 WHERE NumeroDemande = @n", ct, new SqlParameter("@i", idDemande), new SqlParameter("@n", numero));
    }

    /// <summary>
    /// Les editions que la signature cree et intercale (OPE_LISTE_ORDONNANCES.cs:3552-3687 ; _AjouterFacture, :3750-3790), pour une
    /// ordonnance, et ce qu'il faut ranger en GED avant de les ecrire (<see cref="Ged"/>) :
    ///   - la PIECE NUMERISEE (_NouvellePieceNumerisee -> DemandeEdition.CreateDemandeEditionPieceNumerisee, Edition\DemandeEdition.cs:2608-
    ///     2662) : EMISSION_SIMPLE, phase « E », « &lt;nature&gt; numérisée », source VIDIGED_INDEX, la copie conforme et le papier du type, un
    ///     exemplaire, l'imprimante de l'agent, le document GED qui pointe le document VidiGED (GedRig.CreateGedRigFromVidiged, GedRig.cs:231-
    ///     242 : GUID, base JUDICIAIRE, extension) ; le mode d'envoi de la notification (_copieModeEnvoi, :3552-3566 ; sans notification :
    ///     lettre simple, 8) ;
    ///   - la COPIE EXECUTOIRE du premier demandeur (_nouvellePieceFormuleExecutoire -> VidigedIndex.CreateDemandeEditionTitreExecutoireIP,
    ///     VidigedIndex.cs:406-427) : « Titre exécutoire IP » (« OP » pour une RP), le PDF revetu range en GED (TitreExecutoireV2.RangerAsync) ;
    ///   - leur place apres la notification (_RemplirDemandeEditionEtAjouter, :3606-3649) : le coffre de la decision a un destinataire au coffre
    ///     ouvert a la date de la decision (ADeposerCoffre(code, valeur, false), DecisionJudiciaire.cs:1840-1915 : un destinataire
    ///     institutionnel, un mandataire ou un intervenant de la PC, <see cref="CoffresOuvertsAsync"/>) -- la
    ///     notification passe au coffre, sans impression, avec son code CFECP, la piece sans impression --, la nature du Tribunal digital, puis
    ///     la piece prend le destinataire, le coffre, le lot, le courriel et l'impression de la notification, recto verso ;
    ///   - la FACTURE reeditee (_AjouterFacture) : une seule, apres la premiere notification placee, son destinataire (et, hors compte de PC,
    ///     son lot et son courriel), sinon au document interne, en fin.
    /// </summary>
    internal sealed class Intercalage(Intercalees x, TitreExecutoireV2.Titre? copieExecutoire)
    {
        private bool facturee;

        /// <summary>Le document GED de chaque piece ou copie creee, range au moment d'ecrire son edition.</summary>
        public Dictionary<EditionsEvenementV2.Edition, Func<GesteEnCours, CancellationToken, Task<string>>> Ged { get; } = new(ReferenceEqualityComparer.Instance);
        public bool OrdoNumAAjoutee => x.OrdoNumAAjoutee;
        /// <summary>CopieExecutoireDemandeur (:2921-2925) : vrai meme si le document manque a VidiGED -- RIG v2 ne pose alors rien pour le
        /// premier demandeur, ni copie ni piece (:337-346, _nouvellePieceFormuleExecutoire rend null).</summary>
        public bool CopieExecutoire => x.CopieExecutoire;
        /// <summary>La facture une fois placee (null : aucune).</summary>
        public EditionsEvenementV2.Edition? FacturePlacee { get; private set; }
        public Dictionary<EditionsEvenementV2.Edition, EditionsEvenementV2.Edition> Notifications { get; } = new();

        private void Rattacher(EditionsEvenementV2.Edition notif, EditionsEvenementV2.Edition annexe)
        {
            if (!NotificationLrar(notif) || notif.Colonnes.GetValueOrDefault("DMNED_MODE_ENVOI") is not 64
                || !notif.Impression || !annexe.Impression || annexe.Lot != notif.Lot) return;
            annexe.Colonnes["DMNED_PHASE_TRAITEMENT"] = "C";
            Notifications.Add(annexe, notif);
        }

        /// <summary>Une piece numerisee (null sans piece) ; <paramref name="notif"/> : la notification dont elle copie le mode d'envoi.</summary>
        public EditionsEvenementV2.Edition? Piece(EditionsEvenementV2.Edition? notif)
        {
            if (x.Piece is not { } p) return null;
            var e = Nouvelle(p.Libelle, p, x.TypePapier, x.CopieConforme);
            Ged[e] = async (geste, ct) =>
            {
                var numero = Guid.NewGuid().ToString("D").ToUpperInvariant();
                var login = geste.Agent.CompteWindows;
                await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
                {
                    ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_GUID_VIDIGED"] = p.Guid, ["GDRG_BASE_VIDIGED"] = TitreExecutoireV2.BaseJudiciaire,
                    ["GDRG_EXTENSION"] = p.Extension.Length > 10 ? p.Extension[..10] : p.Extension,
                    ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION",               // RIG_DEV : GED_RIG 22907237-7B19-4A9F-A199-A5B0CD0F3290
                    ["GDRG_LOGIN_NT_ARCHIVAGE"] = login.Length > 35 ? login[..35] : login, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
                }, ct);
                return numero;
            };
            CopieModeEnvoi(notif, e);
            return e;
        }

        /// <summary>La copie executoire du premier demandeur (null sans elle) ; elle copie le mode d'envoi de <paramref name="notif"/>.</summary>
        public EditionsEvenementV2.Edition? Titre(EditionsEvenementV2.Edition notif)
        {
            if (copieExecutoire is not { } t || x.Piece is not { } p) return null;
            var libelle = "Titre exécutoire " + (t.TypeInstance == "IP" ? "IP" : t.TypeInstance == "RP" ? "OP" : "");
            var e = Nouvelle(libelle, p, x.TypePapierTitre, null);
            Ged[e] = (geste, ct) => TitreExecutoireV2.RangerAsync(geste, t, ct);
            CopieModeEnvoi(notif, e);
            return e;
        }

        /// <summary>L'exemplaire greffe que le depot RCS induit ajoute (OPE_LISTE_ORDONNANCES.cs:2896-2901 : liste
        /// « Exemplaire greffe » de type INTERNE, recto verso) ; null sans piece.</summary>
        public EditionsEvenementV2.Edition? ExemplaireGreffe()
        {
            if (Piece(null) is not { } e) return null;
            e.Parametres["RECTO_VERSO"] = "1";
            // Le tableau des editions rend a ce destinataire « INTERNE » sans nom sa designation (EntiteXML.DOCUMENT_INTERNE ; RIG_DEV, 06/2025 a 03/2026 : les 182).
            e.Colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = EditionsEvenementV2.DocumentInterne;
            e.Colonnes["DMNED_TYPE_DESTINATAIRE"] = "INTERNE";
            return e;
        }

        private EditionsEvenementV2.Edition Nouvelle(string libelle, PieceOrdonnance p, string papier, string? copieConforme)
        {
            var e = new EditionsEvenementV2.Edition
            {
                Parametres = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    ["CODE_ENTITE_SOURCE"] = "VIDIGED_INDEX", ["VALEUR_ENTITE_SOURCE"] = p.Id.ToString(CultureInfo.InvariantCulture),
                    ["TYPE_PAPIER"] = papier, ["RECTO_VERSO"] = papier == "SECURISE" ? "1" : "0", ["NOMBRE_EXEMPLAIRES"] = "1", ["GROUPAGE_AUTOMATIQUE"] = "0",
                },
                TypeGeneration = "EMISSION_SIMPLE", LibelleImpose = libelle, Impression = true, LibelleSource = p.LibelleSource.Length == 0 ? null : p.LibelleSource,
                SansListeDestinataires = true,
            };
            e.Colonnes["DMNED_PHASE_TRAITEMENT"] = "E";                                           // PHASE_TRAITEMENT_GENERE (DemandeEdition.cs:2634)
            e.Colonnes["DMNED_PARAMETRAGE_COPIE_CONFORME"] = copieConforme;
            e.Colonnes["DMNED_IMPRIMANTE"] = x.Imprimante;
            e.Colonnes["DMNED_MEDIA"] = "IMPR";
            e.Colonnes["DMNED_PARAMETRE_GENERATION"] = null;                                       // RIG_DEV : NULL (DEMANDE_EDITION 4422845, 4422849)
            e.Colonnes["DMNED_TYPE_DESTINATAIRE"] = null;
            return e;
        }

        /// <summary>_copieModeEnvoi (:3552-3566) : sans notification, lettre simple (TYPE_MODE_ENVOI.Simple = 8) ; sinon son mode d'envoi,
        /// son courriel et son modele.</summary>
        private static void CopieModeEnvoi(EditionsEvenementV2.Edition? notif, EditionsEvenementV2.Edition e)
        {
            if (notif is null) { e.Colonnes["DMNED_MODE_ENVOI"] = 8; return; }
            e.Courriels = notif.Courriels;
            foreach (var colonne in new[] { "DMNED_MODE_ENVOI", "DMNED_EMAIL_TYPE", "DMNED_EMAIL_SUJET", "DMNED_EMAIL_CORPS" })
                if (notif.Colonnes.TryGetValue(colonne, out var v)) e.Colonnes[colonne] = v;
        }

        /// <summary>_RemplirDemandeEditionEtAjouter (:3606-3649) : place <paramref name="piece"/> (la piece ou la copie) apres <paramref name="notif"/>.</summary>
        public void Remplir(List<EditionsEvenementV2.Edition> final, EditionsEvenementV2.Edition? piece, EditionsEvenementV2.Edition notif, Ordre ordre)
        {
            if (piece is null) return;
            var cible = notif.Cible;
            if (x.CoffreDecision is { } coffre && cible is not null
                && x.CoffresOuverts.TryGetValue((GenreCoffre(cible.Code), cible.Valeur), out var ouvert) && ouvert <= x.DateDecision)
            {
                notif.Coffre = true;
                notif.Impression = false;
                notif.Colonnes["DMNED_CODE_CFECP"] = coffre;
                piece.Impression = false;
            }
            if (x.NatureDocTd is { } td) notif.Colonnes["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = td;
            piece.OrdreGroupe = ordre.Suivant();
            piece.Cible = cible?.Copie();
            piece.Colonnes["DMNED_TYPE_DESTINATAIRE"] = cible is null ? null : "ENTITE";
            piece.Coffre = notif.Coffre;
            piece.Colonnes["DMNED_CODE_CFECP"] = notif.Colonnes.GetValueOrDefault("DMNED_CODE_CFECP");
            piece.Parametres["RECTO_VERSO"] = "1";
            piece.Lot = notif.Lot;
            piece.Colonnes["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = notif.Colonnes.GetValueOrDefault("DMNED_TRIBUNAL_DIGITAL_NATURE_DOC");
            piece.Courriels = notif.Courriels;
            piece.Impression = notif.Impression;
            Rattacher(notif, piece);
            final.Add(piece);
        }

        /// <summary>_AjouterFacture (:3750-3790) : la facture, une seule fois, apres <paramref name="notif"/> (null : au document interne) ;
        /// vrai si elle est placee ici.</summary>
        public bool Facturer(List<EditionsEvenementV2.Edition> final, EditionsEvenementV2.Edition? notif, Ordre ordre)
        {
            if (facturee || x.Facture is not { } f) return false;
            facturee = true;
            var e = f.Edition;
            e.Colonnes["DMNED_PARAMETRE_GENERATION"] = $"<PARAMETRES HAS_OBSERVATION=\"0\" NUM_DEMANDE=\"{f.NumeroDemande}\" />";
            e.OrdreGroupe = ordre.Suivant();
            if (notif is not null)
            {
                var d = notif.Cible;
                e.Cible = d is null ? null : f.ComptePc
                    ? new EditionsEvenementV2.Destinataire { ParDefaut = d.ParDefaut, Code = d.Code, Valeur = d.Valeur, Libelle = d.Libelle, Adresse = d.Adresse, Email = d.Email, NomCoffre = d.NomCoffre, Cle = d.Cle, Pays = d.Pays, Reference = d.Reference }
                    : d.Copie();
                if (!f.ComptePc)
                {
                    e.Lot = notif.Lot;
                    e.Colonnes["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = notif.Colonnes.GetValueOrDefault("DMNED_TRIBUNAL_DIGITAL_NATURE_DOC");
                    // Jamais au coffre-fort : RIG v2 y copie le coffre de la notification (:3831-3832), mais son tableau des editions ne le garde pas sur une
                    // facture (RIG_DEV, 09/2025 a 03/2026 : 512 des 516 factures d'un courrier depose n'y sont pas ; DEMAT_CFEC_DMNED).
                    e.Courriels = notif.Courriels;
                }
            }
            if (f.DestinatairePc is { } pc)
            {
                // :3083-3092 : l'adresse, le code, la valeur et la designation de la PC ; ni nature du Tribunal digital.
                e.Cible = pc.Copie();
                e.Cible.ParDefaut = "1";
                e.Colonnes["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = null;
            }
            CopieModeEnvoi(notif, e);
            if (notif is not null && !f.ComptePc && f.DestinatairePc is null) Rattacher(notif, e);
            final.Add(e);
            FacturePlacee = e;
            return true;
        }
    }

    /// <summary>L'auteur de la signature d'un changement de juge (ETJCMA_AUTEUR_ORDOSIGN, OPE_LISTE_ORDONNANCES.cs:3342 : « <nom> <prenom> »
    /// de l'utilisateur, « (inconnu) » sans lui) : le nom et le prenom du compte de l'agent (soc.Compte), 128 caracteres au plus.</summary>
    private static async Task<string> AuteurSignatureAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Nom, Prenom FROM soc.Compte WHERE CompteWindows = @c", ct, new SqlParameter("@c", geste.Agent.CompteWindows));
        var nom = await r.ReadAsync(ct) ? $"{FormeLigne.Texte(r, "Nom")} {FormeLigne.Texte(r, "Prenom")}".Trim() : "";
        return nom.Length > 0 ? (nom.Length > 128 ? nom[..128] : nom) : "(inconnu)";
    }

    /// <summary>Un changement de juge-commissaire a appliquer a la signature : la ligne en attente, l'ancien juge de la PC (sa ligne
    /// ETRE_JUGE_COMM et son juge), le nouveau juge, la fonction.</summary>
    private sealed record ChangementJuge(int IdAttente, int IdPc, int IdAncien, int IdJugeAncien, int IdJugeNouveau, string Fonction);

    /// <summary>
    /// Le changement en attente de l'ordonnance et le juge a remplacer, controles comme la validation de RIG v2 (DoVerifier,
    /// OPE_LISTE_ORDONNANCES.cs:1767-1810, ses messages au mot pres, toutes les erreurs de la ligne) : un et un seul changement en attente
    /// (EtreJugeCommEnAttente.cs:105-108), pas encore signe, sa procedure collective, le juge a remplacer une seule fois en mission dans
    /// la PC (ListeJuges_PC, ProcedureCollective.cs:2209 : jointure JUGE) a la fonction du changement (titulaire « JCT » : JCT ou JC ;
    /// suppleant « JCS » : JCS), le nouveau juge pas deja en mission. Le nom d'un juge : Juge.NomComplet (Outils.FormerNomComplet,
    /// Outils.cs:663-669 : « <civilite abregee> <nom> <prenom> »).
    /// </summary>
    private static async Task<(ChangementJuge? Changement, string? Refus)> ChangementJugeAsync(GesteEnCours geste, Ordonnance o, CancellationToken ct)
    {
        var role = o.Role;
        var attentes = new List<(int Id, int? Pc, int? Ancien, int? Nouveau, string Type, DateTime? Signe)>();
        await using (var r = await geste.LireAsync("""
            SELECT ETJCMA_ID_ETJCMA, ETJCMA_ID_PRCLL, ETJCMA_ID_JUG_A_REMPLACER, ETJCMA_ID_JUG_NOUVEAU, ETJCMA_TYPE_CHANGEMENT_JUGE, ETJCMA_DATE_ORDOSIGN
            FROM v2.ETRE_JUGE_COMM_EN_ATTENTE WHERE ETJCMA_ID_DCJDC = @d ORDER BY ETJCMA_ID_ETJCMA
            """, ct, new SqlParameter("@d", o.Id)))
            while (await r.ReadAsync(ct))
                attentes.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2), r.IsDBNull(3) ? null : r.GetInt32(3),
                              FormeLigne.Texte(r, "ETJCMA_TYPE_CHANGEMENT_JUGE"), FormeLigne.DateDe(r, "ETJCMA_DATE_ORDOSIGN")));
        if (attentes.Count == 0) return (null, $"Il n'y a pas de changement de juge commissaire en attente pour la décision judiciaire {role}");
        if (attentes.Count > 1) return (null, $"Il n'y a plusieurs changements de juges commissaires en attente pour la décision judiciaire {role}");
        var a = attentes[0];
        if (a.Signe is { } signe)
            return (null, $"Le changement de juge commissaire en attente pour la décision judiciaire {role} à déjà été traité le {signe.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}");
        string? rolePc = null;
        if (a.Pc is { } idPc)
            await using (var r = await geste.LireAsync("SELECT PRCLL_NUM_PC FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @p", ct, new SqlParameter("@p", idPc)))
                if (await r.ReadAsync(ct)) rolePc = FormeLigne.Texte(r, "PRCLL_NUM_PC");
        if (rolePc is null) return (null, $"Impossible de trouver la procédure collective pour le changements de juges commissaires en attente {role}");

        var civilite = await CompteAsync(geste, "SELECT CASE WHEN COL_LENGTH(@a, 'LibelleAbrege') IS NULL THEN 0 ELSE 1 END", "ref.Civilite", ct) == 1;
        async Task<string> NomAsync(int? idJuge)
        {
            if (idJuge is null) return "";
            await using var r = await geste.LireAsync($"""
                SELECT j.JUG_CIVILITE, {(civilite ? "(SELECT TOP (1) cv.LibelleAbrege FROM ref.Civilite AS cv WHERE cv.Code = j.JUG_CIVILITE)" : "CAST(NULL AS varchar(40))")} AS Abrege,
                       j.JUG_NOM, j.JUG_PRENOM FROM v2.JUGE AS j WHERE j.JUG_ID_JUG = @j
                """, ct, new SqlParameter("@j", idJuge.Value));
            if (!await r.ReadAsync(ct)) return "";
            var civ = FormeLigne.Texte(r, "JUG_CIVILITE");
            return (civ is "PM" or "ND" ? $"{FormeLigne.Texte(r, "JUG_NOM")} {FormeLigne.Texte(r, "JUG_PRENOM")}"
                                        : $"{FormeLigne.Texte(r, "Abrege")} {FormeLigne.Texte(r, "JUG_NOM")} {FormeLigne.Texte(r, "JUG_PRENOM")}").Trim();
        }
        var enMission = new List<(int Id, int Juge, string Fonction)>();
        await using (var r = await geste.LireAsync("""
            SELECT e.ETJCM_ID_ETJCM, e.ETJCM_ID_JUG, e.ETJCM_FONCTION_PC FROM v2.ETRE_JUGE_COMM AS e JOIN v2.JUGE AS g ON g.JUG_ID_JUG = e.ETJCM_ID_JUG
            WHERE e.ETJCM_ID_PRCLL = @pc AND e.ETJCM_FIN_MISSION = 0 ORDER BY e.ETJCM_FONCTION_PC DESC, e.ETJCM_NUM_ORDRE, e.ETJCM_ID_ETJCM
            """, ct, new SqlParameter("@pc", a.Pc!.Value)))
            while (await r.ReadAsync(ct)) enMission.Add((r.GetInt32(0), r.GetInt32(1), FormeLigne.Texte(r, "ETJCM_FONCTION_PC")));
        var erreurs = new List<string>();
        var aRemplacer = enMission.Where(e => e.Juge == a.Ancien).ToList();
        if (aRemplacer.Count == 0)
            erreurs.Add($"Le juge '{await NomAsync(a.Ancien)}' à remplacer n'est pas présent la procédure collective {rolePc} ({role})");
        else if (aRemplacer.Count == 1)
        {
            var fonction = aRemplacer[0].Fonction;
            if (a.Type == "JCT" && fonction is not ("JCT" or "JC"))
                erreurs.Add($"Le juge titulaire '{await NomAsync(a.Ancien)}' à remplacer n'a pas la bonne fonction dans la procédure collective {rolePc} ({role})");
            else if (a.Type == "JCS" && fonction != "JCS")
                erreurs.Add($"Le juge suppléant '{await NomAsync(a.Ancien)}' à remplacer n'a pas la bonne fonction dans la procédure collective {rolePc} ({role})");
        }
        else erreurs.Add($"Le juge '{await NomAsync(a.Ancien)}' à remplacer est présent plusieurs fois la procédure collective {rolePc} ({role})");
        if (enMission.Any(e => e.Juge == a.Nouveau))
            erreurs.Add($"Le nouveau juge '{await NomAsync(a.Nouveau)}' est déjà présent dans la procédure collective {rolePc} ({role})");
        if (erreurs.Count > 0 || a.Nouveau is null) return (null, erreurs.Count > 0 ? string.Join(" ; ", erreurs) : $"Il n'y a pas de changement de juge commissaire en attente pour la décision judiciaire {role}");
        var ancien = aRemplacer[0];
        return (new ChangementJuge(a.Id, a.Pc.Value, ancien.Id, ancien.Juge, a.Nouveau.Value, ancien.Fonction), null);
    }

    /// <summary>L'evenement SURVENU de ce code deja pose ce jour sur l'instance (_DoGenererEvenementsProcedure, :2546) ; null sinon.</summary>
    private static async Task<EditionsEvenementV2.Evenement?> EvenementDuJourAsync(GesteEnCours geste, int idInstance, string code, DateTime jour, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) EVNPR_ID_EVNPR, EVNPR_NUMERO_SOURCE, EVNPR_DATE, EVNPR_NUM_ORDRE, CONVERT(bit, ISNULL(EVNPR_AVEC_PIECE_NUMERISE, 0)) AS Piece
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c AND EVNPR_SURVENU = 1 AND CONVERT(date, EVNPR_DATE) = @jour
            ORDER BY EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@c", code), new SqlParameter("@jour", jour));
        if (!await r.ReadAsync(ct)) return null;
        return new EditionsEvenementV2.Evenement(code, FormeLigne.Texte(r, "EVNPR_NUMERO_SOURCE"), FormeLigne.DateDe(r, "EVNPR_DATE"),
            r["EVNPR_NUM_ORDRE"] is DBNull ? null : Convert.ToInt16(r["EVNPR_NUM_ORDRE"], CultureInfo.InvariantCulture), r["Piece"] is true)
        { Id = Convert.ToInt32(r["EVNPR_ID_EVNPR"], CultureInfo.InvariantCulture) };
    }

    /// <summary>Le compteur « ordre » de la validation (OPE_LISTE_ORDONNANCES.cs:2610), de 1 en 1 sur toutes les ordonnances cochees.</summary>
    internal sealed class Ordre
    {
        public int Valeur { get; private set; } = 1;
        public int Suivant() => Valeur++;
    }

    /// <summary>Une partie telle que l'ordre des editions la lit : sa qualite (D, F, I), son numero source, ses mandataires postulant et
    /// plaidant, sa copie de la decision (PRT_COPIE_DECISION).</summary>
    internal sealed record PartieOrdre(char Qualite, string Source, string Postulant, string Plaidant, bool CopieDecision);

    /// <summary>Les parties de l'instance, dans l'ordre d'Instance.ListeParties (PRT_NUM_ORDRE) ; une colonne que la base n'a pas vaut vide.</summary>
    private static async Task<List<PartieOrdre>> PartiesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "v2.PARTIE", ct);
        if (!col.Contains("PRT_QUALIF_PARTIE")) return [];
        string C(string c, string type) => col.Contains(c) ? c : $"CAST(NULL AS {type}) AS {c}";
        var parties = new List<PartieOrdre>();
        await using var r = await geste.LireAsync($"""
            SELECT PRT_QUALIF_PARTIE, {C("PRT_NUMERO_SOURCE", "varchar(40)")}, {C("PRT_ID_MNDTR_POS", "int")}, {C("PRT_ID_MNDTR_PLAI", "int")},
                   {C("PRT_COPIE_DECISION", "bit")}
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance));
        while (await r.ReadAsync(ct))
            if (FormeLigne.Texte(r, "PRT_QUALIF_PARTIE") is { Length: > 0 } q)
                parties.Add(new PartieOrdre(q[0], FormeLigne.Texte(r, "PRT_NUMERO_SOURCE"), FormeLigne.Texte(r, "PRT_ID_MNDTR_POS"),
                                            FormeLigne.Texte(r, "PRT_ID_MNDTR_PLAI"), r["PRT_COPIE_DECISION"] is true));
        return parties;
    }

    /// <summary>
    /// L'ORDRE des editions de la signature (OPE_LISTE_ORDONNANCES.cs:2911-3060), sur les editions decoupees par destinataire :
    ///   1. celles des DEMANDEURS (:2927-2964) -- une edition est pour un demandeur si son destinataire porte son numero source, ou si elle
    ///      va a son postulant ou a son plaidant sous un code « PART_...D » ; parcourue demandeur par demandeur, elle recoit l'ordre suivant
    ///      a chaque demandeur qu'elle vise (RIG v2 ne sort de la boucle des demandeurs que pour une notification « NOTIF ») ;
    ///   2. celles des DEFENDEURS (:2968-2995), puis des INTERVENANTS (:2999-3026), « PART_...F » / « PART_...I » : une notification a une
    ///      partie sans copie de la decision (PRT_COPIE_DECISION) est retiree ;
    ///   3. le reste, dans l'ordre (:3049-3070).
    /// Apres chaque NOTIFICATION placee (<see cref="Intercalage"/>) : la piece numerisee de l'ordonnance (:2943-2950, :2987-2988,
    /// :3022-3023, :3065-3066) -- au premier demandeur, sa copie executoire a la place (:2943-2946), et rien si l'ordonnance est en plusieurs
    /// exemplaires (:2919-2920, :2951-2953 : « ils vont donner un original ») -- puis la facture, une seule fois (:2955-2958) ; en fin, la
    /// facture pas encore placee au document interne (:3075-3077) et, si aucune piece n'a ete placee, la piece au document interne
    /// (:3095-3103). Puis une edition « EDIT_LRAR » (l'imprime JLRAR) sans LRAR envoyee au meme destinataire n'est pas imprimee (LRAR
    /// orphelin, :3114-3127), la facture n'est pas imprimee si rien d'autre ne l'est (:3129-3134), et aucune n'est en groupage automatique
    /// (:3136). Les editions du changement de juge (:3028-3044) visent des juges de la PC, que le calcul ne lit pas.
    /// </summary>
    // fix-ok: lot 20 du plan-0b5d53ce (04/12/2026, 3e passage) -- cause mesuree : la signature refusait 22 480 des 22 546 ordonnances
    // signees de RIG_DEV depuis 2025 (piece numerisee) et les 4 886 sur 6 779 dont la facture est une reedition ; RIG_DEV 7020441 montre
    // la piece et la facture intercalees apres la notification (NUM_ORDRE_GROUPE 219, 220, 225).
    internal static List<EditionsEvenementV2.Edition> Ordonner(List<EditionsEvenementV2.Edition> editions, List<PartieOrdre> parties, Ordre ordre,
                                                              Intercalage? x = null)
    {
        var final = new List<EditionsEvenementV2.Edition>();
        var reste = new List<EditionsEvenementV2.Edition>(editions);
        void Placer(EditionsEvenementV2.Edition e)
        {
            e.OrdreGroupe = ordre.Suivant();
            if (!final.Contains(e)) final.Add(e);
            reste.Remove(e);
        }
        bool Notif(EditionsEvenementV2.Edition e) => e.TypeDocument == "NOTIF";
        var aucunePiece = true;
        void Piece(EditionsEvenementV2.Edition notif)
        {
            x?.Remplir(final, x.Piece(notif), notif, ordre);
            aucunePiece = false;                                                                 // meme sans piece (:2988-2989)
        }
        void Facturer(EditionsEvenementV2.Edition? notif) => x?.Facturer(final, notif, ordre);
        var ordoNum = x?.OrdoNumAAjoutee ?? true;
        var copieExecutoire = x?.CopieExecutoire ?? false;
        foreach (var e in editions)
            foreach (var p in parties.Where(p => p.Qualite == 'D'))
                if (Pour(e, p, 'D'))
                {
                    Placer(e);
                    if (!Notif(e)) continue;
                    if (ordoNum)
                    {
                        if (copieExecutoire)
                        {
                            x?.Remplir(final, x.Titre(e), e, ordre);
                            aucunePiece = false;
                            copieExecutoire = false;                                             // pour le premier demandeur seulement
                        }
                        else Piece(e);
                    }
                    else ordoNum = true;
                    Facturer(e);
                    break;
                }
        foreach (var qualite in new[] { 'F', 'I' })
            foreach (var e in reste.ToList())
                foreach (var p in parties.Where(p => p.Qualite == qualite))
                    if (Pour(e, p, qualite))
                    {
                        if (Notif(e) && !p.CopieDecision) reste.Remove(e);
                        else
                        {
                            Placer(e);
                            if (Notif(e)) { Piece(e); Facturer(e); }
                        }
                        break;
                    }
        foreach (var e in reste.ToList())
        {
            Placer(e);
            if (Notif(e)) { Piece(e); Facturer(e); }
        }
        Facturer(null);
        if (aucunePiece && x?.Piece(null) is { } interne)
        {
            interne.OrdreGroupe = ordre.Suivant();
            interne.Parametres["RECTO_VERSO"] = "1";
            final.Add(interne);
        }
        // LRAR orphelin : un imprime sans lettre LRAR au meme destinataire.
        var envois = final.Where(e => e.Parametres.GetValueOrDefault("MODE_ENVOI") == "LRAR").ToList();
        foreach (var imprime in final.Where(e => e.Parametres.GetValueOrDefault("CODE_PROCESSUS") == "EDIT_LRAR"))
            if (envois.FirstOrDefault(e => e.Cible?.Code == imprime.Cible?.Code && e.Cible?.Valeur == imprime.Cible?.Valeur) is { } lie) envois.Remove(lie);
            else imprime.Impression = false;
        if (x?.FacturePlacee is { } facture && final.Where(e => !ReferenceEquals(e, facture)).All(e => !e.Impression)) facture.Impression = false;
        foreach (var e in final) e.Parametres["GROUPAGE_AUTOMATIQUE"] = "0";
        return final;
    }

    /// <summary>L'edition est-elle pour la partie <paramref name="p"/> de qualite <paramref name="qualite"/> (:2930-2934) : son destinataire
    /// porte le numero source de la partie, ou va a son postulant ou a son plaidant sous un code « PART_...&lt;qualite&gt; ».</summary>
    private static bool Pour(EditionsEvenementV2.Edition e, PartieOrdre p, char qualite)
    {
        var (code, valeur) = (e.Cible?.Code ?? "", e.Cible?.Valeur ?? "");
        var mandataire = code.StartsWith("PART_", StringComparison.Ordinal) && code.EndsWith(qualite);
        // RIG v2 compare les chaines telles quelles : un document interne (valeur « ») va a un demandeur sans numero source.
        return valeur == p.Source || (mandataire && p.Postulant.Length > 0 && valeur == p.Postulant)
            || (mandataire && p.Plaidant.Length > 0 && valeur == p.Plaidant);
    }

    /// <summary>Les mesures liees des decisions datees de l'instance (_DoSauver, :3365-3387) : creees s'il le faut, ouvertes a la date de
    /// leur decision, numerotees JMEXP ; rend les numeros attribues, ou le refus de la numerotation.</summary>
    private static async Task<(List<string> Nouvelles, string? Refus)> MesuresLieesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var aTraiter = new List<(int Decision, DateTime Date, string Type, int? Mesure, string Numero, string Role)>();
        await using (var r = await geste.LireAsync("""
            SELECT d.DCJDC_ID_DCJDC, d.DCJDC_DATE, td.R_TYPEDECISI_TYPE_MESURE_LIE, m.MSINS_ID_MSINS, m.MSINS_NUM_MESURE, i.INSTN_NUM_ROLE
            FROM v2.DECISION_JUDICIAIRE AS d
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
            JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            OUTER APPLY (SELECT TOP (1) x.MSINS_ID_MSINS, x.MSINS_NUM_MESURE FROM v2.MESURE AS x WHERE x.MSINS_ID_DCJDC = d.DCJDC_ID_DCJDC ORDER BY x.MSINS_ID_MSINS) AS m
            WHERE d.DCJDC_ID_INSTN = @i AND ISNULL(td.R_TYPEDECISI_TYPE_MESURE_LIE, '') <> '' AND d.DCJDC_DATE IS NOT NULL
            ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct))
                aTraiter.Add((Convert.ToInt32(r["DCJDC_ID_DCJDC"], CultureInfo.InvariantCulture), (DateTime)r["DCJDC_DATE"],
                              FormeLigne.Texte(r, "R_TYPEDECISI_TYPE_MESURE_LIE"),
                              r["MSINS_ID_MSINS"] is DBNull ? null : Convert.ToInt32(r["MSINS_ID_MSINS"], CultureInfo.InvariantCulture),
                              FormeLigne.Texte(r, "MSINS_NUM_MESURE"), FormeLigne.Texte(r, "INSTN_NUM_ROLE")));
        var nouvelles = new List<string>();
        foreach (var (decision, dateDecision, type, mesure, numeroLu, role) in aTraiter)
        {
            var id = mesure ?? await geste.InsererAsync("v2.MESURE", "MSINS_ID_MSINS", new Dictionary<string, object?>
            {
                ["MSINS_ID_DCJDC"] = decision, ["MSINS_ID_INSTN"] = idInstance, ["MSINS_NUM_ORDRE"] = (short)1, ["MSINS_TYPE_MESURE"] = type,
                ["MSINS_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            }, ct);
            var numero = numeroLu;
            if (numero.Length == 0)
            {
                var n = await geste.AttribuerNumeroAsync(new DemandeNumero("JMEXP", dateDecision.Year), ct);
                if (n.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero))
                    return ([], $"Numéro de mesure JMEXP {dateDecision.Year} du rôle {role} : {n.Message ?? "aucun numéro donné"} (code {n.Code}).");
                numero = n.Numero;
                nouvelles.Add(numero);
            }
            await geste.EcrireAsync("UPDATE v2.MESURE SET MSINS_DATE_OUVERTURE = @date, MSINS_NUM_MESURE = @num WHERE MSINS_ID_MSINS = @m", ct,
                new SqlParameter("@date", dateDecision), new SqlParameter("@num", numero), new SqlParameter("@m", id));
        }
        return (nouvelles, null);
    }

    /// <summary>Les numeros de la demande : le role, puis les minutes des decisions de l'instance, puis ses mesures numerotees
    /// (:3361-3384), coupes a la colonne (DMND_LES_NUMEROS, 128).</summary>
    private static async Task<string> NumerosAsync(GesteEnCours geste, Ordonnance o, CancellationToken ct)
    {
        var numeros = new List<string> { o.Role };
        await using (var r = await geste.LireAsync("""
            SELECT DCJDC_NUM_REPERTOIRE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i AND DCJDC_NUM_REPERTOIRE IS NOT NULL ORDER BY DCJDC_NUM_ORDRE, DCJDC_ID_DCJDC
            """, ct, new SqlParameter("@i", o.IdInstance)))
            while (await r.ReadAsync(ct)) numeros.Add(r.GetString(0));
        await using (var r = await geste.LireAsync("""
            SELECT m.MSINS_NUM_MESURE FROM v2.MESURE AS m JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = m.MSINS_ID_DCJDC
            WHERE d.DCJDC_ID_INSTN = @i AND m.MSINS_NUM_MESURE IS NOT NULL ORDER BY d.DCJDC_NUM_ORDRE, m.MSINS_ID_MSINS
            """, ct, new SqlParameter("@i", o.IdInstance)))
            while (await r.ReadAsync(ct)) numeros.Add(r.GetString(0));
        return string.Join(" ", numeros.Where(x => x.Length > 0));
    }

    private static async Task<bool> TableAsync(GesteEnCours geste, string table, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT CONVERT(bit, CASE WHEN OBJECT_ID(@t) IS NULL THEN 0 ELSE 1 END)", ct, new SqlParameter("@t", table));
        return await r.ReadAsync(ct) && r.GetBoolean(0);
    }

    private static async Task<int> CompteAsync(GesteEnCours geste, string sql, object parametre, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@a", parametre));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    /// <summary>Un reglage du greffe (PARAMETRAGE de RIG v2, repris dans soc.Reglage) ; null s'il est absent ou vide.</summary>
    private static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = @c AND Valeur <> ''", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
    }

    // ------------------------------------------------------------------------------------------------ LE DEPOT RCS INDUIT

    /// <summary>Le depot RCS qu'induit la signature d'une ordonnance acceptee (Instance.CreerDepotInduitOPE, Instance.cs:5008-5130), lu
    /// avant toute ecriture : le processus du parametrage OP RCS de son code affaire, le dossier RCS du premier demandeur, la categorie et
    /// la serie du numero, les pieces par defaut de l'evenement RCS, la prorogation d'un DPR (le chef PROAG), le destinataire du certificat
    /// de depot et les parametres d'edition du certificat et du Kbis.</summary>
    private sealed record DepotInduit(string CodeProcessus, string CodeEvenement, DepotsRcsV2.EntiteRcs Entite, string Categorie, string Serie,
        IReadOnlyList<string> Pieces, DateTime? Cloture, DateTime? LimiteAgo, string Designation, int? IdAdresse, string ValeurDestinataire, string Reference,
        EditionsV2.ParametreEdition Certificat, EditionsV2.ParametreEdition? Kbis, string DeveloppeEvenement);

    /// <summary>Le premier demandeur de l'instance (ListePartiesDemandeur : PRT_QUALIF_PARTIE « D », par PRT_NUM_ORDRE) : son dossier RCS
    /// et le destinataire du certificat -- son postulant s'il en a un, lui sinon (Instance.cs:5114-5127).</summary>
    private sealed record Demandeur(int? IdDossier, string Designation, int? IdAdresse, string Valeur, string Reference);

    private static async Task<Demandeur?> DemandeurAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colMandataire = await EditionsV2.ColonnesAsync(geste, "v2.MANDATAIRE", ct);
        var colPartie = await EditionsV2.ColonnesAsync(geste, "v2.PARTIE", ct);
        var civilites = await TableAsync(geste, "ref.Civilite", ct);
        string M(string c) => colMandataire.Contains(c) ? $"m.{c}" : "NULL";
        string P(string c) => colPartie.Contains(c) ? $"p.{c}" : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) {P("PRT_ID_DSRCS")} AS IdDossier, p.PRT_DESIGNATION, {P("PRT_ID_ADRBS")} AS AdressePartie, {P("PRT_NUMERO_SOURCE")} AS Source, {P("PRT_REFERENCES")} AS Reference,
                   {M("MNDTR_ID_MNDTR")} AS IdMandataire, {M("MNDTR_CIVILITE")} AS Civilite, {M("MNDTR_NOM")} AS NomMandataire,
                   {M("MNDTR_ID_ADRBS")} AS AdresseMandataire,
                   {(civilites ? "(SELECT TOP (1) cv.LibelleAbrege FROM ref.Civilite AS cv WHERE cv.Code = m.MNDTR_CIVILITE)" : "NULL")} AS Abrege
            FROM v2.PARTIE AS p
            {(colMandataire.Contains("MNDTR_ID_MNDTR") && colPartie.Contains("PRT_ID_MNDTR_POS") ? "LEFT JOIN v2.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS" : "OUTER APPLY (SELECT CAST(NULL AS int) AS MNDTR_ID_MNDTR) AS m")}
            WHERE p.PRT_ID_INSTN = @i AND p.PRT_QUALIF_PARTIE = 'D' ORDER BY p.PRT_NUM_ORDRE, p.PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance));
        if (!await r.ReadAsync(ct)) return null;
        int? Entier(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        var idDossier = Entier("IdDossier");
        if (Entier("IdMandataire") is { } mandataire)
        {
            // Mandataire.NomComplet : Outils.FormerNomComplet (Outils.cs:663-669), l'abrege de la civilite sauf PM et ND.
            var civilite = FormeLigne.Texte(r, "Civilite").Trim();
            var nom = civilite is "PM" or "ND" ? FormeLigne.Texte(r, "NomMandataire") : $"{FormeLigne.Texte(r, "Abrege")} {FormeLigne.Texte(r, "NomMandataire")}";
            return new Demandeur(idDossier, nom.Trim(), Entier("AdresseMandataire"), mandataire.ToString(CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Reference"));
        }
        return new Demandeur(idDossier, FormeLigne.Texte(r, "PRT_DESIGNATION"), Entier("AdressePartie"), FormeLigne.Texte(r, "Source"), FormeLigne.Texte(r, "Reference"));
    }

    /// <summary>Le depot induit de l'ordonnance <paramref name="o"/> (voir <see cref="DepotInduit"/>) ; (null, null) quand RIG v2 n'en ecrit
    /// pas : type de decision absent ou refuse (:2890-2892), code affaire sans processus de depot (:5028-5030), demandeur sans dossier
    /// RCS (:5032), instance qui a deja son action du registre (:5012-5026) ; le refus de ce que la V3 ne sait pas ecrire.</summary>
    private static async Task<(DepotInduit? Induit, string? Refus)> DepotInduitAsync(GesteEnCours geste, Ordonnance o, Contexte c, CancellationToken ct)
    {
        if (c.SansType || c.CodeAffaire.Length == 0 || !await TableAsync(geste, "v2.PARAMETRAGE_OP_RCS", ct) || !await TableAsync(geste, "rcs.TypeEvenementRegistre", ct))
            return (null, null);
        var avecAccepte = (await EditionsV2.ColonnesAsync(geste, "v2.TYPE_DECISION", ct)).Contains("R_TYPEDECISI_ACCEPTE");
        var avecDeveloppe = (await EditionsV2.ColonnesAsync(geste, "rcs.TypeEvenementRegistre", ct)).Contains("LibelleDeveloppe");
        string code, evenement, developpe;
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(p.R_PARAMOPRCS_CODE_PROC_DEPOT_RCS, '') AS Processus, ce.Code AS Evenement,
                   CONVERT(bit, {(avecAccepte ? "ISNULL(td.R_TYPEDECISI_ACCEPTE, 1)" : "1")}) AS Accepte,
                   {(avecDeveloppe ? "ce.LibelleDeveloppe" : "CAST(NULL AS varchar(1))")} AS Developpe
            FROM v2.DECISION_JUDICIAIRE AS d
            JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = @a
            JOIN rcs.TypeEvenementRegistre AS ce ON ce.Code = ca.R_CODEAFFAIR_CODE_EVE_RCS
            JOIN v2.PARAMETRAGE_OP_RCS AS p ON p.R_PARAMOPRCS_VALEUR = ce.ParametreOperation
            WHERE d.DCJDC_ID_DCJDC = @d
            """, ct, new SqlParameter("@a", c.CodeAffaire), new SqlParameter("@d", o.Id)))
        {
            if (!await r.ReadAsync(ct) || r["Accepte"] is not true) return (null, null);
            (code, evenement, developpe) = (FormeLigne.Texte(r, "Processus").Trim(), FormeLigne.Texte(r, "Evenement"), FormeLigne.Texte(r, "Developpe"));
        }
        if (code.Length == 0) return (null, null);
        if (await DemandeurAsync(geste, o.IdInstance, ct) is not { IdDossier: { } idDossier } demandeur) return (null, null);
        if (await CompteAsync(geste, "SELECT COUNT(*) FROM rcs.Action WHERE IdInstance = @a", o.IdInstance, ct) > 0) return (null, null);

        string numero;
        await using (var r = await geste.LireAsync("SELECT NumeroGestion FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", idDossier)))
            numero = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroGestion") : "";
        if (numero.Length == 0 || await DepotsRcsV2.TrouverAsync(geste, numero, ct) is not { EstDossier: true } entite)
            return (null, $"Le dossier RCS du demandeur de l'ordonnance du rôle {o.Role} (identifiant {idDossier}) est introuvable : le dépôt {code} que sa signature induit ne peut pas être écrit.");

        // La categorie et la serie du numero : TYPE_RCS.GetCategorieDepot (TYPE_RCS.cs:117-135) -- « P » pour un DPR, numerote dans la
        // serie RA4 (« RCS numéro de dépôt, actes de prorogation », lettre P : NUMERO_METIER de RIG_DEV, lu le 03/12/2026) ; un DAS comme
        // le depot d'actes saisi (DepotsRcsV2.NumerotationDepotActes). Un autre processus n'a pas de categorie dans RIG v2.
        string categorie, serie;
        if (code == "DPR") (categorie, serie) = ("P", "RA4");
        else if (code is "DAS" or "DASBEN") (categorie, serie, _) = DepotsRcsV2.NumerotationDepotActes(entite);
        else return (null, $"Le dépôt {code} que la signature de l'ordonnance du rôle {o.Role} induit n'a pas de catégorie dans RIG v2 (TYPE_RCS.GetCategorieDepot : DAS et DPR) : il n'est pas repris par RIG v3, faire {Objet} dans RIG v2.");

        // Les pieces : ABREGE_PIECE_DEFAUT de l'evenement RCS, generiques ou de la forme juridique de l'inscrit (ABREGE_PIECE_DEFAUT.cs:58-63).
        var pieces = new List<string>();
        if (await TableAsync(geste, "rcs.PieceParDefaut", ct))
        {
            var avecForme = await TableAsync(geste, "ref.FormeJuridique", ct)
                            && (await EditionsV2.ColonnesAsync(geste, "ref.FormeJuridique", ct)).Contains("CompatibilitePiece");
            await using var r = await geste.LireAsync($"""
                SELECT a.TypeActe FROM rcs.PieceParDefaut AS a
                WHERE a.TypeEvenement = @e AND (a.FamilleForme IS NULL
                      {(avecForme ? """
                      OR a.FamilleForme = (SELECT TOP (1) f.CompatibilitePiece FROM rcs.Dossier AS d
                                                           JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
                                                           JOIN ref.FormeJuridique AS f ON f.Code = e.FormeJuridique WHERE d.Id = @d)
                      """ : "")})
                ORDER BY a.Ordre, a.TypeActe
                """, ct, new SqlParameter("@e", evenement), new SqlParameter("@d", idDossier));
            while (await r.ReadAsync(ct)) pieces.Add(FormeLigne.Texte(r, "TypeActe"));
        }

        // La prorogation d'un DPR : les deux dates du chef PROAG (:5085-5089) ; sans elles, le depot n'est rattache a aucun exercice.
        DateTime? cloture = null, limiteAgo = null;
        if (code == "DPR" && await TableAsync(geste, "v2.CHEF_DEMANDE", ct))
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) CHFDM_DATE_1, CHFDM_DATE_2 FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i AND CHFDM_CODE_CHEF = 'PROAG' ORDER BY CHFDM_NUM_ORDRE
                """, ct, new SqlParameter("@i", o.IdInstance));
            if (await r.ReadAsync(ct)) (cloture, limiteAgo) = (FormeLigne.DateDe(r, "CHFDM_DATE_1"), FormeLigne.DateDe(r, "CHFDM_DATE_2"));
        }

        // Le certificat de depot (LOT1_CDAS_1_IMP, :5108) et le Kbis d'un DPR (LOT1_KBISXML_1_PDF, FT 16520, :5133) : RIG v2 lit leur
        // parametre sans le verifier (un parametre absent l'arrete sur un objet nul) ; la V3 refuse avant d'ecrire.
        // Le texte de l'evenement et la description des pieces d'un depot qui n'est pas un DPR (:5058-5062, :5085) : le libelle developpe
        // du code evenement (EvenementRcs.GetTexteEvenement, EvenementRcs.cs:123-126) et de l'abrege de piece (ActeDepose.GetDescription,
        // ActeDepose.cs:169-172), lus dans les referentiels de RIG v2 ; s'ils manquent, la V3 refuse plutot que d'ecrire un depot a moitie.
        if (code != "DPR" && (!avecDeveloppe || !await TableAsync(geste, "rcs.TypeActe", ct)))
            return (null, $"Le libellé {(avecDeveloppe ? "des abrégés de pièce (ABREGE_PIECE)" : "des codes événement RCS (LibelleDeveloppe)")} manque à la base du greffe : le dépôt {code} que la signature de l'ordonnance du rôle {o.Role} induit ne peut pas être écrit avec son texte.");
        string Absent(string p) => $"Le paramètre d'édition « {p} » n'existe pas dans la base du greffe : le dépôt {code} que la signature de l'ordonnance du rôle {o.Role} induit ne peut pas être écrit.";
        if (await EditionsV2.ParametreAsync(geste, "LOT1_CDAS_1_IMP", ct) is not { } certificat) return (null, Absent("LOT1_CDAS_1_IMP"));
        EditionsV2.ParametreEdition? kbis = null;
        if (code == "DPR" && (kbis = await EditionsV2.ParametreAsync(geste, "LOT1_KBISXML_1_PDF", ct)) is null) return (null, Absent("LOT1_KBISXML_1_PDF"));
        return (new DepotInduit(code, evenement, entite, categorie, serie, pieces, cloture, limiteAgo, demandeur.Designation, demandeur.IdAdresse,
                                demandeur.Valeur, demandeur.Reference.Trim(), certificat, kbis, developpe), null);
    }

    /// <summary>
    /// ECRIT le depot induit <paramref name="d"/> de l'ordonnance <paramref name="o"/>, dans l'ordre de CreerDepotInduitOPE : la prorogation
    /// d'un DPR (l'exercice clos a la 1re date du chef PROAG, cree s'il manque ; sa limite d'AGO, sa limite de depot -- deux mois apres,
    /// Exercice.GetDateLimiteDepot, Exercice.cs:19, :393 --, prorogee : :5085-5106), puis par le socle des depots (DepotsRcsV2.EcrireAsync) la
    /// demande validee, l'action RA1 rattachee a l'instance, le depot (date du jour, saisie simplifiee, etat VAX 0101, ni INPI ni gratuit :
    /// :5059-5067), son evenement RCS (date d'effet et objet de depot, sauf DPR : :5051-5055), ses pieces datees du jour d'arrivee (:5068-5082) ;
    /// enfin le certificat de depot au demandeur, source l'instance (:5108-5131), et le Kbis d'un DPR sans impression (:5132-5150).
    /// Rend la phrase du message.
    /// </summary>
    private static async Task<(string? Ecrit, string? Refus)> EcrireDepotInduitAsync(GesteEnCours geste, Ordonnance o, Contexte c, DepotInduit d,
        DateTime date, CancellationToken ct)
    {
        var dpr = d.CodeProcessus == "DPR";
        // :5041-5043 : la date d'arrivee est celle de la premiere decision de l'instance (DateOuDatePrevue), relue apres sa signature.
        var arrivee = date;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(DCJDC_DATE, DCJDC_DATE_PREVUE) AS Jour FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i ORDER BY DCJDC_NUM_ORDRE, DCJDC_ID_DCJDC
            """, ct, new SqlParameter("@i", o.IdInstance)))
            if (await r.ReadAsync(ct) && FormeLigne.DateDe(r, "Jour") is { } decision) arrivee = decision.Date;

        int? exercice = null;
        if (dpr && d.Cloture is { } cloture && d.LimiteAgo is { } ago)
        {
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) Id AS EXRCC_ID_EXRCC FROM rcs.Exercice WHERE IdDossier = @d AND DateCloture = @c ORDER BY Id
                """, ct, new SqlParameter("@d", d.Entite.Id), new SqlParameter("@c", cloture.Date)))
                if (await r.ReadAsync(ct)) exercice = r.GetInt32(0);
            exercice ??= await geste.InsererAsync("rcs.Exercice", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = d.Entite.Id, ["DateCloture"] = cloture.Date, ["Ordre"] = (short)1,
                ["TypeExercice"] = "2", ["EtatDca"] = "00",
            }, ct);
            await geste.EcrireAsync("""
                UPDATE rcs.Exercice SET DateLimiteAssemblee = @ago, DateLimiteDepot = @limite, EstAssembleeProrogee = 1 WHERE Id = @x
                """, ct, new SqlParameter("@ago", ago.Date), new SqlParameter("@limite", ago.Date.AddMonths(2)), new SqlParameter("@x", exercice.Value));
        }

        var (depot, refus) = await DepotsRcsV2.EcrireAsync(geste, new DepotsRcsV2.DepotSaisi(d.CodeProcessus, d.Entite, arrivee, date, d.Categorie, d.Serie,
            EnvoiInpi: false, Gratuit: false, SaisieSimplifiee: true, d.CodeEvenement, dpr ? null : arrivee,
            dpr ? null : $"{d.DeveloppeEvenement} du {FormeLigne.Date(arrivee)}", "", null, null)
        {
            Pieces = [.. d.Pieces.Select((p, i) => new DepotsRcsV2.PieceDeposee(p, i + 1, true))],
            DepotEnPlus = exercice is { } x ? new Dictionary<string, object?> { ["IdExercice"] = x } : null,
        }, ct);
        if (depot is null) return (null, refus);

        // Ce que CreerDepotInduitOPE pose autrement qu'un depot d'actes saisi : l'action rattachee a l'instance (:5047),  l'evenement d'un DPR sans date d'effet ni objet de depot ; les pieces datees du jour
        // d'arrivee, etats INPI 1 (:5072-5079) ; le nom de la demande (:5036).
        var depotId = new SqlParameter("@dep", depot.IdDepot);
        await geste.EcrireAsync("UPDATE rcs.Action SET IdInstance = @i WHERE IdDepot = @dep", ct,
            new SqlParameter("@i", o.IdInstance), depotId);
        if (dpr)
            await geste.EcrireAsync("""
                UPDATE rcs.EvenementRegistre SET EstObjetDepot = 0, DateEffet = NULL WHERE IdAction IN (SELECT Id FROM rcs.Action WHERE IdDepot = @dep)
                """, ct, new SqlParameter("@dep", depot.IdDepot));
        var colActe = await EditionsV2.ColonnesAsync(geste, "rcs.ActeDepose", ct);
        var poses = new List<string> { "DateActe = @jour" };
        // ActeDepose.GetDescription (ActeDepose.cs:169-172) : « <libelle developpe de l'abrege> du <date de la piece> », vide sans abrege connu.
        if (!dpr)
            poses.Add("""
                Description = ISNULL((SELECT ISNULL(ap.LibelleDeveloppe, '') + ' du ' + @jourTexte FROM rcs.TypeActe AS ap
                                            WHERE ap.Code = rcs.ActeDepose.TypeActe), '')
                """);
        poses.AddRange(new[] { "EtatInpi", "EtatInpiDonnees" }.Where(colActe.Contains).Select(col => $"{col} = '1'"));
        await geste.EcrireAsync($"UPDATE rcs.ActeDepose SET {string.Join(", ", poses)} WHERE IdDepot = @dep", ct,
            new SqlParameter("@jour", arrivee), new SqlParameter("@jourTexte", FormeLigne.Date(arrivee)), new SqlParameter("@dep", depot.IdDepot));
        // Les numeros de la demande : « - » puis le numero du depot (_AttribuerNumDepotRcsEtSauver, OPE_LISTE_ORDONNANCES.cs:3741 ;
        // RIG_DEV : les 3 403 demandes DPR portent « -P2026/000012 »...), pas le seul numero du depot d'un depot d'actes saisi.
        var designation = d.Entite.Designation.Length > 100 ? d.Entite.Designation[..100] : d.Entite.Designation;
        await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = LEFT(@nom, 255), Numeros = @numeros WHERE Id = @id", ct,
            new SqlParameter("@nom", $"{designation} - {d.CodeProcessus} suite à OPE n° {o.Role}"), new SqlParameter("@numeros", "-" + depot.NumeroDepot),
            new SqlParameter("@id", depot.IdDemande));

        string numeroDemande;
        await using (var r = await geste.LireAsync("SELECT NumeroDemande AS DMND_NUM_DEMANDE FROM rcs.Demande WHERE Id = @id", ct, new SqlParameter("@id", depot.IdDemande)))
            numeroDemande = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "DMND_NUM_DEMANDE") : "";

        // Ce que chaque edition garde de son parametre et de l'affaire : processus, maquette, papier, recto verso, parametres de generation, source, numeros (206 DPR sur 206 depuis 2025).
        async Task<Dictionary<string, object?>> DuReglageAsync(EditionsV2.ParametreEdition parametre)
        {
            var colonnes = new Dictionary<string, object?>
            {
                ["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
                {
                    ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, parametre.Code, ct), ["NUM_DEMANDE"] = numeroDemande,
                }),
                ["DMNED_LIBELLE_SOURCE"] = c.Nom, ["DMNED_LES_NUMEROS"] = c.LesNumeros,
            };
            if (await EditionsEvenementV2.ReglageEditionAsync(geste, parametre.Code, ct) is not { } reglage) return colonnes;
            string P(string cle) => reglage.Parametres.GetValueOrDefault(cle, "").Trim();
            foreach (var cle in new[] { "CODE_PROCESSUS", "CODE_MAQUETTE", "TYPE_PAPIER" })
                if (P(cle).Length > 0) colonnes["DMNED_" + cle] = P(cle);
            if (P("RECTO_VERSO") is "1" or "True" or "true") colonnes["DMNED_RECTO_VERSO"] = true;
            return colonnes;
        }

        var bloc = d.IdAdresse is { } adresse ? await EditionsEvenement.BlocAdresseAsync(geste, adresse, ct) : "";
        await EditionsV2.DemandeEditionAsync(geste, depot.IdDemande, d.Certificat with { TypeGeneration = "RIG_LOT_UN" }, "Certificat de dépôt", "INSTANCE",
            c.Instance.NumeroSource, null, null, ct, new Dictionary<string, object?>(await DuReglageAsync(d.Certificat))
            {
                ["DMNED_CODE_ENTITE_DESTINATAIRE"] = "PART_AVD", ["DMNED_DESIGNATION_DESTINATAIRE"] = d.Designation,
                ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = bloc.Length == 0 ? null : bloc, ["DMNED_VALEUR_ID_DESTINATAIRE"] = d.ValeurDestinataire,
                ["DMNED_TYPE_DESTINATAIRE"] = "ENTITE", ["DMNED_REFERENCE_DESTINATAIRE"] = d.Reference.Length == 0 ? null : d.Reference,
                ["DMNED_BATCH_POST_EDITION"] = "GedJudiciaireToRcs",
            });
        if (d.Kbis is { } kbis)
            await EditionsV2.DemandeEditionAsync(geste, depot.IdDemande, kbis with { TypeGeneration = "RIG_LOT_UN" }, "KBis", "INSTANCE", c.Instance.NumeroSource, null, null, ct,
                new Dictionary<string, object?>(await DuReglageAsync(kbis)) { ["DMNED_GROUPAGE_AUTOMATIQUE"] = false, ["DMNED_IMPRESSION"] = false, ["DMNED_AFF_AVANT_IMPRESSION"] = false, ["DMNED_DESIGNATION_DESTINATAIRE"] = EditionsRcsV2.DocumentInterne });
        return ($"Dépôt RCS induit pour le rôle {o.Role} : {d.CodeProcessus} n° {depot.NumeroDepot} sur le dossier {d.Entite.Numero}"
                + (exercice is null ? "" : $", exercice clos le {FormeLigne.Date(d.Cloture!.Value)} prorogé au {FormeLigne.Date(d.LimiteAgo!.Value)}")
                + $" (demande {numeroDemande}), certificat de dépôt{(d.Kbis is null ? "" : " et Kbis")} dans la file des éditions.", null);
    }

    /// <summary>L'alerte de CreerDepotInduitOPE (:5012-5022) quand l'instance a deja une action du registre sur un AUTRE dossier que celui
    /// de son demandeur : RIG v2 n'ecrit pas de depot et previent la hotline (courriel simule) ; null sinon.</summary>
    private static async Task<string?> AutreDepotInduitAsync(GesteEnCours geste, Ordonnance o, CancellationToken ct)
    {
        if (await DemandeurAsync(geste, o.IdInstance, ct) is not { IdDossier: { } idDossier }) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) (SELECT x.NumeroGestion FROM rcs.Dossier AS x WHERE x.Id = a.IdDossier) AS Fait, (SELECT y.NumeroGestion FROM rcs.Dossier AS y WHERE y.Id = @d) AS Attendu
            FROM rcs.Action AS a WHERE a.IdInstance = @i AND ISNULL(a.IdDossier, 0) <> @d ORDER BY a.Id
            """, ct, new SqlParameter("@i", o.IdInstance), new SqlParameter("@d", idDossier));
        return await r.ReadAsync(ct)
            ? $"Attention, il devrait y avoir un dépôt sur le dossier {FormeLigne.Texte(r, "Attendu")} mais il a été fait sur le dossier {FormeLigne.Texte(r, "Fait")} (courriel à la hotline simulé)."
            : null;
    }

    /// <summary>Le refus de _DoVerifierDate (OPE_LISTE_ORDONNANCES.cs:1161-1214) pour la date <paramref name="date"/>, au plus le jour
    /// <paramref name="jour"/> de la signature ; null si elle va.</summary>
    internal static string? Date(Ordonnance o, DateTime date, DateTime jour)
    {
        if (o.Minute.Length == 10)
        {
            // _VerifierNumMinute : les deux chiffres de l'annee et le quantieme encodes dans la minute (AAQQQCCCCC).
            if (o.Minute[..2] != date.Year.ToString(CultureInfo.InvariantCulture)[2..]
                || !int.TryParse(o.Minute.AsSpan(2, 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantieme) || quantieme != date.DayOfYear)
            {
                var annee = int.Parse(date.Year.ToString(CultureInfo.InvariantCulture)[..2] + o.Minute[..2], CultureInfo.InvariantCulture);
                var rang = int.TryParse(o.Minute.AsSpan(2, 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var q) ? q : 1;
                var attendue = new DateTime(annee, 1, 1).AddDays(rang - 1);
                return $"{TitreEtape} - attention, un numéro de minute ({o.Minute}) est déjà attribué, la date de décision doit être le {FormeLigne.Date(attendue)}";
            }
            return null;
        }
        if (date > jour || o.Saisine is { } saisine && date < saisine.Date)
            return $"La date de la décision judiciaire doit être comprise entre la date de saisine du greffe ({(o.Saisine is { } s ? FormeLigne.Date(s) : "non renseignée")}) et la date du jour";
        return null;
    }
}

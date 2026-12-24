using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurMentionsEnMarge;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Mentions en marge » (PROC_MMA) : ENREGISTRER la decision d'une demande MMA -- « Valider » ecrit la mention en marge de
/// l'inscription et valide la demande, dans la base du greffe. Mode d'emploi : EcrivainEcran.cs ; la liste et la fiche :
/// LecteurMentionsEnMarge.cs. Plan « RIG v3 complet, mesure par le banc du parcours complet », lot 6, 28/11/2026.
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\Inscriptions\PROC_MMA (PROC_MMA.cs, proc_mma.md), sa mere PROC_INSCRIPTION_GENERIQUE
/// (EtapeRCS\Rig_Etape_Endettement\Generique), l'operation de la mention OPE_MENTION_MARGINALE et OPEGS_MENTION_MARGINALE
/// (ETP_INSCRIPTION\OPEGS_MENTION_MARGINALE), les entites RigMetier\Inscription\Inscription.cs et MentionMarginale.cs.
///
/// CONTROLES, avant toute ecriture, dans l'ordre (un refus n'ecrit rien) :
///   1. la demande est une demande MMA rattachee a son inscription (PROC_MMA.cs:56-58) ;
///   2. elle n'est pas close : validee, terminee ou refusee, RIG v2 la rouvre en consultation (rien ne s'y enregistre) ;
///   3. une decision est choisie (les boutons Valider, Réclamer, Refuser, Attendre de la V2, etpReclamRefus, PROC_MMA.cs:25-27) ;
///   4. Réclamer, Refuser, Mettre en attente (lot 12 du plan-0b5d53ce, 04/12/2026 ; ETP_RECLAM_REFUS de PROC_INSCRIPTION_GENERIQUE) :
///      le motif de l'evenement attendu est obligatoire (OPE_MOTIF_EVT, ETP_RECLAM_REFUS.cs:443 ; ReclamationRefusV2.MotifAsync, les motifs
///      du greffe ouverts aux inscriptions R_CODEMOTIF_INS, ULT_COMBO_CODE_MOTIF.cs:21) ; l'envoi en recommande ne part qu'avec un refus
///      (chkLRAR, OPE_MOTIF_EVT.cs:33-38) ; un refus se facture : son client est obligatoire ; une reclamation ou une attente ne se facture
///      pas (aucune facture sur les 2 MMA reclamees de RIG_DEV), son client recoit la lettre ;
///   4 bis. la DATE DE RECEPTION (OPE_EVT_ATTENDU_DETAIL.cs:72-79) : obligatoire quand la demande a deja un detail d'evenement attendu (une
///      reclamation, une attente) et qu'elle est validee ou reclamee de nouveau ; sans detail, elle est refusee (elle ne sert qu'a la
///      reponse) ; jamais apres le jour ;
///   5. Valider : la mention est obligatoire (SetMetierObligatoireOpeMentionMarginale(true), PROC_MMA.cs:37 ; proc_mma.md « on ne
///      peut pas valider un MMA sans saisir une mention ») -- son type et son texte (ultTypeMention et ultTexte MetierObligatoire,
///      OPE_MENTION_MARGINALE.Designer.cs:85, :97) ; le type est un code de TYPE_MMA (la combo, TYPE_MMA.GetTYPE_MMA,
///      OPE_MENTION_MARGINALE.cs:118) ; la date, si elle est saisie, est une date ;
///      CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : les controles 3 a 5 refusent CHAMP PAR CHAMP (IssueGeste.Champ) et tous a
///      la fois -- une decision et une mention vides mettent « Décision », « Type de mention » et « Mention marginale » en rouge ensemble.
///      La mention est exigee quelle que soit la decision : RIG v2 la rend obligatoire des la phase de saisie (PROC_MMA.cs:34-40) ;
///   6. Valider seulement : une inscription MARITIME (un bateau) est refusee : sa validation suit l'etat de transmission blockchain des hypotheques
///      maritimes (Inscription.IsInscriptionBlockchain, Inscription.cs:876-879 ; PROC_MMA.cs:122-131), que la V3 ne reprend pas.
///
/// CE QUI S'ECRIT (Valider, DoSauveAfterEtape PROC_MMA.cs:114-139 et Inscription.Sauve, Inscription.cs:1829-1846) :
///   - la MENTION (v2.MENTION_MARGINALE) : l'inscription, le type, le texte, la date saisie ou, vide, la date de travail des
///     inscriptions « WINS » (Inscription.cs:1838-1839 ; le jour si la base n'en a pas), le numero de registre de la serie « EAR » de
///     son annee (Numerotation.Generer, :1841-1842 -- num.Attribuer dans la transaction du geste), « ne pas editer dans le
///     certificat » decoche (MNMRG_ETAT_EDIT_C, defaut de RIG_DEV) ;
///   - sa FORMALITE (v2.FORMALITE_ENDETTEMENT), une par mention neuve (OPEGS_MENTION_MARGINALE.cs:163-168) : la date de travail, la
///     mention et son numero de registre (MentionMarginale.Sauve, MentionMarginale.cs:232-240) ;
///   - la DEMANDE (v2.DEMANDE) validee : etat V, plus en cours, date de validation ; son nom suivi de « - » et des debiteurs
///     (DesignationDebiteursSansCivilite : denomination ou designation, et « (SIREN) », separes par « / », Inscription.cs:571-578) ;
///     ses numeros = le SIREN du premier debiteur ; DMND_ID_FMEDT = la formalite de la derniere mention (PROC_MMA.cs:118-119, :134-138) ;
///     son affaire, creee si elle n'en a pas (DepotsRcsV2.ReprendreDemandeAsync) : la facture la porte ;
///   - la FACTURE (FacturationV2, lot 3 ; lot 12 du plan-0b5d53ce, reprise du 04/12/2026 ; lot 39, 09/12/2026) des articles de DoGetArticles
///     (PROC_MMA.cs:363-396), a la date de travail des inscriptions : l'ARTICLE DE LA MENTION, commentaire « |N° <inscription> : <debiteurs sur 20
///     caracteres> » (_SIZE_DEBITEURS_FACT, PROC_CINSM.cs:20), titre suivi de sa composition (26-PNFCMMC : 802 et 26-101) ; puis, pour les types V,
///     N, G, O, K et NP (FT 18092, :385-394), le certificat « 21-98 » a sa version de la date de travail (Article.GetArticleCorrespondance).
///     L'ARTICLE DE LA MENTION (lot 39) est CALCULE comme RIG v2 (Inscription.GetCodeArticle, Inscription.cs:1220-1252 ; ArticlesInscriptionV2.cs) :
///     la table commune RIG_PARAMETRE est reprise dans la base du greffe (commun.RIG_PARAMETRE, Base/migrations/REC-016_rig-parametre.sql,
///     Serveur/Recopie/RepriseCommune.cs) ; la cle « TypeInscr=<type>;TypeForma=<formalite>[;TypeMeuble=Corporel|Incorporel] » -- la formalite
///     suit le type de mention : MM, sauf RP, SUB, CO, REN selon les cases de TYPE_MMA, OPE_MENTION_MARGINALE.cs:14-39 ; le meuble, pour G et NP,
///     la categorie de l'unique bien concerne, TYPE_CATEGORIE_BIEN.cs:15-20 -- ; le PALIER du montant total de la creance (dans la monnaie du
///     greffe, sinon le premier) aux BORNES INSCRIPTION_BORNE_PALIER (Inscription.parametre.cs:597-612, :1462-1494), l'article de la cle et du
///     palier, celui du greffe sinon le commun (:1511-1522). LES FRAIS POSTAUX (lot 39 ; le lot 28 ne les avait pas trouves) : la case « Ajout
///     frais postaux » de l'etape facture, visible en MMA (PROC_MMA.cs:72) et COCHEE D'OFFICE (MetierValeurInitiale, RigAutomate\OPERATION\Facture\
///     OPE_FACTU_GESTCOM.Designer.cs:165), passe a GetCodeArticle (PROC_MMA.cs:383) qui ajoute « C » au code (Inscription.cs:1252-1254) : l'article
///     « par courrier » (24-PNVFMMC « Mention en marge de vendeur de fonds de commerce par courrier ») ; la case « Facturation › Sans frais
///     postaux » la decoche. Des articles saisis par l'agent remplacent le calcul ; sans ligne pour la cle dans la table (ou sans la table), le
///     champ « Facturation › Articles » est en rouge avec la cle cherchee, rien n'est ecrit ;
///   - le CLIENT (PROC_MMA.cs:90-97) : l'abrege saisi, sinon le PREMIER CREANCIER (numero d'ordre 1) en client divers de son nom et de son
///     adresse -- celui qui existe deja est repris (GetPseudoClientWithNameAndAdresse), sinon cree a l'ecriture (AddPseudoClient ;
///     FacturationV2.ClientDiversAsync). Le meme client recoit la lettre d'une reclamation, d'une attente ou d'un refus ;
///   - les EDITIONS, immediates, au client facture, dans l'ordre de DoGenererLesDemandesEditions (PROC_MMA.cs:172-196), source l'INSCRIPTION
///     (son id, son numero en libelle -- RIG_DEV, D2633000148 : 245789 « 2024G000001 ») : la lettre d'envoi LETTRE_ENVOI_ENDETTE, la facture
///     LOT2_FACTURE (FACT_3_IMP, sans source, « Inscriptions »), le certificat de mention en marge LOT2_CMMA_1_IMP, le bordereau de
///     numerisation LOT1_BORDACTE_1_IMP (document interne, destinataire ENTITE, sans reglage : PROC_MMA l'ajoute toujours, :192-195) -- les
///     quatre sur chaque MMA validee de RIG_DEV ; une case « Sans … » de la section « Éditions » retire chacune (EditionsRcsV2.Retenues).
/// TRACE : famille « dossier », « a modifie », la demande et la mention ecrite ; la facture et une ligne par edition.
///
/// UNE RECLAMATION, UNE MISE EN ATTENTE, UN REFUS (PROC_INSCRIPTION_GENERIQUE et PROC_MMA.DoGenererLesDemandesEditions, PROC_MMA.cs:197-226) ;
/// mesure dans RIG_DEV le 04/12/2026 sur les 22 MMA reclamees ou refusees (refus D2632400112, refus en recommande D2602800410 apres sa
/// reclamation, reclamation D2606500543) :
///   - la DEMANDE MMA : etat N (reclamee), W (en attente : Demande.eEtatDemande.EnAttente) ou O (refusee), plus en cours, son affaire ; son
///     nom et son numero indicatif (le numero d'inscription, ChargerDonnees PROC_MMA.cs:56-58) inchanges, SANS date de validation (vide sur
///     les 22) -- DepotsRcsV2.ReprendreDemandeAsync ;
///   - l'EVENEMENT ATTENDU « EIMQPIE » (TypeEvenementDefault, PROC_MMA.cs:25), son detail N, W ou O et le motif (ReclamationRefusV2.EcrireAsync,
///     la date de reception sur le detail precedent) ; un refus a aussi son evenement « RETOURNER » (ReclamationRefusV2.RetournerAsync) ;
///   - un REFUS est facture (18 refus sur 18) : en recommande, l'article 24-PNRET « |N° <inscription> : <debiteurs> » et sa composition
///     (DoGetArticlesRefus, PROC_INSCRIPTION_GENERIQUE.cs:841-865 ; facture 26-013638 de D2602800410), sinon les frais que l'agent saisit
///     (26-1 « test » de D2632400112) ; date de reference : la date de travail (:866-875) ;
///   - les LETTRES, immediates, source l'INSCRIPTION (son id, son numero en libelle : 257522 « 2025L000456 ») : de reclamation
///     LOT2_RECLAM_INS, de refus LOT2_REFUS_INS, de mise en attente LOT2_ATTENTE_INS (PROC_INSCRIPTION_GENERIQUE.cs:632-651) ; au refus en
///     recommande l'imprime LRAR_RCS (source la demande) et sa LETTRE_RECOMMANDEE (references : le numero d'inscription, l'agent ou ses
///     initiales, la demande ; avec accuse de reception, taux R1) ; au refus la facture LOT2_FACTURE (FACT_3_IMP, sans source).
/// LA REPONSE : une demande reclamee ou en attente se valide (ses motifs passent survenus, ReclamationRefusV2.ReceptionAsync), se reclame
/// de nouveau ou se refuse (D2602800410 : N puis O), avec la date de reception de la reponse.
///
/// PAR LOT (exigence 2 du plan) : la forme Fiche coche plusieurs demandes et joue la meme decision sur chacune, seule, dans sa transaction
/// (web/src/ecrans/formes/FicheParLot.tsx) ; cet ecrivain ne lit que SON geste. Une validation par lot : les articles proposes pour chaque
/// mention s'affichent sur SA ligne, avec son commentaire, et repartent pour elle seule quand l'agent rejoue le lot sans changer les champs
/// communs.
///
/// LA PEREMPTION D'UN NANTISSEMENT JUDICIAIRE DEFINITIF (lot 39) : une mention NJD validee sur une inscription N porte sa date de peremption a la
/// date de travail plus la duree de validite du type N, si aucune NJD anterieure ne l'a deja fait (PROC_MMA.cs:272-286 ; Inscription.cs:476-508 ;
/// PeremptionNjdAsync) ; l'inscription recoit aussi sa date de mise a jour, comme a toute validation (Inscription.Sauve, Inscription.cs:1748-1749).
///
/// NON REPRIS (nomme ; le message le dit) : le verrou d'une demande en cours de saisie sur un autre poste (la V3 ne sait pas qui la tient).
/// </summary>
internal sealed class EcrivainMentionsEnMarge : IEcrivainEcran
{
    public string Procedure => "PROC_MMA";
    public string Ecran => "Mentions en marge";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Les decisions du descripteur (ModifierAffaire.cs), au mot pres : celles du socle des reclamations et refus.</summary>
    internal const string Valider = "Valider", Reclamer = ReclamationRefusV2.Reclamer, Refuser = ReclamationRefusV2.Refuser,
                          Attendre = ReclamationRefusV2.Attendre;

    /// <summary>La case de la section « Décision » qui envoie le refus en recommande (chkLRAR, OPE_MOTIF_EVT.cs:33-38).</summary>
    internal const string ChampRecommande = EcrivainInscriptionsEndettement.ChampRecommande;

    /// <summary>La date de travail des inscriptions (DateTravail.GetDateTravailByCodeDateTravail(« WINS »), Inscription.cs:1839).</summary>
    internal const string DateTravailInscriptions = "WINS";

    /// <summary>La serie du numero de registre d'une mention (Numerotation.Generer(« EAR »), Inscription.cs:1842).</summary>
    internal const string SerieRegistre = "EAR";

    /// <summary>La case de la section « Éditions » qui retire le certificat de mention en marge (LOT2_CMMA_1_IMP, PROC_MMA.cs:183-186).</summary>
    internal const string SansCertificat = "Sans certificat de mention en marge";

    /// <summary>La case de l'étape « Facturation » qui décoche « Ajout frais postaux » de RIG v2, cochée d'office (OPE_FACTU_GESTCOM.Designer.cs:165) :
    /// cochée, l'article de la mention est facturé sans son « C » (Inscription.cs:1252-1254).</summary>
    internal const string SansFraisPostaux = "Sans frais postaux";

    /// <summary>Les types d'inscription dont la validation facture aussi le certificat « 21-98 » (FT 18092, PROC_MMA.cs:258-266).</summary>
    private static readonly string[] TypesAvecCertificat = ["V", "N", "G", "O", "K", "NP"];

    /// <summary>La longueur des debiteurs dans le commentaire de l'article (_SIZE_DEBITEURS_FACT, PROC_CINSM.cs:20).</summary>
    private const int TailleDebiteursFacture = 20;

    /// <summary>Le code processus des demandes de cet ecran.</summary>
    private const string CodeProcessus = "MMA";

    /// <summary>
    /// Le geste nomme du descripteur (ModifierAffaire.cs) : OUVRIR PROC_MMA sur l'inscription de la ligne, comme depuis le menu de RIG v2 (MMA y est
    /// visible : PROCF_VISIBLE_DANS_MENU 1, RIG_DEV lu le 04/12/2026). PROC_MMA est un processus AVEC DEMANDE (base(param, true), PROC_MMA.cs:18) :
    /// sa demande nait a l'ouverture, nommee « MMA sur l'inscription &lt;numero&gt; », rattachee a l'inscription (DMND_ID_INSCR), a l'indicatif son
    /// numero (ChargerDonnees, PROC_MMA.cs:55-58), avec son arrivee, sa categorie et sa ligne du rapport (CreationV2.EnregistrerDemandeAsync).
    /// Elle est gardee « arrivee saisie » (DMND_ARRIVEE_SAISIE) et laissee « Arrivée » : elle se valide, se reclame, se met en attente ou se refuse
    /// ensuite, sur sa ligne. Une inscription maritime est refusee comme sa validation (controle 6).
    /// </summary>
    internal const string NouvelleMention = "Nouvelle mention sur l'inscription";

    /// <summary>La demande décidée et son inscription. Id 0 : pas encore créée (une radiation ou un renouvellement naît de l'inscription, DemandeInscriptionV2.cs).</summary>
    internal sealed record Demande(int Id, string Numero, string Nom, string Etat, string LibelleEtat, int IdInscription, string NumeroInscription, bool Maritime)
    {
        public string Processus { get; init; } = CodeProcessus;

        /// <summary>Ce qui se décide, au message : « de la mention en marge sur l'inscription ».</summary>
        public string Quoi { get; init; } = "de la mention en marge sur l'inscription";

        /// <summary>Vrai : les lettres ont pour source la copie pas encore enregistrée (« -1 », « Inscriptions »), pas l'inscription : un renouvellement réclamé (mesuré : D2528903723).</summary>
        public bool SourceNeuve { get; init; }
    }

    /// <summary>La décision saisie, contrôlée (étapes 3 à 4 bis) : partagée par les demandes d'une inscription existante (MMA, RAD_INS, REN).</summary>
    internal sealed record DecisionSaisie(string Decision, ReclamationRefusV2.MotifSaisi? Motif, bool Recommande, DateTime? Reception, int? Evenement)
    {
        public bool Decide => Decision is Reclamer or Refuser or Attendre;
    }

    private static bool Coche(string? valeur) => valeur?.Trim() is "true" or "1" or "oui" or "Oui";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. La demande MMA et son inscription, verrouillees jusqu'a la fin de la transaction.
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            || await LireDemandeAsync(geste, n, ct) is not { } d)
            return IssueGeste.Refuser($"Demande de mention en marge introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");

        // 1 bis. « Nouvelle mention sur l'inscription » (lot 12 du plan-0b5d53ce, 04/12/2026) : une autre mention de l'inscription de la ligne.
        if (geste.Demande.Nom == NouvelleMention) return await NouvelleMentionAsync(geste, d, ct);
        if (geste.Demande.Nom is { Length: > 0 } autreGeste) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {autreGeste}.");

        // 2. Close : RIG v2 la rouvre en consultation.
        if (d.Etat is "V" or "T" or "O")
            return IssueGeste.Refuser($"La demande {d.Numero} est close (« {d.LibelleEtat} ») : RIG v2 la rouvre en consultation, rien ne s'y enregistre.");

        // fix-ok: pas un correctif -- lot 1 du plan-0b5d53ce (03/12/2026), lu avant : chaque controle rendait IssueGeste.Refuser(phrase) au
        // premier champ vide, aucun champ ne pouvait passer en rouge ; ils rendent maintenant leurs champs, tous a la fois (PROC_MMA.gestes).
        // 3. La decision : Valider, Réclamer, Refuser, Mettre en attente (lot 12 : les trois dernieres ne sont plus refusees).
        var erreurs = new List<ChampEnErreur>();
        var choix = await LireDecisionAsync(geste, d, erreurs, ct);
        var (decision, motif, recommande, reception, evenement) = choix;
        var decide = choix.Decide;

        // 5. La mention, obligatoire : type et texte ; le type est un code de TYPE_MMA ; la date saisie est une date. Tous ensemble.
        var type = geste.Valeur(SectionMention, ChampType)?.Trim() ?? "";
        var texte = geste.Valeur(SectionMention, ChampMention)?.Trim() ?? "";
        if (type.Length == 0) erreurs.Add(IssueGeste.Champ(SectionMention, ChampType, CreationV2.Obligatoire(ChampType)));
        if (texte.Length == 0) erreurs.Add(IssueGeste.Champ(SectionMention, ChampMention, CreationV2.Obligatoire(ChampMention)));
        string? libelleType = null;
        if (type.Length > 0)
        {
            await using (var r = await geste.LireAsync("SELECT R_TYPEMMA_LIBELLE_ECRAN FROM v2.TYPE_MMA WHERE R_TYPEMMA_VALEUR = @t", ct, new SqlParameter("@t", type)))
                if (await r.ReadAsync(ct)) libelleType = FormeLigne.Texte(r, "R_TYPEMMA_LIBELLE_ECRAN");
            if (libelleType is null)
                erreurs.Add(IssueGeste.Champ(SectionMention, ChampType, $"« {ChampType} » : {type} n'est pas un type de mention de la base du greffe (TYPE_MMA)."));
        }
        var dateSaisie = geste.Valeur(SectionMention, ChampDate)?.Trim() ?? "";
        DateTime? date = null;
        if (dateSaisie.Length > 0)
        {
            date = CreationV2.Date(dateSaisie);
            if (date is null) erreurs.Add(IssueGeste.Champ(SectionMention, ChampDate, $"« {ChampDate} » : date illisible ({dateSaisie})."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (decide) return await DeciderAsync(geste, d, decision, motif!, recommande, reception, ct);

        // 6. Une hypotheque maritime suit la blockchain des inscriptions maritimes.
        if (d.Maritime)
            return IssueGeste.Refuser($"L'inscription {d.NumeroInscription} est maritime : sa mention suit l'état de transmission blockchain des hypothèques " +
                                      "maritimes, que la V3 ne reprend pas. Valider cette demande dans RIG v2.");

        // fix-ok: ajout mesure, pas un correctif a l'aveugle (lot 12 du plan-0b5d53ce, reprise du 04/12/2026) -- la validation ne facturait ni
        // n'editait rien et renvoyait l'agent vers RIG v2 ; mesure dans RIG_DEV : chaque MMA validee depuis 2025 a sa facture et ses quatre
        // editions (en-tete). 7. La facture et les editions de la validation, lues AVANT toute ecriture.
        var travail = await DateTravailAsync(geste, ct);
        var (debiteurs, siren) = await DebiteursAsync(geste, d.IdInscription, ct);
        // fix-ok: extension (lot 39 du plan-0b5d53ce, 09/12/2026) -- cause mesuree : la table commune RIG_PARAMETRE n'etait pas dans la base du greffe,
        // la V3 proposait les articles des factures passees ; elle est reprise (commun.RIG_PARAMETRE, REC-016) : l'article se CALCULE comme RIG v2.
        // 7 bis. La date de peremption d'un nantissement judiciaire DEFINITIF (mention NJD sur une inscription N, PROC_MMA.cs:272-286 ; Inscription.cs:476-508).
        var (peremption, refusPeremption) = await PeremptionNjdAsync(geste, d, type, date, travail, ct);
        if (refusPeremption is not null) return IssueGeste.Refuser(IssueGeste.Champ(SectionMention, ChampType, refusPeremption));
        // 8. L'article de la mention et son palier (DoGetArticles, PROC_MMA.cs:363-396), avec « C » si les frais postaux sont factures (la case « Ajout
        // frais postaux » de RIG v2, cochee d'office : OPE_FACTU_GESTCOM.Designer.cs:165, PROC_MMA.cs:72 et :383 ; Inscription.cs:1252-1254). Des articles
        // saisis par l'agent remplacent ce calcul (FacturationV2.PreparerAsync) ; sans article calcule ni saisi, le champ est en rouge.
        var avecCourrier = !Coche(geste.Valeur(FacturationV2.Etape, SansFraisPostaux));
        ArticleMention? calcul = null;
        if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
        {
            var (lu, motifArticle) = await ArticleMentionAsync(geste, d, type, debiteurs, avecCourrier, ct);
            if (lu is null)
                return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampArticles,
                    $"{motifArticle} Saisissez les articles de la validation (« code » ou « code x quantité », une ligne par article), certificat 21-98 compris s'il est dû."));
            calcul = lu;
        }
        var (facturation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, calcul?.Articles ?? [], travail, false, ct,
            clientPropose: await CreancierAsync(geste, d.IdInscription, ct));
        if (facturation is null) return refusFacture!;
        var source = new EditionsRcsV2.SourceEdition("INSCRIPTION", d.IdInscription.ToString(CultureInfo.InvariantCulture));
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? client)
        {
            const EditionsRcsV2.TypeEdition immediat = EditionsRcsV2.TypeEdition.Immediat;
            yield return new(EcrivainInscriptionsEndettement.SansLettreEnvoi, "LETTRE_ENVOI_ENDETTE", idDemande, immediat, d.NumeroInscription, client) { Source = source };
            yield return new(EcrivainInscriptionsEndettement.SansFacture, "LOT2_FACTURE", idDemande, immediat, EcrivainInscriptionsEndettement.Inscriptions, client)
                { Source = EcrivainInscriptionsEndettement.AucuneSource };
            yield return new(SansCertificat, "LOT2_CMMA_1_IMP", idDemande, immediat, d.NumeroInscription, client) { Source = source };
            yield return new(EcrivainInscriptionsEndettement.SansBordereau, "LOT1_BORDACTE_1_IMP", idDemande, immediat, d.NumeroInscription, null)
                { Source = source, TypeDestinataire = "ENTITE" };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Ecritures (aucun controle apres) : la mention, sa formalite, la
        // demande validee, sa facture, ses editions.
        var dateMention = date ?? travail;
        var (registre, refusNumero) = await CreationV2.NumeroAsync(geste, SerieRegistre, dateMention.Year, ct);
        if (registre is null) return IssueGeste.Refuser(refusNumero!);
        var idMention = await geste.InsererAsync("v2.MENTION_MARGINALE", "MNMRG_ID_MNMRG", new Dictionary<string, object?>
        {
            ["MNMRG_ID_INSCR"] = d.IdInscription, ["MNMRG_DATE"] = dateMention, ["MNMRG_TYPE_MMA"] = type, ["MNMRG_TEXTE_MENTION"] = texte,
            ["MNMRG_NUM_REGISTRE"] = registre, ["MNMRG_ETAT_EDIT_C"] = false,
        }, ct);
        var idFormalite = await geste.InsererAsync("v2.FORMALITE_ENDETTEMENT", "FMEDT_ID_FMEDT", new Dictionary<string, object?>
        {
            ["FMEDT_ID_MNMRG"] = idMention, ["FMEDT_DATE_FORMALITE"] = travail, ["FMEDT_NUM_REGISTRE"] = registre,
            ["FMEDT_TRAITEMENT_SURV"] = false, ["FMEDT_IS_DEMAT"] = false, ["FMEDT_VIDI_ARCHIVAGE_ETAT"] = "0",
        }, ct);
        // L'inscription enregistree avec sa mention (Inscription.Sauve, PROC_MMA.cs:139) : sa date de mise a jour du jour (Inscription.cs:1748-1749) et,
        // pour une mention NJD, sa nouvelle date de peremption (7 bis).
        await geste.EcrireAsync($"UPDATE rec.Inscription SET DateMaj = @jour{(peremption is null ? "" : ", DatePeremption = @peremption")} WHERE Id = @i", ct,
            new SqlParameter("@jour", geste.Maintenant.Date), new SqlParameter("@peremption", (object?)peremption?.Nouvelle ?? DBNull.Value),
            new SqlParameter("@i", d.IdInscription));
        // La reponse a une reclamation ou a une attente : la date de reception sur le dernier detail, les motifs survenus.
        if (reception is { } recue && evenement is { } evenementRecu) await ReclamationRefusV2.ReceptionAsync(geste, evenementRecu, recue, true, ct);
        var nom = (d.Nom.Length > 0 ? d.Nom : $"MMA sur l'inscription {d.NumeroInscription}") + " - " + debiteurs;
        if (nom.Length > 255) nom = nom[..255];
        var (demande, refusDemande) = await DepotsRcsV2.ReprendreDemandeAsync(geste, d.Id, "V", ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @maintenant, DMND_NOM = @nom, DMND_LES_NUMEROS = @siren, DMND_ID_FMEDT = @formalite
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", nom),
            new SqlParameter("@siren", (object?)siren ?? DBNull.Value), new SqlParameter("@formalite", idFormalite), new SqlParameter("@id", d.Id));
        var (facture, idClientCree, refusEcriture) = await FacturationV2.EcrireAsync(geste, facturation,
            new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusEcriture!);
        var editions = await EditionsRcsV2.EcrireAsync(geste, null,
            [.. EditionsRcsV2.Retenues(geste, Prevues(d.Id, await EcrivainInscriptionsEndettement.DestinataireAsync(geste, facture.Facture.Client, ct)))],
            parametres, "", ct);

        var idTexte = d.Id.ToString(CultureInfo.InvariantCulture);
        return await EcrivainInscriptionsEndettement.AvecEditionsAsync(geste, d.Id, ct, new IssueGeste.Fait(
            $"Mention en marge « {libelleType} » enregistrée sur l'inscription {d.NumeroInscription} (registre {registre}, du {FormeLigne.Date(dateMention)}) ; " +
            $"demande {d.Numero} validée{(reception is { } recueLe ? $" (réponse reçue le {FormeLigne.Date(recueLe)})" : "")}" +
            (peremption is { } p ? $" ; péremption de l'inscription portée au {FormeLigne.Date(p.Nouvelle)} (nantissement judiciaire définitif, {p.Explication})" : "") +
            $" ; {facture.Message()}{(calcul is null ? "" : $" ({calcul.Explication})")} ; {EditionsRcsV2.Message(editions)}.",
            [new TraceGeste("dossier", $"la demande MMA {d.Numero} (inscription {d.NumeroInscription})", idTexte, "a modifie",
                new { Etat = d.LibelleEtat, Nom = d.Nom },
                new { Etat = "Validée", Nom = nom, Mention = new { Type = type, Texte = texte, Date = FormeLigne.Date(dateMention), Registre = registre }, Formalite = idFormalite }),
             .. (peremption is { } q
                 ? [new TraceGeste("dossier", $"l'inscription {d.NumeroInscription}", d.IdInscription.ToString(CultureInfo.InvariantCulture), "a modifie",
                        new { Peremption = q.Ancienne is { } a ? FormeLigne.Date(a) : "" }, new { Peremption = FormeLigne.Date(q.Nouvelle) })]
                 : Array.Empty<TraceGeste>()),
             .. facture.Traces(idClientCree),
             .. EditionsRcsV2.Traces(editions)],
            [idTexte]));
    }

    /// <summary>La décision, son motif, le recommandé et la date de réception, tous contrôlés avant toute écriture (étapes 3 à 4 bis de <see cref="JouerAsync"/>).</summary>
    internal static async Task<DecisionSaisie> LireDecisionAsync(GesteEnCours geste, Demande d, List<ChampEnErreur> erreurs, CancellationToken ct, string valider = Valider)
    {
        var decision = geste.Valeur(SectionDecision, ChampDecision)?.Trim() ?? "";
        var decide = decision is Reclamer or Refuser or Attendre;
        if (decision.Length == 0) erreurs.Add(IssueGeste.Champ(SectionDecision, ChampDecision, CreationV2.Obligatoire(ChampDecision)));
        else if (decision != valider && !decide)
            erreurs.Add(IssueGeste.Champ(SectionDecision, ChampDecision,
                $"« {ChampDecision} » : {decision} n'est pas une décision de l'écran ({valider}, {Reclamer}, {Refuser}, {Attendre})."));
        // 4. Le motif d'une reclamation, d'une attente ou d'un refus (OPE_MOTIF_EVT) ; le recommande, au refus seulement.
        ReclamationRefusV2.MotifSaisi? motif = null;
        if (decide)
        {
            var (lu, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, EcrivainInscriptionsEndettement.ColonneMotif,
                EcrivainInscriptionsEndettement.ColonneMotif, ct, attenteAdmise: true, etape: SectionDecision);
            erreurs.AddRange(erreursMotif);
            motif = lu;
        }
        var recommande = Coche(geste.Valeur(SectionDecision, ChampRecommande));
        if (recommande && decision != Refuser)
            erreurs.Add(IssueGeste.Champ(SectionDecision, ChampRecommande,
                $"Le recommandé ne part qu'avec un refus (chkLRAR d'OPE_MOTIF_EVT) : choisissez « {Refuser} » ou décochez la case."));
        // 4 bis. La date de reception de la reponse (OPE_EVT_ATTENDU_DETAIL.cs:72-79) : la demande a-t-elle deja un detail d'evenement attendu ?
        var evenement = d.Id == 0 ? null : await ReclamationRefusV2.EvenementAsync(geste, d.Id, EcrivainInscriptionsEndettement.TypeEvenement, ct);
        var avecDetail = evenement is { } ev && await DetailAsync(geste, ev, ct);
        var texteReception = geste.Valeur(SectionDecision, ReclamationRefusV2.ChampDateReception)?.Trim() ?? "";
        DateTime? reception = null;
        if (texteReception.Length > 0)
        {
            if (CreationV2.Date(texteReception) is { } lue && lue.Date <= geste.Maintenant.Date) reception = lue.Date;
            else erreurs.Add(IssueGeste.Champ(SectionDecision, ReclamationRefusV2.ChampDateReception,
                $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
            if (!avecDetail)
                erreurs.Add(IssueGeste.Champ(SectionDecision, ReclamationRefusV2.ChampDateReception,
                    $"La demande {d.Numero} n'est ni réclamée ni en attente : la date de réception ne sert qu'à la réponse à une réclamation."));
        }
        else if (avecDetail && (decision == valider || decision == Reclamer))
            erreurs.Add(IssueGeste.Champ(SectionDecision, ReclamationRefusV2.ChampDateReception,
                $"La demande {d.Numero} est {(d.Etat == "W" ? "en attente" : "réclamée")} : la date de réception de la réponse est obligatoire pour la " +
                $"{(decision == valider ? valider.ToLowerInvariant() : "réclamer de nouveau")} (OPE_EVT_ATTENDU_DETAIL.cs:76-79)."));
        return new DecisionSaisie(decision, motif, recommande, reception, evenement);
    }

    /// <summary>
    /// L'ARTICLE DE LA MENTION (DoGetArticles, PROC_MMA.cs:363-396) : l'article de RIG_PARAMETRE (ArticlesInscriptionV2, Inscription.GetCodeArticle,
    /// Inscription.cs:1220-1252) pour le type de l'inscription, la FORMALITE du type de mention (OPE_MENTION_MARGINALE.TypeFormalite, :14-39 : MM, puis
    /// RP, SUB, CO, REN, le dernier coche gagnant) et, pour G et NP, le MEUBLE de l'unique bien concerne ; au palier du montant total de la creance
    /// dans la monnaie du greffe (sinon le premier palier, :1222-1230) ; « C » avec les frais postaux. Il porte le commentaire « |N° &lt;inscription&gt; :
    /// &lt;debiteurs sur 20 caracteres&gt; » ; puis le certificat 21-98 pour les types V, N, G, O, K, NP (FT 18092, :385-394). Null : le motif dit pourquoi.
    /// </summary>
    private static async Task<(ArticleMention? Article, string? Motif)> ArticleMentionAsync(GesteEnCours geste, Demande d, string typeMention, string debiteurs,
        bool avecCourrier, CancellationToken ct)
    {
        var (article, motif) = await ArticleInscriptionAsync(geste, d.IdInscription, typeMention, null, null, avecCourrier, ct);
        if (article is null) return (null, motif);
        var commentaire = $"|N° {d.NumeroInscription} : {(debiteurs.Length > TailleDebiteursFacture ? debiteurs[..TailleDebiteursFacture] : debiteurs)}";
        List<FacturationV2.ArticleDemande> articles = [new(article.Code, 1, commentaire)];
        var certificat = TypesAvecCertificat.Contains(article.TypeInscription);
        if (certificat) articles.Add(new("21-98", 1));
        return (new ArticleMention(articles, article.Explication + (certificat ? ", puis le certificat 21-98 du type" : "")), null);
    }

    /// <summary>L'article d'une inscription existante, son type d'inscription et ce que le message en dit.</summary>
    internal sealed record ArticleInscription(string Code, string TypeInscription, string Explication);

    /// <summary>L'article de RIG_PARAMETRE d'une inscription (Inscription.GetCodeArticle) : pour la formalité <paramref name="formaliteForcee"/> (« R » une radiation, « REN » un
    /// renouvellement), sinon celle du type de mention ; <paramref name="typeForce"/> : le type de l'inscription qui la renouvelle. Null : le motif dit pourquoi.</summary>
    internal static async Task<(ArticleInscription? Article, string? Motif)> ArticleInscriptionAsync(GesteEnCours geste, int idInscription, string? typeMention,
        string? formaliteForcee, string? typeForce, bool avecCourrier, CancellationToken ct, decimal? montantForce = null)
    {
        // La formalite du type de mention (OPE_MENTION_MARGINALE.TypeFormalite, :14-39 : MM, puis RP, SUB, CO, REN, le dernier coche gagnant).
        const string Formalite = """
            CASE WHEN t.R_TYPEMMA_RENOUVELLEMENT = 1 THEN 'REN' WHEN t.R_TYPEMMA_CONTESTATION = 1 THEN 'CO' WHEN t.R_TYPEMMA_SUBROGATION = 1 THEN 'SUB'
                 WHEN t.R_TYPEMMA_RAD_PARTIEL = 1 THEN 'RP' ELSE 'MM' END
            """;
        // Le meuble de l'inscription i (Inscription.cs:1231-1246) : pour G et NP seulement, d'un SEUL bien concerne (sinon RIG v2 ne rend aucun
        // article) ; incorporel = categorie 12 (parts sociales) ou abrege d'edition 9 (TYPE_CATEGORIE_BIEN.IsIncorporel, TYPE_CATEGORIE_BIEN.cs:15-20) ;
        // sans categorie connue, un G est corporel et un NP n'a pas d'article. '' hors G et NP ; NULL : pas d'article.
        var categories = await DemandeClotureeV2.TableAsync(geste, "v2.TYPE_CATEGORIE_BIEN", ct);
        string Categorie(string condition) => categories
            ? "EXISTS (SELECT 1 FROM v2.BIEN_CONCERNE AS b JOIN v2.TYPE_CATEGORIE_BIEN AS c ON c.R_TYPECATEGO_VALEUR = b.BNCNC_TYPE_CATEGORIE_BIEN " +
              $"WHERE b.BNCNC_ID_INSCR = i.Id{condition})"
            : "1 = 0";
        var meuble = $"""
            CASE WHEN ISNULL(@type, RTRIM(i.TypeInscription)) NOT IN ('G', 'NP') THEN ''
                 WHEN (SELECT COUNT(*) FROM v2.BIEN_CONCERNE AS b WHERE b.BNCNC_ID_INSCR = i.Id) <> 1 THEN NULL
                 WHEN {Categorie(" AND (c.R_TYPECATEGO_VALEUR = '12' OR c.R_TYPECATEGO_ABREGE_EDIT = '9')")} THEN 'Incorporel'
                 WHEN {Categorie("")} OR ISNULL(@type, RTRIM(i.TypeInscription)) = 'G' THEN 'Corporel'
                 ELSE NULL END
            """;
        string typeInscription = "", formalite = "MM", monnaie = "";
        string? cle = null;
        decimal? montant = null;
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(@type, ISNULL(RTRIM(i.TypeInscription), '')) AS TypeInscription, {meuble} AS Meuble,
                   (SELECT {Formalite} FROM v2.TYPE_MMA AS t WHERE t.R_TYPEMMA_VALEUR = @mention) AS Formalite,
                   c.MontantTotal AS MontantCreance, ISNULL(RTRIM(c.Monnaie), '') AS MonnaieCreance
            FROM rec.Inscription AS i LEFT JOIN rec.Creance AS c ON c.Id = i.IdCreance WHERE i.Id = @i
            """, ct, new SqlParameter("@i", idInscription), new SqlParameter("@mention", (object?)typeMention ?? DBNull.Value),
                         new SqlParameter("@type", System.Data.SqlDbType.VarChar, 5) { Value = (object?)typeForce ?? DBNull.Value }))
            if (await r.ReadAsync(ct))
            {
                typeInscription = FormeLigne.Texte(r, "TypeInscription");
                cle = r.IsDBNull(r.GetOrdinal("Meuble")) ? null : FormeLigne.Texte(r, "Meuble");
                if (FormeLigne.Texte(r, "Formalite") is { Length: > 0 } f) formalite = f;
                formalite = formaliteForcee ?? formalite;
                if (r["MontantCreance"] is decimal montantLu) montant = montantLu;
                monnaie = FormeLigne.Texte(r, "MonnaieCreance");
            }
        if (cle is null)
            return (null, $"RIG v2 ne rend aucun article pour une inscription {typeInscription} qui n'a pas un seul bien concerné de catégorie connue " +
                          "(Inscription.cs:1231-1246).");
        // Le montant corrigé dans le même geste (un renouvellement) passe devant celui de la base.
        if (montantForce is not null) montant = montantForce;
        // Le montant qui fixe le palier (Inscription.cs:1222-1230) : le montant total de la creance s'il est dans la monnaie du greffe (EUR, XPF a
        // Papeete), sinon 0 -- RIG v2 compte alors le premier palier.
        var monnaieGreffe = await FacturationV2.PapeeteAsync(geste, ct) ? "XPF" : "EUR";
        var retenu = montant is { } m && monnaie == monnaieGreffe ? m : 0m;
        var (article, motif) = await ArticlesInscriptionV2.ArticleAsync(geste, typeInscription, formalite, cle.Length > 0 ? cle : null, retenu, avecCourrier, ct);
        if (article is null) return (null, motif);
        var horsMonnaie = montant is not null && monnaie != monnaieGreffe
            ? $" ; créance en {(monnaie.Length == 0 ? "monnaie inconnue" : monnaie)}, hors de la monnaie du greffe ({monnaieGreffe}) : premier palier" : "";
        return (new ArticleInscription(article.Code, typeInscription, $"{article.Explication}{(avecCourrier ? ", par courrier" : ", sans frais postaux")}{horsMonnaie}"), null);
    }

    /// <summary>Les articles calcules de la validation (<see cref="ArticleMentionAsync"/>) et ce que le message en dit.</summary>
    private sealed record ArticleMention(List<FacturationV2.ArticleDemande> Articles, string Explication);

    /// <summary>La date de peremption d'une inscription changee par sa mention NJD : l'ancienne, la nouvelle, et la duree qui la fixe.</summary>
    private sealed record PeremptionNjd(DateTime? Ancienne, DateTime Nouvelle, string Explication);

    /// <summary>
    /// LA PEREMPTION D'UN NANTISSEMENT JUDICIAIRE DEFINITIF (PROC_MMA.OpegsMentionMarginale_CodeMentionNjdCheckExistence, PROC_MMA.cs:272-286 ;
    /// Inscription.GetDatePeremptionWhenMma, Inscription.cs:476-508 ; OPE_INSCRIPTION.UpdateDatePeremption, :189-229) : une mention NJD validee sur
    /// une inscription N recalcule sa date de peremption -- la date de travail des inscriptions (WINS) plus NbAnneeDeValidite ans et
    /// NbMoisDeValidite mois du type N (INSCRIPTION_PARAMETRE a la date de l'inscription) -- SAUF si une mention NJD de l'inscription (deja
    /// enregistree, ou celle-ci par sa date saisie) est anterieure a la date de travail : seule la premiere NJD la recalcule. Sans duree parametree,
    /// RIG v2 vide la date et avertit (« La durée de validité nécessaire au calcul de la date de péremption n'a pas pu être déterminée ») : la V3
    /// refuse au champ du type de mention, rien n'est ecrit. (null, null) : la peremption ne change pas.
    /// </summary>
    private static async Task<(PeremptionNjd? Peremption, string? Refus)> PeremptionNjdAsync(GesteEnCours geste, Demande d, string typeMention,
        DateTime? dateSaisie, DateTime travail, CancellationToken ct)
    {
        if (typeMention != "NJD") return (null, null);
        string typeInscription = "";
        DateTime dateInscription = default;
        DateTime? ancienne = null;
        bool njdAnterieure;
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(RTRIM(i.TypeInscription), '') AS TypeInscription, i.DateInscription, i.DatePeremption,
                   CASE WHEN EXISTS (SELECT 1 FROM v2.MENTION_MARGINALE AS m WHERE m.MNMRG_ID_INSCR = i.Id AND m.MNMRG_TYPE_MMA = 'NJD'
                                     AND m.MNMRG_DATE < @travail) THEN 1 ELSE 0 END AS NjdAnterieure
            FROM rec.Inscription AS i WHERE i.Id = @i
            """, ct, new SqlParameter("@i", d.IdInscription), new SqlParameter("@travail", travail)))
        {
            if (!await r.ReadAsync(ct)) return (null, null);
            typeInscription = FormeLigne.Texte(r, "TypeInscription");
            if (r["DateInscription"] is DateTime di) dateInscription = di;
            if (r["DatePeremption"] is DateTime dp) ancienne = dp;
            njdAnterieure = Convert.ToInt32(r["NjdAnterieure"], CultureInfo.InvariantCulture) == 1;
        }
        // Le type N seulement (PROC_MMA.cs:273) ; une NJD deja la, ou celle-ci datee avant la date de travail : pas de nouveau calcul (Inscription.cs:487-490).
        if (typeInscription != "N" || njdAnterieure || dateSaisie is { } saisie && saisie.Date < travail) return (null, null);
        var annees = EcrivainInscriptionsEndettement.Entier(await EcrivainInscriptionsEndettement.ParametreAsync(geste, "N", "NbAnneeDeValidite", dateInscription, ct));
        var mois = EcrivainInscriptionsEndettement.Entier(await EcrivainInscriptionsEndettement.ParametreAsync(geste, "N", "NbMoisDeValidite", dateInscription, ct));
        if (annees == 0 && mois == 0)
            return (null, $"Une mention NJD fixe la péremption de l'inscription {d.NumeroInscription} à la date de travail plus la durée de validité du type N, " +
                          "mais cette durée n'a pas pu être déterminée (paramètres NbAnneeDeValidite et NbMoisDeValidite du type N, INSCRIPTION_PARAMETRE ; " +
                          "Inscription.cs:491-500) : faites compléter le paramétrage du greffe avant de valider.");
        return (new PeremptionNjd(ancienne, travail.AddYears(annees).AddMonths(mois),
            $"date de travail du {FormeLigne.Date(travail)} plus {annees} an{(annees > 1 ? "s" : "")}{(mois > 0 ? $" et {mois} mois" : "")}"), null);
    }

    /// <summary>Le PREMIER CREANCIER de l'inscription (numero d'ordre 1) en client divers de son nom et de son adresse (PROC_MMA.cs:90-97) ;
    /// null sans creancier ou sans adresse.</summary>
    internal static async Task<FacturationV2.ClientChoisi?> CreancierAsync(GesteEnCours geste, int idInscription, CancellationToken ct)
    {
        string civilite, nom;
        int adresse;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(RTRIM(CREND_CIVILITE), '') AS Civ, ISNULL(RTRIM(CREND_NOM), '') AS Nom, CREND_ID_ADRBS
            FROM v2.CREANCIER WHERE CREND_ID_INSCR = @i AND CREND_NUM_ORDRE = 1 AND CREND_ID_ADRBS IS NOT NULL ORDER BY CREND_ID_CREND
            """, ct, new SqlParameter("@i", idInscription)))
        {
            if (!await r.ReadAsync(ct)) return null;
            (civilite, nom, adresse) = (FormeLigne.Texte(r, "Civ"), FormeLigne.Texte(r, "Nom"), Convert.ToInt32(r["CREND_ID_ADRBS"], CultureInfo.InvariantCulture));
        }
        return await FacturationV2.ClientDiversAsync(geste, civilite, nom, null, adresse, ct);
    }

    /// <summary>LA RECLAMATION, LA MISE EN ATTENTE, LE REFUS (en-tete) : les controles sont passes ; ce qui se lit encore (facture, client,
    /// parametres d'edition) se lit avant toute ecriture.</summary>
    internal static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, Demande d, string decision, ReclamationRefusV2.MotifSaisi motif,
        bool recommande, DateTime? reception, CancellationToken ct)
    {
        var refus = decision == Refuser;
        var etat = refus ? "O" : decision == Attendre ? "W" : "N";
        var dateTravail = await DateTravailAsync(geste, ct);
        var (debiteurs, _) = await DebiteursAsync(geste, d.IdInscription, ct);

        // Un refus est facture (24-PNRET en recommande, sinon les frais saisis) ; une reclamation ou une attente ne l'est pas.
        // Le client propose : le premier creancier (PROC_MMA.cs:90-97, ChargerDonnees, quelle que soit la decision).
        var creancier = await CreancierAsync(geste, d.IdInscription, ct);
        FacturationV2.Preparation? facturation = null;
        // La lettre part au client d'expédition s'il y en a un (_AddDestinataire, PROC_INSCRIPTION_GENERIQUE.cs:527-537).
        FacturationV2.ClientChoisi? client = null, destinataire = null;
        if (refus)
        {
            List<FacturationV2.ArticleDemande> articles = recommande ? [new("24-PNRET", 1, $"|N° {d.NumeroInscription} : {debiteurs}")] : [];
            var (preparee, refusFacture) = await FacturationV2.PreparerAsync(geste, null, d.Processus, articles, dateTravail, false, ct, clientPropose: creancier);
            if (preparee is null) return refusFacture!;
            facturation = preparee;
            destinataire = preparee.Expedition;
        }
        else
        {
            if (EcrivainInscriptionsEndettement.SaisiesFacture.FirstOrDefault(c => CreationV2.Saisi(geste, FacturationV2.Etape, c).Length > 0) is { } champFacture)
                return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, champFacture,
                    $"{(decision == Attendre ? "Une mise en attente" : "Une réclamation")} n'est pas facturée (RIG v2 : aucune facture sur ses " +
                    "réclamations) : seul le client à facturer sert, sa lettre lui est adressée."));
            var (lu, expedition, refusClient) = await FacturationV2.ClientsAsync(geste, null, d.Processus, ct, creancier);
            if (lu is null) return refusClient!;
            client = lu;
            destinataire = expedition;
        }

        // Les editions et leurs parametres, lus avant toute ecriture.
        if (recommande && !await DemandeClotureeV2.TableAsync(geste, "v2.LETTRE_RECOMMANDEE", ct))
            return IssueGeste.Refuser(IssueGeste.Champ(SectionDecision, ChampRecommande,
                "La base du greffe n'a pas la table des lettres recommandées (LETTRE_RECOMMANDEE) : décochez la case pour refuser sans recommandé."));
        var initiales = await FacturationV2.ReglageAsync(geste, "INITIALES_LRAR_INSCRIPTIONS", ct) == "1";
        var source = new EditionsRcsV2.SourceEdition("INSCRIPTION", d.SourceNeuve ? "-1" : d.IdInscription.ToString(CultureInfo.InvariantCulture));
        var libelleSource = d.SourceNeuve ? EcrivainInscriptionsEndettement.Inscriptions : d.NumeroInscription;
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? destinataire)
        {
            const EditionsRcsV2.TypeEdition immediat = EditionsRcsV2.TypeEdition.Immediat;
            var lettre = refus ? "LOT2_REFUS_INS" : decision == Attendre ? "LOT2_ATTENTE_INS" : "LOT2_RECLAM_INS";
            yield return new(EcrivainInscriptionsEndettement.SansLettreDecision, lettre, idDemande, immediat, libelleSource, destinataire) { Source = source };
            if (refus && recommande)
            {
                var deno = destinataire?.Designation is { } x ? (x.Length > 70 ? x[..70] : x) : "";
                yield return new(EcrivainInscriptionsEndettement.SansLettreRecommandee, "LRAR_RCS", idDemande, immediat, deno, destinataire)
                {
                    SourceDemande = true,
                    LettreRecommandee = new Dictionary<string, object?>
                    {
                        ["LTREC_DATE"] = geste.Maintenant.Date, ["LTREC_DENOMINATION"] = deno, ["LTREC_REFERENCES_1"] = d.NumeroInscription,
                        ["LTREC_REFERENCES_2"] = EcrivainInscriptionsEndettement.ReferenceAgent(geste, initiales),
                        ["LTREC_REFERENCES_3"] = d.Numero.Length > 15 ? d.Numero[..15] : d.Numero,
                        ["LTREC_AVEC_ACCUSE_RECEPTION"] = true, ["LTREC_TAUX_RECOMMANDATION"] = "R1", ["LTREC_LETTRE"] = true,
                    },
                };
            }
            if (refus)
                yield return new(EcrivainInscriptionsEndettement.SansFacture, "LOT2_FACTURE", idDemande, immediat, EcrivainInscriptionsEndettement.Inscriptions,
                    destinataire) { Source = EcrivainInscriptionsEndettement.AucuneSource };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Ecritures (aucun controle apres).
        if (d.Id == 0)
        {
            var (creee, refusCreation) = await CreerAsync(geste, d, ct, etat);
            if (creee is null) return IssueGeste.Refuser(refusCreation!);
            d = creee;
        }
        else await DemandeInscriptionV2.RapportAsync(geste, d.Id, etat, ct);
        var (demande, refusDemande) = await DepotsRcsV2.ReprendreDemandeAsync(geste, d.Id, etat, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NUM_INDICATIF = LEFT(@numero, 14) WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@numero", d.NumeroInscription), new SqlParameter("@id", d.Id));
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, d.Id, EcrivainInscriptionsEndettement.TypeEvenement, etat, motif, reception, ct);
        var retourner = refus ? await ReclamationRefusV2.RetournerAsync(geste, d.Id, dateTravail, ct) : null;

        FacturationV2.Facturation? facture = null;
        int? idClientCree = null;
        int idClient;
        if (facturation is not null)
        {
            var (ecrite2, cree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
            if (ecrite2 is null) return IssueGeste.Refuser(refusFacture!);
            (facture, idClientCree, idClient) = (ecrite2, cree, ecrite2.Facture.Client);
        }
        else
        {
            (idClient, var abregeCree) = await FacturationV2.ClientAsync(geste, client!, ct);
            if (abregeCree is not null) idClientCree = idClient;
        }
        var editions = await DemandeInscriptionV2.EcrireEditionsAsync(geste, Prevues(d.Id, await EcrivainInscriptionsEndettement.DestinataireAsync(geste, destinataire?.Id ?? idClient, ct)), parametres, d.Numero, ct);

        var quoi = refus ? "Refus" : decision == Attendre ? "Mise en attente" : "Réclamation";
        var idTexte = d.Id.ToString(CultureInfo.InvariantCulture);
        var message = $"{quoi} {d.Quoi} {d.NumeroInscription} {(refus ? "enregistré" : "enregistrée")}, demande {d.Numero}, " +
                      $"motif {motif.Code} : {motif.Texte}" + (reception is null ? "" : $" ; réponse reçue le {FormeLigne.Date(reception.Value)}") +
                      (facture is null ? " ; non facturée" : $" ; {facture.Message()}") + $" ; {EditionsRcsV2.Message(editions)}.";
        return await EcrivainInscriptionsEndettement.AvecEditionsAsync(geste, d.Id, ct, new IssueGeste.Fait(message,
            [new TraceGeste("dossier", $"la demande {d.Processus} {d.Numero} (inscription {d.NumeroInscription})", idTexte, "a modifie",
                new { Etat = d.LibelleEtat },
                new { Etat = refus ? "Refusée" : decision == Attendre ? "En attente" : "Réclamée", Motif = $"{motif.Code} : {motif.Texte}",
                      Evenement = EcrivainInscriptionsEndettement.TypeEvenement, Detail = ecrite.IdDetail, Retourner = retourner,
                      Recommande = recommande ? "oui" : "non" }),
             .. (facture?.Traces(idClientCree) ?? []),
             .. EditionsRcsV2.Traces(editions)],
            [idTexte]));
    }

    /// <summary>L'evenement attendu <paramref name="evenement"/> a-t-il deja un detail (une reclamation ou une attente precedente) ?</summary>
    private static async Task<bool> DetailAsync(GesteEnCours geste, int evenement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e", ct,
            new SqlParameter("@e", evenement));
        return await r.ReadAsync(ct);
    }

    /// <summary>« Nouvelle mention sur l'inscription » (voir <see cref="NouvelleMention"/>) : la demande MMA neuve de l'inscription de <paramref name="d"/>.</summary>
    private static async Task<IssueGeste> NouvelleMentionAsync(GesteEnCours geste, Demande d, CancellationToken ct)
    {
        if (d.Maritime)
            return IssueGeste.Refuser($"L'inscription {d.NumeroInscription} est maritime : sa mention suit l'état de transmission blockchain des hypothèques maritimes, que la V3 ne reprend pas.");
        var (creee, refus) = await CreerAsync(geste, d with { Id = 0, Nom = $"MMA sur l'inscription {d.NumeroInscription}" }, ct);
        if (creee is null) return IssueGeste.Refuser(refus!);
        return IssueGeste.Ecrit($"Demande {creee.Numero} « MMA sur l'inscription {d.NumeroInscription} » créée dans la base du greffe : ouvrez-la pour valider, réclamer, mettre en attente ou refuser la mention.",
            [creee.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", $"la demande de mention en marge de l'inscription {d.NumeroInscription}", creee.Id.ToString(CultureInfo.InvariantCulture), "a cree",
                null, new { Demande = creee.Numero, Inscription = d.NumeroInscription, Processus = CodeProcessus }));
    }

    /// <summary>La demande de <paramref name="d"/>, née de son inscription comme à l'ouverture du processus de RIG v2 : son nom, son inscription, son numéro indicatif,
    /// son arrivée ; laissée « Arrivée », la décision du même geste la reprend.</summary>
    internal static async Task<(Demande? Demande, string? Refus)> CreerAsync(GesteEnCours geste, Demande d, CancellationToken ct, string etat = "A")
    {
        // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la MMA creee ici posait son arrivee par un appel explicite apres sa mise a
        // jour ; CreerDemandeAvecArriveeAsync la pose a la creation, dans le meme geste (CreationV2.cs:386), a l'etat « A » comme avant.
        var (creee, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, d.Processus, etat, ct);
        if (creee is null) return (null, refus);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct);
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_ID_INSCR = @inscription, DMND_NUM_INDICATIF = LEFT(@numero, 14), DMND_EN_COURS = 0
                   {(colonnes.Contains("DMND_ARRIVEE_SAISIE") ? ", DMND_ARRIVEE_SAISIE = 1" : "")}
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", d.Nom), new SqlParameter("@inscription", d.IdInscription),
            new SqlParameter("@numero", d.NumeroInscription), new SqlParameter("@id", creee.Id));
        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @l WHERE AFFRE_ID_AFFRE = @a AND NULLIF(AFFRE_LIBELLE, '') IS NULL", ct,
            new SqlParameter("@l", $"Affaire créée le {geste.Maintenant:dd-MM-yyyy}"), new SqlParameter("@a", creee.IdAffaire));
        return (d with { Id = creee.Id, Numero = creee.Numero, Etat = etat, LibelleEtat = "Arrivée" }, null);
    }

    private static async Task<Demande?> LireDemandeAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_ETAT_DEMANDE, e.R_ETATDEMAND_LIBELLE_ECRAN, i.Id AS IdInscription,
                   i.NumeroInscription, i.IdBateau
            FROM v2.DEMANDE AS d WITH (UPDLOCK, HOLDLOCK)
            JOIN rec.Inscription AS i WITH (UPDLOCK) ON i.Id = d.DMND_ID_INSCR
            LEFT JOIN v2.ETAT_DEMANDE AS e ON e.R_ETATDEMAND_VALEUR = d.DMND_ETAT_DEMANDE
            WHERE d.DMND_ID_DMND = @id AND d.DMND_CODE_PROSS = 'MMA'
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Demande(id, FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_NOM"), FormeLigne.Texte(r, "DMND_ETAT_DEMANDE"),
            FormeLigne.Texte(r, "R_ETATDEMAND_LIBELLE_ECRAN"), Convert.ToInt32(r["IdInscription"], CultureInfo.InvariantCulture),
            FormeLigne.Texte(r, "NumeroInscription"), r["IdBateau"] is not DBNull);
    }

    /// <summary>La date de travail des inscriptions (WINS, active) ; le jour du geste si la base n'en a pas.</summary>
    internal static async Task<DateTime> DateTravailAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(
            "SELECT DateTravail FROM ref.DateTravail WHERE Code = @code AND EstActif = 1", ct,
            new SqlParameter("@code", DateTravailInscriptions));
        return await r.ReadAsync(ct) && r[0] is DateTime d ? d.Date : geste.Maintenant.Date;
    }

    /// <summary>DesignationDebiteursSansCivilite (Inscription.cs:571-578) et le SIREN du PREMIER debiteur, vide s'il n'en a pas
    /// (DebiteursEnd.FirstOrDefault()?.DBEND_NUM_SIREN, PROC_MMA.cs:120). La V2 lit les debiteurs sans ORDER BY (Inscription.cs:521) :
    /// l'ordre de la cle, DBEND_ID_DBEND.</summary>
    internal static async Task<(string Designation, string? Siren)> DebiteursAsync(GesteEnCours geste, int idInscription, CancellationToken ct)
    {
        var morceaux = new List<string>();
        string? siren = null;
        await using var r = await geste.LireAsync("""
            SELECT DBEND_DENOMINATION, DBEND_DESIGNATION, DBEND_NUM_SIREN FROM v2.DEBITEUR_END WHERE DBEND_ID_INSCR = @i ORDER BY DBEND_ID_DBEND
            """, ct, new SqlParameter("@i", idInscription));
        while (await r.ReadAsync(ct))
        {
            var denomination = FormeLigne.Texte(r, "DBEND_DENOMINATION");
            var numero = FormeLigne.Texte(r, "DBEND_NUM_SIREN");
            if (morceaux.Count == 0) siren = numero.Length > 0 ? numero : null;
            morceaux.Add((denomination.Length > 0 ? denomination : FormeLigne.Texte(r, "DBEND_DESIGNATION")) + (numero.Length > 0 ? $" ({numero})" : ""));
        }
        return (string.Join(" / ", morceaux), siren);
    }
}

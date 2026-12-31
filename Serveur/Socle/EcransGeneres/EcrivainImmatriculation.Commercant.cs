using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed partial class EcrivainImmatriculation
{
    /// <summary>
    /// « Immatriculation d'un commerçant » (PROC_IMMATPP) : « Valider la formalité » d'une immatriculation principale de PERSONNE PHYSIQUE par
    /// création (processus A1_C de RIG v2, MODELE_PROCESSUS 875, 35 étapes) depuis une demande reçue -- au guichet ou du guichet unique (INPI) --
    /// ou comme une formalité neuve du guichet ; sa réclamation, sa mise en attente et son refus. Plan-0b5d53ce, lot 29 (08/12/2026). Classe
    /// imbriquée de EcrivainImmatriculation : elle en reprend les contrôles (SIREN, adresses), la demande reçue, la réponse à une réclamation et
    /// la décision (DeciderAsync), sous le code A1_C.
    ///
    /// SOURCE (ancien RIG) : les étapes du modèle 875 (extrait RIG_DEV du chef conv-687, 07/12/2026 : 1GDMN1, 1CLIENTN, 1RA1, 2RIPP_S
    /// obligatoire, 2RPAC_PP, ETB_PCPEC, 4R1, 4RBOD, 5RCR_1, 9RMJ01, 9RMJ21, RCSIMPPP, REJETRCS, RCSIMPPR, CTRFACTMIC...) ; ce qu'une A1_C
    /// VALIDEE a écrit, table par table, relevé dans RIG_DEV le 08/12/2026 (relevés du chef, scripts lot29b\q-a1c.sql et q-a1c-2.sql) : la
    /// demande 7035488 (D2619900502, Lais ZEGHOUBI, micro-entrepreneur du guichet unique, dossier 214710, action 1550498) et la demande 7028686
    /// (D2608300090, Jordan DOS REIS, hors micro-entreprise, facture 26-019280), avec le profil des 914 A1_C validées en 2026 ; la règle des
    /// émoluments d'un micro-entrepreneur : Bin Ult Dot Net\ULT_RCS_ADMIN_NET\ULT\ULTA\ULT_ART_MICROE.cs:14-66 ; l'article de la création :
    /// ULT_ADD_CREA.cs:18-62 (le code « bis » si l'établissement EPP est une création, origine du fonds C).
    ///
    /// CE QUE « Valider la formalité » CONTROLE (avant toute écriture ; un refus met le champ en rouge, toutes les erreurs à la fois) :
    ///   1. la demande, si un numéro est saisi : une A1_C du greffe, ni validée, ni refusée, ni supprimée ; la date d'arrivée, pas après le jour ;
    ///   2. le SIREN (ULT_G1SIR02.cls:61-125) et qu'aucun dossier du greffe ne le porte ; la date d'immatriculation, pas après le jour ; le motif
    ///      (MOTIF_IMMAT : 1 « nouveau commerçant », 2 « reprise après cessation » -- 794 et 120 des A1_C validées en 2026) ;
    ///   3. le commerçant (2RIPP_S, obligatoire) : civilité MR ou MME, nom, prénoms, date et lieu de naissance, domicile ; la naissance avant
    ///      le jour (ULT_VRFAGEPP.cls:67-71, bloquant), moins de 18 ou plus de 90 ans signalé sans bloquer (:73-80) ;
    ///   4. l'établissement principal (ETB_PCPEC) : son adresse complète ou vide (le domicile), le code postal sur cinq chiffres, le NIC sur
    ///      cinq chiffres (celui de l'INSEE, saisi ou repris ; sans NIC, rien : 15 EPP sans NIC dans RIG_DEV en 2026), la date de début obligatoire ;
    ///      l'activité déclarée (2RPAC_PP), obligatoire ;
    ///   5. le client à facturer (1CLIENTN, obligatoire), la facture (FacturationV2.PreparerAsync) quand il y en a une ;
    ///   6. l'annonce BODACC de l'évènement (ICRE ou IRCRE : A0010, catégorie CPP, BodaccV2.EvenementAsync en personne physique).
    ///
    /// CE QUE LA VALIDATION ECRIT (9RMJ01), au mot près de RIG_DEV :
    ///   - les numéros : d'arrivée RA1 (celui de l'action de la demande reçue, sinon nouveau), de gestion RGA (type A1 : 2026A00932), chronologique
    ///     RC1 (F26/009935), du casier RCJN (2026CJ02699) ; pas de dépôt (76 des 914 A1_C de 2026 en ont un : non repris, voir plus bas) ;
    ///   - l'adresse du domicile et celle de l'établissement (le domicile s'il n'en a pas d'autre : 797 sur 914) ; l'ENTREPRISE (rcs.Identite :
    ///     SIREN, civilité, désignation « NOM Prénom » -- « ZEGHOUBI Lais », « DOS REIS Jordan » --, patronyme, prénom, naissance, forme PP, nom
    ///     commercial en complément de désignation, NAF, état 3, à l'adresse de l'établissement) ; le DOSSIER (rcs.Dossier : type A1, motif 1 ou
    ///     2, micro-entrepreneur, état 1, VAX 0101, première immatriculation) ;
    ///   - l'INSCRIT PP (rcs.DossierPhysique et son identité : identité, nom d'usage -- le patronyme sans autre --, prénom d'usage -- le premier --, sans nom commercial,
    ///     naissance, pays et nationalité, au domicile ; ni conjoint collaborateur, ni tutelle, ni curatelle) ;
    ///   - l'activité du dossier (rcs.Activite : le NAF seul, l'activité déclarée vide -- 807 sur 807 --, non permanente) et celle de
    ///     l'établissement (l'activité déclarée et son NAF) ; l'établissement principal EPP (rcs.Etablissement : rang 1, début, origine C,
    ///     exploitation D, NIC, catégorie EP, état CFE O, permanent, commercial, enseigne, nom commercial, greffe) ;
    ///   - l'ACTION A1_C (sans dépôt), son inscription I (envoi INPI), son évènement ICRE « Immatriculation d'une personne physique (création) du
    ///     <début> » ou IRCRE « Reprise de l'activité non salariée du <début> » (objet du dépôt), sa mention ICRE ou IRCRE (non diffusable, numéro
    ///     = le chronologique) ; le CASIER JUDICIAIRE du commerçant (914 A1_C sur 914 : état 1 « à envoyer », motif IRC) ;
    ///   - la DEMANDE validée (V, dossier, action, numéro indicatif = le numéro de gestion, numéros « chrono- » sans dépôt : « F26/009935- ») ;
    ///   - la FACTURE (RCSIMPPP) : le titre 21-RCIPP commenté « PP <NOM> <nom commercial> » (« PP DOS REIS » suivi d'une espace, nom commercial
    ///     vide : convention relevée sur deux factures, la seconde partie à confirmer), l'immatriculation par création 21-41 (le 201 BIS de RIG v2)
    ///     hors micro-entreprise, les frais des réclamations (21-RCREJ x le nombre de réclamations : 26-RCREJ x 4 de D2606500902). Un
    ///     MICRO-ENTREPRENEUR ne paie pas les émoluments (ULT_ART_MICROE.cs) : sans réclamation, il n'a pas de facture (302 sur 302 en 2026) ;
    ///   - les éditions « lot un », différées (RIG_DEV, 2026) : EFORMA1_1_IMP (rang 1), FACT_3_IMP (rang 2, avec la facture), KBISXML_1_PDF
    ///     (rang 4 : 1 exemplaire pour un micro-entrepreneur -- 866 sur 867 --, 4 sinon -- 47 sur 47) ;
    ///   - l'annonce BODACC A0010 (BodaccV2.EcrireImmatriculationAsync, en personne physique : statut A, identité, nom commercial, activité,
    ///     début, adresse de l'établissement, catégorie CPP ; comme l'annonce 743901 de RIG_DEV).
    ///
    /// LA RECLAMATION, LA MISE EN ATTENTE ET LE REFUS : ceux d'une B1_C (EcrivainImmatriculation.DeciderAsync), sous le code A1_C, la facture du
    /// refus commentée « PP <NOM> <nom commercial> » (RIG_DEV, refus D2607900022 : 26-RCRET « PP  », 26-1, 806 ; ses lettres ARECLARET_22_IMP rang 3,
    /// FACT_3_IMP rang 8, ILRARRET_1_IMP rang 9 ; 1 704 A1_C refusées depuis 2025, mêmes lettres qu'une B1_C).
    ///
    /// NON REPRIS (nommés, le message du geste les répète) : le passage CFE (PSSCF, étapes RM0) et la réponse au guichet unique ; le dépôt d'actes joint à l'immatriculation (76 des 914 A1_C de 2026 : 26-52 et certificat CDAS_1_IMP) ; la
    /// déclaration d'affectation du patrimoine (2RDAP, inactive au modèle) ; le conjoint collaborateur et l'information du conjoint commun en biens
    /// (évènement ACONJ, 2 sur 914) ; les mentions AIRM, AAAAC et NODET que RIG_DEV porte en plus sur certaines A1_C (2RMOB_1, saisie libre de
    /// l'agent).
    ///
    /// PAR LOT : la route /lots joue chaque ligne par ce même écrivain ; une ligne qui porte le numéro de sa demande (RepriseParLigne) part sans
    /// les champs obligatoires, l'écrivain prend ceux que le guichet unique a posés dans SA saisie (ReprisePpAsync) et met en rouge, sur la
    /// ligne, ce qu'elle ne porte pas.
    ///
    /// LES AUTRES IMMATRICULATIONS D'UNE PERSONNE PHYSIQUE (lot 3 du plan-9ec7f16d, 22/12/2026) : les mêmes étapes sous un autre code, chacune relevée
    /// dans RIG_DEV sur ses demandes validées depuis 2025.
    ///   - A1_T, par TRANSFERT (MODELE_PROCESSUS 877 ; 70 demandes, référence 7027124) : dossier A1 de motif T, première immatriculation au greffe
    ///     d'origine ; évènement et mention diffusable ITRCA à la date d'effet ; ancien établissement AEPP clos (rang 100001, greffe d'origine, état CFE T) ;
    ///     ni casier, ni activité du dossier (70 sur 70) ; annonce A0022 au tarif 2, avec son seul descriptif ; facture 21-RCIPP, 21-39 (le 201), la
    ///     notification au greffe d'origine, la taxe BODACC 832 -- dont un micro-entrepreneur ne paie que la taxe (ULT_ART_MICROE.cs : les articles 8xx
    ///     restent) ; Kbis au rang 3, notification ANOTIF_1_IMP au rang 6, tout de suite.
    ///   - I1, l'EIRL d'un non-commerçant (MODELE_PROCESSUS 1741 ; une seule validée, 6607823, et 133 refusées) : dossier I1 (2025I00001), chronologique
    ///     RC5, évènement et mention IEIRL, ni casier, ni annonce, ni activité du dossier ; facture 21-I1, 21-78, puis 801 du guichet unique.
    ///   - IAC, l'AGENT COMMERCIAL : son écran à lui (EcrivainImmatriculation.AgentCommercial.cs), ce même geste.
    /// </summary>
    internal class ImmatriculationCommercant : IEcrivainEcran
    {
        internal const string NomEcranCommercant = "Immatriculation d'un commerçant";

        // Les étapes et champs du descripteur PROC_IMMATPP (Pont/EcransGeneres/Formalites.cs), au mot près. « Demande reçue », « Dossier RCS »,
        // « Activité », « Facturation », « Éditions » et « Réclamation ou refus » sont celles de l'immatriculation d'une société.
        internal const string EtapeCommercant = "Commerçant", EtapeEtablissement = "Établissement principal";

        /// <summary>Le commerçant exerce en ambulant (ETBLS_AMBULANT, l'« E » de la rubrique E73.2 des liasses) : 7 des 3 752 A1_C depuis 2025 ; à ne pas confondre avec l'activité ambulante (504).</summary>
        internal const string ChampCommercantAmbulant = "Commerçant ambulant";
        internal const string ChampMotif = "Motif", ChampMicro = "Micro-entrepreneur",
                              MotifNouveau = "Nouveau commerçant", MotifReprise = "Reprise après cessation";

        /// <summary>Les évènements de l'immatriculation d'un commerçant : ICRE (motif 1, « nouveau commerçant ») et IRCRE (motif 2, « reprise après
        /// cessation »), relevés dans RIG_DEV (794 et 120 A1_C validées en 2026, leur mention du même code).</summary>
        internal const string EvenementCreationPp = "ICRE", EvenementReprisePp = "IRCRE";

        /// <summary>Les évènements du transfert (ITRCA), de l'EIRL (IEIRL) et de l'agent commercial (IAC) : leur mention porte le même code.</summary>
        internal const string EvenementTransfertPp = "ITRCA", EvenementEirl = "IEIRL", EvenementAgent = "IAC";

        /// <summary>Le descriptif de l'annonce d'un transfert (RIG_DEV, annonce 743713 ; 16 des 16 A0022 de 2026).</summary>
        internal const string DescriptifTransfertPp = "Immatriculation suite au transfert de l'établissement principal hors ressort.";

        // Le transfert d'un commerçant (Formalites.cs, au mot près) : ni numéro de gestion ni ancien siège, son ancien établissement seulement.
        internal const string ChampTransfertPp = "Immatriculation par transfert (A1_T)", ChampEirl = "EIRL d'un non-commerçant (I1)",
                              ChampAncienEtabVoie = "Ancien établissement — voie", ChampAncienEtabCp = "Ancien établissement — code postal",
                              ChampAncienEtabCommune = "Ancien établissement — commune", ChampAncienEtabNic = "Ancien établissement — NIC",
                              // Ses détails (ETB_PCPEC de RIG v2, l'opération AEPP) : 46 des 63 A1_T validées depuis 2025 ont son début, son activité et son occupation.
                              ChampAncienEtabDevenir = "Ancien établissement — devenir", ChampAncienEtabPrecision = "Ancien établissement — précision du devenir", ChampAncienEtabFinSalaries = "Ancien établissement — fin d'emploi des salariés", ChampAncienEtabDebut = "Ancien établissement — début d'activité",
                              ChampAncienEtabActivite = "Ancien établissement — activité", ChampAncienEtabNature = "Ancien établissement — nature de l'activité",
                              ChampAncienEtabAmbulante = "Ancien établissement — activité ambulante", ChampAncienEtabSalaries = "Ancien établissement — présence de salariés",
                              ChampAncienEtabComplement = "Ancien établissement — complément d'adresse", ChampAncienEtabNom = "Ancien établissement — nom commercial",
                              ChampAncienEtabEnseigne = "Ancien établissement — enseigne", ChampAncienEtabStatut = "Ancien établissement — statut du local",
                              ChampAncienEtabDomiciliataire = "Ancien établissement — domiciliataire", ChampAncienEtabSirenDomiciliataire = "Ancien établissement — SIREN du domiciliataire",
                              ChampAncienEtabDomiciliation = "Ancien établissement — date de domiciliation",
                              // Le texte de l'ITRCA, retouché : 46 des 63 gardent celui de la création (ICRE), que la réception du guichet unique avait posé avant que l'agent
                              // ne passe l'évènement en transfert (LiasseCfeV2.cs:536). Vide : le texte du transfert (CODE_MENTION).
                              ChampTexteTransfert = "Texte de la mention, s'il est retouché";
        private static readonly string[] ChampsTransfertPp =
            [ChampGreffeOrigine, ChampImmatOrigine, ChampEffetTransfert, ChampAncienEtabVoie, ChampAncienEtabCp, ChampAncienEtabCommune, ChampAncienEtabNic, ChampAncienEtabDevenir,
             ChampAncienEtabPrecision, ChampAncienEtabFinSalaries, ChampAncienEtabDebut, ChampAncienEtabActivite, ChampAncienEtabNature, ChampAncienEtabAmbulante, ChampAncienEtabSalaries, ChampAncienEtabComplement, ChampAncienEtabNom, ChampAncienEtabEnseigne, ChampAncienEtabStatut, ChampAncienEtabDomiciliataire, ChampAncienEtabSirenDomiciliataire,
             ChampAncienEtabDomiciliation, ChampNotification, ChampChequeGreffe, ChampTexteTransfert];
        /// <summary>Les notifications d'un transfert de personne physique (TYPE_NOTIFICATION de RIG_DEV) : leur code est le début de l'option.</summary>
        private static readonly string[] TypesNotificationPp = ["PTS", "PTM", "PTP", "NGR"];

        /// <summary>Vrai pour l'écran de l'agent commercial (IAC) : registre spécial, pas de transfert, d'EIRL ni de motif.</summary>
        internal virtual bool AgentCommercial => false;

        /// <summary>Le titre de l'étape d'identité : « Commerçant », ou « Agent commercial ».</summary>
        internal virtual string EtapePersonne => EtapeCommercant;

        /// <summary>Ce que le message du geste rappelle de ce que la V3 ne fait pas encore (voir NON REPRIS).</summary>
        internal const string NonReprisCommercant = "Non repris par la V3 : le passage CFE, la réponse au guichet unique (INPI), " +
                                                    "les actes joints autres que l'attestation du conjoint, le conjoint collaborateur.";

        /// <summary>L'information donnée au conjoint commun en biens (évènement ACONJ, 154 des 3 787 A1_C et 7 des 429 IAC de RIG_DEV depuis 2025).</summary>
        private const string ChampGratuitInpi = "Dépôt gratuit à l'INPI" /* 1CC01 « Dépôt INPI Gratuit ? » : 150 des 362 dépôts */, ChampConjoint = "Conjoint commun en biens informé", ChampAttestation = "Attestation d'information du conjoint, date";

        /// <summary>Ce que la saisie d'un agent commercial porte en plus (étapes ETB_PCPEC, 2RPAC_3 et 1RAC du modèle 1077) : l'activité de l'établissement (57 des 419 IAC
        /// validées depuis 2025 n'ont pas celle du dossier), son début propre (85), celui de l'activité déclarée (244), le fonds créé (239), la date d'effet du dossier (24).</summary>
        internal const string ChampDebutActivite = "Date de début de cette activité", ChampDebutDeclaree = "Date de début de l'activité déclarée", ChampFondsCree = "Fonds créé par l'agent", ChampEffetDossier = "Date d'effet du dossier";

        /// <summary>Le libellé de la pièce ACONJ de RIG v2, espaces compris.</summary>
        private const string TexteAttestation = "Attestation de délivrance de l'information donnée au conjoint commun en biens, sur les conséquences des dettes " +
                                                "contractées dans l'exercice de sa profession, sur les biens communs   du ";

        private HashSet<string>? _saisiesLues;
        private HashSet<string> SaisiesLuesPp => _saisiesLues ??=
        [
            .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)),
            .. (AgentCommercial ? new[] { ChampSiren, ChampImmat, ChampMicro } : [ChampSiren, ChampImmat, ChampMotif, ChampMicro, ChampEirl]).Select(c => GesteEcran.Cle(EtapeDossier, c)),
            .. new[] { ChampCivilite, ChampNom, ChampPrenoms, ChampNomUsage, ChampNaissance, ChampLieu, ChampDepartement, ChampPays, ChampNationalite,
                       ChampDomVoie, ChampDomCp, ChampDomCommune, ChampNomCommercial, ChampPiece, ChampPieceDate, ChampPieceNumero, ChampConjoint, ChampAttestation, ChampPerePrenoms, ChampMereNom, ChampMerePrenoms, ChampPereNom, ChampPrenomUsage, ChampGratuitInpi }
                .Select(c => GesteEcran.Cle(EtapePersonne, c)),
            .. new[] { ChampAvantVoie, ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ChampDebut, ChampEffet, ChampSalaries, ChampEnseigne, ChampNic, ChampStatutLocal,
                       ChampDomiciliataire, ChampSirenDomiciliataire, ChampDateDomiciliation }
                .Select(c => GesteEcran.Cle(EtapeEtablissement, c)),
            .. (AgentCommercial ? [] : new[] { GesteEcran.Cle(EtapeEtablissement, ChampCommercantAmbulant) }), .. (AgentCommercial ? [] : SaisiesFonds),
            .. (AgentCommercial ? [] : ChampsTransfertPp.Append(ChampTransfertPp)).Select(c => GesteEcran.Cle(EtapeTransfert, c)),
            .. new[] { ChampActivite, ChampNaf, ChampNature, ChampAmbulante, ChampObservations }.Select(c => GesteEcran.Cle(EtapeActivite, c)),
            .. (AgentCommercial ? new[] { GesteEcran.Cle(EtapeActivite, ChampActiviteEtablissement), GesteEcran.Cle(EtapeActivite, ChampDebutActivite), GesteEcran.Cle(EtapeActivite, ChampDebutDeclaree), GesteEcran.Cle(EtapeEtablissement, ChampFondsCree), GesteEcran.Cle(EtapeDossier, ChampEffetDossier) } : []),
            .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
            .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis, SansCertificat]),
            .. ReclamationRefusV2.Saisies,
            GesteEcran.Cle(EtapeReclamation, ChampLettreRefus),
        ];

        public virtual string Procedure => "PROC_IMMATPP";
        public virtual string Ecran => NomEcranCommercant;
        public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

        public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
        {
            // Ce que la demande reçue porte déjà : sa date d'arrivée (la valeur d'un champ que l'agent laisse vide, proposée par « Vérifier »).
            var reprises = new Dictionary<string, string>();
            string S(string etape, string champ) => Saisi(geste, etape, champ) is { Length: > 0 } saisi ? saisi : reprises.GetValueOrDefault(GesteEcran.Cle(etape, champ), "");
            Dictionary<string, string> Propositions() => reprises.Where(p => string.IsNullOrWhiteSpace(geste.Demande.Valeurs.GetValueOrDefault(p.Key)))
                                                                .ToDictionary(p => p.Key, p => p.Value);
            // 0. Une saisie non lue.
            if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLuesPp.Contains(v.Key)) is { Key: { } nonLue })
                return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider la formalité » de la V3 : l'immatriculation l'ignorerait, rien n'est enregistré.");

            // 1. La demande reçue (une A1_C) ; sans numéro, une formalité neuve du guichet, dont la demande est créée à la validation.
            DemandeRecue? demande = null;
            if (S(EtapeDemande, ChampDemande) is { Length: > 0 } numeroDemande)
            {
                var (lue, refusDemande) = await DemandeAsync(geste, numeroDemande, ct, AgentCommercial ? [FormaliteAgent] : [FormaliteCommercant, TransfertCommercant, FormaliteEirl, CommercantAvecAchat, CommercantAvecLocation]);
                if (lue is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
                demande = lue;
            }
            // La formalité : le code de la demande, sinon la case cochée d'une formalité neuve.
            var transfert = !AgentCommercial && (demande is null ? Coche(Saisi(geste, EtapeTransfert, ChampTransfertPp)) : demande.Code == TransfertCommercant.Code);
            var eirl = !AgentCommercial && (demande is null ? Coche(Saisi(geste, EtapeDossier, ChampEirl)) : demande.Code == FormaliteEirl.Code);
            var natureFonds = AgentCommercial ? null : NatureChoisie(geste) ?? demande?.Code switch
            {
                LecteurImmatriculation.CodeCommercantAchat => NatureFonds.Achat, LecteurImmatriculation.CodeCommercantLocation => NatureFonds.Location, _ => (NatureFonds?)null,
            };
            var formalite = AgentCommercial ? FormaliteAgent : transfert ? TransfertCommercant : eirl ? FormaliteEirl
                          : natureFonds is { } reprise ? reprise is NatureFonds.Achat or NatureFonds.Apport ? CommercantAvecAchat : CommercantAvecLocation : FormaliteCommercant;
            if (!AgentCommercial && Coche(Saisi(geste, EtapeTransfert, ChampTransfertPp)) && (!transfert || eirl))
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeTransfert, ChampTransfertPp, demande is null
                    ? $"Une formalité est un transfert (A1_T) ou une EIRL (I1), pas les deux : décochez « {ChampTransfertPp} » ou « {ChampEirl} »."
                    : $"La demande n'est pas un transfert ({demande.Code}) : décochez « {ChampTransfertPp} », ou validez une demande de transfert (A1_T)."));
            if (!AgentCommercial && Coche(Saisi(geste, EtapeDossier, ChampEirl)) && !eirl)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampEirl,
                    $"La demande n'est pas une EIRL ({demande!.Code}) : décochez « {ChampEirl} », ou validez une demande d'EIRL (I1)."));
            // La décision (GNOVALID, puis 9RMJ21) : celle d'une B1_C, sous le code A1_C ; le nom saisi du commerçant, sinon celui de la demande.
            if (ReclamationRefusV2.Decision(geste).Length > 0)
            {
                var nomSaisi = string.Join(" ", new[] { Saisi(geste, EtapePersonne, ChampNom).ToUpperInvariant(), Saisi(geste, EtapePersonne, ChampPrenoms) }
                    .Where(p => p.Length > 0));
                var nomDecision = nomSaisi.Length > 0 ? nomSaisi : demande is null ? "" : NomSansLiaison(demande);
                return await DeciderAsync(geste, demande, formalite, nomDecision, (EtapePersonne, ChampNom),
                    CommentaireFacture(Saisi(geste, EtapePersonne, ChampNomUsage) is { Length: > 0 } usageSaisi ? usageSaisi : Saisi(geste, EtapePersonne, ChampNom)), ct);
            }
            if (Saisi(geste, EtapeReclamation, ChampLettreRefus).Length > 0)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"La lettre de refus ne sert qu'à un refus : choisissez « {ReclamationRefusV2.Refuser} », ou videz-la pour valider la formalité."));
            if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampCodeMotif).Length > 0 || Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampMotif).Length > 0)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision,
                    $"Un motif est saisi sans décision : choisissez « {ReclamationRefusV2.Reclamer} », « {ReclamationRefusV2.Refuser} » ou « {ReclamationRefusV2.Attendre} », ou videz le motif pour valider la formalité."));
            if (demande is not null) reprises = await ReprisePpAsync(geste, demande, ct);
            if (demande is not null && transfert) reprises[GesteEcran.Cle(EtapeTransfert, ChampTransfertPp)] = "true";
            if (demande is not null && eirl) reprises[GesteEcran.Cle(EtapeDossier, ChampEirl)] = "true";
            // La réponse à une réclamation (ou à une mise en attente) : la date de réception est obligatoire (VERATTRJ 9VSURVENU).
            var evenementEnAttente = demande is { Etat: "N" or "W" } ? await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenementAttendu, ct) : null;
            DateTime? reception = null;
            if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
            {
                if (evenementEnAttente is null)
                    return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                        "La demande n'est ni en réclamation ni en attente : la date de réception ne sert qu'à la réponse à une réclamation."));
                if (Date(texteReception) is not { } lueReception || lueReception.Date > geste.Maintenant.Date)
                    return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                        $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
                reception = lueReception.Date;
            }
            else if (evenementEnAttente is not null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"La demande {demande!.Numero} est {(demande.Etat == "N" ? "en réclamation" : "en attente")} : la date de réception de la réponse est obligatoire pour valider la formalité."));

            var erreurs = new List<ChampEnErreur>();
            void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
            var jour = geste.Maintenant.Date;
            DateTime? LireDate(string etape, string champ, bool obligatoire)
            {
                var texte = S(etape, champ);
                if (texte.Length == 0) { if (obligatoire) Rouge(etape, champ, Obligatoire($"{etape} › {champ}")); return null; }
                if (Date(texte) is { } d) return d.Date;
                Rouge(etape, champ, $"« {etape} › {champ} » : date illisible ({texte}).");
                return null;
            }
            string Requis(string etape, string champ)
            {
                var v = S(etape, champ);
                if (v.Length == 0) Rouge(etape, champ, Obligatoire($"{etape} › {champ}"));
                return v;
            }

            // 1. La date d'arrivée.
            var arrivee = LireDate(EtapeDemande, ChampArrivee, true);
            if (arrivee > jour) Rouge(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour.");

            // 2. Le dossier : SIREN et disponibilité, date d'immatriculation, motif, micro-entrepreneur.
            var siren = S(EtapeDossier, ChampSiren).Replace(" ", "", StringComparison.Ordinal);
            if (siren.Length == 0) Rouge(EtapeDossier, ChampSiren, Obligatoire($"{EtapeDossier} › {ChampSiren}"));
            else if (ControleSiren(siren) is { } refusSiren) Rouge(EtapeDossier, ChampSiren, refusSiren);
            else if (await DossierDuSirenAsync(geste, siren, ct, [formalite.TypeRcs]) is { } existant)
                Rouge(EtapeDossier, ChampSiren, $"Le SIREN {FormeLigne.Siren(siren)} est déjà porté par le dossier {FormeLigne.NumeroGestion(existant)} du greffe : une immatriculation principale crée un dossier neuf.");
            var immat = S(EtapeDossier, ChampImmat).Length > 0 ? LireDate(EtapeDossier, ChampImmat, false) : jour;
            if (immat > jour) Rouge(EtapeDossier, ChampImmat, "La date d'immatriculation doit être antérieure ou égale à la date du jour.");
            var motif = S(EtapeDossier, ChampMotif) is { Length: > 0 } m ? m : MotifNouveau;
            if (motif is not (MotifNouveau or MotifReprise))
                Rouge(EtapeDossier, ChampMotif, $"« {motif} » n'est pas un motif d'immatriculation d'un commerçant : « {MotifNouveau} » ou « {MotifReprise} ».");
            else if ((transfert || eirl) && Saisi(geste, EtapeDossier, ChampMotif).Length > 0)
                Rouge(EtapeDossier, ChampMotif, "Le motif ne se choisit que pour l'immatriculation d'un commerçant par création : videz-le.");
            var micro = Coche(S(EtapeDossier, ChampMicro));

            // 3. Le commerçant (2RIPP_S) : identité, naissance (VRFAGEPP), domicile.
            var avertissements = new List<string>();
            var civilite = Requis(EtapePersonne, ChampCivilite).ToUpperInvariant();
            if (civilite.Length > 0 && civilite is not ("MR" or "MME"))
                Rouge(EtapePersonne, ChampCivilite, $"La civilité « {civilite} » n'est pas celle {(AgentCommercial ? "d'un agent commercial" : "d'un commerçant")} dans RIG v2 : MR ou MME.");
            var nom = Requis(EtapePersonne, ChampNom).ToUpperInvariant();
            var prenoms = Requis(EtapePersonne, ChampPrenoms);
            var naissance = LireDate(EtapePersonne, ChampNaissance, true);
            if (naissance >= jour) Rouge(EtapePersonne, ChampNaissance, "La date de naissance doit être inférieure à la date du jour.");
            else if (naissance is { } ne && Age(ne, jour) is var age && (age >= 90 || age < 18))
                avertissements.Add($"{(AgentCommercial ? "Cet agent commercial" : "Ce commerçant")} a {(age >= 90 ? "plus de 90 ans" : "moins de 18 ans")}.");
            var lieu = Requis(EtapePersonne, ChampLieu);
            var domVoie = Requis(EtapePersonne, ChampDomVoie);
            var domCp = Requis(EtapePersonne, ChampDomCp);
            if (domCp.Length > 0 && !CodePostalFrancais(domCp)) Rouge(EtapePersonne, ChampDomCp, $"Le code postal « {domCp} » doit compter cinq chiffres.");
            var domCommune = Requis(EtapePersonne, ChampDomCommune);
            var nomUsage = NulSiVide(S(EtapePersonne, ChampNomUsage))?.ToUpperInvariant();
            var nomCommercial = NulSiVide(S(EtapePersonne, ChampNomCommercial));
            var departement = NulSiVide(S(EtapePersonne, ChampDepartement));
            var pays = S(EtapePersonne, ChampPays) is { Length: > 0 } p ? p.ToUpperInvariant() : "FRA";
            var nationalite = S(EtapePersonne, ChampNationalite) is { Length: > 0 } nat ? nat.ToUpperInvariant() : "FRA";

            var (piece, champPiece, erreurPiece) = LirePiece(S(EtapePersonne, ChampPiece), S(EtapePersonne, ChampPieceDate), S(EtapePersonne, ChampPieceNumero), Date, jour);
            if (erreurPiece is not null) Rouge(EtapePersonne, champPiece!, erreurPiece);

            // 4. L'établissement principal (ETB_PCPEC) : son adresse, complète ou vide (le domicile) ; le NIC ; le début ; l'activité (2RPAC_PP).
            var adresseEtab = new[] { ChampVoie, ChampCodePostal, ChampCommune }.Select(c => S(EtapeEtablissement, c)).ToArray();
            var auDomicile = adresseEtab.All(v => v.Length == 0) && S(EtapeEtablissement, ChampNumeroVoie).Length == 0 && S(EtapeEtablissement, ChampTypeVoie).Length == 0
                             && S(EtapeEtablissement, ChampComplement).Length == 0;
            if (!auDomicile)
            {
                foreach (var champ in new[] { ChampVoie, ChampCodePostal, ChampCommune }.Where(c => S(EtapeEtablissement, c).Length == 0))
                    Rouge(EtapeEtablissement, champ, $"« {EtapeEtablissement} › {champ} » est obligatoire quand l'établissement n'est pas au domicile (videz son adresse pour l'y mettre).");
                if (adresseEtab[1].Length > 0 && !CodePostalFrancais(adresseEtab[1]))
                    Rouge(EtapeEtablissement, ChampCodePostal, $"Le code postal « {adresseEtab[1]} » doit compter cinq chiffres.");
            }
            var nic = NulSiVide(S(EtapeEtablissement, ChampNic));
            if (nic is not null && !(nic.Length == 5 && nic.All(char.IsAsciiDigit)))
                Rouge(EtapeEtablissement, ChampNic, $"Le NIC « {nic} » compte cinq chiffres (le SIRET moins le SIREN).");
            var debut = LireDate(EtapeEtablissement, ChampDebut, true);
            // La date d'effet de la formalité, son évènement et sa mention : à part du début de l'établissement (230 des 3 752 A1_C et 39 des 419 IAC validées
            // depuis 2025, tirage du lot 23 du plan-9ec7f16d) -- une activité civile commencée bien avant l'immatriculation. L'annonce garde le début.
            var effetSaisi = LireDate(EtapeEtablissement, ChampEffet, false);
            if (effetSaisi is not null && transfert) Rouge(EtapeEtablissement, ChampEffet, $"Un transfert a sa date d'effet à l'étape « {EtapeTransfert} » : videz celle-ci.");
            var dateEffet = effetSaisi ?? debut;
            var (debutActivite, effetDossier) = AgentCommercial ? (LireDate(EtapeActivite, ChampDebutActivite, false), LireDate(EtapeDossier, ChampEffetDossier, false)) : (null, null);
            var debutDeclaree = AgentCommercial ? LireDate(EtapeActivite, ChampDebutDeclaree, false) : null;
            var activiteEtab = AgentCommercial ? NulSiVide(S(EtapeActivite, ChampActiviteEtablissement)) : null;
            var activite = Requis(EtapeActivite, ChampActivite);
            var naf = NulSiVide(S(EtapeActivite, ChampNaf).ToUpperInvariant());
            if (await EtablissementsRcs.NafInconnuAsync(geste, naf, ct) is { } nafInconnu) Rouge(EtapeActivite, ChampNaf, nafInconnu);
            var statutLocal = CodeDeListe(S(EtapeEtablissement, ChampStatutLocal), CodesStatutLocal, "un statut du local", out var refusStatut);
            if (refusStatut is not null) Rouge(EtapeEtablissement, ChampStatutLocal, refusStatut);
            var observations = await LireObservationsAsync(geste, EtapeActivite, S(EtapeActivite, ChampObservations), erreurs, ct);
            var (domiciliataire, sirenDomiciliataire) = LireDomiciliataire(statutLocal, S(EtapeEtablissement, ChampDomiciliataire), S(EtapeEtablissement, ChampSirenDomiciliataire), out var refusDomiciliataire);
            if (refusDomiciliataire is { } rd) Rouge(EtapeEtablissement, rd.Champ, rd.Message);
            var domiciliation = LireDate(EtapeEtablissement, ChampDateDomiciliation, false);
            if (domiciliation is not null && statutLocal != "D") Rouge(EtapeEtablissement, ChampDateDomiciliation, SansContrat);
            // LE DEPOT DE L'ATTESTATION DU CONJOINT (ACONJ : 365 des 3 787 A1_C et 15 des 429 IAC de RIG_DEV depuis 2025 ; 7008791) : un dépôt D payant (52).
            var attestation = LireDate(EtapePersonne, ChampAttestation, false);
            if (attestation > jour) Rouge(EtapePersonne, ChampAttestation, "La date de l'attestation doit être antérieure ou égale à la date du jour.");
            var nature = CodeDeListe(S(EtapeActivite, ChampNature), CodesNature, "une nature d'activité", out var refusNature);
            if (refusNature is not null) Rouge(EtapeActivite, ChampNature, refusNature);

            // L'ancien établissement au registre : son devenir, son début (créé, exploitation directe : 45 des 46 qui l'ont), ses noms, l'occupation de son local.
            Dictionary<string, object?> LireAncienEtablissement(string greffe)
            {
                var devenir = S(EtapeTransfert, ChampAncienEtabDevenir);
                var code = devenir.Length == 0 ? "F" : EcrivainModificationRcs.DevenirsSiege.FirstOrDefault(x => string.Equals(x.Libelle, devenir, StringComparison.OrdinalIgnoreCase)).Code;
                if (code is null) Rouge(EtapeTransfert, ChampAncienEtabDevenir, $"« {devenir} » n'est pas un devenir : {string.Join(", ", EcrivainModificationRcs.DevenirsSiege.Select(x => $"« {x.Libelle} »"))}.");
                var precision = S(EtapeTransfert, ChampAncienEtabPrecision);
                if (precision.Length > 0 && devenir.Length > 0 && code != "A") Rouge(EtapeTransfert, ChampAncienEtabPrecision, "La précision du devenir ne se donne que pour « Autre ».");
                if (precision.Length > 0) code = "A";
                var finSalaries = LireDate(EtapeTransfert, ChampAncienEtabFinSalaries, false);
                var ancienDebut = LireDate(EtapeTransfert, ChampAncienEtabDebut, false);
                if (ancienDebut > jour) Rouge(EtapeTransfert, ChampAncienEtabDebut, "Le début d'activité de l'ancien établissement doit être antérieur ou égal à la date du jour.");
                var statut = CodeDeListe(S(EtapeTransfert, ChampAncienEtabStatut), CodesStatutLocal, "un statut du local", out var refus);
                if (refus is not null) Rouge(EtapeTransfert, ChampAncienEtabStatut, refus);
                var (nomDom, sirenDom) = LireDomiciliataire(statut, S(EtapeTransfert, ChampAncienEtabDomiciliataire), S(EtapeTransfert, ChampAncienEtabSirenDomiciliataire), out var refusDom);
                if (refusDom is { } r) Rouge(EtapeTransfert, r.Champ == ChampDomiciliataire ? ChampAncienEtabDomiciliataire : ChampAncienEtabSirenDomiciliataire, r.Message);
                var contrat = LireDate(EtapeTransfert, ChampAncienEtabDomiciliation, false);
                if (contrat is not null && statut != "D") Rouge(EtapeTransfert, ChampAncienEtabDomiciliation, SansContrat);
                return new()
                {
                    ["Destination"] = code, ["AutreDestination"] = NulSiVide(precision), ["DateFinEmploi"] = finSalaries, ["DateDebut"] = ancienDebut, ["AvecSalarie"] = Coche(S(EtapeTransfert, ChampAncienEtabSalaries)), ["OrigineFonds"] = ancienDebut is null ? null : "C", ["ModeExploitation"] = ancienDebut is null ? null : "D",
                    ["NomCommercial"] = NulSiVide(S(EtapeTransfert, ChampAncienEtabNom)), ["Enseigne"] = NulSiVide(S(EtapeTransfert, ChampAncienEtabEnseigne)), ["StatutLocal"] = statut,
                    ["Domiciliataire"] = nomDom, ["SirenDomiciliataire"] = sirenDom, ["GreffeDomiciliataire"] = nomDom is null ? null : greffe, ["DateDomiciliation"] = contrat,
                };
            }

            // 4 bis. Le transfert (A1_T) : le greffe d'origine, la première immatriculation, la date d'effet, l'ancien établissement, la notification.
            DateTime? immatOrigine = null, effet = null;
            string greffeOrigine = "", voieAncien = "", cpAncien = "", communeAncien = "";
            string? notification = null;
            var ancienNic = NulSiVide(S(EtapeTransfert, ChampAncienEtabNic));
            var ancien = new Dictionary<string, object?>();
            var ancienneNature = transfert ? CodeDeListe(S(EtapeTransfert, ChampAncienEtabNature), CodesNature, "une nature d'activité", out refusNature) : null;
            if (transfert && refusNature is not null) Rouge(EtapeTransfert, ChampAncienEtabNature, refusNature);
            if (transfert && S(EtapeTransfert, ChampAncienEtabActivite).Length == 0 && (ancienneNature is not null || Coche(S(EtapeTransfert, ChampAncienEtabAmbulante))))
                Rouge(EtapeTransfert, ChampAncienEtabActivite, "Décrivez l'activité de l'ancien établissement, ou videz sa nature et sa case « ambulante ».");
            if (transfert)
            {
                if (ancienNic is not null && !(ancienNic.Length == 5 && ancienNic.All(char.IsAsciiDigit)))
                    Rouge(EtapeTransfert, ChampAncienEtabNic, $"Le NIC « {ancienNic} » compte cinq chiffres (le SIRET moins le SIREN).");
                greffeOrigine = Requis(EtapeTransfert, ChampGreffeOrigine);
                if (greffeOrigine.Length > 0 && !(greffeOrigine.Length == 4 && greffeOrigine.All(char.IsAsciiDigit)))
                    Rouge(EtapeTransfert, ChampGreffeOrigine, $"Le code greffe « {greffeOrigine} » doit compter quatre chiffres.");
                else if (await EtablissementsRcs.GreffeInconnuAsync(geste, greffeOrigine, ct) is { } greffeInconnu) Rouge(EtapeTransfert, ChampGreffeOrigine, greffeInconnu);
                immatOrigine = LireDate(EtapeTransfert, ChampImmatOrigine, true);
                if (immatOrigine > jour) Rouge(EtapeTransfert, ChampImmatOrigine, "La date d'immatriculation hors ressort doit être antérieure ou égale à la date du jour.");
                effet = LireDate(EtapeTransfert, ChampEffetTransfert, true);
                if (effet > jour) Rouge(EtapeTransfert, ChampEffetTransfert, "La date d'effet du transfert doit être antérieure ou égale à la date du jour.");
                voieAncien = Requis(EtapeTransfert, ChampAncienEtabVoie);
                cpAncien = Requis(EtapeTransfert, ChampAncienEtabCp);
                if (cpAncien.Length > 0 && !CodePostalFrancais(cpAncien))
                    Rouge(EtapeTransfert, ChampAncienEtabCp, $"Le code postal « {cpAncien} » doit compter cinq chiffres.");
                communeAncien = Requis(EtapeTransfert, ChampAncienEtabCommune);
                ancien = LireAncienEtablissement(greffe: await BodaccV2.CodeGreffeAsync(geste, ct));
                if (S(EtapeTransfert, ChampNotification) is { Length: > 0 } saisieNotification)
                {
                    notification = saisieNotification.Split(' ', 2)[0];
                    if (!TypesNotificationPp.Contains(notification, StringComparer.Ordinal))
                        Rouge(EtapeTransfert, ChampNotification, $"« {saisieNotification} » n'est pas un type de notification d'un transfert de commerçant : choisissez PTS, PTM, PTP ou NGR.");
                }
            }
            else if (!AgentCommercial)
                foreach (var champ in ChampsTransfertPp.Where(c => Saisi(geste, EtapeTransfert, c).Length > 0))
                    Rouge(EtapeTransfert, champ, $"Ce champ ne sert qu'à une immatriculation par transfert (A1_T) : cochez « {ChampTransfertPp} », ou videz-le.");

            // 5. Le client à facturer (1CLIENTN, obligatoire).
            if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
                erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                    "Le client à facturer est obligatoire : une immatriculation se rattache au client choisi à l'étape « Sélection du client » de RIG v2 (son abrégé)."));
            var fonds = AgentCommercial ? null : await LireFondsAsync(geste, transfert: false, erreurs, ct);
            if (natureFonds is not null && (transfert || eirl)) Rouge(EtapeFonds, ChampOrigineFonds, "RIG v2 ne reprend un fonds ni dans le transfert d'un commerçant, ni pour une EIRL.");
            else if (demande is not null && fonds is null && natureFonds is not null && erreurs.Count == 0) Rouge(EtapeFonds, ChampOrigineFonds, $"La demande {demande.Numero} ({demande.Code}) reprend un fonds : choisissez son origine.");
            else if (demande is not null && fonds is not null && demande.Code != formalite.Code) Rouge(EtapeFonds, ChampOrigineFonds, $"La demande {demande.Numero} est une {demande.Code} : cette origine est celle d'une {formalite.Code}.");
            foreach (var etapeVoie in new[] { EtapeEtablissement })
                if (await PersonnesRcs.TypeVoieInconnuAsync(geste, S(etapeVoie, ChampTypeVoie), ct) is { } typeInconnu) Rouge(etapeVoie, ChampTypeVoie, typeInconnu);
            if (await PersonnesRcs.PaysInconnuAsync(geste, S(EtapePersonne, ChampPays), ct) is { } paysInconnu) Rouge(EtapePersonne, ChampPays, paysInconnu);
            if (await PersonnesRcs.NationaliteInconnueAsync(geste, S(EtapePersonne, ChampNationalite), ct) is { } natInconnue) Rouge(EtapePersonne, ChampNationalite, natInconnue);
            if (erreurs.Count > 0) return (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Propositions = Propositions() };

            // 6. L'annonce BODACC de l'évènement, en personne physique (A0010, catégorie CPP), avant toute écriture.
            var evenement = AgentCommercial ? EvenementAgent : transfert ? EvenementTransfertPp : eirl ? EvenementEirl
                          : motif == MotifReprise ? EvenementReprisePp : EvenementCreationPp;
            var evenementFonds = fonds is null ? default : EvenementFonds(fonds.Nature, false, physique: true, motif == MotifReprise);
            if (fonds is not null) evenement = evenementFonds.Code;
            // Un agent commercial (429 sur 429) et une EIRL n'ont pas d'annonce : leur évènement n'a aucun type BODACC (CODE_EVENEMENT_RCS).
            BodaccV2.Annonce? annonce = null;
            if (!AgentCommercial && !eirl)
            {
                (annonce, var refusBodacc) = await BodaccV2.EvenementAsync(geste, evenement, ct, personnePhysique: true);
                if (annonce is null) return IssueGeste.Refuser(refusBodacc!);
            }
            foreach (var (cle, valeur) in Propositions())
                if (cle.Split(" › ", 2) is [var section, var libelle]) geste.Proposer(section, libelle, valeur);

            // La facture (RCSIMPPP), tarifée à la date d'arrivée, avant toute écriture : le titre RCIPP, la création 21-41 hors micro-entreprise,
            // les frais des réclamations. Un micro-entrepreneur sans réclamation n'a pas de facture (ULT_ART_MICROE.cs : processus non facturable),
            // sauf les articles que l'agent saisit lui-même ; son client est contrôlé.
            var designation = $"{nom} {prenoms.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]}";
            var entite = new DepotsRcsV2.EntiteRcs(true, 0, "", formalite.TypeRcs, false, true, designation, null);
            // fix-ok: cause mesurée (lot 3 du plan-9ec7f16d, 22/12/2026) -- le commentaire portait le patronyme ; RIG v2 y met le nom d'USAGE (377 des 379
            // factures d'une personne dont les deux diffèrent).
            var commentaire = CommentaireFacture(nomUsage ?? nom);
            List<FacturationV2.ArticleDemande> articles;
            if (AgentCommercial)
                // RCSIAC1 (ADD_ART 221, ADD_N_ART 223, ADD_ART 803) : 21-61, cinq extraits 21-63, l'affranchissement ; micro-entrepreneur compris
                // (ULT_ART_MICROE.cs:22 ne vise que les dossiers A1 et A2). Facture 26-019162 : 23,21 EUR.
                articles = [new("21-RCIAC", 1, commentaire), new("21-61", 1), new("21-63", 5), new("803", 1)];
            else if (eirl)
                articles = [new("21-I1", 1, commentaire), new("21-78", 1)];
            else
            {
                articles = [new("21-RCIPP", 1, commentaire)];
                if (!micro) articles.Add(new FacturationV2.ArticleDemande(transfert || fonds is not null ? "21-39" : "21-41", 1));
                if (fonds is not null) articles.Add(new FacturationV2.ArticleDemande("21-55", 1));
                if (!micro && notification is { } typeNotification)
                    articles.AddRange(ArticlesNotification(typeNotification, greffeOrigine, Coche(S(EtapeTransfert, ChampChequeGreffe)))
                        .Select(code => new FacturationV2.ArticleDemande(code, 1)));
                if (annonce is not null && CodeArticleBodacc(annonce.Tarif) is { Length: > 0 } taxe) articles.Add(new FacturationV2.ArticleDemande(taxe, 1) { TauxGarde = true });
            }
            if (attestation is not null)
            {
                // Le dépôt d'actes (52) suit l'immatriculation, avant la taxe BODACC et les réclamations (130 factures « RCIPP,52 »).
                var rang = articles.FindIndex(a => a.Code is "832" or "834" or "803" /* un agent commercial : 8 IAC sur 8 */);
                articles.Insert(rang < 0 ? articles.Count : rang, new FacturationV2.ArticleDemande("21-52", 1));
            }
            var reclamee = demande?.Etat == "N" && evenementEnAttente is not null;
            if (reclamee) articles.AddRange(FraisReclamations(await NombreReclamationsAsync(geste, evenementEnAttente!.Value, ct)));
            if (eirl && demande?.Inpi == true) articles.Add(new FacturationV2.ArticleDemande("801", 1));
            var facturable = AgentCommercial || eirl || transfert || fonds is not null || !micro || reclamee || attestation is not null || Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0;
            FacturationV2.Preparation? facturation = null;
            if (facturable)
            {
                var (preparee, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, formalite.Code, articles, arrivee!.Value, demande?.Inpi ?? false, ct);
                if (preparee is null) return refusFacturation!;
                facturation = preparee;
            }
            else
            {
                var (client, _, refusClient) = await FacturationV2.ClientsAsync(geste, entite, formalite.Code, ct);
                if (client is null) return refusClient!;
            }
            if (!transfert && !eirl) await Fnig.ConsultationFnig.SignalerAsync(geste, [new(civilite, nom, prenoms, naissance, lieu, pays)], ct);

            // ------------------------------------------------ LES ECRITURES (9RMJ01)
            var demandeNeuve = demande is null;
            if (demande is null)
            {
                var (creee, refusCreation) = await CreerDemandeAsync(geste, formalite.Code, "A", ct);
                if (creee is null) return IssueGeste.Refuser(refusCreation!);
                demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false, Code: formalite.Code);
            }
            var (numArrivee, r1) = demande.IdAction is { } actionArrivee ? (await NumeroArriveeAsync(geste, actionArrivee, ct), null)
                                                                         : await NumeroAsync(geste, "RA1", arrivee!.Value.Year, ct);
            if (numArrivee is null) return IssueGeste.Refuser(r1 ?? $"L'action du registre {demande.IdAction} de la demande {demande.Numero} est introuvable.");
            var (gestion, r2) = await NumeroAsync(geste, formalite.SerieGestion, immat!.Value.Year, ct);
            if (gestion is null) return IssueGeste.Refuser(r2!);
            var (chrono, r3) = await NumeroAsync(geste, formalite.SerieChrono, jour.Year, ct);
            if (chrono is null) return IssueGeste.Refuser(r3!);
            string? numDepot = null;
            if (attestation is not null)
            {
                (numDepot, var rDepot) = await NumeroAsync(geste, AgentCommercial ? "RD3" : eirl ? "RD4" : "RD2", jour.Year, ct); // DepotsRcsV2.cs:98-101
                if (numDepot is null) return IssueGeste.Refuser(rDepot!);
            }
            // Le casier judiciaire : un commerçant (motif IRC) et un agent commercial (IRAC) ; ni un transfert (70 sur 70 sans), ni une EIRL.
            string? numCasier = null;
            if (!transfert && !eirl)
            {
                (numCasier, var r4) = await NumeroAsync(geste, "RCJN", jour.Year, ct);
                if (numCasier is null) return IssueGeste.Refuser(r4!);
            }

            // Le domicile et l'établissement (le domicile s'il n'a pas d'autre adresse).
            var domicile = await AdresseAsync(geste, "", "", domVoie, "", domCp, domCommune, ct);
            var adresseEtablissement = auDomicile ? domicile
                : await AdresseAsync(geste, S(EtapeEtablissement, ChampNumeroVoie), S(EtapeEtablissement, ChampTypeVoie), adresseEtab[0],
                                     S(EtapeEtablissement, ChampComplement), adresseEtab[1], adresseEtab[2], ct, avant: S(EtapeEtablissement, ChampAvantVoie));
            var premierPrenom = prenoms.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            var idEntreprise = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
            {
                ["IdAdresse"] = adresseEtablissement, ["SirenDeclare"] = siren, ["Civilite"] = civilite, ["Denomination"] = designation, ["Patronyme"] = nom,
                ["Prenom"] = NulSiVide(S(EtapePersonne, ChampPrenomUsage)) ?? premierPrenom, ["DateNaissance"] = naissance, ["FormeJuridique"] = "PP", ["ComplementDenomination"] = nomCommercial,
                ["CodeNaf"] = naf, ["Prenoms"] = prenoms, ["NomUsage"] = nomUsage ?? nom, ["LieuNaissance"] = lieu, ["DepartementNaissance"] = departement, ["PaysNaissance"] = pays,
                ["Nationalite"] = nationalite, ["TypePieceIdentite"] = piece?.Type, ["DatePieceIdentite"] = piece?.Date, ["NumeroPieceIdentite"] = piece?.Numero,
            }, ct);
            var idDossier = await geste.InsererAsync("rcs.Dossier", "Id", new Dictionary<string, object?>
            {
                ["IdIdentite"] = idEntreprise, ["TypeRcs"] = formalite.TypeRcs, ["NumeroGestion"] = gestion, ["Siren"] = siren, ["DateImmatriculation"] = immat,
                ["MotifImmatriculation"] = transfert ? "T" : motif == MotifReprise ? "2" : "1", ["EstSansActivite"] = false, ["ModifieLe"] = jour,
                ["EtatDossier"] = "1", ["DateMajInfogreffe"] = jour, ["DateMajIntergreffe"] = jour,
                ["EstSirenProvisoire"] = false,
                ["EstAccre"] = false, ["EstAutoEntrepreneur"] = micro, ["EstEirl"] = eirl,
                // Un commerçant qui reprend après cessation a été immatriculé avant : RIG v2 laisse la date vide (487 des 509 A1_C de motif 2 depuis 2025), jamais celle du jour.
                // La première immatriculation : celle du greffe d'origine pour un transfert ; un agent commercial n'en porte pas, mais la date où son
                // inscription expire, cinq ans après (429 sur 429 : L. 134-6, R. 134-6 du code de commerce).
                ["DatePremiereImmatriculation"] = AgentCommercial || motif == MotifReprise ? null : immatOrigine ?? immat,
                ["DateEffet"] = effetDossier, ["DateCaducite"] = AgentCommercial ? immat!.Value.AddYears(5) : null, ["EstAutoEntrepreneurRegularise"] = false,
            }, ct);
            // Le nom commercial n'est pas sur l'inscrit (INSPP_NOM_COMMERCIAL NULL pour 7035488 de RIG_DEV, « Livreur flash ») : il est en complément
            // de désignation, sur l'établissement et dans l'annonce.
            await PersonnesRcs.InscrireAsync(geste, "rcs.DossierPhysique", idDossier, new Dictionary<string, object?> { ["IdAdresseDomicile"] = domicile, ["EstCessationDeces"] = false }, ct);

            // Les activités : celle du dossier (le NAF seul) et celle de l'établissement (l'activité déclarée).
            Dictionary<string, object?> Activite(bool deLInscrit) => new()
            {
                ["ActiviteDeclaree"] = !deLInscrit ? activiteEtab ?? activite : AgentCommercial ? activite : null, ["DateDebut"] = deLInscrit ? debutDeclaree : debutActivite, ["NatureActivite"] = deLInscrit ? null : nature, ["CodeNaf"] = naf,
                ["EstAmbulante"] = !deLInscrit && Coche(S(EtapeActivite, ChampAmbulante)), ["EstForaine"] = false, ["EstReglementee"] = false,
                ["EstPermanente"] = false, ["EstSaisonniere"] = false,
            };
            // Un transfert et une EIRL n'ont que l'activité de l'établissement (70 A1_T sur 70) ; celle d'un agent commercial porte son texte (429 sur 429).
            // L'activité du dossier d'un commerçant ne porte que son code NAF : sans lui, RIG v2 ne l'écrit pas (3 191 A1_C avec un NAF, toutes l'ont ; 339 des 341 sans NAF ne l'ont pas ; 2025-2026, lot 34).
            if (!transfert && !eirl && (AgentCommercial || !string.IsNullOrEmpty(naf))) await EtablissementsRcs.AjouterActiviteAsync(geste, idDossier, null, Activite(deLInscrit: true), ct);

            // L'action A1_C (sans dépôt), son inscription I, son évènement et sa mention.
            var idInscription = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.InscriptionRegistre", ct),
                new Dictionary<string, object?>
                {
                    ["NumeroChrono"] = chrono, ["TypeInscription"] = "I", ["DateFormalite"] = geste.Maintenant, ["EstEnvoyeeInpi"] = true,
                    ["EtatInpi"] = "0",
                }), ct);
            int idAction;
            if (demande.IdAction is { } actionExistante)
            {
                idAction = actionExistante;
                await geste.EcrireAsync("""
                    UPDATE rcs.Action SET IdDossier = @dossier, IdInscriptionRegistre = @inscription, EtatAction = COALESCE(NULLIF(EtatAction, ''), '1') WHERE Id = @id
                    """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@inscription", idInscription), new SqlParameter("@id", idAction));
            }
            else
                idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = idDossier, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee, ["DateArrivee"] = arrivee!.Value,
                    ["CodeProcessus"] = formalite.Code, ["EtatAction"] = "1", 
                }, ct);
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idAction, ["Ordre"] = (short)1, ["TypeEvenement"] = evenement, ["DateEffet"] = effet ?? dateEffet,
                ["EstObjetDepot"] = !AgentCommercial,
                ["Texte"] = fonds is not null ? $"{evenementFonds.Texte} du {dateEffet:dd/MM/yyyy}" : evenement switch
                {
                    EvenementReprisePp => $"Reprise de l'activité non salariée du {dateEffet:dd/MM/yyyy}",
                    EvenementTransfertPp => $"Immatriculation principale d'une personne physique suite à transfert du {effet:dd/MM/yyyy}",
                    EvenementEirl => $"Immatriculation d'une EIRL du {dateEffet:dd/MM/yyyy}",
                    EvenementAgent => $"Immatriculation d'un agent commercial du {dateEffet:dd/MM/yyyy}",
                    _ => $"Immatriculation d'une personne physique (création) du {dateEffet:dd/MM/yyyy}",
                },
            }, ct);
            if (attestation is { } dateAttestation)
            {
                var idDepot = await InsererAsync(geste, "rcs.Depot", "Id", new Dictionary<string, object?>
                {
                    ["NumeroDepot"] = numDepot, ["DateDepot"] = jour, ["CategorieDepot"] = AgentCommercial ? "F" : eirl ? "E" : "D", ["EstSaisieSimplifiee"] = true,
                    ["EstEnvoyeInpi"] = demande.Inpi, ["EstGratuit"] = Coche(S(EtapePersonne, ChampGratuitInpi)), 
                    
                }, ct);
                await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
                {
                    ["IdDepot"] = idDepot, ["Ordre"] = 1, ["TypeActe"] = "ACONJ", ["Nombre"] = "1", ["DateActe"] = dateAttestation,
                    ["NatureActe"] = "ACONJ", ["FormePiece"] = "ORI", ["EstCommandable"] = true, ["Description"] = TexteAttestation + dateAttestation.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                }, ct);
                await geste.EcrireAsync("UPDATE rcs.Action SET IdDepot = @depot WHERE Id = @id", ct, new SqlParameter("@depot", idDepot), new SqlParameter("@id", idAction));
            }
            if (Coche(S(EtapePersonne, ChampConjoint)))
                await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
                {
                    ["IdAction"] = idAction, ["Ordre"] = (short)2, ["TypeEvenement"] = "ACONJ", ["DateEffet"] = effet ?? dateEffet,
                    ["EstObjetDepot"] = true, ["Texte"] = $"Information donnée au conjoint commun en biens du {effet ?? dateEffet:dd/MM/yyyy}",
                }, ct);
            var adresseMention = await AdresseSurUneLigneAsync(geste, adresseEtablissement, ct);
            await EcrireMentionAsync(geste, idDossier, idAction, evenement, 1, transfert, chrono, jour, new Dictionary<string, string>
            {
                ["[ADR_PRI]"] = adresseMention, ["[ADRESSES_AC]"] = $"Adresse professionnelle : {adresseMention}", ["[ADR_ETAB_TRAN]"] = adresseMention,
                ["[ADR_ETAB_TRAN_ANC]"] = string.Join(" ", new[] { voieAncien, S(EtapeTransfert, ChampAncienEtabComplement), cpAncien, communeAncien }.Where(p => p.Length > 0)),
                ["[GREFFE_PRI_TRA]"] = transfert ? await NomGreffeAsync(geste, greffeOrigine, ct) : "", ["[DATE_EFFET]"] = DateMention(effet ?? dateEffet),
            }, transfert ? NulSiVide(S(EtapeTransfert, ChampTexteTransfert)) : null, ct);
            foreach (var (o, n) in observations.Select((o, n) => (o, n + 2)))
                await EcrireMentionAsync(geste, idDossier, idAction, o.Code, n, o.Diffusee, chrono, jour, null, o.Texte, ct);

            var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);

            // L'ancien établissement d'un transfert (AEPP 523342 de RIG_DEV) : au greffe d'origine, clos par l'action, rang 100001.
            if (transfert)
            {
                var idAncien = await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>(ancien)
                {
                    ["IdDossier"] = idDossier, ["IdAdresse"] = await AdresseAsync(geste, "", "", voieAncien, S(EtapeTransfert, ChampAncienEtabComplement), cpAncien, communeAncien, ct),
                    ["IdActionFermeture"] = idAction, ["Ordre"] = 100001, ["TypeAdresse"] = "AEPP", ["EstActiviteIdentique"] = false,
                    ["DateFin"] = geste.Maintenant, ["EstAdresseIdentique"] = false, ["EstCommercial"] = true,
                    ["EstSupprime"] = true, ["CodeGreffe"] = greffeOrigine, ["Etat"] = "T",
                    ["Categorie"] = "EP", ["Nic"] = ancienNic, ["CesseActivite"] = greffeOrigine != greffe && ancien["Destination"] is not "SEC", // un ancien dossier de ce greffe, ou un établissement gardé : 0 (8 sur 8).
                }, ct);
                if (NulSiVide(S(EtapeTransfert, ChampAncienEtabActivite)) is { } ancienneActivite)
                    await EtablissementsRcs.AjouterActiviteAsync(geste, idDossier, idAncien, new Dictionary<string, object?>
                    {
                        ["ActiviteDeclaree"] = ancienneActivite, ["NatureActivite"] = ancienneNature, ["EstAmbulante"] = Coche(S(EtapeTransfert, ChampAncienEtabAmbulante)),
                        ["EstForaine"] = false, ["EstReglementee"] = false, ["EstPermanente"] = false, ["EstSaisonniere"] = false,
                    }, ct);
            }

            // L'établissement principal EPP (rang 1, création, exploitation directe, catégorie EP, état CFE O) ; le NIC saisi ou repris, sans valeur d'office.
            var idEtablissement = await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdAdresse"] = adresseEtablissement, ["IdActionOuverture"] = idAction, ["Ordre"] = 1,
                ["TypeAdresse"] = AgentCommercial ? "APA" : "EPP", ["EstActiviteIdentique"] = AgentCommercial && activiteEtab is null, ["AvecSalarie"] = Coche(S(EtapeEtablissement, ChampSalaries)), ["Nic"] = nic, ["StatutLocal"] = statutLocal,
                ["Domiciliataire"] = domiciliataire, ["SirenDomiciliataire"] = sirenDomiciliataire, ["GreffeDomiciliataire"] = domiciliataire is null ? null : greffe, ["DateDomiciliation"] = domiciliation, ["EstAdresseIdentique"] = false,
                ["EstCommercial"] = !AgentCommercial, ["EstSupprime"] = false, ["CodeGreffe"] = greffe, ["Etat"] = transfert ? null : "O",
                ["Categorie"] = "EP", ["DateDebut"] = debut,
                // Un agent commercial n'a pas de mode d'exploitation (419 sur 419) ; son fonds est « créé » si la saisie le dit (239 sur 419).
                ["OrigineFonds"] = fonds is not null ? fonds.Origine : !AgentCommercial || Coche(S(EtapeEtablissement, ChampFondsCree)) ? "C" : null, ["ModeExploitation"] = AgentCommercial ? null : fonds is { Location: true } ? "LG" : "D", ["Enseigne"] = NulSiVide(S(EtapeEtablissement, ChampEnseigne)),
                ["NomCommercial"] = nomCommercial, ["EstAmbulant"] = !AgentCommercial && Coche(S(EtapeEtablissement, ChampCommercantAmbulant)),
            }, ct);
            await EtablissementsRcs.AjouterActiviteAsync(geste, idDossier, idEtablissement, Activite(deLInscrit: false), ct);
            var adresseAncien = fonds is null ? null : await EcrireFondsAsync(geste, fonds, idDossier, idEtablissement, ct);

            // Le casier judiciaire du commerçant (RCJU : état 1 « à envoyer », motif IRC, comme la demande 7028686 de RIG_DEV).
            if (numCasier is not null)
                await CasiersRcs.CreerAsync(geste, await CasiersRcs.DeLInscritAsync(geste, idDossier, ct), new Dictionary<string, object?>
                {
                    ["IdAction"] = idAction, ["Ordre"] = (short)1, ["Sexe"] = civilite == "MR" ? "M" : "F", ["Patronyme"] = nom,
                    ["Prenoms"] = prenoms, ["NomUsage"] = nomUsage ?? nom, ["DateNaissance"] = naissance,
                    ["LieuNaissance"] = lieu, ["DepartementNaissance"] = departement, ["PaysNaissance"] = pays,
                    ["NomPere"] = NomDuPere(S(EtapePersonne, ChampPereNom).ToUpperInvariant(), nom), ["PrenomsPere"] = NulSiVide(S(EtapePersonne, ChampPerePrenoms)), ["NomMere"] = NulSiVide(S(EtapePersonne, ChampMereNom)),
                    ["PrenomsMere"] = NulSiVide(S(EtapePersonne, ChampMerePrenoms)), ["Etat"] = "1", ["Nationalite"] = nationalite,
                    ["Numero"] = numCasier, ["CreeLe"] = geste.Maintenant, ["Registre"] = AgentCommercial ? "IRAC" : "IRC",
                }, ct);

            // La demande validée (« F26/009935- » : le chronologique, sans dépôt), avec son affaire ; son arrivée, sa catégorie et son rapport général.
            var idAffaire = await AffaireAsync(geste, demande, ct);
            await ModifieeAsync(geste, demande.Id, ct);
            await geste.EcrireAsync($"""
                UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, NumeroIndicatif = @gestion, Numeros = LEFT(@numeros, 128), ValideeLe = @maintenant,
                    Nom = CASE WHEN NULLIF(LTRIM(RTRIM(Nom)), '') IS NULL THEN LEFT(@nom, 255) ELSE Nom END WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}{DemandesRcs.Lier("IdAction", "@action", "@id")}
                """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@action", idAction), new SqlParameter("@gestion", gestion),
                new SqlParameter("@numeros", $"{chrono}-{numDepot}"), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", designation),
                new SqlParameter("@id", demande.Id));
            var refusRapport = await RapportAsync(geste, demande.Id, demandeNeuve, "V", formalite.Code, ct);
            if (refusRapport is not null) return IssueGeste.Refuser(refusRapport);
            if (evenementEnAttente is { } evenementRepondu)
                await ReclamationRefusV2.ReceptionAsync(geste, evenementRepondu, reception!.Value, survenus: true, ct);

            // La facture (RCSIMPPP puis 9VALCLI), les éditions « lot un », l'annonce BODACC A0010.
            FacturationV2.Facturation? facture = null;
            int? idClientCree = null;
            if (facturation is not null)
            {
                var (ecrite, cree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), ct);
                if (ecrite is null) return IssueGeste.Refuser(refusFacture!);
                (facture, idClientCree) = (ecrite, cree);
                if (reclamee) await FraisReclamationAsync(geste, evenementEnAttente!.Value, ecrite.Articles, ct);
            }
            var editions = new List<string>();
            foreach (var (code, ordre, nombre, sceau, bac, sans, libelle) in new (string, short, short, string, string, string, string)[]
                     {
                         ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                         ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                         // Rang et exemplaires : 4 pour une création et une EIRL, 3 pour un transfert, 5 pour un agent commercial (quatre exemplaires,
                         // micro-entrepreneur compris : 426 sur 426).
                         ("KBISXML_1_PDF", (short)(AgentCommercial ? 5 : transfert ? 3 : 4), (short)(micro && !AgentCommercial && !eirl ? 1 : 4), "sceau-et-signature", "SB",
                          SansKbis, AgentCommercial ? "extrait d'immatriculation" : "extrait Kbis"),
                         ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
                     })
                if (!Coche(Saisi(geste, EditionsRcsV2.Etape, sans)) && (code != "FACT_3_IMP" || facture is not null) && (code != "CDAS_1_IMP" || numDepot is not null))
                {
                    await LignesEditionV2.AjouterAsync(geste, demande.Id, code, ordre, null, sceau, ct, nombre, bac, rectoVerso: true, differe: true);
                    editions.Add(libelle);
                }
            if (!Coche(Saisi(geste, EditionsRcsV2.Etape, SansKbis)) && await KbisAncienExploitantAsync(geste, fonds, demande.Id, greffe, ct) is { } kbisAncien) editions.Add(kbisAncien);
            // La notification au greffe d'origine d'un transfert : tout de suite, sur une face (règle NOTIF_IG, 60 A1_T).
            // Aucune pour un ancien dossier de ce même greffe (3801, 8 A1_T sur 8).
            if (transfert && greffeOrigine != greffe)
            {
                var idLigne = await LignesEditionV2.AjouterAsync(geste, demande.Id, EditionNotification, 6, null, "sceau-et-signature", ct, 1, "NORMAL", rectoVerso: false, differe: false);
                await NotificationGreffeAsync(geste, idLigne, ct);
                editions.Add("notification au greffe d'origine");
            }
            // Le Kbis XML regenere sans Kbis edite, si la saisie du moteur porte l'ULT 3MAJKBIS (MessagesBatchV2.KbisApresValidationAsync, lot 51).
            var (kbis, refusKbis) = await MessagesBatchV2.KbisApresValidationAsync(geste, demande.Id, demande.Numero, idDossier, ct);
            if (refusKbis is not null) return IssueGeste.Refuser(refusKbis);
            if (kbis is not null) editions.Add(KbisXmlDemande);
            // Un transfert publie son descriptif, sans activité ni début (annonce 743713 de RIG_DEV).
            BodaccV2.Annonce? annonceEcrite = null;
            int? idAnnonce = null;
            if (annonce is not null)
            {
                annonceEcrite = annonce with
                {
                    Etat = BodaccV2.AEnvoyer, StatutRcs = "A", Denomination = null, Forme = null, Sigle = null, AdresseSiege = null, CodeGreffe = greffe,
                };
                var annonceFonds = fonds is null ? default : await AnnonceFondsAsync(geste, fonds, false, adresseEtablissement, adresseAncien, domicile, ct);
                idAnnonce = await BodaccV2.EcrireImmatriculationAsync(geste, annonceEcrite, idAction,
                    new BodaccV2.Immatriculation(null, null, false, transfert ? null : activite, transfert ? null : debut, []), ct,
                    fonds is not null ? annonceFonds.Texte : transfert ? DescriptifTransfertPp : null, // L'annonce d'un transfert ne nomme pas le nom commercial (26 des 27 A1_T qui en ont un, depuis le 01/09/2025) ; celle d'une création, si (1 111 sur 1 111).
                    new BodaccV2.Commercant(nom, prenoms, nomUsage ?? nom, transfert ? null : nomCommercial, adresseEtablissement), annonceFonds.Fonds);
            }

            var message = $"Immatriculation enregistrée dans la base du greffe : dossier {FormeLigne.NumeroGestion(gestion)} de {designation} " +
                          $"(SIREN {FormeLigne.Siren(siren)}), demande {demande.Numero} validée, arrivée {numArrivee}, inscription {chrono}{(numDepot is null ? "" : $", dépôt {numDepot}")}, " +
                          $"évènement {evenement}{(numCasier is null ? "" : $", casier judiciaire à interroger : {numCasier}")} ; " +
                          (facture is not null ? facture.Message() : "sans facture (micro-entrepreneur, émoluments non dus)") +
                          $" ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; " +
                          $"{(annonceEcrite is null ? "aucune annonce BODACC" : BodaccV2.Message(annonceEcrite))}. {(AgentCommercial ? ImmatriculationAgentCommercial.NonReprisAgent : NonReprisCommercant)}" +
                          (transfert ? " " + NonReprisTransfertPp : "");
            if (avertissements.Count > 0) message += " Attention : " + string.Join(" ", avertissements);
            return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
            [
                new TraceGeste("dossier", $"le dossier RCS {FormeLigne.NumeroGestion(gestion)}", idDossier.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Gestion = gestion, Siren = siren, Designation = designation, Demande = demande.Numero, Arrivee = numArrivee, Chrono = chrono,
                          Evenement = evenement, MicroEntrepreneur = micro, Casier = numCasier }),
                .. (facture?.Traces(idClientCree) ?? []),
                .. (annonceEcrite is null || idAnnonce is not { } numeroAnnonce ? Array.Empty<TraceGeste>() :
                [
                    new TraceGeste("dossier", $"l'annonce BODACC {annonceEcrite.Type} du dossier {FormeLigne.NumeroGestion(gestion)}", numeroAnnonce.ToString(CultureInfo.InvariantCulture),
                        "a cree", null, new { annonceEcrite.Type, annonceEcrite.Etat, Action = idAction }),
                ]),
            ]);
        }

        /// <summary>
        /// CE QUE LA DEMANDE RECUE PORTE DEJA, clé « Section › Libellé » de l'écran : sa date d'arrivée, et ce que le flux du guichet unique a posé
        /// dans SA saisie du moteur VB6 (UltsAsync) -- relevé dans RIG_DEV le 08/12/2026 sur l'A1_C D2608300073 (7028670, Thomas MORALES, non validée,
        /// lot29b\q-a1c-3.sql) : 1RA1 (ACTION_RCS.DATE_ARRIVEE, DOSSIER_RCS.SIREN, MOTIF_IMMAT, AUTO_ENTREPRENEUR), 2RIPP_S (INSCRIT_PP : CIVILITE,
        /// PATRONYME, PRENOMS_ETAT_CIVIL, NOM_USAGE, NOM_COMMERCIAL, DATE_NAISSANCE, LIEU_NAISSANCE, DEPARTEMENT_NAISS, PAYS, NATIONALITE ; le domicile
        /// ADRESSE_BASE.ID_ADRBS « id@lignes »), ETB_PCPEC (ETABLISSEMENT : DATE_DEBUT, ENSEIGNE, NOM_COMMERCIAL, NIC ; son adresse, laissée vide si
        /// c'est le domicile ; RAEE_1C : l'activité déclarée et son NAF), 2RPAC_PP (ACTIVITE.CODE_NAF). Une demande sans saisie ne rend que sa date.
        /// </summary>
        private async Task<Dictionary<string, string>> ReprisePpAsync(GesteEnCours geste, DemandeRecue demande, CancellationToken ct)
        {
            var reprises = new Dictionary<string, string>();
            void Poser(string etape, string champ, string? valeur) { if (!string.IsNullOrWhiteSpace(valeur)) reprises.TryAdd(GesteEcran.Cle(etape, champ), valeur.Trim()); }
            var ults = await UltsAsync(geste, demande.Id, ct);
            string? V(string etape, string table, string attribut, string? operation = null) =>
                ults.FirstOrDefault(u => u.Etape == etape && u.Occurrence == 1 && u.Table == table && u.Attribut == attribut
                                         && (operation is null || u.Operation == operation))?.Valeur is { } v && v.Trim().Length > 0 ? v.Trim() : null;
            // L'étape d'entrée : 1RA1, ou 1RAC pour un agent commercial (modèle 1077). L'établissement se cherche par son type : un transfert porte l'ancien
            // (AEPP, occurrence 1) avant le nouveau (EPP, occurrence 2) ; un agent commercial, son adresse professionnelle (APA).
            var entree = AgentCommercial ? "1RAC" : "1RA1";
            int Occurrence(string type) =>
                ults.FirstOrDefault(u => u.Etape == "ETB_PCPEC" && u.Table == "ETABLISSEMENT" && u.Attribut == "TYPE_ADRESSE" && u.Valeur.Trim() == type)?.Occurrence ?? 0;
            var rang = Math.Max(1, Occurrence(AgentCommercial ? "APA" : "EPP"));
            string? E(string table, string attribut, string? operation = null, int? occurrence = null) =>
                ults.FirstOrDefault(u => u.Etape == "ETB_PCPEC" && u.Occurrence == (occurrence ?? rang) && u.Table == table && u.Attribut == attribut
                                         && (operation is null || u.Operation == operation))?.Valeur is { } e && e.Trim().Length > 0 ? e.Trim() : null;
            Poser(EtapeDemande, ChampArrivee, JourUlt(V(entree, "ACTION_RCS", "DATE_ARRIVEE")) ?? demande.Creation?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (ults.Count == 0) return reprises;
            Poser(EtapeDossier, ChampSiren, V(entree, "DOSSIER_RCS", "SIREN"));
            if (demande.Code == FormaliteCommercant.Code) Poser(EtapeDossier, ChampMotif, V(entree, "DOSSIER_RCS", "MOTIF_IMMAT") switch { "1" => MotifNouveau, "2" => MotifReprise, _ => null });
            Poser(EtapeDossier, ChampMicro, V(entree, "DOSSIER_RCS", "AUTO_ENTREPRENEUR") is "1" ? "true" : null);
            string? P(string attribut) => V("2RIPP_S", "INSCRIT_PP", attribut);
            Poser(EtapePersonne, ChampCivilite, P("CIVILITE"));
            Poser(EtapePersonne, ChampNom, P("PATRONYME"));
            Poser(EtapePersonne, ChampPrenoms, P("PRENOMS_ETAT_CIVIL"));
            // Le nom d'usage n'est repris que s'il differe du patronyme (RIG v2 y recopie le patronyme : « MORALES », « MORALES »).
            if (P("NOM_USAGE") is { } usage && !string.Equals(usage, P("PATRONYME"), StringComparison.OrdinalIgnoreCase)) Poser(EtapePersonne, ChampNomUsage, usage);
            Poser(EtapePersonne, ChampNaissance, JourUlt(P("DATE_NAISSANCE")));
            Poser(EtapePersonne, ChampLieu, P("LIEU_NAISSANCE"));
            Poser(EtapePersonne, ChampDepartement, P("DEPARTEMENT_NAISS"));
            Poser(EtapePersonne, ChampPays, P("PAYS"));
            Poser(EtapePersonne, ChampNationalite, P("NATIONALITE"));
            Poser(EtapePersonne, ChampPiece, P("TYPE_PIECE_IDENT"));
            Poser(EtapePersonne, ChampPieceDate, JourUlt(P("DATE_PIECE_IDENT")));
            Poser(EtapePersonne, ChampPieceNumero, P("NUM_PIECE_IDENT"));
            if (V("2RIPP_S", "CASIER_JUDICIAIRE", "NOM_PERE") is { } pere && !string.Equals(pere, P("PATRONYME"), StringComparison.OrdinalIgnoreCase)) Poser(EtapePersonne, ChampPereNom, pere);
            Poser(EtapePersonne, ChampPrenomUsage, PrenomAutre(P("PRENOM_USAGE"), P("PRENOMS_ETAT_CIVIL") ?? ""));
            Poser(EtapePersonne, ChampGratuitInpi, V("2RDAS", "DEPOT_RCS", "GRATUIT") is "1" ? "true" : null);
            if (ults.Any(u => u is { Table: "EVENEMENT_RCS", Attribut: "CODE_EVENEMENT_RCS" } && u.Valeur.Trim() == "ACONJ")) Poser(EtapePersonne, ChampConjoint, "true");
            Poser(EtapePersonne, ChampNomCommercial, P("NOM_COMMERCIAL") ?? E("ETABLISSEMENT", "NOM_COMMERCIAL"));
            var adresseDomicile = V("2RIPP_S", "ADRESSE_BASE", "ID_ADRBS");
            if (await AdresseRepriseAsync(geste, adresseDomicile, ct) is { } domicile)
            {
                Poser(EtapePersonne, ChampDomVoie, domicile.EnUnChamp);
                Poser(EtapePersonne, ChampDomCp, domicile.CodePostal);
                Poser(EtapePersonne, ChampDomCommune, domicile.Commune);
            }
            // L'établissement : son adresse s'il n'est pas au domicile (meme identifiant d'adresse : 147818 pour D2608300073, laissée vide).
            var adresseEtab = E("ADRESSE_BASE", "ID_ADRBS");
            static string? Id(string? valeur) => valeur?.Split('@', 2)[0];
            if (adresseEtab is not null && Id(adresseEtab) != Id(adresseDomicile) && await AdresseRepriseAsync(geste, adresseEtab, ct) is { } etab)
            {
                Poser(EtapeEtablissement, ChampAvantVoie, etab.Avant);
                Poser(EtapeEtablissement, ChampNumeroVoie, etab.Numero);
                Poser(EtapeEtablissement, ChampTypeVoie, etab.Type);
                Poser(EtapeEtablissement, ChampVoie, etab.Voie);
                Poser(EtapeEtablissement, ChampComplement, etab.Complement);
                Poser(EtapeEtablissement, ChampCodePostal, etab.CodePostal);
                Poser(EtapeEtablissement, ChampCommune, etab.Commune);
            }
            Poser(EtapeEtablissement, ChampDebut, JourUlt(E("ETABLISSEMENT", "DATE_DEBUT")));
            if (demande.Code != TransfertCommercant.Code && JourUlt(V(entree, "EVENEMENT_RCS", "DATE_EFFET")) is { } effetRecu && effetRecu != reprises.GetValueOrDefault(GesteEcran.Cle(EtapeEtablissement, ChampDebut)))
                Poser(EtapeEtablissement, ChampEffet, effetRecu);
            Poser(EtapeEtablissement, ChampSalaries, E("ETABLISSEMENT", "PRESENCE_SALARIE_OUI") is "1" ? "true" : null);
            Poser(EtapeEtablissement, ChampEnseigne, E("ETABLISSEMENT", "ENSEIGNE"));
            if (AgentCommercial)
            {
                Poser(EtapeEtablissement, ChampFondsCree, E("ETABLISSEMENT", "ORIGINE_FONDS") is "C" ? "true" : null);
                Poser(EtapeDossier, ChampEffetDossier, JourUlt(V(entree, "DOSSIER_RCS", "DATE_EFFET")));
                Poser(EtapeActivite, ChampDebutActivite, JourUlt(E("ACTIVITE", "DATE_DEBUT", "RAEE_1C")));
                if (E("ETABLISSEMENT", "ACTIVITE_IDEM") != "1") Poser(EtapeActivite, ChampActiviteEtablissement, E("ACTIVITE", "ACTIVITE_DECLAREE", "RAEE_1C"));
                Poser(EtapeActivite, ChampActivite, V("2RPAC_3", "ACTIVITE", "ACTIVITE_DECLAREE"));
                Poser(EtapeActivite, ChampDebutDeclaree, JourUlt(V("2RPAC_3", "ACTIVITE", "DATE_DEBUT")));
            }
            Poser(EtapeEtablissement, ChampStatutLocal, E("ETABLISSEMENT", "STATUT_LOCAL"));
            Poser(EtapeEtablissement, ChampDomiciliataire, E("ETABLISSEMENT", "DOMICILIATAIRE"));
            Poser(EtapeEtablissement, ChampDateDomiciliation, JourUlt(E("ETABLISSEMENT", "DATE_DOMICILIATION")));
            Poser(EtapeEtablissement, ChampSirenDomiciliataire, E("ETABLISSEMENT", "SIREN_DOMICI"));
            Poser(EtapeActivite, ChampNature, E("ACTIVITE", "NATURE_ACTIVITES"));
            Poser(EtapeEtablissement, ChampNic, E("ETABLISSEMENT", "NIC"));
            Poser(EtapeActivite, ChampActivite, E("ACTIVITE", "ACTIVITE_DECLAREE", "RAEE_1C") ?? V("2RPAC_3", "ACTIVITE", "ACTIVITE_DECLAREE"));
            Poser(EtapeActivite, ChampNaf, V("2RPAC_PP", "ACTIVITE", "CODE_NAF") ?? V("2RPAC_3", "ACTIVITE", "CODE_NAF") ?? E("ACTIVITE", "CODE_NAF", "RAEE_1C"));
            if (demande.Code == TransfertCommercant.Code && Occurrence("AEPP") is > 0 and var rangAncien)
            {
                Poser(EtapeTransfert, ChampGreffeOrigine, E("ETABLISSEMENT", "CODE_GREFFE", null, rangAncien));
                Poser(EtapeTransfert, ChampAncienEtabNic, E("ETABLISSEMENT", "NIC", null, rangAncien));
                Poser(EtapeTransfert, ChampImmatOrigine, JourUlt(V(entree, "DOSSIER_RCS", "DATE_PREMIERE_IMMATRICULATION")));
                Poser(EtapeTransfert, ChampEffetTransfert, JourUlt(V(entree, "EVENEMENT_RCS", "DATE_EFFET")));
                if (await AdresseRepriseAsync(geste, E("ADRESSE_BASE", "ID_ADRBS", null, rangAncien), ct) is { } ancien)
                {
                    Poser(EtapeTransfert, ChampAncienEtabVoie, ancien.EnUnChamp);
                    Poser(EtapeTransfert, ChampAncienEtabCp, ancien.CodePostal);
                    Poser(EtapeTransfert, ChampAncienEtabCommune, ancien.Commune);
                }
            }
            return reprises;
        }

        /// <summary>Ce qu'un transfert ajoute aux « non repris ».</summary>
        internal const string NonReprisTransfertPp = "Pour un transfert, non repris : la notification XML au greffe d'origine, que le service EDI de RIG v2 envoie.";

        /// <summary>Le commentaire du titre de la facture d'un commerçant (RDOS 0COMFACT de RIG v2) : « PP <NOM D'USAGE> » et une espace -- « PP DOS REIS »
        /// et « PP BERAUD » suivis d'une espace (validations D2608300090 et D2606500902), « PP » et deux espaces au refus D2607900022 (rien de saisi).
        /// La saisie de l'A1_C D2608300073 le prépare de même (RDOS_1C, « #FACTURATION #COMMENTAIRE » = « PP MORALES » et une espace, sans nom
        /// commercial). Le nom commercial n'y est pas : 1 837 des 1 867 factures d'une personne qui en a un ne le portent pas (RIG_DEV depuis 2025).</summary>
        private protected static string CommentaireFacture(string nom) => $"PP {nom.Trim().ToUpperInvariant()} ";
    }
}

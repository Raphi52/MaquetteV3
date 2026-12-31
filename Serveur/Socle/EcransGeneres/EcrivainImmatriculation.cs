using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Immatriculation d'une société » (PROC_IMMAT) : « Valider la formalité » d'une immatriculation principale de société commerciale par
/// création (processus B1_C de RIG v2) DEPUIS UNE DEMANDE RECUE -- arrivee au guichet ou venue du guichet unique (INPI) --, ou comme une
/// formalite neuve du guichet (B1_C est au menu de RIG v2, PROCF_VISIBLE_DANS_MENU = 1 : sans numero de demande, la demande est creee, numerotee
/// DMD avec son affaire, a la validation : CreationV2.CreerDemandeAsync). Le dossier RCS nait
/// ici, comme dans RIG v2 (ULT_E_RCS_INIT.cls:206-213 : un processus de creation saute l'etape d'entree, le dossier nait de la formalite).
/// Mode d'emploi des ecrivains : EcrivainEcran.cs. Plan-0b5d53ce, lot 11 (03/12/2026).
///
/// SOURCE (ancien RIG) : la saisie est le MODELE du processus B1_C du moteur VB6 (MODELE_PROCESSUS 962), instancie par demande dans
/// rcs.SaisieDemande -- chaque champ y nomme sa TABLE et sa COLONNE (lu dans RIG_DEV le 03/12/2026 sur la demande 7035482, ARCH
/// MARKET) ; et ce qu'une B1_C VALIDEE a ecrit, table par table (demande 7029838, A PLUS DANS LE BUS, dossier 214692, action 1549833 ;
/// meme profil sur les 300 B1_C validees les plus recentes de RIG_DEV). Sources VB6 : D:\RigApplication\Source\VB6\Bin Ult.
///
/// CE QUE « Valider la formalité » CONTROLE (avant toute ecriture ; un refus met le champ en rouge, toutes les erreurs a la fois) :
///   1. la demande, si un numero est saisi : une B1_C du greffe, ni validee, ni terminee, ni refusee, ni supprimee ; la date d'arrivee (RACR_1A
///      « 1DT02 Date Arrivée », obligatoire ; vide pour une demande recue : sa date de creation, proposee par « Vérifier ») pas apres le jour ;
///   2. le SIREN (ULT_ALABRONE\ULT_G1SIR02.cls:61-125 : longueur 9, chiffres, cle de Luhn, au mot pres) et qu'aucun dossier du greffe ne le porte
///      deja (RDOS_1C « TITREROUGE Siren disponible ») ; la date d'immatriculation (RDOS_1C 5DTW, le jour si vide) pas apres le jour ;
///   3. l'entreprise : denomination et forme juridique obligatoires (RIPM_RL 1AP21, 1CD02), la forme connue de FORME_JURIDIQUE_UTI ; le capital
///      (ULT_MLALISSE_LOT1\ULT_VERIFCAPS.cls:61-160, au mot pres : numerique, positif, renseigne quand AVerificationCapital l'exige sauf
///      capital variable) ; la duree, de 1 a 99 ans ;
///   4. le siege : voie, code postal (cinq chiffres en France) et commune (ETB_SIEGE S6EF01 « adresse », obligatoire) ; la date de debut
///      d'activite (ETB_PCPEC 1DT01, obligatoire) ; l'activite declaree (RPAC_1C 1TL01, obligatoire) ;
///   5. chaque dirigeant : fonction connue de FONCTION_DIRIGEANT (RDIR_1S 1CD02), civilite, nom, prenoms, date et lieu de naissance (RDPP_1C,
///      obligatoires), domicile (RDIR_1S S6EF01) ; la date de naissance avant le jour (ULT_CPETIOT\ULT_VRFAGEPP.cls:67-71, bloquant) -- moins de 18
///      ou plus de 90 ans est signale sans bloquer (:73-80, avertissement de RIG v2) ;
///   6. les actes : la date des statuts (2RACT_S, STC) ; le premier exercice : sa date de cloture (REXE_PM 1DT01, obligatoire), apres le debut ;
///   7. la facturation : le client a facturer, obligatoire (etape 1CLIENTN « Sélection du client », TYPCLI obligatoire), puis
///      FacturationV2.PreparerAsync (articles RCSIMPMC1 : 21-RCIPM « Immatriculation d'une personne morale », commentaire « PM <denomination> »
///      (RDOS_1C 0COMFACT), 21-42 « Immatriculation principale par création de société » (ADD_CREA « 202;202BIS »), 21-52 « Dépôt d'actes »
///      (ADD_ART « 211 ») -- les codes de la periode tarifaire de la date d'arrivee) ;
///   8. l'annonce BODACC : le type BODACC de l'evenement CCREB (BodaccV2.EvenementAsync, A0020 dans RIG_DEV).
///
/// CE QUE LA VALIDATION ECRIT (etape 9RMJ01 « enregistrer RCS (validation) » ; colonnes et valeurs de la B1_C 7029838) :
///   - les numeros : d'arrivee RA1 (ACTION_RCS.NUM_ARRIVEE, RACR_1A 5NUM_RA1), de gestion RGB (DOSSIER_RCS.NUM_GESTION, RDOS_1C 5NUM_RGB : type
///     B1), chronologique RC1 (INSCRIPTION_RCS.NUM_CHRONO, RINS_1A 5NUM_RC1), de depot RD1 (DEPOT_RCS.NUM_DEPOT, RDEP 5NUM_RD1), du casier RCJN
///     (CASIER_JUDICIAIRE.NUM_CHRONO, RCJU_1C 5NUM_ALL « RCJN ») -- un numero refuse : rien n'est ecrit ;
///   - l'adresse du siege et le domicile de chaque dirigeant (rcs.Adresse = ADRESSE_BASE) ; l'entreprise (rcs.Identite = ENTREPRISE : SIREN,
///     civilite « PM », designation, forme, NAF, etat 3, sans fiche sommaire) ; le DOSSIER (rcs.Dossier = DOSSIER_RCS : type B1, numero de
///     gestion, SIREN, immatriculation et premiere immatriculation, motif C, etat 1, etat info 1, etat VAX 0101, mises a jour du jour) ;
///   - l'inscrit PM (rcs.DossierMorale et son identite : denomination, sigle, nom commercial, forme, associe unique, duree, expiration, cloture statutaire jjmm,
///     BODACC a publier) et son capital (rcs.DossierMorale) ; l'activite du dossier et celle de l'etablissement (rcs.Activite) ;
///   - le siege SPM et l'etablissement principal EPM (rcs.Etablissement : NIC 00011, categorie SEP, etat CFE O, greffe, origine C, exploitation
///     D, debut, enseigne, permanent) ;
///   - l'action du registre (rcs.Action = ACTION_RCS : arrivee, B1_C, etat 1, etat info 1), son inscription (rcs.InscriptionRegistre : type
///     I, date de formalite, envoi INPI), son evenement CCREB (rcs.EvenementRegistre « Constitution d'une société commerciale par création du
///     <debut> », objet du depot), son depot (rcs.Depot categorie A, saisie simplifiee, etat VAX 0101) et ses actes (rcs.ActeDepose : STC,
///     BANQ, LSOU « <piece> du <date> », commandables) ; la mention CCREB (rcs.Mention, numero = le chronologique) ;
///   - le premier exercice (rcs.Exercice : type 1, limite d'AGO cloture + 6 mois, limite de depot + 8 mois, au dernier jour du mois, non depose,
///     precedent ressort, etat DCA 00) ;
///   - chaque dirigeant (rcs.Dirigeant : fonction, nouveau « N », ordre ; rcs.Identite : qui il est) et sa demande au
///     casier judiciaire national (rcs.DemandeCasier : etat 1 « à envoyer », motif IRC, que le service CJN de RIG v2 reprend) ;
///   - la DEMANDE validee (V, dossier, action, numero indicatif = le numero de gestion, numeros « chrono-depot », date de validation) ; sa
///     facture (FacturationV2.EcrireAsync) ; les editions « lot un » qu'une B1_C validee porte dans RIG_DEV (300 sur 300, v2.LIGNE_EDITION,
///     differees : EFORMA1_1_IMP lettre d'envoi, KBISXML_2_PDF et KBISXML_1_PDF (4) Kbis, FACT_3_IMP facture, CDAS_1_IMP certificat de depot)
///     -- LignesEditionV2 ; l'annonce BODACC de creation (BodaccV2.EcrireImmatriculationAsync : capital, activite, siege, debut, une phrase
///     par dirigeant, categorie CPMI).
///
///   Une demande RECLAMEE ou EN ATTENTE se valide avec la date de reception de la reponse (VERATTRJ 9VSURVENU) : elle se pose sur le dernier
///   detail de son evenement RINFO, ses motifs passent survenus ; la facture y ajoute les frais de la reclamation (REJETRCS, titre RCREJ et sa
///   composition -- 911 des 933 B1_C validees apres une reclamation depuis le 01/06/2025), reportes sur l'evenement et son detail. La validation
///   reprend l'ACTION de l'arrivee de la demande (une demande de l'INPI l'a des son arrivee) au lieu d'en creer une.
///
/// CE QU'ECRIT UNE DECISION (etape « Réclamation ou refus » : GNOVALID, les boutons Rejeter, Attendre, Retourner -- ULT_1ACTREPR.cls:97-103 --,
/// puis 9RMJ21 « rejet attendre formalité » : R9NSQ, R9DARACT) ; mesure dans RIG_DEV sur la reclamation D2619900496 (7035482) et le refus
/// D2607700107 (7021161), et sur toutes les B1_C reclamees ou refusees depuis 2025 :
///   - controles : le motif (ReclamationRefusV2.MotifAsync, R_CODEMOTIF_RCS_RECL ou _RCS_REF), la denomination (saisie, sinon le nom de la
///     demande sans son numero de liaison), la date d'arrivee, la date de reception (seulement en reponse a une reclamation), le client
///     d'un refus ; une reclamation ou une attente ne se facture pas a sa saisie ;
///   - la DEMANDE : recue, ou creee (formalite neuve du guichet) ; etat N (reclamee), W (en attente : Demande.eEtatDemande.EnAttente,
///     Demande.cs:27) ou O (refusee), plus en cours ; son ACTION du registre, celle de l'arrivee, sinon creee avec son numero RA1 (l'action
///     1550492 de 7035482 : sans dossier, etat 1) ; le client de la lettre d'une reclamation (DMND_ID_CLIENT_EXPEDITION, ULT_7FACTRECLM.cs:22) ;
///   - l'evenement attendu RINFO (2EVATRINFO, la valeur d'office : 1 718 sur 1 718), son detail N, W ou O et le motif (ReclamationRefusV2) ;
///   - au REFUS : l'evenement RETOURNER (158 refus sur 158), la facture (158 sur 158 : RCSIMPMCR1 titre RCRET, et REJETRCS titre RCREJ apres une
///     reclamation, chacun avec sa composition), les frais de la reclamation et du refus sur l'evenement (1,24 et 10,65 pour la facture
///     26-018077 de 11,89 TTC) ;
///   - les LETTRES, immediates : de reclamation ARECLAREJ_9_IMP (rang 1) ; au refus, la NOTIFICATION DE REFUS que l'agent choisit selon la
///     raison du refus (MODELE_LI_EDITION de RIG_DEV : ARECRET23 « réclamation non régularisée » -> ARECLARET_23_IMP rang 1, ARECRET22
///     « demande du client » -> ARECLARET_22_IMP rang 3, ARECRET24 « non conformité (direct) » -> ARECLARET_24_IMP rang 5) ; controle mesure
///     sur les 158 refus : la 23 suit toujours une reclamation (94 sur 94), la 24 jamais (7 sur 7), la 22 l'une ou l'autre (49 et 8) ; puis la
///     facture FACT_3_IMP (rang 8), la lettre recommandee ILRARRET_1_IMP (rang 9, bac SB3) et sa LETTRE_RECOMMANDEE liee a l'action (avec
///     accuse de reception, taux R1, reference le numero de liaison ; son numero de recommande est pose par le service d'edition).
///
/// LES BENEFICIAIRES EFFECTIFS (etape BEEFFECTIF, OBLIGATOIRE dans le modele B1_C : ETP_OBLIGATOIRE 1, cardinalite 1 a n -- 3 357 des 3 361
/// B1_C validees depuis 2025 ; FORMALBE « Traitement formalité BE ») ; ce que 7029838 a ecrit pour ses deux beneficiaires (76251, 76252) :
///   - controles : la date d'effet (INFIDBEEFF 1DT01, obligatoire) pas apres le jour ; un beneficiaire au moins ; chacun un dirigeant saisi
///     (BENEF_ID_DRGNT : 2 988 des 4 451 beneficiaires) ou une personne au patronyme, prenoms et adresse obligatoires (2APUSAG, 1AP13, S6EF01) ;
///     les pourcentages de 0 a 100 ;
///   - la DEUXIEME ACTION B1_C sans depot (26r018886 : un numero RA1 de plus), son inscription de type B (F26/009855 : un numero RC1 de plus),
///     son evenement BEF (rang 2, « Bénéficiaire effectif du <date d'effet> », objet du depot), sa mention BEF (rang 2, numero = le chrono) ;
///   - chaque BENEFICIAIRE_EFFECTIF (date d'effet, identite -- celle du dirigeant qu'il est --, adresse -- son domicile --, nouveau « N »,
///     non supprime, cree le jour) et ses modalites BEN_EFFEC_MODAL_CTRL (pourcentages total et direct en pleine propriete du capital et des
///     droits de vote, pouvoirs non coches : 76204 et 76205) ;
///   - la facture : le titre 21-BEIMM « Dépôt relatif au bénéficiaire effectif lors de l'immatriculation » et sa composition 84-1 (3 355 des
///     3 361 B1_C validees depuis 2025 ; 26-BEIMM et 26-84-1 sur la facture de 7029838).
///
/// LA REPRISE DE CE QUE LA DEMANDE PORTE (RepriseAsync) : une demande du guichet unique arrive avec SA saisie du moteur VB6 deja remplie par le
/// flux INPI (rcs.SaisieDemande : TableVisee et ColonneVisee nomment la colonne, Valeur la valeur : 7035482, ARCH
/// MARKET). Un champ que l'agent laisse vide prend cette valeur ; « Vérifier » (l'ecran le joue en quittant la premiere etape) la rend en
/// proposition, meme refuse. PAR LOT (les demandes de l'INPI arrivent en nombre : 3 577 des 3 582 B1_C recues depuis 2025) : la route
/// /lots joue chaque ligne par ce meme ecrivain ; l'ecran declare « Demande reçue › N° de la demande » champ de REPRISE
/// (DescripteurEcran.RepriseParLigne) : une ligne qui porte son numero part sans les champs obligatoires, l'ecrivain prend ceux de SA
/// demande et met en rouge, sur la ligne, ce qu'elle ne porte pas (le client se saisit une fois, en champ commun). Une demande sans ces
/// lignes (arrivee au guichet) ne porte que sa date.
///
/// LA DEMANDE TRAITEE (Demande.CreateDemande, Demande.cs:476-517) : une demande creee par la V3 (formalite neuve du guichet, decision sans
/// demande) recoit son arrivee, sa categorie B1_C et sa ligne du rapport general (CreationV2.EnregistrerDemandeAsync) ; une demande deja
/// arrivee, la ligne de la session de l'agent (CreationV2.LigneRapportAsync : ligne 1 du flux EDI « Q » dans RIG_DEV, puis une par
/// session), close a son etat de sortie (V, N, W ou O).
///
/// LES PERSONNES MORALES (lot 29 du plan-0b5d53ce, 05/12/2026 ; en grille au lot 56, 12/12/2026 : DirigeantsV2.cs) : un dirigeant personne morale
/// (RDPM_1C, une ligne de la grille « Dirigeants personnes morales » : fonction, dénomination, forme, SIREN, siège ; son représentant permanent dans
/// la grille « Représentants permanents ») s'écrit en DIRIGEANT (personne morale, au siège),
/// DIRIGEANT_PM et REPRESENTANT_PM (rang 1) ; un dirigeant personne morale suffit à la place du premier dirigeant personne physique. Un bénéficiaire
/// effectif est une personne physique (BENEF_DENOMINATION vide pour les 74 535 bénéficiaires de RIG_DEV : « PM ; ... » est refusé en rouge).
/// LES MODALITES DE DETENTION (MODCTRLBE, OPE_MODALITES_CONTROLE.cs:81-111, libellés BeHelper.cs:158-185 ; 09/12/2026) : une part par ligne,
/// « bénéficiaire N ; mode ; nature ; % du capital ; % des droits de vote » -- directe, en indivision ou par des personnes morales (DIRECT, INDIVI,
/// PM), en pleine propriété, nue-propriété ou usufruit (_plein, _nue, _usu ; l'usufruit ne porte que des droits de vote). Chaque part dans sa
/// colonne de BEN_EFFEC_MODAL_CTRL, le total d'un mode (INDIVI_total, PM_total) la somme de ses natures, la pleine propriété directe le reste du total
/// du bénéficiaire (vide s'il n'en reste rien) -- comme RIG_DEV : D2607501218 (CAP_PM_total 48,51 = plein 23,77 + nue 24,74), D2607000842 (DV_PM
/// usufruit 99,34), D2420100981 (DV_INDIVI 2). Relevé RIG_DEV du 09/12/2026 sur les B1_C et B1_T validées depuis 2025 : nue-propriété ou usufruit
/// sur 120 modalités, l'indivision sur aucune (299 avant 2025). Schémas : BaseDeDonnées\RigDatabase\dbo\Tables\DIRIGEANT_PM.sql, REPRESENTANT_PM.sql,
/// BENEFICIAIRE_EFFECTIF.sql, BEN_EFFEC_MODAL_CTRL.sql.
///
/// LA RÉPONSE AU GUICHET UNIQUE (lot 56, 12/12/2026) : RIG v2 ne l'écrit pas pendant la formalité. Son service EDI la construit seul
/// (Edi\DLL\EdiMetier\EdiFluxGenerique\InpiFormalite\InpiFormaFinEdiSortant.cs:155-191) : il choisit chaque demande de l'INPI (DEMAT_LIASSE_CFE
/// d'origine INPI_FORMA, posée à l'arrivée) VALIDÉE (« V ») ou REFUSÉE (« O ») sans réponse DEMAT_MAJFO, par son action (DMND_ID_ACTRC, de même
/// code processus que la demande) et l'inscription de cette action (« V » : MAJFO_ID_INSRC), ou le dernier détail de son évènement attendu
/// (« O » : MAJFO_ID_EVATDT) ; la réclamation (« N ») de même, par InpiFormaReclamEdiSortant.cs. La V3 pose exactement ces données (la demande
/// V/O/N, son action reprise avec son code et son inscription, l'évènement attendu et son détail) : le service de RIG v2 envoie la réponse.
/// LE PASSAGE CFE (lot 56, 12/12/2026) : une demande de l'INPI (3 577 des 3 582 B1_C recues depuis 2025) arrive avec son passage CFE, pose par le
/// flux a l'arrivee (PASSAGE_CFE « J », liasse M0, numero de liaison J..., lie a l'action : ACTION_RCS.ACTRC_ID_PSSCF = rcs.Action.IdPassageCfe) ;
/// la validation reprend cette action sans toucher au lien. Mesure sur la copie de dev le 12/12/2026 : 2 327 des 5 739 actions en ont un.
/// LE PASSAGE CFE D'UNE DEMANDE DU GUICHET (lot 56, 14/12/2026) : l'etape « Passage CFE » (RM0 de RIG v2) ecrit le PASSAGE_CFE « G » (liasse M0
/// d'une creation, M2 d'un transfert), son numero de liaison et son INFO_CFE (signataire, qualite, lieu, correspondance), ou le passage par un
/// autre centre (« C », « M ») : PassageCfeV2.cs, qui cite ULT_0CONDRM0.cls, ULT_COPIADRSIG.cls et PassageCfe.cs:157-171.
/// NON REPRIS (nommes, le message du geste les repete) : la liasse CFE XML d'un passage du guichet (CFE_LIASSE_XML, generee dans le poste par
/// l'etape d'emission de RIG v2 : PassageCfeV2, NON REPRIS) ; les numeros de piece d'identite des dirigeants et des representants.
/// LA COPIE CFE DE LA LETTRE DE REFUS (lot 56) : la case « Copie de la lettre au CFE » (ChampCopieCfe ; 1 refus de B1_C sur 158 dans RIG_DEV).
/// LE KBIS XML (lot 51, reprise Opus du lot 18, 15/12/2026) : la regeneration du Kbis d'une formalite validee est l'etape ULT « 3MAJKBIS »
/// (ULT_3MAJKBIS.PostValidation, Bin Ult Dot Net\ULT_RCS_ADMIN_NET\ULT\ULT3\ULT_3MAJKBIS.cs:15-24), que le moteur appelle par le code de l'ULT
/// (« ULTRIG.ULT_ » + code, CPP\Moteur\infoult.cpp:278-279) : elle n'a donc pas d'appelant dans la source C#, mais un dans la SAISIE de la demande
/// (rcs.SaisieDemande). Si cette saisie porte l'ULT 3MAJKBIS et que la demande n'a pas de ligne d'edition Kbis (KBISXML_1_PDF, ou un
/// modele « K.._n_IMP » : case « Sans Kbis » cochee), le message « Regeneration KBIS de &lt;dossier&gt; » part avec le numero de la demande, sans
/// forcage (MessagesBatchV2.KbisApresValidationAsync) ; le message du geste le nomme parmi les editions. Une demande dont l'extrait Kbis est
/// edite n'en pose pas : le service des editions de RIG v2 regenere le Kbis XML pour le produire.
/// fix-ok: lot 51 (15/12/2026) -- cause mesuree du « A QUALIFIER » du lot 18 : son grep cherchait un appelant C# de ULT_3MAJKBIS ; il n'y en a
/// pas parce que le moteur C++ instancie l'ULT par son code (infoult.cpp:278, ProgID « ULTRIG.ULT_ » + code), relu le 15/12 avec
/// ULT_3MAJKBIS.cs:13-24, Demande.cs:1618-1622 et LigneEdition.cs:549-553. Banc PROC_IMMAT : Kbis XML pose (« Sans Kbis ») et son jumeau sans message.
///
/// LE TRANSFERT (B1_T, lot 29, 07/12/2026), mesure sur la demande 7028613 de RIG_DEV (D2608300013, validee le 28/04/2026) et sur les 3 024 B1_T
/// validees : un dossier de type B1 au motif T ; le siege et l'etablissement principal du greffe (SPM, EPM) ; l'ancien siege (ASM) et l'ancien
/// etablissement principal (AEPM), supprimes, au greffe d'origine et clotures par l'action (ordre 100001) ; aucune immatriculation hors ressort
/// (HORS_RESSORT : 255 des 263 B1_T validees depuis 2025 n'en ont pas, les 8 autres une B2 d'un etablissement secondaire ; releve du 09/12/2026) ;
/// la date de premiere immatriculation du dossier = celle du greffe d'origine (237 des 263, les 26 autres vides) ; le siege et l'etablissement
/// principal neufs sans etat CFE (494 des 520, état CFE vide ; « O » est celui d'une creation B1_C) ; les dirigeants transferes au code
/// CFE « T » (ULT_TRDIR.cs:12-21 n'impose « N » qu'aux immatriculations hors transfert ; 267 des 406 dirigeants des B1_T, les autres portant une
/// modification simultanee) ; les evenements ITRCB puis TEPMH, les mentions ITRCB puis TEPPM ; la facture 26-RCIPM, 26-40 (le 202 de RIG v2), 26-52 et la taxe
/// BODACC 834 du tarif de l'annonce ITRCB (ULT_ADD_BOD1.cs) ; l'annonce BODACC A0024 (« suite au transfert du siege hors ressort ») ; les editions
/// (lettre, Kbis, certificat, facture, notification ANOTIF) : leurs lignes ne sont pas comparees a RIG_DEV dans ce lot. Le titre BE n'y est pas facture
/// (0 sur 3 024) ; la declaration BE est facultative (1 529 sur 3 024 en portent une).
/// LES BENEFICIAIRES D'UN TRANSFERT (09/12/2026) : la saisie RIG_DEV de la B1_T 7035361 porte l'evenement et la mention MBE (« Modification des
/// beneficiaires effectifs ») ; l'etape FactuBE facture alors le titre BEEMOD, la declaration modificative 84-2 et 801 (guichet unique) ou 822
/// (ULT_ADD_FACTBE.cs:66-104, 230-243) : la facture 26-019322 de 7028613 porte 26-84-2 (33,80 €) et 801 (1,56 €). Ecrit ici. Leur deuxieme action
/// porte l'evenement MBE, sans texte, numerote a la suite de ceux de la premiere (3 apres ITRCB et TEPMH), et la mention MBE non diffusable au
/// meme rang : ULT_7CODEBEF.cs:93-113 exclut BEF d'un B1_T ; 263 des 263 B1_T validees depuis 2025 (releve RIG_DEV du 09/12/2026).
/// LA NOTIFICATION AU GREFFE D'ORIGINE (09/12/2026) : la facture de 7028613 porte 26-49 (9,68 €, « Notification des mises a jour des
/// immatriculations principales et secondaires des personnes visees au numero 4 », 8,07 HT). Sa regle est lue : l'etape « Articles Notification »
/// (ADD_NOTIFX) de RCSIMPMT1 facture le TYPE de notification que l'agent choisit a « Construire les notifications » (4RNOT_XML, #TYPNOTIFPR) --
/// MTS (ancien principal supprime) : 209, soit 21-49 ; MTM et MTP : 207 et 209 ; 206 et 207 pas si le chèque est a l'ordre du greffe exterieur
/// (ULT_ADD_NOTIFX.cls:51-143, ArticlesNotification). Sans type, rien : d'ou 21-49 sur 602 des 3 024 transferts seulement. L'ecran offre le type et
/// la case ; ecrit ici. NON REPRIS : la notification XML elle-meme (v2.NOTIFICATION_RCS_XML, generee par l'etape GNOTIF de 4R1 pour le service EDI),
/// les autres greffes notifies (#TYPNOTIFPR2, #TYPNOTIFSEC : secondaires), le taux de TVA du greffe notifie (206|taux, 207|taux). L'annonce A0024, ecrite, n'est pas rapprochee de la demande
/// 7028613 (BDCCR_ID_DMND_TE ne la lie pas) : son contenu n'est pas compare. Le NIC des etablissements neufs (une sequence du greffe dans RIG_DEV ;
/// 00011, comme en creation, ici) ; la notification ANOTIF (100 % des demandes INPI, 68 % des autres : posee a chaque transfert) ; l'etablissement
/// principal d'origine est toujours saisi ici (74 % dans RIG_DEV).
/// LA RECLAMATION, LA MISE EN ATTENTE ET LE REFUS d'un transfert (08/12/2026) : comme ceux d'une B1_C (DeciderAsync), sous le code B1_T -- la demande
/// creee, l'action, le rapport general. Mesure dans RIG_DEV : le refus B1_T D2605400965 facture 24-RCREJ x 4 (« PM RDD IMMOBILIER ») puis
/// 24-1 x 4 (FraisReclamations : RCREJ n'a pas de composition en base), puis 24-RCRET, 24-1 et 806 (RCSIMPMTR1 et REJETRCS) ; ses lettres sont celles d'une
/// B1_C (48 refus B1_T depuis 2025 : ARECLAREJ_9_IMP, ARECLARET_23/22/24, FACT_3_IMP rang 8, ILRARRET_1_IMP rang 9).
///
/// L'IMMATRICULATION D'UN COMMERCANT (A1_C) a son ecran, « Immatriculation d'un commerçant » : EcrivainImmatriculation.Commercant.cs.
/// L'IMMATRICULATION SECONDAIRE (B2) a son ecran, « Immatriculation secondaire d'une société » : EcrivainImmatriculation.Secondaire.cs.
///
/// LA TRANSFORMATION D'UNE IMMATRICULATION SECONDAIRE EN PRINCIPALE (MB2B1, MODELE_PROCESSUS 1189, categorie 1013 ; lot 34, 10/12/2026) : une societe
/// qui a deja une immatriculation secondaire (B2) dans le greffe y transfere son siege. Ses 42 etapes sont celles d'un transfert (1RMATABCD, 2RDAS,
/// 2RACT_S, 1REXEPM, 2RIPM_1, 2RPAC_2, 2RDIR_S1, BEEFFECTIF, ETB_SIEGE, ETB_PCPEC, 2RIHR_1, 4R1, 4RNOT_XML, 4RBOD, 9RMJ01, RCSMOPMP1, FactuBE...) :
/// l'ecran la saisit comme un B1_T, case « Transformation » cochee (reprise d'office d'une demande MB2B1), sur le dossier B2 du SIREN (etat 1). Mesure
/// dans RIG_DEV le 09/12/2026 (chef conv-687, lot34\q-b2-rigdev.sql et .txt : la MB2B1 D2604100459, 6981987, dossier 178622, actions 1540707 et
/// 1546091, facture 26-015448, annonce 742195 ; et le profil des 35 MB2B1 validees depuis 2025) ; sources VB6 : ULT_STHEVENON_2\ULT_R0SISECOND.cls:77,
/// :162 (« MB2B1 : le siege est transfere dans le ressort du greffe »), ULT_CPETIOT\modFctBodacc.bas:1255 (le siege HRM, HRP ou SPM d'une MB2B1),
/// ULT_CPETIOT\ULT_GERBODIMR.cls:860-877 et :2296-2310 (SEPR : BodaccTransfertSiege, descriptif « Nouveau siège. »),
/// ULT_JCORRADI_RCS\ULT_CODETARIF3.cls:17 (les codes tarif de MB2B1). Ce que la validation ecrit, en plus ou a la place d'un transfert :
///   - le DOSSIER du B2 et son ENTREPRISE sont repris (ni numero de gestion RGB, ni dossier neuf) : type B1, meme numero, meme motif, meme date
///     d'immatriculation, mis a jour le jour ; l'entreprise au nouveau siege ; l'INSCRIT PM du B2 complete (denomination, duree, cloture...) ;
///   - l'inscription M (F26/007996) ; les evenements SEPR « Immat secondaire devient ppale du <effet> » (objet du depot) puis TEPMH ; les mentions SEPR
///     (non diffusable : 34 sur 34) et TEPPM (diffusable), numerotees a la suite de celles du dossier ; les statuts mis a jour (STMJ) ;
///   - le siege hors ressort HRM du B2 devient l'ancien siege AHRM (supprime, etat CFE T, clos par l'action : 441965) -- pas d'ASM ; l'etablissement
///     secondaire EC a l'adresse du nouveau siege devient AEC (supprime, etat S : 451390), remplace par l'EPM ; SPM et EPM neufs SANS NIC ; l'AEPM au
///     greffe d'origine, comme un transfert ;
///   - la facture RCSMOPMP1 : le titre RCMPM commente de la denomination, 21-44, la taxe BODACC sans prix (833 : 30 sur 35), 21-52 (35 sur 35), puis la
///     notification au greffe d'origine (ArticlesNotification) et FactuBE (21-BEEMOD, 21-84-2, 801 : 34 sur 35) ; le refus, RCRET avec l'avis 9 (7 sur 7) ;
///   - l'annonce B0003 d'une modification (BodaccV2.EcrireModificationAsync : « Nouveau siège. », la denomination, le siege neuf ; 30 sur 35) ;
///   - les editions EFORMA1_1_IMP (1), FACT_3_IMP (2), KBISXML_2_PDF (2), KBISXML_1_PDF (3, trois exemplaires), CDAS_1_IMP (6), differees, et la
///     notification ANOTIF_1_IMP (9) non differee, regle NOTIF_IG (35 sur 35).
///   NON REPRIS (le message le dit) : les modifications simultanees que 14 des 35 MB2B1 portent (TSSM 9, MSTA 8, DSTE 7, DOMID 5, CAPI 3, DENO 3...),
///   a faire par « Modification d'une société » ; les immatriculations hors ressort des autres etablissements secondaires (HORS_RESSORT, 2RIHR_1 : 10
///   lignes B2 sur 35 MB2B1) ; plusieurs greffes notifies (24-47 et 24-49 en quantite 2 sur 26-015448). La saisie que le guichet unique pose dans une
///   MB2B1 n'est pas relevee (aucune MB2B1 ouverte avec sa saisie, lot34\q11.sql) : la demande reprend son dossier B2 (RepriseSecondaireAsync).
/// </summary>
// fix-ok: mesure dans RIG_DEV le 03/12/2026 -- une demande de l'INPI arrive avec son action du registre et son numero d'arrivee (demande
// 7035482 : action 1550492, 26r019503) ; la validation V3 en creait une seconde, d'un nouveau numero RA1 : elle reprend desormais celle de
// la demande. Et « Réclamation ou refus » etait refuse faute du socle ReclamationRefusV2 (reuni sur main par le lot 5) : il est branche.
internal sealed partial class EcrivainImmatriculation : IEcrivainEcran
{
    internal const string NomEcran = "Immatriculation d'une société";
    internal const string CodeProcessus = LecteurImmatriculation.CodeProcessus;

    /// <summary>Ce qui distingue une formalité d'immatriculation dans ce qu'elle ECRIT en commun (décision, demande créée, action, rapport
    /// général, facture) : son code processus de RIG v2, le type RCS et la nature (personne physique ou morale) de l'entité facturée.
    /// Lu dans RIG_DEV le 08/12/2026 (relevés du chef conv-687) : l'action d'une B1_T porte B1_T, celle d'une A1_C porte A1_C (action 1550498
    /// de la demande 7035488) ; leurs refus se facturent comme ceux d'une B1_C (titres RCREJ et RCRET et leur composition : refus B1_T
    /// D2605400965, refus A1_C D2607900022).</summary>
    /// <param name="RefusAvecAvis">Le refus facture le titre RCRET AVEC sa composition (26-1, 806 et l'avis 26-9) : une B1_C (refus D2607700107),
    /// une B2 (33 des 46 B2 refusées depuis 2025 portent 24-9) et une MB2B1 (7 sur 7) ; une B1_T ou une A1_C, sans l'avis (refus D2605400965 et
    /// D2607900022). Relevé RIG_DEV du chef conv-687 (lot 34, 09/12/2026, lot34\q-b2-rigdev.txt, section E).</param>
    /// <param name="SerieGestion">La série du numéro de gestion : RGB, RGA, RGD (société civile), RGAC (agent commercial), RGI (EIRL).</param>
    /// <param name="SerieChrono">La série du numéro chronologique : RC1, sauf l'agent commercial (RC6, F26/000174) et l'EIRL (RC5, F25/000001).</param>
    /// <param name="LettreReclamation">La lettre de réclamation : ARECLAREJ_9_IMP, ARECLAREJ_10_IMP pour un agent commercial (723 lettres sur 723).</param>
    private sealed record Formalite(string Code, string TypeRcs, bool PersonnePhysique, bool RefusAvecAvis = false, string SerieGestion = "RGB",
                                    string SerieChrono = "RC1", string LettreReclamation = "ARECLAREJ_9_IMP");

    /// <summary>Les formalités de l'écran d'une société, puis celles de l'écran d'un commerçant : une demande d'un autre code y est refusée par son nom.</summary>
    private static bool DeSociete(string code) => code is CodeProcessus or CodeTransfert or CodeTransformation or LecteurImmatriculation.CodeCivile
                                                          or LecteurImmatriculation.CodeCivileTransfert or LecteurImmatriculation.CodeAchat or LecteurImmatriculation.CodeLocation
                                                          or LecteurImmatriculation.CodeTransfertAchat or LecteurImmatriculation.CodeTransfertLocation or LecteurImmatriculation.CodeGroupement;

    private static readonly Formalite Creation = new(CodeProcessus, "B1", false, RefusAvecAvis: true), ParTransfert = new(LecteurImmatriculation.CodeTransfert, "B1", false),
                                      FormaliteCommercant = new(LecteurImmatriculation.CodeCommercant, "A1", true, SerieGestion: "RGA"),
                                      CreationCivile = new(LecteurImmatriculation.CodeCivile, "D1", false, RefusAvecAvis: true, SerieGestion: "RGD"),
                                      TransfertCivil = new(LecteurImmatriculation.CodeCivileTransfert, "D1", false, SerieGestion: "RGD"),
                                      TransfertCommercant = new(LecteurImmatriculation.CodeCommercantTransfert, "A1", true, SerieGestion: "RGA"),
                                      FormaliteEirl = new(LecteurImmatriculation.CodeEirl, "I1", true, RefusAvecAvis: true, SerieGestion: "RGI", SerieChrono: "RC5"),
                                      FormaliteAgent = new(LecteurImmatriculation.CodeAgentCommercial, "AC", true, SerieGestion: "RGAC", SerieChrono: "RC6",
                                                           LettreReclamation: "ARECLAREJ_10_IMP"),
                                      Secondaire = new(LecteurImmatriculation.CodeSecondaire, "B2", false, RefusAvecAvis: true),
                                      SecondaireCivile = new("D2", "D2", false, RefusAvecAvis: true, SerieGestion: "RGD"),
                                      SecondaireGroupement = new("C2", "C2", false, RefusAvecAvis: true, SerieGestion: "RGC"),
                                      AvecAchat = new(LecteurImmatriculation.CodeAchat, "B1", false, RefusAvecAvis: true), AvecLocation = new(LecteurImmatriculation.CodeLocation, "B1", false, RefusAvecAvis: true),
                                      TransfertAvecAchat = new(LecteurImmatriculation.CodeTransfertAchat, "B1", false), TransfertAvecLocation = new(LecteurImmatriculation.CodeTransfertLocation, "B1", false),
                                      Groupement = new(LecteurImmatriculation.CodeGroupement, "C1", false, RefusAvecAvis: true, SerieGestion: "RGC"),
                                      CommercantAvecAchat = new(LecteurImmatriculation.CodeCommercantAchat, "A1", true, SerieGestion: "RGA"),
                                      CommercantAvecLocation = new(LecteurImmatriculation.CodeCommercantLocation, "A1", true, SerieGestion: "RGA"),
                                      Transformation = new(LecteurImmatriculation.CodeTransformation, "B1", false, RefusAvecAvis: true);

    // Les etapes et champs du descripteur PROC_IMMAT (Pont/EcransGeneres/Formalites.cs), au mot pres.
    internal const string EtapeDemande = "Demande reçue", EtapeDossier = "Dossier RCS", EtapeEntreprise = "Entreprise",
                          EtapeSiege = "Siège et établissement", EtapeActivite = "Activité", EtapeDirigeants = "Dirigeants",
                          EtapeActes = "Actes déposés", EtapeExercice = "Premier exercice", EtapeReclamation = ReclamationRefusV2.Etape,
                          EtapeBeneficiaires = "Bénéficiaires effectifs";

    /// <summary>Les champs de l'etape « Bénéficiaires effectifs » (BEEFFECTIF) et le choix de la lettre d'un refus (MODELE_LI_EDITION
    /// ARECRET22, 23, 24 : « Notification de refus - demande du client », « - réclamation non régularisée », « - non conformité (direct) »).</summary>
    internal const string ChampDateEffet = "Date d'effet", ChampBeneficiaires = "Bénéficiaires", ChampLettreRefus = "Lettre de refus",
                          LettreNonRegularisee = "Réclamation non régularisée", LettreNonConformite = "Non-conformité",
                          LettreDemandeClient = "Demande du client";

    /// <summary>LA COPIE CFE DE LA LETTRE DE REFUS (lot 56, 12/12/2026) : la notification de refus en copie au centre de formalités
    /// (MODELE_LI_EDITION ARECRET32, 33, 34 : « Notification de refus - copie CFE - … »), posée juste après la lettre, au rang suivant, à la même
    /// imprimante (RIG_DEV, refus D2530901341 : ARECLARET_23_IMP rang 1 puis ARECLARET_33_IMP rang 2, un exemplaire, non différé). Ce que RIG_DEV
    /// en montre depuis 2025 (rigdev-lot56-b.txt, Q5b) : MB1, lettre 23 en INPI 739 avec copie et 324 sans, lettre 24 30 avec et 57 sans, lettre
    /// 22 jamais ; B1_C 1 refus sur 158. La règle qui la coche n'est pas dans la source de RIG v2 (lignes d'édition du moteur, configurées en
    /// base) : l'agent la choisit ici, décochée par défaut.</summary>
    internal const string ChampCopieCfe = "Copie de la lettre au CFE";

    /// <summary>La copie CFE de chaque lettre de refus et son rang (le rang de la lettre plus un ; 32 au rang 4 est déduit, RIG_DEV n'en a pas).</summary>
    internal static (string Code, short Rang) CopieCfe(string lettre) => lettre switch
    {
        LettreNonRegularisee => ("ARECLARET_33_IMP", 2),
        LettreDemandeClient => ("ARECLARET_32_IMP", 4),
        _ => ("ARECLARET_34_IMP", 6),
    };

    internal const string ChampDemande = "N° de la demande", ChampArrivee = "Date d'arrivée", ChampSiren = "SIREN", ChampImmat = "Date d'immatriculation",
                          ChampDenomination = "Dénomination", ChampSigle = "Sigle", ChampNomCommercial = "Nom commercial", ChampForme = "Forme juridique",
                          ChampAssocieUnique = "Associé unique", ChampDuree = "Durée en années", ChampCapital = "Capital", ChampMonnaie = "Monnaie",
                          ChampVariable = "Capital variable", ChampCapitalMinimum = "Capital minimum statutaire", ChampNumeroVoie = "N° de voie", ChampTypeVoie = "Type de voie", ChampVoie = "Voie",
                          ChampComplement = "Complément d'adresse", ChampAvantVoie = "Mention avant la voie", ChampCodePostal = "Code postal", ChampCommune = "Commune",
                          ChampDebut = "Date de début d'activité", ChampEffet = "Date d'effet, si différente du début d'activité", ChampSalaries = "Emploie des salariés", ChampEnseigne = "Enseigne", ChampActivite = "Activité déclarée", ChampNaf = "Code NAF",
                          ChampFonction = "Fonction", ChampCivilite = "Civilité", ChampNom = "Nom", ChampPrenoms = "Prénoms", ChampNomUsage = "Nom d'usage",
                          ChampNaissance = "Date de naissance", ChampLieu = "Lieu de naissance", ChampDepartement = "Département de naissance",
                          ChampPays = "Pays de naissance", ChampNationalite = "Nationalité", ChampDomVoie = "Domicile — voie",
                          ChampDomCp = "Domicile — code postal", ChampDomCommune = "Domicile — commune", ChampAutres = "Autres dirigeants",
                          ChampStatuts = "Date des statuts", ChampFonds = "Date de l'attestation de dépôt des fonds",
                          ChampSouscripteurs = "Date de la liste des souscripteurs", ChampCloture = "Date de clôture",
                          ChampNic = "NIC", ChampSiegesAnterieurs = "Date de la liste des sièges antérieurs",
                          ChampActiviteEtablissement = "Activité de l'établissement, si différente", ChampPiece = "Pièce d'identité",
                          ChampPieceDate = "Date de la pièce", ChampPieceNumero = "N° de la pièce", ChampAnnonce = "Annonce BODACC",
                          ChampStatutLocal = "Statut du local", ChampSansActivite = "Société sans activité", ChampDomiciliataire = "Domiciliataire", ChampSirenDomiciliataire = "SIREN du domiciliataire", ChampDateDomiciliation = "Date de domiciliation",
                          ChampEtabAilleurs = "Établissement principal à une autre adresse", ChampEtabVoie = "Établissement principal — voie", ChampEtabCp = "Établissement principal — code postal",
                          ChampEtabCommune = "Établissement principal — commune", ChampEtabNic = "Établissement principal — NIC", ChampOccultation = "Domiciles des dirigeants confidentiels", ChampTypeStatuts = "Type de statuts", ChampEss = "Économie sociale et solidaire", ChampAmbulante = "Activité ambulante", ChampNature = "Nature de l'activité", ChampAutresActes = "Autres actes",
                          ColonnePiece = "Pièce", ColonneDateActe = "Date de l'acte";

    // fix-ok: cause mesurée (lot 29, 05/12/2026) -- le descripteur Formalites.cs n'a ni zone « Dirigeants personnes morales » ni « Détentions
    // indirectes » (lu : Marche « Dirigeants » et « Bénéficiaires effectifs »), et Valider refuse toute saisie non lue (SaisiesLues, ligne ~228) :
    // les deux zones sont donc ajoutées ici, au descripteur et à SaisiesLues.
    /// <summary>Les zones des personnes morales (RDPM_1C : un dirigeant personne morale et son représentant permanent, une ligne chacun) et des
    /// modalités de détention des bénéficiaires (MODCTRLBE : une part par ligne, directe, en indivision ou par des personnes morales, en pleine
    /// propriété, nue-propriété ou usufruit ; « Détentions indirectes » jusqu'au 09/12/2026, quand elle ne portait que la part des personnes morales).</summary>
    internal const string ChampDirigeantsPm = "Dirigeants personnes morales", ChampModalitesDetention = "Modalités de détention";

    /// <summary>LES GRILLES (lot 56 du plan-0b5d53ce, 12/12/2026 : TypeChamp.ListeEditable, lues par ListeSaisie.cs) -- les autres dirigeants, les
    /// dirigeants personnes morales, leurs représentants permanents, les bénéficiaires effectifs et leurs modalités de détention se saisissent une
    /// ligne par personne (ou par part), une colonne par donnée, au lieu d'une ligne de texte « a ; b ; c ». Les titres des colonnes, au mot près de
    /// Formalites.cs ; un représentant (REPRESENTANT_PM, rang 1) désigne son dirigeant personne morale par le rang de sa ligne, un bénéficiaire le
    /// dirigeant qu'il est, une part son bénéficiaire.</summary>
    internal const string ChampRepresentants = "Représentants permanents", ColonneDirigeant = "Dirigeant n°", ColonneBeneficiaire = "Bénéficiaire n°",
                          ColonneMode = "Mode", ColonneNature = "Nature", ColonneCapital = "% du capital", ColonneVotes = "% des droits de vote";

    internal static readonly string[] ColonnesAutresDirigeants =
        [ChampFonction, ChampCivilite, ChampNom, ChampPrenoms, ChampNaissance, ChampLieu, ChampDepartement, ChampNationalite, ChampDomVoie, ChampDomCp, ChampDomCommune,
         ChampNomUsage, ChampPays, ChampPiece, ChampPieceDate, ChampPieceNumero, ChampPerePrenoms, ChampMereNom, ChampMerePrenoms, ChampPereNom, ChampPrenomUsage, ChampEngage, ChampEffetDirigeant, ChampDomPays];
    /// <summary>Les colonnes facultatives d'un autre dirigeant : le reste est obligatoire, comme pour le premier.</summary>
    private static readonly string[] FacultativesAutres = [ChampDepartement, ChampNationalite, ChampNomUsage, ChampPays, ChampPiece, ChampPieceDate, ChampPieceNumero,
                                                                  ChampPerePrenoms, ChampMereNom, ChampMerePrenoms, ChampPereNom, ChampPrenomUsage, ChampEngage, ChampEffetDirigeant, ChampDomPays];
    /// <summary>Les parents, que le casier judiciaire demande pour une personne née à l'étranger (CSRJD_PRENOMS_PERE, _NOM_MERE, _PRENOMS_MERE) ; le nom du père, s'il
    /// n'est pas celui de l'intéressé (374 des 10 291 casiers des immatriculations depuis 2025) ; et ce que RIG v2 saisit d'un dirigeant (RDPP_1C, RDIR_1S) : son prénom
    /// d'usage, s'il engage la société (S seul, C conjointement, N non, X : 470 dirigeants des B1_C), la date d'effet de son mandat (125 des 1 496 D1).</summary>
    internal const string ChampDomPays = "Domicile — pays" /* vide : la France */, ColonnePaysAdresse = "Pays de l'adresse", ColonneAssemblee = "Décide en assemblée" /* DETER_DECI_AG_SD : 3 déclarations sur 289 */;
    internal const string ChampPereNom = "Nom du père, s'il diffère", ChampPrenomUsage = "Prénom d'usage", ChampEngage = "Engage la société", ChampEffetDirigeant = "Date d'effet du mandat",
                          ChampPerePrenoms = "Prénoms du père", ChampMereNom = "Nom de la mère", ChampMerePrenoms = "Prénoms de la mère";
    internal static readonly string[] ColonnesBeneficiaires =
        [ColonneDirigeant, ChampCivilite, ChampNom, ChampPrenoms, ChampNaissance, ChampLieu, ChampDepartement, ChampNationalite, ChampVoie, ChampCodePostal,
         ChampCommune, ColonneCapital, ColonneVotes, ChampNomUsage, ChampPays, ChampDateEffet, ColonnePaysAdresse, ColonneAssemblee];
    internal static readonly string[] ColonnesDetentions = [ColonneBeneficiaire, ColonneMode, ColonneNature, ColonneCapital, ColonneVotes];


    // fix-ok: cause mesurée (lot 29, 05/12/2026) -- DemandeAsync refusait toute demande dont le code n'est pas B1_C (RefusCode générique) : une
    // demande B1_T (Jeux/PROC_IMMAT.sql, demande 1101014) ne pouvait ni s'ouvrir ni contrôler ses champs d'origine (HORS_RESSORT, ETABLISSEMENT ASM et
    // AEPM : aucun champ dans le descripteur, mesuré à 0). Le code B1_T est lu de la demande, la case « transfert » le dit pour une formalité neuve.
    /// <summary>La demande de transfert (B1_T) : son code, son étape « Transfert depuis un autre ressort » et ses champs (Formalites.cs).</summary>
    internal const string CodeTransfert = LecteurImmatriculation.CodeTransfert;
    internal const string EtapeTransfert = "Transfert depuis un autre ressort", ChampTransfert = "Immatriculation par transfert (B1_T)",
                          ChampGreffeOrigine = "Greffe d'origine", ChampGestionOrigine = "N° de gestion hors ressort",
                          ChampImmatOrigine = "Date d'immatriculation hors ressort", ChampEffetTransfert = "Date d'effet du transfert",
                          ChampAncienVoie = "Ancien siège — voie", ChampAncienCp = "Ancien siège — code postal", ChampAncienCommune = "Ancien siège — commune",
                          ChampAncienNic = "Ancien siège — NIC",
                          ChampAutreAdresse = "Ancien établissement principal à une autre adresse", ChampPrincipalVoie = "Ancien établissement principal — voie",
                          ChampPrincipalCp = "Ancien établissement principal — code postal", ChampPrincipalCommune = "Ancien établissement principal — commune",
                          ChampNotification = "Notification au greffe d'origine", ChampChequeGreffe = "Chèque à l'ordre du greffe extérieur";

    /// <summary>La transformation d'une immatriculation secondaire du greffe en immatriculation principale (MB2B1, lot 34) : sa case, sous celle du
    /// transfert (le siège vient d'un autre ressort, comme une B1_T, mais la société a déjà un dossier secondaire B2 ici), son code et ses
    /// évènements -- SEPR « Immat secondaire devient ppale », objet du dépôt, puis TEPMH ; mentions SEPR (non diffusable) et TEPPM (diffusable) :
    /// demande D2604100459 de RIG_DEV (7 sur 7 évènements et mentions de 35 MB2B1 validées depuis 2025).</summary>
    internal const string CodeTransformation = LecteurImmatriculation.CodeTransformation;
    internal const string ChampTransformation = "Transformation d'une immatriculation secondaire du greffe (MB2B1)";
    internal const string EvenementTransformation = "SEPR";

    /// <summary>Ce qu'une transformation ajoute aux « non repris » (voir LA TRANSFORMATION D'UNE IMMATRICULATION SECONDAIRE).</summary>
    internal const string NonReprisTransformation = "Pour une transformation, non repris : les modifications simultanées (statuts, dirigeants, capital...) " +
                                                    "et les immatriculations hors ressort des autres établissements secondaires (2RIHR_1).";

    /// <summary>Les champs de l'étape « Transfert depuis un autre ressort » (hors la case) : lus seulement pour un B1_T, refusés sinon.</summary>
    private static readonly string[] ChampsTransfert =
        [ChampGreffeOrigine, ChampGestionOrigine, ChampImmatOrigine, ChampEffetTransfert, ChampAncienVoie, ChampAncienCp, ChampAncienCommune, ChampAncienNic,
         ChampAutreAdresse, ChampPrincipalVoie, ChampPrincipalCp, ChampPrincipalCommune, ChampNotification, ChampChequeGreffe];

    /// <summary>La facture de la notification au greffe d'origine, au mot près d'ULT_ADD_NOTIFX.cls (Bin Ult\ULT_EHEURTIER\ULT_EHEURTIER_EDI,
    /// MiseAJourArticle:51-101 et TarifNotif:113-143), étape « Articles Notification » de RCSIMPMT1 : le type choisi à « Construire les
    /// notifications » (4RNOT_XML, #TYPNOTIFPR) donne 206 et 208, 207 et 209, 209 seul, 208 seul ou 206 seul ; 206 et 207 (la mise à jour des
    /// renseignements) ne se facturent pas quand le chèque est à l'ordre du greffe extérieur (#CHEQUE_GREFFE_EXTERIEUR) ; un greffe d'outre-mer
    /// (code 9700 et plus) prend 208 en plus pour PM2 et PR1. Les codes de RIG v2 206 à 209 sont, depuis la période 4 (ARTICLE_CORRESP, regroupements
    /// R-206 à R-209), 21-46 à 21-49 -- 26-46 à 26-49 en 2026 : la facture 26-019322 de la B1_T 7028613 de RIG_DEV porte 26-49 (9,68 € TTC, le 209
    /// d'une notification MTS). Un seul greffe notifié ici, le greffe d'origine (#NOTIFGRPR).</summary>
    internal static IReadOnlyList<string> ArticlesNotification(string type, string greffeNotifie, bool chequeGreffeExterieur)
    {
        var codes = new List<string>();
        void Ajouter(string code) { if (!codes.Contains(code)) codes.Add(code); }
        switch (type)
        {
            case "PI2" or "PM1" or "PR2" or "PTM" or "PTP" or "PEH": Ajouter("206"); Ajouter("208"); break;
            case "MI2" or "MM2" or "MR2" or "MM1" or "MTM" or "MTP" or "MEH" or "STM": Ajouter("207"); Ajouter("209"); break;
            case "MR1" or "MTS" or "STS": Ajouter("209"); break;
            case "PTS": Ajouter("208"); break;
            case "PM2": Ajouter("206"); break;
        }
        if (string.CompareOrdinal(greffeNotifie, "9700") >= 0 && type is "PM2" or "PR1") Ajouter("208");
        return [.. codes.Where(c => !(chequeGreffeExterieur && c is "206" or "207")).Select(c => "21-" + (int.Parse(c, CultureInfo.InvariantCulture) - 160))];
    }

    /// <summary>Les évènements et mentions d'une immatriculation par transfert (B1_T), relevés dans RIG_DEV (demande D2608300013, validée le
    /// 28/04/2026) : l'annonce ITRCB (BODACC A0024, tarif 4 : taxe article 834), l'évènement TEPMH (établissement principal hors ressort), et les
    /// mentions ITRCB et TEPPM. La création (B1_C) reste CCREB.</summary>
    internal const string EvenementCreation = "CCREB", EvenementTransfert = "ITRCB", EvenementTransfertPrincipal = "TEPMH",
                          MentionTransfertPrincipal = "TEPPM";

    /// <summary>L'ANNONCE D'UNE SOCIETE DISPENSEE (INSPM_BODACC_PUBLIER, « Doit publier au Bodacc ? », 2RIPM_1) : 1 publiée, 6 dispensée -- l'associé unique
    /// est aussi dirigeant --, 0 jamais publiée (GAEC). Mesuré sur RIG_DEV depuis 2025 : 1 888 des 3 392 B1_C sont à 6 et n'ont AUCUNE annonce (12 en ont
    /// une), toutes à associé unique ; à 1, 1 473 sur 1 490 sont annoncées ; 75 des 1 511 D1 sont à 6, 31 à 0, sans annonce non plus. Le guichet unique le dit
    /// (sa valeur est reprise) ; au guichet, l'agent le choisit, vide valant « publiée ».</summary>
    // fix-ok: cause mesurée (lot 3 du plan-9ec7f16d, 22/12/2026) -- INSPM_BODACC_PUBLIER était écrit « 1 » en dur et l'annonce posée sans la lire : une B1_C
    // sur deux aurait eu une annonce que RIG v2 ne publie pas, et chaque transfert dispensé sa taxe de 143 EUR (110 des 263 B1_T).
    private static string? CodePublication(string saisie) => saisie.Split(' ', 2)[0] switch
    {
        "" or "Publiée" or "1" => "1", "Dispensée" or "6" => "6", "Jamais" or "0" => "0", _ => null,
    };

    /// <summary>Le code d'une option « code — libellé » d'une liste de RIG v2 (STATUT_LOCAL, NATURE_ACTIVITES), s'il est de la liste <paramref name="codes"/> ;
    /// null pour une saisie vide ; <paramref name="refus"/> le message sinon.</summary>
    private static string? CodeDeListe(string saisie, string codes, string quoi, out string? refus)
    {
        refus = null;
        if (saisie.Length == 0) return null;
        var code = saisie.Split(' ', 2)[0].ToUpperInvariant();
        if (codes.Split(' ').Contains(code)) return code;
        refus = $"« {saisie} » n'est pas {quoi} de RIG v2 : choisissez dans la liste.";
        return null;
    }

    private const string SansContrat = "Une domiciliation ne se saisit qu'avec le statut du local « D — contrat de domiciliation ».";

    /// <summary>Le domiciliataire d'une adresse : obligatoire avec le statut D (contrat de domiciliation), refusé sinon.</summary>
    private static (string? Nom, string? Siren) LireDomiciliataire(string? statut, string nom, string siren, out (string Champ, string Message)? refus)
    {
        refus = null;
        siren = siren.Replace(" ", "", StringComparison.Ordinal);
        if (statut != "D")
        {
            if (nom.Length + siren.Length > 0)
                refus = (nom.Length > 0 ? ChampDomiciliataire : ChampSirenDomiciliataire, SansContrat);
            return (null, null);
        }
        if (nom.Length == 0) refus = (ChampDomiciliataire, "Un contrat de domiciliation nomme son domiciliataire : saisissez-le.");
        else if (siren.Length == 0) refus = (ChampSirenDomiciliataire, "Un contrat de domiciliation porte le SIREN du domiciliataire : saisissez-le.");
        else if (ControleSiren(siren) is { } faux) refus = (ChampSirenDomiciliataire, faux);
        return (nom, siren);
    }

    private const string CodesStatutLocal = "D G J R P E",
                         CodesNature = "01 02 03 04 05 06 07 08 09 10 11 12 13 14 15 16 17 20 21 22 23 24 25 26 99";

    /// <summary>LA SOCIETE CIVILE (D1 et son transfert D1_T, MODELE_PROCESSUS 1012 et 1013 ; lot 3 du plan-9ec7f16d, 22/12/2026) : les étapes d'une B1,
    /// sous ses propres évènements -- CCRED « Constitution d'une personne morale du … », ITRCD « Immatriculation principale d'une société civile suite à
    /// transfert du … » (RIG_DEV, D1 7029469 et D1_T 7023603) -- et sa propre série de numéros de gestion (RGD : 2026D00324). C'est la forme juridique qui
    /// la distingue (FORME_JURIDIQUE_UTI.R_FORMEJURID_FILE_NUM_GESTION : D pour une SCI, un GAEC, une SELARL ; B pour une SAS, une SARL).
    /// Ses écarts avec une B1, mesurés sur les 1 511 D1 et 120 D1_T validées depuis 2025 : l'établissement principal n'est pas commercial
    /// (EstCommercial 0, 1 457 sur 1 457) ; la création se facture 21-40 et non le « bis » 21-42 (ULT_ADD_CREA.cs:18-20 : « le code bis n'est
    /// appliqué que pour les types RCS A1 et B1 ») ; le premier exercice n'est dû que si la forme dépose ses comptes (DCA_OBLIGATOIRE : 85 sur 85
    /// avec, 1 414 sur 1 426 sans) ; un associé (ASSO) n'est pas interrogé au casier (R_FONCTIONDI_SAISIE_CASIER 0 : 3 037 sur 3 072).</summary>
    internal const string EvenementCreationCivile = "CCRED", EvenementTransfertCivil = "ITRCD";

    /// <summary>Le descriptif de l'annonce ITRCB (RIG_DEV, annonce 743814 : « Immatriculation d'une personne morale suite au transfert du siège hors
    /// ressort. » ; ULT_GERBODIMR.cls:622).</summary>
    internal const string DescriptifTransfert = "Immatriculation d'une personne morale suite au transfert du siège hors ressort.";

    /// <summary>Les cases de l'etape « Éditions ».</summary>
    internal const string SansLettre = "Sans lettre d'envoi", SansFacture = "Sans facture", SansKbis = "Sans Kbis", SansCertificat = "Sans certificat de dépôt";

    /// <summary>Au message, parmi les editions : le Kbis XML que le service de RIG v2 regenere (MessagesBatchV2.KbisApresValidationAsync).</summary>
    internal const string KbisXmlDemande = "Kbis XML à régénérer par RIG v2";

    private static readonly string[] Facturation =
        [FacturationV2.ChampClient, FacturationV2.ChampExpedition, FacturationV2.ChampArticles, FacturationV2.ChampMode, FacturationV2.ChampMontant,
         FacturationV2.ChampTitre, FacturationV2.ChampBanque, FacturationV2.ChampPayeur];

    /// <summary>Les seules saisies que « Valider la formalité » lit : toute autre saisie remplie refuse le geste (un champ ignore donnerait un
    /// dossier qui ne dit pas ce que l'agent a saisi, comme EcrivainComptesAnnuels.SaisiesLues).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)),
        .. new[] { ChampSiren, ChampImmat }.Select(c => GesteEcran.Cle(EtapeDossier, c)),
        .. new[] { ChampDenomination, ChampSigle, ChampNomCommercial, ChampForme, ChampAssocieUnique, ChampDuree, ChampCapital, ChampMonnaie, ChampVariable, ChampCapitalMinimum, ChampAnnonce, ChampEss }
            .Select(c => GesteEcran.Cle(EtapeEntreprise, c)),
        .. new[] { ChampAvantVoie, ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ChampDebut, ChampEffet, ChampSalaries, ChampEnseigne, ChampNic, ChampStatutLocal, ChampSansActivite,
                   ChampDomiciliataire, ChampSirenDomiciliataire, ChampDateDomiciliation, ChampEtabAilleurs, ChampEtabVoie, ChampEtabCp, ChampEtabCommune, ChampEtabNic }
            .Select(c => GesteEcran.Cle(EtapeSiege, c)),
        .. new[] { ChampActivite, ChampNaf, ChampActiviteEtablissement, ChampNature, ChampAmbulante, ChampObservations }.Select(c => GesteEcran.Cle(EtapeActivite, c)),
        .. new[] { ChampFonction, ChampCivilite, ChampNom, ChampPrenoms, ChampNomUsage, ChampNaissance, ChampLieu, ChampDepartement, ChampPays,
                   ChampNationalite, ChampDomVoie, ChampDomCp, ChampDomCommune, ChampAutres, ChampPiece, ChampPieceDate,
                   ChampPieceNumero, ChampOccultation, ChampPerePrenoms, ChampMereNom, ChampMerePrenoms, ChampPereNom, ChampPrenomUsage, ChampEngage, ChampEffetDirigeant, ChampDomPays }.Select(c => GesteEcran.Cle(EtapeDirigeants, c)),
        GesteEcran.Cle(EtapeDirigeants, ChampDirigeantsPm), GesteEcran.Cle(EtapeDirigeants, ChampRepresentants),
        .. new[] { ChampStatuts, ChampFonds, ChampSouscripteurs, ChampSiegesAnterieurs, ChampAutresActes, ChampTypeStatuts }.Select(c => GesteEcran.Cle(EtapeActes, c)),
        GesteEcran.Cle(EtapeExercice, ChampCloture), .. SaisiesFonds,
        .. new[] { ChampDateEffet, ChampBeneficiaires }.Select(c => GesteEcran.Cle(EtapeBeneficiaires, c)),
        GesteEcran.Cle(EtapeBeneficiaires, ChampModalitesDetention),
        .. new[] { ChampTransfert, ChampTransformation }.Concat(ChampsTransfert).Select(c => GesteEcran.Cle(EtapeTransfert, c)),
        .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
        .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis, SansCertificat]),
        .. ReclamationRefusV2.Saisies,
        GesteEcran.Cle(EtapeReclamation, ChampLettreRefus), GesteEcran.Cle(EtapeReclamation, ChampCopieCfe),
        .. PassageCfeV2.Saisies,
    ];

    /// <summary>Le type de l'evenement attendu d'une formalite reclamee, refusee ou mise en attente : RINFO, la valeur d'office du moteur
    /// (5RCR_1, G5EVA, ULT 2EVATRINFO) -- 1 718 evenements des B1_C de RIG_DEV depuis 2025 sur 1 718 (hors RETOURNER) ; RETOURNER, l'evenement
    /// qu'un refus ajoute (158 refus sur 158).</summary>
    internal const string TypeEvenementAttendu = "RINFO", TypeEvenementRetour = "RETOURNER";

    /// <summary>Ce que le message du geste rappelle de ce que la V3 ne fait pas encore (voir NON REPRIS).</summary>
    internal const string NonRepris = "Non repris par la V3 : la liasse CFE (XML) d'un passage du guichet, que le générateur de RIG v2 produit ; " +
                                      "la pièce d'identité d'un représentant permanent.";
    /// <summary>Ce qu'un transfert ajoute aux « non repris » (voir LA NOTIFICATION AU GREFFE D'ORIGINE).</summary>
    internal const string NonReprisTransfert = "Pour un transfert, non repris : la notification XML au greffe d'origine (v2.NOTIFICATION_RCS_XML, " +
                                               "que le service EDI de RIG v2 envoie) et les notifications aux greffes des établissements secondaires.";

    public string Procedure => "PROC_IMMAT";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    /// <summary>Un dirigeant personne physique saisi (RDIR_1S, RDPP_1C, RCJU_1C).</summary>
    private sealed record Dirigeant(string Fonction, string Civilite, string Nom, string Prenoms, string? NomUsage, DateTime Naissance, string Lieu,
                                    string? Departement, string Pays, string Nationalite, string Voie, string CodePostal, string Commune,
                                    PieceIdentite? Piece, string? PerePrenoms, string? MereNom, string? MerePrenoms)
    {
        /// <summary>Le nom du père et le prénom d'usage, s'ils diffèrent de ceux de l'intéressé ; l'engagement de la société (S, C, N, X) ; la date d'effet du mandat.</summary>
        public string? PereNom { get; init; }
        public string? PrenomUsage { get; init; }
        public string? Engage { get; init; }
        public DateTime? Effet { get; init; }
        public string DomPays { get; init; } = "FRA";
    }

    /// <summary>Le nom du père au casier : celui de l'intéressé s'il n'est pas saisi ; « inconnu » le laisse vide (40 des 10 291 casiers des immatriculations depuis 2025).</summary>
    private static string? NomDuPere(string? saisi, string nom) => string.IsNullOrWhiteSpace(saisi) ? nom : string.Equals(saisi, "inconnu", StringComparison.OrdinalIgnoreCase) ? null : saisi;

    /// <summary>L'état civil et le prénom d'usage saisi ; vide, le premier prénom.</summary>
    private static Dictionary<string, object?> AvecPrenomUsage(Dictionary<string, object?> etatCivil, string? prenomUsage)
    {
        if (prenomUsage is not null) etatCivil["Prenom"] = prenomUsage;
        return etatCivil;
    }

    /// <summary>Le prénom d'usage reçu, s'il n'est pas le premier prénom.</summary>
    private static string? PrenomAutre(string? usage, string? prenoms) => usage is null || string.Equals(usage, prenoms?.Split(' ')[0], StringComparison.OrdinalIgnoreCase) ? null : usage;

    /// <summary>« S — seul » et ses voisins : le code de RIG v2 (ENGAGE_STE).</summary>
    private const string CodesEngage = "S C N X";

    /// <summary>La pièce d'identité présentée (TYPE_PIECE_IDENT, DATE_PIECE_IDENT, NUM_PIECE_IDENT : 9 038 des 9 059 dirigeants des B1_C et D1 validées
    /// depuis 2025, 4 211 des 4 283 commerçants et agents commerciaux) : son type est un code de ref.PieceIdentite (CNI, PSP, TSE, TIE, ATN).</summary>
    internal sealed record PieceIdentite(string Type, DateTime? Date, string? Numero);

    /// <summary>Lit une pièce d'identité saisie ; rend l'erreur du champ fautif sinon. Rien de saisi : aucune pièce, comme RIG v2 l'admet.</summary>
    internal static (PieceIdentite? Piece, string? Champ, string? Erreur) LirePiece(string type, string date, string numero, Func<string, DateTime?> lire, DateTime jour)
    {
        if (type.Length == 0)
            return date.Length > 0 || numero.Length > 0 ? (null, ChampPiece, $"« {ChampPiece} » dit de quelle pièce sont la date et le numéro : choisissez-la, ou videz-les.") : (null, null, null);
        var code = type.Split(' ', 2)[0].ToUpperInvariant();
        if (code is not ("CNI" or "PSP" or "TSE" or "TIE" or "ATN"))
            return (null, ChampPiece, $"« {type} » n'est pas une pièce d'identité de RIG v2 : CNI, PSP, TSE, TIE ou ATN.");
        DateTime? delivree = date.Length == 0 ? null : lire(date);
        if (date.Length > 0 && (delivree is null || delivree > jour))
            return (null, ChampPieceDate, $"« {date} » n'est pas une date de pièce antérieure ou égale à la date du jour.");
        return numero.Length > 35 ? (null, ChampPieceNumero, "Le numéro de la pièce compte 35 caractères au plus.") : (new PieceIdentite(code, delivree, NulSiVide(numero)), null, null);
    }

    /// <summary>Un beneficiaire effectif saisi (BEEFFECTIF : INFIDBEEFF l'identite et l'adresse, MODCTRLBE les modalites de controle) :
    /// <paramref name="Dirigeant"/>, le rang (0, 1...) du dirigeant qu'il est (BENEF_ID_DRGNT : 2 988 des 4 451 beneficiaires des B1_C de
    /// RIG_DEV depuis 2025), dont il prend l'identite et le domicile ; sinon son identite et son adresse.</summary>
    private sealed record Beneficiaire(int? Dirigeant, string? Civilite, string Nom, string Prenoms, DateTime? Naissance, string? Lieu, string? Departement,
                                       string Nationalite, string? Voie, string? CodePostal, string? Commune, double? Capital, double? Votes, string? NomUsage = null, string Pays = "FRA")
    {
        /// <summary>Sa date d'effet à lui, si elle n'est pas celle de la déclaration (27 des 4 853 déclarations jointes à une B1_C ou une D1 depuis 2025).</summary>
        public DateTime? Effet { get; init; }
        /// <summary>Le pays de son adresse, et s'il « détermine les décisions en assemblée » par ses seuls droits de vote.</summary>
        public string PaysAdresse { get; init; } = "FRA";
        public bool DecideEnAssemblee { get; init; }
    }


    /// <summary>Le mode d'une détention (MODCTRLBE, OPE_MODALITES_CONTROLE.cs:81-111) : directe (DIRECT), en indivision (INDIVI) ou par des
    /// personnes morales (PM).</summary>
    internal enum ModeDetention { Directe, Indivision, PersonneMorale }

    /// <summary>La nature d'une détention (BeHelper.cs:158-185) : pleine propriété (_plein), nue-propriété (_nue) ou usufruit (_usu, droits de vote
    /// seulement : le capital n'a pas de colonne _usu).</summary>
    internal enum NatureDetention { PleinePropriete, NuePropriete, Usufruit }

    /// <summary>Une part saisie d'un bénéficiaire (« Modalités de détention ») : son mode, sa nature, et les pourcentages du capital et des droits
    /// de vote qu'elle porte (le total du bénéficiaire l'inclut). RIG v2 n'en garde que ces pourcentages (diversBE.cs:122-126) : ni dénomination,
    /// ni SIREN, ni siège -- 0 des 74 535 modalités de RIG_DEV (BENMC_DENOMINATION est la société de gestion d'un placement collectif,
    /// OPE_MODALITES_CONTROLE.cs:174).</summary>
    internal sealed record Detention(ModeDetention Mode, NatureDetention Nature, double? Capital, double? Votes);

    /// <summary>Le libellé d'une part, tel que l'agent le saisit et que les refus le rappellent.</summary>
    private static string Libelle(ModeDetention mode, NatureDetention nature) =>
        (mode switch { ModeDetention.Directe => "directe", ModeDetention.Indivision => "indivision", _ => "personne morale" }) + " ; " +
        (nature switch { NatureDetention.PleinePropriete => "pleine propriété", NatureDetention.NuePropriete => "nue-propriété", _ => "usufruit" });

    internal static ModeDetention? LireMode(string texte) => texte.Trim().ToLowerInvariant() switch
    {
        "directe" or "direct" => ModeDetention.Directe,
        "indivision" => ModeDetention.Indivision,
        "personne morale" or "personnes morales" or "pm" => ModeDetention.PersonneMorale,
        _ => null,
    };

    internal static NatureDetention? LireNature(string texte) => texte.Trim().ToLowerInvariant().Replace('é', 'e').Replace('-', ' ') switch
    {
        "pleine propriete" or "pleine" => NatureDetention.PleinePropriete,
        "nue propriete" or "nue" => NatureDetention.NuePropriete,
        "usufruit" => NatureDetention.Usufruit,
        _ => null,
    };

    /// <summary>La demande recue : son id, son numero, son nom, son affaire, sa date de creation, le guichet unique ; son etat, son numero de
    /// liaison (J... de l'INPI), et l'action du registre que son arrivee a creee (DMND_ID_ACTRC : une demande de l'INPI l'a des son arrivee,
    /// avec son numero RA1 -- demande 7035482, action 1550492, arrivee 26r019503).</summary>
    private sealed record DemandeRecue(int Id, string Numero, string Nom, int? IdAffaire, DateTime? Creation, bool Inpi, string Etat = "A",
                                       string Liaison = "", int? IdAction = null, string Code = CodeProcessus);

    /// <summary>Une adresse saisie d'un transfert : voie, code postal, commune (l'ancien siège et l'ancien établissement principal).</summary>
    private sealed record AdresseTransfert(string Voie, string CodePostal, string Commune);

    /// <summary>Le transfert d'une société venue d'un autre ressort (B1_T) : son immatriculation d'origine (le greffe, celui de l'ancien siège et de
    /// l'ancien établissement principal ; le numéro, que RIG v2 ne range dans aucune table -- 0 des 1 056 établissements des B1_T de RIG_DEV ; la
    /// date, la première immatriculation du dossier), la date d'effet du transfert, son ancien siège (ASM) et son ancien établissement principal
    /// (AEPM, à l'adresse du siège sans « une autre adresse »).</summary>
    private sealed record Transfert(string Greffe, string Gestion, DateTime ImmatOrigine, DateTime Effet, AdresseTransfert AncienSiege,
                                    AdresseTransfert AncienPrincipal, string? Notification, bool ChequeGreffeExterieur, string? AncienNic);

    /// <summary>Les types de notification qu'offre l'écran d'un transfert de personne morale (Formalites.cs) : leur code est le début de l'option.</summary>
    private static readonly string[] TypesNotificationTransfert = ["MTS", "MTM", "MTP", "NGR"];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Ce que la demande recue porte deja (RepriseAsync : les valeurs que le guichet unique pose dans rcs.SaisieDemande, la date d'arrivee) : la
        // valeur d'un champ que l'agent laisse vide -- en saisie unitaire, proposee des la premiere etape ; par lot, une demande par ligne.
        var reprises = new Dictionary<string, string>();
        string S(string etape, string champ) => Saisi(geste, etape, champ) is { Length: > 0 } saisi ? saisi : reprises.GetValueOrDefault(GesteEcran.Cle(etape, champ), "");
        Dictionary<string, string> Propositions() => reprises.Where(p => string.IsNullOrWhiteSpace(geste.Demande.Valeurs.GetValueOrDefault(p.Key)))
                                                            .ToDictionary(p => p.Key, p => p.Value);
        // 0. Une saisie non lue.
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key)) is { Key: { } nonLue })
            return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider la formalité » de la V3 : l'immatriculation l'ignorerait, rien n'est enregistré.");

        // 1. La demande recue ; sans numero, une formalite neuve du guichet (B1_C est au menu de RIG v2 : PROCF_VISIBLE_DANS_MENU = 1),
        //    dont la demande est creee a la validation.
        var numeroDemande = S(EtapeDemande, ChampDemande);
        DemandeRecue? demande = null;
        if (numeroDemande.Length > 0)
        {
            var (lue, refusDemande) = await DemandeAsync(geste, numeroDemande, ct);
            if (lue is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
            demande = lue;
        }
        // Le type de la demande vient de son code : une B1_T, ou une formalite neuve dont la case « transfert » est cochee. Une MB2B1 (ou la case
        // « transformation », sous celle du transfert) est un transfert du siege dans le ressort SUR le dossier secondaire B2 du greffe (lot 34).
        var transformation = demande?.Code == CodeTransformation || (demande is null && Coche(Saisi(geste, EtapeTransfert, ChampTransformation)));
        var transfert = transformation || demande?.Code is CodeTransfert or LecteurImmatriculation.CodeCivileTransfert or LecteurImmatriculation.CodeTransfertAchat or LecteurImmatriculation.CodeTransfertLocation
                        || (demande is null && Coche(Saisi(geste, EtapeTransfert, ChampTransfert)));
        // Une société civile (D1, D1_T) : le code de la demande le dit ; pour une formalité neuve, la forme juridique saisie (voir LA SOCIETE CIVILE).
        var registreForme = (await RegleFormeAsync(geste, Saisi(geste, EtapeEntreprise, ChampForme).ToUpperInvariant(), ct)).File;
        var groupement = demande is null ? registreForme == "C" && !transformation : demande.Code == LecteurImmatriculation.CodeGroupement;
        var civile = demande is null ? registreForme == "D" && !transformation
                                     : demande.Code is LecteurImmatriculation.CodeCivile or LecteurImmatriculation.CodeCivileTransfert;
        // La formalite : une creation (B1_C), un transfert (B1_T) ou une transformation (MB2B1) ; son code est celui de la demande, de son action
        // et de sa facture.
        // Le fonds repris : l'origine choisie, sinon le code de la demande (EcrivainImmatriculation.Fonds.cs).
        var natureFonds = NatureChoisie(geste) ?? demande?.Code switch
        {
            LecteurImmatriculation.CodeAchat or LecteurImmatriculation.CodeTransfertAchat => NatureFonds.Achat,
            LecteurImmatriculation.CodeLocation or LecteurImmatriculation.CodeTransfertLocation => NatureFonds.Location,
            _ => null,
        };
        var formalite = transformation ? Transformation : groupement ? Groupement
                      : natureFonds is { } reprise && !civile ? reprise == NatureFonds.Location ? transfert ? TransfertAvecLocation : AvecLocation : transfert ? TransfertAvecAchat : AvecAchat
                      : civile ? transfert ? TransfertCivil : CreationCivile : transfert ? ParTransfert : Creation;
        // La decision de l'etape « Réclamation ou refus » (GNOVALID, les boutons Rejeter, Retourner, Attendre) : la formalite n'est pas validee.
        // Une B1_T se decide comme une B1_C, sous son code (refus B1_T D2605400965 de RIG_DEV : RCREJ « PM <dénomination> », RCRET, leur composition).
        // fix-ok: cause mesuree (lot 29, 08/12/2026) -- DeciderAsync ecrivait le code B1_C (CreerDemandeAsync, action, rapport) : une decision sur un
        // transfert etait donc refusee en rouge (MessageDecisionTransfert) ; le code de la formalite est desormais passe.
        if (ReclamationRefusV2.Decision(geste).Length > 0)
        {
            if (PassageCfeV2.Rempli(geste))
                return IssueGeste.Refuser(IssueGeste.Champ(PassageCfeV2.Etape, PassageCfeV2.ChampCentre, PassageCfeV2.SansValidation));
            var nomDecision = Saisi(geste, EtapeEntreprise, ChampDenomination) is { Length: > 0 } saisie ? saisie : demande is null ? "" : NomSansLiaison(demande);
            return await DeciderAsync(geste, demande, formalite, nomDecision, (EtapeEntreprise, ChampDenomination), $"PM {nomDecision}", ct);
        }
        if (Saisi(geste, EtapeReclamation, ChampLettreRefus).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                $"La lettre de refus ne sert qu'à un refus : choisissez « {ReclamationRefusV2.Refuser} », ou videz-la pour valider la formalité."));
        if (Coche(Saisi(geste, EtapeReclamation, ChampCopieCfe)))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampCopieCfe,
                $"La copie au CFE accompagne la lettre d'un refus : choisissez « {ReclamationRefusV2.Refuser} », ou décochez-la pour valider la formalité."));
        if (demande is not null) reprises = await RepriseAsync(geste, demande, ct);
        // Une B1_T reprend sa case « transfert » ; une B1_C qui la coche est refusée (c'est une création, sa case n'a pas de sens).
        if (demande is not null && transfert) reprises[GesteEcran.Cle(EtapeTransfert, ChampTransfert)] = "true";
        if (demande?.Code == CodeTransformation)
        {
            reprises[GesteEcran.Cle(EtapeTransfert, ChampTransformation)] = "true";
            await RepriseSecondaireAsync(geste, demande.Id, reprises, ct);
        }
        if (demande is not null && !transformation && Coche(Saisi(geste, EtapeTransfert, ChampTransformation)))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTransfert, ChampTransformation,
                $"La demande est une {(transfert ? "immatriculation par transfert" : "création")} ({demande.Code}) : décochez « {ChampTransformation} », ou validez une demande de transformation (MB2B1)."));
        if (demande is not null && !transfert && Coche(Saisi(geste, EtapeTransfert, ChampTransfert)))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTransfert, ChampTransfert,
                $"La demande est une création ({demande.Code}) : décochez « Immatriculation par transfert (B1_T) », ou validez une demande de transfert."));
        if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampCodeMotif).Length > 0 || Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampMotif).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision,
                $"Un motif est saisi sans décision : choisissez « {ReclamationRefusV2.Reclamer} », « {ReclamationRefusV2.Refuser} » ou « {ReclamationRefusV2.Attendre} », ou videz le motif pour valider la formalité."));
        // La reponse a une reclamation (ou a une mise en attente) : la date de reception est obligatoire et les motifs passent survenus
        // (VERATTRJ 9VSURVENU « Verif survenu si validation » ; ETP_RECLAM_REFUS.cs:290-303, :479-480 ; ReclamationRefusV2.ReceptionAsync).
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
        DateTime? LireDate(string etape, string champ, bool obligatoire, string? vide = null)
        {
            var texte = S(etape, champ);
            if (texte.Length == 0) { if (obligatoire) Rouge(etape, champ, vide ?? Obligatoire($"{etape} › {champ}")); return null; }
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

        // La date d'arrivee : saisie, sinon la creation de la demande (proposee par « Vérifier »).
        var arrivee = S(EtapeDemande, ChampArrivee).Length > 0 ? LireDate(EtapeDemande, ChampArrivee, true) : demande?.Creation?.Date;
        if (arrivee is null && S(EtapeDemande, ChampArrivee).Length == 0) Rouge(EtapeDemande, ChampArrivee, Obligatoire($"{EtapeDemande} › {ChampArrivee}"));
        if (arrivee > jour) Rouge(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour.");

        // 2. Le dossier : SIREN (G1SIR02) et disponibilite, date d'immatriculation.
        var siren = S(EtapeDossier, ChampSiren).Replace(" ", "", StringComparison.Ordinal);
        // Une transformation (MB2B1) : le SIREN est celui d'une immatriculation secondaire (B2) en cours du greffe, dont le dossier devient
        // principal -- son numéro de gestion et sa date d'immatriculation restent (dossier 178622 de RIG_DEV : 2021B01478, du 15/06/2021).
        DossierSecondaire? secondaire = null;
        if (siren.Length == 0) Rouge(EtapeDossier, ChampSiren, Obligatoire($"{EtapeDossier} › {ChampSiren}"));
        else if (ControleSiren(siren) is { } refusSiren) Rouge(EtapeDossier, ChampSiren, refusSiren);
        else if (transformation)
        {
            secondaire = await DossierSecondaireAsync(geste, siren, ct);
            if (secondaire is null)
                Rouge(EtapeDossier, ChampSiren, await DossierDuSirenAsync(geste, siren, ct) is { } autre
                    ? $"Le SIREN {FormeLigne.Siren(siren)} est porté par le dossier {FormeLigne.NumeroGestion(autre)}, qui n'est pas une immatriculation secondaire (B2) en cours : la transformation (MB2B1) ne s'applique qu'à un dossier B2 du greffe."
                    : $"Le SIREN {FormeLigne.Siren(siren)} n'est porté par aucune immatriculation secondaire (B2) du greffe : sans dossier B2, c'est une immatriculation par transfert (B1_T) ; décochez « {ChampTransformation} ».");
        }
        else if (await DossierDuSirenAsync(geste, siren, ct, civile ? ["D1", "D2"] : groupement ? ["C1", "C2"] : ["B1", "B2"]) is { } existant)
            Rouge(EtapeDossier, ChampSiren, $"Le SIREN {FormeLigne.Siren(siren)} est déjà porté par le dossier {FormeLigne.NumeroGestion(existant)} du greffe : une immatriculation principale crée un dossier neuf.");
        if (transformation && S(EtapeDossier, ChampImmat).Length > 0)
            Rouge(EtapeDossier, ChampImmat, "Une transformation garde la date d'immatriculation du dossier secondaire (B2) : videz ce champ.");
        var immat = secondaire is not null ? secondaire.Immatriculation : S(EtapeDossier, ChampImmat).Length > 0 ? LireDate(EtapeDossier, ChampImmat, false) : jour;
        if (immat > jour) Rouge(EtapeDossier, ChampImmat, "La date d'immatriculation doit être antérieure ou égale à la date du jour.");

        // 3. L'entreprise et son capital (VERIFCAPS).
        var denomination = Requis(EtapeEntreprise, ChampDenomination);
        var forme = S(EtapeEntreprise, ChampForme).ToUpperInvariant();
        bool? verifCapital = null;
        if (forme.Length == 0) Rouge(EtapeEntreprise, ChampForme, Obligatoire($"{EtapeEntreprise} › {ChampForme}"));
        else if (await FormeAsync(geste, forme, ct) is not { } exige)
            Rouge(EtapeEntreprise, ChampForme, $"La forme juridique « {forme} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI) : saisissez son code (SAS, SARL, SA…).");
        else verifCapital = exige;
        // La forme et le registre de la demande se répondent : aucune B1_C de RIG_DEV n'est une société civile (3 392), une seule D1 est une SAS (1 511).
        var regleForme = await RegleFormeAsync(geste, forme, ct);
        if (verifCapital is not null && demande is not null && regleForme.File is "B" or "C" or "D" && regleForme.File != (transformation ? "B" : formalite.TypeRcs[..1]))
            Rouge(EtapeEntreprise, ChampForme, $"La forme juridique « {forme} » est celle {regleForme.File switch { "D" => "d'une société civile", "C" => "d'un groupement", _ => "d'une société commerciale" }} (dossier {regleForme.File}1) : "
                + $"la demande est l'immatriculation {formalite.TypeRcs[..1] switch { "D" => "d'une société civile", "C" => "d'un groupement", _ => "d'une société commerciale" }} ({demande!.Code}).");
        var variable = Coche(S(EtapeEntreprise, ChampVariable));
        decimal? capital = null;
        if (S(EtapeEntreprise, ChampCapital) is { Length: > 0 } texteCapital)
        {
            if (!decimal.TryParse(texteCapital.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var c))
                Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social n'est pas numérique.");
            else if (c < 0) Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social est négatif.");
            else capital = c;
        }
        decimal? capitalMinimum = null;
        if (S(EtapeEntreprise, ChampCapitalMinimum) is { Length: > 0 } texteMinimum)
        {
            if (!variable) Rouge(EtapeEntreprise, ChampCapitalMinimum, "Le capital minimum statutaire ne se saisit que pour un capital variable : cochez « Capital variable », ou videz-le.");
            else if (!decimal.TryParse(texteMinimum.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var mini) || mini < 0)
                Rouge(EtapeEntreprise, ChampCapitalMinimum, "Le capital minimum statutaire n'est pas un montant positif.");
            else capitalMinimum = mini;
        }
        // Un groupement peut naitre sans capital (7 des 8 C1 depuis 2024), et son contrat constitutif tient lieu de statuts (ASCO, CONC : 6 sur 8) ; aucun n'a d'exercice.
        if (verifCapital == true && !groupement && !variable && (capital ?? 0) <= 0 && !erreurs.Any(e => e.Champ == GesteEcran.Cle(EtapeEntreprise, ChampCapital)))
            Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social n'est pas renseigné.");
        // L'annonce BODACC : publiée, dispensée ou jamais (voir L'ANNONCE D'UNE SOCIETE DISPENSEE).
        var publication = CodePublication(S(EtapeEntreprise, ChampAnnonce));
        if (publication is null)
            Rouge(EtapeEntreprise, ChampAnnonce, $"« {S(EtapeEntreprise, ChampAnnonce)} » n'est pas un choix d'annonce : publiée, dispensée ou jamais publiée.");
        else if (publication == "6" && !Coche(S(EtapeEntreprise, ChampAssocieUnique)))
            Rouge(EtapeEntreprise, ChampAnnonce, "Seule une société à associé unique, lui-même dirigeant, est dispensée d'annonce : cochez « Associé unique », ou choisissez « Publiée ».");
        var monnaie = S(EtapeEntreprise, ChampMonnaie) is { Length: > 0 } m ? m.ToUpperInvariant() : "EUR";
        var duree = 99;
        if (S(EtapeEntreprise, ChampDuree) is { Length: > 0 } texteDuree
            && (!int.TryParse(texteDuree, NumberStyles.Integer, CultureInfo.InvariantCulture, out duree) || duree is < 1 or > 99))
            Rouge(EtapeEntreprise, ChampDuree, $"La durée de la société se compte en années, de 1 à 99 : « {texteDuree} ».");

        // 4. Le siege, l'activite.
        var voie = Requis(EtapeSiege, ChampVoie);
        var codePostal = Requis(EtapeSiege, ChampCodePostal);
        if (codePostal.Length > 0 && !CodePostalFrancais(codePostal)) Rouge(EtapeSiege, ChampCodePostal, $"Le code postal « {codePostal} » doit compter cinq chiffres.");
        var commune = Requis(EtapeSiege, ChampCommune);
        var debut = LireDate(EtapeSiege, ChampDebut, true);
        // La date d'effet de la formalité (REVN_1A 1DT01) : son évènement et sa mention. RIG v2 la saisit à part du début de l'établissement ; elle en diffère pour 28
        // des 2 938 B1_C et 10 des 1 478 D1 validées depuis 2025 (tirage du lot 23 du plan-9ec7f16d). L'annonce, elle, garde le début.
        var effetSaisi = LireDate(EtapeSiege, ChampEffet, false);
        if (effetSaisi is not null && transfert) Rouge(EtapeSiege, ChampEffet, $"Un transfert a sa date d'effet à l'étape « {EtapeTransfert} » : videz celle-ci.");
        var effetFormalite = effetSaisi ?? debut;
        // Le NIC de l'INSEE, commun au siège et à l'établissement principal (à la même adresse). Vide pour une création, c'est celui du premier
        // établissement (PremierNic) ; vide pour un transfert ou une transformation, il n'est pas écrit : la société en a déjà eu d'autres.
        var nic = NulSiVide(S(EtapeSiege, ChampNic));
        if (nic is not null && !(nic.Length == 5 && nic.All(char.IsAsciiDigit)))
            Rouge(EtapeSiege, ChampNic, $"Le NIC « {nic} » compte cinq chiffres (le SIRET moins le SIREN).");
        var activite = Requis(EtapeActivite, ChampActivite);
        var statutLocal = CodeDeListe(S(EtapeSiege, ChampStatutLocal), CodesStatutLocal, "un statut du local", out var refusStatut);
        if (refusStatut is not null) Rouge(EtapeSiege, ChampStatutLocal, refusStatut);
        // UNE SOCIETE SANS ACTIVITE (CSACB 424 des 3 392 B1_C de RIG_DEV depuis 2025, CSACD 20 des 1 511 D1 ; 7028399) : le siège seul, sans établissement
        // principal ; son objet et son NAF restent au dossier, l'annonce dit « Cette société n'exerce aucune activité. ».
        var sansActivite = Coche(S(EtapeSiege, ChampSansActivite));
        if (sansActivite && transfert) Rouge(EtapeSiege, ChampSansActivite, "Une société transférée sans activité ne se saisit pas ici : seule une création le peut.");
        if (sansActivite)
            foreach (var (etape, champ) in new[] { (EtapeSiege, ChampEnseigne), (EtapeSiege, ChampSalaries), (EtapeActivite, ChampActiviteEtablissement), (EtapeActivite, ChampNature) })
                if (S(etape, champ).Length > 0) Rouge(etape, champ, "Une société sans activité n'a pas d'établissement principal : videz ce champ.");
        // Une adresse tenue d'un contrat de domiciliation (statut D) nomme son domiciliataire et son SIREN (168 des 168 sièges « D » des B1_C de RIG_DEV
        // depuis 2025, 26 sur 26 pour les A1_C), et le greffe du domiciliataire (le nôtre, 167 sur 168).
        var (domiciliataire, sirenDomiciliataire) = LireDomiciliataire(statutLocal, S(EtapeSiege, ChampDomiciliataire), S(EtapeSiege, ChampSirenDomiciliataire), out var refusDomiciliataire);
        if (refusDomiciliataire is { } rd) Rouge(EtapeSiege, rd.Champ, rd.Message);
        var domiciliation = LireDate(EtapeSiege, ChampDateDomiciliation, false);
        if (domiciliation is not null && statutLocal != "D") Rouge(EtapeSiege, ChampDateDomiciliation, SansContrat);
        // L'établissement principal ailleurs qu'au siège (95 des 3 157 B1_C, 21 des 1 499 D1 : siège S, établissement EP, chacun son adresse).
        AdresseTransfert? etabAilleurs = null;
        var champsEtab = new[] { ChampEtabVoie, ChampEtabCp, ChampEtabCommune, ChampEtabNic };
        if (Coche(S(EtapeSiege, ChampEtabAilleurs)))
        {
            if (sansActivite) Rouge(EtapeSiege, ChampEtabAilleurs, "Une société sans activité n'a pas d'établissement principal : décochez cette case.");
            etabAilleurs = new AdresseTransfert(Requis(EtapeSiege, ChampEtabVoie), Requis(EtapeSiege, ChampEtabCp), Requis(EtapeSiege, ChampEtabCommune));
            if (etabAilleurs.CodePostal.Length > 0 && !CodePostalFrancais(etabAilleurs.CodePostal))
                Rouge(EtapeSiege, ChampEtabCp, $"Le code postal « {etabAilleurs.CodePostal} » doit compter cinq chiffres.");
            if (S(EtapeSiege, ChampEtabNic) is { Length: > 0 } nicEtab && !(nicEtab.Length == 5 && nicEtab.All(char.IsAsciiDigit)))
                Rouge(EtapeSiege, ChampEtabNic, $"Le NIC « {nicEtab} » compte cinq chiffres (le SIRET moins le SIREN).");
        }
        else if (champsEtab.FirstOrDefault(c => S(EtapeSiege, c).Length > 0) is { } enTrop)
            Rouge(EtapeSiege, enTrop, $"Ce champ ne sert que si « {ChampEtabAilleurs} » est coché : cochez la case ou videz-le.");
        var observations = await LireObservationsAsync(geste, EtapeActivite, S(EtapeActivite, ChampObservations), erreurs, ct);
        var typeStatuts = CodeDeListe(S(EtapeActes, ChampTypeStatuts), "T D", "un type de statuts", out var refusTypeStatuts);
        if (refusTypeStatuts is not null) Rouge(EtapeActes, ChampTypeStatuts, refusTypeStatuts);
        var natureActivite = CodeDeListe(S(EtapeActivite, ChampNature), CodesNature, "une nature d'activité", out var refusNature);
        if (refusNature is not null) Rouge(EtapeActivite, ChampNature, refusNature);
        var naf = NulSiVide(S(EtapeActivite, ChampNaf).ToUpperInvariant());
        if (await EtablissementsRcs.NafInconnuAsync(geste, naf, ct) is { } nafInconnu) Rouge(EtapeActivite, ChampNaf, nafInconnu);

        // 4 bis. Le transfert (B1_T) : son immatriculation d'origine (HORS_RESSORT : greffe, numéro, date), son ancien siège (ASM), son ancien
        //        établissement principal (AEPM) et sa date d'effet (ITRCB, TEPMH). Sans case cochée, aucun de ces champs n'est lu : une saisie refuse, en rouge.
        Transfert? donneesTransfert = null;
        if (transfert)
        {
            var greffeOrigine = Requis(EtapeTransfert, ChampGreffeOrigine);
            if (greffeOrigine.Length > 0 && !(greffeOrigine.Length == 4 && greffeOrigine.All(char.IsAsciiDigit)))
                Rouge(EtapeTransfert, ChampGreffeOrigine, $"Le code greffe « {greffeOrigine} » doit compter quatre chiffres.");
            else if (await EtablissementsRcs.GreffeInconnuAsync(geste, greffeOrigine, ct) is { } greffeInconnu) Rouge(EtapeTransfert, ChampGreffeOrigine, greffeInconnu);
            var gestionOrigine = Requis(EtapeTransfert, ChampGestionOrigine);
            if (gestionOrigine.Length > 10)
                Rouge(EtapeTransfert, ChampGestionOrigine, "Le numéro de gestion hors ressort compte au plus dix caractères.");
            var immatOrigine = LireDate(EtapeTransfert, ChampImmatOrigine, true);
            if (immatOrigine > jour)
                Rouge(EtapeTransfert, ChampImmatOrigine, "La date d'immatriculation hors ressort doit être antérieure ou égale à la date du jour.");
            var effetTransfert = LireDate(EtapeTransfert, ChampEffetTransfert, true);
            if (effetTransfert > jour)
                Rouge(EtapeTransfert, ChampEffetTransfert, "La date d'effet du transfert doit être antérieure ou égale à la date du jour.");
            var voieAncien = Requis(EtapeTransfert, ChampAncienVoie);
            var cpAncien = Requis(EtapeTransfert, ChampAncienCp);
            if (cpAncien.Length > 0 && !CodePostalFrancais(cpAncien))
                Rouge(EtapeTransfert, ChampAncienCp, $"Le code postal « {cpAncien} » doit compter cinq chiffres.");
            var communeAncien = Requis(EtapeTransfert, ChampAncienCommune);
            var ancien = new AdresseTransfert(voieAncien, cpAncien, communeAncien);
            // L'ancien établissement principal est à l'adresse de l'ancien siège, sauf « une autre adresse » (AEPM).
            var principal = ancien;
            if (Coche(S(EtapeTransfert, ChampAutreAdresse)))
            {
                var voiePrincipal = Requis(EtapeTransfert, ChampPrincipalVoie);
                var cpPrincipal = Requis(EtapeTransfert, ChampPrincipalCp);
                if (cpPrincipal.Length > 0 && !CodePostalFrancais(cpPrincipal))
                    Rouge(EtapeTransfert, ChampPrincipalCp, $"Le code postal « {cpPrincipal} » doit compter cinq chiffres.");
                principal = new AdresseTransfert(voiePrincipal, cpPrincipal, Requis(EtapeTransfert, ChampPrincipalCommune));
            }
            // La notification au greffe d'origine (4RNOT_XML) : son type, l'une des options de l'écran (« MTS — ... »), ou rien -- sans type, RIG v2
            // ne facture aucune notification (ULT_ADD_NOTIFX.cls:85-101).
            var saisieNotification = S(EtapeTransfert, ChampNotification);
            string? notification = null;
            if (saisieNotification.Length > 0)
            {
                notification = saisieNotification.Split(' ', 2)[0];
                if (!TypesNotificationTransfert.Contains(notification, StringComparer.Ordinal))
                    Rouge(EtapeTransfert, ChampNotification, $"« {saisieNotification} » n'est pas un type de notification d'un transfert de société : choisissez MTS, MTM, MTP ou NGR.");
            }
            var ancienNic = NulSiVide(S(EtapeTransfert, ChampAncienNic));
            if (ancienNic is not null && !(ancienNic.Length == 5 && ancienNic.All(char.IsAsciiDigit)))
                Rouge(EtapeTransfert, ChampAncienNic, $"Le NIC « {ancienNic} » compte cinq chiffres (le SIRET moins le SIREN).");
            // Une valeur manquante ou illisible a déjà son message en rouge : le refus part avant toute écriture, ces repli ne servent pas.
            donneesTransfert = new Transfert(greffeOrigine, gestionOrigine, immatOrigine ?? jour, effetTransfert ?? jour, ancien, principal,
                notification, Coche(S(EtapeTransfert, ChampChequeGreffe)), ancienNic);
        }
        else
            foreach (var champ in ChampsTransfert.Where(c => Saisi(geste, EtapeTransfert, c).Length > 0))
                Rouge(EtapeTransfert, champ, "Ce champ ne sert qu'à une immatriculation par transfert (B1_T) : cochez « Immatriculation par transfert (B1_T) », ou videz-le.");

        // 5. Les dirigeants : une personne physique (RDIR_1S, RDPP_1C, RCJU_1C) et, en plus ou seule, une personne morale (RDPM_1C). Un dirigeant
        //    personne morale suffit : le premier dirigeant personne physique est alors facultatif (une SAS dont le président est une personne morale).
        //    Les autres dirigeants, les personnes morales et leurs représentants permanents se saisissent en GRILLE, une ligne par personne
        //    (ListeSaisie.cs, lot 56) ; une ligne fautive met sa grille en rouge, avec son rang et ce qui manque.
        var avertissements = new List<string>();
        var dirigeants = new List<Dirigeant>();
        var sansPp = ListeSaisie.Lire(S(EtapeDirigeants, ChampDirigeantsPm), EtapeDirigeants, ChampDirigeantsPm, []).Count > 0 && new[] { ChampFonction, ChampCivilite, ChampNom, ChampPrenoms, ChampNaissance, ChampLieu, ChampDomVoie, ChampDomCp, ChampDomCommune }
            .All(c => S(EtapeDirigeants, c).Length == 0);
        // Obligatoires SANS dirigeant personne morale seulement : le message le dit, et l'écran ne les exige pas (Formalites.cs, « Pas Requis »).
        // fix-ok: EcransGeneresCheck (b) tient pour exigé à l'écran tout champ refusé « est obligatoire. » ; ces champs ne le sont qu'à condition.
        string ObligatoireSansPm(string champ) => $"« {EtapeDirigeants} › {champ} » est obligatoire sans dirigeant personne morale.";
        string RequisPp(string champ)
        {
            var v = S(EtapeDirigeants, champ);
            if (v.Length == 0) Rouge(EtapeDirigeants, champ, ObligatoireSansPm(champ));
            return v;
        }
        var fonction = S(EtapeDirigeants, ChampFonction).ToUpperInvariant();
        if (fonction.Length == 0 && !sansPp) Rouge(EtapeDirigeants, ChampFonction, ObligatoireSansPm(ChampFonction));
        else if (fonction.Length > 0 && await FonctionAsync(geste, fonction, ct) is null)
            Rouge(EtapeDirigeants, ChampFonction, $"La fonction « {fonction} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT) : saisissez son code (PRPM, DG, GER…).");
        var civilite = sansPp ? "" : RequisPp(ChampCivilite).ToUpperInvariant();
        var nom = sansPp ? "" : RequisPp(ChampNom);
        var prenoms = sansPp ? "" : RequisPp(ChampPrenoms);
        var naissance = sansPp ? null : LireDate(EtapeDirigeants, ChampNaissance, true, ObligatoireSansPm(ChampNaissance));
        if (naissance >= jour) Rouge(EtapeDirigeants, ChampNaissance, "La date de naissance doit être inférieure à la date du jour.");
        if (await PersonnesRcs.CiviliteInconnueAsync(geste, civilite, ct) is { } civiliteInconnue) Rouge(EtapeDirigeants, ChampCivilite, civiliteInconnue);
        if (await PersonnesRcs.PaysInconnuAsync(geste, S(EtapeDirigeants, ChampPays).ToUpperInvariant(), ct) is { } paysInconnu) Rouge(EtapeDirigeants, ChampPays, paysInconnu);
        if (await PersonnesRcs.NationaliteInconnueAsync(geste, S(EtapeDirigeants, ChampNationalite).ToUpperInvariant(), ct) is { } natInconnue) Rouge(EtapeDirigeants, ChampNationalite, natInconnue);
        var lieu = sansPp ? "" : RequisPp(ChampLieu);
        var domVoie = sansPp ? "" : RequisPp(ChampDomVoie);
        var domCp = sansPp ? "" : RequisPp(ChampDomCp);
        var domCommune = sansPp ? "" : RequisPp(ChampDomCommune);
        var (domPays, refusDomPays) = await DirigeantsV2.PaysAsync(geste, S(EtapeDirigeants, ChampDomPays), ct);
        if (refusDomPays is not null) Rouge(EtapeDirigeants, ChampDomPays, char.ToUpperInvariant(refusDomPays[0]) + refusDomPays[1..]);
        var (piece, champPiece, erreurPiece) = LirePiece(S(EtapeDirigeants, ChampPiece), S(EtapeDirigeants, ChampPieceDate), S(EtapeDirigeants, ChampPieceNumero), Date, jour);
        if (erreurPiece is not null) Rouge(EtapeDirigeants, champPiece!, erreurPiece);
        var engage = CodeDeListe(S(EtapeDirigeants, ChampEngage), CodesEngage, "un engagement de la société", out var refusEngage);
        if (refusEngage is not null) Rouge(EtapeDirigeants, ChampEngage, refusEngage);
        var effetDirigeant = LireDate(EtapeDirigeants, ChampEffetDirigeant, false);
        if (naissance is { } n0 && n0 < jour && fonction.Length > 0 && civilite.Length > 0 && nom.Length > 0 && prenoms.Length > 0 && lieu.Length > 0
            && domVoie.Length > 0 && domCp.Length > 0 && domCommune.Length > 0)
            dirigeants.Add(new Dirigeant(fonction, civilite, nom.ToUpperInvariant(), prenoms, NulSiVide(S(EtapeDirigeants, ChampNomUsage)), n0, lieu,
                NulSiVide(S(EtapeDirigeants, ChampDepartement)), S(EtapeDirigeants, ChampPays) is { Length: > 0 } p ? p.ToUpperInvariant() : "FRA",
                S(EtapeDirigeants, ChampNationalite) is { Length: > 0 } nat ? nat.ToUpperInvariant() : "FRA", domVoie, domCp, domCommune, piece,
                NulSiVide(S(EtapeDirigeants, ChampPerePrenoms)), NulSiVide(S(EtapeDirigeants, ChampMereNom)), NulSiVide(S(EtapeDirigeants, ChampMerePrenoms)))
            { PereNom = NulSiVide(S(EtapeDirigeants, ChampPereNom).ToUpperInvariant()), PrenomUsage = NulSiVide(S(EtapeDirigeants, ChampPrenomUsage)), Engage = engage, Effet = effetDirigeant, DomPays = domPays });
        // Les autres dirigeants personnes physiques (RDIR_1S, RDPP_1C), une ligne chacun : tout est obligatoire sauf le département de naissance et
        // la nationalité (FRA si vide), comme le premier.
        var lignesAutres = ListeSaisie.Lire(S(EtapeDirigeants, ChampAutres), EtapeDirigeants, ChampAutres, erreurs);
        foreach (var l in lignesAutres)
        {
            void RougeAutre(string message) => Rouge(EtapeDirigeants, ChampAutres, $"Ligne {l.Rang} : {message}");
            var manquants = ColonnesAutresDirigeants.Where(c => !FacultativesAutres.Contains(c) && l[c].Length == 0).ToList();
            if (manquants.Count > 0) { RougeAutre(Manquent(manquants)); continue; }
            var fonctionAutre = l[ChampFonction].ToUpperInvariant();
            if (await FonctionAsync(geste, fonctionAutre, ct) is null) { RougeAutre($"la fonction « {l[ChampFonction]} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT)."); continue; }
            if (ListeSaisie.Date(l[ChampNaissance]) is not { } ne || ne >= jour)
            {
                RougeAutre($"« {l[ChampNaissance]} » n'est pas une date de naissance (jj/mm/aaaa) antérieure à la date du jour.");
                continue;
            }
            if (await PersonnesRcs.EtatCivilInconnuAsync(geste, l[ChampCivilite].ToUpperInvariant(), l[ChampPays].ToUpperInvariant(), l[ChampNationalite].ToUpperInvariant(), ct) is { } codeInconnu)
            {
                RougeAutre(codeInconnu);
                continue;
            }
            var (pieceAutre, _, erreurAutre) = LirePiece(l[ChampPiece], l[ChampPieceDate], l[ChampPieceNumero], ListeSaisie.Date, jour);
            if (erreurAutre is not null) { RougeAutre(erreurAutre); continue; }
            var engageAutre = CodeDeListe(l[ChampEngage], CodesEngage, "un engagement de la société", out var refusEngageAutre);
            var effetAutre = l[ChampEffetDirigeant].Length == 0 ? null : ListeSaisie.Date(l[ChampEffetDirigeant]);
            if (refusEngageAutre is not null || effetAutre is null && l[ChampEffetDirigeant].Length > 0)
            {
                RougeAutre(refusEngageAutre ?? $"« {l[ChampEffetDirigeant]} » n'est pas une date d'effet (jj/mm/aaaa).");
                continue;
            }
            var (domPaysAutre, refusDomPaysAutre) = await DirigeantsV2.PaysAsync(geste, l[ChampDomPays], ct);
            if (refusDomPaysAutre is not null) { RougeAutre(refusDomPaysAutre); continue; }
            dirigeants.Add(new Dirigeant(fonctionAutre, l[ChampCivilite].ToUpperInvariant(), l[ChampNom].ToUpperInvariant(), l[ChampPrenoms],
                NulSiVide(l[ChampNomUsage])?.ToUpperInvariant(), ne, l[ChampLieu],
                NulSiVide(l[ChampDepartement]), l[ChampPays] is { Length: > 0 } paysAutre ? paysAutre.ToUpperInvariant() : "FRA", l[ChampNationalite] is { Length: > 0 } natAutre ? natAutre.ToUpperInvariant() : "FRA",
                l[ChampDomVoie], l[ChampDomCp], l[ChampDomCommune], pieceAutre, NulSiVide(l[ChampPerePrenoms]), NulSiVide(l[ChampMereNom]), NulSiVide(l[ChampMerePrenoms]))
            { PereNom = NulSiVide(l[ChampPereNom].ToUpperInvariant()), PrenomUsage = NulSiVide(l[ChampPrenomUsage]), Engage = engageAutre, Effet = effetAutre, DomPays = domPaysAutre });
        }
        // Les dirigeants personnes morales (RDPM_1C : DIRIGEANT au siège, DIRIGEANT_PM, REPRESENTANT_PM), une ligne chacun : fonction, dénomination, forme
        // juridique, SIREN (facultatif, sa clé contrôlée) et siège. Leur représentant permanent, facultatif comme dans RIG v2 (24 des 419 dirigeants
        // personnes morales des B1_C validées depuis 2025 en ont un, relevé RIG_DEV du 09/12/2026), se saisit dans sa grille, au rang de sa personne morale.
        var (dirigeantsPm, _) = await LirePmAsync(geste, EtapeDirigeants, ChampDirigeantsPm, S(EtapeDirigeants, ChampDirigeantsPm), ChampRepresentants,
            S(EtapeDirigeants, ChampRepresentants), jour, erreurs, ct);
        // Le rang d'un dirigeant personne morale : dans la liste, une seule fois. Le premier dirigeant physique compte dès qu'il est saisi.
        var dirigeantsSaisis = (sansPp ? 0 : 1) + lignesAutres.Count + dirigeantsPm.Count;
        foreach (var doublon in dirigeantsPm.Where(d => d.Rang is not null).GroupBy(d => d.Rang).Where(g => g.Count() > 1 || g.Key > dirigeantsSaisis))
            Rouge(EtapeDirigeants, ChampDirigeantsPm, $"Le rang {doublon.Key} est {(doublon.Key > dirigeantsSaisis ? $"au-delà des {dirigeantsSaisis} dirigeants saisis" : "donné à deux dirigeants")}.");
        foreach (var d in dirigeants)
            if (Age(d.Naissance, jour) is var age && (age >= 90 || age < 18))
                avertissements.Add($"{d.Nom} {d.Prenoms} : " + (age >= 90 ? "Ce dirigeant a plus de 90 ans." : "Ce dirigeant a moins de 18 ans."));

        // 5 bis. Les beneficiaires effectifs (BEEFFECTIF, etape OBLIGATOIRE d'une B1_C, une occurrence au moins : ETAPE de 7035482,
        //        ETP_OBLIGATOIRE 1, cardinalite 1 a n ; 3 357 des 3 361 B1_C validees depuis 2025 en declarent). INFIDBEEFF : date d'effet,
        //        patronyme, prenoms et adresse obligatoires ; MODCTRLBE : les pourcentages de capital et de droits de vote. Une ligne de grille par
        //        beneficiaire : un dirigeant saisi par son numero (son identite et son domicile sont repris), sinon son identite et son adresse.
        // Un transfert (B1_T) : la déclaration des bénéficiaires est facultative (BEEFFECTIF, obligatoire 0 au modèle B1_T ; RIG_DEV : 1 529 des
        // 3 024 B1_T validées en portent une). Sans ligne ni date d'effet, ni cette étape ni sa deuxième action ne sont lues ni écrites.
        var lignesBe = ListeSaisie.Lire(S(EtapeBeneficiaires, ChampBeneficiaires), EtapeBeneficiaires, ChampBeneficiaires, erreurs);
        var declareBe = !transfert || lignesBe.Count > 0 || S(EtapeBeneficiaires, ChampDateEffet).Length > 0;
        var dateEffet = declareBe ? LireDate(EtapeBeneficiaires, ChampDateEffet, true) : null;
        if (dateEffet > jour) Rouge(EtapeBeneficiaires, ChampDateEffet, "La date d'effet doit être antérieure ou égale à la date du jour.");
        var beneficiaires = new List<Beneficiaire>();
        if (declareBe && lignesBe.Count == 0 && !erreurs.Any(e => e.Champ == GesteEcran.Cle(EtapeBeneficiaires, ChampBeneficiaires)))
            Rouge(EtapeBeneficiaires, ChampBeneficiaires, "Au moins un bénéficiaire effectif est obligatoire : RIG v2 exige l'étape « Bénéficiaire Effectif » d'une immatriculation de société.");
        // Le premier dirigeant personne physique compte des qu'il est saisi, valide ou non (son refus est deja en rouge) : sans lui (personne morale
        // seule), aucun ; les « Autres dirigeants » comptent par ligne.
        var nombreDirigeants = (sansPp ? 0 : 1) + lignesAutres.Count;
        string[] identiteBe = [ChampCivilite, ChampNom, ChampPrenoms, ChampNaissance, ChampLieu, ChampDepartement, ChampNationalite, ChampVoie, ChampCodePostal, ChampCommune];
        foreach (var l in lignesBe)
        {
            void RougeBe(string message) => Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {l.Rang} : {message}");
            // Une personne morale n'est jamais bénéficiaire effectif dans RIG v2 : BENEF_DENOMINATION est vide pour les 74 535 bénéficiaires de RIG_DEV
            // (relevé du 09/12/2026). La société qui porte des parts se déclare par sa détention, sur la ligne de la personne physique (« Modalités
            // de détention »).
            if (l[ChampCivilite].Equals("PM", StringComparison.OrdinalIgnoreCase))
            {
                RougeBe("un bénéficiaire effectif est une personne physique (RIG v2 n'en inscrit aucune personne morale). Déclarez la personne physique qui contrôle la société, et la part que cette société lui fait détenir dans « Modalités de détention » (mode « personne morale »).");
                continue;
            }
            int? rang = null;
            if (l[ColonneDirigeant].Length > 0)
            {
                if (!int.TryParse(l[ColonneDirigeant], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n < 1 || n > nombreDirigeants)
                {
                    RougeBe($"aucun dirigeant n° {l[ColonneDirigeant]} n'est saisi ({nombreDirigeants} dirigeant{(nombreDirigeants > 1 ? "s" : "")} personne{(nombreDirigeants > 1 ? "s" : "")} physique{(nombreDirigeants > 1 ? "s" : "")}).");
                    continue;
                }
                if (identiteBe.Where(c => l[c].Length > 0).ToList() is { Count: > 0 } enTrop)
                {
                    RougeBe($"un dirigeant se désigne par son seul numéro, son identité et son domicile sont repris de l'étape « {EtapeDirigeants} » : videz {string.Join(", ", enTrop.Select(c => $"« {c} »"))}.");
                    continue;
                }
                rang = n;
            }
            else if (new[] { ChampNom, ChampPrenoms, ChampVoie, ChampCodePostal, ChampCommune }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants)
            {
                RougeBe($"{Manquent(manquants)} Un dirigeant saisi se désigne par « {ColonneDirigeant} » (1 : celui des champs de l'étape « {EtapeDirigeants} », puis les lignes de « {ChampAutres} »).");
                continue;
            }
            double? Pourcentage(string texte, string quoi)
            {
                if (texte.Length == 0) return null;
                if (double.TryParse(texte.Replace(',', '.').TrimEnd('%').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var pct) && pct is >= 0 and <= 100) return pct;
                RougeBe($"le pourcentage {quoi} « {texte} » doit être un nombre de 0 à 100.");
                return null;
            }
            var capitalBe = Pourcentage(l[ColonneCapital], "du capital");
            var votesBe = Pourcentage(l[ColonneVotes], "des droits de vote");
            DateTime? naissanceBe = null;
            if (rang is null && l[ChampNaissance].Length > 0)
            {
                naissanceBe = ListeSaisie.Date(l[ChampNaissance]);
                if (naissanceBe is null || naissanceBe >= jour)
                {
                    RougeBe($"« {l[ChampNaissance]} » n'est pas une date de naissance (jj/mm/aaaa) antérieure à la date du jour.");
                    continue;
                }
            }
            var (paysAdresse, refusPaysAdresse) = await DirigeantsV2.PaysAsync(geste, l[ColonnePaysAdresse], ct);
            if (refusPaysAdresse is not null) { RougeBe(refusPaysAdresse); continue; }
            if (l[ColonneAssemblee].Length > 0 && !l[ColonneAssemblee].Equals("oui", StringComparison.OrdinalIgnoreCase) && !l[ColonneAssemblee].Equals("non", StringComparison.OrdinalIgnoreCase))
            {
                RougeBe($"« {ColonneAssemblee} » : oui ou non.");
                continue;
            }
            if (rang is null && paysAdresse == "FRA" && !CodePostalFrancais(l[ChampCodePostal]))
            {
                RougeBe($"le code postal « {l[ChampCodePostal]} » doit compter cinq chiffres.");
                continue;
            }
            if (rang is null && await PersonnesRcs.EtatCivilInconnuAsync(geste, l[ChampCivilite].ToUpperInvariant(), l[ChampPays].ToUpperInvariant(), l[ChampNationalite].ToUpperInvariant(), ct) is { } codeInconnuBe)
            {
                RougeBe(codeInconnuBe);
                continue;
            }
            var effetBe = l[ChampDateEffet].Length == 0 ? null : ListeSaisie.Date(l[ChampDateEffet]);
            if (l[ChampDateEffet].Length > 0 && (effetBe is null || effetBe > jour))
            {
                RougeBe($"« {l[ChampDateEffet]} » n'est pas une date d'effet (jj/mm/aaaa) antérieure ou égale à la date du jour.");
                continue;
            }
            beneficiaires.Add((rang is { } rangDirigeant
                ? new Beneficiaire(rangDirigeant - 1, null, "", "", null, null, null, "FRA", null, null, null, capitalBe, votesBe)
                : new Beneficiaire(null, NulSiVide(l[ChampCivilite].ToUpperInvariant()), l[ChampNom].ToUpperInvariant(), l[ChampPrenoms], naissanceBe, NulSiVide(l[ChampLieu]),
                                   NulSiVide(l[ChampDepartement]), l[ChampNationalite] is { Length: > 0 } natBe ? natBe.ToUpperInvariant() : "FRA",
                                   l[ChampVoie], l[ChampCodePostal], l[ChampCommune], capitalBe, votesBe, NulSiVide(l[ChampNomUsage])?.ToUpperInvariant(),
                                   l[ChampPays] is { Length: > 0 } paysBe ? paysBe.ToUpperInvariant() : "FRA")) with { Effet = effetBe, PaysAdresse = paysAdresse, DecideEnAssemblee = l[ColonneAssemblee].Equals("oui", StringComparison.OrdinalIgnoreCase) });
        }

        // Les modalites de detention (MODCTRLBE, OPE_MODALITES_CONTROLE.cs:81-111), une ligne de grille par part : le bénéficiaire (son rang), le mode
        // -- directe, indivision ou personne morale (DIRECT, INDIVI, PM : la détention INDIRECTE, par des sociétés) --, la nature -- pleine
        // propriete (vide), nue-propriete ou usufruit (_plein, _nue, _usu : l'usufruit ne porte que des droits de vote, le capital n'a pas de colonne
        // _usu) -- et les pourcentages. Le total du beneficiaire (sa ligne) inclut toutes ses parts : la pleine propriete directe en est le reste
        // (BENMC_CAP_DIRECT_plein), calculee, jamais saisie. Une part par mode et nature : BEN_EFFEC_MODAL_CTRL n'a qu'une colonne pour chacune, une
        // deuxieme ecraserait la premiere -- refus, pas de perte silencieuse.
        var detentions = new Dictionary<int, List<Detention>>();
        foreach (var l in ListeSaisie.Lire(S(EtapeBeneficiaires, ChampModalitesDetention), EtapeBeneficiaires, ChampModalitesDetention, erreurs))
        {
            void RougePart(string message) => Rouge(EtapeBeneficiaires, ChampModalitesDetention, $"Ligne {l.Rang} : {message}");
            var mode = LireMode(l[ColonneMode]);
            var nature = l[ColonneNature].Length == 0 ? NatureDetention.PleinePropriete : LireNature(l[ColonneNature]);
            if (l[ColonneBeneficiaire].Length == 0 || mode is null || nature is null)
            {
                RougePart($"« {ColonneBeneficiaire} » et « {ColonneMode} » sont obligatoires : le mode « directe », « indivision » ou « personne morale », la nature « pleine propriété » (vide), « nue-propriété » ou « usufruit ».");
                continue;
            }
            if (!int.TryParse(l[ColonneBeneficiaire], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rangBe) || rangBe < 1 || rangBe > beneficiaires.Count)
            {
                RougePart($"aucun bénéficiaire n° {l[ColonneBeneficiaire]} n'est saisi ({beneficiaires.Count} bénéficiaire{(beneficiaires.Count > 1 ? "s" : "")}).");
                continue;
            }
            if (mode == ModeDetention.Directe && nature == NatureDetention.PleinePropriete)
            {
                RougePart($"la pleine propriété directe est le reste du total du bénéficiaire n° {rangBe}, calculée par la V3 : ne la saisissez pas.");
                continue;
            }
            if (!PourcentageValide(l[ColonneCapital], out var capitalDetention) || !PourcentageValide(l[ColonneVotes], out var votesDetention) || (capitalDetention is null && votesDetention is null))
            {
                RougePart("un pourcentage du capital ou des droits de vote (de 0 à 100) est obligatoire.");
                continue;
            }
            if (nature == NatureDetention.Usufruit && capitalDetention is > 0)
            {
                RougePart("l'usufruit ne porte que des droits de vote (RIG v2 n'a pas d'usufruit du capital) : laissez le pourcentage du capital vide.");
                continue;
            }
            var parts = detentions.TryGetValue(rangBe - 1, out var dejaLa) ? dejaLa : detentions[rangBe - 1] = [];
            if (parts.Any(p => p.Mode == mode && p.Nature == nature))
            {
                RougePart($"le bénéficiaire n° {rangBe} a déjà une part « {Libelle(mode.Value, nature.Value)} » ; RIG v2 n'en garde qu'une : saisissez leur total sur une seule ligne.");
                continue;
            }
            var total = beneficiaires[rangBe - 1];
            if ((capitalDetention is not null && total.Capital is null) || (votesDetention is not null && total.Votes is null))
            {
                RougePart($"renseignez les pourcentages totaux du bénéficiaire n° {rangBe} (sa ligne), qui incluent cette détention.");
                continue;
            }
            var part = new Detention(mode.Value, nature.Value, capitalDetention, votesDetention);
            if (Somme(parts.Append(part).Select(p => p.Capital)) > total.Capital || Somme(parts.Append(part).Select(p => p.Votes)) > total.Votes)
            {
                RougePart($"les parts saisies dépassent le total du bénéficiaire n° {rangBe}.");
                continue;
            }
            parts.Add(part);
        }
        avertissements.AddRange(await AlertesDroitsVoteAsync(geste, forme, beneficiaires.Select((b, i) => (b.Dirigeant is { } k && k < dirigeants.Count ? $"{dirigeants[k].Nom} {dirigeants[k].Prenoms}" : $"{b.Nom} {b.Prenoms}",
            b.Dirigeant is { } n && n < dirigeants.Count ? dirigeants[n].Naissance : b.Naissance, (DateTime?)(b.Effet ?? dateEffet ?? jour), b.Capital, b.Votes, (IReadOnlyList<Detention>)(detentions.TryGetValue(i, out var ses) ? ses : []))), ct));

        // 6. Les actes et le premier exercice.
        // Les autres pièces (2RACT), une ligne chacune : décision, procès-verbal, rapport du commissaire aux apports... leur description est le libellé
        // développé de RIG v2 (ABREGE_PIECE), comme les actes d'une modification (EcrivainModificationRcs.PieceAsync).
        var autresActes = new List<(string Abrege, string Description, DateTime? Date, EcrivainModificationRcs.TypePiece Type)>();
        foreach (var l in ListeSaisie.Lire(S(EtapeActes, ChampAutresActes), EtapeActes, ChampAutresActes, erreurs))
        {
            var abregeActe = l[ColonnePiece].ToUpperInvariant();
            var dateActe = l[ColonneDateActe].Length == 0 ? null : ListeSaisie.Date(l[ColonneDateActe]);
            if (abregeActe.Length == 0) Rouge(EtapeActes, ChampAutresActes, $"Ligne {l.Rang} : {Manquent([ColonnePiece])}");
            else if (await EcrivainModificationRcs.TypePieceAsync(geste, abregeActe, ct) is not { } type)
                Rouge(EtapeActes, ChampAutresActes, $"Ligne {l.Rang} : la pièce « {l[ColonnePiece]} » n'existe pas dans RIG v2 (ABREGE_PIECE) : saisissez son abrégé.");
            else if (l[ColonneDateActe].Length > 0 && (dateActe is null || dateActe > jour))
                Rouge(EtapeActes, ChampAutresActes, $"Ligne {l.Rang} : « {l[ColonneDateActe]} » n'est pas une date d'acte (jj/mm/aaaa) antérieure ou égale à la date du jour.");
            else autresActes.Add((abregeActe, type.Libelle + (dateActe is { } da ? $" du {da:dd/MM/yyyy}" : ""), dateActe, type));
        }
        // Les statuts, sauf déposés sous une autre pièce (STCCONF, STC5... : 41 des 3 392 B1_C et 119 des 1 511 D1 n'ont pas de STC).
        var statuts = LireDate(EtapeActes, ChampStatuts, !autresActes.Any(a => a.Abrege.StartsWith("STC", StringComparison.Ordinal) || a.Abrege == "STMJ" || groupement && a.Abrege is "CONC" or "ASCO"),
            $"« {EtapeActes} › {ChampStatuts} » est obligatoire, sauf si « {ChampAutresActes} » les porte sous une autre pièce (STCCONF, STC5…).");
        var fonds = LireDate(EtapeActes, ChampFonds, false);
        var souscripteurs = LireDate(EtapeActes, ChampSouscripteurs, false);
        // La liste des sièges antérieurs (LSSA) : une pièce du transfert seul (250 des 262 B1_T, 112 des 120 D1_T).
        var siegesAnterieurs = LireDate(EtapeActes, ChampSiegesAnterieurs, false);
        if (siegesAnterieurs is not null && !transfert)
            Rouge(EtapeActes, ChampSiegesAnterieurs, "La liste des sièges antérieurs ne se dépose qu'avec un transfert : videz sa date.");
        // Le premier exercice : obligatoire, sauf pour une société civile qui ne dépose pas ses comptes (voir LA SOCIETE CIVILE).
        var cloture = LireDate(EtapeExercice, ChampCloture, !civile && !groupement || civile && regleForme.DeposeComptes,
            $"« {EtapeExercice} › {ChampCloture} » est obligatoire pour une société qui dépose ses comptes (seule une société civile qui n'en dépose pas s'en passe).");
        if (cloture is { } cl && debut is { } db && cl <= db)
            Rouge(EtapeExercice, ChampCloture, "La clôture du premier exercice doit suivre la date de début d'activité.");

        // Le passage CFE d'une demande du guichet (etape RM0 : PassageCfeV2), controle avant toute ecriture : liasse M0 d'une creation, M2 d'un
        // transfert ou d'une transformation (les B1_C et B1_T du guichet de la copie de RIG_DEV).
        var passageCfe = await PassageCfeV2.LireAsync(geste, demande?.Numero ?? "", demande?.Inpi ?? false, demande?.IdAction,
                                                      transfert ? ["M2"] : ["M0"], transfert ? "M2" : "M0", erreurs, ct);

        // Le fonds repris, et ce que RIG v2 n'a jamais validé.
        var repris = await LireFondsAsync(geste, transfert, erreurs, ct);
        if (natureFonds is not null && (civile || groupement || transformation || sansActivite || natureFonds == NatureFonds.Donation))
            Rouge(EtapeFonds, ChampOrigineFonds, sansActivite ? "Une société sans activité ne reprend pas de fonds."
                : natureFonds == NatureFonds.Donation ? "RIG v2 n'immatricule une société que par création, achat, apport ou location-gérance."
                : "Seule l'immatriculation d'une société commerciale reprend un fonds dans RIG v2.");
        else if (demande is not null && repris is null && natureFonds is not null && erreurs.Count == 0)
            Rouge(EtapeFonds, ChampOrigineFonds, $"La demande {demande.Numero} ({demande.Code}) reprend un fonds : choisissez son origine.");
        else if (demande is not null && repris is not null && demande.Code != formalite.Code)
            Rouge(EtapeFonds, ChampOrigineFonds, $"La demande {demande.Numero} est une {demande.Code} : cette origine est celle d'une {formalite.Code}.");

        // 7. Le client a facturer (etape « Sélection du client » de RIG v2, obligatoire pour une immatriculation).
        if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                "Le client à facturer est obligatoire : une immatriculation se facture au client choisi à l'étape « Sélection du client » de RIG v2 (son abrégé)."));
        // Un refus rend aussi ce que la demande porte (les champs vides que l'ecran remplit en quittant la premiere etape).
        foreach (var etapeVoie in new[] { EtapeSiege })
            if (await PersonnesRcs.TypeVoieInconnuAsync(geste, S(etapeVoie, ChampTypeVoie), ct) is { } typeInconnu) Rouge(etapeVoie, ChampTypeVoie, typeInconnu);
        if (erreurs.Count > 0) return (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Propositions = Propositions() };
        // 8. L'annonce BODACC de la formalité, avant toute écriture : CCREB pour une création, ITRCB pour un transfert. Son type et son tarif donnent
        // la taxe de la facture (ULT_ADD_BOD1, par CodeArticleBodacc).
        // Une transformation : SEPR, l'annonce B0003 d'une modification « Nouveau siège. » (ULT_GERBODIMR.cls:860-877, BodaccTransfertSiege :2296-2310 ;
        // annonce 742195 de la MB2B1 D2604100459, tarif 3, 116 EUR ; 30 des 35 MB2B1 validées depuis 2025 en portent une).
        var evenementPrincipal = civile ? transfert ? EvenementTransfertCivil : EvenementCreationCivile : transfert ? EvenementTransfert : EvenementCreation;
        if (sansActivite) evenementPrincipal = civile ? "CSACD" : "CSACB";
        if (groupement) evenementPrincipal = "CCREC";
        var evenementFonds = repris is null ? default : EvenementFonds(repris.Nature, transfert, physique: false);
        if (repris is not null) evenementPrincipal = evenementFonds.Code;
        BodaccV2.Annonce? annonce = null;
        // Un transfert avec location-gérance n'a pas d'annonce (2 sur 2) ; un achat en a toujours une, même quand la société en est dispensée.
        if (publication == "1" && !(transfert && repris is { Location: true }) || repris is { Mutation: true })
        {
            (annonce, var refusBodacc) = await BodaccV2.EvenementAsync(geste, transformation ? EvenementTransformation : evenementPrincipal, ct);
            if (annonce is null) return IssueGeste.Refuser(refusBodacc!);
            if (Coche(S(EtapeEntreprise, ChampAssocieUnique)) && !sansPp && S(EtapeEntreprise, ChampAnnonce).Length == 0)
                avertissements.Add($"Si l'associé unique est aussi le dirigeant, la société est dispensée d'annonce BODACC : choisissez-le à « {EtapeEntreprise} › {ChampAnnonce} ».");
        }
        foreach (var (cle, valeur) in Propositions())
            if (cle.Split(" › ", 2) is [var section, var libelle]) geste.Proposer(section, libelle, valeur);

        // La facture, tarifee a la date d'arrivee (RCSIMPMC1), avant toute ecriture.
        var entite = new DepotsRcsV2.EntiteRcs(true, secondaire?.Id ?? 0, secondaire?.Gestion ?? "", formalite.TypeRcs, false, false, denomination, secondaire?.Immatriculation);
        // La reponse a une reclamation facture aussi ses frais (REJETRCS « Dossier Rejeté au RCS » : le titre RCREJ et sa composition -- 911
        // des 933 B1_C validees apres une reclamation depuis le 01/06/2025 dans RIG_DEV). La declaration des beneficiaires effectifs jointe :
        // le titre BEIMM « Dépôt relatif au bénéficiaire effectif lors de l'immatriculation » et sa composition 84-1 (16,11 HT en 2026 : la
        // facture de 7029838 ; 3 355 des 3 361 B1_C validees depuis 2025).
        // Les articles. Une création (RCSIMPMC1) : l'immatriculation par création (21-42, le 202 BIS de RIG v2) et la déclaration BE (21-BEIMM).
        // Un transfert (RCSIMPMT1) : l'immatriculation principale par transfert (21-40, le 202 de RIG v2) et sans titre BE : RIG_DEV n'en
        // porte aucun sur 3 024 B1_T validées (BEIMM 0). La taxe BODACC suit le tarif de l'annonce (834 pour le tarif 4 de l'ITRCB).
        // Une transformation (RCSMOPMP1 « Facturation sur modification PM principale ») : le titre RCMPM commenté de la dénomination, la modification
        // 21-44, la taxe BODACC sans prix (833 à 0 HT, 116 TTC), le dépôt d'actes 21-52 -- facture 26-015448 de la MB2B1 D2604100459 de RIG_DEV
        // (24-RCMPM « FONCIA VALLEE », 24-44, 833, 24-52 ; 35 sur 35, 833 sur 30) ; la notification et les bénéficiaires comme un transfert.
        var articles = new List<FacturationV2.ArticleDemande>();
        if (transformation)
        {
            articles.AddRange([new("21-RCMPM", 1, denomination), new("21-44", 1)]);
            if (annonce is not null && BodaccV2.ArticleTaxe(annonce) is { } taxeModification) articles.Add(new FacturationV2.ArticleDemande(taxeModification, 1) { SansPrix = true });
            articles.Add(new FacturationV2.ArticleDemande("21-52", 1));
        }
        else
        {
            articles.Add(new FacturationV2.ArticleDemande("21-RCIPM", 1, $"PM {denomination}"));
            // Une société sans activité paie le tarif plein (21-40 : 423 des 424 CSACB de RIG_DEV depuis 2025).
            // Le « bis » de la création (21-42) ne vaut que pour une B1 dont le siège n'est pas à l'étranger (ULT_ADD_CREA.cs:18-20 et :51-66).
            articles.Add(new FacturationV2.ArticleDemande(transfert || civile || groupement || repris is not null || sansActivite || regleForme.SiegeEtranger ? "21-40" : "21-42", 1));
            articles.Add(new FacturationV2.ArticleDemande("21-52", 1));
            if (repris is not null && !transfert) articles.Add(new FacturationV2.ArticleDemande("21-55", 1));
            if (annonce is not null && CodeArticleBodacc(annonce.Tarif) is { Length: > 0 } taxeBodacc) articles.Add(new FacturationV2.ArticleDemande(taxeBodacc, 1) { TauxGarde = true });
        }
        // La notification au greffe d'origine d'un transfert : l'etape « Articles Notification » (ADD_NOTIFX) de RCSIMPMT1, au rang 6 de ses
        // operations, avant REJETRCS (rang 41) et FactuBE (rang 43) -- 26-49 suit 834 sur la facture 26-019322 de 7028613.
        if (donneesTransfert is { Notification: { } typeNotification })
            articles.AddRange(ArticlesNotification(typeNotification, donneesTransfert.Greffe, donneesTransfert.ChequeGreffeExterieur)
                .Select(code => new FacturationV2.ArticleDemande(code, 1)));
        // Une reclamation facturee par reponse : RCREJ en quantite le nombre de reclamations (26-RCREJ x 4 et 26-1 x 4 de l'A1_C D2606500902, quatre
        // lettres ARECLAREJ_9_IMP ; le refus B1_T D2605400965 de meme).
        if (demande?.Etat == "N" && evenementEnAttente is { } reclamations)
            articles.AddRange(FraisReclamations(await NombreReclamationsAsync(geste, reclamations, ct)));
        // La déclaration des bénéficiaires d'une création : l'étape FactuBE (rang 43), après les frais des réclamations (REJETRCS, rang 41).
        if (!transfert) articles.Add(new FacturationV2.ArticleDemande("21-BEIMM", 1));
        // Un transfert qui joint la declaration des beneficiaires : l'etape FactuBE du modele 964 (rang 43, apres REJETRCS au rang 41) facture la
        // modification des beneficiaires -- sa saisie porte l'evenement et la mention MBE (saisie RIG_DEV de la B1_T 7035361 : REVN_1A ITRCB, TEPMH,
        // MBE ; 2RMOB_1 ITRCB, MBE, TEPPM ; extrait conv687-rigdev\lot29-modeles-B1_T-A1_C.txt:576-578, 2802-2804). ULT_ADD_FACTBE.cs:66-104 (cas MBE,
        // l'evenement BE n'etant pas seul) : le titre BEEMOD et la declaration modificative 84-2, puis 822 hors guichet unique ; une demande du guichet
        // unique, dematerialisee, prend 801 (_AddFraisPostauxBe, :230-243, isModif). Facture 26-019322 de la B1_T 7028613 de RIG_DEV : 26-84-2 (33,80 €)
        // et 801 (1,56 €) apres 26-RCIPM, 26-40, 26-52 et 834. Le titre BEEMOD n'a aucune composition dans la base (copie de RIG_DEV, 09/12/2026).
        if (transfert && declareBe)
            articles.AddRange([new("21-BEEMOD", 1) { TraiterCodeTitre = false }, new("21-84-2", 1), new(demande?.Inpi == true ? "801" : "822", 1)]);
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, formalite.Code, articles, arrivee!.Value, demande?.Inpi ?? false, ct);
        if (facturation is null) return refusFacturation!;
        var interroges = new List<Fnig.ConsultationFnig.Personne>();
        foreach (var d in dirigeants)
            if (await AuCasierAsync(geste, d.Fonction, ct)) interroges.Add(new(d.Civilite, d.Nom, d.Prenoms, d.Naissance, d.Lieu, d.Pays));
        await Fnig.ConsultationFnig.SignalerAsync(geste, interroges, ct);

        // ------------------------------------------------ LES ECRITURES (9RMJ01, R9VSQ)
        // La demande d'une formalite neuve du guichet : numerotee DMD avec son affaire (CreationV2.CreerDemandeAsync, Demande.cs:493).
        var demandeNeuve = demande is null;
        if (demande is null)
        {
            var (creee, refusCreation) = await CreerDemandeAsync(geste, formalite.Code, "A", ct);
            if (creee is null) return IssueGeste.Refuser(refusCreation!);
            demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false, Code: formalite.Code);
        }
        // L'action de l'arrivee de la demande (INPI, ou une demande reclamee ou mise en attente) garde son numero RA1 ; sinon il est donne ici.
        var (numArrivee, r1) = demande.IdAction is { } actionArrivee ? (await NumeroArriveeAsync(geste, actionArrivee, ct), null)
                                                                     : await NumeroAsync(geste, "RA1", arrivee.Value.Year, ct);
        if (numArrivee is null) return IssueGeste.Refuser(r1 ?? $"L'action du registre {demande.IdAction} de la demande {demande.Numero} est introuvable.");
        // Une transformation garde le numéro de gestion du dossier secondaire.
        var (gestion, r2) = secondaire is not null ? (secondaire.Gestion, null) : await NumeroAsync(geste, formalite.SerieGestion, immat!.Value.Year, ct);
        if (gestion is null) return IssueGeste.Refuser(r2!);
        var (chrono, r3) = await NumeroAsync(geste, "RC1", jour.Year, ct);
        if (chrono is null) return IssueGeste.Refuser(r3!);
        var (numDepot, r4) = await NumeroAsync(geste, "RD1", jour.Year, ct);
        if (numDepot is null) return IssueGeste.Refuser(r4!);
        // La deuxieme action de la formalite, celle des beneficiaires effectifs : son numero d'arrivee et son numero chronologique (26r018886
        // et F26/009855 pour 7029838, apres 26r018877 et F26/009854 de la creation).
        // Un transfert sans bénéficiaire n'a pas de deuxième action : aucun de ces numéros n'est pris.
        string? arriveeBe = null, chronoBe = null;
        if (declareBe)
        {
            var (arriveeLue, r6) = await NumeroAsync(geste, "RA1", arrivee.Value.Year, ct);
            if (arriveeLue is null) return IssueGeste.Refuser(r6!);
            arriveeBe = arriveeLue;
            var (chronoLu, r7) = await NumeroAsync(geste, "RC1", jour.Year, ct);
            if (chronoLu is null) return IssueGeste.Refuser(r7!);
            chronoBe = chronoLu;
        }

        var siege = await AdresseAsync(geste, S(EtapeSiege, ChampNumeroVoie), S(EtapeSiege, ChampTypeVoie), voie, S(EtapeSiege, ChampComplement), codePostal, commune, ct, avant: S(EtapeSiege, ChampAvantVoie));
        var adresseEpm = etabAilleurs is null ? siege : await AdresseAsync(geste, "", "", etabAilleurs.Voie, "", etabAilleurs.CodePostal, etabAilleurs.Commune, ct);
        // Une transformation : l'entreprise et le dossier du B2 sont repris -- le dossier passe B1, au siège neuf (dossier 178622 de RIG_DEV après la
        // MB2B1 : type B1, même numéro de gestion, même motif et même date d'immatriculation, mis à jour le jour de la validation).
        int idDossier;
        if (secondaire is not null)
        {
            idDossier = secondaire.Id;
            // Le siège, le nom et la forme de la société changent : une identité de plus, que le dossier vise désormais (rcs.Identite ne se modifie pas).
            var declare = new Dictionary<string, object?> { ["Denomination"] = denomination, ["FormeJuridique"] = forme, ["Sigle"] = NulSiVide(S(EtapeEntreprise, ChampSigle)) };
            var changements = new Dictionary<string, object?>(declare) { ["IdAdresse"] = siege };
            if (naf is not null) changements["CodeNaf"] = naf;
            await PersonnesRcs.ChangerInscritAsync(geste, idDossier, changements, declare, ct);
            await geste.EcrireAsync("""
                UPDATE rcs.Dossier SET TypeRcs = 'B1', ModifieLe = @jour, DateMajInfogreffe = @jour, DateMajIntergreffe = @jour WHERE Id = @dossier;
                """, ct, new SqlParameter("@jour", jour), new SqlParameter("@dossier", idDossier));
        }
        else
        {
        var idEntreprise = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Morale, new Dictionary<string, object?>
        {
            ["IdAdresse"] = siege, ["SirenDeclare"] = siren, ["Civilite"] = "PM", ["Denomination"] = denomination, ["FormeJuridique"] = forme,
            ["Sigle"] = NulSiVide(S(EtapeEntreprise, ChampSigle)), ["CodeNaf"] = naf,
        }, ct);
        idDossier = await geste.InsererAsync("rcs.Dossier", "Id", new Dictionary<string, object?>
        {
            ["IdIdentite"] = idEntreprise, ["TypeRcs"] = formalite.TypeRcs, ["NumeroGestion"] = gestion, ["Siren"] = siren, ["DateImmatriculation"] = immat,
            ["MotifImmatriculation"] = transfert ? "T" : "C", ["EstSansActivite"] = sansActivite, ["ModifieLe"] = jour, ["EtatDossier"] = "1",
            ["DateMajInfogreffe"] = jour, ["DateMajIntergreffe"] = jour, 
            ["EstSirenProvisoire"] = false, ["EstAccre"] = false,
            // La première immatriculation : celle du greffe d'origine pour un transfert (DSSRC_DATE_PREMIERE_IMMATRICULATION antérieure à la date
            // d'immatriculation pour 237 des 263 B1_T de RIG_DEV depuis 2025 : 06/05/2025 pour 7028613, immatriculée ici le 28/04/2026).
            ["EstAutoEntrepreneur"] = false, ["EstEirl"] = false, ["DatePremiereImmatriculation"] = donneesTransfert?.ImmatOrigine ?? immat,
            ["EstAutoEntrepreneurRegularise"] = false,
        }, ct);
        }

        // La vie sociale de l'inscrit PM et son capital (RIPM_RL, RCAP_1C) ; son nom, son sigle et sa forme sont sur son identité, posée plus haut. Le nom commercial reste vide,
        // comme pour les 5 033 B1_C, B1_T, D1 et D1_T de RIG_DEV depuis 2025 : il est sur l'établissement.
        // Une transformation complète la fiche posée par l'immatriculation secondaire au lieu d'en créer une.
        var inscritPm = new Dictionary<string, object?>
        {
            ["EstAssocieUnique"] = Coche(S(EtapeEntreprise, ChampAssocieUnique)), ["EstSansDuree"] = false,
            // Un transfert n'écrit que l'expiration, comptée de l'immatriculation d'origine (INSPM_DUREE vide : 262 des 262 B1_T, 120 des 120 D1_T).
            ["Duree"] = donneesTransfert is null || transformation ? (short)duree : null,
            ["DateExpiration"] = (transformation ? immat!.Value : donneesTransfert?.ImmatOrigine ?? immat!.Value).AddYears(duree),
            ["ClotureStatutaire"] = cloture?.ToString("ddMM", CultureInfo.InvariantCulture), ["EstDissoute"] = false, ["PublicationBodacc"] = publication,
            ["EstEconomieSociale"] = Coche(S(EtapeEntreprise, ChampEss)), ["ChoixStatuts"] = typeStatuts,
        };
        if (capital is not null || variable)
            foreach (var (colonne, valeur) in new (string, object?)[] { ("MonnaieCapital", monnaie), ("MontantCapital", capital), ("EstCapitalVariable", variable), ("CapitalMinimum", capitalMinimum) })
                inscritPm[colonne] = valeur;
        if (secondaire is { AInscrit: true })
            await geste.EcrireAsync($"UPDATE rcs.DossierMorale SET {string.Join(", ", inscritPm.Keys.Select(k => $"{k} = @{k}"))} WHERE IdDossier = @dossier", ct,
                [.. inscritPm.Select(v => new SqlParameter("@" + v.Key, v.Value ?? DBNull.Value)), new SqlParameter("@dossier", idDossier)]);
        else await PersonnesRcs.InscrireAsync(geste, "rcs.DossierMorale", idDossier, inscritPm, ct);

        // Les activites : celle du dossier (RPAC_1C) et celle de l'etablissement principal (RAEE_1C). Ni l'une ni l'autre n'est « permanente »
        // (0 pour les 4 500 activités d'EPM des B1_C, B1_T, D1 et D1_T de RIG_DEV depuis 2025) : c'est l'établissement qui l'est.
        // Celle de l'établissement peut différer de l'objet de la société (2 868 des 4 500 EPM : ACTIVITE_IDEM 0) ; l'annonce publie celle de l'établissement.
        // « Identique » (ACTIVITE_IDEM) dit ce que l'agent a fait, pas ce que valent les textes : 1 037 des 2 667 EPM au même texte que l'objet le portent à 0,
        // l'activité ayant été saisie (ou envoyée par le guichet unique) des deux côtés (B1_C et D1 validées depuis 2025).
        var activiteIdentique = S(EtapeActivite, ChampActiviteEtablissement).Length == 0;
        var activiteEtab = NulSiVide(S(EtapeActivite, ChampActiviteEtablissement)) ?? activite;
        Dictionary<string, object?> Activite(bool deLInscrit) => new()
        {
            ["ActiviteDeclaree"] = deLInscrit ? activite : activiteEtab, ["NatureActivite"] = deLInscrit ? null : natureActivite, ["CodeNaf"] = naf, ["EstAmbulante"] = !deLInscrit && Coche(S(EtapeActivite, ChampAmbulante)),
            ["EstForaine"] = false, ["EstReglementee"] = false, ["EstPermanente"] = false, ["EstSaisonniere"] = false,
        };
        await EtablissementsRcs.AjouterActiviteAsync(geste, idDossier, null, Activite(deLInscrit: true), ct);

        // L'action du registre, son inscription, son evenement, son depot et ses actes.
        var idInscription = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.InscriptionRegistre", ct),
            new Dictionary<string, object?>
            {
                // Une transformation est une inscription modificative (M : F26/007996 de la MB2B1 D2604100459).
                ["NumeroChrono"] = chrono, ["TypeInscription"] = transformation ? "M" : "I", ["DateFormalite"] = geste.Maintenant,
                ["EstEnvoyeeInpi"] = true, ["EtatInpi"] = "0",
            }), ct);
        var idDepot = await InsererAsync(geste, "rcs.Depot", "Id", new Dictionary<string, object?>
        {
            ["NumeroDepot"] = numDepot, ["DateDepot"] = jour, ["CategorieDepot"] = "A", 
            ["EstSaisieSimplifiee"] = true, ["EstEnvoyeInpi"] = demande.Inpi,
            // Gratuit pour une création (3 392 B1_C et 1 510 D1 sur 1 511), pas pour un transfert (263 B1_T et 119 D1_T sur 120).
            ["EstGratuit"] = demande.Inpi && !transfert, 
            
        }, ct);
        int idAction;
        if (demande.IdAction is { } actionExistante)
        {
            idAction = actionExistante;
            await geste.EcrireAsync("""
                UPDATE rcs.Action SET IdDossier = @dossier, IdDepot = @depot, IdInscriptionRegistre = @inscription, EtatAction = COALESCE(NULLIF(EtatAction, ''), '1')
                WHERE Id = @id
                """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@depot", idDepot), new SqlParameter("@inscription", idInscription),
                new SqlParameter("@id", idAction));
        }
        else
            idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdDepot"] = idDepot, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee,
                ["DateArrivee"] = arrivee.Value, ["CodeProcessus"] = formalite.Code, ["EtatAction"] = "1", 
            }, ct);
        if (donneesTransfert is { } transfertEcrit)
        {
            // Le transfert (ITRCB, objet du dépôt) et l'établissement principal hors ressort (TEPMH), à la date d'effet du transfert (RIG_DEV,
            // demande D2608300013 : texte de RIG v2 repris tel quel, espace double compris).
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                // Une transformation : SEPR « Immat secondaire devient ppale du <effet> » (texte de RIG v2, MB2B1 D2604100459), objet du dépôt.
                ["IdAction"] = idAction, ["Ordre"] = (short)1,
                ["TypeEvenement"] = transformation ? EvenementTransformation : evenementPrincipal,
                ["DateEffet"] = transfertEcrit.Effet, ["EstObjetDepot"] = true,
                ["Texte"] = transformation ? $"Immat secondaire devient ppale du {transfertEcrit.Effet:dd/MM/yyyy}"
                                                           : $"Immatriculation principale d'une société {(civile ? "civile" : "commerciale")} suite à transfert du {transfertEcrit.Effet:dd/MM/yyyy}",
            }, ct);
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idAction, ["Ordre"] = (short)2, ["TypeEvenement"] = EvenementTransfertPrincipal,
                ["DateEffet"] = transfertEcrit.Effet, ["EstObjetDepot"] = false,
                ["Texte"] = $"Transfert de l'établissement  principal hors ressort d'une PM du {transfertEcrit.Effet:dd/MM/yyyy}",
            }, ct);
        }
        else
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idAction, ["Ordre"] = (short)1, ["TypeEvenement"] = evenementPrincipal, ["DateEffet"] = effetFormalite,
                ["EstObjetDepot"] = true, ["Texte"] = repris is not null ? $"{evenementFonds.Texte} du {effetFormalite:dd/MM/yyyy}" : groupement ? $"Constitution d'un GIE (création) du {effetFormalite:dd/MM/yyyy}"
                                                                             : sansActivite ? $"Constitution d'une société {(civile ? "civile" : "commerciale")} sans activité du {effetFormalite:dd/MM/yyyy}"
                                                                             : civile ? $"Constitution d'une personne morale du {effetFormalite:dd/MM/yyyy}"
                                                                             : $"Constitution d'une société commerciale par création du {effetFormalite:dd/MM/yyyy}",
            }, ct);
        // Les domiciles confidentiels (OCDOM puis SUBST, « actes occultés »), datés de l'arrivée (6920095, 6997927 ; pas du jour de la validation), après le rang 2 des bénéficiaires (7027532 de RIG_DEV) ; leurs
        // mentions au même rang. Un transfert déclare les siens au rang 3 (MBE) : 4 et 5.
        (string Code, short Rang, string Texte)[] occultations = Coche(S(EtapeDirigeants, ChampOccultation))
            ? [("OCDOM", (short)(transfert ? 4 : 3), "confidentialité des informations relatives au domicile personnel"),
               ("SUBST", (short)(transfert ? 5 : 4), "dépôt d'actes dont les mentions d'adresse personnelle sont occultées")] : [];
        foreach (var o in occultations)
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idAction, ["Ordre"] = o.Rang, ["TypeEvenement"] = o.Code, ["DateEffet"] = arrivee,
                ["EstObjetDepot"] = true, ["Texte"] = $"{o.Texte} du {arrivee:dd/MM/yyyy}",
            }, ct);
        var ordre = 0;
        // Une transformation dépose les statuts mis à jour (STMJ « Statuts mis à jour du 22/12/2025 », acte 1 du dépôt A2026/003358 de la MB2B1
        // D2604100459 de RIG_DEV), pas les statuts constitutifs.
        // Un transfert de même (STMJ : 259 des 262 B1_T, 119 des 120 D1_T), avec la liste des sièges antérieurs.
        foreach (var (abrege, libelle, date) in new[] { transfert ? ("STMJ", "Statuts mis à jour", statuts) : ("STC", "Statuts constitutifs", statuts),
                                                     ("BANQ", "Attestation de dépôt des fonds", fonds),
                                                     ("LSOU", "Liste des souscripteurs", souscripteurs),
                                                     ("LSSA", "Liste des sièges sociaux antérieurs", siegesAnterieurs) })
            if (date is { } dt)
                await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
                {
                    ["IdDepot"] = idDepot, ["Ordre"] = ++ordre, ["TypeActe"] = abrege, ["Nombre"] = "1", ["DateActe"] = dt,
                    ["Description"] = $"{libelle} du {dt:dd/MM/yyyy}", ["EstCommandable"] = true,
                }, ct);
        foreach (var acte in autresActes)
            await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
            {
                ["IdDepot"] = idDepot, ["Ordre"] = ++ordre, ["TypeActe"] = acte.Abrege, ["Nombre"] = "1", ["DateActe"] = acte.Date,
                ["Description"] = acte.Description, ["EstCommandable"] = true, ["FormePiece"] = acte.Type.Forme, ["NatureActe"] = acte.Type.Nature,
            }, ct);
        // La mention de la création (CCREB) ; celles du transfert (ITRCB, puis TEPPM pour l'établissement principal hors ressort), diffusables (RIG_DEV).
        // Une transformation : SEPR non diffusable, puis TEPPM diffusable, numérotées à la suite des mentions du dossier (18 et 20 pour le dossier
        // 178622 de RIG_DEV, qui en portait 17).
        var ordreMentions = secondaire is null ? (short)0 : await DerniereMentionAsync(geste, idDossier, ct);
        IEnumerable<(string Code, short Ordre, bool Diffusable)> mentions = donneesTransfert is null
            ? new[] { (evenementPrincipal, (short)1, false) }
            : transformation ? new[] { (EvenementTransformation, (short)(ordreMentions + 1), false), (MentionTransfertPrincipal, (short)(ordreMentions + 2), true) }
            : new[] { (evenementPrincipal, (short)1, true), (MentionTransfertPrincipal, (short)2, true) };
        // Les observations de l'agent suivent la mention de l'immatriculation, et précèdent celle des bénéficiaires, puis les domiciles confidentiels : les 106
        // noms de domaine (NODET) sont avant BEF ; AIRM et AAAAC l'un ou l'autre selon l'étape saisie d'abord (419 avant, 373 après, B1_C et D1 depuis 2025).
        var rangObservations = transfert && declareBe ? ordreMentions + 3 : mentions.Max(m => m.Ordre);
        var jetons = new Dictionary<string, string>
        {
            ["[ADR_SIEGE]"] = await AdresseSurUneLigneAsync(geste, siege, ct), ["[ADR_PRI]"] = await AdresseSurUneLigneAsync(geste, adresseEpm, ct),
            ["[ADR_ETAB_TRAN]"] = await AdresseSurUneLigneAsync(geste, adresseEpm, ct), ["[DATE_EFFET]"] = DateMention(donneesTransfert?.Effet ?? effetFormalite),
        };
        if (donneesTransfert is { } origine)
        {
            jetons["[ADR_SIEGE_ANC]"] = string.Join(" ", origine.AncienSiege.Voie, origine.AncienSiege.CodePostal, origine.AncienSiege.Commune);
            jetons["[GREFFE_SIEGE_TRA]"] = await NomGreffeAsync(geste, origine.Greffe, ct);
        }
        // « Occultation de l'adresse du dirigeant » chacun (TexteOccultation) ; les actes confidentiels, par leur rang et leur libellé.
        jetons["[TEXTE_OCCULTATION]"] = string.Concat(dirigeants.Select(d => $"\r\nOccultation de l'adresse du dirigeant {NomOccultation(d.Nom, d.Prenoms, d.NomUsage)}"));
        var confidentiels = string.Join(". Dépôt substitué n°", autresActes.Where(a => a.Type.Nature is not null).Select((a, n) => $"{n + 1} {a.Description.ToLowerInvariant().Replace("(confidentiel)", "confidentiel", StringComparison.Ordinal)}"));
        foreach (var (codeMention, ordreMention, diffusable) in mentions)
            await EcrireMentionAsync(geste, idDossier, idAction, codeMention, ordreMention, diffusable, chrono, jour, jetons,
                transformation && codeMention == EvenementTransformation ? $"Transfert du siège social :\r\nAncien siège social :  {jetons["[ADR_SIEGE_ANC]"]}\r\nNouveau  siège social :  {jetons["[ADR_SIEGE]"]}\r\nà compter du {jetons["[DATE_EFFET]"]}" : null, ct);
        foreach (var (o, n) in observations.Select((o, n) => (o, n + 1)))
            await EcrireMentionAsync(geste, idDossier, idAction, o.Code, rangObservations + n, o.Diffusee, chrono, jour, null, o.Texte, ct);
        foreach (var o in occultations)
            await EcrireMentionAsync(geste, idDossier, idAction, o.Code, ordreMentions + observations.Count + o.Rang, false, chrono, jour,
                new Dictionary<string, string>(jetons) { ["n° [*]"] = confidentiels.Length > 0 ? $"n°{confidentiels}." : "n°1." }, null, ct);

        // Le siege et l'etablissement principal (ETB_SIEGE, ETB_PCPEC), a l'adresse du siege.
        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
        int? adresseCedant = null;
        foreach (var principal in sansActivite ? new[] { false } : [false, true])
        {
            var idEtablissement = await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdAdresse"] = principal ? adresseEpm : siege, ["IdActionOuverture"] = idAction, ["Ordre"] = 1,
                // Le NIC : saisi ou repris ; à défaut, celui du premier établissement pour une création, aucun sinon (SPM 522243 et EPM 522245, sans NIC).
                // fix-ok: cause mesurée (lot 3 du plan-9ec7f16d, 22/12/2026) -- « 00011 » était écrit en dur : le dernier chiffre est la clé du SIRET, 586
                // seulement des 6 030 établissements des B1_C de RIG_DEV portent 00011 ; un transfert ne le porte jamais (478 sur 478).
                ["TypeAdresse"] = principal ? "EPM" : "SPM", ["EstActiviteIdentique"] = principal && activiteIdentique, ["AvecSalarie"] = principal && Coche(S(EtapeSiege, ChampSalaries)), ["Nic"] = (principal ? NulSiVide(S(EtapeSiege, ChampEtabNic)) : null) ?? nic ?? (transfert ? null : PremierNic(siren)),
                ["EstAdresseIdentique"] = false, ["EstCommercial"] = !(principal && civile), ["EstSupprime"] = false, ["CodeGreffe"] = greffe,
                // L'état CFE : « O » (ouverture) pour une création (6 253 des 6 586 SPM et EPM des B1_C de RIG_DEV depuis 2025), vide pour un
                // transfert, dont l'établissement vient d'un autre greffe (494 des 520 des B1_T).
                ["Etat"] = transfert ? null : "O", ["Categorie"] = etabAilleurs is not null ? principal ? "EP" : "S" : sansActivite ? "S" : "SEP",
                ["NumeroInfogreffe"] = principal ? 2 : 1,
                ["DateDebut"] = principal ? debut : null,
                ["OrigineFonds"] = principal ? repris?.Origine ?? "C" : null, ["ModeExploitation"] = principal ? repris is { Location: true } ? "LG" : "D" : null,
                ["StatutLocal"] = principal ? null : statutLocal, ["Domiciliataire"] = principal ? null : domiciliataire,
                ["SirenDomiciliataire"] = principal ? null : sirenDomiciliataire, ["GreffeDomiciliataire"] = principal || domiciliataire is null ? null : greffe,
                ["DateDomiciliation"] = principal ? null : domiciliation,
                ["Enseigne"] = principal ? NulSiVide(S(EtapeSiege, ChampEnseigne)) : null,
                ["NomCommercial"] = principal ? NulSiVide(S(EtapeEntreprise, ChampNomCommercial)) : null,
            }, ct);
            if (principal) await EtablissementsRcs.AjouterActiviteAsync(geste, idDossier, idEtablissement, Activite(deLInscrit: false), ct);
            if (principal && repris is not null) adresseCedant = await EcrireFondsAsync(geste, repris, idDossier, idEtablissement, ct);
        }

        // Le transfert (B1_T) : l'ancien siège (ASM) et l'ancien établissement principal (AEPM), établissements du greffe d'origine supprimés par le
        // transfert (ordre 100001, clôturés par l'action d'arrivée). Aucune immatriculation hors ressort : RIG v2 n'en écrit pas pour le siège
        // transféré (255 des 263 B1_T de RIG_DEV depuis 2025, les 8 autres une B2 d'établissement secondaire ; relevé du 09/12/2026).
        // RIG_DEV, demande D2608300013 : ASM et AEPM à la même adresse, au greffe d'origine.
        if (donneesTransfert is { } tr)
        {
            var adresseAncien = await AdresseAsync(geste, "", "", tr.AncienSiege.Voie, "", tr.AncienSiege.CodePostal, tr.AncienSiege.Commune, ct);
            var adressePrincipal = tr.AncienPrincipal == tr.AncienSiege ? adresseAncien
                : await AdresseAsync(geste, "", "", tr.AncienPrincipal.Voie, "", tr.AncienPrincipal.CodePostal, tr.AncienPrincipal.Commune, ct);
            // Une transformation n'écrit pas d'ancien siège : celui du B2 (HRM, le siège hors ressort) devient l'ancien siège AHRM, supprimé et clos
            // par l'action (441965 de RIG_DEV : AHRM 100003, état CFE T) ; l'établissement secondaire du dossier à l'adresse du nouveau siège devient
            // l'ancien établissement AEC, supprimé (451390 : AEC 100004, état CFE S), l'établissement principal EPM le remplace.
            // fix-ok: cause mesurée au banc EcransGeneresBaseCheck (lot 34, 10/12/2026, banc1.log) -- « UPDATE e ... FROM rcs.Etablissement AS e » était
            // refusé par le socle (« un écran généré n'écrit que v2.*, rec.* et commun.* (écrit : e) ») : la table visée est nommée, la jointure passe en IN.
            if (transformation)
                await geste.EcrireAsync("""
                    DECLARE @suivant int = (SELECT ISNULL(MAX(Ordre), 100000) FROM rcs.Etablissement WHERE IdDossier = @dossier AND Ordre > 100000);
                    UPDATE rcs.Etablissement SET TypeAdresse = 'AHRM', EstSupprime = 1, DateFin = @maintenant, IdActionFermeture = @action,
                           Etat = 'T', Ordre = @suivant + 1
                    WHERE IdDossier = @dossier AND TypeAdresse = 'HRM' AND EstSupprime = 0;
                    SET @suivant = (SELECT ISNULL(MAX(Ordre), 100000) FROM rcs.Etablissement WHERE IdDossier = @dossier AND Ordre > 100000);
                    UPDATE rcs.Etablissement SET TypeAdresse = 'AEC', EstSupprime = 1, DateFin = @maintenant, IdActionFermeture = @action,
                           Etat = 'S', Ordre = @suivant + 1
                    WHERE IdDossier = @dossier AND TypeAdresse = 'EC' AND EstSupprime = 0
                          AND IdAdresse IN (SELECT a.Id FROM rcs.Adresse AS a JOIN rcs.Adresse AS n ON n.Id = @siege
                                                 WHERE RTRIM(a.CodePostal) = RTRIM(n.CodePostal) AND RTRIM(a.NomVoie) = RTRIM(n.NomVoie)
                                                       AND ISNULL(RTRIM(a.NumeroVoie), '') = ISNULL(RTRIM(n.NumeroVoie), ''));
                    """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@action", idAction),
                    new SqlParameter("@siege", siege));
            foreach (var (typeAdresse, adresseEtab) in transformation ? new[] { ("AEPM", adressePrincipal) } : new[] { ("ASM", adresseAncien), ("AEPM", adressePrincipal) })
                await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = idDossier, ["IdAdresse"] = adresseEtab, ["IdActionFermeture"] = idAction, ["Ordre"] = 100001,
                    ["TypeAdresse"] = typeAdresse, ["CodeGreffe"] = tr.Greffe, ["Etat"] = "T",
                    ["Categorie"] = "SEP", ["EstSupprime"] = true, ["EstAdresseIdentique"] = false,
                    // Clos le jour de la validation, activité fermée là-bas (DESTINATION « F » : 473 des 508 ASM et AEPM des B1_T, 218 des 223 des D1_T).
                    ["EstCommercial"] = true, ["DateFin"] = geste.Maintenant, ["Destination"] = "F",
                    // L'ancien établissement principal ne garde pas d'activité là-bas (351 des 359 AEPM ; 19 des 383 ASM le disent).
                    ["Nic"] = tr.AncienNic, ["CesseActivite"] = typeAdresse == "AEPM",
                }, ct);
        }

        // Le premier exercice (REXE_PM) : limites d'AGO et de depot a cloture + 6 et + 8 mois, au dernier jour du mois si la cloture l'est
        // (ULT_DATEDEPOT.cls:158-168 : 30/09/2027 -> 31/03/2028, 31/05/2028) ; pour une forme au delai d'AGO variable (SAS), le depot se compte de l'AGO,
        // deux mois jour pour jour (ULT_DELAI_AGO.cls:43-49 : cloture 31/12, AGO 30/06, depot 30/08 et non 31/08).
        var finDeMois = cloture is { } c0 && c0.AddDays(1).Day == 1;
        DateTime Echeance(int mois) => finDeMois ? DernierJour(cloture!.Value.AddMonths(mois)) : cloture!.Value.AddMonths(mois);
        if (cloture is not null) await geste.InsererAsync("rcs.Exercice", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.Exercice", ct), new Dictionary<string, object?>
        {
            ["IdDossier"] = idDossier, ["Ordre"] = (short)1, ["TypeExercice"] = donneesTransfert is null || transformation ? "1" : "2", // 368 exercices de B1_T sur 368, 10 de D1_T sur 10. ["EstClotureDerogatoire"] = false,
            ["DateCloture"] = cloture.Value, ["EstAssembleeProrogee"] = false, ["DateLimiteAssemblee"] = Echeance(6),
            ["DateLimiteDepot"] = regleForme.AgoVariable ? Echeance(6).AddMonths(2) : Echeance(8), ["EstDepose"] = false, ["EstPrecedentRessort"] = true,
            ["EtatDca"] = "00", ["EstNonApprouve"] = false,
        }), ct);

        // Les dirigeants, leur identite, leur casier judiciaire ; la phrase BODACC de chacun.
        // L'ordre des dirigeants : une personne morale au rang saisi (la SCI dont le gérant est une société : D1 7027004 de RIG_DEV), les autres à la suite.
        var places = new SortedSet<int>(Enumerable.Range(1, dirigeants.Count + dirigeantsPm.Count));
        places.ExceptWith(dirigeantsPm.Where(d => d.Rang is not null).Select(d => d.Rang!.Value));
        int Suivante() { var place = places.Min; places.Remove(place); return place; }
        var rangsPp = dirigeants.Select(_ => Suivante()).ToList();
        var rangsPm = dirigeantsPm.Select(d => d.Rang ?? Suivante()).ToList();
        var administration = new SortedDictionary<int, string>();
        var numerosCasier = new List<string>();
        var ecrits = new List<(int Id, int Domicile)>();
        // Le code CFE du dirigeant : « N » (nouveau) pour une immatriculation, que ULT_TRDIR.cs:12-21 impose hors transfert ; « T » (transféré) pour
        // le dirigeant d'une société transférée (267 des 406 dirigeants des B1_T de RIG_DEV depuis 2025, les autres portant une modification).
        var modifDirigeantCfe = transfert ? "T" : "N";
        for (var i = 0; i < dirigeants.Count; i++)
        {
            var d = dirigeants[i];
            var domicile = await AdresseAsync(geste, "", "", d.Voie, "", d.CodePostal, d.Commune, ct, d.DomPays);
            ecrits.Add((await NommerAsync(geste, PersonnesRcs.Physique,
                AvecPrenomUsage(EtatCivil(d.Civilite, d.Nom, d.Prenoms, d.NomUsage, d.Naissance, d.Lieu, d.Departement, d.Pays, d.Nationalite, d.Piece), d.PrenomUsage), new Dictionary<string, object?>
                {
                    ["IdAdresse"] = domicile, ["IdDossier"] = idDossier, ["IdAction"] = idAction, ["Ordre"] = rangsPp[i], ["Fonction"] = d.Fonction,
                    ["ModificationCfe"] = modifDirigeantCfe, ["EngagementSociete"] = d.Engage, ["DateEffetModification"] = d.Effet, ["NumeroInfogreffe"] = rangsPp[i], ["EstAdresseOccultee"] = occultations.Length > 0,
                }, ct), domicile));
            // Seulement une fonction que RIG v2 interroge (R_FONCTIONDI_SAISIE_CASIER : un gérant oui, un associé non).
            if (await AuCasierAsync(geste, d.Fonction, ct))
            {
                var (numCasier, r5) = await NumeroAsync(geste, "RCJN", jour.Year, ct);
                if (numCasier is null) return IssueGeste.Refuser(r5!);
                numerosCasier.Add(numCasier);
                await CasiersRcs.CreerAsync(geste, await CasiersRcs.DuDirigeantAsync(geste, ecrits[^1].Id, ct), new Dictionary<string, object?>
                {
                    ["IdAction"] = idAction, ["Ordre"] = (short)numerosCasier.Count /* son rang parmi les interrogés : un associé n'en prend pas (6947900) */, ["Sexe"] = d.Civilite.StartsWith("MR", StringComparison.Ordinal) || d.Civilite == "M." ? "M" : "F",
                    ["Patronyme"] = d.Nom, ["Prenoms"] = d.Prenoms, ["NomUsage"] = d.NomUsage ?? d.Nom,
                    ["DateNaissance"] = d.Naissance, ["LieuNaissance"] = d.Lieu,
                    ["DepartementNaissance"] = d.Departement, ["PaysNaissance"] = d.Pays, ["NomPere"] = NomDuPere(d.PereNom, d.Nom), ["PrenomsPere"] = d.PerePrenoms, ["NomMere"] = d.MereNom, ["PrenomsMere"] = d.MerePrenoms, ["Etat"] = "1",
                    ["Nationalite"] = d.Nationalite, ["Numero"] = numCasier,
                    ["CreeLe"] = geste.Maintenant, ["Registre"] = "IRC",
                }, ct);
            }
            administration.Add(rangsPp[i], BodaccV2.PhraseDirigeant(await FonctionAsync(geste, d.Fonction, ct) ?? d.Fonction, d.Nom, d.Prenoms, d.NomUsage ?? d.Nom));
        }

        // Les dirigeants personnes morales (RDPM_1C) : le dirigeant, au siège, la société qu'il est (dénomination, forme, SIREN -- 411 des 419 des B1_C de
        // RIG_DEV depuis 2025) et, s'il est saisi, son représentant permanent (identité, domicile, rang 1). Numérotés après les personnes physiques.
        for (var j = 0; j < dirigeantsPm.Count; j++)
        {
            var pm = dirigeantsPm[j];
            var rang = rangsPm[j];
            await EcrirePmAsync(geste, pm, idDossier, idAction, rang, rang, modifDirigeantCfe, null, ct, occultee: occultations.Length > 0);
            // La phrase BODACC du dirigeant personne morale (PublierDirigeantPM, ULT_GERBODIMR.cls:3271), dans l'ordre des dirigeants : « représenté(e)
            // par » seulement s'il a un représentant. Celui-ci porte son nom d'usage comme une personne physique (NOM_USAGE = le patronyme).
            administration.Add(rang, BodaccV2.PhraseDirigeantPm(await FonctionAsync(geste, pm.Fonction, ct) ?? pm.Fonction, await FormeSimplifieeAsync(geste, pm.Forme, ct),
                pm.Denomination, TexteRepresentant(pm)));
        }

        // Les beneficiaires effectifs (FORMALBE « Traitement formalité BE ») : la deuxieme action B1_C (sans depot), son inscription de type B,
        // son evenement BEF « Bénéficiaire effectif du <date d'effet> » et sa mention BEF (rang 2, numero = son chronologique) ; chaque
        // beneficiaire (rcs.BeneficiaireEffectif, nouveau « N », au domicile du dirigeant qu'il est) et ses modalites de controle
        // (pourcentages total et direct en pleine propriete du capital et des droits de vote, comme 76204 et 76205).
        int? idActionBe = null;
        if (declareBe)
        {
            var idInscriptionBe = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.InscriptionRegistre", ct),
                new Dictionary<string, object?>
                {
                    ["NumeroChrono"] = chronoBe, ["TypeInscription"] = "B", ["DateFormalite"] = geste.Maintenant, ["EstEnvoyeeInpi"] = true,
                    ["EtatInpi"] = "0",
                }), ct);
            idActionBe = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdInscriptionRegistre"] = idInscriptionBe, ["NumeroArrivee"] = arriveeBe, ["DateArrivee"] = arrivee.Value,
                ["CodeProcessus"] = formalite.Code, ["EtatAction"] = "1", 
            }, ct);
            // Une création : BEF « Bénéficiaire effectif du <date> » au rang 2 (3 387 des 3 388 B1_C de RIG_DEV depuis 2025). Un transfert : MBE, sans
            // texte, au rang 3 après ITRCB et TEPMH, et sa mention MBE au même rang (ULT_7CODEBEF.cs:93-113 exclut BEF d'un B1_T ; 263 des 263 B1_T).
            var (codeBe, rangBe, texteBe) = transfert ? ("MBE", (short)3, (string?)null) : ("BEF", (short)2, $"Bénéficiaire effectif du {effetFormalite:dd/MM/yyyy}");
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idActionBe, ["Ordre"] = rangBe, ["TypeEvenement"] = codeBe,
                // La date d'effet du transfert pour MBE (377 des 380 B1_T et D1_T), celle de l'immatriculation pour BEF.
                // fix-ok: cause mesurée sur les 4 853 B1_C et D1 validées depuis 2025 (lot 23 du plan-9ec7f16d) -- la V3 datait BEF de la déclaration ; RIG v2 le date de
                // l'immatriculation, 957 fois sur 958 quand les deux diffèrent (la date de la déclaration reste sur chaque bénéficiaire).
                ["DateEffet"] = donneesTransfert?.Effet ?? effetFormalite,
                ["EstObjetDepot"] = true, ["Texte"] = texteBe,
            }, ct);
            await EcrireMentionAsync(geste, idDossier, idActionBe.Value, codeBe, ordreMentions + rangBe + (transfert ? 0 : observations.Count), false, chronoBe!, jour, null, null, ct);
            for (var iBe = 0; iBe < beneficiaires.Count; iBe++)
            {
                var b = beneficiaires[iBe];
                var parts = detentions.GetValueOrDefault(iBe) ?? [];
                var adresseBe = b.Dirigeant is { } k2 ? ecrits[k2].Domicile : await AdresseAsync(geste, "", "", b.Voie!, "", b.CodePostal!, b.Commune!, ct, b.PaysAdresse);
                // Le dirigeant qu'il est : la meme personne, sous le meme nom. Sinon une personne a lui.
                var identite = b.Dirigeant is { } k3 ? await IdentiteDirigeantAsync(geste, ecrits[k3].Id, ct)
                    : await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
                    {
                        ["Civilite"] = b.Civilite, ["Patronyme"] = b.Nom, ["Prenoms"] = b.Prenoms, ["NomUsage"] = b.NomUsage ?? b.Nom, ["DateNaissance"] = b.Naissance,
                        ["LieuNaissance"] = b.Lieu, ["DepartementNaissance"] = b.Departement, ["PaysNaissance"] = b.Pays, ["Nationalite"] = b.Nationalite,
                    }, ct, entreprise: false);
                await geste.InsererAsync("rcs.BeneficiaireEffectif", "Id", new Dictionary<string, object?>(LigneModalites(b.Capital, b.Votes, parts, b.DecideEnAssemblee))
                {
                    ["IdDossier"] = idDossier, ["IdIdentite"] = identite, ["IdAdresse"] = adresseBe, ["IdDirigeant"] = b.Dirigeant is { } k4 ? ecrits[k4].Id : null,
                    ["DateEffet"] = b.Effet ?? dateEffet, ["TypeModification"] = "N", ["CreeLe"] = geste.Maintenant,
                }, ct);
            }
        }

        // La demande validee (ses numeros « chrono-depot », comme RIG_DEV : « F26/009854-A2026/004017 »), avec son affaire, et son lien a
        // l'action des beneficiaires (IdActionSecondaire, DEMANDE.DMND_ID_ACTION_2 de RIG v2 : ULT_7FORMALBE.cs:413 ; 3 359 des 3 361 B1_C validees de RIG_DEV depuis 2025, que
        // l'archivage GED de la liasse des beneficiaires et l'etat INPI relisent : ArchivageLiasse.cs:252, ULT_JINPI_ETAT.cs:42).
        var idAffaire = await AffaireAsync(geste, demande, ct);
        await ModifieeAsync(geste, demande.Id, ct);
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, NumeroIndicatif = @gestion, Numeros = LEFT(@numeros, 128), ValideeLe = @maintenant,
                   Nom = CASE WHEN NULLIF(LTRIM(RTRIM(Nom)), '') IS NULL THEN LEFT(@nom, 255) ELSE Nom END
            WHERE Id = @id;
            {DemandesRcs.Lier("IdDossier", "@dossier")}{DemandesRcs.Lier("IdAction", "@action")}{DemandesRcs.Lier("IdActionSecondaire", "@action2", garder: true)}
            """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@action", idAction), new SqlParameter("@gestion", gestion),
            new SqlParameter("@numeros", $"{chrono}-{numDepot}"), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", denomination),
            new SqlParameter("@action2", System.Data.SqlDbType.Int) { Value = (object?)idActionBe ?? DBNull.Value }, new SqlParameter("@id", demande.Id));
        // L'arrivee, la categorie et la ligne du rapport general de la demande (« V »).
        var refusRapport = await RapportAsync(geste, demande.Id, demandeNeuve, "V", formalite.Code, ct);
        if (refusRapport is not null) return IssueGeste.Refuser(refusRapport);
        // La reponse a la reclamation : sa date de reception, ses motifs survenus.
        if (evenementEnAttente is { } evenementRepondu)
            await ReclamationRefusV2.ReceptionAsync(geste, evenementRepondu, reception!.Value, survenus: true, ct);

        // La facture preparee (RCSIMPMC1 puis 9VALCLI), les editions « lot un », l'annonce BODACC.
        var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
            new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);
        if (demande.Etat == "N" && evenementEnAttente is { } evenementReclame)
            await FraisReclamationAsync(geste, evenementReclame, facture.Articles, ct);
        // Le passage CFE (RM0), relie a l'action ; « Le mandataire » est le client facture (ULT_COPIADRSIG.cls:154-189).
        string? comptePassage = null;
        if (passageCfe is not null)
        {
            var (ecrit, refusPassage) = await PassageCfeV2.EcrireAsync(geste, passageCfe, demande.Id, idAction, idDossier, denomination, facture.Facture.Client, ct);
            if (ecrit is null) return IssueGeste.Refuser(IssueGeste.Champ(PassageCfeV2.Etape, PassageCfeV2.ChampCentre, refusPassage!));
            comptePassage = ecrit;
        }
        var editions = new List<string>();
        foreach (var (code, ordreEdition, nombre, sceau, bac, sans, libelle) in Editions(donneesTransfert is not null, transformation, civile))
            if (!Coche(Saisi(geste, EditionsRcsV2.Etape, sans)))
            {
                // La notification part tout de suite au greffe de l'ancien siège, sur une face (ANOTIF_1_IMP non différée, règle NOTIF_IG : 263 B1_T sur
                // 263, 120 D1_T sur 120, 35 MB2B1 sur 35).
                var notification = donneesTransfert is not null && code == EditionNotification;
                var idLigne = await LignesEditionV2.AjouterAsync(geste, demande.Id, code, ordreEdition, null, sceau, ct, nombre, bac, rectoVerso: !notification, differe: !notification);
                if (notification) await NotificationGreffeAsync(geste, idLigne, ct);
                if (!editions.Contains(libelle)) editions.Add(libelle);
            }
        if (!Coche(Saisi(geste, EditionsRcsV2.Etape, SansKbis)) && await KbisAncienExploitantAsync(geste, repris, demande.Id, greffe, ct) is { } kbisAncien) editions.Add(kbisAncien);
        // Le Kbis XML regenere sans Kbis edite, si la saisie du moteur porte l'ULT 3MAJKBIS (MessagesBatchV2.KbisApresValidationAsync, lot 51).
        var (kbis, refusKbis) = await MessagesBatchV2.KbisApresValidationAsync(geste, demande.Id, demande.Numero, idDossier, ct);
        if (refusKbis is not null) return IssueGeste.Refuser(refusKbis);
        if (kbis is not null) editions.Add(KbisXmlDemande);
        BodaccV2.Annonce? annonceEcrite = annonce is null ? null : annonce with
        {
            Etat = BodaccV2.AEnvoyer, StatutRcs = formalite.TypeRcs[..1], Denomination = denomination.Length > 200 ? denomination[..200] : denomination, Forme = forme,
            Sigle = NulSiVide(S(EtapeEntreprise, ChampSigle)), AdresseSiege = siege, CodeGreffe = greffe,
        };
        // Une annonce ITRCB publie le transfert, la dénomination et le siège (ULT_GERBODIMR.cls:1295-1298) : ni capital, ni activité, ni dirigeants.
        // Une annonce SEPR (transformation) est une modification : « Nouveau siège. », la dénomination, la forme, le sigle et l'adresse du siège.
        var annonceFonds = annonceEcrite is null || repris is null ? default : await AnnonceFondsAsync(geste, repris, transfert, adresseEpm, adresseCedant, siege, ct);
        int? idAnnonce = annonceEcrite is null ? null : transformation
            ? await BodaccV2.EcrireModificationAsync(geste, annonceEcrite, idAction, new BodaccV2.Modification("Nouveau siège.", null, null, false, siege, []), ct)
            : await BodaccV2.EcrireImmatriculationAsync(geste, annonceEcrite, idAction,
                donneesTransfert is null ? new BodaccV2.Immatriculation(capital, monnaie, variable, sansActivite ? null : activiteEtab, sansActivite ? null : debut, [.. administration.Values], NulSiVide(S(EtapeEntreprise, ChampNomCommercial)))
                                         : new BodaccV2.Immatriculation(null, null, false, null, repris is null ? null : debut, []),
                ct, repris is not null ? annonceFonds.Texte : sansActivite ? "Cette société n'exerce aucune activité." : donneesTransfert is null ? null : DescriptifTransfert, fonds: annonceFonds.Fonds);

        var message = (transformation
                          ? $"Transformation enregistrée dans la base du greffe : l'immatriculation secondaire {FormeLigne.NumeroGestion(gestion)} de {denomination} " +
                            $"(SIREN {FormeLigne.Siren(siren)}) devient principale (B1), "
                          : $"Immatriculation enregistrée dans la base du greffe : dossier {FormeLigne.NumeroGestion(gestion)} de {denomination} " +
                            $"(SIREN {FormeLigne.Siren(siren)}), ") +
                      $"demande {demande.Numero} validée, arrivée {numArrivee}, inscription {chrono}, dépôt {numDepot}, " +
                      $"{dirigeants.Count + dirigeantsPm.Count} dirigeant{(dirigeants.Count + dirigeantsPm.Count > 1 ? "s" : "")}" +
                      (dirigeantsPm.Count > 0 ? $" dont {dirigeantsPm.Count} personne{(dirigeantsPm.Count > 1 ? "s" : "")} morale{(dirigeantsPm.Count > 1 ? "s" : "")}" +
                                                (dirigeantsPm.Any(d => d.Representant is not null)
                                                    ? $" (représentant permanent : {string.Join(", ", dirigeantsPm.Where(d => d.Representant is not null).Select(d => $"{d.Representant!.Civilite} {d.Representant.Nom} {d.Representant.Prenoms}"))})"
                                                    : "") : "") +
                      (numerosCasier.Count > 0 ? $" (casier judiciaire à interroger : {string.Join(", ", numerosCasier)})" : "") +
                      (declareBe ? $", {beneficiaires.Count} bénéficiaire{(beneficiaires.Count > 1 ? "s" : "")} effectif{(beneficiaires.Count > 1 ? "s" : "")} " +
                                   $"(arrivée {arriveeBe}, inscription {chronoBe})" : "") +
                      $" ; {facture.Message()} ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; " +
                      $"{(annonceEcrite is null ? publication == "6" ? "aucune annonce BODACC (associé unique dirigeant, société dispensée)" : "aucune annonce BODACC (société non publiée)" : BodaccV2.Message(annonceEcrite))}{(comptePassage is null ? "" : $" ; {comptePassage}")}. {NonRepris}" + (transfert ? " " + NonReprisTransfert : "") +
                      (transformation ? " " + NonReprisTransformation : "");
        if (avertissements.Count > 0) message += " Attention : " + string.Join(" ", avertissements);
        return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("dossier", $"le dossier RCS {FormeLigne.NumeroGestion(gestion)}", idDossier.ToString(CultureInfo.InvariantCulture),
                transformation ? "a modifie" : "a cree", null,
                new { Gestion = gestion, Siren = siren, Denomination = denomination, Forme = forme, Demande = demande.Numero, Arrivee = numArrivee,
                      Chrono = chrono, Depot = numDepot, Dirigeants = dirigeants.Select(d => $"{d.Fonction} {d.Nom} {d.Prenoms}").ToArray(),
                      DirigeantsPm = dirigeantsPm.Select(d => $"{d.Fonction} {d.Denomination}" +
                                                              (d.Representant is { } rp ? $" (représentant {rp.Nom} {rp.Prenoms})" : "")).ToArray(),
                      Beneficiaires = beneficiaires.Select(b => b.Dirigeant is { } k ? $"{dirigeants[k].Nom} {dirigeants[k].Prenoms}" : $"{b.Nom} {b.Prenoms}").ToArray(),
                      ArriveeBeneficiaires = arriveeBe, ChronoBeneficiaires = chronoBe }),
            .. facture.Traces(idClientCree),
            .. (annonceEcrite is null || idAnnonce is not { } numeroAnnonce ? Array.Empty<TraceGeste>() :
            [
                new TraceGeste("dossier", $"l'annonce BODACC {annonceEcrite.Type} du dossier {FormeLigne.NumeroGestion(gestion)}", numeroAnnonce.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { annonceEcrite.Type, annonceEcrite.Etat, Action = idAction }),
            ]),
        ]);
    }

    /// <summary>
    /// LA RECLAMATION, LA MISE EN ATTENTE ET LE REFUS d'une immatriculation (voir l'en-tete, « CE QU'ECRIT UNE DECISION ») : la formalite
    /// n'est pas enregistree ; la demande passe reclamee (N), en attente (W) ou refusee (O), avec son evenement attendu, son motif, sa lettre
    /// et, pour un refus, sa facture et sa lettre recommandee.
    /// </summary>
    /// <param name="formalite">La formalité décidée : son code (B1_C, B1_T, A1_C) est celui de la demande créée, de son action et de son rapport.</param>
    /// <param name="denomination">Le nom de la formalité : la dénomination saisie d'une société, le nom saisi d'un commerçant, sinon celui de la
    /// demande reçue sans son numéro de liaison ; vide, <paramref name="champNom"/> passe en rouge.</param>
    /// <param name="commentaire">Le commentaire du premier titre de la facture d'un refus (« PM <dénomination> », « PP <nom> »).</param>
    private static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, DemandeRecue? demande, Formalite formalite, string denomination,
                                                        (string Etape, string Champ) champNom, string commentaire, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        var jour = geste.Maintenant.Date;
        // Le motif (G5MTF1 : CODE_MOTIF ouvert aux reclamations RCS, R_CODEMOTIF_RCS_RECL, ou aux refus, R_CODEMOTIF_RCS_REF).
        var (motif, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, "EstReclamationRegistre", "EstRefusRegistre", ct, attenteAdmise: true);
        var erreurs = new List<ChampEnErreur>(erreursMotif);
        var decision = ReclamationRefusV2.Decision(geste);
        var (refus, attente) = (decision == ReclamationRefusV2.Refuser, decision == ReclamationRefusV2.Attendre);
        var etat = refus ? "O" : attente ? "W" : "N";
        if (denomination.Length == 0)
            erreurs.Add(IssueGeste.Champ(champNom.Etape, champNom.Champ, Obligatoire($"{champNom.Etape} › {champNom.Champ}")));
        // La date d'arrivee : saisie, sinon celle de la demande recue ; obligatoire pour une formalite neuve du guichet.
        DateTime? arrivee = demande?.Creation?.Date;
        if (S(EtapeDemande, ChampArrivee) is { Length: > 0 } texteArrivee)
        {
            if (Date(texteArrivee) is { } lue) arrivee = lue.Date;
            else erreurs.Add(IssueGeste.Champ(EtapeDemande, ChampArrivee, $"« {EtapeDemande} › {ChampArrivee} » : date illisible ({texteArrivee})."));
        }
        else if (arrivee is null) erreurs.Add(IssueGeste.Champ(EtapeDemande, ChampArrivee, Obligatoire($"{EtapeDemande} › {ChampArrivee}")));
        if (arrivee > jour) erreurs.Add(IssueGeste.Champ(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour."));
        // La date de reception de la reponse a une reclamation (une nouvelle reclamation, ou un refus, apres elle).
        var evenement = demande is null ? null : await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenementAttendu, ct);
        var reclamee = evenement is { } ev && await ReclameeAsync(geste, ev, ct);
        // La lettre d'un refus : l'une des trois notifications de refus de RIG v2 (MODELE_LI_EDITION ARECRET22, 23, 24), choisie selon la
        // raison du refus. Mesure sur les 158 refus de B1_C de RIG_DEV depuis 2025 : « réclamation non régularisée » (23) suit toujours une
        // réclamation (94 sur 94), « non-conformité (direct) » (24) jamais (7 sur 7), « demande du client » (22) l'une ou l'autre (49 et 8).
        var lettre = S(EtapeReclamation, ChampLettreRefus);
        var sansLettreRefus = Coche(S(EditionsRcsV2.Etape, SansLettre));
        // La copie CFE de la lettre (ChampCopieCfe) : seulement avec la lettre d'un refus.
        var copieCfe = Coche(S(EtapeReclamation, ChampCopieCfe));
        if (copieCfe && (!refus || sansLettreRefus))
            erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampCopieCfe, refus
                ? $"La copie au CFE est celle de la lettre de refus : décochez « {SansLettre} » à l'étape « {EditionsRcsV2.Etape} », ou décochez la copie."
                : $"La copie au CFE accompagne la lettre d'un refus : décochez-la pour « {decision} »."));
        if (!refus && lettre.Length > 0)
            erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus, $"La lettre de refus ne sert qu'à un refus : videz-la pour « {decision} »."));
        else if (refus && !sansLettreRefus)
        {
            if (lettre.Length == 0)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"La lettre de refus est obligatoire : « {LettreNonRegularisee} », « {LettreNonConformite} » ou « {LettreDemandeClient} » (les notifications de refus de RIG v2)."));
            else if (lettre is not (LettreNonRegularisee or LettreNonConformite or LettreDemandeClient))
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"« {lettre} » n'est pas une lettre de refus : « {LettreNonRegularisee} », « {LettreNonConformite} » ou « {LettreDemandeClient} »."));
            else if (lettre == LettreNonRegularisee && !reclamee)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"« {LettreNonRegularisee} » notifie le refus d'une demande réclamée : celle-ci ne l'a jamais été. Choisissez « {LettreNonConformite} » ou « {LettreDemandeClient} »."));
            else if (lettre == LettreNonConformite && reclamee)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"« {LettreNonConformite} » notifie un refus direct, sans réclamation : cette demande a été réclamée. Choisissez « {LettreNonRegularisee} » ou « {LettreDemandeClient} »."));
        }
        DateTime? reception = null;
        if (S(EtapeReclamation, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
        {
            if (evenement is null)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    "La demande n'est ni en réclamation ni en attente : la date de réception ne sert qu'à la réponse à une réclamation."));
            else if (Date(texteReception) is not { } lue || lue.Date > jour)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
            else reception = lue.Date;
        }
        // Un refus se facture (RCSIMPMCR1 : 158 refus de B1_C sur 158 factures depuis 2025 dans RIG_DEV) : le client est obligatoire. Une
        // reclamation ou une attente ne se facture pas a sa saisie (aucune facture pour la demande reclamee 7035482) : ses frais le sont avec
        // le refus ou la validation qui suit ; son client devient le client d'expedition de la demande (DMND_ID_CLIENT_EXPEDITION, que la
        // lettre de reclamation lit : ULT_7FACTRECLM.cs:22-24).
        var client = S(FacturationV2.Etape, FacturationV2.ChampClient);
        if (refus && client.Length == 0)
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                "Le client à facturer est obligatoire : un refus d'immatriculation est facturé (décision de refus, avec la réclamation qui l'a précédé)."));
        if (!refus && Facturation.Skip(2).FirstOrDefault(c => S(FacturationV2.Etape, c).Length > 0) is { } champFacture)
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, champFacture,
                $"{(attente ? "Une mise en attente" : "Une réclamation")} n'est pas facturée à sa saisie : ses frais le sont avec le refus ou la validation qui suit. Videz ce champ."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // La facture du refus, preparee avant toute ecriture : les frais de la reclamation (REJETRCS : le titre RCREJ, « PM <denomination> »),
        // puis la decision de refus (RCSIMPMCR1 : le titre RCRET) -- chaque titre avec sa composition (TraiterCodeTitre : 26-1, 806 LRAR, 26-9
        // pour la facture 26-018077 du refus D2607700107 de RIG_DEV). Le client de la lettre d'une reclamation ou d'une attente.
        var entite = new DepotsRcsV2.EntiteRcs(true, 0, "", formalite.TypeRcs, false, formalite.PersonnePhysique, denomination, null);
        FacturationV2.Preparation? facturation = null;
        FacturationV2.ClientChoisi? clientLettre = null;
        if (refus)
        {
            // Le titre RCREJ en quantite le nombre de reclamations (refus B1_T D2605400965 : 24-RCREJ x 4 « PM RDD IMMOBILIER » et 24-1 x 4).
            // La decision de refus d'une B1_T ou d'une A1_C (RCSIMPMTR1, RCSIMPPR) ne facture que l'acte de greffe et la LRAR de la composition
            // du titre RCRET, pas l'avis (le 9) qu'une B1_C porte : refus B1_T D2605400965 (24-RCRET, 24-1, 806) et refus A1_C D2607900022
            // (26-RCRET « PP  », 26-1, 806) de RIG_DEV, contre 26-RCRET, 26-1, 806, 26-9 au refus B1_C D2607700107. Les articles qui suivent un
            // titre lui sont lies (Facture.SaveArticleUtilise), comme sa composition.
            List<FacturationV2.ArticleDemande> decisionRefus = formalite.RefusAvecAvis
                ? [new("21-RCRET", 1, reclamee ? null : commentaire)]
                : [new("21-RCRET", 1, reclamee ? null : commentaire) { TraiterCodeTitre = false }, new("21-1", 1), new("806", 1)];
            List<FacturationV2.ArticleDemande> articles = reclamee
                ? [.. FraisReclamations(await NombreReclamationsAsync(geste, evenement!.Value, ct), commentaire), .. decisionRefus]
                : decisionRefus;
            var (preparee, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, formalite.Code, articles, arrivee!.Value, demande?.Inpi ?? false, ct);
            if (preparee is null) return refusFacturation!;
            facturation = preparee;
        }
        else if (client.Length > 0)
        {
            var (lu, expedition, refusClient) = await FacturationV2.ClientsAsync(geste, entite, formalite.Code, ct);
            if (lu is null) return refusClient!;
            clientLettre = expedition ?? lu;
        }

        // ------------------------------------------------ LES ECRITURES (9RMJ21 « rejet attendre formalité » : R9NSQ, R9DARACT)
        // La demande : la demande recue, ou celle d'une formalite neuve du guichet, creee ici comme son arrivee dans RIG v2 (Demande.cs:493) ;
        // son action du registre, celle de l'arrivee, sinon creee avec son numero RA1 (R9DARACT « enregistrer action rcs sur attente » : l'action
        // 1550492 de la demande reclamee 7035482, sans dossier, etat 1).
        var demandeNeuve = demande is null;
        if (demande is null)
        {
            var (creee, refusCreation) = await CreerDemandeAsync(geste, formalite.Code, etat, ct);
            if (creee is null) return IssueGeste.Refuser(refusCreation!);
            demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false, Code: formalite.Code);
        }
        string? numArrivee = null;
        var idAction = demande.IdAction;
        if (idAction is null)
        {
            var (numero, refusNumero) = await NumeroAsync(geste, "RA1", arrivee!.Value.Year, ct);
            if (numero is null) return IssueGeste.Refuser(refusNumero!);
            numArrivee = numero;
            idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["NumeroArrivee"] = numero, ["DateArrivee"] = arrivee.Value, ["CodeProcessus"] = formalite.Code, ["EtatAction"] = "1",
                
            }, ct);
        }
        int? idExpedition = null;
        if (clientLettre is not null) idExpedition = (await FacturationV2.ClientAsync(geste, clientLettre, ct)).Id;
        await geste.EcrireAsync("""
            UPDATE rcs.Demande SET Etat = @etat, EstEnCours = 0, IdClientExpedition = ISNULL(@expedition, IdClientExpedition),
                   Nom = CASE WHEN NULLIF(LTRIM(RTRIM(Nom)), '') IS NULL THEN LEFT(@nom, 255) ELSE Nom END
            WHERE Id = @id
            """, ct, new SqlParameter("@etat", etat), new SqlParameter("@nom", denomination),
            new SqlParameter("@expedition", System.Data.SqlDbType.Int) { Value = (object?)idExpedition ?? DBNull.Value }, new SqlParameter("@id", demande.Id));
        await DemandesRcs.LierAsync(geste, demande.Id, ct, ("IdAction", idAction));
        // L'arrivee, la categorie et la ligne du rapport general de la demande, close a son etat (N, W ou O).
        var refusRapport = await RapportAsync(geste, demande.Id, demandeNeuve, etat, formalite.Code, ct);
        if (refusRapport is not null) return IssueGeste.Refuser(refusRapport);

        // L'evenement attendu RINFO (cree a la premiere decision), son detail N, W ou O, le motif ; la date de reception sur le detail precedent.
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, demande.Id, TypeEvenementAttendu, etat, motif!, reception, ct);
        FacturationV2.Facturation? facture = null;
        int? idClientCree = null;
        if (refus)
        {
            // L'evenement RETOURNER que le refus ajoute (sans detail ni frais : 278431 du refus D2607700107).
            await geste.InsererAsync("rcs.Reclamation", "Id", new Dictionary<string, object?>
            {
                ["IdDemande"] = demande.Id, ["TypeReclamation"] = TypeEvenementRetour, ["EstSurvenue"] = true, ["TransmiseLe"] = geste.Maintenant,
            }, ct);
            var (ecriteFacture, cree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation!,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, await AffaireAsync(geste, demande, ct)), ct);
            if (ecriteFacture is null) return IssueGeste.Refuser(refusFacture!);
            (facture, idClientCree) = (ecriteFacture, cree);
            // Les frais : ceux de la reclamation sur l'evenement et son detail reclame, le reste au refus (EVNAT_FRAIS_REFUS = 10,65 =
            // 11,89 TTC - 1,24 de reclamation pour D2607700107).
            await FraisReclamationAsync(geste, ecrite.IdEvenement, ecriteFacture.Articles, ct);
            await ReclamationRefusV2.FraisRefusAsync(geste, ecrite.IdEvenement, ecriteFacture.Facture.Ttc, ct);
        }

        // Les lettres « lot un », immediates (LGEDT_DIFFERE 0), aux valeurs de RIG_DEV (B1_C reclamees et refusees depuis 2025) : la lettre de
        // reclamation ARECLAREJ_9_IMP ; au refus, la lettre choisie -- ARECLARET_23_IMP (rang 1), ARECLARET_22_IMP (rang 3) ou ARECLARET_24_IMP
        // (rang 5), les rangs de RIG_DEV --, la facture et la lettre recommandee ILRARRET_1_IMP avec sa LETTRE_RECOMMANDEE liee a l'action
        // (LTREC_ID_ACTRC ; son numero de recommande, 5NUM_LRAR, est pose par le service d'edition).
        var editions = new List<string>();
        var sansLettre = Coche(S(EditionsRcsV2.Etape, SansLettre));
        if (!refus)
        {
            if (!sansLettre)
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, formalite.LettreReclamation, 1, null, "signature", ct, rectoVerso: true);
                editions.Add("lettre de réclamation");
            }
        }
        else
        {
            if (!sansLettre)
            {
                var (codeLettre, rangLettre) = lettre switch
                {
                    LettreNonRegularisee => ("ARECLARET_23_IMP", (short)1),
                    LettreDemandeClient => ("ARECLARET_22_IMP", (short)3),
                    _ => ("ARECLARET_24_IMP", (short)5),
                };
                await LignesEditionV2.AjouterAsync(geste, demande.Id, codeLettre, rangLettre, null, "sceau-et-signature", ct, rectoVerso: true);
                editions.Add("lettre de refus");
                if (Coche(S(EtapeReclamation, ChampCopieCfe)))
                {
                    var (codeCopie, rangCopie) = CopieCfe(lettre!);
                    await LignesEditionV2.AjouterAsync(geste, demande.Id, codeCopie, rangCopie, null, "sceau-et-signature", ct, rectoVerso: true);
                    editions.Add("copie de la lettre de refus au CFE");
                }
            }
            if (!Coche(S(EditionsRcsV2.Etape, SansFacture)))
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, "FACT_3_IMP", 8, null, "sceau-et-signature", ct, rectoVerso: true);
                editions.Add("facture");
            }
            if (!sansLettre)
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, "ILRARRET_1_IMP", 9, null, "sceau-et-signature", ct, bac: "SB3");
                if (await DemandeClotureeV2.TableAsync(geste, "v2.LETTRE_RECOMMANDEE", ct))
                {
                    var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.LETTRE_RECOMMANDEE", ct);
                    var reference = demande.Liaison.Length > 0 ? demande.Liaison : demande.Numero;
                    await geste.InsererAsync("v2.LETTRE_RECOMMANDEE", "LTREC_ID_LTREC", new Dictionary<string, object?>
                    {
                        ["LTREC_ID_ACTRC"] = idAction, ["LTREC_DATE"] = jour, ["LTREC_REFERENCES_1"] = reference.Length > 15 ? reference[..15] : reference,
                        ["LTREC_AVEC_ACCUSE_RECEPTION"] = true, ["LTREC_TAUX_RECOMMANDATION"] = "R1", ["LTREC_LETTRE"] = true,
                    }.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
                }
                editions.Add("lettre recommandée avec accusé de réception");
            }
        }

        var quoi = refus ? "Refus" : attente ? "Mise en attente" : "Réclamation";
        var message = $"{quoi} de l'immatriculation de {denomination} {(refus ? "enregistré" : "enregistrée")} dans la base du greffe : demande {demande.Numero} " +
                      $"{(refus ? "refusée" : attente ? "en attente" : "en réclamation")}" + (numArrivee is null ? "" : $", arrivée {numArrivee}") +
                      $", motif {motif!.Code} : {motif.Texte}" +
                      (facture is not null ? $" ; {facture.Message()}" : " ; non facturée à sa saisie (frais facturés avec le refus ou la validation qui suit)") +
                      $" ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))}." +
                      // La réponse au guichet unique d'une demande de l'INPI (lettre de réclamation ARECLAREJ, ou lettre de refus ARECLARET et
                      // facture) : le service EDI de RIG v2 la construit des lignes d'édition posées ici (EdiInpiFormalite.GetLignesEditionAExtraire,
                      // EdiInpiFormalite.cs:47-75), comme après une décision de RIG v2.
                      "";
        return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("dossier", $"{(refus ? "le refus" : attente ? "la mise en attente" : "la réclamation")} de l'immatriculation de {denomination}",
                demande.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null, new Dictionary<string, string>
                {
                    ["Demande"] = demande.Numero, ["État"] = etat, ["Motif"] = $"{motif.Code} : {motif.Texte}", ["Événement attendu"] = TypeEvenementAttendu,
                }),
            .. (facture?.Traces(idClientCree) ?? []),
        ]);
    }

    /// <summary>Ce que RIG v2 pose avec la demande traitee (Demande.CreateDemande, Demande.cs:476-517) : pour une demande que la V3 cree
    /// (formalite neuve du guichet), son arrivee, sa categorie B1_C et sa ligne du rapport general (CreationV2.EnregistrerDemandeAsync) ;
    /// pour une demande deja arrivee (guichet, flux INPI : arrivee et categorie posees -- 3 361 B1_C validees de RIG_DEV sur 3 361), la
    /// ligne de la session de l'agent (CreationV2.LigneRapportAsync). Close a <paramref name="etat"/>. Rend le refus de la numerotation.</summary>
    private static async Task<string?> RapportAsync(GesteEnCours geste, int idDemande, bool demandeNeuve, string etat, string code, CancellationToken ct)
    {
        if (demandeNeuve) return (await EnregistrerDemandeAsync(geste, idDemande, code, etat, ct)).Refus;
        await LigneRapportAsync(geste, idDemande, etat, ct);
        return null;
    }

    /// <summary>La date de modification de la demande validée : celle de la validation, comme RIG v2 (les deux dates égales sur toutes les
    /// immatriculations validées depuis 2025).</summary>
    private static Task<int> ModifieeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
        => geste.EcrireAsync("UPDATE rcs.Demande SET ModifieeLe = @m WHERE Id = @id", ct, new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", idDemande));

    /// <summary>Le nombre de reclamations de l'evenement attendu <paramref name="evenement"/> (ses details N), au moins 1 : la quantite du titre
    /// RCREJ que la reponse ou le refus facture (A1_C D2606500902 de RIG_DEV : quatre lettres de reclamation, 26-RCREJ x 4 et 26-1 x 4).</summary>
    internal static async Task<int> NombreReclamationsAsync(GesteEnCours geste, int evenement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.ReclamationSuite WHERE IdReclamation = @e AND EtatDemande = 'N'", ct,
            new SqlParameter("@e", evenement));
        return await r.ReadAsync(ct) ? Math.Max(1, r.GetInt32(0)) : 1;
    }

    /// <summary>Les frais des réclamations qu'une réponse ou un refus facture (REJETRCS de RIG v2) : le titre RCREJ en quantité le nombre de
    /// réclamations, puis l'acte de greffe 1 en même quantité, lié au titre (les articles qui suivent un titre lui sont liés). Mesuré dans
    /// RIG_DEV : 24-RCREJ x 4 puis 24-1 x 4 au refus B1_T D2605400965, 26-RCREJ x 4 puis 26-1 x 4 à l'A1_C D2606500902.</summary>
    // fix-ok: cause mesuree le 09/12/2026 sur la copie de dev -- le refus B1_T D2634300018 n'y facturait que 26-RCREJ, sans l'acte 26-1 : le titre
    // RCREJ n'a AUCUNE composition dans la base (ARTICLE_COMPOSITION de la copie de RIG_DEV : rien pour 21-, 24- ni 26-RCREJ) ; seul le banc lui
    // en donnait une (Jeux/PROC_IMMAT.sql, 1103111 -> 1103113), qui masquait l'ecart. L'acte vient de la regle de l'etape, pas du titre.
    internal static FacturationV2.ArticleDemande[] FraisReclamations(int nombre, string? commentaire = null) =>
        [new("21-RCREJ", nombre, commentaire) { TraiterCodeTitre = false }, new("21-1", nombre)];

    /// <summary>La denomination d'une demande recue : son nom, sans le numero de liaison que l'arrivee de l'INPI y ajoute (« ARCH MARKET
    /// J00261778740 »).</summary>
    private static string NomSansLiaison(DemandeRecue demande)
    {
        var nom = demande.Nom.Trim();
        return demande.Liaison.Length > 0 && nom.EndsWith(" " + demande.Liaison, StringComparison.Ordinal) ? nom[..^(demande.Liaison.Length + 1)].Trim() : nom;
    }

    /// <summary>Vrai si l'evenement attendu <paramref name="evenement"/> a deja ete reclame (un detail N).</summary>
    private static async Task<bool> ReclameeAsync(GesteEnCours geste, int evenement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM rcs.ReclamationSuite WHERE IdReclamation = @e AND EtatDemande = 'N'", ct,
            new SqlParameter("@e", evenement));
        return await r.ReadAsync(ct);
    }

    /// <summary>Les frais de la reclamation facturee (le titre RCREJ et sa composition, jusqu'au titre suivant) : sur l'evenement attendu
    /// (EVNAT_FRAIS_RECLAMATION) et son dernier detail reclame (EVATDT_FRAIS_RECLAMATION) -- 1,24 et 1,24 pour le refus D2607700107.</summary>
    private static async Task FraisReclamationAsync(GesteEnCours geste, int evenement, IReadOnlyList<FacturationV2.ArticleEcrit> articles, CancellationToken ct)
    {
        decimal frais = 0;
        var dans = false;
        foreach (var a in articles)
        {
            if (a.Code.EndsWith("-RCREJ", StringComparison.Ordinal)) dans = true;
            else if (a.Code.EndsWith("-RCRET", StringComparison.Ordinal) || a.Code.EndsWith("-RCIPM", StringComparison.Ordinal)
                     || a.Code.EndsWith("-BEEMOD", StringComparison.Ordinal) || a.Code.EndsWith("-BEIMM", StringComparison.Ordinal)) dans = false;
            if (dans) frais += a.Ttc;
        }
        if (frais == 0) return;
        await geste.EcrireAsync("UPDATE rcs.Reclamation SET FraisReclamation = @f WHERE Id = @e", ct,
            new SqlParameter("@f", frais), new SqlParameter("@e", evenement));
        await geste.EcrireAsync("""
            UPDATE rcs.ReclamationSuite SET FraisReclamation = @f
            WHERE Id = (SELECT MAX(Id) FROM rcs.ReclamationSuite WHERE IdReclamation = @e AND EtatDemande = 'N')
            """, ct, new SqlParameter("@f", frais), new SqlParameter("@e", evenement));
    }

    /// <summary>L'affaire de la demande ; creee et liee si elle n'en a pas (Demande.cs:493).</summary>
    private static async Task<int> AffaireAsync(GesteEnCours geste, DemandeRecue demande, CancellationToken ct)
    {
        if (demande.IdAffaire is { } existante) return existante;
        var idAffaire = await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant }, ct);
        await geste.EcrireAsync("UPDATE rcs.Demande SET IdAffaire = @a WHERE Id = @id", ct,
            new SqlParameter("@a", idAffaire), new SqlParameter("@id", demande.Id));
        return idAffaire;
    }

    /// <summary>Le numero d'arrivee (RA1) de l'action du registre <paramref name="idAction"/> ; null si elle n'existe pas.</summary>
    private static async Task<string?> NumeroArriveeAsync(GesteEnCours geste, int idAction, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT NumeroArrivee FROM rcs.Action WHERE Id = @a", ct, new SqlParameter("@a", idAction));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroArrivee") : null;
    }

    /// <summary>Les editions « lot un » d'une B1_C validee, dans l'ordre et avec les valeurs de RIG_DEV (300 B1_C validees sur 300, lues le
    /// 03/12/2026) : code du modele, rang, exemplaires, sceau, bac, la case qui la retire, son libelle au message.</summary>
    private static IEnumerable<(string Code, short Ordre, short Nombre, string Sceau, string Bac, string Sans, string Libelle)> Editions(bool transfert,
        bool transformation = false, bool civile = false) =>
        transformation
            // Une transformation (RIG_DEV, 35 MB2B1 validées depuis 2025, 33 différées) : lettre, facture, Kbis (1 puis 3), certificat de dépôt, notification.
            ? new (string, short, short, string, string, string, string)[]
            {
                ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                ("KBISXML_2_PDF", 2, 1, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("KBISXML_1_PDF", 3, 3, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
                (EditionNotification, 9, 1, "sceau-et-signature", "NORMAL", "", "notification de la formalité"),
            }
        : transfert && civile
            // Un transfert de société civile (RIG_DEV, 120 D1_T validées depuis 2025) : ses rangs à lui, la notification au rang 9.
            ? new (string, short, short, string, string, string, string)[]
            {
                ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                ("KBISXML_2_PDF", 2, 1, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                ("KBISXML_1_PDF", 4, 4, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
                (EditionNotification, 9, 1, "sceau-et-signature", "NORMAL", "", "notification de la formalité"),
            }
        : transfert
            // Un transfert (RIG_DEV, 263 B1_T validées depuis 2025) : les rangs, sceaux et la notification ANOTIF (rang 8) de RIG v2.
            ? new (string, short, short, string, string, string, string)[]
            {
                ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                ("KBISXML_2_PDF", 2, 1, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("KBISXML_1_PDF", 3, 4, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("CDAS_1_IMP", 5, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
                ("FACT_3_IMP", 7, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                (EditionNotification, 8, 1, "sceau-et-signature", "NORMAL", "", "notification de la formalité"),
            }
            : new (string, short, short, string, string, string, string)[]
            {
                ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                ("KBISXML_2_PDF", 2, 1, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                ("KBISXML_1_PDF", 4, 4, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
            };

    /// <summary>La taxe BODACC d'une annonce, selon son tarif (ULT_ADD_BOD1.cs, CodeArticleDuTarif : 1 → 831, 2 → 832, 3 → 833, 4 → 834, 5 → 830,
    /// 6 → 835, A → 836). « » : pas de taxe. La création (CCREB, tarif 0) n'en porte aucune dans RIG_DEV (21 084 annonces).</summary>
    internal static string CodeArticleBodacc(string? tarif) => tarif switch
    {
        "1" => "831", "2" => "832", "3" => "833", "4" => "834", "5" => "830", "6" => "835", "A" => "836", _ => "",
    };

    /// <summary>La demande recue de numero <paramref name="numero"/>, verrouillee pour le geste ; null et le refus sinon. <paramref name="ecran"/> :
    /// les formalites de l'ecran -- celui du commercant A1_C, A1_T et I1, celui de l'agent commercial IAC, celui de l'immatriculation secondaire B2 ;
    /// celui de la societe (aucune), B1_C, B1_T, D1, D1_T et MB2B1.</summary>
    private static async Task<(DemandeRecue? Demande, string? Refus)> DemandeAsync(GesteEnCours geste, string numero, CancellationToken ct, params Formalite[] ecran)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.IdAffaire AS DMND_ID_AFFRE, d.CreeLe AS DMND_DATE_CREATION, d.Etat AS DMND_ETAT_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS,
                   d.NumeroLiaison AS DMND_NUM_LIAISON, d.IdAction AS DMND_ID_ACTRC
            FROM rcs.DemandeLiee AS d WITH (UPDLOCK) WHERE d.NumeroDemande = @n ORDER BY d.Id DESC
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return (null, $"Aucune demande ne porte le numéro « {numero} » dans la base du greffe.");
        var code = FormeLigne.Texte(r, "DMND_CODE_PROSS");
        if (ecran.Length == 0 ? !DeSociete(code) : ecran.All(f => f.Code != code)) return (null, RefusCode(numero, code, ecran));
        var etat = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        if (etat is "V" or "T") return (null, $"La demande {numero} est déjà validée : son dossier est immatriculé.");
        if (etat == "O") return (null, $"La demande {numero} est refusée : elle ne se valide plus.");
        if (etat == "X") return (null, $"La demande {numero} est supprimée.");
        var liaison = FormeLigne.Texte(r, "DMND_NUM_LIAISON");
        return (new DemandeRecue(r.GetInt32(0), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_NOM"),
                                 r.IsDBNull(3) ? null : Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture),
                                 FormeLigne.DateDe(r, "DMND_DATE_CREATION"), liaison.StartsWith('J'), etat, liaison,
                                 r.IsDBNull(8) ? null : Convert.ToInt32(r.GetValue(8), CultureInfo.InvariantCulture), code), null);
    }

    /// <summary>
    /// Le refus d'une demande qui n'est pas une formalité de l'écran, dit par son nom : une A1_C s'immatricule à l'écran « Immatriculation d'un
    /// commerçant » (EcrivainImmatriculation.Commercant.cs), une B1_C ou une B1_T à « Immatriculation d'une société ». Rien n'est enregistré.
    /// </summary>
    private static string RefusCode(string numero, string code, Formalite[] ecran) => code switch
    {
        "A1_C" => $"La demande {numero} est l'immatriculation d'un commerçant (A1_C) : elle se valide à l'écran « {ImmatriculationCommercant.NomEcranCommercant} ».",
        "A1_A" or "A1_L" => $"La demande {numero} est l'immatriculation d'un commerçant ({code}) : elle se valide à l'écran « {ImmatriculationCommercant.NomEcranCommercant} ».",
        "A1_T" => $"La demande {numero} est le transfert d'un commerçant (A1_T) : elle se valide à l'écran « {ImmatriculationCommercant.NomEcranCommercant} ».",
        "I1" => $"La demande {numero} est l'immatriculation d'une EIRL (I1) : elle se valide à l'écran « {ImmatriculationCommercant.NomEcranCommercant} ».",
        "IAC" => $"La demande {numero} est l'immatriculation d'un agent commercial (IAC) : elle se valide à l'écran « {ImmatriculationAgentCommercial.NomEcranAgent} ».",
        "B2" or "C2" or "D2" => $"La demande {numero} est une immatriculation secondaire ({code}) : elle se valide à l'écran « {ImmatriculationSecondaire.NomEcranSecondaire} ».",
        _ when DeSociete(code) => $"La demande {numero} est l'immatriculation d'une société ({code}) : elle se valide à l'écran « {NomEcran} ».",
        _ when ecran.Length == 0 => $"La demande {numero} est une formalité « {code} », pas une immatriculation principale de société (B1_C, B1_T, B1_A, B1_L, B1_TA, B1_TL, C1, D1, D1_T ou MB2B1).",
        _ when ecran.Contains(FormaliteCommercant) => $"La demande {numero} est une formalité « {code} », pas l'immatriculation d'un commerçant (A1_C, A1_A, A1_L, A1_T ou I1).",
        _ when ecran.Contains(FormaliteAgent) => $"La demande {numero} est une formalité « {code} », pas l'immatriculation d'un agent commercial (IAC).",
        _ => $"La demande {numero} est une formalité « {code} », pas une immatriculation secondaire de société (B2, C2 ou D2).",
    };

    /// <summary>
    /// CE QUE LA DEMANDE RECUE PORTE DEJA, cle « Section › Libelle » de l'ecran : sa date d'arrivee, et les valeurs que le flux du guichet
    /// unique (INPI) a posees dans SA saisie du moteur VB6 (rcs.SaisieDemande) : chaque champ nomme sa table et sa colonne
    /// (TableVisee, ColonneVisee) et porte sa valeur, comme la demande 7035482 de RIG_DEV (ARCH MARKET : SIREN, forme, capital,
    /// siege, activite, dirigeant BRAUN, beneficiaires et leurs pourcentages). Une adresse y vaut « id@lignes » (S6EF01) : celle de
    /// rcs.Adresse (ADRESSE_BASE) si elle existe, sinon ses lignes (la derniere « code postal commune »). Une
    /// demande sans saisie (une arrivee au guichet) ne rend que la date d'arrivee.
    /// </summary>
    /// <summary>Une valeur de la saisie du moteur VB6 d'une demande : son étape et son occurrence, son opération, sa table, sa colonne.</summary>
    private sealed record UltLue(string Etape, int Occurrence, string Operation, string Table, string Attribut, string Valeur);

    /// <summary>La saisie du moteur VB6 de la demande <paramref name="idDemande"/> (rcs.SaisieDemande : les champs qui nomment leur table et
    /// portent une valeur), dans l'ordre de l'écran ; vide pour une demande sans saisie.</summary>
    private static async Task<List<UltLue>> UltsAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        var ults = new List<UltLue>();
        await using var r = await geste.LireAsync("""
            SELECT Etape, Occurrence, Operation, TableVisee, ISNULL(ColonneVisee, ''), Valeur FROM rcs.SaisieDemande
            WHERE IdDemande = @d AND TableVisee IS NOT NULL AND Valeur <> '' ORDER BY Rang
            """, ct, new SqlParameter("@d", idDemande));
        while (await r.ReadAsync(ct))
            ults.Add(new UltLue(r.GetString(0).Trim(), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), r.GetString(2).Trim(), r.GetString(3).Trim(),
                                r.GetString(4).Trim(), r.GetString(5)));
        return ults;
    }

    /// <summary>Une date de la saisie VB6 (« jj/mm/aaaa ») au format de l'écran (aaaa-mm-jj) ; null sinon.</summary>
    private static string? JourUlt(string? v) => v is not null && DateTime.TryParseExact(v.Trim(), ["dd/MM/yyyy", "dd/MM/yyyy HH:mm:ss"], CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

    private static async Task<Dictionary<string, string>> RepriseAsync(GesteEnCours geste, DemandeRecue demande, CancellationToken ct)
    {
        var reprises = new Dictionary<string, string>();
        void Poser(string etape, string champ, string? valeur) { if (!string.IsNullOrWhiteSpace(valeur)) reprises.TryAdd(GesteEcran.Cle(etape, champ), valeur.Trim()); }
        var ults = await UltsAsync(geste, demande.Id, ct);
        string? V(string etape, string table, string attribut, int occurrence = 1, string? operation = null) =>
            ults.FirstOrDefault(u => u.Etape == etape && u.Occurrence == occurrence && u.Table == table && u.Attribut == attribut
                                     && (operation is null || u.Operation == operation))?.Valeur is { } v && v.Trim().Length > 0 ? v.Trim() : null;
        static string? Jour(string? v) => JourUlt(v);
        static string? Case(string? v) => v is "1" or "True" or "true" ? "true" : null;
        static string? Pourcent(string? v) => v is not null && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var p)
            ? p.ToString("0.##", CultureInfo.InvariantCulture) : null;
        int[] Occurrences(string etape) => [.. ults.Where(u => u.Etape == etape).Select(u => u.Occurrence).Distinct().Order()];

        // L'étape d'entrée : 1RBC pour une société commerciale, 1RD pour une société civile (modèles 1012 et 1013).
        var entree = demande.Code is LecteurImmatriculation.CodeCivile or LecteurImmatriculation.CodeCivileTransfert ? "1RD" : "1RBC";
        // fix-ok: cause mesurée (lot 3 du plan-9ec7f16d, 22/12/2026) -- un transfert porte DEUX sièges et DEUX établissements dans sa saisie, l'ancien
        // d'abord : ETB_SIEGE 1 = ASM, 2 = SPM ; ETB_PCPEC 1 = AEPM, 2 = EPM (7 des 8 B1_T et 5 des 5 D1_T de RIG_DEV qui gardent leur saisie). L'occurrence
        // 1 lue sans regarder son type proposait l'ANCIEN siège comme siège de la société. L'établissement se cherche par son type.
        int Occurrence(string etape, string type) =>
            ults.FirstOrDefault(u => u.Etape == etape && u.Table == "ETABLISSEMENT" && u.Attribut == "TYPE_ADRESSE" && u.Valeur.Trim() == type)?.Occurrence ?? 0;
        var (rangSiege, rangPrincipal) = (Occurrence("ETB_SIEGE", "SPM"), Occurrence("ETB_PCPEC", "EPM"));
        if (rangSiege == 0) rangSiege = 1;
        if (rangPrincipal == 0) rangPrincipal = 1;
        Poser(EtapeDemande, ChampArrivee, Jour(V(entree, "ACTION_RCS", "DATE_ARRIVEE")) ?? demande.Creation?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (ults.Count == 0) return reprises;
        Poser(EtapeDossier, ChampSiren, V(entree, "DOSSIER_RCS", "SIREN"));
        Poser(EtapeEntreprise, ChampDenomination, V("2RIPM_1", "INSCRIT_PM", "DENOMINATION_USAGE"));
        Poser(EtapeEntreprise, ChampSigle, V("2RIPM_1", "INSCRIT_PM", "SIGLE"));
        Poser(EtapeEntreprise, ChampNomCommercial, V("2RIPM_1", "INSCRIT_PM", "NOM_COMMERCIAL") ?? V("ETB_PCPEC", "ETABLISSEMENT", "NOM_COMMERCIAL", rangPrincipal));
        Poser(EtapeEntreprise, ChampForme, V("2RIPM_1", "INSCRIT_PM", "FORME_JURIDIQUE_UTI") ?? V(entree, "INSCRIT_PM", "FORME_JURIDIQUE_UTI"));
        Poser(EtapeEntreprise, ChampAssocieUnique, Case(V("2RIPM_1", "INSCRIT_PM", "ASSOCIE_UNIQUE")));
        Poser(EtapeEntreprise, ChampAnnonce, V("2RIPM_1", "INSCRIT_PM", "BODACC_PUBLIER") switch
        {
            "6" => "Dispensée — associé unique dirigeant", "0" => "Jamais — forme juridique non publiée", _ => null,
        });
        Poser(EtapeEntreprise, ChampDuree, V("2RIPM_1", "INSCRIT_PM", "DUREE"));
        Poser(EtapeEntreprise, ChampCapital, V("2RIPM_1", "CAPITAL", "MONTANT"));
        Poser(EtapeEntreprise, ChampMonnaie, V("2RIPM_1", "CAPITAL", "MONNAIE"));
        Poser(EtapeEntreprise, ChampCapitalMinimum, V("2RIPM_1", "CAPITAL", "MINIMUM_STATUTAIRE"));
        Poser(EtapeEntreprise, ChampVariable, Case(V("2RIPM_1", "CAPITAL", "VARIABLE")));
        if (await AdresseRepriseAsync(geste, V("ETB_SIEGE", "ADRESSE_BASE", "ID_ADRBS", rangSiege), ct) is { } siege)
        {
            Poser(EtapeSiege, ChampAvantVoie, siege.Avant);
            Poser(EtapeSiege, ChampNumeroVoie, siege.Numero);
            Poser(EtapeSiege, ChampTypeVoie, siege.Type);
            Poser(EtapeSiege, ChampVoie, siege.Voie);
            Poser(EtapeSiege, ChampComplement, siege.Complement);
            Poser(EtapeSiege, ChampCodePostal, siege.CodePostal);
            Poser(EtapeSiege, ChampCommune, siege.Commune);
        }
        Poser(EtapeSiege, ChampDebut, Jour(V("ETB_PCPEC", "ETABLISSEMENT", "DATE_DEBUT", rangPrincipal)));
        // Un transfert a sa date d'effet dans son étape.
        if (demande.Code is not (CodeTransfert or LecteurImmatriculation.CodeCivileTransfert or LecteurImmatriculation.CodeTransfertAchat or LecteurImmatriculation.CodeTransfertLocation) && Jour(V(entree, "EVENEMENT_RCS", "DATE_EFFET")) is { } effetRecu
            && effetRecu != reprises.GetValueOrDefault(GesteEcran.Cle(EtapeSiege, ChampDebut)))
            Poser(EtapeSiege, ChampEffet, effetRecu);
        Poser(EtapeSiege, ChampSalaries, Case(V("ETB_PCPEC", "ETABLISSEMENT", "PRESENCE_SALARIE_OUI", rangPrincipal)));
        Poser(EtapeSiege, ChampEnseigne, V("ETB_PCPEC", "ETABLISSEMENT", "ENSEIGNE", rangPrincipal));
        Poser(EtapeSiege, ChampStatutLocal, V("ETB_SIEGE", "ETABLISSEMENT", "STATUT_LOCAL", rangSiege));
        Poser(EtapeSiege, ChampDomiciliataire, V("ETB_SIEGE", "ETABLISSEMENT", "DOMICILIATAIRE", rangSiege));
        Poser(EtapeSiege, ChampDateDomiciliation, Jour(V("ETB_SIEGE", "ETABLISSEMENT", "DATE_DOMICILIATION", rangSiege)));
        Poser(EtapeSiege, ChampSirenDomiciliataire, V("ETB_SIEGE", "ETABLISSEMENT", "SIREN_DOMICI", rangSiege));
        // L'établissement principal ailleurs qu'au siège : son adresse n'est pas celle du siège.
        if (V("ETB_SIEGE", "ADRESSE_BASE", "ID_ADRBS", rangSiege) is { } adresseDuSiege && V("ETB_PCPEC", "ADRESSE_BASE", "ID_ADRBS", rangPrincipal) is { } adresseDuPrincipal
            && adresseDuSiege != adresseDuPrincipal && await AdresseRepriseAsync(geste, adresseDuPrincipal, ct) is { } ailleurs
            && (reprises.GetValueOrDefault(GesteEcran.Cle(EtapeSiege, ChampVoie)), reprises.GetValueOrDefault(GesteEcran.Cle(EtapeSiege, ChampCommune))) != (ailleurs.Voie, ailleurs.Commune))
        {
            Poser(EtapeSiege, ChampEtabAilleurs, "true");
            Poser(EtapeSiege, ChampEtabVoie, ailleurs.EnUnChamp);
            Poser(EtapeSiege, ChampEtabCp, ailleurs.CodePostal);
            Poser(EtapeSiege, ChampEtabCommune, ailleurs.Commune);
            Poser(EtapeSiege, ChampEtabNic, V("ETB_PCPEC", "ETABLISSEMENT", "NIC", rangPrincipal));
        }
        if (ults.Any(u => u is { Table: "EVENEMENT_RCS", Attribut: "CODE_EVENEMENT_RCS" } && u.Valeur.Trim() is "CSACB" or "CSACD")) Poser(EtapeSiege, ChampSansActivite, "true");
        if (ults.Any(u => u is { Table: "EVENEMENT_RCS", Attribut: "CODE_EVENEMENT_RCS" } && u.Valeur.Trim() == "OCDOM")) Poser(EtapeDirigeants, ChampOccultation, "true");
        Poser(EtapeActes, ChampTypeStatuts, V("2RIPM_1", "INSCRIT_PM", "CHOIX_STATUTS"));
        Poser(EtapeActivite, ChampNature, V("ETB_PCPEC", "ACTIVITE", "NATURE_ACTIVITES", rangPrincipal));
        Poser(EtapeSiege, ChampNic, V("ETB_SIEGE", "ETABLISSEMENT", "NIC", rangSiege) ?? V("ETB_PCPEC", "ETABLISSEMENT", "NIC", rangPrincipal));
        // Les principales activités : 2RPAC_2, ou 2RPAC_1 au transfert d'une société civile (« sans détail »).
        Poser(EtapeActivite, ChampActivite, V("2RPAC_2", "ACTIVITE", "ACTIVITE_DECLAREE") ?? V("2RPAC_1", "ACTIVITE", "ACTIVITE_DECLAREE"));
        Poser(EtapeActivite, ChampNaf, V("2RPAC_2", "ACTIVITE", "CODE_NAF") ?? V("2RPAC_1", "ACTIVITE", "CODE_NAF"));
        // L'activité de l'établissement (RAEE_1C), sauf si la saisie la dit identique à celle de la société (ACTIVITE_IDEM).
        if (V("ETB_PCPEC", "ACTIVITE", "ACTIVITE_DECLAREE", rangPrincipal, "RAEE_1C") is { } declareeEtab && V("ETB_PCPEC", "ETABLISSEMENT", "ACTIVITE_IDEM", rangPrincipal) != "1")
            Poser(EtapeActivite, ChampActiviteEtablissement, declareeEtab);
        // Ce que le guichet unique dit de l'ancien ressort : l'ancien siège et son greffe, l'ancien établissement principal s'il est ailleurs, la date
        // d'effet (EVENEMENT_RCS) et la première immatriculation du dossier. Le numéro de gestion d'origine n'y est pas : l'agent le saisit.
        if (demande.Code is CodeTransfert or LecteurImmatriculation.CodeCivileTransfert or LecteurImmatriculation.CodeTransfertAchat or LecteurImmatriculation.CodeTransfertLocation && Occurrence("ETB_SIEGE", "ASM") is > 0 and var rangAncien)
        {
            static string? VoieDe(AdresseReprise? a) => a?.EnUnChamp;
            Poser(EtapeTransfert, ChampGreffeOrigine, V("ETB_SIEGE", "ETABLISSEMENT", "CODE_GREFFE", rangAncien));
            Poser(EtapeTransfert, ChampAncienNic, V("ETB_SIEGE", "ETABLISSEMENT", "NIC", rangAncien));
            Poser(EtapeTransfert, ChampImmatOrigine, Jour(V(entree, "DOSSIER_RCS", "DATE_PREMIERE_IMMATRICULATION")));
            Poser(EtapeTransfert, ChampEffetTransfert, Jour(V(entree, "EVENEMENT_RCS", "DATE_EFFET")));
            var ancienSiege = await AdresseRepriseAsync(geste, V("ETB_SIEGE", "ADRESSE_BASE", "ID_ADRBS", rangAncien), ct);
            Poser(EtapeTransfert, ChampAncienVoie, VoieDe(ancienSiege));
            Poser(EtapeTransfert, ChampAncienCp, ancienSiege?.CodePostal);
            Poser(EtapeTransfert, ChampAncienCommune, ancienSiege?.Commune);
            var ancienPrincipal = Occurrence("ETB_PCPEC", "AEPM") is > 0 and var rangAepm
                ? await AdresseRepriseAsync(geste, V("ETB_PCPEC", "ADRESSE_BASE", "ID_ADRBS", rangAepm), ct) : null;
            if (ancienPrincipal is not null && ancienPrincipal != ancienSiege)
            {
                Poser(EtapeTransfert, ChampAutreAdresse, "true");
                Poser(EtapeTransfert, ChampPrincipalVoie, VoieDe(ancienPrincipal));
                Poser(EtapeTransfert, ChampPrincipalCp, ancienPrincipal.CodePostal);
                Poser(EtapeTransfert, ChampPrincipalCommune, ancienPrincipal.Commune);
            }
        }

        // Les dirigeants (2RDIR_S1, une occurrence chacun) : le premier dirigeant personne physique dans les champs de l'etape, les autres en lignes de
        // la grille « Autres dirigeants » ; un dirigeant personne morale (DIRIGEANT.PERSONNE_PHYSIQUE 0 : DIRIGEANT_PM, son siege, et son representant
        // permanent REPRESENTANT_PM s'il en a un) en ligne de « Dirigeants personnes morales » et de « Représentants permanents ». Les attributs sont
        // les colonnes de RIG v2 sans leur prefixe (BaseDeDonnées\RigDatabase\dbo\Tables\DIRIGEANT_PM.sql, REPRESENTANT_PM.sql).
        var identites = new List<(string Nom, string Prenoms, string? Naissance)>();
        var autres = new List<IReadOnlyDictionary<string, string?>>();
        var personnesMorales = new List<IReadOnlyDictionary<string, string?>>();
        var representants = new List<IReadOnlyDictionary<string, string?>>();
        static string? Voie(AdresseReprise? a) => a?.EnUnChamp;
        static string? JourCellule(string? v) => JourUlt(v) is { } iso ? $"{iso[8..10]}/{iso[5..7]}/{iso[..4]}" : null;
        foreach (var occ in Occurrences("2RDIR_S1"))
        {
            var fonction = V("2RDIR_S1", "DIRIGEANT", "FONCTION_DIRIGEANT", occ);
            if (V("2RDIR_S1", "DIRIGEANT", "PERSONNE_PHYSIQUE", occ) is "0" or "False" or "false")
            {
                string? M(string attribut) => V("2RDIR_S1", "DIRIGEANT_PM", attribut, occ);
                string? R(string attribut) => V("2RDIR_S1", "REPRESENTANT_PM", attribut, occ);
                var denominationPm = M("DENOMINATION_USAGE") ?? M("DENOMINATION_STATUT");
                if (denominationPm is null) continue;
                var siegePm = await AdresseRepriseAsync(geste, V("2RDIR_S1", "DIRIGEANT", "ID_ADRBS", occ) ?? V("2RDIR_S1", "ADRESSE_BASE", "ID_ADRBS", occ), ct);
                personnesMorales.Add(new Dictionary<string, string?>
                {
                    [ChampFonction] = fonction, [ChampDenomination] = denominationPm, [ChampForme] = M("FORME_JURIDIQUE_UTI"), [ChampSiren] = M("NUM_SIREN"),
                    [ColonneSiegeVoie] = Voie(siegePm), [ColonneSiegeCp] = siegePm?.CodePostal, [ColonneSiegeCommune] = siegePm?.Commune,
                });
                if (R("PATRONYME") is { } nomRepresentant)
                {
                    var domicileRep = await AdresseRepriseAsync(geste, V("2RDIR_S1", "REPRESENTANT_PM", "ID_ADRBS", occ), ct);
                    representants.Add(new Dictionary<string, string?>
                    {
                        [ColonnePm] = personnesMorales.Count.ToString(CultureInfo.InvariantCulture), [ChampCivilite] = R("CIVILITE"), [ChampNom] = nomRepresentant,
                        [ChampPrenoms] = R("PRENOMS_ETAT_CIVIL"), [ChampNaissance] = JourCellule(R("DATE_NAISSANCE")), [ChampLieu] = R("LIEU_NAISSANCE"),
                        [ChampNationalite] = R("NATIONALITE"), [ChampDomVoie] = Voie(domicileRep), [ChampDomCp] = domicileRep?.CodePostal,
                        [ChampDomCommune] = domicileRep?.Commune,
                    });
                }
                continue;
            }
            string? D(string attribut) => V("2RDIR_S1", "DIRIGEANT_PP", attribut, occ);
            var domicile = await AdresseRepriseAsync(geste, V("2RDIR_S1", "ADRESSE_BASE", "ID_ADRBS", occ), ct);
            string? PereAutre(int rang, string? patronyme) =>
                V("2RDIR_S1", "CASIER_JUDICIAIRE", "NOM_PERE", rang) is { } pere && !string.Equals(pere, patronyme, StringComparison.OrdinalIgnoreCase) ? pere : null;
            var (nom, prenoms, naissance) = (D("PATRONYME"), D("PRENOMS_ETAT_CIVIL"), Jour(D("DATE_NAISSANCE")));
            if (nom is null) continue;
            identites.Add((nom.ToUpperInvariant(), prenoms ?? "", naissance));
            if (identites.Count == 1)
            {
                Poser(EtapeDirigeants, ChampFonction, fonction);
                Poser(EtapeDirigeants, ChampCivilite, D("CIVILITE"));
                Poser(EtapeDirigeants, ChampNom, nom);
                Poser(EtapeDirigeants, ChampPrenoms, prenoms);
                Poser(EtapeDirigeants, ChampNomUsage, D("NOM_USAGE"));
                Poser(EtapeDirigeants, ChampNaissance, naissance);
                Poser(EtapeDirigeants, ChampLieu, D("LIEU_NAISSANCE"));
                Poser(EtapeDirigeants, ChampDepartement, D("DEPARTEMENT_NAISS"));
                Poser(EtapeDirigeants, ChampPays, D("PAYS"));
                Poser(EtapeDirigeants, ChampNationalite, D("NATIONALITE"));
                Poser(EtapeDirigeants, ChampDomVoie, Voie(domicile));
                Poser(EtapeDirigeants, ChampDomCp, domicile?.CodePostal);
                Poser(EtapeDirigeants, ChampDomCommune, domicile?.Commune);
                Poser(EtapeDirigeants, ChampDomPays, domicile?.PaysEtranger);
                Poser(EtapeDirigeants, ChampPiece, D("TYPE_PIECE_IDENT"));
                Poser(EtapeDirigeants, ChampPieceDate, Jour(D("DATE_PIECE_IDENT")));
                Poser(EtapeDirigeants, ChampPieceNumero, D("NUM_PIECE_IDENT"));
                Poser(EtapeDirigeants, ChampPereNom, PereAutre(occ, nom));
                Poser(EtapeDirigeants, ChampPrenomUsage, PrenomAutre(D("PRENOM_USAGE"), prenoms));
                Poser(EtapeDirigeants, ChampEngage, D("ENGAGE_STE"));
                Poser(EtapeDirigeants, ChampEffetDirigeant, Jour(V("2RDIR_S1", "DIRIGEANT", "DATE_EFFET_MODIF", occ)));
            }
            else
                autres.Add(new Dictionary<string, string?>
                {
                    [ChampFonction] = fonction, [ChampCivilite] = D("CIVILITE"), [ChampNom] = nom, [ChampPrenoms] = prenoms,
                    [ChampNaissance] = JourCellule(D("DATE_NAISSANCE")), [ChampLieu] = D("LIEU_NAISSANCE"), [ChampDepartement] = D("DEPARTEMENT_NAISS"),
                    [ChampNationalite] = D("NATIONALITE"), [ChampDomVoie] = Voie(domicile), [ChampDomCp] = domicile?.CodePostal, [ChampDomCommune] = domicile?.Commune, [ChampDomPays] = domicile?.PaysEtranger,
                    [ChampNomUsage] = D("NOM_USAGE"), [ChampPays] = D("PAYS"), [ChampPiece] = D("TYPE_PIECE_IDENT"), [ChampPieceDate] = JourCellule(D("DATE_PIECE_IDENT")),
                    [ChampPieceNumero] = D("NUM_PIECE_IDENT"), [ChampPereNom] = PereAutre(occ, nom), [ChampPrenomUsage] = PrenomAutre(D("PRENOM_USAGE"), prenoms),
                    [ChampEngage] = D("ENGAGE_STE"), [ChampEffetDirigeant] = JourCellule(V("2RDIR_S1", "DIRIGEANT", "DATE_EFFET_MODIF", occ)),
                });
        }
        Poser(EtapeDirigeants, ChampAutres, ListeSaisie.Ecrire(autres));
        Poser(EtapeDirigeants, ChampDirigeantsPm, ListeSaisie.Ecrire(personnesMorales));
        Poser(EtapeDirigeants, ChampRepresentants, ListeSaisie.Ecrire(representants));

        // Les actes (2RACT_S, une occurrence par piece : STC, BANQ, LSOU) et le premier exercice (1REXEPM).
        var autresActes = new List<IReadOnlyDictionary<string, string?>>();
        foreach (var occ in Occurrences("2RACT_S"))
        {
            var date = Jour(V("2RACT_S", "ACTE_DEPOSE", "DATE", occ));
            switch (V("2RACT_S", "ACTE_DEPOSE", "ABREGE_PIECE", occ))
            {
                case "STC" or "STMJ": Poser(EtapeActes, ChampStatuts, date); break;
                case "LSSA": Poser(EtapeActes, ChampSiegesAnterieurs, date); break;
                case "BANQ": Poser(EtapeActes, ChampFonds, date); break;
                case "LSOU": Poser(EtapeActes, ChampSouscripteurs, date); break;
                case { } autre: autresActes.Add(new Dictionary<string, string?> { [ColonnePiece] = autre, [ColonneDateActe] = JourCellule(V("2RACT_S", "ACTE_DEPOSE", "DATE", occ)) }); break;
            }
        }
        Poser(EtapeActes, ChampAutresActes, ListeSaisie.Ecrire(autresActes));
        Poser(EtapeExercice, ChampCloture, Jour(ults.FirstOrDefault(u => u.Etape == "1REXEPM" && u.Table == "EXERCICE" && u.Attribut == "DATE_CLOTURE"
                                                                    && u.Valeur.Trim().Length > 0)?.Valeur));

        // Les beneficiaires effectifs (BEEFFECTIF, une occurrence chacun) : « Dirigeant n° » s'il est un dirigeant repris (meme nom, prenoms et
        // naissance), sinon son identite et son adresse ; ses pourcentages du capital et des droits de vote (MODCTRLBE) ; et chacune de ses parts
        // saisies (BEN_EFFEC_MODAL_CTRL, colonne <CAP|DV>_<DIRECT|INDIVI|PM>_<plein|nue|usu>, sauf la pleine propriete directe, calculee).
        var lignesBe = new List<IReadOnlyDictionary<string, string?>>();
        var lignesParts = new List<IReadOnlyDictionary<string, string?>>();
        (string Code, string Mode)[] modes = [("DIRECT", "directe"), ("INDIVI", "indivision"), ("PM", "personne morale")];
        (string Code, string Nature)[] natures = [("plein", "pleine propriété"), ("nue", "nue-propriété"), ("usu", "usufruit")];
        foreach (var occ in Occurrences("BEEFFECTIF"))
        {
            string? B(string attribut) => V("BEEFFECTIF", "BENEFICIAIRE_EFFECTIF", attribut, occ);
            string? C(string attribut) => Pourcent(V("BEEFFECTIF", "BEN_EFFEC_MODAL_CTRL", attribut, occ));
            var nom = B("PATRONYME");
            if (nom is null) continue;
            if (lignesBe.Count == 0) Poser(EtapeBeneficiaires, ChampDateEffet, Jour(B("DATE_EFFET")));
            var (capital, votes) = (C("CAPITAL_PCT_TOTAL"), C("DROITVOTE_PCT_TOTAL"));
            var naissance = Jour(B("DATE_NAISSANCE"));
            var rang = identites.FindIndex(i => i.Nom == nom.ToUpperInvariant() && i.Prenoms == (B("PRENOM_ETAT_CIVIL") ?? "") && i.Naissance == naissance);
            if (rang >= 0)
                lignesBe.Add(new Dictionary<string, string?>
                {
                    [ColonneDirigeant] = (rang + 1).ToString(CultureInfo.InvariantCulture), [ColonneCapital] = capital, [ColonneVotes] = votes,
                    [ColonneAssemblee] = V("BEEFFECTIF", "BEN_EFFEC_MODAL_CTRL", "DETER_DECI_AG_SD", occ) is "1" ? "oui" : null,
                });
            else
            {
                var adresse = await AdresseRepriseAsync(geste, V("BEEFFECTIF", "ADRESSE_BASE", "ID_ADRBS", occ, "INFIDBEEFF"), ct);
                lignesBe.Add(new Dictionary<string, string?>
                {
                    [ChampCivilite] = B("CIVILITE"), [ChampNom] = nom, [ChampPrenoms] = B("PRENOM_ETAT_CIVIL"), [ChampNaissance] = JourCellule(B("DATE_NAISSANCE")),
                    [ChampLieu] = B("LIEU_NAISSANCE"), [ChampDepartement] = B("DEPARTEMENT_NAISS"), [ChampNationalite] = B("NATIONALITE"),
                    [ChampVoie] = Voie(adresse), [ChampCodePostal] = adresse?.CodePostal, [ChampCommune] = adresse?.Commune, [ColonnePaysAdresse] = adresse?.PaysEtranger,
                    [ColonneAssemblee] = V("BEEFFECTIF", "BEN_EFFEC_MODAL_CTRL", "DETER_DECI_AG_SD", occ) is "1" ? "oui" : null, [ColonneCapital] = capital, [ColonneVotes] = votes, [ChampNomUsage] = B("NOM_USAGE"), [ChampPays] = B("PAYS"),
                });
            }
            foreach (var (codeMode, libelleMode) in modes)
                foreach (var (codeNature, libelleNature) in natures)
                {
                    if (codeMode == "DIRECT" && codeNature == "plein") continue;
                    var (partCapital, partVotes) = (C($"CAP_{codeMode}_{codeNature}"), C($"DV_{codeMode}_{codeNature}"));
                    if (partCapital is null && partVotes is null) continue;
                    lignesParts.Add(new Dictionary<string, string?>
                    {
                        [ColonneBeneficiaire] = lignesBe.Count.ToString(CultureInfo.InvariantCulture), [ColonneMode] = libelleMode,
                        [ColonneNature] = codeNature == "plein" ? null : libelleNature, [ColonneCapital] = partCapital, [ColonneVotes] = partVotes,
                    });
                }
        }
        Poser(EtapeBeneficiaires, ChampBeneficiaires, ListeSaisie.Ecrire(lignesBe));
        Poser(EtapeBeneficiaires, ChampModalitesDetention, ListeSaisie.Ecrire(lignesParts));
        return reprises;
    }

    /// <summary>Une adresse reprise d'une ULT S6EF01 (« id@lignes ») : celle de rcs.Adresse d'identifiant id, sinon ses lignes.</summary>
    private sealed record AdresseReprise(string? Numero, string? Type, string Voie, string? Complement, string CodePostal, string Commune, string? TypeEnClair = null, string? Avant = null)
    {
        /// <summary>La voie en un seul champ (domicile, ancien siège) : « 12 Avenue des Alpes », son type en toutes lettres.</summary>
        public string EnUnChamp => string.Join(" ", new[] { Numero, TypeEnClair ?? Type, Voie }.Where(p => !string.IsNullOrWhiteSpace(p)));

        /// <summary>Le code du pays, pour une adresse hors de France.</summary>
        public string? PaysEtranger { get; init; }
    }

    private static async Task<AdresseReprise?> AdresseRepriseAsync(GesteEnCours geste, string? valeur, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(valeur)) return null;
        var arobase = valeur.IndexOf('@', StringComparison.Ordinal);
        if (arobase > 0 && int.TryParse(valeur[..arobase], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            await using var r = await geste.LireAsync("SELECT CONCAT(a.NumeroVoie, ' ' + NULLIF(RTRIM(a.ComplementNumero), '')) AS NumeroVoie, a.PreAdresse, a.TypeVoie, a.NomVoie, a.SuiteAdresse, a.CodePostal, a.Localite, a.Pays, t.Libelle FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie WHERE a.Id = @id", ct,
                new SqlParameter("@id", id));
            if (await r.ReadAsync(ct) && !r.IsDBNull(3) && !r.IsDBNull(5))
                return new AdresseReprise(NulSiVide(FormeLigne.Texte(r, "NumeroVoie")), NulSiVide(FormeLigne.Texte(r, "TypeVoie")), FormeLigne.Texte(r, "NomVoie").Trim(),
                    NulSiVide(FormeLigne.Texte(r, "SuiteAdresse")), FormeLigne.Texte(r, "CodePostal").Trim(), FormeLigne.Texte(r, "Localite").Trim(),
                    NulSiVide(FormeLigne.Texte(r, "Libelle")), NulSiVide(FormeLigne.Texte(r, "PreAdresse")))
                    { PaysEtranger = FormeLigne.Texte(r, "Pays").Trim() is { Length: > 0 } pays and not "FRA" ? pays : null };
        }
        var lignes = valeur[(arobase + 1)..].Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        if (lignes.Length < 2 || lignes[^1].Length < 7 || !lignes[^1][..5].All(char.IsAsciiDigit)) return null;
        return new AdresseReprise(null, null, lignes[0], lignes.Length > 2 ? string.Join(" ", lignes[1..^1]) : null, lignes[^1][..5], lignes[^1][5..].Trim());
    }

    /// <summary>Ce qu'un beneficiaire detient, en colonnes de rcs.BeneficiaireEffectif : son total et ses parts, chacune dans la sienne.</summary>
    internal static Dictionary<string, object?> LigneModalites(double? capitalTotal, double? votesTotal, IReadOnlyList<Detention> parts, bool decideEnAssemblee = false)
    {
        // La pleine propriete directe est le total moins les parts saisies (aucune n'est comptee deux fois) ; vide quand il n'en reste
        // rien, comme RIG v2 (542 des 630 modalites IND_PM des B1_C de RIG_DEV depuis 2025 n'ont pas de part directe).
        static double? Reste(double? total, double? saisies) => saisies is null ? total : total is { } t && Math.Round(t - saisies.Value, 2) is > 0 and var r ? r : null;
        // Chaque part saisie dans sa colonne (OPE_MODALITES_CONTROLE.cs:81-111), et le total de son mode (INDIVI_total, PM_total : la
        // somme de ses natures, comme RIG_DEV -- D2607501218 : CAP_PM_total 48,51 = plein 23,77 + nue 24,74 ; D2420100981 : DV_INDIVI_total
        // 2 = plein 2). Rien n'est ecrit pour un mode sans part (null, comme RIG v2).
        double? Part(ModeDetention mode, NatureDetention nature, bool capital) =>
            parts.FirstOrDefault(p => p.Mode == mode && p.Nature == nature) is { } p ? (capital ? p.Capital : p.Votes) : null;
        double? TotalMode(ModeDetention mode, bool capital) => Somme(parts.Where(p => p.Mode == mode).Select(p => capital ? p.Capital : p.Votes));
        return new Dictionary<string, object?>
        {
            ["PartCapital"] = capitalTotal, ["PartVotes"] = votesTotal,
            // Saisie, la pleine propriete directe se garde telle quelle, meme quand elle ne fait pas le total (6983072, 6935273).
            ["CapitalDirectPlein"] = Part(ModeDetention.Directe, NatureDetention.PleinePropriete, true) ?? Reste(capitalTotal, Somme(parts.Select(p => p.Capital))),
            ["VotesDirectPlein"] = Part(ModeDetention.Directe, NatureDetention.PleinePropriete, false) ?? Reste(votesTotal, Somme(parts.Select(p => p.Votes))),
            ["PeutNommer"] = false, ["ParAutreMoyen"] = false, ["DecideEnAssemblee"] = decideEnAssemblee,
            // Sans capital ni droit de vote, le bénéficiaire l'est comme représentant légal (R. 561-1 : 740 lignes sur 759 de RIG_DEV depuis septembre 2025 ; jamais avec une détention).
            ["EstRepresentantLegal"] = capitalTotal is null or 0 && votesTotal is null or 0 && parts.Count == 0 && !decideEnAssemblee,
            ["CapitalDirectNu"] = Part(ModeDetention.Directe, NatureDetention.NuePropriete, true),
            ["VotesDirectNu"] = Part(ModeDetention.Directe, NatureDetention.NuePropriete, false),
            ["VotesDirectUsufruit"] = Part(ModeDetention.Directe, NatureDetention.Usufruit, false),
            ["CapitalIndivision"] = TotalMode(ModeDetention.Indivision, true),
            ["CapitalIndivisionPlein"] = Part(ModeDetention.Indivision, NatureDetention.PleinePropriete, true),
            ["CapitalIndivisionNu"] = Part(ModeDetention.Indivision, NatureDetention.NuePropriete, true),
            ["VotesIndivision"] = TotalMode(ModeDetention.Indivision, false),
            ["VotesIndivisionPlein"] = Part(ModeDetention.Indivision, NatureDetention.PleinePropriete, false),
            ["VotesIndivisionNu"] = Part(ModeDetention.Indivision, NatureDetention.NuePropriete, false),
            ["VotesIndivisionUsufruit"] = Part(ModeDetention.Indivision, NatureDetention.Usufruit, false),
            ["CapitalSociete"] = TotalMode(ModeDetention.PersonneMorale, true),
            ["CapitalSocietePlein"] = Part(ModeDetention.PersonneMorale, NatureDetention.PleinePropriete, true),
            ["CapitalSocieteNu"] = Part(ModeDetention.PersonneMorale, NatureDetention.NuePropriete, true),
            ["VotesSociete"] = TotalMode(ModeDetention.PersonneMorale, false),
            ["VotesSocietePlein"] = Part(ModeDetention.PersonneMorale, NatureDetention.PleinePropriete, false),
            ["VotesSocieteNu"] = Part(ModeDetention.PersonneMorale, NatureDetention.NuePropriete, false),
            ["VotesSocieteUsufruit"] = Part(ModeDetention.PersonneMorale, NatureDetention.Usufruit, false),
        };
    }

    /// <summary>Un pourcentage saisi (0 a 100, virgule ou point, « % » accepte) : vrai s'il est lisible ou vide ; <paramref name="valeur"/> reste null s'il est vide.</summary>
    internal static bool PourcentageValide(string texte, out double? valeur)
    {
        valeur = null;
        if (texte.Length == 0) return true;
        if (!double.TryParse(texte.Replace(',', '.').TrimEnd('%').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) || p is < 0 or > 100)
            return false;
        valeur = p;
        return true;
    }

    /// <summary>La somme de pourcentages saisis, au centième (23,77 + 24,74 vaut 48,51, pas 48,510000000000005) ; null si aucun n'est saisi.</summary>
    private static double? Somme(IEnumerable<double?> valeurs) =>
        valeurs.Where(v => v is not null).Select(v => v!.Value).ToList() is { Count: > 0 } saisis ? Math.Round(saisis.Sum(), 2) : null;

    /// <summary>Le controle du SIREN de RIG v2 (ULT_G1SIR02.cls:70-125), au mot pres : null s'il passe.</summary>
    internal static string? ControleSiren(string siren)
    {
        if (siren.Length != 9) return "N° de Siren incorrect : la longueur n'est pas égale à 9.";
        if (!siren.All(char.IsAsciiDigit)) return "N° de Siren incorrect : il ne doit contenir que des caractères numériques";
        var z = 0;
        for (var i = 9; i >= 1; i -= 2) z += siren[i - 1] - '0';
        for (var i = 8; i >= 2; i -= 2)
        {
            var t = (siren[i - 1] - '0') * 2;
            if (t > 9) { z += 1; t -= 10; }
            z += t;
        }
        return z % 10 == 0 ? null : "Le numéro de Siren est non valide";
    }

    private static string? NulSiVide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static DateTime DernierJour(DateTime d) => new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);

    private static int Age(DateTime naissance, DateTime jour) => jour.Year - naissance.Year - (jour.DayOfYear < naissance.DayOfYear ? 1 : 0);

    /// <summary>Les valeurs dont la table porte la colonne (une base de banc n'en a qu'une partie) : les colonnes essentielles, absentes,
    /// font echouer l'insertion (rien n'est ecrit).</summary>
    private static Dictionary<string, object?> Present(HashSet<string> colonnes, Dictionary<string, object?> valeurs)
        => valeurs.Where(v => colonnes.Contains(v.Key) || v.Key.EndsWith("_ID_DSRCS", StringComparison.Ordinal) || v.Key.EndsWith("_ID_DRGNT", StringComparison.Ordinal)
                              || v.Key.EndsWith("_ID_INSPM", StringComparison.Ordinal) || v.Key.EndsWith("_ID_ACTRC", StringComparison.Ordinal))
                  .ToDictionary(v => v.Key, v => v.Value);

    /// <summary>Le dossier du greffe qui porte deja le SIREN <paramref name="siren"/> : son numero de gestion ; null sinon. Avec <paramref name="types"/>,
    /// seulement un dossier EN COURS (non radié) d'un de ces types : celui-là interdit d'en créer un deuxième.</summary>
    // fix-ok: cause mesurée (lot 3 du plan-9ec7f16d, 22/12/2026) -- tout dossier du même SIREN, radié ou d'un autre registre compris, faisait refuser
    // l'immatriculation : 515 des 3 787 A1_C (une reprise après cessation a son ancien dossier radié ici), 93 des 429 IAC (un agent commercial est aussi
    // commerçant), 27 des 263 B1_T validées par RIG v2 depuis 2025. RIG v2 n'en refuse aucune (ULT_G1SIR02.cls ne contrôle que la clé) ; restent
    // refusés les doublons vrais, un dossier en cours du même type (29, 4 et aucune des mêmes demandes) -- ECART voulu, plus strict que RIG v2.
    private static async Task<string?> DossierDuSirenAsync(GesteEnCours geste, string siren, CancellationToken ct, string[]? types = null)
    {
        var filtre = types is null ? "" : $" AND DateRadiation IS NULL AND TypeRcs IN ({string.Join(", ", types.Select(t => $"'{t}'"))})";
        await using var r = await geste.LireAsync($"SELECT TOP (1) NumeroGestion FROM rcs.Dossier WHERE Genre = 'Rcs' AND Siren = @s{filtre} ORDER BY Id", ct, new SqlParameter("@s", siren));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroGestion") : null;
    }

    /// <summary>Ce que la forme juridique décide d'une immatriculation (ref.FormeJuridique = FORME_JURIDIQUE_UTI) : la file de son numéro de gestion
    /// (« B » commerciale, « D » civile), si elle dépose ses comptes (DcaObligatoire 1), si son siège est à l'étranger, si son délai d'assemblée est variable
    /// (une SAS) ; tout vide pour une forme inconnue.</summary>
    private sealed record RegleForme(string File, bool DeposeComptes, bool SiegeEtranger, bool AgoVariable);

    private static async Task<RegleForme> RegleFormeAsync(GesteEnCours geste, string forme, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(FileNumeroGestion, '') AS FileGestion, ISNULL(DcaObligatoire, '') AS Dca, CONVERT(nvarchar(4), ISNULL(SiegeEtranger, 0)) AS Etranger,
                   ADelaiTenueAgoVariable AS AgoVariable
            FROM ref.FormeJuridique WHERE Code = @f
            """, ct, new SqlParameter("@f", forme));
        return await r.ReadAsync(ct) ? new RegleForme(FormeLigne.Texte(r, "FileGestion").Trim(), FormeLigne.Texte(r, "Dca") == "1", FormeLigne.Texte(r, "Etranger") == "1", r["AgoVariable"] is true)
                                     : new RegleForme("", false, false, false);
    }

    /// <summary>Celui dont l'adresse devient confidentielle, son nom de naissance d'abord (ULT_CMPMNTOBS) : « DUPONT Anne nom d'usage : MARTIN ».</summary>
    internal static string NomOccultation(string? nom, string? prenoms, string? nomUsage) =>
        $"{nom} {prenoms}{(string.IsNullOrWhiteSpace(nomUsage) ? "" : $" nom d'usage : {nomUsage.Trim()}")}".Trim();

    /// <summary>Les bénéficiaires à signaler (ULT_AVBECODEEV._AlerterDroitVoteNonRenseigne) : dans une SARL (forme INSEE 54xx), chaque part donne une voix (L. 223-28 du code de commerce) ; un majeur à la date
    /// d'effet qui détient du capital en direct et en pleine propriété sans aucun droit de vote est sans doute mal saisi. Le reste ne se vérifie pas (indivision, nue-propriété, mineur) : rien n'est dit.</summary>
    internal static async Task<IEnumerable<string>> AlertesDroitsVoteAsync(GesteEnCours geste, string forme, IEnumerable<(string Nom, DateTime? Naissance, DateTime? Effet, double? Capital, double? Votes, IReadOnlyList<Detention> Parts)> beneficiaires, CancellationToken ct)
    {
        var suspects = beneficiaires.Where(b => b is { Naissance: { } ne, Effet: { } effet } && ne <= effet.AddYears(-18) && !(b.Votes > 0) && !b.Parts.Any(p => p.Votes > 0)
                                               && LigneModalites(b.Capital, b.Votes, b.Parts)["CapitalDirectPlein"] is double and > 0).ToList();
        if (suspects.Count == 0 || forme.Length == 0) return [];
        await using (var r = await geste.LireAsync("SELECT 1 FROM edi.EquivalenceCode WHERE Partenaire = @p AND Liste = 'ref.FormeJuridique' AND CodeGreffe = @f AND CodePartenaire LIKE '54%'", ct,
            new SqlParameter("@p", Import.ReglesEquivalences.Nfeai), new SqlParameter("@f", forme)))
            if (!await r.ReadAsync(ct)) return [];
        return suspects.Select(b => $"Le bénéficiaire effectif {b.Nom} détient des parts de SARL sans droit de vote déclaré : la saisie des droits de vote est peut-être manquante.");
    }

    /// <summary>Le NIC du premier établissement d'une entreprise : « 0001 » et la clé qui rend le SIRET divisible par dix (somme de Luhn). Vérifié sur les
    /// 12 928 établissements « 0001x » des B1_C, D1, A1_C et IAC de RIG_DEV depuis 2025 : 12 928 clés justes ; 6 030 des 6 037 d'une B1_C sont ce NIC.</summary>
    internal static string PremierNic(string siren)
    {
        var sansCle = siren + "0001";
        var somme = sansCle.Select((c, i) => (c - '0') * (i % 2 == 0 ? 2 : 1)).Sum(v => v > 9 ? v - 9 : v);
        return "0001" + ((10 - somme % 10) % 10).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Vrai si le dirigeant de fonction <paramref name="fonction"/> est interrogé au casier judiciaire (R_FONCTIONDI_SAISIE_CASIER :
    /// rcs.FonctionDirigeant.AvecCasier).</summary>
    internal static async Task<bool> AuCasierAsync(GesteEnCours geste, string fonction, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT AvecCasier FROM rcs.FonctionDirigeant WHERE Code = @f", ct, new SqlParameter("@f", fonction));
        return !await r.ReadAsync(ct) || r.GetBoolean(0);
    }

    /// <summary>Le dossier secondaire (B2) en cours du greffe qu'une transformation (MB2B1) fait principal : son id, son numéro de gestion, sa date
    /// d'immatriculation et l'inscrit PM que la B2 a posé (sa forme : INSCRIT_PM 136474 de la B2 D2608300552 de RIG_DEV).</summary>
    private sealed record DossierSecondaire(int Id, string Gestion, DateTime Immatriculation, bool AInscrit);

    /// <summary>Le dossier B2 en cours (état 1) du SIREN, verrouillé pour le geste ; null s'il n'y en a pas.</summary>
    private static async Task<DossierSecondaire?> DossierSecondaireAsync(GesteEnCours geste, string siren, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id, d.NumeroGestion, d.DateImmatriculation,
                   CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM rcs.DossierMorale AS p WHERE p.IdDossier = d.Id) THEN 1 ELSE 0 END) AS AInscrit
            FROM rcs.Dossier AS d WITH (UPDLOCK)
            WHERE d.Genre = 'Rcs' AND d.Siren = @s AND d.TypeRcs = 'B2' AND d.EtatDossier = '1'
            ORDER BY d.Id DESC
            """, ct, new SqlParameter("@s", siren));
        if (!await r.ReadAsync(ct)) return null;
        return new DossierSecondaire(r.GetInt32(0), FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.DateDe(r, "DateImmatriculation") ?? geste.Maintenant.Date,
                                     r.GetBoolean(3));
    }

    /// <summary>Le dernier rang des mentions du dossier : celles d'une transformation suivent (MNTOB_NUM_ORDRE est un rang du dossier).</summary>
    private static async Task<short> DerniereMentionAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.Mention", "Ordre", ct)) return 0;
        await using var r = await geste.LireAsync("SELECT ISNULL(MAX(Ordre), 0) FROM rcs.Mention WHERE IdDossier = @d", ct,
            new SqlParameter("@d", idDossier));
        return await r.ReadAsync(ct) ? Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture) : (short)0;
    }

    /// <summary>
    /// CE QUE LE DOSSIER SECONDAIRE D'UNE MB2B1 PORTE DEJA : une demande de transformation est rattachée à son dossier B2 dès son arrivée (catégorie
    /// 1013 « Transformation d'un B2 en B1 », CTGR_CREATION_DOSSIER 0 ; DMND_ID_DSRCS 178622 de la MB2B1 D2604100459 de RIG_DEV). Le SIREN, la
    /// dénomination, la forme et le sigle de l'entreprise, et l'ancien siège -- le siège hors ressort HRM de la B2, son greffe et son adresse (441965,
    /// greffe 7301, devenu AHRM) -- remplissent les champs vides que la saisie du guichet unique (RepriseAsync) n'a pas remplis.
    /// </summary>
    private static async Task RepriseSecondaireAsync(GesteEnCours geste, int idDemande, Dictionary<string, string> reprises, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT d.Siren, e.Denomination, e.FormeJuridique, e.Sigle, h.CodeGreffe AS CodeGreffe, a.NumeroVoie, a.TypeVoie, a.NomVoie, a.CodePostal, a.Localite
            FROM rcs.DemandeLiee AS m
            JOIN rcs.Dossier AS d ON d.Id = m.IdDossier
            JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            OUTER APPLY (SELECT TOP (1) x.CodeGreffe, x.IdAdresse FROM rcs.Etablissement AS x
                         WHERE x.IdDossier = d.Id AND x.TypeAdresse = 'HRM' AND x.EstSupprime = 0 ORDER BY x.Id DESC) AS h
            LEFT JOIN rcs.Adresse AS a ON a.Id = h.IdAdresse
            WHERE m.Id = @id AND d.TypeRcs = 'B2'
            """, ct, new SqlParameter("@id", idDemande));
        if (!await r.ReadAsync(ct)) return;
        void Poser(string etape, string champ, string valeur) { if (valeur.Trim().Length > 0) reprises.TryAdd(GesteEcran.Cle(etape, champ), valeur.Trim()); }
        Poser(EtapeDossier, ChampSiren, FormeLigne.Texte(r, "Siren"));
        Poser(EtapeEntreprise, ChampDenomination, FormeLigne.Texte(r, "Denomination"));
        Poser(EtapeEntreprise, ChampForme, FormeLigne.Texte(r, "FormeJuridique"));
        Poser(EtapeEntreprise, ChampSigle, FormeLigne.Texte(r, "Sigle"));
        Poser(EtapeTransfert, ChampGreffeOrigine, FormeLigne.Texte(r, "CodeGreffe"));
        Poser(EtapeTransfert, ChampAncienVoie, string.Join(" ", new[] { FormeLigne.Texte(r, "NumeroVoie"), FormeLigne.Texte(r, "TypeVoie"), FormeLigne.Texte(r, "NomVoie") }
            .Where(p => p.Trim().Length > 0).Select(p => p.Trim())));
        Poser(EtapeTransfert, ChampAncienCp, FormeLigne.Texte(r, "CodePostal"));
        Poser(EtapeTransfert, ChampAncienCommune, FormeLigne.Texte(r, "Localite"));
    }

    /// <summary>La notification de la formalité au greffe de l'immatriculation principale (ANOTIF_1_IMP, règle de destinataire NOTIF_IG) : B2 (368 des
    /// 370 validées depuis 2025, non différée) et MB2B1 (35 sur 35).</summary>
    internal const string EditionNotification = "ANOTIF_1_IMP";

    /// <summary>Pose la règle de destinataire NOTIF_IG sur la ligne d'édition de la notification, comme RIG v2 (LGEDT_REGLE_DESTINATAIRE des B2 et
    /// MB2B1 de RIG_DEV) : le service d'édition l'adresse au greffe de l'immatriculation principale. Une base sans la colonne ne la porte pas.</summary>
    internal static async Task NotificationGreffeAsync(GesteEnCours geste, int idLigne, CancellationToken ct)
    {
        if (await DemandeClotureeV2.ColonneAsync(geste, "v2.LIGNE_EDITION", "LGEDT_REGLE_DESTINATAIRE", ct))
            await geste.EcrireAsync("UPDATE v2.LIGNE_EDITION SET LGEDT_REGLE_DESTINATAIRE = 'NOTIF_IG' WHERE LGEDT_ID_LGEDT = @id", ct, new SqlParameter("@id", idLigne));
    }
}

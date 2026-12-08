using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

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
/// v2.ETAPE / OPERATION / ULT -- chaque champ y nomme sa TABLE et sa COLONNE (lu dans RIG_DEV le 03/12/2026 sur la demande 7035482, ARCH
/// MARKET) ; et ce qu'une B1_C VALIDEE a ecrit, table par table (demande 7029838, A PLUS DANS LE BUS, dossier 214692, action 1549833 ;
/// meme profil sur les 300 B1_C validees les plus recentes de RIG_DEV). Sources VB6 : D:\RigApplication\Source\VB6\Bin Ult.
///
/// CE QUE « Valider la formalité » CONTROLE (avant toute ecriture ; un refus met le champ en rouge, toutes les erreurs a la fois) :
///   1. la demande, si un numero est saisi : une B1_C du greffe, ni validee, ni terminee, ni refusee, ni supprimee ; la date d'arrivee (RACR_1A
///      « 1DT02 Date Arrivée », obligatoire ; vide pour une demande recue : sa date de creation, proposee par « Vérifier ») pas apres le jour ;
///   2. le SIREN (ULT_ALABRONE\ULT_G1SIR02.cls:61-125 : longueur 9, chiffres, cle de Luhn, au mot pres) et qu'aucun dossier du greffe ne le porte
///      deja (RDOS_1C « TITREROUGE Siren disponible ») ; la date d'immatriculation (RDOS_1C 5DTW, le jour si vide) pas apres le jour ;
///   3. l'entreprise : denomination et forme juridique obligatoires (RIPM_RL 1AP21, 1CD02), la forme connue de FORME_JURIDIQUE_UTI ; le capital
///      (ULT_MLALISSE_LOT1\ULT_VERIFCAPS.cls:61-160, au mot pres : numerique, positif, renseigne quand R_FORMEJURID_VERIF_CAPITAL l'exige sauf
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
///   - l'adresse du siege et le domicile de chaque dirigeant (rec.Adresse = ADRESSE_BASE) ; l'entreprise (rec.Entreprise = ENTREPRISE : SIREN,
///     civilite « PM », designation, forme, NAF, etat 3, sans fiche sommaire) ; le DOSSIER (rec.DossierRcs = DOSSIER_RCS : type B1, numero de
///     gestion, SIREN, immatriculation et premiere immatriculation, motif C, etat 1, etat info 1, etat VAX 0101, mises a jour du jour) ;
///   - l'inscrit PM (v2.INSCRIT_PM : denomination, sigle, nom commercial, forme, associe unique, duree, expiration, cloture statutaire jjmm,
///     BODACC a publier) et son capital (v2.CAPITAL) ; l'activite du dossier et celle de l'etablissement (v2.ACTIVITE) ;
///   - le siege SPM et l'etablissement principal EPM (v2.ETABLISSEMENT : NIC 00011, categorie SEP, etat CFE O, greffe, origine C, exploitation
///     D, debut, enseigne, permanent) ;
///   - l'action du registre (rec.ActionRegistre = ACTION_RCS : arrivee, B1_C, etat 1, etat info 1), son inscription (v2.INSCRIPTION_RCS : type
///     I, date de formalite, envoi INPI), son evenement CCREB (v2.EVENEMENT_RCS « Constitution d'une société commerciale par création du
///     <debut> », objet du depot), son depot (v2.DEPOT_RCS categorie A, saisie simplifiee, etat VAX 0101) et ses actes (v2.ACTE_DEPOSE : STC,
///     BANQ, LSOU « <piece> du <date> », commandables) ; la mention CCREB (v2.MENTION_OBSERVATION, numero = le chronologique) ;
///   - le premier exercice (v2.EXERCICE : type 1, limite d'AGO cloture + 6 mois, limite de depot + 8 mois, au dernier jour du mois, non depose,
///     precedent ressort, etat DCA 00) ;
///   - chaque dirigeant (v2.DIRIGEANT : fonction, personne physique, nouveau « N », ordre ; v2.DIRIGEANT_PP : identite) et sa demande au
///     casier judiciaire national (v2.CASIER_JUDICIAIRE : etat 1 « à envoyer », motif IRC, que le service CJN de RIG v2 reprend) ;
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
/// flux INPI (v2.ETAPE / OPERATION / ULT de la demande, ULT_TABLE et ULT_ATTRIBUT nommant la colonne, ULT_VALEUR la valeur : 7035482, ARCH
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
/// LES PERSONNES MORALES (lot 29 du plan-0b5d53ce, 05/12/2026) : un dirigeant personne morale (RDPM_1C, une ligne « fonction ; dénomination ; forme ;
/// SIREN ; siège ; civilité, nom, prénoms, naissance, lieu, nationalité et domicile du représentant ») s'écrit en DIRIGEANT (personne morale, au siège),
/// DIRIGEANT_PM et REPRESENTANT_PM (rang 1) ; un dirigeant personne morale suffit à la place du premier dirigeant personne physique. Une personne morale
/// bénéficiaire (« PM ; dénomination ; SIREN ; siège ; % capital ; % droits de vote ») s'écrit en BENEFICIAIRE_EFFECTIF (BENEF_DENOMINATION, BENEF_NUM_SIREN,
/// BENEF_SIEGE). Une détention indirecte (« bénéficiaire N ; société ; SIREN ; siège ; % capital ; % droits de vote ») porte la part de la société
/// dans BEN_EFFEC_MODAL_CTRL (CAP_PM_* et DV_PM_*, en pleine propriété ; son identité en BENMC_DENOMINATION, BENMC_NUM_SIREN, BENMC_SIEGE, BENMC_ID_ADRBS) :
/// le total du bénéficiaire l'inclut, et sa détention directe en est le reste. Schémas : BaseDeDonnées\RigDatabase\dbo\Tables\DIRIGEANT_PM.sql,
/// REPRESENTANT_PM.sql, BENEFICIAIRE_EFFECTIF.sql, BEN_EFFEC_MODAL_CTRL.sql ; sens des colonnes : diversBE.cs (DET_VOTE, TIT_CAPITAL) et
/// ULT_LIASCFE_2.cs:2740 (BENMC_DENOMINATION porte une société dirigeante). Une seule société intermédiaire par bénéficiaire : au-delà, refus.
///
/// NON REPRIS (nommes, le message du geste les repete) : la reponse au guichet unique (DEMAT_MAJFO, que le flux INPI de RIG v2 envoie) apres
/// une validation ou une decision ; le passage CFE (PASSAGE_CFE,
/// etapes RM0) ; les numeros de piece d'identite des
/// dirigeants et des representants ; les detentions en indivision ou en nue-propriete (MODCTRLBE : la V3 ne saisit que la detention directe et la
/// detention par une societe, en pleine propriete) ; au refus, la copie CFE de la notification (ARECLARET_34_IMP, rang 6 : 1 refus sur 158 dans
/// RIG_DEV, sa regle n'est pas lue).
/// A QUALIFIER, ni tenu pour fait ni pour manquant (lot 18, 04/12/2026) : le Kbis XML du service Kbis.
/// fix-ok: lot 18 -- cause mesuree par grep (04/12/2026, D:\RigApplication\Source, tous types de fichiers) : 3MAJKBIS n'apparait que dans ULT_3MAJKBIS.cs et son csproj ; sa configuration en base (dbo.ULT de RIG_DEV) n'est pas relue ici (lecture refusee par le garde-fou).
/// Lu dans les sources RIG v2 : la regeneration du Kbis (MiseAjourKBisXml, GenererKBisXml) n'a aucun appelant identifie comme une formalite
/// d'immatriculation : ShowKbis (EtapeRCS\Rig_Etape_Dossier_Rcs\ToolsRcs.cs:112) et AttenteImmatriculation (RCS\Exe,
/// FrmAttenteImmatriculation.cs:188-216) ne font qu'afficher le Kbis. L'etape ULT « 3MAJKBIS » (ULT_3MAJKBIS.cs:19, regeneration si la demande
/// n'a pas d'edition KBIS_PDF) n'a aucun appelant dans la source ; si la configuration ULT d'une immatriculation la lance, la V3 la manque : a confirmer par le lot 11.
/// La formalite PROC_IMMAT n'est pas dans D:\RigApplication\Source : a qualifier par le lot 11 avant tout message.
///
/// LE TRANSFERT (B1_T, lot 29, 07/12/2026), mesure sur la demande 7028613 de RIG_DEV (D2608300013, validee le 28/04/2026) et sur les 3 024 B1_T
/// validees : un dossier de type B1 au motif T ; le siege et l'etablissement principal du greffe (SPM, EPM) ; l'ancien siege (ASM) et l'ancien
/// etablissement principal (AEPM), supprimes, au greffe d'origine et clotures par l'action (ordre 100001) ; l'immatriculation hors ressort
/// (HORS_RESSORT) ; les evenements ITRCB puis TEPMH, les mentions ITRCB puis TEPPM ; la facture 26-RCIPM, 26-40 (le 202 de RIG v2), 26-52 et la taxe
/// BODACC 834 du tarif de l'annonce ITRCB (ULT_ADD_BOD1.cs) ; l'annonce BODACC A0024 (« suite au transfert du siege hors ressort ») ; les editions
/// (lettre, Kbis, certificat, facture, notification ANOTIF) : leurs lignes ne sont pas comparees a RIG_DEV dans ce lot. Le titre BE n'y est pas facture
/// (0 sur 3 024) ; la declaration BE est facultative (1 529 sur 3 024 en portent une).
/// ECARTS, nommes et non reproduits : la facture de la demande 7028613 porte en plus 26-49 (9,68 €), 26-84-2 (33,80 €) et 801 (1,56 €) ; ces lignes
/// sont conditionnelles (801 sur 793 des 3 024 transferts), leur regle n'est pas reprise. L'annonce A0024, ecrite, n'est pas rapprochee de la demande
/// 7028613 (BDCCR_ID_DMND_TE ne la lie pas) : son contenu n'est pas compare. Le NIC des etablissements neufs (une sequence du greffe dans RIG_DEV ;
/// 00011, comme en creation, ici) ; la notification ANOTIF (100 % des demandes INPI, 68 % des autres : posee a chaque transfert) ; l'etablissement
/// principal d'origine est toujours saisi ici (74 % dans RIG_DEV). La reclamation, la mise en attente et le refus d'un transfert ne sont pas repris :
/// ils sont refuses par leur nom (MessageDecisionTransfert), faute de la facture RCSIMPMTR1 et de REJETRCS.
/// NON ECRIT, reste a faire dans ce lot : l'immatriculation d'un commercant (A1_C, processus 875 de RIG v2, 35 etapes). Mesure dans RIG_DEV le
/// 07/12/2026 : sa creation est l'evenement ICRE (26 235 des 28 343 A1_C validees) et son annonce BODACC A0010 (tarif 0). Refusee par son nom (RefusCode).
/// </summary>
// fix-ok: mesure dans RIG_DEV le 03/12/2026 -- une demande de l'INPI arrive avec son action du registre et son numero d'arrivee (demande
// 7035482 : action 1550492, 26r019503) ; la validation V3 en creait une seconde, d'un nouveau numero RA1 : elle reprend desormais celle de
// la demande. Et « Réclamation ou refus » etait refuse faute du socle ReclamationRefusV2 (reuni sur main par le lot 5) : il est branche.
internal sealed class EcrivainImmatriculation : IEcrivainEcran
{
    internal const string NomEcran = "Immatriculation d'une société";
    internal const string CodeProcessus = LecteurImmatriculation.CodeProcessus;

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

    internal const string ChampDemande = "N° de la demande", ChampArrivee = "Date d'arrivée", ChampSiren = "SIREN", ChampImmat = "Date d'immatriculation",
                          ChampDenomination = "Dénomination", ChampSigle = "Sigle", ChampNomCommercial = "Nom commercial", ChampForme = "Forme juridique",
                          ChampAssocieUnique = "Associé unique", ChampDuree = "Durée en années", ChampCapital = "Capital", ChampMonnaie = "Monnaie",
                          ChampVariable = "Capital variable", ChampNumeroVoie = "N° de voie", ChampTypeVoie = "Type de voie", ChampVoie = "Voie",
                          ChampComplement = "Complément d'adresse", ChampCodePostal = "Code postal", ChampCommune = "Commune",
                          ChampDebut = "Date de début d'activité", ChampEnseigne = "Enseigne", ChampActivite = "Activité déclarée", ChampNaf = "Code NAF",
                          ChampFonction = "Fonction", ChampCivilite = "Civilité", ChampNom = "Nom", ChampPrenoms = "Prénoms", ChampNomUsage = "Nom d'usage",
                          ChampNaissance = "Date de naissance", ChampLieu = "Lieu de naissance", ChampDepartement = "Département de naissance",
                          ChampPays = "Pays de naissance", ChampNationalite = "Nationalité", ChampDomVoie = "Domicile — voie",
                          ChampDomCp = "Domicile — code postal", ChampDomCommune = "Domicile — commune", ChampAutres = "Autres dirigeants",
                          ChampStatuts = "Date des statuts", ChampFonds = "Date de l'attestation de dépôt des fonds",
                          ChampSouscripteurs = "Date de la liste des souscripteurs", ChampCloture = "Date de clôture";

    // fix-ok: cause mesurée (lot 29, 05/12/2026) -- le descripteur Formalites.cs n'a ni zone « Dirigeants personnes morales » ni « Détentions
    // indirectes » (lu : Marche « Dirigeants » et « Bénéficiaires effectifs »), et Valider refuse toute saisie non lue (SaisiesLues, ligne ~228) :
    // les deux zones sont donc ajoutées ici, au descripteur et à SaisiesLues.
    /// <summary>Les zones des personnes morales (RDPM_1C : un dirigeant personne morale et son représentant permanent, une ligne chacun) et des
    /// détentions indirectes (MODCTRLBE, IND_PM : une société intermédiaire par bénéficiaire, une ligne chacune).</summary>
    internal const string ChampDirigeantsPm = "Dirigeants personnes morales", ChampDetentionsIndirectes = "Détentions indirectes";

    // fix-ok: cause mesurée (lot 29, 05/12/2026) -- DemandeAsync refusait toute demande dont le code n'est pas B1_C (RefusCode générique) : une
    // demande B1_T (Jeux/PROC_IMMAT.sql, demande 1101014) ne pouvait ni s'ouvrir ni contrôler ses champs d'origine (HORS_RESSORT, ETABLISSEMENT ASM et
    // AEPM : aucun champ dans le descripteur, mesuré à 0). Le code B1_T est lu de la demande, la case « transfert » le dit pour une formalité neuve.
    /// <summary>La demande de transfert (B1_T) : son code, son étape « Transfert depuis un autre ressort » et ses champs (Formalites.cs).</summary>
    internal const string CodeTransfert = LecteurImmatriculation.CodeTransfert;
    internal const string EtapeTransfert = "Transfert depuis un autre ressort", ChampTransfert = "Immatriculation par transfert (B1_T)",
                          ChampGreffeOrigine = "Greffe d'origine", ChampGestionOrigine = "N° de gestion hors ressort",
                          ChampImmatOrigine = "Date d'immatriculation hors ressort", ChampEffetTransfert = "Date d'effet du transfert",
                          ChampAncienVoie = "Ancien siège — voie", ChampAncienCp = "Ancien siège — code postal", ChampAncienCommune = "Ancien siège — commune",
                          ChampAutreAdresse = "Ancien établissement principal à une autre adresse", ChampPrincipalVoie = "Ancien établissement principal — voie",
                          ChampPrincipalCp = "Ancien établissement principal — code postal", ChampPrincipalCommune = "Ancien établissement principal — commune";

    /// <summary>Les champs de l'étape « Transfert depuis un autre ressort » (hors la case) : lus seulement pour un B1_T, refusés sinon.</summary>
    private static readonly string[] ChampsTransfert =
        [ChampGreffeOrigine, ChampGestionOrigine, ChampImmatOrigine, ChampEffetTransfert, ChampAncienVoie, ChampAncienCp, ChampAncienCommune,
         ChampAutreAdresse, ChampPrincipalVoie, ChampPrincipalCp, ChampPrincipalCommune];

    /// <summary>Les évènements et mentions d'une immatriculation par transfert (B1_T), relevés dans RIG_DEV (demande D2608300013, validée le
    /// 28/04/2026) : l'annonce ITRCB (BODACC A0024, tarif 4 : taxe article 834), l'évènement TEPMH (établissement principal hors ressort), et les
    /// mentions ITRCB et TEPPM. La création (B1_C) reste CCREB.</summary>
    internal const string EvenementCreation = "CCREB", EvenementTransfert = "ITRCB", EvenementTransfertPrincipal = "TEPMH",
                          MentionTransfert = "ITRCB", MentionTransfertPrincipal = "TEPPM";

    /// <summary>Le descriptif de l'annonce ITRCB (RIG_DEV, annonce 743814 : « Immatriculation d'une personne morale suite au transfert du siège hors
    /// ressort. » ; ULT_GERBODIMR.cls:622).</summary>
    internal const string DescriptifTransfert = "Immatriculation d'une personne morale suite au transfert du siège hors ressort.";

    /// <summary>Le refus d'une réclamation, d'une mise en attente ou d'un refus d'un transfert : sa facture de décision (RCSIMPMTR1, REJETRCS) n'est pas
    /// encore reprise par la V3 (DeciderAsync écrit le code B1_C de la demande). Rien n'est enregistré.</summary>
    internal const string MessageDecisionTransfert = "Réclamation, mise en attente ou refus d'une immatriculation par transfert (B1_T) : sa facture " +
                                                     "de décision n'est pas encore reprise par la V3. Rien n'est enregistré.";

    /// <summary>Les cases de l'etape « Éditions ».</summary>
    internal const string SansLettre = "Sans lettre d'envoi", SansFacture = "Sans facture", SansKbis = "Sans Kbis", SansCertificat = "Sans certificat de dépôt";

    private static readonly string[] Facturation =
        [FacturationV2.ChampClient, FacturationV2.ChampExpedition, FacturationV2.ChampArticles, FacturationV2.ChampMode, FacturationV2.ChampMontant,
         FacturationV2.ChampTitre, FacturationV2.ChampBanque, FacturationV2.ChampPayeur];

    /// <summary>Les seules saisies que « Valider la formalité » lit : toute autre saisie remplie refuse le geste (un champ ignore donnerait un
    /// dossier qui ne dit pas ce que l'agent a saisi, comme EcrivainComptesAnnuels.SaisiesLues).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)),
        .. new[] { ChampSiren, ChampImmat }.Select(c => GesteEcran.Cle(EtapeDossier, c)),
        .. new[] { ChampDenomination, ChampSigle, ChampNomCommercial, ChampForme, ChampAssocieUnique, ChampDuree, ChampCapital, ChampMonnaie, ChampVariable }
            .Select(c => GesteEcran.Cle(EtapeEntreprise, c)),
        .. new[] { ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ChampDebut, ChampEnseigne }
            .Select(c => GesteEcran.Cle(EtapeSiege, c)),
        .. new[] { ChampActivite, ChampNaf }.Select(c => GesteEcran.Cle(EtapeActivite, c)),
        .. new[] { ChampFonction, ChampCivilite, ChampNom, ChampPrenoms, ChampNomUsage, ChampNaissance, ChampLieu, ChampDepartement, ChampPays,
                   ChampNationalite, ChampDomVoie, ChampDomCp, ChampDomCommune, ChampAutres }.Select(c => GesteEcran.Cle(EtapeDirigeants, c)),
        GesteEcran.Cle(EtapeDirigeants, ChampDirigeantsPm),
        .. new[] { ChampStatuts, ChampFonds, ChampSouscripteurs }.Select(c => GesteEcran.Cle(EtapeActes, c)),
        GesteEcran.Cle(EtapeExercice, ChampCloture),
        .. new[] { ChampDateEffet, ChampBeneficiaires }.Select(c => GesteEcran.Cle(EtapeBeneficiaires, c)),
        GesteEcran.Cle(EtapeBeneficiaires, ChampDetentionsIndirectes),
        .. new[] { ChampTransfert }.Concat(ChampsTransfert).Select(c => GesteEcran.Cle(EtapeTransfert, c)),
        .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
        .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis, SansCertificat]),
        .. ReclamationRefusV2.Saisies,
        GesteEcran.Cle(EtapeReclamation, ChampLettreRefus),
    ];

    /// <summary>Le type de l'evenement attendu d'une formalite reclamee, refusee ou mise en attente : RINFO, la valeur d'office du moteur
    /// (5RCR_1, G5EVA, ULT 2EVATRINFO) -- 1 718 evenements des B1_C de RIG_DEV depuis 2025 sur 1 718 (hors RETOURNER) ; RETOURNER, l'evenement
    /// qu'un refus ajoute (158 refus sur 158).</summary>
    internal const string TypeEvenementAttendu = "RINFO", TypeEvenementRetour = "RETOURNER";

    // fix-ok: lot 18 (plan-0b5d53ce, 04/12/2026) -- cause mesurée : « Kbis XML non repris » était une affirmation non vérifiée (la formalité
    // PROC_IMMAT n'est pas dans D:\RigApplication\Source, et aucun appel de régénération du Kbis n'y est une formalité d'immatriculation) ;
    // elle sort de la liste des « non repris » et passe en « à qualifier » (lot 11). Le message du jeu PROC_IMMAT suit.
    /// <summary>Ce que le message du geste rappelle de ce que la V3 ne fait pas encore (voir NON REPRIS).</summary>
    internal const string NonRepris = "Non repris par la V3 : le passage CFE, la réponse au guichet unique (INPI), " +
                                      "les pièces d'identité des dirigeants et des représentants, " +
                                      "les détentions en indivision ou en nue-propriété.";

    public string Procedure => "PROC_IMMAT";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    /// <summary>Un dirigeant personne physique saisi (RDIR_1S, RDPP_1C, RCJU_1C).</summary>
    private sealed record Dirigeant(string Fonction, string Civilite, string Nom, string Prenoms, string? NomUsage, DateTime Naissance, string Lieu,
                                    string? Departement, string Pays, string Nationalite, string Voie, string CodePostal, string Commune);

    /// <summary>Un beneficiaire effectif saisi (BEEFFECTIF : INFIDBEEFF l'identite et l'adresse, MODCTRLBE les modalites de controle) :
    /// <paramref name="Dirigeant"/>, le rang (0, 1...) du dirigeant qu'il est (BENEF_ID_DRGNT : 2 988 des 4 451 beneficiaires des B1_C de
    /// RIG_DEV depuis 2025), dont il prend l'identite et le domicile ; sinon son identite et son adresse.</summary>
    private sealed record Beneficiaire(int? Dirigeant, string? Civilite, string Nom, string Prenoms, DateTime? Naissance, string? Lieu, string? Departement,
                                       string Nationalite, string? Voie, string? CodePostal, string? Commune, double? Capital, double? Votes,
                                       string? Denomination = null, string? Siren = null);

    /// <summary>Un dirigeant personne morale saisi (RDPM_1C : DIRIGEANT au siège, DIRIGEANT_PM, REPRESENTANT_PM). Son siège : Voie, CodePostal,
    /// Commune ; son représentant permanent, PP : Civilite à DomCommune (REPRESENTANT_PM, son identité et son domicile).</summary>
    private sealed record DirigeantPm(string Fonction, string Denomination, string Forme, string? Siren, string Voie, string CodePostal, string Commune,
                                      string Civilite, string Nom, string Prenoms, DateTime Naissance, string Lieu, string Nationalite,
                                      string DomVoie, string DomCp, string DomCommune);

    /// <summary>La société intermédiaire d'une détention indirecte (MODCTRLBE, IND_PM) d'un bénéficiaire : son identité, son siège, et la part du
    /// capital et des droits de vote qu'elle porte (le total du bénéficiaire l'inclut).</summary>
    private sealed record Detention(string Denomination, string? Siren, string Voie, string CodePostal, string Commune, double Capital, double Votes);

    /// <summary>La demande recue : son id, son numero, son nom, son affaire, sa date de creation, le guichet unique ; son etat, son numero de
    /// liaison (J... de l'INPI), et l'action du registre que son arrivee a creee (DMND_ID_ACTRC : une demande de l'INPI l'a des son arrivee,
    /// avec son numero RA1 -- demande 7035482, action 1550492, arrivee 26r019503).</summary>
    private sealed record DemandeRecue(int Id, string Numero, string Nom, int? IdAffaire, DateTime? Creation, bool Inpi, string Etat = "A",
                                       string Liaison = "", int? IdAction = null, string Code = CodeProcessus);

    /// <summary>Une adresse saisie d'un transfert : voie, code postal, commune (l'ancien siège et l'ancien établissement principal).</summary>
    private sealed record AdresseTransfert(string Voie, string CodePostal, string Commune);

    /// <summary>Le transfert d'une société venue d'un autre ressort (B1_T) : son immatriculation d'origine (HORS_RESSORT : greffe, numéro, date), la
    /// date d'effet du transfert, son ancien siège (ASM) et son ancien établissement principal (AEPM, à l'adresse du siège sans « une autre adresse »).</summary>
    private sealed record Transfert(string Greffe, string Gestion, DateTime ImmatOrigine, DateTime Effet, AdresseTransfert AncienSiege,
                                    AdresseTransfert AncienPrincipal);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Ce que la demande recue porte deja (RepriseAsync : les valeurs que le guichet unique pose dans v2.ULT, la date d'arrivee) : la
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
        // Le type de la demande vient de son code : une B1_T, ou une formalite neuve dont la case « transfert » est cochee.
        var transfert = demande?.Code == CodeTransfert || (demande is null && Coche(Saisi(geste, EtapeTransfert, ChampTransfert)));
        // La decision de l'etape « Réclamation ou refus » (GNOVALID, les boutons Rejeter, Retourner, Attendre) : la formalite n'est pas validee.
        // Une decision sur un transfert se refuse en rouge comme sa validation : DeciderAsync ecrirait le code B1_C de la demande.
        if (ReclamationRefusV2.Decision(geste).Length > 0)
            return transfert
                ? IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision, MessageDecisionTransfert))
                : await DeciderAsync(geste, demande, ct);
        if (Saisi(geste, EtapeReclamation, ChampLettreRefus).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                $"La lettre de refus ne sert qu'à un refus : choisissez « {ReclamationRefusV2.Refuser} », ou videz-la pour valider la formalité."));
        if (demande is not null) reprises = await RepriseAsync(geste, demande, ct);
        // Une B1_T reprend sa case « transfert » ; une B1_C qui la coche est refusée (c'est une création, sa case n'a pas de sens).
        if (demande?.Code == CodeTransfert) reprises[GesteEcran.Cle(EtapeTransfert, ChampTransfert)] = "true";
        if (demande?.Code == CodeProcessus && Coche(Saisi(geste, EtapeTransfert, ChampTransfert)))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTransfert, ChampTransfert,
                "La demande est une création (B1_C) : décochez « Immatriculation par transfert (B1_T) », ou validez une demande de transfert."));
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
        if (siren.Length == 0) Rouge(EtapeDossier, ChampSiren, Obligatoire($"{EtapeDossier} › {ChampSiren}"));
        else if (ControleSiren(siren) is { } refusSiren) Rouge(EtapeDossier, ChampSiren, refusSiren);
        else if (await DossierDuSirenAsync(geste, siren, ct) is { } existant)
            Rouge(EtapeDossier, ChampSiren, $"Le SIREN {FormeLigne.Siren(siren)} est déjà porté par le dossier {FormeLigne.NumeroGestion(existant)} du greffe : une immatriculation principale crée un dossier neuf.");
        var immat = S(EtapeDossier, ChampImmat).Length > 0 ? LireDate(EtapeDossier, ChampImmat, false) : jour;
        if (immat > jour) Rouge(EtapeDossier, ChampImmat, "La date d'immatriculation doit être antérieure ou égale à la date du jour.");

        // 3. L'entreprise et son capital (VERIFCAPS).
        var denomination = Requis(EtapeEntreprise, ChampDenomination);
        var forme = S(EtapeEntreprise, ChampForme).ToUpperInvariant();
        bool? verifCapital = null;
        if (forme.Length == 0) Rouge(EtapeEntreprise, ChampForme, Obligatoire($"{EtapeEntreprise} › {ChampForme}"));
        else if (await FormeAsync(geste, forme, ct) is not { } exige)
            Rouge(EtapeEntreprise, ChampForme, $"La forme juridique « {forme} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI) : saisissez son code (SAS, SARL, SA…).");
        else verifCapital = exige;
        var variable = Coche(S(EtapeEntreprise, ChampVariable));
        decimal? capital = null;
        if (S(EtapeEntreprise, ChampCapital) is { Length: > 0 } texteCapital)
        {
            if (!decimal.TryParse(texteCapital.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var c))
                Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social n'est pas numérique.");
            else if (c < 0) Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social est négatif.");
            else capital = c;
        }
        if (verifCapital == true && !variable && (capital ?? 0) <= 0 && !erreurs.Any(e => e.Champ == GesteEcran.Cle(EtapeEntreprise, ChampCapital)))
            Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social n'est pas renseigné.");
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
        var activite = Requis(EtapeActivite, ChampActivite);

        // 4 bis. Le transfert (B1_T) : son immatriculation d'origine (HORS_RESSORT : greffe, numéro, date), son ancien siège (ASM), son ancien
        //        établissement principal (AEPM) et sa date d'effet (ITRCB, TEPMH). Sans case cochée, aucun de ces champs n'est lu : une saisie refuse, en rouge.
        Transfert? donneesTransfert = null;
        if (transfert)
        {
            var greffeOrigine = Requis(EtapeTransfert, ChampGreffeOrigine);
            if (greffeOrigine.Length > 0 && !(greffeOrigine.Length == 4 && greffeOrigine.All(char.IsAsciiDigit)))
                Rouge(EtapeTransfert, ChampGreffeOrigine, $"Le code greffe « {greffeOrigine} » doit compter quatre chiffres.");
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
            // L'ancien établissement principal est à l'adresse de l'ancien siège, sauf « une autre adresse » (AEPM, ETBLS_ID_ADRBS).
            var principal = ancien;
            if (Coche(S(EtapeTransfert, ChampAutreAdresse)))
            {
                var voiePrincipal = Requis(EtapeTransfert, ChampPrincipalVoie);
                var cpPrincipal = Requis(EtapeTransfert, ChampPrincipalCp);
                if (cpPrincipal.Length > 0 && !CodePostalFrancais(cpPrincipal))
                    Rouge(EtapeTransfert, ChampPrincipalCp, $"Le code postal « {cpPrincipal} » doit compter cinq chiffres.");
                principal = new AdresseTransfert(voiePrincipal, cpPrincipal, Requis(EtapeTransfert, ChampPrincipalCommune));
            }
            // Une valeur manquante ou illisible a déjà son message en rouge : le refus part avant toute écriture, ces repli ne servent pas.
            donneesTransfert = new Transfert(greffeOrigine, gestionOrigine, immatOrigine ?? jour, effetTransfert ?? jour, ancien, principal);
        }
        else
            foreach (var champ in ChampsTransfert.Where(c => Saisi(geste, EtapeTransfert, c).Length > 0))
                Rouge(EtapeTransfert, champ, "Ce champ ne sert qu'à une immatriculation par transfert (B1_T) : cochez « Immatriculation par transfert (B1_T) », ou videz-le.");

        // 5. Les dirigeants : une personne physique (RDIR_1S, RDPP_1C, RCJU_1C) et, en plus ou seule, une personne morale (RDPM_1C). Un dirigeant
        //    personne morale suffit : le premier dirigeant personne physique est alors facultatif (une SAS dont le président est une personne morale).
        var avertissements = new List<string>();
        var dirigeants = new List<Dirigeant>();
        var lignesPm = S(EtapeDirigeants, ChampDirigeantsPm).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sansPp = lignesPm.Length > 0 && new[] { ChampFonction, ChampCivilite, ChampNom, ChampPrenoms, ChampNaissance, ChampLieu, ChampDomVoie, ChampDomCp, ChampDomCommune }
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
        var lieu = sansPp ? "" : RequisPp(ChampLieu);
        var domVoie = sansPp ? "" : RequisPp(ChampDomVoie);
        var domCp = sansPp ? "" : RequisPp(ChampDomCp);
        var domCommune = sansPp ? "" : RequisPp(ChampDomCommune);
        if (naissance is { } n0 && n0 < jour && fonction.Length > 0 && civilite.Length > 0 && nom.Length > 0 && prenoms.Length > 0 && lieu.Length > 0
            && domVoie.Length > 0 && domCp.Length > 0 && domCommune.Length > 0)
            dirigeants.Add(new Dirigeant(fonction, civilite, nom.ToUpperInvariant(), prenoms, NulSiVide(S(EtapeDirigeants, ChampNomUsage)), n0, lieu,
                NulSiVide(S(EtapeDirigeants, ChampDepartement)), S(EtapeDirigeants, ChampPays) is { Length: > 0 } p ? p.ToUpperInvariant() : "FRA",
                S(EtapeDirigeants, ChampNationalite) is { Length: > 0 } nat ? nat.ToUpperInvariant() : "FRA", domVoie, domCp, domCommune));
        var ligneAutre = 0;
        foreach (var ligne in S(EtapeDirigeants, ChampAutres).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ligneAutre++;
            var x = ligne.Split(';').Select(t => t.Trim()).ToArray();
            DateTime? ne = x.Length > 4 ? Date(x[4]) : null;
            if (x.Length != 11 || x[0].Length == 0 || x[1].Length == 0 || x[2].Length == 0 || x[3].Length == 0 || ne is null || x[5].Length == 0
                || x[8].Length == 0 || x[9].Length == 0 || x[10].Length == 0)
            {
                Rouge(EtapeDirigeants, ChampAutres, $"Ligne {ligneAutre} illisible : « fonction ; civilité ; nom ; prénoms ; date de naissance (aaaa-mm-jj) ; lieu ; département ; nationalité ; voie ; code postal ; commune », onze parties, toutes sauf le département obligatoires.");
                continue;
            }
            if (await FonctionAsync(geste, x[0].ToUpperInvariant(), ct) is null)
            {
                Rouge(EtapeDirigeants, ChampAutres, $"Ligne {ligneAutre} : la fonction « {x[0]} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT).");
                continue;
            }
            if (ne >= jour) { Rouge(EtapeDirigeants, ChampAutres, $"Ligne {ligneAutre} : la date de naissance doit être inférieure à la date du jour."); continue; }
            dirigeants.Add(new Dirigeant(x[0].ToUpperInvariant(), x[1].ToUpperInvariant(), x[2].ToUpperInvariant(), x[3], null, ne!.Value, x[5],
                NulSiVide(x[6]), "FRA", x[7].Length > 0 ? x[7].ToUpperInvariant() : "FRA", x[8], x[9], x[10]));
        }
        // Les dirigeants personnes morales (RDPM_1C : DIRIGEANT au siège, DIRIGEANT_PM, REPRESENTANT_PM) : « fonction ; dénomination ; forme juridique ;
        // SIREN ; voie ; code postal ; commune ; civilité du représentant ; nom ; prénoms ; date de naissance (aaaa-mm-jj) ; lieu de naissance ;
        // nationalité ; voie, code postal et commune de son domicile » : seize parties, le SIREN et la nationalité facultatifs. Le SIREN saisi passe la clé.
        var dirigeantsPm = new List<DirigeantPm>();
        var lignePm = 0;
        foreach (var ligne in lignesPm)
        {
            lignePm++;
            var x = ligne.Split(';').Select(t => t.Trim()).ToArray();
            if (x.Length != 16 || x.Where((t, i) => i is not (3 or 12) && t.Length == 0).Any())
            {
                Rouge(EtapeDirigeants, ChampDirigeantsPm, $"Ligne {lignePm} illisible : « fonction ; dénomination ; forme juridique ; SIREN ; voie ; code postal ; commune ; civilité du représentant ; nom ; prénoms ; date de naissance (aaaa-mm-jj) ; lieu de naissance ; nationalité ; voie, code postal et commune du domicile » : seize parties, le SIREN et la nationalité facultatifs.");
                continue;
            }
            var refusee = false;
            if (await FonctionAsync(geste, x[0].ToUpperInvariant(), ct) is null)
            {
                Rouge(EtapeDirigeants, ChampDirigeantsPm, $"Ligne {lignePm} : la fonction « {x[0]} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT).");
                refusee = true;
            }
            if (await FormeAsync(geste, x[2].ToUpperInvariant(), ct) is null)
            {
                Rouge(EtapeDirigeants, ChampDirigeantsPm, $"Ligne {lignePm} : la forme juridique « {x[2]} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI).");
                refusee = true;
            }
            var sirenPm = x[3].Replace(" ", "");
            if (sirenPm.Length > 0 && ControleSiren(sirenPm) is { } erreurSirenPm)
            {
                Rouge(EtapeDirigeants, ChampDirigeantsPm, $"Ligne {lignePm} : {erreurSirenPm}");
                refusee = true;
            }
            if (!CodePostalFrancais(x[5]) || !CodePostalFrancais(x[14]))
            {
                Rouge(EtapeDirigeants, ChampDirigeantsPm, $"Ligne {lignePm} : le code postal doit compter cinq chiffres (siège, puis domicile du représentant).");
                refusee = true;
            }
            var naissancePm = Date(x[10]);
            if (naissancePm is null || naissancePm >= jour)
            {
                Rouge(EtapeDirigeants, ChampDirigeantsPm, $"Ligne {lignePm} : « {x[10]} » n'est pas une date de naissance (aaaa-mm-jj) antérieure à la date du jour.");
                refusee = true;
            }
            if (refusee) continue;
            dirigeantsPm.Add(new DirigeantPm(x[0].ToUpperInvariant(), x[1], x[2].ToUpperInvariant(), sirenPm.Length > 0 ? sirenPm : null, x[4], x[5], x[6],
                x[7].ToUpperInvariant(), x[8].ToUpperInvariant(), x[9], naissancePm!.Value, x[11], x[12].Length > 0 ? x[12].ToUpperInvariant() : "FRA",
                x[13], x[14], x[15]));
        }
        foreach (var d in dirigeants)
            if (Age(d.Naissance, jour) is var age && (age >= 90 || age < 18))
                avertissements.Add($"{d.Nom} {d.Prenoms} : " + (age >= 90 ? "Ce dirigeant a plus de 90 ans." : "Ce dirigeant a moins de 18 ans."));

        // 5 bis. Les beneficiaires effectifs (BEEFFECTIF, etape OBLIGATOIRE d'une B1_C, une occurrence au moins : ETAPE de 7035482,
        //        ETP_OBLIGATOIRE 1, cardinalite 1 a n ; 3 357 des 3 361 B1_C validees depuis 2025 en declarent). INFIDBEEFF : date d'effet,
        //        patronyme, prenoms et adresse obligatoires ; MODCTRLBE : les pourcentages de capital et de droits de vote.
        // Un transfert (B1_T) : la déclaration des bénéficiaires est facultative (BEEFFECTIF, obligatoire 0 au modèle B1_T ; RIG_DEV : 1 529 des
        // 3 024 B1_T validées en portent une). Sans ligne ni date d'effet, ni cette étape ni sa deuxième action ne sont lues ni écrites.
        var lignesBe = S(EtapeBeneficiaires, ChampBeneficiaires).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var declareBe = !transfert || lignesBe.Length > 0 || S(EtapeBeneficiaires, ChampDateEffet).Length > 0;
        var dateEffet = declareBe ? LireDate(EtapeBeneficiaires, ChampDateEffet, true) : null;
        if (dateEffet > jour) Rouge(EtapeBeneficiaires, ChampDateEffet, "La date d'effet doit être antérieure ou égale à la date du jour.");
        var beneficiaires = new List<Beneficiaire>();
        if (declareBe && lignesBe.Length == 0)
            Rouge(EtapeBeneficiaires, ChampBeneficiaires, "Au moins un bénéficiaire effectif est obligatoire : RIG v2 exige l'étape « Bénéficiaire Effectif » d'une immatriculation de société.");
        // Le premier dirigeant personne physique compte des qu'il est saisi, valide ou non (sa refusal est deja en rouge) : sans lui (personne morale
        // seule), aucun ; les « Autres dirigeants » comptent par ligne, comme avant.
        var nombreDirigeants = (sansPp ? 0 : 1) + ligneAutre;
        var ligneBe = 0;
        foreach (var ligne in lignesBe)
        {
            ligneBe++;
            var x = ligne.Split(';').Select(t => t.Trim()).ToArray();
            // Une personne morale bénéficiaire (BENEFICIAIRE_EFFECTIF : BENEF_DENOMINATION, BENEF_NUM_SIREN, BENEF_SIEGE ; son siège est son adresse) :
            // « PM ; dénomination ; SIREN ; voie ; code postal ; commune ; % du capital ; % des droits de vote ».
            if (x.Length == 8 && x[0].Equals("PM", StringComparison.OrdinalIgnoreCase))
            {
                var sirenBe = x[2].Replace(" ", "");
                if (x[1].Length == 0 || x[3].Length == 0 || x[4].Length == 0 || x[5].Length == 0)
                    Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} illisible : « PM ; dénomination ; SIREN ; voie ; code postal ; commune ; % du capital ; % des droits de vote » : la dénomination et le siège sont obligatoires.");
                else if (sirenBe.Length > 0 && ControleSiren(sirenBe) is { } erreurSirenBe)
                    Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} : {erreurSirenBe}");
                else if (!CodePostalFrancais(x[4]))
                    Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} : le code postal « {x[4]} » doit compter cinq chiffres.");
                else if (!PourcentageValide(x[6], out var capitalPm) || !PourcentageValide(x[7], out var votesPm))
                    Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} : les pourcentages du capital et des droits de vote doivent être des nombres de 0 à 100.");
                else
                    beneficiaires.Add(new Beneficiaire(null, null, "", "", null, null, null, "FRA", x[3], x[4], x[5], capitalPm, votesPm, x[1],
                        sirenBe.Length > 0 ? sirenBe : null));
                continue;
            }
            int? rang = x.Length == 3 && x[0].StartsWith("dirigeant ", StringComparison.OrdinalIgnoreCase)
                        && int.TryParse(x[0]["dirigeant ".Length..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
            if (rang is null && (x.Length != 12 || x[1].Length == 0 || x[2].Length == 0 || x[7].Length == 0 || x[8].Length == 0 || x[9].Length == 0))
            {
                Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} illisible : « dirigeant N ; % du capital ; % des droits de vote » pour un dirigeant saisi (1 : celui de l'étape « Dirigeants », 2 et suivants : les autres dirigeants), sinon « civilité ; nom ; prénoms ; date de naissance (aaaa-mm-jj) ; lieu ; département ; nationalité ; voie ; code postal ; commune ; % du capital ; % des droits de vote », le nom, les prénoms et l'adresse obligatoires.");
                continue;
            }
            if (rang is { } r0 && (r0 < 1 || r0 > nombreDirigeants))
            {
                Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} : aucun dirigeant n° {r0} n'est saisi ({nombreDirigeants} dirigeant{(nombreDirigeants > 1 ? "s" : "")}).");
                continue;
            }
            double? Pourcentage(string texte, string quoi)
            {
                if (texte.Length == 0) return null;
                if (double.TryParse(texte.Replace(',', '.').TrimEnd('%').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) && p is >= 0 and <= 100) return p;
                Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} : le pourcentage {quoi} « {texte} » doit être un nombre de 0 à 100.");
                return null;
            }
            var (texteCapital2, texteVotes) = rang is null ? (x[10], x[11]) : (x[1], x[2]);
            var capitalBe = Pourcentage(texteCapital2, "du capital");
            var votesBe = Pourcentage(texteVotes, "des droits de vote");
            DateTime? naissanceBe = null;
            if (rang is null && x[3].Length > 0)
            {
                naissanceBe = Date(x[3]);
                if (naissanceBe is null || naissanceBe >= jour)
                {
                    Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} : « {x[3]} » n'est pas une date de naissance (aaaa-mm-jj) antérieure à la date du jour.");
                    continue;
                }
            }
            if (rang is null && !CodePostalFrancais(x[8]))
            {
                Rouge(EtapeBeneficiaires, ChampBeneficiaires, $"Ligne {ligneBe} : le code postal « {x[8]} » doit compter cinq chiffres.");
                continue;
            }
            beneficiaires.Add(rang is { } rangDirigeant
                ? new Beneficiaire(rangDirigeant - 1, null, "", "", null, null, null, "FRA", null, null, null, capitalBe, votesBe)
                : new Beneficiaire(null, NulSiVide(x[0].ToUpperInvariant()), x[1].ToUpperInvariant(), x[2], naissanceBe, NulSiVide(x[4]), NulSiVide(x[5]),
                                   x[6].Length > 0 ? x[6].ToUpperInvariant() : "FRA", x[7], x[8], x[9], capitalBe, votesBe));
        }

        // Les detentions indirectes (MODCTRLBE, IND_PM) : une societe intermediaire par beneficiaire, « bénéficiaire N ; dénomination ; SIREN ; voie ;
        // code postal ; commune ; % du capital ; % des droits de vote » : la part que cette societe porte. Le total du beneficiaire (sa ligne) l'inclut :
        // sa detention directe en est le reste (BENMC_CAP_DIRECT_plein). Une seule societe par beneficiaire : BEN_EFFEC_MODAL_CTRL n'a qu'un jeu de
        // colonnes IND_PM, une deuxieme ecraserait la premiere -- refus, pas de perte silencieuse.
        var detentions = new Dictionary<int, Detention>();
        var ligneDetention = 0;
        foreach (var ligne in S(EtapeBeneficiaires, ChampDetentionsIndirectes).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ligneDetention++;
            var x = ligne.Split(';').Select(t => t.Trim()).ToArray();
            var texteRang = x.Length > 0 && x[0].StartsWith("bénéficiaire ", StringComparison.OrdinalIgnoreCase) ? x[0]["bénéficiaire ".Length..].Trim() : "";
            if (x.Length != 8 || texteRang.Length == 0 || x[1].Length == 0 || x[3].Length == 0 || x[4].Length == 0 || x[5].Length == 0)
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} illisible : « bénéficiaire N ; dénomination ; SIREN ; voie ; code postal ; commune ; % du capital ; % des droits de vote » : la dénomination et le siège sont obligatoires.");
                continue;
            }
            if (!int.TryParse(texteRang, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rangBe) || rangBe < 1 || rangBe > beneficiaires.Count)
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} : aucun bénéficiaire n° {texteRang} n'est saisi ({beneficiaires.Count} bénéficiaire{(beneficiaires.Count > 1 ? "s" : "")}).");
                continue;
            }
            var sirenDetention = x[2].Replace(" ", "");
            if (sirenDetention.Length > 0 && ControleSiren(sirenDetention) is { } erreurSirenDetention)
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} : {erreurSirenDetention}");
                continue;
            }
            if (!CodePostalFrancais(x[4]))
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} : le code postal « {x[4]} » doit compter cinq chiffres.");
                continue;
            }
            if (!PourcentageValide(x[6], out var capitalDetention) || !PourcentageValide(x[7], out var votesDetention) || capitalDetention is null || votesDetention is null)
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} : les pourcentages du capital et des droits de vote (de 0 à 100) sont obligatoires.");
                continue;
            }
            if (detentions.ContainsKey(rangBe - 1))
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} : le bénéficiaire n° {rangBe} a déjà une société intermédiaire ; une seule est reprise par l'immatriculation.");
                continue;
            }
            var total = beneficiaires[rangBe - 1];
            if (total.Capital is null || total.Votes is null)
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} : renseignez les pourcentages totaux du bénéficiaire n° {rangBe} (sa ligne), qui incluent cette détention.");
                continue;
            }
            if (capitalDetention > total.Capital || votesDetention > total.Votes)
            {
                Rouge(EtapeBeneficiaires, ChampDetentionsIndirectes, $"Ligne {ligneDetention} : la détention par cette société dépasse le total du bénéficiaire n° {rangBe}.");
                continue;
            }
            detentions.Add(rangBe - 1, new Detention(x[1], sirenDetention.Length > 0 ? sirenDetention : null, x[3], x[4], x[5], capitalDetention.Value, votesDetention.Value));
        }

        // 6. Les actes et le premier exercice.
        var statuts = LireDate(EtapeActes, ChampStatuts, true);
        var fonds = LireDate(EtapeActes, ChampFonds, false);
        var souscripteurs = LireDate(EtapeActes, ChampSouscripteurs, false);
        var cloture = LireDate(EtapeExercice, ChampCloture, true);
        if (cloture is { } cl && debut is { } db && cl <= db)
            Rouge(EtapeExercice, ChampCloture, "La clôture du premier exercice doit suivre la date de début d'activité.");

        // 7. Le client a facturer (etape « Sélection du client » de RIG v2, obligatoire pour une immatriculation).
        if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                "Le client à facturer est obligatoire : une immatriculation se facture au client choisi à l'étape « Sélection du client » de RIG v2 (son abrégé)."));
        // Un refus rend aussi ce que la demande porte (les champs vides que l'ecran remplit en quittant la premiere etape).
        if (erreurs.Count > 0) return (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Propositions = Propositions() };
        // 8. L'annonce BODACC de la formalité, avant toute écriture : CCREB pour une création, ITRCB pour un transfert. Son type et son tarif donnent
        // la taxe de la facture (ULT_ADD_BOD1, par CodeArticleBodacc).
        var (annonce, refusBodacc) = await BodaccV2.EvenementAsync(geste, transfert ? EvenementTransfert : EvenementCreation, ct);
        if (annonce is null) return IssueGeste.Refuser(refusBodacc!);
        foreach (var (cle, valeur) in Propositions())
            if (cle.Split(" › ", 2) is [var section, var libelle]) geste.Proposer(section, libelle, valeur);

        // La facture, tarifee a la date d'arrivee (RCSIMPMC1), avant toute ecriture.
        var entite = new DepotsRcsV2.EntiteRcs(true, 0, "", "B1", false, false, denomination, null);
        // La reponse a une reclamation facture aussi ses frais (REJETRCS « Dossier Rejeté au RCS » : le titre RCREJ et sa composition -- 911
        // des 933 B1_C validees apres une reclamation depuis le 01/06/2025 dans RIG_DEV). La declaration des beneficiaires effectifs jointe :
        // le titre BEIMM « Dépôt relatif au bénéficiaire effectif lors de l'immatriculation » et sa composition 84-1 (16,11 HT en 2026 : la
        // facture de 7029838 ; 3 355 des 3 361 B1_C validees depuis 2025).
        // Les articles. Une création (RCSIMPMC1) : l'immatriculation par création (21-42, le 202 BIS de RIG v2) et la déclaration BE (21-BEIMM).
        // Un transfert (RCSIMPMT1) : l'immatriculation principale par transfert (21-40, le 202 de RIG v2) et sans titre BE : RIG_DEV n'en
        // porte aucun sur 3 024 B1_T validées (BEIMM 0). La taxe BODACC suit le tarif de l'annonce (834 pour le tarif 4 de l'ITRCB).
        var articles = new List<FacturationV2.ArticleDemande> { new("21-RCIPM", 1, $"PM {denomination}") };
        articles.Add(transfert ? new FacturationV2.ArticleDemande("21-40", 1) : new FacturationV2.ArticleDemande("21-42", 1));
        articles.Add(new FacturationV2.ArticleDemande("21-52", 1));
        if (!transfert) articles.Add(new FacturationV2.ArticleDemande("21-BEIMM", 1));
        if (CodeArticleBodacc(annonce.Tarif) is { Length: > 0 } taxeBodacc) articles.Add(new FacturationV2.ArticleDemande(taxeBodacc, 1));
        if (demande?.Etat == "N" && evenementEnAttente is not null) articles.Add(new FacturationV2.ArticleDemande("21-RCREJ", 1));
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, CodeProcessus, articles, arrivee!.Value, demande?.Inpi ?? false, ct);
        if (facturation is null) return refusFacturation!;

        // ------------------------------------------------ LES ECRITURES (9RMJ01, R9VSQ)
        // La demande d'une formalite neuve du guichet : numerotee DMD avec son affaire (CreationV2.CreerDemandeAsync, Demande.cs:493).
        var demandeNeuve = demande is null;
        if (demande is null)
        {
            var (creee, refusCreation) = await CreerDemandeAsync(geste, CodeProcessus, "A", ct);
            if (creee is null) return IssueGeste.Refuser(refusCreation!);
            demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false);
        }
        // L'action de l'arrivee de la demande (INPI, ou une demande reclamee ou mise en attente) garde son numero RA1 ; sinon il est donne ici.
        var (numArrivee, r1) = demande.IdAction is { } actionArrivee ? (await NumeroArriveeAsync(geste, actionArrivee, ct), null)
                                                                     : await NumeroAsync(geste, "RA1", arrivee.Value.Year, ct);
        if (numArrivee is null) return IssueGeste.Refuser(r1 ?? $"L'action du registre {demande.IdAction} de la demande {demande.Numero} est introuvable.");
        var (gestion, r2) = await NumeroAsync(geste, "RGB", immat!.Value.Year, ct);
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

        var siege = await AdresseAsync(geste, S(EtapeSiege, ChampNumeroVoie), S(EtapeSiege, ChampTypeVoie), voie, S(EtapeSiege, ChampComplement), codePostal, commune, ct);
        var naf = NulSiVide(S(EtapeActivite, ChampNaf).ToUpperInvariant());
        var idEntreprise = await geste.InsererAsync("rec.Entreprise", "Id", new Dictionary<string, object?>
        {
            ["IdAdresse"] = siege, ["Siren"] = siren, ["Civilite"] = "PM", ["Denomination"] = denomination, ["FormeJuridique"] = forme,
            ["Sigle"] = NulSiVide(S(EtapeEntreprise, ChampSigle)), ["CodeNaf"] = naf, ["EtatInfo"] = "3", ["FicheSommaire"] = false,
        }, ct);
        var idDossier = await geste.InsererAsync("rec.DossierRcs", "Id", new Dictionary<string, object?>
        {
            ["IdEntreprise"] = idEntreprise, ["TypeRcs"] = "B1", ["NumeroGestion"] = gestion, ["Siren"] = siren, ["DateImmatriculation"] = immat,
            ["MotifImmatriculation"] = transfert ? "T" : "C", ["ProvisoirementSans"] = false, ["CompteurMaj"] = (short)0, ["DateMaj"] = jour, ["EtatDossier"] = "1",
            ["EtatInfo"] = "1", ["EtatVax"] = "0101", ["DateMajInfogreffe"] = jour, ["DateMajIntergreffe"] = jour, ["InscritRegistreMetiers"] = false,
            ["EtatInfogreffeAnterieur"] = (byte)0, ["ModificationInterne"] = false, ["SirenProvisoire"] = false, ["Accre"] = false,
            ["AutoEntrepreneur"] = false, ["Eirl"] = false, ["DatePremiereImmatriculation"] = immat, ["AutoEntrepreneurRegularise"] = false,
        }, ct);

        // L'inscrit PM et son capital (RIPM_RL, RCAP_1C).
        var idInscrit = await geste.InsererAsync("v2.INSCRIT_PM", "INSPM_ID_INSPM", Present(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PM", ct),
            new Dictionary<string, object?>
            {
                ["INSPM_ID_DSRCS"] = idDossier, ["INSPM_DENOMINATION_USAGE"] = denomination, ["INSPM_SIGLE"] = NulSiVide(S(EtapeEntreprise, ChampSigle)),
                ["INSPM_NOM_COMMERCIAL"] = NulSiVide(S(EtapeEntreprise, ChampNomCommercial)), ["INSPM_FORME_JURIDIQUE_UTI"] = forme,
                ["INSPM_ASSOCIE_UNIQUE"] = Coche(S(EtapeEntreprise, ChampAssocieUnique)), ["INSPM_ABSENCE_DUREE"] = false, ["INSPM_DUREE"] = (short)duree,
                ["INSPM_EXPIRATION_PM"] = immat.Value.AddYears(duree), ["INSPM_CLOTURE_STATUTAIRE"] = cloture!.Value.ToString("ddMM", CultureInfo.InvariantCulture),
                ["INSPM_DISSOLUTION"] = false, ["INSPM_ETAT_INFO"] = "1", ["INSPM_BODACC_PUBLIER"] = "1", ["INSPM_AMBULANT_CESSATION"] = false,
                ["INSPM_FUSION_AUGM_CAP"] = false, ["INSPM_PRESENCE_SALARIE_RAD_NON"] = false, ["INSPM_PRESENCE_SALARIE_RAD_OUI"] = false,
                ["INSPM_CARENCE_DIRI"] = false, ["INSPM_ECO_SOCI_SOLI"] = false, ["INSPM_SOCI_COTEE"] = false, ["INSPM_SOCI_A_MISSION"] = false,
            }), ct);
        if (capital is not null || variable)
            await geste.InsererAsync("v2.CAPITAL", "CPTL_ID_CPTL", Present(await EditionsV2.ColonnesAsync(geste, "v2.CAPITAL", ct), new Dictionary<string, object?>
            {
                ["CPTL_ID_INSPM"] = idInscrit, ["CPTL_MONNAIE"] = monnaie, ["CPTL_MONTANT"] = capital, ["CPTL_VARIABLE"] = variable,
                ["CPTL_PARTIEL_LIBERE"] = false, ["CPTL_APPORTS_NATURE"] = false, ["CPTL_APPORT_INDUSTRIE"] = false, ["CPTL_ETAT_INFO"] = "1",
            }), ct);

        // Les activites : celle du dossier (RPAC_1C) et celle de l'etablissement principal (RAEE_1C).
        var colActivite = await EditionsV2.ColonnesAsync(geste, "v2.ACTIVITE", ct);
        Dictionary<string, object?> Activite(int? dossier) => new()
        {
            ["ACTVT_ID_DSRCS"] = dossier, ["ACTVT_ACTIVITE_DECLAREE"] = activite, ["ACTVT_CODE_NAF"] = naf, ["ACTVT_ACTIVITE_AMBULANTE"] = false,
            ["ACTVT_ACTIVITE_FORAINE"] = false, ["ACTVT_ACTIVITE_REGLEMENTEE"] = false, ["ACTVT_ETAT_INFO"] = "1", ["ACTVT_PERMANENTE"] = dossier is null,
            ["ACTVT_SAISONNIERE"] = false,
        };
        await geste.InsererAsync("v2.ACTIVITE", "ACTVT_ID_ACTVT", Present(colActivite, Activite(idDossier)), ct);
        var idActiviteEtab = await geste.InsererAsync("v2.ACTIVITE", "ACTVT_ID_ACTVT", Present(colActivite, Activite(null)), ct);

        // L'action du registre, son inscription, son evenement, son depot et ses actes.
        var idInscription = await geste.InsererAsync("v2.INSCRIPTION_RCS", "INSRC_ID_INSRC", Present(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIPTION_RCS", ct),
            new Dictionary<string, object?>
            {
                ["INSRC_NUM_CHRONO"] = chrono, ["INSRC_TYPE_INS_RCS"] = "I", ["INSRC_DATE_FORMALITE"] = geste.Maintenant, ["INSRC_ENVOI_INPI"] = true,
                ["INSRC_ETAT_INFO"] = "1", ["INSRC_INPI_ETAT"] = "0",
            }), ct);
        var idDepot = await InsererAsync(geste, "v2.DEPOT_RCS", "DPTRC_ID_DPTRC", new Dictionary<string, object?>
        {
            ["DPTRC_NUM_DEPOT"] = numDepot, ["DPTRC_DATE"] = jour, ["DPTRC_CATEGORIE_DEPOT"] = "A", ["DPTRC_NUMERISE"] = false,
            ["DPTRC_SAISIE_SIMPLIFIEE"] = true, ["DPTRC_ENVOI_INPI"] = demande.Inpi, ["DPTRC_GRATUIT"] = demande.Inpi, ["DPTRC_ETAT_INFO"] = "1",
            ["DPTRC_ETAT_VAX"] = "0101", ["DPTRC_DATE_MAJ_INTERG"] = jour, ["DPTRC_DATE_MAJ_INFOG"] = jour, ["DPTRC_DATE_MODIF_FLAG_TRANS"] = geste.Maintenant,
        }, ct);
        int idAction;
        if (demande.IdAction is { } actionExistante)
        {
            idAction = actionExistante;
            await geste.EcrireAsync("""
                UPDATE rec.ActionRegistre SET IdDossier = @dossier, IdDepot = @depot, IdInscriptionRegistre = @inscription, EtatInfo = '1', EtatAction = '1'
                WHERE Id = @id
                """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@depot", idDepot), new SqlParameter("@inscription", idInscription),
                new SqlParameter("@id", idAction));
        }
        else
            idAction = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdDepot"] = idDepot, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee,
                ["DateArrivee"] = arrivee.Value, ["CodeProcessus"] = CodeProcessus, ["EtatInfo"] = "1", ["EtatAction"] = "1", ["SurNotification"] = false,
            }, ct);
        if (donneesTransfert is { } transfertEcrit)
        {
            // Le transfert (ITRCB, objet du dépôt) et l'établissement principal hors ressort (TEPMH), à la date d'effet du transfert (RIG_DEV,
            // demande D2608300013 : texte de RIG v2 repris tel quel, espace double compris).
            await InsererAsync(geste, "v2.EVENEMENT_RCS", "EVNRC_ID_EVNRC", new Dictionary<string, object?>
            {
                ["EVNRC_ID_ACTRC"] = idAction, ["EVNRC_NUM_ORDRE"] = (short)1, ["EVNRC_CODE_EVENEMENT_RCS"] = EvenementTransfert,
                ["EVNRC_DATE_EFFET"] = transfertEcrit.Effet, ["EVNRC_OBJET_DEPOT"] = true,
                ["EVNRC_TEXTE_EVENEMENT"] = $"Immatriculation principale d'une société commerciale suite à transfert du {transfertEcrit.Effet:dd/MM/yyyy}",
            }, ct);
            await InsererAsync(geste, "v2.EVENEMENT_RCS", "EVNRC_ID_EVNRC", new Dictionary<string, object?>
            {
                ["EVNRC_ID_ACTRC"] = idAction, ["EVNRC_NUM_ORDRE"] = (short)2, ["EVNRC_CODE_EVENEMENT_RCS"] = EvenementTransfertPrincipal,
                ["EVNRC_DATE_EFFET"] = transfertEcrit.Effet, ["EVNRC_OBJET_DEPOT"] = false,
                ["EVNRC_TEXTE_EVENEMENT"] = $"Transfert de l'établissement  principal hors ressort d'une PM du {transfertEcrit.Effet:dd/MM/yyyy}",
            }, ct);
        }
        else
            await InsererAsync(geste, "v2.EVENEMENT_RCS", "EVNRC_ID_EVNRC", new Dictionary<string, object?>
            {
                ["EVNRC_ID_ACTRC"] = idAction, ["EVNRC_NUM_ORDRE"] = (short)1, ["EVNRC_CODE_EVENEMENT_RCS"] = EvenementCreation, ["EVNRC_DATE_EFFET"] = debut,
                ["EVNRC_OBJET_DEPOT"] = true, ["EVNRC_TEXTE_EVENEMENT"] = $"Constitution d'une société commerciale par création du {debut:dd/MM/yyyy}",
            }, ct);
        var ordre = 0;
        foreach (var (piece, libelle, date) in new[] { ("STC", "Statuts constitutifs", statuts), ("BANQ", "Attestation de dépôt des fonds", fonds),
                                                     ("LSOU", "Liste des souscripteurs", souscripteurs) })
            if (date is { } dt)
                await InsererAsync(geste, "v2.ACTE_DEPOSE", "ACTDP_ID_ACDPS", new Dictionary<string, object?>
                {
                    ["ACTDP_ID_DPTRC"] = idDepot, ["ACTDP_NUM_ORDRE"] = ++ordre, ["ACTDP_ABREGE_PIECE"] = piece, ["ACTDP_NOMBRE"] = "1", ["ACTDP_DATE"] = dt,
                    ["ACTDP_DESCRIPTION"] = $"{libelle} du {dt:dd/MM/yyyy}", ["ACTDP_COMMANDABLE"] = true,
                }, ct);
        // La mention de la création (CCREB) ; celles du transfert (ITRCB, puis TEPPM pour l'établissement principal hors ressort), diffusables (RIG_DEV).
        IEnumerable<(string Code, short Ordre, bool Diffusable)> mentions = donneesTransfert is null
            ? new[] { (EvenementCreation, (short)1, false) }
            : new[] { (MentionTransfert, (short)1, true), (MentionTransfertPrincipal, (short)2, true) };
        if (await DemandeClotureeV2.TableAsync(geste, "v2.MENTION_OBSERVATION", ct))
            foreach (var (codeMention, ordreMention, diffusable) in mentions)
                await geste.InsererAsync("v2.MENTION_OBSERVATION", "MNTOB_ID_MNOBS", Present(await EditionsV2.ColonnesAsync(geste, "v2.MENTION_OBSERVATION", ct),
                    new Dictionary<string, object?>
                    {
                        ["MNTOB_ID_DSRCS"] = idDossier, ["MNTOB_ID_ACTRC"] = idAction, ["MNTOB_DIFFUSABLE"] = diffusable, ["MNTOB_NUM_ORDRE"] = ordreMention,
                        ["MNTOB_DATE_MENTION"] = jour, ["MNTOB_CODE_MENTION"] = codeMention, ["MNTOB_NUM_MENTION"] = chrono, ["MNTOB_ETAT_INFO"] = "1",
                        ["MNTOB_DIFFUSABLE_HISTO"] = true, ["MNTOB_ARTICLE60_A_ENVOYER"] = true,
                    }), ct);

        // Le siege et l'etablissement principal (ETB_SIEGE, ETB_PCPEC), a l'adresse du siege.
        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
        var colEtab = await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT", ct);
        foreach (var principal in new[] { false, true })
            await InsererAsync(geste, "v2.ETABLISSEMENT", "ETBLS_ID_ETBLS", Present(colEtab, new Dictionary<string, object?>
            {
                ["ETBLS_ID_DSRCS"] = idDossier, ["ETBLS_ID_ADRBS"] = siege, ["ETBLS_ID_ACTRC"] = idAction, ["ETBLS_NUM_ORDRE"] = 1,
                ["ETBLS_TYPE_ADRESSE"] = principal ? "EPM" : "SPM", ["ETBLS_ACTIVITE_IDEM"] = principal, ["ETBLS_NIC"] = "00011", ["ETBLS_ETAT_INFO"] = "1",
                ["ETBLS_ADRESSE_IDEM"] = false, ["ETBLS_COMMERCIAL"] = true, ["ETBLS_SUPPRIME"] = false, ["ETBLS_CODE_GREFFE"] = greffe,
                ["ETBLS_ETAT_ETBLS_CFE"] = "O", ["ETBLS_CATEGORIE_ETBLS_CFE"] = "SEP", ["ETBLS_PERMANENT"] = true, ["ETBLS_NUM_INFOGREFFE"] = principal ? 2 : 1,
                ["ETBLS_ID_ACTVT"] = principal ? idActiviteEtab : null, ["ETBLS_DATE_DEBUT"] = principal ? debut : null,
                ["ETBLS_ORIGINE_FONDS"] = principal ? "C" : null, ["ETBLS_MODE_EXPLOITATION"] = principal ? "D" : null,
                ["ETBLS_ENSEIGNE"] = principal ? NulSiVide(S(EtapeSiege, ChampEnseigne)) : null,
                ["ETBLS_NOM_COMMERCIAL"] = principal ? NulSiVide(S(EtapeEntreprise, ChampNomCommercial)) : null,
            }), ct);

        // Le transfert (B1_T) : l'ancien siège (ASM) et l'ancien établissement principal (AEPM), établissements du greffe d'origine supprimés par le
        // transfert (ordre 100001, clôturés par l'action d'arrivée), et l'immatriculation hors ressort (HORS_RESSORT : greffe, numéro, date, ancien siège).
        // RIG_DEV, demande D2608300013 : ASM et AEPM à la même adresse (ETBLS_ID_ADRBS), le greffe d'origine en ETBLS_CODE_GREFFE.
        if (donneesTransfert is { } tr)
        {
            var adresseAncien = await AdresseAsync(geste, "", "", tr.AncienSiege.Voie, "", tr.AncienSiege.CodePostal, tr.AncienSiege.Commune, ct);
            var adressePrincipal = tr.AncienPrincipal == tr.AncienSiege ? adresseAncien
                : await AdresseAsync(geste, "", "", tr.AncienPrincipal.Voie, "", tr.AncienPrincipal.CodePostal, tr.AncienPrincipal.Commune, ct);
            foreach (var (typeAdresse, adresseEtab) in new[] { ("ASM", adresseAncien), ("AEPM", adressePrincipal) })
                await InsererAsync(geste, "v2.ETABLISSEMENT", "ETBLS_ID_ETBLS", Present(colEtab, new Dictionary<string, object?>
                {
                    ["ETBLS_ID_DSRCS"] = idDossier, ["ETBLS_ID_ADRBS"] = adresseEtab, ["ETBLS_ID_ACTRC_FIN"] = idAction, ["ETBLS_NUM_ORDRE"] = 100001,
                    ["ETBLS_TYPE_ADRESSE"] = typeAdresse, ["ETBLS_CODE_GREFFE"] = tr.Greffe, ["ETBLS_ETAT_ETBLS_CFE"] = "T",
                    ["ETBLS_CATEGORIE_ETBLS_CFE"] = "SEP", ["ETBLS_SUPPRIME"] = true, ["ETBLS_ETAT_INFO"] = "1", ["ETBLS_ADRESSE_IDEM"] = false,
                    ["ETBLS_COMMERCIAL"] = true, ["ETBLS_PERMANENT"] = true,
                }), ct);
            var colHr = await EditionsV2.ColonnesAsync(geste, "v2.HORS_RESSORT", ct);
            if (colHr.Count > 0)
                await InsererAsync(geste, "v2.HORS_RESSORT", "HRRSS_ID_HRRSS", Present(colHr, new Dictionary<string, object?>
                {
                    ["HRRSS_ID_DSRCS"] = idDossier, ["HRRSS_NUM_ORDRE"] = 1, ["HRRSS_CODE_GREFFE"] = tr.Greffe, ["HRRSS_NUM_GESTION"] = tr.Gestion,
                    ["HRRSS_TYPE_RCS"] = "B1", ["HRRSS_DATE_IMMAT"] = tr.ImmatOrigine, ["HRRSS_ETAT_HR"] = "4", ["HRRSS_MAINTENU_SUPPRIME"] = "0",
                    ["HRRSS_ANCIEN_SIEGE"] = false, ["HRRSS_ID_ADRBS"] = adresseAncien, ["HRRSS_ETAT_INFO"] = "1", ["HRRSS_SUPPRIME"] = false,
                    ["HRRSS_ETRANGER"] = false,
                }), ct);
        }

        // Le premier exercice (REXE_PM) : limites d'AGO et de depot (cloture + 6 et + 8 mois, au dernier jour : 30/09/2027 -> 31/03/2028,
        // 31/05/2028 dans RIG_DEV).
        await geste.InsererAsync("v2.EXERCICE", "EXRCC_ID_EXRCC", Present(await EditionsV2.ColonnesAsync(geste, "v2.EXERCICE", ct), new Dictionary<string, object?>
        {
            ["EXRCC_ID_DSRCS"] = idDossier, ["EXRCC_NUM_ORDRE"] = (short)1, ["EXRCC_TYPE_EXERCICE"] = "1", ["EXRCC_DEROGATION_CLOTURE"] = false,
            ["EXRCC_DATE_CLOTURE"] = cloture.Value, ["EXRCC_PROROGATION_AGO"] = false, ["EXRCC_DATE_LIMITE_AGO"] = DernierJour(cloture.Value.AddMonths(6)),
            ["EXRCC_LIMITE_DEPOT"] = DernierJour(cloture.Value.AddMonths(8)), ["EXRCC_DEPOSE"] = false, ["EXRCC_PRECEDENT_RESSORT"] = true,
            ["EXRCC_ETAT_DCA"] = "00", ["EXRCC_ETAT_INFO"] = "1", ["EXRCC_NON_APPROBATION_COMPTES"] = false,
        }), ct);

        // Les dirigeants, leur identite, leur casier judiciaire ; la phrase BODACC de chacun.
        var colDir = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT", ct);
        var colPp = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PP", ct);
        var colCasier = await EditionsV2.ColonnesAsync(geste, "v2.CASIER_JUDICIAIRE", ct);
        var administration = new List<string>();
        var numerosCasier = new List<string>();
        var ecrits = new List<(int Id, int Domicile)>();
        for (var i = 0; i < dirigeants.Count; i++)
        {
            var d = dirigeants[i];
            var domicile = await AdresseAsync(geste, "", "", d.Voie, "", d.CodePostal, d.Commune, ct);
            var idDirigeant = await InsererAsync(geste, "v2.DIRIGEANT", "DRGNT_ID_DRGNT", Present(colDir, new Dictionary<string, object?>
            {
                ["DRGNT_ID_ADRBS"] = domicile, ["DRGNT_ID_DSRCS"] = idDossier, ["DRGNT_ID_ACTRC"] = idAction, ["DRGNT_NUM_ORDRE"] = i + 1,
                ["DRGNT_ORGANE_COLLEGIAL"] = false, ["DRGNT_FONCTION_DIRIGEANT"] = d.Fonction, ["DRGNT_PERSONNE_PHYSIQUE"] = true,
                ["DRGNT_ASSOCIE_ISR"] = false, ["DRGNT_DIRECTION_ADMINI"] = false, ["DRGNT_SURVEILLANCE"] = false, ["DRGNT_CONTROLE_EXTERNE"] = false,
                ["DRGNT_SUPPRIME"] = false, ["DRGNT_PAS_SUR_MINITEL"] = false, ["DRGNT_ETAT_INFO"] = "1", ["DRGNT_ENG_SEUL_STE_OUI"] = false,
                ["DRGNT_ENG_SEUL_STE_NON"] = false, ["DRGNT_MODIF_DIRIGEANT_CFE"] = "N", ["DRGNT_NUM_INFOGREFFE"] = i + 1, ["DRGNT_ADRESSE_OCCULTEE"] = false,
            }), ct);
            ecrits.Add((idDirigeant, domicile));
            await InsererAsync(geste, "v2.DIRIGEANT_PP", "DRGPP_ID_DRGPP", Present(colPp, new Dictionary<string, object?>
            {
                ["DRGPP_ID_DRGNT"] = idDirigeant, ["DRGPP_CIVILITE"] = d.Civilite, ["DRGPP_PATRONYME"] = d.Nom, ["DRGPP_PRENOMS_ETAT_CIVIL"] = d.Prenoms,
                ["DRGPP_NOM_USAGE"] = d.NomUsage ?? d.Nom, ["DRGPP_PRENOM_USAGE"] = d.Prenoms.Split(' ')[0], ["DRGPP_DATE_NAISSANCE"] = d.Naissance,
                ["DRGPP_LIEU_NAISSANCE"] = d.Lieu, ["DRGPP_DEPARTEMENT_NAISS"] = d.Departement, ["DRGPP_PAYS"] = d.Pays, ["DRGPP_NATIONALITE"] = d.Nationalite,
                ["DRGPP_ETAT_INFO"] = "1", ["DRGPP_TUTELLE"] = false, ["DRGPP_CURATELLE"] = false,
            }), ct);
            if (colCasier.Contains("CSRJD_ID_ACTRC"))
            {
                var (numCasier, r5) = await NumeroAsync(geste, "RCJN", jour.Year, ct);
                if (numCasier is null) return IssueGeste.Refuser(r5!);
                numerosCasier.Add(numCasier);
                await InsererAsync(geste, "v2.CASIER_JUDICIAIRE", "CSRJD_ID_CSRJD", Present(colCasier, new Dictionary<string, object?>
                {
                    ["CSRJD_ID_ACTRC"] = idAction, ["CSRJD_NUM_ORDRE"] = (short)(i + 1), ["CSRJD_SEXE"] = d.Civilite.StartsWith("MR", StringComparison.Ordinal) || d.Civilite == "M." ? "M" : "F",
                    ["CSRJD_PATRONYME"] = d.Nom, ["CSRJD_PRENOMS_ETAT_CIVIL"] = d.Prenoms, ["CSRJD_NOM_USAGE"] = d.NomUsage ?? d.Nom,
                    ["CSRJD_DATE_NAISSANCE"] = d.Naissance, ["CSRJD_DATE_NAISS_FORCEE"] = false, ["CSRJD_LIEU_NAISSANCE"] = d.Lieu,
                    ["CSRJD_DEPARTEMENT_NAISS"] = d.Departement, ["CSRJD_PAYS"] = d.Pays, ["CSRJD_NOM_PERE"] = d.Nom, ["CSRJD_ETAT_CJN"] = "1",
                    ["CSRJD_ETAT_INFO"] = "1", ["CSRJD_NATIONALITE"] = d.Nationalite, ["CSRJD_NUM_CHRONO"] = numCasier,
                    ["CSRJD_DATE_HEURE_CREATION"] = geste.Maintenant, ["CSRJD_CODE_MOTIF"] = "IRC",
                }), ct);
            }
            administration.Add(BodaccV2.PhraseDirigeant(await FonctionAsync(geste, d.Fonction, ct) ?? d.Fonction, d.Nom, d.Prenoms, d.NomUsage ?? d.Nom));
        }

        // Les dirigeants personnes morales (RDPM_1C) : le dirigeant (DIRIGEANT, personne morale, au siège), sa personne morale (DIRIGEANT_PM : dénomination,
        // forme, SIREN, état) et son représentant permanent (REPRESENTANT_PM : identité, domicile, rang 1). Numérotés après les personnes physiques.
        var colPm = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PM", ct);
        var colRepPm = await EditionsV2.ColonnesAsync(geste, "v2.REPRESENTANT_PM", ct);
        for (var j = 0; j < dirigeantsPm.Count; j++)
        {
            var pm = dirigeantsPm[j];
            var rang = dirigeants.Count + j + 1;
            var siegePm = await AdresseAsync(geste, "", "", pm.Voie, "", pm.CodePostal, pm.Commune, ct);
            var idDirigeantPm = await InsererAsync(geste, "v2.DIRIGEANT", "DRGNT_ID_DRGNT", Present(colDir, new Dictionary<string, object?>
            {
                ["DRGNT_ID_ADRBS"] = siegePm, ["DRGNT_ID_DSRCS"] = idDossier, ["DRGNT_ID_ACTRC"] = idAction, ["DRGNT_NUM_ORDRE"] = rang,
                ["DRGNT_ORGANE_COLLEGIAL"] = false, ["DRGNT_FONCTION_DIRIGEANT"] = pm.Fonction, ["DRGNT_PERSONNE_PHYSIQUE"] = false,
                ["DRGNT_NUM_SIREN"] = pm.Siren, ["DRGNT_SUPPRIME"] = false, ["DRGNT_PAS_SUR_MINITEL"] = false, ["DRGNT_ETAT_INFO"] = "1",
                ["DRGNT_MODIF_DIRIGEANT_CFE"] = "N", ["DRGNT_NUM_INFOGREFFE"] = rang, ["DRGNT_ADRESSE_OCCULTEE"] = false,
            }), ct);
            var idDrgPm = await InsererAsync(geste, "v2.DIRIGEANT_PM", "DRGPM_ID_DRGPM", Present(colPm, new Dictionary<string, object?>
            {
                ["DRGPM_ID_DRGNT"] = idDirigeantPm, ["DRGPM_DENOMINATION_USAGE"] = pm.Denomination, ["DRGPM_FORME_JURIDIQUE_UTI"] = pm.Forme,
                ["DRGPM_NUM_SIREN"] = pm.Siren, ["DRGPM_ETAT_INFO"] = "1",
            }), ct);
            var domicileRepresentant = await AdresseAsync(geste, "", "", pm.DomVoie, "", pm.DomCp, pm.DomCommune, ct);
            await InsererAsync(geste, "v2.REPRESENTANT_PM", "RPPM_ID_RPPM", Present(colRepPm, new Dictionary<string, object?>
            {
                ["RPPM_ID_DRGPM"] = idDrgPm, ["RPPM_ID_ADRBS"] = domicileRepresentant, ["RPPM_CIVILITE"] = pm.Civilite, ["RPPM_PATRONYME"] = pm.Nom,
                ["RPPM_NOM_USAGE"] = pm.Nom, ["RPPM_PRENOMS_ETAT_CIVIL"] = pm.Prenoms, ["RPPM_NATIONALITE"] = pm.Nationalite,
                ["RPPM_DATE_NAISSANCE"] = pm.Naissance, ["RPPM_LIEU_NAISSANCE"] = pm.Lieu, ["RPPM_NUM_ORDRE"] = 1, ["RPPM_SUPPRIME"] = false,
            }), ct);
            // La phrase BODACC du dirigeant personne morale (PublierDirigeantPM, ULT_GERBODIMR.cls:3271), dans l'ordre des dirigeants. Son représentant
            // porte son nom d'usage comme une personne physique (NOM_USAGE = le patronyme, d.NomUsage ?? d.Nom) : convention à confirmer dans RIG_DEV.
            administration.Add(BodaccV2.PhraseDirigeantPm(await FonctionAsync(geste, pm.Fonction, ct) ?? pm.Fonction, await FormeSimplifieeAsync(geste, pm.Forme, ct),
                pm.Denomination, $"{pm.Nom} {pm.Prenoms} nom d'usage : {pm.Nom}"));
        }

        // Les beneficiaires effectifs (FORMALBE « Traitement formalité BE ») : la deuxieme action B1_C (sans depot), son inscription de type B,
        // son evenement BEF « Bénéficiaire effectif du <date d'effet> » et sa mention BEF (rang 2, numero = son chronologique) ; chaque
        // beneficiaire (BENEFICIAIRE_EFFECTIF, nouveau « N », au domicile du dirigeant qu'il est) et ses modalites de controle
        // (BEN_EFFEC_MODAL_CTRL : pourcentages total et direct en pleine propriete du capital et des droits de vote, comme 76204 et 76205).
        int? idActionBe = null;
        if (declareBe)
        {
            var idInscriptionBe = await geste.InsererAsync("v2.INSCRIPTION_RCS", "INSRC_ID_INSRC", Present(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIPTION_RCS", ct),
                new Dictionary<string, object?>
                {
                    ["INSRC_NUM_CHRONO"] = chronoBe, ["INSRC_TYPE_INS_RCS"] = "B", ["INSRC_DATE_FORMALITE"] = geste.Maintenant, ["INSRC_ENVOI_INPI"] = true,
                    ["INSRC_ETAT_INFO"] = "1", ["INSRC_INPI_ETAT"] = "0",
                }), ct);
            idActionBe = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdInscriptionRegistre"] = idInscriptionBe, ["NumeroArrivee"] = arriveeBe, ["DateArrivee"] = arrivee.Value,
                ["CodeProcessus"] = CodeProcessus, ["EtatInfo"] = "1", ["EtatAction"] = "1", ["SurNotification"] = false,
            }, ct);
            await InsererAsync(geste, "v2.EVENEMENT_RCS", "EVNRC_ID_EVNRC", new Dictionary<string, object?>
            {
                ["EVNRC_ID_ACTRC"] = idActionBe, ["EVNRC_NUM_ORDRE"] = (short)2, ["EVNRC_CODE_EVENEMENT_RCS"] = "BEF", ["EVNRC_DATE_EFFET"] = dateEffet,
                ["EVNRC_OBJET_DEPOT"] = true, ["EVNRC_TEXTE_EVENEMENT"] = $"Bénéficiaire effectif du {dateEffet:dd/MM/yyyy}",
            }, ct);
            if (await DemandeClotureeV2.TableAsync(geste, "v2.MENTION_OBSERVATION", ct))
                await geste.InsererAsync("v2.MENTION_OBSERVATION", "MNTOB_ID_MNOBS", Present(await EditionsV2.ColonnesAsync(geste, "v2.MENTION_OBSERVATION", ct),
                    new Dictionary<string, object?>
                    {
                        ["MNTOB_ID_DSRCS"] = idDossier, ["MNTOB_ID_ACTRC"] = idActionBe, ["MNTOB_DIFFUSABLE"] = false, ["MNTOB_NUM_ORDRE"] = (short)2,
                        ["MNTOB_DATE_MENTION"] = jour, ["MNTOB_CODE_MENTION"] = "BEF", ["MNTOB_NUM_MENTION"] = chronoBe, ["MNTOB_ETAT_INFO"] = "1",
                        ["MNTOB_DIFFUSABLE_HISTO"] = true, ["MNTOB_ARTICLE60_A_ENVOYER"] = true,
                    }), ct);
            var colBe = await EditionsV2.ColonnesAsync(geste, "v2.BENEFICIAIRE_EFFECTIF", ct);
            var modalites = await DemandeClotureeV2.TableAsync(geste, "v2.BEN_EFFEC_MODAL_CTRL", ct);
            var colModal = modalites ? await EditionsV2.ColonnesAsync(geste, "v2.BEN_EFFEC_MODAL_CTRL", ct) : [];
            for (var iBe = 0; iBe < beneficiaires.Count; iBe++)
            {
                var b = beneficiaires[iBe];
                var via = detentions.GetValueOrDefault(iBe);
                var personneMorale = b.Denomination is not null;
                var dirigeant = b.Dirigeant is { } k ? dirigeants[k] : null;
                var adresseBe = b.Dirigeant is { } k2 ? ecrits[k2].Domicile : await AdresseAsync(geste, "", "", b.Voie!, "", b.CodePostal!, b.Commune!, ct);
                var idBeneficiaire = await geste.InsererAsync("v2.BENEFICIAIRE_EFFECTIF", "BENEF_ID_BENEF", Present(colBe, new Dictionary<string, object?>
                {
                    ["BENEF_ID_DSRCS"] = idDossier, ["BENEF_DATE_EFFET"] = dateEffet,
                    // Une personne morale : sa dénomination, son SIREN et son siège (BENEF_SIEGE, en texte ; BENEF_ID_ADRBS, son adresse), sans état civil.
                    ["BENEF_DENOMINATION"] = b.Denomination, ["BENEF_NUM_SIREN"] = b.Siren,
                    ["BENEF_SIEGE"] = personneMorale ? $"{b.Voie}, {b.CodePostal} {b.Commune!.ToUpperInvariant()}" : null,
                    ["BENEF_CIVILITE"] = personneMorale ? null : dirigeant?.Civilite ?? b.Civilite,
                    ["BENEF_PATRONYME"] = personneMorale ? null : dirigeant?.Nom ?? b.Nom,
                    ["BENEF_PRENOM_ETAT_CIVIL"] = personneMorale ? null : dirigeant?.Prenoms ?? b.Prenoms,
                    ["BENEF_NOM_USAGE"] = personneMorale ? null : dirigeant is null ? b.Nom : dirigeant.NomUsage ?? dirigeant.Nom,
                    ["BENEF_DATE_NAISSANCE"] = personneMorale ? null : (object?)dirigeant?.Naissance ?? b.Naissance,
                    ["BENEF_LIEU_NAISSANCE"] = personneMorale ? null : dirigeant?.Lieu ?? b.Lieu,
                    ["BENEF_DEPARTEMENT_NAISS"] = personneMorale ? null : dirigeant is null ? b.Departement : dirigeant.Departement,
                    ["BENEF_PAYS"] = personneMorale ? null : dirigeant?.Pays ?? "FRA",
                    ["BENEF_NATIONALITE"] = personneMorale ? null : dirigeant?.Nationalite ?? b.Nationalite, ["BENEF_ID_ADRBS"] = adresseBe,
                    ["BENEF_ID_DRGNT"] = b.Dirigeant is { } k3 ? ecrits[k3].Id : null, ["BENEF_SUPPRIME"] = false, ["BENEF_CREATE_DATE"] = geste.Maintenant,
                    ["BENEF_TYPE_MODIF_BE"] = "N",
                }), ct);
                if (modalites)
                {
                    // La detention directe est le total moins la part portee par la societe intermediaire (la part indirecte n'est pas comptee deux fois).
                    var capitalDirect = via is null ? b.Capital : b.Capital - via.Capital;
                    var votesDirect = via is null ? b.Votes : b.Votes - via.Votes;
                    // La detention indirecte par une societe (IND_PM, MODCTRLBE) : son identite, son siege, et sa part en pleine propriete (la nue-propriete
                    // n'est pas saisie : elle n'est pas reprise).
                    int? adresseVia = via is null ? null : await AdresseAsync(geste, "", "", via.Voie, "", via.CodePostal, via.Commune, ct);
                    await geste.InsererAsync("v2.BEN_EFFEC_MODAL_CTRL", "BENMC_ID_BENMC", new Dictionary<string, object?>
                    {
                        ["BENMC_ID_BENEF"] = idBeneficiaire, ["BENMC_CAPITAL_PCT_TOTAL"] = b.Capital, ["BENMC_DROITVOTE_PCT_TOTAL"] = b.Votes,
                        ["BENMC_CAP_DIRECT_plein"] = capitalDirect, ["BENMC_DV_DIRECT_plein"] = votesDirect, ["BENMC_POUVOIRNR"] = false, ["BENMC_POUVOIRAUTRE"] = false,
                        ["BENMC_REPLEGAL"] = false, ["BENMC_DETER_DECI_AG_SD"] = false,
                        ["BENMC_CAP_PM_total"] = via?.Capital, ["BENMC_CAP_PM_plein"] = via?.Capital, ["BENMC_DV_PM_total"] = via?.Votes, ["BENMC_DV_PM_plein"] = via?.Votes,
                        ["BENMC_DENOMINATION"] = via?.Denomination, ["BENMC_NUM_SIREN"] = via?.Siren,
                        ["BENMC_SIEGE"] = via is null ? null : $"{via.Voie}, {via.CodePostal} {via.Commune.ToUpperInvariant()}", ["BENMC_ID_ADRBS"] = adresseVia,
                    }.Where(v => colModal.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
                }
            }
        }

        // La demande validee (ses numeros « chrono-depot », comme RIG_DEV : « F26/009854-A2026/004017 »), avec son affaire, et son lien a
        // l'action des beneficiaires (DMND_ID_ACTION_2 : ULT_7FORMALBE.cs:413 ; 3 359 des 3 361 B1_C validees de RIG_DEV depuis 2025, que
        // l'archivage GED de la liasse des beneficiaires et l'etat INPI relisent : ArchivageLiasse.cs:252, ULT_JINPI_ETAT.cs:42).
        var idAffaire = await AffaireAsync(geste, demande, ct);
        var action2Ecrite = await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_ID_ACTION_2", ct);
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V', DMND_EN_COURS = 0, DMND_ID_DSRCS = @dossier, DMND_ID_ACTRC = @action,
                   DMND_NUM_INDICATIF = @gestion, DMND_LES_NUMEROS = LEFT(@numeros, 128), DMND_DATE_VALIDATION = @maintenant,
                   DMND_NOM = CASE WHEN NULLIF(LTRIM(RTRIM(DMND_NOM)), '') IS NULL THEN LEFT(@nom, 255) ELSE DMND_NOM END
                   {(action2Ecrite && idActionBe is not null ? ", DMND_ID_ACTION_2 = @action2" : "")}
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@action", idAction), new SqlParameter("@gestion", gestion),
            new SqlParameter("@numeros", $"{chrono}-{numDepot}"), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", denomination),
            new SqlParameter("@action2", idActionBe), new SqlParameter("@id", demande.Id));
        // L'arrivee, la categorie et la ligne du rapport general de la demande (« V »).
        var refusRapport = await RapportAsync(geste, demande.Id, demandeNeuve, "V", ct);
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
        var editions = new List<string>();
        foreach (var (code, ordreEdition, nombre, sceau, bac, sans, libelle) in Editions(donneesTransfert is not null))
            if (!Coche(Saisi(geste, EditionsRcsV2.Etape, sans)))
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, code, ordreEdition, null, sceau, ct, nombre, bac, rectoVerso: true, differe: true);
                if (!editions.Contains(libelle)) editions.Add(libelle);
            }
        var annonceEcrite = annonce with
        {
            Etat = BodaccV2.AEnvoyer, StatutRcs = "B", Denomination = denomination.Length > 200 ? denomination[..200] : denomination, Forme = forme,
            Sigle = NulSiVide(S(EtapeEntreprise, ChampSigle)), AdresseSiege = siege, CodeGreffe = greffe,
        };
        // Une annonce ITRCB publie le transfert, la dénomination et le siège (ULT_GERBODIMR.cls:1295-1298) : ni capital, ni activité, ni dirigeants.
        var idAnnonce = await BodaccV2.EcrireImmatriculationAsync(geste, annonceEcrite, idAction,
            donneesTransfert is null ? new BodaccV2.Immatriculation(capital, monnaie, variable, activite, debut, administration)
                                     : new BodaccV2.Immatriculation(null, null, false, null, null, []),
            ct, donneesTransfert is null ? null : DescriptifTransfert);

        var message = $"Immatriculation enregistrée dans la base du greffe : dossier {FormeLigne.NumeroGestion(gestion)} de {denomination} " +
                      $"(SIREN {FormeLigne.Siren(siren)}), demande {demande.Numero} validée, arrivée {numArrivee}, inscription {chrono}, dépôt {numDepot}, " +
                      $"{dirigeants.Count + dirigeantsPm.Count} dirigeant{(dirigeants.Count + dirigeantsPm.Count > 1 ? "s" : "")}" +
                      (dirigeantsPm.Count > 0 ? $" dont {dirigeantsPm.Count} personne{(dirigeantsPm.Count > 1 ? "s" : "")} morale{(dirigeantsPm.Count > 1 ? "s" : "")} " +
                                                $"(représentant permanent : {string.Join(", ", dirigeantsPm.Select(d => $"{d.Civilite} {d.Nom} {d.Prenoms}"))})" : "") +
                      (numerosCasier.Count > 0 ? $" (casier judiciaire à interroger : {string.Join(", ", numerosCasier)})" : "") +
                      (declareBe ? $", {beneficiaires.Count} bénéficiaire{(beneficiaires.Count > 1 ? "s" : "")} effectif{(beneficiaires.Count > 1 ? "s" : "")} " +
                                   $"(arrivée {arriveeBe}, inscription {chronoBe})" : "") +
                      $" ; {facture.Message()} ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; " +
                      $"{BodaccV2.Message(annonceEcrite)}. {NonRepris}";
        if (avertissements.Count > 0) message += " Attention : " + string.Join(" ", avertissements);
        return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("dossier", $"le dossier RCS {FormeLigne.NumeroGestion(gestion)}", idDossier.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Gestion = gestion, Siren = siren, Denomination = denomination, Forme = forme, Demande = demande.Numero, Arrivee = numArrivee,
                      Chrono = chrono, Depot = numDepot, Dirigeants = dirigeants.Select(d => $"{d.Fonction} {d.Nom} {d.Prenoms}").ToArray(),
                      DirigeantsPm = dirigeantsPm.Select(d => $"{d.Fonction} {d.Denomination} (représentant {d.Nom} {d.Prenoms})").ToArray(),
                      Beneficiaires = beneficiaires.Select(b => b.Dirigeant is { } k ? $"{dirigeants[k].Nom} {dirigeants[k].Prenoms}" : $"{b.Nom} {b.Prenoms}").ToArray(),
                      ArriveeBeneficiaires = arriveeBe, ChronoBeneficiaires = chronoBe }),
            .. facture.Traces(idClientCree),
            new TraceGeste("dossier", $"l'annonce BODACC {annonce.Type} du dossier {FormeLigne.NumeroGestion(gestion)}", idAnnonce.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { annonce.Type, Etat = annonceEcrite.Etat, Action = idAction }),
        ]);
    }

    /// <summary>
    /// LA RECLAMATION, LA MISE EN ATTENTE ET LE REFUS d'une immatriculation (voir l'en-tete, « CE QU'ECRIT UNE DECISION ») : la formalite
    /// n'est pas enregistree ; la demande passe reclamee (N), en attente (W) ou refusee (O), avec son evenement attendu, son motif, sa lettre
    /// et, pour un refus, sa facture et sa lettre recommandee.
    /// </summary>
    private static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, DemandeRecue? demande, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        var jour = geste.Maintenant.Date;
        // Le motif (G5MTF1 : CODE_MOTIF ouvert aux reclamations RCS, R_CODEMOTIF_RCS_RECL, ou aux refus, R_CODEMOTIF_RCS_REF).
        var (motif, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, "R_CODEMOTIF_RCS_RECL", "R_CODEMOTIF_RCS_REF", ct, attenteAdmise: true);
        var erreurs = new List<ChampEnErreur>(erreursMotif);
        var decision = ReclamationRefusV2.Decision(geste);
        var (refus, attente) = (decision == ReclamationRefusV2.Refuser, decision == ReclamationRefusV2.Attendre);
        var etat = refus ? "O" : attente ? "W" : "N";
        // La denomination : saisie, sinon le nom de la demande recue (« <denomination> <numero de liaison> » d'une arrivee de l'INPI).
        var denomination = S(EtapeEntreprise, ChampDenomination);
        if (denomination.Length == 0 && demande is not null) denomination = NomSansLiaison(demande);
        if (denomination.Length == 0)
            erreurs.Add(IssueGeste.Champ(EtapeEntreprise, ChampDenomination, Obligatoire($"{EtapeEntreprise} › {ChampDenomination}")));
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
        var entite = new DepotsRcsV2.EntiteRcs(true, 0, "", "B1", false, false, denomination, null);
        FacturationV2.Preparation? facturation = null;
        FacturationV2.ClientChoisi? clientLettre = null;
        if (refus)
        {
            List<FacturationV2.ArticleDemande> articles = reclamee
                ? [new("21-RCREJ", 1, $"PM {denomination}"), new("21-RCRET", 1)]
                : [new("21-RCRET", 1, $"PM {denomination}")];
            var (preparee, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, CodeProcessus, articles, arrivee!.Value, demande?.Inpi ?? false, ct);
            if (preparee is null) return refusFacturation!;
            facturation = preparee;
        }
        else if (client.Length > 0)
        {
            var (lu, expedition, refusClient) = await FacturationV2.ClientsAsync(geste, entite, CodeProcessus, ct);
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
            var (creee, refusCreation) = await CreerDemandeAsync(geste, CodeProcessus, etat, ct);
            if (creee is null) return IssueGeste.Refuser(refusCreation!);
            demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false);
        }
        string? numArrivee = null;
        var idAction = demande.IdAction;
        if (idAction is null)
        {
            var (numero, refusNumero) = await NumeroAsync(geste, "RA1", arrivee!.Value.Year, ct);
            if (numero is null) return IssueGeste.Refuser(refusNumero!);
            numArrivee = numero;
            idAction = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
            {
                ["NumeroArrivee"] = numero, ["DateArrivee"] = arrivee.Value, ["CodeProcessus"] = CodeProcessus, ["EtatInfo"] = "1", ["EtatAction"] = "1",
                ["SurNotification"] = false,
            }, ct);
        }
        int? idExpedition = null;
        if (clientLettre is not null) idExpedition = (await FacturationV2.ClientAsync(geste, clientLettre, ct)).Id;
        var expeditionEcrite = idExpedition is not null && await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_ID_CLIENT_EXPEDITION", ct);
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = @etat, DMND_EN_COURS = 0, DMND_ID_ACTRC = @action,
                   DMND_NOM = CASE WHEN NULLIF(LTRIM(RTRIM(DMND_NOM)), '') IS NULL THEN LEFT(@nom, 255) ELSE DMND_NOM END
                   {(expeditionEcrite ? ", DMND_ID_CLIENT_EXPEDITION = @expedition" : "")}
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@etat", etat), new SqlParameter("@action", idAction), new SqlParameter("@nom", denomination),
            new SqlParameter("@expedition", (object?)idExpedition ?? DBNull.Value), new SqlParameter("@id", demande.Id));
        // L'arrivee, la categorie et la ligne du rapport general de la demande, close a son etat (N, W ou O).
        var refusRapport = await RapportAsync(geste, demande.Id, demandeNeuve, etat, ct);
        if (refusRapport is not null) return IssueGeste.Refuser(refusRapport);

        // L'evenement attendu RINFO (cree a la premiere decision), son detail N, W ou O, le motif ; la date de reception sur le detail precedent.
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, demande.Id, TypeEvenementAttendu, etat, motif!, reception, ct);
        FacturationV2.Facturation? facture = null;
        int? idClientCree = null;
        if (refus)
        {
            // L'evenement RETOURNER que le refus ajoute (sans detail ni frais : 278431 du refus D2607700107).
            await geste.InsererAsync("v2.EVENEMENT_ATTENDU", "EVNAT_ID_EVNAT", new Dictionary<string, object?>
            {
                ["EVNAT_ID_DMND"] = demande.Id, ["EVNAT_TYPE_EVENEMENT"] = TypeEvenementRetour, ["EVNAT_ETAT"] = true, ["EVNAT_DATE_TRANSMIS"] = geste.Maintenant,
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
                await LignesEditionV2.AjouterAsync(geste, demande.Id, "ARECLAREJ_9_IMP", 1, null, "signature", ct, rectoVerso: true);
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
                      (demande.Inpi || refus
                          ? " Non repris par la V3 : " + string.Join(", ", new[]
                          {
                              demande.Inpi ? "la réponse au guichet unique (INPI)" : null,
                              refus ? "la copie CFE de la notification de refus" : null,
                          }.OfType<string>()) + "."
                          : "");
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
    private static async Task<string?> RapportAsync(GesteEnCours geste, int idDemande, bool demandeNeuve, string etat, CancellationToken ct)
    {
        if (demandeNeuve) return (await EnregistrerDemandeAsync(geste, idDemande, CodeProcessus, etat, ct)).Refus;
        await LigneRapportAsync(geste, idDemande, etat, ct);
        return null;
    }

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
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e AND EVATDT_ETAT_DEMANDE = 'N'", ct,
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
            else if (a.Code.EndsWith("-RCRET", StringComparison.Ordinal) || a.Code.EndsWith("-RCIPM", StringComparison.Ordinal)) dans = false;
            if (dans) frais += a.Ttc;
        }
        if (frais == 0) return;
        await geste.EcrireAsync("UPDATE v2.EVENEMENT_ATTENDU SET EVNAT_FRAIS_RECLAMATION = @f WHERE EVNAT_ID_EVNAT = @e", ct,
            new SqlParameter("@f", frais), new SqlParameter("@e", evenement));
        await geste.EcrireAsync("""
            UPDATE v2.EVENEMENT_ATTENDU_DETAIL SET EVATDT_FRAIS_RECLAMATION = @f
            WHERE EVATDT_ID_EVATDT = (SELECT MAX(EVATDT_ID_EVATDT) FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e AND EVATDT_ETAT_DEMANDE = 'N')
            """, ct, new SqlParameter("@f", frais), new SqlParameter("@e", evenement));
    }

    /// <summary>L'affaire de la demande ; creee et liee si elle n'en a pas (Demande.cs:493).</summary>
    private static async Task<int> AffaireAsync(GesteEnCours geste, DemandeRecue demande, CancellationToken ct)
    {
        if (demande.IdAffaire is { } existante) return existante;
        var idAffaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AFFRE = @a WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@a", idAffaire), new SqlParameter("@id", demande.Id));
        return idAffaire;
    }

    /// <summary>Le numero d'arrivee (RA1) de l'action du registre <paramref name="idAction"/> ; null si elle n'existe pas.</summary>
    private static async Task<string?> NumeroArriveeAsync(GesteEnCours geste, int idAction, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT NumeroArrivee FROM rec.ActionRegistre WHERE Id = @a", ct, new SqlParameter("@a", idAction));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroArrivee") : null;
    }

    /// <summary>Les editions « lot un » d'une B1_C validee, dans l'ordre et avec les valeurs de RIG_DEV (300 B1_C validees sur 300, lues le
    /// 03/12/2026) : code du modele, rang, exemplaires, sceau, bac, la case qui la retire, son libelle au message.</summary>
    private static IEnumerable<(string Code, short Ordre, short Nombre, string Sceau, string Bac, string Sans, string Libelle)> Editions(bool transfert) =>
        transfert
            // Un transfert (RIG_DEV, demande D2608300013) : les rangs, sceaux et la notification ANOTIF (rang 8) de RIG v2.
            ? new (string, short, short, string, string, string, string)[]
            {
                ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                ("KBISXML_2_PDF", 2, 1, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                ("KBISXML_1_PDF", 3, 4, "sceau", "SB", SansKbis, "extrait Kbis"),
                ("CDAS_1_IMP", 5, 1, "sceau", "SB", SansCertificat, "certificat de dépôt des actes"),
                ("FACT_3_IMP", 7, 1, "sceau", "NORMAL", SansFacture, "facture"),
                ("ANOTIF_1_IMP", 8, 1, "sceau-et-signature", "NORMAL", "", "notification de la formalité"),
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

    /// <summary>La demande recue de numero <paramref name="numero"/>, verrouillee pour le geste ; null et le refus sinon.</summary>
    private static async Task<(DemandeRecue? Demande, string? Refus)> DemandeAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_ID_AFFRE, d.DMND_DATE_CREATION, d.DMND_ETAT_DEMANDE, d.DMND_CODE_PROSS,
                   d.DMND_NUM_LIAISON, d.DMND_ID_ACTRC
            FROM v2.DEMANDE AS d WITH (UPDLOCK) WHERE d.DMND_NUM_DEMANDE = @n ORDER BY d.DMND_ID_DMND DESC
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return (null, $"Aucune demande ne porte le numéro « {numero} » dans la base du greffe.");
        var code = FormeLigne.Texte(r, "DMND_CODE_PROSS");
        if (code is not (CodeProcessus or CodeTransfert)) return (null, RefusCode(numero, code));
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
    /// Le refus d'une demande qui n'est ni une B1_C ni une B1_T, dit par son nom. Une immatriculation d'un commerçant (A1_C) reste à faire.
    /// La documentation de RIG v2 n'en donne que le nombre d'étapes (35, Documentation\artifacts\data-config\adaptateur-etape.md:359) : ni leur
    /// liste, ni la facture, ni l'annonce BODACC ne sont dans les sources. Rien n'est enregistré (lot 29, 05/12/2026).
    /// </summary>
    private static string RefusCode(string numero, string code) => code switch
    {
        "A1_C" => $"La demande {numero} est l'immatriculation d'un commerçant (A1_C) : la V3 ne la reprend pas encore. " +
                  "Son processus (35 étapes), sa facture et son annonce BODACC restent à reprendre. Rien n'est enregistré.",
        _ => $"La demande {numero} est une formalité « {code} », pas une immatriculation principale de société (B1_C ou B1_T).",
    };

    /// <summary>
    /// CE QUE LA DEMANDE RECUE PORTE DEJA, cle « Section › Libelle » de l'ecran : sa date d'arrivee, et les valeurs que le flux du guichet
    /// unique (INPI) a posees dans SA saisie du moteur VB6 -- v2.ETAPE (ETP_IDDMD), OPERATION, ULT : chaque ULT nomme sa table, sa colonne
    /// (ULT_TABLE, ULT_ATTRIBUT) et porte sa valeur (ULT_VALEUR), comme la demande 7035482 de RIG_DEV (ARCH MARKET : SIREN, forme, capital,
    /// siege, activite, dirigeant BRAUN, beneficiaires et leurs pourcentages). Une adresse y vaut « id@lignes » (S6EF01) : celle de
    /// rec.Adresse (ADRESSE_BASE) si elle existe, sinon ses lignes (la derniere « code postal commune »). Une base sans ces tables, ou une
    /// demande sans saisie (une arrivee au guichet), ne rend que la date d'arrivee.
    /// </summary>
    private static async Task<Dictionary<string, string>> RepriseAsync(GesteEnCours geste, DemandeRecue demande, CancellationToken ct)
    {
        var reprises = new Dictionary<string, string>();
        void Poser(string etape, string champ, string? valeur) { if (!string.IsNullOrWhiteSpace(valeur)) reprises.TryAdd(GesteEcran.Cle(etape, champ), valeur.Trim()); }
        var ults = new List<(string Etape, int Occurrence, string Operation, string Table, string Attribut, string Valeur)>();
        if (await DemandeClotureeV2.TableAsync(geste, "v2.ULT", ct) && await DemandeClotureeV2.TableAsync(geste, "v2.OPERATION", ct)
            && await DemandeClotureeV2.TableAsync(geste, "v2.ETAPE", ct))
        {
            await using var r = await geste.LireAsync("""
                SELECT e.ETP_CODE, e.ETP_NUM_OCCURENCE, o.OPRTN_CODE, u.ULT_TABLE, ISNULL(u.ULT_ATTRIBUT, ''), CONVERT(varchar(max), u.ULT_VALEUR)
                FROM v2.ETAPE AS e JOIN v2.OPERATION AS o ON o.OPRTN_ID_ETP = e.ETP_ID_ETP JOIN v2.ULT AS u ON u.ULT_ID_OPRTN = o.OPRTN_ID_OPRTN
                WHERE e.ETP_IDDMD = @d AND u.ULT_TABLE IS NOT NULL AND u.ULT_VALEUR IS NOT NULL AND CONVERT(varchar(max), u.ULT_VALEUR) <> ''
                ORDER BY e.ETP_NUM_ORDRE, e.ETP_NUM_OCCURENCE, o.OPRTN_NUM_ORDRE, u.ULT_NUM_ORDRE
                """, ct, new SqlParameter("@d", demande.Id));
            while (await r.ReadAsync(ct))
                ults.Add((r.GetString(0).Trim(), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), r.GetString(2).Trim(), r.GetString(3).Trim(),
                          r.GetString(4).Trim(), r.GetString(5)));
        }
        string? V(string etape, string table, string attribut, int occurrence = 1, string? operation = null) =>
            ults.FirstOrDefault(u => u.Etape == etape && u.Occurrence == occurrence && u.Table == table && u.Attribut == attribut
                                     && (operation is null || u.Operation == operation)).Valeur is { } v && v.Trim().Length > 0 ? v.Trim() : null;
        static string? Jour(string? v) => v is not null && DateTime.TryParseExact(v.Trim(), ["dd/MM/yyyy", "dd/MM/yyyy HH:mm:ss"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        static string? Case(string? v) => v is "1" or "True" or "true" ? "true" : null;
        static string? Pourcent(string? v) => v is not null && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var p)
            ? p.ToString("0.##", CultureInfo.InvariantCulture) : null;
        int[] Occurrences(string etape) => [.. ults.Where(u => u.Etape == etape).Select(u => u.Occurrence).Distinct().Order()];

        Poser(EtapeDemande, ChampArrivee, Jour(V("1RBC", "ACTION_RCS", "DATE_ARRIVEE")) ?? demande.Creation?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (ults.Count == 0) return reprises;
        Poser(EtapeDossier, ChampSiren, V("1RBC", "DOSSIER_RCS", "SIREN"));
        Poser(EtapeEntreprise, ChampDenomination, V("2RIPM_1", "INSCRIT_PM", "DENOMINATION_USAGE"));
        Poser(EtapeEntreprise, ChampSigle, V("2RIPM_1", "INSCRIT_PM", "SIGLE"));
        Poser(EtapeEntreprise, ChampNomCommercial, V("2RIPM_1", "INSCRIT_PM", "NOM_COMMERCIAL") ?? V("ETB_PCPEC", "ETABLISSEMENT", "NOM_COMMERCIAL"));
        Poser(EtapeEntreprise, ChampForme, V("2RIPM_1", "INSCRIT_PM", "FORME_JURIDIQUE_UTI") ?? V("1RBC", "INSCRIT_PM", "FORME_JURIDIQUE_UTI"));
        Poser(EtapeEntreprise, ChampAssocieUnique, Case(V("2RIPM_1", "INSCRIT_PM", "ASSOCIE_UNIQUE")));
        Poser(EtapeEntreprise, ChampDuree, V("2RIPM_1", "INSCRIT_PM", "DUREE"));
        Poser(EtapeEntreprise, ChampCapital, V("2RIPM_1", "CAPITAL", "MONTANT"));
        Poser(EtapeEntreprise, ChampMonnaie, V("2RIPM_1", "CAPITAL", "MONNAIE"));
        Poser(EtapeEntreprise, ChampVariable, Case(V("2RIPM_1", "CAPITAL", "VARIABLE")));
        if (await AdresseRepriseAsync(geste, V("ETB_SIEGE", "ADRESSE_BASE", "ID_ADRBS"), ct) is { } siege)
        {
            Poser(EtapeSiege, ChampNumeroVoie, siege.Numero);
            Poser(EtapeSiege, ChampTypeVoie, siege.Type);
            Poser(EtapeSiege, ChampVoie, siege.Voie);
            Poser(EtapeSiege, ChampComplement, siege.Complement);
            Poser(EtapeSiege, ChampCodePostal, siege.CodePostal);
            Poser(EtapeSiege, ChampCommune, siege.Commune);
        }
        Poser(EtapeSiege, ChampDebut, Jour(V("ETB_PCPEC", "ETABLISSEMENT", "DATE_DEBUT")));
        Poser(EtapeSiege, ChampEnseigne, V("ETB_PCPEC", "ETABLISSEMENT", "ENSEIGNE"));
        Poser(EtapeActivite, ChampActivite, V("2RPAC_2", "ACTIVITE", "ACTIVITE_DECLAREE"));
        Poser(EtapeActivite, ChampNaf, V("2RPAC_2", "ACTIVITE", "CODE_NAF"));

        // Les dirigeants personnes physiques (2RDIR_S1, une occurrence chacun) : le premier dans les champs de l'etape, les autres en lignes.
        var identites = new List<(string Nom, string Prenoms, string? Naissance)>();
        var autres = new List<string>();
        foreach (var occ in Occurrences("2RDIR_S1"))
        {
            if (V("2RDIR_S1", "DIRIGEANT", "PERSONNE_PHYSIQUE", occ) is "0") continue;
            string? D(string attribut) => V("2RDIR_S1", "DIRIGEANT_PP", attribut, occ);
            var domicile = await AdresseRepriseAsync(geste, V("2RDIR_S1", "ADRESSE_BASE", "ID_ADRBS", occ), ct);
            var (fonction, nom, prenoms, naissance) = (V("2RDIR_S1", "DIRIGEANT", "FONCTION_DIRIGEANT", occ), D("PATRONYME"), D("PRENOMS_ETAT_CIVIL"), Jour(D("DATE_NAISSANCE")));
            if (nom is null) continue;
            identites.Add((nom.ToUpperInvariant(), prenoms ?? "", naissance));
            var voie = domicile is null ? null : string.Join(" ", new[] { domicile.Numero, domicile.Type, domicile.Voie }.Where(p => !string.IsNullOrWhiteSpace(p)));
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
                Poser(EtapeDirigeants, ChampDomVoie, voie);
                Poser(EtapeDirigeants, ChampDomCp, domicile?.CodePostal);
                Poser(EtapeDirigeants, ChampDomCommune, domicile?.Commune);
            }
            else
                autres.Add(string.Join(" ; ", fonction, D("CIVILITE"), nom, prenoms, naissance, D("LIEU_NAISSANCE"), D("DEPARTEMENT_NAISS"), D("NATIONALITE"),
                                       voie, domicile?.CodePostal, domicile?.Commune));
        }
        Poser(EtapeDirigeants, ChampAutres, autres.Count == 0 ? null : string.Join("\n", autres));

        // Les actes (2RACT_S, une occurrence par piece : STC, BANQ, LSOU) et le premier exercice (1REXEPM).
        foreach (var occ in Occurrences("2RACT_S"))
        {
            var date = Jour(V("2RACT_S", "ACTE_DEPOSE", "DATE", occ));
            switch (V("2RACT_S", "ACTE_DEPOSE", "ABREGE_PIECE", occ))
            {
                case "STC": Poser(EtapeActes, ChampStatuts, date); break;
                case "BANQ": Poser(EtapeActes, ChampFonds, date); break;
                case "LSOU": Poser(EtapeActes, ChampSouscripteurs, date); break;
            }
        }
        Poser(EtapeExercice, ChampCloture, Jour(ults.FirstOrDefault(u => u.Etape == "1REXEPM" && u.Table == "EXERCICE" && u.Attribut == "DATE_CLOTURE"
                                                                    && u.Valeur.Trim().Length > 0).Valeur));

        // Les beneficiaires effectifs (BEEFFECTIF, une occurrence chacun) : « dirigeant N » s'il est un dirigeant repris (meme nom, prenoms
        // et naissance), sinon son identite et son adresse ; ses pourcentages du capital et des droits de vote (MODCTRLBE).
        var lignesBe = new List<string>();
        foreach (var occ in Occurrences("BEEFFECTIF"))
        {
            string? B(string attribut) => V("BEEFFECTIF", "BENEFICIAIRE_EFFECTIF", attribut, occ);
            var nom = B("PATRONYME");
            if (nom is null) continue;
            if (lignesBe.Count == 0) Poser(EtapeBeneficiaires, ChampDateEffet, Jour(B("DATE_EFFET")));
            var (capital, votes) = (Pourcent(V("BEEFFECTIF", "BEN_EFFEC_MODAL_CTRL", "CAPITAL_PCT_TOTAL", occ)) ?? "",
                                    Pourcent(V("BEEFFECTIF", "BEN_EFFEC_MODAL_CTRL", "DROITVOTE_PCT_TOTAL", occ)) ?? "");
            var naissance = Jour(B("DATE_NAISSANCE"));
            var rang = identites.FindIndex(i => i.Nom == nom.ToUpperInvariant() && i.Prenoms == (B("PRENOM_ETAT_CIVIL") ?? "") && i.Naissance == naissance);
            if (rang >= 0) { lignesBe.Add($"dirigeant {rang + 1} ; {capital} ; {votes}"); continue; }
            var adresse = await AdresseRepriseAsync(geste, V("BEEFFECTIF", "ADRESSE_BASE", "ID_ADRBS", occ, "INFIDBEEFF"), ct);
            lignesBe.Add(string.Join(" ; ", B("CIVILITE"), nom, B("PRENOM_ETAT_CIVIL"), naissance, B("LIEU_NAISSANCE"), B("DEPARTEMENT_NAISS"), B("NATIONALITE"),
                adresse is null ? null : string.Join(" ", new[] { adresse.Numero, adresse.Type, adresse.Voie }.Where(p => !string.IsNullOrWhiteSpace(p))),
                adresse?.CodePostal, adresse?.Commune, capital, votes));
        }
        Poser(EtapeBeneficiaires, ChampBeneficiaires, lignesBe.Count == 0 ? null : string.Join("\n", lignesBe));
        return reprises;
    }

    /// <summary>Une adresse reprise d'une ULT S6EF01 (« id@lignes ») : celle de rec.Adresse d'identifiant id, sinon ses lignes.</summary>
    private sealed record AdresseReprise(string? Numero, string? Type, string Voie, string? Complement, string CodePostal, string Commune);

    private static async Task<AdresseReprise?> AdresseRepriseAsync(GesteEnCours geste, string? valeur, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(valeur)) return null;
        var arobase = valeur.IndexOf('@', StringComparison.Ordinal);
        if (arobase > 0 && int.TryParse(valeur[..arobase], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            await using var r = await geste.LireAsync("SELECT NumeroVoie, TypeVoie, NomVoie, SuiteAdresse, CodePostal, Localite FROM rec.Adresse WHERE Id = @id", ct,
                new SqlParameter("@id", id));
            if (await r.ReadAsync(ct) && !r.IsDBNull(2) && !r.IsDBNull(4))
                return new AdresseReprise(NulSiVide(FormeLigne.Texte(r, "NumeroVoie")), NulSiVide(FormeLigne.Texte(r, "TypeVoie")), FormeLigne.Texte(r, "NomVoie").Trim(),
                    NulSiVide(FormeLigne.Texte(r, "SuiteAdresse")), FormeLigne.Texte(r, "CodePostal").Trim(), FormeLigne.Texte(r, "Localite").Trim());
        }
        var lignes = valeur[(arobase + 1)..].Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        if (lignes.Length < 2 || lignes[^1].Length < 7 || !lignes[^1][..5].All(char.IsAsciiDigit)) return null;
        return new AdresseReprise(null, null, lignes[0], lignes.Length > 2 ? string.Join(" ", lignes[1..^1]) : null, lignes[^1][..5], lignes[^1][5..].Trim());
    }

    /// <summary>Un pourcentage saisi (0 a 100, virgule ou point, « % » accepte) : vrai s'il est lisible ou vide ; <paramref name="valeur"/> reste null s'il est vide.</summary>
    private static bool PourcentageValide(string texte, out double? valeur)
    {
        valeur = null;
        if (texte.Length == 0) return true;
        if (!double.TryParse(texte.Replace(',', '.').TrimEnd('%').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) || p is < 0 or > 100)
            return false;
        valeur = p;
        return true;
    }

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

    private static bool CodePostalFrancais(string cp) => cp.Length == 5 && cp.All(char.IsAsciiDigit);

    private static string? NulSiVide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static DateTime DernierJour(DateTime d) => new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);

    private static int Age(DateTime naissance, DateTime jour) => jour.Year - naissance.Year - (jour.DayOfYear < naissance.DayOfYear ? 1 : 0);

    /// <summary>Les valeurs dont la table porte la colonne (une base de banc n'en a qu'une partie) : les colonnes essentielles, absentes,
    /// font echouer l'insertion (rien n'est ecrit).</summary>
    private static Dictionary<string, object?> Present(HashSet<string> colonnes, Dictionary<string, object?> valeurs)
        => valeurs.Where(v => colonnes.Contains(v.Key) || v.Key.EndsWith("_ID_DSRCS", StringComparison.Ordinal) || v.Key.EndsWith("_ID_DRGNT", StringComparison.Ordinal)
                              || v.Key.EndsWith("_ID_INSPM", StringComparison.Ordinal) || v.Key.EndsWith("_ID_ACTRC", StringComparison.Ordinal))
                  .ToDictionary(v => v.Key, v => v.Value);

    /// <summary>Le dossier du greffe qui porte deja le SIREN <paramref name="siren"/> : son numero de gestion ; null sinon.</summary>
    private static async Task<string?> DossierDuSirenAsync(GesteEnCours geste, string siren, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) NumeroGestion FROM rec.DossierRcs WHERE Siren = @s ORDER BY Id", ct, new SqlParameter("@s", siren));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroGestion") : null;
    }

    /// <summary>La forme juridique de RIG v2 : vrai si elle exige un capital (R_FORMEJURID_VERIF_CAPITAL, VERIFCAPS:52-55) ; null si elle n'existe
    /// pas. Une base sans la table (un banc) admet toute forme, sans exiger de capital.</summary>
    /// <summary>
    /// Le libellé simplifié d'une forme juridique, comme SimplifieEdit de RIG v2 (ULT, modFctGenerales.bas : la colonne SIMPLIFIE_EDIT de la table de
    /// référence, ici R_FORMEJURID_SIMPLIFIE_EDIT du DDL RigDatabase/dbo/Tables/FORME_JURIDIQUE_UTI.sql). Sans colonne, sans ligne ou sans libellé : la forme telle quelle.
    /// </summary>
    private static async Task<string> FormeSimplifieeAsync(GesteEnCours geste, string forme, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FORME_JURIDIQUE_UTI", ct)) return forme;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.FORME_JURIDIQUE_UTI", "R_FORMEJURID_SIMPLIFIE_EDIT", ct)) return forme;
        await using var r = await geste.LireAsync("SELECT R_FORMEJURID_SIMPLIFIE_EDIT FROM v2.FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = @f", ct,
            new SqlParameter("@f", forme));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } simplifie ? simplifie : forme;
    }

    private static async Task<bool?> FormeAsync(GesteEnCours geste, string forme, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FORME_JURIDIQUE_UTI", ct)) return false;
        var verif = await DemandeClotureeV2.ColonneAsync(geste, "v2.FORME_JURIDIQUE_UTI", "R_FORMEJURID_VERIF_CAPITAL", ct);
        await using var r = await geste.LireAsync($"""
            SELECT {(verif ? "CONVERT(bit, ISNULL(R_FORMEJURID_VERIF_CAPITAL, 0))" : "CONVERT(bit, 0)")} FROM v2.FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = @f
            """, ct, new SqlParameter("@f", forme));
        return await r.ReadAsync(ct) ? r.GetBoolean(0) : null;
    }

    /// <summary>La fonction de dirigeant de RIG v2 : son libelle developpe (R_FONCTIONDI_DEVELOPPE_EDIT, celui de la phrase BODACC), sinon son
    /// libelle d'ecran, sinon son code ; null si elle n'existe pas.</summary>
    private static async Task<string?> FonctionAsync(GesteEnCours geste, string fonction, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FONCTION_DIRIGEANT", ct)) return fonction;
        var developpe = await DemandeClotureeV2.ColonneAsync(geste, "v2.FONCTION_DIRIGEANT", "R_FONCTIONDI_DEVELOPPE_EDIT", ct);
        var ecran = await DemandeClotureeV2.ColonneAsync(geste, "v2.FONCTION_DIRIGEANT", "R_FONCTIONDI_LIBELLE_ECRAN", ct);
        await using var r = await geste.LireAsync($"""
            SELECT COALESCE({(developpe ? "NULLIF(RTRIM(R_FONCTIONDI_DEVELOPPE_EDIT), ''), " : "")}{(ecran ? "NULLIF(RTRIM(R_FONCTIONDI_LIBELLE_ECRAN), ''), " : "")}R_FONCTIONDI_VALEUR)
            FROM v2.FONCTION_DIRIGEANT WHERE R_FONCTIONDI_VALEUR = @f
            """, ct, new SqlParameter("@f", fonction));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;
    }

    /// <summary>Une adresse en France (rec.Adresse = ADRESSE_BASE) : une adresse identique est reprise, sinon creee (comme
    /// GuichetCommandesWeb.AdresseAsync).</summary>
    private static async Task<int> AdresseAsync(GesteEnCours geste, string numero, string typeVoie, string voie, string complement, string codePostal,
                                                string commune, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM rec.Adresse
            WHERE ISNULL(RTRIM(NumeroVoie), '') = @num AND ISNULL(RTRIM(TypeVoie), '') = @type AND RTRIM(NomVoie) = @voie
                  AND ISNULL(RTRIM(SuiteAdresse), '') = @suite AND RTRIM(CodePostal) = @cp AND RTRIM(Localite) = @ville
            ORDER BY Id DESC
            """, ct, new SqlParameter("@num", numero.Trim()), new SqlParameter("@type", typeVoie.Trim()), new SqlParameter("@voie", voie.Trim()),
            new SqlParameter("@suite", complement.Trim()), new SqlParameter("@cp", codePostal.Trim()), new SqlParameter("@ville", commune.Trim().ToUpperInvariant())))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rec.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NumeroVoie"] = NulSiVide(numero), ["TypeVoie"] = NulSiVide(typeVoie), ["NomVoie"] = voie.Trim(), ["SuiteAdresse"] = NulSiVide(complement),
            ["CodePostal"] = codePostal.Trim(), ["Localite"] = commune.Trim().ToUpperInvariant(), ["Pays"] = "FRA", ["EtatInfo"] = "1",
        }, ct);
    }
}

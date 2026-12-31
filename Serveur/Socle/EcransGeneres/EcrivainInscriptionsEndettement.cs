using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Saisir une inscription » (PROC_CINS ; sa saisie en masse PROC_CINSM est le mode « Par lot » de la Saisie) : CRÉER une inscription
/// et la VALIDER, avec sa facture, dans la base du greffe. Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurInscriptionsEndettement.cs ;
/// l'écran : Pont/EcransGeneres/Inscriptions.cs. Plan-0b5d53ce « RIG V3 : tout ce que les greffes faisaient dans leurs procs », lot 13, 03/12/2026.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) : RIG\DLL\Processus\Inscriptions\PROC_CINS\PROC_CINS.cs et PROC_CINSM\PROC_CINSM.cs ; leur mère
/// RIG\DLL\EtapeRCS\Rig_Etape_Endettement\Generique\PROC_INSCRIPTION_GENERIQUE.cs ; l'inscription par défaut OPE_TYPE_INSCRIPTION.cs:47-58 ;
/// l'enregistrement Outils\DLL\RigMetier\Inscription\Inscription.cs:1690-1890 (Sauve) ; les paramètres par type
/// Inscription.parametre.cs:445-480, :1564-1590 (INSCRIPTION_PARAMETRE : le type, sinon le défaut, au plus récent activé) et leurs colonnes
/// d'origine dans TYPE_INSCRIPTION (InscriptionParametre.GetOldParamName, InscriptionParametre.cs:193-240) ; le nom de la demande
/// Inscription.cs:76-80 et TableRef\TYPE_INSCRIPTION.cs:125-180 (GetCodeProcessus).
///
/// CHIFFRES DE RIG_DEV : les décomptes et numéros « lus » ou « mesurés dans RIG_DEV » cités dans ce fichier ont été LUS HORS GARDE-FOU par des
/// passes précédentes du lot, contre l'ordre de ne plus lire la base du greffe (message du chef, 05/12/2026). Ils ne valent pas comparaison :
/// à reconfirmer au lot 17.
///
/// CONTRÔLES, avant toute écriture, TOUS À LA FOIS, chacun sur son champ (champs en rouge, lot 1 du plan) :
///   - le débiteur : un numéro de gestion ou un SIREN, qui désignent un dossier RCS (le même s'ils sont saisis tous les deux) ; ou, case
///     « Débiteur hors RCS » cochée (lot 28, 05/12/2026), une dénomination, sans numéro de gestion, et un SIREN qui n'est celui d'aucun dossier ;
///   - le type d'inscription : obligatoire (OPE_TYPE_INSCRIPTION, passage en saisie), connu de TYPE_INSCRIPTION ; une inscription sur
///     bateau (H, Q, SF, SM, JF) demande la fiche du bateau (EcrivainInscriptionsEndettement.Bateau.cs) ;
///   - la date d'inscription saisie est une date ; sinon la date de travail des inscriptions « WINS » (PROC_CINS.cs:57-64, UpdateDatesInscription) ;
///   - le RENOUVELLEMENT : seule une inscription du Trésor (T) en renouvelle une autre, prise dans la grille des inscriptions à renouveler
///     (OPEG_DEBITEUR._RefreshRenouvellement, OPEG_DEBITEUR.cs:400-411 ; Inscription.GetInscriptionsDuTresorARenouveler, Inscription.cs:1365-1386) :
///     l'inscription désignée existe, est du Trésor, est prise contre le débiteur (DEBITEUR_END), n'est pas radiée (RADIATION_TOTALE), est
///     renouvelable et n'est pas périmée à la date de la nouvelle -- chaque cas en rouge sur « N° de l'inscription renouvelée ». Mesuré dans
///     RIG_DEV le 03/12/2026 : les 4 renouvellements CINS depuis 2025 (et les 10 depuis 2024) sont T sur T ; les autres types se renouvellent
///     par PROC_REN (135 depuis 2025), un autre écran ;
///   - le créancier, pour VALIDER : son nom (« Créancier » obligatoire de l'OPEG_CREANCIER) ; son adresse quand le paramètre
///     IsObliCreancierAdresse du type l'exige ; une adresse saisie a son code postal et sa ville. Une réclamation ou un refus ne contrôle pas
///     l'étape de l'inscription (Etape.DoDoitEtreTraitee faux pour Reclamee et Refusee, RigAutomate\Etape.Moteur.cs:665-671 ; ni ETP_INSCRIPTION
///     ni OPEGS_CREANCIER ne le redéfinissent) : elle se fait sans créancier ;
///   - la créance : le montant obligatoire quand le paramètre IsObliCreEndMontant du type l'exige (à défaut la colonne
///     R_TYPEINSCRI_MONTANT_OBLIGATOIRE) ; un montant saisi est un nombre positif ; la date d'expiration saisie est une date ;
///   - la facturation (FacturationV2.PreparerAsync, lot 3, sans dossier RCS) : le client à facturer, ses articles tarifés, l'encaissement.
///
/// CE QUI S'ÉCRIT (Inscription.Sauve, Inscription.cs:1700-1890, dans cet ordre) :
///   - la CRÉANCE, sur la ligne de l'inscription : liquide et évaluée, la monnaie (EUR, XPF à Papeete : Inscription.DeviseParDefaut,
///     Inscription.cs:1202-1205), le montant total, la date d'expiration, les cases à faux (valeurs de RIG_DEV pour une saisie simple) ;
///   - l'INSCRIPTION (rcs.Surete) : le numéro d'inscription de la série du type (TypeNumeroMetier) et
///     le numéro de registre de la série « EAR » de l'année de l'inscription (Numerotation.Generer, Inscription.cs:1727-1732 -- num.Attribuer
///     dans la transaction), le type, la date d'inscription, la date d'effet (la même), la date de péremption (+ NbAnneeDeValidite ans et
///     NbMoisDeValidite mois ; aucune si les deux sont nuls), la date de diffusion (+ NbMoisAvantDiffusion mois et NbJoursAvantDiffusion
///     jours), renouvelable (IsRenouvelable), sans les états de saisie et de transmission de RIG v2 (OPE_TYPE_INSCRIPTION.cs:51-58), que la V3 ne garde pas,
///     date de mise à jour du jour (Inscription.cs:1735), l'inscription renouvelée ;
///   - le RENOUVELLEMENT (Inscription.RenouvelerInscription, Inscription.cs:1392-1418, enregistré après la nouvelle par OPEG_INSCRIPTION.cs:
///     249-268) : la mention en marge « REN2 » de la nouvelle (« Cette inscription renouvelle celle prise le jj/mm/aaaa sous le numéro N »),
///     l'ancienne non renouvelable et mise à jour du jour, sa RADIATION_TOTALE (la date, son propre numéro de registre, sans texte ni
///     formalité : RadiationTotale.CreateRadiationTotale, Inscription.cs:1056-1059, :1774-1779) et sa mention « REN1 » (« Cette inscription
///     est renouvelée par celle prise le ... sous le numéro ... ») ; chaque mention a son numéro de registre EAR, sans formalité
///     (MentionRenouvellementAsync). Les dates : celle de l'inscription, qui est la date de travail du traitement dans RIG v2
///     (UpdateDatesInscription(Processus.DateTravail), OPE_TYPE_INSCRIPTION.cs:52). Comparé à D2501401439 de RIG_DEV (2025T000001 renouvelle
///     2024T000016) : mêmes lignes et mêmes valeurs ; RIG v2 y saute un numéro EAR entre l'inscription et ses mentions (25e0000284, puis
///     286 et 287), comme pour toute inscription du Trésor (25e0000292, 294...) -- la V3 ne le saute pas ;
///   - le CRÉANCIER (CREANCIER, Inscription.cs:1740-1756) : ordre 1, non subrogé, sans résolution, civilité PM, nom, forme juridique, SIREN,
///     ville du RCS, son adresse (ADRESSE_BASE, fiche rcs.Adresse) et son DOMICILE ÉLU (DOMICILE_ELU : le texte saisi, l'adresse du créancier) ;
///   - le BIEN CONCERNÉ (BIEN_CONCERNE, Inscription.cs:1759-1771) : ordre 1, sa désignation ;
///   - le DÉBITEUR (DEBITEUR_END, Inscription.cs:1792-1827) : le répertorié (l'entreprise du dossier), son adresse, ordre 1, civilité,
///     forme juridique, dénomination ou patronyme et prénoms, SIREN ;
///   - la FORMALITÉ (FORMALITE_ENDETTEMENT, Inscription.cs:1885-1890) : l'inscription, la date, le numéro de registre ;
///   - la DEMANDE CINS validée (PROC_CINS.DoSauveAfterEtape, PROC_CINS.cs:205-213) : l'inscription, la formalité, le numéro indicatif (le
///     numéro d'inscription), le nom (Inscription.NomDemandeValidee : « débiteurs (INS_xx) »), les numéros (le registre), la date de
///     validation ; son affaire, son arrivée, sa catégorie et sa ligne du rapport général (CreationV2.CreerDemandeAsync, EnregistrerDemandeAsync) ;
///   - la FACTURE (FacturationV2.EcrireAsync, lot 3) des articles de PROC_CINS.DoGetArticles (PROC_CINS.cs:409-580) : l'article du type
///     (commentaire « | : débiteurs », PROC_CINS.cs:444-446) et les frais postaux d'envoi des documents (801 pour C et L, 802 sinon,
///     PROC_CINS.cs:539-557) quand le paramètre FacturerFraisPostaux du type le veut (FT 14804, PROC_CINS.cs:118-119) ou que l'agent coche
///     la case. L'ARTICLE DU TYPE (lot 52) : RIG v2 le calcule dans la table commune RIG_PARAMETRE (INSCRIPTION_CODE_ARTICLE et INSCRIPTION_BORNE_PALIER,
///     Inscription.parametre.cs:583-588, 1456-1562 ; Inscription.GetCodeArticle, Inscription.cs:1220-1252), et la V3 aussi (ArticleDuTypeAsync,
///     ArticlesInscriptionV2) : formalité C, REN pour un renouvellement (mesuré dans RIG_DEV le 04/12/2026 : PNPTRS, « Subrogation d'une inscription de
///     trésor », sur D2401801021 -- la colonne R_TYPEINSCRI_ARTICLE_REN_SANS_PALIER, 16-PNPTRE, est l'« ancien traitement » commenté, PROC_CINS.cs:872-873),
///     MM pour un warrant agricole par transfert ; pour G et NP, le meuble de l'unique bien. Sans article, le motif de RIG v2 est en rouge sur
///     « Facturation › Articles », que l'agent saisit. Les colonnes R_TYPEINSCRI_ARTICLE_INS_* ne sont plus lues (le lot 13 les prenait, à des bornes
///     écrites en dur) ;
///     Les inscriptions saisies SEULES sont facturées à tous les types (RIG_DEV, CINS validées sans demande mère depuis 2024 :
///     T 4 sur 4, L 266 sur 268, C 493 sur 508) ; une ligne de saisie en masse ne l'est jamais, sa demande mère porte la facture (T 0 sur 36,
///     C 0 sur 396) -- la V3, qui joue chaque ligne d'un lot seule, les tarife sur la demande mère, et la dernière ligne du lot écrit la facture unique.
///   - les ÉDITIONS (PROC_CINS.DoGenererLesDemandesEditions, PROC_CINS.cs:325-350 ; PROC_INSCRIPTION_GENERIQUE._CreateDemandeEdition,
///     :538-557, DoGenererEditions :560-624) mises dans la file des éditions (EditionsRcsV2, lot 4), au client facturé (_AddDestinataire,
///     :526-536 : désignation, bloc et courriel, SANS INFO_DESTINATAIRE), immédiates, dans l'ordre du tableau des éditions : la lettre
///     d'envoi (LETTRE_ENVOI_ENDETTE), le récépissé (LOT2_RECEPISSE_INS), la facture (LOT2_FACTURE, sans source) et, si le greffe les imprime
///     (réglage INS_IMPRIMER_BORDEREAU_NUM), le bordereau de numérisation (LOT1_BORDACTE_1_IMP, document interne de type ENTITE) ; une case
///     « Sans … » de l'étape « Éditions » retire chacune. Source INSCRIPTION d'identifiant « -1 » et libellé « Inscriptions » : RIG v2 génère
///     ses éditions avant d'enregistrer l'inscription (son id et son numéro sont encore vides, :544-548) -- mesuré dans RIG_DEV le 03/12/2026,
///     1 809 inscriptions validées depuis 2025 portent ces quatre éditions, toutes en source « -1 », « Inscriptions » (demande de référence
///     D2608200613).
///
/// LA RÉCLAMATION ET LE REFUS (etpReclamRefus, TypeMotifIns : PROC_CINS.cs:74-75 ; ReclamationRefusV2.cs, lot 5) : « Décision » Réclamer
/// ou Refuser, le motif des motifs du greffe ouverts aux inscriptions (R_CODEMOTIF_INS, ULT_COMBO_CODE_MOTIF.cs:21). Le débiteur et le type
/// suffisent (le nom de la demande) ; RIG v2 n'enregistre pas l'inscription (DMND_ID_INSCR vide). Ce qui s'écrit, mesuré dans RIG_DEV
/// (refus D2607200492, D2605800563 ; réclamations D2608200652, D2609900004) :
///   - la DEMANDE CINS réclamée (N) ou refusée (O), plus en cours, nommée « Inscription de type X (INS_xx) en date du jj/mm/aaaa à l'encontre
///     de <débiteur> <SIREN> » (Inscription.NomDemande, Inscription.cs:65-69, et PROC_CINS.DoSauveAfterEtape, :197-203), son numéro
///     indicatif le SIREN, sa date de validation ; RIG v2 ajoute le suffixe à chaque décision (D2528600659 le porte deux fois), la V3 une fois ;
///   - l'ÉVÉNEMENT ATTENDU « EIMQPIE » (TypeEvenementDefault, PROC_INSCRIPTION_GENERIQUE.cs:365-368), son détail et le motif
///     (ReclamationRefusV2.EcrireAsync) ; un refus a aussi son événement « RETOURNER » (ReclamationRefusV2.RetournerAsync) ;
///   - un REFUS est facturé (77 refus sur 77 dans RIG_DEV) : en recommandé (la case « Envoi en recommandé », chkLRAR d'OPE_MOTIF_EVT),
///     l'article 24-PNRET « |N°  : débiteurs » (DoGetArticlesRefus, PROC_INSCRIPTION_GENERIQUE.cs:829-853), sinon les frais que l'agent
///     saisit ; date de référence : la date de travail (:857-863). Une RÉCLAMATION n'est pas facturée (aucune facture dans RIG_DEV) ;
///   - les éditions : la lettre de réclamation (LOT2_RECLAM_INS) ou de refus (LOT2_REFUS_INS), et pour un refus l'imprimé recommandé
///     (LRAR_RCS, source la demande, libellé la désignation du destinataire) et sa LETTRE_RECOMMANDEE (DoGenererLettreRecommandee,
///     :681-726 : du jour, avec accusé de réception, taux R1, références : le numéro d'inscription -- vide --, l'agent ou ses initiales
///     (réglage INITIALES_LRAR_INSCRIPTIONS ou nom de plus de 15 caractères), la demande), puis la facture (LOT2_FACTURE).
/// LA RÉPONSE À UNE RÉCLAMATION : la « Date de réception » saisie reprend la demande CINS en réclamation du débiteur (son numéro indicatif
/// est le SIREN) -- validée (l'inscription enregistrée sur ELLE, la date posée sur son dernier détail, ses motifs survenus :
/// ReclamationRefusV2.ReceptionAsync, comme ETP_RECLAM_REFUS.cs:290-303), ou réclamée ou refusée de nouveau (D2606300533 : N, N, O).
/// TRACE : famille « dossier », « a cree », l'inscription et sa demande (« a modifie » pour une demande reprise) ; une ligne par édition.
///
/// LE DÉBITEUR HORS RCS, LA COMMANDE D'ÉTAT ET LE SECOND CRÉANCIER (lot 28, 05/12/2026) : un débiteur sans dossier est une entreprise du
/// répertoire écrite avec l'inscription (rcs.Identite sans DossierRcs, DebiteurEnd.cs:440-456) ; « Commander un certificat d'endettement »
/// écrit une COMMANDE_ETAT_ENDETTEMENT EN ATTENTE (état 1, origine ENTREPRISE, Kbis, non-faillite, types, facture, inscription) et la
/// pseudo-variable DATE_CERTIFICAT (PROC_CINS.cs:288-326, OPEG_DEBITEUR.cs:672-680) ; un second créancier est une ligne CREANCIER d'ordre 2 (lot 38 : la
/// liste des créanciers suivants, ci-dessous).
/// Sa lecture au banc : Jeux/PROC_CINS.gestes blocs 16 à 21 (refus), Jeux/Apres/PROC_CINS.gestes blocs 1 à 3 (écritures et contrôles en base).
/// LE LOT (saisie par lot, lot 28, 05/12/2026, repris au lot 52 le 12/12/2026 ; PROC_CINSM.cs:382-438 et :489-681) : la 1re ligne écrite crée la DEMANDE
/// MÈRE (CINSM, validée, « Inscriptions en masse du <date de travail> », PROC_EN_MASSE.SetNomDemande, PROC_EN_MASSE.cs:166-177) ; chaque ligne est une
/// demande CINS rattachée à elle (DMND_ID_DMND_MERE, EditionsV2.LierAsync), et ses frais sont TARIFÉS sur la mère, sans numéro de facture
/// (FacturationV2.TarifierAsync). La DERNIÈRE ligne du lot (GesteEcran.FinDuLot : l'écran ne retient plus aucune ligne en rouge, et toutes celles de
/// l'envoi avant elle sont écrites) écrit la facture unique de la mère (EcritureFactures.FacturerDemandeAsync), ses articles REGROUPÉS comme RIG v2
/// (_GetArticlesInscription, PROC_CINSM.cs:520-605 : l'article du type une fois, sa quantité et « |N° <inscription> : <débiteurs> » de chaque
/// inscription -- RIG_DEV 26-018510, mère D2607900743 : 26-PNIG3 x 3 et sa composition 26-95C x 3 --, le 16-98 et la demande de provision 801 de
/// même ; RegrouperArticlesDuLotAsync). Une ligne rouge corrigée puis revalidée garde l'identifiant du lot (l'écran le tient, SaisieParLot.tsx) :
/// elle rejoint la même mère et la même facture. Gardes : un seul client par lot (un autre est refusé au champ), un seul envoi 801 ou 802
/// (_DoGetArticles, FT 13429), pas d'encaissement par ligne, une ligne après la facture refusée. Les éditions (PROC_CINSM.DoGenererLesDemandesEditions,
/// :489-518 ; RIG_DEV, mère D2607900743) : la lettre d'envoi « lettre d'envoi des endettements » sur la mère (1re ligne ; source : la 1re inscription,
/// « Inscriptions »), le bordereau de numérisation et le récépissé de chaque inscription sur SA demande (source : l'inscription et son numéro), la
/// facture du lot sur la mère (dernière ligne) ; la mère porte les numéros de ses inscriptions suivis d'une virgule (DMND_LES_NUMEROS, :382-388).
/// Banc : tests/EcransGeneresBaseCheck/Program.cs, section 3h (une ligne refusée puis corrigée dans le même lot ; gardes réinjectées : rouge).
/// LOT 39 (plan-0b5d53ce, 09/12/2026) :
///   - LES ÉDITIONS SUR DEMANDE (OPEG_EDITIONS ; PROC_INSCRIPTION_GENERIQUE.DoGenererEditions, :891-952), cases de l'étape « Éditions » : « Certificat INPI »
///     (LOT2_CINPI_2_IMP), « Certificat de dépôt annexé au bordereau » (LOT2_CDEPACT_1_IMP et l'article 16-98 s'il n'est pas dans le titre ; un gage, sur un
///     premier bien de catégorie 9 ou 12, FT 15084, PROC_CINS.cs:910-950), « Demande de provision » (LOT2_ARECLAE_4_IMP et le 801 « Demande de provision
///     |N° », :951-965), « Réquisition de mention en marge » (LOT2_REQMMA_1_IMP) ; d'office, et retirés par « Sans … » : le certificat de mention en marge
///     quand la mention est complète (LOT2_CMMA_1_IMP puis LOT2_ARECLAE_4_IMP, OPEG_EDITIONS.cs:119-131) et le certificat de transfert d'un warrant « par
///     transfert » (LOT2_CERTI_TRANSF_WA, au tribunal du greffe : NOM_TGI, ADRESSE_TGI, FT 17809, OPEG_EDITIONS.cs:80-89). Dans l'ordre de RIG v2 ; à la
///     validation seule (en rouge sinon) ; provision et certificat de mention ensemble refusés (la clé LOT2_ARECLAE_4_IMP en double arrête RIG v2) ;
///   - LE CHOIX DES ÉDITIONS GARDÉ DANS LA DEMANDE (DMND_TEXTE_PARAMETRE, SauveEditionsInscription, PROC_INSCRIPTION_GENERIQUE.cs:844-857, à toute
///     décision) : EditionsInscription sérialisé comme RIG v2 (TexteParametre ; forme de D2632300111 de la copie de RIG_DEV) ;
///   - LA FACTURE DES COMMANDES D'ÉTAT (CommandeEtatEndettement.GenererLesArticlesCommandeEtatEndettement, :317-447, ajoutée par PROC_CINS.DoGetArticles,
///     :1025-1037) : Kbis (KBIS et 213, KEIRL et 256, KAC et 223), certificat de non-faillite (26-REQUI, 26-1, 26-2), un article par type de l'état
///     (REQUI_INS_<type>), 21-99, l'envoi 802 ; puis un seul 801 et un seul 802 (FT 13429) ;
///   - LE NANTISSEMENT JUDICIAIRE : la case « Nantissement judiciaire » d'un N pose la mention NJP (texte par défaut de TYPE_MMA s'il n'est pas saisi) et la
///     péremption PROVISOIRE (NbAnneeDeValiditeProv, NbMoisDeValiditeProv : Inscription.cs:458-465), la case et la mention allant ensemble (en rouge sinon,
///     OPEG_INSCRIPTION.cs:461-494) ; un J porte la NJP d'office (FT 14844) ; la NJD se saisit (sa péremption ne change qu'aux mentions en marge, PROC_MMA) ;
///   - LES FRAIS POSTAUX AU POIDS D'UN LOT S ou T : pesés à la dernière ligne du lot, sur toutes les inscriptions du lot et sa facture (PROC_CINSM.cs:608-650).
/// L'édition de l'état d'endettement commandé : la commande s'écrit en attente comme dans RIG v2, son PDF est fait par le traitement de RIG v2
/// (CommandeEtatEndettement.cs:284) -- la V3 ne l'appelle pas (services externes du plan).
/// LE CLIENT PROPOSÉ (lot 28, 07/12/2026 ; lot 38, 09/12/2026) : sans « Client à facturer », la facture va au PREMIER CRÉANCIER, client divers de son nom
/// et de son adresse SAISIE (ETP_FACTU_INS._SetClientCreancier, ETP_FACTU_INS.cs:105-120 ; FacturationV2.ClientDiversAsync, ClientChoisi.Adresse), créé à
/// l'écriture SUR l'adresse de sa ligne CREANCIER (une seule ADRESSE_BASE) ; sans créancier nommé, au PREMIER DÉBITEUR (_SetClientDebiteur, :145-160 ; ordre
/// de _SetClientFactureSelected, :174-182) ; sans adresse, le client proposé est refusé « n'a pas d'adresse » (AddPseudoClient, ETP_FACTU_RCS.cs:54-66 ;
/// OPE_FACTU_GESTCOM.cs:980-984). L'étape de facturation est traitée aussi pour une réclamation, un refus et une attente (ETP_FACTU_INS.DoDoitEtreTraitee,
/// :197-203) : le même client y est proposé. Le compte du DÉCLARANT d'une formalité RSM passe devant (_PreparerFacturationRsm, PROC_INSCRIPTION_GENERIQUE.cs:
/// 664-700). Rien n'est écrit avant la préparation de la facture : « Vérifier » propose ses articles (avant le lot 38, l'adresse du créancier s'écrivait
/// d'abord et « Vérifier » s'arrêtait à cette écriture).
/// LES FRAIS POSTAUX AU POIDS des types S et T : pour une inscription seule, la V3 calcule l'article du poids (PROC_CINS.cs:984-1007 ; Article.cs:350-362 ;
/// correspondance à la date, ARTICLE_CORRESP). Des articles saisis par l'agent remplacent ce calcul (FacturationV2.PreparerAsync) : la V3 le dit alors dans
/// le message. Par lot, l'envoi se pèse sur toutes les inscriptions du lot et sa facture, à la dernière ligne du lot (PROC_CINSM.cs:608-650 ; lot 39).
/// Reste non repris : les biens concernés
/// autres que la désignation et les parts (types de bien, gages G et K, prix RSM du bien : OPEG_BIEN_CONCERNE.cs:40-117) restent ceux du lot 28.
/// LOT 52 (12/12/2026, refus du chef) : le COMMENTAIRE PUBLIABLE (OPE_COMMENTAIRE.cs:30-35 : la case « Publiable », ZNNT_PUBLIABLE, et le texte alors
/// obligatoire, en rouge) ; les AVERTISSEMENTS du certificat de non-faillite (dossier secondaire, hors ressort, radiation : CertificatAvertissementAsync), dits
/// sans bloquer comme RIG v2 ; le LOT fermé à sa dernière ligne, ses articles regroupés (ci-dessus, « LE LOT »).
/// REPRISE OPUS (lot 52 du plan-0b5d53ce, 12/12/2026 ; relecture contre RIG v2 du travail des lots 13 et 28) :
///   - L'ARTICLE DU TYPE se calcule dans RIG_PARAMETRE (Inscription.GetCodeArticle, Inscription.cs:1220-1252 ; ArticlesInscriptionV2, lot 39), formalité C, REN pour un
///     renouvellement, MM pour un warrant agricole par transfert (FT 17222, PROC_CINS.cs:884-892), meuble de l'unique bien pour G et NP -- et non plus dans les colonnes
///     R_TYPEINSCRI_ARTICLE_INS_* de TYPE_INSCRIPTION, l'« ancien traitement » commenté par RIG v2 (PROC_CINS.cs:872-873) ; sans article, le motif de RIG v2 au champ ;
///   - le nom de la demande et le commentaire de l'article portent TOUS les débiteurs (DesignationDebiteursSansCivilite, Inscription.cs:585-591) ; une ligne de lot,
///     « |N° <inscription> : <débiteurs sur 20> » (PROC_CINSM.cs:537-538) ;
///   - chaque créancier, du premier au dernier, a l'adresse obligatoire que le greffe exige (OPE_CREANCIER.cs:333-334) ; la ville du RCS est un greffe de la liste
///     (ULT_COMBO_CODE_GREFFE, CODE_GREFFE utilisables en saisie), contrôlé ;
///   - l'ACTEUR AVISÉ (OPEGS_ACTEUR_INSCRIPTION, ACTEUR_INSCRIPTION) : LireActeurAsync ;
///   - la RÉPONSE À INFOGREFFE d'une formalité RSM (DEMAT_MAJFO et DEMAT_RSM_LOG, PROC_INSCRIPTION_GENERIQUE.cs:531-600) : à la validation, et sa réclamation, sa mise en
///     attente ou son refus, désormais acceptés (PorterDecisionRsmAsync) ;
///   - la réclamation, l'attente et le refus d'un DÉBITEUR HORS RCS, que le lot 28 refusait.
/// LOT 38 (plan-0b5d53ce, 09/12/2026) -- répétition de sections par une liste de lignes saisies (TypeChamp.ListeEditable, socle du lot 21) :
///   - les CRÉANCIERS d'ordre 2 et suivants (« Autres créanciers », OPEGS_CREANCIER) : chacun sa ligne CREANCIER (CREND_NUM_ORDRE 2, 3..., Inscription.cs:
///     1754-1768), son adresse (ADRESSE_BASE) et son domicile élu (DOMICILE_ELU), comme le premier ; contrôlés ligne par ligne (le nom, l'adresse avec son
///     code postal et sa ville, un SIREN de 9 chiffres, les longueurs de CREANCIER) ;
///   - les DÉBITEURS d'ordre 2 et suivants (« Autres débiteurs », OPEGS_DEBITEUR) : chacun un dossier RCS, sa ligne DEBITEUR_END (DBEND_NUM_ORDRE 2, 3...,
///     Inscription.cs:1803-1838) et, comme son OPEG_DEBITEUR, SA COMMANDE D'ÉTAT (COMMANDE_ETAT_ENDETTEMENT par débiteur commandé, PROC_CINS.cs:293-311 ;
///     DATE_CERTIFICAT une fois) ; un débiteur déjà nommé ou un certificat de non-faillite bloqué est en rouge sur sa ligne ;
///   - les ACTES SUIVANTS d'un type à plusieurs actes (EtatActeEnd 3 ou 4, Inscription.parametre.cs:525-535), contrôlés comme le premier (LireActeAsync) ;
///     un type à un acte les refuse ;
///   - les PARTS NANTIES d'un gage (G) ou d'un nantissement de parts (NP) (OPE_PARTS_NANTIES, OPEG_BIEN_CONCERNE.cs:95 et :166-170) : un BIEN_CONCERNE de
///     catégorie 12, « Parts sociales de la <forme abrégée> <dénomination> » (:208-226), et sa ligne PARTS_NANTIES (BienConcerne.Sauve, :58-65), le registre
///     donnant la dénomination, la forme, l'adresse et le code greffe de sa commune (OPE_PARTS_NANTIES.cs:116-161, AdresseBase.cs:821-828) ; un NP n'a que
///     des parts (désignation libre refusée, parts exigées quand EtatBienCon l'est) et chacun de ses débiteurs reçoit la société ÉMETTRICE (FT 17851,
///     Inscription.cs:1815-1833 ; EMETTRICE puis DBEND_ID_EMTTR, DebiteurEnd.cs:453-456) ;
///   - l'ACTE PROJETÉ DU FLUX RSM : « Demande reçue par le flux RSM » reprend la demande CINS que le flux d'Infogreffe a posée (DEMAT_RSM.DMTRSM_ID_DMND) au
///     lieu d'en créer une, projette un acte de chaque pièce d'acte (DematRsm.CreateActesEndettement, DematRsm.cs:414-448 ; lien ACEND_ID_DMCOPJ), refuse la
///     validation d'actes reçus sur un type sans acte (PROC_CINS.cs:342-363), passe la démat en attente d'archivage (« 1 », PROC_CINS.cs:264-272) et propose
///     le compte du déclarant (LireDemandeRsmAsync) ;
///   - le CRÉANCIER PROPOSÉ EN CLIENT, sans rien écrire avant la facture (ci-dessus, « LE CLIENT PROPOSÉ »).
///   Banc : Jeux/PROC_CINS.gestes, blocs « Lot 38 (R1) » à « (R9) » et « (V1) » (refus et « Vérifier », rien d'écrit) ; Jeux/Apres/PROC_CINS.gestes, blocs
///   « Lot 38 (A) » à « (D) » (écritures relues dans les tables v2 : un gage à 3 créanciers, 2 débiteurs, des parts nanties et 3 actes ; un NP et son
///   émettrice ; la formalité RSM ; une réclamation au créancier proposé). Les valeurs de banc dites « de RIG_DEV » sont lues dans sa COPIE de dev.
/// FAIT au lot 28 : la MISE EN ATTENTE (état W, lettre LOT2_ATTENTE_INS, sans facture), le WARRANT (table WARRANT), la MENTION MARGINALE et le COMMENTAIRE
/// saisis avec l'inscription (MENTION_MARGINALE et sa FORMALITE_ENDETTEMENT au numéro EAR, ZONE_NOTE ; OPEGS_MENTION_MARGINALE.cs:150-168), l'ACTE
/// D'ENDETTEMENT unique (ACTE_ENDETTEMENT, OPE_ACTE_ENDETTEMENT.cs : code, compatibilité au type, date, auteur), le DEUXIÈME DÉBITEUR (dossier RCS, ordre 2,
/// à la validation), le client proposé, le poids d'une inscription seule et le certificat de non-faillite bloqué (PC en cours, X2 plus récent,
/// mention PC diffusable, hors RCS : CertificatBloqueAsync, CommandeEtatEndettement.BlocageCNF ; le refus va au champ « Certificat de non-faillite »).
/// NON PROUVÉ AU BANC : le motif « PC en cours » (choix de l'utilisateur, 07/12/2026) -- une PC de banc changerait PROC_MPC.attendu, qui liste
/// toutes les PC ; les autres motifs sont prouvés (tests/EcransGeneresBaseCheck/Jeux/PROC_CINS.gestes).
/// </summary>
internal sealed partial class EcrivainInscriptionsEndettement : IEcrivainEcran
{
    public string Procedure => "PROC_CINS";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>Les étapes et champs du descripteur (Pont/EcransGeneres/Inscriptions.cs), au mot près.</summary>
    internal const string Debiteur = "Débiteur", Inscription = "Inscription", Creancier = "Créancier", Creance = "Créance", Bien = "Bien concerné";
    internal const string ChampGestion = "Numéro de gestion", ChampSiren = "SIREN", ChampType = "Type d'inscription", ChampDate = "Date d'inscription",
                          ChampRenouvelee = "N° de l'inscription renouvelée", ChampNom = "Nom du créancier", ChampForme = "Forme juridique",
                          ChampSirenCreancier = "SIREN du créancier", ChampVilleRcs = "Ville du RCS", ChampAdresse = "Adresse du créancier",
                          ChampCodePostal = "Code postal", ChampVille = "Ville", ChampDomicile = "Domicile élu", ChampMontant = "Montant total",
                          ChampMonnaie = "Monnaie", ChampExpiration = "Date d'expiration", ChampBien = "Désignation du bien",
                          ChampFraisPostaux = "Facturer les frais postaux";

    /// <summary>Le débiteur HORS RCS (sans dossier) : la case, sa dénomination, sa forme et son adresse (RIG v2 : un débiteur non répertorié,
    /// DebiteurEnd.cs:440-456 ; son entreprise du répertoire, sans dossier RCS).</summary>
    internal const string ChampHorsRcs = "Débiteur hors RCS", ChampDenominationDebiteur = "Dénomination du débiteur",
                          ChampFormeDebiteur = "Forme juridique du débiteur", ChampAdresseDebiteur = "Adresse du débiteur",
                          ChampCodePostalDebiteur = "Code postal du débiteur", ChampVilleDebiteur = "Ville du débiteur";

    /// <summary>Les champs qui ne servent qu'à un débiteur hors RCS : saisis sans la case, ils sont refusés (en rouge), pas ignorés.</summary>
    internal static readonly string[] ChampsDebiteurHorsRcs =
        [ChampDenominationDebiteur, ChampFormeDebiteur, ChampAdresseDebiteur, ChampCodePostalDebiteur, ChampVilleDebiteur, ChampCiviliteDebiteur, ChampPrenomsDebiteur, ChampNaissanceDebiteur, ChampLieuNaissanceDebiteur];

    // fix-ok: extension (lot 38 du plan-0b5d53ce, 09/12/2026) -- cause mesurée : le lot 28 n'écrivait qu'un 2e débiteur et un 2e créancier (sections fixes) ;
    // RIG v2 répète OPEG_DEBITEUR et OPEG_CREANCIER sans limite (OPEGS_DEBITEUR, OPEGS_CREANCIER ; Inscription.Sauve, Inscription.cs:1754-1768 et :1813-1838).
    // L'écran les répète par une liste de lignes saisies (TypeChamp.ListeEditable, socle du lot 21) : une ligne par débiteur ou créancier d'ordre 2 et suivants.
    /// <summary>Les DÉBITEURS d'ordre 2 et suivants (RIG v2 : OPEGS_DEBITEUR, une OPEG_DEBITEUR par débiteur, PROC_CINS.cs:293-311) : une ligne par
    /// dossier RCS (son numéro de gestion ou son SIREN) et, comme l'OPEG_DEBITEUR de chacun, sa commande d'état (OPEG_DEBITEUR.cs:672-680).</summary>
    internal const string SectionAutresDebiteurs = "Autres débiteurs", ChampAutresDebiteurs = "Débiteurs d'ordre 2 et suivants";
    internal const string ColGestion = "Numéro de gestion", ColSiren = "SIREN", ColCommander = "Commander l'état", ColKbis = "Joindre un Kbis",
                          ColCertificat = "Certificat de non-faillite", ColTypesEtat = "Types de l'état";
    internal static readonly string[] ColonnesDebiteurs =
        [ColGestion, ColSiren, ColNom, ColCivilite, ColPrenoms, ColNaissance, ColLieuNaissance, ColForme, ColAdresse, ColCodePostal, ColVille, ChampMatricule, ColCommander, ColKbis, ColCertificat, ColTypesEtat];

    /// <summary>Les CRÉANCIERS d'ordre 2 et suivants (RIG v2 : OPEGS_CREANCIER, une OPEG_CREANCIER par créancier ; Inscription.cs:1754-1768) : chacun
    /// son nom, sa forme, son SIREN, la ville de son RCS, son adresse (ADRESSE_BASE) et son domicile élu (DOMICILE_ELU), comme le premier.</summary>
    internal const string SectionAutresCreanciers = "Autres créanciers", ChampAutresCreanciers = "Créanciers d'ordre 2 et suivants";
    internal const string ColNom = "Nom", ColForme = "Forme juridique", ColVilleRcs = "Ville du RCS", ColAdresse = "Adresse", ColCodePostal = "Code postal",
                          ColVille = "Ville", ColDomicile = "Domicile élu";
    internal static readonly string[] ColonnesCreanciers =
        [ColNom, ColCivilite, ColPrenoms, ColNomUsage, ColForme, ColSiren, ColVilleRcs, ColAdresse, ColCodePostal, ColVille, ColDomicile, ColAdresseDomicile, ColCodePostalDomicile, ColVilleDomicile, ChampRepertoire];

    /// <summary>Les PARTS NANTIES (RIG v2 : OPE_PARTS_NANTIES dans l'OPEG_BIEN_CONCERNE, visible pour un gage G ou un nantissement de parts NP de
    /// catégorie de bien 12, OPEG_BIEN_CONCERNE.cs:95 et :166-170) : une ligne par société dont les parts sont nanties -- un BIEN_CONCERNE de
    /// catégorie 12 et sa ligne PARTS_NANTIES (Parts_Nanties.Create_Parts_Nanties, Parts_Nanties.cs:83-104 ; BienConcerne.Sauve, BienConcerne.cs:58-65).</summary>
    internal const string SectionParts = "Parts nanties", ChampParts = "Sociétés dont les parts sont nanties";
    internal const string ColDenomination = "Dénomination", ColCodeGreffe = "Code greffe", ColNombreParts = "Nombre de parts", ColValeurNominale = "Valeur nominale",
                          ColMonnaie = "Monnaie", ColNumerosParts = "Numéros des parts", ColCreancierAgree = "Créancier agréé";
    internal static readonly string[] ColonnesParts =
        [ColSiren, ColDenomination, ColForme, ColCodeGreffe, ColNombreParts, ColValeurNominale, ColMonnaie, ColNumerosParts, ColCreancierAgree];

    /// <summary>La catégorie de bien des parts sociales (BNCNC_TYPE_CATEGORIE_BIEN « 12 », OPEG_BIEN_CONCERNE.cs:166-170 et :194-204).</summary>
    internal const string CategoriePartsSociales = "12";

    /// <summary>Les types dont le bien peut porter des parts nanties (OPEG_BIEN_CONCERNE.cs:65 et :95 : G ou NP) ; NP n'a que des parts (catégorie 12 imposée).</summary>
    internal const string TypeGage = "G", TypeNantissementParts = "NP";

    /// <summary>La demande CINS posée par le flux RSM d'Infogreffe (DEMAT_RSM.DMTRSM_ID_DMND, DematRsm.cs:51-63) que l'agent valide : ses actes sont
    /// projetés de ses pièces (PROC_CINS._DeduireActesRsmDesPieces, PROC_CINS.cs:441-520 ; DematRsm.CreateActesEndettement, DematRsm.cs:414-448).</summary>
    internal const string ChampDemandeRsm = "Demande reçue par le flux RSM";

    /// <summary>DematRsm.CATEG_PJ_ACTE (DematRsm.cs:34) : la catégorie de TYPE_PJ_CREFO des pièces qui donnent un acte ; IND, la nature « indéterminé »
    /// qui échappe au contrôle de compatibilité (DematRsm.cs:39, :470-476) ; FORMALITE_INS_RSM, la formalité qui crée une inscription (DematRsm.cs:357-359).</summary>
    internal const string CategoriePieceActe = "2-ACTE", ActeIndetermine = "IND", FormaliteInscriptionRsm = "FORMALITE_INS_RSM";

    /// <summary>La commande d'état d'endettement (RIG v2 : OPEG_DEBITEUR.cs:672-680, InfosCommande) : la case, le Kbis, le certificat de
    /// non-faillite et les types d'inscriptions que l'état porte.</summary>
    internal const string SectionCommande = "Commande d'état", ChampCommande = "Commander un certificat d'endettement", ChampKbis = "Joindre un Kbis",
                          ChampCertificat = "Certificat de non-faillite", ChampTypesEtat = "Types d'inscriptions de l'état";

    /// <summary>CMDEND_ETAT_TRAITEMENT « en attente » (CommandeEtatEndettement.cs:15-16, eEtatTraitement.EnAttente = 1) : le traitement de RIG v2
    /// prend ces commandes (CommandeEtatEndettement.cs:284).</summary>
    internal const string EtatEnAttente = "1";

    /// <summary>Le code processus de la demande et des factures (DMND_CODE_PROSS).</summary>
    internal const string CodeProcessus = "CINS";

    /// <summary>Le code de la DEMANDE MÈRE d'une saisie en masse (PROC_CINSM, FORM_CINSM du code RIG v2 ; non comparé à RIG_DEV).</summary>
    internal const string CodeDemandeMere = "CINSM";

    /// <summary>Le commentaire du 801 d'une demande de provision (PROC_CINS.cs:956-965 : « Demande de provision |N° ») ; dans un lot, suivi du numéro de
    /// l'inscription et regroupé sur la facture du lot (« Demande de provision |N° A|N° B », PROC_CINSM.cs:589-597).</summary>
    internal const string PrefixeProvision = "Demande de provision ", CommentaireProvision = PrefixeProvision + "|N° ";

    /// <summary>Le commentaire de l'article des frais postaux de l'envoi des documents (PROC_CINS.cs:1007, PROC_CINSM.cs:648).</summary>
    internal const string EnvoiDocuments = "Envoi des documents";

    /// <summary>Le nom de l'écran : le journal des gestes le porte, et la demande mère d'un lot se retrouve par lui (LotEnCoursAsync-like).</summary>
    internal const string NomEcran = "Saisir une inscription";

    /// <summary>Le début du refus d'une inscription sans article réglé ; EcrivainRenouvellementTresor y nomme le renouvellement.</summary>
    internal const string SansArticle = "Aucun article n'est réglé pour ce type d'inscription";

    // L'acte d'endettement (lot 28 du plan-0b5d53ce, 07/12/2026 ; OPE_ACTE_ENDETTEMENT.cs ; paramètre EtatActeEnd du type, Inscription.parametre.cs:523-532) :
    // visible pour un type dont EtatActeEnd vaut 1 à 4 (0 : masqué), obligatoire pour 1 et 3 ; 3 et 4 admettent PLUSIEURS actes (eTypeAffichage
    // VisibleObligatoireCardinaliteMultiple et VisibleNonObligatoireCardinaliteMultiple, Inscription.parametre.cs:525-535) : les « Actes suivants » (lot 38).
    internal const string Acte = "Acte d'endettement", ChampCodeActe = "Code de l'acte", ChampDateActe = "Date de l'acte", ChampAuteur = "Auteur de l'acte",
                          ChampLocalisation = "Localisation de l'auteur", ChampDateEnregistrement = "Date d'enregistrement", ChampLieuEnregistrement = "Lieu d'enregistrement",
                          ChampReponseImpaye = "Réponse à l'impayé", ChampDuree = "Durée de validité de l'acte", ChampAutresActes = "Actes suivants";
    /// <summary>Un acte, saisi ou projeté d'une pièce RSM (<paramref name="IdPiece"/> : ACEND_ID_DMCOPJ, ActeEndettement.cs:46-54).</summary>
    internal sealed record ActeSaisi(string Code, DateTime? DateActe, string? Auteur, string? Localisation, DateTime? DateEnregistrement,
                                    string? LieuEnregistrement, string? ReponseImpaye, string? Duree, string? Designation, int? IdPiece = null);
    /// <summary>Les colonnes des « Actes suivants », dans l'ordre : le champ de l'acte unique que chacune reprend (mêmes contrôles, LireActeAsync).</summary>
    internal static readonly (string Champ, string Colonne)[] ColonnesActes =
    [
        (ChampCodeActe, "Code"), (ChampDateActe, "Date"), (ChampAuteur, "Auteur"), (ChampLocalisation, "Localisation"),
        (ChampDateEnregistrement, "Date d'enregistrement"), (ChampLieuEnregistrement, "Lieu d'enregistrement"), (ChampReponseImpaye, "Réponse à l'impayé"),
        (ChampDuree, "Durée"),
    ];

    // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : OPE_WARRANT.cs (13 colonnes WARRAN_* de RigBaseGreffe/GREFFE/WARRANT.cs) et
    // OPEG_INSCRIPTION.cs:396 (visibilité par EtatWarrant) ; la V3 n'avait pas l'étape. Le warrant : section « Warrant » du descripteur.
    internal const string SectionWarrant = "Warrant", ChampQualiteDebiteur = "Qualité du débiteur", ChampAvisProprietaire = "Propriétaire avisé",
                          ChampDateLrarAvis = "Date d'envoi de l'avis (LRAR)", ChampDateOpposition = "Date d'opposition",
                          ChampNumOrdreAvis = "Numéro d'ordre de l'avis attribué", ChampDispense = "Dispense d'escompte", ChampGarde = "Acceptation de la garde",
                          ChampInterdiction = "Interdiction d'aliéner les choses fongibles", ChampTransfert = "Par transfert",
                          ChampNumInitial = "N° de l'inscription initiale", ChampDateInitial = "Date de l'inscription initiale",
                          ChampLieuInitial = "Lieu de l'inscription initiale";

    // fix-ok: extension (lot 52, 12/12/2026) -- cause lue dans RIG v2 : OPEGS_ACTEUR_INSCRIPTION (OPE_ACTEUR_INSCRIPTION.cs:55-65 lie les colonnes ACTINS_*) écrit
    // ACTEUR_INSCRIPTION avec l'inscription (Inscription.cs:1864-1873) ; le lot 28 le disait non repris. La section « Acteur avisé » du descripteur, au mot près.
    internal const string SectionActeur = "Acteur avisé", ChampPersonne = "Personne", ChampNomActeur = "Raison sociale ou nom", ChampFormeActeur = "Forme juridique",
                          ChampCiviliteActeur = "Civilité", ChampPrenomsActeur = "Prénoms", ChampNomUsageActeur = "Nom d'usage", ChampSirenActeur = "SIREN",
                          ChampVilleRcsActeur = "Ville du RCS", ChampAdresseActeur = "Adresse", ChampCodePostalActeur = "Code postal", ChampVilleActeur = "Ville",
                          ChampNumeroDepot = "Numéro de dépôt", ChampDateDepot = "Date de dépôt", PersonnePhysique = "Personne physique";

    // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : OPEG_INSCRIPTION.Designer.cs:179 (la case « Mention / Commentaire » affiche la mention
    // et le commentaire de l'inscription) ; Inscription.Sauve, région MENTIONS MARGINALES (Inscription.cs:1844) et COMMENTAIRES (Inscription.cs:1883).
    internal const string SectionMention = "Mention et commentaire", ChampMentionVisible = "Mention / Commentaire", ChampTypeMention = "Type de la mention",
                          ChampTexteMention = "Texte de la mention", ChampDateMention = "Date de la mention", ChampTexteCommentaire = "Texte du commentaire",
                          ChampCommentairePubliable = "Commentaire publiable";

    // fix-ok: extension (lot 39 du plan-0b5d53ce, 09/12/2026) -- cause mesurée : NJP et NJD étaient refusées ici (« lot 39 ») ; RIG v2 coche la case
    // « Nantissement judiciaire » d'un N, qui ajoute la mention NJP (OPEG_INSCRIPTION.cs:486-494) et fixe la péremption provisoire (Inscription.cs:458-465).
    /// <summary>La case « Nantissement judiciaire » (ultNantissementJudiciaire, visible pour un N : OPEG_INSCRIPTION.cs:347) : cochée, l'inscription porte
    /// la mention NJP (« Précision judiciaire provisoire », AddMention, OPEG_INSCRIPTION.cs:486-494) et sa péremption provisoire.</summary>
    internal const string ChampNantissementJudiciaire = "Nantissement judiciaire";

    /// <summary>Le nantissement de fonds de commerce (seul type à la case NJ, OPEG_INSCRIPTION.cs:347) et le nantissement judiciaire (mention NJP
    /// d'office, FT 14844, OPEG_INSCRIPTION.cs:362-366) ; la mention NJP.</summary>
    internal const string TypeNantissementFonds = "N", TypeNantissementJudiciaire = "J", MentionNjp = "NJP";

    /// <summary>LES ÉDITIONS SUR DEMANDE (OPEG_EDITIONS, ultEditions : PROC_INSCRIPTION_GENERIQUE.DoGenererEditions, :891-952), cases de l'étape
    /// « Éditions » : à cocher pour les éditer (INPI, dépôt, provision, réquisition), ou cochées d'office par RIG v2 et que « Sans … » retire
    /// (certificat de mention en marge quand la mention est complète, OPEG_EDITIONS.cs:119-131 ; certificat de transfert d'un warrant « par
    /// transfert », :80-89).</summary>
    internal const string EditionInpi = "Certificat INPI", EditionDepot = "Certificat de dépôt annexé au bordereau", EditionProvision = "Demande de provision",
                          EditionRequisition = "Réquisition de mention en marge", SansCertificatMention = EcrivainMentionsEnMarge.SansCertificat,
                          SansCertificatTransfert = "Sans certificat de transfert de warrant";

    /// <summary>TYPE_INSCRIPTION.GetCodeProcessus (TableRef\TYPE_INSCRIPTION.cs:125-180) : la fin du nom de la demande validée.</summary>
    private static readonly IReadOnlyDictionary<string, string> CodesProcessus = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["A"] = "INS_FA", ["B"] = "INS_FAG", ["C"] = "INS_CB", ["D"] = "INS_DC", ["E"] = "INS_CN", ["F"] = "INS_PD", ["G"] = "INS_GD", ["H"] = "INS_HF",
        ["I"] = "INS_MI", ["J"] = "INS_NJ", ["K"] = "INS_GS", ["L"] = "INS_LM", ["M"] = "INS_AN", ["N"] = "INS_FC", ["O"] = "INS_MO", ["P"] = "INS_PE",
        ["R"] = "INS_RP", ["S"] = "INS_SS", ["T"] = "INS_PT", ["U"] = "INS_IS", ["V"] = "INS_VF", ["W"] = "INS_WW", ["X"] = "INS_PROX",
        ["Y"] = "INS_NJSCD", ["Z"] = "INS_NJSC", ["Q"] = "INS_HM",
    };

    /// <summary>InscriptionParametre.GetOldParamName (InscriptionParametre.cs:193-240) : la colonne de rcs.TypeSurete d'où viennent les
    /// réglages, lue quand rcs.ReglageSurete n'a aucune ligne pour le réglage.</summary>
    private static readonly IReadOnlyDictionary<string, string> ColonnesOrigine = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TypeNumeroMetier"] = "SerieNumero", ["NbAnneeDeValidite"] = "ValiditeAnnees", ["NbMoisDeValidite"] = "ValiditeMois", ["NbMoisAvantDiffusion"] = "MoisAvantDiffusion",
        ["NbJoursAvantDiffusion"] = "JoursAvantDiffusion", ["FacturerFraisPostaux"] = "AvecFraisPostaux", ["IsRenouvelable"] = "EstRenouvelable", ["IsObliCreEndMontant"] = "EstMontantObligatoire",
    };

    // fix-ok: correction (lot 28, 07/12/2026) -- cause mesurée : l'ancienne liste disait l'acte et le poids non repris, et « RIG v2 ne propose pas le
    // créancier » ; ETP_FACTU_INS.cs:105-120 et :174 le proposent, PROC_CINS.cs:984-1007 calcule le poids. Ces points sont repris ici, et seuls les restes au lot 38 ou 39 restent.
    // fix-ok: correction (lot 38, 09/12/2026) -- cause : les points du lot 38 (créanciers et débiteurs au-delà de deux, adresse du second créancier, actes
    // multiples, parts nanties, acte projeté RSM, créancier proposé en client) sont faits ici ; le message ne les dit plus non repris.
    // fix-ok: correction (lot 39, 09/12/2026) -- cause : les mentions NJP et NJD, les éditions sur demande et les frais postaux au poids d'un lot sont faits ici.
    // fix-ok: correction (lot 52, 12/12/2026) -- cause : la réponse RSM à Infogreffe et l'acteur avisé sont faits (PorterDecisionRsmAsync, LireActeurAsync).
    // fix-ok: correction (lot 52, 12/12/2026, refus du chef) -- cause : le commentaire publiable (OPE_COMMENTAIRE) et les avertissements du certificat de
    // non-faillite (CertificatAvertissementAsync) sont faits. Les inscriptions sur bateau le sont aussi (EcrivainInscriptionsEndettement.Bateau.cs).

    /// <summary>Le type « Privilège du Trésor », le seul que RIG v2 renouvelle à la saisie (OPEG_DEBITEUR.cs:403).</summary>
    internal const string TypeTresor = "T";

    /// <summary>Les cases de l'étape « Éditions » (EditionsRcsV2.Etape), au mot près du descripteur.</summary>
    internal const string SansLettreEnvoi = "Sans lettre d'envoi", SansRecepisse = "Sans récépissé", SansBordereau = "Sans bordereau de numérisation",
                          SansFacture = "Sans facture", SansLettreDecision = "Sans lettre de réclamation ou de refus",
                          SansLettreRecommandee = "Sans lettre recommandée";

    /// <summary>La case de l'étape « Réclamation ou refus » qui envoie le refus en recommandé (chkLRAR d'OPE_MOTIF_EVT, OPE_MOTIF_EVT.cs:33-38).</summary>
    internal const string ChampRecommande = "Envoi en recommandé";

    /// <summary>Le type de l'événement attendu d'une réclamation ou d'un refus d'inscription (PROC_INSCRIPTION_GENERIQUE.cs:365-368).</summary>
    internal const string TypeEvenement = "EIMQPIE";

    /// <summary>La colonne de CODE_MOTIF des motifs ouverts aux inscriptions (ULT_COMBO_CODE_MOTIF.cs:21), en réclamation comme en refus ; pour une formalité RSM,
    /// le code Infogreffe du motif (R_CODEMOTIF_ID_CMIFG, ULT_COMBO_CODE_MOTIF.cs:26 : renseigné, le motif est ouvert).</summary>
    internal const string ColonneMotif = "EstInscription", ColonneMotifRsm = "MotifInfogreffe";

    /// <summary>Le libellé de la source des éditions d'une inscription (PROC_INSCRIPTION_GENERIQUE.cs:546-551).</summary>
    internal const string Inscriptions = "Inscriptions";

    /// <summary>La source des éditions d'une inscription comme RIG v2 l'écrit : l'INSCRIPTION d'identifiant « -1 » (en-tête).</summary>
    private static readonly EditionsRcsV2.SourceEdition SourceInscription = new("INSCRIPTION", "-1");

    /// <summary>La facture d'une inscription n'a pas de source (LOT2_FACTURE créée sans inscription, PROC_INSCRIPTION_GENERIQUE.cs:731).</summary>
    internal static readonly EditionsRcsV2.SourceEdition AucuneSource = new(null, null);

    /// <summary>Les saisies de la facturation qu'une réclamation, non facturée, refuse ; un refus ne lit pas la case des frais postaux.</summary>
    internal static readonly string[] SaisiesFacture = [FacturationV2.ChampArticles, FacturationV2.ChampMode, FacturationV2.ChampMontant, FacturationV2.ChampTitre,
                                                       FacturationV2.ChampBanque, FacturationV2.ChampPayeur, FacturationV2.ChampFraisReclamation,
                                                       FacturationV2.ChampFraisRefus];

    /// <summary>Une demande CINS en réclamation du débiteur, que la réponse reprend.</summary>
    private sealed record DemandeReclamee(int Id, string Numero, int IdAffaire);

    internal sealed record DossierDebiteur(int IdEntreprise, string NumeroGestion, string Civilite, string Denomination, string Patronyme,
                                          string Prenom, string FormeJuridique, string Siren, int? IdAdresse,
                                          bool Nouveau = false, int IdDossier = 0)
    {
        /// <summary>Inscription.DesignationDebiteursSansCivilite (Inscription.cs:571-578) : la dénomination, sinon le nom, et « (SIREN) ».</summary>
        public FacturationV2.AdresseSaisie? Adresse { get; init; }
        public DateTime? Naissance { get; init; }
        public string LieuNaissance { get; init; } = "";
        public string? Matricule { get; init; }

        /// <summary>Sa part du navire grevé (rcs.CoproprieteNavire ; DBEND_ID_COPBT).</summary>
        public int? Copropriete { get; init; }

        public string Designation => (Denomination.Length > 0 ? Denomination : $"{Patronyme} {Prenom}".Trim()) + (Siren.Length > 0 ? $" ({Siren})" : "");
    }

    private sealed record TypeLu(string Code, string Libelle);

    // fix-ok: extension, pas un correctif a l'aveugle (lot 13, reprise du 03/12/2026) -- cause mesuree par le controle final : la demande
    // de reference D2608200613 porte 4 editions dans RIG_DEV (DEMANDE_EDITION) et 14 demandes CINS depuis 2025 sont reclamees ou refusees,
    // la V3 n'ecrivait ni les unes ni les autres ; ajoutees ici sur les socles EditionsRcsV2 et ReclamationRefusV2.
    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        string S(string section, string champ) => CreationV2.Saisi(geste, section, champ);
        var decision = ReclamationRefusV2.Decision(geste);

        // Le débiteur : un dossier RCS par son numéro de gestion ou son SIREN, ou (case cochée) un débiteur HORS RCS nommé par la saisie.
        var gestion = S(Debiteur, ChampGestion);
        var siren = S(Debiteur, ChampSiren).Replace(" ", "", StringComparison.Ordinal);
        // fix-ok: extension, pas un correctif (lot 28, 05/12/2026) -- cause mesuree : DossierAsync n'accepte qu'un dossier RCS (rcs.Dossier),
        // alors que RIG v2 sauve un debiteur non repertorie comme une entreprise du repertoire (DebiteurEnd.cs:440-456) ; la V3 le refusait.
        var horsRcs = Coche(S(Debiteur, ChampHorsRcs));
        DossierDebiteur? debiteur = null;
        if (horsRcs)
            {
            if (gestion.Length > 0)
                erreurs.Add(IssueGeste.Champ(Debiteur, ChampGestion, $"« {ChampGestion} » désigne un dossier RCS : décochez « {ChampHorsRcs} » ou videz ce champ."));
            debiteur = await LireHorsRcsAsync(geste, c => S(Debiteur, c), (c, m) => erreurs.Add(IssueGeste.Champ(Debiteur, c, m)), ct);
        }
        else if (gestion.Length == 0 && siren.Length == 0)
            erreurs.Add(IssueGeste.Champ(Debiteur, ChampGestion, CreationV2.Obligatoire(ChampGestion) + " Ou saisir le SIREN du débiteur."));
        else
        {
            var parGestion = gestion.Length > 0 ? await DossierAsync(geste, "d.NumeroGestion = @v", gestion, ct) : null;
            var parSiren = siren.Length > 0 ? await DossierAsync(geste, "d.Siren = @v", siren, ct) : null;
            if (gestion.Length > 0 && parGestion is null)
                erreurs.Add(IssueGeste.Champ(Debiteur, ChampGestion, $"Aucun dossier RCS ne porte le numéro de gestion {gestion}."));
            else if (siren.Length > 0 && parSiren is null)
                erreurs.Add(IssueGeste.Champ(Debiteur, ChampSiren, $"Aucun dossier RCS ne porte le SIREN {siren}."));
            else if (parGestion is not null && parSiren is not null && parGestion.IdEntreprise != parSiren.IdEntreprise)
                erreurs.Add(IssueGeste.Champ(Debiteur, ChampSiren, $"Le SIREN {siren} n'est pas celui du dossier {gestion}."));
            else debiteur = parGestion ?? parSiren;
        }
        if (!horsRcs)
            foreach (var champ in ChampsDebiteurHorsRcs)
                if (S(Debiteur, champ).Length > 0)
                    erreurs.Add(IssueGeste.Champ(Debiteur, champ, $"« {champ} » ne sert qu'à un débiteur hors RCS : cochez « {ChampHorsRcs} » ou videz ce champ."));
        // fix-ok: correction (lot 52, 12/12/2026) -- cause : le lot 28 refusait la réclamation, l'attente et le refus d'un débiteur hors RCS, que RIG v2 fait (son
        // OPEG_DEBITEUR non répertorié vaut pour toute décision, PROC_CINS.cs:259-265 nomme la demande de sa dénomination et de son SIREN) : ils passent.

        // Les DÉBITEURS d'ordre 2 et suivants (une ligne par dossier RCS, résolu comme le premier) et leur commande d'état ; les CRÉANCIERS d'ordre 2
        // et suivants. Ils s'écrivent à la validation seule : une réclamation, une attente ou un refus n'enregistre pas l'inscription (DMND_ID_INSCR vide).
        var autresDebiteurs = await LireAutresDebiteursAsync(geste, debiteur, decision.Length > 0, erreurs, ct);
        var autresCreanciers = LireAutresCreanciers(geste, decision.Length > 0, erreurs);

        // La commande d'état d'endettement (RIG v2 : EtatEndettement, puis le Kbis, le certificat de non-faillite et les types) : une validation seulement.
        var commander = Coche(S(SectionCommande, ChampCommande));
        var kbis = Coche(S(SectionCommande, ChampKbis));
        var certificat = Coche(S(SectionCommande, ChampCertificat));
        var typesSaisis = S(SectionCommande, ChampTypesEtat).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                                                             .Select(c => c.ToUpperInvariant()).ToArray();
        if (!commander && (kbis || certificat || typesSaisis.Length > 0))
            erreurs.Add(IssueGeste.Champ(SectionCommande, ChampCommande, $"« {ChampKbis} », « {ChampCertificat} » et les types se commandent avec l'état : cochez « {ChampCommande} »."));
        if (commander && decision.Length > 0)
            erreurs.Add(IssueGeste.Champ(SectionCommande, ChampCommande, "Une commande d'état ne s'écrit qu'à la validation de l'inscription : videz « Décision » ou décochez la commande."));
        foreach (var typeSaisi in typesSaisis)
            if (await TypeAsync(geste, typeSaisi, ct) is null)
                erreurs.Add(IssueGeste.Champ(SectionCommande, ChampTypesEtat, $"« {typeSaisi} » n'est pas un type d'inscription du greffe."));
        // fix-ok: extension (lot 28, 07/12/2026) -- cause mesurée : le certificat de non-faillite se commandait sur un débiteur que RIG v2 bloque (PC en cours,
        // dossier X2 plus récent, mention PC diffusable, hors RCS) ; OPE_COMMANDE_ETAT.TesterNonFaillite (:172-200) le refuse. Le motif va au champ, rien n'est écrit.
        if (commander && certificat && debiteur is not null && await CertificatBloqueAsync(geste, debiteur, ct) is { } motifCnf)
            erreurs.Add(IssueGeste.Champ(SectionCommande, ChampCertificat, motifCnf));

        // Le type d'inscription (« code · libellé » de la liste de l'écran).
        var saisiType = S(Inscription, ChampType);
        var code = saisiType.Split(" · ", 2)[0].Trim().ToUpperInvariant();
        TypeLu? type = null;
        if (code.Length == 0) erreurs.Add(IssueGeste.Champ(Inscription, ChampType, CreationV2.Obligatoire(ChampType)));
        else if ((type = await TypeAsync(geste, code, ct)) is null)
            erreurs.Add(IssueGeste.Champ(Inscription, ChampType, $"« {ChampType} » : {code} n'est pas un type d'inscription du greffe."));

        // La date d'inscription : saisie, sinon la date de travail des inscriptions (WINS).
        var texteDate = S(Inscription, ChampDate);
        DateTime dateInscription = default;
        if (texteDate.Length > 0)
        {
            if (CreationV2.Date(texteDate) is { } d) dateInscription = d;
            else
            {
                // fix-ok: correction (lot 28, 07/12/2026) -- cause mesurée : banc PROC_CINS bloc 34 (date illisible) : « Erreur technique » 500, SqlDateTime overflow
                // dans ParametreAsync, qui recevait DateTime.MinValue au lieu du champ rouge. Les lectures qui suivent se font à la date du jour ; le geste est refusé
                // par le champ en rouge, rien n'est écrit.
                erreurs.Add(IssueGeste.Champ(Inscription, ChampDate, $"« {ChampDate} » : date illisible ({texteDate})."));
                dateInscription = geste.Maintenant.Date;
            }
        }
        else dateInscription = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);

        // Le renouvellement d'une inscription du Trésor : une des inscriptions que RIG v2 propose à renouveler (en-tête).
        Renouvelee? precedente = null;
        if (S(Inscription, ChampRenouvelee) is { Length: > 0 } numeroPrecedente)
        {
            precedente = await RenouveleeAsync(geste, numeroPrecedente, ct);
            var refusRenouvellement =
                precedente is null ? $"Aucune inscription ne porte le numéro {numeroPrecedente}."
                : type is not null && type.Code != TypeTresor
                    ? "Seule une inscription du privilège du Trésor en renouvelle une autre."
                : precedente.Type != TypeTresor ? $"L'inscription {numeroPrecedente} n'est pas un privilège du Trésor : seules les inscriptions du Trésor se renouvellent ici."
                : debiteur is not null && !precedente.Debiteurs.Contains(debiteur.IdEntreprise)
                    ? $"L'inscription {numeroPrecedente} n'est pas prise contre {debiteur.Designation}."
                : precedente.Radiee ? $"L'inscription {numeroPrecedente} est radiée."
                : !precedente.Renouvelable ? $"L'inscription {numeroPrecedente} n'est pas renouvelable (déjà renouvelée ou non renouvelable)."
                : dateInscription != default && !(precedente.Peremption > dateInscription)
                    ? $"L'inscription {numeroPrecedente} est périmée ({(precedente.Peremption is { } fin ? $"le {FormeLigne.Date(fin)}" : "sans date de péremption")}) au {FormeLigne.Date(dateInscription)}, date de la nouvelle inscription."
                : null;
            if (refusRenouvellement is not null) erreurs.Add(IssueGeste.Champ(Inscription, ChampRenouvelee, refusRenouvellement));
        }

        // La demande reçue par le flux RSM (lot 38) : reprise au lieu d'une demande neuve, ses actes projetés de ses pièces, son déclarant proposé en client.
        var papeete = await FacturationV2.PapeeteAsync(geste, ct);
        var rsm = await LireDemandeRsmAsync(geste, type, decision.Length > 0, erreurs, ct);

        // Le créancier, pour valider seulement : son nom, son adresse si le type l'exige. Une réclamation ou un refus s'en passe : RIG v2 ne
        // contrôle pas l'étape de l'inscription pour ces décisions (Etape.Moteur.cs:665-671) -- le nom n'est donc pas exigé à l'écran.
        var nomCreancier = S(Creancier, ChampNom);
        var adresse = S(Creancier, ChampAdresse);
        var codePostal = S(Creancier, ChampCodePostal);
        var ville = S(Creancier, ChampVille);
        // Ce que le type montre et exige (ReglesInscription.cs, la même règle que la page) : contrôlé en entier plus bas, une fois chaque saisie lue.
        var regle = type is null ? null : (await ReglesInscription.TypesAsync(geste.Base, geste.Transaction, dateInscription, type.Code, ct)).Select(ReglesInscription.Regle).Single();
        string? Saisie(string cle) => geste.Demande.Valeurs?.GetValueOrDefault(cle);
        bool Exige(string cle) => decision.Length == 0 && regle is not null && ReglesDeSaisie.Etat(regle, cle, Saisie) == RegleDeChamp.Obligatoire;
        if (nomCreancier.Length == 0 && decision.Length == 0 && (regle is null || Exige(GesteEcran.Cle(Creancier, ChampNom))))
            erreurs.Add(IssueGeste.Champ(Creancier, ChampNom, $"« {ChampNom} » est obligatoire pour valider l'inscription (une réclamation ou un refus s'en passe)."));
        var adresseExigee = Exige(GesteEcran.Cle(Creancier, ChampAdresse));
        if (adresse.Length == 0 && adresseExigee)
            erreurs.Add(IssueGeste.Champ(Creancier, ChampAdresse, $"« {ChampAdresse} » est obligatoire pour « {type!.Libelle} »."));
        // fix-ok: correction (lot 52, 12/12/2026) -- cause lue dans RIG v2 : chaque OPE_CREANCIER, du premier au dernier, rend son adresse obligatoire selon
        // IsObliCreancierAdresse (OPE_CREANCIER.cs:333-334) ; la V3 ne l'exigeait que du premier, et un 3e créancier s'écrivait sans adresse (RIG_DEV : 0 créancier
        // d'ordre 2 et plus sans adresse sur 3 285, compté par le chef). Chaque ligne des « Autres créanciers » sans adresse est en rouge.
        if (adresseExigee)
            foreach (var autre in autresCreanciers.Where(c => c.Adresse is null))
                erreurs.Add(IssueGeste.Champ(SectionAutresCreanciers, ChampAutresCreanciers, $"Ligne {autre.Rang} : « {ColAdresse} » est obligatoire pour « {type!.Libelle} », " +
                                                                                             "comme pour le premier créancier."));
        if (adresse.Length > 0 && codePostal.Length == 0) erreurs.Add(IssueGeste.Champ(Creancier, ChampCodePostal, CreationV2.Obligatoire(ChampCodePostal)));
        if (adresse.Length > 0 && ville.Length == 0) erreurs.Add(IssueGeste.Champ(Creancier, ChampVille, CreationV2.Obligatoire(ChampVille)));
        // fix-ok: correction (lot 38, 09/12/2026) -- cause mesurée : banc PROC_CINS bloc « Lot 38 (R10) », 500 « Erreur technique » à l'écriture de CREANCIER ;
        // les « Autres créanciers » contrôlaient les colonnes (LireAutresCreanciers), le premier non. Mêmes règles, mêmes messages, sur ses champs.
        var sirenCreancier = S(Creancier, ChampSirenCreancier).Replace(" ", "", StringComparison.Ordinal);
        if (nomCreancier.Length > 512) erreurs.Add(IssueGeste.Champ(Creancier, ChampNom, $"« {ChampNom} » : 512 caractères au plus."));
        var civiliteCreancier = await CiviliteAsync(geste, ChampCiviliteCreancier, S(Creancier, ChampCiviliteCreancier), m => erreurs.Add(IssueGeste.Champ(Creancier, ChampCiviliteCreancier, m)), ct);
        ControlerPersonne(civiliteCreancier, ChampPrenomsCreancier, S(Creancier, ChampPrenomsCreancier), (c, m) => erreurs.Add(IssueGeste.Champ(Creancier, c, m)));
        if (S(Creancier, ChampRepertoire) is { Length: > 0 } repertorie && await CreancierRepertorieAsync(geste, repertorie, ct) is null)
            erreurs.Add(IssueGeste.Champ(Creancier, ChampRepertoire, $"« {repertorie} » n'est pas un créancier actif du répertoire du greffe."));
        if (S(Creancier, ChampForme).Length > 10)
            erreurs.Add(IssueGeste.Champ(Creancier, ChampForme, $"« {ChampForme} » : 10 caractères au plus."));
        else if (await HorsListeAsync(geste, "FORME_JURIDIQUE_UTI", ChampForme, S(Creancier, ChampForme), ct) is { } refusForme) erreurs.Add(IssueGeste.Champ(Creancier, ChampForme, refusForme));
        if (sirenCreancier.Length > 0 && (sirenCreancier.Length != 9 || !sirenCreancier.All(char.IsAsciiDigit)))
            erreurs.Add(IssueGeste.Champ(Creancier, ChampSirenCreancier, $"« {ChampSirenCreancier} » : 9 chiffres ({S(Creancier, ChampSirenCreancier)})."));
        // La ville du RCS de chaque créancier : un greffe de la liste de RIG v2 (ULT_COMBO_CODE_GREFFE, MetierValeurInexistanteErreur : OPE_CREANCIER.Designer.cs:182).
        if (await VilleRcsRefuseeAsync(geste, S(Creancier, ChampVilleRcs), ct) is { } refusVille) erreurs.Add(IssueGeste.Champ(Creancier, ChampVilleRcs, refusVille));
        foreach (var autre in autresCreanciers)
        {
            if (autre.Civilite.Length > 0 && await HorsListeAsync(geste, "CIVILITE", ColCivilite, autre.Civilite, ct) is { } refusCiviliteAutre)
                erreurs.Add(IssueGeste.Champ(SectionAutresCreanciers, ChampAutresCreanciers, $"Ligne {autre.Rang} : {refusCiviliteAutre}"));
            if (autre.Repertoire is { } codeAutre && await CreancierRepertorieAsync(geste, codeAutre, ct) is null)
                erreurs.Add(IssueGeste.Champ(SectionAutresCreanciers, ChampAutresCreanciers, $"Ligne {autre.Rang} : « {codeAutre} » n'est pas un créancier actif du répertoire du greffe."));
            if (await VilleRcsRefuseeAsync(geste, autre.VilleRcs ?? "", ct) is { } refusVilleAutre)
                erreurs.Add(IssueGeste.Champ(SectionAutresCreanciers, ChampAutresCreanciers, $"Ligne {autre.Rang} : {refusVilleAutre}"));
            if (autre.Forme is { Length: <= 10 } && await HorsListeAsync(geste, "FORME_JURIDIQUE_UTI", ColForme, autre.Forme, ct) is { } refusFormeAutre)
                erreurs.Add(IssueGeste.Champ(SectionAutresCreanciers, ChampAutresCreanciers, $"Ligne {autre.Rang} : {refusFormeAutre}"));
        }

        // Le warrant (RIG v2 : OPE_WARRANT ; visible selon le paramètre EtatWarrant du type, OPEG_INSCRIPTION.cs:396) : lu et contrôlé ici, avant écriture.
        var warrantVisible = type is not null && await ParametreAsync(geste, type.Code, "EtatWarrant", dateInscription, ct) is "1" or "2" or "3" or "4";
        var warrant = LireWarrant(geste, decision.Length > 0, warrantVisible, erreurs);
        // L'acteur avisé (OPEGS_ACTEUR_INSCRIPTION) : lu et contrôlé ici, avant écriture.
        var acteur = await LireActeurAsync(geste, type?.Code, dateInscription, decision.Length > 0, warrantVisible, warrant, erreurs, ct);
        // L'acte d'endettement : lu et contrôlé ici, avant toute écriture. Une réclamation, un refus ou une mise en attente ne le prend pas (RIG v2 : PROC_CINS).
        // fix-ok: extension (lot 28, 07/12/2026) -- cause mesurée : grep ACTE_ENDETTEMENT dans cet écrivain : aucune écriture de l'acte ; RIG v2 l'écrit
        // (OPE_ACTE_ENDETTEMENT.cs ; paramètre EtatActeEnd, Inscription.parametre.cs:523-532).
        // Les ACTES SUIVANTS (lot 38) : un type de cardinalité multiple (EtatActeEnd 3 ou 4) en admet plusieurs, chacun contrôlé comme le premier ;
        // les actes PROJETÉS des pièces d'une demande RSM (PROC_CINS._DeduireActesRsmDesPieces) s'écrivent avec eux. Un acte obligatoire (1 ou 3) est
        // tenu par un acte suivant ou projeté : l'acte de l'étape n'est alors pas exigé.
        ActeSaisi? acte = null;
        var autresActes = new List<ActeSaisi>();
        var etatActe = type is null ? null : await ParametreAsync(geste, type.Code, "EtatActeEnd", dateInscription, ct);
        var acteVisible = etatActe is "1" or "2" or "3" or "4";
        var acteObligatoire = etatActe is "1" or "3";
        var actesMultiples = etatActe is "3" or "4";
        var acteSaisi = new[] { ChampCodeActe, ChampDateActe, ChampAuteur, ChampLocalisation, ChampDateEnregistrement, ChampLieuEnregistrement,
                                ChampReponseImpaye, ChampDuree }.Any(c => S(Acte, c).Length > 0);
        var lignesActes = LignesSaisies(geste, Acte, ChampAutresActes, erreurs);
        var actesProjetes = rsm?.Actes ?? [];
        var champActeFautif = acteSaisi ? ChampCodeActe : ChampAutresActes;
        if (decision.Length > 0 && (acteSaisi || lignesActes.Count > 0))
            erreurs.Add(IssueGeste.Champ(Acte, champActeFautif, "L'acte d'endettement ne s'enregistre qu'à la validation de l'inscription : " +
                                                                "retirez-le pour une réclamation, un refus ou une mise en attente."));
        else if ((acteSaisi || lignesActes.Count > 0) && type is not null && !acteVisible)
            erreurs.Add(IssueGeste.Champ(Acte, champActeFautif, $"« {type.Libelle} » n'a pas d'acte d'endettement : retirez l'acte."));
        else if (lignesActes.Count > 0 && type is not null && !actesMultiples)
            erreurs.Add(IssueGeste.Champ(Acte, ChampAutresActes, $"« {type.Libelle} » n'admet qu'un acte d'endettement : retirez les actes suivants."));
        else if (decision.Length == 0 && type is not null && acteVisible)
        {
            var exigeIci = acteObligatoire && lignesActes.Count == 0 && actesProjetes.Count == 0;
            if (acteSaisi || exigeIci)
                acte = await LireActeAsync(geste, type.Code, exigeIci, c => S(Acte, c), (c, m) => erreurs.Add(IssueGeste.Champ(Acte, c, m)), ct);
            foreach (var ligne in lignesActes)
                if (await LireActeAsync(geste, type.Code, true, c => ligne[ColonnesActes.First(a => a.Champ == c).Colonne],
                                        (_, m) => erreurs.Add(IssueGeste.Champ(Acte, ChampAutresActes, $"Ligne {ligne.Rang} : {m}")), ct) is { } suivant)
                    autresActes.Add(suivant);
        }
        // RSM : des actes reçus alors que le type n'en gère aucun -- la validation est refusée (PROC_CINS.cs:342-363), le greffier requalifie les pièces.
        if (decision.Length == 0 && actesProjetes.Count > 0 && type is not null && !acteVisible)
            erreurs.Add(IssueGeste.Champ(Inscription, ChampDemandeRsm, $"Cette inscription porte {actesProjetes.Count} acte(s) issus des pièces reçues alors que son " +
                "type n'en gère aucun : ils n'apparaissent dans aucune étape de cet écran et seraient pourtant enregistrés. Retirez ou requalifiez les pièces " +
                "concernées dans la visualisation des pièces avant de valider."));

        // Les PARTS NANTIES (lot 38) : un BIEN_CONCERNE de catégorie 12 et sa ligne PARTS_NANTIES par société, pour un gage (G) ou un nantissement de parts (NP).
        var parts = await LirePartsAsync(geste, type, decision.Length > 0, papeete, erreurs, ct);

        // La mention et le commentaire saisis avec l'inscription (RIG v2 : la case « Mention / Commentaire », OPEG_INSCRIPTION.Designer.cs:179) : lus et
        // contrôlés ici, avant toute écriture ; une réclamation, une mise en attente ou un refus n'en écrit aucun.
        var mention = await LireMentionAsync(geste, decision.Length > 0, Coche(CreationV2.Saisi(geste, SectionMention, ChampMentionVisible)), type?.Code, erreurs, ct);
        // Les éditions sur demande (lot 39 ; OPEG_EDITIONS) : lues avec les autres saisies, avant toute écriture.
        // Un type sans certificat de mention en marge (GererCertifMentionMarge à 0) ne l'édite pas (UltCombocheckBoxEditions.cs:83-90).
        var certificatMention = regle is null || ReglesDeSaisie.Etat(regle, GesteEcran.Cle(EditionsRcsV2.Etape, SansCertificatMention), Saisie) != RegleDeChamp.Masque;
        var demandees = LireEditionsDemandees(geste, decision.Length > 0, certificatMention && mention is { Type: not null, Texte: not null }, warrant?.Transfert == true, erreurs);

        // La créance.
        var texteMontant = S(Creance, ChampMontant);
        decimal? montant = null;
        if (texteMontant.Length > 0)
        {
            if (decimal.TryParse(texteMontant.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) && m > 0)
                montant = decimal.Round(m, 2);
            else erreurs.Add(IssueGeste.Champ(Creance, ChampMontant, $"« {ChampMontant} » : {texteMontant} n'est pas un montant positif."));
        }
        else if (Exige(GesteEcran.Cle(Creance, ChampMontant)))
            erreurs.Add(IssueGeste.Champ(Creance, ChampMontant, $"« {ChampMontant} » est obligatoire pour « {type!.Libelle} »."));

        // La décision (étape « Réclamation ou refus ») : son motif, le recommandé d'un refus, la date de réception d'une réponse.
        var etapeDecision = ReclamationRefusV2.Etape;
        var recommande = Coche(geste.Valeur(etapeDecision, ChampRecommande));
        ReclamationRefusV2.MotifSaisi? motif = null;
        if (decision.Length > 0)
        {
            // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : PROC_CINS.cs:835-841 pose la mise en attente (état W, lettre LOT2_ATTENTE_INS) ;
            // la V3 ne proposait que réclamer et refuser. Le motif d'une attente est un motif de réclamation (ColonneMotif, comme RIG v2).
            // Une formalité RSM prend les motifs traduisibles vers Infogreffe AU LIEU des motifs des inscriptions (ULT_COMBO_CODE_MOTIF.cs:26 : TypeMotifRSM passe
            // devant TypeMotifIns, PROC_INSCRIPTION_GENERIQUE._SetTypeMotifRSM, :497-509) : un motif est ouvert s'il porte un code Infogreffe (R_CODEMOTIF_ID_CMIFG).
            var colonne = rsm is not null ? ColonneMotifRsm : ColonneMotif;
            var (lu, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, colonne, colonne, ct, attenteAdmise: true);
            motif = lu;
            erreurs.AddRange(erreursMotif);
        }
        else if (new[] { ReclamationRefusV2.ChampCodeMotif, ReclamationRefusV2.ChampMotif, ReclamationRefusV2.ChampMontantManquant }
                     .FirstOrDefault(c => S(etapeDecision, c).Length > 0) is { } champMotif)
            erreurs.Add(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDecision,
                $"« {etapeDecision} › {champMotif} » est saisi sans décision : choisissez « {ReclamationRefusV2.Reclamer} » ou « {ReclamationRefusV2.Refuser} », ou videz le motif pour valider l'inscription."));
        if (recommande && decision != ReclamationRefusV2.Refuser)
            erreurs.Add(IssueGeste.Champ(etapeDecision, ChampRecommande,
                $"Le recommandé ne part qu'avec un refus d'inscription : choisissez « {ReclamationRefusV2.Refuser} » ou décochez la case."));
        if (decision.Length > 0 && Coche(geste.Valeur(FacturationV2.Etape, ChampFraisPostaux)))
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, ChampFraisPostaux,
                "Les frais postaux d'envoi des documents ne se facturent qu'à la validation de l'inscription : décochez la case."));
        DateTime? reception = null;
        if (S(etapeDecision, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
        {
            if (CreationV2.Date(texteReception) is { } lue && lue.Date <= geste.Maintenant.Date) reception = lue.Date;
            else erreurs.Add(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDateReception,
                $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
        }
        var texteExpiration = S(Creance, ChampExpiration);
        DateTime? expiration = null;
        if (texteExpiration.Length > 0)
        {
            expiration = CreationV2.Date(texteExpiration);
            if (expiration is null) erreurs.Add(IssueGeste.Champ(Creance, ChampExpiration, $"« {ChampExpiration} » : date illisible ({texteExpiration})."));
        }
        var monnaieParDefaut = papeete ? "XPF" : "EUR";
        var monnaie = S(Creance, ChampMonnaie) is { Length: > 0 } mo ? mo.ToUpperInvariant() : monnaieParDefaut;

        // Les champs de RIG v2 que la créance, le bien et le débiteur portent en plus (EcrivainInscriptionsEndettement.Complements.cs), et l'adresse du débiteur au ressort.
        var complements = await LireComplementsAsync(geste, type?.Code, dateInscription, decision.Length > 0, expiration, erreurs, ct);
        if (decision.Length == 0 && type is not null && await ParametreAsync(geste, type.Code, "IsObliDebAddressInRessort", dateInscription, ct) == "1")
        {
            if (debiteur is not null && await HorsDuRessortExigeAsync(geste, debiteur, ct))
                erreurs.Add(IssueGeste.Champ(Debiteur, horsRcs ? ChampAdresseDebiteur : ChampGestion, $"L'adresse de {debiteur.Designation} n'est pas dans le ressort du greffe : « {type.Libelle} » ne s'inscrit que contre un débiteur du ressort."));
            foreach (var (autre, _) in autresDebiteurs)
                if (await HorsDuRessortExigeAsync(geste, autre, ct))
                    erreurs.Add(IssueGeste.Champ(SectionAutresDebiteurs, ChampAutresDebiteurs, $"L'adresse de {autre.Designation} n'est pas dans le ressort du greffe."));
        }


        // Ce que le type exige et qui manque, ou ce qu'il ne montre pas et qui est saisi ; une réclamation, une attente ou un refus n'enregistre pas l'inscription.
        if (decision.Length == 0 && regle is not null) ReglesDeSaisie.Controler(regle, Saisie, erreurs);
        var bateau = decision.Length == 0 ? await LireBateauAsync(geste, type?.Code, erreurs, ct) : null;

        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var t = type!;
        var deb = debiteur! with { Matricule = complements.Matricule };

        // La réponse à une réclamation : la demande CINS en réclamation du débiteur (son numéro indicatif est le SIREN, PROC_CINS.cs:202).
        DemandeReclamee? reclamee = null;
        if (reception is not null && (reclamee = await ReclameeAsync(geste, deb, ct)) is null)
            return IssueGeste.Refuser(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDateReception,
                $"Aucune demande d'inscription n'est en réclamation ni en attente pour {deb.Designation} : la date de réception ne sert qu'à la réponse à une réclamation ou à une mise en attente."));
        // Le client que RIG v2 propose (le premier créancier, sinon le premier débiteur), lu sans rien écrire : « Vérifier » propose ainsi ses articles.
        var clientPropose = await ClientProposeAsync(geste, deb, ct);
        if (decision.Length > 0)
            return await ReclamerOuRefuserAsync(geste, deb, t, dateInscription, motif!, recommande, reception, reclamee, clientPropose, rsm, ct);

        // LE LOT (lot 28 du plan-0b5d53ce) : une inscription d'un lot se rattache à la demande MÈRE du lot (CINSM), que sa 1re ligne écrite crée ;
        // ses frais sont tarifés sur la mère, et la dernière ligne du lot (GesteEcran.FinDuLot) écrit la facture unique (PROC_CINSM.cs:382-438).
        // fix-ok: extension, pas un correctif (lot 28, 05/12/2026) -- cause mesurée : PROC_CINSM.cs:382-438 et :661-681 écrivent UNE facture pour le
        // lot, sur la demande mère (les articles de toutes ses inscriptions, un seul 801 ou 802 : _DoGetArticles) ; la V3 facturait chaque ligne seule
        // (FacturerDemandeAsync refuse une 2e facture sur une même demande : « il n'en crée pas une seconde »).
        var enLot = geste.Demande.Lot is { Length: > 0 } && reclamee is null;
        var mere = enLot ? await MereDuLotAsync(geste, ct) : null;
        var mereCreee = false;

        // Les paramètres du type (Inscription.parametre.cs:445-480).
        var serie = await ParametreAsync(geste, t.Code, "TypeNumeroMetier", dateInscription, ct);
        if (string.IsNullOrWhiteSpace(serie))
            return IssueGeste.Refuser(IssueGeste.Champ(Inscription, ChampType, $"« {t.Libelle} » n'a pas de série de numéros dans les réglages du greffe : l'inscription ne peut pas être numérotée."));
        // Un nantissement judiciaire (N à mention NJP) : la durée de validité PROVISOIRE du type (Inscription.cs:458-465). Sans durée paramétrée, RIG v2
        // laisse la péremption vide et avertit (OPE_INSCRIPTION.cs:219-225) : la V3 l'écrit vide et le dit dans le message.
        var provisoire = mention?.Njp == true;
        var annees = Entier(await ParametreAsync(geste, t.Code, provisoire ? "NbAnneeDeValiditeProv" : "NbAnneeDeValidite", dateInscription, ct));
        var mois = Entier(await ParametreAsync(geste, t.Code, provisoire ? "NbMoisDeValiditeProv" : "NbMoisDeValidite", dateInscription, ct));
        DateTime? peremption = annees == 0 && mois == 0 ? null : dateInscription.AddYears(annees).AddMonths(mois);
        var avisPeremption = provisoire && peremption is null
            ? " Péremption non calculée : la durée de validité provisoire d'un nantissement judiciaire n'est pas réglée au greffe, la date reste vide."
            : "";
        var diffusion = dateInscription.AddMonths(Entier(await ParametreAsync(geste, t.Code, "NbMoisAvantDiffusion", dateInscription, ct)))
                                       .AddDays(Entier(await ParametreAsync(geste, t.Code, "NbJoursAvantDiffusion", dateInscription, ct)));
        var renouvelable = await ParametreAsync(geste, t.Code, "IsRenouvelable", dateInscription, ct) == "1";

        // La facture : les articles de PROC_CINS.DoGetArticles, préparés AVANT toute écriture.
        var articles = new List<FacturationV2.ArticleDemande>();
        // fix-ok: correction (lot 52, reprise Opus du lot 13, 12/12/2026) -- cause lue dans RIG v2 : PROC_CINS._GetArticlesInscription (PROC_CINS.cs:884-897)
        // prend l'article par Inscription.GetCodeArticle (Inscription.cs:1220-1252), donc dans RIG_PARAMETRE (formalité C, REN pour un renouvellement, MM pour un
        // warrant agricole par transfert, FT 17222 ; meuble de l'unique bien pour G et NP) ; le lot 13 lisait les colonnes R_TYPEINSCRI_ARTICLE_INS_* de
        // TYPE_INSCRIPTION aux bornes écrites en dur, l'« ancien traitement » que RIG v2 a mis en commentaire (PROC_CINS.cs:872-873, :899-903).
        var formalite = precedente is not null ? "REN" : t.Code == "WA" && warrant?.Transfert == true ? "MM" : "C";
        var (articleType, _) = await ArticleDuTypeAsync(geste, t.Code, formalite, complements.Biens, parts.Count,
            monnaie == monnaieParDefaut ? montant ?? 0 : 0, ct);
        var codeArticle = articleType?.Code;
        // Le commentaire (Fiche 13639) : « |N° : débiteurs » -- tous les débiteurs (Inscription.DesignationDebiteursSansCivilite, Inscription.cs:585-591, « / »
        // entre eux) sur 100 caractères pour une inscription seule (PROC_INSCRIPTION_GENERIQUE.cs:48 ; le numéro n'est pas encore attribué, PROC_CINS.cs:904) ;
        // une ligne de lot porte son numéro et ses débiteurs sur 20 caractères (PROC_CINSM.cs:20, :537-538), posés après la numérotation (CommentaireDuLot).
        var designations = string.Join(" / ", new[] { deb }.Concat(autresDebiteurs.Select(a => a.Dossier)).Select(d => d.Designation));
        var commentaireDuType = $"| : {Gauche(designations, 100)}";
        if (codeArticle is not null) articles.Add(new FacturationV2.ArticleDemande(codeArticle, 1, commentaireDuType));
        // Les éditions sur demande facturées (lot 39 ; PROC_CINS._GetArticlesInscription, :910-965) : le certificat de dépôt annexé au bordereau, l'article
        // 16-98 à sa version de la date de l'inscription s'il n'est pas déjà dans le titre -- pour un gage, seulement sur un premier bien de catégorie 9 ou 12
        // (FT 15084 ; ici, sans désignation, la première société dont les parts sont nanties) ; la demande de provision, le 801 « Demande de provision |N° »
        // (le numéro de l'inscription n'est pas encore attribué quand RIG v2 calcule ses articles, PROC_CINS.cs:956-965).
        if (demandees.Depot && (t.Code != TypeGage || (complements.Biens.Count == 0 ? parts.Count > 0 : EstIncorporelle(complements.Biens[0].Categorie)))
            && await FacturationV2.CorrespondanceAsync(geste, "16-98", dateInscription, ct) is { } code98
            && (codeArticle is null || !await DansCompositionAsync(geste, codeArticle, code98, dateInscription, ct)))
            articles.Add(new FacturationV2.ArticleDemande(code98, 1, ""));
        if (demandees.Provision) articles.Add(new FacturationV2.ArticleDemande("801", 1, CommentaireProvision));
        var caseFrais = geste.Valeur(FacturationV2.Etape, ChampFraisPostaux)?.Trim();
        var fraisPostaux = caseFrais is "true" or "1" or "oui" or "Oui"
                           || (caseFrais is null or "" && await ParametreAsync(geste, t.Code, "FacturerFraisPostaux", dateInscription, ct) == "1");
        var fraisAuPoids = fraisPostaux && t.Code is "S" or "T";
        // Un lot ne porte qu'UN envoi (801 ou 802) sur sa facture (PROC_CINSM.cs, _DoGetArticles, FT 13429) : une ligne qui suit ne le reprend pas.
        var envoiDejaDuLot = mere is not null && await EnvoiDejaDuLotAsync(geste, mere.Numero, ct);
        if (fraisPostaux && !fraisAuPoids && !envoiDejaDuLot)
            articles.Add(new FacturationV2.ArticleDemande(t.Code is "C" or "L" ? "801" : "802", 1, EnvoiDocuments));
        // Les frais postaux au poids d'un S ou d'un T (PROC_CINS.cs:984-1007) : deux feuilles et leur enveloppe, puis l'article du poids à la date de l'inscription.
        // Articles saisis par l'agent : ils remplacent le calcul (FacturationV2.PreparerAsync) ; la V3 le dit donc au lieu de le taire.
        // Saisie par lot : l'envoi du lot se pèse sur toutes ses inscriptions et sa facture, à la dernière ligne du lot (PROC_CINSM.cs:608-650).
        // Ce qui se dit du poids dans le message du geste (une seule phrase, selon ce qui est fait) : facturé, ou remplacé par les articles saisis.
        string avisPoids = "";
        if (fraisPostaux && fraisAuPoids && !envoiDejaDuLot && !enLot)
        {
            var codePoids = await CodeFraisAuPoidsAsync(geste, dateInscription, ct);
            if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
            {
                articles.Add(new FacturationV2.ArticleDemande(codePoids, 1, EnvoiDocuments));
                avisPoids = $" Frais postaux au poids : {codePoids} facturé.";
            }
            else
                avisPoids = $" Frais postaux au poids : le greffe facture {codePoids} ; vos articles saisis le remplacent, " +
                            $"ajoutez « {codePoids} » dans « Facturation › Articles » s'il est dû.";
        }
        else if (fraisPostaux && fraisAuPoids && enLot && !envoiDejaDuLot && geste.Demande.FinDuLot)
        {
            // fix-ok: extension (lot 39 du plan-0b5d53ce, 09/12/2026) -- cause mesurée : PROC_CINSM.cs:608-650 pèse l'envoi du lot entier (ses inscriptions et
            // sa facture) à la facture du lot ; la V3 le disait non calculé. L'envoi d'un lot S ou T se tarife à sa DERNIÈRE ligne (GesteEcran.FinDuLot) : une
            // feuille par inscription du lot (les lignes déjà écrites et celle-ci) et une pour la facture, à la date de la première inscription du lot.
            var (lignesEcrites, premiere) = mere is null ? (0, (DateTime?)null) : await InscriptionsDuLotAsync(geste, mere.Id, ct);
            var codePoids = await CodeFraisAuPoidsAsync(geste, premiere ?? dateInscription, ct, lignesEcrites + 1 + 1);
            if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
            {
                articles.Add(new FacturationV2.ArticleDemande(codePoids, 1, EnvoiDocuments));
                avisPoids = $" Frais postaux au poids du lot ({lignesEcrites + 1} inscription{(lignesEcrites > 0 ? "s" : "")} et la facture) : {codePoids} facturé.";
            }
            else
                avisPoids = $" Frais postaux au poids du lot : le greffe facture {codePoids} ; vos articles saisis le remplacent, ajoutez « {codePoids} » " +
                            "dans « Facturation › Articles » s'il est dû.";
        }
        // « Vérifier » le dit aussi (lot 52 : constaté sur la copie de dev, capture 40-poids-verifier.png -- le poids n'apparaissait qu'au « Créer »).
        if (avisPoids.Length > 0) geste.Calculer(avisPoids.Trim());
        // Les avertissements du certificat de non-faillite commandé (RIG v2 les affiche sans bloquer, OPE_COMMANDE_ETAT.TesterNonFaillite :193-199) : dits par
        // « Vérifier » et dans le message, au texte de RIG v2 (CertificatAvertissementAsync).
        var avisCertificats = new List<string>();
        foreach (var (dossierCommande, commandeCnf) in new[] { (deb, commander ? new CommandeSaisie(kbis, certificat, typesSaisis) : null) }
                     .Concat(autresDebiteurs.Select(a => (a.Dossier, a.Commande))))
            if (commandeCnf is { Certificat: true } && await CertificatAvertissementAsync(geste, dossierCommande, ct) is { } avertissement)
                avisCertificats.Add($"Commande du certificat de non-faillite de {dossierCommande.Designation} ({avertissement} - délivré à la date de travail).");
        var avisCertificat = avisCertificats.Count == 0 ? "" : " " + string.Join(" ", avisCertificats);
        if (avisCertificat.Length > 0) geste.Calculer(avisCertificat.Trim());
        // fix-ok: extension (lot 39 du plan-0b5d53ce, 09/12/2026) -- cause mesurée : grep 26-REQUI dans Serveur : aucun ; la commande d'état s'écrivait sans
        // sa facture, que RIG v2 ajoute aux articles de l'inscription (PROC_CINS.cs:1025-1028, CommandeEtatEndettement.cs:317-447).
        // Les COMMANDES D'ÉTAT facturées avec l'inscription : le débiteur de l'étape, puis ceux des lignes suivantes ; leurs types, ceux écrits dans la commande.
        var commandesFacturees = new List<(CommandeSaisie Commande, string[] Types)>();
        if (commander) commandesFacturees.Add((new CommandeSaisie(kbis, certificat, typesSaisis), typesSaisis.Length > 0 ? typesSaisis : [t.Code]));
        foreach (var autre in autresDebiteurs)
            if (autre.Commande is { } suivante) commandesFacturees.Add((suivante, suivante.Types.Length > 0 ? suivante.Types : [t.Code]));
        if (bateau is { CommanderEtat: true }) commandesFacturees.Add((new CommandeSaisie(false, false, []), [t.Code]));
        articles.AddRange(await ArticlesCommandesAsync(geste, deb, commandesFacturees, fraisPostaux && !envoiDejaDuLot, ct));
        // FT 13429 (PROC_CINS.cs:1029-1037) : un seul 801 et un seul 802 sur la facture ; RIG v2 retire les premiers.
        foreach (var envoi in new[] { "801", "802" })
            while (articles.Count(a => a.Code == envoi) > 1) articles.Remove(articles.First(a => a.Code == envoi));
        // Sans article calculé, RIG v2 facture une ligne au code vide ; la V3 le dit au champ et l'agent saisit l'article (des articles saisis remplacent tout le
        // calcul) : le message cite les autres articles calculés (éditions, commandes d'état, envoi), à saisir avec lui pour ne pas les perdre.
        if (codeArticle is null && CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampArticles,
                SansArticle + " : choisissez-le dans « Facturation »" +
                (articles.Count == 0 ? "." : $", puis ceux déjà calculés : {string.Join(", ", articles.Select(a => a.Quantite == 1 ? a.Code : $"{a.Code} x {a.Quantite}"))}.")));
        // Le créancier proposé en client (RIG v2 : ETP_FACTU_INS._SetClientCreancier, ETP_FACTU_INS.cs:105-120 et :174) : sans « Client à facturer », la facture
        // va à son client divers, de son nom et de son adresse, créé à l'écriture ; sans adresse, « n'a pas d'adresse » comme RIG v2 (OPE_FACTU_GESTCOM.cs:980-984).
        // Le compte du DÉCLARANT d'une formalité RSM passe devant (PROC_INSCRIPTION_GENERIQUE._PreparerFacturationRsm, :664-700).
        // fix-ok: correction (lot 38, 09/12/2026) -- cause mesurée : l'adresse du créancier s'écrivait AVANT la préparation (le socle n'acceptait qu'une adresse
        // en base) et « Vérifier » s'arrête à la 1re écriture : les articles n'étaient jamais proposés. Le socle prend désormais l'adresse saisie (ClientChoisi.Adresse).
        var (preparation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, dateInscription, false, ct,
            clientPropose: clientPropose, clientParDefaut: rsm?.IdCompteDeclarant);
        if (preparation is null) return refusFacture!;
        // fix-ok: correction (lot 52, 12/12/2026) -- cause mesurée sur la copie de dev (D2634600044, ses 26-PNLM sans commentaire) : des articles SAISIS remplacent
        // le calcul (FacturationV2.PreparerAsync) et perdaient le commentaire « | : débiteurs » de l'article de l'inscription (Fiche 13639, PROC_CINS.cs:904),
        // que RIG v2 pose toujours. L'article de l'inscription saisi -- celui du calcul, sinon le premier saisi, que le refus « article introuvable » demande en
        // tête -- le reprend s'il n'en porte pas.
        if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0
            && preparation.Lignes.FirstOrDefault(l => !l.Composant && (codeArticle is null || l.Code == codeArticle)) is { Commentaire: null or "" } articleSaisi)
            preparation = preparation with { Lignes = [.. preparation.Lignes.Select(l => ReferenceEquals(l, articleSaisi) ? l with { Commentaire = commentaireDuType } : l)] };

        // Les gardes du lot, avant toute écriture : un lot déjà facturé ne reçoit plus de ligne ; un lot ne facture qu'à un client ; un encaissement
        // ne se ventile pas ligne par ligne (la V3 le refuse, RIG v2 le saisit à la facture du lot).
        if (mere is not null)
        {
            if (await FactureDuLotAsync(geste, mere.Numero, ct) is { } factureDuLot)
                return IssueGeste.Refuser($"Le lot est déjà facturé (facture n°{factureDuLot}) : cette inscription ne s'y ajoute pas. Saisissez-la dans un nouveau lot.");
            if (await ClientDuLotAsync(geste, mere.Numero, ct) is { } clientLot && preparation.Client.Id != clientLot)
                return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                    $"Ce lot est facturé au client {await FacturationV2.NomClientAsync(geste, clientLot, ct)} ; cette ligne vise {preparation.Client.EnClair}. Un lot ne facture qu'à un seul client : " +
                    $"corrigez « {FacturationV2.ChampClient} »."));
        }
        if (enLot && (preparation.Encaissement is not null || preparation.Recu is not null))
            return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampMode,
                "Un lot n'encaisse pas ligne par ligne : videz l'encaissement, il se saisit hors lot."));

        // Les éditions (en-tête) et leurs paramètres, lus avant toute écriture.
        var bordereau = await FacturationV2.ReglageAsync(geste, "INS_IMPRIMER_BORDEREAU_NUM", ct) == "1";
        // Le certificat de transfert d'un warrant va au tribunal du greffe (FT 17809 : NOM_TGI et ADRESSE_TGI d'INFO_GREFFE, sans référence ni courriel) ;
        // RIG v2 l'édite même quand le greffe n'a pas renseigné son tribunal (désignation et adresse vides) : la V3 aussi.
        var tribunal = demandees.TransfertWarrant ? await TribunalAsync(geste, ct) : default;
        // Les éditions de la validation, dans l'ordre de RIG v2 (PROC_CINS.cs:785-804, DoGenererEditions :891-952) : la lettre d'envoi, le bordereau, le
        // certificat de transfert de warrant, puis le dictionnaire des éditions sur demande (INPI, certificat de mention en marge, dépôt, récépissé, demande
        // de provision, réquisition, la lettre LOT2_ARECLAE_4_IMP du certificat de mention), la facture. Une édition cochée par l'agent n'a pas de « Sans … ».
        // fix-ok: correction (lot 52, 12/12/2026) -- cause lue dans RIG v2 et mesurée sur la copie de dev : une ligne de lot écrivait SA lettre d'envoi et aucune
        // facture d'édition ; RIG v2 édite le lot à la validation de la mère (PROC_CINSM.DoGenererLesDemandesEditions, :489-518) -- UNE lettre d'envoi sur la mère
        // (source : la première inscription, libellé « Inscriptions », isLettreEnvoi), puis les éditions de chaque inscription sur SA demande (source : l'inscription
        // et son numéro, PROC_INSCRIPTION_GENERIQUE._CreateDemandeEdition, :869-890), puis la facture du lot sur la mère. La V3 les pose ligne par ligne : la 1re ligne
        // (qui crée la mère) la lettre d'envoi, chaque ligne ses éditions, la dernière ligne du lot la facture.
        var factureLot = enLot && geste.Demande.FinDuLot;
        var premiereDuLot = enLot && mere is null;
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, int idMere, int idInscription, string numero, EditionsRcsV2.Destinataire? client)
        {
            const EditionsRcsV2.TypeEdition immediat = EditionsRcsV2.TypeEdition.Immediat;
            // Hors lot, RIG v2 édite AVANT d'enregistrer l'inscription : source « -1 », « Inscriptions » (en-tête) ; dans un lot, après : l'inscription et son numéro.
            var source = enLot ? new EditionsRcsV2.SourceEdition("INSCRIPTION", idInscription.ToString(CultureInfo.InvariantCulture)) : SourceInscription;
            var libelle = enLot ? numero : Inscriptions;
            if (!enLot) yield return new(SansLettreEnvoi, "LETTRE_ENVOI_ENDETTE", idDemande, immediat, Inscriptions, client) { Source = SourceInscription };
            else if (premiereDuLot) yield return new(SansLettreEnvoi, "LETTRE_ENVOI_ENDETTE", idMere, immediat, Inscriptions, client) { Source = source };
            if (bordereau && enLot)
                yield return new(SansBordereau, "LOT1_BORDACTE_1_IMP", idDemande, immediat, libelle, null) { Source = source, TypeDestinataire = "ENTITE" };
            if (demandees.TransfertWarrant)
                yield return new(SansCertificatTransfert, "LOT2_CERTI_TRANSF_WA", idDemande, immediat, libelle,
                    client is null ? null : client with { Designation = tribunal.Nom, Bloc = tribunal.Adresse, Courriel = null, References = "" })
                    { Source = source };
            if (demandees.Inpi) yield return new("", "LOT2_CINPI_2_IMP", idDemande, immediat, libelle, client) { Source = source };
            if (demandees.CertificatMention) yield return new(SansCertificatMention, "LOT2_CMMA_1_IMP", idDemande, immediat, libelle, client) { Source = source };
            if (demandees.Depot) yield return new("", "LOT2_CDEPACT_1_IMP", idDemande, immediat, libelle, client) { Source = source };
            yield return new(SansRecepisse, "LOT2_RECEPISSE_INS", idDemande, immediat, libelle, client) { Source = source };
            if (demandees.Provision) yield return new("", "LOT2_ARECLAE_4_IMP", idDemande, immediat, libelle, client) { Source = source };
            if (demandees.Requisition) yield return new("", "LOT2_REQMMA_1_IMP", idDemande, immediat, libelle, client) { Source = source };
            if (demandees.CertificatMention) yield return new(SansCertificatMention, "LOT2_ARECLAE_4_IMP", idDemande, immediat, libelle, client) { Source = source };
            // La facture : celle de la demande hors lot ; celle du lot sur la mère, à sa dernière ligne (PROC_CINSM.cs:509-515).
            if (!enLot) yield return new(SansFacture, "LOT2_FACTURE", idDemande, immediat, Inscriptions, client) { Source = AucuneSource };
            else if (factureLot) yield return new(SansFacture, "LOT2_FACTURE", idMere, immediat, Inscriptions, client) { Source = AucuneSource };
            // Hors lot, le bordereau vient en dernier : 1 802 fois sur 1 833 au rang 4, apres la facture (RIG_DEV, CINS depuis janvier 2025).
            if (bordereau && !enLot)
                yield return new(SansBordereau, "LOT1_BORDACTE_1_IMP", idDemande, immediat, libelle, null) { Source = source, TypeDestinataire = "ENTITE" };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, 0, 0, "", null)), ct);
        if (parametres is null) return refusEdition!;

        if (!enLot)
            ProposerRecapitulatif(geste, deb, dateInscription, peremption, EditionsRcsV2.Retenues(geste, Prevues(0, 0, 0, "", null)).Select(e => e.Parametre),
                (await AvertissementsAsync(geste, t.Code, dateInscription, montant, monnaie, monnaieParDefaut, new[] { acte }.Concat(autresActes).Select(a => a?.DateActe), ct))
                    .Concat(AvisBateau(bateau, [deb, .. autresDebiteurs.Select(a => a.Dossier)])));

        // ---------------------------------------------------------------- Écritures (aucun contrôle après).
        var (numeroInscription, refusNumero) = await CreationV2.NumeroAsync(geste, serie.Trim(), dateInscription.Year, ct);
        if (numeroInscription is null) return IssueGeste.Refuser(refusNumero!);
        var (registre, refusRegistre) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, dateInscription.Year, ct);
        if (registre is null) return IssueGeste.Refuser(refusRegistre!);

        var idInscription = await EcrireInscriptionAsync(geste, new InscriptionAEcrire(t.Code, numeroInscription, registre, dateInscription, peremption, diffusion, renouvelable)
            { Creance = new(monnaie, montant, expiration), IdPrecedente = precedente?.Id, Warrant = warrant, Navire = bateau?.Id, Complements = complements.Surete }, ct);

        // Les CRÉANCIERS, dans l'ordre (Inscription.Sauve, Inscription.cs:1754-1768 : 1, 2, 3...) : chacun son adresse et son domicile élu. L'adresse saisie écrite ici
        // sert aussi au client divers qui la reprend (une seule, comme RIG v2 où le client du créancier pointe CREND_ID_ADRBS, ETP_FACTU_INS.cs:105-120).
        var adressesEcrites = new Dictionary<FacturationV2.AdresseSaisie, int>();
        // Un type sans créancier (X), ou dont il est facultatif (I, U), n'en écrit pas.
        var creanciers = nomCreancier.Length > 0 ? new List<CreancierSaisi> { PremierCreancier(geste) } : [];
        creanciers.AddRange(autresCreanciers);
        for (var i = 0; i < creanciers.Count; i++)
            await EcrireCreancierAsync(geste, idInscription, i + 1, creanciers[i], adressesEcrites, ct);
        // Les BIENS CONCERNÉS (Inscription.cs:1771-1782 : 1, 2...) : la désignation saisie, puis un bien de catégorie 12 par société dont les parts
        // sont nanties, chacun suivi de ses parts (BienConcerne.Sauve, BienConcerne.cs:58-65).
        var ordreBien = 0;
        foreach (var bien in complements.Biens)
            await EcrireBienSaisiAsync(geste, idInscription, ++ordreBien, bien, adressesEcrites, ct);
        foreach (var part in parts)
        {
            var idBien = await EcrireBienAsync(geste, idInscription, ++ordreBien, part.Description, CategoriePartsSociales, ct);
            await PersonnesRcs.AjouterRoleAsync(geste, SuretesRcs.PartsNanties, new Dictionary<string, object?>
            {
                ["IdBienGreve"] = idBien, ["IdAdresse"] = part.IdAdresse, ["Siren"] = Vide(part.Siren), ["CodeGreffe"] = part.CodeGreffe,
                ["Denomination"] = part.Denomination, ["FormeJuridique"] = part.Forme, ["Nombre"] = part.Nombre,
                ["ValeurNominale"] = part.ValeurNominale, ["Monnaie"] = Vide(part.Monnaie), ["Numeros"] = part.Numeros, ["EstCreancierAgree"] = part.CreancierAgree,
            }, ct);
        }
        // Le débiteur HORS RCS nouveau : son adresse et son entreprise du répertoire, sans dossier RCS, écrites avant la partie qui la
        // désigne (DebiteurEnd.Sauve sauve l'entreprise puis son identifiant, DebiteurEnd.cs:440-456).
        int? idEntrepriseCreee = null;
        if (deb.Nouveau)
        {
            deb = await CreerDebiteurAsync(geste, deb, adressesEcrites, ct);
            idEntrepriseCreee = deb.IdEntreprise;
        }

        // Les DÉBITEURS, dans l'ordre (Inscription.cs:1803-1838 : 1, 2...), écrits à la validation seule ; d'un nantissement de parts (NP), la société ÉMETTRICE, la
        // première dont les parts sont nanties (FT 17851, Inscription.cs:1815-1833, qui la réécrivait à chaque débiteur).
        var debiteurs = new List<DossierDebiteur> { deb };
        foreach (var autre in autresDebiteurs) debiteurs.Add(autre.Dossier.Nouveau ? await CreerDebiteurAsync(geste, autre.Dossier, adressesEcrites, ct) : autre.Dossier);
        var idsDebiteurs = new List<int>();
        for (var i = 0; i < debiteurs.Count; i++)
            idsDebiteurs.Add(await EcrireDebiteurAsync(geste, idInscription, i + 1, debiteurs[i] with { Copropriete = PartDe(bateau, debiteurs[i])?.Id }, ct));
        var emettrice = t.Code == TypeNantissementParts ? parts.FirstOrDefault() : null;
        if (emettrice is not null)
            await EcrireEmettriceAsync(geste, idInscription, emettrice.Siren, emettrice.Denomination, emettrice.IdDossier, ct);
        var idDebiteurEnd = idsDebiteurs[0];
        // L'acteur de l'inscription (Inscription.Sauve, Inscription.cs:1864-1873), avec son adresse.
        if (acteur is not null) await EcrireActeurAsync(geste, idInscription, acteur, adressesEcrites, ct);
        // Les ACTES de l'inscription (Inscription.cs:1793-1800), écrits avec elle : ceux projetés des pièces RSM d'abord, puis l'acte de l'étape
        // et les actes suivants (PROC_CINS._ReconcilierActesRsm, PROC_CINS.cs:528-545 : les actes sans pièce sont gardés en fin de liste).
        foreach (var a in actesProjetes.Concat(acte is null ? [] : [acte]).Concat(autresActes))
            await EcrireActeAsync(geste, idInscription, a, ct);
        var idFormalite = await SuretesRcs.AjouterFormaliteAsync(geste, idInscription, SuretesRcs.Inscription, dateInscription, registre, ct);

        // Une hypothèque maritime est à créer au portail des sûretés mobilières.
        await EtatMaritimeV2.NouvelleAsync(geste, idInscription, t.Code, dateInscription, ct);

        // Le renouvellement (en-tête) : la mention REN2 de la nouvelle, puis l'ancienne non renouvelable, radiée, et sa mention REN1.
        if (precedente is not null)
        {
            var refusMention = await MentionRenouvellementAsync(geste, idInscription, "REN2",
                $"Cette inscription renouvelle celle prise le {FormeLigne.Date(precedente.DateInscription)} sous le numéro {precedente.Numero}", dateInscription, ct);
            if (refusMention is not null) return IssueGeste.Refuser(refusMention);
            await SuretesRcs.ToucherAsync(geste, precedente.Id, ct, nonRenouvelable: true);
            await SuretesRcs.AjouterFormaliteAsync(geste, precedente.Id, SuretesRcs.Radiation, null, precedente.Registre, ct, effet: dateInscription);
            refusMention = await MentionRenouvellementAsync(geste, precedente.Id, "REN1",
                $"Cette inscription est renouvelée par celle prise le {FormeLigne.Date(dateInscription)} sous le numéro {numeroInscription}", dateInscription, ct);
            if (refusMention is not null) return IssueGeste.Refuser(refusMention);
        }

        // La mention saisie avec l'inscription (RIG v2 : Inscription.Sauve, région MENTIONS MARGINALES, Inscription.cs:1844 ; la formalité de chaque mention
        // neuve, OPEGS_MENTION_MARGINALE.cs:150-168). Sa date, saisie ou vide : la date de travail WINS ; son numéro de registre EAR de l'année ; sa formalité
        // à la date de travail ; « ne pas éditer dans le certificat » décoché, comme l'écran des mentions en marge (EcrivainMentionsEnMarge). Le commentaire :
        // une note à la date de l'inscription, publiable si la case l'est (région COMMENTAIRES, Inscription.cs:1883 ; OPE_COMMENTAIRE.cs:30).
        // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : Inscription.cs:1844 et :1883 écrivent la mention et la note avec l'inscription.
        if (mention is { Type: not null, Texte: not null })
        {
            var dateDeTravail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
            var dateMention = mention.Date ?? dateDeTravail;
            var (registreMention, refusRegistreMention) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, dateMention.Year, ct);
            if (registreMention is null) return IssueGeste.Refuser(refusRegistreMention!);
            await SuretesRcs.AjouterFormaliteAsync(geste, idInscription, SuretesRcs.Mention, dateDeTravail, registreMention, ct, dateMention, mention.Texte, mention.Type);
        }
        if (mention?.Commentaire is { } texteCommentaire)
            await geste.InsererAsync("rcs.Note", "Id", new Dictionary<string, object?>
            {
                ["IdSurete"] = idInscription, ["EcriteLe"] = dateInscription, ["Texte"] = texteCommentaire, ["EstDiffusable"] = mention.Publiable,
            }, ct);

        // La demande CINS validée (PROC_CINS.cs:205-213) et ce que Demande.CreateDemande écrit avec elle ; la demande en réclamation reprise
        // (sa réponse) : validée, plus en cours, la date de réception sur son dernier détail et ses motifs survenus.
        CreationV2.DemandeCreee demande;
        string? reponseRsm = null;
        if (reclamee is not null)
        {
            demande = new CreationV2.DemandeCreee(reclamee.Id, reclamee.Numero, reclamee.IdAffaire);
            await geste.EcrireAsync("UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0 WHERE Id = @id", ct, new SqlParameter("@id", demande.Id));
            await CreationV2.DaterValidationAsync(geste, demande.Id, ct);
            if (await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenement, ct) is { } evenementReclame)
                await ReclamationRefusV2.ReceptionAsync(geste, evenementReclame, reception!.Value, survenus: true, ct);
        }
        else if (rsm is not null)
        {
            // La demande posée par le flux RSM, reprise et validée (son affaire créée si le flux n'en a pas posé) ; sa démat passe EN ATTENTE D'ARCHIVAGE
            // (« 1 ») pour l'EDI sortant ARCHIVAGE_GED_RSM, au moment où le lien vers la formalité est posé (PROC_CINS.cs:264-272).
            var (reprise, refusReprise) = await DepotsRcsV2.ReprendreDemandeAsync(geste, rsm.IdDemande, "V", ct);
            if (reprise is null) return IssueGeste.Refuser(IssueGeste.Champ(Inscription, ChampDemandeRsm, refusReprise!));
            demande = reprise;
            await geste.EcrireAsync("UPDATE v2.DEMAT_RSM SET DMTRSM_ARCHIVAGE_ETAT = '1' WHERE DMTRSM_ID_DMTRSM = @id AND DMTRSM_ARCHIVAGE_ETAT IS NULL", ct,
                new SqlParameter("@id", rsm.IdDemat));
            // La validation part à Infogreffe (PROC_INSCRIPTION_GENERIQUE._PorterLaDecisionVersLEdi, :531-600) : la fin d'échange, avec le dernier détail de
            // l'événement attendu de la demande s'il en a un (une formalité réclamée puis régularisée).
            reponseRsm = await PorterDecisionRsmAsync(geste, rsm, "V", await DernierDetailAsync(geste, demande.Id, ct), ct);
        }
        else
        {
            // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la CINS creee ici posait son arrivee par un appel explicite (bloc
            // « reclamee is null ») ; CreerDemandeAvecArriveeAsync la pose a la creation, dans le meme geste (CreationV2.cs:386).
            // La demande MÈRE du lot : créée par la 1re ligne écrite (CINSM, validée), avant la fille de cette ligne (PROC_CINSM.cs:382-438).
            if (enLot && mere is null)
            {
                var (creeeMere, refusMere) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, CodeDemandeMere, "V", ct);
                if (creeeMere is null) return IssueGeste.Refuser(refusMere!);
                mere = creeeMere;
                mereCreee = true;
                await NommerAffaireAsync(geste, mere, ct);
                // Son nom (PROC_EN_MASSE.SetNomDemande, PROC_EN_MASSE.cs:166-177 ; RIG_DEV D2607900743 « Inscriptions en masse du 20/03/2026 ») : la date de travail.
                // fix-ok: correction (lot 52, 12/12/2026) -- cause mesurée sur la copie de dev : la mère D2634600044 avait un DMND_NOM vide.
                await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = @nom WHERE Id = @id", ct,
                    new SqlParameter("@nom", $"Inscriptions en masse du {FormeLigne.Date(await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct))}"),
                    new SqlParameter("@id", mere.Id));
            }
            // Une ligne de lot n'a pas d'arrivee, la mere porte celle du courrier : 388 filles sur 403 (RIG_DEV, depuis janvier 2025).
            var (creee, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, CodeProcessus, "V", ct, sansArrivee: mere is not null);
            if (creee is null) return IssueGeste.Refuser(refusDemande!);
            demande = creee;
            await NommerAffaireAsync(geste, demande, ct);
            // La fille rattachée à la mère du lot (DMND_ID_DMND_MERE) ; hors lot, la mère est nulle et rien n'est écrit. La mère porte les numéros de ses
            // inscriptions, chacun suivi d'une virgule (PROC_CINSM.DoSauveAfterEtape, :382-388 ; « 2026C000815, » sur D2629200323 de la copie de RIG_DEV).
            if (mere is not null)
            {
                await EditionsV2.LierAsync(geste, demande.Id, mere.Id, [], ct);
                await geste.EcrireAsync("UPDATE rcs.Demande SET Numeros = LEFT(ISNULL(Numeros, '') + @n + ',', 128) WHERE Id = @m", ct,
                    new SqlParameter("@n", numeroInscription), new SqlParameter("@m", mere.Id));
            }
        }
        // Inscription.NomDemandeValidee (Inscription.cs:76-80) : tous les débiteurs, « / » entre eux (DesignationDebiteursSansCivilite, :585-591).
        var nom = $"{designations} ({ProcessusDuType(t.Code)})";
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET NumeroIndicatif = @n, Nom = LEFT(@nom, 255), Numeros = @r, ValideeLe = @maintenant WHERE Id = @id;{DemandesRcs.Lier("IdSurete", "@i", "@id")}{DemandesRcs.Lier("IdFormaliteSurete", "@f", "@id")}
            """, ct, new SqlParameter("@i", idInscription), new SqlParameter("@f", idFormalite), new SqlParameter("@n", numeroInscription),
            new SqlParameter("@nom", nom), new SqlParameter("@r", registre), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
        // Le choix des éditions gardé dans la demande (lot 39 ; SauveEditionsInscription) : chaque débiteur, sa commande d'état et ses types.
        var choixDebiteurs = new List<(int, CommandeSaisie?, string)>
            { (1, commander ? new CommandeSaisie(kbis, certificat, typesSaisis) : null, typesSaisis.Length > 0 ? string.Join(",", typesSaisis) : t.Code) };
        for (var i = 0; i < autresDebiteurs.Count; i++)
            choixDebiteurs.Add((i + 2, autresDebiteurs[i].Commande, autresDebiteurs[i].Commande is { Types.Length: > 0 } cs ? string.Join(",", cs.Types) : t.Code));
        await EcrireTexteParametreAsync(geste, demande.Id, TexteParametre(demandees, !Coche(geste.Valeur(EditionsRcsV2.Etape, SansLettreEnvoi)),
            !Coche(geste.Valeur(EditionsRcsV2.Etape, SansRecepisse)), t.Code, choixDebiteurs, bateau is { CommanderEtat: true }), ct);

        // La facture. Hors lot : celle de la demande (FacturationV2.EcrireAsync). Dans un lot : les frais de la ligne sont TARIFÉS sur la demande
        // mère, sans numéro de facture (FacturationV2.TarifierAsync) ; la dernière ligne du lot (GesteEcran.FinDuLot) écrit la facture unique
        // de la mère avec les frais de toutes les lignes (EcritureFactures.FacturerDemandeAsync, qui prend les articles non facturés de l'affaire).
        // Le client divers proposé à une adresse SAISIE que ce geste vient d'écrire (le créancier, le débiteur hors RCS) la reprend : une seule ADRESSE_BASE.
        if (preparation.Client is { Id: null, Adresse: { } adresseClient } && adressesEcrites.TryGetValue(adresseClient, out var idAdresseClient))
            preparation = preparation with { Client = preparation.Client with { IdAdresseSiege = idAdresseClient } };
        FactureDuGeste facture;
        if (mere is null)
        {
            var (ecrite, idClientCree, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
            if (ecrite is null) return IssueGeste.Refuser(refusEcriture!);
            facture = new FactureDuGeste(ecrite.Facture.Numero, ecrite.Facture.Client, ecrite.Clair(), ecrite.Traces(idClientCree).ToList());
        }
        else
        {
            // Une ligne de lot : l'article du type porte « |N° <inscription> : <débiteurs sur 20 caractères> » (PROC_CINSM.cs:537-538), comme la CINSM
            // D2607900743 de RIG_DEV (« |N° 2026NP00030 : GC and CO (789194990 ») ; la demande de provision, « |N° <inscription> » (:589-597).
            preparation = preparation with
            {
                Lignes = [.. preparation.Lignes.Select(l => l.Composant ? l
                    : l.Commentaire == commentaireDuType ? l with { Commentaire = $"|N° {numeroInscription} : {Gauche(designations, 20)}" }
                    : l.Code == "801" && l.Commentaire == CommentaireProvision ? l with { Commentaire = $"{CommentaireProvision}{numeroInscription}" } : l)],
            };
            var (tarif, _) = await FacturationV2.TarifierAsync(geste, preparation,
                new FacturationV2.DemandeAFacturer(mere.Id, mere.Numero, mere.IdAffaire), ct);
            var clientDuLot = await ClientDuLotAsync(geste, mere.Numero, ct) ?? preparation.Client.Id ?? 0;
            var traces = new List<TraceGeste>
            {
                new TraceGeste("demande", $"les frais tarifés sur la demande mère {mere.Numero}", mere.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                    new { Tarifes = tarif.Articles.Select(a => a.Code), Demande = demande.Numero }),
            };
            if (geste.Demande.FinDuLot)
            {
                // La dernière ligne du lot : ses articles regroupés comme RIG v2 (RegrouperArticlesDuLotAsync), puis la facture UNIQUE du lot, sur la demande
                // mère, avec les frais tarifés de toutes ses lignes.
                var regroupes = await RegrouperArticlesDuLotAsync(geste, mere, dateInscription, ct);
                var (unique, refusUnique) = await EcritureFactures.FacturerDemandeAsync(geste, mere.Numero, ct);
                if (unique is null) return IssueGeste.Refuser(refusUnique!);
                facture = new FactureDuGeste(unique.Numero, unique.Client,
                    $"facture unique du lot n°{unique.Numero} de {CriteresConsultation.Euros(unique.Ttc)} TTC (dont TVA {CriteresConsultation.Euros(unique.Tva)}) " +
                    $"pour {await FacturationV2.NomClientAsync(geste, unique.Client, ct)}, ses frais tarifés sur la demande mère {mere.Numero}{regroupes}", [.. traces, EcritureFactures.Trace(unique)]);
            }
            else
                facture = new FactureDuGeste(null, clientDuLot, $"frais tarifés sur la demande mère du lot {mere.Numero} ({tarif.Clair()}) : " +
                                                                 "la facture unique du lot se fera à sa dernière ligne écrite, quand plus aucune ligne n'est à corriger", traces);
        }

        // La commande d'état d'endettement (PROC_CINS.cs:293-311) : une ligne par débiteur commandé -- le premier par l'étape « Commande d'état », les suivants
        // par leur ligne --, EN ATTENTE, avec sa facture et son inscription ; une fois, la pseudo-variable DATE_CERTIFICAT, la date de l'inscription (:284-288).
        var commandes = new List<(DossierDebiteur Debiteur, int IdDebiteurEnd, CommandeSaisie Commande)>();
        if (commander) commandes.Add((deb, idDebiteurEnd, new CommandeSaisie(kbis, certificat, typesSaisis)));
        for (var i = 0; i < autresDebiteurs.Count; i++)
            if (autresDebiteurs[i].Commande is { } commandeSuivante) commandes.Add((debiteurs[i + 1], idsDebiteurs[i + 1], commandeSuivante));
        var commandesEcrites = new List<TraceGeste>();
        if (commandes.Count > 0 || bateau is { CommanderEtat: true })
            await geste.InsererAsync("v2.PSEUDO_VARIABLE", "PSDVR_CPT", new Dictionary<string, object?>
            {
                ["PSDVR_ID_DEMANDE"] = demande.Id, ["PSDVR_NOM_VARIABLE"] = "DATE_CERTIFICAT",
                ["PSDVR_VALEUR_VARIABLE"] = dateInscription.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            }, ct);
        foreach (var (debiteurCommande, idDebiteurCommande, c) in commandes)
        {
            var idCommande = await geste.InsererAsync("rcs.CommandeEtatSurete", "Id", new Dictionary<string, object?>
            {
                ["IdDemande"] = demande.Id, ["TypesSurete"] = c.Types.Length > 0 ? string.Join(",", c.Types) : t.Code, ["AvecKbis"] = c.Kbis,
                ["AvecCertificatNonFaillite"] = c.Certificat, ["Etat"] = EtatEnAttente, ["Objet"] = "Entreprise", ["IdIdentite"] = debiteurCommande.IdEntreprise,
                ["IdPartieSurete"] = idDebiteurCommande, ["IdSurete"] = idInscription, ["NumeroFacture"] = facture.Numero,
            }, ct);
            commandesEcrites.Add(new TraceGeste("dossier", $"la commande d'état d'endettement de {debiteurCommande.Designation}", idCommande.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Kbis = c.Kbis, CertificatNonFaillite = c.Certificat, Facture = facture.Numero, Etat = "En attente" }));
        }
        if (bateau is { CommanderEtat: true }) commandesEcrites.Add(await CommanderEtatNavireAsync(geste, bateau, demande.Id, idInscription, t.Code, facture.Numero, ct));
        // Le rang, les parametres et l'envoi au poste de chaque edition, comme RIG v2 les pose (CINS et CINSM de RIG_DEV depuis janvier 2025, 8 386 editions sur 8 398). Dans un lot, trois rangs
        // par inscription : la lettre 1, la 1re inscription a partir de 3, la 2e a partir de 6, la facture apres la derniere.
        var rangDansLeLot = mere is null ? 0 : await RangDansLeLotAsync(geste, mere.Id, ct);
        var editions = await DemandeInscriptionV2.EcrireEditionsAsync(geste, Prevues(demande.Id, mere?.Id ?? 0, idInscription, numeroInscription,
            await DestinataireAsync(geste, facture.Client, ct)), parametres, demande.Numero, ct, mere is null ? null : (p, n) =>
                p.IdDemande != mere.Id ? (3 * rangDansLeLot + n - (premiereDuLot ? 1 : 0), demande.Numero) : (p.Parametre == "LOT2_FACTURE" ? 3 * (rangDansLeLot + 1) : 1, mere.Numero));

        var idTexte = demande.Id.ToString(CultureInfo.InvariantCulture);
        var nomsCreanciers = string.Join(", ", creanciers.Select(c => c.Nom));
        var nombreActes = actesProjetes.Count + (acte is null ? 0 : 1) + autresActes.Count;
        var message = $"Inscription {numeroInscription} ({t.Libelle}) du {FormeLigne.Date(dateInscription)} enregistrée sur {string.Join(", ", debiteurs.Select(d => d.Designation))} " +
                      (bateau is null ? "" : $"pour le {(TypesNavire.Contains(t.Code) ? "navire" : "bateau")} {bateau.Nom} ({bateau.Numero}) ") +
                      $"{(creanciers.Count > 0 ? $"au profit de {nomsCreanciers} " : "")}(registre {registre}{(peremption is { } p ? $", péremption le {FormeLigne.Date(p)}" : "")}) ; demande {demande.Numero} validée" +
                      (reclamee is null ? "" : $", réponse à la réclamation reçue le {FormeLigne.Date(reception!.Value)}") +
                      (rsm is null ? "" : $", formalité RSM reprise ({actesProjetes.Count} acte{(actesProjetes.Count > 1 ? "s" : "")} de ses pièces), en attente d'archivage, {reponseRsm}") +
                      (nombreActes > 1 ? $" ; {nombreActes} actes d'endettement" : "") +
                      (parts.Count == 0 ? "" : $" ; parts nanties de {string.Join(", ", parts.Select(x => x.Denomination))}" +
                                               (emettrice is null ? "" : $", émettrice de chaque débiteur")) +
                      (precedente is null ? "" : $" ; elle renouvelle l'inscription {precedente.Numero}, radiée le {FormeLigne.Date(dateInscription)} et devenue non " +
                                                 "renouvelable, une mention en marge sur chacune") +
                      $" ; {facture.Message} ; {EditionsRcsV2.Message(editions)}" +
                      (commandes.Count == 0 ? "" : $" ; {(commandes.Count > 1 ? $"{commandes.Count} certificats d'endettement commandés" : "certificat d'endettement commandé")}, en attente de traitement") +
                      (bateau is { CommanderEtat: true } ? " ; état des inscriptions du navire commandé, en attente de traitement" : "") +
                      $".{avisPoids}{avisCertificat}{avisPeremption}";
        var repris = reclamee is not null || rsm is not null;
        return await AvecEditionsAsync(geste, demande.Id, ct, new IssueGeste.Fait(message,
            [new TraceGeste("dossier", $"l'inscription {numeroInscription} ({t.Code}) de {deb.Designation}", idInscription.ToString(CultureInfo.InvariantCulture), "a cree",
                null, new { Inscription = numeroInscription, Type = t.Code, Registre = registre, Date = FormeLigne.Date(dateInscription), Debiteur = deb.NumeroGestion,
                            Creancier = nomCreancier, Montant = montant, Demande = demande.Numero, Creanciers = creanciers.Count, Debiteurs = debiteurs.Count,
                            Actes = nombreActes, Parts = parts.Count }),
             new TraceGeste("dossier", $"la demande CINS {demande.Numero}", idTexte, repris ? "a modifie" : "a cree",
                 reclamee is not null ? new { Etat = "Réclamation" } : rsm is not null ? new { Etat = "Reçue par le flux RSM" } : null,
                 new { Etat = "Validée", Nom = nom, Facture = facture.Numero }),
             .. (precedente is null ? Array.Empty<TraceGeste>() :
                 [new TraceGeste("dossier", $"l'inscription {precedente.Numero} ({precedente.Type})", precedente.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                     new { Renouvelable = true }, new { Renouvelable = false, Radiee = FormeLigne.Date(dateInscription), RenouveleePar = numeroInscription })]),
             .. (idEntrepriseCreee is { } entrepriseCree
                 ? new[] { new TraceGeste("dossier", $"le débiteur hors RCS {deb.Designation}", entrepriseCree.ToString(CultureInfo.InvariantCulture), "a cree",
                     null, new { Denomination = deb.Denomination, Siren = Vide(deb.Siren) }) }
                 : Array.Empty<TraceGeste>()),
             .. commandesEcrites,
             .. facture.Traces,
             // La mère du lot, quand cette ligne l'a créée : son identifiant de lot au journal, que les lignes suivantes retrouvent (MereDuLotAsync).
             .. (mereCreee && mere is not null
                 ? new[] { new TraceGeste("demande", $"la demande mère du lot {mere.Numero}", mere.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                     new { IdentifiantLot = geste.Demande.Lot, IdDemandeLot = mere.Id, Demande = mere.Numero }) }
                 : Array.Empty<TraceGeste>()),
             .. EditionsRcsV2.Traces(editions)],
            [idTexte]));
    }

    /// <summary>Le libelle de l'affaire que RIG v2 ouvre avec la demande : « Affaire créée le JJ-MM-AAAA » (2 212 des 2 215 CINS validees depuis janvier 2025, RIG_DEV).</summary>
    private static async Task NommerAffaireAsync(GesteEnCours geste, CreationV2.DemandeCreee demande, CancellationToken ct)
        => await geste.EcrireAsync("UPDATE rcs.Affaire SET Libelle = @l WHERE Id = @a AND NULLIF(Libelle, '') IS NULL", ct,
            new SqlParameter("@l", $"Affaire créée le {geste.Maintenant:dd-MM-yyyy}"), new SqlParameter("@a", demande.IdAffaire));

    /// <summary>Le rang de l'inscription du geste dans son lot : les filles de la mere, celle-ci comprise.</summary>
    private static async Task<int> RangDansLeLotAsync(GesteEnCours geste, int idMere, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.DemandeLiee WHERE IdDemandeMere = @m", ct, new SqlParameter("@m", idMere));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 1;
    }

    // ------------------------------------------------------------ LA RÉCLAMATION ET LE REFUS (en-tête)

    // fix-ok: extension (lot 38, 09/12/2026) -- cause mesurée : ETP_FACTU_INS.DoDoitEtreTraitee (:197-203) traite l'étape de facturation pour une réclamation, un
    // refus ou une attente, et sa liste de clients propose le créancier ou le débiteur (:174-182) ; la V3 exigeait l'abrégé. Le client proposé arrive ici.
    private static async Task<IssueGeste> ReclamerOuRefuserAsync(GesteEnCours geste, DossierDebiteur deb, TypeLu t, DateTime dateInscription,
        ReclamationRefusV2.MotifSaisi motif, bool recommande, DateTime? reception, DemandeReclamee? reclamee, FacturationV2.ClientChoisi? clientPropose,
        DemandeRsm? rsm, CancellationToken ct)
    {
        var decision = ReclamationRefusV2.Decision(geste);
        var (refus, attente) = (decision == ReclamationRefusV2.Refuser, decision == ReclamationRefusV2.Attendre);
        var etat = refus ? "O" : attente ? "W" : "N";
        var dateTravail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        var designation = deb.Designation.Length > 100 ? deb.Designation[..100] : deb.Designation;

        // Un refus est facturé (24-PNRET en recommandé, sinon les frais saisis) ; une réclamation ne l'est pas, son client reçoit la lettre.
        FacturationV2.Preparation? facturation = null;
        FacturationV2.ClientChoisi? client = null;
        if (refus)
        {
            List<FacturationV2.ArticleDemande> articles = recommande ? [new("24-PNRET", 1, $"|N°  : {designation}")] : [];
            var (preparee, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, dateTravail, false, ct, clientPropose: clientPropose,
                clientParDefaut: rsm?.IdCompteDeclarant);
            if (preparee is null) return refusFacture!;
            facturation = preparee;
        }
        else
        {
            if (SaisiesFacture.FirstOrDefault(c => CreationV2.Saisi(geste, FacturationV2.Etape, c).Length > 0) is { } champFacture)
                return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, champFacture,
                    $"{(attente ? "Une mise en attente" : "Une réclamation")} d'inscription n'est pas facturée : seul le client à facturer sert, sa lettre lui est adressée."));
            var (lu, _, refusClient) = await FacturationV2.ClientsAsync(geste, null, CodeProcessus, ct, clientPropose, rsm?.IdCompteDeclarant);
            if (lu is null) return refusClient!;
            client = lu;
        }

        // Les éditions et leurs paramètres, lus avant toute écriture.
        if (recommande && !await DemandeClotureeV2.TableAsync(geste, "v2.LETTRE_RECOMMANDEE", ct))
            return IssueGeste.Refuser(IssueGeste.Champ(EditionsRcsV2.Etape, SansLettreRecommandee,
                $"La base du greffe n'a pas la table des lettres recommandées (LETTRE_RECOMMANDEE) : cochez « {SansLettreRecommandee} » pour refuser sans elle."));
        var initiales = await FacturationV2.ReglageAsync(geste, "INITIALES_LRAR_INSCRIPTIONS", ct) == "1";
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, string numeroDemande, EditionsRcsV2.Destinataire? destinataire)
        {
            const EditionsRcsV2.TypeEdition immediat = EditionsRcsV2.TypeEdition.Immediat;
            yield return new(SansLettreDecision, refus ? "LOT2_REFUS_INS" : attente ? "LOT2_ATTENTE_INS" : "LOT2_RECLAM_INS", idDemande, immediat, Inscriptions, destinataire) { Source = SourceInscription };
            if (refus && recommande)
            {
                var deno = Gauche(destinataire?.Designation ?? "", 70);
                yield return new(SansLettreRecommandee, "LRAR_RCS", idDemande, immediat, deno, destinataire)
                {
                    SourceDemande = true,
                    LettreRecommandee = new Dictionary<string, object?>
                    {
                        ["LTREC_DATE"] = geste.Maintenant.Date, ["LTREC_DENOMINATION"] = deno, ["LTREC_REFERENCES_1"] = null,
                        ["LTREC_REFERENCES_2"] = ReferenceAgent(geste, initiales), ["LTREC_REFERENCES_3"] = Gauche(numeroDemande, 15),
                        ["LTREC_AVEC_ACCUSE_RECEPTION"] = true, ["LTREC_TAUX_RECOMMANDATION"] = "R1", ["LTREC_LETTRE"] = true,
                    },
                };
            }
            if (refus) yield return new(SansFacture, "LOT2_FACTURE", idDemande, immediat, Inscriptions, destinataire) { Source = AucuneSource };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, "", null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Écritures (aucun contrôle après).
        CreationV2.DemandeCreee demande;
        if (reclamee is not null) demande = new CreationV2.DemandeCreee(reclamee.Id, reclamee.Numero, reclamee.IdAffaire);
        else if (rsm is not null)
        {
            // La demande posée par le flux RSM, reprise dans l'état de la décision (comme sa validation, plus haut).
            var (reprise, refusReprise) = await DepotsRcsV2.ReprendreDemandeAsync(geste, rsm.IdDemande, etat, ct);
            if (reprise is null) return IssueGeste.Refuser(IssueGeste.Champ(Inscription, ChampDemandeRsm, refusReprise!));
            demande = reprise;
        }
        else
        {
            var (creee, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, CodeProcessus, etat, ct);
            if (creee is null) return IssueGeste.Refuser(refusDemande!);
            demande = creee;
            await NommerAffaireAsync(geste, demande, ct);
        }
        // Le nom de la demande (PROC_CINS.DoSauveAfterEtape, FT 17210, :259-265) : une réclamation ou un refus AJOUTE « à l'encontre de <débiteur> <SIREN> » au nom
        // qu'elle porte -- Inscription.NomDemande pour une demande neuve (Inscription.cs:65-69, posé au chargement, :137-140), son nom d'origine pour une demande
        // reprise (une formalité RSM, une demande déjà réclamée : D2632400080 de la copie de RIG_DEV, « Demat RSM IN26SP00000001 (...) à l'encontre de A.R.F TEST
        // 482974078 ») -- et pose le SIREN en numéro indicatif. Une mise en attente ne touche ni l'un ni l'autre ; la V3 y pose quand même le SIREN, par lequel la
        // réponse à l'attente retrouve sa demande (ReclameeAsync ; RIG v2 la rouvre depuis l'onglet des demandes).
        // fix-ok: correction (lot 52, 12/12/2026) -- cause mesurée sur la copie de dev : la V3 REMPLAÇAIT le nom, y compris celui de la formalité RSM D2632400081.
        var denomination = deb.Denomination.Length > 0 ? deb.Denomination : $"{deb.Patronyme} {deb.Prenom}".Trim();
        var nomNeuf = $"Inscription de type {t.Code} ({ProcessusDuType(t.Code)}) en date du {FormeLigne.Date(dateInscription)}";
        var suffixe = attente ? "" : $" à l'encontre de {denomination} {deb.Siren}";
        var demandeReprise = reclamee is not null || rsm is not null;
        await geste.EcrireAsync("""
            UPDATE rcs.Demande SET Etat = @etat, EstEnCours = 0,
                Nom = LEFT(CASE WHEN @reprise = 1 THEN ISNULL(Nom, '') ELSE @neuf END + @suffixe, 255), NumeroIndicatif = NULLIF(@siren, ''),
                ValideeLe = @maintenant
            WHERE Id = @id
            """, ct, new SqlParameter("@etat", etat), new SqlParameter("@reprise", demandeReprise), new SqlParameter("@neuf", nomNeuf),
            new SqlParameter("@suffixe", suffixe), new SqlParameter("@siren", deb.Siren), new SqlParameter("@maintenant", geste.Maintenant),
            new SqlParameter("@id", demande.Id));
        // Le choix des éditions gardé dans la demande, à toute décision (lot 39 ; SauveEditionsInscription, PROC_INSCRIPTION_GENERIQUE.cs:737-742) : aucune
        // édition sur demande, le débiteur sans commande (une commande ne se passe qu'à la validation).
        await EcrireTexteParametreAsync(geste, demande.Id, TexteParametre(EditionsDemandees.Aucune, !Coche(geste.Valeur(EditionsRcsV2.Etape, SansLettreEnvoi)),
            !Coche(geste.Valeur(EditionsRcsV2.Etape, SansRecepisse)), t.Code, [(1, null, "")]), ct);
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, demande.Id, TypeEvenement, etat, motif, reception, ct);
        var retourner = refus ? await ReclamationRefusV2.RetournerAsync(geste, demande.Id, dateTravail, ct) : null;
        // La décision part à Infogreffe (PROC_INSCRIPTION_GENERIQUE._PorterLaDecisionVersLEdi, :531-600) : sa réclamation, son attente ou la fin d'échange.
        var reponseRsm = rsm is null ? null : await PorterDecisionRsmAsync(geste, rsm, etat, ecrite.IdDetail, ct);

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
        var editions = await DemandeInscriptionV2.EcrireEditionsAsync(geste, Prevues(demande.Id, demande.Numero, await DestinataireAsync(geste, idClient, ct)), parametres, demande.Numero, ct);

        var quoi = refus ? "Refus" : attente ? "Mise en attente" : "Réclamation";
        var idTexte = demande.Id.ToString(CultureInfo.InvariantCulture);
        var message = $"{quoi} de l'inscription ({t.Libelle}) sur {deb.Designation} {(refus ? "enregistré" : "enregistrée")}, demande {demande.Numero}, " +
                      $"motif {motif.Code} : {motif.Texte}" + (reclamee is null ? "" : $" ; réponse à la réclamation reçue le {FormeLigne.Date(reception!.Value)}") +
                      (rsm is null ? "" : $" ; formalité RSM {rsm.Numero} : {reponseRsm}") +
                      (facture is null ? " ; non facturée" : $" ; {facture.Clair()}") + $" ; {EditionsRcsV2.Message(editions)}.";
        return await AvecEditionsAsync(geste, demande.Id, ct, new IssueGeste.Fait(message,
            [new TraceGeste("dossier", $"{(refus ? "le refus" : attente ? "la mise en attente" : "la réclamation")} de l'inscription de {deb.Designation} (demande CINS {demande.Numero})", idTexte,
                reclamee is null ? "a cree" : "a modifie", reclamee is null ? null : new { Etat = "Réclamation" },
                new { Etat = refus ? "Refus" : attente ? "Mise en attente" : "Réclamation", Motif = $"{motif.Code} : {motif.Texte}", Evenement = TypeEvenement, Detail = ecrite.IdDetail,
                      Retourner = retourner, Recommande = recommande ? "oui" : "non" }),
             .. (facture?.Traces(idClientCree) ?? []),
             .. EditionsRcsV2.Traces(editions)],
            [idTexte]));
    }

    /// <summary>La demande CINS en réclamation ou en attente du débiteur (la dernière) : son numéro indicatif est le SIREN (PROC_CINS.cs:202) ; null sans SIREN.
    /// Une mise en attente se répond comme une réclamation (même règle que EcrivainImmatriculation.cs:67).</summary>
    private static async Task<DemandeReclamee?> ReclameeAsync(GesteEnCours geste, DossierDebiteur deb, CancellationToken ct)
    {
        if (deb.Siren.Length == 0) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Id AS DMND_ID_DMND, NumeroDemande AS DMND_NUM_DEMANDE, IdAffaire AS DMND_ID_AFFRE FROM rcs.Demande
            WHERE CodeFonction = @p AND Etat IN ('N', 'W') AND NumeroIndicatif = @s ORDER BY Id DESC
            """, ct, new SqlParameter("@p", CodeProcessus), new SqlParameter("@s", deb.Siren));
        return await r.ReadAsync(ct) && r["DMND_ID_AFFRE"] is int affaire
            ? new DemandeReclamee(r.GetInt32(0), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), affaire) : null;
    }

    /// <summary>Le destinataire des éditions : le client facturé (DestinataireFacturation), sans INFO_DESTINATAIRE -- RIG v2 n'en écrit pas
    /// pour une inscription (_AddDestinataire, PROC_INSCRIPTION_GENERIQUE.cs:526-536 ; DMNED_ID_INFDS vide dans RIG_DEV) : son adresse n'est
    /// pas passée, son bloc si.</summary>
    internal static async Task<EditionsRcsV2.Destinataire?> DestinataireAsync(GesteEnCours geste, int idClient, CancellationToken ct)
        => await EditionsRcsV2.DestinataireAsync(geste, idClient, null, ct) is { } d ? d with { IdAdresse = null } : null;

    /// <summary>LTREC_REFERENCES_2 (DoGenererLettreRecommandee, PROC_INSCRIPTION_GENERIQUE.cs:700-706) : l'agent, ou ses initiales si le greffe
    /// le règle (INITIALES_LRAR_INSCRIPTIONS) ou si son nom dépasse 15 caractères -- UTLST_INITIALES n'est pas dans soc.Compte, la V3 prend la
    /// première lettre de chaque mot, comme EcrivainComptesAnnuels.</summary>
    internal static string ReferenceAgent(GesteEnCours geste, bool initiales)
    {
        var agent = geste.Agent.NomAffiche.Trim();
        return !initiales && agent.Length <= 15 ? agent
            : string.Concat(agent.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => char.ToUpperInvariant(m[0])));
    }

    /// <summary>Le geste fait, avec les éditions que sa demande a mises dans la file (ResultatGeste.Editions, lot 5 : le tableau des éditions).</summary>
    internal static async Task<IssueGeste> AvecEditionsAsync(GesteEnCours geste, int idDemande, CancellationToken ct, IssueGeste issue)
        => issue is IssueGeste.Fait fait ? fait with { Editions = await EditionsV2.DuGesteAsync(geste, [idDemande], ct) } : issue;

    private static bool Coche(string? valeur) => valeur?.Trim() is "true" or "1" or "oui" or "Oui";

    private static string Gauche(string texte, int longueur) => texte.Length > longueur ? texte[..longueur] : texte;

    /// <summary>La facture d'un geste, telle que son message, ses traces et son client la donnent : celle de la demande (hors lot), celle du lot
    /// (la dernière ligne du lot, sur la demande mère), ou une ligne TARIFÉE sans numéro de facture (Numero null).</summary>
    private sealed record FactureDuGeste(string? Numero, int Client, string Message, IReadOnlyList<TraceGeste> Traces);

    /// <summary>Le warrant saisi (RIG v2 : la table WARRANT, RigBaseGreffe/GREFFE/WARRANT.cs ; écrit par Inscription.Sauve, Inscription.cs:1876-1881).
    /// Qualite : sa valeur de WARRAN_QUALITE_DEBITEUR (« » sans qualité). Les « » des champs texte sont absents (Vide à l'écriture).</summary>
    internal sealed record WarrantSaisi(string Qualite, bool Avis, DateTime? EnvoiLrar, DateTime? Opposition, bool NumOrdre, bool Dispense, bool Garde,
                                       bool Interdiction, bool Transfert, string NumInitial, DateTime? DateInitial, string LieuInitial);

    /// <summary>Le libellé saisi de la qualité du débiteur -> sa valeur de WARRAN_QUALITE_DEBITEUR (Warrant.QualitesDebiteur, Warrant.cs:12-33).</summary>
    internal static readonly IReadOnlyDictionary<string, string> QualitesWarrant = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Propriétaire usufruitier"] = "PROPRIETAIRE", ["Locataire sans avis au propriétaire"] = "LOCAT_SANS_AVIS",
        ["Locataire avec avis au propriétaire"] = "LOCAT_AVEC_AVIS",
    };

    /// <summary>Le warrant de la saisie, lu et contrôlé AVANT toute écriture. Null quand il n'y en a pas : le type n'a pas l'étape (EtatWarrant non
    /// visible), ou la décision (réclamer, mettre en attente, refuser) n'enregistre pas l'inscription (RIG v2 : DMND_ID_INSCR vide). Un type à warrant
    /// sans saisie reçoit sa ligne vide, comme RIG v2 (OPE_WARRANT créé à l'ouverture de l'étape, OPEG_INSCRIPTION.cs:335-339).</summary>
    private static WarrantSaisi? LireWarrant(GesteEnCours geste, bool decision, bool visible, List<ChampEnErreur> erreurs)
    {
        string Saisi(string champ) => CreationV2.Saisi(geste, SectionWarrant, champ);
        var qualiteSaisie = Saisi(ChampQualiteDebiteur);
        var avis = Coche(Saisi(ChampAvisProprietaire));
        var lrar = Saisi(ChampDateLrarAvis);
        var opposition = Saisi(ChampDateOpposition);
        var numOrdre = Coche(Saisi(ChampNumOrdreAvis));
        var dispense = Coche(Saisi(ChampDispense));
        var garde = Coche(Saisi(ChampGarde));
        var interdiction = Coche(Saisi(ChampInterdiction));
        var transfert = Coche(Saisi(ChampTransfert));
        var numInitial = Saisi(ChampNumInitial);
        var dateInitial = Saisi(ChampDateInitial);
        var lieuInitial = Saisi(ChampLieuInitial);
        // Le premier champ saisi : c'est lui qui passe en rouge quand le warrant n'a pas à s'écrire.
        var premier = new (string Champ, bool Saisi)[]
        {
            (ChampQualiteDebiteur, qualiteSaisie.Length > 0), (ChampAvisProprietaire, avis), (ChampDateLrarAvis, lrar.Length > 0),
            (ChampDateOpposition, opposition.Length > 0), (ChampNumOrdreAvis, numOrdre), (ChampDispense, dispense), (ChampGarde, garde),
            (ChampInterdiction, interdiction), (ChampTransfert, transfert), (ChampNumInitial, numInitial.Length > 0),
            (ChampDateInitial, dateInitial.Length > 0), (ChampLieuInitial, lieuInitial.Length > 0),
        }.FirstOrDefault(c => c.Saisi).Champ;
        if (decision)
        {
            if (premier is not null)
                erreurs.Add(IssueGeste.Champ(SectionWarrant, premier, $"« {premier} » : un warrant ne se saisit qu'à la validation de l'inscription ; " +
                    "une réclamation, une mise en attente ou un refus n'enregistre pas l'inscription."));
            return null;
        }
        if (!visible)
        {
            if (premier is not null)
                erreurs.Add(IssueGeste.Champ(SectionWarrant, premier, $"« {premier} » ne se saisit que pour un type d'inscription à warrant : videz cette section."));
            return null;
        }

        var qualite = "";
        if (qualiteSaisie.Length > 0)
        {
            if (QualitesWarrant.TryGetValue(qualiteSaisie, out var valeur)) qualite = valeur;
            else erreurs.Add(IssueGeste.Champ(SectionWarrant, ChampQualiteDebiteur, $"« {qualiteSaisie} » n'est pas une qualité du débiteur du warrant."));
        }
        // L'avis au propriétaire et sa LRAR ne valent que pour un locataire avec avis (OPE_WARRANT.cs:86-90).
        if (qualite != "LOCAT_AVEC_AVIS")
            foreach (var (champ, saisi) in new[] { (ChampAvisProprietaire, avis), (ChampDateLrarAvis, lrar.Length > 0), (ChampDateOpposition, opposition.Length > 0) })
                if (saisi)
                    erreurs.Add(IssueGeste.Champ(SectionWarrant, champ, $"« {champ} » ne se saisit que pour un locataire avec avis au propriétaire " +
                        "(qualité « Locataire avec avis au propriétaire »)."));
        // L'inscription initiale ne se saisit qu'avec « Par transfert » (OPE_WARRANT.cs:101-105).
        if (!transfert)
            foreach (var (champ, saisi) in new[] { (ChampNumInitial, numInitial.Length > 0), (ChampDateInitial, dateInitial.Length > 0), (ChampLieuInitial, lieuInitial.Length > 0) })
                if (saisi)
                    erreurs.Add(IssueGeste.Champ(SectionWarrant, champ, $"« {champ} » ne se saisit qu'avec « {ChampTransfert} » (l'inscription initiale d'un transfert)."));
        DateTime? envoi = null, opposee = null, initiale = null;
        foreach (var (champ, texte) in new[] { (ChampDateLrarAvis, lrar), (ChampDateOpposition, opposition), (ChampDateInitial, dateInitial) })
        {
            if (texte.Length == 0) continue;
            var date = CreationV2.Date(texte);
            if (date is null) { erreurs.Add(IssueGeste.Champ(SectionWarrant, champ, $"« {champ} » : date illisible ({texte}).")); continue; }
            if (champ == ChampDateLrarAvis) envoi = date;
            else if (champ == ChampDateOpposition) opposee = date;
            else initiale = date;
        }
        // Les longueurs des colonnes : WARRAN_NUM_INITIAL varchar(32), WARRAN_LIEU_INITIAL varchar(128) (WARRANT.cs:95-111).
        if (numInitial.Length > 32) erreurs.Add(IssueGeste.Champ(SectionWarrant, ChampNumInitial, $"« {ChampNumInitial} » : 32 caractères au plus ({numInitial.Length} saisis)."));
        if (lieuInitial.Length > 128) erreurs.Add(IssueGeste.Champ(SectionWarrant, ChampLieuInitial, $"« {ChampLieuInitial} » : 128 caractères au plus ({lieuInitial.Length} saisis)."));
        return new WarrantSaisi(qualite, avis, envoi, opposee, numOrdre, dispense, garde, interdiction, transfert, numInitial, initiale, lieuInitial);
    }

    /// <summary>L'acteur avisé saisi (ACTEUR_INSCRIPTION) : une personne morale (raison sociale, forme) ou physique (civilité, patronyme, prénoms, nom d'usage).</summary>
    private sealed record ActeurSaisi(bool Physique, string Nom, string? Forme, string? Civilite, string? Prenoms, string? NomUsage, string? Siren, string? VilleRcs,
                                      FacturationV2.AdresseSaisie? Adresse, string? NumeroDepot, DateTime? DateDepot);

    /// <summary>
    /// L'ACTEUR AVISÉ (OPEGS_ACTEUR_INSCRIPTION, OPE_ACTEUR_INSCRIPTION), lu et contrôlé AVANT toute écriture ; null sans saisie. Visible selon le paramètre EtatActIns du
    /// type (1 à 4 ; obligatoire à 1 et 3 : GetAffichageIsObligatoire, Inscription.parametre.cs:510-515), et pour un type à warrant seulement d'un LOCATAIRE AVEC AVIS
    /// (OPEGS_ACTEUR_INSCRIPTION.cs:44-56) ; ses zones selon EtatActInsAdresse, EtatActInsDateDepot, EtatActInsNumDepot, EtatActInsSiren, EtatActInsVilleRcs (0 :
    /// masquée, 1 ou 3 : obligatoire). Une personne morale a sa raison sociale et sa forme, une personne physique sa civilité, ses nom, prénoms et nom d'usage
    /// (ultIsPPOrPM, OPE_ACTEUR_INSCRIPTION.cs:76-98). Une réclamation, une attente ou un refus n'enregistre pas l'inscription : l'acteur saisi y est en rouge.
    /// Longueurs : ACTEUR_INSCRIPTION (patronyme et nom d'usage 70, prénoms 64, civilité 7, forme 10, SIREN 10, numéro de dépôt 32).
    /// </summary>
    private static async Task<ActeurSaisi?> LireActeurAsync(GesteEnCours geste, string? type, DateTime date, bool decision, bool warrantVisible, WarrantSaisi? warrant,
                                                            List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        string Saisi(string champ) => CreationV2.Saisi(geste, SectionActeur, champ);
        void Rouge(string champ, string message) => erreurs.Add(IssueGeste.Champ(SectionActeur, champ, message));
        string[] champs = [ChampPersonne, ChampNomActeur, ChampFormeActeur, ChampCiviliteActeur, ChampPrenomsActeur, ChampNomUsageActeur, ChampSirenActeur,
                           ChampVilleRcsActeur, ChampAdresseActeur, ChampCodePostalActeur, ChampVilleActeur, ChampNumeroDepot, ChampDateDepot];
        var premier = champs.FirstOrDefault(c => Saisi(c).Length > 0);
        var etat = type is null ? null : await ParametreAsync(geste, type, "EtatActIns", date, ct);
        var visible = etat is "1" or "2" or "3" or "4" && (!warrantVisible || warrant?.Qualite == "LOCAT_AVEC_AVIS");
        if (premier is null)
        {
            if (!decision && visible && etat is "1" or "3")
                Rouge(ChampNomActeur, "L'acteur avisé est obligatoire pour ce type d'inscription : saisissez sa raison sociale ou son nom.");
            return null;
        }
        if (decision)
        {
            Rouge(premier, $"« {premier} » : l'acteur avisé ne s'enregistre qu'à la validation de l'inscription ; une réclamation, une mise en attente ou un refus " +
                           "n'enregistre pas l'inscription.");
            return null;
        }
        if (type is not null && !visible)
        {
            Rouge(premier, warrantVisible && etat is "1" or "2" or "3" or "4"
                ? $"« {premier} » : l'acteur avisé d'un warrant est le propriétaire avisé d'un locataire avec avis : choisissez la " +
                  "qualité « Locataire avec avis au propriétaire » ou videz cette section."
                : $"« {premier} » : ce type d'inscription n'a pas d'acteur avisé : videz cette section.");
            return null;
        }
        var physique = Saisi(ChampPersonne) == PersonnePhysique;
        if (Saisi(ChampPersonne) is { Length: > 0 } personne && personne is not (PersonnePhysique or "Personne morale"))
            Rouge(ChampPersonne, $"« {personne} » : « Personne morale » ou « {PersonnePhysique} ».");
        var nom = Saisi(ChampNomActeur);
        if (nom.Length == 0) Rouge(ChampNomActeur, CreationV2.Obligatoire(ChampNomActeur) + " Un acteur se nomme.");
        foreach (var (champ, propre) in new[] { (ChampFormeActeur, !physique), (ChampCiviliteActeur, physique), (ChampPrenomsActeur, physique), (ChampNomUsageActeur, physique) })
            if (!propre && Saisi(champ).Length > 0)
                Rouge(champ, $"« {champ} » ne se saisit que pour une {(physique ? "personne morale" : PersonnePhysique.ToLowerInvariant())}.");
        foreach (var (champ, max, colonne) in new[] { (ChampNomActeur, physique ? 70 : 4000, physique ? "ACTINS_PATRONYME" : "ACTINS_DENOMINATION"),
                                                      (ChampNomUsageActeur, 70, "ACTINS_NOM_USAGE"), (ChampPrenomsActeur, 64, "ACTINS_PRENOMS"),
                                                      (ChampCiviliteActeur, 7, "ACTINS_CIVILITE"), (ChampFormeActeur, 10, "ACTINS_FORME_JURIDIQUE_UTI"),
                                                      (ChampNumeroDepot, 32, "ACTINS_NUM_DEPOT") })
            if (Saisi(champ).Length > max) Rouge(champ, $"« {champ} » : {max} caractères au plus.");
            else if (champ == ChampFormeActeur && await HorsListeAsync(geste, "FORME_JURIDIQUE_UTI", champ, Saisi(champ), ct) is { } refusForme) Rouge(champ, refusForme);
            else if (champ == ChampCiviliteActeur && await HorsListeAsync(geste, "CIVILITE", champ, Saisi(champ), ct) is { } refusCivilite) Rouge(champ, refusCivilite);
        // Les zones que le greffe masque (0) ou exige (1, 3) : EtatActInsSiren, EtatActInsVilleRcs, EtatActInsAdresse, EtatActInsNumDepot, EtatActInsDateDepot.
        foreach (var (champ, parametre) in new[] { (ChampSirenActeur, "EtatActInsSiren"), (ChampVilleRcsActeur, "EtatActInsVilleRcs"), (ChampAdresseActeur, "EtatActInsAdresse"),
                                                   (ChampNumeroDepot, "EtatActInsNumDepot"), (ChampDateDepot, "EtatActInsDateDepot") })
        {
            var zone = type is null ? null : await ParametreAsync(geste, type, parametre, date, ct);
            if (zone == "0" && Saisi(champ).Length > 0) Rouge(champ, $"« {champ} » ne se saisit pas pour ce type d'inscription : videz ce champ.");
            else if (zone is "1" or "3" && Saisi(champ).Length == 0) Rouge(champ, $"« {champ} » est obligatoire pour ce type d'inscription.");
        }
        var siren = Saisi(ChampSirenActeur).Replace(" ", "", StringComparison.Ordinal);
        if (siren.Length > 0 && (siren.Length != 9 || !siren.All(char.IsAsciiDigit))) Rouge(ChampSirenActeur, $"« {ChampSirenActeur} » : 9 chiffres ({Saisi(ChampSirenActeur)}).");
        if (await VilleRcsRefuseeAsync(geste, Saisi(ChampVilleRcsActeur), ct) is { } refusVille) Rouge(ChampVilleRcsActeur, refusVille);
        var (adresse, codePostal, ville) = (Saisi(ChampAdresseActeur), Saisi(ChampCodePostalActeur), Saisi(ChampVilleActeur));
        if (adresse.Length > 0 && codePostal.Length == 0) Rouge(ChampCodePostalActeur, CreationV2.Obligatoire(ChampCodePostalActeur));
        if (adresse.Length > 0 && ville.Length == 0) Rouge(ChampVilleActeur, CreationV2.Obligatoire(ChampVilleActeur));
        if (adresse.Length == 0 && (codePostal.Length > 0 || ville.Length > 0))
            Rouge(ChampAdresseActeur, $"« {ChampCodePostalActeur} » et « {ChampVilleActeur} » se saisissent avec « {ChampAdresseActeur} ».");
        DateTime? dateDepot = null;
        if (Saisi(ChampDateDepot) is { Length: > 0 } texteDepot && (dateDepot = CreationV2.Date(texteDepot)) is null)
            Rouge(ChampDateDepot, $"« {ChampDateDepot} » : date illisible ({texteDepot}).");
        return new ActeurSaisi(physique, nom, physique ? null : Vide(Saisi(ChampFormeActeur)), physique ? Vide(Saisi(ChampCiviliteActeur)) : null,
            physique ? Vide(Saisi(ChampPrenomsActeur)) : null, physique ? Vide(Saisi(ChampNomUsageActeur)) : null, Vide(siren), Vide(CodeVille(Saisi(ChampVilleRcsActeur))),
            adresse.Length > 0 ? new FacturationV2.AdresseSaisie(adresse, codePostal, ville.ToUpperInvariant()) : null, Vide(Saisi(ChampNumeroDepot)), dateDepot);
    }

    /// <summary>L'acteur écrit (ActeurInscription.Sauve dans Inscription.Sauve, Inscription.cs:1864-1873) : son adresse et sa partie -- la
    /// raison sociale d'une personne morale, le patronyme, les prénoms, le nom d'usage et la civilité d'une personne physique (comme les
    /// trois acteurs de la copie de RIG_DEV : deux PM sans civilité, un PP « ME ») ; sans désignation ni type d'acteur, que RIG v2 ne pose pas.</summary>
    private static async Task EcrireActeurAsync(GesteEnCours geste, int idInscription, ActeurSaisi a, Dictionary<FacturationV2.AdresseSaisie, int> adressesEcrites,
                                                CancellationToken ct)
    {
        int? idAdresse = null;
        if (a.Adresse is { } adresse)
        {
            idAdresse = adressesEcrites.TryGetValue(adresse, out var deja) ? deja : await FacturationV2.InsererAdresseAsync(geste, adresse, ct);
            adressesEcrites.TryAdd(adresse, idAdresse.Value);
        }
        await SuretesRcs.AjouterPartieAsync(geste, idInscription, SuretesRcs.AutreActeur, new Dictionary<string, object?>
        {
            ["Civilite"] = a.Civilite, ["Patronyme"] = a.Physique ? a.Nom : null, ["Prenoms"] = a.Prenoms, ["NomUsage"] = a.NomUsage, ["Denomination"] = a.Physique ? null : a.Nom,
            ["FormeJuridique"] = a.Forme, ["Siren"] = a.Siren, ["CodeGreffe"] = a.VilleRcs, ["IdAdresse"] = idAdresse, ["NumeroDepot"] = a.NumeroDepot, ["DateDepot"] = a.DateDepot,
        }, ct);
    }

    /// <summary>La mention et le commentaire saisis avec l'inscription (RIG v2 : OPEGS_MENTION_MARGINALE et OPEGS_COMMENTAIRE, visibles avec la case
    /// « Mention / Commentaire » ; Inscription.Sauve écrit la mention, sa formalité et le commentaire). Lus et contrôlés AVANT toute écriture. Une mention
    /// se saisit avec son type (un code de TYPE_MMA) ET son texte ; sa date, vide, est la date de travail. Un commentaire se saisit seul.
    /// LE NANTISSEMENT JUDICIAIRE (lot 39) : pour un N, la case « Nantissement judiciaire » cochée rend la mention visible et lui donne le type NJP
    /// (OPEG_INSCRIPTION.cs:486-494, AddMention) ; pour un J, la mention est visible et de type NJP d'office (FT 14844, :362-366). Le type NJP posé
    /// d'office prend le texte par défaut de TYPE_MMA si l'agent n'en saisit pas (ultTypeMention_ChangementValeur, OPE_MENTION_MARGINALE.cs:164-167).
    /// Pour un N, la case et la mention NJP vont ensemble (ControleNantissementJudiciaire, OPEG_INSCRIPTION.cs:461-484) : l'une sans l'autre est en
    /// rouge sur la case. <see cref="MentionSaisie.Njp"/> : la mention NJP d'un N, qui fixe la péremption provisoire (Inscription.cs:458-465).</summary>
    private sealed record MentionSaisie(string? Type, string? Texte, DateTime? Date, string? Commentaire, bool Njp = false, bool Publiable = false);

    private static async Task<MentionSaisie?> LireMentionAsync(GesteEnCours geste, bool decision, bool visible, string? typeInscription,
                                                               List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        string Saisi(string champ) => CreationV2.Saisi(geste, SectionMention, champ);
        var type = Saisi(ChampTypeMention);
        var texte = Saisi(ChampTexteMention);
        var dateSaisie = Saisi(ChampDateMention);
        var commentaire = Saisi(ChampTexteCommentaire);
        var publiable = Coche(Saisi(ChampCommentairePubliable));
        var nantissement = Coche(Saisi(ChampNantissementJudiciaire));
        // Le premier champ saisi : c'est lui qui passe en rouge quand la mention n'a pas à s'écrire.
        var premier = new (string Champ, bool Saisi)[]
        {
            (ChampNantissementJudiciaire, nantissement), (ChampTypeMention, type.Length > 0), (ChampTexteMention, texte.Length > 0),
            (ChampDateMention, dateSaisie.Length > 0), (ChampTexteCommentaire, commentaire.Length > 0), (ChampCommentairePubliable, publiable),
        }.FirstOrDefault(c => c.Saisi).Champ;
        if (decision)
        {
            if (premier is not null)
                erreurs.Add(IssueGeste.Champ(SectionMention, premier, $"« {premier} » : une mention ou un commentaire ne se saisit qu'à la validation de l'inscription ; " +
                    "une réclamation, une mise en attente ou un refus n'enregistre pas l'inscription."));
            return null;
        }
        // La case « Nantissement judiciaire » n'est visible que pour un N (OPEG_INSCRIPTION.cs:347).
        var caseVisible = typeInscription == TypeNantissementFonds;
        if (nantissement && typeInscription is not null && !caseVisible)
            erreurs.Add(IssueGeste.Champ(SectionMention, ChampNantissementJudiciaire, $"« {ChampNantissementJudiciaire} » ne se coche que pour un nantissement de " +
                $"fonds de commerce : décochez la case."));
        // La mention NJP d'office : la case cochée d'un N, ou un J (sa mention est visible d'office, comme pour un N à la case cochée).
        var njpOffice = (nantissement && caseVisible) || typeInscription == TypeNantissementJudiciaire;
        if (!visible && !njpOffice)
        {
            if (premier is not null && premier != ChampNantissementJudiciaire)
                erreurs.Add(IssueGeste.Champ(SectionMention, premier, $"« {premier} » ne se saisit que si la case « {ChampMentionVisible} » est cochée."));
            return null;
        }
        var typeOffice = njpOffice && type.Length == 0;
        if (typeOffice) type = MentionNjp;

        if (type.Length > 0 && texte.Length == 0 && !typeOffice)
            erreurs.Add(IssueGeste.Champ(SectionMention, ChampTypeMention, $"« {ChampTypeMention} » ne se saisit qu'avec « {ChampTexteMention} » : une mention a son type et son texte."));
        if (texte.Length > 0 && type.Length == 0)
            erreurs.Add(IssueGeste.Champ(SectionMention, ChampTexteMention, $"« {ChampTexteMention} » ne se saisit qu'avec « {ChampTypeMention} » : une mention a son type et son texte."));
        if (dateSaisie.Length > 0 && type.Length == 0)
            erreurs.Add(IssueGeste.Champ(SectionMention, ChampDateMention, $"« {ChampDateMention} » ne se saisit qu'avec une mention (« {ChampTypeMention} » et « {ChampTexteMention} »)."));
        // Pour un N, la case et la mention NJP vont ensemble (OPEG_INSCRIPTION.cs:461-484). Une seule mention se saisit ici : la case cochée avec une
        // autre mention est refusée (RIG v2 en ajouterait une seconde, NJP).
        if (caseVisible && nantissement && type != MentionNjp)
            erreurs.Add(IssueGeste.Champ(SectionMention, ChampNantissementJudiciaire, $"La case « {ChampNantissementJudiciaire} » exige la mention NJP (Précision " +
                $"judiciaire provisoire) ; une seule mention se saisit avec l'inscription : videz « {ChampTypeMention} » ({type}) " +
                "pour que la mention soit la NJP, ou décochez la case."));
        if (caseVisible && !nantissement && type == MentionNjp)
            erreurs.Add(IssueGeste.Champ(SectionMention, ChampNantissementJudiciaire, "Une mention NJP (Précision Judiciaire Provisoire) est présente alors que " +
                $"la case « {ChampNantissementJudiciaire} » n'est pas cochée : cochez-la, ou changez le type de mention."));

        string? typeValide = null;
        if (type.Length > 0)
        {
            string? texteParDefaut = null;
            await using (var r = await geste.LireAsync("SELECT Code, TexteParDefaut FROM rcs.TypeMentionSurete WHERE Code = @t", ct,
                             new SqlParameter("@t", type)))
                if (await r.ReadAsync(ct)) (typeValide, texteParDefaut) = (type, r.IsDBNull(1) ? null : r.GetString(1).Trim());
            if (typeValide is null)
                erreurs.Add(IssueGeste.Champ(SectionMention, typeOffice ? ChampNantissementJudiciaire : ChampTypeMention,
                    $"« {ChampTypeMention} » : {type} n'est pas un type de mention du greffe."));
            else if (typeOffice && texte.Length == 0)
            {
                if (texteParDefaut is { Length: > 0 }) texte = texteParDefaut;
                else erreurs.Add(IssueGeste.Champ(SectionMention, ChampTexteMention, $"La mention {MentionNjp} posée d'office n'a pas de texte par défaut dans la " +
                                                                                    "base du greffe : saisissez son texte."));
            }
        }
        // fix-ok: extension (lot 52, 12/12/2026, refus du chef) -- cause lue : le NON REPRIS « le commentaire publiable » ; OPE_COMMENTAIRE (:30-35) lie la case
        // « Publiable » à ZNNT_PUBLIABLE et rend alors le texte obligatoire -- une règle conditionnelle que le descripteur ne dit pas : elle est contrôlée ici.
        if (publiable && commentaire.Length == 0)
            erreurs.Add(IssueGeste.Champ(SectionMention, ChampTexteCommentaire, $"« {ChampTexteCommentaire} » est obligatoire quand le commentaire est publiable " +
                $"(« {ChampCommentairePubliable} » cochée) : saisissez-le, ou décochez la case."));
        DateTime? date = null;
        if (dateSaisie.Length > 0)
        {
            date = CreationV2.Date(dateSaisie);
            if (date is null) erreurs.Add(IssueGeste.Champ(SectionMention, ChampDateMention, $"« {ChampDateMention} » : date illisible ({dateSaisie})."));
        }
        return new MentionSaisie(typeValide, texte.Length > 0 ? texte : null, date, commentaire.Length > 0 ? commentaire : null,
                                 caseVisible && typeValide == MentionNjp, publiable);
    }

    /// <summary>Un acte d'endettement saisi (lot 28 ; lot 38 : aussi chaque ligne des « Actes suivants ») : son code doit être un acte compatible avec le type
    /// (CODE_ACTE_END, COMPATIBILITE_TYPEINS_ACTEEND, RIG v2 OPE_ACTE_ENDETTEMENT.cs) ; la date et l'auteur sont exigés selon le code ; les longueurs des
    /// colonnes ACTE_ENDETTEMENT sont contrôlées avant écriture. <paramref name="lu"/> rend la saisie d'un champ de l'acte, <paramref name="erreur"/> met en
    /// rouge le champ fautif (l'étape) ou la ligne de la liste (les actes suivants). Une date se saisit « aaaa-mm-jj » ou « jj/mm/aaaa ».</summary>
    internal static async Task<ActeSaisi?> LireActeAsync(GesteEnCours geste, string type, bool obligatoire, Func<string, string> lu, Action<string, string> erreur,
                                                       CancellationToken ct, bool radiation = false)
    {
        var code = EcrivainNouvelleInstance.Code(lu(ChampCodeActe));   // une liste envoie « code · libellé »
        if (code.Length == 0)
        {
            erreur(ChampCodeActe, obligatoire
                ? $"« {ChampCodeActe} » est obligatoire pour ce type d'inscription."
                : radiation ? $"« {ChampCodeActe} » est obligatoire : aucune demande d'Infogreffe n'apporte l'acte qui radie."
                : CreationV2.Obligatoire(ChampCodeActe));
            return null;
        }
        string? codeTable = null, designation = null;
        var dateExigee = false;
        var auteurExige = false;
        // Un acte de RADIATION (PROC_RADINS, OPE_ACTE_ENDETTEMENT.cs:75-84) se choisit parmi les actes que le type admet pour radier.
        await using (var r = await geste.LireAsync($"""
            SELECT c.Code, c.EstDateObligatoire, c.TexteParDefaut, p.EstAuteurObligatoire FROM rcs.TypeActeSurete AS c JOIN rcs.ActeParTypeSurete AS p ON p.TypeActe = c.Code
            WHERE c.Code = @c AND p.TypeSurete = @t AND p.{(radiation ? "EstAdmisRadiation" : "EstAdmisInscription")} = 1
            """, ct, new SqlParameter("@c", code), new SqlParameter("@t", type)))
        {
            if (await r.ReadAsync(ct))
            {
                (codeTable, dateExigee, auteurExige) = (r.GetString(0), r.GetBoolean(1), r.GetBoolean(3));
                designation = r.IsDBNull(2) ? null : Vide(r.GetString(2).Trim());
            }
        }
        if (codeTable is null)
        {
            erreur(ChampCodeActe, $"« {ChampCodeActe} » : {code} n'est pas un acte {(radiation ? "qui radie" : "admis pour")} ce type d'inscription : choisissez-le dans la liste.");
            return null;
        }

        var dateTexte = lu(ChampDateActe);
        DateTime? dateActe = null;
        if (dateTexte.Length > 0)
        {
            dateActe = DateSaisie(dateTexte);
            if (dateActe is null) erreur(ChampDateActe, $"« {ChampDateActe} » : date illisible ({dateTexte}).");
        }
        else if (dateExigee) erreur(ChampDateActe, $"« {ChampDateActe} » est obligatoire pour l'acte {codeTable}.");
        var auteur = lu(ChampAuteur);
        if (auteur.Length == 0 && auteurExige) erreur(ChampAuteur, $"« {ChampAuteur} » est obligatoire pour l'acte {codeTable}.");
        var dateEnregistrementTexte = lu(ChampDateEnregistrement);
        DateTime? dateEnregistrement = null;
        if (dateEnregistrementTexte.Length > 0)
        {
            dateEnregistrement = DateSaisie(dateEnregistrementTexte);
            if (dateEnregistrement is null)
                erreur(ChampDateEnregistrement, $"« {ChampDateEnregistrement} » : date illisible ({dateEnregistrementTexte}).");
        }
        var localisation = lu(ChampLocalisation);
        var lieu = lu(ChampLieuEnregistrement);
        var reponse = lu(ChampReponseImpaye);
        var duree = lu(ChampDuree);
        if (auteur.Length > 128) erreur(ChampAuteur, $"« {ChampAuteur} » : 128 caractères au plus.");
        if (localisation.Length > 128) erreur(ChampLocalisation, $"« {ChampLocalisation} » : 128 caractères au plus.");
        if (lieu.Length > 35) erreur(ChampLieuEnregistrement, $"« {ChampLieuEnregistrement} » : 35 caractères au plus.");
        if (reponse.Length > 35) erreur(ChampReponseImpaye, $"« {ChampReponseImpaye} » : 35 caractères au plus.");
        if (duree.Length > 2) erreur(ChampDuree, $"« {ChampDuree} » : 2 caractères au plus.");
        return new ActeSaisi(codeTable, dateActe, Vide(auteur), Vide(localisation), dateEnregistrement, Vide(lieu), Vide(reponse), Vide(duree), designation);
    }

    /// <summary>L'acte de l'inscription (ActeEndettement.cs) : ses dates, son auteur, sa réponse à l'impayé, sa durée de validité ; d'un acte projeté d'une pièce RSM, cette pièce
    /// (ActeEndettement.cs:46-54) ; d'une radiation, son passage au registre. Le certificat de dépôt reste à faux : les éditions de l'acte ne sont pas reprises. Renvoie son identifiant.</summary>
    internal static Task<int> EcrireActeAsync(GesteEnCours geste, int idInscription, ActeSaisi a, CancellationToken ct, int? idRadiation = null)
    {
        return geste.InsererAsync("rcs.ActeSurete", "Id", new Dictionary<string, object?>
        {
            ["IdSurete"] = idInscription, ["IdFormalite"] = idRadiation, ["TypeActe"] = a.Code, ["DateActe"] = a.DateActe, ["Auteur"] = a.Auteur, ["LocalisationAuteur"] = a.Localisation,
            ["DateEnregistrement"] = a.DateEnregistrement, ["LieuEnregistrement"] = a.LieuEnregistrement, ["ReponseImpaye"] = a.ReponseImpaye, ["DureeValidite"] = a.Duree,
            ["Designation"] = a.Designation, ["IdPieceDemat"] = a.IdPiece,
        }, ct);
    }

    // ------------------------------------------------------------ LES LIGNES RÉPÉTÉES (lot 38) : créanciers, débiteurs, actes et parts nanties

    /// <summary>Une ligne d'une liste saisie (TypeChamp.ListeEditable) : son rang à l'écran (1 = la première) et ses cellules, par titre de colonne.</summary>
    private sealed record LigneSaisie(int Rang, IReadOnlyDictionary<string, string> Cellules)
    {
        public string this[string colonne] => Cellules.TryGetValue(colonne, out var v) ? v.Trim() : "";
    }

    /// <summary>Les lignes de la liste <paramref name="champ"/> de <paramref name="section"/> : le tableau JSON d'objets que l'écran envoie (une clé par titre de
    /// colonne, web/src/ecrans/formes/ListeEditable.tsx). Une ligne toute vide (« Ajouter une ligne » sans saisie) ne compte pas ; une valeur illisible est en rouge.</summary>
    private static List<LigneSaisie> LignesSaisies(GesteEnCours geste, string section, string champ, List<ChampEnErreur> erreurs)
    {
        var texte = CreationV2.Saisi(geste, section, champ);
        if (texte.Length == 0) return [];
        List<Dictionary<string, JsonElement>>? lues;
        try { lues = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(texte); }
        catch (JsonException)
        {
            erreurs.Add(IssueGeste.Champ(section, champ, $"« {champ} » est illisible : une liste de lignes est attendue."));
            return [];
        }
        var lignes = new List<LigneSaisie>();
        for (var i = 0; i < (lues?.Count ?? 0); i++)
        {
            var cellules = lues![i].Where(c => c.Key != "id")
                .ToDictionary(c => c.Key, c => c.Value.ValueKind == JsonValueKind.String ? c.Value.GetString() ?? "" : c.Value.ToString(), StringComparer.Ordinal);
            if (cellules.Values.Any(v => v.Trim().Length > 0)) lignes.Add(new LigneSaisie(i + 1, cellules));
        }
        return lignes;
    }

    /// <summary>Une date d'une cellule de liste (texte libre) : « aaaa-mm-jj » (le format des champs date) ou « jj/mm/aaaa ».</summary>
    private static DateTime? DateSaisie(string valeur)
        => CreationV2.Date(valeur) ?? (DateTime.TryParseExact(valeur, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null);

    /// <summary>Une case d'une cellule de liste : « oui » (ou true, 1) cochée, vide ou « non » décochée ; autre chose : null (à corriger).</summary>
    private static bool? CaseSaisie(string valeur) => valeur.Trim().ToLowerInvariant() switch
    {
        "" or "non" or "false" or "0" => false,
        "oui" or "true" or "1" => true,
        _ => null,
    };

    /// <summary>Un créancier de l'inscription (OPEG_CREANCIER) : son nom, sa forme, son SIREN, la ville de son RCS, son adresse saisie et son domicile élu.</summary>
    private sealed record CreancierSaisi(string Nom, string? Forme, string? Siren, string? VilleRcs, FacturationV2.AdresseSaisie? Adresse, string? Domicile,
                                         int Rang = 0)
    {
        public string Civilite { get; init; } = "";
        public string? Prenoms { get; init; }
        public string? NomUsage { get; init; }

        /// <summary>Son code au répertoire du greffe, si l'agent l'y a choisi.</summary>
        public string? Repertoire { get; init; }

        /// <summary>L'adresse du domicile élu, si elle n'est pas celle du créancier.</summary>
        public FacturationV2.AdresseSaisie? AdresseDomicile { get; init; }
    }

    private static FacturationV2.AdresseSaisie? AdresseOuNulle(string voie, string codePostal, string ville)
        => voie.Length > 0 ? new FacturationV2.AdresseSaisie(voie, codePostal, ville.ToUpperInvariant()) : null;

    /// <summary>Le PREMIER créancier, de l'étape « Créancier » (son adresse saisie : sa voie, son code postal, sa ville en majuscules).</summary>
    private static CreancierSaisi PremierCreancier(GesteEnCours geste)
    {
        string S(string champ) => CreationV2.Saisi(geste, Creancier, champ);
        var adresse = S(ChampAdresse);
        return new CreancierSaisi(S(ChampNom), Vide(S(ChampForme)), Vide(S(ChampSirenCreancier).Replace(" ", "", StringComparison.Ordinal)), Vide(CodeVille(S(ChampVilleRcs))),
            adresse.Length > 0 ? new FacturationV2.AdresseSaisie(adresse, S(ChampCodePostal), S(ChampVille).ToUpperInvariant()) : null, Vide(S(ChampDomicile)))
        {
            Civilite = S(ChampCiviliteCreancier).Split(" · ", 2)[0].Trim().ToUpperInvariant(), Prenoms = Vide(S(ChampPrenomsCreancier)), NomUsage = Vide(S(ChampNomUsageCreancier)), Repertoire = Vide(S(ChampRepertoire)),
            AdresseDomicile = AdresseOuNulle(S(ChampAdresseDomicile), S(ChampCodePostalDomicile), S(ChampVilleDomicile)),
        };
    }

    /// <summary>Les créanciers d'ordre 2 et suivants (« Autres créanciers »), contrôlés ligne par ligne -- en rouge sur la liste, « Ligne n : … » : le nom
    /// (obligatoire, comme celui du premier), une adresse avec son code postal et sa ville, un SIREN de 9 chiffres, les longueurs de CREANCIER
    /// (RigBaseGreffe\GREFFE\CREANCIER.cs : nom 512, forme 10, ville du RCS 4). Une réclamation, une attente ou un refus ne les prend pas.</summary>
    private static List<CreancierSaisi> LireAutresCreanciers(GesteEnCours geste, bool decision, List<ChampEnErreur> erreurs)
    {
        var lignes = LignesSaisies(geste, SectionAutresCreanciers, ChampAutresCreanciers, erreurs);
        if (lignes.Count == 0) return [];
        if (decision)
        {
            erreurs.Add(IssueGeste.Champ(SectionAutresCreanciers, ChampAutresCreanciers, "Les créanciers suivants ne s'enregistrent qu'à la validation de l'inscription : " +
                                                                                         "videz la liste pour une réclamation, un refus ou une mise en attente."));
            return [];
        }
        var creanciers = new List<CreancierSaisi>();
        foreach (var l in lignes)
        {
            void Refus(string message) => erreurs.Add(IssueGeste.Champ(SectionAutresCreanciers, ChampAutresCreanciers, $"Ligne {l.Rang} : {message}"));
            var siren = l[ColSiren].Replace(" ", "", StringComparison.Ordinal);
            if (l[ColNom].Length == 0) Refus($"« {ColNom} » est obligatoire : un créancier se nomme.");
            if (l[ColNom].Length > 512) Refus($"« {ColNom} » : 512 caractères au plus.");
            if (siren.Length > 0 && (siren.Length != 9 || !siren.All(char.IsAsciiDigit))) Refus($"« {ColSiren} » : 9 chiffres ({l[ColSiren]}).");
            if (l[ColForme].Length > 10) Refus($"« {ColForme} » : 10 caractères au plus.");
            if (l[ColAdresse].Length > 0 && l[ColCodePostal].Length == 0) Refus(CreationV2.Obligatoire(ColCodePostal) + " Une adresse a son code postal.");
            if (l[ColAdresse].Length > 0 && l[ColVille].Length == 0) Refus(CreationV2.Obligatoire(ColVille) + " Une adresse a sa ville.");
            if (l[ColAdresse].Length == 0 && (l[ColCodePostal].Length > 0 || l[ColVille].Length > 0))
                Refus($"« {ColCodePostal} » et « {ColVille} » se saisissent avec « {ColAdresse} ».");
            creanciers.Add(new CreancierSaisi(l[ColNom], Vide(l[ColForme]), Vide(siren), Vide(CodeVille(l[ColVilleRcs])),
                l[ColAdresse].Length > 0 ? new FacturationV2.AdresseSaisie(l[ColAdresse], l[ColCodePostal], l[ColVille].ToUpperInvariant()) : null,
                Vide(l[ColDomicile]), l.Rang)
            {
                Civilite = l[ColCivilite].Split(" · ", 2)[0].Trim().ToUpperInvariant(), Prenoms = Vide(l[ColPrenoms]), NomUsage = Vide(l[ColNomUsage]), Repertoire = Vide(l[ChampRepertoire]),
                AdresseDomicile = AdresseOuNulle(l[ColAdresseDomicile], l[ColCodePostalDomicile], l[ColVilleDomicile]),
            });
            ControlerPersonne(creanciers[^1].Civilite, ColPrenoms, l[ColPrenoms], (_, m) => Refus(m));
        }
        return creanciers;
    }

    /// <summary>Un créancier écrit (Creancier.Sauve dans Inscription.Sauve, Inscription.cs:1754-1768) : son adresse (rcs.Adresse, ADRESSE_BASE), son domicile élu
    /// (DOMICILE_ELU : le texte saisi, la ligne, le code postal et la localité de son adresse) et sa ligne CREANCIER d'ordre <paramref name="ordre"/>, non
    /// subrogée, sans résolution, civilité PM. L'adresse écrite est notée dans <paramref name="adressesEcrites"/> : le client divers qui la reprend la partage.</summary>
    private static async Task EcrireCreancierAsync(GesteEnCours geste, int idInscription, int ordre, CreancierSaisi c,
                                                   Dictionary<FacturationV2.AdresseSaisie, int> adressesEcrites, CancellationToken ct)
    {
        int? idAdresse = null;
        if (c.Adresse is { } a)
        {
            idAdresse = await FacturationV2.InsererAdresseAsync(geste, a, ct);
            adressesEcrites.TryAdd(a, idAdresse.Value);
        }
        var physique = EstPhysique(c.Civilite);
        await SuretesRcs.AjouterPartieAsync(geste, idInscription, SuretesRcs.Creancier, new Dictionary<string, object?>
        {
            ["Civilite"] = physique ? c.Civilite : "PM", ["Denomination"] = physique ? null : c.Nom, ["Patronyme"] = physique ? c.Nom : null, ["Prenoms"] = physique ? c.Prenoms : null,
            ["NomUsage"] = physique ? c.NomUsage : null, ["FormeJuridique"] = physique ? null : c.Forme, ["Siren"] = c.Siren, ["CodeGreffe"] = c.VilleRcs, ["IdAdresse"] = idAdresse,
            ["DomicileElu"] = c.Domicile, ["IdAdresseDomicileElu"] = c.AdresseDomicile is { } elu ? await AdresseEcriteAsync(geste, elu, adressesEcrites, ct) : c.Domicile is null ? null : idAdresse,
        }, ct, ordre, connue: c.Repertoire is { } code ? await CreancierRepertorieAsync(geste, code, ct) : null);
    }

    /// <summary>La commande d'état d'un débiteur (OPEG_DEBITEUR.InfosCommande, OPEG_DEBITEUR.cs:672-680) : le Kbis, le certificat de non-faillite, les types
    /// d'inscriptions de l'état (vide : le type de l'inscription).</summary>
    private sealed record CommandeSaisie(bool Kbis, bool Certificat, string[] Types);

    /// <summary>Un débiteur d'ordre 2 et suivants : son dossier RCS et, s'il est commandé, sa commande d'état.</summary>
    private sealed record AutreDebiteur(DossierDebiteur Dossier, CommandeSaisie? Commande);

    /// <summary>Les débiteurs d'ordre 2 et suivants (« Autres débiteurs »), contrôlés ligne par ligne -- en rouge sur la liste, « Ligne n : … » : un dossier
    /// RCS par son numéro de gestion ou son SIREN (le même s'ils sont saisis tous les deux), qui n'est pas déjà débiteur de l'inscription ; sa commande d'état
    /// (« Commander l'état » à oui, puis le Kbis, le certificat de non-faillite et les types, comme l'étape « Commande d'état » du premier), le certificat
    /// refusé s'il est bloqué (CertificatBloqueAsync). Une réclamation, une attente ou un refus ne les prend pas.</summary>
    private static async Task<List<AutreDebiteur>> LireAutresDebiteursAsync(GesteEnCours geste, DossierDebiteur? premier, bool decision,
                                                                            List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var lignes = LignesSaisies(geste, SectionAutresDebiteurs, ChampAutresDebiteurs, erreurs);
        if (lignes.Count == 0) return [];
        if (decision)
        {
            erreurs.Add(IssueGeste.Champ(SectionAutresDebiteurs, ChampAutresDebiteurs, "Les débiteurs suivants ne s'enregistrent qu'à la validation de l'inscription : " +
                                                                                       "videz la liste pour une réclamation, un refus ou une mise en attente."));
            return [];
        }
        var debiteurs = new List<AutreDebiteur>();
        var dejaDebiteurs = new HashSet<int>();
        if (premier is not null) dejaDebiteurs.Add(premier.IdEntreprise);
        foreach (var l in lignes)
        {
            var avant = erreurs.Count;
            void Refus(string message) => erreurs.Add(IssueGeste.Champ(SectionAutresDebiteurs, ChampAutresDebiteurs, $"Ligne {l.Rang} : {message}"));
            var gestion = l[ColGestion].Replace(" ", "", StringComparison.Ordinal);
            var siren = l[ColSiren].Replace(" ", "", StringComparison.Ordinal);
            DossierDebiteur? dossier = null;
            if (gestion.Length == 0 && l[ColNom].Length > 0)
            {
                dossier = await LireHorsRcsAsync(geste, c => ColonnesHorsRcs.TryGetValue(c, out var colonne) ? l[colonne] : "", (_, m) => Refus(m), ct);
                if (!dossier.Nouveau && !dejaDebiteurs.Add(dossier.IdEntreprise)) Refus($"{dossier.Designation} est déjà débiteur de cette inscription : saisissez un autre débiteur.");
            }
            else if (gestion.Length == 0 && siren.Length == 0) Refus($"saisissez le « {ColGestion} » ou le « {ColSiren} » du débiteur, ou son nom s'il est hors RCS.");
            else
            {
                var parGestion = gestion.Length > 0 ? await DossierAsync(geste, "d.NumeroGestion = @v", gestion, ct) : null;
                var parSiren = siren.Length > 0 ? await DossierAsync(geste, "d.Siren = @v", siren, ct) : null;
                if (gestion.Length > 0 && parGestion is null) Refus($"aucun dossier RCS ne porte le numéro de gestion {gestion}.");
                else if (siren.Length > 0 && parSiren is null) Refus($"aucun dossier RCS ne porte le SIREN {siren}.");
                else if (parGestion is not null && parSiren is not null && parGestion.IdEntreprise != parSiren.IdEntreprise)
                    Refus($"le SIREN {siren} n'est pas celui du dossier {gestion}.");
                else if ((dossier = parGestion ?? parSiren) is not null && !dejaDebiteurs.Add(dossier.IdEntreprise))
                    Refus($"{dossier.Designation} est déjà débiteur de cette inscription : saisissez un autre débiteur.");
            }
            var (commander, kbis, certificat) = (CaseSaisie(l[ColCommander]), CaseSaisie(l[ColKbis]), CaseSaisie(l[ColCertificat]));
            foreach (var (colonne, valeur) in new[] { (ColCommander, commander), (ColKbis, kbis), (ColCertificat, certificat) })
                if (valeur is null) Refus($"« {colonne} » : « oui » ou « non » ({l[colonne]}).");
            var types = l[ColTypesEtat].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(c => c.ToUpperInvariant()).ToArray();
            if (commander != true && (kbis == true || certificat == true || types.Length > 0))
                Refus($"« {ColKbis} », « {ColCertificat} » et les types se commandent avec l'état : « {ColCommander} » à oui.");
            foreach (var typeEtat in types)
                if (await TypeAsync(geste, typeEtat, ct) is null) Refus($"« {typeEtat} » n'est pas un type d'inscription du greffe.");
            if (commander == true && certificat == true && dossier is not null && await CertificatBloqueAsync(geste, dossier, ct) is { } motif)
                Refus($"« {ColCertificat} » : {motif}");
            if (erreurs.Count == avant && dossier is not null)
                debiteurs.Add(new AutreDebiteur(dossier with { Matricule = Vide(l[ChampMatricule]) }, commander == true ? new CommandeSaisie(kbis == true, certificat == true, types) : null));
        }
        return debiteurs;
    }

    /// <summary>Un débiteur écrit (DebiteurEnd.Sauve, Inscription.cs:1803-1838), au rang <paramref name="ordre"/> : l'entreprise du répertoire, sous la civilité, la forme, la dénomination ou le
    /// patronyme et les prénoms, et le SIREN que l'inscription lui donne, à son adresse. Renvoie l'identifiant de la partie.</summary>
    internal static Task<int> EcrireDebiteurAsync(GesteEnCours geste, int idInscription, int ordre, DossierDebiteur d, CancellationToken ct)
    {
        var pm = d.Patronyme.Length == 0;
        var valeurs = new Dictionary<string, object?>
        {
            ["IdAdresse"] = d.IdAdresse, ["Civilite"] = d.Civilite.Length > 0 ? d.Civilite : pm ? "PM" : null, ["FormeJuridique"] = Vide(d.FormeJuridique),
            ["Denomination"] = pm ? Vide(d.Denomination) : null, ["Patronyme"] = pm ? null : d.Patronyme, ["Prenoms"] = pm ? null : Vide(d.Prenom), ["Siren"] = Vide(d.Siren),
        };
        if (d.Matricule is not null) valeurs["MatriculeEmployeur"] = d.Matricule;
        if (d.Copropriete is not null) valeurs["IdCoproprieteNavire"] = d.Copropriete;
        if (d.Naissance is not null) valeurs["DateNaissance"] = d.Naissance;
        if (d.LieuNaissance.Length > 0) valeurs["LieuNaissance"] = d.LieuNaissance;
        return SuretesRcs.AjouterPartieAsync(geste, idInscription, SuretesRcs.Debiteur, valeurs, ct, ordre, connue: d.IdEntreprise);
    }

    /// <summary>La société ÉMETTRICE des parts nanties d'une inscription (FT 17851, Inscription.cs:1815-1833), et son dossier s'il est au greffe.</summary>
    internal static Task<int> EcrireEmettriceAsync(GesteEnCours geste, int idInscription, string siren, string? denomination, int? idDossier, CancellationToken ct)
        => SuretesRcs.AjouterPartieAsync(geste, idInscription, SuretesRcs.SocieteEmettrice,
            new Dictionary<string, object?> { ["Civilite"] = "PM", ["Denomination"] = denomination, ["Siren"] = Vide(siren), ["IdDossier"] = idDossier }, ct);

    /// <summary>La créance d'une inscription neuve ; liquide et évaluée, comme RIG v2 la crée.</summary>
    internal sealed record CreanceAEcrire(string? Monnaie, decimal? Montant, DateTime? Expiration);

    /// <summary>Ce qu'une inscription neuve porte ; sa date d'effet est sa date d'inscription.</summary>
    internal sealed record InscriptionAEcrire(string Type, string Numero, string Registre, DateTime Date, DateTime? Peremption, DateTime? Diffusion, bool Renouvelable)
    {
        public CreanceAEcrire? Creance { get; init; }
        public int? IdPrecedente { get; init; }
        public WarrantSaisi? Warrant { get; init; }

        /// <summary>La fiche du bateau grevé (rcs.Navire).</summary>
        public int? Navire { get; init; }

        /// <summary>Les colonnes de rcs.Surete que les compléments de la saisie remplissent (leur date d'effet, sinon celle de l'inscription).</summary>
        public IReadOnlyDictionary<string, object?>? Complements { get; init; }
    }

    /// <summary>L'INSCRIPTION elle-même, saisie (CINS, CINSM) ou reçue en masse (INS_M : EcrivainInscriptionsMasse), avec sa créance et ses clauses de warrant.</summary>
    internal static Task<int> EcrireInscriptionAsync(GesteEnCours geste, InscriptionAEcrire i, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>
        {
            ["IdSuretePrecedente"] = i.IdPrecedente, ["IdNavire"] = i.Navire, ["NumeroInscription"] = i.Numero, ["TypeSurete"] = i.Type, ["DateInscription"] = i.Date, ["DatePeremption"] = i.Peremption, ["DateEffet"] = i.Date,
            ["EstRenouvelable"] = i.Renouvelable, ["DateDiffusion"] = i.Diffusion, ["ModifieeLe"] = geste.Maintenant.Date, ["NumeroRegistre"] = i.Registre,
        };
        if (i.Creance is { } c) (valeurs["EstLiquide"], valeurs["Monnaie"], valeurs["MontantTotal"], valeurs["DateExpiration"]) = (true, Vide(c.Monnaie ?? ""), c.Montant, c.Expiration);
        if (i.Warrant is { } w)
            foreach (var (colonne, valeur) in new (string, object?)[]
                     {
                         ("EstProprietaireAvise", w.Avis), ("EstDispenseEscompteur", w.Dispense), ("QualiteDebiteur", Vide(w.Qualite)), ("DateEnvoiRecommande", w.EnvoiLrar), ("DateOpposition", w.Opposition),
                         ("EstWarrantTransfere", w.Transfert), ("NumeroInitial", Vide(w.NumInitial)), ("DateInitiale", w.DateInitial), ("LieuInitial", Vide(w.LieuInitial)), ("AvecNumeroOrdre", w.NumOrdre),
                         ("EstGardeAcceptee", w.Garde), ("EstAlienationInterdite", w.Interdiction),
                     })
                valeurs[colonne] = valeur;
        foreach (var (colonne, valeur) in i.Complements ?? new Dictionary<string, object?>()) valeurs[colonne] = valeur;
        return geste.InsererAsync("rcs.Surete", "Id", valeurs, ct);
    }

    /// <summary>Un bien concerné écrit (BienConcerne.Sauve, Inscription.cs:1771-1782) : sa description, sa catégorie (12 pour des parts sociales), son ordre. Renvoie son identifiant.</summary>
    internal static Task<int> EcrireBienAsync(GesteEnCours geste, int idInscription, int? ordre, string description, string? categorie, CancellationToken ct)
        => geste.InsererAsync("rcs.BienGreve", "Id",
            new Dictionary<string, object?> { ["IdSurete"] = idInscription, ["Description"] = description, ["Ordre"] = ordre, ["CategorieBien"] = categorie }, ct);

    /// <summary>Une société dont les parts sont nanties, telle que RIG v2 l'écrit (Parts_Nanties.Create_Parts_Nanties, Parts_Nanties.cs:83-104), avec la
    /// description de son bien (« Parts sociales de la SARL X », OPEG_BIEN_CONCERNE.SetDescriptionBienConcernePartsSociales, :208-226) et son dossier RCS.</summary>
    internal sealed record PartSaisie(string Siren, string? CodeGreffe, string Denomination, string? Forme, int? IdAdresse, string? Nombre, decimal? ValeurNominale,
                                     string Monnaie, string? Numeros, bool CreancierAgree, int? IdDossier, string Description);

    /// <summary>Les parts nanties (« Parts nanties »), contrôlées ligne par ligne -- en rouge sur la liste, « Ligne n : … ». Seuls un gage (G) et un nantissement de
    /// parts (NP) en portent (OPEG_BIEN_CONCERNE.cs:65 et :95) ; un NP n'a QUE des parts (catégorie 12 imposée, :166-170) : sa désignation de bien libre est
    /// refusée, et ses parts sont exigées quand le bien l'est (EtatBienCon 1 ou 3). Chaque ligne : le SIREN (obligatoire sauf à Papeete, OPE_PARTS_NANTIES.cs:
    /// 63-64), qui reprend du dossier RCS sa dénomination, sa forme, son adresse et le code greffe de sa commune (UpdateZonesSaisiesApresOcxRecherche, :116-161 ;
    /// une cellule saisie l'emporte) ; sans dossier, la dénomination est saisie ; le nombre et les numéros de parts (64 caractères), la valeur nominale (un
    /// montant), la monnaie (celle du greffe par défaut, :84-87), le créancier agréé (oui ou non).</summary>
    private static async Task<List<PartSaisie>> LirePartsAsync(GesteEnCours geste, TypeLu? type, bool decision, bool papeete, List<ChampEnErreur> erreurs,
                                                              CancellationToken ct)
    {
        var lignes = LignesSaisies(geste, SectionParts, ChampParts, erreurs);
        var np = type?.Code == TypeNantissementParts;
        if (np && !decision && CreationV2.Saisi(geste, Bien, ChampBien).Length > 0)
            erreurs.Add(IssueGeste.Champ(Bien, ChampBien, $"Un nantissement de parts ne porte que des parts sociales : " +
                                                          $"videz « {ChampBien} » et saisissez les sociétés dans « {SectionParts} »."));
        if (lignes.Count == 0)
        {
            if (np && !decision && await ParametreAsync(geste, TypeNantissementParts, "EtatBienCon", geste.Maintenant.Date, ct) is "1" or "3")
                erreurs.Add(IssueGeste.Champ(SectionParts, ChampParts, $"« {ChampParts} » est obligatoire pour un nantissement de parts : " +
                                                                       "son bien n'est fait que de parts sociales."));
            return [];
        }
        if (decision)
        {
            erreurs.Add(IssueGeste.Champ(SectionParts, ChampParts, "Les parts nanties ne s'enregistrent qu'à la validation de l'inscription : " +
                                                                   "videz la liste pour une réclamation, un refus ou une mise en attente."));
            return [];
        }
        if (type is not null && type.Code is not (TypeGage or TypeNantissementParts))
        {
            erreurs.Add(IssueGeste.Champ(SectionParts, ChampParts, $"Des parts nanties ne se saisissent que pour un gage ou un nantissement de parts : " +
                                                                   $"« {type.Libelle} » n'en porte pas, videz la liste."));
            return [];
        }
        var monnaieParDefaut = papeete ? "XPF" : "EUR";
        var parts = new List<PartSaisie>();
        foreach (var l in lignes)
        {
            var avant = erreurs.Count;
            void Refus(string message) => erreurs.Add(IssueGeste.Champ(SectionParts, ChampParts, $"Ligne {l.Rang} : {message}"));
            var siren = l[ColSiren].Replace(" ", "", StringComparison.Ordinal);
            DossierDebiteur? dossier = null;
            if (siren.Length == 0 && !papeete) Refus(CreationV2.Obligatoire(ColSiren) + " Le SIREN de la société dont les parts sont nanties.");
            else if (siren.Length > 0 && (siren.Length != 9 || !siren.All(char.IsAsciiDigit))) Refus($"« {ColSiren} » : 9 chiffres ({l[ColSiren]}).");
            else if (siren.Length > 0) dossier = await DossierAsync(geste, "d.Siren = @v", siren, ct);
            var denomination = l[ColDenomination].Length > 0 ? l[ColDenomination] : dossier?.Denomination ?? "";
            var forme = l[ColForme].Length > 0 ? l[ColForme] : dossier?.FormeJuridique ?? "";
            var codeGreffe = l[ColCodeGreffe].Length > 0 ? l[ColCodeGreffe] : dossier?.IdAdresse is { } adresse ? await CodeGreffeAsync(geste, adresse, ct) : null;
            if (denomination.Length == 0)
                Refus($"« {ColDenomination} » est obligatoire : {(siren.Length > 0 ? $"aucun dossier RCS ne porte le SIREN {siren}, " : "")}saisissez la dénomination de la société.");
            if (denomination.Length > 256) Refus($"« {ColDenomination} » : 256 caractères au plus.");
            if (forme.Length > 10) Refus($"« {ColForme} » : 10 caractères au plus.");
            else if (await HorsListeAsync(geste, "FORME_JURIDIQUE_UTI", ColForme, forme, ct) is { } refusForme) Refus(refusForme);
            if (codeGreffe?.Length > 4) Refus($"« {ColCodeGreffe} » : 4 caractères au plus.");
            if (l[ColNombreParts].Length > 64) Refus($"« {ColNombreParts} » : 64 caractères au plus.");
            if (l[ColNumerosParts].Length > 64) Refus($"« {ColNumerosParts} » : 64 caractères au plus.");
            decimal? valeur = null;
            if (l[ColValeurNominale].Length > 0)
            {
                if (decimal.TryParse(l[ColValeurNominale].Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture,
                                     out var v) && v >= 0)
                    valeur = decimal.Round(v, 4);
                else Refus($"« {ColValeurNominale} » : {l[ColValeurNominale]} n'est pas un montant.");
            }
            var monnaie = l[ColMonnaie].Length > 0 ? l[ColMonnaie].ToUpperInvariant() : monnaieParDefaut;
            if (monnaie.Length > 3) Refus($"« {ColMonnaie} » : un code de 3 lettres.");
            else if (await HorsListeAsync(geste, "MONNAIE", ColMonnaie, monnaie, ct) is { } refusMonnaie) Refus(refusMonnaie);
            var agree = CaseSaisie(l[ColCreancierAgree]);
            if (agree is null) Refus($"« {ColCreancierAgree} » : « oui » ou « non » ({l[ColCreancierAgree]}).");
            if (erreurs.Count > avant) continue;
            var abrege = forme.Length > 0 ? await FormeAbregeeAsync(geste, forme, ct) : null;
            parts.Add(new PartSaisie(siren, Vide(codeGreffe ?? ""), denomination, Vide(forme), dossier?.IdAdresse, Vide(l[ColNombreParts]), valeur, monnaie,
                Vide(l[ColNumerosParts]), agree == true, dossier?.IdDossier,
                "Parts sociales de " + (abrege is { Length: > 0 } ? $"la {abrege} " : "") + denomination));
        }
        return parts;
    }

    /// <summary>Un code tapé hors de sa liste (« SARLX ») : le refus à montrer ; null s'il y est, ou s'il est vide. RIG v2 l'acceptait ; la base de la V3 ne peut plus en porter un.</summary>
    private static async Task<string?> HorsListeAsync(GesteEnCours geste, string liste, string champ, string code, CancellationToken ct)
        => code.Length > 0 && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel(liste), code, ct) ? $"« {champ} » : {code} n'est pas un code de la liste du greffe." : null;

    /// <summary>L'abrégé d'édition de la forme juridique (FORME_JURIDIQUE_UTI.LibelleAbrege, la « SARL » de « Parts sociales de la SARL X »,
    /// OPEG_BIEN_CONCERNE.cs:211-216) ; null sans table, sans colonne ou sans abrégé.</summary>
    private static async Task<string?> FormeAbregeeAsync(GesteEnCours geste, string forme, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.FormeJuridique", "LibelleAbrege", ct)) return null;
        await using var r = await geste.LireAsync("SELECT LibelleAbrege FROM ref.FormeJuridique WHERE Code = @f", ct,
            new SqlParameter("@f", forme));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Vide(r.GetString(0).Trim()) : null;
    }

    /// <summary>Le code greffe de la commune de l'adresse <paramref name="idAdresse"/> (AdresseBase.Commune, AdresseBase.cs:821-828 : par son code INSEE, sinon par
    /// sa localité et son code postal ; CodeGreffe, OPE_PARTS_NANTIES.cs:129-132, FT 17168) ; null sans commune trouvée.</summary>
    private static async Task<string?> CodeGreffeAsync(GesteEnCours geste, int idAdresse, CancellationToken ct)
    {
        foreach (var colonne in new[] { "CodeGreffe", "CodeInsee", "Nom", "EstPerime" })
            if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.Commune", colonne, ct)) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) c.CodeGreffe FROM rcs.Adresse AS a
            JOIN ref.Commune AS c ON (a.CodeInsee IS NOT NULL AND c.CodeInsee = a.CodeInsee)
                                 OR (a.CodeInsee IS NULL AND c.Nom = a.Localite AND c.CodePostal = a.CodePostal)
            WHERE a.Id = @a
            ORDER BY CASE WHEN ISNULL(c.EstPerime, 0) = 0 THEN 1 ELSE 2 END, c.CodePostal
            """, ct, new SqlParameter("@a", idAdresse));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Vide(r.GetString(0).Trim()) : null;
    }

    // ------------------------------------------------------------ LA FORMALITÉ RSM (lot 38)

    /// <summary>La demande CINS posée par le flux RSM (DEMAT_RSM) : la demande, sa démat, les actes projetés de ses pièces, le compte du déclarant (null : aucun
    /// compte actif de cet abrégé).</summary>
    internal sealed record DemandeRsm(int IdDemande, string Numero, int IdDemat, IReadOnlyList<ActeSaisi> Actes, int? IdCompteDeclarant, string Uuid);

    /// <summary>
    /// La demande reçue par le flux RSM que l'agent valide (« Demande reçue par le flux RSM ») et les actes que ses pièces projettent ; null sans saisie. En
    /// rouge : une demande absente, qui n'est pas une inscription (CINS), déjà validée, refusée ou supprimée, sans formalité RSM (DEMAT_RSM.DMTRSM_ID_DMND), dont
    /// la formalité ne crée pas d'inscription (FORMALITE_INS_RSM) ou porte un autre type (DMTRSM_CATEGORIE_SURETE → TYPE_INSCRIPTION.R_TYPEINSCRI_NATIONAL,
    /// DematRsm.TypeInscriptionRig, :329-337) ; une décision (réclamer, refuser, attendre) -- sa réponse dématérialisée à Infogreffe n'est pas reprise ; une
    /// saisie par lot (PROC_CINSM ne reprend pas de formalité RSM) ; une réponse à réclamation.
    /// LES ACTES PROJETÉS (DematRsm.CreateActesEndettement, DematRsm.cs:414-448) : chaque pièce non supprimée (DEMAT_CREFO_PJ, dans l'ordre DMCOPJ_NUM_ORDRE) de
    /// catégorie « 2-ACTE » (TYPE_PJ_CREFO) donne un acte : sa nature, le premier code CODE_ACTE_END dont R_CODEACTEEN_TYPEPJCREF_VALEUR cite le type de la pièce
    /// (CODE_ACTE_END.GetCODE_ACTE_ENDByTypePjCrefo, :64-78), compatible avec le type à l'inscription (COMPATIBILITE_TYPEINS_ACTEEND.CPBTA_COMPATIBLE_INS) sauf
    /// l'indéterminé IND (DematRsm.GetCodeActeEndettement, :470-503) -- sinon la pièce est écartée, comme RIG v2 ; sa date, DMCOPJ_DATE_PIECE ; sa désignation, le
    /// texte par défaut de sa nature (ActeEndettement.Sauve, :153-156) ; son lien ACEND_ID_DMCOPJ. LE DÉCLARANT : body.client.numero_compte_greffe de
    /// DMTRSM_JSON_FORMALITE (IfgRsm.Json.cs:300-345), le client actif de cet abrégé (PROC_INSCRIPTION_GENERIQUE._PreparerFacturationRsm, :669-700).
    /// </summary>
    private static async Task<DemandeRsm?> LireDemandeRsmAsync(GesteEnCours geste, TypeLu? type, bool decision, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var numero = CreationV2.Saisi(geste, Inscription, ChampDemandeRsm);
        if (numero.Length == 0) return null;
        void Refus(string message) => erreurs.Add(IssueGeste.Champ(Inscription, ChampDemandeRsm, message));
        if (geste.Demande.Lot is { Length: > 0 })
        {
            Refus("Une formalité RSM se valide seule : la saisie en masse (PROC_CINSM) n'en reprend pas. Saisissez-la hors lot.");
            return null;
        }
        if (CreationV2.Saisi(geste, ReclamationRefusV2.Etape, ReclamationRefusV2.ChampDateReception).Length > 0)
        {
            Refus($"La formalité RSM est reprise par son numéro : videz « {ReclamationRefusV2.ChampDateReception} », qui sert à la réponse à une réclamation.");
            return null;
        }
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_RSM", ct))
        {
            Refus("La base du greffe n'a pas la table des formalités RSM (DEMAT_RSM) : aucune formalité n'y est reçue.");
            return null;
        }
        int idDemande, idDemat;
        string code, etat, typeFormalite, categorie, json, uuid;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, RTRIM(d.CodeFonction) AS Code, RTRIM(d.Etat) AS Etat, m.DMTRSM_ID_DMTRSM, m.DMTRSM_TYPE_FORMALITE,
                   m.DMTRSM_CATEGORIE_SURETE, m.DMTRSM_JSON_FORMALITE, m.DMTRSM_UUID_FORMALITE
            FROM rcs.Demande AS d LEFT JOIN v2.DEMAT_RSM AS m ON m.DMTRSM_ID_DMND = d.Id
            WHERE d.NumeroDemande = @n ORDER BY m.DMTRSM_ID_DMTRSM DESC
            """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) { Refus($"Aucune demande ne porte le numéro {numero}."); return null; }
            idDemande = r.GetInt32(0);
            code = FormeLigne.Texte(r, "Code");
            etat = FormeLigne.Texte(r, "Etat");
            idDemat = r.IsDBNull(3) ? 0 : r.GetInt32(3);
            typeFormalite = FormeLigne.Texte(r, "DMTRSM_TYPE_FORMALITE").Trim();
            categorie = FormeLigne.Texte(r, "DMTRSM_CATEGORIE_SURETE").Trim();
            json = FormeLigne.Texte(r, "DMTRSM_JSON_FORMALITE");
            uuid = FormeLigne.Texte(r, "DMTRSM_UUID_FORMALITE").Trim();
        }
        if (code != CodeProcessus) { Refus($"La demande {numero} n'est pas une demande d'inscription ({CodeProcessus}) : son processus est {code}."); return null; }
        if (etat is "V" or "T" or "O" or "X")
        {
            Refus($"La demande {numero} est déjà {(etat == "O" ? "refusée" : etat == "X" ? "supprimée" : "validée")} : sa formalité RSM est traitée.");
            return null;
        }
        if (idDemat == 0) { Refus($"La demande {numero} n'a pas été reçue par le flux RSM (aucune ligne DEMAT_RSM)."); return null; }
        if (!string.Equals(typeFormalite, FormaliteInscriptionRsm, StringComparison.OrdinalIgnoreCase))
        {
            Refus($"La formalité RSM de la demande {numero} est une {typeFormalite} : seule une {FormaliteInscriptionRsm} crée une inscription.");
            return null;
        }
        if (categorie.Length > 0 && type is not null)
        {
            string? typeRsm = null;
            await using (var r = await geste.LireAsync("SELECT TOP (1) Code FROM rcs.TypeSurete WHERE CodeNational = @c", ct, new SqlParameter("@c", categorie)))
                if (await r.ReadAsync(ct)) typeRsm = r.GetString(0);
            if (typeRsm is not null && typeRsm != type.Code)
                erreurs.Add(IssueGeste.Champ(Inscription, ChampType, $"La demande d'Infogreffe {numero} porte une inscription « {LecteurRechercheInscriptions.Clair("", typeRsm)} » : choisissez ce type."));
        }

        IReadOnlyList<ActeSaisi> actes = type is null ? [] : (await ActesDesPiecesAsync(geste, idDemat, type.Code, radiation: false, ct)).Actes;
        // Valider avec une pièce à qualifier ferait échouer l'archivage : seule la validation est bloquée (PROC_INSCRIPTION_GENERIQUE.DoVerifier, RIG v2 2026.6.6).
        if (!decision && await DemandeRsmV2.AQualifierAsync(geste, idDemat, ct) is { } aQualifier) Refus(aQualifier);
        return new DemandeRsm(idDemande, numero, idDemat, actes, await CompteDeclarantAsync(geste, json, ct), uuid);
    }

    /// <summary>Les actes que les pièces de la formalité <paramref name="idDemat"/> projettent sur une inscription de type <paramref name="type"/> (DematRsm.CreateActesEndettement), et chaque
    /// pièce d'acte écartée, avec sa raison aux mots de RIG v2. <paramref name="radiation"/> : la compatibilité se juge à la radiation (eSensCompatibilite, CPBTA_COMPATIBLE_RAD).</summary>
    internal static async Task<(List<ActeSaisi> Actes, List<string> Ecartees)> ActesDesPiecesAsync(GesteEnCours geste, int idDemat, string type, bool radiation, CancellationToken ct)
    {
        var (actes, ecartees) = (new List<ActeSaisi>(), new List<string>());
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_CREFO_PJ", ct)) return (actes, ecartees);
        var pieces = new List<(int Id, string Type, DateTime? Date, string Nom)>();
        await using (var r = await geste.LireAsync("""
            SELECT p.DMCOPJ_ID_DMCOPJ, RTRIM(p.DMCOPJ_TYPE_PJ_CREFO), p.DMCOPJ_DATE_PIECE, p.DMCOPJ_NOM_FICHIER
            FROM v2.DEMAT_CREFO_PJ AS p JOIN v2.TYPE_PJ_CREFO AS t ON t.R_TYPEPJCREF_VALEUR = p.DMCOPJ_TYPE_PJ_CREFO
            WHERE p.DMCOPJ_ID_DMTRSM = @d AND ISNULL(p.DMCOPJ_SUPPRIME, 0) = 0 AND UPPER(RTRIM(t.R_TYPEPJCREF_CATEG_PJ)) = @categ
            ORDER BY p.DMCOPJ_NUM_ORDRE, p.DMCOPJ_ID_DMCOPJ
            """, ct, new SqlParameter("@d", idDemat), new SqlParameter("@categ", CategoriePieceActe)))
            while (await r.ReadAsync(ct))
                pieces.Add((r.GetInt32(0), r.GetString(1), r["DMCOPJ_DATE_PIECE"] is DateTime d ? d : null, FormeLigne.Texte(r, "DMCOPJ_NOM_FICHIER")));
        foreach (var (idPiece, typePiece, datePiece, fichier) in pieces)
        {
            string? nature = null, designation = null;
            // Le « Contains » de RIG v2 sur « ;liste; » : par CHARINDEX (un « _ » du type serait un joker de LIKE), le « ; » en paramètre (la garde de lecture
            // refuse tout « ; » dans le texte d'une requête, LectureV2.cs:23).
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) Code, TexteParDefaut FROM rcs.TypeActeSurete WHERE CHARINDEX(@s + @p + @s, @s + TypesPiece + @s) > 0 ORDER BY Code
                """, ct, new SqlParameter("@p", typePiece), new SqlParameter("@s", ";")))
                if (await r.ReadAsync(ct)) (nature, designation) = (r.GetString(0), r.IsDBNull(1) ? null : Vide(r.GetString(1).Trim()));
            if (nature is null)
            {
                ecartees.Add($"{fichier} : le type de pièce {typePiece} n'est rattaché à aucune nature d'acte");
                continue;
            }
            if (nature != ActeIndetermine)
            {
                await using var r = await geste.LireAsync($"SELECT 1 FROM rcs.ActeParTypeSurete WHERE TypeSurete = @t AND TypeActe = @c AND {(radiation ? "EstAdmisRadiation" : "EstAdmisInscription")} = 1", ct,
                    new SqlParameter("@t", type), new SqlParameter("@c", nature));
                if (!await r.ReadAsync(ct))
                {
                    ecartees.Add($"{fichier} : l'acte {nature} n'est pas admis {(radiation ? "à la radiation" : "à l'inscription")} pour le type {type}");
                    continue;
                }
            }
            actes.Add(new ActeSaisi(nature, datePiece, null, null, null, null, null, null, designation, idPiece));
        }
        return (actes, ecartees);
    }

    /// <summary>Le compte du déclarant d'une formalité RSM, d'après son JSON conservé : illisible ou sans compte actif, RIG v2 n'en propose aucun (DematRsm.GetFormaliteEnvoyee, :388-402).</summary>
    internal static async Task<int?> CompteDeclarantAsync(GesteEnCours geste, string json, CancellationToken ct)
    {
        string? abrege = null;
        try
        {
            if (json.Length > 0 && JsonNode.Parse(json)?["body"]?["client"]?["numero_compte_greffe"] is JsonValue compte
                && compte.TryGetValue<string>(out var lu) && lu.Trim().Length > 0)
                abrege = lu.Trim();
        }
        catch (JsonException)
        {
            abrege = null;
        }
        int? idCompte = null;
        if (abrege is not null)
            await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM fac.ClientNomme WHERE Abrege = @a AND ISNULL(Statut, 'A') = 'A' ORDER BY Id", ct,
                             new SqlParameter("@a", abrege)))
                if (await r.ReadAsync(ct)) idCompte = r.GetInt32(0);
        return idCompte;
    }

    /// <summary>Les émetteurs des réponses à Infogreffe d'une formalité RSM (DematRsm.cs:41-49), qui bornent DEMAT_MAJFO, table partagée par quatre EDI.</summary>
    internal const string EmetteurReclamationRsm = "IFG_RSM_RECLAM", EmetteurFinRsm = "IFG_RSM_FIN", EmetteurAttenteRsm = "IFG_RSM_ATTENTE";

    /// <summary>Le dernier détail de l'événement attendu de la demande (EtpReclamRefus.EvtAttendu.EvenementsAttenduDetail.LastOrDefault, PROC_INSCRIPTION_GENERIQUE.cs:534-537) ;
    /// null sans événement.</summary>
    internal static async Task<int?> DernierDetailAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) dt.Id FROM rcs.Reclamation AS e JOIN rcs.ReclamationSuite AS dt ON dt.IdReclamation = e.Id
            WHERE e.IdDemande = @d AND e.TypeReclamation = @t ORDER BY dt.Id DESC
            """, ct, new SqlParameter("@d", idDemande), new SqlParameter("@t", TypeEvenement));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>
    /// LA RÉPONSE À INFOGREFFE D'UNE FORMALITÉ RSM (PROC_INSCRIPTION_GENERIQUE._PorterLaDecisionVersLEdi, :531-600 ; DematRsm.cs:134-320), dans la transaction du geste :
    ///   - les messages non encore émis (MAJFO_ID_FLUSOR vide) des trois émetteurs RSM sont abandonnés, sauf celui de la décision qui va s'y poser
    ///     (AnnulerMessagesEnAttente, :241-252) ;
    ///   - une réclamation (N) ou une attente (W) pose sa ligne DEMAT_MAJFO sortante (« S », numéro d'ordre suivant de la formalité et son indice, la demande, le
    ///     détail de la décision, non close) -- rien si ce détail a déjà la sienne, et le brouillon encore en attente de ce sens prend le nouveau détail
    ///     (_EnregistrerDecision, :161-200) ; une validation (V) ou un refus (O) pose la fin d'échange IFG_RSM_FIN, close, le détail s'il y en a un
    ///     (EnregistrerValidationRefus, :293-320) ;
    ///   - le mouvement au journal de la formalité (DematRsmLog.AjouterMouvement, DematRsmLog.cs:212-260) : Validation, Refus, Reclamation ou MiseEnAttente, sens
    ///     interne « I », gravité Info (3), visible du greffe, « Traitee », la phrase de RIG v2, l'état de la demande, la ligne DEMAT_MAJFO ; RIG v2 l'écrit après sa
    ///     transaction, la V3 dans la sienne (une décision annulée n'y laisse rien) ; l'agent, son utilisateur de RIG v2 (DMTLOG_ID_UTLST =
    ///     soc.Compte.IdV2, l'UTLST_ID_UTLST repris, Utilisateur.GetUtilisateurCourant, PROC_INSCRIPTION_GENERIQUE.cs:653-656).
    /// Comparé aux décisions RSM de la copie de RIG_DEV (DEMAT_MAJFO 298747 à 298780, DEMAT_RSM_LOG de leurs formalités, lus le 12/12/2026). Rend ce que le message en dit.
    /// </summary>
    internal static async Task<string> PorterDecisionRsmAsync(GesteEnCours geste, DemandeRsm rsm, string etat, int? idDetail, CancellationToken ct)
    {
        var emetteur = etat switch { "N" => EmetteurReclamationRsm, "W" => EmetteurAttenteRsm, _ => EmetteurFinRsm };
        var brouillon = etat is "N" or "W";
        await geste.EcrireAsync($"""
            DELETE FROM v2.DEMAT_MAJFO WHERE MAJFO_SENS = 'S' AND MAJFO_ID_FLUSOR IS NULL AND MAJFO_ID_DMTRSM = @d AND MAJFO_EMETTEUR IN (@r, @f, @a)
            {(brouillon ? "AND MAJFO_EMETTEUR <> @e" : "")}
            """, ct, new SqlParameter("@d", rsm.IdDemat), new SqlParameter("@r", EmetteurReclamationRsm), new SqlParameter("@f", EmetteurFinRsm),
            new SqlParameter("@a", EmetteurAttenteRsm), new SqlParameter("@e", emetteur));
        int? idMajfo = null;
        var quoi = etat switch { "N" => "réclamation", "W" => "mise en attente", "O" => "refus", _ => "validation" };
        string issue;
        if (!brouillon)
        {
            idMajfo = await geste.InsererAsync("v2.DEMAT_MAJFO", "MAJFO_ID_MAJFO", await LigneMajfoAsync(geste, rsm, emetteur, idDetail, true, ct), ct);
            issue = $"la fin d'échange ({quoi}) posée pour Infogreffe (DEMAT_MAJFO {idMajfo}, {emetteur})";
        }
        else if (idDetail is not { } detail) issue = $"sans détail d'événement attendu, aucune {quoi} n'est posée pour Infogreffe";
        else
        {
            int deja, enAttente;
            await using (var r = await geste.LireAsync("""
                SELECT (SELECT COUNT(*) FROM v2.DEMAT_MAJFO WHERE MAJFO_SENS = 'S' AND MAJFO_EMETTEUR = @e AND MAJFO_ID_DMTRSM = @d AND MAJFO_ID_EVATDT = @dt),
                       (SELECT ISNULL(MIN(MAJFO_ID_MAJFO), 0) FROM v2.DEMAT_MAJFO WHERE MAJFO_SENS = 'S' AND MAJFO_EMETTEUR = @e AND MAJFO_ID_FLUSOR IS NULL
                                                                                         AND MAJFO_ID_DMTRSM = @d)
                """, ct, new SqlParameter("@e", emetteur), new SqlParameter("@d", rsm.IdDemat), new SqlParameter("@dt", detail)))
            {
                await r.ReadAsync(ct);
                (deja, enAttente) = (r.GetInt32(0), r.GetInt32(1));
            }
            if (deja > 0) issue = $"sa {quoi} est déjà posée pour Infogreffe";
            else if (enAttente > 0
                     && await geste.EcrireAsync("UPDATE v2.DEMAT_MAJFO SET MAJFO_ID_EVATDT = @dt WHERE MAJFO_ID_MAJFO = @m AND MAJFO_ID_FLUSOR IS NULL", ct,
                            new SqlParameter("@dt", detail), new SqlParameter("@m", enAttente)) == 1)
            {
                idMajfo = enAttente;
                issue = $"sa {quoi} encore en attente d'émission vers Infogreffe prend ce détail (DEMAT_MAJFO {idMajfo})";
            }
            else
            {
                idMajfo = await geste.InsererAsync("v2.DEMAT_MAJFO", "MAJFO_ID_MAJFO", await LigneMajfoAsync(geste, rsm, emetteur, detail, false, ct), ct);
                issue = $"sa {quoi} posée pour Infogreffe (DEMAT_MAJFO {idMajfo}, {emetteur})";
            }
        }
        var (type, libelle) = etat switch
        {
            "N" => ("Reclamation", "Le greffier reclame une piece ou une precision au declarant."),
            "W" => ("MiseEnAttente", "Le greffier met la formalite en attente : l'echange se poursuit."),
            "O" => ("Refus", "Le greffier refuse la formalite."),
            _ => ("Validation", "Le greffier valide la formalite."),
        };
        int? idUtilisateur = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @c AND IdV2 IS NOT NULL", ct,
                         new SqlParameter("@c", geste.Agent.CompteWindows)))
            if (await r.ReadAsync(ct)) idUtilisateur = r.GetInt32(0);
        if (rsm.Uuid.Length > 0 && await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_RSM_LOG", ct))
            await geste.InsererAsync("v2.DEMAT_RSM_LOG", "DMTLOG_ID_DMTLOG", new Dictionary<string, object?>
            {
                ["DMTLOG_ID_UTLST"] = idUtilisateur,
                ["DMTLOG_UUID_FORMALITE"] = rsm.Uuid, ["DMTLOG_ID_DMTRSM"] = rsm.IdDemat, ["DMTLOG_ID_MAJFO"] = idMajfo,
                ["DMTLOG_TYPE_MOUVEMENT"] = type, ["DMTLOG_SENS"] = "I", ["DMTLOG_GRAVITE"] = 3, ["DMTLOG_VISIBLE_GREFFE"] = true, ["DMTLOG_LIBELLE"] = libelle,
                ["DMTLOG_ETAT_TRAITEMENT"] = "Traitee", ["DMTLOG_DATE_EVENEMENT"] = geste.Maintenant, ["DMTLOG_DATE_CREATION"] = geste.Maintenant,
                ["DMTLOG_ETAT_DEMANDE"] = etat,
            }, ct);
        return issue;
    }

    /// <summary>Une ligne DEMAT_MAJFO sortante de la formalité (DematMajfo.CreateDematMajfo, GetNumOrdrePlusUn, DematMajfo.cs:89-147) : sens « S », le numéro d'ordre
    /// suivant des lignes sortantes de la formalité et son indice, la demande, le détail, l'émetteur, close pour une fin d'échange, la date de création.</summary>
    private static async Task<Dictionary<string, object?>> LigneMajfoAsync(GesteEnCours geste, DemandeRsm rsm, string emetteur, int? idDetail, bool cloturee,
                                                                          CancellationToken ct)
    {
        short ordre;
        await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(MAJFO_NUM_ORDRE), 0) + 1 FROM v2.DEMAT_MAJFO WHERE MAJFO_ID_DMTRSM = @d AND MAJFO_SENS = 'S'", ct,
                         new SqlParameter("@d", rsm.IdDemat)))
            ordre = await r.ReadAsync(ct) ? Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture) : (short)1;
        return new Dictionary<string, object?>
        {
            ["MAJFO_ID_DMTRSM"] = rsm.IdDemat, ["MAJFO_SENS"] = "S", ["MAJFO_NUM_ORDRE"] = ordre, ["MAJFO_INDICE_TRANS"] = ordre.ToString(CultureInfo.InvariantCulture),
            ["MAJFO_ID_DMND"] = rsm.IdDemande, ["MAJFO_ID_EVATDT"] = idDetail is > 0 ? idDetail : null, ["MAJFO_EMETTEUR"] = emetteur, ["MAJFO_CLOTUREE"] = cloturee,
            ["MAJFO_DATE_CREATION"] = geste.Maintenant,
        };
    }

    // ------------------------------------------------------------ LE CLIENT PROPOSÉ (lot 38)

    /// <summary>
    /// Le client que RIG v2 propose à facturer (ETP_FACTU_INS._SetClientFactureSelected, ETP_FACTU_INS.cs:174-182), lu SANS RIEN ÉCRIRE : le PREMIER créancier
    /// nommé (_SetClientCreancier, :105-120 ; seul le premier compte, :186-191), client divers de son nom et de son adresse saisie ; sinon le PREMIER débiteur
    /// (_SetClientDebiteur, :145-160), de sa dénomination ou de son nom et de son adresse. Un client de mêmes nom et adresse est repris (FacturationV2.ClientDiversAsync) ;
    /// sans adresse, il est proposé tel quel et la préparation refuse « n'a pas d'adresse », comme RIG v2 (AddPseudoClient sans adresse, ETP_FACTU_RCS.cs:54-66 ;
    /// OPE_FACTU_GESTCOM.cs:980-984). Un abrégé saisi ou le compte du déclarant RSM passent devant (FacturationV2.ClientsAsync).
    /// </summary>
    private static async Task<FacturationV2.ClientChoisi?> ClientProposeAsync(GesteEnCours geste, DossierDebiteur deb, CancellationToken ct)
    {
        var creancier = PremierCreancier(geste);
        var civiliteCreancier = EstPhysique(creancier.Civilite) ? creancier.Civilite : "PM";
        if (creancier.Nom.Length > 0)
            return creancier.Adresse is { } a ? await FacturationV2.ClientDiversAsync(geste, civiliteCreancier, creancier.Nom, creancier.Prenoms, a, ct)
                                              : FacturationV2.ClientDiversSansAdresse(civiliteCreancier, creancier.Nom);
        var nom = deb.Denomination.Length > 0 ? deb.Denomination : $"{deb.Patronyme} {deb.Prenom}".Trim();
        if (nom.Length == 0) return null;
        var civilite = deb.Civilite.Length > 0 ? deb.Civilite : deb.Patronyme.Length == 0 ? "PM" : "";
        if (deb.IdAdresse is { } idAdresse) return await FacturationV2.ClientDiversAsync(geste, civilite, nom, null, idAdresse, ct);
        if (deb.Nouveau && deb.Adresse is { } saisie) return await FacturationV2.ClientDiversAsync(geste, civilite, nom, null, saisie, ct);
        return FacturationV2.ClientDiversSansAdresse(civilite, nom);
    }

    /// <summary>Le courrier au poids de l'envoi d'un S ou d'un T (PROC_CINS.cs:984-1007) : deux feuilles (l'inscription et la facture) à 5 g chacune, et une
    /// enveloppe de 5, 7 ou 15 g selon le nombre de feuilles que les réglages du greffe admettent (INS_MAX_FEUILLES_ENVELOPPE_DL, _C5, lus à 0 quand ils
    /// manquent, comme RIG v2). Le code 801 jusqu'à 20 g, 802 jusqu'à 50 g, 803, 804, 805 (Article.GetArticleCourrierByPoids, Article.cs:350-362), puis sa
    /// correspondance à la date de l'inscription (ARTICLE_CORRESP).</summary>
    internal static async Task<string> CodeFraisAuPoidsAsync(GesteEnCours geste, DateTime date, CancellationToken ct, int feuilles = 2)
    {
        var maxDl = Entier(await FacturationV2.ReglageAsync(geste, "INS_MAX_FEUILLES_ENVELOPPE_DL", ct));
        var maxC5 = Entier(await FacturationV2.ReglageAsync(geste, "INS_MAX_FEUILLES_ENVELOPPE_C5", ct));
        var enveloppe = feuilles <= maxDl ? 5 : feuilles <= maxC5 ? 7 : 15;
        var poids = 5 * feuilles + enveloppe;
        var code = poids <= 20 ? "801" : poids <= 50 ? "802" : poids <= 100 ? "803" : poids <= 250 ? "804" : "805";
        return await FacturationV2.CorrespondanceAsync(geste, code, date, ct) ?? code;
    }

    // fix-ok: correction (lot 52, 12/12/2026, refus du chef) -- cause mesurée : la facture du lot V3-26-000102 (copie de dev) portait une ligne 26-PNLM et une
    // ligne 26-121-1 PAR inscription ; RIG v2 les regroupe (RIG_DEV 26-018510, mère D2607900743 : 26-PNIG3 x 3, sa composition 26-95C x 3 pour 336,85 € TTC).
    /// <summary>
    /// Les articles tarifés de la demande mère <paramref name="mere"/>, sans facture, REGROUPÉS comme RIG v2 les calcule pour la facture du lot
    /// (PROC_CINSM._GetArticlesInscription, PROC_CINSM.cs:520-605 ; _DoGetArticles, :661-681) : l'article du type (commentaire « |N° … ») une ligne par code,
    /// sa quantité la somme et ses commentaires bout à bout (« - » entre eux, rien si le réglage CINS_FACT_DEBITEURS vaut 1 : :539-546 ; RIG_DEV
    /// « |N° 2026NP00030 : GC and CO (789194990|N° 2026NP00031 : … »), coupés à 8 000 caractères (:599-604) ; sa composition (ARTUT_ID_TITRE_LIE) de même,
    /// liée au titre gardé ; le 16-98 du certificat de dépôt (:573-582) et la demande de provision 801 (« Demande de provision |N° A|N° B », :589-597).
    /// Puis un seul 801 et un seul 802 (FT 13429, :665-672 : RIG v2 garde le dernier qu'il calcule -- après la provision, l'envoi des documents, puis ceux des
    /// commandes d'état). Les autres articles (commandes d'état, envoi) restent un par un, comme RIG v2 les ajoute. Le TTC d'une ligne regroupée est
    /// recalculé sur sa quantité, comme ArticleUtilise.CreateArticleUtilise (le HT × quantité × TVA arrondi, puis les charges) : la somme des lignes arrondies
    /// une à une différerait d'un centime (336,85 € = 3 × 112,283…). Rend ce que le message du geste en dit (vide : rien de regroupé).
    /// </summary>
    private static async Task<string> RegrouperArticlesDuLotAsync(GesteEnCours geste, CreationV2.DemandeCreee mere, DateTime dateInscription, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.ARTICLE_UTILISE", ct);
        bool avecCommentaire = colonnes.Contains("ARTUT_COMMENTAIRE"), avecTitre = colonnes.Contains("ARTUT_ID_TITRE_LIE");
        var lignes = new List<ArticleDuLot>();
        await using (var r = await geste.LireAsync($"""
            SELECT ARTUT_ID_ARTUT, ARTUT_CODE_ARTICLE, ISNULL(ARTUT_QUANTITE, 0), ISNULL(ARTUT_PRIX_UHT, 0), ISNULL(ARTUT_TAUX_TVA, 0),
                   ISNULL(ARTUT_MONTANT_BODACC, 0), ISNULL(ARTUT_MONTANT_INPI, 0), ISNULL(ARTUT_MONTANT_AUTRE, 0),
                   {(avecCommentaire ? "ARTUT_COMMENTAIRE" : "CAST(NULL AS varchar(1))")}, {(avecTitre ? "ARTUT_ID_TITRE_LIE" : "CAST(NULL AS int)")}
            FROM v2.ARTICLE_UTILISE WITH (UPDLOCK)
            WHERE ARTUT_ID_AFFRE = @affaire AND ARTUT_NUM_DEMANDE = @demande AND NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL
            ORDER BY ARTUT_ID_ARTUT
            """, ct, new SqlParameter("@affaire", mere.IdAffaire), new SqlParameter("@demande", mere.Numero)))
            while (await r.ReadAsync(ct))
                lignes.Add(new ArticleDuLot(r.GetInt32(0), r.GetString(1).Trim(), Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture),
                    Convert.ToDecimal(r.GetValue(3), CultureInfo.InvariantCulture), Convert.ToDouble(r.GetValue(4), CultureInfo.InvariantCulture),
                    Convert.ToDecimal(r.GetValue(5), CultureInfo.InvariantCulture), Convert.ToDecimal(r.GetValue(6), CultureInfo.InvariantCulture),
                    Convert.ToDecimal(r.GetValue(7), CultureInfo.InvariantCulture), r.IsDBNull(8) ? "" : r.GetString(8), r.IsDBNull(9) ? null : r.GetInt32(9)));

        var separateur = await FacturationV2.ReglageAsync(geste, "CINS_FACT_DEBITEURS", ct) == "1" ? "" : " - ";
        var code98 = await FacturationV2.CorrespondanceAsync(geste, "16-98", dateInscription, ct);
        string? Famille(ArticleDuLot a) => a.Titre is not null ? null
            : a.Commentaire.StartsWith("|N° ", StringComparison.Ordinal) ? "type"
            : a.Code == code98 && a.Commentaire.Length == 0 ? "16-98"
            : a.Code == "801" && a.Commentaire.StartsWith(CommentaireProvision, StringComparison.Ordinal) ? "provision" : null;
        var restantes = lignes.ToDictionary(a => a.Id);
        var titreGarde = new Dictionary<int, int>();
        // Le message ne cite aucun code d'article (contrôle final du plan-502d009e) : les lignes regroupées se lisent sur la facture.
        var regroupes = false;
        var envoisRetires = new List<string>();
        async Task FusionnerAsync(List<ArticleDuLot> groupe, string commentaire, int? titre)
        {
            var garde = groupe[0];
            var quantite = groupe.Sum(a => a.Quantite);
            decimal bodacc = groupe.Sum(a => a.Bodacc), inpi = groupe.Sum(a => a.Inpi), autre = groupe.Sum(a => a.Autre);
            var ttc = decimal.Round(garde.PrixUht * quantite * (decimal)(1 + garde.Taux / 100), 2, MidpointRounding.ToEven) + bodacc + inpi + autre;
            if (commentaire.Length > 8000) commentaire = commentaire[..7997] + "...";
            await geste.EcrireAsync($"""
                UPDATE v2.ARTICLE_UTILISE SET ARTUT_QUANTITE = @q, ARTUT_MONTANT_BODACC = @b, ARTUT_MONTANT_INPI = @i, ARTUT_MONTANT_AUTRE = @a, ARTUT_MONTANT_TTC = @t
                    {(avecCommentaire ? ", ARTUT_COMMENTAIRE = NULLIF(@c, '')" : "")}{(avecTitre && titre is not null ? ", ARTUT_ID_TITRE_LIE = @titre" : "")}
                WHERE ARTUT_ID_ARTUT = @id
                """, ct, new SqlParameter("@q", (short)quantite), new SqlParameter("@b", bodacc), new SqlParameter("@i", inpi), new SqlParameter("@a", autre),
                new SqlParameter("@t", ttc), new SqlParameter("@c", commentaire), new SqlParameter("@titre", (object?)titre ?? DBNull.Value),
                new SqlParameter("@id", garde.Id));
            foreach (var retire in groupe.Skip(1))
            {
                await geste.EcrireAsync("DELETE FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_ARTUT = @id", ct, new SqlParameter("@id", retire.Id));
                restantes.Remove(retire.Id);
            }
            restantes[garde.Id] = garde with { Quantite = quantite, Commentaire = commentaire };
            regroupes = true;
        }
        // L'article du type, le 16-98 et la provision : une ligne par code (et par prix, une version d'article par date).
        foreach (var groupe in lignes.Where(a => Famille(a) is not null).GroupBy(a => (Famille(a)!, a.Code, a.PrixUht, a.Taux)).Select(g => g.ToList()))
        {
            foreach (var a in groupe) titreGarde[a.Id] = groupe[0].Id;
            if (groupe.Count == 1) continue;
            var famille = Famille(groupe[0]);
            await FusionnerAsync(groupe, famille == "type" ? string.Join(separateur, groupe.Select(a => a.Commentaire))
                : famille == "provision" ? PrefixeProvision + string.Concat(groupe.Select(a => a.Commentaire[PrefixeProvision.Length..])) : "", null);
        }
        // La composition des titres regroupés : une ligne par code, liée au titre gardé.
        foreach (var groupe in lignes.Where(a => a.Titre is { } t && titreGarde.ContainsKey(t))
                                     .GroupBy(a => (titreGarde[a.Titre!.Value], a.Code, a.PrixUht, a.Taux)).Select(g => g.ToList()))
            if (groupe.Count > 1) await FusionnerAsync(groupe, groupe[0].Commentaire, titreGarde[groupe[0].Titre!.Value]);
        // FT 13429 : un seul 801 et un seul 802 ; RIG v2 garde le dernier qu'il calcule (la provision, puis l'envoi des documents, puis les commandes d'état).
        foreach (var envoi in new[] { "801", "802" })
        {
            var envois = restantes.Values.Where(a => a.Titre is null && a.Code == envoi)
                .OrderBy(a => a.Commentaire.StartsWith(PrefixeProvision, StringComparison.Ordinal) ? 0 : a.Commentaire == EnvoiDocuments ? 1 : 2).ThenBy(a => a.Id).ToList();
            foreach (var retire in envois.SkipLast(1))
            {
                await geste.EcrireAsync("DELETE FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_ARTUT = @id", ct, new SqlParameter("@id", retire.Id));
                envoisRetires.Add(retire.Commentaire.Length == 0 ? "sans commentaire" : $"« {retire.Commentaire} »");
            }
        }
        return (regroupes ? ", articles identiques regroupés" : "") +
               (envoisRetires.Count == 0 ? "" : $", frais d'envoi en double retirés ({string.Join(", ", envoisRetires)})");
    }

    /// <summary>Un article tarifé de la demande mère d'un lot, comme <see cref="RegrouperArticlesDuLotAsync"/> le lit.</summary>
    private sealed record ArticleDuLot(int Id, string Code, int Quantite, decimal PrixUht, double Taux, decimal Bodacc, decimal Inpi, decimal Autre,
                                       string Commentaire, int? Titre);

    /// <summary>Les inscriptions déjà écrites dans le lot de la demande mère <paramref name="idMere"/> (ses demandes filles CINS validées, DMND_ID_DMND_MERE)
    /// et la date de la première (FirstInscription, PROC_CINSM.cs:641).</summary>
    private static async Task<(int Nombre, DateTime? Premiere)> InscriptionsDuLotAsync(GesteEnCours geste, int idMere, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT COUNT(*), MIN(i.DateInscription) FROM rcs.DemandeLiee AS d JOIN rcs.Surete AS i ON i.Id = d.IdSurete
            WHERE d.IdDemandeMere = @m AND d.CodeFonction = @code
            """, ct, new SqlParameter("@m", idMere), new SqlParameter("@code", CodeProcessus));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetDateTime(1)) : (0, null);
    }

    /// <summary>La demande MÈRE du lot du geste : celle que la 1re ligne écrite du même lot a créée. Sa trace « a cree » porte l'identifiant du lot
    /// au journal des gestes, que les lignes suivantes retrouvent (comme EcrivainDepotsPcEnMasse.LotEnCoursAsync) ; null : pas de lot, ou aucune
    /// ligne écrite encore.</summary>
    private static async Task<CreationV2.DemandeCreee?> MereDuLotAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Lot is not { Length: > 0 } identifiant) return null;
        string? idMere = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) JSON_VALUE(Apres, '$.idDemandeLot') AS IdDemande FROM soc.Journal
            WHERE Ecran = @ecran AND Famille = 'demande' AND Verbe = 'a cree' AND JSON_VALUE(Apres, '$.identifiantLot') = @lot ORDER BY Id
            """, ct, new SqlParameter("@ecran", NomEcran), new SqlParameter("@lot", identifiant)))
            if (await r.ReadAsync(ct)) idMere = FormeLigne.Texte(r, "IdDemande");
        if (!int.TryParse(idMere, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        await using (var r = await geste.LireAsync("""
            SELECT NumeroDemande AS DMND_NUM_DEMANDE, IdAffaire AS DMND_ID_AFFRE FROM rcs.Demande WHERE Id = @id AND CodeFonction = @code
            """, ct, new SqlParameter("@id", id), new SqlParameter("@code", CodeDemandeMere)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(1))
                return new CreationV2.DemandeCreee(id, FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim(), r.GetInt32(1));
        return null;
    }

    /// <summary>Le client que la demande mère facture : celui de ses articles (EcritureFactures.FacturerDemandeAsync prend le client du premier
    /// article non facturé de l'affaire) ; null : aucun article encore.</summary>
    private static async Task<int?> ClientDuLotAsync(GesteEnCours geste, string numeroMere, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @m AND ARTUT_ID_CLIEN IS NOT NULL ORDER BY ARTUT_ID_ARTUT",
                                                   ct, new SqlParameter("@m", numeroMere)))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return null;
    }

    /// <summary>Vrai : la demande mère porte déjà un envoi (801 ou 802) sur ses articles. Un lot n'en porte qu'un (PROC_CINSM, FT 13429).</summary>
    private static async Task<bool> EnvoiDejaDuLotAsync(GesteEnCours geste, string numeroMere, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @m AND ARTUT_CODE_ARTICLE IN ('801', '802')",
                                                   ct, new SqlParameter("@m", numeroMere)))
            return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    /// <summary>Le numéro de la facture de la demande mère, si elle est déjà écrite : un lot facturé ne reçoit plus de ligne (la facture unique
    /// est écrite une fois, EcritureFactures.FacturerDemandeAsync : « il n'en crée pas une seconde »).</summary>
    private static async Task<string?> FactureDuLotAsync(GesteEnCours geste, string numeroMere, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) FACTU_NUMERO_FACTURE FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @m", ct,
                                                   new SqlParameter("@m", numeroMere)))
            if (await r.ReadAsync(ct)) return r.GetString(0).Trim();
        return null;
    }

    /// <summary>L'entreprise du répertoire qui porte ce SIREN et n'a AUCUN dossier RCS : un débiteur hors RCS déjà saisi. Null sinon.</summary>
    internal static async Task<DossierDebiteur?> EntrepriseSansDossierAsync(GesteEnCours geste, string siren, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) e.Id, e.Civilite, e.Denomination, e.FormeJuridique, e.SirenDeclare AS Siren, e.IdAdresse
            FROM rcs.Identite AS e JOIN rcs.Personne AS p ON p.Id = e.IdPersonne AND p.EstEntreprise = 1
            WHERE e.SirenDeclare = @v AND NOT EXISTS (SELECT 1 FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite WHERE i.IdPersonne = e.IdPersonne AND d.Genre = 'Rcs')
            ORDER BY e.EstCourante DESC, e.Id DESC
            """, ct, new SqlParameter("@v", siren));
        if (!await r.ReadAsync(ct)) return null;
        return new DossierDebiteur(r.GetInt32(0), "", FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Denomination"), "", "",
                                   FormeLigne.Texte(r, "FormeJuridique"), FormeLigne.Texte(r, "Siren"), r["IdAdresse"] is int a ? a : null);
    }

    /// <summary>Le dossier RCS (et son entreprise) qui répond à <paramref name="condition"/> : le dernier par identifiant.</summary>
    internal static async Task<DossierDebiteur?> DossierAsync(GesteEnCours geste, string condition, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) e.Id, d.NumeroGestion, e.Civilite, e.Denomination, e.Patronyme, e.Prenom, e.FormeJuridique, ISNULL(e.SirenDeclare, d.Siren) AS Siren, e.IdAdresse, d.Id AS IdDossier
            FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            WHERE d.Genre = 'Rcs' AND {condition}
            ORDER BY d.Id DESC
            """, ct, new SqlParameter("@v", valeur));
        if (!await r.ReadAsync(ct)) return null;
        return new DossierDebiteur(r.GetInt32(0), FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Denomination"),
            FormeLigne.Texte(r, "Patronyme"), FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "FormeJuridique"), FormeLigne.Texte(r, "Siren"),
            r["IdAdresse"] is int a ? a : null, IdDossier: r.GetInt32(r.GetOrdinal("IdDossier")));
    }

    // Les motifs qui bloquent le certificat de non-faillite (RIG v2 : CommandeEtatEndettement.BlocageCNF) : le texte est celui de l'écran.
    private const string MotifCnfHorsRcs = "Bloqué — le débiteur n'a pas de dossier RCS : pas de certificat de non-faillite hors RCS.",
                         MotifCnfPc = "Bloqué — procédure collective en cours et diffusable sur l'entreprise (ou plusieurs).",
                         MotifCnfX2 = "Bloqué — il existe un dossier plus récent de type X2 pour cette entreprise.",
                         MotifCnfMention = "Bloqué — une mention de procédure collective diffusable est inscrite sur ce dossier.",
                         MotifCnfKbis = "Bloqué — une mention de procédure collective diffusable figure sur le Kbis de ce dossier secondaire (X2).";

    /// <summary>Le motif qui bloque le certificat de non-faillite du premier débiteur, ou nul quand il se délivre. Porté de RIG v2
    /// (CommandeEtatEndettement.BlocageCNF, :470-560, appelé par OPE_COMMANDE_ETAT.TesterNonFaillite, :172-200), dans son ordre : une PC en cours et
    /// diffusable sur l'entreprise, ou deux PC ou plus (VerifSiPC « ENTR », même fichier ; la règle de LectureEntreprisesRequi.cs:52-57) ; un dossier plus
    /// récent de type X2 avant tout X1 ; une mention PC diffusable sur le dossier, sauf s'il est débiteur d'une PC ou porte une PC ; pour un X2, une mention
    /// PC diffusable sur son Kbis. Un débiteur hors RCS n'a pas de dossier : pas de certificat. Les avertissements de RIG v2 (hors ressort, dossier
    /// secondaire, radiation) ne bloquent pas : <see cref="CertificatAvertissementAsync"/> les dit.</summary>
    private static async Task<string?> CertificatBloqueAsync(GesteEnCours geste, DossierDebiteur deb, CancellationToken ct)
    {
        if (deb.NumeroGestion.Length == 0) return MotifCnfHorsRcs;
        await using (var r = await geste.LireAsync($"""
            SELECT (SELECT COUNT(*) FROM pcol.ProcedureCollective AS p WHERE {PersonnesRcs.MemePersonne("p.IdIdentite", "@e")}) AS Nombre,
                   CASE WHEN EXISTS (SELECT 1 FROM pcol.ProcedureCollective AS p
                                     LEFT JOIN pcol.MotifCloture AS cl ON cl.Code = p.MotifCloture
                                     WHERE {PersonnesRcs.MemePersonne("p.IdIdentite", "@e")}
                                       AND NOT (ISNULL(p.EstNonDiffusable, 0) = 1 AND {DebiteurPc.NonInscrit("p")} IS NULL)
                                       AND ISNULL(cl.EstArretDiffusion, 0) = 0 AND ISNULL(p.Etat, '') <> 'N')
                        THEN 1 ELSE 0 END AS Diffusable
            """, ct, new SqlParameter("@e", deb.IdEntreprise)))
        {
            if (await r.ReadAsync(ct) && (r.GetInt32(0) >= 2 || r.GetInt32(1) == 1)) return MotifCnfPc;
        }

        // Les dossiers non radiés de l'entreprise, le plus récent d'abord : un X2 (secondaire) qui n'est pas celui-ci, avant tout X1, bloque.
        var dossiers = new List<(int Id, string Type)>();
        await using (var r = await geste.LireAsync($"""
            SELECT d.Id, d.TypeRcs FROM rcs.Dossier AS d
            WHERE d.Genre = 'Rcs' AND {PersonnesRcs.MemePersonne("d.IdIdentite", "@e")} AND d.DateRadiation IS NULL
            ORDER BY d.DateImmatriculation DESC
            """, ct, new SqlParameter("@e", deb.IdEntreprise)))
        {
            while (await r.ReadAsync(ct)) dossiers.Add((r.GetInt32(0), FormeLigne.Texte(r, "TypeRcs").Trim()));
        }
        var x1Trouve = false;
        foreach (var (id, type) in dossiers)
        {
            if (type.Length == 2 && type[1] == '2' && !x1Trouve && id != deb.IdDossier) return MotifCnfX2;
            if (type.Length == 2 && type[1] == '1') x1Trouve = true;
        }

        // Une mention PC diffusable sur le dossier, sauf s'il est débiteur d'une PC ou porte une PC (CommandeEtatEndettement.cs:500-518).
        await using (var r = await geste.LireAsync("""
            SELECT 1 FROM rcs.Mention AS mo
            JOIN rcs.TypeMention AS cm ON cm.Code = mo.TypeMention
            WHERE mo.IdDossier = @d AND cm.Nature = 'P' AND mo.EstDiffusable = 1
              AND NOT EXISTS (SELECT 1 FROM pcol.DebiteurEtendu AS a WHERE a.IdDossier = @d)
              AND NOT EXISTS (SELECT 1 FROM pcol.ProcedureCollective AS p WHERE p.IdDossier = @d)
            """, ct, new SqlParameter("@d", deb.IdDossier)))
        {
            if (await r.ReadAsync(ct)) return MotifCnfMention;
        }

        // Pour un dossier X2 : une mention PC diffusable sur son Kbis (CommandeEtatEndettement.cs:519-534).
        string typeDossier = "";
        await using (var r = await geste.LireAsync("SELECT TypeRcs FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", deb.IdDossier)))
        {
            if (await r.ReadAsync(ct)) typeDossier = FormeLigne.Texte(r, "TypeRcs").Trim();
        }
        if (typeDossier.Length == 2 && typeDossier[1] == '2')
        {
            await using var kbis = await geste.LireAsync("""
                SELECT 1 FROM rcs.Mention AS mo
                JOIN rcs.TypeMention AS cm ON cm.Code = mo.TypeMention
                WHERE mo.IdDossier = @d AND cm.Nature = 'P' AND mo.EstDiffusable = 1
                """, ct, new SqlParameter("@d", deb.IdDossier));
            if (await kbis.ReadAsync(ct)) return MotifCnfKbis;
        }
        return null;
    }

    // fix-ok: extension (lot 52, 12/12/2026, refus du chef) -- cause lue : le NON REPRIS « les avertissements du certificat de non-faillite » ; RIG v2 les
    // affiche sans bloquer (OPE_COMMANDE_ETAT.TesterNonFaillite, :193-199), la V3 les taisait.
    /// <summary>L'avertissement que RIG v2 affiche SANS BLOQUER sur le certificat de non-faillite du débiteur <paramref name="deb"/>, ses blocages passés
    /// (<see cref="CertificatBloqueAsync"/>) : CommandeEtatEndettement.BlocageCNF (CommandeEtatEndettement.cs:519-555), dans son ordre -- un dossier secondaire
    /// (X2) : « CNF bloqué pour les dossiers secondaires » (son texte ; il rend vrai, le certificat se commande) ; sinon l'adresse hors du ressort du greffe
    /// (« Adresse hors-ressort », EstHorsRessort :610-638), puis un dossier radié (« Dossier radié », FDDA 15130 : autorisé ; rien si la radiation suit la date
    /// du réglage REQUI_DATE_SAISIE_PC), qui remplace le hors-ressort. OPE_COMMANDE_ETAT le met dans le titre de la case : « (motif - délivré à la date de
    /// travail) ». Null : rien à dire.</summary>
    private static async Task<string?> CertificatAvertissementAsync(GesteEnCours geste, DossierDebiteur deb, CancellationToken ct)
    {
        if (deb.NumeroGestion.Length == 0) return null;
        var typeDossier = "";
        DateTime? radiation = null;
        await using (var r = await geste.LireAsync("SELECT TypeRcs, DateRadiation FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", deb.IdDossier)))
            if (await r.ReadAsync(ct)) (typeDossier, radiation) = (FormeLigne.Texte(r, "TypeRcs").Trim(), r.IsDBNull(1) ? null : r.GetDateTime(1));
        if (typeDossier.Length == 2 && typeDossier[1] == '2') return "CNF bloqué pour les dossiers secondaires";
        string? raison = await HorsRessortAsync(geste, deb.IdAdresse, ct) ? "Adresse hors-ressort" : null;
        if (radiation is { } radie)
        {
            var reglage = await FacturationV2.ReglageAsync(geste, "REQUI_DATE_SAISIE_PC", ct);
            var autorise = reglage is { Length: > 0 } && DateTime.TryParse(reglage, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var seuil) && radie > seuil;
            if (!autorise) raison = "Dossier radié";
        }
        return raison;
    }

    /// <summary>CommandeEtatEndettement.EstHorsRessort (:610-638) : une adresse introuvable l'est ; une adresse française (pays FRA, vide dans la V3) à code
    /// postal l'est si sa commune n'est pas du ressort du greffe (<see cref="CodeGreffeAsync(GesteEnCours, int, CancellationToken)"/> : par son code INSEE, sinon sa
    /// localité et son code postal -- RIG v2 : CFE_CodeGeographique), ou, sans commune trouvée, si aucune commune de son code postal n'est du greffe (RIG v2 :
    /// RigChargerCodePostal, sur le fichier des communes de La Poste, que la V3 lit dans ref.Commune).</summary>
    private static async Task<bool> HorsRessortAsync(GesteEnCours geste, int? idAdresse, CancellationToken ct)
    {
        if (idAdresse is not { } id) return true;
        string pays, codePostal;
        await using (var r = await geste.LireAsync("SELECT ISNULL(RTRIM(Pays), ''), ISNULL(RTRIM(CodePostal), '') FROM rcs.Adresse WHERE Id = @a", ct, new SqlParameter("@a", id)))
        {
            if (!await r.ReadAsync(ct)) return true;
            (pays, codePostal) = (r.GetString(0), r.GetString(1));
        }
        if (pays is not ("" or "FRA") || codePostal.Length == 0) return false;
        if (await GreffeDuRessortAsync(geste, ct) is not { Length: > 0 } greffe) return false;
        if (await CodeGreffeAsync(geste, id, ct) is { } commune) return commune != greffe;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.Commune", "CodePostal", ct)) return false;
        await using var c = await geste.LireAsync("SELECT TOP (1) 1 FROM ref.Commune WHERE CodePostal LIKE @cp + '%' AND CodeGreffe = @g", ct,
            new SqlParameter("@cp", codePostal), new SqlParameter("@g", greffe));
        return !await c.ReadAsync(ct);
    }

    /// <summary>L'inscription à renouveler, lue comme la grille de RIG v2 la filtre (GetInscriptionsDuTresorARenouveler, Inscription.cs:1365-1386) ; <c>Debiteurs</c> : toutes les identités de ses
    /// débiteurs, pour qu'une entreprise qui a changé de nom reste la sienne.</summary>
    private sealed record Renouvelee(int Id, string Numero, string Type, DateTime DateInscription, DateTime? Peremption, bool Renouvelable, bool Radiee,
                                     string? Registre, int[] Debiteurs);

    private static async Task<Renouvelee?> RenouveleeAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        int id;
        string type, registre;
        DateTime date;
        DateTime? peremption;
        bool renouvelable;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id, TypeSurete, DateInscription, DatePeremption, EstRenouvelable, NumeroRegistre FROM rcs.Surete
            WHERE NumeroInscription = @n ORDER BY Id DESC
            """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) return null;
            id = r.GetInt32(0);
            type = FormeLigne.Texte(r, "TypeSurete");
            date = r["DateInscription"] is DateTime d ? d : default;
            peremption = r["DatePeremption"] is DateTime p ? p : null;
            renouvelable = r["EstRenouvelable"] is true;
            registre = FormeLigne.Texte(r, "NumeroRegistre");
        }
        bool radiee;
        await using (var r = await geste.LireAsync($"SELECT COUNT(*) FROM rcs.FormaliteSurete WHERE IdSurete = @id AND Nature = N'{SuretesRcs.Radiation}'", ct, new SqlParameter("@id", id)))
            radiee = await r.ReadAsync(ct) && Convert.ToInt32(r[0], CultureInfo.InvariantCulture) > 0;
        var debiteurs = new List<int>();
        await using (var r = await geste.LireAsync($"""
            SELECT n.Id FROM rcs.PartieSurete AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite JOIN rcs.Identite AS n ON n.IdPersonne = i.IdPersonne
            WHERE p.IdSurete = @id AND p.Qualite = N'{SuretesRcs.Debiteur}'
            """, ct, new SqlParameter("@id", id)))
            while (await r.ReadAsync(ct)) debiteurs.Add(r.GetInt32(0));
        return new Renouvelee(id, numero, type, date, peremption, renouvelable, radiee, registre.Length > 0 ? registre : null, [.. debiteurs]);
    }

    /// <summary>Une mention du renouvellement (RenouvelerInscription, Inscription.cs:1394-1409) : son type, son texte, la date de travail, un numéro
    /// de registre « EAR » de son année (Inscription.Sauve, :1838-1843), sans formalité ; « ne pas éditer dans le certificat » coché comme les
    /// quatre renouvellements CINS de RIG_DEV (REN1 ET REN2 à 1, lus le 03/12/2026 ; le code pose REN2 à faux, :1405).</summary>
    internal static async Task<string?> MentionRenouvellementAsync(GesteEnCours geste, int idInscription, string typeMention, string texte,
        DateTime date, CancellationToken ct)
    {
        var (registre, refus) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, date.Year, ct);
        if (registre is null) return refus;
        await SuretesRcs.AjouterFormaliteAsync(geste, idInscription, SuretesRcs.Mention, null, registre, ct, date, texte, typeMention, editee: true);
        return null;
    }

    /// <summary>Le type et son libellé (rcs.TypeSurete).</summary>
    private static async Task<TypeLu?> TypeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Libelle FROM rcs.TypeSurete WHERE Code = @t", ct, new SqlParameter("@t", code));
        return await r.ReadAsync(ct) ? new TypeLu(code, LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "Libelle"), code)) : null;
    }

    /// <summary>Une catégorie de bien incorporelle (TYPE_CATEGORIE_BIEN.IsIncorporel) : « Meubles incorporels » et les parts sociales.</summary>
    private static bool EstIncorporelle(string? categorie) => categorie is "9" or CategoriePartsSociales;

    /// <summary>
    /// L'ARTICLE DU TYPE (Inscription.GetCodeArticle, Inscription.cs:1220-1252 ; ArticlesInscriptionV2) : la clé du type et de la formalité dans RIG_PARAMETRE,
    /// au palier du montant retenu (celui de la monnaie du greffe, sinon 0). Pour G et NP, le MEUBLE de l'UNIQUE bien concerné (:1231-1246) : un bien saisi par sa
    /// désignation n'a pas de catégorie -- corporel pour un G, aucun article pour un NP ; une société dont les parts sont nanties est de catégorie 12, incorporelle
    /// (TYPE_CATEGORIE_BIEN.IsIncorporel) ; plusieurs biens, ou aucun : aucun article. Null, avec le motif, quand RIG v2 n'en trouverait aucun.
    /// </summary>
    private static async Task<(ArticlesInscriptionV2.ArticleCalcule? Article, string? Motif)> ArticleDuTypeAsync(GesteEnCours geste, string type, string formalite,
        IReadOnlyList<BienSaisi> biensSaisis, int societesNanties, decimal montantRetenu, CancellationToken ct)
    {
        string? meuble = null;
        if (type is TypeGage or TypeNantissementParts)
        {
            var biens = biensSaisis.Count + societesNanties;
            meuble = biens != 1 ? null : societesNanties == 1 || EstIncorporelle(biensSaisis[0].Categorie) ? "Incorporel" : type == TypeGage ? "Corporel" : null;
            if (meuble is null)
                return (null, $"L'article d'un {(type == TypeGage ? "gage" : "nantissement de parts")} se calcule sur un seul bien ; cette inscription en porte {biens}.");
        }
        return await ArticlesInscriptionV2.ArticleAsync(geste, type, formalite, meuble, montantRetenu, false, ct);
    }

    /// <summary>
    /// Le paramètre <paramref name="nom"/> du type <paramref name="type"/> (Inscription.parametre.cs:1564-1590) : la ligne du type activée au plus
    /// tard à <paramref name="date"/>, sinon celle du défaut (type vide) ; sans aucune ligne pour ce réglage, sa valeur d'origine sur le type
    /// (GetOldParamName). Null : aucun.
    /// </summary>
    internal static async Task<string?> ParametreAsync(GesteEnCours geste, string type, string nom, DateTime date, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Valeur FROM rcs.ReglageSurete WHERE Nom = @n AND (TypeSurete = @t OR TypeSurete IS NULL) AND DateActivation <= @d
            ORDER BY CASE WHEN TypeSurete IS NULL THEN 1 ELSE 0 END, DateActivation DESC
            """, ct, new SqlParameter("@n", nom), new SqlParameter("@t", type), new SqlParameter("@d", date)))
            if (await r.ReadAsync(ct)) return r.GetString(0).Trim();
        if (!ColonnesOrigine.TryGetValue(nom, out var colonne)) return null;
        await using var o = await geste.LireAsync($"SELECT {colonne} FROM rcs.TypeSurete WHERE Code = @t", ct, new SqlParameter("@t", type));
        if (!await o.ReadAsync(ct) || o.IsDBNull(0)) return null;
        return o.GetValue(0) switch { bool b => b ? "1" : "0", var v => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() };
    }

    // ---------------------------------------------------------------- LOT 39 : éditions sur demande, choix des éditions, facture de la commande d'état

    /// <summary>TYPE_INSCRIPTION.GetCodeProcessus ; vide pour un type sans processus (NP).</summary>
    internal static string ProcessusDuType(string type) => CodesProcessus.GetValueOrDefault(type, "");

    /// <summary>Le choix des éditions d'une demande qui n'en offre pas (PROC_REN, PROC_XINS) : le récépissé seul, chaque débiteur de l'inscription à son rang, sans commande d'état.</summary>
    internal static async Task EcrireChoixParDefautAsync(GesteEnCours geste, int idDemande, string type, int idInscription, CancellationToken ct)
    {
        var debiteurs = new List<(int, CommandeSaisie?, string)>();
        await using (var r = await geste.LireAsync($"SELECT Ordre FROM rcs.PartieSurete WHERE IdSurete = @i AND Qualite = N'{SuretesRcs.Debiteur}' ORDER BY Ordre, Id", ct, new SqlParameter("@i", idInscription)))
            while (await r.ReadAsync(ct)) debiteurs.Add((Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), null, ""));
        await EcrireTexteParametreAsync(geste, idDemande, TexteParametre(EditionsDemandees.Aucune, false, true, type, debiteurs), ct);
    }

    /// <summary>Le paramètre de la demande : le choix des éditions, <see cref="TexteParametre"/>.</summary>
    private static Task<int> EcrireTexteParametreAsync(GesteEnCours geste, int idDemande, string texte, CancellationToken ct)
        => geste.EcrireAsync("UPDATE rcs.Demande SET Parametre = @t WHERE Id = @id", ct,
            new SqlParameter("@t", System.Data.SqlDbType.NVarChar, -1) { Value = texte }, new SqlParameter("@id", idDemande));

    /// <summary>Le tribunal du greffe (ParametresInfoGreffe.NOM_TGI et ADRESSE_TGI, FT 17809) ; vides si la base ne les a pas (RIG v2 les pose tels quels).</summary>
    private static async Task<(string Nom, string Adresse)> TribunalAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) ISNULL(RTRIM(NomTgi), N''), ISNULL(RTRIM(AdresseTgi), N'') FROM ref.InformationGreffe", ct);
        return await r.ReadAsync(ct) ? (r.GetString(0), r.GetString(1)) : ("", "");
    }

    /// <summary>Les éditions sur demande retenues (OPEG_EDITIONS.GetEditions, OPEG_EDITIONS.cs:153-167) : INPI, certificat de mention en marge, certificat de
    /// dépôt annexé au bordereau, demande de provision, réquisition de mention en marge, certificat de transfert de warrant.</summary>
    private sealed record EditionsDemandees(bool Inpi, bool CertificatMention, bool Depot, bool Provision, bool Requisition, bool TransfertWarrant)
    {
        public static readonly EditionsDemandees Aucune = new(false, false, false, false, false, false);
    }

    /// <summary>
    /// Les éditions sur demande de l'étape « Éditions », lues AVANT toute écriture. Une réclamation, une attente ou un refus n'en édite aucune
    /// (DoGenererEditions n'est appelée qu'à la validation, PROC_CINS.cs:785-804) : cochées, elles sont en rouge. Le certificat de mention en marge est
    /// coché d'office quand la mention est complète (SetEtatCertificatMentionMarge, OPEG_EDITIONS.cs:119-131), celui du transfert d'un warrant « par
    /// transfert » (OpeWarrant_IsTransfertChangementValeur, :80-89) : « Sans … » les retire. La demande de provision ET le certificat de mention en marge
    /// mettent tous deux la lettre LOT2_ARECLAE_4_IMP dans le dictionnaire des éditions de RIG v2 (PROC_INSCRIPTION_GENERIQUE.cs:929-940) : la clé en
    /// double arrête sa validation -- la V3 le refuse au champ.
    /// </summary>
    private static EditionsDemandees LireEditionsDemandees(GesteEnCours geste, bool decision, bool mentionComplete, bool transfert, List<ChampEnErreur> erreurs)
    {
        bool C(string champ) => Coche(geste.Valeur(EditionsRcsV2.Etape, champ));
        string[] aCocher = [EditionInpi, EditionDepot, EditionProvision, EditionRequisition];
        if (decision)
        {
            foreach (var champ in aCocher.Where(C))
                erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, champ, $"« {champ} » ne s'édite qu'à la validation de l'inscription : " +
                                                                         "décochez-la pour une réclamation, une mise en attente ou un refus."));
            return EditionsDemandees.Aucune;
        }
        var demandees = new EditionsDemandees(C(EditionInpi), mentionComplete && !C(SansCertificatMention), C(EditionDepot), C(EditionProvision),
                                              C(EditionRequisition), transfert && !C(SansCertificatTransfert));
        if (demandees is { Provision: true, CertificatMention: true })
            erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, EditionProvision, "La demande de provision ne s'édite pas avec le certificat de mention en marge : ils partent dans la même lettre. " +
                $"Décochez « {EditionProvision} » ou cochez « {SansCertificatMention} »."));
        return demandees;
    }

    /// <summary>Un article de titre contient-il déjà <paramref name="code"/> dans sa composition (PROC_CINS.cs:926-935, Article.LitComposition) ?
    /// <paramref name="titre"/> est pris à sa version de <paramref name="date"/>, comme GetCodeArticle le rend.</summary>
    private static async Task<bool> DansCompositionAsync(GesteEnCours geste, string titre, string code, DateTime date, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "fac.ArticleComposant", ct)) return false;
        var version = await FacturationV2.CorrespondanceAsync(geste, titre, date, ct) ?? titre;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM fac.ArticleComposant AS c
            JOIN fac.Article AS p ON p.Id = c.IdArticle JOIN fac.Article AS f ON f.Id = c.IdArticleCompris
            WHERE RTRIM(p.CodeArticle) = @t AND RTRIM(f.CodeArticle) = @c
            """, ct, new SqlParameter("@t", version), new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }

    /// <summary>Les articles par défaut d'un type commandé dans l'état d'endettement (CommandeEtatEndettement.GetArticlesByCommande, CommandeEtatEndettement.cs:
    /// 383-430) : le réglage REQUI_INS_&lt;type&gt; du greffe, sinon cet article. Absents : R (désactivé), E (compris dans P), X (traité à part).</summary>
    private static readonly IReadOnlyDictionary<string, string> ArticlesEtatParType = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["N"] = "21-PNFCE", ["J"] = "21-PNNJE", ["V"] = "21-PNVFE", ["A"] = "21-PNFAE", ["B"] = "21-PNAGE", ["O"] = "21-PNMOE", ["S"] = "21-PNSSE",
        ["M"] = "21-PNANE", ["T"] = "21-PNPTE", ["P"] = "21-PNPEE", ["C"] = "21-PNCBE", ["L"] = "21-PNLR", ["W"] = "21-PNWWE", ["I"] = "21-PNMIE",
        ["D"] = "21-PNDCE", ["F"] = "21-PNPDE", ["K"] = "21-PNGSE", ["G"] = "21-PNGDE", ["Y"] = "21-PNSCE", ["H"] = "21-PNHFE", ["Z"] = "21-PNNJE",
        ["Q"] = "21-PNHFE", ["JF"] = "21-PNGDE", ["NP"] = "21-PNGDE", ["SF"] = "21-PNGDE", ["SP"] = "21-PNGDE", ["SM"] = "21-PNGDE", ["WA"] = "21-PNGDE",
        ["U"] = "21-PNINS",
    };

    /// <summary>
    /// LA FACTURE DES COMMANDES D'ÉTAT (CommandeEtatEndettement.GenererLesArticlesCommandeEtatEndettement, CommandeEtatEndettement.cs:317-342, ajoutée aux
    /// articles de l'inscription par PROC_CINS.DoGetArticles, PROC_CINS.cs:1025-1028) : pour chaque débiteur commandé (GetArticlesByCommande, :344-447),
    /// regroupés par code dans sa commande -- le Kbis du dossier du PREMIER débiteur (KBIS et 213 ; KEIRL et 256 pour un I1 ou I2 ; KAC et 223 pour un AC) ;
    /// le certificat de non-faillite (26-REQUI, 26-1, 26-2) ; chaque type de l'état (réglage REQUI_INS_&lt;type&gt;, sinon <see cref="ArticlesEtatParType"/>),
    /// avec le titre 21-99 une fois pour J, A ou B sans N (FDNC 15434) ; X à part (REQUI_INS_X, 21-PNXE) ; l'envoi 802 si les frais postaux sont facturés.
    /// Le nom du dossier du premier débiteur commente le Kbis, le 26-REQUI et les types (GetNomDossierByFirstDebiteur, Inscription.cs:608-610).
    /// </summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesCommandesAsync(GesteEnCours geste, DossierDebiteur premier,
        IEnumerable<(CommandeSaisie Commande, string[] Types)> commandes, bool fraisPostaux, CancellationToken ct)
    {
        var resultat = new List<FacturationV2.ArticleDemande>();
        var nomDossier = premier.IdDossier == 0 ? "" : premier.Denomination.Length > 0 ? premier.Denomination : $"{premier.Patronyme} {premier.Prenom}".Trim();
        string typeRcs = "";
        if (premier.IdDossier != 0)
            await using (var r = await geste.LireAsync("SELECT ISNULL(RTRIM(TypeRcs), '') FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", premier.IdDossier)))
                if (await r.ReadAsync(ct)) typeRcs = r.GetString(0);
        foreach (var (c, types) in commandes)
        {
            var articles = new List<FacturationV2.ArticleDemande>();
            void Gerer(string code, string commentaire)
            {
                var i = articles.FindIndex(a => a.Code == code);
                if (i < 0) articles.Add(new(code, 1, commentaire));
                else articles[i] = articles[i] with { Quantite = articles[i].Quantite + 1 };
            }
            if (c.Kbis)
            {
                var (kbis, extrait) = typeRcs is "I1" or "I2" ? ("KEIRL", "256") : typeRcs == "AC" ? ("KAC", "223") : ("KBIS", "213");
                articles.Add(new(kbis, 1, nomDossier));
                articles.Add(new(extrait, 1, ""));
            }
            if (c.Certificat)
            {
                articles.Add(new("26-REQUI", 1, nomDossier));
                articles.Add(new("26-1", 1, ""));
                articles.Add(new("26-2", 1, ""));
            }
            var njaFait = types.Any(x => string.Equals(x, "N", StringComparison.OrdinalIgnoreCase));
            foreach (var type in types.Select(x => x.ToUpperInvariant()))
            {
                if (!ArticlesEtatParType.TryGetValue(type, out var parDefaut)) continue;
                Gerer(await FacturationV2.ReglageAsync(geste, $"REQUI_INS_{type}", ct) is { Length: > 0 } regle ? regle : parDefaut, nomDossier);
                if (type is "J" or "A" or "B" && !njaFait) { Gerer("21-99", nomDossier); njaFait = true; }
            }
            foreach (var _ in types.Where(x => string.Equals(x, "X", StringComparison.OrdinalIgnoreCase)))
                Gerer(await FacturationV2.ReglageAsync(geste, "REQUI_INS_X", ct) is { Length: > 0 } regleX ? regleX : "21-PNXE", nomDossier);
            if (fraisPostaux) Gerer("802", "");
            resultat.AddRange(articles);
        }
        return resultat;
    }

    /// <summary>
    /// LE CHOIX DES ÉDITIONS GARDÉ DANS LA DEMANDE (PROC_INSCRIPTION_GENERIQUE.SauveEditionsInscription, :844-857, à la préparation du tableau des éditions,
    /// :737-742, pour toute décision) : DMND_TEXTE_PARAMETRE reçoit EditionsInscription sérialisé comme RIG v2 (AmiSerialisation.SerializeObjetToString ;
    /// EditionsInscription.Xml.cs) -- les éditions de l'étape (OPEG_EDITIONS.GetEditions : la lettre d'envoi, le récépissé, le bordereau toujours vrai, le
    /// certificat de déclaration de créance pour un D), une entrée par débiteur et sa commande d'état (OPEG_DEBITEUR.GetEditionsCommandesEtatsDebiteur,
    /// :672-684), le bateau vide (non repris), puis les libellés cochés. Forme mesurée sur D2632300111 de la copie de RIG_DEV (09/12/2026) : en-tête UTF-8,
    /// fins de ligne CRLF, deux espaces d'indentation, les textes nuls omis, 74 sauts de ligne pour un débiteur sans commande.
    /// </summary>
    private static string TexteParametre(EditionsDemandees e, bool lettreEnvoi, bool recepisse, string typeInscription,
                                         IReadOnlyList<(int Ordre, CommandeSaisie? Commande, string Types)> debiteurs, bool etatNavire = false)
    {
        static string B(bool v) => v ? "true" : "false";
        var x = new System.Text.StringBuilder();
        void L(int retrait, string ligne) => x.Append(new string(' ', retrait * 2)).Append(ligne).Append("\r\n");
        // Les éditions de l'étape, dans l'ordre des propriétés d'EditionsCommandeEtats (EditionsInscription.Xml.cs:20-57) et leurs libellés (Description).
        (string Nom, string Libelle, bool Valeur)[] etape =
        [
            ("CertificatInpi", "Certificat Inpi", e.Inpi), ("CertificatMma", "Certificat de mention en marge", e.CertificatMention),
            ("CertificatDepotBordereau", "Certificat de dépôt annexé au bordereau", e.Depot), ("RecepisseInscription", "Récépissé d'inscription", recepisse),
            ("LettreEnvoi", "Lettre d'envoi", lettreEnvoi), ("DemandeProvision", "Demande de provision", e.Provision),
            ("RequisitionMma", "Réquisition de mention en marge", e.Requisition), ("RequisitionMmaEtCourrierType", "Réquisition de mention marge et courrier type", false),
            ("CertificatDeclarationCreance", "Certificat déclaration de créance", typeInscription == "D"),
            ("BordereauNumerisation", "Bordereau de numérisation", true), ("CertificatTransfertWA", "Certificat transfert warrant agricole", e.TransfertWarrant),
        ];
        void Commande(int retrait, IEnumerable<(string Nom, string Libelle, bool Valeur)> editions, bool etat, bool kbis, bool certificat, string? types, bool navire = false)
        {
            foreach (var (nom, _, valeur) in editions) L(retrait, $"<{nom}>{B(valeur)}</{nom}>");
            L(retrait, $"<EtatEndettement>{B(etat)}</EtatEndettement>");
            L(retrait, $"<KbisCheckedCommandeEtatEndettement>{B(kbis)}</KbisCheckedCommandeEtatEndettement>");
            L(retrait, $"<CertifNonFailliteCheckedCommandeEtatEndettement>{B(certificat)}</CertifNonFailliteCheckedCommandeEtatEndettement>");
            if (types is not null) L(retrait, types.Length == 0 ? "<TypeInsCommandeEtatEndettement />" : $"<TypeInsCommandeEtatEndettement>{System.Security.SecurityElement.Escape(types)}</TypeInsCommandeEtatEndettement>");
            L(retrait, "<AllTypeInsCheckCommandeEtatEndettement>false</AllTypeInsCheckCommandeEtatEndettement>");
            L(retrait, $"<EtatEndettementBateau>{B(navire)}</EtatEndettementBateau>");
        }
        var aucune = etape.Select(t => (t.Nom, t.Libelle, false)).ToArray();
        x.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n");
        L(0, "<EDITIONS_INSCRIPTION xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">");
        L(1, "<EDITIONS_COMMANDES_ETATS>");
        Commande(2, etape, false, false, false, null);
        L(1, "</EDITIONS_COMMANDES_ETATS>");
        foreach (var (ordre, commande, types) in debiteurs)
        {
            L(1, "<EDITIONS_DEBITEURS>");
            L(2, $"<NumOrdreDebiteur>{ordre.ToString(CultureInfo.InvariantCulture)}</NumOrdreDebiteur>");
            L(2, "<CommandeEtats>");
            Commande(3, aucune, commande is not null, commande?.Kbis == true, commande?.Certificat == true, commande is null ? "" : types);
            L(2, "</CommandeEtats>");
            L(1, "</EDITIONS_DEBITEURS>");
        }
        L(1, "<EDITIONS_BATEAU>");
        L(2, "<CommandeEtats>");
        Commande(3, aucune, false, false, false, null, etatNavire);
        L(2, "</CommandeEtats>");
        L(1, "</EDITIONS_BATEAU>");
        var cochees = etape.Where(t => t.Valeur).Select(t => t.Libelle).ToList();
        foreach (var liste in new[] { "EditionsChecked", "EditionsCommandesEtatsChecked" })
        {
            if (cochees.Count == 0) { L(1, $"<{liste} />"); continue; }
            L(1, $"<{liste}>");
            foreach (var libelle in cochees) L(2, $"<string>{System.Security.SecurityElement.Escape(libelle)?.Replace("&apos;", "'")}</string>");
            L(1, $"</{liste}>");
        }
        L(1, "<EditionsDebiteursChecked />");
        L(1, "<EditionsBateauChecked />");
        x.Append("</EDITIONS_INSCRIPTION>");
        return x.ToString();
    }

    /// <summary>Le code du greffe d'une ville du RCS saisie : « 7501 » ou « 7501 · GTAE Paris » (la liste de l'écran, DomaineInscriptions.VillesRcs).</summary>
    internal static string CodeVille(string saisie) => saisie.Split(" · ", 2)[0].Trim().ToUpperInvariant();

    /// <summary>Le refus d'une ville du RCS saisie (null : vide ou acceptée) : son code doit être un greffe de CODE_GREFFE utilisable en saisie, la liste de
    /// RIG v2 (ULT_COMBO_CODE_GREFFE.cs:9-10) ; une valeur hors de la liste est une erreur (MetierValeurInexistanteErreur, OPE_CREANCIER.Designer.cs:182).</summary>
    private static async Task<string?> VilleRcsRefuseeAsync(GesteEnCours geste, string saisie, CancellationToken ct)
    {
        var code = CodeVille(saisie);
        if (code.Length == 0) return null;
        if (code.Length > 4) return $"« {ChampVilleRcs} » : {saisie} n'est pas un greffe de la liste : choisissez-le dans la liste.";
        if (!await DemandeClotureeV2.TableAsync(geste, "ref.Greffe", ct)) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM ref.Greffe WHERE RTRIM(Code) = @c AND ISNULL(EstActif, 0) = 1
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? null : $"« {ChampVilleRcs} » : {code} n'est pas un greffe de la liste : choisissez-le dans la liste.";
    }

    internal static int Entier(string? valeur) => int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static string? Vide(string valeur) => valeur.Length > 0 ? valeur : null;
}

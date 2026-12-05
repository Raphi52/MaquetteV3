using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Inscriptions d'endettement » (PROC_CINS ; sa saisie en masse PROC_CINSM est le mode « Par lot » de la Saisie) : CRÉER une inscription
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
/// CONTRÔLES, avant toute écriture, TOUS À LA FOIS, chacun sur son champ (champs en rouge, lot 1 du plan) :
///   - le débiteur : un numéro de gestion ou un SIREN, qui désignent un dossier RCS (le même s'ils sont saisis tous les deux), OU le numéro
///     d'un NON-INSCRIT seul (v2.NON_INSCRIT, débiteur hors RCS : son entreprise est DBEND_ID_RPRTR, comme RIG v2, OPEG_DEBITEUR.cs:594-601) ;
///   - le type d'inscription : obligatoire (OPE_TYPE_INSCRIPTION, passage en saisie), connu de TYPE_INSCRIPTION ; une inscription sur
///     bateau (H, Q, SF, SM, JF) n'est pas reprise (le bateau, sa copropriété et la blockchain des hypothèques maritimes,
///     Inscription.cs:1691-1708, Inscription.IsInscriptionBlockchain) ;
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
///   - la CRÉANCE (CREANCE_END, fiche rec.Creance) : liquide et évaluée, la monnaie (EUR, XPF à Papeete : Inscription.DeviseParDefaut,
///     Inscription.cs:1202-1205), le montant total, la date d'expiration, les cases à faux (valeurs de RIG_DEV pour une saisie simple) ;
///   - l'INSCRIPTION (INSCRIPTION, fiche rec.Inscription) : la créance, le numéro d'inscription de la série du type (TypeNumeroMetier) et
///     le numéro de registre de la série « EAR » de l'année de l'inscription (Numerotation.Generer, Inscription.cs:1727-1732 -- num.Attribuer
///     dans la transaction), le type, la date d'inscription, la date d'effet (la même), la date de péremption (+ NbAnneeDeValidite ans et
///     NbMoisDeValidite mois ; aucune si les deux sont nuls), la date de diffusion (+ NbMoisAvantDiffusion mois et NbJoursAvantDiffusion
///     jours), renouvelable (IsRenouvelable), état info « 1 », état VAX « 0101 » (OPE_TYPE_INSCRIPTION.cs:51-58 ; son état de transmission
///     « M » est une colonne propre à RIG v2, que la remontée d'une fiche créée par la V3 pose à « N » : FichesV3.cs:207-208),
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
///     ville du RCS, son adresse (ADRESSE_BASE, fiche rec.Adresse) et son DOMICILE ÉLU (DOMICILE_ELU : le texte saisi, l'adresse du créancier) ;
///   - le BIEN CONCERNÉ (BIEN_CONCERNE, Inscription.cs:1759-1771) : ordre 1, sa désignation ;
///   - le DÉBITEUR (DEBITEUR_END, Inscription.cs:1792-1827) : le répertorié (l'entreprise du dossier), son adresse, ordre 1, civilité,
///     forme juridique, dénomination ou patronyme et prénoms, SIREN ;
///   - la FORMALITÉ (FORMALITE_ENDETTEMENT, Inscription.cs:1885-1890) : l'inscription, la date, le numéro de registre ;
///   - la DEMANDE CINS validée (PROC_CINS.DoSauveAfterEtape, PROC_CINS.cs:205-213) : l'inscription, la formalité, le numéro indicatif (le
///     numéro d'inscription), le nom (Inscription.NomDemandeValidee : « débiteurs (INS_xx) »), les numéros (le registre), la date de
///     validation ; son affaire, son arrivée, sa catégorie et sa ligne du rapport général (CreationV2.CreerDemandeAsync, EnregistrerDemandeAsync) ;
///   - la COMMANDE D'ÉTAT D'ENDETTEMENT (EcrireCommandeEtatAsync, PROC_CINS.cs:286-310) : cochée à la validation, la pseudo-variable DATE_CERTIFICAT
///     (la date de l'inscription) et COMMANDE_ETAT_ENDETTEMENT au débiteur, en attente (état 1), origine ENTREPRISE, avec les types saisis (« C, L »)
///     et le Kbis (au moins un type, OPE_COMMANDE_ETAT.cs:87-89 ; pas de Kbis pour un non-inscrit, OPE_COMMANDE_ETAT.cs:91-93) ;
///   - la FACTURE (FacturationV2.EcrireAsync, lot 3) des articles de PROC_CINS.DoGetArticles (PROC_CINS.cs:409-580) : l'article du type
///     (commentaire « | : débiteurs », PROC_CINS.cs:444-446) et les frais postaux d'envoi des documents (801 pour C et L, 802 sinon,
///     PROC_CINS.cs:539-557 ; un S ou un T se facture AU POIDS : PROC_CINS.cs:984-1005, CodeFraisAuPoidsAsync) quand le paramètre FacturerFraisPostaux du type le veut (FT 14804, PROC_CINS.cs:118-119) ou que l'agent coche
///     la case. L'ARTICLE DU TYPE : RIG v2 le lit dans la table commune RIG_PARAMETRE (INSCRIPTION_CODE_ARTICLE et INSCRIPTION_BORNE_PALIER,
///     Inscription.parametre.cs:583-588, 1456-1562), que la V3 ne reprend pas ; la V3 lit les colonnes d'article de TYPE_INSCRIPTION
///     (R_TYPEINSCRI_ARTICLE_INS_SANS_PALIER, _PALIER1 à 4) aux paliers de Inscription.cs:2188-2196 (7 800, 20 800,
///     41 600 € ; 100 000 et 10 000 000 € pour l'hypothèque maritime) -- mesuré sur RIG_DEV le 03/12/2026, ce sont les articles facturés
///     (L : 16-PNLM -> 26-PNLM ; C : 16-PNCB -> 26-PNCB ; V au palier 1 : 16-PNVF1 -> 26-PNVF1). Un type sans article dans ces colonnes (G,
///     NP : l'article suit la catégorie du bien) : l'agent saisit l'article (« Facturation › Articles » en rouge sinon). UN RENOUVELLEMENT
///     aussi : RIG v2 prend l'article de la formalité REN dans RIG_PARAMETRE (Inscription.GetCodeArticle, PROC_CINS.cs:424-437) ; la colonne
///     R_TYPEINSCRI_ARTICLE_REN_SANS_PALIER est son « ancien traitement », en commentaire (PROC_CINS.cs:412-413, 441-445) -- mesuré dans
///     RIG_DEV le 04/12/2026 : la colonne du Trésor vaut 16-PNPTRE, mais ses renouvellements sont facturés PNPTRS (« Subrogation d'une
///     inscription de trésor ») et 86 : 21-PNPTRS + 21-86 + 801 sur D2401801021 (2024T000003, saisie seule), 24-PNPTRS x3 + 24-86 x3 sur la
///     demande mère CINSM D2501401438 de D2501401439. La V3 ne devine pas cet article : « Facturation › Articles » en rouge tant qu'il n'est
///     pas saisi. Les inscriptions saisies SEULES sont facturées à tous les types (RIG_DEV, CINS validées sans demande mère depuis 2024 :
///     T 4 sur 4, L 266 sur 268, C 493 sur 508) ; une ligne de saisie en masse ne l'est jamais, sa demande mère porte la facture (T 0 sur 36,
///     C 0 sur 396) -- la V3 écrit donc chaque ligne d'un lot sur la demande MÈRE du lot, sans facture, et facture le lot une fois (FactureDuLotAsync).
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
/// LA MISE EN ATTENTE (« Mettre en attente », ReclamationRefusV2.Attendre ; PROC_CINS.cs:835-839, DoGenererLettreMiseEnAttente,
/// PROC_INSCRIPTION_GENERIQUE.cs:977-981) : la demande passe « en attente » (W, RigMetier Demande.cs:27) avec son motif et son événement
/// attendu EIMQPIE, sa lettre LOT2_ATTENTE_INS part au client à facturer ; ni facture ni inscription, sans date de réception (comme
/// EcrivainMentionsEnMarge.DeciderAsync, lot 12). Vérifié au banc : PROC_CINS.gestes blocs 17 à 19, Jeux/Apres/PROC_CINS.gestes bloc 1.
/// LA RÉPONSE À UNE RÉCLAMATION : la « Date de réception » saisie reprend la demande CINS en réclamation du débiteur (son numéro indicatif
/// est le SIREN) -- validée (l'inscription enregistrée sur ELLE, la date posée sur son dernier détail, ses motifs survenus :
/// ReclamationRefusV2.ReceptionAsync, comme ETP_RECLAM_REFUS.cs:290-303), ou réclamée ou refusée de nouveau (D2606300533 : N, N, O).
/// TRACE : famille « dossier », « a cree », l'inscription et sa demande (« a modifie » pour une demande reprise) ; une ligne par édition.
///
/// LA SAISIE EN MASSE (lot 28 du plan-0b5d53ce, 04/12/2026) : par lot (GesteEcran.Lot), la PREMIÈRE ligne écrite crée la demande MÈRE (CINSM) ;
/// chaque ligne écrit son inscription, sa demande FILLE (DMND_ID_DMND_MERE) et ses articles sur la mère, sans facture (EcrireArticlesAsync). La
/// FACTURE UNIQUE et les frais postaux du lot s'écrivent au dernier paquet, une fois toutes les lignes écrites (FactureDuLotAsync,
/// IEcrivainFactureDeLot ; LotGestes.DernierPaquet). Une décision ou une réponse à une réclamation ne s'y enregistre pas (refus de la ligne).
/// Preuve : tests/EcransGeneresBaseCheck, section 9 (5 lignes et une décision refusée ; 26 lignes par le pont).
///
/// NON REPRIS (nommés ; le message le dit) : les éditions sur demande de l'agent (certificats INPI et de mention en marge, certificat de
/// dépôt et son article 16-98, demande de provision et son article 801, réquisition, certificat de transfert de warrant) ; le choix des
/// éditions gardé dans la demande (DMND_TEXTE_PARAMETRE, le XML EDITIONS_INSCRIPTION, SauveEditionsInscription :510-524) ; le client proposé
/// (le créancier en client divers) ; plus de deux débiteurs et plus de deux créanciers (le deuxième créancier et le deuxième débiteur,
/// facultatifs, sont repris à l'ordre 2, chacun avec sa commande d'état, PROC_CINS.cs:293-311) ; les actes multiples (cardinalité 3 et 4 de
/// EtatActeEnd) et l'acte projeté d'une pièce du flux RSM ; les parts nanties (PARTS_NANTIES, OPEGS_BIEN_CONCERNE) ; le nantissement
/// judiciaire (la case ajoute la mention NJP si le type est N, OPEG_INSCRIPTION.cs:485-493 ; la péremption d'un type N dépend de la mention NJD visible, PROC_MMA.cs:272-286) ;
/// les restes du lot 12 (l'article et le palier de la mention, lus dans RIG_PARAMETRE ; « Facturer les frais postaux », article C) ; les
/// inscriptions sur bateau : la chaîne des hypothèques maritimes est absente de la V3.
/// REPRIS : l'acte d'endettement (ACTE_ENDETTEMENT, OPEGS_ACTE_ENDETTEMENT, un seul acte), une mention marginale saisie avec l'inscription
/// (OPEGS_MENTION_MARGINALE), le certificat de non-faillite commandé avec l'état (CMDEND_CERTIF_NON_FAILLITE, articles 26-REQUI, 26-1 et 26-2 ;
/// son blocage par une procédure collective ou une mention est écrit, mais non prouvé au banc), le warrant, le commentaire (ZONE_NOTE,
/// OPEGS_COMMENTAIRE). Un débiteur hors RCS n'est repris que par le NON-INSCRIT déjà en base : RIG v2 non plus ne crée pas de non-inscrit
/// depuis une inscription, il le choisit parmi ceux de la base (OPEG_DEBITEUR.cs:594-601 et :633-634).
/// </summary>
// fix-ok: extension (lot 28 du plan-0b5d53ce, 04/12/2026) -- cause mesuree au banc (tests.ps1 EcransGeneresBaseCheck, scenario « saisie en masse »,
// code 1, ECHEC : demande mere absente, 0 demande fille, une facture par ligne) : une saisie en masse n'avait ni demande mere ni facture unique.
internal sealed class EcrivainInscriptionsEndettement : IEcrivainFactureDeLot
{
    public string Procedure => "PROC_CINS";
    public string Ecran => NomEcran;

    /// <summary>Le nom de l'écran au journal des gestes : constant, pour les méthodes statiques qui relisent le journal d'un lot.</summary>
    internal const string NomEcran = "Inscriptions d'endettement";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>Les étapes et champs du descripteur (Pont/EcransGeneres/Inscriptions.cs), au mot près.</summary>
    internal const string Debiteur = "Débiteur", Inscription = "Inscription", Creancier = "Créancier", Creance = "Créance", Bien = "Bien concerné";
    internal const string ChampGestion = "Numéro de gestion", ChampSiren = "SIREN", ChampType = "Type d'inscription", ChampDate = "Date d'inscription",
                          ChampRenouvelee = "N° de l'inscription renouvelée", ChampNom = "Nom du créancier", ChampForme = "Forme juridique",
                          ChampSirenCreancier = "SIREN du créancier", ChampVilleRcs = "Ville du RCS", ChampAdresse = "Adresse du créancier",
                          ChampCodePostal = "Code postal", ChampVille = "Ville", ChampDomicile = "Domicile élu", ChampMontant = "Montant total",
                          ChampMonnaie = "Monnaie", ChampExpiration = "Date d'expiration", ChampBien = "Désignation du bien",
                          ChampFraisPostaux = "Facturer les frais postaux";

    /// <summary>Le numéro d'un NON-INSCRIT (débiteur hors RCS, v2.NON_INSCRIT.NINSC_NUM_NON_INSCRIT) : il se saisit seul, sans dossier.</summary>
    internal const string ChampNonInscrit = "Numéro de non-inscrit (hors RCS)";

    /// <summary>Le deuxième créancier, facultatif : RIG v2 tient une liste de créanciers triée par CREND_NUM_ORDRE (Inscription.cs:618-631) ;
    /// il est écrit à l'ordre 2, avec le premier, à la validation seule.</summary>
    internal const string Creancier2 = "Deuxième créancier", ChampNom2 = "Nom du deuxième créancier", ChampForme2 = "Forme juridique du deuxième créancier",
                          ChampSiren2 = "SIREN du deuxième créancier", ChampAdresse2 = "Adresse du deuxième créancier",
                          ChampCodePostal2 = "Code postal du deuxième créancier", ChampVille2 = "Ville du deuxième créancier";

    /// <summary>La case qui ouvre le deuxième créancier à l'écran (Pont/EcransGeneres/Inscriptions.cs) : cochée, son nom est exigé (la case seule refusée).</summary>
    internal const string ChampAjouter2 = "Ajouter un deuxième créancier";

    /// <summary>Le deuxième débiteur, facultatif (RIG v2 tient une liste de débiteurs, DBEND_NUM_ORDRE) : il se désigne comme le premier, et s'écrit
    /// à l'ordre 2, à la validation seule.</summary>
    internal const string Debiteur2 = "Deuxième débiteur", ChampGestion2 = "Numéro de gestion du deuxième débiteur",
                          ChampSiren2Debiteur = "SIREN du deuxième débiteur", ChampNonInscrit2 = "Numéro de non-inscrit du deuxième débiteur (hors RCS)";

    /// <summary>Le warrant (RIG v2 : OPE_WARRANT.cs, la table WARRANT liée par WARRAN_ID_INSCR, Inscription.cs:1876-1881). Ses champs se saisissent pour
    /// un type dont le paramètre EtatWarrant est saisi (OPEG_INSCRIPTION.cs:335-340, :395-396), W et WA. La qualité prend les valeurs de la classe
    /// Warrant (QualitesDebiteur) ; un locataire avec avis exige son propriétaire avisé, acteur de l'inscription, que la V3 ne reprend pas : refusé.</summary>
    // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree au banc (tests.ps1 EcransGeneresBaseCheck, code 1 : PROC_CINS blocs 27 à 31 et Apres blocs 9-10,
    // un warrant saisi était accepté sans rien écrire) : la V3 n'avait ni champ ni table du warrant.
    internal const string Warrant = "Warrant", ChampQualite = "Qualité du débiteur", ChampDispense = "Dispense à escompteur",
                          ChampAvise = "Propriétaire avisé", ChampLrar = "Date d'envoi du LRAR", ChampOpposition = "Date d'opposition",
                          ChampGarde = "Acceptation de la garde des objets engagés", ChampAliener = "Interdiction d'aliéner les choses fongibles",
                          ChampOrdre = "Numéro d'ordre attribué à la lettre d'avis", ChampTransfert = "Par transfert d'un warrant pris ailleurs",
                          ChampNumInitial = "N° de l'inscription initiale", ChampDateInitiale = "Date de l'inscription initiale",
                          ChampLieuInitial = "Lieu de l'inscription initiale";

    /// <summary>Les qualités du débiteur du warrant, comme la fiche les montre, et leur code de la table WARRANT (Warrant.QualitesDebiteur).</summary>
    private static readonly IReadOnlyDictionary<string, string> QualitesWarrant = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Propriétaire usufruitier"] = "PROPRIETAIRE", ["Locataire sans avis au propriétaire"] = "LOCAT_SANS_AVIS",
        ["Locataire avec avis au propriétaire"] = QualiteAvecAvis,
    };
    private const string QualiteAvecAvis = "LOCAT_AVEC_AVIS";

    /// <summary>Le code processus de la demande et des factures (DMND_CODE_PROSS).</summary>
    internal const string CodeProcessus = "CINS";

    /// <summary>Les types sur bateau, non repris (le bateau et sa copropriété, la blockchain des hypothèques maritimes).</summary>
    private static readonly HashSet<string> TypesBateau = new(StringComparer.Ordinal) { "H", "Q", "SF", "SM", "JF" };

    /// <summary>TYPE_INSCRIPTION.GetCodeProcessus (TableRef\TYPE_INSCRIPTION.cs:125-180) : la fin du nom de la demande validée.</summary>
    private static readonly IReadOnlyDictionary<string, string> CodesProcessus = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["A"] = "INS_FA", ["B"] = "INS_FAG", ["C"] = "INS_CB", ["D"] = "INS_DC", ["E"] = "INS_CN", ["F"] = "INS_PD", ["G"] = "INS_GD", ["H"] = "INS_HF",
        ["I"] = "INS_MI", ["J"] = "INS_NJ", ["K"] = "INS_GS", ["L"] = "INS_LM", ["M"] = "INS_AN", ["N"] = "INS_FC", ["O"] = "INS_MO", ["P"] = "INS_PE",
        ["R"] = "INS_RP", ["S"] = "INS_SS", ["T"] = "INS_PT", ["U"] = "INS_IS", ["V"] = "INS_VF", ["W"] = "INS_WW", ["X"] = "INS_PROX",
        ["Y"] = "INS_NJSCD", ["Z"] = "INS_NJSC", ["Q"] = "INS_HM",
    };

    /// <summary>InscriptionParametre.GetOldParamName (InscriptionParametre.cs:193-240) : la colonne de TYPE_INSCRIPTION d'où viennent les
    /// paramètres, lue quand INSCRIPTION_PARAMETRE n'a aucune ligne pour le paramètre.</summary>
    private static readonly IReadOnlyDictionary<string, string> ColonnesOrigine = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TypeNumeroMetier"] = "R_TYPEINSCRI_FILE_NUMERO", ["NbAnneeDeValidite"] = "R_TYPEINSCRI_VALIDITE_ANNEES",
        ["NbMoisDeValidite"] = "R_TYPEINSCRI_VALIDITE_MOIS", ["NbMoisAvantDiffusion"] = "R_TYPEINSCRI_MOIS_AVANT_DIFFUS",
        ["NbJoursAvantDiffusion"] = "R_TYPEINSCRI_JOURS_AVANT_DIFFU", ["FacturerFraisPostaux"] = "R_TYPEINSCRI_AJOUT_FRAIS_POSTAUX",
        ["IsRenouvelable"] = "R_TYPEINSCRI_RENOUVELABLE", ["IsObliCreEndMontant"] = "R_TYPEINSCRI_MONTANT_OBLIGATOIRE",
    };

    internal const string NonRepris = "Non repris par la V3 : les éditions sur demande (certificats INPI " +
                                      "et de mention, certificat de dépôt, demande de provision, réquisition, certificat de transfert de warrant), " +
                                      "le créancier proposé en client pour une réclamation ou un refus (son abrégé reste requis), " +
                                      "plus de deux débiteurs ou de deux créanciers, les actes multiples (cardinalité 3 et 4 " +
                                      "de EtatActeEnd) et l'acte projeté d'une pièce du flux RSM, les parts nanties, le nantissement judiciaire (mention NJP), " +
                                      "les inscriptions sur bateau.";

    /// <summary>Le type « Privilège du Trésor », le seul que RIG v2 renouvelle à la saisie (OPEG_DEBITEUR.cs:403).</summary>
    internal const string TypeTresor = "T";

    /// <summary>Les cases de l'étape « Éditions » (EditionsRcsV2.Etape), au mot près du descripteur.</summary>
    internal const string SansLettreEnvoi = "Sans lettre d'envoi", SansRecepisse = "Sans récépissé", SansBordereau = "Sans bordereau de numérisation",
                          SansFacture = "Sans facture", SansLettreDecision = "Sans lettre de réclamation ou de refus",
                          SansLettreRecommandee = "Sans lettre recommandée";

    /// <summary>La case de l'étape « Réclamation ou refus » qui envoie le refus en recommandé (chkLRAR d'OPE_MOTIF_EVT, OPE_MOTIF_EVT.cs:33-38).</summary>
    internal const string ChampRecommande = "Envoi en recommandé";

    /// <summary>Le commentaire de l'inscription (OPEGS_COMMENTAIRE ; OPE_COMMENTAIRE.cs:34-35 : « publiable » oblige le texte ; une note par
    /// inscription, OPEGS_COMMENTAIRE.cs:27-50 ; OPEG_INSCRIPTION.cs:240-244 : un texte vide ne s'écrit pas, la date est la date de travail).</summary>
    internal const string Commentaire = "Commentaire", ChampTexteCommentaire = "Texte du commentaire", ChampPubliable = "Publiable";

    /// <summary>La mention marginale saisie avec l'inscription (OPEGS_MENTION_MARGINALE ; OPE_MENTION_MARGINALE.Designer.cs:85, :97 : le type et le texte
    /// obligatoires ; OPE_MENTION_MARGINALE.cs:118 : le type est un code de TYPE_MMA). Cochée, elle s'écrit à la validation seule (lot 28, 05/12/2026).
    /// fix-ok: extension -- cause mesurée (grep de MENTION_MARGINALE : seule la mention de renouvellement REN1/REN2 est écrite) : pas de mention saisie.</summary>
    internal const string MentionMarginale = "Mention marginale", ChampAjouterMention = "Ajouter une mention marginale", ChampTypeMention = "Type de mention",
                          ChampTexteMention = "Texte de la mention", ChampDateMention = "Date de la mention", ChampNePasEditer = "Ne pas éditer dans le certificat";

    /// <summary>L'acte d'endettement de l'inscription (OPE_ACTE_ENDETTEMENT.cs ; table ACTE_ENDETTEMENT, ActeEndettement.cs). Un seul acte ; ses champs se
    /// saisissent dans l'étape « Acte d'endettement ». Le code est un CODE_ACTE_END compatible avec le type (COMPATIBILITE_TYPEINS_ACTEEND).</summary>
    internal const string Acte = "Acte d'endettement", ChampCodeActe = "Code de l'acte", ChampDateActe = "Date de l'acte", ChampAuteur = "Auteur de l'acte",
                          ChampLocalisation = "Localisation de l'auteur", ChampDateEnregistrement = "Date d'enregistrement", ChampLieuEnregistrement = "Lieu d'enregistrement",
                          ChampReponseImpaye = "Réponse à l'impayé", ChampDuree = "Durée de validité de l'acte";

    /// <summary>L'acte saisi et contrôlé : ce que la table ACTE_ENDETTEMENT reçoit (le code tel que la table l'écrit, la date d'acte, l'auteur, la désignation).</summary>
    private sealed record ActeSaisi(string Code, DateTime? DateActe, string? Auteur, string? Localisation, DateTime? DateEnregistrement,
                                    string? LieuEnregistrement, string? ReponseImpaye, string? Duree, string? Designation);

    /// <summary>La commande d'état d'endettement de l'étape « Éditions » (OPE_COMMANDE_ETAT, InfosCommande.cs) : la case, les types d'inscriptions
    /// figurant dans l'état (« C, L »), la case du Kbis joint.</summary>
    internal const string ChampCommande = "Commander l'état d'endettement", ChampTypesEtat = "Types d'inscriptions de l'état", ChampKbis = "Joindre le Kbis";

    /// <summary>La commande d'état du DEUXIÈME débiteur (RIG v2 commande par débiteur, PROC_CINS.cs:293-311) : sa case, avec les types et le Kbis de la
    /// commande du premier. Elle ne se coche qu'avec un deuxième débiteur saisi.</summary>
    internal const string ChampCommandeDeuxieme = "Commander l'état d'endettement du deuxième débiteur";

    /// <summary>Le certificat de non-faillite de la commande, par débiteur (CommandeEtatEndettement.cs:370-377 : son article 26-REQUI et ses 26-1 et 26-2 ; le drapeau
    /// CMDEND_CERTIF_NON_FAILLITE de la ligne de commande). Il se commande avec l'état, à la validation seule, et son blocage se lit dans BlocageCnfAsync.</summary>
    internal const string ChampCertif = "Certificat de non-faillite", ChampCertifDeuxieme = "Certificat de non-faillite du deuxième débiteur";

    /// <summary>L'état de traitement d'une commande en attente (CommandeEtatEndettement.eEtatTraitement.EnAttente = 1, CommandeEtatEndettement.cs:16).</summary>
    internal const string EtatEnAttenteCommande = "1";

    /// <summary>Le type de l'événement attendu d'une réclamation ou d'un refus d'inscription (PROC_INSCRIPTION_GENERIQUE.cs:365-368).</summary>
    internal const string TypeEvenement = "EIMQPIE";

    /// <summary>La colonne de CODE_MOTIF des motifs ouverts aux inscriptions (ULT_COMBO_CODE_MOTIF.cs:21), en réclamation comme en refus.</summary>
    internal const string ColonneMotif = "R_CODEMOTIF_INS";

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

    /// <summary>Le warrant saisi et contrôlé : ce que la table WARRANT reçoit (les dates lues, les cases cochées ; la qualité, son code).</summary>
    private sealed record WarrantSaisi(string? Qualite, bool Dispense, bool Avise, DateTime? Lrar, DateTime? Opposition, bool Garde, bool Aliener,
                                      bool Ordre, bool Transfert, string? NumInitial, DateTime? DateInitiale, string? LieuInitial);

    /// <summary>Le débiteur résolu. <see cref="IdDossier"/> : son dossier RCS (rec.DossierRcs), nul pour un non-inscrit (le certificat de non-faillite se
    /// contrôle sur le dossier, CommandeEtatEndettement.BlocageCNF, :477-560).</summary>
    private sealed record DossierDebiteur(int IdEntreprise, string NumeroGestion, string Civilite, string Denomination, string Patronyme,
                                          string Prenom, string FormeJuridique, string Siren, int? IdAdresse, int? IdDossier = null)
    {
        /// <summary>Inscription.DesignationDebiteursSansCivilite (Inscription.cs:571-578) : la dénomination, sinon le nom, et « (SIREN) ».</summary>
        public string Designation => (Denomination.Length > 0 ? Denomination : $"{Patronyme} {Prenom}".Trim()) + (Siren.Length > 0 ? $" ({Siren})" : "");
    }

    private sealed record TypeLu(string Code, string Libelle, string? SansPalier, string?[] Paliers);

    // fix-ok: extension, pas un correctif a l'aveugle (lot 13, reprise du 03/12/2026) -- cause mesuree par le controle final : la demande
    // de reference D2608200613 porte 4 editions dans RIG_DEV (DEMANDE_EDITION) et 14 demandes CINS depuis 2025 sont reclamees ou refusees,
    // la V3 n'ecrivait ni les unes ni les autres ; ajoutees ici sur les socles EditionsRcsV2 et ReclamationRefusV2.
    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        string S(string section, string champ) => CreationV2.Saisi(geste, section, champ);
        var decision = ReclamationRefusV2.Decision(geste);

        // fix-ok: extension (lot 28) -- cause mesuree : le debiteur ne se resolvait que par rec.DossierRcs (DossierAsync) ; un non-inscrit
        // (v2.NON_INSCRIT, OPEG_DEBITEUR.cs:594-601) etait refuse a l'etape Debiteur. Le numero de non-inscrit le sert, seul.
        // Le débiteur : un dossier RCS par son numéro de gestion ou son SIREN, ou, hors RCS, le numéro d'un non-inscrit seul (ResoudreDebiteurAsync).
        var debiteur = await ResoudreDebiteurAsync(geste, Debiteur, ChampGestion, ChampSiren, ChampNonInscrit, false, erreurs, ct);
        // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree : une seule insertion DEBITEUR_END (ordre 1) dans cet ecrivain ; RIG v2 tient une
        // liste de debiteurs (DBEND_NUM_ORDRE). Le deuxieme debiteur, facultatif, se resout comme le premier, sous sa propre section.
        var debiteur2 = await ResoudreDebiteurAsync(geste, Debiteur2, ChampGestion2, ChampSiren2Debiteur, ChampNonInscrit2, true, erreurs, ct);

        // Le type d'inscription (« code · libellé » de la liste de l'écran).
        var saisiType = S(Inscription, ChampType);
        var code = saisiType.Split(" · ", 2)[0].Trim().ToUpperInvariant();
        TypeLu? type = null;
        if (code.Length == 0) erreurs.Add(IssueGeste.Champ(Inscription, ChampType, CreationV2.Obligatoire(ChampType)));
        else if (TypesBateau.Contains(code))
            erreurs.Add(IssueGeste.Champ(Inscription, ChampType, $"Une inscription sur bateau ({code}) n'est pas reprise par la V3 : le bateau, sa copropriété " +
                                                                  "et la transmission des hypothèques maritimes restent dans RIG v2."));
        else if ((type = await TypeAsync(geste, code, ct)) is null)
            erreurs.Add(IssueGeste.Champ(Inscription, ChampType, $"« {ChampType} » : {code} n'est pas un type d'inscription de la base du greffe (TYPE_INSCRIPTION)."));

        // La date d'inscription : saisie, sinon la date de travail des inscriptions (WINS).
        var texteDate = S(Inscription, ChampDate);
        DateTime dateInscription = default;
        if (texteDate.Length > 0)
        {
            if (CreationV2.Date(texteDate) is { } d) dateInscription = d;
            else erreurs.Add(IssueGeste.Champ(Inscription, ChampDate, $"« {ChampDate} » : date illisible ({texteDate})."));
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
                    ? $"Seule une inscription du Trésor ({TypeTresor}) en renouvelle une autre : RIG v2 ne propose les inscriptions à renouveler qu'à ce type (OPEG_DEBITEUR.cs:400-411)."
                : precedente.Type != TypeTresor ? $"L'inscription {numeroPrecedente} est de type {precedente.Type} : seules les inscriptions du Trésor ({TypeTresor}) se renouvellent ici."
                : debiteur is not null && !precedente.Debiteurs.Contains(debiteur.IdEntreprise)
                    ? $"L'inscription {numeroPrecedente} n'est pas prise contre {debiteur.Designation}."
                : precedente.Radiee ? $"L'inscription {numeroPrecedente} est radiée."
                : !precedente.Renouvelable ? $"L'inscription {numeroPrecedente} n'est pas renouvelable (déjà renouvelée ou non renouvelable)."
                : dateInscription != default && !(precedente.Peremption > dateInscription)
                    ? $"L'inscription {numeroPrecedente} est périmée ({(precedente.Peremption is { } fin ? $"le {FormeLigne.Date(fin)}" : "sans date de péremption")}) au {FormeLigne.Date(dateInscription)}, date de la nouvelle inscription."
                : null;
            if (refusRenouvellement is not null) erreurs.Add(IssueGeste.Champ(Inscription, ChampRenouvelee, refusRenouvellement));
        }

        // Le créancier, pour valider seulement : son nom, son adresse si le type l'exige. Une réclamation ou un refus s'en passe : RIG v2 ne
        // contrôle pas l'étape de l'inscription pour ces décisions (Etape.Moteur.cs:665-671) -- le nom n'est donc pas exigé à l'écran.
        var nomCreancier = S(Creancier, ChampNom);
        var adresse = S(Creancier, ChampAdresse);
        var codePostal = S(Creancier, ChampCodePostal);
        var ville = S(Creancier, ChampVille);
        if (nomCreancier.Length == 0 && decision.Length == 0)
            erreurs.Add(IssueGeste.Champ(Creancier, ChampNom, $"« {ChampNom} » est obligatoire pour valider l'inscription (une réclamation ou un refus s'en passe)."));
        var adresseExigee = decision.Length == 0 && type is not null && await ParametreAsync(geste, type.Code, "IsObliCreancierAdresse", dateInscription, ct) == "1";
        if (adresse.Length == 0 && adresseExigee)
            erreurs.Add(IssueGeste.Champ(Creancier, ChampAdresse, $"« {ChampAdresse} » est obligatoire pour le type {type!.Code} (paramètre du greffe IsObliCreancierAdresse)."));
        if (adresse.Length > 0 && codePostal.Length == 0) erreurs.Add(IssueGeste.Champ(Creancier, ChampCodePostal, CreationV2.Obligatoire(ChampCodePostal)));
        if (adresse.Length > 0 && ville.Length == 0) erreurs.Add(IssueGeste.Champ(Creancier, ChampVille, CreationV2.Obligatoire(ChampVille)));

        // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree : une seule ligne CREANCIER (ordre 1) etait ecrite ; RIG v2 tient une liste de
        // creanciers (Inscription.cs:618-631). Le deuxieme creancier, facultatif, se valide comme le premier, pour la validation seule.
        var nomCreancier2 = S(Creancier2, ChampNom2);
        var adresse2 = S(Creancier2, ChampAdresse2);
        var codePostal2 = S(Creancier2, ChampCodePostal2);
        var ville2 = S(Creancier2, ChampVille2);
        // fix-ok: extension (lot 28, 05/12/2026) -- cause nommee : la case « Ajouter un deuxième créancier » (écran) n'avait pas de contrôle côté écrivain ; cochée
        // sans nom, elle s'écrivait en silence (rien). Elle exige le nom comme les autres champs du deuxième créancier.
        if (decision.Length == 0 && nomCreancier2.Length == 0 &&
            (Coche(geste.Valeur(Creancier2, ChampAjouter2)) || new[] { S(Creancier2, ChampForme2), S(Creancier2, ChampSiren2), adresse2, codePostal2, ville2 }.Any(v => v.Length > 0)))
            erreurs.Add(IssueGeste.Champ(Creancier2, ChampNom2, CreationV2.Obligatoire(ChampNom2)));
        if (decision.Length == 0 && nomCreancier2.Length > 0 && adresse2.Length == 0 && adresseExigee)
            erreurs.Add(IssueGeste.Champ(Creancier2, ChampAdresse2, $"« {ChampAdresse2} » est obligatoire pour le type {type!.Code} (paramètre du greffe IsObliCreancierAdresse)."));
        if (decision.Length == 0 && adresse2.Length > 0 && codePostal2.Length == 0) erreurs.Add(IssueGeste.Champ(Creancier2, ChampCodePostal2, CreationV2.Obligatoire(ChampCodePostal2)));
        if (decision.Length == 0 && adresse2.Length > 0 && ville2.Length == 0) erreurs.Add(IssueGeste.Champ(Creancier2, ChampVille2, CreationV2.Obligatoire(ChampVille2)));

        // La créance.
        var texteMontant = S(Creance, ChampMontant);
        decimal? montant = null;
        if (texteMontant.Length > 0)
        {
            if (decimal.TryParse(texteMontant.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) && m > 0)
                montant = decimal.Round(m, 2);
            else erreurs.Add(IssueGeste.Champ(Creance, ChampMontant, $"« {ChampMontant} » : {texteMontant} n'est pas un montant positif."));
        }
        else if (decision.Length == 0 && type is not null && await ParametreAsync(geste, type.Code, "IsObliCreEndMontant", dateInscription, ct) == "1")
            erreurs.Add(IssueGeste.Champ(Creance, ChampMontant, $"« {ChampMontant} » est obligatoire pour le type {type.Code} ({type.Libelle})."));

        // La décision (étape « Réclamation ou refus ») : son motif, le recommandé d'un refus, la date de réception d'une réponse.
        var etapeDecision = ReclamationRefusV2.Etape;
        var recommande = Coche(geste.Valeur(etapeDecision, ChampRecommande));
        ReclamationRefusV2.MotifSaisi? motif = null;
        if (decision.Length > 0)
        {
            var (lu, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, ColonneMotif, ColonneMotif, ct,
                attenteAdmise: decision == ReclamationRefusV2.Attendre);
            motif = lu;
            erreurs.AddRange(erreursMotif);
        }
        else if (new[] { ReclamationRefusV2.ChampCodeMotif, ReclamationRefusV2.ChampMotif, ReclamationRefusV2.ChampMontantManquant }
                     .FirstOrDefault(c => S(etapeDecision, c).Length > 0) is { } champMotif)
            erreurs.Add(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDecision,
                $"« {etapeDecision} › {champMotif} » est saisi sans décision : choisissez « {ReclamationRefusV2.Reclamer} » ou « {ReclamationRefusV2.Refuser} », ou videz le motif pour valider l'inscription."));
        if (recommande && decision != ReclamationRefusV2.Refuser)
            erreurs.Add(IssueGeste.Champ(etapeDecision, ChampRecommande,
                $"Le recommandé ne part qu'avec un refus d'inscription (PROC_CINS.cs:357-367) : choisissez « {ReclamationRefusV2.Refuser} » ou décochez la case."));
        if (decision.Length > 0 && Coche(geste.Valeur(FacturationV2.Etape, ChampFraisPostaux)))
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, ChampFraisPostaux,
                "Les frais postaux d'envoi des documents ne se facturent qu'à la validation de l'inscription (PROC_CINS.cs:528-571) : décochez la case."));
        DateTime? reception = null;
        if (S(etapeDecision, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
        {
            if (CreationV2.Date(texteReception) is { } lue && lue.Date <= geste.Maintenant.Date) reception = lue.Date;
            else erreurs.Add(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDateReception,
                $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
        }
        if (reception is not null && decision == ReclamationRefusV2.Attendre)
            erreurs.Add(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDateReception,
                $"La date de réception ne se saisit pas pour une mise en attente : elle ne sert qu'à la réponse à une réclamation."));
        var texteExpiration = S(Creance, ChampExpiration);
        DateTime? expiration = null;
        if (texteExpiration.Length > 0)
        {
            expiration = CreationV2.Date(texteExpiration);
            if (expiration is null) erreurs.Add(IssueGeste.Champ(Creance, ChampExpiration, $"« {ChampExpiration} » : date illisible ({texteExpiration})."));
        }
        var monnaieParDefaut = await FacturationV2.PapeeteAsync(geste, ct) ? "XPF" : "EUR";
        var monnaie = S(Creance, ChampMonnaie) is { Length: > 0 } mo ? mo.ToUpperInvariant() : monnaieParDefaut;

        // La commande d'état d'endettement (OPE_COMMANDE_ETAT.DoVerifier, OPE_COMMANDE_ETAT.cs:85-93) : cochée, elle se passe à la validation, avec au
        // moins un type d'inscription connu du greffe ; le Kbis ne se commande pas pour un non-inscrit. Le certificat de non-faillite n'est pas repris.
        var commande = Coche(geste.Valeur(EditionsRcsV2.Etape, ChampCommande));
        // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree au banc (PROC_CINS bloc 32 : la case du deuxième débiteur, sans deuxième débiteur, était
        // acceptée et ne commandait rien ; Apres bloc 11 : aucune commande n'était écrite pour lui). RIG v2 commande par débiteur (PROC_CINS.cs:293-311).
        var commandeDeuxieme = Coche(geste.Valeur(EditionsRcsV2.Etape, ChampCommandeDeuxieme));
        var kbisCoche = Coche(geste.Valeur(EditionsRcsV2.Etape, ChampKbis));
        var kbis = commande && kbisCoche;
        var kbisDeuxieme = commandeDeuxieme && kbisCoche;
        var typesEtat = CodesTypes(S(EditionsRcsV2.Etape, ChampTypesEtat));
        if ((commande || commandeDeuxieme) && decision.Length > 0)
            erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, commande ? ChampCommande : ChampCommandeDeuxieme,
                "La commande d'état d'endettement ne se passe qu'à la validation de l'inscription : décochez-la pour une réclamation, un refus ou une mise en attente."));
        else if (commande || commandeDeuxieme)
        {
            if (commandeDeuxieme && debiteur2 is null)
                erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampCommandeDeuxieme,
                    "Il n'y a pas de deuxième débiteur à commander : saisissez-le dans « Deuxième débiteur », ou décochez cette case."));
            if (typesEtat.Count == 0)
                erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampTypesEtat, "Il est obligatoire de sélectionner au moins un type d'inscription " +
                                                                                  "(codes séparés par des virgules, ex. C, L)."));
            var inconnus = new List<string>();
            foreach (var codeType in typesEtat)
                if (await TypeAsync(geste, codeType, ct) is null) inconnus.Add(codeType);
            if (inconnus.Count > 0)
                erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampTypesEtat, $"{string.Join(", ", inconnus)} : type(s) absent(s) de la base du greffe (TYPE_INSCRIPTION)."));
            var kbisNonInscrit = (kbis && debiteur is { } dk && await EstNonInscritAsync(geste, dk.IdEntreprise, ct))
                                 || (kbisDeuxieme && debiteur2 is { } dk2 && await EstNonInscritAsync(geste, dk2.IdEntreprise, ct));
            if (kbisNonInscrit)
                erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampKbis, "Impossible de commander un kbis pour un non inscrit."));
        }

        // fix-ok: extension (lot 28 du plan-0b5d53ce, 04/12/2026) -- cause mesuree au banc : une ligne de saisie en masse portant une decision (« Réclamer »)
        // n'etait refusee qu'au controle du motif (« Le motif est obligatoire »), le refus propre a la saisie en masse n'etait jamais rendu. Il entre
        // maintenant avec les autres controles, avant toute ecriture : la ligne dit pourquoi elle n'est pas ecrite.
        if (EnLot(geste) && decision.Length > 0)
            erreurs.Add(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDecision,
                "Une réclamation ou un refus ne s'enregistre pas en saisie en masse : faites-le unitairement, la demande mère n'en reçoit pas."));
        // Le warrant (lot 28, 04/12/2026 ; OPE_WARRANT.cs) : visible pour un type dont le paramètre EtatWarrant est saisi (W, WA) ; à la validation seulement
        // (RIG v2 l'ajoute à l'inscription, OPEG_INSCRIPTION.cs:335-338). Ses champs se contrôlent ici, avant toute écriture, chacun sur son champ.
        // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree au banc (PROC_CINS blocs 27, 31 et 32 : un warrant saisi pour un type L, ou sa case sans
        // qualité, était accepté et rien n'était écrit) ; la visibilité vient du paramètre EtatWarrant (INSCRIPTION_PARAMETRE), comme RIG v2 (InscriptionParametre.cs).
        var warrantVisible = type is not null && await ParametreAsync(geste, type.Code, "EtatWarrant", dateInscription, ct) is "1" or "2" or "3" or "4";
        var warrantSaisi = new[] { S(Warrant, ChampQualite), S(Warrant, ChampLrar), S(Warrant, ChampOpposition), S(Warrant, ChampNumInitial),
                                   S(Warrant, ChampDateInitiale), S(Warrant, ChampLieuInitial) }.Any(v => v.Length > 0)
                          || new[] { ChampDispense, ChampAvise, ChampGarde, ChampAliener, ChampOrdre, ChampTransfert }.Any(c => Coche(S(Warrant, c)));
        WarrantSaisi? warrant = null;
        if (warrantSaisi && decision.Length > 0)
            erreurs.Add(IssueGeste.Champ(Warrant, ChampQualite, "Le warrant ne s'enregistre qu'à la validation de l'inscription : retirez-le pour une réclamation, un refus ou une mise en attente."));
        else if (warrantSaisi && type is not null && !warrantVisible)
            erreurs.Add(IssueGeste.Champ(Warrant, ChampQualite, $"Le warrant ne se saisit que pour un type de warrant (W ou WA) : {type.Code} n'en est pas un (paramètre EtatWarrant du greffe)."));
        else if (warrantVisible && decision.Length == 0)
            warrant = LireWarrant(geste, erreurs);
        // fix-ok: extension (lot 28, 05/12/2026) -- cause nommee : le commentaire de l'inscription (OPEGS_COMMENTAIRE) n'etait pas ecrit, aucune
        // table ZONE_NOTE dans le geste. Publiable oblige le texte ; il ne s'enregistre qu'avec l'inscription, jamais avec une decision.
        var texteCommentaire = S(Commentaire, ChampTexteCommentaire);
        var commentairePubliable = Coche(geste.Valeur(Commentaire, ChampPubliable));
        if (decision.Length > 0 && (texteCommentaire.Length > 0 || commentairePubliable))
            erreurs.Add(IssueGeste.Champ(Commentaire, texteCommentaire.Length > 0 ? ChampTexteCommentaire : ChampPubliable,
                "Un commentaire ne s'enregistre qu'à la validation de l'inscription : retirez-le pour une réclamation, un refus ou une mise en attente."));
        else if (commentairePubliable && texteCommentaire.Length == 0)
            erreurs.Add(IssueGeste.Champ(Commentaire, ChampTexteCommentaire,
                $"« {ChampTexteCommentaire} » est obligatoire quand le commentaire est publiable (OPE_COMMENTAIRE.cs:34-35)."));

        // La mention marginale (lot 28, 05/12/2026 ; OPEGS_MENTION_MARGINALE) : cochée, son type (un code de TYPE_MMA) et son texte sont obligatoires, chacun
        // en rouge ; sa date, si elle est saisie, est une date. Ses champs ne se lisent que cochés, la case seule est refusée. Une décision ne la prend pas.
        // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée (grep MENTION_MARGINALE : aucune écriture de mention saisie) ; contrôles avant toute écriture.
        var mentionCochee = Coche(geste.Valeur(MentionMarginale, ChampAjouterMention));
        var typeMention = S(MentionMarginale, ChampTypeMention);
        var texteMention = S(MentionMarginale, ChampTexteMention);
        var dateMentionSaisie = S(MentionMarginale, ChampDateMention);
        var nePasEditer = Coche(geste.Valeur(MentionMarginale, ChampNePasEditer));
        var mentionSaisie = typeMention.Length > 0 || texteMention.Length > 0 || dateMentionSaisie.Length > 0 || nePasEditer;
        DateTime? dateMention = null;
        if (decision.Length > 0 && (mentionCochee || mentionSaisie))
            erreurs.Add(IssueGeste.Champ(MentionMarginale, ChampAjouterMention, "Une mention marginale ne s'enregistre qu'à la validation de l'inscription : " +
                                                                              "retirez-la pour une réclamation, un refus ou une mise en attente."));
        else if (!mentionCochee && mentionSaisie)
            erreurs.Add(IssueGeste.Champ(MentionMarginale, ChampAjouterMention, $"« {ChampAjouterMention} » : cochez-la pour saisir la mention ; " +
                                                                              "sans elle, ses champs ne s'enregistrent pas."));
        else if (mentionCochee)
        {
            if (typeMention.Length == 0) erreurs.Add(IssueGeste.Champ(MentionMarginale, ChampTypeMention, CreationV2.Obligatoire(ChampTypeMention)));
            else if (!await TypeMentionAsync(geste, typeMention, ct))
                erreurs.Add(IssueGeste.Champ(MentionMarginale, ChampTypeMention, $"« {ChampTypeMention} » : {typeMention} n'est pas un type de mention de la base du greffe (TYPE_MMA)."));
            if (texteMention.Length == 0) erreurs.Add(IssueGeste.Champ(MentionMarginale, ChampTexteMention, CreationV2.Obligatoire(ChampTexteMention)));
            if (dateMentionSaisie.Length > 0)
            {
                dateMention = CreationV2.Date(dateMentionSaisie);
                if (dateMention is null) erreurs.Add(IssueGeste.Champ(MentionMarginale, ChampDateMention, $"« {ChampDateMention} » : date illisible ({dateMentionSaisie})."));
            }
        }
        // L'acte d'endettement (lot 28, 05/12/2026 ; OPE_ACTE_ENDETTEMENT.cs). Visible pour un type dont le paramètre EtatActeEnd vaut 1 à 4 (0 : masqué ;
        // InscriptionParametre, Inscription.parametre.cs:523-532), obligatoire pour 1 et 3. Un seul acte : la cardinalité multiple (3, 4) n'est pas reprise.
        // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée (grep ACTE_ENDETTEMENT : aucune écriture de l'acte) ; contrôles avant toute écriture.
        ActeSaisi? acte = null;
        var etatActe = type is null ? null : await ParametreAsync(geste, type.Code, "EtatActeEnd", dateInscription, ct);
        var acteVisible = etatActe is "1" or "2" or "3" or "4";
        var acteObligatoire = etatActe is "1" or "3";
        var acteSaisi = new[] { ChampCodeActe, ChampDateActe, ChampAuteur, ChampLocalisation, ChampDateEnregistrement, ChampLieuEnregistrement,
                                ChampReponseImpaye, ChampDuree }.Any(c => S(Acte, c).Length > 0);
        if (decision.Length > 0 && acteSaisi)
            erreurs.Add(IssueGeste.Champ(Acte, ChampCodeActe, "L'acte d'endettement ne s'enregistre qu'à la validation de l'inscription : " +
                                                              "retirez-le pour une réclamation, un refus ou une mise en attente."));
        else if (acteSaisi && type is not null && !acteVisible)
            erreurs.Add(IssueGeste.Champ(Acte, ChampCodeActe, $"Le type {type.Code} n'a pas d'acte d'endettement (paramètre EtatActeEnd du greffe) : retirez l'acte."));
        else if (decision.Length == 0 && type is not null && acteVisible && (acteSaisi || acteObligatoire))
            acte = await LireActeAsync(geste, type.Code, acteObligatoire, erreurs, ct);

        // Le certificat de non-faillite (lot 28, 05/12/2026 ; CommandeEtatEndettement.cs:370-377, BlocageCNF :477-560) : il se commande avec l'état, à la validation
        // seule ; son débiteur bloqué (procédure en cours et diffusable, dossier X2 plus récent, mention PC diffusable) le refuse en rouge, avant toute écriture.
        // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : le drapeau CMDEND_CERTIF_NON_FAILLITE était écrit à faux en dur (EcrireCommandeEtatAsync).
        var certif = Coche(geste.Valeur(EditionsRcsV2.Etape, ChampCertif));
        var certifDeuxieme = Coche(geste.Valeur(EditionsRcsV2.Etape, ChampCertifDeuxieme));
        if ((certif || certifDeuxieme) && decision.Length > 0)
            erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, certif ? ChampCertif : ChampCertifDeuxieme,
                "Le certificat de non-faillite ne se commande qu'à la validation de l'inscription : décochez-le pour une réclamation, un refus ou une mise en attente."));
        else if (certif && !commande)
            erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampCertif, $"Le certificat de non-faillite se commande avec l'état d'endettement : cochez « {ChampCommande} »."));
        else if (certifDeuxieme && !commandeDeuxieme)
            erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampCertifDeuxieme,
                $"Le certificat de non-faillite du deuxième débiteur se commande avec son état : cochez « {ChampCommandeDeuxieme} »."));
        else if (certif || certifDeuxieme)
        {
            if (certif && debiteur is not null && await BlocageCnfAsync(geste, debiteur, ct) is { } raisonCertif)
                erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampCertif, $"Certificat de non-faillite impossible pour {debiteur.Designation} : {raisonCertif}."));
            if (certifDeuxieme && debiteur2 is not null && await BlocageCnfAsync(geste, debiteur2, ct) is { } raisonDeuxieme)
                erreurs.Add(IssueGeste.Champ(EditionsRcsV2.Etape, ChampCertifDeuxieme,
                    $"Certificat de non-faillite impossible pour {debiteur2.Designation} : {raisonDeuxieme}."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var t = type!;
        var deb = debiteur!;

        // La réponse à une réclamation : la demande CINS en réclamation du débiteur (son numéro indicatif est le SIREN, PROC_CINS.cs:202).
        DemandeReclamee? reclamee = null;
        if (reception is not null && (reclamee = await ReclameeAsync(geste, deb, ct)) is null)
            return IssueGeste.Refuser(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDateReception,
                $"Aucune demande d'inscription n'est en réclamation pour {deb.Designation} : la date de réception ne sert qu'à la réponse à une réclamation."));
        // En saisie en masse (lot 28 du plan-0b5d53ce), une réponse à une réclamation reprise ne s'écrit pas dans la demande mère (la demande reprise
        // n'est pas une fille du lot) : refus de la ligne, avant toute écriture. La décision, elle, est refusée avec les contrôles (plus haut).
        if (EnLot(geste) && reclamee is not null)
            return IssueGeste.Refuser(IssueGeste.Champ(etapeDecision, ReclamationRefusV2.ChampDateReception,
                "La réponse à une réclamation ne s'enregistre pas en saisie en masse : faites-la unitairement, la demande mère n'en reçoit pas."));
        if (decision.Length > 0)
            return await DeciderAsync(geste, deb, t, dateInscription, motif!, recommande, reception, reclamee, ct);

        // Les paramètres du type (Inscription.parametre.cs:445-480).
        var serie = await ParametreAsync(geste, t.Code, "TypeNumeroMetier", dateInscription, ct);
        if (string.IsNullOrWhiteSpace(serie))
            return IssueGeste.Refuser(IssueGeste.Champ(Inscription, ChampType, $"Le type {t.Code} n'a pas de série de numéro d'inscription (paramètre TypeNumeroMetier) " +
                                                                               "dans la base du greffe : RIG v2 ne peut pas le numéroter."));
        var annees = Entier(await ParametreAsync(geste, t.Code, "NbAnneeDeValidite", dateInscription, ct));
        var mois = Entier(await ParametreAsync(geste, t.Code, "NbMoisDeValidite", dateInscription, ct));
        // La péremption (Inscription.GetDatePeremption, Inscription.cs:447-455) : pour un type E ou P, elle part de la date du premier acte (« La date de départ
        // est la date de l'acte ») ; sinon de la date d'inscription.
        // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée (Inscription.cs:447-455) : la péremption ne partait que de la date d'inscription, pour E et P aussi.
        var departPeremption = (t.Code is "E" or "P") && acte?.DateActe is { } dateActeDepart ? dateActeDepart : dateInscription;
        DateTime? peremption = annees == 0 && mois == 0 ? null : departPeremption.AddYears(annees).AddMonths(mois);
        var diffusion = dateInscription.AddMonths(Entier(await ParametreAsync(geste, t.Code, "NbMoisAvantDiffusion", dateInscription, ct)))
                                       .AddDays(Entier(await ParametreAsync(geste, t.Code, "NbJoursAvantDiffusion", dateInscription, ct)));
        var renouvelable = await ParametreAsync(geste, t.Code, "IsRenouvelable", dateInscription, ct) == "1";

        // La facture : les articles de PROC_CINS.DoGetArticles, préparés AVANT toute écriture.
        var articles = new List<FacturationV2.ArticleDemande>();
        // Un renouvellement : RIG v2 lit son article dans RIG_PARAMETRE (formalité REN, PROC_CINS.cs:424-437), que la V3 n'a pas -- la colonne
        // R_TYPEINSCRI_ARTICLE_REN_SANS_PALIER est l'« ancien traitement », en commentaire (PROC_CINS.cs:412-413, 441-445) : l'agent le saisit.
        // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree au banc (PROC_CINS bloc 30 : un WA transféré était refusé avec l'article du seul type) : la
        // formalité MM du transfert (OPEG_INSCRIPTION.cs:884-891) a un article de RIG_PARAMETRE que la V3 ne reprend pas ; l'agent le saisit, comme un renouvellement.
        var transfertWA = warrant is { Transfert: true } && t.Code == "WA";
        var codeArticle = precedente is not null || transfertWA ? null : t.SansPalier ?? Palier(t, monnaie == monnaieParDefaut ? montant ?? 0 : 0);
        var designation = deb.Designation.Length > 100 ? deb.Designation[..100] : deb.Designation;
        if (codeArticle is not null) articles.Add(new FacturationV2.ArticleDemande(codeArticle, 1, $"| : {designation}"));
        var caseFrais = geste.Valeur(FacturationV2.Etape, ChampFraisPostaux)?.Trim();
        var fraisPostaux = caseFrais is "true" or "1" or "oui" or "Oui"
                           || (caseFrais is null or "" && await ParametreAsync(geste, t.Code, "FacturerFraisPostaux", dateInscription, ct) == "1");
        var fraisAuPoids = fraisPostaux && t.Code is "S" or "T";
        // Dans une saisie en masse, les frais postaux du LOT s'écrivent UNE fois, sur la facture unique (FactureDuLotAsync, PROC_CINSM.cs:609-651) :
        // la ligne n'en porte aucun ; son drapeau (le premier de la saisie) est lu par cette facture, dans la trace de la demande mère.
        if (!EnLot(geste) && fraisPostaux && !fraisAuPoids) articles.Add(new FacturationV2.ArticleDemande(t.Code is "C" or "L" ? "801" : "802", 1, "Envoi des documents"));
        if (!EnLot(geste) && fraisAuPoids) articles.Add(new FacturationV2.ArticleDemande(await CodeFraisAuPoidsAsync(geste, dateInscription, ct), 1, "Envoi des documents"));
        if (codeArticle is null && CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampArticles, precedente is not null
                ? "L'article d'un renouvellement est lu par RIG v2 dans sa table commune RIG_PARAMETRE (formalité REN), que la V3 ne reprend pas : " +
                  "saisissez l'article du renouvellement (« code » ou « code x quantité »)."
                : transfertWA ? "Le transfert d'un warrant pris ailleurs (formalité MM) dépend d'un article de la table commune RIG_PARAMETRE, que la V3 ne reprend pas : " +
                  "saisissez l'article du transfert (« code » ou « code x quantité »)."
                : $"L'article du type {t.Code} ({t.Libelle}) dépend d'un tarif que la V3 ne reprend pas (catégorie du bien, table commune RIG_PARAMETRE) : " +
                  "saisissez l'article de l'inscription (« code » ou « code x quantité »)."));
        // Les articles des commandes d'état (lot 28, 05/12/2026 ; PROC_CINS.cs:1028-1036) : ceux de chaque débiteur commandé, ajoutés à ceux de l'inscription, puis
        // un seul 801 et un seul 802 (le dernier gardé, FT 13429). Le 802 du guichet ne se répète pas par ligne d'une saisie en masse : le lot le porte une fois.
        // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : aucun article de commande dans la facture (grep REQUI_INS_, 26-REQUI : absents de la V3) ;
        // RIG v2 facture la commande dans la facture de l'inscription (PROC_CINS.cs:1028).
        if (commande) articles.AddRange(await ArticlesCommandeAsync(geste, deb, typesEtat, kbis, certif, fraisPostaux && !EnLot(geste), ct));
        if (commandeDeuxieme && debiteur2 is not null)
            articles.AddRange(await ArticlesCommandeAsync(geste, debiteur2, typesEtat, kbisDeuxieme, certifDeuxieme, fraisPostaux && !EnLot(geste), ct));
        foreach (var codeFrais in new[] { "801", "802" })
            while (articles.Count(x => x.Code == codeFrais) > 1) articles.Remove(articles.First(x => x.Code == codeFrais));
        // fix-ok: créancier proposé en client (lot 28) -- cause mesurée : PreparerAsync ne recevait aucun clientPropose ; sans abrégé saisi, ClientsAsync
        // refuse « Aucun client n'est proposé » (FacturationV2.cs:466-516, lecture faite).
        // Le créancier proposé en client (lot 28, 05/12/2026 ; RIG v2 : ETP_FACTU_INS._SetClientCreancier, ETP_FACTU_INS.cs:65-78) : sans « Client à
        // facturer », la facture va au client divers de son nom et de son adresse. L'adresse s'écrit AVANT la préparation (elle n'existe qu'à
        // l'écriture, et le client divers s'y rattache) : un refus qui suit annule tout (EcrivainEcran.cs:627-640, seul « Fait » valide la transaction).
        int? idAdresseCreancier = null;
        if (adresse.Length > 0)
            idAdresseCreancier = await geste.InsererAsync("rec.Adresse", "Id", new Dictionary<string, object?>
            {
                ["NomVoie"] = adresse, ["CodePostal"] = codePostal, ["Localite"] = ville.ToUpperInvariant(), ["Pays"] = "FRA", ["EtatInfo"] = "1",
            }, ct);
        FacturationV2.ClientChoisi? clientCreancier = idAdresseCreancier is { } idAdresse && nomCreancier.Length > 0
            ? await FacturationV2.ClientDiversAsync(geste, "PM", nomCreancier, null, idAdresse, ct)
            : null;
        var (preparation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, dateInscription, false, ct,
            clientPropose: clientCreancier);
        if (preparation is null) return refusFacture!;

        // Les éditions (en-tête) et leurs paramètres, lus avant les écritures de l'inscription (un refus ensuite annule l'adresse ci-dessus).
        var bordereau = await FacturationV2.ReglageAsync(geste, "INS_IMPRIMER_BORDEREAU_NUM", ct) == "1";
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? client)
        {
            const EditionsRcsV2.TypeEdition immediat = EditionsRcsV2.TypeEdition.Immediat;
            yield return new(SansLettreEnvoi, "LETTRE_ENVOI_ENDETTE", idDemande, immediat, Inscriptions, client) { Source = SourceInscription };
            if (bordereau)
                yield return new(SansBordereau, "LOT1_BORDACTE_1_IMP", idDemande, immediat, Inscriptions, null) { Source = SourceInscription, TypeDestinataire = "ENTITE" };
            yield return new(SansRecepisse, "LOT2_RECEPISSE_INS", idDemande, immediat, Inscriptions, client) { Source = SourceInscription };
            yield return new(SansFacture, "LOT2_FACTURE", idDemande, immediat, Inscriptions, client) { Source = AucuneSource };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Écritures (aucun contrôle après).
        var (numeroInscription, refusNumero) = await CreationV2.NumeroAsync(geste, serie.Trim(), dateInscription.Year, ct);
        if (numeroInscription is null) return IssueGeste.Refuser(refusNumero!);
        var (registre, refusRegistre) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, dateInscription.Year, ct);
        if (registre is null) return IssueGeste.Refuser(refusRegistre!);
        // La mention marginale (lot 28, 05/12/2026) : son numéro de registre EAR de l'année de sa date, pris AVANT la première écriture (aucun refus après).
        // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée (grep MENTION_MARGINALE) : la mention saisie n'avait ni numéro de registre ni écriture.
        var dateMentionEcrite = dateMention ?? await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        string? registreMention = null;
        if (mentionCochee)
        {
            var (numeroRegistreMention, refusNumeroMention) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, dateMentionEcrite.Year, ct);
            if (numeroRegistreMention is null) return IssueGeste.Refuser(refusNumeroMention!);
            registreMention = numeroRegistreMention;
        }

        var idCreance = await geste.InsererAsync("rec.Creance", "Id", new Dictionary<string, object?>
        {
            ["LiquideEvaluee"] = true, ["Monnaie"] = monnaie, ["MontantTotal"] = montant, ["DateExpiration"] = expiration, ["SaufMemoire"] = false,
            ["Article244"] = false, ["DispositionsParticulieres"] = false, ["AlienableChosesFongibles"] = false, ["AlienablePartsSociales"] = false,
            ["ActionResolutoire"] = false, ["PacteCommissoire"] = false, ["MarqueBrevetDessinModele"] = false,
        }, ct);
        var idInscription = await geste.InsererAsync("rec.Inscription", "Id", new Dictionary<string, object?>
        {
            ["IdCreance"] = idCreance, ["IdInscriptionPrecedente"] = precedente?.Id, ["NumeroInscription"] = numeroInscription, ["TypeInscription"] = t.Code,
            ["ParTransfert"] = false, ["DateInscription"] = dateInscription, ["DatePeremption"] = peremption, ["DateEffet"] = dateInscription,
            ["Renouvelable"] = renouvelable, ["EtatInfo"] = "1", ["DateDiffusion"] = diffusion, ["EtatVax"] = "0101", ["DateMaj"] = geste.Maintenant.Date,
            ["NumeroRegistre"] = registre,
        }, ct);

        int? idDomicile = null;
        if (S(Creancier, ChampDomicile) is { Length: > 0 } domicile)
            idDomicile = await geste.InsererAsync("v2.DOMICILE_ELU", "DMCEL_ID_DMCEL", new Dictionary<string, object?>
            {
                ["DMCEL_TEXTE"] = domicile, ["DMCEL_LIGNE_ADRESSE_1"] = adresse.Length > 0 ? adresse : null,
                ["DMCEL_CODE_POSTAL"] = codePostal.Length > 0 ? codePostal : null, ["DMCEL_LOCALITE_POSTALE"] = ville.Length > 0 ? ville.ToUpperInvariant() : null,
                ["DMCEL_ID_ADRBS"] = idAdresseCreancier,
            }, ct);
        await geste.InsererAsync("v2.CREANCIER", "CREND_ID_CREND", new Dictionary<string, object?>
        {
            ["CREND_ID_INSCR"] = idInscription, ["CREND_ID_DMCEL"] = idDomicile, ["CREND_ID_ADRBS"] = idAdresseCreancier, ["CREND_NUM_ORDRE"] = (short)1,
            ["CREND_SUBROGE"] = false, ["CREND_CIVILITE"] = "PM", ["CREND_NOM"] = nomCreancier, ["CREND_RESOLUTION"] = false,
            ["CREND_FORME_JURIDIQUE_UTI"] = Vide(S(Creancier, ChampForme)), ["CREND_NUM_SIREN"] = Vide(S(Creancier, ChampSirenCreancier).Replace(" ", "", StringComparison.Ordinal)),
            ["CREND_RCS_VILLE"] = Vide(S(Creancier, ChampVilleRcs)),
        }, ct);
        // Le deuxième créancier (CREANCIER d'ordre 2) : son adresse s'il en a une, comme le premier ; sans domicile élu ni ville du RCS saisie.
        if (decision.Length == 0 && nomCreancier2.Length > 0)
        {
            int? idAdresseCreancier2 = adresse2.Length > 0 ? await geste.InsererAsync("rec.Adresse", "Id", new Dictionary<string, object?>
            {
                ["NomVoie"] = adresse2, ["CodePostal"] = codePostal2, ["Localite"] = ville2.ToUpperInvariant(), ["Pays"] = "FRA", ["EtatInfo"] = "1",
            }, ct) : null;
            await geste.InsererAsync("v2.CREANCIER", "CREND_ID_CREND", new Dictionary<string, object?>
            {
                ["CREND_ID_INSCR"] = idInscription, ["CREND_ID_ADRBS"] = idAdresseCreancier2, ["CREND_NUM_ORDRE"] = (short)2,
                ["CREND_SUBROGE"] = false, ["CREND_CIVILITE"] = "PM", ["CREND_NOM"] = nomCreancier2, ["CREND_RESOLUTION"] = false,
                ["CREND_FORME_JURIDIQUE_UTI"] = Vide(S(Creancier2, ChampForme2)),
                ["CREND_NUM_SIREN"] = Vide(S(Creancier2, ChampSiren2).Replace(" ", "", StringComparison.Ordinal)),
            }, ct);
        }
        if (S(Bien, ChampBien) is { Length: > 0 } bien)
            await geste.InsererAsync("v2.BIEN_CONCERNE", "BNCNC_ID_BNCNC", new Dictionary<string, object?>
            {
                ["BNCNC_ID_INSCR"] = idInscription, ["BNCNC_DESCRIPTION"] = bien, ["BNCNC_SAISIE_PARTIELLE"] = false, ["BNCNC_DEPLACEMENT"] = false,
                ["BNCNC_FACT_ANNEXEE"] = false, ["BNCNC_DIMINUTION_PART_STOCKS"] = false, ["BNCNC_NUM_ORDRE"] = (short)1,
            }, ct);
        var idDebiteur = await EcrireDebiteurAsync(geste, idInscription, deb, 1, ct);
        // Le deuxième débiteur (DEBITEUR_END d'ordre 2), à la validation seule, comme le deuxième créancier ; sa commande d'état se passe plus bas.
        int? idDebiteur2 = debiteur2 is null ? null : await EcrireDebiteurAsync(geste, idInscription, debiteur2, 2, ct);
        // Le warrant (lot 28) : la ligne WARRANT de l'inscription, pour un type de warrant (RIG v2 : AddWarrant, OPEG_INSCRIPTION.cs:335-338).
        if (warrant is not null) await EcrireWarrantAsync(geste, idInscription, warrant, ct);
        // L'acte d'endettement de l'inscription (lot 28, 05/12/2026) : sa ligne ACTE_ENDETTEMENT, lue et contrôlée avant toute écriture.
        int? idActe = acte is null ? null : await EcrireActeAsync(geste, idInscription, acte, ct);
        var idFormalite = await geste.InsererAsync("v2.FORMALITE_ENDETTEMENT", "FMEDT_ID_FMEDT", new Dictionary<string, object?>
        {
            ["FMEDT_ID_INSCR"] = idInscription, ["FMEDT_DATE_FORMALITE"] = dateInscription, ["FMEDT_NUM_REGISTRE"] = registre,
            ["FMEDT_TRAITEMENT_SURV"] = false, ["FMEDT_IS_DEMAT"] = false, ["FMEDT_VIDI_ARCHIVAGE_ETAT"] = "0",
        }, ct);

        // Le renouvellement (en-tête) : la mention REN2 de la nouvelle, puis l'ancienne non renouvelable, radiée, et sa mention REN1.
        if (precedente is not null)
        {
            var refusMention = await MentionRenouvellementAsync(geste, idInscription, "REN2",
                $"Cette inscription renouvelle celle prise le {FormeLigne.Date(precedente.DateInscription)} sous le numéro {precedente.Numero}", dateInscription, ct);
            if (refusMention is not null) return IssueGeste.Refuser(refusMention);
            await geste.EcrireAsync("UPDATE rec.Inscription SET Renouvelable = 0, DateMaj = @jour WHERE Id = @id", ct,
                new SqlParameter("@jour", geste.Maintenant.Date), new SqlParameter("@id", precedente.Id));
            await geste.InsererAsync("v2.RADIATION_TOTALE", "RDTTL_ID_RDTTL", new Dictionary<string, object?>
            {
                ["RDTTL_ID_INSCR"] = precedente.Id, ["RDTTL_DATE_RADIATION"] = dateInscription, ["RDTTL_NUM_REGISTRE"] = precedente.Registre,
                ["RDTTL_TEXTE_RADIATION"] = null,
            }, ct);
            refusMention = await MentionRenouvellementAsync(geste, precedente.Id, "REN1",
                $"Cette inscription est renouvelée par celle prise le {FormeLigne.Date(dateInscription)} sous le numéro {numeroInscription}", dateInscription, ct);
            if (refusMention is not null) return IssueGeste.Refuser(refusMention);
        }

        // La saisie en masse (lot 28 du plan-0b5d53ce) : la demande MÈRE du lot, créée par la première ligne écrite (GesteEcran.Lot). Ses traces
        // (la mère créée) partent avec la ligne qui la crée.
        CreationV2.DemandeCreee? mere = null;
        TraceGeste[] tracesDuLot = [];
        if (EnLot(geste))
        {
            var (mereLue, refusMere, tracesMere) = await MereDuLotAsync(geste, t.Code, fraisPostaux, dateInscription, ct);
            if (mereLue is null) return IssueGeste.Refuser(refusMere!);
            (mere, tracesDuLot) = (mereLue, tracesMere);
        }

        // Le commentaire (OPEG_INSCRIPTION.cs:240-244) : une note de l'inscription, datée de la date de travail ; son texte vide ne s'écrit pas.
        if (texteCommentaire.Length > 0)
            await geste.InsererAsync("v2.ZONE_NOTE", "ZNNT_ID_ZNNT", new Dictionary<string, object?>
            {
                ["ZNNT_ID_INSCR"] = idInscription, ["ZNNT_DATE"] = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct),
                ["ZNNT_TEXTE"] = texteCommentaire, ["ZNNT_PUBLIABLE"] = commentairePubliable,
            }, ct);

        // La mention marginale saisie (OPEGS_MENTION_MARGINALE.cs:163-168 : une formalité par mention neuve, MentionMarginale.Sauve : sa formalité et son
        // registre). Sa formalité porte la date de travail, comme la mention d'un dossier MMA (EcrivainMentionsEnMarge, lot 12).
        int? idMention = null;
        if (registreMention is not null)
        {
            idMention = await geste.InsererAsync("v2.MENTION_MARGINALE", "MNMRG_ID_MNMRG", new Dictionary<string, object?>
            {
                ["MNMRG_ID_INSCR"] = idInscription, ["MNMRG_DATE"] = dateMentionEcrite, ["MNMRG_TYPE_MMA"] = typeMention, ["MNMRG_TEXTE_MENTION"] = texteMention,
                ["MNMRG_NUM_REGISTRE"] = registreMention, ["MNMRG_ETAT_EDIT_C"] = nePasEditer,
            }, ct);
            await geste.InsererAsync("v2.FORMALITE_ENDETTEMENT", "FMEDT_ID_FMEDT", new Dictionary<string, object?>
            {
                ["FMEDT_ID_MNMRG"] = idMention, ["FMEDT_DATE_FORMALITE"] = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct),
                ["FMEDT_NUM_REGISTRE"] = registreMention, ["FMEDT_TRAITEMENT_SURV"] = false, ["FMEDT_IS_DEMAT"] = false, ["FMEDT_VIDI_ARCHIVAGE_ETAT"] = "0",
            }, ct);
        }

        // La demande CINS validée (PROC_CINS.cs:205-213) et ce que Demande.CreateDemande écrit avec elle ; la demande en réclamation reprise
        // (sa réponse) : validée, plus en cours, la date de réception sur son dernier détail et ses motifs survenus.
        CreationV2.DemandeCreee demande;
        if (reclamee is not null)
        {
            demande = new CreationV2.DemandeCreee(reclamee.Id, reclamee.Numero, reclamee.IdAffaire);
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V', DMND_EN_COURS = 0 WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", demande.Id));
            if (await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenement, ct) is { } evenementReclame)
                await ReclamationRefusV2.ReceptionAsync(geste, evenementReclame, reception!.Value, survenus: true, ct);
        }
        else
        {
            // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la CINS creee ici posait son arrivee par un appel explicite (bloc
            // « reclamee is null ») ; CreerDemandeAvecArriveeAsync la pose a la creation, dans le meme geste (CreationV2.cs:386).
            var (creee, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, CodeProcessus, "V", ct);
            if (creee is null) return IssueGeste.Refuser(refusDemande!);
            demande = creee;
            // Une inscription de saisie en masse est une demande FILLE de la mère du lot (DMND_ID_DMND_MERE, PROC_CINSM.cs:382-438).
            if (mere is not null) await EditionsV2.LierAsync(geste, demande.Id, mere.Id, [], ct);
        }
        var nom = $"{deb.Designation} ({(CodesProcessus.TryGetValue(t.Code, out var cp) ? cp : "")})";
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ID_INSCR = @i, DMND_ID_FMEDT = @f, DMND_NUM_INDICATIF = @n, DMND_NOM = LEFT(@nom, 255), DMND_LES_NUMEROS = @r,
                DMND_DATE_VALIDATION = @maintenant
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@i", idInscription), new SqlParameter("@f", idFormalite), new SqlParameter("@n", numeroInscription),
            new SqlParameter("@nom", nom), new SqlParameter("@r", registre), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));

        // Hors lot : la facture de l'inscription, sur sa demande. Dans une saisie en masse : ses articles sur la demande MÈRE, sans facture -- la
        // facture unique du lot s'écrit au dernier paquet (FactureDuLotAsync).
        FacturationV2.Facturation? facture = null;
        int idClient;
        int? idClientCree;
        if (mere is null)
        {
            (facture, idClientCree, var refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
            if (facture is null) return IssueGeste.Refuser(refusEcriture!);
            idClient = facture.Facture.Client;
        }
        else
            (idClient, idClientCree, _) = await FacturationV2.EcrireArticlesAsync(geste, preparation,
                new FacturationV2.DemandeAFacturer(mere.Id, mere.Numero, mere.IdAffaire), ct);
        var editions = await EditionsRcsV2.EcrireAsync(geste, null,
            [.. EditionsRcsV2.Retenues(geste, Prevues(demande.Id, await DestinataireAsync(geste, idClient, ct)))], parametres, "", ct);
        // La commande d'état d'endettement (PROC_CINS.cs:286-310), après la facture : sa ligne porte le numéro de la facture (dans un lot, la
        // facture unique, écrite plus tard, le renseigne).
        int? idCommande = commande ? await EcrireCommandeEtatAsync(geste, idDebiteur, deb, idInscription, demande.Id, facture?.Facture.Numero ?? "",
                                                                  typesEtat, kbis, certif, dateInscription, ct) : null;
        // La commande du deuxième débiteur (lot 28, 04/12/2026) : sa ligne, rattachée à son débiteur d'ordre 2 (RIG v2 : une par débiteur, PROC_CINS.cs:293-311).
        int? idCommandeDeuxieme = commandeDeuxieme && idDebiteur2 is { } id2 && debiteur2 is not null
            ? await EcrireCommandeEtatAsync(geste, id2, debiteur2, idInscription, demande.Id, facture?.Facture.Numero ?? "", typesEtat, kbisDeuxieme, certifDeuxieme,
                                            dateInscription, ct)
            : null;

        var idTexte = demande.Id.ToString(CultureInfo.InvariantCulture);
        var message = $"Inscription {numeroInscription} ({t.Libelle}) du {FormeLigne.Date(dateInscription)} enregistrée sur {deb.Designation} au profit de " +
                      $"{nomCreancier}{(nomCreancier2.Length > 0 ? $" et de {nomCreancier2}" : "")} (registre {registre}{(peremption is { } p ? $", péremption le {FormeLigne.Date(p)}" : "")}) ; demande {demande.Numero} validée" +
                      (reclamee is null ? "" : $", réponse à la réclamation reçue le {FormeLigne.Date(reception!.Value)}") +
                      (precedente is null ? "" : $" ; elle renouvelle l'inscription {precedente.Numero}, radiée le {FormeLigne.Date(dateInscription)} et devenue non " +
                                                 "renouvelable, une mention en marge sur chacune") +
                      $" ; {(facture is null ? "la facture de la saisie en masse est écrite à la fin du lot" : facture.Message())} ; {EditionsRcsV2.Message(editions)}" +
                      (texteCommentaire.Length > 0 ? $" ; commentaire enregistré{(commentairePubliable ? " (publiable)" : "")}" : "") +
                      (registreMention is null ? "" : $" ; mention marginale {typeMention} enregistrée (registre {registreMention})") +
                      (acte is null ? "" : $" ; acte d'endettement {acte.Code} enregistré") +
                      (idCommande is not null ? $" ; état d'endettement commandé ({string.Join(", ", typesEtat)}{(kbis ? ", Kbis joint" : "")}{(certif ? ", certificat de non-faillite" : "")}), en attente de RIG v2" : "") +
                      (idCommandeDeuxieme is not null ? " ; état du deuxième débiteur commandé, en attente de RIG v2" : "") +
                      (warrant is null ? "" : " ; warrant écrit") +
                      $". {NonRepris}";
        return await AvecEditionsAsync(geste, demande.Id, ct, new IssueGeste.Fait(message,
            [new TraceGeste("dossier", $"l'inscription {numeroInscription} ({t.Code}) de {deb.Designation}", idInscription.ToString(CultureInfo.InvariantCulture), "a cree",
                null, new { Inscription = numeroInscription, Type = t.Code, Registre = registre, Date = FormeLigne.Date(dateInscription), Debiteur = deb.NumeroGestion,
                            Creancier = nomCreancier, Montant = montant, Demande = demande.Numero }),
             new TraceGeste("dossier", $"la demande CINS {demande.Numero}", idTexte, reclamee is null ? "a cree" : "a modifie",
                 reclamee is null ? null : new { Etat = "Réclamation" }, new { Etat = "Validée", Nom = nom, Facture = facture?.Facture.Numero, Mere = mere?.Numero }),
             .. (precedente is null ? Array.Empty<TraceGeste>() :
                 [new TraceGeste("dossier", $"l'inscription {precedente.Numero} ({precedente.Type})", precedente.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                     new { Renouvelable = true }, new { Renouvelable = false, Radiee = FormeLigne.Date(dateInscription), RenouveleePar = numeroInscription })]),
             .. (facture?.Traces(idClientCree) ?? Array.Empty<TraceGeste>()),
             .. tracesDuLot,
             .. EditionsRcsV2.Traces(editions),
             .. (warrant is null ? Array.Empty<TraceGeste>() : [new TraceGeste("dossier", $"le warrant de l'inscription {numeroInscription}", idInscription.ToString(CultureInfo.InvariantCulture),
                 "a cree", null, new { Qualite = warrant.Qualite, Transfert = warrant.Transfert, Garde = warrant.Garde, Aliener = warrant.Aliener, Ordre = warrant.Ordre })]),
             .. (idActe is { } idAct ? [new TraceGeste("dossier", $"l'acte d'endettement {acte!.Code} de l'inscription {numeroInscription}", idAct.ToString(CultureInfo.InvariantCulture),
                 "a cree", null, new { Code = acte!.Code, Auteur = acte.Auteur, Date = acte.DateActe is { } da ? FormeLigne.Date(da) : null })] : Array.Empty<TraceGeste>()),
             .. (idMention is { } idMen ? [new TraceGeste("dossier", $"la mention {typeMention} de l'inscription {numeroInscription}", idMen.ToString(CultureInfo.InvariantCulture),
                 "a cree", null, new { Type = typeMention, Registre = registreMention, Date = FormeLigne.Date(dateMentionEcrite), NePasEditer = nePasEditer })] : Array.Empty<TraceGeste>()),
             .. (idCommandeDeuxieme is { } idCmd2 ? [new TraceGeste("dossier", $"la commande d'état d'endettement de {debiteur2!.Designation}", idCmd2.ToString(CultureInfo.InvariantCulture),
                 "a cree", null, new { Types = string.Join(",", typesEtat), Kbis = kbisDeuxieme, Etat = "En attente" })] : Array.Empty<TraceGeste>()),
             .. (idCommande is { } idCmd ? [new TraceGeste("dossier", $"la commande d'état d'endettement de {deb.Designation}", idCmd.ToString(CultureInfo.InvariantCulture),
                 "a cree", null, new { Types = string.Join(",", typesEtat), Kbis = kbis, Etat = "En attente" })] : Array.Empty<TraceGeste>())],
            [idTexte]));
    }

    // ------------------------------------------------------------ LA RÉCLAMATION, LE REFUS ET LA MISE EN ATTENTE (en-tête)

    private static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, DossierDebiteur deb, TypeLu t, DateTime dateInscription,
        ReclamationRefusV2.MotifSaisi motif, bool recommande, DateTime? reception, DemandeReclamee? reclamee, CancellationToken ct)
    {
        var decision = ReclamationRefusV2.Decision(geste);
        var refus = decision == ReclamationRefusV2.Refuser;
        var attente = decision == ReclamationRefusV2.Attendre;
        var etat = refus ? "O" : attente ? "W" : "N";
        var dateTravail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        var designation = deb.Designation.Length > 100 ? deb.Designation[..100] : deb.Designation;

        // Un refus est facturé (24-PNRET en recommandé, sinon les frais saisis) ; une réclamation ne l'est pas, son client reçoit la lettre.
        FacturationV2.Preparation? facturation = null;
        FacturationV2.ClientChoisi? client = null;
        if (refus)
        {
            List<FacturationV2.ArticleDemande> articles = recommande ? [new("24-PNRET", 1, $"|N°  : {designation}")] : [];
            var (preparee, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, dateTravail, false, ct);
            if (preparee is null) return refusFacture!;
            facturation = preparee;
        }
        else
        {
            if (SaisiesFacture.FirstOrDefault(c => CreationV2.Saisi(geste, FacturationV2.Etape, c).Length > 0) is { } champFacture)
                return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, champFacture,
                    $"{(attente ? "Une mise en attente" : "Une réclamation")} d'inscription n'est pas facturée (RIG v2 : aucune facture sur ses " +
                    "réclamations) : seul le client à facturer sert, sa lettre lui est adressée."));
            var (lu, _, refusClient) = await FacturationV2.ClientsAsync(geste, null, CodeProcessus, ct);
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
            yield return new(SansLettreDecision, refus ? "LOT2_REFUS_INS" : attente ? "LOT2_ATTENTE_INS" : "LOT2_RECLAM_INS", idDemande, immediat, Inscriptions,
                             destinataire) { Source = SourceInscription };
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
        else
        {
            var (creee, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, CodeProcessus, etat, ct);
            if (creee is null) return IssueGeste.Refuser(refusDemande!);
            demande = creee;
        }
        var denomination = deb.Denomination.Length > 0 ? deb.Denomination : $"{deb.Patronyme} {deb.Prenom}".Trim();
        var nom = $"Inscription de type {t.Code} ({(CodesProcessus.TryGetValue(t.Code, out var cp) ? cp : "")}) en date du {FormeLigne.Date(dateInscription)} " +
                  $"à l'encontre de {denomination} {deb.Siren}";
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = @etat, DMND_EN_COURS = 0, DMND_NOM = LEFT(@nom, 255), DMND_NUM_INDICATIF = NULLIF(@siren, ''),
                DMND_DATE_VALIDATION = @maintenant
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@etat", etat), new SqlParameter("@nom", nom), new SqlParameter("@siren", deb.Siren),
            new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, demande.Id, TypeEvenement, etat, motif, reception, ct);
        var retourner = refus ? await ReclamationRefusV2.RetournerAsync(geste, demande.Id, dateTravail, ct) : null;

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
        var editions = await EditionsRcsV2.EcrireAsync(geste, null,
            [.. EditionsRcsV2.Retenues(geste, Prevues(demande.Id, demande.Numero, await DestinataireAsync(geste, idClient, ct)))], parametres, "", ct);

        var quoi = refus ? "Refus" : attente ? "Mise en attente" : "Réclamation";
        var idTexte = demande.Id.ToString(CultureInfo.InvariantCulture);
        var message = $"{quoi} de l'inscription de type {t.Code} ({t.Libelle}) sur {deb.Designation} {(refus ? "enregistré" : "enregistrée")}, demande {demande.Numero}, " +
                      $"motif {motif.Code} : {motif.Texte}" + (reclamee is null ? "" : $" ; réponse à la réclamation reçue le {FormeLigne.Date(reception!.Value)}") +
                      (facture is null ? " ; non facturée" : $" ; {facture.Message()}") + $" ; {EditionsRcsV2.Message(editions)}.";
        return await AvecEditionsAsync(geste, demande.Id, ct, new IssueGeste.Fait(message,
            [new TraceGeste("dossier", $"{(refus ? "le refus" : attente ? "la mise en attente" : "la réclamation")} de l'inscription de {deb.Designation} (demande CINS {demande.Numero})", idTexte,
                reclamee is null ? "a cree" : "a modifie", reclamee is null ? null : new { Etat = "Réclamation" },
                new { Etat = refus ? "Refus" : attente ? "Mise en attente" : "Réclamation", Motif = $"{motif.Code} : {motif.Texte}", Evenement = TypeEvenement, Detail = ecrite.IdDetail,
                      Retourner = retourner, Recommande = recommande ? "oui" : "non" }),
             .. (facture?.Traces(idClientCree) ?? []),
             .. EditionsRcsV2.Traces(editions)],
            [idTexte]));
    }

    /// <summary>La demande CINS en réclamation du débiteur (la dernière) : son numéro indicatif est le SIREN (PROC_CINS.cs:202) ; null sans SIREN.</summary>
    private static async Task<DemandeReclamee?> ReclameeAsync(GesteEnCours geste, DossierDebiteur deb, CancellationToken ct)
    {
        if (deb.Siren.Length == 0) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ID_AFFRE FROM v2.DEMANDE
            WHERE DMND_CODE_PROSS = @p AND DMND_ETAT_DEMANDE = 'N' AND DMND_NUM_INDICATIF = @s ORDER BY DMND_ID_DMND DESC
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

    /// <summary>Les codes d'un champ « types » (« C, L ») : en majuscules, sans doublon ni vide.</summary>
    private static List<string> CodesTypes(string texte) =>
        texte.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
             .Select(code => code.ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>L'entreprise a un NON-INSCRIT (v2.NON_INSCRIT, rattaché à l'entreprise) : son Kbis ne se commande pas (OPE_COMMANDE_ETAT.cs:91-93).</summary>
    private static async Task<bool> EstNonInscritAsync(GesteEnCours geste, int idEntreprise, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.NON_INSCRIT WHERE NINSC_ID_RPRTR = @e", ct, new SqlParameter("@e", idEntreprise));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    /// <summary>Le type d'une mention est un code de TYPE_MMA de la base du greffe (OPE_MENTION_MARGINALE.cs:118 : la combo des types).</summary>
    private static async Task<bool> TypeMentionAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.TYPE_MMA WHERE R_TYPEMMA_VALEUR = @t", ct, new SqlParameter("@t", code));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    /// <summary>L'acte saisi et contrôlé comme RIG v2 le contrôle (OPE_ACTE_ENDETTEMENT.cs ; ULT_COMBO_ACTE_ENDETTEMENT.cs) : un code de CODE_ACTE_END compatible
    /// avec le type (COMPATIBILITE_TYPEINS_ACTEEND.CPBTA_COMPATIBLE_INS = 1), sa date exigée par le code (R_CODEACTEEN_DATE_PIECE_OBLIG), son auteur exigé par la
    /// compatibilité (CPBTA_COMPATIBLE_AUTEUR), les longueurs de la table. Sa désignation, à défaut, vaut le texte par défaut du code (ActeEndettement.cs:154-155).
    /// Les erreurs vont dans la liste, champ par champ (lot 1 du plan) : rien n'est écrit tant qu'une seule reste.</summary>
    private static async Task<ActeSaisi?> LireActeAsync(GesteEnCours geste, string type, bool obligatoire, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        string Lu(string champ) => CreationV2.Saisi(geste, Acte, champ);
        var code = Lu(ChampCodeActe);
        if (code.Length == 0)
        {
            erreurs.Add(IssueGeste.Champ(Acte, ChampCodeActe, obligatoire
                ? $"« {ChampCodeActe} » est obligatoire pour le type {type} (paramètre EtatActeEnd du greffe)."
                : CreationV2.Obligatoire(ChampCodeActe)));
            return null;
        }
        string? codeTable = null, designation = null;
        var dateExigee = false;
        var auteurExige = false;
        await using (var r = await geste.LireAsync("""
            SELECT c.R_CODEACTEEN_VALEUR, c.R_CODEACTEEN_DATE_PIECE_OBLIG, c.R_CODEACTEEN_TEXTE_PAR_DEFAUT, p.CPBTA_COMPATIBLE_AUTEUR
            FROM v2.CODE_ACTE_END AS c
            JOIN v2.COMPATIBILITE_TYPEINS_ACTEEND AS p ON p.CPBTA_CODE_ACTE_ENDETTEMENT = c.R_CODEACTEEN_VALEUR
            WHERE c.R_CODEACTEEN_VALEUR = @c AND p.CPBTA_TYPE_INSCRIPTION = @t AND p.CPBTA_COMPATIBLE_INS = 1
            """, ct, new SqlParameter("@c", code), new SqlParameter("@t", type)))
        {
            if (await r.ReadAsync(ct))
            {
                codeTable = r.GetString(0).Trim();
                dateExigee = !r.IsDBNull(1) && r.GetBoolean(1);
                designation = r.IsDBNull(2) ? null : Vide(r.GetString(2).Trim());
                auteurExige = !r.IsDBNull(3) && r.GetBoolean(3);
            }
        }
        if (codeTable is null)
        {
            erreurs.Add(IssueGeste.Champ(Acte, ChampCodeActe, $"« {ChampCodeActe} » : {code} n'est pas un acte d'endettement compatible avec le type {type} " +
                                                              "(CODE_ACTE_END, COMPATIBILITE_TYPEINS_ACTEEND)."));
            return null;
        }

        var dateTexte = Lu(ChampDateActe);
        DateTime? dateActe = null;
        if (dateTexte.Length > 0)
        {
            dateActe = CreationV2.Date(dateTexte);
            if (dateActe is null) erreurs.Add(IssueGeste.Champ(Acte, ChampDateActe, $"« {ChampDateActe} » : date illisible ({dateTexte})."));
        }
        else if (dateExigee) erreurs.Add(IssueGeste.Champ(Acte, ChampDateActe, $"« {ChampDateActe} » est obligatoire pour l'acte {codeTable}."));
        var auteur = Lu(ChampAuteur);
        if (auteur.Length == 0 && auteurExige) erreurs.Add(IssueGeste.Champ(Acte, ChampAuteur, $"« {ChampAuteur} » est obligatoire pour l'acte {codeTable}."));
        var dateEnregistrementTexte = Lu(ChampDateEnregistrement);
        DateTime? dateEnregistrement = null;
        if (dateEnregistrementTexte.Length > 0)
        {
            dateEnregistrement = CreationV2.Date(dateEnregistrementTexte);
            if (dateEnregistrement is null)
                erreurs.Add(IssueGeste.Champ(Acte, ChampDateEnregistrement, $"« {ChampDateEnregistrement} » : date illisible ({dateEnregistrementTexte})."));
        }
        var localisation = Lu(ChampLocalisation);
        var lieu = Lu(ChampLieuEnregistrement);
        var reponse = Lu(ChampReponseImpaye);
        var duree = Lu(ChampDuree);
        if (auteur.Length > 128) erreurs.Add(IssueGeste.Champ(Acte, ChampAuteur, $"« {ChampAuteur} » : 128 caractères au plus (ACEND_AUTEUR)."));
        if (localisation.Length > 128) erreurs.Add(IssueGeste.Champ(Acte, ChampLocalisation, $"« {ChampLocalisation} » : 128 caractères au plus (ACEND_LOCALISATION_AUTEUR)."));
        if (lieu.Length > 35) erreurs.Add(IssueGeste.Champ(Acte, ChampLieuEnregistrement, $"« {ChampLieuEnregistrement} » : 35 caractères au plus (ACEND_LIEU_ENREGISTREMENT)."));
        if (reponse.Length > 35) erreurs.Add(IssueGeste.Champ(Acte, ChampReponseImpaye, $"« {ChampReponseImpaye} » : 35 caractères au plus (ACEND_REPONSE_IMPAYE)."));
        if (duree.Length > 2) erreurs.Add(IssueGeste.Champ(Acte, ChampDuree, $"« {ChampDuree} » : 2 caractères au plus (ACEND_DUREE_VALIDITE)."));
        return new ActeSaisi(codeTable, dateActe, Vide(auteur), Vide(localisation), dateEnregistrement, Vide(lieu), Vide(reponse), Vide(duree), designation);
    }

    /// <summary>La ligne ACTE_ENDETTEMENT de l'inscription (ActeEndettement.cs) : ses dates, son auteur, sa réponse à l'impayé, sa durée de validité. Le certificat
    /// de dépôt et l'état d'édition restent à faux : les éditions de l'acte ne sont pas reprises. Renvoie l'identifiant de la ligne.</summary>
    private static Task<int> EcrireActeAsync(GesteEnCours geste, int idInscription, ActeSaisi a, CancellationToken ct) =>
        geste.InsererAsync("v2.ACTE_ENDETTEMENT", "ACEND_ID_ACEND", new Dictionary<string, object?>
        {
            ["ACEND_ID_INSCR"] = idInscription, ["ACEND_CODE_ACTE_END"] = a.Code, ["ACEND_DATE_ACTE"] = a.DateActe, ["ACEND_AUTEUR"] = a.Auteur,
            ["ACEND_LOCALISATION_AUTEUR"] = a.Localisation, ["ACEND_DATE_ENREGISTREMENT"] = a.DateEnregistrement, ["ACEND_LIEU_ENREGISTREMENT"] = a.LieuEnregistrement,
            ["ACEND_REPONSE_IMPAYE"] = a.ReponseImpaye, ["ACEND_DUREE_VALIDITE"] = a.Duree, ["ACEND_DESIGNATION"] = a.Designation,
            ["ACEND_ETAT_EDIT_C"] = false, ["ACEND_CERTIFICAT_DEPOT"] = false,
        }, ct);

    /// <summary>Le code de l'article d'un type commandé par défaut (CommandeEtatEndettement.GetArticlesByCommande, :398-455 : la valeur de RIG v2 quand le greffe n'en
    /// a pas fixé une). E n'a pas d'article : RIG v2 le range sous P (FT 17308). R est désactivé dans RIG v2, X se traite à part.</summary>
    private static readonly IReadOnlyDictionary<string, string> RequiInsParDefaut = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["N"] = "21-PNFCE", ["J"] = "21-PNNJE", ["V"] = "21-PNVFE", ["A"] = "21-PNFAE", ["B"] = "21-PNAGE", ["O"] = "21-PNMOE", ["S"] = "21-PNSSE",
        ["M"] = "21-PNANE", ["T"] = "21-PNPTE", ["P"] = "21-PNPEE", ["C"] = "21-PNCBE", ["L"] = "21-PNLR", ["W"] = "21-PNWWE", ["I"] = "21-PNMIE",
        ["D"] = "21-PNDCE", ["F"] = "21-PNPDE", ["K"] = "21-PNGSE", ["G"] = "21-PNGDE", ["Y"] = "21-PNSCE", ["H"] = "21-PNHFE", ["Z"] = "21-PNNJE",
        ["Q"] = "21-PNHFE", ["JF"] = "21-PNGDE", ["NP"] = "21-PNGDE", ["SF"] = "21-PNGDE", ["SP"] = "21-PNGDE", ["SM"] = "21-PNGDE", ["WA"] = "21-PNGDE",
        ["U"] = "21-PNINS",
    };

    /// <summary>Les articles de la commande d'état d'un débiteur, comme RIG v2 les compose (CommandeEtatEndettement.GetArticlesByCommande, :384-455) : le Kbis (KBIS et
    /// 213 ; KEIRL et 256 pour un dossier I ; KAC et 223 pour un dossier AC), le certificat de non-faillite (26-REQUI, 26-1, 26-2), un article par type commandé
    /// (REQUI_INS_&lt;type&gt; des réglages du greffe, à défaut RequiInsParDefaut ; 21-99 pour un J, un A ou un B quand aucun N n'est commandé ; X à part), et le 802
    /// du guichet quand les frais postaux se facturent. Un article déjà là reprend +1 (GererArticles, :447-452). Non repris : le type « TOUT » (21-PCOMPLET), que le
    /// champ des types ne saisit pas.</summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesCommandeAsync(GesteEnCours geste, DossierDebiteur deb, IReadOnlyCollection<string> types,
        bool kbis, bool certif, bool fraisPostaux, CancellationToken ct)
    {
        var articles = new List<FacturationV2.ArticleDemande>();
        void Ajouter(string code, string commentaire)
        {
            var i = articles.FindIndex(x => x.Code == code);
            if (i < 0) articles.Add(new FacturationV2.ArticleDemande(code, 1, commentaire));
            else articles[i] = articles[i] with { Quantite = articles[i].Quantite + 1 };
        }
        var nomDossier = deb.Designation.Length > 100 ? deb.Designation[..100] : deb.Designation;
        if (kbis && deb.IdDossier is { } idDossier)
        {
            var typeDossier = await TypeDossierAsync(geste, idDossier, ct);
            if (typeDossier is "I1" or "I2") { Ajouter("KEIRL", nomDossier); Ajouter("256", ""); }
            else if (typeDossier == "AC") { Ajouter("KAC", nomDossier); Ajouter("223", ""); }
            else { Ajouter("KBIS", nomDossier); Ajouter("213", ""); }
        }
        if (certif)
        {
            Ajouter("26-REQUI", nomDossier);
            Ajouter("26-1", "");
            Ajouter("26-2", "");
        }
        var njaFait = types.Any(x => x.Equals("N", StringComparison.OrdinalIgnoreCase));
        foreach (var type in types)
        {
            var code = type.ToUpperInvariant();
            if (code == "X" || !RequiInsParDefaut.TryGetValue(code, out var defaut)) continue;
            Ajouter(await ParametrageGreffeAsync(geste, "REQUI_INS_" + code, defaut, ct), nomDossier);
            if (code == "N") njaFait = true;
            else if (code is "J" or "A" or "B" && !njaFait)
            {
                Ajouter("21-99", nomDossier);
                njaFait = true;
            }
        }
        foreach (var type in types.Where(x => x.Equals("X", StringComparison.OrdinalIgnoreCase)))
            Ajouter(await ParametrageGreffeAsync(geste, "REQUI_INS_X", "21-PNXE", ct), nomDossier);
        if (fraisPostaux) Ajouter("802", "");
        return articles;
    }

    /// <summary>Un réglage du greffe REQUI_INS_&lt;type&gt; (FacturationV2.ReglageAsync), à défaut la valeur de RIG v2 (Parametrage.GetValeurParametrage).</summary>
    private static async Task<string> ParametrageGreffeAsync(GesteEnCours geste, string cle, string defaut, CancellationToken ct) =>
        await FacturationV2.ReglageAsync(geste, cle, ct) is { } valeur && valeur.Trim().Length > 0 ? valeur.Trim() : defaut;

    /// <summary>Le type du dossier RCS (rec.DossierRcs.TypeRcs, par exemple « I1 », « AC », « A1 » ; le second caractère désigne le rang X1 ou X2).</summary>
    private static async Task<string?> TypeDossierAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT RTRIM(d.TypeRcs) FROM rec.DossierRcs AS d WHERE d.Id = @d", ct, new SqlParameter("@d", idDossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }

    /// <summary>Les tables des mentions PC du blocage (MENTION_OBSERVATION, CODE_MENTION, OBSERVATION_RCS, DEBITEUR_AUTRE) et la procédure collective qui exclut une
    /// mention (BlocageCNF, :485-505) : lues quand elles existent (DemandeClotureeV2.TableAsync). Voir BlocageCnfAsync.</summary>
    private static async Task<bool> MentionsLisiblesAsync(GesteEnCours geste, CancellationToken ct) =>
        await DemandeClotureeV2.TableAsync(geste, "v2.MENTION_OBSERVATION", ct) && await DemandeClotureeV2.TableAsync(geste, "v2.CODE_MENTION", ct)
        && await DemandeClotureeV2.TableAsync(geste, "v2.OBSERVATION_RCS", ct) && await DemandeClotureeV2.TableAsync(geste, "v2.DEBITEUR_AUTRE", ct)
        && await DemandeClotureeV2.TableAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);

    /// <summary>Le blocage du certificat de non-faillite d'un débiteur (CommandeEtatEndettement.BlocageCNF, :477-560), dans l'ordre de RIG v2. (1) La procédure collective de
    /// l'entreprise (VerifSiPC, « ENTR », :567-612) : deux procédures bloquent ; une seule ne bloque pas si elle n'est pas diffusable (non diffusable et sans non-inscrit),
    /// si son code de clôture arrête la diffusion, ou si son état est « N ». (2) Pour un dossier RCS : un dossier plus récent de type X2 (un dossier de type 1 plus
    /// récent l'annule), puis une mention PC diffusable sur le dossier (type P, hors débiteur autre et hors procédure). (3) Pour un dossier X2 : une mention PC diffusable
    /// sur son Kbis. Un non-inscrit n'a que (1). Renvoie la raison du blocage, ou null. Les notes de RIG v2 (hors ressort, radiation) ne bloquent pas : non reprises.</summary>
    private static async Task<string?> BlocageCnfAsync(GesteEnCours geste, DossierDebiteur deb, CancellationToken ct)
    {
        const string PcEnCours = "PC en cours et diffusable ou plusieurs PC";
        var procedures = new List<(bool NonDiffusable, bool AvecNonInscrit, string EtatPc, bool ArretDiffusion)>();
        // Les tables du blocage se lisent si elles existent (DemandeClotureeV2.TableAsync, comme les paramètres d'inscription) : RIG_DEV et la base du greffe les
        // tiennent ; le banc n'en crée pas, une procédure ou une mention de test ferait entrer des lignes dans l'écran d'un autre jeu (Program.cs, .attendu).
        if (await DemandeClotureeV2.TableAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct) && await DemandeClotureeV2.TableAsync(geste, "v2.CODE_CLOTURE", ct))
        await using (var r = await geste.LireAsync("""
            SELECT TOP (2) p.PRCLL_NON_DIFFUSABLE, p.PRCLL_ID_NINSC, ISNULL(RTRIM(p.PRCLL_ETAT_PC), '') AS EtatPc,
                   CONVERT(bit, ISNULL(c.R_CODECLOTUR_ARRET_DIFF_INFO, 0)) AS ArretDiffusion
            FROM v2.PROCEDURE_COLLECTIVE AS p
            LEFT OUTER JOIN v2.CODE_CLOTURE AS c ON c.R_CODECLOTUR_VALEUR = p.PRCLL_CODE_CLOTURE
            WHERE p.PRCLL_ID_RPRTR = @e
            ORDER BY ISNULL(p.PRCLL_DATE_SAUVEGARDE, p.PRCLL_DATE_OUVERTURE) DESC
            """, ct, new SqlParameter("@e", deb.IdEntreprise)))
            while (await r.ReadAsync(ct))
                procedures.Add((!r.IsDBNull(0) && r.GetBoolean(0), !r.IsDBNull(1), r.GetString(2), r.GetBoolean(3)));
        if (procedures.Count >= 2) return PcEnCours;
        if (procedures.Count == 1)
        {
            var (nonDiffusable, avecNonInscrit, etatPc, arretDiffusion) = procedures[0];
            var diffusable = !((nonDiffusable && !avecNonInscrit) || arretDiffusion || etatPc == "N");
            if (diffusable) return PcEnCours;
        }
        if (deb.IdDossier is not { } dossier) return null;

        var type1Trouve = false;
        await using (var r = await geste.LireAsync("""
            SELECT d.Id, RTRIM(d.TypeRcs) FROM rec.DossierRcs AS d
            WHERE d.IdEntreprise = @e AND d.DateRadiation IS NULL
            ORDER BY d.DateImmatriculation DESC
            """, ct, new SqlParameter("@e", deb.IdEntreprise)))
            while (await r.ReadAsync(ct))
            {
                var rang = r.IsDBNull(1) || r.GetString(1).Length < 2 ? ' ' : r.GetString(1)[1];
                if (rang == '2' && !type1Trouve && r.GetInt32(0) != dossier) return "il existe un dossier plus récent de type X2";
                if (rang == '1') type1Trouve = true;
            }

        if (await MentionsLisiblesAsync(geste, ct)) await using (var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM v2.MENTION_OBSERVATION AS m
            JOIN v2.CODE_MENTION AS c ON m.MNTOB_CODE_MENTION = c.R_CODEMENTIO_VALEUR
            JOIN v2.OBSERVATION_RCS AS o ON m.MNTOB_ID_OBSRC = o.OBSRC_ID_OBSRC
            WHERE m.MNTOB_ID_DSRCS = @d AND c.R_CODEMENTIO_TYPE_MENTION = 'P' AND m.MNTOB_DIFFUSABLE = 1
              AND NOT EXISTS (SELECT 1 FROM v2.DEBITEUR_AUTRE AS a WHERE a.DBTAT_ID_DSRCS = @d)
              AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_DSRCS = @d)
            """, ct, new SqlParameter("@d", dossier)))
            if (await r.ReadAsync(ct)) return "il existe une mention PC diffusable sur ce dossier";

        var typeDossier = await TypeDossierAsync(geste, dossier, ct);
        if (typeDossier is not { Length: >= 2 } || typeDossier[1] != '2') return null;
        if (await MentionsLisiblesAsync(geste, ct)) await using (var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM v2.MENTION_OBSERVATION AS m
            JOIN v2.CODE_MENTION AS c ON m.MNTOB_CODE_MENTION = c.R_CODEMENTIO_VALEUR
            WHERE m.MNTOB_DIFFUSABLE = 1 AND c.R_CODEMENTIO_TYPE_MENTION = 'P' AND m.MNTOB_ID_DSRCS = @d
            """, ct, new SqlParameter("@d", dossier)))
            if (await r.ReadAsync(ct)) return "il existe une mention PC diffusable sur le Kbis";
        return null;
    }

    /// <summary>Le débiteur d'une section (« Débiteur » ou « Deuxième débiteur ») : un dossier RCS par son numéro de gestion ou son SIREN (les deux saisis
    /// doivent désigner le même dossier), ou, hors RCS, le numéro d'un NON-INSCRIT seul. Rien saisi : aucun débiteur, sans erreur si
    /// <paramref name="facultatif"/>, sinon le numéro de gestion est obligatoire. Chaque refus s'ajoute à <paramref name="erreurs"/>, sur son champ.</summary>
    private static async Task<DossierDebiteur?> ResoudreDebiteurAsync(GesteEnCours geste, string section, string champGestion, string champSiren,
                                                                      string champNonInscrit, bool facultatif, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var gestion = CreationV2.Saisi(geste, section, champGestion);
        var siren = CreationV2.Saisi(geste, section, champSiren).Replace(" ", "", StringComparison.Ordinal);
        var numeroNonInscrit = CreationV2.Saisi(geste, section, champNonInscrit);
        if (numeroNonInscrit.Length > 0)
        {
            if (gestion.Length > 0 || siren.Length > 0)
                erreurs.Add(IssueGeste.Champ(section, champNonInscrit,
                    $"« {champNonInscrit} » se saisit seul : videz le numéro de gestion et le SIREN, ou videz ce numéro."));
            else if (await NonInscritAsync(geste, numeroNonInscrit, ct) is { } nonInscrit) return nonInscrit;
            else erreurs.Add(IssueGeste.Champ(section, champNonInscrit,
                $"Aucun non-inscrit ne porte le numéro {numeroNonInscrit} dans la base du greffe (ou son entreprise manque)."));
            return null;
        }
        if (gestion.Length == 0 && siren.Length == 0)
        {
            if (!facultatif)
                erreurs.Add(IssueGeste.Champ(section, champGestion, CreationV2.Obligatoire(champGestion) +
                                                                    " Ou saisir le SIREN du débiteur, ou son numéro de non-inscrit (hors RCS)."));
            return null;
        }
        var parGestion = gestion.Length > 0 ? await DossierAsync(geste, "d.NumeroGestion = @v", gestion, ct) : null;
        var parSiren = siren.Length > 0 ? await DossierAsync(geste, "d.Siren = @v", siren, ct) : null;
        if (gestion.Length > 0 && parGestion is null)
            erreurs.Add(IssueGeste.Champ(section, champGestion, $"Aucun dossier RCS ne porte le numéro de gestion {gestion}."));
        else if (siren.Length > 0 && parSiren is null)
            erreurs.Add(IssueGeste.Champ(section, champSiren, $"Aucun dossier RCS ne porte le SIREN {siren}."));
        else if (parGestion is not null && parSiren is not null && parGestion.IdEntreprise != parSiren.IdEntreprise)
            erreurs.Add(IssueGeste.Champ(section, champSiren, $"Le SIREN {siren} n'est pas celui du dossier {gestion}."));
        else return parGestion ?? parSiren;
        return null;
    }

    /// <summary>Le DÉBITEUR d'une inscription (DEBITEUR_END, Inscription.cs:1792-1827) : l'entreprise du dossier ou du non-inscrit, son adresse, son ordre
    /// (1 ; 2 pour le deuxième débiteur), sa civilité et sa dénomination ou son patronyme. Rend l'identifiant de la ligne écrite.</summary>
    private static Task<int> EcrireDebiteurAsync(GesteEnCours geste, int idInscription, DossierDebiteur deb, short ordre, CancellationToken ct)
    {
        var pm = deb.Patronyme.Length == 0;
        return geste.InsererAsync("v2.DEBITEUR_END", "DBEND_ID_DBEND", new Dictionary<string, object?>
        {
            ["DBEND_ID_RPRTR"] = deb.IdEntreprise, ["DBEND_ID_INSCR"] = idInscription, ["DBEND_ID_ADRBS"] = deb.IdAdresse, ["DBEND_NUM_ORDRE"] = ordre,
            ["DBEND_CIVILITE"] = deb.Civilite.Length > 0 ? deb.Civilite : pm ? "PM" : null, ["DBEND_DATE_NAISS_FORCEE"] = false,
            ["DBEND_FORME_JURIDIQUE_UTI"] = Vide(deb.FormeJuridique), ["DBEND_DENOMINATION"] = pm ? Vide(deb.Denomination) : null,
            ["DBEND_PATRONYME"] = pm ? null : deb.Patronyme, ["DBEND_PRENOMS"] = pm ? null : Vide(deb.Prenom), ["DBEND_NUM_SIREN"] = Vide(deb.Siren),
        }, ct);
    }

    /// <summary>La commande d'état d'endettement du débiteur (PROC_CINS.cs:286-310) : la pseudo-variable DATE_CERTIFICAT (la date de l'inscription), puis
    /// COMMANDE_ETAT_ENDETTEMENT, en attente (état 1), origine ENTREPRISE, pour l'entreprise, l'adresse et la ligne DBEND du débiteur, et les types saisis.
    /// Le service des états de RIG v2 la reprend : la V3 ne l'appelle pas (services externes).</summary>
    private static async Task<int> EcrireCommandeEtatAsync(GesteEnCours geste, int idDebiteur, DossierDebiteur deb, int idInscription, int idDemande,
                                                           string numeroFacture, IReadOnlyCollection<string> types, bool kbis, bool certif, DateTime dateInscription,
                                                           CancellationToken ct)
    {
        await geste.InsererAsync("v2.PSEUDO_VARIABLE", "PSDVR_CPT", new Dictionary<string, object?>
        {
            ["PSDVR_ID_DEMANDE"] = idDemande, ["PSDVR_NOM_VARIABLE"] = "DATE_CERTIFICAT",
            ["PSDVR_VALEUR_VARIABLE"] = dateInscription.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        }, ct);
        return await geste.InsererAsync("v2.COMMANDE_ETAT_ENDETTEMENT", "CMDEND_ID_CMDEND", new Dictionary<string, object?>
        {
            ["CMDEND_ID_DMND"] = idDemande, ["CMDEND_ID_INEDT"] = idInscription, ["CMDEND_NUMERO_FACTURE"] = numeroFacture,
            ["CMDEND_TYPE_INS_CMND"] = string.Join(",", types), ["CMDEND_ETAT_TRAITEMENT"] = EtatEnAttenteCommande, ["CMDEND_KBIS"] = kbis,
            ["CMDEND_CERTIF_NON_FAILLITE"] = certif, ["CMDEND_ORIGINE"] = "ENTREPRISE", ["CMDEND_ID_ENTRP"] = deb.IdEntreprise,
            ["CMDEND_ID_ADRBS_DBEND"] = deb.IdAdresse, ["CMDEND_ID_DBEND"] = idDebiteur,
        }, ct);
    }

    /// <summary>Le courrier au poids de l'envoi d'un S ou d'un T (PROC_CINS.cs:984-1005) : deux feuilles (l'inscription et la facture) à 5 g chacune, et une
    /// enveloppe de 5, 7 ou 15 g selon le nombre de feuilles que les réglages du greffe admettent (INS_MAX_FEUILLES_ENVELOPPE_DL, _C5, lus à 0 quand ils
    /// manquent comme RIG v2, Parametrage.GetValeurParametrage). Le code 801 jusqu'à 20 g, 802 jusqu'à 50 g, 803, 804, 805 ; sa correspondance à la date
    /// (Article.GetArticleCourrierByPoids, Article.cs:350-362).</summary>
    private static async Task<string> CodeFraisAuPoidsAsync(GesteEnCours geste, DateTime date, CancellationToken ct, int feuilles = 2)
    {
        var maxDl = Entier(await FacturationV2.ReglageAsync(geste, "INS_MAX_FEUILLES_ENVELOPPE_DL", ct));
        var maxC5 = Entier(await FacturationV2.ReglageAsync(geste, "INS_MAX_FEUILLES_ENVELOPPE_C5", ct));
        var enveloppe = feuilles <= maxDl ? 5 : feuilles <= maxC5 ? 7 : 15;
        var poids = 5 * feuilles + enveloppe;
        var code = poids <= 20 ? "801" : poids <= 50 ? "802" : poids <= 100 ? "803" : poids <= 250 ? "804" : "805";
        return await FacturationV2.CorrespondanceAsync(geste, code, date, ct) ?? code;
    }

    // ------------------------------------------------------------ LA SAISIE EN MASSE (lot 28 du plan-0b5d53ce, 04/12/2026)

    /// <summary>Le code de la demande MÈRE d'une saisie en masse (RIG v2 : « demande mère CINSM », PROC_CINSM, RIG_DEV).</summary>
    internal const string CodeMere = "CINSM";

    /// <summary>Vrai : la ligne est celle d'un LOT (<see cref="GesteEcran.Lot"/>) : une saisie en masse, dont la demande est fille de la mère.</summary>
    private static bool EnLot(GesteEnCours geste) => geste.Demande.Lot is { Length: > 0 };

    /// <summary>
    /// La demande MÈRE du lot (RIG v2 : la demande du formulaire, PROC_CINSM.cs:382-438). Créée par la PREMIÈRE ligne écrite du lot ; les suivantes la
    /// retrouvent au journal, dont la trace porte l'identifiant du lot (comme le lot 8, EcrivainDepotsPcEnMasse). Elle n'a ni inscription ni facture :
    /// ses demandes filles sont les inscriptions, et sa facture unique est écrite à la fin du lot (<see cref="FactureDuLotAsync"/>). Rend la mère, un
    /// refus éventuel, et la trace de sa création (vide quand elle existe déjà).
    /// </summary>
    private static async Task<(CreationV2.DemandeCreee? Mere, string? Refus, TraceGeste[] Traces)> MereDuLotAsync(GesteEnCours geste, string typeCode,
        bool fraisPostaux, DateTime dateInscription, CancellationToken ct)
    {
        var identifiant = geste.Demande.Lot!;
        string? existante = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) JSON_VALUE(Apres, '$.idDemandeLot') AS IdDemande FROM soc.Journal
            WHERE Ecran = @ecran AND Famille = 'demande' AND Verbe = 'a cree' AND JSON_VALUE(Apres, '$.identifiantLot') = @lot ORDER BY Id
            """, ct, new SqlParameter("@ecran", NomEcran), new SqlParameter("@lot", identifiant)))
            if (await r.ReadAsync(ct)) existante = FormeLigne.Texte(r, "IdDemande");
        if (existante is not null && int.TryParse(existante, NumberStyles.None, CultureInfo.InvariantCulture, out var idExistante))
        {
            await using var l = await geste.LireAsync("SELECT DMND_NUM_DEMANDE, DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@id", idExistante));
            if (await l.ReadAsync(ct) && !l.IsDBNull(1))
                return (new CreationV2.DemandeCreee(idExistante, FormeLigne.Texte(l, "DMND_NUM_DEMANDE").Trim(), l.GetInt32(1)), null, []);
            return (null, "La demande de lot de cette saisie en masse n'existe plus dans la base du greffe : rien n'est enregistré.", []);
        }
        var (creee, refus) = await CreationV2.CreerDemandeAsync(geste, CodeMere, "V", ct);
        if (creee is null) return (null, refus, []);
        var trace = new TraceGeste("demande", "la demande mère de la saisie en masse", creee.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { IdentifiantLot = identifiant, IdDemandeLot = creee.Id, Demande = creee.Numero, TypeInscription = typeCode, FraisPostaux = fraisPostaux,
                  DateInscription = dateInscription.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        return (creee, null, [trace]);
    }

    /// <summary>Le code des frais postaux du LOT (PROC_CINSM.cs:636-651) : au poids pour un S ou un T, sur <paramref name="feuilles"/> feuilles ; 801
    /// pour un C ou un L ; 802 pour les autres types.</summary>
    private static async Task<string> CodeFraisLotAsync(GesteEnCours geste, string typeCode, int feuilles, DateTime date, CancellationToken ct)
        => typeCode is "S" or "T" ? await CodeFraisAuPoidsAsync(geste, date, ct, feuilles) : typeCode is "C" or "L" ? "801" : "802";

    /// <summary>
    /// La facture UNIQUE d'une saisie en masse (RIG v2, PROC_CINSM : la facture de la demande MÈRE, avec les articles de toutes ses inscriptions et les
    /// frais postaux du lot, PROC_CINSM.cs:509-513, :609-651, :661-681). Jouée par le socle au DERNIER paquet, une fois toutes les lignes écrites
    /// (<see cref="IEcrivainFactureDeLot"/>). Les frais du lot : un seul envoi, sur (inscriptions + 1) feuilles, au code du type de la PREMIÈRE
    /// inscription écrite (son drapeau « frais postaux » aussi). Puis la facture de la mère, qui prend tous ses articles non facturés.
    /// </summary>
    public async Task<IssueGeste> FactureDuLotAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!EnLot(geste)) return IssueGeste.Refuser("La facture unique d'une saisie en masse se fait par lot : rien n'est écrit.");
        string? idTexte = null, typeCode = null, fraisTexte = null, dateTexte = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) JSON_VALUE(Apres, '$.idDemandeLot') AS IdDemande, JSON_VALUE(Apres, '$.typeInscription') AS TypeInscription,
                   JSON_VALUE(Apres, '$.fraisPostaux') AS FraisPostaux, JSON_VALUE(Apres, '$.dateInscription') AS DateInscription
            FROM soc.Journal WHERE Ecran = @ecran AND Famille = 'demande' AND Verbe = 'a cree' AND JSON_VALUE(Apres, '$.identifiantLot') = @lot
            ORDER BY Id
            """, ct, new SqlParameter("@ecran", Ecran), new SqlParameter("@lot", geste.Demande.Lot!)))
            if (await r.ReadAsync(ct))
                (idTexte, typeCode, fraisTexte, dateTexte) = (FormeLigne.Texte(r, "IdDemande"), FormeLigne.Texte(r, "TypeInscription"),
                                                              FormeLigne.Texte(r, "FraisPostaux"), FormeLigne.Texte(r, "DateInscription"));
        if (!int.TryParse(idTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var idMere))
            return IssueGeste.Refuser("Aucune inscription de ce lot n'est écrite : il n'y a pas de facture à faire.");
        string numero;
        int idAffaire, filles;
        await using (var r = await geste.LireAsync("""
            SELECT d.DMND_NUM_DEMANDE, d.DMND_ID_AFFRE, (SELECT COUNT(*) FROM v2.DEMANDE AS f WHERE f.DMND_ID_DMND_MERE = d.DMND_ID_DMND) AS Filles
            FROM v2.DEMANDE AS d WHERE d.DMND_ID_DMND = @mere
            """, ct, new SqlParameter("@mere", idMere)))
        {
            if (!await r.ReadAsync(ct) || r.IsDBNull(1))
                return IssueGeste.Refuser($"La demande de lot {idMere} n'a pas d'affaire : rien n'est facturé.");
            numero = FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim();
            idAffaire = r.GetInt32(1);
            filles = r.GetInt32(2);
        }
        var date = DateTime.TryParse(dateTexte, CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue) ? lue : geste.Maintenant.Date;
        var frais = fraisTexte == "true" ? await CodeFraisLotAsync(geste, typeCode ?? "", filles + 1, date, ct) : null;
        if (frais is not null)
        {
            var (preparation, refus) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus,
                [new FacturationV2.ArticleDemande(frais, 1, "Envoi des documents")], date, false, ct, sansSaisis: true);
            if (preparation is null) return refus!;
            await FacturationV2.EcrireArticlesAsync(geste, preparation, new FacturationV2.DemandeAFacturer(idMere, numero, idAffaire), ct);
        }
        var (facture, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, numero, ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);
        // Les commandes d'état du lot (écrites sans numéro de facture, la facture n'existant pas encore) reçoivent ce numéro.
        await geste.EcrireAsync("""
            UPDATE v2.COMMANDE_ETAT_ENDETTEMENT SET CMDEND_NUMERO_FACTURE = @f
            WHERE CMDEND_ID_DMND IN (SELECT DMND_ID_DMND FROM v2.DEMANDE WHERE DMND_ID_DMND_MERE = @mere) AND NULLIF(CMDEND_NUMERO_FACTURE, '') IS NULL
            """, ct, new SqlParameter("@f", facture.Numero), new SqlParameter("@mere", idMere));
        var message = $"facture unique du lot n° {facture.Numero} : {filles} inscription(s) sur la demande de lot {numero}" +
                      (frais is null ? "" : $", frais postaux du lot ({frais}, une seule fois)") + ".";
        return new IssueGeste.Fait(message,
            [new TraceGeste("facture", $"la facture unique de la demande de lot {numero}", facture.Numero, "a cree", null,
                            new { Demande = numero, Inscriptions = filles, Frais = frais })],
            [idMere.ToString(CultureInfo.InvariantCulture)]);
    }

    /// <summary>
    /// Le warrant saisi, lu et contrôlé comme RIG v2 le contrôle (OPE_WARRANT.cs) : un locataire avec avis est refusé, son propriétaire avisé (un acteur
    /// de l'inscription, table ACTEUR_INSCRIPTION) n'étant pas repris ; le propriétaire avisé et les dates d'envoi du LRAR et d'opposition ne se saisissent
    /// que pour un locataire avec avis ; l'inscription initiale ne se saisit que pour un transfert. Chaque refus va sur son champ, dans
    /// <paramref name="erreurs"/> ; rend le warrant à écrire.
    /// </summary>
    private static WarrantSaisi LireWarrant(GesteEnCours geste, List<ChampEnErreur> erreurs)
    {
        string S(string champ) => CreationV2.Saisi(geste, Warrant, champ);
        DateTime? Date(string champ)
        {
            var texte = S(champ);
            if (texte.Length == 0) return null;
            if (CreationV2.Date(texte) is { } d) return d;
            erreurs.Add(IssueGeste.Champ(Warrant, champ, $"« {champ} » : date illisible ({texte})."));
            return null;
        }
        var texteQualite = S(ChampQualite);
        string? qualite = null;
        if (texteQualite.Length > 0)
        {
            if (QualitesWarrant.TryGetValue(texteQualite, out var code)) qualite = code;
            else erreurs.Add(IssueGeste.Champ(Warrant, ChampQualite, $"« {texteQualite} » n'est pas une qualité du débiteur d'un warrant."));
        }
        var avise = Coche(S(ChampAvise));
        var lrar = Date(ChampLrar);
        var opposition = Date(ChampOpposition);
        var transfert = Coche(S(ChampTransfert));
        var dateInitiale = Date(ChampDateInitiale);
        var texteDateInitiale = S(ChampDateInitiale);
        var numInitial = S(ChampNumInitial);
        var lieuInitial = S(ChampLieuInitial);

        if (qualite == QualiteAvecAvis)
            erreurs.Add(IssueGeste.Champ(Warrant, ChampQualite, "« Locataire avec avis au propriétaire » exige le propriétaire avisé, acteur de l'inscription " +
                "(table ACTEUR_INSCRIPTION), que la V3 ne saisit pas encore : inscrivez ce warrant dans RIG v2, ou choisissez une autre qualité."));
        else
        {
            if (avise) erreurs.Add(IssueGeste.Champ(Warrant, ChampAvise, $"« {ChampAvise} » ne se saisit que pour un locataire avec avis au propriétaire."));
            if (lrar is not null) erreurs.Add(IssueGeste.Champ(Warrant, ChampLrar, $"« {ChampLrar} » ne se saisit que pour un locataire avec avis au propriétaire."));
            if (opposition is not null)
                erreurs.Add(IssueGeste.Champ(Warrant, ChampOpposition, $"« {ChampOpposition} » ne se saisit que pour un locataire avec avis au propriétaire."));
        }
        if (!transfert)
            foreach (var (champ, valeur) in new[] { (ChampNumInitial, numInitial), (ChampDateInitiale, texteDateInitiale), (ChampLieuInitial, lieuInitial) })
                if (valeur.Length > 0)
                    erreurs.Add(IssueGeste.Champ(Warrant, champ, $"« {champ} » ne se saisit que pour un transfert d'un warrant pris ailleurs (« {ChampTransfert} »)."));
        if (numInitial.Length > 32) erreurs.Add(IssueGeste.Champ(Warrant, ChampNumInitial, $"« {ChampNumInitial} » : 32 caractères au plus (WARRAN_NUM_INITIAL)."));
        if (lieuInitial.Length > 128) erreurs.Add(IssueGeste.Champ(Warrant, ChampLieuInitial, $"« {ChampLieuInitial} » : 128 caractères au plus (WARRAN_LIEU_INITIAL)."));

        return new WarrantSaisi(qualite, Coche(S(ChampDispense)), avise, lrar, opposition, Coche(S(ChampGarde)), Coche(S(ChampAliener)),
                                Coche(S(ChampOrdre)), transfert, Vide(numInitial), dateInitiale, Vide(lieuInitial));
    }

    /// <summary>
    /// La ligne WARRANT de l'inscription (RIG v2 : WARRAN_ID_INSCR, Inscription.cs:1876-1881) : écrite à la validation d'un type de warrant, avec ses champs.
    /// Une case non cochée s'écrit à faux, comme RIG v2 la garde à son défaut.
    /// </summary>
    private static async Task EcrireWarrantAsync(GesteEnCours geste, int idInscription, WarrantSaisi w, CancellationToken ct)
    {
        await geste.InsererAsync("v2.WARRANT", "WARRAN_ID_WARRAN", new Dictionary<string, object?>
        {
            ["WARRAN_ID_INSCR"] = idInscription, ["WARRAN_IS_AVIS"] = w.Avise, ["WARRAN_DISPENSE_A_ESCOMPTE"] = w.Dispense,
            ["WARRAN_QUALITE_DEBITEUR"] = w.Qualite, ["WARRAN_DATE_ENVOI_LRAR"] = w.Lrar, ["WARRAN_DATE_OPPOSITION"] = w.Opposition,
            ["WARRAN_IS_TRANSFERT"] = w.Transfert, ["WARRAN_NUM_INITIAL"] = w.NumInitial, ["WARRAN_DATE_INITIAL"] = w.DateInitiale,
            ["WARRAN_LIEU_INITIAL"] = w.LieuInitial, ["WARRAN_NUM_ORDRE_ATTRIB"] = w.Ordre, ["WARRAN_ACCEPTATION_GARDE"] = w.Garde,
            ["WARRAN_INTERDICTION_ALIENER"] = w.Aliener,
        }, ct);
    }

    /// <summary>Le NON-INSCRIT (débiteur hors RCS) qui porte le numéro <paramref name="numero"/> : son entreprise est DBEND_ID_RPRTR (RIG v2 pose
    /// NINSC_ID_RPRTR, OPEG_DEBITEUR._ChargerNonInscrit, OPEG_DEBITEUR.cs:594-601), ses colonnes sont celles du dossier ; null si aucun. Le numéro
    /// du non-inscrit n'est pas un numéro de gestion : il sert à la trace du débiteur.</summary>
    private static async Task<DossierDebiteur?> NonInscritAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) e.Id, n.NINSC_NUM_NON_INSCRIT AS NumeroGestion, e.Civilite, e.Denomination, e.Patronyme, e.Prenom, e.FormeJuridique, e.Siren, e.IdAdresse
            FROM v2.NON_INSCRIT AS n JOIN rec.Entreprise AS e ON e.Id = n.NINSC_ID_RPRTR
            WHERE n.NINSC_NUM_NON_INSCRIT = @v ORDER BY n.NINSC_ID_NINSC
            """, ct, new SqlParameter("@v", numero));
        if (!await r.ReadAsync(ct)) return null;
        return new DossierDebiteur(r.GetInt32(0), FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Denomination"),
            FormeLigne.Texte(r, "Patronyme"), FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "FormeJuridique"), FormeLigne.Texte(r, "Siren"),
            r["IdAdresse"] is int a ? a : null);
    }

    /// <summary>Le dossier RCS (et son entreprise) qui répond à <paramref name="condition"/> : le dernier par identifiant.</summary>
    private static async Task<DossierDebiteur?> DossierAsync(GesteEnCours geste, string condition, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) e.Id, d.NumeroGestion, e.Civilite, e.Denomination, e.Patronyme, e.Prenom, e.FormeJuridique, ISNULL(e.Siren, d.Siren) AS Siren, e.IdAdresse,
                   d.Id AS IdDossier
            FROM rec.DossierRcs AS d JOIN rec.Entreprise AS e ON e.Id = d.IdEntreprise
            WHERE {condition}
            ORDER BY d.Id DESC
            """, ct, new SqlParameter("@v", valeur));
        if (!await r.ReadAsync(ct)) return null;
        return new DossierDebiteur(r.GetInt32(0), FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Denomination"),
            FormeLigne.Texte(r, "Patronyme"), FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "FormeJuridique"), FormeLigne.Texte(r, "Siren"),
            r["IdAdresse"] is int a ? a : null, r["IdDossier"] is int dossier ? dossier : null);
    }

    /// <summary>L'inscription à renouveler, lue comme la grille de RIG v2 la filtre (GetInscriptionsDuTresorARenouveler, Inscription.cs:1365-1386).</summary>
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
            SELECT TOP (1) Id, TypeInscription, DateInscription, DatePeremption, Renouvelable, NumeroRegistre FROM rec.Inscription
            WHERE NumeroInscription = @n ORDER BY Id DESC
            """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) return null;
            id = r.GetInt32(0);
            type = FormeLigne.Texte(r, "TypeInscription");
            date = r["DateInscription"] is DateTime d ? d : default;
            peremption = r["DatePeremption"] is DateTime p ? p : null;
            renouvelable = r["Renouvelable"] is true;
            registre = FormeLigne.Texte(r, "NumeroRegistre");
        }
        bool radiee;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.RADIATION_TOTALE WHERE RDTTL_ID_INSCR = @id", ct, new SqlParameter("@id", id)))
            radiee = await r.ReadAsync(ct) && Convert.ToInt32(r[0], CultureInfo.InvariantCulture) > 0;
        var debiteurs = new List<int>();
        await using (var r = await geste.LireAsync("SELECT DBEND_ID_RPRTR FROM v2.DEBITEUR_END WHERE DBEND_ID_INSCR = @id AND DBEND_ID_RPRTR IS NOT NULL", ct,
                         new SqlParameter("@id", id)))
            while (await r.ReadAsync(ct)) debiteurs.Add(Convert.ToInt32(r[0], CultureInfo.InvariantCulture));
        return new Renouvelee(id, numero, type, date, peremption, renouvelable, radiee, registre.Length > 0 ? registre : null, [.. debiteurs]);
    }

    /// <summary>Une mention du renouvellement (RenouvelerInscription, Inscription.cs:1394-1409) : son type, son texte, la date de travail, un numéro
    /// de registre « EAR » de son année (Inscription.Sauve, :1838-1843), sans formalité ; « ne pas éditer dans le certificat » coché comme les
    /// quatre renouvellements CINS de RIG_DEV (REN1 ET REN2 à 1, lus le 03/12/2026 ; le code pose REN2 à faux, :1405).</summary>
    private static async Task<string?> MentionRenouvellementAsync(GesteEnCours geste, int idInscription, string typeMention, string texte,
        DateTime date, CancellationToken ct)
    {
        var (registre, refus) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, date.Year, ct);
        if (registre is null) return refus;
        await geste.InsererAsync("v2.MENTION_MARGINALE", "MNMRG_ID_MNMRG", new Dictionary<string, object?>
        {
            ["MNMRG_ID_INSCR"] = idInscription, ["MNMRG_DATE"] = date, ["MNMRG_TYPE_MMA"] = typeMention, ["MNMRG_TEXTE_MENTION"] = texte,
            ["MNMRG_NUM_REGISTRE"] = registre, ["MNMRG_ETAT_EDIT_C"] = true,
        }, ct);
        return null;
    }

    /// <summary>Le type et ses articles (TYPE_INSCRIPTION) ; « TODO » ou vide : pas d'article.</summary>
    private static async Task<TypeLu?> TypeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_ARTICLE_INS_SANS_PALIER, R_TYPEINSCRI_ARTICLE_INS_PALIER1, R_TYPEINSCRI_ARTICLE_INS_PALIER2,
                   R_TYPEINSCRI_ARTICLE_INS_PALIER3, R_TYPEINSCRI_ARTICLE_INS_PALIER4
            FROM v2.TYPE_INSCRIPTION WHERE R_TYPEINSCRI_VALEUR = @t
            """, ct, new SqlParameter("@t", code));
        if (!await r.ReadAsync(ct)) return null;
        string? Article(string colonne) => FormeLigne.Texte(r, colonne) is { Length: > 0 } a && a != "TODO" ? a : null;
        return new TypeLu(code, FormeLigne.Texte(r, "R_TYPEINSCRI_LIBELLE_ECRAN"), Article("R_TYPEINSCRI_ARTICLE_INS_SANS_PALIER"),
            [Article("R_TYPEINSCRI_ARTICLE_INS_PALIER1"), Article("R_TYPEINSCRI_ARTICLE_INS_PALIER2"), Article("R_TYPEINSCRI_ARTICLE_INS_PALIER3"),
             Article("R_TYPEINSCRI_ARTICLE_INS_PALIER4")]);
    }

    /// <summary>Inscription.GetCodeArticlePalier (Inscription.cs:2219-2233) : le palier du montant en euros ; l'hypothèque maritime a ses bornes.</summary>
    private static string? Palier(TypeLu t, decimal montant) => t.Code == "Q"
        ? montant <= 100000 ? t.Paliers[0] : montant <= 10000000 ? t.Paliers[1] : t.Paliers[2]
        : montant < 7800 ? t.Paliers[0] : montant < 20800 ? t.Paliers[1] : montant < 41600 ? t.Paliers[2] : t.Paliers[3];

    /// <summary>
    /// Le paramètre <paramref name="nom"/> du type <paramref name="type"/> (Inscription.parametre.cs:1564-1590) : la ligne du type activée au plus
    /// tard à <paramref name="date"/>, sinon celle du défaut (type vide) ; sans aucune ligne pour ce paramètre (table absente ou coupée, comme sur la
    /// copie de dev), sa colonne d'origine dans TYPE_INSCRIPTION (GetOldParamName). Null : aucun.
    /// </summary>
    private static async Task<string?> ParametreAsync(GesteEnCours geste, string type, string nom, DateTime date, CancellationToken ct)
    {
        if (await DemandeClotureeV2.TableAsync(geste, "v2.INSCRIPTION_PARAMETRE", ct))
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) INEDTP_PARAM_VALEUR FROM v2.INSCRIPTION_PARAMETRE
                WHERE INEDTP_PARAM_NOM = @n AND (INEDTP_TYPE_INSCRIPTION = @t OR INEDTP_TYPE_INSCRIPTION IS NULL) AND INEDTP_PARAM_DATE_ACTIVATION <= @d
                ORDER BY CASE WHEN INEDTP_TYPE_INSCRIPTION IS NULL THEN 1 ELSE 0 END, INEDTP_PARAM_DATE_ACTIVATION DESC
                """, ct, new SqlParameter("@n", nom), new SqlParameter("@t", type), new SqlParameter("@d", date));
            if (await r.ReadAsync(ct)) return r.IsDBNull(0) ? null : r.GetString(0).Trim();
        }
        if (!ColonnesOrigine.TryGetValue(nom, out var colonne) || !await DemandeClotureeV2.ColonneAsync(geste, "v2.TYPE_INSCRIPTION", colonne, ct)) return null;
        await using var o = await geste.LireAsync($"SELECT {colonne} FROM v2.TYPE_INSCRIPTION WHERE R_TYPEINSCRI_VALEUR = @t", ct, new SqlParameter("@t", type));
        if (!await o.ReadAsync(ct) || o.IsDBNull(0)) return null;
        return o.GetValue(0) switch { bool b => b ? "1" : "0", var v => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() };
    }

    private static int Entier(string? valeur) => int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static string? Vide(string valeur) => valeur.Length > 0 ? valeur : null;
}

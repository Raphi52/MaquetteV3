namespace RigV3Desktop.Pont.EcransGeneres;

// LES SURVEILLANCES ET LE CASIER JUDICIAIRE (lot 14 du plan-0b5d53ce, 04/12/2026, conv-2360) : trois ecrans que la V3 n'avait pas,
// releves au terrain (docs/reconstruction/operations-terrain.md, « Les codes sans ecran V3 »). Chaque descripteur reprend sa source
// RIG v2, aucune n'a de fiche proc_<code>.md :
//   - PROC_CJRECT, « Correction du Casier Judiciaire » : un processus VB6 (PROCESSUS_ET_FONCTIONALITE, PROCF_TYPE PROCVB6), decrit
//     dans la base par son modele (MODELE_PROCESSUS 1000 de RIG_DEV : etapes E_CJN, XCASIERJUD, XCASIERFIN ; leurs operations et
//     ULT, ADAPTATEUR_ULT, lus le 04/12/2026) et ses ULT VB6 (Source\VB6\Bin Ult\ULT_EHEURTIER\ULT_EHEURTIER_SURV, ULT_CPETIOT,
//     ULT_CMEUNIER\ULT_CMEUNIER_CJN). Ecrivain : Serveur/Socle/EcransGeneres/EcrivainCorrectionCasier.cs ;
//   - PROC_SURV, « Console des surveillances » : RIG\DLL\Processus\SURVEILLANCES\PROC_SURV (FORM_SURV, OPE_SURVEILLANCES,
//     SurveillancesDataGridView). Lecteur et ecrivain : LecteurConsoleSurveillances.cs, EcrivainConsoleSurveillances.cs ;
//   - PROC_RNSURVDEMAT, « Retour de notification surveillances demat » : PROC_RETOURLRAR lance avec DEMAT_SURVEILLANCES=1
//     (PROCF_EXE_ARGUMENT de RIG_DEV ; PROC_RETOURLRAR.cs:94-133, ETP_RETOURLRAR_DEMAT_SURVEILLANCES et ETP_RETOURLRAR_SURVEILLANCES).
//     Lecteur et ecrivain : LecteurRetourNotificationDemat.cs, EcrivainRetourNotificationDemat.cs.
// Les lignes sont une demonstration ANONYME (noms fictifs). Rang 1 = la teinte du registre (le RCS), 5 celle des suivis.
public sealed class DomaineSurveillances : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // PROC_CJRECT : SAISIE, pas Fiche. RIG v2 la joue comme un processus : l'entree choisit le casier par son numero (E_CJN :
        // E_CJN_NUM, AAAACJnnnnn, ou l'Id que la recherche rend ; ULT_E_CJN_ENT.cls charge le sommaire), puis la correction
        // (XCASIERJUD, ses 36 ULT) et les options de courriers (XCASIERFIN) ; Valider ecrit le casier (ULT 4ECS, ecrasement simple)
        // et valide la demande CJRECT (DMND_ID_AUTRE = le casier). La premiere etape est le casier vise : par lot, une ligne par casier,
        // le reste saisi une fois (un « État du casier » commun pour renvoyer un lot au CJN). « Vérifier » en quittant l'etape 1
        // pose les valeurs du casier dans les champs restes vides (ResultatGeste.Propositions). Seule l'etape du casier est exigee a l'ecran :
        // RIG v2 n'en rend aucune obligatoire (ADPET_OBLIGATOIRE 0 des trois etapes) et ses champs exiges (ADPUL_OBLIGATOIRE 1 : sexe,
        // patronyme, prenoms, registre, etat) arrivent remplis du casier charge ; l'ecrivain les controle sur la valeur retenue (saisie, ou
        // celle du casier), en rouge -- un lot ne saisit ainsi que ce qui change. Le registre reste exige a l'ecran (un casier sans registre,
        // 68 725 dans RIG_DEV, se complete : PROC_CJRECT.gestes bloc 7).
        new DescripteurEcran
        {
            Code = "PROC_CJRECT", Titre = "Correction du casier judiciaire", Sujet = "casiers judiciaires",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un casier par son numéro (2026CJ02687), un patronyme…",
            Criteres = ["Numéro de casier", "Patronyme"],
            Valider = "Valider", // le bouton VALIDER du moteur VB6 (MDETP_SI_VALIDER), la demande CJRECT passe « V » (RIG_DEV : 8 892 demandes V).
            Rang = 1,
            Etats = EtatsEcran.Trois("À corriger", "En cours", "Corrigé"),
            // Par lot, chaque ligne porte son casier ET son registre (exige : un casier sans registre se complete) ; le reste se saisit
            // une fois, vide il garde la valeur de chaque casier.
            ChampsParLigne = ["Casier › Numéro de casier", "Casier judiciaire › Registre"],
            // Le registre du casier (CSRJD_CODE_MOTIF) : la liste de l'ULT « Registre » (ADPUL_REQUETE_SQL : IRC « Inscrit au RCS »,
            // IRAC « Agent Commercial »), et le casier sans registre (68 725 dans RIG_DEV), que la correction oblige a renseigner.
            Groupes = ["Inscrit au RCS", "Agent Commercial", "Registre à saisir"],
            Marches =
            [
                Marche("Casier", "Le casier se désigne par son numéro (AAAACJnnnnn) ; un numéro de cinq chiffres au plus prend l'année en cours (12 donne 2026CJ00012), comme RIG v2. Quitter l'étape pose les valeurs du casier dans les champs restés vides ; le motif du rejet du casier national est dans la ligne de la liste.", true,
                    Champ.Requis("Numéro de casier")),
                Marche("Identité", "Sexe, patronyme et prénoms de l'état civil sont obligatoires ; vides, ceux du casier sont gardés. Contrôlés à votre place, en rouge, comme le casier national les rejette : un nom ou des prénoms qui ne sont pas alphabétiques.", false,
                    Champ.Liste("Sexe", "Masculin", "Féminin"), "Patronyme", "Prénoms de l'état civil", "Nom d'usage"),
                Marche("Naissance", "La naissance est obligatoire pour le casier : la date (ou, née à l'étranger sans date, la date non contrôlée), le lieu, le pays (code, FRA pour la France) et, en France, le département. L'arrondissement se saisit pour Paris, Lyon et Marseille (1 à 20). Le code INSEE du lieu se calcule à la validation ; un lieu français introuvable dans les communes est en rouge, le casier le rejetterait.", false,
                    Champ.Date("Date de naissance"), Champ.Case("Date non contrôlée"), "Date de naissance non contrôlée", "Lieu de naissance",
                    "Arrondissement de naissance", "Département de naissance", "Pays de naissance"),
                Marche("Filiation", "Les noms et prénoms des parents, alphabétiques.", false,
                    "Nom du père", "Prénoms du père", "Nom de la mère", "Prénoms de la mère"),
                Marche("Casier judiciaire", "Le registre et l'état du casier sont obligatoires ; vides, ceux du casier sont gardés. Par lot, un état commun renvoie tout le lot (« à envoyer CJN »). Un casier « à envoyer CJN » né dans une commune que le casier national traite par courrier passe « à envoyer par la poste », comme RIG v2.", false,
                    Champ.Liste("Registre", "Inscrit au RCS", "Agent Commercial").Requis(),
                    Champ.Liste("État du casier", "à envoyer par la poste", "à envoyer CJN", "rejet casier (à corriger)", "à communiquer juge",
                        "consulter parquet", "régularisation en cours", "modification en cours", "radiation en cours", "pas de casier",
                        "terminer, à archiver")),
                Marche("Courriers", "La demande d'acte de naissance à la mairie n'est pas encore reprise : sa case cochée est refusée en rouge (sans la table des mairies, demandée par le ticket 215, RIG v2 n'a pas de destinataire).", false,
                    Champ.Case("Demande d'acte de naissance à la mairie")),
            ],
            Lignes =
            [
                Ligne("DUPONT Alice Marie", "Casier 2026CJ00101 · rejet du 02/03/2026 : nom patronymique alphabétique", "Inscrit au RCS", "AFaire"),
                Ligne("MARTIN Paul", "Casier 2026CJ00102 · rejet du 03/03/2026 : code insee naissance inconnu", "Inscrit au RCS", "AFaire"),
                Ligne("BERNARD Lucie", "Casier 2026CJ00103 · rejet du 04/03/2026 : format date de naissance", "Agent Commercial", "EnCours", 0, 1),
                Ligne("PETIT Jean Louis", "Casier 2026CJ00104 · corrigé le 05/03/2026 · à envoyer CJN", "Inscrit au RCS", "Validee", 0, 1, 2, 4),
                Ligne("ROBERT Claire", "Casier 2026CJ00105 · rejet du 06/03/2026 : sexe obligatoire", "Registre à saisir", "AFaire"),
                Ligne("RICHARD Marc", "Casier 2026CJ00106 · corrigé le 09/03/2026 · à envoyer par la poste", "Agent Commercial", "Validee", 0, 1, 2, 3, 4),
                Ligne("DURAND Sophie", "Casier 2026CJ00107 · rejet du 10/03/2026 : code pays inconnu", "Inscrit au RCS", "EnCours", 0),
            ],
        },

        // PROC_SURV : FILE. Une ligne par surveillance (nature de diligence) visible dans la console, rangee dans son groupe
        // (NATURE_DILIGENCE_GROUPE, ordre NDILGRP_NUM_ORDRE ; OPE_SURVEILLANCES.cs:68-77), avec les indicateurs du lot de nuit
        // (NATURE_DILIGENCE_INDICATEURS ; _AddSurveillance, :154-228). Les actions de la ligne de RIG v2 ouvrent la relance (RSURV),
        // l'injonction (ISURV) ou la radiation d'office (MOFSURV) des surveillances cochees (SurveillancesDataGridView.cs:347-361) ;
        // la V3 les JOUE sur les lignes cochees, par l'ecrivain de l'ecran qui porte cette surveillance (EcrivainConsoleSurveillances.cs).
        new DescripteurEcran
        {
            Code = "PROC_SURV", Titre = "Console des surveillances", Sujet = "surveillances du greffe",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une surveillance, un type (SDCA, SDBE…)…",
            Criteres = ["Type", "Libellé", "Nb dossiers à relancer", "Date dernière relance", "Nb dossiers à enjoindre", "Date dernière injonction",
                        "Nb dossiers à radier", "Date dernière radiation"], // les colonnes de SurveillancesDataGridView.cs:60-250, au mot pres
            Valider = "Relances", // le bouton de la ligne colButtonRelance (SurveillancesDataGridView.cs:206) et « &Relance » du groupe
            Gestes = ["Relances", "Injonctions", "Radiations d'office"], // colButtonRelance, colButtonInjonction, colButtonRof (:206-224)
            // Les saisies de l'injonction ISURV (l'etape « Cabinet et decision » d'Injonctions comptes annuels et bénéficiaires,
            // InjonctionsIsurv.cs), au mot pres : « Injonctions » les passe a l'ecrivain de chaque surveillance cochee ; les relances
            // n'en lisent aucune (la recherche de leur ecran, criteres par defaut).
            Parametres = [Champ.Date("Date du cabinet"), "Cabinet", "Heure d'appel", "Type de classement", "Juge", "Greffier", Champ.Date("Date prévue"), Champ.Date("Date limite pour déposer"),
                          "Type du cabinet à créer",
                          // Le bouton LETTRE_ENVOI des radiations d'office ; vide : le reglage du groupe (LettreProcureurParDefaut).
                          Champ.Liste("Lettre au procureur", "Oui", "Non"),
                          Champ.Liste("Radier aussi les dossiers à vérifier", "Oui", "Non")],
            // Une surveillance sans dossier a traiter (« A jour ») n'a rien a relancer ni a enjoindre ; les deux autres etats, si. Une
            // surveillance sans indicateur, ou a plusieurs (« < Erreur > » de RIG v2), est « En erreur », toujours cochable comme dans RIG v2
            // (LecteurConsoleSurveillances.EtatEnErreur, lot 43).
            Rang = 5,
            Etats = [.. EtatsEcran.Trois("À traiter", "En cours", "À jour"), new EtatEcran("Rejetee", "En erreur", "rejetee")],
            // Les boutons d'une ligne aux indicateurs en erreur restent actifs dans RIG v2 (OPE_SURVEILLANCES._SetIndicateursError, :93-106,
            // ne verrouille rien) : les trois gestes valent aussi pour « En erreur ».
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Relances"] = ["AFaire", "EnCours", "Rejetee"], ["Injonctions"] = ["AFaire", "EnCours", "Rejetee"],
                ["Radiations d'office"] = ["AFaire", "EnCours", "Rejetee"],
            },
            Groupes = ["Surveillances Président", "Surveillances Juge Commis", "Surveillances Greffe"], // NDILGRP_LIBELLE de RIG_DEV
            Sections =
            [
                Marche("Indicateurs", "Les nombres de dossiers et les dates viennent du calcul de nuit des surveillances (sa date est dans la ligne). Une date de dernière relance ou d'injonction plus vieille que le délai de son groupe est signalée « délai dépassé ». « NC » : la surveillance n'a pas de relance ou de radiation.", true,
                    "Type", "Libellé", Champ.Nombre("Nb dossiers à relancer"), Champ.Date("Date dernière relance"), Champ.Nombre("Nb dossiers à enjoindre"),
                    Champ.Date("Date dernière injonction"), Champ.Nombre("Nb dossiers à radier"), Champ.Date("Date dernière radiation")),
                Marche("Relances", "« Relances » relance d'un coup les dossiers à relancer des surveillances cochées, ceux que RIG v2 coche d'office (pour choisir dossier par dossier : « Relances des surveillances ») : SDCA et SDBE avec la recherche de leur écran (Relances comptes annuels, Relances bénéficiaires), les autres avec la recherche de RIG v2 (la requête de la surveillance dans la base du greffe), un lot par groupe : courriers, demandes, liste des dossiers relancés, contrôle des 1 500 relances. Une surveillance sans relance (« NC »), dont les dossiers viennent d'Infogreffe ou dont la relance part en recommandé (pas encore repris) est refusée en rouge : décochez-la.", false,
                    "Surveillances cochées"),
                Marche("Injonctions", "« Injonctions » enjoint d'un coup les dossiers à enjoindre des surveillances cochées du président et du juge commis (Injonctions comptes annuels, Injonctions bénéficiaires) : ordonnance, facture et éditions de leur écran. Une surveillance du greffe (relance et radiation) n'a pas d'injonction : refusée en rouge.", false,
                    "Surveillances cochées"),
                Marche("Radiations d'office", "« Radiations d'office » radie d'un coup, ou porte la mention d'office sur, les dossiers des surveillances cochées du greffe que RIG v2 coche d'office : formalité, relance de radiation et éditions, un lot par groupe. Un dossier à vérifier (dissolution, cessation, destinataire injoignable, dépôt récent…) n'est radié que si « Radier aussi les dossiers à vérifier » vaut « Oui » ; un dossier bloqué (radié, procédure en cours, établissement hors ressort), jamais, et une demande en cours ou une radiation déjà levée se traite à l'écran « Radiation d'office ». Le message nomme les dossiers laissés de côté. « Lettre au procureur » vide : le réglage du groupe décide.", false,
                    "Surveillances cochées"),
            ],
            Lignes =
            [
                Ligne("SDCA · Dépôt des comptes annuels", "à relancer 12 · dernière relance le 02/03/2026 · à enjoindre 4 · dernière injonction le 20/02/2026", "Surveillances Président", "AFaire"),
                Ligne("SDBE · Dépôt des bénéficiaires effectifs", "à relancer 30 · dernière relance le 04/03/2024, délai dépassé · à enjoindre 120", "Surveillances Président", "AFaire"),
                Ligne("SAGREM · Activité réglementée", "à relancer 0 · à enjoindre 0", "Surveillances Président", "Validee"),
                Ligne("SDUREE · Durée de la société expirée", "à relancer 7 · dernière relance le 07/10/2025, délai dépassé · à enjoindre 13", "Surveillances Juge Commis", "AFaire"),
                Ligne("SASSOSCI · Associés de SCI", "à relancer 0 · à enjoindre 0", "Surveillances Juge Commis", "Validee"),
                Ligne("S123-125 · Commerçant à l'adresse inconnue", "relance NC · à radier 3", "Surveillances Greffe", "AFaire"),
                Ligne("S123-136 · Personne morale dissoute", "à relancer 0 · à radier 0", "Surveillances Greffe", "Validee"),
            ],
        },

        // PROC_RSURV : FILE. Une ligne par dossier que la recherche de RIG v2 propose a la relance, surveillance par surveillance (lot 10 du plan-9ec7f16d, 23/12/2026) :
        // coche d'office, a verifier (decoche d'office, cochable) ou bloque (TreeViewDossiersRCS.LoadDossierRCS). Les deux gestes : le VALIDER de FORM_RSURV sur les lignes
        // cochees, et la ligne decochee de S123-125, tracee sans courrier (PROC_RSURV._GetLignesDecochees).
        new DescripteurEcran
        {
            Code = "PROC_RSURV", Titre = "Relances des surveillances", Sujet = "dossiers à relancer",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une entreprise, un numéro de gestion, un SIREN…",
            Criteres = ["Surveillance", "Numéro de gestion ou SIREN", "Comptes clos depuis"],
            // La date de cloture de SRCAP (OPE_SRCAP) : la recherche et la relance la lisent toutes deux.
            Parametres = [Champ.Date("Comptes clos depuis")],
            ParametresCherchent = true,
            Valider = "Relancer",
            Gestes = ["Relancer", "Écarter sans courrier"],
            Rang = 5,
            Etats = [.. EtatsEcran.Trois("À relancer", "À vérifier", "Relancé"), new EtatEcran("Rejetee", "Bloqué", "rejetee")],
            EtatsToutCocher = ["AFaire"], // un dossier « À vérifier » reste decoche, comme dans RIG v2
            Groupes = ["Surveillances Président", "Surveillances Juge Commis", "Surveillances Greffe"],
            Sections =
            [
                Marche("Dossier à relancer", "Les dossiers viennent de la recherche de RIG v2, surveillance par surveillance. Une liste de SIREN, de SIRET ou de numéros de gestion copiée d’un tableur se colle dans « Numéro de gestion ou SIREN » : seuls ses dossiers sont montrés. « Surveillance » en choisit une par son type : SDCA (comptes annuels), SAGREM (activité réglementée), SPERT (perte de la moitié du capital)… SRCAP compte les bilans clos depuis une date à saisir dans « Comptes clos depuis », à trois ans au moins.", true,
                    "Surveillance", "Numéro de gestion"),
                Marche("À vérifier", "Un dossier « À vérifier » n'est pas coché par RIG v2 : cessation, dissolution, procédure collective en cours, personne décédée introuvable… Son motif est dans la ligne ; il se relance si vous le cochez. Un dossier « Bloqué » ne se relance pas : dirigeant ou adresse à compléter au registre d'abord.", false,
                    "Motif"),
                Marche("Relance", "« Relancer » enregistre la relance du jour et sa date limite, qui commande le prochain passage, et met le courrier dans la file des éditions, en recommandé si la surveillance le demande. Un lot par groupe de surveillances, avec la liste des dossiers relancés. 1 500 dossiers au plus.", true,
                    "Relance", Champ.Date("Date limite"), "Courrier"),
                Marche("Écarter", "« Écarter sans courrier » clôt la surveillance S123-125 d'un dossier sans lui écrire ; les autres surveillances n'ont pas ce geste.", false,
                    "Dossiers écartés"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL · 2021 B 00001", "SDCA relance 1 · Dépôt des comptes annuels · 1 exercice", "Surveillances Président", "AFaire"),
                Ligne("Bêta Industrie SAS · 2019 B 00002", "SDCA relance 1 · Dépôt des comptes annuels · 2 exercices · Cessation le 31/12/2025", "Surveillances Président", "EnCours", 0),
                Ligne("Gamma Conseil SARL · 2022 B 00003", "SAGREM relance 1 · Activité réglementée", "Surveillances Juge Commis", "AFaire"),
                Ligne("Delta Transports SAS · 2018 B 00004", "SPERT relance 1 · Perte de la moitié du capital", "Surveillances Juge Commis", "AFaire"),
                Ligne("Epsilon Habitat SCI · 2015 D 00005", "SDUREE relance 1 · ! absence dirigeants !", "Surveillances Juge Commis", "Rejetee"),
                Ligne("Zêta Commerce SAS · 2020 B 00006", "SDIVBE47 relance 2 · Absence de bénéficiaire effectif · en recommandé", "Surveillances Greffe", "AFaire"),
                Ligne("Êta Boulangerie · 2016 A 00007", "S123-130 relance 1 · Cessation depuis deux ans · relancé le 02/03/2026", "Surveillances Greffe", "Validee", 0, 2),
            ],
        },

        // PROC_ISURV : FILE. Les dossiers a enjoindre, meme liste ; les Parametres sont les saisies de l'etape « Cabinet et decision » (InjonctionsIsurv), au mot pres.
        new DescripteurEcran
        {
            Code = "PROC_ISURV", Titre = "Injonctions des surveillances", Sujet = "dossiers à enjoindre",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une entreprise, un numéro de gestion, un SIREN…",
            Criteres = ["Surveillance", "Numéro de gestion ou SIREN"],
            Valider = "Générer les injonctions",
            Parametres = [Champ.Date("Date du cabinet"), "Cabinet", "Heure d'appel", "Type de classement", "Juge", "Greffier", Champ.Date("Date prévue"), Champ.Date("Date limite pour déposer"),
                          "Type du cabinet à créer"],
            Rang = 5,
            Etats = [.. EtatsEcran.Trois("À enjoindre", "À vérifier", "Enjoint"), new EtatEcran("Rejetee", "Bloqué", "rejetee")],
            EtatsToutCocher = ["AFaire"], // un dossier « À vérifier » reste decoche, comme dans RIG v2
            Groupes = ["Surveillances Président", "Surveillances Juge Commis", "Surveillances Greffe"],
            Sections =
            [
                Marche("Dossier à enjoindre", "Les dossiers relancés dont la date limite est passée sans réponse, et sans injonction, surveillance par surveillance. Une liste de SIREN, de SIRET ou de numéros de gestion se colle dans « Numéro de gestion ou SIREN ».", true,
                    "Surveillance", "Numéro de gestion"),
                Marche("À vérifier", "Un dossier « À vérifier » n'est pas coché par RIG v2 : son motif est dans la ligne. Un dossier « Bloqué » ne s'enjoint pas : dirigeant ou adresse à compléter au registre d'abord.", false,
                    "Motif"),
                Marche("Cabinet et décision", "Le cabinet de liquidation d'astreinte (à venir), le type de classement, puis le juge, le greffier, la date prévue de l'ordonnance et la date limite pour déposer (d'un à six mois, si le greffe la demande). Juge, greffier et type de classement viennent du cabinet s'ils ne sont pas saisis.", true,
                    "Cabinet", "Type de classement", "Juge", "Greffier", "Date prévue", "Date limite pour déposer"),
                Marche("Injonction", "Chaque dossier (chaque exercice pour les comptes annuels) reçoit son instance numérotée, ses parties, son ordonnance, sa facture ou son tarif, et la relance d'injonction.", true,
                    "Numéro de rôle", "Ordonnance"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL · 2021 B 00001", "SDCA injonction · Dépôt des comptes annuels · 1 exercice", "Surveillances Président", "AFaire"),
                Ligne("Bêta Industrie SAS · 2019 B 00002", "SDCA injonction · Dépôt des comptes annuels · 2 exercices · Dissolution le 15/01/2026", "Surveillances Président", "EnCours", 0),
                Ligne("Gamma Conseil SARL · 2022 B 00003", "SDBE injonction · Bénéficiaires effectifs", "Surveillances Président", "AFaire"),
                Ligne("Delta Transports SAS · 2018 B 00004", "SPERT injonction · Perte de la moitié du capital", "Surveillances Juge Commis", "AFaire"),
                Ligne("Epsilon Habitat SCI · 2015 D 00005", "SDUREE injonction · ! absence dirigeants !", "Surveillances Juge Commis", "Rejetee"),
                Ligne("Zêta Commerce SAS · 2020 B 00006", "SDCA injonction · Dépôt des comptes annuels · 1 exercice", "Surveillances Président", "AFaire"),
                Ligne("Êta Boulangerie SARL · 2016 B 00007", "SDCA injonction · rôle 2026OP00012", "Surveillances Président", "Validee", 0, 2, 3),
            ],
        },

        // PROC_RNSURVDEMAT : FILE. Les lettres recommandees electroniques des surveillances revenues par La Poste et pas encore validees
        // dans RIG (OPE_RETOURLRAR_DEMAT_SURVEILLANCES._RechercheSurveillanceDemat, :42-115 : CIPREMIUM_LRAR, mode de traitement SURV,
        // LRARI_DATE_VALIDATION_RIG vide), chacune avec la solution que RIG v2 lui donne (TreeViewInstancesInjonction.SetSolution,
        // :381-431). « Valider » enregistre le retour de chaque pli coche (OPE_RETOURLRAR_SURVEILLANCES.SauveUnitaire, :192-304).
        new DescripteurEcran
        {
            Code = "PROC_RNSURVDEMAT", Titre = "Retour de notification démat", Sujet = "notifications dématérialisées des surveillances",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un recommandé, un numéro de gestion, un numéro de rôle…",
            Criteres = ["Date de réception", "N° de gestion", "N° de rôle", "Type de réception", "Type de surveillance"],
            Valider = "Valider", // le bouton VALIDER de FORM_RETOURLRAR en mode surveillances (FORM_RETOURLRAR.cs:64-69)
            // La liste deroulante de la modalite (TreeViewInstancesInjonction.Designer.cs:246-254, eTypeReceptionLrar.GetDescription), au
            // mot pres et dans son ordre : vide, la modalite de La Poste ; choisie, celle des plis coches (FT 622, EcrivainRetourNotificationDemat).
            // fix-ok: saisie ajoutee pour un geste manquant (objection du controle final du 04/12/2026 : FT 622 non repris, 16 plis changes a
            // la main en 2026 dans RIG_DEV) ; les autres retouches de ce fichier neuf sont sa construction.
            Parametres = [Champ.Liste("Modalité de réception", "Réception", "NPAI", "Non réclamé", "Refusé", "Incomplet", "Pli perdu", "Pli non envoyé")],
            Rang = 5,
            Etats = EtatsEcran.Trois("À valider", "En cours", "Validé"),
            Groupes = ["Reçu", "NPAI", "Non réclamé, refusé, incomplet", "Pli perdu ou non envoyé par la Poste"], // OPE_RETOURLRAR_TYPE_RECEPTION.Designer.cs:95-127
            Sections =
            [
                Marche("Retour", "Chaque pli est revenu par La Poste : sa modalité et sa date sont celles du suivi électronique. La solution est celle de RIG v2 : réception (et clôture de la surveillance R123-125), citation, lettre simple au dirigeant, ou aucune. Une modalité fausse se corrige par « Modalité de réception » avant de valider (les plis cochés) : le pli la garde, avec sa solution, et note qui l'a changée et la modalité de La Poste.", true,
                    "N° de recommandé", "Modalité de réception", Champ.Date("Date de réception"), "Solution"),
                Marche("Contrôles", "Ne se cochent pas, en rouge avec leur motif : une diligence de comptes annuels sans exercice ou à plusieurs exercices, une affaire déjà retirée du rôle. Un NPAI, dont le retrait du rôle et la mention d'office de cessation ne sont pas encore repris par RIG v3, est refusé en rouge à la validation.", true,
                    "Dossier RCS", "N° de rôle", "Type de surveillance"),
                Marche("Validation", "Valider enregistre la date de validation du pli et sa demande de retour ; pour une injonction, l'évènement de retour de notification de l'affaire et, à réception, la date limite de dépôt à un mois ; une citation se note sur le pli ; une modalité « pas à gérer » remet ses éditions en file d'émission.", true,
                    "Évènement de retour", "Date limite de dépôt"),
            ],
            Lignes =
            [
                Ligne("Pli 2C00000000101 · ALPHA SERVICES SARL", "Reçu le 02/03/2026 · SDCA · rôle 2026F00011 · Réception", "Reçu", "AFaire"),
                Ligne("Pli 2C00000000102 · BETA INDUSTRIE SAS", "NPAI reçu le 03/03/2026 · SDBE · rôle 2026F00012 · Retrait du rôle par ordonnance", "NPAI", "AFaire"),
                Ligne("Pli 2C00000000103 · GAMMA CONSEIL SARL", "Non réclamé reçu le 04/03/2026 · SDCA · rôle 2026F00013 · Citation", "Non réclamé, refusé, incomplet", "AFaire"),
                Ligne("Pli 2C00000000104 · DELTA TRANSPORTS SAS", "pli réclamé déclaré perdu par la poste · SDBE · rôle 2026F00014 · Citation", "Pli perdu ou non envoyé par la Poste", "AFaire"),
                Ligne("Pli 2C00000000105 · EPSILON HABITAT", "Reçu le 05/03/2026 · S123-125 · Réception et clôture de la surveillance", "Reçu", "AFaire"),
                Ligne("Pli 2C00000000106 · ZETA COMMERCE SAS", "Refusé reçu le 06/03/2026 · S123-136 · Aucune", "Non réclamé, refusé, incomplet", "AFaire"),
                Ligne("Pli 2C00000000107 · ETA BOULANGERIE", "Reçu le 09/03/2026 · SDCA · rôle 2026F00017 · affaire déjà retirée du rôle", "Reçu", "AFaire"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

namespace RigV3Desktop.Pont.EcransGeneres;

// LES FONCTIONS RETROUVEES (24/11/2026, conv-2142) : onze ecrans de RIG v2 qui n'avaient AUCUNE
// place dans la V3. Trouves en croisant l'inventaire des touches de la V2
// (Pont/InventaireTouchesV2.cs, 77 ecrans) et les fiches Documentation\reference\proc avec le menu :
// 22 ecrans de la V2 sans equivalent. Neuf etaient deja servis par un ecran de la V3 sous un autre
// code (Pont/EcranCorrespondances.cs, EcransRemplaces), trois n'etaient pas des ecrans de greffe
// (essais de developpeur, outil d'exploitation, menu configurable). Restent les onze ci-dessous.
//
// Consigne de l'utilisateur : « on ne reprend pas les vues telles quelles, on groupe ce qui peut
// l'etre ». Chacune est rangee avec les procedures qui traitent le meme objet, dans une operation
// du menu (Pont/MenuAccueil.cs) (les comptes annuels avec les depots au registre, les radiations d'office avec les
// relances, les actes web et les Kbis XML avec les actes rejetes...).
//
// Chaque descripteur est FONDE sur RIG v2, comme ceux des verbes : sa fiche (« Detail OPE » faisant
// foi) quand elle existe, sinon les libelles et messages de son formulaire (source citee en tete).
// Les lignes sont une demonstration ANONYME (noms fictifs).
public sealed class DomaineFonctionsRetrouvees : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // proc_dca.md (Detail OPE : ETP_EXERCICES, regles coeur 1 a 4, verification des pieces DCADEMAT).
        new DescripteurEcran
        {
            Code = "PROC_DCA", Titre = "Comptes annuels", Sujet = "dépôts de comptes annuels",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un dossier RCS, un numéro de gestion, un SIREN…",
            Criteres = ["Numéro de gestion ou SIREN", "Exercice", "Origine : guichet, INPI, CREFO"],
            Valider = "Valider le dépôt", // proc_dca.md, FORM_DCA : bouton VALIDER, état Validee (dépôt accepté).
            // « Valider le dépôt » écrit l'exercice, le dépôt (BILA, CONFI, RESUL, BILAS, SIMPL), l'événement DCA ou DCACO et la demande validée
            // (ETP_EXERCICES.cs:365-615, DossierRCS.AddDCA), sa facture (lot 3 du plan-0b5d53ce), ses éditions et son annonce BODACC (lot 4) ;
            // « Réclamer » et « Refuser » (la Décision de l'étape « Réclamation ou refus ») écrivent la demande réclamée ou refusée, son
            // événement attendu et son motif, sa lettre et la facture d'un refus selon le réglage (lot 5 : ReclamationRefusV2.cs) ; l'origine
            // « Dématérialisé » valide la demande DCADEMAT de son flux, après le contrôle de ses pièces -- EcrivainComptesAnnuels.cs. Les cases
            // sont celles de la grille V2 (ExerciceDca.cs:50-55, ChoixDCACO) ; la date d'arrivée est la saisie obligatoire de OPE_ACTES
            // (OPE_ACTES.Designer.cs:104, contrôles :153-163). Par lot : les champs du dossier (numéro, SIREN, origine) par ligne, le reste une fois.
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À enregistrer", "En cours", "Déposé"),
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusé", "rejetee")],
            Groupes = ["Guichet", "Dématérialisé (INPI, CREFO)"],
            Marches =
            [
                // Seules les saisies que lit EcrivainComptesAnnuels.cs (SaisiesLues) : le SIREN et la dénomination de RIG v2 affichent
                // le dossier trouvé, l'« Exercice » est la ligne de la grille V2, que la date de clôture désigne ici ; une saisie non lue
                // fait refuser le dépôt (PROC_DCA.gestes bloc 10).
                // fix-ok: mesuré le 27/11/2026 (banc-r5-rouge.log, PROC_DCA.gestes bloc 10 « obtenu fait 200 ») -- l'écran offrait des champs
                // que l'écrivain ne lit pas et annonçait une grille d'exercices proposés que la V3 n'a pas : le dépôt s'écrivait en les ignorant.
                Marche("Dossier RCS", "Le dossier se retrouve par son numéro de gestion, ou par son SIREN (le dernier dossier de ce SIREN, comme RIG v2) ; les deux saisis doivent désigner le même dossier. Origine « Dématérialisé (INPI, CREFO) » : le dépôt valide la demande que son flux a posée pour la même date de clôture. Au guichet, la demande que l'arrivée a posée pour ce dossier est reprise : « Vérifier » la montre (la plus ancienne s'il y en a plusieurs), un autre numéro la remplace, « neuve » en ouvre une autre.", true,
                    "Numéro de gestion", "SIREN", Champ.Liste("Origine", "Guichet", "Dématérialisé (INPI, CREFO)"), "Demande en attente"),
                Marche("Exercices", "L'exercice se désigne par sa date de clôture : l'exercice non déposé de cette date, sinon un exercice neuf. Les cases sont celles de la grille de RIG v2 ; en dématérialisé, « Vérifier » coche celles que le déposant a demandées ; une confidentialité retirée se confirme. La date d'arrivée est obligatoire et jamais après le jour. Contrôlés à votre place, en rouge : un exercice déjà déposé à cette date, un exercice sous injonction dont l'instance ou le réglage du retrait du rôle manque (son dépôt régularise l'injonction : retrait du rôle par mention ou par ordonnance, ou dépôt hors délai). Signalés en rouge, comme les avertissements de RIG v2 : un dossier radié, un exercice non déposé à 2 mois près, une date d'arrivée de plus de trois mois, une case contraire au flux ; cochez « Malgré les avertissements » pour enregistrer quand même.", true,
                    Champ.Requis("Date de clôture"), Champ.Case("Bilan confidentiel"), Champ.Case("Résultat confidentiel"), Champ.Case("Présentation simplifiée"),
                    Champ.Case("Comptes consolidés"), Champ.Requis("Date d'arrivée"), Champ.Case("Malgré les avertissements")),
                Marche("Pièces jointes", "En dépôt dématérialisé venu de l'INPI, les pièces se lisent dans le flux : le bilan toujours ; la déclaration de confidentialité, le compte de résultat confidentiel ou le bilan simplifié selon les cases. Une pièce absente passe en rouge ici : elle bloque la validation si le greffe l'a réglé ainsi, sinon elle est un avertissement. Rien ne s'y saisit.", false,
                    "Bilan", "Déclaration de confidentialité", "Compte de résultat confidentiel", "Bilan simplifié"),
                // L'étape de RIG v2 (etpFactuGestcom, ETP_FACTU_RCS) écrite par la V3 : Serveur/Socle/EcransGeneres/FacturationV2.cs (lot 3,
                // plan-0b5d53ce), au mot près de ses champs. Facultative : sans saisie, le client proposé par RIG v2 et les articles calculés.
                Marche("Facturation", "Un dépôt accepté est toujours facturé ; « Tarifer » (comme le mode du tableau de facturation de RIG v2) écrit ses articles sans facture ni édition de la facture, facturés plus tard. Client à facturer : son abrégé ; vide, le payeur d'un dépôt dématérialisé ; au guichet, celui du dernier dépôt facturé, sinon le siège avec son adresse, sinon le premier dirigeant avec la sienne (client divers créé), comme la liste de RIG v2. Client d'expédition : vide, celui du dernier dépôt facturé (ou le destinataire de sa première édition). Références client et « À l'attention de » vont sur la facture, les références aussi sur la lettre d'envoi ; un dépôt dématérialisé propose celles de son paiement (« - » : aucune) ; le courriel devient celui du client (proposé s'il en a un, non modifiable pour un client en compte). Un dépôt de l'INPI prépare le courriel au déposant avec ses éditions, sans l'envoyer. Articles : « Vérifier » les calcule comme RIG v2 (dépôt, certificat, BODACC, INPI, lettre, relances facturées, composition d'un titre en lignes « ↳ ») et les pose ici avec leur prix, leur commentaire, le client proposé et le total ; changez une quantité ou un commentaire (après « · commentaire : »), retirez ou ajoutez une ligne (« code » ou « code x quantité ») avant « Créer », comme dans le tableau de facturation : « Créer » facture ces lignes, et seulement elles ; vides, « Créer » facture ceux que RIG v2 calcule. Encaissement : le mode (ES espèces, CH chèque...), le montant (vide : le total de la facture), le titre, la banque, le payeur ; sans mode, la facture reste due au compte du client. « Éditer un reçu » met le reçu de provision de cet encaissement dans la file des éditions, à l'adresse du client facturé, comme RIG v2. « Ajout frais refus » ajoute les refus non facturés du dossier et les réclamations faites sur eux, sinon les frais d'un refus (21-RCDCARET, le dépôt 26-50 ou 26-51, la lettre) ; « Ajout frais réclamation » ajoute les réclamations non facturées de la demande (la réponse à une réclamation), sinon les frais d'une réclamation (21-RCDCAREC et sa lettre), comme RIG v2 ; « Vérifier » les coche d'office quand il y a des frais à reprendre ; case cochée ou non, la facture leur donne son numéro et ils ne sont plus proposés. Une demande de l'INPI n'a pas ces cases : ses réclamations sont toujours facturées. Un client sans adresse, en sommeil ou inconnu, un article illisible, un encaissement à zéro : le champ est signalé, rien n'est enregistré.", false,
                    Champ.Liste("Mode de facturation", "Facturer", "Tarifer"),
                    "Client à facturer", "Client d'expédition", "Références client", "À l'attention de", "Courriel du client", Champ.Zone("Articles"),
                    "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur", Champ.Case("Éditer un reçu"), Champ.Case("Ajout frais réclamation"), Champ.Case("Ajout frais refus")),
                // Le tableau des éditions de RIG v2 (TableauEditionLot2, Outils\DLL\RigTableauEditionLot2 ; PROC_DCA._DoGenererLesEditions), écrit par la
                // V3 : Serveur/Socle/EcransGeneres/EditionsRcsV2.cs (ChampTableau, colonnes EditionsRcsV2.ColonnesTableau).
                // fix-ok: repasse Opus du lot 4 (lot 47 du plan-0b5d53ce, 11/12/2026) -- demande du chef : « le tableau des éditions de RIG v2 avec
                // ses destinataires, à la place des cases « Sans … » » ; le bordereau du mandataire a sa ligne, retirable seule.
                Marche("Éditions", "« Vérifier » pose ici le tableau des éditions de RIG v2 : une ligne par document que le dépôt met dans la file des éditions -- la lettre d'envoi, la facture et le certificat de dépôt (au client d'expédition, la facture au client facturé), la lettre d'avertissement si l'exercice est clos hors de la date statutaire, le bordereau de numérisation et celui du mandataire si le greffe les imprime ; une réclamation ou un refus : sa lettre, la facture du refus, la lettre recommandée --, avec son destinataire, son envoi (file différée, immédiate) et « Imprimer » (oui ou non). Comme dans RIG v2, retirez une ligne pour ne pas produire ce document (« Supprimer l'édition »), remplacez son destinataire par l'abrégé d'un client du greffe, ou mettez « Imprimer » à non pour le produire sans l'imprimer ; le document et son envoi ne se changent pas. Tableau vide : toutes les éditions, à leurs destinataires. Le Kbis, sans impression, n'est pas dans le tableau (comme RIG v2). Le service d'édition de RIG v2 produit les documents ; après « Créer », le tableau des éditions de la demande reste affiché, et une ligne de la liste le rouvre : « Visualiser » montre un document produit, en PDF dans RIG v3 (la facture, le Kbis), avec Word pour un document .doc (le certificat, la lettre d'envoi, les bordereaux), comme RIG v2. Une personne morale a aussi son annonce BODACC, posée pour le flux BODACC de RIG v2.", false,
                    Champ.ListeEditable("Tableau des éditions", "Document", "Destinataire", "Envoi", "Imprimer")),
                // Les boutons « Réclamer » et « Refuser » de RIG v2 (etpReclamRefus, ETP_RECLAM_REFUS.cs) : ReclamationRefusV2.cs, au mot près.
                // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- l'écran annonçait non repris la réclamation, le refus,
                // le dématérialisé, le SIREN et les cases simplifiée et consolidés : leurs champs sont ceux qu'EcrivainComptesAnnuels lit désormais.
                Marche("Réclamation ou refus", "Décision vide : le dépôt est validé. « Réclamer » ou « Refuser » : le motif (code des motifs du greffe ouverts au DCA, son texte d'office, le montant manquant d'un « 9PAY ») est obligatoire ; la demande passe réclamée ou refusée, sa lettre part au client d'expédition, un refus est facturé si le greffe l'a réglé, sinon ses frais le seront avec le dépôt suivant ; si le greffe refuse en recommandé (réglage DCA_LRAR_REFUS), un refus au guichet pose aussi la lettre recommandée avec accusé de réception et son édition, et ses frais sont ceux du recommandé. Un exercice en réclamation se valide avec la date de réception de la réponse. Autres motifs : un par ligne, « code » ou « code : texte » (« 9PAYINPI 24,00 » : le montant manquant). Frais de réclamation : ceux d'une demande de l'INPI, proposés par « Vérifier » (0 : aucuns). « Réclamer avec ces motifs » (l'analyse du dépôt) pose aussi le flux analysé : la réclamation ne part que sur ce flux, sinon rien n'est enregistré ; vide, une réclamation saisie à la main.", false,
                    Champ.Liste("Décision", "Réclamer", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), Champ.Zone("Autres motifs"), "Date de réception",
                    // Lot 22 du plan-d1e0a60a : le flux dont l'analyse a prérempli les motifs (EcrivainComptesAnnuels.ChampFluxAnalyse, FluxAnalyseAsync).
                    Champ.Montant("Frais de réclamation"), Champ.Nombre("Flux analysé")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL · SIREN 900 300 001", "Exercice 2025 clos le 31/12/2025 · coché d'office", "Guichet", "AFaire"),
                Ligne("Bêta Industrie SAS · SIREN 900 300 002", "Exercice 2025 · facturation à faire", "Guichet", "EnCours", 0, 1),
                Ligne("Gamma Conseil SARL · SIREN 900 300 003", "Exercice 2025 · déposé le 12/03/2026", "Guichet", "Validee", 0, 1, 3),
                Ligne("Delta Transports SAS · SIREN 900 300 004", "Exercices 2024 et 2025 · résultat confidentiel", "Guichet", "EnCours", 0),
                Ligne("Epsilon Habitat SARL · SIREN 900 300 005", "Flux INPI · bilan et déclaration de confidentialité reçus", "Dématérialisé (INPI, CREFO)", "AFaire"),
                Ligne("Zêta Commerce SAS · SIREN 900 300 006", "Flux INPI · bilan simplifié manquant", "Dématérialisé (INPI, CREFO)", "EnCours", 0, 1),
                Ligne("Êta Boulangerie SARL · SIREN 900 300 007", "Flux CREFO · déposé le 14/03/2026", "Dématérialisé (INPI, CREFO)", "Validee", 0, 1, 2, 3),
                Ligne("Thêta Import SAS · SIREN 900 300 008", "Réclamation reçue le 10/03/2026", "Guichet", "EnAttente", 0, 1, 4),
                Ligne("Iota Études SARL · SIREN 900 300 009", "Refusé : comptes non approuvés", "Dématérialisé (INPI, CREFO)", "Rejetee", 0, 1, 4),
            ],
        },

        // fix-ok: ajouts du lot 19 (plan-0b5d53ce, 04/12/2026), pas des correctifs -- causes lues : « Envoyer au VGED » absent des Gestes
        // (le socle n'ouvrait aucun ecran apres un geste) ; la case « Éditer un reçu » du DCA absente de son etape Facturation (NON REPRIS de
        // FacturationV2.cs), sa consigne mise a jour dans la meme passe.
        // proc_actrej_cmd_web.md (Detail OPE : OPE_RESULTATS, menu contextuel Copier / Envoyer au VGED /
        // Afficher le detail de la commande / Annuler ; K-bis ; actes sans GUID_VIDIGED).
        new DescripteurEcran
        {
            Code = "PROC_ACTREJ_CMD_WEB", Titre = "Actes web non transmis", Sujet = "actes commandés par le web",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un dossier, un SIREN, un numéro de dépôt…",
            Criteres = ["N° dossier", "Siren", "Date de la commande"],
            Valider = "Envoyer au VGED", // OPE_RES.Designer.cs : tsmiSendToVged « Envoyer au VGED ».
            // « Annuler » du menu de la ligne (_tsmiAnnuler_Click, OPE_RESULTATS.cs:84-117) : la commande web de l'acte (lot 16 :
            // EcrivainActesWebNonTransmis.cs) ; « Afficher le détail de la commande... » (OPE_RESULTATS.cs:118-121 et 200-246) : le XML
            // de la commande, lu dans la base des echanges (lot 6 du plan-0b5d53ce). « Envoyer au VGED » (OPE_RESULTATS.cs:62-80) ouvre
            // la GED du dépôt dans l'onglet « Dossier RCS » (ResultatGeste.Ouvrir, lot 19 du plan-0b5d53ce) ; l'ordre est celui du menu V2.
            Gestes = ["Envoyer au VGED", "Afficher le détail de la commande", "Annuler"],
            Rang = 5,
            Etats = [.. EtatsEcran.Trois("À transmettre", "En cours", "Transmis"), new EtatEcran("Rejetee", "Annulé", "rejetee")],
            Groupes = ["Commandes du jour", "Commandes plus anciennes"],
            Sections =
            [
                Marche("Acte", "L'acte est déposé mais pas encore dans la GED : la commande web l'attend. La liste montre le dossier, le SIREN, la dénomination, le dépôt et la date de la commande.", true,
                    "N° dossier", "Siren", "Dénomination", "N° dépôt"),
                Marche("Détail de la commande", "« Afficher le détail de la commande » sur une seule ligne choisie : la commande reçue par EDI, avec son adresse de livraison.", false,
                    "Commande", "Adresse de livraison"),
                Marche("Kbis", "Le Kbis du dossier s'ouvre, mis à jour depuis son XML.", false,
                    "Extrait Kbis"),
                Marche("Envoi à la GED", "Sur une seule ligne choisie : la GED du dépôt ou celle du dossier s'ouvre pour y ranger l'acte.", true,
                    "GED du dépôt", "GED du dossier"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL · 2019 B 00101", "Dépôt 4410 · commande du 24/03/2026", "Commandes du jour", "AFaire"),
                Ligne("Bêta Industrie SAS · 2020 B 00102", "Dépôt 4411 · commande du 24/03/2026", "Commandes du jour", "EnCours", 0, 1),
                Ligne("Gamma Conseil SARL · 2017 B 00103", "Dépôt 4412 · rangé dans la GED", "Commandes du jour", "Validee", 0, 3),
                Ligne("Delta Transports SAS · 2015 B 00104", "Dépôt 4380 · commande du 18/03/2026", "Commandes plus anciennes", "AFaire"),
                Ligne("Epsilon Habitat SARL · 2021 B 00105", "Dépôt 4371 · Kbis consulté", "Commandes plus anciennes", "EnCours", 0, 2),
                Ligne("Zêta Commerce SAS · 2018 B 00106", "Dépôt 4365 · rangé dans la GED", "Commandes plus anciennes", "Validee", 0, 1, 3),
                Ligne("Êta Boulangerie SARL · 2022 B 00107", "Dépôt 4350 · commande annulée", "Commandes plus anciennes", "Rejetee", 0),
            ],
        },

        // proc_fnig.md (Detail OPE : la fiche rectifiee -- gestion des DEMANDES FNIG, pas consultation ;
        // OPE_EDITION, machine a etats des boutons, desactivation par clone, renvoi a l'identique).
        new DescripteurEcran
        {
            Code = "PROC_FNIG", Titre = "Demandes FNIG", Sujet = "demandes FNIG",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une personne, une entreprise, un jugement…",
            Criteres = ["État : à envoyer, envoyée, en erreur, à désactiver", "Date du jugement", "Demande d'une autre juridiction"],
            Valider = "Valider", // proc_fnig.md, OPE_EDITION : VALIDER, apres « Êtes vous sur de vouloir envoyer la demande au FNIG? ».
            // Les deux gestes de la barre de l'edition qui visent une demande de la liste (OPE_EDITION.cs:102-111) : « Désactiver » une
            // demande envoyee (une demande de desactivation neuve, a envoyer) et « Renvoyer la demande à l'identique » une demande en
            // erreur ; l'envoi au FNIG est le traitement de fond de RIG v2, jamais appele d'ici (lot 16 : EcrivainDemandesFnig.cs).
            // « Raison annulation » : le seul champ que la desactivation ouvre (OPE_EDITION_JUGEMENT.cs:126-138).
            // « Modifier » (OPE_EDITION.cs:102-105, puis le VALIDER) : une demande envoyée ou en erreur, les champs que le mode Modification
            // ouvre (lot 55 du plan-0b5d53ce : EcrivainDemandesFnig.ModifierAsync).
            Gestes = ["Modifier", "Désactiver", "Renvoyer la demande à l'identique"],
            // Les etats qui allument chaque bouton (_ChangerActivationBouttons, OPE_EDITION.cs:296-305) : « Désactiver » une demande
            // ENVOYEE (EstDesactivationPossible, l. 46-51), « Renvoyer » une demande EN ERREUR (EstCasierFnigEnErreur, l. 56-58) --
            // deux lignes que la file figerait sans cela (lot 16, decision du chef).
            EtatsGestes = new Dictionary<string, string[]> { ["Modifier"] = ["Validee", "Rejetee"], ["Désactiver"] = ["Validee"], ["Renvoyer la demande à l'identique"] = ["Rejetee"] },
            // La question de RIG v2 au VALIDER de la desactivation (OPE_EDITION_JUGEMENT.cs:119), au mot pres ; le renvoi n'en pose pas
            // (_RenvoyerIdentique, OPE_EDITION.cs:257-266). Lot 16 du plan-0b5d53ce.
            Confirmations = new Dictionary<string, string>
            {
                ["Modifier"] = "Êtes vous sur de vouloir envoyer la demande au FNIG?", ["Désactiver"] = "Êtes vous sur de vouloir envoyer la demande au FNIG?",
            },
            // Les champs du mode Modification, aux titres des Designer de RIG v2 (OPE_EDITION_DEMANDE, _JUGEMENT, _PERSONNE ; vide : inchangé),
            // puis la raison de la désactivation.
            Parametres = ["Utilisateur à l'origine de la demande", "Juridiction ayant prononcé la mesure",
                          Champ.Liste("Type de Sanction", "FP", "IG"), Champ.Date("Jugement"), "Sanction", Champ.Date("Début de Sanction"),
                          Champ.Date("Fin de Sanction"), Champ.Nombre("Durée de Sanction (En année)"), "Nom", "Nom d'usage", "Prénom",
                          Champ.Date("Date de naissance"), "Ville de naissance", "Nationalité", Champ.Texte("Raison annulation")],
            Rang = 4,
            Etats = [.. EtatsEcran.Trois("Nouvelle demande", "En saisie", "Envoyée"),
                     new EtatEcran("Rejetee", "En erreur", "rejetee"), new EtatEcran("EnAttente", "À désactiver", "en-attente")],
            Groupes = ["Ajout", "Modification", "Désactivation"],
            Sections =
            [
                Marche("Personne", "La personne interdite de gérer : nom, prénoms, date et lieu de naissance.", true,
                    "Nom", "Prénoms", "Date de naissance", "Lieu de naissance"),
                Marche("Jugement", "La décision qui prononce l'interdiction.", true,
                    "Juridiction", "Date du jugement", "Durée"),
                Marche("Entreprises", "Les entreprises concernées ; une entreprise laissée vide est retirée à l'enregistrement.", false,
                    "SIREN", "Dénomination"),
                Marche("Envoi", "Valider pose la demande « à envoyer », le traitement de fond l'envoie au FNIG. On ne modifie qu'une demande envoyée ou en erreur ; on ne désactive qu'une demande envoyée, et la désactivation crée une demande à part. Une demande en erreur se renvoie à l'identique.", true,
                    "Utilisateur FNIG", "Type de demande"),
            ],
            Lignes =
            [
                Ligne("Personne 0201", "Jugement du 04/03/2026 · interdiction de 5 ans", "Ajout", "AFaire"),
                Ligne("Personne 0202", "Jugement du 06/03/2026 · entreprise à rattacher", "Ajout", "EnCours", 0, 1),
                Ligne("Personne 0203", "Envoyée le 09/03/2026", "Ajout", "Validee", 0, 1, 3),
                Ligne("Personne 0204", "Envoi refusé : date de naissance absente", "Ajout", "Rejetee", 0, 1, 3),
                Ligne("Personne 0205", "Durée corrigée · à renvoyer", "Modification", "EnCours", 0, 1),
                Ligne("Personne 0206", "Modification envoyée le 12/03/2026", "Modification", "Validee", 0, 1, 2, 3),
                Ligne("Personne 0207", "Interdiction levée · désactivation en attente d'envoi", "Désactivation", "EnAttente", 0, 1, 3),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

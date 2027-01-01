namespace RigV3Desktop.Pont.EcransGeneres;

// LE VERBE MODIFIER du menu, partie B (lot 4 du plan « les 125 ecrans manquants du menu »,
// 23/11/2026) : rediger, editer, envoyer. Dix-sept ecrans, ranges par groupe du menu :
// « Rediger et signer » (6), « Editer un courrier » (4) et « Envoyer » (7).
//
// Chaque descripteur reprend sa fiche RIG v2 (Documentation\reference\proc\proc_<code>.md,
// « Detail OPE » faisant foi) : les etapes deviennent les marches, les regles les consignes,
// les controles de validation les messages. Les lignes sont une demonstration ANONYME.
//
// Ecarts a connaitre :
//   - Rang 2 = teinte du verbe Modifier (decision du chef, 23/11/2026). Sa classe
//     rig-tcw__rang-2 arrive par le lot 9 (wwwroot/rig-ecrans-generes.css) ; le banc lit
//     aujourd'hui rig-accueil.css seulement.
//   - Bordereaux LR : les marches « avec AR » et « sans AR » sont facultatives chacune, car
//     une ligne ne suit qu'une branche. Seules la periode et l'edition sont obligatoires.
//   - Bordereaux LR : la fiche fixe la limite a 1 000 plis (controle « >= 1000 » dans le code).
//   - File d'impression : la fiche signale qu'un echec du service d'impression reste
//     silencieux ; l'ecran ne le reproduit pas (a signaler, non corrige ici).
public sealed class DomaineModifierEnvois : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_REDA_MASSE", Titre = "Rédaction en masse", Sujet = "décisions judiciaires",
            // Forme Audience (lot 10, plan-676a4b19) : RIG v2 lance la rédaction en masse depuis le retour d'UNE audience, avec ses
            // décisions (OPE_INFORMATIONS_AUDIENCE.GetDJForRedaMasse, PROC_RETAUD, :586-608 ; proc_reda_masse.md, Détail OPE). Lecteur et
            // geste : Serveur/Socle/EcransGeneres/LecteurRedactionEnMasse.cs, EcrivainRedactionEnMasse.cs (la validation greffe : la
            // minute, sa libération, l'événement de procédure ; le délibéré et le prononcé ; la génération Word, un message « REDA » pour
            // le moteur de RIG v2, lot 50 du plan-0b5d53ce) ; l'impression de la minute et les dépens ne sont pas repris (nommés au chef).
            // Les dates de délibéré et de prononcé : les colonnes boutons de la grille (FormAppelAffaire, :585-639), saisies ici pour les
            // décisions cochées (lot 10 du plan-0b5d53ce) ; la recherche ne lit que la date de l'audience et la chambre.
            Forme = FormeEcran.Audience,
            Parametres = [Champ.Date("Date de l'audience"), "Chambre", Champ.Date("Date de délibéré"), Champ.Date("Date de prononcé"), "Modèle de document"],
            Recherche = "Rechercher une décision, un numéro de rôle, une partie…",
            Criteres = ["Date de l'audience", "Chambre"],
            Valider = "Valider au greffe",
            // La case « Validation greffe » de la grille (OPE_LISTE_DJ_REDA_MASSE.cs:120-123) ; une ligne dont seuls les appels changent
            // (« ToSave », GetDecisionsATraiter :1188-1196) ; la case « Génération décision » (:863-866), un message REDA (lot 50).
            Gestes = ["Valider au greffe", "Enregistrer délibéré et prononcé", "Générer la décision"],
            Rang = 2,
            Etats = EtatsEcran.Trois("À générer", "Brouillon ou révision", "Minute validée"), // États de rédaction 0, 1-2, 3 (:853-875).
            Groupes = ["Jugements", "Ordonnances"],
            Sections =
            [
                Marche("Dates d'audience", "Délibéré et prononcé renseignés : sans les deux, la décision ne se valide pas. La date de la décision devient celle de l'audience du prononcé.", true,
                    "Date de délibéré", "Date de prononcé"),
                Marche("Modèle", "Le modèle du document de la décision est obligatoire pour la valider.", true,
                    "Modèle de document"),
                Marche("Génération", "« Générer la décision » demande le document Word au moteur de rédaction de RIG v2, pour une décision encore à générer, avec le modèle du type de décision ou celui saisi. Une décision déjà générée ne se régénère pas. Une fois le document produit, la décision passe en brouillon ou se valide.", true,
                    "Génération de la décision"),
                Marche("Validation greffe", "Attribue le numéro de minute d'une décision en brouillon ou en révision, puis la passe « projet révisé à rendre ». Un échec est signalé ; les autres décisions continuent.", true,
                    "Numéro de minute"),
                Marche("Impression de la minute", "Impression regroupée par instance, faite par RIG v2.", true,
                    "Impression de la minute"),
                Marche("Dépens", "Génération des dépens, possible seulement une fois la minute imprimée.", false,
                    "Génération des dépens"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL c/ Bêta Industrie SAS", "Rôle 2026F00101 · jugement · à créer", "Jugements", "AFaire"),
                Ligne("Gamma Conseil SARL c/ Delta Transports SAS", "Rôle 2026F00102 · jugement · brouillon", "Jugements", "EnCours"),
                Ligne("Epsilon Habitat SARL c/ Zêta Commerce SAS", "Rôle 2026F00103 · jugement · projet en révision", "Jugements", "EnCours"),
                Ligne("Êta Boulangerie SARL c/ Thêta Import SAS", "Rôle 2026F00104 · projet révisé à rendre · minute 2606600001", "Jugements", "Validee"),
                Ligne("Iota Études SARL c/ Kappa Négoce SAS", "Rôle 2026F00105 · ordonnance · projet révisé à rendre · minute 2606600002", "Ordonnances", "Validee"),
                Ligne("Lambda Pêche SARL c/ Mu Logistique SAS", "Rôle 2026F00106 · ordonnance · à créer", "Ordonnances", "AFaire"),
                Ligne("Nu Paiement SAS c/ Xi Entrepôts SARL", "Rôle 2026F00107 · ordonnance · brouillon", "Ordonnances", "EnCours"),
                Ligne("Omicron Bâtiment SARL c/ Pi Services SAS", "Rôle 2026F00108 · ordonnance · projet en révision", "Ordonnances", "EnCours"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_DEST_REDA", Titre = "Destinataires", Sujet = "destinataires",
            // Forme Referentiel (lot 10) : RIG v2 tient les destinataires d'une décision rédigée dans une GRILLE (RedaDestinatairesDataGridView)
            // dont l'édition se change ligne par ligne, avec « Ajouter » et « Supprimer » (OPE_DEST_REDA.cs:103-109 ; proc_dest_reda.md,
            // Détail OPE). Une ligne par destinataire (partie, mandataire, destinataire divers) ; la date de délivrance des grosses et les
            // suppléments sont ceux du document de la décision. Lecteur et gestes : LecteurDestinatairesRedaction.cs,
            // EcrivainDestinatairesRedaction.cs (lot 10).
            Forme = FormeEcran.Referentiel,
            Colonnes = ["Destinataire", "Numéro de rôle", "Qualité", "Adresse", "Édition", Champ.Date("Date de délivrance des grosses"),
                        Champ.Nombre("Grosses supplémentaires"), Champ.Nombre("Copies supplémentaires"), Champ.Nombre("Expéditions supplémentaires")],
            Recherche = "Rechercher un destinataire, un numéro de rôle, une affaire…",
            Criteres = ["Numéro de rôle"],
            Valider = "Enregistrer les destinataires",
            Rang = 2,
            Etats = EtatsEcran.Trois("Date de délivrance à saisir", "Délivrance datée", "Enregistré"),
            Groupes = ["Parties", "Mandataires", "Destinataires divers"],
            Sections =
            [
                Marche("Destinataire", "Les parties de l'instance (demandeur, défendeur, intervenant), leurs mandataires et les destinataires divers de la décision. « Ajouter » saisit un destinataire divers : son libellé, son adresse et le rôle de la décision ; seul un destinataire divers se supprime.", true,
                    "Destinataire", "Numéro de rôle", "Qualité", "Type de décision", "Adresse"),
                Marche("Édition du jugement", "Chaque destinataire reçoit une édition : grosse (G), copie (C), expédition (E) ou lettre de notification (L), dans cet ordre. Sans aucune, X ; D : l'édition par défaut de RIG v2.", true,
                    "Édition"),
                Marche("Date de délivrance des grosses", "Obligatoire pour continuer : sans elle, l'enregistrement avertit, et les autres opérations du processus restent verrouillées. Elle vaut pour toute la décision.", true,
                    Champ.Date("Date de délivrance des grosses")),
                Marche("Suppléments", "Nombre de grosses, de copies et d'expéditions en plus, saisi à la main, pour toute la décision.", false,
                    Champ.Nombre("Grosses supplémentaires"), Champ.Nombre("Copies supplémentaires"), Champ.Nombre("Expéditions supplémentaires")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Rôle 2026F00101 · partie · aucune édition · date de délivrance à saisir", "Parties", "AFaire"),
                Ligne("Bêta Industrie SAS", "Rôle 2026F00101 · partie · grosse + copie · date de délivrance à saisir", "Parties", "AFaire"),
                Ligne("Gamma Conseil SARL", "Rôle 2026F00102 · partie · expédition · grosses délivrées le 06/03/2026", "Parties", "EnCours"),
                Ligne("Cabinet Delta Avocats", "Rôle 2026F00102 · mandataire postulant · lettre de notification · grosses délivrées le 06/03/2026", "Mandataires", "EnCours"),
                Ligne("Cabinet Epsilon Avocats", "Rôle 2026F00103 · mandataire plaidant · grosse + copie · grosses délivrées le 09/03/2026", "Mandataires", "EnCours"),
                Ligne("Zêta Commerce SAS", "Rôle 2026F00103 · destinataire divers · expédition · grosses délivrées le 09/03/2026", "Destinataires divers", "EnCours"),
                Ligne("Thêta Import SAS", "Rôle 2026F00104 · destinataire divers · aucune édition · date de délivrance à saisir", "Destinataires divers", "AFaire"),
                Ligne("Iota Études SARL", "Rôle 2026F00104 · partie · édition par défaut · date de délivrance à saisir", "Parties", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_SIGNJUD", Titre = "Signature électronique", Sujet = "décisions à signer",
            // Les deux onglets de RIG v2 (juge, greffier) en deux groupes, aux états Oodrive (proc_signjud.md, Détail OPE). Lecteur et
            // gestes : LecteurSignatureElectronique.cs, EcrivainSignatureElectronique.cs (lot 10) -- Oodrive et CertSign ne sont jamais
            // appelés : leur partie est simulée et le dit, l'état de RIG v2 est écrit.
            Forme = FormeEcran.File,
            Recherche = "Rechercher une décision, un numéro de rôle, un juge…",
            // Les criteres de RIG v2 (SignJudRechercheParam, OPE_RECHERCHE_SIGNJUD.cs:67-78), saisis dans la file (lot 10, 5e passage).
            // fix-ok: mesure par le controle final du lot 10 -- la forme File ne saisissait aucun critere (FormeFile.tsx, SANS_CRITERE) ;
            // elle montre maintenant ceux que le lecteur cherche (LignesEcran.CriteresCherches), qui doivent etre declares ici.
            Criteres = ["Juge", "Greffier", "État de signature", "Date du", "Date au", "Type de date", "Audience du", "Chambre de l'audience",
                        "Types de numéro de rôle", "Juges avec signature électronique", "N° rôle"],
            Valider = "Envoyer au juge",
            Gestes = ["Envoyer au juge", "Signer les décisions", "Corriger"], // OPE_RESULTAT_SIGNJUD.cs:64-73 ; le menu « Corriger » (:292-349).
            Rang = 2,
            Etats =
            [
                new EtatEcran("AFaire", "À traiter", "a-traiter"), new EtatEcran("EnCours", "À corriger", "saisie-manuelle"),
                new EtatEcran("Validee", "Signée", "validee"), new EtatEcran("EnAttente", "Chez le juge", "en-attente"),
                new EtatEcran("Rejetee", "En erreur", "rejetee"),
            ],
            Groupes = ["Pour le juge", "Pour le greffier"],
            Sections =
            [
                Marche("Contrôle de la décision", "Juge, greffier, une seule édition et date prévue renseignés, sans erreur bloquante. Une décision en erreur ne se coche pas.", true,
                    "Juge", "Greffier", "Édition", "Date prévue"),
                Marche("Envoi au juge", "Seules les décisions à envoyer ou à corriger partent au juge, par le parapheur Oodrive (simulé par la V3 : rien n'est envoyé).", true,
                    "Décision cochée", "Envoi au juge"),
                Marche("Signature du juge", "Le juge signe en premier dans Oodrive ; s'il demande des corrections, la décision revient « À corriger ».", true,
                    "Signature du juge"),
                Marche("Contresignature du greffier", "Le greffier signataire contresigne les décisions signées par le juge (CertSign, simulé par la V3 : rien n'est signé ni mis en GED).", true,
                    "Contresignature", "Mise en GED"),
                Marche("Correction", "« Corriger » renvoie une décision au juge. Tant que le juge n'a pas signé, tout le lot du même dossier repasse à corriger.", false,
                    "Passage à corriger"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL c/ Bêta Industrie SAS", "Rôle 2026F00101 · juge 1 · greffier 1 · à envoyer au juge", "Pour le juge", "AFaire"),
                Ligne("Gamma Conseil SARL c/ Delta Transports SAS", "Rôle 2026F00102 · juge 1 · Attente de signature", "Pour le juge", "EnAttente"),
                Ligne("Epsilon Habitat SARL c/ Zêta Commerce SAS", "Rôle 2026F00103 · juge 2 · Le document doit être corrigée", "Pour le juge", "EnCours"),
                Ligne("Êta Boulangerie SARL c/ Thêta Import SAS", "Rôle 2026F00104 · juge 2 · Signé par le juge", "Pour le greffier", "AFaire"),
                Ligne("Iota Études SARL c/ Kappa Négoce SAS", "Rôle 2026F00105 · greffier 1 · Signé par le greffier", "Pour le greffier", "Validee"),
                Ligne("Lambda Pêche SARL c/ Mu Logistique SAS", "Rôle 2026F00106 · juge 1 · Erreur de signature juge", "Pour le juge", "Rejetee"),
                Ligne("Nu Paiement SAS c/ Xi Entrepôts SARL", "Rôle 2026F00107 · juge 2 · à envoyer au juge", "Pour le juge", "AFaire"),
                Ligne("Omicron Bâtiment SARL c/ Pi Services SAS", "Rôle 2026F00108 · greffier 2 · Signé par le juge", "Pour le greffier", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_ORDOSIGN", Titre = "Ordonnances à signer", Sujet = "ordonnances à signer",
            // Les cases de la recherche de RIG v2 (OPE_RECHERCHE.Designer.cs, MetierTitre), une par groupe ; « Signer la sélection »
            // rend les décisions cochées à la date de leur ligne et attribue leur minute (OPE_LISTE_ORDONNANCES.cs, proc_ordosign.md Détail
            // OPE). Lecteur et geste : LecteurOrdonnancesASigner.cs, EcrivainOrdonnancesASigner.cs (lot 10) ; les éditions et courriels de
            // la signature ne sont pas produits.
            Forme = FormeEcran.File,
            Recherche = "Rechercher une instance, un numéro de rôle, une affaire…",
            Criteres = ["Type ordonnance", "N° rôle d'une ordonnance à rééditer"],
            // Les deux colonnes que RIG v2 laisse saisir sur chaque ligne (OrdonnanceDataGridView.cs:84-100) : la date de décision, préremplie par
            // la date prévue (OPE_LISTE_ORDONNANCES.cs:1000-1002), et LRAR (:1608-1611, :2692-2696) : cochée, la signature
            // prend l'événement « <code>LR » du type ; elle ne vaut que pour les affaires IPCADSO, IPCAD, IPNAVSO des cases OP.
            // « Destinataires retirés » : les destinataires institutionnels (un huissier, la préfecture : leur code) que l'agent décoche au
            // tableau des éditions de RIG v2 (PROC_TABLEAU_LOT_2) après la signature ; leurs lignes ne sont pas posées, leur numéro d'ordre
            // reste un trou comme dans RIG_DEV (lot 50 du plan-0b5d53ce : D2607601113, 222-223 et 226-227 retirés).
            SaisiesDeLigne = ["Date de décision", Champ.Case("LRAR")],
            CocherSuivantesDeMeme = "Date de décision",
            Parametres = ["Destinataires retirés"],
            Valider = "Signer la sélection",
            // « Rééditer la sélection » (2e passage du lot 10) : les ordonnances signées que le critère « N° rôle d'une ordonnance à
            // rééditer » liste (_ChargerInstanceDejaSigne, OPE_LISTE_ORDONNANCES.cs:807-860), rejouées sans changer date ni minute.
            Gestes = ["Signer la sélection", "Rééditer la sélection"],
            // La réédition vise les lignes « Signée » (Validee) : sans cela leur case resterait figée (commun.tsx, gesteVaut).
            EtatsGestes = new Dictionary<string, string[]> { ["Rééditer la sélection"] = ["Validee"] },
            Rang = 2,
            Etats = [.. EtatsEcran.Trois("À signer", "En cours", "Signée"), new EtatEcran("EnAttente", "Demande en cours", "en-attente")],
            Groupes = ["OP", "OP (liée à une PC)", "OP (changement de juge)", "Prévention", "IP", "JC", "Juge RCS", "Injonction DCA", "Injonction RBE", "Injonctions juge commis", "Ordonnance Trésor"],
            Sections =
            [
                Marche("Décision rendue", "Cocher la décision rendue : une décision non rendue reste dans la liste à signer. Cocher une ligne coche aussi les suivantes de même date ; avec Ctrl, elle seule. Une instance tenue par une demande en cours ne se coche pas.", true,
                    "Décision rendue"),
                Marche("Date de la décision", "La date prévue de chaque ordonnance, à corriger sur sa ligne une fois cochée : entre la date de saisine du greffe et aujourd'hui. Une minute déjà attribuée impose le jour qu'elle porte.", true,
                    "Date de la décision"),
                Marche("Changement de juge commissaire", "Un seul changement en attente à la fois, traité dans RIG v2.", false,
                    "Juge sortant", "Nouveau juge"),
                Marche("Copies", "Nombre de copies par destinataire, réglé dans le paramétrage des copies de RIG v2.", false,
                    "Destinataires des copies", "Format d'impression"),
                Marche("Numéro de minute", "Attribué à la signature, dans la série du type de décision, au jour de la date de décision. Un numéro déjà attribué n'est pas recalculé.", true,
                    "Numéro de minute"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL c/ Bêta Industrie SAS", "Rôle 2026OP00201 · ordonnance · prévue le 04/03/2026", "OP", "AFaire"),
                Ligne("Gamma Conseil SARL", "Rôle 2026OP00202 · ordonnance · signée le 05/03/2026 · minute 2606400001", "OP", "Validee"),
                Ligne("Delta Transports SAS", "Rôle 2026OP00203 · Instance bloquée, demande \"En cours\"", "OP", "EnAttente"),
                Ligne("Epsilon Habitat SARL", "Rôle 2026OP00204 · procédure collective · prévue le 06/03/2026", "OP (liée à une PC)", "AFaire"),
                Ligne("Zêta Commerce SAS", "Rôle 2026OP00205 · injonction de dépôt des comptes · prévue le 06/03/2026", "Injonction DCA", "AFaire"),
                Ligne("Êta Boulangerie SARL", "Rôle 2026OP00206 · injonction RBE · signée le 06/03/2026", "Injonction RBE", "Validee"),
                Ligne("Thêta Import SAS", "Rôle 2026IP00207 · injonction de payer · prévue le 09/03/2026", "IP", "AFaire"),
                Ligne("Iota Études SARL", "Rôle 2026JC00208 · juge commis · prévue le 09/03/2026", "JC", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_IMPLEG", Titre = "Impression légale", Sujet = "décisions d'une audience",
            // Forme Audience (lot 10) : le périmètre de RIG v2 est UNE audience de cabinet (« IdAudience », ou la recherche d'audience) et
            // ses décisions à la minute éditée (OPE_IMPLEG.RequeteSQL_DataDJ, :52-82 ; proc_impleg.md, Détail OPE). Lecteur et geste :
            // LecteurImpressionLegale.cs, EcrivainImpressionLegale.cs -- l'état « rendu avant signature » et l'expertise numérotée sont
            // écrits ; les documents REDA (moteur de RIG v2) ne sont pas produits.
            Forme = FormeEcran.Audience,
            // La sélection en UN geste (lot 16 du plan-5c192605, 20/12/2026) : RIG v2 passe les décisions cochées à une seule demande du
            // processus par audience (OPE_IMPLEG.cs:286-404). Par lot, chaque décision partait seule et recevait sa propre demande.
            ParLot = false,
            Parametres = [Champ.Date("Date de l'audience"), "Chambre"],
            Recherche = "Rechercher une décision, un numéro de rôle, un nom…",
            Criteres = ["Date de l'audience", "Chambre"],
            Valider = "Imprimer la sélection",
            Gestes = ["Imprimer la sélection"],
            Rang = 2,
            Etats = EtatsEcran.Trois("Minute éditée", "Impression légale effectuée", "Décision figée"), // RequeteSQL_DataDJ, :56-66.
            Groupes = ["Décisions de l'audience"],
            Sections =
            [
                Marche("Décisions", "Les décisions prononcées à l'audience dont la minute est éditée (état 3) ou l'impression légale déjà faite (état 4). « Non diffusable » est signalé.", true,
                    "Numéro de minute", "Numéro de répertoire"),
                Marche("Impression", "Une demande d'édition par décision, envoyée en lot à l'éditeur par RIG v2. La décision « révisé à rendre » passe « rendu avant signature ».", true,
                    "Imprimée"),
                Marche("Expertise", "Une décision dont le type porte une mesure liée reçoit son numéro d'expertise (JMEXP) à l'impression.", false,
                    "Numéro d'expertise"),
                Marche("Dépens", "Calcul des dépens en option, fait par RIG v2.", false,
                    "Dépens"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Rôle 2026F00401 · expulsion · minute 2606600011 · Minute éditée", "Décisions de l'audience", "AFaire"),
                Ligne("Bêta Industrie SAS", "Rôle 2026F00402 · expulsion · minute 2606600012 · Impression légale effectuée", "Décisions de l'audience", "EnCours"),
                Ligne("Gamma Conseil SARL", "Rôle 2026F00403 · expertise · minute 2606600013 · Minute éditée", "Décisions de l'audience", "AFaire"),
                Ligne("Delta Transports SAS", "Rôle 2026F00404 · minute 2606600014 · Impression légale effectuée", "Décisions de l'audience", "EnCours"),
                Ligne("Epsilon Habitat SARL", "Rôle 2026F00405 · minute 2606600015 · Minute éditée - ATTENTION - NON DIFFUSABLE", "Décisions de l'audience", "AFaire"),
                Ligne("Zêta Commerce SAS", "Rôle 2026F00406 · minute 2606600016 · Minute éditée", "Décisions de l'audience", "AFaire"),
                Ligne("Êta Boulangerie SARL", "Rôle 2026F00407 · minute 2606600017 · Impression légale effectuée", "Décisions de l'audience", "EnCours"),
                Ligne("Thêta Import SAS", "Rôle 2026F00408 · minute 2606600018 · Minute éditée", "Décisions de l'audience", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_EDT_DIFF", Titre = "Éditions différées", Sujet = "lots d'éditions",
            // fix-ok: constate par le chef du plan sur 8bc0a99 (27/11/2026) -- les descripteurs du lot 10 omettaient des fonctions de RIG v2 :
            // le detail d'un lot ici, les volets Préventions et Mesures des courriers, l'ajout et la suppression d'un destinataire divers.
            // Une ligne par lot d'éditions différées ouvert (MetierEdtDiff.GetLotEdtActifs, :19-24) et, dans « Documents des lots », le
            // détail de chaque lot document par document avec sa case « Ne pas imprimer » (OPE_LISTE_LOT, DataGridViewListeLot ;
            // proc_edt_diff.md, Détail OPE). Lecteur et gestes : LecteurEditionsDifferees.cs, EcrivainEditionsDifferees.cs (lot 10).
            Forme = FormeEcran.File,
            Recherche = "Rechercher un lot, un document, un destinataire…",
            Criteres = ["Date d'ouverture du lot", "Imprimante", "Nombre de documents"],
            // La liste « Imprimante » de la synthèse du lot (ultCOMBO_IMPRIMANTE, OPE_EDT_DIFF_LOT.cs:43 ; lot 10 du plan-0b5d53ce) : une
            // saisie de l'action, écrite par « Choisir l'imprimante » ou à la clôture ; en rouge si le lot n'en a pas.
            Parametres = ["Imprimante"],
            Valider = "Clôturer le lot",
            // Le bouton VALIDER relibellé « Clôturer » (OPE_EDT_DIFF_LOT.cs:26-27) ; la case « Ne pas imprimer » de la grille, cochée ou
            // décochée puis TRAITER (OPE_LISTE_LOT._TraiterEditionsCochees, :53-78) ; la liste des imprimantes de la synthèse ; le bouton
            // « Visualiser » d'un document (DataGridViewListeLot._ColVoirDocuments_ButtonClick, :142-147 ; lot 50 du plan-0b5d53ce) : il
            // n'écrit rien, le document s'ouvre depuis le tableau des éditions du geste.
            Gestes = ["Clôturer le lot", "Ne pas imprimer", "Remettre à l'impression", "Choisir l'imprimante", "Visualiser"],
            Rang = 2,
            // Un document barré reste dans son lot ouvert et se rétablit (OPE_LISTE_LOT._TraiterEditionsCochees, :53-78) : « Ne pas
            // imprimer » est donc EnCours, cochable, et non un état figé (commun.tsx:78) qui ôterait sa case à l'écran.
            Etats =
            [
                .. EtatsEcran.Trois("À clôturer", "Ne pas imprimer", "Clôturé"), new EtatEcran("EnAttente", "Imprimante à choisir", "en-attente"),
            ],
            Groupes = ["Lots ouverts", "Documents des lots"],
            Sections =
            [
                Marche("Imprimante", "Imprimante obligatoire pour clôturer : sans elle, le lot ne se ferme pas. Une imprimante interne d'Amitel est signalée, sans blocage.", true,
                    "Imprimante"),
                Marche("Documents du lot", "Chaque document du lot, avec son destinataire, ses exemplaires, son dossier et sa maquette. « Ne pas imprimer » le barre ; « Remettre à l'impression » le rétablit.", false,
                    "Ne pas imprimer", "Exemplaires"),
                Marche("Clôture", "Se joue sur la ligne du lot : les documents barrés quittent le lot, qui passe prêt à imprimer et disparaît de la liste d'attente.", true,
                    "Date de clôture"),
            ],
            Lignes =
            [
                Ligne("Lot COURRIERS", "12 documents · ouvert le 04/03/2026 · imprimante « Imprimante du 1er étage » · groupe 2026-0101", "Lots ouverts", "AFaire"),
                Ligne("Lot NOTIFICATIONS", "5 documents · 1 à ne pas imprimer · ouvert le 04/03/2026 · imprimante « Imprimante du 2e étage » · groupe 2026-0102", "Lots ouverts", "AFaire"),
                Ligne("Lot RELANCES", "3 documents · ouvert le 05/03/2026 · aucune imprimante choisie · groupe 2026-0103", "Lots ouverts", "EnAttente"),
                Ligne("Lot CONVOCATIONS", "8 documents · ouvert le 05/03/2026 · imprimante « Imprimante de l'accueil » · groupe 2026-0104", "Lots ouverts", "AFaire"),
                Ligne("Lot COPIES", "2 documents · ouvert le 06/03/2026 · aucune imprimante choisie · groupe 2026-0105", "Lots ouverts", "EnAttente"),
                Ligne("Lot GROSSES", "4 documents · ouvert le 06/03/2026 · imprimante « Imprimante du 1er étage » · groupe 2026-0106", "Lots ouverts", "AFaire"),
                Ligne("Notification de jugement", "Lot NOTIFICATIONS · Alpha Services SARL · créé le 04/03/2026 · 1 exemplaire · dossier 2026F00101 · ne pas imprimer", "Documents des lots", "EnCours"),
                Ligne("Convocation à l'audience", "Lot CONVOCATIONS · Bêta Industrie SAS · créé le 05/03/2026 · 2 exemplaires · dossier 2026F00102", "Documents des lots", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_TRANSDOC", Titre = "Documents à transmettre", Sujet = "documents dématérialisés",
            // Forme Référentiel, pas File (lot 11) : la V2 est une grille dont le numéro d'affaire se saisit dans la colonne, puis
            // Actualiser l'enregistre (OPE_LISTE_FLUX_DOC.SauveNumAffaire, :586-622 ; proc_transdoc.md, Détail OPE). Rien d'autre ne
            // s'écrit : ni ajout, ni suppression. Lecteur et geste : LecteurTransmissionDocuments.cs, EcrivainTransmissionDocuments.cs.
            Forme = FormeEcran.Referentiel,
            // Les colonnes de la grille V2 (_InitDGV : colDate, colDemande, colLibelle, colNumRole, colNumeroSIREN, colTypeDocument).
            Colonnes = ["Document", Champ.Date("Reçu le"), "Type de document", "Numéro d'affaire", "SIREN", "Demande"],
            Recherche = "Rechercher un document, un numéro d'affaire, un SIREN…",
            Criteres = ["Tribunal digital", "Coffre-fort numérique", "Numéro d'affaire"],
            Valider = "Enregistrer les modifications",
            Rang = 2,
            Etats = EtatsEcran.Trois("À transmettre", "Numéro saisi", "Enregistré"),
            Groupes = ["Tribunal digital", "Coffre-fort numérique"],
            Sections =
            [
                Marche("Document", "Le document reçu et sa demande ; seul le numéro d'affaire se saisit (la colonne éditable de RIG v2).", true,
                    "Document", Champ.Date("Reçu le"), "Type de document", "Numéro d'affaire", "SIREN", "Demande"),
                Marche("Visualisation", "Voir le document, ou lancer la visualisation judiciaire de son instance ou de sa procédure : RIG v2 n'écrit rien.", false),
            ],
            Lignes =
            [
                Ligne("Document DOC-2026-0101", "Dépôt du 02/03/2026 · KBIS · rôle 2026F00901 · SIREN 900 100 001", "Tribunal digital", "AFaire"),
                Ligne("Document DOC-2026-0102", "Dépôt du 03/03/2026 · acte · rôle 2026F00902", "Tribunal digital", "EnCours"),
                Ligne("Document DOC-2026-0104", "Dépôt du 04/03/2026 · KBIS · numéro à saisir", "Tribunal digital", "AFaire"),
                Ligne("Document DOC-2026-0105", "Dépôt du 05/03/2026 · pièce · à transmettre", "Coffre-fort numérique", "AFaire"),
                Ligne("Document DOC-2026-0106", "Dépôt du 06/03/2026 · pièce · numéro saisi", "Coffre-fort numérique", "EnCours"),
                Ligne("Document DOC-2026-0107", "Dépôt du 09/03/2026 · pièce · à transmettre", "Coffre-fort numérique", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_RETOURLRAR", Titre = "Retours LRAR", Sujet = "retours de recommandés",
            // Forme Opération, pas File (lot 11) : l'écran V2 n'a pas de liste, on scanne UN pli, on choisit sa modalité et sa date,
            // puis l'écran les écrit (ETP_RETOURLRAR_RECEPTION\OPE_RETOURLRAR_RECEPTION.cs, recept :105-157, Reception :705-748).
            // Choisir (le pli, cherché par son code-barre dans la base), Conséquences (la modalité et la date), Confirmer.
            // Lecteur et geste : LecteurRetoursLrar.cs, EcrivainRetoursLrar.cs (lot 11).
            Forme = FormeEcran.Operation,
            Recherche = "Scanner ou saisir le code-barre d'un pli…",
            Criteres = ["Code-barre du pli"],
            Valider = "Enregistrer le retour",
            Rang = 2,
            Etats = EtatsEcran.Trois("À saisir", "Date à saisir", "Retour enregistré"),
            Groupes = ["Reçus", "NPAI, refusés ou incomplets", "Non réclamés", "Non envoyés", "Sans retour"],
            Sections =
            [
                // Les boutons radio de la V2, à leurs libellés (eTypeReceptionLrar, Description), « Réception » par défaut (:56).
                Marche("Retour", "La modalité et la date du retour. Sans date, cocher « Date non renseignée » : la V2 refuse sinon.", true,
                    Champ.Liste("Modalité de retour", "Réception", "NPAI", "Non réclamé", "Pli non envoyé", "Refusé", "Incomplet"),
                    Champ.Date("Date de réception"), Champ.Case("Date non renseignée")),
                Marche("Retour déjà saisi", "Un pli dont le retour est saisi sans date se corrige ici ; la V2 demande alors de confirmer l'écrasement des anciennes données.", false),
                Marche("Remise en émission", "Si la modalité n'est pas à gérer (« Non envoyé »), les demandes d'édition du pli repartent en file d'émission.", false),
            ],
            Lignes =
            [
                Ligne("Pli 2026-LRAR-0101", "Convocation · émis le 02/03/2026 · aucun retour saisi", "Sans retour", "AFaire"),
                Ligne("Pli 2026-LRAR-0102", "Incomplet reçu · date non précisée sur l'imprimé", "NPAI, refusés ou incomplets", "EnCours"),
                Ligne("Pli 2026-LRAR-0103", "Reçu le 04/03/2026", "Reçus", "Validee"),
                Ligne("Pli 2026-LRAR-0104", "NPAI reçu le 05/03/2026", "NPAI, refusés ou incomplets", "Validee"),
                Ligne("Pli 2026-LRAR-0106", "Non réclamé reçu le 06/03/2026", "Non réclamés", "Validee"),
                Ligne("Pli 2026-LRAR-0107", "Non envoyé le 06/03/2026 · demandes d'édition remises en file d'émission", "Non envoyés", "Validee"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

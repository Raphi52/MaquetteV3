namespace RigV3Desktop.Pont.EcransGeneres;

// fix-ok: extension, pas un correctif (lot 28, 05/12/2026) -- cause mesuree : le descripteur n'offrait ni le debiteur hors RCS (PROC_CINS.cs
// nomme le debiteur non repertorie, DebiteurEnd.cs:440-456) ni la commande d'etat d'endettement (OPEG_DEBITEUR.cs:672-680), que l'ecrivain
// portait en « NON REPRIS » ; ajoutes ici, ecrits par EcrivainInscriptionsEndettement.
// LES INSCRIPTIONS D'ENDETTEMENT (plan-0b5d53ce « RIG V3 : tout ce que les greffes faisaient dans leurs procs », lot 13, 03/12/2026) :
// la saisie d'une inscription (CINS) et sa saisie en masse (CINSM), relevees au terrain avec l'injonction de payer
// (docs/reconstruction/operations-terrain.md), sans ecran dans la V3 jusque-la.
//
// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions) : PROC_CINS (PROC_CINS.cs, sa mere
// PROC_INSCRIPTION_GENERIQUE, EtapeRCS\Rig_Etape_Endettement) et PROC_CINSM (PROC_CINSM.cs : une grille d'inscriptions saisies
// chacune par PROC_CINS, le meme creancier, la meme date de travail -- PROC_CINS.cs:57-64, :264-273). La saisie en masse est ici le mode
// « Par lot » de la Saisie (lot 2 du plan) : une ligne par debiteur, son montant et son bien, le type, le creancier et la facturation
// saisis une fois. Ecrivain : Serveur/Socle/EcransGeneres/EcrivainInscriptionsEndettement.cs ; liste :
// LecteurInscriptionsEndettement.cs. Les lignes sont une demonstration ANONYME (noms fictifs).
public sealed class DomaineInscriptions : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_CINS", Titre = "Inscriptions d'endettement", Sujet = "inscriptions d'endettement",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un débiteur, un SIREN, un numéro d'inscription…",
            Criteres = ["Numéro de gestion ou SIREN du débiteur", "Type d'inscription", "Créancier"],
            Valider = "Valider l'inscription", // FORM_CINS : bouton VALIDER, demande validée (PROC_CINS.DoSauveAfterEtape, PROC_CINS.cs:195-263).
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Inscrite"),
                     new EtatEcran("EnAttente", "Réclamation ou attente", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Saisie unitaire", "Saisie en masse"],
            // Par lot (CINSM) : chaque ligne est un debiteur, avec SA creance et SON bien ; le reste se saisit une fois.
            // fix-ok: correction (lot 52, 12/12/2026, refus du chef) -- cause mesurée : la case « Facturer le lot » de la dernière ligne écrivait la facture avant
            // qu'une ligne rouge soit corrigée, qui ne pouvait plus la rejoindre (« déjà facturé »). La facture unique (PROC_CINSM.cs:382-438) se fait désormais
            // à la DERNIÈRE ligne écrite du lot, quand plus aucune n'est à corriger (GesteEcran.FinDuLot) : plus de case, plus de colonne.
            // Le débiteur hors RCS se lit LIGNE PAR LIGNE avec sa case : une case ou un nom saisis en partie commune s'appliqueraient à
            // toutes les lignes, y compris aux débiteurs RCS (qui les refusent, EcrivainInscriptionsEndettement.ChampsDebiteurHorsRcs).
            // fix-ok: correction (lot 52, 12/12/2026) -- cause mesurée sur la copie de dev (capture 22-lot-verifier.png, 1 500 px) : onze colonnes débordaient de la
            // grille, les noms et le montant coupés, la désignation du bien et le résultat hors de vue. Restent les colonnes de chaque ligne ; la forme et l'adresse
            // d'un débiteur hors RCS, rares dans un lot, se saisissent en « Un dossier ».
            ChampsParLigne = ["Débiteur › Numéro de gestion", "Débiteur › SIREN", "Débiteur › Débiteur hors RCS", "Débiteur › Dénomination du débiteur",
                              "Créance › Montant total", "Bien concerné › Désignation du bien"],
            RegleSelon = "Inscription › Type d'inscription",
            Marches =
            [
                Marche("Débiteur", "Le débiteur est l'entreprise d'un dossier RCS : son numéro de gestion, ou son SIREN (le dernier dossier de ce SIREN) ; les deux saisis doivent désigner le même dossier. Sa dénomination, sa forme juridique, son adresse et son SIREN sont repris du registre, comme RIG v2 les reprend d'un débiteur répertorié. Un débiteur hors RCS (sans dossier) : cochez « Débiteur hors RCS », sans numéro de gestion ; saisissez sa dénomination (obligatoire), sa forme, son adresse et son SIREN s'il en a un. Un SIREN déjà répertorié hors RCS reprend cette entreprise. Par lot, la grille porte le numéro de gestion, le SIREN, la case hors RCS et la dénomination ; un débiteur hors RCS dont la forme ou l'adresse est connue se saisit en « Un dossier ».", true,
                    "Numéro de gestion", "SIREN", Champ.Case("Débiteur hors RCS"), "Dénomination du débiteur", "Forme juridique du débiteur",
                    "Adresse du débiteur", "Code postal du débiteur", "Ville du débiteur"),
                // fix-ok: extension (lot 38 du plan-0b5d53ce, 09/12/2026) -- cause mesurée : le lot 28 n'offrait qu'un 2e débiteur et un 2e créancier, en sections
                // fixes ; RIG v2 répète OPEG_DEBITEUR et OPEG_CREANCIER (OPEGS_DEBITEUR, OPEGS_CREANCIER). La répétition passe par une liste de lignes saisies
                // (Champ.ListeEditable, socle du lot 21) : une ligne par débiteur ou créancier d'ordre 2 et suivants, colonnes au mot près de
                // EcrivainInscriptionsEndettement (ColonnesDebiteurs, ColonnesCreanciers).
                Marche("Autres débiteurs", "Facultatif : les débiteurs d'ordre 2 et suivants, une ligne chacun (« Ajouter une ligne »), désignés par un dossier RCS (son " +
                    "numéro de gestion ou son SIREN). Comme le premier, chacun peut avoir sa commande d'état : « Commander l'état » à oui, puis « oui » pour le Kbis " +
                    "ou le certificat de non-faillite, et les types de l'état séparés par des virgules. Ils s'écrivent à la validation seule ; une réclamation ou un " +
                    "refus ne les retient pas.", false,
                    Champ.ListeEditable("Débiteurs d'ordre 2 et suivants", "Numéro de gestion", "SIREN", "Commander l'état", "Joindre un Kbis",
                        "Certificat de non-faillite", "Types de l'état")),
                // La demande posée par le flux RSM d'Infogreffe (DEMAT_RSM) : reprise et validée, ses actes projetés de ses pièces (EcrivainInscriptionsEndettement.
                // LireDemandeRsmAsync ; PROC_CINS._DeduireActesRsmDesPieces).
                Marche("Inscription", "Le type fixe la série du numéro d'inscription, la durée de validité (date de péremption), le renouvellement possible et l'article facturé, d'après les paramètres d'inscription du greffe. La date d'inscription est la date de travail des inscriptions ; une autre date se saisit ici. Un renouvellement, pour une inscription du Trésor (T) seulement, désigne l'inscription du Trésor renouvelée, prise contre le même débiteur, renouvelable et non périmée : elle est radiée, et une mention en marge est posée sur chacune. Une formalité reçue d'Infogreffe par le flux RSM se traite en saisissant le numéro de sa demande : la demande est reprise, ses actes viennent de ses pièces, le compte du déclarant est proposé en client, et la décision (validation, réclamation, mise en attente ou refus, avec un motif « RSM… ») est posée pour être envoyée à Infogreffe. Les inscriptions sur bateau (hypothèques fluviale et maritime, actes sur bateau ou navire) ne sont pas reprises par la V3.", true,
                    (Champ.Liste("Type d'inscription", TypesInscription) with { ListeDeCodes = "typesInscription" }).Requis(), "Date d'inscription", "N° de l'inscription renouvelée",
                    Champ.Texte("Demande reçue par le flux RSM")),
                // fix-ok: cause lue le 03/12/2026 dans RIG v2 -- une réclamation ou un refus ne contrôle pas l'étape de l'inscription
                // (RigAutomate\Etape.Moteur.cs:665-671) : le créancier n'est exigé que pour VALIDER, par l'écrivain (en rouge au retour) ; exigé
                // ici, l'écran bloquait une réclamation sans créancier que RIG v2 accepte.
                Marche("Créancier", "Pour valider l'inscription, le nom du créancier est obligatoire, et son adresse quand le greffe l'exige pour ce type ; une réclamation ou un refus s'en passe. Le domicile élu, s'il est saisi, prend l'adresse du créancier. Sans « Client à facturer », ce premier créancier est proposé en client divers (son nom et son adresse) ; sans créancier, le premier débiteur. En saisie en masse, le créancier est le même pour toutes les inscriptions du lot.", false,
                    // fix-ok: correction (lot 52, 12/12/2026) -- cause lue dans RIG v2 : « RCS (Ville) » est une liste des greffes (ULT_COMBO_CODE_GREFFE,
                    // OPE_CREANCIER.Designer.cs:36, :178-185 ; CODE_GREFFE utilisables en saisie, ULT_COMBO_CODE_GREFFE.cs:9-10) ; le lot 13 attendait un code tapé.
                    "Nom du créancier", "Forme juridique", "SIREN du créancier", Champ.Liste("Ville du RCS", VillesRcs), "Adresse du créancier", "Code postal",
                    "Ville", "Domicile élu"),
                // Les créanciers d'ordre 2 et suivants (RIG v2 : une OPEG_CREANCIER chacun, CREND_NUM_ORDRE 2, 3...), chacun avec son adresse et son domicile élu.
                Marche("Autres créanciers", "Facultatif : les créanciers d'ordre 2 et suivants, une ligne chacun (« Ajouter une ligne ») : son nom (obligatoire), sa forme, " +
                    "son SIREN, la ville de son RCS (le code du greffe, par exemple 7501, ou « 7501 · GTAE Paris »), son adresse avec son code postal et sa ville -- " +
                    "obligatoire quand le greffe l'exige du premier --, son domicile élu. Ils s'écrivent à la validation seule.", false,
                    Champ.ListeEditable("Créanciers d'ordre 2 et suivants", "Nom", "Forme juridique", "SIREN", "Ville du RCS", "Adresse", "Code postal", "Ville",
                        "Domicile élu")),
                Marche("Créance", "Le montant total est obligatoire quand le type l'exige ; il fixe le palier de l'article facturé. La monnaie est l'euro sauf saisie contraire.", false,
                    "Montant total", "Monnaie", "Date d'expiration"),
                Marche("Bien concerné", "Le bien grevé par l'inscription (matériel loué, fonds nanti...). Un nantissement de parts (NP) ne porte que des parts : saisissez-les dans « Parts nanties ».", false,
                    Champ.Zone("Désignation du bien")),
                // Les parts nanties de RIG v2 (OPE_PARTS_NANTIES dans OPEG_BIEN_CONCERNE, un gage G ou un nantissement de parts NP, catégorie de bien 12) : une ligne
                // par société, écrite en BIEN_CONCERNE de catégorie 12 et PARTS_NANTIES (EcrivainInscriptionsEndettement.LirePartsAsync, ColonnesParts).
                Marche("Parts nanties", "Pour un gage (G) ou un nantissement de parts (NP) : une ligne par société dont les parts sont nanties. Son SIREN reprend du " +
                    "registre sa dénomination, sa forme, son adresse et son code greffe (une cellule saisie l'emporte ; sans dossier RCS, saisissez la dénomination). " +
                    "Puis le nombre de parts, leur valeur nominale et leur monnaie (l'euro par défaut), leurs numéros, et « oui » si le créancier est agréé. Le bien " +
                    "s'écrit « Parts sociales de la <forme> <dénomination> » ; d'un NP, chaque débiteur reçoit la première société comme émettrice.", false,
                    Champ.ListeEditable("Sociétés dont les parts sont nanties", "SIREN", "Dénomination", "Forme juridique", "Code greffe", "Nombre de parts",
                        "Valeur nominale", "Monnaie", "Numéros des parts", "Créancier agréé")),
                // L'acte d'endettement (OPE_ACTE_ENDETTEMENT.cs ; écrit par EcrivainInscriptionsEndettement.LireActeAsync) : visible pour un type dont le paramètre
                // EtatActeEnd vaut 1 à 4 ; 3 et 4 admettent plusieurs actes (« Actes suivants », lot 38, colonnes de EcrivainInscriptionsEndettement.ColonnesActes).
                Marche("Acte d'endettement", "L'acte qui fonde l'inscription, à la validation seule. Le code de l'acte est obligatoire pour un type qui l'exige ; " +
                    "il doit être compatible avec le type (table des actes du greffe). Sa date et son auteur sont exigés selon le code. Un type qui admet " +
                    "plusieurs actes les reçoit dans « Actes suivants », une ligne chacun, contrôlée comme le premier (dates en jj/mm/aaaa). " +
                    "Une réclamation, un refus ou une mise en attente ne prend pas l'acte.", false,
                    Champ.Texte("Code de l'acte") with { ListeDeCodes = "actes" }, Champ.Date("Date de l'acte"), Champ.Texte("Auteur de l'acte"), Champ.Texte("Localisation de l'auteur"),
                    Champ.Date("Date d'enregistrement"), Champ.Texte("Lieu d'enregistrement"), Champ.Texte("Réponse à l'impayé"),
                    Champ.Texte("Durée de validité de l'acte"),
                    Champ.ListeEditable("Actes suivants", "Code", "Date", "Auteur", "Localisation", "Date d'enregistrement", "Lieu d'enregistrement",
                        "Réponse à l'impayé", "Durée")),
                // Le warrant de RIG v2 (OPE_WARRANT, la table WARRANT) : l'étape n'apparaît que pour un type à warrant (paramètre du greffe EtatWarrant,
                // OPEG_INSCRIPTION.cs:396) ; écrit par EcrivainInscriptionsEndettement.LireWarrant. Le propriétaire avisé : la section « Acteur avisé » ; le
                // certificat de transfert : l'étape « Éditions » (lot 39) ; l'article du transfert : la formalité MM (lot 52).
                Marche("Warrant", "Pour un type d'inscription à warrant seulement : la qualité du débiteur (propriétaire usufruitier, locataire sans avis ou avec avis " +
                    "au propriétaire). Pour un locataire avec avis : l'avis donné au propriétaire, sa lettre recommandée et son opposition. Le numéro d'ordre de l'avis, " +
                    "la dispense d'escompte, l'acceptation de la garde et l'interdiction d'aliéner les choses fongibles. « Par transfert » : l'inscription initiale " +
                    "(numéro, date, lieu) : un warrant agricole (WA) par transfert est facturé à l'article de la mention en marge (formalité MM). Le propriétaire avisé " +
                    "se saisit dans « Acteur avisé ».", false,
                    Champ.Liste("Qualité du débiteur", "Propriétaire usufruitier", "Locataire sans avis au propriétaire", "Locataire avec avis au propriétaire"),
                    Champ.Case("Propriétaire avisé"), "Date d'envoi de l'avis (LRAR)", "Date d'opposition", Champ.Case("Numéro d'ordre de l'avis attribué"),
                    Champ.Case("Dispense d'escompte"), Champ.Case("Acceptation de la garde"), Champ.Case("Interdiction d'aliéner les choses fongibles"),
                    Champ.Case("Par transfert"), "N° de l'inscription initiale", "Date de l'inscription initiale", "Lieu de l'inscription initiale"),
                // fix-ok: extension (lot 52, 12/12/2026) -- cause lue dans RIG v2 : OPEGS_ACTEUR_INSCRIPTION (visible par le paramètre EtatActIns du type, et pour un
                // warrant seulement d'un locataire avec avis au propriétaire, OPEGS_ACTEUR_INSCRIPTION.cs:44-56) écrit ACTEUR_INSCRIPTION (Inscription.cs:1864-1873) ;
                // le lot 28 le disait non repris. Écrit par EcrivainInscriptionsEndettement.LireActeurAsync, au mot près de ses Champ*Acteur.
                Marche("Acteur avisé", "L'acteur de l'inscription, quand le greffe le prévoit pour ce type (paramètre EtatActIns) : pour un warrant, le propriétaire " +
                    "avisé d'un locataire avec avis. Une personne morale (sa raison sociale, sa forme) ou physique (sa civilité, son nom, ses prénoms, son nom " +
                    "d'usage) ; son SIREN, la ville de son RCS, son adresse, le numéro et la date de son dépôt. À la validation seule.", false,
                    Champ.Liste("Personne", "Personne morale", "Personne physique"), "Raison sociale ou nom", "Forme juridique", "Civilité", "Prénoms",
                    "Nom d'usage", "SIREN", Champ.Liste("Ville du RCS", VillesRcs), "Adresse", "Code postal", "Ville", "Numéro de dépôt", Champ.Date("Date de dépôt")),
                // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : OPEG_INSCRIPTION.Designer.cs:179 (la case « Mention / Commentaire ») ; la mention et le
                // commentaire de l'inscription sont écrits par EcrivainInscriptionsEndettement (MENTION_MARGINALE, FORMALITE_ENDETTEMENT, ZONE_NOTE).
                Marche("Mention et commentaire", "Une mention marginale et un commentaire saisis avec l'inscription, comme RIG v2 (la case « Mention / Commentaire » " +
                    "les affiche). La mention se saisit avec son type (un code de la base du greffe, TYPE_MMA, par exemple ADR) ET son texte ; sa date, vide, est " +
                    "la date de travail des inscriptions. Le commentaire se saisit seul ; « Commentaire publiable » coché, son texte est obligatoire. Nantissement de fonds de commerce (N) : la case « Nantissement " +
                    "judiciaire » pose la mention NJP (son texte par défaut si vous n'en saisissez pas) et la péremption provisoire, comme RIG v2 ; la case et une mention " +
                    "NJP vont ensemble. Un nantissement judiciaire (J) porte la mention NJP d'office.", false,
                    Champ.Case("Mention / Commentaire"), Champ.Case("Nantissement judiciaire"), Champ.Texte("Type de la mention") with { ListeDeCodes = "typesMention" }, "Texte de la mention", "Date de la mention",
                    Champ.Zone("Texte du commentaire"), Champ.Case("Commentaire publiable")),
                // L'etape de RIG v2 (etpFacturation, ETP_FACTU_RCS) ecrite par Serveur/Socle/EcransGeneres/FacturationV2.cs (lot 3), au mot pres.
                // fix-ok: extension (lot 28 du plan-0b5d53ce, 05/12/2026) -- cause mesurée : PROC_CINSM.cs:382-438 écrit UNE facture pour le lot, sur la
                // demande mère ; la V3 la fait à la dernière ligne écrite du lot (GesteEcran.FinDuLot, lot 52).
                // fix-ok: correction (lot 28, 07/12/2026) -- cause mesurée : ETP_FACTU_INS.cs:105-120 propose le créancier en client divers, et le poids d'un S
                // ou d'un T se calcule (PROC_CINS.cs:984-1007) : le texte d'avant disait le contraire. Le client proposé et le poids sont décrits ici.
                Marche("Facturation", "Une inscription validée est facturée. Client à facturer : vide, c'est le premier créancier qui est proposé en client divers (son nom et son adresse, créés à l'écriture), sans créancier le premier débiteur, et pour une formalité RSM le compte de son déclarant ; un abrégé saisi le remplace. Un client proposé sans adresse est refusé : saisissez l'adresse du créancier ou l'abrégé (RIG v2 : ETP_FACTU_INS._SetClientCreancier). Articles : « Vérifier » les calcule comme RIG v2 -- l'article du type et de son palier de montant (renouvellement : l'article de renouvellement), sa composition en lignes « ↳ », et les frais postaux d'envoi des documents (801 pour un crédit-bail ou une location, 802 sinon) quand le greffe les facture pour ce type ou que « Facturer les frais postaux » est coché ; un type S ou T se facture au poids : la V3 calcule son article courrier (deux feuilles et leur enveloppe pour une inscription seule ; par lot, toutes ses inscriptions et sa facture, à sa dernière ligne) ; les éditions demandées (certificat de dépôt : 16-98 ; demande de provision : 801) et les commandes d'état (Kbis, certificat de non-faillite 26-REQUI, types de l'état) -- et les pose ici, modifiables avant « Créer ». Un gage, un nantissement de parts ou un type dont l'article dépend d'un tarif que la V3 n'a pas : saisissez l'article. Encaissement : le mode (ES espèces, CH chèque...), le montant (vide : le total), le titre, la banque, le payeur. Par lot : chaque ligne tarife ses frais sur la demande mère du lot (sans facture) ; la dernière ligne écrite, quand plus aucune n'est à corriger, écrit la facture unique du lot, ses articles regroupés comme RIG v2 (un article par code, sa quantité et le n° de chaque inscription en commentaire ; un seul client, un seul envoi postal). Une ligne rouge corrigée puis revalidée rejoint la même demande mère et la même facture.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), Champ.Case("Facturer les frais postaux"), "Mode de paiement",
                    Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
                // Le tableau des éditions de RIG v2 (PROC_CINS.DoGenererLesDemandesEditions), écrit par Serveur/Socle/EcransGeneres/EditionsRcsV2.cs
                // (lot 4) ; une case « Sans … » par édition, au mot près de EcrivainInscriptionsEndettement.Sans*.
                // Lot 39 : les éditions sur demande (OPEG_EDITIONS), au mot près de EcrivainInscriptionsEndettement.Edition* et SansCertificat*.
                Marche("Éditions", "À la validation, l'inscription met dans la file des éditions de RIG v2, au client facturé : la lettre d'envoi, le récépissé d'inscription et la facture, et le bordereau de numérisation si le greffe l'imprime ; avec une mention, le certificat de mention en marge ; un warrant par transfert, le certificat de transfert (au tribunal). Sur demande, cochez : le certificat INPI, le certificat de dépôt annexé au bordereau (facturé 16-98), la demande de provision (facturée 801 ; pas avec le certificat de mention en marge), la réquisition de mention en marge. Le choix est gardé dans la demande, comme RIG v2. Une réclamation met la lettre de réclamation ; un refus, la lettre de refus, l'imprimé recommandé s'il part en recommandé, et sa facture. Le service d'édition de RIG v2 les produit ; après « Créer », le tableau des éditions reste affiché. Les éditions d'office se retirent par « Sans … ».", false,
                    Champ.Case("Certificat INPI"), Champ.Case("Certificat de dépôt annexé au bordereau"), Champ.Case("Demande de provision"),
                    Champ.Case("Réquisition de mention en marge"), Champ.Case("Sans certificat de mention en marge"), Champ.Case("Sans certificat de transfert de warrant"),
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans récépissé"), Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans facture"),
                    Champ.Case("Sans lettre de réclamation ou de refus"), Champ.Case("Sans lettre recommandée")),
                // La commande d'état d'endettement de RIG v2 (OPEG_DEBITEUR.cs:672-680 : EtatEndettement, Kbis, certificat de non-faillite, types) :
                // écrite à la validation par EcrivainInscriptionsEndettement (COMMANDE_ETAT_ENDETTEMENT, en attente, comme RIG v2 PROC_CINS.cs:288-326).
                Marche("Commande d'état", "Commande, à la validation, le certificat d'endettement du débiteur (son état d'endettement, en attente de traitement comme dans RIG v2) : les cases Kbis et certificat de non-faillite s'y ajoutent. Les types d'inscriptions que l'état porte se saisissent ici ; à défaut, le type de la présente inscription. Sans la case « Commander », rien n'est commandé.", false,
                    Champ.Case("Commander un certificat d'endettement"), Champ.Case("Joindre un Kbis"), Champ.Case("Certificat de non-faillite"),
                    "Types d'inscriptions de l'état"),
                // Les boutons « Réclamer » et « Refuser » de RIG v2 (etpReclamRefus, ETP_RECLAM_REFUS.cs) : ReclamationRefusV2.cs, au mot près ; la case
                // du recommandé (chkLRAR d'OPE_MOTIF_EVT) : EcrivainInscriptionsEndettement.ChampRecommande.
                Marche("Réclamation ou refus", "Décision vide : l'inscription est validée. « Réclamer », « Refuser » ou « Mettre en attente » : le motif (code des motifs du greffe ouverts aux inscriptions, son texte d'office) est obligatoire, le débiteur et le type suffisent ; la demande passe réclamée, refusée ou en attente, et sa lettre part au client à facturer (lettre de réclamation, de refus ou d'attente ; la case « Sans lettre de réclamation ou de refus » la retire). Une réclamation et une mise en attente ne sont pas facturées, ni recommandées. Un refus l'est : en recommandé (case cochée), l'article du refus recommandé et la lettre recommandée avec accusé de réception ; sinon, saisissez ses frais dans « Articles ». La réponse à une réclamation ou à une mise en attente se saisit avec sa date de réception : la demande du débiteur est reprise, validée (ou de nouveau réclamée, mise en attente ou refusée).", false,
                    // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : PROC_CINS.cs:835-841 met la demande en attente (état W) et pose la lettre
                    // LOT2_ATTENTE_INS ; le descripteur ne proposait pas cette décision (« Mettre en attente », le bouton « Attendre » de RIG v2).
                    Champ.Liste("Décision", "Réclamer", "Refuser", "Mettre en attente"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), "Date de réception",
                    Champ.Case("Envoi en recommandé")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL · SIREN 900 400 001", "Location · créancier Banque Exemple · à saisir", "Saisie unitaire", "AFaire"),
                Ligne("Bêta Industrie SAS · SIREN 900 400 002", "Crédit-bail · créancier en cours de saisie", "Saisie unitaire", "EnCours", 0, 1),
                Ligne("Gamma Conseil SARL · SIREN 900 400 003", "Inscription 2026L000101 · inscrite le 12/03/2026", "Saisie unitaire", "Validee", 0, 1, 2, 3, 4),
                Ligne("Delta Transports SAS · SIREN 900 400 004", "Inscription 2026C000201 · inscrite le 12/03/2026", "Saisie en masse", "Validee", 0, 1, 2, 3, 4),
                Ligne("Epsilon Habitat SARL · SIREN 900 400 005", "Inscription 2026C000202 · inscrite le 12/03/2026", "Saisie en masse", "Validee", 0, 1, 2, 3, 4),
                Ligne("Zêta Commerce SAS · SIREN 900 400 006", "Nantissement · réclamation du 10/03/2026", "Saisie unitaire", "EnAttente", 0, 1, 2),
                Ligne("Êta Boulangerie SARL · SIREN 900 400 007", "Privilège du vendeur · refusée le 09/03/2026", "Saisie unitaire", "Rejetee", 0, 1),
            ],
        },
    ];

    /// <summary>Les types d'inscription saisissables (TYPE_INSCRIPTION de RIG_DEV, lue le 03/12/2026 HORS GARDE-FOU : à reconfirmer au lot 17) : « code · libellé » ; l'ecrivain lit le
    /// code. Sans les inscriptions sur bateau (H, Q, SF, SM, JF), que la V3 ne reprend pas (EcrivainInscriptionsEndettement.cs).</summary>
    internal static readonly string[] TypesInscription =
    [
        "A · Nantissement fonds artisanal", "B · Nantissement fonds agricole", "C · Crédit bail", "D · Déclaration de créance",
        "E · Certificat de non paiement", "F · Prêt et délai", "G · Gage sans dépossession", "I · Mesure d'inaliénabilité",
        "J · Nantissement judiciaire", "K · Gage des stocks", "L · Location", "M · Privilège de l'ANAEM", "N · Nantissement fonds de commerce",
        "NP · Nantissements de parts de sociétés", "O · Nantissement outillage", "P · Protêt", "R · Réserve de propriété",
        "S · Sécurité sociale", "SP · Saisie pénale de fonds de commerce", "T · Privilège du trésor", "U · Insalubrité",
        "V · Privilège de vendeur", "W · Warrant", "WA · Warrants agricoles", "X · Proxénétisme", "Y · Nantissement parts sociales SCI",
        "Z · Nantissement judiciaire parts SCI",
    ];

    /// <summary>Les greffes de la liste « Ville du RCS » (RIG v2 : ULT_COMBO_CODE_GREFFE, CODE_GREFFE où R_CODEGREFFE_UTILISABLE_SAISIE = 1, ULT_COMBO_CODE_GREFFE.cs:9-10),
    /// « code · libellé » par libellé : les 155 de la copie de RIG_DEV (rigv3_rep_RIGDEV_v3_20261204_110028, lue le 12/12/2026) ; l'écrivain lit le code et le contrôle
    /// dans la base du greffe (EcrivainInscriptionsEndettement.VilleRcsAsync).</summary>
    internal static readonly string[] VillesRcs =
    [
        "8901 · GTAE Auxerre", "8401 · GTAE Avignon", "7606 · GTAE Le Havre", "7202 · GTAE Le Mans", "8701 · GTAE Limoges", "6901 · GTAE Lyon",
        "1303 · GTAE Marseille", "5402 · GTAE Nancy", "9201 · GTAE Nanterre", "7501 · GTAE Paris", "2202 · GTAE Saint Brieuc",
        "7803 · GTAE Versailles", "4701 · GTC Agen", "1301 · GTC Aix en Provence", "2001 · GTC Ajaccio", "8101 · GTC Albi", "6101 · GTC Alençon",
        "8002 · GTC Amiens", "4901 · GTC Angers", "1601 · GTC Angoulême", "7401 · GTC Annecy", "0601 · GTC Antibes", "6201 · GTC Arras",
        "0702 · GTC Aubenas", "3201 · GTC Auch", "1501 · GTC Aurillac", "5501 · GTC Bar le Duc", "2002 · GTC Bastia", "6401 · GTC Bayonne",
        "6001 · GTC Beauvais", "9001 · GTC Belfort", "2401 · GTC Bergerac", "2701 · gtc bernay", "2501 · GTC Besançon", "3402 · GTC Béziers",
        "4101 · GTC Blois", "9301 · GTC Bobigny", "3302 · GTC Bordeaux", "6202 · GTC Boulogne sur Mer", "0101 · GTC Bourg en Bresse",
        "1801 · GTC Bourges", "2901 · GTC Brest", "1901 · GTC Brive la Gaillarde", "1402 · GTC Caen", "4601 · GTC Cahors", "0602 · GTC Cannes",
        "1101 · GTC Carcassonne", "8102 · GTC Castres", "7102 · GTC Chalon sur Saône", "5101 · GTC Châlons en Champagne", "7301 · GTC Chambéry",
        "2801 · GTC Chartres", "2883 · GTC Chartres", "3601 · GTC Châteauroux", "5201 · GTC Chaumont", "5001 · GTC Cherbourg",
        "6303 · GTC Clermont Ferrand", "6002 · GTC Compiegne", "5002 · GTC Coutances", "9401 · GTC Créteil", "0301 · GTC Cusset", "4001 · GTC Dax",
        "9995 · GTC DEV", "7601 · GTC Dieppe", "2104 · GTC Dijon", "5952 · GTC Douai", "8302 · GTC Draguignan", "5902 · GTC Dunkerque",
        "8801 · GTC Epinal", "2702 · GTC Evreux", "9101 · GTC Evry", "0901 · GTC Foix", "8303 · GTC Fréjus", "0501 · GTC Gap", "0603 · GTC Grasse",
        "3801 · GTC Grenoble", "2301 · GTC Guéret", "8501 · GTC La Roche sur Yon", "1704 · GTC La Rochelle", "5301 · GTC Laval",
        "4302 · GTC Le Puy en Velay", "3303 · GTC Libourne", "5910 · GTC Lille Métropole", "1407 · GTC Lisieux", "3902 · GTC Lons le Saunier",
        "5601 · GTC Lorient", "7106 · GTC Mâcon", "0401 · GTC Manosque", "7701 · GTC Meaux", "7702 · GTC Melun", "4801 · GTC Mende",
        "4002 · GTC Mont de Marsan", "8201 · GTC Montauban", "0303 · GTC Montluçon", "3405 · GTC Montpellier", "4401 · GTC Nantes",
        "1104 · GTC Narbonne", "5802 · GTC Nevers", "0605 · GTC Nice", "3003 · GTC Nîmes", "7901 · GTC Niort", "4502 · GTC Orléans",
        "6403 · GTC Pau", "2402 · GTC Périgueux", "6601 · GTC Perpignan", "8602 · GTC Poitiers", "9501 · GTC Pontoise", "2903 · GTC Quimper",
        "9999 · GTC RECETTE", "5103 · GTC Reims", "3501 · GTC Rennes", "4201 · GTC Roanne", "1203 · GTC Rodez", "2602 · GTC Romans",
        "7608 · GTC Rouen", "4202 · GTC Saint Etienne", "3502 · GTC Saint Malo", "4402 · GTC Saint Nazaire", "0202 · GTC Saint Quentin",
        "1708 · GTC Saintes", "1304 · GTC Salon de Provence", "0802 · GTC Sedan", "8903 · GTC Sens", "0203 · GTC Soissons", "1305 · GTC Tarascon",
        "6502 · GTC Tarbes", "7402 · GTC Thonon", "8305 · GTC Toulon", "3102 · GTC Toulouse", "3701 · GTC Tours", "1001 · GTC Troyes",
        "5401 · GTC Val de Briey", "5906 · GTC Valenciennes", "5602 · GTC Vannes", "7001 · GTC Vesoul", "3802 · GTC Vienne",
        "6903 · GTC Villefranche-Tarare", "6851 · GTJ Colmar", "5751 · GTJ Metz", "6852 · GTJ Mulhouse", "5752 · GTJ Sarreguemines",
        "6751 · GTJ Saverne", "6752 · GTJ Strasbourg", "5753 · GTJ Thionville", "9711 · GTMC Basse-Terre", "9731 · GTMC Cayenne",
        "9721 · GTMC Fort de France", "9761 · GTMC Mamoudzou", "9881 · GTMC Nouméa", "9871 · GTMC Papeete", "9712 · GTMC Pointe à Pitre",
        "9741 · GTMC Saint-Denis de La Réunion", "9742 · GTMC Saint-Pierre de La Réunion", "9861 · GTPI Mata-Utu",
        "9751 · GTPI Saint-Pierre et Miquelon",
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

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
            // Le débiteur hors RCS se lit LIGNE PAR LIGNE avec sa case : une case ou un nom saisis en partie commune s'appliqueraient à
            // toutes les lignes, y compris aux débiteurs RCS (qui les refusent, EcrivainInscriptionsEndettement.ChampsDebiteurHorsRcs).
            ChampsParLigne = ["Débiteur › Numéro de gestion", "Débiteur › SIREN", "Débiteur › Débiteur hors RCS", "Débiteur › Dénomination du débiteur",
                              "Débiteur › Forme juridique du débiteur", "Débiteur › Adresse du débiteur", "Débiteur › Code postal du débiteur",
                              "Débiteur › Ville du débiteur", "Créance › Montant total", "Bien concerné › Désignation du bien"],
            Marches =
            [
                Marche("Débiteur", "Le débiteur est l'entreprise d'un dossier RCS : son numéro de gestion, ou son SIREN (le dernier dossier de ce SIREN) ; les deux saisis doivent désigner le même dossier. Sa dénomination, sa forme juridique, son adresse et son SIREN sont repris du registre, comme RIG v2 les reprend d'un débiteur répertorié. Un débiteur hors RCS (sans dossier) : cochez « Débiteur hors RCS », sans numéro de gestion ; saisissez sa dénomination (obligatoire), sa forme, son adresse et son SIREN s'il en a un. Un SIREN déjà répertorié hors RCS reprend cette entreprise.", true,
                    "Numéro de gestion", "SIREN", Champ.Case("Débiteur hors RCS"), "Dénomination du débiteur", "Forme juridique du débiteur",
                    "Adresse du débiteur", "Code postal du débiteur", "Ville du débiteur"),
                // Le deuxième débiteur (lot 28 du plan-0b5d53ce, 07/12/2026 ; RIG v2 tient une liste de débiteurs, PROC_CINS.cs:293-311) : un dossier RCS, saisi
                // pour la validation seule. Un troisième débiteur, et la commande d'état de chacun, ne sont pas repris (lot 38 du plan).
                Marche("Deuxième débiteur", "Facultatif : une inscription à deux débiteurs, désignés chacun par un dossier RCS (son numéro de gestion ou son SIREN). " +
                    "Il s'écrit à la validation seule ; une réclamation ou un refus ne le retient pas. Un troisième débiteur n'est pas repris par la V3.", false,
                    "Numéro de gestion du deuxième débiteur", "SIREN du deuxième débiteur"),
                Marche("Inscription", "Le type fixe la série du numéro d'inscription, la durée de validité (date de péremption), le renouvellement possible et l'article facturé, d'après les paramètres d'inscription du greffe. La date d'inscription est la date de travail des inscriptions ; une autre date se saisit ici. Un renouvellement, pour une inscription du Trésor (T) seulement, désigne l'inscription du Trésor renouvelée, prise contre le même débiteur, renouvelable et non périmée : elle est radiée, et une mention en marge est posée sur chacune. Les inscriptions sur bateau (hypothèques fluviale et maritime, actes sur bateau ou navire) ne sont pas reprises par la V3.", true,
                    Champ.Liste("Type d'inscription", TypesInscription).Requis(), "Date d'inscription", "N° de l'inscription renouvelée"),
                // fix-ok: cause lue le 03/12/2026 dans RIG v2 -- une réclamation ou un refus ne contrôle pas l'étape de l'inscription
                // (RigAutomate\Etape.Moteur.cs:665-671) : le créancier n'est exigé que pour VALIDER, par l'écrivain (en rouge au retour) ; exigé
                // ici, l'écran bloquait une réclamation sans créancier que RIG v2 accepte.
                Marche("Créancier", "Pour valider l'inscription, le nom du créancier est obligatoire, et son adresse quand le greffe l'exige pour ce type ; une réclamation ou un refus s'en passe. Le domicile élu, s'il est saisi, prend l'adresse du créancier. En saisie en masse, le créancier est le même pour toutes les inscriptions du lot.", false,
                    "Nom du créancier", "Forme juridique", "SIREN du créancier", "Ville du RCS", "Adresse du créancier", "Code postal", "Ville", "Domicile élu"),
                // Un SECOND créancier de l'inscription (RIG v2 : une ligne CREANCIER de plus, son ordre 2, PROC_CINS). Au-delà, RIG v2.
                Marche("Deuxième créancier", "Un second créancier de l'inscription : son nom, et son SIREN s'il en a un. Son adresse, et un troisième créancier ou plus, ne se saisissent pas encore ici : RIG v2.", false,
                    "Nom du 2e créancier", "SIREN du 2e créancier"),
                Marche("Créance", "Le montant total est obligatoire quand le type l'exige ; il fixe le palier de l'article facturé. La monnaie est l'euro sauf saisie contraire.", false,
                    "Montant total", "Monnaie", "Date d'expiration"),
                Marche("Bien concerné", "Le bien grevé par l'inscription (matériel loué, fonds nanti...).", false,
                    Champ.Zone("Désignation du bien")),
                // L'acte d'endettement (OPE_ACTE_ENDETTEMENT.cs ; écrit par EcrivainInscriptionsEndettement.LireActeAsync) : visible pour un type dont le paramètre
                // EtatActeEnd vaut 1 à 4. Un seul acte : les actes multiples (cardinalité 3 et 4) restent au lot 38 du plan.
                Marche("Acte d'endettement", "L'acte qui fonde l'inscription, à la validation seule. Le code de l'acte est obligatoire pour un type qui l'exige ; " +
                    "il doit être compatible avec le type (table des actes du greffe). Sa date et son auteur sont exigés selon le code. " +
                    "Une réclamation, un refus ou une mise en attente ne prend pas l'acte.", false,
                    Champ.Texte("Code de l'acte"), Champ.Date("Date de l'acte"), Champ.Texte("Auteur de l'acte"), Champ.Texte("Localisation de l'auteur"),
                    Champ.Date("Date d'enregistrement"), Champ.Texte("Lieu d'enregistrement"), Champ.Texte("Réponse à l'impayé"),
                    Champ.Texte("Durée de validité de l'acte")),
                // Le warrant de RIG v2 (OPE_WARRANT, la table WARRANT) : l'étape n'apparaît que pour un type à warrant (paramètre du greffe EtatWarrant,
                // OPEG_INSCRIPTION.cs:396) ; écrit par EcrivainInscriptionsEndettement.LireWarrant. Non repris : le propriétaire avisé (l'acteur,
                // OPEGS_ACTEUR_INSCRIPTION.cs:36-60), le certificat de transfert (OPEG_EDITIONS.cs:82-88) et l'article du transfert (formalité MM).
                Marche("Warrant", "Pour un type d'inscription à warrant seulement : la qualité du débiteur (propriétaire usufruitier, locataire sans avis ou avec avis " +
                    "au propriétaire). Pour un locataire avec avis : l'avis donné au propriétaire, sa lettre recommandée et son opposition. Le numéro d'ordre de l'avis, " +
                    "la dispense d'escompte, l'acceptation de la garde et l'interdiction d'aliéner les choses fongibles. « Par transfert » : l'inscription initiale " +
                    "(numéro, date, lieu). Le propriétaire avisé lui-même, le certificat de transfert et l'article du transfert ne sont pas repris par la V3.", false,
                    Champ.Liste("Qualité du débiteur", "Propriétaire usufruitier", "Locataire sans avis au propriétaire", "Locataire avec avis au propriétaire"),
                    Champ.Case("Propriétaire avisé"), "Date d'envoi de l'avis (LRAR)", "Date d'opposition", Champ.Case("Numéro d'ordre de l'avis attribué"),
                    Champ.Case("Dispense d'escompte"), Champ.Case("Acceptation de la garde"), Champ.Case("Interdiction d'aliéner les choses fongibles"),
                    Champ.Case("Par transfert"), "N° de l'inscription initiale", "Date de l'inscription initiale", "Lieu de l'inscription initiale"),
                // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : OPEG_INSCRIPTION.Designer.cs:179 (la case « Mention / Commentaire ») ; la mention et le
                // commentaire de l'inscription sont écrits par EcrivainInscriptionsEndettement (MENTION_MARGINALE, FORMALITE_ENDETTEMENT, ZONE_NOTE).
                Marche("Mention et commentaire", "Une mention marginale et un commentaire saisis avec l'inscription, comme RIG v2 (la case « Mention / Commentaire » " +
                    "les affiche). La mention se saisit avec son type (un code de la base du greffe, TYPE_MMA, par exemple ADR) ET son texte ; sa date, vide, est " +
                    "la date de travail des inscriptions. Le commentaire se saisit seul, non publiable. Un nantissement judiciaire (NJP, NJD) n'est pas repris ici : " +
                    "il change la date de péremption (lot 39 du plan). Le commentaire publiable n'est pas repris.", false,
                    Champ.Case("Mention / Commentaire"), "Type de la mention", "Texte de la mention", "Date de la mention", Champ.Zone("Texte du commentaire")),
                // L'etape de RIG v2 (etpFacturation, ETP_FACTU_RCS) ecrite par Serveur/Socle/EcransGeneres/FacturationV2.cs (lot 3), au mot pres.
                // fix-ok: extension (lot 28 du plan-0b5d53ce, 05/12/2026) -- cause mesurée : PROC_CINSM.cs:382-438 écrit UNE facture pour le lot, sur la
                // demande mère ; la V3 ne disposait d'aucune case de fin de lot (une transaction par ligne) : « Facturer le lot » la porte, sur la dernière ligne.
                // fix-ok: correction (lot 28, 07/12/2026) -- cause mesurée : ETP_FACTU_INS.cs:105-120 propose le créancier en client divers, et le poids d'un S
                // ou d'un T se calcule (PROC_CINS.cs:984-1007) : le texte d'avant disait le contraire. Le client proposé et le poids sont décrits ici.
                Marche("Facturation", "Une inscription validée est facturée. Client à facturer : vide, c'est le créancier qui est proposé en client divers (son nom et son adresse, créés à l'écriture) ; un abrégé saisi le remplace. Sans adresse de créancier, saisissez l'abrégé (RIG v2 : ETP_FACTU_INS._SetClientCreancier). Articles : « Vérifier » les calcule comme RIG v2 -- l'article du type et de son palier de montant (renouvellement : l'article de renouvellement), sa composition en lignes « ↳ », et les frais postaux d'envoi des documents (801 pour un crédit-bail ou une location, 802 sinon) quand le greffe les facture pour ce type ou que « Facturer les frais postaux » est coché ; un type S ou T se facture au poids : la V3 calcule son article courrier pour une inscription seule (deux feuilles et leur enveloppe) ; par lot, saisissez-le -- et les pose ici, modifiables avant « Créer ». Un gage, un nantissement de parts ou un type dont l'article dépend d'un tarif que la V3 n'a pas : saisissez l'article. Encaissement : le mode (ES espèces, CH chèque...), le montant (vide : le total), le titre, la banque, le payeur. Par lot : chaque ligne tarife ses frais sur la demande mère du lot (sans facture) ; la case « Facturer le lot » de la DERNIÈRE ligne écrit la facture unique du lot (un seul client, un seul envoi postal ; une ligne qui arrive après la facture est refusée).", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), Champ.Case("Facturer les frais postaux"), Champ.Case("Facturer le lot"), "Mode de paiement",
                    Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
                // Le tableau des éditions de RIG v2 (PROC_CINS.DoGenererLesDemandesEditions), écrit par Serveur/Socle/EcransGeneres/EditionsRcsV2.cs
                // (lot 4) ; une case « Sans … » par édition, au mot près de EcrivainInscriptionsEndettement.Sans*.
                Marche("Éditions", "À la validation, l'inscription met dans la file des éditions de RIG v2, au client facturé : la lettre d'envoi, le récépissé d'inscription et la facture, et le bordereau de numérisation si le greffe l'imprime. Une réclamation met la lettre de réclamation ; un refus, la lettre de refus, l'imprimé recommandé s'il part en recommandé, et sa facture. Le service d'édition de RIG v2 les produit ; après « Créer », le tableau des éditions reste affiché. Toutes sont produites d'office ; cochez « Sans … » pour en retirer une.", false,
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

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

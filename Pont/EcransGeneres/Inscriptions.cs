namespace RigV3Desktop.Pont.EcransGeneres;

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
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("MisEnAttente", "En attente", "en-attente"),
                     new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Saisie unitaire", "Saisie en masse"],
            // Par lot (CINSM) : chaque ligne est un debiteur, avec SA creance et SON bien ; le reste se saisit une fois.
            ChampsParLigne = ["Débiteur › Numéro de gestion", "Débiteur › SIREN", "Créance › Montant total", "Bien concerné › Désignation du bien"],
            Marches =
            [
                // fix-ok: extension (lot 28) -- cause mesuree : l'etape Debiteur n'avait aucun champ pour un non-inscrit (v2.NON_INSCRIT,
                // OPEG_DEBITEUR.cs:594-601) et la decision n'offrait pas « Mettre en attente » (PROC_INSCRIPTION_GENERIQUE.cs:835-839) : l'ecrivain les lit.
                Marche("Débiteur", "Le débiteur est l'entreprise d'un dossier RCS : son numéro de gestion, ou son SIREN (le dernier dossier de ce SIREN) ; les deux saisis doivent désigner le même dossier. Sa dénomination, sa forme juridique, son adresse et son SIREN sont repris du registre, comme RIG v2 les reprend d'un débiteur répertorié. Un débiteur hors RCS (sans dossier) se désigne seul par le numéro de son NON-INSCRIT, déjà en base : sa dénomination, son adresse et son SIREN sont repris de cette fiche. On ne crée pas de non-inscrit depuis une inscription (RIG v2 non plus : il le choisit parmi ceux de la base).", true,
                    "Numéro de gestion", "SIREN", "Numéro de non-inscrit (hors RCS)"),
                // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree : l'ecrivain n'ecrivait qu'un DEBITEUR_END (ordre 1) et l'etape Debiteur
                // n'avait aucun champ pour un second debiteur ; RIG v2 tient une liste de debiteurs (DBEND_NUM_ORDRE). Facultatif, a la validation seule.
                Marche("Deuxième débiteur", "Facultatif : une inscription à plusieurs débiteurs. Il se désigne comme le premier : son numéro de gestion ou son SIREN (un dossier RCS), ou le numéro de son non-inscrit (hors RCS). Il s'écrit à la validation seule ; une réclamation ou un refus ne le retient pas. Un troisième débiteur n'est pas repris par la V3, et la commande d'état d'endettement ne vaut que pour le premier débiteur.", false,
                    "Numéro de gestion du deuxième débiteur", "SIREN du deuxième débiteur", "Numéro de non-inscrit du deuxième débiteur (hors RCS)"),
                Marche("Inscription", "Le type fixe la série du numéro d'inscription, la durée de validité (date de péremption), le renouvellement possible et l'article facturé, d'après les paramètres d'inscription du greffe. La date d'inscription est la date de travail des inscriptions ; une autre date se saisit ici. Un renouvellement, pour une inscription du Trésor (T) seulement, désigne l'inscription du Trésor renouvelée, prise contre le même débiteur, renouvelable et non périmée : elle est radiée, et une mention en marge est posée sur chacune. Les inscriptions sur bateau (hypothèques fluviale et maritime, actes sur bateau ou navire) ne sont pas reprises par la V3.", true,
                    Champ.Liste("Type d'inscription", TypesInscription).Requis(), "Date d'inscription", "N° de l'inscription renouvelée"),
                // fix-ok: cause lue le 03/12/2026 dans RIG v2 -- une réclamation ou un refus ne contrôle pas l'étape de l'inscription
                // (RigAutomate\Etape.Moteur.cs:665-671) : le créancier n'est exigé que pour VALIDER, par l'écrivain (en rouge au retour) ; exigé
                // ici, l'écran bloquait une réclamation sans créancier que RIG v2 accepte.
                Marche("Créancier", "Pour valider l'inscription, le nom du créancier est obligatoire, et son adresse quand le greffe l'exige pour ce type ; une réclamation ou un refus s'en passe. Le domicile élu, s'il est saisi, prend l'adresse du créancier. En saisie en masse, le créancier est le même pour toutes les inscriptions du lot.", false,
                    "Nom du créancier", "Forme juridique", "SIREN du créancier", "Ville du RCS", "Adresse du créancier", "Code postal", "Ville", "Domicile élu"),
                // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree : la V3 n'ecrivait qu'un CREANCIER (ordre 1) ; RIG v2 tient une liste de
                // creanciers triee par CREND_NUM_ORDRE (Outils\DLL\RigMetier\Inscription\Inscription.cs:618-631). Un deuxieme creancier, facultatif.
                // Le deuxième créancier (ordre 2) : facultatif. Ses champs ne s'affichent qu'avec la case « Ajouter un deuxième créancier » (VisibleSi) ; cochée, son nom est
                // exigé (Obligatoire) : sans case, un nom vide ne bloque rien. Décision de l'écran, pas de RIG v2 (sa grille n'a pas de case) ; l'écrivain refuse la case sans nom.
                Marche("Deuxième créancier", "Facultatif : une inscription à deux créanciers. Cochez « Ajouter un deuxième créancier » : le nom est alors obligatoire ; son adresse, si le greffe l'exige pour ce type, se saisit comme celle du premier. Un troisième créancier n'est pas repris par la V3.", false,
                    Champ.Case("Ajouter un deuxième créancier"),
                    new ChampEcran("Nom du deuxième créancier") { Obligatoire = true, VisibleSi = "Ajouter un deuxième créancier" },
                    new ChampEcran("Forme juridique du deuxième créancier") { VisibleSi = "Ajouter un deuxième créancier" },
                    new ChampEcran("SIREN du deuxième créancier") { VisibleSi = "Ajouter un deuxième créancier" },
                    new ChampEcran("Adresse du deuxième créancier") { VisibleSi = "Ajouter un deuxième créancier" },
                    new ChampEcran("Code postal du deuxième créancier") { VisibleSi = "Ajouter un deuxième créancier" },
                    new ChampEcran("Ville du deuxième créancier") { VisibleSi = "Ajouter un deuxième créancier" }),
                Marche("Créance", "Le montant total est obligatoire quand le type l'exige ; il fixe le palier de l'article facturé. La monnaie est l'euro sauf saisie contraire.", false,
                    "Montant total", "Monnaie", "Date d'expiration"),
                Marche("Bien concerné", "Le bien grevé par l'inscription (matériel loué, fonds nanti...).", false,
                    Champ.Zone("Désignation du bien")),
                // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : grep de ACTE_ENDETTEMENT dans l'écrivain (aucune écriture) et dans le descripteur (aucun
                // champ d'acte) ; RIG v2 écrit l'acte de l'inscription (OPE_ACTE_ENDETTEMENT.cs), critère « acte d'endettement » du lot non couvert.
                // L'acte d'endettement (OPE_ACTE_ENDETTEMENT.cs, table ACTE_ENDETTEMENT) : un seul acte par inscription. Visible pour un type dont le paramètre
                // EtatActeEnd le prend (1 à 4) ; obligatoire pour 1 et 3 (VisibleObligatoire). Le code se choisit parmi les actes compatibles avec le type
                // (CODE_ACTE_END joint à COMPATIBILITE_TYPEINS_ACTEEND, ULT_COMBO_ACTE_ENDETTEMENT.cs) ; le code exige la date (R_CODEACTEEN_DATE_PIECE_OBLIG) et
                // l'auteur selon la compatibilité (CPBTA_COMPATIBLE_AUTEUR). L'acte projeté d'une pièce du flux RSM (PROC_CINS.cs:342-550) ne se saisit pas ici.
                Marche("Acte d'endettement", "L'acte qui fonde l'inscription, à la validation seule. Le code de l'acte est obligatoire pour un type qui l'exige ; " +
                    "il doit être compatible avec le type (table des actes du greffe). Sa date et son auteur sont exigés selon le code. " +
                    "Pour un type E ou P, la durée de validité part de la date de l'acte. Une réclamation, un refus ou une mise en attente ne prend pas l'acte.", false,
                    Champ.Texte("Code de l'acte"), Champ.Date("Date de l'acte"), Champ.Texte("Auteur de l'acte"), Champ.Texte("Localisation de l'auteur"),
                    Champ.Date("Date d'enregistrement"), Champ.Texte("Lieu d'enregistrement"), Champ.Texte("Réponse à l'impayé"),
                    Champ.Texte("Durée de validité de l'acte")),
                // fix-ok: extension (lot 28, 04/12/2026) -- cause mesuree au banc (tests.ps1 EcransGeneresBaseCheck, code 1 : PROC_CINS blocs 27 à 32 et
                // Apres blocs 9 et 10) : la V3 n'avait aucun champ du warrant (table WARRANT, OPE_WARRANT.cs de RIG v2) ; une saisie W était acceptée sans
                // rien écrire du warrant. Les cases et dates ne se saisissent que pour un type de warrant : l'écrivain le contrôle (EcrivainInscriptionsEndettement).
                Marche("Warrant", "Pour un warrant (types W et WA : la fiche de RIG v2 ne l'affiche que pour les types dont le paramètre EtatWarrant est saisi). " +
                    "La qualité du débiteur. Un locataire avec avis au propriétaire exige son propriétaire avisé, acteur de l'inscription que la V3 ne reprend pas : " +
                    "ce cas se refuse en rouge, et se saisit dans RIG v2. Le propriétaire avisé et les dates d'envoi du LRAR et d'opposition ne se saisissent que " +
                    "pour un locataire avec avis. La garde, l'interdiction d'aliéner et le numéro d'ordre s'écrivent avec le warrant. Un transfert d'un warrant pris " +
                    "ailleurs saisit l'inscription initiale ; son article (formalité MM, table commune RIG_PARAMETRE non reprise) se saisit dans « Articles ». " +
                    "Ces champs ne se saisissent que pour un warrant, et qu'à la validation de l'inscription.", false,
                    Champ.Liste("Qualité du débiteur", "Propriétaire usufruitier", "Locataire sans avis au propriétaire", "Locataire avec avis au propriétaire"),
                    Champ.Case("Dispense à escompteur"), Champ.Case("Propriétaire avisé"), "Date d'envoi du LRAR", "Date d'opposition",
                    Champ.Case("Acceptation de la garde des objets engagés"), Champ.Case("Interdiction d'aliéner les choses fongibles"),
                    Champ.Case("Numéro d'ordre attribué à la lettre d'avis"), Champ.Case("Par transfert d'un warrant pris ailleurs"),
                    new ChampEcran("N° de l'inscription initiale") { VisibleSi = "Par transfert d'un warrant pris ailleurs" },
                    new ChampEcran("Date de l'inscription initiale") { VisibleSi = "Par transfert d'un warrant pris ailleurs" },
                    new ChampEcran("Lieu de l'inscription initiale") { VisibleSi = "Par transfert d'un warrant pris ailleurs" }),
                // L'etape de RIG v2 (etpFacturation, ETP_FACTU_RCS) ecrite par Serveur/Socle/EcransGeneres/FacturationV2.cs (lot 3), au mot pres.
                // Le commentaire de RIG v2 (OPEGS_COMMENTAIRE ; OPE_COMMENTAIRE.cs:34-35) : une note de l'inscription, écrite à sa validation ; « Publiable » oblige le texte.
                Marche("Commentaire", "Un commentaire de l'inscription, enregistré à la validation avec sa date de travail. Publiable : le texte est obligatoire. Il ne s'enregistre pas avec une réclamation, un refus ou une mise en attente.", false,
                    Champ.Zone("Texte du commentaire"), Champ.Case("Publiable")),
                // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : grep de MENTION_MARGINALE dans EcrivainInscriptionsEndettement.cs ne trouve que la mention
                // de renouvellement (REN1/REN2) ; le descripteur n'a aucun champ de mention saisie. Critère « warrant saisi avec ses mentions » non couvert.
                // La mention marginale saisie avec l'inscription (OPEGS_MENTION_MARGINALE ; OPE_MENTION_MARGINALE.cs : le type, le texte, la date, par défaut
                // la date de travail). Cochée, le type et le texte sont obligatoires (OPE_MENTION_MARGINALE.Designer.cs:85, :97) ; ses champs ne se lisent
                // que cochés (VisibleSi) et la case seule est refusée sans eux. Comme le commentaire, elle ne s'enregistre qu'à la validation.
                Marche("Mention marginale", "Une mention en marge de l'inscription, enregistrée à la validation avec son numéro de registre. Cochez « Ajouter une mention marginale » : " +
                    "le type (code de la table des mentions du greffe, TYPE_MMA) et le texte sont alors obligatoires ; la date, si elle est vide, est la date de travail. " +
                    "« Ne pas éditer dans le certificat » l'exclut du certificat de mention en marge. Une réclamation, un refus ou une mise en attente ne la prend pas.", false,
                    Champ.Case("Ajouter une mention marginale"),
                    Champ.Requis("Type de mention") with { VisibleSi = "Ajouter une mention marginale" },
                    Champ.Zone("Texte de la mention").Requis() with { VisibleSi = "Ajouter une mention marginale" },
                    Champ.Date("Date de la mention") with { VisibleSi = "Ajouter une mention marginale" },
                    Champ.Case("Ne pas éditer dans le certificat") with { VisibleSi = "Ajouter une mention marginale" }),
                Marche("Facturation", "Une inscription validée est facturée. Client à facturer : vide, c'est le créancier qui est proposé en client divers (son nom et son adresse, créés à l'écriture) ; un abrégé saisi le remplace. Sans adresse de créancier, saisissez l'abrégé. Articles : « Vérifier » les calcule comme RIG v2 -- l'article du type et de son palier de montant (renouvellement : l'article de renouvellement), sa composition en lignes « ↳ », et les frais postaux d'envoi des documents (801 pour un crédit-bail ou une location, 802 sinon) quand le greffe les facture pour ce type ou que « Facturer les frais postaux » est coché -- et les pose ici, modifiables avant « Créer ». Un gage, un nantissement de parts ou un type dont l'article dépend d'un tarif que la V3 n'a pas : saisissez l'article. Encaissement : le mode (ES espèces, CH chèque...), le montant (vide : le total), le titre, la banque, le payeur.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), Champ.Case("Facturer les frais postaux"), "Mode de paiement",
                    Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
                // Le tableau des éditions de RIG v2 (PROC_CINS.DoGenererLesDemandesEditions), écrit par Serveur/Socle/EcransGeneres/EditionsRcsV2.cs
                // (lot 4) ; une case « Sans … » par édition, au mot près de EcrivainInscriptionsEndettement.Sans*.
                Marche("Éditions", "À la validation, l'inscription met dans la file des éditions de RIG v2, au client facturé : la lettre d'envoi, le récépissé d'inscription et la facture, et le bordereau de numérisation si le greffe l'imprime. Une réclamation met la lettre de réclamation ; un refus, la lettre de refus, l'imprimé recommandé s'il part en recommandé, et sa facture. Le service d'édition de RIG v2 les produit ; après « Créer », le tableau des éditions reste affiché. Toutes sont produites d'office ; cochez « Sans … » pour en retirer une. Commande d'état d'endettement : cochée à la validation, elle met l'état " +
                    "du débiteur en attente au service des états de RIG v2, pour les types saisis (« C, L » : au moins un) ; le Kbis s'y joint, sauf pour un non-inscrit. " +
                    "Le deuxième débiteur se commande par sa propre case (RIG v2 commande par débiteur) : mêmes types, même Kbis, et il faut un deuxième débiteur saisi. " + "Le certificat de non-faillite se coche sous l'état (« Certificat de non-faillite », et celui du deuxième débiteur) : il ne se commande qu'à la validation, et une procédure collective ou une mention peut le bloquer.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans récépissé"), Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans facture"),
                    Champ.Case("Sans lettre de réclamation ou de refus"), Champ.Case("Sans lettre recommandée"),
                    Champ.Case("Commander l'état d'endettement"), Champ.Case("Commander l'état d'endettement du deuxième débiteur"),
                    "Types d'inscriptions de l'état", Champ.Case("Joindre le Kbis"),
                    // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : grep de CMDEND_CERTIF_NON_FAILLITE dans l'écrivain (valeur en dur à faux) et du
                    // certificat dans le descripteur (absent) ; RIG v2 commande le certificat avec l'état (CommandeEtatEndettement.cs:370-377), par débiteur.
                    Champ.Case("Certificat de non-faillite") with { VisibleSi = "Commander l'état d'endettement" },
                    Champ.Case("Certificat de non-faillite du deuxième débiteur") with { VisibleSi = "Commander l'état d'endettement du deuxième débiteur" }),
                // Les boutons « Réclamer » et « Refuser » de RIG v2 (etpReclamRefus, ETP_RECLAM_REFUS.cs) : ReclamationRefusV2.cs, au mot près ; la case
                // du recommandé (chkLRAR d'OPE_MOTIF_EVT) : EcrivainInscriptionsEndettement.ChampRecommande.
                Marche("Réclamation ou refus", "Décision vide : l'inscription est validée. « Réclamer », « Refuser » ou « Mettre en attente » : le motif (code des motifs du greffe ouverts aux inscriptions, son texte d'office) est obligatoire, le débiteur et le type suffisent ; la demande passe réclamée, refusée ou en attente, sa lettre part au client à facturer. « Mettre en attente » ne crée ni inscription ni facture. Une réclamation n'est pas facturée. Un refus l'est : en recommandé (case cochée), l'article du refus recommandé et la lettre recommandée avec accusé de réception ; sinon, saisissez ses frais dans « Articles ». La réponse à une réclamation se saisit avec sa date de réception : la demande en réclamation du débiteur est reprise, validée (ou de nouveau réclamée ou refusée).", false,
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

    /// <summary>Les types d'inscription saisissables (TYPE_INSCRIPTION de RIG_DEV, lue le 03/12/2026) : « code · libellé » ; l'ecrivain lit le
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

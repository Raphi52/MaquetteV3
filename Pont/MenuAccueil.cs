namespace RigV3Desktop.Pont;

// ============================================================
// LE MENU DE GAUCHE DE L'ACCUEIL : le catalogue des GESTES du greffe.
//
// Deplace TEL QUEL de Components/Pages/Home.razor (lot 1 du plan
// « finir le passage a React », 19/11/2026) : le menu est rendu par
// web/src/composants/Accueil.tsx, son etat vit dans Pont/Accueil.cs
// (SessionAccueil). Home.razor le relit encore pour ses aiguillages
// (motif d'un ecran a venir, tache voisine) par un champ qui pointe ici.
//
// Le tableau garde son indentation fixe (geste 8 espaces, verbe 12,
// entree 16, procedure reunie 20) : tests/MenuGestesCheck le lit ligne a ligne.
//
// ECRANS REUNIS (24/11/2026, conv-2142). RIG v2 avait un ecran par procedure :
// huit pour corriger une affaire, six pour les relances, cinq pour les creances.
// Demande de l'utilisateur : « on ne reprend pas les vues telles quelles, on
// groupe ce qui peut l'etre ; s'il y a trop d'ecrans, on synthetise ». Une entree
// peut donc REUNIR plusieurs procedures (Reunit) : un seul ecran, une liste, un
// groupe par procedure, et chaque ligne garde les etapes de SA procedure
// (Pont/EcransGeneres/CatalogueGenere.cs fabrique ce descripteur). Les procedures
// reunies gardent leur code : ouvertes depuis une affaire, la palette, un favori
// ou un onglet retenu, elles menent a l'ecran qui les reunit (SyntheseDe).
// Regle tenue par tests/EcransGeneresCheck : on ne reunit que des procedures vues
// par les MEMES metiers (Metier/PerimetreProfil.cs) -- un ecran reuni ne montre
// jamais a un agent une liste qu'il ne verrait pas seule.
//
// ECRANS REUNIS EN ONGLETS (25/11/2026, conv-2147). Un ecran fait a la main en React
// a sa propre logique : il ne se fond pas dans une liste. Le MEME Reunit les rassemble,
// avec EnOnglets : un onglet par procedure, chacun montre SON ecran d'origine, monte
// tel quel (web/src/ecrans/EcranOnglets.tsx). Code, nom, metier, ouverture par le code
// d'une procedure reunie : les memes regles que l'ecran de synthese, l'onglet de la
// procedure demandee en plus (Pont/PlanTravail.cs, EcranQuiReunit).
//
// LES OPERATIONS DU TERRAIN (02/12/2026, conv-2292). Les agents des greffes, observes a
// leur poste, ne travaillent pas par verbe (« Ouvrir », « Modifier ») mais par OPERATION :
// celle qui fait des DCA veut UN menu « DCA » et UNE vue « DCA » ou tout ce qu'il lui faut
// est range. Le menu commence donc par les operations (groupes qui portent un Ecran) : une
// seule liste (verbe sans titre), les ecrans de la V3 qui la servent. Un clic sur l'operation
// ouvre SON ecran, un seul onglet « DCA » qui reunit ces ecrans EN ONGLETS (VuesDesOperations,
// meme mecanique que les ecrans reunis en onglets ci-dessus), chacun limite au metier de
// l'agent (Pont/PlanTravailVue.cs, VueOngletsReunis). Une procedure rangee dans une operation
// s'ouvre dans la vue de l'operation, sur son onglet, d'ou qu'on l'ouvre (SyntheseDe) : les
// relances DCA, reunies en liste au catalogue, s'ouvrent dans « DCA ». Le catalogue par gestes
// reste en dessous, sous « Tout le catalogue » : aucun ecran ne se perd. Les codes PROCESSUS
// releves sur le terrain et leur ecran V3 : docs/reconstruction/operations-terrain.md.
// ============================================================

/// <summary>Une entree du panneau de gauche, nommee par le BESOIN et non par
/// l'outil. « Procedure » est un mot de l'architecture de RIG v2 : l'agent ne
/// cherche pas « PROC_ARRIVEE », il cherche le courrier arrive ce matin.
/// <paramref name="Detail"/> dit ce qu'on y trouve, pour qu'on n'ait pas a
/// ouvrir pour savoir. <paramref name="Reunit"/> : les procedures que cet ecran
/// reunit (ecran de synthese), null pour un ecran d'une seule procedure.
/// <paramref name="EnOnglets"/> : les procedures reunies gardent chacune leur
/// ecran, un onglet chacune, au lieu d'une liste commune.</summary>
public sealed record EntreeMenu(string Libelle, string Detail, string Code, EntreeMenu[]? Reunit = null, bool EnOnglets = false)
{
    /// <summary>Les procedures reunies, vide pour un ecran simple.</summary>
    public EntreeMenu[] Membres => Reunit ?? [];
}

/// <summary><paramref name="Teinte"/> nomme la couleur du groupe (le CSS
/// porte les valeurs), <paramref name="Signe"/> le symbole de sa pastille.
/// La couleur n'est pas decorative : elle dit dans quel monde on est.
/// <paramref name="Ecran"/> : le code de l'ecran d'une OPERATION du terrain (« DCA »), rangee
/// en tete du menu ; null pour un geste du catalogue. Ce code est celui de son onglet (retenu
/// au redemarrage, renvoye au serveur avec les preferences) : il ne change pas avec le titre.</summary>
public sealed record MomentMenu(string Titre, string Teinte, string Signe, SousMenu[] Sous, string? Ecran = null)
{
    /// <summary>Le groupe est une operation du terrain : un clic ouvre SON ecran, qui reunit en
    /// onglets les ecrans de ses listes (MenuAccueil.VuesDesOperations).</summary>
    public bool Operation => Ecran is not null;

    /// <summary>Le compte affiche a droite du metier : le nombre d'ECRANS,
    /// pas de sous-menus — c'est ce que l'utilisateur va chercher.</summary>
    public int NombreEcrans => Sous.Sum(s => s.Entrees.Length);
}

/// <summary>Un sous-menu : un VERBE, et les ecrans qui le servent. Il coupe
/// un metier long (le judiciaire en compte neuf) en paquets de deux a
/// quatre lignes, la taille qu'un oeil lit sans balayer.</summary>
public sealed record SousMenu(string Titre, EntreeMenu[] Entrees);

public static class MenuAccueil
{
    /// <summary>Le panneau suit l'ORGANISATION du greffe : le RCS et le
    /// JUDICIAIRE sont deux metiers distincts, qu'un meme agent pratique
    /// rarement ensemble. Les ecrans transverses (documents, comptabilite)
    /// sortent des deux. Quelques ecrans apparaissent dans deux groupes :
    /// c'est VOULU, on les cherche des deux cotes. Chaque metier se coupe
    /// ensuite en VERBES : ce qu'on vient y FAIRE. En tete, les OPERATIONS du
    /// terrain (02/12/2026) : un groupe par operation, nomme comme les agents la
    /// nomment, avec tous les ecrans qu'elle demande.</summary>
    public static readonly MomentMenu[] Moments =
    [
        // ---- Les operations du terrain (docs/reconstruction/operations-terrain.md). Leur ordre :
        // le registre, le tribunal, l'endettement, puis les suivis communs. Une operation n'invente
        // aucun ecran : chacun de ses codes est aussi range dans le catalogue (tests/MenuGestesCheck).
        // B1_T, B2, D1, MB1, REPRIPM : les formalites arrivent en demandes (PROCESSUS de RIG v2).
        new("Formalités", "rcs", "F",
        [
            new("",
            [
                new("Demandes recues",        "ce qu'on attend de moi",             "PROC_DEMANDE"),
                new("Ouvrir un dossier",      "une societe arrive au registre",     "OUVERTURE_DOSSIER"),
                new("Dossier RCS",            "voir un dossier du registre",        "PROC_VDOSSIER"),
                new("Mentions en marge",      "MMA du registre",                    "PROC_MMA"),
                new("Diligences RCS",         "les diligences d'un dossier",        "PROC_MDIL"),
                new("Édition interne d'un Kbis", "extrait Kbis a usage interne",     "PROC_XEX")
            ])
        ], Ecran: "OPERATION_FORMALITES"),
        // DCA, DCADEMAT.
        new("DCA", "rcs", "C",
        [
            new("",
            [
                new("Comptes annuels",        "deposer les comptes de l'exercice",  "PROC_DCA"),
                new("Relances comptes annuels", "DCA en retard",                    "PROC_DCA_RELANCE"),
                new("Injonctions comptes annuels", "passer a l'injonction",         "PROC_DCA_INJ"),
                new("Bilans en rejet",        "comptes annuels refuses",            "PROC_REJETS_BILANS"),
                new("Chiffres d'un dossier",  "donnees financieres RCS",            "PROC_VCHIFFRES")
            ])
        ], Ecran: "OPERATION_DCA"),
        // DBE.
        new("DBE", "rcs", "B",
        [
            new("",
            [
                new("Depots beneficiaires",   "actes BEN",                          "PROC_DASBEN"),
                new("Relances beneficiaires", "DBE en retard",                      "PROC_DBE_RELANCE"),
                new("Injonctions beneficiaires", "injonction DBE",                  "PROC_DBE_INJ"),
                new("Rappels RBE",            "registre des beneficiaires",         "PROC_SRBE_RAPPEL"),
                new("Divergences BEN",        "alertes de coherence",               "PROC_DBEN_ALERT"),
                new("Beneficiaires d'un dossier", "les BE d'une societe",           "PROC_BE"),
                new("Rechercher un beneficiaire", "consultation BEN",               "PROC_BEN")
            ])
        ], Ecran: "OPERATION_DBE"),
        // DAS.
        new("DAS", "rcs", "A",
        [
            new("",
            [
                new("Depots d'actes RCS",     "actes deposes au registre",          "PROC_DAS"),
                new("Retention d'actes",      "actes retenus au depot",             "PROC_ACTRET"),
                new("Actes rejetes",          "rejets Infogreffe",                  "PROC_ACTREJ"),
                new("Actes web non transmis", "commandes web bloquees avant la GED", "PROC_ACTREJ_CMD_WEB"),
                new("Actes numerises",        "ce que le scanner a produit",        "PROC_ACTES_NUM")
            ])
        ], Ecran: "OPERATION_DAS"),
        // VJUD, MJUD, MESIN, EF (enrolement), TRIDIG, GEDJUD.
        new("Affaires", "jud", "J",
        [
            new("",
            [
                new("Dossier judiciaire",     "instance, PC ou prevention",         "PROC_VJUD"),
                new("Nouvelle instance",      "saisir une affaire judiciaire",      "PROC_XAFF"),
                new("Enrolement judiciaire",  "mettre l'affaire au role",           "PROC_CJUD"),
                new("Instance judiciaire",    "corriger une instance",              "PROC_MJUD"),
                new("Mesure provisoire",      "inscrire une mesure en instance",    "PROC_MESIN"),
                new("Documents judiciaires",  "la GED du judiciaire",               "PROC_GEDJUD"),
                new("Tribunal digital",       "ce qui vient du portail",            "PROC_VTRID")
            ])
        ], Ecran: "OPERATION_AFFAIRES"),
        // PREAUD et PRECAB (le plumitif), GCONV, RETAUD et RETCAB : RIG v2 traite le cabinet du
        // juge dans PROC_PREAUD et PROC_RETAUD.
        new("Audiences", "jud", "R",
        [
            new("",
            [
                new("Roles et cabinets",      "organiser les audiences a venir",    "PROC_GESTAUDS"),
                new("Composition",            "qui siege ce jour-la",               "PROC_COMPO"),
                new("Preparation d'audience", "plumitif avant l'audience",          "PROC_PREAUD"),
                new("Convocations",           "convoquer les parties",              "PROC_GCONV"),
                new("Mise au point chambres", "audiences de cabinet",               "PROC_MPCS"),
                new("Retour d'audience",      "saisir ce qui a ete dit",            "PROC_RETAUD"),
                new("Deliberes",              "ce qui reste a rendre",              "PROC_LISTE_DELIBERES"),
                new("Audiences",              "les dates qui approchent",           "PROC_AUDIENCE")
            ])
        ], Ecran: "OPERATION_AUDIENCES"),
        // REDA, SIGNJUD, ORDOSIGN, EDT_DIFF.
        new("Décisions", "jud", "D",
        [
            new("",
            [
                new("Redaction",              "ecrire une decision",                "PROC_REDA"),
                new("Redaction en masse",     "rediger un lot de decisions",        "PROC_REDA_MASSE"),
                new("Destinataires",          "a qui part la decision",             "PROC_DEST_REDA"),
                new("Signature electronique", "signer les decisions",               "PROC_SIGNJUD"),
                new("Ordonnances a signer",   "la pile a signer",                   "PROC_ORDOSIGN"),
                new("Editions differees",     "ce qui partira plus tard",           "PROC_EDT_DIFF")
            ])
        ], Ecran: "OPERATION_DECISIONS"),
        // DEPPC, MPC et MODPC, CLOT, INTCREA.
        new("Procédures collectives", "jud", "P",
        [
            new("",
            [
                new("Nouvelle proc. collective", "PC ou prevention",                "PROC_NPC"),
                new("Depots d'evenement PC",  "evenement de PC ou prevention",      "PROC_DEP"),
                new("Depots PC en masse",     "traiter un lot de depots",           "PROC_DEPPCM"),
                new("Procedure collective",   "corriger une PC ou prevention",      "PROC_MPC"),
                new("Integrer des creances",  "reprise en lot",                     "PROC_INTEGCREANCE"),
                new("Cloture",                "fermer une affaire terminee",        "PROC_CLOT")
            ])
        ], Ecran: "OPERATION_PC"),
        // IPE (CINS et CINSM, les inscriptions d'endettement, n'ont pas encore d'ecran).
        new("Injonctions de payer", "jud", "I",
        [
            new("",
            [
                new("Injonction de payer",    "creer une IP",                       "PROC_IPE"),
                new("Injonctions de payer",   "les IP en attente",                  "PROC_SURVIP"),
                new("Suivi des preventions",  "les IP de prevention",               "PROC_IPSUIVI")
            ])
        ], Ecran: "OPERATION_IP"),
        // SDEMATJUD, VNOTIF, FNIG, SUIVI_LRAR_DEMAT, COFFRE_FORT, REQUETES.
        new("Suivis", "surv", "S",
        [
            new("",
            [
                new("Suivi dematerialisation","ce qui est parti au JAL/BODACC",     "PROC_SDEMATJUD"),
                new("Notifications",          "echanges entre greffes",             "PROC_VNOTIF"),
                new("Demandes FNIG",          "alimenter le fichier des interdits", "PROC_FNIG"),
                new("Retours LRAR",           "accuses de reception",               "PROC_RETOURLRAR"),
                new("Coffre-fort",            "les pieces mises a l'abri",          "PROC_COFFRE_FORT"),
                new("Requetes metier",        "executer une requete preparee",      "PROC_REQUETES")
            ])
        ], Ecran: "OPERATION_SUIVIS"),

        // ---- Tout le catalogue, par gestes.
        new("Ouvrir", "rcs", "+",
        [
            new("Creer une affaire",
            [
                new("Nouvelle affaire judiciaire", "instance, PC, mesure, jonction", "SYNTHESE_NOUVELLE_AFFAIRE_JUD",
                [
                    new("Nouvelle instance",      "saisir une affaire judiciaire",      "PROC_XAFF"),
                    new("Nouvelle proc. collective", "PC ou prevention",                "PROC_NPC"),
                    new("Mesure provisoire",      "inscrire une mesure en instance",    "PROC_MESIN"),
                    new("Jonction d'instances",   "joindre deux affaires",              "PROC_JOIN")
                ]),
                new("Injonction de payer",    "creer une IP",                       "PROC_IPE"),
                new("Enrolement judiciaire",  "mettre l'affaire au role",           "PROC_CJUD"),
                new("Nouvelle formalite",     "ouvrir une procedure collective",    "PROC_NF"),
                new("Ouvrir un dossier",      "une societe arrive au registre",     "OUVERTURE_DOSSIER")
            ]),
            new("Recevoir",
            [
                new("Courrier du jour",       "le papier entre ce matin",           "PROC_ARRIVEE"),
                new("Demandes recues",        "ce qu'on attend de moi",             "PROC_DEMANDE"),
                new("Ordonnance d'enrolement","ordonnance RCS",                     "PROC_CORDJRCS"),
                new("Requisitions",           "commander des documents",            "PROC_REQUI"),
                new("Commandes web",          "traiter les commandes recues",       "PROC_COMMANDES_WEB")
            ]),
            new("Enregistrer un depot",
            [
                new("Depots au tribunal",     "les depots judiciaires",             "PROC_DEPOTJUD"),
                new("Depots au registre",     "actes, comptes annuels, beneficiaires", "SYNTHESE_DEPOTS_REGISTRE",
                [
                    new("Depots d'actes RCS",     "actes deposes au registre",          "PROC_DAS"),
                    new("Comptes annuels",        "deposer les comptes de l'exercice",  "PROC_DCA"),
                    new("Depots beneficiaires",   "actes BEN",                          "PROC_DASBEN")
                ]),
                new("Depots de procedure collective", "un evenement ou un lot de PC", "SYNTHESE_DEPOTS_PC",
                [
                    new("Depots d'evenement PC",  "evenement de PC ou prevention",      "PROC_DEP"),
                    new("Depots PC en masse",     "traiter un lot de depots",           "PROC_DEPPCM")
                ])
            ])
        ]),
        new("Trouver", "jud", "?",
        [
            new("Une affaire",
            [
                new("Mes affaires",           "tout ce qui m'est confie",           "PROC_RECHAFF"),
                new("Dossier RCS",            "voir un dossier du registre",        "PROC_VDOSSIER"),
                new("Dossiers et registres judiciaires", "instance, PC, registres, navires", "SYNTHESE_DOSSIERS_JUD",
                [
                    new("Dossier judiciaire",     "instance, PC ou prevention",         "PROC_VJUD"),
                    new("Registres judiciaires",  "les registres du greffe",            "PROC_REGJUD"),
                    new("Navires",                "recherche de bateaux",               "PROC_RECHERCHE_BATEAU")
                ])
            ]),
            new("Les documents",
            [
                new("Chercher et lire une piece", "la GED, un PDF, une image",      "SYNTHESE_PIECES",
                [
                    new("Documents",              "chercher dans la GED",               "PROC_RECHERCHE_GED"),
                    new("Voir un PDF",            "lire une piece",                     "PROC_PDF"),
                    new("Voir une image",         "image ou PDF multi-pages",           "PROC_IMAGE")
                ]),
                // Vus par tous les metiers : les documents judiciaires (reserves au judiciaire) restent a part.
                new("Documents numerises",    "de l'affaire, scannes, a controler, au coffre-fort", "SYNTHESE_DOCUMENTS_NUMERISES",
                [
                    new("Documents de l'affaire", "la GED de l'affaire",                "PROC_DOC_DEMAT"),
                    new("Actes numerises",        "ce que le scanner a produit",        "PROC_ACTES_NUM"),
                    new("Controle des scans",     "verifier avant de valider",          "PROC_CONTROLE_VIDIGED"),
                    new("Coffre-fort",            "les pieces mises a l'abri",          "PROC_COFFRE_FORT")
                ], EnOnglets: true),
                new("Documents judiciaires",  "la GED du judiciaire",               "PROC_GEDJUD")
            ]),
            new("Chiffres et fichiers exterieurs",
            [
                new("Chiffres du registre",   "chiffres, tarifs, bilans en rejet",  "SYNTHESE_CHIFFRES_RCS",
                [
                    new("Chiffres d'un dossier",  "donnees financieres RCS",            "PROC_VCHIFFRES"),
                    new("Tarifs",                 "articles tarifaires RCS",            "PROC_TARIFS"),
                    new("Bilans en rejet",        "comptes annuels refuses",            "PROC_REJETS_BILANS")
                ]),
                new("Encaissements",          "retrouver un reglement",             "PROC_RECHENC"),
                new("Fichiers et echanges exterieurs", "FNIG, FIBEN, notifications, tribunal digital", "SYNTHESE_FICHIERS_EXTERIEURS",
                [
                    new("Interdits de gerer",     "consultation FNIG",                  "PROC_VFNIG"),
                    new("Demandes FNIG",          "alimenter le fichier des interdits", "PROC_FNIG"),
                    new("FIBEN",                  "fichier bancaire des entreprises",   "PROC_FIBEN"),
                    new("Notifications",          "echanges entre greffes",             "PROC_VNOTIF"),
                    new("Tribunal digital",       "ce qui vient du portail",            "PROC_VTRID")
                ]),
                new("Rechercher un beneficiaire", "consultation BEN",               "PROC_BEN")
            ])
        ]),
        new("Modifier", "mod", "~",
        [
            new("L'affaire",
            [
                new("Corriger une affaire judiciaire", "instance, PC, mots directeurs, repertoire, parties", "SYNTHESE_CORRIGER_JUD",
                [
                    new("Instance judiciaire",    "corriger une instance",              "PROC_MJUD"),
                    new("Procedure collective",   "corriger une PC ou prevention",      "PROC_MPC"),
                    new("Mots directeurs",        "qualification judiciaire",           "PROC_MDJUD"),
                    new("Repertoire",             "corriger le repertoire",             "PROC_MODIF_REPER"),
                    new("Parties d'une instance", "qui s'oppose a qui",                 "PROC_PARTIES")
                ]),
                new("Corriger un dossier RCS", "mentions en marge, diligences, beneficiaires", "SYNTHESE_CORRIGER_RCS",
                [
                    new("Mentions en marge",      "MMA du registre",                    "PROC_MMA"),
                    new("Diligences RCS",         "les diligences d'un dossier",        "PROC_MDIL"),
                    new("Beneficiaires d'un dossier", "les BE d'une societe",           "PROC_BE")
                ]),
                new("Defaire une affaire",    "liens entre PC, suppression, liberation", "SYNTHESE_DEFAIRE",
                [
                    new("Liens entre PC",         "rattacher ou detacher",              "PROC_XLIEN"),
                    new("Supprimer une instance", "et rendre les numeros",              "PROC_XXAFF"),
                    new("Liberer une affaire",    "rendre la main sur un dossier",      "PROC_LIBAFFAIRE")
                ]),
                new("Modifier un lot de PC",  "juge-commissaire, organes, debiteurs", "SYNTHESE_PC_EN_MASSE",
                [
                    new("Changer le juge-commissaire", "sur plusieurs PC",              "PROC_CHM"),
                    new("Changer les organes",    "mandataires sur un lot de PC",       "PROC_CHORGANESENMASSE"),
                    new("Debiteurs multiples",    "plusieurs debiteurs sur une PC",     "PROC_DEBITEURS_MULTIPLES")
                ])
            ]),
            // Un seul verbe pour ecrire : les decisions et les courriers (« Rediger et signer » et
            // « Editer un courrier » jusqu'au 24/11/2026 ; le premier n'avait plus que deux ecrans).
            new("Rediger et editer",
            [
                new("Redaction",              "ecrire une decision",                "PROC_REDA"),
                new("Produire les decisions", "lots, destinataires, signature, occultations, impression", "SYNTHESE_DECISIONS",
                [
                    new("Redaction en masse",     "rediger un lot de decisions",        "PROC_REDA_MASSE"),
                    new("Destinataires",          "a qui part la decision",             "PROC_DEST_REDA"),
                    new("Signature electronique", "signer les decisions",               "PROC_SIGNJUD"),
                    new("Ordonnances a signer",   "la pile a signer",                   "PROC_ORDOSIGN"),
                    new("Occultations",           "masquer avant diffusion",            "PROC_DJ_OCCULTATIONS"),
                    new("Impression legale",      "jugements en masse",                 "PROC_IMPLEG")
                ]),
                new("Courriers divers",       "les lettres types du greffe",        "PROC_COURRIER_DIVERS"),
                new("Courriers en masse",     "un courrier pour un lot",            "PROC_COURRIERM"),
                new("Retoucher un document",  "pivoter, numeroter les pages",       "SYNTHESE_RETOUCHER",
                [
                    new("Pivoter des pages",      "redresser un scan",                  "PROC_PDF_WRITER"),
                    new("Documents ocerises",     "numerotation des pages",             "PROC_NUM")
                ])
            ]),
            new("Envoyer",
            [
                new("Envois et retours",      "transmission, recommandes, accuses, NPAI", "SYNTHESE_RECOMMANDES",
                [
                    new("Transmission",           "envoyer un document dematerialise",  "PROC_TRANSDOC"),
                    new("Bordereaux LR",          "recommandes du jour",                "PROC_BORDLR"),
                    new("Retours LRAR",           "accuses de reception",               "PROC_RETOURLRAR"),
                    new("Courriers revenus NPAI", "n'habite pas a l'adresse indiquee",  "PROC_TRAITEMENTNPAI")
                ]),
                new("Publications JAL et BODACC", "envois, annonces, rejets",       "SYNTHESE_PUBLICATIONS",
                [
                    new("Envoi JAL / BODACC",     "ce qui part en publication",         "PROC_ENV_JAL"),
                    new("Publications BODACC",    "gerer les annonces",                 "PROC_GESTBOD"),
                    new("Surveillance BODACC",    "rejets et annonces en attente",      "PROC_SURVBOD")
                ]),
                new("Impressions et exports", "files, editions differees, relances, suivi, Excel", "SYNTHESE_IMPRESSIONS",
                [
                    new("File d'impression",      "ce qui attend l'imprimante",         "PROC_PAPERCUT"),
                    new("File des editions",      "ce qui attend d'etre emis",          "PROC_POOLEDITION"),
                    new("Editions differees",     "ce qui partira plus tard",           "PROC_EDT_DIFF"),
                    new("Suivi d'impression",     "ce qui est sorti",                   "PROC_SUIVI_IMPRESSION"),
                    new("Relancer un fichier",    "edition bloquee",                    "PROC_RELANCEFILE"),
                    new("Relancer un lot",        "lot d'impression bloque",            "PROC_RELANCELOT"),
                    new("Export Excel",           "sortir une liste",                   "PROC_LISTEEXCEL")
                ])
            ])
        ]),
        new("Surveiller", "surv", "!",
        [
            new("Les audiences",
            [
                new("Roles et cabinets",      "organiser les audiences a venir",    "PROC_GESTAUDS"),
                new("Audiences",              "les dates qui approchent",           "PROC_AUDIENCE"),
                new("Preparer l'audience",    "composition, plumitif, convocations, chambres", "SYNTHESE_PREPARER_AUDIENCE",
                [
                    new("Composition",            "qui siege ce jour-la",               "PROC_COMPO"),
                    new("Preparation d'audience", "plumitif avant l'audience",          "PROC_PREAUD"),
                    new("Convocations",           "convoquer les parties",              "PROC_GCONV"),
                    new("Mise au point chambres", "audiences de cabinet",               "PROC_MPCS")
                ]),
                new("Apres l'audience",       "retour, deliberes, taxes et tours",  "SYNTHESE_APRES_AUDIENCE",
                [
                    new("Retour d'audience",      "saisir ce qui a ete dit",            "PROC_RETAUD"),
                    new("Deliberes",              "ce qui reste a rendre",              "PROC_LISTE_DELIBERES"),
                    new("Taxes et tours de role", "editions PC d'audience",             "PROC_TAXESETTOURS")
                ])
            ]),
            new("Relancer",
            [
                new("Relances et injonctions", "comptes annuels, beneficiaires, RBE, radiations d'office", "SYNTHESE_RELANCES",
                [
                    new("Relances comptes annuels", "DCA en retard",                    "PROC_DCA_RELANCE"),
                    new("Injonctions comptes annuels", "passer a l'injonction",         "PROC_DCA_INJ"),
                    new("Relances beneficiaires", "DBE en retard",                      "PROC_DBE_RELANCE"),
                    new("Injonctions beneficiaires", "injonction DBE",                  "PROC_DBE_INJ"),
                    new("Rappels RBE",            "registre des beneficiaires",         "PROC_SRBE_RAPPEL"),
                    new("Radiations d'office",    "relances expirees, lettre au procureur", "PROC_ROFSURVEILLANCES")
                ]),
                new("Actes retenus et rejetes", "retenus, rejets Infogreffe, actes web, Kbis XML", "SYNTHESE_ACTES_BLOQUES",
                [
                    new("Retention d'actes",      "actes retenus au depot",             "PROC_ACTRET"),
                    new("Actes rejetes",          "rejets Infogreffe",                  "PROC_ACTREJ"),
                    new("Actes web non transmis", "commandes web bloquees avant la GED", "PROC_ACTREJ_CMD_WEB"),
                    new("Kbis XML rejetes",       "erreurs bloquantes et avertissements", "PROC_REJETSKBISXML")
                ]),
                new("Divergences BEN",        "alertes de coherence",               "PROC_DBEN_ALERT")
            ]),
            new("Les instances",
            [
                new("Suivi des injonctions de payer", "IP en attente, preventions", "SYNTHESE_IP",
                [
                    new("Injonctions de payer",   "les IP en attente",                  "PROC_SURVIP"),
                    new("Suivi des preventions",  "les IP de prevention",               "PROC_IPSUIVI")
                ]),
                new("Mesures",                "surveillance des mesures",           "PROC_SURVMES"),
                new("Lots",                   "les lots en cours",                  "PROC_GESTLOT")
            ]),
            new("Les echanges et l'ancien RIG",
            [
                new("Suivi dematerialisation","ce qui est parti au JAL/BODACC",     "PROC_SDEMATJUD"),
                new("Fiches en conflit",      "modifiees dans les deux RIG",        "PROC_FICHES_CONFLIT"),
                new("Historique de l'ancien RIG", "affaires des deux RIG, anciens numeros", "PROC_HISTORIQUE_ANCIEN_RIG")
            ]),
            // Les statistiques de la cour d'appel sont reservees au judiciaire : elles restent a part.
            new("Chiffres",
            [
                new("Statistiques et pilotage", "les chiffres du greffe, les tableaux de bord", "SYNTHESE_STATISTIQUES",
                [
                    new("Statistiques",           "les chiffres du greffe",             "PROC_STAT"),
                    new("Pilotage",               "tableaux de bord",                   "PROC_XPILOTAGE")
                ], EnOnglets: true),
                new("Statistiques cour d'appel", "ce qui remonte a la CA",          "PROC_STATCA"),
                new("Numeros manquants",      "le registre chronologique",          "PROC_NUMEROS_MANQUANTS")
            ])
        ]),
        new("Terminer", "fin", "#",
        [
            new("",
            [
                new("Cloture",                "fermer une affaire terminee",        "PROC_CLOT"),
                new("Archivage",              "archiver ou radier",                 "PROC_ARCHIRAD"),
                new("Édition interne d'un Kbis", "extrait Kbis a usage interne",     "PROC_XEX")
            ])
        ]),
        new("Facturer", "compta", "$",
        [
            new("Facturer",
            [
                new("Factures",               "ce qui est du",                      "PROC_FACTURE"),
                new("Refacturation et releves", "reediter une facture, le compte d'un client", "SYNTHESE_REFACTURATION",
                [
                    new("Refacturation",          "reediter une facture",               "PROC_FACTREEDIT"),
                    new("Releve de compte",       "le compte d'un client",              "PROC_RELCLI")
                ]),
                new("Articles tarifaires",    "ce qu'on facture",                   "PROC_ARTICLE"),
                new("Paiements INPI",         "reversements, formalites en attente", "SYNTHESE_INPI",
                [
                    new("Reversements INPI",      "ce qui part a l'INPI",               "PROC_INPIPAY"),
                    new("Formalites INPI",        "paiements en attente",               "PROC_GINPI")
                ]),
                // PROC_CREANCE etait dans RIG v2 un CONTENEUR vide (FORM_CREANCE : aucun controle) :
                // le code garde ce role, l'ecran reunit les quatre procedures des creances.
                new("Creances",               "declarer, corriger, integrer, representer", "PROC_CREANCE",
                [
                    new("Ajouter une creance",    "declarer une creance",               "PROC_ADDCREANCE"),
                    new("Modifier une creance",   "corriger une declaration",           "PROC_MODCREANCE"),
                    new("Integrer des creances",  "reprise en lot",                     "PROC_INTEGCREANCE"),
                    new("Representation",         "qui represente le creancier",        "PROC_CREANREP")
                ])
            ]),
            new("Encaisser et tenir les comptes",
            [
                new("Encaissements",          "ce qui est rentre",                  "PROC_ENCAISS"),
                new("Banque, rejets et cheques", "remises en banque, reglements revenus, cheques emis", "SYNTHESE_BANQUE",
                [
                    new("Remise en banque",       "porter les reglements en banque",    "PROC_REMBANQ"),
                    new("Rejets d'encaissement",  "un reglement revenu",                "PROC_REJET"),
                    new("Cheques emis",           "ce que le greffe a paye",            "PROC_EDCHQEMIS")
                ]),
                new("Journaux et lettrage",   "caisse, ventes, repertoire, lettrage", "SYNTHESE_JOURNAUX",
                [
                    new("Journal de caisse",      "la caisse du jour",                  "PROC_JCAISSE"),
                    new("Journal de vente",       "les ventes du greffe",               "PROC_JVENTE"),
                    new("Livre de repertoire",    "le journal du repertoire",           "PROC_JLR"),
                    new("Lettrage",               "solder les mouvements",              "PROC_VLETTRAGE")
                ]),
                new("Figer les ecritures",    "comptabiliser la journee",           "PROC_COMPTABILISATION"),
                new("Certification NF525",    "journal et grands totaux signes",    "PROC_CERTIF")
            ])
        ]),
        new("Configurer", "reg", "@",
        [
            // « Les clients » n'avait plus que deux ecrans une fois les clients reunis (25/11/2026) : sous
            // trois, un verbe ne merite pas son titre (tests/MenuGestesCheck), ses lignes remontent ici.
            new("Les acteurs et les clients",
            [
                new("Acteurs judiciaires",    "juges, parquet, intervenants",       "PROC_ACTEUR_JUD"),
                new("Experts",                "qui designer, qui a deja siege",     "PROC_EXPERT"),
                new("Mandataires et destinataires", "mandataires, destinataires institutionnels, rapprocher, remplacer", "SYNTHESE_FICHES_ACTEURS",
                [
                    new("Mandataires",            "mandataires et praticiens",          "PROC_MANDATAIRE"),
                    new("Destinataires institutionnels", "parquet, administrations, coffre-fort", "PROC_GDEST_INST"),
                    new("Rapprocher des acteurs", "fusionner deux fiches",              "PROC_RAPPACTEUR"),
                    new("Remplacer un acteur",    "substituer dans les instances",      "PROC_SUPP_ACTEUR_JUD")
                ]),
                // Les non-inscrits sont des personnes du registre (RCS seul) : ils restent a part des clients.
                new("Comptes clients",        "la liste des clients, la fiche d'un client", "SYNTHESE_CLIENTS",
                [
                    new("Clients",                "comptes et fiches",                  "PROC_GCLIENT"),
                    new("Fiche client",           "le detail d'un client",              "PROC_FCLIENT")
                ], EnOnglets: true),
                new("Non-inscrits",           "creer une personne hors registre",   "PROC_CNI")
            ]),
            // « Ancienne touche, nouvelle touche » n'est plus ici : elle etait aussi deux lignes
            // plus bas (« Prendre en main la V3 »), dans le MEME metier -- un doublon a l'oeil.
            new("Mon poste",
            [
                new("Mon accueil",            "tuiles et alertes",                  "PROC_ACCUEIL_PARAM"),
                new("Actualites",             "les messages de l'accueil",          "PROC_ACTUALITES"),
                new("Dates de travail",       "la date du greffe",                  "PROC_GESTDATE"),
                new("Comptes des agents",     "qui ouvre RIG, et avec quels droits", "PROC_UTILISATEUR"),
                new("Pages internes",         "aide du greffe, site web dans RIG",  "SYNTHESE_PAGES_INTERNES",
                [
                    new("Aide du greffe",         "le wiki interne",                    "PROC_WIKI"),
                    new("Page web interne",       "ouvrir un site dans RIG",            "PROC_WEB_BROWSER")
                ])
            ]),
            new("Prendre en main la V3",
            [
                new("Premiers pas",           "les gestes principaux de la V3",     "PROC_PREMIERS_PAS"),
                new("Ancienne touche, nouvelle touche", "les raccourcis de l'ancien RIG", "PROC_TOUCHES"),
                new("Certificat NF525 de la V3", "organisme, numero, validite",     "PROC_CERTIFICAT")
            ]),
            new("Referentiels",
            [
                new("Tables et natures de document", "codes du greffe, typologie de la GED", "SYNTHESE_TABLES",
                [
                    new("Tables de reference",    "les codes du greffe",                "PROC_GTABREF"),
                    new("Natures de document",    "typologie de la GED",                "PROC_GED_NATURE_DOC")
                ]),
                new("Reglages du judiciaire", "salles d'audience, codes chefs IP, modeles de decision", "SYNTHESE_REGLAGES_JUD",
                [
                    new("Cabinets",               "les salles d'audience",              "PROC_CABINET"),
                    new("Codes chefs IP",         "parametrage des injonctions",        "PROC_PARAM_IP"),
                    new("Modeles de redaction",   "maquettes des decisions",            "PROC_REDAA")
                ]),
                new("Compteurs de numeros",   "rendre un numero donne par erreur",  "PROC_COMPTEURS_NUM"),
                new("Reglages du greffe",     "les parametres propres au greffe",   "PROC_REGLAGES_GREFFE")
            ]),
            new("Modeles et envois",
            [
                new("Modeles d'edition",      "la forme des courriers",             "PROC_EDIT_MAQUETTE"),
                new("Sceaux",                 "elements de fusion",                 "PROC_SCEAU"),
                new("Messagerie",             "les envois automatiques",            "PROC_GESTEMAIL"),
                new("Courriels envoyes",      "la trace de chaque envoi",           "PROC_MAIL_LOT1")
            ]),
            new("Argent et exports",
            [
                new("Banques",                "les comptes du greffe",              "PROC_GESTBANQ"),
                // Expresso reste a part : il est ferme a l'endettement, les paiements sont vus par
                // tous (Metier/PerimetreProfil.cs) -- un ecran reuni ne melange pas les metiers.
                new("Paiements",              "modes acceptes, tiers payeurs",      "SYNTHESE_PAIEMENTS",
                [
                    new("Modes de paiement",      "les moyens acceptes",                "PROC_GESTMODEPAIEMENT"),
                    new("Tiers payeurs",          "qui regle a la place du client",     "PROC_GESTTIERSPAYEURS")
                ]),
                new("Facturation Expresso",   "parametrage de la facturation",      "PROC_PARAMEXPRESSO"),
                new("Listes Excel",           "parametrage des exports",            "PROC_PARAM_LISTEEXCEL")
            ]),
            new("Outils",
            [
                new("Requetes metier",        "executer une requete preparee",      "PROC_REQUETES"),
                new("Formalites dematerialisees", "analyse IA, retours CFE-NET",    "SYNTHESE_FORMALITES_DEMAT",
                [
                    new("Analyse IA",             "controle des formalites INPI",       "PROC_IA"),
                    new("Retours CFE-NET",        "traitement des retours XML",         "PROC_CFENET_RET")
                ]),
                new("Echanges avec les avocats", "RPVA et RPJC : inscriptions, renvois, conciliation", "SYNTHESE_EDI_AVOCATS",
                [
                    new("EDI RPVA",               "inscriptions mandataires",           "PROC_EDI_RPVAINS"),
                    new("EDI RPJC",               "traitement / conciliation",          "PROC_EDI_RPJC_TRCNC"),
                    new("EDI RPJC inscriptions",  "demandes d'inscription des avocats", "PROC_EDI_RPJC_INS"),
                    new("EDI RPJC renvois",       "demandes de renvoi d'audience",      "PROC_EDI_RPJC_REN")
                ]),
                new("Bornes et imprimantes",  "kiosques KBIS, lots, bacs et pilotes", "SYNTHESE_MATERIEL",
                [
                    new("Bornes d'accueil",       "les kiosques KBIS",                  "PROC_BORNE"),
                    new("Imprimantes du greffe",  "lots, bacs et pilotes",              "PROC_IMP_WIN")
                ]),
                new("Supervision",            "greffes, traitements, erreurs (Amitel)", "PROC_SUPERVISION")
            ])
        ])
    ];

    /// <summary>L'ECRAN de chaque operation du terrain : un seul onglet (« DCA ») qui reunit EN
    /// ONGLETS les ecrans de l'operation, dans l'ordre du menu. Il n'est pas ecrit dans
    /// <see cref="Moments"/> (le menu montre l'operation, pas une entree « DCA » sous « DCA ») :
    /// il se deduit de chaque groupe qui porte un Ecran.</summary>
    public static readonly EntreeMenu[] VuesDesOperations =
        [.. Moments.Where(m => m.Operation).Select(m =>
        {
            var ecrans = m.Sous.SelectMany(s => s.Entrees).ToArray();
            return new EntreeMenu(m.Titre, string.Join(", ", ecrans.Take(3).Select(e => e.Libelle)) + (ecrans.Length > 3 ? "…" : ""),
                                  m.Ecran!, ecrans, EnOnglets: true);
        })];

    /// <summary>Toutes les entrees, procedures reunies comprises : ce qu'on cherche par son
    /// code (nom d'un ecran, favori, palette). Le menu affiche, lui, <see cref="Moments"/>.
    /// Les ecrans des operations en tete : la palette trouve « DCA ».</summary>
    public static readonly EntreeMenu[] Toutes =
        [.. VuesDesOperations.Concat(Moments.SelectMany(m => m.Sous).SelectMany(s => s.Entrees)).SelectMany(e => e.Membres.Prepend(e))];

    /// <summary>L'entree du menu qui REUNIT une procedure, ou null si la procedure a son
    /// propre ecran (ou n'est pas au menu). Ouvrir une procedure reunie, c'est ouvrir
    /// l'ecran qui la reunit. Une procedure rangee dans une operation du terrain s'ouvre
    /// dans l'ecran de l'operation, sur son onglet, meme si le catalogue la reunit aussi
    /// ailleurs (les relances DCA, reunies en liste dans « Relances et injonctions ») :
    /// l'agent qui fait des DCA retrouve toujours sa vue « DCA ».</summary>
    public static EntreeMenu? SyntheseDe(string code)
        => VuesDesOperations.FirstOrDefault(v => v.Membres.Any(x => x.Code == code))
           ?? Moments.SelectMany(m => m.Sous).SelectMany(s => s.Entrees)
                     .FirstOrDefault(e => e.Membres.Any(x => x.Code == code));

    /// <summary>L'ecran d'une operation du terrain, ou null pour tout autre code.</summary>
    public static EntreeMenu? VueOperation(string code)
        => VuesDesOperations.FirstOrDefault(v => v.Code == code);

    /// <summary>Un ecran est-il dans le perimetre de ces domaines ? Celui d'une operation l'est
    /// s'il garde au moins un onglet : l'agent de l'endettement voit « DCA » pour ses relances
    /// et ses injonctions, pas « Audiences », dont aucun ecran ne le concerne.</summary>
    public static bool Visible(string code, string[] domaines)
        => VueOperation(code) is { } vue
            ? vue.Membres.Any(m => PerimetreProfil.Visible(m.Code, domaines))
            : PerimetreProfil.Visible(code, domaines);

    /// <summary>Le VERBE du menu (Ouvrir, Trouver...) qui range un ecran, ou null
    /// pour un ecran hors du menu (PROC_TACHES_LOT, ouvert par une alerte de lot).
    /// L'onglet de la vue en porte la pastille (19/11/2026) : on reconnait d'un
    /// coup d'oeil ce qu'on est venu y faire, aux couleurs du menu. Une procedure
    /// reunie prend le verbe de l'ecran qui la reunit. L'ecran d'une OPERATION, et une
    /// procedure qu'elle range, prennent l'operation (« DCA ») : les operations sont en tete du menu.</summary>
    public static MomentMenu? VerbeDe(string code)
        => Moments.FirstOrDefault(m => m.Ecran == code
                                       || m.Sous.Any(s => s.Entrees.Any(e => e.Code == code || e.Membres.Any(x => x.Code == code))));
}

namespace RigV3Desktop.Pont;

// ============================================================
// LE MENU DE GAUCHE DE L'ACCUEIL : les OPERATIONS du terrain.
//
// Deplace TEL QUEL de Components/Pages/Home.razor (lot 1 du plan
// « finir le passage a React », 19/11/2026) : le menu est rendu par
// web/src/accueil/Menu.tsx, son etat vit dans Pont/Accueil.cs
// (SessionAccueil). Le plan de travail le relit pour ses aiguillages
// (motif d'un ecran a venir, tache voisine) par un champ qui pointe ici.
//
// Le tableau garde son indentation fixe (operation 8 espaces, liste 12,
// ecran 16) : tests/MenuGestesCheck le lit ligne a ligne.
//
// LES OPERATIONS DU TERRAIN (02/12/2026, conv-2292). Les agents des greffes, observes a
// leur poste, ne travaillent pas par verbe (« Ouvrir », « Modifier ») mais par OPERATION :
// celle qui fait des DCA veut UN menu « DCA » ou tout ce qu'il lui faut est range. Le menu ne
// montre donc que les operations : chacune une seule liste (sans titre), les ecrans de la V3
// qui la servent. Les codes PROCESSUS releves sur le terrain et leur ecran V3 :
// docs/reconstruction/operations-terrain.md.
//
// LE MENU EN ACCORDEON (03/12/2026, conv-2312). Un clic sur l'operation la DEPLIE et montre ses
// ecrans ; un clic sur un ecran l'ouvre dans SON onglet de la barre du haut, comme un onglet de
// navigateur. L'ecran « DCA » qui les reunissait en sous-onglets (25/11-02/12/2026) est retire,
// a la demande de l'utilisateur : « chaque vue est un onglet a part entiere ».
//
// Le catalogue par GESTES (« Ouvrir », « Trouver », « Modifier », « Surveiller », « Terminer »,
// « Facturer », « Configurer », 19/11/2026) et ses ecrans REUNIS par geste (24-25/11/2026) sont
// retires le 02/12/2026, a la demande de l'utilisateur : « on n'utilisera pas cette approche ».
// Les ecrans qu'il etait seul a ranger restent ouvrables hors du menu (HorsOperations).
// ============================================================

/// <summary>Une entree du panneau de gauche, nommee par le BESOIN et non par
/// l'outil. « Procedure » est un mot de l'architecture de RIG v2 : l'agent ne
/// cherche pas « PROC_ARRIVEE », il cherche le courrier arrive ce matin.
/// <paramref name="Detail"/> dit ce qu'on y trouve, pour qu'on n'ait pas a
/// ouvrir pour savoir.
/// <paramref name="Groupe"/> (plan-2e5c5f29, lot 1, 21/12/2026) : un groupe du descripteur de l'ecran
/// (Pont/EcransGeneres/) ; l'entree ouvre alors l'ecran DEJA FILTRE sur ce groupe -- « Ordonnances du
/// juge-commissaire » ouvre « Modifier une instance » sur ses roles JC. Un ecran est au plus UNE fois sans
/// groupe dans les operations (EcransGeneresCheck) : son entree sans groupe le nomme et donne sa pastille
/// quand il est ouvert d'ailleurs (<see cref="MenuAccueil.VerbeDe"/>).</summary>
public sealed record EntreeMenu(string Libelle, string Detail, string Code, string? Groupe = null);

/// <summary>Une OPERATION du terrain (« DCA »). <paramref name="Teinte"/> nomme la couleur du
/// groupe (le CSS porte les valeurs), <paramref name="Signe"/> le symbole de sa pastille.
/// La couleur n'est pas decorative : elle dit dans quel monde on est. Son titre est sa cle
/// (groupe deplie au menu).</summary>
public sealed record MomentMenu(string Titre, string Teinte, string Signe, SousMenu[] Sous)
{
    /// <summary>Les ecrans de l'operation, dans l'ordre du menu.</summary>
    public EntreeMenu[] Ecrans => [.. Sous.SelectMany(s => s.Entrees)];
}

/// <summary>Une liste d'ecrans d'une operation. Son titre est vide : l'operation se deplie
/// d'un bloc sur ses ecrans.</summary>
public sealed record SousMenu(string Titre, EntreeMenu[] Entrees);

public static class MenuAccueil
{
    /// <summary>Les OPERATIONS du terrain (02/12/2026) : un groupe par operation, nomme comme les
    /// agents la nomment, avec tous les ecrans qu'elle demande. Sa couleur suit l'organisation du
    /// greffe (le RCS, le JUDICIAIRE, les suivis communs) : on reconnait son monde avant d'avoir lu.</summary>
    public static readonly MomentMenu[] Moments =
    [
        // ---- Les operations du terrain (docs/reconstruction/operations-terrain.md). Leur ordre :
        // le registre, le tribunal, l'endettement, puis les suivis communs. Une operation n'invente
        // aucun ecran : chacun de ses codes est atteste par RIG v2 (tests/MenuGestesCheck).
        // B1_T, B2, D1, MB1, REPRIPM : les formalites arrivent en demandes (PROCESSUS de RIG v2).
        new("Formalités", "rcs", "F",
        [
            new("",
            [
                new("Demandes reçues",        "ce qu'on attend de moi",             "PROC_DEMANDE"),
                // Ecran NEUF de la V3 (lot 12 du plan-78e3a1ea, SED-003 et SED-013) : la « File des éditions » de RIG v2 (PROC_POOLEDITION, retiree),
                // que la console d'accueil des demandes ouvre (POOL_EDIT, RigConsoleAccueil.cs:35), reprise pour les documents produits -- suivre,
                // rééditer, supprimer, restaurer, voir et pivoter (Pont/EcranDocumentsProduits.cs). Pas dans « Suivis » : 8 écrans au plus (MenuGestesCheck).
                new("Documents produits",     "suivre, rééditer, voir, pivoter",    "PROC_DOCUMENTS_PRODUITS"),
                new("Immatriculation d'une société", "une société naît au registre", "PROC_IMMAT"),
                new("Immatriculation d'un commerçant", "un commerçant naît au registre", "PROC_IMMATPP"),
                new("Commandes web",          "traiter les commandes reçues",       "PROC_COMMANDES_WEB"),
                new("Ouvrir un dossier",     "une société arrive au registre",     "OUVERTURE_DOSSIER"),
                new("Édition interne d'un Kbis", "extrait Kbis à usage interne",     "PROC_XEX"),
                // NOTIF de RIG v2 (lot 32 du plan-30d57fd7) ; « Suivis », où se lisent les notifications, a ses huit écrans.
                new("Notification à un autre greffe", "à la main : lettre, Kbis, facture", "PROC_NOTIF")
            ])
        ]),
        // MB1 (lot 32 du plan-0b5d53ce, 07/12/2026) : « Formalités » etait a huit ecrans, le maximum de MenuGestesCheck, et une operation n'a
        // qu'une liste (EcransGeneresCheck) ; comme les Surveillances du lot 14, une operation a elles : les ecrans d'un dossier deja
        // immatricule -- le voir, le modifier (MB1), ses diligences.
        new("Dossiers RCS", "rcs", "M",
        [
            new("",
            [
                new("Dossier RCS",            "voir un dossier du registre",        "PROC_VDOSSIER"),
                new("Modification d'une société", "dirigeants, siège, capital",      "PROC_MB1"),
                // Lot 4 du plan-30d57fd7 : MA1 et MAC de RIG v2.
                new("Modification d'un commerçant", "domicile, activité, établissement", "PROC_MA1"),
                new("Diligences RCS",         "les diligences d'un dossier",        "PROC_MDIL"),
                new("Reprise d'un ancien dossier", "personne morale ou physique",  "PROC_REPRIPM"),
                // Lot 34 (plan-0b5d53ce) : la B2 de RIG v2 ; sa transformation en principale (MB2B1) se valide à « Immatriculation d'une société ».
                new("Immatriculation secondaire d'une société", "l'établissement d'une société d'un autre greffe", "PROC_IMMATSEC"),
                // Lot 3 du plan-9ec7f16d : IAC de RIG v2 ; « Formalités » a ses huit écrans (MenuGestesCheck).
                new("Immatriculation d'un agent commercial", "le registre des agents commerciaux", "PROC_IMMATAC"),
                // TRA-015 (lot 10 du plan-78e3a1ea) : RCS_RAPP, RCS_DISS et XENTREP de RIG v2, l'entreprise d'un dossier du registre.
                new("Rapprocher des entreprises", "doublons à fusionner, dossiers à séparer", "PROC_RCS_RAPP")
            ])
        ]),
        // DCA, DCADEMAT.
        new("DCA", "rcs", "C",
        [
            new("",
            [
                new("Comptes annuels",        "déposer les comptes de l'exercice",  "PROC_DCA"),
                new("Relances comptes annuels", "DCA en retard",                    "PROC_DCA_RELANCE"),
                new("Injonctions comptes annuels", "passer à l'injonction",         "PROC_DCA_INJ"),
                // Lot 10 du plan-9ec7f16d (23/12/2026) : RSURV et ISURV de RIG v2, dossier par dossier, ici avec les relances ; « Surveillances » a déjà ses huit écrans (MenuGestesCheck).
                new("Relances des surveillances", "choisir les dossiers à relancer", "PROC_RSURV"),
                new("Relances des sociétés sans activité", "sans activité depuis deux ans", "PROC_SSAC2A"),
                new("Injonctions des surveillances", "choisir les dossiers à enjoindre", "PROC_ISURV"),
                new("Bilans en rejet",        "comptes annuels refusés",            "PROC_REJETS_BILANS"),
                new("Chiffres d'un dossier",  "données financières RCS",            "PROC_VCHIFFRES"),
                // Plan-2e5c5f29, lot 1 : les ordonnances presidentielles (JROP : 26 % des demandes MJUD depuis 2025, G38DCAORDRETDEP), faites en
                // series ; l'ecran « Modifier une instance » ouvert sur leur groupe.
                new("Ordonnances présidentielles", "ordonnances du président, une à une", "PROC_MJUD", "Ordonnances présidentielles")
            ])
        ]),
        // DBE.
        new("DBE", "rcs", "B",
        [
            new("",
            [
                new("Dépôts bénéficiaires",   "actes BEN",                          "PROC_DASBEN"),
                new("Relances bénéficiaires", "DBE en retard",                      "PROC_DBE_RELANCE"),
                new("Injonctions bénéficiaires", "injonction DBE",                  "PROC_DBE_INJ"),
                new("Rappels RBE",            "registre des bénéficiaires",         "PROC_SRBE_RAPPEL"),
                new("Divergences BEN",        "alertes de cohérence",               "PROC_DBEN_ALERT"),
                new("Bénéficiaires d'un dossier", "les BE d'une société",           "PROC_BE"),
                new("Rechercher un bénéficiaire", "consultation BEN",               "PROC_BEN"),
                // Plan-2e5c5f29, lot 1 : les ordonnances presidentielles du DBE (G38DBEORDRETNPAI, G38DBEINJREQUETE), comme au DCA.
                new("Ordonnances présidentielles", "ordonnances du président, une à une", "PROC_MJUD", "Ordonnances présidentielles")
            ])
        ]),
        // DAS.
        new("DAS", "rcs", "A",
        [
            new("",
            [
                new("Dépôts d'actes RCS",     "actes déposés au registre",          "PROC_DAS"),
                new("Rétention d'actes",      "actes retenus au dépôt",             "PROC_ACTRET"),
                new("Actes rejetés",          "rejets Infogreffe",                  "PROC_ACTREJ"),
                new("Actes web non transmis", "commandes web bloquées avant la GED", "PROC_ACTREJ_CMD_WEB"),
                new("Actes numérisés",        "ce que le scanner a produit",        "PROC_ACTES_NUM"),
                // PARAPH de RIG v2 (lot 7 du plan-9ec7f16d, 23/12/2026).
                new("Paraphe des livres",     "registres cotés et numérotés",       "PROC_PARAPH"),
                // DCOFFRE (meme lot) ; ici, avec les depots : « Procédures collectives » et « Suivis » ont leurs huit ecrans.
                new("Dépôts reçus au coffre-fort", "documents des mandataires",    "PROC_DCOFFRE"),
                // Lot 4 du plan-30d57fd7 : XDAS de RIG v2.
                new("Correction d'un dépôt d'actes", "actes, évènements, date, INPI", "PROC_XDAS")
            ])
        ]),
        // SURV, RNSURVDEMAT, CJRECT (lot 14 du plan-0b5d53ce, Pont/EcransGeneres/Surveillances.cs). Une operation a elles : « Formalites »
        // arrive a huit ecrans avec le lot 11 (PROC_IMMAT, le maximum de MenuGestesCheck), et RIG v2 range les controles du casier dans la
        // bibliotheque des surveillances (ULT_EHEURTIER_SURV).
        new("Surveillances", "rcs", "V",
        [
            new("",
            [
                new("Console des surveillances", "relancer et enjoindre par lot", "PROC_SURV"),
                new("Retour de notification démat", "LRAR électroniques revenus", "PROC_RNSURVDEMAT"),
                new("Correction du casier judiciaire", "rejets du casier national", "PROC_CJRECT"),
                // Lot 9 du plan-9ec7f16d (23/12/2026) : RA1, RB1, RB2, RD1, RADAC, ROF, RY, MOF, EDI_MOF et EDI_ROF de RIG v2. Avec la console, qui radie déjà d'office par
                // lot : « Formalités » et « Dossiers RCS » ont leurs huit écrans (MenuGestesCheck).
                new("Radiation d'une entreprise", "commerçant, société, agent commercial", "PROC_RADIATION"),
                new("Radiation d'office",     "d'office, ou sur notification",      "PROC_ROF"),
                new("Mention d'office",       "cessation, terme, régularisation",   "PROC_MOF"),
                new("Mentions d'office du tribunal", "ce que les jugements demandent", "PROC_EDI_MOF"),
                // Lot 2 du plan-30d57fd7 (23/12/2026) : XACTION de RIG v2, a cote de « Correction du casier judiciaire » ; « Formalités » et « Dossiers RCS » ont leurs huit écrans.
                new("Correction d'une formalité", "annonce, évènements, mentions, dépôt", "PROC_XACTION")
            ])
        ]),
        // REGR, BODCP avec LBODCP, TRCJNRET de RIG v2 (lot 24 du plan-9ec7f16d, 23/12/2026) : ce que le registre edite sans dossier ouvert. Une operation a elles : « Formalités », « Dossiers RCS » et
        // « Surveillances » ont leurs huit ecrans (MenuGestesCheck).
        new("Registres et parutions", "rcs", "G",
        [
            new("",
            [
                new("Registres du RCS",       "chronologique, dépôts, certifié",    "PROC_REGR"),
                // LISTEPC, lot 39 : « Procédures collectives » a déjà ses huit écrans, le maximum.
                new("Registre des procédures collectives", "ouvertes, jugées ou closes entre deux dates", "PROC_LISTEPC"),
                // Lot 32 du plan-30d57fd7 : SURVPC de RIG v2 ; « Procédures collectives » et « Surveillances » ont leurs huit écrans.
                new("Échéances des procédures collectives", "fins de période d'observation, évènements attendus", "PROC_SURVPC"),
                new("Retours du casier judiciaire", "les listes des bulletins revenus", "PROC_TRCJNRET"),
                // Lot 4 du plan-30d57fd7 : XDCA de RIG v2 ; « DCA » a déjà ses huit écrans, le maximum.
                new("Correction d'un dépôt de comptes", "exercice, chiffres, confidentialité", "PROC_XDCA"),
                // TRA-014 (lot 37 du plan-78e3a1ea, Pont/EcranEtiquettes.cs) : RETIQ1 de RIG v2, menu RCS. Une édition sans dossier ouvert, donc ici depuis que « Dossiers RCS » a ses huit écrans avec MA1.
                new("Étiquettes des déclarations", "une étiquette par inscription du jour", "PROC_RETIQ1"),
                // Lot 23 du plan-30d57fd7 : SURV_PARAM de RIG v2 ; « Surveillances » a déjà ses huit écrans, le maximum.
                new("Réglages des surveillances", "console, relances, radiations d'office", "PROC_SURV_PARAM")
            ])
        ]),
        // VJUD, MJUD, MESIN, EF (enrolement), TRIDIG, GEDJUD.
        new("Affaires", "jud", "J",
        [
            new("",
            [
                new("Dossier judiciaire",     "instance, PC ou prévention",         "PROC_VJUD"),
                // Plan-2e5c5f29, lot 1 : la correction (PROC_XAFF) change ce que la modification ne change pas (OPE_CORRECT_INSTANCE) ;
                // « Modifier une instance » (PROC_MJUD) tient le reste, tous metiers confondus -- son entree sans groupe, sa pastille.
                new("Correction d'instance",  "référé, fond ou prévention",         "PROC_XAFF"),
                new("Enrôlement judiciaire",  "mettre l'affaire au rôle",           "PROC_CJUD"),
                new("Modifier une instance",  "parties, dates, événements, décision", "PROC_MJUD"),
                new("Mesure provisoire",      "inscrire une mesure en instance",    "PROC_MESIN"),
                // Lot 2 du plan-9ec7f16d (22/12/2026) : PROC_OPE de RIG v2, la requête au président saisie une à une ou reçue du Tribunal
                // digital (Pont/EcransGeneres/OrdonnancesPresident.cs).
                new("Nouvelle ordonnance présidentielle", "une requête au président",   "PROC_OPE"),
                new("Documents judiciaires",  "la GED du judiciaire",               "PROC_GEDJUD"),
                new("Tribunal digital",       "ce qui vient du portail",            "PROC_VTRID")
            ])
        ]),
        // PREAUD et PRECAB (le plumitif), GCONV, RETAUD et RETCAB : RIG v2 traite le cabinet du
        // juge dans PROC_PREAUD et PROC_RETAUD.
        new("Audiences", "jud", "R",
        [
            new("",
            [
                new("Rôles et cabinets",      "organiser les audiences à venir",    "PROC_GESTAUDS"),
                new("Composition",            "qui siège ce jour-là",               "PROC_COMPO"),
                new("Préparation d'audience", "plumitif avant l'audience",          "PROC_PREAUD"),
                new("Convocations",           "convoquer les parties",              "PROC_GCONV"),
                new("Mise au point chambres", "audiences de cabinet",               "PROC_MPCS"),
                new("Retour d'audience",      "saisir ce qui a été dit",            "PROC_RETAUD"),
                new("Délibérés",              "ce qui reste à rendre",              "PROC_LISTE_DELIBERES"),
                new("Audiences",              "les dates qui approchent",           "PROC_AUDIENCE")
            ])
        ]),
        // REDA, SIGNJUD, ORDOSIGN, EPENATTENTE, IMPLEG, EDT_DIFF.
        new("Décisions", "jud", "D",
        [
            new("",
            [
                new("Rédaction",              "écrire une décision",                "PROC_REDA"),
                new("Rédaction en masse",     "rédiger un lot de décisions",        "PROC_REDA_MASSE"),
                new("Destinataires",          "à qui part la décision",             "PROC_DEST_REDA"),
                new("Signature électronique", "signer les décisions",               "PROC_SIGNJUD"),
                new("Ordonnances à signer",   "la pile à signer",                   "PROC_ORDOSIGN"),
                // Lot 2 du plan-72560f4a (19/12/2026) : les publicites des deliberes, que RIG v2 traite apres le retour d'audience
                // (PROC_EPENATTENTE ; l'operation Audiences a deja ses 8 ecrans, MenuGestesCheck).
                new("Publicités en attente",  "publier ce que le délibéré a rendu", "PROC_EPENATTENTE"),
                // Lot 8 du plan-72560f4a (19/12/2026) : retire le 03/12, refait (1 162 demandes IMPLEG depuis 2025) -- les décisions d'une
                // audience dont la minute est éditée, imprimées en lot (Pont/EcransGeneres/ModifierEnvois.cs).
                new("Impression légale",      "les décisions d'une audience",       "PROC_IMPLEG"),
                new("Éditions différées",     "ce qui partira plus tard",           "PROC_EDT_DIFF")
            ])
        ]),
        // DEPPC, MPC et MODPC, CHM, CLOT, INTCREA.
        new("Procédures collectives", "jud", "P",
        [
            new("",
            [
                new("Nouvelle proc. collective", "PC ou prévention",                "PROC_NPC"),
                new("Dépôts d'événement PC",  "événement de PC ou prévention",      "PROC_DEP"),
                new("Dépôts PC en masse",     "traiter un lot de dépôts",           "PROC_DEPPCM"),
                new("Procédure collective",   "corriger une PC ou prévention",      "PROC_MPC"),
                // Lot 8 du plan-72560f4a (19/12/2026) : retire le 03/12, refait (1 694 demandes CHM depuis 2025) -- le juge-commissaire
                // remplacé dans toutes ses PC, une ordonnance du président par PC (Pont/EcransGeneres/ModifierAffaire.cs).
                new("Changer le juge-commissaire", "en masse, dans toutes ses PC",  "PROC_CHM"),
                new("Intégrer des créances",  "reprise en lot",                     "PROC_INTEGCREANCE"),
                new("Clôture",                "fermer une affaire terminée",        "PROC_CLOT"),
                // Plan-2e5c5f29, lot 1 : les ordonnances du juge-commissaire (JRJC : 43 % des demandes MJUD depuis 2025, 97 % en series de 10 et
                // plus) ; huit ecrans, le maximum : l'ecran par lot du lot 3 PREND cette place (Pont/EcransGeneres/OrdonnancesJugeCommissaire.cs) --
                // la serie cochee et rendue en un geste ; une instance a part s'ouvre de sa ligne dans « Modifier une instance » (Affaires).
                new("Ordonnances du juge-commissaire", "contestations de créances, en série", "PROC_ORDOJC")
            ])
        ]),
        // IPE.
        new("Injonctions de payer", "jud", "I",
        [
            new("",
            [
                new("Injonction de payer",    "créer une IP",                       "PROC_IPE"),
                new("Injonctions de payer",   "les IP en attente",                  "PROC_SURVIP"),
                new("Suivi des injonctions de payer", "signification, opposition, provision", "PROC_IPSUIVI"),
                // Plan-2e5c5f29, lot 1 : les instances d'injonction de payer (JRIP) dans « Modifier une instance ».
                new("Ordonnances d'injonction de payer", "les instances d'IP, une à une", "PROC_MJUD", "Injonctions de payer")
            ])
        ]),
        // L'ENDETTEMENT, deux boutons de huit ecrans (lot 9 du plan-502d009e, 31/12/2026), dans l'ordre du travail. Huit ecrans par operation (MenuGestesCheck) et sept
        // operations du tribunal au plus (operations.ts, OPERATIONS_AU_PLUS) : pas de troisieme. Les sources V2 de chaque ecran sont en tete de son descripteur.
        // D'abord l'inscription : la saisir, la retrouver, la faire vivre ; puis les lots recus par fichier.
        new("Endettement", "jud", "E",
        [
            new("",
            [
                new("Saisir une inscription", "nantissement, crédit-bail, gage, privilège…", "PROC_CINS"),
                new("Rechercher une inscription", "sa fiche et son historique",      "PROC_RECHERCHE_INSCRIPTIONS"),
                new("Renouveler une inscription", "avant sa péremption",            "PROC_REN"),
                new("Radier une inscription", "radiation totale sur un acte",       "PROC_RADINS"),
                new("Corriger une inscription", "tout son contenu, sa radiation",   "PROC_XINS"),
                new("Mentions en marge",      "porter une mention sur une inscription", "PROC_MMA"),
                new("Inscriptions en masse",  "contrôler et valider les lots reçus", "PROC_INS_M"),
                new("Surveillances reçues",   "accepter ou rejeter les demandes de surveillance", "PROC_INS_S")
            ])
        ]),
        // Puis ce qui se delivre et ce qui se tient a jour ; les gestes rares (Tresor, transfert, suppression) a la fin, la suppression en dernier.
        new("États et registres", "jud", "N",
        [
            new("",
            [
                new("État d'endettement",     "l'état d'un débiteur, néant compris", "PROC_ETATEND"),
                new("Registre des réquisitions", "les états délivrés sur une période", "PROC_RRME"),
                new("Statistiques des nantissements", "inscriptions, radiations, états, par type", "PROC_STATNANTI"),
                new("Créanciers répertoriés", "créer, corriger, désactiver un créancier habituel", "PROC_CREANREP"),
                new("Bateaux et navires",    "leur fiche, leurs copropriétaires, leur état", "PROC_BATEAU"),
                new("Renouveler le privilège du Trésor", "les inscriptions d'un débiteur", "PROC_RENTP"),
                new("Transférer des inscriptions", "d'un débiteur à un autre",      "PROC_TRA_INS"),
                // RSERP (lot 28 du plan-30d57fd7) : hors menu dans RIG v2, qui l'ouvre de son alerte ; « Endettement » a ses huit écrans.
                new("Rejets Serpent",         "ce qu'Experian a refusé",            "PROC_RSERP")
            ])
        ]),
        // SDEMATJUD, VNOTIF, FNIG, SUIVI_LRAR_DEMAT, COFFRE_FORT, TRANSDOC, REQUETES.
        new("Suivis", "surv", "S",
        [
            new("",
            [
                new("Suivi dématérialisation","ce qui est parti au JAL/BODACC",     "PROC_SDEMATJUD"),
                new("Notifications",          "échanges entre greffes",             "PROC_VNOTIF"),
                new("Demandes FNIG",          "alimenter le fichier des interdits", "PROC_FNIG"),
                new("Retours LRAR",           "accusés de réception",               "PROC_RETOURLRAR"),
                // Ecran NEUF de la V3 (lot 8 du plan-78e3a1ea, 20/12/2026) : PROC_JLR, PROC_BORDLRAR, PROC_RETOURLRAR et PROC_TraitementNpai
                // reunis (Pont/EcranRecommandes.cs ; regles : Serveur/Socle/Recommandes).
                new("Lettres recommandées",   "saisir, bordereau, retours, NPAI",   "PROC_RECOMMANDES"),
                new("Coffre-fort",            "les pièces mises à l'abri",          "PROC_COFFRE_FORT"),
                // Lot 8 du plan-72560f4a (19/12/2026) : retire le 03/12, refait (1 467 demandes TRANSDOC depuis 2025) -- les documents reçus
                // du tribunal digital et du coffre-fort, leur numéro d'affaire saisi (Pont/EcransGeneres/ModifierEnvois.cs).
                new("Documents à transmettre", "tribunal digital et coffre-fort",   "PROC_TRANSDOC"),
                new("Requêtes métier",        "exécuter une requête préparée",      "PROC_REQUETES")
            ])
        ]),
        // BOAP, BODCP, et BORENV avec BORCOR, TRANSBOD et XXBORENV de RIG v2 (lot 26 du plan-30d57fd7, 01/01/2027) : « Registres et parutions » avait ses huit écrans, le maximum.
        // Pas en « rcs » : une huitieme operation y replierait tout le registre en un seul bouton (OPERATIONS_AU_PLUS, operations.ts), comme « Corrections et suppressions » pour le tribunal.
        new("Annonces au BODACC", "surv", "O",
        [
            new("",
            [
                new("Envois au BODACC",       "préparer, contrôler, transmettre",   "PROC_BORENV"),
                new("Avis préalable au BODACC", "annoncer la vente d'un fonds",       "PROC_BOAP"),
                new("Parutions au BODACC",    "certificats de parution des ventes", "PROC_BODCP")
            ])
        ]),
        // XXAFF, XXAFFPR, XXPC, XXPRV, XXMESURE, XXSURV, XXSDCA (supprimer) ; XLIENPC, XLIENPR, CSDA, XXEXE, XNUMERO, XPARAPH (rattacher, corriger).
        // Lot 10 du plan-30d57fd7 (31/12/2026) : les gestes rares, deux ecrans pour tous (Pont/EcransGeneres/Corrections.cs).
        // Pas en « jud » : une huitieme operation y replierait tout le tribunal en un seul bouton (OPERATIONS_AU_PLUS, operations.ts). XXINS vient d'« États et registres ».
        new("Corrections et suppressions", "surv", "G",
        [
            new("",
            [
                new("Corriger ou rattacher",  "lien d'une affaire, dépôt mal placé, numéro, paraphe", "PROC_XLIENPC"),
                new("Supprimer une affaire, une procédure…", "saisie par erreur, avec son numéro", "PROC_XXAFF"),
                new("Supprimer une inscription", "saisie par erreur",               "PROC_XXINS")
            ])
        ]),
        // EXPRESSO, GESTCOMM : le parametrage de la facturation (lot 15 du plan-0b5d53ce, Pont/EcransGeneres/Expresso.cs) ; les
        // clients, l'encaissement, la banque et la comptabilite d'Expresso suivent (lots 21 a 26). Les tarifs : l'onglet « Gestion Tarifs »
        // d'Expresso (frmLeft.frm:1278-1284 : ARTGESTION, ARTGESTION2, ARTGROUPE, ARTTVA, ARTCAT, ARTEDITTARIF) ; une operation garde 3 a 8 ecrans.
        new("Tarifs", "compta", "T",
        [
            new("",
            [
                new("Articles tarifaires",    "prix et TVA de chaque article",      "PROC_ARTICLE"),
                new("Catégories d'articles",  "les catégories des articles",        "PROC_ARTCAT"),
                new("Groupes d'articles",     "TVA et compte de vente des articles","PROC_ARTGROUPE"),
                new("Charges",                "BODACC, INPI et débours",            "PROC_ARTGESTION2"),
                new("Taux de TVA",            "les taux et leurs comptes",          "PROC_ARTTVA"),
                new("Édition des tarifs",     "le tarif en vigueur, prix TTC",      "PROC_ARTEDITTARIF")
            ])
        ]),
        new("Expresso", "compta", "E",
        [
            new("",
            [
                new("Modes de paiement",      "codes, types et banques",            "PROC_GESTMODEPAIEMENT"),
                new("Paramètres du greffe",   "rompus, Trésor, RIB, lettres-chèques","PROC_PARAM"),
                new("Facturation Expresso",   "les paramètres de facturation",      "PROC_PARAMEXPRESSO"),
                new("Droits Expresso",        "les menus d'Expresso de chaque compte","PROC_GESTDROITSEXP")
            ])
        ]),
        // Les clients et les tiers payeurs d'Expresso (lot 21 du plan-0b5d53ce, Pont/EcransGeneres/ExpressoClients.cs) : la liste et la fiche des
        // clients en compte (CLIGESTION), la balance (CLIBALANCE), le relevé (CLIRELEVE), les factures impayées par lot (RELFACIMP), les tiers payeurs (PAYEURLISTE).
        // fix-ok: cause mesurée (MenuGestesCheck, 05/12/2026 : « Expresso garde entre 3 et 8 ecrans (lu : 9) ») : les cinq écrans font une opération à part,
        // « Clients » (domaine compta, comme Expresso), une liste sans titre. PROC_GCLIENT, PROC_RELCLI et PROC_GESTTIERSPAYEURS étaient dans Retires
        // (ménage du 03/12, 4beff5fb) ; leur rangement ici est la décision de l'utilisateur (« Expresso EN ENTIER », 03/12/2026). Lot 45 (11/12/2026) : les
        // clients divers (CLIDIVERS) et la provision d'un compte (CLIPROVI) complètent l'opération (huit écrans, le maximum).
        new("Clients", "compta", "L",
        [
            new("",
            [
                new("Clients en compte",      "la liste et la fiche des clients",   "PROC_GCLIENT"),
                new("Balance des clients",    "le solde de chaque client en compte","PROC_CLIBALANCE"),
                new("Relevé de compte",       "les relevés des clients en compte",  "PROC_RELCLI"),
                new("Factures impayées",      "relancer les factures par lot",      "PROC_FIMP"),
                new("Créances clients",       "état des créances hors comptes",     "PROC_CREANCESCLI"),
                new("Tiers payeurs",          "les payeurs principaux",             "PROC_GESTTIERSPAYEURS"),
                new("Clients divers",         "rechercher, corriger, fusionner",    "PROC_CLIDIVERS"),
                new("Provisionner un compte", "l'encaissement d'une provision",     "PROC_CLIPROVI")
            ])
        ]),
        // Les éditions des clients en compte d'Expresso (lot 40 du plan-0b5d53ce, Pont/EcransGeneres/ExpressoClients.cs) : la liste (CLILISTE), les
        // étiquettes (CLIETIQUETTE) et l'évolution du CA (CLIEVOLSOLDEW). Une opération à part : « Clients » a six écrans, le maximum est huit.
        new("Éditions des clients", "compta", "N",
        [
            new("",
            [
                new("Liste des clients",      "la liste imprimée des clients",      "PROC_CLILISTE"),
                new("Étiquettes des clients", "les étiquettes des clients cochés",  "PROC_CLIETIQUETTE"),
                new("Évolution du CA",        "le CA de chaque client, mois par mois","PROC_CLIEVOLSOLDE")
            ])
        ]),
        // Les encaissements et la banque d'Expresso (lot 22 du plan-0b5d53ce, Pont/EcransGeneres/ExpressoEncaissements.cs) : l'onglet « Gestion
        // commerciale » (GESTCOMM), les traitements journaliers (JCAISSE, JVENTE, REMBANQ, SUIVIENCAISS, ENCAISSRECH, NONUTIL), les lettres-chèques (LCGROUPEES,
        // LCCLTCPTE, EDCHQEMIS, ENCPERDUS), l'état d'une affaire (frmEtatAffaire, ouvert par la gestion commerciale) et
        // l'administration (GESTBANQ, LIBEREAFFAIRE) de frmLeft.frm. Ces écrans étaient dans Retires (ménage du 03/12, 4beff5fb) ; leur
        // rangement ici est la décision de l'utilisateur (« Expresso EN ENTIER », 03/12/2026). Une opération garde 3 à 8 écrans.
        new("Encaissements", "compta", "G",
        [
            new("",
            [
                new("Gestion commerciale",    "rejeter, annuler, commenter un encaissement","PROC_GCOM"),
                new("Recherche d'encaissements","retrouver un règlement, l'exporter",  "PROC_RECHENC"),
                new("Chèques rejetés",        "les rejets et leurs lettres",        "PROC_REJET"),
                new("Journal de caisse",      "les encaissements d'une période",    "PROC_JCAISSE"),
                new("Journal des ventes",     "les articles vendus d'une période",  "PROC_JVENTE"),
                new("Encaissements non utilisés","les trop-perçus à rembourser",   "PROC_NONUTIL"),
                new("État d'une affaire",     "factures, versements et tarifs d'une affaire","PROC_ETATAFFAIRE"),
                new("Libérer une affaire",    "les affaires restées ouvertes",      "PROC_LIBAFFAIRE")
            ])
        ]),
        // Lot 45 du plan-0b5d53ce (11/12/2026) : les comptes de tiers d'Expresso -- les trop-perçus des clients divers (TROPPERCU, frmGestTropPercus.frm),
        // les comptes des mandataires (CPTEMANDATAIRE, frmCpteMandataires.frm) et la centralisation des comptes avocats (CENTRAVOC,
        // FrmCentralisationCOmpteAvocat.frm). Une opération à part : « Banque » a déjà huit écrans, le maximum. Puis les statistiques des clients divers
        // (CLIDIVSTATS : les onglets « Stats » et l'export de frmGestClienDivers.frm), « Clients » étant plein à huit.
        new("Comptes de tiers", "compta", "U",
        [
            new("",
            [
                new("Trop-perçus",            "rembourser ou passer en profit",     "PROC_TROPPERCU"),
                new("Comptes des mandataires","les comptes PC de chaque tiers payeur","PROC_CPTEMANDATAIRE"),
                new("Centralisation des avocats","valider le mois, imprimer le compte","PROC_CENTRAVOC"),
                new("Statistiques des clients divers","doublons, inutilisés, export excel","PROC_CLIDIVSTATS")
            ])
        ]),
        new("Banque", "compta", "Q",
        [
            new("",
            [
                new("Remise en banque",       "le bordereau des encaissements",     "PROC_REMBANQ"),
                new("Suivi des encaissements","les soldes des comptes bancaires",   "PROC_SUIVIENCAISS"),
                new("Lettres-chèques groupées","rembourser les trop-perçus",        "PROC_LCGROUPEES"),
                new("LC des clients en compte","rembourser les comptes créditeurs", "PROC_LCCLTCPTE"),
                new("Lettres-chèques des notifications","payer les notifications aux greffes","PROC_EDNOTIF"),
                new("Chèques émis",           "les remboursements d'une période",   "PROC_EDCHQEMIS"),
                new("Chèques émis perdus",    "les lettres-chèques ratées ou perdues","PROC_ENCPERDUS"),
                new("Banques",                "comptes, modes et lettres-chèques",  "PROC_GESTBANQ")
            ])
        ]),
        // Les expertises, le BODACC, FIBEN et les statistiques d'Expresso (lot 26 du plan-0b5d53ce, Pont/EcransGeneres/ExpressoExpertises.cs) : l'onglet
        // « Expertises » de frmLeft.frm (:1322-1327 : EXPERTCOMPTES, EXPERTERB, EXPERTBALANCE, GESTBANQEXP, EXPERTTRANSFERT), puis BODACC (:1320),
        // RELVEBOD, EDIFIBEN et STATINTERNES (« Outils divers »), STATS, REGENLIGNE et VERIFBASE (« Administration »). Écrans neufs, décision de l'utilisateur (« Expresso EN
        // ENTIER », 03/12/2026). Une opération garde 3 à 8 écrans.
        new("Expertises", "compta", "X",
        [
            new("",
            [
                new("Comptes d'expertises",   "approvisionner, visualiser un compte","PROC_EXPERTCOMPTES"),
                new("Écritures des comptes d'expertises","réceptionner, modifier, supprimer","PROC_EXPERTECRITURES"),
                new("Rapprochement des expertises","pointer les écritures d'une banque","PROC_EXPERTERB"),
                new("Éditions des expertises","balance, journal, grand livre",      "PROC_EXPERTBALANCE"),
                new("Banques d'expertises",   "les comptes des consignations",      "PROC_GESTBANQEXP"),
                new("Transfert compte à compte","d'une banque d'expertise à l'autre","PROC_EXPERTTRANSFERT")
            ])
        ]),
        new("BODACC et statistiques", "compta", "O",
        [
            new("",
            [
                new("Gestion du BODACC",      "payer et suivre les factures BODACC","PROC_BODACCGESTION"),
                new("Relevé BODACC",          "les annonces du trimestre",          "PROC_RELVEBOD"),
                new("Rapport FIBEN",          "la transmission FIBEN du mois",      "PROC_EDIFIBEN"),
                new("Statistiques",           "encaissements et ventes d'une période","PROC_STATS"),
                new("Statistiques internes",  "judiciaires, procédures, web, activités","PROC_STATINTERNES"),
                new("Régénération d'une ligne d'édition","la ligne d'édition d'une facture","PROC_REGENLIGNE"),
                new("Vérification de la base","numérotation et cohérence des factures","PROC_VERIFBASE")
            ])
        ]),
        // Les comptes des procédures collectives, les créances et le Trésor d'Expresso (lot 24 du plan-0b5d53ce, Pont/EcransGeneres/ExpressoPc.cs) :
        // l'onglet « Procédures coll. » de frmLeft.frm (m_InitListbar :1237-1250 et LancementOutil :790-850 : PCENCAISS, FACTPCMASSE,
        // FACTPCMASSEACTE, PAYEURAFFECT, PCORDTRESOR, GESTPCTPG, PCETAT, PCLENCAISS) et l'ajout d'une créance (frmCreanceNouvelle, onglet
        // « Intégration automatique des créances »). Rangement décidé par l'utilisateur (« Expresso EN ENTIER », 03/12/2026). Une opération garde
        // 3 à 8 écrans : les saisies et la gestion des comptes dans « Comptes PC », les créances (frmCreanceNouvelle, frmCreanceControle,
        // frmCreanceConstestation, frmCreancesReedit) dans « Créances PC », le Trésor et les états dans « Trésor et états PC ».
        new("Comptes PC", "compta", "O",
        [
            new("",
            [
                new("Provision multi-compte PC","un encaissement sur plusieurs comptes","PROC_PCENCAISS"),
                new("Saisie rapide de factures PC","une facture par ligne",          "PROC_FACTPCMASSE"),
                new("Saisie rapide d'actes d'huissiers","les actes, débours seuls",  "PROC_FACTPCMASSEACTE"),
                new("Tiers payeur par défaut", "le compte et le payeur d'une PC",    "PROC_PAYEURAFFECT"),
                new("Gestion des comptes PC",  "relevé, sommeil, perte et profit, avoir","PROC_RELCPTEPC"),
                new("Affectation des écritures PC","le tiers payeur de chaque écriture","PROC_PCCHANGEPYEUR")
            ])
        ]),
        new("Créances PC", "compta", "K",
        [
            new("",
            [
                new("Créances d'une PC",       "ajouter une créance admise ou contestée","PROC_CREANCEPC"),
                new("Contrôle des créances en attente","contrôler puis intégrer les créances","PROC_CREANCECTRL"),
                new("Créances intégrées d'une PC","rééditer ou supprimer une créance","PROC_CREANCESREEDIT")
            ])
        ]),
        new("Trésor et états PC", "compta", "H",
        [
            new("",
            [
                new("Ordonnances au Trésor",   "demander au Trésor les comptes dus", "PROC_PCORDTRESOR"),
                new("Demandes d'ordonnance au Trésor","créer, suivre et payer les demandes","PROC_ORDOTPG"),
                new("PC demandées au Trésor",  "refaire une demande au Trésor",      "PROC_PCTPG"),
                new("État des comptes PC",     "facturé et encaissé par tiers payeur","PROC_PCETAT"),
                new("Liste des encaissements PC","les provisions des comptes PC",    "PROC_PCLENCAISS"),
                new("Écritures par tiers payeur","les tiers payeurs en dû et leur relevé","PROC_RECAPPCPYEUR"),
                new("Ventilation du coût des PC","huissiers, journal, notifications…","PROC_PCREPART")
            ])
        ]),
        // La comptabilité générale et la TVA d'Expresso (lot 23 du plan-0b5d53ce, Pont/EcransGeneres/ExpressoComptabilite.cs) : le menu « compta » de
        // frmLeft.frm:1067-1133 (CPTPLAN, COMPTA_JOURNAUX, COMPTA_EXERCICE, COMPTA_ECRITURES et ses fenêtres -- pièces, modèles, recherche, import --,
        // CLOTJOURNAUX, COMPTAFOURN et ses lettres-chèques ; PASSAGE_COMPTA, ETAT_RAPPROCHEMENT, EDITION), FIGER_EXP (:734-738), JTVA (:905-908) et
        // MOULINETTEPC (:977-980). Trois opérations : une opération garde 3 à 8 écrans. Rangement voulu par l'utilisateur (« Expresso EN ENTIER »,
        // 03/12/2026).
        new("Comptabilité", "compta", "K",
        [
            new("",
            [
                new("Saisie des écritures",   "une pièce, ou des pièces par lot",   "PROC_COMPTA_ECRITURES"),
                new("Pièces comptables",      "reprendre, copier, contrepasser",    "PROC_COMPTA_PIECES"),
                new("Recherche d'écritures",  "retrouver une écriture, l'exporter", "PROC_COMPTA_RECHERCHE"),
                new("Modèles d'écritures",    "les pièces types et leur échéance",  "PROC_COMPTA_MODELES"),
                new("Import d'écritures",     "intégrer le fichier d'un cabinet",   "PROC_COMPTA_IMPORT"),
                new("Clôture des journaux",   "figer les écritures d'un mois",      "PROC_CLOTJOURNAUX")
            ])
        ]),
        new("Plan et exercices", "compta", "H",
        [
            new("",
            [
                new("Plan comptable",         "les comptes et leur nature",         "PROC_CPTPLAN"),
                new("Journaux comptables",    "contrepartie, compteur, favoris",    "PROC_COMPTA_JOURNAUX"),
                new("Exercices comptables",   "ouvrir, pré-clôturer, clôturer",     "PROC_COMPTA_EXERCICE"),
                new("Fournisseurs",           "payés par lettre-chèque",            "PROC_COMPTAFOURN"),
                new("LC des fournisseurs",    "éditer les lettres-chèques",         "PROC_COMPTA_LCFOURN"),
                new("Correction d'erreur",    "PC sans client, factures sans demande","PROC_MOULINETTEPC")
            ])
        ]),
        new("Trésorerie et TVA", "compta", "U",
        [
            new("",
            [
                new("Comptabilisation des journées","figer factures et encaissements","PROC_FIGER_EXP"),
                new("Passage en comptabilité","transférer les remis en banque",     "PROC_PASSAGE_COMPTA"),
                new("Rapprochement bancaire", "pointer les relevés de banque",      "PROC_ETAT_RAPPROCHEMENT"),
                new("Éditions comptables",    "journal, grand livre, balance",      "PROC_COMPTA_EDIT"),
                new("Édition de TVA",         "l'état mensuel de TVA",              "PROC_JTVA")
            ])
        ])
    ];

    /// <summary>Les ecrans portes qu'aucune operation ne range, mais qu'un autre chemin ouvre : une alerte de l'accueil,
    /// la barre d'actions d'une affaire, un autre ecran, ou l'aide de la premiere ouverture. Le catalogue par gestes
    /// (« Ouvrir », « Trouver », « Modifier »...) qui les montrait est retire du menu le 02/12/2026 ; ceux que SEULE la
    /// recherche ouvrait encore sont retires de la V3 le 03/12/2026 (<see cref="Retires"/>).</summary>
    public static readonly EntreeMenu[] HorsOperations =
    [
        new("Courrier du jour",                  "le papier entré ce matin",                "PROC_ARRIVEE"),
        new("Réquisitions",                      "commander des documents",                 "PROC_REQUI"),
        new("Dépôts au tribunal",                "les dépôts judiciaires",                  "PROC_DEPOTJUD"),
        new("Documents de l'affaire",            "la GED de l'affaire",                     "PROC_DOC_DEMAT"),
        new("Contrôle des scans",                "vérifier avant de valider",               "PROC_CONTROLE_VIDIGED"),
        new("Fiches en conflit",                 "modifiées dans les deux RIG",             "PROC_FICHES_CONFLIT"),
        new("Archivage",                         "archiver ou radier",                      "PROC_ARCHIRAD"),
        new("Factures",                          "ce qui est dû",                           "PROC_FACTURE"),
        new("Modifier une créance",              "corriger une déclaration",                "PROC_MODCREANCE"),
        new("Encaissements",                     "ce qui est rentré",                       "PROC_ENCAISS"),
        new("Acteurs judiciaires",               "juges, parquet, intervenants",            "PROC_ACTEUR_JUD"),
        new("Fiche client",                      "le détail d'un client",                   "PROC_FCLIENT"),
        new("Actualités",                        "les messages de l'accueil",               "PROC_ACTUALITES"),
        new("Premiers pas",                      "les gestes principaux de la V3",          "PROC_PREMIERS_PAS"),
        new("Ancienne touche, nouvelle touche",  "les raccourcis de l'ancien RIG",          "PROC_TOUCHES"),
        new("Messagerie",                        "les envois automatiques",                 "PROC_GESTEMAIL"),
        // Ecran NEUF de la V3 (demande du 21/12/2026, conv-3050 ; branche sur les modeles du greffe le 22/12, conv-3072) : modifier les courriers sans Word --
        // champs du dossier, passage commun a plusieurs modeles, essai sur de vrais dossiers, versions (web/src/ecrans/EcranModelesCourriers.tsx).
        new("Modèles de courriers",              "modifier un courrier sans Word",          "PROC_MODELES_COURRIERS"),
        // Retire le 03/12/2026, REMIS au lot 5 du plan-78e3a1ea (TRA-017, 20/12/2026) : la date du greffe que prennent les traitements
        // (Pont/EcransGeneres/Configurer.cs ; regles : Serveur/Socle/Reglages/DatesTravail.cs).
        new("Dates de travail",                  "la date du greffe",                       "PROC_GESTDATE"),
        // Ecran NEUF de la V3 (demande du 09/12/2026) : le scanner de l'agent ; ouvert aussi par la boite a outils de la barre du bas.
        new("Paramètres",                        "le scanner de l'agent",                   "PROC_PARAMETRES"),
        // Ecran NEUF de la V3 (lot 13 du plan-78e3a1ea, SED-004 a SED-007) : files, lots, imprimantes du greffe, impressions retenues
        // (Pont/EcranImpressions.cs). Hors des operations : « Formalités », « Décisions » et « Suivis » ont leurs 8 ecrans (MenuGestesCheck).
        new("Impressions",                       "files, lots, imprimantes, en attente",    "PROC_IMPRESSIONS"),
        // Ecran NEUF de la V3 (pilote de la recherche nationale, plan-d1422f81 lot 4, 10/12/2026) : qui voit quoi dans la recherche
        // « Dans tous les greffes ». Pres des reglages : « Reglages du greffe » (PROC_REGLAGES_GREFFE) est retire depuis le 03/12/2026.
        new("Qui voit quoi",                     "la recherche dans les autres greffes",    "PROC_VISIBILITE_RECHERCHE"),
        // GESTROLE de RIG v2 (lot 26 du plan-30d57fd7, 01/01/2027, Pont/EcransGeneres/ComptesEtRoles.cs). Hors des opérations : un réglage du greffe, pas un travail du terrain.
        new("Rôles et droits",                   "ce que chaque rôle ouvre, et à qui",      "PROC_ROLE")
    ];

    /// <summary>Les ecrans RETIRES de la V3 le 03/12/2026 (conv-2336), a la demande de l'utilisateur : hors du menu depuis le
    /// 02/12/2026, seule la recherche les ouvrait encore. Leur ecran, leur pont et leur lecture en base sont supprimes ; ne
    /// reste que leur code, pour que la fiche « Ancienne touche, nouvelle touche » dise de leurs touches qu'elles ne sont
    /// pas reprises (Pont/EcranCorrespondances.cs) au lieu de les annoncer « a venir ». Seule exception : PROC_UTILISATEUR, dont
    /// l'écran, les gestes et le jeu d'essai sont écrits depuis le 01/01/2027 ; l'utilisateur a confirmé ce jour-là qu'il reste hors du menu.</summary>
    public static readonly IReadOnlySet<string> Retires = new HashSet<string>
    {
        "PROC_JOIN", // Jonction d'instances
        "PROC_NF", // Nouvelle formalite
        "PROC_CORDJRCS", // Ordonnance d'enrolement
        "PROC_RECHAFF", // Mes affaires
        "PROC_REGJUD", // Registres judiciaires
        "PROC_RECHERCHE_GED", // Documents
        "PROC_PDF", // Voir un PDF
        "PROC_IMAGE", // Voir une image
        "PROC_TARIFS", // Tarifs
        "PROC_VFNIG", // Interdits de gerer
        "PROC_FIBEN", // FIBEN
        "PROC_UTILISATEUR", // Comptes des agents
        "PROC_MDJUD", // Mots directeurs
        "PROC_MODIF_REPER", // Repertoire
        "PROC_PARTIES", // Parties d'une instance
        "PROC_XLIEN", // Liens entre PC
        "PROC_CHORGANESENMASSE", // Changer les organes
        "PROC_DEBITEURS_MULTIPLES", // Debiteurs multiples
        "PROC_DJ_OCCULTATIONS", // Occultations
        "PROC_COURRIER_DIVERS", // Courriers divers
        "PROC_COURRIERM", // Courriers en masse
        "PROC_PDF_WRITER", // Pivoter des pages
        "PROC_NUM", // Documents ocerises
        "PROC_BORDLR", // Bordereaux LR
        "PROC_TRAITEMENTNPAI", // Courriers revenus NPAI
        "PROC_ENV_JAL", // Envoi JAL / BODACC
        "PROC_GESTBOD", // Publications BODACC
        "PROC_SURVBOD", // Surveillance BODACC
        "PROC_PAPERCUT", // File d'impression
        "PROC_POOLEDITION", // File des editions
        "PROC_SUIVI_IMPRESSION", // Suivi d'impression
        "PROC_RELANCEFILE", // Relancer un fichier
        "PROC_RELANCELOT", // Relancer un lot
        "PROC_LISTEEXCEL", // Export Excel
        "PROC_TAXESETTOURS", // Taxes et tours de role
        "PROC_ROFSURVEILLANCES", // Radiations d'office
        "PROC_REJETSKBISXML", // Kbis XML rejetes
        "PROC_SURVMES", // Mesures
        "PROC_GESTLOT", // Lots
        "PROC_HISTORIQUE_ANCIEN_RIG", // Historique de l'ancien RIG
        "PROC_STAT", // Statistiques
        "PROC_XPILOTAGE", // Pilotage
        "PROC_STATCA", // Statistiques cour d'appel
        "PROC_NUMEROS_MANQUANTS", // Numeros manquants
        "PROC_FACTREEDIT", // Refacturation
        "PROC_INPIPAY", // Reversements INPI
        "PROC_GINPI", // Formalites INPI
        "PROC_ADDCREANCE", // Ajouter une creance
        "PROC_JLR", // Livre de repertoire
        "PROC_VLETTRAGE", // Lettrage
        "PROC_COMPTABILISATION", // Figer les ecritures
        "PROC_CERTIF", // Certification NF525
        "PROC_EXPERT", // Experts
        "PROC_MANDATAIRE", // Mandataires
        "PROC_GDEST_INST", // Destinataires institutionnels
        "PROC_RAPPACTEUR", // Rapprocher des acteurs
        "PROC_SUPP_ACTEUR_JUD", // Remplacer un acteur
        "PROC_CNI", // Non-inscrits
        "PROC_ACCUEIL_PARAM", // Mon accueil
        "PROC_WIKI", // Aide du greffe
        "PROC_WEB_BROWSER", // Page web interne
        "PROC_CERTIFICAT", // Certificat NF525 de la V3
        "PROC_GTABREF", // Tables de reference
        "PROC_GED_NATURE_DOC", // Natures de document
        "PROC_CABINET", // Cabinets
        "PROC_PARAM_IP", // Codes chefs IP
        "PROC_REDAA", // Modeles de redaction
        "PROC_COMPTEURS_NUM", // Compteurs de numeros
        "PROC_REGLAGES_GREFFE", // Reglages du greffe
        "PROC_EDIT_MAQUETTE", // Modeles d'edition
        "PROC_SCEAU", // Sceaux
        "PROC_MAIL_LOT1", // Courriels envoyes
        "PROC_PARAM_LISTEEXCEL", // Listes Excel
        "PROC_IA", // Analyse IA
        "PROC_CFENET_RET", // Retours CFE-NET
        "PROC_EDI_RPVAINS", // EDI RPVA
        "PROC_EDI_RPJC_TRCNC", // EDI RPJC
        "PROC_EDI_RPJC_INS", // EDI RPJC inscriptions
        "PROC_EDI_RPJC_REN", // EDI RPJC renvois
        "PROC_BORNE", // Bornes d'accueil
        "PROC_IMP_WIN", // Imprimantes du greffe
        "PROC_SUPERVISION", // Supervision
    };

    /// <summary>LES MOTS DU GREFFIER pour un ecran que son nom ne porte pas (lot 9 du plan-502d009e, 31/12/2026) : Ctrl K « nantissement » doit ouvrir la saisie
    /// et la recherche d'une inscription. Le nom reste premier : ces mots s'ajoutent a la recherche des ecrans (PlanTravail.TraitementsPour).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> MotsDuGreffier = new Dictionary<string, string[]>
    {
        ["PROC_CINS"] = [.. Suretes, "nouvelle inscription", "bordereau"],
        ["PROC_RECHERCHE_INSCRIPTIONS"] = [.. Suretes, "consulter une inscription", "historique"],
        ["PROC_ETATEND"] = ["état des inscriptions", "certificat de nantissement", "nantissement", "crédit-bail", "gage", "privilège", "état néant"],
        ["PROC_RADINS"] = ["radiation", "mainlevée"],
        ["PROC_REN"] = ["renouvellement", "péremption"],
        ["PROC_XINS"] = ["correction d'inscription", "rectifier une inscription"],
        ["PROC_MMA"] = ["mention marginale", "mention en marge", "subrogation", "cession de rang", "antériorité"],
        ["PROC_INS_M"] = ["lots d'inscriptions"],
        ["PROC_CREANREP"] = ["créancier habituel"],
        ["PROC_BATEAU"] = ["hypothèque maritime", "hypothèque fluviale", "navire"],
        ["PROC_XXINS"] = ["suppression d'inscription"],
        ["PROC_TRA_INS"] = ["transfert d'inscriptions"],
        ["PROC_RSERP"] = ["experian", "rejets experian", "inscriptions refusées"],
        ["PROC_BORENV"] = ["bordereau bodacc", "transmettre au bodacc", "régénérer un bordereau", "supprimer un bordereau", "envoi automatique", "annonces à envoyer"],
        ["PROC_XXAFF"] = ["supprimer une instance", "supprimer une prévention", "supprimer une mesure", "supprimer une relance", "libérer un numéro"],
        ["PROC_XLIENPC"] = ["lien avec une procédure", "lien avec une prévention", "déplacer un dépôt", "changer l'exercice d'un dépôt", "libérer un numéro", "corriger un paraphe"],
    };

    private static string[] Suretes =>
        ["nantissement", "crédit-bail", "gage", "privilège", "sûreté", "warrant", "location", "réserve de propriété", "hypothèque", "protêt", "sécurité sociale", "inaliénabilité"];

    /// <summary>Toutes les entrees : les ecrans des operations, puis les ecrans hors operation, puis les
    /// entrees qui ouvrent un ecran sur un groupe (<see cref="EntreeMenu.Groupe"/>). C'est ce qu'on cherche
    /// par son code (nom d'un ecran, favori, palette) : la premiere entree d'un code est celle SANS groupe,
    /// qui nomme l'ecran (« Modifier une instance », pas « Ordonnances présidentielles »). Le menu affiche,
    /// lui, <see cref="Moments"/>.</summary>
    public static readonly EntreeMenu[] Toutes =
        [.. Moments.SelectMany(m => m.Ecrans).Where(e => e.Groupe is null), .. HorsOperations,
         .. Moments.SelectMany(m => m.Ecrans).Where(e => e.Groupe is not null)];

    /// <summary>L'OPERATION du menu (« DCA ») qui range un ecran, ou null pour un ecran hors
    /// operation (<see cref="HorsOperations"/>, PROC_TACHES_LOT ouvert par une alerte de lot).
    /// L'onglet de l'ecran en porte la pastille (19/11/2026) : on reconnait d'un coup d'oeil ce
    /// qu'on est venu y faire, aux couleurs du menu. Un ecran que plusieurs operations rangent
    /// (« Modifier une instance ») prend celle de son entree SANS groupe (« Affaires ») : ouvert
    /// d'ailleurs que par une entree a groupe, il n'est pas une instance du DCA. L'onglet ouvert par
    /// une entree a groupe garde, lui, la pastille de l'operation de cette entree (Pont/PlanTravail.cs).</summary>
    public static MomentMenu? VerbeDe(string code)
        => Moments.FirstOrDefault(m => m.Ecrans.Any(e => e.Code == code && e.Groupe is null))
           ?? Moments.FirstOrDefault(m => m.Ecrans.Any(e => e.Code == code));

    /// <summary>L'entree de l'operation <paramref name="operation"/> qui porte le code <paramref name="code"/>
    /// (une operation ne range pas deux fois le meme ecran, MenuGestesCheck), ou null.</summary>
    public static EntreeMenu? EntreeDe(string operation, string code)
        => Moments.FirstOrDefault(m => m.Titre == operation)?.Ecrans.FirstOrDefault(e => e.Code == code);
}

namespace RigV3Desktop.Pont.EcransGeneres;

// LES RADIATIONS ET LES MENTIONS D'OFFICE AU REGISTRE (lot 9 du plan-9ec7f16d, 23/12/2026) : les processus EDI_MOF, EDI_ROF, ROF, MOF, RY, RA1, RB1, RB2,
// RD1 et RADAC du moteur VB6 de RIG v2 (MODELE_PROCESSUS de RIG_DEV). Ce que chaque écran écrit : Serveur/Socle/EcransGeneres/
// EcrivainMentionsOfficeTribunal.cs et EcrivainRadiationRcs.cs. La radiation d'office PAR LOT d'une surveillance reste à la « Console des surveillances ».
//
// Les lignes sont une démonstration ANONYME (noms fictifs).
public sealed class DomaineRadiations : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // EDI_MOF « Mention d'Office EDI » et EDI_ROF « Radiation d'Office EDI » : 2 989 depuis 2025, que le robot de RIG v2 passait chaque jour à 16 h.
        new DescripteurEcran
        {
            Code = "PROC_EDI_MOF", Titre = "Mentions d'office du tribunal", Sujet = "mentions et radiations d'office",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un dossier, une procédure, une dénomination…",
            Criteres = ["Numéro de gestion", "N° de la procédure", "Date d'effet"],
            Valider = "Inscrire au registre",
            Gestes = ["Inscrire au registre"],
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À inscrire", "En cours", "Inscrite"), new EtatEcran("EnAttente", "À venir", "en-attente")],
            Groupes = ["Radiations", "Mentions"],
            Sections =
            [
                Marche("Évènement de procédure", "Un jugement d'une procédure collective demande une mention, ou une radiation, au dossier de l'entreprise au registre. L'évènement validé la met ici, avec son texte.", true,
                    "Dossier", "Procédure", "Évènement", "Date d'effet"),
                Marche("Formalité au registre", "« Inscrire au registre » crée la demande, l'inscription et sa mention. Une radiation radie le dossier au jour du geste ; un dossier déjà radié reçoit une simple mention. Une ligne refusée reste à inscrire, avec sa raison.", true,
                    "Numéro d'inscription", "Mention"),
                Marche("Éditions", "L'extrait et le certificat partent dans la file des éditions, aux nombres réglés par le greffe.", false,
                    "Extrait Kbis", "Certificat"),
            ],
            Lignes =
            [
                Ligne("ALPES MENUISERIE", "Dossier 2024 B 00531 · procédure 2026RJ0036 · clôture pour insuffisance d'actif · effet au 24/03/2026", "Radiations", "AFaire"),
                Ligne("DURAND Paul", "Dossier 2021 A 00451 · procédure 2025RJ0190 · clôture pour insuffisance d'actif · effet au 24/03/2026", "Radiations", "AFaire"),
                Ligne("GARAGE DU PONT", "Dossier 2017 B 00312 · procédure 2025RJ0047 · liquidation judiciaire · effet au 24/03/2026", "Mentions", "AFaire"),
                Ligne("CAFÉ DES HALLES", "Dossier 2019 B 01210 · procédure 2026RJ0011 · redressement judiciaire · effet au 02/04/2026", "Mentions", "EnAttente"),
                Ligne("TRANSPORTS VALLIER", "Dossier 2015 B 00098 · procédure 2024RJ0388 · plan de sauvegarde · inscrite le 20/03/2026", "Mentions", "Validee", 0, 1, 2),
                Ligne("ISÈRE CONSEIL", "Dossier 2020 B 00777 · procédure 2024RJ0120 · clôture pour insuffisance d'actif · inscrite le 19/03/2026", "Radiations", "Validee", 0, 1, 2),
            ],
        },
        // RA1, RB1, RB2, RD1 et RADAC : 3 658 radiations demandées par l'entreprise depuis 2025, presque toutes venues du guichet unique (INPI).
        new DescripteurEcran
        {
            Code = "PROC_RADIATION", Titre = "Radiation d'une entreprise", Sujet = "radiations demandées",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, une dénomination, un SIREN…",
            Criteres = ["N° de la demande", "Dénomination ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Valider la radiation",
            Rang = 1,
            Etats = EtatsOffice("Radiée"),
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            Marches =
            [
                Marche("Demande reçue", "Le numéro (D…) d'une demande de radiation : commerçant (RA1), société commerciale (RB1), société civile (RD1), groupement (RC1), immatriculation secondaire (RB2, RD2, RC2, RA2), EIRL (RI1) ou agent commercial (RADAC). Vide, la date d'arrivée est celle de la demande.", true,
                    Champ.Requis("N° de la demande"), Champ.Date("Date d'arrivée")),
                Marche("Dossier RCS", "Vide : le dossier de la demande. Un dossier déjà radié est refusé.", false,
                    "Numéro de gestion"),
                Marche("Radiation", "Le dossier est radié au jour de la validation, et cessé à la date d'effet s'il ne l'était pas encore. Le motif se choisit pour une société ; vide, c'est RADI pour un commerçant, RAC pour un agent commercial et RAPM2 (RADI2 pour un commerçant) pour une secondaire. Les établissements d'une société ou d'un agent commercial encore ouverts sont fermés (le siège aussi, pour une fusion). Le texte vide est celui du motif ; un texte à compléter vous est rendu ici.", true,
                    Champ.Liste("Motif", "RADI — cessation d'activité d'un commerçant ou d'une EIRL", "RAPM — clôture de la liquidation", "RTUPA — transmission universelle du patrimoine", "RAFU — fusion", "RAPM2 — fermeture de l'établissement secondaire", "RADI2 — fermeture de l'établissement secondaire d'un commerçant",
                        "RAC — radiation d'un agent commercial"),
                    Champ.Requis("Date d'effet"), Champ.Date("Date de cessation d'activité"), Champ.Date("Date de l'assemblée"), Champ.Date("Fin de l'emploi de salariés"),
                    Champ.Liste("Devenir de l'établissement principal", "Fermé", "Supprimé", "Vendu", "Autre"), Champ.Zone("Texte de la mention")),
                Marche("Actes déposés", "Les pièces déposées avec la radiation d'une société (clôture ou fusion), une ligne chacune : l'abrégé de la pièce dans RIG v2 (AGE, AGO, DASU, CCLO comptes de clôture, RAPP rapport…) et sa date (jj/mm/aaaa).", false,
                    Champ.ListeEditable("Actes déposés", "Pièce", "Date de l'acte")),
                Marche("Facturation", "La radiation d'une société ou d'un agent commercial est facturée au client choisi (son abrégé). Celle d'un commerçant et une transmission universelle sont gratuites, sauf après une réclamation ou si vous saisissez des articles. « Vérifier » pose les articles ici, modifiables avant « Valider ». Sans mode de paiement, la facture reste due au compte du client.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
                Marche("Éditions", "À la validation partent dans la file des éditions : la lettre d'envoi, la facture, l'extrait et, si des actes sont déposés, leur certificat. L'annonce BODACC est préparée pour un commerçant et une société. Cochez « Sans … » pour en retirer une.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans Kbis"), Champ.Case("Sans certificat de dépôt"), Champ.Case("Sans annonce BODACC"), Champ.Case("Notification à un autre greffe")),
                Marche("Réclamation ou refus", "Décision vide : la radiation est validée. Sinon le motif est obligatoire et rien n'est radié : la demande passe en réclamation, en attente ou refusée, avec sa lettre. Un refus est facturé. Une demande en réclamation ou en attente se valide, ou se refuse, avec la date de réception de la réponse.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), Champ.Date("Date de réception"),
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client"), Champ.Case("Copie de la lettre au CFE")),
            ],
            ChampsParLigne = ["Demande reçue › N° de la demande", "Demande reçue › Date d'arrivée", "Radiation › Date d'effet"],
            Lignes =
            [
                Ligne("BOULANGERIE DES ALPES", "Dossier 2015 B 00712 · reçue le 20/03/2026", "Guichet unique (INPI)", "AFaire"),
                Ligne("MARTIN Claire", "Dossier 2021 A 00318 · commerçant · reçue le 19/03/2026", "Guichet unique (INPI)", "AFaire"),
                Ligne("SCI DU VERCORS", "Dossier 2009 D 00144 · société civile · en réclamation", "Guichet", "EnAttente", 0, 6),
                Ligne("ISÈRE CONSEIL", "Dossier 2020 B 00777 · radiée le 19/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 4),
                Ligne("PETIT Marc", "Dossier 2018 AC 00052 · agent commercial · radiée le 18/03/2026", "Guichet", "Validee", 0, 1, 2, 4),
                Ligne("GARAGE BELLEDONNE", "Dossier 2012 B 00233 · refusée", "Guichet", "Rejetee", 0, 6),
            ],
        },
        // ROF « Procéder à une radiation d'office » (2 123 depuis 2025, dont 2 066 par la console des surveillances) et RY « radiation sur notification » (744).
        new DescripteurEcran
        {
            Code = "PROC_ROF", Titre = "Radiation d'office", Sujet = "radiations d'office",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, une dénomination, un SIREN…",
            Criteres = ["N° de la demande", "Dénomination ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Radier d'office",
            Rang = 1,
            Etats = EtatsOffice("Radiée"),
            // La liste annuelle de l'INSEE (lot 30 du plan-9ec7f16d) : cochée puis radiée « Par lot », ou retirée.
            Groupes = ["Micro-entrepreneurs (INSEE)", "Guichet", "Guichet unique (INPI)"],
            Marches =
            [
                Marche("Dossier RCS", "Le dossier à radier. Pour une radiation demandée par le greffe du siège, le numéro de la notification reçue (D…) suffit : elle porte son dossier. Un dossier déjà radié est refusé.", false,
                    "Numéro de gestion", "N° de la notification reçue"),
                Marche("Formalité", "Le motif donne l'évènement et la mention au registre. Le dossier est radié au jour du geste. Le texte vide est celui du motif ; un texte à compléter vous est rendu ici. Un micro-entrepreneur de la liste de l'INSEE se radie sous le motif ROSS, à la date d'effet de la liste ; ROSS-NON l'en retire sans le radier.", true,
                    Champ.Liste("Motif", "ROSS — organisme de sécurité sociale (L. 613-4)", "ROSS-NON — ne pas radier : retirer de la liste de l'INSEE", "RO442 — cessation depuis plus de 3 mois (R. 123-136)", "RO43 — dissolution depuis plus de 3 ans (R. 123-131)",
                        "RO421 — cessation depuis plus de 2 ans (R. 123-130)", "RO42 — personne physique cessée depuis plus d'un an (R. 123-129)", "RO42X — sans activité depuis plus de 2 ans (R. 123-130)",
                        "ROREG — dossier non régularisé depuis plus d'un mois (R. 123-136-1)", "ROBE — bénéficiaires effectifs non déclarés (L. 561-47)", "ROBED — divergence de bénéficiaires non régularisée (L. 561-47-1)",
                        "RAUTR — autre radiation d'office", "RATSS — notification : transfert du siège", "RATEP — notification : transfert du principal établissement", "RAFU — notification : fusion",
                        "ROFN — notification : siège radié d'office", "ROTUP — notification : transmission universelle du patrimoine").Requis(),
                    Champ.Requis("Date d'effet"), "Date de cessation d'activité", Champ.Date("Fin de l'emploi de salariés"), Champ.Case("Établissement principal fermé aussi"), Champ.Zone("Texte de la mention")),
                Marche("Éditions", "À la validation partent dans la file des éditions : le certificat, l'extrait et l'avis à l'INPI. Cochez « Sans … » pour en retirer un. La lettre au procureur n'est faite que si vous la cochez.", false,
                    Champ.Case("Sans certificat"), Champ.Case("Sans Kbis"), Champ.Case("Sans avis à l'INPI"), Champ.Case("Lettre au procureur")),
                Marche("Réclamation ou refus", "Pour une notification reçue seulement. Décision vide : le dossier est radié. Sinon le motif est obligatoire, rien n'est radié : la notification passe en réclamation, en attente ou refusée, avec sa lettre, sans facture. Une notification en réclamation se valide avec la date de réception de la réponse.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Date("Date de réception"),
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client")),
            ],
            ChampsParLigne = ["Dossier RCS › Numéro de gestion", "Formalité › Date d'effet"],
            Lignes = [Ligne("PETIT Sandrine", "Dossier 2021 A 00318 · SIREN 512 345 678 · Sortie du dispositif micro-entrepreneur suite à chiffre d'affaires nul · effet au 31/12/2025 · liste reçue le 19/02/2026", "Micro-entrepreneurs (INSEE)", "AFaire"), .. LignesOffice("radiée d'office")],
        },
        // MOF « Mention d'office au RCS » : 1 134 saisies par un agent depuis 2025, dont 1 073 cessations (CES40).
        new DescripteurEcran
        {
            Code = "PROC_MOF", Titre = "Mention d'office", Sujet = "mentions d'office",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, une dénomination, un SIREN…",
            Criteres = ["N° de la demande", "Dénomination ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Inscrire la mention",
            Rang = 1,
            Etats = EtatsOffice("Inscrite"),
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            Marches =
            [
                Marche("Dossier RCS", "Le dossier qui reçoit la mention d'office.", true, Champ.Requis("Numéro de gestion")),
                Marche("Formalité", "Le motif donne l'évènement et la mention au registre. Une cessation d'office (CES40) met le dossier en cessation d'activité et ferme ses établissements d'exploitation ; un dossier déjà en cessation est refusé. Le texte vide est celui du motif ; un texte à compléter vous est rendu ici.", true,
                    Champ.Liste("Motif", "CES40 — cessation d'office d'activité (R. 123-125)", "MOREG — dossier non régularisé (R. 123-125-1)", "MORIA — immatriculation à l'ORIAS",
                        "MOREC — erreur matérielle : suppression d'une mention de cessation", "MOTER — dissolution par la survenance du terme (R. 123-124)").Requis(),
                    Champ.Requis("Date d'effet"), "Date de cessation d'activité", Champ.Date("Fin de l'emploi de salariés"), Champ.Zone("Texte de la mention")),
                Marche("Éditions", "À la validation partent dans la file des éditions : le certificat, l'extrait et l'avis à l'INPI. Cochez « Sans … » pour en retirer un.", false,
                    Champ.Case("Sans certificat"), Champ.Case("Sans Kbis"), Champ.Case("Sans avis à l'INPI")),
            ],
            ChampsParLigne = ["Dossier RCS › Numéro de gestion"],
            Lignes = LignesOffice("mention inscrite"),
        },
    ];

    private static EtatEcran[] EtatsOffice(string faite) => [.. EtatsEcran.Trois("À traiter", "En cours", faite), new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")];

    private static LigneEcran[] LignesOffice(string faite) =>
    [
        Ligne("Notification ATELIER DU LAC", "Demande D2607900101 · reçue le 20/03/2026", "Guichet", "AFaire"),
        Ligne("Notification MENUISERIE BELLEDONNE", "Demande D2607900102 · en réclamation", "Guichet", "EnAttente", 0),
        Ligne("PIZZERIA DU PORT", $"Dossier 2021 B 00556 · {faite} le 20/03/2026", "Guichet", "Validee", 0, 1),
        Ligne("CHAUFFAGE GRÉSIVAUDAN", $"Dossier 2019 B 00441 · {faite} le 19/03/2026", "Guichet", "Validee", 0, 1),
        Ligne("MOREAU Lucie", $"Dossier 2022 A 01204 · {faite} le 18/03/2026", "Guichet", "Validee", 0, 1),
        Ligne("Notification SCI DES TILLEULS", "Demande D2607700103 · refusée", "Guichet", "Rejetee", 0),
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

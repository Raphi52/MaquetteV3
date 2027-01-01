using System.Globalization;

namespace RigV3Desktop.Pont.EcransGeneres;

// EXPRESSO, LE PARAMETRAGE DE LA FACTURATION (lot 15 du plan-0b5d53ce, 04/12/2026, conv-2364) : l'operation « Expresso » du menu
// (Pont/MenuAccueil.cs), relevee au terrain sous les codes EXPRESSO et GESTCOMM (docs/reconstruction/operations-terrain.md). EXPRESSO
// est le programme VB6 de comptabilite et de gestion commerciale de RIG v2 (Source\VB6\Exe\Rig\RIG_Factu_Expresso, lance par
// FORM_ACCUEIL.cs:1502-1530 avec « frm » = l'outil ouvert ; ses outils : frmLeft.frm:445-740, LancementOutil). Decision du chef
// (« Expresso EN ENTIER », 03/12/2026) : ce lot porte le PARAMETRAGE -- articles, charges, TVA, modes de paiement, parametres du
// greffe, droits, PROC_PARAMEXPRESSO ; les clients, l'encaissement et la gestion commerciale d'une demande (GESTCOMM,
// FrmGestionGene.frm), la banque, la comptabilite, les PC et l'expertise vont aux lots 21 a 26.
// Les ecrans RESTAURES du menage du 03/12/2026 (4beff5fb, conv-2336) : PROC_ARTICLE, PROC_GESTMODEPAIEMENT, PROC_PARAMEXPRESSO, tels
// que les lots 13 et 15 du plan « RIG v3 100 % fonctionnel » les avaient branches (leur lecteur et leur ecrivain sont cites dans
// chaque descripteur). Les lignes sont une demonstration ANONYME. Rang 6 = la teinte de la facturation.
public sealed class DomaineExpresso : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_ARTICLE", Titre = "Articles tarifaires", Sujet = "articles tarifaires",
            Forme = FormeEcran.Referentiel,
            // « Dupliquer » une ligne : le bouton de la liste des articles d'Expresso (cmdDupliquer_Click, frmListeArticles.frm:619-622) ; la copie
            // part de la ligne et de sa fiche, l'ecrivain pose le code « _1 », la date du jour et la nomenclature comme Expresso (EcrivainArticles.cs).
            Duplication = true,
            // La grille : la dernière version de chaque article (LecteurArticles.cs, lot 13) ; Ajouter un principal ou un titre et sa
            // composition, Modifier toute la fenêtre de PROC_ARTICLE (versions par période, catégorie, paramètres divers, propagation) et
            // Supprimer un article jamais facturé écrivent fac.Article, ArticleComposant, CorrespondanceArticle et la demande close de RIG v2
            // (EcrivainArticles.cs, DoSauveAfterEtape ; lot 15 du plan-0b5d53ce). Son taux de TVA est celui de son groupe, remplacé par le
            // taux normal en vigueur (« Taux de TVA »).
            // « Période de validité » se devine en deux dates (Champ.Deviner) : la grille ouvrait deux champs date vides pour
            // « depuis le 01/01/2000 » (bureau caché, lot 13) ; c'est le texte de la date d'application, saisi « depuis le jj/mm/aaaa ».
            Colonnes = ["Libellé", "Code de l'article", Champ.Liste("Type d'article", "Article principal", "Titre composé", "Charge Bodacc", "Charge INPI", "Charge débours"), Champ.Texte("Période de validité"), Champ.Texte("Charges liées"),
                        Champ.Montant("Prix HT")],
            Recherche = "Rechercher un article : code ou libellé…",
            // Critères que la base cherche : le type et le statut (le paramètre inclureSommeil de RIG v2, PROC_ARTICLE.cs:100).
            Criteres = ["Type d'article", "Statut"],
            // Action citée par la fiche (proc_article.md) : « la transaction de sauvegarde ».
            Valider = "Sauvegarder",
            Rang = 6,
            // États : le statut et la date d'application de la version (ARTCL_STATUT, ARTCL_DATE_APPLICATION) -- règle du lecteur.
            Etats = EtatsEcran.Trois("En sommeil", "À venir", "En vigueur"),
            // « Charges » (lot 24 du plan-30d57fd7) : PROC_ARTICLE les crée et les modifie par versions datées depuis RIG v2 2026.6.6 ; elles se
            // trouvent par le critère « Type d'article », leur code ou leur libellé (EcrivainArticles.Charges.cs).
            Groupes = ["Articles principaux", "Titres composés", "Charges"],
            // La fenetre de PROC_ARTICLE, une section par etape (lot 15 du plan-0b5d53ce) : la fiche lue (LecteurArticles.LireFicheAsync) dit
            // ce qui se saisit ; un principal et un titre n'ont pas les memes (SectionsParGroupe), ni a l'ajout (SectionsAjout).
            // fix-ok: controle final du lot 15 (04/12/2026, 4e reprise) -- mesure : EcrivainArticles.cs:82 refusait la date d'application,
            // :38-43 laissait versions, composition d'un titre et propagation « non reprises », et ni la categorie (ARTCL_ID_ARTCA) ni les
            // parametres divers n'avaient de champ : ces sections n'existaient pas dans ce descripteur, l'ecran ne pouvait pas les saisir.
            Sections =
            [
                Marche("Identification", "Le type ne change plus une fois l'article créé, ni son code (unique). La nomenclature est celle d'un article principal.", true,
                    Champ.Liste("Type d'article", "Article principal", "Titre composé", "Charge Bodacc", "Charge INPI", "Charge débours"), "Code de l'article", "Libellé", "Libellé complémentaire", "Nomenclature"),
                Marche("Statut et propagation", "Un article en sommeil ne se facture plus. Cochez « Propager » pour porter le libellé, son complément et le statut changés sur toutes les versions de l'article, comme RIG v2 le propose. « Appliquer le statut aux articles » : d'autres codes, séparés par des virgules, mis en sommeil ou réactivés avec lui, comme « Désactiver les articles sélectionnés » d'Expresso.", false,
                    Champ.Case("Actif"), Champ.Case("Propager à toutes les versions"), "Appliquer le statut aux articles"),
                Marche("Catégorie et paramètres divers", "Valent pour toutes les versions. La catégorie : son libellé, ou « Aucune catégorie ». Chaque paramètre prend une valeur déjà portée par un article du greffe, ou reste vide ; « Copier les réglages » reprend les cinq d'un autre article (son code).", false,
                    "Catégorie", "Service", "Type de réquisition", "Type RCS", "Registre", "Type judiciaire", "Copier les réglages de l'article"),
                Marche("Taux de base", "Le nombre de taux de base de l'article : « Paramètres du greffe » s'en sert pour recalculer les tarifs.", false,
                    Champ.Nombre("Nombre de taux de base"), Champ.Nombre("Nombre de taux de base de transmission")),
                Marche("Versions et périodes", "La date d'application, le prix HT et le groupe de TVA de la version (un groupe d'articles principaux de « Groupes d'articles »). La période tarifaire d'un article qui n'a pas de version liée se choisit (« Tarif 2026 ») : son code en prend le préfixe.", true,
                    "Période de validité", Champ.Montant("Prix HT"), "Période tarifaire", "Groupe de TVA"),
                Marche("Historisation", "Les versions de l'article par période. « Ajouter les versions » : les périodes à créer (« Tarif 2026 »), qui prolongent la suite sans trou ; chacune recopie sa voisine sous le code de sa période. « Supprimer » : des versions jamais facturées.", false,
                    Champ.Tableau("Versions"), "Ajouter les versions", "Code de la nouvelle version", Champ.Case("Rattacher l'article existant"), "Supprimer les versions"),
                Marche("Charges liées", "Les codes des charges de l'article (BODACC, INPI, débours), séparés par des virgules, pour toutes ses versions : chacune doit être une charge active de « Charges ». Un titre n'a pas de charges propres.", false,
                    "Charges liées"),
                Marche("Composition du titre", "Les articles principaux du titre et leur quantité : « 2 x 26-1, 26-9 ». Son prix est la somme de ses composants.", false,
                    "Composants", Champ.Tableau("Composition")),
                Marche("Utilisation", "Ce que la base du greffe dit de l'article : une version facturée ne se supprime pas.", false,
                    Champ.Nombre("Nombre de factures"), "Dernière facture", Champ.Tableau("Titres qu'il compose"), Champ.Tableau("Codes événement liés")),
            ],
            SectionsParGroupe = new Dictionary<string, string[]>
            {
                ["Articles principaux"] = ["Identification", "Statut et propagation", "Catégorie et paramètres divers", "Taux de base", "Versions et périodes", "Historisation", "Charges liées", "Utilisation"],
                ["Titres composés"] = ["Identification", "Statut et propagation", "Catégorie et paramètres divers", "Versions et périodes", "Historisation", "Composition du titre", "Utilisation"],
                ["Charges"] = ["Identification", "Statut et propagation", "Versions et périodes", "Utilisation"],
            },
            SectionsAjout = new Dictionary<string, string[]>
            {
                ["Articles principaux"] = ["Identification", "Catégorie et paramètres divers", "Taux de base", "Versions et périodes"],
                ["Titres composés"] = ["Identification", "Catégorie et paramètres divers", "Versions et périodes", "Composition du titre"],
                ["Charges"] = ["Identification", "Versions et périodes"],
            },
            Lignes =
            [
                Ligne("Extrait Kbis, tarif 2026", $"Article principal · prix HT {Euros(2_500)}", "Articles principaux", "Validee", 0, 1, 2),
                Ligne("Copie d'acte, tarif 2026", $"Article principal · prix HT {Euros(1_250)}", "Articles principaux", "EnCours", 0),
                Ligne("Pack création de société", $"Titre composé de 3 articles · {Euros(14_800)} HT", "Titres composés", "Validee", 0, 1, 3),
                Ligne("Dépôt des comptes", $"Article principal · prix HT {Euros(4_000)}", "Articles principaux", "AFaire"),
                Ligne("Radiation d'office", $"Article principal · prix HT {Euros(6_000)}", "Articles principaux", "EnCours", 0, 1),
                Ligne("Pack reprise de fonds", $"Titre composé de 2 articles · {Euros(21_000)} HT", "Titres composés", "AFaire"),
                Ligne("Frais de signification", $"Article principal · prix HT {Euros(8_500)}", "Articles principaux", "AFaire"),
            ],
        },

        // Le corps de la fiche contient des colonnes et du SQL que la fiche elle-même dit inventés :


        new DescripteurEcran
        {
            Code = "PROC_GESTMODEPAIEMENT", Titre = "Modes de paiement", Sujet = "modes de paiement",
            Forme = FormeEcran.Referentiel,
            // Colonnes : la grille de la V2 (Code, Libelle, Actif : ModePaiementRigDataGridView.cs:15-40) et le detail qu'elle ouvre
            // (Type, Banque, edition du remis, groupe comptable : OPE_MODEPAIEMENTDETAIL.cs:65-82), modifiables en ligne. Le type est
            // un code de la combo de la V2 (ULT_COMBO_TYPE_MODE_PAIEMENT.cs:19-25). Lot 15 (27/11/2026) : realigne sur le code V2 que
            // lisent LecteurModesPaiement.cs et EcrivainModesPaiement.cs -- les groupes « Espèces et chèque » / « Virement et carte »
            // n'avaient pas de source ; la V2 a une liste unique, dont la colonne « Actif » fait ici les deux groupes.
            Colonnes = ["Code", "Libellé", Champ.Liste("Type", "CB", "CH", "DIV", "ES", "RBT", "REG", "VI"), "Banque", Champ.Case("Actif"),
                        Champ.Case("Édition du remis visible"), Champ.Case("Groupé pour le transfert en comptabilité")],
            Recherche = "Rechercher un mode de paiement, un code, un libellé…",
            Criteres = ["Code", "Libellé", "Type", "État"],
            // La V2 masque VALIDER (FORM_GESTMODEPAIEMENT.cs:16-17) : chaque ligne s'enregistre par la barre de son detail.
            Valider = "Valider",
            Rang = 7,
            Etats = EtatsEcran.Trois("À compléter", "Banque à associer", "Enregistré"),
            Groupes = ["Actifs", "Inactifs"],
            Sections =
            [
                new MarcheEcran("Code", "Obligatoire, 5 caractères au plus et unique. C'est l'identité du mode : il ne se change pas une fois enregistré.", true,
                    ["Code"]),
                new MarcheEcran("Libellé", "Obligatoire, six caractères au moins, et porté par aucun autre mode.", true,
                    ["Libellé"]),
                new MarcheEcran("Type et banque", "Le type est obligatoire ; il ne change plus dès qu'un encaissement porte le code, ni pour PV. La banque (ou « Aucune ») est demandée, sauf pour le code REG et le mode PV de type DIV.", true,
                    ["Type", "Banque"]),
                new MarcheEcran("Options", "Actif : utilisable en saisie (coché pour un nouveau mode). « Groupé » : décoché d'office pour un remboursement ou un virement.", false,
                    ["Actif", "Édition du remis visible", "Groupé pour le transfert en comptabilité"]),
                new MarcheEcran("Utilisation", "Un mode qu'un encaissement porte ne se supprime pas.", false,
                    ["Encaissements"]),
            ],
            // Les cellules, dans l'ordre des colonnes : des modes de RIG_DEV (code, libelle, type, banque, actif), anonymes.
            Lignes =
            [
                new LigneEcran("Carte bancaire", "code CB · type CB · banque LCL", "Actifs", "Validee", []) { Valeurs = ["CB", "Carte bancaire", "CB", "LCL", "oui", "oui", "oui"] },
                new LigneEcran("Chèque", "code CH · type CH · banque LCL", "Actifs", "Validee", []) { Valeurs = ["CH", "Chèque", "CH", "LCL", "oui", "oui", "oui"] },
                new LigneEcran("Chèque postal", "code CP · type CH · banque CIC · inactif", "Inactifs", "Validee", []) { Valeurs = ["CP", "Chèque postal", "CH", "CIC", "", "oui", "oui"] },
                new LigneEcran("Encaissement repris", "code PV · type DIV · sans banque", "Actifs", "Validee", []) { Valeurs = ["PV", "Encaissement repris", "DIV", "", "oui", "", "oui"] },
                new LigneEcran("Virement LCL", "code VI · type VI · banque LCL", "Actifs", "Validee", []) { Valeurs = ["VI", "Virement LCL", "VI", "LCL", "oui", "oui", ""] },
                new LigneEcran("Mandat", "code MA · type DIV · banque à associer", "Actifs", "EnCours", []) { Valeurs = ["MA", "Mandat", "DIV", "", "oui", "oui", "oui"] },
                new LigneEcran("Espèc", "code ES · type ES · banque ESPECE · libellé trop court", "Actifs", "AFaire", []) { Valeurs = ["ES", "Espèc", "ES", "ESPECE", "oui", "oui", "oui"] },
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_PARAMEXPRESSO", Titre = "Facturation Expresso", Sujet = "paramètres de facturation",
            Forme = FormeEcran.Fiche,
            // Lot 15 (27/11/2026) : un parametre par ligne, lu « PARAMETRAGE d'abord, sinon GREFFE_PARAMETRE » (MetierParametrage.cs:71-92,
            // repris dans soc.Reglage et soc.ParametreGreffe) -- les 38 cles que lisent les operations de la V2, un groupe par operation --,
            // puis la banque de chaque mode actif (MetierBanques.cs:38-57) : LecteurFacturationExpresso.cs. La fiche d'un parametre ecrit
            // sa valeur (EcrivainFacturationExpresso.cs, MetierParametrage.cs:42-47) pour les seules cles PARAMETRAGE que la V2 ecrit, par
            // l'ecriture partagee d'un reglage (decision du chef, 27/11 ; lot 14, 5e8d50d). Les GRPAR_* (GREFFE_PARAMETRE) se lisent
            // seulement ; la banque d'un mode s'ecrit ici comme dans RIG v2 (MetierBanques.SaveAll, lot 15 du plan-0b5d53ce).
            Recherche = "Rechercher un paramètre de facturation…",
            Criteres = ["Paramètre", "Banque", "Mode de paiement"],
            // Bouton final cite par la fiche v2 : DoValider (PROC_PARAMEXPRESSO.cs:39-54), VERIFIER masque (FORM_PARAMEXPRESSO.cs:10)
            Valider = "Valider",
            Rang = 7,
            Etats = EtatsEcran.Trois("À renseigner", "En cours", "Enregistré"),
            // Une operation de la V2 par groupe (OPE_FACTURATION, OPE_CORPS_FACTURE, OPE_PIED_PAGE, OPE_LETTRES_CHEQUES,
            // OPE_SPECIFICITE_JUDICIAIRE, OPE_COMPTABILITE_PARAMETRES_GENERAUX, OPE_ASSOCIATION_BANQUES).
            Groupes = ["Paramètres généraux", "Corps de facture", "Pied de page", "Lettres chèques", "Spécificités judiciaires", "Comptabilité", "Banques et modes"],
            // La fiche d'une ligne (LecteurFacturationExpresso.LireFicheAsync) : un parametre, ou la banque d'un mode.
            Sections =
            [
                new MarcheEcran("Paramètre", "La clé, sa valeur et d'où elle vient : un réglage (PARAMETRAGE), que la valeur s'enregistre, ou un paramètre du greffe (GREFFE_PARAMETRE), lu seulement.", true,
                    ["Paramètre", "Valeur", "Source"]),
                new MarcheEcran("Banque du mode", "Chaque mode de paiement actif est associé à sa banque, ou à aucune : le code d'une banque du greffe, ou « Aucune ».", false,
                    ["Mode de paiement", "Banque"]),
                new MarcheEcran("Enregistrement", "Enregistrer écrit la valeur modifiée, avec l'auteur et la date, et laisse une trace.", true,
                    []),
            ],
            // Des cles de la V2, aux valeurs anonymes.
            Lignes =
            [
                new LigneEcran("GRPAR_ROMPU", "0.50 · paramètre du greffe", "Paramètres généraux", "Validee", []),
                new LigneEcran("EXPRESSO_RELANCE", "15.00 · réglage", "Paramètres généraux", "Validee", []),
                new LigneEcran("EXPRESSO_RELEVE_MAIL_ENVOI", "non renseigné", "Paramètres généraux", "AFaire", []),
                new LigneEcran("Mode CH", "banque du mode Chèque · banque LCL", "Banques et modes", "Validee", []),
                new LigneEcran("Mode REG", "banque du mode Régularisation · aucune banque", "Banques et modes", "AFaire", []),
                new LigneEcran("EXPRESSO_TYPE_PIED_PAGE", "CODE_GREFFE · réglage", "Pied de page", "Validee", []),
                new LigneEcran("GRPAR_COMPTA_TYPE_COMPTA", "BNC · paramètre du greffe", "Comptabilité", "Validee", []),
            ],
        },

        // PROC_ARTTVA, « Taux de TVA » (outil ARTTVA d'Expresso, frmTauxTva.frm) : la liste des taux et le formulaire de la V2 en une grille.
        // Lecteur et ecrivain : LecteurTauxTva.cs, EcrivainTauxTva.cs. Un taux se cree avec sa date d'application (jamais passee) : le plus
        // recent deja applique, hors codes « D… », non nul, devient le taux des factures (ArticlesTarifaires.TauxTvaAsync). Son code, son taux
        // et sa date ne changent plus (Presentation : Enabled = False) ; la section « Comptabilité » porte la question de la V2 sur un compte
        // absent du plan comptable.
        new DescripteurEcran
        {
            Code = "PROC_ARTTVA", Titre = "Taux de TVA", Sujet = "taux de TVA",
            Forme = FormeEcran.Referentiel,
            Colonnes = ["Code", "Libellé", Champ.Nombre("Taux de TVA"), Champ.Date("Date d'application"), "Compte de TVA", "Compte d'émoluments"],
            Recherche = "Rechercher un taux : code, libellé ou compte…",
            Criteres = ["Usage"],
            Valider = "Créer", // cmdAction(0) : « Créer » sur la ligne neuve, « Modifier » sur un taux (Presentation)
            Rang = 6,
            Etats = EtatsEcran.Trois("À compléter", "À venir", "Applicable"),
            Groupes = ["Vente", "Achat", "Mixte"], // la colonne d'usage de la V2 (4457 Vente, 4456 Achat, sinon Mixte)
            Sections =
            [
                Marche("Taux", "Le code (10 caractères, unique) et le taux sont obligatoires ; le taux s'écrit en chiffres, 100 % au plus (un taux plus fort est ramené à 100, comme RIG v2). La date d'application est celle du jour par défaut, jamais passée. Code, taux et date ne changent plus une fois le taux créé : un nouveau taux se crée.", true,
                    "Code", "Libellé", Champ.Nombre("Taux de TVA"), Champ.Date("Date d'application")),
                Marche("Comptabilité", "Le compte de TVA commence par 445, le compte d'émoluments par 7 ; 8 chiffres (complétés par des zéros) ; 44551000 et 44567000 sont réservés.", false,
                    "Compte de TVA", "Compte d'émoluments"),
                Marche("Création des comptes", "Un compte absent du plan comptable se crée si vous cochez la case, comme RIG v2 le demande (« Confirmez-vous sa création ? »).", false,
                    Champ.Case("Créer les comptes absents")),
                Marche("Utilisation", "Un taux qu'un groupe d'articles porte ne se supprime pas.", false,
                    "Groupes d'articles"),
            ],
            SectionsAjout = new Dictionary<string, string[]> { ["Vente"] = ["Création des comptes"], ["Achat"] = ["Création des comptes"], ["Mixte"] = ["Création des comptes"] },
            Lignes =
            [
                new LigneEcran("TVA à 20", "Code 2000 · 20,00 % · depuis le 01/01/2014 · compte 44571300 · taux normal des factures", "Vente", "Validee", [0, 1]) { Valeurs = ["2000", "TVA à 20", "20.00", "01/01/2014", "44571300", "70600003"] },
                new LigneEcran("TVA à 19.6", "Code 1960 · 19,60 % · depuis le 01/04/2000 · compte 44571000", "Vente", "Validee", [0, 1]) { Valeurs = ["1960", "TVA à 19.6", "19.60", "01/04/2000", "44571000", "70600000"] },
                new LigneEcran("TVA à 8.5%", "Code 0850 · 8,50 % · depuis le 01/01/2000 · compte 44571400", "Vente", "Validee", [0, 1]) { Valeurs = ["0850", "TVA à 8.5%", "8.50", "01/01/2000", "44571400", "70600004"] },
                new LigneEcran("TVA à 0.00", "Code OOOO · 0,00 % · 6 groupes d'articles", "Vente", "Validee", [0, 1, 2]) { Valeurs = ["OOOO", "TVA à 0.00", "0.00", "01/01/2000", "44571500", "70600005"] },
                new LigneEcran("TVA déductible à 20%", "Code D20 · 20,00 % · compte 44566000", "Achat", "Validee", [0, 1]) { Valeurs = ["D20", "TVA déductible à 20%", "20.00", "17/01/2014", "44566000", ""] },
                new LigneEcran("TVA à 21", "Code 2100 · 21,00 % · depuis le 01/01/2030 · à venir", "Vente", "EnCours", [0]) { Valeurs = ["2100", "TVA à 21", "21.00", "01/01/2030", "44571600", ""] },
                new LigneEcran("TVA sans compte", "Code 1000 · 10,00 % · compte de TVA à renseigner", "Mixte", "AFaire", [0]) { Valeurs = ["1000", "TVA sans compte", "10.00", "01/01/2005", "", ""] },
            ],
        },

        // PROC_ARTCAT, « Catégories d'articles » (outil ARTCAT d'Expresso, frmArticleCatGestion.frm) : les categories que la fiche d'un article
        // propose (« Catégorie et paramètres divers »). Lecteur et ecrivain : LecteurCategoriesArticles.cs, EcrivainCategoriesArticles.cs. Un
        // libelle unique, mis en forme comme la V2 (premiere lettre en majuscule) ; une categorie qu'un article porte ne se supprime pas.
        new DescripteurEcran
        {
            Code = "PROC_ARTCAT", Titre = "Catégories d'articles", Sujet = "catégories d'articles",
            Forme = FormeEcran.Referentiel,
            Colonnes = ["Libellé", Champ.Nombre("Articles")],
            Recherche = "Rechercher une catégorie…",
            Criteres = ["Libellé"], // la liste de la V2 n'a pas de recherche : le libelle filtre la grille a l'ecran
            Valider = "Créer", // cmdAction(0) : « Créer » sur la ligne neuve, « Modifier » sur une categorie (m_Presentation)
            Rang = 6,
            Etats = EtatsEcran.Trois("À compléter", "Sans article", "Utilisée"),
            Groupes = ["Catégories"],
            Sections =
            [
                Marche("Catégorie", "Le libellé est obligatoire et unique (sans tenir compte des majuscules) ; il s'écrit avec une majuscule en tête, comme RIG v2. Une catégorie qu'un article porte ne se supprime pas.", true,
                    "Libellé", Champ.Nombre("Articles")),
            ],
            Lignes =
            [
                new LigneEcran("Rcs", "catégorie 1 · 1 090 articles", "Catégories", "Validee", []) { Valeurs = ["Rcs", "1090"] },
                new LigneEcran("Nantissement", "catégorie 2 · 974 articles", "Catégories", "Validee", []) { Valeurs = ["Nantissement", "974"] },
                new LigneEcran("Judiciaire", "catégorie 6 · 621 articles", "Catégories", "Validee", []) { Valeurs = ["Judiciaire", "621"] },
                new LigneEcran("Procédures collectives", "catégorie 5 · 625 articles", "Catégories", "Validee", []) { Valeurs = ["Procédures collectives", "625"] },
                new LigneEcran("Frais postaux", "catégorie 13 · 110 articles", "Catégories", "Validee", []) { Valeurs = ["Frais postaux", "110"] },
                new LigneEcran("Numérotation spéciale", "catégorie 14 · 12 articles", "Catégories", "Validee", []) { Valeurs = ["Numérotation spéciale", "12"] },
                new LigneEcran("Ventes publiques", "catégorie 28 · aucun article", "Catégories", "EnCours", []) { Valeurs = ["Ventes publiques", "0"] },
            ],
        },

        // PROC_ARTEDITTARIF, « Édition des tarifs » (outil ARTEDITTARIF d'Expresso, frmEditionTarif.frm) : le tarif en vigueur a une date,
        // ses prix HT, TVA et TTC calcules comme Expresso, que « Visualiser » pose dans la file des editions (etat Crystal de RIG v2, que RIG v3
        // ne genere pas). Lecteur et ecrivain : LecteurEditionTarifs.cs, EcrivainEditionTarifs.cs. RIG v2 n'a que ses criteres : la liste
        // s'affiche des qu'un parametre est saisi (la date d'application, un debut de code...).
        new DescripteurEcran
        {
            Code = "PROC_ARTEDITTARIF", Titre = "Édition des tarifs", Sujet = "articles du tarif",
            Forme = FormeEcran.Etat,
            // Les criteres generaux et les types d'etats de frmEditionTarif.frm (:71-206), au mot pres.
            Parametres = [Champ.Date("Date d'application"), "Filtre articles", Champ.Liste("Type", "Tous", "Principaux", "Titres"),
                          Champ.Liste("Type d'état", "Nomenclature", "Processus - Articles", "Articles - Processus")],
            Colonnes = ["Article", "Libellé", "Type", Champ.Montant("Prix HT"), Champ.Montant("TVA"), Champ.Montant("TTC"), Champ.Nombre("Taux de base")],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher un article affiché…",
            Criteres = ["Date d'application", "Filtre articles", "Type", "Type d'état"],
            Valider = "Visualiser",
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "En cours", "Au tarif"),
            Groupes = ["Principaux", "Titres"],
            Sections =
            [
                Marche("Critères généraux", "La date d'application (aujourd'hui si elle est vide) : chaque article dans sa version en vigueur ce jour-là. Le filtre : des débuts de code séparés par « ; » (« 26-;21- »). Le type : tous les articles, les principaux ou les titres. La liste s'affiche dès qu'un critère est saisi.", true,
                    Champ.Date("Date d'application"), "Filtre articles", Champ.Liste("Type", "Tous", "Principaux", "Titres")),
                Marche("Types d'états", "Nomenclature : le tarif, article par article, avec ses charges ou ses composants (en taux de base si le greffe compte ainsi). Processus - Articles et Articles - Processus : les articles que chaque processus ajoute, lus dans les modèles de processus de RIG v2.", true,
                    Champ.Liste("Type d'état", "Nomenclature", "Processus - Articles", "Articles - Processus")),
                Marche("Visualiser", "RIG v2 affiche l'état à l'écran ; RIG v3 le place dans la file des éditions, avec les articles affichés, leurs prix HT, TVA et TTC.", true,
                    Champ.Nombre("Articles"), Champ.Montant("TTC")),
            ],
            Lignes =
            [
                Ligne("26-1", "Immatriculation principale · principal · 39,42 € TTC", "Principaux", "Validee") with { Valeurs = ["26-1", "Immatriculation principale", "PR", "32.85", "6.57", "39.42", "10"] },
                Ligne("26-9", "Dépôt des comptes annuels · principal · 9,16 € TTC", "Principaux", "Validee") with { Valeurs = ["26-9", "Dépôt des comptes annuels", "PR", "7.63", "1.53", "9.16", "2"] },
                Ligne("26-21", "Certificat de non-faillite · principal · 2,51 € TTC", "Principaux", "Validee") with { Valeurs = ["26-21", "Certificat de non-faillite", "PR", "2.09", "0.42", "2.51", "1"] },
                Ligne("26-DCA", "Dépôt des comptes · titre · 47,32 € TTC", "Titres", "Validee") with { Valeurs = ["26-DCA", "Dépôt des comptes", "TI", "0.00", "1.53", "47.32", "2"] },
                Ligne("26-B1", "Immatriculation d'une société · titre · 66,88 € TTC", "Titres", "Validee") with { Valeurs = ["26-B1", "Immatriculation d'une société", "TI", "0.00", "6.57", "66.88", "10"] },
                // fix-ok: le controle des descripteurs exige 6 a 15 lignes d'exemple (EcransGeneresCheck : « 5 lignes de demonstration ») ;
                // ajout d'une ligne, pas un correctif du calcul.
                Ligne("26-RCRET", "Décision de refus d'inscription · titre · 10,66 € TTC", "Titres", "Validee") with { Valeurs = ["26-RCRET", "Décision de refus d'inscription", "TI", "0.00", "1.78", "10.66", "0"] },
            ],
        },

        // PROC_ARTGROUPE, « Groupes d'articles » (outil ARTGROUPE d'Expresso, frmGrArticle.frm) : le rattachement des articles a leur taux de
        // TVA et a leur compte de vente. Lecteur et ecrivain : LecteurGroupesArticles.cs, EcrivainGroupesArticles.cs. Un groupe se cree avec son
        // type et son taux (BO, DE et IN prennent le dernier taux nul, impose par la V2) ; enregistre, seuls son libelle, son compte et
        // l'intitule du compte se modifient ; un groupe qu'un article porte ne se supprime pas. Le groupe d'un article se choisit dans sa fiche
        // (« Articles tarifaires », « Groupe de TVA »).
        new DescripteurEcran
        {
            Code = "PROC_ARTGROUPE", Titre = "Groupes d'articles", Sujet = "groupes d'articles",
            Forme = FormeEcran.Referentiel,
            Colonnes = ["Groupe", Champ.Liste("Type d'article", "PR Articles principaux", "BO Bodacc", "IN Inpi", "DE Débours exonérés de la TVA", "DS Débours soumis à TVA"),
                        "Code TVA", "Libellé du taux", Champ.Nombre("Taux de TVA"), "Compte", "Intitulé du compte", Champ.Nombre("Articles")],
            Recherche = "Rechercher un groupe…",
            Criteres = ["Groupe"], // la liste de la V2 n'a pas de recherche : le libelle filtre la grille a l'ecran
            Valider = "Créer", // cmdAction(0) : « Créer » sur la ligne vide, « Modifier » sur un groupe (lvwDonnees_Click)
            Rang = 6,
            Etats = EtatsEcran.Trois("À compléter", "Sans article", "Utilisé"),
            Groupes = ["Groupes d'articles"],
            Sections =
            [
                Marche("Groupe", "Le nom du groupe est obligatoire et unique. À la création : le type (PR, BO, IN, DE ou DS) et le code du taux de TVA ; BODACC, INPI et débours exonérés prennent le dernier taux à 0 %, comme RIG v2. Ensuite, seuls le nom, le compte de vente (des chiffres) et son intitulé se modifient. Un groupe qu'un article porte ne se supprime pas.", true,
                    "Groupe", Champ.Liste("Type d'article", "PR Articles principaux", "BO Bodacc", "IN Inpi", "DE Débours exonérés de la TVA", "DS Débours soumis à TVA"),
                    "Code TVA", "Compte", "Intitulé du compte"),
            ],
            Lignes =
            [
                new LigneEcran("Emoluments 20 %", "PR Articles principaux · TVA T20 à 20,00 % · compte 706000 · 1 250 articles", "Groupes d'articles", "Validee", [])
                    { Valeurs = ["Emoluments 20 %", "PR Articles principaux", "T20", "TVA à 20 %", "20.00", "706000", "Emoluments", "1250"] },
                new LigneEcran("Débours BODACC", "BO Bodacc · TVA OOOO à 0,00 % · compte 467100 · 12 articles", "Groupes d'articles", "Validee", [])
                    { Valeurs = ["Débours BODACC", "BO Bodacc", "OOOO", "TVA à 0 %", "0.00", "467100", "Débours BODACC", "12"] },
                new LigneEcran("Emoluments 19,6 %", "PR Articles principaux · TVA T196 à 19,60 % · sans compte · aucun article", "Groupes d'articles", "EnCours", [])
                    { Valeurs = ["Emoluments 19,6 %", "PR Articles principaux", "T196", "TVA à 19,6 %", "19.60", "", "", "0"] },
                new LigneEcran("Débours INPI", "IN Inpi · TVA OOOO à 0,00 % · compte 467200 · 8 articles", "Groupes d'articles", "Validee", [])
                    { Valeurs = ["Débours INPI", "IN Inpi", "OOOO", "TVA à 0 %", "0.00", "467200", "Débours INPI", "8"] },
                new LigneEcran("Débours exonérés", "DE Débours exonérés de la TVA · TVA OOOO à 0,00 % · compte 467000 · 30 articles", "Groupes d'articles", "Validee", [])
                    { Valeurs = ["Débours exonérés", "DE Débours exonérés de la TVA", "OOOO", "TVA à 0 %", "0.00", "467000", "Débours", "30"] },
                new LigneEcran("Frais postaux", "DS Débours soumis à TVA · TVA T20 à 20,00 % · compte 708500 · 4 articles", "Groupes d'articles", "Validee", [])
                    { Valeurs = ["Frais postaux", "DS Débours soumis à TVA", "T20", "TVA à 20 %", "20.00", "708500", "Frais postaux", "4"] },
            ],
        },

        // PROC_ARTGESTION2, « Charges » (outil ARTGESTION2 d'Expresso, « Liste des charges » : frmListeCharges.frm et frmCharges.frm) : les
        // BODACC, INPI et debours que les articles portent. Lecteur et ecrivain : LecteurCharges.cs, EcrivainCharges.cs. Une charge se cree
        // avec son groupe (ARTICLE_GROUPE hors articles principaux, qui donne son type) ; la modifier en cree une VERSION datee, que les
        // articles de la version precedente portent aussitot (m_RepercuterChargeModif) ; la case « Active » met toutes ses versions en
        // sommeil ou les reactive (ChangeStatut). Les charges d'un article se choisissent dans « Articles tarifaires » (colonne « Charges liées »).
        new DescripteurEcran
        {
            Code = "PROC_ARTGESTION2", Titre = "Charges", Sujet = "charges",
            Forme = FormeEcran.Referentiel,
            Colonnes = ["Code de la charge", "Libellé", "Groupe de charge", Champ.Montant("Prix HT"), Champ.Date("Date d'application"), Champ.Case("Active")],
            Recherche = "Rechercher une charge : code ou libellé…",
            Criteres = ["Statut", "Type"], // ChargeList : actives, en sommeil ou toutes ; le type de la charge (BO, IN, DE, DS)
            Valider = "Valider", // cmdValider de frmCharges.frm
            Rang = 6,
            Etats = EtatsEcran.Trois("En sommeil", "À venir", "En vigueur"),
            Groupes = ["BODACC", "INPI", "Débours", "Débours soumis à TVA", "Autres charges"],
            Suppression = false, // frmCharges.frm n'a pas de suppression : une charge se met en sommeil
            Sections =
            [
                Marche("Charge", "Code, libellé, prix de vente et groupe sont obligatoires ; le code est unique. Le groupe (BODACC, INPI, débours…) donne le type de la charge.", true,
                    "Code de la charge", "Libellé", "Groupe de charge", Champ.Montant("Prix HT")),
                Marche("Version", "Une charge modifiée crée une nouvelle version, applicable à partir de sa date (jamais passée, différente de celle de la version en cours) ; les articles qui portaient la version précédente portent aussi la nouvelle.", true,
                    Champ.Date("Date d'application")),
                Marche("Statut", "Décocher « Active » met toutes les versions de la charge en sommeil (la recocher les réactive) ; les autres changements du même enregistrement sont alors ignorés, comme RIG v2. Une charge en sommeil ne se modifie pas.", false,
                    Champ.Case("Active")),
            ],
            Lignes =
            [
                new LigneEcran("Annonce BODACC", "Charge 835 · type BO · groupe BODACC · 6,00 € HT · depuis le 01/01/2025 · liée à 12 articles · en vigueur", "BODACC", "Validee", [0, 1]) { Valeurs = ["835", "Annonce BODACC", "BODACC", "6.00", "01/01/2025", "oui"] },
                new LigneEcran("Taxe INPI dépôt des comptes", "Charge 821 · type IN · groupe INPI · 1,10 € HT · depuis le 01/01/2025 · en vigueur", "INPI", "Validee", [0, 1]) { Valeurs = ["821", "Taxe INPI dépôt des comptes", "INPI", "1.10", "01/01/2025", "oui"] },
                new LigneEcran("Lettre simple < 20g", "Charge 801 · type DE · groupe Débours Affranchissements HT · 1,29 € HT · depuis le 01/01/2026 · en vigueur", "Débours", "Validee", [0, 1]) { Valeurs = ["801", "Lettre simple < 20g", "Débours Affranchissements HT", "1.29", "01/01/2026", "oui"] },
                new LigneEcran("Lettre recommandée", "Charge 802 · type DE · 5,26 € HT · depuis le 01/01/2027 · à venir", "Débours", "EnCours", [0]) { Valeurs = ["802", "Lettre recommandée", "Débours Affranchissements HT", "5.26", "01/01/2027", "oui"] },
                new LigneEcran("Forfait affranchissements", "Charge DS01 · type DS · groupe Forfait Affranchissements · 2,00 € HT · en vigueur", "Débours soumis à TVA", "Validee", [0, 1]) { Valeurs = ["DS01", "Forfait affranchissements", "Forfait Affranchissements", "2.00", "01/01/2024", "oui"] },
                new LigneEcran("Ancien débours", "Charge 899 · type DE · en sommeil", "Débours", "AFaire", []) { Valeurs = ["899", "Ancien débours", "Débours Collectés HT", "0.50", "01/01/2015", ""] },
            ],
        },

        // PROC_PARAM, « Paramètres du greffe » (outil PARAM d'Expresso, « Paramètres globaux » : FrmGreffeParametre.frm) : une ligne par onglet
        // de la fenetre de la V2, sa fiche porte ses parametres (soc.ParametreGreffe, la reprise de GREFFE_PARAMETRE). Lecteur et ecrivain :
        // LecteurParametresGreffe.cs, EcrivainParametresGreffe.cs ; l'ecriture passe par la porte du socle ModifierParametreGreffeAsync.
        new DescripteurEcran
        {
            Code = "PROC_PARAM", Titre = "Paramètres du greffe", Sujet = "paramètres du greffe",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher un onglet des paramètres du greffe…",
            Criteres = ["Onglet"],
            Valider = "Valider", // cmdValider de FrmGreffeParametre.frm
            Rang = 6,
            Etats = EtatsEcran.Trois("À renseigner", "En cours", "Enregistré"),
            Groupes = ["Facturation", "Taux de base", "Relevés et publicité", "Lettres-chèques", "Trésor public", "RIB du Trésor", "Comptabilité", "Comptes"],
            Sections =
            [
                Marche("Facturation", "Les rompus sont obligatoires, en chiffres. L'adresse du pied de facture, la demande de provision et le n° de TVA intracommunautaire figurent sur les factures du greffe.", true,
                    Champ.Montant("Rompus"), "Adresse du greffe en pied de facture", Champ.Case("Adresse principale du client"), Champ.Case("Facturer les M au rôle"), Champ.Montant("Montant de la demande de provision"), "N° de TVA intracommunautaire"),
                Marche("Taux de base", "Le taux de base et le taux de base de transmission sont obligatoires, en chiffres. Avec « Utiliser le taux de base », les deux cases de mise à jour recalculent, à l'enregistrement, tous les articles principaux actifs : leur nombre de taux de base d'après leur prix, ou leur prix d'après leurs nombres de taux de base.", true,
                    Champ.Case("Utiliser le taux de base"), Champ.Montant("Taux de base"), Champ.Montant("Taux de base de transmission"),
                    Champ.Case("Mettre à jour les nombres de taux de base des articles"), Champ.Case("Mettre à jour les tarifs des articles")),
                Marche("Relevés et publicité", "Les relevés des clients et leurs lignes de publicité.", false,
                    Champ.Case("Relevé client en solde"), Champ.Case("Commentaire des clients en compte"), Champ.Case("Commentaire des clients divers"), Champ.Case("Commentaire des comptes PC"), Champ.Case("Éditer la facture d'un compte PC"), "Publicité des clients en compte, ligne 1", "Publicité des clients en compte, ligne 2", "Publicité des clients divers, ligne 1", "Publicité des clients divers, ligne 2"),
                Marche("Lettres-chèques", "Les lettres-chèques de remboursement.", false,
                    Champ.Case("Duplicata des lettres-chèques"), Champ.Case("Lettre-chèque des trop-perçus"), Champ.Case("Lettre-chèque si paiement de la TVA")),
                Marche("Trésor public", "La fonction du signataire de l'ordonnance au Trésor est obligatoire.", true,
                    "Fonction du signataire de l'ordonnance", "Nom du signataire de l'ordonnance", "Nom du greffier", Champ.Case("Signature du juge-commissaire"), Champ.Case("Générer les ordonnances au Trésor"), Champ.Case("Gestion simplifiée des tiers payeurs")),
                Marche("RIB du Trésor", "Code banque, code guichet, n° de compte et clé RIB vont ensemble : tous vides ou tous remplis.", false,
                    "Domiciliation bancaire", "Titulaire du compte", "Adresse bancaire", "Code banque", "Code guichet", "N° de compte", "Clé RIB"),
                Marche("Comptabilité", "Avec la centralisation des comptes avocats, le compte de centralisation est obligatoire, en chiffres.", false,
                    Champ.Case("Centralisation des comptes avocats"), "Compte de centralisation avocat", Champ.Case("Trésorerie tenue dans Expresso"), Champ.Case("Blocage automatique des écritures"), "Lieu de contestation des créances"),
                Marche("Comptes", "Les comptes comptables de la facturation se lisent ici ; ils se règlent dans la comptabilité d'Expresso.", false,
                    "Type de comptabilité", "Mode de comptabilisation", "Compte collectif client", "Journal des écritures automatiques de TVA", "Compte de TVA en attente", "Compte des émoluments à 20 %", "Compte de TVA à 20 %", "Compte des débours BODACC", "Compte des débours INPI", "Compte des autres débours", "Payeur par défaut"),
            ],
            Lignes =
            [
                Ligne("Facturation", "6 paramètres · 6 renseignés", "Facturation", "Validee", 0),
                Ligne("Taux de base", "3 paramètres · 1 renseigné · à renseigner", "Taux de base", "AFaire"),
                Ligne("Relevés et publicité", "9 paramètres · 5 renseignés", "Relevés et publicité", "Validee", 2),
                Ligne("Trésor public", "6 paramètres · 4 renseignés", "Trésor public", "Validee", 4),
                Ligne("RIB du Trésor", "7 paramètres · 7 renseignés", "RIB du Trésor", "Validee", 5),
                Ligne("Comptes", "11 paramètres · 9 renseignés · lus seulement (comptabilité Expresso)", "Comptes", "Validee", 7),
            ],
        },

        // DROITS EXPRESSO : l'outil DROITS d'Expresso (fonction GESTDROITSEXP ; frmDroitsGestion.frm). Une ligne par compte du greffe, sa fiche
        // porte une case par menu d'Expresso, rangée sous son onglet (EXPRESSO_MENU et EXPRESSO_ONGLET de RIG_DEV, 93 menus, 14 onglets, lus le
        // 04/12/2026), et la copie des droits d'un autre compte (Command2_Click). Lecteur et ecrivain : LecteurDroitsExpresso.cs,
        // EcrivainDroitsExpresso.cs ; l'ecriture passe par la porte du socle ChangerMenusComptabiliteAsync (soc.CompteFonction, recopie vers
        // EXPRESSO_DROITS).
        new DescripteurEcran
        {
            Code = "PROC_GESTDROITSEXP", Titre = "Droits Expresso", Sujet = "comptes",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher un compte : login, nom ou prénom…",
            // cboStatut (Actifs, Inactifs, Tous) et chkGreffe / chkAmitel (Greffe, Amitel, Tous) de frmDroitsGestion.frm.
            Criteres = ["Statut", "Comptes"],
            Valider = "Valider", // cmdValider de frmDroitsGestion.frm
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans droit Expresso", "Désactivé", "Avec droits Expresso"),
            Groupes = ["Comptes du greffe", "Comptes Amitel"],
            Sections =
            [
                Marche("Compte", "Le compte dont on règle les droits. Un agent hors Amitel ne change pas les droits d'un compte Amitel ou administrateur.", false,
                    "Compte Windows", "Nom", "Statut", "Rôles"),
                Marche("Copie", "Le login d'un autre compte : ses menus remplacent les cases, les cases changées ici s'y ajoutent, puis Valider.", false,
                    "Copier les droits du compte"),
                Marche("Gestion commerciale", Menus, false, Champ.Case("Gestion commerciale"), Champ.Case("Relevé rapide d'un compte"), Champ.Case("Provisionner un compte"), Champ.Case("Journal de caisse"), Champ.Case("Solde de plusieurs factures")),
                Marche("Trait. journaliers", Menus, false, Champ.Case("Journal de caisse"), Champ.Case("Journal de vente"), Champ.Case("Figer les écritures"), Champ.Case("Remise en banque générale"), Champ.Case("Remise en banque détaillée"), Champ.Case("Suivi des encaissements"), Champ.Case("Recherche d'encaissements")),
                Marche("Procédures collectives", Menus, false, Champ.Case("Comptes PC"), Champ.Case("Comptes Tiers payeur"), Champ.Case("Gestion de l'affectation (écritures déjà créées)"), Champ.Case("Ordonnances au Trésor"), Champ.Case("Provision multi-compte PC"), Champ.Case("Affect. T. Payeur défaut (écritures futures)"), Champ.Case("Ventilation coût PC"), Champ.Case("Etat des comptes PC"), Champ.Case("Saisie rapide de factures PC"), Champ.Case("Saisie rapide d'actes d'huissiers"), Champ.Case("Jonction de PC")),
                Marche("Préventions", Menus, false, Champ.Case("Comptes préventions"), Champ.Case("Gestion de l'affectation (écritures déjà créées)"), Champ.Case("Affect. T. Payeur défaut (écritures futures)"), Champ.Case("Ventilation coût préventions"), Champ.Case("Etat des comptes préventions")),
                Marche("Gestion Clients", Menus, false, Champ.Case("Relevé rapide d'un compte"), Champ.Case("Provisionner un compte"), Champ.Case("Relevé clients en compte"), Champ.Case("Gestion des comptes"), Champ.Case("Balance des comptes"), Champ.Case("Edition de la liste des Clients en compte"), Champ.Case("Gestion des clients divers"), Champ.Case("Edition d'étiquettes client")),
                Marche("Gestion Tarifs", Menus, false, Champ.Case("Liste des Articles"), Champ.Case("Liste des Charges"), Champ.Case("Groupes d'Articles"), Champ.Case("Taux de TVA"), Champ.Case("Catégories d'Articles"), Champ.Case("Editer les tarifs")),
                Marche("Lettres chèques", Menus, false, Champ.Case("Gestion des trop perçus"), Champ.Case("Lettres chèques groupées"), Champ.Case("Lettres chèques des notifications"), Champ.Case("Lettres chèques des clients en comptes"), Champ.Case("Liste des chèques émis"), Champ.Case("Visualisation des Chèques perdus"), Champ.Case("Lettres chèques des notifications EDI")),
                Marche("Internet", Menus, false, Champ.Case("Relevé rapide d'un compte WEB"), Champ.Case("Provisionner un compte WEB"), Champ.Case("Relevé clients WEB"), Champ.Case("Gestion des comptes WEB"), Champ.Case("Balance des comptes"), Champ.Case("Evolution du CA"), Champ.Case("Edition de la liste des Clients en compte")),
                Marche("Trait. périodiques", Menus, false, Champ.Case("Factures impayées"), Champ.Case("Journal de TVA"), Champ.Case("Centralisation des comptes avocats"), Champ.Case("Journal de vente"), Champ.Case("Encaissements non utilisés"), Champ.Case("Visualisation des encaissements rejetés"), Champ.Case("Gestion du BODACC")),
                Marche("Expertises", Menus, false, Champ.Case("Gestion des comptes d'expertises"), Champ.Case("Etat de rapprochement"), Champ.Case("Editions des expertises"), Champ.Case("Gestion des banques d'expertises"), Champ.Case("Transfert compte à compte")),
                Marche("Administration", Menus, false, Champ.Case("Paramètres globaux"), Champ.Case("Gestion des T.payeurs principaux"), Champ.Case("Gestion des banques"), Champ.Case("Gestion des modes de paiement"), Champ.Case("Libération d'affaire"), Champ.Case("Régénération d'une ligne d'édition"), Champ.Case("Statistiques"), Champ.Case("Gestion des droits")),
                Marche("Outils divers", Menus, false, Champ.Case("Relevé Bodacc"), Champ.Case("Rapport FIBEN"), Champ.Case("Intégration automatique des créances"), Champ.Case("Statistiques internes")),
                Marche("Comptabilité", Menus, false, Champ.Case("Saisie des écritures"), Champ.Case("Etat de rapprochement"), Champ.Case("Editions"), Champ.Case("Transfert des écritures en compta"), Champ.Case("Lettre chèques fournisseurs"), Champ.Case("Clôture partielle de journaux"), Champ.Case("Recherche d'écritures"), Champ.Case("Importation d'écritures")),
                Marche("Paramétrages", Menus, false, Champ.Case("Plan comptable"), Champ.Case("Liste des journaux"), Champ.Case("Gestion des fournisseurs"), Champ.Case("Gestion des exercices"), Champ.Case("Gestion des modèles")),
            ],
            Lignes =
            [
                Ligne("Claire Martin", "cmartin · 12 menus Expresso · rôles COMPTA", "Comptes du greffe", "Validee"),
                Ligne("Paul Bernard", "pbernard · aucun menu Expresso · rôles ACCUEIL", "Comptes du greffe", "AFaire"),
                Ligne("Sophie Leroy", "sleroy · 93 menus Expresso · administrateur", "Comptes du greffe", "Validee"),
                Ligne("Marc Petit", "mpetit · 4 menus Expresso · désactivé", "Comptes du greffe", "EnCours"),
                Ligne("Julie Moreau", "jmoreau · 2 menus Expresso", "Comptes du greffe", "Validee"),
                Ligne("Assistance Amitel", "hotline · 93 menus Expresso", "Comptes Amitel", "Validee"),
            ],
        },
    ];

    /// <summary>La consigne d'un onglet de « Droits Expresso » : une case par menu de l'onglet de frmDroitsGestion.frm.</summary>
    private const string Menus = "Un menu coché ouvre l'outil d'Expresso à ce compte. Un menu sans fonction dans RIG v2 se lit seulement.";

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);

    /// Un montant tenu en centimes entiers (125000 = 1 250,00 €), affiché comme web/src/format.ts
    /// (euros, deux décimales, séparateur de milliers fin).
    private static string Euros(long centimes)
    {
        var signe = centimes < 0 ? "-" : "";
        var entiers = (Math.Abs(centimes) / 100).ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');
        return $"{signe}{entiers},{Math.Abs(centimes) % 100:00} €";
    }
}

namespace RigV3Desktop.Pont.EcransGeneres;

// LE VERBE CONFIGURER du menu (lot 7 du plan « les 125 ecrans manquants du menu, au style
// Commandes web ») : le parametrage du greffe, ses acteurs, ses referentiels, ses modeles,
// ses exports et ses outils. Chaque descripteur reprend sa fiche RIG v2
// (Documentation\reference\proc\proc_<code>.md) : la section « Detail OPE » fait foi. Les
// etapes deviennent les marches, les regles les consignes, les messages les textes cites.
// Les lignes sont une demonstration anonyme (noms fictifs).
//
// Teinte du verbe : rang 7, classe rig-tcw__rang-7 dans wwwroot/rig-ecrans-generes.css (lot 9,
// deja sur main). rig-accueil.css n est pas modifie pour cela.
//
// Les procedures sans « Detail OPE » dans leur fiche (PROC_GED_NATURE_DOC) sont decrites d'apres
// leurs autres sections.
//
// Lot 14 du plan « RIG v3 100 % fonctionnel » (27/11/2026) : chaque descripteur d'acteur ou de referentiel qui a son lecteur et son
// ecrivain dans Serveur/Socle/EcransGeneres/ (Lecteur<Sujet>.cs, Ecrivain<Sujet>.cs, cites dans le descripteur) est realigne sur le
// code V2 qu'ils lisent : colonnes, criteres, groupes, sections. Un descripteur sans lecteur garde ses lignes d'exemple. fix-ok: mesure
// le 27/11/2026 en lisant le code V2, puis par le controle final du lot 14 -- ces descripteurs portaient les criteres, colonnes et
// groupes des exemples du lot 7 (FormRecherche_MANDATAIRE.cs:179-198 cherche par nom, CNBF, CNBF de structure et SIREN, pas par abrege ;
// OPE_GED_NATURE_DOC_READONLY.cs:44-46 montre code, libelle et type de document, pas des groupes « Décisions ») ; et cette note citait
// des ecrans pas encore branches : elle ne nomme plus que la regle, chaque descripteur cite son lecteur.
//
// Lot 15 du plan « RIG v3 100 % fonctionnel » (27/11/2026) : bornes, modeles, sceaux, modes de paiement, Expresso, requetes, IA, wiki,
// page web, CFE-NET et EDI. fix-ok: mesure le 27/11/2026 en lisant le code V2 -- ces descripteurs portaient les groupes, colonnes et
// gestes des exemples du lot 7 (« Espèces et chèque » / « Virement et carte » absents de ModePaiementRigDataGridView.cs:15-40 ; les
// gestes « Traiter / Rejeter / Masquer » de CFE-NET absents d'OPE_RESULTAT.cs, qui n'a que la correction greffe et Amitel ; aucun geste
// « Refuser » sur EDI RPVA alors que DataProcDemandeInscr.Refuse l'ecrit) : une edition par descripteur, citee la ou elle porte. Les
// ecrans dont la V2 lit une base absente du greffe (COMMUN_RIG, base WIKI) ou un service externe restent en exemple, la cause nommee
// dans leur descripteur.
//
// PROC_PARAM_LISTEEXCEL (lot 2 du plan-f4fb097f, 28/11/2026) : sa fiche RIG v2 decrit une coquille (« Nature reelle du plugin :
// une coquille, pas une couche OPE ») parce qu'elle n'a lu que le plugin du menu ; la fonction est dans le programme client du meme
// nom de classe, Source\Judiciaire\Exe\RIG_CLIENT_PARAM_LISTEEXCEL. Elle ne lit la base du greffe qu'en LECTURE (son export est un
// script .sql pose sur le poste) : forme Consultation, LecteurParametrageListesExcel.cs ; l'export, EcrivainParametrageListesExcel.cs.
// fix-ok: pas un correctif -- ecran neuf du lot 2, mesure manquant le 28/11/2026 par le banc ParcoursCompletCheck (« aucun ecran : ni
// descripteur ni composant ») ; son geste Exporter suit la decision du lot 3 (un export de la V2 pose son edition dans la file).
//
// PROC_REQUETES, PROC_BORNE, PROC_WIKI (lot 4 du plan « Copie de dev de RIG v3 enrichie », 29/11/2026) : leurs tables (COMMUN_RIG et
// base WIKI) sont reprises au schema commun de la base du greffe depuis le lot 3 ; chaque descripteur est realigne sur le code V2 que son
// lecteur et son ecrivain lisent (Lecteur/EcrivainRequetesMetier.cs, LecteurJournalBornes.cs, Lecteur/EcrivainAideGreffe.cs), et ce que
// la V3 ne reprend pas est dit dans ses consignes. fix-ok: pas un correctif -- branchement de trois ecrans mesures rouges « exemple :
// aucun lecteur au serveur » par ParcoursCompletCheck (parcours-complet.md du 29/11/2026 14:51, sur 660a21b + lots 1 et 3).

public sealed class DomaineConfigurer : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_REQUETES", Titre = "Requêtes métier", Sujet = "requêtes",
            // Lot 4 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026) : BRANCHE -- le catalogue (REQUETE, REQUETE_CRITERE de
            // COMMUN_RIG) est repris au schema commun de la base du greffe (lot 3), lu par LecteurRequetesMetier.cs comme un agent du greffe
            // le voit dans RIG v2 (OPE_REQUETE.cs:285-303) ; « Exécuter » joue la requete choisie par EcrivainRequetesMetier.cs (criteres,
            // controle de securite RequetesHelper.CheckRequeteSql au mot pres, limite de lignes), en lecture seule, rend son resultat en
            // classeur et place l'execution dans la file des editions. NON REPRIS, dit dans les consignes : la grille de resultat a l'ecran
            // (la forme Etat n'a pas de grille aux colonnes libres : le classeur la remplace, comme « Exporter ») ; Ajouter, Modifier,
            // Dupliquer, Supprimer et Voir une requete (reserves a Amitel, FORM_REQUETES.cs:44-55 : le catalogue est commun a tous les
            // greffes). Lot 16 du plan-0b5d53ce (04/12/2026) : les FAVORIS (ultFavoris, ultAddFavori, ultSuppFavoris, OPE_REQUETE.cs:115-202)
            // et ce qu'un agent d'Amitel voit en plus (:299-303) -- la liste lit l'agent (ILectureDeLAgent), l'ecrivain ses favoris.
            // fix-ok: extension, pas un correctif -- cause mesuree du manque : la route des lignes n'avait pas l'appelant
            // (ModuleEcransGeneres.cs:32-53 avant le lot 16) ; trois retouches de ce descripteur : gestes et questions, la marche, le resultat.
            Forme = FormeEcran.Etat,
            // Les parametres de la V2 : la requete et le domaine (OPE_REQUETE), la case « Afficher vos requêtes favorites » (ultFavoris),
            // les criteres de la requete (OPE_CRITERES) et la limite de lignes (ultTopMax, 10 000 par defaut).
            Parametres = ["Requête", "Domaine", Champ.Case("Favoris"), "Critères", Champ.Nombre("Lignes au plus")],
            Colonnes = ["Requête", "Domaine", "Critères", "Description"],
            Gestes = ["Exécuter", "Ajouter aux favoris", "Retirer des favoris"],
            // Les questions de RIG v2 avant les favoris (ultAddFavori_ButtonClick, ultSuppFavoris_ButtonClick, OPE_REQUETE.cs:187, :196), au mot pres.
            Confirmations = new Dictionary<string, string>
            {
                ["Ajouter aux favoris"] = "Ajouter la requete '{lignes}' à vos favoris ?",
                ["Retirer des favoris"] = "Supprimer la requête '{lignes}' de vos favoris ?",
            },
            Recherche = "Rechercher une requête par son nom…",
            Criteres = ["Requête", "Domaine", "Favoris"],
            Valider = "Exécuter",
            Rang = 7,
            Etats = EtatsEcran.Trois("Critères à saisir", "En cours", "Prête à exécuter"),
            Groupes = ["Requêtes préparées", "Requêtes à critères"],
            Sections =
            [
                new MarcheEcran("Requête", "Choisissez UNE requête : saisissez son nom dans « Requête » (ou son domaine dans « Domaine ») jusqu'à n'avoir qu'elle à l'écran. Vous voyez les requêtes actives de votre greffe ; un domaine montre aussi les désactivées, comme RIG v2 (un agent d'Amitel voit toutes les requêtes et leurs greffes). Une requête favorite porte « (★) » ; cochez « Favoris » pour ne voir que vos favoris. « Ajouter aux favoris » et « Retirer des favoris » portent sur la requête à l'écran, après la question de RIG v2.", true,
                    ["Requête", "Domaine", Champ.Case("Favoris"), "Description"]),
                new MarcheEcran("Critères", "Chaque critère de la requête est obligatoire. Saisissez-les dans « Critères » sous la forme « Libellé = valeur », séparés par « ; » (une date en jj/mm/aaaa) ; un critère non saisi prend sa valeur par défaut. RIG v2 affiche un formulaire qui change avec la requête : RIG v3 n'en a pas.", false,
                    ["Critères"]),
                new MarcheEcran("Exécution", "« Exécuter » passe d'abord le contrôle de sécurité de RIG v2 (lecture seule : aucun mot-clé d'écriture, aucune procédure système) ; RIG v3 n'exécute qu'un SELECT seul (sans WITH, DECLARE ni table temporaire). Au plus « Lignes au plus » lignes (10 000 par défaut).", true,
                    [Champ.Nombre("Lignes au plus")]),
                new MarcheEcran("Résultat de la requête", "RIG v2 affiche le résultat dans une grille ; RIG v3 le rend en classeur Excel enregistré sur le poste (ce que fait « Exporter » dans RIG v2), avec le nombre de données extraites, et place l'exécution dans la file des éditions. Non repris dans RIG v3 : Ajouter, Modifier, Dupliquer, Supprimer et Voir une requête (réservés à Amitel : le catalogue est commun à tous les greffes).", false,
                    [Champ.Tableau("Lignes du résultat")]),
            ],
            Lignes =
            [
                new LigneEcran("Dossiers ouverts par mois", "domaine RCS · sans critère · exemple : catalogue des requêtes de COMMUN_RIG, lu quand le serveur répond", "Requêtes préparées", "Validee", []) { Valeurs = ["Dossiers ouverts par mois", "RCS", "", "Dossiers immatriculés, par mois"] },
                new LigneEcran("Mandataires actifs", "domaine JUDICIAIRE · sans critère · exemple : catalogue des requêtes de COMMUN_RIG, lu quand le serveur répond", "Requêtes préparées", "Validee", []) { Valeurs = ["Mandataires actifs", "JUDICIAIRE", "", "Les mandataires actifs du greffe"] },
                new LigneEcran("Tiers payeurs actifs", "domaine FACTURATION · sans critère · exemple : catalogue des requêtes de COMMUN_RIG, lu quand le serveur répond", "Requêtes préparées", "Validee", []) { Valeurs = ["Tiers payeurs actifs", "FACTURATION", "", ""] },
                new LigneEcran("Instances du trimestre", "domaine JUDICIAIRE · 2 critères : Du, Au · exemple : catalogue des requêtes de COMMUN_RIG, lu quand le serveur répond", "Requêtes à critères", "Validee", []) { Valeurs = ["Instances du trimestre", "JUDICIAIRE", "Du, Au", "Début et fin du trimestre en cours par défaut"] },
                new LigneEcran("Affaires par cabinet", "domaine JUDICIAIRE · 1 critère : Cabinet · exemple : catalogue des requêtes de COMMUN_RIG, lu quand le serveur répond", "Requêtes à critères", "AFaire", []) { Valeurs = ["Affaires par cabinet", "JUDICIAIRE", "Cabinet", ""] },
                new LigneEcran("Relances de paiement", "domaine FACTURATION · 1 critère : Depuis le · exemple : catalogue des requêtes de COMMUN_RIG, lu quand le serveur répond", "Requêtes à critères", "AFaire", []) { Valeurs = ["Relances de paiement", "FACTURATION", "Depuis le", ""] },
                new LigneEcran("Décisions par juge", "domaine JUDICIAIRE · 1 critère : Juge · exemple : catalogue des requêtes de COMMUN_RIG, lu quand le serveur répond", "Requêtes à critères", "AFaire", []) { Valeurs = ["Décisions par juge", "JUDICIAIRE", "Juge", ""] },
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_GESTDATE", Titre = "Dates de travail", Sujet = "dates de travail",
            // Retire le 03/12/2026 (4beff5fb), REMIS au lot 5 du plan-78e3a1ea (TRA-017, 20/12/2026) tel qu'en 4beff5fb^ : la story exige une
            // date de travail changee a l'ecran puis relue. Les dates ACTIVES de DATE_TRAVAIL (DateTravail.cs:48) et les champs de leur bloc V2
            // (OPE_DATE_TRAVAIL.cs:40-44). Lignes : LecteurDatesTravail.cs ; gestes (Modifier seul, la V2 n'ajoute ni ne supprime) :
            // EcrivainDatesTravail.cs, qui joue la regle de la route des dates de travail (Serveur/Socle/Reglages/DatesTravail.cs). Groupes et
            // etats : le controle de la V2, pour WINS et DATW seulement (DoVerifier).
            Forme = FormeEcran.Referentiel, Ajout = false, Suppression = false,
            Colonnes = ["Code", "Libellé", Champ.Date("Date de travail"), Champ.Date("Date de fraîcheur"), Champ.Case("Date de travail automatique"),
                        Champ.Case("Date de fraîcheur automatique"), Champ.Date("Ancienne date de travail")],
            Recherche = "Rechercher une date de travail…",
            Criteres = ["Code", "Libellé"],
            // Bouton final cite par la fiche v2 : bouton VALIDER (proc_gestdate.md, Detail OPE)
            Valider = "Valider",
            Rang = 7,
            Etats = EtatsEcran.Trois("Date à corriger", "Fraîcheur à vérifier", "À jour"),
            Groupes = ["RCS et endettement", "Autres dates"],
            Sections =
            [
                new MarcheEcran("Date de travail", "Il faut la fonction « GESTDATE » pour modifier. Pour le RCS et l'endettement (WINS, DATW), une date postérieure à aujourd'hui est une erreur bloquante. Si la date change, l'ancienne est archivée. « Automatique » : la date prend la date du jour et ne se saisit plus.", true,
                    ["Code", "Libellé", Champ.Date("Date de travail"), Champ.Case("Date de travail automatique"), Champ.Date("Ancienne date de travail")]),
                new MarcheEcran("Date de fraîcheur", "Pour le RCS et l'endettement, une date postérieure à aujourd'hui donne un avertissement (« très dangereux ») : l'enregistrement reste possible. « Automatique » : elle suit la date de travail et ne se saisit plus ; la cocher avertit d'un risque (un néant délivré à la date de travail). Pour les inscriptions (WINS), les états d'endettement commandés qu'elle rend diffusables s'éditent à l'enregistrement, sauf si la case est décochée.", true,
                    [Champ.Date("Date de fraîcheur"), Champ.Case("Date de fraîcheur automatique"), Champ.Case("Éditer les états d'endettement en attente")]),
            ],
            Lignes =
            [
                new LigneEcran("Inscriptions", "code WINS · travail 12/03/2026 · fraîcheur 11/03/2026", "RCS et endettement", "Validee", []),
                new LigneEcran("RCS", "code DATW · travail 13/03/2026 · fraîcheur 20/03/2026", "RCS et endettement", "EnCours", []),
                new LigneEcran("Judiciaire", "code DATJ · travail 13/03/2026 · fraîcheur non renseignée", "Autres dates", "Validee", []),
                new LigneEcran("Bilans", "code DATB · travail 12/03/2026 · fraîcheur 11/03/2026 · automatique", "Autres dates", "Validee", []),
                new LigneEcran("Registre des sûretés", "code DATS · travail 11/03/2026 · fraîcheur 10/03/2026", "Autres dates", "Validee", []),
                new LigneEcran("RCS (saisie future)", "code DATW · travail 31/12/2026 · fraîcheur non renseignée", "RCS et endettement", "AFaire", []),
            ],
        },
    ];
}

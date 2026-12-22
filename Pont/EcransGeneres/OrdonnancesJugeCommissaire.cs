namespace RigV3Desktop.Pont.EcransGeneres;

// « ORDONNANCES DU JUGE-COMMISSAIRE » (PROC_ORDOJC) : ecran NEUF de la V3, par lot (lot 3 du plan-2e5c5f29, 21/12/2026). RIG v2 rend chaque
// ordonnance du juge-commissaire sur une contestation de creance par une MJUD, une instance a la fois (« Modifier les données d'une affaire »,
// PROC_MJUD) : 43 % des MJUD validees depuis 2025 sur RIG_DEV (6 850, types de role JRJC), environ 36 par agent et par jour, 97 % en series de
// 10 et plus. Ici, la liste des contestations dont l'ordonnance reste a rendre, cochees par serie, et UN geste qui ecrit pour chaque instance
// cochee ce qu'une MJUD seule ecrit : la decision, son chef de demande (le motif), son edition, la demande MJUD validee.
// Constats, requetes RIG_DEV et sources : en tete de Serveur/Socle/EcransGeneres/EcrivainOrdonnancesJugeCommissaire.cs ; la liste :
// LecteurOrdonnancesJugeCommissaire.cs. Une instance qui sort du commun s'ouvre dans « Modifier une instance » (geste « Ouvrir l'instance »).
//
// LES GROUPES : le ressort de l'ordonnance, que fixe le montant declare de la creance (constat (c) : sur RIG_DEV, chaque type « dernier ressort »
// porte une creance de 5 000 EUR au plus, chaque type « premier ressort » une creance de plus -- 6 300 decisions sur 6 300 ; art. R. 721-6 du code de
// commerce) : l'agent coche ensemble des lignes d'un meme ressort pour un meme type. Les groupes d'un ecran genere sont une liste fixe (banc
// EcransGeneresBaseCheck, section 4) : la PC (son debiteur) et le juge-commissaire du cabinet sont donc ECRITS sur chaque ligne, la liste est
// rangee par juge-commissaire, puis par PC, puis par role, et les filtres de la barre (les mots de la ligne) les isolent.
// LES SAISIES de l'action (constat (c), series de 10 MJUD et plus d'un agent un jour) : la date prevue, le juge et le greffier sont communs a la
// serie (une seule date dans 101 series sur 120, un seul juge dans 106, un seul greffier dans 118) ; le type et son motif varient (5,3 types par
// serie) : une validation par type. Les types et les motifs offerts sont ceux des ordonnances KCC7 de RIG_DEV depuis 2025 (50 decisions et plus ;
// les motifs, les codes chefs de ces instances).
public sealed class DomaineOrdonnancesJugeCommissaire : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_ORDOJC", Titre = "Ordonnances du juge-commissaire", Sujet = "contestations de créances",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un rôle, une PC, un créancier, un débiteur…",
            // Isoler une PC ou un juge-commissaire (la liste « groupée par PC ou par juge-commissaire » ; LecteurOrdonnancesJugeCommissaire).
            Criteres = ["Procédure collective", "Juge-commissaire du cabinet"],
            // Le bouton de RIG v2 qui clot la MJUD : « Valider » (FORM_MJUD), joue ici pour chaque instance cochee.
            Valider = "Valider les ordonnances",
            Rang = 2,
            Gestes = ["Valider les ordonnances", "Ouvrir l'instance"],
            Parametres =
            [
                Champ.Liste("Type d'ordonnance",
                    "OJC.DR · Ordo juge commissaire défaut réponse Dernier ressort",
                    "OJC.DR PR · Ordonnance défaut de réponse premier ressort",
                    "JCCREACCD · Ordo. JC admission créance acceptée dernier ressort",
                    "JCCREACCP · Ordo. JC admission créance acceptée premier ressort",
                    "JCCREREJD · Ordo. JC admission créance rejetée dernier ressort",
                    "JCCREREJP · Ordo. JC admission créance rejetée premier ressort",
                    "OJCI.PR · Ordonnance instance en cours Premier ressort",
                    "JCINCOMP · Ordo. JC incompétence"),
                Champ.Liste("Motif de l'ordonnance",
                    "30J0 · Attendu que le mandataire judiciaire… (défaut de réponse)",
                    "30J1 · Attendu que le mandataire judiciaire… (défaut de réponse, variante)",
                    "DAC · Attendu que les intéressés Nous rapportent…",
                    "DEB · Attendu que la créance telle qu'elle…",
                    "DEF1 · Attendu que régulièrement convoqué…",
                    "DEF2 · Attendu que régulièrement convoqué… (variante)",
                    "ABD · Attendu que le créancier déclare…",
                    "DEF0 · Attendu qu'en ne se présentant pas…",
                    "DBLE · Attendu que la créance a été admise…",
                    "REJ · Attendu que le créancier reconnaît…",
                    "INST · Existence d'une instance en cours",
                    "INCPOURV · Existence d'une contestation sérieuse"),
                Champ.Date("Date prévue"), "Juge-commissaire", "Greffier",
            ],
            // « À rendre » : le cabinet du juge-commissaire est passe ; « Cabinet à venir » : RIG v2 laisse rendre avant (697 MJUD sur 6 320 depuis
            // 2025) ; « Rendue » : l'ordonnance rendue AUJOURD'HUI par une MJUD (la serie du jour reste visible, rien n'y est coche).
            Etats = EtatsEcran.Trois("À rendre", "Cabinet à venir", "Rendue"),
            Groupes = ["Dernier ressort (5 000 € et moins)", "Premier ressort (plus de 5 000 €)"],
            Sections =
            [
                Marche("Contestations à rendre", "Les contestations de créance devant le juge-commissaire, nées de l'intégration des créances, sans décision. " +
                    "Chaque ligne nomme son rôle, sa PC et son débiteur, la créance déclarée, le cabinet et son juge-commissaire.", true,
                    "Rôle", "Procédure collective", "Créancier", "Créance déclarée", "Cabinet", "Juge-commissaire"),
                Marche("Ordonnance de la série", "Le type, le motif, la date prévue, le juge-commissaire et le greffier, saisis une fois pour les lignes " +
                    "cochées. « Valider les ordonnances » écrit pour chacune ce qu'une MJUD écrit : la décision, son motif, son édition, la demande " +
                    "validée. Une instance refusée passe seule en rouge, les autres sont rendues. « Ouvrir l'instance » ouvre une ligne dans " +
                    "« Modifier une instance » pour un cas particulier.", true,
                    "Type d'ordonnance", "Motif de l'ordonnance", Champ.Date("Date prévue"), "Juge-commissaire", "Greffier"),
            ],
            Lignes =
            [
                Ligne("Créancier Alpha SAS", "Rôle 2026JC00601 · PC 2026/0042 · BÊTA BÂTIMENT · 3 200,00 € déclarés · cabinet du 10/03/2026 · juge-commissaire GAMMA",
                    "Dernier ressort (5 000 € et moins)", "AFaire"),
                Ligne("Créancier Delta SARL", "Rôle 2026JC00602 · PC 2026/0042 · BÊTA BÂTIMENT · 12 400,00 € déclarés · cabinet du 10/03/2026 · juge-commissaire GAMMA",
                    "Premier ressort (plus de 5 000 €)", "AFaire"),
                Ligne("Créancier Iota SA", "Rôle 2026JC00604 · PC 2026/0042 · BÊTA BÂTIMENT · 4 980,00 € déclarés · cabinet du 10/03/2026 · juge-commissaire GAMMA",
                    "Dernier ressort (5 000 € et moins)", "AFaire"),
                Ligne("Créancier Kappa", "Rôle 2026JC00605 · PC 2026/0045 · LAMBDA HABITAT · 27 300,00 € déclarés · cabinet du 10/03/2026 · juge-commissaire OMICRON",
                    "Premier ressort (plus de 5 000 €)", "AFaire"),
                Ligne("Créancier Epsilon", "Rôle 2026JC00603 · PC 2026/0047 · ZÊTA TRANSPORTS · 850,00 € déclarés · cabinet du 24/03/2026 · juge-commissaire GAMMA",
                    "Dernier ressort (5 000 € et moins)", "EnCours"),
                Ligne("Créancier Mu SARL", "Rôle 2026JC00606 · PC 2026/0047 · ZÊTA TRANSPORTS · 9 100,00 € déclarés · cabinet du 24/03/2026 · juge-commissaire GAMMA",
                    "Premier ressort (plus de 5 000 €)", "EnCours"),
                Ligne("Créancier Êta", "Rôle 2026JC00598 · PC 2026/0042 · BÊTA BÂTIMENT · 1 100,00 € déclarés · OJC.DR rendue aujourd'hui",
                    "Dernier ressort (5 000 € et moins)", "Validee"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

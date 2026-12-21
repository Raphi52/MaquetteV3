namespace RigV3Desktop.Pont.EcransGeneres;

// RAPPROCHER, DISSOCIER, CORRIGER UNE ENTREPRISE (TRA-015, lot 10 du plan-78e3a1ea « Reconstruction de RIG — phase 3 », 20/12/2026) :
// les trois processus VB6 de RIG v2 qui touchent l'ENTREPRISE d'un dossier du registre, sans fiche proc_*.md -- RCS_RAPP « Rapprocher
// un dossier RCS à une entreprise » (ULT_RAPP_VERIF.cls, ULT_1RAPPROCHE.cls), RCS_DISS « Dissociation d'entreprise » (ULT_G0DISS.cls,
// ULT_DISS_VERIF.cls, ULT_9PRE_DISS.cls, ULT_9DISS.cls) et XENTREP « Correction d'une entreprise » (ULT_XENTREP.cls), sous
// D:\RigApplication\Source\VB6\Bin Ult\ULT_CMEUNIER\ULT_CMEUNIER_GENERIQ\ et ULT_JCORRADI_RCS\. RIG v2 les lance depuis un dossier ;
// la V3 les réunit dans UNE opération sur les mêmes objets (les dossiers d'une entreprise), un bouton par processus, comme les gestes
// nommés d'une Operation (FormeOperation.tsx, PLUSIEURS GESTES). L'écran « Rapprocher des acteurs » (PROC_RAPPACTEUR, juges et
// mandataires) reste retiré (Pont/MenuAccueil.cs, Retires) : il ne rapprochait pas des entreprises.
//
// Lignes, recherche et fiche : Serveur/Socle/EcransGeneres/LecteurRapprochementEntreprises.cs ; les trois gestes :
// EcrivainRapprochementEntreprises.cs, qui joue les règles de Serveur/Socle/Entreprises/GestesEntreprises.cs (celles des routes de
// TRA-015) dans la transaction du geste. Le détail et les écarts : docs/reconstruction/transverse-entreprises-agents.md.
//
// Les lignes sont une démonstration ANONYME (noms fictifs).
public sealed class DomaineRapprocherEntreprises : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_RCS_RAPP", Titre = "Rapprocher des entreprises", Sujet = "entreprises du registre",
            Forme = FormeEcran.Operation,
            Recherche = "Rechercher une dénomination, un SIREN, un numéro de gestion…",
            // Ce que la recherche de l'entreprise de RIG v2 (ULT 1RC_ENDSNI) cherche aussi seul : le SIREN, un numéro de gestion.
            Criteres = ["SIREN", "Numéro de gestion"],
            Valider = "Rapprocher",
            // Un bouton par processus de RIG v2 ; chacun exige SA fonction (RCS_RAPP, RCS_DISS, XENTREP), l'écran s'ouvrant avec l'une d'elles.
            Gestes = ["Rapprocher", "Dissocier", "Corriger l'entreprise"],
            Rang = 2,
            // « Rapprochée » n'a pas de ligne : l'entreprise rapprochée est supprimée (ULT_1RAPPROCHE.cls) ; son dossier rejoint l'entreprise
            // gardée, qui a dès lors plusieurs dossiers.
            Etats = EtatsEcran.Trois("Un seul dossier", "Plusieurs dossiers", "Rapprochée"),
            // ULT_RAPP_VERIF.cls : une personne physique (A1, A2) ne se rapproche que d'une personne physique ; l'écran ne coche que des
            // lignes d'un même groupe.
            Groupes = ["Personnes morales", "Personnes physiques"],
            Sections =
            [
                Marche("Ce que porte l'entreprise", "L'entreprise du dossier coché : son identité, ses dossiers et ce qui la cite ailleurs dans la base du greffe. Rapprocher reporte tout cela sur l'entreprise gardée.", false,
                    Champ.Tableau("Identité"), Champ.Tableau("Dossiers"), Champ.Tableau("Ce qui la cite")),
                Marche("Rapprochement", "Rapprocher : le dossier coché, et avec lui tous les dossiers de son entreprise, leurs procédures collectives et préventions, ses parties et ses débiteurs, passent sur l'entreprise du dossier de destination ; l'entreprise rapprochée est supprimée. Hors agents commerciaux et EIRL, chaque dossier rapproché doit être radié, et une personne physique ne se rapproche que d'une personne physique.", false,
                    "Numéro de gestion de destination"),
                Marche("Nouvelle identité", "Dissocier : le dossier coché quitte son entreprise, qui doit garder au moins un autre dossier ou un non-inscrit, et reçoit une nouvelle entreprise avec ses procédures collectives ; elle prend l'identité saisie ici, sinon celle de l'entreprise quittée. Corriger l'entreprise : l'identité saisie remplace celle de l'entreprise du dossier coché, un champ laissé vide garde sa valeur. La civilité et la dénomination restent obligatoires ; le SIREN suit le contrôle de RIG v2.", false,
                    "Civilité", "Dénomination", "Nom", "Prénom", "Nom d'usage", "Sigle", "SIREN", "Forme juridique", "Code NAF"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Dossier 2001 B 00411 · radié · SIREN 900 300 001 · 2 entreprises à ce SIREN", "Personnes morales", "AFaire"),
                Ligne("Alpha Services", "Dossier 2011 B 00932 · SIREN 900 300 001 · 2 entreprises à ce SIREN", "Personnes morales", "AFaire"),
                Ligne("Bêta Industrie SAS", "Dossier 2003 B 00120 · radié · 2 dossiers dans l'entreprise", "Personnes morales", "EnCours", 0),
                Ligne("Bêta Industrie SAS", "Dossier 2019 B 00877 · 2 dossiers dans l'entreprise", "Personnes morales", "EnCours", 0),
                Ligne("Gamma Conseil SARL", "Dossier 2005 B 00316 · radié · SIREN 900 300 027 · 2 entreprises à ce SIREN", "Personnes morales", "AFaire"),
                Ligne("Gamma Conseil", "Dossier 2016 B 00544 · SIREN 900 300 027 · 2 entreprises à ce SIREN", "Personnes morales", "AFaire"),
                Ligne("DELTA Jean", "Dossier 2008 A 00210 · radié · SIREN 900 300 035 · 2 entreprises à ce SIREN", "Personnes physiques", "AFaire"),
                Ligne("DELTA Jean", "Dossier 2021 A 00098 · SIREN 900 300 035 · 2 entreprises à ce SIREN", "Personnes physiques", "AFaire"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}

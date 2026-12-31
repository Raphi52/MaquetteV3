namespace RigV3Desktop.Pont.EcransGeneres;

// « BATEAUX ET NAVIRES » (RIG v2 : PROC_BATEAU, codes RECH_NAV, XNAV, CNAV, RECH_BAT, XBAT, CBAT ; lot 7 du plan-502d009e, 30/12/2026) : les navires (de mer) et les bateaux (de riviere)
// que greve une inscription. RIG v2 avait six codes de menu ; ici, un seul ecran : la liste cherchable a gauche, la fiche a droite, creer et corriger au meme endroit.
// SOURCE : D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_BATEAU et EtapeRCS\Rig_Etape_Endettement\ETP_INSCRIPTION (OPEG_BATEAU, OPE_BATEAU_HF, OPE_COPROPRIETE).
// Serveur : LecteurBateaux.cs, EcrivainBateaux.cs. Mise en page a lui : web/src/ecrans/EcranBateaux.tsx (EcranGenere.tsx).
public sealed class DomaineBateaux : IDomaineEcrans
{
    private const string Navires = "Navires", Fluviaux = "Bateaux fluviaux";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_BATEAU", Titre = "Bateaux et navires", Sujet = "bateaux",
            Forme = FormeEcran.Referentiel, ParLot = false, Suppression = false,
            Recherche = "Nom, ancien nom, numéro…",
            Criteres = ["Nature", "Copropriétaire"],
            Valider = "Enregistrer",
            Rang = 1,
            Etats = [new("AFaire", "Sans inscription", "validee"), new("EnCours", "Inscription en vigueur", "en-attente"), new("Validee", "Enregistré", "validee")],
            Groupes = [Navires, Fluviaux],
            Colonnes = ["Numéro", "Nom", "Port", Champ.Nombre("Inscriptions en vigueur")],
            Sections =
            [
                new("Bateau", "Un navire porte un numéro d'enregistrement et un port ; un bateau fluvial, un numéro d'immatriculation.", true,
                    [
                        Champ.Liste("Nature", "Navire", "Bateau fluvial").Requis(), Champ.Texte("Numéro d'enregistrement").Requis(), Champ.Texte("Numéro d'immatriculation").Requis(),
                        Champ.Texte("Nom").Requis(), Code("Port", "ports").Requis(), Champ.Texte("Registre"), Code("Domaine de commerce", "domaines"), Champ.Texte("Longueur"), Champ.Texte("Jauge"),
                        Champ.Texte("Nationalité"), Champ.Texte("Numéro matricule douane"), Champ.Texte("Numéro OMI"), Champ.Texte("Numéro CIN"), Champ.Texte("Nom du gardien"),
                        Champ.Date("Date d'immatriculation"), Champ.Texte("Lieu d'immatriculation"), Champ.Zone("Propriétaire"), Champ.Zone("Description"),
                    ]),
                new("Copropriété", "Les parts des copropriétaires font 100 % ensemble.", true,
                    [
                        Champ.ListeEditable("Copropriétaires", "Nom ou raison sociale", "Civilité", "Prénoms", "Nom d'usage", "Nationalité", "SIREN", "Forme juridique", "Part (%)", "Gérant", "Date de début",
                            "Adresse", "Code postal", "Ville") with
                        {
                            Ajouter = "Ajouter un copropriétaire", ColonnesCases = ["Gérant"],
                            ListesColonnes = new Dictionary<string, string> { ["Civilité"] = "civilites", ["Nationalité"] = "nationalites", ["Forme juridique"] = "formes" },
                        },
                    ]),
                new("Inscriptions liées", "Toutes les inscriptions prises sur ce bateau, sous ses noms successifs.", false, [Champ.Tableau("Inscriptions du bateau")]),
                new("Fiches précédentes", "Chaque changement d'un navire garde la fiche d'avant.", false, [Champ.Tableau("Anciennes fiches")]),
            ],
            // Demonstration ANONYME : bateaux fictifs, jamais des donnees reelles.
            Lignes =
            [
                L("BX1001", "ÉTOILE FICTIVE", "Bordeaux", 1), L("LR2002", "MOUETTE EXEMPLE", "La Rochelle", 0), L("AC3003", "PINASSE DÉMO", "Arcachon", 0), L("BA4004", "THONIER EXEMPLE", "Bayonne", 0),
                L("BX000001F", "PÉNICHE EXEMPLE", "", 1, Fluviaux), L("PA000002F", "CHALAND FICTIF", "", 0, Fluviaux),
            ],
        },
    ];

    private static ChampEcran Code(string libelle, string liste) => Champ.Texte(libelle) with { ListeDeCodes = liste };

    private static LigneEcran L(string numero, string nom, string port, int inscriptions, string groupe = Navires)
        => new(nom, string.Join(" · ", new[] { numero, port, inscriptions == 0 ? "" : $"{inscriptions} inscription en vigueur" }.Where(x => x.Length > 0)), groupe, inscriptions > 0 ? "EnCours" : "AFaire", [])
            { Valeurs = [numero, nom, port, $"{inscriptions}"] };
}

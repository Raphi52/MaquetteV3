namespace RigV3.Serveur.Import;

/// <summary>
/// LES TYPES DE DEMANDE, LES COMMANDES ET LES DEMANDES INDUITES (lot 29 du plan-ed72ac5b, 29/12/2026). Base/migrations/RCS-017_types-commandes.sql ; explique : docs/reconstruction/modele-v3/guichet.md.
/// Le demandeur (EXPRIMER) est a la demande : <see cref="ReglesDemandes"/>.
///
/// Mesure sur RIG_DEV entier le 29/12/2026 (lecture seule) : 893 types de demande, aucun lien vers un type absent ; 864 175 commandes, dont 1 389 d'une demande effacee, 37 d'un dossier et 2 141 d'un
/// non-inscrit effaces, aucune des deux a la fois, onze codes hors de la liste ; 140 716 demandes induites, aucune par elle-meme, 783 par plusieurs.
/// </summary>
public sealed class ReglesCommandes : IReglesImport
{
    private const string Induire = "INDUIRE";

    public string Domaine => Registre.Schema;

    public IEnumerable<TableImport> Tables => [.. Commandes.Tables.Select(t => t.Regle()), Induites];

    private static TableImport Induites => ReglesPersonnes.Regle("rcs.LienDemande", Induire, new OrigineV2(Induire, "X_INDR_ID_X_INDR",
        [new("X_INDR_ID_DMND_DEMANDE_INDUITE", "IdDemande"), new("X_INDR_ID_DMND_DEMANDE_INDUCTR", "IdDemandeOrigine"), new("", "Nature", Conversion.Constante("Induite"))])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("X_INDR_", ("quand et par quelle regle le moteur de RIG v2 l'a creee : aucun ecran ne le lit, et la demande dit sa date", "CODE_INDUCTION DATE DATE_DEPART")),
        }, ("IdDemande", null), ("IdDemandeOrigine", null));
}

/// <summary>Les cartes des types de demande et des commandes : l'import, et le SQL de RIG v2 range en donnee, qui y retrouve leurs noms.</summary>
public static class Commandes
{
    private const string Moteur = "un reglage de la file de travail ou des ecrans de RIG v2, que la V3 n'a pas";

    private static readonly Registre.Table Type = new("CATEGORIE", "TypeDemande", "CTGR_ID_CTGR",
    [
        ("CTGR_ID_CTGR", "Id"), ("CTGR_REFERENCE", "Reference"), ("CTGR_NIVEAU", "Niveau"), ("CTGR_ID_CTGR_DOMAINE", "IdDomaine"), ("CTGR_ID_CTGR_FAMILLE", "IdFamille"), ("CTGR_ID_CTGR_ACTIVITE", "IdActivite"),
        ("CTGR_CODE_DATE_TRAVAIL", "CodeDateTravail"), ("CTGR_ABREGE", "Abrege"), ("CTGR_NOM", "Nom"), ("CTGR_LIBELLE", "Libelle"), ("CTGR_LIBELLE_ECRAN", "LibelleEcran"),
        ("CTGR_LIBELLE_EDITION", "LibelleEdition"), ("CTGR_FAMILLE_DOSSIER", "FamilleDossier"), ("CTGR_SAISIE_ARRIVEE", "EstSaisieArrivee"), ("CTGR_REGISTRE_ARRIVEE", "EstRegistreArrivee"),
    ])
    {
        Liens = ["IdDomaine", "IdFamille", "IdActivite", "CodeDateTravail"],
        Conversions = new()
        {
            ["CTGR_CODE_DATE_TRAVAIL"] = Conversion.VideEnNull,
            ["CTGR_SAISIE_ARRIVEE"] = new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)"),
        },
        Ecartees = EcartsDeListe.Ecarter("CTGR_",
            (Moteur, "ID_MDPRC CREATION_DOSSIER CREATION_ENTREPRISE CASE_COURRIER AFFICHAGE_TOUS DUREE_PREVUE DISTRIBUTION_AUTO AFFICHAGE_DISTRI PRIORITE_GROUPE INDEX_AIDE"),
            ("le service, vide partout dans RIG_DEV", "ID_SRVC"),
            ("la variante propre a un greffe : vide partout dans RIG_DEV", "CODE_DATE_TRAVAIL_CLT LIBELLE_ECRAN_CLT LIBELLE_EDITION_CLT FAMILLE_DOSSIER_CLT INDEX_AIDE_CLT CASE_COURRIER_CLT")),
    };

    private static readonly Registre.Table TypeCommande = new("COMMANDE_TYPE", "TypeCommande", "R_COMMANDETY_VALEUR",
    [
        ("R_COMMANDETY_VALEUR", "Code"), ("R_COMMANDETY_LIBELLE_ECRAN", "Libelle"), ("R_COMMANDETY_EXHAUSTIF_EDIT", "LibelleEdition"), ("R_COMMANDETY_DEVELOPPE_EDIT", "LibelleDeveloppe"),
        ("R_COMMANDETY_UTILISABLE_SAISIE", "EstActif"),
    ])
    {
        EstListe = true, HorsListe = new([new("COMMANDE", "CMMDE_TYPE", "CMMDE_TYPE <> ''")])
        {
            // Une requisition les ecrit (EcritureDocumentsRequi.cs, GuichetCommandesWeb.cs) et la liste de RIG v2 ne les a pas : un greffe qui n'en a jamais commande un l'a quand meme.
            Connus = [.. new[] { ("CNRAC", "Certificat de non-inscription au RSAC"), ("DJCOPIE", "Copie d'une décision"), ("DJEXPE", "Expédition d'une décision"), ("JF", "Acte ou jugement de propriété d'un bateau"),
                ("NP", "Nantissement de parts de société"), ("Q", "Hypothèque maritime"), ("SF", "Saisie d'un bateau"), ("SM", "Saisie d'un navire"), ("SP", "Saisie pénale d'un fonds de commerce"), ("U", "Insalubrité"), ("W", "Warrant") }
                .Select(c => new CodeConnu(c.Item1, c.Item2, "RIG v2 et la V3 l'ecrivent sur une commande, sa liste ne l'a pas"))],
        },
        Ecartees = EcartsDeListe.Ecarter("R_COMMANDETY_", (EcartsDeListe.AncienCode, "SYNONYME"), ("le registre du document (RCS, privileges, judiciaire) : son code le dit, aucun ecran ne le lit", "DOMAINE")),
    };

    private static readonly Registre.Table Commande = new("COMMANDE", "Commande", "CMMDE_ID_CMMDE",
    [
        ("CMMDE_ID_CMMDE", "Id"), ("CMMDE_ID_DMND", "IdDemande"), ("CMMDE_TYPE", "TypeCommande"), ("CMMDE_QTE", "Quantite"), ("CMMDE_DATE", "CommandeeLe"), ("CMMDE_ID_DSRCS", "IdDossier"),
        ("CMMDE_GUICHET", "EstAuGuichet"), ("CMMDE_PROVENANCE", "Provenance"),
    ])
    {
        Liens = ["IdDemande", "TypeCommande", "IdDossier"], Visees = new() { ["IdDossier"] = LienImport.SelonLaLigne },
        Jointure = "LEFT JOIN (SELECT dem.DMND_ID_DMND AS Id FROM dbo.DEMANDE AS dem) AS sademande ON sademande.Id = CMMDE_ID_DMND " +
            "LEFT JOIN (SELECT dos.DSSRC_ID_DSRCS AS Id FROM dbo.DOSSIER_RCS AS dos) AS sondossier ON sondossier.Id = CMMDE_ID_DSRCS " +
            "LEFT JOIN (SELECT nin.NINSC_ID_NINSC AS Id FROM dbo.NON_INSCRIT AS nin) AS sonnoninscrit ON sonnoninscrit.Id = CMMDE_ID_NINSC",
        Conversions = new()
        {
            ["CMMDE_ID_DMND"] = new("la demande, si RIG v2 l'a encore", "sademande.Id") { Vides = "sademande.Id IS NULL" },
            ["CMMDE_ID_DSRCS"] = Conversion.LUnOuLAutre(("DOSSIER_RCS", "sondossier.Id"), ("NON_INSCRIT", "sonnoninscrit.Id")) with { Vides = "sondossier.Id IS NULL AND sonnoninscrit.Id IS NULL" },
            ["CMMDE_TYPE"] = Conversion.VideEnNull, ["CMMDE_PROVENANCE"] = Conversion.VideEnNull, ["CMMDE_GUICHET"] = new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)"),
        },
        Ecartees = [new("CMMDE_ID_NINSC", "le non-inscrit est le dossier de la commande (IdDossier)", ColonneEcartee.Toutes)],
        Rendues = new()
        {
            ["CMMDE_ID_DSRCS"] = "(SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier AND dos.Genre = N'Rcs')",
            ["CMMDE_ID_NINSC"] = "(SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier)",
        },
    };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Registre.Table[] Tables = [Type, TypeCommande, Commande];
}

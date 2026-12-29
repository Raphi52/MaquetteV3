namespace RigV3.Serveur.Import;

/// <summary>
/// LES RECLAMATIONS D'UNE DEMANDE, LEURS MOTIFS ET LEURS SUITES (lot 29 du plan-ed72ac5b, 29/12/2026). Base/migrations/RCS-016_reclamations.sql ; explique : docs/reconstruction/modele-v3/guichet.md.
/// La liste des motifs (CODE_MOTIF -> ref.Motif) est aux referentiels (<see cref="Referentiels"/>).
///
/// Mesure sur RIG_DEV entier le 29/12/2026 (lecture seule) : 273 605 reclamations, toutes avec leur demande, 7 d'un type que la liste n'a pas (« zRETz ») ; 386 014 motifs, aucun hors liste, 14 878
/// avec un montant manquant ; 272 374 suites, 3 sans date de traitement. Le traitement attendu, la date attendue, la date de reponse et le numero d'arrivee sont vides partout.
/// </summary>
public sealed class ReglesReclamations : IReglesImport
{
    public string Domaine => Registre.Schema;

    public IEnumerable<TableImport> Tables => Reclamations.Tables.Select(t => t.Regle());
}

/// <summary>Les cartes des reclamations : l'import, et le SQL de RIG v2 range en donnee, qui y retrouve leurs noms.</summary>
public static class Reclamations
{
    private static readonly Registre.Table Type = new("TYPE_EVENEMENT", "TypeReclamation", "R_TYPEEVENEM_VALEUR",
    [
        ("R_TYPEEVENEM_VALEUR", "Code"), ("R_TYPEEVENEM_LIBELLE_ECRAN", "Libelle"), ("R_TYPEEVENEM_ABREGE_EDIT", "LibelleAbrege"), ("R_TYPEEVENEM_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_TYPEEVENEM_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPEEVENEM_UTILISABLE_SAISIE", "EstActif"),
    ])
    {
        EstListe = true, HorsListe = new([new("EVENEMENT_ATTENDU", "EVNAT_TYPE_EVENEMENT")]),
        Ecartees = EcartsDeListe.Ecarter("R_TYPEEVENEM_",
            (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP ORIENTATION"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
    };

    private static readonly Registre.Table Reclamation = new("EVENEMENT_ATTENDU", "Reclamation", "EVNAT_ID_EVNAT",
    [
        ("EVNAT_ID_EVNAT", "Id"), ("EVNAT_ID_DMND", "IdDemande"), ("EVNAT_TYPE_EVENEMENT", "TypeReclamation"), ("EVNAT_ETAT", "EstSurvenue"), ("EVNAT_DATE_TRANSMIS", "TransmiseLe"),
        ("EVNAT_DOSSIER_ATTENDU", "DossierAttendu"), ("EVNAT_DEMANDE_ATTENDUE", "DemandeAttendue"), ("EVNAT_FRAIS_RECLAMATION", "FraisReclamation"), ("EVNAT_FRAIS_REFUS", "FraisRefus"),
    ])
    {
        Liens = ["IdDemande", "TypeReclamation"], Sommes = ["FraisReclamation", "FraisRefus"],
        Conversions = new() { ["EVNAT_DOSSIER_ATTENDU"] = Conversion.VideEnNull, ["EVNAT_DEMANDE_ATTENDUE"] = Conversion.VideEnNull },
    };

    private static readonly Registre.Table Motif = new("MOTIF_EVENEMENT", "ReclamationMotif", "MTFEV_ID_MTFEV",
    [
        ("MTFEV_ID_MTFEV", "Id"), ("MTFEV_ID_EVNAT", "IdReclamation"), ("MTFEV_NUM_ORDRE", "Ordre"), ("MTFEV_CODE_MOTIF", "Motif"), ("MTFEV_TEXTE_MOTIF", "Texte"), ("MTFEV_ETAT_SURVENU", "EstLeve"),
        ("MTFEV_MONTANT_MANQUANT", "MontantManquant"),
    ])
    {
        Liens = ["IdReclamation", "Motif"], Sommes = ["MontantManquant"],
    };

    private static readonly Registre.Table Suite = new("EVENEMENT_ATTENDU_DETAIL", "ReclamationSuite", "EVATDT_ID_EVATDT",
    [
        ("EVATDT_ID_EVATDT", "Id"), ("EVATDT_ID_EVNAT", "IdReclamation"), ("EVATDT_DATE_TRAITEMENT", "TraiteeLe"), ("EVATDT_ETAT_DEMANDE", "EtatDemande"), ("EVATDT_DATE_RECEPTION", "RecueLe"),
        ("EVATDT_FRAIS_RECLAMATION", "FraisReclamation"),
    ])
    {
        Liens = ["IdReclamation"], Sommes = ["FraisReclamation"], Conversions = new() { ["EVATDT_ETAT_DEMANDE"] = Conversion.VideEnNull },
    };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Registre.Table[] Tables = [Type, Reclamation, Motif, Suite];
}

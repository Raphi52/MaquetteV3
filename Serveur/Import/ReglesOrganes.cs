namespace RigV3.Serveur.Import;

/// <summary>
/// CEUX QUI ENTOURENT UNE PROCEDURE COLLECTIVE OU UNE PREVENTION (lot 30 du plan-ed72ac5b, 30/12/2026). Base/migrations/PCOL-004 et suivantes ; modele-cible.md § 4.7 ; mesures et decisions :
/// docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure ». Ces cartes sont importees avec celles des procedures (<see cref="Procedures.Tables"/>).
/// </summary>
public static class Organes
{
    private static readonly Audiences.Table FonctionOrgane = new("FONCTION_PC", "FonctionOrgane", "R_FONCTIONPC_VALEUR",
    [
        ("R_FONCTIONPC_VALEUR", "Code"), ("R_FONCTIONPC_LIBELLE_ECRAN", "Libelle"), ("R_FONCTIONPC_ABREGE_EDIT", "LibelleAbrege"), ("R_FONCTIONPC_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_FONCTIONPC_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_FONCTIONPC_UTILISABLE_SAISIE", "EstActif"), ("R_FONCTIONPC_EST_ORGANE_PC", "EstOrgane"), ("R_FONCTIONPC_TYPE_FONCTION", "TypeFonction"),
        ("R_FONCTIONPC_TYPE_COFFRE_EXPERIAN", "TypeCoffre")
    ])
    {
        EstListe = true,
        HorsListe = new([new("ETRE_JUGE_COMM", "ETJCM_FONCTION_PC", "ETJCM_FONCTION_PC <> ''"), new("GERER_PC", "GRRPC_FONCTION_PC", "GRRPC_FONCTION_PC <> ''"), new("INTERVENANT_PC", "INTRP_FONCTION_PC", "INTRP_FONCTION_PC <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_FONCTIONPC_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("la frequence des anciens envois a l'expert, vide partout dans RIG_DEV", "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP")),
    };

    private static readonly Audiences.Table TypeMission = new("CODE_MISSION", "TypeMission", "R_CODEMISSIO_VALEUR",
    [
        ("R_CODEMISSIO_VALEUR", "Code"), ("R_CODEMISSIO_LIBELLE_ECRAN", "Libelle"), ("R_CODEMISSIO_ABREGE_EDIT", "LibelleAbrege"), ("R_CODEMISSIO_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_CODEMISSIO_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEMISSIO_UTILISABLE_SAISIE", "EstActif")
    ])
    {
        EstListe = true,
        HorsListe = new([new("GERER_PC", "GRRPC_CODE_MISSION", "GRRPC_CODE_MISSION <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_CODEMISSIO_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
    };

    public static readonly Audiences.Table[] Tables = [FonctionOrgane, TypeMission];
}

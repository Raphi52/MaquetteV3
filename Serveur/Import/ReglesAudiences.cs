namespace RigV3.Serveur.Import;

/// <summary>
/// LES AUDIENCES ET LEURS ROLES AU MODELE CIBLE (lot 6 du plan-ed72ac5b ; refondu au lot 16, 22/12/2026) : premier sous-domaine de « procedures collectives et
/// audiences ». Base/migrations/PCOL-002_modele-cible.sql ; modele-cible.md § 4.9 ; mesures et decisions : docs/reconstruction/modele-v3/audiences.md.
///
/// L'audience et l'appel gardent l'identifiant de la V2 (Id automatique, compteur recale) : des tables encore en v2 les visent par lui
/// (DECISION_JUDICIAIRE.DCJDC_ID_APPAF_PRONONCER). L'audience designe son type, sa chambre, sa section et son cabinet par leur code, son greffier par
/// son identifiant, tous par une cle etrangere. AUDIENCE_CABINET_SUPPRIMEE va dans soc.LigneSupprimee (ReglesLignesSupprimees.cs) ; ETAT_AUDIENCE, ETAT_CABINET
/// et ETAT_PREPARATION n'ont pas de carte : trois listes fermees, bornees par un CHECK.
/// </summary>
public sealed class ReglesAudiences : IReglesImport
{
    public string Domaine => Audiences.Schema;

    public IEnumerable<TableImport> Tables => Audiences.Tables.Select(t => t.Regle());
}

/// <summary>Les tables des audiences et de leurs roles : leur origine V2 et leurs colonnes (V2 -> V3).</summary>
public static class Audiences
{
    public const string Schema = "pcol";

    /// <summary>Une table des audiences (sa carte : <see cref="CarteTable"/>).</summary>
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => Audiences.Schema;
    }

    public static readonly Table[] Tables =
    [
        new("TYPE_AUD_CAB", "TypeAudience", "R_TYPEAUDCAB_VALEUR",
        [
            ("R_TYPEAUDCAB_VALEUR", "Code"), ("R_TYPEAUDCAB_LIBELLE_ECRAN", "Libelle"), ("R_TYPEAUDCAB_ABREGE_EDIT", "LibelleAbrege"),
            ("R_TYPEAUDCAB_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_TYPEAUDCAB_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_TYPEAUDCAB_UTILISABLE_SAISIE", "EstActif"), ("R_TYPEAUDCAB_PARAMETRAGE_CHAMBRE", "AParametrageChambre"),
            ("R_TYPEAUDCAB_PARAMETRAGE_CABINET", "AParametrageCabinet"), ("R_TYPEAUDCAB_AUDIENCE", "EstAudience"), ("R_TYPEAUDCAB_PUBLIQUE", "EstPublique")
        ])
        {
            EstListe = true,
            HorsListe = new([new("AUDIENCE_CABINET", "AUDNC_TYPE_AUD_CAB"), new("CODE_PLUMITIF", "R_CODEPLUMIT_TYPE_AUD_CAB", "R_CODEPLUMIT_TYPE_AUD_CAB <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEAUDCAB_",
                (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
                (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.HoraireType,
                    """
                    CHAQUE_SEMAINE SEMAINE_PAIRE SEMAINE_IMPAIRE PREMIER_DUMOIS DEUXIEME_DUMOIS TROISIEME_DUMOIS QUATRIEME_DUMOIS
                    CINQUIEME_DUMOIS CALCUL_NUM_APPEL CALCUL_H_APPEL
                    """)),
        },
        new("CHAMBRE", "Chambre", "R_CHAMBRE_VALEUR",
        [
            ("R_CHAMBRE_VALEUR", "Code"), ("R_CHAMBRE_LIBELLE_ECRAN", "Libelle"), ("R_CHAMBRE_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CHAMBRE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CHAMBRE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CHAMBRE_UTILISABLE_SAISIE", "EstActif"),
            ("R_CHAMBRE_PARAMETRAGE_SECTION", "AParametrageSection"), ("R_CHAMBRE_AVEC_COMPO", "AComposition"),
            ("R_CHAMBRE_CALCUL_NUM_APPEL", "ACalculNumeroAppel"), ("R_CHAMBRE_PREAUD_INS_ASC", "APreaudienceOrdreCroissant"), ("R_CHAMBRE_CNG_RUBRIQUE", "RubriqueCng"), ("R_CHAMBRE_SALLE_AUDIENCE", "SalleAudience"),
            ("R_CHAMBRE_AUDIENCE_PLACEMENT", "EstDePlacement"), ("R_CHAMBRE_AUDIENCE_DIFFUSABLE", "EstDiffusable")
        ])
        {
            EstListe = true,
            HorsListe = new([new("AUDIENCE_CABINET", "AUDNC_CHAMBRE"), new("LISTE_CODE_ETAPE_CALENDRIER", "LCETPCAL_CHAMBRE", "LCETPCAL_CHAMBRE <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_CHAMBRE_",
                (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
                (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.HoraireType,
                    """
                    JOUR_DEFAUT HEURE_DEFAUT CHAQUE_SEMAINE SEMAINE_PAIRE SEMAINE_IMPAIRE PREMIER_DUMOIS DEUXIEME_DUMOIS TROISIEME_DUMOIS
                    QUATRIEME_DUMOIS CINQUIEME_DUMOIS CALCUL_H_APPEL ORDRE_PAR_TYPE
                    """),
                ("numerisation du plumitif, qu'aucun ecran de la V3 ne lit", "NUMERISATION_PLUMITIF")),
        },
        new("SECTION", "Section", "R_SECTION_VALEUR",
        [
            ("R_SECTION_VALEUR", "Code"), ("R_SECTION_LIBELLE_ECRAN", "Libelle"), ("R_SECTION_ABREGE_EDIT", "LibelleAbrege"),
            ("R_SECTION_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_SECTION_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_SECTION_UTILISABLE_SAISIE", "EstActif"),
            ("R_SECTION_CALCUL_NUM_APPEL", "ACalculNumeroAppel"), ("R_SECTION_PREAUD_INS_ASC", "APreaudienceOrdreCroissant"), ("R_SECTION_CNG_RUBRIQUE", "RubriqueCng"), ("R_SECTION_SALLE_AUDIENCE", "SalleAudience"),
            ("R_SECTION_AUDIENCE_PLACEMENT", "EstDePlacement"), ("R_SECTION_AUDIENCE_DIFFUSABLE", "EstDiffusable")
        ])
        {
            EstListe = true,
            HorsListe = new([new("AUDIENCE_CABINET", "AUDNC_SECTION"), new("LISTE_CODE_ETAPE_CALENDRIER", "LCETPCAL_SECTION", "LCETPCAL_SECTION <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_SECTION_",
                (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
                (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.HoraireType,
                    """
                    JOUR_DEFAUT HEURE_DEFAUT CHAQUE_SEMAINE SEMAINE_PAIRE SEMAINE_IMPAIRE PREMIER_DUMOIS DEUXIEME_DUMOIS TROISIEME_DUMOIS
                    QUATRIEME_DUMOIS CINQUIEME_DUMOIS CALCUL_H_APPEL ORDRE_PAR_TYPE
                    """),
                ("numerisation du plumitif, qu'aucun ecran de la V3 ne lit", "NUMERISATION_PLUMITIF")),
        },
        new("CODE_CABINET", "Cabinet", "R_CODECABINE_VALEUR",
        [
            ("R_CODECABINE_VALEUR", "Code"), ("R_CODECABINE_LIBELLE_ECRAN", "Libelle"), ("R_CODECABINE_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CODECABINE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODECABINE_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_CODECABINE_UTILISABLE_SAISIE", "EstActif"), ("R_CODECABINE_CALCUL_NUM_APPEL", "ACalculNumeroAppel"),
            ("R_CODECABINE_PREAUD_INS_ASC", "APreaudienceOrdreCroissant"), ("R_CODECABINE_CNG_RUBRIQUE", "RubriqueCng")
        ])
        {
            EstListe = true,
            HorsListe = new([new("AUDIENCE_CABINET", "AUDNC_CODE_CABINET")]),
            Ecartees = EcartsDeListe.Ecarter("R_CODECABINE_",
                (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
                (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.HoraireType,
                    """
                    JOUR_DEFAUT HEURE_DEFAUT CHAQUE_SEMAINE SEMAINE_PAIRE SEMAINE_IMPAIRE PREMIER_DUMOIS DEUXIEME_DUMOIS TROISIEME_DUMOIS
                    QUATRIEME_DUMOIS CINQUIEME_DUMOIS CALCUL_H_APPEL ORDRE_PAR_TYPE
                    """),
                ("numerisation du plumitif, qu'aucun ecran de la V3 ne lit", "NUMERISATION_PLUMITIF")),
        },
        new("AUDIENCE_CABINET", "Audience", "AUDNC_ID_ADNC",
        [
            ("AUDNC_ID_ADNC", "Id"), ("AUDNC_AUDIENCE", "EstAudience"), ("AUDNC_TYPE_AUD_CAB", "TypeAudience"),
            ("AUDNC_TYPE_CLASSEMENT_ADMIS", "TypesClassementAdmis"), ("AUDNC_DATE", "DateAudience"), ("AUDNC_HEURE", "Heure"),
            ("AUDNC_NOMBRE_APPELS", "NombreAppels"), ("AUDNC_NUM_APPEL_ATTRIB", "ANumerosAppelAttribues"), ("AUDNC_PUBLIQUE", "EstPublique"),
            ("AUDNC_CHAMBRE", "Chambre"), ("AUDNC_SECTION", "Section"), ("AUDNC_ETAT_AUDIENCE", "EtatAudience"), ("AUDNC_DEBUT_REEL", "DebutReel"),
            ("AUDNC_ID_JUG", "IdJuge"), ("AUDNC_ID_GRASS", "IdGreffierAssermente"), ("AUDNC_CODE_CABINET", "Cabinet"), ("AUDNC_ETAT_CABINET", "EtatCabinet"),
            ("AUDNC_TOP_DIFFUSION", "EstDiffusee"), ("AUDNC_NON_DISPONIBLE_WEB", "EstNonDisponibleWeb"),
            ("AUDNC_DATE_DIFFUSION", "DiffuseeLe") // l'interconnexion des juridictions (InterJuridictionsExtractions.cs)
        ])
        {
            Liens = ["TypeAudience", "Chambre", "Section", "Cabinet", "IdGreffierAssermente", "IdJuge"], Visees = new() { ["IdJuge"] = "JUGE" },
        },
        new("APPEL_AFFAIRE", "AppelAffaire", "APPAF_ID_APPAF",
        [
            ("APPAF_ID_APPAF", "Id"), ("APPAF_ID_INSTN", "IdInstance"), ("APPAF_NUM_ORDRE", "NumeroOrdre"), ("APPAF_ID_ADNC", "IdAudience"),
            ("APPAF_ID_CMAUD", "IdComposition"), ("APPAF_TYPE_CLASSEMENT", "TypeClassement"), ("APPAF_NUM_APPEL", "NumeroAppel"),
            ("APPAF_HEURE_APPEL", "HeureAppel"), ("APPAF_ETAT_PREPARATION", "EtatPreparation"), ("APPAF_ETAT_RETOUR", "EtatRetour"),
            ("APPAF_CODE_PLUMITIF", "CodePlumitif"), ("APPAF_NOTE_AUDIENCE", "NoteAudience"), ("APPAF_ID_MSINS", "IdMesure")
        ])
        {
            Liens = ["IdAudience", "IdInstance", "IdComposition", "TypeClassement", "CodePlumitif", "IdMesure"],
            Ecartees = EcartsDeListe.Ecarter("APPAF_",
                ("texte libre du plumitif : 4 appels sur 436 081 dans RIG_DEV, aucun ecran ne le lit", "TEXTE_PLUMITIF")),
        },
    ];
}

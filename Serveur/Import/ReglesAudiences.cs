namespace RigV3.Serveur.Import;

/// <summary>
/// LES AUDIENCES ET LEURS ROLES AU MODELE NEUF (lot 6 du plan-ed72ac5b, 21/12/2026 : premier sous-domaine du domaine « procedures
/// collectives et audiences » de docs/reconstruction/modele-v3/inventaire.md). Les 7 tables V2 des audiences et cabinets, des affaires
/// appelees a l'audience (le role), des audiences supprimees et de leurs listes (types, chambres, cabinets, sections) ont leur table neuve
/// dans le schema pcol (Base/migrations/PCOL-001_audiences.sql) ; cette classe dit au moteur de l'import (MoteurImport.cs) d'ou chacune
/// vient, avec la methode du pilote (docs/reconstruction/modele-v3/pilote.md § 5) et les decisions du lot 5 (dossiers-rcs.md § 2).
///
/// Les tables a identifiant gardent l'identifiant V2 comme cle (colonne V2 -> Id, et la meme sous IdV2) : des tables encore en v2 les
/// visent par lui (DECISION_JUDICIAIRE.DCJDC_ID_APPAF_PRONONCER). Les listes ont leur code unique, comme ref. Le controle compte les lignes
/// de chaque table V2, relit chaque lien (l'appel -> son audience ; l'audience -> son greffier, dans ref) et le JOUR de chaque audience
/// (<see cref="CarteTable.Jours"/>). Aucun montant (decimal(19,4)) ni numero legal dans ce sous-domaine.
/// Ce qui a ete decide et mesure : docs/reconstruction/modele-v3/audiences.md.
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
            ("R_TYPEAUDCAB_VALEUR", "Code"), ("R_TYPEAUDCAB_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPEAUDCAB_SYNONYME", "Synonyme"),
            ("R_TYPEAUDCAB_ISO", "CodeIso"), ("R_TYPEAUDCAB_SYNO_AMITEL", "SynonymeAmitel"), ("R_TYPEAUDCAB_SYNO_AGORA", "SynonymeAgora"),
            ("R_TYPEAUDCAB_SYNO_GAGI", "SynonymeGagi"), ("R_TYPEAUDCAB_SYNO_PARIS", "SynonymeParis"),
            ("R_TYPEAUDCAB_AIDE_LIGNE", "AideEnLigne"), ("R_TYPEAUDCAB_CONSIGNES", "Consignes"),
            ("R_TYPEAUDCAB_TEXTES_LEGAUX", "TextesLegaux"), ("R_TYPEAUDCAB_ABREGE_EDIT", "EditionAbregee"),
            ("R_TYPEAUDCAB_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_TYPEAUDCAB_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_TYPEAUDCAB_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_TYPEAUDCAB_GENRE", "EstMasculin"),
            ("R_TYPEAUDCAB_NOMBRE", "EstSingulier"), ("R_TYPEAUDCAB_DATE_CREATION", "CreeLe"), ("R_TYPEAUDCAB_AUTEUR_CREATION", "CreePar"),
            ("R_TYPEAUDCAB_DATE_MODIF", "ModifieLe"), ("R_TYPEAUDCAB_AUTEUR_MODIF", "ModifiePar"),
            ("R_TYPEAUDCAB_DATE_DESACTIVATION", "DesactiveLe"), ("R_TYPEAUDCAB_ETAT", "Etat"),
            ("R_TYPEAUDCAB_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_TYPEAUDCAB_PARAMETRAGE_CHAMBRE", "AParametrageChambre"),
            ("R_TYPEAUDCAB_PARAMETRAGE_CABINET", "AParametrageCabinet"), ("R_TYPEAUDCAB_AUDIENCE", "EstAudience"),
            ("R_TYPEAUDCAB_PUBLIQUE", "EstPublique"), ("R_TYPEAUDCAB_JOUR_DEFAUT", "JourParDefaut"),
            ("R_TYPEAUDCAB_HEURE_DEFAUT", "HeureParDefaut"), ("R_TYPEAUDCAB_CHAQUE_SEMAINE", "EstChaqueSemaine"),
            ("R_TYPEAUDCAB_SEMAINE_PAIRE", "EstSemainePaire"), ("R_TYPEAUDCAB_SEMAINE_IMPAIRE", "EstSemaineImpaire"),
            ("R_TYPEAUDCAB_PREMIER_DUMOIS", "EstPremierDuMois"), ("R_TYPEAUDCAB_DEUXIEME_DUMOIS", "EstDeuxiemeDuMois"),
            ("R_TYPEAUDCAB_TROISIEME_DUMOIS", "EstTroisiemeDuMois"), ("R_TYPEAUDCAB_QUATRIEME_DUMOIS", "EstQuatriemeDuMois"),
            ("R_TYPEAUDCAB_CINQUIEME_DUMOIS", "EstCinquiemeDuMois"), ("R_TYPEAUDCAB_CALCUL_NUM_APPEL", "ACalculNumeroAppel"),
            ("R_TYPEAUDCAB_CALCUL_H_APPEL", "ACalculHeureAppel"), ("R_TYPEAUDCAB_TOTAL_MAXI", "TotalMaximum"),
            ("R_TYPEAUDCAB_TOTAL_RELATIF", "TotalRelatif"), ("R_TYPEAUDCAB_POUR_MINUTES_TOTAL", "PourMinutesTotal"),
            ("R_TYPEAUDCAB_ORDRE_PAR_TYPE", "OrdreParType"), ("R_TYPEAUDCAB_MAXIMUM_TYPE", "MaximumParType"),
            ("R_TYPEAUDCAB_HEURE_DEBUT_TYPE", "HeureDebutParType"), ("R_TYPEAUDCAB_RELATIF_TYPE", "RelatifParType"),
            ("R_TYPEAUDCAB_POUR_MINUTES_TYPE", "PourMinutesParType"), ("R_TYPEAUDCAB_TOP_EXPERIAN", "ATopExperian"),
            ("R_TYPEAUDCAB_DATE_EXPERIAN", "DateExperian"), ("R_TYPEAUDCAB_SYNO_DEDAL", "CodeDedal")
        ]),
        new("CHAMBRE", "Chambre", "R_CHAMBRE_VALEUR",
        [
            ("R_CHAMBRE_VALEUR", "Code"), ("R_CHAMBRE_LIBELLE_ECRAN", "LibelleEcran"), ("R_CHAMBRE_SYNONYME", "Synonyme"),
            ("R_CHAMBRE_ISO", "CodeIso"), ("R_CHAMBRE_SYNO_AMITEL", "SynonymeAmitel"), ("R_CHAMBRE_SYNO_AGORA", "SynonymeAgora"),
            ("R_CHAMBRE_SYNO_GAGI", "SynonymeGagi"), ("R_CHAMBRE_SYNO_PARIS", "SynonymeParis"), ("R_CHAMBRE_AIDE_LIGNE", "AideEnLigne"),
            ("R_CHAMBRE_CONSIGNES", "Consignes"), ("R_CHAMBRE_TEXTES_LEGAUX", "TextesLegaux"), ("R_CHAMBRE_ABREGE_EDIT", "EditionAbregee"),
            ("R_CHAMBRE_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_CHAMBRE_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_CHAMBRE_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_CHAMBRE_GENRE", "EstMasculin"), ("R_CHAMBRE_NOMBRE", "EstSingulier"),
            ("R_CHAMBRE_DATE_CREATION", "CreeLe"), ("R_CHAMBRE_AUTEUR_CREATION", "CreePar"), ("R_CHAMBRE_DATE_MODIF", "ModifieLe"),
            ("R_CHAMBRE_AUTEUR_MODIF", "ModifiePar"), ("R_CHAMBRE_DATE_DESACTIVATION", "DesactiveLe"), ("R_CHAMBRE_ETAT", "Etat"),
            ("R_CHAMBRE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_CHAMBRE_PARAMETRAGE_SECTION", "AParametrageSection"),
            ("R_CHAMBRE_JOUR_DEFAUT", "JourParDefaut"), ("R_CHAMBRE_HEURE_DEFAUT", "HeureParDefaut"),
            ("R_CHAMBRE_CHAQUE_SEMAINE", "EstChaqueSemaine"), ("R_CHAMBRE_SEMAINE_PAIRE", "EstSemainePaire"),
            ("R_CHAMBRE_SEMAINE_IMPAIRE", "EstSemaineImpaire"), ("R_CHAMBRE_PREMIER_DUMOIS", "EstPremierDuMois"),
            ("R_CHAMBRE_DEUXIEME_DUMOIS", "EstDeuxiemeDuMois"), ("R_CHAMBRE_TROISIEME_DUMOIS", "EstTroisiemeDuMois"),
            ("R_CHAMBRE_QUATRIEME_DUMOIS", "EstQuatriemeDuMois"), ("R_CHAMBRE_CINQUIEME_DUMOIS", "EstCinquiemeDuMois"),
            ("R_CHAMBRE_CALCUL_NUM_APPEL", "ACalculNumeroAppel"), ("R_CHAMBRE_CALCUL_H_APPEL", "ACalculHeureAppel"),
            ("R_CHAMBRE_TOTAL_MAXI", "TotalMaximum"), ("R_CHAMBRE_TOTAL_RELATIF", "TotalRelatif"),
            ("R_CHAMBRE_POUR_MINUTES_TOTAL", "PourMinutesTotal"), ("R_CHAMBRE_ORDRE_PAR_TYPE", "OrdreParType"),
            ("R_CHAMBRE_MAXIMUM_TYPE", "MaximumParType"), ("R_CHAMBRE_HEURE_DEBUT_TYPE", "HeureDebutParType"),
            ("R_CHAMBRE_RELATIF_TYPE", "RelatifParType"), ("R_CHAMBRE_POUR_MINUTES_TYPE", "PourMinutesParType"),
            ("R_CHAMBRE_QUALIF_AUDIENCE", "QualificationAudience"), ("R_CHAMBRE_AVEC_COMPO", "AComposition"),
            ("R_CHAMBRE_PREAUD_INS_ASC", "APreaudienceOrdreCroissant"), ("R_CHAMBRE_AUDIENCE_PLACEMENT", "EstAudiencePlacement"),
            ("R_CHAMBRE_AUDIENCE_DIFFUSABLE", "EstAudienceDiffusable"), ("R_CHAMBRE_SALLE_AUDIENCE", "SalleAudience"),
            ("R_CHAMBRE_DEST_COFFRE_FORT", "DestinataireCoffreFort"), ("R_CHAMBRE_CNG_RUBRIQUE", "RubriqueCng"),
            ("R_CHAMBRE_INFOGREFFE_J22", "CodeInfogreffeJ22"), ("R_CHAMBRE_TOP_EXPERIAN", "ATopExperian"),
            ("R_CHAMBRE_DATE_EXPERIAN", "DateExperian"), ("R_CHAMBRE_LIBELLE_WEB", "LibelleWeb"),
            ("R_CHAMBRE_INFOGREFFE_J32", "CodeInfogreffeJ32"), ("R_CHAMBRE_SYNO_DEDAL", "CodeDedal"),
            ("R_CHAMBRE_NUMERISATION_PLUMITIF", "ANumerisationPlumitif")
        ]),
        new("CODE_CABINET", "Cabinet", "R_CODECABINE_VALEUR",
        [
            ("R_CODECABINE_VALEUR", "Code"), ("R_CODECABINE_LIBELLE_ECRAN", "LibelleEcran"), ("R_CODECABINE_SYNONYME", "Synonyme"),
            ("R_CODECABINE_ISO", "CodeIso"), ("R_CODECABINE_SYNO_AMITEL", "SynonymeAmitel"), ("R_CODECABINE_SYNO_AGORA", "SynonymeAgora"),
            ("R_CODECABINE_SYNO_GAGI", "SynonymeGagi"), ("R_CODECABINE_SYNO_PARIS", "SynonymeParis"),
            ("R_CODECABINE_AIDE_LIGNE", "AideEnLigne"), ("R_CODECABINE_CONSIGNES", "Consignes"),
            ("R_CODECABINE_TEXTES_LEGAUX", "TextesLegaux"), ("R_CODECABINE_ABREGE_EDIT", "EditionAbregee"),
            ("R_CODECABINE_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_CODECABINE_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_CODECABINE_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_CODECABINE_GENRE", "EstMasculin"),
            ("R_CODECABINE_NOMBRE", "EstSingulier"), ("R_CODECABINE_DATE_CREATION", "CreeLe"), ("R_CODECABINE_AUTEUR_CREATION", "CreePar"),
            ("R_CODECABINE_DATE_MODIF", "ModifieLe"), ("R_CODECABINE_AUTEUR_MODIF", "ModifiePar"),
            ("R_CODECABINE_DATE_DESACTIVATION", "DesactiveLe"), ("R_CODECABINE_ETAT", "Etat"),
            ("R_CODECABINE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_CODECABINE_JOUR_DEFAUT", "JourParDefaut"),
            ("R_CODECABINE_HEURE_DEFAUT", "HeureParDefaut"), ("R_CODECABINE_CHAQUE_SEMAINE", "EstChaqueSemaine"),
            ("R_CODECABINE_SEMAINE_PAIRE", "EstSemainePaire"), ("R_CODECABINE_SEMAINE_IMPAIRE", "EstSemaineImpaire"),
            ("R_CODECABINE_PREMIER_DUMOIS", "EstPremierDuMois"), ("R_CODECABINE_DEUXIEME_DUMOIS", "EstDeuxiemeDuMois"),
            ("R_CODECABINE_TROISIEME_DUMOIS", "EstTroisiemeDuMois"), ("R_CODECABINE_QUATRIEME_DUMOIS", "EstQuatriemeDuMois"),
            ("R_CODECABINE_CINQUIEME_DUMOIS", "EstCinquiemeDuMois"), ("R_CODECABINE_CALCUL_NUM_APPEL", "ACalculNumeroAppel"),
            ("R_CODECABINE_CALCUL_H_APPEL", "ACalculHeureAppel"), ("R_CODECABINE_TOTAL_MAXI", "TotalMaximum"),
            ("R_CODECABINE_TOTAL_RELATIF", "TotalRelatif"), ("R_CODECABINE_POUR_MINUTES_TOTAL", "PourMinutesTotal"),
            ("R_CODECABINE_ORDRE_PAR_TYPE", "OrdreParType"), ("R_CODECABINE_MAXIMUM_TYPE", "MaximumParType"),
            ("R_CODECABINE_HEURE_DEBUT_TYPE", "HeureDebutParType"), ("R_CODECABINE_RELATIF_TYPE", "RelatifParType"),
            ("R_CODECABINE_POUR_MINUTES_TYPE", "PourMinutesParType"), ("R_CODECABINE_PREAUD_INS_ASC", "APreaudienceOrdreCroissant"),
            ("R_CODECABINE_DEST_COFFRE_FORT", "DestinataireCoffreFort"), ("R_CODECABINE_CNG_RUBRIQUE", "RubriqueCng"),
            ("R_CODECABINE_INFOGREFFE_J22", "CodeInfogreffeJ22"), ("R_CODECABINE_TOP_EXPERIAN", "ATopExperian"),
            ("R_CODECABINE_DATE_EXPERIAN", "DateExperian"), ("R_CODECABINE_LIBELLE_WEB", "LibelleWeb"),
            ("R_CODECABINE_SYNO_DEDAL", "CodeDedal"), ("R_CODECABINE_NUMERISATION_PLUMITIF", "ANumerisationPlumitif")
        ]),
        new("SECTION", "Section", "R_SECTION_VALEUR",
        [
            ("R_SECTION_VALEUR", "Code"), ("R_SECTION_LIBELLE_ECRAN", "LibelleEcran"), ("R_SECTION_SYNONYME", "Synonyme"),
            ("R_SECTION_ISO", "CodeIso"), ("R_SECTION_SYNO_AMITEL", "SynonymeAmitel"), ("R_SECTION_SYNO_AGORA", "SynonymeAgora"),
            ("R_SECTION_SYNO_GAGI", "SynonymeGagi"), ("R_SECTION_SYNO_PARIS", "SynonymeParis"), ("R_SECTION_AIDE_LIGNE", "AideEnLigne"),
            ("R_SECTION_CONSIGNES", "Consignes"), ("R_SECTION_TEXTES_LEGAUX", "TextesLegaux"), ("R_SECTION_ABREGE_EDIT", "EditionAbregee"),
            ("R_SECTION_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_SECTION_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_SECTION_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_SECTION_GENRE", "EstMasculin"), ("R_SECTION_NOMBRE", "EstSingulier"),
            ("R_SECTION_DATE_CREATION", "CreeLe"), ("R_SECTION_AUTEUR_CREATION", "CreePar"), ("R_SECTION_DATE_MODIF", "ModifieLe"),
            ("R_SECTION_AUTEUR_MODIF", "ModifiePar"), ("R_SECTION_DATE_DESACTIVATION", "DesactiveLe"), ("R_SECTION_ETAT", "Etat"),
            ("R_SECTION_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_SECTION_JOUR_DEFAUT", "JourParDefaut"),
            ("R_SECTION_HEURE_DEFAUT", "HeureParDefaut"), ("R_SECTION_CHAQUE_SEMAINE", "EstChaqueSemaine"),
            ("R_SECTION_SEMAINE_PAIRE", "EstSemainePaire"), ("R_SECTION_SEMAINE_IMPAIRE", "EstSemaineImpaire"),
            ("R_SECTION_PREMIER_DUMOIS", "EstPremierDuMois"), ("R_SECTION_DEUXIEME_DUMOIS", "EstDeuxiemeDuMois"),
            ("R_SECTION_TROISIEME_DUMOIS", "EstTroisiemeDuMois"), ("R_SECTION_QUATRIEME_DUMOIS", "EstQuatriemeDuMois"),
            ("R_SECTION_CINQUIEME_DUMOIS", "EstCinquiemeDuMois"), ("R_SECTION_CALCUL_NUM_APPEL", "ACalculNumeroAppel"),
            ("R_SECTION_CALCUL_H_APPEL", "ACalculHeureAppel"), ("R_SECTION_TOTAL_MAXI", "TotalMaximum"),
            ("R_SECTION_TOTAL_RELATIF", "TotalRelatif"), ("R_SECTION_POUR_MINUTES_TOTAL", "PourMinutesTotal"),
            ("R_SECTION_ORDRE_PAR_TYPE", "OrdreParType"), ("R_SECTION_MAXIMUM_TYPE", "MaximumParType"),
            ("R_SECTION_HEURE_DEBUT_TYPE", "HeureDebutParType"), ("R_SECTION_RELATIF_TYPE", "RelatifParType"),
            ("R_SECTION_POUR_MINUTES_TYPE", "PourMinutesParType"), ("R_SECTION_PREAUD_INS_ASC", "APreaudienceOrdreCroissant"),
            ("R_SECTION_AUDIENCE_PLACEMENT", "EstAudiencePlacement"), ("R_SECTION_AUDIENCE_DIFFUSABLE", "EstAudienceDiffusable"),
            ("R_SECTION_SALLE_AUDIENCE", "SalleAudience"), ("R_SECTION_DEST_COFFRE_FORT", "DestinataireCoffreFort"),
            ("R_SECTION_CNG_RUBRIQUE", "RubriqueCng"), ("R_SECTION_INFOGREFFE_J22", "CodeInfogreffeJ22"),
            ("R_SECTION_TOP_EXPERIAN", "ATopExperian"), ("R_SECTION_DATE_EXPERIAN", "DateExperian"),
            ("R_SECTION_LIBELLE_WEB", "LibelleWeb"), ("R_SECTION_SYNO_DEDAL", "CodeDedal"),
            ("R_SECTION_NUMERISATION_PLUMITIF", "ANumerisationPlumitif")
        ]),
        new("AUDIENCE_CABINET", "Audience", "AUDNC_ID_ADNC",
        [
            ("AUDNC_ID_ADNC", "Id"), ("AUDNC_AUDIENCE", "EstAudience"), ("AUDNC_TYPE_AUD_CAB", "TypeAudience"),
            ("AUDNC_TYPE_CLASSEMENT_ADMIS", "TypesClassementAdmis"), ("AUDNC_DATE", "DateAudience"), ("AUDNC_HEURE", "Heure"),
            ("AUDNC_NOMBRE_APPELS", "NombreAppels"), ("AUDNC_NUM_APPEL_ATTRIB", "ANumerosAppelAttribues"),
            ("AUDNC_PUBLIQUE", "EstPublique"), ("AUDNC_CHAMBRE", "Chambre"), ("AUDNC_SECTION", "Section"),
            ("AUDNC_ETAT_AUDIENCE", "EtatAudience"), ("AUDNC_DEBUT_REEL", "DebutReel"), ("AUDNC_FIN_REELLE", "FinReelle"),
            ("AUDNC_ID_JUG", "IdJuge"), ("AUDNC_ID_PRQTR", "IdParquetier"), ("AUDNC_ID_GRASS", "IdGreffierAssermente"),
            ("AUDNC_CODE_CABINET", "Cabinet"), ("AUDNC_ETAT_CABINET", "EtatCabinet"), ("AUDNC_TOP_DIFFUSION", "EstDiffusee"),
            ("AUDNC_DATE_DIFFUSION", "DiffuseeLe"), ("AUDNC_NON_DISPONIBLE_WEB", "EstNonDisponibleWeb")
        ]) { Liens = ["IdGreffierAssermente"], Jours = ["DateAudience"] },
        new("AUDIENCE_CABINET_SUPPRIMEE", "AudienceSupprimee", "AUDNCS_ID_AUDNCS",
        [
            ("AUDNCS_ID_AUDNCS", "Id"), ("AUDNCS_ID_AUDNC", "IdAudience"), ("AUDNCS_AUDIENCE", "EstAudience"),
            ("AUDNCS_TYPE_AUD_CAB", "TypeAudience"), ("AUDNCS_TYPE_CLASSEMENT_ADMIS", "TypesClassementAdmis"),
            ("AUDNCS_DATE", "DateAudience"), ("AUDNCS_HEURE", "Heure"), ("AUDNCS_NOMBRE_APPELS", "NombreAppels"),
            ("AUDNCS_NUM_APPEL_ATTRIB", "ANumerosAppelAttribues"), ("AUDNCS_PUBLIQUE", "EstPublique"), ("AUDNCS_CHAMBRE", "Chambre"),
            ("AUDNCS_SECTION", "Section"), ("AUDNCS_ETAT_AUDIENCE", "EtatAudience"), ("AUDNCS_DEBUT_REEL", "DebutReel"),
            ("AUDNCS_FIN_REELLE", "FinReelle"), ("AUDNCS_ID_JUG", "IdJuge"), ("AUDNCS_ID_PRQTR", "IdParquetier"),
            ("AUDNCS_ID_GRASS", "IdGreffierAssermente"), ("AUDNCS_CODE_CABINET", "Cabinet"), ("AUDNCS_ETAT_CABINET", "EtatCabinet"),
            ("AUDNCS_DATE_DIFFUSION_CENTRALISATION_AUDIENCE", "CentraliseeLe"), ("AUDNCS_NON_DISPONIBLE_WEB", "EstNonDisponibleWeb"),
            ("AUDNCS_TOP_DIFFUSION", "EstDiffusee"), ("AUDNCS_DATE_DIFFUSION", "DiffuseeLe"),
            ("AUDNCS_AUTEUR_SUPPRESSION", "SupprimeePar"), ("AUDNCS_DATE_SUPPRESSION", "SupprimeeLe")
        ]) { Liens = ["IdGreffierAssermente"], Jours = ["DateAudience"] },
        new("APPEL_AFFAIRE", "AppelAffaire", "APPAF_ID_APPAF",
        [
            ("APPAF_ID_APPAF", "Id"), ("APPAF_ID_INSTN", "IdInstance"), ("APPAF_NUM_ORDRE", "NumeroOrdre"),
            ("APPAF_ID_ADNC", "IdAudience"), ("APPAF_ID_CMAUD", "IdComposition"), ("APPAF_TYPE_CLASSEMENT", "TypeClassement"),
            ("APPAF_NUM_APPEL", "NumeroAppel"), ("APPAF_HEURE_APPEL", "HeureAppel"), ("APPAF_ETAT_PREPARATION", "EtatPreparation"),
            ("APPAF_ETAT_RETOUR", "EtatRetour"), ("APPAF_CODE_PLUMITIF", "CodePlumitif"), ("APPAF_TEXTE_PLUMITIF", "TextePlumitif"),
            ("APPAF_NUM_ETAPE", "NumeroEtape"), ("APPAF_NOTE_AUDIENCE", "NoteAudience"),
            ("APPAF_TEXTE_RESULTAT_AUDIENCE", "TexteResultatAudience"), ("APPAF_ID_MSINS", "IdMesure")
        ]) { Liens = ["IdAudience"] },
    ];
}

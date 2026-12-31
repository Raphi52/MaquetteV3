namespace RigV3.Serveur.Import;

/// <summary>
/// LES DILIGENCES ET RELANCES DU RCS AU MODELE CIBLE (lot 5 du plan-ed72ac5b ; refondu au lot 16, 22/12/2026) : premier sous-domaine de « dossiers RCS ».
/// Base/migrations/RCS-002_modele-cible.sql ; modele-cible.md § 4.4 ; mesures et decisions : docs/reconstruction/modele-v3/dossiers-rcs.md.
///
/// Les tables a identifiant gardent celui de la V2 (Id automatique, compteur recale) : des tables encore en v2 les visent par lui
/// (EXERCICE.EXRCC_ID_DLGRC, DOCUMENT_FIGE.DCMFG_ID_RLCRC). Les listes se designent par leur code, la gestion et le groupe compris. Les trois tables nom/valeur
/// de RIG v2 (gestion, groupe, nature) entrent dans rcs.ReglageDiligence, une regle chacune. ETAT_DILIGENCE et ETAT_RELANCE n'ont pas de carte : deux
/// listes fermees, bornees par un CHECK de rcs.Diligence, libelles dans LecteurDiligencesRcs.cs.
/// </summary>
public sealed class ReglesDiligencesRcs : IReglesImport
{
    public string Domaine => DiligencesRcs.Schema;

    public IEnumerable<TableImport> Tables => DiligencesRcs.Tables.Select(t => t.Regle()).Concat(DiligencesRcs.Reglages);
}

/// <summary>Les tables des diligences et relances du RCS : leur origine V2 et leurs colonnes (V2 -> V3).</summary>
public static class DiligencesRcs
{
    public const string Schema = "rcs";

    /// <summary>Une table des diligences et relances (sa carte : <see cref="CarteTable"/>).</summary>
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => DiligencesRcs.Schema;
    }

    /// <summary>La table neuve d'une table V2 du sous-domaine (casse ignoree) ; null si la table V2 n'en est pas.</summary>
    public static Table? DeV2(string tableV2) => Tables.FirstOrDefault(t => string.Equals(t.V2, tableV2, StringComparison.OrdinalIgnoreCase));

    /// <summary>Les reglages des diligences : trois tables V2 vers une, chacune avec son niveau. Ceux des natures gardent leur identifiant.</summary>
    internal static IEnumerable<TableImport> Reglages =>
    [
        Reglage("NATURE_DILIGENCE_PARAM", "NADIP_ID_NADIP", "Nature",
        [
            new("NADIP_ID_NADIP", "Id"), new("NADIP_NATURE_DILIGENCE", "NatureDiligence"), new("NADIP_CODE_PROCESSUS", "CodeProcessus"), new("NADIP_TYPE_PARAM", "TypeParametre"),
            new("NADIP_CODE_PARAM", "Nom"), new("NADIP_NUM_ORDRE", "Ordre"), new("NADIP_VALEUR_PARAM", "Valeur"), new("NADIP_LIBELLE", "Libelle"),
        ], ["NatureDiligence"],
        [
            new("NADIP_ONLY_AMITEL", "reglage reserve a l'editeur dans l'ecran de parametrage de RIG v2, que la V3 n'a pas", ColonneEcartee.Toutes),
            new("NADIP_DESCRIPTION", "aide de l'ecran de parametrage de RIG v2, que la V3 n'a pas", ColonneEcartee.Toutes),
        ]),
        Reglage("NATURE_DILIGENCE_GESTION_PARAM", "NDILGESTP_ID_NDILGESTP", "Gestion",
        [
            new("NDILGESTP_ID_NDILGEST", "GestionDiligence", Conversion.CodeDe("NATURE_DILIGENCE_GESTION", "NDILGEST_ID_NDILGEST", "NDILGEST_TYPE_GESTION")),
            new("NDILGESTP_NATURE_DILIGENCE", "NatureDiligence"), new("NDILGESTP_CODE_PARAM", "Nom"), new("NDILGESTP_VALEUR_PARAM", "Valeur"),
        ], ["GestionDiligence", "NatureDiligence"], []),
        Reglage("NATURE_DILIGENCE_GROUPE_PARAM", "NDILGRPP_ID_NDILGRPP", "Groupe",
        [
            new("NDILGRPP_ID_NDILGRP", "GroupeDiligence", Conversion.CodeDe("NATURE_DILIGENCE_GROUPE", "NDILGRP_ID_NDILGRP", "NDILGRP_CODE")),
            new("NDILGRPP_CODE_PARAM", "Nom"), new("NDILGRPP_VALEUR_PARAM", "Valeur"),
        ], ["GroupeDiligence"], []),
    ];

    private static TableImport Reglage(string table, string cle, string niveau, ColonneReprise[] colonnes, string[] liens, ColonneEcartee[] ecartees)
    {
        string Lue(ColonneReprise c) => c.Conversion?.Sql(c.V2) ?? c.V2;
        ColonneReprise[] toutes = [new("", "Niveau", Conversion.Constante(niveau)), .. colonnes];
        return new TableImport("rcs.ReglageDiligence", $"SELECT {cle} AS IdV2, {string.Join(", ", toutes.Select(c => $"{Lue(c)} AS {c.V3}"))} FROM dbo.{table}",
                               $"SELECT COUNT(*) FROM dbo.{table}")
        {
            TableV2 = table,
            Origine = new OrigineV2(table, cle, toutes) { ColonnesEcartees = ecartees },
            Liens = [.. liens.Select(l => new LienImport(l, $"SELECT {cle}, {Lue(colonnes.First(c => c.V3 == l))} FROM dbo.{table}"))],
        };
    }

    public static readonly Table[] Tables =
    [
        new("NATURE_DILIGENCE_GESTION", "GestionDiligence", "NDILGEST_TYPE_GESTION",
        [
            ("NDILGEST_TYPE_GESTION", "Code"), ("NDILGEST_LIBELLE", "Libelle")
        ])
        {
            EstListe = true,
            NumeroDeListe = "NDILGEST_ID_NDILGEST",
            Ecartees = [new("NDILGEST_ID_NDILGEST", "numero de RIG v2 : la gestion se designe par son code", ColonneEcartee.Toutes)],
        },
        new("NATURE_DILIGENCE_GROUPE", "GroupeDiligence", "NDILGRP_CODE",
        [
            ("NDILGRP_CODE", "Code"), ("NDILGRP_LIBELLE", "Libelle"), ("NDILGRP_NUM_ORDRE", "Ordre"), ("NDILGRP_ENABLED", "EstActif"),
            ("NDILGRP_ID_NDILGEST", "GestionDiligence")
        ])
        {
            EstListe = true,
            NumeroDeListe = "NDILGRP_ID_NDILGRP",
            Ecartees = [new("NDILGRP_ID_NDILGRP", "numero de RIG v2 : le groupe se designe par son code", ColonneEcartee.Toutes)],
            Liens = ["GestionDiligence"],
            Conversions = new() { ["NDILGRP_ID_NDILGEST"] = Conversion.CodeDe("NATURE_DILIGENCE_GESTION", "NDILGEST_ID_NDILGEST", "NDILGEST_TYPE_GESTION") },
        },
        new("NATURE_DILIGENCE", "NatureDiligence", "R_NATUREDILI_VALEUR",
        [
            ("R_NATUREDILI_VALEUR", "Code"), ("R_NATUREDILI_LIBELLE_ECRAN", "Libelle"), ("R_NATUREDILI_ABREGE_EDIT", "LibelleAbrege"),
            ("R_NATUREDILI_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_NATUREDILI_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_NATUREDILI_UTILISABLE_SAISIE", "EstActif"), ("R_NATUREDILI_ID_NDILGRP", "GroupeDiligence"), ("R_NATUREDILI_ID_NDILGEST", "GestionDiligence")
        ])
        {
            EstListe = true,
            Liens = ["GestionDiligence", "GroupeDiligence"],
            Conversions = new() { ["R_NATUREDILI_ID_NDILGEST"] = Conversion.CodeDe("NATURE_DILIGENCE_GESTION", "NDILGEST_ID_NDILGEST", "NDILGEST_TYPE_GESTION"), ["R_NATUREDILI_ID_NDILGRP"] = Conversion.CodeDe("NATURE_DILIGENCE_GROUPE", "NDILGRP_ID_NDILGRP", "NDILGRP_CODE") },
            HorsListe = new([new("DILIGENCE_RCS", "DLGRC_NATURE_DILIGENCE"), new("DILIGENCE_RCS_EXCLUE", "DLGEX_NATURE_DILIGENCE"), new("NATURE_DILIGENCE_PARAM", "NADIP_NATURE_DILIGENCE"), new("NATURE_DILIGENCE_GESTION_PARAM", "NDILGESTP_NATURE_DILIGENCE"), new("NATURE_DILIGENCE_INDICATEURS", "NDILIND_NATURE_DILIGENCE")]),
            Ecartees = EcartsDeListe.Ecarter("R_NATUREDILI_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie,
                    """
                    REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX
                    TEXTES_PAR_DEFAUT
                    """),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
        },
        new("TYPE_RELANCE", "TypeRelance", "R_TYPERELANC_VALEUR",
        [
            ("R_TYPERELANC_VALEUR", "Code"), ("R_TYPERELANC_LIBELLE_ECRAN", "Libelle"), ("R_TYPERELANC_ABREGE_EDIT", "LibelleAbrege"),
            ("R_TYPERELANC_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_TYPERELANC_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_TYPERELANC_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("RELANCE_RCS", "RLCRC_TYPE_RELANCE"), new("NATURE_DILIGENCE_PARAM", "NADIP_VALEUR_PARAM", "NADIP_CODE_PARAM = 'TypeRelance' AND NADIP_VALEUR_PARAM <> ''")]) { Connus = [new("IDBE", "Injonction de DBE", "RIG v2 et la V3 l'ecrivent pour une injonction des beneficiaires effectifs (NatureDiligence.cs:18-24), et la liste V2 ne l'a pas")] },
            Ecartees = EcartsDeListe.Ecarter("R_TYPERELANC_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT")),
        },
        // AUTEUR, l'autre liste de RIG v2, repete trois de ces six codes : elle n'a pas de table.
        new("INTERVENANT", "IntervenantRelance", "R_INTERVENAN_VALEUR",
        [
            ("R_INTERVENAN_VALEUR", "Code"), ("R_INTERVENAN_LIBELLE_ECRAN", "Libelle"), ("R_INTERVENAN_ABREGE_EDIT", "LibelleAbrege"),
            ("R_INTERVENAN_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_INTERVENAN_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_INTERVENAN_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("RELANCE_RCS", "RLCRC_INTERVENANT", "RLCRC_INTERVENANT <> ''"), new("RELANCE_RCS", "RLCRC_AUTEUR", "RLCRC_AUTEUR <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_INTERVENAN_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT")),
        },
        new("MOTIF_DILIGENCE", "MotifDiligence", "R_MOTIFDILIG_VALEUR",
        [
            ("R_MOTIFDILIG_VALEUR", "Code"), ("R_MOTIFDILIG_LIBELLE_ECRAN", "Libelle"), ("R_MOTIFDILIG_ABREGE_EDIT", "LibelleAbrege"),
            ("R_MOTIFDILIG_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_MOTIFDILIG_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_MOTIFDILIG_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("DILIGENCE_RCS", "DLGRC_MOTIF_DILIGENCE")]),
            Ecartees = EcartsDeListe.Ecarter("R_MOTIFDILIG_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
        },
        new("NATURE_DILIGENCE_INDICATEURS", "IndicateurNatureDiligence", "NDILIND_ID_NDILIND",
        [
            ("NDILIND_ID_NDILIND", "Id"), ("NDILIND_NATURE_DILIGENCE", "NatureDiligence"), ("NDILIND_DATEHEURE", "DateHeure"),
            ("NDILIND_NB_DOSSIERS_A_RELANCER", "NombreARelancer"), ("NDILIND_NB_DOSSIERS_A_ENJOINDRE", "NombreAEnjoindre"),
            ("NDILIND_NB_DOSSIERS_A_RADIER", "NombreARadier"), ("NDILIND_DATE_LAST_RELANCE", "DerniereRelanceLe"),
            ("NDILIND_DATE_LAST_INJONCTION", "DerniereInjonctionLe"), ("NDILIND_DATE_LAST_RADIATION", "DerniereRadiationLe"),
            ("NDILIND_IFG_DATARECORDS", "DonneesInfogreffe")
        ])
        {
            Liens = ["NatureDiligence"],
            Ecartees = EcartsDeListe.Ecarter("NDILIND_",
                ("deja dit par le parametre DataSet de la nature (rcs.ReglageDiligence)", "IFG_DATASET")),
        },
        new("DILIGENCE_RCS_PARAMETRE", "ParametreDiligence", "DLGPA_ID_DLGPA",
        [
            ("DLGPA_ID_DLGPA", "Id"), ("DLGPA_EDITIONS_DIFFEREES", "AEditionsDifferees"), ("DLGPA_NON_DISTRIBUE", "NonDistribue"),
            ("DLGPA_ASTREINTE", "AAstreinte"), ("DLGPA_TAUX_ASTREINTE", "TauxAstreinte"), ("DLGPA_NPAI", "Npai"), ("DLGPA_RETRAIT_ROLE", "RetraitRole"),
            ("DLGPA_RETRAIT_ROLE_MENTION_NPAI", "RetraitRoleMentionNpai"), ("DLGPA_RETRAIT_ROLE_MENTION_DEPOT", "RetraitRoleMentionDepot"),
            ("DLGPA_RETRAIT_ROLE_ORDO_NPAI", "RetraitRoleOrdonnanceNpai"), ("DLGPA_RETRAIT_ROLE_ORDO_DEPOT", "RetraitRoleOrdonnanceDepot"),
            ("DLGPA_TARIFER", "EstTarifee")
        ])
        {
            Conversions = new() { ["DLGPA_TAUX_ASTREINTE"] = Conversion.EnType("decimal(38,12)") },
        },
        new("DILIGENCE_RCS", "Diligence", "DLGRC_ID_DLGRC",
        [
            ("DLGRC_ID_DLGRC", "Id"), ("DLGRC_ID_ACTRC", "IdActionRcs"), ("DLGRC_ORIGINE_INFO", "OrigineInformation"),
            ("DLGRC_NATURE_DILIGENCE", "NatureDiligence"), ("DLGRC_MOTIF_DILIGENCE", "MotifDiligence"), ("DLGRC_ETAT_DILIGENCE", "EtatDiligence"),
            ("DLGRC_ETAT_RELANCE", "EtatRelance"), ("DLGRC_DATE_REGULARISATION", "DateRegularisation"), ("DLGRC_ETAT_EDI", "EtatEdi"),
            ("DLGRC_ID_DLGPA", "IdParametreDiligence"), ("DLGRC_VALEUR_ATTENDUE", "ValeurAttendue")
        ])
        {
            Liens = ["NatureDiligence", "MotifDiligence", "IdParametreDiligence"],
            Ecartees = EcartsDeListe.Ecarter("DLGRC_",
                ("envoi de la diligence a Infogreffe : va dans edi.Transmission (lot 24), qui le relit dans la V2", "DATE_EDI NUMERO_ENVOI"),
                ("texte libre : une seule des 156 699 diligences de RIG_DEV en porte un, aucun ecran ne le lit", "TEXTE_DILIGENCE")),
        },
        new("RELANCE_RCS", "Relance", "RLCRC_ID_RLCRC",
        [
            ("RLCRC_ID_RLCRC", "Id"), ("RLCRC_ID_DLGRC", "IdDiligence"), ("RLCRC_NUM_ORDRE", "NumeroOrdre"), ("RLCRC_AUTEUR", "Auteur"),
            ("RLCRC_INTERVENANT", "Intervenant"), ("RLCRC_DATE_RELANCE", "DateRelance"), ("RLCRC_TYPE_RELANCE", "TypeRelance"),
            ("RLCRC_DATE_LIMITE", "DateLimite"), ("RLCRC_FACTURE", "EstFacturee"), ("RLCRC_ID_INSTN", "IdInstance"), ("RLCRC_TYPE_DOC", "TypeDocument")
        ])
        {
            Liens = ["IdDiligence", "TypeRelance", "IdInstance", "Auteur", "Intervenant"],
            Ecartees = EcartsDeListe.Ecarter("RLCRC_",
                ("libelle compose par RIG v2 (« Relance 1 par lettre simple... ») : le rang et le mode d'envoi sont dans NumeroOrdre et TypeRelance", "TEXTE_RELANCE")),
        },
        new("DILIGENCE_RCS_EXCLUE", "DiligenceExclue", "DLGEX_ID_DLGEX",
        [
            ("DLGEX_ID_DLGEX", "Id"), ("DLGEX_ID_DSRCS", "IdDossier"), ("DLGEX_ID_EXRCC", "IdExercice"), ("DLGEX_NATURE_DILIGENCE", "NatureDiligence"),
            ("DLGEX_DATE_EXCLUSION", "ExclueLe"), ("DLGEX_ID_UTIL", "IdCompte")
        ])
        {
            Liens = ["NatureDiligence", "IdCompte"],
            Ecartees = EcartsDeListe.Ecarter("DLGEX_",
                ("valeurs montrees par RIG v2 au moment de l'exclusion, qu'aucun ecran de la V3 ne lit", "VALEUR_EXISTANTE VALEUR_ATTENDUE")),
        },
    ];
}

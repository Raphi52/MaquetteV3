namespace RigV3.Serveur.Import;

/// <summary>
/// CE QU'UNE DEMANDE OUVERTE PORTE DEJA, LES TRAITEMENTS ET LE DEPOT D'UNE ORDONNANCE (lot 29 du plan-ed72ac5b, 29/12/2026). Base/migrations/RCS-018_saisies-traitements.sql ; explique :
/// docs/reconstruction/modele-v3/guichet.md.
///
/// Mesure sur RIG_DEV entier le 29/12/2026 (lecture seule) : 492 demandes ouvertes gardent leur ecran, 23 078 etapes, 79 962 operations, 1 431 636 champs dont 412 697 remplis, aucun orphelin ;
/// 819 traitements, 436 absents des fonctions de la V3 (soc.Fonction), que 155 710 demandes portent encore ; deux depots d'ordonnance, que sept evenements visent.
/// </summary>
public sealed class ReglesSaisies : IReglesImport
{
    private const string Ult = "ULT", Mise = "la forme de l'ecran de RIG v2 (ses cases, ses aides, ses controles) : la V3 a la sienne",
        Place = "sa place a l'ecran : le rang du champ dans la demande la garde";

    public string Domaine => Registre.Schema;

    public IEnumerable<TableImport> Tables => [.. Saisies.Tables.Select(t => t.Regle()), Champs];

    private static TableImport Champs => ReglesPersonnes.Regle("rcs.SaisieDemande", null, new OrigineV2(Ult, "ULT_ID_ULT",
        [
            new("ULT_ID_ULT", "Id"), new("", "IdDemande", new("la demande de l'etape", "ETP_IDDMD")), new("", "Rang", new("l'ordre du champ dans la demande", "surang.Rang")),
            new("", "Etape", new("l'etape de l'ecran", "ETP_CODE")), new("", "Occurrence", new("la combientieme fois que l'etape revient", "ETP_NUM_OCCURENCE")),
            new("", "Operation", new("le bloc de l'etape", "OPRTN_CODE")), new("ULT_CODE", "Champ"), new("ULT_TABLE", "TableVisee", Conversion.VideEnNull),
            new("ULT_ATTRIBUT", "ColonneVisee", Conversion.VideEnNull), new("ULT_VALEUR", "Valeur", Conversion.VideEnNull),
        ])
        {
            Jointure = "LEFT JOIN dbo.OPERATION ON OPRTN_ID_OPRTN = ULT_ID_OPRTN LEFT JOIN dbo.ETAPE ON ETP_ID_ETP = OPRTN_ID_ETP " +
                "LEFT JOIN (SELECT chp.ULT_ID_ULT AS IdChamp, ROW_NUMBER() OVER (PARTITION BY eta.ETP_IDDMD ORDER BY eta.ETP_NUM_ORDRE, eta.ETP_NUM_OCCURENCE, ope.OPRTN_NUM_ORDRE, chp.ULT_NUM_ORDRE, chp.ULT_ID_ULT) AS Rang " +
                "FROM dbo.ULT AS chp JOIN dbo.OPERATION AS ope ON ope.OPRTN_ID_OPRTN = chp.ULT_ID_OPRTN JOIN dbo.ETAPE AS eta ON eta.ETP_ID_ETP = ope.OPRTN_ID_ETP) AS surang ON surang.IdChamp = ULT_ID_ULT " +
                "LEFT JOIN (SELECT vis.DMND_ID_DMND AS Id FROM dbo.DEMANDE AS vis) AS dem ON dem.Id = ETP_IDDMD",
            // Le champ 3MAJKBIS n'a jamais de valeur : sa presence seule fait refaire le Kbis (MessagesBatchV2.KbisApresValidationAsync).
            Ecartees = [new("ISNULL(ULT_VALEUR, '') = '' AND ULT_CODE <> '3MAJKBIS'", "un champ laisse vide : il n'apprend rien"),
                // Aucune sur RIG_DEV ; RIG v2 n'a pas de cle etrangere de l'etape vers sa demande.
                new("dem.Id IS NULL", "sa demande a ete effacee de RIG v2 : plus personne ne reprendra cette saisie")],
            Jointes =
            [
                new("OPERATION", "OPRTN_ID_OPRTN", "OPRTN_ID_OPRTN = ULT_ID_OPRTN") { Ecartees = EcartsDeListe.Ecarter("", (Place, "OPRTN_ID_ETP OPRTN_NUM_ORDRE"), (Mise,
                    "OPRTN_LIBELLE OPRTN_LIBELLE_ECRAN OPRTN_NUM_OCCURENCE OPRTN_OBLIGATOIRE OPRTN_CARDINA_MINI OPRTN_CARDINA_MAXI OPRTN_ACTIVATION OPRTN_CONDITIONNEL OPRTN_INDEX_AIDE OPRTN_IDDMD OPRTN_ORD_ETP OPRTN_OCC_ETP " +
                    "OPRTN_ETAT OPRTN_ACTIVATION_DEFAUT OPTRN_EMPLACEMENT OPRTN_INDEX_CONSIGNES OPRTN_CONDITIONNEL_DEFAUT OPRTN_RAZ OPRTN_AUTORISER_LE_COLLER OPRTN_NOM_LOGIQUE OPRTN_TEXTE_PARAMETRE OPRTN_NOM_FICHIER_AIDE")), Seules = new("1 = 1", "un bloc de l'ecran sans champ : rien de saisi") },
                new("ETAPE", "ETP_ID_ETP", "ETP_ID_ETP IN (SELECT blc.OPRTN_ID_ETP FROM dbo.OPERATION AS blc WHERE blc.OPRTN_ID_OPRTN = ULT_ID_OPRTN)") { Ecartees = EcartsDeListe.Ecarter("ETP_", (Place, "NUM_ORDRE"), (Mise,
                    "LIBELLE LIBELLE_ECRAN NATURE OBLIGATOIRE CARDINA_MINI CARDINA_MAXI ACTIVATION CONDITIONNEL SI_VALIDER SI_RESERVER SI_REJETER SI_ATTENDRE SI_ABANDONNER INDEX_AIDE ETAT AMASQUER PHASEPROC ACTIVATION_DEFAUT " +
                    "INDEX_CONSIGNES CONDITIONNEL_DEFAUT RAZ SI_INTERROMPRE SI_RETOURNER AUTORISER_LE_COLLER TEXTE_PARAMETRE NOM_LOGIQUE NOM_FICHIER_AIDE")), Seules = new("1 = 1", "une etape sans champ : rien de saisi") },
            ],
            ColonnesEcartees = EcartsDeListe.Ecarter("ULT_",
                (Place, "ID_OPRTN NUM_ORDRE"),
                ("le libelle du champ : son code et la colonne qu'il remplit le disent", "LIBELLE LIBELLE_ECRAN"),
                ("ce que l'ecran proposait avant la saisie", "VALEUR_INITIALE VALEUR_DEFAUT VALEUR_DEBUT VALEUR_INITIALE_DEBUT CONTEXTE CONTEXTE_DEBUT"),
                (Mise, "TYPE LARGEUR HAUTEUR TAILLE_MAXI NUM_OCCURENCE OBLIGATOIRE CARDINA_MINI CARDINA_MAXI ACTIVATION RETOUR_LIGNE CONDITIONNEL COULEUR LECTURE_SEULE LECTURE_SEULE_INIT PARAMETRE TABLE_VALEUR_APPEL ATTRIB_VALEUR_APPEL " +
                    "TABLE_REFE_APPEL ATTRIB_REFE_APPEL TABLE_REFE_CHERCHEE ATTRIB_REFE_CHERCHEE MESSAGE_NON_OK TEXTE_NON_OK EFFET_VERIF RESULTAT_VERIF SEQUENCEUR INDEX_AIDE IDDMD ETAT TYPE_DONNEE RAZ ACTIVATION_DEFAUT INDEX_CONSIGNES " +
                    "CONDITIONNEL_DEFAUT NOM_LOGIQUE TEXTE_PARAMETRE DOC FILTRE CODE_ULT_CLIENT NOM_FICHIER_AIDE MASQUE_EVT PARAMETRE_MODELE REQUETE_SQL")),
        }, ("IdDemande", null));
}

/// <summary>Les cartes des traitements et des depots d'ordonnance : l'import, et le SQL de RIG v2 range en donnee, qui y retrouve leurs noms.</summary>
public static class Saisies
{
    private static readonly Registre.Table Traitement = new("MODELE_PROCESSUS", "Traitement", "MDPRC_CODE_PROSS",
    [
        ("MDPRC_CODE_PROSS", "Code"), ("MDPRC_LIBELLE", "Libelle"), ("MDPRC_LIBELLE_ECRAN", "LibelleAbrege"), ("MDPRC_TYPE_REGISTRE", "TypeRegistre"),
    ])
    {
        EstListe = true, Liens = ["TypeRegistre"],
        // Ses etapes, leurs operations, et parmi leurs champs les ADD_ART : le code RIG de l'article ajoute (la jointure de frmEditionTarif.frm:324-343). Six tables du moteur de RIG v2 pour ce seul fait.
        Complements = [new("", "CodesArticles", new Conversion("les articles que ses operations ajoutent", "ajoutes.CodesArticles"))],
        Jointure = "LEFT JOIN (SELECT dsc.IdTraitement, STRING_AGG(CAST(dsc.Article AS nvarchar(max)), N'|') WITHIN GROUP (ORDER BY dsc.Article) AS CodesArticles FROM (SELECT DISTINCT eta.ADPET_ID_MDPRC AS IdTraitement, chp.ADPUL_ATTRIBUT_EN_SORTIE AS Article " +
            "FROM dbo.ADAPTATEUR_ETAPE AS eta JOIN dbo.MODELE_ETAPE AS mde ON mde.MDETP_ID_MDLTP = eta.ADPET_ID_MDLTP JOIN dbo.ADAPTATEUR_OPERATION AS ope ON ope.ADPOP_ID_MDLTP = mde.MDETP_ID_MDLTP " +
            "JOIN dbo.MODELE_OPERATION AS mdo ON mdo.MDOPR_ID_MDOPR = ope.ADPOP_ID_MDOPR JOIN dbo.ADAPTATEUR_ULT AS chp ON chp.ADPUL_ID_MDOPR = mdo.MDOPR_ID_MDOPR WHERE chp.ADPUL_CODE = 'ADD_ART' AND chp.ADPUL_ATTRIBUT_EN_SORTIE <> '') AS dsc " +
            "GROUP BY dsc.IdTraitement) AS ajoutes ON ajoutes.IdTraitement = MDPRC_ID_MDPRC",
        Conversions = new() { ["MDPRC_TYPE_REGISTRE"] = Conversion.VideEnNull },
        Ecartees = EcartsDeListe.Ecarter("MDPRC_",
            ("son numero : son code le nomme partout", "ID_MDPRC"),
            ("le deroulement des ecrans dans le moteur de RIG v2 : la V3 a ses ecrans", "TYPE_MODELE FICHE_SOMMAIRE SEQUENCEUR_TB DOC CODE_PERE LIBELLE_ECRAN_CLT VERSION_MOTEUR FACTURATION TYPE_EDITION_LOT2 CODE_OMR RECHERCHE"),
            (EcartsDeListe.Suivi, "DATE_CREATION DATE_VIGUEUR DATE_ARCHIVAGE AUTEUR VERSION ETAT DATE_COMPIL DATE_IMPORT DATE_REF_IMPORT")),
    };

    private static readonly Registre.Table Depot = new("PARAMETRAGE_OP_RCS", "DepotOrdonnance", "R_PARAMOPRCS_VALEUR",
    [
        ("R_PARAMOPRCS_VALEUR", "Code"), ("R_PARAMOPRCS_LIBELLE", "Libelle"), ("R_PARAMOPRCS_UTILISABLE_SAISIE", "EstActif"), ("R_PARAMOPRCS_CODE_PROC_DEPOT_RCS", "CodeFonction"),
        ("R_PARAMOPRCS_CODES_TARIF_DEPOT_RCS", "CodesTarif"),
    ])
    {
        EstListe = true,
    };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Registre.Table[] Tables = [Traitement, Depot];
}

namespace RigV3.Serveur.Import;

/// <summary>
/// LES INSCRITS (lot 26 du plan-ed72ac5b, 23/12/2026) : ce qu'une societe ou un commercant declare au registre. Base/migrations/RCS-006_inscrits.sql ;
/// modele-cible.md § 4.1 ; explique : docs/reconstruction/modele-v3/personnes.md.
///
/// RIG v2 ecrit deux fois le nom d'un inscrit : sur sa fiche ENTREPRISE, et sur INSCRIT_PM ou INSCRIT_PP. Les deux ne disent pas toujours la meme chose (l'entreprise d'un
/// commercant n'a souvent ni son patronyme ni sa naissance) : la seconde devient une identite de plus de la MEME personne, celle que son dossier designe. C'est le lien
/// ecrit dans la V2 (DOSSIER_RCS.DSSRC_ID_RPRTR) qui le dit, jamais la ressemblance. Douze dossiers de RIG_DEV n'ont pas d'entreprise : leur inscrit a sa personne a lui.
///
/// Mesure sur RIG_DEV entier le 23/12/2026 (lecture seule) : 133 238 societes et 77 635 commercants pour 210 873 dossiers, une fiche par dossier, aucun lien casse.
/// </summary>
public sealed class ReglesInscrits : IReglesImport
{
    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        Inscrits.DureeSociete.Regle(), Personne(Morale), Personne(Physique), IdentitesMorales, IdentitesPhysiques, DossiersMorales, DossiersPhysiques, Insaisissabilites,
    ];

    private const string
        Saisie = "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit",
        Liasse = "ancienne liasse du CFE, qu'aucun ecran de la V3 ne lit",
        AncienNom = "nom d'avant une reprise d'ancien logiciel : quelques lignes, qu'aucun ecran de la V3 ne lit ; un nom change en V3 ajoute une identite";

    /// <summary>Une table V2 d'inscrits : sa cle, le dossier qu'elle vise, et la nature de la personne.</summary>
    private sealed record Source(string Table, string Cle, string Dossier, string Nature);

    private static readonly Source
        Morale = new("INSCRIT_PM", "INSPM_ID_INSPM", "INSPM_ID_DSRCS", "Morale"),
        Physique = new("INSCRIT_PP", "INSPP_ID_INSPP", "INSPP_ID_DSRCS", "Physique");

    private static string Dossier(Source s) => $"LEFT JOIN dbo.DOSSIER_RCS AS dos ON dos.DSSRC_ID_DSRCS = {s.Dossier}";

    /// <summary>La personne de l'inscrit : celle de l'entreprise de son dossier ; la sienne si son dossier n'en a pas.</summary>
    private static TableImport Personne(Source s)
    {
        var origine = new OrigineV2(s.Table, s.Cle, [new("", "Nature", Conversion.Constante(s.Nature))])
        {
            EstComplement = true,
            Reunions = [new($"SELECT ins.{s.Cle}, {ReglesPersonnes.PersonneDe("dos.DSSRC_ID_RPRTR")} FROM dbo.{s.Table} AS ins JOIN dbo.DOSSIER_RCS AS dos ON dos.DSSRC_ID_DSRCS = ins.{s.Dossier} " +
                            $"{ReglesPersonnes.JointurePersonne("dos.DSSRC_ID_RPRTR")} WHERE dos.DSSRC_ID_RPRTR IS NOT NULL",
                            "la personne de l'entreprise que designe son dossier") { TableV2Gardee = "ENTREPRISE" }],
        };
        return ReglesPersonnes.Regle("rcs.Personne", s.Table, origine);
    }

    private static Conversion Courante => new("le nom courant de la personne quand le dossier n'a pas d'entreprise", "CAST(CASE WHEN dos.DSSRC_ID_RPRTR IS NULL THEN 1 ELSE 0 END AS bit)");

    private static TableImport IdentitesMorales => ReglesPersonnes.Regle("rcs.Identite", Morale.Table, new OrigineV2(Morale.Table, Morale.Cle,
        [
            new("INSPM_ID_INSPM", "IdPersonne"), new("", "EstCourante", Courante), new("INSPM_DENOMINATION_USAGE", "Denomination"), new("INSPM_DENOMINATION_STATUT", "DenominationStatuts"),
            new("INSPM_DENOMINATION_ABREGEE", "DenominationAbregee"), new("INSPM_SIGLE", "Sigle"), new("INSPM_NOM_COMMERCIAL", "NomCommercial"), new("INSPM_ENSEIGNE_GENERALE", "Enseigne"),
            new("INSPM_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("INSPM_NATIONALITE", "Nationalite", Conversion.VideEnNull),
            new("INSPM_NATIONALITE_2", "SecondeNationalite", Conversion.VideEnNull),
        ]) { EstComplement = true, Jointure = Dossier(Morale) },
        ("IdPersonne", "INSCRIT_PM"), ("FormeJuridique", null), ("Nationalite", null), ("SecondeNationalite", null));

    private static TableImport IdentitesPhysiques => ReglesPersonnes.Regle("rcs.Identite", Physique.Table, new OrigineV2(Physique.Table, Physique.Cle,
        [
            new("INSPP_ID_INSPP", "IdPersonne"), new("", "EstCourante", Courante), new("INSPP_CIVILITE", "Civilite", Conversion.VideEnNull), new("INSPP_PATRONYME", "Patronyme"),
            new("INSPP_PRENOMS_ETAT_CIVIL", "Prenoms"), new("INSPP_PRENOM_USAGE", "Prenom"), new("INSPP_NOM_USAGE", "NomUsage"), new("INSPP_PSEUDONYME", "Pseudonyme"),
            new("INSPP_PRENOM_PSEUDO", "PrenomPseudonyme"), new("INSPP_SURNOM", "Surnom"), new("INSPP_DATE_NAISSANCE", "DateNaissance"),
            new("INSPP_DATE_NAISSANCE_NC", "NaissanceNonControlee"), new("INSPP_LIEU_NAISSANCE", "LieuNaissance"), new("INSPP_DEPARTEMENT_NAISS", "DepartementNaissance"),
            new("INSPP_ARROND_NAISSANCE", "ArrondissementNaissance"), new("INSPP_PAYS", "PaysNaissance", Conversion.VideEnNull), new("INSPP_NATIONALITE", "Nationalite", Conversion.VideEnNull),
            new("INSPP_NOM_COMMERCIAL", "NomCommercial"), new("INSPP_ENSEIGNE_GENERALE", "Enseigne"), new("INSPP_TYPE_PIECE_IDENT", "TypePieceIdentite", Conversion.VideEnNull),
            new("INSPP_DATE_PIECE_IDENT", "DatePieceIdentite"), new("INSPP_NUM_PIECE_IDENT", "NumeroPieceIdentite"),
        ]) { EstComplement = true, Jointure = Dossier(Physique) },
        ("IdPersonne", "INSCRIT_PP"), ("Civilite", null), ("PaysNaissance", null), ("Nationalite", null), ("TypePieceIdentite", null));

    private static TableImport DossiersMorales => ReglesPersonnes.Regle("rcs.DossierMorale", Morale.Table, new OrigineV2(Morale.Table, Morale.Cle,
        [
            new("INSPM_ID_DSRCS", "IdDossier"), new("INSPM_ID_INSPM", "IdIdentite"), new("INSPM_ASSOCIE_UNIQUE", "EstAssocieUnique"), new("INSPM_ABSENCE_DUREE", "EstSansDuree"),
            new("INSPM_DUREE", "Duree"), new("INSPM_CODE_DUREE_SOCIETE", "DureeSociete", Conversion.VideEnNull), new("INSPM_EXPIRATION_PM", "DateExpiration"),
            new("INSPM_CLOTURE_STATUTAIRE", "ClotureStatutaire"), new("INSPM_DELAI_TENUE_AGO", "DelaiAssemblee"), new("INSPM_DISSOLUTION", "EstDissoute"),
            new("INSPM_DATE_DISSOLUTION", "DateDissolution"), new("INSPM_DATE_FORMALITE_DISSOLUTION", "DateFormaliteDissolution"), new("INSPM_DATE_EXPIRATION_PRORO_DISS", "DateFinProrogation"),
            new("INSPM_JOURNAL_ANNONCES", "JournalAnnonces"), new("INSPM_DISSO_JAL_DATE", "DateAnnonceDissolution"), new("INSPM_LIEU_LIQUIDATION_CFE", "LieuLiquidation", Conversion.VideEnNull),
            new("INSPM_ID_ADRBS", "IdAdresseLiquidation"), new("INSPM_DATE_LIQ", "DateLiquidation"), new("INSPM_DATE_TUPA", "DateTransfertPatrimoine"),
            new("INSPM_DENOMINATION_USAGE_ANC", "AncienneDenomination"), new("INSPM_SIGLE_ANC", "AncienSigle"), new("INSPM_AMBULANT_CESSATION", "EstAmbulantCessation", Non),
            new("INSPM_PRESENCE_SALARIE_RAD_NON", "EstRadieeSansSalarie", Non), new("INSPM_PRESENCE_SALARIE_RAD_OUI", "EstRadieeAvecSalarie", Non),
            new("INSPM_BODACC_PUBLIER", "PublicationBodacc"), new("INSPM_CARENCE_DIRI", "EstSansDirigeant"), new("INSPM_ECO_SOCI_SOLI", "EstEconomieSociale"), new("INSPM_SOCI_COTEE", "EstCotee"),
            new("INSPM_SOCI_A_MISSION", "EstMission"), new("INSPM_SOCI_A_MISSION_DATE_EFFET", "DateEffetMission"), new("INSPM_CHOIX_STATUTS", "ChoixStatuts"),
            new("INSPM_STATUT_LEGAL", "StatutLegal"), new("INSPM_NUMRNA", "NumeroRna"), new("INSPM_DATE_AGREMENT", "DateAgrement", Conversion.JourSeul), Inscrits.Montant("VARIABLE", "EstCapitalVariable"), Inscrits.Montant("MONTANT", "MontantCapital"),
            new("", "MonnaieCapital", new Conversion("monnaie du capital (CAPITAL)", "NULLIF(cap.CPTL_MONNAIE, '')")), Inscrits.Montant("MINIMUM_STATUTAIRE", "CapitalMinimum"),
            Inscrits.Montant("MAXIMUM_STATUTAIRE", "CapitalMaximum"), Inscrits.Montant("DATE_EFFET", "DateEffetCapital"),
        ])
        {
            Jointure = Inscrits.JointureCapital,
            Jointes =
            [
                new("CAPITAL", "CPTL_ID_CPTL", "CPTL_ID_INSPM = INSPM_ID_INSPM")
                {
                    Ecartees = EcartsDeListe.Ecarter("CPTL_", (Saisie, "ETAT_INFO"),
                        ("liberation et apports du capital : 1 ligne sur 120 982, qu'aucun ecran de la V3 ne lit", "PARTIEL_LIBERE TAUX_LIBERATION APPORTS_NATURE APPORT_INDUSTRIE")),
                },
            ],
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("INSPM_", (Saisie, "ETAT_INFO"), (Liasse, "FUSION_SCISSION_CFE FUSION_AUGM_CAP"),
                    ("seconde forme juridique, celle d'une transformation : aucun ecran de la V3 ne la lit, chaque passage au registre dit la sienne", "FORME_JURIDIQUE_UTI_2"),
                    ("texte libre sur la cloture : 1 a 5 lignes sur 133 238, qu'aucun ecran de la V3 ne lit", "OBS_CLOTURE ANNEE_CLOTURE_STATUT"),
                    ("ancien oui/non de la publication, remplace par BODACC_PUBLIER dans RIG v2 lui-meme", "BODACC_OUI_X"),
                    ("texte d'une personne morale de droit public (CAS_PARTICULIER_PM) : 2 lignes sur 133 238, qu'aucun ecran de la V3 ne lit", "ID_CPRPM")),
                ReglesPersonnes.SousAdresse("INSPM_ID_SSADR_X", "INSPM_ID_ADRBS"),
            ],
        }, ("IdDossier", "DOSSIER_RCS"), ("IdIdentite", "INSCRIT_PM"), ("DureeSociete", null), ("IdAdresseLiquidation", "ADRESSE_BASE"), ("MonnaieCapital", null))
        with
        {
            Sommes = [.. new[] { ("MontantCapital", "MONTANT"), ("CapitalMinimum", "MINIMUM_STATUTAIRE"), ("CapitalMaximum", "MAXIMUM_STATUTAIRE") }
                .Select(m => new ControleColonne(m.Item1, $"SELECT SUM(CPTL_{m.Item2}) FROM dbo.CAPITAL"))],
        };

    /// <summary>Un oui/non que RIG v2 laissait parfois sans reponse, la ou la V3 n'a que oui ou non.</summary>
    private static readonly Conversion Non = new("sans reponse : non", "ISNULL({0}, 0)");

    private static TableImport DossiersPhysiques => ReglesPersonnes.Regle("rcs.DossierPhysique", Physique.Table, new OrigineV2(Physique.Table, Physique.Cle,
        [
            new("INSPP_ID_DSRCS", "IdDossier"), new("INSPP_ID_INSPP", "IdIdentite"), new("INSPP_ID_ADRBS", "IdAdresseDomicile"), new("INSPP_CONJOINT_COLLABO", "EstConjointCollaborateur"),
            new("INSPP_CONJOINT_SALARIE", "EstConjointSalarie"), new("INSPP_TUTELLE", "EstSousTutelle"), new("INSPP_CURATELLE", "EstSousCuratelle"), new("INSPP_FORAIN", "EstForain"),
            new("INSPP_CESS_DECES", "EstCessationDeces"), new("INSPP_DATE_CES_EMPLOI_SALARIE", "DateFinEmploi"), new("INSPP_CODE_INSAISISSABILITE", "CodeInsaisissabilite", Conversion.VideEnNull),
            new("INSPP_LIEU_INSAISISSABILITE", "LieuInsaisissabilite"), new("INSPP_INSAI_RESIDENCE_PCP", "InsaisissabiliteResidence"),
            new("INSPP_INSAI_RESIDENCE_PCP_LIEU", "LieuInsaisissabiliteResidence"), new("INSPP_INSAI_AUTRES_BIENS_RENON_LIEU", "LieuRenonciationAutresBiens"),
        ])
        {
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("INSPP_", (Saisie, "ETAT_INFO"), (AncienNom, "PATRONYME_ANC NOM_USAGE_ANC PRENOMS_ETAT_CIVIL_ANC PSEUDONYME_ANC DPT_DOM_ANC"),
                    ("situation (marie, veuf...) recopiee de la liasse, qu'aucun ecran de la V3 ne lit : rcs.SituationMatrimoniale la porte, datee", "CODE_SITUATION"),
                    ("presentation d'un titre de sejour, qu'aucun ecran de la V3 ne lit ; la piece presentee est sur l'identite", "CARTE_SEJOUR"),
                    ("lieu de publication deja ecrit dans INSAISISSABILITE (les 7 memes lignes)", "INSAI_AUTRES_BIENS_LIEU")),
                ReglesPersonnes.SousAdresse("INSPP_ID_SSADR_X", "INSPP_ID_ADRBS"),
            ],
        }, ("IdDossier", "DOSSIER_RCS"), ("IdIdentite", "INSCRIT_PP"), ("IdAdresseDomicile", "ADRESSE_BASE"));

    private static TableImport Insaisissabilites => ReglesPersonnes.Regle("rcs.Insaisissabilite", null, new OrigineV2("INSAISISSABILITE", "INSAI_ID_INSAI",
        [new("INSAI_ID_INSAI", "Id"), new("INSAI_ID_INSPP", "IdDossier"), new("INSAI_LIEU_PUBLI", "LieuPublication")])
        { ColonnesEcartees = EcartsDeListe.Ecarter("INSAI_", ("toujours la meme : la table entiere est celle des insaisissabilites d'autres biens", "MODALITE")) },
        ("IdDossier", "INSCRIT_PP"));
}

/// <summary>
/// CE QUE LE CODE LIT DES INSCRITS. RIG v2 a une table par inscrit ; la V3 a son dossier et son identite, reunis par une vue (RCS-006). Ces cartes disent, colonne par colonne, ou lire
/// dans la vue ce qui s'appelait INSPM_..., INSPP_... : la fiche « Informations du dossier » nomme ses champs comme RIG v2, et un SQL de RIG v2 range en donnee aussi. L'import, lui,
/// ecrit les tables (<see cref="ReglesInscrits"/>).
/// </summary>
public static class Inscrits
{
    /// <summary>Le capital : une ligne et une seule par societe (120 982 pour 120 982), qui rejoint la sienne. Deux lignes pour une societe : l'import est refuse (la cle de
    /// rcs.DossierMorale), rien n'est choisi.</summary>
    internal const string JointureCapital = "LEFT JOIN dbo.CAPITAL AS cap ON cap.CPTL_ID_INSPM = INSPM_ID_INSPM";

    internal static ColonneReprise Montant(string v2, string v3) => new("", v3, new Conversion("capital de la societe (CAPITAL)", $"cap.CPTL_{v2}"));

    public static readonly Registre.Table DureeSociete = new("CODE_DUREE_SOCIETE", "DureeSociete", "R_CODEDUREES_VALEUR",
        [
            ("R_CODEDUREES_VALEUR", "Code"), ("R_CODEDUREES_LIBELLE_ECRAN", "Libelle"), ("R_CODEDUREES_ABREGE_EDIT", "LibelleAbrege"), ("R_CODEDUREES_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_CODEDUREES_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEDUREES_UTILISABLE_SAISIE", "EstActif"),
        ])
        {
            EstListe = true,
            HorsListe = new([new("INSCRIT_PM", "INSPM_CODE_DUREE_SOCIETE")]),
            Ecartees = EcartsDeListe.Ecarter("R_CODEDUREES_", (EcartsDeListe.AncienCode, "ISO SYNONYME"), (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT")),
        },
        MotifNonInscrit = new("TYPE_NON_INSCRIT", "MotifNonInscrit", "R_TYPENONINS_VALEUR",
        [
            ("R_TYPENONINS_VALEUR", "Code"), ("R_TYPENONINS_LIBELLE_ECRAN", "Libelle"), ("R_TYPENONINS_ABREGE_EDIT", "LibelleAbrege"), ("R_TYPENONINS_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_TYPENONINS_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPENONINS_UTILISABLE_SAISIE", "EstActif"),
        ])
        {
            EstListe = true,
            HorsListe = new([new("NON_INSCRIT", "NINSC_TYPE_NON_INSCRIT")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPENONINS_", (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL"), (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT")),
        };

    private static readonly Registre.Table
        Moral = new("INSCRIT_PM", "InscritMoral", "INSPM_ID_INSPM",
        [
            ("INSPM_ID_INSPM", "IdInscrit"), ("INSPM_ID_DSRCS", "IdDossier"), ("INSPM_DENOMINATION_USAGE", "Denomination"),
            ("INSPM_DENOMINATION_STATUT", "DenominationStatuts"), ("INSPM_DENOMINATION_ABREGEE", "DenominationAbregee"), ("INSPM_SIGLE", "Sigle"),
            ("INSPM_NOM_COMMERCIAL", "NomCommercial"), ("INSPM_ENSEIGNE_GENERALE", "Enseigne"), ("INSPM_FORME_JURIDIQUE_UTI", "FormeJuridique"),
            ("INSPM_NATIONALITE", "Nationalite"), ("INSPM_NATIONALITE_2", "SecondeNationalite"), ("INSPM_ASSOCIE_UNIQUE", "EstAssocieUnique"),
            ("INSPM_ABSENCE_DUREE", "EstSansDuree"), ("INSPM_DUREE", "Duree"), ("INSPM_CODE_DUREE_SOCIETE", "DureeSociete"),
            ("INSPM_EXPIRATION_PM", "DateExpiration"), ("INSPM_CLOTURE_STATUTAIRE", "ClotureStatutaire"), ("INSPM_DELAI_TENUE_AGO", "DelaiAssemblee"),
            ("INSPM_DISSOLUTION", "EstDissoute"), ("INSPM_DATE_DISSOLUTION", "DateDissolution"), ("INSPM_DATE_FORMALITE_DISSOLUTION", "DateFormaliteDissolution"),
            ("INSPM_DATE_EXPIRATION_PRORO_DISS", "DateFinProrogation"), ("INSPM_JOURNAL_ANNONCES", "JournalAnnonces"),
            ("INSPM_DISSO_JAL_DATE", "DateAnnonceDissolution"), ("INSPM_LIEU_LIQUIDATION_CFE", "LieuLiquidation"), ("INSPM_ID_ADRBS", "IdAdresseLiquidation"),
            ("INSPM_DATE_LIQ", "DateLiquidation"), ("INSPM_DATE_TUPA", "DateTransfertPatrimoine"), ("INSPM_DENOMINATION_USAGE_ANC", "AncienneDenomination"),
            ("INSPM_SIGLE_ANC", "AncienSigle"), ("INSPM_AMBULANT_CESSATION", "EstAmbulantCessation"), ("INSPM_PRESENCE_SALARIE_RAD_NON", "EstRadieeSansSalarie"),
            ("INSPM_PRESENCE_SALARIE_RAD_OUI", "EstRadieeAvecSalarie"), ("INSPM_BODACC_PUBLIER", "PublicationBodacc"), ("INSPM_CARENCE_DIRI", "EstSansDirigeant"),
            ("INSPM_ECO_SOCI_SOLI", "EstEconomieSociale"), ("INSPM_SOCI_COTEE", "EstCotee"), ("INSPM_SOCI_A_MISSION", "EstMission"),
            ("INSPM_SOCI_A_MISSION_DATE_EFFET", "DateEffetMission"), ("INSPM_CHOIX_STATUTS", "ChoixStatuts"), ("INSPM_STATUT_LEGAL", "StatutLegal"),
            ("INSPM_NUMRNA", "NumeroRna")
        ])
        {
            // Pour une requete de la V3 jouee dans une base RIG v2 (DossierDca.Sql) : la vue y est INSCRIT_PM et son CAPITAL.
            Jointure = JointureCapital,
            Complements = [Montant("VARIABLE", "EstCapitalVariable"), Montant("MONTANT", "MontantCapital"), Montant("MONNAIE", "MonnaieCapital"), Montant("MINIMUM_STATUTAIRE", "CapitalMinimum"),
                Montant("MAXIMUM_STATUTAIRE", "CapitalMaximum"), Montant("DATE_EFFET", "DateEffetCapital")],
        },
        Physique = new("INSCRIT_PP", "InscritPhysique", "INSPP_ID_INSPP",
        [
            ("INSPP_ID_INSPP", "IdInscrit"), ("INSPP_ID_DSRCS", "IdDossier"), ("INSPP_ID_ADRBS", "IdAdresseDomicile"), ("INSPP_CIVILITE", "Civilite"),
            ("INSPP_PATRONYME", "Patronyme"), ("INSPP_PRENOMS_ETAT_CIVIL", "Prenoms"), ("INSPP_NOM_USAGE", "NomUsage"), ("INSPP_PRENOM_USAGE", "Prenom"),
            ("INSPP_PSEUDONYME", "Pseudonyme"), ("INSPP_PRENOM_PSEUDO", "PrenomPseudonyme"), ("INSPP_SURNOM", "Surnom"), ("INSPP_DATE_NAISSANCE", "DateNaissance"),
            ("INSPP_DATE_NAISSANCE_NC", "NaissanceNonControlee"), ("INSPP_LIEU_NAISSANCE", "LieuNaissance"), ("INSPP_DEPARTEMENT_NAISS", "DepartementNaissance"),
            ("INSPP_ARROND_NAISSANCE", "ArrondissementNaissance"), ("INSPP_PAYS", "PaysNaissance"), ("INSPP_NATIONALITE", "Nationalite"),
            ("INSPP_NOM_COMMERCIAL", "NomCommercial"), ("INSPP_ENSEIGNE_GENERALE", "Enseigne"), ("INSPP_CONJOINT_COLLABO", "EstConjointCollaborateur"),
            ("INSPP_CONJOINT_SALARIE", "EstConjointSalarie"), ("INSPP_TUTELLE", "EstSousTutelle"), ("INSPP_CURATELLE", "EstSousCuratelle"),
            ("INSPP_FORAIN", "EstForain"), ("INSPP_CESS_DECES", "EstCessationDeces"), ("INSPP_DATE_CES_EMPLOI_SALARIE", "DateFinEmploi"),
            ("INSPP_CODE_INSAISISSABILITE", "CodeInsaisissabilite"), ("INSPP_LIEU_INSAISISSABILITE", "LieuInsaisissabilite"),
            ("INSPP_INSAI_RESIDENCE_PCP", "InsaisissabiliteResidence"), ("INSPP_INSAI_RESIDENCE_PCP_LIEU", "LieuInsaisissabiliteResidence"),
            ("INSPP_INSAI_AUTRES_BIENS_RENON_LIEU", "LieuRenonciationAutresBiens")
        ]),
        // Le capital est sur la societe : meme vue. Une societe qui n'en a pas declare n'a pas de ligne CAPITAL.
        Capital = new("CAPITAL", "InscritMoral", "CPTL_ID_CPTL",
        [
            ("CPTL_ID_CPTL", "IdInscrit"), ("CPTL_ID_INSPM", "IdInscrit"), ("CPTL_MONNAIE", "MonnaieCapital"), ("CPTL_MONTANT", "MontantCapital"), ("CPTL_VARIABLE", "EstCapitalVariable"),
            ("CPTL_MINIMUM_STATUTAIRE", "CapitalMinimum"), ("CPTL_MAXIMUM_STATUTAIRE", "CapitalMaximum"), ("CPTL_DATE_EFFET", "DateEffetCapital"),
        ]) { Filtre = "f.EstCapitalVariable IS NOT NULL" },
        Insaisissabilite = new("INSAISISSABILITE", "Insaisissabilite", "INSAI_ID_INSAI",
            [("INSAI_ID_INSAI", "Id"), ("INSAI_ID_INSPP", "IdDossier"), ("INSAI_LIEU_PUBLI", "LieuPublication")]),
        NonInscrit = new("NON_INSCRIT", "NonInscrit", "NINSC_ID_NINSC",
        [
            ("NINSC_ID_NINSC", "Id"), ("NINSC_ID_RPRTR", "IdIdentite"), ("NINSC_NUM_NON_INSCRIT", "Numero"), ("NINSC_NUM_SIREN", "Siren"), ("NINSC_TYPE_RCS", "TypeRcs"),
            ("NINSC_TYPE_NON_INSCRIT", "MotifNonInscrit"), ("NINSC_PRINCIPAL", "EstPrincipal"), ("NINSC_DATE_RADIATION", "DateRadiation"), ("NINSC_DATE_MAJ", "ModifieLe"),
            ("NINSC_PM", "EstMorale"), ("NINSC_ID_ADRBS", "IdAdresse"), ("NINSC_CIVILITE", "Civilite"), ("NINSC_DENOMINATION", "Denomination"), ("NINSC_SIGLE", "Sigle"),
            ("NINSC_FORME_JURIDIQUE_UTI", "FormeJuridique"), ("NINSC_NOM_COMMERCIAL", "NomCommercial"), ("NINSC_ENSEIGNE_GENERALE", "Enseigne"), ("NINSC_PATRONYME", "Patronyme"),
            ("NINSC_NOM_USAGE", "NomUsage"), ("NINSC_PRENOMS", "Prenoms"), ("NINSC_DATE_NAISSANCE", "DateNaissance"), ("NINSC_DATE_NAISSANCE_NC", "NaissanceNonControlee"),
            ("NINSC_LIEU_NAISSANCE", "LieuNaissance"), ("NINSC_DEPARTEMENT_NAISS", "DepartementNaissance"), ("NINSC_ARROND_NAISSANCE", "ArrondissementNaissance"),
            ("NINSC_PAYS", "PaysNaissance"), ("NINSC_NATIONALITE", "Nationalite"), ("NINSC_MONTANT", "MontantCapital"), ("NINSC_MONNAIE", "MonnaieCapital"),
            ("NINSC_CODE_GREFFE", "CodeGreffe"),
        ]);

    public static readonly Registre.Table[] Tables = [DureeSociete, MotifNonInscrit, Moral, Physique, Capital, Insaisissabilite, NonInscrit];
}

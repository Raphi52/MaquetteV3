namespace RigV3.Serveur.Import;

/// <summary>
/// LES NON-INSCRITS (lot 26 du plan-ed72ac5b, 23/12/2026) : NON_INSCRIT rejoint rcs.Dossier, Genre = « NonInscrit ». Base/migrations/RCS-007_non-inscrits.sql ;
/// modele-cible.md § 4.1 ; explique : docs/reconstruction/modele-v3/personnes.md.
///
/// Son dossier prend un identifiant NEUF : RIG v2 numerotait dossiers et non-inscrits chacun de son cote, les deux series se recouvrent. Le numero de la V2 reste dans IdV2, et
/// rcs.Dossier.NumeroNonInscrit le donne aux tables de RIG v2 qui le visent encore. Sa personne est celle de sa fiche ENTREPRISE (NINSC_ID_RPRTR, toujours la) ; ce que
/// NON_INSCRIT disait de lui est une identite de plus de cette personne, comme pour un inscrit (<see cref="ReglesInscrits"/>).
///
/// Mesure sur RIG_DEV entier le 23/12/2026 (lecture seule) : 36 425 non-inscrits, 8 019 morales, une fiche ENTREPRISE chacun, aucun lien casse, aucun numero en double ; 153 sans nom.
/// </summary>
public sealed class ReglesNonInscrits : IReglesImport
{
    private const string V2 = "NON_INSCRIT", Cle = "NINSC_ID_NINSC";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables => [Inscrits.MotifNonInscrit.Regle(), Personne, Identites, Dossiers, Morales, Physiques];

    private static TableImport Personne => ReglesPersonnes.Regle("rcs.Personne", V2, new OrigineV2(V2, Cle, [new("", "Nature", Conversion.Constante("Morale"))])
    {
        EstComplement = true,
        Reunions = [new($"SELECT nin.{Cle}, {ReglesPersonnes.PersonneDe("nin.NINSC_ID_RPRTR")} FROM dbo.{V2} AS nin {ReglesPersonnes.JointurePersonne("nin.NINSC_ID_RPRTR")}",
                        "la personne de sa fiche ENTREPRISE") { TableV2Gardee = "ENTREPRISE" }],
    });

    private static TableImport Identites => ReglesPersonnes.Regle("rcs.Identite", V2, new OrigineV2(V2, Cle,
        [
            new(Cle, "IdPersonne"), new("", "EstCourante", new Conversion("le nom courant est celui de sa fiche ENTREPRISE", "CAST(0 AS bit)")), new("NINSC_ID_ADRBS", "IdAdresse"),
            new("NINSC_CIVILITE", "Civilite", Conversion.VideEnNull), new("NINSC_DENOMINATION", "Denomination"), new("NINSC_SIGLE", "Sigle"),
            new("NINSC_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("NINSC_NOM_COMMERCIAL", "NomCommercial"), new("NINSC_ENSEIGNE_GENERALE", "Enseigne"),
            new("NINSC_PATRONYME", "Patronyme"), new("NINSC_PRENOMS", "Prenoms"), new("NINSC_NOM_USAGE", "NomUsage"), new("NINSC_DATE_NAISSANCE", "DateNaissance"),
            new("NINSC_DATE_NAISSANCE_NC", "NaissanceNonControlee"), new("NINSC_LIEU_NAISSANCE", "LieuNaissance"), new("NINSC_DEPARTEMENT_NAISS", "DepartementNaissance"),
            new("NINSC_ARROND_NAISSANCE", "ArrondissementNaissance"), new("NINSC_PAYS", "PaysNaissance", Conversion.VideEnNull), new("NINSC_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ]) { EstComplement = true },
        ("IdPersonne", V2), ("IdAdresse", "ADRESSE_BASE"), ("Civilite", null), ("FormeJuridique", null), ("PaysNaissance", null), ("Nationalite", null));

    private static TableImport Dossiers => ReglesPersonnes.Regle("rcs.Dossier", V2, new OrigineV2(V2, Cle,
        [
            new("", "Genre", Conversion.Constante("NonInscrit")), new("NINSC_ID_RPRTR", "IdIdentite"), new("NINSC_NUM_NON_INSCRIT", "NumeroGestion"),
            new("NINSC_NUM_SIREN", "Siren", Conversion.VideEnNull), new("NINSC_TYPE_RCS", "TypeRcs", Conversion.VideEnNull),
            new("NINSC_TYPE_NON_INSCRIT", "MotifNonInscrit", Conversion.VideEnNull), new("NINSC_PRINCIPAL", "EstPrincipal"),
            new("NINSC_NUM_GESTION_VAX", "NumeroAnterieur", Conversion.VideEnNull), new("NINSC_DATE_RADIATION", "DateRadiation"), new("NINSC_DATE_MAJ", "ModifieLe"),
            new("NINSC_DATE_MAJ_INFOG", "DateMajInfogreffe"), new("NINSC_DATE_MAJ_INTERG", "DateMajIntergreffe"),
            new("NINSC_CODE_GREFFE", "CodeGreffe", Conversion.VideEnNull),
        ])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("NINSC_",
                ("societe ou personne physique : la table qui prolonge le dossier le dit (rcs.DossierMorale, rcs.DossierPhysique)", "PM"),
                ("etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit", "ETAT_INFO"),
                ("etat du dossier dans un logiciel d'avant RIG v2, qu'aucun ecran de la V3 ne lit", "ETAT_VAX"),
                ("compteur technique des mises a jour de RIG v2, sans lecteur : 12 lignes", "COMPTEUR_MAJ"),
                ("texte libre : 11 lignes sur 36 425, qu'aucun ecran de la V3 ne lit", "TEXTE"),
                ("situation (marie, veuf...) : 59 lignes, qu'aucun ecran de la V3 ne lit", "CODE_SITUATION"),
                ("oui/non du registre des metiers, faux partout, qu'aucun ecran de la V3 ne lit", "INSCRIT_REGISTRE_METIER"),
                ("etablissement secondaire d'un non-inscrit : ecrit par RIG v2, lu par aucun ecran de la V3", "NI_SECONDAIRE")),
        },
        ("IdIdentite", "ENTREPRISE"), ("TypeRcs", null), ("MotifNonInscrit", null), ("CodeGreffe", null))
        with { Numeros = [new("NumeroGestion", $"SELECT NINSC_NUM_NON_INSCRIT FROM dbo.{V2}"), new("Siren", $"SELECT NULLIF(NINSC_NUM_SIREN, '') FROM dbo.{V2}")] };

    private static TableImport Morales => ReglesPersonnes.Regle("rcs.DossierMorale", V2, new OrigineV2(V2, Cle,
        [
            new(Cle, "IdDossier"), new(Cle, "IdIdentite"), new("NINSC_MONTANT", "MontantCapital"), new("NINSC_MONNAIE", "MonnaieCapital", Conversion.VideEnNull),
            new("", "EstCapitalVariable", new Conversion("un capital declare, dont RIG v2 ne disait pas s'il varie", "CAST(CASE WHEN NINSC_MONTANT IS NOT NULL THEN 0 END AS bit)")),
        ]) { EstComplement = true, Filtre = "NINSC_PM = 1" }, ("IdDossier", V2), ("IdIdentite", V2), ("MonnaieCapital", null))
        with
        {
            // RIG v2 n'avait ni minimum ni maximum pour un non-inscrit : aucun montant, controle comme les autres.
            Sommes = [new("MontantCapital", $"SELECT SUM(NINSC_MONTANT) FROM dbo.{V2} WHERE NINSC_PM = 1"), new("CapitalMinimum", AucunMontant), new("CapitalMaximum", AucunMontant)],
        };

    private const string AucunMontant = "SELECT CAST(NULL AS decimal(19,4))";

    private static TableImport Physiques => ReglesPersonnes.Regle("rcs.DossierPhysique", V2, new OrigineV2(V2, Cle, [new(Cle, "IdDossier"), new(Cle, "IdIdentite")])
        { EstComplement = true, Filtre = "NINSC_PM = 0" }, ("IdDossier", V2), ("IdIdentite", V2));
}

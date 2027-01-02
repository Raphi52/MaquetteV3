namespace RigV3.Serveur.Import;

/// <summary>
/// LES SURETES (lot 28 du plan-ed72ac5b, 25/12/2026) : l'inscription et sa creance, qui y est partie, ce qui est donne en garantie, ses passages au registre, ses actes, l'etat d'endettement.
/// Base/migrations/RCS-013_suretes.sql ; modele-cible.md § 4.5 ; explique : docs/reconstruction/modele-v3/registre.md § 11.
///
/// QUI EST QUI. Chaque partie a son nom a elle (une identite qui n'est pas le nom courant de sa personne) : celui du jour de l'inscription. Sa personne est celle que RIG v2 nomme : l'entreprise
/// d'un debiteur (DBEND_ID_RPRTR, 265 185 sur 265 186), l'entree du repertoire d'un creancier (CREND_ID_CRRPR, 150 314 sur 261 761). Sinon, une entreprise de meme SIREN valide ET de meme nom ;
/// sinon la sienne. Jamais une ressemblance.
///
/// UN PASSAGE AU REGISTRE garde le numero de sa formalite (FORMALITE_ENDETTEMENT) : une demande la vise. Une mention ou une radiation qui n'en a pas (6 784 et 6 427, d'avant 2016) a sa ligne aussi,
/// sans date de formalite.
///
/// Mesure sur RIG_DEV entier le 25/12/2026 (lecture seule) : 258 707 inscriptions, dont 193 710 avec une creance, et 3 012 creances d'aucune inscription ; aucun lien casse, aucun code hors liste
/// sauf 187 formes juridiques ; une societe emettrice au plus par inscription (son SIREN), ecrite plusieurs fois pour 75 d'entre elles.
/// </summary>
public sealed class ReglesSuretes : IReglesImport
{
    private const string
        Inscription = "INSCRIPTION", CleInscription = "INEDT_ID_INSCR", Debiteur = "DEBITEUR_END", CleDebiteur = "DBEND_ID_DBEND", Creancier = "CREANCIER", CleCreancier = "CREND_ID_CREND",
        Repertoire = "CREANCIER_REPERTO", CleRepertoire = "CRRPR_ID_CRRPR", Acteur = "ACTEUR_INSCRIPTION", CleActeur = "ACTINS_ID_ACTINS", Emettrice = "EMETTRICE", CleEmettrice = "EMTTC_ID_EMTTR",
        Parts = "PARTS_NANTIES", CleParts = "PRTNA_ID_PRTNA", Formalite = "FORMALITE_ENDETTEMENT", Mention = "MENTION_MARGINALE", CleMention = "MNMRG_ID_MNMRG", Radiation = "RADIATION_TOTALE",
        CleRadiation = "RDTTL_ID_RDTTL", Appui = "CONTRAT_APPUI", CleAppui = "COAPP_ID_COAPP", Copropriete = "COPROPRIETE_BATEAU", CleCopropriete = "COPBT_ID_COPBT",
        Saisie = "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit",
        Envoi = "envoi a un partenaire (Infogreffe, intergreffe) : edi.Transmission le reprend de la V2 (lot 24)",
        Fichier = "suivi du fichier numerise : doc.Document le reprend de la V2 (lot 9)";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        .. Suretes.Listes.Select(l => l.Regle()), Reglages, ActesAdmis, PiecesParForme,
        Navires, PersonnesCoproprietaires, IdentitesCoproprietaires, Coproprietes, LesSuretes,
        PersonnesDebitrices, IdentitesDebitrices, Debiteurs, PersonnesDuRepertoire, IdentitesDuRepertoire, EntreesDuRepertoire, PersonnesCreancieres, IdentitesCreancieres, Creanciers,
        PersonnesActrices, IdentitesActrices, Acteurs, PersonnesEmettrices, IdentitesEmettrices, Emettrices,
        Biens, PersonnesNanties, IdentitesNanties, LesParts, Formalites, MentionsSansFormalite, RadiationsSansFormalite, Actes, Commandes,
        PersonnesDAppui, IdentitesDAppui, Appuis,
    ];

    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression));

    private static readonly Conversion SansFiche = new("connue par ce seul lien : hors de la recherche des entreprises", "CAST(0 AS bit)"), Non = new("sans reponse : non", "ISNULL({0}, 0)");

    // ------------------------------------------------------------------------------------------------ Les reglages et les regles du greffe

    private static TableImport Reglages => ReglesPersonnes.Regle("rcs.ReglageSurete", null, new OrigineV2("INSCRIPTION_PARAMETRE", "INEDTP_ID_INEDTP",
        [
            new("INEDTP_ID_INEDTP", "Id"), new("INEDTP_TYPE_INSCRIPTION", "TypeSurete", Conversion.VideEnNull), new("INEDTP_PARAM_NOM", "Nom"), new("INEDTP_PARAM_VALEUR", "Valeur"),
            new("INEDTP_PARAM_DATE_ACTIVATION", "DateActivation"),
        ]) { ColonnesEcartees = EcartsDeListe.Ecarter("INEDTP_PARAM_", ("ce que le reglage veut dire, pour l'ecran de parametrage de RIG v2 : la V3 le sait par son nom", "LIBELLE DESCRIPTION")) },
        ("TypeSurete", null));

    private static readonly Conversion Admis = new("« 1 » : admis", "CAST(CASE WHEN {0} = '1' THEN 1 ELSE 0 END AS bit)");

    private static TableImport ActesAdmis => ReglesPersonnes.Regle("rcs.ActeParTypeSurete", null, new OrigineV2("COMPATIBILITE_TYPEINS_ACTEEND", "CPBTA_ID_CPBTA",
        [
            new("CPBTA_ID_CPBTA", "Id"), new("CPBTA_TYPE_INSCRIPTION", "TypeSurete"), new("CPBTA_CODE_ACTE_ENDETTEMENT", "TypeActe"), new("CPBTA_COMPATIBLE_INS", "EstAdmisInscription", Admis),
            new("CPBTA_COMPATIBLE_RAD", "EstAdmisRadiation", Admis), new("CPBTA_COMPATIBLE_AUTEUR", "EstAuteurObligatoire"),
        ]), ("TypeSurete", null), ("TypeActe", null));

    private static TableImport PiecesParForme => ReglesPersonnes.Regle("rcs.PieceParForme", null, new OrigineV2("COMPATIBILITE_FJUR_PIECE", "CPBFP_ID_CPBFP",
        [
            new("CPBFP_ID_CPBFP", "Id"), new("CODE_FORME_JURIDIQUE", "FormeJuridique"), new("CODE_ABREGE_PIECE", "TypeActe"), new("NUM_ORDRE", "Ordre"), new("COMPATIBLE_DCA", "Exigence"),
        ]), ("FormeJuridique", null), ("TypeActe", null));

    // ------------------------------------------------------------------------------------------------ Qui est qui

    /// <summary>La personne d'une societe nommee par son SIREN et son nom : l'entreprise du greffe, sinon la societe dirigeante, qui portent les deux (<see cref="ReglesDirigeants"/>).</summary>
    /// <param name="societes">SELECT (Id, Siren, Nom), un par ligne V2 a rapprocher.</param>
    internal static Reunion[] MemeSociete(string societes) =>
    [
        new($"SELECT c.Id AS IdReunie, elx.Id AS IdGardee FROM ({societes}) AS c JOIN ({ReglesPersonnes.Elues}) AS elx ON elx.Siren = c.Siren JOIN dbo.ENTREPRISE AS enx ON enx.ENTRP_ID_RPRTR = elx.Id " +
            $"WHERE enx.ENTRP_CIVILITE = 'PM' AND {ReglesDirigeants.MemeNom("enx.ENTRP_DESIGNATION", "c.Nom")}", "le SIREN valide et le nom d'une entreprise du greffe") { TableV2Gardee = "ENTREPRISE" },
        new($"SELECT c.Id AS IdReunie, pre.Id AS IdGardee FROM ({societes}) AS c JOIN ({ReglesDirigeants.Premieres}) AS pre ON pre.Siren = c.Siren JOIN dbo.DIRIGEANT_PM AS pmg ON pmg.DRGPM_ID_DRGNT = pre.Id " +
            $"WHERE {ReglesDirigeants.MemeNom("pmg.DRGPM_DENOMINATION_USAGE", "c.Nom")}", "le SIREN valide et le nom d'une societe dirigeante") { TableV2Gardee = "DIRIGEANT" },
    ];

    internal static string SelonCivilite(string colonne) => $"CASE WHEN {colonne} IN ('MR', 'MME', 'MLLE', 'ME') THEN N'Physique' ELSE N'Morale' END";

    /// <summary>La personne que nomme une ligne V2 : reunie a une autre (<paramref name="connues"/>), sinon la sienne.</summary>
    internal static TableImport Personne(string source, string cle, string nature, Reunion[] connues, LignesEcartees[]? ecartees = null, string? jointure = null)
        => ReglesPersonnes.Regle("rcs.Personne", source, new OrigineV2(source, cle, [De("Nature", "une personne physique, d'apres sa civilite ; sinon une societe", nature), new("", "EstEntreprise", SansFiche)])
            { EstComplement = true, Reunions = connues, Ecartees = ecartees ?? [], Jointure = jointure });

    /// <summary>Son nom, a la date de la ligne. Le nom courant de sa personne, si elle n'en a pas d'autre.</summary>
    internal static TableImport Identite(string source, string cle, ColonneReprise[] nom, Reunion[] connues, LignesEcartees[]? ecartees = null, string? jointure = null, bool complement = true)
    {
        var jointures = string.Join(" ", new[] { jointure, connues.Length == 0 ? null : $"LEFT JOIN ({string.Join(" UNION ALL ", connues.Select(r => r.SourceV2))}) AS reu ON reu.IdReunie = {cle}" }.Where(j => j is not null));
        string[] codes = ["Civilite", "FormeJuridique", "PaysNaissance", "Nationalite"];
        return ReglesPersonnes.Regle("rcs.Identite", source, new OrigineV2(source, cle,
            [
                new(cle, "IdPersonne"), De("EstCourante", "le nom courant de sa personne, sauf si elle en a deja un",
                                           connues.Length == 0 ? "CAST(1 AS bit)" : "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)"), .. nom,
            ]) { EstComplement = complement, Ecartees = ecartees ?? [], Jointure = jointures.Length == 0 ? null : jointures },
            [("IdPersonne", source), .. codes.Where(c => nom.Any(n => n.V3 == c)).Select(c => (c, (string?)null))]);
    }

    // ------------------------------------------------------------------------------------------------ Le navire

    private static TableImport Navires => ReglesPersonnes.Regle("rcs.Navire", null, new OrigineV2("BATEAU", "BTEAU_ID_BTEAU",
        [
            new("BTEAU_ID_BTEAU", "Id"), new("BTEAU_IS_NAVIRE", "EstNavire"), new("BTEAU_IS_LAST", "EstDerniere"), new("BTEAU_NOM", "Nom"), new("BTEAU_ABREGE", "Abrege"),
            new("BTEAU_NUM_ENREGISTREMENT", "NumeroEnregistrement"), new("BTEAU_NUM_MATRICULE_DOUANE", "NumeroMatriculeDouane"), new("BTEAU_NUM_OMI", "NumeroOmi"), new("BTEAU_NUM_CIN_HIN_WIN", "NumeroCoque"),
            new("BTEAU_DATE_IMMAT", "DateImmatriculation"), new("BTEAU_LIEU_IMMAT", "LieuImmatriculation"), new("BTEAU_PORT", "Port"), new("BTEAU_REGISTRE", "Registre"),
            new("BTEAU_DOMAINE_COMMERCE", "DomaineCommerce", Conversion.VideEnNull), new("BTEAU_LONGUEUR", "Longueur", Conversion.EnType("decimal(18, 6)")), new("BTEAU_JAUGE", "Jauge", Conversion.EnType("decimal(18, 6)")),
            new("BTEAU_NATIONALITE", "Nationalite"), new("BTEAU_NOM_GARDIEN", "NomGardien"), new("BTEAU_PROPRIETAIRE", "Proprietaire"), new("BTEAU_HISTORIQUE", "Historique"),
        ])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("BTEAU_API_",
                ("reponse brute du registre national des navires et ce que RIG v2 en a relu : elle se redemande", "ID_UTLST DATE_APPEL URL JSON DATA_ERREURS IS_DATA_MODIF")),
        });

    private static TableImport PersonnesCoproprietaires => Personne(Copropriete, CleCopropriete, "CASE WHEN COPBT_RAISON_SOCIALE <> '' THEN N'Morale' ELSE N'Physique' END", []);

    private static TableImport IdentitesCoproprietaires => Identite(Copropriete, CleCopropriete,
        [
            new("COPBT_CIVILITE", "Civilite", Conversion.VideEnNull), new("COPBT_NOM", "Patronyme"), new("COPBT_NOM_USAGE", "NomUsage"), new("COPBT_PRENOM", "Prenoms"),
            new("COPBT_RAISON_SOCIALE", "Denomination"), new("COPBT_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("COPBT_NATIONALITE", "Nationalite", Conversion.VideEnNull),
            new("COPBT_SIRET", "SirenDeclare", new Conversion("le SIREN, ses neuf premiers chiffres", "LEFT({0}, 9)")),
        ], []);

    private static TableImport Coproprietes => ReglesPersonnes.Regle("rcs.CoproprieteNavire", null, new OrigineV2(Copropriete, CleCopropriete,
        [
            new(CleCopropriete, "Id"), new("COPBT_ID_BTEAU", "IdNavire"), De("IdIdentite", "son nom : l'identite de meme numero V2", CleCopropriete), new("COPBT_ID_ADRBS", "IdAdresse"),
            new("COPBT_PART", "Part"), new("COPBT_GERANT", "EstGerant"), new("COPBT_DATE_DEB", "DateDebut"),
        ]), ("IdNavire", null), ("IdIdentite", Copropriete), ("IdAdresse", "ADRESSE_BASE"));

    // ------------------------------------------------------------------------------------------------ L'inscription, sa creance, ses clauses de warrant

    private const string CreanceV2 = "CREANCE_END", WarrantV2 = "WARRANT";

    private static ColonneReprise Creance(string v2, string v3) => De(v3, "sa creance (CREANCE_END)", $"cnd.CNEND_{v2}");
    private static ColonneReprise CaseCreance(string v2, string v3) => De(v3, "une case de sa creance (CREANCE_END) ; sans creance : non", $"ISNULL(cnd.CNEND_{v2}, 0)");
    /// <summary>CNEND_DEPLACABLE_CHOSES_FONGIBLES n'existe que dans les bases de RIG v2 a jour de decembre 2026 (REC-014) : la copie de developpement du 01/12 ne l'a pas. Une colonne absente se
    /// lit a zero : dans la sous-requete, SQL Server prend celle de la table si elle y est, sinon celle de la ligne qui l'entoure.</summary>
    private const string DeplacableOuNon = $"OUTER APPLY (SELECT (SELECT CNEND_DEPLACABLE_CHOSES_FONGIBLES FROM dbo.{CreanceV2} AS cnx WHERE cnx.CNEND_ID_CNEND = INEDT_ID_CNEND) AS CNEND_DEPLACABLE_CHOSES_FONGIBLES " +
        "FROM (SELECT CAST(0 AS bit) AS CNEND_DEPLACABLE_CHOSES_FONGIBLES) AS sinon) AS dpl";
    private static ColonneReprise Warrant(string v2, string v3) => De(v3, "ses clauses de warrant (WARRANT)", $"war.WARRAN_{v2}");
    private static ColonneReprise CaseWarrant(string v2, string v3) => De(v3, "une clause de warrant (WARRANT) ; sans warrant : non", $"ISNULL(war.WARRAN_{v2}, 0)");

    private static TableImport LesSuretes => ReglesPersonnes.Regle("rcs.Surete", null, new OrigineV2(Inscription, CleInscription,
        [
            new(CleInscription, "Id"), new("INEDT_TYPE_INSCRIPTION", "TypeSurete"), new("INEDT_NUM_INSCRIPTION", "NumeroInscription"), new("INEDT_NUM_REGISTRE", "NumeroRegistre"),
            new("INEDT_ID_INSCR_INSCRIPTION_PRE", "IdSuretePrecedente"), new("INEDT_ID_BTEAU", "IdNavire"), new("INEDT_DATE_INSCRIPTION", "DateInscription"), new("INEDT_DATE_EFFET", "DateEffet"),
            new("INEDT_DATE_PEREMPTION", "DatePeremption"), new("INEDT_DATE_DIFFUSION", "DateDiffusion"), new("INEDT_RENOUVELABLE", "EstRenouvelable"), new("INEDT_PAR_TRANSFERT", "EstParTransfert"),
            new("INEDT_DATE_MAJ", "ModifieeLe"),
            Creance("LIQUIDE_EVALUEE", "EstLiquide"), Creance("MONTANT_TOTAL", "MontantTotal"), Creance("MONTANT_PRINCIPAL", "MontantPrincipal"), Creance("MONTANT_ACCESSOIRES", "MontantAccessoires"),
            De("Monnaie", "sa creance (CREANCE_END) ; vide : aucune", "NULLIF(cnd.CNEND_MONNAIE, '')"), Creance("TAUX_INTERET", "TauxInteret"), Creance("DATE_EXPIRATION", "DateExpiration"),
            Creance("DATE_ECHEANCE", "DateEcheance"), Creance("DUREE", "Duree"), CaseCreance("SAUF_MEMOIRE", "EstSaufMemoire"), Creance("CREANCES_FUTURES", "CreancesFutures"),
            CaseCreance("ARTICLE_244", "AvecArticle244"), CaseCreance("DISPOSITIONS_PARTICULIERES", "AvecDispositionsParticulieres"), CaseCreance("ALIENABLE_CHOSES_FONGIBLES", "SontChosesAlienables"),
            De("SontChosesDeplacables", "une case de sa creance (CREANCE_END) ; sans creance : non", "ISNULL(dpl.CNEND_DEPLACABLE_CHOSES_FONGIBLES, 0)"), CaseCreance("ALIENABLE_PARTS_SOCIALES", "SontPartsAlienables"), CaseCreance("ACTION_RESOLUTOIRE", "AvecActionResolutoire"),
            CaseCreance("PACTE_COMMISSOIRE", "AvecPacteCommissoire"), CaseCreance("MARQUE_BREVET_DESSIN_MODELE", "AvecProprieteIndustrielle"),
            Warrant("IS_AVIS", "EstProprietaireAvise"), CaseWarrant("DISPENSE_A_ESCOMPTE", "EstDispenseEscompteur"),
            De("QualiteDebiteur", "ses clauses de warrant (WARRANT)", "NULLIF(RTRIM(war.WARRAN_QUALITE_DEBITEUR), '')"), Warrant("DATE_ENVOI_LRAR", "DateEnvoiRecommande"),
            Warrant("DATE_OPPOSITION", "DateOpposition"), CaseWarrant("NUM_ORDRE_ATTRIB", "AvecNumeroOrdre"), CaseWarrant("ACCEPTATION_GARDE", "EstGardeAcceptee"),
            CaseWarrant("INTERDICTION_ALIENER", "EstAlienationInterdite"), CaseWarrant("IS_TRANSFERT", "EstWarrantTransfere"), Warrant("NUM_INITIAL", "NumeroInitial"), Warrant("DATE_INITIAL", "DateInitiale"),
            Warrant("LIEU_INITIAL", "LieuInitial"),
        ])
        {
            Jointure = $"LEFT JOIN dbo.{CreanceV2} AS cnd ON cnd.CNEND_ID_CNEND = INEDT_ID_CNEND LEFT JOIN dbo.{WarrantV2} AS war ON war.WARRAN_ID_INSCR = INEDT_ID_INSCR {DeplacableOuNon}",
            Jointes =
            [
                new(CreanceV2, "CNEND_ID_CNEND", "CNEND_ID_CNEND = INEDT_ID_CNEND") { Seules = new("1 = 1", "creance d'une inscription que RIG v2 a effacee : aucune ne la vise") },
                new(WarrantV2, "WARRAN_ID_WARRAN", "WARRAN_ID_INSCR = INEDT_ID_INSCR"),
            ],
            ColonnesEcartees = EcartsDeListe.Ecarter("INEDT_",
                ("sa creance est sur la meme ligne, le numero n'a plus d'objet", "ID_CNEND"), (Saisie, "ETAT_INFO"), (Envoi, "ETAT_VAX DATE_MAJ_INFOG DATE_MAJ_INTERG"),
                ("son envoi du soir a Experian : rcs.EnvoiExperian le porte (ReglesExperian.cs)", "ETAT_TRANSMISSION DATE_MODIF_FLAG_TRANS")),
        },
        ("TypeSurete", null), ("IdSuretePrecedente", null), ("IdNavire", null), ("Monnaie", null))
        with
        {
            Numeros = [new("NumeroInscription", $"SELECT INEDT_NUM_INSCRIPTION FROM dbo.{Inscription}"), new("NumeroRegistre", $"SELECT INEDT_NUM_REGISTRE FROM dbo.{Inscription}")],
            Sommes = [.. new[] { ("MontantTotal", "MONTANT_TOTAL"), ("MontantPrincipal", "MONTANT_PRINCIPAL"), ("MontantAccessoires", "MONTANT_ACCESSOIRES") }
                .Select(m => new ControleColonne(m.Item1, $"SELECT SUM(CNEND_{m.Item2}) FROM dbo.{CreanceV2} WHERE CNEND_ID_CNEND IN (SELECT INEDT_ID_CNEND FROM dbo.{Inscription})"))],
        };

    // ------------------------------------------------------------------------------------------------ Le debiteur

    private static readonly Reunion SonEntreprise = new($"SELECT dbx.{CleDebiteur} AS IdReunie, {ReglesPersonnes.PersonneDe("dbx.DBEND_ID_RPRTR")} AS IdGardee FROM dbo.{Debiteur} AS dbx " +
        $"JOIN dbo.ENTREPRISE AS enx ON enx.ENTRP_ID_RPRTR = dbx.DBEND_ID_RPRTR {ReglesPersonnes.JointurePersonne("dbx.DBEND_ID_RPRTR")}", "l'entreprise que le debiteur nomme") { TableV2Gardee = "ENTREPRISE" };

    private static TableImport PersonnesDebitrices => Personne(Debiteur, CleDebiteur, SelonCivilite("DBEND_CIVILITE"), [SonEntreprise]);

    private static TableImport IdentitesDebitrices => Identite(Debiteur, CleDebiteur,
        [
            new("DBEND_CIVILITE", "Civilite", Conversion.VideEnNull), new("DBEND_DENOMINATION", "Denomination"), new("DBEND_PATRONYME", "Patronyme"), new("DBEND_PRENOMS", "Prenoms"),
            new("DBEND_SIGLE", "Sigle"), new("DBEND_ENSEIGNE", "Enseigne"), new("DBEND_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("DBEND_NUM_SIREN", "SirenDeclare"),
            new("DBEND_DATE_NAISSANCE", "DateNaissance"), new("DBEND_LIEU_NAISSANCE", "LieuNaissance"), new("DBEND_DEPARTEMENT_NAISS", "DepartementNaissance"),
            new("DBEND_ARROND_NAISSANCE", "ArrondissementNaissance"), new("DBEND_PAYS", "PaysNaissance", Conversion.VideEnNull), new("DBEND_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ], [SonEntreprise]);

    private static TableImport Debiteurs => ReglesPersonnes.Regle("rcs.PartieSurete", Debiteur, new OrigineV2(Debiteur, CleDebiteur,
        [
            new(CleDebiteur, "Id"), new("DBEND_ID_INSCR", "IdSurete"), new("", "Qualite", Conversion.Constante("Debiteur")), new("DBEND_NUM_ORDRE", "Ordre"),
            De("IdIdentite", "son nom : l'identite de meme numero V2", CleDebiteur), new("DBEND_ID_ADRBS", "IdAdresse"), new("DBEND_DESIGNATION", "Designation"),
            new("DBEND_NUM_MATRICULE_EMPLOYEUR", "MatriculeEmployeur"), new("DBEND_ID_COPBT", "IdCoproprieteNavire"), new("DBEND_CODE_GREFFE", "CodeGreffe"),
            // Ce qu'Experian en lit, et qu'aucun ecran ne montre (EDI-228).
            new("DBEND_ACTIVITE", "Activite"), new("DBEND_CODE_INSEE_NAISS", "CodeInseeNaissance"), new("DBEND_CODE_CHAMBRE_METIER", "ChambreMetiers"), new("DBEND_ID_ADRBS_DOMICILE", "IdAdresseDomicile"),
        ])
        {
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("DBEND_", ("son entreprise : c'est la personne de son nom", "ID_RPRTR"), ("la societe emettrice est une partie de l'inscription (Qualite = SocieteEmettrice)", "ID_EMTTR"),
                    ("le numero de son dossier, que sa personne donne (10 459 sur 265 186)", "NUM_GESTION"), ("faux partout (265 186 sur 265 186)", "DATE_NAISS_FORCEE"),
                    ("precision de l'ancien bordereau, qu'aucun ecran, etat ni envoi de la V3 ne lit : le conjoint (19), la situation (8)", "NOM_CONJOINT CODE_SITUATION")),
                ReglesPersonnes.SousAdresse("DBEND_ID_SSADR_X", "DBEND_ID_ADRBS"),
            ],
        },
        ("IdSurete", null), ("IdIdentite", Debiteur), ("IdAdresse", "ADRESSE_BASE"), ("IdCoproprieteNavire", null), ("IdAdresseDomicile", "ADRESSE_BASE"));

    // ------------------------------------------------------------------------------------------------ Le creancier

    /// <summary>L'entree du repertoire des creanciers habituels : une personne, que ses creances nomment. Son abrege, son greffe et son retrait : <see cref="EntreesDuRepertoire"/>.</summary>
    private static TableImport PersonnesDuRepertoire => Personne(Repertoire, CleRepertoire, SelonCivilite("CRRPR_CIVILITE"), []);

    private static TableImport IdentitesDuRepertoire
    {
        get
        {
            var regle = Identite(Repertoire, CleRepertoire,
                [
                    new("CRRPR_ID_ADRBS", "IdAdresse"), new("CRRPR_CIVILITE", "Civilite", Conversion.VideEnNull), new("CRRPR_NOM", "Denomination"), new("CRRPR_PRENOMS", "Prenoms"),
                    new("CRRPR_NOM_USAGE", "NomUsage"), new("CRRPR_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull),
                    new("CRRPR_NUM_SIREN", "SirenDeclare", new Conversion("sans les blancs de sa colonne de largeur fixe", "RTRIM({0})")),
                ], [], complement: false);
            return regle with
            {
                Origine = regle.Origine! with
                {
                    ColonnesEcartees =
                    [
                        .. EcartsDeListe.Ecarter("CRRPR_", ("champ que RIG v2 masque a l'agent (OPE_CREANREP.cs), vide dans les 1 085 entrees de RIG_DEV", "TEXTE_CREANCIER")),
                        ReglesPersonnes.SousAdresse("CRRPR_ID_SSADR_X", "CRRPR_ID_ADRBS"),
                    ],
                },
                Liens = [.. regle.Liens, new LienImport("IdAdresse", $"SELECT {CleRepertoire}, CRRPR_ID_ADRBS FROM dbo.{Repertoire}") { TableV2Visee = "ADRESSE_BASE" }],
            };
        }
    }

    /// <summary>L'entree elle-meme (RCS-218, lot 6 du plan-502d009e) : son abrege, tel quel meme en double, son greffe, et si la saisie la propose encore.</summary>
    private static TableImport EntreesDuRepertoire => ReglesPersonnes.Regle("rcs.Repertoire", Repertoire, new OrigineV2(Repertoire, CleRepertoire,
        [
            new("", "Usage", Conversion.Constante("Creancier")), new("CRRPR_ABREGE", "Abrege"), De("IdIdentite", "son nom : l'identite de meme numero V2", CleRepertoire),
            new("CRRPR_RCS_VILLE", "CodeGreffe", Conversion.VideEnNull), new("CRRPR_SUPPRIME", "EstActif", new Conversion("retiree : plus proposee a la saisie", "CAST(1 - {0} AS bit)")),
        ]) { EstComplement = true },
        ("IdIdentite", Repertoire));

    private static readonly Reunion[] CreanciersConnus =
    [
        new($"SELECT crx.{CleCreancier} AS IdReunie, crx.CREND_ID_CRRPR AS IdGardee FROM dbo.{Creancier} AS crx JOIN dbo.{Repertoire} AS rpx ON rpx.{CleRepertoire} = crx.CREND_ID_CRRPR",
            "l'entree du repertoire que le creancier nomme") { TableV2Gardee = Repertoire },
        .. MemeSociete($"SELECT crx.{CleCreancier} AS Id, crx.CREND_NUM_SIREN AS Siren, crx.CREND_NOM AS Nom FROM dbo.{Creancier} AS crx WHERE crx.CREND_NOM <> '' " +
                       $"AND NOT EXISTS (SELECT 1 FROM dbo.{Repertoire} AS rpx WHERE rpx.{CleRepertoire} = crx.CREND_ID_CRRPR)"),
    ];

    private static TableImport PersonnesCreancieres => Personne(Creancier, CleCreancier, SelonCivilite("CREND_CIVILITE"), CreanciersConnus);

    private static TableImport IdentitesCreancieres => Identite(Creancier, CleCreancier,
        [
            new("CREND_CIVILITE", "Civilite", Conversion.VideEnNull), new("CREND_NOM", "Denomination"), new("CREND_PRENOMS", "Prenoms"), new("CREND_NOM_USAGE", "NomUsage"),
            new("CREND_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("CREND_NUM_SIREN", "SirenDeclare"),
        ], CreanciersConnus);

    /// <summary>Ses cinq champs bout a bout, comme la vue Infogreffe_Segment_PS les joint ; NULL : tous vides.</summary>
    private const string SuiteDuDomicile = "CASE WHEN CONCAT(dml.DMCEL_LIGNE_ADRESSE_1, dml.DMCEL_LIGNE_ADRESSE_2, dml.DMCEL_CODE_POSTAL, dml.DMCEL_LOCALITE_POSTALE, dml.DMCEL_CEDEX) <> '' THEN " +
        "CONCAT(dml.DMCEL_LIGNE_ADRESSE_1, ' ', dml.DMCEL_LIGNE_ADRESSE_2, ' ', dml.DMCEL_CODE_POSTAL, ' ', dml.DMCEL_LOCALITE_POSTALE, ' ', dml.DMCEL_CEDEX) END";

    private static TableImport Creanciers => ReglesPersonnes.Regle("rcs.PartieSurete", Creancier, new OrigineV2(Creancier, CleCreancier,
        [
            new("CREND_ID_INSCR", "IdSurete"), new("", "Qualite", Conversion.Constante("Creancier")), new("CREND_NUM_ORDRE", "Ordre"), De("IdIdentite", "son nom : l'identite de meme numero V2", CleCreancier),
            new("CREND_ID_ADRBS", "IdAdresse"), new("CREND_RCS_VILLE", "CodeGreffe"), new("CREND_SUBROGE", "EstSubroge"), new("CREND_RESOLUTION", "AvecResolution"),
            De("DomicileElu", "son domicile elu (DOMICILE_ELU)", "dml.DMCEL_TEXTE"), De("IdAdresseDomicileElu", "son domicile elu (DOMICILE_ELU)", "dml.DMCEL_ID_ADRBS"),
            De("SuiteDomicileElu", "l'adresse recopiee a la suite de son texte, qu'Experian lit (36 040 domiciles d'un ancien logiciel n'ont qu'elle)", SuiteDuDomicile),
        ])
        {
            Jointure = "LEFT JOIN dbo.DOMICILE_ELU AS dml ON dml.DMCEL_ID_DMCEL = CREND_ID_DMCEL",
            Jointes =
            [
                new("DOMICILE_ELU", "DMCEL_ID_DMCEL", "DMCEL_ID_DMCEL = CREND_ID_DMCEL")
                {
                    Seules = new("1 = 1", "domicile elu d'aucun creancier (169 sur 56 736)"),
                },
            ],
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("CREND_", ("l'entree du repertoire : c'est la personne de son nom", "ID_CRRPR"), ("son domicile elu est sur la meme ligne, le numero n'a plus d'objet", "ID_DMCEL"),
                    ("abrege du repertoire, qu'aucun ecran de la V3 ne lit", "ABREGE"), ("texte libre d'un ancien logiciel (29 et 2 lignes sur 261 761), qu'aucun ecran ni etat de la V3 ne lit", "TEXTE_CREANCIER TITULAIRE_ANTERIEUR")),
                ReglesPersonnes.SousAdresse("CREND_ID_SSADR_X", "CREND_ID_ADRBS"),
            ],
        },
        ("IdSurete", null), ("IdIdentite", Creancier), ("IdAdresse", "ADRESSE_BASE"), ("IdAdresseDomicileElu", "ADRESSE_BASE"));

    // ------------------------------------------------------------------------------------------------ L'autre acteur, la societe emettrice

    private static readonly Reunion[] ActeursConnus = MemeSociete($"SELECT {CleActeur} AS Id, ACTINS_NUM_SIREN AS Siren, ACTINS_DENOMINATION AS Nom FROM dbo.{Acteur} WHERE ACTINS_DENOMINATION <> ''");

    private static TableImport PersonnesActrices => Personne(Acteur, CleActeur, "CASE WHEN ACTINS_DENOMINATION <> '' THEN N'Morale' ELSE N'Physique' END", ActeursConnus);

    private static TableImport IdentitesActrices => Identite(Acteur, CleActeur,
        [
            new("ACTINS_CIVILITE", "Civilite", Conversion.VideEnNull), new("ACTINS_DENOMINATION", "Denomination"), new("ACTINS_PATRONYME", "Patronyme"), new("ACTINS_PRENOMS", "Prenoms"),
            new("ACTINS_NOM_USAGE", "NomUsage"), new("ACTINS_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("ACTINS_NUM_SIREN", "SirenDeclare"),
        ], ActeursConnus);

    private static TableImport Acteurs => ReglesPersonnes.Regle("rcs.PartieSurete", Acteur, new OrigineV2(Acteur, CleActeur,
        [
            new("ACTINS_ID_INSCR", "IdSurete"), new("", "Qualite", Conversion.Constante("Autre")),
            De("Ordre", "son rang sur l'inscription", $"(SELECT COUNT(*) FROM dbo.{Acteur} AS avant WHERE avant.ACTINS_ID_INSCR = {Acteur}.ACTINS_ID_INSCR AND avant.{CleActeur} <= {Acteur}.{CleActeur})"),
            De("IdIdentite", "son nom : l'identite de meme numero V2", CleActeur), new("ACTINS_ID_ADRBS", "IdAdresse"), new("ACTINS_DESIGNATION", "Designation"), new("ACTINS_RCS_VILLE", "CodeGreffe"),
            new("ACTINS_NUM_DEPOT", "NumeroDepot"), new("ACTINS_DATE_DEPOT", "DateDepot"),
        ]), ("IdSurete", null), ("IdIdentite", Acteur), ("IdAdresse", "ADRESSE_BASE"));

    /// <summary>(Ins, Deb, Emt) : de chaque inscription qui a une societe emettrice, le premier debiteur qui la nomme.</summary>
    private const string Nommees = $"SELECT x.DBEND_ID_INSCR AS Ins, MIN(x.{CleDebiteur}) AS Deb FROM dbo.{Debiteur} AS x JOIN dbo.{Emettrice} AS e ON e.{CleEmettrice} = x.DBEND_ID_EMTTR GROUP BY x.DBEND_ID_INSCR";

    /// <summary>(Emt) : les societes emettrices que nomme le premier debiteur d'une inscription ; les autres redisent la meme (75 inscriptions), ou ne sont a personne (221).</summary>
    private const string Gardees = $"SELECT y.DBEND_ID_EMTTR AS Emt FROM dbo.{Debiteur} AS y JOIN ({Nommees}) AS n ON n.Deb = y.{CleDebiteur} GROUP BY y.DBEND_ID_EMTTR";

    private static readonly LignesEcartees[] PasGardees = [new("gar.Emt IS NULL", "societe emettrice d'aucun debiteur, ou la meme (meme SIREN) ecrite pour un second debiteur de l'inscription")];
    private const string EstGardee = $"LEFT JOIN ({Gardees}) AS gar ON gar.Emt = {CleEmettrice}";

    private static readonly Reunion[] EmettricesConnues = MemeSociete(
        $"SELECT e.{CleEmettrice} AS Id, e.EMTTC_SIREN AS Siren, e.EMTTC_TEXTE_EMETTRICE AS Nom FROM dbo.{Emettrice} AS e JOIN ({Gardees}) AS gax ON gax.Emt = e.{CleEmettrice} WHERE e.EMTTC_TEXTE_EMETTRICE <> ''");

    private static TableImport PersonnesEmettrices => Personne(Emettrice, CleEmettrice, "N'Morale'", EmettricesConnues, PasGardees, EstGardee);

    private static TableImport IdentitesEmettrices
    {
        get
        {
            var regle = Identite(Emettrice, CleEmettrice, [new("EMTTC_TEXTE_EMETTRICE", "Denomination"), new("EMTTC_SIREN", "SirenDeclare")], EmettricesConnues, PasGardees, EstGardee, complement: false);
            return regle with { Origine = regle.Origine! with { ColonnesEcartees = EcartsDeListe.Ecarter("EMTTC_", ("son dossier est sur la partie de l'inscription (rcs.PartieSurete.IdDossier)", "ID_DSRCS")) } };
        }
    }

    private static TableImport Emettrices => ReglesPersonnes.Regle("rcs.PartieSurete", Debiteur + ":Emettrice", new OrigineV2(Debiteur, CleDebiteur,
        [
            new("DBEND_ID_INSCR", "IdSurete"), new("", "Qualite", Conversion.Constante("SocieteEmettrice")), De("Ordre", "une par inscription", "1"),
            De("IdIdentite", "la societe que le premier debiteur nomme", "DBEND_ID_EMTTR"), De("IdDossier", "son dossier (EMETTRICE)", "emt.EMTTC_ID_DSRCS"),
        ])
        {
            EstComplement = true, Filtre = "nom.Deb IS NOT NULL",
            Jointure = $"LEFT JOIN ({Nommees}) AS nom ON nom.Deb = {CleDebiteur} LEFT JOIN dbo.{Emettrice} AS emt ON emt.{CleEmettrice} = DBEND_ID_EMTTR",
        },
        ("IdSurete", null), ("IdIdentite", Emettrice), ("IdDossier", "DOSSIER_RCS"));

    // ------------------------------------------------------------------------------------------------ Ce qui est donne en garantie

    private static TableImport Biens => ReglesPersonnes.Regle("rcs.BienGreve", null, new OrigineV2("BIEN_CONCERNE", "BNCNC_ID_BNCNC",
        [
            new("BNCNC_ID_BNCNC", "Id"), new("BNCNC_ID_INSCR", "IdSurete"), new("BNCNC_NUM_ORDRE", "Ordre"), new("BNCNC_TYPE_CATEGORIE_BIEN", "CategorieBien", Conversion.VideEnNull),
            new("BNCNC_TYPE_BIEN", "TypeBien", Conversion.VideEnNull), new("BNCNC_DESCRIPTION", "Description"), new("BNCNC_NOMBRE", "Nombre"), new("BNCNC_QUALITE", "Qualite"), new("BNCNC_VALEUR", "Valeur"),
            new("BNCNC_MARQUE", "Marque"), new("BNCNC_NUMERO_SERIE", "NumeroSerie"), new("BNCNC_NUM_IMMAT", "NumeroImmatriculation"), new("BNCNC_GARDIEN", "Gardien"),
            new("BNCNC_DESIGNATION_CONTRAT", "DesignationContrat"), new("BNCNC_AUTRES_ELEMENTS", "AutresElements"), new("BNCNC_PRIX_MATERIEL", "PrixMateriel"), new("BNCNC_PRIX_MARCHANDISE", "PrixMarchandise"),
            new("BNCNC_PRIX_ELEMENT_INCORPOREL", "PrixElementIncorporel"), new("BNCNC_PRIX_TOTAL", "PrixTotal"), new("BNCNC_ID_ADRBS", "IdAdresse"), new("BNCNC_DEPLACEMENT", "EstDeplacable"),
            new("BNCNC_FACT_ANNEXEE", "AvecFactureAnnexee"), new("BNCNC_DIMINUTION_PART_STOCKS", "AvecDiminutionStocks"),
        ])
        {
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("BNCNC_", (Saisie, "SAISIE_PARTIELLE"),
                    ("precision qu'aucun ecran ni etat de la V3 ne lit : la date de livraison (274 sur 198 700), le sous-type (3), les references (2)", "DATE_LIVRAISON SOUS_TYPE REFERENCES")),
                ReglesPersonnes.SousAdresse("BNCNC_ID_SSADR_X", "BNCNC_ID_ADRBS"),
            ],
        },
        ("IdSurete", null), ("CategorieBien", null), ("TypeBien", null), ("IdAdresse", "ADRESSE_BASE"))
        with
        {
            Sommes = [.. new[] { ("Valeur", "VALEUR"), ("PrixMateriel", "PRIX_MATERIEL"), ("PrixMarchandise", "PRIX_MARCHANDISE"), ("PrixElementIncorporel", "PRIX_ELEMENT_INCORPOREL"), ("PrixTotal", "PRIX_TOTAL") }
                .Select(m => new ControleColonne(m.Item1, $"SELECT SUM(BNCNC_{m.Item2}) FROM dbo.BIEN_CONCERNE"))],
        };

    private static readonly Reunion[] NantiesConnues = MemeSociete($"SELECT {CleParts} AS Id, PRTNA_SIREN AS Siren, PRTNA_DENOMINATION AS Nom FROM dbo.{Parts} WHERE PRTNA_DENOMINATION <> ''");

    private static TableImport PersonnesNanties => Personne(Parts, CleParts, "N'Morale'", NantiesConnues);

    private static TableImport IdentitesNanties => Identite(Parts, CleParts,
        [new("PRTNA_DENOMINATION", "Denomination"), new("PRTNA_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("PRTNA_SIREN", "SirenDeclare")], NantiesConnues);

    private static TableImport LesParts => ReglesPersonnes.Regle("rcs.PartsNanties", null, new OrigineV2(Parts, CleParts,
        [
            new(CleParts, "Id"), new("PRTNA_ID_BNCNC", "IdBienGreve"), De("IdIdentite", "son nom : l'identite de meme numero V2", CleParts), new("PRTNA_ID_ADRBS", "IdAdresse"), new("PRTNA_CODE_GREFFE", "CodeGreffe"),
            new("PRTNA_NOMBRE", "Nombre"), new("PRTNA_VALEUR_NOMINALE", "ValeurNominale"), new("PRTNA_MONNAIE", "Monnaie", Conversion.VideEnNull), new("PRTNA_NUM_PARTS", "Numeros"),
            new("PRTNA_CREANCIER_AGREE", "EstCreancierAgree"),
        ]) { ColonnesEcartees = [ReglesPersonnes.SousAdresse("PRTNA_ID_SSADR_X", "PRTNA_ID_ADRBS")] },
        ("IdBienGreve", null), ("IdIdentite", Parts), ("IdAdresse", "ADRESSE_BASE"), ("Monnaie", null))
        with { Sommes = [new("ValeurNominale", $"SELECT SUM(PRTNA_VALEUR_NOMINALE) FROM dbo.{Parts}")] };

    // ------------------------------------------------------------------------------------------------ Les passages au registre

    private static string Rang(string table, string cle, string inscription) => $"SELECT z.{cle} AS Id, ROW_NUMBER() OVER (PARTITION BY z.{inscription} ORDER BY z.{cle}) AS Rang FROM dbo.{table} AS z";
    private static readonly string RangMention = Rang(Mention, CleMention, "MNMRG_ID_INSCR"), RangRadiation = Rang(Radiation, CleRadiation, "RDTTL_ID_INSCR");

    private static readonly (string, string?)[] LiensFormalite = [("IdSurete", null), ("TypeMention", null)];

    private static TableImport Formalites => ReglesPersonnes.Regle("rcs.FormaliteSurete", Formalite, new OrigineV2(Formalite, "FMEDT_ID_FMEDT",
        [
            new("FMEDT_ID_FMEDT", "Id"), new("FMEDT_ID_INSCR", "IdSurete", new Conversion("celle de la mention ou de la radiation, sinon la sienne", "COALESCE(mnt.MNMRG_ID_INSCR, rad.RDTTL_ID_INSCR, {0})")),
            De("Nature", "ce qu'elle passe au registre : une mention, une radiation, sinon l'inscription (613 couvrent l'inscription ET sa mention : la mention)",
                "CASE WHEN FMEDT_ID_MNMRG IS NOT NULL THEN N'Mention' WHEN FMEDT_ID_RDTTL IS NOT NULL THEN N'Radiation' ELSE N'Inscription' END"),
            De("Ordre", "son rang parmi celles de meme nature", "COALESCE(rgm.Rang, rgr.Rang, 1)"),
            new("FMEDT_NUM_REGISTRE", "NumeroRegistre", new Conversion("le numero de la mention ou de la radiation, le sien pour une inscription. Celui d'une formalite de mention redit l'inscription (613), ou a ete tire deux " +
                "fois par RIG v2 (8, en 2023)", "CASE WHEN FMEDT_ID_MNMRG IS NOT NULL THEN mnt.MNMRG_NUM_REGISTRE WHEN FMEDT_ID_RDTTL IS NOT NULL THEN rad.RDTTL_NUM_REGISTRE ELSE {0} END")
                { Vides = "FMEDT_ID_MNMRG IS NOT NULL OR FMEDT_ID_RDTTL IS NOT NULL" }),
            new("FMEDT_DATE_FORMALITE", "DateFormalite"), De("DateEffet", "la date de la mention ou de la radiation", "COALESCE(mnt.MNMRG_DATE, rad.RDTTL_DATE_RADIATION)"),
            De("TypeMention", "sa mention (MENTION_MARGINALE)", "NULLIF(mnt.MNMRG_TYPE_MMA, '')"), De("Texte", "sa mention ou sa radiation", "COALESCE(mnt.MNMRG_TEXTE_MENTION, rad.RDTTL_TEXTE_RADIATION)"),
            De("EstEditee", "sa mention (MENTION_MARGINALE)", "ISNULL(mnt.MNMRG_ETAT_EDIT_C, 0)"),
            new("FMEDT_VIDI_GUID", "GuidDocument"), new("FMEDT_VIDI_NB_PAGE", "PagesDocument"), new("FMEDT_VIDI_GUID_PJ", "GuidPieces"), new("FMEDT_VIDI_NB_PAGE_PJ", "PagesPieces"),
            new("FMEDT_VIDI_ARCHIVAGE_ETAT", "EtatArchivage", new Conversion("1 a ranger, 2 range, 6 en erreur ; 0 (162 862) : rien a ranger", "NULLIF(CONVERT(varchar(1), {0}), '0')") { Vides = "FMEDT_VIDI_ARCHIVAGE_ETAT = 0" }),
        ])
        {
            Jointure = $"LEFT JOIN dbo.{Mention} AS mnt ON mnt.{CleMention} = FMEDT_ID_MNMRG LEFT JOIN ({RangMention}) AS rgm ON rgm.Id = FMEDT_ID_MNMRG " +
                       $"LEFT JOIN dbo.{Radiation} AS rad ON rad.{CleRadiation} = FMEDT_ID_RDTTL LEFT JOIN ({RangRadiation}) AS rgr ON rgr.Id = FMEDT_ID_RDTTL",
            Jointes =
            [
                new(Mention, CleMention, $"{CleMention} = FMEDT_ID_MNMRG") { Seules = new("1 = 1", "une mention sans formalite a sa ligne a elle") },
                new(Radiation, CleRadiation, $"{CleRadiation} = FMEDT_ID_RDTTL") { Seules = new("1 = 1", "une radiation sans formalite a sa ligne a elle") },
            ],
            Reunions = [NumeroReservi],
            ColonnesEcartees = EcartsDeListe.Ecarter("FMEDT_",
                (Fichier, "VIDI_DATE_ARCHIVAGE VIDI_EXT_AMINUM_ID_DOC VIDI_TAILLE_DOC VIDI_TAILLE_DOC_PJ VIDI_EXTENSION VIDI_SOURCE"),
                ("traitement de nuit et suivi de RIG v2 : 10 formalites sur 230 891, qu'aucun ecran de la V3 ne lit", "TRAITEMENT_SURV DATE_TRAITEMENT_SURV IS_DEMAT DATE_CREATION NOM_UTILISATEUR_CREATION")),
        }, LiensFormalite) with { Adopte = true, Numeros = [new("NumeroRegistre", $"SELECT CASE WHEN f.FMEDT_ID_MNMRG IS NOT NULL THEN m.MNMRG_NUM_REGISTRE WHEN f.FMEDT_ID_RDTTL IS NOT NULL THEN r.RDTTL_NUM_REGISTRE ELSE f.FMEDT_NUM_REGISTRE END " +
            $"FROM dbo.{Formalite} AS f LEFT JOIN dbo.{Mention} AS m ON m.{CleMention} = f.FMEDT_ID_MNMRG LEFT JOIN dbo.{Radiation} AS r ON r.{CleRadiation} = f.FMEDT_ID_RDTTL")] };

    /// <summary>
    /// Deux formalites pour une radiation : le numero de la premiere, effacee, a resservi (Saint-Etienne, 203 formalites de 2013 a 2017 sans numero de registre, visees par aucune demande ;
    /// aucune dans RIG_DEV ni a Lyon). La radiation est celle de la derniere ; sans cela elle serait comptee deux fois.
    /// </summary>
    private static readonly Reunion NumeroReservi = new($"SELECT anc.FMEDT_ID_FMEDT AS IdReunie, der.IdGardee FROM dbo.{Formalite} AS anc JOIN (SELECT fmy.FMEDT_ID_RDTTL AS Lien, MAX(fmy.FMEDT_ID_FMEDT) AS IdGardee " +
        $"FROM dbo.{Formalite} AS fmy WHERE fmy.FMEDT_ID_RDTTL IS NOT NULL GROUP BY fmy.FMEDT_ID_RDTTL) AS der ON der.Lien = anc.FMEDT_ID_RDTTL AND anc.FMEDT_ID_FMEDT < der.IdGardee " +
        "WHERE anc.FMEDT_ID_MNMRG IS NULL", "sa radiation a ete effacee, et le numero a resservi a celle d'une autre formalite");

    private static Reunion DansSaFormalite(string cle, string lien) => new($"SELECT fmx.{lien} AS IdReunie, MAX(fmx.FMEDT_ID_FMEDT) AS IdGardee FROM dbo.{Formalite} AS fmx WHERE fmx.{lien} IS NOT NULL " +
        $"AND EXISTS (SELECT 1 FROM dbo.{cle[..cle.IndexOf('.')]} AS vis WHERE vis.{cle[(cle.IndexOf('.') + 1)..]} = fmx.{lien}) GROUP BY fmx.{lien}", "sa formalite la porte") { TableV2Gardee = Formalite };

    private static TableImport MentionsSansFormalite => ReglesPersonnes.Regle("rcs.FormaliteSurete", Mention, new OrigineV2(Mention, CleMention,
        [
            new("MNMRG_ID_INSCR", "IdSurete"), new("", "Nature", Conversion.Constante("Mention")), De("Ordre", "son rang sur l'inscription", "rgm.Rang"), new("MNMRG_NUM_REGISTRE", "NumeroRegistre"),
            new("MNMRG_DATE", "DateEffet"), new("MNMRG_TYPE_MMA", "TypeMention", Conversion.VideEnNull), new("MNMRG_TEXTE_MENTION", "Texte"), new("MNMRG_ETAT_EDIT_C", "EstEditee"),
        ]) { Jointure = $"LEFT JOIN ({RangMention}) AS rgm ON rgm.Id = {CleMention}", Reunions = [DansSaFormalite($"{Mention}.{CleMention}", "FMEDT_ID_MNMRG")] }, LiensFormalite)
        with { Numeros = [new("NumeroRegistre", $"SELECT MNMRG_NUM_REGISTRE FROM dbo.{Mention} WHERE {CleMention} NOT IN (SELECT FMEDT_ID_MNMRG FROM dbo.{Formalite} WHERE FMEDT_ID_MNMRG IS NOT NULL)")] };

    private static TableImport RadiationsSansFormalite => ReglesPersonnes.Regle("rcs.FormaliteSurete", Radiation, new OrigineV2(Radiation, CleRadiation,
        [
            new("RDTTL_ID_INSCR", "IdSurete"), new("", "Nature", Conversion.Constante("Radiation")), De("Ordre", "son rang sur l'inscription", "rgr.Rang"), new("RDTTL_NUM_REGISTRE", "NumeroRegistre"),
            new("RDTTL_DATE_RADIATION", "DateEffet"), new("RDTTL_TEXTE_RADIATION", "Texte"),
        ]) { Jointure = $"LEFT JOIN ({RangRadiation}) AS rgr ON rgr.Id = {CleRadiation}", Reunions = [DansSaFormalite($"{Radiation}.{CleRadiation}", "FMEDT_ID_RDTTL")] }, ("IdSurete", null))
        with { Numeros = [new("NumeroRegistre", $"SELECT RDTTL_NUM_REGISTRE FROM dbo.{Radiation} WHERE {CleRadiation} NOT IN (SELECT FMEDT_ID_RDTTL FROM dbo.{Formalite} WHERE FMEDT_ID_RDTTL IS NOT NULL)")] };

    private static TableImport Actes => ReglesPersonnes.Regle("rcs.ActeSurete", null, new OrigineV2("ACTE_ENDETTEMENT", "ACEND_ID_ACEND",
        [
            new("ACEND_ID_ACEND", "Id"), new("ACEND_ID_INSCR", "IdSurete"), new("ACEND_ID_MNMRG", "IdFormalite", Conversion.LUnOuLAutre((Mention, "ACEND_ID_MNMRG"), (Radiation, "ACEND_ID_RDTTL"))),
            new("ACEND_CODE_ACTE_END", "TypeActe"), new("ACEND_DESIGNATION", "Designation"), new("ACEND_DATE_ACTE", "DateActe"), new("ACEND_AUTEUR", "Auteur"), new("ACEND_LOCALISATION_AUTEUR", "LocalisationAuteur"),
            new("ACEND_DATE_ENREGISTREMENT", "DateEnregistrement"), new("ACEND_LIEU_ENREGISTREMENT", "LieuEnregistrement"), new("ACEND_REPONSE_IMPAYE", "ReponseImpaye"), new("ACEND_DUREE_VALIDITE", "DureeValidite"),
            new("ACEND_CERTIFICAT_DEPOT", "AvecCertificatDepot"), new("ACEND_ID_DMCOPJ", "IdPieceDemat"),
        ])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("ACEND_", ("la radiation est dans le meme lien (IdFormalite)", "ID_RDTTL"), ("etat d'edition que la V3 ecrivait sans le relire", "ETAT_EDIT_C"),
                ("la qualite de l'auteur (notaire, huissier) : 7 actes sur 75 576, qu'aucun ecran ni etat de la V3 ne lit", "QUALIF_PROFESSION"),
                ("bordereau et numero d'enregistrement aux impots, repris d'un ancien logiciel : aucun ecran, etat ni echange de RIG v2 2026.6.6 ne les lit (Lyon, 02/01/2027)", "REFERENCES_ENREGIST")),
        }, ("IdSurete", null), ("IdFormalite", LienImport.SelonLaLigne), ("TypeActe", null), ("IdPieceDemat", "DEMAT_CREFO_PJ"));

    // ------------------------------------------------------------------------------------------------ L'etat d'endettement commande

    private static TableImport Commandes => ReglesPersonnes.Regle("rcs.CommandeEtatSurete", null, new OrigineV2("COMMANDE_ETAT_ENDETTEMENT", "CMDEND_ID_CMDEND",
        [
            new("CMDEND_ID_CMDEND", "Id"), new("CMDEND_ID_DMND", "IdDemande"),
            new("CMDEND_ORIGINE", "Objet", new Conversion("ce que l'etat concerne", "CASE {0} WHEN 'ENTREPRISE' THEN N'Entreprise' WHEN 'DEBITEUR_END' THEN N'Debiteur' WHEN 'BATEAU' THEN N'Navire' WHEN 'INSCRIPTION' THEN N'Inscription' END")),
            new("CMDEND_ID_ENTRP", "IdIdentite"), new("CMDEND_ID_DBEND", "IdPartieSurete"), new("CMDEND_ID_INEDT", "IdSurete"), new("CMDEND_NUM_ENR_BTEAU", "NumeroNavire"),
            new("CMDEND_ID_ADRBS_CONCERNANT", "IdAdresse"), new("CMDEND_TYPE_INS_CMND", "TypesSurete"), new("CMDEND_KBIS", "AvecKbis"), new("CMDEND_CERTIF_NON_FAILLITE", "AvecCertificatNonFaillite"),
            new("CMDEND_ETAT_TRAITEMENT", "Etat"), new("CMDEND_DATE_EDITION", "DateEdition"), new("CMDEND_NUMERO_FACTURE", "NumeroFacture"),
        ]), ("IdDemande", null), ("IdIdentite", "ENTREPRISE"), ("IdPartieSurete", Debiteur), ("IdSurete", null), ("IdAdresse", "ADRESSE_BASE"));

    // ------------------------------------------------------------------------------------------------ Le contrat d'appui

    private const string SansResponsable = "ISNULL(COAPP_DENOMINATION, '') = '' AND ISNULL(COAPP_SIREN_RESP, '') = ''";
    private static readonly LignesEcartees[] PersonneDAppui = [new(SansResponsable, "aucun responsable nomme")];
    private static readonly Reunion[] AppuisConnus = MemeSociete($"SELECT {CleAppui} AS Id, COAPP_SIREN_RESP AS Siren, COAPP_DENOMINATION AS Nom FROM dbo.{Appui} WHERE COAPP_DENOMINATION <> ''");

    private static TableImport PersonnesDAppui => Personne(Appui, CleAppui, "N'Morale'", AppuisConnus, PersonneDAppui);

    private static TableImport IdentitesDAppui => Identite(Appui, CleAppui, [new("COAPP_DENOMINATION", "Denomination"), new("COAPP_SIREN_RESP", "SirenDeclare")], AppuisConnus, PersonneDAppui);

    private static TableImport Appuis => ReglesPersonnes.Regle("rcs.ContratAppui", null, new OrigineV2(Appui, CleAppui,
        [
            new(CleAppui, "Id"), new("COAPP_ID_DSRCS", "IdDossier"), De("IdIdentiteResponsable", "la societe qui accompagne : l'identite de meme numero V2", $"CASE WHEN {SansResponsable} THEN NULL ELSE {CleAppui} END"),
            new("COAPP_ID_ADRBS", "IdAdresse"), new("COAPP_DATE_FIN_CONTRAT", "DateFin"), new("COAPP_RESILIATION", "EstResilie"),
        ]) { ColonnesEcartees = [ReglesPersonnes.SousAdresse("COAPP_ID_SSADR_X", "COAPP_ID_ADRBS")] },
        ("IdDossier", "DOSSIER_RCS"), ("IdIdentiteResponsable", Appui), ("IdAdresse", "ADRESSE_BASE"));
}

/// <summary>
/// CE QUE LE CODE LIT DES SURETES, sous les noms de RIG v2 : la fiche « Informations du dossier » (le contrat d'appui) et un SQL de RIG v2 range en donnee. L'import, lui, ecrit les tables
/// (<see cref="ReglesSuretes"/>). Une table de RIG v2 fondue dans une autre (une creance, un warrant, une mention) y a la sienne, filtree.
/// </summary>
public static class Suretes
{
    /// <summary>Les codes que ces tables portent hors de leur liste (187 formes juridiques de debiteurs dans RIG_DEV) : la liste les gagne, inactifs.</summary>
    internal static readonly CodePorte[]
        Civilites = [Porte("DEBITEUR_END", "DBEND_CIVILITE"), Porte("CREANCIER", "CREND_CIVILITE"), Porte("CREANCIER_REPERTO", "CRRPR_CIVILITE"), Porte("ACTEUR_INSCRIPTION", "ACTINS_CIVILITE"), Porte("COPROPRIETE_BATEAU", "COPBT_CIVILITE")],
        Formes = [Porte("DEBITEUR_END", "DBEND_FORME_JURIDIQUE_UTI"), Porte("CREANCIER", "CREND_FORME_JURIDIQUE_UTI"), Porte("CREANCIER_REPERTO", "CRRPR_FORME_JURIDIQUE_UTI"), Porte("ACTEUR_INSCRIPTION", "ACTINS_FORME_JURIDIQUE_UTI"),
                  Porte("PARTS_NANTIES", "PRTNA_FORME_JURIDIQUE_UTI"), Porte("COPROPRIETE_BATEAU", "COPBT_FORME_JURIDIQUE_UTI"), new("COMPATIBILITE_FJUR_PIECE", "CODE_FORME_JURIDIQUE")],
        Pays = [Porte("DEBITEUR_END", "DBEND_PAYS")], Nationalites = [Porte("DEBITEUR_END", "DBEND_NATIONALITE"), Porte("COPROPRIETE_BATEAU", "COPBT_NATIONALITE")],
        Monnaies = [Porte("CREANCE_END", "CNEND_MONNAIE"), Porte("PARTS_NANTIES", "PRTNA_MONNAIE")], TypesActe = [new("COMPATIBILITE_FJUR_PIECE", "CODE_ABREGE_PIECE")];

    /// <summary>La condition SQL « cette formalité passe l'INSCRIPTION au registre » : la sienne, ou, faute de la sienne, celle de la mention faite le même jour. RIG v2 n'en écrivait
    /// alors qu'une pour les deux : 613 sur 230 891, de 2015 à 2022. Ici et pas chez les écrivains : l'outil Outils/Reecriture lit ces cartes sans le serveur.</summary>
    internal static string PasseInscription(string f)
        => $"({f}.Nature = N'Inscription' OR {f}.Nature = N'Mention' AND {f}.DateFormalite = (SELECT sur.DateInscription FROM rcs.Surete AS sur WHERE sur.Id = {f}.IdSurete) " +
           $"AND NOT EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS ins WHERE ins.IdSurete = {f}.IdSurete AND ins.Nature = N'Inscription'))";

    private static CodePorte Porte(string table, string colonne) => new(table, colonne, $"{colonne} <> ''");

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private const string AncienEcran = "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP";

    internal static readonly Registre.Table[] Listes =
    [
        new("TYPE_INSCRIPTION", "TypeSurete", "R_TYPEINSCRI_VALEUR", Sous("R_TYPEINSCRI_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("ABREGE_EDIT", "LibelleAbrege"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif"),
            ("NATIONAL", "CodeNational"), ("PARIS", "CodeCommandeWeb"), ("FILE_NUMERO", "SerieNumero"), ("VALIDITE_ANNEES", "ValiditeAnnees"), ("VALIDITE_MOIS", "ValiditeMois"),
            ("MOIS_AVANT_DIFFUS", "MoisAvantDiffusion"), ("JOURS_AVANT_DIFFU", "JoursAvantDiffusion"), ("AJOUT_FRAIS_POSTAUX", "AvecFraisPostaux"), ("RENOUVELABLE", "EstRenouvelable"),
            ("MONTANT_OBLIGATOIRE", "EstMontantObligatoire"),
        ]))
        {
            EstListe = true,
            HorsListe = new([new("INSCRIPTION", "INEDT_TYPE_INSCRIPTION"), new("INSCRIPTION_PARAMETRE", "INEDTP_TYPE_INSCRIPTION", "INEDTP_TYPE_INSCRIPTION <> ''"), new("COMPATIBILITE_TYPEINS_ACTEEND", "CPBTA_TYPE_INSCRIPTION")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEINSCRI_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI REQUI SYNO_DEDAL"), (EcartsDeListe.AideSaisie, AncienEcran + " ORIENTATION"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE SIMPLIFIE_TL DEVELOPPE_TL"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                ("ancien reglage du type, que INSCRIPTION_PARAMETRE a remplace dans RIG v2 : rcs.ReglageSurete le porte",
                    "NOMBRE_RENOUVEL DATE_PERIM_MODIFI AVEC_DEPOT CODE_DATE_TRAVAIL DEPOT_ACTE_RCS BATEAU RENOUVELLEMENT CREANCIER SOCIETE_EMETTRICE INPI MMA RAD RESOLUTION DEPLACEMENT MEMOIRE DESCRIPTION_OBLIGATOIRE " +
                    "TEXT_CERTIF_MENTION CONT_DATE_ACTE_X ADRESSE_RESSORT_OBLI MONNAIE_EURO_OBLI ARTICLE_INS_SANS_PALIER ARTICLE_INS_PALIER1 ARTICLE_INS_PALIER2 ARTICLE_INS_PALIER3 ARTICLE_INS_PALIER4 " +
                    "ARTICLE_REN_SANS_PALIER AFFICHER_OP_CREANCIER ADRESSE_CREANCIER_OBLI AFFICHER_OP_DOMICILE_ELU FJ_CREANCIER AFFICHER_OP_CREANCE AFFICHER_DATE_EXPIRATION AFFICHER_DATE_EXIGIBILITE " +
                    "AFFICHER_DATE_ECHEANCE AFFICHER_TAUX AFFICHER_CREAN_FUTUR AFFICHER_OP_BIEN_CONCERNE TYPE_BIEN_DEFAUT AFFICHER_CC_FACTU_ANNEXEE AFFICHER_OP_ACTE_ENDETTEMENT DELAI_JOURS_DATE_ACTE " +
                    "REPONSE_IMPAYE DATE_PERIM_OBLIG DEMANDE_PROV AFFICHER_OP_BATEAU AFFICHER_ARTICLE_244 AFFICHER_RCS_VILLE AFFICHER_DATE_EFFET AFFICHER_DISPOSITIONS_PARTICULIERES ETAT_PHRASE_NEANT ETAT_TITRE " +
                    "BLOCKCHAIN")),
        },
        new("TYPE_MMA", "TypeMentionSurete", "R_TYPEMMA_VALEUR", Sous("R_TYPEMMA_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("ABREGE_EDIT", "LibelleAbrege"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif"),
            ("TEXTE_PAR_DEFAUT", "TexteParDefaut"), ("RENOUVELLEMENT", "EstRenouvellement"), ("CONTESTATION", "EstContestation"), ("SUBROGATION", "EstSubrogation"), ("RAD_PARTIEL", "EstRadiationPartielle"),
        ]))
        {
            EstListe = true, HorsListe = new([new("MENTION_MARGINALE", "MNMRG_TYPE_MMA", "MNMRG_TYPE_MMA <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEMMA_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.AideSaisie, AncienEcran + " COMPA_TYPE_INS"), (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
        },
        new("CODE_ACTE_END", "TypeActeSurete", "R_CODEACTEEN_VALEUR", Sous("R_CODEACTEEN_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("ABREGE_EDIT", "LibelleAbrege"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif"),
            ("TEXTE_PAR_DEFAUT", "TexteParDefaut"), ("DATE_PIECE_OBLIG", "EstDateObligatoire"), ("TYPEPJCREF_VALEUR", "TypesPiece"),
        ]))
        {
            EstListe = true, HorsListe = new([new("ACTE_ENDETTEMENT", "ACEND_CODE_ACTE_END"), new("COMPATIBILITE_TYPEINS_ACTEEND", "CPBTA_CODE_ACTE_ENDETTEMENT")]),
            Ecartees = EcartsDeListe.Ecarter("R_CODEACTEEN_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS SYNO_DEDAL"), (EcartsDeListe.AideSaisie, AncienEcran + " DESIGNATION AUTEUR_PIECE_OBLI CERTIFICAT_DEPOT CATEGORIE"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT")),
        },
        new("TYPE_CATEGORIE_BIEN", "CategorieBien", "R_TYPECATEGO_VALEUR", Sous("R_TYPECATEGO_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("ABREGE_EDIT", "LibelleAbrege"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true, HorsListe = new([Porte("BIEN_CONCERNE", "BNCNC_TYPE_CATEGORIE_BIEN")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPECATEGO_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.AideSaisie, AncienEcran + " TEXTE_PAR_DEFAUT"), (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                ("article a facturer, que RIG_PARAMETRE a remplace dans RIG v2 (ArticlesInscriptionV2.cs)", "ARTICLE_INS_PALIER1 ARTICLE_INS_PALIER2 ARTICLE_INS_PALIER3 ARTICLE_INS_PALIER4")),
        },
        new("TYPE_BIEN", "TypeBien", "R_TYPEBIEN_VALEUR", Sous("R_TYPEBIEN_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("ABREGE_EDIT", "LibelleAbrege"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true, HorsListe = new([Porte("BIEN_CONCERNE", "BNCNC_TYPE_BIEN")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEBIEN_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.AideSaisie, AncienEcran + " TEXTE_PAR_DEFAUT"), (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
        },
        new("TYPE_REGISTRE", "TypeRegistre", "R_TYPEREGIST_VALEUR", Sous("R_TYPEREGIST_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif"), ("INFOGREFFE", "CodeInfogreffe")]))
        { EstListe = true, Ecartees = EcartsDeListe.Ecarter("R_TYPEREGIST_", (EcartsDeListe.AncienCode, "SYNONYME")) },
        new("TYPE_PATRIMOINE_EI", "TypePatrimoine", "R_TYPEPATEI_VALEUR", Sous("R_TYPEPATEI_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("UTILISABLE_SAISIE", "EstActif"), ("TEXTE_DE_LOI", "TexteDeLoi")]))
        { EstListe = true, Ecartees = EcartsDeListe.Ecarter("R_TYPEPATEI_", (EcartsDeListe.AncienCode, "SYNONYME")) },
    ];

    /// <summary>La fiche ENTREPRISE d'une partie : le nom courant de sa personne, comme RIG v2 la montrait.</summary>
    private const string SonEntreprise = "(SELECT crt.Id FROM rcs.Identite AS crt WHERE crt.IdPersonne = f.IdPersonne AND crt.EstCourante = 1)";

    public static readonly Registre.Table
        Inscription = new("INSCRIPTION", "Surete", "INEDT_ID_INSCR", Sous("INEDT_",
        [
            ("ID_INSCR", "Id"), ("ID_INSCR_INSCRIPTION_PRE", "IdSuretePrecedente"), ("ID_BTEAU", "IdNavire"), ("NUM_INSCRIPTION", "NumeroInscription"), ("TYPE_INSCRIPTION", "TypeSurete"),
            ("PAR_TRANSFERT", "EstParTransfert"), ("DATE_INSCRIPTION", "DateInscription"), ("DATE_PEREMPTION", "DatePeremption"), ("DATE_EFFET", "DateEffet"), ("RENOUVELABLE", "EstRenouvelable"),
            ("DATE_DIFFUSION", "DateDiffusion"), ("DATE_MAJ", "ModifieeLe"), ("NUM_REGISTRE", "NumeroRegistre"),
        ])) { Rendues = new() { ["INEDT_ID_CNEND"] = "CASE WHEN f.EstLiquide IS NOT NULL THEN f.Id END" } },
        Creance = new("CREANCE_END", "Surete", "CNEND_ID_CNEND", Sous("CNEND_",
        [
            ("ID_CNEND", "Id"), ("LIQUIDE_EVALUEE", "EstLiquide"), ("MONNAIE", "Monnaie"), ("MONTANT_PRINCIPAL", "MontantPrincipal"), ("TAUX_INTERET", "TauxInteret"), ("MONTANT_ACCESSOIRES", "MontantAccessoires"),
            ("MONTANT_TOTAL", "MontantTotal"), ("DATE_EXPIRATION", "DateExpiration"), ("DUREE", "Duree"), ("DATE_ECHEANCE", "DateEcheance"), ("SAUF_MEMOIRE", "EstSaufMemoire"), ("CREANCES_FUTURES", "CreancesFutures"),
            ("ARTICLE_244", "AvecArticle244"), ("DISPOSITIONS_PARTICULIERES", "AvecDispositionsParticulieres"), ("ALIENABLE_CHOSES_FONGIBLES", "SontChosesAlienables"),
            ("ALIENABLE_PARTS_SOCIALES", "SontPartsAlienables"), ("ACTION_RESOLUTOIRE", "AvecActionResolutoire"), ("PACTE_COMMISSOIRE", "AvecPacteCommissoire"),
            ("MARQUE_BREVET_DESSIN_MODELE", "AvecProprieteIndustrielle"), ("DEPLACABLE_CHOSES_FONGIBLES", "SontChosesDeplacables"),
        ])) { Filtre = "f.EstLiquide IS NOT NULL" },
        Warrant = new("WARRANT", "Surete", "WARRAN_ID_WARRAN", Sous("WARRAN_",
        [
            ("ID_WARRAN", "Id"), ("IS_AVIS", "EstProprietaireAvise"), ("DISPENSE_A_ESCOMPTE", "EstDispenseEscompteur"), ("QUALITE_DEBITEUR", "QualiteDebiteur"), ("DATE_ENVOI_LRAR", "DateEnvoiRecommande"),
            ("DATE_OPPOSITION", "DateOpposition"), ("IS_TRANSFERT", "EstWarrantTransfere"), ("NUM_INITIAL", "NumeroInitial"), ("DATE_INITIAL", "DateInitiale"), ("LIEU_INITIAL", "LieuInitial"),
            ("NUM_ORDRE_ATTRIB", "AvecNumeroOrdre"), ("ACCEPTATION_GARDE", "EstGardeAcceptee"), ("INTERDICTION_ALIENER", "EstAlienationInterdite"),
        ])) { Filtre = "f.EstProprietaireAvise IS NOT NULL", Rendues = new() { ["WARRAN_ID_INSCR"] = "f.Id" } },
        Debiteur = new("DEBITEUR_END", "PartieSureteNommee", "DBEND_ID_DBEND", Sous("DBEND_",
        [
            ("ID_DBEND", "Id"), ("ID_INSCR", "IdSurete"), ("ID_ADRBS", "IdAdresse"), ("NUM_ORDRE", "Ordre"), ("CIVILITE", "Civilite"), ("DESIGNATION", "Designation"), ("PATRONYME", "Patronyme"),
            ("PRENOMS", "Prenoms"), ("DATE_NAISSANCE", "DateNaissance"), ("NATIONALITE", "Nationalite"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("DENOMINATION", "Denomination"), ("SIGLE", "Sigle"),
            ("ENSEIGNE", "Enseigne"), ("NUM_SIREN", "Siren"), ("LIEU_NAISSANCE", "LieuNaissance"), ("DEPARTEMENT_NAISS", "DepartementNaissance"), ("ARROND_NAISSANCE", "ArrondissementNaissance"),
            ("PAYS", "PaysNaissance"), ("ID_COPBT", "IdCoproprieteNavire"), ("CODE_GREFFE", "CodeGreffe"), ("NUM_MATRICULE_EMPLOYEUR", "MatriculeEmployeur"),
        ])) { Filtre = "f.Qualite = N'Debiteur'", Rendues = new() { ["DBEND_ID_RPRTR"] = SonEntreprise } },
        Creancier = new("CREANCIER", "PartieSureteNommee", "CREND_ID_CREND", Sous("CREND_",
        [
            ("ID_CREND", "Id"), ("ID_INSCR", "IdSurete"), ("ID_ADRBS", "IdAdresse"), ("NUM_ORDRE", "Ordre"), ("SUBROGE", "EstSubroge"), ("CIVILITE", "Civilite"), ("NOM", "Denomination"),
            ("RESOLUTION", "AvecResolution"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("NUM_SIREN", "Siren"), ("RCS_VILLE", "CodeGreffe"), ("PRENOMS", "Prenoms"), ("NOM_USAGE", "NomUsage"),
        ])) { Filtre = "f.Qualite = N'Creancier'", Rendues = new() { ["CREND_ID_DMCEL"] = "CASE WHEN f.DomicileElu IS NOT NULL OR f.IdAdresseDomicileElu IS NOT NULL THEN f.Id END" } },
        Domicile = new("DOMICILE_ELU", "PartieSureteNommee", "DMCEL_ID_DMCEL", Sous("DMCEL_", [("ID_DMCEL", "Id"), ("TEXTE", "DomicileElu"), ("ID_ADRBS", "IdAdresseDomicileElu")]))
            { Filtre = "f.Qualite = N'Creancier' AND (f.DomicileElu IS NOT NULL OR f.IdAdresseDomicileElu IS NOT NULL)" },
        Acteur = new("ACTEUR_INSCRIPTION", "PartieSureteNommee", "ACTINS_ID_ACTINS", Sous("ACTINS_",
        [
            ("ID_ACTINS", "Id"), ("ID_INSCR", "IdSurete"), ("CIVILITE", "Civilite"), ("PATRONYME", "Patronyme"), ("NOM_USAGE", "NomUsage"), ("PRENOMS", "Prenoms"), ("DESIGNATION", "Designation"),
            ("DENOMINATION", "Denomination"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("NUM_SIREN", "Siren"), ("DATE_DEPOT", "DateDepot"), ("NUM_DEPOT", "NumeroDepot"), ("ID_ADRBS", "IdAdresse"),
            ("RCS_VILLE", "CodeGreffe"),
        ])) { Filtre = "f.Qualite = N'Autre'" },
        Emettrice = new("EMETTRICE", "PartieSureteNommee", "EMTTC_ID_EMTTR", Sous("EMTTC_", [("ID_EMTTR", "Id"), ("ID_DSRCS", "IdDossier"), ("SIREN", "Siren"), ("TEXTE_EMETTRICE", "Denomination")]))
            { Filtre = "f.Qualite = N'SocieteEmettrice'" },
        Bien = new("BIEN_CONCERNE", "BienGreve", "BNCNC_ID_BNCNC", Sous("BNCNC_",
        [
            ("ID_BNCNC", "Id"), ("ID_INSCR", "IdSurete"), ("NUM_ORDRE", "Ordre"), ("TYPE_CATEGORIE_BIEN", "CategorieBien"), ("TYPE_BIEN", "TypeBien"), ("DESCRIPTION", "Description"), ("NOMBRE", "Nombre"),
            ("QUALITE", "Qualite"), ("VALEUR", "Valeur"), ("MARQUE", "Marque"), ("NUMERO_SERIE", "NumeroSerie"), ("NUM_IMMAT", "NumeroImmatriculation"), ("GARDIEN", "Gardien"),
            ("DESIGNATION_CONTRAT", "DesignationContrat"), ("AUTRES_ELEMENTS", "AutresElements"), ("PRIX_MATERIEL", "PrixMateriel"), ("PRIX_MARCHANDISE", "PrixMarchandise"),
            ("PRIX_ELEMENT_INCORPOREL", "PrixElementIncorporel"), ("PRIX_TOTAL", "PrixTotal"), ("ID_ADRBS", "IdAdresse"), ("DEPLACEMENT", "EstDeplacable"), ("FACT_ANNEXEE", "AvecFactureAnnexee"),
            ("DIMINUTION_PART_STOCKS", "AvecDiminutionStocks"),
        ])),
        PartsNanties = new("PARTS_NANTIES", "PartsNantiesNommees", "PRTNA_ID_PRTNA", Sous("PRTNA_",
        [
            ("ID_PRTNA", "Id"), ("ID_BNCNC", "IdBienGreve"), ("ID_ADRBS", "IdAdresse"), ("SIREN", "Siren"), ("CODE_GREFFE", "CodeGreffe"), ("DENOMINATION", "Denomination"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"),
            ("NOMBRE", "Nombre"), ("VALEUR_NOMINALE", "ValeurNominale"), ("MONNAIE", "Monnaie"), ("NUM_PARTS", "Numeros"), ("CREANCIER_AGREE", "EstCreancierAgree"),
        ])),
        Formalite = new("FORMALITE_ENDETTEMENT", "FormaliteSurete", "FMEDT_ID_FMEDT", Sous("FMEDT_",
        [
            ("ID_FMEDT", "Id"), ("ID_INSCR", "IdSurete"), ("DATE_FORMALITE", "DateFormalite"), ("NUM_REGISTRE", "NumeroRegistre"), ("VIDI_GUID", "GuidDocument"), ("VIDI_NB_PAGE", "PagesDocument"),
            ("VIDI_GUID_PJ", "GuidPieces"), ("VIDI_NB_PAGE_PJ", "PagesPieces"), ("VIDI_ARCHIVAGE_ETAT", "EtatArchivage"),
        ]))
        {
            Filtre = "f.DateFormalite IS NOT NULL",
            Rendues = new()
            {
                ["FMEDT_ID_INSCR"] = $"CASE WHEN {PasseInscription("f")} THEN f.IdSurete END", ["FMEDT_ID_MNMRG"] = "CASE WHEN f.Nature = N'Mention' THEN f.Id END",
                ["FMEDT_ID_RDTTL"] = "CASE WHEN f.Nature = N'Radiation' THEN f.Id END",
            },
        },
        Mention = new("MENTION_MARGINALE", "FormaliteSurete", "MNMRG_ID_MNMRG", Sous("MNMRG_",
            [("ID_MNMRG", "Id"), ("ID_INSCR", "IdSurete"), ("DATE", "DateEffet"), ("TYPE_MMA", "TypeMention"), ("TEXTE_MENTION", "Texte"), ("NUM_REGISTRE", "NumeroRegistre"), ("ETAT_EDIT_C", "EstEditee")]))
            { Filtre = "f.Nature = N'Mention'" },
        Radiation = new("RADIATION_TOTALE", "FormaliteSurete", "RDTTL_ID_RDTTL", Sous("RDTTL_",
            [("ID_RDTTL", "Id"), ("ID_INSCR", "IdSurete"), ("DATE_RADIATION", "DateEffet"), ("TEXTE_RADIATION", "Texte"), ("NUM_REGISTRE", "NumeroRegistre")])) { Filtre = "f.Nature = N'Radiation'" },
        Acte = new("ACTE_ENDETTEMENT", "ActeSurete", "ACEND_ID_ACEND", Sous("ACEND_",
        [
            ("ID_ACEND", "Id"), ("ID_INSCR", "IdSurete"), ("CODE_ACTE_END", "TypeActe"), ("DESIGNATION", "Designation"), ("DATE_ACTE", "DateActe"), ("AUTEUR", "Auteur"), ("LOCALISATION_AUTEUR", "LocalisationAuteur"),
            ("DATE_ENREGISTREMENT", "DateEnregistrement"), ("LIEU_ENREGISTREMENT", "LieuEnregistrement"), ("REPONSE_IMPAYE", "ReponseImpaye"), ("DUREE_VALIDITE", "DureeValidite"),
            ("CERTIFICAT_DEPOT", "AvecCertificatDepot"), ("ID_DMCOPJ", "IdPieceDemat"),
        ]))
        {
            Rendues = new()
            {
                ["ACEND_ID_MNMRG"] = "(SELECT fms.Id FROM rcs.FormaliteSurete AS fms WHERE fms.Id = f.IdFormalite AND fms.Nature = N'Mention')",
                ["ACEND_ID_RDTTL"] = "(SELECT fms.Id FROM rcs.FormaliteSurete AS fms WHERE fms.Id = f.IdFormalite AND fms.Nature = N'Radiation')",
            },
        },
        Commande = new("COMMANDE_ETAT_ENDETTEMENT", "CommandeEtatSurete", "CMDEND_ID_CMDEND", Sous("CMDEND_",
        [
            ("ID_CMDEND", "Id"), ("ID_DMND", "IdDemande"), ("ID_ENTRP", "IdIdentite"), ("ID_DBEND", "IdPartieSurete"), ("ID_INEDT", "IdSurete"), ("NUM_ENR_BTEAU", "NumeroNavire"),
            ("ID_ADRBS_CONCERNANT", "IdAdresse"), ("TYPE_INS_CMND", "TypesSurete"), ("KBIS", "AvecKbis"), ("CERTIF_NON_FAILLITE", "AvecCertificatNonFaillite"), ("ETAT_TRAITEMENT", "Etat"),
            ("DATE_EDITION", "DateEdition"), ("NUMERO_FACTURE", "NumeroFacture"),
        ])) { Rendues = new() { ["CMDEND_ORIGINE"] = "CASE f.Objet WHEN N'Entreprise' THEN 'ENTREPRISE' WHEN N'Debiteur' THEN 'DEBITEUR_END' WHEN N'Navire' THEN 'BATEAU' ELSE 'INSCRIPTION' END" } },
        Reglage = new("INSCRIPTION_PARAMETRE", "ReglageSurete", "INEDTP_ID_INEDTP", Sous("INEDTP_",
            [("ID_INEDTP", "Id"), ("TYPE_INSCRIPTION", "TypeSurete"), ("PARAM_NOM", "Nom"), ("PARAM_VALEUR", "Valeur"), ("PARAM_DATE_ACTIVATION", "DateActivation")])),
        ActeAdmis = new("COMPATIBILITE_TYPEINS_ACTEEND", "ActeParTypeSurete", "CPBTA_ID_CPBTA", Sous("CPBTA_",
            [("ID_CPBTA", "Id"), ("TYPE_INSCRIPTION", "TypeSurete"), ("CODE_ACTE_ENDETTEMENT", "TypeActe"), ("COMPATIBLE_INS", "EstAdmisInscription"), ("COMPATIBLE_RAD", "EstAdmisRadiation"), ("COMPATIBLE_AUTEUR", "EstAuteurObligatoire")])),
        PieceAdmise = new("COMPATIBILITE_FJUR_PIECE", "PieceParForme", "CPBFP_ID_CPBFP",
            [("CPBFP_ID_CPBFP", "Id"), ("CODE_FORME_JURIDIQUE", "FormeJuridique"), ("CODE_ABREGE_PIECE", "TypeActe"), ("NUM_ORDRE", "Ordre"), ("COMPATIBLE_DCA", "Exigence")]),
        Bateau = new("BATEAU", "Navire", "BTEAU_ID_BTEAU", Sous("BTEAU_",
        [
            ("ID_BTEAU", "Id"), ("IS_NAVIRE", "EstNavire"), ("IS_LAST", "EstDerniere"), ("NOM", "Nom"), ("ABREGE", "Abrege"), ("NUM_ENREGISTREMENT", "NumeroEnregistrement"),
            ("NUM_MATRICULE_DOUANE", "NumeroMatriculeDouane"), ("NUM_OMI", "NumeroOmi"), ("NUM_CIN_HIN_WIN", "NumeroCoque"), ("DATE_IMMAT", "DateImmatriculation"), ("LIEU_IMMAT", "LieuImmatriculation"),
            ("PORT", "Port"), ("REGISTRE", "Registre"), ("DOMAINE_COMMERCE", "DomaineCommerce"), ("LONGUEUR", "Longueur"), ("JAUGE", "Jauge"), ("NATIONALITE", "Nationalite"), ("NOM_GARDIEN", "NomGardien"),
            ("PROPRIETAIRE", "Proprietaire"), ("HISTORIQUE", "Historique"),
        ])),
        Coproprietaire = new("COPROPRIETE_BATEAU", "CoproprieteNavire", "COPBT_ID_COPBT", Sous("COPBT_",
            [("ID_COPBT", "Id"), ("ID_BTEAU", "IdNavire"), ("ID_ADRBS", "IdAdresse"), ("PART", "Part"), ("GERANT", "EstGerant"), ("DATE_DEB", "DateDebut")])),
        Appui = new("CONTRAT_APPUI", "ContratAppuiNomme", "COAPP_ID_COAPP", Sous("COAPP_",
            [("ID_COAPP", "Id"), ("ID_DSRCS", "IdDossier"), ("RESILIATION", "EstResilie"), ("DATE_FIN_CONTRAT", "DateFin"), ("SIREN_RESP", "Siren"), ("DENOMINATION", "Denomination"), ("ID_ADRBS", "IdAdresse")]));

    public static readonly IReadOnlyList<CarteTable> Tables =
    [
        .. Listes, Inscription, Creance, Warrant, Debiteur, Creancier, Domicile, Acteur, Emettrice, Bien, PartsNanties, Formalite, Mention, Radiation, Acte, Commande, Reglage, ActeAdmis, PieceAdmise,
        Bateau, Coproprietaire, Appui,
    ];
}

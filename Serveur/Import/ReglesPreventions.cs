namespace RigV3.Serveur.Import;

/// <summary>
/// LES PREVENTIONS, LES CREANCES, LES CHIFFRES ET LES MESURES D'INSTRUCTION (lot 22 du plan-ed72ac5b, 31/12/2026). Base/migrations/PCOL-014 a PCOL-017 ; modele-cible.md § 4.7 et 4.8 ; mesures et
/// decisions : docs/reconstruction/modele-v3/procedures.md et instances.md.
///
/// Mesure sur RIG_DEV entier le 31/12/2026 (lecture seule) : 2 338 preventions, 155 107 creances (un creancier chacune), 212 580 creances recues, 23 046 lignes de chiffres, 1 525 mesures, 8 298 operations.
/// Une prevention est CONFIDENTIELLE (code de commerce, art. L. 611-15) : ces cartes ne changent rien a qui la lit, les droits sont ceux des ecrans.
/// </summary>
public sealed class ReglesPreventions : IReglesImport
{
    public string Domaine => Audiences.Schema;

    public IEnumerable<TableImport> Tables => [.. Preventions.Tables.Select(t => t.Regle()), Creances, Experts, Participants];

    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression));

    /// <summary>La creance porte son creancier : CREANCIER_PC est fondue dans CREANCE_PC, ses colonnes et ses lignes sont controlees comme les siennes.</summary>
    private static TableImport Creances
    {
        get
        {
            ColonneReprise DuCreancier(string v2, string v3, bool code = false) => De(v3, "de son creancier", code ? $"NULLIF(cre.{v2}, '')" : $"cre.{v2}");
            string[] montants = ["AdmisSuperPrivilegie", "AdmisPrivilegieEchu", "AdmisPrivilegieNonEchu", "AdmisPrivilegieProvisionnel", "AdmisChirographaireEchu", "AdmisChirographaireNonEchu",
                "AdmisChirographaireProvisionnel", "MontantRejete"];
            var carte = Preventions.Creance;
            var regle = ReglesPersonnes.Regle("pcol.Creance", null, new OrigineV2(carte.V2, carte.CleV2,
                [
                    .. carte.Colonnes.Where(c => c.V2.StartsWith("CRNPC_", StringComparison.Ordinal)).Select(c => new ColonneReprise(c.V2, c.V3)), ReglesParties.SonNom(carte.CleV2),
                    DuCreancier("CREPC_ID_ADRBS", "IdAdresse"), DuCreancier("CREPC_ID_MNDTR", "IdMandataire"), DuCreancier("CREPC_MODE_PRESENTATION", "ModePresentation", code: true),
                    DuCreancier("CREPC_REFERENCES", "ReferencesCreancier"), DuCreancier("CREPC_REFERENCES_MAND", "ReferencesMandataire"),
                ])
                {
                    Jointure = Preventions.SonCreancier,
                    // DECLARE_* et NUM_DEPOT : vides partout dans RIG_DEV, et volontairement sans raison : pleins dans un autre greffe, ils arretent l'import en se nommant.
                    ColonnesEcartees = EcartsDeListe.Ecarter("CRNPC_", ("toujours l'euro", "MONNAIE"), ("son creancier est sur la meme ligne", "ID_CREPC")),
                    Jointes =
                    [
                        new("CREANCIER_PC", "CREPC_ID_CREPC", "CREPC_ID_CREPC = CRNPC_ID_CREPC")
                        {
                            Ecartees =
                            [
                                .. EcartsDeListe.Ecarter("CREPC_", (Organes.AdresseAncienne, "SUITE_ADRESSE_X TYPE_LIEU_X LIEU_RATTACHE_1_X LIEU_RATTACHE_2_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X " +
                                    "ID_ADRESSE_BASE_X TYPE_LIAISON_2EMEADR_X DEUXIEME_ADRESSE_X"), ("son nom et son SIREN sont dans rcs.Identite (ReglesPersonnesMesures)", "CIVILITE NOM SIREN")),
                                new("CREPC_SUBROGE", "un creancier subroge : aucun dans RIG_DEV, et la V3 ne le lit pas", "{0} = 0"),
                            ],
                            Seules = new("1 = 1", "un creancier dont la creance n'existe plus (16 dans RIG_DEV) : rien ne le montre"),
                        },
                    ],
                },
                ("IdProcedure", null), ("IdIdentite", carte.V2), ("IdAdresse", "ADRESSE_BASE"), ("IdMandataire", null), ("ModePresentation", null), ("EtatCreance", null));
            return regle with { Sommes = [.. montants.Select(m => new ControleColonne(m, $"SELECT SUM({carte.Colonnes.Single(c => c.V3 == m).V2}) FROM dbo.{carte.V2}"))] };
        }
    }

    private static TableImport Experts => ReglesPersonnes.Regle("pcol.Expert", null, new OrigineV2("EXPERT", "EXPRT_ID_EXPRT",
        [new("EXPRT_ID_EXPRT", "Id"), ReglesParties.SonNom("EXPRT_ID_EXPRT"), .. ReglesPreventions.DuRole(Preventions.Expert, "QualificationProfession")])
        {
            // Texte, naissance, specialites, domaine et reserves du juge : vides partout dans RIG_DEV, et sans raison ici : pleins ailleurs, ils arretent l'import en se nommant.
            ColonnesEcartees = EcartsDeListe.Ecarter("EXPRT_", (Organes.AdresseAncienne, "SUITE_ADRESSE_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X"),
                ("etat de la saisie de RIG v2, qu'aucun ecran de la V3 ne lit", "ETAT_INFO DATE_MAJ"), ("cases de l'inscription sur une liste, jamais cochees dans RIG_DEV", "CANDIDAT INSCRIT_LOCAL INSCRIT_CASSATION AUTRE_COUR")),
        },
        ("IdIdentite", "EXPERT"), ("IdAdresse", "ADRESSE_BASE"), ("QualificationProfession", null));

    private static TableImport Participants => ReglesPersonnes.Regle("pcol.ParticipantMesure", null, new OrigineV2("PARTICIPANT", "PRTCP_ID_PRTCP",
        [new("PRTCP_ID_PRTCP", "Id"), ReglesParties.SonNom("PRTCP_ID_PRTCP"), .. ReglesPreventions.DuRole(Preventions.Participant, "QualificationProfession", "TypeParticipant")])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("PRTCP_", (Organes.AdresseAncienne,
                "SUITE_ADRESSE_X TYPE_LIEU_X LIEU_RATTACHE_1_X LIEU_RATTACHE_2_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X ID_ADRESSE_BASE_X TYPE_LIAISON_2EMEADR_X DEUXIEME_ADRESSE_X")),
        },
        ("IdMesure", null), ("IdExpert", null), ("IdIdentite", "PARTICIPANT"), ("IdAdresse", "ADRESSE_BASE"), ("TypeParticipant", null), ("QualificationProfession", null));

    private static IEnumerable<ColonneReprise> DuRole(Organes.Role carte, params string[] videsEnNull)
        => ReglesParties.Propres(carte, videsEnNull).Where(c => c.V3 != "ComplementDenomination");
}

/// <summary>
/// LE NOM D'UN CREANCIER, D'UN EXPERT, D'UN PARTICIPANT, a la date de l'acte. Un participant rejoint l'expert de la liste que RIG v2 lui ecrit (526 sur 1 545, dont 523 du meme nom), sous le nom de ce
/// jour-la. Un creancier rejoint une societe connue sur deux preuves ensemble, le SIREN valide et le meme nom. Les autres ont chacun leur personne.
/// </summary>
public sealed class ReglesPersonnesMesures : IReglesImport
{
    public string Domaine => "rcs";

    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression));
    private static ColonneReprise Civilite(string colonne) => new(colonne, "Civilite", Conversion.VideEnNull);

    private static readonly Reunion[] CreanciersConnus = ReglesSuretes.MemeSociete(
        "SELECT x.CRNPC_ID_CRNPC AS Id, y.CREPC_SIREN AS Siren, y.CREPC_NOM AS Nom FROM dbo.CREANCE_PC AS x JOIN dbo.CREANCIER_PC AS y ON y.CREPC_ID_CREPC = x.CRNPC_ID_CREPC WHERE y.CREPC_SIREN <> ''");

    private static readonly Reunion[] ExpertsDesignes =
    [
        new("SELECT ptx.PRTCP_ID_PRTCP AS IdReunie, ptx.PRTCP_ID_EXPRT AS IdGardee FROM dbo.PARTICIPANT AS ptx JOIN dbo.EXPERT AS exx ON exx.EXPRT_ID_EXPRT = ptx.PRTCP_ID_EXPRT",
            "l'expert de la liste dont il vient") { TableV2Gardee = "EXPERT" },
    ];

    public IEnumerable<TableImport> Tables =>
    [
        ReglesSuretes.Personne("CREANCE_PC", "CRNPC_ID_CRNPC", ReglesSuretes.SelonCivilite("cre.CREPC_CIVILITE"), CreanciersConnus, jointure: Preventions.SonCreancier),
        ReglesSuretes.Identite("CREANCE_PC", "CRNPC_ID_CRNPC",
        [
            De("Civilite", "celle de son creancier", "NULLIF(cre.CREPC_CIVILITE, '')"), De("Denomination", "le nom de son creancier", "cre.CREPC_NOM"),
            De("SirenDeclare", "le SIREN de son creancier", "NULLIF(cre.CREPC_SIREN, '')"),
        ], CreanciersConnus, jointure: Preventions.SonCreancier),
        ReglesSuretes.Personne("EXPERT", "EXPRT_ID_EXPRT", ReglesSuretes.SelonCivilite("EXPRT_CIVILITE"), []),
        ReglesSuretes.Identite("EXPERT", "EXPRT_ID_EXPRT", [Civilite("EXPRT_CIVILITE"), new("EXPRT_NOM", "Denomination"), new("EXPRT_COMPLEMENT_NOM", "ComplementDenomination")], []),
        ReglesSuretes.Personne("PARTICIPANT", "PRTCP_ID_PRTCP", ReglesSuretes.SelonCivilite("PRTCP_CIVILITE"), ExpertsDesignes),
        ReglesSuretes.Identite("PARTICIPANT", "PRTCP_ID_PRTCP", [Civilite("PRTCP_CIVILITE"), new("PRTCP_NOM", "Denomination"), new("PRTCP_COMPLEMENT_NOM", "ComplementDenomination")], ExpertsDesignes),
    ];
}

/// <summary>Les cartes : l'import, et le SQL de RIG v2 range en donnee, qui y retrouve leurs noms.</summary>
public static class Preventions
{
    private const string EnvoisExpert = "la frequence des anciens envois a l'expert, vide partout dans RIG_DEV", ColonnesEnvois = "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP",
        Saisie = "reglage de l'ecran de saisie de RIG v2, que la V3 n'a pas";

    /// <summary>Le nom V3 d'une colonne V2 de ces tables (« MSINS_NUM_MESURE » -> « NumeroMesure ») : pour un code qui la nomme par morceaux. Une colonne non reprise est une faute du code.</summary>
    public static string ColonneV3(string colonneV2)
        => Tables.Cast<CarteTable>().Concat(Roles).Select(t => t.ColonneV3(colonneV2)).FirstOrDefault(c => c is not null)
           ?? throw new ArgumentException($"{colonneV2} n'est pas reprise par les cartes des preventions et des mesures.", nameof(colonneV2));

    /// <summary>La colonne lue sous son ancien nom (« t.TypeMesure AS MSINS_TYPE_MESURE ») : pour un code qui compose ce nom par morceaux.</summary>
    public static string Lue(string alias, string colonneV2) => $"{alias}.{ColonneV3(colonneV2)} AS {colonneV2}";

    private static readonly Conversion Non = new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)");

    private static Dictionary<string, Conversion> Vides(params string[] colonnes) => colonnes.ToDictionary(c => c, _ => Conversion.VideEnNull);

    // ------------------------------------------------------------------------------------------------ Les listes

    private static readonly Audiences.Table EtatCreance = Decisions.Liste("ETAT_CREANCE", "EtatCreance", "R_ETATCREANC_",
        Decisions.Nommes(("CREANCE_PC", "CRNPC_ETAT_CREANCE"), ("CREANCE_TRANSITOIRE", "CRTRA_ETAT_CREANCE")), []);

    private static readonly Audiences.Table TypeMesure = Decisions.Liste("TYPE_MESURE", "TypeMesure", "R_TYPEMESURE_",
        Decisions.Nommes(("MESURE", "MSINS_TYPE_MESURE"), ("TYPE_DECISION", "R_TYPEDECISI_TYPE_MESURE_LIE")), [],
        (Saisie, "TYPE_METIER AVEC_COMPTE AVEC_PARTICIPANT AVEC_JUGE TYPE_PARTICIPANT TYPE_PARTICIPANT_OUI CODE_EVE_PRO_CREA"));

    private static readonly Audiences.Table TypeOperationMesure = Decisions.Liste("TYPE_OPERATION", "TypeOperationMesure", "R_TYPEOPERAT_",
        Decisions.Nommes(("COMPTE_MESURE", "CPTME_TYPE_OPERATION")), [("CODE_EVE_PRO", "TypeEvenement")]) with
        {
            Liens = ["TypeEvenement"], Conversions = Vides("R_TYPEOPERAT_CODE_EVE_PRO"),
        };

    private static readonly Audiences.Table TypeParticipant = Decisions.Liste("TYPE_PARTICIPANT", "TypeParticipant", "R_TYPEPARTIC_",
        Decisions.Nommes(("PARTICIPANT", "PRTCP_TYPE_PARTICIPANT")), [], (Saisie, "LISTE_EXPERT"));

    private static readonly Audiences.Table TypePrevention = Decisions.Liste("TYPE_PRV", "TypePrevention", "R_TYPEPRV_", Decisions.Nommes(("PREVENTION", "PREVE_TYPE_PRV")), []);

    private static readonly Audiences.Table TypeChiffre = SansN(Decisions.Liste("CODE_CHIFFRE", "TypeChiffre", "R_CODECHIFFR_", Decisions.Nommes(("AUTRE_CHIFFRE", "ACHFF_CODE_CHIFFRE")),
        [("TAXE", "EstTaxe"), ("ACOMPTE", "EstAcompte")], (EnvoisExpert, ColonnesEnvois), (Saisie, "AVEC_MONTANT AVEC_NOMBRE")));

    private static readonly Audiences.Table TypeEtapeCalendrier = new("CODE_ETAPE_CALENDRIER", "TypeEtapeCalendrier", "R_CODEETAPEC_VALEUR",
    [
        ("R_CODEETAPEC_VALEUR", "Code"), ("R_CODEETAPEC_LIBELLE_ECRAN", "Libelle"), ("R_CODEETAPEC_ABREGE_EDIT", "LibelleAbrege"), ("R_CODEETAPEC_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_CODEETAPEC_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEETAPEC_UTILISABLE_SAISIE", "EstActif"),
    ])
    {
        EstListe = true,
        HorsListe = Decisions.Nommes(("ETAPE_CALENDRIER", "ETPCA_CODE_ETAPE_CALENDRIER"), ("LISTE_CODE_ETAPE_CALENDRIER", "LCETPCAL_CODE_ETAPE_CALENDRIER")),
        Ecartees = EcartsDeListe.Ecarter("R_CODEETAPEC_", (EcartsDeListe.AncienCode, "SYNONYME ISO"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"), (EcartsDeListe.Partenaire, "INFOGREFFE")),
    };

    private static readonly Audiences.Table ModePresentation = Decisions.Liste("MODE_PRESENTATION", "ModePresentation", "R_MODEPRESEN_",
        Decisions.Nommes(("PARTIE", "PRT_MODE_PRESENTATION"), ("REPERTORIE", "PRTRP_MODE_PRESENTATION"), ("CREANCIER_PC", "CREPC_MODE_PRESENTATION")),
        [
            ("SAISIE_REPRESENTANT", "AvecRepresentant"), ("SAISIE_ASSISTANT", "AvecAssistant"), ("DOC_DEMANDEUR", "DocumentDemandeur"), ("DOC_DEFENDEUR", "DocumentDefendeur"),
            ("DOC_MAND_DEMANDEUR", "DocumentMandataireDemandeur"), ("DOC_MAND_DEFENDEUR", "DocumentMandataireDefendeur"),
        ], (Saisie, "NON_COMPARANT TEXTE_PRESENTATION")) with
        {
            Conversions = new() { ["R_MODEPRESEN_SAISIE_REPRESENTANT"] = Non, ["R_MODEPRESEN_SAISIE_ASSISTANT"] = Non },
        };

    private static readonly Audiences.Table QualiteJuridiction = Decisions.Liste("QUALIF_JURIDICTION", "QualiteJuridiction", "R_QUALIFJURI_",
        Decisions.Nommes(("INSTANCE", "INSTN_QUALIF_JURIDICTION"), ("CODE_AFFAIRE", "R_CODEAFFAIR_QUALIF_JURIDICTION"), ("VOIE_RECOURS", "VRCRS_QUALIF_JURIDICTION")), [], (Saisie, "JUGES_POSSIBLES JUGES_EXCLUS"));

    private static readonly Audiences.Table QualiteProcedure = SansN(Decisions.Liste("QUALIF_PROCEDURE", "QualiteProcedure", "R_QUALIFPROC_",
        Decisions.Nommes(("INSTANCE", "INSTN_QUALIF_PROCEDURE"), ("CODE_AFFAIRE", "R_CODEAFFAIR_QUALIF_PROCEDURE")), [], (EnvoisExpert, ColonnesEnvois), (Saisie, "ORIENTATION")));

    private static readonly Audiences.Table OrigineInstance = new("DEMAT_ORIGINE", "OrigineInstance", "DEMOR_VALEUR", [("DEMOR_VALEUR", "Code"), ("DEMOR_LIBELLE", "Libelle"), ("DEMOR_TRIDIG", "EstTribunalDigital")])
    {
        EstListe = true, HorsListe = Decisions.Nommes(("INSTANCE", "INSTN_DEMAT_ORIGINE")),
        Ecartees = EcartsDeListe.Ecarter("DEMOR_", ("de quel ancien portail vient l'instance : aucun ecran de la V3 ne le lit, le code le dit", "IPDEMAT RPVA")),
    };

    /// <summary>Deux listes de RIG v2 ont un nom de colonne coupe a trente lettres (DATE_DESACTIVATIO).</summary>
    private static Audiences.Table SansN(Audiences.Table liste)
        => liste with { Ecartees = [.. liste.Ecartees.Select(e => e.V2.EndsWith("_DATE_DESACTIVATION", StringComparison.Ordinal) ? e with { V2 = e.V2[..^1] } : e)] };

    // ------------------------------------------------------------------------------------------------ La prevention, le calendrier, les juges

    public static readonly Audiences.Table Prevention = new("PREVENTION", "Prevention", "PREVE_ID_PREVE",
    [
        ("PREVE_ID_PREVE", "Id"), ("PREVE_NUM_PRV", "NumeroPrevention"), ("PREVE_TYPE_PRV", "TypePrevention"), ("PREVE_ID_DSRCS", "IdDossier"), ("PREVE_ID_RPRTR", "IdIdentite"), ("PREVE_ID_ADRBS", "IdAdresse"),
        ("PREVE_ID_CLIEN", "IdClient"), ("PREVE_ID_PYEUR", "IdPayeur"), ("PREVE_ID_PREVE_JOINTE", "IdPreventionJointe"), ("PREVE_LIEN_PRINCIPALE", "LienProcedure"), ("PREVE_NOM_AFFAIRE", "NomAffaire"),
        ("PREVE_CODE_ACTE_PROCE", "TypeActeProcedure"), ("PREVE_DATE_ACTE", "DateActe"), ("PREVE_DATE_OUVERTURE", "DateOuverture"), ("PREVE_DATE_CESS_PAIEMENT", "DateCessationPaiements"),
        ("PREVE_CODE_SOLUTION", "Solution"), ("PREVE_DATE_SOLUTION", "DateSolution"), ("PREVE_CODE_SOLUTION_2", "SecondeSolution"), ("PREVE_DATE_SOLUTION_2", "DateSecondeSolution"),
        ("PREVE_CODE_CLOTURE", "MotifCloture"), ("PREVE_DATE_CLOTURE", "DateCloture"), ("PREVE_CATEGORIE_JURIDIQUE", "CategorieJuridique"), ("PREVE_NOMBRE_ETABLISSEMENT", "NombreEtablissements"),
        ("PREVE_INSCRIT_REGISTRE_METIER", "EstInscriteMetiers"), ("PREVE_NUM_RM", "NumeroMetiers"), ("PREVE_DEPARTEMENT_RM", "DepartementMetiers"), ("PREVE_RM_DEPENDANT", "DependanceMetiers"),
        ("PREVE_TAE", "EstTae"), ("PREVE_TOP_EXPERIAN", "EstEnvoyeeExperian"), ("PREVE_DATE_EXPERIAN", "EnvoyeeExperianLe"),
        ("PREVE_NUMERO_SOURCE", "NumeroSource"), ("PREVE_DATE_MAJ", "ModifieeLe"),
    ])
    {
        Jointure = $"{Clients.ClientConnu("PREVE_ID_CLIEN")} {Clients.PayeurConnu("PREVE_ID_PYEUR")}",
        Liens = ["TypePrevention", "IdDossier", "IdIdentite", "IdAdresse", "IdClient", "IdPayeur", "IdPreventionJointe", "LienProcedure", "TypeActeProcedure", "Solution", "SecondeSolution", "MotifCloture", "CategorieJuridique"],
        Visees = new() { ["IdDossier"] = LienImport.SelonLaLigne, ["IdIdentite"] = "ENTREPRISE", ["IdAdresse"] = "ADRESSE_BASE" },
        Numeros = ["NumeroPrevention"],
        Conversions = new(Vides("PREVE_LIEN_PRINCIPALE", "PREVE_CODE_ACTE_PROCE", "PREVE_CODE_SOLUTION", "PREVE_CODE_SOLUTION_2", "PREVE_CODE_CLOTURE", "PREVE_CATEGORIE_JURIDIQUE"))
        {
            ["PREVE_ID_DSRCS"] = Conversion.LUnOuLAutre(("DOSSIER_RCS", "PREVE_ID_DSRCS"), ("NON_INSCRIT", "PREVE_ID_NINSC")) with { Vides = "PREVE_ID_DSRCS IS NULL AND PREVE_ID_NINSC IS NULL" },
            ["PREVE_ID_CLIEN"] = Clients.LeClient, ["PREVE_ID_PYEUR"] = Clients.LePayeur,
        },
        Rendues = new()
        {
            ["PREVE_ID_DSRCS"] = "(SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier AND dos.Genre = N'Rcs')",
            ["PREVE_ID_NINSC"] = "(SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier)",
        },
        Ecartees =
        [
            .. EcartsDeListe.Ecarter("PREVE_",
                ("le non-inscrit est le dossier du debiteur (IdDossier)", "ID_NINSC"), (EcartsDeListe.Partenaire, "ETAT_VAX DATE_MAJ_INFOG DATE_MAJ_INTERG"),
                ("etat de la saisie et compteur d'enregistrements de RIG v2, qu'aucun ecran de la V3 ne lit", "ETAT_INFO COMPTEUR_MAJ"),
                ("faux partout dans RIG_DEV (2 338 sur 2 338) : la prevention principale se lit par le lien (IdPreventionJointe, LienProcedure)", "PRV_PRINCIPALE"),
                ("date de la jonction (4 preventions) : la prevention jointe la dit, aucun ecran ne lit la date", "DATE_JONCTION"),
                (Organes.AdresseAncienne, "SUITE_ADRESSE_X TYPE_LIEU LIEU_RATTACHE_1 LIEU_RATTACHE_2 BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X")),
        ],
    };

    private static readonly Audiences.Table EtapeCalendrier = new("ETAPE_CALENDRIER", "EtapeCalendrier", "ETPCA_ID_ETPCA",
    [
        ("ETPCA_ID_ETPCA", "Id"), ("ETPCA_ID_INSTN", "IdInstance"), ("ETPCA_NUM_ORDRE", "Ordre"), ("ETPCA_CODE_ETAPE_CALENDRIER", "TypeEtapeCalendrier"), ("ETPCA_DATE", "DateEtape"), ("ETPCA_LIBELLE", "Libelle"),
    ])
    { Liens = ["IdInstance", "TypeEtapeCalendrier"], Conversions = Vides("ETPCA_CODE_ETAPE_CALENDRIER") };

    private static readonly Audiences.Table ModeleCalendrier = new("LISTE_CODE_ETAPE_CALENDRIER", "ModeleCalendrier", "LCETPCAL_ID_LCETPCAL",
    [
        ("LCETPCAL_ID_LCETPCAL", "Id"), ("LCETPCAL_CALENDRIER", "Calendrier"), ("LCETPCAL_NUM_ETAPE", "NumeroEtape"), ("LCETPCAL_CODE_ETAPE_CALENDRIER", "TypeEtapeCalendrier"), ("LCETPCAL_DELAI", "Delai"),
        ("LCETPCAL_TYPE_CLASSEMENT", "TypeClassement"), ("LCETPCAL_CODE_EVE_PRO", "TypeEvenement"), ("LCETPCAL_CHAMBRE", "Chambre"), ("LCETPCAL_SECTION", "Section"), ("LCETPCAL_NB_JOUR_RECH_AUD", "JoursRechercheAudience"),
    ])
    {
        Liens = ["Calendrier", "TypeEtapeCalendrier", "TypeClassement", "TypeEvenement", "Chambre", "Section"],
        Conversions = Vides("LCETPCAL_TYPE_CLASSEMENT", "LCETPCAL_CODE_EVE_PRO", "LCETPCAL_CHAMBRE", "LCETPCAL_SECTION"),
    };

    private static readonly Audiences.Table InstanceMagistrat = new("INSTANCE_JUGE", "InstanceMagistrat", "JUGIN_ID_JUGIN",
        [("JUGIN_ID_JUGIN", "Id"), ("JUGIN_ID_INSTN", "IdInstance"), ("JUGIN_ID_JUG", "IdJuge"), ("JUGIN_QUALIF_JUGE", "Qualite"), ("JUGIN_NUM_ORDRE", "Ordre")])
    { Liens = ["IdInstance", "IdJuge"], Visees = new() { ["IdJuge"] = "JUGE" } };

    private static readonly Audiences.Table DossierJudiciaire = new("DOSSIER_JUDICIAIRE", "DossierJudiciaire", "DSJUD_ID_DSJUD",
        [("DSJUD_ID_DSJUD", "Id"), ("DSJUD_NUM_DOSSIER", "Numero"), ("DSJUD_NOM_DOSSIER", "Nom")]) { Numeros = ["Numero"] };

    private static readonly Audiences.Table Occultation = new("DECISION_JUDICIAIRE_OCCULTATIONS", "Occultation", "DJOC_ID_DJOC",
    [
        ("DJOC_ID_DJOC", "Id"), ("DJOC_ID_DCJDC", "IdDecision"), ("DJOC_INTERET_PARTICULIER", "AInteretParticulier"), ("DJOC_OCCULTER_PM", "OcculterPersonnesMorales"), ("DJOC_OCCULTER_PPM", "OcculterPersonnesPhysiques"),
        ("DJOC_OCCULTER_ADRESSE", "OcculterAdresses"), ("DJOC_OCCULTER_DATE_CIVILES", "OcculterDatesCiviles"), ("DJOC_OCCULTER_PLAQUE_IMMATRICULATION", "OcculterPlaques"), ("DJOC_OCCULTER_CADASTRE", "OcculterCadastre"),
        ("DJOC_OCCULTER_NUMERO_IDENTIFICATION", "OcculterIdentifiants"), ("DJOC_OCCULTER_COORDONNEES_ELECTRONIQUES", "OcculterCoordonnees"), ("DJOC_OCCULTER_NOM_JUGE_GREFFIER", "OcculterMagistrats"),
        ("DJOC_OCCULTER_MOTIFS", "OcculterMotifs"), ("DJOC_OCCULTER_MOTIFS_SECRET_AFFAIRES", "OcculterSecretAffaires"),
    ])
    { Liens = ["IdDecision"] };

    private static readonly Audiences.Table MotOcculte = new("DECISION_JUDICIAIRE_OCCULTATIONS_MOTS", "MotOcculte", "DJOM_ID_DJOM",
        [("DJOM_ID_DJOM", "Id"), ("DJOM_ID_DJOC", "IdOccultation"), ("DJOM_MOTS", "Mot"), ("DJOM_A_MASQUER", "AMasquer")]) { Liens = ["IdOccultation"] };

    // ------------------------------------------------------------------------------------------------ Les creances, les chiffres, les actifs

    /// <summary>Ce qu'un mandataire ecrit dans son fichier, tel qu'il l'ecrit : treize audiences sur 212 580 lignes n'existent plus.</summary>
    private static readonly Audiences.Table CreanceRecue = new("CREANCE_TRANSITOIRE", "CreanceRecue", "CRTRA_ID_CRTRA",
    [
        ("CRTRA_ID_CRTRA", "Id"), ("CRTRA_DATE_CREATION", "RecueLe"), ("CRTRA_DATE_INSERTION_RIG", "IntegreeLe"), ("CRTRA_NOM_FICHIER", "NomFichier"), ("CRTRA_TYPE_FICHIER", "TypeFichier"),
        ("CRTRA_AUTEUR_IMPORT", "AuteurImport"), ("CRTRA_NUM_PC", "NumeroProcedure"), ("CRTRA_NOM_DEBITEUR", "NomDebiteur"), ("CRTRA_CIVILITE_CR", "CiviliteCreancier"), ("CRTRA_NOM_CR", "NomCreancier"),
        ("CRTRA_SIREN", "SirenCreancier"), ("CRTRA_LIGNE_ADRESSE_CR", "LigneAdresseCreancier"), ("CRTRA_SUITE_ADRESSE_CR", "SuiteAdresseCreancier"), ("CRTRA_CP_CR", "CodePostalCreancier"),
        ("CRTRA_VILLE_CR", "VilleCreancier"), ("CRTRA_PAYS_CR", "PaysCreancier"), ("CRTRA_ID_ADRBS_CR", "IdAdresseCreancier"), ("CRTRA_REFERENCES_CR", "ReferencesCreancier"), ("CRTRA_CIVILITE_MAND", "CiviliteMandataire"),
        ("CRTRA_NOM_MAND", "NomMandataire"), ("CRTRA_LIGNE_ADRESSE_MAND", "LigneAdresseMandataire"), ("CRTRA_SUITE_ADRESSE_MAND", "SuiteAdresseMandataire"), ("CRTRA_CP_MAND", "CodePostalMandataire"),
        ("CRTRA_VILLE_MAND", "VilleMandataire"), ("CRTRA_PAYS_MAND", "PaysMandataire"), ("CRTRA_ID_ADRBS_MAND", "IdAdresseMandataire"), ("CRTRA_ID_MNDTR", "IdMandataire"), ("CRTRA_REF_MAND", "ReferencesMandataire"),
        ("CRTRA_ETAT_CREANCE", "EtatCreance"), ("CRTRA_TOTAL_DECLARE", "TotalDeclare"), ("CRTRA_DECLARE_PRIVI_ECHU", "DeclarePrivilegieEchu"), ("CRTRA_DECLARE_PRIVI_NONECHU", "DeclarePrivilegieNonEchu"),
        ("CRTRA_DECLARE_CHIRO_ECHU", "DeclareChirographaireEchu"), ("CRTRA_DECLARE_CHIRO_NONECHU", "DeclareChirographaireNonEchu"), ("CRTRA_ADMIS_SUPER_PRIVI_ECHU", "AdmisSuperPrivilegie"),
        ("CRTRA_ADMIS_PRIVI_ECHU", "AdmisPrivilegieEchu"), ("CRTRA_ADMIS_PRIVI_NONECHU", "AdmisPrivilegieNonEchu"), ("CRTRA_ADMIS_PRIVI_PROVISIONNEL", "AdmisPrivilegieProvisionnel"),
        ("CRTRA_ADMIS_CHIRO_ECHU", "AdmisChirographaireEchu"), ("CRTRA_ADMIS_CHIRO_NONECHU", "AdmisChirographaireNonEchu"), ("CRTRA_ADMIS_CHIRO_PROVISIONNEL", "AdmisChirographaireProvisionnel"),
        ("CRTRA_REJETE", "MontantRejete"), ("CRTRA_NATURE_CREANCE_ADM", "NatureAdmise"), ("CRTRA_NATURE_PRIVI", "NaturePrivilegiee"), ("CRTRA_NATURE_CHIRO", "NatureChirographaire"), ("CRTRA_NATURE_PROVI", "NatureProvisionnelle"),
        ("CRTRA_NATURE_NONECHU", "NatureNonEchue"), ("CRTRA_NATURE_CONTESTATION", "NatureContestation"), ("CRTRA_ARTICLE", "Article"), ("CRTRA_OBSERVATIONS", "Observations"), ("CRTRA_CREANCE_IS_CONTESTE", "EstContestee"),
        ("CRTRA_DEFAUT_REPONSE", "ADefautReponse"), ("CRTRA_INTEG_APRES", "EstIntegreeApres"), ("CRTRA_ID_CAB", "IdAudience"), ("CRTRA_TYPE_CLASSEMENT", "TypeClassement"), ("CRTRA_DATE_CONVOCATION", "DateConvocation"),
        ("CRTRA_HEURE_CONVOC", "HeureConvocation"), ("CRTRA_LIEU_CONTEST_CREANCE", "LieuConvocation"), ("CRTRA_DATE_ACTE", "DateActe"), ("CRTRA_NATURE_ERREUR", "NatureErreur"), ("CRTRA_ERREUR_INTEGRATION", "ErreurIntegration"),
    ])
    {
        Liens = ["IdAdresseCreancier", "IdAdresseMandataire", "IdMandataire", "EtatCreance", "IdAudience", "TypeClassement"],
        Visees = new() { ["IdAdresseCreancier"] = "ADRESSE_BASE", ["IdAdresseMandataire"] = "ADRESSE_BASE" },
        Jointure = "LEFT JOIN (SELECT ax.AUDNC_ID_ADNC AS IdAudienceTenue FROM dbo.AUDIENCE_CABINET AS ax) AS aud ON aud.IdAudienceTenue = CRTRA_ID_CAB",
        Conversions = new(Vides("CRTRA_ETAT_CREANCE", "CRTRA_TYPE_CLASSEMENT"))
        {
            ["CRTRA_ID_CAB"] = new("l'audience, si elle existe encore", "aud.IdAudienceTenue") { Vides = "aud.IdAudienceTenue IS NULL" },
        },
        Sommes = ["TotalDeclare", "DeclarePrivilegieEchu", "DeclarePrivilegieNonEchu", "DeclareChirographaireEchu", "DeclareChirographaireNonEchu", "AdmisSuperPrivilegie", "AdmisPrivilegieEchu", "AdmisPrivilegieNonEchu",
            "AdmisPrivilegieProvisionnel", "AdmisChirographaireEchu", "AdmisChirographaireNonEchu", "AdmisChirographaireProvisionnel", "MontantRejete"],
    };

    private static readonly Audiences.Table ChiffresProcedure = new("CHIFFRES_PC", "ChiffresProcedure", "CHFPC_ID_CHFFP",
    [
        ("CHFPC_ID_CHFFP", "Id"), ("CHFPC_ID_PRCLL", "IdProcedure"), ("CHFPC_ID_PREVE", "IdPrevention"), ("CHFPC_SALARIES_OUVERTURE", "SalariesOuverture"), ("CHFPC_SALARIES_PLAN", "SalariesPlan"),
        ("CHFPC_CHIFFRE_AFFAIRE", "ChiffreAffaires"), ("CHFPC_MONNAIE", "Monnaie"), ("CHFPC_ACTIF_DECLARE", "ActifDeclare"), ("CHFPC_ACTIF_VERIFIE", "ActifVerifie"), ("CHFPC_DECLARE_CHIRO", "DeclareChirographaire"),
        ("CHFPC_DECLARE_PRIVI", "DeclarePrivilegie"), ("CHFPC_DECLARE_SUPERPRIVI", "DeclareSuperPrivilegie"), ("CHFPC_DECLARE_TOTAL", "DeclareTotal"), ("CHFPC_VERIFIE_CHIRO", "VerifieChirographaire"),
        ("CHFPC_VERIFIE_PRIVI", "VerifiePrivilegie"), ("CHFPC_VERIFIE_SUPERPRIVI", "VerifieSuperPrivilegie"), ("CHFPC_VERIFIE_TOTAL", "VerifieTotal"), ("CHFPC_AGE_ENTREPRISE", "AgeEntreprise"),
        ("CHFPC_POURSUITE_ACTIVITE", "AvecPoursuiteActivite"), ("CHFPC_COMITE_ENTREPRISE", "AvecComiteEntreprise"), ("CHFPC_DELEGUES_PERSONNEL", "AvecDeleguesPersonnel"), ("CHFPC_DEMANDE_LJ", "AvecDemandeLiquidation"),
        ("CHFPC_COMITE_CREANCIER", "AvecComiteCreanciers"), ("CHFPC_NB_CREANCES", "NombreCreances"),
    ])
    {
        Liens = ["IdProcedure", "IdPrevention", "Monnaie"], Conversions = Vides("CHFPC_MONNAIE"),
        Sommes = ["ChiffreAffaires", "ActifDeclare", "ActifVerifie", "DeclareChirographaire", "DeclarePrivilegie", "DeclareSuperPrivilegie", "DeclareTotal", "VerifieChirographaire", "VerifiePrivilegie",
            "VerifieSuperPrivilegie", "VerifieTotal"],
    };

    private static readonly Audiences.Table AutreChiffre = new("AUTRE_CHIFFRE", "AutreChiffre", "ACHFF_ID_ACHFF",
    [
        ("ACHFF_ID_ACHFF", "Id"), ("ACHFF_ID_CHFFP", "IdChiffresProcedure"), ("ACHFF_NUM_ORDRE", "Ordre"), ("ACHFF_CODE_CHIFFRE", "TypeChiffre"), ("ACHFF_LOGIQUE_EXERCICE", "EstLogiqueExercice"), ("ACHFF_DATE", "DateChiffre"),
        ("ACHFF_DUREE", "Duree"), ("ACHFF_NOMBRE", "Nombre"), ("ACHFF_MONNAIE", "Monnaie"), ("ACHFF_HORS_TAXE", "EstHorsTaxe"), ("ACHFF_MONTANT", "Montant"), ("ACHFF_MONTANT_ANTERIEUR", "MontantAnterieur"),
        ("ACHFF_FONCTION_PC", "FonctionOrgane"), ("ACHFF_ABREGE_ORGANE", "AbregeOrgane"),
    ])
    {
        Liens = ["IdChiffresProcedure", "TypeChiffre", "Monnaie", "FonctionOrgane"], Sommes = ["Nombre", "Montant", "MontantAnterieur"],
        Conversions = new(Vides("ACHFF_MONNAIE", "ACHFF_FONCTION_PC")) { ["ACHFF_NOMBRE"] = Conversion.EnType("decimal(19,4)") },
    };

    private static readonly Audiences.Table ElementActif = new("ELEMENT_ACTIF", "ElementActif", "ELMAC_ID_ELMAC",
    [
        ("ELMAC_ID_ELMAC", "Id"), ("ELMAC_ID_PRCLL", "IdProcedure"), ("ELMAC_NUM_ORDRE", "Ordre"), ("ELMAC_AREPRENDRE", "EstAReprendre"),
        ("ELMAC_MONNAIE", "Monnaie"), ("ELMAC_DATE_LIMITE", "DateLimite"), ("ELMAC_DATE_DECISION", "DateDecision"), ("ELMAC_CEDE", "EstCede"),
        ("ELMAC_CESSIONNAIRE", "Cessionnaire"),
    ])
    { Liens = ["IdProcedure", "Monnaie"], Conversions = Vides("ELMAC_MONNAIE") };

    // ------------------------------------------------------------------------------------------------ Les mesures

    public static readonly Audiences.Table Mesure = new("MESURE", "Mesure", "MSINS_ID_MSINS",
    [
        ("MSINS_ID_MSINS", "Id"), ("MSINS_NUMERO_SOURCE", "NumeroSource"), ("MSINS_ID_INSTN", "IdInstance"), ("MSINS_ID_DCJDC", "IdDecision"), ("MSINS_NUM_ORDRE", "Ordre"), ("MSINS_ID_JUG", "IdJuge"),
        ("MSINS_TYPE_MESURE", "TypeMesure"), ("MSINS_NUM_MESURE", "NumeroMesure"), ("MSINS_INFORMATIONS", "Informations"), ("MSINS_COUT_PREV_EXPERTISE", "CoutPrevu"), ("MSINS_DATE_OUVERTURE", "DateOuverture"),
        ("MSINS_DATE_LIM_DEPOT_RAPPORT", "DateLimiteRapport"), ("MSINS_DATE_PREV_DEPOT_RAPPORT", "DatePrevueRapport"), ("MSINS_DATE_DEPOT_RAPPORT", "DateDepotRapport"), ("MSINS_DATE_LIM_DEPOT_DILIGENCES", "DateLimiteDiligences"),
        ("MSINS_DATE_DEPOT_DILIGENCES", "DateDepotDiligences"), ("MSINS_DATE_SANS_SUITE", "DateSansSuite"), ("MSINS_DATE_CADUCITE", "DateCaducite"), ("MSINS_DATE_CLOTURE", "DateCloture"),
    ])
    {
        // ETAT_MESURE : vide partout dans RIG_DEV, sans raison ici : pleine dans un autre greffe, elle arrete l'import en se nommant.
        Liens = ["IdInstance", "IdDecision", "IdJuge", "TypeMesure"], Visees = new() { ["IdJuge"] = "JUGE" }, Numeros = ["NumeroMesure"], Sommes = ["CoutPrevu"],
    };

    private static readonly Audiences.Table OperationMesure = new("COMPTE_MESURE", "OperationMesure", "CPTME_ID_CPTME",
    [
        ("CPTME_ID_CPTME", "Id"), ("CPTME_ID_MSINS", "IdMesure"), ("CPTME_TYPE_OPERATION", "TypeOperationMesure"), ("CPTME_ID_PRT", "IdPartie"), ("CPTME_ID_PRTCP", "IdParticipant"), ("CPTME_ID_CPTME_LIE", "IdOperationLiee"),
        ("CPTME_ID_CPTME_2", "IdSecondeOperationLiee"),
        ("CPTME_DATE", "OpereeLe"), ("CPTME_DATE_LIMITE", "LimiteLe"), ("CPTME_MONTANT_TTC", "MontantTtc"), ("CPTME_MONTANT_TVA", "MontantTva"), ("CPTME_ACQUITTE", "EstAcquittee"), ("CPTME_DATE_RELANCE", "RelanceeLe"),
        ("CPTME_NIVEAU_RELANCE", "NiveauRelance"), ("CPTME_DATE_POINTAGE", "PointeeLe"), ("CPTME_REFERENCE_POINTAGE", "ReferencePointage"), ("CPTME_LIBELLE", "Libelle"), ("CPTME_NOM_TIREUR", "NomTireur"),
        ("CPTME_BANQUE_TIREUR", "BanqueTireur"), ("CPTME_NUM_TITRE", "NumeroTitre"), ("CPTME_ID_BANQU", "IdBanque"), ("CPTME_MODE_PAIEMENT", "ModePaiement"),
    ])
    {
        Liens = ["IdMesure", "TypeOperationMesure", "IdPartie", "IdParticipant", "IdOperationLiee", "IdSecondeOperationLiee", "IdBanque"], Visees = new() { ["IdBanque"] = Banques.DesExpertises.V2 }, Sommes = ["MontantTtc", "MontantTva"],
        Ecartees = EcartsDeListe.Ecarter("CPTME_", ("toujours l'euro", "MONNAIE")),
    };

    /// <summary>Ce que l'import reprend tel quel, une ligne V2 pour une ligne neuve.</summary>
    public static readonly Audiences.Table[] Tables =
    [
        EtatCreance, TypeMesure, TypeOperationMesure, TypeParticipant, TypePrevention, TypeChiffre, TypeEtapeCalendrier, ModePresentation, QualiteJuridiction, QualiteProcedure, OrigineInstance,
        Prevention, EtapeCalendrier, ModeleCalendrier, InstanceMagistrat, DossierJudiciaire, Occultation, MotOcculte, CreanceRecue, ChiffresProcedure, AutreChiffre, ElementActif, Mesure, OperationMesure,
    ];

    // ------------------------------------------------------------------------------------------------ Ce que le code lit : une vue, le nom a cote du role

    internal const string SonCreancier = "LEFT JOIN dbo.CREANCIER_PC AS cre ON cre.CREPC_ID_CREPC = CRNPC_ID_CREPC";

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    public static readonly Organes.Role
        Creance = new("CREANCE_PC", "CreanceNommee", "CRNPC_ID_CRNPC", Sous("CRNPC_",
        [
            ("ID_CRNPC", "Id"), ("ID_PRCLL", "IdProcedure"), ("NUM_ORDRE", "Ordre"), ("ETAT_CREANCE", "EtatCreance"), ("NATURE_CREANCE", "NatureCreance"), ("NATURE_CREANCE_ADM", "NatureAdmise"),
            ("ADMIS_SUPER_PRIVI_ECHU", "AdmisSuperPrivilegie"), ("ADMIS_PRIVI_ECHU", "AdmisPrivilegieEchu"), ("ADMIS_PRIVI_NONECHU", "AdmisPrivilegieNonEchu"),
            ("ADMIS_PRIVI_PROVISIONNEL", "AdmisPrivilegieProvisionnel"), ("ADMIS_CHIRO_ECHU", "AdmisChirographaireEchu"), ("ADMIS_CHIRO_NONECHU", "AdmisChirographaireNonEchu"),
            ("ADMIS_CHIRO_PROVISIONNEL", "AdmisChirographaireProvisionnel"), ("REJETE", "MontantRejete"), ("DATE_ENVOI", "EnvoyeeLe"), ("OBSERVATIONS", "Observations"),
        ]), "Creance") { Rendues = new() { ["CRNPC_ID_CREPC"] = "f.Id" } },
        Expert = new("EXPERT", "ExpertNomme", "EXPRT_ID_EXPRT", Sous("EXPRT_",
        [
            ("ID_EXPRT", "Id"), ("ID_ADRBS", "IdAdresse"), ("ABREGE", "Abrege"), ("CIVILITE", "Civilite"), ("NOM", "Denomination"), ("COMPLEMENT_NOM", "ComplementDenomination"),
            ("QUALIF_PROFESSION", "QualificationProfession"), ("ADRESSE_MAIL", "Courriel"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"), ("EST_ACTIF", "EstActif"),
        ]), "Expert"),
        Participant = new("PARTICIPANT", "ParticipantNomme", "PRTCP_ID_PRTCP", Sous("PRTCP_",
        [
            ("ID_PRTCP", "Id"), ("ID_MSINS", "IdMesure"), ("NUM_ORDRE", "Ordre"), ("ID_EXPRT", "IdExpert"), ("ID_ADRBS", "IdAdresse"), ("CIVILITE", "Civilite"), ("NOM", "Denomination"),
            ("COMPLEMENT_NOM", "ComplementDenomination"), ("DATE_REPONSE", "DateReponse"), ("ACTIF", "EstActif"), ("QUALIF_PROFESSION", "QualificationProfession"), ("ADRESSE_MAIL", "Courriel"),
            ("TYPE_PARTICIPANT", "TypeParticipant"),
        ]), "ParticipantMesure");

    public static readonly Organes.Role[] Roles = [Creance, Expert, Participant];

    /// <summary>Un creancier n'a plus de table a lui : c'est le nom de sa creance (<see cref="ModeleNeuf"/>, SQL de RIG v2 range en donnee).</summary>
    internal const string CreancierV2 = "CREANCIER_PC AS (SELECT f.Id AS [CREPC_ID_CREPC], f.IdMandataire AS [CREPC_ID_MNDTR], f.IdAdresse AS [CREPC_ID_ADRBS], f.Civilite AS [CREPC_CIVILITE], f.Denomination AS [CREPC_NOM], " +
        "f.Siren AS [CREPC_SIREN], f.ReferencesCreancier AS [CREPC_REFERENCES], f.ReferencesMandataire AS [CREPC_REFERENCES_MAND], f.ModePresentation AS [CREPC_MODE_PRESENTATION] FROM pcol.CreanceNommee AS f)";

    private static CodePorte Porte(string table, string colonne) => new(table, colonne, $"{colonne} <> ''");

    /// <summary>Les codes que ces lignes portent, pour les listes d'un autre fichier qu'une cle etrangere tient.</summary>
    internal static readonly CodePorte[]
        Civilites = [Porte("CREANCIER_PC", "CREPC_CIVILITE"), Porte("EXPERT", "EXPRT_CIVILITE"), Porte("PARTICIPANT", "PRTCP_CIVILITE")],
        Qualifications = [Porte("EXPERT", "EXPRT_QUALIF_PROFESSION"), Porte("PARTICIPANT", "PRTCP_QUALIF_PROFESSION")],
        Monnaies = [Porte("CHIFFRES_PC", "CHFPC_MONNAIE"), Porte("AUTRE_CHIFFRE", "ACHFF_MONNAIE"), Porte("ELEMENT_ACTIF", "ELMAC_MONNAIE"), Porte("ELEMENT_ACTIF", "ELMAC_MONNAIE_2")],
        Calendriers = [Porte("LISTE_CODE_ETAPE_CALENDRIER", "LCETPCAL_CALENDRIER")], Categories = [Porte("PREVENTION", "PREVE_CATEGORIE_JURIDIQUE")],
        Evenements = [Porte("TYPE_OPERATION", "R_TYPEOPERAT_CODE_EVE_PRO"), Porte("LISTE_CODE_ETAPE_CALENDRIER", "LCETPCAL_CODE_EVE_PRO")],
        Classements = [Porte("CREANCE_TRANSITOIRE", "CRTRA_TYPE_CLASSEMENT"), Porte("LISTE_CODE_ETAPE_CALENDRIER", "LCETPCAL_TYPE_CLASSEMENT")];
}

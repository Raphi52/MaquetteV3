namespace RigV3.Serveur.Import;

/// <summary>
/// LE DOMAINE DES REFERENTIELS AU MODELE NEUF (lot 4 du plan-ed72ac5b, 21/12/2026 : le domaine pilote). Les 40 tables de codes et de
/// reference que la V3 lit (docs/reconstruction/modele-v3/inventaire.md, domaine « référentiels ») ont leur table neuve dans le schema
/// ref (Base/migrations/REF-001_referentiels.sql) ; cette classe dit au moteur de l'import (MoteurImport.cs) d'ou chacune vient.
///
/// Une table = sa table V2, sa table V3, la cle V2 de la ligne (elle devient IdV2 : le code pour une table de codes, l'identifiant pour
/// une table a identifiant), et ses colonnes, chacune « colonne V2 -> colonne V3 ». La source de l'import en est tiree (SELECT de chaque
/// colonne V2 sous son nom V3) ; le controle compte les lignes de la table V2 et relit chaque lien. Les liens du domaine gardent le CODE
/// V2 (Greffe.TypeGreffe, Commune.CodeGreffe...) : la cle etrangere vise le code unique de la table visee, et les lecteurs joignent par
/// lui comme en V2. Aucune table du domaine ne porte de montant (decimal(19,4)) ni de numero legal : le controle y est le nombre de
/// lignes et les liens.
///
/// La meme correspondance sert aux lecteurs : <see cref="Referentiels.DeV2"/> donne la table neuve d'une table de codes V2 (la fiche du
/// dossier traduit une valeur codee par la table qui porte le nom de sa colonne, LectureInformationsDossier.cs).
/// Ce qui a ete decide et mesure : docs/reconstruction/modele-v3/pilote.md.
/// </summary>
public sealed class ReglesReferentiels : IReglesImport
{
    public string Domaine => Referentiels.Schema;

    public IEnumerable<TableImport> Tables => Referentiels.Tables.Select(t => t.Regle());
}

/// <summary>Les tables du domaine des referentiels : leur origine V2 et leurs colonnes (V2 -> V3).</summary>
public static class Referentiels
{
    public const string Schema = "ref";

    /// <param name="V2">La table de RIG v2 (CIVILITE).</param>
    /// <param name="V3">La table neuve, sans son schema (Civilite).</param>
    /// <param name="CleV2">La colonne V2 de la cle de la ligne : elle devient IdV2.</param>
    /// <param name="Colonnes">Chaque colonne reprise : (colonne V2, colonne V3).</param>
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes)
    {
        /// <summary>Les colonnes V3 a cle etrangere vers une autre table du domaine : elles rendent le code V2 de la ligne visee.</summary>
        public string[] Liens { get; init; } = [];

        /// <summary>Les colonnes V2 converties a la lecture (real, float -> decimal : regles.md § 1).</summary>
        public Dictionary<string, string> Conversions { get; init; } = [];

        /// <summary>« ref.Civilite »</summary>
        public string Cible => $"{Schema}.{V3}";

        /// <summary>La colonne V3 d'une colonne V2 (R_CIVILITE_LIBELLE_ECRAN -> LibelleEcran) ; null si elle n'est pas reprise.</summary>
        public string? ColonneV3(string colonneV2)
            => Colonnes.FirstOrDefault(c => string.Equals(c.V2, colonneV2, StringComparison.OrdinalIgnoreCase)).V3;

        /// <summary>
        /// Les colonnes de la table neuve sous leur NOM V2 (« x.LibelleEcran AS [R_CIVILITE_LIBELLE_ECRAN], ... ») : pour une donnee qui
        /// nomme une colonne V2 (les etiquettes [ADRESSE_MAIL_JUDICIAIRE] des modeles de courriel, ValeursGreffe.cs), jamais pour une
        /// lecture qui choisit ses colonnes. <paramref name="alias"/> : l'alias de la table neuve dans la requete.
        /// </summary>
        public string ColonnesSousNomsV2(string alias)
            => string.Join(", ", (Colonnes.Any(c => c.V2 == CleV2) ? [] : new[] { $"{alias}.IdV2 AS [{CleV2}]" })
                                 .Concat(Colonnes.Select(c => $"{alias}.{c.V3} AS [{c.V2}]")));

        /// <summary>La table commune qui rend la table neuve sous son nom et ses colonnes V2 : « CIVILITE AS (SELECT f.Code AS [R_CIVILITE_VALEUR],
        /// ... FROM ref.Civilite AS f) ». Pour un texte SQL de RIG v2 range en donnee (requete metier, requete de surveillance) : il garde ses noms,
        /// la table neuve est lue.</summary>
        public string TableCommuneV2 => $"{V2} AS (SELECT {ColonnesSousNomsV2("f")} FROM {Cible} AS f)";

        /// <summary>La table V2 sous les noms V3 : chaque colonne V2 sous son nom V3, la cle sous IdV2 (la source de l'import, et ce que lit
        /// une requete ecrite pour la V3 quand elle part dans une base RIG v2 elle-meme : DossierDca.Sql).</summary>
        public string SourceV2
        {
            get
            {
                string Lue(string v2) => Conversions.TryGetValue(v2, out var type) ? $"CAST({v2} AS {type})" : v2;
                return $"SELECT {CleV2} AS IdV2, {string.Join(", ", Colonnes.Select(c => $"{Lue(c.V2)} AS {c.V3}"))} FROM dbo.{V2}";
            }
        }

        internal TableImport Regle()
        {
            return new TableImport(Cible, SourceV2, $"SELECT COUNT(*) FROM dbo.{V2}")
            {
                Liens = [.. Liens.Select(l => new LienImport(l, $"SELECT {CleV2}, {Colonnes.First(c => c.V3 == l).V2} FROM dbo.{V2}"))],
            };
        }
    }

    /// <summary>La table neuve d'une table V2 du domaine (casse ignoree) ; null si la table V2 n'en est pas.</summary>
    public static Table? DeV2(string tableV2) => Tables.FirstOrDefault(t => string.Equals(t.V2, tableV2, StringComparison.OrdinalIgnoreCase));

    /// <summary>La table du domaine d'un nom V3 sans schema (« Civilite ») ; null si elle n'en est pas.</summary>
    public static Table? DeV3(string tableV3) => Tables.FirstOrDefault(t => string.Equals(t.V3, tableV3, StringComparison.OrdinalIgnoreCase));

    /// <summary>Les tables du domaine qu'un texte SQL de RIG v2 nomme : le nom V2 en mot entier, sans point devant (« x.PAYS » est une colonne).</summary>
    public static IReadOnlyList<Table> NommeesDans(string sqlV2)
        => [.. Tables.Where(t => System.Text.RegularExpressions.Regex.IsMatch(sqlV2, $@"(?<![\w.$@#]){t.V2}(?![\w$#])",
                                                                           System.Text.RegularExpressions.RegexOptions.IgnoreCase))];

    /// <summary>
    /// Un texte SQL de RIG v2 (un SELECT seul, ou WITH ... SELECT) precede des tables communes des tables du domaine qu'il nomme
    /// (<see cref="Table.TableCommuneV2"/>) ; « dbo.CIVILITE » devient « CIVILITE ». Sans table du domaine : le texte tel quel.
    /// </summary>
    public static string AvecTablesCommunes(string sqlV2)
    {
        var nommees = NommeesDans(sqlV2);
        if (nommees.Count == 0) return sqlV2;
        var sql = System.Text.RegularExpressions.Regex.Replace(sqlV2, $@"\bdbo\.(?=(?:{string.Join("|", nommees.Select(t => t.V2))})\b)", "",
                                                               System.Text.RegularExpressions.RegexOptions.IgnoreCase).TrimStart();
        var communes = string.Join(",\r\n", nommees.Select(t => t.TableCommuneV2));
        return sql.StartsWith("WITH ", StringComparison.OrdinalIgnoreCase) ? $"WITH {communes},\r\n{sql[5..]}" : $"WITH {communes}\r\n{sql}";
    }

    public static readonly Table[] Tables =
    [
        new("CIVILITE", "Civilite", "R_CIVILITE_VALEUR",
        [
            ("R_CIVILITE_VALEUR", "Code"), ("R_CIVILITE_LIBELLE_ECRAN", "LibelleEcran"), ("R_CIVILITE_ISO", "CodeIso"),
            ("R_CIVILITE_SYNONYME", "Synonyme"), ("R_CIVILITE_AMITEL", "SynonymeAmitel"), ("R_CIVILITE_AGORA", "SynonymeAgora"),
            ("R_CIVILITE_GAGI", "SynonymeGagi"), ("R_CIVILITE_PARIS", "SynonymeParis"),
            ("R_CIVILITE_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_CIVILITE_REC_AUTH", "ReceptionAutorisation"),
            ("R_CIVILITE_REC_STOP", "ReceptionArret"), ("R_CIVILITE_REC_NIV", "ReceptionNiveau"),
            ("R_CIVILITE_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_CIVILITE_EMI_AUTH", "EmissionAutorisation"),
            ("R_CIVILITE_EMI_STOP", "EmissionArret"), ("R_CIVILITE_AIDE_LIGNE", "AideEnLigne"), ("R_CIVILITE_CONSIGNES", "Consignes"),
            ("R_CIVILITE_TITRE_CIVILITE", "TitreCivilite"), ("R_CIVILITE_TOUJOURS_PP", "EstToujoursPersonnePhysique"),
            ("R_CIVILITE_TOUJOURS_PM", "EstToujoursPersonneMorale"), ("R_CIVILITE_SEXE_MASCULIN", "EstSexeMasculin"),
            ("R_CIVILITE_SEXE_FEMININ", "EstSexeFeminin"), ("R_CIVILITE_ABREGE_EDIT", "EditionAbregee"),
            ("R_CIVILITE_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_CIVILITE_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_CIVILITE_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_CIVILITE_POLITESSE_SIMPLE", "PolitesseSimple"),
            ("R_CIVILITE_POLITESSE_EVOLUEE", "PolitesseEvoluee"), ("R_CIVILITE_GENRE", "EstMasculin"),
            ("R_CIVILITE_NOMBRE", "EstSingulier"), ("R_CIVILITE_ORIENTATION", "Orientation"), ("R_CIVILITE_DATE_CREATION", "CreeLe"),
            ("R_CIVILITE_AUTEUR_CREATION", "CreePar"), ("R_CIVILITE_DATE_MODIF", "ModifieLe"), ("R_CIVILITE_AUTEUR_MODIF", "ModifiePar"),
            ("R_CIVILITE_DATE_DESACTIVATION", "DesactiveLe"), ("R_CIVILITE_ETAT", "Etat"),
            ("R_CIVILITE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_CIVILITE_POLITESSE_DISTINGUEE", "PolitesseDistinguee"),
            ("R_CIVILITE_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"), ("R_CIVILITE_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission"),
            ("R_CIVILITE_INFOGREFFE", "CodeInfogreffe"), ("R_CIVILITE_NIGD", "CodeNigd"), ("R_CIVILITE_DEDAL", "CodeDedal")
        ]),
        new("CODE_GREFFE", "Greffe", "R_CODEGREFFE_VALEUR",
        [
            ("R_CODEGREFFE_VALEUR", "Code"), ("R_CODEGREFFE_LIBELLE_ECRAN", "LibelleEcran"), ("R_CODEGREFFE_ISO", "CodeIso"),
            ("R_CODEGREFFE_SYNONYME", "Synonyme"), ("R_CODEGREFFE_AMITEL", "SynonymeAmitel"), ("R_CODEGREFFE_AGORA", "SynonymeAgora"),
            ("R_CODEGREFFE_GAGI", "SynonymeGagi"), ("R_CODEGREFFE_PARIS", "SynonymeParis"),
            ("R_CODEGREFFE_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_CODEGREFFE_REC_AUTH", "ReceptionAutorisation"),
            ("R_CODEGREFFE_REC_STOP", "ReceptionArret"), ("R_CODEGREFFE_REC_NIV", "ReceptionNiveau"),
            ("R_CODEGREFFE_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_CODEGREFFE_EMI_AUTH", "EmissionAutorisation"),
            ("R_CODEGREFFE_EMI_STOP", "EmissionArret"), ("R_CODEGREFFE_CODE_1", "CodeUn"), ("R_CODEGREFFE_TYPE_GREFFE", "TypeGreffe"),
            ("R_CODEGREFFE_NOM_GREFFE", "NomGreffe"), ("R_CODEGREFFE_NOM", "Nom"), ("R_CODEGREFFE_CODE_INSEE", "CodeInsee"),
            ("R_CODEGREFFE_CODE_CJN", "CodeCjn"), ("R_CODEGREFFE_DISTRI_GENE_AUTO", "ADistributionGeneraleAuto"),
            ("R_CODEGREFFE_HEURE_DISTRIBUTION", "HeureDistribution"), ("R_CODEGREFFE_EN_COMPTE", "EstEnCompte"),
            ("R_CODEGREFFE_UNITAIRE_CHEQUE", "AUnitaireCheque"), ("R_CODEGREFFE_UNITAIRE_VIREMENT", "AUnitaireVirement"),
            ("R_CODEGREFFE_MENSUEL_COMPENSA", "AMensuelCompensation"), ("R_CODEGREFFE_MODE_NOTIF_RCS", "ModeNotificationRcs"),
            ("R_CODEGREFFE_VILLE", "Ville"), ("R_CODEGREFFE_DEPARTEMENT", "Departement"),
            ("R_CODEGREFFE_DEPARTEMENT_ENTIER", "ADepartementEntier"), ("R_CODEGREFFE_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_CODEGREFFE_PHONE_STANDARD", "TelephoneStandard"), ("R_CODEGREFFE_PHONE_RCS", "TelephoneRcs"),
            ("R_CODEGREFFE_PHONE_JUDICIAIRE", "TelephoneJudiciaire"), ("R_CODEGREFFE_FAX", "Fax"), ("R_CODEGREFFE_EMAIL", "Courriel"),
            ("R_CODEGREFFE_MESSARIG", "Messarig"), ("R_CODEGREFFE_MESSAGREFFE_2", "Messagreffe2"),
            ("R_CODEGREFFE_MESSAGREFFE_3", "Messagreffe3"), ("R_CODEGREFFE_DATE_CREATION", "CreeLe"),
            ("R_CODEGREFFE_AUTEUR_CREATION", "CreePar"), ("R_CODEGREFFE_DATE_MODIF", "ModifieLe"),
            ("R_CODEGREFFE_AUTEUR_MODIF", "ModifiePar"), ("R_CODEGREFFE_DATE_DESACTIVATIO", "DesactiveLe"), ("R_CODEGREFFE_ETAT", "Etat"),
            ("R_CODEGREFFE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_CODEGREFFE_NUM_VOIE", "NumeroVoie"),
            ("R_CODEGREFFE_COMPLEMENT_NO", "ComplementNumero"), ("R_CODEGREFFE_TYPE_VOIE", "TypeVoie"),
            ("R_CODEGREFFE_NOM_VOIE", "NomVoie"), ("R_CODEGREFFE_CODE_POSTAL", "CodePostal"),
            ("R_CODEGREFFE_LOCALITE_POSTALE", "LocalitePostale"), ("R_CODEGREFFE_PAYS", "Pays"),
            ("R_CODEGREFFE_CODE_ROUTAGE", "CodeRoutage"), ("R_CODEGREFFE_ETAT_INFO", "EtatInformation"),
            ("R_CODEGREFFE_SUITE_ADRESSE", "SuiteAdresse"), ("R_CODEGREFFE_TYPE_LIEU", "TypeLieu"),
            ("R_CODEGREFFE_LIEU_RATTACHE_1", "LieuRattache1"), ("R_CODEGREFFE_LIEU_RATTACHE_2", "LieuRattache2"),
            ("R_CODEGREFFE_BOITE_POSTALE", "BoitePostale"), ("R_CODEGREFFE_CEDEX", "Cedex"),
            ("R_CODEGREFFE_CODE_STATISTIQUE", "CodeStatistique"), ("R_CODEGREFFE_NOM_TRIBUNAL", "NomTribunal"),
            ("R_CODEGREFFE_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission"), ("R_CODEGREFFE_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"),
            ("R_CODEGREFFE_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_CODEGREFFE_EDI_NOTIF", "ANotificationEdi"),
            ("R_CODEGREFFE_INFOGREFFE", "CodeInfogreffe"), ("R_CODEGREFFE_LIGNE1_PIED_PAGE_DENOMINATION", "PiedPageLigne1"),
            ("R_CODEGREFFE_LIGNE2_PIED_PAGE_NOM_RCS_NUM_SIREN", "PiedPageLigne2"),
            ("R_CODEGREFFE_LIGNE3_PIED_PAGE_TELEPHONE_SITE_INFOGREFFE", "PiedPageLigne3"), ("R_CODEGREFFE_TAUX_TVA", "TauxTva"),
            ("R_CODEGREFFE_SITE_INTERNET", "SiteInternet"), ("R_CODEGREFFE_EDI_NOTIF_PC", "ANotificationEdiPc"),
            ("R_CODEGREFFE_CODE_GREFFE_BODACC", "CodeGreffeBodacc"), ("R_CODEGREFFE_CODE_GREFFE_JAL", "CodeGreffeJal"),
            ("R_CODEGREFFE_MONNAIE", "Monnaie")
        ]) { Liens = ["TypeGreffe"], Conversions = new() { ["R_CODEGREFFE_TAUX_TVA"] = "decimal(9,4)" } },
        new("FORME_JURIDIQUE_UTI", "FormeJuridique", "R_FORMEJURID_VALEUR",
        [
            ("R_FORMEJURID_VALEUR", "Code"), ("R_FORMEJURID_LIBELLE_ECRAN", "LibelleEcran"), ("R_FORMEJURID_ISO", "CodeIso"),
            ("R_FORMEJURID_SYNONYME", "Synonyme"), ("R_FORMEJURID_AMITEL", "SynonymeAmitel"), ("R_FORMEJURID_AGORA", "SynonymeAgora"),
            ("R_FORMEJURID_GAGI", "SynonymeGagi"), ("R_FORMEJURID_PARIS", "SynonymeParis"),
            ("R_FORMEJURID_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_FORMEJURID_REC_AUTH", "ReceptionAutorisation"),
            ("R_FORMEJURID_REC_STOP", "ReceptionArret"), ("R_FORMEJURID_REC_NIV", "ReceptionNiveau"),
            ("R_FORMEJURID_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_FORMEJURID_EMI_AUTH", "EmissionAutorisation"),
            ("R_FORMEJURID_EMI_STOP", "EmissionArret"), ("R_FORMEJURID_AIDE_LIGNE", "AideEnLigne"), ("R_FORMEJURID_CONSIGNES", "Consignes"),
            ("R_FORMEJURID_TEXTES_LEGAUX", "TextesLegaux"), ("R_FORMEJURID_NOM_FRANCAIS", "NomFrancais"),
            ("R_FORMEJURID_ABREGE_FRANCAIS", "AbregeFrancais"), ("R_FORMEJURID_FILE_NUM_GESTION", "FileNumeroGestion"),
            ("R_FORMEJURID_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission"), ("R_FORMEJURID_CAPITAL_VARIABLE", "ACapitalVariable"),
            ("R_FORMEJURID_FONCTION_1", "Fonction1"), ("R_FORMEJURID_MINI_FONCTION_1", "MinimumFonction1"),
            ("R_FORMEJURID_MAXI_FONCTION_1", "MaximumFonction1"), ("R_FORMEJURID_FONCTION_2", "Fonction2"),
            ("R_FORMEJURID_MINI_FONCTION_2", "MinimumFonction2"), ("R_FORMEJURID_MAXI_FONCTION_2", "MaximumFonction2"),
            ("R_FORMEJURID_FONCTION_3", "Fonction3"), ("R_FORMEJURID_MINI_FONCTION_3", "MinimumFonction3"),
            ("R_FORMEJURID_MAXI_FONCTION_3", "MaximumFonction3"), ("R_FORMEJURID_FONCTION_4", "Fonction4"),
            ("R_FORMEJURID_MINI_FONCTION_4", "MinimumFonction4"), ("R_FORMEJURID_MAXI_FONCTION_4", "MaximumFonction4"),
            ("R_FORMEJURID_FONCTION_5", "Fonction5"), ("R_FORMEJURID_MINI_FONCTION_5", "MinimumFonction5"),
            ("R_FORMEJURID_MAXI_FONCTION_5", "MaximumFonction5"), ("R_FORMEJURID_ABREGE_EDIT", "EditionAbregee"),
            ("R_FORMEJURID_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_FORMEJURID_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_FORMEJURID_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_FORMEJURID_GENRE", "EstMasculin"),
            ("R_FORMEJURID_NOMBRE", "EstSingulier"), ("R_FORMEJURID_ETAT", "Etat"), ("R_FORMEJURID_DCA_OBLIGATOIRE", "DcaObligatoire"),
            ("R_FORMEJURID_BODACC_OUI", "BodaccOui"), ("R_FORMEJURID_DATE_CREATION", "CreeLe"), ("R_FORMEJURID_AUTEUR_CREATION", "CreePar"),
            ("R_FORMEJURID_DATE_MODIF", "ModifieLe"), ("R_FORMEJURID_AUTEUR_MODIF", "ModifiePar"),
            ("R_FORMEJURID_DATE_DESACTIVATION", "DesactiveLe"), ("R_FORMEJURID_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"),
            ("R_FORMEJURID_COMPTA_B", "AComptaB"), ("R_FORMEJURID_COMPTA_C", "AComptaC"), ("R_FORMEJURID_COMPTA_D", "AComptaD"),
            ("R_FORMEJURID_NANTIS", "ANantissement"), ("R_FORMEJURID_COMPA_PIECE", "CompatibilitePiece"),
            ("R_FORMEJURID_SOCIETE_ELECTRICE", "EstSocieteElectrice"), ("R_FORMEJURID_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"),
            ("R_FORMEJURID_CATEGORIE_JURIDIQUE", "CategorieJuridique"), ("R_FORMEJURID_EXPERIAN", "CodeExperian"),
            ("R_FORMEJURID_SARL_GERANCE", "EstSarlGerance"), ("R_FORMEJURID_RCAC", "ARcac"), ("R_FORMEJURID_TOP_EXPERIAN", "ATopExperian"),
            ("R_FORMEJURID_TNS_OUI", "ATns"), ("R_FORMEJURID_GREFFE_CFE", "GreffeCfe"), ("R_FORMEJURID_DATE_EXPERIAN", "DateExperian"),
            ("R_FORMEJURID_EMISSION_EDI_URSSAF", "AEmissionEdiUrssaf"), ("R_FORMEJURID_BODACC_PUBLIER", "BodaccPublier"),
            ("R_FORMEJURID_TRANS_RSI", "ATransmissionRsi"), ("R_FORMEJURID_VERIF_CAPITAL", "AVerificationCapital"),
            ("R_FORMEJURID_DIRI_ENGAG_STE", "ADirigeantEngageSociete"), ("R_FORMEJURID_INFOGREFFE", "CodeInfogreffe"),
            ("R_FORMEJURID_AGRICOLE", "Agricole"), ("R_FORMEJURID_DELAI_TENUE_AGO_VARIABLE", "ADelaiTenueAgoVariable"),
            ("R_FORMEJURID_SIEGE_ETRANGER", "SiegeEtranger"), ("R_FORMEJURID_ACTIONNAIRE_UNIQUE", "AActionnaireUnique"),
            ("R_FORMEJURID_DEDAL", "CodeDedal"), ("R_FORMEJURID_INFOGREFFE_RECEP", "CodeInfogreffeReception"),
            ("R_FORMEJURID_TYPE_BEN", "TypeBeneficiaire")
        ]),
        new("TYPE_VOIE", "TypeVoie", "R_TYPEVOIE_VALEUR",
        [
            ("R_TYPEVOIE_VALEUR", "Code"), ("R_TYPEVOIE_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPEVOIE_ISO", "CodeIso"),
            ("R_TYPEVOIE_SYNONYME", "Synonyme"), ("R_TYPEVOIE_AMITEL", "SynonymeAmitel"), ("R_TYPEVOIE_AGORA", "SynonymeAgora"),
            ("R_TYPEVOIE_GAGI", "SynonymeGagi"), ("R_TYPEVOIE_PARIS", "SynonymeParis"),
            ("R_TYPEVOIE_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_TYPEVOIE_REC_AUTH", "ReceptionAutorisation"),
            ("R_TYPEVOIE_REC_STOP", "ReceptionArret"), ("R_TYPEVOIE_REC_NIV", "ReceptionNiveau"),
            ("R_TYPEVOIE_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_TYPEVOIE_EMI_AUTH", "EmissionAutorisation"),
            ("R_TYPEVOIE_EMI_STOP", "EmissionArret"), ("R_TYPEVOIE_AIDE_LIGNE", "AideEnLigne"), ("R_TYPEVOIE_CONSIGNES", "Consignes"),
            ("R_TYPEVOIE_ABREGE_EDIT", "EditionAbregee"), ("R_TYPEVOIE_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_TYPEVOIE_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_TYPEVOIE_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_TYPEVOIE_GENRE", "EstMasculin"), ("R_TYPEVOIE_NOMBRE", "EstSingulier"), ("R_TYPEVOIE_ORIENTATION", "Orientation"),
            ("R_TYPEVOIE_DATE_CREATION", "CreeLe"), ("R_TYPEVOIE_AUTEUR_CREATION", "CreePar"), ("R_TYPEVOIE_DATE_MODIF", "ModifieLe"),
            ("R_TYPEVOIE_AUTEUR_MODIF", "ModifiePar"), ("R_TYPEVOIE_DATE_DESACTIVATION", "DesactiveLe"), ("R_TYPEVOIE_ETAT", "Etat"),
            ("R_TYPEVOIE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_TYPEVOIE_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission"),
            ("R_TYPEVOIE_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"), ("R_TYPEVOIE_INFOGREFFE", "CodeInfogreffe"),
            ("R_TYPEVOIE_INS_M_INS_S", "InseeMajusculeMinuscule")
        ]),
        new("PAYS", "Pays", "R_PAYS_VALEUR",
        [
            ("R_PAYS_VALEUR", "Code"), ("R_PAYS_LIBELLE_ECRAN", "LibelleEcran"), ("R_PAYS_ISO", "CodeIso"), ("R_PAYS_SYNONYME", "Synonyme"),
            ("R_PAYS_AMITEL", "SynonymeAmitel"), ("R_PAYS_AGORA", "SynonymeAgora"), ("R_PAYS_GAGI", "SynonymeGagi"),
            ("R_PAYS_PARIS", "SynonymeParis"), ("R_PAYS_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_PAYS_DATE_DEBUT", "DateDebut"),
            ("R_PAYS_DATE_FIN", "DateFin"), ("R_PAYS_ABREGE_FRANCAIS", "AbregeFrancais"), ("R_PAYS_GENRE_NOM_COURANT", "GenreNomCourant"),
            ("R_PAYS_NOMBRE_NOM_COURANT", "NombreNomCourant"), ("R_PAYS_OFFICIEL_FRANCAIS", "NomOfficielFrancais"),
            ("R_PAYS_NOM_ANGLAIS", "NomAnglais"), ("R_PAYS_ABREGE_ANGLAIS", "AbregeAnglais"), ("R_PAYS_NOM_LOCAL", "NomLocal"),
            ("R_PAYS_ABREGE_LOCAL", "AbregeLocal"), ("R_PAYS_CODE_PAYS_2C", "CodeDeuxLettres"), ("R_PAYS_CODE_PAYS_NUM", "CodeNumerique"),
            ("R_PAYS_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_PAYS_REC_AUTH", "ReceptionAutorisation"),
            ("R_PAYS_REC_STOP", "ReceptionArret"), ("R_PAYS_REC_NIV", "ReceptionNiveau"),
            ("R_PAYS_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_PAYS_EMI_AUTH", "EmissionAutorisation"),
            ("R_PAYS_EMI_STOP", "EmissionArret"), ("R_PAYS_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_PAYS_CEE", "EstCee"),
            ("R_PAYS_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"), ("R_PAYS_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission"),
            ("R_PAYS_CODE_NFEAI_EMIS", "CodeNfeaiEmissionPays"), ("R_PAYS_MAJUSCULE_SANS_ACCENT", "MajusculeSansAccent"),
            ("R_PAYS_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_PAYS_INFOGREFFE", "CodeInfogreffe"), ("R_PAYS_BRIS", "EstBris")
        ]),
        new("NATIONALITE", "Nationalite", "R_NATIONALIT_VALEUR",
        [
            ("R_NATIONALIT_VALEUR", "Code"), ("R_NATIONALIT_LIBELLE_ECRAN", "LibelleEcran"), ("R_NATIONALIT_ISO", "CodeIso"),
            ("R_NATIONALIT_SYNONYME", "Synonyme"), ("R_NATIONALIT_AMITEL", "SynonymeAmitel"), ("R_NATIONALIT_AGORA", "SynonymeAgora"),
            ("R_NATIONALIT_GAGI", "SynonymeGagi"), ("R_NATIONALIT_PARIS", "SynonymeParis"),
            ("R_NATIONALIT_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_NATIONALIT_NATIO_ANGLAIS", "NationaliteAnglais"),
            ("R_NATIONALIT_MSHAB_FRANCAIS", "HabitantMasculinSingulierFrancais"),
            ("R_NATIONALIT_MPHAB_FRANCAIS", "HabitantMasculinPlurielFrancais"),
            ("R_NATIONALIT_FSHAB_FRANCAIS", "HabitantFemininSingulierFrancais"),
            ("R_NATIONALIT_FPHAB_FRANCAIS", "HabitantFemininPlurielFrancais"),
            ("R_NATIONALIT_MSHAB_ANGLAIS", "HabitantMasculinSingulierAnglais"),
            ("R_NATIONALIT_MSHAB_LOCAL", "HabitantMasculinSingulierLocal"), ("R_NATIONALIT_MPHAB_LOCAL", "HabitantMasculinPlurielLocal"),
            ("R_NATIONALIT_FSHAB_LOCAL", "HabitantFemininSingulierLocal"), ("R_NATIONALIT_FPHAB_LOCAL", "HabitantFemininPlurielLocal"),
            ("R_NATIONALIT_OBSERVATIONS_NATIO", "Observations"), ("R_NATIONALIT_OBLIGATION_TITRE", "AObligationTitre"),
            ("R_NATIONALIT_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_NATIONALIT_REC_AUTH", "ReceptionAutorisation"),
            ("R_NATIONALIT_REC_STOP", "ReceptionArret"), ("R_NATIONALIT_REC_NIV", "ReceptionNiveau"),
            ("R_NATIONALIT_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_NATIONALIT_EMI_AUTH", "EmissionAutorisation"),
            ("R_NATIONALIT_EMI_STOP", "EmissionArret"), ("R_NATIONALIT_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"),
            ("R_NATIONALIT_NAT_ELECTEUR", "EstNationaliteElecteur"), ("R_NATIONALIT_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"),
            ("R_NATIONALIT_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission"), ("R_NATIONALIT_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_NATIONALIT_INFOGREFFE", "CodeInfogreffe"), ("R_NATIONALIT_LIBELLE_1MAJ", "LibelleMajuscule")
        ]),
        new("CATEGORIE_JURIDIQUE", "CategorieJuridique", "R_CATEGORIEJ_VALEUR",
        [
            ("R_CATEGORIEJ_VALEUR", "Code"), ("R_CATEGORIEJ_LIBELLE_ECRAN", "LibelleEcran"), ("R_CATEGORIEJ_ISO", "CodeIso"),
            ("R_CATEGORIEJ_SYNONYME", "Synonyme"), ("R_CATEGORIEJ_SYNO_AMITEL", "SynonymeAmitel"),
            ("R_CATEGORIEJ_SYNO_AGORA", "SynonymeAgora"), ("R_CATEGORIEJ_SYNO_GAGI", "SynonymeGagi"),
            ("R_CATEGORIEJ_SYNO_PARIS", "SynonymeParis"), ("R_CATEGORIEJ_AIDE_LIGNE", "AideEnLigne"),
            ("R_CATEGORIEJ_CONSIGNES", "Consignes"), ("R_CATEGORIEJ_TEXTES_LEGAUX", "TextesLegaux"),
            ("R_CATEGORIEJ_ABREGE_EDIT", "EditionAbregee"), ("R_CATEGORIEJ_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_CATEGORIEJ_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_CATEGORIEJ_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_CATEGORIEJ_GENRE", "EstMasculin"), ("R_CATEGORIEJ_NOMBRE", "EstSingulier"), ("R_CATEGORIEJ_DATE_CREATION", "CreeLe"),
            ("R_CATEGORIEJ_AUTEUR_CREATION", "CreePar"), ("R_CATEGORIEJ_DATE_MODIF", "ModifieLe"),
            ("R_CATEGORIEJ_AUTEUR_MODIF", "ModifiePar"), ("R_CATEGORIEJ_DATE_DESACTIVATIO", "DesactiveLe"), ("R_CATEGORIEJ_ETAT", "Etat"),
            ("R_CATEGORIEJ_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_CATEGORIEJ_TRANSMISSION_RM", "ATransmissionRm"),
            ("R_CATEGORIEJ_COMMUNIC_PARQUET", "ACommunicationParquet"), ("R_CATEGORIEJ_NON_INSCRIT", "EstNonInscrit")
        ]),
        new("TYPE_ADRESSE", "TypeAdresse", "R_TYPEADRESS_VALEUR",
        [
            ("R_TYPEADRESS_VALEUR", "Code"), ("R_TYPEADRESS_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPEADRESS_ISO", "CodeIso"),
            ("R_TYPEADRESS_SYNONYME", "Synonyme"), ("R_TYPEADRESS_AMITEL", "SynonymeAmitel"), ("R_TYPEADRESS_AGORA", "SynonymeAgora"),
            ("R_TYPEADRESS_GAGI", "SynonymeGagi"), ("R_TYPEADRESS_PARIS", "SynonymeParis"),
            ("R_TYPEADRESS_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_TYPEADRESS_REC_AUTH", "ReceptionAutorisation"),
            ("R_TYPEADRESS_REC_STOP", "ReceptionArret"), ("R_TYPEADRESS_REC_NIV", "ReceptionNiveau"),
            ("R_TYPEADRESS_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_TYPEADRESS_EMI_AUTH", "EmissionAutorisation"),
            ("R_TYPEADRESS_EMI_STOP", "EmissionArret"), ("R_TYPEADRESS_AIDE_LIGNE", "AideEnLigne"), ("R_TYPEADRESS_CONSIGNES", "Consignes"),
            ("R_TYPEADRESS_ABREGE_EDIT", "EditionAbregee"), ("R_TYPEADRESS_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_TYPEADRESS_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_TYPEADRESS_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_TYPEADRESS_DATE_CREATION", "CreeLe"), ("R_TYPEADRESS_AUTEUR_CREATION", "CreePar"), ("R_TYPEADRESS_DATE_MODIF", "ModifieLe"),
            ("R_TYPEADRESS_AUTEUR_MODIF", "ModifiePar"), ("R_TYPEADRESS_DATE_DESACTIVATIO", "DesactiveLe"), ("R_TYPEADRESS_ETAT", "Etat"),
            ("R_TYPEADRESS_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_TYPEADRESS_ANCIEN_ETABLISSEMENT", "EstAncienEtablissement"),
            ("R_TYPEADRESS_MODE_SAISIE", "ModeSaisie"), ("R_TYPEADRESS_ANCIEN_TYPE", "AncienType"),
            ("R_TYPEADRESS_COMPA_TYPE_RCS", "CompatibiliteTypeRcs")
        ]),
        new("MONNAIE", "Monnaie", "R_MONNAIE_VALEUR",
        [
            ("R_MONNAIE_VALEUR", "Code"), ("R_MONNAIE_LIBELLE_ECRAN", "LibelleEcran"), ("R_MONNAIE_ISO", "CodeIso"),
            ("R_MONNAIE_SYNONYME", "Synonyme"), ("R_MONNAIE_AMITEL", "SynonymeAmitel"), ("R_MONNAIE_AGORA", "SynonymeAgora"),
            ("R_MONNAIE_GAGI", "SynonymeGagi"), ("R_MONNAIE_PARIS", "SynonymeParis"), ("R_MONNAIE_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_MONNAIE_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_MONNAIE_ABREGE_FRANCAIS", "AbregeFrancais"),
            ("R_MONNAIE_NOM_ANGLAIS", "NomAnglais"), ("R_MONNAIE_ABREGE_ANGLAIS", "AbregeAnglais"), ("R_MONNAIE_NOM_LOCAL", "NomLocal"),
            ("R_MONNAIE_ABREGE_LOCAL", "AbregeLocal"), ("R_MONNAIE_SUBDIVISION_1", "Subdivision"), ("R_MONNAIE_DIVISEUR_1", "Diviseur"),
            ("R_MONNAIE_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_MONNAIE_REC_AUTH", "ReceptionAutorisation"),
            ("R_MONNAIE_REC_STOP", "ReceptionArret"), ("R_MONNAIE_REC_NIV", "ReceptionNiveau"),
            ("R_MONNAIE_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_MONNAIE_EMI_AUTH", "EmissionAutorisation"),
            ("R_MONNAIE_EMI_STOP", "EmissionArret"), ("R_MONNAIE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"),
            ("R_MONNAIE_INFOGREFFE", "CodeInfogreffe"), ("R_MONNAIE_LIBELLE_1MAJ", "LibelleMajuscule"), ("R_MONNAIE_DEDAL", "CodeDedal"),
            ("R_MONNAIE_SYMBOLE", "Symbole")
        ]),
        new("CALENDRIER", "Calendrier", "R_CALENDRIER_VALEUR",
        [
            ("R_CALENDRIER_VALEUR", "Code"), ("R_CALENDRIER_LIBELLE_ECRAN", "LibelleEcran"), ("R_CALENDRIER_SYNONYME", "Synonyme"),
            ("R_CALENDRIER_ISO", "CodeIso"), ("R_CALENDRIER_SYNO_AMITEL", "SynonymeAmitel"), ("R_CALENDRIER_SYNO_AGORA", "SynonymeAgora"),
            ("R_CALENDRIER_SYNO_GAGI", "SynonymeGagi"), ("R_CALENDRIER_SYNO_PARIS", "SynonymeParis"),
            ("R_CALENDRIER_AIDE_LIGNE", "AideEnLigne"), ("R_CALENDRIER_CONSIGNES", "Consignes"),
            ("R_CALENDRIER_TEXTES_LEGAUX", "TextesLegaux"), ("R_CALENDRIER_ABREGE_EDIT", "EditionAbregee"),
            ("R_CALENDRIER_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_CALENDRIER_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_CALENDRIER_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_CALENDRIER_GENRE", "EstMasculin"),
            ("R_CALENDRIER_NOMBRE", "EstSingulier"), ("R_CALENDRIER_DATE_CREATION", "CreeLe"), ("R_CALENDRIER_AUTEUR_CREATION", "CreePar"),
            ("R_CALENDRIER_DATE_MODIF", "ModifieLe"), ("R_CALENDRIER_AUTEUR_MODIF", "ModifiePar"),
            ("R_CALENDRIER_DATE_DESACTIVATION", "DesactiveLe"), ("R_CALENDRIER_ETAT", "Etat"),
            ("R_CALENDRIER_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_CALENDRIER_CALENDRIER", "EstAuCalendrier"),
            ("R_CALENDRIER_DELAI", "Delai"), ("R_CALENDRIER_TYPE_AUD_CAB", "TypeAudienceCabinet"),
            ("R_CALENDRIER_TYPE_CLASSEMENT", "TypeClassement"), ("R_CALENDRIER_CODE_EVE_PRO", "CodeEvenementProcedure"),
            ("R_CALENDRIER_LIBELLE", "Libelle"), ("R_CALENDRIER_PAS_RECHERCHE", "PasRecherche"),
            ("R_CALENDRIER_DATE_EXPERIAN", "DateExperian"), ("R_CALENDRIER_TOP_EXPERIAN", "ATopExperian"),
            ("R_CALENDRIER_CODE_EVE_PRO_CREATION", "CodeEvenementProcedureCreation")
        ]),
        new("CODE_NAF", "CodeNaf", "R_CODENAF_VALEUR",
        [
            ("R_CODENAF_VALEUR", "Code"), ("R_CODENAF_LIBELLE_ECRAN", "LibelleEcran"), ("R_CODENAF_ISO", "CodeIso"),
            ("R_CODENAF_SYNONYME", "Synonyme"), ("R_CODENAF_AMITEL", "SynonymeAmitel"), ("R_CODENAF_AGORA", "SynonymeAgora"),
            ("R_CODENAF_GAGI", "SynonymeGagi"), ("R_CODENAF_PARIS", "SynonymeParis"),
            ("R_CODENAF_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_CODENAF_REC_AUTH", "ReceptionAutorisation"),
            ("R_CODENAF_REC_STOP", "ReceptionArret"), ("R_CODENAF_REC_NIV", "ReceptionNiveau"),
            ("R_CODENAF_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_CODENAF_EMI_AUTH", "EmissionAutorisation"),
            ("R_CODENAF_EMI_STOP", "EmissionArret"), ("R_CODENAF_LIBELLE_ACTIVITE", "LibelleActivite"),
            ("R_CODENAF_CONSIGNES", "Consignes"), ("R_CODENAF_MEMO_REGLEMENTA", "MemoReglementation"),
            ("R_CODENAF_NATURE_ACTI_COMPA", "NatureActiviteCompatible"), ("R_CODENAF_EQUI_CODE_APE", "EquivalentCodeApe"),
            ("R_CODENAF_ABREGE_EDIT", "EditionAbregee"), ("R_CODENAF_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_CODENAF_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_CODENAF_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_CODENAF_GENRE", "EstMasculin"), ("R_CODENAF_NOMBRE", "EstSingulier"), ("R_CODENAF_DATE_CREATION", "CreeLe"),
            ("R_CODENAF_AUTEUR_CREATION", "CreePar"), ("R_CODENAF_DATE_MODIF", "ModifieLe"), ("R_CODENAF_AUTEUR_MODIF", "ModifiePar"),
            ("R_CODENAF_DATE_DESACTIVATION", "DesactiveLe"), ("R_CODENAF_ETAT", "Etat"),
            ("R_CODENAF_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("DEPARTEMENT", "Departement", "R_DEPARTEMEN_VALEUR",
        [
            ("R_DEPARTEMEN_VALEUR", "Code"), ("R_DEPARTEMEN_LIBELLE_ECRAN", "LibelleEcran"), ("R_DEPARTEMEN_SYNONYME", "Synonyme"),
            ("R_DEPARTEMEN_NOM_MAJUSCULE", "NomMajuscule"), ("R_DEPARTEMEN_NOM_MINUSCULE", "NomMinuscule"),
            ("R_DEPARTEMEN_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("TYPE_GREFFE", "TypeGreffe", "R_TYPEGREFFE_VALEUR",
        [
            ("R_TYPEGREFFE_VALEUR", "Code"), ("R_TYPEGREFFE_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPEGREFFE_SYNONYME", "Synonyme"),
            ("R_TYPEGREFFE_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_TYPEGREFFE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"),
            ("R_TYPEGREFFE_NOM_GREFFE_MIN", "NomGreffeMinuscule"), ("R_TYPEGREFFE_NOM_GREFFE_MAJ", "NomGreffeMajuscule"),
            ("R_TYPEGREFFE_NOM_TRIBUNAL_MIN", "NomTribunalMinuscule"), ("R_TYPEGREFFE_NOM_TRIBUNAL_MAJ", "NomTribunalMajuscule"),
            ("R_TYPEGREFFE_TYPE_TRIBUNAL_BODACC", "TypeTribunalBodacc"), ("R_TYPEGREFFE_TYPE_TRIBUNAL_JAL", "TypeTribunalJal")
        ]),
        new("STATUT", "Statut", "R_STATUT_VALEUR",
        [
            ("R_STATUT_VALEUR", "Code"), ("R_STATUT_LIBELLE_ECRAN", "LibelleEcran"), ("R_STATUT_SYNONYME", "Synonyme"),
            ("R_STATUT_ISO", "CodeIso"), ("R_STATUT_SYNO_AMITEL", "SynonymeAmitel"), ("R_STATUT_SYNO_AGORA", "SynonymeAgora"),
            ("R_STATUT_SYNO_GAGI", "SynonymeGagi"), ("R_STATUT_SYNO_PARIS", "SynonymeParis"), ("R_STATUT_AIDE_LIGNE", "AideEnLigne"),
            ("R_STATUT_CONSIGNES", "Consignes"), ("R_STATUT_TEXTES_LEGAUX", "TextesLegaux"), ("R_STATUT_ABREGE_EDIT", "EditionAbregee"),
            ("R_STATUT_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_STATUT_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_STATUT_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_STATUT_GENRE", "EstMasculin"), ("R_STATUT_NOMBRE", "EstSingulier"),
            ("R_STATUT_DATE_CREATION", "CreeLe"), ("R_STATUT_AUTEUR_CREATION", "CreePar"), ("R_STATUT_DATE_MODIF", "ModifieLe"),
            ("R_STATUT_AUTEUR_MODIF", "ModifiePar"), ("R_STATUT_DATE_DESACTIVATION", "DesactiveLe"), ("R_STATUT_ETAT", "Etat"),
            ("R_STATUT_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_STATUT_JUGE", "Juge"),
            ("R_STATUT_PRESIDENT_OU_VICE", "PresidentOuVice")
        ]),
        new("QUALIF_PROFESSION", "QualificationProfession", "R_QUALIFPROF_VALEUR",
        [
            ("R_QUALIFPROF_VALEUR", "Code"), ("R_QUALIFPROF_LIBELLE_ECRAN", "LibelleEcran"), ("R_QUALIFPROF_ISO", "CodeIso"),
            ("R_QUALIFPROF_SYNONYME", "Synonyme"), ("R_QUALIFPROF_SYNO_AMITEL", "SynonymeAmitel"),
            ("R_QUALIFPROF_SYNO_AGORA", "SynonymeAgora"), ("R_QUALIFPROF_SYNO_GAGI", "SynonymeGagi"),
            ("R_QUALIFPROF_SYNO_PARIS", "SynonymeParis"), ("R_QUALIFPROF_AIDE_LIGNE", "AideEnLigne"),
            ("R_QUALIFPROF_CONSIGNES", "Consignes"), ("R_QUALIFPROF_TEXTES_LEGAUX", "TextesLegaux"),
            ("R_QUALIFPROF_ABREGE_EDIT", "EditionAbregee"), ("R_QUALIFPROF_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_QUALIFPROF_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_QUALIFPROF_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_QUALIFPROF_GENRE", "EstMasculin"), ("R_QUALIFPROF_NOMBRE", "EstSingulier"), ("R_QUALIFPROF_DATE_CREATION", "CreeLe"),
            ("R_QUALIFPROF_AUTEUR_CREATION", "CreePar"), ("R_QUALIFPROF_DATE_MODIF", "ModifieLe"),
            ("R_QUALIFPROF_AUTEUR_MODIF", "ModifiePar"), ("R_QUALIFPROF_DATE_DESACTIVATIO", "DesactiveLe"), ("R_QUALIFPROF_ETAT", "Etat"),
            ("R_QUALIFPROF_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("COMMUNE", "Commune", "R_COMMUNE_ID_COMMN",
        [
            ("R_COMMUNE_COMMUNE", "Nom"), ("R_COMMUNE_COMMUNE_MAJ", "NomMajuscule"), ("R_COMMUNE_COMMUNE_MIN", "NomMinuscule"),
            ("R_COMMUNE_ABREGE_COURANT", "AbregeCourant"), ("R_COMMUNE_CODE_POSTAL", "CodePostal"), ("R_COMMUNE_CODE_GREFFE", "CodeGreffe"),
            ("R_COMMUNE_LETTRE_CODE_GREFFE", "LettreCodeGreffe"), ("R_COMMUNE_CODE_INSEE", "CodeInsee"),
            ("R_COMMUNE_CODE_COMMUNE", "CodeCommune"), ("R_COMMUNE_CODE_CANTON", "CodeCanton"), ("R_COMMUNE_CODE_TGI", "CodeTgi"),
            ("R_COMMUNE_CODE_PRUDHOMME", "CodePrudhomme"), ("R_COMMUNE_CODE_TI", "CodeTi"), ("R_COMMUNE_CFE_COMMERCE", "CfeCommerce"),
            ("R_COMMUNE_CFE_METIERS", "CfeMetiers"), ("R_COMMUNE_CHOIX_GEO", "ChoixGeographique"),
            ("R_COMMUNE_CODE_ROUTAGE", "CodeRoutage"), ("R_COMMUNE_POPULATION", "Population"), ("R_COMMUNE_CODE_PERIME", "EstPerime"),
            ("R_COMMUNE_PARTICULAR_LOCA", "ParticulariteLocalite"), ("R_COMMUNE_PARTICULAR_BUREAU", "ParticulariteBureau"),
            ("R_COMMUNE_LOCALITE_POSTALE", "LocalitePostale"), ("R_COMMUNE_SYNONYME", "Synonyme"),
            ("R_COMMUNE_ABREGE_EDIT", "EditionAbregee"), ("R_COMMUNE_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_COMMUNE_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_COMMUNE_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_COMMUNE_DATE_CREATION", "CreeLe"), ("R_COMMUNE_AUTEUR_CREATION", "CreePar"), ("R_COMMUNE_DATE_MODIF", "ModifieLe"),
            ("R_COMMUNE_AUTEUR_MODIF", "ModifiePar"), ("R_COMMUNE_DATE_DESACTIVATION", "DesactiveLe"), ("R_COMMUNE_ETAT", "Etat"),
            ("R_COMMUNE_MOTS_DIREC", "MotsDirecteurs"), ("R_COMMUNE_REC_FREQEXPERT", "ReceptionFrequenceExpert"),
            ("R_COMMUNE_REC_AUTH", "ReceptionAutorisation"), ("R_COMMUNE_REC_STOP", "ReceptionArret"),
            ("R_COMMUNE_REC_NIV", "ReceptionNiveau"), ("R_COMMUNE_EMI_FREQEXPERT", "EmissionFrequenceExpert"),
            ("R_COMMUNE_EMI_AUTH", "EmissionAutorisation"), ("R_COMMUNE_EMI_STOP", "EmissionArret"), ("R_COMMUNE_CFE_M", "CfeM"),
            ("R_COMMUNE_CFE_C", "CfeC"), ("R_COMMUNE_CFE_G", "CfeG"), ("R_COMMUNE_CFE_U", "CfeU"), ("R_COMMUNE_CFE_I", "CfeI"),
            ("R_COMMUNE_CFE_A", "CfeA"), ("R_COMMUNE_CFE_T", "CfeT"), ("R_COMMUNE_CFE_B", "CfeB"), ("R_COMMUNE_CFE_Q", "CfeQ"),
            ("R_COMMUNE_CFE_D", "CfeD"), ("R_COMMUNE_CFE_X", "CfeX"), ("R_COMMUNE_ARRONDISSEMENT", "Arrondissement"),
            ("R_COMMUNE_CFE_F", "CfeF"), ("R_COMMUNE_CJN_COURRIER", "ACourrierCjn"), ("R_COMMUNE_DEPARTEMENT", "Departement")
        ]) { Liens = ["Departement"] },
        new("INFO_GREFFE", "InformationGreffe", "CODE_GREFFE",
        [
            ("CODE_GREFFE", "CodeGreffe"), ("CODE_GREFFE_AGRESSO", "CodeGreffeAgresso"), ("SYNONYME", "Synonyme"),
            ("MODE_COMPTABILISATION", "ModeComptabilisation"), ("NIVEAU_ROMPU", "NiveauRompu"), ("DIFFERE", "EstDiffere"),
            ("NIVEAU_DOMAINE", "NiveauDomaine"), ("DATE_MODIF", "ModifieLe"), ("STATUT", "Statut"),
            ("DEBUT_ANNEE_GREFFE", "DebutAnneeGreffe"), ("FIN_ANNEE_GREFFE", "FinAnneeGreffe"), ("NOTES", "Notes"),
            ("LIGNE_ADRESSE", "LigneAdresse"), ("CODE_POSTAL", "CodePostal"), ("VILLE", "Ville"), ("SIREN", "Siren"),
            ("CODE_GREFFE_POURADRESSE", "CodeGreffePourAdresse"), ("NOM_TGI", "NomTgi"), ("ADRESSE_TGI", "AdresseTgi"),
            ("GESTION_ARCHIVE", "AGestionArchive"), ("SERVEUR_EDITION", "ServeurEdition"), ("SITE_LOCAL", "SiteLocal"),
            ("NOM_COUR_APPEL", "NomCourAppel"), ("CODE_CLIENT_EXPERIAN", "CodeClientExperian"),
            ("CODE_ABONNE_EXPERIAN", "CodeAbonneExperian"), ("LRAR_RAISON_SOCIALE", "LrarRaisonSociale"),
            ("LRAR_SITE_DEPOT", "LrarSiteDepot"), ("LRAR_NUM_COCLICO", "LrarNumeroCoclico"),
            ("LRAR_NUM_CPTE_SUIVI", "LrarNumeroCompteSuivi"), ("LR_NUM_CPTE_SUIVI", "LrNumeroCompteSuivi"), ("CIVILITE_TGI", "CiviliteTgi"),
            ("ADRESSE_MAIL_RCS", "CourrielRcs"), ("ADRESSE_MAIL_JUDICIAIRE", "CourrielJudiciaire"),
            ("ADRESSE_MAIL_NANTISSEMENTS", "CourrielNantissements"), ("ADRESSE_MAIL_COMPTABILITE", "CourrielComptabilite"),
            ("ADRESSE_MAIL_NO_REPLY", "CourrielSansReponse"), ("ADRESSE_MAIL_ACCUSE_ENVOI_JUD", "CourrielAccuseEnvoiJudiciaire"),
            ("NOM_COMPLET_COUR_APPEL", "NomCompletCourAppel"), ("ADRESSE_COUR_APPEL", "AdresseCourAppel"),
            ("ADRESSE_MAIL_ACCUSE_ENVOI_CPT", "CourrielAccuseEnvoiComptabilite"),
            ("ADRESSE_MAIL_ACCUSE_ENVOI_NANT", "CourrielAccuseEnvoiNantissements"),
            ("ADRESSE_MAIL_ACCUSE_ENVOI_RCS", "CourrielAccuseEnvoiRcs"), ("DE_VILLE_TGI", "DeVilleTgi"),
            ("TVA_INTRA", "TvaIntracommunautaire"), ("SIRET", "Siret"), ("CERTIF_NF525", "CertificatNf525"),
            ("DATE_ACTIVATION_CERTIF_NF525", "ActivationCertificatNf525Le"), ("FORME_JURIDIQUE", "FormeJuridique"),
            ("VILLE_RCS", "VilleRcs")
        ]) { Liens = ["CodeGreffe"], Conversions = new() { ["NIVEAU_ROMPU"] = "decimal(38,12)" } },
        new("GREFFIER_ASSERMENTE", "GreffierAssermente", "GRASS_ID_GRASS",
        [
            ("GRASS_ABREGE", "Abrege"), ("GRASS_CIVILITE", "Civilite"), ("GRASS_NOM", "Nom"), ("GRASS_PRENOM", "Prenom"),
            ("GRASS_STATUT", "Statut"), ("GRASS_TEXTE_LIE", "TexteLie"), ("GRASS_ADRESSE_MAIL", "Courriel"),
            ("GRASS_TELEPHONE", "Telephone"), ("GRASS_FAX", "Fax"), ("GRASS_TOP_EXPERIAN", "ATopExperian"),
            ("GRASS_DATE_EXPERIAN", "DateExperian"), ("GRASS_ACTIF", "EstActif"), ("GRASS_ID_UTLST", "IdUtilisateurV2"),
            ("GRASS_ADRESSE_BOITE_X", "AdresseBoiteX")
        ]) { Liens = ["Civilite"] },
        new("DATE_TRAVAIL", "DateTravail", "DTTRV_CODE_DATE_TRAVAIL",
        [
            ("DTTRV_CODE_DATE_TRAVAIL", "Code"), ("DTTRV_LIBELLE", "Libelle"), ("DTTRV_DATE_TRAVAIL", "DateTravail"),
            ("DTTRV_ANCIENNE_DATE_TRAVA", "AncienneDateTravail"), ("DTTRV_DATE_FRAICHEUR", "DateFraicheur"),
            ("DTTRV_AUTOMATIQUE", "EstAutomatique"), ("DTTRV_ACTIF", "EstActif"), ("DTTRV_AUTOMATIQUE_FRAICHEUR", "EstAutomatiqueFraicheur")
        ]),
        new("ANCIEN_CODE_GREFFE", "AncienCodeGreffe", "ANCIEN_CODE",
        [
            ("LIBELLE_GREFFE", "LibelleGreffe"), ("ANCIEN_CODE", "AncienCode"), ("NOUVEAU_CODE", "NouveauCode"),
            ("COMMENTAIRE", "Commentaire")
        ]) { Liens = ["NouveauCode"] },
        new("ENTITE", "Entite", "ENTT_CODE_ENTITE",
        [
            ("ENTT_CODE_ENTITE", "Code"), ("ENTT_LIBELLE", "Libelle"), ("ENTT_TABLE", "TableV2Source"),
            ("ENTT_ATTRIBUT_CLE", "AttributCle"), ("ENTT_ATTRIBUT_LIBELLE", "AttributLibelle"),
            ("ENTT_ATTRIBUTS_ADRESSE", "AttributsAdresse"), ("ENTT_REQUETTE", "Requete"), ("ENTT_TETE_DE_BRANCHE", "TeteDeBranche"),
            ("ENTT_ATTRIBUT_PAYS", "AttributPays")
        ]),
        new("PARAMETRE_UTILISATEUR", "ParametreUtilisateur", "PRMTR_ID_PRMTR",
        [
            ("PRMTR_ID_UTLST", "IdUtilisateurV2"), ("PRMTR_NOM_PARAMETRE", "Nom"), ("PRMTR_VALEUR_PARAMETRE", "Valeur")
        ]),
        new("MENU_ONGLET", "MenuOnglet", "MONGL_NOM",
        [
            ("MONGL_NOM", "Code"), ("MONGL_NUM_ORDRE", "NumeroOrdre"), ("MONGL_LIBELLE", "Libelle"), ("MONGL_NOM_IMAGE", "NomImage"),
            ("MONGL_TITRE", "Titre"), ("MONGL_ONLYADMIN", "EstReserveAdministrateur")
        ]),
        new("MENU_SOUSMENU", "MenuSousMenu", "MSSMNU_NOM",
        [
            ("MSSMNU_NOM", "Code"), ("MSSMNU_LIBELLE", "Libelle"), ("MSSMNU_DESCRIPTION", "Description")
        ]),
        new("MENU_ONGLET_SOUSMENU", "MenuOngletSousMenu", "MOSM_ID_MOSM",
        [
            ("MOSM_MONGL_NOM", "CodeOnglet"), ("MOSM_MSSMNU_NOM", "CodeSousMenu"), ("MOSM_NUM_ORDRE", "NumeroOrdre")
        ]) { Liens = ["CodeOnglet", "CodeSousMenu"] },
        new("MENU_SOUSMENU_PROCESSUS", "MenuSousMenuProcessus", "MSMP_ID_MSMP",
        [
            ("MSMP_MSSMNU_NOM", "CodeSousMenu"), ("MSMP_PROCF_CODE_PROC", "CodeProcessus")
        ]) { Liens = ["CodeSousMenu"] },
        new("CODE_APE", "CodeApe", "R_CODEAPE_VALEUR",
        [
            ("R_CODEAPE_VALEUR", "Code"), ("R_CODEAPE_LIBELLE_ECRAN", "LibelleEcran"), ("R_CODEAPE_ISO", "CodeIso"),
            ("R_CODEAPE_SYNONYME", "Synonyme"), ("R_CODEAPE_AMITEL", "SynonymeAmitel"), ("R_CODEAPE_AGORA", "SynonymeAgora"),
            ("R_CODEAPE_GAGI", "SynonymeGagi"), ("R_CODEAPE_PARIS", "SynonymeParis"),
            ("R_CODEAPE_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_CODEAPE_REC_AUTH", "ReceptionAutorisation"),
            ("R_CODEAPE_REC_STOP", "ReceptionArret"), ("R_CODEAPE_REC_NIV", "ReceptionNiveau"),
            ("R_CODEAPE_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_CODEAPE_EMI_AUTH", "EmissionAutorisation"),
            ("R_CODEAPE_EMI_STOP", "EmissionArret"), ("R_CODEAPE_LIBELLE_ACTIVITE", "LibelleActivite"),
            ("R_CODEAPE_CONSIGNES", "Consignes"), ("R_CODEAPE_MEMO_REGLEMENTA", "MemoReglementation"),
            ("R_CODEAPE_NATURE_ACTI_COMPA", "NatureActiviteCompatible"), ("R_CODEAPE_EQUI_CODE_NAF", "EquivalentCodeNaf"),
            ("R_CODEAPE_ABREGE_EDIT", "EditionAbregee"), ("R_CODEAPE_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_CODEAPE_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_CODEAPE_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_CODEAPE_GENRE", "EstMasculin"), ("R_CODEAPE_NOMBRE", "EstSingulier"), ("R_CODEAPE_DEGRE_HABILITATION", "DegreHabilitation"),
            ("R_CODEAPE_DATE_CREATION", "CreeLe"), ("R_CODEAPE_AUTEUR_CREATION", "CreePar"), ("R_CODEAPE_DATE_MODIF", "ModifieLe"),
            ("R_CODEAPE_AUTEUR_MODIF", "ModifiePar"), ("R_CODEAPE_DATE_DESACTIVATION", "DesactiveLe"), ("R_CODEAPE_ETAT", "Etat"),
            ("R_CODEAPE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("CODE_SITUATION", "CodeSituation", "R_CODESITUAT_VALEUR",
        [
            ("R_CODESITUAT_VALEUR", "Code"), ("R_CODESITUAT_LIBELLE_ECRAN", "LibelleEcran"), ("R_CODESITUAT_ISO", "CodeIso"),
            ("R_CODESITUAT_SYNONYME", "Synonyme"), ("R_CODESITUAT_AMITEL", "SynonymeAmitel"), ("R_CODESITUAT_AGORA", "SynonymeAgora"),
            ("R_CODESITUAT_GAGI", "SynonymeGagi"), ("R_CODESITUAT_PARIS", "SynonymeParis"),
            ("R_CODESITUAT_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_CODESITUAT_REC_AUTH", "ReceptionAutorisation"),
            ("R_CODESITUAT_REC_STOP", "ReceptionArret"), ("R_CODESITUAT_REC_NIV", "ReceptionNiveau"),
            ("R_CODESITUAT_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_CODESITUAT_EMI_AUTH", "EmissionAutorisation"),
            ("R_CODESITUAT_EMI_STOP", "EmissionArret"), ("R_CODESITUAT_AIDE_LIGNE", "AideEnLigne"), ("R_CODESITUAT_CONSIGNES", "Consignes"),
            ("R_CODESITUAT_TEXTES_LEGAUX", "TextesLegaux"), ("R_CODESITUAT_SAISIE_MARIAGE", "ASaisieMariage"),
            ("R_CODESITUAT_CODE_NFEAI", "CodeNfeai"), ("R_CODESITUAT_CODE_INPI", "CodeInpi"), ("R_CODESITUAT_VALEUR_INPI", "ValeurInpi"),
            ("R_CODESITUAT_ABREGE_EDIT", "EditionAbregee"), ("R_CODESITUAT_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_CODESITUAT_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_CODESITUAT_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_CODESITUAT_GENRE", "EstMasculin"), ("R_CODESITUAT_NOMBRE", "EstSingulier"), ("R_CODESITUAT_ORIENTATION", "Orientation"),
            ("R_CODESITUAT_DATE_CREATION", "CreeLe"), ("R_CODESITUAT_AUTEUR_CREATION", "CreePar"), ("R_CODESITUAT_DATE_MODIF", "ModifieLe"),
            ("R_CODESITUAT_AUTEUR_MODIF", "ModifiePar"), ("R_CODESITUAT_DATE_DESACTIVATIO", "DesactiveLe"), ("R_CODESITUAT_ETAT", "Etat"),
            ("R_CODESITUAT_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_CODESITUAT_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"),
            ("R_CODESITUAT_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission")
        ]),
        new("ETAT_INFO", "EtatInformation", "R_ETATINFO_VALEUR",
        [
            ("R_ETATINFO_VALEUR", "Code"), ("R_ETATINFO_LIBELLE_ECRAN", "LibelleEcran"), ("R_ETATINFO_ISO", "CodeIso"),
            ("R_ETATINFO_SYNONYME", "Synonyme"), ("R_ETATINFO_REC_FREQEXPERT", "ReceptionFrequenceExpert"),
            ("R_ETATINFO_REC_AUTH", "ReceptionAutorisation"), ("R_ETATINFO_REC_STOP", "ReceptionArret"),
            ("R_ETATINFO_REC_NIV", "ReceptionNiveau"), ("R_ETATINFO_EMI_FREQEXPERT", "EmissionFrequenceExpert"),
            ("R_ETATINFO_EMI_AUTH", "EmissionAutorisation"), ("R_ETATINFO_EMI_STOP", "EmissionArret"),
            ("R_ETATINFO_ABREGE_EDIT", "EditionAbregee"), ("R_ETATINFO_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_ETATINFO_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_ETATINFO_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_ETATINFO_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("INSEE_TRANCHE_EFFECTIF", "TrancheEffectifInsee", "R_INSEETRANC_VALEUR",
        [
            ("R_INSEETRANC_VALEUR", "Code"), ("R_INSEETRANC_LIBELLE_ECRAN", "LibelleEcran"), ("R_INSEETRANC_ISO", "CodeIso"),
            ("R_INSEETRANC_SYNONYME", "Synonyme"), ("R_INSEETRANC_AMITEL", "SynonymeAmitel"), ("R_INSEETRANC_AGORA", "SynonymeAgora"),
            ("R_INSEETRANC_GAGI", "SynonymeGagi"), ("R_INSEETRANC_PARIS", "SynonymeParis"),
            ("R_INSEETRANC_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_INSEETRANC_REC_AUTH", "ReceptionAutorisation"),
            ("R_INSEETRANC_REC_STOP", "ReceptionArret"), ("R_INSEETRANC_REC_NIV", "ReceptionNiveau"),
            ("R_INSEETRANC_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_INSEETRANC_EMI_AUTH", "EmissionAutorisation"),
            ("R_INSEETRANC_EMI_STOP", "EmissionArret"), ("R_INSEETRANC_EFF_MIN", "EffectifMinimum"),
            ("R_INSEETRANC_EFF_MAX", "EffectifMaximum"), ("R_INSEETRANC_AIDE_LIGNE", "AideEnLigne"),
            ("R_INSEETRANC_CONSIGNES", "Consignes"), ("R_INSEETRANC_ABREGE_EDIT", "EditionAbregee"),
            ("R_INSEETRANC_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_INSEETRANC_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_INSEETRANC_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_INSEETRANC_DATE_CREATION", "CreeLe"),
            ("R_INSEETRANC_AUTEUR_CREATION", "CreePar"), ("R_INSEETRANC_DATE_MODIF", "ModifieLe"),
            ("R_INSEETRANC_AUTEUR_MODIF", "ModifiePar"), ("R_INSEETRANC_DATE_DESACTIVATIO", "DesactiveLe"), ("R_INSEETRANC_ETAT", "Etat"),
            ("R_INSEETRANC_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("LOCALISATION", "Localisation", "R_LOCALISATI_VALEUR",
        [
            ("R_LOCALISATI_VALEUR", "Code"), ("R_LOCALISATI_LIBELLE_ECRAN", "LibelleEcran"), ("R_LOCALISATI_SYNONYME", "Synonyme"),
            ("R_LOCALISATI_ISO", "CodeIso"), ("R_LOCALISATI_SYNO_AMITEL", "SynonymeAmitel"), ("R_LOCALISATI_SYNO_AGORA", "SynonymeAgora"),
            ("R_LOCALISATI_SYNO_GAGI", "SynonymeGagi"), ("R_LOCALISATI_SYNO_PARIS", "SynonymeParis"),
            ("R_LOCALISATI_AIDE_LIGNE", "AideEnLigne"), ("R_LOCALISATI_CONSIGNES", "Consignes"),
            ("R_LOCALISATI_TEXTES_LEGAUX", "TextesLegaux"), ("R_LOCALISATI_ABREGE_EDIT", "EditionAbregee"),
            ("R_LOCALISATI_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_LOCALISATI_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_LOCALISATI_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_LOCALISATI_GENRE", "EstMasculin"),
            ("R_LOCALISATI_NOMBRE", "EstSingulier"), ("R_LOCALISATI_DATE_CREATION", "CreeLe"), ("R_LOCALISATI_AUTEUR_CREATION", "CreePar"),
            ("R_LOCALISATI_DATE_MODIF", "ModifieLe"), ("R_LOCALISATI_AUTEUR_MODIF", "ModifiePar"),
            ("R_LOCALISATI_DATE_DESACTIVATION", "DesactiveLe"), ("R_LOCALISATI_ETAT", "Etat"),
            ("R_LOCALISATI_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("PARAM_REFERENCE", "ParametreReference", "R_PARAMREFER_VALEUR",
        [
            ("R_PARAMREFER_VALEUR", "Code"), ("R_PARAMREFER_LIBELLE_ECRAN", "LibelleEcran"), ("R_PARAMREFER_ISO", "CodeIso"),
            ("R_PARAMREFER_SYNONYME", "Synonyme"), ("R_PARAMREFER_AMITEL", "SynonymeAmitel"), ("R_PARAMREFER_AGORA", "SynonymeAgora"),
            ("R_PARAMREFER_GAGI", "SynonymeGagi"), ("R_PARAMREFER_PARIS", "SynonymeParis"),
            ("R_PARAMREFER_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_PARAMREFER_REC_AUTH", "ReceptionAutorisation"),
            ("R_PARAMREFER_REC_STOP", "ReceptionArret"), ("R_PARAMREFER_REC_NIV", "ReceptionNiveau"),
            ("R_PARAMREFER_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_PARAMREFER_EMI_AUTH", "EmissionAutorisation"),
            ("R_PARAMREFER_EMI_STOP", "EmissionArret"), ("R_PARAMREFER_ABREGE_EDIT", "EditionAbregee"),
            ("R_PARAMREFER_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_PARAMREFER_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_PARAMREFER_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_PARAMREFER_PREFIXE", "Prefixe"),
            ("R_PARAMREFER_CONSIGNES", "Consignes"), ("R_PARAMREFER_DATE_CREATION", "CreeLe"), ("R_PARAMREFER_AUTEUR_CREATION", "CreePar"),
            ("R_PARAMREFER_DATE_MODIF", "ModifieLe"), ("R_PARAMREFER_AUTEUR_MODIF", "ModifiePar"),
            ("R_PARAMREFER_DATE_DESACTIVATIO", "DesactiveLe"), ("R_PARAMREFER_ETAT", "Etat"),
            ("R_PARAMREFER_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_PARAMREFER_PARAM_GREFFE", "EstParametreGreffe"),
            ("R_PARAMREFER_PARAM_COMITE", "EstParametreComite"), ("R_PARAMREFER_PARAM_AMITEL", "EstParametreAmitel")
        ]),
        new("PARTENAIRE", "Partenaire", "R_PARTENAIRE_VALEUR",
        [
            ("R_PARTENAIRE_VALEUR", "Code"), ("R_PARTENAIRE_LIBELLE_ECRAN", "LibelleEcran"), ("R_PARTENAIRE_SYNONYME", "Synonyme"),
            ("R_PARTENAIRE_ISO", "CodeIso"), ("R_PARTENAIRE_AIDE_LIGNE", "AideEnLigne"), ("R_PARTENAIRE_CONSIGNES", "Consignes"),
            ("R_PARTENAIRE_TEXTES_LEGAUX", "TextesLegaux"), ("R_PARTENAIRE_ABREGE_EDIT", "EditionAbregee"),
            ("R_PARTENAIRE_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_PARTENAIRE_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_PARTENAIRE_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_PARTENAIRE_DATE_CREATION", "CreeLe"),
            ("R_PARTENAIRE_AUTEUR_CREATION", "CreePar"), ("R_PARTENAIRE_DATE_MODIF", "ModifieLe"),
            ("R_PARTENAIRE_AUTEUR_MODIF", "ModifiePar"), ("R_PARTENAIRE_DATE_DESACTIVATION", "DesactiveLe"), ("R_PARTENAIRE_ETAT", "Etat"),
            ("R_PARTENAIRE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_PARTENAIRE_TYPE_PARTENAIRE", "TypePartenaire"),
            ("R_PARTENAIRE_VILLE", "Ville"), ("R_PARTENAIRE_ANTENNE", "EstAntenne"), ("R_PARTENAIRE_INFOGREFFE", "CodeInfogreffe")
        ]),
        new("PIECE_IDENTITE", "PieceIdentite", "R_PIECEIDENT_VALEUR",
        [
            ("R_PIECEIDENT_VALEUR", "Code"), ("R_PIECEIDENT_LIBELLE_ECRAN", "LibelleEcran"), ("R_PIECEIDENT_SYNONYME", "Synonyme"),
            ("R_PIECEIDENT_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_PIECEIDENT_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"),
            ("R_PIECEIDENT_VALEUR_DOCVERIF", "CodeDocverif")
        ]),
        new("SENS_DATE_ENTOURAGE", "SensDateEntourage", "R_SENSDATEEN_VALEUR",
        [
            ("R_SENSDATEEN_VALEUR", "Code"), ("R_SENSDATEEN_LIBELLE_ECRAN", "LibelleEcran"), ("R_SENSDATEEN_ISO", "CodeIso"),
            ("R_SENSDATEEN_SYNONYME", "Synonyme"), ("R_SENSDATEEN_AMITEL", "SynonymeAmitel"), ("R_SENSDATEEN_AGORA", "SynonymeAgora"),
            ("R_SENSDATEEN_GAGI", "SynonymeGagi"), ("R_SENSDATEEN_PARIS", "SynonymeParis"),
            ("R_SENSDATEEN_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_SENSDATEEN_REC_AUTH", "ReceptionAutorisation"),
            ("R_SENSDATEEN_REC_STOP", "ReceptionArret"), ("R_SENSDATEEN_REC_NIV", "ReceptionNiveau"),
            ("R_SENSDATEEN_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_SENSDATEEN_EMI_AUTH", "EmissionAutorisation"),
            ("R_SENSDATEEN_EMI_STOP", "EmissionArret"), ("R_SENSDATEEN_AIDE_LIGNE", "AideEnLigne"), ("R_SENSDATEEN_CONSIGNE", "Consigne"),
            ("R_SENSDATEEN_TEXTES_LEGAUX", "TextesLegaux"), ("R_SENSDATEEN_ABREGE_EDIT", "EditionAbregee"),
            ("R_SENSDATEEN_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_SENSDATEEN_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_SENSDATEEN_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_SENSDATEEN_GENRE", "EstMasculin"),
            ("R_SENSDATEEN_NOMBRE", "EstSingulier"), ("R_SENSDATEEN_DATE_CREATION", "CreeLe"), ("R_SENSDATEEN_AUTEUR_CREATION", "CreePar"),
            ("R_SENSDATEEN_DATE_MODIF", "ModifieLe"), ("R_SENSDATEEN_AUTEUR_MODIF", "ModifiePar"),
            ("R_SENSDATEEN_DATE_DESACTIVATION", "DesactiveLe"), ("R_SENSDATEEN_ETAT", "Etat"),
            ("R_SENSDATEEN_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("STATUT_LOCAL", "StatutLocal", "R_STATUTLOCA_VALEUR",
        [
            ("R_STATUTLOCA_VALEUR", "Code"), ("R_STATUTLOCA_LIBELLE_ECRAN", "LibelleEcran"), ("R_STATUTLOCA_ISO", "CodeIso"),
            ("R_STATUTLOCA_SYNONYME", "Synonyme"), ("R_STATUTLOCA_AMITEL", "SynonymeAmitel"), ("R_STATUTLOCA_AGORA", "SynonymeAgora"),
            ("R_STATUTLOCA_GAGI", "SynonymeGagi"), ("R_STATUTLOCA_PARIS", "SynonymeParis"),
            ("R_STATUTLOCA_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_STATUTLOCA_REC_AUTH", "ReceptionAutorisation"),
            ("R_STATUTLOCA_REC_STOP", "ReceptionArret"), ("R_STATUTLOCA_REC_NIV", "ReceptionNiveau"),
            ("R_STATUTLOCA_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_STATUTLOCA_EMI_AUTH", "EmissionAutorisation"),
            ("R_STATUTLOCA_EMI_STOP", "EmissionArret"), ("R_STATUTLOCA_AIDE_LIGNE", "AideEnLigne"), ("R_STATUTLOCA_CONSIGNES", "Consignes"),
            ("R_STATUTLOCA_TEXTES_LEGAUX", "TextesLegaux"), ("R_STATUTLOCA_LIMITE_ANS", "LimiteAnnees"),
            ("R_STATUTLOCA_LIMITE_MOIS", "LimiteMois"), ("R_STATUTLOCA_ABREGE_EDIT", "EditionAbregee"),
            ("R_STATUTLOCA_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_STATUTLOCA_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_STATUTLOCA_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_STATUTLOCA_GENRE", "EstMasculin"),
            ("R_STATUTLOCA_NOMBRE", "EstSingulier"), ("R_STATUTLOCA_DATE_CREATION", "CreeLe"), ("R_STATUTLOCA_AUTEUR_CREATION", "CreePar"),
            ("R_STATUTLOCA_DATE_MODIF", "ModifieLe"), ("R_STATUTLOCA_AUTEUR_MODIF", "ModifiePar"),
            ("R_STATUTLOCA_DATE_DESACTIVATIO", "DesactiveLe"), ("R_STATUTLOCA_ETAT", "Etat"),
            ("R_STATUTLOCA_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("TITRE_SIEGEANT", "TitreSiegeant", "R_TITRESIEGE_VALEUR",
        [
            ("R_TITRESIEGE_VALEUR", "Code"), ("R_TITRESIEGE_LIBELLE_ECRAN", "LibelleEcran"), ("R_TITRESIEGE_SYNONYME", "Synonyme"),
            ("R_TITRESIEGE_ISO", "CodeIso"), ("R_TITRESIEGE_AIDE_LIGNE", "AideEnLigne"), ("R_TITRESIEGE_CONSIGNES", "Consignes"),
            ("R_TITRESIEGE_TEXTES_LEGAUX", "TextesLegaux"), ("R_TITRESIEGE_SYNO_AMITEL", "SynonymeAmitel"),
            ("R_TITRESIEGE_SYNO_AGORA", "SynonymeAgora"), ("R_TITRESIEGE_SYNO_GAGI", "SynonymeGagi"),
            ("R_TITRESIEGE_SYNO_PARIS", "SynonymeParis"), ("R_TITRESIEGE_ABREGE_EDIT", "EditionAbregee"),
            ("R_TITRESIEGE_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_TITRESIEGE_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_TITRESIEGE_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_TITRESIEGE_GENRE", "EstMasculin"),
            ("R_TITRESIEGE_NOMBRE", "EstSingulier"), ("R_TITRESIEGE_DATE_CREATION", "CreeLe"), ("R_TITRESIEGE_AUTEUR_CREATION", "CreePar"),
            ("R_TITRESIEGE_DATE_MODIF", "ModifieLe"), ("R_TITRESIEGE_AUTEUR_MODIF", "ModifiePar"),
            ("R_TITRESIEGE_DATE_DESACTIVATION", "DesactiveLe"), ("R_TITRESIEGE_ETAT", "Etat"),
            ("R_TITRESIEGE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("TYPE_COMPLEMENT_VOIE", "TypeComplementVoie", "R_TYPECOMPLE_VALEUR",
        [
            ("R_TYPECOMPLE_VALEUR", "Code"), ("R_TYPECOMPLE_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPECOMPLE_ISO", "CodeIso"),
            ("R_TYPECOMPLE_SYNONYME", "Synonyme"), ("R_TYPECOMPLE_DATE_CREATION", "CreeLe"), ("R_TYPECOMPLE_AUTEUR_CREATION", "CreePar"),
            ("R_TYPECOMPLE_DATE_MODIF", "ModifieLe"), ("R_TYPECOMPLE_AUTEUR_MODIF", "ModifiePar"),
            ("R_TYPECOMPLE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_TYPECOMPLE_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_TYPECOMPLE_INFOGREFFE", "CodeInfogreffe")
        ]),
        new("TYPE_LIAISON_2EMEADR", "TypeLiaisonSecondeAdresse", "R_TYPELIAISO_VALEUR",
        [
            ("R_TYPELIAISO_VALEUR", "Code"), ("R_TYPELIAISO_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPELIAISO_ISO", "CodeIso"),
            ("R_TYPELIAISO_SYNONYME", "Synonyme"), ("R_TYPELIAISO_AMITEL", "SynonymeAmitel"), ("R_TYPELIAISO_AGORA", "SynonymeAgora"),
            ("R_TYPELIAISO_GAGI", "SynonymeGagi"), ("R_TYPELIAISO_PARIS", "SynonymeParis"),
            ("R_TYPELIAISO_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_TYPELIAISO_REC_AUTH", "ReceptionAutorisation"),
            ("R_TYPELIAISO_REC_STOP", "ReceptionArret"), ("R_TYPELIAISO_REC_NIV", "ReceptionNiveau"),
            ("R_TYPELIAISO_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_TYPELIAISO_EMI_AUTH", "EmissionAutorisation"),
            ("R_TYPELIAISO_EMI_STOP", "EmissionArret"), ("R_TYPELIAISO_AIDE_LIGNE", "AideEnLigne"), ("R_TYPELIAISO_CONSIGNE", "Consigne"),
            ("R_TYPELIAISO_TEXTES_LEGAUX", "TextesLegaux"), ("R_TYPELIAISO_ABREGE_EDIT", "EditionAbregee"),
            ("R_TYPELIAISO_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_TYPELIAISO_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_TYPELIAISO_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_TYPELIAISO_GENRE", "EstMasculin"),
            ("R_TYPELIAISO_NOMBRE", "EstSingulier"), ("R_TYPELIAISO_DATE_CREATION", "CreeLe"), ("R_TYPELIAISO_AUTEUR_CREATION", "CreePar"),
            ("R_TYPELIAISO_DATE_MODIF", "ModifieLe"), ("R_TYPELIAISO_AUTEUR_MODIF", "ModifiePar"),
            ("R_TYPELIAISO_DATE_DESACTIVATION", "DesactiveLe"), ("R_TYPELIAISO_ETAT", "Etat"),
            ("R_TYPELIAISO_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("TYPE_MOT", "TypeMot", "R_TYPEMOT_VALEUR",
        [
            ("R_TYPEMOT_VALEUR", "Code"), ("R_TYPEMOT_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPEMOT_ISO", "CodeIso"),
            ("R_TYPEMOT_SYNONYME", "Synonyme"), ("R_TYPEMOT_REC_FREQEXPERT", "ReceptionFrequenceExpert"),
            ("R_TYPEMOT_REC_AUTH", "ReceptionAutorisation"), ("R_TYPEMOT_REC_STOP", "ReceptionArret"),
            ("R_TYPEMOT_REC_NIV", "ReceptionNiveau"), ("R_TYPEMOT_EMI_FREQEXPERT", "EmissionFrequenceExpert"),
            ("R_TYPEMOT_EMI_AUTH", "EmissionAutorisation"), ("R_TYPEMOT_EMI_STOP", "EmissionArret"),
            ("R_TYPEMOT_ABREGE_EDIT", "EditionAbregee"), ("R_TYPEMOT_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_TYPEMOT_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_TYPEMOT_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_TYPEMOT_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
    ];
}

namespace RigV3.Serveur.Import;

/// <summary>
/// LES PERSONNES, LEURS NOMS, LEURS ADRESSES ET LEURS ROLES (lot 17 du plan-ed72ac5b, 22/12/2026). Base/migrations/RCS-003_adresses.sql, RCS-004_personnes.sql ;
/// modele-cible.md §§ 2.1, 2.2 et 4.1 ; explique en clair : docs/reconstruction/modele-v3/personnes.md.
///
/// Une adresse garde le numero de la V2 (Id) : les tables encore en v2 et rec la visent par lui. L'identite tiree d'ENTREPRISE aussi.
///
/// QUI EST LA MEME PERSONNE ? Jamais sur une ressemblance. Deux fiches ENTREPRISE ne donnent une personne que si elles portent le meme SIREN valide (neuf
/// chiffres, cle juste) ET le meme nom ou la meme date de naissance. Sinon chacune garde la sienne, et le SIREN ecrit reste lisible dans Identite.SirenDeclare.
/// Le SIREN de la personne va a la fiche qui porte un dossier, sinon a la plus ancienne ; a celle que la V3 porte deja, avant toute autre (<see cref="EnPlace"/>).
/// </summary>
public sealed class ReglesPersonnes : IReglesImport
{
    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables => [Adresses, Personnes, Identites];

    /// <summary>Chaque colonne V2 qui vise une adresse (TABLE:COLONNE,COLONNE). Une adresse que rien ne vise n'est pas reprise (modele-cible.md § 2.2).</summary>
    private const string QuiViseUneAdresse = """
        ACTEUR_INSCRIPTION:ACTINS_ID_ADRBS AFFECTATION_PATRIMOINE:AFFPA_ID_ADRBS BEN_EFFEC_MODAL_CTRL:BENMC_ID_ADRBS
        BEN_EFFEC_MODAL_CTRL_HISTO:BENMCHI_ID_ADRBS BENEFICIAIRE_EFFECTIF:BENEF_ID_ADRBS BENEFICIAIRE_EFFECTIF_HISTO:BENEFHI_ID_ADRBS
        BIEN_CONCERNE:BNCNC_ID_ADRBS BIEN_CONCERNE_PC:BNCPC_ID_ADRBS BODACC_RCS_XML:BDCRCX_ID_ADRBS_EC,BDCRCX_ID_ADRBS_EP,BDCRCX_ID_ADRBS_SP
        CASIER_JUDICIAIRE:CSRJD_ID_ADRBS CLIENT_ADRESSE:CLIAD_ID_ADRBS COMMANDE_ETAT_ENDETTEMENT:CMDEND_ID_ADRBS_CONCERNANT,CMDEND_ID_ADRBS_DBEND
        COMMANDE_WEB:CMDWB_ID_ADRBS,CMDWB_ID_ADRBS_CORRIGEE CONTRAT_APPUI:COAPP_ID_ADRBS COPROPRIETE_BATEAU:COPBT_ID_ADRBS
        CREANCE_TRANSITOIRE:CRTRA_ID_ADRBS_CR,CRTRA_ID_ADRBS_MAND CREANCIER:CREND_ID_ADRBS CREANCIER_PC:CREPC_ID_ADRBS
        CREANCIER_REPERTO:CRRPR_ID_ADRBS DEBITEUR_AUTRE:DBTAT_ID_ADRBS DEBITEUR_END:DBEND_ID_ADRBS,DBEND_ID_ADRBS_DOMICILE
        DEBITEUR_TRANSCOD_NUMDEB:DEB_TRSCOD_ID_ADRBS DEMANDE:DMND_ID_ADRBS DEMAT_PAIEMENT:DMTPMT_ID_ADRBS_PAYEUR DEMAT_RPJC:DMTRPJC_ID_ADRBS
        DEMAT_RPJC_INS:RPJCI_ID_ADRBS DIRIGEANT:DRGNT_ID_ADRBS DIRIGEANT_PC:DRGPC_ID_ADRBS DOMICILE_ELU:DMCEL_ID_ADRBS EDI_IM_CREANCIER:IMCRN_ID_ADRBS
        EDI_IM_DEBITEUR:IMDEB_ID_ADRBS EDI_IM_ORIGINE:IMORI_ID_ADRBS EDI_IS_DEBITEUR:ISDEB_ID_ADRBS,ISDEB_ID_ADRBS_CIBLE ELECTEUR:ELCTR_ID_ADRBS
        ENCAISSEMENT:ENCMT_RECU_ID_ADRBS ENTOURAGE:ENTRG_ID_ADRBS ENTOURAGE_PC:ERGPC_ID_ADRBS ENTREPRISE:ENTRP_ID_ADRBS
        ETABLISSEMENT:ETBLS_ID_ADRBS,ETBLS_ID_ADRBS_ANC ETABLISSEMENT_PC:ETBPC_ID_ADRBS EVENEMENT_PROCEDURE:EVNPR_ID_ADRBS_AUTEUR
        EXPERT:EXPRT_ID_ADRBS FACTURE:FACTU_ID_ADRBS HORS_RESSORT:HRRSS_ID_ADRBS INFO_CFE:INFCF_ID_ADRBS_CORRESPONDANCE,INFCF_ID_ADRBS_SIGNATAIRE
        INFO_DESTINATAIRE:INFDS_ID_ADRBS INSCRIPTION:INEDT_ID_ADRBS INSCRIT_PM:INSPM_ID_ADRBS INSCRIT_PP:INSPP_ID_ADRBS
        INSEE_COORDONNEES:INSCO_ID_ADRBS INTERVENANT_PC:INTRP_ID_ADRBS INTERVENANT_PC_REPER:INTRPR_ID_ADRBS JUGE:JUG_ID_ADRBS
        LETTRE_RECOMMANDEE:LTREC_ID_ADRBS MANDATAIRE:MNDTR_ID_ADRBS MANDATAIRE_PC:MNDPC_ID_ADRBS MENTION_MARGINALE:MNMRG_ID_ADRBS
        NON_INSCRIT:NINSC_ID_ADRBS NOTIFICATION_RCS_XML_DETAIL:NTXDT_ID_ADRBS,NTXDT_ID_ADRBS_ANC,NTXDT_ID_ADRBS_DE
        NOTIFICATION_RCS_XML_DOSSIER:NTXDSS_ID_ADRBS NOTIFICATION_RCS_XML_MANDATAIRE:NTXMDT_ID_ADRBS PARAPHE:PRPH_ID_ADRBS PARQUETIER:PRQTR_ID_ADRBS
        PARTICIPANT:PRTCP_ID_ADRBS PARTIE:PRT_ID_ADRBS PARTS_NANTIES:PRTNA_ID_ADRBS PREVENTION:PREVE_ID_ADRBS PREVENTION_SUPPRIMEE:PREVES_ID_ADRBS
        PROCEDURE_COLLECTIVE:PRCLL_ID_ADRBS PROCEDURE_COLLECTIVE_SUPPRIMEE:PRCLLS_ID_ADRBS REPERTORIE:PRTRP_ID_ADRBS REPRESENTANT_PM:RPPM_ID_ADRBS
        SITUATION_MATRIMO:MTRMN_ID_ADRBS situer_autre_x:X_STAUT_ID_ADRBS SURVEILLANCE_DEPOSITAIRE:SVDPT_ID_ADRBS
        TYPE_NOTIFICATION_RCS_XML:TYPNXL_ID_ADRBS_ETAB_ORIGINE
        """;

    /// <summary>L'adresse que les reprises de 2017 creaient a chaque client sans adresse (REC-016) : une seule suffit.</summary>
    private const string Inconnue = "ADRBS_NOM_VOIE = '* Adresse inconnu pour le client*'";

    /// <summary>(Id) : les adresses qu'une fiche vise, chacune une fois. Jointe, pas cherchee dans le filtre : avec un « NOT EXISTS » par colonne (87), SQL Server
    /// reservait une table de travail par colonne. Mesure le 22/12/2026 sur RIG_DEV (61 636 adresses), meme resultat : 551 Mo demandes pour 14 employes, contre
    /// 40. Un serveur SQL charge n'a pas 551 Mo a donner : la requete attendait sans fin, et donnees-dev.ps1 avec elle.</summary>
    private static readonly string Visees = string.Join(" UNION ", QuiViseUneAdresse.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .Select(t => t.Split(':')).SelectMany(t => t[1].Split(',').Select(c => $"SELECT v.{c} AS Id FROM dbo.{t[0]} AS v WHERE v.{c} IS NOT NULL")));

    /// <summary>Chaque fiche V2 qui a une adresse ET son complement a part (TABLE:COLONNE_SOUS_ADRESSE:COLONNE_ADRESSE).</summary>
    private const string ComplementsAPart = """
        BIEN_CONCERNE:BNCNC_ID_SSADR_X:BNCNC_ID_ADRBS CONTRAT_APPUI:COAPP_ID_SSADR_X:COAPP_ID_ADRBS CREANCIER:CREND_ID_SSADR_X:CREND_ID_ADRBS
        CREANCIER_REPERTO:CRRPR_ID_SSADR_X:CRRPR_ID_ADRBS DEBITEUR_END:DBEND_ID_SSADR_X:DBEND_ID_ADRBS DIRIGEANT:DRGNT_ID_SSADR_X:DRGNT_ID_ADRBS
        ELECTEUR:ELCTR_ID_SSADR_X:ELCTR_ID_ADRBS ENTOURAGE:ENTRG_ID_SSADR_X:ENTRG_ID_ADRBS ENTREPRISE:ENTRP_ID_SSADR_X:ENTRP_ID_ADRBS
        ETABLISSEMENT:ETBLS_ID_SSADR_ANC_X:ETBLS_ID_ADRBS_ANC ETABLISSEMENT:ETBLS_ID_SSADR_X:ETBLS_ID_ADRBS
        INFO_CFE:INFCF_ID_SSADR_CORRESPONDANCE_X:INFCF_ID_ADRBS_CORRESPONDANCE INFO_CFE:INFCF_ID_SSADR_SIGNATAIRE_X:INFCF_ID_ADRBS_SIGNATAIRE
        INFO_DESTINATAIRE:INFDS_ID_SSADR_X:INFDS_ID_ADRBS INSCRIPTION:INEDT_ID_SSADR_X:INEDT_ID_ADRBS INSCRIT_PM:INSPM_ID_SSADR_X:INSPM_ID_ADRBS
        INSCRIT_PP:INSPP_ID_SSADR_X:INSPP_ID_ADRBS INSEE_COORDONNEES:INSCO_ID_SSADR_X:INSCO_ID_ADRBS
        LETTRE_RECOMMANDEE:LTREC_ID_SSADR_X:LTREC_ID_ADRBS MENTION_MARGINALE:MNMRG_ID_SSADR_X:MNMRG_ID_ADRBS
        PARTS_NANTIES:PRTNA_ID_SSADR_X:PRTNA_ID_ADRBS
        REPRESENTANT_PM:RPPM_ID_SSADR_X:RPPM_ID_ADRBS
        SITUATION_MATRIMO:MTRMN_ID_SSADR_X:MTRMN_ID_ADRBS SURVEILLANCE_DEPOSITAIRE:SVDPT_ID_SSADR_X:SVDPT_ID_ADRBS
        """;

    /// <summary>(Adr, Suite, Bp, Cdx) : chaque complement que RIG v2 gardait hors de l'adresse avant 2010 (SOUS_ADRESSE_X).</summary>
    private static readonly string Complements =
        "SELECT l.Adr, NULLIF(x.SSADR_SUITE_ADRESSE, '') AS Suite, NULLIF(x.SSADR_BOITE_POSTALE, '') AS Bp, NULLIF(x.SSADR_CEDEX, '') AS Cdx FROM (" +
        string.Join(" UNION ALL ", ComplementsAPart.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Split(':'))
            .Select(t => $"SELECT {t[2]} AS Adr, {t[1]} AS Ss FROM dbo.{t[0]} WHERE {t[1]} IS NOT NULL AND {t[2]} IS NOT NULL")) +
        ") AS l JOIN dbo.SOUS_ADRESSE_X AS x ON x.SSADR_ID_SSADR = l.Ss";

    /// <summary>(Adr, Suite, Bp, Cdx) : le complement a remettre dans chaque adresse, quand il n'y en a qu'un ; plusieurs differents : NULL, rien n'est choisi, et
    /// la colonne qui les porte est un ecart (<see cref="SousAdresse"/>).</summary>
    private static readonly string UnComplement = $"SELECT k.Adr, {string.Join(", ", new[] { "Suite", "Bp", "Cdx" }.Select(c => $"CASE WHEN COUNT(DISTINCT k.{c}) = 1 THEN MIN(k.{c}) END AS {c}"))} FROM ({Complements}) AS k GROUP BY k.Adr";

    private static Conversion Complete(string quoi) => new("completee par SOUS_ADRESSE_X quand l'adresse ne l'a pas", $"COALESCE(NULLIF({{0}}, ''), cpl.{quoi})") { Vides = "{0} = ''" };

    /// <summary>La colonne qui visait un complement a part : reprise dans l'adresse, sauf si l'adresse en a plusieurs differents.</summary>
    internal static ColonneEcartee SousAdresse(string colonne, string adresse) => new(colonne, "son complement est remis dans l'adresse (rcs.Adresse)",
        $"{adresse} IS NULL OR {adresse} NOT IN (SELECT k.Adr FROM ({Complements}) AS k GROUP BY k.Adr HAVING COUNT(DISTINCT k.Suite) > 1 OR COUNT(DISTINCT k.Bp) > 1 OR COUNT(DISTINCT k.Cdx) > 1)");

    /// <summary>Un SIREN de neuf chiffres dont la cle de controle est juste (un chiffre sur deux double, somme multiple de dix).</summary>
    internal static string Valide(string siren) => $"({siren} LIKE '[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]' AND {siren} <> '000000000' AND (" +
        string.Join(" + ", Enumerable.Range(1, 9).Select(i => i % 2 == 1 ? $"TRY_CAST(SUBSTRING({siren}, {i}, 1) AS int)"
                                                                         : $"TRY_CAST(SUBSTRING('0246813579', TRY_CAST(SUBSTRING({siren}, {i}, 1) AS int) + 1, 1) AS int)")) + ") % 10 = 0)";

    private static string NatureDe(string alias) => $"CASE WHEN {alias}ENTRP_CIVILITE = 'PM' THEN N'Morale' ELSE N'Physique' END";

    /// <summary>(Siren, Id) : la fiche ENTREPRISE qui donne sa personne a chaque SIREN valide.</summary>
    internal static readonly string Elues =
        "SELECT s.Siren, MIN(s.Poids) % 1000000000 AS Id FROM (SELECT ENTRP_SIREN AS Siren, CAST(ENTRP_ID_RPRTR AS bigint) + " +
        $"CASE WHEN EXISTS (SELECT 1 FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_RPRTR = ENTRP_ID_RPRTR) THEN 0 ELSE 1000000000 END + {EnPlace.Rang("rcs.Personne", "ENTREPRISE", "ENTRP_ID_RPRTR", 2_000_000_000)} AS Poids " +
        $"FROM dbo.ENTREPRISE WHERE {Valide("ENTRP_SIREN")}) AS s GROUP BY s.Siren";

    private static readonly Reunion MemeSiren = new(
        $"SELECT e.ENTRP_ID_RPRTR AS IdReunie, g.ENTRP_ID_RPRTR AS IdGardee FROM dbo.ENTREPRISE AS e JOIN ({Elues}) AS c ON c.Siren = e.ENTRP_SIREN JOIN dbo.ENTREPRISE AS g ON g.ENTRP_ID_RPRTR = c.Id " +
        $"WHERE e.ENTRP_ID_RPRTR <> g.ENTRP_ID_RPRTR AND {NatureDe("e.")} = {NatureDe("g.")} AND (UPPER(LTRIM(RTRIM(e.ENTRP_DESIGNATION))) = UPPER(LTRIM(RTRIM(g.ENTRP_DESIGNATION))) " +
        "OR e.ENTRP_DATE_NAISSANCE = g.ENTRP_DATE_NAISSANCE)", "le meme SIREN valide, et le meme nom ou la meme date de naissance");

    /// <summary>La fiche ENTREPRISE qui porte la personne de la fiche <paramref name="fiche"/> (elle-meme, ou celle a laquelle elle est reunie) ; a employer avec
    /// <see cref="JointurePersonne"/>.</summary>
    internal static string PersonneDe(string fiche) => $"COALESCE(mpr.IdGardee, {fiche})";

    internal static string JointurePersonne(string fiche) => $"LEFT JOIN ({MemeSiren.SourceV2}) AS mpr ON mpr.IdReunie = {fiche}";

    /// <summary>Une regle ecrite depuis sa seule carte : la source, le compte des lignes et le controle de chaque lien en sont tires.</summary>
    /// <param name="etiquette">La source, quand la table neuve en a plusieurs (sa colonne TableV2) ; null : une seule.</param>
    /// <param name="liens">(colonne neuve, source des lignes visees quand la table visee en a plusieurs).</param>
    internal static TableImport Regle(string cible, string? etiquette, OrigineV2 origine, params (string V3, string? Visee)[] liens)
    {
        string Expression(string v3) => origine.Colonnes.Single(c => c.V3 == v3) is var c && c.Conversion is { } k ? k.Sql(c.V2) : c.V2;
        return new TableImport(cible, $"SELECT {origine.ExpressionCle} AS IdV2, {Colonnes(origine.Colonnes)} FROM {origine.De} WHERE {origine.Ecrites}",
                               $"SELECT COUNT(*) FROM {origine.De} WHERE {origine.Ecrites}")
        {
            TableV2 = etiquette, Origine = origine,
            Liens = [.. liens.Select(l => new LienImport(l.V3, $"SELECT {origine.ExpressionCle}, {Expression(l.V3)} FROM {origine.De} WHERE {origine.Ecrites}") { TableV2Visee = l.Visee })],
        };
    }

    private static string Colonnes(IEnumerable<ColonneReprise> colonnes) => string.Join(", ", colonnes.Select(c => $"{c.Conversion?.Sql(c.V2) ?? c.V2} AS {c.V3}"));

    private static TableImport Personnes
    {
        get
        {
            var origine = new OrigineV2("ENTREPRISE", "ENTRP_ID_RPRTR",
            [
                new("ENTRP_ID_RPRTR", "Id"), new("", "Nature", new Conversion("societe (civilite PM) ou personne physique", NatureDe(""))),
                new("ENTRP_SIREN", "Siren", new Conversion("le SIREN valide, a la fiche qui le porte pour cette personne", "CASE WHEN elu.Id IS NOT NULL THEN {0} END") { Vides = "elu.Id IS NULL" }),
            ]) { Reunions = [MemeSiren], Jointure = $"LEFT JOIN ({Elues}) AS elu ON elu.Id = ENTRP_ID_RPRTR" };
            return new TableImport("rcs.Personne", $"SELECT ENTRP_ID_RPRTR AS IdV2, {Colonnes(origine.Colonnes)} FROM {origine.De} WHERE {origine.Ecrites}",
                                   $"SELECT COUNT(*) FROM dbo.ENTREPRISE WHERE {origine.Ecrites}") { TableV2 = "ENTREPRISE", Origine = origine, Adopte = true };
        }
    }

    private static TableImport Identites
    {
        get
        {
            var origine = new OrigineV2("ENTREPRISE", "ENTRP_ID_RPRTR",
            [
                new("ENTRP_ID_RPRTR", "Id"), new("ENTRP_ID_RPRTR", "IdPersonne"),
                new("", "EstCourante", new Conversion("la fiche qui a donne sa personne ; une fiche reunie en garde un nom passe",
                    "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)")),
                new("ENTRP_ID_ADRBS", "IdAdresse"), new("ENTRP_CIVILITE", "Civilite"), new("ENTRP_PATRONYME", "Patronyme"), new("ENTRP_PRENOM", "Prenom"),
                new("ENTRP_NOM_USAGE", "NomUsage"), new("ENTRP_DATE_NAISSANCE", "DateNaissance"), new("ENTRP_DESIGNATION", "Denomination"),
                new("ENTRP_COMPLEMENT_DESIGN", "ComplementDenomination"), new("ENTRP_SIGLE", "Sigle"), new("ENTRP_FORME_JURIDIQUE_UTI", "FormeJuridique"),
                new("ENTRP_CODE_NAF", "CodeNaf"), new("ENTRP_SIREN", "SirenDeclare"),
            ])
            {
                EstComplement = true,
                Jointure = $"LEFT JOIN ({MemeSiren.SourceV2}) AS reu ON reu.IdReunie = ENTRP_ID_RPRTR",
                ColonnesEcartees =
                [
                    new("ENTRP_ETAT_INFO", "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit", ColonneEcartee.Toutes),
                    new("ENTRP_FICHE_SOMMAIRE", "fiche sommaire des reprises d'anciens logiciels, qu'aucun ecran de la V3 ne lit", ColonneEcartee.Toutes),
                    new("ENTRP_CODE_APE", "code APE des reprises d'anciens logiciels : aucun ecran, etat ni envoi de RIG v2 2026.6.6 ne le lit, CodeNaf porte l'activite", ColonneEcartee.Toutes),
                    SousAdresse("ENTRP_ID_SSADR_X", "ENTRP_ID_ADRBS"),
                ],
            };
            LienImport Lien(string v3, string v2, string? table = null) => new(v3, $"SELECT ENTRP_ID_RPRTR, {v2} FROM dbo.ENTREPRISE") { TableV2Visee = table };
            return new TableImport("rcs.Identite", $"SELECT ENTRP_ID_RPRTR AS IdV2, {Colonnes(origine.Colonnes)} FROM {origine.De}", "SELECT COUNT(*) FROM dbo.ENTREPRISE")
            {
                TableV2 = "ENTREPRISE", Origine = origine,
                Liens = [Lien("IdPersonne", "ENTRP_ID_RPRTR", "ENTREPRISE"), Lien("IdAdresse", "ENTRP_ID_ADRBS", "ADRESSE_BASE"), Lien("Civilite", "ENTRP_CIVILITE"), Lien("FormeJuridique", "ENTRP_FORME_JURIDIQUE_UTI")],
            };
        }
    }

    /// <summary>Les adresses que RIG v2 ecrit en toutes lettres sur la ligne de leur porteur (un fournisseur, un payeur) : une adresse neuve par porteur, sa ligne entiere dans NomVoie.
    /// Le porteur la vise par son propre numero (<see cref="CarteTable.Visees"/> : <paramref name="table"/>).</summary>
    internal static TableImport AdressesEcrites(string table, string cle, string ligne, string suite, string codePostal, string localite, string ecrite)
        => Regle("rcs.Adresse", table, new OrigineV2(table, cle,
            [new(ligne, "NomVoie", Conversion.VideEnNull), new(suite, "SuiteAdresse", Conversion.VideEnNull), new(codePostal, "CodePostal", Conversion.VideEnNull), new(localite, "Localite", Conversion.VideEnNull)])
            { EstComplement = true, Filtre = ecrite });

    /// <summary>
    /// L'adresse que RIG v2 recopie en toutes lettres sur chaque adresse d'un client, a cote de son lien vers ADRESSE_BASE. Quand les deux disent la meme chose, lettre pour lettre, c'est
    /// l'adresse partagee ; sinon le texte du client fait foi, et fait une adresse neuve (modele-cible.md, CLIENT_ADRESSE). « . » dans RIG v2 : pas de voie.
    /// </summary>
    internal static TableImport AdressesDesClients => Regle("rcs.Adresse", "CLIENT_ADRESSE", new OrigineV2("CLIENT_ADRESSE", "CLIAD_ID_CLIAD",
        [
            new("CLIAD_LIGNE_ADRESSE", "NomVoie", new Conversion("« . » : pas de voie", "NULLIF({0}, '.')") { Vides = "{0} = '.'" }), new("CLIAD_SUITE_ADRESSE", "SuiteAdresse"), new("CLIAD_CODE_POSTAL", "CodePostal"),
            new("CLIAD_LOCALITE_POSTALE", "Localite"), new("CLIAD_PAYS", "Pays", new Conversion("le code du pays ; quelques lignes portent son nom", "pay.Code")),
        ])
        {
            EstComplement = true, Reunions = [MemeAdresse],
            Jointure = "OUTER APPLY (SELECT TOP (1) pyc.R_PAYS_VALEUR AS Code FROM dbo.PAYS AS pyc WHERE CLIAD_PAYS IN (pyc.R_PAYS_VALEUR, pyc.R_PAYS_LIBELLE_ECRAN) " +
                "ORDER BY CASE WHEN pyc.R_PAYS_VALEUR = CLIAD_PAYS THEN 0 ELSE 1 END, pyc.R_PAYS_VALEUR) AS pay",
        }, ("Pays", null));

    private static Reunion MemeAdresse
    {
        get
        {
            static string Meme(string client, string partagee) => $"ISNULL({client}, '') COLLATE Latin1_General_BIN2 = ISNULL({partagee}, '') COLLATE Latin1_General_BIN2";
            // La meme mise en forme que la vue fac.AdresseDeClient.
            string ligne = "ISNULL(NULLIF(CONCAT_WS(' ', NULLIF(adr.ADRBS_NUM_VOIE, ''), NULLIF(adr.ADRBS_COMPLEMENT_NO, ''), voi.R_TYPEVOIE_LIBELLE_ECRAN, adr.ADRBS_NOM_VOIE), ''), '.') + ISNULL(' BP ' + COALESCE(NULLIF(adr.ADRBS_BOITE_POSTALE, ''), cpa.Bp), '')",
                ville = "ISNULL(adr.ADRBS_LOCALITE_POSTALE, '') + ISNULL(' CEDEX ' + COALESCE(NULLIF(adr.ADRBS_CEDEX, ''), cpa.Cdx), '')";
            return new Reunion("SELECT cad.CLIAD_ID_CLIAD AS IdReunie, adr.ADRBS_ID_ADRBS AS IdGardee FROM dbo.CLIENT_ADRESSE AS cad JOIN dbo.ADRESSE_BASE AS lie ON lie.ADRBS_ID_ADRBS = cad.CLIAD_ID_ADRBS " +
                $"CROSS JOIN ({AdresseInconnueGardee}) AS inc JOIN dbo.ADRESSE_BASE AS adr ON adr.ADRBS_ID_ADRBS = CASE WHEN lie.{Inconnue} THEN inc.Gardee ELSE lie.ADRBS_ID_ADRBS END " +
                $"LEFT JOIN dbo.TYPE_VOIE AS voi ON voi.R_TYPEVOIE_VALEUR = adr.ADRBS_TYPE_VOIE LEFT JOIN ({UnComplement}) AS cpa ON cpa.Adr = adr.ADRBS_ID_ADRBS " +
                $"WHERE {Meme("cad.CLIAD_LIGNE_ADRESSE", ligne)} AND {Meme("cad.CLIAD_SUITE_ADRESSE", "COALESCE(NULLIF(adr.ADRBS_SUITE_ADRESSE, ''), cpa.Suite)")} " +
                $"AND {Meme("cad.CLIAD_CODE_POSTAL", "adr.ADRBS_CODE_POSTAL")} AND {Meme("cad.CLIAD_LOCALITE_POSTALE", ville)} AND {Meme("cad.CLIAD_PAYS", "adr.ADRBS_PAYS")}",
                "l'adresse partagee qu'elle vise, qui dit la meme chose") { TableV2Gardee = "ADRESSE_BASE" };
        }
    }

    /// <summary>(Gardee) : celle des adresses inconnues que la V3 garde ; NULL si le greffe n'en a pas.</summary>
    private static string AdresseInconnueGardee => "SELECT CAST(MIN(s.Rang) % 1000000000 AS int) AS Gardee FROM (SELECT CAST(ADRBS_ID_ADRBS AS bigint) + " +
        $"{EnPlace.Rang("rcs.Adresse", "ADRESSE_BASE", "ADRBS_ID_ADRBS", 1_000_000_000)} AS Rang FROM dbo.ADRESSE_BASE WHERE {Inconnue}) AS s";

    private static TableImport Adresses
    {
        get
        {
            ColonneReprise[] colonnes =
            [
                new("ADRBS_ID_ADRBS", "Id"), new("ADRBS_NUM_VOIE", "NumeroVoie"), new("ADRBS_COMPLEMENT_NO", "ComplementNumero"), new("ADRBS_TYPE_VOIE", "TypeVoie"),
                new("ADRBS_NOM_VOIE", "NomVoie"), new("ADRBS_CODE_POSTAL", "CodePostal"), new("ADRBS_LOCALITE_POSTALE", "Localite"), new("ADRBS_PAYS", "Pays"),
                new("ADRBS_PRE_ADRESSE", "PreAdresse"), new("ADRBS_SUITE_ADRESSE", "SuiteAdresse", Complete("Suite")),
                new("ADRBS_BOITE_POSTALE", "BoitePostale", Complete("Bp")),
                new("ADRBS_CEDEX", "Cedex", Complete("Cdx")), new("ADRBS_DIVISION_TERRIT", "DivisionTerritoriale"), new("ADRBS_TYPE_SPECIAL", "TypeSpecial"),
                new("ADRBS_VALEUR_SPECIAL", "ValeurSpecial"), new("ADRBS_CODE_INSEE", "CodeInsee"),
                new("", "EstInconnue", new Conversion("l'adresse inconnue des reprises de 2017", $"CAST(CASE WHEN {Inconnue} THEN 1 ELSE 0 END AS bit)")),
            ];
            var origine = new OrigineV2("ADRESSE_BASE", "ADRBS_ID_ADRBS", colonnes)
            {
                Jointure = $"LEFT JOIN ({UnComplement}) AS cpl ON cpl.Adr = ADRBS_ID_ADRBS LEFT JOIN ({Visees}) AS vise ON vise.Id = ADRBS_ID_ADRBS",
                Ecartees = [new("vise.Id IS NULL", "aucune fiche de RIG v2 ne la vise")],
                Reunions =
                [
                    new($"SELECT a.ADRBS_ID_ADRBS, g.Gardee FROM dbo.ADRESSE_BASE AS a CROSS JOIN ({AdresseInconnueGardee}) AS g " +
                        $"WHERE a.{Inconnue} AND a.ADRBS_ID_ADRBS <> g.Gardee", "la meme adresse inconnue, recopiee a chaque reprise de 2017"),
                ],
                ColonnesEcartees =
                [
                    new("ADRBS_ETAT_INFO", "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit", ColonneEcartee.Toutes),
                    new("ADRBS_FORMATE_POUR_MEDIAPOST", "mise en forme d'un ancien routage postal, qu'aucun ecran de la V3 ne lit", ColonneEcartee.Toutes),
                ],
            };
            return new TableImport("rcs.Adresse",
                $"SELECT ADRBS_ID_ADRBS AS IdV2, {Colonnes(colonnes)} FROM {origine.De} WHERE {origine.Ecrites}",
                $"SELECT COUNT(*) FROM {origine.De} WHERE {origine.Ecrites}")
            {
                TableV2 = "ADRESSE_BASE",
                Origine = origine,
                Liens = [new("TypeVoie", $"SELECT ADRBS_ID_ADRBS, ADRBS_TYPE_VOIE FROM {origine.De} WHERE {origine.Ecrites}"), new("Pays", $"SELECT ADRBS_ID_ADRBS, ADRBS_PAYS FROM {origine.De} WHERE {origine.Ecrites}")],
            };
        }
    }
}

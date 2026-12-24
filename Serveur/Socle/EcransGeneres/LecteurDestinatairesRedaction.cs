using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Destinataires » (PROC_DEST_REDA) : les destinataires des editions d'une decision redigee (parties, mandataires, destinataires
/// divers) et l'edition que chacun recoit, avec la date de delivrance des grosses. Mode d'emploi : LecteurEcran.cs ; les gestes :
/// EcrivainDestinatairesRedaction.cs. Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026.
///
/// FORME « Referentiel » (et non « Fiche ») : l'operation de RIG v2 est une GRILLE de destinataires (RedaDestinatairesDataGridView) dont
/// l'edition se change ligne par ligne (MetierDataGridView_CellContentClick, OPE_DEST_REDA.cs:282-308), avec un menu « Ajouter » et
/// « Supprimer » (_CreateContextMenuStrip, :103-109) -- la grille de reglage de la V3 (ajouter, modifier en ligne, supprimer). Les
/// colonnes : le destinataire, son role, sa qualite, son adresse, son edition, et sur le document REDA de la decision la date de
/// delivrance des grosses et les supplements (communs a tous les destinataires de la decision, :223-243).
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_DEST_REDA\ (proc_dest_reda.md, Detail OPE, qui fait foi). RIG v2 ouvre UNE
/// decision (« idDecisonJudiciaire », PROC_DEST_REDA.cs:24-27) depuis l'impression legale (OPE_IMPLEG.cs:238-253) ou la redaction
/// (OPE_DESTINATAIRES) ; il lui faut son document REDA (ETP_DEST_REDA.GetDocumentReda, :60-64 : sans document, l'ecran echoue) --
/// DOCUMENT_DOSSIER de code entite REDA_DECI_JUD. Les destinataires (DestinataireREDA.cs:730-822) et la colonne qui porte leur
/// edition (EditionJugement, :176-215) :
///   - les parties de l'instance dont la qualite commence par D, F ou I (demandeur, defendeur, intervenant :
///     ChargerDestinatairesParDefaut, Outils\DLL\RigReda\Public\DestinataireREDA.cs:735-737) : PARTIE.PRT_EDITION_JUGEMENT ;
///   - leur mandataire postulant et plaidant : PRT_MANDATAIRE_EDITION_JUGEMENT, PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT (sur la PARTIE) ;
///   - les destinataires divers de la decision : DESTINATAIRE_DIVERS.DTDIV_EDITION_JUGEMENT, et leur adresse DTDIV_BLOC_ADRESSE.
/// Le greffe et le document interne ne sont jamais enregistres depuis cet ecran (_EnregistrerDestinataires, :428-429) : ils ne sont
/// pas listes. L'edition : G grosse, C copie, E expedition, L lettre de notification (dans cet ordre), X aucune, D « par defaut »
/// (calculee par RIG v2 d'apres le mode de presentation de la partie et le type de decision, RefreshEditions, :403-517).
///
/// LA LISTE : les destinataires des decisions qui ont un document REDA, la plus recente en tete. REGLE D'ETAT -- la date de
/// delivrance des grosses (DOCUMENT_DOSSIER.DCMDS_DATE_IMPRESSION_MINUTE) est « obligatoire pour continuer » (OPE_DEST_REDA.cs:244-
/// 251 ; sans elle, RIG v2 verrouille les autres operations, :399) :
///   - AFaire « Date de délivrance à saisir » : le document n'a pas cette date ;
///   - EnCours « Délivrance datée » : il l'a. RIG v2 laisse changer l'edition a tout moment : les deux restent modifiables.
/// Id = « P-&lt;partie&gt;-&lt;decision&gt; », « M-... » (mandataire postulant), « L-... » (plaidant), « D-&lt;destinataire divers&gt; ».
///
/// LOT 10 DU PLAN-0b5d53ce (03/12/2026) : l'edition « par defaut » est CALCULEE comme RIG v2 (EditionParDefaut) et dite dans les
/// precisions (« édition par défaut (copie) ») ; les parties des instances FILLES (ChargerDestinatairesParDefaut, :741-746) sont listees
/// avec la decision de l'instance principale (« partie de l'instance jointe <role> ») ; l'adresse des parties et des mandataires (rcs.Adresse
/// de PRT_ID_ADRBS / MNDTR_ID_ADRBS) remplit la colonne « Adresse ».
/// 6E PASSAGE (03/12/2026) : les destinataires « references » de l'instance que les supplements du document nomment (:786-814) sont listes
/// (Id « I-<decision>-<rang> », groupe des destinataires divers, qualite « destinataire de l'instance (<code>) ») jusqu'a leur
/// enregistrement -- la liste que RIG v2 LIT, dite et prouvee dans References : la premiere famille de ChargerDestiInstances seulement
/// (prevention PRV, sinon intervenants de la PC, sinon participants EXP de la derniere mesure). Elle remplace les destinataires
/// institutionnels listes aux passages 1 a 5 d'apres les supplements : RIG v2 .NET ne les charge jamais (ChargerDestiInstitutionnels sans
/// appel) ; ils s'ajoutent par « Ajouter », comme dans RIG v2 (son code INST_<type>, FormAjouterDestinataire).
/// Sans objet (RIG v2 ne le fait pas ici) : le greffe et le document interne, jamais enregistres depuis cet ecran (:428-429).
/// </summary>
internal sealed class LecteurDestinatairesRedaction : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_DEST_REDA";

    /// <summary>Les groupes du descripteur (ModifierEnvois.cs), au mot pres.</summary>
    internal const string Parties = "Parties", Mandataires = "Mandataires", Divers = "Destinataires divers";

    /// <summary>Les colonnes de la grille (et les champs de meme libelle de la fiche), au mot pres, dans l'ordre du descripteur.</summary>
    internal const string ColDestinataire = "Destinataire", ColRole = "Numéro de rôle", ColQualite = "Qualité", ColAdresse = "Adresse",
                          ColEdition = "Édition", ColDate = "Date de délivrance des grosses", ColGrosses = "Grosses supplémentaires",
                          ColCopies = "Copies supplémentaires", ColExpeditions = "Expéditions supplémentaires";

    /// <summary>Les sections de la fiche (le descripteur), au mot pres.</summary>
    internal const string SectionDestinataire = "Destinataire", SectionEdition = "Édition du jugement", SectionDate = "Date de délivrance des grosses",
                          SectionSupplements = "Suppléments", ChampType = "Type de décision", CritereRole = "Numéro de rôle";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereRole];

    // Les decisions REDA (le filtre se pose a la place de /*filtre*/, dans chacune des quatre branches). Pas de WITH : la porte de lecture
    // V2 n'admet qu'une requete qui commence par SELECT (LectureV2.ExigerLecture).
    internal const string Decisions = """
        (SELECT d.DCJDC_ID_DCJDC, d.DCJDC_ID_INSTN, d.DCJDC_TYPE_DECISION, i.INSTN_NUM_ROLE, ISNULL(td.R_TYPEDECISI_LIBELLE_ECRAN, ISNULL(d.DCJDC_TYPE_DECISION, '')) AS TypeDecision,
                doc.DCMDS_ID_DCMDS, doc.DCMDS_DATE_IMPRESSION_MINUTE, doc.DCMDS_SUPPLEMENT_GROSSE, doc.DCMDS_SUPPLEMENT_COPIE, doc.DCMDS_SUPPLEMENT_EXPEDI
         FROM v2.DECISION_JUDICIAIRE AS d
         JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
         LEFT JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
         CROSS APPLY (SELECT TOP (1) x.DCMDS_ID_DCMDS, x.DCMDS_DATE_IMPRESSION_MINUTE, x.DCMDS_SUPPLEMENT_GROSSE, x.DCMDS_SUPPLEMENT_COPIE, x.DCMDS_SUPPLEMENT_EXPEDI
                      FROM v2.DOCUMENT_DOSSIER AS x WHERE x.DCMDS_VALEUR_ID_METIER = d.DCJDC_ID_DCJDC AND x.DCMDS_CODE_ENTITE = 'REDA_DECI_JUD'
                      ORDER BY x.DCMDS_ID_DCMDS DESC) AS doc
         WHERE 1 = 1 /*filtre*/)
        """;

    // Les parties retenues par RIG v2 (ChargerDestinatairesParDefaut, :735-737), et leurs mandataires.
    private const string PartiesRetenues = "(p.PRT_QUALIF_PARTIE LIKE 'D%' OR p.PRT_QUALIF_PARTIE LIKE 'F%' OR p.PRT_QUALIF_PARTIE LIKE 'I%')";

    // L'instance de la decision et ses instances FILLES (ListeInstancesFilles, :741-746 : leurs parties avec la premiere decision de la
    // fille) : le role joint (NULL pour l'instance meme) et le type de cette decision, qui donne les supplements de l'edition par defaut.
    private const string Instances = """
        CROSS APPLY (SELECT x.INSTN_ID_INSTN AS IdInst, CASE WHEN x.INSTN_ID_INSTN = dj.DCJDC_ID_INSTN THEN NULL ELSE x.INSTN_NUM_ROLE END AS RoleJoint,
                            CASE WHEN x.INSTN_ID_INSTN = dj.DCJDC_ID_INSTN THEN dj.DCJDC_TYPE_DECISION
                                 ELSE (SELECT TOP (1) d2.DCJDC_TYPE_DECISION FROM v2.DECISION_JUDICIAIRE AS d2 WHERE d2.DCJDC_ID_INSTN = x.INSTN_ID_INSTN
                                       ORDER BY d2.DCJDC_NUM_ORDRE, d2.DCJDC_ID_DCJDC) END AS TypeLie
                     FROM v2.INSTANCE AS x WHERE x.INSTN_ID_INSTN = dj.DCJDC_ID_INSTN OR x.INSTN_ID_INSTN_INSTANCE_PRINCIPA = dj.DCJDC_ID_INSTN) AS ins
        """;

    // L'adresse d'une fiche d'adresse (rcs.Adresse, l'identifiant V2 ADRBS) : la ligne de LecteurDossierRcs.Adresse.
    private static string AdresseDe(string colonne) => $"(SELECT TOP (1) {LecteurDossierRcs.Adresse} FROM rcs.Adresse AS a WHERE a.Id = {colonne})";

    // Ce que l'edition « par defaut » lit (RefreshEditions, DestinataireREDA.cs:403-517) : la qualite de la partie, si elle a un postulant,
    // les documents de son mode de presentation et les supplements du type de la decision liee.
    private const string ParDefaut = """
        p.PRT_QUALIF_PARTIE AS Qualif, CONVERT(bit, CASE WHEN p.PRT_ID_MNDTR_POS IS NULL THEN 0 ELSE 1 END) AS Postulant,
        mp.R_MODEPRESEN_DOC_DEMANDEUR AS DocD, mp.R_MODEPRESEN_DOC_MAND_DEMANDEUR AS DocMD, mp.R_MODEPRESEN_DOC_DEFENDEUR AS DocF,
        mp.R_MODEPRESEN_DOC_MAND_DEFENDEUR AS DocMF, tl.R_TYPEDECISI_SUPPLEMENT_GROSSE AS SuppG, tl.R_TYPEDECISI_SUPPLEMENT_COPIE AS SuppC,
        tl.R_TYPEDECISI_SUPPLEMENT_EXPEDI AS SuppE, ins.RoleJoint
        """;
    private const string JointuresParDefaut = """
        LEFT JOIN v2.MODE_PRESENTATION AS mp ON mp.R_MODEPRESEN_VALEUR = p.PRT_MODE_PRESENTATION
        LEFT JOIN v2.TYPE_DECISION AS tl ON tl.R_TYPEDECISI_VALEUR = ins.TypeLie
        """;
    private const string SansParDefaut = """
        NULL AS Qualif, CONVERT(bit, 0) AS Postulant, NULL AS DocD, NULL AS DocMD, NULL AS DocF, NULL AS DocMF, NULL AS SuppG, NULL AS SuppC,
        NULL AS SuppE, NULL AS RoleJoint
        """;

    // Le supplement <colonne> (« 1;JCT ») nomme-t-il le code <code> ? RIG v2 cherche « ;code; » dans les supplements entoures de « ; »
    // (DestinataireREDA.cs:793-806). Le separateur « ; » s'ecrit CHAR(59) : la porte de lecture V2 refuse tout « ; » (LectureV2.ExigerLecture).
    private static string Nomme(string colonne, string code)
        => $"CHARINDEX(CHAR(59) + {code} + CHAR(59), CHAR(59) + {colonne} + CHAR(59)) > 0";

    // Les destinataires : une ligne par partie, par mandataire (postulant, plaidant) et par destinataire divers des decisions REDA ; et
    // les destinataires « references » de l'instance que les supplements du document nomment (/*references*/, References) -- pas encore
    // enregistres en destinataire divers.
    private static readonly string Destinataires = $$"""
        SELECT TOP (@plafond) dest.*, COUNT(*) OVER () AS Total FROM (
            SELECT dj.*, 0 AS Rang, 'P' AS Sorte, p.PRT_ID_PRT AS IdDestinataire, ISNULL(NULLIF(p.PRT_DESIGNATION, ''), p.PRT_NOM) AS Nom,
                   p.PRT_EDITION_JUGEMENT AS Edition, CONVERT(varchar(max), {{AdresseDe("p.PRT_ID_ADRBS")}}) AS Adresse, CONVERT(varchar(20), NULL) AS CodeInst,
                   {{ParDefaut}}
            FROM {{Decisions}} AS dj {{Instances}} JOIN v2.PARTIE AS p ON p.PRT_ID_INSTN = ins.IdInst AND {{PartiesRetenues}} {{JointuresParDefaut}}
            UNION ALL
            SELECT dj.*, 1, 'M', p.PRT_ID_PRT, m.MNDTR_NOM, p.PRT_MANDATAIRE_EDITION_JUGEMENT, {{AdresseDe("m.MNDTR_ID_ADRBS")}}, NULL, {{ParDefaut}}
            FROM {{Decisions}} AS dj {{Instances}} JOIN v2.PARTIE AS p ON p.PRT_ID_INSTN = ins.IdInst AND {{PartiesRetenues}}
            JOIN v2.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS {{JointuresParDefaut}}
            UNION ALL
            SELECT dj.*, 1, 'L', p.PRT_ID_PRT, m.MNDTR_NOM, p.PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT, {{AdresseDe("m.MNDTR_ID_ADRBS")}}, NULL, {{ParDefaut}}
            FROM {{Decisions}} AS dj {{Instances}} JOIN v2.PARTIE AS p ON p.PRT_ID_INSTN = ins.IdInst AND {{PartiesRetenues}}
            JOIN v2.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_PLAI {{JointuresParDefaut}}
            UNION ALL
            SELECT dj.*, 2, 'D', dv.DTDIV_ID_DTDIV, dv.DTDIV_DESIGNATION, dv.DTDIV_EDITION_JUGEMENT, dv.DTDIV_BLOC_ADRESSE, dv.DTDIV_TYPE, {{SansParDefaut}}
            FROM {{Decisions}} AS dj JOIN v2.DESTINATAIRE_DIVERS AS dv ON dv.DTDIV_ID_DCJDC = dj.DCJDC_ID_DCJDC
            /*references*/
        ) AS dest /*id*/
        ORDER BY dest.DCJDC_ID_DCJDC DESC, dest.Rang, dest.Sorte, dest.IdDestinataire, dest.CodeInst
        """;

    /// <summary>Les tables que lit la famille des references (une base de banc n'en porte qu'une partie, une base de greffe toutes).</summary>
    private static readonly string[] TablesReferences =
        ["v2.INSTANCE", "v2.PREVENTION", "v2.PROCEDURE_COLLECTIVE", "v2.INTERVENANT_PC", "ref.Civilite", "v2.MESURE", "v2.PARTICIPANT"];

    /// <summary>
    /// Les destinataires « references » de l'instance que les supplements du document nomment, comme RIG v2 les ajoute a la grille
    /// (DestinataireREDA.ChargerDestinatairesParDefaut, Outils\DLL\RigReda\Public\DestinataireREDA.cs:786-814) : chaque reference dont le code
    /// est un element de DCMDS_SUPPLEMENT_GROSSE / _COPIE / _EXPEDI (« ;code; »), d'edition G, C, E selon le supplement, et L ; une seule par
    /// designation, et aucune dont un destinataire divers de la decision porte deja la designation (DestinataireREDA.key, :236-251 : la
    /// designation d'un destinataire divers).
    /// La liste des references est celle que RIG v2 LIT, pas celle qu'il ecrit : DestinatairePlusList.ChargerDestiInstances
    /// (Outils\DLL\RigReda\Internal\DestinatairePlus.cs:75-201) empile un SELECT par famille et passe ce texte (lstSQL, :197) -- pas l'UNION
    /// qu'il calcule (ReqGlob, :195, inutilisee) -- a SqlRigConnection.select (Outils\DLL\RigTools\SQL\SqlRigConnection.cs:696-725 :
    /// ExecuteReader), dont le lecteur n'avance jamais au resultat suivant (SqlRigDataReader.Read, SqlRigDataReader.cs:576-578, aucun
    /// NextResult). Seule la PREMIERE famille est donc lue : la prevention liee « PRV » (:79-87) ; sinon, PC liee, ses intervenants
    /// (INTERVENANT_PC, code INTRP_FONCTION_PC, « EXP » devenu « EXPPC », :90-99) ; sinon, sans PC ni prevention, les participants « EXP » de
    /// la mesure la plus recente des decisions de l'instance (Instance.ListeMesures, Instance.cs:2505-2509 ; :175-185). Les juges, mandataires,
    /// entourage, dirigeants et etablissements de la PC (:110-170) et le juge de l'expertise (:186-194) ne sont jamais lus.
    /// Et les destinataires institutionnels n'y entrent pas : DestinatairePlusList.ChargerDestiInstitutionnels (:55-73) n'a aucun appel dans
    /// RIG v2 .NET (seul le client VB6 l'appelait, clsImpressionREDA.cls:244).
    /// Libelle : dbo.UniqueSpace(dbo.FirstUpper(civilite developpee) + nom + complement) (la civilite par jointure INTERNE, comme RIG v2 :
    /// sans civilite connue, pas de ligne) ; adresse : rcs.Adresse (dbo.ReturnAdresseCompleteMinOuMaj).
    /// </summary>
    internal static string References(HashSet<string> c)
    {
        bool A(string table, params string[] colonnes) => colonnes.All(x => c.Contains($"{table}.{x}"));
        string Ou(string table, string alias, string colonne) => c.Contains($"{table}.{colonne}") ? $"{alias}.{colonne}" : "CAST(NULL AS varchar(1))";
        string Adresse(string table, string alias, string colonne) => c.Contains($"{table}.{colonne}") ? AdresseDe($"{alias}.{colonne}") : "CAST(NULL AS varchar(1))";
        // dbo.UniqueSpace : les espaces repetes reduits a un, aux bords retires.
        static string Espaces(string e) => $"LTRIM(RTRIM(REPLACE(REPLACE(REPLACE({e}, ' ', ' ' + CHAR(1)), CHAR(1) + ' ', ''), CHAR(1), '')))";
        // dbo.FirstUpper(LibelleDeveloppe) + ' ' (premiere lettre en majuscule, le reste en minuscules, comme OrganesPc).
        var civilite = A("ref.Civilite", "LibelleDeveloppe")
            ? "ISNULL(UPPER(LEFT(cv.LibelleDeveloppe, 1)) + LOWER(SUBSTRING(cv.LibelleDeveloppe, 2, 4000)) + ' ', '')" : "''";
        var prevention = A("v2.INSTANCE", "INSTN_ID_PREVE") && A("v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NOM_AFFAIRE");
        var pc = A("v2.INSTANCE", "INSTN_ID_PRCLL") && A("v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL");
        var aPrevention = prevention ? "EXISTS (SELECT 1 FROM v2.PREVENTION AS p0 WHERE p0.PREVE_ID_PREVE = ri.INSTN_ID_PREVE)" : "1 = 0";
        var aPc = pc ? "EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS c0 WHERE c0.PRCLL_ID_PRCLL = ri.INSTN_ID_PRCLL)" : "1 = 0";
        var familles = new List<string>();
        if (prevention)
            familles.Add($"""
                SELECT 'PRV', {Espaces("pv.PREVE_NOM_AFFAIRE")}, {Adresse("v2.PREVENTION", "pv", "PREVE_ID_ADRBS")}
                FROM v2.PREVENTION AS pv WHERE pv.PREVE_ID_PREVE = ri.INSTN_ID_PREVE
                """);
        if (pc && A("v2.INTERVENANT_PC", "INTRP_ID_PRCLL", "INTRP_FONCTION_PC", "INTRP_CIVILITE", "INTRP_NOM") && A("ref.Civilite", "Code"))
            familles.Add($"""
                SELECT CASE WHEN ip.INTRP_FONCTION_PC = 'EXP' THEN 'EXPPC' ELSE ip.INTRP_FONCTION_PC END,
                       {Espaces($"{civilite} + ip.INTRP_NOM + ' ' + ISNULL({Ou("v2.INTERVENANT_PC", "ip", "INTRP_COMPLEMENT_NOM")}, '')")},
                       {Adresse("v2.INTERVENANT_PC", "ip", "INTRP_ID_ADRBS")}
                FROM v2.INTERVENANT_PC AS ip JOIN ref.Civilite AS cv ON cv.Code = ip.INTRP_CIVILITE
                WHERE ip.INTRP_ID_PRCLL = ri.INSTN_ID_PRCLL AND NOT {aPrevention} AND {aPc}
                """);
        if (A("v2.PARTICIPANT", "PRTCP_ID_MSINS", "PRTCP_NOM", "PRTCP_COMPLEMENT_NOM", "PRTCP_CIVILITE") && A("v2.MESURE", "MSINS_ID_MSINS", "MSINS_ID_DCJDC", "MSINS_NUM_MESURE")
            && A("ref.Civilite", "Code"))
            // « PRTCP_NOM + ' ' + PRTCP_COMPLEMENT_NOM » sans ISNULL, comme RIG v2 (:177) : un complement vide rend le libelle vide.
            familles.Add($"""
                SELECT 'EXP', {Espaces($"{civilite} + pa.PRTCP_NOM + ' ' + pa.PRTCP_COMPLEMENT_NOM")}, {Adresse("v2.PARTICIPANT", "pa", "PRTCP_ID_ADRBS")}
                FROM v2.PARTICIPANT AS pa JOIN ref.Civilite AS cv ON cv.Code = pa.PRTCP_CIVILITE
                WHERE pa.PRTCP_ID_MSINS = (SELECT TOP (1) m.MSINS_ID_MSINS FROM v2.MESURE AS m JOIN v2.DECISION_JUDICIAIRE AS d3 ON d3.DCJDC_ID_DCJDC = m.MSINS_ID_DCJDC
                                           WHERE d3.DCJDC_ID_INSTN = ri.INSTN_ID_INSTN ORDER BY m.MSINS_NUM_MESURE DESC)
                  AND NOT {aPrevention} AND NOT {aPc}
                """);
        if (familles.Count == 0) return "";
        // K : le rang de la reference parmi celles de la decision, avant l'ecart des references deja enregistrees -- un rang stable d'un geste
        // a l'autre (par lot, une ligne enregistree ne decale pas les suivantes).
        return $$"""
            UNION ALL
            SELECT dj.*, 3, 'I', ref.K, ref.Libelle,
                   CASE WHEN {{Nomme("dj.DCMDS_SUPPLEMENT_GROSSE", "ref.Code")}} THEN 'G' ELSE '' END
                   + CASE WHEN {{Nomme("dj.DCMDS_SUPPLEMENT_COPIE", "ref.Code")}} THEN 'C' ELSE '' END
                   + CASE WHEN {{Nomme("dj.DCMDS_SUPPLEMENT_EXPEDI", "ref.Code")}} THEN 'E' ELSE '' END + 'L',
                   ref.Adresse, ref.Code, {{SansParDefaut}}
            FROM {{Decisions}} AS dj JOIN v2.INSTANCE AS ri ON ri.INSTN_ID_INSTN = dj.DCJDC_ID_INSTN
            CROSS APPLY (SELECT ROW_NUMBER() OVER (ORDER BY u.Code, u.Libelle) AS K, u.Code, u.Libelle, u.Adresse
                         FROM (SELECT x.Code, ISNULL(x.Libelle, '') AS Libelle, CONVERT(varchar(max), x.Adresse) AS Adresse,
                                      ROW_NUMBER() OVER (PARTITION BY ISNULL(x.Libelle, '') ORDER BY x.Code) AS Rg
                               FROM ({{string.Join("\nUNION ALL\n", familles)}}) AS x(Code, Libelle, Adresse)) AS u
                         WHERE u.Rg = 1 AND ISNULL(u.Code, '') <> '') AS ref
            WHERE ({{Nomme("dj.DCMDS_SUPPLEMENT_GROSSE", "ref.Code")}} OR {{Nomme("dj.DCMDS_SUPPLEMENT_COPIE", "ref.Code")}} OR {{Nomme("dj.DCMDS_SUPPLEMENT_EXPEDI", "ref.Code")}})
              AND NOT EXISTS (SELECT 1 FROM v2.DESTINATAIRE_DIVERS AS dv WHERE dv.DTDIV_ID_DCJDC = dj.DCJDC_ID_DCJDC AND dv.DTDIV_DESIGNATION = ref.Libelle)

            """;
    }

    /// <summary>Le SELECT des destinataires, references comprises selon les tables de la base (<paramref name="lire"/> : la porte du lecteur ou du geste).</summary>
    private static async Task<string> DestinatairesAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tables = string.Join(", ", TablesReferences.Select((_, i) => $"OBJECT_ID(@t{i})"));
        await using (var r = await lire($"SELECT OBJECT_SCHEMA_NAME(c.object_id) + '.' + OBJECT_NAME(c.object_id) + '.' + c.name FROM sys.columns AS c WHERE c.object_id IN ({tables})",
                                        [.. TablesReferences.Select((t, i) => new SqlParameter($"@t{i}", t))]))
            while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return Destinataires.Replace("/*references*/", References(colonnes), StringComparison.Ordinal);
    }

    /// <summary>Un destinataire, avec le document REDA de sa decision.</summary>
    internal sealed record Destinataire(string Id, char Sorte, int IdDestinataire, int IdDecision, string Role, string TypeDecision, string Nom,
                                        string Edition, string Adresse, int IdDocument, DateTime? Delivrance, string SupplementGrosse,
                                        string SupplementCopie, string SupplementExpedition)
    {
        /// <summary>Le role de l'instance FILLE de la partie (ListeInstancesFilles) ; null pour une partie de l'instance meme.</summary>
        public string? RoleJoint { get; init; }

        /// <summary>Le code de la reference d'une ligne « I » (PRV, EXPPC, une fonction d'intervenant de la PC, EXP) : son DTDIV_TYPE a l'enregistrement.</summary>
        public string CodeInstitutionnel { get; init; } = "";

        /// <summary>L'edition que RIG v2 calcule pour « D » (RefreshEditions) ; l'edition saisie sinon.</summary>
        public string EditionCalculee { get; init; } = "";

        /// <summary>La qualite du destinataire, en mots (la colonne « Qualité »).</summary>
        public string Qualite => (Sorte switch
        {
            'M' => "mandataire postulant", 'L' => "mandataire plaidant", 'D' => "destinataire divers", 'I' => $"destinataire de l'instance ({CodeInstitutionnel})", _ => "partie",
        }) + (RoleJoint is { Length: > 0 } r ? $" de l'instance jointe {r}" : "");
    }

    /// <summary>
    /// L'edition « par defaut » (« D ») de RIG v2 (DestinataireREDA.RefreshEditions, :403-450, et UpdateEditionJugementAccordingTypeDestinataire,
    /// :463-517) : le document du mode de presentation de la partie selon le destinataire (demandeur, defendeur, et leurs postulants ; rien pour
    /// un intervenant ou un plaidant), puis chaque supplement du type de decision (grosse G, copie C, expedition E) qui nomme son code (D, F, I,
    /// POD, POF, POI, PLD, PLF, PLI) ou AVD / AVF / AVI (la partie sans postulant, ou son postulant). Rend les lettres G, C, E, L dans cet ordre.
    /// </summary>
    internal static string EditionParDefaut(char sorte, string qualif, bool postulant, string? docD, string? docMD, string? docF, string? docMF,
                                            string? suppG, string? suppC, string? suppE)
    {
        var q = qualif.Length > 0 ? qualif[0] : ' ';
        var volontaire = qualif == "IV";
        var code = (sorte, q) switch
        {
            ('P', 'D') => "D", ('P', 'F') => "F", ('P', 'I') when !volontaire => "I",
            ('M', 'D') => "POD", ('M', 'F') => "POF", ('M', 'I') when !volontaire => "POI",
            ('L', 'D') => "PLD", ('L', 'F') => "PLF", ('L', 'I') when !volontaire => "PLI", _ => "",
        };
        var edition = code switch { "D" => docD, "POD" => docMD, "F" => docF, "POF" => docMF, _ => "D" } ?? "";
        var av = "";
        string Supplement(string e, string? param, char lettre)
        {
            if (e.Contains(lettre) || string.IsNullOrWhiteSpace(param)) return e;
            var desti = param.Trim().Split(';');
            foreach (var (cle, partie, mandataire) in new[] { ("AVD", "D", "POD"), ("AVF", "F", "POF"), ("AVI", "I", "POI") })
                if (desti.Contains(cle) && ((code == partie && !postulant) || code == mandataire)) av += lettre;
            return desti.Contains(code) && code.Length > 0 ? e + lettre : e;
        }
        edition = Supplement(Supplement(Supplement(edition, suppG, 'G'), suppC, 'C'), suppE, 'E');
        foreach (var c in av) if (!edition.Contains(c)) edition += c;
        return string.Concat("GCEL".Where(edition.Contains));
    }

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => await ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var filtres = new List<string>();
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(i.INSTN_NUM_ROLE LIKE @texte OR i.INSTN_NOM_COURANT LIKE @texte)");
            parametres.Add(new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte)));
        }
        if (recherche.Critere(CritereRole) is { } role)
        {
            filtres.Add("i.INSTN_NUM_ROLE LIKE @role");
            parametres.Add(new SqlParameter("@role", FormeLigne.Contient(role.Replace(" ", "", StringComparison.Ordinal))));
        }
        Func<string, SqlParameter[], Task<SqlDataReader>> lire = (s, p) => LectureV2.LireAsync(baseGreffe, s, ct, p);
        var sql = (await DestinatairesAsync(lire, ct)).Replace("/*filtre*/", string.Concat(filtres.Select(f => " AND " + f)), StringComparison.Ordinal)
                                                     .Replace("/*id*/", "", StringComparison.Ordinal);
        var (lignes, total) = await LireDestinatairesAsync(lire, sql, parametres, ct);
        return new LignesLues([.. lignes.Select(Ligne)], total);
    }

    private static LigneLue Ligne(Destinataire d)
    {
        var edition = d.Edition == "D" ? $"{LibelleEdition("D")} ({LibelleEdition(d.EditionCalculee)})" : LibelleEdition(d.Edition);
        var precisions = FormeLigne.Joindre($"Rôle {d.Role}", d.TypeDecision, d.Qualite, edition,
            d.Delivrance is { } dt ? $"grosses délivrées le {FormeLigne.Date(dt)}" : "date de délivrance à saisir");
        var groupe = d.Sorte switch { 'P' => Parties, 'D' or 'I' => Divers, _ => Mandataires };
        return new LigneLue(d.Nom.Length > 0 ? d.Nom : d.Role, precisions, groupe, d.Delivrance is null ? "AFaire" : "EnCours", [])
        {
            Id = d.Id,
            // Les cellules de la grille, dans l'ordre des colonnes du descripteur ; une date au format de saisie (aaaa-mm-jj).
            Valeurs = [d.Nom, d.Role, d.Qualite, d.Adresse, d.Edition, FormeLigne.DateFiche(d.Delivrance), d.SupplementGrosse, d.SupplementCopie,
                       d.SupplementExpedition],
        };
    }

    /// <summary>L'edition en mots (la grammaire G, C, E, L de RedaDestinatairesDataGridView, :295-303).</summary>
    internal static string LibelleEdition(string code) => code switch
    {
        "" or "X" => "aucune édition",
        "D" => "édition par défaut",
        _ => string.Join(" + ", code.Select(c => c switch { 'G' => "grosse", 'C' => "copie", 'E' => "expédition", 'L' => "lettre de notification", _ => c.ToString() })),
    };

    /// <summary>Les destinataires de la decision <paramref name="idDecision"/>, dans l'ordre de RIG v2 : ce que l'impression legale imprime (EditionsLegalesV2).</summary>
    internal static async Task<List<Destinataire>> DeLaDecisionAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, int idDecision, CancellationToken ct)
    {
        var sql = (await DestinatairesAsync(lire, ct)).Replace("/*filtre*/", " AND d.DCJDC_ID_DCJDC = @dj", StringComparison.Ordinal).Replace("/*id*/", "", StringComparison.Ordinal);
        return (await LireDestinatairesAsync(lire, sql, [new("@plafond", 1000), new("@dj", idDecision)], ct)).Item1;
    }

    /// <summary>Le destinataire <paramref name="id"/> ; null s'il n'existe pas. <paramref name="lire"/> : le SELECT du lecteur ou du geste.</summary>
    internal static async Task<Destinataire?> DestinataireAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, string id, CancellationToken ct)
    {
        var morceaux = id.Split('-', 3);
        if (morceaux.Length == 3 && morceaux[0] == "I" && int.TryParse(morceaux[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var decisionI)
            && int.TryParse(morceaux[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rang))
        {
            // « I-<decision>-<rang> » : la reference de l'instance que les supplements de la decision nomment (References).
            var sqlI = (await DestinatairesAsync(lire, ct)).Replace("/*filtre*/", " AND d.DCJDC_ID_DCJDC = @dj", StringComparison.Ordinal)
                                                         .Replace("/*id*/", "WHERE dest.Sorte = 'I' AND dest.IdDestinataire = @rang", StringComparison.Ordinal);
            var (lignesI, _) = await LireDestinatairesAsync(lire, sqlI, [new("@plafond", 1), new("@dj", decisionI), new("@rang", rang)], ct);
            return lignesI.FirstOrDefault();
        }
        if (morceaux.Length < 2 || morceaux[0] is not ("P" or "M" or "L" or "D") || !int.TryParse(morceaux[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            return null;
        int? dj = morceaux.Length > 2 && int.TryParse(morceaux[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) ? d : null;
        var filtre = morceaux[0] == "D" ? "" : dj is null ? null : " AND d.DCJDC_ID_DCJDC = @dj";
        if (filtre is null) return null;
        var parametres = new List<SqlParameter> { new("@plafond", 1), new("@sorte", morceaux[0]), new("@dest", n) };
        if (dj is { } x) parametres.Add(new SqlParameter("@dj", x));
        var sql = (await DestinatairesAsync(lire, ct)).Replace("/*filtre*/", filtre, StringComparison.Ordinal)
                                                     .Replace("/*id*/", "WHERE dest.Sorte = @sorte AND dest.IdDestinataire = @dest", StringComparison.Ordinal);
        var (lignes, _) = await LireDestinatairesAsync(lire, sql, parametres, ct);
        return lignes.FirstOrDefault();
    }

    private static async Task<(List<Destinataire>, int)> LireDestinatairesAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, string sql,
        List<SqlParameter> parametres, CancellationToken ct)
    {
        var lignes = new List<Destinataire>();
        var total = 0;
        await using var r = await lire(sql, [.. parametres]);
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
            var sorte = FormeLigne.Texte(r, "Sorte")[0];
            var idDest = Convert.ToInt32(r["IdDestinataire"], CultureInfo.InvariantCulture);
            var idDj = Convert.ToInt32(r["DCJDC_ID_DCJDC"], CultureInfo.InvariantCulture);
            var code = FormeLigne.Texte(r, "CodeInst");
            var edition = FormeLigne.Texte(r, "Edition");
            string? Texte(string colonne) => r[colonne] is DBNull ? null : FormeLigne.Texte(r, colonne);
            lignes.Add(new Destinataire(sorte switch { 'D' => $"D-{idDest}", 'I' => $"I-{idDj}-{idDest}", _ => $"{sorte}-{idDest}-{idDj}" }, sorte, idDest, idDj,
                FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "TypeDecision"), FormeLigne.Texte(r, "Nom"), edition, FormeLigne.Texte(r, "Adresse"),
                Convert.ToInt32(r["DCMDS_ID_DCMDS"], CultureInfo.InvariantCulture), FormeLigne.DateDe(r, "DCMDS_DATE_IMPRESSION_MINUTE"),
                FormeLigne.Texte(r, "DCMDS_SUPPLEMENT_GROSSE"), FormeLigne.Texte(r, "DCMDS_SUPPLEMENT_COPIE"), FormeLigne.Texte(r, "DCMDS_SUPPLEMENT_EXPEDI"))
            {
                RoleJoint = Texte("RoleJoint"), CodeInstitutionnel = code,
                EditionCalculee = edition == "D" && sorte is 'P' or 'M' or 'L'
                    ? EditionParDefaut(sorte, FormeLigne.Texte(r, "Qualif"), r["Postulant"] is true, Texte("DocD"), Texte("DocMD"), Texte("DocF"), Texte("DocMF"),
                                       Texte("SuppG"), Texte("SuppC"), Texte("SuppE"))
                    : edition,
            });
        }
        return (lignes, total);
    }

    /// <summary>Les decisions redigees (un document REDA) de l'instance du role <paramref name="role"/> : l'identifiant de chacune et de
    /// son document, la plus recente en tete -- la decision a qui « Ajouter » rattache un destinataire divers.</summary>
    internal static async Task<List<(int Decision, int Document)>> DecisionsDuRoleAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, string role,
                                                                                       CancellationToken ct)
    {
        var decisions = new List<(int, int)>();
        await using var r = await lire($"SELECT dj.DCJDC_ID_DCJDC, dj.DCMDS_ID_DCMDS FROM {Decisions.Replace("/*filtre*/", " AND i.INSTN_NUM_ROLE = @role", StringComparison.Ordinal)} AS dj ORDER BY dj.DCJDC_ID_DCJDC DESC",
                                       [new SqlParameter("@role", role)]);
        while (await r.ReadAsync(ct))
            decisions.Add((Convert.ToInt32(r["DCJDC_ID_DCJDC"], CultureInfo.InvariantCulture), Convert.ToInt32(r["DCMDS_ID_DCMDS"], CultureInfo.InvariantCulture)));
        return decisions;
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (await DestinataireAsync((s, p) => LectureV2.LireAsync(baseGreffe, s, ct, p), id, ct) is not { } d) return null;
        // Les champs portent le libelle des colonnes de la grille : seuls ceux que l'ecrivain enregistre se saisissent (Modifier).
        return new FicheEcran(Procedure, id, d.Nom.Length > 0 ? d.Nom : d.Role,
        [
            new SectionFiche(SectionDestinataire,
                [new(ColDestinataire, d.Nom), new(ColRole, d.Role), new(ColQualite, d.Qualite), new(ChampType, d.TypeDecision), new(ColAdresse, d.Adresse)]),
            new SectionFiche(SectionEdition, [new(ColEdition, d.Edition) { Modifiable = true }]),
            new SectionFiche(SectionDate, [new(ColDate, FormeLigne.DateFiche(d.Delivrance)) { Modifiable = true }]),
            new SectionFiche(SectionSupplements,
            [
                new(ColGrosses, d.SupplementGrosse) { Modifiable = true },
                new(ColCopies, d.SupplementCopie) { Modifiable = true },
                new(ColExpeditions, d.SupplementExpedition) { Modifiable = true },
            ]),
        ]);
    }
}

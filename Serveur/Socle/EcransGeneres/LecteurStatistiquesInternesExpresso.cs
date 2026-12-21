using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « STATISTIQUES INTERNES » DE L'EXPRESSO (PROC_STATINTERNES) : leurs lignes et « Visualiser » (lot 26 du plan-0b5d53ce, 11/12/2026 ; descripteur :
/// Pont/EcransGeneres/ExpressoExpertises.cs). Mode d'emploi : LecteurEcran.cs et EcrivainEcran.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmStatInternes.frm (menu « Outils divers », STATINTERNES,
/// frmLeft.frm:448) : la période (aujourd'hui à aujourd'hui, Form_Load :985-997), le niveau NAF (1 à 4, :992-996) et quatre cases, chacune son état
/// (cmdImprimer_Click :199-214) :
///   - « Statistiques internes » (m_GenererStatsInternes :216-983) : une requête par ligne de ##STATINTERNES (Titre, Libelle, Valeur) --
///     statistiques judiciaires (enrôlements, jugements après instruction et sur siège selon les réglages STAT_TYPE_DECISION_JUGEMENTS_INSTRUCTION
///     et _SIEGE, défaut « 'JF','ZIND','ZINCOMP' », RecupTableParametrage ModGeneral.bas:2169-2180, ici soc.Reglage, la reprise de PARAMETRAGE),
///     procédures collectives (ouvertures, conversions, plans, salariés, chiffre d'affaires, passif et actif, assignations, dessaisissements,
///     saisines, rétablissement professionnel), leurs clôtures par code, et les injonctions de payer ; Expresso_StatInternes.rpt ;
///   - « Répartition des JC et OP » (m_GenererRepartJCOP :999-1055) : les décisions de la période par nature d'affaire, rôles JC puis OP ;
///     « Aucun enregistrement ne correspond à vos critères. » ; Expresso_StatInternesJCOP.rpt ;
///   - « Statistiques web » (m_GenererStatsWeb :1057-1862) : huit familles de procédures (ouvertures RJ, LJ, sauvegardes ; transformations RJ en
///     LJ, conversions LJ en LJS selon STAT_CONV_LJ_LJS, défaut « '1LJLJS' » ; plans de continuation, de cession, de sauvegarde ; les clôtures
///     par code), chacune par tranche de chiffre d'affaires (4) et de salariés (5) ; ##STATWEB, Expresso_StatWeb.rpt ;
///   - « Ouvertures par activité » (m_GenererStatsActivites :1864-2138, m_RemplirTableau :2140-2167) : les ouvertures par code NAF au niveau
///     choisi (EQUIV_NAF, SOUS_RUBRIQUE_NAF, premier établissement), par tranche de salariés puis de chiffre d'affaires ; deux états,
///     Expresso_StatActivitesSalaries.rpt puis Expresso_StatActivitesCA.rpt.
/// Les dates : CDSup (début à 00:00:00) et CDInf (fin à 23:59:59), modOutilSQL.bas:30-73 ; ici des paramètres. Les requêtes sont celles de RIG v2
/// au mot près, sur les tables v2.* de la base du greffe. L'ÉTAT : sa requête (REQUETE de la file des éditions) relit EXACTEMENT les lignes de la
/// table de travail de la V2, aux noms et dans l'ordre de ses colonnes, écrites en constantes ; le titre porte la période (la formule
/// « MoisEnCours » de LancerEditionCrystal n'est pas transmise : EditionsEtatsV2.Etat n'a pas de formule).
/// ÉCARTS À RIG v2, nommés : (a) RIG v2 imprime en un clic les cases cochées ensemble ; la V3 imprime la statistique choisie (un clic par
/// statistique) ; (b) une période dont le début suit la fin, que RIG v2 calcule à vide, est refusée en rouge ; (c) m_RemplirTableau (:2140-2167)
/// commence par une case vide (ReDim strTab(7, 1)) : le code NAF vide (« Sans activité ou activité inconnue ») y tombe et perd son libellé, et une
/// ligne vide est toujours imprimée (le message « Aucun enregistrement » ne sort jamais) -- la V3 garde la ligne et son libellé, sans ligne vide,
/// et dit « Aucun enregistrement » ; (d) un réglage STAT_* qui n'est pas une liste de codes entre apostrophes (RIG v2 le colle dans sa requête)
/// est nommé et la statistique refusée, plutôt que joué ; (e) les listes sans ORDER BY de RIG v2 (clôtures du web) sont triées par libellé.
/// LIGNES (règle écrite) : une valeur nulle -> AFaire ; une ligne ventilée par tranches (web, activités) -> Validee ; les autres -> EnCours.
/// </summary>
internal static partial class StatistiquesInternes
{
    internal const string CriterePeriode = "Période", CritereStatistique = "Statistique", CritereNiveau = "Niveau";
    internal const string Internes = "Statistiques internes", JcOp = "Répartition des JC et OP", Web = "Statistiques web", Activites = "Ouvertures par activité";
    internal static readonly string[] Volets = [Internes, JcOp, Web, Activites];
    internal static readonly string[] Niveaux = ["1", "2", "3", "4"];

    internal const string DatesInversees = "La date de début ne peut pas être supérieure à la date de fin";
    internal const string AucunEnregistrement = "Aucun enregistrement ne correspond à vos critères.";

    /// <summary>Une ligne de statistique : ses cellules à l'écran, la ligne de la table de travail de la V2 (colonne, valeur SQL).</summary>
    internal sealed record Ligne(string Rubrique, string Libelle, string Valeur, string Detail, (string Colonne, string Sql)[] Table, string Etat);

    /// <summary>Un état à poser : son fichier, son titre, ses lignes.</summary>
    internal sealed record Edition(string Rpt, string Titre, Ligne[] Lignes);

    internal sealed record Resultat(string Volet, Edition[] Editions, string? Erreur, string? SiVide);

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>La période (aujourd'hui par défaut), la statistique (la première), le niveau (1) ; null : une période inversée.</summary>
    internal static (DateTime Du, DateTime Au, string Volet, string Niveau)? Choix(RechercheEcran r, DateTime aujourdhui)
    {
        var bornes = (r.Critere(CriterePeriode) ?? "").Split('|');
        var du = (CriteresConsultation.Date(bornes[0]) ?? aujourdhui).Date;
        var au = (CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) ?? aujourdhui).Date;
        if (du > au) return null;
        var volet = Volets.FirstOrDefault(v => v.Equals(r.Critere(CritereStatistique)?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? (r.Critere(CritereStatistique) is { } s ? s : Internes);
        var niveau = r.Critere(CritereNiveau)?.Trim() is { Length: > 0 } n ? n : "1";
        return (du, au, volet, niveau);
    }

    // Les tables du SQL de RIG v2 encore dans le schema v2 (prefixees « v2. » a la lecture). Les appels et les audiences sont au modele neuf
    // (pcol.AppelAffaire, pcol.Audience : lot 6 du plan-ed72ac5b) : Jugements les nomme sous leurs noms V3.
    [GeneratedRegex(@"(?<=\b(?:FROM|JOIN)\s+)(PROCEDURE_COLLECTIVE|INSTANCE|CODE_ACTE_PROCE|EVENEMENT_PROCEDURE|NATURE_AFFAIRE|DECISION_JUDICIAIRE|SOUS_RUBRIQUE_NAF|ETABLISSEMENT_PC|EQUIV_NAF|CODE_CLOTURE|CHIFFRES_PC)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TablesV2();

    [GeneratedRegex(@"^\s*'[A-Za-z0-9_]+'(\s*,\s*'[A-Za-z0-9_]+')*\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ListeDeCodes();

    // ------------------------------------------------------------ « Statistiques internes » (m_GenererStatsInternes :216-983)

    private const string SJ = "Statistiques judiciaires", PC = "Procédures collectives", IP = "Statistiques IP", Clotures = "Procédures collectives - Clôtures";
    private const string Fj = "(INSTN_NUM_ROLE LIKE '[0-9][0-9][0-9][0-9][F,J][0-9]%')";
    private const string Enroles = "SELECT COUNT(distinct INSTN_ID_INSTN) AS NB FROM INSTANCE WITH (NOLOCK) WHERE (INSTN_DATE_ENROLEMENT BETWEEN {DU} AND {AU}) AND ";
    private const string Jugements = "SELECT COUNT(DISTINCT INSTANCE.INSTN_ID_INSTN) AS NB FROM INSTANCE WITH (NOLOCK) INNER JOIN DECISION_JUDICIAIRE WITH (NOLOCK) ON INSTN_ID_INSTN = DCJDC_ID_INSTN INNER JOIN " +
        "pcol.AppelAffaire AS ap WITH (NOLOCK) ON DCJDC_ID_APPAF_PRONONCER = ap.Id INNER JOIN pcol.Audience AS au WITH (NOLOCK) ON ap.IdAudience = au.Id WHERE ";
    private const string Decisions = "SELECT COUNT(DISTINCT INSTANCE.INSTN_ID_INSTN) AS NB FROM INSTANCE WITH (NOLOCK) INNER JOIN DECISION_JUDICIAIRE WITH (NOLOCK) ON INSTN_ID_INSTN = DCJDC_ID_INSTN WHERE ";
    private const string Pcs = "SELECT COUNT(DISTINCT PRCLL_ID_PRCLL) as NB FROM PROCEDURE_COLLECTIVE WITH (NOLOCK) WHERE ";
    private const string SansLiji = " AND (PRCLL_CODE_SOLUTION IS NULL OR NOT (PRCLL_CODE_SOLUTION LIKE 'LIJI%')) AND (PRCLL_CODE_SOLUTION_2 IS NULL OR PRCLL_CODE_SOLUTION_2 NOT LIKE 'LIJI%')";
    private static string Solution(string condition1, string condition2) =>
        $"((PRCLL_DATE_SOLUTION BETWEEN {{DU}} AND {{AU}} AND {condition1}) OR (PRCLL_DATE_SOLUTION_2 BETWEEN {{DU}} AND {{AU}} AND {condition2}))";
    private static string Prefixe(string p) => Solution($"PRCLL_CODE_SOLUTION LIKE '{p}%'", $"PRCLL_CODE_SOLUTION_2 LIKE '{p}%'");
    private const string Salaries = "SELECT isnull(SUM(CHFPC_SALARIES_OUVERTURE),0) AS NB FROM PROCEDURE_COLLECTIVE WITH (NOLOCK) INNER JOIN CHIFFRES_PC WITH (NOLOCK) ON PRCLL_ID_PRCLL = CHFPC_ID_PRCLL WHERE";
    private const string OuverturePeriode = "(IsNull(PRCLL_DATE_SAUVEGARDE, PRCLL_DATE_OUVERTURE) BETWEEN {DU} AND {AU})";
    private const string IpEvenement = "SELECT count(distinct INSTN_ID_INSTN) as NB FROM INSTANCE WITH (nolock) INNER JOIN EVENEMENT_PROCEDURE WITH (nolock) ON INSTN_ID_INSTN = EVNPR_ID_INSTN WHERE ";
    private const string PcEvenement = "SELECT COUNT(DISTINCT INSTN_ID_INSTN) as NB FROM INSTANCE WITH (nolock) INNER JOIN EVENEMENT_PROCEDURE WITH (nolock) ON INSTN_ID_INSTN = EVNPR_ID_INSTN WHERE " +
        "(INSTN_NUM_ROLE LIKE '[0-9][0-9][0-9][0-9][F][0-9]%') AND (EVNPR_DATE BETWEEN {DU} AND {AU})AND ";
    private const string Saisine = "SELECT COUNT(DISTINCT PRCLL_ID_PRCLL) as NB FROM PROCEDURE_COLLECTIVE WITH (nolock) INNER JOIN CODE_ACTE_PROCE WITH (nolock) ON PRCLL_CODE_ACTE_PROCE = R_CODEACTEPR_VALEUR WHERE " +
        "(PRCLL_EXTERIEUR = 0) AND " + OuverturePeriode + " AND (R_CODEACTEPR_SYNO_AMITEL = ";

    /// <summary>Les lignes à une valeur, dans l'ordre de ##STATINTERNES ; {INSTR} et {SIEGE} : les réglages des jugements.</summary>
    private static readonly (string Titre, string Libelle, string Sql)[] UneValeur =
    [
        (SJ, "Affaires enrôlées", Enroles + Fj),
        (SJ, "Affaires en file R enrôlées", Enroles + "(INSTN_NUM_ROLE LIKE '%[0-9][R][0-9]%')"),
        (SJ, "Affaires en file J enrôlées", Enroles + "(INSTN_NUM_ROLE LIKE '%[0-9][J][0-9]%')"),
        (SJ, "Affaires en file F enrôlées", Enroles + "(INSTN_NUM_ROLE LIKE '%[0-9][F][0-9]%')"),
        (SJ, "Jugement après instruction", Jugements + Fj + " AND (DCJDC_TYPE_DECISION IN ({INSTR})) AND (DCJDC_ID_APPAF_PRONONCER <> DCJDC_ID_APPAF_DELIBERER) AND (au.DateAudience BETWEEN {DU} AND {AU})"),
        (SJ, "Jugement sur siège", Jugements + Fj + " AND (DCJDC_TYPE_DECISION IN ({SIEGE})) AND (DCJDC_ID_APPAF_PRONONCER = DCJDC_ID_APPAF_DELIBERER) AND (au.DateAudience BETWEEN {DU} AND {AU})"),
        (SJ, "Autres", Jugements + Fj + " AND (DCJDC_TYPE_DECISION NOT IN ({INSTR},{SIEGE})) AND (au.DateAudience BETWEEN {DU} AND {AU})"),
        (SJ, "Ordonnances de référé", Jugements + "(INSTN_NUM_ROLE LIKE '[0-9][0-9][0-9][0-9][R][0-9]%') AND (au.DateAudience BETWEEN {DU} AND {AU})"),
        (SJ, "Injonctions de payer", Decisions + "(INSTN_NUM_ROLE LIKE '[0-9][0-9][0-9][0-9]IP[0-9]%') AND (IsNull(DCJDC_DATE,DCJDC_DATE_PREVUE) BETWEEN {DU} AND {AU})"),
        (SJ, "Ordonnances sur requête", Decisions + "(INSTN_NUM_ROLE LIKE '[0-9][0-9][0-9][0-9]OP[0-9]%') AND (IsNull(DCJDC_DATE,DCJDC_DATE_PREVUE) BETWEEN {DU} AND {AU})"),
        (PC, "Ouvertures de procédures RJ", Pcs + "(PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_OUVERTURE BETWEEN {DU} AND {AU}) AND (PRCLL_DATE_SAUVEGARDE IS NULL)" + SansLiji),
        (PC, "Ouvertures de procédures LJ", Pcs + "(PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_SAUVEGARDE IS NULL) AND " + Prefixe("LIJI")),
        (PC, "- dont ouvertures de procédures de LJ simplifiée", Pcs + "(PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_SAUVEGARDE IS NULL) AND " + Prefixe("LIJI") + " AND  (PRCLL_REGIME_PC in ('5', '7', '8'))"),
        (PC, "Ouvertures de sauvegardes", Pcs + "(PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_SAUVEGARDE BETWEEN {DU} AND {AU})"),
        (PC, "Conversion de sauvegarde en RJ", Pcs + "(PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_SAUVEGARDE is not NULL) AND (PRCLL_DATE_OUVERTURE BETWEEN {DU} AND {AU})" +
            " AND (PRCLL_CODE_SOLUTION IS NULL OR PRCLL_CODE_SOLUTION NOT LIKE 'LIJI%') AND (PRCLL_CODE_SOLUTION_2 IS NULL OR PRCLL_CODE_SOLUTION_2 NOT LIKE 'LIJI%')"),
        (PC, "Conversion en LJ", Pcs + "(PRCLL_EXTERIEUR = 0) AND " + Prefixe("LJ")),
        (PC, "Plans de cession", Pcs + "(PRCLL_EXTERIEUR = 0) AND " + Prefixe("CS")),
        (PC, "Plans de continuation", Pcs + "(PRCLL_EXTERIEUR = 0) AND " + Prefixe("CT")),
        (PC, "Plans de sauvegarde", Pcs + "(PRCLL_EXTERIEUR = 0) AND " + Prefixe("PLSAU")),
        (PC, "Salariés concernés par les ouvertures de RJ", Salaries + "(PRCLL_DATE_OUVERTURE BETWEEN {DU} AND {AU}) AND (PRCLL_EXTERIEUR = '0') AND (PRCLL_DATE_SAUVEGARDE IS NULL)" + SansLiji),
        (PC, "Salariés concernés par les ouvertures de LJ", Salaries + "(PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_SAUVEGARDE IS NULL) AND " + Prefixe("LIJI")),
        (PC, "Salariés concernés par les ouvertures de sauvegardes", Salaries + "(PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_SAUVEGARDE BETWEEN {DU} AND {AU})"),
        (PC, "Salariés concernés par les ouvertures (total)", Salaries + " " + OuverturePeriode + " AND (PRCLL_EXTERIEUR = '0')"),
        (PC, "Salariés repris dans les plans", "SELECT ISNULL(SUM(CHFPC_SALARIES_PLAN),0) AS NB FROM PROCEDURE_COLLECTIVE WITH (nolock) INNER JOIN CHIFFRES_PC WITH (nolock) ON PRCLL_ID_PRCLL = CHFPC_ID_PRCLL WHERE (PRCLL_EXTERIEUR = '0') AND " +
            Solution("(PRCLL_CODE_SOLUTION like 'CS%' OR PRCLL_CODE_SOLUTION like 'CT%' OR PRCLL_CODE_SOLUTION = 'PLSAU')",
                     "(PRCLL_CODE_SOLUTION_2 like 'CS%' OR PRCLL_CODE_SOLUTION_2 like 'CT%' OR PRCLL_CODE_SOLUTION_2 = 'PLSAU')")),
    ];

    /// <summary>Les lignes qui suivent le chiffre d'affaires, le passif et l'actif (:675-689), jusqu'aux injonctions de payer.</summary>
    private static readonly (string Titre, string Libelle, string Sql)[] UneValeurSuite =
    [
        (PC, "Assignations en RJ ou LJ", "SELECT COUNT(DISTINCT INSTN_ID_INSTN) as NB FROM INSTANCE WITH (nolock) INNER JOIN CODE_ACTE_PROCE WITH (nolock) ON INSTN_CODE_ACTE_PROCE = R_CODEACTEPR_VALEUR WHERE " +
            "(INSTN_NUM_ROLE LIKE '[0-9][0-9][0-9][0-9][F][0-9]%') AND (INSTN_DATE_ENROLEMENT BETWEEN {DU} AND {AU}) AND (R_CODEACTEPR_SYNO_AMITEL = 'ASS')" +
            " AND (INSTN_NATURE_AFFAIRE = '40a' OR INSTN_NATURE_AFFAIRE = '40b' OR INSTN_NATURE_AFFAIRE = '4ae' OR INSTN_NATURE_AFFAIRE = '4af')"),
        (PC, "Déssaisissements", PcEvenement + "(EVNPR_CODE_EVE_PRO = 'DESRJ')"),
        (PC, "Déboutés", PcEvenement + "(EVNPR_CODE_EVE_PRO = 'DEBOUTRJ')"),
        (PC, "Ouvertures de PC par assignation", Saisine + "'ASS')"),
        (PC, "Ouvertures de PC par saisine du parquet", Saisine + "'SORP')"),
        (PC, "Ouvertures de PC par saisine d'office", Saisine + "'SO')"),
        (PC, "Ouvertures de PC de rétablissement professionnel", Pcs + "PRCLL_EXTERIEUR = 0 AND PRCLL_DATE_RETABL_PROF IS NOT NULL AND PRCLL_DATE_RETABL_PROF BETWEEN {DU} AND {AU}"),
    ];

    private static readonly (string Titre, string Libelle, string Sql)[] Injonctions =
    [
        (IP, "Mises au rôle", "SELECT count(distinct INSTN_NUM_ROLE) as NB FROM INSTANCE WITH (nolock) WHERE (INSTN_NUM_ROLE LIKE '%IP%') AND(INSTN_DATE_ENROLEMENT BETWEEN {DU} AND {AU})"),
        (IP, "Ordonnances IP", "SELECT count(distinct INSTN_NUM_ROLE) as NB FROM INSTANCE WITH (nolock) INNER JOIN DECISION_JUDICIAIRE WITH (nolock) ON INSTN_ID_INSTN = DCJDC_ID_INSTN WHERE " +
            "(INSTN_NUM_ROLE LIKE '%IP%') AND(IsNull(DCJDC_DATE,DCJDC_DATE_PREVUE) BETWEEN {DU} AND {AU})"),
        (IP, "Ordonnances fin inst", IpEvenement + "(INSTN_NUM_ROLE LIKE '%IP%') AND(EVNPR_DATE BETWEEN {DU} AND {AU}) AND (EVNPR_CODE_EVE_PRO = 'ICAUSEFIN')"),
        (IP, "Exécutoires", IpEvenement + "INSTN_NUM_ROLE LIKE '%IP%' AND EVNPR_DATE BETWEEN {DU} AND {AU} AND EVNPR_CODE_EVE_PRO in ('IEXECU','IPEXECUT','IPEXECUTLR','IPEXECUTR')"),
        (IP, "Oppositions", IpEvenement + "(INSTN_NUM_ROLE LIKE '%IP%') AND(EVNPR_DATE BETWEEN {DU} AND {AU}) AND (EVNPR_CODE_EVE_PRO in ('IOIP','IPOPOS'))"),
    ];

    private const string ChiffresPc = "SELECT ISNULL(SUM(CHFPC_CHIFFRE_AFFAIRE),0) AS CA, ISNULL(SUM(CHFPC_DECLARE_TOTAL),0) as PASSIF, ISNULL(SUM(CHFPC_ACTIF_DECLARE),0) as ACTIF " +
        "FROM PROCEDURE_COLLECTIVE WITH (nolock) INNER JOIN CHIFFRES_PC WITH (nolock) ON PRCLL_ID_PRCLL = CHFPC_ID_PRCLL WHERE (PRCLL_EXTERIEUR = '0') AND " + OuverturePeriode;
    private const string CloturesPc = "SELECT R_CODECLOTUR_LIBELLE_ECRAN, COUNT(PRCLL_ID_PRCLL) AS NB FROM PROCEDURE_COLLECTIVE INNER JOIN CODE_CLOTURE ON PRCLL_CODE_CLOTURE = R_CODECLOTUR_VALEUR" +
        " WHERE  (PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_CLOTURE BETWEEN {DU} AND {AU}) GROUP BY R_CODECLOTUR_LIBELLE_ECRAN ORDER BY R_CODECLOTUR_LIBELLE_ECRAN";

    // ------------------------------------------------------------ « Répartition des JC et OP » (m_GenererRepartJCOP :999-1055)

    private static string JcOpRequete(string type, string motif) =>
        $"SELECT '{type}' AS Type, INSTN_NATURE_AFFAIRE + ' - ' + R_NATUREAFFA_LIBELLE_ECRAN, COUNT(INSTN_NATURE_AFFAIRE) AS NB FROM INSTANCE INNER JOIN DECISION_JUDICIAIRE ON INSTN_ID_INSTN = DCJDC_ID_INSTN " +
        "INNER JOIN NATURE_AFFAIRE ON INSTN_NATURE_AFFAIRE = R_NATUREAFFA_VALEUR WHERE (IsNull(DCJDC_DATE,DCJDC_DATE_PREVUE) BETWEEN {DU} AND {AU}) AND " +
        $"(INSTN_NUM_ROLE LIKE '%{motif}%') GROUP BY INSTN_NATURE_AFFAIRE + ' - ' + R_NATUREAFFA_LIBELLE_ECRAN";

    private static readonly string JcOpSql = JcOpRequete("JC", "JC") + " UNION " + JcOpRequete("OP", "OP").Replace("SELECT 'OP' AS Type", "SELECT 'OP'", StringComparison.Ordinal)
                                            + " ORDER BY Type, 2";

    // ------------------------------------------------------------ « Statistiques web » (m_GenererStatsWeb :1057-1862)

    private const string WebDebut = " FROM PROCEDURE_COLLECTIVE WITH (nolock) left outer join chiffres_pc WITH (nolock) on CHFPC_ID_PRCLL = PRCLL_ID_PRCLL ";

    /// <summary>Les familles : le groupe de ##STATWEB, le nom de la ligne, la fin de strSQLCommun (après WHERE, finie par « AND »).</summary>
    private static readonly (int Groupe, string Nom, string Filtre)[] Familles =
    [
        (1, "Ouvertures RJ", "WHERE PRCLL_EXTERIEUR = 0 AND PRCLL_DATE_OUVERTURE BETWEEN {DU} AND {AU} AND (PRCLL_CODE_SOLUTION IS NULL OR PRCLL_CODE_SOLUTION NOT LIKE 'LIJI%') AND " +
            " (PRCLL_CODE_SOLUTION_2 IS NULL OR PRCLL_CODE_SOLUTION_2 NOT LIKE 'LIJI%') AND PRCLL_DATE_SAUVEGARDE IS NULL AND "),
        (1, "Ouvertures LJ", "WHERE (PRCLL_EXTERIEUR = 0) AND  " + Prefixe("LIJI") + " AND PRCLL_DATE_SAUVEGARDE IS NULL AND "),
        (1, "Ouvertures Sauvegardes", "WHERE (PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_SAUVEGARDE BETWEEN {DU} AND {AU}) AND "),
        (2, "Transformations RJ en LJ", "WHERE (PRCLL_EXTERIEUR = 0) AND " + Solution("PRCLL_CODE_SOLUTION = 'LJ'", "PRCLL_CODE_SOLUTION_2 = 'LJ'") + " AND "),
        (2, "Conversions LJ en LJS", "INNER JOIN EVENEMENT_PROCEDURE ON EVNPR_ID_PRCLL = PRCLL_ID_PRCLL WHERE (PRCLL_EXTERIEUR = 0) AND (EVNPR_DATE BETWEEN {DU} AND {AU}) AND " +
            "(EVNPR_CODE_EVE_PRO IN ({CONV})) AND (EVNPR_SURVENU = 1) AND "),
        (3, "Plans de continuation", "WHERE (PRCLL_EXTERIEUR = 0) AND " + Prefixe("CT") + " AND "),
        (3, "Plans de cession", "WHERE (PRCLL_EXTERIEUR = 0) AND " + Prefixe("CS") + " AND "),
        (3, "Plans de Sauvegarde", "WHERE (PRCLL_EXTERIEUR = 0) AND " + Prefixe("PLSAU") + " AND "),
    ];

    private static string TranchesCa(string commun) =>
        $"SELECT '1' as Ordre, count(distinct PRCLL_ID_PRCLL) as NB{commun}(chfpc_chiffre_affaire is null or chfpc_chiffre_affaire = Cast('' as money) or (chfpc_chiffre_affaire  < Cast('153' as money))) " +
        $"UNION ALL SELECT '2', count(distinct PRCLL_ID_PRCLL){commun}(chfpc_chiffre_affaire >= Cast('153' as money)) AND (chfpc_chiffre_affaire < Cast('763' as money)) " +
        $"UNION ALL SELECT '3', count(distinct PRCLL_ID_PRCLL){commun}(chfpc_chiffre_affaire >= Cast('763' as money)) AND (chfpc_chiffre_affaire < Cast('3049' as money)) " +
        $"UNION ALL SELECT '4', count(distinct PRCLL_ID_PRCLL){commun}(chfpc_chiffre_affaire >= Cast('3049' as money)) ORDER BY Ordre";

    private static string TranchesSalaries(string commun) =>
        $"SELECT '1' as Ordre, count(distinct PRCLL_ID_PRCLL) as NB{commun}(chfpc_salaries_ouverture is null or chfpc_salaries_ouverture = Cast('' as int) or (chfpc_salaries_ouverture  < Cast('0' as int))) " +
        $"UNION ALL SELECT '2', count(distinct PRCLL_ID_PRCLL){commun}(chfpc_salaries_ouverture >= Cast('1' as int)) AND (chfpc_salaries_ouverture <= Cast('10' as int)) " +
        $"UNION ALL SELECT '3', count(distinct PRCLL_ID_PRCLL){commun}(chfpc_salaries_ouverture >= Cast('11' as int)) AND (chfpc_salaries_ouverture <= Cast('50' as int)) " +
        $"UNION ALL SELECT '4', count(distinct PRCLL_ID_PRCLL){commun}(chfpc_salaries_ouverture >= Cast('51' as int)) AND (chfpc_salaries_ouverture <= Cast('100' as int)) " +
        $"UNION ALL SELECT '5', count(distinct PRCLL_ID_PRCLL){commun}(chfpc_salaries_ouverture > Cast('100' as int)) ORDER BY Ordre";

    private const string CodesCloture = "SELECT COUNT(DISTINCT PROCEDURE_COLLECTIVE.PRCLL_ID_PRCLL) AS NB, CODE_CLOTURE.R_CODECLOTUR_LIBELLE_ECRAN, CODE_CLOTURE.R_CODECLOTUR_VALEUR" +
        " FROM PROCEDURE_COLLECTIVE WITH (nolock) INNER JOIN CODE_CLOTURE ON PROCEDURE_COLLECTIVE.PRCLL_CODE_CLOTURE = CODE_CLOTURE.R_CODECLOTUR_VALEUR" +
        " WHERE (PROCEDURE_COLLECTIVE.PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_CLOTURE BETWEEN {DU} AND {AU}) GROUP BY R_CODECLOTUR_LIBELLE_ECRAN, R_CODECLOTUR_VALEUR" +
        " ORDER BY R_CODECLOTUR_LIBELLE_ECRAN, R_CODECLOTUR_VALEUR";

    private static readonly string[] ColonnesWeb = ["CA_0_153", "CA_153_763", "CA_763_3049", "CA_3050", "SAL_0", "SAL_1_10", "SAL_11_50", "SAL_51_100", "SAL_101"];
    private static readonly string[] LibellesWeb = ["CA < 153", "CA 153-763", "CA 763-3049", "CA ≥ 3049", "sal. 0", "sal. 1-10", "sal. 11-50", "sal. 51-100", "sal. > 100"];
    private static readonly string[] RubriquesWeb = ["", "Ouvertures", "Transformations et conversions", "Plans", "Clôtures"];

    // ------------------------------------------------------------ « Ouvertures par activité » (m_GenererStatsActivites :1864-2138)

    private static string ActivitesCommun(string n) =>
        "FROM ETABLISSEMENT_PC WITH (NOLOCK) RIGHT OUTER JOIN PROCEDURE_COLLECTIVE WITH (NOLOCK) ON ETBPC_ID_PRCLL = PRCLL_ID_PRCLL LEFT OUTER JOIN " +
        "CHIFFRES_PC WITH (NOLOCK) ON PRCLL_ID_PRCLL = CHFPC_ID_PRCLL LEFT OUTER JOIN SOUS_RUBRIQUE_NAF WITH (NOLOCK) INNER JOIN EQUIV_NAF WITH (NOLOCK) " +
        $"ON SRNAF_CODE = ISNULL(EQNAF_NIV_{n}, '') ON ETBPC_CODE_NAF = EQNAF_NIV_5 WHERE (PRCLL_EXTERIEUR = 0) AND (" +
        "(PRCLL_DATE_SAUVEGARDE BETWEEN {DU} AND {AU}) OR ((PRCLL_DATE_SAUVEGARDE IS NULL) AND ((PRCLL_DATE_SOLUTION BETWEEN {DU} AND {AU} AND PRCLL_CODE_SOLUTION LIKE 'LIJI%') OR " +
        "(PRCLL_DATE_SOLUTION_2 BETWEEN {DU} AND {AU} AND PRCLL_CODE_SOLUTION_2 LIKE 'LIJI%'))) OR ((PRCLL_DATE_OUVERTURE BETWEEN {DU} AND {AU}) AND (PRCLL_DATE_SAUVEGARDE IS NULL) " +
        "AND (PRCLL_CODE_SOLUTION IS NULL OR PRCLL_CODE_SOLUTION NOT LIKE 'LIJI%') AND (PRCLL_CODE_SOLUTION_2 IS NULL OR PRCLL_CODE_SOLUTION_2 NOT LIKE 'LIJI%'))) AND ETBPC_NUM_ORDRE = 1 ";

    private static string ActivitesRequete(string n, string[] plages) => string.Join(" UNION ALL ", plages.Select((condition, k) =>
        $"SELECT '{k + 1}' AS plage, ISNULL(EQNAF_NIV_{n}, '') AS NIV_31,COUNT(DISTINCT PRCLL_NUM_PC) AS [NB], ISNULL(SRNAF_LIBELLE,'Sans activité ou activité inconnue') AS libelle " +
        ActivitesCommun(n) + "AND " + condition + $" GROUP BY ISNULL(EQNAF_NIV_{n}, ''),srnaf_libelle"));

    private static readonly string[] PlagesSalaries =
    [
        "(CHFPC_SALARIES_OUVERTURE IS NULL OR CHFPC_SALARIES_OUVERTURE = CAST('' AS int))",
        "(CHFPC_SALARIES_OUVERTURE >= CAST('1' AS int)) AND (CHFPC_SALARIES_OUVERTURE <= CAST('10' AS int))",
        "(CHFPC_SALARIES_OUVERTURE >= CAST('11' AS int)) AND (CHFPC_SALARIES_OUVERTURE <= CAST('50' AS int))",
        "(CHFPC_SALARIES_OUVERTURE >= CAST('51' AS int)) AND (CHFPC_SALARIES_OUVERTURE <= CAST('100' AS int))",
        "(CHFPC_SALARIES_OUVERTURE >= CAST('101' AS int))",
    ];

    private static readonly string[] PlagesCa =
    [
        "(chfpc_chiffre_affaire is null or chfpc_chiffre_affaire = Cast('' as money) or (chfpc_chiffre_affaire  < Cast('153' as money)))",
        "(chfpc_chiffre_affaire  >= Cast('153' as money)) AND (chfpc_chiffre_affaire < Cast('763' as money))",
        "(chfpc_chiffre_affaire  >= Cast('763' as money)) AND (chfpc_chiffre_affaire < Cast('3049' as money))",
        "(chfpc_chiffre_affaire  >= Cast('3049' as money))",
    ];

    // ------------------------------------------------------------ le calcul

    private static string T(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
    private static string Nombre(object? o) => o switch
    {
        null => "0",
        decimal d => d.ToString("0.##", CultureInfo.InvariantCulture),
        _ => Convert.ToString(o, CultureInfo.InvariantCulture) ?? "0",
    };

    /// <summary>Format(montant, "# ### ##0.00") puis CM_SQLVB (:678-680) : groupes de trois chiffres séparés d'une espace, virgule décimale.</summary>
    private static string Montant(object? o)
    {
        var d = o is null ? 0m : Convert.ToDecimal(o, CultureInfo.InvariantCulture);
        return d.ToString("#,##0.00", new NumberFormatInfo { NumberGroupSeparator = " ", NumberDecimalSeparator = ",", NegativeSign = "-" });
    }

    /// <summary>Le volet <paramref name="volet"/> de la période, lu par <paramref name="lire"/> (la base du lecteur, ou la transaction du geste).</summary>
    internal static async Task<Resultat> CalculerAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, string volet, string niveau, DateTime du, DateTime au)
    {
        async Task<List<object?[]>> Lire(string modele, IReadOnlyDictionary<string, string>? remplacements = null)
        {
            var sql = modele;
            foreach (var (cle, valeur) in remplacements ?? new Dictionary<string, string>()) sql = sql.Replace(cle, valeur, StringComparison.Ordinal);
            sql = TablesV2().Replace(sql.Replace("{DU}", "@du", StringComparison.Ordinal).Replace("{AU}", "@auSoir", StringComparison.Ordinal), "v2.$1");
            var lues = new List<object?[]>();
            await using var r = await lire(sql, [new SqlParameter("@du", du), new SqlParameter("@auSoir", au.AddDays(1).AddSeconds(-1))]);
            while (await r.ReadAsync())
            {
                var v = new object?[r.FieldCount];
                for (var i = 0; i < r.FieldCount; i++) v[i] = r.IsDBNull(i) ? null : r.GetValue(i);
                lues.Add(v);
            }
            return lues;
        }
        async Task<string?> Reglage(string code, string defaut)
        {
            await using var r = await lire("SELECT Valeur FROM soc.Reglage WHERE Code = @code", [new SqlParameter("@code", code)]);
            var valeur = await r.ReadAsync() && !r.IsDBNull(0) ? r.GetString(0) : defaut;
            if (valeur.Trim().Length == 0) return "''";   // If strParamLus = "" Then strParamLus = "''" (:313)
            return ListeDeCodes().IsMatch(valeur) ? valeur.Trim() : null;
        }
        string Periode(string espace = "") => $"Période du {espace}{du.ToString("dd MMMM yyyy", Francais)} au {espace}{au.ToString("dd MMMM yyyy", Francais)}";
        static string EtatDe(string valeur, bool ventilee) => valeur is "0" or "0,00" ? "AFaire" : ventilee ? "Validee" : "EnCours";

        switch (volet)
        {
            case Internes:
            {
                const string Instruction = "STAT_TYPE_DECISION_JUGEMENTS_INSTRUCTION", Siege = "STAT_TYPE_DECISION_JUGEMENTS_SIEGE";
                if (await Reglage(Instruction, "'JF','ZIND','ZINCOMP'") is not { } instr || await Reglage(Siege, "'JF','ZIND','ZINCOMP'") is not { } siege)
                    return new Resultat(volet, [], $"Les réglages {Instruction} et {Siege} du greffe sont des listes de codes entre apostrophes (« 'JF','ZIND' ») : l'un d'eux ne l'est pas.", null);
                var codes = new Dictionary<string, string> { ["{INSTR}"] = instr, ["{SIEGE}"] = siege };
                var lignes = new List<(string Titre, string Libelle, string Valeur)>();
                async Task Jouer(IEnumerable<(string Titre, string Libelle, string Sql)> liste)
                {
                    foreach (var (titre, libelle, sql) in liste)
                        lignes.Add((titre, libelle, (await Lire(sql, codes)) is [var l, ..] ? Nombre(l[0]) : "0"));
                }
                await Jouer(UneValeur);
                var chiffres = (await Lire(ChiffresPc)) is [var c, ..] ? c : [0m, 0m, 0m];
                lignes.Add((PC, "Chiffre d'affaire des entreprises (K)", Montant(chiffres[0])));
                lignes.Add((PC, "Passif déclaré", Montant(chiffres[1])));
                lignes.Add((PC, "Actif déclaré", Montant(chiffres[2])));
                await Jouer(UneValeurSuite);
                foreach (var cl in await Lire(CloturesPc)) lignes.Add((Clotures, cl[0] as string ?? "", Nombre(cl[1])));
                await Jouer(Injonctions);
                var edition = new Edition("Expresso_StatInternes.rpt", $"{Internes}\n{Periode(" ")}", [.. lignes.Select(l => new Ligne(l.Titre, l.Libelle, l.Valeur, "",
                    [("Titre", T(l.Titre)), ("Libelle", T(l.Libelle)), ("Valeur", T(l.Valeur))], EtatDe(l.Valeur, false)))]);
                return new Resultat(volet, [edition], null, null);
            }
            case JcOp:
            {
                var lues = await Lire(JcOpSql);
                var edition = new Edition("Expresso_StatInternesJCOP.rpt", $"Statistiques internes : Répartition JC et OP par nature d'affaire\n{Periode()}",
                    [.. lues.Select(l => new Ligne(l[0] as string ?? "", l[1] as string ?? "", Nombre(l[2]), "",
                        [("Type", T(l[0] as string ?? "")), ("", T(l[1] as string ?? "")), ("NB", Nombre(l[2]))], EtatDe(Nombre(l[2]), false)))]);
                return new Resultat(volet, [edition], null, AucunEnregistrement + " Veuillez choisir une autre période.");
            }
            case Web:
            {
                if (await Reglage("STAT_CONV_LJ_LJS", "'1LJLJS'") is not { } conv)
                    return new Resultat(volet, [], "Le réglage STAT_CONV_LJ_LJS du greffe est une liste de codes entre apostrophes (« '1LJLJS' ») : il ne l'est pas.", null);
                var familles = Familles.Select(f => (f.Groupe, f.Nom, Filtre: f.Filtre.Replace("{CONV}", conv, StringComparison.Ordinal))).ToList();
                var codes = await Lire(CodesCloture);
                if (codes.Count == 0) familles.Add((4, "Clôtures de procédures", ""));
                else familles.AddRange(codes.Select(c => (4, c[1] as string ?? "", $"WHERE (PRCLL_EXTERIEUR = 0) AND (PRCLL_DATE_CLOTURE BETWEEN {{DU}} AND {{AU}}) AND (PRCLL_CODE_CLOTURE = {T(c[2] as string ?? "")}) AND ")));
                var lignes = new List<Ligne>();
                foreach (var (groupe, nom, filtre) in familles)
                {
                    var nombres = filtre.Length == 0 ? new string[9].Select(_ => "0").ToArray()
                        : [.. (await Lire(TranchesCa(WebDebut + filtre))).Select(l => Nombre(l[1])), .. (await Lire(TranchesSalaries(WebDebut + filtre))).Select(l => Nombre(l[1]))];
                    var total = nombres.Take(4).Sum(n => int.Parse(n, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);
                    lignes.Add(new Ligne(RubriquesWeb[groupe], nom, total, string.Join(" · ", LibellesWeb.Select((l, k) => $"{l} : {nombres[k]}")),
                        [("Groupe", groupe.ToString(CultureInfo.InvariantCulture)), ("Nom_Ligne", T(nom)), .. ColonnesWeb.Select((c, k) => (c, nombres[k]))], EtatDe(total, true)));
                }
                return new Resultat(volet, [new Edition("Expresso_StatWeb.rpt", $"Statistiques Web\n{Periode()}", [.. lignes])], null, null);
            }
            case Activites:
            {
                if (!Niveaux.Contains(niveau)) return new Resultat(volet, [], $"« {CritereNiveau} » : 1, 2, 3 ou 4 (les niveaux NAF de RIG v2).", null);
                async Task<Ligne[]> Tableau(string[] plages, string rubrique)
                {
                    // m_RemplirTableau : un code par ligne, ses tranches additionnées, le libellé de la première ligne lue du code.
                    var parCode = new List<(string Code, string Libelle, int?[] Plages)>();
                    foreach (var l in await Lire(ActivitesRequete(niveau, plages) + $" ORDER BY 2"))
                    {
                        var code = l[1] as string ?? "";
                        var k = parCode.FindIndex(x => x.Code == code);
                        if (k < 0) { parCode.Add((code, l[3] as string ?? "", new int?[5])); k = parCode.Count - 1; }
                        var plage = int.Parse((string)l[0]!, CultureInfo.InvariantCulture) - 1;
                        parCode[k].Plages[plage] = (parCode[k].Plages[plage] ?? 0) + Convert.ToInt32(l[2], CultureInfo.InvariantCulture);
                    }
                    return [.. parCode.OrderBy(x => x.Code, StringComparer.Ordinal).Select(x =>
                    {
                        var total = x.Plages.Sum(p => p ?? 0).ToString(CultureInfo.InvariantCulture);
                        return new Ligne(rubrique, x.Code.Length > 0 ? $"{x.Code} - {x.Libelle}" : x.Libelle, total,
                            string.Join(" · ", x.Plages.Take(plages.Length).Select((p, i) => $"tranche {i + 1} : {p?.ToString(CultureInfo.InvariantCulture) ?? "—"}")),
                            [("code", T(x.Code)), ("libelle", T(x.Libelle)), .. x.Plages.Select((p, i) => ($"plage{i + 1}", p?.ToString(CultureInfo.InvariantCulture) ?? "NULL"))],
                            EtatDe(total, true));
                    })];
                }
                var salaries = await Tableau(PlagesSalaries, "Par nombre de salariés");
                var ca = await Tableau(PlagesCa, "Par chiffre d'affaires");
                var suite = $"\r\n{Periode()}\r\nNiveau {niveau}";
                return new Resultat(volet,
                [
                    new Edition("Expresso_StatActivitesSalaries.rpt", "Ouvertures par activités : par nombre de salariés" + suite, salaries),
                    new Edition("Expresso_StatActivitesCA.rpt", "Ouvertures par activités : par chiffre d'affaire" + suite, ca),
                ], null, AucunEnregistrement + " Veuillez choisir une autre période et/ou un autre niveau.");
            }
            default:
                return new Resultat(volet, [], $"« {CritereStatistique} » : {string.Join(", ", Volets)}.", null);
        }
    }

    /// <summary>La requête d'un état : les lignes de sa table de travail, aux colonnes et dans l'ordre de la V2 (ORDER BY ID).</summary>
    internal static string Requete(Edition e) => string.Join(" UNION ALL ", e.Lignes.Select((l, n) =>
        "SELECT " + string.Join(", ", l.Table.Select(c => c.Colonne.Length == 0 ? c.Sql : $"{c.Sql} AS {c.Colonne}")) + $", {n + 1} AS ID")) + " ORDER BY ID";
}

/// <summary>« Statistiques internes » (PROC_STATINTERNES) : les lignes de la statistique choisie (voir l'en-tête).</summary>
internal sealed class LecteurStatistiquesInternes : IRechercheEcran
{
    public string Procedure => "PROC_STATINTERNES";

    public IReadOnlyCollection<string> Criteres { get; } = [StatistiquesInternes.CriterePeriode, StatistiquesInternes.CritereStatistique, StatistiquesInternes.CritereNiveau];

    // RIG v2 ouvre cet écran sans liste (frmStatInternes.frm : la période, le niveau, quatre cases et « Visualiser ») : la liste vient des critères.
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (StatistiquesInternes.Choix(recherche, aujourdhui) is not { } c) return new LignesLues([], 0);
        var r = await StatistiquesInternes.CalculerAsync((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p), c.Volet, c.Niveau, c.Du, c.Au);
        if (r.Erreur is { } erreur)
            return new LignesLues([new LigneLue(c.Volet, "non calculée", c.Volet, "AFaire", []) { Id = "erreur", Erreur = erreur, Valeurs = [c.Volet, "", "", erreur] }], 1);
        var lignes = r.Editions.SelectMany(e => e.Lignes).ToArray();
        return new LignesLues([.. lignes.Take(plafond).Select((l, n) => new LigneLue(l.Libelle, FormeLigne.Joindre(l.Rubrique, l.Valeur), r.Volet, l.Etat, [])
            { Id = $"{n + 1}", Valeurs = [l.Rubrique, l.Libelle, l.Valeur, l.Detail] })], lignes.Length);
    }
}

/// <summary>« Statistiques internes » (PROC_STATINTERNES) : « Visualiser » pose l'état (ou les deux états des activités) dans la file des éditions.</summary>
internal sealed class EcrivainStatistiquesInternes : IEcrivainEcran
{
    public string Procedure => "PROC_STATINTERNES";
    public string Ecran => "Statistiques internes";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des statistiques internes : RIG v2 n'a que « {Visualiser} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        if (StatistiquesInternes.Choix(valeurs, geste.Maintenant) is not { } c)
            return IssueGeste.Refuser(new ChampEnErreur(StatistiquesInternes.CriterePeriode, StatistiquesInternes.DatesInversees));
        if (!StatistiquesInternes.Volets.Contains(c.Volet))
            return IssueGeste.Refuser(new ChampEnErreur(StatistiquesInternes.CritereStatistique, $"« {StatistiquesInternes.CritereStatistique} » : {string.Join(", ", StatistiquesInternes.Volets)}."));
        var r = await StatistiquesInternes.CalculerAsync((sql, p) => geste.LireAsync(sql, ct, p), c.Volet, c.Niveau, c.Du, c.Au);
        if (r.Erreur is { } erreur)
            return IssueGeste.Refuser(new ChampEnErreur(c.Volet == StatistiquesInternes.Activites ? StatistiquesInternes.CritereNiveau : StatistiquesInternes.CritereStatistique, erreur));
        if (r.Editions.All(e => e.Lignes.Length == 0) && r.SiVide is { } vide) return IssueGeste.Refuser(vide);
        var editions = new List<EditionGeste>();
        var cles = new List<string>();
        var traces = new List<TraceGeste>();
        foreach (var e in r.Editions)
        {
            var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
                new EditionsEtatsV2.Etat("STATINTERNES", e.Titre, e.Rpt, StatistiquesInternes.Requete(e), e.Lignes.Length, 0m), "", ct);
            var cle = id.ToString(CultureInfo.InvariantCulture);
            editions.Add(edition);
            cles.Add(cle);
            traces.Add(new TraceGeste("demande", $"l'édition « {e.Titre.Split('\n')[0].TrimEnd('\r')} »", cle, "a cree", null, new { Etat = e.Rpt, Lignes = e.Lignes.Length }));
        }
        var lignes = r.Editions.Sum(e => e.Lignes.Length);
        return new IssueGeste.Fait($"{c.Volet} du {c.Du.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} au {c.Au.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} : " +
                                   $"{lignes} ligne{(lignes > 1 ? "s" : "")}, {editions.Count} état{(editions.Count > 1 ? "s" : "")} placé{(editions.Count > 1 ? "s" : "")} dans la file des éditions.",
            [.. traces], [.. cles]) { Editions = [.. editions] };
    }
}

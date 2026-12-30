using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES PROCÉDURES COLLECTIVES, LES PRÉVENTIONS ET LEURS DÉPÔTS pour l'interconnexion des juridictions (lot 18 du plan-30d57fd7) : EdiINTERJCTProcedureEdiSortant, EdiINTERJCTPreventionEdiSortant,
// EdiINTERJCTDepotPCEdiSortant et EdiINTERJCTDepotPRVEdiSortant. Une procédure et une prévention se disent pareil, à leurs organes et à leurs dates près : une seule écriture, deux familles.
//
// CE QUI REMPLACE LE DÉCLENCHEUR : dans RIG v2, T_PROCEDURE_COLLECTIVE_TOP_EXPERIAN remet la procédure à envoyer à chaque modification. La base V3 n'a pas de déclencheur : une procédure modifiée après son
// dernier envoi (ModifieeLe, que chaque écran de procédure pose) est à renvoyer, comme le fait déjà InfogreffeKbis.cs.
// ============================================================
public static partial class InterJuridictions
{
    /// <summary>Où une famille se lit : sa table et ses colonnes (chacune sous le même nom pour les deux familles), le lien de ses événements, celui de ses enfants encore dans v2 (« ETJCM_ID_PRCLL »), et les
    /// organes qu'elle transmet, dans l'ordre.</summary>
    private sealed record Famille(string Table, string Prefixe, string Evenement, SourceDeFamille Source, string Type, string[] Juges, string[] Mandataires, string[] Intervenants);

    /// <summary>Les noms SQL d'une famille, « p » étant sa table.</summary>
    private sealed record SourceDeFamille(string Id, string Colonnes, string Dossier, string NonInscrit, string Identite, string Adresse, string Envoyee, string EnvoyeeLe);

    private static readonly Famille Procedures = new("pcol.ProcedureCollective", "PRCLL", "IdProcedure", new("Id",
        """
        p.NumeroProcedure AS Numero, p.NomAffaire, p.Solution, p.DateSolution, p.SecondeSolution, p.DateSecondeSolution, p.MotifCloture, p.DateCloture, p.DateCessationPaiements, p.DateOuverture, p.DateSauvegarde,
               p.DateSortieCrise, p.DateRetablissementProfessionnel, p.RegimeProcedure, p.EstNonDiffusable, CASE WHEN p.IdDossier IS NULL THEN 1 ELSE 0 END AS EstSansDebiteur
        """,
        EcransGeneres.DebiteurPc.Dossier("p"), EcransGeneres.DebiteurPc.NonInscrit("p"), "p.IdIdentite", "p.IdAdresse", "EstEnvoyeeExperian", "EnvoyeeExperianLe"), "J", ["JCT", "JCS", "JC"], ["LQJ LIQ", "MDJ", "RDC", "CEP", "ADJ", "COP", "MJ"],
        ["CTRL", "EXP", "HUI", "SYN", "JENQ", "SENQ", "EXPD", "CI"]);

    private static readonly Famille Preventions = new("v2.PREVENTION", "PREVE", "IdPrevention", new("PREVE_ID_PREVE",
        """
        p.PREVE_NUM_PRV AS Numero, p.PREVE_NOM_AFFAIRE AS NomAffaire, p.PREVE_CODE_SOLUTION AS Solution, p.PREVE_DATE_SOLUTION AS DateSolution, p.PREVE_CODE_CLOTURE AS MotifCloture,
               p.PREVE_DATE_CLOTURE AS DateCloture, p.PREVE_DATE_CESS_PAIEMENT AS DateCessationPaiements, CASE WHEN p.PREVE_ID_DSRCS IS NULL AND p.PREVE_ID_NINSC IS NULL THEN 1 ELSE 0 END AS EstSansDebiteur
        """,
        "p.PREVE_ID_DSRCS", "p.PREVE_ID_NINSC", "p.PREVE_ID_RPRTR", "p.PREVE_ID_ADRBS", "PREVE_TOP_EXPERIAN", "PREVE_DATE_EXPERIAN"), "W", ["JCP"], ["CON", "MAH"], []);

    /// <summary>EdiINTERJCTProcedureEdiSortant._ProcedureAExtraire, et celles modifiées depuis leur envoi.</summary>
    internal const string ProceduresAEnvoyer = """
        SELECT Id FROM pcol.ProcedureCollective WHERE EstExterieure = 0 AND (EstEnvoyeeExperian = 0 OR ModifieeLe > EnvoyeeExperianLe)
          AND COALESCE(DateSortieCrise, DateRetablissementProfessionnel, DateSauvegarde, DateOuverture) <= @jour ORDER BY Id
        """;

    /// <summary>EdiINTERJCTPreventionEdiSortant._PreventionAExtraire.</summary>
    internal const string PreventionsAEnvoyer = "SELECT PREVE_ID_PREVE AS Id FROM v2.PREVENTION WHERE COALESCE(PREVE_DATE_OUVERTURE, PREVE_DATE_SOLUTION) <= @jour AND PREVE_TOP_EXPERIAN = 0 ORDER BY PREVE_ID_PREVE";

    private const string DepotAEnvoyer = """
        SELECT o.DPTPC_ID_DPTPC AS Id FROM v2.DEPOT_PC AS o JOIN pcol.Evenement AS e ON e.Id = o.DPTPC_ID_EVNPR
        WHERE o.DPTPC_CATEGORIE_DEPOT IS NOT NULL AND o.DPTPC_NUM_DEPOT IS NOT NULL AND o.DPTPC_DATE <= @jour AND o.DPTPC_TOP_EXPERIAN = 0
        """;

    /// <summary>EdiINTERJCTDepotPCEdiSortant._DepotPcAExtraire : un dépôt attend que sa procédure soit partie une fois.</summary>
    internal const string DepotsAEnvoyer = DepotAEnvoyer + """
         AND EXISTS (SELECT * FROM pcol.ProcedureCollective AS p WHERE p.Id = e.IdProcedure AND p.NumeroProcedure IS NOT NULL AND p.EnvoyeeExperianLe IS NOT NULL) ORDER BY o.DPTPC_ID_DPTPC
        """;

    /// <summary>EdiINTERJCTDepotPRVEdiSortant._DepotPrvAExtraire.</summary>
    internal const string DepotsDePreventionAEnvoyer = DepotAEnvoyer + """
         AND EXISTS (SELECT * FROM v2.PREVENTION WHERE PREVE_ID_PREVE = e.IdPrevention AND PREVE_NUM_PRV IS NOT NULL AND PREVE_DATE_EXPERIAN IS NOT NULL) ORDER BY o.DPTPC_ID_DPTPC
        """;

    /// <summary>Le débiteur : son affaire, son dossier, son non-inscrit ou son entreprise déclarée, et l'adresse de la procédure.</summary>
    private static string LireDebiteur(Famille f, string id) => $"""
        SELECT {f.Source.Colonnes}, d.Id AS IdDossier, d.Siren AS SirenDossier, d.NumeroGestion, n.Numero AS NumeroNonInscrit, n.Siren AS SirenNonInscrit, r.SirenDeclare, j.Code AS Forme, h.CodeInfogreffe AS FormePartenaire,
               {ColonnesAdresse}
        FROM {f.Table} AS p LEFT JOIN rcs.Dossier AS d ON d.Id = {f.Source.Dossier} LEFT JOIN rcs.InscritMoral AS m ON m.IdDossier = d.Id LEFT JOIN rcs.NonInscrit AS n ON n.Id = {f.Source.NonInscrit}
             LEFT JOIN rcs.Identite AS r ON r.Id = {f.Source.Identite} CROSS APPLY (SELECT CASE WHEN d.Id IS NULL THEN n.FormeJuridique ELSE m.FormeJuridique END AS Code) AS j
             LEFT JOIN ref.FormeJuridique AS h ON h.Code = j.Code LEFT JOIN rcs.Adresse AS a ON a.Id = {f.Source.Adresse} {JointuresAdresse}
        WHERE p.{f.Source.Id} = {id};
        """;

    /// <summary>Les organes rendent tous les mêmes colonnes : leur fonction, qui ils sont, où les joindre. Un juge porte son numéro ; un mandataire ou un intervenant met son prénom dans le complément du nom.</summary>
    private static string LireAffaireSuivie(Famille f) => $"""
        {LireDebiteur(f, "@id")}

        SELECT x.ETJCM_FONCTION_PC AS Fonction, x.ETJCM_ID_JUG AS IdJuge, u.JUG_CIVILITE AS Civilite, u.JUG_NOM AS Nom, u.JUG_PRENOM AS Prenom, u.JUG_TELEPHONE AS Telephone, u.JUG_ADRESSE_MAIL AS Courriel, {ColonnesAdresse}
        FROM v2.ETRE_JUGE_COMM AS x JOIN v2.JUGE AS u ON u.JUG_ID_JUG = x.ETJCM_ID_JUG LEFT JOIN rcs.Adresse AS a ON a.Id = u.JUG_ID_ADRBS {JointuresAdresse}
        WHERE x.ETJCM_ID_{f.Prefixe} = @id AND ISNULL(x.ETJCM_FIN_MISSION, 0) = 0 ORDER BY x.ETJCM_NUM_ORDRE, x.ETJCM_ID_ETJCM;

        SELECT x.GRRPC_FONCTION_PC AS Fonction, u.MNDPC_CIVILITE AS Civilite, u.MNDPC_NOM AS Nom, u.MNDPC_COMPLEMENT_NOM AS Prenom, u.MNDPC_TELEPHONE AS Telephone, u.MNDPC_ADRESSE_MAIL AS Courriel,
               c.EstToujoursPersonnePhysique AS EstPP, {ColonnesAdresse}
        FROM v2.GERER_PC AS x JOIN v2.MANDATAIRE_PC AS u ON u.MNDPC_ID_MNDPC = x.GRRPC_ID_MNDPC LEFT JOIN ref.Civilite AS c ON c.Code = u.MNDPC_CIVILITE LEFT JOIN rcs.Adresse AS a ON a.Id = u.MNDPC_ID_ADRBS {JointuresAdresse}
        WHERE x.GRRPC_ID_{f.Prefixe} = @id AND ISNULL(x.GRRPC_FIN_MISSION, 0) = 0 ORDER BY x.GRRPC_FONCTION_PC DESC, x.GRRPC_NUM_ORDRE, x.GRRPC_ID_GRRPC;

        SELECT u.INTRP_FONCTION_PC AS Fonction, u.INTRP_CIVILITE AS Civilite, u.INTRP_NOM AS Nom, u.INTRP_COMPLEMENT_NOM AS Prenom, u.INTRP_TELEPHONE AS Telephone, u.INTRP_ADRESSE_MAIL AS Courriel,
               c.EstToujoursPersonnePhysique AS EstPP, {ColonnesAdresse}
        FROM v2.INTERVENANT_PC AS u LEFT JOIN ref.Civilite AS c ON c.Code = u.INTRP_CIVILITE LEFT JOIN rcs.Adresse AS a ON a.Id = u.INTRP_ID_ADRBS {JointuresAdresse}
        WHERE u.INTRP_ID_PRCLL = {(f.Intervenants.Length > 0 ? "@id" : "NULL")} ORDER BY u.INTRP_NUM_ORDRE, u.INTRP_ID_INTRP;

        SELECT u.ERGPC_ROLE_ENTOURAGE AS Fonction, u.ERGPC_CIVILITE AS Civilite, CASE WHEN c.EstToujoursPersonnePhysique = 1 THEN ISNULL(NULLIF(u.ERGPC_NOM_USAGE, ''), u.ERGPC_PATRONYME) ELSE u.ERGPC_DENOMINATION END AS Nom,
               u.ERGPC_PRENOMS AS Prenom, u.ERGPC_TELEPHONE AS Telephone, u.ERGPC_ADRESSE_MAIL AS Courriel, c.EstToujoursPersonnePhysique AS EstPP, {ColonnesAdresse}
        FROM v2.ENTOURAGE_PC AS u LEFT JOIN ref.Civilite AS c ON c.Code = u.ERGPC_CIVILITE LEFT JOIN rcs.Adresse AS a ON a.Id = u.ERGPC_ID_ADRBS {JointuresAdresse}
        WHERE u.ERGPC_ID_{f.Prefixe} = @id ORDER BY u.ERGPC_NUM_ORDRE, u.ERGPC_ID_ERGPC;

        SELECT TOP (1) ETBPC_CODE_NAF AS Naf, ETBPC_ACTIVITE AS Activite FROM v2.ETABLISSEMENT_PC WHERE ETBPC_ID_{f.Prefixe} = @id AND ETBPC_TYPE_ADRESSE <> '' ORDER BY ETBPC_NUM_ORDRE, ETBPC_ID_ETBPC;

        SELECT TOP (1) CHFPC_CHIFFRE_AFFAIRE AS ChiffreAffaires, CHFPC_SALARIES_OUVERTURE AS Salaries FROM v2.CHIFFRES_PC WHERE CHFPC_ID_{f.Prefixe} = @id ORDER BY CHFPC_ID_CHFFP DESC;

        SELECT TOP (1) INSTN_DATE_ENROLEMENT AS Enrolement, INSTN_CODE_ACTE_PROCE AS Acte, INSTN_NUM_ROLE AS Role FROM v2.INSTANCE WHERE INSTN_ID_{f.Prefixe} = @id ORDER BY INSTN_DATE_ENROLEMENT, INSTN_ID_INSTN;
        """;

    // L'ordre des événements d'un même jour est celui que RIG v2 refait à chaque lecture (ListeEvenementsProcedures) : l'échéance, puis l'ancien numéro. Le plus grand d'abord ; son annonce la plus récente d'abord.
    private static readonly string LireProcedure = LireAffaireSuivie(Procedures) + """


        SELECT e.DateEvenement AS Date, e.DatePact AS PoursuiteJusquAu, b.BDCCR_TYPE_BODACC AS Type, b.BDCCR_DATE_PUBLICITE AS Parution, b.BDCCR_NUMERO_ANNONCE AS Annonce
        FROM pcol.Evenement AS e JOIN v2.BODACC AS b ON b.BDCCR_ID_EVNPR = e.Id
        WHERE e.IdProcedure = @id AND e.EstSurvenu = 1
        ORDER BY COALESCE(e.DateMaximale, e.DateMinimale, e.DateFixe) DESC, e.NumeroOrdre DESC, e.Id DESC, b.BDCCR_DATE_PUBLICITE DESC, b.BDCCR_ID_BDCRC;

        SELECT TypeEvenement AS Code, MAX(COALESCE(DateMaximale, DateMinimale, DateFixe)) AS Echeance FROM pcol.Evenement
        WHERE IdProcedure = @id AND EstSurvenu = 0 AND EstDelaiExpire = 0 AND TypeEvenement IN ('1RJFINPO', '4CLO') GROUP BY TypeEvenement;

        SELECT ELMAC_DATE_LIMITE AS Limite FROM v2.ELEMENT_ACTIF WHERE ELMAC_ID_PRCLL = @id AND ELMAC_DATE_LIMITE IS NOT NULL ORDER BY ELMAC_DATE_LIMITE;
        """;

    private static readonly string LirePrevention = LireAffaireSuivie(Preventions);

    /// <summary>EdiINTERJCTProcedureEdiSortant.ExtraireRig.</summary>
    internal static async Task<Extrait> ProcedureAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct)
    {
        var lu = await LireAsync(cn, LireProcedure, ct, ("@id", id));
        var (p, t) = (lu[0].Single(), new Travail(greffe, maintenant));
        return Suivie(t, Procedures, id, lu, jaf => jaf["JAF_NON_REVELABLE_ON"] = Oui(p.B("EstNonDiffusable")), jdb =>
        {
            DatesDeProcedure(t, p, jdb, lu[8]);
            foreach (var (code, champ) in new[] { ("1RJFINPO", "JDB_FIN_PERIODE_OBS_D"), ("4CLO", "JDB_LJ_CLO_D") }) jdb[champ] = Jour(lu[9].FirstOrDefault(e => e.T("Code") == code)?.D("Echeance"));
            if (lu[7].FirstOrDefault() is { } premiere) jdb["JDB_ORG_JAF_NO"] = premiere.T("Role");
            if (lu[10].Count > 0) jdb["JDB_DEPOT_OFFRES_LIMITE_D"] = Jour(lu[10][0].D("Limite"));
            if (lu[10].Count > 1) jdb["JDB_DEPOT_OFFRES_NOUV_LIMITE_D"] = Jour(lu[10][^1].D("Limite"));
            jdb["JDB_AJ_LIQUID_ON"] = Oui(p.T("Solution").StartsWith("LIJI", StringComparison.OrdinalIgnoreCase) && lu[2].Any(m => m.T("Fonction") == "ADJ"));
            (jdb["JDB_CH_CONS_PCL_NO"], jdb["JDB_PLAN_DUREE_TXT"]) = ("", "");
        });
    }

    /// <summary>EdiINTERJCTPreventionEdiSortant.ExtraireRig : une prévention n'est jamais révélée au public.</summary>
    internal static async Task<Extrait> PreventionAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct)
    {
        var lu = await LireAsync(cn, LirePrevention, ct, ("@id", id));
        var (p, t) = (lu[0].Single(), new Travail(greffe, maintenant));
        return Suivie(t, Preventions, id, lu, jaf => jaf["JAF_NON_REVELABLE_ON"] = "1", jdb =>
        {
            var (solution, le) = (p.T("Solution"), p.D("DateSolution"));
            if (le is not null && solution.Length > 0 && !t.AVenir(le))
            {
                if (solution == "MA") (jdb["JDB_FP_C"], jdb["JDB_MADHOC_D"]) = ("MAH", Jour(le));
                else if (solution is "CON" or "MACO") (jdb["JDB_FP_C"], jdb["JDB_CONCILIATION_D"]) = ("CONC", Jour(le));
                jdb["JDB_FDE_C"] = "P2";
            }
            if (p.T("MotifCloture").Length > 0 && p.D("DateCloture") is { } fin && !t.AVenir(fin)) (jdb["JDB_PREV_CLO_D"], jdb["JDB_FDE_C"]) = (Jour(fin), "P1");
            if (lu[7].FirstOrDefault() is { } premiere) jdb["JDB_ORG_JAF_PREV_NO"] = premiere.T("Role");
        });
    }

    private static Extrait Suivie(Travail t, Famille f, int id, List<List<Rangee>> lu, Action<Fiche> completerAffaire, Action<Fiche> completerDebiteur)
    {
        var p = lu[0].Single();
        var numero = p.T("Numero");
        Ordre Marquer(bool envoyee, DateTime? le) => new($"UPDATE {f.Table} SET {f.Source.Envoyee} = @top, {f.Source.EnvoyeeLe} = @le WHERE {f.Source.Id} = @id", ("@top", envoyee), ("@le", le), ("@id", id));
        if (p.N("EstSansDebiteur") == 1)
            return new Extrait(id, null, "", [Marquer(true, null)], [$"{numero} n'est liée ni à un dossier RCS ni à un non-inscrit : elle ne part pas, à corriger au greffe."]);

        var jaf = t.Ajouter("jaf", "JAF", numero);
        if (lu[7].FirstOrDefault() is { } premiere)
        {
            (jaf["JAF_SAISINE_D"], jaf["JAF_MS_C"]) = (Jour(premiere.D("Enrolement") ?? DateAbsente), premiere.T("Acte"));
            t.Employer("CODE_ACTE_PROCE", premiere.T("Acte"));
        }
        jaf["JAF_TA_C"] = f.Type;
        jaf["JAF_PO_C"] = p.T("MotifCloture").Length == 0 || t.AVenir(p.D("DateCloture")) ? "ENCOURS" : "TERMJUG";
        jaf.Numero("JAF_AU_NUM_C_ENROL", 0);
        jaf["JAF_GREFFE_D"] = Jour(t.Maintenant);
        completerAffaire(jaf);

        Organes(t, numero, f, lu);

        var jpa = Debiteur(t, numero, f, p);
        (jpa["JPA_CI_C"], jpa["JPA_PRENOM"]) = ("", "");
        if (lu[5].FirstOrDefault() is { } etablissement)
        {
            if (etablissement.T("Naf") is { Length: 5 } naf) (jpa["JPA_AE_DI_NUME"], jpa["JPA_AE_FA_CHRONO"], jpa["JPA_AE_DERPOS"]) = (naf[..2], naf[2..3], naf[3..]);
            jpa["JPA_ACTIVITE"] = etablissement.T("Activite");
        }

        var jdb = t.Ajouter("jdb", "JDB", numero);
        (jdb["JDB_QP_C"], jdb["JDB_PA_NO"]) = ("DF", "1");
        if (lu[6].FirstOrDefault() is { } chiffres)
        {
            // Le montant est en milliers ; RIG v2 l'écrit comme un poste français, virgule comprise, et sans zéros de fin avant de le multiplier.
            if (chiffres.M("ChiffreAffaires") is { } ca) jdb["JDB_CA"] = (decimal.FromOACurrency(decimal.ToOACurrency(ca)) * 1000).ToString(CultureInfo.GetCultureInfo("fr-FR"));
            if (chiffres.N("Salaries") is { } salaries) jdb.Numero("JDB_NB_SALARIES", salaries);
        }
        jdb["JDB_CESSATION_D"] = Jour(p.D("DateCessationPaiements"));
        completerDebiteur(jdb);

        t.Marques.Add(Marquer(t.Envoyee, t.Maintenant));
        return new Extrait(id, t.Document(), numero, t.Marques, t.Signalements);
    }

    /// <summary>DBDateTime.Valeur d'une date absente : elle part telle quelle là où RIG v2 ne regarde pas si elle l'est.</summary>
    private static readonly DateTime DateAbsente = new(1800, 1, 1);

    /// <summary>Fonctions.tableFonctionJ10 : ce que le partenaire appelle chaque organe.</summary>
    private static string Organe(string fonction) => fonction switch
    {
        "JCT" => "JC", "JC" => "JCO", "LQJ" => "LIQ", "RDC" => "RC", "ADJ" => "ADM", "MDJ" => "MJ", "COP" or "HUI" => "CJU", "CON" => "COC", "MAH" => "AH", "MJ" => "MAN", "SENQ" => "SYE", "CTRL" => "CL", "AF" => "ASF",
        "RSAL" or "DELP" => "RS", "JENQ" => "JEQ", "EXPD" => "EXP", "FP" => "FDP", _ => fonction,
    };

    /// <summary>JOP : les juges, les mandataires, les intervenants puis l'entourage, numérotés par fonction ; et les représentants des salariés, seuls à partir en JIN.</summary>
    private static void Organes(Travail t, string numero, Famille f, List<List<Rangee>> lu)
    {
        void Bloc(string[] fonctions, List<Rangee> organes, bool nomEnUnSeulTexte = true)
        {
            // Les commissaires de justice viennent de deux blocs : le second continue la numérotation du premier.
            var dejaCommissaires = t.Blocs.GetValueOrDefault("jop")?.Count(j => j["JOP_QI_C"] == "CJU") ?? 0;
            foreach (var fonction in fonctions)
                foreach (var (o, rang) in organes.Where(o => fonction.Split(' ').Contains(o.T("Fonction"))).Select((o, i) => (o, i + 1)))
                {
                    var jop = t.Ajouter("jop", "JOP", numero);
                    jop["JOP_QI_C"] = Organe(o.T("Fonction"));
                    jop.Numero("JOP_NO", jop["JOP_QI_C"] == "CJU" ? rang + dejaCommissaires : rang);
                    if (o.Colonne("IdJuge") is int juge) (jop["JOP_NOM_RS"], jop["JOP_PRENOM"], jop["JOP_JPE_CHRONO"]) = (o.T("Nom"), o.T("Prenom"), t.Personne('2', juge));
                    else if (o.B("EstPP")) (jop["JOP_NOM_RS"], jop["JOP_PRENOM"]) = (o.T("Nom"), o.T("Prenom"));
                    else jop["JOP_NOM_RS"] = nomEnUnSeulTexte ? $"{o.T("Nom").Trim()} {o.T("Prenom").Trim()}".Trim() : o.T("Nom");
                    (jop["JOP_JCI_C"], jop["JOP_TEL"], jop["JOP_EMAIL"]) = (Civilite(o.T("Civilite")), o.T("Telephone"), o.T("Courriel"));
                    Adresse(jop, o);
                }
        }
        Bloc(f.Juges, lu[1]);
        Bloc(f.Mandataires, lu[2]);
        Bloc(f.Intervenants, lu[3]);
        Bloc(["AF", "FP"], lu[4], nomEnUnSeulTexte: false);

        foreach (var (o, rang) in lu[4].Where(o => o.T("Fonction") is "RSAL" or "DELP").Select((o, i) => (o, i + 1)))
        {
            var jin = t.Ajouter("jin", "JIN", numero);
            (jin["JIN_QP_C"], jin["JIN_PA_NO"], jin["JIN_QI_C"]) = ("DF", "1", Organe(o.T("Fonction")));
            jin.Numero("JIN_NO", rang);
            if (o.B("EstPP")) (jin["JIN_NOM_RS"], jin["JIN_PRENOM"]) = (NomDe(o.T("Civilite"), o.T("Nom")), o.T("Prenom"));
            else jin["JIN_NOM_RS"] = o.T("Nom");
            Adresse(jin, o);
        }
    }

    [GeneratedRegex("([0-9]*)([A-Z]*)([0-9]*)")]
    private static partial Regex NumeroDeGestion();

    [GeneratedRegex("([0-9]*)(NI)([0-9]*)")]
    private static partial Regex NumeroDeNonInscrit();

    /// <summary>JPA : le débiteur, toujours défendeur ; son numéro au registre en trois morceaux (« F » pour un non-inscrit), rien avant 1953.</summary>
    private static Fiche Debiteur(Travail t, string numero, Famille f, Rangee p)
    {
        var jpa = t.Ajouter("jpa", "JPA", numero);
        (jpa["JPA_QP_C"], jpa["JPA_NO"], jpa["JPA_NOM_RS"], jpa["JPA_RCS_GR_NUME"]) = ("DF", "1", p.T("NomAffaire"), t.Greffe);
        var siren = new[] { p.T("SirenDossier"), p.T("SirenNonInscrit"), p.T("SirenDeclare") }.FirstOrDefault(s => s.Length > 0) ?? "";
        jpa["JPA_RCS_SIREN"] = siren.All(char.IsDigit) ? siren : "";
        var inscrit = !p.Vide("IdDossier");
        var n = inscrit ? NumeroDeGestion().Match(p.T("NumeroGestion")) : NumeroDeNonInscrit().Match(p.T("NumeroNonInscrit"));
        if (n.Success && int.TryParse(n.Groups[1].Value, CultureInfo.InvariantCulture, out var annee) && annee >= 1953 && !(inscrit && n.Groups[2].Value == "NI"))
        {
            (jpa["JPA_RCS_MIL"], jpa["JPA_RCS_ST_C"]) = (n.Groups[1].Value, inscrit ? n.Groups[2].Value : "F");
            jpa.Numero("JPA_RCS_CHRONO", int.TryParse(n.Groups[3].Value, CultureInfo.InvariantCulture, out var chrono) ? chrono : 0);
        }
        jpa["JPA_FO_JU_C"] = Forme(t, p.T("Forme"), p.T("FormePartenaire"));
        Adresse(jpa, p);
        return jpa;
    }

    /// <summary>
    /// RemplissageJDB_DateEtEP : la vie de la procédure, de l'ouverture à la clôture, chaque jugement avec son annonce au BODACC (celle d'un type attendu, liée à un événement du même jour). Le dernier événement est
    /// le plus récent ; à date égale, une première solution passe devant, une seconde non.
    /// </summary>
    private static void DatesDeProcedure(Travail t, Rangee p, Fiche jdb, List<Rangee> annonces)
    {
        var dernier = new DateTime(1900, 1, 1);
        var simplifiee = p.T("RegimeProcedure") is "5" or "7" or "8";

        Rangee? Annonce(DateTime date, params string[] types) => annonces.FirstOrDefault(a => a.D("Date") == date && types.Contains(a.T("Type")));
        void Parution(Rangee? annonce, string champ)
        {
            if (annonce is not null) (jdb[$"JDB_BOD_{champ}_D"], jdb[$"JDB_BOD_{champ}_NO"]) = (Jour(annonce.D("Parution")), annonce.N("Annonce")?.ToString(CultureInfo.InvariantCulture) ?? "");
        }
        void Evenement(DateTime date, string code) => (dernier, jdb["JDB_FDE_C"]) = (date, code);
        void EvenementDeSolution(DateTime date, bool seconde, string code)
        {
            if (dernier < date || dernier == date && !seconde) Evenement(date, code);
        }
        Rangee? Ouverture(DateTime date, string famille, string code, params string[] types)
        {
            (jdb["JDB_FP_C"], jdb["JDB_JGT_OUV_D"]) = (famille, Jour(date));
            var annonce = Annonce(date, types);
            Parution(annonce, "JGT_OUV");
            Evenement(date, code);
            return annonce;
        }
        // La solution qui commence ainsi, première ou seconde : sa date, si elle est rendue. Un code sans date est signalé au greffe, comme le courriel de RIG v2 à la hotline.
        (string Code, DateTime Date, bool Seconde)? Solution(string debut)
        {
            foreach (var (solution, rendueLe, seconde) in new[] { ("Solution", "DateSolution", false), ("SecondeSolution", "DateSecondeSolution", true) })
            {
                var code = p.T(solution);
                if (!code.StartsWith(debut, StringComparison.Ordinal)) continue;
                if (p.D(rendueLe) is { } date) return t.AVenir(date) ? null : (code, date, seconde);
                t.Signalements.Add($"la procédure {p.T("Numero")} a une solution {code} sans date.");
                return null;
            }
            return null;
        }

        if (p.D("DateSauvegarde") is { } sauvegarde && !t.AVenir(sauvegarde)) Ouverture(sauvegarde, "SAUV", "A7", "P0003", "P0062");
        if (p.D("DateSortieCrise") is { } sortie && !t.AVenir(sortie)) Ouverture(sortie, "SCRISE", "AH", "P0082");
        if (p.D("DateRetablissementProfessionnel") is { } retablissement && !t.AVenir(retablissement)) Ouverture(retablissement, "RETAB", "AF");
        if (p.D("DateOuverture") is { } ouverture && !t.AVenir(ouverture) && !new[] { "Solution", "SecondeSolution" }.Any(c => p.T(c).StartsWith("LIJI", StringComparison.Ordinal)))
        {
            if (p.Vide("DateSauvegarde"))
            {
                if (Ouverture(ouverture, "RJ", "A1", "P0014", "P0060")?.T("Type") == "P0060") jdb["JDB_FSO_TY_JU_C"] = "RP";
            }
            else
            {
                jdb["JDB_CONV_SAUV_RJ_D"] = Jour(ouverture);
                Evenement(ouverture, "A1");
            }
        }

        void Simplifiee(DateTime date, Rangee annonce)
        {
            if (!simplifiee) return;
            jdb["JDB_LJS_D"] = Jour(date);
            Parution(annonce, "LJS");
        }
        var codeLiquidation = simplifiee ? "AA" : "A2";
        if (Solution("LIJI") is { } immediate)
        {
            (jdb["JDB_FP_C"], jdb["JDB_JGT_OUV_D"]) = (simplifiee && !immediate.Code.StartsWith("LIJIR", StringComparison.Ordinal) ? "LJS" : "LJ", Jour(immediate.Date));
            EvenementDeSolution(immediate.Date, immediate.Seconde, codeLiquidation);
            if (Annonce(immediate.Date, "P0023", "P0019", "P0022", "P0013", "P0070") is { } annonce)
            {
                jdb["JDB_POURSUITE_LJ_D"] = Jour(annonce.D("PoursuiteJusquAu"));
                Parution(annonce, "JGT_OUV");
                Simplifiee(immediate.Date, annonce);
                if (annonce.T("Type") != "P0023") jdb["JDB_FSO_TY_JU_C"] = "RP";
            }
        }
        if (Solution("LJ") is { } conversion)
        {
            jdb["JDB_CONV_LJ_D"] = Jour(conversion.Date);
            if (Annonce(conversion.Date, "P0005", "P0016", "P0065") is { } annonce)
            {
                Parution(annonce, "CONV_LJ");
                Simplifiee(conversion.Date, annonce);
            }
            EvenementDeSolution(conversion.Date, conversion.Seconde, codeLiquidation);
        }
        void Plan(string debut, string champ, string code, params string[] types)
        {
            if (Solution(debut) is not { } plan) return;
            jdb[$"JDB_{champ}_D"] = Jour(plan.Date);
            Parution(Annonce(plan.Date, types), champ);
            EvenementDeSolution(plan.Date, plan.Seconde, code);
        }
        Plan("PLSAU", "PSAUV", "A8", "P0011", "P0068");
        if (Solution("PLTSC") is { } crise)
        {
            // Les deux dates sont croisées dans le format du partenaire : le plan dans BOD_PSCRISEV_D, sa parution dans PSCRISE_D.
            jdb["JDB_BOD_PSCRISEV_D"] = Jour(crise.Date);
            if (Annonce(crise.Date, "P0083") is { } annonce) (jdb["JDB_PSCRISE_D"], jdb["JDB_BOD_PSCRIS_NO"]) = (Jour(annonce.D("Parution")), annonce.N("Annonce")?.ToString(CultureInfo.InvariantCulture) ?? "");
            EvenementDeSolution(crise.Date, crise.Seconde, "AI");
        }
        Plan("CS", "PCES", "A4", "P0018");
        Plan("CT", (p.D("DateSauvegarde") ?? p.D("DateOuverture") ?? DateAbsente) <= new DateTime(2006, 1, 1) ? "PCONT" : "PRED", "A9", "P0020");

        if (p.T("MotifCloture") is not { Length: > 0 } cloture || p.D("DateCloture") is not { } fin || t.AVenir(fin)) return;
        jdb["JDB_CLOT_D"] = Jour(fin);
        if (cloture.StartsWith("CIA", StringComparison.Ordinal)) jdb["JDB_CLOT_TYPE"] = "1";
        else if (cloture.StartsWith("CEP", StringComparison.Ordinal)) jdb["JDB_CLOT_TYPE"] = "2";
        Parution(Annonce(fin, "P0006", "P0010", "P0017", "P0026", "P0027", "P0041", "P0042", "P0057", "P0066", "P0067", "P0079"), "CLOT");
        Evenement(fin, "A5");
    }

    // ------------------------------------------------------------ les dépôts

    private static string LireDepot(Famille f) => $"""
        SELECT o.DPTPC_NUM_DEPOT AS Numero, o.DPTPC_DATE AS Date, o.DPTPC_CATEGORIE_DEPOT AS Categorie, e.Auteur, e.APieceNumerisee AS EstNumerise, e.TypeDeposant,
               e.NomDeposant AS NomDeposant, q.Civilite, q.Nom, q.Prenom, c.LibelleAbrege AS CiviliteAbregee
        FROM v2.DEPOT_PC AS o JOIN pcol.Evenement AS e ON e.Id = o.DPTPC_ID_EVNPR
             OUTER APPLY (SELECT JUG_CIVILITE AS Civilite, JUG_NOM AS Nom, JUG_PRENOM AS Prenom FROM v2.JUGE WHERE e.TypeDeposant = 'JUGE' AND JUG_ID_JUG = e.IdDeposant
                          UNION ALL SELECT MNDTR_CIVILITE, MNDTR_NOM, NULL FROM v2.MANDATAIRE WHERE e.TypeDeposant = 'MANDATAIRE' AND MNDTR_ID_MNDTR = e.IdDeposant
                          UNION ALL SELECT MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM FROM v2.MANDATAIRE_PC WHERE e.TypeDeposant IN ('MANDATAIRE_PC', 'ADMINISTRATEUR') AND MNDPC_ID_MNDPC = e.IdDeposant) AS q
             LEFT JOIN ref.Civilite AS c ON c.Code = q.Civilite
        WHERE o.DPTPC_ID_DPTPC = @id;

        {LireDebiteur(f, $"(SELECT e.{f.Evenement} FROM v2.DEPOT_PC AS o JOIN pcol.Evenement AS e ON e.Id = o.DPTPC_ID_EVNPR WHERE o.DPTPC_ID_DPTPC = @id)")}
        """;

    private static readonly string LireDepotDeProcedure = LireDepot(Procedures), LireDepotDePrevention = LireDepot(Preventions);

    /// <summary>EdiINTERJCTDepotPCEdiSortant.ExtraireRig.</summary>
    internal static Task<Extrait> DepotAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct) => DeposerAsync(cn, Procedures, LireDepotDeProcedure, "D", "DEPOT", greffe, id, maintenant, ct);

    /// <summary>EdiINTERJCTDepotPRVEdiSortant.ExtraireRig.</summary>
    internal static Task<Extrait> DepotDePreventionAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct)
        => DeposerAsync(cn, Preventions, LireDepotDePrevention, "V", "DEPOTPR", greffe, id, maintenant, ct);

    /// <summary>Un dépôt part comme une affaire jugée le jour où il est fait : le déposant demandeur, le débiteur défendeur.</summary>
    private static async Task<Extrait> DeposerAsync(SqlConnection cn, Famille f, string sql, string type, string position, string greffe, int id, DateTime maintenant, CancellationToken ct)
    {
        var lu = await LireAsync(cn, sql, ct, ("@id", id));
        var (o, p, t) = (lu[0].Single(), lu[1].Single(), new Travail(greffe, maintenant));
        var (numero, jour) = (o.T("Numero"), Jour(o.D("Date")));

        var jaf = t.Ajouter("jaf", "JAF", numero);
        (jaf["JAF_SAISINE_D"], jaf["JAF_NA_C"], jaf["JAF_TA_C"]) = (jour, "DEP_" + o.T("Categorie"), type);
        t.Employer("CATEGORIE_DEPOT", o.T("Categorie"));
        jaf.Numero("JAF_AU_NUM_C_ENROL", 0);
        (jaf["JAF_TOP_JUGEMENT"], jaf["JAF_JUGEMENT_D"], jaf["JAF_PO_C"], jaf["JAF_GREFFE_D"], jaf["JAF_NON_REVELABLE_ON"]) = ("1", jour, position, Jour(maintenant), "0");
        jaf["JAF_NO_FF"] = p.T("Numero");

        var deposant = t.Ajouter("jpa", "JPA", numero);
        (deposant["JPA_QP_C"], deposant["JPA_NO"]) = ("DE", "1");
        deposant["JPA_NOM_RS"] = jaf["JAF_NOM_DE"] = (o.B("EstNumerise") ? DeposantNumerise(o) : o.T("Auteur")) is { Length: > 0 } nom ? nom : "Inconnu";
        jaf["JAF_NOM_DF"] = Debiteur(t, numero, f, p)["JPA_NOM_RS"];

        var jhi = t.Ajouter("jhi", "JHI", numero);
        (jhi["JHI_D"], jhi["JHI_TOP_NUMERISE"]) = (jour, "0");
        foreach (var (champ, valeur) in new[] { ("JHI_NO", 1), ("JHI_AU_NUM_C", -1), ("JHI_AU_NUM_C_ENROL", -1) }) jhi.Numero(champ, valeur);

        t.Marques.Add(new("UPDATE v2.DEPOT_PC SET DPTPC_TOP_EXPERIAN = @top, DPTPC_DATE_EXPERIAN = @le WHERE DPTPC_ID_DPTPC = @id", ("@top", t.Envoyee), ("@le", maintenant), ("@id", id)));
        return new Extrait(id, t.Document(), $"{numero} ({p.T("Numero")})", t.Marques, t.Signalements);
    }

    /// <summary>EvenementProcedure.NomDeposantGed : celui qui a déposé la pièce numérisée ; un juge est civil par son abrégé, un mandataire par son code.</summary>
    private static string DeposantNumerise(Rangee o)
    {
        if (o.T("TypeDeposant") == "AUTRE") return o.T("NomDeposant");
        if (o.Vide("Nom")) return "";
        var sansCivilite = (o.T("TypeDeposant") == "JUGE" ? o.T("CiviliteAbregee") : o.T("Civilite")) is "PM" or "ND";
        return $"{(sansCivilite ? "" : o.T("CiviliteAbregee") + " ")}{o.T("Nom")} {o.T("Prenom")}".Trim();
    }
}

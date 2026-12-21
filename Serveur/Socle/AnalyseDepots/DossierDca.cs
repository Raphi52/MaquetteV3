using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// CE QUE DIT LA BASE pour UN flux DEMAT_DCA, assemble en LECTURE SEULE : la ligne v2.DEMAT_DCA (ce que le flux declare, ses fichiers,
/// son JSON INPI DMTDCA_XMLT), sa demande (v2.DEMANDE), le dossier RCS (rec.DossierRcs, rec.Entreprise, v2.INSCRIT_PM, v2.CAPITAL,
/// v2.ACTIVITE), ses dirigeants (v2.DIRIGEANT) et ses exercices (v2.EXERCICE et le dernier depot de chacun, v2.DEPOT_RCS).
///
/// Les requetes reprennent celles qui lisent deja ces tables, sans en inventer :
///   - le flux et sa demande : la jointure de EcrivainComptesAnnuels.DematAsync (EcrivainComptesAnnuels.cs:1055-1070 : v2.DEMANDE JOIN
///     v2.DEMAT_DCA ON DMTDCA_ID_DMND = DMND_ID_DMND), ici par l'identifiant du flux ; l'INPI = DMTDCA_DEPOT_EMETTEUR « INPI »
///     (DematDCA.IsInpi) ; « m.* » plutot qu'une liste : une colonne absente d'une base de greffe plus ancienne est vide (Rangee) ;
///   - le dossier : la requete de LectureDossier.cs (inscrit PM, capital, activite, forme), le dossier par son id, sinon par son numero,
///     sinon le DERNIER de ce SIREN (MetierTypeNumeros « Siren=LAST », EcrivainComptesAnnuels.ParSirenAsync) ;
///   - les dirigeants : les jointures de LectureExtraitKbis.RequeteDirigeants (dirigeants non supprimes, dans l'ordre de RIG v2) ;
///   - les exercices : ceux du geste (EcrivainComptesAnnuels.cs « Les exercices du dossier ») et le dernier depot DCA / DCACO de chacun
///     (EcrivainComptesAnnuels.DernierDepotAsync), HORS le depot fait par ce flux lui-meme (DPTRC_ID_DMTDCA) : un flux deja valide ne se
///     compte pas comme un depot anterieur de son propre exercice ; et HORS les depots dates APRES l'arrivee du flux (DMTDCA_DATE_CREATION,
///     lot 8) : un depot posterieur n'en fait pas un doublon -- c'est l'autre qui le serait. Mesure : flux 89201 de RIG_DEV, bloque a tort
///     en dca-1.1.0 par un depot du 03/12/2026 que seule la copie V3 de dev porte, un mois apres l'arrivee du flux ;
///   - le greffe de la base (lot 10, verification_greffe) : la requete de LectureExtraitKbis.RequeteGreffe (ref.InformationGreffe, le ressort) ; le
///     siege du dossier, l'etablissement SPM ou HRM vivant de TablesExtrait.Siege (DossierRCS.cs:909) ;
///   - les relances pour non-depot de chaque exercice (lot 10, verification_frais_dca) : sa diligence (EXRCC_ID_DLGRC, v2.DILIGENCE_RCS) et
///     ses relances (v2.RELANCE_RCS, l'injonction IDCA porte son instance, v2.INSTANCE), comme Exercice.DiligenceRcs de RIG v2
///     (RigMetier\Depot\Exercice.cs:219-231) ; les articles RCSDCA* factures par la demande du flux (v2.ARTICLE_UTILISE, ARTUT_NUM_DEMANDE) ;
///     le reglage SDCA_FACTURER_RELANCE du greffe (Exercice.cs:339 ; soc.Reglage en V3, PARAMETRAGE dans RIG v2).
/// Toutes passent par LectureV2 (ExigerLecture refuse tout ordre qui ecrit) ; <see cref="Requetes"/> les expose au banc, qui le verifie.
///
/// Le meme enregistrement se lit d'un JSON (dossiers d'essai du banc tests/AnalyseDcaCheck/Dossiers) : proprietes init, sans constructeur.
/// </summary>
public sealed record DossierDca
{
    public required FluxDca Flux { get; init; }
    public FluxInpi Inpi { get; init; } = FluxInpi.Absent("pas de JSON INPI dans le flux (DMTDCA_XMLT vide)");
    public DemandeDca? Demande { get; init; }
    public DossierRcsDca? Dossier { get; init; }
    public IReadOnlyList<DirigeantDca> Dirigeants { get; init; } = [];
    public IReadOnlyList<ExerciceDca> Exercices { get; init; } = [];
    /// <summary>Le greffe de la base qui recoit le flux : son ressort (ref.InformationGreffe.CodeGreffePourAdresse) et sa ville. Null : non lu.</summary>
    public GreffeDca? Greffe { get; init; }
    /// <summary>Le reglage SDCA_FACTURER_RELANCE du greffe (« 1 » : les relances pour non-depot sont facturees au depot, Exercice.cs:339-340) :
    /// sa valeur, ou null s'il n'existe pas. <see cref="ReglageIllisible"/> non nul : il n'a pas pu etre lu, et pourquoi.</summary>
    public string? FacturerRelances { get; init; }
    public string? ReglageIllisible { get; init; }

    /// <summary>
    /// La date de cloture du depot et d'ou elle vient : DMTDCA_DATE_CLOTURE si la ligne du flux la porte -- RIG v2 ne la pose que pour les
    /// anciens flux XBRL (EdiDematDCA\DematDCADemande.cs:128), jamais pour un flux INPI ou CREFO (FluxGeneriqueDca._CreerInpiDematDca,
    /// :697-730 ; flux 89220 de la copie de dev : colonne vide) --, sinon le JSON INPI (comptesAnnuels.dateCloture, puis
    /// dateFinExerciceComptable) : le meme repli que RIG v2 (PROC_DCA.cs:1687-1688, « if (dateCloture == null) dateCloture =
    /// FluxDca.dateCloture »). Une methode et non une propriete : elle ne se serialise pas avec le dossier.
    /// </summary>
    public (DateTime? Date, Source Source) Cloture()
    {
        if (Flux.DateCloture is { } flux) return (flux.Date, Source.DeChamp(ChampFlux("DMTDCA_DATE_CLOTURE")));
        if (Inpi.Lu && Inpi.DateCloture is { } c) return (c.Date, Source.DeChamp(ChampInpi("annualAccount.content.comptesAnnuels.dateCloture")));
        if (Inpi.Lu && Inpi.DateFin is { } f) return (f.Date, Source.DeChamp(ChampInpi("annualAccount.content.comptesAnnuels.dateFinExerciceComptable")));
        return (null, Source.DeChamp(ChampFlux("DMTDCA_DATE_CLOTURE")));
    }

    /// <summary>Le nom complet d'une colonne du flux, pour une preuve : « v2.DEMAT_DCA.DMTDCA_CODE_IDENTIFIANT (flux 89220) ».</summary>
    public string ChampFlux(string colonne) => $"v2.DEMAT_DCA.{colonne} (flux {Flux.IdFlux})";

    /// <summary>Un champ du JSON INPI du flux, pour une preuve.</summary>
    public string ChampInpi(string chemin) => $"JSON INPI du flux {Flux.IdFlux} (v2.DEMAT_DCA.DMTDCA_XMLT) : {chemin}";

    /// <summary>Un champ du dossier RCS, pour une preuve : « v2.INSCRIT_PM.INSPM_EXPIRATION_PM (dossier 2019B00123) ».</summary>
    public string ChampDossier(string champ) => $"{champ} (dossier {Dossier?.NumeroGestion ?? "introuvable"})";

    // ------------------------------------------------------------------------------------------------------------------------------
    // LA LECTURE EN BASE
    // ------------------------------------------------------------------------------------------------------------------------------

    private const string RequeteFlux = """
        SELECT m.*, d.DMND_ID_DMND, d.DMND_CODE_PROSS, d.DMND_ETAT_DEMANDE, d.DMND_ID_DSRCS, d.DMND_NOM, d.DMND_NUM_DEMANDE
        FROM v2.DEMAT_DCA AS m LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = m.DMTDCA_ID_DMND
        WHERE m.DMTDCA_ID_DMTDCA = @flux
        """;

    /// <summary>Le greffe de la base : son ressort et sa ville (LectureExtraitKbis.RequeteGreffe).</summary>
    private const string RequeteGreffe = """
        SELECT TOP (1) i.CodeGreffePourAdresse AS Ressort, g.Ville AS Ville
        FROM ref.InformationGreffe AS i LEFT JOIN ref.Greffe AS g ON g.Code = i.CodeGreffePourAdresse
        """;

    /// <summary>La diligence pour non-depot de chaque exercice du dossier (EXRCC_ID_DLGRC) et ses relances, dans leur ordre (RLCRC_NUM_ORDRE) ;
    /// l'injonction de deposer (IDCA) porte son instance et son numero de role.</summary>
    private const string RequeteRelances = """
        SELECT x.EXRCC_ID_EXRCC, g.DLGRC_ID_DLGRC, g.DLGRC_NATURE_DILIGENCE, g.DLGRC_ETAT_DILIGENCE, g.DLGRC_ETAT_RELANCE, g.DLGRC_DATE_REGULARISATION,
               r.RLCRC_ID_RLCRC, r.RLCRC_NUM_ORDRE, r.RLCRC_DATE_RELANCE, r.RLCRC_TYPE_RELANCE, CONVERT(bit, ISNULL(r.RLCRC_FACTURE, 0)) AS Facturee,
               r.RLCRC_ID_INSTN, i.INSTN_NUM_ROLE
        FROM v2.EXERCICE AS x
        JOIN v2.DILIGENCE_RCS AS g ON g.DLGRC_ID_DLGRC = x.EXRCC_ID_DLGRC
        LEFT JOIN v2.RELANCE_RCS AS r ON r.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
        LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = r.RLCRC_ID_INSTN
        WHERE x.EXRCC_ID_DSRCS = @dossier
        ORDER BY x.EXRCC_ID_EXRCC, r.RLCRC_NUM_ORDRE, r.RLCRC_ID_RLCRC
        """;

    /// <summary>Les articles de relance (RCSDCA1, 26-RCSDCA2...) factures par la demande du flux : facturees a sa validation, ces relances
    /// etaient dues a son arrivee (ULT_DCARLCFACT.cs:50-57 marque facturee la relance de l'article RCSDCA facture).</summary>
    private const string RequeteArticlesRelance = """
        SELECT u.ARTUT_CODE_ARTICLE FROM v2.ARTICLE_UTILISE AS u WHERE u.ARTUT_NUM_DEMANDE = @demande AND u.ARTUT_CODE_ARTICLE LIKE '%RCSDCA%'
        """;

    /// <summary>Le reglage SDCA_FACTURER_RELANCE : soc.Reglage dans une base V3 (le PARAMETRAGE de RIG v2 y est repris, RepriseReglages.cs:63),
    /// PARAMETRAGE dans une base RIG v2.</summary>
    private static string RequeteReglage(SchemaDca schema) => schema == SchemaDca.V3
        ? "SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = @code"
        : "SELECT TOP (1) PARAM_VALEUR AS Valeur FROM dbo.PARAMETRAGE WHERE PARAM_CODE = @code";

    public const string ReglageFacturerRelances = "SDCA_FACTURER_RELANCE";

    private static readonly string RequeteDossier = $"""
        SELECT TOP (1) s.Id, s.NumeroGestion, s.TypeRcs, s.Siren, s.DateImmatriculation, s.DateRadiation,
               {LecteurKbisInterne.Designation} AS NomEntreprise, e.CodeNaf AS NafEntreprise,
               COALESCE(NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique) AS CodeForme, fj.LibelleEcran AS Forme,
               pm.INSPM_ID_INSPM, pm.INSPM_DENOMINATION_USAGE, pm.INSPM_DENOMINATION_STATUT, pm.INSPM_EXPIRATION_PM, pm.INSPM_ABSENCE_DUREE,
               pm.INSPM_CLOTURE_STATUTAIRE, pm.INSPM_ASSOCIE_UNIQUE, pm.INSPM_DENOMINATION_USAGE_ANC, pm.INSPM_SIGLE, pm.INSPM_NOM_COMMERCIAL, cp.CPTL_MONTANT, cp.CPTL_VARIABLE, mo.LibelleMajuscule AS Monnaie,
               ac.ACTVT_ACTIVITE_DECLAREE, ac.ACTVT_CODE_NAF, sg.SiegeType, sg.SiegeGreffe, sg.SiegeVille, sg.SiegeDebut, pr.PrincipalType, pr.PrincipalGreffe
        FROM rec.DossierRcs AS s
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        OUTER APPLY (SELECT TOP (1) p.* FROM v2.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.Id ORDER BY p.INSPM_ID_INSPM DESC) AS pm
        OUTER APPLY (SELECT TOP (1) c.* FROM v2.CAPITAL AS c WHERE c.CPTL_ID_INSPM = pm.INSPM_ID_INSPM ORDER BY c.CPTL_DATE_EFFET DESC, c.CPTL_ID_CPTL DESC) AS cp
        OUTER APPLY (SELECT TOP (1) t.* FROM v2.ACTIVITE AS t WHERE t.ACTVT_ID_DSRCS = s.Id ORDER BY t.ACTVT_ID_ACTVT) AS ac
        OUTER APPLY (SELECT TOP (1) et.ETBLS_TYPE_ADRESSE AS SiegeType, et.ETBLS_CODE_GREFFE AS SiegeGreffe, gs.Ville AS SiegeVille,
                            et.ETBLS_DATE_DEBUT AS SiegeDebut
                     FROM v2.ETABLISSEMENT AS et LEFT JOIN ref.Greffe AS gs ON gs.Code = et.ETBLS_CODE_GREFFE
                     WHERE et.ETBLS_ID_DSRCS = s.Id AND ISNULL(et.ETBLS_SUPPRIME, 0) = 0 AND et.ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM')
                     ORDER BY et.ETBLS_ID_ETBLS) AS sg
        OUTER APPLY (SELECT TOP (1) ep.ETBLS_TYPE_ADRESSE AS PrincipalType, ep.ETBLS_CODE_GREFFE AS PrincipalGreffe
                     FROM v2.ETABLISSEMENT AS ep
                     WHERE ep.ETBLS_ID_DSRCS = s.Id AND ISNULL(ep.ETBLS_SUPPRIME, 0) = 0 AND ep.ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA', 'EC')
                     ORDER BY CASE ep.ETBLS_TYPE_ADRESSE WHEN 'EC' THEN 2 ELSE 1 END, ep.ETBLS_NUM_ORDRE, ep.ETBLS_ID_ETBLS) AS pr
        LEFT JOIN ref.Monnaie AS mo ON mo.Code = cp.CPTL_MONNAIE
        LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = COALESCE(NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique)
        WHERE /*critere*/
        ORDER BY s.Id DESC
        """;

    private const string ParId = "s.Id = @cle", ParNumero = "s.NumeroGestion = @cle", ParSiren = "REPLACE(s.Siren, ' ', '') = @cle";

    private const string RequeteDirigeants = """
        SELECT d.DRGNT_ID_DRGNT, d.DRGNT_NUM_ORDRE, fct.R_FONCTIONDI_DEVELOPPE_EDIT AS Fonction, pp.DRGPP_PATRONYME AS Patronyme,
               pp.DRGPP_NOM_USAGE AS NomUsage, pp.DRGPP_PRENOMS_ETAT_CIVIL AS Prenoms, pm.DRGPM_DENOMINATION_USAGE AS Denomination
        FROM v2.DIRIGEANT AS d
        LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = d.DRGNT_ID_DRGNT
        LEFT JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = d.DRGNT_ID_DRGNT
        LEFT JOIN v2.FONCTION_DIRIGEANT AS fct ON fct.R_FONCTIONDI_VALEUR = d.DRGNT_FONCTION_DIRIGEANT
        WHERE d.DRGNT_ID_DSRCS = @dossier AND d.DRGNT_SUPPRIME = 0
        ORDER BY d.DRGNT_NUM_ORDRE, d.DRGNT_ID_DRGNT
        """;

    private const string RequeteExercices = """
        SELECT e.EXRCC_ID_EXRCC, e.EXRCC_DATE_CLOTURE, CONVERT(bit, ISNULL(e.EXRCC_DEPOSE, 0)) AS Depose, e.EXRCC_TYPE_EXERCICE,
               e.EXRCC_DUREE_EXERCICE, dp.DPTRC_NUM_DEPOT, dp.DPTRC_DATE, dp.Confidentiel, dp.Resultat, dp.Evenement
        FROM v2.EXERCICE AS e
        OUTER APPLY (SELECT TOP (1) p.DPTRC_NUM_DEPOT, p.DPTRC_DATE,
                            CONVERT(bit, ISNULL(p.DPTRC_DIFFUSABILITE_CONFIDENTIELLE, 0)) AS Confidentiel,
                            CONVERT(bit, ISNULL(p.DPTRC_RESULTAT_CONFIDENTIEL, 0)) AS Resultat, ev.EVNRC_CODE_EVENEMENT_RCS AS Evenement
                     FROM v2.DEPOT_RCS AS p
                     JOIN rec.ActionRegistre AS a ON a.IdDepot = p.DPTRC_ID_DPTRC
                     JOIN v2.EVENEMENT_RCS AS ev ON ev.EVNRC_ID_ACTRC = a.Id AND ev.EVNRC_CODE_EVENEMENT_RCS IN ('DCA', 'DCACO')
                     WHERE p.DPTRC_ID_EXRCC = e.EXRCC_ID_EXRCC AND ISNULL(p.DPTRC_ID_DMTDCA, 0) <> @flux
                       AND (@arrivee IS NULL OR p.DPTRC_DATE <= @arrivee)
                     ORDER BY p.DPTRC_DATE DESC, p.DPTRC_ID_DPTRC DESC) AS dp
        WHERE e.EXRCC_ID_DSRCS = @dossier
        ORDER BY e.EXRCC_DATE_CLOTURE, e.EXRCC_ID_EXRCC
        """;

    /// <summary>Les trois tables V3 que lit la requete du dossier et des exercices, et ce qu'elles sont dans une base RIG v2 : leur table
    /// d'origine sous les noms de colonnes que leur donne la recopie (Serveur/Recopie/FichesV3.cs : fiches DOSSIER_RCS et ENTREPRISE de
    /// REC-012, ACTION_RCS de REC-015), seulement les colonnes lues ici.</summary>
    private static readonly (string V3, string RigV2)[] TablesV3 =
    [
        ("rec.DossierRcs AS s", "(SELECT DSSRC_ID_DSRCS AS Id, DSSRC_ID_RPRTR AS IdEntreprise, DSSRC_TYPE_RCS AS TypeRcs, DSSRC_NUM_GESTION AS NumeroGestion, " +
                                "DSSRC_SIREN AS Siren, DSSRC_DATE_IMMAT AS DateImmatriculation, DSSRC_DATE_RADIATION AS DateRadiation FROM dbo.DOSSIER_RCS) AS s"),
        ("rec.Entreprise AS e", "(SELECT ENTRP_ID_RPRTR AS Id, ENTRP_DESIGNATION AS Denomination, ENTRP_PATRONYME AS Patronyme, ENTRP_PRENOM AS Prenom, " +
                                "ENTRP_CODE_NAF AS CodeNaf, ENTRP_FORME_JURIDIQUE_UTI AS FormeJuridique FROM dbo.ENTREPRISE) AS e"),
        ("rec.ActionRegistre AS a", "(SELECT ACTRC_ID_ACTRC AS Id, ACTRC_ID_DPTRC AS IdDepot FROM dbo.ACTION_RCS) AS a"),
    ];

    /// <summary>
    /// La requete <paramref name="requete"/> (ecrite pour une base V3) telle qu'elle part dans le schema <paramref name="schema"/> : pour
    /// une base RIG v2, les tables v2.* sont les dbo.* de meme nom, les tables V3 leurs tables d'origine (<see cref="TablesV3"/>), et les
    /// tables du domaine des referentiels (ref.*, lot 4 du plan-ed72ac5b) leur table V2 sous les noms V3 (<see cref="Referentiels.Table.SourceV2"/>).
    /// Leve si une table V3 reste sans equivalent : une requete ajoutee ici sans sa table d'origine ne part pas dans RIG v2 a moitie traduite.
    /// </summary>
    internal static string Sql(string requete, SchemaDca schema)
    {
        if (schema == SchemaDca.V3) return requete;
        var s = TablesV3.Aggregate(requete, (q, t) => q.Replace(t.V3, t.RigV2, StringComparison.Ordinal));
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\bref\.(\w+)",
            m => Referentiels.DeV3(m.Groups[1].Value) is { } t ? $"({t.SourceV2})" : m.Value).Replace("v2.", "dbo.", StringComparison.Ordinal);
        return s.Contains("rec.", StringComparison.Ordinal) || System.Text.RegularExpressions.Regex.IsMatch(s, @"\bref\.")
            ? throw new InvalidOperationException($"DossierDca : une table V3 (rec.*, ref.*) n'a pas d'équivalent dans une base RIG v2 (TablesV3, Referentiels) :\n{s}")
            : s;
    }

    private static IEnumerable<string> RequetesV3 =>
        [RequeteFlux, .. new[] { ParId, ParNumero, ParSiren }.Select(c => RequeteDossier.Replace("/*critere*/", c)), RequeteDirigeants, RequeteExercices,
         RequeteGreffe, RequeteRelances, RequeteArticlesRelance];

    /// <summary>Toutes les requetes de la lecture, telles qu'elles partent dans les deux schemas : le banc verifie que chacune est une
    /// lecture pure.</summary>
    public static IReadOnlyList<string> Requetes { get; } =
        [.. RequetesV3, RequeteReglage(SchemaDca.V3), .. RequetesV3.Select(q => Sql(q, SchemaDca.RigV2)), RequeteReglage(SchemaDca.RigV2)];

    /// <summary>
    /// Le flux <paramref name="idFlux"/> de la base du greffe <paramref name="baseGreffe"/> -- une base V3 (rec.* et les tables v2.*), ou,
    /// avec <paramref name="schema"/> = <see cref="SchemaDca.RigV2"/>, une base RIG v2 (tables dbo.*). Null si aucune ligne DEMAT_DCA ne
    /// porte cet identifiant (cadrage : « flux introuvable »). Une erreur SQL remonte telle quelle : le moteur la rend en « analyse
    /// impossible : raison ».
    /// </summary>
    public static async Task<DossierDca?> LireAsync(SqlConnection baseGreffe, int idFlux, CancellationToken ct, SchemaDca schema = SchemaDca.V3)
    {
        Task<List<Rangee>> Lire(string requete, params SqlParameter[] p) => Rangee.ToutesAsync(baseGreffe, Sql(requete, schema), ct, p);
        if ((await Lire(RequeteFlux, new SqlParameter("@flux", idFlux))).FirstOrDefault() is not { } f) return null;
        var flux = FluxDca.De(f);
        var demande = f.N("DMND_ID_DMND") is { } idDemande
            ? new DemandeDca { Id = idDemande, CodeProcessus = f.T("DMND_CODE_PROSS"), Etat = f.T("DMND_ETAT_DEMANDE"), IdDossier = f.N("DMND_ID_DSRCS"), Nom = f.T("DMND_NOM"),
                               Numero = f.T("DMND_NUM_DEMANDE") }
            : null;
        var greffe = (await Lire(RequeteGreffe)).FirstOrDefault() is { } g && g.T("Ressort").Length > 0 ? new GreffeDca { Code = g.T("Ressort"), Ville = g.T("Ville") } : null;
        // Le reglage : une base sans soc.Reglage (ni PARAMETRAGE) le rend illisible, pas l'analyse impossible (erreur SQL 208, objet inconnu).
        string? facturer = null, reglageIllisible = null;
        try
        {
            facturer = (await Rangee.ToutesAsync(baseGreffe, RequeteReglage(schema), ct, new SqlParameter("@code", ReglageFacturerRelances))).FirstOrDefault()?.T("Valeur");
        }
        catch (SqlException ex) when (ex.Number == 208)
        {
            reglageIllisible = $"réglage {ReglageFacturerRelances} illisible : {ex.Message}";
        }

        // Le dossier : celui de la demande, sinon le numero du flux, sinon le dernier de son SIREN.
        Rangee? d = null;
        foreach (var (critere, cle) in new (string, object?)[] { (ParId, demande?.IdDossier), (ParNumero, Vide(flux.NumeroGestion)), (ParSiren, Vide(flux.Siren)) })
        {
            if (cle is null) continue;
            d = (await Lire(RequeteDossier.Replace("/*critere*/", critere), new SqlParameter("@cle", cle))).FirstOrDefault();
            if (d is not null) break;
        }
        var dossier = d is null ? null : DossierRcsDca.De(d);
        var dirigeants = new List<DirigeantDca>();
        var exercices = new List<ExerciceDca>();
        if (dossier is not null)
        {
            foreach (var r in await Lire(RequeteDirigeants, new SqlParameter("@dossier", dossier.Id)))
            {
                var pm = r.T("Denomination");
                var famille = r.T("NomUsage") is { Length: > 0 } u ? u : r.T("Patronyme");
                dirigeants.Add(pm.Length > 0
                    ? new DirigeantDca { Nom = pm, Fonction = r.T("Fonction"), PersonneMorale = true }
                    : new DirigeantDca { Nom = $"{famille} {r.T("Prenoms")}".Trim(), Fonction = r.T("Fonction"), NomDeFamille = famille, Prenoms = r.T("Prenoms") });
            }
            // Les relances de chaque exercice, et celles que la demande du flux a facturees (article RCSDCA<rang>).
            var factures = demande?.Numero is { Length: > 0 } numero
                ? (await Lire(RequeteArticlesRelance, new SqlParameter("@demande", numero))).Select(r => r.T("ARTUT_CODE_ARTICLE")).ToList()
                : [];
            var diligences = (await Lire(RequeteRelances, new SqlParameter("@dossier", dossier.Id)))
                .GroupBy(r => r.N("EXRCC_ID_EXRCC") ?? 0)
                .ToDictionary(x => x.Key, x => DiligenceDca.De([.. x], factures));
            var arrivee = new SqlParameter("@arrivee", System.Data.SqlDbType.DateTime) { Value = (object?)flux.DateCreation ?? DBNull.Value };
            foreach (var r in await Lire(RequeteExercices, new SqlParameter("@dossier", dossier.Id), new SqlParameter("@flux", idFlux), arrivee))
                exercices.Add(new ExerciceDca
                {
                    Id = r.N("EXRCC_ID_EXRCC") ?? 0, DateCloture = r.D("EXRCC_DATE_CLOTURE")?.Date, Depose = r.B("Depose"), Type = r.T("EXRCC_TYPE_EXERCICE"),
                    DureeMois = r.N("EXRCC_DUREE_EXERCICE"),
                    AutreDepot = r.T("DPTRC_NUM_DEPOT") is { Length: > 0 } num
                        ? new DepotExercice { Numero = num, Date = r.D("DPTRC_DATE"), Confidentiel = r.B("Confidentiel"), ResultatConfidentiel = r.B("Resultat"), Evenement = r.T("Evenement") }
                        : null,
                    Diligence = diligences.GetValueOrDefault(r.N("EXRCC_ID_EXRCC") ?? 0),
                });
        }
        return new DossierDca
        {
            Flux = flux, Inpi = FluxInpi.Lire(f.T("DMTDCA_XMLT")), Demande = demande, Dossier = dossier, Dirigeants = dirigeants, Exercices = exercices,
            Greffe = greffe, FacturerRelances = facturer, ReglageIllisible = reglageIllisible,
        };
    }

    private static string? Vide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Replace(" ", "", StringComparison.Ordinal);
}

/// <summary>
/// OU <see cref="DossierDca.LireAsync"/> LIT (le reglage de schema). <see cref="V3"/> : la base V3 d'un greffe -- rec.* et les tables de
/// RIG v2 sous le schema v2 --, le cas du serveur. <see cref="RigV2"/> : une base RIG v2 elle-meme (RIG_DEV, tables dbo.*), pour le banc de
/// fiabilite qui mesure le moteur sur des depots que la copie V3 de dev n'a pas (lot 8 du plan-d1e0a60a). Lecture seule dans les deux cas.
/// </summary>
public enum SchemaDca { V3, RigV2 }

/// <summary>Ce que la ligne v2.DEMAT_DCA declare (colonnes DMTDCA_*).</summary>
public sealed record FluxDca
{
    public int IdFlux { get; init; }
    public int? IdDemande { get; init; }
    /// <summary>DMTDCA_ORIGINE : INPI_DCA, CREFO_DCA, CREFO, DEMAT_DCA...</summary>
    public string Origine { get; init; } = "";
    /// <summary>DMTDCA_DEPOT_EMETTEUR : « INPI » pour un flux de l'INPI (DematDCA.IsInpi).</summary>
    public string Emetteur { get; init; } = "";
    /// <summary>DMTDCA_CODE_IDENTIFIANT : le SIREN declare par le flux.</summary>
    public string Siren { get; init; } = "";
    public string NumeroGestion { get; init; } = "";
    /// <summary>DMTDCA_RAISON_SOCIALE (50 caracteres au plus : RIG v2 la tronque, FluxGeneriqueDca.cs:707).</summary>
    public string RaisonSociale { get; init; } = "";
    public string FormeJuridique { get; init; } = "";
    /// <summary>DMTDCA_TYPE_COMPTE : « DCACO » pour des comptes consolides.</summary>
    public string TypeCompte { get; init; } = "";
    public string Millesime { get; init; } = "";
    /// <summary>DMTDCA_EXERCICE_DUREE, en mois.</summary>
    public int? DureeMois { get; init; }
    public DateTime? DateCloture { get; init; }
    public DateTime? DateCreation { get; init; }
    public bool Confidentialite { get; init; }
    public bool ResultatConfidentiel { get; init; }
    public bool PresentationSimplifiee { get; init; }
    public bool DispenseAnnexes { get; init; }
    /// <summary>Les fichiers que la ligne declare (DMTDCA_NOM_FICHIER*), colonne par colonne ; un nom vide n'y est pas.</summary>
    public IReadOnlyList<FichierDeclare> Fichiers { get; init; } = [];

    public bool Inpi => Emetteur.Trim().Equals("INPI", StringComparison.OrdinalIgnoreCase);

    internal static readonly string[] ColonnesFichiers =
        ["DMTDCA_NOM_FICHIER", "DMTDCA_NOM_FICHIER_DECLA_CONFI", "DMTDCA_NOM_FICHIER_RESULTAT_CONFI", "DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE",
         "DMTDCA_NOM_FICHIER_RAPPORT_CAC", "DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE"];

    internal static FluxDca De(Rangee f) => new()
    {
        IdFlux = f.N("DMTDCA_ID_DMTDCA") ?? 0, IdDemande = f.N("DMTDCA_ID_DMND"), Origine = f.T("DMTDCA_ORIGINE"), Emetteur = f.T("DMTDCA_DEPOT_EMETTEUR"),
        Siren = f.T("DMTDCA_CODE_IDENTIFIANT"), NumeroGestion = f.T("DMTDCA_NUM_GESTION"), RaisonSociale = f.T("DMTDCA_RAISON_SOCIALE"),
        FormeJuridique = f.T("DMTDCA_FORME_JURIDIQUE"), TypeCompte = f.T("DMTDCA_TYPE_COMPTE"), Millesime = f.T("DMTDCA_EXERCICE_MILLESIME"),
        DureeMois = f.N("DMTDCA_EXERCICE_DUREE"), DateCloture = f.D("DMTDCA_DATE_CLOTURE")?.Date, DateCreation = f.D("DMTDCA_DATE_CREATION"),
        Confidentialite = f.B("DMTDCA_CONFIDENTIALITE"), ResultatConfidentiel = f.B("DMTDCA_RESULTAT_CONFI"),
        PresentationSimplifiee = f.B("DMTDCA_PRESENTATION_SIMPLIFIEE"), DispenseAnnexes = f.B("DMTDCA_DISPENSE_ANNEXE"),
        Fichiers = [.. ColonnesFichiers.Where(c => f.T(c).Length > 0).Select(c => new FichierDeclare(c, f.T(c)))],
    };
}

/// <summary>Un fichier que la ligne v2.DEMAT_DCA declare : sa colonne et son nom.</summary>
public sealed record FichierDeclare(string Colonne, string Nom);

/// <summary>
/// Ce que le JSON INPI du flux declare (DMTDCA_XMLT : l'objet InpiDca.DcaInpi serialise en XML par AmiSerialisation, FluxGeneriqueDca.cs:725,
/// dont « JsonComplet » porte le JSON recu de l'INPI ; RigServiceWeb\InpiDca.Json.cs). <see cref="Lu"/> faux : pas de JSON INPI (flux CREFO,
/// colonne vide) ou illisible, <see cref="Raison"/> dit lequel.
/// </summary>
public sealed record FluxInpi
{
    public bool Lu { get; init; }
    public string? Raison { get; init; }
    public string Siren { get; init; } = "";
    /// <summary>annualAccount.companyName.</summary>
    public string Denomination { get; init; } = "";
    public DateTime? DateCloture { get; init; }
    public DateTime? DateDebut { get; init; }
    public DateTime? DateFin { get; init; }
    /// <summary>comptesAnnuels.niveauConfidentialite : 0 aucune, 1 comptes confidentiels (micro), 2 resultat confidentiel (petite),
    /// 3 presentation simplifiee (moyenne), 4 resultat et rapport du commissaire confidentiels (IADca.eNiveauConfidentialite ;
    /// FluxGeneriqueDca.cs:1368-1460).</summary>
    public int? NiveauConfidentialite { get; init; }
    public bool? BilanConfidentiel { get; init; }
    public bool? ResultatConfidentiel { get; init; }
    public bool? DepotSimplifie { get; init; }
    public int? NbSalaries { get; init; }
    public bool? InterventionCac { get; init; }
    public bool? ComptesConsolides { get; init; }
    public bool? DispenseAnnexes { get; init; }
    public bool? DepotRectificatif { get; init; }
    /// <summary>comptesAnnuels.nouveauDepot : le depot « annule et remplace » un depot de l'exercice. RIG v2 en fait son « redepose »
    /// (FluxGeneriqueDca.cs:989-990) et selectionne alors l'exercice deja depose sans alerte (PROC_DCA.cs:1690-1707).</summary>
    public bool? NouveauDepot { get; init; }
    /// <summary>comptesAnnuels.depotModeExpert, et les cases du mode expert (modeExpert.confidentialityStatement : comptes confidentiels,
    /// confidentialityIncomeStatement : compte de resultat confidentiel, depotSimplifie) : en mode expert, l'INPI n'envoie PAS compteBilan ni
    /// compteResultat -- 22 588 des 22 724 depots DCADEMAT tranches de RIG_DEV depuis 2025 (lot 8) --, les cases sont ici.</summary>
    public bool? ModeExpert { get; init; }
    public bool? ExpertBilanConfidentiel { get; init; }
    public bool? ExpertResultatConfidentiel { get; init; }
    public bool? ExpertDepotSimplifie { get; init; }
    /// <summary>Les paniers payes au guichet unique (annualAccount.carts : statut, total, date du paiement et lignes -- code du tarif, libelle,
    /// montant TTC, destinataire « G3801 » pour un greffe, « J0001 » pour l'INPI). Ce que le deposant a regle : le depot (AC102), les frais
    /// postaux (FP001), le BODACC (BO025), l'INPI (IN545) ; jamais une relance ni une injonction (flux 87942, 87967, 88054, 88681 de RIG_DEV).</summary>
    public IReadOnlyList<PaiementInpi> Paiements { get; init; } = [];

    public static FluxInpi Absent(string raison) => new() { Lu = false, Raison = raison };

    /// <summary>Lit DMTDCA_XMLT : le XML de DcaInpi (son JsonComplet s'il est rempli, sinon ses elements), ou un JSON brut.</summary>
    public static FluxInpi Lire(string? xmlt)
    {
        if (string.IsNullOrWhiteSpace(xmlt)) return Absent("pas de JSON INPI dans le flux (DMTDCA_XMLT vide : flux CREFO ou ancien)");
        try
        {
            var texte = xmlt.Trim();
            if (texte.StartsWith('<'))
            {
                var xml = XDocument.Parse(texte);
                var complet = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "JsonComplet")?.Value;
                if (!string.IsNullOrWhiteSpace(complet) && JsonNode.Parse(complet) is JsonObject j) return DeJson(j);
                var lu = De(chemin => Element(xml.Root, chemin));
                return lu.Lu ? lu with { Paiements = PaiementsXml(xml.Root) } : lu;
            }
            return JsonNode.Parse(texte) is JsonObject json ? DeJson(json) : Absent("DMTDCA_XMLT n'est ni du XML ni un objet JSON");
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or System.Text.Json.JsonException)
        {
            return Absent($"DMTDCA_XMLT illisible : {ex.Message}");
        }
    }

    /// <summary>L'objet du JSON INPI qui porte « annualAccount » (a la racine, ou plus bas).</summary>
    private static FluxInpi DeJson(JsonObject racine)
    {
        JsonNode? Chercher(JsonNode? n)
        {
            if (n is JsonObject o)
            {
                if (o["annualAccount"] is JsonObject) return o;
                foreach (var (_, v) in o) if (Chercher(v) is { } t) return t;
            }
            else if (n is JsonArray a) foreach (var v in a) if (Chercher(v) is { } t) return t;
            return null;
        }
        var porteur = Chercher(racine) ?? racine;
        var lu = De(chemin =>
        {
            JsonNode? n = porteur;
            foreach (var p in chemin.Split('.')) n = n is JsonObject o ? o[p] : null;
            return n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToJsonString()) : null;
        });
        return lu.Lu ? lu with { Paiements = PaiementsJson((porteur["annualAccount"] as JsonObject)?["carts"] as JsonArray) } : lu;
    }

    private static string? Valeur(JsonNode? n) => n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToJsonString()) : null;

    /// <summary>Un montant du guichet unique, en centimes (« 4477 ») : en euros.</summary>
    private static decimal? Centimes(string? s)
        => decimal.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c / 100m : null;

    private static List<PaiementInpi> PaiementsJson(JsonArray? carts)
        => carts is null ? [] : [.. carts.OfType<JsonObject>().Select(c => new PaiementInpi
        {
            Statut = Valeur(c["status"]) ?? "", Total = Centimes(Valeur(c["total"])), Le = Date(Valeur(c["paymentDate"])),
            Lignes = [.. (c["cartRates"] as JsonArray ?? []).OfType<JsonObject>().Select(r => new LignePaiement
            {
                Code = Valeur(r["rate"]?["code"]) ?? "", Libelle = Valeur(r["rate"]?["label"]) ?? "", Montant = Centimes(Valeur(r["amount"])) ?? 0m,
                Destinataire = Valeur(r["recipientCode"]) ?? "",
            })],
        })];

    private static List<PaiementInpi> PaiementsXml(XElement? racine)
    {
        static string? Fils(XElement? e, string nom) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == nom) is { HasElements: false } f ? f.Value : null;
        static XElement? Sous(XElement? e, string nom) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == nom);
        var carts = Sous(Sous(racine, "annualAccount"), "carts");
        return carts is null ? [] : [.. carts.Elements().Select(c => new PaiementInpi
        {
            Statut = Fils(c, "status") ?? "", Total = Centimes(Fils(c, "total")), Le = Date(Fils(c, "paymentDate")),
            Lignes = [.. (Sous(c, "cartRates")?.Elements() ?? []).Select(r => new LignePaiement
            {
                Code = Fils(Sous(r, "rate"), "code") ?? "", Libelle = Fils(Sous(r, "rate"), "label") ?? "", Montant = Centimes(Fils(r, "amount")) ?? 0m,
                Destinataire = Fils(r, "recipientCode") ?? "",
            })],
        })];
    }

    private static string? Element(XElement? racine, string chemin)
    {
        var e = racine;
        foreach (var p in chemin.Split('.')) e = e?.Elements().FirstOrDefault(x => x.Name.LocalName == p);
        return e is { HasElements: false } ? e.Value : null;
    }

    private static FluxInpi De(Func<string, string?> lire)
    {
        const string Ca = "annualAccount.content.comptesAnnuels.";
        string T(string c) => lire(c)?.Trim() ?? "";
        bool? B(string c) => lire(c)?.Trim().ToLowerInvariant() switch { "true" or "1" => true, "false" or "0" => false, _ => null };
        int? N(string c) => int.TryParse(lire(c), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
        DateTime? D(string c) => Date(lire(c));
        var siren = T("annualAccount.siren");
        if (siren.Length == 0 && T("annualAccount.companyName").Length == 0)
            return Absent("le JSON INPI du flux n'a pas de « annualAccount » (siren, companyName)");
        return new FluxInpi
        {
            Lu = true, Siren = siren, Denomination = T("annualAccount.companyName"),
            DateCloture = D(Ca + "dateCloture"), DateDebut = D(Ca + "dateDebutExerciceComptable"), DateFin = D(Ca + "dateFinExerciceComptable"),
            NiveauConfidentialite = N(Ca + "niveauConfidentialite"), BilanConfidentiel = B(Ca + "compteBilan.confidentiel"),
            ResultatConfidentiel = B(Ca + "compteResultat.confidentiel"), DepotSimplifie = B(Ca + "depotSimplifie"), NbSalaries = N(Ca + "nbSalarie"),
            InterventionCac = B(Ca + "interventionCAC"), ComptesConsolides = B(Ca + "comptesConsolides"), DispenseAnnexes = B(Ca + "dispenseDepotAnnexes"),
            DepotRectificatif = B(Ca + "modeExpert.depotRectificatif"), NouveauDepot = B(Ca + "nouveauDepot"), ModeExpert = B(Ca + "depotModeExpert"),
            ExpertBilanConfidentiel = B(Ca + "modeExpert.confidentialityStatement"), ExpertResultatConfidentiel = B(Ca + "modeExpert.confidentialityIncomeStatement"),
            ExpertDepotSimplifie = B(Ca + "modeExpert.depotSimplifie"),
        };
    }

    /// <summary>Une date du JSON INPI : « 2024-12-31 », « 2024-12-31T00:00:00 », ou « 31/12/2024 ».</summary>
    internal static DateTime? Date(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (DateTime.TryParseExact(s, ["yyyy-MM-dd", "dd/MM/yyyy", "yyyyMMdd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.Date;
        return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) ? d.Date : null;
    }
}

/// <summary>Un panier paye au guichet unique (annualAccount.carts du JSON INPI) : statut (« PAID »), total et date du paiement, lignes.</summary>
public sealed record PaiementInpi
{
    public string Statut { get; init; } = "";
    public decimal? Total { get; init; }
    public DateTime? Le { get; init; }
    public IReadOnlyList<LignePaiement> Lignes { get; init; } = [];
}

/// <summary>Une ligne d'un panier du guichet unique : le code du tarif (AC102, FP001...), son libelle, le montant TTC en euros, le destinataire
/// (« G3801 » le greffe 3801, « J0001 » l'INPI).</summary>
public sealed record LignePaiement
{
    public string Code { get; init; } = "";
    public string Libelle { get; init; } = "";
    public decimal Montant { get; init; }
    public string Destinataire { get; init; } = "";
}

/// <summary>La demande du flux (v2.DEMANDE) : son code processus (DCADEMAT), son etat (Q qualifiee, I interrompue, N reclamee, V validee...).</summary>
public sealed record DemandeDca
{
    public int Id { get; init; }
    public string CodeProcessus { get; init; } = "";
    public string Etat { get; init; } = "";
    public int? IdDossier { get; init; }
    public string Nom { get; init; } = "";
    /// <summary>DMND_NUM_DEMANDE : le numero sous lequel la demande est facturee (ARTICLE_UTILISE.ARTUT_NUM_DEMANDE).</summary>
    public string Numero { get; init; } = "";
}

/// <summary>Le greffe de la base qui recoit le flux : son code de ressort (ref.InformationGreffe.CodeGreffePourAdresse) et sa ville.</summary>
public sealed record GreffeDca
{
    public string Code { get; init; } = "";
    public string Ville { get; init; } = "";
}

/// <summary>Le dossier RCS du flux : identite, forme, duree, cloture statutaire, capital, activite.</summary>
public sealed record DossierRcsDca
{
    public int Id { get; init; }
    public string NumeroGestion { get; init; } = "";
    public string Siren { get; init; } = "";
    public string TypeRcs { get; init; } = "";
    /// <summary>INSPM_DENOMINATION_STATUT (la denomination sociale), sinon la designation (LecteurKbisInterne.Designation).</summary>
    public string Denomination { get; init; } = "";
    /// <summary>INSPM_DENOMINATION_USAGE.</summary>
    public string DenominationUsage { get; init; } = "";
    public string CodeForme { get; init; } = "";
    public string Forme { get; init; } = "";
    public DateTime? DateImmatriculation { get; init; }
    public DateTime? DateRadiation { get; init; }
    /// <summary>INSPM_EXPIRATION_PM : la date de fin de la societe.</summary>
    public DateTime? DateFinSociete { get; init; }
    /// <summary>INSPM_ABSENCE_DUREE.</summary>
    public bool SansDuree { get; init; }
    /// <summary>INSPM_CLOTURE_STATUTAIRE, « jjmm ».</summary>
    public string ClotureStatutaire { get; init; } = "";
    /// <summary>INSPM_ASSOCIE_UNIQUE : la societe n'a qu'un associe (EURL, SASU) ; ses comptes sont approuves par decision de l'associe
    /// unique (C. com. L.223-31, L.227-9), ce que lit le controle mention_associe_unique (QuestionsDca.cs).</summary>
    public bool AssocieUnique { get; init; }
    /// <summary>INSPM_DENOMINATION_USAGE_ANC : l'ancienne denomination (avant un changement inscrit). L'INPI peut encore porter l'ancienne
    /// (flux 66279, 68058, 70142 et 71466 de RIG_DEV, valides par le greffier) : verification_denomination l'accepte.</summary>
    public string DenominationAncienne { get; init; } = "";
    /// <summary>INSPM_SIGLE et INSPM_NOM_COMMERCIAL (comme LectureDossier.cs) : d'autres noms sous lesquels la societe se declare.</summary>
    public string Sigle { get; init; } = "";
    public string NomCommercial { get; init; } = "";
    public decimal? Capital { get; init; }
    public bool CapitalVariable { get; init; }
    public string Monnaie { get; init; } = "";
    /// <summary>ACTVT_ACTIVITE_DECLAREE (la premiere activite du dossier, comme LectureDossier.cs).</summary>
    public string Activite { get; init; } = "";
    /// <summary>ACTVT_CODE_NAF, sinon rec.Entreprise.CodeNaf.</summary>
    public string CodeNaf { get; init; } = "";
    /// <summary>Le siege inscrit : l'etablissement SPM (siege dans le ressort) ou HRM (siege hors ressort) vivant, comme TablesExtrait.Siege
    /// (DossierRCS.cs:909) : son type, le greffe de son ressort (ETBLS_CODE_GREFFE, « 9999 » = l'etranger) et la date de son inscription.
    /// <see cref="SiegeType"/> vide : aucun siege inscrit (personne physique).</summary>
    public string SiegeType { get; init; } = "";
    public string SiegeGreffe { get; init; } = "";
    public string SiegeVille { get; init; } = "";
    public DateTime? SiegeDebut { get; init; }
    /// <summary>Le premier etablissement principal vivant (EPP, EPM, ESM, APA, puis EC) et le greffe de son ressort : pour un dossier sans
    /// siege (personne physique, agent commercial), c'est lui qui rattache le dossier au greffe.</summary>
    public string PrincipalType { get; init; } = "";
    public string PrincipalGreffe { get; init; } = "";

    internal static DossierRcsDca De(Rangee d) => new()
    {
        Id = d.N("Id") ?? 0, NumeroGestion = d.T("NumeroGestion"), Siren = d.T("Siren").Replace(" ", "", StringComparison.Ordinal), TypeRcs = d.T("TypeRcs"),
        Denomination = d.T("INSPM_DENOMINATION_STATUT") is { Length: > 0 } statut ? statut : d.T("NomEntreprise"),
        DenominationUsage = d.T("INSPM_DENOMINATION_USAGE"), CodeForme = d.T("CodeForme"), Forme = d.T("Forme"),
        DateImmatriculation = d.D("DateImmatriculation")?.Date, DateRadiation = d.D("DateRadiation")?.Date, DateFinSociete = d.D("INSPM_EXPIRATION_PM")?.Date,
        SansDuree = d.B("INSPM_ABSENCE_DUREE"), ClotureStatutaire = d.T("INSPM_CLOTURE_STATUTAIRE"), AssocieUnique = d.B("INSPM_ASSOCIE_UNIQUE"),
        DenominationAncienne = d.T("INSPM_DENOMINATION_USAGE_ANC"), Sigle = d.T("INSPM_SIGLE"), NomCommercial = d.T("INSPM_NOM_COMMERCIAL"),
        Capital = d.M("CPTL_MONTANT"),
        CapitalVariable = d.B("CPTL_VARIABLE"), Monnaie = d.T("Monnaie"), Activite = d.T("ACTVT_ACTIVITE_DECLAREE"),
        CodeNaf = d.T("ACTVT_CODE_NAF") is { Length: > 0 } naf ? naf : d.T("NafEntreprise"),
        SiegeType = d.T("SiegeType"), SiegeGreffe = d.T("SiegeGreffe"), SiegeVille = d.T("SiegeVille"), SiegeDebut = d.D("SiegeDebut")?.Date,
        PrincipalType = d.T("PrincipalType"), PrincipalGreffe = d.T("PrincipalGreffe"),
    };
}

/// <summary>Un dirigeant non supprime du dossier : son nom (ou la denomination d'une personne morale) et sa fonction.</summary>
public sealed record DirigeantDca
{
    public string Nom { get; init; } = "";
    public string Fonction { get; init; } = "";
    /// <summary>Une personne physique : son nom de famille (DRGPP_NOM_USAGE, sinon DRGPP_PATRONYME) et ses prenoms d'etat civil
    /// (DRGPP_PRENOMS_ETAT_CIVIL), separes pour que la lecture par le code compare un nom lu MOT A MOT (LecturesParLeCode, lot 17) ; vides
    /// pour une personne morale.</summary>
    public string NomDeFamille { get; init; } = "";
    public string Prenoms { get; init; } = "";
    /// <summary>Une personne morale (DIRIGEANT_PM) : <see cref="Nom"/> est sa denomination ; elle signe par un representant que le registre
    /// du dossier ne nomme pas.</summary>
    public bool PersonneMorale { get; init; }
}

/// <summary>Un exercice du dossier (v2.EXERCICE) et le dernier depot DCA / DCACO fait par un AUTRE flux ou au guichet, au plus tard a
/// l'arrivee du flux analyse.</summary>
public sealed record ExerciceDca
{
    public int Id { get; init; }
    public DateTime? DateCloture { get; init; }
    public bool Depose { get; init; }
    /// <summary>EXRCC_TYPE_EXERCICE : « 1 » le premier exercice du dossier.</summary>
    public string Type { get; init; } = "";
    public int? DureeMois { get; init; }
    public DepotExercice? AutreDepot { get; init; }
    /// <summary>La diligence pour non-depot de l'exercice (EXRCC_ID_DLGRC) et ses relances ; null : l'exercice n'a jamais ete relance.</summary>
    public DiligenceDca? Diligence { get; init; }
}

/// <summary>
/// La diligence d'un exercice non depose (v2.DILIGENCE_RCS, nature SDCA) : son etat (« 1 » en cours, « 9 » regularisee), son etat de relance
/// (« 2 » 1re relance faite, « 4 » 2e... : ETAT_RELANCE), la date de sa regularisation (DiligenceRcs.CloreDiligence, a la validation du
/// depot : RigMetier\Surveillances\DiligenceRcs.cs:448-512), et ses relances dans leur ordre.
/// </summary>
public sealed record DiligenceDca
{
    public int Id { get; init; }
    public string Nature { get; init; } = "";
    public string Etat { get; init; } = "";
    public string EtatRelance { get; init; } = "";
    public DateTime? DateRegularisation { get; init; }
    public IReadOnlyList<RelanceDca> Relances { get; init; } = [];

    /// <summary>La diligence des lignes de DossierDca.RequeteRelances d'un exercice ; <paramref name="articlesFactures"/> : les articles RCSDCA*
    /// factures par la demande du flux (la relance de rang n est celle de l'article RCSDCA<n>, ULT_DCARLCFACT.cs:54-57).</summary>
    internal static DiligenceDca De(IReadOnlyList<Rangee> lignes, IReadOnlyList<string> articlesFactures)
    {
        var d = lignes[0];
        var relances = lignes.Where(r => r.N("RLCRC_ID_RLCRC") is not null).Select((r, i) => new RelanceDca
        {
            NumOrdre = r.N("RLCRC_NUM_ORDRE") ?? 0, Date = r.D("RLCRC_DATE_RELANCE"), Type = r.T("RLCRC_TYPE_RELANCE"), Facturee = r.B("Facturee"),
            IdInstance = r.N("RLCRC_ID_INSTN"), NumeroRole = r.T("INSTN_NUM_ROLE"),
            FactureeParLaDemande = articlesFactures.Any(a => a.EndsWith($"RCSDCA{i + 1}", StringComparison.OrdinalIgnoreCase)),
        }).ToList();
        return new DiligenceDca
        {
            Id = d.N("DLGRC_ID_DLGRC") ?? 0, Nature = d.T("DLGRC_NATURE_DILIGENCE"), Etat = d.T("DLGRC_ETAT_DILIGENCE"), EtatRelance = d.T("DLGRC_ETAT_RELANCE"),
            DateRegularisation = d.D("DLGRC_DATE_REGULARISATION"), Relances = relances,
        };
    }
}

/// <summary>Une relance pour non-depot (v2.RELANCE_RCS) : son rang, sa date, son type (S lettre simple, IDCA injonction de deposer...), si
/// elle est facturee (RLCRC_FACTURE), l'instance de l'injonction (RLCRC_ID_INSTN) et son numero de role ; <see cref="FactureeParLaDemande"/> :
/// la demande du flux l'a facturee (elle etait donc due a son arrivee).</summary>
public sealed record RelanceDca
{
    public int NumOrdre { get; init; }
    public DateTime? Date { get; init; }
    public string Type { get; init; } = "";
    public bool Facturee { get; init; }
    public int? IdInstance { get; init; }
    public string NumeroRole { get; init; } = "";
    public bool FactureeParLaDemande { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Injonction => IdInstance is not null;
}

/// <summary>Un depot des comptes d'un exercice (v2.DEPOT_RCS) : son numero, sa date, ses confidentialites, son evenement (DCA ou DCACO).</summary>
public sealed record DepotExercice
{
    public string Numero { get; init; } = "";
    public DateTime? Date { get; init; }
    public bool Confidentiel { get; init; }
    public bool ResultatConfidentiel { get; init; }
    public string Evenement { get; init; } = "";
}

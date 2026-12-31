using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES LIGNES DES ÉCRANS « COMPTES PC » DE L'EXPRESSO (lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026). Descripteurs :
// Pont/EcransGeneres/ExpressoPc.cs ; gestes : EcrivainComptesPc.cs. Mode d'emploi : LecteurEcran.cs. Source : RIG_Factu_Expresso (VB6).
//   - « Provision multi-compte PC » (PROC_PCENCAISS) : les encaissements déjà ventilés par frmPCEncaiss -- ceux dont une ventilation est sur une
//     affaire « VENTILATION du mandataire : <payeur> » (m_Creation_Demande :1210, le libellé de l'affaire), les plus récents d'abord. Une
//     provision est faite : « Ventilée » (Validee, ses deux étapes franchies).
//   - « Saisie rapide de factures PC » et « … d'actes d'huissiers » (PROC_FACTPCMASSE, PROC_FACTPCMASSEACTE) : les factures des demandes
//     « FACTURE du Cmpt N° <compte> » (m_NouvelleFactTotal :1084, le nom de la demande ; le même pour les deux modes), les plus récentes d'abord.
//     L'Id de la ligne est celui de la demande : la ligne rouvre ses éditions (route EditionsDemande).
//   - « Tiers payeur par défaut » (PROC_PAYEURAFFECT) : les PC puis les préventions, leur compte et leur payeur par défaut (txtNumPC_Validate
//     :462-475) ; un payeur et un compte : « Affectée » (Validee) ; sinon « Sans payeur par défaut » (EnCours, la procédure seule franchie).
//   - « Liste des encaissements PC » (PROC_PCLENCAISS) : la requête de cmdImprimer_Click (frmPCListeEncaiss.frm:153-161), une ligne par
//     ventilation sur un compte PC de la période (par défaut du 1er janvier à aujourd'hui, Form_Load :191-198), triées par tiers payeur, PC et
//     date ; l'état de l'encaissement : comptabilisé (Validee), remis (EnCours), sinon AFaire.
// ============================================================

/// <summary>« Provision multi-compte PC » (PROC_PCENCAISS) : les encaissements ventilés par l'outil (voir l'en-tête).</summary>
internal sealed class LecteurProvisionsMultiComptes : ILecteurEcran
{
    public string Procedure => "PROC_PCENCAISS";

    internal const string Groupe = "Provisions multi-comptes";

    private const string Requete = """
        SELECT TOP (@plafond) e.ENCMT_ID_ENCMT, e.ENCMT_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_NUMERO_TITRE, e.ENCMT_MODE_PAIEMENT,
               MAX(a.Libelle) AS Libelle, COUNT(*) AS Comptes, COUNT(*) OVER () AS Total
        FROM v2.ENCAISSEMENT AS e
        INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
        INNER JOIN rcs.Affaire AS a ON a.Id = v.VENTI_ID_AFFRE
        WHERE a.Libelle LIKE 'VENTILATION du mandataire : %'
        GROUP BY e.ENCMT_ID_ENCMT, e.ENCMT_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_NUMERO_TITRE, e.ENCMT_MODE_PAIEMENT
        ORDER BY e.ENCMT_DATE_ENCAISSEMENT DESC, e.ENCMT_ID_ENCMT DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct, new SqlParameter("@plafond", plafond));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var libelle = FormeLigne.Texte(r, "Libelle");
        var tiers = libelle.Length > "VENTILATION du mandataire : ".Length ? libelle["VENTILATION du mandataire : ".Length..].Trim() : libelle;
        var n = CriteresConsultation.EntierDe(r, "Comptes") ?? 0;
        var titre = FormeLigne.Texte(r, "ENCMT_NUMERO_TITRE");
        return new LigneLue($"Provision {tiers} du {FormeLigne.Date(FormeLigne.DateDe(r, "ENCMT_DATE_ENCAISSEMENT"))}",
            FormeLigne.Joindre(CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "ENCMT_MONTANT")), $"{n} compte{(n > 1 ? "s" : "")} PC",
                FormeLigne.Texte(r, "ENCMT_MODE_PAIEMENT") + (titre.Length > 0 ? $" n° {titre}" : ""), $"encaissement n° {FormeLigne.Texte(r, "ENCMT_ID_ENCMT")}"),
            Groupe, "Validee", [0, 1])
        { Id = FormeLigne.Texte(r, "ENCMT_ID_ENCMT") };
    }
}

/// <summary>Les factures de la saisie rapide (frmFactPCEnMasse.frm), communes aux deux modes (voir l'en-tête).</summary>
internal abstract class LecteurFacturesPc : ILecteurEcran
{
    public abstract string Procedure { get; }

    internal const string Groupe = "Factures PC";

    private const string Requete = """
        SELECT TOP (@plafond) d.Id AS DMND_ID_DMND, d.Nom AS DMND_NOM, d.ValideeLe AS DMND_DATE_VALIDATION, f.FACTU_NUMERO_FACTURE, f.FACTU_MONTANT_TTC, p.Abrege AS PYEUR_ABREGE,
               COUNT(*) OVER () AS Total
        FROM rcs.Demande AS d
        INNER JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.NumeroDemande
        LEFT JOIN fac.PayeurNomme AS p ON p.Id = f.FACTU_ID_PYEUR
        WHERE d.Nom LIKE 'FACTURE du Cmpt N%' AND d.CodeFonction = 'FACT'
        ORDER BY d.ValideeLe DESC, d.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct, new SqlParameter("@plafond", plafond));

    private static LigneLue Ligne(SqlDataReader r)
        => new(FormeLigne.Texte(r, "DMND_NOM"),
            FormeLigne.Joindre($"facture {FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE")}", $"{CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "FACTU_MONTANT_TTC"))} TTC",
                FormeLigne.Texte(r, "PYEUR_ABREGE"), FormeLigne.DateDe(r, "DMND_DATE_VALIDATION") is { } d ? $"le {FormeLigne.Date(d)}" : null),
            Groupe, "Validee", [0])
        { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
}

/// <summary>« Saisie rapide de factures PC » (PROC_FACTPCMASSE).</summary>
internal sealed class LecteurFacturesPcEnMasse : LecteurFacturesPc
{
    public override string Procedure => "PROC_FACTPCMASSE";
}

/// <summary>« Saisie rapide d'actes d'huissiers » (PROC_FACTPCMASSEACTE).</summary>
internal sealed class LecteurActesHuissiersPc : LecteurFacturesPc
{
    public override string Procedure => "PROC_FACTPCMASSEACTE";
}

/// <summary>« Tiers payeur par défaut » (PROC_PAYEURAFFECT) : frmAffectPyeurPC.frm s'ouvre VIDE et montre la PC (ou la prévention) dont on tape le
/// numéro ou l'abrégé du compte (txtNumPC_Validate :462-475) ; la V3 de même : aucune ligne à l'ouverture, la recherche les trouve.</summary>
internal sealed class LecteurTiersPayeurDefautPc : IRechercheEcran
{
    public string Procedure => "PROC_PAYEURAFFECT";

    internal const string GroupePc = "Procédures collectives", GroupePrevention = "Préventions";
    internal const string CriterePc = "N° PC", CritereCompte = "Compte", CriterePayeur = "Payeur";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePc, CritereCompte, CriterePayeur];

    private const string Requete = """
        SELECT TOP (@plafond) x.Id, x.Numero, x.Groupe, c.Abrege, c.Nom, p.Abrege AS PYEUR_ABREGE, COUNT(*) OVER () AS Total
        FROM (SELECT Id AS Id, NumeroProcedure AS Numero, 'PC' AS Groupe, IdClient AS Client, IdPayeur AS Payeur FROM pcol.ProcedureCollective
              /*preventions*/) AS x
        LEFT JOIN fac.ClientNomme AS c ON c.Id = x.Client
        LEFT JOIN fac.PayeurNomme AS p ON p.Id = x.Payeur
        WHERE 1 = 1 /*filtres*/
        ORDER BY x.Groupe, x.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        string Numero(string saisi) => ComptesPcExpresso.NumeroPc(saisi, aujourdhui) ?? saisi.ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(x.Numero = @numero OR c.Abrege = @texte OR c.Nom LIKE @contient)", ("@numero", Numero(recherche.Texte.Trim())),
                ("@texte", recherche.Texte.Trim().ToUpperInvariant()), ("@contient", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CriterePc) is { } pc) f.Ajouter("x.Numero = @pc", ("@pc", Numero(pc)));
        if (recherche.Critere(CritereCompte) is { } compte) f.Ajouter("c.Abrege = @compte", ("@compte", ComptesPcExpresso.AbregeCompte(compte, aujourdhui)));
        if (recherche.Critere(CriterePayeur) is { } payeur) f.Ajouter("p.Abrege = @payeur", ("@payeur", payeur.ToUpperInvariant()));
        if (f.EnSuite.Length == 0) return new LignesLues([], 0);
        var preventions = await LecteurArticles.TableAsync(baseGreffe, null, "pcol.Prevention", ct)
            ? "UNION ALL SELECT Id, NumeroPrevention, 'PR', IdClient, IdPayeur FROM pcol.Prevention" : "";
        return await LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*preventions*/", preventions, StringComparison.Ordinal)
            .Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var prevention = FormeLigne.Texte(r, "Groupe") == "PR";
        var compte = FormeLigne.Texte(r, "Abrege");
        var payeur = FormeLigne.Texte(r, "PYEUR_ABREGE");
        var affectee = compte.Length > 0 && payeur.Length > 0;
        return new LigneLue($"{(prevention ? "Prévention" : "PC")} {FormeLigne.Texte(r, "Numero")}",
            FormeLigne.Joindre(compte.Length > 0 ? $"compte {compte}" : "sans compte", payeur.Length > 0 ? $"payeur {payeur}" : "aucun payeur", FormeLigne.Texte(r, "Nom")),
            prevention ? GroupePrevention : GroupePc, affectee ? "Validee" : "EnCours", affectee ? [0, 1] : [0])
        { Id = (prevention ? "PR-" : "PC-") + FormeLigne.Texte(r, "Id") };
    }
}

/// <summary>« Liste des encaissements PC » (PROC_PCLENCAISS) : les ventilations des comptes PC de la période (voir l'en-tête).</summary>
internal sealed class LecteurListeEncaissementsPc : IRechercheEcran
{
    public string Procedure => "PROC_PCLENCAISS";

    internal const string CriterePeriode = "Période", Groupe = "Encaissements PC";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePeriode];

    private const string Base = """
        FROM v2.ENCAISSEMENT AS e
        INNER JOIN v2.VENTILATION AS v ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
        INNER JOIN fac.ClientNomme AS c ON v.VENTI_ID_CLIEN = c.Id
        INNER JOIN fac.PayeurNomme AS p ON p.Id = v.VENTI_ID_PYEUR
        INNER JOIN pcol.ProcedureCollective AS pc ON pc.IdClient = c.Id
        WHERE c.EstComptePc = 1 AND e.ENCMT_DATE_ENCAISSEMENT BETWEEN @du AND @au
        """;

    /// <summary>La période « du|au » ; par défaut du 1er janvier à aujourd'hui (Form_Load :193-196).</summary>
    internal static (DateTime Du, DateTime Au) Periode(string? periode, DateTime aujourdhui)
    {
        var bornes = (periode ?? "").Split('|');
        var du = CriteresConsultation.Date(bornes[0]) ?? new DateTime(aujourdhui.Year, 1, 1);
        var au = CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) ?? aujourdhui;
        return (du.Date, au.Date);
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (du, au) = Periode(recherche.Critere(CriterePeriode), aujourdhui);
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? "" : "AND (c.Abrege LIKE @texte OR p.Abrege LIKE @texte OR e.ENCMT_DESIGNATION_PAYEUR LIKE @texte OR pc.NumeroProcedure LIKE @texte)";
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) v.VENTI_ID_VENTI, e.ENCMT_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_DESIGNATION_PAYEUR, p.Abrege AS PYEUR_ABREGE, e.ENCMT_MODE_PAIEMENT,
                   v.VENTI_MONTANT, c.Abrege, c.Nom, pc.NumeroProcedure AS PRCLL_NUM_PC, e.ENCMT_DATE_COMPTABILISATION, e.ENCMT_REMIS, COUNT(*) OVER () AS Total
            {Base} {texte}
            ORDER BY p.Abrege, pc.NumeroProcedure, e.ENCMT_DATE_ENCAISSEMENT, v.VENTI_ID_VENTI
            """, Ligne, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@du", du), new SqlParameter("@au", au.AddDays(1).AddSeconds(-1)),
            new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte ?? "")));
    }

    /// <summary>Le nombre de lignes et le total ventilé de la période, relus dans la transaction du geste (l'écran est plafonné, l'état non).</summary>
    internal static async Task<(int Lignes, decimal Total)> CompterAsync(GesteEnCours geste, DateTime du, DateTime au, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT COUNT(*), ISNULL(SUM(v.VENTI_MONTANT), 0) {Base}", ct,
            new SqlParameter("@du", du), new SqlParameter("@au", au.AddDays(1).AddSeconds(-1)));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture)) : (0, 0m);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var date = FormeLigne.DateDe(r, "ENCMT_DATE_ENCAISSEMENT");
        var ventile = CriteresConsultation.Decimal(r, "VENTI_MONTANT");
        var etat = FormeLigne.DateDe(r, "ENCMT_DATE_COMPTABILISATION") is not null ? "Validee"
            : CriteresConsultation.EntierDe(r, "ENCMT_REMIS") is { } n && n != 0 ? "EnCours" : "AFaire";
        var payeur = FormeLigne.Texte(r, "PYEUR_ABREGE");
        return new LigneLue(payeur,
            FormeLigne.Joindre($"PC {FormeLigne.Texte(r, "PRCLL_NUM_PC")}", FormeLigne.Date(date), CriteresConsultation.Euros(ventile), FormeLigne.Texte(r, "Nom")),
            Groupe, etat, [])
        {
            Id = FormeLigne.Texte(r, "VENTI_ID_VENTI"),
            Valeurs = [payeur, FormeLigne.Texte(r, "PRCLL_NUM_PC"), FormeLigne.Texte(r, "Abrege"), FormeLigne.DateFiche(date), FormeLigne.Texte(r, "ENCMT_DESIGNATION_PAYEUR"),
                       FormeLigne.Texte(r, "ENCMT_MODE_PAIEMENT"), CriteresConsultation.MontantFiche(CriteresConsultation.Decimal(r, "ENCMT_MONTANT")),
                       CriteresConsultation.MontantFiche(ventile)],
        };
    }
}

/// <summary>
/// « Ordonnances au Trésor » (PROC_PCORDTRESOR) : les comptes PC dus par le TPG (frmOrdonnanceTresor.frm, m_RemplirLsv :4968-5255 et AjoutItem
/// :5399-5440) -- les comptes PC actifs (en sommeil exclus pour les encaissements) dont des factures ou des ventilations au tiers payeur TPG ne sont
/// pas encore demandées au Trésor (toutes en gestion globale, EXPRESSO_DEMANDE_TPG_GLOBALE) ; le facturé, l'encaissé, le solde PC/TPG
/// (encaissé - facturé) et le solde du compte (m_CalculSoldePC :5442-5458). « Ok » quand toutes ces écritures sont comptabilisées ; sinon la ligne
/// est rouge (EnCours, m_changecolor vbRed :5156) ; une PC créditrice pour le TPG est bloquée (EnAttente, figée). Critères : les comptes de… à…
/// (txtCmpteDebut, txtCmpteFin : l'abrégé) et le seuil (une PC au solde PC/TPG au-dessus du seuil est retirée, :5131-5135).
/// </summary>
internal sealed class LecteurOrdonnancesTresor : IRechercheEcran
{
    public string Procedure => "PROC_PCORDTRESOR";

    internal const string CritereDu = "Du compte", CritereAu = "Au compte", CritereSeuil = "Seuil inférieur à", Groupe = "Procédures collectives";
    internal const string NonComptabilisees = "Une ou plusieurs écritures de cette procédure n'ont pas été comptabilisées.",
                          Creditrice = "Cette procédure est créditrice pour le TPG. Il peut s'agir d'une anomalie. Edition bloquée.";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDu, CritereAu, CritereSeuil];

    // Des tables dérivées, pas de WITH : LectureV2.ExigerLecture n'admet qu'une requête qui commence par SELECT (mesuré au banc EcransGeneresBaseCheck du
    // 10/12/2026 : « Lecture V2 refusee : seule une requete SELECT seule est permise » sur la version à CTE, le banc arrêté).
    private static string Requete(bool globale, string filtres) => $"""
        SELECT TOP (@plafond) c.Id, c.Abrege, c.Nom, p.NumeroProcedure AS PRCLL_NUM_PC, p.Id AS PRCLL_ID_PRCLL, p.MotifCloture AS PRCLL_CODE_CLOTURE,
               ISNULL(f.Montant, 0) AS Facture, ISNULL(v.Montant, 0) AS Encaisse,
               CASE WHEN ISNULL(f.NbCompta, 0) = ISNULL(f.Nb, 0) AND ISNULL(v.NbCompta, 0) = ISNULL(v.Nb, 0) THEN 1 ELSE 0 END AS Comptabilisees,
               ISNULL((SELECT SUM(x.VENTI_MONTANT) FROM v2.VENTILATION AS x WHERE x.VENTI_ID_CLIEN = c.Id), 0)
               - ISNULL((SELECT SUM(y.FACTU_MONTANT_TTC) FROM v2.FACTURE AS y WHERE y.FACTU_ID_CLIEN = c.Id), 0) AS SoldeCompte,
               en.Id AS IdEntreprise, en.Civilite AS CiviliteEntreprise, en.Denomination, en.Prenom, en.Patronyme, en.IdAdresse,
               COUNT(*) OVER () AS Total
        FROM fac.ClientNomme AS c
        INNER JOIN pcol.ProcedureCollective AS p ON p.IdClient = c.Id
        LEFT JOIN (
            SELECT fa.FACTU_ID_CLIEN AS Client, SUM(fa.FACTU_MONTANT_TTC) AS Montant, COUNT(fa.FACTU_DATE_COMPTABILISATION) AS NbCompta, COUNT(*) AS Nb
            FROM v2.FACTURE AS fa INNER JOIN fac.PayeurNomme AS py ON py.Id = fa.FACTU_ID_PYEUR
            WHERE py.Abrege = 'TPG' {(globale ? "" : "AND fa.FACTU_DATE_DEMANDE_TPG IS NULL")} GROUP BY fa.FACTU_ID_CLIEN) AS f ON f.Client = c.Id
        LEFT JOIN (
            SELECT ve.VENTI_ID_CLIEN AS Client, SUM(ve.VENTI_MONTANT) AS Montant, COUNT(e.ENCMT_DATE_COMPTABILISATION) AS NbCompta, COUNT(*) AS Nb
            FROM v2.VENTILATION AS ve INNER JOIN fac.PayeurNomme AS py ON py.Id = ve.VENTI_ID_PYEUR
            INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = ve.VENTI_ID_ENCMT
            WHERE py.Abrege = 'TPG' {(globale ? "" : "AND ve.VENTI_DATE_DEMANDE_TPG IS NULL")} GROUP BY ve.VENTI_ID_CLIEN) AS v ON v.Client = c.Id
        LEFT JOIN rcs.Identite AS en ON en.Id = p.IdIdentite
        WHERE c.EstComptePc = 1 AND ((f.Client IS NOT NULL AND c.Statut = 'A') OR (v.Client IS NOT NULL AND c.Statut <> 'S')) {filtres}
        ORDER BY c.Abrege, p.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var globale = false;
        await using (var cmd = new SqlCommand("SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = 'EXPRESSO_DEMANDE_TPG_GLOBALE'", baseGreffe))
            globale = await cmd.ExecuteScalarAsync(ct) is string g && g.Trim() is "1" or "True" or "true";
        var f = new FiltresRecherche();
        if (recherche.Critere(CritereDu) is { } du) f.Ajouter("c.Abrege >= @du", ("@du", du.ToUpperInvariant()));
        if (recherche.Critere(CritereAu) is { } au) f.Ajouter("c.Abrege <= @au", ("@au", au.ToUpperInvariant()));
        if (CriteresConsultation.Montant(recherche.Critere(CritereSeuil)) is { } seuil)
            f.Ajouter("ISNULL(v.Montant, 0) - ISNULL(f.Montant, 0) <= @seuil", ("@seuil", seuil));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(c.Abrege LIKE @texte OR c.Nom LIKE @texte OR p.NumeroProcedure LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return await LectureEcran.LireAsync(baseGreffe, Requete(globale, f.EnSuite), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    /// <summary>La PC du compte <paramref name="client"/>, relue dans la transaction du geste (EcrivainOrdonnancesTresor) ; null si elle n'a plus
    /// d'écriture TPG à demander.</summary>
    internal static async Task<EcrivainOrdonnancesTresor.PcTresor?> PcAsync(GesteEnCours geste, int client, bool globale, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(Requete(globale, "AND c.Id = @c"), ct, new SqlParameter("@plafond", 1), new SqlParameter("@c", client));
        if (!await r.ReadAsync(ct)) return null;
        return Pc(r);
    }

    private static EcrivainOrdonnancesTresor.PcTresor Pc(SqlDataReader r)
    {
        var designation = FormeLigne.Texte(r, "Denomination").Trim();
        if (designation.Length == 0) designation = $"{FormeLigne.Texte(r, "Prenom")} {FormeLigne.Texte(r, "Patronyme")}".Trim();
        return new EcrivainOrdonnancesTresor.PcTresor(r.GetInt32(0), FormeLigne.Texte(r, "Abrege").Trim(), FormeLigne.Texte(r, "PRCLL_NUM_PC"),
            r.GetInt32(4), FormeLigne.Texte(r, "PRCLL_CODE_CLOTURE") is { Length: > 0 } cl ? cl : null,
            CriteresConsultation.Decimal(r, "Facture") ?? 0m, CriteresConsultation.Decimal(r, "Encaisse") ?? 0m, r.GetInt32(8) == 1,
            CriteresConsultation.EntierDe(r, "IdEntreprise"), FormeLigne.Texte(r, "CiviliteEntreprise").Trim(), designation,
            CriteresConsultation.EntierDe(r, "IdAdresse"));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var pc = Pc(r);
        var soldeCompte = CriteresConsultation.Decimal(r, "SoldeCompte") ?? 0m;
        var (etat, erreur) = pc.Solde > 0 ? ("EnAttente", Creditrice) : !pc.Comptabilisees ? ("EnCours", NonComptabilisees) : ("AFaire", (string?)null);
        return new LigneLue(pc.Abrege,
            FormeLigne.Joindre($"PC {pc.NumPc}", FormeLigne.Texte(r, "Nom"), $"facturé TPG {CriteresConsultation.Euros(pc.Facture)}",
                $"encaissé TPG {CriteresConsultation.Euros(pc.Encaisse)}", $"solde PC/TPG {CriteresConsultation.Euros(pc.Solde)}",
                $"solde du compte {CriteresConsultation.Euros(soldeCompte)}"),
            Groupe, etat, [])
        { Id = pc.Client.ToString(CultureInfo.InvariantCulture), Erreur = erreur };
    }
}

/// <summary>
/// « Créances d'une PC » (PROC_CREANCEPC) : la liste des créances d'UNE PC (frmCreancesReedit.frm, ouverte sur sa PC), avec celles saisies par
/// « Ajout d'une nouvelle créance » (frmCreanceNouvelle.frm) -- les créances transitoires du fichier « AMITEL » (PlugsEtcrea.insertionGenerique,
/// NomFichier) de la PC cherchée (son numéro, « 26RJ0080 » lu 2026RJ0080), les plus récentes d'abord. À l'ouverture, les dernières créances ainsi
/// saisies, toutes PC confondues : l'écran est une Saisie, sans champ de recherche (web/src/ecrans/formes/FormeSaisie.tsx) -- ouverte vide comme
/// frmCreancesReedit sans PC, la liste ne montrait jamais la créance ajoutée (capture du bureau caché du 10/12/2026). Intégrée
/// (CRTRA_DATE_INSERTION_RIG sans erreur) : Validee ; en attente ou en erreur : EnCours, sa ligne en rouge avec l'erreur.
/// </summary>
internal sealed class LecteurCreancesPc : IRechercheEcran
{
    public string Procedure => "PROC_CREANCEPC";

    internal const string GroupeAdmissions = "Admissions", GroupeContestations = "Contestations", CriterePc = "N° de PC", CritereCreancier = "Créancier";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePc, CritereCreancier];

    private const string Requete = """
        SELECT TOP (@plafond) Id AS CRTRA_ID_CRTRA, NomCreancier AS CRTRA_NOM_CR, NumeroProcedure AS CRTRA_NUM_PC, EstContestee AS CRTRA_CREANCE_IS_CONTESTE, IntegreeLe AS CRTRA_DATE_INSERTION_RIG, NatureErreur AS CRTRA_NATURE_ERREUR, MontantRejete AS CRTRA_REJETE,
               ISNULL(AdmisPrivilegieEchu, 0) + ISNULL(AdmisPrivilegieNonEchu, 0) + ISNULL(AdmisPrivilegieProvisionnel, 0) + ISNULL(AdmisChirographaireEchu, 0)
               + ISNULL(AdmisChirographaireNonEchu, 0) + ISNULL(AdmisChirographaireProvisionnel, 0) + ISNULL(AdmisSuperPrivilegie, 0) AS Admis,
               COUNT(*) OVER () AS Total
        FROM pcol.CreanceRecue WHERE NomFichier = 'AMITEL' /*filtres*/
        ORDER BY Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "", StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        var pc = recherche.Critere(CriterePc) ?? (string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim());
        if (pc is null) return Task.FromResult(new LignesLues([], 0));
        f.Ajouter("NumeroProcedure = @pc", ("@pc", ComptesPcExpresso.NumeroPc(pc, aujourdhui) ?? pc.ToUpperInvariant()));
        if (recherche.Critere(CritereCreancier) is { } creancier) f.Ajouter("NomCreancier LIKE @creancier", ("@creancier", FormeLigne.Contient(creancier)));
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var contestee = r["CRTRA_CREANCE_IS_CONTESTE"] is true;
        var integree = FormeLigne.DateDe(r, "CRTRA_DATE_INSERTION_RIG");
        var erreur = FormeLigne.Texte(r, "CRTRA_NATURE_ERREUR");
        var faite = integree is not null && erreur.Length == 0;
        int[] faites = faite ? (contestee ? [0, 1, 2, 3] : [0, 1, 2]) : [0, 1, 2];
        return new LigneLue(FormeLigne.Texte(r, "CRTRA_NOM_CR"),
            FormeLigne.Joindre($"PC {FormeLigne.Texte(r, "CRTRA_NUM_PC")}",
                contestee ? $"contesté {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "CRTRA_REJETE"))}" : $"admis {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "Admis"))}",
                faite ? $"intégrée le {FormeLigne.Date(integree)}" : erreur.Length > 0 ? $"erreur : {erreur}" : "en attente d'intégration"),
            contestee ? GroupeContestations : GroupeAdmissions, faite ? "Validee" : "EnCours", faites)
        { Id = FormeLigne.Texte(r, "CRTRA_ID_CRTRA"), Erreur = erreur.Length > 0 ? erreur : null };
    }
}

/// <summary>
/// « PC demandées au Trésor » (PROC_PCTPG) : les demandes au TPG déjà faites, une ligne par compte PC et par demande (frmPCTPG.frm, la liste
/// « bordereau » de m_RemplirLsvBordereau :583-704, demandes et paiements cochés) -- la date exacte de la demande (FACTU_DATE_DEMANDE_TPG ou
/// VENTI_DATE_DEMANDE_TPG, celle que « Valider la demande » des ordonnances au Trésor pose), le facturé TPG demandé à cette date, l'encaissé
/// demandé à cette date, le solde (encaissé - facturé, :683) et le solde actuel du compte (CLIENT.GetSoldeCourant). Les plus récentes d'abord,
/// puis par numéro de PC (« ORDER BY DateDEmande desc, PRCLL_NUM_PC »). L'Id : « &lt;client&gt;-&lt;date exacte de la demande, aaaaMMjjhhmmssmmm&gt; » (le geste
/// relit la demande à cet instant). État : payée (un encaissé qui couvre le facturé) Validee ; payée en partie EnCours ; sans encaissé AFaire « Demandée ».
/// Critères : le compte (TxtAbregeCpt), le numéro de PC (txtNumPCFact), la période des demandes (dtpDateDebut, dtpDateFin).
/// </summary>
internal sealed class LecteurPcDemandeesTpg : IRechercheEcran
{
    public string Procedure => "PROC_PCTPG";

    internal const string CritereCompte = "Compte", CriterePc = "N° PC", CriterePeriode = "Demandées", Groupe = "Demandes au Trésor";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereCompte, CriterePc, CriterePeriode];

    private const string Requete = """
        SELECT TOP (@plafond) d.Client, d.DateDemande, c.Abrege, c.Nom, p.NumeroProcedure AS PRCLL_NUM_PC, p.Id AS PRCLL_ID_PRCLL,
               ISNULL((SELECT SUM(ROUND(f.FACTU_MONTANT_TTC, 2)) FROM v2.FACTURE AS f INNER JOIN fac.PayeurNomme AS py ON py.Id = f.FACTU_ID_PYEUR
                       WHERE f.FACTU_ID_CLIEN = d.Client AND py.Abrege = 'TPG' AND f.FACTU_DATE_DEMANDE_TPG = d.DateDemande), 0) AS Facture,
               ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = d.Client AND v.VENTI_DATE_DEMANDE_TPG = d.DateDemande), 0) AS Encaisse,
               ISNULL((SELECT SUM(x.VENTI_MONTANT) FROM v2.VENTILATION AS x WHERE x.VENTI_ID_CLIEN = d.Client), 0)
               - ISNULL((SELECT SUM(y.FACTU_MONTANT_TTC) FROM v2.FACTURE AS y WHERE y.FACTU_ID_CLIEN = d.Client), 0) AS SoldeCompte,
               COUNT(*) OVER () AS Total
        FROM (SELECT FACTU_ID_CLIEN AS Client, FACTU_DATE_DEMANDE_TPG AS DateDemande FROM v2.FACTURE WHERE FACTU_DATE_DEMANDE_TPG IS NOT NULL
              UNION SELECT VENTI_ID_CLIEN, VENTI_DATE_DEMANDE_TPG FROM v2.VENTILATION WHERE VENTI_DATE_DEMANDE_TPG IS NOT NULL) AS d
        INNER JOIN fac.ClientNomme AS c ON c.Id = d.Client
        INNER JOIN pcol.ProcedureCollective AS p ON p.IdClient = c.Id
        WHERE c.EstComptePc = 1 /*filtres*/
        ORDER BY d.DateDemande DESC, p.NumeroProcedure
        """;

    /// <summary>L'Id d'une ligne : le compte et la date exacte de sa demande.</summary>
    internal static string Id(int client, DateTime demande) => $"{client.ToString(CultureInfo.InvariantCulture)}-{demande.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)}";

    /// <summary>Le compte et la date exacte d'un Id de ligne ; null s'il ne se lit pas.</summary>
    internal static (int Client, DateTime Demande)? LireId(string id)
    {
        var morceaux = id.Split('-');
        return morceaux.Length == 2 && int.TryParse(morceaux[0], NumberStyles.None, CultureInfo.InvariantCulture, out var client)
            && DateTime.TryParseExact(morceaux[1], "yyyyMMddHHmmssfff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? (client, d) : null;
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (recherche.Critere(CritereCompte) is { } compte) f.Ajouter("c.Abrege = @compte", ("@compte", ComptesPcExpresso.AbregeCompte(compte, aujourdhui)));
        if (recherche.Critere(CriterePc) is { } pc) f.Ajouter("p.NumeroProcedure = @pc", ("@pc", ComptesPcExpresso.NumeroPc(pc, aujourdhui) ?? pc.Trim().ToUpperInvariant()));
        if (recherche.Critere(CriterePeriode) is { } periode)
        {
            var bornes = periode.Split('|');
            if (CriteresConsultation.Date(bornes[0]) is { } du) f.Ajouter("d.DateDemande >= @du", ("@du", du.Date));
            if (CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) is { } au) f.Ajouter("d.DateDemande < @au", ("@au", au.Date.AddDays(1)));
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(c.Abrege LIKE @texte OR c.Nom LIKE @texte OR p.NumeroProcedure LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var demande = r.GetDateTime(1);
        var facture = CriteresConsultation.Decimal(r, "Facture") ?? 0m;
        var encaisse = CriteresConsultation.Decimal(r, "Encaisse") ?? 0m;
        var etat = encaisse > 0 && encaisse >= facture ? "Validee" : encaisse > 0 ? "EnCours" : "AFaire";
        return new LigneLue(FormeLigne.Texte(r, "Abrege").Trim(),
            FormeLigne.Joindre($"PC {FormeLigne.Texte(r, "PRCLL_NUM_PC")}", FormeLigne.Texte(r, "Nom"),
                $"demandée le {FormeLigne.Date(demande)} à {demande.ToString("HH:mm", CultureInfo.InvariantCulture)}",
                $"facturé TPG {CriteresConsultation.Euros(facture)}", $"encaissé {CriteresConsultation.Euros(encaisse)}",
                $"solde {CriteresConsultation.Euros(encaisse - facture)}", $"solde actuel {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "SoldeCompte") ?? 0m)}"),
            Groupe, etat, [])
        { Id = Id(r.GetInt32(0), demande) };
    }
}

/// <summary>
/// « État des comptes PC » (PROC_PCETAT, frmEtatCptPC.frm cmdImprimer_Click :176-366) : la table ##ETAT_CPTE_PC de RIG v2 relue en une requête --
/// pour chaque compte PC (CLIEN_IS_COMPTE_PC, groupe PC, hors compte d'attente 99999999, hors sommeil sauf « Clôturés inclus »), une ligne par
/// tiers payeur de ses factures (FACTURE, ENCAISS 0) puis une par tiers payeur de ses ventilations (ENCAISS, FACTURE 0), jusqu'à la date d'arrêté
/// incluse (« &lt; arrêté 23:59:59 ») ; un tiers payeur choisi (cboMandataire, « DEBITEUR » compris) ne garde que ses lignes. Par PC : ces lignes
/// triées par PC et payeur, la facture avant l'encaissement -- l'ordre d'insertion de RIG v2, que son ORDER BY ne fixe pas (Expresso_EtatCptesPC.rpt) ; « par tiers payeur » : leurs sommes par PC et payeur, triées par payeur et PC, et « Au
/// rompu près » écarte celles dont |facturé - encaissé| est sous le rompu du greffe (Expresso_EtatCptesPCParPayeur.rpt). L'écran s'ouvre sur ses
/// paramètres, sans liste, comme la fenêtre de RIG v2 : la recherche donne les lignes.
/// </summary>
internal sealed class LecteurEtatComptesPc : IRechercheEcran
{
    public string Procedure => "PROC_PCETAT";

    internal const string CritereArrete = "Date d'arrêté", CritereTiers = "Tiers payeur", CritereClotures = "Clôturés inclus",
                          CritereParPayeur = "Par tiers payeur", CritereRompu = "Au rompu près", Groupe = "Comptes PC";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereArrete, CritereTiers, CritereClotures, CritereParPayeur, CritereRompu];

    /// <summary>Les options de l'état, lues des critères (ou des paramètres du geste).</summary>
    internal sealed record Options(DateTime Arrete, string? Tiers, bool Clotures, bool ParPayeur, bool AuRompu);

    internal static Options Lire(RechercheEcran recherche, DateTime aujourdhui) => new(
        (CriteresConsultation.Date(recherche.Critere(CritereArrete)) ?? aujourdhui).Date,
        recherche.Critere(CritereTiers) is { Length: > 0 } t && !t.Trim().Equals("*TOUS*", StringComparison.OrdinalIgnoreCase) ? t.Trim().ToUpperInvariant() : null,
        CriteresConsultation.OuiNon(recherche.Critere(CritereClotures)) == true,
        CriteresConsultation.OuiNon(recherche.Critere(CritereParPayeur)) == true,
        CriteresConsultation.OuiNon(recherche.Critere(CritereRompu)) == true);

    /// <summary>Les procédures d'un état de comptes : la table de RIG v2 (la requête que l'état relit) ou celle de la V3 sous les mêmes noms.</summary>
    internal static string Procedures(bool v2) => v2 ? "PROCEDURE_COLLECTIVE"
        : "(SELECT Id AS PRCLL_ID_PRCLL, NumeroProcedure AS PRCLL_NUM_PC, NomAffaire AS PRCLL_NOM_AFFAIRE, IdClient AS PRCLL_ID_CLIEN, IdPayeur AS PRCLL_ID_PYEUR FROM pcol.ProcedureCollective)";

    /// <summary>Les lignes de l'état, sur les tables de la V3 (fac.ClientNomme) ou de RIG v2 (CLIENT) : <paramref name="v2"/> donne la requête que l'état
    /// de RIG v2 relit (DMNED_PARAMETRE_GENERATION, REQUETE), la même au nom des tables près.</summary>
    internal static string Requete(Options o, bool v2, decimal rompu, string? top = null)
    {
        string client = v2 ? "CLIENT AS c" : "fac.ClientNomme AS c", payeurs = v2 ? "PAYEUR" : "(SELECT Id AS PYEUR_ID_PYEUR, Abrege AS PYEUR_ABREGE FROM fac.Payeur)",
               id = v2 ? "c.CLIEN_ID_CLIEN" : "c.Id", pc = v2 ? "c.CLIEN_IS_COMPTE_PC = 1" : "c.EstComptePc = 1",
               compte = v2 ? "c.CLIEN_NUMERO_COMPTE" : "c.NumeroCompte", groupe = v2 ? "c.CLIEN_GROUPE" : "c.Groupe", statut = v2 ? "c.CLIEN_STATUT" : "c.Statut",
               s = v2 ? "" : "v2.";
        var arrete = $"'{o.Arrete:yyyy-MM-dd} 23:59:59'";
        var filtres = $"{pc} AND {compte} <> '99999999' AND {groupe} = 'PC'" + (o.Clotures ? "" : $" AND {statut} <> 'S'");
        var payeur = o.Tiers is null ? "" : $" AND py.PYEUR_ABREGE = '{o.Tiers.Replace("'", "''")}'";
        var lignes = $"""
            SELECT p.PRCLL_NUM_PC AS NUM_PC, p.PRCLL_NOM_AFFAIRE AS LIBELLE, ISNULL(py.PYEUR_ABREGE, '') AS PAYEUR, SUM(f.FACTU_MONTANT_TTC) AS FACTURE, 0 AS ENCAISS, 1 AS ORDRE
            FROM {Procedures(v2)} AS p INNER JOIN {client} ON p.PRCLL_ID_CLIEN = {id} INNER JOIN {s}FACTURE AS f ON f.FACTU_ID_CLIEN = {id}
            LEFT JOIN {payeurs} AS py ON f.FACTU_ID_PYEUR = py.PYEUR_ID_PYEUR
            WHERE {filtres} AND f.FACTU_DATE_CREATION < {arrete}{payeur} GROUP BY p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, py.PYEUR_ABREGE
            UNION ALL
            SELECT p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, ISNULL(py.PYEUR_ABREGE, ''), 0, SUM(v.VENTI_MONTANT), 2
            FROM {Procedures(v2)} AS p INNER JOIN {client} ON p.PRCLL_ID_CLIEN = {id} INNER JOIN {s}VENTILATION AS v ON v.VENTI_ID_CLIEN = {id}
            LEFT JOIN {payeurs} AS py ON v.VENTI_ID_PYEUR = py.PYEUR_ID_PYEUR
            WHERE {filtres} AND v.VENTI_DATE_VENTILATION < {arrete}{payeur} GROUP BY p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, py.PYEUR_ABREGE
            """;
        var rompuSql = rompu.ToString(CultureInfo.InvariantCulture);
        return o.ParPayeur
            ? $"SELECT {top}NUM_PC, LIBELLE, PAYEUR, SUM(FACTURE) AS FACTURE, SUM(ENCAISS) AS ENCAISS FROM ({lignes}) AS e GROUP BY NUM_PC, LIBELLE, PAYEUR" +
              (o.AuRompu ? $" HAVING ABS(SUM(FACTURE) - SUM(ENCAISS)) >= {rompuSql}" : "") + " ORDER BY PAYEUR, NUM_PC"
            : $"SELECT {top}NUM_PC, LIBELLE, PAYEUR, FACTURE, ENCAISS FROM ({lignes}) AS e ORDER BY NUM_PC, PAYEUR, ORDRE";
    }

    /// <summary>Le rompu du greffe (g_MontantRompu, GRPAR_ROMPU) ; 0 sans paramètre, comme ComptesPcExpresso.RompuAsync.</summary>
    internal static async Task<decimal> RompuAsync(SqlConnection baseGreffe, SqlTransaction? tx, CancellationToken ct)
    {
        await using (var existe = new SqlCommand("SELECT OBJECT_ID(N'soc.ParametreGreffe')", baseGreffe, tx))
            if (await existe.ExecuteScalarAsync(ct) is null or DBNull) return 0m;
        await using var cmd = new SqlCommand("SELECT TOP (1) CONVERT(nvarchar(50), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_ROMPU'", baseGreffe, tx);
        return CriteresConsultation.Montant(await cmd.ExecuteScalarAsync(ct) as string) ?? 0m;
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var o = Lire(recherche, aujourdhui);
        var rompu = o.AuRompu ? await RompuAsync(baseGreffe, null, ct) : 0m;
        var lignes = new List<LigneLue>();
        await using (var cmd = new SqlCommand(Requete(o, v2: false, rompu), baseGreffe) { CommandTimeout = 120 })
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var facture = CriteresConsultation.Decimal(r, "FACTURE") ?? 0m;
                var encaisse = CriteresConsultation.Decimal(r, "ENCAISS") ?? 0m;
                var payeur = FormeLigne.Texte(r, "PAYEUR");
                var numPc = FormeLigne.Texte(r, "NUM_PC");
                lignes.Add(new LigneLue(numPc,
                    FormeLigne.Joindre(FormeLigne.Texte(r, "LIBELLE"), payeur.Length > 0 ? $"payeur {payeur}" : "sans payeur",
                        facture != 0 ? $"facturé {CriteresConsultation.Euros(facture)}" : null, encaisse != 0 ? $"encaissé {CriteresConsultation.Euros(encaisse)}" : null),
                    Groupe, encaisse >= facture ? "Validee" : encaisse > 0 ? "EnCours" : "AFaire", [])
                {
                    Id = $"{numPc}:{payeur}:{lignes.Count + 1}",
                    Valeurs = [numPc, FormeLigne.Texte(r, "LIBELLE"), payeur, CriteresConsultation.MontantFiche(facture), CriteresConsultation.MontantFiche(encaisse)],
                });
            }
        var texte = recherche.Texte?.Trim();
        var gardees = string.IsNullOrEmpty(texte) ? lignes
            : lignes.Where(l => l.Nom.Contains(texte, StringComparison.OrdinalIgnoreCase) || l.Precisions.Contains(texte, StringComparison.OrdinalIgnoreCase)).ToList();
        return new LignesLues([.. gardees.Take(plafond)], gardees.Count);
    }
}

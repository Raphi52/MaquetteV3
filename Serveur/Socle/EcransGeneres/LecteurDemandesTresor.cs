using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Demandes d'ordonnance au Trésor » (PROC_ORDOTPG, droit OTPG ; lot 25 du plan-30d57fd7, 01/01/2027). Trois vues de la même file :
///   - « Suivi des demandes » (à l'ouverture, en cours et transmises : OPE_SUIVI_CRITERES.cs) : une ligne par demande, « d:&lt;id&gt; » ;
///   - « PC des demandes » : une ligne par PC d'une demande (ULT_GRIDVIEW_TPG_DEMANDES.cs, le détail déplié), « o:&lt;id&gt; » ;
///   - « Nouvelle demande » : les PC qui ont de l'argent à demander, « pc:&lt;client&gt; ».
///
/// SOURCE : RIG v2 2026.6.6, RIG\DLL\Processus\PROC_ORDOTPG, DataAccess\QueryBuilder.cs.
///   - LES ACTEURS (querySelectClientsWithActeurs :33-87, filtres d'OPE_NEW_CRITERES) : un compte PC actif, sa PC, un mandataire en mission (LIQ, LQJ, MDJ, RDC), le
///     juge-commissaire (JCT, JC) et le suppléant (JCS) s'il y en a.
///   - LES MONTANTS (querySelectClientsWithComptabilites :89-282) : les factures au payeur TPG sans date de demande ; les ventilations du compte sans date de demande,
///     tous payeurs. Une écriture est « active » si une demande en cours, transmise ou payée la porte. Le compte sort s'il n'a aucune facture libre, si sa PC est
///     dans une demande en cours ou transmise, ou si l'Expresso a demandé des factures au Trésor sans qu'elles soient réglées. Puis le filtre de RIG v2 :
///     la somme des écritures DISTINCTES (compte, dates, montant, active) et celle des écritures libres sont positives.
///   - Le solde de la PC est celui de tout le compte, tous payeurs (:258-274).
/// RIG v2 passe par neuf tables temporaires ; ici, un seul SELECT (LectureV2 n'accepte qu'une lecture).
/// </summary>
internal sealed class LecteurDemandesTresor : IRechercheEcran
{
    public string Procedure => "PROC_ORDOTPG";

    internal const string CritereVue = "Vue", VueNouvelle = "Nouvelle demande", VueSuivi = "Suivi des demandes", VuePc = "PC des demandes";
    internal const string CriterePc = "N° PC", CritereDemande = "N° de demande", CritereEtatPc = "État de la procédure", CriterePeriodePc = "Procédure ouverte ou clôturée",
                          CritereForfait = "Forfait", CritereMandataire = "Mandataire", CritereJuge = "Juge-commissaire", CritereSuppleant = "Juge suppléant",
                          CritereSoldeMin = "Solde minimum", CritereSoldeMax = "Solde maximum", CritereEtat = "État de la demande", CritereValidation = "Demande validée",
                          CriterePaiement = "Paiement reçu", CritereMontantMin = "Montant demandé minimum", CritereMontantMax = "Montant demandé maximum";

    internal const string GroupePc = "PC à demander au Trésor", GroupeDemandes = "Demandes au Trésor", GroupePcDemandes = "PC des demandes";
    internal const string Closes = "Clôturées", Ouvertes = "Ouvertes", Toutes = "Toutes";
    internal const string SaisieMontant = "Montant reçu";

    public IReadOnlyCollection<string> Criteres { get; } =
    [
        CritereVue, CriterePc, CritereDemande, CritereEtatPc, CriterePeriodePc, CritereForfait, CritereMandataire, CritereJuge, CritereSuppleant, CritereSoldeMin, CritereSoldeMax,
        CritereEtat, CritereValidation, CriterePaiement, CritereMontantMin, CritereMontantMax,
    ];

    /// <summary>« E » est une demande en cours, « T » transmise, « P » payée, « A » annulée (TpgDemandeTresor.cs, eTpgDemandeEtat).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Etats = new Dictionary<string, string> { ["E"] = "En cours", ["T"] = "Transmise", ["P"] = "Payée", ["A"] = "Annulée" };

    /// <summary>L'écriture portée par une demande vivante : en cours, transmise ou payée (QueryBuilder.cs:16-30).</summary>
    private const string Vivantes = "('E', 'T', 'P')";

    /// <summary>La facture <c>f</c> est portée par une demande vivante.</summary>
    internal const string FactureActive = $"""
        EXISTS (SELECT 1 FROM fac.FactureDemandeTresor AS te INNER JOIN fac.LigneDemandeTresor AS tl ON tl.Id = te.IdLigneDemandeTresor
                INNER JOIN fac.DemandeTresor AS td ON td.Id = tl.IdDemandeTresor WHERE te.NumeroFacture = f.NumeroFacture AND td.Etat IN {Vivantes})
        """;

    /// <summary>La ventilation <c>v</c> est portée par une demande vivante, comme écriture demandée ou comme paiement.</summary>
    internal const string VentilationActive = $"""
        (EXISTS (SELECT 1 FROM fac.FactureDemandeTresor AS te INNER JOIN fac.LigneDemandeTresor AS tl ON tl.Id = te.IdLigneDemandeTresor
                 INNER JOIN fac.DemandeTresor AS td ON td.Id = tl.IdDemandeTresor WHERE te.IdVentilation = v.Id AND td.Etat IN {Vivantes})
         OR EXISTS (SELECT 1 FROM fac.PaiementTresor AS tp INNER JOIN fac.LigneDemandeTresor AS tl ON tl.Id = tp.IdLigneDemandeTresor
                    INNER JOIN fac.DemandeTresor AS td ON td.Id = tl.IdDemandeTresor WHERE tp.IdVentilation = v.Id AND td.Etat IN {Vivantes}))
        """;

    // fix-ok: une seule lecture (mesuré au banc FIMP, 01/01/2027 : LectureV2 refuse plusieurs requêtes et les tables temporaires).
    private static readonly string RequetePc = $"""
        WITH factures AS (
            SELECT f.IdClient, f.DateComptabilisation, f.DateFacture, f.MontantTtc, CASE WHEN {FactureActive} THEN 1 ELSE 0 END AS Active
            FROM fac.Facture AS f INNER JOIN fac.PayeurNomme AS p ON p.Id = f.IdPayeur
            WHERE p.Abrege = 'TPG' AND f.DateDemandeTresor IS NULL /*clientf*/),
        parfacture AS (
            SELECT IdClient, SUM(CASE WHEN Active = 1 THEN MontantTtc ELSE 0 END) AS Demande, SUM(CASE WHEN Active = 0 THEN MontantTtc ELSE 0 END) AS ADemander
            FROM factures GROUP BY IdClient HAVING MIN(Active) = 0),
        anciennes AS (
            SELECT DISTINCT g.IdClient
            FROM (SELECT f.IdClient, f.DateDemandeTresor AS Jour, SUM(f.MontantTtc) AS Montant FROM fac.Facture AS f
                  WHERE f.DateDemandeTresor IS NOT NULL AND f.IdClient IN (SELECT IdClient FROM parfacture)
                    AND NOT EXISTS (SELECT 1 FROM fac.FactureDemandeTresor AS te WHERE te.NumeroFacture = f.NumeroFacture)
                  GROUP BY f.IdClient, f.DateDemandeTresor) AS g
            OUTER APPLY (SELECT SUM(v.Montant) AS Regle FROM fac.Ventilation AS v INNER JOIN fac.PayeurNomme AS p2 ON p2.Id = v.IdPayeur
                         WHERE v.IdClient = g.IdClient AND p2.Abrege = 'TPG' AND v.DateDemandeTresor = g.Jour) AS r
            WHERE g.Montant > 0 AND g.Montant > ISNULL(r.Regle, 0)),
        candidats AS (
            SELECT b.* FROM parfacture AS b
            WHERE NOT EXISTS (SELECT 1 FROM pcol.ProcedureCollective AS pe INNER JOIN fac.LigneDemandeTresor AS le ON le.IdProcedure = pe.Id
                              INNER JOIN fac.DemandeTresor AS de ON de.Id = le.IdDemandeTresor WHERE pe.IdClient = b.IdClient AND de.Etat IN ('E', 'T'))
              AND b.IdClient NOT IN (SELECT IdClient FROM anciennes)),
        ventilations AS (
            SELECT v.IdClient, e.DateComptabilisation, e.DateEncaissement, v.Montant, CASE WHEN {VentilationActive} THEN 1 ELSE 0 END AS Active
            FROM fac.Ventilation AS v INNER JOIN fac.Encaissement AS e ON e.Id = v.IdEncaissement
            WHERE v.DateDemandeTresor IS NULL AND v.IdClient IN (SELECT IdClient FROM candidats)),
        parventilation AS (
            SELECT IdClient, SUM(CASE WHEN Active = 1 THEN Montant ELSE 0 END) AS Demande, SUM(CASE WHEN Active = 0 THEN Montant ELSE 0 END) AS ADemander FROM ventilations GROUP BY IdClient),
        ecritures AS (
            SELECT f.IdClient, f.DateComptabilisation AS Comptabilisee, f.DateFacture AS Creee, f.MontantTtc AS Montant, f.Active
            FROM factures AS f WHERE f.IdClient IN (SELECT IdClient FROM candidats)
            UNION SELECT IdClient, DateComptabilisation, DateEncaissement, -Montant, Active FROM ventilations),
        retenus AS (
            SELECT IdClient, MAX(Comptabilisee) AS DerniereCompta, MIN(CASE WHEN Comptabilisee IS NULL THEN Creee END) AS PremiereNonComptabilisee,
                   MIN(CASE WHEN Comptabilisee IS NULL THEN 0 ELSE 1 END) AS ComptaOk
            FROM ecritures GROUP BY IdClient HAVING SUM(Montant) > 0 AND SUM(CASE WHEN Active = 0 THEN Montant ELSE 0 END) > 0),
        lignes AS (
            SELECT x.IdClient, x.DerniereCompta, x.PremiereNonComptabilisee, x.ComptaOk, c.Abrege, c.Nom, p.Id AS IdPc, p.NumeroProcedure, p.DateOuverture, p.DateCloture, p.EstAuForfait,
                   b.Demande - ISNULL(vb.Demande, 0) AS DejaDemande, b.ADemander - ISNULL(vb.ADemander, 0) AS ADemander,
                   ISNULL((SELECT SUM(v.Montant) FROM fac.Ventilation AS v WHERE v.IdClient = x.IdClient), 0)
                   - ISNULL((SELECT SUM(f.MontantTtc) FROM fac.Facture AS f WHERE f.IdClient = x.IdClient), 0) AS Solde,
                   {Juge("'JCT', 'JC'")} AS Juge, {Juge("'JCS'")} AS Suppleant, {Mandataires} AS Mandataires
            FROM retenus AS x INNER JOIN candidats AS b ON b.IdClient = x.IdClient LEFT JOIN parventilation AS vb ON vb.IdClient = x.IdClient
            INNER JOIN fac.ClientNomme AS c ON c.Id = x.IdClient INNER JOIN pcol.ProcedureCollective AS p ON p.IdClient = c.Id
            WHERE c.Statut = 'A' AND c.EstComptePc = 1
              AND EXISTS (SELECT 1 FROM pcol.MandataireDesigne AS g INNER JOIN pcol.MandataireNomme AS n ON n.Id = g.IdMandataireJudiciaire
                          WHERE g.IdProcedure = p.Id AND g.EstMissionTerminee = 0 AND g.FonctionOrgane IN ('LIQ', 'LQJ', 'MDJ', 'RDC') /*mandataire*/)
              /*acteurs*/)
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total FROM lignes AS l WHERE 1 = 1 /*filtres*/ ORDER BY l.IdClient, l.IdPc
        """;

    private const string Mandataires = """
        (SELECT STRING_AGG(m.Nom, ', ') FROM (SELECT DISTINCT n.Denomination AS Nom FROM pcol.MandataireDesigne AS g INNER JOIN pcol.MandataireNomme AS n ON n.Id = g.IdMandataireJudiciaire
         WHERE g.IdProcedure = p.Id AND g.EstMissionTerminee = 0 AND g.FonctionOrgane IN ('LIQ', 'LQJ', 'MDJ', 'RDC')) AS m)
        """;

    private static string Juge(string fonctions) => $"""
        (SELECT TOP (1) LTRIM(CONCAT(j.Prenom, ' ', j.Patronyme)) FROM pcol.JugeDesigne AS e INNER JOIN pcol.Juge AS j ON j.Id = e.IdMagistrat
         WHERE e.IdProcedure = p.Id AND e.EstMissionTerminee = 0 AND e.FonctionOrgane IN ({fonctions}) ORDER BY e.Ordre, e.Id)
        """;

    private const string RequeteDemandes = """
        SELECT TOP (@plafond) d.Id, d.NumeroDemande, d.Etat, d.ValideeLe, d.TransmiseLe, d.AnnuleeLe, s.Nombre, s.Demande, s.Recu, s.PayeeLe, COUNT(*) OVER () AS Total
        FROM fac.DemandeTresor AS d
        OUTER APPLY (SELECT COUNT(*) AS Nombre, ISNULL(SUM(l.TotalDemande), 0) AS Demande, ISNULL(SUM(l.TotalPaye), 0) AS Recu,
                            (SELECT MAX(pa.PayeLe) FROM fac.PaiementTresor AS pa INNER JOIN fac.LigneDemandeTresor AS lp ON lp.Id = pa.IdLigneDemandeTresor WHERE lp.IdDemandeTresor = d.Id) AS PayeeLe
                     FROM fac.LigneDemandeTresor AS l WHERE l.IdDemandeTresor = d.Id) AS s
        WHERE d.Nature = N'ProcedureCollective' /*filtres*/
        ORDER BY d.NumeroDemande DESC, d.Id DESC
        """;

    private const string RequetePcDemandes = """
        SELECT TOP (@plafond) l.Id, l.TotalDemande, l.TotalPaye, d.NumeroDemande, d.Etat, d.ValideeLe, p.NumeroProcedure, c.Nom, c.Abrege, i.NumeroRole, j.NumeroRepertoire, s.PayeeLe,
               ISNULL((SELECT SUM(v.Montant) FROM fac.Ventilation AS v WHERE v.IdClient = p.IdClient), 0)
               - ISNULL((SELECT SUM(f.MontantTtc) FROM fac.Facture AS f WHERE f.IdClient = p.IdClient), 0) AS Solde, COUNT(*) OVER () AS Total
        FROM fac.LigneDemandeTresor AS l INNER JOIN fac.DemandeTresor AS d ON d.Id = l.IdDemandeTresor
        LEFT JOIN pcol.ProcedureCollective AS p ON p.Id = l.IdProcedure LEFT JOIN fac.ClientNomme AS c ON c.Id = p.IdClient
        LEFT JOIN pcol.Decision AS j ON j.Id = l.IdDecision LEFT JOIN pcol.Instance AS i ON i.Id = j.IdInstance
        OUTER APPLY (SELECT MAX(pa.PayeLe) AS PayeeLe FROM fac.PaiementTresor AS pa INNER JOIN fac.LigneDemandeTresor AS lp ON lp.Id = pa.IdLigneDemandeTresor WHERE lp.IdDemandeTresor = d.Id) AS s
        WHERE d.Nature = N'ProcedureCollective' /*filtres*/
        ORDER BY d.NumeroDemande DESC, p.NumeroProcedure, l.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => recherche.Critere(CritereVue) == VueNouvelle ? NouvellesAsync(baseGreffe, recherche, aujourdhui, plafond, ct) : SuiviAsync(baseGreffe, recherche, aujourdhui, plafond, ct);

    private static Task<LignesLues> NouvellesAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var acteurs = new FiltresRecherche();
        var filtres = new FiltresRecherche();
        var mandataire = new FiltresRecherche();
        if (recherche.Critere(CriterePc) is { } pc) acteurs.Ajouter("p.NumeroProcedure = @pc", ("@pc", ComptesPcExpresso.NumeroPc(pc, aujourdhui) ?? pc.Trim().ToUpperInvariant()));
        else
        {
            // OPE_NEW_CRITERES : « clôturées » par défaut ; la période porte sur la clôture, sur l'ouverture, ou sur l'une des deux pour « toutes ».
            var etat = recherche.Critere(CritereEtatPc) ?? Closes;
            if (etat == Closes) acteurs.Ajouter("p.DateCloture IS NOT NULL");
            else if (etat == Ouvertes) acteurs.Ajouter("p.DateCloture IS NULL AND p.DateOuverture IS NOT NULL");
            var (du, au) = Periode(recherche.Critere(CriterePeriodePc));
            if (du is not null || au is not null)
            {
                static string Entre(string colonne) => $"({colonne} >= @pcdu AND {colonne} < @pcau)";
                acteurs.Ajouter(etat == Closes ? Entre("p.DateCloture") : etat == Ouvertes ? Entre("p.DateOuverture") : $"{Entre("p.DateCloture")} OR {Entre("p.DateOuverture")}",
                    ("@pcdu", du ?? new DateTime(1900, 1, 1)), ("@pcau", (au ?? new DateTime(9000, 1, 1)).AddDays(1)));
            }
        }
        if (CriteresConsultation.OuiNon(recherche.Critere(CritereForfait)) is { } forfait) acteurs.Ajouter("ISNULL(p.EstAuForfait, 0) = @forfait", ("@forfait", forfait));
        if (recherche.Critere(CritereMandataire) is { } m) mandataire.Ajouter("n.Abrege = @mandataire OR n.Denomination LIKE @mandatairenom", ("@mandataire", m.Trim()), ("@mandatairenom", FormeLigne.Contient(m)));
        if (recherche.Critere(CritereJuge) is { } juge) AjouterJuge(acteurs, "'JCT', 'JC'", "@juge", juge);
        if (recherche.Critere(CritereSuppleant) is { } suppleant) AjouterJuge(acteurs, "'JCS'", "@suppleant", suppleant);
        if (CriteresConsultation.Montant(recherche.Critere(CritereSoldeMin)) is { } min) filtres.Ajouter("l.Solde >= @min", ("@min", min));
        if (CriteresConsultation.Montant(recherche.Critere(CritereSoldeMax)) is { } max) filtres.Ajouter("l.Solde <= @max", ("@max", max));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            filtres.Ajouter("l.Abrege LIKE @texte OR l.Nom LIKE @texte OR l.NumeroProcedure LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        var sql = RequeteDesPc(acteurs.EnSuite, filtres.EnSuite, mandataire.EnSuite, null);
        return LectureEcran.LireAsync(baseGreffe, sql, LignePc, ct, [.. filtres.Parametres(new SqlParameter("@plafond", plafond)), .. acteurs.Parametres(), .. mandataire.Parametres()]);
    }

    /// <summary>La requête des PC à demander, complétée de ses filtres ; <paramref name="client"/> : le compte d'un geste (« @client »), sans filtre sur la procédure.</summary>
    internal static string RequeteDesPc(string acteurs, string filtres, string mandataire, string? client)
        => RequetePc.Replace("/*acteurs*/", acteurs, StringComparison.Ordinal).Replace("/*filtres*/", filtres, StringComparison.Ordinal)
                    .Replace("/*mandataire*/", mandataire, StringComparison.Ordinal).Replace("/*clientf*/", client is null ? "" : $"AND f.IdClient = {client}", StringComparison.Ordinal);

    private static void AjouterJuge(FiltresRecherche f, string fonctions, string parametre, string saisi)
        => f.Ajouter($"""
            EXISTS (SELECT 1 FROM pcol.JugeDesigne AS e INNER JOIN pcol.Juge AS j ON j.Id = e.IdMagistrat WHERE e.IdProcedure = p.Id AND e.EstMissionTerminee = 0
                    AND e.FonctionOrgane IN ({fonctions}) AND (j.Abrege = {parametre} OR j.Patronyme LIKE {parametre}nom))
            """, (parametre, saisi.Trim()), (parametre + "nom", FormeLigne.Contient(saisi)));

    private static Task<LignesLues> SuiviAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parPc = recherche.Critere(CritereVue) == VuePc;
        var f = new FiltresRecherche();
        // OPE_SUIVI_CRITERES : un numéro de PC ou de demande est le seul critère de dates et d'état ; sinon, en cours et transmises par défaut, une période de paiement ajoute les payées.
        var pc = recherche.Critere(CriterePc);
        var demande = recherche.Critere(CritereDemande);
        if (pc is not null)
        {
            var numero = ComptesPcExpresso.NumeroPc(pc, aujourdhui) ?? pc.Trim().ToUpperInvariant();
            f.Ajouter(parPc ? "p.NumeroProcedure = @pc"
                : "EXISTS (SELECT 1 FROM fac.LigneDemandeTresor AS lx INNER JOIN pcol.ProcedureCollective AS px ON px.Id = lx.IdProcedure WHERE lx.IdDemandeTresor = d.Id AND px.NumeroProcedure = @pc)", ("@pc", numero));
        }
        if (demande is not null) f.Ajouter("d.NumeroDemande = @demande", ("@demande", NumeroDemande(demande, aujourdhui)));
        var (payeDu, payeAu) = Periode(recherche.Critere(CriterePaiement));
        if (payeDu > payeAu) (payeDu, payeAu) = (payeAu, payeDu);
        if (pc is null && demande is null)
        {
            var codes = recherche.Critere(CritereEtat) is { } etat && Etats.FirstOrDefault(e => e.Value == etat).Key is { } code ? [code]
                : recherche.Critere(CritereEtat) == Toutes ? [.. Etats.Keys] : payeDu is not null || payeAu is not null ? new[] { "E", "T", "P" } : ["E", "T"];
            f.Ajouter($"d.Etat IN ({string.Join(", ", codes.Select(c => $"'{c}'"))})");
            var (du, au) = Periode(recherche.Critere(CritereValidation));
            if (du is { } d1) f.Ajouter("d.ValideeLe >= @du", ("@du", d1));
            if (au is { } d2) f.Ajouter("d.ValideeLe < @au", ("@au", d2.AddDays(1)));
        }
        if (payeDu is { } p1) f.Ajouter("s.PayeeLe >= @payedu", ("@payedu", p1));
        if (payeAu is { } p2) f.Ajouter("s.PayeeLe < @payeau", ("@payeau", p2.AddDays(1)));
        var montant = parPc ? "(SELECT SUM(lm.TotalDemande) FROM fac.LigneDemandeTresor AS lm WHERE lm.IdDemandeTresor = d.Id)" : "s.Demande";
        if (CriteresConsultation.Montant(recherche.Critere(CritereMontantMin)) is { } min) f.Ajouter($"{montant} >= @min", ("@min", min));
        if (CriteresConsultation.Montant(recherche.Critere(CritereMontantMax)) is { } max) f.Ajouter($"{montant} <= @max", ("@max", max));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter(parPc ? "d.NumeroDemande LIKE @texte OR p.NumeroProcedure LIKE @texte OR c.Nom LIKE @texte"
                : """
                  d.NumeroDemande LIKE @texte OR EXISTS (SELECT 1 FROM fac.LigneDemandeTresor AS lt INNER JOIN pcol.ProcedureCollective AS pt ON pt.Id = lt.IdProcedure
                  INNER JOIN fac.ClientNomme AS ct ON ct.Id = pt.IdClient WHERE lt.IdDemandeTresor = d.Id AND (pt.NumeroProcedure LIKE @texte OR ct.Nom LIKE @texte))
                  """, ("@texte", FormeLigne.Contient(recherche.Texte)));
        return LectureEcran.LireAsync(baseGreffe, (parPc ? RequetePcDemandes : RequeteDemandes).Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal),
            parPc ? LignePcDemandee : LigneDemande, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    internal static (DateTime? Du, DateTime? Au) Periode(string? periode)
    {
        var bornes = (periode ?? "").Split('|');
        return (CriteresConsultation.Date(bornes[0])?.Date, CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null)?.Date);
    }

    /// <summary>« 12 » se lit 2027TPG0012 : le numéro complété de l'année et de la série (OPE_SUIVI_CRITERES).</summary>
    internal static string NumeroDemande(string saisi, DateTime aujourdhui)
    {
        var s = saisi.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && s.Length <= 4 ? $"{aujourdhui.Year}TPG{n:0000}" : s;
    }

    private static LigneLue LignePc(SqlDataReader r)
    {
        var comptaOk = CriteresConsultation.EntierDe(r, "ComptaOk") == 1;
        var deja = CriteresConsultation.Decimal(r, "DejaDemande") ?? 0m;
        return new LigneLue($"PC {FormeLigne.Texte(r, "NumeroProcedure")}",
            FormeLigne.Joindre(FormeLigne.Texte(r, "Nom"), $"à demander {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "ADemander") ?? 0m)}",
                deja == 0 ? "" : $"déjà demandé {CriteresConsultation.Euros(deja)}", $"solde PC {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "Solde") ?? 0m)}",
                comptaOk ? $"comptabilisée le {FormeLigne.Date(FormeLigne.DateDe(r, "DerniereCompta"))}" : $"non comptabilisée depuis le {FormeLigne.Date(FormeLigne.DateDe(r, "PremiereNonComptabilisee"))}",
                FormeLigne.DateDe(r, "DateCloture") is { } cloture ? $"clôturée le {FormeLigne.Date(cloture)}" : $"ouverte le {FormeLigne.Date(FormeLigne.DateDe(r, "DateOuverture"))}",
                FormeLigne.Texte(r, "Juge") is { Length: > 0 } juge ? $"juge {juge}" : "sans juge", FormeLigne.Texte(r, "Suppleant") is { Length: > 0 } s ? $"suppléant {s}" : "",
                $"mandataire {FormeLigne.Texte(r, "Mandataires")}"),
            GroupePc, "AFaire", [])
        { Id = "pc:" + FormeLigne.Texte(r, "IdClient") };
    }

    private static string EtatLigne(string etat) => etat switch { "E" => "AFaire", "T" => "EnCours", "P" => "Validee", _ => "Rejetee" };

    private static LigneLue LigneDemande(SqlDataReader r)
    {
        var etat = FormeLigne.Texte(r, "Etat").Trim();
        var nombre = CriteresConsultation.EntierDe(r, "Nombre") ?? 0;
        decimal demande = CriteresConsultation.Decimal(r, "Demande") ?? 0m, recu = CriteresConsultation.Decimal(r, "Recu") ?? 0m;
        return new LigneLue($"Demande {FormeLigne.Texte(r, "NumeroDemande").Trim()}",
            FormeLigne.Joindre(Etats.GetValueOrDefault(etat, etat), $"du {FormeLigne.Date(FormeLigne.DateDe(r, "ValideeLe"))}",
                FormeLigne.DateDe(r, "TransmiseLe") is { } t ? $"transmise le {FormeLigne.Date(t)}" : "", FormeLigne.DateDe(r, "PayeeLe") is { } p ? $"payée le {FormeLigne.Date(p)}" : "",
                etat == "A" && FormeLigne.DateDe(r, "AnnuleeLe") is { } a ? $"annulée le {FormeLigne.Date(a)}" : "", $"{nombre} PC",
                $"demandé {CriteresConsultation.Euros(demande)}", $"reçu {CriteresConsultation.Euros(recu)}", $"solde {CriteresConsultation.Euros(recu - demande)}"),
            GroupeDemandes, EtatLigne(etat), [])
        { Id = "d:" + FormeLigne.Texte(r, "Id") };
    }

    private static LigneLue LignePcDemandee(SqlDataReader r)
    {
        var etat = FormeLigne.Texte(r, "Etat").Trim();
        decimal demande = CriteresConsultation.Decimal(r, "TotalDemande") ?? 0m, recu = CriteresConsultation.Decimal(r, "TotalPaye") ?? 0m;
        var saisies = new Dictionary<string, string>();
        if (etat == "T" && demande > recu) saisies[SaisieMontant] = CriteresConsultation.MontantFiche(demande - recu);
        return new LigneLue($"PC {FormeLigne.Texte(r, "NumeroProcedure")}",
            FormeLigne.Joindre(FormeLigne.Texte(r, "Nom"), $"demande {FormeLigne.Texte(r, "NumeroDemande").Trim()} ({Etats.GetValueOrDefault(etat, etat).ToLowerInvariant()})",
                FormeLigne.Texte(r, "NumeroRole") is { Length: > 0 } role ? $"ordonnance {role}" : "", FormeLigne.Texte(r, "NumeroRepertoire") is { Length: > 0 } minute ? $"minute {minute}" : "",
                $"demandé {CriteresConsultation.Euros(demande)}", $"reçu {CriteresConsultation.Euros(recu)}", $"solde PC {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "Solde") ?? 0m)}"),
            GroupePcDemandes, EtatLigne(etat), [])
        { Id = "o:" + FormeLigne.Texte(r, "Id"), Saisies = saisies };
    }
}

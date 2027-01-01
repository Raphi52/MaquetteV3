using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA GESTION DES COMPTES PC, L'AFFECTATION DE LEURS ÉCRITURES, LEURS TIERS PAYEURS ET LA VENTILATION DE LEUR COÛT DANS L'EXPRESSO (lot 24 du
// plan-0b5d53ce, « Expresso 5/6 », 10/12/2026). Descripteurs : Pont/EcransGeneres/ExpressoPc.cs ; mode d'emploi : EcrivainEcran.cs (une
// transaction par geste, le journal des gestes, les contrôles avant toute écriture, les champs et lignes en rouge). Ce que ces écrans partagent
// avec les autres comptes PC (numéro de PC, payeurs, demande FACT d'Expresso) : ComptesPcExpresso (EcrivainComptesPc.cs).
// SOURCE FAISANT FOI : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso -- frmReleveCptePC.frm (« Gestion des comptes PC »),
// frmPCChangePyeur.frm (« Gestion de l'affectation des écritures »), frmRecapPCPyeur.frm (« Visualisation des écritures affectées au tiers payeur
// débiteur »), frmPCReppart.frm (« Ventilation du coût des PC ») ; le relevé de compte PC : D:\RigApplication\Source\VB6\Bin Ult Cliente\
// CLI_FACTURATION\ModRelCptePC.bas (LancerRelCptePC, appelé par CLI_EDIT_CRYSTAL.LancerEdition("RelCptePC", …)).
// LES ÉTATS : RIG v2 les ouvre en Crystal sur le poste ; la V3 n'a pas de générateur Crystal : elle les pose dans la file des éditions
// (EditionsEtatsV2.PoserAsync, comme l'état des comptes PC), leur REQUETE relisant les lignes que RIG v2 range dans sa table temporaire.
// ============================================================

/// <summary>Les factures, leurs lignes, les ventilations et les encaissements de la V3 sous les noms de colonnes de RIG v2 : une requête posée dans la file des
/// éditions (écrite pour les états de RIG v2) se joue ainsi à l'identique sur la V3.</summary>
internal static class TablesPieces
{
    internal const string Factures = """
        (SELECT NumeroFacture AS FACTU_NUMERO_FACTURE, IdClient AS FACTU_ID_CLIEN, IdPayeur AS FACTU_ID_PYEUR, DateFacture AS FACTU_DATE_CREATION,
                MontantTtc AS FACTU_MONTANT_TTC, MontantTva AS FACTU_MONTANT_TVA, ReferenceClient AS FACTU_REFERENCES_CLIENT FROM fac.Facture)
        """;

    internal const string Articles = """
        (SELECT Id AS ARTUT_ID_ARTUT, NumeroFacture AS ARTUT_NUMERO_FACTURE, IdClient AS ARTUT_ID_CLIEN, CodeArticle AS ARTUT_CODE_ARTICLE, Libelle AS ARTUT_LIBELLE,
                Commentaire AS ARTUT_COMMENTAIRE, PrixUnitaire AS ARTUT_PRIX_UHT, Quantite AS ARTUT_QUANTITE, MontantBodacc AS ARTUT_MONTANT_BODACC,
                MontantInpi AS ARTUT_MONTANT_INPI, MontantAutre AS ARTUT_MONTANT_AUTRE FROM fac.LigneFacture)
        """;

    internal const string Ventilations = """
        (SELECT IdEncaissement AS VENTI_ID_ENCMT, IdClient AS VENTI_ID_CLIEN, IdPayeur AS VENTI_ID_PYEUR, Montant AS VENTI_MONTANT,
                DateVentilation AS VENTI_DATE_VENTILATION FROM fac.Ventilation)
        """;

    internal const string Encaissements = "(SELECT Id AS ENCMT_ID_ENCMT, NumeroTitre AS ENCMT_NUMERO_TITRE, ModePaiement AS ENCMT_MODE_PAIEMENT FROM fac.Encaissement)";
}

/// <summary>
/// Le RELEVÉ DE COMPTE PC (ModRelCptePC.bas LancerRelCptePC :15-507), posé dans la file des éditions. Une liste de comptes, chacun avec un
/// tiers payeur précis (« Idclt¨IdPayeur ») ou non (le payeur par défaut de la PC, :159-187) ; les options de Param2 (:22-28) : partiel (seules
/// les écritures du payeur précis), une période (du … au), le type d'édition (« D » détaillé : Expresso_RelCptePC.rpt ; sinon
/// Expresso_RelCptePCMini.rpt, :319-323) ; la lettre d'envoi (strAvecLettre : 0 sans, 1 au client, 2 au payeur, 3 au liquidateur, 4 à
/// l'administrateur, 5 au CEP). Les lignes de ##RELCPTEPC (:91-121) : « R » le solde avant la période (m_InsererSolde :577-624 : « SOLDE AU … »,
/// débit ou crédit), « A »/« T » les articles des factures (m_InsererArticle :666-800 : frais de greffe = PUHT × quantité, BODACC, INPI, autres
/// débours ; la TVA, le débit et le solde de la facture sur son premier article), « E » les ventilations (m_InsererVenti :826-930 : le crédit),
/// et « AUCUNE ECRITURE » pour un compte vide (m_InsererLigneVide :626-664), triées par date. Le titre : « Relevé partiel du … au … », « Relevé
/// partiel arrêté au … », « Relevé partiel » (:326-343), sinon celui de la fenêtre, « Relevé de compte PC ».
/// ÉCARTS NOMMÉS : le libellé d'un article est son libellé et son commentaire (RIG v2 y ajoute la quantité et sa motivation, :708-726) ; l'adresse
/// du client et du payeur ne sont pas dans la requête (le générateur les relit de leur fiche) ; l'envoi par courriel (EnvoyerReleveParMail) n'est
/// pas fait : la V3 n'appelle aucun service extérieur.
/// </summary>
internal static class RelevesComptesPc
{
    internal sealed record Compte(int Client, int? Payeur);

    internal sealed record Options(bool Partiel, DateTime? Du, DateTime Au, bool Synthetique, string AvecLettre);

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    internal static string Jour(DateTime d) => d.ToString("dd MMMM yyyy", Francais);

    /// <summary>Le titre de l'état (:326-343).</summary>
    internal static string Titre(Options o, DateTime aujourdhui)
        => o.Du is { } du ? $"Relevé partiel du {Jour(du)} au {Jour(o.Au)}"
           : o.Au.Date < aujourdhui.Date ? $"Relevé partiel arrêté au {Jour(o.Au)}"
           : o.Partiel ? "Relevé partiel" : "Relevé de compte PC";

    /// <summary>La requête des lignes du relevé, sur les tables de RIG v2 (<paramref name="v2"/> : celle que le générateur relit) ou de la V3.</summary>
    internal static string Requete(IReadOnlyList<Compte> comptes, Options o, bool v2, string? top = null)
    {
        string client = v2 ? "(SELECT CLIEN_ID_CLIEN AS ID, CLIEN_ABREGE AS ABREGE, CLIEN_NOM AS NOM, CLIEN_SEUIL_COMPTE AS SEUIL FROM CLIENT)"
                                                  : "(SELECT Id AS ID, Abrege AS ABREGE, Nom AS NOM, SeuilCompte AS SEUIL FROM fac.ClientNomme)",
               payeurs = v2 ? "PAYEUR" : "(SELECT Id AS PYEUR_ID_PYEUR, Abrege AS PYEUR_ABREGE FROM fac.Payeur)";
        // Les pièces sous leurs noms de RIG v2 : la requête est la même, sur leurs tables neuves.
        string factures = v2 ? "FACTURE" : TablesPieces.Factures, articles = v2 ? "ARTICLE_UTILISE" : TablesPieces.Articles,
               ventilations = v2 ? "VENTILATION" : TablesPieces.Ventilations, encaissements = v2 ? "ENCAISSEMENT" : TablesPieces.Encaissements;
        string I(int n) => n.ToString(CultureInfo.InvariantCulture);
        var valeurs = string.Join(", ", comptes.Select(c => $"({I(c.Client)}, {(c.Payeur is { } p ? I(p) : "NULL")})"));
        var fin = $"'{o.Au:yyyy-MM-dd} 23:59:59'";
        var debut = o.Du is { } du ? $"'{du:yyyy-MM-dd} 00:00:00'" : null;
        var periodeFacture = $" AND f.FACTU_DATE_CREATION <= {fin}" + (debut is null ? "" : $" AND f.FACTU_DATE_CREATION >= {debut}");
        var periodeVentil = $" AND v.VENTI_DATE_VENTILATION <= {fin}" + (debut is null ? "" : $" AND v.VENTI_DATE_VENTILATION >= {debut}");
        var payeurFacture = o.Partiel ? " AND (l.PAYEUR IS NULL OR f.FACTU_ID_PYEUR = l.PAYEUR)" : "";
        var payeurVentil = o.Partiel ? " AND (l.PAYEUR IS NULL OR v.VENTI_ID_PYEUR = l.PAYEUR)" : "";
        var solde = debut is null ? "" : $"""
             SELECT 'R' AS TYPELIGNE, CAST({debut} AS datetime) AS DATELIGNE, '' AS NUM_FACTURE, 'SOLDE AU {o.Du:dd/MM/yyyy}' AS LIBELLELIGNE, CAST(NULL AS decimal(13,3)) AS FRAISGREFFE,
                    CAST(NULL AS decimal(13,3)) AS BODACC, CAST(NULL AS decimal(13,3)) AS INPI, CAST(NULL AS decimal(13,3)) AS AUTRESDEBOURS, CAST(NULL AS decimal(13,3)) AS TVA,
                    CASE WHEN so.SOLDE < 0 THEN -so.SOLDE ELSE 0 END AS DEBIT, CASE WHEN so.SOLDE < 0 THEN 0 ELSE so.SOLDE END AS CREDIT, so.SOLDE AS SOLDELIGNE,
                    ' ' AS REFERENCE, ISNULL(pd.PYEUR_ABREGE, '') AS PAYEUR
             FROM (SELECT ISNULL((SELECT SUM(VENTI_MONTANT) FROM {ventilations} AS vs WHERE VENTI_ID_CLIEN = l.CLIENT AND VENTI_DATE_VENTILATION < {debut}), 0)
                        - ISNULL((SELECT SUM(FACTU_MONTANT_TTC) FROM {factures} AS fs WHERE FACTU_ID_CLIEN = l.CLIENT AND FACTU_DATE_CREATION < {debut}), 0) AS SOLDE) AS so
             UNION ALL
            """;
        return $"""
            SELECT {top}'{o.AvecLettre}' AS AVEC_LETTRE, c.ABREGE AS ABREGE_CLIEN, pc.NUM_PC, c.NOM AS NOM_CLIEN, ISNULL(pd.PYEUR_ABREGE, '') AS ABREGE_PAYEUR,
                   '{(o.Partiel ? "1" : "0")}' AS PARTIEL, x.TYPELIGNE, x.DATELIGNE, x.NUM_FACTURE, x.LIBELLELIGNE, x.FRAISGREFFE, x.BODACC, x.INPI, x.AUTRESDEBOURS,
                   x.TVA, x.DEBIT, x.CREDIT, x.SOLDELIGNE, x.REFERENCE, x.PAYEUR, ISNULL(c.SEUIL, 0) AS PROVISION
            FROM (VALUES {valeurs}) AS l(CLIENT, PAYEUR)
            INNER JOIN {client} AS c ON c.ID = l.CLIENT
            OUTER APPLY (SELECT TOP (1) p.PRCLL_NUM_PC AS NUM_PC, p.PRCLL_ID_PYEUR FROM {LecteurEtatComptesPc.Procedures(v2)} AS p WHERE p.PRCLL_ID_CLIEN = l.CLIENT ORDER BY p.PRCLL_ID_PRCLL) AS pc
            LEFT JOIN {payeurs} AS pd ON pd.PYEUR_ID_PYEUR = ISNULL(l.PAYEUR, pc.PRCLL_ID_PYEUR)
            CROSS APPLY (
            {solde}
                SELECT CASE WHEN ar.TypeArticle = 'TI' THEN 'T' ELSE 'A' END, f.FACTU_DATE_CREATION, f.FACTU_NUMERO_FACTURE,
                       LEFT(LTRIM(RTRIM(ISNULL(u.ARTUT_LIBELLE, '') + CASE WHEN ISNULL(u.ARTUT_COMMENTAIRE, '') IN ('', '.') THEN '' ELSE ' ' + u.ARTUT_COMMENTAIRE END)), 512),
                       u.ARTUT_PRIX_UHT * u.ARTUT_QUANTITE, u.ARTUT_MONTANT_BODACC, u.ARTUT_MONTANT_INPI, u.ARTUT_MONTANT_AUTRE,
                       CASE WHEN u.RANG = 1 THEN f.FACTU_MONTANT_TVA ELSE 0 END, CASE WHEN u.RANG = 1 THEN f.FACTU_MONTANT_TTC ELSE 0 END, 0,
                       CASE WHEN u.RANG = 1 THEN -f.FACTU_MONTANT_TTC ELSE 0 END,
                       CASE WHEN LTRIM(RTRIM(ISNULL(f.FACTU_REFERENCES_CLIENT, ''))) = '' THEN ' ' ELSE ' (' + LTRIM(RTRIM(f.FACTU_REFERENCES_CLIENT)) + ')' END,
                       ISNULL(pf.PYEUR_ABREGE, '')
                FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY ARTUT_NUMERO_FACTURE ORDER BY ARTUT_ID_ARTUT) AS RANG FROM {articles} AS arts) AS u
                INNER JOIN {factures} AS f ON f.FACTU_NUMERO_FACTURE = u.ARTUT_NUMERO_FACTURE
                LEFT JOIN {payeurs} AS pf ON pf.PYEUR_ID_PYEUR = f.FACTU_ID_PYEUR
                OUTER APPLY (SELECT TOP (1) {(v2 ? "ARTCL_TYPE_ARTICLE AS TypeArticle FROM ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG" : "TypeArticle FROM fac.Article WHERE CodeArticle")} = u.ARTUT_CODE_ARTICLE) AS ar
                WHERE f.FACTU_ID_CLIEN = l.CLIENT{payeurFacture}{periodeFacture}
                UNION ALL
                SELECT 'E', v.VENTI_DATE_VENTILATION, '',
                       CASE WHEN ISNULL(e.ENCMT_NUMERO_TITRE, '') = '' THEN 'Encaissement' ELSE 'Encaissement n° ' + e.ENCMT_NUMERO_TITRE END
                       + CASE WHEN ISNULL(e.ENCMT_MODE_PAIEMENT, '') = '' THEN '' ELSE ' (' + e.ENCMT_MODE_PAIEMENT + ')' END,
                       NULL, NULL, NULL, NULL, NULL, 0, v.VENTI_MONTANT, v.VENTI_MONTANT, ' ', ISNULL(pv.PYEUR_ABREGE, '')
                FROM {ventilations} AS v INNER JOIN {encaissements} AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
                LEFT JOIN {payeurs} AS pv ON pv.PYEUR_ID_PYEUR = v.VENTI_ID_PYEUR
                WHERE v.VENTI_ID_CLIEN = l.CLIENT{payeurVentil}{periodeVentil}
                UNION ALL
                SELECT 'R', CAST({fin} AS datetime), '', 'AUCUNE ECRITURE', NULL, NULL, NULL, NULL, NULL,
                       CASE WHEN sv.SOLDE < 0 THEN -sv.SOLDE ELSE 0 END, CASE WHEN sv.SOLDE < 0 THEN 0 ELSE sv.SOLDE END, sv.SOLDE, ' ', ISNULL(pd.PYEUR_ABREGE, '')
                FROM (SELECT ISNULL((SELECT SUM(VENTI_MONTANT) FROM {ventilations} AS vs WHERE VENTI_ID_CLIEN = l.CLIENT), 0)
                           - ISNULL((SELECT SUM(FACTU_MONTANT_TTC) FROM {factures} AS fs WHERE FACTU_ID_CLIEN = l.CLIENT), 0) AS SOLDE) AS sv
                WHERE NOT EXISTS (SELECT 1 FROM {factures} AS f WHERE f.FACTU_ID_CLIEN = l.CLIENT{payeurFacture}{periodeFacture})
                  AND NOT EXISTS (SELECT 1 FROM {ventilations} AS v WHERE v.VENTI_ID_CLIEN = l.CLIENT{payeurVentil}{periodeVentil})
            ) AS x(TYPELIGNE, DATELIGNE, NUM_FACTURE, LIBELLELIGNE, FRAISGREFFE, BODACC, INPI, AUTRESDEBOURS, TVA, DEBIT, CREDIT, SOLDELIGNE, REFERENCE, PAYEUR)
            {(top is null ? "ORDER BY x.DATELIGNE" : "")}
            """;
    }

    /// <summary>Pose le relevé de <paramref name="comptes"/> dans la file des éditions ; sans compte, le refus de RIG v2 (:462).</summary>
    internal static async Task<IssueGeste> PoserAsync(GesteEnCours geste, IReadOnlyList<Compte> comptes, Options o, CancellationToken ct)
    {
        if (comptes.Count == 0) return IssueGeste.Refuser("Aucune PC n'est sélectionnée dans la liste.");
        int n = 0;
        decimal solde = 0m;
        await using (var r = await geste.LireAsync($"SELECT COUNT(*), ISNULL(SUM(ISNULL(x.CREDIT, 0) - ISNULL(x.DEBIT, 0)), 0) FROM ({Requete(comptes, o, v2: false, "TOP (100) PERCENT ")}) AS x", ct))
            if (await r.ReadAsync(ct)) { n = r.GetInt32(0); solde = Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture); }
        if (n == 0) return IssueGeste.Refuser("Aucun enregistrement ne correspond aux critères choisis");
        var titre = Titre(o, geste.Maintenant);
        var rpt = o.Synthetique ? "Expresso_RelCptePCMini.rpt" : "Expresso_RelCptePC.rpt";
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("RELCPTEPC", titre, rpt, Requete(comptes, o, v2: true), n, solde), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre} : {comptes.Count} compte{(comptes.Count > 1 ? "s" : "")}, {n} ligne{(n > 1 ? "s" : "")}, solde {CriteresConsultation.Euros(solde)}, " +
                                   $"placé dans la file des éditions ({(o.Synthetique ? "synthétique" : "détaillé")}{(o.AvecLettre == "0" ? "" : ", avec lettre d'envoi")}).",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null,
                new { Etat = rpt, Comptes = comptes.Count, Lignes = n, Solde = solde, o.Partiel, Du = o.Du, Au = o.Au, Lettre = o.AvecLettre })], [cle])
            { Editions = [edition] };
    }
}

/// <summary>
/// « Gestion des comptes PC » (PROC_RELCPTEPC) : les comptes PC (frmReleveCptePC.frm m_RemplirLsv :2676-2992) -- les clients compte PC du groupe
/// PC qui reçoivent un relevé (CLIEN_RELEVE_FACTURE), actifs par défaut (cboEtat « Actifs » ; « Tous », « En sommeil »), du compte … au compte
/// (l'abrégé ; un numéro de PC « 26RJ0080 » se lit 26RJ0080), d'un tiers payeur (celui de la PC ; « Pas de payeur » : aucun), d'un SIREN, au solde
/// de … à … ; une ligne par compte (la première PC du compte, :2929-2931), son payeur, son solde (encaissé - facturé TTC) à la date d'arrêté et sa
/// provision (CLIEN_SEUIL_COMPTE). État : débiteur (solde négatif) « À provisionner », créditeur « Créditeur », soldé « Soldé ». Id : le client.
/// Les critères de l'écran récent de RIG v2 (PROC_GPCCP 2026.6.6, 01/01/2027) -- « Préventions » (groupe PR), l'état, le type et la clôture de la procédure, ses dates,
/// l'impécuniosité, les payeurs débiteurs -- : ComptesPcGpc (ComptesPcGpc.cs).
/// </summary>
internal sealed class LecteurGestionComptesPc : IRechercheEcran
{
    public string Procedure => "PROC_RELCPTEPC";

    internal const string CritereDu = "Du compte", CritereAu = "Au compte", CritereEtat = "Etat", CritereTiers = "Tiers payeur", CritereSoldeDe = "Solde de",
                          CritereSoldeA = "Solde à", CritereArrete = "Date d'arrêté", CritereSiren = "N° Siren", Groupe = "Comptes PC", GroupePreventions = "Préventions";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDu, CritereAu, CritereEtat, CritereTiers, CritereSoldeDe, CritereSoldeA, CritereArrete, CritereSiren, .. ComptesPcGpc.Criteres];

    /// <summary>La requête des comptes, et la date d'arrêté (23:59:59) : relue par l'écran et par les gestes (le solde des comptes cochés).</summary>
    internal static string Requete(string filtres) => $"""
        SELECT TOP (@plafond) x.*, COUNT(*) OVER () AS Total FROM (
            SELECT c.Id, c.Abrege, c.Nom, c.Statut, ISNULL(c.SeuilCompte, 0) AS Seuil, p.NumeroProcedure AS PRCLL_NUM_PC, p.Id AS PRCLL_ID_PRCLL, py.Abrege AS PYEUR_ABREGE,
                   RTRIM(c.Groupe) AS Groupe, p.EstAuForfait,
                   ISNULL((SELECT SUM(v.Montant) FROM fac.Ventilation AS v WHERE v.IdClient = c.Id AND v.DateVentilation <= @arrete), 0)
                   - ISNULL((SELECT SUM(f.MontantTtc) FROM fac.Facture AS f WHERE f.IdClient = c.Id AND f.DateFacture <= @arrete), 0) AS Solde
            FROM fac.ClientNomme AS c
            OUTER APPLY (SELECT TOP (1) x.* FROM (
                    SELECT pc.NumeroProcedure, pc.Id, pc.IdPayeur, pc.IdIdentite, pc.EstAuForfait, pc.EstExterieure, pc.Solution, pc.SecondeSolution, pc.MotifCloture, pc.DateCloture, pc.DateSauvegarde,
                           pc.DateOuverture, COALESCE(pc.DateOuverture, pc.DateSauvegarde, pc.DateRetablissementProfessionnel) AS Ouverture
                    FROM pcol.ProcedureCollective AS pc WHERE c.Groupe = 'PC' AND pc.IdClient = c.Id
                    UNION ALL
                    SELECT pv.NumeroPrevention, pv.Id, pv.IdPayeur, pv.IdIdentite, CAST(0 AS bit), CAST(0 AS bit), pv.Solution, pv.SecondeSolution, pv.MotifCloture, pv.DateCloture, NULL,
                           pv.DateOuverture, pv.DateOuverture
                    FROM pcol.Prevention AS pv WHERE c.Groupe = 'PR' AND pv.IdClient = c.Id) AS x ORDER BY x.Id) AS p
            LEFT JOIN fac.PayeurNomme AS py ON py.Id = p.IdPayeur
            WHERE c.EstComptePc = 1 AND c.Groupe IN ('PC', 'PR') AND c.ReleveFacture = 1 {filtres}
        ) AS x WHERE 1 = 1 /*solde*/
        ORDER BY x.Abrege
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        ComptesPcGpc.Filtrer(f, recherche);
        var etat = recherche.Critere(CritereEtat)?.Trim() ?? "Actifs";
        if (etat.StartsWith("Actif", StringComparison.OrdinalIgnoreCase)) f.Ajouter("ISNULL(c.Statut, '') <> 'S'");
        else if (etat.StartsWith("En sommeil", StringComparison.OrdinalIgnoreCase)) f.Ajouter("c.Statut = 'S'");
        if (recherche.Critere(CritereDu) is { } du) f.Ajouter("c.Abrege >= @du", ("@du", ComptesPcExpresso.AbregeCompte(du, aujourdhui)));
        if (recherche.Critere(CritereAu) is { } au) f.Ajouter("c.Abrege <= @au", ("@au", ComptesPcExpresso.AbregeCompte(au, aujourdhui)));
        if (recherche.Critere(CritereTiers)?.Trim() is { Length: > 0 } tiers)
        {
            if (tiers.Equals("Pas de payeur", StringComparison.OrdinalIgnoreCase)) f.Ajouter("py.Id IS NULL");
            else if (tiers.Equals("DEBITEUR", StringComparison.OrdinalIgnoreCase)) f.Ajouter("py.EstPrincipal = 0");
            else f.Ajouter("py.Abrege = @tiers", ("@tiers", tiers.ToUpperInvariant()));
        }
        if (recherche.Critere(CritereSiren)?.Trim() is { Length: > 0 } siren)
            f.Ajouter("p.IdIdentite IN (SELECT Id FROM rcs.Identite WHERE SirenDeclare LIKE @siren)", ("@siren", FormeLigne.Contient(siren)));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(c.Abrege LIKE @texte OR c.Nom LIKE @texte OR p.NumeroProcedure LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        var bornes = new List<string>();
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@arrete", Arrete(recherche, aujourdhui)) };
        if (CriteresConsultation.Montant(recherche.Critere(CritereSoldeDe)) is { } de) { bornes.Add("AND x.Solde >= @soldeDe"); parametres.Add(new("@soldeDe", de)); }
        if (CriteresConsultation.Montant(recherche.Critere(CritereSoldeA)) is { } a) { bornes.Add("AND x.Solde <= @soldeA"); parametres.Add(new("@soldeA", a)); }
        return await LectureEcran.LireAsync(baseGreffe, Requete(f.EnSuite).Replace("/*solde*/", string.Join(" ", bornes), StringComparison.Ordinal), Ligne, ct,
            f.Parametres([.. parametres]));
    }

    /// <summary>La date d'arrêté (DtpFin, aujourd'hui par défaut), à 23:59:59 (CDInf).</summary>
    internal static DateTime Arrete(RechercheEcran recherche, DateTime aujourdhui)
        => (CriteresConsultation.Date(recherche.Critere(CritereArrete)) ?? aujourdhui).Date.AddDays(1).AddSeconds(-1);

    private static LigneLue Ligne(SqlDataReader r)
    {
        var solde = CriteresConsultation.Decimal(r, "Solde") ?? 0m;
        var seuil = CriteresConsultation.Decimal(r, "Seuil") ?? 0m;
        var numPc = FormeLigne.Texte(r, "PRCLL_NUM_PC");
        var payeur = FormeLigne.Texte(r, "PYEUR_ABREGE");
        var prevention = FormeLigne.Texte(r, "Groupe") == "PR";
        return new LigneLue(FormeLigne.Texte(r, "Abrege"),
            FormeLigne.Joindre(prevention ? numPc.Length > 0 ? $"prévention {numPc}" : "pas de prévention" : numPc.Length > 0 ? $"PC {numPc}" : "pas de PC métier", FormeLigne.Texte(r, "Nom"), payeur.Length > 0 ? $"payeur {payeur}" : "Pas de payeur",
                $"solde {CriteresConsultation.Euros(solde)}", seuil != 0 ? $"provision {CriteresConsultation.Euros(seuil)}" : null,
                FormeLigne.Texte(r, "Statut") == "S" ? "en sommeil" : null),
            prevention ? GroupePreventions : Groupe, solde == 0 ? "Validee" : solde < 0 ? "AFaire" : "EnCours", [])
        { Id = FormeLigne.Texte(r, "Id") };
    }
}

/// <summary>
/// « Gestion des comptes PC » (PROC_RELCPTEPC, frmReleveCptePC.frm) : les gestes sur les comptes cochés. Les messages et questions sont ceux de
/// RIG v2, au mot près ; une question de RIG v2 est la confirmation du geste (descripteur).
///   - « VISUALISER » : un relevé PDF par compte coché, ou un par tiers payeur (« Un état par tiers payeur »), détaillé ou synthétique, depuis une date, arrêté à une date, avec
///     ou sans lettre d'envoi ; « IMPRIMER LA SÉLECTION » : le détail des comptes cochés sur un seul document -- ComptesPcGpc (PROC_GPCCP de RIG v2 2026.6.6) ;
///   - « METTRE EN SOMMEIL » (cmdSommeil_Click :2240-2321) : les comptes soldés (« UPDATE CLIENT SET CLIEN_STATUT = 'S', CLIEN_DATE_DERNIERE_MODIF,
///     clien_id_utlst ») ; un compte non soldé est ignoré, en rouge ; tous non soldés : « Ce compte n'est pas soldé. Le traitement est annulé. » ;
///   - « PASSER TOUTES LES ÉCRITURES À » (cmdToutTPG_Click :2323-2443) : le tiers payeur saisi (un payeur principal ou DEBITEUR, créé s'il manque :
///     CreateDebiteur) sur les factures et ventilations non demandées au Trésor, et comme payeur par défaut de la PC ; un compte sans PC est ignoré ;
///   - « PERTE/PROFIT » (cmdSolder_Click :1989-2238) : les modes EXPRESSO_MODE_PAIEMENT_PERTE et _PROFIT (« Le mode de paiement PERTE n'a pas été
///     paramétré. ») ; pour chaque compte au solde non nul à la date d'arrêté : l'affaire « Solde du compte PC : &lt;id&gt;) », son arrivée AUT, sa demande
///     FACT « SOLDE du Cmpt PC d'ID &lt;id&gt; » validée, l'encaissement « Regul pour solde » (payeur : l'intitulé du greffe ; mode PROFIT pour un solde
///     créditeur, PERTE sinon ; montant = -solde) et sa ventilation au payeur de la PC ;
///   - « APPLIQUER PROVISION » (cmdProvision_Click :1624-1682) : « UPDATE CLIENT SET CLIEN_SEUIL_COMPTE = … » sur les comptes cochés ;
///   - « PROVISIONNER » (mnuNewEncaiss_Click :3409-3419, AjoutProvision :4222-4380) : UN compte actif (« Cette opération est interdite sur un compte en
///     sommeil. ») ; l'affaire « VENTILATION du compte client : &lt;abrégé&gt; », sa demande « VENTILATION du Cmpt &lt;abrégé&gt; », puis l'encaissement saisi
///     (ULT_CLI_ENCMT_EVOL en ajout : mode, montant, payeur, banque, titre -- les contrôles de la provision multi-compte) ventilé sur le compte ;
///   - « PORTER UNE FACTURE » (mnuNewFacture_Click :3791-3843, m_NouvelleFactTotal :4007-4115) : UN compte actif ; la facture de la saisie rapide de
///     factures PC (PROC_FACTPCMASSE, même affaire FACT et même facture), jouée dans la transaction du geste (GesteEnCours.Pour) ;
///   - « AVOIR GLOBAL » et « AVOIR GLOBAL HORS DÉBOURS » (mnuAvoirGlobal_Click :3383-3402, m_CreerAvoirGlobal :3421-3525, CreerAvoirGlobal
///     :3527-3788) : UN compte actif ; un avoir par taux de TVA des articles facturés au compte (débours compris ou non) : l'affaire « AVOIR Global du
///     compte PC : &lt;abrégé&gt; », sa demande FACT facturée « AVOIR Global du Cmpt PC &lt;abrégé&gt; », la facture d'un article LIBRE (quantité -1, libellé
///     « Avoir global à &lt;taux&gt;% » et « (hors débours) », commentaire « . », débours négatifs) au payeur de la PC, sinon au payeur par défaut du
///     greffe, désignation sans « PM », sa ligne d'édition FACT_3_IMP ; un taux au total négatif n'a pas d'avoir (« Aucun avoir ne sera fait pour ce
///     taux »).
/// ÉCARTS ET NON REPRIS (nommés) : RIG v2 crée l'affaire, l'arrivée et la demande sur une autre connexion ; la V3 écrit tout dans la transaction du
/// geste. « Mig. TPG » (cmdMigrationDemandeTPG_Click :1429-1515) et « Solde Excel » (cmdSoldeExcel_Click :1778-1987) sont des boutons CACHÉS de la
/// fenêtre (Visible = 0, frmReleveCptePC.frm:28-34 et :109-116) : aucun agent ne les atteint. « Nouveau compte » et « Modifier le compte »
/// (frmClientGestion) : les écrans des clients en compte (lot 21). L'envoi des relevés par courriel (chkParMail) : la V3 n'appelle aucun service
/// extérieur. La visualisation rapide (frmReleveCompte) : la liste de l'écran et le relevé.
/// </summary>
internal sealed class EcrivainGestionComptesPc : IEcrivainEcran
{
    public string Procedure => "PROC_RELCPTEPC";
    public string Ecran => "Gestion des comptes PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", Sommeil = "Mettre en sommeil", ToutPasser = "Passer toutes les écritures à", PerteProfit = "Perte/Profit",
                          Provision = "Appliquer provision", Provisionner = "Provisionner", Facturer = "Porter une facture", Avoir = "Avoir global",
                          AvoirHorsDebours = "Avoir global hors débours", ImprimerSelection = "Imprimer la sélection";
    internal const string ParamParPayeur = "Un état par tiers payeur", ParamReleveDu = "Relevé du", ParamSynthetique = "Synthétique",
                          ParamLettre = "Avec lettre d'envoi", ParamDestinataire = "Destinataire", ParamTiers = "Tiers payeur", ParamProvision = "Provision",
                          ParamMode = "Mode de paiement", ParamMontant = "Montant", ParamPayeur = "Payeur", ParamBanque = "Banque", ParamTitre = "N° de titre",
                          ParamArticle = "Code article", ParamCommentaire = "Commentaire", ParamReference = "Référence", ParamPuht = "PUHT",
                          ParamDebours = "Débours", ParamBodacc = "BODACC", ParamTtc = "TTC";

    /// <summary>Les destinataires de la lettre d'envoi (cboDest, Form_Load :2565-2569) et leur code (strAvecLettre, :1248-1259).</summary>
    internal static readonly string[] Destinataires = ["au client", "au mandataire", "au liquidateur", "à l'administrateur", "au CEP"];

    private sealed record CompteLu(int Id, string Abrege, string Nom, string? Statut, string? NumPc, int? IdPc, decimal Solde, bool Prevention);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        string V(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
        var recherche = new RechercheEcran(null, geste.Demande.Valeurs);
        var arrete = LecteurGestionComptesPc.Arrete(recherche, geste.Maintenant);
        var comptes = new List<CompteLu>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var cle in geste.Demande.Ids.Distinct())
        {
            if (!int.TryParse(cle, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) { erreurs.Add(IssueGeste.Ligne(cle, "Cette ligne ne désigne pas un compte PC : relisez la liste.")); continue; }
            await using var r = await geste.LireAsync(LecteurGestionComptesPc.Requete("AND c.Id = @id").Replace("/*solde*/", "", StringComparison.Ordinal), ct,
                new SqlParameter("@plafond", 1), new SqlParameter("@arrete", arrete), new SqlParameter("@id", id));
            if (await r.ReadAsync(ct))
                comptes.Add(new CompteLu(id, FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Statut"), FormeLigne.Texte(r, "PRCLL_NUM_PC") is { Length: > 0 } n ? n : null,
                    CriteresConsultation.EntierDe(r, "PRCLL_ID_PRCLL"), CriteresConsultation.Decimal(r, "Solde") ?? 0m, FormeLigne.Texte(r, "Groupe") == "PR"));
            else erreurs.Add(IssueGeste.Ligne(cle, "Ce compte PC n'existe plus : relisez la liste."));
        }
        if (comptes.Count == 0 && nom != PerteProfit)
            return IssueGeste.Refuser(nom is Visualiser or ImprimerSelection ? "Aucun compte n'est coché : il n'y a rien à éditer." : "Vous n'avez selectionné aucun compte.", erreurs);
        return nom switch
        {
            Visualiser => await VisualiserAsync(geste, comptes, arrete, V, ct),
            ImprimerSelection => await ComptesPcGpc.ImprimerSelectionAsync(geste, [.. comptes.Select(c => c.Id)], arrete, ct),
            Sommeil => await SommeilAsync(geste, comptes, erreurs, ct),
            ToutPasser => await ToutPasserAsync(geste, comptes, erreurs, V(ParamTiers), ct),
            PerteProfit => await PerteProfitAsync(geste, comptes, erreurs, ct),
            Provision => await ProvisionAsync(geste, comptes, V(ParamProvision), ct),
            Provisionner => await ProvisionnerAsync(geste, comptes, V, ct),
            Facturer => await FacturerAsync(geste, comptes, V, ct),
            Avoir or AvoirHorsDebours => await AvoirAsync(geste, comptes, nom == Avoir, ct),
            _ => IssueGeste.Refuser($"Geste « {nom} » inconnu de la gestion des comptes PC."),
        };
    }

    private static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, List<CompteLu> comptes, DateTime arrete, Func<string, string> v, CancellationToken ct)
    {
        DateTime? du = null;
        if (v(ParamReleveDu) is { Length: > 0 } texteDu && (du = CriteresConsultation.Date(texteDu)) is null)
            return IssueGeste.Refuser("La date de début du relevé ne se lit pas (jj/mm/aaaa).", [new ChampEnErreur(ParamReleveDu, "La date de début du relevé ne se lit pas (jj/mm/aaaa).")]);
        if (du is { } d && d.Date > arrete.Date)
            return IssueGeste.Refuser("La date de fin ne peut pas être inférieure à la date de début.", [new ChampEnErreur(ParamReleveDu, "La date de fin ne peut pas être inférieure à la date de début.")]);
        var partiel = CriteresConsultation.OuiNon(v(ParamParPayeur)) == true;
        var lettre = "0";
        if (CriteresConsultation.OuiNon(v(ParamLettre)) == true)
        {
            var rang = Array.FindIndex(Destinataires, x => x.Equals(v(ParamDestinataire), StringComparison.OrdinalIgnoreCase));
            lettre = ((rang < 0 ? 0 : rang) + 1).ToString(CultureInfo.InvariantCulture);
        }
        var liste = new List<RelevesComptesPc.Compte>();
        foreach (var c in comptes)
        {
            if (!partiel) { liste.Add(new RelevesComptesPc.Compte(c.Id, null)); continue; }
            // Un état par tiers payeur et par compte : les payeurs de ses factures et de ses ventilations. Sans écriture, aucun état (MetierEditionGpcCp._ConstruireDemandes).
            await using var r = await geste.LireAsync("""
                SELECT DISTINCT IdPayeur FROM fac.Facture WHERE IdClient = @c AND IdPayeur IS NOT NULL
                UNION SELECT DISTINCT IdPayeur FROM fac.Ventilation WHERE IdClient = @c AND IdPayeur IS NOT NULL
                """, ct, new SqlParameter("@c", c.Id));
            while (await r.ReadAsync(ct)) liste.Add(new RelevesComptesPc.Compte(c.Id, r.GetInt32(0)));
        }
        if (liste.Count == 0) return IssueGeste.Refuser("Aucune écriture n'est affectée à un tiers payeur sur les comptes cochés : aucun état par tiers payeur à éditer.");
        return await ComptesPcGpc.VisualiserAsync(geste, liste, new RelevesComptesPc.Options(partiel, du?.Date, arrete.Date, CriteresConsultation.OuiNon(v(ParamSynthetique)) == true, lettre), ct);
    }

    private static async Task<IssueGeste> SommeilAsync(GesteEnCours geste, List<CompteLu> comptes, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var soldes = comptes.Where(c => c.Solde == 0m).ToList();
        foreach (var c in comptes.Where(c => c.Solde != 0m))
            erreurs.Add(IssueGeste.Ligne(c.Id.ToString(CultureInfo.InvariantCulture), $"Le compte {c.Abrege} n'est pas soldé ({CriteresConsultation.Euros(c.Solde)}) : il est ignoré."));
        if (soldes.Count == 0)
            return IssueGeste.Refuser(comptes.Count == 1 ? "Ce compte n'est pas soldé. Le traitement est annulé." : "Les comptes selectionnés ne sont pas soldés. Le traitement est annulé.", erreurs);
        var traces = new List<TraceGeste>();
        foreach (var c in soldes)
        {
            await geste.EcrireAsync("UPDATE fac.Client SET Statut = 'S', ModifieLe = @m, IdCompte = @agent WHERE Id = @id", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@agent", geste.Agent.Id), new SqlParameter("@id", c.Id));
            traces.Add(new TraceGeste("client", $"le compte PC {c.Abrege}", c.Id.ToString(CultureInfo.InvariantCulture), "a modifie", new { Statut = c.Statut }, new { Statut = "S" }));
        }
        return new IssueGeste.Fait($"{soldes.Count} comptes ont été mis en sommeil : {string.Join(", ", soldes.Select(c => c.Abrege))}.", [.. traces],
            [.. soldes.Select(c => c.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs] };
    }

    private static async Task<IssueGeste> ToutPasserAsync(GesteEnCours geste, List<CompteLu> comptes, List<ChampEnErreur> erreurs, string saisi, CancellationToken ct)
    {
        var abrege = saisi.ToUpperInvariant();
        ComptesPcExpresso.Payeur? principal = null;
        if (abrege.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ParamTiers), [new ChampEnErreur(ParamTiers, CreationV2.Obligatoire(ParamTiers))]);
        if (abrege != "DEBITEUR" && (principal = await ComptesPcExpresso.PayeurPrincipalAsync(geste, abrege, ct)) is null)
            return IssueGeste.Refuser("Aucun tiers payeur ne correspond à cet abrégé. Si le tiers payeur souhaité est le débiteur lui-même, saisissez 'DEBITEUR'.",
                [new ChampEnErreur(ParamTiers, "Aucun tiers payeur ne correspond à cet abrégé. Si le tiers payeur souhaité est le débiteur lui-même, saisissez 'DEBITEUR'.")]);
        var avecPc = comptes.Where(c => c.IdPc is not null).ToList();
        foreach (var c in comptes.Where(c => c.IdPc is null))
            erreurs.Add(IssueGeste.Ligne(c.Id.ToString(CultureInfo.InvariantCulture), $"Le compte {c.Abrege} sera ignoré car il n'est pas relié à une PC métier."));
        if (avecPc.Count == 0)
            return IssueGeste.Refuser(comptes.Count == 1 ? "Ce compte n'est pas relié à une PC métier. Le traitement est annulé."
                                                         : "Les comptes selectionnés ne sont pas reliés à des PC métier. Le traitement est annulé.", erreurs);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var c in avecPc)
        {
            int payeur;
            if (principal is not null) payeur = principal.Id;
            else
            {
                var (debiteur, refus) = await EcritureFactures.PayeurDuClientAsync(geste, c.Id, ct);
                if (debiteur is null) return IssueGeste.Refuser($"Impossible de créer le tiers-payeur 'DEBITEUR' pour le compte {c.Abrege}. {refus}");
                payeur = debiteur.Value;
            }
            var factures = await geste.EcrireAsync("UPDATE fac.Facture SET IdPayeur = @p WHERE IdClient = @c AND DateDemandeTresor IS NULL", ct,
                new SqlParameter("@p", payeur), new SqlParameter("@c", c.Id));
            var ventilations = await geste.EcrireAsync("UPDATE fac.Ventilation SET IdPayeur = @p WHERE IdClient = @c AND DateDemandeTresor IS NULL", ct,
                new SqlParameter("@p", payeur), new SqlParameter("@c", c.Id));
            await geste.EcrireAsync(c.Prevention ? "UPDATE pcol.Prevention SET IdPayeur = @p WHERE IdClient = @c" : "UPDATE pcol.ProcedureCollective SET IdPayeur = @p WHERE IdClient = @c", ct, new SqlParameter("@p", payeur), new SqlParameter("@c", c.Id));
            traces.Add(new TraceGeste("facture", $"les écritures du compte PC {c.Abrege}", c.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { Payeur = abrege, IdPayeur = payeur, Factures = factures, Ventilations = ventilations }));
            faits.Add($"{c.Abrege} ({factures} facture{(factures > 1 ? "s" : "")}, {ventilations} encaissement{(ventilations > 1 ? "s" : "")})");
        }
        return new IssueGeste.Fait($"Écritures passées au tiers payeur {abrege}, qui devient le payeur par défaut de la PC : {string.Join(", ", faits)}.", [.. traces],
            [.. avecPc.Select(c => c.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs] };
    }

    private static async Task<IssueGeste> PerteProfitAsync(GesteEnCours geste, List<CompteLu> comptes, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        // Les réglages de l'écran récent de RIG v2 (GPCCP_*), sinon ceux de l'ancien Expresso.
        if ((await FacturationV2.ReglageAsync(geste, "GPCCP_MODE_PAIEMENT_PERTE", ct) is { Length: > 0 } gpcPerte ? gpcPerte
             : await FacturationV2.ReglageAsync(geste, "EXPRESSO_MODE_PAIEMENT_PERTE", ct)) is not { Length: > 0 } modePerte)
            return IssueGeste.Refuser("Le mode de paiement PERTE n'a pas été paramétré.");
        if ((await FacturationV2.ReglageAsync(geste, "GPCCP_MODE_PAIEMENT_PROFIT", ct) is { Length: > 0 } gpcProfit ? gpcProfit
             : await FacturationV2.ReglageAsync(geste, "EXPRESSO_MODE_PAIEMENT_PROFIT", ct)) is not { Length: > 0 } modeProfit)
            return IssueGeste.Refuser("Le mode de paiement PROFIT n'a pas été paramétré.");
        if (comptes.Count == 0) return IssueGeste.Refuser("Vous n'avez selectionné aucun compte.", erreurs);
        var aSolder = comptes.Where(c => Math.Abs(c.Solde) > 0m).ToList();
        foreach (var c in comptes.Where(c => c.Solde == 0m))
            erreurs.Add(IssueGeste.Ligne(c.Id.ToString(CultureInfo.InvariantCulture), $"Le compte {c.Abrege} est déjà soldé : rien n'est passé en perte ou profit."));
        if (aSolder.Count == 0) return IssueGeste.Refuser("Les comptes sélectionnés sont soldés : rien n'est passé en perte ou profit.", erreurs);
        var utilisateur = await DemandesRcs.CompteAsync(geste, ct);
        var intitule = await EcrivainLettresChequesGroupees.IntituleGreffeAsync(geste, ct);
        var traces = new List<TraceGeste>();
        decimal perte = 0, profit = 0;
        int nbPerte = 0, nbProfit = 0;
        foreach (var c in aSolder)
        {
            var payeur = await PayeurParDefautAsync(geste, c, ct);
            var cleCompte = c.Id.ToString(CultureInfo.InvariantCulture);
            var (demande, arrivee, refusDemande) = await ComptesPcExpresso.DemandeFactAsync(geste, $"Solde du compte PC : {cleCompte})", $"SOLDE du Cmpt PC d'ID {cleCompte}",
                facturee: false, ct);
            if (demande is null) return IssueGeste.Refuser(refusDemande!);
            var mode = c.Solde > 0 ? modeProfit : modePerte;
            if (c.Solde > 0) { profit += c.Solde; nbProfit++; } else { perte += Math.Abs(c.Solde); nbPerte++; }
            var encaissement = await GestesGestionCommerciale.InsererEncaissementAsync(geste, -c.Solde, geste.Maintenant, mode, null, null, intitule, "Regul pour solde",
                arrivee, utilisateur, ct);
            await GestesGestionCommerciale.InsererVentilationAsync(geste, encaissement, demande.IdAffaire, c.Id, payeur, -c.Solde, geste.Maintenant, ct);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement « Regul pour solde » du compte PC {c.Abrege}", encaissement.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Compte = c.Abrege, Montant = -c.Solde, Mode = mode, Demande = demande.Numero }));
        }
        return new IssueGeste.Fait($"Le traitement est terminé. {nbPerte} comptes passés en perte ({CriteresConsultation.Euros(perte)}), {nbProfit} comptes passés en profit " +
                                   $"({CriteresConsultation.Euros(profit)}).", [.. traces], [.. aSolder.Select(c => c.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs] };
    }

    private static async Task<IssueGeste> ProvisionAsync(GesteEnCours geste, List<CompteLu> comptes, string saisi, CancellationToken ct)
    {
        if (CriteresConsultation.Montant(saisi) is not { } montant || montant < 0)
            return IssueGeste.Refuser("Saisissez le montant de la provision à demander.", [new ChampEnErreur(ParamProvision, "Saisissez le montant de la provision à demander.")]);
        var traces = new List<TraceGeste>();
        foreach (var c in comptes)
        {
            await geste.EcrireAsync("UPDATE fac.Client SET SeuilCompte = @s, ModifieLe = @m, IdCompte = @agent WHERE Id = @id", ct,
                new SqlParameter("@s", decimal.Round(montant, 2)), new SqlParameter("@m", geste.Maintenant), new SqlParameter("@agent", geste.Agent.Id), new SqlParameter("@id", c.Id));
            traces.Add(new TraceGeste("client", $"le compte PC {c.Abrege}", c.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null, new { SeuilCompte = decimal.Round(montant, 2) }));
        }
        return new IssueGeste.Fait($"{comptes.Count} comptes ont été mis à jour (provision à demander : {CriteresConsultation.Euros(montant)}).", [.. traces],
            [.. comptes.Select(c => c.Id.ToString(CultureInfo.InvariantCulture))]);
    }

    /// <summary>Le tiers payeur par défaut de la PC du compte, ou de sa prévention.</summary>
    private static async Task<int?> PayeurParDefautAsync(GesteEnCours geste, CompteLu c, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(c.Prevention ? "SELECT TOP (1) IdPayeur FROM pcol.Prevention WHERE IdClient = @c ORDER BY Id"
                                                               : "SELECT TOP (1) IdPayeur FROM pcol.ProcedureCollective WHERE IdClient = @c ORDER BY Id", ct, new SqlParameter("@c", c.Id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }

    /// <summary>UN compte actif coché (les menus du compte sélectionné, :3383-3419).</summary>
    private static IssueGeste? UnCompteActif(List<CompteLu> comptes)
        => comptes.Count != 1 ? IssueGeste.Refuser("Cochez un seul compte : cette opération porte sur le compte sélectionné.")
           : comptes[0].Statut == "S" ? IssueGeste.Refuser("Cette opération est interdite sur un compte en sommeil.",
               [IssueGeste.Ligne(comptes[0].Id.ToString(CultureInfo.InvariantCulture), "Cette opération est interdite sur un compte en sommeil.")])
           : null;

    private static async Task<IssueGeste> ProvisionnerAsync(GesteEnCours geste, List<CompteLu> comptes, Func<string, string> v, CancellationToken ct)
    {
        if (UnCompteActif(comptes) is { } refusCompte) return refusCompte;
        var c = comptes[0];
        var erreurs = new List<ChampEnErreur>();
        string? mode = null, libelleMode = null;
        if (v(ParamMode) is not { Length: > 0 } codeMode) erreurs.Add(new ChampEnErreur(ParamMode, "Le mode de réglement n'est pas renseigné."));
        else
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) Code, ISNULL(Libelle, '') FROM fac.ModePaiement
                WHERE Code = @m AND TypeMode <> 'RBT' AND Code <> 'PV' AND EstActif = 1
                """, ct, new SqlParameter("@m", codeMode.Split(" - ", 2)[0].Trim()));
            if (await r.ReadAsync(ct)) { mode = r.GetString(0).Trim(); libelleMode = r.GetString(1).Trim(); }
            else erreurs.Add(new ChampEnErreur(ParamMode, "Le mode de paiement saisie n'est pas valide."));
        }
        decimal montant = 0;
        if (v(ParamMontant) is not { Length: > 0 } texteMontant) erreurs.Add(new ChampEnErreur(ParamMontant, "Le champs MONTANT ne peut être vide."));
        else if (CriteresConsultation.Montant(texteMontant) is not { } m) erreurs.Add(new ChampEnErreur(ParamMontant, "Votre saisie n'est pas compatible avec le type de la zone."));
        else if (decimal.Round(m, 2) == 0m) erreurs.Add(new ChampEnErreur(ParamMontant, "Un encaissement ne peut avoir un montant égal à 0."));
        else if (m < 0) erreurs.Add(new ChampEnErreur(ParamMontant, "Vous ne pouvez pas ajouter un encaissement négatif."));
        else montant = decimal.Round(m, 2, MidpointRounding.AwayFromZero);
        if (mode is not null && !$"{mode} - {libelleMode}".Contains("esp", StringComparison.OrdinalIgnoreCase) && v(ParamPayeur).Length == 0)
            erreurs.Add(new ChampEnErreur(ParamPayeur, "Le payeur n'est pas renseigné."));
        int? tiers = null;
        if (v(ParamTiers).ToUpperInvariant() is { Length: > 0 } abregeTiers)
        {
            if (abregeTiers == "DEBITEUR") tiers = 0;
            else if (await ComptesPcExpresso.PayeurPrincipalAsync(geste, abregeTiers, ct) is { } p) tiers = p.Id;
            else erreurs.Add(new ChampEnErreur(ParamTiers, "Aucun tiers payeur ne correspond à cet abrégé. Si le tiers payeur souhaité est le débiteur lui-même, saisissez 'DEBITEUR'."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser($"Encaissement non enregistré : {erreurs.Count} champ{(erreurs.Count > 1 ? "s" : "")} à corriger, en rouge.", erreurs);

        var utilisateur = await DemandesRcs.CompteAsync(geste, ct);
        var (demande, arrivee, refusDemande) = await ComptesPcExpresso.DemandeFactAsync(geste, $"VENTILATION du compte client : {c.Abrege}", $"VENTILATION du Cmpt {c.Abrege}",
            facturee: false, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        if (tiers == 0)
        {
            var (debiteur, refus) = await EcritureFactures.PayeurDuClientAsync(geste, c.Id, ct);
            if (debiteur is null) return IssueGeste.Refuser(refus!, [new ChampEnErreur(ParamTiers, refus!)]);
            tiers = debiteur.Value;
        }
        tiers ??= await PayeurParDefautAsync(geste, c, ct);
        var encaissement = await GestesGestionCommerciale.InsererEncaissementAsync(geste, montant, geste.Maintenant, mode!, v(ParamTitre), v(ParamBanque), v(ParamPayeur), null,
            arrivee, utilisateur, ct);
        await GestesGestionCommerciale.InsererVentilationAsync(geste, encaissement, demande.IdAffaire, c.Id, tiers, montant, geste.Maintenant, ct);
        var cle = encaissement.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Provision ajoutée avec succès : encaissement n° {cle} de {CriteresConsultation.Euros(montant)} ({mode}) ventilé sur le compte {c.Abrege}.", [cle],
            new TraceGeste("encaissement", $"l'encaissement n° {cle}", cle, "a cree", null, new { Compte = c.Abrege, Montant = montant, Mode = mode, Demande = demande.Numero, Tiers = tiers }));
    }

    private static async Task<IssueGeste> FacturerAsync(GesteEnCours geste, List<CompteLu> comptes, Func<string, string> v, CancellationToken ct)
    {
        if (UnCompteActif(comptes) is { } refusCompte) return refusCompte;
        // La facture de la saisie rapide de factures PC (EcrivainFacturesPcEnMasse), jouée dans la transaction de ce geste ; ses champs en rouge
        // reviennent sur les paramètres de même nom.
        string Cle(string champ) => GesteEcran.Cle(EcrivainFacturesPc.Etape, champ);
        var valeurs = new Dictionary<string, string>
        {
            [Cle(EcrivainFacturesPc.ChampCompte)] = comptes[0].Abrege, [Cle(EcrivainFacturesPc.ChampArticle)] = v(ParamArticle),
            [Cle(EcrivainFacturesPc.ChampCommentaire)] = v(ParamCommentaire), [Cle(EcrivainFacturesPc.ChampReference)] = v(ParamReference),
            [Cle(EcrivainFacturesPc.ChampPuht)] = v(ParamPuht), [Cle(EcrivainFacturesPc.ChampDebours)] = v(ParamDebours),
            [Cle(EcrivainFacturesPc.ChampBodacc)] = v(ParamBodacc), [Cle(EcrivainFacturesPc.ChampTtc)] = v(ParamTtc),
            [Cle(EcrivainFacturesPc.ChampPayeur)] = v(ParamTiers),
        };
        var issue = await new EcrivainFacturesPcEnMasse().JouerAsync(geste.Pour(new GesteEcran(TypeGeste.Creer, [], valeurs)), ct);
        if (issue is not IssueGeste.Refus refus) return issue;
        // Un champ de la saisie rapide revient sur le paramètre de même nom (« Facture › Code article » -> « Code article », « T. Payeur » ->
        // « Tiers payeur ») ; le compte, sur la ligne cochée.
        var ligne = comptes[0].Id.ToString(CultureInfo.InvariantCulture);
        return refus with
        {
            Erreurs = [.. refus.Erreurs.Select(e =>
            {
                if (e.Champ.Length == 0) return e;
                var champ = e.Champ.Contains('›', StringComparison.Ordinal) ? e.Champ[(e.Champ.IndexOf('›', StringComparison.Ordinal) + 1)..].Trim() : e.Champ;
                return champ == EcrivainFacturesPc.ChampCompte ? IssueGeste.Ligne(ligne, e.Message)
                     : new ChampEnErreur(champ == EcrivainFacturesPc.ChampPayeur ? ParamTiers : champ, e.Message);
            })],
        };
    }

    private static async Task<IssueGeste> AvoirAsync(GesteEnCours geste, List<CompteLu> comptes, bool deboursCompris, CancellationToken ct)
    {
        if (UnCompteActif(comptes) is { } refusCompte) return refusCompte;
        var c = comptes[0];
        // Les montants par taux de TVA (m_CreerAvoirGlobal :3437-3500) : HT, débours (compris ou non) et le TTC arrondi facture par facture.
        var parTaux = new SortedDictionary<double, (decimal Ht, decimal Inpi, decimal Bodacc, decimal Autres, decimal Ttc)>();
        var parFacture = new Dictionary<(double, string), decimal>();
        await using (var r = await geste.LireAsync("""
            SELECT NumeroFacture AS ARTUT_NUMERO_FACTURE, CASE PrixUnitaire WHEN 0 THEN 0 ELSE ISNULL(TauxTva, 0) END AS TAUX, ISNULL(PrixUnitaire * Quantite, 0) AS HT,
                   ISNULL(MontantInpi, 0) AS INPI, ISNULL(MontantBodacc, 0) AS BODACC, ISNULL(MontantAutre, 0) AS AUTRES
            FROM fac.LigneFacture WHERE IdClient = @c AND MontantTtc <> 0 AND NumeroFacture IS NOT NULL
            ORDER BY TAUX, NumeroFacture
            """, ct, new SqlParameter("@c", c.Id)))
            while (await r.ReadAsync(ct))
            {
                var taux = Math.Round(Convert.ToDouble(r.GetValue(1), CultureInfo.InvariantCulture), 2);
                var ht = Convert.ToDecimal(r.GetValue(2), CultureInfo.InvariantCulture);
                var (h, i, b, a, t) = parTaux.GetValueOrDefault(taux);
                parTaux[taux] = (h + ht, i + (deboursCompris ? Convert.ToDecimal(r.GetValue(3), CultureInfo.InvariantCulture) : 0m),
                    b + (deboursCompris ? Convert.ToDecimal(r.GetValue(4), CultureInfo.InvariantCulture) : 0m),
                    a + (deboursCompris ? Convert.ToDecimal(r.GetValue(5), CultureInfo.InvariantCulture) : 0m), t);
                var cle = (taux, FormeLigne.Texte(r, "ARTUT_NUMERO_FACTURE"));
                parFacture[cle] = parFacture.GetValueOrDefault(cle) + ht * (1 + (decimal)taux / 100m);
            }
        if (parTaux.Count == 0) return IssueGeste.Refuser($"Aucune facture n'est imputée au compte {c.Abrege} : aucun avoir n'est créé.");
        foreach (var taux in parTaux.Keys.ToList())
        {
            var (h, i, b, a, _) = parTaux[taux];
            var ttc = parFacture.Where(f => f.Key.Item1 == taux).Sum(f => decimal.Round(f.Value, 2, MidpointRounding.AwayFromZero)) + i + b + a;
            parTaux[taux] = (h, i, b, a, ttc);
        }
        var negatifs = parTaux.Where(t => t.Value.Ttc < 0).Select(t => t.Key).ToList();
        var aCreer = parTaux.Where(t => t.Value.Ttc > 0).ToList();
        if (aCreer.Count == 0)
            return IssueGeste.Refuser($"La somme facturée est négative ou nulle pour chaque taux de TVA du compte {c.Abrege}. Aucun avoir ne sera fait.");

        // Le payeur : celui de la PC, sinon le payeur par défaut du greffe (:3663-3676) ; la désignation sans « PM » (:3680-3683).
        var payeur = await PayeurParDefautAsync(geste, c, ct);
        payeur ??= CriteresConsultation.Entier(await ComptesPcExpresso.ParametreGreffeAsync(geste, "GRPAR_ID_PAYEUR_DEFAUT", ct)) is { } g && g > 0 ? g : null;
        var compte = await ComptesPcExpresso.CompteAsync(geste, null, c.Id, ct)
            ?? throw new InvalidOperationException($"Compte {c.Abrege} : introuvable dans la même transaction.");
        var destinataire = await GestesGestionCommerciale.DestinataireFactureAsync(geste, c.Id, geste.Maintenant, ct);
        if (destinataire is null)
            return IssueGeste.Refuser("Erreur à la création de la ligne d'édition : le compte n'a pas d'adresse par défaut.",
                [IssueGeste.Ligne(c.Id.ToString(CultureInfo.InvariantCulture), "Erreur à la création de la ligne d'édition : le compte n'a pas d'adresse par défaut.")]);
        var traces = new List<TraceGeste>();
        var numeros = new List<string>();
        foreach (var (taux, (ht, inpi, bodacc, autres, ttc)) in aCreer)
        {
            var (demande, _, refusDemande) = await ComptesPcExpresso.DemandeFactAsync(geste, $"AVOIR Global du compte PC : {c.Abrege}", $"AVOIR Global du Cmpt PC {c.Abrege}",
                facturee: true, ct);
            if (demande is null) return IssueGeste.Refuser(refusDemande!);
            var libelle = $"Avoir global à {taux.ToString(CultureInfo.GetCultureInfo("fr-FR"))}%" + (deboursCompris ? "" : " (hors débours)");
            var lignes = new List<FacturationV2.LigneTarifee>
            {
                new("LIBRE", -1, ".", null, "PR", libelle, decimal.Round(ht, 2), taux, -bodacc, -inpi, -autres, -ttc),
            };
            var client = new FacturationV2.ClientChoisi(compte.Id, compte.Abrege, compte.Type ?? "C", compte.Civilite ?? "", compte.Designation, null, null, ComptePc: true);
            var (facturation, _, refusFacture) = await FacturationV2.EcrireAsync(geste, new FacturationV2.Preparation(client, null, lignes, [], [], null, -ttc),
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct, payeurFacture: payeur);
            if (facturation is null) return IssueGeste.Refuser(refusFacture ?? "L'avoir n'a pas pu être créé : rien n'est enregistré.");
            var designation = compte.Designation.StartsWith("PM ", StringComparison.OrdinalIgnoreCase) ? compte.Designation[3..] : compte.Designation;
            await geste.EcrireAsync("UPDATE fac.Facture SET NomFacturation = LEFT(@d, 255) WHERE NumeroFacture = @n", ct,
                new SqlParameter("@d", designation), new SqlParameter("@n", facturation.Facture.Numero));
            await GestesGestionCommerciale.LigneEditionFactureAsync(geste, demande.Id, destinataire.Value, ct);
            traces.AddRange(facturation.Traces(null));
            numeros.Add(facturation.Facture.Numero);
        }
        var message = (aCreer.Count > 1 ? $"Les {aCreer.Count} avoirs globaux (1 par taux de TVA) ont été créés avec succès" : "L'avoir global a été créé avec succès") +
                      $" pour le compte {c.Abrege} : {string.Join(", ", numeros)}" + (deboursCompris ? "" : " (hors débours)") + "." +
                      (negatifs.Count > 0 ? $" La somme facturée est négative pour le taux {string.Join(", ", negatifs)} % : aucun avoir n'est fait pour ce taux." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. numeros]);
    }
}

/// <summary>
/// « Affectation des écritures PC » (PROC_PCCHANGEPYEUR) : les écritures d'UNE PC (frmPCChangePyeur.frm txtNumPC_Validate :993-1215) -- ses
/// factures puis ses ventilations, par date (:1169-1210), leur tiers payeur et leur date de demande au Trésor. La PC par son numéro (« 26RJ0080 »
/// lu 2026RJ0080) ou l'abrégé de son compte (TxtAbregeCpt_Validate :866-947). Ouverte sur sa recherche, comme la fenêtre. Id : « F&lt;numéro de
/// facture&gt; » ou « V&lt;ventilation&gt; ». État : demandée au Trésor « Demandée au Trésor » ; payeur ATTENTE « Au compte d'attente » ; sinon « Affectée ».
/// Une PC dont le client est en sommeil porte le refus de RIG v2 sur chaque ligne (« Le client de cette procédure est en sommeil. Aucun traitement
/// n'est autorisé sur une procédure en sommeil. », :1027).
/// </summary>
internal sealed class LecteurAffectationEcrituresPc : IRechercheEcran
{
    public string Procedure => "PROC_PCCHANGEPYEUR";

    internal const string CriterePc = "N° PC", Groupe = "Écritures";
    internal const string EnSommeil = "Le client de cette procédure est en sommeil. Aucun traitement n'est autorisé sur une procédure en sommeil.";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePc];

    /// <summary>Le client, le statut et l'id de la PC (ou de son compte) <paramref name="saisie"/> ; null si elle n'existe pas.</summary>
    internal static async Task<(int Client, string Statut, int IdPc, string NumPc)?> PcAsync(SqlConnection cn, SqlTransaction? tx, string saisie, DateTime aujourdhui, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) c.Id, ISNULL(c.Statut, ''), p.Id AS PRCLL_ID_PRCLL, p.NumeroProcedure AS PRCLL_NUM_PC FROM pcol.ProcedureCollective AS p INNER JOIN fac.ClientNomme AS c ON c.Id = p.IdClient
            WHERE p.NumeroProcedure = @n OR c.Abrege = @a ORDER BY CASE WHEN p.NumeroProcedure = @n THEN 0 ELSE 1 END, p.Id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@n", ComptesPcExpresso.NumeroPc(saisie, aujourdhui) ?? saisie.Trim().ToUpperInvariant());
        cmd.Parameters.AddWithValue("@a", ComptesPcExpresso.AbregeCompte(saisie, aujourdhui));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.GetString(1).Trim(), r.GetInt32(2), r.GetString(3).Trim()) : null;
    }

    internal const string Requete = """
        SELECT TOP (@plafond) x.*, COUNT(*) OVER () AS Total FROM (
            SELECT 'F' + f.NumeroFacture AS Cle, f.DateFacture AS Jour, 'Facture n° ' + f.NumeroFacture
                   + CASE WHEN f.ReferenceClient IS NULL THEN '' ELSE ' (' + f.ReferenceClient + ')' END AS Libelle,
                   f.MontantTtc AS Facture, CAST(NULL AS money) AS Encaisse, py.Abrege AS PYEUR_ABREGE, f.IdPayeur AS Payeur, f.DateDemandeTresor AS DemandeTpg, 0 AS Ordre
            FROM fac.Facture AS f LEFT JOIN fac.PayeurNomme AS py ON py.Id = f.IdPayeur WHERE f.IdClient = @c
            UNION ALL
            SELECT 'V' + CONVERT(varchar(12), v.Id), v.DateVentilation, CASE WHEN e.NumeroTitre IS NULL THEN 'Encaissement' ELSE 'Encaissement n° ' + e.NumeroTitre END,
                   NULL, v.Montant, py.Abrege, v.IdPayeur, v.DateDemandeTresor, 1
            FROM fac.Ventilation AS v INNER JOIN fac.Encaissement AS e ON e.Id = v.IdEncaissement LEFT JOIN fac.PayeurNomme AS py ON py.Id = v.IdPayeur
            WHERE v.IdClient = @c
        ) AS x ORDER BY x.Jour, x.Ordre, x.Cle
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var saisie = recherche.Critere(CriterePc) ?? (string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim());
        if (saisie is null || await PcAsync(baseGreffe, null, saisie, aujourdhui, ct) is not { } pc) return new LignesLues([], 0);
        var sommeil = pc.Statut == "S";
        return await LectureEcran.LireAsync(baseGreffe, Requete, r =>
        {
            var demande = FormeLigne.DateDe(r, "DemandeTpg");
            var payeur = FormeLigne.Texte(r, "PYEUR_ABREGE");
            var facture = CriteresConsultation.Decimal(r, "Facture");
            return new LigneLue(FormeLigne.Texte(r, "Libelle"),
                FormeLigne.Joindre($"PC {pc.NumPc}", FormeLigne.Date(FormeLigne.DateDe(r, "Jour")),
                    facture is { } m ? $"facturé {CriteresConsultation.Euros(m)}" : $"encaissé {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "Encaisse"))}",
                    payeur.Length > 0 ? $"payeur {payeur}" : "sans payeur", demande is { } d ? $"demandée au Trésor le {FormeLigne.Date(d)}" : null),
                Groupe, demande is not null ? "Validee" : payeur == "ATTENTE" ? "EnCours" : "AFaire", [])
            { Id = FormeLigne.Texte(r, "Cle"), Erreur = sommeil ? EnSommeil : null };
        }, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@c", pc.Client));
    }
}

/// <summary>
/// « Affectation des écritures PC » (PROC_PCCHANGEPYEUR, frmPCChangePyeur.frm « Gestion de l'affectation des écritures ») :
///   - « AFFECTER AU TIERS PAYEUR » (la colonne Payeur de la grille, SSDBDetailPC_BeforeColUpdate :836-853, puis cmdValider_Click :491-563) : le
///     tiers payeur saisi sur les écritures cochées -- « UPDATE FACTURE SET FACTU_ID_PYEUR = … WHERE FACTU_NUMERO_FACTURE = … », « UPDATE
///     VENTILATION SET VENTI_ID_PYEUR = … WHERE VENTI_ID_VENTI = … » ; refusées sur leur ligne : une écriture d'un autre payeur que ATTENTE ou TPG
///     sans le droit EXPCOMPTA (« Vous n'avez pas les droits nécessaires à cette action. … »), une écriture demandée au Trésor passée à un autre
///     payeur que TPG (« Cette écriture a déjà été demandé au TPG. Vous ne pouvez pas changer son affectation. ») ; en gestion simplifiée des
///     tiers payeurs (GRPAR_GESTION_TP_SIMPLIFIE), une écriture seule ne se change pas (« … Veuillez utilisez le bouton 'Tout affecter à' ») ;
///     puis, si la dernière écriture de la PC a changé de payeur, il devient le payeur par défaut de la PC (:535-545) ;
///   - « TOUT AFFECTER À » (cmdTresor_Click :465-489) : toutes les écritures non demandées au Trésor (de ATTENTE ou TPG, ou toutes avec le droit
///     EXPCOMPTA), et le payeur par défaut de la PC ;
///   - « PASSER LES FACTURES NON SOLDÉES À » (cmdChangePayeur_Click :398-458) : les factures, par date, au-delà du cumul encaissé, non demandées au
///     Trésor (de ATTENTE ou TPG, ou avec le droit) ; « Toutes les factures de cette procédure sont soldées. Aucun changement n'a été effectué. »
///     quand l'encaissé couvre le facturé ; puis le payeur par défaut de la PC.
/// DEBITEUR : le payeur du client, créé s'il manque (CreateDebiteur ; EcritureFactures.PayeurDuClientAsync).
/// ÉCARTS NOMMÉS : la question du trop-perçu (:432-439, « En la passant au payeur …, il restera … en trop perçu ») est la confirmation du geste ; la
/// date de demande au Trésor de la grille (colonne 7, :522-531) ne se saisit pas : « PC demandées au Trésor » la retire. « Rechercher les PC ayant
/// plusieurs TP » (Command1_Click :565-700) écrit un fichier sur le poste sans rien écrire en base : « Écritures par tiers payeur » liste ces PC.
/// </summary>
internal sealed class EcrivainAffectationEcrituresPc : IEcrivainEcran
{
    public string Procedure => "PROC_PCCHANGEPYEUR";
    public string Ecran => "Affectation des écritures PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Affecter = "Affecter au tiers payeur", ToutAffecter = "Tout affecter à", NonSoldees = "Passer les factures non soldées à";
    internal const string ParamTiers = "Tiers payeur";
    internal const string SansDroit = "Vous n'avez pas les droits nécessaires à cette action. Vous ne pouvez changer que les écritures affectées au compte d'ATTENTE ou au compte TPG.";
    internal const string DejaDemandee = "Cette écriture a déjà été demandé au TPG. Vous ne pouvez pas changer son affectation.";

    private sealed record Ecriture(string Cle, bool Facture, decimal Montant, int? Payeur, string Abrege, DateTime? DemandeTpg);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom != Affecter && nom != ToutAffecter && nom != NonSoldees)
            return IssueGeste.Refuser($"Geste « {nom} » inconnu de l'affectation des écritures : « {Affecter} », « {ToutAffecter} » ou « {NonSoldees} ».");
        string V(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
        var saisiePc = V(LecteurAffectationEcrituresPc.CriterePc);
        if (saisiePc.Length == 0 || await LecteurAffectationEcrituresPc.PcAsync(geste.Base, geste.Transaction, saisiePc, geste.Maintenant, ct) is not { } pc)
            return IssueGeste.Refuser("Ce N° de PC n'existe pas.", [new ChampEnErreur(LecteurAffectationEcrituresPc.CriterePc, "Ce N° de PC n'existe pas.")]);
        if (pc.Statut == "S") return IssueGeste.Refuser(LecteurAffectationEcrituresPc.EnSommeil);
        var abrege = V(ParamTiers).ToUpperInvariant();
        ComptesPcExpresso.Payeur? principal = null;
        if (abrege.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ParamTiers), [new ChampEnErreur(ParamTiers, CreationV2.Obligatoire(ParamTiers))]);
        if (abrege != "DEBITEUR" && (principal = await ComptesPcExpresso.PayeurPrincipalAsync(geste, abrege, ct)) is null)
            return IssueGeste.Refuser("Aucun tiers payeur ne correspond à cet abrégé. Si le tiers payeur souhaité est le débiteur lui-même, saisissez 'DEBITEUR'.",
                [new ChampEnErreur(ParamTiers, "Aucun tiers payeur ne correspond à cet abrégé. Si le tiers payeur souhaité est le débiteur lui-même, saisissez 'DEBITEUR'.")]);
        var droit = await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "EXPCOMPTA", ct);

        var ecritures = new List<Ecriture>();
        await using (var r = await geste.LireAsync(LecteurAffectationEcrituresPc.Requete, ct, new SqlParameter("@plafond", int.MaxValue), new SqlParameter("@c", pc.Client)))
            while (await r.ReadAsync(ct))
                ecritures.Add(new Ecriture(FormeLigne.Texte(r, "Cle"), r["Facture"] is not DBNull, CriteresConsultation.Decimal(r, "Facture") ?? CriteresConsultation.Decimal(r, "Encaisse") ?? 0m,
                    CriteresConsultation.EntierDe(r, "Payeur"), FormeLigne.Texte(r, "PYEUR_ABREGE"), FormeLigne.DateDe(r, "DemandeTpg")));
        bool Modifiable(Ecriture e) => e.Abrege is "ATTENTE" or "TPG" || droit;
        var erreurs = new List<ChampEnErreur>();
        List<Ecriture> retenues;
        if (nom == Affecter)
        {
            if (await ComptesPcExpresso.OptionGreffeAsync(geste, "GRPAR_GESTION_TP_SIMPLIFIE", ct))
                return IssueGeste.Refuser("Vous utilisez la gestion simplifié des Tiers Payeurs. Vous ne pouvez pas changer l'affection d'une écriture unique. Veuillez utilisez le bouton 'Tout affecter à'");
            if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucune écriture n'est cochée : cochez les écritures à affecter.");
            retenues = [];
            foreach (var cle in geste.Demande.Ids.Distinct())
            {
                if (ecritures.FirstOrDefault(e => e.Cle == cle) is not { } e) { erreurs.Add(IssueGeste.Ligne(cle, "Cette écriture n'est plus sur la PC : relisez la liste.")); continue; }
                if (!Modifiable(e) && e.Abrege != abrege) { erreurs.Add(IssueGeste.Ligne(cle, SansDroit)); continue; }
                if (abrege != "TPG" && e.DemandeTpg is not null) { erreurs.Add(IssueGeste.Ligne(cle, DejaDemandee)); continue; }
                retenues.Add(e);
            }
        }
        else if (nom == ToutAffecter) retenues = ecritures.Where(e => e.DemandeTpg is null && Modifiable(e)).ToList();
        else
        {
            var facture = ecritures.Where(e => e.Facture).Sum(e => e.Montant);
            var encaisse = ecritures.Where(e => !e.Facture).Sum(e => e.Montant);
            if (encaisse >= facture) return IssueGeste.Refuser("Toutes les factures de cette procédure sont soldées. Aucun changement n'a été effectué.");
            retenues = [];
            var cumul = 0m;
            foreach (var e in ecritures.Where(e => e.Facture))
            {
                cumul += e.Montant;
                if (decimal.Round(cumul, 2) > decimal.Round(encaisse, 2) && e.DemandeTpg is null && Modifiable(e)) retenues.Add(e);
            }
        }
        // cmdValider_Click (:500-501) ne réécrit que les lignes dont le payeur change : une écriture déjà à ce payeur (un payeur principal, ou le
        // payeur DEBITEUR déjà créé pour le client) n'est pas comptée.
        int? cible = principal?.Id;
        if (principal is null)
            await using (var r = await geste.LireAsync("SELECT TOP (1) Id AS PYEUR_ID_PYEUR FROM fac.PayeurNomme WHERE IdClient = @c ORDER BY Id", ct, new SqlParameter("@c", pc.Client)))
                if (await r.ReadAsync(ct)) cible = r.GetInt32(0);
        if (cible is { } dejaCible) retenues = retenues.Where(e => e.Payeur != dejaCible).ToList();
        if (retenues.Count == 0)
            return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : erreurs.Count > 0 ? $"{erreurs.Count} écritures refusées, en rouge : rien n'est modifié."
                                                                                   : "Aucune écriture à changer : elles sont demandées au Trésor ou hors de vos droits.", erreurs);

        int payeur;
        if (principal is not null) payeur = principal.Id;
        else
        {
            var (debiteur, refus) = await EcritureFactures.PayeurDuClientAsync(geste, pc.Client, ct);
            if (debiteur is null) return IssueGeste.Refuser(refus!, [new ChampEnErreur(ParamTiers, refus!)]);
            payeur = debiteur.Value;
        }
        var derniere = ecritures.Count > 0 ? ecritures[^1] : null;
        foreach (var e in retenues)
            await geste.EcrireAsync(e.Facture ? "UPDATE fac.Facture SET IdPayeur = @p WHERE NumeroFacture = @k" : "UPDATE fac.Ventilation SET IdPayeur = @p WHERE Id = @k", ct,
                new SqlParameter("@p", payeur), new SqlParameter("@k", e.Facture ? e.Cle[1..] : int.Parse(e.Cle[1..], CultureInfo.InvariantCulture)));
        // Le payeur par défaut de la PC (:535-556) : celui des boutons globaux ; écriture par écriture, celui de la dernière écriture si elle a changé.
        var defaut = nom != Affecter || (derniere is not null && retenues.Any(e => e.Cle == derniere.Cle) && derniere.Payeur != payeur);
        if (defaut)
            await geste.EcrireAsync("UPDATE pcol.ProcedureCollective SET IdPayeur = @p WHERE Id = @id", ct, new SqlParameter("@p", payeur), new SqlParameter("@id", pc.IdPc));
        var factures = retenues.Count(e => e.Facture);
        var ventilations = retenues.Count - factures;
        return new IssueGeste.Fait($"PC {pc.NumPc} : {factures} facture{(factures > 1 ? "s" : "")} et {ventilations} encaissement{(ventilations > 1 ? "s" : "")} affecté{(retenues.Count > 1 ? "s" : "")} " +
                                   $"au tiers payeur {abrege}" + (defaut ? $", qui devient le payeur par défaut de la PC." : "."),
            [new TraceGeste("facture", $"les écritures de la PC {pc.NumPc}", pc.IdPc.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Payeurs = retenues.Select(e => $"{e.Cle} {e.Abrege}").ToArray() }, new { Payeur = abrege, IdPayeur = payeur, Ecritures = retenues.Select(e => e.Cle).ToArray(), PayeurParDefaut = defaut })],
            [.. retenues.Select(e => e.Cle)]) { Erreurs = [.. erreurs] };
    }
}

/// <summary>
/// « Écritures par tiers payeur » (PROC_RECAPPCPYEUR, frmRecapPCPyeur.frm « Visualisation des écritures affectées au tiers payeur débiteur (comptes
/// actifs uniquement) », m_RemplirLsv :601-754) : pour chaque compte PC actif et chaque tiers payeur NON principal (chkPrincipaux décoché, chkPayeur
/// caché), ses factures (au payeur) et ses ventilations, sommées ; la fusion de RIG v2 (:659-732) : facture et ventilation du même payeur, gardées si
/// le facturé dépasse l'encaissé (« Seulement les débitrices », coché par défaut) ; facture seule, toujours ; ventilation seule, seulement sans
/// « débitrices » ; « Seuil &lt; à » retire une ligne dont le solde du payeur (encaissé - facturé) le dépasse, et un seuil positif décoche « débitrices »
/// (:862). Le solde du compte (m_CalculSoldePC :786-797, tous payeurs). Par compte puis payeur. Id : « &lt;client&gt;-&lt;payeur&gt; ».
/// </summary>
internal sealed class LecteurRecapTiersPayeursPc : IRechercheEcran
{
    public string Procedure => "PROC_RECAPPCPYEUR";

    internal const string CritereDebitrices = "Seulement les débitrices", CritereSeuil = "Seuil inférieur à", Groupe = "Tiers payeurs";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDebitrices, CritereSeuil];

    internal const string Requete = """
        SELECT TOP (@plafond) c.Id AS Client, c.Abrege, pc.NumeroProcedure AS PRCLL_NUM_PC, py.Id AS PYEUR_ID_PYEUR, py.Abrege AS PYEUR_ABREGE, ISNULL(py.Libelle, '') AS PYEUR_LIBELLE,
               x.Facture, x.Encaisse, x.Encaisse - x.Facture AS SoldePayeur,
               ISNULL((SELECT SUM(v.Montant) FROM fac.Ventilation AS v WHERE v.IdClient = c.Id), 0)
               - ISNULL((SELECT SUM(f.MontantTtc) FROM fac.Facture AS f WHERE f.IdClient = c.Id), 0) AS SoldeCompte,
               COUNT(*) OVER () AS Total
        FROM (
            SELECT COALESCE(fa.Client, ve.Client) AS Client, COALESCE(fa.Payeur, ve.Payeur) AS Payeur, ISNULL(fa.Somme, 0) AS Facture, ISNULL(ve.Somme, 0) AS Encaisse,
                   CASE WHEN fa.Client IS NULL THEN 0 ELSE 1 END AS AFacture, CASE WHEN ve.Client IS NULL THEN 0 ELSE 1 END AS AVentil
            FROM (SELECT f.IdClient AS Client, f.IdPayeur AS Payeur, SUM(f.MontantTtc) AS Somme FROM fac.Facture AS f
                  INNER JOIN fac.PayeurNomme AS p ON p.Id = f.IdPayeur WHERE p.EstPrincipal = 0 GROUP BY f.IdClient, f.IdPayeur) AS fa
            FULL OUTER JOIN (SELECT v.IdClient AS Client, v.IdPayeur AS Payeur, SUM(v.Montant) AS Somme FROM fac.Ventilation AS v
                  INNER JOIN fac.PayeurNomme AS p ON p.Id = v.IdPayeur WHERE p.EstPrincipal = 0 GROUP BY v.IdClient, v.IdPayeur) AS ve
                ON ve.Client = fa.Client AND ve.Payeur = fa.Payeur
        ) AS x
        INNER JOIN fac.ClientNomme AS c ON c.Id = x.Client
        CROSS APPLY (SELECT TOP (1) NumeroProcedure FROM pcol.ProcedureCollective WHERE IdClient = c.Id ORDER BY Id) AS pc
        INNER JOIN fac.PayeurNomme AS py ON py.Id = x.Payeur
        WHERE c.EstComptePc = 1 AND ISNULL(c.Statut, '') <> 'S'
          AND ((x.AFacture = 1 AND x.AVentil = 1 AND (@debitrices = 0 OR x.Facture - x.Encaisse > 0)) OR (x.AFacture = 1 AND x.AVentil = 0) OR (x.AFacture = 0 AND @debitrices = 0))
          AND (@seuil IS NULL OR x.Encaisse - x.Facture <= @seuil) /*filtres*/
        ORDER BY c.Abrege, py.Abrege
        """;

    /// <summary>« Seulement les débitrices » (coché par défaut) et le seuil (un seuil positif décoche « débitrices », txtSeuil_Validate :862).</summary>
    internal static (bool Debitrices, decimal? Seuil) Options(RechercheEcran recherche)
    {
        var seuil = CriteresConsultation.Montant(recherche.Critere(CritereSeuil));
        var debitrices = CriteresConsultation.OuiNon(recherche.Critere(CritereDebitrices)) ?? true;
        return (debitrices && !(seuil > 0), seuil);
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (debitrices, seuil) = Options(recherche);
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? "" : "AND (c.Abrege LIKE @texte OR pc.NumeroProcedure LIKE @texte OR py.Abrege LIKE @texte OR py.Libelle LIKE @texte)";
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", texte, StringComparison.Ordinal), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@debitrices", debitrices ? 1 : 0),
            new SqlParameter("@seuil", System.Data.SqlDbType.Money) { Value = (object?)seuil ?? DBNull.Value }, new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte ?? "")));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var solde = CriteresConsultation.Decimal(r, "SoldePayeur") ?? 0m;
        return new LigneLue(FormeLigne.Texte(r, "Abrege"),
            FormeLigne.Joindre($"PC {FormeLigne.Texte(r, "PRCLL_NUM_PC")}", FormeLigne.Texte(r, "PYEUR_LIBELLE"), $"facturé {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "Facture"))}",
                $"encaissé {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "Encaisse"))}", $"solde du payeur {CriteresConsultation.Euros(solde)}",
                $"solde du compte {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "SoldeCompte"))}"),
            Groupe, solde < 0 ? "AFaire" : solde == 0 ? "Validee" : "EnCours", [])
        { Id = $"{FormeLigne.Texte(r, "Client")}-{FormeLigne.Texte(r, "PYEUR_ID_PYEUR")}" };
    }
}

/// <summary>
/// « Écritures par tiers payeur » (PROC_RECAPPCPYEUR, frmRecapPCPyeur.frm) :
///   - « IMPRIMER » (cmdImprimer_Click :381-407) : le relevé de compte PC des lignes cochées, chacune à son payeur (« IdClient¨IdPayeur »), sans
///     relevé partiel, avec la lettre d'envoi si « Avec lettre d'envoi » (cochée par défaut) -- RelevesComptesPc ;
///   - « IMPRIMER LA SÉLECTION » (cmdImpSelect_Click :425-567) : le document Word « DETAIL DES n COMPTES SELECTIONNES » -- le tableau Abrégé, PC,
///     Nom, Fact., Enc., Solde/Pyeur, Solde des lignes cochées et leur ligne « Totaux » (« n PC », sommes au format « # ### ##0.00 ») --, que RIG v2
///     ouvre dans Word sur le poste sans rien écrire en base : la V3 le rend à l'écran en .doc (ResultatGeste.Fichier, RTF), comme le récapitulatif
///     des injonctions (EcrivainInjonctionsComptesAnnuels.FichierRecapitulatif).
/// Sans ligne cochée : « Aucune PC n'est sélectionnée dans la liste. » (:391-397, :551).
/// ÉCART NOMMÉ : la case « Motivation » (strMotivation du relevé) n'a pas de colonne dans la requête du relevé de la V3.
/// </summary>
internal sealed class EcrivainRecapTiersPayeursPc : IEcrivainEcran
{
    public string Procedure => "PROC_RECAPPCPYEUR";
    public string Ecran => "Écritures par tiers payeur";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer", ImprimerSelection = "Imprimer la sélection", ParamLettre = "Avec lettre d'envoi";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom != Imprimer && nom != ImprimerSelection) return IssueGeste.Refuser($"Geste « {nom} » inconnu des écritures par tiers payeur : « {Imprimer} » ou « {ImprimerSelection} ».");
        var paires = new List<(string Cle, int Client, int Payeur)>();
        foreach (var cle in geste.Demande.Ids.Distinct())
        {
            var morceaux = cle.Split('-');
            if (morceaux.Length == 2 && int.TryParse(morceaux[0], NumberStyles.None, CultureInfo.InvariantCulture, out var c) && int.TryParse(morceaux[1], NumberStyles.None, CultureInfo.InvariantCulture, out var p))
                paires.Add((cle, c, p));
        }
        if (paires.Count == 0) return IssueGeste.Refuser("Aucune PC n'est sélectionnée dans la liste.");
        if (nom == Imprimer)
        {
            var lettre = CriteresConsultation.OuiNon(geste.Demande.Valeurs.GetValueOrDefault(ParamLettre)) ?? true;
            return await RelevesComptesPc.PoserAsync(geste, [.. paires.Select(x => new RelevesComptesPc.Compte(x.Client, x.Payeur))],
                new RelevesComptesPc.Options(false, null, geste.Maintenant.Date, false, lettre ? "1" : "0"), ct);
        }
        // Le détail des lignes cochées, relu dans la transaction du geste (les colonnes de la liste).
        var lignes = new List<string[]>();
        decimal fact = 0, enc = 0, soldePayeur = 0, solde = 0;
        var francais = CultureInfo.GetCultureInfo("fr-FR");
        string M(decimal m) => m.ToString("#,##0.00", francais).Replace('\u202F', ' ').Replace('\u00A0', ' ');
        foreach (var (_, client, payeur) in paires)
        {
            await using var r = await geste.LireAsync(LecteurRecapTiersPayeursPc.Requete.Replace("/*filtres*/", "AND c.Id = @c AND py.Id = @p", StringComparison.Ordinal), ct,
                new SqlParameter("@plafond", 1), new SqlParameter("@debitrices", System.Data.SqlDbType.Int) { Value = 0 }, new SqlParameter("@seuil", System.Data.SqlDbType.Money) { Value = DBNull.Value },
                new SqlParameter("@c", client), new SqlParameter("@p", payeur));
            if (!await r.ReadAsync(ct)) continue;
            var (f, e, sp, s) = (CriteresConsultation.Decimal(r, "Facture") ?? 0m, CriteresConsultation.Decimal(r, "Encaisse") ?? 0m,
                                 CriteresConsultation.Decimal(r, "SoldePayeur") ?? 0m, CriteresConsultation.Decimal(r, "SoldeCompte") ?? 0m);
            fact += f; enc += e; soldePayeur += sp; solde += s;
            lignes.Add([FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "PRCLL_NUM_PC"), FormeLigne.Texte(r, "PYEUR_LIBELLE"), M(f), M(e), M(sp), M(s)]);
        }
        if (lignes.Count == 0) return IssueGeste.Refuser("Aucune PC n'est sélectionnée dans la liste.");
        lignes.Add(["Totaux", "", $"{lignes.Count} PC", M(fact), M(enc), M(soldePayeur), M(solde)]);
        var titre = "DETAIL " + (lignes.Count - 1 > 1 ? $"DES {lignes.Count - 1} COMPTES SELECTIONNES" : " DU COMPTE SELECTIONNE");
        var fichier = $"Détail des comptes sélectionnés le {geste.Maintenant.ToString("dd-MM-yyyy HH-mm-ss", CultureInfo.InvariantCulture)}.doc";
        return new IssueGeste.Fait($"{titre} : le document Word est rendu sur le poste ({fichier}).",
            [new TraceGeste("client", $"le détail de {lignes.Count - 1} compte{(lignes.Count - 1 > 1 ? "s" : "")} PC", null, "a ouvert", null,
                new { Comptes = paires.Select(x => x.Cle).ToArray(), Fichier = fichier })], [.. paires.Select(x => x.Cle)])
        { Fichier = new FichierGeste(fichier, Rtf(titre, ["Abrégé", "PC", "Nom", "Fact.", "Enc.", "Solde/Pyeur", "Solde"], lignes)) };
    }

    /// <summary>Le document de cmdImpSelect_Click en RTF, que Word ouvre : le titre gras souligné centré, le tableau à en-tête gras, la dernière ligne
    /// (les totaux) en gras, les montants à droite.</summary>
    internal static string Rtf(string titre, IReadOnlyList<string> colonnes, IReadOnlyList<string[]> lignes)
    {
        static string Texte(string texte)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in texte)
                sb.Append(c switch { '\\' => @"\\", '{' => @"\{", '}' => @"\}", _ when c > 126 => $@"\u{(short)c}?", _ => c.ToString() });
            return sb.ToString();
        }
        var largeur = 10400 / colonnes.Count;
        string Ligne(IReadOnlyList<string> cellules, bool gras)
        {
            var sb = new System.Text.StringBuilder(@"\trowd\trgaph70");
            for (var i = 1; i <= colonnes.Count; i++) sb.Append($@"\clbrdrt\brdrs\clbrdrl\brdrs\clbrdrb\brdrs\clbrdrr\brdrs\cellx{i * largeur}");
            for (var i = 0; i < cellules.Count; i++)
                sb.Append($@"\pard\intbl{(i >= 3 ? @"\qr" : i == 2 ? @"\ql" : @"\qc")}{(gras ? @"\b" : "")} {Texte(cellules[i])}{(gras ? @"\b0" : "")}\cell");
            return sb.Append(@"\row").ToString();
        }
        var rtf = new System.Text.StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}}\paperw11906\paperh16838\margl720\margr720\fs20");
        rtf.Append($@"\pard\qc\b\ul {Texte(titre)}\ul0\b0\par\par\par\par");
        rtf.Append(Ligne(colonnes, gras: true));
        for (var i = 0; i < lignes.Count; i++) rtf.Append(Ligne(lignes[i], gras: i == lignes.Count - 1));
        return rtf.Append(@"\pard\par}").ToString();
    }
}

/// <summary>
/// « Ventilation du coût des PC » (PROC_PCREPART, frmPCReppart.frm cmdImprimer_Click :230-359) : par compte PC (groupe PC), le TTC et la TVA de ses
/// factures non nulles, et, de ses articles : les huissiers (code HUIS% ou %826), le journal (JOUR%), les notifications (NOTI%), les autres débours
/// (hors HUIS, JOUR, NOTI, 826, W826), le BODACC, l'INPI et le HT (PUHT × quantité). « Procédures actives » (par défaut) : les comptes hors sommeil ;
/// « Sur une période » : les factures créées entre les deux dates (« &gt; début 00:00:00 et &lt; fin 23:59:59 »), du 1er du mois à aujourd'hui par
/// défaut (Form_Load :151-152). Les cases (Huissier, Journal, Notification, Autre, BODACC, INPI) passent à l'état les colonnes qu'il montre
/// (chkHuis … chkINPI). Triée par abrégé. L'écran s'ouvre sur ses paramètres, sans liste, comme la fenêtre : la recherche donne les lignes.
/// </summary>
internal sealed class LecteurVentilationCoutPc : IRechercheEcran
{
    public string Procedure => "PROC_PCREPART";

    internal const string CriterePeriode = "Sur une période", CritereDates = "Période", Groupe = "Comptes PC";
    internal static readonly string[] Cases = ["Huissier", "Journal", "Notification", "Autre", "BODACC", "INPI"];

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePeriode, CritereDates, .. Cases];

    internal sealed record Options(bool Periode, DateTime Du, DateTime Au, IReadOnlyDictionary<string, bool> Colonnes);

    internal static Options Lire(RechercheEcran recherche, DateTime aujourdhui)
    {
        var bornes = (recherche.Critere(CritereDates) ?? "").Split('|');
        var du = CriteresConsultation.Date(bornes[0]) ?? new DateTime(aujourdhui.Year, aujourdhui.Month, 1);
        var au = CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) ?? aujourdhui;
        return new Options(CriteresConsultation.OuiNon(recherche.Critere(CriterePeriode)) == true, du.Date, au.Date,
            Cases.ToDictionary(c => c, c => CriteresConsultation.OuiNon(recherche.Critere(c)) == true));
    }

    /// <summary>La requête de RIG v2 (:250-328), sur ses tables (<paramref name="v2"/>, celle que l'état relit) ou celles de la V3.</summary>
    internal static string Requete(Options o, bool v2, string? top = null)
    {
        string client = v2 ? "CLIENT AS c" : "fac.ClientNomme AS c", id = v2 ? "c.CLIEN_ID_CLIEN" : "c.Id", nom = v2 ? "c.CLIEN_NOM" : "c.Nom",
               abrege = v2 ? "c.CLIEN_ABREGE" : "c.Abrege", pc = v2 ? "c.CLIEN_IS_COMPTE_PC = 1" : "c.EstComptePc = 1", groupe = v2 ? "c.CLIEN_GROUPE" : "c.Groupe",
               statut = v2 ? "c.CLIEN_STATUT" : "c.Statut";
        string factures = v2 ? "FACTURE" : TablesPieces.Factures, articles = v2 ? "ARTICLE_UTILISE" : TablesPieces.Articles;
        var periode = o.Periode ? $" and ff.FACTU_DATE_CREATION > '{o.Du:yyyy-MM-dd} 00:00:00' and ff.FACTU_DATE_CREATION < '{o.Au:yyyy-MM-dd} 23:59:59'" : "";
        string Somme(string colonne, string filtre, string alias)
            => $"(select isnull(sum({colonne}),0) from {articles} AS u inner join {factures} AS ff on ff.FACTU_NUMERO_FACTURE = u.ARTUT_NUMERO_FACTURE where u.ARTUT_ID_CLIEN = {id}{filtre}{periode}) as {alias}";
        string Case(string c) => o.Colonnes.GetValueOrDefault(c) ? "1" : "0";
        return $"""
            select {top}p.PRCLL_NUM_PC as num_pc, {nom} as clien_nom, {abrege} as clien_abrege, {Case("Huissier")} as chkHuis, {Case("Journal")} as chkJour,
                   {Case("Notification")} as chkNotif, {Case("Autre")} as chkAutre, {Case("BODACC")} as chkBODACC, {Case("INPI")} as chkINPI,
                   isnull(sum(f.FACTU_MONTANT_TTC),0) as montant_TTC,
                   {Somme("u.ARTUT_MONTANT_AUTRE", " and (u.ARTUT_CODE_ARTICLE like 'HUIS%' or u.ARTUT_CODE_ARTICLE like '%826')", "montant_HUIS")},
                   {Somme("u.ARTUT_MONTANT_AUTRE", " and u.ARTUT_CODE_ARTICLE like 'JOUR%'", "montant_JOUR")},
                   {Somme("u.ARTUT_MONTANT_AUTRE", " and u.ARTUT_CODE_ARTICLE like 'NOTI%'", "montant_NOTI")},
                   {Somme("u.ARTUT_MONTANT_AUTRE", " and left(u.ARTUT_CODE_ARTICLE,4) not in ('HUIS','JOUR','NOTI','826','W826')", "montant_AUTRE")},
                   {Somme("u.ARTUT_MONTANT_BODACC", "", "bodacc")}, {Somme("u.ARTUT_MONTANT_INPI", "", "inpi")}, {Somme("u.ARTUT_PRIX_UHT * u.ARTUT_QUANTITE", "", "HT")},
                   isnull(sum(f.FACTU_MONTANT_TVA),0) as TVA
            from {LecteurEtatComptesPc.Procedures(v2)} AS p inner join {client} on {id} = p.PRCLL_ID_CLIEN inner join {factures} AS f on f.FACTU_ID_CLIEN = {id}
            where {pc} and {groupe} = 'PC'{(o.Periode ? $" and f.FACTU_DATE_CREATION > '{o.Du:yyyy-MM-dd} 00:00:00' and f.FACTU_DATE_CREATION < '{o.Au:yyyy-MM-dd} 23:59:59'" : $" AND {statut} <> 'S'")}
              and f.FACTU_MONTANT_TTC <> 0
            group by p.PRCLL_NUM_PC, {nom}, {abrege}, {id}
            {(top is null ? $"order by {abrege}" : "")}
            """;
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var o = Lire(recherche, aujourdhui);
        var lignes = new List<LigneLue>();
        await using (var cmd = new SqlCommand(Requete(o, v2: false), baseGreffe) { CommandTimeout = 120 })
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                decimal D(string colonne) => CriteresConsultation.Decimal(r, colonne) ?? 0m;
                var abrege = FormeLigne.Texte(r, "clien_abrege");
                lignes.Add(new LigneLue(abrege,
                    FormeLigne.Joindre($"PC {FormeLigne.Texte(r, "num_pc")}", FormeLigne.Texte(r, "clien_nom"), $"TTC {CriteresConsultation.Euros(D("montant_TTC"))}",
                        $"HT {CriteresConsultation.Euros(D("HT"))}", $"TVA {CriteresConsultation.Euros(D("TVA"))}",
                        D("montant_HUIS") != 0 ? $"huissiers {CriteresConsultation.Euros(D("montant_HUIS"))}" : null,
                        D("montant_JOUR") != 0 ? $"journal {CriteresConsultation.Euros(D("montant_JOUR"))}" : null,
                        D("montant_NOTI") != 0 ? $"notifications {CriteresConsultation.Euros(D("montant_NOTI"))}" : null,
                        D("montant_AUTRE") != 0 ? $"autres {CriteresConsultation.Euros(D("montant_AUTRE"))}" : null,
                        D("bodacc") != 0 ? $"BODACC {CriteresConsultation.Euros(D("bodacc"))}" : null, D("inpi") != 0 ? $"INPI {CriteresConsultation.Euros(D("inpi"))}" : null),
                    Groupe, "Validee", [])
                {
                    Id = $"{abrege}:{lignes.Count + 1}",
                    Valeurs = [FormeLigne.Texte(r, "num_pc"), abrege, FormeLigne.Texte(r, "clien_nom"), CriteresConsultation.MontantFiche(D("montant_TTC")),
                               CriteresConsultation.MontantFiche(D("HT")), CriteresConsultation.MontantFiche(D("TVA")), CriteresConsultation.MontantFiche(D("montant_HUIS")),
                               CriteresConsultation.MontantFiche(D("montant_JOUR")), CriteresConsultation.MontantFiche(D("montant_NOTI")),
                               CriteresConsultation.MontantFiche(D("montant_AUTRE")), CriteresConsultation.MontantFiche(D("bodacc")), CriteresConsultation.MontantFiche(D("inpi"))],
                });
            }
        var texte = recherche.Texte?.Trim();
        var gardees = string.IsNullOrEmpty(texte) ? lignes
            : lignes.Where(l => l.Nom.Contains(texte, StringComparison.OrdinalIgnoreCase) || l.Precisions.Contains(texte, StringComparison.OrdinalIgnoreCase)).ToList();
        return new LignesLues([.. gardees.Take(plafond)], gardees.Count);
    }
}

/// <summary>« Ventilation du coût des PC » (PROC_PCREPART, frmPCReppart.frm) : « Visualiser » (cmdImprimer_Click :230-359) pose l'état
/// Expresso_PCRepart.rpt, titré « Ventilation du coût des PC entre le &lt;début&gt; et le &lt;fin&gt; » ou « … actives au &lt;aujourd'hui&gt; » (« DD mmmm
/// YYYY »), dans la file des éditions ; « La date de fin ne peut pas être inférieure à la date de début. » (:236-239) ; sans ligne, RIG v2 n'ouvre rien
/// (« If Not rstRecordset.EOF ») : la V3 le dit. NON REPRIS (nommé) : la ventilation des PRÉVENTIONS (binPrev) -- l'onglet « Préventions » n'est
/// pas rangé dans ce lot.</summary>
internal sealed class EcrivainVentilationCoutPc : IEcrivainEcran
{
    public string Procedure => "PROC_PCREPART";
    public string Ecran => "Ventilation du coût des PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la ventilation du coût des PC : RIG v2 n'a que « {Visualiser} ».");
        var o = LecteurVentilationCoutPc.Lire(new RechercheEcran(null, geste.Demande.Valeurs), geste.Maintenant);
        if (o.Periode && o.Au < o.Du)
            return IssueGeste.Refuser("La date de fin ne peut pas être inférieure à la date de début.",
                [new ChampEnErreur(LecteurVentilationCoutPc.CritereDates, "La date de fin ne peut pas être inférieure à la date de début.")]);
        int n = 0;
        decimal total = 0m;
        await using (var r = await geste.LireAsync($"SELECT COUNT(*), ISNULL(SUM(e.montant_TTC), 0) FROM ({LecteurVentilationCoutPc.Requete(o, v2: false, "TOP (100) PERCENT ")}) AS e", ct))
            if (await r.ReadAsync(ct)) { n = r.GetInt32(0); total = Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture); }
        if (n == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement + " : aucun compte PC n'a de facture sur ces critères.");
        var titre = o.Periode ? $"Ventilation du coût des PC entre le {RelevesComptesPc.Jour(o.Du)} et le {RelevesComptesPc.Jour(o.Au)}"
                              : $"Ventilation du coût des PC actives au {RelevesComptesPc.Jour(geste.Maintenant)}";
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("PCREPART", titre, "Expresso_PCRepart.rpt", LecteurVentilationCoutPc.Requete(o, v2: true), n, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre} : {n} compte{(n > 1 ? "s" : "")} PC, {CriteresConsultation.Euros(total)} TTC, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = "Expresso_PCRepart.rpt", Lignes = n, Total = total })], [cle])
            { Editions = [edition] };
    }
}

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES LETTRES-CHÈQUES DE L'EXPRESSO, LUES DANS LA BASE DU GREFFE (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 09/12/2026). Descripteurs :
// Pont/EcransGeneres/ExpressoEncaissements.cs ; gestes : EcrivainLettresCheques.cs. Mode d'emploi : LecteurEcran.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
//   - « Lettres-chèques groupées » (PROC_LCGROUPEES) : frmLCGroupees.frm, CmdCharger_Click (:639-704) -- un client divers obligatoire,
//     de type « D » (sinon RIG v2 refuse de charger : la V3 ne rend aucune ligne) -- puis CalculerAffairesRemb (:706-794) : par affaire et
//     client de ses ventilations, la somme ventilée moins les factures TTC du client sur les demandes de l'affaire (FACTURE x DEMANDE), au
//     moins égale au rompu (EXPRESSO_REMBOURSEMENT, sinon GRPAR_ROMPU : Form_Activate :1785-1847) ; la période porte sur les affaires
//     ventilées OU facturées dans la période (:727-748). TraiterAffaire (:796-894) garde les affaires terminées (VerifFinAffaire,
//     ModGeneral.bas:2448-2487 : aucune demande hors des états V, T, R, O, X et aucun article tarifé non facturé au client) et, si tous les
//     services ne sont pas cochés, d'un service choisi (m_VerifService :896-940 : la catégorie de domaine d'une demande de l'affaire). Le
//     bénéficiaire : le client à son adresse par défaut, « civilité nom prénom » sans « PM » (:834-848). Ordre : affaire, client (:752).
//     Les services : ADM, ENDETT, LEGAL, JUDIC, PROCOLL, RCS, séparés par des virgules ; vide = tous (le défaut de la fenêtre). Le filtre
//     lit v2.CATEGORIE, que la reprise des bases de la V3 ne recopie pas aujourd'hui : sans elle, il ne filtre pas (comme « tous »).
//     REGLE D'ETAT : un bénéficiaire nommé -> AFaire « À rembourser » ; sans nom -> EnCours « Bénéficiaire à compléter » (l'avertissement
//     « Nom client vide », :697-700). Une affaire remboursée sort de la liste (son solde tombe sous le rompu). Id = « affaire:client ».
// Dans la base V3, CLIENT est rec.Client (Id = CLIEN_ID_CLIEN) et CLIENT_ADRESSE rec.ClientAdresse.
// ============================================================

/// <summary>« Lettres-chèques groupées » (PROC_LCGROUPEES) : les affaires d'un client divers à rembourser (voir l'en-tête).</summary>
internal sealed class LecteurLettresChequesGroupees : IRechercheEcran
{
    public string Procedure => "PROC_LCGROUPEES";

    internal const string CritereClient = "Client divers", CritereDu = "Du", CritereAu = "Au", CritereRompu = "Rompu", CritereServices = "Services";
    internal const string Groupe = "Trop-perçus";

    /// <summary>Les services de la fenêtre (m_VerifService :903-920), dans son ordre.</summary>
    internal static readonly string[] Services = ["ADM", "ENDETT", "LEGAL", "JUDIC", "PROCOLL", "RCS"];

    public IReadOnlyCollection<string> Criteres { get; } = [CritereClient, CritereDu, CritereAu, CritereRompu, CritereServices];

    /// <summary>Sans client divers, RIG v2 ne charge rien (« Vous n'avez pas sélectionné de client ! », :654-658) : la liste s'ouvre vide.</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var abrege = recherche.Critere(CritereClient)?.Trim();
        if (string.IsNullOrEmpty(abrege)) return new LignesLues([], 0);
        var services = ServicesChoisis(recherche.Critere(CritereServices));
        if (services is null || services.Count == 0) return new LignesLues([], 0);
        var rompu = recherche.Critere(CritereRompu) is { } texte ? CriteresConsultation.Montant(texte) : await RompuAsync(baseGreffe, null, ct);
        if (rompu is null) return new LignesLues([], 0);
        DateTime? du = null, au = null;
        if (recherche.Critere(CritereDu) is { } d) { du = CriteresConsultation.Date(d); if (du is null) return new LignesLues([], 0); }
        if (recherche.Critere(CritereAu) is { } a) { au = CriteresConsultation.Date(a); if (au is null) return new LignesLues([], 0); }
        var lues = await AffairesAsync(baseGreffe, null, abrege, du, au, rompu.Value, services, null, ct);
        var lignes = lues.Take(plafond).Select(Ligne).ToList();
        return new LignesLues(lignes, lues.Count);
    }

    /// <summary>Les services cochés : null si l'un n'en est pas un (rien ne se charge) ; vide saisi = tous.</summary>
    internal static List<string>? ServicesChoisis(string? saisie)
    {
        if (string.IsNullOrWhiteSpace(saisie)) return [.. Services];
        var choisis = new List<string>();
        foreach (var s in saisie.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var code = s.ToUpperInvariant();
            if (!Services.Contains(code)) return null;
            if (!choisis.Contains(code)) choisis.Add(code);
        }
        return choisis;
    }

    /// <summary>Le rompu de remboursement : EXPRESSO_REMBOURSEMENT (soc.Reglage), sinon GRPAR_ROMPU (soc.ParametreGreffe), sinon 0.</summary>
    internal static async Task<decimal?> RompuAsync(SqlConnection cnx, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT COALESCE((SELECT TOP (1) NULLIF(LTRIM(RTRIM(Valeur)), '') FROM soc.Reglage WHERE Code = 'EXPRESSO_REMBOURSEMENT'),
                            (SELECT TOP (1) CONVERT(varchar(40), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_ROMPU'), '0')
            """, cnx, tx);
        var valeur = Convert.ToString(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        return CriteresConsultation.Montant(valeur);
    }

    /// <summary>Une affaire à rembourser : ses montants et son bénéficiaire (m_RemplirLigneLsv :942-990).</summary>
    internal sealed record AffaireARembourser(int Affaire, int Client, DateTime? Creation, decimal Encaisse, decimal Facture, string Beneficiaire,
        string LigneAdresse, string SuiteAdresse, string CodePostal, string Ville, string Factures)
    {
        public decimal ARembourser => Encaisse - Facture;
        public string Id => $"{Affaire.ToString(CultureInfo.InvariantCulture)}:{Client.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// Les affaires à rembourser du client divers <paramref name="abrege"/> (CalculerAffairesRemb puis TraiterAffaire). <paramref name="affaires"/> non
    /// null : ces affaires seules, la période ignorée (l'écrivain relit les lignes cochées). Lit dans la transaction <paramref name="tx"/> s'il y en a une.
    /// </summary>
    internal static async Task<List<AffaireARembourser>> AffairesAsync(SqlConnection cnx, SqlTransaction? tx, string abrege, DateTime? du, DateTime? au,
        decimal rompu, IReadOnlyCollection<string> services, IReadOnlyCollection<int>? affaires, CancellationToken ct)
    {
        var filtres = new List<string>();
        var parametres = new List<SqlParameter> { new("@abrege", abrege), new("@rompu", rompu) };
        if (affaires is not null)
            filtres.Add(affaires.Count == 0 ? "1 = 0" : $"v.VENTI_ID_AFFRE IN ({string.Join(", ", affaires.Select(a => a.ToString(CultureInfo.InvariantCulture)))})");
        else if (du is not null || au is not null)
        {
            // :727-748 : ventilées dans la période, OU facturées dans la période (FACTU_DATE_CREATION).
            var ventile = string.Join(" AND ", new[] { du is null ? null : "vp.VENTI_DATE_VENTILATION >= @du", au is null ? null : "vp.VENTI_DATE_VENTILATION < @auExclu" }.OfType<string>());
            var facture = string.Join(" AND ", new[] { du is null ? null : "fp.FACTU_DATE_CREATION >= @du", au is null ? null : "fp.FACTU_DATE_CREATION < @auExclu" }.OfType<string>());
            filtres.Add($"(v.VENTI_ID_AFFRE IN (SELECT vp.VENTI_ID_AFFRE FROM v2.VENTILATION AS vp WHERE {ventile}) " +
                        $"OR v.VENTI_ID_AFFRE IN (SELECT dp.DMND_ID_AFFRE FROM v2.DEMANDE AS dp INNER JOIN v2.FACTURE AS fp ON fp.FACTU_NUM_DEMANDE = dp.DMND_NUM_DEMANDE WHERE {facture}))");
            if (du is not null) parametres.Add(new SqlParameter("@du", du.Value.Date));
            if (au is not null) parametres.Add(new SqlParameter("@auExclu", au.Value.Date.AddDays(1)));
        }
        // VerifFinAffaire (ModGeneral.bas:2455-2457) : DEMANDE LEFT JOIN ARTICLE_UTILISE de l'affaire, une demande hors V/T/R/O/X ou un article
        // non facturé du client -> l'affaire n'est pas terminée.
        var articles = await TableAsync(cnx, tx, "v2.ARTICLE_UTILISE", ct);
        var finAffaire = articles
            ? "NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS dd LEFT JOIN v2.ARTICLE_UTILISE AS au2 ON au2.ARTUT_ID_AFFRE = dd.DMND_ID_AFFRE " +
              "WHERE dd.DMND_ID_AFFRE = s.Affaire AND (ISNULL(dd.DMND_ETAT_DEMANDE, '') NOT IN ('V', 'T', 'R', 'O', 'X') " +
              "OR (au2.ARTUT_NUMERO_FACTURE IS NULL AND au2.ARTUT_ID_CLIEN = s.Client)))"
            : "NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS dd WHERE dd.DMND_ID_AFFRE = s.Affaire AND ISNULL(dd.DMND_ETAT_DEMANDE, '') NOT IN ('V', 'T', 'R', 'O', 'X'))";
        // m_VerifService : seulement si tous les services ne sont pas choisis, et si la base a la table des catégories.
        var service = "";
        if (services.Count < Services.Length && await TableAsync(cnx, tx, "v2.CATEGORIE", ct))
            service = " AND EXISTS (SELECT 1 FROM v2.DEMANDE AS ds INNER JOIN v2.CATEGORIE AS ca ON ca.CTGR_REFERENCE = ds.DMND_CODE_PROSS " +
                      "INNER JOIN v2.CATEGORIE AS cb ON ca.CTGR_ID_CTGR_DOMAINE = cb.CTGR_ID_CTGR WHERE ds.DMND_ID_AFFRE = s.Affaire " +
                      $"AND cb.CTGR_REFERENCE IN ({string.Join(", ", services.Select(x => "'" + x + "'"))}))";
        var sql = $"""
            WITH s AS (
                SELECT v.VENTI_ID_AFFRE AS Affaire, v.VENTI_ID_CLIEN AS Client, a.AFFRE_DATE_CREATION AS Creation, SUM(v.VENTI_MONTANT) AS Encaisse,
                       ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC) FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                               WHERE d.DMND_ID_AFFRE = v.VENTI_ID_AFFRE AND f.FACTU_ID_CLIEN = v.VENTI_ID_CLIEN), 0) AS Facture
                FROM v2.VENTILATION AS v
                INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
                INNER JOIN v2.AFFAIRE AS a ON a.AFFRE_ID_AFFRE = v.VENTI_ID_AFFRE
                WHERE c.Abrege = @abrege AND c.Type = 'D' {string.Concat(filtres.Select(x => " AND " + x))}
                GROUP BY v.VENTI_ID_AFFRE, v.VENTI_ID_CLIEN, a.AFFRE_DATE_CREATION)
            SELECT s.Affaire, s.Client, s.Creation, s.Encaisse, s.Facture,
                   LTRIM(RTRIM(CONCAT(CASE WHEN LTRIM(RTRIM(ISNULL(c.Civilite, ''))) IN ('', 'PM') THEN '' ELSE c.Civilite + ' ' END, c.Nom, ' ', c.Prenom))) AS Beneficiaire,
                   ISNULL(ad.LigneAdresse, '') AS LigneAdresse, ISNULL(ad.SuiteAdresse, '') AS SuiteAdresse, ISNULL(ad.CodePostal, '') AS CodePostal,
                   ISNULL(ad.Localite, '') AS Ville,
                   ISNULL(STUFF((SELECT ', ' + f.FACTU_NUMERO_FACTURE FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                                 WHERE d.DMND_ID_AFFRE = s.Affaire AND f.FACTU_ID_CLIEN = s.Client ORDER BY f.FACTU_NUMERO_FACTURE FOR XML PATH('')), 1, 2, ''), '') AS Factures
            FROM s
            INNER JOIN rec.Client AS c ON c.Id = s.Client
            OUTER APPLY (SELECT TOP (1) ca.LigneAdresse, ca.SuiteAdresse, ca.CodePostal, ca.Localite FROM rec.ClientAdresse AS ca
                         WHERE ca.IdClient = c.Id AND ca.ParDefaut = 1 ORDER BY ca.Id) AS ad
            WHERE s.Encaisse - s.Facture >= @rompu AND {finAffaire}{service}
            ORDER BY s.Affaire, s.Client
            """;
        await using var cmd = new SqlCommand(sql, cnx, tx);
        cmd.Parameters.AddRange([.. parametres]);
        var lues = new List<AffaireARembourser>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lues.Add(new AffaireARembourser(r.GetInt32(0), r.GetInt32(1), FormeLigne.DateDe(r, "Creation"), CriteresConsultation.Decimal(r, "Encaisse") ?? 0m,
                CriteresConsultation.Decimal(r, "Facture") ?? 0m, FormeLigne.Texte(r, "Beneficiaire"), FormeLigne.Texte(r, "LigneAdresse"),
                FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Ville"), FormeLigne.Texte(r, "Factures")));
        return lues;
    }

    internal static async Task<bool> TableAsync(SqlConnection cnx, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID(@t)", cnx, tx);
        cmd.Parameters.AddWithValue("@t", table);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }

    private static LigneLue Ligne(AffaireARembourser a)
    {
        var nom = a.Beneficiaire.Length > 0 ? a.Beneficiaire : "sans nom";
        var precisions = FormeLigne.Joindre(a.Creation is { } c ? $"du {FormeLigne.Date(c)}" : null, $"encaissé {CriteresConsultation.Euros(a.Encaisse)}",
            $"facturé {CriteresConsultation.Euros(a.Facture)}", $"à rembourser {CriteresConsultation.Euros(a.ARembourser)}", nom,
            a.Factures.Length > 0 ? $"factures {a.Factures}" : null);
        return new LigneLue($"Affaire {a.Affaire.ToString(CultureInfo.InvariantCulture)}", precisions, Groupe, a.Beneficiaire.Length > 0 ? "AFaire" : "EnCours", [])
        {
            Id = a.Id,
        };
    }
}

/// <summary>
/// « Chèques émis perdus » (PROC_ENCPERDUS) : les lettres-chèques émises puis ratées ou perdues, la table ENCAISSEMENT_EMIS_RATES. Mode
/// d'emploi : LecteurEcran.cs ; gestes : EcrivainChequesPerdus (EcrivainLettresCheques.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) : le menu ENCPERDUS (frmLeft.frm:779-782) ouvre
/// frmEncRemisRates.frm ; ChargeList (:283-396) : « Select * FROM ENCAISSEMENT_EMIS_RATES WHERE ENCER_DATE_CREATION &gt;= &lt;du&gt; AND
/// ENCER_DATE_CREATION &lt;= &lt;au&gt; », du 1er janvier de l'année à maintenant (Form_Load :269-270), sans ORDER BY (la V3 : par identifiant).
/// Chaque ligne : le numéro de titre, la date, le montant, le motif (ENCER_RAISON_ECHEC), l'abrégé et le nom du client (ENCER_ID_CLIENT
/// non vide et non 0), l'affaire, sinon -- une lettre-chèque de fournisseur -- le fournisseur de la ligne d'écriture (COMPTA_FOURNISSEUR par
/// CLECR_ID_CFOUR_LC, :336-346), et le code de la banque (:350-357). Dans la base V3, CLIENT est rec.Client (Id = CLIEN_ID_CLIEN) : un client
/// que la reprise n'a pas recopié laisse son nom vide (196 des 200 lignes de la copie de RIG_DEV, toutes de 2004-2005).
/// GROUPES : « Chèques perdus » (une affaire) / « Lettres-chèques fournisseurs » (sans affaire : RIG v2 n'en permet pas la modification,
/// :402-405). ETAT : fournisseur -> EnCours ; client introuvable -> AFaire « Sans client » ; sinon Validee « Enregistré ».
/// </summary>
internal sealed class LecteurChequesPerdus : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_ENCPERDUS";

    internal const string ColTitre = "N° de titre", ColDate = "Date", ColMontant = "Montant", ColMotif = "Motif de la perte", ColAbrege = "Abrégé client",
                          ColNom = "Nom client", ColAffaire = "N° d'affaire", ColBanque = "Banque";
    internal const string CritereDu = "Du", CritereAu = "Au";
    internal const string Perdus = "Chèques perdus", Fournisseurs = "Lettres-chèques fournisseurs";
    internal const string SectionCheque = "Chèque", SectionPerte = "Perte";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDu, CritereAu, ColTitre, ColMotif, ColAbrege];

    private const string Colonnes = """
        e.ENCER_ID_ENCER, e.ENCER_NUM_TITRE, e.ENCER_DATE_CREATION, e.ENCER_MONTANT, e.ENCER_RAISON_ECHEC, e.ENCER_ID_CLIENT, e.ENCER_ID_AFFAIRE,
        e.ENCER_ID_CLECR, c.Abrege, c.Nom, b.BANQU_CODE, f.CFOUR_DESIGNATION
        """;

    private const string Jointures = """
        FROM v2.ENCAISSEMENT_EMIS_RATES AS e
        LEFT JOIN rec.Client AS c ON c.Id = e.ENCER_ID_CLIENT AND e.ENCER_ID_CLIENT <> 0
        LEFT JOIN v2.BANQUE AS b ON b.BANQU_ID_BANQU = e.ENCER_ID_BANQUE
        OUTER APPLY (SELECT TOP (1) cf.CFOUR_DESIGNATION FROM v2.COMPTA_LIGNE_ECRITURE AS l
                     INNER JOIN v2.COMPTA_FOURNISSEUR AS cf ON cf.CFOUR_ID_CFOUR = l.CLECR_ID_CFOUR_LC
                     WHERE e.ENCER_ID_AFFAIRE IS NULL AND l.CLECR_ID_LIGNE_ECRITURE = e.ENCER_ID_CLECR) AS f
        """;

    private static readonly string Requete = $"""
        SELECT TOP (@plafond) {Colonnes}, COUNT(*) OVER () AS Total
        {Jointures}
        WHERE 1 = 1 /*filtres*/
        ORDER BY e.ENCER_ID_ENCER
        """;

    /// <summary>La période de RIG v2 (Form_Load :269-270) : du 1er janvier de l'année à maintenant.</summary>
    internal static (DateTime Du, DateTime Au) PeriodeParDefaut(DateTime maintenant) => (new DateTime(maintenant.Year, 1, 1), maintenant.Date);

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (du, au) = PeriodeParDefaut(aujourdhui);
        var f = new FiltresRecherche();
        f.Ajouter("e.ENCER_DATE_CREATION >= @du AND e.ENCER_DATE_CREATION < @auExclu", ("@du", du), ("@auExclu", au.AddDays(1)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("e.ENCER_NUM_TITRE LIKE @texte OR e.ENCER_RAISON_ECHEC LIKE @texte OR c.Abrege LIKE @texte OR c.Nom LIKE @texte",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        // Une borne saisie cherche à partir d'elle (ou jusqu'à elle) ; aucune : toutes les années, comme une recherche texte.
        if (CriteresConsultation.Date(recherche.Critere(CritereDu)) is { } du) f.Ajouter("e.ENCER_DATE_CREATION >= @du", ("@du", du.Date));
        if (CriteresConsultation.Date(recherche.Critere(CritereAu)) is { } au) f.Ajouter("e.ENCER_DATE_CREATION < @auExclu", ("@auExclu", au.Date.AddDays(1)));
        if (recherche.Critere(ColTitre) is { } t) f.Ajouter("e.ENCER_NUM_TITRE LIKE @titre", ("@titre", FormeLigne.Contient(t)));
        if (recherche.Critere(ColMotif) is { } m) f.Ajouter("e.ENCER_RAISON_ECHEC LIKE @motif", ("@motif", FormeLigne.Contient(m)));
        if (recherche.Critere(ColAbrege) is { } a) f.Ajouter("c.Abrege LIKE @abrege", ("@abrege", FormeLigne.Contient(a)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    /// <summary>Le nom affiché (:322-346) : le client, sinon le fournisseur d'une lettre-chèque de fournisseur.</summary>
    private static string NomClient(SqlDataReader r) =>
        FormeLigne.Texte(r, "Nom") is { Length: > 0 } nom ? nom : FormeLigne.Texte(r, "CFOUR_DESIGNATION");

    private static LigneLue Ligne(SqlDataReader r)
    {
        var titre = FormeLigne.Texte(r, "ENCER_NUM_TITRE");
        var date = FormeLigne.DateDe(r, "ENCER_DATE_CREATION");
        var montant = CriteresConsultation.Decimal(r, "ENCER_MONTANT");
        var affaire = FormeLigne.Texte(r, "ENCER_ID_AFFAIRE");
        var fournisseur = affaire.Length == 0;
        var abrege = FormeLigne.Texte(r, "Abrege");
        var nom = NomClient(r);
        var etat = fournisseur ? "EnCours" : abrege.Length == 0 ? "AFaire" : "Validee";
        return new LigneLue($"Chèque n° {titre} · {CriteresConsultation.Euros(montant)}",
            FormeLigne.Joindre($"perdu le {FormeLigne.Date(date)}", FormeLigne.Texte(r, "ENCER_RAISON_ECHEC"),
                nom.Length > 0 ? nom : abrege.Length > 0 ? abrege : "client introuvable", fournisseur ? "fournisseur" : $"affaire {affaire}",
                FormeLigne.Texte(r, "BANQU_CODE") is { Length: > 0 } b ? $"banque {b}" : null),
            fournisseur ? Fournisseurs : Perdus, etat, [])
        {
            Id = FormeLigne.Texte(r, "ENCER_ID_ENCER"),
            Valeurs = [titre, FormeLigne.DateFiche(date), CriteresConsultation.MontantFiche(montant), FormeLigne.Texte(r, "ENCER_RAISON_ECHEC"), abrege, nom,
                       affaire, FormeLigne.Texte(r, "BANQU_CODE")],
        };
    }

    /// <summary>La fiche d'un chèque perdu : seul le motif se modifie (zones grisées de frmNewEncRates en modification, Form_Activate
    /// :256-293).</summary>
    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        await using var r = await LectureV2.LireAsync(baseGreffe, $"SELECT {Colonnes} {Jointures} WHERE e.ENCER_ID_ENCER = @id", ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        var fournisseur = FormeLigne.Texte(r, "ENCER_ID_AFFAIRE").Length == 0;
        return new FicheEcran(Procedure, id, $"Chèque n° {FormeLigne.Texte(r, "ENCER_NUM_TITRE")}",
        [
            new SectionFiche(SectionCheque,
            [
                new ChampFiche(ColTitre, FormeLigne.Texte(r, "ENCER_NUM_TITRE")),
                new ChampFiche(ColDate, FormeLigne.DateFiche(FormeLigne.DateDe(r, "ENCER_DATE_CREATION"))),
                new ChampFiche(ColMontant, CriteresConsultation.MontantFiche(CriteresConsultation.Decimal(r, "ENCER_MONTANT"))),
                new ChampFiche(ColAbrege, FormeLigne.Texte(r, "Abrege")),
                new ChampFiche(ColNom, NomClient(r)),
                new ChampFiche(ColAffaire, FormeLigne.Texte(r, "ENCER_ID_AFFAIRE")),
                new ChampFiche(ColBanque, FormeLigne.Texte(r, "BANQU_CODE")),
            ]),
            new SectionFiche(SectionPerte, [new ChampFiche(ColMotif, FormeLigne.Texte(r, "ENCER_RAISON_ECHEC")) { Modifiable = !fournisseur }]),
        ]);
    }
}

/// <summary>
/// « Lettres-chèques des clients en compte » (PROC_LCCLTCPTE) : les comptes clients dont le crédit dépasse le débit. Mode d'emploi :
/// LecteurEcran.cs ; gestes : EcrivainLettresChequesComptes (EcrivainLettresCheques.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) : le menu LCCLTCPTE (frmLeft.frm:775-778) ouvre
/// frmLCCltComptes.frm. « Charger » (CmdCharger_Click :515-548, LancerRecherche :550-707) : les clients en compte (CLIEN_TYPE 'C') actifs
/// (CLIEN_STATUT 'A'), hors client d'attente (CLIEN_NUMERO_COMPTE &lt;&gt; '99999999'), à leur adresse par défaut, par abrégé ; « Du cpte »
/// et « au cpte » bornent l'abrégé (« au » vide = « du », txtCmpteDebut_Validate :1618-1637) ; deux numéros de PC (DetectComptePC,
/// ModGeneral.bas:1368) bornent la clé « siècle + 2 premiers + 4 derniers caractères » et, de même nature (PC, PI…), la gardent
/// (:572-581). Le solde (m_CalculSoldeCltCompte :1780-1831) : un compte standard part de son DERNIER solde (CLIENT_SOLDE, positif =
/// crédit, négatif = débit) et lui ajoute ses ventilations (crédit) et ses factures TTC (débit) datées de ce jour ou après (CDSup :
/// minuit) ; sans solde, rien (« &gt;= NULL ») ; un compte PC additionne toutes ses ventilations et toutes ses factures. Gardés : crédit -
/// débit STRICTEMENT au-dessus du montant minimum (txtRompu : EXPRESSO_REMBOURSEMENT, sinon GRPAR_ROMPU, Form_Activate :1340-1345).
/// Le payeur de la ventilation (colonne ID_Payeur, :613-636) : celui de la PC du compte PC (PROCEDURE_COLLECTIVE), sinon de sa prévention.
/// L'ordre de la lettre (AfficheDetails :1833-1922 puis cmdMAJ_Click, appelés pour chaque ligne :690-695) : le payeur principal de la PC
/// du client s'il paie ses factures ou ses ventilations, à son adresse ; sinon le client, « civilité nom prénom » sans « PM ».
/// La liste s'ouvre VIDE : RIG v2 ne charge rien avant « Charger » ; sans critère, « Charger » prend tous les clients (:526-532).
/// ÉCARTS NOMMÉS : l'adresse du client est son adresse par défaut (AfficheDetails relit la première adresse du client, sans ordre ni
/// filtre, :1846-1856) ; un compte PC sans PC ni prévention a un payeur nul (RIG v2 y laisse le payeur de la ligne précédente, :624-634).
/// GROUPES : « Clients en compte » / « Comptes PC ». ÉTAT : un ordre -> AFaire « À rembourser » ; sans ordre -> EnCours. Id = l'Id du client.
/// </summary>
internal sealed class LecteurLettresChequesComptes : IRechercheEcran
{
    public string Procedure => "PROC_LCCLTCPTE";

    internal const string CritereDu = "Du compte", CritereAu = "Au compte", CritereMinimum = "Montant minimum";
    internal const string GroupeComptes = "Clients en compte", GroupePc = "Comptes PC";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDu, CritereAu, CritereMinimum];

    /// <summary>Un compte à rembourser : son solde, son ordre et l'adresse de la lettre, le payeur de la ventilation (0 = aucun).</summary>
    internal sealed record CompteARembourser(int Client, string Abrege, bool Pc, decimal Debit, decimal Credit, string Ordre, string LigneAdresse,
        string SuiteAdresse, string CodePostalVille, int Payeur)
    {
        public decimal Solde => Credit - Debit;
        public string Id => Client.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Les bornes saisies : l'abrégé, ou la clé d'un numéro de PC et sa nature.</summary>
    internal sealed record Plage(string? Du, string? Au, bool NumerosPc, string? Nature);

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var minimum = recherche.Critere(CritereMinimum) is { } texte ? CriteresConsultation.Montant(texte)
            : await LecteurLettresChequesGroupees.RompuAsync(baseGreffe, null, ct);
        if (minimum is null) return new LignesLues([], 0);
        var lus = await ComptesAsync(baseGreffe, null, PlageDe(recherche.Critere(CritereDu), recherche.Critere(CritereAu), aujourdhui), minimum.Value, null, ct);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            lus = [.. lus.Where(c => c.Abrege.Contains(recherche.Texte.Trim(), StringComparison.OrdinalIgnoreCase)
                                     || c.Ordre.Contains(recherche.Texte.Trim(), StringComparison.OrdinalIgnoreCase))];
        return new LignesLues([.. lus.Take(plafond).Select(Ligne)], lus.Count);
    }

    /// <summary>Les bornes de « Du compte » et « Au compte » (txtCmpteDebut_Validate, txtCmpteFin_Validate, LancerRecherche :572-581).</summary>
    internal static Plage PlageDe(string? du, string? au, DateTime aujourdhui)
    {
        du = string.IsNullOrWhiteSpace(du) ? null : du.Trim();
        au = string.IsNullOrWhiteSpace(au) ? du : au.Trim();
        if (du is null && au is null) return new Plage(null, null, false, null);
        if (du is not null && au is not null && NumeroPc(du, aujourdhui) is { } a && NumeroPc(au, aujourdhui) is { } b)
            return new Plage(a.Cle, b.Cle, true, string.Equals(a.Nature, b.Nature, StringComparison.OrdinalIgnoreCase) ? a.Nature.ToUpperInvariant() : null);
        return new Plage(du, au, false, null);
    }

    /// <summary>
    /// Un numéro de PC saisi (DetectComptePC, ModGeneral.bas:1368-1420 : 1 à 4 chiffres, 2 lettres, 1 à 4 chiffres), sa clé « AAAA + 4 derniers
    /// chiffres » (m_AutoCreeNumPC et ses deux formateurs, ModGeneral.bas : l'année sur 4 chiffres, le rang sur 4) et sa nature (les 2 lettres).
    /// </summary>
    internal static (string Cle, string Nature)? NumeroPc(string saisie, DateTime aujourdhui)
    {
        var m = System.Text.RegularExpressions.Regex.Match(saisie.Replace(" ", "", StringComparison.Ordinal), "^([0-9]{1,4})([A-Za-z]{2})([0-9]{1,4})$");
        if (!m.Success) return null;
        var avant = m.Groups[1].Value;
        var annee = aujourdhui.Year.ToString(CultureInfo.InvariantCulture);
        avant = avant.Length switch
        {
            1 => (string.CompareOrdinal(avant, annee[3..]) <= 0 ? annee[..3] : "200") + avant,
            2 => (string.CompareOrdinal(avant, "50") < 0 ? "20" : "19") + avant,
            3 => (string.CompareOrdinal(avant, "100") < 0 ? "2" : "1") + avant,
            _ => avant,
        };
        return (avant + m.Groups[3].Value.PadLeft(4, '0'), m.Groups[2].Value);
    }

    /// <summary>
    /// Les comptes à rembourser au-dessus de <paramref name="minimum"/>, par abrégé. <paramref name="clients"/> non null : ces clients seuls, les
    /// bornes ignorées (l'écrivain relit les lignes cochées dans sa transaction <paramref name="tx"/>).
    /// </summary>
    internal static async Task<List<CompteARembourser>> ComptesAsync(SqlConnection cnx, SqlTransaction? tx, Plage plage, decimal minimum,
        IReadOnlyCollection<int>? clients, CancellationToken ct)
    {
        var filtres = new List<string>();
        var parametres = new List<SqlParameter>();
        if (clients is not null)
            filtres.Add(clients.Count == 0 ? "1 = 0" : $"c.Id IN ({string.Join(", ", clients.Select(x => x.ToString(CultureInfo.InvariantCulture)))})");
        else if (plage.NumerosPc)
        {
            const string cle = "(CASE WHEN LEFT(c.Abrege, 2) < '50' THEN '20' ELSE '19' END + LEFT(c.Abrege, 2) + RIGHT(c.Abrege, 4))";
            filtres.Add($"{cle} >= @du AND {cle} <= @au AND ISNUMERIC(LEFT(c.Abrege, 2)) = 1");
            parametres.Add(new SqlParameter("@du", plage.Du));
            parametres.Add(new SqlParameter("@au", plage.Au));
            if (plage.Nature is not null) { filtres.Add("UPPER(SUBSTRING(c.Abrege, 3, 2)) = @nature"); parametres.Add(new SqlParameter("@nature", plage.Nature)); }
        }
        else
        {
            if (plage.Du is not null) { filtres.Add("c.Abrege >= @du"); parametres.Add(new SqlParameter("@du", plage.Du)); }
            if (plage.Au is not null) { filtres.Add("c.Abrege <= @au"); parametres.Add(new SqlParameter("@au", plage.Au)); }
        }
        // Les tables des PC, des préventions et des payeurs : une base qui ne les a pas (un banc) n'a ni payeur ni ordre de payeur.
        var pc = await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.PROCEDURE_COLLECTIVE", ct);
        var prevention = await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.PREVENTION", ct);
        var payeurs = await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.PAYEUR", ct)
                      && await DemandeClotureeV2ColonneAsync(cnx, tx, "v2.FACTURE", "FACTU_ID_PYEUR", ct);
        var applyPc = pc ? "OUTER APPLY (SELECT TOP (1) 1 AS Existe, pcl.PRCLL_ID_PYEUR AS Payeur FROM v2.PROCEDURE_COLLECTIVE AS pcl WHERE pcl.PRCLL_ID_CLIEN = c.Id) AS ppc"
                         : "OUTER APPLY (SELECT CAST(NULL AS int) AS Existe, CAST(NULL AS int) AS Payeur) AS ppc";
        var applyPrev = prevention ? "OUTER APPLY (SELECT TOP (1) pre.PREVE_ID_PYEUR AS Payeur FROM v2.PREVENTION AS pre WHERE pre.PREVE_ID_CLIEN = c.Id) AS ppr"
                                   : "OUTER APPLY (SELECT CAST(NULL AS int) AS Payeur) AS ppr";
        var applyOrdre = payeurs
            ? """
              OUTER APPLY (SELECT TOP (1) p.PYEUR_LIBELLE, p.PYEUR_LIGNE_ADRESSE, p.PYEUR_SUITE_ADRESSE, p.PYEUR_CODE_POSTAL, p.PYEUR_LOCALITE_POSTALE
                           FROM v2.PAYEUR AS p WHERE p.PYEUR_ID_PYEUR = ppc.Payeur AND p.PYEUR_IS_PRINCIPAL = 1
                             AND (EXISTS (SELECT 1 FROM v2.FACTURE AS fo WHERE fo.FACTU_ID_PYEUR = p.PYEUR_ID_PYEUR AND fo.FACTU_ID_CLIEN = c.Id)
                                  OR EXISTS (SELECT 1 FROM v2.VENTILATION AS vo WHERE vo.VENTI_ID_PYEUR = p.PYEUR_ID_PYEUR AND vo.VENTI_ID_CLIEN = c.Id))) AS op
              """
            : "OUTER APPLY (SELECT CAST(NULL AS varchar(255)) AS PYEUR_LIBELLE, CAST(NULL AS varchar(255)) AS PYEUR_LIGNE_ADRESSE, CAST(NULL AS varchar(255)) AS PYEUR_SUITE_ADRESSE, " +
              "CAST(NULL AS varchar(20)) AS PYEUR_CODE_POSTAL, CAST(NULL AS varchar(255)) AS PYEUR_LOCALITE_POSTALE) AS op";
        var sql = $"""
            SELECT c.Id, c.Abrege, ISNULL(c.EstComptePc, 0) AS EstComptePc,
                   LTRIM(RTRIM(CONCAT(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(c.Civilite, '')))) = 'PM' THEN '' ELSE ISNULL(c.Civilite, '') + ' ' END, c.Nom, ' ', c.Prenom))) AS NomClient,
                   ISNULL(ad.LigneAdresse, '') AS LigneAdresse, ISNULL(ad.SuiteAdresse, '') AS SuiteAdresse,
                   LTRIM(RTRIM(ISNULL(ad.CodePostal, '') + ' ' + ISNULL(ad.Localite, ''))) AS CodePostalVille,
                   CASE WHEN c.EstComptePc = 1 THEN ISNULL(tv.Total, 0) ELSE CASE WHEN so.Montant > 0 THEN so.Montant ELSE 0 END + ISNULL(pv.Total, 0) END AS Credit,
                   CASE WHEN c.EstComptePc = 1 THEN ISNULL(tf.Total, 0) ELSE CASE WHEN so.Montant < 0 THEN -so.Montant ELSE 0 END + ISNULL(pf.Total, 0) END AS Debit,
                   CASE WHEN c.EstComptePc = 1 AND ppc.Existe = 1 THEN ISNULL(ppc.Payeur, 0) WHEN c.EstComptePc = 1 THEN ISNULL(ppr.Payeur, 0) ELSE 0 END AS Payeur,
                   op.PYEUR_LIBELLE, op.PYEUR_LIGNE_ADRESSE, op.PYEUR_SUITE_ADRESSE,
                   LTRIM(RTRIM(ISNULL(op.PYEUR_CODE_POSTAL, '') + ' ' + ISNULL(op.PYEUR_LOCALITE_POSTALE, ''))) AS PayeurCodePostalVille
            FROM rec.Client AS c
            CROSS APPLY (SELECT TOP (1) ca.LigneAdresse, ca.SuiteAdresse, ca.CodePostal, ca.Localite FROM rec.ClientAdresse AS ca
                         WHERE ca.IdClient = c.Id AND ca.ParDefaut = 1 ORDER BY ca.Id) AS ad
            OUTER APPLY (SELECT TOP (1) cs.CLISO_DATE_SOLDE AS DateSolde, cs.CLISO_MONTANT AS Montant FROM v2.CLIENT_SOLDE AS cs
                         WHERE cs.CLISO_ID_CLIEN = c.Id ORDER BY cs.CLISO_DATE_SOLDE DESC) AS so
            OUTER APPLY (SELECT SUM(v.VENTI_MONTANT) AS Total FROM v2.VENTILATION AS v
                         WHERE v.VENTI_ID_CLIEN = c.Id AND v.VENTI_DATE_VENTILATION >= CAST(CAST(so.DateSolde AS date) AS datetime)) AS pv
            OUTER APPLY (SELECT SUM(f.FACTU_MONTANT_TTC) AS Total FROM v2.FACTURE AS f
                         WHERE f.FACTU_ID_CLIEN = c.Id AND f.FACTU_DATE_CREATION >= CAST(CAST(so.DateSolde AS date) AS datetime)) AS pf
            OUTER APPLY (SELECT SUM(v.VENTI_MONTANT) AS Total FROM v2.VENTILATION AS v WHERE c.EstComptePc = 1 AND v.VENTI_ID_CLIEN = c.Id) AS tv
            OUTER APPLY (SELECT SUM(f.FACTU_MONTANT_TTC) AS Total FROM v2.FACTURE AS f WHERE c.EstComptePc = 1 AND f.FACTU_ID_CLIEN = c.Id) AS tf
            {applyPc}
            {applyPrev}
            {applyOrdre}
            WHERE c.Type = 'C' AND c.Statut = 'A' AND c.NumeroCompte <> '99999999'{string.Concat(filtres.Select(x => " AND " + x))}
            ORDER BY c.Abrege, c.Id
            """;
        await using var cmd = new SqlCommand(sql, cnx, tx);
        cmd.Parameters.AddRange([.. parametres]);
        var lus = new List<CompteARembourser>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var credit = CriteresConsultation.Decimal(r, "Credit") ?? 0m;
            var debit = CriteresConsultation.Decimal(r, "Debit") ?? 0m;
            if (credit - debit <= minimum) continue;
            var parPayeur = FormeLigne.Texte(r, "PYEUR_LIBELLE").Trim() is { Length: > 0 };
            lus.Add(new CompteARembourser(r.GetInt32(0), FormeLigne.Texte(r, "Abrege"), Convert.ToBoolean(r["EstComptePc"], CultureInfo.InvariantCulture),
                debit, credit,
                parPayeur ? FormeLigne.Texte(r, "PYEUR_LIBELLE").Trim() : FormeLigne.Texte(r, "NomClient"),
                parPayeur ? FormeLigne.Texte(r, "PYEUR_LIGNE_ADRESSE").Trim() : FormeLigne.Texte(r, "LigneAdresse").Trim(),
                parPayeur ? FormeLigne.Texte(r, "PYEUR_SUITE_ADRESSE").Trim() : FormeLigne.Texte(r, "SuiteAdresse").Trim(),
                parPayeur ? FormeLigne.Texte(r, "PayeurCodePostalVille") : FormeLigne.Texte(r, "CodePostalVille"),
                CriteresConsultation.EntierDe(r, "Payeur") ?? 0));
        }
        return lus;
    }

    private static async Task<bool> DemandeClotureeV2ColonneAsync(SqlConnection cnx, SqlTransaction? tx, string table, string colonne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COL_LENGTH(@t, @c)", cnx, tx);
        cmd.Parameters.AddWithValue("@t", table);
        cmd.Parameters.AddWithValue("@c", colonne);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }

    private static LigneLue Ligne(CompteARembourser c)
    {
        var precisions = FormeLigne.Joindre(c.Ordre.Length > 0 ? $"à l'ordre de {c.Ordre}" : "sans ordre", $"débit {CriteresConsultation.Euros(c.Debit)}",
            $"crédit {CriteresConsultation.Euros(c.Credit)}", $"à rembourser {CriteresConsultation.Euros(c.Solde)}");
        return new LigneLue($"Compte {c.Abrege}", precisions, c.Pc ? GroupePc : GroupeComptes, c.Ordre.Length > 0 ? "AFaire" : "EnCours", []) { Id = c.Id };
    }
}

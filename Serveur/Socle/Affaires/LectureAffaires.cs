using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Affaires;

/// <summary>
/// LES LECTURES DES AFFAIRES (lot 7 du plan « Reconstruction de RIG — phase 3 » ; contrat : Contrats/Socle/Affaires.cs). LECTURE SEULE
/// (LectureV2) dans la base V3 du greffe : v2.AFFAIRE, v2.DEMANDE, v2.FACTURE, v2.VENTILATION, v2.ENCAISSEMENT, v2.ARTICLE_UTILISE,
/// v2.EXPRIMER, v2.INSTANCE, v2.PROCEDURE_COLLECTIVE recopiees ; CLIENT = rec.Client, UTILISATEUR = soc.Compte (IdV2).
/// </summary>
public static partial class LectureAffaires
{
    // ============================================================ TRA-006 : « Recherche Affaire » (RECHAFF)

    /// <summary>Le refus de RIG v2 quand rien n'est saisi (frmFusion.frm, cmdLancerRecherche_Click :441-444) ; RECHAFF ne cherche alors pas
    /// (OPE_RECHERCHE_COMMAND.cs:36-38).</summary>
    public const string SansCritere = "Vous n'avez pas saisi de critères de recherche. Saisissez au moins un critère.";

    /// <summary>Rien ne repond (frmFusion.frm, m_lswRemplir :1086, « saisie(s) » corrige).</summary>
    public const string Aucune = "Aucune affaire ne correspond au(x) critère(s) saisi(s).";

    /// <summary>
    /// Les affaires qui repondent a TOUS les criteres saisis (OPE_CRITERES.SearchQuery :30-125), la plus recente d'abord, au plus
    /// <see cref="CriteresAffaire.Plafond"/> (frmFusion : 50 par defaut, 200 au plus). Refus (le texte) : aucun critere, un numero
    /// d'affaire qui n'est pas un nombre, des dates a l'envers.
    ///   - n° d'affaire : AFFRE_ID_AFFRE ; n° de demande : une demande de l'affaire (en majuscules) ;
    ///   - n° de facture : la facture d'une demande de l'affaire, au format « AA-CCCCCC » (sans tiret, l'annee courante ; le chrono complete
    ///     a six chiffres : NumeroMetier.FormaterNumeroMetier(…, "ASC", "-", 2, 6)) ;
    ///   - n° de titre et payeur : UN encaissement ventile sur l'affaire qui porte ce titre ET dont le payeur contient ce texte ;
    ///   - client : un client (nom contient, ou abrege egal) de l'affaire par l'une des trois voies de RIG v2 -- l'intervenant d'une demande
    ///     (EXPRIMER), le client facture (FACTURE), le client d'un article (ARTICLE_UTILISE). ECART NOMME : RIG v2 joint ces deux dernieres voies
    ///     par UNION sans les autres criteres (:104-120) ; ici, tous les criteres valent pour les trois ;
    ///   - du / au : la date de creation de l'affaire, jours compris.
    /// </summary>
    public static async Task<(AffairesTrouvees? Trouvees, string? Refus)> RechercherAsync(SqlConnection cn, CriteresAffaire q, DateTime aujourdhui,
                                                                                         CancellationToken ct)
    {
        var conditions = new List<string>();
        var p = new List<SqlParameter>();
        var affaire = (q.Affaire ?? "").Trim();
        if (affaire.Length > 0)
        {
            if (!Regex.IsMatch(affaire, @"^\d{1,9}$")) return (null, $"« {affaire} » n'est pas un numéro d'affaire.");
            conditions.Add("a.AFFRE_ID_AFFRE = @affaire");
            p.Add(new SqlParameter("@affaire", int.Parse(affaire, CultureInfo.InvariantCulture)));
        }
        if (Plein(q.Demande) is { } demande)
        {
            conditions.Add("EXISTS (SELECT 1 FROM v2.DEMANDE AS d WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE AND d.DMND_NUM_DEMANDE = @demande)");
            p.Add(new SqlParameter("@demande", demande.ToUpperInvariant()));
        }
        if (Plein(q.Facture) is { } facture)
        {
            conditions.Add("""
                EXISTS (SELECT 1 FROM v2.DEMANDE AS d JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE
                        WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE AND f.FACTU_NUMERO_FACTURE = @facture)
                """);
            p.Add(new SqlParameter("@facture", NumeroFacture(facture, aujourdhui)));
        }
        var titre = Plein(q.Titre);
        var payeur = Plein(q.Payeur);
        if (titre is not null || payeur is not null)
        {
            conditions.Add("EXISTS (SELECT 1 FROM v2.VENTILATION AS v JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT " +
                           "WHERE v.VENTI_ID_AFFRE = a.AFFRE_ID_AFFRE" + (titre is null ? "" : " AND e.ENCMT_NUMERO_TITRE = @titre") +
                           (payeur is null ? "" : " AND e.ENCMT_DESIGNATION_PAYEUR LIKE @payeur") + ")");
            if (titre is not null) p.Add(new SqlParameter("@titre", titre));
            if (payeur is not null) p.Add(new SqlParameter("@payeur", FormeLigne.Contient(payeur)));
        }
        if (Plein(q.Client) is { } client)
        {
            const string leClient = "(c.Nom LIKE @clientNom OR c.Abrege = @clientAbrege)";
            var voies = new List<string>
            {
                $"EXISTS (SELECT 1 FROM v2.DEMANDE AS d JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE AND {leClient})",
                $"EXISTS (SELECT 1 FROM v2.ARTICLE_UTILISE AS au JOIN rec.Client AS c ON c.Id = au.ARTUT_ID_CLIEN WHERE au.ARTUT_ID_AFFRE = a.AFFRE_ID_AFFRE AND {leClient})",
            };
            // EXPRIMER (l'intervenant d'une demande) n'est recopie que si le greffe s'en sert : sans elle, les deux autres voies.
            if (await LectureV2.ValeurAsync(cn, "SELECT CASE WHEN OBJECT_ID(N'v2.EXPRIMER') IS NULL THEN 0 ELSE 1 END", ct) is 1)
                voies.Insert(0, $"EXISTS (SELECT 1 FROM v2.DEMANDE AS d JOIN v2.EXPRIMER AS x ON x.X_EXPRM_ID_DMND = d.DMND_ID_DMND JOIN rec.Client AS c ON c.Id = x.X_EXPRM_ID_CLIEN WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE AND {leClient})");
            conditions.Add("(" + string.Join(" OR ", voies) + ")");
            p.Add(new SqlParameter("@clientNom", FormeLigne.Contient(client)));
            p.Add(new SqlParameter("@clientAbrege", client));
        }
        if (q.Du is { } du && q.Au is { } au0 && au0 < du) return (null, "La date « au » est avant la date « du ».");
        if (q.Du is { } debut)
        {
            conditions.Add("a.AFFRE_DATE_CREATION >= @du");
            p.Add(new SqlParameter("@du", debut.ToDateTime(TimeOnly.MinValue)));
        }
        if (q.Au is { } fin)
        {
            conditions.Add("a.AFFRE_DATE_CREATION < @lendemain");
            p.Add(new SqlParameter("@lendemain", fin.AddDays(1).ToDateTime(TimeOnly.MinValue)));
        }
        if (conditions.Count == 0) return (null, SansCritere);

        var plafond = Math.Clamp(q.Plafond ?? RoutesSocleAffaires.PlafondParDefaut, 1, RoutesSocleAffaires.PlafondMaximum);
        p.Add(new SqlParameter("@plafond", plafond));
        var sql = $"""
            SELECT TOP (@plafond) a.AFFRE_ID_AFFRE, a.AFFRE_LIBELLE, a.AFFRE_DATE_CREATION,
                   ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_AFFRE = a.AFFRE_ID_AFFRE), 0)
                 - ISNULL((SELECT SUM(au.ARTUT_MONTANT_TTC) FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_ID_AFFRE = a.AFFRE_ID_AFFRE), 0) AS Solde,
                   STUFF((SELECT ',' + d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE
                          ORDER BY d.DMND_ID_DMND FOR XML PATH(''), TYPE).value('.', 'varchar(max)'), 1, 1, '') AS Demandes,
                   STUFF((SELECT DISTINCT ',' + f.FACTU_NUMERO_FACTURE FROM v2.DEMANDE AS d JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE
                          WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE FOR XML PATH(''), TYPE).value('.', 'varchar(max)'), 1, 1, '') AS Factures,
                   {TenuePar} AS TenuePar
            FROM v2.AFFAIRE AS a
            WHERE {string.Join(" AND ", conditions)}
            ORDER BY a.AFFRE_ID_AFFRE DESC
            """;
        var lues = new List<AffaireTrouvee>();
        await using (var r = await LectureV2.LireAsync(cn, sql, ct, [.. p]))
            while (await r.ReadAsync(ct))
                lues.Add(new AffaireTrouvee(Convert.ToInt32(r["AFFRE_ID_AFFRE"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "AFFRE_LIBELLE").Trim(),
                    FormeLigne.DateDe(r, "AFFRE_DATE_CREATION"), Math.Round(Convert.ToDecimal(r["Solde"], CultureInfo.InvariantCulture), 2),
                    Liste(FormeLigne.Texte(r, "Demandes")), Liste(FormeLigne.Texte(r, "Factures")),
                    FormeLigne.Texte(r, "TenuePar") is { Length: > 0 } t ? t : null));
        // Le badge de RECHAFF (OPE_RESULTATS.cs:66) : « 3 affaires trouvées ».
        var message = lues.Count == 0 ? Aucune : $"{lues.Count} affaire{(lues.Count > 1 ? "s" : "")} trouvée{(lues.Count > 1 ? "s" : "")}";
        return (new AffairesTrouvees([.. lues], message), null);
    }

    /// <summary>Le numero de facture comme RECHAFF le cherche (OPE_CRITERES.cs:82-84) : sans tiret, « AA- » de l'annee courante devant ;
    /// puis « AA-CCCCCC » (annee sur deux chiffres, chrono complete a six). Un texte qui n'a pas cette forme est cherche tel quel.</summary>
    public static string NumeroFacture(string saisi, DateTime aujourdhui)
    {
        var t = saisi.Trim().ToUpperInvariant();
        if (!t.Contains('-')) t = aujourdhui.ToString("yy", CultureInfo.InvariantCulture) + "-" + t;
        var m = Regex.Match(t, @"^(\d{1,4})-(\d{1,6})$");
        if (!m.Success) return t;
        var annee = m.Groups[1].Value;
        annee = annee.Length >= 2 ? annee[^2..] : annee.PadLeft(2, '0');
        return annee + "-" + m.Groups[2].Value.PadLeft(6, '0');
    }

    // ============================================================ TRA-007 : les affaires qu'un agent tient (LIBAFFAIRE)

    /// <summary>Au plus autant d'affaires tenues (le plafond des ecrans faits main).</summary>
    public const int PlafondVerrous = 500;

    /// <summary>
    /// Les affaires dont AFFRE_ID_UTLST_EN_COURS est renseigne, par numero (OPE_LISTAFFAIRE.cs:41-44 : « … from affaire INNER JOIN utilisateur
    /// ON AFFRE_ID_UTLST_EN_COURS = UTLST_ID_UTLST where AFFRE_ID_UTLST_EN_COURS IS NOT NULL order by AFFRE_ID_AFFRE ») : l'agent « CIVILITE
    /// PRENOM NOM » (:54), ses demandes. Une affaire tenue par un compte que la V3 ne connait pas n'est pas listee, comme l'INNER JOIN.
    /// </summary>
    public static async Task<AffairesVerrouillees> VerrouilleesAsync(SqlConnection cn, CancellationToken ct, int plafond = PlafondVerrous)
    {
        const string sql = """
            SELECT TOP (@plafond) a.AFFRE_ID_AFFRE, a.AFFRE_LIBELLE, a.AFFRE_DATE_CREATION, c.Civilite, c.Prenom, c.Nom, c.CompteWindows,
                   STUFF((SELECT ', ' + d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE
                          ORDER BY d.DMND_ID_DMND FOR XML PATH(''), TYPE).value('.', 'varchar(max)'), 1, 2, '') AS Demandes,
                   COUNT(*) OVER () AS Total
            FROM v2.AFFAIRE AS a
            CROSS APPLY (SELECT TOP (1) k.Civilite, k.Prenom, k.Nom, k.CompteWindows FROM soc.Compte AS k WHERE k.IdV2 = a.AFFRE_ID_UTLST_EN_COURS ORDER BY k.Id) AS c
            WHERE a.AFFRE_ID_UTLST_EN_COURS IS NOT NULL
            ORDER BY a.AFFRE_ID_AFFRE
            """;
        var lues = new List<AffaireVerrouillee>();
        var total = 0;
        await using var r = await LectureV2.LireAsync(cn, sql, ct, new SqlParameter("@plafond", plafond));
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
            var qui = string.Join(" ", new[] { FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "Nom") }
                                        .Select(m => m.Trim()).Where(m => m.Length > 0));
            lues.Add(new AffaireVerrouillee(Convert.ToInt32(r["AFFRE_ID_AFFRE"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "AFFRE_LIBELLE").Trim(),
                qui, FormeLigne.Texte(r, "CompteWindows").Trim(),
                [.. FormeLigne.Texte(r, "Demandes").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                FormeLigne.DateDe(r, "AFFRE_DATE_CREATION")));
        }
        return new AffairesVerrouillees([.. lues], total);
    }

    // ============================================================ TRA-008 : ce que porte un texte tape dans la palette

    /// <summary>Au plus autant d'elements par nature.</summary>
    public const int ParNature = 10;

    /// <summary>
    /// Ce que porte <paramref name="texte"/> dans la base du greffe, comme « Envoyer vers VGED » (OPE_RESULTATS.cs:1031-1110) cherche les types
    /// d'un numero (Numero.GetTypesNumero) : la PROCEDURE COLLECTIVE de ce numero (PRCLL_NUM_PC), l'INSTANCE de ce numero de role ou de
    /// repertoire general (INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL), l'AFFAIRE de ce numero (AFFRE_ID_AFFRE). A partir de trois caracteres, le
    /// NOM aussi : celui de la procedure (PRCLL_NOM_AFFAIRE) ou de l'instance (INSTN_NOM_COURANT). Au plus <see cref="ParNature"/> par nature,
    /// les plus recentes d'abord. Le dossier RCS (numero de gestion, SIREN) reste cherche par l'ecran « Dossier RCS » (PROC_VDOSSIER) : la
    /// palette l'y demande deja (Pont/PlanTravailPalette.cs). Un seul caractere : rien, sauf un chiffre (un numero d'affaire).
    /// </summary>
    public static async Task<DossiersTrouves> TrouverAsync(SqlConnection cn, string? texte, CancellationToken ct)
    {
        var t = (texte ?? "").Trim();
        var numero = Regex.Replace(t, @"\s+", "").ToUpperInvariant();
        // Un numero d'affaire (AFFRE_ID_AFFRE) peut n'avoir qu'un chiffre ; tout autre texte se cherche a partir de deux caracteres.
        if (numero.Length == 0 || (t.Length < 2 && !Regex.IsMatch(numero, @"^\d+$"))) return new DossiersTrouves([]);
        var parNom = t.Length >= 3;
        var elements = new List<DossierTrouve>();
        var nom = new SqlParameter("@nom", FormeLigne.Contient(t));

        await using (var r = await LectureV2.LireAsync(cn, $"""
            SELECT TOP (@n) p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, p.PRCLL_DATE_OUVERTURE FROM v2.PROCEDURE_COLLECTIVE AS p
            WHERE p.PRCLL_NUM_PC = @numero {(parNom ? "OR p.PRCLL_NOM_AFFAIRE LIKE @nom" : "")}
            ORDER BY CASE WHEN p.PRCLL_NUM_PC = @numero THEN 0 ELSE 1 END, p.PRCLL_ID_PRCLL DESC
            """, ct, new SqlParameter("@n", ParNature), new SqlParameter("@numero", numero), nom))
            while (await r.ReadAsync(ct))
            {
                var n = FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim();
                elements.Add(new DossierTrouve(NaturesTrouvees.ProcedureCollective, n, FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE").Trim(),
                    FormeLigne.Joindre("Procédure collective", FormeLigne.DateDe(r, "PRCLL_DATE_OUVERTURE") is { } o ? "ouverte le " + FormeLigne.Date(o) : null), n));
            }

        await using (var r = await LectureV2.LireAsync(cn, $"""
            SELECT TOP (@n) i.INSTN_NUM_ROLE, i.INSTN_NUM_REP_GENERAL, i.INSTN_NOM_COURANT, i.INSTN_DATE_ENROLEMENT FROM v2.INSTANCE AS i
            WHERE i.INSTN_NUM_ROLE = @numero OR i.INSTN_NUM_REP_GENERAL = @numero {(parNom ? "OR i.INSTN_NOM_COURANT LIKE @nom" : "")}
            ORDER BY CASE WHEN i.INSTN_NUM_ROLE = @numero OR i.INSTN_NUM_REP_GENERAL = @numero THEN 0 ELSE 1 END, i.INSTN_ID_INSTN DESC
            """, ct, new SqlParameter("@n", ParNature), new SqlParameter("@numero", numero), new SqlParameter("@nom", FormeLigne.Contient(t))))
            while (await r.ReadAsync(ct))
            {
                var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim();
                var rg = FormeLigne.Texte(r, "INSTN_NUM_REP_GENERAL").Trim();
                elements.Add(new DossierTrouve(NaturesTrouvees.Instance, role, FormeLigne.Texte(r, "INSTN_NOM_COURANT").Trim(),
                    FormeLigne.Joindre("Instance", rg.Length > 0 ? "RG " + rg : null,
                        FormeLigne.DateDe(r, "INSTN_DATE_ENROLEMENT") is { } e ? "enrôlée le " + FormeLigne.Date(e) : null),
                    role.Length > 0 ? role : null));
            }

        if (Regex.IsMatch(numero, @"^\d{1,9}$"))
            await using (var r = await LectureV2.LireAsync(cn, $"""
                SELECT a.AFFRE_ID_AFFRE, a.AFFRE_LIBELLE, {TenuePar} AS TenuePar,
                       STUFF((SELECT ', ' + d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE
                              ORDER BY d.DMND_ID_DMND FOR XML PATH(''), TYPE).value('.', 'varchar(max)'), 1, 2, '') AS Demandes,
                       COALESCE((SELECT TOP (1) i.INSTN_NUM_ROLE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_AFFRE = a.AFFRE_ID_AFFRE AND i.INSTN_NUM_ROLE IS NOT NULL
                                 ORDER BY i.INSTN_ID_INSTN DESC),
                                (SELECT TOP (1) d.DMND_NUM_INDICATIF FROM v2.DEMANDE AS d
                                 WHERE d.DMND_ID_AFFRE = a.AFFRE_ID_AFFRE AND NULLIF(LTRIM(d.DMND_NUM_INDICATIF), '') IS NOT NULL ORDER BY d.DMND_ID_DMND DESC)) AS AOuvrir
                FROM v2.AFFAIRE AS a WHERE a.AFFRE_ID_AFFRE = @affaire
                """, ct, new SqlParameter("@affaire", int.Parse(numero, CultureInfo.InvariantCulture))))
                if (await r.ReadAsync(ct))
                {
                    var demandes = FormeLigne.Texte(r, "Demandes");
                    var tenue = FormeLigne.Texte(r, "TenuePar");
                    elements.Add(new DossierTrouve(NaturesTrouvees.Affaire, FormeLigne.Texte(r, "AFFRE_ID_AFFRE"), FormeLigne.Texte(r, "AFFRE_LIBELLE").Trim(),
                        FormeLigne.Joindre("Affaire", demandes.Length > 0 ? "demandes " + demandes : "sans demande",
                                           tenue.Length > 0 ? "verrouillée par " + tenue : null),
                        FormeLigne.Texte(r, "AOuvrir").Trim() is { Length: > 0 } o ? o : null));
                }
        return new DossiersTrouves([.. elements]);
    }

    /// <summary>L'agent qui tient l'affaire <c>a</c>, « NOM Prenom » (soc.Compte par IdV2) ; vide si libre ou compte inconnu.</summary>
    private const string TenuePar = """
        ISNULL((SELECT TOP (1) LTRIM(RTRIM(CONCAT(k.Nom, ' ', k.Prenom))) FROM soc.Compte AS k WHERE k.IdV2 = a.AFFRE_ID_UTLST_EN_COURS ORDER BY k.Id),
               CASE WHEN a.AFFRE_ID_UTLST_EN_COURS IS NULL THEN '' ELSE CONCAT('l''utilisateur n° ', a.AFFRE_ID_UTLST_EN_COURS) END)
        """;

    private static string? Plein(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Une liste lue « A,B » (la virgule : un point-virgule est refuse par LectureV2, qui n'admet qu'une requete seule).</summary>
    private static string[] Liste(string s) => [.. s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}

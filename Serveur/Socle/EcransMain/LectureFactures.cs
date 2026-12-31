using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Factures » (PROC_FACTURE, web/src/ecrans/EcranFactures.tsx) ouvert pour un dossier : la demande de ce dossier que sa facture
/// reprend, le client de sa facture et ses articles, lus dans la base V3 du greffe (rcs.Demande, v2.FACTURE, v2.ARTICLE_UTILISE,
/// fac.ClientNomme, fac.AdresseDeClient, fac.SoldeClient, v2.VENTILATION). LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 12,
/// 27/11/2026, sur la marche du lot 17.
///
/// SOURCE : la règle de l'écran (Pont/EcranFactures.cs, DemandeDe) -- la PREMIÈRE demande portée par le dossier ; dans la base, par le
/// numéro de gestion de son dossier RCS, le numéro indicatif de la demande ou le numéro de son affaire (la page d'une affaire ouverte
/// depuis « Mes affaires » porte ce numéro : comme LectureEncaissements.cs), la plus ancienne (DMND_ID_DMND). Puis la facture comme
/// RIG v2 l'ouvre sur cette demande (PROC_FACTURE.cs:352-398, DoInitObject) :
///   - la demande a une facture (Facture.GetFactureByNumDemande, Facture.cs:468-471, la première -- ici par numéro) : son client
///     (FACTU_ID_CLIEN) et SES articles, ARTUT_NUMERO_FACTURE = la facture, par ARTUT_ID_ARTUT (Facture.cs:988-990) ;
///   - sinon, la demande est tarifée : le client du premier article tarifé de cette demande (PROC_FACTURE.cs:393-397), et TOUS les
///     articles non facturés de l'affaire pour ce client (CreateFactureFromTarification, Facture.cs:154-158 ;
///     GetArticleUtiliseTarifesByIdAffaireClient, ArticleUtilise.cs:194-226 : par ARTUT_NUM_DEMANDE) ;
///   - sinon, une facture vide (CreateEmptyFacture, PROC_FACTURE.cs:400-424) : aucun client, aucun article.
/// Le bloc client de RIG v2 (OPE_FACTURE_CLIENT : abrégé, nom, adresse, ult_lblSolde) -- l'adresse par défaut du client
/// (fac.AdresseDeClient, CLIENT_ADRESSE de RIG v2, ParDefaut), le solde Client.SoldeClient (Client.cs:1181-1195, la formule de
/// LectureEncaissements.cs).
/// La synthèse que RIG v2 ouvre sur une facture émise (PROC_FACTURE.cs:383-386 ; Facture.GetSynthesisTab(false), Facture.cs:1091-1236),
/// pour le client de la facture : le CRÉDIT, ventilations de l'affaire de ce client ou du client d'attente (compte 99999999,
/// Client.ClientAttente ; « Total encaissements » d'OPE_ENCAISS_GLOBAL.RefreshMontantEncaissement), et au DÉBIT avec elle le TTC de ses
/// AUTRES factures sur l'affaire (Affaire.Factures : FACTURE jointe à DEMANDE par l'affaire, Facture.cs:420-431). Les articles tarifés
/// d'autres demandes, que la synthèse ajoute aussi au débit (Facture.cs:1196-1222), n'y sont pas. Lot 11 du plan « copie de dev
/// enrichie », 01/12/2026 : l'écran disait « reste à encaisser 13,39 € » d'une facture réglée (26-022834).
/// fix-ok: mesuré le 01/12/2026 -- cette lecture ne rendait aucune ventilation : banc EcransMainBaseCheck rouge « (0 ; 0) » sur L12DOS05
/// (crédit 10,00 et débit 10,00 attendus) avant l'ajout d'Encaisse et AutresFactures.
/// </summary>
public static class LectureFactures
{
    private const string Requete = """
        SELECT TOP (1) d.NumeroDemande AS DMND_NUM_DEMANDE, c.Id, c.Abrege, c.Nom,
               (SELECT TOP (1) CONCAT_WS(' ', NULLIF(a.LigneAdresse, ''), NULLIF(CONCAT_WS(' ', a.CodePostal, a.Localite), ''))
                FROM fac.AdresseDeClient AS a WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC, a.Id) AS Adresse,
               ROUND(CASE WHEN c.Type = 'C' AND c.EstComptePc = 0 AND s.CLISO_DATE_SOLDE IS NOT NULL
                          THEN s.CLISO_MONTANT
                               + ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = c.Id AND v.VENTI_DATE_VENTILATION >= s.CLISO_DATE_SOLDE AND v.VENTI_DATE_VENTILATION < @maintenant), 0)
                               - ISNULL((SELECT SUM(ff.FACTU_MONTANT_TTC) FROM v2.FACTURE AS ff WHERE ff.FACTU_ID_CLIEN = c.Id AND ff.FACTU_DATE_CREATION >= s.CLISO_DATE_SOLDE AND ff.FACTU_DATE_CREATION < @maintenant), 0)
                          ELSE ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = c.Id AND v.VENTI_DATE_VENTILATION < @maintenant), 0)
                               - ISNULL((SELECT SUM(ff.FACTU_MONTANT_TTC) FROM v2.FACTURE AS ff WHERE ff.FACTU_ID_CLIEN = c.Id AND ff.FACTU_DATE_CREATION < @maintenant), 0) END, 2) AS Solde,
               fa.FACTU_NUMERO_FACTURE, d.IdAffaire AS DMND_ID_AFFRE,
               CASE WHEN c.Id IS NULL THEN 0 ELSE ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v LEFT JOIN fac.ClientNomme AS ca ON ca.Id = v.VENTI_ID_CLIEN
                                                          WHERE v.VENTI_ID_AFFRE = d.IdAffaire AND (v.VENTI_ID_CLIEN = c.Id OR ca.NumeroCompte = @attente)), 0) END AS Encaisse,
               CASE WHEN c.Id IS NULL THEN 0 ELSE ISNULL((SELECT SUM(ISNULL(f2.FACTU_MONTANT_TTC, 0)) FROM v2.FACTURE AS f2
                                                          JOIN rcs.Demande AS d2 ON d2.NumeroDemande = f2.FACTU_NUM_DEMANDE
                                                          WHERE d2.IdAffaire = d.IdAffaire AND f2.FACTU_ID_CLIEN = c.Id
                                                            AND f2.FACTU_NUMERO_FACTURE <> ISNULL(fa.FACTU_NUMERO_FACTURE, '')), 0) END AS AutresFactures
        FROM rcs.DemandeLiee AS d
        LEFT JOIN rcs.Dossier AS ds ON ds.Id = d.IdDossier
        OUTER APPLY (SELECT TOP (1) f.FACTU_NUMERO_FACTURE, f.FACTU_ID_CLIEN FROM v2.FACTURE AS f WHERE f.FACTU_NUM_DEMANDE = d.NumeroDemande
                     ORDER BY f.FACTU_NUMERO_FACTURE) AS fa
        OUTER APPLY (SELECT TOP (1) t.ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE AS t
                     WHERE fa.FACTU_NUMERO_FACTURE IS NULL AND t.ARTUT_ID_AFFRE = d.IdAffaire AND t.ARTUT_NUM_DEMANDE = d.NumeroDemande
                       AND NULLIF(t.ARTUT_NUMERO_FACTURE, '') IS NULL AND t.ARTUT_ID_CLIEN IS NOT NULL
                     ORDER BY t.ARTUT_ID_ARTUT) AS ta
        LEFT JOIN fac.ClientNomme AS c ON c.Id = COALESCE(fa.FACTU_ID_CLIEN, ta.ARTUT_ID_CLIEN)
        OUTER APPLY (SELECT TOP (1) DateSolde AS CLISO_DATE_SOLDE, Montant AS CLISO_MONTANT FROM fac.SoldeClient
                     WHERE IdClient = c.Id AND DateSolde <= @maintenant ORDER BY DateSolde DESC, Id DESC) AS s
        WHERE ds.NumeroGestion = @dossier OR d.NumeroIndicatif = @dossier OR d.IdAffaire = TRY_CONVERT(int, @dossier)
        ORDER BY d.Id
        """;

    // Les articles : ceux de la facture (@facture non vide), sinon les articles tarifés de l'affaire pour le client (@client). Le taux
    // de TVA est un REAL dans RIG v2 : converti en décimal par SQL, jamais par un flottant côté C#.
    private const string RequeteArticles = """
        SELECT a.ARTUT_ID_ARTUT, a.ARTUT_CODE_ARTICLE, a.ARTUT_LIBELLE, a.ARTUT_QUANTITE, ISNULL(a.ARTUT_PRIX_UHT, 0) AS PrixUht,
               CAST(ROUND(a.ARTUT_TAUX_TVA, 2) AS decimal(9, 2)) AS TauxTva, ISNULL(a.ARTUT_MONTANT_BODACC, 0) AS Bodacc,
               ISNULL(a.ARTUT_MONTANT_INPI, 0) AS Inpi, ISNULL(a.ARTUT_MONTANT_AUTRE, 0) AS Autre, a.ARTUT_MONTANT_TTC, a.ARTUT_COMMENTAIRE
        FROM v2.ARTICLE_UTILISE AS a
        WHERE (@facture <> '' AND a.ARTUT_NUMERO_FACTURE = @facture)
           OR (@facture = '' AND a.ARTUT_ID_AFFRE = @affaire AND a.ARTUT_ID_CLIEN = @client AND NULLIF(a.ARTUT_NUMERO_FACTURE, '') IS NULL)
        ORDER BY CASE WHEN @facture = '' THEN a.ARTUT_NUM_DEMANDE END, a.ARTUT_ID_ARTUT
        """;

    /// <summary>La demande du dossier <paramref name="dossier"/>, null s'il n'en porte aucune.</summary>
    public static async Task<DemandeDuDossier?> LireAsync(SqlConnection baseGreffe, string dossier, DateTime maintenant, CancellationToken ct)
    {
        DemandeDuDossier demande;
        int? client, affaire;
        await using (var r = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@dossier", dossier.Trim()),
            new SqlParameter("@maintenant", maintenant), new SqlParameter("@attente", EcritureClients.CompteClientAttente)))
        {
            if (!await r.ReadAsync(ct)) return null;
            client = r.IsDBNull(1) ? null : r.GetInt32(1);
            affaire = r.IsDBNull(r.GetOrdinal("DMND_ID_AFFRE")) ? null : r.GetInt32(r.GetOrdinal("DMND_ID_AFFRE"));
            demande = new DemandeDuDossier(FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim(), FormeLigne.Texte(r, "Abrege").Trim(),
                FormeLigne.Texte(r, "Nom").Trim(), FormeLigne.Texte(r, "Adresse").Trim(), client is null ? null : CriteresConsultation.Decimal(r, "Solde"),
                FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE").Trim(), Encaisse: CriteresConsultation.Decimal(r, "Encaisse") ?? 0m,
                AutresFactures: CriteresConsultation.Decimal(r, "AutresFactures") ?? 0m);
        }
        // Ni facture ni tarification : la facture vide de RIG v2, sans article.
        if (demande.Facture.Length == 0 && (client is null || affaire is null)) return demande with { Articles = [] };

        var articles = new List<ArticleDeFacture>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, RequeteArticles, ct, new SqlParameter("@facture", demande.Facture),
            new SqlParameter("@affaire", (object?)affaire ?? DBNull.Value), new SqlParameter("@client", (object?)client ?? DBNull.Value)))
        {
            while (await r.ReadAsync(ct))
                articles.Add(new ArticleDeFacture(r.GetInt32(0), FormeLigne.Texte(r, "ARTUT_CODE_ARTICLE").Trim(), FormeLigne.Texte(r, "ARTUT_LIBELLE").Trim(),
                    Convert.ToInt32(r.GetValue(3), System.Globalization.CultureInfo.InvariantCulture), r.GetDecimal(4), r.GetDecimal(5),
                    r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9), FormeLigne.Texte(r, "ARTUT_COMMENTAIRE")));
        }
        return demande with { Articles = [.. articles] };
    }
}

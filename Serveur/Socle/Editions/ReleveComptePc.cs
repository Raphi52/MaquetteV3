using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE RELEVE DE COMPTE PC de l'Expresso (maquette Crystal Expresso_RelCptePC.rpt de RIG v2 ; RIG_DEV : 18 editions Expresso_RelCptePC_NET depuis
/// octobre 2026), fabrique par la V3 depuis sa base. Lot 4 du plan-72560f4a (19/12/2026).
///
/// SOURCE : la requete que l'Expresso .NET de RIG v2 range dans l'edition (parametre SQL de l'edition 4438116 de RIG_DEV, 13 155 caracteres :
/// trois blocs WITH -- H, l'en-tete : client, son n° de PC (sa PREVENTION hors du groupe PC), son adresse par defaut, le tiers payeur ;
/// L, les lignes : les ventilations du client (bloc 2) et les articles de ses factures (bloc 3), arretees au jour du releve, du seul payeur
/// pour un releve partiel ; T, « AUCUNE ECRITURE » sans ligne ; triees par date puis par bloc et ordre), et le haut et le pied de page des
/// etats de l'Expresso (GreffeEditions.PiedExpressoAsync). La V3 lit les memes donnees dans sa base : le client et ses adresses dans leurs
/// fiches (fac.ClientNomme, fac.AdresseDeClient, rcs.Adresse), le reste dans les tables reprises (v2.*), les reglages dans soc.Reglage.
/// CE QUE LE DOCUMENT IMPRIME (releve 4438116 du 16/10/2026, compte 23RJ0576 KERIA, releve partiel du payeur TPG, 7 encaissements) : avec
/// la lettre d'envoi (1re page) -- le payeur destinataire, « ., le 16 octobre 2026 » (la ville du greffe), le compte, l'objet, le solde
/// crediteur ou debiteur, le coupon « A payer » ; puis le releve -- client et payeur, les lignes (date, facture, libelle, affectation, HT,
/// TVA, BODAC, INPI, autre, debit, credit : un montant nul n'est pas imprime, comme la maquette qui l'ecrit en blanc), les totaux des
/// colonnes debit et credit, le total des factures, des provisions, le solde ; « page n/N ».
/// Le commentaire de l'encaissement suit le reglage EXPRESSO_RELCPTPC_COMMENTAIRE. Les releves de « Gestion des comptes PC » (maquettes GPC_*,
/// detaille et synthetique) se dessinent dans ReleveGestionComptesPc.cs avec les memes donnees.
/// Banc : tests\EditionsCheck (le PDF de la V3 compare, champ par champ et mot a mot, au document que RIG v2 a produit pour le meme compte).
/// </summary>
// fix-ok: causes mesurees par tests\EditionsCheck le 19/12/2026 -- la phrase du solde du releve sortait « Ce ce compte » (la phrase de la lettre
// reprise sans sa majuscule) ; les intitules de colonnes en 10 pt gras se touchaient (PdfPig lisait « BODACINPI ») : 7,5 pt comme la maquette.
public static class ReleveComptePc
{
    /// <summary>La maquette de RIG v2 que ce releve remplace.</summary>
    public const string Maquette = "Expresso_RelCptePC.rpt";

    /// <summary>Le releve demande : le client (compte PC), le tiers payeur (null : celui de la PC), partiel (les seules ecritures du payeur),
    /// arrete au jour donne, la lettre d'envoi (« 0 » sans, « 1 » au client, « 2 » au payeur, « 3 » au liquidateur, « 4 » a l'administrateur, « 5 » au
    /// commissaire a l'execution du plan) et le titre (« Relevé partiel »…) ; <paramref name="Du"/> : depuis ce jour, apres une ligne de solde a nouveau.</summary>
    public sealed record Demande(int Client, int? Payeur, bool Partiel, DateTime Arrete, string AvecLettre, string Titre,
        DateTime? Du = null, string ReglageCommentaire = "EXPRESSO_RELCPTPC_COMMENTAIRE");

    /// <summary>Une adresse en trois lignes au plus (la compaction L1, L2, L3 de la requete de RIG v2).</summary>
    public sealed record Bloc(string Nom, IReadOnlyList<string> Lignes);

    /// <summary>Une ligne du releve.</summary>
    public sealed record Ligne(string Type, DateTime Date, string Facture, string Libelle, decimal? Ht, decimal? Bodacc, decimal? Inpi, decimal? Autre,
        decimal? Tva, decimal Debit, decimal Credit, decimal Solde, string Affectation, string Reference = "");

    /// <summary>Ce que le releve imprime.</summary>
    public sealed record Releve(string Abrege, string NomClient, string NumPc, bool GroupePc, Bloc Client, Bloc? Payeur, IReadOnlyList<Ligne> Lignes);

    public static async Task<Releve?> LireAsync(SqlConnection cn, Demande d, CancellationToken ct, SqlTransaction? tx = null)
    {
        string abrege, nom, groupe;
        await using (var cmd = new SqlCommand("SELECT ISNULL(Abrege, ''), ISNULL(Nom, ''), ISNULL(Groupe, '') FROM fac.ClientNomme WHERE Id = @c", cn, tx))
        {
            cmd.Parameters.AddWithValue("@c", d.Client);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            (abrege, nom, groupe) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim());
        }
        var groupePc = groupe == "PC";
        string numPc;
        await using (var cmd = new SqlCommand(groupePc
            ? "SELECT TOP 1 NumeroProcedure AS PRCLL_NUM_PC FROM pcol.ProcedureCollective WHERE IdClient = @c"
            : "SELECT TOP 1 NumeroPrevention AS PREVE_NUM_PRV FROM pcol.Prevention WHERE IdClient = @c", cn, tx))
        {
            cmd.Parameters.AddWithValue("@c", d.Client);
            numPc = Convert.ToString(await cmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
        }
        var adresse = await AdresseClientAsync(cn, d.Client, ct, tx);
        Bloc? payeur = null;
        int? idPayeur = d.Payeur;
        if (idPayeur is null)
            await using (var cmd = new SqlCommand(groupePc
                ? "SELECT TOP 1 IdPayeur AS PRCLL_ID_PYEUR FROM pcol.ProcedureCollective WHERE IdClient = @c ORDER BY Id"
                : "SELECT TOP 1 IdPayeur AS PREVE_ID_PYEUR FROM pcol.Prevention WHERE IdClient = @c ORDER BY Id", cn, tx))
            {
                cmd.Parameters.AddWithValue("@c", d.Client);
                idPayeur = await cmd.ExecuteScalarAsync(ct) is int p ? p : null;
            }
        if (idPayeur is { } idp)
            await using (var cmd = new SqlCommand("""
                SELECT ISNULL(Libelle, ''), ISNULL(LigneAdresse, ''), ISNULL(SuiteAdresse, ''), ISNULL(CodePostal, ''),
                       ISNULL(Localite, '')
                FROM fac.PayeurNomme WHERE Id = @p
                """, cn, tx))
            {
                cmd.Parameters.AddWithValue("@p", idp);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct)) payeur = new Bloc(r.GetString(0).Trim(), Compacter(r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), true));
            }
        // La lettre au liquidateur, a l'administrateur ou au commissaire : le mandataire en mission remplace le payeur (bloc MND de la requete de RIG v2).
        var fonctions = d.AvecLettre switch { "3" => "'LIQ', 'LQJ'", "4" => "'ADJ'", "5" => "'CEP'", _ => null };
        if (fonctions is not null && await MandataireAsync(cn, d.Client, fonctions, ct, tx) is { } mandataire) payeur = mandataire;
        return new Releve(abrege, nom, numPc, groupePc, new Bloc(nom, adresse), payeur, await LignesAsync(cn, d, idPayeur, ct, tx));
    }

    /// <summary>Les lignes d'adresse non vides, la derniere « code postal ville » (AC / AP de la requete de RIG v2) ; la ville seulement si
    /// <paramref name="avecVille"/>.</summary>
    private static string[] Compacter(string ligne, string suite, string cp, string ville, bool avecVille)
    {
        var l3 = avecVille ? $"{cp.Trim()} {ville.Trim()}".Trim() : "";
        return [.. new[] { ligne.Trim(), suite.Trim(), l3 }.Where(l => l.Length > 0)];
    }

    /// <summary>L'adresse par defaut du client (CLIENT_ADRESSE, CLIAD_ADRESSE_PAR_DEFAUT = 1, et son adresse de base), comme le bloc ADC de la
    /// requete de RIG v2 : la mention speciale (boite, case, toque) et la pre-adresse, la ligne (n° de voie, complement, type de voie en clair,
    /// nom de voie ; sans adresse de base, la ligne de l'adresse du client), la suite (« BP » d'abord), le code postal et la ville (« CEDEX »).
    /// La ville n'est imprimee que si l'adresse a une ligne, une pre-adresse ou une suite, ou n'a pas de type (AVEC_VILLE).</summary>
    internal static async Task<string[]> AdresseClientAsync(SqlConnection cn, int client, CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP 1 ca.IdAdresse, ISNULL(ca.LigneAdresse, ''), ISNULL(ca.SuiteAdresse, ''), ISNULL(ca.CodePostal, ''), ISNULL(ca.Localite, ''),
                   ISNULL(ca.TypeAdresse, ''), ISNULL(a.TypeSpecial, ''), ISNULL(a.ValeurSpecial, ''), ISNULL(a.PreAdresse, ''),
                   LTRIM(RTRIM(LTRIM(RTRIM(LTRIM(RTRIM(ISNULL(a.NumeroVoie, '') + ' ' + ISNULL(a.ComplementNumero, ''))) + ' ' + ISNULL(tv.Libelle, ''))) + ' ' + ISNULL(a.NomVoie, ''))),
                   ISNULL(a.BoitePostale, ''), ISNULL(a.SuiteAdresse, ''), ISNULL(a.Localite, ''), ISNULL(a.Cedex, ''), ISNULL(a.CodePostal, '')
            FROM fac.AdresseDeClient AS ca
            LEFT JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
            LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
            WHERE ca.IdClient = @c AND ca.ParDefaut = 1 ORDER BY ca.Id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@c", client);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return [];
        string T(int i) => r.GetString(i);
        var base_ = !r.IsDBNull(0);
        var special = Special(T(6), T(7));
        var pre = T(8).Length > 0 ? T(8) + "\r\n" : "";
        var voie = base_ ? T(9) : T(1);
        var ligne = special + pre + voie;
        var suite = ((T(10).Length > 0 ? "BP " + T(10) + " " : "") + (base_ ? T(11) : T(2))).Trim();
        var ville = (base_ ? T(12) : T(4)) + (T(13).Length > 0 ? " CEDEX " + T(13) : "");
        var cp = base_ ? T(14) : T(3);
        var avecVille = !(T(5).Length > 0 && voie.Length == 0 && T(8).Length == 0 && (base_ ? T(11) : T(2)).Length == 0);
        return Compacter(ligne, suite, cp, ville, avecVille);
    }

    /// <summary>Le premier mandataire en mission de la PC du client dans une des <paramref name="fonctions"/>, et son adresse ; null s'il n'y en a pas.</summary>
    private static async Task<Bloc?> MandataireAsync(SqlConnection cn, int client, string fonctions, CancellationToken ct, SqlTransaction? tx)
    {
        await using var cmd = new SqlCommand($"""
            SELECT TOP 1 CASE WHEN ISNULL(m.Civilite, '') <> 'PM' THEN ISNULL(m.Civilite, '') ELSE '' END, ISNULL(m.Denomination, ''), ISNULL(m.ComplementDenomination, ''),
                   ISNULL(a.TypeSpecial, ''), ISNULL(a.ValeurSpecial, ''), ISNULL(a.PreAdresse, ''),
                   LTRIM(RTRIM(LTRIM(RTRIM(LTRIM(RTRIM(ISNULL(a.NumeroVoie, '') + ' ' + ISNULL(a.ComplementNumero, ''))) + ' ' + ISNULL(tv.Libelle, ''))) + ' ' + ISNULL(a.NomVoie, ''))),
                   ISNULL(a.BoitePostale, ''), ISNULL(a.SuiteAdresse, ''), ISNULL(a.CodePostal, ''), ISNULL(a.Localite, ''), ISNULL(a.Cedex, '')
            FROM pcol.MandataireDesigne AS d
            INNER JOIN pcol.MandataireNomme AS m ON m.Id = d.IdMandataireJudiciaire
            INNER JOIN pcol.ProcedureCollective AS p ON p.Id = d.IdProcedure
            LEFT JOIN rcs.Adresse AS a ON a.Id = m.IdAdresse
            LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
            WHERE p.IdClient = @c AND d.EstMissionTerminee = 0 AND d.FonctionOrgane IN ({fonctions}) ORDER BY d.Ordre, d.Id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@c", client);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string T(int i) => r.GetString(i);
        var ligne = Special(T(3), T(4)) + (T(5).Length > 0 ? T(5) + "\r\n" : "") + T(6);
        var ville = T(10) + (T(11).Length > 0 ? " CEDEX " + (T(11) == "." ? "" : T(11)) : "");
        return new Bloc($"{T(0)} {T(1)} {T(2)}".Trim(), Compacter(ligne, ((T(7).Length > 0 ? $"BP {T(7)} " : "") + T(8)).Trim(), T(9), ville, true));
    }

    private static string Special(string type, string valeur) => type.Length == 0 ? ""
        : (type switch { "B" => "Boîte Greffe", "C" => "Case", "T" => "Toque", "O" => "Boîte Ordre", _ => "" }) + (valeur.Length > 0 ? " n° " + valeur : "") + "\r\n";

    /// <summary>Les lignes du releve : le bloc L de la requete de RIG v2, sur les tables de la V3.</summary>
    private static async Task<List<Ligne>> LignesAsync(SqlConnection cn, Demande d, int? payeur, CancellationToken ct, SqlTransaction? tx)
    {
        var commentaire = await GreffeEditions.ReglageAsync(cn, d.ReglageCommentaire, tx, ct) == "1";
        var depuis = d.Du is not null;
        var filtrePayeurV = d.Partiel && payeur is not null ? " AND V.IdPayeur = @p" : "";
        var filtrePayeurF = d.Partiel && payeur is not null ? " AND X.IdPayeur = @p" : "";
        // Le solde a nouveau d'un releve qui commence a une date : il n'est pas filtre par payeur, comme dans RIG v2 (RequeteReleveGpcCp._LignesSolde).
        var solde = depuis ? """
                SELECT 1 AS BLOC, CAST(0 AS bigint) AS ORDRE, 'R' AS TYPELIGNE, @du AS DATELIGNE, CAST('' AS varchar(30)) AS NUM_FACTURE,
                       CAST('SOLDE AU ' + CONVERT(varchar(10), @du, 103) AS varchar(512)) AS LIBELLELIGNE,
                       CAST(NULL AS money) AS FRAISGREFFE, CAST(NULL AS money) AS BODACC, CAST(NULL AS money) AS INPI, CAST(NULL AS money) AS AUTRESDEBOURS,
                       CAST(NULL AS money) AS TVA, CASE WHEN S.SOLDE < 0 THEN -S.SOLDE ELSE 0 END AS DEBIT, CASE WHEN S.SOLDE < 0 THEN 0 ELSE S.SOLDE END AS CREDIT,
                       S.SOLDE AS SOLDELIGNE, ISNULL((SELECT Abrege FROM fac.PayeurNomme WHERE Id = @p), '') AS PAYEUR, '' AS REFERENCE
                FROM (SELECT ROUND(ISNULL((SELECT SUM(Montant) FROM fac.Ventilation WHERE IdClient = @c AND DateVentilation < @du), 0)
                                 - ISNULL((SELECT SUM(MontantTtc) FROM fac.Facture WHERE IdClient = @c AND DateFacture < @du), 0), 2) AS SOLDE) AS S
                UNION ALL

            """ : "";
        await using var cmd = new SqlCommand($"""
            WITH L AS (
            {solde}
                SELECT 2 AS BLOC, V.Id AS ORDRE, 'E' AS TYPELIGNE, V.DateVentilation AS DATELIGNE, CAST('' AS varchar(30)) AS NUM_FACTURE,
                       LEFT(CASE WHEN ISNULL(DATALENGTH(E.NumeroTitre), 0) = 0 THEN P.LIB
                                 WHEN MP.TypeMode = 'CH' THEN P.LIB + ' N° ' + E.NumeroTitre
                                 ELSE LTRIM(RTRIM(P.LIB + ' ' + E.NumeroTitre)) END
                            + CASE WHEN DATALENGTH(E.NomPayeur) > 0 THEN ' de ' + E.NomPayeur ELSE '' END
                            + CASE WHEN @commentaire = 1 AND DATALENGTH(E.Commentaire) > 0 THEN ' - ' + E.Commentaire ELSE '' END, 253) AS LIBELLELIGNE,
                       CAST(NULL AS money) AS FRAISGREFFE, CAST(NULL AS money) AS BODACC, CAST(NULL AS money) AS INPI, CAST(NULL AS money) AS AUTRESDEBOURS,
                       CAST(NULL AS money) AS TVA, CAST(0 AS money) AS DEBIT, ROUND(V.Montant, 2) AS CREDIT, ROUND(V.Montant, 2) AS SOLDELIGNE,
                       CASE WHEN V.IdPayeur IS NULL THEN '' ELSE ISNULL(Y.Abrege, '') END AS PAYEUR, '' AS REFERENCE
                FROM fac.Ventilation AS V
                INNER JOIN fac.Encaissement AS E ON V.IdEncaissement = E.Id
                INNER JOIN fac.ModePaiement AS MP ON E.ModePaiement = MP.Code
                LEFT JOIN fac.PayeurNomme AS Y ON V.IdPayeur = Y.Id
                OUTER APPLY (SELECT COUNT(*) AS NB FROM fac.Ventilation AS V2 WHERE V2.IdEncaissement = E.Id) AS NV
                OUTER APPLY (SELECT CASE WHEN NV.NB > 1 THEN CASE WHEN UPPER(LEFT(ISNULL(MP.LibelleEdition, ''), 1)) IN ('A', 'E', 'I', 'O', 'U', 'Y')
                                    THEN 'Ventilation de l''' ELSE 'Ventilation du ' END ELSE '' END + ISNULL(MP.LibelleEdition, '') AS LIB) AS P
                WHERE V.IdClient = @c AND CAST(V.DateVentilation AS date) <= @au{(depuis ? " AND V.DateVentilation >= @du" : "")}{filtrePayeurV}
                UNION ALL
                SELECT 3, X.RN_TOUT, X.TYPELIGNE, X.DateFacture, X.NumeroFacture,
                       LEFT(CASE WHEN ABS(X.Quantite) > 1 THEN CAST(X.Quantite AS varchar(10)) + ' x ' ELSE '' END
                            + CASE WHEN LEFT(LTRIM(RTRIM(ISNULL(X.CodeArticle, ''))), 1) IN ('8', '9') OR X.TYPELIGNE = 'T' THEN LTRIM(RTRIM(ISNULL(X.Libelle, '')))
                                   ELSE LTRIM(RTRIM(ISNULL(X.CodeArticle, ''))) + ' - ' + LTRIM(RTRIM(ISNULL(X.Libelle, ''))) END
                            + CASE WHEN LTRIM(RTRIM(ISNULL(X.Commentaire, ''))) = '' THEN '' ELSE ' - ' + LTRIM(RTRIM(X.Commentaire)) END
                            + CASE WHEN X.RN_TOUT = 1 AND LTRIM(RTRIM(ISNULL(X.CommentaireFacture, ''))) <> '' THEN ' - ' + LTRIM(RTRIM(X.CommentaireFacture)) ELSE '' END, 512),
                       ROUND(X.PrixUnitaire * X.Quantite, 2), ROUND(X.MontantBodacc, 2), ROUND(X.MontantInpi, 2), ROUND(X.MontantAutre, 2),
                       CASE WHEN X.RN_FACTURE = 1 THEN ROUND(X.MontantTva, 2) ELSE 0 END, CASE WHEN X.RN_FACTURE = 1 THEN ROUND(X.MontantTtc, 2) ELSE 0 END, 0,
                       CASE WHEN X.RN_FACTURE = 1 THEN ROUND(-X.MontantTtc, 2) ELSE 0 END, ISNULL(X.PYEUR_ABREGE, ''), LTRIM(RTRIM(ISNULL(X.ReferenceClient, '')))
                FROM (SELECT F.NumeroFacture, F.DateFacture, F.IdPayeur, F.Commentaire AS CommentaireFacture, F.ReferenceClient, F.MontantTva, F.MontantTtc,
                             A.CodeArticle, A.Libelle, A.Commentaire, A.Quantite, A.PrixUnitaire, A.MontantBodacc, A.MontantInpi,
                             A.MontantAutre, PY.Abrege AS PYEUR_ABREGE,
                             CASE WHEN EXISTS (SELECT 1 FROM fac.Article AS R WHERE R.CodeArticle = A.CodeArticle AND R.TypeArticle = 'TI') THEN 'T' ELSE 'A' END AS TYPELIGNE,
                             ROW_NUMBER() OVER (PARTITION BY F.NumeroFacture ORDER BY A.Id) AS RN_FACTURE,
                             ROW_NUMBER() OVER (ORDER BY F.NumeroFacture, A.Id) AS RN_TOUT
                      FROM fac.Facture AS F INNER JOIN fac.LigneFacture AS A ON F.NumeroFacture = A.NumeroFacture
                      LEFT JOIN fac.PayeurNomme AS PY ON F.IdPayeur = PY.Id WHERE F.IdClient = @c) AS X
                WHERE CAST(X.DateFacture AS date) <= @au{(depuis ? " AND X.DateFacture >= @du" : "")}{filtrePayeurF})
            SELECT TYPELIGNE, DATELIGNE, NUM_FACTURE, ISNULL(LIBELLELIGNE, ''), FRAISGREFFE, BODACC, INPI, AUTRESDEBOURS, TVA, DEBIT, CREDIT, SOLDELIGNE, ISNULL(PAYEUR, ''), ISNULL(REFERENCE, '')
            FROM (SELECT *, ROW_NUMBER() OVER (ORDER BY BLOC, ORDRE) AS ID FROM L) AS T
            ORDER BY DATELIGNE, ID
            """, cn, tx);
        cmd.Parameters.AddWithValue("@c", d.Client);
        cmd.Parameters.AddWithValue("@au", d.Arrete.Date);
        cmd.Parameters.AddWithValue("@commentaire", commentaire ? 1 : 0);
        cmd.Parameters.Add(new SqlParameter("@p", System.Data.SqlDbType.Int) { Value = payeur is { } p ? p : DBNull.Value });
        if (d.Du is { } du) cmd.Parameters.Add(new SqlParameter("@du", System.Data.SqlDbType.DateTime) { Value = du.Date });
        var lignes = new List<Ligne>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        decimal? M(int i) => r.IsDBNull(i) ? null : Convert.ToDecimal(r.GetValue(i), CultureInfo.InvariantCulture);
        while (await r.ReadAsync(ct))
            lignes.Add(new Ligne(r.GetString(0), r.GetDateTime(1), r.IsDBNull(2) ? "" : r.GetString(2).Trim(), r.GetString(3).Trim(), M(4), M(5), M(6), M(7), M(8),
                M(9) ?? 0, M(10) ?? 0, M(11) ?? 0, r.GetString(12).Trim(), r.GetString(13).Trim()));
        return lignes;
    }

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Le releve en PDF (la lettre d'envoi puis le releve), ou null si le client n'existe pas.</summary>
    public static async Task<byte[]?> PdfAsync(SqlConnection cn, Demande d, CancellationToken ct)
        => await LireAsync(cn, d, ct) is { } releve ? Pdf(releve, d, await GreffeEditions.PiedExpressoAsync(cn, ct)) : null;

    public static byte[] Pdf(Releve releve, Demande d, GreffeEditions.PiedExpresso pied)
    {
        using var pdf = new DocumentPdf(d.Titre, $"{Maquette} — compte {releve.Abrege}");
        var normal = DocumentPdf.Police(10);
        var petit = DocumentPdf.Police(7);
        var gras = DocumentPdf.Police(10, gras: true);
        var credits = releve.Lignes.Sum(l => l.Credit);
        var debits = releve.Lignes.Sum(l => l.Debit);
        var solde = credits - debits;
        var etat = solde < 0 ? "débiteur" : "créditeur";
        var phraseSolde = $"ce compte est {etat} de {DocumentPdf.Montant(Math.Abs(solde))} €.";
        var aPayer = solde < 0 ? -solde : 0m;
        var arrete = d.Arrete.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var destinataire = d.AvecLettre == "1" ? releve.Client : releve.Payeur;
        var avecLettre = d.AvecLettre is "1" or "2" && destinataire is not null;
        var pages = avecLettre ? 2 : 1;
        var page = 0;

        void Bloc(double x, double y, Bloc b)
        {
            foreach (var l in new[] { b.Nom }.Concat(b.Lignes))
            {
                foreach (var morceau in l.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
                {
                    pdf.Texte(x, y, morceau, normal);
                    y += 11.5;
                }
            }
        }
        void Entete() => pdf.Texte(0, 30, pied.Nom, DocumentPdf.Police(12, gras: true), DocumentPdf.Largeur, XStringAlignment.Center);
        void Pied()
        {
            page++;
            pdf.Texte(446, 768, "Coupon à joindre à votre réglement", gras);
            pdf.Texte(447, 782, "Objet : Relevé de compte PC", normal);
            pdf.Texte(447, 794, $"Client :  {releve.Abrege}", normal);
            pdf.Texte(447, 805, $"A payer : {DocumentPdf.Montant(aPayer)} €", normal);
            var y = 772.0;
            foreach (var l in pied.Adresse.Where(l => l.Length > 0))
            {
                pdf.Texte(20, y, l, petit, 420, XStringAlignment.Center);
                y += 10.5;
            }
            pdf.Texte(20, 810, $"page {page.ToString(CultureInfo.InvariantCulture)}/{pages.ToString(CultureInfo.InvariantCulture)}", petit, 420, XStringAlignment.Center);
        }

        // La lettre d'envoi.
        if (avecLettre)
        {
            pdf.NouvellePage();
            Entete();
            Bloc(309, 215, destinataire!);
            pdf.Texte(308, 333, $"{pied.Ville}, le {d.Arrete.ToString("dd MMMM yyyy", Fr)}", normal);
            pdf.Texte(77, 384, $"Compte : {releve.Abrege} - {releve.NomClient}", gras);
            pdf.Texte(77, 400, $"Objet : Relevé de compte arrêté au {arrete}", gras);
            pdf.Texte(77, 448, $"Nous vous prions de bien vouloir trouver ci-joint le relevé du compte {releve.Abrege} arrêté au {arrete}.", normal);
            pdf.Texte(77, 473, "A cette date, " + phraseSolde, normal);
            pdf.Texte(77, 544, "Veuillez agréer l'expression de nos sentiments dévoués.", normal);
            pdf.Texte(338, 613, "Le Greffier", normal);
            Pied();
        }

        // Le releve.
        pdf.NouvellePage();
        Entete();
        pdf.Texte(201, 53, $"Relevé du compte {(releve.GroupePc ? "PC" : "PRV")} {releve.Abrege}", gras);
        pdf.Texte(472, 54, d.Arrete.ToString("dddd dd MMMM yyyy", Fr), petit);
        pdf.Texte(261, 69, d.Titre, gras);
        pdf.Texte(29, 91, releve.GroupePc ? "Procédure collective" : "Prévention", normal);
        if (d.Partiel && releve.Payeur is not null)
        {
            pdf.Texte(333, 91, "Seules les écritures de ce tiers payeur sont visibles", normal);
            pdf.Texte(333, 103, ":", normal);
        }
        Bloc(29, 108, releve.Client);
        if (releve.Payeur is not null) Bloc(333, 108, releve.Payeur);
        // Les colonnes : leur intitule, leur bord droit (montants alignes a droite).
        (string Intitule, double X, double Droite)[] montants =
            [("HT", 366, 392), ("TVA", 398, 420), ("BODAC", 424, 455), ("INPI", 459, 482), ("Autre", 485, 514), ("Débit", 519, 548), ("Crédit", 552, 585)];
        var entete = DocumentPdf.Police(7.5, gras: true);
        foreach (var (texte, x) in new[] { ("Date", 28.0), ("Facture", 57.0), ("Libellé", 182.0), ("Affectation", 307.0) }) pdf.Texte(x, 186, texte, entete);
        foreach (var (texte, x, _) in montants) pdf.Texte(x, 186, texte, entete);
        var yl = 202.0;
        foreach (var l in releve.Lignes)
        {
            pdf.Texte(24, yl, l.Date.ToString("dd/MM/yy", CultureInfo.InvariantCulture), petit);
            pdf.Texte(57, yl, l.Facture, petit);
            pdf.Texte(90, yl, l.Libelle, petit);
            pdf.Texte(320, yl, l.Affectation, petit);
            decimal?[] valeurs = [l.Ht, l.Tva, l.Bodacc, l.Inpi, l.Autre, l.Debit, l.Credit];
            for (var i = 0; i < valeurs.Length; i++)
                if (valeurs[i] is { } v && v != 0) pdf.Texte(montants[i].Droite - 60, yl, DocumentPdf.Montant(v), petit, 60, XStringAlignment.Far);
            yl += 12;
        }
        // Les totaux des colonnes debit et credit, puis le bilan.
        yl += 4;
        pdf.Texte(montants[5].Droite - 60, yl, DocumentPdf.Montant(debits), petit, 60, XStringAlignment.Far);
        pdf.Texte(montants[6].Droite - 60, yl, DocumentPdf.Montant(credits), petit, 60, XStringAlignment.Far);
        yl += 20;
        pdf.Texte(390, yl, "Total des factures", normal);
        pdf.Texte(476, yl, ":", normal);
        pdf.Texte(480, yl, DocumentPdf.Montant(debits), normal, 65, XStringAlignment.Far);
        pdf.Texte(548, yl, "TTC", normal);
        yl += 14;
        pdf.Texte(390, yl, "Total des provisions", normal);
        pdf.Texte(476, yl, ":", normal);
        pdf.Texte(480, yl, DocumentPdf.Montant(credits), normal, 65, XStringAlignment.Far);
        pdf.Texte(548, yl, "TTC", normal);
        yl += 16;
        pdf.Texte(390, yl, "Solde", gras);
        pdf.Texte(476, yl, ":", gras);
        pdf.Texte(480, yl, DocumentPdf.Montant(Math.Abs(solde)), gras, 65, XStringAlignment.Far);
        pdf.Texte(548, yl, "€", gras);
        yl += 19;
        pdf.Texte(0, yl, "C" + phraseSolde[1..], DocumentPdf.Police(11, gras: true), DocumentPdf.Largeur, XStringAlignment.Center);
        Pied();
        return pdf.Enregistrer();
    }
}

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'ÉTAT D'UNE AFFAIRE de l'Expresso (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 09/12/2026) : le calcul que partagent l'écran « État d'une
/// affaire » (PROC_ETATAFFAIRE : LecteurEtatAffaire ci-dessous, EcrivainEtatAffaire) et le geste « Éditer l'état de l'affaire » de la gestion
/// commerciale (EcrivainGestionCommerciale, EcrivainEncaissementsExpresso.cs).
///
/// SOURCE (VB6) : frmEtatAffaire.frm (D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) et l'état qu'il lance,
/// CLI_EDIT_CRYSTAL.LancerEdition("EtatAffaire") -> LancerEtatAffaireMulti (Source\VB6\Bin Ult Cliente\CLI_FACTURATION\CLI_EDIT_CRYSTAL.cls
/// :135-170, :213-668). Rien n'est écrit dans la base de RIG v2 (une table ##ETAT_AFFAIRE, supprimée après l'aperçu) :
///   - LA SAISIE (frmEtatAffaire.frm, txtID_Validate :232-317) : « D… » = un numéro de demande (DEMANDE, son affaire ; le client :
///     EXPRIMER.X_EXPRM_ID_CLIEN) ; avec « - » = un numéro de facture, complété par m_AutoCreeNumFactu (CompletionNumeroFacture), qui doit avoir
///     un article utilisé (l'affaire : ARTUT_ID_AFFRE ; le client : FACTU_ID_CLIEN) ; un nombre = un numéro d'affaire (AFFAIRE) ; sinon « Votre
///     saisie ne correspond pas à un format valide. ». Les refus, au mot près : « Cette demande n'existe pas. », « Cette facture n'existe pas. »,
///     « Cette affaire n'existe pas. », puis « Aucun client correspondant à votre saisie n'a été retrouvé. » (:309-316) ; à l'impression, une
///     saisie vide : « Cette affaire est invalide. », un client absent : « Ce client est invalide. » (cmdImprimer_Click :180-205) ;
///   - LES CLIENTS (ClientAffaire :319-374) : ceux des articles utilisés de l'affaire, par abrégé, puis ceux de ses ventilations qui n'y sont
///     pas, par abrégé ; « Tous » est coché d'office quand il y en a plusieurs (:362-366). La V3 : le critère « Nom abrégé du client » vide
///     vaut « Tous » ; rempli, il désigne un client de l'affaire ;
///   - LES LIGNES, client par client (##ETAT_AFFAIRE, CLI_EDIT_CRYSTAL.cls:244-268) : ses FACTURES de l'affaire (« F », « G » si le TTC est
///     négatif : date de création, numéro, références EXPRIMER de la demande suivies d'un blanc, commentaire du premier article de la facture
///     coupé à 245 moins la longueur des références suivi d'un blanc, TTC, :325-395) ; ses VENTILATIONS (« V » : date d'encaissement, titre ou
///     « NO », payeur sur 35, libellé écran du mode, montant ventilé, :398-460) ; ses ARTICLES TARIFÉS NON FACTURÉS regroupés par demande
///     (« T » : date du premier article, numéro de demande, HT des articles à taux et HT non nuls + TVA par taux arrondie à 2 + débours BODACC,
///     INPI et autres, AjouteTVATableau :673-697, :463-590). Sur chaque ligne : le client de la DERNIÈRE facture de l'affaire (sinon le
///     dernier client de la liste : abrégé, nom, compte, type, :287-300), le client de la ligne et son adresse par défaut, les demandes non
///     terminées de l'affaire (VerifFinAffaire :701-727, « N » s'il n'y en a pas, coupé à 182 + « ... » au-delà de 186) et le rôle de
///     son instance ;
///   - L'ÉTAT (:597-630) : plusieurs clients -> « Expresso_Etat_AffaireMulti.rpt », lignes rangées par client ; un seul ->
///     « Expresso_Etat_Affaire.rpt » (avec prénom et civilité) ; titre « Etat de l'affaire n° &lt;affaire&gt; ». La V3 le pose dans la file des
///     éditions (EditionsEtatsV2.PoserAsync), comme les autres états de l'Expresso.
/// ÉCARTS NOMMÉS : rec.ClientAdresse n'a ni pré-adresse, ni boîte postale, ni cedex, ni toque (RenvoieTexteToque) : l'adresse est la ligne,
/// la suite, le code postal et la localité de l'adresse par défaut ; un client sans adresse par défaut a des champs d'adresse vides (RIG v2
/// reprend l'index d'adresse du client précédent, :307-311) ; les clients se comparent par identifiant (RIG v2 cherche « id » dans « id;id; »
/// par InStr, où 12 se trouve dans 112) ; l'ordre des factures (numéro) et des ventilations (identifiant), que RIG v2 ne fixe pas.
/// </summary>
internal static class EtatAffaireExpresso
{
    /// <summary>Le processus de l'édition : la gestion commerciale, seule fenêtre de RIG v2 qui ouvre frmEtatAffaire (FrmGestionGene.frm:4284).</summary>
    internal const string Processus = "GESTCOMM";

    internal const string Vide = "Cette affaire est invalide.", Format = "Votre saisie ne correspond pas à un format valide.",
                          DemandeInconnue = "Cette demande n'existe pas.", FactureInconnue = "Cette facture n'existe pas.",
                          AffaireInconnue = "Cette affaire n'existe pas.", SansClient = "Aucun client correspondant à votre saisie n'a été retrouvé.",
                          ClientInconnu = "Ce client est invalide.";

    internal sealed record Client(int Id, string Abrege);

    /// <summary>Ce que la saisie désigne (txtID_Validate) : l'affaire et le client pré-choisi, ou le refus au mot près.</summary>
    internal sealed record Saisie(int? Affaire, int? Client, string? Refus);

    /// <summary>Un client tel que l'état l'imprime (CLIENT.ChargementSQL et son adresse par défaut).</summary>
    internal sealed record ClientEtat(int Id, string Abrege, string Nom, string Prenom, string Civilite, string Compte, string Type,
        string Ligne, string Suite, string? Localite, string? CodePostal);

    /// <summary>Une ligne de ##ETAT_AFFAIRE.</summary>
    internal sealed record LigneEtat(string Id, DateTime? Date, string Numero, string Reference, string Commentaire, string Type, string Mode,
        decimal Montant, ClientEtat Client);

    /// <summary>L'état calculé d'une affaire pour une liste de clients.</summary>
    internal sealed record EtatCalcule(int Affaire, IReadOnlyList<int> Clients, ClientEtat? ClientFacture, string FinAffaire, string Instance,
        IReadOnlyList<LigneEtat> Lignes)
    {
        public bool Multi => Clients.Count > 1;
        public string NomRpt => Multi ? "Expresso_Etat_AffaireMulti.rpt" : "Expresso_Etat_Affaire.rpt";
        public string Titre => $"Etat de l'affaire n° {Affaire.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>txtID_Validate (:232-317) ; une saisie vide ne désigne rien (Affaire null, sans refus).</summary>
    internal static async Task<Saisie> LireSaisieAsync(SqlConnection cnx, SqlTransaction? tx, string? saisie, DateTime aujourdhui, CancellationToken ct)
    {
        var texte = (saisie ?? "").Trim().ToUpperInvariant();
        if (texte.Length == 0) return new Saisie(null, null, null);
        if (texte.StartsWith('D'))
        {
            int? affaire, idDemande;
            await using (var cmd = new SqlCommand("SELECT TOP (1) DMND_ID_DMND, DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n", cnx, tx))
            {
                cmd.Parameters.AddWithValue("@n", texte);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) return new Saisie(null, null, DemandeInconnue);
                idDemande = CriteresConsultation.EntierDe(r, "DMND_ID_DMND");
                affaire = CriteresConsultation.EntierDe(r, "DMND_ID_AFFRE");
            }
            int? client = null;
            if (idDemande is { } d && await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.EXPRIMER", ct))
            {
                await using var cmd = new SqlCommand("SELECT TOP (1) X_EXPRM_ID_CLIEN FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", cnx, tx);
                cmd.Parameters.AddWithValue("@d", d);
                if (await cmd.ExecuteScalarAsync(ct) is int c) client = c;
            }
            return affaire is null ? new Saisie(null, null, AffaireInconnue) : new Saisie(affaire, client, null);
        }
        if (texte.Contains('-'))
        {
            var numero = CompletionNumeroFacture.Completer(texte, aujourdhui.Year);
            await using var cmd = new SqlCommand("""
                SELECT TOP (1) a.ARTUT_ID_AFFRE, f.FACTU_ID_CLIEN FROM v2.FACTURE AS f
                INNER JOIN v2.ARTICLE_UTILISE AS a ON a.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE WHERE f.FACTU_NUMERO_FACTURE = @n
                """, cnx, tx);
            cmd.Parameters.AddWithValue("@n", numero);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct) || CriteresConsultation.EntierDe(r, "ARTUT_ID_AFFRE") is not { } affaire) return new Saisie(null, null, FactureInconnue);
            return new Saisie(affaire, CriteresConsultation.EntierDe(r, "FACTU_ID_CLIEN"), null);
        }
        if (int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            await using var cmd = new SqlCommand("SELECT COUNT(*) FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = @a", cnx, tx);
            cmd.Parameters.AddWithValue("@a", id);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0
                ? new Saisie(id, null, null) : new Saisie(null, null, AffaireInconnue);
        }
        return new Saisie(null, null, Format);
    }

    /// <summary>ClientAffaire (frmEtatAffaire.frm:319-374) : les clients des articles de l'affaire, par abrégé, puis ceux de ses ventilations.</summary>
    internal static async Task<List<Client>> ClientsAsync(SqlConnection cnx, SqlTransaction? tx, int affaire, CancellationToken ct)
    {
        var clients = new List<Client>();
        foreach (var source in new[]
                 {
                     "SELECT DISTINCT c.Abrege, c.Id FROM rec.Client AS c INNER JOIN v2.ARTICLE_UTILISE AS a ON a.ARTUT_ID_CLIEN = c.Id WHERE a.ARTUT_ID_AFFRE = @a ORDER BY c.Abrege",
                     "SELECT DISTINCT c.Abrege, c.Id FROM rec.Client AS c INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_CLIEN = c.Id WHERE v.VENTI_ID_AFFRE = @a ORDER BY c.Abrege",
                 })
        {
            await using var cmd = new SqlCommand(source, cnx, tx);
            cmd.Parameters.AddWithValue("@a", affaire);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetInt32(1);
                if (clients.All(c => c.Id != id)) clients.Add(new Client(id, FormeLigne.Texte(r, "Abrege")));
            }
        }
        return clients;
    }

    /// <summary>
    /// Les clients que « Editer un état de cette affaire » de la gestion commerciale imprime (MnuEtatAffaire_Click, FrmGestionGene.frm:4261-4298) :
    /// NbCltAffaire (:4300-4320) compte les clients des articles et des ventilations HORS notifications (ENCMT_ORIGINE « NTF ») ; aucun :
    /// rien ; un seul : l'état de ce client ; plusieurs : frmEtatAffaire, « Tous » coché -- tous les clients de ClientAffaire.
    /// </summary>
    internal static async Task<List<int>> ClientsGestionCommercialeAsync(SqlConnection cnx, SqlTransaction? tx, int affaire, CancellationToken ct)
    {
        var origine = await ColonneAsync(cnx, tx, "v2.ENCAISSEMENT", "ENCMT_ORIGINE", ct) ? " AND ISNULL(e.ENCMT_ORIGINE, '') <> 'NTF'" : "";
        var hors = new List<int>();
        await using (var cmd = new SqlCommand($"""
            SELECT a.ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE AS a INNER JOIN rec.Client AS c ON c.Id = a.ARTUT_ID_CLIEN WHERE a.ARTUT_ID_AFFRE = @a
            UNION
            SELECT v.VENTI_ID_CLIEN FROM v2.VENTILATION AS v INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
            INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT WHERE v.VENTI_ID_AFFRE = @a{origine}
            """, cnx, tx))
        {
            cmd.Parameters.AddWithValue("@a", affaire);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) hors.Add(r.GetInt32(0));
        }
        return hors.Count switch { 0 => [], 1 => hors, _ => [.. (await ClientsAsync(cnx, tx, affaire, ct)).Select(c => c.Id)] };
    }

    /// <summary>LancerEtatAffaireMulti (CLI_EDIT_CRYSTAL.cls:213-630) : les lignes de l'état, client par client, dans l'ordre de la liste.</summary>
    internal static async Task<EtatCalcule> CalculerAsync(SqlConnection cnx, SqlTransaction? tx, int affaire, IReadOnlyList<int> clients, CancellationToken ct)
    {
        // VerifFinAffaire (:701-727) : les demandes non terminées de l'affaire, ou « N ».
        var enCours = new List<string>();
        await using (var cmd = new SqlCommand(
            "SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_AFFRE = @a AND DMND_ETAT_DEMANDE NOT IN ('V', 'T', 'R', 'O', 'X') ORDER BY DMND_ID_DMND", cnx, tx))
        {
            cmd.Parameters.AddWithValue("@a", affaire);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) enCours.Add(FormeLigne.Texte(r, "DMND_NUM_DEMANDE"));
        }
        var fin = enCours.Count == 0 ? "N" : string.Join(", ", enCours);
        if (fin.Length > 186) fin = fin[..182] + "...";
        var instance = "";
        if (await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.INSTANCE", ct))
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) INSTN_NUM_ROLE FROM v2.INSTANCE WHERE INSTN_ID_AFFRE = @a", cnx, tx);
            cmd.Parameters.AddWithValue("@a", affaire);
            instance = Convert.ToString(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture)?.Trim() ?? "";
        }
        // Le client de la dernière facture de l'affaire, sinon le dernier de la liste (:287-300).
        int? idFacture = null;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) f.FACTU_ID_CLIEN FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE d.DMND_ID_AFFRE = @a ORDER BY f.FACTU_NUMERO_FACTURE DESC
            """, cnx, tx))
        {
            cmd.Parameters.AddWithValue("@a", affaire);
            if (await cmd.ExecuteScalarAsync(ct) is int c) idFacture = c;
        }
        idFacture ??= clients.Count > 0 ? clients[^1] : null;
        var clientFacture = idFacture is { } cf ? await ClientEtatAsync(cnx, tx, cf, ct) : null;
        var exprimer = await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.EXPRIMER", ct);
        var commentaires = await ColonneAsync(cnx, tx, "v2.ARTICLE_UTILISE", "ARTUT_COMMENTAIRE", ct);

        var lignes = new List<LigneEtat>();
        foreach (var idClient in clients)
        {
            var client = await ClientEtatAsync(cnx, tx, idClient, ct) ?? new ClientEtat(idClient, "", "", "", "", "", "", "", "", null, null);
            await LireFacturesAsync(cnx, tx, affaire, client, exprimer, commentaires, lignes, ct);
            await LireVentilationsAsync(cnx, tx, affaire, client, lignes, ct);
            await LireTarifsAsync(cnx, tx, affaire, client, lignes, ct);
        }
        return new EtatCalcule(affaire, clients, clientFacture, fin, instance, lignes);
    }

    /// <summary>LES FACTURES ET AVOIRS du client sur l'affaire (:325-395).</summary>
    private static async Task LireFacturesAsync(SqlConnection cnx, SqlTransaction? tx, int affaire, ClientEtat client, bool exprimer, bool commentaires,
        List<LigneEtat> lignes, CancellationToken ct)
    {
        var reference = exprimer ? "(SELECT TOP (1) x.X_EXPRM_REFERENCES FROM v2.EXPRIMER AS x WHERE x.X_EXPRM_ID_DMND = d.DMND_ID_DMND)" : "CAST(NULL AS varchar(100))";
        var avecReference = exprimer ? "(SELECT COUNT(*) FROM v2.EXPRIMER AS x WHERE x.X_EXPRM_ID_DMND = d.DMND_ID_DMND)" : "0";
        var commentaire = commentaires
            ? "(SELECT TOP (1) au.ARTUT_COMMENTAIRE FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE)" : "CAST(NULL AS varchar(255))";
        await using var cmd = new SqlCommand($"""
            SELECT f.FACTU_NUMERO_FACTURE, f.FACTU_DATE_CREATION, f.FACTU_MONTANT_TTC, {reference} AS Ref, {avecReference} AS AvecRef, {commentaire} AS Comm,
                   (SELECT COUNT(*) FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE) AS AvecComm
            FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE d.DMND_ID_AFFRE = @a AND f.FACTU_ID_CLIEN = @c ORDER BY f.FACTU_NUMERO_FACTURE
            """, cnx, tx);
        cmd.Parameters.AddRange([new SqlParameter("@a", affaire), new SqlParameter("@c", client.Id)]);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var numero = FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE");
            var avecRef = Convert.ToInt32(r["AvecRef"], CultureInfo.InvariantCulture) > 0;
            var refLue = r["Ref"] is string s ? s : "";
            var comm = r["Comm"] is string c ? c : "";
            var garde = Math.Max(0, 245 - (avecRef ? refLue.Length : 0));
            var ttc = CriteresConsultation.Decimal(r, "FACTU_MONTANT_TTC") ?? 0m;
            lignes.Add(new LigneEtat($"F:{numero}", FormeLigne.DateDe(r, "FACTU_DATE_CREATION")?.Date, numero, avecRef ? refLue + " " : " ",
                Convert.ToInt32(r["AvecComm"], CultureInfo.InvariantCulture) > 0 ? comm[..Math.Min(comm.Length, garde)] + " " : " ",
                ttc < 0m ? "G" : "F", "", ttc, client));
        }
    }

    /// <summary>LES VENTILATIONS du client sur l'affaire (:398-460).</summary>
    private static async Task LireVentilationsAsync(SqlConnection cnx, SqlTransaction? tx, int affaire, ClientEtat client, List<LigneEtat> lignes, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT v.VENTI_ID_VENTI, v.VENTI_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_NUMERO_TITRE, e.ENCMT_DESIGNATION_PAYEUR,
                   (SELECT TOP (1) mp.R_MODEPAIEME_LIBELLE_ECRAN FROM v2.MODE_PAIEMENT AS mp WHERE mp.R_MODEPAIEME_VALEUR = e.ENCMT_MODE_PAIEMENT) AS Mode
            FROM v2.VENTILATION AS v INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
            WHERE v.VENTI_ID_AFFRE = @a AND v.VENTI_ID_CLIEN = @c ORDER BY v.VENTI_ID_VENTI
            """, cnx, tx);
        cmd.Parameters.AddRange([new SqlParameter("@a", affaire), new SqlParameter("@c", client.Id)]);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            // Le titre et le libellé du mode tels quels (« "" & rstRecup!ENCMT_NUMERO_TITRE », :415-421 ; R_MODEPAIEME_LIBELLE_ECRAN, :424-430) :
            // un titre saisi « (2004…) » avec son blanc de tête reste ainsi dans l'état.
            var titre = r["ENCMT_NUMERO_TITRE"] is string t ? t : "";
            var payeur = r["ENCMT_DESIGNATION_PAYEUR"] is string p ? p : "";
            lignes.Add(new LigneEtat($"V:{r.GetInt32(0).ToString(CultureInfo.InvariantCulture)}", FormeLigne.DateDe(r, "ENCMT_DATE_ENCAISSEMENT")?.Date,
                titre.Length > 0 ? titre : "NO", payeur.Length > 35 ? payeur[..35] : payeur, "", "V", r["Mode"] is string m ? m : "",
                CriteresConsultation.Decimal(r, "VENTI_MONTANT") ?? 0m, client));
        }
    }

    /// <summary>LES ARTICLES TARIFÉS NON FACTURÉS du client sur l'affaire, une ligne par demande (:463-590).</summary>
    private static async Task LireTarifsAsync(SqlConnection cnx, SqlTransaction? tx, int affaire, ClientEtat client, List<LigneEtat> lignes, CancellationToken ct)
    {
        var articles = new List<(string Demande, DateTime? Date, double Taux, double Ht, decimal Debours)>();
        await using (var cmd = new SqlCommand("""
            SELECT a.ARTUT_NUM_DEMANDE, a.ARTUT_DATE_CREATION, a.ARTUT_TAUX_TVA, a.ARTUT_PRIX_UHT, a.ARTUT_QUANTITE,
                   ISNULL(a.ARTUT_MONTANT_BODACC, 0) + ISNULL(a.ARTUT_MONTANT_INPI, 0) + ISNULL(a.ARTUT_MONTANT_AUTRE, 0) AS Debours
            FROM v2.ARTICLE_UTILISE AS a
            WHERE a.ARTUT_ID_AFFRE = @a AND a.ARTUT_ID_CLIEN = @c AND a.ARTUT_NUMERO_FACTURE IS NULL ORDER BY a.ARTUT_NUM_DEMANDE, a.ARTUT_ID_ARTUT
            """, cnx, tx))
        {
            cmd.Parameters.AddRange([new SqlParameter("@a", affaire), new SqlParameter("@c", client.Id)]);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            static double D(object o) => o is DBNull ? 0d : Convert.ToDouble(o, CultureInfo.InvariantCulture);
            while (await r.ReadAsync(ct))
                articles.Add((FormeLigne.Texte(r, "ARTUT_NUM_DEMANDE"), FormeLigne.DateDe(r, "ARTUT_DATE_CREATION"), D(r["ARTUT_TAUX_TVA"]),
                    D(r["ARTUT_PRIX_UHT"]) * D(r["ARTUT_QUANTITE"]), CriteresConsultation.Decimal(r, "Debours") ?? 0m));
        }
        foreach (var demande in articles.GroupBy(a => a.Demande))
        {
            // AjouteTVATableau (:673-697) : un HT ou un taux nul n'entre pas ; par taux (6 au plus), TVA = taux / 100 x HT cumulé ; puis la TVA
            // arrondie à 2 par le Round de VB (au plus proche pair) et TTC = HT + TVA + débours, en Double comme RIG v2.
            var parTaux = demande.Where(a => a.Ht != 0d && a.Taux != 0d).GroupBy(a => a.Taux).Take(6).Select(g => (Taux: g.Key, Ht: g.Sum(a => a.Ht))).ToList();
            var ht = parTaux.Sum(t => t.Ht);
            var tva = Math.Round(parTaux.Sum(t => t.Taux / 100d * t.Ht), 2, MidpointRounding.ToEven);
            var ttc = Math.Round((decimal)(ht + tva) + demande.Sum(a => a.Debours), 3, MidpointRounding.ToEven);
            lignes.Add(new LigneEtat($"T:{demande.Key}:{client.Id.ToString(CultureInfo.InvariantCulture)}", demande.First().Date?.Date, demande.Key, "", "", "T", "",
                ttc, client));
        }
    }

    /// <summary>
    /// La requête de l'état (le SELECT final sur ##ETAT_AFFAIRE, :597-614), qui relit EXACTEMENT les lignes retenues : les colonnes de
    /// l'état multi-clients (rangé par client) ou mono-client (avec prénom et civilité, dans l'ordre d'insertion).
    /// </summary>
    internal static string Requete(EtatCalcule etat, IReadOnlyList<LigneEtat> retenues)
    {
        static string Sql(string? s, int max) => s is null ? "NULL" : "'" + (s.Length > max ? s[..max] : s).Replace("'", "''", StringComparison.Ordinal) + "'";
        var cf = etat.ClientFacture;
        var lignes = retenues.Select((l, k) =>
        {
            var c = l.Client;
            var facture = l.Type is "F" or "G";
            return $"SELECT {(k + 1).ToString(CultureInfo.InvariantCulture)} AS ORDRE, {etat.Affaire.ToString(CultureInfo.InvariantCulture)} AS NUM_AFFAIRE, " +
                   $"{(l.Date is { } d ? $"CONVERT(datetime, '{d.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}', 112)" : "CAST(NULL AS datetime)")} AS DATE, " +
                   $"{Sql(l.Numero, 32)} AS NUMERO, {Sql(l.Reference, 100)} AS REFERENCE, {Sql(l.Commentaire, 255)} AS COMMENTAIRE, {Sql(l.Type, 1)} AS TYPE_LIGNE, " +
                   $"{Sql(l.Mode, 35)} AS MODE_PAIEMENT, CAST({l.Montant.ToString("0.000", CultureInfo.InvariantCulture)} AS decimal(13,3)) AS MONTANT, " +
                   $"{Sql(cf?.Abrege ?? "", 10)} AS CLIENT_ABREGEFACTU, {Sql(c.Abrege, 10)} AS CLIENT_ABREGE, {Sql(cf?.Nom ?? "", 330)} AS CLIENT_NOMFACTU, " +
                   $"{Sql(c.Nom, 330)} AS CLIENT_NOM, {(facture ? Sql(c.Prenom, 60) : "NULL")} AS CLIENT_PRENOM, {(facture ? Sql(c.Civilite, 5) : "NULL")} AS CLIENT_CIVIL, " +
                   $"{Sql(cf?.Compte ?? "", 15)} AS CLIENT_COMPTE, {Sql(c.Ligne, 255)} AS LIGNE_ADRESSE_CLIEN, {Sql(c.Suite, 255)} AS SUITE_ADRESSE_CLIEN, " +
                   $"{Sql(c.Localite, 255)} AS LOCALITE_POSTALE_CLIEN, {Sql(c.CodePostal, 20)} AS CODE_POSTAL_CLIEN, {Sql(etat.FinAffaire, 255)} AS FINAFFAIRE, " +
                   $"{Sql(cf?.Type ?? "", 1)} AS CLIENT_TYPEFACTU, {Sql(c.Type, 1)} AS CLIENT_TYPE, {c.Id.ToString(CultureInfo.InvariantCulture)} AS CLIENT_ID, " +
                   $"{Sql(etat.Instance, 11)} AS NUM_INSTANCE";
        });
        var colonnes = etat.Multi
            ? "NUM_AFFAIRE, DATE, NUMERO, REFERENCE, COMMENTAIRE, TYPE_LIGNE, MODE_PAIEMENT, MONTANT, CLIENT_ABREGEFACTU, CLIENT_ABREGE, CLIENT_NOMFACTU, CLIENT_NOM, " +
              "CLIENT_COMPTE, LIGNE_ADRESSE_CLIEN, SUITE_ADRESSE_CLIEN, LOCALITE_POSTALE_CLIEN, CODE_POSTAL_CLIEN, FINAFFAIRE, CLIENT_TYPEFACTU, CLIENT_TYPE, CLIENT_ID, NUM_INSTANCE"
            : "NUM_AFFAIRE, DATE, NUMERO, REFERENCE, COMMENTAIRE, TYPE_LIGNE, MODE_PAIEMENT, MONTANT, CLIENT_ABREGE, CLIENT_NOM, CLIENT_PRENOM, CLIENT_CIVIL, " +
              "CLIENT_COMPTE, LIGNE_ADRESSE_CLIEN, SUITE_ADRESSE_CLIEN, LOCALITE_POSTALE_CLIEN, CODE_POSTAL_CLIEN, FINAFFAIRE, CLIENT_TYPE, NUM_INSTANCE";
        return $"SELECT {colonnes} FROM ({string.Join(" UNION ALL ", lignes)}) AS ETAT_AFFAIRE ORDER BY {(etat.Multi ? "CLIENT_ID, " : "")}ORDRE";
    }

    /// <summary>Pose l'état dans la file des éditions (le « Visualiser » de RIG v2) ; rend la demande d'édition et la ligne du tableau des éditions.</summary>
    internal static Task<(int Id, EditionGeste Edition)> PoserAsync(GesteEnCours geste, EtatCalcule etat, IReadOnlyList<LigneEtat> retenues, CancellationToken ct)
        => EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, etat.Titre, etat.NomRpt, Requete(etat, retenues), retenues.Count,
            retenues.Sum(l => l.Montant)), "", ct);

    /// <summary>Un client et son adresse par défaut (CLIENT.ChargementSQL, l'adresse « Adresse_Par_Defaut ») ; null s'il n'existe pas.</summary>
    private static async Task<ClientEtat?> ClientEtatAsync(SqlConnection cnx, SqlTransaction? tx, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT c.Abrege, c.Nom, c.Prenom, c.Civilite, c.NumeroCompte, c.Type, ca.LigneAdresse, ca.SuiteAdresse, ca.CodePostal, ca.Localite, ca.TypeAdresse,
                   CASE WHEN ca.Id IS NULL THEN 0 ELSE 1 END AS AvecAdresse
            FROM rec.Client AS c
            OUTER APPLY (SELECT TOP (1) a.Id, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite, a.TypeAdresse FROM rec.ClientAdresse AS a
                         WHERE a.IdClient = c.Id AND a.ParDefaut = 1 ORDER BY a.Id) AS ca
            WHERE c.Id = @id
            """, cnx, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => r[c] is string s ? s : "";
        var nom = string.Join(" ", new[] { T("Civilite"), T("Prenom"), T("Nom") }).Trim();
        if (Convert.ToInt32(r["AvecAdresse"], CultureInfo.InvariantCulture) == 0)
            return new ClientEtat(id, T("Abrege"), nom, T("Prenom"), T("Civilite"), T("NumeroCompte"), T("Type"), "", "", "", "");
        var ligne = T("LigneAdresse");
        var suite = T("SuiteAdresse").Trim();
        // La localité et le code postal : sans type d'adresse, ou avec une ligne ou une suite (:351-356) ; sinon NULL.
        var avecLocalite = T("TypeAdresse").Length == 0 || ligne.Length > 0 || suite.Length > 0;
        return new ClientEtat(id, T("Abrege"), nom, T("Prenom"), T("Civilite"), T("NumeroCompte"), T("Type"), ligne, suite,
            avecLocalite ? T("Localite") : null, avecLocalite ? T("CodePostal") : null);
    }

    private static async Task<bool> ColonneAsync(SqlConnection cnx, SqlTransaction? tx, string table, string colonne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COL_LENGTH(@t, @c)", cnx, tx);
        cmd.Parameters.AddRange([new SqlParameter("@t", table), new SqlParameter("@c", colonne)]);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }
}

/// <summary>
/// « État d'une affaire » (PROC_ETATAFFAIRE) : frmEtatAffaire.frm, les lignes de l'état d'une affaire (EtatAffaireExpresso ci-dessus). Mode
/// d'emploi : LecteurEcran.cs ; geste : EcrivainEtatAffaire (EcrivainEncaissementsExpresso.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
/// La liste s'ouvre VIDE (la fenêtre de RIG v2 s'ouvre sur sa saisie, Form_Load :222-225) ; la recherche : le numéro d'affaire, de facture
/// ou de demande, et le client (vide : tous, la case « Tous » de RIG v2). Une saisie qui ne désigne rien ne rend aucune ligne : le geste
/// « Imprimer » en dit la raison, le champ en rouge.
/// GROUPES : « Factures », « Avoirs », « Versements » (les ventilations), « Tarifs non facturés ». ÉTAT : un tarif non facturé -> AFaire ;
/// un versement -> EnCours ; une facture ou un avoir -> Validee. Id : « F:&lt;facture&gt; », « V:&lt;ventilation&gt; », « T:&lt;demande&gt;:&lt;client&gt; ».
/// </summary>
internal sealed class LecteurEtatAffaire : IRechercheEcran
{
    public string Procedure => "PROC_ETATAFFAIRE";

    internal const string CritereNumero = "N° d'affaire, de facture ou de demande", CritereClient = "Nom abrégé du client";
    internal const string GroupeFactures = "Factures", GroupeAvoirs = "Avoirs", GroupeVersements = "Versements", GroupeTarifs = "Tarifs non facturés";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CritereClient];

    /// <summary>La saisie, ses clients et l'état ; ou le refus, avec le critère à mettre en rouge.</summary>
    internal sealed record Lecture(EtatAffaireExpresso.EtatCalcule? Etat, string? Critere, string? Refus);

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var lu = await LireAsync(baseGreffe, null, recherche.Critere(CritereNumero), recherche.Critere(CritereClient), aujourdhui, ct);
        if (lu.Etat is not { } etat) return new LignesLues([], 0);
        var lignes = etat.Lignes.ToList();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            var t = recherche.Texte.Trim();
            lignes = [.. lignes.Where(l => l.Numero.Contains(t, StringComparison.OrdinalIgnoreCase) || l.Reference.Contains(t, StringComparison.OrdinalIgnoreCase)
                                           || l.Commentaire.Contains(t, StringComparison.OrdinalIgnoreCase) || l.Client.Abrege.Contains(t, StringComparison.OrdinalIgnoreCase))];
        }
        return new LignesLues([.. lignes.Take(plafond).Select(Ligne)], lignes.Count);
    }

    internal static async Task<Lecture> LireAsync(SqlConnection cnx, SqlTransaction? tx, string? numero, string? client, DateTime aujourdhui, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(numero)) return new Lecture(null, CritereNumero, EtatAffaireExpresso.Vide);
        var saisie = await EtatAffaireExpresso.LireSaisieAsync(cnx, tx, numero, aujourdhui, ct);
        if (saisie.Refus is not null || saisie.Affaire is not { } affaire) return new Lecture(null, CritereNumero, saisie.Refus ?? EtatAffaireExpresso.AffaireInconnue);
        var clients = await EtatAffaireExpresso.ClientsAsync(cnx, tx, affaire, ct);
        if (clients.Count == 0) return new Lecture(null, CritereNumero, EtatAffaireExpresso.SansClient);
        List<int> retenus;
        if (string.IsNullOrWhiteSpace(client)) retenus = [.. clients.Select(c => c.Id)];
        else if (clients.FirstOrDefault(c => string.Equals(c.Abrege, client.Trim(), StringComparison.OrdinalIgnoreCase)) is { } choisi) retenus = [choisi.Id];
        else return new Lecture(null, CritereClient, EtatAffaireExpresso.ClientInconnu);
        return new Lecture(await EtatAffaireExpresso.CalculerAsync(cnx, tx, affaire, retenus, ct), null, null);
    }

    /// <summary>Le groupe d'une ligne de l'état, par son type.</summary>
    internal static string Groupe(string type) => type switch
    {
        "F" => GroupeFactures, "G" => GroupeAvoirs, "V" => GroupeVersements, _ => GroupeTarifs,
    };

    private static LigneLue Ligne(EtatAffaireExpresso.LigneEtat l)
    {
        var nom = l.Type switch
        {
            "F" => $"Facture {l.Numero}", "G" => $"Avoir {l.Numero}",
            "V" => l.Numero == "NO" ? $"Versement {l.Mode}".Trim() : $"Versement {l.Mode} n° {l.Numero}".Replace("  ", " ", StringComparison.Ordinal),
            _ => $"Demande {l.Numero} tarifée",
        };
        var precisions = FormeLigne.Joindre(l.Date is { } d ? $"le {FormeLigne.Date(d)}" : null, CriteresConsultation.Euros(l.Montant), l.Client.Abrege,
            l.Reference, l.Commentaire);
        var etat = l.Type switch { "T" => "AFaire", "V" => "EnCours", _ => "Validee" };
        var type = l.Type switch { "F" => "Facture", "G" => "Avoir", "V" => "Versement", _ => "Tarif" };
        return new LigneLue(nom, precisions, Groupe(l.Type), etat, [])
        {
            Id = l.Id,
            Valeurs = [FormeLigne.DateFiche(l.Date), l.Numero, type, l.Reference.Trim(), l.Commentaire.Trim(), l.Mode, CriteresConsultation.MontantFiche(l.Montant),
                       l.Client.Abrege],
        };
    }
}

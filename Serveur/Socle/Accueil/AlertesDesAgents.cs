using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;

namespace RigV3.Serveur.Socle.Accueil;

/// <summary>
/// TRA-018 : RECEVOIR, LIRE ET ACQUITTER SES ALERTES SUR L'ACCUEIL (lot 3 du plan-78e3a1ea, 18/12/2026).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) : la table ALERTE_UTILISATEUR du greffe (RigMetier\Divers\AlerteUtilisateur.cs), recopiée
/// telle quelle dans la base V3 (v2.ALERTE_UTILISATEUR) : RIG v2 et la V3 lisent et acquittent les mêmes lignes.
///   - RECEVOIR : l'accueil montre à l'agent SES alertes (ALRTUTIL_ID_UTLST = lui) non acquittées (GetAlertesUtilisateur(…, nonAcquitee: true),
///     :86-90), créées au plus tard maintenant (PROC_ACCUEIL\FORM_ACCUEIL.cs:1725-1733, FDDA 16079), sauf celle d'une actualité terminée
///     (NEWSR_DATE_FIN passée, :1745-1752). Il les relit chaque minute (timerRafraichissementAlertes_Tick, :2146-2149).
///   - LIRE : une alerte non lue s'écrit en gras (:1815-1817) ; l'ouvrir la marque lue et montre son texte (_ExecuteAlerte :1979-1985,
///     _DisplayAlerteUtilisateur :2016-2025) ; « Marquer comme lue / non lue » (tsmiMarquerAlerteCommeLue, :2166-2170, FDDA 14079) pose ou
///     vide ALRTUTIL_DATE_LECTURE (MarqueAlerteUtilisateurLue / NonLue, :93-106).
///   - ACQUITTER : « Marquer comme traitée » (_MarquerAlerteTraitee :2071-2079) pose ALRTUTIL_DATE_ACQUITEMENT (:113-119) : l'alerte quitte la
///     liste (_AddAlerte :1735) et n'y revient plus.
///   - Son niveau : ALRTUTIL_CATEGORIE, Information, Warning ou Erreur (EnumCategorieAlerteUtilisateur, :9-13) ; l'onglet de l'accueil porte
///     une marque tant qu'une alerte n'est pas lue, rouge s'il y a une erreur, orange un avertissement (DisplayIconTabPageAccueil, :1720-1723).
///   - Son texte : les lignes du libellé après la première (:1786-1793), ou la description de l'actualité qui l'a créée (:1774-1785).
/// V3 : seul son destinataire lit, marque ou acquitte une alerte (une autre rend 404 : on ne dit pas qu'elle existe) ; chaque marque est un
/// geste au journal du greffe, dans sa transaction (famille « alerte-agent », TRA-018_alertes-agent.sql). RIG v2 ne demande aucun droit : la
/// V3 non plus (l'accueil est à tous).
/// QUI EN CRÉE : en RIG v2, la saisie d'une actualité de livraison (ETP_SAISIE_NEWS._CreateAlerteUtilisateur) et RelaisAlerte.CreeAlerteUtilisateur ;
/// en V3, <see cref="DeposerAsync"/>, dans la transaction de celui qui l'envoie.
/// </summary>
public static class AlertesDesAgents
{
    /// <summary>La famille du journal des gestes (TRA-018_alertes-agent.sql).</summary>
    public const string Famille = "alerte-agent";

    /// <summary>L'onglet « Alertes utilisateur » de l'accueil de RIG v2 (ePageAlerte.AlerteUtilisateur = 4).</summary>
    public const int OngletAlertesUtilisateur = 4;

    private const string Colonnes = """
        a.ALRTUTIL_ID_ALRTUTIL, ISNULL(a.ALRTUTIL_LIBELLE, ''), a.ALRTUTIL_CATEGORIE, a.ALRTUTIL_DATE_CREATION, a.ALRTUTIL_DATE_LECTURE,
        a.ALRTUTIL_DATE_ACQUITEMENT, n.NEWSR_DESCRIPTION
        """;

    /// <summary>Les alertes de l'agent <paramref name="idCompte"/> (soc.Compte.Id) que l'accueil montre à <paramref name="maintenant"/>.</summary>
    public static async Task<AlertesAgent> LireAsync(SqlConnection cn, int idCompte, DateTime maintenant, CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand($"""
            SELECT {Colonnes}
            FROM v2.ALERTE_UTILISATEUR AS a LEFT JOIN commun.NEWS_RIG AS n ON n.NEWSR_ID_NEWS_RIG = a.ALRTUTIL_ID_NEWS
            WHERE a.ALRTUTIL_ID_UTLST = (SELECT c.IdV2 FROM soc.Compte AS c WHERE c.Id = @compte)
              AND a.ALRTUTIL_DATE_ACQUITEMENT IS NULL AND a.ALRTUTIL_DATE_CREATION <= @maintenant
              AND (n.NEWSR_DATE_FIN IS NULL OR n.NEWSR_DATE_FIN >= @jour)
            ORDER BY a.ALRTUTIL_DATE_CREATION DESC, a.ALRTUTIL_ID_ALRTUTIL DESC;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@compte", SqlDbType.Int) { Value = idCompte });
        cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
        cmd.Parameters.Add(new SqlParameter("@jour", SqlDbType.DateTime) { Value = maintenant.Date });
        var alertes = new List<AlerteAgent>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) alertes.Add(Alerte(r));
        return new AlertesAgent([.. alertes]);
    }

    /// <summary>L'alerte <paramref name="id"/> si elle est adressée à l'agent <paramref name="idCompte"/>, acquittée ou non ; null sinon.</summary>
    public static async Task<AlerteAgent?> LireUneAsync(SqlConnection cn, SqlTransaction? tx, int idCompte, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT {Colonnes}
            FROM v2.ALERTE_UTILISATEUR AS a LEFT JOIN commun.NEWS_RIG AS n ON n.NEWSR_ID_NEWS_RIG = a.ALRTUTIL_ID_NEWS
            WHERE a.ALRTUTIL_ID_ALRTUTIL = @id AND a.ALRTUTIL_ID_UTLST = (SELECT c.IdV2 FROM soc.Compte AS c WHERE c.Id = @compte);
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@compte", SqlDbType.Int) { Value = idCompte });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Alerte(r) : null;
    }

    /// <summary>Marque l'alerte lue ou non lue, au journal ; null si elle n'est pas à cet agent. Déjà dans cet état : rien n'est écrit.</summary>
    public static Task<AlerteAgent?> MarquerAsync(SqlConnection cn, Appelant agent, int id, bool lue, DateTime maintenant, CancellationToken ct)
        => ChangerAsync(cn, agent, id, lue ? "ALRTUTIL_DATE_LECTURE = @maintenant" : "ALRTUTIL_DATE_LECTURE = NULL",
                        a => (a.LueLe is not null) != lue, "a modifie", a => new { lue = a.LueLe is not null }, maintenant, ct);

    /// <summary>« Marquer comme traitée » : l'alerte est acquittée, au journal ; null si elle n'est pas à cet agent. Déjà acquittée : rien
    /// n'est réécrit (le premier acquittement garde sa date).</summary>
    public static Task<AlerteAgent?> AcquitterAsync(SqlConnection cn, Appelant agent, int id, DateTime maintenant, CancellationToken ct)
        => ChangerAsync(cn, agent, id, "ALRTUTIL_DATE_ACQUITEMENT = @maintenant", a => a.AcquitteeLe is null, "a valide",
                        a => new { acquittee = a.AcquitteeLe is not null }, maintenant, ct);

    private static async Task<AlerteAgent?> ChangerAsync(SqlConnection cn, Appelant agent, int id, string affectation, Func<AlerteAgent, bool> aChanger,
                                                         string verbe, Func<AlerteAgent, object> etat, DateTime maintenant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var avant = await LireUneAsync(cn, tx, agent.Id, id, ct);
        if (avant is null) { await tx.RollbackAsync(ct); return null; }
        if (!aChanger(avant)) { await tx.CommitAsync(ct); return avant; }
        await using (var cmd = new SqlCommand($"UPDATE v2.ALERTE_UTILISATEUR SET {affectation} WHERE ALRTUTIL_ID_ALRTUTIL = @id;", cn, tx))
        {
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var apres = (await LireUneAsync(cn, tx, agent.Id, id, ct))!;
        await JournalGestes.EcrireAsync(cn, tx, agent, RoutesAccueil.Ecran, Famille, $"l'alerte « {Tronquer(apres.Libelle)} »",
                                        id.ToString(System.Globalization.CultureInfo.InvariantCulture), verbe, etat(avant), etat(apres), ct);
        await tx.CommitAsync(ct);
        return apres;
    }

    /// <summary>Adresse une alerte à l'agent RIG v2 <paramref name="idUtilisateurV2"/> (RelaisAlerte.CreeAlerteUtilisateur : onglet 4, créée
    /// maintenant), dans la transaction <paramref name="tx"/> de celui qui l'envoie. Rend son identifiant.</summary>
    public static async Task<int> DeposerAsync(SqlConnection cn, SqlTransaction tx, int idUtilisateurV2, string libelle, string categorie,
                                               DateTime creeeLe, int? idActualite, CancellationToken ct)
    {
        if (categorie is not (CategoriesAlerteAgent.Information or CategoriesAlerteAgent.Avertissement or CategoriesAlerteAgent.Erreur))
            throw new ArgumentException($"Catégorie d'alerte inconnue : « {categorie} ».", nameof(categorie));
        await using var cmd = new SqlCommand("""
            INSERT INTO v2.ALERTE_UTILISATEUR (ALRTUTIL_ID_UTLST, ALRTUTIL_NUMERO_ONGLET, ALRTUTIL_LIBELLE, ALRTUTIL_CATEGORIE, ALRTUTIL_DATE_CREATION, ALRTUTIL_ID_NEWS)
            OUTPUT inserted.ALRTUTIL_ID_ALRTUTIL
            VALUES (@agent, @onglet, @libelle, @categorie, @le, @actualite);
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@agent", SqlDbType.Int) { Value = idUtilisateurV2 });
        cmd.Parameters.Add(new SqlParameter("@onglet", SqlDbType.Int) { Value = OngletAlertesUtilisateur });
        // AlerteUtilisateur.TronqueChaines : le libellé est coupé à la taille de sa colonne (1024).
        cmd.Parameters.Add(new SqlParameter("@libelle", SqlDbType.VarChar, 1024) { Value = libelle.Length > 1024 ? libelle[..1024] : libelle });
        cmd.Parameters.Add(new SqlParameter("@categorie", SqlDbType.VarChar, 32) { Value = categorie });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = creeeLe });
        cmd.Parameters.Add(new SqlParameter("@actualite", SqlDbType.Int) { Value = (object?)idActualite ?? DBNull.Value });
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static AlerteAgent Alerte(SqlDataReader r)
    {
        // Le libellé tient sur une ligne ; ses lignes suivantes sont son texte (FORM_ACCUEIL.cs:1786-1793), sauf l'alerte d'une actualité,
        // dont le texte est la description de l'actualité (:1774-1785).
        var lignes = r.GetString(1).Replace("\r", "").Split('\n');
        var texte = r.IsDBNull(6) ? string.Join("\n", lignes.Skip(1)).Trim() : TexteBrut(r.GetString(6));
        var categorie = r.GetString(2).Trim();
        return new AlerteAgent(r.GetInt32(0), lignes[0].Trim(), texte,
            categorie is CategoriesAlerteAgent.Avertissement or CategoriesAlerteAgent.Erreur ? categorie : CategoriesAlerteAgent.Information,
            r.GetDateTime(3), r.IsDBNull(4) ? null : r.GetDateTime(4), r.IsDBNull(5) ? null : r.GetDateTime(5));
    }

    private static string Tronquer(string libelle) => libelle.Length <= 80 ? libelle : libelle[..79] + "…";

    /// <summary>Le texte d'une description en RTF (une actualité de livraison) : RIG v2 le lit par RigRichTextBoxEx.FromRichText. Le reste
    /// est rendu tel quel.</summary>
    public static string TexteBrut(string description)
    {
        if (!description.TrimStart().StartsWith(@"{\rtf", StringComparison.Ordinal)) return description.Replace("\r", "").Trim();
        var t = Regex.Replace(description, @"\{\\\*[^{}]*(\{[^{}]*\}[^{}]*)*\}|\{\\(fonttbl|colortbl|stylesheet|info)[^{}]*(\{[^{}]*\}[^{}]*)*\}", "");
        t = Regex.Replace(t, @"\\'([0-9a-fA-F]{2})", m => Encoding.Latin1.GetString([Convert.ToByte(m.Groups[1].Value, 16)]));
        t = Regex.Replace(t, @"\\(par|line)\b ?", "\n");
        t = Regex.Replace(t, @"\\[a-zA-Z]+-?\d* ?", "");
        return Regex.Replace(t.Replace("{", "").Replace("}", "").Replace("\\\\", "\\"), @"\n{3,}", "\n\n").Trim();
    }
}

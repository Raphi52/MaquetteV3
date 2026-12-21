using System.Buffers.Binary;
using System.Data;
using System.Data.SqlTypes;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Courriels;

/// <summary>Une etape a ecrire dans soc.TraceEnvoi (EmailEnvoiTrace de la V2, memes champs).</summary>
public sealed record LigneTrace(
    Guid Suivi,
    string CodeGreffe,
    string Application,
    string? Mode,
    string Etape,
    string? TypeModele = null,
    int? IdCourriel = null,
    int? IdLigneEdition = null,
    string? IdsLignesEdition = null,
    string? Expediteur = null,
    string? Destinataires = null,
    string? Copie = null,
    string? Reponse = null,
    string? Sujet = null,
    bool? EstHtml = null,
    int? NbPieces = null,
    string? Pieces = null,
    string? Urls = null,
    string? SmtpHote = null,
    int? SmtpPort = null,
    bool? Succes = null,
    string? ErreurType = null,
    string? ErreurMessage = null,
    string? Pile = null,
    string? Origine = null,
    string? Agent = null,
    string? FichierDepot = null);

/// <summary>
/// LA TRACE DES ENVOIS (SOC-006 CA03, CA04), dans la base V3 du greffe : soc.TraceEnvoi.
/// Recopie d'EmailEnvoiTrace de la V2 (D:\RigApplication\Source\Outils\DLL\RigMetier\Mail\EmailEnvoiTrace.cs) :
/// ecriture de chaque etape, lecture pour l'ecran « Courriels envoyés », purge par anciennete.
/// </summary>
public static class TracesCourriels
{
    /// <summary>
    /// Ecrit une etape. Comme la V2 (EmailEnvoiTrace.Write, « best-effort ») : une trace qui ne s'ecrit pas n'arrete pas
    /// l'envoi -- un courriel deja remis ne se reprend pas --, et la cause part au journal du serveur au lieu d'etre perdue.
    /// Rend faux si l'etape n'a pas ete ecrite. Les textes trop longs sont coupes a la taille de la colonne, comme la V2.
    /// </summary>
    public static async Task<bool> EcrireAsync(SqlConnection cn, LigneTrace t, ILogger journal, CancellationToken ct)
    {
        try
        {
            await using var cmd = new SqlCommand("""
                INSERT INTO soc.TraceEnvoi (CodeGreffe, Suivi, Application, Mode, Etape, IdCourriel, IdLigneEdition, IdsLignesEdition,
                    Expediteur, Destinataires, Copie, Reponse, Sujet, EstHtml, NbPieces, Pieces, Urls, SmtpHote, SmtpPort, Succes,
                    ErreurType, ErreurMessage, Pile, Origine, Machine, UtilisateurWindows, TypeModele, FichierDepot)
                VALUES (@greffe, @suivi, @app, @mode, @etape, @idCourriel, @idLigne, @idsLignes,
                    @de, @a, @copie, @reponse, @sujet, @html, @nb, @pieces, @urls, @hote, @port, @succes,
                    @errType, @errMsg, @pile, @origine, @machine, @agent, @modele, @depot);
                """, cn);
            var p = cmd.Parameters;
            p.Add(Texte("@greffe", t.CodeGreffe, 20));
            p.Add(new SqlParameter("@suivi", SqlDbType.UniqueIdentifier) { Value = t.Suivi });
            p.Add(Texte("@app", t.Application, 80));
            p.Add(Texte("@mode", t.Mode, 20));
            p.Add(Texte("@etape", t.Etape, 50));
            p.Add(Entier("@idCourriel", t.IdCourriel));
            p.Add(Entier("@idLigne", t.IdLigneEdition));
            p.Add(Texte("@idsLignes", t.IdsLignesEdition, 1000));
            p.Add(Texte("@de", t.Expediteur, 300));
            p.Add(Texte("@a", t.Destinataires, 2000));
            p.Add(Texte("@copie", t.Copie, 2000));
            p.Add(Texte("@reponse", t.Reponse, 300));
            p.Add(Texte("@sujet", t.Sujet, 300));
            p.Add(new SqlParameter("@html", SqlDbType.Bit) { Value = (object?)t.EstHtml ?? DBNull.Value });
            p.Add(Entier("@nb", t.NbPieces));
            p.Add(Texte("@pieces", t.Pieces, -1));
            p.Add(Texte("@urls", t.Urls, -1));
            p.Add(Texte("@hote", t.SmtpHote, 200));
            p.Add(Entier("@port", t.SmtpPort));
            p.Add(new SqlParameter("@succes", SqlDbType.Bit) { Value = (object?)t.Succes ?? DBNull.Value });
            p.Add(Texte("@errType", t.ErreurType, 200));
            p.Add(Texte("@errMsg", t.ErreurMessage, -1));
            p.Add(Texte("@pile", t.Pile, -1));
            p.Add(Texte("@origine", t.Origine, -1));
            p.Add(Texte("@machine", Environment.MachineName, 100));
            p.Add(Texte("@agent", t.Agent, 100));
            p.Add(Texte("@modele", t.TypeModele, 40));
            p.Add(new SqlParameter("@depot", SqlDbType.NVarChar, 400) { Value = (object?)Couper(t.FichierDepot, 400) ?? DBNull.Value });
            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException)
        {
            journal.LogError(EvenementTraceImpossible, e, "Trace de courriel impossible ({Etape}, suivi {Suivi}, greffe {Greffe}) : {Cause}",
                t.Etape, t.Suivi, t.CodeGreffe, e.Message);
            return false;
        }
    }

    /// <summary>L'evenement de journal d'une trace qui n'a pas pu s'ecrire.</summary>
    public static readonly EventId EvenementTraceImpossible = new(51061, "TraceCourrielImpossible");

    /// <summary>
    /// Les envois du greffe, un par numero de suivi, les plus recents d'abord, <paramref name="max"/> au plus (500 par
    /// defaut, jamais illimite, comme OPE_LISTE_MAILS_LOT1 de la V2). Bornes de date incluses, sur le jour du debut.
    /// <paramref name="demande"/> (lot 20 du plan « RIG v3 complet », 28/11/2026) : le filtre « N° demande » de RIG v2, EGAL au n° de la
    /// demande de la ligne d'edition envoyee (« X.numDem = … », OPE_LISTE_MAILS_LOT1.cs:248-251 ; numDem = DEMANDE.DMND_NUM_DEMANDE par
    /// LIGNE_EDITION.LGEDT_ID_DMND, :213, :220) ; la V3 relie l'envoi a sa ligne par soc.TraceEnvoi.IdLigneEdition. Chaque envoi porte ce
    /// numero (CourrielSuivi.Demande, la colonne « N° demande », :100).
    /// LES COURRIELS DE RIG v2 (lot 8 du plan « copie de dev enrichie », 01/12/2026) : ceux que l'ecran V2 liste (<see cref="EnvoisV2Sql"/>),
    /// lus dans les tables V2 recopiees de la base du greffe, sont dans la meme liste, aux memes criteres. Sans eux, un greffe passe a la
    /// V3 voyait cet ecran vide (copie de dev : 0 courriel, RIG_DEV en liste 201 324) tant que la V3 n'avait rien envoye.
    /// fix-ok: cause mesuree le 01/12/2026 -- copie de dev, serveur 5080, greffe 3801 : « Courriels envoyés » a 0 ligne car cette requete
    /// ne lisait que soc.TraceEnvoi ; la sonde PROC_MAIL_LOT1 du parcours (3 courriels V2 poses) rendait 0 envoi avant ce changement.
    /// </summary>
    public static async Task<CourrielSuivi[]> ListerAsync(SqlConnection cn, DateOnly? du, DateOnly? au, string? destinataire,
                                                          string? modele, string? etat, int? max, CancellationToken ct, string? demande = null)
    {
        var plafond = max is > 0 ? Math.Min(max.Value, RoutesCourriels.MaximumParDefaut) : RoutesCourriels.MaximumParDefaut;
        var v2 = await TablesV2Async(cn, ct);
        var numero = v2.Demande ? "d.DMND_NUM_DEMANDE" : "CAST(NULL AS varchar(11))";
        var jointure = v2.Demande
            ? "LEFT JOIN v2.LIGNE_EDITION AS le ON le.LGEDT_ID_LGEDT = e.IdLigneEdition LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = le.LGEDT_ID_DMND"
            : "";
        await using var cmd = new SqlCommand($"""
            WITH Envois AS (
                SELECT t.Suivi, MIN(t.DateCreation) AS Debut, {EtatSql} AS Etat,
                       MAX(t.TypeModele) AS TypeModele, MAX(t.Expediteur) AS Expediteur, MAX(t.Destinataires) AS Destinataires,
                       MAX(t.Copie) AS Copie, MAX(t.Sujet) AS Sujet, MAX(t.NbPieces) AS NbPieces, MAX(t.IdCourriel) AS IdCourriel,
                       MAX(CASE WHEN t.Succes = 0 THEN t.ErreurMessage END) AS Erreur, MAX(t.UtilisateurWindows) AS Agent,
                       MAX(t.FichierDepot) AS FichierDepot, MAX(t.IdLigneEdition) AS IdLigneEdition
                FROM soc.TraceEnvoi t
                GROUP BY t.Suivi),
            Tous AS (
                SELECT e.Suivi, e.Debut, e.Etat, e.TypeModele, e.Expediteur, e.Destinataires, e.Copie, e.Sujet, e.NbPieces, e.IdCourriel,
                       e.Erreur, e.Agent, e.FichierDepot, {numero} AS Demande, CAST(NULL AS int) AS CourrielV2
                FROM Envois AS e {jointure}
                {(v2.Courriels ? "UNION ALL " + EnvoisV2Sql(v2) : "")})
            SELECT TOP (@max) Suivi, Debut, Etat, TypeModele, Expediteur, Destinataires, Copie, Sujet, NbPieces, IdCourriel,
                   Erreur, Agent, FichierDepot, Demande, CourrielV2
            FROM Tous
            WHERE (@du IS NULL OR Debut >= @du)
              AND (@au IS NULL OR Debut < DATEADD(DAY, 1, @au))
              AND (@dest IS NULL OR Destinataires LIKE '%' + @dest + '%' OR Copie LIKE '%' + @dest + '%')
              AND (@modele IS NULL OR TypeModele LIKE '%' + @modele + '%')
              AND (@etat IS NULL OR Etat = @etat)
              AND (@demande IS NULL OR Demande = @demande)
            ORDER BY Debut DESC;
            """, cn);
        cmd.Parameters.Add(Texte("@demande", Vide(demande), 50));
        cmd.Parameters.Add(new SqlParameter("@max", SqlDbType.Int) { Value = plafond });
        // Une borne hors du type datetime de SQL Server (1753 a 9999) : une date saisie chiffre par chiffre passe par les annees 0002, 0020,
        // 0202 et l'ecran cherche a chaque changement ; fix-ok: cause mesuree au journal du serveur de la copie de dev (01/12/2026) --
        // le serveur rendait 500 (SqlDateTime overflow), l'ecran « Serveur injoignable ». Aucun
        // courriel n'est date d'avant 1753 : un debut plus ancien y est ramene, une fin au 31/12/9999 (DATEADD d'un jour impossible) n'en
        // est pas une ; le resultat ne change pas.
        var premierJour = DateOnly.FromDateTime(SqlDateTime.MinValue.Value);
        cmd.Parameters.Add(new SqlParameter("@du", SqlDbType.DateTime)
            { Value = du is { } d ? (d < premierJour ? premierJour : d).ToDateTime(TimeOnly.MinValue) : DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@au", SqlDbType.DateTime)
            { Value = au is { } a && a < DateOnly.MaxValue ? (a < premierJour ? premierJour : a).ToDateTime(TimeOnly.MinValue) : DBNull.Value });
        cmd.Parameters.Add(Texte("@dest", Vide(destinataire), 2000));
        cmd.Parameters.Add(Texte("@modele", Vide(modele), 40));
        cmd.Parameters.Add(Texte("@etat", Vide(etat), 20));
        var envois = new List<CourrielSuivi>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) envois.Add(EnvoiListe(r));
        return [.. envois];
    }

    /// <summary>Un envoi, le texte du courriel parti et ses etapes dans l'ordre ; null s'il est inconnu.</summary>
    public static async Task<DetailCourriel?> DetailAsync(SqlConnection cn, Guid suivi, CancellationToken ct)
    {
        if (CourrielV2(suivi) is { } courrielV2) return await DetailV2Async(cn, courrielV2, ct);
        CourrielSuivi? envoi = null;
        await using (var cmd = new SqlCommand($"""
            SELECT t.Suivi, MIN(t.DateCreation), {EtatSql},
                   MAX(t.TypeModele), MAX(t.Expediteur), MAX(t.Destinataires), MAX(t.Copie), MAX(t.Sujet), MAX(t.NbPieces),
                   MAX(t.IdCourriel), MAX(CASE WHEN t.Succes = 0 THEN t.ErreurMessage END), MAX(t.UtilisateurWindows), MAX(t.FichierDepot)
            FROM soc.TraceEnvoi t WHERE t.Suivi = @suivi GROUP BY t.Suivi;
            """, cn))
        {
            cmd.Parameters.Add(new SqlParameter("@suivi", SqlDbType.UniqueIdentifier) { Value = suivi });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) envoi = Envoi(r);
        }
        if (envoi is null) return null;

        var etapes = new List<EtapeCourriel>();
        await using (var cmd = new SqlCommand("""
            SELECT DateCreation, Etape, Mode, Succes, SmtpHote, SmtpPort, ErreurType, ErreurMessage, FichierDepot
            FROM soc.TraceEnvoi WHERE Suivi = @suivi ORDER BY DateCreation, Id;
            """, cn))
        {
            cmd.Parameters.Add(new SqlParameter("@suivi", SqlDbType.UniqueIdentifier) { Value = suivi });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                etapes.Add(new EtapeCourriel(r.GetDateTime(0), r.GetString(1), Chaine(r, 2), r.IsDBNull(3) ? null : r.GetBoolean(3),
                    Chaine(r, 4), r.IsDBNull(5) ? null : r.GetInt32(5), Chaine(r, 6), Chaine(r, 7), Chaine(r, 8)));
        }

        string? corps = null;
        bool? html = null;
        if (envoi.IdCourriel is { } id)
        {
            await using var cmd = new SqlCommand("SELECT Corps, CorpsHtml FROM soc.CourrielEnvoye WHERE Id = @id;", cn);
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { corps = r.GetString(0); html = r.GetBoolean(1); }
        }
        return new DetailCourriel(envoi, corps, html, [.. etapes]);
    }

    /// <summary>Les tables V2 recopiees que lit la liste (une base de banc peut ne pas les avoir).</summary>
    /// <param name="Demande">La ligne d'edition et sa demande : le « N° demande ».</param>
    /// <param name="Courriels">Les courriels envoyes de RIG v2 et le lien de la ligne d'edition vers eux.</param>
    /// <param name="Historique">L'historique des envois d'une ligne d'edition (LIGNE_EDITION_EMAIL_HISTO).</param>
    /// <param name="Modele">Le modele de courriel de la ligne d'edition (LGEDT_EMAIL_TYPE).</param>
    private sealed record TablesV2(bool Demande, bool Courriels, bool Historique, bool Modele);

    /// <summary>
    /// Les tables V2 presentes, lues avant de les joindre, comme la V2 teste la presence de son historique (_TableHistoExiste, :189-201) :
    /// sans la ligne d'edition et sa demande, aucun numero, et le filtre « N° demande » ne retient rien.
    /// </summary>
    private static async Task<TablesV2> TablesV2Async(SqlConnection cn, CancellationToken ct)
    {
        await using var test = new SqlCommand("""
            SELECT CASE WHEN COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_ID_DMND') IS NOT NULL AND COL_LENGTH('v2.DEMANDE', 'DMND_NUM_DEMANDE') IS NOT NULL
                        THEN 1 ELSE 0 END,
                   CASE WHEN COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_ID_EMAILENV') IS NOT NULL AND COL_LENGTH('v2.EMAIL_ENVOYE', 'EMAILENV_DATE') IS NOT NULL
                        THEN 1 ELSE 0 END,
                   CASE WHEN COL_LENGTH('v2.LIGNE_EDITION_EMAIL_HISTO', 'LEEH_ID_EMAILENV') IS NOT NULL THEN 1 ELSE 0 END,
                   CASE WHEN COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_EMAIL_TYPE') IS NOT NULL THEN 1 ELSE 0 END;
            """, cn);
        await using var r = await test.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new(r.GetInt32(0) == 1, r.GetInt32(1) == 1, r.GetInt32(2) == 1, r.GetInt32(3) == 1);
    }

    /// <summary>
    /// Les courriels de RIG v2, trouves comme son ecran les trouve (OPE_LISTE_MAILS_LOT1._ConstruireRequete, :208-231) : le courriel envoye
    /// (EMAIL_ENVOYE) d'une ligne d'edition, par l'historique (LIGNE_EDITION_EMAIL_HISTO, un enregistrement par envoi) et, pour les envois
    /// d'avant lui, par le lien direct LIGNE_EDITION.LGEDT_ID_EMAILENV, sans doublon (l'UNION des couples ligne-courriel) ; heure =
    /// EMAILENV_DATE, modele = LGEDT_EMAIL_TYPE, toujours « Envoyé » (:166, la V2 ne garde pas les echecs). UNE ligne par courriel, comme un
    /// envoi de la V3 (la V2 en montrait une par ligne d'edition : 47 543 des 67 378 courriels de RIG_DEV partent pour plusieurs) ; ses
    /// pieces = ses lignes d'edition (30 des 31 courriels de RIG_DEV dont la trace compte les pieces en ont autant) ; son n° de demande =
    /// celui que cherche « N° demande » s'il est sur l'une de ses lignes, le plus petit sinon (2 courriels de RIG_DEV couvrent deux demandes).
    /// Leur trace V2 n'est pas lue : un lot de RIG v2 trace tous ses courriels sous un seul numero (2 036 courriels de RIG_DEV depuis le
    /// 01/07/2026, 31 envois traces un a un). Un courriel sans date (aucun dans RIG_DEV) n'est pas liste : la V2 l'ecartait aussi des qu'une
    /// periode etait cochee. Memes colonnes que la partie V3 de <see cref="ListerAsync"/>, numero de suivi en moins, le courriel en plus ;
    /// lit le parametre @demande.
    /// </summary>
    private static string EnvoisV2Sql(TablesV2 v2)
    {
        var historique = v2.Historique ? "SELECT h.LEEH_ID_LGEDT, h.LEEH_ID_EMAILENV FROM v2.LIGNE_EDITION_EMAIL_HISTO AS h UNION " : "";
        var numero = v2.Demande
            ? "CASE WHEN MAX(CASE WHEN d.DMND_NUM_DEMANDE = @demande THEN 1 ELSE 0 END) = 1 THEN @demande ELSE MIN(d.DMND_NUM_DEMANDE) END"
            : "CAST(NULL AS varchar(11))";
        return $"""
            SELECT CAST(NULL AS uniqueidentifier), MAX(ee.EMAILENV_DATE), '{EtatsCourriel.Envoye}', {(v2.Modele ? "MAX(le.LGEDT_EMAIL_TYPE)" : "CAST(NULL AS varchar(40))")},
                   MAX(ee.EMAILENV_FROM), MAX(ee.EMAILENV_TO), MAX(ee.EMAILENV_COPY_TO), MAX(ee.EMAILENV_SUJET), COUNT(*), CAST(NULL AS int),
                   CAST(NULL AS varchar(max)), CAST(NULL AS varchar(100)), CAST(NULL AS nvarchar(400)), {numero}, p.Courriel
            FROM ({historique}SELECT l.LGEDT_ID_LGEDT, l.LGEDT_ID_EMAILENV FROM v2.LIGNE_EDITION AS l WHERE l.LGEDT_ID_EMAILENV IS NOT NULL)
                 AS p (Ligne, Courriel)
            JOIN v2.LIGNE_EDITION AS le ON le.LGEDT_ID_LGEDT = p.Ligne
            JOIN v2.EMAIL_ENVOYE AS ee ON ee.EMAILENV_ID_EMAILENV = p.Courriel
            {(v2.Demande ? "LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = le.LGEDT_ID_DMND" : "")}
            WHERE ee.EMAILENV_DATE IS NOT NULL
            GROUP BY p.Courriel
            """;
    }

    /// <summary>
    /// Un courriel de RIG v2 en detail : sa ligne et son texte, lu dans EMAIL_ENVOYE comme le double-clic de la V2
    /// (OPE_LISTE_MAILS_LOT1._Dgv_CellDoubleClick, :114-137) ; aucune etape (la V3 ne l'a pas envoye). Null si ce courriel n'est celui
    /// d'aucune ligne d'edition.
    /// </summary>
    private static async Task<DetailCourriel?> DetailV2Async(SqlConnection cn, int courriel, CancellationToken ct)
    {
        var v2 = await TablesV2Async(cn, ct);
        if (!v2.Courriels) return null;
        await using var cmd = new SqlCommand($"""
            SELECT TOP (1) v.*, c.EMAILENV_CORPS, c.EMAILENV_CORPS_HTML
            FROM ({EnvoisV2Sql(v2)}) AS v (Suivi, Debut, Etat, TypeModele, Expediteur, Destinataires, Copie, Sujet, NbPieces, IdCourriel, Erreur,
                                          Agent, FichierDepot, Demande, CourrielV2)
            JOIN v2.EMAIL_ENVOYE AS c ON c.EMAILENV_ID_EMAILENV = v.CourrielV2
            WHERE v.CourrielV2 = @courriel;
            """, cn);
        cmd.Parameters.Add(Texte("@demande", null, 50));
        cmd.Parameters.Add(Entier("@courriel", courriel));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new DetailCourriel(EnvoiListe(r), Chaine(r, 15), r.GetBoolean(16), []);
    }

    /// <summary>
    /// Le numero de suivi d'un courriel de RIG v2. La V2 n'en donne pas : EMAIL_ENVOYE n'a que son identifiant. La V3 en compose un, fixe :
    /// l'identifiant du courriel dans les 4 premiers octets (le premier groupe du numero ecrit, en hexadecimal), les 12 autres nuls, ce
    /// qu'aucun numero tire au sort (Guid.NewGuid de ServiceCourriels, NEWID) ne peut etre : son octet 8 porte la variante 10xxxxxx de la
    /// RFC 4122.
    /// </summary>
    internal static Guid SuiviV2(int courriel)
    {
        Span<byte> octets = stackalloc byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(octets, courriel);
        return new Guid(octets);
    }

    /// <summary>Le courriel de RIG v2 d'un numero de suivi composé par <see cref="SuiviV2"/> ; null pour un envoi de la V3.</summary>
    internal static int? CourrielV2(Guid suivi)
    {
        Span<byte> octets = stackalloc byte[16];
        suivi.TryWriteBytes(octets);
        return octets[4..].ContainsAnyExcept((byte)0) ? null : BinaryPrimitives.ReadInt32LittleEndian(octets);
    }

    /// <summary>Une ligne de la liste : un envoi de la V3 (son numero de suivi) ou un courriel de RIG v2 (numero composé), avec son n° de demande.</summary>
    private static CourrielSuivi EnvoiListe(SqlDataReader r)
        => Envoi(r, r.IsDBNull(0) ? SuiviV2(r.GetInt32(14)) : r.GetGuid(0)) with { Demande = Chaine(r, 13) };

    /// <summary>
    /// Efface les traces plus anciennes que <paramref name="jours"/> jours (EmailEnvoiTrace.Purge, EmailEnvoiTrace.cs:171-188),
    /// par paquets de 10 000 pour ne pas tenir la table longtemps ; la V2 n'en effacait qu'un paquet par lancement de
    /// RIG_Send_Email, le menage de la V3 va jusqu'au bout. Rend le nombre de traces effacees.
    /// </summary>
    public static async Task<int> PurgerAsync(SqlConnection cn, int jours, CancellationToken ct)
    {
        if (jours <= 0) throw new ArgumentOutOfRangeException(nameof(jours), jours, "La duree de conservation est un nombre de jours positif.");
        var total = 0;
        while (true)
        {
            await using var cmd = new SqlCommand(
                "DELETE TOP (10000) FROM soc.TraceEnvoi WHERE DateCreation < DATEADD(DAY, -@jours, GETDATE());", cn) { CommandTimeout = 60 };
            cmd.Parameters.Add(new SqlParameter("@jours", SqlDbType.Int) { Value = jours });
            var effacees = await cmd.ExecuteNonQueryAsync(ct);
            total += effacees;
            if (effacees < 10000) return total;
        }
    }

    /// <summary>L'etat d'un envoi d'apres ses etapes (<see cref="EtatsCourriel"/>), calcule par la base.</summary>
    private const string EtatSql = $"""
        CASE WHEN MAX(CASE WHEN t.Etape IN ('{EtapesCourriel.EnvoiErreur}', '{EtapesCourriel.PreparationErreur}') THEN 1 ELSE 0 END) = 1 THEN '{EtatsCourriel.Echec}'
             WHEN MAX(CASE WHEN t.Etape = '{EtapesCourriel.EnvoiSucces}' THEN 1 ELSE 0 END) = 1
                  THEN CASE WHEN MAX(CASE WHEN t.Etape = '{EtapesCourriel.IgnoreHorsProduction}' THEN 1 ELSE 0 END) = 1
                            THEN '{EtatsCourriel.Ignore}' ELSE '{EtatsCourriel.Envoye}' END
             ELSE '{EtatsCourriel.EnCours}' END
        """;

    private static CourrielSuivi Envoi(SqlDataReader r) => Envoi(r, r.GetGuid(0));

    private static CourrielSuivi Envoi(SqlDataReader r, Guid suivi)
        => new(suivi, r.GetDateTime(1), r.GetString(2), Chaine(r, 3), Chaine(r, 4), Chaine(r, 5), Chaine(r, 6), Chaine(r, 7),
               r.IsDBNull(8) ? null : r.GetInt32(8), r.IsDBNull(9) ? null : r.GetInt32(9), Chaine(r, 10), Chaine(r, 11), Chaine(r, 12));

    private static string? Chaine(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static string? Vide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Couper(string? s, int taille) => s is not null && taille > 0 && s.Length > taille ? s[..taille] : s;

    private static SqlParameter Texte(string nom, string? valeur, int taille)
        => new(nom, SqlDbType.NVarChar, taille) { Value = (object?)Couper(valeur, taille) ?? DBNull.Value };

    private static SqlParameter Entier(string nom, int? valeur) => new(nom, SqlDbType.Int) { Value = (object?)valeur ?? DBNull.Value };
}

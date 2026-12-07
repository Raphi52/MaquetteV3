using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA FILE DES MESSAGES BATCH DE RIG v2 (lot 18 du plan-0b5d53ce, 04/12/2026) : ce qu'un geste pose pour qu'un service de RIG v2 le
/// reprenne. Le geste pose son message dans rec.FileMessageBatch (migration REC-014), DANS SA TRANSACTION (un geste refuse n'en pose
/// aucun) ; le relais (<see cref="RelaisMessagesBatch"/>) le recopie dans COMMUN_RIG.dbo.AMIMESSAGE, ou KBisXML2PDF et les autres
/// services de RIG v2 le lisent. La V3 n'appelle aucun service : elle pose ce que RIG v2 pose.
///
/// SOURCE (ancien RIG) : BatchMessage.SendDemande -> sendDemandeBySGBD (Outils\DLL\RigTools\TOOLS\BatchMessage.cs:201-212) ;
/// RigMessageBatch.CreateRigMessageBatch (Outils\DLL\RigTools\SERVICE\RigMessageBatch.cs:45-53) : code greffe, libelle, programme,
/// parametres ; RigMessage (RigTools\SERVICE\RigMessage.cs:12, :31, :62-67) : priorite idle longue = 1, etat NonTraite, programme
/// appelant, delai 600 s ; RigMessageBatch.cs:13 : type BATCH ; colonnes : RigTools\SQL\COMMON\AMIMESSAGE.cs.
/// LE MESSAGE DU KBIS : DossierRCS.GenererKBisXml (Outils\DLL\RigMetier\_Dossier\DossierRCS.cs:2838-2852) : CodeGreffe, IdDossier,
/// travail=KBIS, FORCE=1 seulement pour une regeneration forcee, sans NumDemande ; KBisXML2PDF.GenererKBisXml
/// (Outils\Exe\Batch\KBisXML2PDF\KBisXML2PDF.cs:474-480) appelle alors MiseAjourKBisXml(demande, FORCE) : c'est l'appel que RIG v2 fait
/// lui-meme apres un ajout ou une suppression de beneficiaire (ETP_LIST_BE -> DossierRCS.MiseAjourKBisXml(), sans demande ni forcage) ;
/// le resultat (KBIS_XML) est le meme, il est seulement recompose par le service et non dans le processus.
///
/// GARANTIE DE LA RECOPIE (au plus une fois) : une ligne est RECLAMEE ('A' -> 'E') avant d'etre envoyee, puis 'T' avec son identifiant
/// de COMMUN_RIG. Une ligne 'E' qui ne passe pas 'T' (coupure, erreur d'envoi) n'est JAMAIS renvoyee seule : elle est a verifier dans
/// COMMUN_RIG.dbo.AMIMESSAGE, puis remise en 'A' a la main. Aucune transaction ne couvre les deux bases.
/// </summary>
public static class MessagesBatchV2
{
    /// <summary>Le programme que RIG v2 lance pour regenerer un Kbis XML (KBisXML2PDF, Outils\Exe\Batch\KBisXML2PDF).</summary>
    public const string ProgrammeKbis = "KBisXML2PDF";

    /// <summary>La priorite d'une regeneration sans urgence (RigMessage.PrioriteIdleLong, RigTools\SERVICE\RigMessage.cs:12).</summary>
    public const int PrioriteIdleLong = 1;

    /// <summary>Le delai d'un message (RigMessage.cs:67) : AMIMS_TIMEOUT, en secondes.</summary>
    public const int DelaiSecondes = 600;

    /// <summary>Le programme appelant du message (RigMessage.cs:64 : le nom de l'application qui le pose).</summary>
    public const string Appelant = "RIG v3";

    /// <summary>Les parametres du message « Regeneration KBIS » de RIG v2, dans son ordre (DossierRCS.cs:2838-2852), « cle=valeur;... ».
    /// Sans NumDemande (un ajout ou une suppression de beneficiaire n'a pas de demande pour RIG v2 : ETP_LIST_BE).</summary>
    public static string ParametresKbis(string codeGreffe, int idDossier, bool forcer = false) =>
        $"CodeGreffe={codeGreffe};IdDossier={idDossier.ToString(CultureInfo.InvariantCulture)};travail=KBIS" + (forcer ? ";FORCE=1" : "");

    /// <summary>Le libelle du message « Regeneration KBIS de &lt;dossier&gt; » (DossierRCS.cs:2838-2852, « Regeneration KBIS de » + IdDossier).</summary>
    public static string LibelleKbis(int idDossier) => "Regeneration KBIS de " + idDossier.ToString(CultureInfo.InvariantCulture);

    // Les colonnes de COMMUN_RIG.dbo.AMIMESSAGE que la V3 pose : celles que RIG v2 pose a la creation (RigMessageBatch, RigMessage) ;
    // les autres (fichiers et groupes d'attente, dates de traitement) restent a leur valeur par defaut, comme pour un message de RIG v2 sans attente.
    private const string InsertCommun = """
        INSERT INTO dbo.AMIMESSAGE (AMIMS_CODEGREFFE, AMIMS_TYPE, AMIMS_ETAT, AMIMS_LIBELLE, AMIMS_PROGRAMME_EXEC, AMIMS_PARAMETRES,
                                    AMIMS_PROGRAMME_APPELANT, AMIMS_DATE_CREATION, AMIMS_DATE_SOUHAITEE, AMIMS_PRIORITE, AMIMS_TIMEOUT)
        VALUES (@greffe, 'BATCH', 'NonTraite', @libelle, @programme, @parametres, @appelant, GETDATE(), GETDATE(), @priorite, @delai);
        SELECT CAST(SCOPE_IDENTITY() AS bigint);
        """;

    /// <summary>
    /// Pose le message « Regeneration KBIS » du dossier <paramref name="idDossier"/> (identifiant V2, BENEF_ID_DSRCS) dans la file, dans la
    /// transaction du geste : il part si le geste s'ecrit, jamais sinon. Rend le refus (rien n'est pose) ou null.
    /// </summary>
    public static async Task<string?> PosterKbisAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        var greffe = await CodeGreffeAsync(geste, ct);
        if (greffe is null) return GreffeInconnu;
        var (_, refus) = await PosterAsync(geste, greffe, ProgrammeKbis, LibelleKbis(idDossier), ParametresKbis(greffe, idDossier), PrioriteIdleLong, ct);
        return refus;
    }

    /// <summary>Le message qu'un geste ne peut pas poser faute de code greffe (commun.Reprise est vide : la base n'est pas reprise).</summary>
    private const string GreffeInconnu =
        "Le code du greffe est introuvable (commun.Reprise) : le message pour le service de RIG v2 ne peut pas être posé. Rien n'est enregistré.";

    /// <summary>Le code greffe de la base du geste, lu dans commun.Reprise (BodaccV2.CodeGreffeAsync) ; null si la base n'est pas reprise.</summary>
    internal static async Task<string?> CodeGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
        return string.IsNullOrWhiteSpace(greffe) ? null : greffe.Trim();
    }

    /// <summary>
    /// Pose un message dans la file, dans la transaction du geste (<paramref name="geste"/>) : il part si le geste s'ecrit, jamais sinon.
    /// Une valeur qui depasse la place d'AMIMESSAGE refuse la pose (un message tronque ne serait pas reconnu par le service de RIG v2).
    /// </summary>
    public static async Task<(long? Id, string? Refus)> PosterAsync(GesteEnCours geste, string codeGreffe, string programme, string libelle,
        string parametres, int priorite, CancellationToken ct)
    {
        if (codeGreffe.Length > 20 || programme.Length > 100 || libelle.Length > 200 || parametres.Length > 1000)
            return (null, $"Le message pour le service de RIG v2 ({programme}) dépasse la taille de sa file : il n'est pas posé. Rien n'est enregistré.");
        var id = await geste.InsererAsync("rec.FileMessageBatch", "Id", new Dictionary<string, object?>
        {
            ["CodeGreffe"] = codeGreffe, ["Programme"] = programme, ["Libelle"] = libelle, ["Parametres"] = parametres, ["Priorite"] = priorite,
        }, ct);
        return (id, null);
    }

    /// <summary>Le bilan d'un passage du relais sur une base V3 : lignes reclamees, transmises, suspendues ('E', a verifier), et leurs erreurs.</summary>
    public sealed record BilanTransfert(int Reclamees, int Transmises, int Suspendues, IReadOnlyList<string> Erreurs);

    /// <summary>
    /// Recopie vers COMMUN_RIG.dbo.AMIMESSAGE jusqu'a <paramref name="auPlus"/> messages en attente de la base V3 <paramref name="connexionV3"/>.
    /// La base commune doit repondre AVANT toute reclamation : sinon rien n'est reclame et rien n'est perdu.
    /// </summary>
    public static async Task<BilanTransfert> TransfererAsync(string connexionV3, string connexionCommune, int auPlus, CancellationToken ct)
    {
        await using var commun = new SqlConnection(connexionCommune);
        await commun.OpenAsync(ct);
        await using var v3 = new SqlConnection(connexionV3);
        await v3.OpenAsync(ct);

        // 1. Reclamer : les plus anciens messages 'A', sans se disputer avec un autre relais (READPAST), et les rendre 'E' avant l'envoi.
        // fix-ok: cause mesuree au banc (EcransGeneresBaseCheck, sortie du 04/12/2026) : « Invalid column name 'Etat' / 'ReclameLe » -- la CTE ne
        // portait pas les colonnes que l'UPDATE pose ; elle les porte maintenant (Etat, ReclameLe).
        var reclames = new List<(long Id, string CodeGreffe, string Programme, string Libelle, string? Parametres, int Priorite)>();
        await using (var cmd = new SqlCommand("""
            WITH c AS (SELECT TOP (@n) Id, Etat, ReclameLe, CodeGreffe, Programme, Libelle, Parametres, Priorite
                       FROM rec.FileMessageBatch WITH (UPDLOCK, READPAST, ROWLOCK) WHERE Etat = 'A' ORDER BY Id)
            UPDATE c SET Etat = 'E', ReclameLe = SYSDATETIME()
            OUTPUT inserted.Id, inserted.CodeGreffe, inserted.Programme, inserted.Libelle, inserted.Parametres, inserted.Priorite;
            """, v3))
        {
            cmd.Parameters.AddWithValue("@n", auPlus);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                reclames.Add((r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt32(5)));
        }

        // 2. Envoyer chaque message reclame, puis le confirmer 'T' avec son identifiant de COMMUN_RIG. Un echec laisse la ligne 'E' :
        // jamais renvoyee seule (voir l'en-tete).
        var transmis = 0;
        var erreurs = new List<string>();
        foreach (var m in reclames)
        {
            try
            {
                long idCommun;
                await using (var cmd = new SqlCommand(InsertCommun, commun))
                {
                    cmd.Parameters.AddWithValue("@greffe", m.CodeGreffe);
                    cmd.Parameters.AddWithValue("@libelle", m.Libelle);
                    cmd.Parameters.AddWithValue("@programme", m.Programme);
                    cmd.Parameters.AddWithValue("@parametres", (object?)m.Parametres ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@appelant", Appelant);
                    cmd.Parameters.AddWithValue("@priorite", m.Priorite);
                    cmd.Parameters.AddWithValue("@delai", DelaiSecondes);
                    idCommun = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
                }
                await using (var cmd = new SqlCommand("UPDATE rec.FileMessageBatch SET Etat = 'T', TransmisLe = SYSDATETIME(), IdCommun = @c, Erreur = NULL WHERE Id = @id", v3))
                {
                    cmd.Parameters.AddWithValue("@c", idCommun);
                    cmd.Parameters.AddWithValue("@id", m.Id);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                transmis++;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                var message = $"message {m.Id} ({m.Programme}) : {e.Message}";
                erreurs.Add(message);
                await using var cmd = new SqlCommand("UPDATE rec.FileMessageBatch SET Erreur = @e WHERE Id = @id", v3);
                cmd.Parameters.AddWithValue("@e", message.Length > 2000 ? message[..2000] : message);
                cmd.Parameters.AddWithValue("@id", m.Id);
                await cmd.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
        return new BilanTransfert(reclames.Count, transmis, reclames.Count - transmis, erreurs);
    }
}

/// <summary>
/// Le relais des messages batch (lot 18 du plan-0b5d53ce) : pour chaque greffe dont la base V3 existe, recopie sa file
/// (<see cref="MessagesBatchV2.TransfererAsync"/>) vers COMMUN_RIG. Modele : RecopieContinue (Serveur\Recopie\ServiceRecopie.cs).
/// DESACTIVE PAR DEFAUT : il ecrit dans la base commune de RIG v2 ; il ne tourne que si « MessagesBatch:Relais » est vrai, et seulement si la
/// chaine de connexion de COMMUN_RIG est reglee (RepriseCommune:CommunV2).
/// </summary>
public sealed class RelaisMessagesBatch(CatalogueGreffes catalogue, IConfiguration configuration, ILogger<RelaisMessagesBatch> log) : BackgroundService
{
    public const string Reglage = "MessagesBatch:Relais";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var communRig = SourcesCommunes.DepuisReglages(configuration).Commun;
        if (string.IsNullOrWhiteSpace(communRig))
        {
            log.LogWarning("Relais des messages batch : pas de chaine de connexion à COMMUN_RIG (RepriseCommune:CommunV2) ; il ne tourne pas.");
            return;
        }
        var intervalle = TimeSpan.FromSeconds(Math.Max(5, configuration.GetValue("MessagesBatch:IntervalleSecondes", 30)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var g in (await catalogue.ListerAsync(stoppingToken)).Where(g => g.BaseV3CreeeLe is not null && !string.IsNullOrWhiteSpace(g.BaseV3)))
                {
                    try
                    {
                        var bilan = await MessagesBatchV2.TransfererAsync(catalogue.ConnexionBase(g.Serveur, g.BaseV3), communRig, 50, stoppingToken);
                        if (bilan.Suspendues > 0)
                            log.LogWarning("Relais des messages batch (greffe {Greffe}) : {Suspendues} message(s) à vérifier dans COMMUN_RIG ({Erreurs}).",
                                g.Code, bilan.Suspendues, string.Join(" ; ", bilan.Erreurs));
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        log.LogError(e, "Relais des messages batch (greffe {Greffe}) : la file ne se transmet pas, nouvel essai dans {Intervalle}.", g.Code, intervalle);
                    }
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Relais des messages batch : le catalogue des greffes ne se lit pas, nouvel essai dans {Intervalle}.", intervalle);
            }
            try { await Task.Delay(intervalle, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}

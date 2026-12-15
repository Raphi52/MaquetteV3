using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA FILE DES MESSAGES BATCH DE RIG v2 (COMMUN_RIG.dbo.AMIMESSAGE), pour les services de RIG v2 qui les reprennent. Plan « RIG v3 100 %
/// fonctionnel », lot 18 du plan-0b5d53ce, 04/12/2026 ; la table est Base\migrations\REC-014_file-messages-batch.sql.
///
/// SOURCE (ancien RIG) :
///   - le message : DossierRCS.GenererKBisXml (Source\Outils\DLL\RigMetier\_Dossier\DossierRCS.cs:2838-2852) envoie « Regeneration KBIS de
///     <id> », programme KBisXML2PDF, parametres CodeGreffe, IdDossier, [NumDemande], travail=KBIS, [FORCE=1], priorite PrioriteIdleLong ;
///   - la fabrication : RIG.TOOLS.BatchMessage.SendDemande (RigTools\TOOLS\BatchMessage.cs:28-43 : le serveur batch et le code reel du
///     greffe), puis RigMessageQueue.BatchMessage.SendDemande / CreateDemande (RigTools\SERVICE\RigMessageQueue\BatchMessage.cs:116-136),
///     sendDemandeBySGBD (:203-213 : RigMessageBatch.CreateRigMessageBatch, RigMessageBatch.cs:45-54 et type BATCH :11-13, AMIMS_PRIORITE,
///     AMIMS_TIMEOUT) ;
///   - les valeurs par defaut : RigMessage._Init (RigTools\SERVICE\RigMessage.cs:55-70) : etat NonTraite, timeout 600, code d'erreur 0 ;
///   - le parametre : AmiSystem.ListeParametre.ToString, « cle=valeur » joints par « ; » dans l'ordre d'ajout (AmiDLL\AmiSystem\ListeParametre.cs:28-37) ;
///   - le service : KBisXML2PDF lit « travail=KBIS » et appelle MiseAjourKBisXml (Outils\Exe\Batch\KBisXML2PDF\KBisXML2PDF.cs:211-212, :474-480).
/// LA LISTE DES BENEFICIAIRES (ETP_LIST_BE.cs:57-63, _MajKbisXml) appelle MiseAjourKBisXml() DIRECTEMENT, sans file ni demande ni forcage : la V3
/// ne peut pas refaire ce calcul (le Kbis XML se compose dans RIG v2) ; elle pose donc le message que RIG v2 pose pour la meme recomposition,
/// sans NumDemande ni FORCE, et KBisXML2PDF fait le meme appel.
///
/// CE QUI S'ECRIT : une ligne de rec.FileMessageBatch, dans la transaction du geste (un geste refuse ou annule ne pose aucun message).
/// L'ACHEMINEMENT (AcheminerAsync, service MessagesBatchContinu) : les lignes « en attente » partent dans COMMUN_RIG.dbo.AMIMESSAGE de l'instance
/// du greffe (catalogue : Serveur), dans l'ordre. Idempotent : chaque envoi porte sa marque (AMIMS_PROGRAMME_APPELANT = « RigV3:<greffe>:<id> ») ;
/// un passage interrompu ne double jamais une ligne. Un refus de la base commune compte un essai ; au troisieme, la ligne est mise de cote et la
/// file continue (REC-005 CA02, meme seuil que la recopie). Une base commune muette (connexion coupee) ne compte rien : la file attend.
/// Reglage « MessagesBatch:Acheminer » (faux par defaut, comme « Recopie:Continue ») : seul le service qui l'active ecrit dans COMMUN_RIG.
/// </summary>
public static class MessagesBatchV2
{
    /// <summary>Le reglage qui met l'acheminement en service (ModuleEcransGeneres) ; faux par defaut.</summary>
    public const string Reglage = "MessagesBatch:Acheminer";

    /// <summary>La base commune de RIG v2 de l'instance du greffe (Base\migrations\REC-001_base-commune.sql, en tete).</summary>
    internal const string BaseCommune = "COMMUN_RIG";

    /// <summary>Le programme du Kbis XML (DossierRCS.GenererKBisXml, DossierRCS.cs:2847).</summary>
    internal const string ProgrammeKbis = "KBisXML2PDF";

    /// <summary>RigMessage.PrioriteIdleLong (RigTools\SERVICE\RigMessage.cs:12) : le Kbis XML passe au creux de la file.</summary>
    internal const int PrioriteIdleLong = 1;

    /// <summary>RigMessage._Init : le delai d'un message, en secondes (RigTools\SERVICE\RigMessage.cs:67).</summary>
    internal const int TimeOutDefaut = 600;

    /// <summary>Les essais refuses par la base commune avant la mise de cote d'une ligne (REC-005 CA02, comme la recopie).</summary>
    internal const int EssaisAvantMiseDeCote = 3;

    private const string EtatAttente = "en attente", EtatEnvoye = "envoye", EtatMiseDeCote = "mise de cote";

    // fix-ok: lot 51 (reprise Opus du lot 18, plan-0b5d53ce, 15/12/2026) -- cause mesuree : seule la forme sans demande ni forcage existait,
    // et la radiation d'office recopiait le message a la main (FormaliteOfficeV2.cs, NumDemande et FORCE=1) ; une seule fabrique, celle de
    // DossierRCS.GenererKBisXml, avec ses deux parametres facultatifs dans le meme ordre.
    /// <summary>
    /// Le Kbis XML d'un dossier recompose par KBisXML2PDF, comme DossierRCS.GenererKBisXml(idDossier, NumDemande, ForcerRegeneration, codeGreffe)
    /// (DossierRCS.cs:2838-2852) : « Regeneration KBIS de <paramref name="idDossier"/> », parametres CodeGreffe, IdDossier, NumDemande s'il est
    /// donne, travail=KBIS, FORCE=1 si <paramref name="forcer"/>, priorite PrioriteIdleLong. Les appelants de RIG v2 et leurs formes :
    ///   - sans demande ni forcage : la liste des beneficiaires (ETP_LIST_BE.cs:57-63, MiseAjourKBisXml() = MiseAjourKBisXml(null, false),
    ///     DossierRCS.cs:2739-2747, ce que KBisXML2PDF fait du meme message, KBisXML2PDF.cs:474-480) ;
    ///   - avec la demande, sans forcage : l'etape ULT 3MAJKBIS d'une formalite qui n'edite pas de Kbis (ULT_3MAJKBIS.cs:15-24) ;
    ///   - avec la demande, force : la radiation d'office (PROC_ROFSURV.cs:553-556) et la relance d'un beneficiaire decede (PROC_RSURV.cs:203).
    /// Rend l'identifiant de la ligne de la file, ou le refus (code du greffe introuvable). Rien n'est ecrit hors de la transaction du geste.
    /// </summary>
    internal static async Task<(int? Id, string? Refus)> EnfilerKbisAsync(GesteEnCours geste, int idDossier, CancellationToken ct,
        string? numeroDemande = null, bool forcer = false)
    {
        var code = await BodaccV2.CodeGreffeAsync(geste, ct);
        if (string.IsNullOrWhiteSpace(code))
            return (null, "Le code du greffe est introuvable dans la base du greffe : le Kbis XML ne peut pas être demandé à RIG v2. Rien n'est enregistré.");
        var dossier = idDossier.ToString(CultureInfo.InvariantCulture);
        var parametres = new List<(string Cle, string Valeur)> { ("CodeGreffe", code), ("IdDossier", dossier) };
        if (!string.IsNullOrEmpty(numeroDemande)) parametres.Add(("NumDemande", numeroDemande));
        parametres.Add(("travail", "KBIS"));
        if (forcer) parametres.Add(("FORCE", "1"));
        return await EnfilerAsync(geste, code, $"Regeneration KBIS de {dossier}", ProgrammeKbis, [.. parametres], ct);
    }

    /// <summary>Le code de l'etape ULT qui regenere le Kbis d'une formalite validee (ULT_3MAJKBIS.cs ; le moteur instancie « ULTRIG.ULT_ » + le
    /// code de l'ULT, CPP\Moteur\infoult.cpp:278-279).</summary>
    internal const string UltMajKbis = "3MAJKBIS";

    // fix-ok: lot 51 (reprise Opus du lot 18, plan-0b5d53ce, 15/12/2026) -- cause mesuree : le Kbis XML d'une formalite validee etait « a qualifier »
    // (EcrivainImmatriculation, lot 18 : 3MAJKBIS sans appelant dans la source). Son appelant est le moteur : il appelle PostValidation sur les ULT
    // de la saisie de la demande, par leur code (infoult.cpp:278-279) ; la V3 lit cette saisie (v2.ETAPE / OPERATION / ULT de la demande).
    /// <summary>
    /// LE KBIS XML APRES LA VALIDATION D'UNE FORMALITE, comme ULT_3MAJKBIS.PostValidation (Bin Ult Dot Net\ULT_RCS_ADMIN_NET\ULT\ULT3\
    /// ULT_3MAJKBIS.cs:15-24) : si la saisie du moteur de la demande <paramref name="idDemande"/> porte l'ULT « 3MAJKBIS » et que la demande n'a
    /// pas d'edition Kbis (Demande.GetLigneKBis, Demande.cs:1618-1622 : une ligne d'edition KBISXML_1_PDF, ou d'un modele « K.._n_IMP »,
    /// LigneEdition.cs:549-553 -- KBISXML_2_PDF n'en est pas une), le message « Regeneration KBIS de &lt;dossier&gt; » avec le numero de la demande, sans
    /// forcage (GenererKBisXml(idDossier, numeroDemande, false, codeClient)). A appeler APRES l'ecriture des lignes d'edition de la demande.
    /// Rend l'identifiant du message pose (null : pas d'ULT 3MAJKBIS, ou un Kbis edite), ou le refus de la file.
    /// </summary>
    internal static async Task<(int? Id, string? Refus)> KbisApresValidationAsync(GesteEnCours geste, int idDemande, string numeroDemande, int idDossier,
        CancellationToken ct)
    {
        await using (var t = await geste.LireAsync("""
            SELECT CONVERT(bit, CASE WHEN OBJECT_ID(N'v2.ETAPE') IS NULL OR OBJECT_ID(N'v2.OPERATION') IS NULL OR OBJECT_ID(N'v2.ULT') IS NULL
                                       OR OBJECT_ID(N'v2.LIGNE_EDITION') IS NULL THEN 0 ELSE 1 END)
            """, ct))
            if (!await t.ReadAsync(ct) || !t.GetBoolean(0)) return (null, null);
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM v2.ETAPE AS e JOIN v2.OPERATION AS o ON o.OPRTN_ID_ETP = e.ETP_ID_ETP JOIN v2.ULT AS u ON u.ULT_ID_OPRTN = o.OPRTN_ID_OPRTN
            WHERE e.ETP_IDDMD = @d AND LTRIM(RTRIM(u.ULT_CODE)) = @ult
            """, ct, new SqlParameter("@d", idDemande), new SqlParameter("@ult", UltMajKbis)))
            if (!await r.ReadAsync(ct)) return (null, null);
        var lignes = new List<string>();
        await using (var r = await geste.LireAsync("SELECT ISNULL(LGEDT_CODE_MODELE_DOC, '') FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d", ct,
                         new SqlParameter("@d", idDemande)))
            while (await r.ReadAsync(ct)) lignes.Add(r.GetString(0));
        if (lignes.Any(code => code == "KBISXML_1_PDF" || System.Text.RegularExpressions.Regex.IsMatch(code, "K.._[0-9]*_IMP"))) return (null, null);
        return await EnfilerKbisAsync(geste, idDossier, ct, numeroDemande);
    }

    /// <summary>
    /// Pose un message batch dans la file de la base du greffe, dans la transaction du geste : <paramref name="parametres"/> en « cle=valeur »
    /// joints par « ; » (AmiSystem.ListeParametre). Rend l'identifiant de la ligne, ou le refus si le message depasse les colonnes de la file.
    /// </summary>
    internal static async Task<(int? Id, string? Refus)> EnfilerAsync(GesteEnCours geste, string code, string libelle, string programme,
        (string Cle, string Valeur)[] parametres, CancellationToken ct, int priorite = PrioriteIdleLong, bool entreGuillemets = false)
    {
        var texte = string.Join(";", parametres.Select(p => $"{p.Cle}={p.Valeur}"));
        // Le moteur REDA recoit ses parametres entre guillemets ("\"" + lstParam.ToString() + "\"", REDAGenererDoc.cs:226-233).
        if (entreGuillemets) texte = "\"" + texte + "\"";
        if (libelle.Length > 200 || texte.Length > 1000 || programme.Length > 100)
            return (null, "Le message pour RIG v2 dépasse la taille de la file des messages batch : rien n'est enregistré.");
        var id = await geste.InsererAsync("rec.FileMessageBatch", "Id", new Dictionary<string, object?>
        {
            ["CodeGreffe"] = code, ["Libelle"] = libelle, ["Programme"] = programme, ["Parametres"] = texte,
            ["Priorite"] = priorite, ["TimeOut"] = TimeOutDefaut, ["Auteur"] = geste.Agent.CompteWindows, ["Le"] = geste.Maintenant,
        }, ct);
        return (id, null);
    }

    /// <summary>Le programme du moteur de redaction (RigSystem.getExe(« REDA_GenererDoc »), REDAGenererDoc.cs:224) : le service batch de RIG v2
    /// le cherche lui-meme sous son dossier exe (AmiSystem.getExe, AmiSystem.cs:836-856), comme KBisXML2PDF que RIG v2 pose sans chemin.</summary>
    internal const string ProgrammeReda = "REDA_GenererDoc";

    /// <summary>RigMessage.PrioriteAffichage (RigTools\SERVICE\RigMessage.cs:16) : la priorite des messages REDA, attendus par l'agent.</summary>
    internal const int PrioriteAffichage = 20000;

    /// <summary>
    /// Un message « REDA » pour REDA_GenererDoc (REDAGenererDoc.CreateDocument, RegenererDocument, GenererEdition : Outils\DLL\RigReda\Internal\
    /// REDAGenererDoc.cs:210-318) : libelle « REDA », parametres entre guillemets, priorite d'affichage. Lot 50 du plan-0b5d53ce.
    /// </summary>
    internal static async Task<(int? Id, string? Refus)> EnfilerRedaAsync(GesteEnCours geste, (string Cle, string Valeur)[] parametres, CancellationToken ct)
    {
        var code = await BodaccV2.CodeGreffeAsync(geste, ct);
        if (string.IsNullOrWhiteSpace(code))
            return (null, "Le code du greffe est introuvable dans la base du greffe : le moteur de rédaction de RIG v2 ne peut pas être appelé. Rien n'est enregistré.");
        return await EnfilerAsync(geste, code, "REDA", ProgrammeReda, [("Fonction", parametres[0].Valeur), ("CodeGreffe", code), .. parametres[1..]], ct,
                                  PrioriteAffichage, entreGuillemets: true);
    }

    /// <summary>Un message de la file, tel qu'il part vers COMMUN_RIG.</summary>
    private sealed record Message(int Id, string CodeGreffe, string Libelle, string Programme, string Parametres, int Priorite, int TimeOut,
                                  string Auteur, DateTime Le, int Essais);

    /// <summary>Ce qu'un passage d'acheminement a fait : les messages ecrits dans COMMUN_RIG, ceux mis de cote, et l'erreur qui l'a arrete.</summary>
    public sealed record BilanAcheminement(int Envoyes, int MisesDeCote, string? Erreur);

    /// <summary>
    /// L'acheminement d'un greffe : les messages « en attente » de sa base V3 (<paramref name="connexionV3"/>) partent dans
    /// COMMUN_RIG.dbo.AMIMESSAGE de son instance (<paramref name="connexionCommun"/>), dans l'ordre de la file, au plus <paramref name="auPlus"/>.
    /// Une base sans la file (migration REC-014 non jouee) n'a rien a faire. Ne leve pas pour une base muette : l'erreur rend dans le bilan.
    /// </summary>
    public static async Task<BilanAcheminement> AcheminerAsync(string connexionV3, string connexionCommun, int auPlus, CancellationToken ct)
    {
        var envoyes = 0;
        var misesDeCote = 0;
        try
        {
            await using var v3 = new SqlConnection(connexionV3);
            await v3.OpenAsync(ct);
            if (await ScalaireAsync(v3, "SELECT OBJECT_ID(N'rec.FileMessageBatch')", ct) is null) return new(0, 0, null);
            var attente = new List<Message>();
            await using (var cmd = new SqlCommand("""
                SELECT TOP (@n) Id, CodeGreffe, Libelle, Programme, Parametres, Priorite, TimeOut, Auteur, Le, Essais
                FROM rec.FileMessageBatch WHERE Etat = 'en attente' ORDER BY Id
                """, v3))
            {
                cmd.Parameters.AddWithValue("@n", auPlus);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    attente.Add(new Message(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5),
                                            r.GetInt32(6), r.GetString(7), r.GetDateTime(8), r.GetInt32(9)));
            }
            if (attente.Count == 0) return new(0, 0, null);

            await using var commun = new SqlConnection(connexionCommun);
            await commun.OpenAsync(ct);
            foreach (var m in attente)
            {
                try
                {
                    var idCommun = await PoserDansCommunAsync(commun, m, ct);
                    await ExecuterAsync(v3, "UPDATE rec.FileMessageBatch SET Etat = @s, EnvoyeLe = SYSDATETIME(), IdCommun = @c, Erreur = NULL WHERE Id = @i",
                                        ("@s", EtatEnvoye), ("@c", idCommun), ("@i", m.Id));
                    envoyes++;
                }
                catch (SqlException e) when (commun.State == ConnectionState.Open)
                {
                    // La base commune a REFUSE ce message (et non pas : elle est muette) : son essai compte. Au seuil il est mis de cote, et la
                    // file continue ; avant, il reste en tete et rien ne le depasse (l'ordre de la file tient).
                    var essais = m.Essais + 1;
                    var mise = essais >= EssaisAvantMiseDeCote;
                    await ExecuterAsync(v3, "UPDATE rec.FileMessageBatch SET Essais = @e, Erreur = @x, Etat = @s WHERE Id = @i",
                                        ("@e", essais), ("@x", e.Message), ("@s", mise ? EtatMiseDeCote : EtatAttente), ("@i", m.Id));
                    if (!mise) return new(envoyes, misesDeCote, e.Message);
                    misesDeCote++;
                }
            }
            return new(envoyes, misesDeCote, null);
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException)
        {
            return new(envoyes, misesDeCote, e.Message);
        }
    }

    /// <summary>
    /// Ecrit le message dans COMMUN_RIG.dbo.AMIMESSAGE, comme RigMessageBatch.CreateRigMessageBatch (etat NonTraite, type BATCH, serveur source) ;
    /// si la marque du message y est deja (un passage interrompu apres l'ecriture), rend l'identifiant deja pose, sans rien ajouter.
    /// </summary>
    private static async Task<long> PoserDansCommunAsync(SqlConnection commun, Message m, CancellationToken ct)
    {
        var marque = $"RigV3:{m.CodeGreffe}:{m.Id.ToString(CultureInfo.InvariantCulture)}";
        await using (var lu = new SqlCommand("SELECT TOP (1) AMIMS_ID_AMIMS FROM dbo.AMIMESSAGE WHERE AMIMS_PROGRAMME_APPELANT = @m", commun))
        {
            lu.Parameters.AddWithValue("@m", marque);
            if (await lu.ExecuteScalarAsync(ct) is { } deja) return Convert.ToInt64(deja, CultureInfo.InvariantCulture);
        }
        await using var ins = new SqlCommand("""
            INSERT INTO dbo.AMIMESSAGE (AMIMS_CODEGREFFE, AMIMS_TYPE, AMIMS_ETAT, AMIMS_LIBELLE, AMIMS_PROGRAMME_EXEC, AMIMS_PARAMETRES,
                AMIMS_PROGRAMME_APPELANT, AMIMS_DATE_CREATION, AMIMS_DATE_SOUHAITEE, AMIMS_SERVEUR_SOURCE, AMIMS_PRIORITE, AMIMS_TIMEOUT,
                AMIMS_UTILISATEUR, AMIMS_CODE_DERNIERE_ERREUR, AMIMS_GROUPE_ATTENDRE, AMIMS_GROUPE_BLOQUER)
            OUTPUT inserted.AMIMS_ID_AMIMS
            VALUES (@greffe, 'BATCH', 'NonTraite', @libelle, @programme, @parametres, @marque, @le, @le, 'RIG v3', @priorite, @timeout,
                @auteur, 0, '', '')
            """, commun);
        ins.Parameters.AddWithValue("@greffe", m.CodeGreffe);
        ins.Parameters.AddWithValue("@libelle", m.Libelle);
        ins.Parameters.AddWithValue("@programme", m.Programme);
        ins.Parameters.AddWithValue("@parametres", m.Parametres);
        ins.Parameters.AddWithValue("@marque", marque);
        ins.Parameters.AddWithValue("@le", m.Le);
        ins.Parameters.AddWithValue("@priorite", m.Priorite);
        ins.Parameters.AddWithValue("@timeout", m.TimeOut);
        ins.Parameters.AddWithValue("@auteur", m.Auteur);
        return Convert.ToInt64(await ins.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    private static async Task<object?> ScalaireAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        var valeur = await cmd.ExecuteScalarAsync(ct);
        return valeur is DBNull ? null : valeur;
    }

    private static async Task ExecuterAsync(SqlConnection cn, string sql, params (string Nom, object? Valeur)[] parametres)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}

/// <summary>
/// Le service qui achemine la file de chaque greffe vers la base commune de son instance (comme <see cref="RecopieContinue"/>) : un passage
/// toutes les 10 secondes, sur les greffes dont la base V3 existe (SOC-008). Inscrit seulement si le reglage « MessagesBatch:Acheminer » est
/// vrai (ModuleEcransGeneres). Une panne d'un greffe n'est signalee qu'une fois par 10 minutes ; chaque passage garde son erreur dans la file.
/// </summary>
public sealed class MessagesBatchContinu(CatalogueGreffes catalogue, IConfiguration configuration, ILogger<MessagesBatchContinu> log) : BackgroundService
{
    private readonly Dictionary<string, DateTime> signales = new(StringComparer.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalle = TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue("MessagesBatch:IntervalleSecondes", 10)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var g in (await catalogue.ListerAsync(stoppingToken)).Where(g => g.BaseV3CreeeLe is not null && !string.IsNullOrWhiteSpace(g.BaseV3)))
                {
                    var bilan = await MessagesBatchV2.AcheminerAsync(catalogue.ConnexionBase(g.Serveur, g.BaseV3),
                                                                     catalogue.ConnexionBase(g.Serveur, MessagesBatchV2.BaseCommune), 100, stoppingToken);
                    if (bilan.Erreur is { } erreur && ASignaler(g.Code))
                        log.LogError("Messages batch du greffe {Greffe} : l'acheminement vers {Base} s'est arrêté, la file attend le passage suivant : {Erreur}",
                                     g.Code, MessagesBatchV2.BaseCommune, erreur);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Messages batch : le passage d'acheminement s'est arrêté");
            }
            await Task.Delay(intervalle, stoppingToken);
        }
    }

    /// <summary>Vrai si la panne du greffe <paramref name="code"/> n'a pas encore ete signalee depuis 10 minutes.</summary>
    private bool ASignaler(string code)
    {
        var maintenant = DateTime.UtcNow;
        if (signales.TryGetValue(code, out var le) && maintenant - le < TimeSpan.FromMinutes(10)) return false;
        signales[code] = maintenant;
        return true;
    }
}

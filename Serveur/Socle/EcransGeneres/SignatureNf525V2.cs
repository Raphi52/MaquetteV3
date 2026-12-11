using System.Globalization;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA SIGNATURE NF525 D'UN ENCAISSEMENT, COMME RIG v2 (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 09/12/2026 ; le chef du plan, msg-1132a5ea :
/// « la signature NF525 ... revient à la chaîne Expresso, donc à toi et au lot 23, comme dans RIG v2 »).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\BaseDeDonnées\RigDatabase\dbo) : RIG v2 ne signe pas dans ses écrans. Le déclencheur
/// trg_AfterInsertEncaissement (Tables\ENCAISSEMENT.sql:185-206, AFTER INSERT, UPDATE) pose chaque encaissement écrit ET non encore signé
/// (ENCMT_SIGN_ELEC NULL ou vide) dans la file FILE_TRAITEMENT (Tables\FILE_TRAITEMENT.sql : ID_DOCUMENT = l'id, STATUT 0, TABLE_SOURCE
/// « ENCAISSEMENT », DATE_CREATION getdate()) ; le service de certification (Job_Traitement_File, toutes les 10 secondes :
/// docs/reconstruction/socle-chaines.md:154) la signe et passe STATUT à 1. Le déclencheur ne s'arme que si la certification est active
/// (dbo.fn_CertifNF525Active, PARAMETRAGE ACTIVATION_CERTIF_NF525 = '1', le cas de RIG_DEV) ; la V3 certifie tous les greffes (SOC-018 CA06,
/// Base/migrations/SOC-018_chaines.sql:113) : elle pose dans toute base qui porte la file (voir plus bas).
/// LA FACTURE (même file ; le chef du plan, msg-1132a5ea : « la signature NF525 des factures de la V3 ... revient à la chaîne Expresso ») :
/// trg_AfterInsertFacture (Tables\FACTURE.sql, AFTER INSERT, UPDATE) pose le NUMÉRO de la facture, TABLE_SOURCE « FACTURE », quand elle a des
/// articles (« @Cpt <> 0 » : ARTICLE_UTILISE de ce numéro) et pas de signature (FACTU_SIGN_ELEC NULL ou vide). Facture.Sauve de RIG v2
/// (Outils\DLL\RigMetier\Facture\Facture.cs:1054-1121) insère la facture sans article (base.Sauve, :1092 : rien de posé), rattache ses
/// articles (SaveArticleUtilise, :1095), puis la réécrit (base.Sauve, :1115) : c'est là qu'elle entre dans la file, une fois. La V3 pose donc
/// une ligne quand la facture ET ses articles sont écrits (EcritureFactures.FacturerDemandeAsync, la seule écriture de v2.FACTURE de la V3).
/// La base V3 recopie FILE_TRAITEMENT SANS ses valeurs par défaut (lu le 09/12/2026 sur la copie de dev : DATE_CREATION et STATUT NOT NULL
/// sans DEFAULT) : la V3 écrit les deux, comme le DEFAULT de RIG v2. Comme les services externes du plan, la V3 n'appelle pas le service :
/// elle pose ce que RIG v2 pose, pour qu'il le reprenne. La chaîne signée de la V3 (ServiceChaines.SignerEncaissementAsync, soc.*) reste
/// celle du domaine Facturation de la V3, hors de ce lot.
/// UNE BASE SANS LA FILE n'en reçoit rien, comme RIG v2 n'arme pas son déclencheur hors certification : toute base reprise de RIG v2 la
/// porte (v2.FILE_TRAITEMENT lu sur la copie de dev le 09/12/2026, 202 lignes) ; une base de banc qui ne la crée pas (CommandesWebCheck,
/// BaseGuichet.cs) facture sans elle.
/// </summary>
internal static class SignatureNf525V2
{
    /// <summary>La table de la file, et ce que RIG v2 y écrit pour un encaissement et pour une facture.</summary>
    internal const string Table = "v2.FILE_TRAITEMENT", SourceEncaissement = "ENCAISSEMENT", SourceFacture = "FACTURE";

    /// <summary>Un encaissement que le geste vient d'INSÉRER : la V3 n'écrit jamais ENCMT_SIGN_ELEC, il n'est donc pas signé (la garde du
    /// déclencheur, :202-203) ; il entre dans la file.</summary>
    internal static Task NouvelEncaissementAsync(GesteEnCours geste, int idEncaissement, CancellationToken ct)
        => PoserAsync(geste, idEncaissement.ToString(CultureInfo.InvariantCulture), SourceEncaissement, ct);

    /// <summary>Une facture que le geste vient d'écrire avec <paramref name="articles"/> articles rattachés (le « @Cpt <> 0 » du
    /// déclencheur) : elle entre une fois dans la file. Sans article, rien : le déclencheur ne la pose pas.</summary>
    internal static async Task NouvelleFactureAsync(GesteEnCours geste, string numero, int articles, CancellationToken ct)
    {
        if (articles > 0) await PoserAsync(geste, numero, SourceFacture, ct);
    }

    /// <summary>Des encaissements que le geste vient de MODIFIER (le remis, le commentaire) : ceux qui ne sont pas encore signés entrent dans
    /// la file (AFTER UPDATE ; un encaissement signé ne revient pas, :199-203). Rend le nombre posé.</summary>
    internal static async Task<int> EncaissementsModifiesAsync(GesteEnCours geste, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0 || !await DemandeClotureeV2.TableAsync(geste, Table, ct)) return 0;
        var nonSignes = new List<int>();
        await using (var r = await geste.LireAsync($"""
            SELECT ENCMT_ID_ENCMT FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT IN ({string.Join(", ", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)))})
              AND (ENCMT_SIGN_ELEC IS NULL OR ENCMT_SIGN_ELEC = '') ORDER BY ENCMT_ID_ENCMT
            """, ct))
            while (await r.ReadAsync(ct)) nonSignes.Add(r.GetInt32(0));
        foreach (var id in nonSignes) await PoserAsync(geste, id.ToString(CultureInfo.InvariantCulture), SourceEncaissement, ct);
        return nonSignes.Count;
    }

    /// <summary>Des factures que le geste vient de MODIFIER (le commentaire, FrmGestionGene.frm:4467) : trg_AfterInsertFacture est aussi AFTER UPDATE
    /// (FACTURE.sql:150-174) ; celles qui ont des articles et pas de signature (FACTU_SIGN_ELEC NULL ou vide) entrent dans la file. Une base sans
    /// la colonne de signature n'en a aucune de signée. Rend le nombre posé.</summary>
    internal static async Task<int> FacturesModifieesAsync(GesteEnCours geste, IReadOnlyCollection<string> numeros, CancellationToken ct)
    {
        if (numeros.Count == 0 || !await DemandeClotureeV2.TableAsync(geste, Table, ct)) return 0;
        var signature = await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_SIGN_ELEC", ct);
        var aPoser = new List<string>();
        foreach (var numero in numeros.Distinct())
        {
            await using var r = await geste.LireAsync($"""
                SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE = @n
                  AND EXISTS (SELECT 1 FROM v2.FACTURE AS f WHERE f.FACTU_NUMERO_FACTURE = @n{(signature ? " AND (f.FACTU_SIGN_ELEC IS NULL OR f.FACTU_SIGN_ELEC = '')" : "")})
                """, ct, new Microsoft.Data.SqlClient.SqlParameter("@n", numero));
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0) aPoser.Add(numero);
        }
        foreach (var numero in aPoser) await PoserAsync(geste, numero, SourceFacture, ct);
        return aPoser.Count;
    }

    /// <summary>
    /// UN ÉVÉNEMENT « ACTION » DU JOURNAL NF525 (JET), comme TracerJET d'Expresso (RIG_Factu_Expresso\ModJET.bas:67-81) : l'appel de
    /// SP_INSERT_JET (RigDatabase\dbo\Stored Procedures\SP_INSERT_JET.sql) refait dans la transaction du geste -- le code est cherché dans
    /// CODE_JET ; purgeable (« O ») il va dans JET_P, sinon dans JET_NP (JET_SIGNATURE_NP NULL : le service de certification signe en aval).
    /// Ce que la procédure laisse aux valeurs par défaut de RIG v2 (JET_DATE_* = getdate(), JET_P.sql:3), la V3 l'écrit : sa recopie n'a pas
    /// les DEFAULT (lu le 11/12/2026 sur la copie de dev : JET_DATE_P NOT NULL sans défaut). Le login est UTLST_LOGIN de l'agent
    /// (g_LoginUtlst, ModJET.bas:44-50), c'est-à-dire soc.Compte.CompteWindows (SOC-001, FichesV3.cs:27-30). Le poste (Environ$("COMPUTERNAME"),
    /// :76) : la V3 joue le geste sur le serveur, le poste de l'agent ne lui parvient pas -- la colonne reste vide (nullable dans RIG v2).
    /// Comme TracerJET (On Error Resume Next, :68) : une base sans le journal (pas de v2.CODE_JET) ou un code absent de CODE_JET n'écrit rien et
    /// ne bloque pas le geste. L'ouverture de l'exercice dans ARCHIVE_FISCALE_EXERCICE (SP_INSERT_JET :50-75, « secondaire ») : faite quand la
    /// base porte la table, comme la procédure. Rend vrai si l'événement est écrit.
    /// </summary>
    internal static async Task<bool> TracerJetAsync(GesteEnCours geste, string code, string info, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.CODE_JET", ct)) return false;
        string? purgeable = null;
        await using (var r = await geste.LireAsync("SELECT R_CODEJET_PURGEABLE FROM v2.CODE_JET WHERE R_CODEJET_CODE = @c", ct,
                         new Microsoft.Data.SqlClient.SqlParameter("@c", code)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) purgeable = r.GetString(0);
        var login = Couper(geste.Agent.CompteWindows, 256);
        var texte = Couper(info, 200);
        if (purgeable == "O" && await DemandeClotureeV2.TableAsync(geste, "v2.JET_P", ct))
            await geste.InsererAsync("v2.JET_P", "JET_ID_JET_P", new Dictionary<string, object?>
            {
                ["JET_DATE_P"] = geste.Maintenant, ["JET_LOGIN_P"] = login, ["JET_CODE_P"] = code, ["JET_INFORMATIONS_P"] = texte, ["JET_CODE_CAISSE_P"] = null,
            }, ct);
        else if (purgeable == "N" && await DemandeClotureeV2.TableAsync(geste, "v2.JET_NP", ct))
            await geste.InsererAsync("v2.JET_NP", "JET_ID_JET_NP", new Dictionary<string, object?>
            {
                ["JET_DATE_NP"] = geste.Maintenant, ["JET_CODE_NP"] = code, ["JET_LOGIN_NP"] = login, ["JET_INFORMATIONS_NP"] = texte,
                ["JET_CODE_CAISSE_NP"] = null, ["JET_SIGNATURE_NP"] = null,
            }, ct);
        else return false;
        if (await DemandeClotureeV2.TableAsync(geste, "v2.ARCHIVE_FISCALE_EXERCICE", ct))
        {
            var exercice = geste.Maintenant.Year;
            var ouvert = false;
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ARCHIVE_FISCALE_EXERCICE WITH (UPDLOCK, HOLDLOCK) WHERE ARFE_EXERCICE = @e AND ARFE_CONTROLE = N'OUVERT'",
                             ct, new Microsoft.Data.SqlClient.SqlParameter("@e", exercice)))
                ouvert = await r.ReadAsync(ct) && r.GetInt32(0) > 0;
            // ARFE_DATE_GENERATION : le DEFAULT getdate() de RIG v2 (ARCHIVE_FISCALE_EXERCICE.sql:4), absent de la recopie.
            if (!ouvert)
                await geste.InsererAsync("v2.ARCHIVE_FISCALE_EXERCICE", "ARFE_ID_ARFE", new Dictionary<string, object?>
                {
                    ["ARFE_EXERCICE"] = exercice, ["ARFE_DATE_GENERATION"] = geste.Maintenant, ["ARFE_FICHIER"] = null, ["ARFE_SCEAU"] = null,
                    ["ARFE_CONTROLE"] = "OUVERT", ["ARFE_NB_PIECES"] = 0, ["ARFE_TEST"] = false, ["ARFE_EDITEE"] = false,
                    ["ARFE_AUTEUR"] = Couper("SP_INSERT_JET:" + login, 256),
                }, ct);
        }
        return true;
    }

    private static string? Couper(string? s, int n) => s is null ? null : s.Length <= n ? s : s[..n];

    private static async Task PoserAsync(GesteEnCours geste, string document, string source, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, Table, ct)) return;
        await geste.InsererAsync(Table, "ID_FILE_TRAITEMENT", new Dictionary<string, object?>
        {
            ["ID_DOCUMENT"] = document, ["STATUT"] = (byte)0, ["TABLE_SOURCE"] = source, ["DATE_CREATION"] = geste.Maintenant,
        }, ct);
    }
}

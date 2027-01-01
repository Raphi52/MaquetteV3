using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Chaines;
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
/// une ligne quand la facture ET ses articles sont écrits (EcritureFactures.FacturerDemandeAsync, la seule écriture de fac.Facture de la V3).
/// LA FILE DE LA V3 (lot 7 du plan-ed72ac5b, 31/12/2026) : soc.FileTraitement (SOC-011), Traitement « signature-nf525 », Charge = la pièce en
/// JSON ({"Source":"FACTURE","Document":"..."}). Rien ne va plus dans la file de RIG v2 : l'import est à sens unique, son service ne lirait
/// pas cette ligne. La signature elle-même reste à ServiceChaines (soc.FactureSignee, soc.EncaissementSigne), une fois les chaînes ouvertes.
/// </summary>
internal static class SignatureNf525V2
{
    /// <summary>La table de la file, et ce que RIG v2 y écrit pour un encaissement et pour une facture.</summary>
    internal const string Table = "soc.FileTraitement", Traitement = "signature-nf525", SourceEncaissement = "ENCAISSEMENT", SourceFacture = "FACTURE";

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
        if (ids.Count == 0) return 0;
        var nonSignes = new List<int>();
        await using (var r = await geste.LireAsync($"""
            SELECT Id FROM fac.Encaissement WHERE Id IN ({string.Join(", ", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)))})
              AND (SignatureV2 IS NULL OR SignatureV2 = '') ORDER BY Id
            """, ct))
            while (await r.ReadAsync(ct)) nonSignes.Add(r.GetInt32(0));
        foreach (var id in nonSignes) await PoserAsync(geste, id.ToString(CultureInfo.InvariantCulture), SourceEncaissement, ct);
        return nonSignes.Count;
    }

    /// <summary>Des factures que le geste vient de MODIFIER (le commentaire, FrmGestionGene.frm:4467) : trg_AfterInsertFacture est aussi AFTER UPDATE
    /// (FACTURE.sql:150-174) ; celles qui ont des articles et pas de signature (FACTU_SIGN_ELEC NULL ou vide) entrent dans la file. Rend le nombre posé.</summary>
    internal static async Task<int> FacturesModifieesAsync(GesteEnCours geste, IReadOnlyCollection<string> numeros, CancellationToken ct)
    {
        if (numeros.Count == 0) return 0;
        var aPoser = new List<string>();
        foreach (var numero in numeros.Distinct())
        {
            await using var r = await geste.LireAsync("""
                SELECT COUNT(*) FROM fac.LigneFacture WHERE NumeroFacture = @n
                  AND EXISTS (SELECT 1 FROM fac.Facture AS f WHERE f.NumeroFacture = @n AND (f.SignatureV2 IS NULL OR f.SignatureV2 = ''))
                """, ct, new SqlParameter("@n", numero));
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0) aPoser.Add(numero);
        }
        foreach (var numero in aPoser) await PoserAsync(geste, numero, SourceFacture, ct);
        return aPoser.Count;
    }

    /// <summary>
    /// UN ÉVÉNEMENT « ACTION » DU JOURNAL TECHNIQUE, comme TracerJET d'Expresso (RIG_Factu_Expresso\ModJET.bas:67-81) : RIG v2 l'écrivait dans
    /// JET_P ou JET_NP selon CODE_JET ; la V3 l'écrit dans son journal, soc.EvenementTechnique (ServiceChaines.EcrireEvenementAsync, SOC-018),
    /// dont le catalogue soc.CodeEvenement porte les mêmes codes et dit s'il est purgeable ; il est signé en aval. L'exercice fiscal que la
    /// procédure de RIG v2 ouvrait au passage (ARCHIVE_FISCALE_EXERCICE) est tenu par les chaînes de la V3 (soc.EtatChaine). Comme TracerJET
    /// (On Error Resume Next, :68), un code absent du catalogue n'écrit rien et ne bloque pas le geste. Rend vrai si l'événement est écrit.
    /// </summary>
    internal static async Task<bool> TracerJetAsync(GesteEnCours geste, short code, string info, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM soc.CodeEvenement WHERE Code = @c", ct, new SqlParameter("@c", code)))
            if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0) return false;
        await ServiceChaines.EcrireEvenementAsync(geste.Base, geste.Transaction, code, info, geste.Agent.CompteWindows, geste.Agent.Id, ct);
        return true;
    }

    /// <summary>Dans la transaction du geste, mais au nom du SOCLE (comme <see cref="TracerJetAsync"/>) : un écran, lui, n'écrit jamais dans soc.* (GesteEnCours.ExigerEcritureV2).</summary>
    private static async Task PoserAsync(GesteEnCours geste, string document, string source, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"INSERT INTO {Table} (Traitement, Charge, DeposeLe, Etat) VALUES (@t, @c, @le, 'en attente')", geste.Base, geste.Transaction);
        cmd.Parameters.AddRange([new SqlParameter("@t", Traitement), new SqlParameter("@c", JsonSerializer.Serialize(new { Source = source, Document = document })), new SqlParameter("@le", geste.Maintenant)]);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

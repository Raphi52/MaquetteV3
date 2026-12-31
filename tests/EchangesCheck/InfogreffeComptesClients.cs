using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;

// Les comptes clients envoyés à Infogreffe (InfogreffeComptesClients.cs, lot 6 du plan-30d57fd7) : les zips que RIG v2 a envoyés le 17/02/2026, octet à octet, et les comptes du greffe 3801 refaits
// depuis RIG_DEV. Aucun nom n'est affiché.
internal static partial class BancInfogreffe
{
    /// <summary>La fiche client telle que l'envoi la lit (fac.ClientNomme, FAC-005), vide : une table, et la vue qui la rend.</summary>
    private static Task ClientsAsync(SqlConnection bg) => Sql(bg, """
        IF SCHEMA_ID('fac') IS NULL EXEC('CREATE SCHEMA fac');
        IF OBJECT_ID('fac.Client') IS NULL CREATE TABLE fac.Client (Id int PRIMARY KEY, Abrege nvarchar(20) NULL, Nom nvarchar(80) NULL, Prenom nvarchar(80) NULL, Civilite nvarchar(8) NULL, Statut nvarchar(2) NULL, Type nvarchar(2) NULL,
            EstComptePc bit NOT NULL DEFAULT 0, CodeGreffe nvarchar(8) NULL, EtatEdi nvarchar(2) NULL, NumeroEdi int NULL, DateEdi datetime2 NULL);
        IF OBJECT_ID('fac.ClientNomme') IS NULL EXEC('CREATE VIEW fac.ClientNomme AS SELECT * FROM fac.Client');
        """);

    /// <summary>Un soir : trois comptes à dire, quatre qui ne se disent pas ; un seul zip, puis plus rien ; un compte suspendu le lendemain repart avec le numéro d'envoi suivant.</summary>
    private static async Task CircuitComptesAsync(SqlConnection cn, SqlConnection bg, string depose, Func<Task<string>> dues, Func<Task> soir)
    {
        const string envoi = EchangesInfogreffe.PrefixeEnvoyer + TransmissionsInfogreffe.CodeComptesClients;
        await Sql(bg, """
            INSERT INTO fac.Client (Id, Abrege, Nom, Civilite, Statut, Type, EstComptePc, CodeGreffe, EtatEdi, NumeroEdi) VALUES (1, 'ALPHA', 'ALPHA ET FILS', 'PM', 'A', 'C', 0, NULL, '1', NULL), (2, 'BETA', 'BETA', 'ME', 'B', 'C', 0, NULL, '1', 3),
                (3, 'GAMMA', 'GAMMA & CO', '', 'S', 'C', 0, NULL, '1', 1), (4, 'PC', 'PC', 'PM', 'A', 'C', 1, NULL, '1', NULL), (5, 'g.1', 'SERVICE', 'PM', 'A', 'C', 0, NULL, '1', NULL), (6, 'AUTRE', 'AUTRE', 'PM', 'A', 'C', 0, '6601', '1', NULL),
                (7, 'STANDARD', 'STANDARD', 'PM', 'A', 'S', 0, NULL, '1', NULL), (8, 'DIT', 'DIT', 'PM', 'A', 'C', 0, NULL, '2', 1);
            """);
        var avant = Directory.GetFiles(depose, "*TDECDGPCDGF.zip").ToHashSet();
        var du = await dues();
        await soir();
        var zips = Directory.GetFiles(depose, "*TDECDGPCDGF.zip").Where(z => !avant.Contains(z)).ToList();
        var document = "";
        if (zips.Count == 1) using (var a = ZipFile.OpenRead(zips[0])) document = Encoding.UTF8.GetString(OctetsDe(a.Entries.Single(e => e.FullName.Contains("TPIJTXS002"))));
        string Vu(string balise) => string.Join(" ", Regex.Matches(document, $"<infogreffe:{balise}>([^<]*)<").Select(m => m.Groups[1].Value));
        var etats = string.Join(" ", (await Lignes(bg, "SELECT CONCAT(EtatEdi, ':', NumeroEdi) FROM fac.ClientNomme ORDER BY Id")).Select(l => l[0]));
        Exiger(du == envoi && zips.Count == 1 && Vu("NumeroCompte") == "ALPHA BETA GAMMA" && Vu("NumeroEnvoi") == "1 4 2" && Vu("Etat") == "A I R" && Vu("Denomination") == "ALPHA ET FILS MEBETA GAMMA &amp; CO" && etats == "2:1 2:4 2:2 1: 1: 1: 1: 2:1" && await dues() == "",
            $"comptes clients, un soir : un zip de trois comptes ; compte de procédure, de service, d'un autre greffe et client au comptant restent ({du} ; {etats})");
        await Sql(bg, "UPDATE fac.Client SET Statut = 'S', EtatEdi = '1' WHERE Id = 1");
        await soir();
        var second = (await Lignes(cn, "SELECT Flux FROM edi.FluxSortant WHERE CodeEdi = 'COMPTE_CLIENT' AND RigId = 1 ORDER BY Id")).Select(l => Encoding.UTF8.GetString((byte[])l[0]!)).ToList();
        Exiger(second.Count == 2 && second[1].Contains("<NumeroEnvoi>2</NumeroEnvoi>") && second[1].Contains("<Etat>R</Etat>"), "comptes clients : un compte suspendu repart, avec le numéro d'envoi suivant");
    }

    private static byte[] OctetsDe(ZipArchiveEntry e)
    {
        using var source = e.Open();
        using var copie = new MemoryStream();
        source.CopyTo(copie);
        return copie.ToArray();
    }

    private static async Task ComptesClientsAsync(SqlConnection edi, SqlConnection rig, string schemas)
    {
        var fichiers = await Lignes(edi, "SELECT FICSOR_ID_FICSOR, FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM dbo.FICHIER_SORTANT WHERE FICSOR_CODE_EDI = 'COMPTE_CLIENT' AND FICSOR_FICHIER IS NOT NULL");
        var (ecarts, comptes) = (new List<string>(), 0);
        foreach (var f in fichiers)
        {
            var nom = (string)f[1]!;
            using var reel = new ZipArchive(new MemoryStream((byte[])f[2]!), ZipArchiveMode.Read);
            var attendus = reel.Entries.ToDictionary(e => e.FullName, OctetsDe);
            var flux = await Lignes(edi, $"SELECT FLUSOR_ID_FLUSOR, FLUSOR_CODE_GREFFE, FLUSOR_RIG_ID, FLUSOR_FLUX FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR = {f[0]} ORDER BY FLUSOR_ID_FLUSOR");
            comptes += flux.Count;
            var demande = Encoding.UTF8.GetString(attendus.Single(e => e.Key.Contains("TXMLTC")).Value);
            string Dit(string balise) => Regex.Match(demande, $"<{balise}>([^<]*)<").Groups[1].Value;
            var (zip, erreur) = TransmissionsInfogreffe.ZipDesComptes(nom, new GreffeInfogreffe(nom[1..5], nom[6..10], Dit("codeGreffeEdiEmetteur")[1..]), DateTime.Parse(Dit("dateHeureGenerationXml"), C),
                [.. flux.Select(l => new FluxAReunir((int)l[0]!, (string)l[1]!, (int?)l[2], (byte[])l[3]!))], schemas);
            using var refait = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            var rendus = refait.Entries.ToDictionary(e => e.FullName, OctetsDe);
            if ((erreur ?? attendus.Keys.Except(rendus.Keys).Concat(rendus.Keys.Except(attendus.Keys)).FirstOrDefault() ?? attendus.FirstOrDefault(e => !e.Value.AsSpan().SequenceEqual(rendus[e.Key])).Key) is { } d)
                ecarts.Add($"{nom} : {d}");
        }
        foreach (var e in ecarts) Console.WriteLine("INFO  : écart " + e);
        Exiger(fichiers.Count >= 3 && ecarts.Count == 0, $"comptes clients : {fichiers.Count - ecarts.Count}/{fichiers.Count} zips refaits à l'identique ({comptes} comptes)");

        // Le dernier envoi de chaque client de 3801, refait depuis sa fiche. Une fiche modifiée après l'envoi ne dit plus ce qui est parti.
        var (egaux, compares, repris) = (0, 0, 0);
        var envois = await Lignes(edi, "SELECT FLUSOR_RIG_ID, FLUSOR_FLUX, FLUSOR_REFERENCE FROM dbo.FLUX_SORTANT f WHERE FLUSOR_CODE_EDI = 'COMPTE_CLIENT' AND FLUSOR_CODE_GREFFE = '3801' AND FLUSOR_FLUX IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.FLUX_SORTANT g WHERE g.FLUSOR_CODE_EDI = f.FLUSOR_CODE_EDI AND g.FLUSOR_CODE_GREFFE = f.FLUSOR_CODE_GREFFE AND g.FLUSOR_RIG_ID = f.FLUSOR_RIG_ID AND g.FLUSOR_ID_FLUSOR > f.FLUSOR_ID_FLUSOR)");
        foreach (var e in envois)
        {
            var c = (await Lignes(rig, $"SELECT RTRIM(CLIEN_ABREGE), CLIEN_NUM_EDI, RTRIM(ISNULL(CLIEN_CIVILITE, '')), RTRIM(ISNULL(CLIEN_NOM, '')), RTRIM(ISNULL(CLIEN_STATUT, '')), CASE WHEN CLIEN_DATE_DERNIERE_MODIF > CLIEN_DATE_EDI OR CLIEN_ETAT_EDI <> '2' THEN 1 ELSE 0 END FROM dbo.CLIENT WHERE CLIEN_ID_CLIEN = {e[0]}")).SingleOrDefault();
            if (c is null) { repris++; continue; }
            var refait = TransmissionsInfogreffe.FluxDuCompte("3801", (string)c[0]!, Convert.ToInt32(c[1]), (string)c[2]!, (string)c[3]!, (string)c[4]!);
            var egal = refait.AsSpan().SequenceEqual((byte[])e[1]!);
            if (!egal && Convert.ToInt32(c[5]) == 1) { repris++; continue; }
            compares++;
            if (egal) egaux++; else Console.WriteLine($"INFO  : écart, client {e[0]} : {Encoding.UTF8.GetString((byte[])e[1]!).Length} caractères envoyés, {refait.Length} refaits");
        }
        Exiger(compares >= 20 && egaux == compares, $"comptes clients de 3801 : {egaux}/{compares} envois refaits à l'octet depuis la fiche ({repris} fiches modifiées depuis)");
    }
}

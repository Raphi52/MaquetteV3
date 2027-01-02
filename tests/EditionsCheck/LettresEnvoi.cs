using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

// LES LETTRES D'ENVOI des grosses et des expeditions (type JGTL ; Serveur\Socle\Editions\LettreEnvoiReda.cs, lot 25 du plan-9ec7f16d, 24/12/2026) : vingt lettres de RIG_DEV
// tirees au sort parmi les 27 que le service d'edition a rangees et dont la GED garde encore le document, leurs donnees recopiees dans une base jetable, refaites par la V3 et
// comparees mot a mot, corps et marges, a celles que RIG v2 a rangees. Le modele vient de C:\RIG\Reda, par la reprise des gabarits (GabaritsReda.ReprendreAsync).
// Pas les 19 autres : GDRG_APPLICATION_ARCHIVAGE « RigAffichageDoc », l'agent les a rouvertes dans Word et retouchees avant l'envoi (« relative à » au lieu de « ainsi que les
// pièces vous revenant relatives à », les parties retirees) ; six des dix premieres lettres tirees le 24/12/2026 en etaient.
internal static partial class Programme
{
    private const int TirageLettres = 20;

    private static readonly (string Table, string Requete)[] SourcesLettre =
    [
        ("edi.Edition", "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN (SELECT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({0}))"),
        ("pcol.Decision", "SELECT * FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({1})"),
        ("pcol.Instance", "SELECT * FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN (SELECT DCJDC_ID_INSTN FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({1}))"),
        ("pcol.PartieNommee", "SELECT * FROM dbo.PARTIE WHERE PRT_ID_INSTN IN (SELECT DCJDC_ID_INSTN FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({1}))"),
        ("pcol.TypeDecision", "SELECT * FROM dbo.TYPE_DECISION"), ("ref.InformationGreffe", LiensDuJeu.NomDuGreffeDeV2),
        ("ref.Civilite", "SELECT R_CIVILITE_VALEUR AS Code, R_CIVILITE_DEVELOPPE_EDIT AS LibelleDeveloppe FROM dbo.CIVILITE"),
    ];

    private static async Task LettresEnvoiAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        const string reda = @"C:\RIG\Reda";
        Console.WriteLine();
        Console.WriteLine($"=== Lettres d'envoi des grosses et expéditions : {TirageLettres} lettres de RIG_DEV tirées au sort");
        var tirees = new List<(int Edition, int Decision, string Nom, byte[] Archive)>();
        await using (var cmd = new SqlCommand($"""
            SELECT TOP ({TirageLettres}) e.DMNED_ID_DMNED, TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE), g.GDRG_NOM_FICHIER, CAST(g.GDRG_FICHIER AS varbinary(max))
            FROM dbo.DEMANDE_EDITION AS e JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
            WHERE e.DMNED_TYPE_DOCUMENT = 'JGTL' AND e.DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD' AND e.DMNED_ID_DMNED > 3840000 AND DATALENGTH(g.GDRG_FICHIER) > 0 AND g.GDRG_APPLICATION_ARCHIVAGE = 'EditionLot2ExtractionXML'
            ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), e.DMNED_ID_DMNED))
            """, v2) { CommandTimeout = 300 })
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) tirees.Add((r.GetInt32(0), r.GetInt32(1), r.GetString(2), (byte[])r[3]));
        Exiger(tirees.Count == TirageLettres, $"lettres d'envoi : {tirees.Count} tirée(s) sur {TirageLettres}");

        await using var jetable = await BaseJetable.CreerAsync("LettresEnvoi");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        foreach (var schema in new[] { "v2", "soc", "ref" }) await new SqlCommand($"CREATE SCHEMA {schema}", cn).ExecuteNonQueryAsync();
        foreach (var (table, requete) in SourcesLettre)
            await RecopierAsync(v2, string.Format(CultureInfo.InvariantCulture, requete, string.Join(", ", tirees.Select(t => t.Edition)), string.Join(", ", tirees.Select(t => t.Decision))), cn, table);
        var sansModele = await LettreEnvoiReda.PreparerAsync(cn, tirees[0].Edition, default);
        Exiger(sansModele.Contenu is null && sansModele.Motif!.Contains("n'est pas repris", StringComparison.Ordinal), $"lettres d'envoi : sans modèle repris, un motif et pas de document (« {sansModele.Motif} »)");
        await new SqlCommand("""
            CREATE TABLE soc.GabaritReda (Id int IDENTITY(1, 1), TypeEdition varchar(20), Partie varchar(6), Version int, NomFichier nvarchar(260), Fichier varbinary(max), Empreinte char(32), Origine nvarchar(400))
            """, cn).ExecuteNonQueryAsync();
        var bilan = await GabaritsReda.ReprendreAsync(cn, Directory.GetDirectories(reda).Where(d => Directory.Exists(Path.Combine(d, "Editions"))).Select(d => Path.Combine(d, "Editions"))
            .First(d => Path.GetFileName(Path.GetDirectoryName(d)) == "3899"), default);
        Console.WriteLine($"INFO  : {bilan.Lus} gabarits repris, modèle de lettre compris");

        var identiques = 0;
        foreach (var t in tirees)
        {
            var prefixe = $"lettre d'envoi {t.Edition}";
            var lettre = await LettreEnvoiReda.PreparerAsync(cn, t.Edition, default);
            if (lettre.Contenu is not { } contenu) { Exiger(false, $"{prefixe} : {lettre.Motif}"); continue; }
            var (cheminV2, cheminV3) = (Path.Combine(sortie, $"lettre-{t.Edition}-v2.doc"), Path.Combine(sortie, $"lettre-{t.Edition}-v3.docx"));
            await File.WriteAllBytesAsync(cheminV2, FichierGed.Extraire(t.Archive, t.Nom, out _)!);
            await File.WriteAllBytesAsync(cheminV3, contenu);
            if (LireWord(cheminV2, false) is not { } avant || LireWord(cheminV3, false) is not { } apres) { Exiger(false, $"{prefixe} : Word n'ouvre pas les deux documents"); continue; }
            var (a, b) = (avant.Corps.Concat(avant.Marges.Distinct()).ToList(), apres.Corps.Concat(apres.Marges.Distinct()).ToList());
            var ecarts = a.Except(b).Select(l => $"RIG v2 « {l} »").Concat(b.Except(a).Select(l => $"V3 « {l} »")).ToList();
            var pareil = a.SequenceEqual(b);
            if (pareil) identiques++;
            Exiger(pareil, $"{prefixe} : {b.Count} lignes, mêmes mots que RIG v2" + (pareil ? "" : " -- " + (ecarts.Count == 0 ? "ordre ou nombre des lignes" : string.Join(" ; ", ecarts.Take(6)))));
        }
        Console.WriteLine($"INFO  : lettres d'envoi tirées au sort : {identiques}/{tirees.Count} identiques à celles de RIG v2 ({sortie})");
    }
}

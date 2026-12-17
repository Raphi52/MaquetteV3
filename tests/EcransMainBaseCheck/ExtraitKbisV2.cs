using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// L'EXTRAIT KBIS FACE À RIG v2 (plan-000b8029, lot 9, 17/12/2026) : « EcransMainBaseCheck.exe kbis-v2 [numéro...] ».
///
/// RIG v2 garde dans KBIS_XML l'extrait qu'il a composé ; RIG_DEV en a 470 (KBIS_IS_LAST = 1, encore en base). Pour chacun, la vraie feuille
/// nationale en tire les lignes imprimées (feuille-nationale.py). Deux comparaisons, ligne à ligne :
///   1. LA FEUILLE : FeuilleNationaleKbis sur le MÊME XML doit rendre les mêmes lignes -- sur les 470, toutes rubriques confondues ;
///   2. L'EXTRAIT DE L'APP : ce que LectureDossier lit dans la base de développement, contre celui de RIG v2 -- pour les dossiers nommés, ou tous
///      ceux que la copie a en entier.
/// Sort 1 s'il y a un écart à la première, ou à la seconde sur un dossier nommé. Lecture seule des deux côtés. Il faut, une fois :
/// « python -m pip install --target %TEMP%\rigv3-saxonche saxonche ».
/// </summary>
internal static partial class ComparaisonExtraitKbis
{
    private sealed record DonneesDev(string Serveur, string BaseV3, string Greffe);

    private const string Rig = "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.KbisV2;ApplicationIntent=ReadOnly";

    public static async Task<int> JouerAsync(string racine, string[] numeros)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var dossier = Path.Combine(Path.GetTempPath(), "rigv3-kbisv2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossier);
        try
        {
            var dates = await ExporterAsync(dossier);
            var ratees = AppliquerLaFeuille(racine, dossier);
            return await ComparerAsync(dossier, dates, ratees, numeros);
        }
        finally { Directory.Delete(dossier, recursive: true); }   // des extraits de vraies personnes : rien ne reste sur le poste
    }

    /// <summary>Les derniers extraits dont le XML est encore en base, et leur date.</summary>
    private static async Task<Dictionary<string, (DateTime Extrait, DateTime? Dossier)>> ExporterAsync(string dossier)
    {
        var dates = new Dictionary<string, (DateTime, DateTime?)>();
        await using var cn = new SqlConnection(Rig);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            SELECT d.DSSRC_NUM_GESTION, k.KBIS_XML, k.KBIS_DATE_GENERATION, d.DSSRC_DATE_MAJ
            FROM dbo.KBIS_XML AS k INNER JOIN dbo.DOSSIER_RCS AS d ON d.DSSRC_ID_DSRCS = k.KBIS_ID_DSRCS
            WHERE k.KBIS_IS_LAST = 1 AND k.KBIS_XML IS NOT NULL
            """, cn) { CommandTimeout = 120 };
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var numero = r.GetString(0).Trim();
            // Ce que RIG v2 pose avant d'imprimer (Outils\DLL\RigKBIS\KbisXml.cs:192 et 217) : la feuille tait alors le code NAF et le SIRET (siretNAF).
            var xml = XDocument.Parse(r.GetString(1));
            xml.Root!.Element("Extrait")?.SetElementValue("Diffusabilite", "false");
            await File.WriteAllTextAsync(Path.Combine(dossier, numero + ".xml"), xml.ToString(SaveOptions.DisableFormatting));
            dates[numero] = (r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3));
        }
        return dates;
    }

    /// <summary>La vraie feuille, par feuille-nationale.py ; rend les extraits qu'elle refuse elle-même (RIG v2 ne les imprime pas).</summary>
    private static string[] AppliquerLaFeuille(string racine, string dossier)
    {
        var info = new ProcessStartInfo("python") { RedirectStandardError = true, UseShellExecute = false, StandardErrorEncoding = System.Text.Encoding.UTF8 };
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var a in new[] { Path.Combine(racine, "tests", "EcransMainBaseCheck", "feuille-nationale.py"), Path.Combine(Path.GetTempPath(), "rigv3-saxonche"), dossier }) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var erreurs = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (Directory.GetFiles(dossier, "*.preform").Length == 0) throw new InvalidOperationException("La feuille nationale n'a rien rendu : " + erreurs);
        return [.. Directory.GetFiles(dossier, "*.xml").Where(f => !File.Exists(Path.ChangeExtension(f, ".preform"))).Select(f => Path.GetFileNameWithoutExtension(f))];
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Blancs();
    private static string Serre(string? texte) => Blancs().Replace(texte ?? "", " ").Trim();

    /// <summary>Les lignes imprimées d'un rendu de la vraie feuille, comme sa mise en page les lit (KbisFromXMLPreformatPDF : une ligne sans
    /// texte et une rubrique vide ne s'impriment pas).</summary>
    private static List<string> LignesDeLaFeuille(string fichier)
        => [.. XDocument.Load(fichier).Root!.Elements("section").SelectMany(s => s.Elements("information")
            .Where(i => (string?)i.Attribute("ligne") == "barreHorizontale" || ((string?)i.Attribute("ligne") != "ligneSaut" && Serre(i.Element("libelle")?.Value).Length > 0))
            .Select(i => Ligne((string?)i.Attribute("ligne") == "barreHorizontale" ? "filet" : (string?)i.Attribute("ligne") == "complement" ? "suite" : i.Element("titre") is null ? "seul" : "",
                               i.Element("titre")?.Value, i.Element("libelle")?.Value, (string?)i.Attribute("weight") == "bold", (string?)i.Attribute("bloc") == "indentBloc"))
            .ToList() is { } lignes && lignes.Any(l => !l.StartsWith("filet", StringComparison.Ordinal)) ? lignes.Prepend("## " + Serre((string?)s.Attribute("titre"))) : [])];

    private static List<string> LignesDe(RubriqueKbisLue[] rubriques)
        => [.. rubriques.SelectMany(r => r.Lignes.Where(l => l.Genre != "saut").Select(l => Ligne(l.Genre, l.Titre, l.Libelle, l.Gras, l.Retrait)).Prepend("## " + r.Titre))];

    // Le retrait d'une « suite » ne se voit pas : la mise en page ne decale que la colonne des titres.
    private static string Ligne(string genre, string? titre, string? libelle, bool gras, bool retrait)
        => genre == "filet" ? "filet" : $"{genre}{(gras ? " gras" : "")}{(retrait && genre != "suite" ? " retrait" : "")} | {Serre(titre)} | {Serre(libelle)}";

    /// <summary>RIG_DEV se déclare greffe « . » (9995) dans une partie de ses extraits ; la base de développement est celle de Grenoble.</summary>
    private static List<string> AuGreffe(List<string> lignes, string ville) => [.. lignes.Select(l => Regex.Replace(l, @"(R\.C\.S\.|R\.S\.A\.C\.) \.$", "$1 " + ville))];

    private static async Task<int> ComparerAsync(string dossier, Dictionary<string, (DateTime Extrait, DateTime? Dossier)> dates, string[] ratees, string[] numeros)
    {
        // ---- 1. La feuille, sur le meme XML. 2024.03 est la date du schema ; la feuille retire le premier exercice trois ans apres.
        var fautes = new List<string>();
        var rubriques = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var fichier in Directory.GetFiles(dossier, "*.preform").Order(StringComparer.Ordinal))
        {
            var attendu = LignesDeLaFeuille(fichier);
            var rendu = LignesDe(FeuilleNationaleKbis.Rubriques(XDocument.Load(Path.ChangeExtension(fichier, ".xml")).Root!, DateTime.Today));
            foreach (var titre in attendu.Where(l => l.StartsWith("## ", StringComparison.Ordinal))) rubriques[titre] = rubriques.GetValueOrDefault(titre) + 1;
            if (!attendu.SequenceEqual(rendu)) fautes.Add($"{Path.GetFileNameWithoutExtension(fichier)} : {Premier(attendu, rendu)}");
        }
        var joues = Directory.GetFiles(dossier, "*.preform").Length;
        Console.WriteLine($"1. LA FEUILLE : {joues - fautes.Count} extraits sur {joues} rendus à l'identique, {rubriques.Count} rubriques différentes rencontrées"
            + (ratees.Length > 0 ? $" ({string.Join(", ", ratees)} : refusé par la vraie feuille elle-même)" : "") + ".");
        foreach (var f in fautes.Take(25)) Console.WriteLine("   ÉCART " + f);

        // ---- 2. L'extrait de l'app.
        var d = JsonSerializer.Deserialize<DonneesDev>(await File.ReadAllTextAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json")),
                                                       new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        await using var v3 = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { DataSource = d.Serveur, InitialCatalog = d.BaseV3 }.ConnectionString);
        await v3.OpenAsync();
        var (nommes, ecarts, egaux, incomplets) = (numeros.Length > 0, 0, 0, new List<string>());
        Console.WriteLine($"\n2. L'EXTRAIT DE L'APP ({d.BaseV3}) face à celui de RIG v2 :");
        foreach (var numero in nommes ? numeros : [.. dates.Keys.Order(StringComparer.Ordinal)])
        {
            var fichier = Path.Combine(dossier, numero + ".preform");
            if (await LectureDossier.LireAsync(v3, d.Greffe, numero, CancellationToken.None) is not { } lu || !File.Exists(fichier))
            {
                if (nommes) { ecarts++; Console.WriteLine($"   {numero} : absent de la base ou sans extrait gardé"); }
                continue;
            }
            var (attendu, rendu) = (AuGreffe(LignesDeLaFeuille(fichier), lu.Registre.Greffe.Ville), LignesDe(lu.Extrait));
            // Un dossier dont la copie n'a pas toutes les tables (200 lignes par table) ne se compare que s'il est nomme.
            if (!nommes && !await EntierAsync(v3, lu.Id, dossier, numero)) { incomplets.Add(numero); continue; }
            var (extrait, maj) = dates[numero];
            var plus = maj is { } m && m > extrait ? $" ; dossier modifié le {m:dd/MM/yyyy HH:mm}, après l'extrait" : "";
            if (attendu.SequenceEqual(rendu)) { egaux++; Console.WriteLine($"   {numero} {lu.Designation} : {attendu.Count} lignes, aucun écart (extrait du {extrait:dd/MM/yyyy}{plus})"); continue; }
            ecarts++;
            Console.WriteLine($"   {numero} {lu.Designation} : ÉCARTS (extrait du {extrait:dd/MM/yyyy}{plus})");
            foreach (var l in Differences(attendu, rendu).Take(nommes ? 200 : 8)) Console.WriteLine("      " + l);
        }
        if (!nommes) Console.WriteLine($"   {incomplets.Count} autres dossiers laissés : la copie de développement n'a pas toutes leurs tables.");
        Console.WriteLine($"   {egaux} sans écart, {ecarts} avec.");
        return fautes.Count + (nommes ? ecarts : 0) == 0 ? 0 : 1;
    }

    /// <summary>La copie a autant de dirigeants, d'établissements et d'observations que l'extrait gardé en nomme.</summary>
    private static async Task<bool> EntierAsync(SqlConnection v3, int id, string dossier, string numero)
    {
        await using var cmd = new SqlCommand("""
            SELECT (SELECT COUNT(*) FROM v2.DIRIGEANT WHERE DRGNT_ID_DSRCS = @id), (SELECT COUNT(*) FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @id), (SELECT COUNT(*) FROM v2.MENTION_OBSERVATION WHERE MNTOB_ID_DSRCS = @id)
            """, v3);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        var xml = XDocument.Load(Path.Combine(dossier, numero + ".xml")).Root!.Element("Extrait")!;
        return r.GetInt32(0) >= xml.Elements("Representant").Count() && r.GetInt32(1) > 0 && r.GetInt32(1) >= xml.Elements("Etablissement").Count(e => e.Element("InscriptionHorsRessortUE") is null && e.Element("InscriptionHorsRessortFrance") is null)
            && r.GetInt32(2) >= xml.Elements("Observation").Count();
    }

    private static string Premier(List<string> attendu, List<string> rendu)
    {
        var i = attendu.Zip(rendu).TakeWhile(p => p.First == p.Second).Count();
        return $"ligne {i + 1}, RIG v2 « {attendu.ElementAtOrDefault(i) ?? "(fin)"} », V3 « {rendu.ElementAtOrDefault(i) ?? "(fin)"} »";
    }

    /// <summary>Les lignes de l'un sans l'autre, dans l'ordre : « - » RIG v2 seul, « + » l'app seule.</summary>
    private static IEnumerable<string> Differences(List<string> attendu, List<string> rendu)
    {
        // Plus longue sous-suite commune : l'ordre compte, pas seulement la presence.
        var n = new int[attendu.Count + 1, rendu.Count + 1];
        for (var i = attendu.Count - 1; i >= 0; i--)
            for (var j = rendu.Count - 1; j >= 0; j--)
                n[i, j] = attendu[i] == rendu[j] ? n[i + 1, j + 1] + 1 : Math.Max(n[i + 1, j], n[i, j + 1]);
        for (int i = 0, j = 0; i < attendu.Count || j < rendu.Count;)
        {
            if (i < attendu.Count && j < rendu.Count && attendu[i] == rendu[j]) { i++; j++; }
            else if (j >= rendu.Count || (i < attendu.Count && n[i + 1, j] >= n[i, j + 1])) yield return "- " + attendu[i++];
            else yield return "+ " + rendu[j++];
        }
    }
}

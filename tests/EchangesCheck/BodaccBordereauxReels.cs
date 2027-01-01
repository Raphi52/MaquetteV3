using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Bancs;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using B = BancBodacc;

// « EchangesCheck --bordereaux [graine] » (lot 26 du plan-30d57fd7, 01/01/2027) : DE VRAIS BORDEREAUX DU REGISTRE, refaits par l'écran « Envois au BODACC » et comparés à RIG v2. Lecture seule dans RIG_DEV.
//   1. VINGT bordereaux transmis depuis 2025, tirés au sort (empreinte de leur numéro et de la graine : le tirage se rejoue). Leurs annonces sont copiées sans leur avis et remises « à envoyer » ; l'agent prépare
//      (EcrivainEnvoisBodacc), à la date limite que RIG v2 a gardée. Identique : les mêmes annonces, un seul bordereau, du même type, et chaque avis égal à celui de RIG v2 (BDCCR_FLUX_XML). Le fichier de la DILA se
//      construit de ces avis : même contenu que celui de RIG v2, prouvé par « --tirage » et « --bodacc ». Puis régénérer (rien ne bouge), transmettre, et le second bordereau, lui, se supprime.
//   2. LES DOCUMENTS DE CONTRÔLE que RIG v2 a gardés dans sa base (RIGV3_BODACC_DOCUMENTS : leur texte, un fichier par document, hors de Git : ils nomment des gens). Le bordereau de chacun est refait, son document
//      comparé ligne à ligne. Un écart n'affiche que le libellé de la ligne ; ses valeurs vont dans RIGV3_REDACTION_DETAIL.
internal static partial class BancRedactionBodacc
{
    private sealed record Reel(int Id, string Numero, string Type, string? Limite, List<int> Annonces);

    public static async Task BordereauxAsync(string racine, Action<bool, string> exigerTout, string graine)
    {
        void Exiger(bool ok, string quoi) => exigerTout(ok, "BORDEREAUX REELS : " + quoi);
        Console.WriteLine();
        Console.WriteLine($"--- Vrais bordereaux BODACC du registre, tires avec la graine « {graine} » (lot 26 du plan-30d57fd7)");
        const string Types = "'AP','AU','A','ANU','BU','B','BR','C','CBC'";
        const string Lire = "SELECT r.BRDRC_ID_BRDRC, RTRIM(r.BRDRC_NUMERO_BORDEREAU), RTRIM(r.BRDRC_TYPE_BODACC), r.BRDRC_MAXIMUM FROM BORDEREAU AS r";
        async Task<List<Reel>> Bordereaux(string suite)
        {
            var lus = new List<Reel>();
            foreach (var l in await B.Lignes(Dev, $"{Lire} {suite}"))
                lus.Add(new Reel((int)l[0]!, (string)l[1]!, (string)l[2]!, l[3] is null or DBNull ? null : Convert.ToString(l[3], CultureInfo.InvariantCulture)!.Trim(), [.. (await B.Lignes(Dev, $"SELECT BDCCR_ID_BDCRC FROM BODACC WHERE BDCCR_ID_BRDRC = {l[0]}")).Select(a => (int)a[0]!)]));
            return lus;
        }
        var tires = await Bordereaux($"WHERE r.BRDRC_ID_BRDRC IN (SELECT TOP (20) x.BRDRC_ID_BRDRC FROM BORDEREAU AS x WHERE x.BRDRC_TYPE_BODACC IN ({Types}) AND x.BRDRC_ETAT = '2' AND x.BRDRC_DATE_CREATION >= '20250101' AND EXISTS (SELECT 1 FROM BODACC AS b WHERE b.BDCCR_ID_BRDRC = x.BRDRC_ID_BRDRC AND b.BDCCR_FLUX_XML IS NOT NULL) ORDER BY HASHBYTES('SHA2_256', CONCAT(x.BRDRC_ID_BRDRC, '{graine}')))");

        var textes = new List<(string Fichier, string Numero, string Texte)>();
        if (Environment.GetEnvironmentVariable("RIGV3_BODACC_DOCUMENTS") is { Length: > 0 } dossier)
            foreach (var f in Directory.GetFiles(dossier, "*_ABORENV*.txt").Order(StringComparer.Ordinal))
            {
                var t = File.ReadAllText(f);
                textes.Add((Path.GetFileNameWithoutExtension(f), Regex.Match(t, @"N° de la liste :\s*(\S+/\d+)") is { Success: true } m ? m.Groups[1].Value : "", t));
            }
        var cites = textes.Count == 0 ? [] : await Bordereaux($"WHERE RTRIM(r.BRDRC_NUMERO_BORDEREAU) IN ({string.Join(",", textes.Select(t => $"'{t.Numero}'").Distinct())})");
        Console.WriteLine($"    tires : {string.Join(", ", tires.Select(r => $"{r.Numero} ({r.Type}, {r.Annonces.Count})"))}");

        await using var v3 = await BaseAsync(racine, Dev, "BordereauxReels");
        var annonces = tires.Concat(cites).SelectMany(r => r.Annonces).Distinct().ToList();
        var attendus = await CopierAnnoncesAsync(v3, $"SELECT CONVERT(int, value) FROM STRING_SPLIT('{string.Join(",", annonces)}', ',')");
        foreach (var t in new[] { "GED_RIG", "DEMANDE_EDITION" }) await B.CopierStructure(Dev, "dbo." + t, v3.Connexion, "v2." + t);
        await B.Sql(v3.Connexion, """
            INSERT INTO ref.InformationGreffe (CodeGreffe) SELECT '3801' WHERE NOT EXISTS (SELECT 1 FROM ref.InformationGreffe); UPDATE ref.InformationGreffe SET CodeGreffe = '3801';
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('3801', 'ECR', N'Banc');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc');
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) SELECT v.c, v.c, 'DLL', 0 FROM (VALUES ('BORENV'), ('BORCOR'), ('TRANSBOD'), ('XXBORENV')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = v.c);
            INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', v.c FROM (VALUES ('BORENV'), ('BORCOR'), ('TRANSBOD'), ('XXBORENV')) AS v (c);
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive) SELECT 'banc.bodacc', 'BANC', 'Bodacc', 'BANCBOD', 'M.', '3801', Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte WHERE CompteWindows = 'banc.bodacc';
            UPDATE edi.Annonce SET IdBordereau = NULL, NumeroBordereau = NULL, FluxXml = NULL, EtatXml = NULL, TeletransmiseLe = NULL;
            """);
        var agent = new Appelant(Convert.ToInt32(await B.Scalaire(v3.Connexion, "SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.bodacc'"), CultureInfo.InvariantCulture), "banc.bodacc", "banc.bodacc", false, false, false);
        var ecrivain = new EcrivainEnvoisBodacc();
        ((IEcrivainRegle)ecrivain).Regler(new ConfigurationBuilder().Build());
        var numeros = new DistributeurNumeros();
        await using var cn = new SqlConnection(v3.Connexion);
        await cn.OpenAsync();
        Task<ResultatGeste> Geste(string nom, string[] ids, string? limite = null)
            => EcrivainsEcrans.JouerAsync(ecrivain, cn, new GesteEcran(TypeGeste.Agir, ids, limite is null ? new() : new Dictionary<string, string> { [LecteurEnvoisBodacc.CritereJusquAu] = limite }) { Nom = nom }, agent, DateTime.Now, numeros, default);

        // La veille de chaque bordereau : ses annonces attendent, les autres sont parues. L'état 8 (après suspension) n'a pas de borne basse : les annonces y sont prises quel que soit leur âge, et les comptes, à 1.
        async Task<(ResultatGeste Resultat, List<object?[]> Faits)> PreparerReel(Reel r)
        {
            await B.Sql(v3.Connexion, $"UPDATE edi.Annonce SET Etat = '5' WHERE IdBordereau IS NULL; UPDATE edi.Annonce SET Etat = '1' WHERE Id IN ({string.Join(",", r.Annonces)});");
            var avant = Convert.ToInt32(await B.Scalaire(v3.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM edi.Bordereau"), CultureInfo.InvariantCulture);
            var type = BordereauxRegistre.TypeActuel(r.Type);
            var lignes = BordereauxRegistre.Lignes.Where(l => l.Type == type || l.Code == type).Select(l => "p:" + l.Code).ToArray();
            var resultat = await Geste(EcrivainEnvoisBodacc.Preparer, lignes, r.Limite);
            return (resultat, await B.Lignes(v3.Connexion, $"SELECT Id, Numero, TypeBordereau, NombreAnnonces FROM edi.Bordereau WHERE Id > {avant}"));
        }
        // Une annonce peut appartenir à un tirage et à un document : elle se détache avant d'être refaite.
        Task Detacher() => B.Sql(v3.Connexion, "UPDATE edi.Annonce SET IdBordereau = NULL, NumeroBordereau = NULL, FluxXml = NULL, EtatXml = NULL, TeletransmiseLe = NULL;");

        var detail = new StringBuilder();
        var identiques = 0;
        foreach (var r in tires)
        {
            await Detacher();
            var (resultat, faits) = await PreparerReel(r);
            var (ecarts, nommes) = (new List<string>(), new Dictionary<string, int>());
            if (!resultat.Fait) ecarts.Add("refuse : " + Regex.Replace(resultat.Message ?? "", @"préparé\. .*", "préparé."));
            else if (faits.Count != 1) ecarts.Add($"{faits.Count} bordereaux");
            else
            {
                if ((string)faits[0][2]! != BordereauxRegistre.TypeActuel(r.Type)) ecarts.Add($"type {faits[0][2]} au lieu de {r.Type}");
                var siens = (await B.Lignes(v3.Connexion, $"SELECT Id, FluxXml FROM edi.Annonce WHERE IdBordereau = {faits[0][0]}")).ToDictionary(l => (int)l[0]!, l => XElement.Parse((string)l[1]!));
                foreach (var id in r.Annonces.Except(siens.Keys)) ecarts.Add($"annonce {id} absente");
                foreach (var (id, avis) in siens)
                {
                    if (!attendus.TryGetValue(id, out var v2)) { ecarts.Add($"annonce {id} sans avis dans RIG v2"); continue; }
                    // Écrite par la base de dev sous son greffe d'essai (9995) : ici le greffe est 3801.
                    if ((string?)v2.Element("dossier")?.Element("numeroGreffe") == "9995")
                        foreach (var a in new[] { v2, avis }) { foreach (var balise in new[] { "numeroGreffe", "numeroDepartement", "tribunal" }) a.Element("dossier")!.Element(balise)?.Remove(); a.Descendants("nomGreffeImmat").Where(e => e.Value is "." or "Ville Amitel Dev").Remove(); }
                    foreach (var e in Ecarts(v2, avis)) { if (EcartNomme(e) is { } cause) nommes[cause] = nommes.GetValueOrDefault(cause) + 1; else ecarts.Add($"annonce {id}, {e.Balise}"); detail.AppendLine(CultureInfo.InvariantCulture, $"{r.Numero}\t{id}\t{e.Balise}\tV2 « {e.V2} »\tV3 « {e.V3} »"); }
                }
                // Régénérer ne change rien ; transmettre le marque, sans rien envoyer.
                var b = "b:" + faits[0][0];
                var avantRegeneration = (string?)await B.Scalaire(v3.Connexion, $"SELECT STRING_AGG(CONVERT(nvarchar(max), FluxXml), '') WITHIN GROUP (ORDER BY Id) FROM edi.Annonce WHERE IdBordereau = {faits[0][0]}");
                var (regenere, transmis) = (await Geste(EcrivainEnvoisBodacc.Regenerer, [b]), await Geste(EcrivainEnvoisBodacc.Transmettre, [b]));
                if (!regenere.Fait || !transmis.Fait) ecarts.Add($"regenerer : {regenere.Fait}, transmettre : {transmis.Fait} ({(regenere.Fait ? transmis.Message : regenere.Message)})");
                if (avantRegeneration != (string?)await B.Scalaire(v3.Connexion, $"SELECT STRING_AGG(CONVERT(nvarchar(max), FluxXml), '') WITHIN GROUP (ORDER BY Id) FROM edi.Annonce WHERE IdBordereau = {faits[0][0]}")) ecarts.Add("la regeneration change un avis");
                if ((await Geste(EcrivainEnvoisBodacc.Supprimer, [b])).Fait) ecarts.Add("un bordereau transmis se supprime");
            }
            if (ecarts.Count == 0) identiques++;
            if (nommes.Count > 0) ecarts.AddRange(nommes.Select(n => $"{n.Value} ecart(s) nomme(s) : {n.Key}"));
            Console.WriteLine($"    {r.Numero} ({r.Type}, {r.Annonces.Count} annonces, jusqu'au {r.Limite ?? "-"}) : {(ecarts.Count == 0 ? "identique" : string.Join(" ; ", ecarts.Take(6)) + (ecarts.Count > 6 ? $" ; et {ecarts.Count - 6} autres" : ""))}");
        }
        Exiger(tires.Count == 20 && identiques == tires.Count, $"{identiques} bordereaux identiques sur {tires.Count} tires au sort, aux ecarts nommes pres : memes annonces, memes avis ; regeneres sans changement, transmis, plus supprimables");

        // Supprimer rend ses annonces à préparer.
        await Detacher();
        var (_, aSupprimer) = await PreparerReel(tires[0]);
        if (aSupprimer.Count == 1)
        {
            var supprime = await Geste(EcrivainEnvoisBodacc.Supprimer, ["b:" + aSupprimer[0][0]]);
            Exiger(supprime.Fait && Convert.ToInt32(await B.Scalaire(v3.Connexion, $"SELECT COUNT(*) FROM edi.Annonce WHERE Etat = '8' AND IdBordereau IS NULL AND FluxXml IS NULL AND Id IN ({string.Join(",", tires[0].Annonces)})"), CultureInfo.InvariantCulture) == tires[0].Annonces.Count,
                $"supprimer {aSupprimer[0][1]} rend ses {tires[0].Annonces.Count} annonces a preparer ({supprime.Message})");
        }

        if (textes.Count == 0) { Console.WriteLine("    documents de controle non compares : RIGV3_BODACC_DOCUMENTS requis."); return; }
        var (memes, compares) = (0, 0);
        foreach (var (fichier, numero, texte) in textes)
        {
            if (cites.FirstOrDefault(c => c.Numero == numero) is not { Annonces.Count: > 0 } r) { Console.WriteLine($"    document {fichier} : {(numero.Length == 0 ? "edite vide par RIG v2, aucun bordereau" : $"le bordereau {numero} n'existe plus ou n'a plus d'annonce")}"); continue; }
            compares++;
            await Detacher();
            var (resultat, faits) = await PreparerReel(r);
            if (faits.Count != 1) { Console.WriteLine($"    document {fichier} ({numero}) : pas refait ({resultat.Message})"); continue; }
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
            var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()), agent, DateTime.Now, numeros);
            var liste = await DocumentsBodacc.ListeAsync(geste, (int)faits[0][0]!, default);
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(DocumentsBodacc.Controle(await GreffeDuBancAsync(cn, tx), liste));
            await tx.RollbackAsync();
            static string Serrer(string s) => Regex.Replace(s.Replace('’', '\''), @"\s+", "");
            // Sans l'en-tête de page : une ligne longue passe d'une page à l'autre.
            var imprime = Serrer(string.Concat(pdf.GetPages().SelectMany(p => p.Letters.Where(l => l.StartBaseLine.Y < p.Height - 75)).Select(l => l.Value)));
            // Les lignes de RIG v2, sans ce qui date ou numérote le document : deux éditions du même bordereau en diffèrent.
            var lignes = texte.Split("====SAUT====")[^1].Split('\n').Select(l => l.Trim().Trim('\u00a0', '\r', ' ')).Where(l => l.Length > 0 && !Regex.IsMatch(l, "^(N° de la liste|Date d.édition|(Nombre )?total d.insertions|##)")).ToList();
            var v3Lignes = liste.Annonces.SelectMany(a => a.Lignes).Select(l => l.Libelle.Length == 0 ? l.Valeur : l.Libelle.PadRight(35, '.') + l.Valeur).SelectMany(l => l.Split('\n')).Where(l => l.Trim().Length > 0).ToList();
            // La base de dev est son propre greffe (9995, « GTC DEV ») ; la copie est au greffe 3801.
            static string SansGreffeDEssai(string l) => Regex.Replace(l, "^(N°SIREN.*)RCS(GTCDEV|Etranger)$", "$1");
            var (a2, a3) = (lignes.Select(Serrer).Select(SansGreffeDEssai).ToList(), v3Lignes.Select(Serrer).Select(SansGreffeDEssai).ToList());
            var (seulsV2, seulsV3) = (Sans(a2, a3), Sans(a3, a2));
            var absentesDuPdf = v3Lignes.Select(Serrer).Count(l => !imprime.Contains(l, StringComparison.Ordinal));
            var ordre = seulsV2.Count + seulsV3.Count == 0 && !a2.SequenceEqual(a3);
            static string Libelle(string l) => l.Contains("....", StringComparison.Ordinal) ? l[..l.IndexOf("....", StringComparison.Ordinal)] : l.StartsWith('-') ? "(personne citee)" : "(texte)";
            foreach (var l in seulsV2) detail.AppendLine(CultureInfo.InvariantCulture, $"{numero}\tV2 seul\t{l}");
            foreach (var l in seulsV3) detail.AppendLine(CultureInfo.InvariantCulture, $"{numero}\tV3 seul\t{l}");
            if (seulsV2.Count + seulsV3.Count + absentesDuPdf == 0 && !ordre) memes++;
            Console.WriteLine($"    document {fichier} ({numero}, {r.Annonces.Count} annonces, {lignes.Count} lignes) : {(seulsV2.Count + seulsV3.Count == 0 ? ordre ? "memes lignes, autre ordre" : "identique" : $"{seulsV2.Count} lignes de RIG v2 absentes ou autres ({string.Join(", ", seulsV2.GroupBy(Libelle).Select(g => $"{g.Key} x{g.Count()}"))}), {seulsV3.Count} de la V3 en plus ou autres ({string.Join(", ", seulsV3.GroupBy(Libelle).Select(g => $"{g.Key} x{g.Count()}"))})")}{(absentesDuPdf > 0 ? $" ; {absentesDuPdf} lignes pas dans le PDF d'un seul tenant" : "")}");
        }
        if (Environment.GetEnvironmentVariable("RIGV3_REDACTION_DETAIL") is { Length: > 0 } ou) await File.WriteAllTextAsync(ou, detail.ToString());
        Exiger(compares > 0 && memes == compares, $"{memes} documents de controle identiques sur {compares} gardes par RIG v2");

        // Le rapport de transmission (ATRANSBOD) : les bordereaux que le document de RIG v2 cite, relus dans la base, ses annonces recomptees.
        var (rapports, pareils) = (0, 0);
        foreach (var f in Directory.GetFiles(Environment.GetEnvironmentVariable("RIGV3_BODACC_DOCUMENTS")!, "*_ATRANSBOD*.txt").Order(StringComparer.Ordinal))
        {
            var t = File.ReadAllText(f).Split("##ENTETE")[0];
            var numerosCites = Regex.Matches(t, @"Fichier N° (\S+) :").Select(m => $"'{m.Groups[1].Value}'").Append("''").ToList();
            var transmis = (await Bordereaux($"WHERE RTRIM(r.BRDRC_NUMERO_BORDEREAU) IN ({string.Join(",", numerosCites)}) ORDER BY r.BRDRC_ID_BRDRC")).Select(r => new DocumentsBodacc.Transmis(r.Numero, r.Type, r.Limite ?? "", r.Annonces.Count)).ToList();
            var le = DateTime.ParseExact(Regex.Match(t, @"Le (\d\d/\d\d/\d{4}) à (\d\d:\d\d)") is var q ? $"{q.Groups[1].Value} {q.Groups[2].Value}" : "", "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(DocumentsBodacc.Rapport(await GreffeDuBancAsync(cn, tx), le, transmis));
            await tx.RollbackAsync();
            static string SansBlanc(string x) => Regex.Replace(x.Replace('’', '\''), @"\s+", "");
            var imprime = SansBlanc(string.Concat(pdf.GetPages().SelectMany(p => p.Letters).Select(l => l.Value)));
            rapports++;
            var bon = imprime.EndsWith(SansBlanc(t), StringComparison.Ordinal);
            if (bon) pareils++;
            Console.WriteLine($"    rapport {Path.GetFileNameWithoutExtension(f)} ({transmis.Count} bordereaux) : {(bon ? "identique" : $"different ; RIG v2 « {SansBlanc(t)} » V3 « {imprime} »")}");
        }
        Exiger(rapports > 0 && pareils == rapports, $"{pareils} rapports d'envoi identiques sur {rapports} gardes par RIG v2");
    }

    /// <summary>Un ecart dont la cause est tenue, hors du code de la V3 ; null : un vrai ecart.</summary>
    private static string? EcartNomme(Ecart e)
    {
        // GenerateurFluxBodaccRcs.cs:203 (2026.6.6) : « écart volontaire au VB6, requête sans ORDER BY ». Ces avis viennent du VB6 ; la V3 suit l'ordre de 2026.6.6.
        if (e.Balise == "dossier/personneMorale/administration (memes valeurs, autre ordre)") return "ordre des dirigeants, non garanti par l'ancien VB6";
        static string SansAccent(string s) => string.Concat(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        // Le nom de la commune est lu le jour de l'avis ; il a changé depuis dans la base.
        return e.Balise.EndsWith("/ville", StringComparison.Ordinal) && SansAccent(e.V2) == SansAccent(e.V3) ? "accent d'une commune : la base ne l'a pas aujourd'hui" : null;
    }

    private static async Task<RigV3.Serveur.Socle.Editions.GreffeEditions.Tribunal> GreffeDuBancAsync(SqlConnection cn, SqlTransaction tx)
        => await RigV3.Serveur.Socle.Editions.GreffeEditions.TribunalAsync(cn, "3801", default, tx) ?? throw new InvalidOperationException("Le greffe 3801 n'est pas copie.");

    /// <summary>Les lignes de <paramref name="a"/> que <paramref name="b"/> n'a pas, comptees (deux fois la meme ligne en demande deux).</summary>
    private static List<string> Sans(List<string> a, List<string> b)
    {
        var reste = b.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        return [.. a.Where(x => !(reste.TryGetValue(x, out var n) && n > 0 && (reste[x] = n - 1) >= 0))];
    }
}

using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3.Contrats.EcransMain;

namespace RigV3.Repetition;

/// <summary>
/// UNE IMPRESSION DEPUIS LA VISIONNEUSE DE RIG v2 (VGED) RETROUVEE DANS LA PAGE DU DOSSIER (lot 11 du plan-30d57fd7, 30/12/2026). La demande VGED n'est qu'une trace : ni dossier, ni edition, ni
/// facture, seulement le nom de ce qui a ete imprime -- « Impression du document X (ACTE_DEPOSE n) », « Impression des Bilans du dépôt n°B… (n document(s)) », « Impression des Formalité n°F… (…) ».
/// Le controle lit ce nom, demande au serveur les pieces du dossier (RoutesPiecesDossier, celles que la page affiche, ouvre et imprime) et y cherche la meme piece, avec le meme document numerise.
/// Il ne fait que lire. Le fichier lui-meme (la GED de RIG v2) n'est pas dans le jeu.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> ImpressionAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        if ((await LireAsync(v2, "SELECT DMND_NOM AS n FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'VGED'", ("@d", idDemande))).SingleOrDefault() is not { } demande)
        { sortie.WriteLine($"Refuse : la demande VGED {idDemande} n'est pas dans le jeu (demandes-a-soi, avec une demande de son dossier)."); return 2; }
        var nom = T(demande, "n");
        var (acte, depot, formalite) = (Regex.Match(nom, @"\(ACTE_DEPOSE (\d+)\)"), Regex.Match(nom, @"dépôt n°(\S+)"), Regex.Match(nom, @"Formalité n°(\S+)"));
        const string dossiers = "SELECT TOP (1) s.DSSRC_NUM_GESTION AS g, x.Id AS i, x.Guid AS u FROM ({0}) AS x JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = x.Dossier ORDER BY x.Id DESC";
        var (sql, cle, valeur) = acte.Success ? ("SELECT p.ACTDP_ID_ACDPS AS Id, a.ACTRC_ID_DSRCS AS Dossier, p.ACTDP_GUID_VIDIGED AS Guid FROM dbo.ACTE_DEPOSE AS p JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_DPTRC = p.ACTDP_ID_DPTRC WHERE p.ACTDP_ID_ACDPS = CONVERT(int, @v)", "acte-", acte.Groups[1].Value)
            : depot.Success ? ("SELECT p.DPTRC_ID_DPTRC AS Id, a.ACTRC_ID_DSRCS AS Dossier, CONVERT(uniqueidentifier, NULL) AS Guid FROM dbo.DEPOT_RCS AS p JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_DPTRC = p.DPTRC_ID_DPTRC WHERE p.DPTRC_NUM_DEPOT = @v", "depot-", depot.Groups[1].Value)
            : formalite.Success ? ("SELECT p.INSRC_ID_INSRC AS Id, a.ACTRC_ID_DSRCS AS Dossier, CONVERT(uniqueidentifier, NULL) AS Guid FROM dbo.INSCRIPTION_RCS AS p JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_INSRC = p.INSRC_ID_INSRC WHERE p.INSRC_NUM_CHRONO = @v", "formalite-", formalite.Groups[1].Value)
            : ("", "", "");
        if (sql.Length == 0) { sortie.WriteLine($"  ECART VGED {idDemande} : ni un acte, ni un depot, ni une formalite d'un dossier RCS ({Regex.Match(nom, @"\((\w+) \d+\)").Groups[1].Value})"); return 4; }
        if ((await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, dossiers, sql), ("@v", valeur))).SingleOrDefault() is not { } objet)
        { sortie.WriteLine($"Refuse : {cle}{valeur} de la demande {idDemande} n'est pas dans le jeu (ajoutez une demande de son dossier)."); return 2; }

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var reponse = await http.GetAsync(RoutesPiecesDossier.Pour(jeu.Greffe, T(objet, "g").Trim()));
        sortie.WriteLine($"VGED {idDemande} ({cle}{objet["i"]}) : {(int)reponse.StatusCode}");
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync()); return 1; }
        static IEnumerable<ElementLu> Tous(ElementLu e) => e.Elements.SelectMany(Tous).Prepend(e);
        var element = ((await reponse.Content.ReadFromJsonAsync<PiecesDemandees>(new JsonSerializerOptions(JsonSerializerDefaults.Web)))?.Rubriques ?? []).SelectMany(Tous).FirstOrDefault(e => e.Cle == $"{cle}{objet["i"]}");
        if (element is null) { sortie.WriteLine($"  ECART VGED {idDemande} : la page du dossier ne montre pas {cle}{objet["i"]}"); return 4; }
        // Ce qui s'ouvre : numerise par RIG v2, repris ou pas encore dans la GED de la V3. « Non numerise » et « non numerisable » ne s'imprimaient pas non plus dans RIG v2.
        var pieces = Tous(element).Where(e => e.Document is { Etat: EtatDocument.Base or EtatDocument.VidiGed }).ToList();
        if (acte.Success)
        {
            var bon = pieces.FirstOrDefault(e => e.Cle == element.Cle)?.Document?.Numerisee is { } g && Equals(g, objet["u"]);
            sortie.WriteLine(bon ? $"  VGED {idDemande} : 0 ecart(s)" : $"  ECART VGED {idDemande} : le document de {element.Cle} n'est pas celui de RIG v2 ({element.Document?.Etat})");
            return bon ? 0 : 4;
        }
        // RIG v2 imprime ce que l'agent a laisse coche dans le depot ou la formalite : la page doit en offrir au moins autant.
        var imprimes = int.Parse(Regex.Match(nom, @"\((\d+) document").Groups[1].Value, CultureInfo.InvariantCulture);
        sortie.WriteLine(pieces.Count >= imprimes ? $"  VGED {idDemande} : 0 ecart(s) ; {imprimes} document(s) imprime(s), {pieces.Count} dans la page" : $"  ECART VGED {idDemande} : {imprimes} document(s) imprime(s), {pieces.Count} dans la page");
        return pieces.Count >= imprimes ? 0 : 4;
    }
}

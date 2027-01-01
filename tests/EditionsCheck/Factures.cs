using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LA FACTURE FACT_3_IMP (lot 2 du plan-e9308773, 19/12/2026 ; Serveur\Socle\Editions\Facture.cs ; docs\reconstruction\couverture-v2\editions.md).
// Pour chaque facture de reference (des editions FACT_3_IMP de RIG_DEV dont RIG v2 a range le PDF en GED), sur la MEME facture :
//   - la V3 refait le FLUX XML depuis SA base (la copie de dev du poste, lecture seule) ; il est compare CHAMP PAR CHAMP au flux que RIG v2 a
//     range en GED (FACTU_NUMERO_GED_DONNEES_XML), sauf la date du total de l'affaire (le jour de la fabrication, non imprimee) ;
//   - la V3 fabrique le PDF ; il est compare au PDF de RIG v2 : l'en-tete (titre, numero, date), les totaux au centime (HT, TVA, debours, TTC),
//     le resume de l'affaire (chaque ligne), le coupon, puis MOT A MOT (le multi-ensemble des mots des deux documents).
// La V3 refait la maquette Commun en service (FACT_3_IMP.docx du 16/10/2026) : le mot a mot et le coupon ne valent que pour les editions
// faites avec elle. Celles d'avant, sorties de versions anterieures de la maquette (titre du greffe sur deux lignes a droite en juin-septembre,
// coupon coupe autrement en mars), se comparent par leur flux, leur titre, leurs totaux et leur resume ; leurs mots differents sont affiches.
// Puis « Visualiser » : une edition FACT_3_IMP de la base V3 que RIG v2 n'a pas produite s'ouvre sur le document de la V3 (MaquettesV3).
// Les PDF sont ecrits dans %TEMP%\EditionsCheck (facture-<edition>-v2.pdf, -v3.pdf).
internal static partial class Programme
{
    /// <summary>
    /// Les editions FACT_3_IMP de reference de RIG_DEV faites avec la maquette en service (05/10 au 09/11/2026), nees avant la copie de dev du
    /// 01/12/2026, l'affaire immobile depuis l'edition (Outils\Repetition\DonneesDev.cs, FacturesDeReference) : client divers d'une affaire a
    /// huit factures et deux encaissements (4445880, FIMP) ; requisition aux articles regroupes sous un titre, soldee par un encaissement
    /// (4438938, REQUI) ; depots des comptes dematerialises aux debours, reste du et paiement en ligne (4446124, 4441453) ; depot d'actes
    /// (4444771) ; factures simples (4439329, 4439331) ; client en compte, « Facture portee a votre compte », comptabilise apres l'edition
    /// (4436537). Hors de la fenetre du 10 au 30/11/2026, ou l'adresse du greffe de RIG_DEV (GRPAR_GREFFE_ADR_COMPLETE) portait aussi SIREN et
    /// SIRET, remise avant la copie ; sans 4445228 (06/11), dont l'adresse a ete retouchee dans RIG_DEV apres l'edition (« RUE » devenu « rue »)
    /// ni l'avoir 4431821 (24/04), qui a recu une ventilation quatre minutes apres : la copie porte l'etat d'apres.
    /// </summary>
    private static readonly int[] EditionsFacture = [4445880, 4438938, 4446124, 4441453, 4444771, 4439329, 4439331, 4436537];

    /// <summary>Faites avec une version anterieure de la maquette : clients en compte comptabilises apres l'edition (4435665 aux debours de
    /// 75,20 EUR, 4433369 a 14 articles, 4432605) ; duplicatas d'une facture deja comptabilisee (4431557, 4431291 a 10 articles), dont RIG v2
    /// n'a plus le flux.</summary>
    private static readonly int[] EditionsFactureAnciennes = [4435665, 4433369, 4432605, 4431557, 4431291];

    /// <summary>La phrase que RIG v2 n'imprime plus (2026.6.6, WI 2439 : Facture.cs:2193-2196 et 2223-2227) ; les documents d'avant la portent encore.</summary>
    private const string RemboursementInpi = "Le remboursement vous sera reversé par le site guichet-unique.inpi.fr";

    private static List<Mot> SansRemboursementInpi(List<Mot> mots)
    {
        var phrase = RemboursementInpi.Split(' ');
        for (var k = 0; k + phrase.Length <= mots.Count; k++)
            if (phrase.Select((m, i) => mots[k + i].Texte == m).All(x => x)) return [.. mots.Take(k), .. mots.Skip(k + phrase.Length)];
        return mots;
    }

    private static async Task FacturesAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Factures ({Facture.Maquette}) : {EditionsFacture.Length} editions de RIG_DEV a la maquette en service, "
                          + $"{EditionsFactureAnciennes.Length} a une maquette anterieure");
        var nomGreffe = await Facture.NomGreffeAsync(v3, CancellationToken.None);
        var comparees = 0;
        foreach (var id in EditionsFacture.Concat(EditionsFactureAnciennes))
        {
            var enService = EditionsFacture.Contains(id);
            string document, numero, xml, observation;
            DateTime le;
            await using (var cmd = new SqlCommand("""
                SELECT CONVERT(varchar(64), de.DMNED_NUM_DOCUMENT_EDITION), f.FACTU_NUMERO_FACTURE, ISNULL(CONVERT(varchar(64), f.FACTU_NUMERO_GED_DONNEES_XML), ''),
                       ISNULL(CONVERT(nvarchar(max), de.DMNED_OBSERVATION), ''), de.DMNED_DATE_CREATION
                FROM dbo.DEMANDE_EDITION AS de JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
                JOIN dbo.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE
                WHERE de.DMNED_ID_DMNED = @e AND de.DMNED_CODE_MAQUETTE = 'FACT_3_IMP' AND de.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
                """, v2))
            {
                cmd.Parameters.AddWithValue("@e", id);
                await using var r = await cmd.ExecuteReaderAsync();
                if (!await r.ReadAsync()) { Exiger(false, $"facture : l'edition {id} de RIG_DEV n'a pas de document ou pas de facture"); continue; }
                (document, numero, xml, observation, le) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3), r.GetDateTime(4));
            }
            var prefixe = $"facture {numero} (edition {id} du {le:dd/MM/yyyy})";

            // 1. Le flux, champ par champ.
            var flux = await Facture.FluxAsync(v3, numero, le, DateTime.Now, CancellationToken.None);
            if (flux.Document is not { } fluxV3)
            {
                Exiger(false, $"{prefixe} : la V3 ne fait pas le flux ({flux.Manque} ; completer la copie de dev : .\\donnees-dev.ps1 -Completer)");
                continue;
            }
            // Un duplicata ancien n'a plus son flux en GED (FACTU_NUMERO_GED_DONNEES_XML vide) : seul son document se compare.
            if (xml.Length == 0 || await DocumentV2Async(v2, xml) is not { } octetsXml)
                Console.WriteLine($"INFO  : {prefixe} : RIG v2 n'a plus le flux de cette facture en GED : son document seul est compare");
            else
            {
                var fluxV2 = XDocument.Parse(Encoding.UTF8.GetString(octetsXml).TrimStart('\uFEFF'));
                foreach (var u in fluxV2.Descendants("ULT").Where(u => u.Value.Contains(RemboursementInpi, StringComparison.Ordinal)))
                    u.Value = Regex.Replace(u.Value, @"((?<=sold.e)\r?\n)?" + Regex.Escape(RemboursementInpi), ""); // le saut de ligne qui suit « rien à payer » reste (Facture.cs:2191)
                ComparerFlux(prefixe, fluxV2, fluxV3);
            }

            // 2. Le document.
            var pdfV3 = Facture.Pdf(fluxV3, nomGreffe, observation);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"facture-{id}-v3.pdf"), pdfV3);
            var pdfV2 = await DocumentV2Async(v2, document);
            if (pdfV2 is null || !pdfV2.AsSpan().StartsWith("%PDF"u8)) { Exiger(false, $"{prefixe} : le document V2 {document} n'est pas un PDF lisible"); continue; }
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"facture-{id}-v2.pdf"), pdfV2);
            var motsV2 = SansRemboursementInpi(MotsPdf(pdfV2));
            var motsV3 = MotsPdf(pdfV3);
            ComparerChamps(prefixe, ChampsFacture(motsV2, enService), ChampsFacture(motsV3, enService));
            if (enService)
            {
                ComparerMots(prefixe, motsV2.Select(w => w.Texte), motsV3.Select(w => w.Texte));
                comparees++;
            }
            else
            {
                // Pas un controle : les mots que la version anterieure de la maquette imprimait autrement, pour les voir.
                var a = motsV2.Select(w => Norme(w.Texte)).Where(m => m.Length > 0).GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
                var b = motsV3.Select(w => Norme(w.Texte)).Where(m => m.Length > 0).GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
                var manquent = a.Where(p => p.Value > b.GetValueOrDefault(p.Key)).Select(p => $"{p.Key}×{p.Value - b.GetValueOrDefault(p.Key)}");
                var deTrop = b.Where(p => p.Value > a.GetValueOrDefault(p.Key)).Select(p => $"{p.Key}×{p.Value - a.GetValueOrDefault(p.Key)}");
                Console.WriteLine($"INFO  : {prefixe} : maquette anterieure, mots differents -- V2 seul : {string.Join(", ", manquent)} -- V3 seule : {string.Join(", ", deTrop)}");
            }
        }
        Exiger(comparees >= 5, $"factures : au moins 5 factures V3 comparees mot a mot a celles de RIG v2 ({comparees})");
        await VisualiserFactureAsync(v3, sortie);
    }

    /// <summary>Les deux flux, operation par operation (l'etape et l'operation par leur nom et leur rang) : memes champs, memes valeurs. Les
    /// blancs insecables (separateur des milliers : U+00A0 sous .NET Framework, U+202F ailleurs) comptent pour un blanc.</summary>
    private static void ComparerFlux(string prefixe, XDocument v2, XDocument v3)
    {
        static Dictionary<string, Dictionary<string, string>> Operations(XDocument d)
        {
            var resultat = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            var rangs = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var etape in d.Root!.Elements("ETAPE"))
            {
                var nomEtape = (string?)etape.Attribute("LIBELLE") ?? "";
                var rangEtape = rangs[nomEtape] = rangs.GetValueOrDefault(nomEtape) + 1;
                var rangsOp = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var op in etape.Elements("OPERATION"))
                {
                    var nomOp = (string?)op.Attribute("LIBELLE") ?? "";
                    var rangOp = rangsOp[nomOp] = rangsOp.GetValueOrDefault(nomOp) + 1;
                    resultat[$"{nomEtape} {rangEtape}/{nomOp} {rangOp}"] = op.Elements("ULT").ToDictionary(
                        u => (string?)u.Attribute("LIBELLE") ?? "",
                        u => u.Value.Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace("\r\n", "\n", StringComparison.Ordinal), StringComparer.Ordinal);
                }
            }
            return resultat;
        }
        var a = Operations(v2);
        var b = Operations(v3);
        foreach (var cle in a.Keys.Union(b.Keys))
        {
            if (!a.TryGetValue(cle, out var champsV2)) { Exiger(false, $"{prefixe} : flux {cle} : en trop dans la V3"); continue; }
            if (!b.TryGetValue(cle, out var champsV3)) { Exiger(false, $"{prefixe} : flux {cle} : manque a la V3"); continue; }
            var ecarts = new List<string>();
            foreach (var champ in champsV2.Keys.Union(champsV3.Keys))
            {
                if (cle.StartsWith("AFFAIRE 1/TOTAL", StringComparison.Ordinal) && champ == "DATE") continue;   // le jour de la fabrication
                var x = champsV2.GetValueOrDefault(champ);
                var y = champsV3.GetValueOrDefault(champ);
                // L'adresse du greffe du titre n'est pas imprimee (aucun champ ADRESSEGREFFE dans FACT_3_IMP.docx) : RIG v2 la lit dans CODE_GREFFE
                // au code du greffe sous lequel tourne son service (vide pour 9995, l'adresse de 3801 pour les depots de comptes du 04 au 09/11/2026),
                // la V3 a celui de sa base (INFO_GREFFE.CODE_GREFFE). Affichee, non comptee.
                if (cle == "FACTURE 1/TITRE 1" && champ == "ADRESSEGREFFE")
                {
                    if (x != y) Console.WriteLine($"INFO  : {prefixe} : flux {cle} : {champ} non imprime : V2 « {x} », V3 « {y} »");
                    continue;
                }
                if (x != y) ecarts.Add($"{champ} : V2 « {x ?? "(absent)"} », V3 « {y ?? "(absent)"} »");
            }
            Exiger(ecarts.Count == 0, $"{prefixe} : flux {cle} ({champsV2.Count} champs) identique" + (ecarts.Count > 0 ? " -- " + string.Join(" ; ", ecarts) : ""));
        }
    }

    /// <summary>Les champs que la facture imprime, lus au meme endroit dans les deux PDF : l'en-tete, les totaux, le resume de l'affaire, les
    /// mentions et, <paramref name="avecCoupon"/> (maquette en service), le coupon.</summary>
    private static List<(string Champ, string Valeur)> ChampsFacture(List<Mot> mots, bool avecCoupon)
    {
        var champs = new List<(string, string)>();
        var lignes = LignesDe(mots);
        string Ligne(string motif) => lignes.FirstOrDefault(l => Regex.IsMatch(l.Texte, motif)) is { } l ? l.Texte : "(absent)";
        champs.Add(("Titre", Ligne(@"^(Facture|Avoir|Duplicata de la FACTURE|Duplicata de l'AVOIR) N° \S+$")));
        champs.Add(("Date", Ligne(@"^du \d{2}/\d{2}/\d{4}$")));
        champs.Add(("Total HT", Ligne(@"^Total HT:")));
        // Le renvoi « (1) » est en exposant : il n'est pas sur la ligne de base du taux.
        foreach (var (l, i) in lignes.Where(l => Regex.IsMatch(l.Texte, @"^TVA [\d,]+ % :")).Select((l, i) => (l, i)))
            champs.Add(($"TVA {i + 1}", string.Join(" ", l.Mots.Where(w => w.Texte != "(1)").Select(w => w.Texte))));
        champs.Add(("Total débours", Ligne(@"^Total débours non soumis à TVA :")));
        champs.Add(("Total TTC", Ligne(@"^TOTAL TTC :")));
        var debutResume = lignes.FindIndex(l => l.Texte == "Date Libellé Débit Crédit");
        if (debutResume < 0) champs.Add(("Résumé", "(absent)"));
        else
            foreach (var (l, i) in lignes.Skip(debutResume + 1).TakeWhile(l => Regex.IsMatch(l.Texte, @"^\d{2}/\d{2}/\d{4} ")).Select((l, i) => (l, i)))
                champs.Add(($"Résumé {i + 1}", l.Texte));
        foreach (var etiquette in avecCoupon ? (string[])["N° Facture", "N° ePaiement", "Date Facture", "Montant à payer", "Client .", "Correspondant"] : [])
        {
            var l = lignes.FirstOrDefault(x => string.Join(" ", x.Mots.Where(w => w.X >= 400).Select(w => w.Texte)).StartsWith(etiquette, StringComparison.Ordinal));
            champs.Add(($"Coupon {etiquette.TrimEnd('.', ' ')}", l is null ? "(absent)" : string.Join(" ", l.Mots.Where(w => w.X >= 400).Select(w => w.Texte))));
        }
        champs.Add(("Mention des décrets", Ligne(@"^\(\*\) Décrets")));
        champs.Add(("Mention TVA", Ligne(@"^\(1\) TVA acquittée")));
        return champs;
    }

    /// <summary>
    /// « Visualiser » sur les editions FACT_3_IMP de la base V3 que RIG v2 n'a pas produites : MaquettesV3 les offre toutes ; la plus recente
    /// dont la facture est complete dans la base s'ouvre sur le PDF de la V3 ; une facture incomplete (son adresse absente de la copie, par
    /// exemple) s'ouvre sur un motif, comme RIG v2 met alors l'edition en erreur, jamais sur un document faux.
    /// </summary>
    private static async Task VisualiserFactureAsync(SqlConnection v3, string sortie)
    {
        var ids = new List<int>();
        await using (var cmd = new SqlCommand("""
            SELECT de.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS de JOIN rcs.Demande AS d ON d.Id = de.DMNED_ID_DMND
            WHERE de.DMNED_CODE_MAQUETTE = 'FACT_3_IMP' AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL
              AND EXISTS (SELECT 1 FROM v2.FACTURE AS f WHERE f.FACTU_NUM_DEMANDE = d.NumeroDemande)
            ORDER BY de.DMNED_ID_DMNED DESC
            """, v3))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) ids.Add(r.GetInt32(0));
        if (ids.Count == 0) { Exiger(false, "Visualiser : la base V3 n'a aucune edition FACT_3_IMP non produite dont la demande porte une facture"); return; }
        var offertes = await MaquettesV3.FabricablesAsync(v3, ids, CancellationToken.None);
        Exiger(ids.All(offertes.Contains), $"Visualiser : les {ids.Count} editions FACT_3_IMP non produites par RIG v2 sont offertes a l'ouverture (MaquettesV3.FabricablesAsync : {offertes.Count})");
        string? ouverte = null, motif = null;
        foreach (var e in ids)
        {
            var doc = await MaquettesV3.DocumentEditionAsync(v3, e, DateTime.Now, CancellationToken.None);
            if (doc is { Type: "application/pdf", Contenu: { } octets })
            {
                if (ouverte is not null) continue;
                await File.WriteAllBytesAsync(Path.Combine(sortie, $"facture-visualiser-{e.ToString(CultureInfo.InvariantCulture)}-v3.pdf"), octets);
                ouverte = MotsPdf(octets).Any(w => w.Texte == "TTC") ? $"{e} ({doc.Nom})" : null;
            }
            else if (motif is null) motif = $"{e} : « {doc?.Motif ?? "aucun document"} »";
        }
        Exiger(ouverte is not null, $"Visualiser : une edition s'ouvre sur la facture fabriquee par la V3 ({ouverte ?? "aucune"})");
        Exiger(motif is null || !motif.Contains("aucun document", StringComparison.Ordinal),
            $"Visualiser : une edition dont la facture est incomplete s'ouvre sur son motif ({motif ?? "aucune ici"})");
    }
}

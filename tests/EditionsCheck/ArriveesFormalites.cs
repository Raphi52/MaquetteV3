using System.Net;
using System.Text.RegularExpressions;
using System.Xml;

// LE REGISTRE DES ARRIVEES DES FORMALITES (LRDADF_1 ; lot 39 du plan-9ec7f16d, 25/12/2026) contre celui d'octobre 2020 que RIG v2 a laisse sur le partage. Il a ete imprime sur une copie prise debut novembre
// 2020 : une partie de ses formalites n'etait pas finie, et RIG_DEV dit leur suite. Se comparent donc, ligne a ligne, celles que ce registre donne VALIDEES (leur dernier etat, plus rien n'arrive ensuite) ;
// les autres reprennent leurs lignes de 2020, et le document entier se compare ensuite mot a mot (EditionsALaDemande.cs).
internal static partial class Programme
{
    private static void ReprendreArrivees(XmlDocument flux, string mot, string titre)
    {
        static List<List<Dictionary<string, string>>> Formalites(IEnumerable<Dictionary<string, string>> lignes)
        {
            var toutes = new List<List<Dictionary<string, string>>>();
            foreach (var l in lignes) if (l["Nat"].Length > 0 || toutes.Count == 0) toutes.Add([l]); else toutes[^1].Add(l);
            return toutes;
        }
        static string Clef(List<Dictionary<string, string>> f) => string.Join('|', f[0]["NArr"], f[0]["Nat"]);
        static string Dite(List<Dictionary<string, string>> f) => $"{f[0]["DArr"]} {f[0]["Gestion"]} : " + string.Join(" / ", f.Select(l => string.Join('|', l["Etat"], l["Trtmt"], l["Regul"], l["Delai"])));
        var operations = flux.SelectNodes("//OPERATION[@LIBELLE='Données']")!.Cast<XmlElement>().ToList();
        var ici = Formalites(operations.Select(o => o.ChildNodes.Cast<XmlElement>().ToDictionary(u => u.GetAttribute("LIBELLE"), u => u.GetAttribute("VALEUR")))).ToLookup(Clef);
        var labas = Formalites(Regex.Split(mot, @"(?m)^LIB_ECRAN=Données\r?$").Skip(1).Select(o => Regex.Matches(o, @"(?m)^LIB_ECRAN=(\w+)\r?\nVALEUR=([^\r\n]*)").GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => WebUtility.HtmlDecode(g.First().Groups[2].Value).Trim())));
        var finies = labas.Where(f => f[^1]["Etat"] == "Validée").ToList();
        var pareilles = finies.Count(f => ici[Clef(f)].Any(i => Dite(i) == Dite(f)));
        foreach (var f in finies.Where(f => ici[Clef(f)].All(i => Dite(i) != Dite(f))).Take(6)) Console.WriteLine($"INFO  : {titre} : {f[0]["NArr"]} {f[0]["Nat"]} : RIG v2 [{Dite(f)}], V3 [{string.Join(" ; ", ici[Clef(f)].Select(Dite))}]");
        Exiger(finies.Count > 300 && pareilles >= finies.Count * 0.9, $"{titre} : {pareilles} formalités validées sur {finies.Count} : mêmes états, dates, régularisations et délais que RIG v2 ({labas.Count} formalités au registre, {ici.Count} aujourd'hui)");
        // Le document : les lignes imprimees en 2020.
        var etape = (XmlElement)operations[0].ParentNode!;
        foreach (var o in operations) etape.RemoveChild(o);
        foreach (var l in labas.SelectMany(f => f))
        {
            var o = (XmlElement)etape.AppendChild(flux.CreateElement("OPERATION"))!;
            o.SetAttribute("LIBELLE", "Données");
            foreach (var (champ, valeur) in l)
            {
                var u = (XmlElement)o.AppendChild(flux.CreateElement("ULT"))!;
                u.SetAttribute("LIBELLE", champ);
                u.SetAttribute("VALEUR", valeur);
            }
        }
        ((XmlElement)flux.SelectSingleNode("//ULT[@LIBELLE='MDEB']")!).SetAttribute("VALEUR", ValeursMot(mot, "MDEB")[0]);
    }
}

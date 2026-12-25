using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE REGISTRE DES CORRECTIONS INTERNES (CORRINT_1, joint au registre des formalites certifie ; lot 39 du plan-9ec7f16d, 25/12/2026) : ce qu'un geste du greffe a change dans un Kbis sans formalite au
/// registre (une correction, un SIREN recu, une adresse reprise). SOURCE : PROC_ProcessusEdition\processusEditionCORRINT.cs (generationMot, addUlt2, MesModif.SetText).
/// CE QU'IL PREND : les Kbis nouveaux depuis la fin du registre precedent, du plus recent au plus ancien, sauf ceux d'un dossier dont une formalite est dans ce registre, ceux d'un traitement du registre
/// (MDPRC_TYPE_REGISTRE), les agents commerciaux et les EIRL, et les Kbis hors registre. L'ecart est celui que RIG v2 a garde (KBIS_XML_DIFF), sinon il se calcule (Echanges\KbisEcarts.cs).
/// Un Kbis dont le precedent n'a plus son texte dans la base (parti en GED avant la reprise) n'a pas d'ecart a dire.
/// </summary>
internal static partial class FluxEditionsRcs
{
    private const string KbisDuRegistre = """
        SELECT k.KBIS_DATE_GENERATION, k.KBIS_XML_DIFF, d.Id AS IdDossier, d.NumeroGestion, d.Siren, m.DMND_ID_DMND, m.DMND_CODE_PROSS, u.Initiales,
               CASE WHEN k.KBIS_XML_DIFF IS NULL THEN k.KBIS_XML END AS Kbis, p.KBIS_XML AS Precedent
        FROM rcs.RegistreAuthentique AS r JOIN v2.KBIS_XML AS k ON k.KBIS_DATE_GENERATION > r.Du AND k.KBIS_DATE_GENERATION <= r.Au JOIN rcs.Dossier AS d ON d.Id = k.KBIS_ID_DSRCS
        LEFT JOIN v2.DEMANDE AS m ON m.DMND_ID_DMND = k.KBIS_ID_DMND
        OUTER APPLY (SELECT TOP (1) c.Initiales FROM v2.LIGNE_RAPP_GENE AS l JOIN soc.Compte AS c ON c.IdV2 = l.LRPGN_ID_UTLST WHERE l.LRPGN_ID_DMND = m.DMND_ID_DMND ORDER BY l.LRPGN_HEURE_DEBUT_SAISIE DESC, c.Id) AS u
        OUTER APPLY (SELECT TOP (1) x.KBIS_XML FROM v2.KBIS_XML AS x WHERE k.KBIS_XML_DIFF IS NULL AND x.KBIS_ID_DSRCS = k.KBIS_ID_DSRCS AND x.KBIS_ID_KBIS < k.KBIS_ID_KBIS ORDER BY x.KBIS_ID_KBIS DESC) AS p
        WHERE r.Id = @registre AND ISNULL(k.KBIS_HORS_REGISTRE, 0) = 0 AND ISNULL(d.TypeRcs, '') NOT IN ('AC', 'I1', 'I2')
          AND NOT EXISTS (SELECT 1 FROM v2.MODELE_PROCESSUS AS t WHERE t.MDPRC_CODE_PROSS = m.DMND_CODE_PROSS AND t.MDPRC_TYPE_REGISTRE = 'RCS')
          AND NOT EXISTS (SELECT 1 FROM rcs.Action AS a JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre WHERE a.IdDossier = d.Id AND i.IdRegistreAuthentique = r.Id)
        ORDER BY k.KBIS_DATE_GENERATION DESC, k.KBIS_ID_KBIS DESC
        """;

    private static async Task<bool> CorrectionsInternesAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        if (Identifiants(p, ParamRegistre) is not [var registre] || await FluxModelesHtml.LigneAsync(cn, "SELECT Du, Au FROM rcs.RegistreAuthentique WHERE Id = @i", ct, ("@i", registre)) is not { } r) return false;
        flux.Etape("titre", false).Operation("dates").Ult("datemin", Jour(r["Du"])).Ult("datemax", Jour(r["Au"]));
        foreach (var k in await LignesAsync(cn, KbisDuRegistre, ct, ("@registre", registre)))
        {
            string V(string c) => FluxModelesHtml.Texte(k[c]).Trim();
            var changements = Modification.Lire(k["KBIS_XML_DIFF"] as string ?? KbisEcarts.Comparer(k["Precedent"] as string, k["Kbis"] as string));
            if (changements.Count == 0) continue;
            var le = (DateTime)k["KBIS_DATE_GENERATION"]!;
            var par = k["DMND_ID_DMND"] is null ? "" : V("Initiales") is { Length: > 0 } initiales ? initiales : V("DMND_CODE_PROSS");
            var etape = flux.Etape("KbisXml", false);
            etape.Operation("Informations Kbis").Ult("num gestion", V("NumeroGestion")).Ult("infos kbisxml", Jour(le)).Ult("Denomination", await DesignationAsync(cn, null, k["IdDossier"] as int?, null, ct))
                .Ult("Siren", V("Siren") is { Length: 9 } s ? $"{s[..3]} {s[3..6]} {s[6..]}" : "").Ult("utilisateur", $"le {Jour(le)} à {le.ToString("HH:mm", CultureInfo.InvariantCulture)}, {(par.Length > 0 ? $"par {par} : " : "")}|");
            var avant = new Modification("", "", "", "", "", "", "", "");
            foreach (var c in changements)
            {
                var modification = etape.Operation("Modification Kbis");
                if (c.Section != avant.Section) modification.Ult("titre", (avant.Section.Length > 0 ? "||" : "") + c.Section);
                modification.UltEnGras("libelle modification", c.Texte(avant));
                avant = c;
            }
        }
        return true;
    }

    /// <summary>Un changement de KBIS_XML_DIFF (MesModif). <paramref name="Anciens"/>, <paramref name="Nouveaux"/> : les listes des premieres versions de RIG v2.</summary>
    private sealed partial record Modification(string Section, string Libelle, string AncienChamp, string Champ, string AncienneValeur, string NouvelleValeur, string Anciens, string Nouveaux)
    {
        /// <summary>Le texte garde n'est pas toujours du XML (un « &amp; » ou un « &lt; » d'une valeur y est nu) : ses balises se cherchent.</summary>
        public static List<Modification> Lire(string ecarts)
        {
            var lus = new List<Modification>();
            foreach (Match s in SectionLue().Matches(ecarts))
            {
                string? Balise(string nom) => Regex.Match(s.Groups[2].Value, $"<{nom}>(.*?)</{nom}>", RegexOptions.Singleline) is { Success: true } m ? m.Groups[1].Value : null;
                string Une(string nom) => Net(Balise(nom) ?? "");
                var champ = Balise("champ");
                var c = new Modification(Net(s.Groups[1].Value), Une("libelle"), Net(champ ?? Balise("ancienChamp") ?? ""), Net(Balise("nouveauChamp") ?? champ ?? ""), Une("ancienneValeur"), Une("nouvelleValeur"), Balise("ancien") ?? "", Balise("nouveau") ?? "");
                if (c.Section.Length + c.AncienneValeur.Length + c.NouvelleValeur.Length + c.Anciens.Length + c.Nouveaux.Length > 0) lus.Add(c);
            }
            return lus;
        }

        [GeneratedRegex("<section titre=\"(.*?)\">(.*?)</section>", RegexOptions.Singleline)]
        private static partial Regex SectionLue();

        /// <summary>MesModif.toHtml.</summary>
        private static string Net(string v)
        {
            v = v.Trim();
            return (v.StartsWith('-') ? v[1..] : v).Trim().Replace("\r", "", StringComparison.Ordinal).Replace('\n', '|');
        }

        private static string Gras(string v) => v.Replace("(/b)", "</b>", StringComparison.Ordinal).Replace("(b)", "<b>", StringComparison.Ordinal).Replace('\n', '|');

        private static string SansFin(string v) => v.Trim() is var t && t.EndsWith('|') ? t[..^1] : v;

        /// <summary>MesModif.SetText : ce qui s'imprime de ce changement a la suite de <paramref name="avant"/>.</summary>
        public string Texte(Modification avant)
        {
            if (Anciens.Length + Nouveaux.Length > 0)
            {
                var (a, n) = (Gras(SansFin(Anciens)), Gras(SansFin(Nouveaux)));
                return Anciens.Length > 0 && Nouveaux.Length > 0 ? $"|<b>Anciens :</b> |{a}|<b>Nouveaux :</b>|{n}" : Anciens.Length > 0 ? $"|<b>Suppression de :</b> |{a}" : $"|<b>Ajout de :</b>|{n}";
            }
            var t = new StringBuilder();
            var (memeSection, memeLibelle) = (avant.Section == Section, avant.Libelle == Libelle);
            if (memeSection && !memeLibelle) t.Append("|------------------------");
            if (Libelle.Length > 0 && !(memeSection && memeLibelle)) t.Append("|<b>Concernant : </b>").Append(Libelle);
            if (AncienneValeur == NouvelleValeur) return t.ToString();
            var (pose, retire) = (false, false);
            if (Champ.Length + AncienChamp.Length > 0)
            {
                t.Append("|<b>");
                if (Champ is "Representant" or "RepresentantPermanentPM" or "RepresentantPermanentPP" || AncienChamp is "Representant" or "RepresentantPermanentPM" or "RepresentantPermanentPP")
                {
                    (pose, retire) = (AncienChamp.Length == 0, AncienChamp.Length > 0 && Champ.Length == 0);
                    t.Append(pose ? "Affectation " : retire ? "Suppression " : "Modification");
                }
                else
                {
                    (pose, retire) = (AncienneValeur.Length == 0, AncienneValeur.Length > 0 && NouvelleValeur.Length == 0);
                    t.Append(pose ? "Affectation de " + Champ : retire ? "Suppression de " + AncienChamp : AncienChamp != Champ ? $"Modification de {AncienChamp} en {Champ}" : "Modification de " + Champ);
                }
                t.Append("</b>");
                if (retire && AncienneValeur.Length > 0) t.Append(" : ").Append(Gras(AncienneValeur));
                if (pose && NouvelleValeur.Length > 0) t.Append(" : ").Append(Gras(NouvelleValeur));
            }
            if (AncienneValeur.Length > 0 && !retire) t.Append("|ancienne valeur : ").Append(Gras(AncienneValeur));
            if (NouvelleValeur.Length > 0 && !pose) t.Append("|nouvelle valeur : ").Append(Gras(NouvelleValeur));
            return t.ToString();
        }
    }
}

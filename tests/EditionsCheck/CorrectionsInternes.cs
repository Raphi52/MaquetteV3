using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

// LE REGISTRE DES CORRECTIONS INTERNES (CORRINT_1 ; lot 39 du plan-9ec7f16d, 25/12/2026) contre les trois que RIG v2 a laisses sur le partage (EditionsALaDemande.cs les compare mot a mot).
// Leurs Kbis (Grenoble, octobre a decembre 2020) ne sont plus lisibles : RIG_DEV n'a que le numero de ces Kbis en GED. Leurs donnees (« .mot ») disent chaque Kbis et chaque changement IMPRIME : le banc en
// remonte le KBIS_XML_DIFF que RIG v2 avait garde et le rend a la base ; la V3 repart de la base. Le calcul de l'ecart entre deux Kbis, lui, se compare au code de RIG v2 (EchangesCheck --kbis-ecarts).
internal static partial class Programme
{
    private static async Task PoserCorrectionsAsync(SqlConnection cn, int registre, string mot)
    {
        async Task Jouer(string sql, params (string, object)[] p)
        {
            await using var cmd = new SqlCommand(sql, cn);
            foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
            await cmd.ExecuteNonQueryAsync();
        }
        static DateTime Lire(string s, string format) => DateTime.ParseExact(s, format, CultureInfo.InvariantCulture);
        await Jouer("INSERT INTO rcs.RegistreAuthentique (Id, Numero, Du, Au) VALUES (@r, 'banc', @du, @au)", ("@r", registre), ("@du", Lire(ValeursMot(mot, "datemin")[0], "dd/MM/yyyy")), ("@au", Lire(ValeursMot(mot, "datemax")[0], "dd/MM/yyyy").AddDays(1).AddSeconds(-1)));
        var id = 0;
        foreach (var etape in Regex.Split(mot, @"(?m)^(?=\[\d+\]\r?$)").Where(e => e.Contains("LIB_ECRAN=KbisXml", StringComparison.Ordinal)))
        {
            id++;
            var qui = Regex.Match(ValeursMot(etape, "utilisateur")[0], @"^le (\S+) à (\S+),(?: par (.*) :)? ?\|$");
            await Jouer("""
                INSERT INTO rcs.Dossier (Id, TypeRcs, NumeroGestion, Siren) VALUES (@i, 'B1', @n, @s);
                INSERT INTO rcs.InscritMoral (IdDossier, IdInscrit, Denomination) VALUES (@i, @i, @d);
                """, ("@i", id), ("@n", ValeursMot(etape, "num gestion")[0]), ("@s", ValeursMot(etape, "Siren")[0].Replace(" ", "", StringComparison.Ordinal)), ("@d", ValeursMot(etape, "Denomination")[0]));
            if (qui.Groups[3].Success) await Jouer("INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_CODE_PROSS, DMND_ID_UTLST) VALUES (@i, 'banc', @p, 0)", ("@i", id), ("@p", qui.Groups[3].Value));
            // Deux Kbis d'une meme minute gardent l'ordre du document (du plus recent au plus ancien).
            await Jouer("INSERT INTO v2.KBIS_XML (KBIS_ID_KBIS, KBIS_ID_DSRCS, KBIS_DATE_GENERATION, KBIS_XML_DIFF, KBIS_ID_DMND, KBIS_HORS_REGISTRE) VALUES (@i, @i, DATEADD(millisecond, -10 * @i, @le), @x, @d, 0)",
                ("@i", id), ("@le", Lire(qui.Groups[1].Value + " " + qui.Groups[2].Value, "dd/MM/yyyy HH:mm").AddSeconds(30)), ("@x", EcartsImprimes(etape)), ("@d", qui.Groups[3].Success ? id : DBNull.Value));
        }
    }

    /// <summary>Le KBIS_XML_DIFF dont RIG v2 a imprime les lignes [titre] et [libelle modification] de ce Kbis.</summary>
    private static string EcartsImprimes(string etape)
    {
        var (sections, section, libelle) = (new List<string>(), "", "");
        foreach (var operation in Regex.Split(etape, @"(?m)^LIB_ECRAN=Modification Kbis\r?$").Skip(1))
        {
            var titre = ValeursMot(operation, "titre").FirstOrDefault();
            if (titre is not null) (section, libelle) = (titre.TrimStart('|'), "");
            var texte = ValeursMot(operation, "libelle modification")[0];
            var m = Regex.Match(texte, @"^(?<trait>\|-{24})?(?:\|<b>Concernant : </b>(?<libelle>.*?)(?=\|<b>|\|ancienne valeur : |\|nouvelle valeur : |$))?(?:\|<b>(?<geste>Affectation|Suppression|Modification) ?(?:de (?<champ>.*?))?</b>(?: : (?<seule>.*))?)?"
                                       + @"(?:\|ancienne valeur : (?<ancienne>.*?))?(?:\|nouvelle valeur : (?<nouvelle>.*))?$", RegexOptions.Singleline);
            if (!m.Success) throw new InvalidOperationException("changement illisible : " + texte);
            string G(string nom) => m.Groups[nom].Value.Replace("<b>", "(b)", StringComparison.Ordinal).Replace("</b>", "(/b)", StringComparison.Ordinal);
            if (m.Groups["libelle"].Success || m.Groups["trait"].Success) libelle = G("libelle");
            var (geste, champ) = (G("geste"), m.Groups["champ"].Success ? G("champ") : "Representant");
            var (avant, apres) = geste switch { "Affectation" => ("", G("seule")), "Suppression" => (G("seule"), ""), _ => (G("ancienne"), G("nouvelle")) };
            var champs = geste switch { "" => "<champ></champ>", "Modification" => $"<champ>{champ}</champ>", "Affectation" => $"<ancienChamp></ancienChamp><nouveauChamp>{champ}</nouveauChamp>", _ => $"<ancienChamp>{champ}</ancienChamp><nouveauChamp></nouveauChamp>" };
            sections.Add($"<section titre=\"{section}\"><chemin></chemin><libelle>{libelle}</libelle><ancienneValeur>{avant}</ancienneValeur><nouvelleValeur>{apres}</nouvelleValeur>{champs}</section>");
        }
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?><racine>" + string.Concat(sections) + "</racine>";
    }
}

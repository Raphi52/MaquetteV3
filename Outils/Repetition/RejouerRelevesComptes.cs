using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE DEMANDE « GESTION DES COMPTES PC » (GPC) DANS LA V3 et comparer (lot 25 du plan-30d57fd7, 01/01/2027) : chacun de ses documents est relu dans les archives de RIG_DEV,
/// qui dit le compte, la date d'arrete, le tiers payeur, la forme et la lettre ; le meme geste est joue, puis la demande, l'edition et chaque mot du document sont compares.
/// Le compte est ramene a ce jour-la : les ecritures venues depuis sont retirees du jeu.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> RelevesComptesAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        await using var origine = new SqlConnection(Source);
        await origine.OpenAsync();
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'GPC' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var editions = await LireAsync(origine, "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED", ("@d", idDemande));
        if (d is null || editions.Count == 0) { sortie.WriteLine($"GPC {idDemande} : pas une demande validee avec ses documents."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        sortie.WriteLine($"GPC {idDemande}, validee le {jour:dd/MM/yyyy}, {editions.Count} document(s)");

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", await AgentAyantDroitAsync(v3, jeu.Compte, "GPC"));
        var (ecarts, compares) = (0, 0);
        foreach (var e in editions)
        {
            var (libelle, numero) = (T(e, "DMNED_LIBELLE_DOCUMENT"), T(e, "DMNED_NUM_DOCUMENT_EDITION"));
            var detail = libelle.StartsWith("DETAIL", StringComparison.Ordinal);
            // Un releve absent des archives dit encore son compte par son edition : sa demande se rejoue, son texte ne se compare pas.
            var pdf = await FichierGedAsync(origine, "dbo", numero);
            if (pdf is not [(byte)'%', (byte)'P', ..]) pdf = null;
            if (pdf is null && T(e, "DMNED_REFERENCE_DESTINATAIRE").Length == 0) { sortie.WriteLine($"  « {libelle} » : fichier Word, non compare"); continue; }
            using var doc = pdf is null ? null : UglyToad.PdfPig.PdfDocument.Open(pdf);
            var mots = doc?.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text).ToList() ?? [];
            var texte = string.Join(" ", mots);
            var comptes = await LireAsync(v3, "SELECT Id, RTRIM(Abrege) AS Abrege FROM fac.ClientNomme");
            // Un detail nomme ses comptes dans sa premiere colonne (un compte choisi deux fois y est deux fois) ; un releve, dans son edition.
            var choisis = (detail ? mots.Where(m => Regex.IsMatch(m, @"^\d\d(RJ|PR)\d{4}$|^\d{8}$")) : [T(e, "DMNED_REFERENCE_DESTINATAIRE")])
                .Select(a => comptes.Find(c => T(c, "Abrege") == a.Trim())).Where(c => c is not null).Select(c => T(c!, "Id")).ToList();
            if (choisis.Count == 0) { ecarts++; sortie.WriteLine($"  « {libelle} » : son compte n'est pas dans le jeu"); continue; }
            foreach (var id in choisis)
                await ExecuterSqlAsync(v3, """
                    DELETE FROM v FROM fac.Ventilation AS v JOIN fac.Encaissement AS c ON c.Id = v.IdEncaissement WHERE v.IdClient = @c AND c.DateEncaissement >= @j AND NOT EXISTS (SELECT 1 FROM fac.PaiementTresor AS p WHERE p.IdVentilation = v.Id);
                    """, ("@c", int.Parse(id, CultureInfo.InvariantCulture)), ("@j", jour.AddDays(1)));
            var partiel = texte.Contains("Relevé partiel", StringComparison.Ordinal);
            var valeurs = new Dictionary<string, string>(StringComparer.Ordinal) { ["Date d'arrêté"] = jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) };
            if (partiel) valeurs["Un état par tiers payeur"] = "oui";
            if (T(e, "DMNED_CODE_MAQUETTE").Contains("Mini", StringComparison.Ordinal)) valeurs["Synthétique"] = "oui";
            if (texte.Contains("ci-joint votre relevé", StringComparison.Ordinal)) valeurs["Avec lettre d'envoi"] = "oui";
            var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(Id), 0) AS d FROM rcs.Demande")).Single()["d"];
            var geste = detail ? "Imprimer la sélection" : "Visualiser";
            var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_RELCPTEPC"), new GesteEcran(TypeGeste.Agir, [.. choisis.Distinct()], valeurs) { Nom = geste }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var rendu = Regex.Unescape(await reponse.Content.ReadAsStringAsync());
            sortie.WriteLine($"  {geste} {string.Join(", ", valeurs.Select(v => v.Key + " = " + v.Value))} : {(int)reponse.StatusCode} {(rendu.Length > 250 ? rendu[..250] + "…" : rendu)}");
            var neuve = (await LireAsync(v3, "SELECT TOP (1) * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'GPC' ORDER BY DMND_ID_DMND DESC", ("@n", borne))).SingleOrDefault();
            if (!reponse.IsSuccessStatusCode || neuve is null) { sortie.WriteLine($"  GPC {idDemande} : REFUSEE par la V3"); return 1; }
            if (compares++ == 0)
                ecarts += await ComparerTablesAsync(v2, v3, d, neuve, [Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"), Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d", "DSSDM_CODE_SEQUENCEUR"),
                    Meme("AFFAIRE", "AFFRE_ID_AFFRE = (SELECT DMND_ID_AFFRE FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "AFFRE_ID_AFFRE")], jour, sortie);
            var faites = await LireAsync(v3, "SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED", ("@d", neuve["DMND_ID_DMND"]));
            // Un etat par tiers payeur : celui de RIG v2 est celui dont les mots ressemblent le plus.
            var attendus = pdf is null ? [] : MotsDe(pdf, jour);
            Dictionary<string, object?>? faite = null;
            var manque = int.MaxValue;
            foreach (var f in faites)
                if (await FichierGedAsync(v3, "v2", T(f, "DMNED_NUM_DOCUMENT_EDITION")) is { } x && Retirer(attendus, MotsDe(x, DateTime.Today, jour)).Count is var n && n < manque) (faite, manque) = (f, n);
            if (faite is null) { ecarts++; sortie.WriteLine($"  ECART « {libelle} » : la V3 n'a rien range"); continue; }
            foreach (var c in new[] { "DMNED_LIBELLE_DOCUMENT", "DMNED_REFERENCE_DESTINATAIRE", "DMNED_DESIGNATION_DESTINATAIRE", "DMNED_BLOC_ADRESSE_DESTINATAIRE" })
            {
                var (p, q) = (await NormaliserAsync(v2, "dbo", c, e[c], jour), await NormaliserAsync(v3, "v3", c, faite[c], jour));
                if (c == "DMNED_LIBELLE_DOCUMENT") (p, q) = (Chiffres.Replace(p, "9"), Chiffres.Replace(q, "9"));
                if (!string.Equals(p, q, StringComparison.OrdinalIgnoreCase)) ecarts += Compter(sortie, $"EDITION « {libelle} »", c, p, q, e);
            }
            ecarts += await ComparerTexteAsync(v3, libelle, numero, T(faite, "DMNED_NUM_DOCUMENT_EDITION"), jour, sortie, ExcuseDuReleve);
        }
        sortie.WriteLine($"  GPC {idDemande} : {ecarts} ecart(s), {compares} document(s) compare(s)");
        return compares == 0 ? 2 : ecarts == 0 ? 0 : 4;
    }

    /// <summary>Le seul ecart de texte admis : rejoue apres coup, le releve d'un jour passe se dit « arrete au » ; et la premiere facture du releve porte sa reference, que la maquette de RIG v2
    /// n'imprime qu'a partir de la deuxieme (17 demandes relues, 01/01/2027).</summary>
    private static string? ExcuseDuReleve(List<string> perdus, List<string> ajoutes)
    {
        if (perdus.Count > 0) return null;
        var restent = new List<string>(ajoutes);
        var arrete = restent.Contains("arrêté");
        while (arrete && restent.Remove("arrêté")) foreach (var mot in new[] { "Relevé", "partiel", "au", "JOUR" }) restent.Remove(mot);
        var reference = restent.RemoveAll(m => m is "(9F9)" or "(9RJ9)" or "(9JC9)" or "(9OP9)") == 1;
        return restent.Count > 0 ? null : string.Join(" ; ", new[] { arrete ? "« arrêté au » : le relevé est rejoué après son jour" : "", reference ? "la référence de la première facture, que RIG v2 n'imprime pas" : "" }.Where(x => x.Length > 0));
    }
}

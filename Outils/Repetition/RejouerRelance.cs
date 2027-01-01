using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE RELANCE DE FACTURE IMPAYEE (FIMP, « Frais de relance de la facture N° … ») DANS LA V3 et comparer (lot 25 du plan-30d57fd7, 01/01/2027).
/// La facture est remise au niveau d'avant la relance (son historique, ses frais de ce niveau et les reglements de son affaire sont retires du jeu), puis « Lettres de relance » est
/// jouee. COMPARES : la demande des frais, son affaire, sa facture, ses articles, sa ligne d'edition, l'historique, et les documents de la facture sous la demande de la campagne.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> RelanceAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'FIMP' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var frais = d is null ? [] : await LireAsync(v2, "SELECT FACTU_NUMERO_FACTURE AS f, ARTUT_COMMENTAIRE AS c FROM dbo.FACTURE JOIN dbo.ARTICLE_UTILISE ON ARTUT_NUM_DEMANDE = FACTU_NUM_DEMANDE WHERE FACTU_NUM_DEMANDE = @n AND ARTUT_COMMENTAIRE LIKE 'Frais de relance%'", ("@n", d["DMND_NUM_DEMANDE"]));
        if (d is null || frais.Count == 0 || Regex.Match(T(frais[0], "c"), @"^Frais de relance (\d) - facture (\S+)$") is not { Success: true } m)
        {
            sortie.WriteLine($"FIMP {idDemande} : pas une relance avec ses frais dans la copie.");
            return 2;
        }
        var (niveau, origine, factureFrais) = (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value, T(frais[0], "f"));
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        if ((await LireAsync(v3, "SELECT NumeroFacture FROM fac.Facture WHERE NumeroFacture = @f", ("@f", origine))).Count == 0) { sortie.WriteLine($"FIMP {idDemande} : le jeu n'a pas la facture {origine}."); return 2; }
        // L'etat d'avant la relance : le niveau, l'historique et les frais de ce niveau, les reglements venus depuis.
        await ExecuterSqlAsync(v3, """
            UPDATE fac.Facture SET NiveauRelance = @avant WHERE NumeroFacture = @f;
            DELETE FROM fac.RelanceFacture WHERE NumeroFacture = @f AND Niveau > @avant;
            UPDATE fac.LigneFacture SET Commentaire = CONCAT('Rejoue : ', Commentaire) WHERE Commentaire = CONCAT('Frais de relance ', @avant + 1, ' - facture ', @f);
            DELETE FROM v FROM fac.Ventilation AS v WHERE v.IdAffaire = @a AND NOT EXISTS (SELECT 1 FROM fac.PaiementTresor AS p WHERE p.IdVentilation = v.Id);
            """, ("@avant", niveau - 1), ("@f", origine), ("@a", d["DMND_ID_AFFRE"]));
        // fix-ok: cause mesuree (01/01/2027, 26-020557 refusee « n'est plus impayee ») : les avoirs faits apres la relance soldaient la facture. Les factures de l'affaire nees avec ces
        // frais ou apres sont detachees de l'affaire le temps du geste, puis rattachees.
        var apresLaRelance = await LireAsync(v3, """
            SELECT DISTINCT x.Id AS id FROM rcs.Demande AS x JOIN fac.Facture AS f ON f.NumeroDemande = x.NumeroDemande
            WHERE x.IdAffaire = @a AND f.NumeroFacture <> @f AND f.DateFacture >= (SELECT g.DateFacture FROM fac.Facture AS g WHERE g.NumeroFacture = @x)
            """, ("@a", d["DMND_ID_AFFRE"]), ("@f", origine), ("@x", factureFrais));
        var detachees = string.Join(",", apresLaRelance.Select(x => Convert.ToInt32(x["id"], CultureInfo.InvariantCulture)));
        if (detachees.Length > 0) await ExecuterSqlAsync(v3, $"UPDATE rcs.Demande SET IdAffaire = NULL WHERE Id IN ({detachees})");
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", await AgentAyantDroitAsync(v3, jeu.Compte, "FIMP"));
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM {DEMANDE}")).Single()["d"];
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_FIMP"), new GesteEcran(TypeGeste.Agir, [origine], new Dictionary<string, string>()) { Nom = "Lettres de relance" },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (detachees.Length > 0) await ExecuterSqlAsync(v3, $"UPDATE rcs.Demande SET IdAffaire = @a WHERE Id IN ({detachees})", ("@a", d["DMND_ID_AFFRE"]));
        var texte = Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"FIMP {idDemande} (« {T(d, "DMND_NOM")} », niveau {niveau}, validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 500 ? texte[..500] + "…" : texte));
        var neuves = await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'FIMP' ORDER BY DMND_ID_DMND", ("@n", borne));
        var (campagne, neuve) = (neuves.Find(x => T(x, "DMND_NOM").Length == 0), neuves.Find(x => T(x, "DMND_NOM").StartsWith("Frais", StringComparison.Ordinal)));
        if (!reponse.IsSuccessStatusCode || campagne is null || neuve is null) { sortie.WriteLine($"  FIMP {idDemande} : REFUSEE par la V3"); return 1; }

        _excuserAffaire = (colonne, p, q, _) => colonne switch
        {
            "FACTU_EDITEE" when p == "1" => "posee par la premiere impression de la facture (Facture.cs:848-871), pas par la validation",
            "FACTU_CLIEN_SIREN" or "FACTU_CLIEN_TVA_INTRA" or "FACTU_CLIEN_SIRET" when p.Length == 0 && jour < new DateTime(2026, 11, 26) => "RIG v2 les reprend du client depuis le 26/11/2026",
            "LGEDT_ETAT_EDT" or "LGEDT_ETAT_TRS" or "LGEDT_ETAT" or "LGEDT_IMP_BAC" or "LGEDT_EST_PDF" => "posee a l'impression de la facture de frais, apres la validation",
            _ => null,
        };
        int ecarts;
        try
        {
            ecarts = await ComparerTablesAsync(v2, v3, d, neuve,
            [
                Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"), Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d", "DSSDM_CODE_SEQUENCEUR"),
                Meme("AFFAIRE", "AFFRE_ID_AFFRE = (SELECT DMND_ID_AFFRE FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "AFFRE_ID_AFFRE"),
                Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"), Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE"),
                Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_CODE_MODELE_DOC"),
            ], jour, sortie);
            // L'historique et la campagne : RIG v2 les a effaces pour les relances annulees avant le 01/11/2026 ; ce qui reste se compare.
            var histoire = await LireAsync(v2, "SELECT FRLFA_NIVEAU, FRLFA_ETAT, FRLFA_MODE_ENVOI, FRLFA_DESTINATAIRE_SUBSTITUE, FRLFA_CIVILITE_DESTINATAIRE, FRLFA_NOM_DESTINATAIRE, FRLFA_PRENOM_DESTINATAIRE, FRLFA_EMAIL_DESTINATAIRE, FRLFA_FACTURE_AVOIR FROM dbo.FIMP_RELANCE_FACTURE WHERE FRLFA_NUMERO_FACTURE = @f AND FRLFA_NIVEAU = @n AND FRLFA_FACTURE_FRAIS = @x",
                ("@f", origine), ("@n", niveau), ("@x", factureFrais));
            var ecrite = await LireAsync(v3, $"SELECT FRLFA_NIVEAU, FRLFA_ETAT, FRLFA_MODE_ENVOI, FRLFA_DESTINATAIRE_SUBSTITUE, FRLFA_CIVILITE_DESTINATAIRE, FRLFA_NOM_DESTINATAIRE, FRLFA_PRENOM_DESTINATAIRE, FRLFA_EMAIL_DESTINATAIRE, FRLFA_FACTURE_AVOIR FROM {Cote("FIMP_RELANCE_FACTURE")} WHERE FRLFA_NUMERO_FACTURE = @f AND FRLFA_NIVEAU = @n", ("@f", origine), ("@n", niveau));
            if (ecrite.Count != 1) { ecarts++; sortie.WriteLine($"  ECART FIMP_RELANCE_FACTURE : {ecrite.Count} ligne(s) en V3, 1 attendue"); }
            else if (histoire.Count == 0) sortie.WriteLine("  FIMP_RELANCE_FACTURE : la relance de RIG v2 a ete effacee depuis, la V3 a la sienne");
            else
            {
                foreach (var c in histoire[0].Keys)
                {
                    var (p, q) = (await NormaliserAsync(v2, "dbo", c, histoire[0][c], jour), await NormaliserAsync(v3, "v3", c, ecrite[0][c], DateTime.Today));
                    if (p == q) continue;
                    if (c is "FRLFA_ETAT" or "FRLFA_FACTURE_AVOIR" && T(histoire[0], "FRLFA_ETAT") == "N") sortie.WriteLine($"  EXCUSE FIMP_RELANCE_FACTURE.{c} : relance annulee depuis par un agent");
                    else if (c is "FRLFA_MODE_ENVOI" && (p, q) is ("C", "P")) sortie.WriteLine($"  EXCUSE FIMP_RELANCE_FACTURE.{c} : V2 « C » (courriel), V3 « P » (papier) : l'envoi par courriel n'est pas repris, ecart nomme");
                    else if (c is "FRLFA_EMAIL_DESTINATAIRE" && T(histoire[0], "FRLFA_MODE_ENVOI") == "C" && q.Length == 0) sortie.WriteLine($"  EXCUSE FIMP_RELANCE_FACTURE.{c} : l'envoi par courriel n'est pas repris, ecart nomme");
                    else ecarts += Compter(sortie, "FIMP_RELANCE_FACTURE", c, p, q, histoire[0]);
                }
                sortie.WriteLine("  FIMP_RELANCE_FACTURE : 1 ligne comparee");
            }
            ecarts += await ComparerDocumentsRelanceAsync(v2, v3, origine, factureFrais, campagne["DMND_ID_DMND"], jour, sortie);
        }
        finally { _excuserAffaire = null; }
        sortie.WriteLine($"  FIMP {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>La lettre, la facture impayee et les frais de la facture relancee, sous la demande de la campagne : celle de RIG v2 est celle qui imprime ces frais.</summary>
    private static async Task<int> ComparerDocumentsRelanceAsync(Microsoft.Data.SqlClient.SqlConnection v2, Microsoft.Data.SqlClient.SqlConnection v3, string origine, string frais, object? campagne, DateTime jour, TextWriter sortie)
    {
        var mere = (await LireAsync(v2, "SELECT TOP (1) DMNED_ID_DMND AS m, DMNED_LIBELLE_DOCUMENT AS l FROM dbo.DEMANDE_EDITION WHERE DMNED_NUM_GROUPE = 'RelanceFacture' AND DMNED_LES_NUMEROS = @x ORDER BY DMNED_ID_DMNED", ("@x", origine + " " + frais))).FirstOrDefault();
        if (mere is null) { sortie.WriteLine("  DOCUMENTS : aucune lettre de RIG v2 n'annonce ces frais (campagne interrompue), rien a comparer"); return 0; }
        const string choix = "* FROM {0}.DEMANDE_EDITION WHERE DMNED_ID_DMND = @m AND (DMNED_LES_NUMEROS = @f OR DMNED_LES_NUMEROS LIKE @f + ' %') ORDER BY DMNED_ID_DMNED";
        var avant = await LireAsync(v2, "SELECT " + string.Format(CultureInfo.InvariantCulture, choix, "dbo"), ("@m", mere["m"]), ("@f", origine));
        var apres = await LireAsync(v3, "SELECT " + string.Format(CultureInfo.InvariantCulture, choix, "v2"), ("@m", campagne), ("@f", origine));
        if (T(avant[0], "DMNED_LIBELLE_DOCUMENT").StartsWith("Relance facture", StringComparison.Ordinal))
        {
            sortie.WriteLine($"  EXCUSE DOCUMENTS : la lettre du {jour:dd/MM/yyyy} est d'une version d'essai (« Relance facture … »), remplacee le 31/10/2026 par « Lettre de 1re relance … »");
            return 0;
        }
        if (avant.Count != apres.Count) { sortie.WriteLine($"  ECART DOCUMENTS : {avant.Count} en V2 ({string.Join(" ; ", avant.Select(e => T(e, "DMNED_LIBELLE_DOCUMENT")))}), {apres.Count} en V3 ({string.Join(" ; ", apres.Select(e => T(e, "DMNED_LIBELLE_DOCUMENT")))})"); return 1; }
        for (var i = 0; i < avant.Count; i++) await ComparerTexteAsync(v3, T(avant[i], "DMNED_LIBELLE_DOCUMENT"), T(avant[i], "DMNED_NUM_DOCUMENT_EDITION"), T(apres[i], "DMNED_NUM_DOCUMENT_EDITION"), jour, sortie);
        var ecarts = 0;
        for (var i = 0; i < avant.Count; i++)
            foreach (var c in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !c.Contains("_ID_", StringComparison.Ordinal) && !HorsDuGeste.Any(h => c.Contains(h, StringComparison.OrdinalIgnoreCase)) && !ApresLaSignature.Any(h => c.Contains(h, StringComparison.Ordinal))))
            {
                var (p, q) = (await NormaliserAsync(v2, "dbo", c, avant[i][c], jour), await NormaliserAsync(v3, "v3", c, apres[i][c], DateTime.Today));
                if (c is "DMNED_LIBELLE_DOCUMENT" or "DMNED_LES_NUMEROS") (p, q) = (Regex.Replace(p, @"(V9-|V3-)?\d\d?-\d+", "N"), Regex.Replace(q, @"(V9-|V3-)?\d\d?-\d+", "N"));
                if (string.Equals(p, q, StringComparison.OrdinalIgnoreCase)) continue;
                if (avant[i][c] is DateTime) continue;
                ecarts += Compter(sortie, $"DOCUMENT[{i + 1}]", c, p, q, avant[i]);
            }
        sortie.WriteLine($"  DOCUMENTS : {avant.Count} compare(s) ({string.Join(" ; ", avant.Select(e => T(e, "DMNED_LIBELLE_DOCUMENT")))})");
        return ecarts;
    }
}

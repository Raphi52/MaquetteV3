using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// LES GESTES RARES DE CORRECTION REJOUES (lot 10 du plan-30d57fd7, 31/12/2026) : XLIENPC et XLIENPR (une affaire et sa procedure), CSDA (un depot et sa societe), XXEXE (un depot et son exercice), XAFFPR
/// (une affaire de prevention corrigee). L'objet est remis dans la V3 a ce qu'il etait avant (le lien retire, l'ancien dossier, un autre exercice), le geste rejoue par la route de l'ecran, puis l'objet et la
/// demande compares a RIG v2. CE QUE LA DEMANDE NE DIT PAS : XXEXE ne nomme pas le depot (le plus recent depot de comptes du dossier est pris), XAFFPR ne dit pas ce que l'agent a change (un texte neutre est
/// saisi) : pour ces deux-la, le rejeu prouve la demande et le mecanisme, pas la saisie d'origine.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> GesteRareAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_ETAT_DEMANDE = 'V' AND DMND_CODE_PROSS IN ('XLIENPC', 'XLIENPR', 'CSDA', 'XXEXE', 'XAFFPR')", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"{idDemande} : pas un geste rare valide."); return 2; }
        var code = T(d, "DMND_CODE_PROSS");
        int Non(string pourquoi) { sortie.WriteLine($"{code} {idDemande} : non rejouee, {pourquoi}"); return 2; }

        string ecran, id, controle;
        object cle;
        string? attendu;
        var valeurs = new Dictionary<string, string>();
        if (code is "CSDA" or "XXEXE")
        {
            (ecran, valeurs[GesteEcran.Cle("Correction", "Motif")]) = ("PROC_XLIENPC", "Rejeu");
            var depot = code == "CSDA"
                ? (await LireAsync(v2, "SELECT TOP (1) p.*, a.ACTRC_ID_ACTRC AS action FROM dbo.DEPOT_RCS AS p JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_DPTRC = p.DPTRC_ID_DPTRC WHERE p.DPTRC_NUM_DEPOT = @n", ("@n", T(d, "DMND_LES_NUMEROS").TrimStart('-')))).SingleOrDefault()
                : (await LireAsync(v2, "SELECT TOP (1) p.*, a.ACTRC_ID_ACTRC AS action FROM dbo.DEPOT_RCS AS p JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_DPTRC = p.DPTRC_ID_DPTRC WHERE a.ACTRC_ID_DSRCS = @s AND p.DPTRC_ID_EXRCC IS NOT NULL ORDER BY p.DPTRC_ID_DPTRC DESC", ("@s", d["DMND_ID_DSRCS"]))).SingleOrDefault();
            if (depot is null) return Non("le depot n'existe plus dans RIG v2");
            if ((await LireAsync(v3, "SELECT 1 AS n FROM rcs.Depot WHERE Id = @i", ("@i", depot["DPTRC_ID_DPTRC"]))).Count == 0) return Non($"le depot {T(depot, "DPTRC_NUM_DEPOT")} n'est pas dans le jeu");
            (id, cle) = ($"DEP{depot["DPTRC_ID_DPTRC"]}", depot["DPTRC_ID_DPTRC"]!);
            if (code == "CSDA")
            {
                var route = Regex.Match(T(d, "DMND_NOM"), @"du dossier (\S+) vers le dossier (\S+)");
                var (depart, arrivee) = (route.Groups[1].Value, route.Groups[2].Value);
                if ((await LireAsync(v3, "SELECT 1 AS n FROM rcs.Dossier WHERE NumeroGestion = @n", ("@n", arrivee))).Count == 0) return Non($"le dossier {arrivee} n'est pas dans le jeu");
                await CopierLigneAsync(v3, "rcs.Dossier", "NumeroGestion", arrivee, depart);
                await ExecuterSqlAsync(v3, """
                    UPDATE a SET IdDossier = s.Id FROM rcs.Action AS a CROSS JOIN rcs.Dossier AS s WHERE a.Id = @a AND s.NumeroGestion = @n;
                    UPDATE x SET IdDossier = s.Id FROM rcs.Exercice AS x JOIN rcs.Depot AS p ON p.IdExercice = x.Id CROSS JOIN rcs.Dossier AS s WHERE p.Id = @p AND s.NumeroGestion = @n;
                    """, ("@a", depot["action"]), ("@n", depart), ("@p", cle));
                valeurs[GesteEcran.Cle("Correction", "Dossier du dépôt")] = arrivee;
                controle = "SELECT CONCAT(s.NumeroGestion, '|', ISNULL((SELECT xs.NumeroGestion FROM rcs.Exercice AS x JOIN rcs.Dossier AS xs ON xs.Id = x.IdDossier WHERE x.Id = p.IdExercice), s.NumeroGestion)) AS v FROM rcs.Depot AS p JOIN rcs.Action AS a ON a.IdDepot = p.Id JOIN rcs.Dossier AS s ON s.Id = a.IdDossier WHERE p.Id = @c";
                attendu = $"{arrivee}|{arrivee}";
            }
            else
            {
                var exercice = (await LireAsync(v2, "SELECT EXRCC_DATE_CLOTURE AS j FROM dbo.EXERCICE WHERE EXRCC_ID_EXRCC = @x", ("@x", depot["DPTRC_ID_EXRCC"]))).Single()["j"];
                var autre = (await LireAsync(v3, "SELECT TOP (1) x.Id AS i FROM rcs.Exercice AS x JOIN rcs.Exercice AS b ON b.IdDossier = x.IdDossier WHERE b.Id = @x AND x.Id <> b.Id AND x.DateCloture <> b.DateCloture ORDER BY x.DateCloture DESC", ("@x", depot["DPTRC_ID_EXRCC"]))).SingleOrDefault();
                if (exercice is not DateTime cloture) return Non("l'exercice n'a pas de cloture");
                // Le mauvais exercice d'origine n'est dit nulle part : un autre du dossier, sinon une copie du bon, close un an plus tot.
                var mauvais = autre?["i"] ?? await CopierLigneAsync(v3, "rcs.Exercice", "Id", depot["DPTRC_ID_EXRCC"], new() { ["DateCloture"] = cloture.AddYears(-1), ["IdV2"] = null, ["TableV2"] = null });
                await ExecuterSqlAsync(v3, "UPDATE rcs.Depot SET IdExercice = @x WHERE Id = @p", ("@x", mauvais), ("@p", cle));
                valeurs[GesteEcran.Cle("Correction", "Exercice du dépôt")] = cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                (controle, attendu) = ("SELECT CONVERT(varchar(12), IdExercice) AS v FROM rcs.Depot WHERE Id = @c", T(depot, "DPTRC_ID_EXRCC"));
            }
        }
        else
        {
            var i = (await LireAsync(v2, """
                SELECT i.INSTN_ID_INSTN AS i, i.INSTN_ID_PRCLL AS pc, i.INSTN_ID_PREVE AS pr, p.PRCLL_NUM_PC AS npc, v.PREVE_NUM_PRV AS npr FROM dbo.DOSSIER_DEMANDE AS o JOIN dbo.INSTANCE AS i ON i.INSTN_ID_INSTN = o.DSSDM_VALEUR_SEQUENCEUR
                LEFT JOIN dbo.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL LEFT JOIN dbo.PREVENTION AS v ON v.PREVE_ID_PREVE = i.INSTN_ID_PREVE WHERE o.DSSDM_ID_DMND = @d AND o.DSSDM_CODE_SEQUENCEUR = '2J'
                """, ("@d", idDemande))).SingleOrDefault();
            if (i is null || (await LireAsync(v3, "SELECT 1 AS n FROM pcol.Instance WHERE Id = @i", ("@i", i["i"]))).Count == 0) return Non("l'affaire n'est pas dans le jeu");
            cle = i["i"]!;
            await ExecuterSqlAsync(v3, "UPDATE rcs.Demande SET EstEnCours = 0, Etat = CASE WHEN Etat IN ('W', 'I', 'N') THEN 'V' ELSE Etat END WHERE Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE IdInstance = @i)", ("@i", cle));
            if (code == "XAFFPR")
            {
                (ecran, id, attendu) = ("PROC_XAFF", $"{cle}", $"Rejeu {idDemande}");
                valeurs[GesteEcran.Cle("Corriger l'instance", "Texte sur l'acte introductif")] = attendu;
                controle = "SELECT TexteActe AS v FROM pcol.Instance WHERE Id = @c";
            }
            else
            {
                var (lien, numero, colonne) = code == "XLIENPC" ? (i["pc"], T(i, "npc"), "IdProcedure") : (i["pr"], T(i, "npr"), "IdPrevention");
                if (lien is null) return Non("l'affaire n'a plus de lien dans RIG v2 : lien retire, ou change depuis");
                await ExecuterSqlAsync(v3, $"UPDATE pcol.Instance SET {colonne} = NULL WHERE Id = @i", ("@i", cle));
                (ecran, id, attendu, controle) = ("PROC_XLIENPC", $"LIE{cle}", $"{lien}", $"SELECT CONVERT(varchar(12), {colonne}) AS v FROM pcol.Instance WHERE Id = @c");
                valeurs[GesteEcran.Cle("Correction", "Motif")] = "Rejeu";
                valeurs[GesteEcran.Cle("Correction", "Procédure ou prévention")] = numero;
            }
        }

        var borne = (await LireAsync(v3, "SELECT MAX(DMND_ID_DMND) AS d FROM {DEMANDE}")).Single()["d"];
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, ecran), new GesteEcran(ecran == "PROC_XAFF" ? TypeGeste.Enregistrer : TypeGeste.Confirmer, [id], valeurs) { Nom = ecran == "PROC_XAFF" ? null : "Confirmer" },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        sortie.WriteLine($"{code} {idDemande} ({id}) : {(int)reponse.StatusCode} {Regex.Unescape(await reponse.Content.ReadAsStringAsync())}");
        if (!reponse.IsSuccessStatusCode) return 1;

        var ecarts = 0;
        void Comparer(string quoi, string v2Dit, string v3Dit) { if (v2Dit != v3Dit) { ecarts++; sortie.WriteLine($"  ECART {quoi} : V2 « {v2Dit} », V3 « {v3Dit} »"); } }
        Comparer("objet", attendu ?? "", T((await LireAsync(v3, controle, ("@c", cle))).Single(), "v"));
        var neuve = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @b", ("@b", borne))).Single();
        foreach (var colonne in new[] { "DMND_CODE_PROSS", "DMND_ETAT_DEMANDE", "DMND_NOM", "DMND_NUM_INDICATIF", "DMND_LES_NUMEROS", "DMND_ID_DSRCS", "DMND_ID_CTGR", "DMND_EN_COURS", "DMND_ID_ACTRC" }) Comparer(colonne, T(d, colonne).Trim(), T(neuve, colonne).Trim());
        const string objets = "SELECT DSSDM_CODE_SEQUENCEUR AS s, DSSDM_VALEUR_SEQUENCEUR AS v FROM {0} WHERE DSSDM_ID_DMND = @d ORDER BY 1, 2";
        static string Dire(IEnumerable<Dictionary<string, object?>> lignes) => string.Join(" ", lignes.Select(l => $"{T(l, "s").Trim()}={T(l, "v")}"));
        // La V3 range le dossier de la demande et ses autres objets dans la meme table (rcs.DemandeObjet) : pour CSDA et XXEXE, DMND_ID_DSRCS et DMND_ID_ACTRC l'ont deja compare.
        if (code is not ("CSDA" or "XXEXE")) Comparer("DOSSIER_DEMANDE", Dire(await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, objets, "dbo.DOSSIER_DEMANDE"), ("@d", idDemande))),
            Dire(await LireAsync(v3, objets.Replace("{0}", "{DOSSIER_DEMANDE}", StringComparison.Ordinal), ("@d", neuve["DMND_ID_DMND"]))));
        sortie.WriteLine($"  {code} {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>Une ligne de <paramref name="table"/> copiee sous un autre numero, s'il manque : l'ancien dossier d'un depot deplace n'est pas toujours du jeu.</summary>
    private static async Task CopierLigneAsync(SqlConnection cn, string table, string colonne, string modele, string neuf)
    {
        var colonnes = string.Join(", ", (await LireAsync(cn, "SELECT QUOTENAME(name) AS n FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_identity = 0 AND is_computed = 0 AND generated_always_type = 0 AND name NOT IN (@c, 'Id', 'IdV2', 'TableV2')", ("@t", table), ("@c", colonne))).Select(l => T(l, "n")));
        await ExecuterSqlAsync(cn, $"INSERT INTO {table} ({colonne}, {colonnes}) SELECT TOP (1) @neuf, {colonnes} FROM {table} WHERE {colonne} = @modele AND NOT EXISTS (SELECT 1 FROM {table} WHERE {colonne} = @neuf)", ("@neuf", neuf), ("@modele", modele));
    }
}

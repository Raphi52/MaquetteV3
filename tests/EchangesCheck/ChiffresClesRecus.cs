using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES CHIFFRES CLÉS REÇUS D'INFOGREFFE (ChiffresClesRecus.cs, lot 6 du plan-30d57fd7) contre RIG v2 : le fichier entier du 17/02/2026, tous greffes, découpé et comparé flux à flux ; puis tous les
/// bilans du greffe 3801 dont RIG v2 garde le contenu, intégrés sur l'état du registre à leur date (les dépôts postérieurs retirés, l'exercice sans ses chiffres si c'était la première saisie).
/// </summary>
internal static partial class BancDemat
{
    public static async Task ChiffresClesAsync(string racine, Action<bool, string> exiger)
    {
        if (!await ChoisirSourceAsync()) { Console.WriteLine("Chiffres clés réels : non joués, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        await using var commune = await BaseJetable.CreerAsync("ChiffresEdi");
        await using var greffe = await BaseJetable.CreerAsync("ChiffresGreffe");
        var (cxEdi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Jouer(cn, "ALTER TABLE rcs.Depot NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.ActeDepose NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Dossier NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Exercice NOCHECK CONSTRAINT ALL;");
        await using var edi = new SqlConnection(cxEdi);
        await edi.OpenAsync();
        await using var bg = new SqlConnection(cn);
        await bg.OpenAsync();
        static XElement Xml(object? x) => XDocument.Parse(Encoding.UTF8.GetString((byte[])x!).TrimStart('\uFEFF')).Root!;

        // 1. Le fichier entier.
        var entier = (await Lignes(EdiDev, "SELECT TOP (1) FICENT_ID_FICENT i, FICENT_NOM_FICHIER n, FICENT_FICHIER x FROM dbo.FICHIER_ENTRANT WHERE FICENT_CODE_EDI = 'CHIFFRES_CLES' AND FICENT_FICHIER IS NOT NULL ORDER BY FICENT_ID_FICENT DESC")).Single();
        var v2 = await Lignes(EdiDev, $"SELECT RTRIM(FLUENT_CODE_GREFFE) g, FLUENT_REFERENCE r, FLUENT_FLUX x FROM dbo.FLUX_ENTRANT WHERE FLUENT_ID_FICENT = {entier["i"]} ORDER BY FLUENT_ID_FLUENT");
        var greffes = v2.Select(l => (string)l["g"]!).Distinct().ToList();
        var (pris, messages) = await ChiffresClesRecus.RecevoirAsync(edi, (string)entier["n"]!, (byte[])entier["x"]!, null, greffes, DateTime.Now, default);
        var v3 = await Lignes(cxEdi, "SELECT CodeGreffe g, Reference r, Flux x FROM edi.FluxEntrant ORDER BY Id");
        static string Avant(object? r) => string.Join(";", ((string?)r ?? "").Split(';').TakeWhile(p => !new[] { "NumDepot=", "Correction=", "AnnuleRemplace=", "IdDossierRcs=" }.Any(p.StartsWith)));
        // RIG v2 lit le fichier comme de l'UTF-8 : ses lettres accentuées sont perdues (« ? » dans un losange). La V3 les garde.
        static string Lisible(string t) => string.Concat(t.Select(c => c is '\uFFFD' or '?' or > '\u007F' ? '#' : c));
        var ecarts = new List<string>();
        for (var i = 0; i < Math.Min(v2.Count, v3.Count); i++)
        {
            var (a, b) = ($"{v2[i]["g"]}|{Avant(v2[i]["r"])}|{(v2[i]["x"] is null ? "" : Aplati(Xml(v2[i]["x"])))}", $"{v3[i]["g"]}|{Avant(v3[i]["r"])}|{(v2[i]["x"] is null ? "" : Aplati(Xml(v3[i]["x"])))}");
            if (Lisible(a) != Lisible(b)) ecarts.Add(Difference(a, b));
        }
        foreach (var e in ecarts.Take(5)) Console.WriteLine("    " + e);
        exiger(pris && v2.Count == v3.Count && ecarts.Count == 0, $"fichier entier d'Infogreffe ({((byte[])entier["x"]!).Length} octets, {greffes.Count} greffes) : {v3.Count} bilans, {v2.Count - ecarts.Count}/{v2.Count} identiques à RIG v2 {string.Join(" ; ", messages.Take(2))}");
        exiger(!(await ChiffresClesRecus.RecevoirAsync(edi, "encore", (byte[])entier["x"]!, null, greffes, DateTime.Now, default)).Pris, "le même fichier une seconde fois : refusé");

        // 2. L'intégration de tous les bilans gardés du greffe, dans leur ordre.
        await Jouer(cxEdi, "DELETE FROM edi.FluxEntrant; DELETE FROM edi.FichierEntrant;");
        var flux = await Lignes(EdiDev, "SELECT FLUENT_ID_FLUENT i, FLUENT_ETAT e, FLUENT_REFERENCE r, FLUENT_ERREUR er, FLUENT_FLUX x, FLUENT_DATE_RIG le FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'CHIFFRES_CLES' AND FLUENT_CODE_GREFFE = '3801' AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT IN (0, 2, 7) ORDER BY FLUENT_ID_FLUENT");
        string Liste(IEnumerable<string?> v) => string.Join(",", v.Where(s => s is { Length: > 0 }).Select(s => $"'{s!.Replace("'", "''")}'").Distinct().Append("''"));
        var gestions = Liste(flux.Select(f => new ParametresV2((string?)f["r"]).Lire("NumGestion")));
        var sirens = Liste(flux.Select(f => new ParametresV2((string?)f["r"]).Lire("Siren")));
        async Task Charger(string v2, string filtre)
        {
            var carte = ModeleNeuf.DeV2(v2)!;
            var montants = v2 == "EXERCICE" ? string.Concat(new[] { "TotalActif", "ChiffreAffaires", "Resultat", "CapitauxPropres", "AutresFondsPropres", "CapitalSocial" }.Select(c => $", CAST({c} AS decimal(19, 2)) AS {c}")) + ", DureeBilan, Monnaie, NombreSalaries" : null;
            await VerserAsync(cn, carte.Cible, $"SELECT {(montants is null ? "*" : string.Join(", ", carte.NomsV3.Values) + montants)} FROM ({carte.SourceV2}) s WHERE s.{filtre}");
        }
        var dossiers = $"SELECT DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS WHERE DSSRC_NUM_GESTION IN ({gestions}) OR DSSRC_SIREN IN ({sirens})";
        await Jouer(cn, "DELETE FROM rcs.CategorieDepot");
        await VerserAsync(cn, "rcs.CategorieDepot", $"SELECT * FROM ({ModeleNeuf.DeV2("CATEGORIE_DEPOT")!.SourceV2}) s");
        await Charger("DOSSIER_RCS", $"Id IN ({dossiers})");
        await Charger("EXERCICE", $"IdDossier IN ({dossiers})");
        var exos = $"SELECT EXRCC_ID_EXRCC FROM dbo.EXERCICE WHERE EXRCC_ID_DSRCS IN ({dossiers})";
        await Charger("DEPOT_RCS", $"IdExercice IN ({exos})");
        await Charger("ACTE_DEPOSE", $"IdDepot IN (SELECT DPTRC_ID_DPTRC FROM dbo.DEPOT_RCS WHERE DPTRC_ID_EXRCC IN ({exos})) AND s.TypeActe = 'BILA'");
        await Jouer(cn, "SELECT Id + 0 AS Id, IdExercice INTO dbo.DepotsAvant FROM rcs.Depot");
        // Le dernier flux d'un exercice dit ce que RIG_DEV en garde.
        var derniers = flux.Where(f => new ParametresV2((string?)f["r"]).Lire("IdExercice") is { }).GroupBy(f => new ParametresV2((string?)f["r"]).Lire("IdExercice")).ToDictionary(g => g.Key!, g => (int)g.Last()["i"]!);
        var attendus = (await Lignes(sourceRegent, $"""
            SELECT EXRCC_ID_EXRCC id, CHPSL_ACTIF a, CHPSL_CHIFFRE_AFFAIRE c, CHPSL_RESULTAT r, CHPSL_N_SALARIES n, CHPSL_TOTAL_CAPITAUX_PROPRES p, CHPSL_TOTAL_AUTRES_FONDS_PROPRES f, CHPSL_CAPITAL_SOCIAL s, RTRIM(CHPSL_DUREE) d, RTRIM(CHPSL_ORIGINE_INFO) o
            FROM dbo.EXERCICE LEFT JOIN dbo.CHIFFRES_SEUILS ON CHPSL_ID_CHPSL = EXRCC_ID_CHPSL WHERE EXRCC_ID_EXRCC IN ({string.Join(",", derniers.Keys.Append("0"))})
            """)).ToDictionary(l => l["id"]!.ToString()!);
        // Les actes et leurs chiffres d'avant ces flux.
        await Jouer(cn, $"UPDATE rcs.Exercice SET Monnaie = NULL, DureeBilan = NULL, TotalActif = NULL, ChiffreAffaires = NULL, Resultat = NULL, NombreSalaries = NULL, CapitauxPropres = NULL, AutresFondsPropres = NULL, CapitalSocial = NULL WHERE Id IN ({string.Join(",", flux.Select(f => new ParametresV2((string?)f["r"])).Where(p => p.Lire("Update") is null).Select(p => p.Lire("IdExercice")).Where(i => i is not null).Append("0"))})");
        var (refEgales, chiffres, chiffresEgaux, actes, actesEgaux) = (0, 0, 0, 0, 0);
        ecarts.Clear();
        static string Texte(object? v) => v switch { null or DBNull => "", decimal d => d.ToString("0.##", CultureInfo.InvariantCulture), DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
        var parEtat = new SortedDictionary<int, (int N, int Bons)>();
        foreach (var f in flux)
        {
            var le = (DateTime)f["le"]!;
            var reference = new ParametresV2((string?)f["r"]);
            // Un dépôt arrivé après ce bilan n'existait pas encore.
            await Jouer(cn, "UPDATE d SET IdExercice = CASE WHEN d.DateDepot <= @le THEN a.IdExercice END FROM rcs.Depot d JOIN dbo.DepotsAvant a ON a.Id = d.Id", ("@le", le));
            await Jouer(cxEdi, "DELETE FROM edi.FluxEntrant");
            await FluxEntrants.InscrireFluxAsync(edi, null, ChiffresClesRecus.Code, Greffe, "XML", EtatsFluxEntrant.Extrait, (byte[])f["x"]!, null, Avant(f["r"]), null, le, default);
            // Un refus décrit l'année du dossier CE jour-là : les chiffres saisis depuis (leur numéro suit le dernier posé à cette date) n'y étaient pas.
            var aVenir = "0";
            if (Convert.ToInt32(f["e"], CultureInfo.InvariantCulture) == EtatsFluxEntrant.ErreurIntegration)
            {
                var dernier = await Scalaire(EdiDev, $"SELECT MAX(FLUENT_RIG_ID) FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'CHIFFRES_CLES' AND FLUENT_CODE_GREFFE = '3801' AND FLUENT_ETAT = 2 AND FLUENT_DATE_RIG <= '{le:yyyyMMdd HH:mm:ss}'");
                aVenir = string.Join(",", (await Lignes(sourceRegent, $"SELECT EXRCC_ID_EXRCC i FROM dbo.EXERCICE JOIN dbo.DOSSIER_RCS ON DSSRC_ID_DSRCS = EXRCC_ID_DSRCS WHERE DSSRC_NUM_GESTION = '{reference.Lire("NumGestion")}' AND EXRCC_ID_CHPSL > {dernier}")).Select(l => l["i"]).Append(0));
                await Jouer(cn, $"UPDATE rcs.Exercice SET Monnaie = NULL WHERE Id IN ({aVenir})");
            }
            await ChiffresClesRecus.IntegrerAsync(edi, bg, Greffe, () => le, default);
            if (aVenir != "0") await Jouer(cn, $"UPDATE rcs.Exercice SET Monnaie = 'EUR' WHERE Id IN ({aVenir})");
            var vu = (await Lignes(cxEdi, "SELECT Etat, Reference, Erreur FROM edi.FluxEntrant")).Single();
            // Ce que valaient les chiffres AVANT une seconde saisie n'est gardé nulle part : la liste des chiffres changés ne se compare pas.
            static string SansListe(string? r) => System.Text.RegularExpressions.Regex.Replace(r ?? "", @";Update=.*$", ";Update=");
            // Avant juin 2025, RIG v2 séparait deux phrases du motif d'une ligne vide : sa version d'aujourd'hui, que la V3 suit, ne le fait plus.
            var (a, b) = ($"{f["e"]}|{SansListe((string?)f["r"])}|{((string?)f["er"] ?? "").Trim().Replace("clés.\r\n\r\nAu moins", "clés.\r\nAu moins")}", $"{vu["Etat"]}|{SansListe((string?)vu["Reference"])}|{((string?)vu["Erreur"] ?? "").Trim()}");
            var bon = a == b;
            var etat = Convert.ToInt32(f["e"], CultureInfo.InvariantCulture);
            parEtat[etat] = (parEtat.GetValueOrDefault(etat).N + 1, parEtat.GetValueOrDefault(etat).Bons + (bon ? 1 : 0));
            if (bon) refEgales++; else ecarts.Add(Difference(a, b));
            if (reference.Lire("IdExercice") is not { } id || derniers[id] != (int)f["i"]!) continue;
            if (reference.Lire("Rejet") is null && attendus.TryGetValue(id, out var att) && Texte(att["o"]) == "IFG")
            {
                chiffres++;
                var e = (await Lignes(cn, $"SELECT TotalActif a, ChiffreAffaires c, Resultat r, NombreSalaries n, CapitauxPropres p, AutresFondsPropres f, CapitalSocial s, DureeBilan d FROM rcs.Exercice WHERE Id = {id}")).Single();
                var faux = e.Keys.Where(k => Texte(e[k]) != Texte(att[k])).ToList();
                if (faux.Count == 0) chiffresEgaux++; else ecarts.Add($"exercice {id} : {string.Join(", ", faux.Select(k => $"{k} {Texte(att[k])} -> {Texte(e[k])}"))}");
            }
            if (reference.Lire("NumDepot") is { } numero)
            {
                var filtre = $"DPTRC_NUM_DEPOT = '{numero}' AND ACTDP_ABREGE_PIECE = 'BILA'";
                foreach (var acte in await Lignes(sourceRegent, $"SELECT ACTDP_ID_ACDPS id, ACTDP_SAISIE_BILAN_DateSaisieTerminee le, ACTDP_SAISIE_BILAN_CodeRejet code, ACTDP_SAISIE_BILAN_MotifRejet motif, RTRIM(ACTDP_FORME_PIECE) forme FROM dbo.ACTE_DEPOSE JOIN dbo.DEPOT_RCS ON DPTRC_ID_DPTRC = ACTDP_ID_DPTRC WHERE {filtre}"))
                {
                    if (acte["le"] is not DateTime saisi || saisi.Date != le.Date) continue;   // repris depuis à la main
                    actes++;
                    var e = (await Lignes(cn, $"SELECT Id id, SaisieBilanTermineeLe le, CodeRejetBilan code, MotifRejetBilan motif, FormePiece forme FROM rcs.ActeDepose WHERE Id = {acte["id"]}")).Single();
                    var faux = e.Keys.Where(k => Texte(e[k]) != Texte(acte[k])).ToList();
                    if (faux.Count == 0) actesEgaux++; else ecarts.Add($"acte {acte["id"]} : {string.Join(", ", faux.Select(k => $"{k} {Texte(acte[k])} -> {Texte(e[k])}"))}");
                }
            }
        }
        foreach (var e in ecarts.Take(12)) Console.WriteLine("    " + e);
        exiger(refEgales == flux.Count, $"bilans intégrés : état, référence et motif {refEgales}/{flux.Count} identiques à RIG v2 ({string.Join(", ", parEtat.Select(p => $"état {p.Key} : {p.Value.Bons}/{p.Value.N}"))})");
        exiger(chiffres > 0 && chiffres == chiffresEgaux, $"chiffres de l'exercice : {chiffresEgaux}/{chiffres} identiques (actif, chiffre d'affaires, résultat, salariés, capitaux, fonds, capital, durée)");
        exiger(actes > 0 && actes == actesEgaux, $"acte du bilan : {actesEgaux}/{actes} identiques (saisi le, code et motif de rejet, forme)");
    }
}

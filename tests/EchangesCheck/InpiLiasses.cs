using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;

// CHAQUE TYPE DE FORMALITÉ DE L'INPI, SUR DES CAS TIRÉS AU SORT (lot 15 du plan-9ec7f16d) : « EchangesCheck --liasses [n] », avec
// RIGV3_FORMALITES_REFERENCE=RIG_DEV (lecture seule). Les liasses reçues depuis 2025 sont comptées par processus, puis n de chaque
// (20 par défaut) sont tirées par HASHBYTES(graine, identifiant) : la requête rejouée rend les mêmes. La V3 reçoit et intègre le zip refait
// à partir des XML que RIG v2 a gardés ; elle est comparée à ce que RIG v2 a DÉCIDÉ LE JOUR DE LA RÉCEPTION : la référence de son flux
// (EDI_GREFFE_2025, « Proc= » et « NomDemande= » compris), la ligne DEMAT_LIASSE_CFE dont le complément des bénéficiaires effectifs, et
// les pièces déposées. Rien de personnel n'est écrit : un écart se dit par son identifiant et le nom des champs.
internal static partial class BancDemat
{
    private const string RigDev = @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";
    private const string EdiDev = @"Server=SQL-DEV\DEV;Database=EDI_GREFFE_2025;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";
    private const string Graine = "lot15";
    private static readonly XName Nul = XName.Get("nil", "http://www.w3.org/2001/XMLSchema-instance");

    private static async Task LiassesTireesAsync(string cn, string edi, string pieces, int parType, Action<bool, string> exiger)
    {
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV")
        {
            Console.WriteLine("Liasses tirées au sort : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis.");
            return;
        }
        // L'année 2025 et au-delà, telle que RIG_DEV la garde ; un cas n'est comparable que si son flux est encore dans EDI_GREFFE_2025.
        var tires = await Lignes(RigDev, $"""
            SELECT id, proc_, total FROM (
                SELECT l.DMTLCF_ID_DMTLCF id, RTRIM(d.DMND_CODE_PROSS) proc_, COUNT(*) OVER (PARTITION BY RTRIM(d.DMND_CODE_PROSS)) total,
                    ROW_NUMBER() OVER (PARTITION BY RTRIM(d.DMND_CODE_PROSS) ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', l.DMTLCF_ID_DMTLCF))) rang
                FROM dbo.DEMAT_LIASSE_CFE l JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = l.DMTLCF_ID_DMND
                WHERE l.DMTLCF_DATE_CREATION >= '20250101' AND l.DMTLCF_DATE_CREATION < '20260217' AND l.DMTLCF_ORIGINE = 'INPI_FORMA'
            ) t WHERE rang <= {parType} ORDER BY total DESC, proc_, rang
            """);
        await using var commune = new SqlConnection(edi);
        await using var greffe = new SqlConnection(cn);
        await commune.OpenAsync();
        await greffe.OpenAsync();
        var bilan = new List<(string Proc, int Total, bool Egal, string Champs)>();
        foreach (var t in tires)
        {
            var (id, proc) = (Convert.ToInt32(t["id"]), (string)t["proc_"]!);
            var ecarts = await LiasseAsync(cn, edi, commune, greffe, pieces, id);
            bilan.Add((proc, Convert.ToInt32(t["total"]), ecarts.Count == 0, string.Join(", ", ecarts)));
            if (bilan.Count % 50 == 0) Console.WriteLine($"  … {bilan.Count}/{tires.Count} liasses à {DateTime.Now:HH:mm:ss}");
            if (ecarts.Count > 0) Console.WriteLine($"  écart {proc} liasse {id} : {string.Join(", ", ecarts)}");
        }
        foreach (var g in bilan.GroupBy(b => b.Proc))
            Console.WriteLine($"  {g.Key,-6} {g.First().Total,6} reçues depuis 2025 : {g.Count(b => b.Egal)} identiques sur {g.Count()} tirées");
        var egales = bilan.Count(b => b.Egal);
        // Pondéré par l'usage : un type rare en écart ne cache pas un type courant, et l'inverse non plus.
        var poids = bilan.GroupBy(b => b.Proc).Sum(g => g.First().Total * (double)g.Count(b => b.Egal) / g.Count());
        var total = bilan.GroupBy(b => b.Proc).Sum(g => g.First().Total);
        Console.WriteLine($"Liasses : {egales} identiques sur {bilan.Count} tirées, {bilan.Select(b => b.Proc).Distinct().Count()} types, {100 * poids / total:0.0} % en usage");
        exiger(bilan.Count > 0 && egales >= 0.9 * bilan.Count && poids >= 0.9 * total, $"INPI_FORMA, cas tirés au sort : {egales}/{bilan.Count} identiques à RIG v2");
    }

    private static async Task<List<string>> LiasseAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, string pieces, int id)
    {
        var cas = (await Lignes(RigDev, $"""
            SELECT l.*, RTRIM(d.DMND_CODE_PROSS) procActuel, s.DSSRC_TYPE_RCS typeRcs, s.DSSRC_SIREN siren, s.DSSRC_DATE_IMMAT immat, d.DMND_ID_DMND demande
            FROM dbo.DEMAT_LIASSE_CFE l JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = l.DMTLCF_ID_DMND
            LEFT JOIN dbo.DOSSIER_RCS s ON s.DSSRC_ID_DSRCS = l.DMTLCF_ID_DSRCS WHERE l.DMTLCF_ID_DMTLCF = {id}
            """)).Single();
        var flux = (await Lignes(EdiDev, $"SELECT FLUENT_REFERENCE FROM dbo.FLUX_ENTRANT WHERE FLUENT_ID_FLUENT = {cas["DMTLCF_ID_FLUENT"]}")).FirstOrDefault();
        var forme = XElement.Parse((string)cas["DMTLCF_XMLT"]!);
        var req = Convert.ToInt32(cas["DMTLCF_NUM_CREFO"]);
        // Le dossier que RIG v2 a trouvé ce jour-là, et lui seul vivant. Son type d'ALORS : la formalité elle-même a pu le changer (MB2B1, MD1B1) ;
        // c'est celui que laissait la dernière immatriculation, modification ou transformation validée avant elle.
        var avant = cas["typeRcs"]?.ToString()?.Trim();
        // Seulement quand le type d'aujourd'hui n'est pas celui du processus : cette lecture parcourt toutes les demandes de RIG_DEV.
        if (avant is not null and not "AC" && ((string)cas["procActuel"]!) is ['M' or 'R', _, _, ..] p0 && p0[1..3] != avant)
            avant = (string?)await Scalaire(RigDev, $"""
                SELECT TOP (1) RTRIM(a.DMND_CODE_PROSS) FROM dbo.DEMANDE a WHERE a.DMND_ID_DSRCS = {cas["DMTLCF_ID_DSRCS"]} AND a.DMND_ETAT_DEMANDE = 'V'
                    AND a.DMND_ID_DMND < {cas["demande"]} AND (a.DMND_CODE_PROSS LIKE '[ABCDI][12]%' OR a.DMND_CODE_PROSS LIKE 'M[ABCDI][12]%') ORDER BY a.DMND_ID_DMND DESC
                """) is { } a0 ? a0.StartsWith('M') ? a0.Length >= 5 ? a0[3..5] : a0[1..3] : a0[..2] : avant;
        await Sql(cn, "UPDATE rcs.Dossier SET DateRadiation = '20260101' WHERE DateRadiation IS NULL");
        if (cas["DMTLCF_ID_DSRCS"] is int dossier)
            await Sql(cn, """
                IF EXISTS (SELECT 1 FROM rcs.Dossier WHERE Id = @id) UPDATE rcs.Dossier SET DateRadiation = NULL, TypeRcs = @t WHERE Id = @id
                ELSE BEGIN
                    SET IDENTITY_INSERT rcs.Dossier ON;
                    INSERT INTO rcs.Dossier (Id, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier,
                        EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
                    VALUES (@id, @t, @g, @s, @i, '1', 0, '20250101', '1', 0, 0, 0, 0, 0);
                    SET IDENTITY_INSERT rcs.Dossier OFF;
                END
                """, ("@id", dossier), ("@t", avant), ("@g", cas["DMTLCF_NUM_GESTION"]!.ToString()!.Trim()),
                // Le SIREN de la liasse : celui du dossier a pu être corrigé depuis.
                ("@s", XElement.Parse((string)cas["DMTLCF_XML"]!).Descendants("U02").First().Value), ("@i", cas["immat"]));
        var pjs = await Lignes(RigDev, $"""
            SELECT p.DMCOPJ_ID_INPI id, p.DMCOPJ_TYPE_PJ_CREFO genre, p.DMCOPJ_INDICE indice, p.DMCOPJ_ETAT_INFOGREFFE etat, t.R_TYPEPJCREF_INPI_PJ codes
            FROM dbo.DEMAT_CREFO_PJ p JOIN dbo.TYPE_PJ_CREFO t ON t.R_TYPEPJCREF_VALEUR = p.DMCOPJ_TYPE_PJ_CREFO
            WHERE p.DMCOPJ_ID_DMTLCF = {id} AND p.DMCOPJ_INDICE <> -1 AND p.DMCOPJ_ETAT_INFOGREFFE IS NULL ORDER BY p.DMCOPJ_INDICE, p.DMCOPJ_ID_DMCOPJ
            """);
        // Les pièces reçues en création seulement : une régularisation ultérieure en a pu ajouter (état Infogreffe renseigné).
        var catalogue = pjs.Where(p => p["id"] is not null).Select(p => (Convert.ToInt32(p["id"]), "piece.pdf",
            p["codes"]?.ToString()?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? p["genre"]!.ToString()!.Trim(), ""))
            .DistinctBy(p => p.Item1).ToList();
        var attendues = catalogue.Select(p => p.Item1).ToList();
        foreach (var (type, faux) in new[] { ("PJ_99", 1), ("PJ_95", 2) })
            if (!catalogue.Any(c => c.Item3 == type)) catalogue.Add((faux, "ajout.pdf", type, "INVALID"));
        var beneficiaires = forme.Element("content")?.Element("personneMorale")?.Element("beneficiairesEffectifs") is { HasElements: true } b ? b : null;
        var zip = ZipFormalite(req, "VALIDATION_PENDING", forme, XElement.Parse((string)cas["DMTLCF_XML"]!), catalogue, false, beneficiaires);
        var recu = await InpiFormalites.RecevoirAsync(commune, Greffe, InpiFormalites.Code, $"{Greffe}_{req}.zip", zip, null, default);
        if (recu.Erreur is not null) return ["réception refusée (" + recu.Erreur + ")"];
        var erreurs = await InpiFormalites.IntegrerAsync(commune, greffe, Greffe, pieces, new DistributeurNumeros(), default);
        if (erreurs.Count > 0) return ["intégration refusée (" + string.Join(" ", erreurs) + ")"];

        var v3 = (await Lignes(cn, $"SELECT l.*, RTRIM(d.DMND_CODE_PROSS) proc_ FROM v2.DEMAT_LIASSE_CFE l JOIN jeu.DemandeV2 d ON d.DMND_ID_DMND = l.DMTLCF_ID_DMND WHERE l.DMTLCF_NUM_CREFO = '{req}'")).Single();
        var ecarts = new List<string>();
        static string? Net(object? v) => v?.ToString()?.TrimEnd() is { Length: > 0 } t ? t.Replace("\r\n", "\n") : null;
        // DMTLCF_ETAT_TRAITEMENT n'est pas comparé : la copie donne l'état d'après l'archivage, l'intégration pose « 2 » des deux côtés.
        foreach (var champ in new[] { "DMTLCF_XML", "DMTLCF_AVEC_PAIEMENT", "DMTLCF_CODE_EMETTEUR", "DMTLCF_NUM_LIAISON_EMETTEUR", "DMTLCF_DATE_SAISINE_C01",
            "DMTLCF_DATE_TRANSMISSION_C04", "DMTLCF_NUM_GESTION", "DMTLCF_XML_COMPLEMENT", "DMTLCF_ORIGINE", "DMTLCF_NUMERO_NATIONAL_INPI" })
            if (champ == "DMTLCF_XML" ? !XNode.DeepEquals(XElement.Parse((string)cas[champ]!), XElement.Parse((string)v3[champ]!)) : Net(cas[champ]) != Net(v3[champ])) ecarts.Add(champ);
        if (!Equals(cas["DMTLCF_ID_DSRCS"], v3["DMTLCF_ID_DSRCS"])) ecarts.Add("dossier");
        var reference = (string)(await Scalaire(edi, $"SELECT Reference FROM edi.FluxEntrant WHERE Id = {v3["DMTLCF_ID_FLUENT"]}"))!;
        if (flux?["FLUENT_REFERENCE"] is string temoin)
        {
            // Le numéro de demande vient du compteur de chaque base ; le reste de la référence doit être le même, clé par clé.
            static Dictionary<string, string> Cles(string r) => System.Text.RegularExpressions.Regex.Split(r, @";(?=\w+=)").Select(p => p.Split('=', 2))
                .Where(p => p.Length == 2 && p[0] != "NumDemande")
                // La clé s'appelait « CreateDematLiasseCfe » jusqu'au 06/03/2025.
                .GroupBy(p => p[0] == "CreateDematLiasseCfe" ? "CreateDemat" : p[0]).ToDictionary(p => p.Key, p => p.Last()[1].Trim());
            var (a, c) = (Cles(temoin), Cles(reference));
            // Clés que RIG v2 n'écrit plus (en commentaire dans EdiInpiFormalite.cs) ou n'écrivait pas encore, d'après la version du jour du flux.
            var ancienne = temoin.Contains("CreateDematLiasseCfe=", StringComparison.Ordinal) || a.ContainsKey("ExistAncienNomPrenoms");
            foreach (var cle in ancienne ? ["ModeSaisieBeneficiairesEffectifs", "ExistAncienNomPrenoms", "ExistModifNom", "ExistModifPrenom", "ExistAncienNom", "ExistAncienPrenoms"] : Array.Empty<string>())
            { a.Remove(cle); c.Remove(cle); }
            foreach (var cle in a.Keys.Union(c.Keys))
                if (a.GetValueOrDefault(cle) != c.GetValueOrDefault(cle)) ecarts.Add(cle == "Proc" ? $"Proc {a.GetValueOrDefault(cle)} -> {c.GetValueOrDefault(cle)}" : cle);
        }
        else if ((string)cas["procActuel"]! != (string)v3["proc_"]!) ecarts.Add($"processus {cas["procActuel"]} -> {v3["proc_"]} (sans flux V2)");
        var deposees = (await Lignes(cn, $"SELECT DMCOPJ_ID_INPI id, DMCOPJ_TYPE_PJ_CREFO genre FROM v2.DEMAT_CREFO_PJ WHERE DMCOPJ_ID_DMTLCF = {v3["DMTLCF_ID_DMTLCF"]} ORDER BY DMCOPJ_INDICE"));
        var genres = pjs.Where(p => p["id"] is not null).DistinctBy(p => Convert.ToInt32(p["id"])).ToDictionary(p => Convert.ToInt32(p["id"]), p => p["genre"]!.ToString()!.Trim());
        if (!deposees.Select(p => Convert.ToInt32(p["id"])).SequenceEqual(attendues) || deposees.Any(p => genres[Convert.ToInt32(p["id"])] != p["genre"]!.ToString()!.Trim())) ecarts.Add("pièces");
        return ecarts;
    }
}

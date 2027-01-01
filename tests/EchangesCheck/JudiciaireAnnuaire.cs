using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;

// Section « ECHANGES JUDICIAIRES », L'ANNUAIRE DU TRIBUNAL DIGITAL ET LA CASE DES ÉDITIONS EN ATTENTE (Serveur\Socle\Echanges\AnnuaireIdenum.cs et
// Serveur\Socle\EcransGeneres\EditionTribunalDigital.cs), lot 29 du plan-9ec7f16d, 25/12/2026 : « EchangesCheck --judiciaire annuaire ».
//   A. LA REQUETE : des parties et des cabinets d'avocats de RIG_DEV TIRES AU SORT (empreinte SHA-256), avec et sans SIREN, plus des cas bancals ; le meme FAUX SERVICE LOCAL recoit ce que la V3
//      demande et ce que le code de RIG v2 compile tel quel (OracleV2\OracleIdenum.proj) demande : memes octets, meme reponse, meme refus.
//   B. LA LIGNE : toutes les editions que RIG_DEV destine au tribunal digital ; la V3 les recoche depuis leur destinataire : meme SIREN, meme nature, meme mode d'envoi.
//   C. Les refus, et l'annuaire eteint par defaut.
internal static partial class BancJudiciaire
{
    private static async Task AnnuaireAsync(Banc b, string racine, string sourcesV2, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Annuaire du Tribunal digital : " + quoi);
        using var faux = new FauxFnig();
        Exiger(ReglagesAnnuaireIdenum.Depuis(Configuration()) is null, "éteint par défaut");
        var reglages = ReglagesAnnuaireIdenum.Depuis(Configuration((ReglagesAnnuaireIdenum.Section + ":Url", faux.Url), (ReglagesAnnuaireIdenum.Section + ":Service", "GRP_BANC"), (ReglagesAnnuaireIdenum.Section + ":Cle", "cle/du banc"), (ReglagesAnnuaireIdenum.Section + ":Version", "1.0")))!;

        // Le faux annuaire connait un SIREN sur deux et une personne sur deux (la somme des chiffres, la longueur du nom) ; il rend ce qu'on lui a demande, comme le vrai.
        faux.Repondre = requete =>
        {
            var demande = JsonDocument.Parse(requete[requete.IndexOf('{', StringComparison.Ordinal)..]).RootElement.GetProperty("demande");
            var sirens = demande.GetProperty("sirens").EnumerateArray().Select(s => new { siren = s.GetProperty("siren").GetString(), has_user_account = s.GetProperty("siren").GetString()!.Sum(c => c - '0') % 2 == 0 });
            var personnes = demande.GetProperty("personnes").EnumerateArray().Select(p => p.Deserialize<Dictionary<string, object>>()!).ToList();
            foreach (var p in personnes) { var connu = p["nom_naissance"].ToString()!.Length % 2 == 0; p["has_user_account"] = connu; if (connu) p["guid"] = "GUID-" + p["nom_naissance"]; }
            return (200, JsonSerializer.Serialize(new { acquitement = new { statut = "1000", message = "OK" }, reponse = new { sirens, personnes } }));
        };

        // --- A. La requete.
        static string T(object? v) => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "";
        var tires = (await Lire(b.Rig, $"""
            SELECT * FROM (SELECT TOP ({Tirage}) PRT_SIREN s, PRT_DESIGNATION n, PRT_DATE_NAISSANCE d, PRT_TELEPHONE t, PRT_ADRESSE_MAIL m FROM PARTIE WHERE PRT_SIREN <> '' ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), PRT_ID_PRT))) a
            UNION ALL SELECT * FROM (SELECT TOP ({Tirage}) '' s, PRT_DESIGNATION n, PRT_DATE_NAISSANCE d, PRT_TELEPHONE t, PRT_ADRESSE_MAIL m FROM PARTIE WHERE ISNULL(PRT_SIREN, '') = '' AND PRT_DATE_NAISSANCE IS NOT NULL AND (PRT_TELEPHONE <> '' OR PRT_ADRESSE_MAIL <> '') ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), PRT_ID_PRT))) c
            UNION ALL SELECT * FROM (SELECT TOP ({Tirage}) MNDTR_SIREN s, '' n, NULL d, MNDTR_TELEPHONE t, MNDTR_ADRESSE_MAIL m FROM MANDATAIRE WHERE MNDTR_SIREN <> '' ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), MNDTR_ID_MNDTR))) e
            """)).Select(l => new DestinataireAnnuaire(T(l["s"]), T(l["n"]), "", l["d"] as DateTime?, T(l["t"]), T(l["m"]))).Where(d => !(d.Nom + d.Telephone + d.Courriel).Contains('\t', StringComparison.Ordinal)).ToList();
        tires.AddRange(
        [
            new("056 502 248"), new("056502249"), new("12345"), new("05650224A"), new("", "MARTIN Émilie", "", new DateTime(1980, 2, 3), "06.01.02.03.04"), new("", "MARTIN", "Jean Paul", new DateTime(1980, 2, 3), "", "a@banc.example"),
            new("", "MARTIN", "", new DateTime(1980, 2, 3), "", "a@banc.example"), new("", "MARTIN Paul", "", null, "", "a@banc.example"), new("", "MARTIN Paul", "", new DateTime(1980, 2, 3)), new("", "MARTIN Paul", "", new DateTime(1980, 2, 3), "0123"),
            new("", "L&apos;HERBIER  Paul", "", new DateTime(1980, 2, 3), "+33601020304"),
        ]);
        var annuaire = new AnnuaireIdenum();
        var (requetesV3, reponsesV3) = (new List<string>(), new List<string>());
        foreach (var d in tires)
        {
            faux.Requetes.Clear();
            var c = await annuaire.ChercherAsync(reglages, Greffe, d, default);
            requetesV3.Add(string.Join(" ", faux.Requetes));
            reponsesV3.Add($"{(c.Motif is null ? 1 : 0)}|{c.Idenum}|{(c.Motif is null or AnnuaireIdenum.SansCompte ? "" : c.Motif.TrimEnd('.'))}");
        }
        var temoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-idenum") + Path.DirectorySeparatorChar;
        var (construit, dit) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleIdenum.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}", $"-p:SourcesV2={sourcesV2}");
        Exiger(construit == 0, "témoin : l'annuaire de RIG v2 se compile tel quel (net48)" + (construit == 0 ? "" : " : " + string.Join(" | ", dit.Split('\n').Where(l => l.Contains("error")).Take(2))));
        if (construit != 0) return;
        var (liste, sortie) = (Path.Combine(b.Dossier, "idenum.txt"), Path.Combine(b.Dossier, "idenum-v2.txt"));
        var (requetesV2, reponsesV2) = (new List<string>(), new List<string>());
        // Une ligne par appel : RIG v2 ne dit rien d'une demande qu'il n'envoie pas.
        foreach (var d in tires)
        {
            faux.Requetes.Clear();
            await File.WriteAllTextAsync(liste, string.Join('\t', d.Siren, d.Nom, d.Prenom, d.Naissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.Telephone, d.Courriel));
            var (code, erreurs) = await Lancer(temoin + "OracleIdenum.exe", faux.Url, liste, sortie);
            if (code != 0) { Exiger(false, "témoin : " + erreurs.Split('\n')[0]); return; }
            requetesV2.Add(string.Join(" ", faux.Requetes));
            reponsesV2.Add(File.ReadAllText(sortie).Trim().TrimEnd('.'));
        }
        var ecarts = Enumerable.Range(0, tires.Count).Where(i => requetesV2[i] != requetesV3[i] || reponsesV2[i] != reponsesV3[i]).ToList();
        if (Environment.GetEnvironmentVariable("RIGV3_BANC_VALEURS") == "1") foreach (var i in ecarts) Console.WriteLine($"       {i} : {requetesV2[i]}\n         / {requetesV3[i]}\n         {reponsesV2[i]} / {reponsesV3[i]}");
        Exiger(ecarts.Count == 0 && requetesV3.Count(r => r.Length > 0) >= 40, $"{tires.Count - ecarts.Count}/{tires.Count} destinataires : la même requête octet pour octet et la même réponse que RIG v2 ({requetesV3.Count(r => r.Length > 0)} demandées, {reponsesV3.Count(r => r[0] == '1')} comptes trouvés)");

        // --- B. La ligne de chaque edition que RIG v2 a destinee au portail.
        var v2 = await Lire(b.Rig, "SELECT t.DETD_ID_DMNED i, t.DETD_SIREN s, t.DETD_IDENUM_ID g, e.DMNED_TRIBUNAL_DIGITAL_NATURE_DOC n, e.DMNED_MODE_ENVOI m FROM DEMANDE_EDITION_TRIBUNAL_DIGITAL t JOIN DEMANDE_EDITION e ON e.DMNED_ID_DMNED = t.DETD_ID_DMNED ORDER BY 1");
        async Task Neuve(string table, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{table}') IS NOT NULL DROP TABLE v2.{table}"); await Copier(b, sql, "v2." + table); }
        // Les sections d'avant en ont déjà posé, et d'autres lignes les nomment : elles restent, seules les absentes arrivent.
        var posees = (await Lire(b.Greffe, "SELECT DMNED_ID_DMNED i FROM jeu.DemandeEditionV2")).Select(l => l["i"]).ToHashSet();
        await Copier(b, $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(",", v2.Select(l => l["i"]).Where(i => !posees.Contains(i)).DefaultIfEmpty(0))})", "v2.DEMANDE_EDITION");
        await Lire(b.Greffe, "DELETE FROM edi.EnvoiTribunalDigital");
        await Neuve("TRIBUNAL_DIGITAL_NATURE_DOC", "SELECT * FROM dbo.TRIBUNAL_DIGITAL_NATURE_DOC");
        await Neuve("MANDATAIRE", "SELECT * FROM dbo.MANDATAIRE");
        await Lire(b.Greffe, "DELETE FROM jeu.PartieNommeeV2");   // celles des sections d'avant : le tirage ci-dessous serait noyé
        await Neuve("PARTIE", "SELECT TOP (40) * FROM dbo.PARTIE WHERE PRT_SIREN <> '' AND PRT_NUMERO_SOURCE <> '' AND PRT_QUALIF_PARTIE IN ('D', 'I') ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), PRT_ID_PRT))");
        await Neuve("PROCEDURE_COLLECTIVE", "SELECT TOP (0) * FROM dbo.PROCEDURE_COLLECTIVE");
        await Lire(b.Greffe, "UPDATE jeu.DemandeEditionV2 SET DMNED_TRIBUNAL_DIGITAL_NATURE_DOC = NULL, DMNED_MODE_ENVOI = NULL");
        faux.Repondre = _ => (200, "{\"acquitement\":{\"statut\":\"1000\"},\"reponse\":{\"sirens\":" + JsonSerializer.Serialize(v2.Select(l => new { siren = l["s"], has_user_account = true }).Distinct()) + ",\"personnes\":[]}}");
        var colonnes = new HashSet<string>(["DMNED_MODE_ENVOI"], StringComparer.OrdinalIgnoreCase);
        async Task<string?> Changer(int id, bool avant, bool? coche, string? nature, bool branche = true)
        {
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = MessagesExtelia.Geste(b.Greffe, tx, DateTime.Now, new DistributeurNumeros());
            var (prevu, refus) = await EditionTribunalDigital.ControlerAsync(geste, id, "Document", avant, coche, nature, branche ? (d, ct) => annuaire.ChercherAsync(reglages, Greffe, d, ct) : null, default);
            if (prevu is not null) await EditionTribunalDigital.EcrireAsync(geste, id, prevu, colonnes, default);
            await tx.CommitAsync();
            return refus;
        }
        async Task<string> Etat(int id) => string.Join("|", (await Lire(b.Greffe, "SELECT t.DETD_SIREN s, t.DETD_IDENUM_ID g, e.DMNED_TRIBUNAL_DIGITAL_NATURE_DOC n, e.DMNED_MODE_ENVOI m FROM jeu.DemandeEditionV2 e LEFT JOIN jeu.EnvoiTribunalDigitalV2 t ON t.DETD_ID_DMNED = e.DMNED_ID_DMNED WHERE e.DMNED_ID_DMNED = @i", ("@i", id)))[0].Values.Select(T));
        var (memes, refuses) = (0, new List<string>());
        foreach (var l in v2)
        {
            if (await Changer((int)l["i"]!, false, true, T(l["n"])) is { } refus) refuses.Add($"{l["i"]} : {refus}");
            if (await Etat((int)l["i"]!) == $"{T(l["s"])}|{T(l["g"])}|{T(l["n"])}|{T(l["m"])}") memes++;
        }
        Exiger(v2.Count >= 8 && memes == v2.Count, $"{memes}/{v2.Count} éditions destinées au portail comme RIG v2 : le SIREN du destinataire, la nature, le mode d'envoi" + (refuses.Count == 0 ? "" : " ; " + string.Join(" ; ", refuses)));

        // --- C. Decocher, et chaque refus avec son jumeau accepte (B).
        var premier = (int)v2[0]["i"]!;
        Exiger(await Changer(premier, true, false, null) is null && await Etat(premier) == $"||{T(v2[0]["n"])}|0", "décochée, la ligne s'en va et le mode d'envoi suit");
        var etat = await Etat(premier);
        faux.Requetes.Clear();
        Exiger(await Changer(premier, false, true, "JUGEMENT", branche: false) == TribunalDigitalEdition.SansAnnuaire && faux.Requetes.Count == 0, "annuaire éteint : refusé, rien n'est appelé");
        Exiger(await Changer(premier, false, true, "") == EditionTribunalDigital.SansNature && (await Changer(premier, false, true, "INCONNUE"))!.Contains("n'est pas une nature", StringComparison.Ordinal) && faux.Requetes.Count == 0, "sans nature, ou d'une nature inconnue : refusé avant tout appel");
        faux.Repondre = _ => (200, "{\"acquitement\":{\"statut\":\"1000\"},\"reponse\":{\"sirens\":[],\"personnes\":[]}}");
        Exiger(await Changer(premier, false, true, "JUGEMENT") == AnnuaireIdenum.SansCompte, "sans compte au portail : refusé");
        faux.Repondre = _ => (400, "{\"acquitement\":{\"statut\":\"2001\",\"message\":\"Clé inconnue\"}}");
        Exiger((await Changer(premier, false, true, "JUGEMENT"))!.Contains("2001 Clé inconnue", StringComparison.Ordinal), "l'annuaire refuse la demande : son motif est dit");
        faux.Dispose();
        Exiger(await Changer(premier, false, true, "JUGEMENT") == "L'annuaire du Tribunal digital ne répond pas." && await Etat(premier) == etat, "l'annuaire ne répond pas : refusé, et aucun refus n'a rien écrit");
        await Lire(b.Greffe, "UPDATE jeu.DemandeEditionV2 SET DMNED_CODE_ENTITE_DESTINATAIRE = 'PART_POI' WHERE DMNED_ID_DMNED = @i", ("@i", premier));
        Exiger(await Changer(premier, false, true, "JUGEMENT") == EditionTribunalDigital.SansIdentite, "l'avocat d'un intervenant n'est jamais destinataire du portail, comme dans RIG v2");
        // Le destinataire sans code : par son numero source ; un numero nu n'est un avocat que si l'edition porte son nom.
        var partie = (await Lire(b.Greffe, "SELECT TOP (1) PRT_NUMERO_SOURCE v, PRT_SIREN s FROM jeu.PartieNommeeV2 WHERE PRT_QUALIF_PARTIE = 'D'"))[0];
        var avocat = (await Lire(b.Greffe, "SELECT TOP (1) CONVERT(varchar(12), MNDTR_ID_MNDTR) v, MNDTR_NOM n, MNDTR_SIREN s FROM jeu.AvocatNommeV2 WHERE MNDTR_SIREN <> '' AND MNDTR_NOM <> ''"))[0];
        async Task<string?> Siren(string code, object? valeur, string designation)
        {
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            return (await EditionTribunalDigital.DestinataireAsync(MessagesExtelia.Geste(b.Greffe, tx, DateTime.Now, new DistributeurNumeros()), code, T(valeur), designation, default))?.Siren;
        }
        Exiger(await Siren("", partie["v"], "") == T(partie["s"]) && await Siren("PART_D", partie["v"], "") == T(partie["s"]) && await Siren("", avocat["v"], "Me " + T(avocat["n"])) == T(avocat["s"]) && await Siren("", avocat["v"], "Une autre société") is null
            && await Siren("INST_H", avocat["v"], T(avocat["n"])) is null, "une partie se trouve par son numéro source, un avocat par son numéro et son nom ; un numéro qui est celui d'un client ne désigne jamais un avocat");
        await Lire(b.Greffe, "UPDATE edi.EnvoiTribunalDigital SET Etat = N'3' WHERE IdEdition = @i", ("@i", v2[1]["i"]));
        Exiger((await Changer((int)v2[1]["i"]!, true, false, null))!.Contains("déjà partie", StringComparison.Ordinal), "une édition déjà partie ne se décoche plus");
    }
}

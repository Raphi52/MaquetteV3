using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Socle.Echanges;

// LA RÉPONSE AUX ORGANISMES DE SURVEILLANCE (lot 17 du plan-30d57fd7, Serveur/Socle/Echanges/ReponseSurveillances.cs) : « EchangesCheck --reponse-surveillances [n] ».
// n vrais lots de RIG_DEV tirés au sort (120 par défaut, la moitié depuis 2025), remis à « validé » : le fichier entier de la V3 contre celui du code de RIG v2 (OracleV2/OracleSurveillances.proj) sur les mêmes lignes.
internal static partial class BancDemat
{
    public static async Task ReponseSurveillancesAsync(string racine, string sourcesV2, Action<bool, string> exiger, int nombre)
    {
        await using var commune = await BaseJetable.CreerAsync("SurvEdi");
        await using var greffe = await BaseJetable.CreerAsync("SurvGreffe");
        await using var temoin = await BaseJetable.CreerAsync("SurvTemoin");
        var (cxEdi, cn, v2) = (commune.Connexion, greffe.Connexion, temoin.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        sourceRegent = RigDev;
        await StructureV2Async(cn, ["EDI_IS_LOT", "EDI_IS_DEBITEUR"]);
        await Jouer(cn, "ALTER TABLE rcs.Adresse NOCHECK CONSTRAINT ALL");

        // Un tirage neuf à chaque passage ; RIGV3_GRAINE le rejoue.
        var graine = Environment.GetEnvironmentVariable("RIGV3_GRAINE") is { Length: > 0 } g ? g : Guid.NewGuid().ToString("N")[..8];
        var lots = string.Join(",", (await Lignes(RigDev, $"""
            SELECT id FROM (SELECT TOP ({nombre / 2}) ISLOT_ID_ISLOT id FROM dbo.EDI_IS_LOT WHERE ISLOT_DATE_ARRIVEE >= '20250101' ORDER BY HASHBYTES('SHA1', CONCAT('{graine}', ISLOT_ID_ISLOT))) a
            UNION SELECT id FROM (SELECT TOP ({nombre - nombre / 2}) ISLOT_ID_ISLOT id FROM dbo.EDI_IS_LOT WHERE ISLOT_DATE_ARRIVEE < '20250101' ORDER BY HASHBYTES('SHA1', CONCAT('{graine}', ISLOT_ID_ISLOT))) b
            """)).Select(l => l["id"]));
        var debiteurs = $"ISDEB_ID_ISLOT IN ({lots})";
        var adresses = $"ADRBS_ID_ADRBS IN (SELECT ISNULL(ISDEB_ID_ADRBS_CIBLE, ISDEB_ID_ADRBS) FROM dbo.EDI_IS_DEBITEUR WHERE {debiteurs})";
        await CopierLignes(RigDev, cn, "dbo.EDI_IS_LOT", $"ISLOT_ID_ISLOT IN ({lots})", "v2.EDI_IS_LOT");
        await CopierLignes(RigDev, cn, "dbo.EDI_IS_DEBITEUR", debiteurs, "v2.EDI_IS_DEBITEUR");
        await VerserAsync(cn, "rcs.Adresse", $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, ADRBS_TYPE_VOIE TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite,
                ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse FROM dbo.ADRESSE_BASE WHERE {adresses}
            """);
        await Jouer(cn, "UPDATE v2.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'V', ISLOT_DATE_CLOTURE = NULL");

        foreach (var (t, filtre) in new[] { ("dbo.EDI_IS_LOT", $"ISLOT_ID_ISLOT IN ({lots})"), ("dbo.EDI_IS_DEBITEUR", debiteurs), ("dbo.ADRESSE_BASE", adresses) })
        {
            await CopierStructure(RigDev, v2, t);
            await CopierLignes(RigDev, v2, t, filtre);
        }
        foreach (var p in new[] { "EdiIsSelectionLot", "EdiIsSelectionDebiteur", "EdiIsCloturerLot" })
            await Jouer(v2, Regex.Replace(await File.ReadAllTextAsync(Path.Combine(sourcesV2, "BaseDeDonnées", "RigDatabase", "dbo", "Stored Procedures", p + ".sql")), @"(?im)^\s*GO\s*$", ""));
        // Les procédures de la base EDI ne font que passer la main à celles du greffe (commentaires d'ExtracteurSurvInscr.cs).
        await Jouer(v2, $"UPDATE dbo.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'V', ISLOT_DATE_CLOTURE = NULL; CREATE TABLE dbo.info_greffe (code_greffe varchar(4)); INSERT INTO dbo.info_greffe VALUES ('{Greffe}');");
        await Jouer(v2, $"CREATE PROCEDURE dbo.ChargerGreffeParPartenaire @CodePartenaire varchar(50) AS SELECT '{Greffe}' AS [code greffe], 'b' AS [base sql], 's' AS [serveur sql]");
        await Jouer(v2, "CREATE PROCEDURE dbo.ChargerLotSurvInscr @CodeGreffe varchar(4) AS EXEC dbo.EdiIsSelectionLot");
        await Jouer(v2, "CREATE PROCEDURE dbo.ChargerDetailSurvInscr @CodeGreffe varchar(4) AS EXEC dbo.EdiIsSelectionDebiteur");
        await Jouer(v2, "CREATE PROCEDURE dbo.CloturerLotSurvInscr @CodeGreffe varchar(4), @IdLot int, @EtatLot varchar(2) AS EXEC dbo.EdiIsCloturerLot @IdLot, @EtatLot");

        var bin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-surveillances") + Path.DirectorySeparatorChar;
        var (code, dit) = await LancerRecues("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleSurveillances.proj"), "--nologo", "-v:q", $"-p:OutputPath={bin}", $"-p:SourcesV2={sourcesV2}");
        var sortie = Directory.CreateTempSubdirectory("rigv3-surv-").FullName;
        try
        {
            if (code == 0) (code, dit) = await LancerRecues(bin + "OracleSurveillances.exe", v2.Replace("Trust Server Certificate", "TrustServerCertificate"), sortie);
            exiger(code == 0, "témoin : ExtracteurSurvInscr.cs et EdiSerpentEdiSortant.Surveillance.cs de RIG v2 compilés tels quels et joués" + (code == 0 ? $" ({dit.Trim()})" : " : " + dit[..Math.Min(1500, dit.Length)]));
            if (code != 0) return;
            string Lu(string nom) => FluxSortants.Ansi.GetString(File.ReadAllBytes(Path.Combine(sortie, nom)));
            var (extracteur, serpent) = (Ranger(Lu("extracteur.txt")), Ranger("\n" + Lu("serpent.txt").TrimEnd('\n')));

            await using var edi = new SqlConnection(cxEdi);
            await edi.OpenAsync();
            await using var bg = new SqlConnection(cn);
            await bg.OpenAsync();
            var (nom, erreurs) = await ReponseSurveillances.EmettreAsync(edi, bg, Greffe, sortie, () => DateTime.Now, default);
            var v3 = Ranger(nom is null ? "" : Lu(nom));
            nombre = Math.Min(nombre, lots.Split(',').Length);
            var (nLots, nRecues) = (Regex.Matches(v3, "\n0601").Count, Regex.Matches(v3, "\n0602").Count);
            exiger(erreurs.Count == 0 && nLots == nombre && v3 == serpent,
                $"réponse INS_S : {nLots} lots tirés au sort (graine {graine}), {nRecues} surveillances, {v3.Length} octets identiques au code de RIG v2 2026.6.5, à l'ordre des surveillances d'un lot près" + (v3 == serpent ? "" : " -- ÉCART : " + EcartDeLigne([.. serpent.Split('\n')], [.. v3.Split('\n')])) + string.Join(" ; ", erreurs.Take(2)));
            // L'extracteur d'origine laisse passer un saut de ligne saisi dans une adresse ; la reprise 2026.6.5, et la V3, le changent en espace. L'écart n'est admis que là.
            var sauts = Convert.ToInt32(await Scalaire(v2, "SELECT COUNT(*) FROM dbo.ADRESSE_BASE WHERE CONCAT(ADRBS_PRE_ADRESSE, ADRBS_SUITE_ADRESSE, ADRBS_NOM_VOIE, ADRBS_LOCALITE_POSTALE) LIKE '%[' + CHAR(10) + CHAR(13) + ']%'"));
            exiger(v3 == extracteur || sauts > 0, $"réponse INS_S : le fichier de l'extracteur d'origine {(v3 == extracteur ? "est identique lui aussi" : $"ne diffère que par {sauts} adresse(s) saisie(s) sur plusieurs lignes")}");
            exiger(v3.Split('\n').Skip(1).All(l => l.Length >= 80) && File.Exists(Path.Combine(sortie, nom ?? "")), "réponse INS_S : lignes de 80 caractères au moins, fichier déposé dans le dossier de sortie");
            async Task<string> Etats(string cx, string t) => string.Join(" ", (await Lignes(cx, $"SELECT ISLOT_ETAT_TRAITEMENT e, COUNT(*) n, COUNT(ISLOT_DATE_CLOTURE) c FROM {t} GROUP BY ISLOT_ETAT_TRAITEMENT")).Select(l => $"{l["e"]}={l["n"]}/{l["c"]}"));
            var (e2, e3) = (await Etats(v2, "dbo.EDI_IS_LOT"), await Etats(cn, "v2.EDI_IS_LOT"));
            exiger(e2 == e3 && e3 == $"E={nombre}/{nombre}", $"réponse INS_S : les lots passent « émis » avec leur date de clôture, comme chez RIG v2 (V2 {e2}, V3 {e3})");

            async Task<string> Compte() => $"{await Scalaire(cxEdi, "SELECT COUNT(*) FROM edi.FluxSortant")} flux, {await Scalaire(cxEdi, "SELECT COUNT(*) FROM edi.FichierSortant")} fichier";
            var avant = await Compte();
            var second = await ReponseSurveillances.EmettreAsync(edi, bg, Greffe, sortie, () => DateTime.Now, default);
            // La coupure entre les deux bases : le fichier est parti, le lot est resté « validé ». Le lendemain, il est clos sans repartir.
            await Jouer(cn, "UPDATE v2.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'V' WHERE ISLOT_ID_ISLOT = (SELECT MIN(ISLOT_ID_ISLOT) FROM v2.EDI_IS_LOT)");
            var coupure = await ReponseSurveillances.EmettreAsync(edi, bg, Greffe, sortie, () => DateTime.Now.AddDays(1), default);
            exiger(second.Nom is null && coupure.Nom is null && avant == await Compte() && await Etats(cn, "v2.EDI_IS_LOT") == e3, $"réponse INS_S : rejouée, puis reprise après une coupure, sans doublon ({avant})");

            // Une surveillance sans adresse : son lot reste validé et le dit, son voisin part.
            await Jouer(cn, """
                UPDATE v2.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'V' WHERE ISLOT_ID_ISLOT IN (SELECT TOP (2) ISLOT_ID_ISLOT FROM v2.EDI_IS_LOT ORDER BY ISLOT_ID_ISLOT);
                UPDATE v2.EDI_IS_DEBITEUR SET ISDEB_ID_ADRBS = NULL, ISDEB_ID_ADRBS_CIBLE = NULL WHERE ISDEB_ID_ISLOT = (SELECT MIN(ISLOT_ID_ISLOT) FROM v2.EDI_IS_LOT);
                """);
            await Jouer(cxEdi, "DELETE FROM edi.FluxSortant");
            var melange = await ReponseSurveillances.EmettreAsync(edi, bg, Greffe, null, () => DateTime.Now, default);
            exiger(melange.Nom is not null && melange.Erreurs.Count == 1 && await Etats(cn, "v2.EDI_IS_LOT") is var m && m.Contains("V=1/") && m.Contains($"E={nombre - 1}/"), $"réponse INS_S : un lot sans adresse reste validé et le dit, son voisin est émis ({string.Join(" ", melange.Erreurs)})");
        }
        finally { Directory.Delete(sortie, true); }
    }

    /// <summary>EdiIsSelectionDebiteur.sql n'a pas d'ORDER BY : l'ordre des surveillances d'un lot est celui du plan de SQL Server. Les dossiers (0602 à 0697) de chaque lot sont rangés des deux côtés, sans toucher à leurs octets.</summary>
    private static string Ranger(string fichier) => string.Concat(Regex.Split(fichier, "(?=\n0601)").Select(lot =>
    {
        var blocs = Regex.Split(lot, "(?=\n0602|\n0698)").ToList();
        return blocs.Count < 3 ? lot : string.Concat([blocs[0], .. blocs[1..^1].Order(StringComparer.Ordinal), blocs[^1]]);
    }));
}

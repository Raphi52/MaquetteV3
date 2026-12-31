using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE TÉMOIN DES HYPOTHÈQUES MARITIMES (lot 19 du plan-30d57fd7) : le code de RIG v2 compilé tel quel (OracleV2/OracleMaritime.proj), nourri des lignes de la base V3 aux noms de colonnes de RIG v2.
/// Partagé par EchangesCheck (« --maritime ») et EcransGeneresBaseCheck (ChaineMaritime.cs). L'adresse complète est donnée au témoin toute faite : sa mise en ligne n'est pas ce qu'on compare ici.
/// </summary>
internal static class TemoinMaritime
{
    internal sealed record Envoi(byte[] Flux, byte[] Fichier, string Reference, string Nom, string TypeFlux, string Etat, string Erreur);

    /// <summary>L'inscription <paramref name="id"/> telle qu'elle est en base, pour l'envoi <paramref name="code"/>.</summary>
    internal static async Task<object> CasAsync(SqlConnection cn, string code, string greffe, int id, Func<int, Task<string>> adresse)
    {
        async Task<List<Dictionary<string, object?>>> Lire(string sql)
        {
            await using var cmd = new SqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@i", id);
            await using var r = await cmd.ExecuteReaderAsync();
            var lues = new List<Dictionary<string, object?>>();
            while (await r.ReadAsync()) lues.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, n => r.IsDBNull(n) ? null : r.GetValue(n) is DateTime d ? d.ToString("s", CultureInfo.InvariantCulture) : r.GetValue(n)));
            return lues;
        }
        var colonnes = (await Lire($"""
            SELECT i.NumeroInscription INEDT_NUM_INSCRIPTION, e.Uuid INEDT_UUID, i.Id INEDT_ID_INSCR, i.DateInscription INEDT_DATE_INSCRIPTION, i.DateEffet INEDT_DATE_EFFET, i.DatePeremption INEDT_DATE_PEREMPTION,
                   e.Etat INEDT_ETAT_TRAITEMENT, p.NumeroInscription PRECEDENTE, n.Nom BTEAU_NOM, n.NumeroEnregistrement BTEAU_NUM_ENREGISTREMENT, n.Registre BTEAU_REGISTRE, n.Port BTEAU_PORT,
                   n.DomaineCommerce BTEAU_DOMAINE_COMMERCE, n.Nationalite BTEAU_NATIONALITE, n.NomGardien BTEAU_NOM_GARDIEN, n.Jauge BTEAU_JAUGE, q.Libelle QRTMAR_QUARTIER,
                   i.MontantTotal CNEND_MONTANT_TOTAL, i.Monnaie CNEND_MONNAIE, i.TauxInteret CNEND_TAUX_INTERET, i.DateExpiration CNEND_DATE_EXPIRATION, i.AvecArticle244 CNEND_ARTICLE_244,
                   i.AvecDispositionsParticulieres CNEND_DISPOSITIONS_PARTICULIERES, (SELECT TOP (1) f.DateEffet FROM rcs.FormaliteSurete f WHERE f.IdSurete = i.Id AND f.Nature = 'Radiation' ORDER BY f.Id) RDTTL_DATE_RADIATION
            FROM rcs.Surete i LEFT JOIN rcs.EnvoiHypothequeMaritime e ON e.IdSurete = i.Id LEFT JOIN rcs.Navire n ON n.Id = i.IdNavire LEFT JOIN rcs.Surete p ON p.Id = i.IdSuretePrecedente
            LEFT JOIN {ListeDeCodes.Fermees[ListeDeCodes.QuartierMaritime]} q ON q.Code = n.Port WHERE i.Id = @i
            """)).Single();
        colonnes["actes"] = await Lire("SELECT a.TypeActe code, t.Libelle libelle, a.DateActe [date] FROM rcs.ActeSurete a LEFT JOIN rcs.TypeActeSurete t ON t.Code = a.TypeActe WHERE a.IdSurete = @i ORDER BY a.Id");
        colonnes["mentions"] = await Lire("SELECT DateEffet [date], Texte texte FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = 'Mention' ORDER BY Id");
        colonnes["notes"] = await Lire("SELECT EstDiffusable publiable, Texte texte FROM rcs.Note WHERE IdSurete = @i ORDER BY Id");
        async Task<List<Dictionary<string, object?>>> Parties(string qualite, string champs, string ordre)
        {
            var lues = await Lire($"""
                SELECT ISNULL(x.IdV2, x.Id) id, p.IdAdresse, p.IdAdresseDomicileElu, {champs} FROM rcs.PartieSureteNommee p JOIN rcs.PartieSurete x ON x.Id = p.Id
                LEFT JOIN ref.Greffe v ON v.Code = p.CodeGreffe LEFT JOIN rcs.CoproprieteNavire c ON c.Id = p.IdCoproprieteNavire WHERE p.IdSurete = @i AND p.Qualite = '{qualite}' ORDER BY {ordre}
                """);
            foreach (var p in lues)
            {
                p["adresse"] = p["IdAdresse"] is int a ? await adresse(a) : null;
                p["domicile"] = p["IdAdresseDomicileElu"] is int d ? await adresse(d) : null;
            }
            return lues;
        }
        colonnes["creanciers"] = await Parties("Creancier", "p.Civilite CREND_CIVILITE, COALESCE(NULLIF(p.Denomination, ''), p.Patronyme) CREND_NOM, p.FormeJuridique CREND_FORME_JURIDIQUE_UTI, p.Siren CREND_NUM_SIREN, p.CodeGreffe CREND_RCS_VILLE", "p.Ordre, p.Id");
        colonnes["debiteurs"] = await Parties("Debiteur", "p.Civilite DBEND_CIVILITE, p.Patronyme DBEND_PATRONYME, p.Prenoms DBEND_PRENOMS, p.FormeJuridique DBEND_FORME_JURIDIQUE_UTI, p.Denomination DBEND_DENOMINATION, p.Siren DBEND_NUM_SIREN, p.CodeGreffe DBEND_CODE_GREFFE, v.Ville ville, c.Part part", "p.Id");
        return new { code, greffe, colonnes };
    }

    /// <summary>Compile le témoin puis lui fait jouer les cas, dans l'ordre.</summary>
    internal static async Task<List<Envoi>> JouerAsync(string racine, string sourcesV2, IReadOnlyList<object> cas)
    {
        var bin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-maritime") + Path.DirectorySeparatorChar;
        await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleMaritime.proj"), "--nologo", "-v:q", $"-p:OutputPath={bin}", $"-p:SourcesV2={sourcesV2}");
        var dossier = Directory.CreateTempSubdirectory("rigv3-maritime-").FullName;
        try
        {
            var entree = Path.Combine(dossier, "cas.json");
            await File.WriteAllTextAsync(entree, JsonSerializer.Serialize(cas));
            await Lancer(bin + "OracleMaritime.exe", entree, dossier);
            return [.. Enumerable.Range(0, cas.Count).Select(n =>
            {
                var t = File.ReadAllText(Path.Combine(dossier, n + ".txt")).Split('\n', 5);
                return new Envoi(File.ReadAllBytes(Path.Combine(dossier, n + ".flux")), File.ReadAllBytes(Path.Combine(dossier, n + ".fichier")), t[0], t[1], t[2], t[3], t[4]);
            })];
        }
        finally { Directory.Delete(dossier, true); }
    }

    private static async Task Lancer(string exe, params string[] arguments)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
        var (sortie, erreur) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new InvalidOperationException($"{Path.GetFileName(exe)} : {await sortie}{await erreur}");
    }
}

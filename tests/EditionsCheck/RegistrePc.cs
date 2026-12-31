using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.Editions;

// LE REGISTRE DES PROCEDURES COLLECTIVES (LISTEPC, LOT2_REG_PC ; lot 39 du plan-9ec7f16d) : « --registre-pc ». Toutes les demandes de RIG v2 depuis 2025 : leur requete, reconnue puis reecrite par la V3, est la
// meme ; les registres dont RIG v2 a garde le document (Word) : les procedures relues par la V3, le PDF compare mot a mot.
internal static partial class Programme
{
    /// <summary>Ce que la V3 ne reprend pas : la recherche par organes et date d'ouverture (une demande depuis 2025).</summary>
    private const int DemandeParOrganes = 6634828;

    private static async Task RegistrePcAsync(SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== LOT2_REG_PC : le registre des procédures collectives");
        var (toutes, gardees, reconnues) = (new List<(int Demande, int Edition, string Sql)>(), new List<(int Demande, int Edition, string Numero)>(), 0);
        await using (var cmd = new SqlCommand("""
            SELECT d.DMND_ID_DMND, e.DMNED_ID_DMNED, CONVERT(nvarchar(max), e.DMNED_PARAMETRE_GENERATION), CASE WHEN g.GDRG_NUM_DOCUMENT IS NULL THEN '' ELSE CONVERT(varchar(64), e.DMNED_NUM_DOCUMENT_EDITION) END
            FROM dbo.DEMANDE AS d JOIN dbo.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.DMND_ID_DMND LEFT JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION AND g.GDRG_FICHIER IS NOT NULL
            WHERE d.DMND_CODE_PROSS = 'LISTEPC' AND d.DMND_DATE_CREATION >= '20250101' AND e.DMNED_CODE_MAQUETTE = 'LOT2_REG_PC' ORDER BY d.DMND_ID_DMND
            """, v2))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
            {
                toutes.Add((r.GetInt32(0), r.GetInt32(1), MoteurModelesHtml.ListeParametres(r.GetString(2)).First(p => p.Key.Equals("SQL", StringComparison.OrdinalIgnoreCase)).Value));
                if (r.GetString(3).Length > 0) gardees.Add((r.GetInt32(0), r.GetInt32(1), r.GetString(3)));
            }
        var choix = toutes.ToDictionary(t => t.Edition, t => RegistreDesPc.Lire(t.Sql));
        foreach (var t in toutes)
            if (choix[t.Edition] is not null) reconnues++;
            else if (t.Demande != DemandeParOrganes) Console.WriteLine($"INFO  : demande {t.Demande} : requête non reconnue");
        Exiger(toutes.Count > 0 && reconnues == toutes.Count(t => t.Demande != DemandeParOrganes),
               $"LOT2_REG_PC : {reconnues} demandes sur {toutes.Count} depuis 2025 ont la requête que la V3 écrit (la recherche par organes et date d'ouverture, une demande, n'est pas reprise)");
        Console.WriteLine("       types : " + string.Join(", ", choix.Values.OfType<RegistreDesPc.Choix>().GroupBy(c => c.Fonction.Length > 0 ? $"{c.Type} pour un organe" : c.Type).Select(g => $"{g.Key} {g.Count()}")));

        var lus = gardees.Where(g => choix[g.Edition] is not null).ToList();
        Exiger(lus.Count > 0, $"LOT2_REG_PC : {lus.Count} registres de RIG v2 encore gardés");
        if (lus.Count == 0) return;
        await using var jetable = await BaseJetable.CreerAsync("RegistrePc");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        await SqlAsync(cn, "CREATE SCHEMA v2");
        await SqlAsync(cn, "CREATE SCHEMA rcs");
        string[] dates = ["OUVERTURE", "SOLUTION", "SAUVEGARDE", "CLOTURE", "RETABL_PROF", "TRAITEMENT_SORTIE_CRISE"];
        var periode = string.Join(" OR ", lus.Select(g => choix[g.Edition]!).SelectMany(c => dates.Select(d => $"PRCLL_DATE_{d} BETWEEN '{c.Du:yyyyMMdd}' AND '{c.Au:yyyyMMdd}'")));
        var pc = $"SELECT PRCLL_ID_PRCLL FROM dbo.PROCEDURE_COLLECTIVE WHERE {periode}";
        await RecopierAsync(v2, $"SELECT * FROM dbo.PROCEDURE_COLLECTIVE WHERE {periode}", cn, "pcol.ProcedureCollective");
        await RecopierAsync(v2, $"SELECT * FROM dbo.ETRE_JUGE_COMM WHERE ETJCM_ID_PRCLL IN ({pc})", cn, "pcol.JugeDesigne");
        await RecopierAsync(v2, $"SELECT * FROM dbo.GERER_PC WHERE GRRPC_ID_PRCLL IN ({pc})", cn, "pcol.MandataireDesigne");
        await RecopierAsync(v2, $"SELECT * FROM dbo.CHIFFRES_PC WHERE CHFPC_ID_PRCLL IN ({pc})", cn, "pcol.ChiffresProcedure");
        await RecopierAsync(v2, "SELECT * FROM dbo.JUGE", cn, "pcol.Juge");
        await RecopierAsync(v2, "SELECT * FROM dbo.MANDATAIRE_PC", cn, "pcol.MandataireNomme");
        await RecopierAsync(v2, $"SELECT * FROM dbo.INSTANCE WHERE INSTN_ID_PRCLL IN ({pc})", cn, "pcol.Instance");
        await RecopierAsync(v2, $"SELECT APPAF_ID_APPAF AS Id, APPAF_ID_INSTN AS IdInstance, APPAF_ID_ADNC AS IdAudience FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN IN (SELECT INSTN_ID_INSTN FROM dbo.INSTANCE WHERE INSTN_ID_PRCLL IN ({pc}))", cn, "pcol.AppelAffaire");
        await RecopierAsync(v2, "SELECT AUDNC_ID_ADNC AS Id, AUDNC_DATE AS DateAudience FROM dbo.AUDIENCE_CABINET", cn, "pcol.Audience");
        await RecopierAsync(v2, $"SELECT ADRBS_ID_ADRBS AS Id, ADRBS_CODE_POSTAL AS CodePostal, ADRBS_LOCALITE_POSTALE AS Localite FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN (SELECT PRCLL_ID_ADRBS FROM dbo.PROCEDURE_COLLECTIVE WHERE {periode})", cn, "rcs.Adresse");
        await RecopierAsync(v2, $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(", ", lus.Select(g => g.Edition))})", cn, "v2.DEMANDE_EDITION");
        var identiques = 0;
        foreach (var (demande, id, numero) in lus)
        {
            var date = await DateDocumentV2Async(v2, numero);
            await SqlAsync(cn, $"UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = NULL WHERE DMNED_ID_DMNED = {id}");
            var offerte = (await RegistreDesPc.FabricablesAsync(cn, [id], CancellationToken.None)).Contains(id);
            var pdfV3 = (await RegistreDesPc.DocumentAsync(cn, id, date, CancellationToken.None))?.Contenu;
            var pdfV2 = PdfParWord((await DocumentV2Async(v2, numero))!, sortie);
            if (pdfV2 is null || pdfV3 is null) { Console.WriteLine($"INFO  : demande {demande} : un des deux documents manque"); continue; }
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"LOT2_REG_PC-{demande}-v2.pdf"), pdfV2);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"LOT2_REG_PC-{demande}-v3.pdf"), pdfV3);
            var (manquent, deTrop, mots) = Ecarts(MotsPdf(pdfV2).Select(m => m.Texte), MotsPdf(pdfV3).Select(m => m.Texte));
            // Les heures « 00:00:00 » du document Word debordent de leur colonne : elles n'y sont pas visibles. Une audience ajoutee depuis a une procedure change la « prochaine audience » : la donnee, pas l'etat.
            manquent = [.. manquent.Where(m => !m.StartsWith("00:00:00", StringComparison.Ordinal))];
            bool Audience(string m) => DateTime.TryParseExact(m.Split('×')[0], "dd/MM/yyyy", null, System.Globalization.DateTimeStyles.None, out var a) && a > date;
            var refixees = deTrop.Where(Audience).ToList();
            if (refixees.Count <= 1 && manquent.Count <= refixees.Count && manquent.All(Audience)) (manquent, deTrop) = ([], [.. deTrop.Where(m => !Audience(m))]);
            else refixees = [];
            var ecart = (manquent.Count + deTrop.Count == 0 ? "" : $"manquent {string.Join(", ", manquent.Take(40))} ; en trop {string.Join(", ", deTrop.Take(40))}") + (offerte ? "" : " ; non offerte à Visualiser");
            if (ecart.Length == 0) identiques++;
            Console.WriteLine($"INFO  : registre {demande} : {(ecart.Length == 0 ? $"identique ({mots} mots{(refixees.Count == 0 ? "" : ", une prochaine audience fixée depuis")})" : $"{ecart} ({mots} mots)")}");
        }
        Exiger(identiques == lus.Count, $"LOT2_REG_PC : {identiques}/{lus.Count} registres gardés par RIG v2 identiques mot à mot");
    }
}

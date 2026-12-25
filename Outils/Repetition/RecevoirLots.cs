using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Repetition;

/// <summary>
/// « rejouer-lots --reception dossier » (lot 6 du plan-30d57fd7, 25/12/2026) : les lots d'une facturation ne sont plus rouverts, ils sont RECUS. Leurs lignes sont effacees de la base V3, le
/// fichier du partenaire est refait -- depuis les flux de RIG v2 quand EDI_GREFFE_2025 les garde, sinon depuis les lignes que RIG v2 en a recues --, depose dans le dossier de reception, et le
/// SERVEUR le prend de lui-meme (Echanges:Inscriptions:Greffes = 3801, Echanges:Inscriptions:DossierReception = ce dossier). Le rejeu continue sur ce qu'il a ecrit.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string Edi = @"Server=SQL-DEV\DEV;Database=EDI_GREFFE_2025;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";

    private static string LigneFixe(string code, ChampFixe[] champs, Func<string, string> valeur)
    {
        var ligne = new string(' ', 2560).ToCharArray();
        code.CopyTo(0, ligne, 0, 2);
        foreach (var c in champs.Where(c => c.Nom != "CodeEnregistrement"))
        {
            var v = valeur(c.Nom).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
            if (v.Length > c.Longueur) v = v[..c.Longueur];
            (c.SansZeros ? v.PadLeft(c.Longueur, '0') : v.PadRight(c.Longueur)).CopyTo(0, ligne, c.Debut, c.Longueur);
        }
        return new string(ligne);
    }

    /// <summary>Recoit les lots de cette facturation ; rend les identifiants V3 de ses inscriptions et de ses lots, par leur numero, et l'adresse recue de chaque debiteur.</summary>
    private static async Task<(Dictionary<string, (int Id, int Adresse)> Inscriptions, Dictionary<string, int> Lots, bool Flux)> RecevoirLotsAsync(SqlConnection v2, SqlConnection v3, List<Dictionary<string, object?>> lots,
        string dossier, TextWriter sortie)
    {
        var ids = $"[{string.Join(',', lots.Select(l => l["IMLOT_ID_IMLOT"]))}]";
        const string lignes = """
            SELECT l.IMLOT_NUMERO_EDI, l.IMLOT_DATE_ARRIVEE, c.IMCRN_NUMERO_EDI, c.IMCRN_NOM, c.IMCRN_GROUPE_APPARTENANCE, c.IMCRN_DATE_DERNIERE_MODIFICATION, i.IMINS_NUMERO_EDI, i.IMINS_REFERENCE_CONTRAT, i.IMINS_TYPE_INSCRIPTION,
                t.R_TYPEINSCRI_PARIS, d.IMDEB_NUMERO_EDI, d.IMDEB_ACTIVITE, d.IMDEB_LIBELLE_FORME_JURI, f.R_FORMEJURID_EXPERIAN, o.*, a.*, b.ADRBS_NUM_VOIE CNUM, b.ADRBS_TYPE_VOIE CTYPE, b.ADRBS_NOM_VOIE CVOIE,
                b.ADRBS_CODE_POSTAL CCP, b.ADRBS_LOCALITE_POSTALE CVILLE, b.ADRBS_SUITE_ADRESSE CSUITE
            FROM dbo.EDI_IM_INSCRIPTION i JOIN dbo.EDI_IM_LOT l ON l.IMLOT_ID_IMLOT = i.IMINS_ID_IMLOT JOIN dbo.EDI_IM_CREANCIER c ON c.IMCRN_ID_IMCRN = l.IMLOT_ID_IMCRN
            JOIN dbo.EDI_IM_DEBITEUR d ON d.IMDEB_ID_IMINS = i.IMINS_ID_IMINS AND d.IMDEB_NUM_ORDRE = 1 JOIN dbo.EDI_IM_ORIGINE o ON o.IMORI_ID_IMINS = i.IMINS_ID_IMINS
            LEFT JOIN dbo.ADRESSE_BASE a ON a.ADRBS_ID_ADRBS = o.IMORI_ID_ADRBS LEFT JOIN dbo.ADRESSE_BASE b ON b.ADRBS_ID_ADRBS = c.IMCRN_ID_ADRBS
            LEFT JOIN dbo.TYPE_INSCRIPTION t ON t.R_TYPEINSCRI_VALEUR = i.IMINS_TYPE_INSCRIPTION LEFT JOIN dbo.FORME_JURIDIQUE_UTI f ON f.R_FORMEJURID_VALEUR = d.IMDEB_FORME_JURIDIQUE_UTI
            WHERE l.IMLOT_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@l)) ORDER BY i.IMINS_ID_IMINS
            """;
        await using var rig = new SqlConnection(Edi.Replace("EDI_GREFFE_2025", "RIG_DEV", StringComparison.Ordinal));
        await rig.OpenAsync();
        var recues = await LireAsync(rig, lignes, ("@l", ids));
        var arrivee = (DateTime)recues[0]["IMLOT_DATE_ARRIVEE"]!;

        await using var edi = new SqlConnection(Edi);
        await edi.OpenAsync();
        var flux = new List<XElement>();
        foreach (var f in await LireAsync(edi, "SELECT FLUENT_FLUX X FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'INS_M' AND FLUENT_CODE_GREFFE = '3801' AND FLUENT_FLUX IS NOT NULL AND FLUENT_DATE_CREATION BETWEEN DATEADD(day, -3, @d) AND DATEADD(day, 5, @d) ORDER BY FLUENT_ID_FLUENT",
                     ("@d", arrivee)))
            flux.Add(XDocument.Parse(Encoding.UTF8.GetString((byte[])f["X"]!).TrimStart('\uFEFF')).Root!);
        var numeros = lots.Select(l => T(l, "IMLOT_NUMERO_EDI")).ToHashSet(StringComparer.Ordinal);
        var siens = flux.Where(x => x.Name.LocalName == "LigneInscription" && numeros.Contains("E" + x.Element("NumLot")?.Value.TrimStart('0'))).ToList();
        var garde = siens.Count == recues.Count;
        static string Jour8(object? d) => d is DateTime t ? t.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "";
        var texte = new List<string> { ("01" + "PUBLICITES".PadRight(25) + Jour8(arrivee)).PadRight(2560) };
        var parCreancier = recues.GroupBy(r => T(r, "IMCRN_NUMERO_EDI")).Select(g => g.First());
        texte.AddRange(parCreancier.Select(c => LigneFixe("10", InscriptionsRecues.ChampsRequerant, nom =>
        {
            var suite = T(c, "CSUITE");
            return nom switch
            {
                "IdentifiantRequerant" => T(c, "IMCRN_NUMERO_EDI"), "RaisonSoc1" => T(c, "IMCRN_NOM"), "CptAdresse" => suite, "NumVoie" => T(c, "CNUM"), "TypeVoie" => T(c, "CTYPE"), "NomVoie" => T(c, "CVOIE"),
                "CodePostal" => T(c, "CCP"), "BureauDistributeur" => T(c, "CVILLE"), "GroupeAppartenance" => T(c, "IMCRN_GROUPE_APPARTENANCE"), "DateDerniereModification" => Jour8(c["IMCRN_DATE_DERNIERE_MODIFICATION"]), _ => "",
            };
        })));
        if (garde) texte.AddRange(siens.Select(x => LigneFixe("50", InscriptionsRecues.ChampsInscription, nom => x.Element(nom)?.Value ?? "")));
        else
            texte.AddRange(recues.Select(r => LigneFixe("50", InscriptionsRecues.ChampsInscription, nom =>
            {
                var physique = T(r, "IMORI_CIVILITE") != "PM";
                return nom switch
                {
                    "NumRequerant" => T(r, "IMCRN_NUMERO_EDI"), "NumLot" => T(r, "IMLOT_NUMERO_EDI")[1..], "NumPublication" => T(r, "IMINS_NUMERO_EDI"), "NumINSEE" => T(r, "IMORI_NUM_SIREN"), "CodeGreffe" => "3801",
                    "NumDebiteur" => T(r, "IMDEB_NUMERO_EDI"), "RefContrat" => T(r, "IMINS_REFERENCE_CONTRAT"), "StatutDebiteur" => physique ? "A" : "S",
                    "RaisonSoc1" => physique ? T(r, "IMORI_PATRONYME") : T(r, "IMORI_DENOMINATION"), "RaisonSoc2" => physique ? T(r, "IMORI_PRENOMS") : "",
                    "CptAdresse" => T(r, "ADRBS_SUITE_ADRESSE"), "NumVoie" => (T(r, "ADRBS_NUM_VOIE") + " " + T(r, "ADRBS_COMPLEMENT_NO")).Trim(), "TypeVoie" => T(r, "ADRBS_TYPE_VOIE"), "NomVoie" => T(r, "ADRBS_NOM_VOIE"),
                    "CodePostal" => T(r, "ADRBS_CODE_POSTAL"), "BureauDistributeur" => T(r, "ADRBS_LOCALITE_POSTALE"), "Activite" => T(r, "IMDEB_ACTIVITE"), "CodeFormeJuri" => T(r, "R_FORMEJURID_EXPERIAN").Split(';')[0],
                    "LibelleFormeJuri" => T(r, "IMDEB_LIBELLE_FORME_JURI"), "TypeOperation" => "I", "TypePublicite" => T(r, "R_TYPEINSCRI_PARIS"),
                    "Montant" => r["IMORI_MONTANT_TOTAL"] is { } m && Convert.ToDecimal(m, CultureInfo.InvariantCulture) is > 0 and var v ? ((long)(v * 100)).ToString(CultureInfo.InvariantCulture) : "",
                    "Devise" => T(r, "IMORI_MONNAIE"), "DateFinContrat" => Jour8(r["IMORI_DATE_EXPIRATION"]), "DescriptionBien" => T(r, "IMORI_DESCRIPTION_BIEN"), _ => "",
                };
            })));
        texte.Add("99".PadRight(2560));

        // Ce que la base V3 en avait par la copie s'efface : seules les lignes que le fichier ecrira serviront.
        await ExecuterSqlAsync(v3, """
            DECLARE @i TABLE (Id int); INSERT INTO @i SELECT IMINS_ID_IMINS FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@l));
            DELETE FROM v2.EDI_IM_DEBITEUR WHERE IMDEB_ID_IMINS IN (SELECT Id FROM @i); DELETE FROM v2.EDI_IM_ORIGINE WHERE IMORI_ID_IMINS IN (SELECT Id FROM @i);
            DELETE FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMINS IN (SELECT Id FROM @i); DELETE FROM v2.EDI_IM_LOT WHERE IMLOT_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@l));
            """, ("@l", ids));
        var depot = Directory.CreateDirectory(Path.Combine(dossier, InscriptionsRecues.CodeMasse)).FullName;
        var nom = $"INS_M_{lots[0]["IMLOT_ID_DMND"] ?? lots[0]["IMLOT_ID_IMLOT"]}_{Guid.NewGuid():N}.rcv";
        var octets = Encoding.GetEncoding(1252).GetBytes(string.Join("\r\n", texte) + "\r\n\0");
        await File.WriteAllBytesAsync(Path.Combine(depot, nom + ".tmp"), octets);
        File.Move(Path.Combine(depot, nom + ".tmp"), Path.Combine(depot, nom));
        sortie.WriteLine($"  fichier depose : {recues.Count} inscriptions, {lots.Count} lots, {(garde ? "refait des flux de RIG v2" : "refait des lignes recues par RIG v2 (flux purges)")}.");

        var limite = DateTime.UtcNow.AddMinutes(5);
        while (true)
        {
            var lues = await LireAsync(v3, """
                SELECT i.IMINS_NUMERO_EDI N, i.IMINS_ID_IMINS I, d.IMDEB_ID_ADRBS A, l.IMLOT_NUMERO_EDI L, l.IMLOT_ID_IMLOT IL FROM v2.EDI_IM_INSCRIPTION i JOIN v2.EDI_IM_LOT l ON l.IMLOT_ID_IMLOT = i.IMINS_ID_IMLOT
                JOIN v2.EDI_IM_DEBITEUR d ON d.IMDEB_ID_IMINS = i.IMINS_ID_IMINS WHERE l.IMLOT_NUMERO_EDI IN (SELECT value FROM OPENJSON(@n))
                """, ("@n", System.Text.Json.JsonSerializer.Serialize(numeros)));
            if (lues.Count >= recues.Count)
                return (lues.ToDictionary(l => T(l, "N"), l => ((int)l["I"]!, (int)l["A"]!)), lues.GroupBy(l => T(l, "L")).ToDictionary(g => g.Key, g => (int)g.First()["IL"]!), garde);
            if (DateTime.UtcNow > limite) throw new TimeoutException($"Le serveur n'a pas recu {nom} en cinq minutes ({lues.Count}/{recues.Count} inscriptions) : Echanges:Inscriptions:Greffes et DossierReception ?");
            await Task.Delay(2000);
        }
    }
}

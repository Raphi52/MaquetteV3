using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.Socle;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER DE VRAIS ENVOIS DE DOCUMENTS JUDICIAIRES (demande GEDJUD_EDITION de RIG v2, celle du processus) DANS LA V3 et comparer (lot 25 du plan-9ec7f16d,
/// 24/12/2026) : la reference est la copie de RIG v2 du jeu a soi (demandes-a-soi --judiciaires). Les fichiers des documents sont restes dans VidiGED, que RIG_DEV
/// n'a pas : une vraie expedition de la copie en tient lieu, rangee comme la reprise de la GED (GedGreffe.ReprendreAsync) ; puis « Envoyer par e-mail » part par la route du serveur, avec
/// les documents, destinataires, objet, texte, modele et copie conforme de l'agent. Compares : la demande du processus, celles des affaires, leur sequenceur,
/// les editions et leurs courriels. Rien ne part : le serveur du jeu a ses envois eteints.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> DiffusionJudiciaireAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur")
            || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI, sur le SQL Server que RIGV3_SQL vise.");
            return 2;
        }
        chaine.InitialCatalog = J("copie");
        await using var v2 = new SqlConnection(chaine.ConnectionString);
        await v2.OpenAsync();
        chaine.InitialCatalog = J("baseV3");
        await using var v3 = new SqlConnection(chaine.ConnectionString);
        await v3.OpenAsync();

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'GEDJUD_EDITION' AND DMND_ETAT_DEMANDE = 'V' AND DMND_NUM_INDICATIF IS NULL", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas la demande validee d'un envoi de documents judiciaires (GEDJUD_EDITION sans affaire) de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var affaires = await LireAsync(v2, """
            SELECT x.* FROM dbo.DEMANDE AS x WHERE x.DMND_CODE_PROSS = 'GEDJUD_EDITION' AND x.DMND_NUM_INDICATIF IS NOT NULL AND x.DMND_ID_UTLST = @u
              AND x.DMND_DATE_CREATION BETWEEN @c AND DATEADD(second, 5, @v) ORDER BY x.DMND_ID_DMND
            """, ("@u", d["DMND_ID_UTLST"]), ("@c", d["DMND_DATE_CREATION"]), ("@v", d["DMND_DATE_VALIDATION"]));
        var nees = new List<Dictionary<string, object?>>();
        foreach (var a in affaires.ToList())
        {
            var siennes = await LireAsync(v2, "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED", ("@d", a["DMND_ID_DMND"]));
            // Le tableau des editions annule puis rouvert : la premiere demande de l'affaire reste, validee, sans aucune edition.
            if (siennes.Count == 0) { affaires.Remove(a); sortie.WriteLine($"  {T(a, "DMND_ID_DMND")} : demande sans édition, laissée par un premier essai de l'agent, écartée"); }
            nees.AddRange(siennes);
        }
        if (nees.Count == 0) { sortie.WriteLine($"{idDemande} : aucune edition dans la copie."); return 2; }

        // Les documents envoyes, dans leur ordre, retrouves dans la GED judiciaire par leur libelle et leur affaire.
        var documents = new List<string>();
        foreach (var e in nees.DistinctBy(e => T(e, "DMNED_NUM_DOCUMENT_EDITION")))
        {
            var index = (await LireAsync(v3, "SELECT TOP (1) CONVERT(varchar(36), VGIDX_GUID_DOCUMENT) AS n FROM v2.VIDIGED_INDEX WHERE VGIDX_LIBELLE = @l AND VGIDX_ID_ENTITE = @i ORDER BY VGIDX_ID_VGIDX DESC",
                ("@l", e["DMNED_LIBELLE_DOCUMENT"]), ("@i", int.Parse(T(e, "DMNED_VALEUR_ID_SOURCE"), CultureInfo.InvariantCulture)))).SingleOrDefault();
            if (index is null) { sortie.WriteLine($"{idDemande} : le document « {T(e, "DMNED_LIBELLE_DOCUMENT")} » n'est plus dans la GED judiciaire de RIG v2."); return 2; }
            documents.Add(T(index, "n"));
            await ExecuterSqlAsync(v3, """
                INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE, GDRG_VIDIGED_X)
                SELECT TOP (1) @n, 'pdf', g.GDRG_FICHIER, g.GDRG_NOM_FICHIER, g.GDRG_REFERENCE, 'rejeu', g.GDRG_DATE_ARCHIVAGE, g.GDRG_VIDIGED_X
                FROM v2.GED_RIG AS g JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_NUM_DOCUMENT_EDITION = g.GDRG_NUM_DOCUMENT
                WHERE g.GDRG_EXTENSION = 'pdf' AND g.GDRG_FICHIER IS NOT NULL AND e.DMNED_LIBELLE_DOCUMENT LIKE '% EXPEDITION' AND NOT EXISTS (SELECT 1 FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n)
                ORDER BY e.DMNED_ID_DMNED DESC;
                INSERT INTO sed.DocumentGed (Numero, Libelle, Extension, Taille, Empreinte, Origine, Reference, IdSource, TypeEntite, IdEntite, DateDocument, RangeLe, RangePar, GuidVidiged)
                SELECT TOP (1) g.GDRG_NUM_DOCUMENT, x.VGIDX_LIBELLE, 'pdf', DATALENGTH(g.GDRG_FICHIER), HASHBYTES('SHA2_256', CONVERT(varbinary(max), g.GDRG_FICHIER)), 'REPRIS',
                       'VIDIGED_INDEX.VGIDX_GUID_DOCUMENT', x.VGIDX_ID_VGIDX, NULL, NULL, x.VGIDX_DATE_RECEPTION, SYSDATETIME(), 'rejeu', x.VGIDX_GUID_DOCUMENT
                FROM v2.GED_RIG AS g JOIN v2.VIDIGED_INDEX AS x ON x.VGIDX_GUID_DOCUMENT = TRY_CONVERT(uniqueidentifier, g.GDRG_NUM_DOCUMENT)
                WHERE g.GDRG_NUM_DOCUMENT = @n AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed WHERE Numero = @n);
                """, ("@n", T(index, "n")));
        }
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        // L'envoi est celui de l'agent de RIG v2, avec ses droits.
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", T((await LireAsync(v2, "SELECT UTLST_LOGIN FROM dbo.UTILISATEUR WHERE UTLST_ID_UTLST = @u", ("@u", d["DMND_ID_UTLST"]))).Single(), "UTLST_LOGIN"));

        var un = nees[0];
        var destinataires = nees.Where(e => T(e, "DMNED_NUM_DOCUMENT_EDITION") == T(un, "DMNED_NUM_DOCUMENT_EDITION"))
            .Select(e => new DestinataireGed(T(e, "DMNED_DESIGNATION_DESTINATAIRE"), T(e, "DMNED_ADRESSE_MAIL_DESTINATAIRE"))).ToArray();
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM v2.DEMANDE")).Single()["d"];
        var copie = T(un, "DMNED_PARAMETRAGE_COPIE_CONFORME");
        var reponse = await http.PostAsJsonAsync(RoutesGed.Pour(RoutesGed.Diffuser, J("greffe")), new DiffusionGed([.. documents], destinataires, un["DMNED_EMAIL_SUJET"] as string ?? "",
            un["DMNED_EMAIL_CORPS"] as string ?? "", T(un, "DMNED_EMAIL_TYPE"), copie.Length > 0 ? copie : null), web);
        sortie.WriteLine($"GEDJUD_EDITION {idDemande} ({documents.Count} document(s), {destinataires.Length} destinataire(s), copie conforme « {copie} ») : {(int)reponse.StatusCode}");
        var neuves = await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'GEDJUD_EDITION' ORDER BY DMND_ID_DMND", ("@n", borne));
        if (!reponse.IsSuccessStatusCode || neuves.Count == 0) { sortie.WriteLine("  REFUSEE par la V3 : " + await reponse.Content.ReadAsStringAsync()); return 1; }

        var ecarts = await ComparerLignesAsync(v2, v3, jour, "DEMANDE", [d], [.. neuves.Where(n => n["DMND_NUM_INDICATIF"] is null)], sortie);
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DEMANDE (affaire)", affaires, [.. neuves.Where(n => n["DMND_NUM_INDICATIF"] is not null)], sortie);
        static string Ids(IEnumerable<Dictionary<string, object?>> l, string c) => string.Join(",", l.Select(x => x[c]).DefaultIfEmpty(0));
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DOSSIER_DEMANDE",
            await LireAsync(v2, $"SELECT DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND IN ({idDemande},{Ids(affaires, "DMND_ID_DMND")}) ORDER BY 1, 2"),
            await LireAsync(v3, $"SELECT DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND IN ({Ids(neuves, "DMND_ID_DMND")}) ORDER BY 1, 2"), sortie);
        var produites = await LireAsync(v3, $"SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({Ids(neuves, "DMND_ID_DMND")}) ORDER BY DMNED_ID_DMNED");
        // La copie dit l'etat d'APRES l'envoi : l'edition n'attend plus son courriel (DMNED_ENVOI_PAR_MAIL a 0) et la copie n'a pas de ligne de la file. En V3 le
        // courriel attend le passage de la file, qui fait de meme (EnvoiDesDocuments) : le drapeau et la presence d'un courriel par edition se verifient ici.
        if (produites.Any(p => !Vrai(p["DMNED_ENVOI_PAR_MAIL"]))) { ecarts++; sortie.WriteLine("  ECART DEMANDE_EDITION : une edition n'attend pas son courriel"); }
        foreach (var n in nees) n.Remove("DMNED_ENVOI_PAR_MAIL");
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DEMANDE_EDITION", nees, produites, sortie);
        var courriels = await LireAsync(v3, $"SELECT DMEEE_TO FROM v2.DEMANDE_EDITION_EMAIL WHERE DMEEE_ID_DMNED IN ({Ids(produites, "DMNED_ID_DMNED")}) ORDER BY DMEEE_ID_DMNED");
        if (!courriels.Select(c => T(c, "DMEEE_TO")).SequenceEqual(nees.Select(n => T(n, "DMNED_ADRESSE_MAIL_DESTINATAIRE")), StringComparer.OrdinalIgnoreCase))
        { ecarts++; sortie.WriteLine($"  ECART DEMANDE_EDITION_EMAIL : {courriels.Count} courriel(s) prepare(s) pour {nees.Count} edition(s), ou une autre adresse"); }
        sortie.WriteLine($"  GEDJUD_EDITION {idDemande} : {ecarts} ecart(s) sur {nees.Count} edition(s)");
        return ecarts == 0 ? 0 : 4;
    }
}

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;

// LES ACTES DÉPOSÉS À L'INPI ET LEURS RÉGULARISATIONS (lot 15 du plan-9ec7f16d) : « EchangesCheck --actes [n] ».
// 1. Sans données réelles : réception, refus et leurs jumeaux, régularisation, reprise après une coupure, extinction par défaut.
// 2. Avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (lecture seule) : n dépôts et n régularisations de 2025-2026 tirés au sort (HASHBYTES), dont le zip
//    est refait à partir du XML que RIG v2 a gardé ; comparés à la ligne DEMAT_DAS colonne à colonne (XML fonctionnel et de paiement compris),
//    à la demande, à l'affaire, aux pièces et à la référence de son flux dans EDI_GREFFE_2025.
internal static partial class BancDemat
{
    private static byte[] ZipActe(XElement das, List<(int Id, string Nom, string Type, string Etat, string? Le)> documents, string? sans = null)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            void Ecrire(string nom, byte[] octets) { using var s = zip.CreateEntry(nom).Open(); s.Write(octets); }
            void Xml(string nom, XElement xml) => Ecrire(nom, Encoding.UTF8.GetBytes(xml.ToString(SaveOptions.DisableFormatting)));
            Xml("das_inpi.xml", das);
            Xml("acte_deposit.xml", new XElement("ActeDeposit", das.Element("acteDeposit")!.Elements()));
            Xml("pieces_jointes.xml", new XElement("ArrayOfAttachment", documents.Select(d => new XElement("Attachment", new XElement("id", d.Id), new XElement("nomDocument", d.Nom),
                new XElement("typeDocument", d.Type), new XElement("documentExtension", "pdf"), new XElement("compliance", d.Etat), d.Le is null ? null : new XElement("created", d.Le)))));
            foreach (var d in documents.Where(d => d.Type != sans)) Ecrire($"{d.Id}-{d.Nom}", Pdf(d.Type));
        }
        return buffer.ToArray();
    }

    private static XElement Acte(int id, string liasse = "A00000000001", string centre = "G3801", string siren = "123456789", string? national = null) => XElement.Parse($"""
        <DasInpi><id>{id}</id><acteDeposit><id>{id + 1000}</id><companyName>ESSAI</companyName><referenceMandataire>REF {id}</referenceMandataire><siren>{siren}</siren>
        <numNat>{national ?? liasse}</numNat><content><declarant><individu><descriptionPersonne><nom>FICTIF</nom><prenoms><string>Paul</string><string>Jean</string></prenoms></descriptionPersonne>
        <adresseDomicile><commune>GRENOBLE</commune><codePostal>38000</codePostal></adresseDomicile><contact><mail>essai@example.invalid</mail></contact></individu></declarant>
        <depotActes><codesDepotActes><string>11</string></codesDepotActes></depotActes></content><created>2026-02-02T07:56:35+01:00</created>
        <liasseNumber>{liasse}</liasseNumber><greffesCarts><total>919</total></greffesCarts></acteDeposit><partnerCenter><code>{centre}</code></partnerCenter></DasInpi>
        """);

    private static readonly List<(int, string, string, string, string?)> PiecesActe =
        [(1, "synthese.pdf", "PJ_99", "", "2026-02-02"), (2, "recu.pdf", "PJ_95", "", "2026-02-02"), (3, "acte.pdf", "PJ_153", "", "2026-02-02")];

    private static async Task ActesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, string pieces, string racineTest,
        DematReception eteinte, DematReception active, int parType, Action<bool, string> exiger)
    {
        var boite = Directory.CreateDirectory(Path.Combine(racineTest, DematActes.Code)).FullName;
        await File.WriteAllBytesAsync(Path.Combine(boite, "3801_DAS_7001.zip"), ZipActe(Acte(7001), PiecesActe));
        exiger(!eteinte.FichiersEnAttente(Greffe).Any(f => f.Contains("_DAS_")) && active.FichiersEnAttente(Greffe).Count(f => f.Contains("_DAS_")) == 1, "INPI_DAS : éteint par défaut, pris quand le greffe est activé");
        foreach (var f in Directory.GetFiles(boite)) File.Delete(f);

        async Task<string> Jouer(int id, byte[] zip, bool maj = false)
        {
            var recu = await DematActes.RecevoirAsync(commune, Greffe, maj ? DematActes.Maj : DematActes.Code, $"3801_DAS_{(maj ? "MAJ_" : "")}{id}.zip", zip, null, default);
            return recu.Erreur ?? string.Join(" ", await DematActes.IntegrerAsync(commune, greffe, Greffe, pieces, new DistributeurNumeros(), default));
        }
        async Task<int> N(string table) => (int)(await Scalaire(cn, "SELECT COUNT(*) FROM " + table))!;
        await DossierAsync(cn, "123456789");
        var creation = ZipActe(Acte(7001), PiecesActe);
        var erreur = await Jouer(7001, creation);
        exiger(erreur == "" && await N("jeu.ActesRecusV2") == 1 && await N("jeu.PieceDepotV2 WHERE DMCOPJ_ID_DMTDAS IS NOT NULL") == 3 &&
            await N("jeu.DemandeV2 WHERE DMND_CODE_PROSS='DAS' AND DMND_ETAT_DEMANDE='Q' AND DMND_NUM_LIAISON='A00000000001' AND DMND_ID_DSRCS IS NOT NULL") == 1, "INPI_DAS : une demande DAS qualifiée, reliée au dossier, et ses pièces " + erreur);
        exiger((string?)await Scalaire(cn, "SELECT RTRIM(DMCOPJ_TYPE_PJ_CREFO) FROM jeu.PieceDepotV2 WHERE DMCOPJ_ID_INPI='1' AND DMCOPJ_ID_DMTDAS IS NOT NULL") == "JUSTIF-T6", "INPI_DAS : la synthèse reste un justificatif");
        exiger((await Jouer(7001, creation)).Contains("déjà reçu") && await N("jeu.ActesRecusV2") == 1, "INPI_DAS : le même zip n'est pas repris");
        exiger((await Jouer(7002, ZipActe(Acte(7002), PiecesActe))).Contains("Numéro national", StringComparison.OrdinalIgnoreCase) && await N("jeu.ActesRecusV2") == 1, "INPI_DAS : autre dépôt au même numéro national refusé");
        exiger(await Jouer(7003, ZipActe(Acte(7003, "A00000000003"), PiecesActe)) == "" && await N("jeu.ActesRecusV2") == 2, "INPI_DAS : jumeau à numéro neuf accepté");
        exiger((await Jouer(7004, ZipActe(Acte(7004, "A00000000004", "G6901"), PiecesActe))).Contains("destination") &&
            (await Jouer(7004, ZipActe(Acte(7004, "A00000000004"), PiecesActe, "PJ_153"))).Contains("manquante") &&
            await Jouer(7004, ZipActe(Acte(7004, "A00000000004"), PiecesActe)) == "", "INPI_DAS : autre greffe et pièce manquante refusés, zip corrigé accepté");
        exiger(await Jouer(7005, ZipActe(Acte(7005, "B00000000005"), PiecesActe)) == "" && await N("jeu.DemandeV2 WHERE DMND_CODE_PROSS='MB1' AND DMND_NUM_LIAISON='B00000000005'") == 1,
            "INPI_DAS : une liasse « B » (occultation) ouvre une modification du dossier");
        var suite = ZipActe(Acte(7001), [.. PiecesActe, (4, "complement.pdf", "PJ_153", "", "2026-02-05")]);
        exiger(await Jouer(7001, suite, true) == "" && await N("jeu.MessageFormaliteV2 WHERE MAJFO_ID_DMTDAS IS NOT NULL AND MAJFO_NUM_ORDRE=2") == 1 &&
            await N("jeu.PieceDepotV2 WHERE DMCOPJ_ID_INPI='4' AND DMCOPJ_ETAT_INFOGREFFE='Nouvelle'") == 1, "INPI_DAS_MAJ : la même demande, une régularisation et la pièce neuve");
        await Sql(edi, "UPDATE edi.FluxEntrant SET Etat=1 WHERE CodeEdi IN ('INPI_DAS','INPI_DAS_MAJ') AND Etat=2");
        var (demandes, majs) = (await N("jeu.DemandeV2"), await N("jeu.MessageFormaliteV2"));
        await DematActes.IntegrerAsync(commune, greffe, Greffe, pieces, new DistributeurNumeros(), default);
        exiger(await N("jeu.DemandeV2") == demandes && await N("jeu.MessageFormaliteV2") == majs, "INPI_DAS : coupure entre les deux bases, rien n'est refait à la reprise");
        await Sql(cn, "UPDATE jeu.DemandeV2 SET DMND_ETAT_DEMANDE='V' WHERE DMND_NUM_LIAISON='A00000000003'");
        exiger((await Jouer(7003, ZipActe(Acte(7003, "A00000000003"), PiecesActe), true)).Contains("annulation") && await N("jeu.MessageFormaliteV2") == majs + 1 &&
            (int)(await Scalaire(edi, "SELECT TOP (1) Etat FROM edi.FluxEntrant ORDER BY Id DESC"))! == EtatsFluxEntrant.Annule, "INPI_DAS_MAJ : sur une demande validée, annulée mais gardée");
        exiger((await Jouer(7999, ZipActe(Acte(7999, "A00000007999"), PiecesActe), true)).Contains("sans dépôt d'origine"), "INPI_DAS_MAJ : sans dépôt d'origine, refusée");
        exiger((int)(await Scalaire(edi, "SELECT COUNT(*) FROM edi.FluxSortant"))! == 0, "INPI_DAS : rien n'est émis");
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Actes tirés au sort : non joués, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }

        var tires = await Lignes(RigDev, $"""
            SELECT id, total FROM (SELECT DMTDAS_ID_DMTDAS id, COUNT(*) OVER () total, ROW_NUMBER() OVER (ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', DMTDAS_ID_DMTDAS))) rang
                FROM dbo.DEMAT_DAS WHERE DMTDAS_DATE_CREATION >= '20250201' AND DMTDAS_XML_TECHNIQUE LIKE '%<DasInpi>%') t WHERE rang <= {parType} ORDER BY rang
            """);
        var egaux = 0;
        foreach (var t in tires)
        {
            var ecarts = await ActeReelAsync(cn, edi, Jouer, Convert.ToInt32(t["id"]));
            if (ecarts.Count == 0) egaux++;
            else Console.WriteLine($"  écart DAS {t["id"]} : {string.Join(", ", ecarts)}");
        }
        exiger(tires.Count > 0 && egaux >= 0.9 * tires.Count, $"INPI_DAS, cas tirés au sort : {egaux}/{tires.Count} identiques à RIG v2 (sur {(tires.Count > 0 ? tires[0]["total"] : 0)} reçus)");
    }

    /// <summary>L'inscrit d'un dossier déjà posé, au modèle neuf (RCS-006) : une société par son nom, ou une personne par le sien.</summary>
    private static Task PoserInscritAsync(string cn, object dossier, object? denomination, object? sigle = null, object? forme = null, object? patronyme = null, object? prenoms = null,
        object? prenom = null, object? nomUsage = null, object? pseudonyme = null, object? civilite = null) => Sql(cn, """
        DELETE FROM rcs.DossierMorale WHERE IdDossier = @d; DELETE FROM rcs.DossierPhysique WHERE IdDossier = @d;
        IF @deno IS NULL AND @patronyme IS NULL RETURN;
        ALTER TABLE rcs.Identite NOCHECK CONSTRAINT ALL;
        INSERT INTO rcs.Personne (Nature) VALUES (CASE WHEN @deno IS NULL THEN N'Physique' ELSE N'Morale' END);
        INSERT INTO rcs.Identite (IdPersonne, Denomination, Sigle, FormeJuridique, Patronyme, Prenoms, Prenom, NomUsage, Pseudonyme, Civilite)
        VALUES (SCOPE_IDENTITY(), @deno, @sigle, NULLIF(@forme, ''), @patronyme, @prenoms, @prenom, @usage, @pseudo, @civilite);
        IF @deno IS NULL INSERT INTO rcs.DossierPhysique (IdDossier, IdIdentite) VALUES (@d, SCOPE_IDENTITY()) ELSE INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) VALUES (@d, SCOPE_IDENTITY());
        """, ("@d", dossier), ("@deno", denomination), ("@sigle", sigle), ("@forme", (forme as string)?.Trim()), ("@patronyme", patronyme), ("@prenoms", prenoms), ("@prenom", prenom),
        ("@usage", nomUsage), ("@pseudo", pseudonyme), ("@civilite", civilite));

    private static async Task<List<string>> ActeReelAsync(string cn, string edi, Func<int, byte[], bool, Task<string>> jouer, int id)
    {
        var cas = (await Lignes(RigDev, $"""
            SELECT s.*, RTRIM(d.DMND_CODE_PROSS) proc_, d.DMND_NUM_LIAISON liasse, d.DMND_NUM_INDICATIF gestion, a.AFFRE_LIBELLE libelle, a.AFFRE_INPI_MONTANT_TTC montant,
                r.DSSRC_TYPE_RCS typeRcs, r.DSSRC_DATE_IMMAT immat, r.DSSRC_ID_DSRCS dossier, pm.INSPM_DENOMINATION_USAGE deno
            FROM dbo.DEMAT_DAS s JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = s.DMTDAS_ID_DMND JOIN dbo.AFFAIRE a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE
            LEFT JOIN dbo.DOSSIER_RCS r ON r.DSSRC_NUM_GESTION = s.DMTDAS_NUM_GESTION LEFT JOIN dbo.INSCRIT_PM pm ON pm.INSPM_ID_DSRCS = r.DSSRC_ID_DSRCS
            WHERE s.DMTDAS_ID_DMTDAS = {id}
            """)).First();
        await Sql(cn, "UPDATE rcs.Dossier SET Siren = NULL");
        if (cas["dossier"] is int dossier)
            await Sql(cn, """
                IF EXISTS (SELECT 1 FROM rcs.Dossier WHERE Id = @id) UPDATE rcs.Dossier SET Siren = @s WHERE Id = @id
                ELSE BEGIN
                    SET IDENTITY_INSERT rcs.Dossier ON;
                    INSERT INTO rcs.Dossier (Id, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier,
                        EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
                    VALUES (@id, @t, @g, @s, @i, '1', 0, '20250101', '1', 0, 0, 0, 0, 0);
                    SET IDENTITY_INSERT rcs.Dossier OFF;
                END
                """, ("@id", dossier), ("@t", cas["typeRcs"]!.ToString()!.Trim()), ("@g", cas["DMTDAS_NUM_GESTION"]!.ToString()!.Trim()), ("@s", cas["DMTDAS_SIREN"]), ("@i", cas["immat"]));
        if (cas["dossier"] is int pose) await PoserInscritAsync(cn, pose, cas["deno"]);
        var pjs = (await Lignes(RigDev, $"""
            SELECT p.DMCOPJ_ID_INPI id, RTRIM(p.DMCOPJ_TYPE_PJ_CREFO) genre, p.DMCOPJ_INDICE indice, p.DMCOPJ_DATE_CREATION le, t.R_TYPEPJCREF_INPI_PJ codes
            FROM dbo.DEMAT_CREFO_PJ p JOIN dbo.TYPE_PJ_CREFO t ON t.R_TYPEPJCREF_VALEUR = p.DMCOPJ_TYPE_PJ_CREFO
            WHERE p.DMCOPJ_ID_DMTDAS = {id} AND p.DMCOPJ_INDICE <> -1 ORDER BY p.DMCOPJ_INDICE, p.DMCOPJ_ID_DMCOPJ
            """)).Where(p => p["id"] is not null).DistinctBy(p => Convert.ToInt32(p["id"])).ToList();
        var das = XElement.Parse((string)cas["DMTDAS_XML_TECHNIQUE"]!);
        var req = Convert.ToInt32(cas["DMTDAS_IDREQUEST"]);
        // Le type INPI d'une pièce n'est gardé que dans le JSON complet ; à défaut, le premier code du type RIG. JUSTIF-T6 : la synthèse, ou un code inconnu.
        var types = new Dictionary<int, string>();
        if (das.Element("JsonComplet")?.Value is { Length: > 0 } json)
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(json, "\"typeDocument\":\"(PJ_\\d+)\"[^{}]*?\"attachmentId\":\"(\\d+)\"")) types[int.Parse(m.Groups[2].Value)] = m.Groups[1].Value;
        var catalogue = pjs.Select(p =>
        {
            var n = Convert.ToInt32(p["id"]);
            var genre = (string)p["genre"]!;
            return (n, "piece.pdf", types.GetValueOrDefault(n) ?? (genre == "JUSTIF-T6" ? "PJ_99" : p["codes"]?.ToString()?.Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? genre), "", (string?)((DateTime)p["le"]!).ToString("s"));
        }).ToList();
        static List<(int, string, string, string, string?)> Completer(IEnumerable<(int, string, string, string, string?)> lues)
        {
            var toutes = lues.ToList();
            foreach (var (type, faux) in new[] { ("PJ_99", 1), ("PJ_95", 2) }) if (!toutes.Any(c => c.Item3 == type)) toutes.Add((faux, "ajout.pdf", type, "INVALID", null));
            return toutes;
        }
        // Les pieces jointes apres l'envoi du depot sont celles d'une regularisation : elles n'etaient pas dans le premier zip.
        var envoye = DateTimeOffset.Parse(das.Element("updated")?.Value ?? "2099-01-01").LocalDateTime;
        var premieres = catalogue.Where(c => c.Item5 is null || DateTime.Parse(c.Item5) <= envoye.AddMinutes(5));
        var erreur = await jouer(req, ZipActe(das, Completer(premieres)), false);
        if (erreur != "") return ["refusé (" + erreur + ")"];
        var v3 = (await Lignes(cn, $"""
            SELECT s.*, RTRIM(d.DMND_CODE_PROSS) proc_, d.DMND_NUM_LIAISON liasse, d.DMND_NUM_INDICATIF gestion, a.AFFRE_LIBELLE libelle, a.AFFRE_INPI_MONTANT_TTC montant
            FROM jeu.ActesRecusV2 s JOIN jeu.DemandeV2 d ON d.DMND_ID_DMND = s.DMTDAS_ID_DMND JOIN jeu.AffaireV2 a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE WHERE s.DMTDAS_IDREQUEST = '{req}'
            """)).Single();
        static string? Net(object? v) => v?.ToString()?.Replace("\r\n", "\n").TrimEnd() is { Length: > 0 } t ? t : null;
        // Les regularisations recues ensuite, dans l'ordre : la V3 rejoue chacune, le montant de l'affaire est celui de la derniere integree.
        var suites = await Lignes(RigDev, $"SELECT MAJFO_ID_MAJFO id, MAJFO_NUM_ORDRE ordre, MAJFO_XML_TECHNIQUE x FROM dbo.DEMAT_MAJFO WHERE MAJFO_ID_DMTDAS = {id} AND MAJFO_SENS = 'E' ORDER BY MAJFO_NUM_ORDRE");
        foreach (var s in suites)
            if (await jouer(req, ZipActe(XElement.Parse((string)s["x"]!), Completer(catalogue)), true) is { Length: > 0 } refus) return ["régularisation refusée (" + refus + ")"];
        if (suites.Count > 0)
        {
            v3["montant"] = await Scalaire(cn, $"SELECT a.AFFRE_INPI_MONTANT_TTC FROM jeu.DemandeV2 d JOIN jeu.AffaireV2 a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE WHERE d.DMND_ID_DMND = {v3["DMTDAS_ID_DMND"]}");
            var ordres = await Lignes(cn, $"SELECT MAJFO_NUM_ORDRE ordre, MAJFO_XML_TECHNIQUE x FROM jeu.MessageFormaliteV2 WHERE MAJFO_ID_DMTDAS = {v3["DMTDAS_ID_DMTDAS"]} ORDER BY MAJFO_NUM_ORDRE");
            if (!ordres.Select(o => Convert.ToInt32(o["ordre"])).SequenceEqual(suites.Select(s => Convert.ToInt32(s["ordre"])))
                || !ordres.Zip(suites).All(p => XNode.DeepEquals(XElement.Parse((string)p.First["x"]!), XElement.Parse((string)p.Second["x"]!)))) return ["régularisations"];
            Console.WriteLine($"    DAS {id} : {suites.Count} régularisation(s) rejouée(s)");
        }
        var ecarts = new[] { "DMTDAS_CODE_EMETTEUR", "DMTDAS_NUM_CREFO", "DMTDAS_SIREN", "DMTDAS_NUM_GESTION", "DMTDAS_NUMERO_NATIONAL_INPI", "DMTDAS_XML_FONCTIONNEL", "DMTDAS_XML_PAIEMENT",
            "proc_", "liasse", "gestion", "libelle", "montant" }.Where(c => Net(cas[c]) != Net(v3[c])).ToList();
        var deposees = await Lignes(cn, $"SELECT DMCOPJ_ID_INPI id, RTRIM(DMCOPJ_TYPE_PJ_CREFO) genre FROM jeu.PieceDepotV2 WHERE DMCOPJ_ID_DMTDAS = {v3["DMTDAS_ID_DMTDAS"]} ORDER BY DMCOPJ_INDICE");
        // Le TYPE d'une piece change ensuite (l'agent la qualifie dans « Dépôts d'actes ») : celui du jour se lit dans le XML fonctionnel, compare ci-dessus.
        // Apres une regularisation, deux pieces peuvent avoir le meme indice (celui de leur catalogue) : on compare alors l'ensemble, pas l'ordre.
        var (lues, attendues) = (deposees.Select(p => p["id"]!.ToString()!.Trim()).ToList(), pjs.Select(p => p["id"]!.ToString()!.Trim()).ToList());
        if (suites.Count == 0 ? !lues.SequenceEqual(attendues) : !lues.Order().SequenceEqual(attendues.Order())) ecarts.Add("pièces");
        if (Environment.GetEnvironmentVariable("RIGV3_ECARTS") == "1" && ecarts.Count > 0)
        {
            // Diagnostic a la demande : les actes et les pieces seulement, rien de personnel.
            static string Actes(object? x) => string.Join(" ", XElement.Parse((string)x!).Element("infoDepot")!.Elements("actes").Select(a => $"{a.Element("dateActe")?.Value[5..]}/{a.Element("typeActe")?.Value}/{a.Elements("decision").Count()}"));
            Console.WriteLine($"    V2 {Actes(cas["DMTDAS_XML_FONCTIONNEL"])}\n    V3 {Actes(v3["DMTDAS_XML_FONCTIONNEL"])}\n    montant {cas["montant"]} {v3["montant"]} liasse {cas["liasse"]} {v3["liasse"]}");
            Console.WriteLine($"    pieces V2 {string.Join(" ", pjs.Select(p => $"{p["id"]}:{p["genre"]}"))}\n    pieces V3 {string.Join(" ", deposees.Select(p => $"{p["id"]}:{p["genre"]}"))}\n    types {string.Join(" ", catalogue.Select(c => c.Item1 + ":" + c.Item3))}");
        }
        if ((await Lignes(EdiDev, $"SELECT TOP (1) FLUENT_REFERENCE r FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'INPI_DAS' AND FLUENT_CODE_GREFFE = '{Greffe}' AND FLUENT_RIG_ID = {cas["DMTDAS_ID_DMND"]}")).FirstOrDefault()?["r"] is string temoin)
        {
            static string Sans(string r) => System.Text.RegularExpressions.Regex.Replace(r, "NumDemande=[^;]*", "NumDemande=");
            var reference = (string)(await Scalaire(edi, "SELECT TOP (1) Reference FROM edi.FluxEntrant WHERE CodeEdi = 'INPI_DAS' ORDER BY Id DESC"))!;
            if (Sans(temoin) != Sans(reference)) ecarts.Add("référence");
        }
        return ecarts;
    }
}

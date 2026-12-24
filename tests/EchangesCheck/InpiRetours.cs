using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;

// LES RETOURS DE L'INPI À NOS DÉPÔTS TRANSMIS (lot 15 du plan-9ec7f16d) : « EchangesCheck --retours ». Un jeu fabriqué tient l'accusé, le compte rendu, l'état des
// documents, les refus et leurs jumeaux, la reprise, notre accusé. Avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (lecture seule) : les vrais comptes rendus encore gardés
// (EDI_GREFFE_2025, tous greffes), comparés à ce que RIG v2 a écrit dans ses flux ; puis tous les états de documents gardés du greffe 3801, comparés à ses lignes
// INPI_TRANS_DEPOT_IMR et à ses actes.
internal static partial class BancDemat
{
    private static async Task EnvoiInpiAsync(string cn, string edi, string nom, string greffe, params (int Flux, int Acte, int Transmission, bool Dernier)[] flux)
    {
        await Sql(edi, "INSERT INTO edi.FichierSortant (CodeEdi, Etat, Nom, Type, CreeLe) VALUES ('INPI_SUPDOUBLE_DEPOT', 1, @n, 'ZIP', '20260210')", ("@n", nom));
        foreach (var f in flux)
        {
            await Sql(edi, """
                SET IDENTITY_INSERT edi.FluxSortant ON;
                INSERT INTO edi.FluxSortant (Id, CodeEdi, CodeGreffe, Etat, Type, RigId, Reference, IdFichier, CreeLe) VALUES (@f, 'INPI_SUPDOUBLE_DEPOT', @g, 2, 'XML', @a, CONCAT('Itdi=', @t, ';Depot=1'), (SELECT MAX(Id) FROM edi.FichierSortant), '20260210');
                SET IDENTITY_INSERT edi.FluxSortant OFF;
                """, ("@f", f.Flux), ("@g", greffe), ("@a", f.Acte), ("@t", f.Transmission));
            await Sql(cn, """
                ALTER TABLE rcs.ActeDepose NOCHECK CONSTRAINT ALL;
                IF NOT EXISTS (SELECT 1 FROM rcs.ActeDepose WHERE Id = @a) BEGIN SET IDENTITY_INSERT rcs.ActeDepose ON; INSERT INTO rcs.ActeDepose (Id, IdDepot, Ordre, TypeActe, EtatInpi) VALUES (@a, 1, 1, 'STAT', '2'); SET IDENTITY_INSERT rcs.ActeDepose OFF; END
                SET IDENTITY_INSERT v2.INPI_TRANS_DEPOT_IMR ON; INSERT INTO v2.INPI_TRANS_DEPOT_IMR (ITDI_ID_ITDI, ITDI_ID_ACDPS, ITDI_IS_LAST, ITDI_DATE_ENVOI) VALUES (@t, @a, @d, '20260210'); SET IDENTITY_INSERT v2.INPI_TRANS_DEPOT_IMR OFF;
                """, ("@a", f.Acte), ("@t", f.Transmission), ("@d", f.Dernier));
        }
    }

    private static byte[] Accuse(string racine, string recu, string? etat = null, params XElement[] erreurs) => Encoding.UTF8.GetBytes(new XElement(racine, new XElement("version", "V2008.01"), new XElement("emetteur", "10250001"),
        new XElement("nomFichierRecu", recu), new XElement("dateHeureFichierRecu", "2026-02-10T01:02:03"), etat is null ? null : new XElement("etatTraitementFichier", etat), erreurs).ToString());

    private static XElement EnErreur(string fichier, string index, string libelle) => new("fichierEnErreur", new XElement("nomFichier", fichier), new XElement("indexEnErreur", index == "" ? null : new XElement("index", "1"), new XElement("valeurIndex", index),
        new XElement("erreur", new XElement("rubriqueEnErreur", "<r>"), new XElement("valeurEnErreur", "v"), new XElement("codeErreur", "c"), new XElement("libelleErreur", libelle))));

    private static byte[] EtatsDocuments(params XElement[] documents) => Encoding.UTF8.GetBytes(new XElement("DBOR_ETAT_DOCUMENT", new XElement("version", "V2012.01"), new XElement("emetteur", "00220001"), documents).ToString());

    private static XElement EtatDocument(int flux, int acte, string greffe, params string[] codes) => new("document", new XElement("referenceCentralisationOrigine", new XElement("identifiantOrigine", flux)),
        new XElement("referenceVersementOrigine", new XElement("emetteurVersement", greffe), new XElement("identifiantVersement", $"100{acte}")),
        codes.Select(c => new XElement("etatDocument", new XElement("dateEtat", "2026-02-12"), new XElement("codeEtatTraitement", c), new XElement("libelleComplementaireEtatTraitement", "illisible"))));

    private static async Task RetoursAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, Action<bool, string> exiger)
    {
        var sortie = Directory.CreateTempSubdirectory("Retours-").FullName;
        async Task<string> Jouer(string code, string nom, byte[] xml, string actif = Greffe)
        {
            var recu = await InpiRetours.RecevoirAsync(commune, code, nom, xml, null, g => g == actif, default);
            return recu.Erreur ?? string.Join(" ", await InpiRetours.IntegrerAsync(commune, greffe, actif, default));
        }
        async Task<string> Etat(int acte) => string.Join("|", (await Lignes(cn, $"SELECT RTRIM(a.EtatInpi) e, t.* FROM rcs.ActeDepose a JOIN v2.INPI_TRANS_DEPOT_IMR t ON t.ITDI_ID_ACDPS = a.Id WHERE a.Id = {acte} ORDER BY ITDI_ID_ITDI")).Select(l =>
            $"{l["e"]}{(l["ITDI_DATE_AR"] is null ? "" : " ar")}{(l["ITDI_DATE_CT"] is null ? "" : " ct")}{(l["ITDI_INPI_DATE_RECU"] is null ? "" : " recu")}{(l["ITDI_INPI_DATE_INTGR"] is null ? "" : " intgr")}{(l["ITDI_INPI_DATE_REJET"] is null ? "" : " rejet")} {l["ITDI_MOTIF_REJET"]}".Trim()));
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;

        await EnvoiInpiAsync(cn, edi, "envoi.zip", Greffe, (501, 11, 21, true), (502, 12, 22, true), (503, 13, 23, true));
        await Sql(edi, "INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, CreeLe) VALUES (503, 'acte.pdf', 'PDF', '20260210')");
        exiger((await Jouer(InpiRetours.CodeAr, "ar-inconnu.xml", Accuse("FW_ARFIC", "autre.zip"))).Contains("Impossible de trouver") && (await Jouer(InpiRetours.CodeAr, "ar-greffe.xml", Accuse("FW_ARFIC", "envoi.zip"), "6901")).Contains("ne reçoit pas")
            && await Etat(11) == "2", "accusé d'un zip que la V3 n'a pas envoyé, ou d'un greffe éteint : refusé, rien ne bouge");
        exiger(await Jouer(InpiRetours.CodeAr, "ar.xml", Accuse("FW_ARFIC", "envoi.zip")) == "" && await Etat(11) == "5 ar" && await Etat(13) == "5 ar", "jumeau : l'accusé de notre zip date chaque acte");
        exiger((await Jouer(InpiRetours.CodeAr, "ar.xml", Accuse("FW_ARFIC", "envoi.zip"))).Contains("déjà") && (await Jouer(InpiRetours.CodeAr, "ar2.xml", Accuse("FW_ARFIC", "envoi.zip"))).Contains("déjà"), "le même accusé, ou un second accusé du même zip : refusés");
        exiger((await Jouer(InpiRetours.CodeCt, "ct0.xml", Accuse("FW_CTFIC", "envoi.zip", "??"))).Contains("inconnu")
            && await Jouer(InpiRetours.CodeCt, "ct.xml", Accuse("FW_CTFIC", "envoi.zip", "RP", EnErreur("technique.xml", "00070031-502", "sans déclaration"), EnErreur("acte.pdf", "", "PDF illisible"))) == ""
            && await Etat(11) == "7 ar ct" && await Etat(12) == "6 ar ct Erreur CT n°1 : <r> (v) - c (sans déclaration)" && (await Etat(13)).StartsWith("6 ar ct") && await N(edi, "edi.FluxSortant WHERE Etat = 7 AND Erreur LIKE 'Erreur CT%'") == 2,
            "compte rendu à rejet partiel : l'acte sain est validé, les deux rejetés portent leur motif, par leur numéro ou par leur pièce");
        await EnvoiInpiAsync(cn, edi, "envoi2.zip", Greffe, (504, 14, 24, true));
        exiger(await Jouer(InpiRetours.CodeCt, "ct2.xml", Accuse("FW_CTFIC", "envoi2.zip", "RT", EnErreur("envoi2.zip", "", "zip abîmé"))) == "" && await N(edi, "edi.FichierSortant WHERE Etat = 7 AND Erreur LIKE '%zip abîmé%'") == 1, "erreur du zip entier : gardée sur le fichier");
        await Sql(cn, "UPDATE v2.INPI_TRANS_DEPOT_IMR SET ITDI_IS_LAST = 0 WHERE ITDI_ID_ITDI = 24");
        var etats = EtatsDocuments(EtatDocument(501, 11, Greffe, "RECU_INPI", "INTGR_INPI"), EtatDocument(502, 12, Greffe, "ANO_INPI"), EtatDocument(504, 14, Greffe, "INTGR_INPI"));
        exiger((await Jouer(InpiRetours.CodeEtat, "etat.xml", etats)) == "" && await Etat(11) == "9 ar ct recu intgr" && await Etat(12) == "8 ar ct rejet illisible" && await Etat(14) == "7 ct intgr",
            "états des documents : reçu puis validé, rejeté avec son motif ; une ancienne transmission est datée sans changer l'acte");
        exiger((await Jouer(InpiRetours.CodeEtat, "etat2.xml", EtatsDocuments(EtatDocument(999, 11, Greffe, "RECU_INPI")))).Contains("999") && (await Jouer(InpiRetours.CodeEtat, "etat3.xml", EtatsDocuments(EtatDocument(501, 11, Greffe, "RECU_INPI", "AUTRE")))).Contains("AUTRE")
            && await Etat(11) == "9 ar ct recu intgr", "flux inconnu, état inconnu : en erreur, et rien n'est écrit à moitié");
        Task<IReadOnlyList<string>> Accuser(string? client) => InpiRetours.AccuserAsync(commune, async ct => { var c = new SqlConnection(edi); await c.OpenAsync(ct); return c; }, Greffe, client, "0031", sortie, new DateTime(2026, 2, 12, 9, 8, 7), default);
        exiger((await Accuser(null)).Single().Contains("CodeClient") && (await Accuser("0007")).Count == 0 && (await Accuser("0007")).Count == 0 && Directory.GetFiles(sortie).Length == 3
            && XElement.Load(Directory.GetFiles(sortie).Order().First()) is var ar && ar.Element("destinataire")!.Value == "00220001" && ar.Element("nomFichierRecu")!.Value == "etat.xml"
            && Path.GetFileName(Directory.GetFiles(sortie).Order().First()) == "C0007A0031L000001D20260212H090807TARFICPDBOR.xml", "notre accusé : sans réglage il le dit ; ensuite un par fichier reçu, une seule fois, au nom Extelia");
        Directory.Delete(sortie, true);
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Retours réels : non joués, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }

        // 1. Les comptes rendus : les rejets partiels, plus rares, puis des fichiers sans rejet ; tirés au sort par HASHBYTES.
        var fichiers = await Lignes(EdiDev, """
            SELECT * FROM (SELECT s.FICSOR_ID_FICSOR id, s.FICSOR_NOM_FICHIER n, c.FICENT_ID_FICENT ict, c.FICENT_NOM_FICHIER nct, a.FICENT_ID_FICENT iar, a.FICENT_NOM_FICHIER nar, ROW_NUMBER() OVER (PARTITION BY s.FICSOR_ETAT_TRAITEMENT_CT ORDER BY HASHBYTES('MD5', CONCAT('lot15', s.FICSOR_ID_FICSOR))) rang
            FROM dbo.FICHIER_SORTANT s JOIN dbo.FICHIER_ENTRANT c ON c.FICENT_ID_FICENT = s.FICSOR_ID_FICENT_CT JOIN dbo.FICHIER_ENTRANT a ON a.FICENT_ID_FICENT = s.FICSOR_ID_FICENT_AR
            WHERE s.FICSOR_CODE_EDI = 'INPI_SUPDOUBLE_DEPOT' AND s.FICSOR_ID_FICSOR > 13300000 AND c.FICENT_FICHIER IS NOT NULL AND a.FICENT_FICHIER IS NOT NULL) t WHERE rang <= 20
            """);
        // Une seule lecture : FLUX_SORTANT (plusieurs millions de lignes) n'a pas d'index sur FLUSOR_ID_FICSOR, une recherche par fichier durait plus de dix minutes.
        var parFichier = (await Lignes(EdiDev, $"SELECT FLUSOR_ID_FICSOR f, FLUSOR_ID_FLUSOR id, FLUSOR_CODE_GREFFE g, FLUSOR_RIG_ID rig, FLUSOR_REFERENCE r, FLUSOR_ETAT e, FLUSOR_ERREUR err FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR IN ({string.Join(",", fichiers.Select(f => f["id"]))})"))
            .GroupBy(x => Convert.ToInt32(x["f"])).ToDictionary(x => x.Key, x => x.ToList());
        // Les contenus ensuite, par numéro : les trier avec le tirage au sort écrirait des gigaoctets sur SQL-DEV.
        var contenus = (await Lignes(EdiDev, $"SELECT FICENT_ID_FICENT i, FICENT_FICHIER x FROM dbo.FICHIER_ENTRANT WHERE FICENT_ID_FICENT IN ({string.Join(",", fichiers.SelectMany(f => new[] { f["ict"], f["iar"] }))})")).ToDictionary(l => Convert.ToInt32(l["i"]), l => (byte[])l["x"]!);
        var (juges, ecarts, rejetes) = (0, 0, 0);
        foreach (var f in fichiers)
        {
            if (!parFichier.TryGetValue(Convert.ToInt32(f["id"]), out var flux)) continue;
            await Sql(cn, "DELETE FROM v2.INPI_TRANS_DEPOT_IMR; DELETE FROM rcs.ActeDepose");
            var code = ((string)flux[0]["g"]!).Trim();
            await EnvoiInpiAsync(cn, edi, (string)f["n"]!, code, [.. flux.Select(x => (Convert.ToInt32(x["id"]), Convert.ToInt32(x["rig"]), int.Parse(new ParametresV2((string)x["r"]!).Lire("Itdi")!), true))]);
            var refus = await Jouer(InpiRetours.CodeAr, (string)f["nar"]!, contenus[Convert.ToInt32(f["iar"])], code) + await Jouer(InpiRetours.CodeCt, (string)f["nct"]!, contenus[Convert.ToInt32(f["ict"])], code);
            var v3 = (await Lignes(edi, $"SELECT Id, Etat, Erreur FROM edi.FluxSortant WHERE Id IN ({string.Join(",", flux.Select(x => x["id"]))})")).ToDictionary(l => Convert.ToInt32(l["Id"]));
            foreach (var x in flux)
            {
                juges++;
                // Un agent a pu, ensuite, remettre l'acte « à envoyer » : RIG v2 annule alors le flux et garde le motif de l'INPI entre parenthèses. L'état d'avant était « en erreur ».
                const string Renvoi = "Motif d'annulation : reflagué pour ré-envoi (";
                if (Convert.ToInt32(x["e"]) == 0 && (x["err"] as string)?.TrimEnd() is { } annule && annule.StartsWith(Renvoi, StringComparison.Ordinal) && annule.EndsWith(')')) (x["e"], x["err"]) = (7, annule[Renvoi.Length..^1]);
                var trouve = v3[Convert.ToInt32(x["id"])];
                if (x["err"] is not null) rejetes++;
                var motif = await Scalaire(cn, $"SELECT ITDI_MOTIF_REJET FROM v2.INPI_TRANS_DEPOT_IMR WHERE ITDI_ID_ACDPS = {x["rig"]}") as string;
                static string Net(object? t) => t?.ToString()?.ReplaceLineEndings("\n").Trim() ?? "";
                if (refus != "" || Convert.ToInt32(x["e"]) != Convert.ToInt32(trouve["Etat"]) || Net(x["err"]) != Net(trouve["Erreur"]) || Net(x["err"]) != Net(motif)) { ecarts++; if (ecarts < 10) Console.WriteLine($"  écart compte rendu {f["id"]} flux {x["id"]} {refus}"); }
            }
        }
        exiger(rejetes > 0 && ecarts <= juges / 10, $"comptes rendus réels : {juges - ecarts}/{juges} dépôts ({fichiers.Count} fichiers, {rejetes} rejets) à l'état et au motif écrits par RIG v2");

        // 2. Les états des documents du greffe : chaque flux gardé, dans l'ordre reçu.
        var cas = await Lignes(EdiDev, "SELECT e.FLUENT_ID_FLUENT id, e.FLUENT_REFERENCE r, e.FLUENT_FLUX x, s.FLUSOR_ID_FLUSOR fs, s.FLUSOR_RIG_ID rig, s.FLUSOR_REFERENCE rs FROM dbo.FLUX_ENTRANT e JOIN dbo.FLUX_SORTANT s ON s.FLUSOR_ID_FLUSOR = e.FLUENT_ID_FLUSOR WHERE e.FLUENT_CODE_EDI='INPI_SUPDOUBLE' AND e.FLUENT_CODE_GREFFE='3801' AND e.FLUENT_FLUX IS NOT NULL AND s.FLUSOR_CODE_EDI='INPI_SUPDOUBLE_DEPOT' ORDER BY e.FLUENT_ID_FLUENT");
        await Sql(cn, "DELETE FROM v2.INPI_TRANS_DEPOT_IMR; DELETE FROM rcs.ActeDepose");
        await Sql(edi, "DELETE FROM edi.PieceJointeSortant; DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant");
        var v2 = (await Lignes(RigDev, $"SELECT t.*, RTRIM(a.ACTDP_INPI_ETAT) etat FROM dbo.INPI_TRANS_DEPOT_IMR t JOIN dbo.ACTE_DEPOSE a ON a.ACTDP_ID_ACDPS = t.ITDI_ID_ACDPS WHERE t.ITDI_ID_ITDI IN ({string.Join(",", cas.Select(c => new ParametresV2((string)c["rs"]!).Lire("Itdi")).Distinct())})")).ToDictionary(l => Convert.ToInt32(l["ITDI_ID_ITDI"]));
        await EnvoiInpiAsync(cn, edi, "reels.zip", Greffe, [.. cas.DistinctBy(c => c["fs"]).Select(c => (Convert.ToInt32(c["fs"]), Convert.ToInt32(c["rig"]), int.Parse(new ParametresV2((string)c["rs"]!).Lire("Itdi")!))).Where(t => v2.ContainsKey(t.Item3))
            .Select(t => (t.Item1, t.Item2, t.Item3, (bool)v2[t.Item3]["ITDI_IS_LAST"]!))]);
        var erreur = await Jouer(InpiRetours.CodeEtat, "reels.xml", EtatsDocuments([.. cas.Select(c => Lue(c["x"]!).Root!)]));
        if (erreur != "") Console.WriteLine("  " + erreur[..Math.Min(600, erreur.Length)]);
        var recus = (await Lignes(edi, "SELECT Reference FROM edi.FluxEntrant WHERE CodeEdi = 'INPI_SUPDOUBLE' AND IdFichier = (SELECT MAX(Id) FROM edi.FichierEntrant) ORDER BY Id")).Select(l => l["Reference"]!.ToString()).ToList();
        var (faux, integres) = (0, 0);
        foreach (var l in await Lignes(cn, "SELECT t.*, RTRIM(a.EtatInpi) etat FROM v2.INPI_TRANS_DEPOT_IMR t JOIN rcs.ActeDepose a ON a.Id = t.ITDI_ID_ACDPS"))
        {
            var t = v2[Convert.ToInt32(l["ITDI_ID_ITDI"])];
            // Une date que RIG v2 a en plus vient d'un fichier reçu après la dernière copie de sa base d'échanges.
            var champs = new[] { "ITDI_INPI_DATE_ENVOI", "ITDI_INPI_DATE_RECU", "ITDI_INPI_DATE_INTGR", "ITDI_INPI_DATE_REJET", "ITDI_MOTIF_REJET" }.Where(k => l[k] is not null && !Equals(l[k], t[k])).ToList();
            if (l["ITDI_INPI_DATE_INTGR"] is not null) { integres++; if ((bool)t["ITDI_IS_LAST"]! && !Equals(l["etat"], t["etat"])) champs.Add($"état {t["etat"]} -> {l["etat"]}"); }
            if (champs.Count > 0) { faux++; if (faux < 10) Console.WriteLine($"  écart transmission {l["ITDI_ID_ITDI"]} : {string.Join(", ", champs)}"); }
        }
        exiger(cas.Count > 0 && integres > 0 && recus.SequenceEqual(cas.Select(c => c["r"]!.ToString())) && faux <= v2.Count / 10, $"états des documents réels : {v2.Count - faux}/{v2.Count} transmissions comme RIG v2 ({cas.Count} états, {integres} documents validés), références de flux égales");
    }
}

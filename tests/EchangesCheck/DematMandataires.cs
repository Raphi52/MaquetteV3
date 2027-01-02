using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;

// LES DÉPÔTS DES MANDATAIRES JUDICIAIRES (AJMJ, lot 15 du plan-9ec7f16d) : « EchangesCheck --mandataires ». Un jeu fabriqué tient la réception, les refus et
// leurs jumeaux, la coupure. Avec RIGV3_FORMALITES_REFERENCE=RIG_DEV : chaque dépôt dont RIG v2 garde encore le XML (EDI_GREFFE_2025, greffe 3801) est refait
// en zip, intégré, puis comparé à la ligne DEMAT_CFEC_AJMJ, à la demande et à la référence du flux de RIG v2.
internal static partial class BancDemat
{
    private static byte[] Zip(params (string Nom, byte[] Octets)[] fichiers)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
            foreach (var (nom, octets) in fichiers) { using var s = zip.CreateEntry(nom).Open(); s.Write(octets); }
        return m.ToArray();
    }

    private static byte[] Xml(XElement x) => Encoding.UTF8.GetBytes(x.ToString());

    private static byte[] ZipCoffre(XElement document, string reel, byte[] contenu) => Zip(
        ("infoWebService.xml", Xml(new XElement("type_telechargerDocumentListeResponse", new XElement("listeDocuments", new XElement("type_document", document.Elements()))))),
        ($"{Path.GetFileNameWithoutExtension(document.Element("nom")!.Value)}_{document.Element("docId")!.Value}_description.xml",
            Xml(new XElement("descriptionTelechargement", new XElement("document", new XElement("nomDocumentZip", "doc" + Path.GetExtension(reel)), new XElement("nomDocumentReel", reel))))),
        ("doc" + Path.GetExtension(reel), contenu));

    private static byte[] FicheDepot(string document, string? type, string? numero, string? siren) => Zip((document, Pdf(document)), ("fiche.xml", Xml(new XElement("ficheDepotPc",
        new XElement("identification", new XElement("codeGreffe", Greffe), new XElement("numeroProcedureAjMj", numero), siren is null ? null : new XElement("numeroSiren", siren)),
        new XElement("depot", new XElement("typeDepot", type), new XElement("dateDepot", "2026-02-16"))))));

    private static XElement DocumentCoffre(string id, string nom, string siren = "123456789") => new("type_document", new XElement("docId", id), new XElement("nom", nom), new XElement("dateDepot", "2026-02-16T16:35:33"),
        new XElement("userTag", "AJMJ_Essai"), new XElement("nomCoffreEmetteur", "Etude-ESSAI"),
        new[] { ("NOM_AFF", "ESSAI SAS"), ("NUMERO_AFF", "2026RJ0001"), ("NUM_SIREN", siren), ("TYPE_DOC", "Dépôt") }.Select(m => new XElement("metadonnee", new XElement("codeMetadonnees", m.Item1), new XElement("valeurMetadonnees", m.Item2))));

    private static async Task MandatairesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, string racineTest, DematReception eteinte, DematReception active, Action<bool, string> exiger)
    {
        async Task<string> Jouer(string nom, byte[] zip)
        {
            var recu = await DematMandataires.RecevoirAsync(commune, Greffe, nom, zip, null, default);
            return recu.Erreur ?? string.Join(" ", await DematMandataires.IntegrerAsync(commune, greffe, Greffe, new DistributeurNumeros(), default));
        }
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        var boite = Directory.CreateDirectory(Path.Combine(racineTest, DematMandataires.Code)).FullName;
        await File.WriteAllBytesAsync(Path.Combine(boite, "3801_a.zip"), []);
        exiger(eteinte.FichiersEnAttente(Greffe).All(f => !f.Contains("AJMJ")) && active.FichiersEnAttente(Greffe).Count(f => f.Contains("AJMJ")) == 1, "dépôts des mandataires : éteints par défaut, pris quand le greffe est activé");
        File.Delete(Path.Combine(boite, "3801_a.zip"));

        var premier = ZipCoffre(DocumentCoffre("11", "RAPPORT.zip"), "RAPPORT.zip", FicheDepot("RAPPORT.pdf", "DERMP", "77", "123456789"));
        var erreur = await Jouer("3801_1.zip", premier);
        exiger(erreur == "" && await N(cn, "jeu.DepotMandataireV2 a JOIN jeu.DemandeV2 d ON d.DMND_ID_DMND = a.CFECAJ_ID_DMND JOIN v2.GED_RIG g ON g.GDRG_NUM_DOCUMENT = a.CFECAJ_GUID_VIDIGED WHERE d.DMND_CODE_PROSS = 'DCOFFRE' AND d.DMND_ETAT_DEMANDE = 'Q' AND a.CFECAJ_DEMAT_ETAT = '1' AND a.CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT = 'DERMP'") == 1,
            "un dépôt avec sa fiche : la demande DCOFFRE, la fiche typée et le document en GED " + erreur);
        exiger((await Jouer("3801_1.zip", premier)).Contains("déjà reçu") && (await Jouer("3801_2.zip", premier)).Contains("existe déjà") && await N(cn, "jeu.DepotMandataireV2") == 1 && await N(cn, "jeu.DemandeV2") == 1,
            "même zip, puis même document sous un autre nom : refusés, sans demande de plus");
        exiger((await Jouer("3801_3.zip", ZipCoffre(DocumentCoffre("12", "R.zip"), "R.zip", FicheDepot("R.pdf", "DERMP", "77", "987654321")))).Contains("siren")
            && (await Jouer("3801_4.zip", ZipCoffre(DocumentCoffre("13", "R.zip"), "R.zip", Zip(("a.pdf", Pdf("a")), ("b.pdf", Pdf("b")))))).Contains("fiche XML")
            && await Jouer("3801_5.zip", ZipCoffre(DocumentCoffre("14", "LETTRE.docx"), "LETTRE.docx", [1, 2])) == "" && await N(edi, "edi.FluxEntrant WHERE CodeEdi = 'AJMJ' AND Etat = 7 AND Erreur LIKE '%converti%'") == 1
            && await N(cn, "jeu.DepotMandataireV2") == 1 && await N(cn, "jeu.DemandeV2") == 1 && await N(cn, "v2.GED_RIG") == 1, "SIREN différent, zip sans fiche, document Word : en erreur, rien dans le greffe");
        exiger(await Jouer("3801_6.zip", ZipCoffre(DocumentCoffre("15", "SEUL.pdf"), "SEUL.pdf", Pdf("seul"))) == "" && await N(cn, "jeu.DepotMandataireV2 WHERE CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT IS NULL AND CFECAJ_NOM_DOCUMENT = 'SEUL.pdf'") == 1,
            "jumeau : un PDF seul est pris, sans type de dépôt");
        exiger((await Jouer("3801_7.zip", Zip(("infoWebService.xml", Xml(new XElement("vide")))))).Contains("Aucun document") && await N(edi, "edi.FluxSortant") == 0, "zip sans document : refusé ; rien n'est envoyé");
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Dépôts réels : non joués, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }

        var cas = await Lignes(EdiDev, "SELECT FLUENT_ID_FLUENT id, FLUENT_RIG_ID rig, FLUENT_REFERENCE r, FLUENT_FLUX x FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI='AJMJ' AND FLUENT_CODE_GREFFE='3801' AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT=2 ORDER BY FLUENT_ID_FLUENT");
        var ecarts = 0;
        foreach (var c in cas)
        {
            var v2 = (await Lignes(RigDev, $"SELECT a.*, d.DMND_NOM nom, d.DMND_NUM_INDICATIF numero, f.AFFRE_LIBELLE affaire FROM dbo.DEMAT_CFEC_AJMJ a JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = a.CFECAJ_ID_DMND JOIN dbo.AFFAIRE f ON f.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE WHERE a.CFECAJ_ID_CFECAJ = {c["rig"]}")).Single();
            var document = Lue(c["x"]!).Root!;
            var (nom, siren) = (v2["CFECAJ_NOM_DOCUMENT"]!.ToString()!, v2["CFECAJ_NUM_SIREN"]?.ToString());
            var enZip = document.Element("nom")!.Value.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            var refus = await Jouer($"3801_reel{c["id"]}.zip", ZipCoffre(document, document.Element("nom")!.Value, enZip
                ? FicheDepot(nom, v2["CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT"]?.ToString(), v2["CFECAJ_NUM_AFF_DEPOSANT"]?.ToString(), siren) : Pdf(nom)));
            var champs = new List<string>();
            if (refus != "") champs.Add(refus);
            else
            {
                var v3 = (await Lignes(cn, "SELECT TOP (1) a.*, d.DMND_NOM nom, d.DMND_NUM_INDICATIF numero, f.AFFRE_LIBELLE affaire FROM jeu.DepotMandataireV2 a JOIN jeu.DemandeV2 d ON d.DMND_ID_DMND = a.CFECAJ_ID_DMND JOIN jeu.AffaireV2 f ON f.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE ORDER BY a.CFECAJ_ID_CFECAJ DESC")).Single();
                static string? Net(object? v) => v?.ToString()?.Trim() is { Length: > 0 } t ? t : null;
                champs.AddRange(new[] { "CFECAJ_ID_DOC_COFFRE", "CFECAJ_NOM_DOCUMENT", "CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT", "CFECAJ_NOM_DEPOSANT", "CFECAJ_COFFRE_DEPOSANT", "CFECAJ_NUM_AFF_DEPOSANT", "CFECAJ_NUMERO_AFF",
                    "CFECAJ_NUM_SIREN", "CFECAJ_TYPE_DOC", "CFECAJ_NOM_AFF", "affaire" }.Where(k => Net(v2[k]) != Net(v3[k])));
                // L'écran « Dépôts au coffre-fort » (fiche traitée, état 2) a pu depuis ôter l'heure du dépôt, mettre le débiteur devant le nom de la demande et la rattacher à une autre affaire.
                var traitee = v2["CFECAJ_DEMAT_ETAT"]?.ToString() == "2";
                var (depot2, depot3) = ((DateTime)v2["CFECAJ_DATE_DEPOT"]!, (DateTime)v3["CFECAJ_DATE_DEPOT"]!);
                if (depot2 != depot3 && !(traitee && depot2 == depot3.Date)) champs.Add("date du dépôt");
                if (!v2["nom"]!.ToString()!.EndsWith(v3["nom"]!.ToString()!.TrimEnd(), StringComparison.Ordinal) && v2["nom"]!.ToString()!.Length < 255) champs.Add("nom de la demande");
                if (!traitee && Net(v2["numero"]) != Net(v3["numero"])) champs.Add("numéro de la demande");
                static string SansNumero(object? r) => string.Join(", ", r!.ToString()!.Split(", ").Skip(1));
                if (SansNumero(c["r"]) != SansNumero(await Scalaire(edi, "SELECT TOP (1) Reference FROM edi.FluxEntrant WHERE CodeEdi='AJMJ' ORDER BY Id DESC"))) champs.Add("référence");
            }
            if (champs.Count > 0) { ecarts++; Console.WriteLine($"  écart dépôt {c["rig"]} : {string.Join(", ", champs)}"); }
        }
        exiger(cas.Count > 0 && ecarts <= cas.Count / 10, $"dépôts des mandataires réels : {cas.Count - ecarts}/{cas.Count} intégrés comme RIG v2 (tous ceux encore gardés pour le greffe)");
    }
}

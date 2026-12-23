using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;

// LES NOTIFICATIONS REÇUES DES AUTRES GREFFES (lot 15 du plan-9ec7f16d) : « EchangesCheck --notifications ». Le jeu fabriqué tient la réception,
// l'aiguillage, les refus et la reprise. Avec RIGV3_FORMALITES_REFERENCE=RIG_DEV : les XML que RIG v2 garde encore pour le greffe (EDI_GREFFE_2025)
// sont intégrés et comparés à sa ligne DEMAT_NOTIF, à sa demande et à la référence de son flux ; et la règle du processus est rejouée sur TOUTES les
// références de 2024-2026 (destinataire et événements y sont écrits).
internal static partial class BancDemat
{
    private static byte[] ZipNotifications(params XElement[] notifications)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
        {
            void Ecrire(string nom, byte[] o) { using var s = zip.CreateEntry(nom).Open(); s.Write(o); }
            Ecrire("C1A1L1D20260210H211007TXMLTCS001PNIGD.XML", Encoding.UTF8.GetBytes(new XElement("DEMAT_NOTIF_XML", new XElement("version", "V2013.01"), new XElement("emetteur", "1"), notifications).ToString()));
            foreach (var nom in notifications.SelectMany(n => n.Elements("documentJoint")).Select(d => d.Element("nomFichier")!.Value).Where(n => !n.StartsWith("absent")).Distinct()) Ecrire(nom, Pdf(nom));
        }
        return m.ToArray();
    }

    private static XElement Notif(string id, string destinataire, string evenements, string greffe = "3801", string siren = "123456789", string piece = "kbis.PDF") => new("notification",
        new XElement("identificationNotification", new XElement("codeGreffeEmetteur", "7801"), new XElement("identifiant", id), new XElement("codeGreffeDestinataire", greffe)),
        new XElement("referenceFormalite", "REF" + id), new XElement("typeDestinataire", destinataire),
        evenements.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split(':')).Select(e => new XElement("typeNotification", new XElement("evenement", e[0]), e.Length > 1 ? new XElement("sortActivite", e[1]) : null)),
        new XElement("dossier", new XElement("siren", siren), new XElement("personneMorale", new XElement("denomination", "ESSAI"))),
        new XElement("documentJoint", new XElement("typeDocument", "KB"), new XElement("nomFichier", piece)));

    private static async Task NotificationsAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, string pieces, Action<bool, string> exiger)
    {
        async Task<string> Jouer(string nom, byte[] zip, string? sorte = null)
        {
            var recu = await NotificationsGreffes.RecevoirAsync(commune, sorte ?? NotificationsGreffes.Reception, nom, zip, null, g => g == Greffe, default);
            return recu.Erreur ?? string.Join(" ", await NotificationsGreffes.IntegrerAsync(commune, greffe, Greffe, pieces, new DistributeurNumeros(), default));
        }
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        await DossierAsync(cn, "123456789");
        var lot = ZipNotifications(Notif("1", "ASI", "TSS:R TPE:R"), Notif("2", "SEC", "PCL"), Notif("3", "SIE", "IMS", siren: "999999999"));
        var erreur = await Jouer("lot.zip", lot);
        exiger(erreur == "" && await N(edi, "edi.FluxEntrant WHERE CodeEdi='NOTIFICATIONS_RCS' AND Etat=2") == 2 && await N(edi, "edi.FluxEntrant WHERE CodeEdi='NOTIFICATIONS_JUD' AND Etat=2") == 1,
            "un zip de trois notifications : les trois intégrées, chacune à sa façon " + erreur);
        exiger(await N(cn, "v2.DEMANDE WHERE DMND_CODE_PROSS='RY' AND DMND_ETAT_DEMANDE='Q' AND DMND_ID_DSRCS IS NOT NULL") == 1
            && await N(cn, "v2.DEMANDE WHERE DMND_CODE_PROSS='NOTIF_EDI' AND DMND_ETAT_DEMANDE='A' AND DMND_ID_DSRCS IS NULL AND DMND_NOM='Notification ESSAI'") == 1
            && await N(cn, "v2.DEMAT_NOTIF WHERE DMTNTF_CODE_GREFFE_EMETTEUR='9101' AND DMTNTF_TYPE_NOTIF='RCS'") == 2 && await N(cn, "v2.DEMAT_NOTIF_FICHIERS WHERE DTNFIC_TYPE_DOCUMENT='KB'") == 2
            && Directory.GetFiles(Path.Combine(pieces, Greffe, NotificationsGreffes.Reception), "*", SearchOption.AllDirectories).Length == 4, "transfert du siège : radiation du dossier ; SIREN inconnu : demande laissée à l'agent ; fichiers rangés");
        exiger((await Jouer("lot.zip", lot)).Contains("déjà") && (await Jouer("autre.zip", ZipNotifications(Notif("4", "SIE", "IMS"), Notif("5", "SIE", "IMS", "6901")))).Contains("6901")
            && await N(cn, "v2.DEMAT_NOTIF WHERE DMTNTF_TYPE_NOTIF='RCS'") == 2, "même zip, et zip qui vise aussi un greffe resté à RIG v2 : refusés sans rien écrire");
        exiger(await Jouer("seul.zip", ZipNotifications(Notif("4", "SIE", "IMS"))) == "" && await N(cn, "v2.DEMANDE WHERE DMND_CODE_PROSS='MY'") == 1, "jumeau : le même envoi pour ce seul greffe est pris");
        await Jouer("melange.zip", ZipNotifications(Notif("6", "SEC", "PCL TPE"), Notif("7", "SEC", ""), Notif("8", "SIE", "IMS", piece: "absent.PDF")));
        exiger(await N(edi, "edi.FluxEntrant WHERE Etat=7") == 3 && await N(cn, "v2.DEMAT_NOTIF WHERE DMTNTF_TYPE_NOTIF='RCS'") == 3, "événements mêlés, absents, ou pièce manquante : en erreur, rien dans le greffe");
        await Sql(edi, "UPDATE edi.FluxEntrant SET Etat=1 WHERE CodeEdi LIKE 'NOTIFICATIONS%' AND Etat=2");
        await NotificationsGreffes.IntegrerAsync(commune, greffe, Greffe, pieces, new DistributeurNumeros(), default);
        exiger(await N(cn, "v2.DEMAT_NOTIF WHERE DMTNTF_TYPE_NOTIF='RCS'") == 3 && !await NotificationsGreffes.EnAttenteAsync(commune, Greffe, default), "coupure entre les deux bases : aucune notification en double");
        exiger(await N(edi, "edi.FluxSortant") == 0, "aucune réponse envoyée");
        exiger(await N(cn, "v2.DEMAT_NOTIF n JOIN v2.DEMAT_NOTIF_FICHIERS f ON f.DTNFIC_ID_DMTNTF = n.DMTNTF_ID_DMTNTF JOIN v2.GED_RIG g ON g.GDRG_GUID_VIDIGED = f.DTNFIC_GUID_VIDIGED WHERE n.DMTNTF_TYPE_NOTIF='PCL' AND n.DMTNTF_ID_DMND IS NULL AND g.GDRG_BASE_VIDIGED='JUDICIAIRE'") == 1,
            "judiciaire : une seule ligne, sans demande, et son zip dans la GED");
        await EmissionAsync(cn, edi, commune, greffe, Jouer, exiger);
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Notifications réelles : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }

        await JudiciairesReellesAsync(cn, edi, greffe, Jouer, exiger);
        await ReponsesReellesAsync(cn, edi, Jouer, exiger);

        // 1. La règle du processus, sur toutes les références. Le type du dossier d'alors : son numéro donne la lettre, l'événement et le destinataire le chiffre.
        var references = await Lignes(EdiDev, "SELECT FLUENT_ID_FLUENT id, FLUENT_REFERENCE r FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI='NOTIFICATIONS_RCS' AND FLUENT_CODE_GREFFE='3801' AND FLUENT_REFERENCE LIKE '%CodeProcessus=%;Evenements=%'");
        var (juges, faux) = (0, new List<string>());
        foreach (var l in references)
        {
            var p = new ParametresV2((string)l["r"]!);
            if (p.Lire("NumGestion") is not { Length: 10 } gestion || !char.IsAsciiDigit(gestion[0])) { if (p.Lire("CodeProcessus") != NotificationsGreffes.SansProcessus) faux.Add($"{l["id"]} sans dossier"); juges++; continue; }
            var evenements = Regex.Matches(p.Lire("Evenements")!, @"\((\w+), (\w+)\)").Select(m => new NotificationsGreffes.Evenement(m.Groups[1].Value, m.Groups[2].Value == "Aucun" ? null : m.Groups[2].Value)).ToList();
            var attendu = p.Lire("CodeProcessus")!;
            // Un secondaire (2) ou un principal (1) : les deux sont essayés, RIG v2 doit être l'un des deux.
            var possibles = new[] { "1", "2" }.Select(c => NotificationsGreffes.Processus(p.Lire("TypeDesti")!, evenements, gestion[4] + c)).ToList();
            juges++;
            if (!possibles.Contains(attendu)) faux.Add($"{l["id"]} {attendu} -> {string.Join("|", possibles.Distinct())} {p.Lire("TypeDesti")} {p.Lire("Evenements")}");
        }
        foreach (var f in faux.Take(10)) Console.WriteLine("  écart de processus " + f);
        exiger(juges > 0 && faux.Count <= juges / 10, $"processus des notifications : {juges - faux.Count}/{juges} comme RIG v2, toutes les références du greffe");

        // 2. L'intégration entière, sur chaque XML encore gardé.
        var cas = await Lignes(EdiDev, "SELECT FLUENT_ID_FLUENT id, FLUENT_RIG_ID rig, FLUENT_REFERENCE r, FLUENT_FLUX x FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI='NOTIFICATIONS_RCS' AND FLUENT_CODE_GREFFE='3801' AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT=2 ORDER BY FLUENT_ID_FLUENT");
        var ecarts = 0;
        foreach (var c in cas)
        {
            var v2 = (await Lignes(RigDev, $"""
                SELECT n.*, d.DMND_NOM nom, d.DMND_NUM_INDICATIF gestion, r.DSSRC_ID_DSRCS dossier, RTRIM(r.DSSRC_TYPE_RCS) typeRcs, r.DSSRC_DATE_IMMAT immat, pm.INSPM_DENOMINATION_USAGE deno,
                    RTRIM(pp.INSPP_CIVILITE) civilite, RTRIM(pp.INSPP_PRENOM_USAGE) prenom, RTRIM(pp.INSPP_NOM_USAGE) nomUsage, RTRIM(pp.INSPP_PATRONYME) patronyme
                FROM dbo.DEMAT_NOTIF n JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = n.DMTNTF_ID_DMND LEFT JOIN dbo.DOSSIER_RCS r ON r.DSSRC_NUM_GESTION = n.DMTNTF_NUM_GESTION
                LEFT JOIN dbo.INSCRIT_PM pm ON pm.INSPM_ID_DSRCS = r.DSSRC_ID_DSRCS LEFT JOIN dbo.INSCRIT_PP pp ON pp.INSPP_ID_DSRCS = r.DSSRC_ID_DSRCS WHERE n.DMTNTF_ID_DMTNTF = {c["rig"]}
                """)).FirstOrDefault();
            if (v2 is null) { ecarts++; Console.WriteLine($"  notification {c["rig"]} absente de RIG_DEV"); continue; }
            var temoin = new ParametresV2((string)c["r"]!);
            await Sql(cn, "UPDATE rcs.Dossier SET DateRadiation = '20260101' WHERE DateRadiation IS NULL");
            if (v2["dossier"] is int dossier)
            {
                // Le type d'alors : le processus choisi par RIG v2 dit s'il etait principal (MB1B2) ou secondaire (MB2) ; sinon, celui d'aujourd'hui.
                var proc = temoin.Lire("CodeProcessus")!;
                var type = proc is ['M', _, '1' or '2', ..] ? proc[1..3] : (string)v2["typeRcs"]!;
                await Sql(cn, """
                    DELETE FROM v2.INSCRIT_PM WHERE INSPM_ID_DSRCS = @id;
                    IF @deno IS NOT NULL INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE) VALUES (@id, @deno);
                    DECLARE @identite int = NULL;
                    IF @patronyme IS NOT NULL
                    BEGIN
                        INSERT INTO rcs.Personne (Nature) VALUES (N'Physique');
                        INSERT INTO rcs.Identite (IdPersonne, Civilite, Prenom, NomUsage, Patronyme) VALUES (SCOPE_IDENTITY(), @civilite, @prenom, @usage, @patronyme);
                        SET @identite = SCOPE_IDENTITY();
                    END
                    IF EXISTS (SELECT 1 FROM rcs.Dossier WHERE Id = @id) UPDATE rcs.Dossier SET DateRadiation = NULL, TypeRcs = @t, IdIdentite = @identite WHERE Id = @id
                    ELSE BEGIN
                        SET IDENTITY_INSERT rcs.Dossier ON;
                        INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier,
                            EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
                        VALUES (@id, @identite, @t, @g, @s, @i, '1', 0, '20250101', '1', 0, 0, 0, 0, 0);
                        SET IDENTITY_INSERT rcs.Dossier OFF;
                    END
                    """, ("@id", dossier), ("@t", type), ("@g", v2["DMTNTF_NUM_GESTION"]!.ToString()!.Trim()), ("@s", v2["DMTNTF_SIREN"]), ("@i", v2["immat"]), ("@deno", v2["deno"]),
                    ("@civilite", v2["civilite"]), ("@prenom", v2["prenom"]), ("@usage", v2["nomUsage"]), ("@patronyme", v2["patronyme"]));
            }
            var refus = await Jouer($"reel-{c["id"]}.zip", ZipNotifications([.. XElement.Load(new MemoryStream((byte[])c["x"]!)).Elements("notification")]));
            if (refus != "") { ecarts++; Console.WriteLine($"  écart notification {c["rig"]} : {refus}"); continue; }
            var v3 = (await Lignes(cn, $"SELECT TOP (1) n.*, d.DMND_NOM nom, d.DMND_NUM_INDICATIF gestion FROM v2.DEMAT_NOTIF n JOIN v2.DEMANDE d ON d.DMND_ID_DMND = n.DMTNTF_ID_DMND ORDER BY n.DMTNTF_ID_DMTNTF DESC")).Single();
            var reference = new ParametresV2((string)(await Scalaire(edi, "SELECT TOP (1) Reference FROM edi.FluxEntrant WHERE CodeEdi='NOTIFICATIONS_RCS' ORDER BY Id DESC"))!);
            static string? Net(object? v) => v?.ToString()?.ReplaceLineEndings("\n").Trim() is { Length: > 0 } t ? t : null;
            var champs = new[] { "DMTNTF_CODE_IDENTIFIANT", "DMTNTF_SIREN", "DMTNTF_NUM_GESTION", "DMTNTF_CODE_GREFFE_EMETTEUR", "DMTNTF_IDENTIFIANT", "DMTNTF_REFERENCE_FORMALITE", "DMTNTF_TYPE_NOTIF", "DMTNTF_TEXTE_MENTION", "nom", "gestion" }
                .Where(k => Net(v2[k]) != Net(v3[k])).Concat(new[] { "GreffeEmetteur", "NumGestion", "Siren", "TypeDesti", "CodeProcessus", "Evenements", "Deno" }.Where(k => temoin.Lire(k)?.Trim() != reference.Lire(k)?.Trim()).Select(k => "réf. " + k)).ToList();
            if (champs.Count > 0) { ecarts++; Console.WriteLine($"  écart notification {c["rig"]} : {string.Join(", ", champs)}"); }
        }
        exiger(cas.Count > 0 && ecarts <= cas.Count / 10, $"notifications réelles : {cas.Count - ecarts}/{cas.Count} intégrées comme RIG v2 (tous les XML encore gardés pour le greffe)");
        // En dernier : elle importe des lignes DEMAT_NOTIF de RIG v2, que la réception prendrait pour déjà intégrées.
        await EmisesReellesAsync(cn, edi, commune, greffe, exiger);
    }
}

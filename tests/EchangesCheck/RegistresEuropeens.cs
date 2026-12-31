using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « BRIS » (Serveur\Socle\Echanges\RegistresEuropeens.cs et SyntheseBris.cs), lot 19 du plan-30d57fd7 : « EchangesCheck --bris », et « --bris-temoin » pour A et B seuls, sans base.
//   A. LE DOCUMENT DE SYNTHESE : treize notifications fabriquees (Bris\*.xml, une par modele), puis les memes privees d'un noeud ou d'un attribut a la fois tant que le schema officiel l'accepte ;
//      chaque ligne comparee a BRGenericNotification de RIG v2 compile tel quel (OracleV2\OracleBris.proj) ;
//   B. les enveloppes recues et les reponses, octet a octet, contre BrisEnfor et BrisRefor ;
//   C. les messages que l'archive des echanges garde encore, et l'accuse que RIG v2 a renvoye ; les references de tous les autres ;
//   D. LES ONZE NOTIFICATIONS DE 3801 : RIG v2 n'en garde plus le message, il est refait de leur modele, leur identifiant et leur EUID ; la demande creee, puis la reponse apres la decision de l'agent, comparees ;
//   E. accuses, refus et jumeaux, rejeu, eteint par defaut.
// Aucun nom de RIG_DEV n'est ecrit ni affiche.
internal static partial class BancJudiciaire
{
    private const string DestinataireBris = "10220001", EmetteurOracle = "00053801";
    private static readonly string[] PremiereVersionBris = ["BRANCH_DISCLOSURE", "CHANGE_COMPANY_EUID", "CROSS_BORDER_MERGER"];

    private static string TypeDuModele(string fichier) => Path.GetFileNameWithoutExtension(fichier) switch
    {
        "RegisterBranch" => "REGISTER_BRANCH", "UpdateBranch" => "UPDATE_BRANCH", "CloseBranch" => "CLOSE_BRANCH", "BranchDisclosure" => "BRANCH_DISCLOSURE", "ChangeCompanyEuid" => "CHANGE_COMPANY_EUID",
        "CrossBorderMerger" => "CROSS_BORDER_MERGER", _ => "UPDATE_PARENT_COMP",
    };

    private static EnvoiBris Enveloppe(string emetteur, string identifiant, string type, string xml, PieceBris? piece = null) => new()
    {
        version = "V2020.01", emetteur = DestinataireBris, destinataire = emetteur, dateHeureGenerationXml = new DateTime(2026, 12, 23, 9, 0, 0),
        formalite = new FormaliteBris { greffeDestinataire = new GreffeBris { codeEdi = "G" + emetteur[4..], codeGreffe = emetteur[4..], codeSes = emetteur }, messageId = identifiant, typeFormalite = type, xmlBris = xml, pieceJointe = piece },
    };

    /// <summary>L'oracle joue tous les cas : par numero, ses octets et son texte.</summary>
    private static async Task<Dictionary<int, (byte[]? Octets, string[] Texte)>> OracleBrisAsync(string racine, string sourcesV2, string schemas, IReadOnlyDictionary<int, (string Sorte, byte[] Octets)> cas)
    {
        var bin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-bris") + Path.DirectorySeparatorChar;
        var (codeBuild, sortieBuild) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleBris.proj"), "--nologo", "-v:q", $"-p:OutputPath={bin}", $"-p:SourcesV2={sourcesV2}");
        if (codeBuild != 0) throw new InvalidOperationException("OracleBris ne compile pas : " + sortieBuild);
        var dossier = Directory.CreateTempSubdirectory("rigv3-bris-").FullName;
        try
        {
            foreach (var (n, c) in cas) await File.WriteAllBytesAsync(Path.Combine(dossier, $"{n}.{c.Sorte}"), c.Octets);
            var (code, sortie) = await Lancer(bin + "OracleBris.exe", dossier, schemas);
            if (code != 0) throw new InvalidOperationException(sortie);
            return cas.Keys.ToDictionary(n => n, n =>
            {
                var octets = Path.Combine(dossier, n + ".v2");
                return (File.Exists(octets) ? File.ReadAllBytes(octets) : null, File.ReadAllText(Path.Combine(dossier, n + ".txt")).Split('\u0001'));
            });
        }
        finally { Directory.Delete(dossier, true); }
    }

    /// <summary>Le message, puis lui-meme prive d'un noeud ou d'un attribut a la fois.</summary>
    private static IEnumerable<(string Quoi, byte[] Xml)> Variantes(byte[] xml)
    {
        yield return ("entier", xml);
        var noeuds = MessagesExtelia.Lire(xml).SelectNodes("//*")!.Count;
        for (var i = 1; i < noeuds; i++)
        {
            XmlElement Noeud(XmlDocument d) => (XmlElement)d.SelectNodes("//*")![i]!;
            var sans = MessagesExtelia.Lire(xml);
            var n = Noeud(sans);
            var nom = n.ParentNode!.LocalName + "/" + n.LocalName;
            var attributs = n.Attributes.Cast<XmlAttribute>().Where(a => a.Prefix != "xmlns" && a.Name != "xmlns").Select(a => a.Name).ToList();
            n.ParentNode.RemoveChild(n);
            yield return ("sans " + nom, Encoding.UTF8.GetBytes(sans.OuterXml));
            foreach (var a in attributs)
            {
                var moins = MessagesExtelia.Lire(xml);
                Noeud(moins).RemoveAttribute(a);
                yield return ($"sans {nom}@{a}", Encoding.UTF8.GetBytes(moins.OuterXml));
            }
        }
    }

    /// <summary>A et B : ce que l'agent lit et ce que la plateforme recoit, contre le code de RIG v2 ; aucune base.</summary>
    public static async Task TemoinBrisAsync(string racine, string sourcesV2, Action<bool, string> exigerBrut, IReadOnlyList<(string Type, byte[] Xml)>? gardes = null)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "BRIS : " + quoi);
        // Les schemas du partage, une fois sur le poste : chaque variante les relit.
        var schemas = Directory.CreateTempSubdirectory("rigv3-schemas-").FullName;
        try
        {
            foreach (var f in Directory.GetFiles(Path.Combine(Schemas, "Bris"), "*.xs?", SearchOption.AllDirectories))
            {
                var ici = Path.Combine(schemas, Path.GetRelativePath(Schemas, f));
                Directory.CreateDirectory(Path.GetDirectoryName(ici)!);
                File.Copy(f, ici);
            }
            var reglages = new ReglagesBris(DestinataireBris, null, schemas, new Dictionary<string, GreffeInfogreffe>());
            var (cas, dits, refusees) = (new Dictionary<int, (string Sorte, byte[] Octets)>(), new Dictionary<int, string>(), 0);
            var modeles = Directory.GetFiles(Path.Combine(racine, "tests", "EchangesCheck", "Bris"), "*.xml").Order(StringComparer.Ordinal).ToList();
            foreach (var modele in modeles.Where(m => !PremiereVersionBris.Contains(TypeDuModele(m))))
                foreach (var (quoi, xml) in Variantes(await File.ReadAllBytesAsync(modele)))
                {
                    if (RegistresEuropeens.Invalide(xml, TypeDuModele(modele), reglages) is not null) { refusees++; continue; }
                    dits[cas.Count] = Path.GetFileNameWithoutExtension(modele) + " " + quoi;
                    cas[cas.Count] = (TypeDuModele(modele), xml);
                }
            foreach (var (type, xml) in gardes ?? []) { dits[cas.Count] = "message gardé"; cas[cas.Count] = (type, xml); }
            var notifications = cas.Count;
            // Les enveloppes : avec et sans piece, et chaque type ; les reponses : acceptee, refusee avec accents et caracteres du XML, et un long motif.
            foreach (var m in modeles)
                foreach (var piece in new[] { null, new PieceBris { fichierPieceJointe = "C0002A0139L000004D20260217H145741TPIJTES003PBRIS.pdf", formatFichier = "PDF", nomFichier = "Statuts à jour.pdf", referenceFichier = "Réf & 1" } })
                    cas[cas.Count] = ("enveloppe", RegistresEuropeens.Ecrire(Enveloppe(EmetteurOracle, "M-0000000001", TypeDuModele(m), "C0002A0139L000004D20260217H145741TPIJTES002PBRIS.xml", piece)));
            var reponses = cas.Count;
            foreach (var (id, code, motif) in new[] { ("M-0000000001", "TRAITE_OK", ""), ("M-0000000002", "REJET_AUTRE", "Succursale déjà radiée : l'agent < le greffe > & « Cie »"), ("M-0000000003", "REJET_AUTRE", string.Concat(Enumerable.Repeat("Motif très long. ", 60)).Trim()), ("M-4", "REJET_AUTRE", "Deux lignes\r\nde motif") })
                cas[cas.Count] = ("reponse", Encoding.UTF8.GetBytes($"{id}\n{code}\n{motif}"));
            var v2 = await OracleBrisAsync(racine, sourcesV2, schemas, cas);

            var ecarts = new List<string>();
            var erreursEgales = 0;
            for (var n = 0; n < notifications; n++)
            {
                var attendu = v2[n].Texte;
                string[] obtenu;
                try
                {
                    var doc = MessagesExtelia.Lire(cas[n].Octets);
                    var (sousTitre, lignes) = SyntheseBris.Rediger(doc);
                    var siege = SyntheseBris.Notification(doc) is { Type: "UPDATE_PARENT_COMP" } x ? SyntheseBris.ChangementSiege(x.Noeud)?.Siege : null;
                    obtenu = ["", siege?.Code ?? "", siege?.Libelle ?? "", sousTitre, "", "", .. lignes.SelectMany(l => new[] { l.Paragraphe, l.Libelle, l.Valeur })];
                }
                catch (InvalidOperationException) { obtenu = ["refus"]; }
                if (obtenu[0] == "refus" && attendu[0].Length > 0) { erreursEgales++; continue; }
                if (siegeAbsent(attendu)) attendu = [attendu[0], "", "", .. attendu[3..]];
                if (obtenu.SequenceEqual(attendu)) continue;
                var i = obtenu.Zip(attendu).TakeWhile(p => p.First == p.Second).Count();
                ecarts.Add($"{dits[n]} (case {i} : « {(dits[n] == "message gardé" ? "…" : attendu.ElementAtOrDefault(i))} » contre « {(dits[n] == "message gardé" ? "…" : obtenu.ElementAtOrDefault(i))} », {attendu.Length}/{obtenu.Length})");
            }
            static bool siegeAbsent(string[] t) => t.Length > 2 && !t[1].StartsWith("IsCompany", StringComparison.Ordinal);
            Exiger(notifications >= 100 && ecarts.Count == 0, $"document de synthèse : {notifications - ecarts.Count}/{notifications} notifications ({modeles.Count - PremiereVersionBris.Length} modèles, leurs variantes et {gardes?.Count ?? 0} messages gardés ; {refusees} variantes que le schéma refuse, {erreursEgales} que RIG v2 refuse aussi) aux lignes de RIG v2"
                + (ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(12))));
            var (justes, premiers) = (0, new List<string>());
            for (var n = notifications; n < cas.Count; n++)
            {
                byte[] v3;
                if (n < reponses) v3 = RegistresEuropeens.Ecrire(RegistresEuropeens.Lire<EnvoiBris>(cas[n].Octets));
                else
                {
                    var t = Encoding.UTF8.GetString(cas[n].Octets).Split('\n', 3);
                    var le = DateTime.Parse(MessagesExtelia.Valeur(MessagesExtelia.Lire(v2[n].Octets!).DocumentElement, "dateHeureGenerationXml"), CultureInfo.InvariantCulture);
                    v3 = RegistresEuropeens.Reponse(t[0], t[1], t[2], EmetteurOracle, DestinataireBris, le);
                }
                if (v2[n].Octets is { } o && o.AsSpan().SequenceEqual(v3)) justes++;
                else premiers.Add($"{cas[n].Sorte} {n} ({PremierEcart(v2[n].Octets ?? [], v3)})");
            }
            Exiger(justes == cas.Count - notifications, $"{reponses - notifications} enveloppes et {cas.Count - reponses} réponses : {justes}/{cas.Count - notifications} aux octets de RIG v2{(premiers.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", premiers.Take(5)))}");
        }
        finally { Directory.Delete(schemas, true); }
    }

    private static byte[] ArchiveBris(byte[] technique, string racineNom, params (string Nom, byte[] Octets)[] pieces)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (nom, octets) in pieces.Prepend((racineNom + "TXMLTCS001PBRIS.xml", technique))) { using var s = zip.CreateEntry(nom).Open(); s.Write(octets); }
        return ms.ToArray();
    }

    private static async Task BrisAsync(Banc b, string racine, string sourcesV2, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "BRIS : " + quoi);
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var greffes = (await Lire(edi, "SELECT CodeGreffeRIG g, CodeClientExperian c, CodeAbonneExperian a, CodeGreffeExtelia x FROM CODE_GREFFE WHERE CodeClientExperian IS NOT NULL AND CodeAbonneExperian IS NOT NULL"))
            .GroupBy(l => ((string)l["g"]!).Trim()).ToDictionary(l => l.Key, l => new GreffeInfogreffe(((string)l.First()["c"]!).Trim(), ((string)l.First()["a"]!).Trim(), (l.First()["x"] as string ?? "").Trim()));
        var (client, abonne) = (greffes[Greffe].CodeClient, greffes[Greffe].CodeAbonne);
        var reglages = new ReglagesBris(DestinataireBris, "PINTGREF", Schemas, greffes);
        await Copier(b, "SELECT TOP (0) * FROM dbo.BRIS_NOTIF", "v2.BRIS_NOTIF");
        await Copier(b, "SELECT TOP (0) * FROM dbo.GED_RIG", "v2.GED_RIG");

        // --- C. Les messages gardes, d'autres greffes : recus et integres par la V3 dans la base jetable ; leur contenu ne sort pas d'ici.
        var gardes = await Lire(edi, "SELECT f.FLUENT_ID_FLUENT i, f.FLUENT_CODE_GREFFE g, f.FLUENT_FLUX f, f.FLUENT_REFERENCE r, e.FICENT_NOM_FICHIER n, e.FICENT_FICHIER z FROM FLUX_ENTRANT f LEFT JOIN FICHIER_ENTRANT e ON e.FICENT_ID_FICENT = f.FLUENT_ID_FICENT WHERE f.FLUENT_CODE_EDI = 'BRIS' AND f.FLUENT_FLUX IS NOT NULL ORDER BY 1");
        var notificationsGardees = new List<(string, byte[])>();
        var (fluxEgaux, lus, ecartsGardes) = (0, 0, new List<string>());
        foreach (var m in gardes)
        {
            var (flux, nom, greffe) = ((byte[])m["f"]!, (string)m["n"]!, ((string)m["g"]!).Trim());
            var f = RegistresEuropeens.Lire<EnvoiBris>(flux).formalite!;
            var zip = m["z"] as byte[];
            // L'archive n'est plus la : le flux garde, autour d'une notification fabriquee du meme type.
            zip ??= ArchiveBris(flux, nom[..nom.IndexOf("TENFOR", StringComparison.Ordinal)], (f.xmlBris!, await File.ReadAllBytesAsync(Directory.GetFiles(Path.Combine(racine, "tests", "EchangesCheck", "Bris"), "*.xml").First(x => TypeDuModele(x) == f.typeFormalite))));
            if (m["z"] is byte[])
            {
                using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
                notificationsGardees.Add((f.typeFormalite!, MessagesExtelia.Octets(archive.GetEntry(f.xmlBris!)!)));
            }
            var refus = await RegistresEuropeens.RecevoirAsync(b.Commune, reglages, nom, zip, null, DateTime.Now, default);
            var bilan = refus is null ? await RegistresEuropeens.IntegrerAsync(b.Commune, b.Greffe, greffe, reglages, new DistributeurNumeros(), () => DateTime.Now, default) : null;
            var ici = (await Lire(b.Commune, "SELECT TOP (1) Flux f, Reference r, Etat e, Erreur x FROM edi.FluxEntrant WHERE CodeEdi = 'BRIS' AND CodeGreffe = @g ORDER BY Id DESC", ("@g", greffe))).SingleOrDefault();
            if (ici?["f"] is byte[] o && o.AsSpan().SequenceEqual(flux)) fluxEgaux++; else ecartsGardes.Add($"flux {m["i"]} ({PremierEcart(flux, ici?["f"] as byte[])})");
            static string Patron(string? r) => System.Text.RegularExpressions.Regex.Replace(r ?? "", "Demande=[A-Z0-9]+;GuidPDF=[0-9a-f-]{36}$", "Demande=#;GuidPDF=#");
            if (bilan is { Integres: 1, EnErreur: 0 } && Patron(ici?["r"] as string) == Patron(m["r"] as string)) lus++; else ecartsGardes.Add($"message {m["i"]} ({refus ?? ici?["x"] ?? "référence"})");
        }
        Exiger(gardes.Count >= 2 && fluxEgaux == gardes.Count && lus == gardes.Count, $"{lus}/{gardes.Count} messages encore gardés ({gardes.Count(m => m["z"] is byte[])} avec son archive) reçus et intégrés, {fluxEgaux} flux aux octets de RIG v2, même référence{(ecartsGardes.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecartsGardes))}");
        await TemoinBrisAsync(racine, sourcesV2, exigerBrut, notificationsGardees);

        var references = await Lire(edi, "SELECT FLUENT_REFERENCE r FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'BRIS'");
        var recomposees = references.Count(l => System.Text.RegularExpressions.Regex.Match((string)l["r"]!, "^IdBris=([^;]+);TypeFormalite=([A-Z_]+)(?:;TypeNotifSiege=(IsCompany[A-Za-z]+) \\((.+)\\))?;Demande=[A-Z0-9]+;GuidPDF=[0-9a-f-]{36}$") is { Success: true } m
            && (m.Groups[3].Success ? m.Groups[2].Value == "UPDATE_PARENT_COMP" && SyntheseBris.Sieges.Any(s => s.Code == m.Groups[3].Value && s.Reference == $"{m.Groups[3].Value} ({m.Groups[4].Value})") : Directory.GetFiles(Path.Combine(racine, "tests", "EchangesCheck", "Bris"), "*.xml").Any(x => TypeDuModele(x) == m.Groups[2].Value)));
        var envoyees = await Lire(edi, "SELECT FLUSOR_REFERENCE r FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'BRIS_REPONSE'");
        var refaites = envoyees.Count(l => System.Text.RegularExpressions.Regex.Match((string)l["r"]!, "^IdentifiantBris=([^;]+);CodeEtatTraitement=([^;]+)(;MotifRejet=.*)?$") is { Success: true } m
            && RegistresEuropeens.Reference(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Success ? "x" : "") == (string)l["r"]!);
        Exiger(references.Count >= 100 && recomposees == references.Count && envoyees.Count >= 50 && refaites == envoyees.Count, $"{recomposees}/{references.Count} messages reçus depuis 09/2024 d'un type connu de la V3, {refaites}/{envoyees.Count} références de réponse refaites");

        // L'accuse que RIG v2 a renvoye, sur une base a part.
        var accuse = (await Lire(edi, "SELECT s.FICSOR_NOM_FICHIER n, s.FICSOR_FICHIER f, e.FICENT_NOM_FICHIER r, e.FICENT_DATE_CREATION d FROM FICHIER_SORTANT s JOIN FICHIER_ENTRANT e ON e.FICENT_ID_FICENT = s.FICSOR_ID_FICENT_AR WHERE s.FICSOR_CODE_EDI = 'BRIS_AR' AND s.FICSOR_FICHIER IS NOT NULL"))[0];
        await using (var a = await BaseJetable.CreerAsync("BrisAccuse"))
        {
            await RigV3.Base.Migrateur.AppliquerAsync(a.Connexion, Path.Combine(racine, "Base", "migrations"));
            await using var cn = new SqlConnection(a.Connexion);
            await cn.OpenAsync();
            var nom = MessagesExtelia.Decoder((string)accuse["n"]!)!;
            var codes = greffes.First(x => x.Value.CodeClient == nom.Client && x.Value.CodeAbonne == nom.Abonne);
            await Lire(cn, "INSERT INTO edi.FichierEntrant (CodeEdi, Etat, Nom, Type, Contenu, CreeLe) VALUES ('BRIS', 2, @n, 'ZIP', 0x00, @le); INSERT INTO edi.NumTransmission (CodeNumTransmission, CodeGreffe, Numero) VALUES ('ARGENBRIS', @g, @x);",
                ("@n", accuse["r"]), ("@le", accuse["d"]), ("@g", codes.Key), ("@x", int.Parse(nom.Transmission, CultureInfo.InvariantCulture) - 1));
            var types = new Dictionary<string, TypeFichierInfogreffe> { ["BRIS"] = new("BRIS_AR", "ARGEN", "BRIS", "ARGENBRIS", DestinataireBris) };
            var refait = await TransmissionsInfogreffe.AccuserAsync(cn, async ct => { var c = new SqlConnection(a.Connexion); await c.OpenAsync(ct); return c; }, codes.Key, codes.Value, Schemas, Path.Combine(b.Dossier, "accuse-bris"), () => nom.Le, default, types);
            var octets = refait.Count == 1 && refait[0].Erreur is null ? await File.ReadAllBytesAsync(refait[0].Chemin) : [];
            Exiger(octets.AsSpan().SequenceEqual((byte[])accuse["f"]!) && refait[0].Nom == (string)accuse["n"]!, $"l'accusé que RIG v2 a renvoyé, refait à l'octet et au nom près{(octets.Length > 0 && octets.AsSpan().SequenceEqual((byte[])accuse["f"]!) ? "" : " ; écart : " + (refait.FirstOrDefault()?.Erreur ?? PremierEcart((byte[])accuse["f"]!, octets)))}");
        }

        // --- D. Les onze notifications de 3801. Leurs dossiers, sans leurs personnes : le numero, le SIREN, la denomination, les EUID des succursales.
        await Lire(b.Greffe, "DELETE FROM v2.BRIS_NOTIF; DELETE FROM v2.GED_RIG;");
        const string lecture = "SELECT c.*, d.DMND_NOM, d.DMND_NUM_INDICATIF, d.DMND_CODE_PROSS, a.AFFRE_LIBELLE, r.ARRV_MODE_ARRIVEE FROM {0}BRIS_NOTIF c JOIN {0}DEMANDE d ON d.DMND_ID_DMND = c.BRSNTF_ID_DMND LEFT JOIN {0}AFFAIRE a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE LEFT JOIN {0}ARRIVEE r ON r.ARRV_ID_ARRV = d.DMND_ID_ARRV";
        var onze = await Lire(b.Rig, string.Format(CultureInfo.InvariantCulture, lecture, "dbo.") + " ORDER BY c.BRSNTF_ID_BRSNTF");
        const string dossiers = "SELECT DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS WHERE DSSRC_NUM_GESTION IN (SELECT DMND_NUM_INDICATIF FROM dbo.DEMANDE WHERE DMND_ID_DMND IN (SELECT BRSNTF_ID_DMND FROM dbo.BRIS_NOTIF))";
        await Copier(b, $"SELECT DSSRC_ID_DSRCS Id, ISNULL(DSSRC_TYPE_RCS, 'B1') TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, CONVERT(date, '20000101') DateImmatriculation, 'C' MotifImmatriculation, DSSRC_DATE_RADIATION DateRadiation, GETDATE() ModifieLe, '1' EtatDossier FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN ({dossiers})", "rcs.Dossier");
        await Copier(b, $"SELECT INSPM_ID_DSRCS Id, INSPM_ID_DSRCS IdPersonne, INSPM_DENOMINATION_USAGE Denomination FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers})", "rcs.Identite");
        await Copier(b, $"SELECT INSPM_ID_DSRCS IdDossier, INSPM_ID_DSRCS IdIdentite FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers})", "rcs.DossierMorale");
        await Copier(b, $"SELECT ETBLS_ID_ETBLS Id, ETBLS_ID_DSRCS IdDossier, 1 Ordre, ISNULL(ETBLS_TYPE_ADRESSE, 'EPM') TypeAdresse, ETBLS_EUID Euid FROM dbo.ETABLISSEMENT WHERE ETBLS_SUPPRIME = 0 AND ETBLS_EUID IS NOT NULL AND ETBLS_ID_DSRCS IN ({dossiers})", "rcs.Etablissement");

        var (reception, sortie) = (Path.Combine(b.Dossier, "bris-recus"), Path.Combine(b.Dossier, "bris-sortie"));
        Directory.CreateDirectory(reception);
        var configuration = Configuration([.. AdressesDuBanc("Bris"), ("Echanges:Bris:Greffes", Greffe), ("Echanges:Bris:DossierReception", reception), ("Echanges:Bris:DossierSchemas", Schemas), ("Echanges:Bris:Destinataire", DestinataireBris), ("Echanges:Bris:IdfCft", "PINTGREF"),
            ($"Echanges:Bris:{Greffe}:CodeClient", client), ($"Echanges:Bris:{Greffe}:CodeAbonne", abonne), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie)]);
        var commune = new BaseRig(b.ChaineCommune);
        EchangeRegistresEuropeens Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeRegistresEuropeens>.Instance);
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));
        string Racine(int n) => $"C{client}A{abonne}L{n:D6}D20261223H090000";
        async Task<byte[]> Deposer(int n, string identifiant, string type, string euid, string? modele = null, Func<string, string>? retouche = null)
        {
            var fichier = Directory.GetFiles(Path.Combine(racine, "tests", "EchangesCheck", "Bris"), "*.xml").First(x => modele is null ? TypeDuModele(x) == type : Path.GetFileNameWithoutExtension(x) == modele);
            var doc = MessagesExtelia.Lire(await File.ReadAllBytesAsync(fichier));
            var societe = type switch { "BRANCH_DISCLOSURE" => "//*[local-name()='DisclosureCompany']/*[local-name()='CompanyEUID']", "CHANGE_COMPANY_EUID" => "//*[local-name()='FormerCompanyEUID']", "CROSS_BORDER_MERGER" => "//*[local-name()='MergingCompany']/*[local-name()='CompanyEUID']", _ => "//*[local-name()='CompanyData']/*[local-name()='CompanyEUID']" };
            if (euid.Length > 0) doc.SelectSingleNode(societe)!.InnerText = euid;
            var xml = Racine(n) + "TPIJTES002PBRIS.xml";
            var technique = RegistresEuropeens.Ecrire(Enveloppe(client + abonne, identifiant, type, xml));
            if (retouche is not null) technique = Encoding.UTF8.GetBytes(retouche(Encoding.UTF8.GetString(technique)));
            var zip = ArchiveBris(technique, Racine(n), (xml, Encoding.UTF8.GetBytes(doc.OuterXml)));
            await File.WriteAllBytesAsync(Path.Combine(reception, Racine(n) + "TENFORPBRIS.zip"), zip);
            return zip;
        }
        static string Euid(Dictionary<string, object?> l) => ((string)l["DMND_NOM"]!).Split("EUID : ")[^1].Trim();
        var numero = 0;
        var premier = Array.Empty<byte>();
        foreach (var l in onze) { var zip = await Deposer(++numero, (string)l["BRSNTF_IDENTIFIANT_BRIS"]!, ((string)l["BRSNTF_TYPE_FORMALITE"]!).Trim(), Euid(l)); if (numero == 1) premier = zip; }
        var eteint = Echange(Configuration(("Echanges:Bris:DossierReception", reception)));
        Exiger(!eteint.EstActif(Greffe) && await TourAsync(eteint, catalogue) == "" && Directory.GetFiles(reception).Length == onze.Count, "éteint par défaut : sans Echanges:Bris:Greffes, aucun fichier n'est pris");
        var deja = (await JournalAsync(b)).Count;
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeIntegrer);
        var (memes, ecarts) = (0, new List<string>());
        async Task<Dictionary<string, object?>?> Notee(object? identifiant) => (await Lire(b.Greffe, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, lecture, "v2.")) + " WHERE c.BRSNTF_IDENTIFIANT_BRIS = @i", ("@i", identifiant))).SingleOrDefault();
        foreach (var v2 in onze)
        {
            if (await Notee(v2["BRSNTF_IDENTIFIANT_BRIS"]) is not { } v3) { ecarts.Add($"{v2["BRSNTF_ID_BRSNTF"]} (absente)"); continue; }
            var differents = new[] { "BRSNTF_TYPE_FORMALITE", "DMND_NOM", "DMND_NUM_INDICATIF", "AFFRE_LIBELLE", "ARRV_MODE_ARRIVEE" }.Where(c => !Memes(v2[c], v3[c])).ToList();
            // RIG v2 cree la demande sous ARRIVEE (EdiBrisEdiEntrant.cs:426) ; MY et MB2, lus aujourd'hui, sont la qualification faite ensuite par l'agent.
            if ((v3["DMND_CODE_PROSS"] as string)?.Trim() != "ARRIVEE") differents.Add("processus");
            if ((string?)v3["BRSNTF_ETAT_TRAITEMENT"] is not { } etat || etat.Trim() != "1") differents.Add("état");
            if ((await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = UPPER(CONVERT(varchar(40), @g)) AND DATALENGTH(GDRG_FICHIER) > 1000", ("@g", v3["BRSNTF_GUID_BRIS_PDF"])))[0]["n"] is not 1) differents.Add("document");
            // La demande que l'agent a rattachee ensuite : RIG v2 ne connait pas le dossier a l'arrivee (radie, ou nom demande a BRIS).
            if (differents.Count == 0) memes++; else ecarts.Add($"{v2["BRSNTF_ID_BRSNTF"]} {v2["BRSNTF_TYPE_FORMALITE"]} ({string.Join(", ", differents)})");
        }
        var dits = (await JournalAsync(b)).Skip(deja).Select(j => j.Split('\n')[0]).ToList();
        // 3801 : le nom de l'unique changement d'identifiant vient du service SearchLed, et le dossier de la derniere etait radie a l'arrivee.
        Exiger(onze.Count == 11 && memes >= 9 && ecarts.All(e => e.StartsWith("7 ", StringComparison.Ordinal) || e.StartsWith("11 ", StringComparison.Ordinal)) && dits.Count == 0,
            $"{memes}/{onze.Count} notifications de 3801 : même demande, même titre, même dossier, même affaire que RIG v2{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts))}{(dits.Count == 0 ? "" : " ; journal : " + string.Join(" | ", dits.Take(3)))}");

        // Rejouees : le meme fichier, puis le meme message dans un autre fichier.
        async Task<int> Compter() => (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.BRIS_NOTIF"))[0]["n"]!;
        await File.WriteAllBytesAsync(Path.Combine(reception, Racine(1) + "TENFORPBRIS.zip"), premier);
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        var apresFichier = await Compter();
        deja = (await JournalAsync(b)).Count;
        await Deposer(++numero, (string)onze[0]["BRSNTF_IDENTIFIANT_BRIS"]!, "REGISTER_BRANCH", Euid(onze[0]));
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        Exiger(apresFichier == onze.Count && await Compter() == onze.Count && string.Join(" ", (await JournalAsync(b)).Skip(deja)).Contains("a déjà été intégré", StringComparison.Ordinal), $"rejouées sans doublon : le même fichier n'entre pas, le même message dans un autre fichier est refusé et dit ({await Compter()} notifications)");

        // L'agent decide : les demandes prennent l'etat et le motif que RIG_DEV leur a donnes ; la V3 en tire le code et la reponse.
        Exiger(!await RegistresEuropeens.ReponsesDuesAsync(b.Greffe, default), "une notification pas encore traitée n'appelle aucune réponse");
        foreach (var l in onze)
        {
            var d = (await Lire(b.Rig, "SELECT DMND_ETAT_DEMANDE e FROM DEMANDE WHERE DMND_ID_DMND = @d", ("@d", l["BRSNTF_ID_DMND"])))[0];
            var ici = (await Notee(l["BRSNTF_IDENTIFIANT_BRIS"]))!;
            await Lire(b.Greffe, "UPDATE rcs.Demande SET Etat = @e WHERE Id = @d", ("@e", ((string)d["e"]!).Trim()), ("@d", ici["BRSNTF_ID_DMND"]));
            foreach (var m in await Lire(b.Rig, "SELECT e.EVNAT_ID_EVNAT i, e.EVNAT_TYPE_EVENEMENT t, m.MTFEV_NUM_ORDRE o, m.MTFEV_CODE_MOTIF c, m.MTFEV_TEXTE_MOTIF x FROM EVENEMENT_ATTENDU e LEFT JOIN MOTIF_EVENEMENT m ON m.MTFEV_ID_EVNAT = e.EVNAT_ID_EVNAT WHERE e.EVNAT_ID_DMND = @d ORDER BY 1, 3", ("@d", l["BRSNTF_ID_DMND"])))
                await Lire(b.Greffe, """
                    IF NOT EXISTS (SELECT 1 FROM rcs.TypeReclamation WHERE Code = @t) INSERT INTO rcs.TypeReclamation (Code) VALUES (@t);
                    IF @x IS NOT NULL AND NOT EXISTS (SELECT 1 FROM ref.Motif WHERE Code = @c) INSERT INTO ref.Motif (Code) VALUES (@c);
                    IF NOT EXISTS (SELECT 1 FROM rcs.Reclamation WHERE IdV2 = @i) INSERT INTO rcs.Reclamation (IdDemande, TypeReclamation, IdV2) VALUES (@d, @t, @i);
                    IF @x IS NOT NULL INSERT INTO rcs.ReclamationMotif (IdReclamation, Ordre, Motif, Texte) SELECT Id, ISNULL(@o, 1), @c, @x FROM rcs.Reclamation WHERE IdV2 = @i;
                    """, ("@d", ici["BRSNTF_ID_DMND"]), ("@t", m["t"]), ("@i", m["i"]), ("@o", m["o"] is null ? null : Convert.ToInt32(m["o"], CultureInfo.InvariantCulture)), ("@c", m["c"]), ("@x", m["x"]));
        }
        deja = (await JournalAsync(b)).Count;
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        var (repondues, ecartsReponses) = (0, new List<string>());
        foreach (var v2 in onze)
        {
            var v3 = (await Notee(v2["BRSNTF_IDENTIFIANT_BRIS"]))!;
            var differents = new[] { "BRSNTF_CODE_ETAT_TRAITEMENT", "BRSNTF_MOTIF_REJET", "BRSNTF_ETAT_TRAITEMENT" }.Where(c => !Memes(v2[c], v3[c])).ToList();
            var envoi = (await Lire(b.Commune, "SELECT x.Reference r, x.Flux f, f.Nom n, f.Contenu c, f.Etat e FROM edi.FluxSortant x JOIN edi.FichierSortant f ON f.Id = x.IdFichier WHERE x.CodeEdi = 'BRIS_REPONSE' AND x.RigId = @i", ("@i", v3["BRSNTF_ID_BRSNTF"]))).SingleOrDefault();
            if (envoi is null) differents.Add("réponse absente");
            else
            {
                var gardee = (await Lire(edi, "SELECT FLUSOR_REFERENCE r FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'BRIS_REPONSE' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_RIG_ID = @i", ("@g", Greffe), ("@i", v2["BRSNTF_ID_BRSNTF"]))).SingleOrDefault()?["r"] as string;
                if (gardee is not null && gardee != (string)envoi["r"]!) differents.Add("référence");
                var doc = MessagesExtelia.Lire((byte[])envoi["f"]!).DocumentElement;
                if (MessagesExtelia.Valeur(doc, "formalite/messageId") != ((string)v2["BRSNTF_IDENTIFIANT_BRIS"]!).Trim() || MessagesExtelia.Valeur(doc, "formalite/codeEtatTraitement") != ((string)v2["BRSNTF_CODE_ETAT_TRAITEMENT"]!).Trim()) differents.Add("contenu");
                if (!File.Exists(Path.Combine(sortie, (string)envoi["n"]!)) || !Memes(envoi["f"], File.ReadAllBytes(Path.Combine(sortie, (string)envoi["n"]!)))) differents.Add("fichier");
            }
            if (differents.Count == 0) repondues++; else ecartsReponses.Add($"{v2["BRSNTF_ID_BRSNTF"]} ({string.Join(", ", differents)})");
        }
        dits = [.. (await JournalAsync(b)).Skip(deja).Select(j => j.Split('\n')[0])];
        Exiger(repondues == onze.Count && dits.Count == 0, $"{repondues}/{onze.Count} réponses déposées et non envoyées : code, motif et état de RIG v2, et la référence des 5 que l'archive garde{(ecartsReponses.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecartsReponses))}{(dits.Count == 0 ? "" : " ; journal : " + string.Join(" | ", dits.Take(3)))}");
        Exiger(!(await TourAsync(echange, catalogue, "aucune")).Contains(EchangeJudiciaire.ChargeEnvoyer, StringComparison.Ordinal), "une notification répondue ne l'est pas deux fois");
        Exiger(Directory.GetFiles(sortie, "*TARGENPBRIS.xml").Length >= onze.Count, $"chaque fichier reçu a son accusé déposé ({Directory.GetFiles(sortie, "*TARGENPBRIS.xml").Length})");

        // --- E. Accuse et compte rendu de nos reponses.
        var notre = Path.GetFileName(Directory.GetFiles(sortie, "*TREFORPBRIS.xml").Order(StringComparer.Ordinal).First());
        string Message(string type, string suite) => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><{type}><version>V2014.01</version><emetteur>{DestinataireBris}</emetteur><destinataire>{client}{abonne}</destinataire><dateHeureGenerationXml>2026-12-23T10:00:00</dateHeureGenerationXml><nomFichierRecu>{notre}</nomFichierRecu><dateHeureFichierRecu>2026-12-23T09:59:00</dateHeureFichierRecu>{suite}</{type}>";
        async Task Rendre(int n, string type, string suite) => await File.WriteAllTextAsync(Path.Combine(reception, $"{Racine(n)}T{type}PBRIS.xml"), Message(type, suite));
        async Task<Dictionary<string, object?>> Suivi() => (await Lire(b.Commune, "SELECT AccuseRecuLe a, EtatCompteRendu e, Etat s FROM edi.FichierSortant WHERE Nom = @n", ("@n", notre)))[0];
        deja = (await JournalAsync(b)).Count;
        await Rendre(200, "ARGEN", "");
        await Rendre(201, "CTGEN", "<traitementFichier><accepte><nombreFormalitesAcceptees>1</nombreFormalitesAcceptees></accepte></traitementFichier>");
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeIntegrer);
        var (suivi, journal) = (await Suivi(), string.Join(" | ", (await JournalAsync(b)).Skip(deja).Select(j => j.Split('\n')[0])));
        Exiger(suivi["a"] is not null && (string?)suivi["e"] == "TC" && journal == "", $"l'accusé puis le compte rendu de BRIS notés sur notre réponse ({suivi["e"]}){(journal == "" ? "" : " ; journal : " + journal[..Math.Min(400, journal.Length)])}");
        await Rendre(202, "CTGEN", "<traitementFichier><rejetFichier><codeErreur>AUTRE_ERREUR</codeErreur><libelleErreur>Rejet du banc</libelleErreur></rejetFichier></traitementFichier>");
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        suivi = await Suivi();
        Exiger((string?)suivi["e"] == "RT" && suivi["s"] is 7 && string.Join(" ", (await JournalAsync(b)).Skip(deja)).Contains("Rejet du banc", StringComparison.Ordinal), $"une réponse rejetée par BRIS passe en erreur et se dit (état {suivi["s"]})");

        // Les refus : un type inconnu, une notification d'un autre type que son enveloppe, un message sans son XML ; puis le jumeau juste, un evenement sur le siege.
        async Task<(int Notifications, string Journal, Dictionary<string, object?> Flux)> Essai(string identifiant, string type, string modele, Func<string, string>? retouche = null)
        {
            var (avant, j) = (await Compter(), (await JournalAsync(b)).Count);
            await Deposer(++numero, identifiant, type, "", modele, retouche);
            await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
            var flux = (await Lire(b.Commune, "SELECT TOP (1) Etat e, Erreur x, Reference r FROM edi.FluxEntrant WHERE CodeEdi = 'BRIS' ORDER BY Id DESC"))[0];
            return (await Compter() - avant, string.Join(" ", (await JournalAsync(b)).Skip(j)), flux);
        }
        var autre = await Essai("M-9000000001", "CLOSE_BRANCH", "UpdateBranch");
        Exiger(autre.Notifications == 0 && autre.Flux["e"] is not 2 && (autre.Flux["x"] as string)?.Length > 0, "une notification d'un autre type que son enveloppe est refusée, son flux gardé avec l'erreur");
        var perdu = await Essai("M-9000000002", "CLOSE_BRANCH", "CloseBranch", t => t.Replace("TPIJTES002", "TPIJTES009", StringComparison.Ordinal));
        Exiger(perdu.Notifications == 0 && (perdu.Flux["x"] as string)?.Contains("TPIJTES009", StringComparison.Ordinal) == true, "un message dont le XML manque est refusé et nomme la pièce absente");
        var siege = await Essai("M-9000000003", "UPDATE_PARENT_COMP", "CompanyNameChange");
        var nomme = (await Notee("M-9000000003"))?["DMND_NOM"] as string;
        Exiger(siege.Notifications == 1 && siege.Journal == "" && (siege.Flux["r"] as string)?.Contains(";TypeNotifSiege=IsCompanyNameChange (Modification de la dénomination du siège);Demande=", StringComparison.Ordinal) == true
            && nomme?.StartsWith("Notification BRIS - Evènement sur le siège - Modification de la dénomination du siège - EUID : DE", StringComparison.Ordinal) == true, $"un évènement sur le siège d'une société inconnue du greffe entre, son titre et sa référence disent lequel ({nomme}{(siege.Journal == "" ? "" : " ; " + siege.Journal[..Math.Min(300, siege.Journal.Length)])})");
        var fusion = await Essai("M-9000000004", "CROSS_BORDER_MERGER", "CrossBorderMerger");
        Exiger(fusion.Notifications == 1 && fusion.Journal == "", $"une fusion transfrontalière (première version de BRIS) entre avec son document{(fusion.Journal == "" ? "" : " ; " + fusion.Journal[..Math.Min(300, fusion.Journal.Length)])}");
    }
}

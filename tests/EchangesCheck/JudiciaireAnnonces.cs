using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « ECHANGES JUDICIAIRES », LES ANNONCES LEGALES (Serveur\Socle\Echanges\AnnoncesLegales.cs), lot 17 du plan-9ec7f16d :
//   A. vingt bordereaux TIRES AU SORT parmi ceux partis depuis 2025 : le fichier prepare par la V3 et celui de la methode de RIG v2 (OracleV2\OracleJal.proj),
//      octet a octet, tous conformes au schema des journaux ;
//   B. l'envoi dont l'archive des echanges garde les octets ;
//   C. TOUS les retours de parution que l'archive garde : le zip du journal est refait (les PDF sont fabriques), pris et integre ; la publicite et les pieces
//      classees sont comparees colonne a colonne a RIG v2 ;
//   D. les refus et leurs jumeaux.
internal static partial class BancJudiciaire
{
    private static async Task AnnoncesLegalesAsync(Banc b, string racine, string sourcesV2, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Annonces légales : " + quoi);
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        Console.WriteLine($"INFO  : Annonces légales, {(await Lire(b.Rig, $"SELECT COUNT(*) n FROM BORDEREAU_JAL WHERE BRDRJ_DATE_CREATION >= '{Depuis}'"))[0]["n"]} bordereaux depuis 2025 dans RIG_DEV");
        var tires = (await Lire(b.Rig, $"SELECT TOP ({Tirage}) BRDRJ_ID_BRDRJ i FROM BORDEREAU_JAL WHERE BRDRJ_DATE_CREATION >= '{Depuis}' AND BRDRJ_ETAT_XML = '3' ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), BRDRJ_ID_BRDRJ))")).Select(l => (int)l["i"]!).ToList();
        await Copier(b, $"SELECT * FROM dbo.BORDEREAU_JAL WHERE BRDRJ_ID_BRDRJ IN ({string.Join(",", tires)})", "jeu.BordereauJournalV2");
        await Copier(b, "SELECT * FROM dbo.DESTINATAIRE_INSTITUTIONNEL", "v2.DESTINATAIRE_INSTITUTIONNEL");
        await Lire(b.Greffe, "UPDATE jeu.BordereauJournalV2 SET BRDRJ_ETAT_XML = '2', BRDRJ_DATE_CREA_XML = NULL");
        var (reception, sortie) = (Path.Combine(b.Dossier, "jal-recus"), Path.Combine(b.Dossier, "jal-sortie"));
        Directory.CreateDirectory(reception);
        var commune = new BaseRig(b.ChaineCommune);
        EchangeAnnoncesLegales Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeAnnoncesLegales>.Instance, Boite(b));
        var configuration = Configuration([.. AdressesDuBanc("AnnoncesLegales"), ("Echanges:AnnoncesLegales:Greffes", Greffe), ("Echanges:AnnoncesLegales:DossierReception", reception), ("Echanges:AnnoncesLegales:DossierSchemas", Schemas), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie)]);
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));

        // --- A. L'envoi, contre la methode de RIG v2.
        Exiger(await TourAsync(Echange(Configuration((EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie))), catalogue) == "" && !Directory.Exists(sortie), "éteint par défaut : sans Echanges:AnnoncesLegales:Greffes, aucun bordereau ne part");
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        var flux = await Lire(b.Commune, "SELECT f.Id, f.RigId, f.Flux, f.CreeLe, f.Reference, s.Nom, s.Contenu, s.Etat FROM edi.FluxSortant f LEFT JOIN edi.FichierSortant s ON s.Id = f.IdFichier WHERE f.CodeEdi = 'JAL_JUD' ORDER BY f.Id");
        // Un bordereau de journal a change de numero en rejoignant ceux du BODACC (edi.Bordereau) : le programme temoin lit RIG_DEV, il lui faut celui de RIG v2.
        foreach (var f in flux) f["RigId"] = (await Lire(b.Greffe, "SELECT TRY_CONVERT(int, IdV2) AS i FROM edi.Bordereau WHERE Id = @i", ("@i", f["RigId"])))[0]["i"] ?? f["RigId"];
        var source = await File.ReadAllTextAsync(Path.Combine(sourcesV2, "Edi", "DLL", "EdiMetier", "EdiJalJud", "EdiJalJudEdiSortant.cs"));
        var debut = source.IndexOf("private string _GenererXmlParution(", StringComparison.Ordinal);
        var fin = source.IndexOf("return xmlDoc.ToString();", debut, StringComparison.Ordinal);
        var extrait = Path.Combine(b.Dossier, "Extrait.cs");
        await File.WriteAllTextAsync(extrait, "using System; using System.Xml.Linq; internal partial class Extrait {\n" + source[debut..source.IndexOf('}', fin)] + "}\n}\n");
        var temoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-jal") + Path.DirectorySeparatorChar;
        var (construit, sortieConstruction) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleJal.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}", $"-p:Extrait={extrait}");
        Exiger(construit == 0, "témoin : la méthode de RIG v2 qui écrit le fichier se compile telle quelle (net48)" + (construit == 0 ? "" : " : " + string.Join(" | ", sortieConstruction.Split('\n').Where(l => l.Contains("error")).Take(2))));
        if (construit != 0) return;
        var (dossierV2, liste) = (Path.Combine(b.Dossier, "jal-v2"), Path.Combine(b.Dossier, "jal.txt"));
        Directory.CreateDirectory(dossierV2);
        await File.WriteAllLinesAsync(liste, flux.Select(f => $"{f["RigId"]};{f["Id"]};{f["CreeLe"]:s}"));
        var (code, dit) = await Lancer(temoin + "OracleJal.exe", "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True", dossierV2, liste);
        var (justes, ecarts) = (0, new List<string>());
        if (code == 0)
            foreach (var f in flux)
            {
                var v2 = await File.ReadAllBytesAsync(Path.Combine(dossierV2, f["RigId"] + ".xml"));
                var v3 = (byte[])f["Flux"]!;
                var depose = Path.Combine(sortie, "AFG38", f["Nom"] as string ?? "?");
                if (v2.AsSpan().SequenceEqual(v3) && File.Exists(depose) && (await File.ReadAllBytesAsync(depose)).AsSpan().SequenceEqual(v2)) justes++;
                else ecarts.Add($"{f["RigId"]} ({(f["Nom"] is null ? "aucun fichier" : PremierEcart(v2, v3))})");
            }
        var etats = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM jeu.BordereauJournalV2 WHERE BRDRJ_ETAT_XML = '3' AND BRDRJ_DATE_CREA_XML IS NOT NULL"))[0]["n"]!;
        Exiger(tires.Count == Tirage && flux.Count == Tirage && justes == Tirage && etats == Tirage,
            $"{justes}/{tires.Count} bordereaux tirés au sort, octet pour octet le fichier de RIG v2, conformes au schéma, déposés et non envoyés{(code == 0 ? "" : " ; témoin : " + string.Join(" | ", dit.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(3)))}{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts))}");
        var noms = flux.Select(f => f["Nom"] as string).ToList();
        Exiger(noms.Select((n, i) => n == $"ITPCL{Greffe}_AFG38_{DateTime.Now:yyyyMMdd}{i + 1:D4}.xml").All(x => x), $"nommés comme RIG v2, un rang par fichier du jour ({noms.FirstOrDefault()})");

        // --- B. Ce que RIG v2 a envoye.
        var envoyes = await Lire(edi, "SELECT FLUSOR_ID_FLUSOR i, FLUSOR_RIG_ID r, FLUSOR_FLUX f, FLUSOR_DATE_CREATION d FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'JAL_JUD' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_FLUX IS NOT NULL", ("@g", Greffe));
        var reels = 0;
        foreach (var e in envoyes)
        {
            var avis = (string)(await Lire(b.Rig, "SELECT BRDRJ_DONNEES_XML x FROM BORDEREAU_JAL WHERE BRDRJ_ID_BRDRJ = @i", ("@i", e["r"])))[0]["x"]!;
            if (AnnoncesLegales.Composer(avis, "V02", (int)e["i"]!, (DateTime)e["d"]!, Greffe).AsSpan().SequenceEqual((byte[])e["f"]!)) reels++;
        }
        Exiger(envoyes.Count > 0 && reels == envoyes.Count, $"{reels}/{envoyes.Count} envoi dont l'archive garde les octets, identique");

        // --- C. Les retours.
        var retours = await Lire(edi, "SELECT FLUENT_RIG_ID i, FLUENT_REFERENCE r, FLUENT_FLUX f FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'JAL_JUD' AND FLUENT_CODE_GREFFE = @g AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT = 2 ORDER BY FLUENT_ID_FLUENT", ("@g", Greffe));
        var ids = string.Join(",", retours.Select(r => r["i"]).Distinct());
        await Copier(b, $"SELECT * FROM dbo.PUBLICITE WHERE PBLCT_ID_PBLCT IN ({ids}) OR PBLCT_ID_PREC_JAL IN ({ids})", "jeu.AnnonceJournalV2");
        await Copier(b, $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN (SELECT PBLCT_ID_EVNPR FROM dbo.PUBLICITE WHERE PBLCT_ID_PBLCT IN ({ids}) OR PBLCT_ID_PREC_JAL IN ({ids}))", "jeu.EvenementV2");
        await Copier(b, "SELECT PRCLL_ID_PRCLL, PRCLL_NUM_PC FROM dbo.PROCEDURE_COLLECTIVE", "jeu.ProcedureCollectiveV2");
        await Copier(b, "SELECT PREVE_ID_PREVE, PREVE_NUM_PRV FROM dbo.PREVENTION", "jeu.PreventionV2");
        await Copier(b, "SELECT MSINS_ID_MSINS, MSINS_NUM_MESURE FROM dbo.MESURE", "jeu.MesureV2");
        await Copier(b, "SELECT TOP (1) * FROM dbo.VIDIGED_INDEX ORDER BY VGIDX_ID_VGIDX", "v2.VIDIGED_INDEX");
        if ((await Lire(b.Greffe, "SELECT OBJECT_ID('v2.GED_RIG') c"))[0]["c"] is null) await Copier(b, "SELECT TOP (0) * FROM dbo.GED_RIG", "v2.GED_RIG");
        await Lire(b.Greffe, "UPDATE jeu.AnnonceJournalV2 SET PBLCT_ETAT_PUBLICITE = '3', PBLCT_NUM_PARUTION = NULL, PBLCT_DATE_REALISATION = NULL, PBLCT_NUM_FACTURE = NULL, PBLCT_DATE_FACTURE = NULL, PBLCT_MONTANT_FACTURE = NULL, PBLCT_DEVISE_FACTURE = NULL");
        byte[] Retour(IEnumerable<(string Identifiant, XElement Avis)> avis, bool pieces = true)
        {
            var lus = avis.ToList();
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                void Ranger(string nom, byte[] octets) { using var s = zip.CreateEntry(nom).Open(); s.Write(octets); }
                Ranger("retour.xml", Encoding.UTF8.GetBytes(new XElement("Retour_XML", new XElement("versionSchema", "V01"), new XElement("dateHeureEmission", "2026-12-23T09:00:00"),
                    lus.Select(a => new XElement("listeRetourAvis", new XElement("identifiantClient", a.Identifiant), a.Avis))).ToString()));
                if (pieces) foreach (var p in lus.SelectMany(a => new[] { a.Avis.Element("referenceFacture")?.Value, a.Avis.Element("referencePublication")?.Value }).Where(p => p is { Length: > 0 }).Distinct()) Ranger(p!, Encoding.ASCII.GetBytes("%PDF-1.4 banc " + p));
            }
            return ms.ToArray();
        }
        XElement Avis(object? octets) => XDocument.Load(new MemoryStream((byte[])octets!)).Root!;
        async Task<string> Deposer(string nom, byte[] zip)
        {
            var avant = (await JournalAsync(b)).Count;
            await File.WriteAllBytesAsync(Path.Combine(reception, nom), zip);
            await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
            return string.Join(" | ", (await JournalAsync(b)).Skip(avant));
        }
        var uniques = retours.GroupBy(r => (int)r["i"]!).Select(g => g.Last()).ToList();
        var journal = await Deposer("ITPCL_AFG38_202612230001ARJAL.zip", Retour(uniques.Select(r => ((string)r["r"]!, Avis(r["f"])))));
        var (bons, ecartsRetour, pieces) = (0, new List<string>(), 0);
        foreach (var r in uniques)
        {
            var id = (int)r["i"]!;
            const string publicite = "SELECT PBLCT_NUM_PARUTION, PBLCT_DATE_REALISATION, PBLCT_NUM_FACTURE, PBLCT_DATE_FACTURE, CONVERT(decimal(19, 4), PBLCT_MONTANT_FACTURE) AS PBLCT_MONTANT_FACTURE, PBLCT_DEVISE_FACTURE, PBLCT_ETAT_PUBLICITE FROM {0} WHERE PBLCT_ID_PBLCT = @i";
            // Un libelle finit par l'heure de reception : il est compare sans elle.
            const string index = "SELECT DISTINCT VGIDX_TYPE_ENTITE, VGIDX_ID_ENTITE, VGIDX_NATURE_DOC, LEFT(VGIDX_LIBELLE, LEN(VGIDX_LIBELLE) - 20) Libelle, VGIDX_TYPE_DEPOSANT, VGIDX_NOM_DEPOSANT, VGIDX_ETAT, VGIDX_EXTENSION, CONVERT(varchar(36), VGIDX_GUID_DOSSIER) Dossier FROM {0}VIDIGED_INDEX WHERE VGIDX_ID_PBLCT = @i ORDER BY VGIDX_NATURE_DOC";
            async Task<string> Etat(SqlConnection cn, string schema)
            {
                string Dire(List<Dictionary<string, object?>> lignes) => string.Join("\n", lignes.SelectMany(l => l.Where(c => c.Key != "Dossier").Select(c => $"{c.Key}={Convert.ToString(c.Value, CultureInfo.InvariantCulture)}")));
                return Dire(await Lire(cn, publicite.Replace("{0}", LiensDuJeu.CibleDe(schema + "PUBLICITE")), ("@i", id))) + "\n" + Dire(await Lire(cn, index.Replace("{0}", schema), ("@i", id)));
            }
            var (v2, v3) = (await Etat(b.Rig, "dbo."), await Etat(b.Greffe, "v2."));
            pieces += v3.Split("VGIDX_NATURE_DOC").Length - 1;
            if (v2 == v3) bons++;
            else ecartsRetour.Add($"{id} ({string.Join(", ", v2.Split('\n').Except(v3.Split('\n')).Concat(v3.Split('\n').Except(v2.Split('\n'))).Select(x => x.Split('=')[0]).Distinct())})");
        }
        var documents = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.GED_RIG WHERE GDRG_REFERENCE IN ('JAL', 'FACTJAL')"))[0]["n"]!;
        var attendus = uniques.SelectMany(r => new[] { Avis(r["f"]).Element("referenceFacture")?.Value, Avis(r["f"]).Element("referencePublication")?.Value }).Where(p => p is { Length: > 0 }).Distinct().Count();
        Exiger(uniques.Count >= 20 && bons >= uniques.Count * 0.9, $"{bons}/{uniques.Count} retours de parution intégrés comme RIG v2 : parution, facture, état, et {pieces} pièces classées{(ecartsRetour.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecartsRetour))}{(journal.Length == 0 ? "" : " ; journal : " + journal[..Math.Min(300, journal.Length)])}");
        Exiger(documents == attendus, $"un PDF qui sert à plusieurs annonces n'est rangé qu'une fois ({documents} documents pour {pieces} pièces)");

        // --- D. Les refus.
        var (cle, modele) = ((string)uniques[0]["r"]!, Avis(uniques[0]["f"]));
        XElement Change(string champ, string? valeur) { var a = new XElement(modele); if (valeur is null) a.Element(champ)!.Remove(); else a.Element(champ)!.Value = valeur; return a; }
        var dejaRecu = await Deposer("double.zip", Retour([(cle, Change("montantFacture", "1.23"))]));
        Exiger(dejaRecu.Contains("déjà reçu", StringComparison.Ordinal) && dejaRecu.Contains("montant facturé", StringComparison.Ordinal), "un retour reçu deux fois est appliqué et dit, avec ce qui change");
        var inconnu = await Deposer("inconnu.zip", Retour([(Greffe + "INCONNU", modele)]));
        Exiger(inconnu.Contains("est introuvable", StringComparison.Ordinal), "une annonce inconnue du greffe est refusée et dite");
        var sansPiece = await Deposer("sans-piece.zip", Retour([(cle, Change("numeroParution", "9999"))], pieces: false));
        var parution = (string?)(await Lire(b.Greffe, "SELECT PBLCT_NUM_PARUTION p FROM jeu.AnnonceJournalV2 WHERE PBLCT_IDENTIFIANT_CLIENT = @i", ("@i", cle)))[0]["p"];
        Exiger(sansPiece.Contains("Impossible de trouver dans le zip", StringComparison.Ordinal) && parution != "9999", "un PDF annoncé et absent : le zip entier est refusé, rien n'est écrit");
        await Lire(b.Greffe, "UPDATE jeu.BordereauJournalV2 SET BRDRJ_ETAT_XML = '2' WHERE BRDRJ_ID_BRDRJ = @a; UPDATE jeu.BordereauJournalV2 SET BRDRJ_ETAT_XML = '2', BRDRJ_DESTINATAIRE = 'ZZZ' WHERE BRDRJ_ID_BRDRJ = @b", ("@a", tires[0]), ("@b", tires[1]));
        var (avantFichiers, avantJournal) = (Directory.GetFiles(sortie, "*", SearchOption.AllDirectories).Length, (await JournalAsync(b)).Count);
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        var ditSortie = string.Join(" ", (await JournalAsync(b)).Skip(avantJournal));
        Exiger(Directory.GetFiles(sortie, "*", SearchOption.AllDirectories).Length == avantFichiers + 1 && ditSortie.Contains("n'a pas de nom d'échange", StringComparison.Ordinal), "un journal sans nom d'échange : son bordereau ne part pas et le journal technique le dit ; l'autre part");
    }
}

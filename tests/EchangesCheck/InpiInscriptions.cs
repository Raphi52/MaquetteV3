using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Les inscriptions transmises à l'INPI avec le PDF de leur liasse (lot 15 du plan-9ec7f16d, Serveur/Socle/Echanges/InpiInscriptions.cs).
//   1. avec RIGV3_FORMALITES_REFERENCE=RIG_DEV : de vrais envois de RIG v2 (FLUX_SORTANT « INPI_SUPDOUBLE_IMR » d'EDI_GREFFE_2025), tirés au sort par nature. La V3 part des DONNÉES du dossier ;
//      son bordereau, sa demande d'archivage et ses références sont comparés à l'octet. Seule la clé signée est reprise de l'original : le secret du greffe n'est pas dans ce dépôt.
//   2. toujours : la transmission de bout en bout sur des bases jetables, PDF fabriqués.
internal static partial class BancDemat
{
    private static readonly string[] TablesInscriptions = ["ETABLISSEMENT", "ACTIVITE", "ENTOURAGE", "MUTATION_FONDS", "PASSAGE_CFE", "INFO_CFE", "DEMANDE", "DEMAT_LIASSE_CFE", "CFE_LIASSE_XML"];

    public static async Task InscriptionsAsync(string racine, Action<bool, string> exiger, int parNature)
    {
        await using var commune = await BaseJetable.CreerAsync("InscrInpiEdi");
        await using var greffe = await BaseJetable.CreerAsync("InscrInpiGreffe");
        var cn = greffe.Connexion;
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        var reelles = await ChoisirSourceAsync();
        await StructureV2Async(cn, TablesInscriptions);
        await Jouer(cn, string.Concat(new[] { "rcs.Action", "rcs.Dossier", "rcs.Adresse", "rcs.Identite", "rcs.DossierMorale", "rcs.DossierPhysique", "rcs.EvenementRegistre", "rcs.InscriptionRegistre", "rcs.Depot", "ref.InformationGreffe" }
            .Select(t => $"ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        foreach (var t in new[] { "CIVILITE", "TYPE_VOIE", "PAYS", "FORME_JURIDIQUE_UTI" })
        {
            var carte = Referentiels.DeV2(t)!;
            await VerserAsync(cn, "ref." + carte.V3, $"SELECT {string.Join(", ", carte.NomsV3.Select(c => $"{c.Key} AS {c.Value}"))} FROM dbo.{t}");
        }
        await VerserAsync(cn, "ref.InformationGreffe", $"SELECT {string.Join(", ", new[] { "CodeGreffe", "CodeGreffePourAdresse" }.Select(c => $"{Referentiels.DeV2("INFO_GREFFE")!.Colonnes.Single(x => x.V3 == c).V2} AS {c}"))} FROM dbo.INFO_GREFFE");
        await using var cnGreffe = new SqlConnection(cn);
        await cnGreffe.OpenAsync();
        if (reelles) await InscriptionsReellesAsync(cn, cnGreffe, exiger, parNature);
        await TransmissionInscriptionsAsync(commune, greffe, exiger);
    }

    /// <summary>Les dossiers de ces inscriptions : tout le dossier (état d'aujourd'hui), les formalités faites ensemble, leurs demandes et leurs dépôts.</summary>
    private static async Task<List<Dictionary<string, object?>>> DossiersInscriptionsAsync(string cn, IEnumerable<int> inscriptions)
    {
        await Jouer(cn, "DELETE FROM rcs.InscriptionRegistre; DELETE FROM rcs.Depot;");
        var actions = await Lignes(sourceRegent, $"""
            SELECT 0 id, a.ACTRC_ID_ACTRC action_, a.ACTRC_ID_DSRCS dossier, a.ACTRC_ID_PSSCF passage, a.ACTRC_ID_INSRC inscription FROM dbo.ACTION_RCS a WHERE a.ACTRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_INSRC IN ({string.Join(",", inscriptions)}))
            """);
        await DossiersRegentAsync(cn, actions);
        var dossiers = string.Join(",", actions.Select(a => a["dossier"]).Distinct());
        await Jouer(cn, "DELETE FROM v2.DEMANDE");
        await CopierLignes(sourceRegent, cn, "dbo.DEMANDE", $"DMND_ID_ACTRC IN (SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))", "v2.DEMANDE");
        await VerserAsync(cn, "rcs.InscriptionRegistre", $"SELECT INSRC_ID_INSRC Id, INSRC_NUM_CHRONO NumeroChrono, RTRIM(INSRC_TYPE_INS_RCS) TypeInscription, INSRC_DATE_FORMALITE DateFormalite, INSRC_ENVOI_INPI EstEnvoyeeInpi, '9' EtatInpi FROM dbo.INSCRIPTION_RCS WHERE INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))");
        await VerserAsync(cn, "rcs.Depot", $"SELECT DPTRC_ID_DPTRC Id, DPTRC_NUM_DEPOT NumeroDepot, DPTRC_DATE DateDepot, RTRIM(DPTRC_CATEGORIE_DEPOT) CategorieDepot FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))");
        foreach (var l in (await Lignes(sourceRegent, $"SELECT ACTRC_ID_ACTRC a, ACTRC_ID_DPTRC d FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IS NOT NULL AND ACTRC_ID_DSRCS IN ({dossiers})")).Chunk(500))
            await Jouer(cn, string.Concat(l.Select(x => $"UPDATE rcs.Action SET IdDepot = {x["d"]} WHERE Id = {x["a"]};")));
        return actions;
    }

    private static async Task InscriptionsReellesAsync(string cn, SqlConnection greffe, Action<bool, string> exiger, int parNature)
    {
        // Les derniers mois de la copie : le dossier d'aujourd'hui y est encore, le plus souvent, celui du jour de l'envoi.
        var envois = await Lignes(EdiDev, "SELECT FLUSOR_ID_FLUSOR flux, FLUSOR_RIG_ID inscription, CASE WHEN FLUSOR_FLUX IS NULL THEN 0 ELSE 1 END garde FROM dbo.FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'INPI_SUPDOUBLE_IMR' AND FLUSOR_CODE_GREFFE = '3801' AND FLUSOR_ETAT = 2 AND FLUSOR_DATE_CREATION >= '20250101'");
        var natures = (await Lignes(RigDev, """
            SELECT i.INSRC_ID_INSRC id, CONCAT(RTRIM(i.INSRC_TYPE_INS_RCS), CASE WHEN i.INSRC_TYPE_INS_RCS IN ('M', 'R') THEN RTRIM(p.PSSGC_TYPE_LIASSE_CFE) END) nature FROM dbo.INSCRIPTION_RCS i JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_INSRC = i.INSRC_ID_INSRC
            JOIN dbo.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.ACTRC_ID_PSSCF WHERE i.INSRC_DATE_FORMALITE >= '20241201'
            """)).GroupBy(l => (int)l["id"]!).ToDictionary(g => g.Key, g => (string)g.First()["nature"]!);
        var groupes = envois.Where(e => natures.ContainsKey(Convert.ToInt32(e["inscription"]))).GroupBy(e => natures[Convert.ToInt32(e["inscription"])]).ToList();
        Console.WriteLine($"  {envois.Count} inscriptions envoyées depuis le 01/01/2025 : {string.Join(", ", groupes.OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))}");
        // La copie d'EDI n'a gardé le contenu que des envois les plus récents.
        Console.WriteLine($"  contenu gardé : {string.Join(", ", groupes.Select(g => $"{g.Key} {g.Count(e => (int)e["garde"]! == 1)}"))}");
        var tirees = groupes.SelectMany(g => g.Where(e => (int)e["garde"]! == 1).OrderBy(e => Convert.ToHexString(System.Security.Cryptography.MD5.HashData(Encoding.ASCII.GetBytes(Graine + e["flux"])))).Take(parNature)).ToList();
        await DossiersInscriptionsAsync(cn, tirees.Select(e => Convert.ToInt32(e["inscription"])));
        var schemas = DepotsInpi.DossierSchemasParDefaut;
        var bilan = new List<(string Nature, bool Egal)>();
        foreach (var e in tirees)
        {
            var (flux, id) = ((int)e["flux"]!, Convert.ToInt32(e["inscription"]));
            var l = (await Lignes(EdiDev, $"SELECT FLUSOR_FLUX x, FLUSOR_REFERENCE r FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FLUSOR = {flux}")).Single();
            var pieces = await Lignes(EdiDev, $"SELECT RTRIM(PIJOSO_PIECE_TYPE) t, PIJOSO_PIECE_JOINTE x FROM dbo.PIECE_JOINTE_SORTANT WHERE PIJOSO_ID_FLUSOR = {flux}");
            var demande = Encoding.UTF8.GetString((byte[])l["x"]!);
            var racineXml = XDocument.Parse(demande.TrimStart('\uFEFF')).Root!;
            string V(string nom) => racineXml.Descendants().FirstOrDefault(x => x.Name.LocalName == nom)?.Value ?? "";
            var codes = new GreffeInpi(V("emetteur")[..4], V("emetteur")[4..], V("codeGreffeEdiDepositaire")[1..], V("identifiantDemandeur"), "");
            var reglages = new ReglagesDepotsInpi("", "", "", null, (string)racineXml.Attribute("version")! ?? V("version"), V("destinataire"), Path.Combine(schemas, "dbor_bordereau.xsd"), Path.Combine(schemas, "geid_demande_archivage_centralisation_document.xsd"),
                new Dictionary<string, GreffeInpi> { [Greffe] = codes });
            var bordereau = pieces.FirstOrDefault(p => (string)p["t"]! == "XML")?["x"] as byte[] ?? [];
            var versement = XDocument.Parse(Encoding.UTF8.GetString(bordereau).TrimStart('\uFEFF')).Descendants().First(x => x.Name.LocalName == "identifiantVersement").Value;
            // Le préfixe du greffe est un paramètre de COMMUN_RIG : celui de l'envoi.
            await Jouer(cn, $"DELETE FROM commun.RIG_PARAMETRE; INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_INT) VALUES ('{DepotsInpi.ParametreVersementLiasses}', {(versement.EndsWith(id.ToString(CultureInfo.InvariantCulture)) ? versement[..^id.ToString(CultureInfo.InvariantCulture).Length] : "0")});");
            var ecarts = new List<string>();
            var i = await DepotsInpi.LireInscriptionAsync(greffe, id, default);
            if (i is null) ecarts.Add("inscription introuvable");
            else
            {
                var (b, message) = await DepotsInpi.BordereauAsync(greffe, i, Greffe, reglages, default);
                if (b is null) ecarts.Add("bordereau refusé : " + message);
                else if (DepotsInpi.DocumentBordereau(b, reglages.SchemaBordereau) is var (octets, invalide) && (invalide is not null || !octets.AsSpan().SequenceEqual(bordereau)))
                    ecarts.Add("bordereau : " + (invalide ?? EcartRegent(Encoding.UTF8.GetString(bordereau).TrimStart('\uFEFF'), Encoding.UTF8.GetString(octets).TrimStart('\uFEFF'))));
                var (d, refus) = DepotsInpi.Demande(i, codes, reglages, flux, V("fichierBordereauXml"), V("fichierDocument"), Greffe, DateTime.Parse(V("dateHeureDemande"), CultureInfo.InvariantCulture));
                if (d is null) ecarts.Add("demande refusée : " + refus);
                else
                {
                    d.demandeArchivageCentralisation[0].infoArchivageCentralisation.infoArchivage.signatureParDelegation.cleDemande = V("cleDemande");
                    var (octets, invalide) = DepotsInpi.DocumentDemandeFlux(d, reglages.SchemaDemande);
                    if (invalide is not null || !octets.AsSpan().SequenceEqual((byte[])l["x"]!)) ecarts.Add("demande : " + (invalide ?? EcartRegent(demande.TrimStart('\uFEFF'), Encoding.UTF8.GetString(octets).TrimStart('\uFEFF'))));
                }
                var references = new ParametresV2().Fixer("Itdi", new ParametresV2((string)l["r"]!).Lire("Itdi"));
                i.Referencer(references);
                if (references.ToString() != (string)l["r"]!) ecarts.Add($"références : « {l["r"]} » → « {references} »");
            }
            var nature = natures[id];
            bilan.Add((nature, ecarts.Count == 0));
            if (ecarts.Count > 0) Console.WriteLine($"  écart {nature} inscription {id} : {string.Join(" ; ", ecarts)}");
        }
        // Des envois plus anciens, il reste les références : numéros du dossier, de l'inscription, de sa liasse et de celle faite avec elle.
        var anciens = groupes.SelectMany(g => g.Where(e => (int)e["garde"]! == 0).OrderBy(e => Convert.ToHexString(System.Security.Cryptography.MD5.HashData(Encoding.ASCII.GetBytes(Graine + e["flux"])))).Take(parNature)).ToList();
        var gardees = (await Lignes(EdiDev, $"SELECT FLUSOR_ID_FLUSOR f, FLUSOR_REFERENCE r FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FLUSOR IN ({string.Join(",", anciens.Select(e => e["flux"]).Append(0))})")).ToDictionary(l => (int)l["f"]!, l => (string)l["r"]!);
        await DossiersInscriptionsAsync(cn, anciens.Select(e => Convert.ToInt32(e["inscription"])));
        var refs = 0;
        foreach (var e in anciens)
        {
            var attendue = gardees[(int)e["flux"]!];
            var references = new ParametresV2().Fixer("Itdi", new ParametresV2(attendue).Lire("Itdi"));
            (await DepotsInpi.LireInscriptionAsync(greffe, Convert.ToInt32(e["inscription"]), default))?.Referencer(references);
            if (references.ToString() == attendue) refs++;
            else Console.WriteLine($"  écart de référence, {natures[Convert.ToInt32(e["inscription"])]} inscription {e["inscription"]} : « {attendue} » → « {references} »");
        }
        exiger(refs >= 0.9 * anciens.Count, $"inscriptions transmises à l'INPI, envois dont RIG v2 n'a gardé que les références : {refs}/{anciens.Count} identiques");
        foreach (var g in bilan.GroupBy(b => b.Nature)) Console.WriteLine($"  nature {g.Key,-3} : {g.Count(b => b.Egal)} identiques sur {g.Count()}");
        exiger(bilan.Count > 0 && bilan.Count(b => b.Egal) >= 0.9 * bilan.Count, $"inscriptions transmises à l'INPI, vrais envois de RIG v2 : {bilan.Count(b => b.Egal)}/{bilan.Count} identiques à l'octet (bordereau, demande d'archivage, références)");
    }

    private static async Task TransmissionInscriptionsAsync(BaseJetable commune, BaseJetable greffe, Action<bool, string> exiger)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "inscriptions à l'INPI, de bout en bout : " + quoi);
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        // Une radiation isolée, une formalité avec sa déclaration de bénéficiaires, une mention d'office, une déclaration isolée : des formalités déjà transmises, remises « à envoyer ».
        const string Prete = """
            FROM dbo.INSCRIPTION_RCS i JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_INSRC = i.INSRC_ID_INSRC JOIN dbo.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.ACTRC_ID_PSSCF JOIN dbo.DOSSIER_RCS d ON d.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS
            JOIN dbo.INSCRIT_PM m ON m.INSPM_ID_DSRCS = d.DSSRC_ID_DSRCS JOIN dbo.DEMANDE q ON q.DMND_ID_ACTRC = a.ACTRC_ID_ACTRC AND q.DMND_CODE_PROSS = a.ACTRC_CODE_PROSS
            WHERE i.INSRC_INPI_ETAT IN ('2', '5', '7', '9') AND i.INSRC_ENVOI_INPI = 0 AND i.INSRC_DATE_FORMALITE >= '20210101' AND p.PSSGC_VIDI_GUID_LIASSE IS NOT NULL AND LEN(d.DSSRC_SIREN) = 9 AND d.DSSRC_SIREN <> '000000000' AND d.DSSRC_SIREN_PROVISOIRE = 0
              AND d.DSSRC_TYPE_RCS NOT IN ('AC', 'I1', 'I2') AND
            """;
        async Task<int?> Une(string critere) => (await Lignes(sourceRegent, $"SELECT TOP (1) i.INSRC_ID_INSRC id {Prete} {critere} ORDER BY i.INSRC_ID_INSRC DESC")).FirstOrDefault()?["id"] as int?;
        var radiation = await Une("i.INSRC_TYPE_INS_RCS = 'R' AND ISNULL(p.PSSGC_TYPE_LIASSE_CFE, '') NOT IN ('O', 'N') AND q.DMND_ID_ACTION_2 IS NULL");
        var office = await Une("i.INSRC_TYPE_INS_RCS IN ('M', 'R') AND p.PSSGC_TYPE_LIASSE_CFE = 'O' AND q.DMND_ID_ACTION_2 IS NULL");
        var isolee = await Une("i.INSRC_TYPE_INS_RCS = 'B' AND p.PSSGC_NUM_LIAISON LIKE 'J%'");
        var avec = await Une("i.INSRC_TYPE_INS_RCS IN ('I', 'M') AND ISNULL(p.PSSGC_NUM_LIAISON, 'J') NOT LIKE 'J%' AND EXISTS (SELECT 1 FROM dbo.ACTION_RCS b JOIN dbo.PASSAGE_CFE w ON w.PSSGC_ID_PSSCF = b.ACTRC_ID_PSSCF JOIN dbo.INSCRIPTION_RCS y ON y.INSRC_ID_INSRC = b.ACTRC_ID_INSRC WHERE b.ACTRC_ID_ACTRC = q.DMND_ID_ACTION_2 AND w.PSSGC_VIDI_GUID_LIASSE IS NOT NULL AND w.PSSGC_NUM_LIAISON LIKE 'J%' AND y.INSRC_TYPE_INS_RCS = 'B' AND y.INSRC_DATE_FORMALITE >= '20200214')");
        var choisies = new[] { radiation, office, isolee, avec }.OfType<int>().Distinct().ToList();
        Exiger(choisies.Count == 4, $"quatre cas trouvés dans la copie (radiation, office, déclaration isolée, formalité avec sa déclaration) : {choisies.Count}");
        if (choisies.Count < 4) return;
        await DossiersInscriptionsAsync(cn, choisies);
        var declaration = (int)(await Lignes(cn, $"SELECT b.IdInscriptionRegistre n FROM rcs.Action a JOIN v2.DEMANDE q ON q.DMND_ID_ACTRC = a.Id AND q.DMND_CODE_PROSS = a.CodeProcessus JOIN rcs.Action b ON b.Id = q.DMND_ID_ACTION_2 WHERE a.IdInscriptionRegistre = {avec}"))[0]["n"]!;
        var toutes = choisies.Append(declaration).ToList();
        var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "" };
        await Jouer(edi, $"INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES ('{Greffe}', '{Greffe}', '{serveur.DataSource}', '{Greffe}', '{greffe.Nom}', SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME())");
        await Jouer(cn, $"""
            UPDATE rcs.InscriptionRegistre SET EtatInpi = '1' WHERE Id IN ({string.Join(",", toutes)});
            DELETE FROM commun.RIG_PARAMETRE;
            INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_INT) VALUES ('{DepotsInpi.ParametreVersementLiasses}', 38);
            CREATE TABLE v2.INPI_TRANS_DEPOT_IMR (ITDI_ID_ITDI int IDENTITY NOT NULL, ITDI_ID_ACDPS int NULL, ITDI_ID_INSRC int NULL, ITDI_IS_LAST bit NOT NULL, ITDI_DATE_ENVOI datetime NULL, ITDI_DATE_AR datetime NULL, ITDI_DATE_CT datetime NULL, ITDI_MOTIF_REJET varchar(max) NULL,
                ITDI_INPI_DATE_ENVOI datetime NULL, ITDI_INPI_DATE_RECU datetime NULL, ITDI_INPI_DATE_INTGR datetime NULL, ITDI_INPI_DATE_REJET datetime NULL);
            CREATE TABLE v2.GED_RIG (GDRG_GUID_VIDIGED uniqueidentifier NULL, GDRG_BASE_VIDIGED varchar(20) NULL, GDRG_NOM_FICHIER varchar(200) NULL, GDRG_FICHIER varbinary(max) NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_DATE_FICHIER_PDF datetime NULL, GDRG_DATE_ARCHIVAGE datetime NULL);
            """);
        byte[] Pdf(int pages)
        {
            using var d = new PdfDocument();
            for (var p = 0; p < pages; p++) d.AddPage();
            using var ms = new MemoryStream();
            d.Save(ms, false);
            return ms.ToArray();
        }
        // Trois pages chacune ; la radiation n'a pas son PDF (refus), les autres l'ont (jumeaux).
        foreach (var g in await Lignes(cn, $"SELECT a.IdInscriptionRegistre i, p.PSSGC_VIDI_GUID_LIASSE g FROM rcs.Action a JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe WHERE a.IdInscriptionRegistre IN ({string.Join(",", toutes)}) AND a.IdInscriptionRegistre <> {radiation}"))
            await Jouer(cn, $"INSERT INTO v2.GED_RIG VALUES ('{g["g"]}', 'FORMALITE', 'liasse.pdf', NULL, 0x{Convert.ToHexString(Pdf(3))}, GETDATE(), GETDATE());");

        var sortie = Directory.CreateTempSubdirectory("EchangesInscr_").FullName;
        try
        {
            var bases = new BaseRig(edi);
            var horloge = new BancBanqueDeFrance.Horloge { Utc = new DateTime(2026, 1, 12, 21, 0, 0, DateTimeKind.Utc) };
            EnvoiInscriptionsInpi Service(params (string Cle, string? Valeur)[] cles)
            {
                var c = new ConfigurationBuilder().AddInMemoryCollection(new (string Cle, string? Valeur)[] { (CatalogueGreffes.CleAuthentification, serveur.ConnectionString), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie),
                    ("Echanges:Inpi:CodeNumTransmission", "INPI_SUPDOUBLE"), ("Echanges:Inpi:TypeFichier", "DACDC"), ("Echanges:Inpi:Plateforme", "INPI"), ("Echanges:Inpi:IdfCft", "INPIDOC"), ("Echanges:Inpi:Version", "V2013.06"), ("Echanges:Inpi:CodeDestinataire", "00990001"),
                    ($"Echanges:Inpi:{Greffe}:CodeClient", "0007"), ($"Echanges:Inpi:{Greffe}:CodeAbonne", "0031"), ($"Echanges:Inpi:{Greffe}:CodeGreffeExtelia", "3802"), ($"Echanges:Inpi:{Greffe}:Identifiant", "GREFFE-BANC"), ($"Echanges:Inpi:{Greffe}:CleCryptage", "cle-du-banc-pas-un-secret") }
                    .Concat(cles).ToDictionary(x => x.Cle, x => x.Valeur)).Build();
                return new(new CatalogueGreffes(bases, c), bases, new JournalErreurs(bases, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, horloge);
            }
            async Task<int> Dues(EnvoiInscriptionsInpi s) => (await s.ChargesDuesAsync((await new CatalogueGreffes(bases, new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString)]).Build()).ListerAsync()).Single(), horloge.Utc, default)).Count;
            Task Traiter(EnvoiInscriptionsInpi s) => s.TraiterAsync(new ElementFile(1, EnvoiInscriptionsInpi.NomTraitement, Greffe, EnvoiInscriptionsInpi.Charge, 0), default);

            Exiger(await Dues(Service()) == 0, "éteint par défaut, rien n'est dû");
            await Traiter(Service());
            Exiger(Directory.GetFiles(sortie).Length == 0, "éteint, il n'écrit rien même si on le lui demande");
            var service = Service((EnvoiInscriptionsInpi.CleGreffes, Greffe));

            await using var cnGreffe = new SqlConnection(cn);
            await cnGreffe.OpenAsync();
            async Task<bool> Dues_(int id) => (await DepotsInpi.InscriptionsAExtraireAsync(cnGreffe, default)).Contains(id);
            Exiger((await DepotsInpi.InscriptionsAExtraireAsync(cnGreffe, default)).SequenceEqual(toutes.Order()), $"les cinq inscriptions « à envoyer » sont retenues, dans l'ordre");
            foreach (var (quoi, faire, defaire, cible) in new[]
            {
                ("au SIREN provisoire", $"UPDATE d SET EstSirenProvisoire = 1 FROM rcs.Dossier d JOIN rcs.Action a ON a.IdDossier = d.Id WHERE a.IdInscriptionRegistre = {office}", $"UPDATE d SET EstSirenProvisoire = 0 FROM rcs.Dossier d JOIN rcs.Action a ON a.IdDossier = d.Id WHERE a.IdInscriptionRegistre = {office}", (int)office!),
                ("dont la déclaration de bénéficiaires n'est pas prête", $"UPDATE rcs.InscriptionRegistre SET EtatInpi = '0' WHERE Id = {declaration}", $"UPDATE rcs.InscriptionRegistre SET EtatInpi = '1' WHERE Id = {declaration}", (int)avec!),
                ("exclue de l'envoi", $"UPDATE rcs.InscriptionRegistre SET EstEnvoyeeInpi = 1 WHERE Id = {isolee}", $"UPDATE rcs.InscriptionRegistre SET EstEnvoyeeInpi = 0 WHERE Id = {isolee}", (int)isolee!),
            })
            {
                await Jouer(cn, faire);
                var sans = !await Dues_(cible);
                await Jouer(cn, defaire);
                Exiger(sans && await Dues_(cible), $"une inscription {quoi} ne part pas, la même corrigée part");
            }
            Exiger(await Dues(service) == 1, "le soir, elles sont dues");
            await Traiter(service);
            var journal = await Lignes(edi, "SELECT Message m FROM soc.ErreurTechnique");
            var zips = Directory.GetFiles(sortie, "*.zip");
            Exiger(journal.Count == 1 && ((string)journal[0]["m"]!).Contains($"Inscription {radiation} : le PDF de la liasse est absent"), "la radiation sans PDF est refusée et nommée au journal");
            foreach (var m in journal.Skip(1)) Console.WriteLine("  journal : " + m["m"]);
            Exiger(zips.Length == 1 && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(zips[0]), @"^C0007A0031L\d{6}D20260112H220000TDACDCPINPI\.zip$"), "un seul zip, au nom de RIG v2");
            if (zips.Length != 1) return;
            using (var zip = ZipFile.OpenRead(zips[0]))
            {
                var pages = zip.Entries.Where(e => e.Name.EndsWith(".PDF")).Select(e => { using var ms = new MemoryStream(); e.Open().CopyTo(ms); using var d = PdfReader.Open(new MemoryStream(ms.ToArray()), PdfDocumentOpenMode.Import); return d.PageCount; }).Order().ToList();
                Exiger(zip.Entries.Count == 9 && pages.SequenceEqual([2, 2, 3, 3]), $"quatre bordereaux, quatre PDF et le fichier technique ; la page de garde des deux déclarations de bénéficiaires est ôtée ({string.Join(", ", pages)} pages)");
                var technique = XDocument.Load(zip.Entries.Single(e => e.Name.Contains("TXMLTC")).Open());
                Exiger(technique.Descendants().Count(x => x.Name.LocalName == "demandeArchivageCentralisation") == 4 && technique.Descendants().Count(x => x.Name.LocalName == "identifiantMentionRadiationOffice") == 1
                    && technique.Descendants().Any(x => x.Name.LocalName == "numeroDeLiasseMBE") && technique.Descendants().Any(x => x.Name.LocalName == "numeroDeLiasseRcs"), "la mention d'office a son identifiant propre, la formalité et sa déclaration se citent l'une l'autre");
            }
            Exiger((await Lignes(cn, $"SELECT EtatInpi e FROM rcs.InscriptionRegistre WHERE Id IN ({string.Join(",", toutes)}) ORDER BY CASE WHEN Id = {radiation} THEN 0 ELSE 1 END")).Select(l => (string)l["e"]!).SequenceEqual(["1", "2", "2", "2", "2"])
                && (await Lignes(cn, "SELECT ITDI_ID_INSRC i FROM v2.INPI_TRANS_DEPOT_IMR WHERE ITDI_IS_LAST = 1 AND ITDI_ID_ACDPS IS NULL")).Count == 4, "les quatre parties sont « envoyées » et ont leur ligne de transmission ; la refusée reste à envoyer");
            await Jouer(cn, $"UPDATE rcs.InscriptionRegistre SET EtatInpi = '9' WHERE Id = {radiation}");
            Exiger(await Dues(service) == 0, "plus rien n'est dû");
            await Traiter(service);
            Exiger(Directory.GetFiles(sortie, "*.zip").Length == 1, "rejoué, rien ne part deux fois");

            // Le retour de l'INPI : le compte rendu de la plateforme, puis l'état d'un document, retrouvent l'inscription.
            await using var cnEdi = new SqlConnection(edi);
            await cnEdi.OpenAsync();
            var ar = Encoding.UTF8.GetBytes($"<FW_ARFIC><nomFichierRecu>{Path.GetFileName(zips[0])}</nomFichierRecu><dateHeureFichierRecu>2026-01-13T01:00:00</dateHeureFichierRecu></FW_ARFIC>");
            var recu = await InpiRetours.RecevoirAsync(cnEdi, InpiRetours.CodeAr, "ar.xml", ar, null, _ => true, default);
            var erreurs = await InpiRetours.IntegrerAsync(cnEdi, cnGreffe, Greffe, default);
            Exiger(recu.Erreur is null && erreurs.Count == 0 && (await Lignes(cn, "SELECT 1 x FROM rcs.InscriptionRegistre WHERE EtatInpi = '5'")).Count == 4 && (await Lignes(cn, "SELECT 1 x FROM v2.INPI_TRANS_DEPOT_IMR WHERE ITDI_DATE_AR IS NOT NULL")).Count == 4,
                "l'accusé de la plateforme passe les quatre inscriptions « reçues » et date leur transmission");
            var envoi = (await Lignes(edi, $"SELECT Id FROM edi.FluxSortant WHERE CodeEdi = '{DepotsInpi.CodeEdiInscriptions}' AND RigId = {isolee}"))[0]["Id"];
            var etat = Encoding.UTF8.GetBytes($"<DBOR_ETAT_DOCUMENT><document><referenceVersementOrigine><identifiantVersement>038{isolee}</identifiantVersement><emetteurVersement>{Greffe}</emetteurVersement></referenceVersementOrigine><referenceCentralisationOrigine><identifiantOrigine>{envoi}</identifiantOrigine></referenceCentralisationOrigine><etatDocument><codeEtatTraitement>ANO_INPI</codeEtatTraitement><dateEtat>2026-01-14</dateEtat><libelleComplementaireEtatTraitement>illisible</libelleComplementaireEtatTraitement></etatDocument></document></DBOR_ETAT_DOCUMENT>");
            await InpiRetours.RecevoirAsync(cnEdi, InpiRetours.CodeEtat, "etat.xml", etat, null, _ => true, default);
            erreurs = await InpiRetours.IntegrerAsync(cnEdi, cnGreffe, Greffe, default);
            foreach (var x in erreurs) Console.WriteLine("  retour : " + x);
            Exiger(erreurs.Count == 0 && (await Lignes(cn, $"SELECT 1 x FROM rcs.InscriptionRegistre i JOIN v2.INPI_TRANS_DEPOT_IMR t ON t.ITDI_ID_INSRC = i.Id WHERE i.Id = {isolee} AND i.EtatInpi = '8' AND t.ITDI_MOTIF_REJET = 'illisible'")).Count == 1, "le rejet de l'INPI revient à l'inscription, avec son motif");
        }
        finally { Directory.Delete(sortie, true); }
    }
}

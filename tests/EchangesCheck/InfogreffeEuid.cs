using System.Collections.Concurrent;
using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;

// L'EUID demande a Infogreffe et les courriels d'alerte des pieces non numerisees (InfogreffeEuid.cs, InfogreffeAlertes.cs), lot 30 du plan-9ec7f16d.
//   EUID : toutes les societes de RIG_DEV dont RIG v2 a repris l'EUID d'un autre greffe, et vingt de celles qu'il a calcules, tirees au sort. Leur EUID est efface ; un faux service local repond ce
//   qu'Infogreffe publie (l'EUID garde par RIG v2) ou « siren non trouve » ; la V3 doit retrouver le meme. Les requetes attendues sont celles du client de RIG v2, relevees sur un faux service.
internal static partial class BancInfogreffe
{
    /// <summary>Infogreffe, sur ce poste : la fiche d'identite et l'extrait XML.</summary>
    private sealed class FauxInfogreffe : IDisposable
    {
        private readonly HttpListener ecoute = new();
        public readonly ConcurrentQueue<string> Requetes = new();
        /// <summary>SIREN : son EUID publie (vide : extrait sans EUID). Absent : inconnu.</summary>
        public readonly Dictionary<string, string> Publies = [];
        public bool EnPanne;
        public string Adresse { get; }

        public FauxInfogreffe()
        {
            for (var port = 22100; ; port++)
            {
                try { ecoute.Prefixes.Clear(); ecoute.Prefixes.Add($"http://127.0.0.1:{port}/"); ecoute.Start(); Adresse = $"http://127.0.0.1:{port}/"; break; }
                catch (HttpListenerException) when (port < 22200) { }
            }
            _ = Task.Run(async () => { while (ecoute.IsListening) { try { Repondre(await ecoute.GetContextAsync()); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { } } });
        }

        private void Repondre(HttpListenerContext c)
        {
            using var lire = new StreamReader(c.Request.InputStream, Encoding.UTF8);
            var corps = lire.ReadToEnd();
            Requetes.Enqueue($"{c.Request.HttpMethod} {c.Request.ContentType} SOAPAction={c.Request.Headers["SOAPAction"]}\n{corps}");
            if (EnPanne) { c.Response.StatusCode = 500; c.Response.Close(); return; }
            var siren = Regex.Match(corps, "<siren>([0-9]+)</siren>").Groups[1].Value;
            var publie = Publies.TryGetValue(siren, out var euid);
            var reponse = corps.Contains("<in4", StringComparison.Ordinal)
                ? "<getExtraitXMLReturn xmlns=\"greffe.webserv.experian.com\"><extraitXML>" + SecurityElement.Escape($"<?xml version=\"1.0\"?><infogreffe:Dossier xmlns:infogreffe=\"x\"><infogreffe:PersonneMorale>{(euid!.Length == 0 ? "" : $"<infogreffe:EUIDSiegeFR>{euid}</infogreffe:EUIDSiegeFR>")}</infogreffe:PersonneMorale></infogreffe:Dossier>") + "</extraitXML></getExtraitXMLReturn>"
                : "<getFicheIdentiteEnrichieResponse xmlns=\"ficheid.webserv.experian.com\"><getFicheIdentiteEnrichieReturn>" + (publie ? "<ficheIdentiteEnrichie><codeGreffe>6901</codeGreffe></ficheIdentiteEnrichie>" : "<codesRetour><item><erreurId>3</erreurId><libelle>siren non trouvé</libelle></item></codesRetour>")
                    + "</getFicheIdentiteEnrichieReturn></getFicheIdentiteEnrichieResponse>";
            var octets = Encoding.UTF8.GetBytes($"<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Body>{reponse}</soapenv:Body></soapenv:Envelope>");
            c.Response.ContentType = "text/xml;charset=utf-8";
            c.Response.OutputStream.Write(octets);
            c.Response.Close();
        }

        public void Dispose() => ((IDisposable)ecoute).Dispose();
    }

    private static async Task EuidAsync(SqlConnection rig)
    {
        const string depuis = "FROM dbo.DOSSIER_RCS WHERE DSSRC_EUID <> '' AND DSSRC_SIREN <> ''";
        var repris = await Lignes(rig, $"SELECT DSSRC_ID_DSRCS, DSSRC_SIREN, DSSRC_EUID {depuis} AND DSSRC_EUID <> 'FR3801.' + DSSRC_SIREN");
        var calcules = await Lignes(rig, $"SELECT TOP (20) DSSRC_ID_DSRCS, DSSRC_SIREN, DSSRC_EUID {depuis} AND DSSRC_EUID = 'FR3801.' + DSSRC_SIREN ORDER BY HASHBYTES('SHA2_256', CONCAT('lot30', DSSRC_ID_DSRCS))");
        await using var jetable = await BaseJetable.CreerAsync("InfogreffeEuid");
        await using var bg = new SqlConnection(jetable.Connexion);
        await bg.OpenAsync();
        await RemplirKbisAsync(rig, bg, string.Join(',', repris.Concat(calcules).Select(l => (int)l[0]!)));
        await Sql(bg, "UPDATE rcs.Dossier SET Euid = NULL");
        var listes = await ListesKbis.LireAsync(bg, default);
        var reglages = new ReglagesKbis();

        using var service = new FauxInfogreffe();
        foreach (var l in repris) service.Publies[((string)l[1]!).Trim()] = ((string)l[2]!).Trim();
        IConfiguration Regle(string? fiche) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { [RechercheEuidInfogreffe.CleUrl] = fiche, ["Infogreffe:Url"] = service.Adresse + "extrait", ["Infogreffe:CodeAbonne"] = "AB", ["Infogreffe:MotDePasse"] = "PW" }).Build();
        Exiger(RechercheEuidInfogreffe.Depuis(Regle(null)) is null, "EUID : éteint par défaut, rien n'est demandé à Infogreffe");
        using var recherche = RechercheEuidInfogreffe.Depuis(Regle(service.Adresse + "fiche"))!;

        async Task<(string? Garde, bool Transmis)> PoserAsync(int id)
        {
            var tables = await EuidDuSiege.PoserAsync(bg, (await DossierKbis.LireAsync(bg, id, default))!, listes, "3801", reglages, recherche, default);
            var garde = (await Lignes(bg, $"SELECT Euid FROM rcs.Dossier WHERE Id = {id}"))[0][0] as string;
            return (garde, ComposeurKbisXml.Composer(tables, listes, "3801", reglages).ToString().Contains("<EUIDSiegeFR>", StringComparison.Ordinal));
        }
        var (justes, sansSiege, ecarts) = (0, 0, new List<string>());
        foreach (var l in repris.Concat(calcules))
        {
            var (garde, transmis) = await PoserAsync((int)l[0]!);
            if (garde == ((string)l[2]!).Trim() && transmis) justes++;
            // RIG v2 ne demande rien pour un siege a l'etranger, une personne physique ou un SIREN provisoire (ObtenirEuidSiegeFR).
            else if (garde is null) { sansSiege++; ecarts.Add($"{l[0]} : aucun EUID"); }
            else ecarts.Add($"{l[0]} : {garde![..6]} au lieu de {((string)l[2]!)[..6]}");
        }
        foreach (var e in ecarts.Take(10)) Console.WriteLine("INFO  : EUID, écart " + e);
        Exiger(repris.Count >= 40 && calcules.Count == 20 && ecarts.Count == 0, $"EUID : {justes}/{repris.Count + calcules.Count} comme RIG v2 ({repris.Count} repris d'un autre greffe, {calcules.Count} calculés), {sansSiege} sans");

        var requetes = service.Requetes.ToArray();
        var siren = ((string)repris[0][1]!).Trim();
        const string tete = "POST text/xml; charset=utf-8 SOAPAction=\"\"\n<?xml version=\"1.0\" encoding=\"utf-8\"?><soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><soap:Body>";
        Exiger(requetes[0] == tete + $"<getFicheIdentiteEnrichie xmlns=\"ficheid.webserv.experian.com\"><in0><identifiantTechnique xsi:nil=\"true\" /><nic xsi:nil=\"true\" /><siren>{siren}</siren></in0></getFicheIdentiteEnrichie></soap:Body></soap:Envelope>"
            && requetes[1] == tete + $"<in4 xmlns=\"greffe.webserv.experian.com\"><codeGreffe>6901</codeGreffe><code_abonne>AB</code_abonne><mot_passe>PW</mot_passe><motif>2</motif><siren>{siren}</siren></in4></soap:Body></soap:Envelope>",
            "EUID : les deux requêtes sont celles du client de RIG v2, au caractère près");

        // Ce qui n'est pas une reponse : rien n'est garde ni transmis ; un extrait sans EUID : le calcul part, sans etre garde ; un EUID garde n'est plus redemande.
        var id0 = (int)repris[0][0]!;
        await Sql(bg, $"UPDATE rcs.Dossier SET Euid = NULL WHERE Id = {id0}");
        service.EnPanne = true;
        var panne = await PoserAsync(id0);
        (service.EnPanne, service.Publies[siren]) = (false, "");
        var sansEuid = await PoserAsync(id0);
        var avant = service.Requetes.Count;
        var dejaGarde = await PoserAsync((int)calcules[0][0]!);
        Exiger(panne is (null, false) && sansEuid is (null, true) && dejaGarde.Garde is not null && service.Requetes.Count == avant,
            "EUID : Infogreffe en panne, rien n'est posé ni transmis ; extrait sans EUID, le calcul part sans être gardé ; un EUID gardé n'est plus demandé");
    }

    // ================================================================================================= les alertes

    private static async Task AlertesAsync(SqlConnection rig, SqlConnection cn, string connexionCommune, string racine)
    {
        await using var jetable = await BaseJetable.CreerAsync("InfogreffeAlertes");
        await using var bg = new SqlConnection(jetable.Connexion);
        await bg.OpenAsync();
        const string actes = "ACTDP_CMDWEB_DATE_ALERTE >= '20250101'", deposes = $"SELECT ACTDP_ID_DPTRC FROM dbo.ACTE_DEPOSE WHERE {actes}", dossiers = $"SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IN ({deposes})";
        foreach (var s in new[] { "ref", "rcs", "v2" }) await Sql(bg, $"CREATE SCHEMA {s}");
        foreach (var (table, filtre) in new[] { ("ACTE_DEPOSE", actes), ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN ({deposes})"), ("ACTION_RCS", $"ACTRC_ID_DPTRC IN ({deposes})"), ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})"), ("CIVILITE", "1 = 1"), ("TYPE_VOIE", "1 = 1") })
            await RecopierAsync(rig, $"{ModeleNeuf.DeV2(table)!.SourceV2} WHERE {filtre}", bg, ModeleNeuf.DeV2(table)!.Cible);
        await RecopierAsync(rig, $"SELECT ENTRP_ID_RPRTR AS Id, ENTRP_ID_ADRBS AS IdAdresse, ENTRP_CIVILITE AS Civilite, ENTRP_PATRONYME AS Patronyme, ENTRP_PRENOM AS Prenom, CASE WHEN ENTRP_PATRONYME IS NULL THEN ENTRP_DESIGNATION END AS Denomination FROM dbo.ENTREPRISE WHERE ENTRP_ID_RPRTR IN (SELECT DSSRC_ID_RPRTR FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN ({dossiers}))", bg, "rcs.Identite");
        await RecopierAsync(rig, $"{ColonnesAdresseV2} WHERE ADRBS_ID_ADRBS IN (SELECT ENTRP_ID_ADRBS FROM dbo.ENTREPRISE JOIN dbo.DOSSIER_RCS ON DSSRC_ID_RPRTR = ENTRP_ID_RPRTR WHERE DSSRC_ID_DSRCS IN ({dossiers}))", bg, "rcs.Adresse");
        await Sql(bg, "CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int, LGEDT_ID_DMND int, LGEDT_TEXTE_PARAMETRE nvarchar(max)); CREATE TABLE v2.DEMANDE (DMND_ID_DMND int, DMND_ID_DSRCS int, DMND_NUM_DEMANDE varchar(20), DMND_CODE_PROSS varchar(20));");
        var reelles = Convert.ToInt32((await Lignes(bg, "SELECT COUNT(*) FROM rcs.ActeDepose WHERE AlerteCommandeWebLe IS NOT NULL"))[0][0]);
        // Le flux des commandes de RIG v2 est dans sa base EDI : ici, une vraie commande de meme forme, a une adresse fabriquee.
        await Sql(cn, "SET IDENTITY_INSERT edi.FluxEntrant ON; INSERT INTO edi.FluxEntrant (Id, CodeEdi, CodeGreffe, Etat, Type, CreeLe, Flux) VALUES (990001, 'CMD_WEB', '3801', 1, 'XML', '20260301', @f); SET IDENTITY_INSERT edi.FluxEntrant OFF;",
            ("@f", Encoding.UTF8.GetBytes("<documentParIdentifiantCommande><coordonneesLivraison><adresseLigne1>CABINET DU BANC</adresseLigne1><adresseLigne4>1 rue d'Essai</adresseLigne4><codePostal>38000</codePostal><bureauDistributeur>GRENOBLE</bureauDistributeur></coordonneesLivraison></documentParIdentifiantCommande>")));
        // Toutes en attente, jamais alertees ; toutes sans image, comme au jour de leur alerte.
        await Sql(bg, "UPDATE rcs.ActeDepose SET IdFluxCommandeWeb = 990001, AlerteCommandeWebLe = NULL, GuidDocument = NULL");

        var le = new DateTime(2026, 3, 1, 9, 0, 0);
        await using var smtp = new SocleCourrielsCheck.ServeurSmtpJetable();
        var regles = new Dictionary<string, string?> { [AlertesCommandesWeb.CleExpediteur] = "edi@exemple.fr", [AlertesCommandesWeb.CleAmitel] = "assistance@exemple.fr", ["Echanges:Infogreffe:3801:CourrielAlerte"] = "greffe@exemple.fr" };
        IConfiguration Config(bool allumee) => new ConfigurationBuilder().AddInMemoryCollection(allumee ? regles : []).Build();
        var envoyes = new List<AlertesCommandesWeb.Alerte>();
        async Task<int> PasserAsync(DateTime jour)
        {
            var alertes = await AlertesCommandesWeb.ComposerAsync(bg, cn, "3801", "GRENOBLE", jour, default);
            foreach (var a in alertes) await AlertesCommandesWeb.NoterAsync(bg, a.Piece, a.Servie ? null : jour, default);
            envoyes.AddRange(alertes);
            return alertes.Count;
        }
        Exiger((await AlertesCommandesWeb.EnvoyerAsync(bg, cn, "3801", "GRENOBLE", Config(false), null, le, default)).Count == 0 && await AlertesCommandesWeb.DuesAsync(bg, le, default), "alertes : éteintes par défaut, rien ne part et rien n'est noté");
        var premieres = await PasserAsync(le);
        var modele = envoyes[0];
        Exiger(reelles >= 10 && premieres == reelles && Regex.IsMatch(modele.Sujet, "^Commande Web de '.*' .+ du dossier .+ pour le greffe 3801/GRENOBLE$") && modele.Texte.Contains("n'est pas numérisé.", StringComparison.Ordinal)
            && modele.Texte.Contains("CABINET DU BANC\r\n1 rue d'Essai\r\n38000 GRENOBLE", StringComparison.Ordinal), $"alertes : {premieres}/{reelles} pièces non numérisées commandées depuis 2025 (RIG_DEV) alertées, avec le client à servir");
        var (lendemain, semaine) = (await PasserAsync(le.AddDays(1)), await PasserAsync(le.AddDays(8)));
        Exiger(lendemain == 0 && semaine == reelles, $"alertes : aucune le lendemain, {semaine} relances après sept jours");
        // Une piece servie, une retiree par l'agent.
        var ids = (await Lignes(bg, "SELECT TOP (2) a.Id, (SELECT TOP (1) IdDossier FROM rcs.Action WHERE IdDepot = a.IdDepot) FROM rcs.ActeDepose AS a ORDER BY a.Id"));
        await Sql(bg, $"UPDATE rcs.ActeDepose SET IdFluxCommandeWeb = NULL WHERE Id IN ({ids[0][0]}, {ids[1][0]}); INSERT INTO v2.DEMANDE VALUES (1, {ids[0][1]}, 'D2606000001', 'CMD_WEB'); INSERT INTO v2.LIGNE_EDITION VALUES (1, 1, 'FLUX_ID=990001;Type=Acte;idActeDepose={ids[0][0]}');");
        var servies = await PasserAsync(le.AddDays(9));
        Exiger(servies == 1 && envoyes[^1].Texte.Contains("Le numéro de la demande RIG est 'D2606000001'", StringComparison.Ordinal) && Convert.ToInt32((await Lignes(bg, "SELECT COUNT(*) FROM rcs.ActeDepose WHERE IdFluxCommandeWeb IS NULL AND AlerteCommandeWebLe IS NOT NULL"))[0][0]) == 0,
            "alertes : la pièce servie est annoncée avec sa demande ; celle que l'agent a retirée s'éteint sans courriel");

        // Par le service des courriels, contre un serveur SMTP jetable.
        await using var courriels = await BaseJetable.CreerAsync("InfogreffeCourriels");
        await Migrateur.AppliquerAsync(courriels.Connexion, Path.Combine(racine, "Base", "migrations"));
        var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        authentification.Remove("Data Source");
        var catalogue = new CatalogueGreffes(new BaseRig(connexionCommune), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString }).Build());
        await Sql(cn, "DELETE FROM soc.Greffe WHERE CodeGreffe = '3801'; INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES ('3801', 'Banc', @s, 'x', @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@s", new SqlConnectionStringBuilder(courriels.Connexion).DataSource), ("@b", courriels.Nom));
        var service = new ServiceCourriels(new OptionsCourriels { Remise = OptionsCourriels.RemiseSmtp, SmtpHote = "127.0.0.1", SmtpPort = smtp.Port }, catalogue, new BaseRig(connexionCommune), NullLogger<ServiceCourriels>.Instance);
        await Sql(bg, "UPDATE rcs.ActeDepose SET AlerteCommandeWebLe = NULL");
        var rates = await AlertesCommandesWeb.EnvoyerAsync(bg, cn, "3801", "GRENOBLE", Config(true), service, le, default);
        Console.WriteLine($"INFO  : alertes, {smtp.Recus.Count} courriels reçus par le serveur d'essai" + (rates.Count > 0 ? " ; " + rates[0] : ""));
        Exiger(rates.Count == 0 && smtp.Recus.Count == reelles - 2 && !await AlertesCommandesWeb.DuesAsync(bg, le, default), $"alertes : {smtp.Recus.Count} courriels remis au serveur d'essai, au greffe avec Amitel, et notés : ils ne repartent pas");
    }
}

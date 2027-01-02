using RigV3.Bancs;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// L'envoi des Kbis XML et les extraits des non-inscrits (InfogreffeKbis.cs, KbisNonInscrit.cs), lot 26 du plan-9ec7f16d.
//
// LES TEMOINS : les zips que RIG v2 a envoyes a Infogreffe le 17/02/2026 (EDI_GREFFE_2025 en garde le contenu, piece par piece), tous greffes ; pour les non-inscrits, les 32 extraits de
// Grenoble, les seuls dont RIG_DEV (la base du meme greffe, copiee le 24/03/2026) a les lignes. Aucune donnee reelle n'est affichee.
internal static partial class BancInfogreffe
{
    // ================================================================================================= les zips et leurs pieces

    private static async Task ZipsKbisAsync(SqlConnection edi, string schemas)
    {
        var fichiers = await Lignes(edi, """
            SELECT s.FICSOR_ID_FICSOR, s.FICSOR_CODE_EDI, s.FICSOR_NOM_FICHIER, s.FICSOR_FICHIER FROM dbo.FICHIER_SORTANT AS s WHERE s.FICSOR_ID_FICSOR > 13405000 AND s.FICSOR_CODE_EDI IN ('KBISXML', 'KBIS_XML_NI') AND s.FICSOR_FICHIER IS NOT NULL
            """);
        var (ecarts, ecartsFlux, pieces, flux) = (new List<string>(), new List<string>(), 0, 0);
        foreach (var f in fichiers)
        {
            var (kbis, nom) = ((string)f[1]! == TransmissionsInfogreffe.CodeKbis, (string)f[2]!);
            using var reel = new ZipArchive(new MemoryStream((byte[])f[3]!), ZipArchiveMode.Read);
            var attendus = reel.Entries.ToDictionary(e => e.FullName, Contenu);
            var lignes = await Lignes(edi, $"SELECT FLUSOR_ID_FLUSOR, FLUSOR_CODE_GREFFE, FLUSOR_RIG_ID, FLUSOR_FLUX FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR = {f[0]} ORDER BY FLUSOR_ID_FLUSOR");
            var demande = Encoding.UTF8.GetString(attendus.Single(e => e.Key.Contains("TXMLTC")).Value);
            string Dit(string balise) => Regex.Match(demande, $"<{balise}>([^<]*)<").Groups[1].Value;
            var codes = new GreffeInfogreffe(nom[1..5], nom[6..10], Dit("codeGreffeEdiEmetteur")[1..]);
            var (zip, erreur) = TransmissionsInfogreffe.ZipDesKbis(nom, codes, DateTime.Parse(Dit("dateHeureGenerationXml"), C), [.. lignes.Select(l => new FluxAReunir((int)l[0]!, (string)l[1]!, (int?)l[2], (byte[])l[3]!))], schemas);
            using var refait = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            var rendus = refait.Entries.ToDictionary(e => e.FullName, Contenu);
            var difference = erreur ?? attendus.Keys.Except(rendus.Keys).Concat(rendus.Keys.Except(attendus.Keys)).FirstOrDefault() ?? attendus.FirstOrDefault(e => !e.Value.AsSpan().SequenceEqual(rendus[e.Key])).Key;
            if (difference is not null) ecarts.Add($"{nom} : {difference}");
            pieces += attendus.Count;
            // Le Kbis envoye, remis sous la forme de la base (indente, sans prefixe, numero 1) : la V3 doit en refaire le texte. Un analyseur XML perd les retours chariot : ils sont nommes.
            foreach (var l in kbis ? lignes : [])
            {
                flux++;
                var envoye = Encoding.UTF8.GetString((byte[])l[3]!);
                var elements = XElement.Parse(envoye.Replace("<infogreffe:", "<").Replace("</infogreffe:", "</").Replace("\r", "&#xD;"), LoadOptions.PreserveWhitespace);
                elements.RemoveAttributes();
                elements.Element("Identifiant")!.Element("NumeroEnvoi")!.Value = "1";
                var refaite = Encoding.UTF8.GetString(TransmissionsInfogreffe.FluxDuKbis(ComposeurKbisXml.TexteDeBase(elements), (int)l[2]!));
                // La racine nomme ses trois espaces de noms dans un ordre qui depend de l'ordinateur.
                static string Suite(string x) => x[x.IndexOf("<infogreffe:VersionSchema>", StringComparison.Ordinal)..];
                if (Suite(refaite) != Suite(envoye) || !refaite.StartsWith("<?xml version=\"1.0\"?><infogreffe:Dossier xmlns:", StringComparison.Ordinal)) ecartsFlux.Add($"{nom}, Kbis {l[2]}");
            }
        }
        foreach (var e in ecarts.Concat(ecartsFlux).Take(8)) Console.WriteLine("INFO  : écart " + e);
        Exiger(fichiers.Count >= 60 && ecarts.Count == 0, $"zips de Kbis : {fichiers.Count - ecarts.Count}/{fichiers.Count} refaits à l'identique, nom et octets de chaque pièce et de la demande qui les nomme ({pieces} pièces)");
        Exiger(flux >= 4000 && ecartsFlux.Count == 0, $"Kbis envoyés : {flux - ecartsFlux.Count}/{flux} textes refaits caractère pour caractère depuis leur forme en base");

        static byte[] Contenu(ZipArchiveEntry e)
        {
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    // ================================================================================================= les non-inscrits

    private static async Task NonInscritsAsync(SqlConnection edi, SqlConnection rig, string schemas)
    {
        var envoyes = await Lignes(edi, "SELECT FLUSOR_RIG_ID, FLUSOR_FLUX, FLUSOR_DATE_CREATION, FLUSOR_ID_FLUSOR FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR = 13405576 AND FLUSOR_FLUX IS NOT NULL ORDER BY FLUSOR_ID_FLUSOR");
        await using var jetable = await BaseJetable.CreerAsync("InfogreffeNonInscrits");
        await using var bg = new SqlConnection(jetable.Connexion);
        await bg.OpenAsync();
        await RemplirListesKbisAsync(rig, bg);
        await RemplirNonInscritsAsync(rig, bg, string.Join(',', envoyes.Select(e => (int)e[0]!)));
        var (listes, schema) = (await ListesKbis.LireAsync(bg, default), TransmissionsInfogreffe.SchemaKbis(new ReglagesKbis(), schemas));
        var modifies = (await Lignes(bg, "SELECT -IdDossier, MAX(ModifieeLe) FROM pcol.ProcedureCollective WHERE IdDossier < 0 GROUP BY IdDossier")).ToDictionary(l => (int)l[0]!, l => (DateTime)l[1]!);
        var (identiques, ecarts, refuses) = (0, new List<string>(), 0);
        foreach (var e in envoyes)
        {
            var (id, le) = ((int)e[0]!, (DateTime)e[2]!);
            var (extrait, _) = ComposeurKbisXml.ComposerNonInscrit((await DossierKbis.LireNonInscritAsync(bg, id, default))!, listes, Greffe, new ReglagesKbis(), le);
            extrait.Element("Identifiant")!.Element("NumeroEnvoi")!.Value = $"{e[3]}";
            var rendu = TransmissionsInfogreffe.FluxDuNonInscrit(extrait);
            if (DepotsInpi.Valider(rendu, schema) is not null) refuses++;
            if (rendu.AsSpan().SequenceEqual((byte[])e[1]!)) identiques++;
            else ecarts.Add($"{id} : {EcartKbis(Encoding.UTF8.GetString((byte[])e[1]!), Encoding.UTF8.GetString(rendu))}{(modifies.GetValueOrDefault(id) > le ? $" ; procédure modifiée depuis, le {modifies[id]:dd/MM/yyyy}" : "")}");
        }
        foreach (var e in ecarts) Console.WriteLine("INFO  : écart non-inscrit " + e);
        Exiger(envoyes.Count >= 30 && identiques >= envoyes.Count * 0.9 && refuses == 0, $"Kbis des non-inscrits : {identiques}/{envoyes.Count} extraits rendus octet pour octet comme RIG v2 les a envoyés le 17/02/2026, tous acceptés par le schéma d'Infogreffe");
    }

    private static async Task RemplirNonInscritsAsync(SqlConnection rig, SqlConnection bg, string ids)
    {
        // Son dossier : son numero de RIG v2 en negatif, celui que pcol.ProcedureCollective.IdDossier porte ici (LiensDuJeu.EnTableNeuveAsync).
        await RecopierAsync(rig, $"SELECT n.*, -n.Id AS IdDossier FROM ({ModeleNeuf.DeV2("NON_INSCRIT")!.SourceV2} WHERE NINSC_ID_NINSC IN ({ids})) AS n", bg, "rcs.NonInscrit");
        await RecopierAsync(rig, $"SELECT * FROM dbo.DEBITEUR_AUTRE WHERE DBTAT_ID_NINSC IN ({ids})", bg, "pcol.DebiteurEtendu");
        await RecopierAsync(rig, $"SELECT * FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_NINSC IN ({ids}) OR PRCLL_ID_PRCLL IN (SELECT DBTAT_ID_PRCLL FROM dbo.DEBITEUR_AUTRE WHERE DBTAT_ID_NINSC IN ({ids}))", bg, "pcol.ProcedureCollective");
        var procedures = string.Join(',', (await Entiers(bg, "SELECT Id FROM pcol.ProcedureCollective")).Prepend(-1));
        await RecopierAsync(rig, $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL IN ({procedures})", bg, "pcol.Evenement");
        await RecopierAsync(rig, "SELECT * FROM dbo.CODE_CLOTURE", bg, "pcol.MotifCloture");
        // L'activite d'un non-inscrit est celle de son dossier (rcs.Dossier.NumeroNonInscrit) : un numero de dossier hors de ceux de RIG v2.
        if (await Scalaire(bg, "SELECT OBJECT_ID('rcs.Dossier')") is null) await Sql(bg, "CREATE TABLE rcs.Dossier (Id int, Genre nvarchar(10)); CREATE TABLE rcs.Activite (IdDossier int, Niveau nvarchar(13), CodeNaf nvarchar(6), CodeApe nvarchar(4));");
        await Sql(bg, "ALTER TABLE rcs.Dossier ADD NumeroNonInscrit int NULL;");
        await RecopierAsync(rig, $"SELECT NINSC_ID_NINSC AS Numero, ACTVT_CODE_NAF AS Naf, ACTVT_CODE_APE AS Ape FROM dbo.NON_INSCRIT LEFT JOIN dbo.ACTIVITE ON ACTVT_ID_NINSC = NINSC_ID_NINSC WHERE NINSC_ID_NINSC IN ({ids})", bg, "dbo.ActivitesDesNonInscrits");
        await Sql(bg, """
            INSERT rcs.Dossier (Id, Genre, NumeroNonInscrit) SELECT DISTINCT 900000000 + Numero, N'NonInscrit', Numero FROM dbo.ActivitesDesNonInscrits;
            INSERT rcs.Activite (IdDossier, Niveau, CodeNaf, CodeApe) SELECT 900000000 + Numero, N'Inscrit', Naf, Ape FROM dbo.ActivitesDesNonInscrits WHERE Naf IS NOT NULL OR Ape IS NOT NULL;
            """);
        var adresses = $"{ColonnesAdresseV2} WHERE ADRBS_ID_ADRBS IN ({string.Join(',', (await Entiers(bg, "SELECT IdAdresse FROM pcol.ProcedureCollective")).Prepend(-1))})";
        if (await Scalaire(bg, "SELECT OBJECT_ID('rcs.Adresse')") is null) { await RecopierAsync(rig, adresses, bg, "rcs.Adresse"); return; }
        await RecopierAsync(rig, adresses, bg, "dbo.AdressesDesProcedures");
        await Sql(bg, "INSERT INTO rcs.Adresse SELECT * FROM dbo.AdressesDesProcedures AS p WHERE NOT EXISTS (SELECT 1 FROM rcs.Adresse AS a WHERE a.Id = p.Id)");
    }

    // ================================================================================================= de la demande validee au zip, puis la reponse

    /// <summary>Le service, dans une base de greffe faite de vrais dossiers et de vrais non-inscrits : composer, garder, extraire, construire, recevoir. Une doublure locale tient lieu d'Infogreffe.</summary>
    private static async Task CircuitKbisAsync(SqlConnection edi, SqlConnection rig, SqlConnection cn, string connexionCommune, string schemas, string sortie)
    {
        await using var jetable = await BaseJetable.CreerAsync("InfogreffeKbisEnvoi");
        await using var bg = new SqlConnection(jetable.Connexion);
        await bg.OpenAsync();
        var kbis = await KbisTiresAsync(rig, 12);
        var dossiers = kbis.Select(k => (int)k[1]!).ToList();
        await RemplirKbisAsync(rig, bg, string.Join(',', dossiers));
        var nonInscrits = await Entiers(rig, """
            SELECT TOP (3) PRCLL_ID_NINSC FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_NINSC IS NOT NULL AND PRCLL_CODE_SOLUTION = 'LJ' AND PRCLL_DATE_CLOTURE IS NULL AND PRCLL_NON_DIFFUSABLE = 0
            GROUP BY PRCLL_ID_NINSC HAVING COUNT(*) = 1 ORDER BY PRCLL_ID_NINSC DESC
            """);
        await RemplirNonInscritsAsync(rig, bg, string.Join(',', nonInscrits));
        // Rien d'autre a envoyer : les tables des pieces et des decisions, vides.
        foreach (var table in new[] { "VIDIGED_INDEX", "VIDIGED_PARAMETRAGE", "VIDIGED_DJ", "DEMAT_GEIDE_PARAMETRAGE", "DEMAT_GEIDE_DDE_EDITION", "DOCUMENT_DOSSIER" })
            await RecopierAsync(rig, $"SELECT * FROM dbo.{table} WHERE 1 = 0", bg, "v2." + table);
        await RecopierAsync(rig, "SELECT * FROM dbo.DEPOT_PC WHERE 1 = 0", bg, "pcol.DepotProcedure");
        await RecopierAsync(rig, "SELECT * FROM dbo.INSTANCE WHERE 1 = 0", bg, "pcol.Instance");
        await RecopierAsync(rig, "SELECT * FROM dbo.DECISION_JUDICIAIRE WHERE 1 = 0", bg, "pcol.Decision");
        // edi.KbisTransmis telle que la base V3 la porte (memes colonnes, cle comptee par la base), avec un dernier Kbis deja transmis pour chaque dossier.
        await Sql(bg, """
            IF SCHEMA_ID('edi') IS NULL EXEC ('CREATE SCHEMA edi');
            CREATE TABLE edi.KbisTransmis (Id int IDENTITY(9000, 1), IdDossier int, IdDemande int, Contenu nvarchar(max), Differences nvarchar(max), EstDernier bit NOT NULL DEFAULT 1, EstValide bit NOT NULL DEFAULT 1,
                EstHorsRegistre bit NOT NULL DEFAULT 0, GenereLe datetime2(3), TransmisLe datetime2(3), RetourLe datetime2(3), CategorieErreur nvarchar(2), Erreur nvarchar(max), GuidDocument uniqueidentifier);
            """);
        var listes = await ListesKbis.LireAsync(bg, default);
        foreach (var d in dossiers)
            await Sql(bg, "INSERT INTO edi.KbisTransmis (Contenu, IdDossier, EstDernier, GenereLe, TransmisLe, EstValide, EstHorsRegistre) VALUES (@x, @d, 1, '20261221 10:00', '20261221 20:03', 1, 0);", ("@d", d),
                ("@x", ComposeurKbisXml.TexteDeBase(ComposeurKbisXml.Composer((await DossierKbis.LireAsync(bg, d, default))!, listes, Greffe, new ReglagesKbis()))));
        // Le 22/12 : dix demandes validees. Quatre dossiers changent, un cinquieme n'a plus de numero de gestion (le schema le refuse), cinq sont inchanges ; une demande non validee ou
        // une commande de documents ne refait pas le Kbis de son dossier, meme change.
        // Une procedure changee est remise a envoyer par la porte d'ecriture (RemiseAEnvoyer.cs ; prouve par le vrai geste dans « --interjct SOIR »).
        var (changes, casse) = (dossiers.Take(4).ToList(), dossiers[4]);
        await ClientsAsync(bg);
        await Sql(bg, $"""
            UPDATE rcs.DemandeLiee SET Etat = 'V', ValideeLe = '20260101';
            INSERT INTO rcs.DemandeLiee (Id, IdDossier, Etat, ValideeLe) SELECT 700000 + d.Id, d.Id, 'V', '20261222 15:00' FROM rcs.Dossier AS d WHERE d.Id IN ({string.Join(',', dossiers.Take(10))});
            INSERT INTO rcs.DemandeLiee (Id, IdDossier, Etat, ValideeLe) VALUES (1, {dossiers[10]}, 'Q', '20261222 15:00');
            INSERT INTO rcs.DemandeLiee (Id, IdDossier, Etat, ValideeLe, CodeFonction) VALUES (2, {dossiers[11]}, 'V', '20261222 15:00', 'CMD_WEB');
            UPDATE rcs.Dossier SET DateImmatriculation = '20200102' WHERE Id IN ({string.Join(',', changes.Append(dossiers[10]).Append(dossiers[11]))});
            UPDATE rcs.Dossier SET NumeroGestion = '' WHERE Id = {casse};
            UPDATE pcol.ProcedureCollective SET EstEnvoyeeInfogreffe = 1, EnvoyeeInfogreffeLe = '20261221', ModifieeLe = '20261220';
            UPDATE pcol.ProcedureCollective SET EstEnvoyeeInfogreffe = 0 WHERE IdDossier = -{nonInscrits[0]};
            UPDATE pcol.ProcedureCollective SET EstEnvoyeeInfogreffe = 0, ModifieeLe = '20261222', MotifCloture = 'CIA', DateCloture = '20261223' WHERE IdDossier = -{nonInscrits[1]};
            """);
        var (depose, retours) = (Path.Combine(sortie, "kbis-sortie"), Path.Combine(sortie, "kbis-retours"));
        Directory.CreateDirectory(retours);
        await Sql(cn, """
            UPDATE edi.FluxSortant SET IdFluxReponse = NULL; DELETE FROM edi.FluxEntrant; DELETE FROM edi.FluxSortant; UPDATE edi.FichierEntrant SET IdAccuseEnvoye = NULL;
            UPDATE edi.FichierSortant SET IdFichierAccuse = NULL, IdFichierCompteRendu = NULL; DELETE FROM edi.FichierEntrant; DELETE FROM edi.FichierSortant; DELETE FROM soc.ErreurTechnique;
            """);
        await InscrireGreffeAsync(cn, connexionCommune, jetable.Nom);
        // Au jour J, les numeros continuent ceux de RIG v2 : c'est a eux qu'Infogreffe reconnait un envoi.
        // fix-ok: des numeros en dur (181853856, 13405779) etaient plus bas que les vrais envois V2 poses dans la meme base par la partie des retours : la reprise, a raison, ne redescendait pas.
        var dernierFichierV2 = (await Entiers(edi, "SELECT MAX(FICSOR_ID_FICSOR) FROM dbo.FICHIER_SORTANT")).Single();
        var dernierFluxV2 = (await Entiers(edi, "SELECT MAX(FLUSOR_ID_FLUSOR) FROM dbo.FLUX_SORTANT")).Single();
        await FluxSortants.ReprendreNumerotationAsync(cn, dernierFichierV2, default, dernierFluxV2);
        var horloge = new HorlogeDuBanc(new DateTime(2026, 12, 22, 20, 10, 0));
        var fiche = (await new CatalogueGreffes(new BaseRig(connexionCommune), new ConfigurationBuilder().Build()).ListerAsync()).Single(f => f.Code == Greffe);
        async Task<string> Dues(EchangesInfogreffe s) => string.Join(", ", await s.ChargesDuesAsync(fiche, horloge.GetUtcNow().UtcDateTime, default));
        static async Task Jouer(EchangesInfogreffe s, string charge) => await s.TraiterAsync(new ElementFile(1, EchangesInfogreffe.NomTraitement, Greffe, charge, 0), default);
        async Task Soir(EchangesInfogreffe s)
        {
            for (var tour = 0; tour < 5 && await s.ChargesDuesAsync(fiche, horloge.GetUtcNow().UtcDateTime, default) is { Count: > 0 } dues; tour++)
                foreach (var c in dues) await Jouer(s, c);
        }
        const string envoiKbis = EchangesInfogreffe.PrefixeEnvoyer + TransmissionsInfogreffe.CodeKbis, envoiNi = EchangesInfogreffe.PrefixeEnvoyer + TransmissionsInfogreffe.CodeNonInscrits;

        var eteint = ServiceInfogreffe(connexionCommune, schemas, retours, null, depose, horloge);
        foreach (var charge in new[] { EchangesInfogreffe.ChargeComposer, envoiKbis, envoiNi }) await Jouer(eteint, charge);
        Exiger(await Dues(eteint) == "" && await Scalaire(bg, "SELECT COUNT(*) FROM edi.KbisTransmis") is 12 && await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxSortant") is 0 && !Directory.Exists(depose), "Kbis, éteint par défaut : rien n'est dû, composé ni déposé");
        var service = ServiceInfogreffe(connexionCommune, schemas, retours, Greffe, depose, horloge);
        horloge.Aller(new DateTime(2026, 12, 22, 19, 30, 0));
        var avant = await Dues(service);
        horloge.Aller(new DateTime(2026, 12, 22, 20, 10, 0));
        var dues = await Dues(service);
        Exiger(avant == "" && dues == $"{EchangesInfogreffe.ChargeComposer}, {envoiNi}", $"Kbis : rien avant 20 h, puis composer et envoyer les non-inscrits ({avant}|{dues})");
        await Soir(service);
        var nouveaux = await Lignes(bg, "SELECT IdDossier, EstValide, CategorieErreur, TransmisLe, IdDemande FROM edi.KbisTransmis WHERE Id >= 9012 ORDER BY IdDossier");
        var gardes = nouveaux.Where(n => n[1] is true).ToList();
        Exiger(nouveaux.Count == 5 && gardes.Select(n => (int)n[0]!).Order().SequenceEqual(changes.Order()) && gardes.All(n => n[3] is DateTime && (int)n[4]! == 700000 + (int)n[0]!)
            && await Scalaire(bg, "SELECT COUNT(*) FROM edi.KbisTransmis WHERE EstDernier = 1") is 12 && await Scalaire(bg, "SELECT COUNT(DISTINCT IdDossier) FROM edi.KbisTransmis WHERE EstDernier = 1") is 12,
            $"Kbis gardés en base : {gardes.Count} nouveaux pour 4 dossiers changés, avec leur demande et leur date de transmission ; 5 inchangés, 1 demande non validée et 1 commande de documents n'en créent pas ; un seul dernier Kbis par dossier");
        var refuse = nouveaux.FirstOrDefault(n => n[1] is false);
        Exiger(refuse is not null && (int)refuse[0]! == casse && (string?)refuse[2] == "B" && refuse[3] is null && await Scalaire(cn, "SELECT COUNT(*) FROM soc.ErreurTechnique") is 1,
            "Kbis refusé par le schéma d'Infogreffe : gardé, marqué bloquant, dit au journal, jamais transmis");
        var contenus = Directory.GetFiles(depose, "*TDECDGPCDGF.zip").Select(z => { using var a = ZipFile.OpenRead(z); return a.Entries.Select(e => e.FullName).ToList(); }).OrderByDescending(e => e.Count).ToList();
        dues = await Dues(service);
        Exiger(contenus.Count == 2 && contenus[0].Count == 5 && contenus[1].Count == 3 && contenus.All(e => e.Count(n => n.Contains("TXMLTCS001PCDGF.xml")) == 1) && dues == "",
            $"envoi : {contenus.Count} zips déposés ({string.Join(" et ", contenus.Select(c => c.Count))} pièces) : 4 Kbis et 2 non-inscrits, chacun avec sa demande de centralisation ; plus rien n'est dû");

        var numeros = await Entiers(cn, "SELECT Id FROM edi.FluxSortant ORDER BY Id");
        Exiger(numeros.SequenceEqual(Enumerable.Range(dernierFluxV2 + 1, 6)) && await Scalaire(cn, "SELECT MIN(Id) FROM edi.FichierSortant") is int premier && premier == dernierFichierV2 + 1, $"numéros d'envoi et de fichier : ils suivent ceux de RIG v2 ({string.Join(' ', numeros)} après {dernierFluxV2})");

        var marques = string.Join(" ", (await Lignes(bg, "SELECT CONVERT(int, EstEnvoyeeInfogreffe), CONVERT(varchar(5), EnvoyeeInfogreffeLe, 103) FROM pcol.ProcedureCollective ORDER BY IdDossier")).Select(l => $"{l[0]}:{l[1]}"));
        horloge.Aller(new DateTime(2026, 12, 23, 20, 10, 0));
        var demain = await Dues(service);
        await Soir(service);
        var extraits = (await Lignes(cn, $"SELECT Flux FROM edi.FluxSortant WHERE CodeEdi = '{TransmissionsInfogreffe.CodeNonInscrits}' AND RigId = {nonInscrits[1]} ORDER BY Id")).Select(l => Encoding.UTF8.GetString((byte[])l[0]!).Contains(">J381<")).ToList();
        Exiger(marques == "1:22/12 0:21/12 1:21/12" && demain.Contains(envoiNi) && extraits is [false, true] && await Scalaire(cn, $"SELECT COUNT(*) FROM edi.FluxSortant WHERE RigId = {nonInscrits[2]}") is 0 && await Dues(service) == "",
            $"non-inscrits : une clôture datée du lendemain n'est pas dite la veille, l'extrait repart le jour venu avec elle ; un inchangé ne part jamais ({marques})");

        // La doublure repond aux quatre Kbis : un refus bloquant, un avertissement, deux acceptes.
        var envoyes = await Lignes(cn, $"SELECT Id FROM edi.FluxSortant WHERE CodeEdi = '{TransmissionsInfogreffe.CodeKbis}' ORDER BY Id");
        static string Controle(int i) => i > 1 ? "" : $"<controleFonctionnel><typeErreur>{(i == 0 ? "BLOQ" : "NON_BLOQ")}</typeErreur><codeErreur>{(i == 0 ? "ERR12" : "ERR20")}</codeErreur></controleFonctionnel>";
        await File.WriteAllTextAsync(Path.Combine(retours, "C0007A0031L000900D20261223H040000TRECDGPCDGF.xml"), "<CDGF_REPONSE_CENTRALISATION_DONNEES_GREFFES><version>V2011.01</version><emetteur>00210001</emetteur><destinataire>00070031</destinataire>"
            + "<dateHeureGenerationXml>2026-12-23T04:00:00</dateHeureGenerationXml><centralisationParGreffe><codeGreffeEdiDestinataire>G3801</codeGreffeEdiDestinataire>"
            + string.Concat(envoyes.Select((e, i) => $"<centralisationParReference><referenceCentralisation><emetteurCentralisation>00070031</emetteurCentralisation><identifiantCentralisation>{e[0]}</identifiantCentralisation></referenceCentralisation>"
                + $"<etatCentralisation><codeEtatCentralisation>{(i == 0 ? "KO" : "OK")}</codeEtatCentralisation></etatCentralisation>{Controle(i)}</centralisationParReference>")) + "</centralisationParGreffe></CDGF_REPONSE_CENTRALISATION_DONNEES_GREFFES>");
        await Soir(service);
        var reponses = string.Join(" ", (await Lignes(bg, "SELECT CategorieErreur FROM edi.KbisTransmis WHERE RetourLe IS NOT NULL ORDER BY Id")).Select(l => l[0] ?? "-"));
        dues = await Dues(service);
        Exiger(envoyes.Count == 4 && reponses == "B A - -" && Directory.GetFiles(depose, "*TARFICPCDGF*").Length == 1 && Directory.GetFiles(retours).Length == 0 && dues == "",
            $"réponse de la doublure : chaque Kbis porte la sienne ({reponses} : bloquant, avertissement, acceptés), le fichier est accusé une fois, plus rien n'est dû");
        await CircuitComptesAsync(cn, bg, depose, () => Dues(service), () => Soir(service));
        foreach (var e in await Lignes(cn, "SELECT Message FROM soc.ErreurTechnique")) Console.WriteLine($"INFO  : journal : {Convert.ToString(e[0], C)!.Split('\n')[0].Trim()}");
    }

    /// <summary>
    /// « --infogreffe base » : les memes requetes dans une vraie base V3 (la base de dev, RIGV3_KBIS_BASE = sa chaine), sur sa structure reelle : vues du registre, tables encore en V2. Lecture seule,
    /// la numerotation est jouee puis annulee. Les dossiers copies a moitie par le jeu de dev peuvent etre refuses par le schema : seul un plantage est un echec.
    /// </summary>
    private static async Task BaseV3Async(string schemas)
    {
        await using var bg = new SqlConnection(Environment.GetEnvironmentVariable("RIGV3_KBIS_BASE") ?? throw new InvalidOperationException("RIGV3_KBIS_BASE est vide."));
        await bg.OpenAsync();
        var (listes, schema) = (await ListesKbis.LireAsync(bg, default), TransmissionsInfogreffe.SchemaKbis(new ReglagesKbis(), schemas));
        var (dossiers, nonInscrits) = (await Entiers(bg, "SELECT TOP (300) Id FROM rcs.Dossier WHERE Genre = N'Rcs' ORDER BY HASHBYTES('MD5', CONVERT(varchar(20), Id))"),
            await Entiers(bg, "SELECT DISTINCT TOP (100) n.Id FROM rcs.NonInscrit AS n JOIN pcol.ProcedureCollective AS p ON p.IdDossier = -n.Id ORDER BY n.Id DESC"));
        var refus = new List<string>();
        foreach (var d in dossiers)
        {
            await using (var tx = (SqlTransaction)await bg.BeginTransactionAsync()) await DossierKbis.NumeroterAsync(bg, tx, d, default);
            var texte = TransmissionsInfogreffe.PourInfogreffe(ComposeurKbisXml.TexteDeBase(ComposeurKbisXml.Composer((await DossierKbis.LireAsync(bg, d, default))!, listes, Greffe, new ReglagesKbis())));
            if (DepotsInpi.Valider(Encoding.UTF8.GetBytes(texte), schema) is { } r) refus.Add($"{d} : {r.Split('\n').ElementAtOrDefault(1)?.Trim()}");
        }
        var refusNi = 0;
        foreach (var n in nonInscrits)
            if (DepotsInpi.Valider(TransmissionsInfogreffe.FluxDuNonInscrit(ComposeurKbisXml.ComposerNonInscrit((await DossierKbis.LireNonInscritAsync(bg, n, default))!, listes, Greffe, new ReglagesKbis(), DateTime.Now).Extrait), schema) is { } r)
            {
                refusNi++;
                refus.Add($"non-inscrit {n} : {r.Split('\n').ElementAtOrDefault(1)?.Trim()}");
            }
        foreach (var r in refus.GroupBy(r => Regex.Replace(r[(r.IndexOf(':') + 1)..], "'[^']*'|\\d+", "…")).OrderByDescending(g => g.Count()).Take(8)) Console.WriteLine($"INFO  : refus du schéma x{r.Count()} : {r.First()}");
        var aComposer = await TransmissionsInfogreffe.KbisAComposerAsync(bg, DateTime.Now, default);
        var kbis = await TransmissionsInfogreffe.AExtraireAsync(bg, TransmissionsInfogreffe.CodeKbis, DateTime.Now, default);
        var ni = await TransmissionsInfogreffe.AExtraireAsync(bg, TransmissionsInfogreffe.CodeNonInscrits, DateTime.Now, default);
        Exiger(dossiers.Count > 0 && nonInscrits.Count > 0, $"vraie base V3 : {dossiers.Count} dossiers et {nonInscrits.Count} non-inscrits composés sans erreur ({dossiers.Count - (refus.Count - refusNi)} et {nonInscrits.Count - refusNi} acceptés par le schéma) ; à composer {aComposer.Count}, à envoyer {kbis.Count} Kbis et {ni.Count} non-inscrits");
    }

    /// <summary>L'heure que le banc donne au service.</summary>
    private sealed class HorlogeDuBanc(DateTime depart) : TimeProvider
    {
        private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        private DateTime heure = depart;
        public void Aller(DateTime le) => heure = le;
        public override TimeZoneInfo LocalTimeZone => Paris;
        public override DateTimeOffset GetUtcNow() => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(heure, DateTimeKind.Unspecified), Paris);
    }

    private static async Task InscrireGreffeAsync(SqlConnection cn, string connexionCommune, string baseV3)
        => await Sql(cn, """
            UPDATE soc.Greffe SET BaseV3 = @b, ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = @g;
            IF @@ROWCOUNT = 0 INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES (@g, 'Greffe du banc', @s, 'AUCUNE', @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@g", Greffe), ("@s", new SqlConnectionStringBuilder(connexionCommune).DataSource), ("@b", baseV3));

    /// <summary>Le service tel que le serveur le fait, avec les reglages du greffe du banc.</summary>
    private static EchangesInfogreffe ServiceInfogreffe(string connexionCommune, string schemas, string retours, string? greffes, string dossier, TimeProvider? horloge = null)
    {
        var (serveur, commune) = (new SqlConnectionStringBuilder(connexionCommune), new BaseRig(connexionCommune));
        serveur.Remove("Data Source");
        serveur.Remove("Initial Catalog");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [CatalogueGreffes.CleAuthentification] = serveur.ConnectionString, [EchangesInfogreffe.CleGreffes] = greffes, [EchangesInfogreffe.CleDossierRetours] = retours, [EchangesInfogreffe.CleSchemas] = schemas,
            [EnvoiAvisRcsBanqueDeFrance.CleDossierSortie] = dossier, [$"Echanges:Infogreffe:{Greffe}:CodeClient"] = Codes.CodeClient, [$"Echanges:Infogreffe:{Greffe}:CodeAbonne"] = Codes.CodeAbonne,
            [$"Echanges:Infogreffe:{Greffe}:CodeGreffeExtelia"] = Codes.CodeGreffeExtelia,
        }).Build();
        return new EchangesInfogreffe(new CatalogueGreffes(commune, configuration), commune, new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), configuration, NullLogger<EchangesInfogreffe>.Instance, horloge);
    }
}

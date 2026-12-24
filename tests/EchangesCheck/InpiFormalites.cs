using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

internal static partial class BancDemat
{
    // Noms et sérialisation des quatre XML : RigServiceWeb/InpiForma.cs:77-88 et EdiInpiFormalite.CreateZipFile.
    private static byte[] Formalite(int id, string nature = "C", string destinataire = "G3801", bool incomplet = false,
        string? national = null, bool maj = false, string naf = "0000Z", bool principal = false, string statut = "VALIDATION_PENDING")
    {
        var liaison = $"J0001{id:D7}";
        var forme = XElement.Parse($"""
            <Formality><id>{id + 100}</id><liasseNumber>{liaison}</liasseNumber><companyName>ESSAI</companyName>
            <typeFormalite>{nature}</typeFormalite><typePersonne>M</typePersonne><numNat>{national ?? "T" + id}</numNat>
            <references><siren>123456789</siren><nicSiege>00010</nicSiege><nafSiege>{naf}</nafSiege></references>
            <greffesCarts><total>{(maj ? 731 : 651)}</total></greffesCarts></Formality>
            """);
        if (principal) forme.Element("references")!.Add(new XElement("nicEtablissementPrincipal", "00010"), new XElement("nafEtablissementPrincipal", naf));
        var liasse = XElement.Parse($"""
            <REGENT-XML><Emetteur>J0001</Emetteur><Destinataire>{destinataire}</Destinataire><VersionNorme>V2016.02</VersionNorme>
            <ServiceApplicatif><Liasse><Service><IDF><C01>2026-03-20</C01><C02>{liaison}</C02><C04>2026-03-21</C04><C05>C</C05></IDF>
            <EDF><C10><C10.1>{(nature == "C" ? "01M" : "35M")}</C10.1></C10></EDF></Service>
            <PersonneMorale><ICM><M01><M01.1>ESSAI</M01.1></M01></ICM><FJM><M21><M21.1>5710</M21.1></M21></FJM></PersonneMorale>
            </Liasse></ServiceApplicatif></REGENT-XML>
            """);
        if (nature == "M") liasse.Descendants("Liasse").Single().Add(new XElement("Entreprise", new XElement("IPU", new XElement("U02", "123456789"))));
        return ZipFormalite(id, maj ? "AMENDED" : statut, forme, liasse,
            [(11, "recu.pdf", "PJ_95", maj ? "REMOVED" : ""), (12, "synthese.pdf", "PJ_99", ""),
             (13, "ignore.pdf", "PJ_01", "INVALID"), (14, "autre.pdf", "PJ_01", maj ? "" : "INVALID")], incomplet);
    }

    private static byte[] ZipFormalite(int id, string statut, XElement forme, XElement liasse,
        List<(int Id, string Nom, string Type, string Etat)> documents, bool incomplet, XElement? beneficiaires = null)
    {
        var catalogue = new XElement("ArrayOfAttachment");
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            void Ecrire(string nom, byte[] octets)
            {
                using var sortie = zip.CreateEntry(nom).Open();
                sortie.Write(octets);
            }
            void Xml(string nom, XElement xml) => Ecrire(nom, Encoding.UTF8.GetBytes(xml.ToString(SaveOptions.DisableFormatting)));
            Xml("formalite_inpi.xml", new XElement("FormaliteInpi", new XElement("id", id), new XElement("status", statut),
                new XElement("partnerCenter", new XElement("code", "G3801")), new XElement("formality", forme.Elements())));
            Xml("formality.xml", forme);
            Xml("liasse_norme_fonctionnelle.xml", liasse);
            if (beneficiaires is not null) Xml("beneficiaires_effectifs.xml", new XElement("ArrayOfBeneficiairesEffectifs", beneficiaires.Elements()));
            foreach (var d in documents)
            {
                catalogue.Add(new XElement("Attachment", new XElement("id", d.Id), new XElement("nomDocument", d.Nom),
                    new XElement("typeDocument", d.Type), new XElement("documentExtension", "pdf"), new XElement("compliance", d.Etat)));
                if (!incomplet || d.Type != "PJ_95") Ecrire($"{d.Id}-{d.Nom}", Pdf(d.Type));
            }
            Xml("pieces_jointes.xml", catalogue);
        }
        return buffer.ToArray();
    }

    public static async Task FormalitesAsync(string racine, string sourcesV2, Action<bool, string> exiger, int parType = 0, int actes = 0, bool notifications = false, bool mandataires = false, bool retours = false, int divergences = 0)
    {
        var racineTest = Directory.CreateTempSubdirectory("Formalites-").FullName;
        var boite = Directory.CreateDirectory(Path.Combine(racineTest, "INPI_FORMA")).FullName;
        var maj = Directory.CreateDirectory(Path.Combine(racineTest, "INPI_FORMA_MAJ")).FullName;
        var pieces = Path.Combine(racineTest, "pieces");
        var nom = Path.Combine(boite, "3801_501.zip");
        var creation = Formalite(501);
        var oracle = ReceptionFormalites.Compiler(sourcesV2);
        var v2 = oracle(creation, false, false, "B1_C");
        exiger(v2.Length == 6 && v2[0] == Path.GetFileName(nom) && v2[5] == "G3801", "V2 : sélection de la création du greffe");
        exiger(oracle(creation, false, true, "B1_C") is ["doublon"] &&
            oracle(Formalite(503, incomplet: true), false, false, "B1_C") is ["incomplet"] &&
            oracle(Formalite(505, destinataire: "G6901"), false, false, "B1_C")[5] == "G6901" &&
            oracle(Formalite(506, naf: "6201Z"), false, false, "B1_C")[0].Contains("nicEtablissementPrincipal"),
            "V2 : doublon, fichier incomplet, autre destination dans le XML, référence absente");
        await File.WriteAllBytesAsync(nom, creation);
        await File.WriteAllBytesAsync(Path.Combine(boite, "6901_501.zip"), creation);
        var dev = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } chemin ? chemin
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        var description = JsonNode.Parse(await File.ReadAllTextAsync(dev))!;
        var auth = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var serveur = (string)description["serveur"]!;
        var source = string.Equals(auth.DataSource, serveur, StringComparison.OrdinalIgnoreCase) ? new SqlConnectionStringBuilder(auth.ConnectionString)
            : new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { DataSource = serveur };
        source.InitialCatalog = (string)description["baseV3"]!;
        var copie = source.ConnectionString;
        await using var commune = await BaseJetable.CreerAsync("InpiFormaEdi");
        await using var greffe = await BaseJetable.CreerAsync("InpiFormaGreffe");
        var cn = greffe.Connexion;
        var edi = commune.Connexion;
        var baseCommune = new BaseRig(edi);
        var instance = auth.DataSource;
        auth.Remove("Data Source");
        var valeurs = new Dictionary<string, string?>
        {
            [CatalogueGreffes.CleAuthentification] = auth.ConnectionString,
            [DematReception.CleDossierReception] = racineTest, [DematReception.CleDossierPieces] = pieces,
            [DematReception.CleGreffes] = Greffe
        };
        var journal = new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance);
        DematReception Reception()
        {
            var c = new ConfigurationBuilder().AddInMemoryCollection(valeurs).Build();
            return new(new CatalogueGreffes(baseCommune, c), baseCommune, new DistributeurNumeros(), journal,
                new ReglagesSupervision(), c, NullLogger<DematReception>.Instance);
        }
        exiger(Reception().FichiersEnAttente(Greffe).Count == 0, "INPI_FORMA : désactivé par défaut même si les DCA sont actifs");
        valeurs[InpiFormalites.CleGreffes] = Greffe;
        var reception = Reception();
        exiger(reception.FichiersEnAttente(Greffe).SequenceEqual([nom]), "INPI_FORMA : la réception sélectionne le zip du greffe actif");
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Sql(edi, """
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@c, 'Greffe du banc', @s, 'RIG_BANC_3801', @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@c", Greffe), ("@s", instance), ("@v3", greffe.Nom));
        var catalogue = new CatalogueGreffes(baseCommune, new ConfigurationBuilder().AddInMemoryCollection(valeurs).Build());
        var fiche = (await catalogue.ListerAsync()).Single(x => x.Code == Greffe);
        foreach (var t in new[] { "AFFAIRE", "DEMANDE", "ARRIVEE", "LIGNE_RAPP_GENE", "DEMAT_LIASSE_CFE", "DEMAT_MAJFO",
            "DEMAT_CREFO_PJ", "TYPE_PJ_CREFO", "ABREGE_PIECE", "AVISIR", "DEMAT_DAS", "ETAT_DEMANDE", "FACTURE" })
            await CopierStructure(copie, cn, "v2." + t);
        foreach (var t in new[] { "TYPE_PJ_CREFO", "ABREGE_PIECE", "ETAT_DEMANDE" })
            await CopierLignes(copie, cn, "v2." + t, "1=1");
        foreach (var t in new[] { "ORIGINE_FONDS", "ETABLISSEMENT" }) await CopierStructure(copie, cn, "v2." + t);
        await CopierLignes(copie, cn, "v2.ORIGINE_FONDS", "1=1");
        await CopierLignes(copie, cn, "rcs.TypeActe", "1=1");
        foreach (var t in new[] { "Pays", "FormeJuridique", "Commune", "TypeAdresse", "InformationGreffe" })   // creees par les migrations REF
            await CopierLignes(copie, cn, "ref." + t, "1=1");
        await CopierLignes(copie, cn, "soc.Compte", "CompteWindows='AMISERVICE'");
        await Sql(cn, """
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
            VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'Arrivées', 'LAQC', 2, 'A', '', 5, 1);
            """);
        await using var communeSql = new SqlConnection(edi);
        await using var baseSql = new SqlConnection(cn);
        await communeSql.OpenAsync();
        await baseSql.OpenAsync();
        if (notifications)
        {
            foreach (var t in new[] { "DEMAT_NOTIF", "DEMAT_NOTIF_FICHIERS", "DEMAT_NOTIF_CT", "DEMAT_NOTIF_CT_FICHIERS", "NOTIFICATION_RCS_XML", "NOTIFICATION_RCS_XML_DETAIL", "NOTIFICATION_RCS_XML_MANDATAIRE",
                "TYPE_NOTIFICATION_RCS_XML", "NOTIFICATION_JUD_XML", "PROCEDURE_COLLECTIVE", "GED_RIG", "VIDIGED_INDEX", "DEMANDE_EDITION", "FACTURE", "ETABLISSEMENT" }) await CopierStructure(copie, cn, "v2." + t);
            await NotificationsAsync(cn, edi, communeSql, baseSql, pieces, exiger);
            return;
        }
        if (retours)
        {
            await CopierStructure(copie, cn, "v2.INPI_TRANS_DEPOT_IMR");
            await RetoursAsync(cn, edi, communeSql, baseSql, exiger);
            return;
        }
        if (divergences > 0)
        {
            foreach (var t in new[] { "DIVERGENCE_DEMAT", "GED_RIG" }) await CopierStructure(copie, cn, "v2." + t);
            var fermee = Reception();
            valeurs[DivergencesBeneficiaires.CleGreffes] = Greffe;
            await DivergencesAsync(cn, edi, communeSql, baseSql, racineTest, fermee, Reception(), divergences, exiger);
            return;
        }
        if (mandataires)
        {
            foreach (var t in new[] { "DEMAT_CFEC_AJMJ", "GED_RIG" }) await CopierStructure(copie, cn, "v2." + t);
            var eteinte = Reception();
            valeurs[DematMandataires.CleGreffes] = Greffe;
            await MandatairesAsync(cn, edi, communeSql, baseSql, racineTest, eteinte, Reception(), exiger);
            return;
        }
        if (actes > 0)
        {
            var eteinte = Reception();
            valeurs[DematActes.CleGreffes] = Greffe;
            await ActesAsync(cn, edi, communeSql, baseSql, pieces, racineTest, eteinte, Reception(), actes, exiger);
            return;
        }
        if (parType > 0) { await LiassesTireesAsync(cn, edi, pieces, parType, exiger); return; }
        var element = 0L;
        async Task<string> Passage()
        {
            var avant = (long)(await Scalaire(edi, "SELECT ISNULL(MAX(Id),0) FROM soc.ErreurTechnique"))!;
            var charges = await reception.ChargesDuesAsync(fiche, DateTime.UtcNow, default);
            foreach (var charge in charges)
                await reception.TraiterAsync(new ElementFile(++element, DematReception.NomTraitement, Greffe, charge, 0), default);
            var erreurs = await Lignes(edi, $"SELECT Message FROM soc.ErreurTechnique WHERE Id>{avant}");
            return string.Join(" / ", erreurs.Select(x => x["Message"]));
        }
        async Task<int> Nombre(string table) => (int)(await Scalaire(cn, "SELECT COUNT(*) FROM " + table))!;
        async Task Deposer(int id, byte[] contenu) => await File.WriteAllBytesAsync(Path.Combine(boite, $"3801_{id}.zip"), contenu);
        var erreur = await Passage();
        exiger(erreur == "" && await Nombre("v2.DEMAT_LIASSE_CFE") == 1, "INPI_FORMA : création avec arrivée, action et affaire " + erreur);
        if (erreur != "") return;
        var demandes = await LectureDemandes.LireAsync(baseSql, new(null, null, null, null, null, [], false, 50), default);
        var docs = await LectureDocDemat.LireAsync(baseSql, default);
        var reference = (string)(await Scalaire(edi, "SELECT Reference FROM edi.FluxEntrant"))!;
        var extraites = (await Lignes(edi, "SELECT Nom FROM edi.PieceJointeEntrant WHERE Type='PDF' ORDER BY Id")).Select(p => p["Nom"]);
        exiger(reference.StartsWith(v2[1] + ";", StringComparison.Ordinal) && string.Join("|", extraites) == v2[2] &&
            demandes.Lignes.Single().Nom == v2[3] && (string?)await Scalaire(cn, "SELECT DMND_ETAT_DEMANDE FROM v2.DEMANDE") == v2[4],
            "INPI_FORMA : référence, extraction des pièces, nom et état identiques aux blocs V2");
        exiger(demandes.Lignes is [{ Traitement: "B1_C", EnCours: false, Etat.Length: > 0 }] && docs.Lignes.Length == 2 &&
            docs.Lignes.All(p => p.Demande == demandes.Lignes[0].Nom) && docs.Lignes[0].Fichier == "12-synthese.pdf",
            "Demandes et Documents dématérialisés : état affiché, synthèse avant reçu, INVALID écartée");
        using (var zip = new ZipArchive(new MemoryStream(creation)))
        foreach (var doc in docs.Lignes)
        {
            using var attendu = new MemoryStream();
            zip.GetEntry(doc.Fichier)!.Open().CopyTo(attendu);
            var fichier = Directory.GetFiles(pieces, doc.Fichier, SearchOption.AllDirectories).Single();
            exiger((await File.ReadAllBytesAsync(fichier)).SequenceEqual(attendu.ToArray()), "PDF reçu et relu octet pour octet");
        }
        exiger(await Nombre("v2.AVISIR") == 1 && await Nombre("rcs.Action") == 1 &&
            (decimal)(await Scalaire(cn, "SELECT AFFRE_INPI_MONTANT_TTC FROM v2.AFFAIRE"))! == 6.51m, "AVISIR, action RCS et panier TTC en euros");
        await Deposer(501, creation);
        exiger((await Passage()).Contains("déjà reçu") && await Nombre("v2.DEMAT_MAJFO") == 0, "Même ZIP sans création ni régularisation");
        await Deposer(504, Formalite(504, national: "T501"));
        exiger((await Passage()).Contains("Numéro national") && await Nombre("v2.DEMANDE") == 1, "Autre id, même numéro national refusé");
        var modification = Formalite(502, "M");
        var modifV2 = oracle(modification, false, false, "MB1");
        // La liasse décide, pas la lettre de l'INPI (LiasseCfe2016.IMR) : une « modification » sans dossier vivant dans ce greffe est une immatriculation.
        await Deposer(508, Formalite(508, "M"));
        erreur = await Passage();
        exiger(erreur == "" && await Nombre("v2.DEMANDE WHERE DMND_CODE_PROSS='B1_C' AND DMND_NUM_LIAISON='J00010000508'") == 1, "Formalité « M » sans dossier : une immatriculation, comme RIG v2 " + erreur);
        await Sql(cn, "DELETE FROM v2.DEMANDE WHERE DMND_NUM_LIAISON='J00010000508'");
        await DossierAsync(cn, "123456789");
        await Deposer(502, modification);
        erreur = await Passage();
        exiger(erreur == "" && (string?)await Scalaire(cn, "SELECT DMND_NOM FROM v2.DEMANDE WHERE DMND_CODE_PROSS='MB1' AND DMND_ID_DSRCS IS NOT NULL") == modifV2[3],
            "Même nom après erreur : modification rattachée au dossier B1 " + erreur);
        await Deposer(503, Formalite(503, incomplet: true));
        await Deposer(505, Formalite(505, destinataire: "G6901"));
        await Deposer(506, Formalite(506, naf: "6201Z"));
        await Deposer(507, Formalite(507, statut: "AMENDED"));
        erreur = await Passage();
        exiger(erreur.Contains("manquante") && erreur.Contains("destination") && erreur.Contains("nicEtablissementPrincipal")
            && erreur.Contains("Statut") && await Nombre("v2.DEMANDE") == 2, "ZIP incomplet, autre destination, référence absente et statut erroné rejetés");
        await Deposer(503, Formalite(503, naf: "6201Z", principal: true));
        exiger(await Passage() == "" && await Nombre("v2.DEMANDE") == 3, "ZIP complété et représenté, exactement une demande de plus");
        var correction = Formalite(501, maj: true);
        exiger(oracle(correction, true, true, "B1_C")[0] == "3801_MAJ_501.zip", "V2 : régularisation admise sur le même id");
        await File.WriteAllBytesAsync(Path.Combine(maj, "3801_MAJ_501.zip"), correction);
        erreur = await Passage();
        exiger(erreur == "" && await Nombre("v2.DEMAT_MAJFO WHERE MAJFO_NUM_ORDRE=2 AND MAJFO_SENS='E'") == 1 &&
            await Nombre("v2.DEMANDE") == 3 && await Nombre("v2.DEMAT_CREFO_PJ WHERE DMCOPJ_SUPPRIME=1") == 1 &&
            await Nombre("v2.DEMAT_CREFO_PJ WHERE DMCOPJ_ETAT_INFOGREFFE='Nouvelle'") == 1, "AMENDED : même demande, reçu retiré et nouvelle pièce " + erreur);
        await File.WriteAllBytesAsync(Path.Combine(maj, "3801_MAJ_501.zip"), correction);
        exiger((await Passage()).Contains("déjà reçu") && await Nombre("v2.DEMAT_MAJFO") == 1, "Même régularisation ignorée au second dépôt");
        await Sql(edi, "UPDATE edi.FluxEntrant SET Etat=1 WHERE CodeEdi='INPI_FORMA_MAJ'");
        exiger(await Passage() == "" && await Nombre("v2.DEMAT_MAJFO") == 1 && !await InpiFormalites.EnAttenteAsync(communeSql, Greffe, default),
            "Interruption entre les deux bases : aucun doublon ni flux en attente au redémarrage");
        await ArchivesFormalitesAsync(cn, edi, communeSql, Passage, oracle, exiger);
        exiger((int)(await Scalaire(edi, "SELECT COUNT(*) FROM edi.FluxSortant"))! == 0, "Aucune réponse INPI produite");
    }

    // XML conservés en base par la V2. Le catalogue et les PDF du ZIP n'y sont pas :
    // reconstruire un catalogue à partir des identifiants et types déposés, sans recopier de nom de fichier personnel.
    private static async Task ArchivesFormalitesAsync(string cn, string edi, SqlConnection communeSql, Func<Task<string>> passage,
        Func<byte[], bool, bool, string, string[]> oracle, Action<bool, string> exiger)
    {
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV")
        {
            Console.WriteLine("INPI_FORMA : 0/2 XML historiques, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis pour les comparer.");
            return;
        }
        const string dev = @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";
        // fix-ok: SQL Server rejetait l'alias réservé national avant de lire les deux XML. Les deux SELECT utilisent [national].
        var cas = await Lignes(dev, """
            SELECT TOP(50) l.DMTLCF_ID_DMTLCF id, l.DMTLCF_NUM_CREFO req, l.DMTLCF_XML regent, l.DMTLCF_XMLT technique,
                l.DMTLCF_NUMERO_NATIONAL_INPI [national], l.DMTLCF_CODE_EMETTEUR emetteur, l.DMTLCF_NUM_LIAISON_EMETTEUR liaison,
                d.DMND_CODE_PROSS procRcs, d.DMND_NOM nom, a.AFFRE_INPI_MONTANT_TTC montant
            FROM dbo.DEMAT_LIASSE_CFE l JOIN dbo.DEMANDE d ON d.DMND_ID_DMND=l.DMTLCF_ID_DMND
            JOIN dbo.AFFAIRE a ON a.AFFRE_ID_AFFRE=d.DMND_ID_AFFRE
            WHERE l.DMTLCF_ORIGINE='INPI_FORMA' AND d.DMND_CODE_PROSS IN ('B1_C','MB1') AND l.DMTLCF_XML IS NOT NULL
              AND l.DMTLCF_XMLT IS NOT NULL AND l.DMTLCF_JSON_FONCTIONNEL IS NOT NULL
            ORDER BY l.DMTLCF_ID_DMTLCF DESC
            """);
        foreach (var (nature, proc) in new[] { ("C", "B1_C"), ("M", "MB1") })
        {
            var casV2 = cas.First(x => x["procRcs"]!.ToString()!.Trim() == proc &&
                (string?)XElement.Parse((string)x["technique"]!).Element("typeFormalite") == nature);
            var id = Convert.ToInt32(casV2["id"]);
            var req = Convert.ToInt32(casV2["req"]);
            var liasse = XElement.Parse((string)casV2["regent"]!);
            var forme = XElement.Parse((string)casV2["technique"]!);
            var pjs = await Lignes(dev, $"""
                SELECT p.DMCOPJ_ID_INPI id, p.DMCOPJ_NUM_ORDRE rang, p.DMCOPJ_TYPE_PJ_CREFO genre,
                    t.R_TYPEPJCREF_INPI_PJ codes, p.DMCOPJ_GUID_GED_RIG guid
                FROM dbo.DEMAT_CREFO_PJ p JOIN dbo.TYPE_PJ_CREFO t ON t.R_TYPEPJCREF_VALEUR=p.DMCOPJ_TYPE_PJ_CREFO
                WHERE p.DMCOPJ_ID_DMTLCF={id} AND p.DMCOPJ_INDICE<>-1 ORDER BY p.DMCOPJ_INDICE
                """);
            var catalogue = pjs.Select(p => (Convert.ToInt32(p["id"]), "piece.pdf",
                p["codes"]?.ToString()?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
                    ?? p["genre"]!.ToString()!.Trim(), "")).ToList();
            var contenu = ZipFormalite(req, "VALIDATION_PENDING", forme, liasse, catalogue, false);
            var v2 = oracle(contenu, false, false, proc);
            exiger(v2.Length == 6 && v2[5] == "G3801", $"INPI_FORMA {nature} : ZIP relu par les blocs originaux de la V2");
            if (v2.Length != 6) continue;
            if (nature == "M") await DossierAsync(cn, forme.Element("references")!.Element("siren")!.Value);
            var recu = await InpiFormalites.RecevoirAsync(communeSql, Greffe, InpiFormalites.Code, v2[0], contenu, null, default);
            var erreur = recu.Erreur ?? await passage();
            exiger(erreur == "", $"INPI_FORMA {nature} : intégration du XML historique " + erreur);
            if (erreur != "") continue;
            var lignes = await Lignes(cn, $"""
                SELECT d.DMND_CODE_PROSS procRcs, d.DMND_NOM nom, d.DMND_ETAT_DEMANDE etat, a.AFFRE_INPI_MONTANT_TTC montant,
                    l.DMTLCF_NUMERO_NATIONAL_INPI [national], l.DMTLCF_CODE_EMETTEUR emetteur, l.DMTLCF_NUM_LIAISON_EMETTEUR liaison,
                    l.DMTLCF_ID_FLUENT flux, p.DMCOPJ_ID_INPI id, p.DMCOPJ_NUM_ORDRE rang, p.DMCOPJ_TYPE_PJ_CREFO genre
                FROM v2.DEMAT_LIASSE_CFE l JOIN v2.DEMANDE d ON d.DMND_ID_DMND=l.DMTLCF_ID_DMND
                JOIN v2.AFFAIRE a ON a.AFFRE_ID_AFFRE=d.DMND_ID_AFFRE
                JOIN v2.DEMAT_CREFO_PJ p ON p.DMCOPJ_ID_DMTLCF=l.DMTLCF_ID_DMTLCF
                WHERE l.DMTLCF_NUM_CREFO='{req}' ORDER BY p.DMCOPJ_INDICE
                """);
            static bool Egal(object? a, object? b) => a?.ToString()?.TrimEnd() == b?.ToString()?.TrimEnd();
            var v3 = lignes.First();
            var ecarts = new[] { "procRcs", "nom", "montant", "national", "emetteur", "liaison" }.Where(k => !Egal(casV2[k], v3[k])).ToList();
            var reference = (string)(await Scalaire(edi, $"SELECT Reference FROM edi.FluxEntrant WHERE Id={Convert.ToInt32(v3["flux"])}"))!;
            exiger(reference.StartsWith(v2[1] + ";", StringComparison.Ordinal) && Egal(v3["nom"], v2[3]) && Egal(v3["etat"], v2[4]),
                $"INPI_FORMA {nature} : référence, nom et état face au code V2");
            var differences = pjs.Zip(lignes).Count(p => new[] { "id", "rang", "genre" }.Any(k => !Egal(p.First[k], p.Second[k])));
            exiger(ecarts.Count == 0 && lignes.Count == pjs.Count && differences == 0,
                $"INPI_FORMA {nature} face à RIG_DEV : écarts [{string.Join(",", ecarts)}], {lignes.Count}/{pjs.Count} pièces, {differences} écarts id/rang/type, {pjs.Count(x => x["guid"] != null)} GUID, PDF fabriqués");
        }
    }

    private static Task DossierAsync(string cn, string siren) => Sql(cn, """
        INSERT INTO rcs.Dossier (TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
        VALUES ('B1',CONCAT('2025B', RIGHT(CONCAT('0000', (SELECT COUNT(*) + 1 FROM rcs.Dossier)), 5)),@s,'20250101','1',0,'20250101','1',0,0,0,0,0)
        """, ("@s", siren));
}

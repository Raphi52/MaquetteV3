using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Contrats.Socle;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// ============================================================ 15. LES COMMANDES D'INFOGREFFE RECUES SANS RIG v2 (CMD_WEB, lot 20 du plan-9ec7f16d, 23/12/2026)
// Sur deux bases jetables (commune, greffe 3801) aux tables de RIG_DEV (Temoins/infogreffe-tables.sql) :
//   A. le TEMOIN : le fichier decoupe et la reponse ecrite par les classes de RIG v2 compilees telles quelles (EchangesCheck/OracleV2/OracleInfogreffe.proj),
//      octet pour octet ceux de la V3 ;
//   B. les cas limites, sur des commandes inventees : recu deux fois, illisible, sans dossier, sans image, l'interrupteur, la porte d'envoi ;
//   C. les VRAIES commandes de RIG_DEV (lu par SELECT) : le flux garde dans COMMANDE_WEB, et pour les produits servis sans agent le flux refait depuis la
//      demande, remis dans des fichiers, recus et integres par la V3 : memes lignes que RIG v2. RIGV3_INFOGREFFE_N : commandes par produit (25 ; 0 = toutes).
//      RIG_DEV injoignable : une NOTE, C n'est pas prouve. Aucune donnee de RIG_DEV n'est ecrite sur le disque ni affichee en entier.
// fix-ok: le banc a rougi sur ses propres tables (NOT NULL sans DEFAULT) puis sur celles que le Kbis d'un pli lit : InfogreffePlis.cs l'a elargi.
internal static class BancReceptionInfogreffe
{
    private const string RigDev = "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=20";
    private const string Greffe = "3801";
    private static readonly GreffeInfogreffe Codes = new("9001", "9002", "3801");   // inventes : les vrais codes Extelia ne sont pas dans Git
    private static readonly ReglagesInfogreffe Reglages = new("RECOM", "RECOM", "COWE", "1.0", "90010000", null, new Dictionary<string, GreffeInfogreffe> { [Greffe] = Codes });

    private static string Nom(int n, string client = "9001") => $"C{client}A9002L{n:D6}D20261223H101112TDEMCOPCOWE.xml";

    private static byte[] Fichier(IEnumerable<XElement> commandes, string emetteur = "90010000") => Encoding.UTF8.GetBytes(new XDocument(new XDeclaration("1.0", "utf-8", null),
        new XElement("COWE_DEMANDE_COMMANDE", new XElement("version", "1.0"), new XElement("emetteur", emetteur), new XElement("destinataire", "90019002"),
            new XElement("dateHeureGenerationXml", "2026-12-23T10:11:12"), new XElement("commentaire"),
            new XElement("documentParGreffe", new XElement("codeGreffeEdiDestinataire", "G3801"), commandes))) is var d ? d.Declaration + "\r\n" + d.Root!.ToString(SaveOptions.DisableFormatting) : "");

    private static XElement Commande(string reference, string? clientele, XElement livraison, params XElement[] documents)
        => new("documentParIdentifiantCommande", new XElement("identifiantCommande", new XElement("referenceCommande", reference), new XElement("dateHeureCommande", "2026-12-22T09:05:07"), new XElement("typeMedia", "WV2")),
            new XElement("referenceClient"), clientele is null ? null : new XElement("identificationClient", clientele), new XElement("nbDocumentsParGreffe", documents.Length), new XElement("nbDocumentsTotal", documents.Length), livraison, documents);

    private static XElement Livraison(string[] lignes, string cp, string ville, string pays = "FR")
        => new("coordonneesLivraison", lignes.Select((l, i) => new XElement("adresseLigne" + (i + 1), l)), new XElement("codePostal", cp), new XElement("bureauDistributeur", ville), new XElement("codePays", pays),
            new XElement("adresseEmail", "banc@example.org"));

    private static XElement Document(string suivi, string type, XElement? objet, int nombre = 1)
        => new("document", new XElement("identifiantSuiviCommande", suivi), new XElement("identifiantDocument", new XElement("typeDeProduit", type), objet), new XElement("nbExemplaires", nombre));

    private static XElement Simple(string gestion, string? siren = null) => new("identifiantProduitSimple", new XElement("codeGreffe", Greffe), new XElement("numeroGestion", gestion), siren is null ? null : new XElement("siren", siren));

    private static XElement Acte(string gestion, string date, string numero, string chrono) => new("identifiantActe", new XElement("codeGreffe", Greffe), new XElement("numeroGestion", gestion),
        new XElement("acteStandard", new XElement("dateDeDepot", date), new XElement("numeroDepot", numero), new XElement("chronoActe", chrono)));

    private static XElement Bilan(string gestion, string cloture, string depot, string numero) => new("identifiantBilan", new XElement("codeGreffe", Greffe), new XElement("numeroGestion", gestion),
        new XElement("dateDeCloture", cloture), new XElement("dateDeDepot", depot), new XElement("numeroDepot", numero));

    private static XElement Judiciaire(string affaire, string jour) => new("identifiantDocumentJudiciaire", new XElement("codeGreffe", Greffe), new XElement("numeroAffaire", affaire), new XElement("dateJugement", jour));

    /// <summary>La demande des deux cotes, sous les memes noms ; son agent par son numero RIG v2.</summary>
    private const string DemandeV3 = "(SELECT x.*, x.IdEntreprise AS Entreprise, (SELECT k.IdV2 FROM soc.Compte AS k WHERE k.Id = x.IdCompte) AS Agent FROM rcs.DemandeLiee AS x) AS dem",
        DemandeV2 = "(SELECT DMND_ID_DMND AS Id, DMND_NOM AS Nom, DMND_NUM_INDICATIF AS NumeroIndicatif, DMND_ETAT_DEMANDE AS Etat, DMND_EN_COURS AS EstEnCours, DMND_CODE_PROSS AS CodeFonction, DMND_ID_CTGR AS IdTypeDemande, " +
                    "DMND_ID_UTLST AS Agent, DMND_ID_DSRCS AS IdDossier, DMND_ID_AUTRE AS Entreprise, DMND_ID_AFFRE AS IdAffaire, DMND_ID_ARRV AS IdArrivee, DMND_ARRIVEE_SAISIE AS EstArriveeSaisie, DMND_EDITION AS EstEditee, " +
                    "DMND_INHIBEE AS EstBloquee, DMND_FACTURE AS EstFacturee, DMND_LIBELLE AS Libelle, DMND_NUM_LIAISON AS NumeroLiaison, DMND_LES_NUMEROS AS Numeros, DMND_TEXTE_PARAMETRE AS Parametre, " +
                    "DMND_DATE_VALIDATION AS ValideeLe, DMND_DATE_CREATION AS CreeLe, DMND_NUM_DEMANDE AS NumeroDemande FROM DEMANDE) AS dem";

    /// <summary>Une table passee au modele neuf, sous ses noms de RIG v2 : la table elle-meme dans RIG v2, la table neuve dans la base V3.</summary>
    private static string De(string s, string table)
        => s.Length == 0 ? table : ModeleNeuf.DeV2(table) is { } t ? $"(SELECT {t.ColonnesSousNomsV2("f")} FROM {t.Cible} AS f) AS {table}" : throw new InvalidOperationException(table);

    /// <summary>Une demande d'edition, sa ligne, son destinataire : leur vue du banc rend aussi les colonnes que la V3 ne garde pas.</summary>
    private static string DuJeu(string s, string table) => s.Length == 0 ? table : RigV3.Bancs.LiensDuJeu.CibleDe("v2." + table);

    /// <summary>La meme lecture des deux cotes ; {s} : « v2. » ou rien. Ni les identifiants, ni les dates, ni les numeros, ni ce que l'impression change ensuite.</summary>
    private static string Export(string s, string file) => $$"""
        SELECT Id d, 1 o, CONCAT('DEM ', Nom, '|', NumeroIndicatif, '|', Etat, '|', EstEnCours, '|', CodeFonction, '|', IdTypeDemande, '|', Agent, '|', IdDossier, '|', Entreprise, '|', IdAffaire,
          '|', EstArriveeSaisie, EstEditee, EstBloquee, EstFacturee, '|', Libelle, NumeroLiaison, Numeros, Parametre, '|', IIF(ValideeLe IS NULL, 0, 1), IIF(CreeLe IS NULL, 0, 1), '|', LEN(NumeroDemande)) l
        FROM {{(s.Length > 0 ? DemandeV3 : DemandeV2)}} JOIN #d ON idd = Id
        UNION ALL SELECT idd, 2, CONCAT('ARR ', ARRV_MODE_ARRIVEE, '|', ARRV_NOM, '|', ARRV_REFERENCES, '|', ARRV_PAIEMENT_JOINT, '|', LEN(ARRV_NUM_ARRIVEE), '|', IIF(ARRV_DATEHEURE IS NULL, 0, 1)) FROM {{(s.Length > 0 ? DemandeV3 : DemandeV2)}} JOIN #d ON idd = Id JOIN {{De(s, "ARRIVEE")}} ON ARRV_ID_ARRV = IdArrivee
        UNION ALL SELECT idd, 3, CONCAT('RAP ', LRPGN_NUM_LIGNE, '|', LRPGN_ID_UTLST, '|', LRPGN_ETAT_DEMANDE_SORTIE, '|', IIF(LRPGN_HEURE_DEBUT_SAISIE IS NULL, 0, 1), IIF(LRPGN_HEURE_FIN IS NULL, 0, 1)) FROM {{De(s, "LIGNE_RAPP_GENE")}} JOIN #d ON idd = LRPGN_ID_DMND
        UNION ALL SELECT idd, 3 + LGEDT_NUM_ORDRE, CONCAT('LIG ', LGEDT_NUM_ORDRE, '|', LGEDT_CODE_MODELE_DOC, '|', LGEDT_TRANSMISSION, '|', LGEDT_DESTINATION_PHYSIQUE, '|', LGEDT_NOMBRE, '|', LGEDT_IMP_BAC, '|', LGEDT_SCEAU, '|', LGEDT_RECTO_VERSO, LGEDT_DIFFERE, LGEDT_RETENTION, LGEDT_HORS_EDITION_MQT, LGEDT_FICHIER_SOURCE,
          LGEDT_NOMBRE_MODIF, LGEDT_WORD_VISIBLE, LGEDT_CERTIFICAT_ELECTRONIQUE, LGEDT_IMPRIMER, LGEDT_NON_SUPPRESSIBLE, LGEDT_NON_MODIFIABLE, '|', LGEDT_ID_UTLST, '|', LGEDT_ARTICLE, LGEDT_EMAIL_TYPE, LGEDT_PERSONNALISATION, '|',
          CASE WHEN LGEDT_TEXTE_PARAMETRE LIKE 'FLUX[_]ID=%;FLUX[_]CODEGREFFE=%;%' THEN STUFF(LGEDT_TEXTE_PARAMETRE, 1, CHARINDEX(';', LGEDT_TEXTE_PARAMETRE, CHARINDEX('FLUX_CODEGREFFE', LGEDT_TEXTE_PARAMETRE)), '') ELSE 'SANS FLUX ' + ISNULL(LGEDT_TEXTE_PARAMETRE, '') END) FROM {{DuJeu(s, "LIGNE_EDITION")}} JOIN #d ON idd = LGEDT_ID_DMND
        UNION ALL SELECT DISTINCT idd, 8, CONCAT('DES ', INFDS_TRANSMISSION, '|', INFDS_NOM_DESTINATAIRE, '|', INFDS_BLOC_ADRESSE, '|', INFDS_NOM_VOIE, '|', INFDS_CODE_POSTAL, '|', INFDS_LOCALITE_POSTALE, '|', INFDS_PAYS, '|', INFDS_TYPE_ADRESSE, '|', INFDS_CLIENT, INFDS_FORMAT_NON_STRUCTURE, '|', INFDS_CIVILITE, INFDS_NUMERO_VOIE,
          INFDS_COMPLEMENT_NO, INFDS_TYPE_VOIE, INFDS_COMPLEMENT_NOM, INFDS_CEDEX, INFDS_BOITE_POSTALE, INFDS_ID_ADRBS, '|', FLEDT_NOM_RIG) FROM {{DuJeu(s, "LIGNE_EDITION")}} JOIN #d ON idd = LGEDT_ID_DMND JOIN {{DuJeu(s, "INFO_DESTINATAIRE")}} ON INFDS_ID_INFDS = LGEDT_ID_INFDS
          LEFT JOIN {{De(s, "TRAITEMENT_EDITION")}} ON TRTED_ID_TRTED = INFDS_ID_TRTED LEFT JOIN {{De(s, "FILE_EDITION")}} ON FLEDT_ID_FLEDT = TRTED_ID_FLEDT
        UNION ALL SELECT idd, 8 + rang, CONCAT('EDT ', DMNED_CODE_MAQUETTE, '|', DMNED_LIBELLE_DOCUMENT, '|', DMNED_LOT, '|', DMNED_IMPRIMANTE, '|', DMNED_MEDIA, '|', DMNED_ETAT_EMISSION, '|', DMNED_NOMBRE_EXEMPLAIRE, '|', DMNED_TYPE_PAPIER, '|', DMNED_RECTO_VERSO, DMNED_IMPRESSION, DMNED_PAPIER_TRAME, DMNED_AGRAFAGE, DMNED_READ_ONLY, '|',
          DMNED_TYPE_GENERATION, '|', DMNED_CODE_PROCESSUS, DMNED_CODE_ENTITE_SOURCE, '|', RTRIM(DMNED_DESIGNATION_DESTINATAIRE), '|', DMNED_BLOC_ADRESSE_DESTINATAIRE, '|', DMNED_UTILISATEUR, '|', DMNED_INTERLOCUTEUR, '|', DMNED_PARAMETRE_GENERATION)
          FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY DMNED_ID_DMND ORDER BY DMNED_ID_DMNED) rang FROM #d INNER LOOP JOIN {{DuJeu(s, "DEMANDE_EDITION")}} ON DMNED_ID_DMND = idd WHERE ISNULL(DMNED_OBSERVATION, '') NOT LIKE 'GenDoc%') e WHERE rang <= 2
        UNION ALL SELECT idd, 20, CONCAT('WEB ', CMDWB_CODE_GREFFE, '|', CMDWB_ORIGINE, '|', CMDWB_REFERENCE_COMMANDE, '|', CMDWB_NUMERO_SUIVI, '|', CONVERT(varchar(23), CMDWB_DATE_COMMANDE, 126), '|', CMDWB_TYPE_MEDIA, '|', CMDWB_FAMILLE, '|', CMDWB_TYPE_PRODUIT, '|', CMDWB_NB_EXEMPLAIRES, '|', CMDWB_COMMENTAIRE, '|', CMDWB_SITE_LOCAL, '|',
          CMDWB_SIREN, '|', CMDWB_DENOMINATION, '|', CMDWB_ETAT, '|', CMDWB_MOTIF, '|', CMDWB_NOM_REQUERANT, '|', CONVERT(varchar(64), HASHBYTES('SHA2_256', CMDWB_FLUX), 2)) FROM {{De(s, "COMMANDE_WEB")}} JOIN #d ON idd = CMDWB_ID_DMND
        {{file}} ORDER BY d, o
        """;

    private static async Task<(int Code, string Sortie)> Lancer(string exe, params string[] args)
    {
        var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var (sortie, erreurs) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreurs);
    }

    public static async Task JouerAsync(Action<bool, string> exiger, Action<string> note, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "commandes Infogreffe : " + quoi);
        await using var commune = await BaseJetable.CreerAsync("CwInfoCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwInfoGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await RigV3.Bancs.LiensDuJeu.DemandesAsync(greffe.Connexion);   // les vues jeu.*V2, que ce banc relit aux noms de RIG v2
        await using var cn = new SqlConnection(commune.Connexion);
        await cn.OpenAsync();
        await using var g = new SqlConnection(greffe.Connexion);
        await g.OpenAsync();
        static async Task<List<object[]>> Lire(SqlConnection c, string sql, params (string, object)[] p)
        {
            await using var cmd = new SqlCommand(sql, c) { CommandTimeout = 600 };
            foreach (var (nom, v) in p) cmd.Parameters.AddWithValue(nom, v);
            await using var r = await cmd.ExecuteReaderAsync();
            var lues = new List<object[]>();
            while (await r.ReadAsync()) { var v = new object[r.FieldCount]; r.GetValues(v); lues.Add(v); }
            return lues;
        }
        static async Task<string> Un(SqlConnection c, string sql, params (string, object)[] p) => Convert.ToString((await Lire(c, sql, p)).FirstOrDefault()?[0], CultureInfo.InvariantCulture) ?? "";

        // Les tables du greffe, sa numerotation, l'agent de l'EDI, la file des commandes ; les cles etrangeres du modele neuf ne gardent pas ce jeu partiel.
        await Lire(g, Regex.Replace(File.ReadAllText(Path.Combine(racine, "tests", "CommandesWebCheck", "Temoins", "infogreffe-tables.sql")), @"^--.*$", "", RegexOptions.Multiline).Replace("\r\n", " ").Replace("\n", " "));
        await Lire(g, """
            DECLARE @s nvarchar(max) = (SELECT STRING_AGG(CAST(CONCAT('ALTER TABLE ', OBJECT_SCHEMA_NAME(parent_object_id), '.', OBJECT_NAME(parent_object_id), ' NOCHECK CONSTRAINT ', name, ';') AS nvarchar(max)), '') FROM sys.foreign_keys WHERE OBJECT_SCHEMA_NAME(parent_object_id) = 'rcs');
            EXEC (@s);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'Arrivées', 'LAQC', 2, 'A', '', 5, 1);
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('3801', 'EDI', 'EDI');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive) SELECT 94, 'amiservice', 'AMISERVICE', '', 'AMI', '', '3801', Id, 0 FROM soc.Service;
            INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('DIFFERE_PROCESSUS_CMD_WEB', 'File des commandes web', 'AMITEL');
            SET IDENTITY_INSERT rcs.TypeDemande ON;
            INSERT INTO rcs.TypeDemande (Id, Reference, Niveau, IdFamille, IdDomaine, Abrege, LibelleEcran, FamilleDossier, EstRegistreArrivee) VALUES
                (1, 'ADM', 1, NULL, NULL, 'ADM', 'Administration', 'sceau-et-signature', 0), (2, 'OUTILS', 2, NULL, 1, 'OUTILS', 'Outils', NULL, 0), (2309, 'CMD_WEB', 4, 2, 1, 'CMD_WEB', 'Commande infogreffe', NULL, 0);
            SET IDENTITY_INSERT rcs.TypeDemande OFF;
            INSERT INTO jeu.FileEditionV2 (FLEDT_LIBELLE, FLEDT_ACTIVE, FLEDT_NUM_ORDRE, FLEDT_IMPRESSION_AUTO, FLEDT_IMPRIMANTE1, FLEDT_NOM_RIG) VALUES ('Editions AMITEL Commandes', 1, 1, 0, 'Production', 'AMITEL');
            """);

        SqlConnection? rig = new(RigDev);
        try { await rig.OpenAsync(); }
        catch (SqlException e) { note("commandes Infogreffe : RIG_DEV injoignable, les vraies commandes ne sont pas rejouées (" + e.Message.Split('\n')[0].Trim() + ")"); await rig.DisposeAsync(); rig = null; }
        await using var _ = rig;
        async Task Copier(string sql, string table)
        {
            await using var cmd = new SqlCommand(sql, rig) { CommandTimeout = 600 };
            await using var r = await cmd.ExecuteReaderAsync();
            using var copie = new SqlBulkCopy(g, SqlBulkCopyOptions.KeepIdentity, null) { DestinationTableName = table, BulkCopyTimeout = 600 };
            for (var i = 0; i < r.FieldCount; i++) copie.ColumnMappings.Add(r.GetName(i), r.GetName(i));
            await copie.WriteToServerAsync(r);
        }
        if (rig is not null)
        {
            await Copier("SELECT R_PAYS_VALEUR Code, R_PAYS_LIBELLE_ECRAN Libelle, CAST(1 AS bit) EstActif, CAST(ISNULL(R_PAYS_CEE, 0) AS bit) EstCee, R_PAYS_CODE_PAYS_2C CodeDeuxLettres, R_PAYS_MAJUSCULE_SANS_ACCENT MajusculeSansAccent, R_PAYS_INFOGREFFE CodeInfogreffe FROM PAYS", "ref.Pays");
            await Copier("SELECT R_TYPEVOIE_VALEUR Code, R_TYPEVOIE_LIBELLE_ECRAN Libelle FROM TYPE_VOIE", "ref.TypeVoie");
            // Le fichier postal que RIG v2 lit (lot 12 du plan-9ec7f16d) : la vraie reprise, la base entiere.
            await using var mediaPoste = new SqlConnection(new SqlConnectionStringBuilder(RigDev) { InitialCatalog = "MEDIA_POSTE" }.ConnectionString);
            await mediaPoste.OpenAsync();
            var postal = await RigV3.Serveur.Import.FichierPostal.ReprendreAsync(mediaPoste, g, default);
            exiger(postal is { Communes: > 70_000, Voies: > 3_000_000 }, $"commandes Infogreffe : fichier postal de RIG v2 repris ({postal.Communes} noms de commune, {postal.Voies} voies, {postal.Duree.TotalSeconds:F0} s)");
            await Copier("SELECT R_COMMUNE_COMMUNE Nom, R_COMMUNE_COMMUNE_MAJ NomMajuscule, R_COMMUNE_COMMUNE_MIN NomMinuscule, R_COMMUNE_CODE_POSTAL CodePostal, R_COMMUNE_CODE_INSEE CodeInsee, R_COMMUNE_LOCALITE_POSTALE LocalitePostale, CAST(ISNULL(TRY_CONVERT(int, R_COMMUNE_CODE_PERIME), 0) AS bit) EstPerime FROM COMMUNE", "ref.Commune");
        }
        else await Lire(g, "INSERT INTO ref.Pays (Code, CodeDeuxLettres, Libelle, EstActif, EstCee, MajusculeSansAccent, CodeInfogreffe) VALUES ('FRA','FR','France',1,1,'FRANCE','FR'),('CHE','CH','Suisse',1,0,'SUISSE','CH'); INSERT INTO ref.TypeVoie (Code, Libelle) VALUES ('R','rue'); INSERT INTO ref.Commune (Nom, NomMajuscule, CodePostal, CodeInsee, EstPerime) VALUES ('GRENOBLE','GRENOBLE','38000','38185',0);");

        // Un dossier invente et ses depots : un acte avec image, un sans, un bilan.
        const string Gestion = "2019B99001";
        await Lire(g, $"""
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
                VALUES (900000001, 1, 'B1', '{Gestion}', '999000001', '20190312', 'C', 0, '20190312', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            SET IDENTITY_INSERT rcs.Exercice ON; INSERT INTO rcs.Exercice (Id, IdDossier, Ordre, TypeExercice, DateCloture, EtatDca) VALUES (900000001, 900000001, 1, 'N', '20251231', '1'); SET IDENTITY_INSERT rcs.Exercice OFF;
            SET IDENTITY_INSERT rcs.Depot ON;
            INSERT INTO rcs.Depot (Id, IdExercice, NumeroDepot, DateDepot, CategorieDepot) VALUES (900000001, NULL, 'A2026/000042', '20260301', 'a'), (900000002, 900000001, 'B2026/000043', '20260630', 'b');
            SET IDENTITY_INSERT rcs.Depot OFF;
            INSERT INTO rcs.Action (IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES (900000001, 900000001, 'A1_C', '1'), (900000001, 900000002, 'DCA', '1');
            SET IDENTITY_INSERT rcs.ActeDepose ON;
            INSERT INTO rcs.ActeDepose (Id, IdDepot, Ordre, TypeActe, GuidDocument) VALUES (900000001, 900000001, 1, 'STC', NEWID()), (900000002, 900000001, 2, 'PV', NULL), (900000003, 900000002, 1, 'BILA', NEWID());
            SET IDENTITY_INSERT rcs.ActeDepose OFF;
            """);
        var liv = Livraison(["CABINET DU BANC", "Alexandra Fontaine", "12 rue du Banc", "Bât. B"], "38000", "GRENOBLE");
        var numeros = new DistributeurNumeros();
        Task<BilanCommandesInfogreffe> Integrer() => CommandesInfogreffe.IntegrerAsync(cn, g, Greffe, Reglages, numeros, () => DateTime.Now, default);
        Task<BilanFichierInfogreffe> Recevoir(int n, byte[] contenu) => CommandesInfogreffe.RecevoirAsync(cn, Greffe, Nom(n), contenu, null, DateTime.Now, default);
        async Task<string> Compte() => await Un(g, "SELECT CONCAT((SELECT COUNT(*) FROM rcs.DemandeLiee), '/', (SELECT COUNT(*) FROM jeu.CommandeWebV2), '/', (SELECT COUNT(*) FROM jeu.LigneEditionV2), '/', (SELECT COUNT(*) FROM jeu.DemandeEditionV2), '/', (SELECT COUNT(*) FROM rcs.Arrivee), '/', (SELECT COUNT(*) FROM jeu.InfoDestinataireV2))");

        // ------------------------------------------------------------------------------------------------ A. LE TEMOIN
        var produits = Fichier([
            Commande("BANC-1", "client@example.org", liv, Document("S1", "EX-CP", Simple("19B99001"), 2), Document("S2", "AC-DE", Acte(Gestion, "2026-03-01", "42", "1"))),
            Commande("BANC-2", null, liv, Document("S3", "BI-BL", Bilan(Gestion, "2025-12-31", "2026-06-30", "43"))),
            Commande("BANC-3", "  client   double ", Livraison(["Étude  Élan", "", "3 AV DU BANC"], "38000", "GRENOBLE"), Document("S4", "FA-JU", Judiciaire("2024J00274", "2024-09-06")), Document("S5", "FA-OR", Judiciaire("2024J00275", "2024-09-07"))),
            Commande("BANC-4", "x", liv, Document("S6", "FA-CF", Simple(Gestion, "999000001")), Document("S7", "ET-PREQ", new XElement("identifiantPrivilegeNantissement", new XElement("codeGreffe", Greffe), new XElement("nomDenoRequisition", "DÉBITEUR & Cie"),
                new XElement("adresseRequisition", new XElement("adresse", "1 rue X"), new XElement("codePostal", "38000"), new XElement("bureauDistributeur", "GRENOBLE")), new XElement("typePrivilege", "01"), new XElement("typePrivilege", "27"), new XElement("categorieBienGage", "3"))),
                Document("S8", "CNO-RC", new XElement("identifiantCertificatNonOpposition", new XElement("codeGreffe", Greffe), new XElement("siren", "999000001"))), Document("S9", "EX-AC", Simple("2004P00123")))]);
        var sources = RigV3.Bancs.SourcesV2.Dossier;
        Console.WriteLine(RigV3.Bancs.SourcesV2.DuDossier);
        var sortie = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-infogreffe") + Path.DirectorySeparatorChar;
        var (code, journal) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleInfogreffe.proj"), "--nologo", "-v:q", $"-p:OutputPath={sortie}", $"-p:SourcesV2={sources}");
        Exiger(code == 0, "témoin : les classes de RIG v2 se compilent telles quelles (net48)" + (code == 0 ? "" : " : " + string.Join(" | ", journal.Split('\n').Where(l => l.Contains("error")).Take(2))));
        var temp = Directory.CreateTempSubdirectory("rigv3-infogreffe-");
        try
        {
            var recu = await Recevoir(1, produits);
            var flux = await Lire(cn, "SELECT Flux, Reference FROM edi.FluxEntrant WHERE IdFichier = @f ORDER BY Id", ("@f", recu.IdFichier!));
            if (code == 0)
            {
                var entree = Path.Combine(temp.FullName, "demande.xml");
                await File.WriteAllBytesAsync(entree, produits);
                var (c1, j1) = await Lancer(sortie + "OracleInfogreffe.exe", "demande", entree, temp.FullName);
                var index = c1 == 0 ? File.ReadAllLines(Path.Combine(temp.FullName, "index.txt")) : [];
                var memes = index.Select((l, i) => i < flux.Count && File.ReadAllBytes(Path.Combine(temp.FullName, i + ".xml")).SequenceEqual((byte[])flux[i][0]) && l.Split('\t')[1] == (string)flux[i][1]
                    && int.Parse(l.Split('\t')[0]) == (int)CommandeInfogreffe.Lire((byte[])flux[i][0]).document![0].Famille).ToList();
                Exiger(index.Length == 9 && flux.Count == 9 && memes.All(m => m), $"témoin : 9 flux tirés du fichier, octet pour octet ceux de RIG v2, même référence et même famille ({memes.Count(m => m)} sur {index.Length} ; V3 : {flux.Count}){(c1 == 0 ? "" : " " + j1)}");
                var le = new DateTime(2026, 12, 23, 11, 12, 13);
                var motif = "Pièce introuvable & " + new string('x', 450);
                var reponse = Path.Combine(temp.FullName, "reponse.xml");
                await Lancer(sortie + "OracleInfogreffe.exe", "reponse", "1.0", "90019002", "90010000", "3801", "2026-12-23T11:12:13", "S1", "BANC-1", "KO", motif[..400], reponse);
                var v3 = ReponseInfogreffe.Composer(Reglages, Codes, le, [("S1", "BANC-1", ReponseInfogreffe.Ko, motif)]).Octets();
                string Texte(byte[] o) => Encoding.UTF8.GetString(o);
                Exiger(File.Exists(reponse) && XNode.DeepEquals(Sans(Texte(File.ReadAllBytes(reponse))), Sans(Texte(v3))), "témoin : la réponse KO, son motif coupé à 400 caractères, est celle de RIG v2");
                static XElement Sans(string x) { var e = XElement.Parse(x); e.Attributes().Where(a => a.IsNamespaceDeclaration).Remove(); return e; }
            }

            // -------------------------------------------------------------------------------------------- B. LES CAS LIMITES
            var b = await Integrer();
            Exiger(b is { AIntegrer: 9, Servies: 5, Deposees: 3, Erreurs.Count: 1 } && b.Erreurs[0].Contains("2004AC0123") && b.Erreurs[0].Contains("n'a pas été trouvé"),
                $"9 commandes : 5 servies sans agent, 3 déposées dans COMMANDE_WEB, le Kbis d'un dossier absent refusé et dit ({b.Servies}, {b.Deposees}, « {string.Join(" / ", b.Erreurs)} »)");
            var avant = await Compte();
            var encore = await Recevoir(1, produits);
            Exiger(encore is { DejaRecu: true, Flux: 0 } && (await Integrer()).AIntegrer == 0 && await Compte() == avant, $"le même fichier reçu deux fois : reconnu, rien n'est créé ({avant})");
            // Les memes lignes de commande dans un AUTRE fichier (un renvoi d'Infogreffe).
            var renvoi = await Recevoir(2, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(produits).Replace("10:11:12", "10:15:00")));
            b = await Integrer();
            Exiger(renvoi is { DejaRecu: false, Flux: 9 } && b.DejaRecues == 8 && await Compte() == avant, $"les mêmes commandes dans un autre fichier : {b.DejaRecues} reprises à leur demande, rien n'est créé (toujours {await Compte()})");
            Exiger(await Un(cn, "SELECT COUNT(DISTINCT RigId) FROM edi.FluxEntrant WHERE Etat = 2") == "8", "chaque flux du renvoi pointe la demande du premier");
            // Une panne entre les deux bases : le flux est rendu « extrait », sa demande existe.
            await Lire(cn, "UPDATE edi.FluxEntrant SET Etat = 1, RigId = NULL WHERE Etat = 2");
            await Integrer();
            Exiger(await Compte() == avant, $"une panne entre la base du greffe et le flux, puis la reprise : aucune demande en double ({await Compte()})");
            Exiger(await Un(cn, "SELECT COUNT(*) FROM edi.FluxSortant") == "5", $"une seule réponse OK par commande servie, malgré les reprises ({await Un(cn, "SELECT COUNT(*) FROM edi.FluxSortant")})");
            Exiger(await Un(g, "SELECT STRING_AGG(CONCAT(CMDWB_TYPE_PRODUIT, ':', CMDWB_ETAT, ':', Etat), ',') WITHIN GROUP (ORDER BY CMDWB_ID_CMDWB) FROM jeu.CommandeWebV2 JOIN rcs.DemandeLiee ON Id = CMDWB_ID_DMND") == "FA-CF:A:Q,ET-PREQ:A:Q,CNO-RC:A:Q",
                "les commandes à décider sont « à traiter », leur demande ouverte, sans édition");
            var ecran = (await LectureCommandesWeb.LireAsync(g, default, int.MaxValue, "A", Greffe)).Lignes;
            Exiger(ecran.Select(l => l.Reference).Distinct().SequenceEqual(["BANC-4"]) && ecran.Length == 3, $"l'écran Commandes web lit les 3 commandes déposées ({string.Join(", ", ecran.Select(l => l.Reference))})");

            // Une commande illisible, une d'un produit inconnu, une saine : les deux premieres mises de cote et dites, la troisieme servie.
            var casse = Commande("BANC-ILL", "x", liv, Document("S20", "EX-CP", Simple(Gestion)));
            casse.Element("identifiantCommande")!.Element("dateHeureCommande")!.Value = "pas une date";
            var mele = await Recevoir(3, Fichier([casse, Commande("BANC-INC", "x", liv, Document("S21", "ZZ-ZZ", null)), Commande("BANC-OK", "x", liv, Document("S22", "EX-CP", Simple(Gestion)))]));
            b = await Integrer();
            Exiger(mele is { Flux: 2, MisDeCote.Count: 1, Erreur: null } && mele.MisDeCote[0].Contains("BANC-ILL") && b.Servies == 1 && b.Erreurs.Count == 1 && b.Erreurs[0].Contains("ZZ-ZZ"),
                $"une commande illisible mise de côté et dite, un produit inconnu refusé, la troisième servie (« {string.Join(" / ", mele.MisDeCote.Concat(b.Erreurs))} »)");
            Exiger((await Un(cn, "SELECT TOP (1) CONVERT(varchar(max), Flux) FROM edi.FluxEntrant WHERE Etat = 7 AND Reference = 'BANC-ILL'")).Contains("pas une date"), "le texte reçu de la commande illisible est gardé");
            var illisible = await Recevoir(4, Encoding.UTF8.GetBytes("<COWE_DEMANDE_COMMANDE><coupe"));
            Exiger(illisible is { Flux: 0, Erreur: not null } && await Un(cn, "SELECT Etat FROM edi.FichierEntrant WHERE Id = @i", ("@i", illisible.IdFichier!)) == "7", "un fichier tronqué : inscrit en erreur, aucun flux");

            // Un acte sans image attend, une seule fois note ; l'image arrivee, il est servi et l'attente effacee.
            await Recevoir(5, Fichier([Commande("BANC-IMG", "x", liv, Document("S30", "AC-DE", Acte(Gestion, "2026-03-01", "42", "2")))]));
            avant = await Compte();
            var (a1, a2) = (await Integrer(), await Integrer());
            Exiger(a1.EnAttente == 1 && a2.EnAttente == 1 && await Compte() == avant && await Un(g, "SELECT COUNT(*) FROM rcs.ActeDepose WHERE IdFluxCommandeWeb IS NOT NULL AND CommandeWebLe = '2026-12-22T09:05:07'") == "1",
                "un acte sans image : la commande attend, notée sur l'acte, aucune demande");
            await Lire(g, "UPDATE rcs.ActeDepose SET GuidDocument = NEWID() WHERE Id = 900000002");
            b = await Integrer();
            Exiger(b.Servies == 1 && await Un(g, "SELECT COUNT(*) FROM rcs.ActeDepose WHERE IdFluxCommandeWeb IS NOT NULL") == "0", "son image arrivée : la commande est servie, l'attente effacée");

            // L'agent annule la commande d'un acte sans image (RIG v2, AnnulerCommande) : un seul refus part, et l'intégration ne la reprend plus.
            await Lire(g, "UPDATE rcs.ActeDepose SET GuidDocument = NULL WHERE Id = 900000002");
            await Recevoir(8, Fichier([Commande("BANC-ANN", "x", liv, Document("S50", "AC-DE", Acte(Gestion, "2026-03-01", "42", "2")))]));
            await Integrer();
            var aAnnuler = int.Parse(await Un(g, "SELECT IdFluxCommandeWeb FROM rcs.ActeDepose WHERE Id = 900000002"));
            Task<BilanAnnulationInfogreffe> Annuler(int flux) => AnnulationCommandeInfogreffe.AnnulerAsync(cn, Greffe, flux, () => Reglages, "Annulé par le banc", DateTime.Now, default);
            var (n1, n2) = (await Annuler(aAnnuler), await Annuler(aAnnuler));
            await Lire(g, "UPDATE rcs.ActeDepose SET IdFluxCommandeWeb = NULL, CommandeWebLe = NULL WHERE Id = 900000002");
            Exiger(n1 is { Trouve: true, Refus: true, Erreur: null } && n2 is { Trouve: false } && (await Integrer()).EnAttente == 0 && await Un(g, "SELECT COUNT(*) FROM rcs.ActeDepose WHERE IdFluxCommandeWeb IS NOT NULL") == "0"
                   && await Un(cn, "SELECT CONCAT(Etat, '|', Erreur) FROM edi.FluxEntrant WHERE Id = @i", ("@i", aAnnuler)) == "0|Annulé par le banc",
                "une commande annulée : son flux l'est, l'acte ne revient pas dans la liste");
            var refusEnvoye = ReponseInfogreffe.Lire((byte[])(await Lire(cn, "SELECT Flux FROM edi.FluxSortant WHERE RigId = @i AND Etat = 1", ("@i", aAnnuler))).Single()[0]).document!.Single();
            Exiger((refusEnvoye.identifiantSuiviCommande, refusEnvoye.referenceCommande, refusEnvoye.etatCommande!.codeEtatTraitement, refusEnvoye.etatCommande.libelleComplementaireEtatTraitement) == ("S50", "BANC-ANN", "KO", AnnulationCommandeInfogreffe.Libelle),
                "son refus, un seul, au libellé de RIG v2");
            // Jumeau : une commande du site du greffe s'annule sans refus ; sans ses codes Extelia, rien n'est annulé.
            await Recevoir(9, Fichier([Commande("BANC-ANL", "x", liv, Document("S51", "AC-DE", Acte(Gestion, "2026-03-01", "42", "2")))], "00000000"));
            await Recevoir(10, Fichier([Commande("BANC-ANE", "x", liv, Document("S52", "AC-DE", Acte(Gestion, "2026-03-01", "42", "2")))]));
            async Task<int> FluxDe(string reference) => int.Parse(await Un(cn, "SELECT Id FROM edi.FluxEntrant WHERE Etat = 1 AND Reference LIKE @r", ("@r", reference + "%")));
            var (local, sansCodes) = (await FluxDe("BANC-ANL"), await FluxDe("BANC-ANE"));
            var n3 = await Annuler(local);
            var n4 = await AnnulationCommandeInfogreffe.AnnulerAsync(cn, Greffe, sansCodes, () => Reglages with { Greffes = new Dictionary<string, GreffeInfogreffe>() }, "x", DateTime.Now, default);
            Exiger(n3 is { Trouve: true, Refus: false } && n4 is { Trouve: true, Erreur: not null } && await Un(cn, "SELECT Etat FROM edi.FluxEntrant WHERE Id = @i", ("@i", sansCodes)) == "1"
                   && await Un(cn, "SELECT COUNT(*) FROM edi.FluxSortant WHERE RigId IN (@a, @b)", ("@a", local), ("@b", sansCodes)) == "0",
                $"site du greffe : annulée sans refus ; codes absents : rien n'est annulé (« {n4.Erreur} »)");
            await Annuler(sansCodes);
            await Lire(g, "UPDATE rcs.ActeDepose SET GuidDocument = NEWID(), IdFluxCommandeWeb = NULL, CommandeWebLe = NULL WHERE Id = 900000002");

            // Le site du greffe n'attend pas de reponse ; un bilan simplifie sans sa piece est refuse.
            var sortants = await Un(cn, "SELECT COUNT(*) FROM edi.FluxSortant");
            await Recevoir(6, Fichier([Commande("BANC-SL", "x", liv, Document("S40", "EX-CP", Simple(Gestion)), Document("S41", "ET-CP", new XElement("identifiantPrivilegeNantissement", new XElement("siren", "999000001"), new XElement("typePrivilege", "01"))))], "00000000"));
            b = await Integrer();
            Exiger(b is { Servies: 1, Deposees: 1 } && await Un(cn, "SELECT COUNT(*) FROM edi.FluxSortant") == sortants && await Un(g, "SELECT CONCAT(CMDWB_ORIGINE, CMDWB_SITE_LOCAL) FROM jeu.CommandeWebV2 WHERE CMDWB_REFERENCE_COMMANDE = 'BANC-SL'") == "SL1",
                "une commande du site du greffe : servie ou déposée (origine SL), sans réponse à Infogreffe");
            await Recevoir(7, Fichier([Commande("BANC-BS", "x", liv, Document("S42", "BI-BD", Bilan(Gestion, "2025-12-31", "2026-06-30", "43")))]));
            Exiger((await Integrer()).Erreurs is [var sansPiece] && sansPiece.Contains("L'ActeDepose n'a pas été trouvé"), "un bilan simplifié que le dépôt n'a pas : refusé et dit");

            // La reponse differee : OK pour une validee, KO trois jours apres un rejet, jamais deux fois ; le fichier depose, rien n'est envoye.
            await Lire(g, """
                UPDATE jeu.CommandeWebV2 SET CMDWB_ETAT = 'V', CMDWB_DATE_TRAITEMENT = GETDATE() WHERE CMDWB_NUMERO_SUIVI = 'S6';
                UPDATE jeu.CommandeWebV2 SET CMDWB_ETAT = 'R', CMDWB_MOTIF = 'Débiteur inconnu', CMDWB_DATE_TRAITEMENT = DATEADD(day, -2, GETDATE()) WHERE CMDWB_NUMERO_SUIVI = 'S7';
                """);
            Task<int> Repondre(DateTime le) => CommandesInfogreffe.RepondreDecideesAsync(cn, g, Greffe, Reglages, le, default);
            var (r1, r2, r3, r4) = (await Repondre(DateTime.Now), await Repondre(DateTime.Now), await Repondre(DateTime.Now.AddDays(2)), await Repondre(DateTime.Now.AddDays(9)));
            Exiger((r1, r2, r3, r4) == (1, 0, 1, 0), $"verdicts : la validée tout de suite, la rejetée après trois jours, chacune une seule fois, la commande non traitée jamais ({r1}, {r2}, {r3}, {r4})");
            var boite = Path.Combine(temp.FullName, "sortie");
            Func<CancellationToken, Task<SqlConnection>> ouvrir = async ct => { var x = new SqlConnection(commune.Connexion); await x.OpenAsync(ct); return x; };
            var attendues = int.Parse(await Un(cn, "SELECT COUNT(*) FROM edi.FluxSortant WHERE Etat = 1"));
            var faits = await CommandesInfogreffe.ConstruireAsync(cn, ouvrir, Greffe, Reglages, boite, DateTime.Now, default);
            var deuxieme = await CommandesInfogreffe.ConstruireAsync(cn, ouvrir, Greffe, Reglages, boite, DateTime.Now, default);
            // La DOUBLURE d'Infogreffe : elle lit le fichier depose et rend le verdict de chaque ligne de commande.
            var lues = faits.Count == 1 ? ReponseInfogreffe.Lire(File.ReadAllBytes(faits[0].Chemin!)).document!.ToDictionary(d => d.identifiantSuiviCommande!, d => d.etatCommande!.codeEtatTraitement + d.etatCommande.libelleComplementaireEtatTraitement) : [];
            Exiger(faits.Count == 1 && deuxieme.Count == 0 && lues.Count == attendues && lues["S1"] == "OK" && lues["S6"] == "OK" && lues["S7"] == "KODébiteur inconnu" && !lues.ContainsKey("S8") && Regex.IsMatch(faits[0].Nom, @"^C9001A9002L\d{6}D\d{8}H\d{6}TRECOMPCOWE\.xml$"),
                $"la doublure d'Infogreffe lit un fichier de {lues.Count} réponses ({faits.FirstOrDefault()?.Nom}), les 2 verdicts différés dedans");
            Exiger(await Un(cn, "SELECT CONCAT(COUNT(*), ':', MAX(Etat)) FROM edi.FichierSortant WHERE CodeEdi = 'CMD_WEB'") == "1:1", "la porte d'envoi : le fichier est « construit », jamais « envoyé »");

            await PlisAsync(Exiger, g, temp.FullName, note);
            await InterrupteurAsync(Exiger, commune, greffe, temp.FullName, liv, cn, g);
            if (rig is not null) await VraiesAsync(Exiger, note, rig, cn, g, Copier, Integrer);
        }
        finally { temp.Delete(true); }
    }

    /// <summary>Le pli de chaque commande servie : recapitulatif puis document, une seule fois ; celui dont l'image n'est pas dans la GED attend, dit une fois.</summary>
    private static async Task PlisAsync(Action<bool, string> exiger, SqlConnection g, string temp, Action<string> note)
    {
        async Task<object?> Un(string sql, byte[]? image = null)
        {
            await using var cmd = new SqlCommand(sql, g);
            if (image is not null) cmd.Parameters.Add("@pdf", System.Data.SqlDbType.VarBinary, -1).Value = image;
            return await cmd.ExecuteScalarAsync();
        }
        var dossier = Path.Combine(temp, PlisInfogreffe.SousDossier);
        Task<BilanPlisInfogreffe> Preparer() => PlisInfogreffe.PreparerAsync(g, Greffe, dossier, DateTime.Now, default);
        static int Pages(string f) { using var d = PdfSharp.Pdf.IO.PdfReader.Open(f, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import); return d.PageCount; }
        // Les editions deja tirees par RIG v2 (FLUX_CODEGREFFE d'une base EDI) ne sont pas a la V3.
        var attendus = Convert.ToInt32(await Un("SELECT COUNT(*) FROM jeu.LigneEditionV2 WHERE LGEDT_CODE_MODELE_DOC = 'CMDWEB_1_IMP'"));
        var pieces = Convert.ToInt32(await Un("SELECT COUNT(*) FROM jeu.LigneEditionV2 WHERE LGEDT_CODE_MODELE_DOC IN ('CMDACTE_1_PDF', 'CMDBILAN_1_PDF')"));
        var du = await PlisInfogreffe.DusAsync(g, default);
        var (a, b) = (await Preparer(), await Preparer());
        exiger(du && pieces > 0 && a.Prets == attendus - pieces && a.Erreurs.Count == pieces && a.Erreurs.All(e => e.Contains("absent de la GED")) && b is { Prets: 0, Erreurs.Count: 0 } && !await PlisInfogreffe.DusAsync(g, default),
            $"les plis : {a.Prets} Kbis prêts, {a.Erreurs.Count} pièces sans image attendent, dites une seule fois ({string.Join(" / ", a.Erreurs.Take(2))})");
        using var piece = new DocumentPdf("piece", "banc");
        piece.NouvellePage(); piece.Texte(50, 50, "PIECE DU BANC", DocumentPdf.Police(20)); piece.NouvellePage(); piece.Texte(50, 50, "PAGE 2", DocumentPdf.Police(20));
        await Un("INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_EXTENSION, GDRG_NOM_FICHIER, GDRG_FICHIER, GDRG_DATE_ARCHIVAGE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_REFERENCE) SELECT CONVERT(varchar(36), NEWID()), GuidDocument, 'DEPOT', 'pdf', 'piece.pdf', @pdf, GETDATE(), 'banc', 0, 'banc' FROM rcs.ActeDepose WHERE GuidDocument IS NOT NULL", piece.Enregistrer());
        var c = await Preparer();
        var fichiers = Directory.GetFiles(dossier);
        // Un recapitulatif d'une page, puis la piece de deux pages autant de fois que demande.
        var justes = Convert.ToInt32(await Un("SELECT SUM(1 + 2 * LGEDT_NOMBRE) FROM jeu.LigneEditionV2 WHERE LGEDT_CODE_MODELE_DOC IN ('CMDACTE_1_PDF', 'CMDBILAN_1_PDF')"));
        var numeros = new List<string>();
        await using (var cmd = new SqlCommand("SELECT DISTINCT NumeroDemande FROM rcs.DemandeLiee JOIN jeu.LigneEditionV2 ON LGEDT_ID_DMND = Id WHERE LGEDT_CODE_MODELE_DOC IN ('CMDACTE_1_PDF', 'CMDBILAN_1_PDF')", g))
        await using (var r = await cmd.ExecuteReaderAsync()) while (await r.ReadAsync()) numeros.Add(r.GetString(0).Trim().Replace('/', '-'));
        var pages = fichiers.Where(f => numeros.Any(n => f.EndsWith($"_{n}.pdf"))).Sum(Pages);
        exiger(c.Prets == pieces && c.Erreurs.Count == 0 && fichiers.Length == attendus && pages == justes && Convert.ToInt32(await Un("SELECT COUNT(*) FROM jeu.LigneEditionV2 WHERE LGEDT_TEXTE_PARAMETRE LIKE '%FLUX[_]CODEGREFFE=RIGV3%' AND (LGEDT_DATE_EDT IS NULL OR LGEDT_ETAT_EDT <> 'E' OR LGEDT_PLIEUSE_DATE_IMPRESSION IS NOT NULL)")) == 0,
            $"leurs images arrivées : {fichiers.Length} plis pour {attendus} commandes servies, {pages} pages de pièces pour {justes} attendues, lignes « éditées », rien d'imprimé");
        if (Environment.GetEnvironmentVariable("RIGV3_INFOGREFFE_PLIS") is { Length: > 0 } copie) foreach (var f in fichiers) File.Copy(f, Path.Combine(copie, Path.GetFileName(f)), true);
        note($"plis : {string.Join(", ", fichiers.Select(f => $"{Path.GetFileName(f)} {Pages(f)} p."))}");
    }

    /// <summary>Le service dans le vrai serveur en memoire : eteint par defaut ; allume, il range les fichiers et sert les commandes.</summary>
    private static async Task InterrupteurAsync(Action<bool, string> exiger, BaseJetable commune, BaseJetable greffe, string temp, XElement liv, SqlConnection cn, SqlConnection g)
    {
        var bancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var instance = bancs.DataSource;
        bancs.Remove("Data Source");
        await using (var cmd = new SqlCommand("INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES (@c, 'Banc Infogreffe', @s, 'RIG_BANC', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());", cn))
        {
            cmd.Parameters.AddWithValue("@c", Greffe);
            cmd.Parameters.AddWithValue("@s", instance);
            cmd.Parameters.AddWithValue("@v3", greffe.Nom);
            await cmd.ExecuteNonQueryAsync();
        }
        var (entree, sortie) = (Path.Combine(temp, "entree"), Path.Combine(temp, "sortie-service"));
        Directory.CreateDirectory(entree);
        await File.WriteAllBytesAsync(Path.Combine(entree, Nom(20)), Fichier([Commande("BANC-SRV", "x", liv, Document("S50", "EX-CP", Simple("2019B99001")))]));
        await File.WriteAllBytesAsync(Path.Combine(entree, Nom(21, "7777")), Fichier([]));
        foreach (var allume in new[] { false, true })
        {
            await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
            {
                s.WebHost.UseTestServer();
                s.Logging.SetMinimumLevel(LogLevel.Critical);
                s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
                s.Configuration[CatalogueGreffes.CleAuthentification] = bancs.ConnectionString;
                if (!allume) return;
                foreach (var (cle, valeur) in new[] { (ReceptionCommandesInfogreffe.CleGreffes, Greffe), (ReceptionCommandesInfogreffe.CleDossierReception, entree), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie),
                    ("Echanges:Infogreffe:CodeNumTransmission", "RECOM"), ("Echanges:Infogreffe:TypeFichier", "RECOM"), ("Echanges:Infogreffe:Plateforme", "COWE"), ("Echanges:Infogreffe:Version", "1.0"), ("Echanges:Infogreffe:CodeDestinataire", "90010000"),
                    ("Echanges:Infogreffe:3801:CodeClient", "9001"), ("Echanges:Infogreffe:3801:CodeAbonne", "9002"), ("Echanges:Infogreffe:3801:CodeGreffeExtelia", "3801") }) s.Configuration[cle] = valeur;
            });
            var service = app.Services.GetRequiredService<ReceptionCommandesInfogreffe>();
            var fiche = (await app.Services.GetRequiredService<CatalogueGreffes>().ListerAsync(default)).Single(f => f.Code == Greffe);
            fiche = fiche with { BaseV3CreeeLe = fiche.BaseV3CreeeLe ?? DateTime.UtcNow };
            var charges = await service.ChargesDuesAsync(fiche, DateTime.UtcNow, default);
            if (!allume)
            {
                await service.TraiterAsync(new ElementFile(0, service.Nom, Greffe, ReceptionCommandesInfogreffe.ChargeRecevoir, 0), default);
                exiger(charges.Count == 0 && Directory.GetFiles(entree).Length == 2, "éteint par défaut : rien n'est dû, le dossier de réception n'est pas touché");
                continue;
            }
            foreach (var charge in charges) await service.TraiterAsync(new ElementFile(0, service.Nom, Greffe, charge, 0), default);
            await using var q = new SqlCommand("SELECT COUNT(*) FROM rcs.DemandeLiee WHERE Nom LIKE '%BANC-SRV%'", g);
            await using var err = new SqlCommand("SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%aucun greffe déclaré%'", cn);
            exiger(charges.SequenceEqual(["recevoir", "integrer", "preparer", "repondre"]) && Convert.ToInt32(await q.ExecuteScalarAsync()) == 1 && File.Exists(Path.Combine(entree, "Traités", Nom(20))) && File.Exists(Path.Combine(entree, "Rejetés", Nom(21, "7777")))
                   && Directory.GetFiles(sortie).Length == 1 && Convert.ToInt32(await err.ExecuteScalarAsync()) == 1,
                $"allumé : le fichier rangé dans « Traités », la commande servie, sa réponse déposée ; le fichier d'un greffe inconnu dans « Rejetés », dit au journal ({string.Join(", ", charges)})");
        }
    }

    // ================================================================================================ C. LES VRAIES COMMANDES DE RIG_DEV

    /// <summary>Une commande de RIG_DEV : sa demande, son produit, et le flux a rejouer.</summary>
    private sealed record Vraie(int Demande, string Produit, XElement Flux);

    private static async Task VraiesAsync(Action<bool, string> exiger, Action<string> note, SqlConnection rig, SqlConnection cn, SqlConnection g, Func<string, string, Task> copier, Func<Task<BilanCommandesInfogreffe>> integrer)
    {
        var parProduit = int.TryParse(Environment.GetEnvironmentVariable("RIGV3_INFOGREFFE_N"), out var n) ? n : 25;
        if (parProduit == 0) parProduit = int.MaxValue;
        async Task<List<object[]>> Rig(string sql)
        {
            await using var cmd = new SqlCommand(sql, rig) { CommandTimeout = 600 };
            cmd.Parameters.AddWithValue("@n", parProduit);
            await using var r = await cmd.ExecuteReaderAsync();
            var l = new List<object[]>();
            while (await r.ReadAsync()) { var v = new object[r.FieldCount]; r.GetValues(v); l.Add(v); }
            return l;
        }
        static string S(object o) => o is DBNull ? "" : Convert.ToString(o, CultureInfo.InvariantCulture)!;
        static string? V(string s) => s.Length == 0 ? null : s;

        // 1. Les commandes que RIG v2 depose dans COMMANDE_WEB, encore telles que recues : le flux est garde. Depuis le 08/10/2026 : sa version qui ecrit aussi le demandeur et son adresse.
        var vraies = (await Rig("""
            SELECT d, p, f FROM (SELECT CMDWB_ID_DMND d, CMDWB_TYPE_PRODUIT p, CMDWB_FLUX f, ROW_NUMBER() OVER (PARTITION BY CMDWB_TYPE_PRODUIT ORDER BY CMDWB_ID_CMDWB DESC) r FROM COMMANDE_WEB JOIN DEMANDE ON DMND_ID_DMND = CMDWB_ID_DMND
              WHERE CMDWB_ID_FLUENT IS NOT NULL AND CMDWB_ORIGINE = 'IG' AND CMDWB_ETAT = 'A' AND CMDWB_ID_UTLST IS NULL AND CMDWB_ID_ADRBS_CORRIGEE IS NULL AND CMDWB_NOM_REQUERANT IS NOT NULL AND DMND_ETAT_DEMANDE = 'Q' AND DMND_NOM_UTILISATEUR LIKE 'RIGBATCH2%') t WHERE r <= @n
            """)).Select(l => new Vraie((int)l[0], S(l[1]), XElement.Parse(Encoding.UTF8.GetString((byte[])l[2]).TrimStart('\uFEFF')))).ToList();

        // 2. Les produits servis sans agent : le flux n'est pas garde dans RIG_DEV ; il est refait depuis la demande (reference, client, date, destinataire, objet commande).
        const string Demande = " d.DMND_CODE_PROSS = 'CMD_WEB' AND d.DMND_DATE_CREATION >= '20250101' AND d.DMND_NOM_UTILISATEUR LIKE 'RIGBATCH2%' AND d.DMND_ETAT_DEMANDE = 'V' AND NOT EXISTS (SELECT 1 FROM COMMANDE_WEB WHERE CMDWB_ID_DMND = d.DMND_ID_DMND) ";
        XElement Refaite(string reference, string client, string date, string nom, string voie, string cp, string ville, string pays, string suivi, string type, XElement objet, string nombre)
        {
            var lignes = nom.Split('|', StringSplitOptions.RemoveEmptyEntries);
            var liv = new XElement("coordonneesLivraison", lignes.Select((l, i) => new XElement("adresseLigne" + (i + 1), l)), V(voie) is null ? null : new XElement("adresseLigne4", voie), new XElement("codePostal", cp), new XElement("bureauDistributeur", ville), new XElement("codePays", pays));
            var c = Commande(reference, V(client), liv, Document(suivi, type, objet, int.Parse(nombre)));
            c.Element("identifiantCommande")!.Element("dateHeureCommande")!.Value = date;
            return c;
        }
        var lignesV2 = await Rig($"""
            SELECT * FROM (SELECT d.DMND_ID_DMND, l.LGEDT_TEXTE_PARAMETRE p, m.LGEDT_TEXTE_PARAMETRE q, m.LGEDT_CODE_MODELE_DOC modele, m.LGEDT_NOMBRE nb, i.INFDS_NOM_DESTINATAIRE nom, i.INFDS_BLOC_ADRESSE bloc, i.INFDS_NOM_VOIE voie, i.INFDS_CODE_POSTAL cp, i.INFDS_LOCALITE_POSTALE ville, i.INFDS_PAYS pays, y.R_PAYS_INFOGREFFE infog, y.R_PAYS_MAJUSCULE_SANS_ACCENT maj,
                p.DPTRC_NUM_DEPOT depot, p.DPTRC_DATE le, a.ACTDP_NUM_INFOGREFFE chrono, e.EXRCC_DATE_CLOTURE cloture, ROW_NUMBER() OVER (PARTITION BY m.LGEDT_CODE_MODELE_DOC, IIF(i.INFDS_PAYS = 'FRA', 0, 1), IIF(m.LGEDT_NOMBRE = 1, 0, 1) ORDER BY d.DMND_ID_DMND DESC) r
              FROM DEMANDE d JOIN LIGNE_EDITION l ON l.LGEDT_ID_DMND = d.DMND_ID_DMND AND l.LGEDT_CODE_MODELE_DOC = 'CMDWEB_1_IMP' JOIN LIGNE_EDITION m ON m.LGEDT_ID_DMND = d.DMND_ID_DMND AND m.LGEDT_CODE_MODELE_DOC IN ('KBISEDIT_1_PDF', 'CMDACTE_1_PDF', 'CMDBILAN_1_PDF') JOIN INFO_DESTINATAIRE i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS
              LEFT JOIN PAYS y ON y.R_PAYS_VALEUR = i.INFDS_PAYS CROSS APPLY (SELECT TRY_CONVERT(int, LEFT(x, CHARINDEX(';', x + ';') - 1)) acte FROM (SELECT SUBSTRING(m.LGEDT_TEXTE_PARAMETRE, NULLIF(CHARINDEX('idActeDepose=', m.LGEDT_TEXTE_PARAMETRE), 0) + 13, 20) x) z) k LEFT JOIN ACTE_DEPOSE a ON a.ACTDP_ID_ACDPS = k.acte LEFT JOIN DEPOT_RCS p ON p.DPTRC_ID_DPTRC = a.ACTDP_ID_DPTRC LEFT JOIN EXERCICE e ON e.EXRCC_ID_EXRCC = p.DPTRC_ID_EXRCC
              WHERE {Demande}) t WHERE r <= @n
            """);
        var (illisibles, disparus, pays2) = (0, 0, 0);
        foreach (var l in lignesV2)
        {
            var (p, q, modele) = (new ParametresV2(S(l[1])), new ParametresV2(S(l[2])), S(l[3]));
            var m = Regex.Match(p.Lire("DATE_CMD") ?? "", @"^(\d\d)/(\d\d)/(\d{4}) à (\d\d)h(\d\d)m?$");
            if (!m.Success) { illisibles++; continue; }
            if (modele != "KBISEDIT_1_PDF" && l[13] is DBNull) { disparus++; continue; }
            var date = $"{m.Groups[3].Value}-{m.Groups[2].Value}-{m.Groups[1].Value}T{m.Groups[4].Value}:{m.Groups[5].Value}:00";
            var (gestion, pays, ville, vged) = (q.Lire("numGestion")!, S(l[11]), S(l[9]), q.Lire("codeGreffeVidiged") ?? Greffe);
            if (pays != "FR" && ville.EndsWith(")") && ville.LastIndexOf("  (", StringComparison.Ordinal) is >= 0 and var i)
            {
                // Un pays corrige depuis dans la table PAYS (Monaco portait le code de la Moldavie) : le code recu ne se retrouve plus.
                if (ville[(i + 3)..^1] != S(l[12]).Trim()) { pays2++; continue; }
                ville = ville[..i];
            }
            // La ligne 4 entiere est dans le bloc d'adresse (INFDS_NOM_VOIE est coupee a 35).
            var voie = S(l[7]);
            if (voie.Length == 35 && S(l[6]).Split('|').FirstOrDefault(x => x.StartsWith(voie, StringComparison.Ordinal)) is { } entiere) voie = entiere;
            var numero = S(l[13]).Split('/').Last().TrimStart('0');
            string J(object o) => o is DateTime d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
            var (type, objet) = modele switch
            {
                "KBISEDIT_1_PDF" => ("EX-CP", Simple(gestion)),
                "CMDACTE_1_PDF" => ("AC-DE", Acte(gestion, J(l[14]), numero, S(l[15]))),
                _ => (q.Lire("Type") == "BilanSimplifie" ? "BI-BD" : "BI-BL", Bilan(gestion, J(l[16]), J(l[14]), numero)),
            };
            if (vged != Greffe) objet.Element("codeGreffe")!.Value = vged;
            else if (modele != "KBISEDIT_1_PDF" && q.Lire("codeGreffeVidiged") is null) objet.Element("codeGreffe")!.Value = Greffe;
            vraies.Add(new((int)l[0], modele == "KBISEDIT_1_PDF" ? "Kbis" : modele == "CMDACTE_1_PDF" ? "Acte" : "Bilan", Refaite(p.Lire("REFERENCE")!, p.Lire("IDENT_CLIENT") ?? "", date, S(l[5]), voie, S(l[8]), ville, pays, "R" + l[0], type, objet, S(l[4]))));
        }
        foreach (var l in await Rig($"""
            SELECT * FROM (SELECT d.DMND_ID_DMND, e.DMNED_CODE_MAQUETTE, e.DMNED_PARAMETRE_GENERATION, e.DMNED_NOMBRE_EXEMPLAIRE, b.DMNED_DESIGNATION_DESTINATAIRE, b.DMNED_PARAMETRE_GENERATION b, d.DMND_NOM, ROW_NUMBER() OVER (PARTITION BY e.DMNED_CODE_MAQUETTE ORDER BY d.DMND_ID_DMND DESC) r
              FROM DEMANDE d JOIN DEMANDE_EDITION e ON e.DMNED_ID_DMND = d.DMND_ID_DMND AND e.DMNED_CODE_MAQUETTE IN ('RPT_JUGEMENT', 'RPT_ORDONNANCE') AND ISNULL(e.DMNED_OBSERVATION, '') NOT LIKE 'GenDoc%'
              JOIN DEMANDE_EDITION b ON b.DMNED_ID_DMND = d.DMND_ID_DMND AND b.DMNED_CODE_MAQUETTE = 'BORDEREAU_RIG' AND ISNULL(b.DMNED_OBSERVATION, '') NOT LIKE 'GenDoc%' WHERE {Demande}) t WHERE r <= @n
            """))
        {
            var (rapport, bordereau) = (XElement.Parse(S(l[2])), XElement.Parse(S(l[5])));
            string P(XElement x, string c) => (string?)x.Attribute(c) ?? "";
            string Iso(string fr) => string.Join('-', fr.Split('/').Reverse());
            var (cp, ville, adresse) = (P(bordereau, "CODE_POSTAL_DESTINATAIRE"), P(bordereau, "VILLE_DESTINATAIRE"), P(rapport, "Adresse"));
            var fin = $"{cp} {ville}".Trim();
            var voie = adresse.EndsWith(fin, StringComparison.Ordinal) ? adresse[..^fin.Length].Trim() : "";
            var ordo = S(l[1]) == "RPT_ORDONNANCE";
            vraies.Add(new((int)l[0], ordo ? "Ordonnance" : "Jugement", Refaite(P(rapport, "REFERENCE_COMMANDE"), "", Iso(P(rapport, "DATE_COMMANDE")) + "T00:00:00", S(l[4]).Trim(), voie, cp, ville, "FR", P(rapport, "NUMERO_COMMANDE"), ordo ? "FA-OR" : "FA-JU",
                Judiciaire(P(rapport, ordo ? "NUMERO_AFFAIRE" : "NUM_ROLE"), Iso(P(rapport, ordo ? "DATE_DECISION" : "DATE_JUGEMENT"))), S(l[3]))));
        }

        // Les dossiers, depots, exercices, pieces et affaires qu'elles designent, avec leurs identifiants de RIG_DEV.
        await copier("SELECT DSSRC_ID_DSRCS Id, 1 IdIdentite, ISNULL(DSSRC_TYPE_RCS, 'B1') TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, CAST('20000101' AS date) DateImmatriculation, 'C' MotifImmatriculation, CAST(0 AS bit) EstSansActivite, CAST('20000101' AS datetime) ModifieLe, '1' EtatDossier, CAST(0 AS bit) EstSirenProvisoire, CAST(0 AS bit) EstAccre, CAST(0 AS bit) EstAutoEntrepreneur, CAST(0 AS bit) EstEirl, CAST(0 AS bit) EstAutoEntrepreneurRegularise FROM DOSSIER_RCS", "rcs.Dossier");
        const string Dossiers = "(SELECT DMND_ID_DSRCS FROM DEMANDE JOIN LIGNE_EDITION ON LGEDT_ID_DMND = DMND_ID_DMND WHERE DMND_CODE_PROSS = 'CMD_WEB' AND DMND_DATE_CREATION >= '20250101' AND LGEDT_CODE_MODELE_DOC IN ('CMDACTE_1_PDF', 'CMDBILAN_1_PDF'))";
        await copier($"SELECT EXRCC_ID_EXRCC Id, EXRCC_ID_DSRCS IdDossier, CAST(1 AS smallint) Ordre, 'N' TypeExercice, EXRCC_DATE_CLOTURE DateCloture, '1' EtatDca FROM EXERCICE WHERE EXRCC_DATE_CLOTURE IS NOT NULL AND EXRCC_ID_DSRCS IN {Dossiers}", "rcs.Exercice");
        await copier($"SELECT DPTRC_ID_DPTRC Id, DPTRC_ID_EXRCC IdExercice, DPTRC_NUM_DEPOT NumeroDepot, DPTRC_DATE DateDepot, ISNULL(DPTRC_CATEGORIE_DEPOT, 'a') CategorieDepot FROM DEPOT_RCS WHERE DPTRC_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM ACTION_RCS WHERE ACTRC_ID_DSRCS IN {Dossiers})", "rcs.Depot");
        await copier($"SELECT ACTRC_ID_ACTRC Id, ACTRC_ID_DSRCS IdDossier, ACTRC_ID_DPTRC IdDepot, 'X' CodeProcessus, '1' EtatAction FROM ACTION_RCS WHERE ACTRC_ID_DPTRC IS NOT NULL AND ACTRC_ID_DSRCS IN {Dossiers}", "rcs.Action");
        await copier($"SELECT ACTDP_ID_ACDPS Id, ACTDP_ID_DPTRC IdDepot, CAST(ISNULL(ACTDP_NUM_ORDRE, 0) AS int) Ordre, ISNULL(ACTDP_ABREGE_PIECE, '') TypeActe, ACTDP_DATE DateActe, TRY_CONVERT(uniqueidentifier, ACTDP_GUID_VIDIGED) GuidDocument FROM ACTE_DEPOSE WHERE ACTDP_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM ACTION_RCS WHERE ACTRC_ID_DSRCS IN {Dossiers})", "rcs.ActeDepose");
        await copier("SELECT INSTN_ID_INSTN Id, INSTN_ID_AFFRE IdAffaire, INSTN_CODE_AFFAIRE TypeAffaire, INSTN_NATURE_AFFAIRE NatureAffaire, INSTN_NUM_ROLE NumeroRole, INSTN_NOM_COURANT NomCourant FROM INSTANCE WHERE INSTN_NUM_ROLE IS NOT NULL", "pcol.Instance");

        // Les adresses du greffe aux codes postaux commandes, SANS celles que RIG v2 a rattachees a une commande : l'orthographe d'une voie ne peut venir que d'une autre adresse.
        await copier("SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, ADRBS_TYPE_VOIE TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite, ADRBS_PAYS Pays, ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse, ADRBS_BOITE_POSTALE BoitePostale, ADRBS_CEDEX Cedex, ADRBS_TYPE_SPECIAL TypeSpecial, CAST(0 AS bit) EstInconnue FROM ADRESSE_BASE WHERE ADRBS_CODE_POSTAL IN (SELECT a.ADRBS_CODE_POSTAL FROM COMMANDE_WEB JOIN ADRESSE_BASE a ON a.ADRBS_ID_ADRBS = CMDWB_ID_ADRBS) AND ADRBS_ID_ADRBS NOT IN (SELECT CMDWB_ID_ADRBS FROM COMMANDE_WEB WHERE CMDWB_ID_ADRBS IS NOT NULL)", "rcs.Adresse");

        // Deux sortes d'adresses de RIG_DEV ne viennent pas de sa regle de reception : celles d'avant sa mise en service (le 08/10/2026 vers 15 h 10 : le meme demandeur, a la meme adresse, y est
        // vide a 15:03:22 et rempli a 15:13:50), et celles que CreateAdresseBaseWithError n'a pas ecrites (elle pose toujours ADRBS_FORMATE_POUR_MEDIAPOST, AdresseBase.cs:190).
        var horsRegle = (await Rig("""
            SELECT CMDWB_ID_DMND, CASE WHEN CMDWB_ID_ADRBS IS NULL THEN 'avant' ELSE 'autre' END FROM COMMANDE_WEB LEFT JOIN ADRESSE_BASE ON ADRBS_ID_ADRBS = CMDWB_ID_ADRBS
            WHERE @n > 0 AND ((CMDWB_ID_ADRBS IS NULL AND CMDWB_DATE_CREATION < '2026-10-08T15:10:00') OR (ADRBS_ID_ADRBS IS NOT NULL AND ADRBS_FORMATE_POUR_MEDIAPOST IS NULL))
            """)).ToDictionary(l => (int)l[0], l => S(l[1]));

        // Recues par fichiers de 200, integrees, puis comparees demande a demande. L'ordre des flux donne la correspondance.
        var (max, mises) = (0, 0);
        await using (var c = new SqlCommand("SELECT ISNULL(MAX(Id), 0) FROM edi.FluxEntrant", cn)) max = (int)(await c.ExecuteScalarAsync())!;
        foreach (var (paquet, i) in vraies.Chunk(200).Select((x, i) => (x, i)))
            mises += (await CommandesInfogreffe.RecevoirAsync(cn, Greffe, Nom(1000 + i), Fichier(paquet.Select(v => v.Flux)), null, DateTime.Now, default)).MisDeCote.Count;
        var duree = Stopwatch.StartNew();
        var bilan = await integrer();
        duree.Stop();
        var rigIds = new List<(int? Id, string Erreur)>();
        await using (var c = new SqlCommand("SELECT RigId, ISNULL(Erreur, '') FROM edi.FluxEntrant WHERE Id > @m ORDER BY Id", cn))
        {
            c.Parameters.AddWithValue("@m", max);
            await using var r = await c.ExecuteReaderAsync();
            while (await r.ReadAsync()) rigIds.Add((r.IsDBNull(0) ? null : r.GetInt32(0), r.GetString(1)));
        }
        exiger(mises == 0 && rigIds.Count == vraies.Count, $"vraies commandes : {vraies.Count} remises en fichiers, reçues ({rigIds.Count} flux, {mises} illisible)");
        if (rigIds.Count != vraies.Count) return;

        static async Task<Dictionary<int, List<string>>> Exporter(SqlConnection c, string s, IEnumerable<int> ids, string adresses)
        {
            var table = new DataTable();
            table.Columns.Add("idd", typeof(int));
            foreach (var id in ids.Distinct()) table.Rows.Add(id);
            await using (var t = new SqlCommand("DROP TABLE IF EXISTS #d; CREATE TABLE #d (idd int NOT NULL PRIMARY KEY);", c)) await t.ExecuteNonQueryAsync();
            using (var copie = new SqlBulkCopy(c) { DestinationTableName = "#d" }) await copie.WriteToServerAsync(table);
            var lues = new Dictionary<int, List<string>>();
            await using var cmd = new SqlCommand(Export(s, adresses), c) { CommandTimeout = 600 };
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) { if (!lues.TryGetValue(r.GetInt32(0), out var l)) lues[r.GetInt32(0)] = l = []; l.Add(s.Length > 0 ? Normaliser(r.GetString(2)) : SousSaForme(Normaliser(DeRigDev(r.GetString(2))))); }
            return lues;
        }
        // Ce que RIG_DEV change a une ligne APRES la reception, ou parce qu'il est une copie d'essai du greffe 3801 et non le greffe 3801 :
        //   - NOMBRE_LIGNE_SQL : 2 a la creation (EdiTraitementCommandeJugement.cs:94), remplace par le nombre de lignes lues quand le bordereau est genere ;
        //   - codeGreffeVidiged=3801 : ecrit quand le greffe du document n'est pas celui de la base (EdiTraitementCommandeBilanActe.cs:138), vrai de la seule copie d'essai ;
        //   - DMNED_IMPRESSION : 1 a la creation (EdiTraitementCommandeJugement.cs:97 et 172), 0 sur 4 des 144 jugements depuis 2025 ;
        //   - CMDWB_CODE_GREFFE : le code de cette copie d'essai ;
        //   - DMND_EN_COURS : 1 sur les 108 demandes ouvertes du 03/12/2026, la version de RIG v2 suivie ici (son mode d'emploi, § 1) ; 0 avant elle.
        static string DeRigDev(string l) => Regex.Replace(Regex.Replace(Regex.Replace(l, @"^(EDT (?:[^|]*\|){8}\d)\d", "${1}1").Replace(";codeGreffeVidiged=" + Greffe, ""), "NOMBRE_LIGNE_SQL=\"\\d+\"", "NOMBRE_LIGNE_SQL=\"2\"").Replace("|Q|0|CMD_WEB|", "|Q|1|CMD_WEB|"), @"^WEB \d{4}\|", $"WEB {Greffe}|");
        // Le bordereau : RIG v2 range sa requete SQL entiere, la V3 sa forme et le numero de commande (lot 34 du plan-ed72ac5b). Seule cette requete exacte, aux blancs pres, est traduite.
        static string SousSaForme(string l) => Regex.Replace(l, "REQUETE_SQL=(select .*?'NUMERO_COMMANDE'\\)\\s*=\\s*'([^']*)')", m => new[] { true, false }.Any(ordonnance => SansBlancs(m.Groups[1].Value) == SansBlancs(DocumentsCommande.RequeteBordereauV2(m.Groups[2].Value, ordonnance)))
            ? "REQUETE_SQL=" + DocumentsCommande.FormeBordereau + m.Groups[2].Value : m.Value, RegexOptions.IgnoreCase);
        static string SansBlancs(string s) => Regex.Replace(s, @"\s+", "").ToUpperInvariant();
        // Le XML des parametres se compare attribut par attribut.
        static string Normaliser(string l) => l.IndexOf("<PARAMETRES ", StringComparison.Ordinal) is >= 0 and var i ? l[..i] + string.Join(";", XElement.Parse(l[i..]).Attributes().Select(a => a.Name + "=" + Regex.Replace(a.Value, @"\s+", " ").Trim()).Order(StringComparer.Ordinal)) : l;
        static string SansAccent(string s) => string.Concat(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        const string Adresse = "CONCAT('ADR ', UPPER(CONCAT({0})))";
        var deV2 = await Exporter(rig, "", vraies.Select(v => v.Demande), "UNION ALL SELECT idd, 30, " + string.Format(Adresse, "ADRBS_NUM_VOIE, '|', ADRBS_COMPLEMENT_NO, '|', ADRBS_TYPE_VOIE, '|', LTRIM(ADRBS_NOM_VOIE), '|', ADRBS_CODE_POSTAL, '|', ADRBS_LOCALITE_POSTALE, '|', ADRBS_PAYS, '|', ADRBS_PRE_ADRESSE, '|', ADRBS_SUITE_ADRESSE, '|', ADRBS_BOITE_POSTALE, '|', ADRBS_CEDEX") + " FROM COMMANDE_WEB JOIN #d ON idd = CMDWB_ID_DMND LEFT JOIN ADRESSE_BASE ON ADRBS_ID_ADRBS = CMDWB_ID_ADRBS");
        var deV3 = await Exporter(g, "v2.", rigIds.Where(x => x.Id is not null).Select(x => x.Id!.Value), "UNION ALL SELECT idd, 30, " + string.Format(Adresse, "a.NumeroVoie, '|', a.ComplementNumero, '|', a.TypeVoie, '|', LTRIM(a.NomVoie), '|', a.CodePostal, '|', a.Localite, '|', a.Pays, '|', a.PreAdresse, '|', a.SuiteAdresse, '|', a.BoitePostale, '|', a.Cedex") + " FROM jeu.CommandeWebV2 JOIN #d ON idd = CMDWB_ID_DMND LEFT JOIN rcs.Adresse a ON a.Id = CMDWB_ID_ADRBS");
        var montrer = Environment.GetEnvironmentVariable("RIGV3_INFOGREFFE_ECARTS") == "1";
        var (adressesEgales, adressesAuxAccents, adresses, reprises) = (0, 0, 0, 0);
        var excusees = new List<int>();
        foreach (var produit in vraies.Select((v, i) => (v, i)).GroupBy(x => x.v.Produit).OrderByDescending(p => p.Count()))
        {
            var (egales, comparees, ecarts) = (0, 0, new List<string>());
            foreach (var (v, i) in produit)
            {
                var a = deV2.GetValueOrDefault(v.Demande) ?? [];
                // Un agent a ajoute ses propres editions a la demande apres coup : ce n'est plus ce que la reception ecrit.
                if (a.Any(x => x.StartsWith("EDT ") && !x.Contains("|amiservice|"))) { reprises++; continue; }
                comparees++;
                var b = rigIds[i].Id is { } id ? deV3.GetValueOrDefault(id) ?? [] : [];
                if (a.FirstOrDefault(x => x.StartsWith("ADR ")) is { } adr)
                {
                    adresses++;
                    if (b.Contains(adr)) adressesEgales++;
                    else if (b.Any(x => SansAccent(x) == SansAccent(adr))) adressesAuxAccents++;
                    else if (horsRegle.ContainsKey(v.Demande)) excusees.Add(v.Demande);
                    else if (montrer) Console.WriteLine($"  ADRESSE {v.Demande}\n    v2 {adr}\n    v3 {b.FirstOrDefault(x => x.StartsWith("ADR "))}");
                }
                var (la, lb) = (a.Where(x => !x.StartsWith("ADR ")).ToList(), b.Where(x => !x.StartsWith("ADR ")).ToList());
                if (la.SequenceEqual(lb)) { egales++; continue; }
                ecarts.Add(rigIds[i].Id is null ? $"{v.Demande} non servie : {rigIds[i].Erreur}" : $"{v.Demande} : {string.Join(", ", la.Except(lb).Concat(lb.Except(la)).Select(x => x[..3]).Distinct())}");
                if (montrer) Console.WriteLine($"  ECART {produit.Key} {v.Demande} {rigIds[i].Erreur}\n    v2 {string.Join("\n       ", la.Except(lb))}\n    v3 {string.Join("\n       ", lb.Except(la))}");
            }
            exiger(ecarts.Count == 0, $"vraies commandes, {produit.Key} : {egales} sur {comparees} avec les mêmes lignes que RIG v2 (demande, arrivée, rapport, éditions, destinataire){(ecarts.Count == 0 ? "" : " ; " + string.Join(" | ", ecarts.Take(4)))}");
        }
        exiger(adressesEgales + excusees.Count == adresses, $"vraies commandes : l'adresse du demandeur est celle de RIG v2, à la lettre ({adressesEgales} sur {adresses - excusees.Count}) ; hors de sa règle : {excusees.Count(e => horsRegle[e] == "avant")} reçues avant sa mise en service, {excusees.Count(e => horsRegle[e] == "autre")} adresses écrites autrement");
        note($"vraies commandes : l'adresse du demandeur est celle de RIG v2 sur {adressesEgales} commandes sur {adresses}, aux accents de la voie près sur {adressesAuxAccents} ; {illisibles} demandes sans date lisible et {disparus} actes ou bilans disparus de RIG_DEV et {pays2} pays corrigés depuis ne se rejouent pas, {reprises} demandes complétées ensuite par un agent ne se comparent pas ; bilan : {bilan.Servies} servies, {bilan.Deposees} déposées, {bilan.DejaRecues} déjà reçues, {bilan.EnAttente} en attente d'une image, en {duree.Elapsed.TotalSeconds:F0} s");
        await using var factures = new SqlCommand("SELECT COUNT(*) FROM DEMANDE JOIN FACTURE ON FACTU_NUM_DEMANDE = DMND_NUM_DEMANDE WHERE DMND_CODE_PROSS = 'CMD_WEB' AND DMND_DATE_CREATION >= '20250101' AND DMND_NOM_UTILISATEUR LIKE 'RIGBATCH2%' AND DMND_ETAT_DEMANDE = 'V'", rig);
        exiger((int)(await factures.ExecuteScalarAsync())! == 0, "facture : RIG v2 n'en fait aucune à la réception, la V3 non plus");
    }
}

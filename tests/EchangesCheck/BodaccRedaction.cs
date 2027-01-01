using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;
using B = BancBodacc;
using Bdf = BancBanqueDeFrance;

// Section « REDACTION BODACC » du banc des echanges (lot 28 du plan-9ec7f16d, 24/12/2026) : la V3 REDIGE l'avis depuis les donnees de l'annonce (BodaccRedaction.cs). BodaccTirage.cs, lui, part
// de l'avis deja ecrit par RIG v2 : il reste vert quand la V3 ne sait pas le rediger.
//
//   1. DES ANNONCES FABRIQUEES, sans RIG_DEV : une par regle, l'avis attendu ecrit a la main d'apres le code de RIG v2 (modFctBodaccXML.bas, GenerationXml.cs) ; chaque refus a son jumeau
//      accepte. Toutes passent par la vraie preparation du soir (BodaccBordereau.PreparerAsync), schema de la DILA compris.
//   2. avec RIGV3_BODACC_REFERENCE=RIG_DEV (lecture seule), DE VRAIES ANNONCES depuis 2025, toutes ou n par famille, au sort : leurs donnees copiees sans leur avis, remises « a envoyer »,
//      preparees, puis comparees a l'avis que RIG v2 a garde (BDCCR_FLUX_XML ; en judiciaire, BRDRC_DONNEES_XML). Un ecart n'affiche que les noms des balises ; ses valeurs, qui nomment des
//      gens, vont dans le fichier RIGV3_REDACTION_DETAIL (hors Git), s'il est demande.
internal static partial class BancRedactionBodacc
{
    private const string G = "3801";
    private const string Dev = @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";
    private static readonly string[] TablesV2 = ["BODACC", "BORDEREAU", "TYPE_BODACC", "BODACC_CATEGORIE", "BODACC_RCS_XML", "BODACC_RCS_XML_DET", "AFFAIRE", "DEMANDE", "EVENEMENT_PROCEDURE",
        "PROCEDURE_COLLECTIVE", "PREVENTION", "DEBITEUR_AUTRE", "ETABLISSEMENT_PC", "JURIDICTION_EXTERIEURE"];

    public static async Task JouerAsync(string racine, Action<bool, string> exigerTout, int taille = 25)
    {
        void Exiger(bool ok, string quoi) => exigerTout(ok, "REDACTION BODACC : " + quoi);
        Console.WriteLine();
        Console.WriteLine("--- Avis BODACC rediges par la V3 depuis les donnees (lot 28 du plan-9ec7f16d)");
        await FabriqueesAsync(racine, Exiger);
        if (Environment.GetEnvironmentVariable("RIGV3_BODACC_REFERENCE") == "RIG_DEV") await ReellesAsync(racine, taille, Exiger);
        else Console.WriteLine("    vraies annonces non jouees : RIGV3_BODACC_REFERENCE=RIG_DEV requis.");
    }

    private static SchemaBodacc Schema(FamilleBodacc f) => new(Path.Combine(AnnoncesBodacc.DossierSchemasParDefaut, f.Schema), f.Schema, "");

    private static async Task<BaseJetable> BaseAsync(string racine, string structure, string nom)
    {
        var v3 = await BaseJetable.CreerAsync(nom);
        await Migrateur.AppliquerAsync(v3.Connexion, Path.Combine(racine, "Base", "migrations"));
        foreach (var t in TablesV2) await B.CopierStructure(structure, "dbo." + t, v3.Connexion, "v2." + t);
        await B.Sql(v3.Connexion, "INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES ('RBOE', @a, 'ALSC', 2, 'BB', '/', 4, 1), ('DMD', @a, 'LAQC', 2, 'D', '', 5, 1); IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ARRD') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'LAQC', 2, 'A', 5, 1);", ("@a", DateTime.Today.Year));
        // L'envoi automatique du soir (lot 26 du plan-30d57fd7) : sans ces reglages, les annonces du registre attendent l'agent.
        await B.Sql(v3.Connexion, "INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('BODACC_AUTO_URGENTS', 'x', 'O'), ('BODACC_AUTO_NON_URGENTS', 'x', 'QUOTIDIEN_J7'), ('BODACC_AUTO_DCA', 'x', 'QUOTIDIEN_J7'), ('BODACC_AUTO_CBC', 'x', 'QUOTIDIEN_J7');");
        return v3;
    }

    private static async Task<List<string>> PreparerAsync(BaseJetable v3)
    {
        var erreurs = new List<string>();
        await using var cn = new SqlConnection(v3.Connexion);
        await cn.OpenAsync();
        await BodaccBordereau.PreparerAsync(cn, G, DateTime.Now, Schema, erreurs, default);
        return erreurs;
    }

    /// <summary>L'avis que porte maintenant chaque annonce : son flux au registre, sa part du bordereau en judiciaire.</summary>
    private static async Task<Dictionary<int, XElement>> AvisAsync(BaseJetable v3)
    {
        var avis = new Dictionary<int, XElement>();
        foreach (var l in await B.Lignes(v3.Connexion, "SELECT BDCCR_ID_BDCRC, BDCCR_FLUX_XML FROM jeu.AnnonceV2 JOIN jeu.BordereauV2 ON BRDRC_ID_BRDRC = BDCCR_ID_BRDRC WHERE BDCCR_ID_EVNPR IS NULL")) avis[(int)l[0]!] = XElement.Parse((string)l[1]!);
        var parIdentifiant = new Dictionary<string, XElement>();
        foreach (var l in await B.Lignes(v3.Connexion, "SELECT BRDRC_DONNEES_XML FROM jeu.BordereauV2 WHERE BRDRC_TYPE_BODACC = 'A_PCL'"))
            foreach (var a in XElement.Parse((string)l[0]!).Elements()) parIdentifiant[(string)a.Element("identifiantClient")!] = a;
        foreach (var l in await B.Lignes(v3.Connexion, "SELECT BDCCR_ID_BDCRC, BDCCR_IDENTIFIANT_CLIENT FROM jeu.AnnonceV2 JOIN jeu.BordereauV2 ON BRDRC_ID_BRDRC = BDCCR_ID_BRDRC WHERE BDCCR_ID_EVNPR IS NOT NULL"))
            avis[(int)l[0]!] = parIdentifiant[(string)l[1]!];
        return avis;
    }

    // ------------------------------------------------------------------------------------------------------------------ 1. les annonces fabriquees

    private static async Task FabriqueesAsync(string racine, Action<bool, string> exiger)
    {
        exiger(BodaccRedaction.Nettoyer(" , vente  de fonds\r\n,, à Lyon...... (38)") == "Vente de fonds , à Lyon. (38." && BodaccRedaction.Nettoyer(" . ") == "",
            "nettoyage d'un texte du registre comme NettoyageTexteBodacc de RIG v2 (Bodacc.cs:359)");
        exiger(BodaccRedaction.NumeroPolynesie("2025A02449") == "25 2449 A" && BodaccRedaction.NumeroPolynesie("2025NI00024") == "25 24 NI" && BodaccRedaction.NumeroPolynesie("2025A2449") is null,
            "numero de gestion publie en Polynesie : dossier, non-inscrit ; un numero hors format n'en donne pas");

        await using var v3 = await BaseAsync(racine, Bdf.Source(), "RedactionFabriquee");
        // Une ligne fabriquee ne dit que ce que l'avis lit : les colonnes obligatoires des tables de RIG v2 cessent de l'etre.
        await B.Sql(v3.Connexion, """
            DECLARE @s nvarchar(max) = (SELECT STRING_AGG(CONVERT(nvarchar(max), CONCAT(N'ALTER TABLE v2.', OBJECT_NAME(c.object_id), N' ALTER COLUMN ', c.name, N' ', t.name,
                CASE WHEN t.name IN ('varchar', 'char') THEN CONCAT(N'(', CASE c.max_length WHEN -1 THEN 'max' ELSE CONVERT(varchar(9), c.max_length) END, N')') END, N' NULL;')), N' ')
                FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id JOIN sys.tables AS b ON b.object_id = c.object_id WHERE b.schema_id = SCHEMA_ID('v2') AND c.is_nullable = 0 AND c.is_identity = 0);
            EXEC (@s);
            """);
        await B.Sql(v3.Connexion, """
            INSERT INTO ref.TypeGreffe (Code, Libelle, TypeTribunalBodacc) VALUES ('BC', 'Tribunal de commerce', 'Greffe du Tribunal de Commerce');
            INSERT INTO ref.Greffe (Code, Libelle, Ville, CodeGreffeBodacc, TypeGreffe) VALUES ('3801', 'Grenoble', 'Grenoble', '3801', 'BC'), ('6901', 'Lyon', 'LYON', '6901', 'BC');
            INSERT INTO ref.FormeJuridique (Code, Libelle, LibelleExhaustif, FileNumeroGestion) VALUES ('SARL', 'SARL', 'Société à responsabilité limitée', 'B');
            INSERT INTO ref.TypeVoie (Code, Libelle, LibelleDeveloppe) VALUES ('R', 'Rue', 'rue');
            INSERT INTO ref.Pays (Code, Libelle) SELECT 'FRA', 'France' WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = 'FRA');
            INSERT INTO jeu.TypeAnnonceV2 (R_TYPEBODACC_VALEUR, R_TYPEBODACC_BORDEREAU, R_TYPEBODACC_DOMAINE, R_TYPEBODACC_NATURE_JUGEMENT) VALUES ('A1', 'AU', 'RCS', NULL), ('AP', 'AP', 'RCS', NULL), ('B1', 'B', 'RCS', NULL), ('C1', 'C', 'RCS', NULL), ('C0399', 'C', 'RCS', NULL),
                ('J1', NULL, 'JUD', 'JGT_OUV'), ('JX', NULL, 'JUD', 'JGT_EXT1');
            INSERT INTO jeu.CategorieAnnonceV2 (R_BODACCCATE_VALEUR, R_BODACCCATE_EXHAUSTIF_EDIT, R_BODACCCATE_TYPE_CATEGORIE) VALUES ('V', 'Achat d''un fonds par une personne morale (insertion provisoire)', 'V'), ('DCA', 'Comptes annuels et rapports', NULL);
            SET IDENTITY_INSERT rcs.Adresse ON; INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, Cedex, EstInconnue) VALUES (1, '12', 'BIS', 'R', 'DES LILAS', '38000', 'GRENOBLE', 'FRA', '9', 0); SET IDENTITY_INSERT rcs.Adresse OFF;
            SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature, Siren) VALUES (1, N'Morale', '123456789'), (2, N'Physique', '223456789'), (3, N'Morale', '323456789'), (4, N'Physique', NULL), (5, N'Physique', '523456789'); SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, Denomination, Sigle, FormeJuridique, Patronyme, Prenoms, NomUsage) VALUES
                (1, 1, 1, 'BANC', 'BC', 'SARL', NULL, NULL, NULL), (2, 2, 1, NULL, NULL, NULL, 'Éclair', 'JEAN  éloi', NULL), (3, 3, 1, 'AILLEURS', NULL, 'SARL', NULL, NULL, NULL), (4, 4, 1, NULL, NULL, NULL, 'SANS', 'NUMERO', 'EI SANS'), (5, 5, 1, NULL, NULL, NULL, 'ARTISAN', 'LÉA', 'DUPONT'); SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, Genre, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
                VALUES (1, N'Rcs', 1, 'B1', '2020B00001', '123456789', '20200101', 'C', 0, SYSDATETIME(), '1', 0, 0, 0, 0, 0), (2, N'Rcs', 2, 'A1', '2020A00002', '223456789', '20200101', 'C', 0, SYSDATETIME(), '1', 0, 0, 0, 0, 0);
            INSERT INTO rcs.Dossier (Id, Genre, IdIdentite, NumeroGestion, Siren, CodeGreffe) VALUES (3, N'NonInscrit', 3, '2020NI00003', '323456789', '6901'), (4, N'NonInscrit', 4, '2020NI00004', NULL, '6901'), (5, N'NonInscrit', 5, '2020NI00005', '523456789', NULL);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) VALUES (1, 1), (3, 3); INSERT INTO rcs.DossierPhysique (IdDossier, IdIdentite) VALUES (2, 2), (4, 4), (5, 5);
            SET IDENTITY_INSERT rcs.InscriptionRegistre ON; INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (1, '1', 'M', '20260105'); SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
            SET IDENTITY_INSERT rcs.Depot ON; INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot, EstSaisieSimplifiee, EstEnvoyeInpi, EstGratuit, EstSansBodacc, EstConfidentiel, EstDispenseAnnexe, EstResultatConfidentiel) VALUES (1, '1', '20260106', 'B', 0, 1, 0, 0, 0, 0, 0); SET IDENTITY_INSERT rcs.Depot OFF;
            """);

        // Les annonces du registre : le type d'annonce, l'etat, le type BODACC, l'annonce corrigee, le statut et les personnes citees.
        async Task Registre(int id, string genre, string type, int? precedente = null, string etat = "1", string statut = "B", int dossier = 1, bool surNonInscrit = false, params string[] citees)
        {
            await B.Sql(v3.Connexion, """
                INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_ANNONCE, BDCCR_ETAT_BODACC, BDCCR_TYPE_BODACC, BDCCR_COUT_BODACC, BDCCR_MONNAIE, BDCCR_ID_PREC_BOD, BDCCR_AP_SUR_NI)
                    VALUES (@id, @genre, @etat, @type, 87.5, 'EUR', @prec, @ni);
                INSERT INTO jeu.AnnonceContenuV2 (BDCRCX_ID_BDCRCX, BDCRCX_ID_BDCRC, BDCRCX_STATUT_RCS, BDCRCX_DENOMINATION_USAGE, BDCRCX_FORME_JURIDIQUE_UTI, BDCRCX_PATRONYME, BDCRCX_PRENOMS_ETAT_CIVIL, BDCRCX_ID_ADRBS_SP, BDCRCX_ID_ADRBS_EP, BDCRCX_ACTIVITE_DECLAREE,
                        BDCRCX_DESCRIPTIF, BDCRCX_ORIGINE_FONDS, BDCRCX_TYPE_ADRESSE, BDCRCX_OPPOSITIONS, BDCRCX_BODACC_CATEGORIE, BDCRCX_VARIABLE, BDCRCX_RADIATION, BDCRCX_DATE_EFFET, BDCRCX_DATE_CLOTURE, BDCRCX_CODE_GREFFE)
                    VALUES (@id, @id, @statut, 'BANC', 'SARL', 'ÉCLAIR', 'JEAN ÉLOI', 1, 1, 'commerce de détail', CASE WHEN @type = 'C0399' THEN 'La société a déposé le rapport.' WHEN @type <> 'C1' THEN 'cession du fonds' END, 'achat', 'Etablissement principal', 'au fonds vendu', CASE WHEN @type = 'C1' THEN 'DCA' ELSE 'V' END, 0, 0, '20260101', '20251231', '3801');
                INSERT INTO rcs.Action (IdDossier, IdNonInscrit, IdInscriptionRegistre, IdDepot, IdAnnonceBodacc, CodeProcessus, EtatAction, DateArrivee) VALUES (CASE WHEN @ni = 1 THEN NULL ELSE @dossier END, CASE WHEN @ni = 1 THEN @dossier END, 1, 1, @id, 'BANC', '2', '20260105');
                """, ("@id", id), ("@genre", genre), ("@etat", etat), ("@type", type), ("@prec", precedente), ("@ni", surNonInscrit), ("@statut", statut), ("@dossier", dossier));
            foreach (var (c, i) in citees.Select((c, i) => (c, i)))
            {
                var pm = c[1] == 'M';   // « type|M|SIREN » : une societe ; « type|P| » : une personne non inscrite
                var p = c.Split('|');
                await B.Sql(v3.Connexion, """
                    INSERT INTO jeu.AnnoncePersonneV2 (BDCRCXD_ID_BDCRCX, BDCRCXD_TYPE_DETAIL, BDCRCXD_ADMINISTRATION, BDCRCXD_PM, BDCRCXD_NON_INSCRIT, BDCRCXD_SIREN, BDCRCXD_CODE_GREFFE, BDCRCXD_STATUT_RCS, BDCRCXD_DENOMINATION_USAGE, BDCRCXD_PATRONYME, BDCRCXD_PRENOMS, BDCRCXD_NOM_USAGE)
                    VALUES (@x, @t, CASE WHEN @t = 'DIRI' THEN 'Gérant : DURAND Paul' END, @pm, CASE WHEN @s IS NULL THEN 1 ELSE 0 END, @s, CASE WHEN @s IS NOT NULL THEN '6901' END, CASE WHEN @s IS NOT NULL THEN CASE WHEN @pm = 1 THEN 'B' ELSE 'A' END END,
                            CASE WHEN @pm = 1 THEN 'CEDANT' END, CASE WHEN @pm = 0 THEN 'MARTIN' END, CASE WHEN @pm = 0 THEN 'Anne Lise' END, CASE WHEN @pm = 0 THEN 'PETIT' END);
                    """, ("@x", id), ("@t", p[0]), ("@pm", p[1] == "M"), ("@s", p[2].Length > 0 ? p[2] : null));
            }
        }
        // Une annonce parue, que rectificatifs et annulations designent ; une autre, encore sans parution.
        await B.Sql(v3.Connexion, """
            INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_ANNONCE, BDCCR_ETAT_BODACC, BDCCR_TYPE_BODACC, BDCCR_NUM_PARUTION, BDCCR_DATE_PUBLICITE, BDCCR_NUMERO_ANNONCE, BDCCR_NUM_BORDEREAU, BDCCR_AP_SUR_NI)
                VALUES (1, 'C', '5', 'A1', '20250012', '20250117', 345, 'X', 0), (2, 'C', '2', 'A1', NULL, NULL, NULL, 'X', 0);
            """);
        await Registre(101, "C", "A1", citees: ["DIRI|P|", "PPRO|M|423456789", "PPRO|P|", "PE|P|623456789"]);
        await Registre(102, "C", "AP", statut: "A", dossier: 4, surNonInscrit: true, citees: ["ACQ|P|"]);
        await Registre(103, "C", "B1", citees: ["PE|M|423456789"]);
        await Registre(104, "M", "A1", 1, "8", citees: ["PPRO|M|423456789"]);
        await Registre(105, "S", "A1", 1, "8", citees: ["PPRO|M|423456789"]);
        await Registre(106, "S", "B1", 1, "8", "A", 2);
        await Registre(107, "M", "C1", 1, "8");
        await Registre(108, "S", "C1", 1, "8");
        await Registre(112, "C", "C0399");
        await Registre(109, "M", "A1", 2, "8");                      // refuse : l'annonce corrigee n'a pas paru (jumeau : 104)
        await Registre(110, "M", "A1", 1, "14");                     // suspendue par le greffe : ni preparee, ni dite en erreur

        // Les procedures : le debiteur, son registre des metiers, son extension.
        async Task Judiciaire(int id, string genre, int? rcs, int? nonInscrit, string type = "J1", string? rm = null, int? precedente = null, string etat = "1", bool etablissement = true) => await B.Sql(v3.Connexion, """
            INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_ID_DSRCS, PRCLL_ID_NINSC, PRCLL_INSCRIT_REGISTRE_METIER, PRCLL_DEPARTEMENT_RM) VALUES (@id, 'PC', @rcs, @ni, CASE WHEN @rm IS NULL THEN 0 ELSE 1 END, @rm);
            INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_DATE) VALUES (@id, @id, '20260110');
            IF @etab = 1 INSERT INTO jeu.EtablissementProcedureV2 (ETBPC_ID_PRCLL, ETBPC_NUM_ORDRE, ETBPC_TYPE_ADRESSE, ETBPC_ID_ADRBS, ETBPC_ENSEIGNE, ETBPC_ACTIVITE) VALUES (@id, 1, 'SPM', 1, 'AUX LILAS', 'Vente/Pose');
            INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_ID_EVNPR, BDCCR_TYPE_ANNONCE, BDCCR_ETAT_BODACC, BDCCR_ETAT_XML, BDCCR_TYPE_BODACC, BDCCR_COUT_BODACC, BDCCR_MONNAIE, BDCCR_ID_PREC_BOD, BDCCR_DATE_ENVOI, BDCCR_IDENTIFIANT_CLIENT, BDCCR_FLUX_XML, BDCCR_AP_SUR_NI)
                VALUES (@id, @id, @genre, @etat, CASE WHEN @etat = '3' THEN '2' ELSE '1' END, @type, 0, 'EUR', @prec, '20260111', CONCAT('3801PC', @id), @jgt, 0);
            """, ("@id", id), ("@genre", genre), ("@rcs", rcs), ("@ni", nonInscrit), ("@type", type), ("@rm", rm), ("@prec", precedente), ("@etat", etat), ("@etab", etablissement),
            ("@jgt", genre == "S" ? "<jugementAnnule><famille>Jugement d'ouverture</famille><nature>Jugement d'ouverture de liquidation judiciaire</nature></jugementAnnule>"
                : "<jugement><famille>Jugement d'ouverture</famille><nature>Jugement d'ouverture de liquidation judiciaire</nature><date>2026-01-10</date><complementJugement>Jugement  prononçant la liquidation.</complementJugement></jugement>"));
        await Judiciaire(201, "C", 2, null);
        await Judiciaire(202, "C", null, 3);
        await Judiciaire(203, "C", null, 4);
        await Judiciaire(204, "C", null, 5, rm: "38");
        await Judiciaire(205, "M", 1, null, precedente: 1);
        await Judiciaire(206, "S", 1, null, precedente: 1);
        await Judiciaire(207, "C", 1, null, etat: "3");
        await Judiciaire(208, "C", 1, null, "JX");
        await Judiciaire(209, "C", 1, null, etablissement: false);   // refuse : pas d'etablissement (jumeau : 207)
        await Judiciaire(210, "C", null, 4, rm: "38");               // refuse : un artisan sans SIREN (jumeau : 204)
        // La procedure 208 est etendue le jour du jugement au dossier 2, et un autre jour au non-inscrit 3 : l'avis ne nomme que le premier.
        await B.Sql(v3.Connexion, "INSERT INTO jeu.DebiteurEtenduV2 (DBTAT_ID_PRCLL, DBTAT_ID_DSRCS, DBTAT_ID_NINSC, DBTAT_ID_RPRTR, DBTAT_ID_ADRBS, DBTAT_NUM_ORDRE, DBTAT_DATE_EXTENSION, DBTAT_INSCRIT_REGISTRE_METIER) VALUES (208, 2, NULL, 2, 1, 1, '20260110', 0), (208, NULL, 3, 3, 1, 2, '20250601', 0);");
        // Rejetee puis renvoyee par un agent : elle garde son ancien bordereau et son ancien avis ; elle est redigee de nouveau.
        await Registre(111, "C", "A1", etat: "8");
        await B.Sql(v3.Connexion, "INSERT INTO jeu.BordereauV2 (BRDRC_ID_BRDRC, BRDRC_NUMERO_BORDEREAU) VALUES (77, 'ANCIEN77'); UPDATE jeu.AnnonceV2 SET BDCCR_ID_BRDRC = 77, BDCCR_ETAT_XML = '1', BDCCR_FLUX_XML = '<annonce/>' WHERE BDCCR_ID_BDCRC = 111;");

        // Le rapport sur l'impot part seul s'il est facture (TesterArticlesCbc) ; 113, le meme sans facture, attend l'agent.
        await Registre(113, "C", "C0399");
        await B.Sql(v3.Connexion, """
            INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours, IdDossier, IdAction) SELECT 26112, 'D2600100112', 'PM BANC', 'V', 'BANC', '20260106', 0, 1, Id FROM rcs.Action WHERE IdAnnonceBodacc = 112;
            INSERT INTO fac.LigneFacture (NumeroDemande, CodeArticle, Libelle, Quantite, TauxTva, MontantTtc, MontantBodacc) VALUES ('D2600100112', '26-RIMPO', 'Rapport', 1, 20, 87.5, 87.5);
            """);
        var mercredi = new DateTime(2026, 1, 7); var lundi = new DateTime(2026, 1, 5);
        exiger((BordereauxRegistre.LimiteDuSoir("BODACC_AUTO_URGENTS", "O", mercredi), BordereauxRegistre.LimiteDuSoir("BODACC_AUTO_DCA", "QUOTIDIEN_J7", mercredi), BordereauxRegistre.LimiteDuSoir("BODACC_AUTO_DCA", "HEBDO_LUNDI", lundi)) == (mercredi, mercredi.AddDays(-7), lundi)
               && new[] { ("BODACC_AUTO_URGENTS", "N"), ("BODACC_AUTO_URGENTS", null), ("BODACC_AUTO_DCA", "NON"), ("BODACC_AUTO_DCA", "HEBDO_LUNDI"), ("BODACC_AUTO_DCA", "O") }.All(r => BordereauxRegistre.LimiteDuSoir(r.Item1, r.Item2, mercredi) is null),
            "envoi automatique : chaque soir, a J-7, le lundi ; regle absente, a non ou un autre jour : rien (BodaccAutoService.DateLimite)");

        // ce que RIG v2 ecrit
        const string Tribunal = "<numeroGreffe>3801</numeroGreffe><numeroDepartement>38</numeroDepartement><tribunal><typeTribunal>Greffe du Tribunal de Commerce</typeTribunal><nomTribunal>de Grenoble</nomTribunal></tribunal>";
        static string Rcs(string siren, string greffe, string statut, string registre = "RCS") => $"<inscriptionRCS><numeroImmatriculation><numeroIdentification>{siren}</numeroIdentification><codeRCS>{registre}</codeRCS><nomGreffeImmat>{greffe}</nomGreffeImmat><statutRCS>{statut}</statutRCS></numeroImmatriculation></inscriptionRCS>";
        const string Ni = "<inscriptionRCS><nonInscrit>N</nonInscrit></inscriptionRCS>";
        const string VoieRcs = "<numeroVoie>12 bis</numeroVoie><typeVoie>Rue</typeVoie><nomVoie>DES LILAS</nomVoie><codePostal>38000</codePostal><ville>Grenoble cedex 9</ville>";
        const string Sarl = "<formeJuridique>Société à responsabilité limitée</formeJuridique>", Tarif = "<montantTarif>87.50</montantTarif><devise>EUR</devise></facturation>";
        const string Facture = "<facturation><dateDepotAvis>2026-01-05</dateDepotAvis>" + Tarif;
        static string Parue(string ou) => $"<parutionAvisPrecedent><nomPublication>{ou}</nomPublication><numeroParution>20250012</numeroParution><dateParution>2025-01-17</dateParution><numeroAnnonce>345</numeroAnnonce></parutionAvisPrecedent>";
        const string Etablissement = "<etablissement><origineFonds>Achat</origineFonds><qualiteEtablissement>Etablissement principal</qualiteEtablissement><activite>Commerce de détail</activite><adresse>" + VoieRcs + "</adresse></etablissement>";
        const string Vente = "<acte><vente><categorieVente>Achat d'un fonds par une personne morale (insertion provisoire)</categorieVente><dateEffet>2026-01-01</dateEffet><oppositions>Au fonds vendu</oppositions><descriptif>Cession du fonds</descriptif></vente></acte>";
        var ici = Rcs("123 456 789", "Grenoble", "B");
        var cedant = "<personneMorale><denomination>CEDANT</denomination>" + Rcs("423 456 789", "LYON", "B") + "</personneMorale>";
        static string Martin(string inscription) => "<personnePhysique><nom>MARTIN</nom><prenom>Anne</prenom><prenom>Lise</prenom><nomUsage>PETIT</nomUsage>" + inscription + "</personnePhysique>";
        string Banc(string administration = "") => "<personneMorale><denomination>BANC</denomination>" + Sarl + administration + ici + "<adresseFrance>" + VoieRcs + "</adresseFrance></personneMorale>";
        static string Avis(string racine, int id, string suite) => $"<{racine}><identifiantClient>38010000000{id}</identifiantClient><dossier>{Tribunal}{suite}</{racine}>";
        const string Lieu = "<enseigne>Aux Lilas</enseigne><activite>vente,pose</activite><adresseFrance><numeroVoie>12 bis</numeroVoie><typeVoie>rue</typeVoie><nomVoie>des Lilas</nomVoie><codePostal>38000</codePostal><ville>Grenoble</ville></adresseFrance>";
        const string Prix = "<facturation><dateDepotAvis>2026-01-11</dateDepotAvis><montantTarif>0</montantTarif><devise>EUR</devise></facturation>";
        const string Jugement = "<jugement><famille>Jugement d'ouverture</famille><nature>Jugement d'ouverture de liquidation judiciaire</nature><date>2026-01-10</date><complementJugement>Jugement prononçant la liquidation.</complementJugement></jugement>";
        static string Jud(string racine, int id, string debiteur, string suite) => $"<{racine}><identifiantClient>3801PC{id}</identifiantClient><dossier>{Tribunal}{debiteur}</dossier>{suite}</{racine}>";
        var banc = "<personneMorale><denomination>BANC</denomination>" + Sarl + "<sigle>BC</sigle>" + ici + Lieu + "</personneMorale>";
        var eclair = "<personnePhysique><nom>ECLAIR</nom><prenom>Jean</prenom><prenom>Éloi</prenom><nomUsage>ECLAIR (EI)</nomUsage>" + Rcs("223 456 789", "Grenoble", "A") + Lieu + "</personnePhysique>";
        var attendus = new Dictionary<int, (string Quoi, string Xml)>
        {
            [101] = ("vente : deux vendeurs (société, non-inscrit) et un précédent exploitant", Avis("annonce", 101, Banc("<administration>Gérant : DURAND Paul</administration>") + "</dossier>" + Facture + Vente + Etablissement
                + "<precedentProprietaire>" + cedant + Martin(Ni) + "</precedentProprietaire><precedentExploitant>" + Martin(Rcs("623 456 789", "LYON", "A")) + "</precedentExploitant>")),
            [102] = ("avis préalable d'un non-inscrit, avec un second acquéreur", Avis("annonce", 102, "<personnePhysique><nom>ÉCLAIR</nom><prenom>JEAN</prenom><prenom>ÉLOI</prenom>" + Ni + "</personnePhysique>" + Martin(Ni) + "</dossier>" + Facture + Vente + Etablissement)),
            [103] = ("modification qui cite un précédent exploitant", Avis("annonce", 103, "<personneMorale><denomination>BANC</denomination>" + Sarl + ici + "<activite>Commerce de détail</activite><siegeSocial><adresseFrance>" + VoieRcs + "</adresseFrance></siegeSocial><etablissementPrincipal><adresseFrance>"
                + VoieRcs + "</adresseFrance></etablissementPrincipal></personneMorale></dossier><acte><modificationsGenerales><precedentExploitant>" + cedant + "</precedentExploitant><descriptif>Cession du fonds</descriptif><dateEffet>2026-01-01</dateEffet></modificationsGenerales></acte>" + Facture)),
            [104] = ("rectificatif d'une vente", Avis("rectificatif", 104, Banc() + "</dossier>" + Facture + Vente + Etablissement + "<precedentProprietaire>" + cedant + "</precedentProprietaire>" + Parue("BODACC A"))),
            [105] = ("annulation d'une vente", Avis("annulation", 105, "<personneMorale><denomination>BANC</denomination>" + ici + "</personneMorale></dossier>" + Facture + "<acte><vente>O</vente></acte>" + Parue("BODACC A"))),
            [106] = ("annulation d'une modification", Avis("annulation", 106, "<personnePhysique><nom>ÉCLAIR</nom><prenom>JEAN</prenom><prenom>ÉLOI</prenom>" + Rcs("223 456 789", "Grenoble", "A") + "</personnePhysique></dossier><acte><modificationsGenerales>O</modificationsGenerales></acte>" + Facture + Parue("BODACC B"))),
            [107] = ("rectificatif d'un dépôt de comptes", Avis("rectificatif", 107, ici + "<denomination>BANC</denomination>" + Sarl + "<adresseFrance>" + VoieRcs + "</adresseFrance></dossier><depot><dateCloture>2025-12-31</dateCloture><typeDepot>Comptes annuels et rapports</typeDepot></depot><facturation><dateDepotAvis>2026-01-06</dateDepotAvis>" + Tarif + Parue("BODACC C"))),
            [108] = ("annulation d'un dépôt de comptes", Avis("annulation", 108, ici + "<denomination>BANC</denomination></dossier><facturation><dateDepotAvis>2026-01-06</dateDepotAvis>" + Tarif + Parue("BODACC C"))),
            [112] = ("rapport sur l'impôt sur les bénéfices : un dépôt sans type, dans son propre bordereau", Avis("annonce", 112, ici + "<denomination>BANC</denomination>" + Sarl + "<adresseFrance>" + VoieRcs + "</adresseFrance></dossier><depot><dateCloture>2025-12-31</dateCloture><descriptif>La société a déposé le rapport.</descriptif></depot><facturation><dateDepotAvis>2026-01-06</dateDepotAvis>" + Tarif)),
            [201] = ("procédure d'un commerçant : nom d'usage « (EI) »", Jud("annonce", 201, eclair, Prix + Jugement)),
            [202] = ("procédure d'un non-inscrit immatriculé à Lyon", Jud("annonce", 202, "<personneMorale><denomination>AILLEURS</denomination>" + Sarl + Rcs("323 456 789", "Lyon", "B") + Lieu + "</personneMorale>", Prix + Jugement)),
            [203] = ("procédure d'un non-inscrit sans SIREN : non inscrit, « EI » déjà dit", Jud("annonce", 203, "<personnePhysique><nom>SANS</nom><prenom>Numero</prenom><nomUsage>EI SANS</nomUsage>" + Ni + Lieu + "</personnePhysique>", Prix + Jugement)),
            [204] = ("procédure d'un artisan", Jud("annonce", 204, "<personnePhysique><nom>ARTISAN</nom><prenom>Léa</prenom><nomUsage>DUPONT (EI)</nomUsage>" + Ni + "<inscriptionRM><numeroIdentificationRM>523 456 789</numeroIdentificationRM><codeRM>RM</codeRM><numeroDepartement>38</numeroDepartement></inscriptionRM>" + Lieu + "</personnePhysique>", Prix + Jugement)),
            [205] = ("rectificatif d'un jugement", Jud("rectificatif", 205, banc, Prix + Jugement + Parue("BODACC A"))),
            [206] = ("annulation d'un jugement", Jud("annulation", 206, "<personneMorale><denomination>BANC</denomination>" + ici + "</personneMorale>", Prix + "<jugementAnnule><famille>Jugement d'ouverture</famille><nature>Jugement d'ouverture de liquidation judiciaire</nature></jugementAnnule>" + Parue("BODACC A"))),
            [207] = ("jugement à renvoyer après un rejet", Jud("annonce", 207, banc, Prix + Jugement)),
            [208] = ("extension : le débiteur et celui du jour, pas celui d'un autre jour", Jud("annonce", 208, banc + eclair, Prix + Jugement)),
        };
        var erreurs = await PreparerAsync(v3);
        var rediges = await AvisAsync(v3);
        foreach (var (id, (quoi, attendu)) in attendus)
            exiger(rediges.TryGetValue(id, out var a) && XNode.DeepEquals(a, XElement.Parse(attendu)), quoi + (rediges.TryGetValue(id, out a) ? Ecarts(XElement.Parse(attendu), a) is { Count: > 0 } e ? " : " + string.Join(" ; ", e.Select(x => $"{x.Balise} « {x.V2} » / « {x.V3} »")) : ""
                : " : " + (erreurs.FirstOrDefault(m => m.Contains($"annonce {id} ", StringComparison.Ordinal)) ?? "absent")));
        foreach (var (id, motif) in new[] { (109, "attendre sa parution"), (209, "Pas d'établissement"), (210, "SIREN du débiteur manquant"), (113, "sans article 26-RIMPO") })
            exiger(!rediges.ContainsKey(id) && erreurs.Count(m => m.Contains($"annonce {id} ", StringComparison.Ordinal) && m.Contains(motif, StringComparison.Ordinal)) == 1, $"annonce {id} refusee et nommee au journal ({motif})");
        exiger(erreurs.Count == 4 && !rediges.ContainsKey(110) && rediges.TryGetValue(111, out var renvoyee) && renvoyee.Element("dossier") is not null,
            $"une annonce rejetee puis renvoyee est redigee de nouveau, une annonce suspendue n'est ni preparee ni dite ({erreurs.Count} lignes au journal)" + (erreurs.Count == 4 ? "" : " : " + string.Join(" | ", erreurs)));
        var etats = string.Join(",", (await B.Lignes(v3.Connexion, "SELECT BDCCR_ID_BDCRC, BDCCR_ETAT_BODACC FROM jeu.AnnonceV2 WHERE BDCCR_ID_BDCRC IN (101, 104, 109, 110, 207) ORDER BY 1")).Select(l => $"{l[0]}={l[1]}"));
        exiger(etats == "101=2,104=2,109=8,110=14,207=4", $"etats apres la preparation : envoyee (2), renvoyee apres rejet (4), refusee ou suspendue inchangee ({etats})");
        exiger((string?)await B.Scalaire(v3.Connexion, "SELECT CONCAT(BRDRC_TYPE_BODACC, BRDRC_NOMBRE) FROM jeu.BordereauV2 JOIN jeu.AnnonceV2 ON BDCCR_ID_BRDRC = BRDRC_ID_BRDRC WHERE BDCCR_ID_BDCRC = 112") == "CBC1"
               && AnnoncesBodacc.FamillesDe(G).Count(f => f == AnnoncesBodacc.Cbc) == 1 && !AnnoncesBodacc.FamillesDe("9871").Contains(AnnoncesBodacc.Cbc), "le rapport sur l'impot part seul, sous « CBC », jamais avec les depots de comptes ; la Polynesie n'en a pas");
        exiger((await PreparerAsync(v3)).Count == 4 && (await AvisAsync(v3)).Count == rediges.Count, "second soir : rien de prepare deux fois, les memes refus redits");
        await JusquAuFichierAsync(racine, v3, exiger);
    }

    /// <summary>L'accuse du transport : positif, pour chaque fichier construit. Rien n'est envoye.</summary>
    private sealed class Accuse(string commune, TimeProvider horloge) : ILecteurResultatsCft
    {
        public async Task<ResultatEnvoiCft?> LireAsync(int idFichier, CancellationToken ct)
        {
            var f = (await B.Lignes(commune, $"SELECT CodeEdi, Nom, Contenu FROM edi.FichierSortant WHERE Id = {idFichier}")).Single();
            return new(idFichier, (string)f[0]!, (string)f[1]!, Convert.ToHexString(SHA256.HashData((byte[])f[2]!)), "CFT-BANC", "BANC-" + idFichier, true, horloge.GetLocalNow().DateTime);
        }
    }

    /// <summary>Les avis rediges vont jusqu'au fichier de chaque famille, par le vrai traitement du soir ; une annonce rejetee puis renvoyee repart, une seule fois, dans un autre bordereau.</summary>
    private static async Task JusquAuFichierAsync(string racine, BaseJetable v3, Action<bool, string> exiger)
    {
        await using var commune = await BaseJetable.CreerAsync("RedactionCommune");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "" };
        await B.Sql(commune.Connexion, """
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES (@c, @c, @s, @c, @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@c", G), ("@s", serveur.DataSource), ("@b", v3.Nom));
        var sortie = Directory.CreateTempSubdirectory("RedactionSortie_").FullName;
        try
        {
            var bases = new BaseRig(commune.Connexion);
            var horloge = new Bdf.Horloge();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString), new(EnvoiAnnoncesBodacc.CleGreffes, G), new(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie)]).Build();
            var envoi = new EnvoiAnnoncesBodacc(new CatalogueGreffes(bases, configuration), bases, new JournalErreurs(bases, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), configuration,
                NullLogger<EnvoiAnnoncesBodacc>.Instance, horloge, new Accuse(commune.Connexion, horloge));
            async Task<List<(string Nom, XElement Liste)>> Soir(int jour)
            {
                var avant = Directory.GetFiles(sortie).ToHashSet();
                foreach (var (mn, charge) in new[] { (1, EnvoiAnnoncesBodacc.ChargeExtraire), (6, EnvoiAnnoncesBodacc.ChargeConstruire), (30, EnvoiAnnoncesBodacc.ChargeConfirmer) })
                {
                    horloge.Utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddDays(jour).AddHours(21).AddMinutes(mn), DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time"));
                    await envoi.TraiterAsync(new ElementFile(1, EnvoiAnnoncesBodacc.NomTraitement, G, charge, 0), default);
                }
                return [.. Directory.GetFiles(sortie).Where(f => !avant.Contains(f)).Order().Select(f => (Path.GetFileName(f)[..5], XElement.Load(new MemoryStream(B.Entrees(File.ReadAllBytes(f)).Single().Octets)).Element("listeAvis")!))];
            }
            static string Dire(List<(string Nom, XElement Liste)> fichiers) => string.Join(" ; ", fichiers.Select(f => f.Nom + " " + string.Join(",", f.Liste.Elements().GroupBy(e => e.Name.LocalName).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}"))));
            var premier = Dire(await Soir(0));
            exiger(premier == "ITCBC annonce=1 ; ITDPC annulation=1,rectificatif=1 ; ITPCL annonce=6,annulation=1,rectificatif=1 ; ITRCI annonce=3,annulation=1,rectificatif=1 ; ITRCM annonce=1,annulation=1", $"un fichier par famille, avec annonces, rectificatifs et annulations ({premier})");
            exiger((int)(await B.Scalaire(v3.Connexion, "SELECT COUNT(*) FROM jeu.BordereauV2 WHERE BRDRC_ETAT_XML = '3'"))! == 6 && Dire(await Soir(1)) == "", "accuse recu : les six bordereaux sont clos ; le lendemain, rien ne repart");
            // Ce que fait un rejet de la DILA (BodaccRetours.cs), puis « Renvoyer » (EcrivainCorrectionFormalite.cs).
            await B.Sql(v3.Connexion, "UPDATE jeu.AnnonceV2 SET BDCCR_ETAT_BODACC = '9', BDCCR_NUM_BORDEREAU = NULL, BDCCR_IDENTIFIANT_REEMISSION = 'DILA-7' WHERE BDCCR_ID_BDCRC = 101;");
            exiger(Dire(await Soir(2)) == "", "rejetee, l'annonce attend la decision de l'agent");
            await B.Sql(v3.Connexion, "UPDATE jeu.AnnonceV2 SET BDCCR_ETAT_BODACC = '8' WHERE BDCCR_ID_BDCRC = 101;");
            var second = await Soir(3);
            exiger(Dire(second) == "ITRCI annonce=1" && (string?)second[0].Liste.Element("annonce")!.Element("identifiantClient") == "38010000000101" && (string?)second[0].Liste.Element("annonce")!.Element("identifiantReemission") == "DILA-7" && Dire(await Soir(4)) == "",
                $"renvoyee par l'agent, elle repart seule, avec le numero de reemission du partenaire, et une seule fois ({Dire(second)})");
            var journal = string.Join(" | ", (await B.Lignes(commune.Connexion, "SELECT DISTINCT LEFT(Message, 200) FROM soc.ErreurTechnique WHERE Message NOT LIKE '%annonce 109 %' AND Message NOT LIKE '%annonce 209 %' AND Message NOT LIKE '%annonce 210 %' AND Message NOT LIKE '%annonce 113 %'")).Select(l => l[0]));
            exiger(journal.Length == 0, "aucune autre erreur au journal" + (journal.Length == 0 ? "" : " : " + journal));
        }
        finally { try { Directory.Delete(sortie, true); } catch (IOException) { } }
    }

    // ------------------------------------------------------------------------------------------------------------------ 2. les vraies annonces

    private sealed record Ecart(string Balise, string V2, string V3);

    /// <summary>Ce qui differe entre deux avis : balise par balise, dans l'ordre du document.</summary>
    private static List<Ecart> Ecarts(XElement v2, XElement v3)
    {
        static List<(string Balise, string Valeur)> Feuilles(XElement e) => [.. e.DescendantsAndSelf().Where(x => !x.HasElements).Select(x => (string.Join("/", x.AncestorsAndSelf().Reverse().Skip(1).Select(a => a.Name.LocalName)), x.Value))];
        var (a, b) = (Feuilles(v2), Feuilles(v3));
        List<Ecart> ecarts = v2.Name == v3.Name ? [] : [new("(racine)", v2.Name.LocalName, v3.Name.LocalName)];
        foreach (var balise in a.Concat(b).Select(x => x.Balise).Distinct())
        {
            var (x, y) = (string.Join(" + ", a.Where(l => l.Balise == balise).Select(l => l.Valeur)), string.Join(" + ", b.Where(l => l.Balise == balise).Select(l => l.Valeur)));
            if (x != y && a.Where(l => l.Balise == balise).Select(l => l.Valeur).Order().SequenceEqual(b.Where(l => l.Balise == balise).Select(l => l.Valeur).Order())) ecarts.Add(new(balise + " (memes valeurs, autre ordre)", x, y));
            else if (x != y || a.Count(l => l.Balise == balise) != b.Count(l => l.Balise == balise)) ecarts.Add(new(balise, x, y));
        }
        if (ecarts.Count == 0 && !XNode.DeepEquals(v2, v3)) ecarts.Add(new("(ordre)", "", ""));
        return ecarts;
    }

    private static async Task ReellesAsync(string racine, int taille, Action<bool, string> exiger)
    {
        // Les familles : les trois du lot, puis tout le reste. Une annonce est de la premiere qui la prend.
        // Hors du compte : un jugement supprime depuis (son annonce n'a plus d'evenement, EvenementProcedure.Delete).
        const string Depuis = "b.BDCCR_DATE_ENVOI >= '20250101' AND b.BDCCR_ID_BRDRC IS NOT NULL", Hors = "(b.BDCCR_ID_EVNPR IS NULL AND b.BDCCR_TYPE_BODACC LIKE 'P%')";
        Console.WriteLine($"    hors du compte : {await B.Scalaire(Dev, $"SELECT COUNT(*) FROM BODACC AS b WHERE {Depuis} AND b.BDCCR_ID_EVNPR IS NULL AND b.BDCCR_TYPE_BODACC LIKE 'P%'")} jugement(s) supprime(s) depuis");
        const string Morale = "EXISTS (SELECT 1 FROM EVENEMENT_PROCEDURE JOIN PROCEDURE_COLLECTIVE ON PRCLL_ID_PRCLL = EVNPR_ID_PRCLL JOIN INSCRIT_PM ON INSPM_ID_DSRCS = PRCLL_ID_DSRCS WHERE EVNPR_ID_EVNPR = b.BDCCR_ID_EVNPR AND PRCLL_ID_NINSC IS NULL AND PRCLL_INSCRIT_REGISTRE_METIER = 0)";
        const string Cite = "EXISTS (SELECT 1 FROM BODACC_RCS_XML JOIN BODACC_RCS_XML_DET ON BDCRCXD_ID_BDCRCX = BDCRCX_ID_BDCRCX WHERE BDCRCX_ID_BDCRC = b.BDCCR_ID_BDCRC AND BDCRCXD_TYPE_DETAIL <> 'DIRI')";
        var familles = new Dictionary<string, List<int>>();
        var prises = new HashSet<int>();
        foreach (var (nom, filtre) in new[]
        {
            ("rapports sur l'impot sur les benefices (CBC)", "b.BDCCR_TYPE_BODACC = 'C0399'"),
            ("rectificatifs et annulations", "b.BDCCR_TYPE_ANNONCE IN ('M', 'S')"),
            ("ventes et modifications qui citent quelqu'un", $"b.BDCCR_ID_EVNPR IS NULL AND {Cite}"),
            ("procedures d'un debiteur autre qu'une societe immatriculee", $"b.BDCCR_ID_EVNPR IS NOT NULL AND NOT {Morale}"),
            ("autres procedures", "b.BDCCR_ID_EVNPR IS NOT NULL"),
            ("autres annonces du registre", "b.BDCCR_ID_EVNPR IS NULL"),
        })
        {
            var ids = (await B.Lignes(Dev, $"SELECT b.BDCCR_ID_BDCRC FROM BODACC AS b WHERE {Depuis} AND NOT {Hors} AND {filtre} ORDER BY {Bdf.AuSort("b.BDCCR_ID_BDCRC")}")).Select(l => (int)l[0]!).Where(id => !prises.Contains(id)).ToList();
            if (taille > 0) ids = [.. ids.Take(taille)];
            familles[nom] = ids;
            prises.UnionWith(ids);
        }

        await using var v3 = await BaseAsync(racine, Dev, "RedactionReelle");
        // Les identifiants, tels quels ou par la date quand tout est joue : une liste de 55 000 numeros ne tient pas dans une requete.
        var choisies = taille > 0 ? $"SELECT CONVERT(int, value) FROM STRING_SPLIT('{string.Join(",", prises)}', ',')" : $"SELECT b.BDCCR_ID_BDCRC FROM BODACC AS b WHERE {Depuis} AND NOT {Hors}";
        var attendus = await CopierAnnoncesAsync(v3, choisies);
        await B.Sql(v3.Connexion, "CREATE TABLE dbo.Choisies (Id int PRIMARY KEY);");
        foreach (var lot in prises.Chunk(1000)) await B.Sql(v3.Connexion, $"INSERT INTO dbo.Choisies VALUES {string.Join(",", lot.Select(i => $"({i})"))};");
        await B.Sql(v3.Connexion, """
            UPDATE jeu.AnnonceV2 SET BDCCR_ETAT_BODACC = '5', BDCCR_NUM_BORDEREAU = 'BANC' WHERE BDCCR_ID_BDCRC NOT IN (SELECT Id FROM dbo.Choisies);
            UPDATE jeu.AnnonceV2 SET BDCCR_NUM_BORDEREAU = NULL, BDCCR_ID_BRDRC = NULL, BDCCR_ETAT_BODACC = CASE WHEN BDCCR_ID_EVNPR IS NULL AND BDCCR_TYPE_ANNONCE <> 'C' THEN '8' ELSE '1' END,
                BDCCR_ETAT_XML = CASE WHEN BDCCR_ID_EVNPR IS NULL THEN NULL ELSE '1' END, BDCCR_FLUX_XML = CASE WHEN BDCCR_ID_EVNPR IS NULL THEN NULL ELSE BDCCR_FLUX_XML END WHERE BDCCR_ID_BDCRC IN (SELECT Id FROM dbo.Choisies);
            """);

        // Un rapport CBC ne part que si sa demande facture l'article 26-RIMPO ou 836 (TesterArticlesCbc) : leurs vraies demandes et leurs vraies lignes de facture suivent. Celui dont la demande
        // ne facture ni l'un ni l'autre est refuse, et lui seul.
        var demandesCbc = await B.Lignes(Dev, $"SELECT DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_CODE_PROSS, ACTRC_ID_BDCRC FROM DEMANDE JOIN ACTION_RCS ON ACTRC_ID_ACTRC = DMND_ID_ACTRC WHERE ACTRC_ID_BDCRC IN ({string.Join(",", familles.First().Value.Append(0))})");
        var factures = new HashSet<int>();
        foreach (var d in demandesCbc)
        {
            await B.Sql(v3.Connexion, "INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours, IdDossier, IdAction) SELECT @i, @n, 'CBC', 'V', @f, '20260101', 0, IdDossier, Id FROM rcs.Action WHERE IdAnnonceBodacc = @b",
                ("@i", d[0]), ("@n", d[1]), ("@f", d[2]), ("@b", d[3]));
            foreach (var l in await B.Lignes(Dev, $"SELECT RTRIM(ARTUT_CODE_ARTICLE), ARTUT_MONTANT_TTC, ARTUT_MONTANT_BODACC FROM ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = '{d[1]}'"))
            {
                await B.Sql(v3.Connexion, "INSERT INTO fac.LigneFacture (NumeroDemande, CodeArticle, Libelle, Quantite, TauxTva, MontantTtc, MontantBodacc) VALUES (@n, @a, 'CBC', 1, 20, @t, @m)", ("@n", d[1]), ("@a", l[0]), ("@t", l[1]), ("@m", l[2]));
                if (l[0] is "26-RIMPO" or "836") factures.Add((int)d[3]!);
            }
        }
        var aRefuser = familles.First().Value.Where(id => !factures.Contains(id)).Order().ToList();
        familles.First().Value.RemoveAll(aRefuser.Contains);

        var debut = DateTime.Now;
        var erreurs = await PreparerAsync(v3);
        var rediges = await AvisAsync(v3);
        Console.WriteLine($"    {prises.Count} vraies annonces envoyees depuis 2025 preparees en {(DateTime.Now - debut).TotalSeconds:0} s, {erreurs.Count} ligne(s) au journal");
        var refus = erreurs.Select(e => (Id: Regex.Match(e, @"annonce (\d+) : ") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0, Motif: e)).Where(e => e.Id > 0).ToDictionary(e => e.Id, e => e.Motif[(e.Motif.IndexOf(" : ", StringComparison.Ordinal) + 3)..]);
        var detail = Environment.GetEnvironmentVariable("RIGV3_REDACTION_DETAIL") is { Length: > 0 } ou ? new StringBuilder() : null;
        // Quelques annonces de 2026 ont ete ecrites par la base de dev elle-meme, sous son greffe d'essai 9995 : ici le greffe est 3801, son en-tete ne se compare pas.
        var essais = attendus.Values.Where(a => (string?)a.Element("dossier")?.Element("numeroGreffe") == "9995").ToList();
        foreach (var a in essais.Concat(attendus.Where(a => essais.Contains(a.Value)).Select(a => rediges.GetValueOrDefault(a.Key)!)).Where(a => a is not null).ToList())
            {
                foreach (var balise in new[] { "numeroGreffe", "numeroDepartement", "tribunal" }) a.Element("dossier")!.Element(balise)?.Remove();
                a.Descendants("nomGreffeImmat").Where(e => e.Value is "." or "Ville Amitel Dev").Remove();   // le nom de ce greffe d'essai a change
            }
        if (essais.Count > 0) Console.WriteLine($"    {essais.Count} annonces ecrites sous le greffe d'essai 9995 : comparees sans l'en-tete du greffe");
        foreach (var (nom, ids) in familles)
        {
            var (identiques, ecarts, refusees) = (0, new List<(int Id, List<Ecart> Ecarts)>(), new List<int>());
            foreach (var id in ids)
                if (!rediges.TryGetValue(id, out var v3Avis)) refusees.Add(id);
                else if (!attendus.TryGetValue(id, out var v2Avis)) ecarts.Add((id, [new("(avis absent du bordereau de RIG v2)", "", "")]));
                else if (Ecarts(v2Avis, v3Avis) is { Count: > 0 } e) ecarts.Add((id, e));
                else identiques++;
            Console.WriteLine($"    {nom} : {ids.Count} annonces, {identiques} identiques, {ecarts.Count} differentes, {refusees.Count} refusees");
            foreach (var g in refusees.GroupBy(id => Regex.Replace(refus.GetValueOrDefault(id, "ni redigee ni refusee"), @"'[^']*'|\d+", "#")).OrderByDescending(g => g.Count()).Take(12)) Console.WriteLine($"        refus, {g.Count()} fois (dont {g.First()}) : {(g.Key.Length > 220 ? g.Key[..220] : g.Key)}");
            foreach (var g in ecarts.GroupBy(e => string.Join(" + ", e.Ecarts.Select(x => x.Balise))).OrderByDescending(g => g.Count()).Take(25)) Console.WriteLine($"        ecart, {g.Count()} fois (dont {g.First().Id}) : {g.Key}");
            foreach (var (id, e) in ecarts) detail?.AppendLine(CultureInfo.InvariantCulture, $"{nom}\t{id}\t{string.Join(" | ", e.Select(x => { var i = Math.Max(0, x.V2.Zip(x.V3).TakeWhile(p => p.First == p.Second).Count() - 15); return $"{x.Balise} : V2 « {x.V2[i..Math.Min(x.V2.Length, i + 70)]} » V3 « {x.V3[i..Math.Min(x.V3.Length, i + 70)]} »"; }))}");
            foreach (var id in refusees) detail?.AppendLine(CultureInfo.InvariantCulture, $"{nom}\t{id}\tREFUS {refus.GetValueOrDefault(id)}");
            var tirage = ids.Take(25).ToList();
            var bons = tirage.Count(id => rediges.ContainsKey(id) && ecarts.All(e => e.Id != id));
            exiger((tirage.Count >= 20 || tirage.Count == ids.Count && tirage.Count > 0) && bons * 10 >= tirage.Count * 9, $"{nom} : {bons} identiques sur {tirage.Count} tirees au sort{(bons == tirage.Count ? "" : " ; les autres : " + string.Join(", ", tirage.Where(id => !rediges.ContainsKey(id) || ecarts.Any(e => e.Id == id))))}");
        }
        if (detail is not null) await File.WriteAllTextAsync(Environment.GetEnvironmentVariable("RIGV3_REDACTION_DETAIL")!, detail.ToString());
        exiger(refus.Keys.Order().SequenceEqual(aRefuser) && aRefuser.All(id => refus[id].Contains("incohérence de facturation", StringComparison.Ordinal)),
            $"{refus.Count} annonce(s) refusee(s) sur {prises.Count} : les rapports CBC que leur demande ne facture pas, et eux seuls ({string.Join(", ", refus.Keys.Order())} ; attendu {string.Join(", ", aRefuser)})");
    }

    /// <summary>Copie dans <paramref name="v3"/> les annonces que <paramref name="choisies"/> rend (une requete d'identifiants), et tout ce que leur avis cite ; rend l'avis que RIG v2 a garde de chacune.</summary>
    private static async Task<Dictionary<int, XElement>> CopierAnnoncesAsync(BaseJetable v3, string choisies)
    {
        // L'annonce qu'une autre corrige a perdu son action : la nouvelle l'a prise (ULT_G0BODREC.cls). Le jour de son envoi, elle l'avait encore : on la lui rend.
        var suivantes = $"SELECT s.BDCCR_ID_BDCRC FROM BODACC AS s WHERE s.BDCCR_ID_PREC_BOD IN ({choisies})";
        var actions = $"ACTRC_ID_BDCRC IN ({choisies}) OR ACTRC_ID_BDCRC IN ({suivantes})";
        var procedures = $"SELECT EVNPR_ID_PRCLL FROM EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN (SELECT BDCCR_ID_EVNPR FROM BODACC WHERE BDCCR_ID_BDCRC IN ({choisies}))";
        var dossiers = $"SELECT ACTRC_ID_DSRCS FROM ACTION_RCS WHERE {actions} UNION SELECT PRCLL_ID_DSRCS FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN ({procedures}) UNION SELECT DBTAT_ID_DSRCS FROM DEBITEUR_AUTRE WHERE DBTAT_ID_PRCLL IN ({procedures})";
        var nonInscrits = $"SELECT ACTRC_ID_NINSC FROM ACTION_RCS WHERE {actions} UNION SELECT PRCLL_ID_NINSC FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN ({procedures}) UNION SELECT DBTAT_ID_NINSC FROM DEBITEUR_AUTRE WHERE DBTAT_ID_PRCLL IN ({procedures})";
        foreach (var (table, filtre) in new[]
        {
            ("PAYS", "1 = 1"), ("TYPE_VOIE", "1 = 1"), ("COMMUNE", "1 = 1"), ("TYPE_GREFFE", "1 = 1"), ("CODE_GREFFE", "1 = 1"), ("FORME_JURIDIQUE_UTI", "1 = 1"), ("CIVILITE", "1 = 1"),
            ("TYPE_BODACC", "1 = 1"), ("BODACC_CATEGORIE", "1 = 1"), ("JURIDICTION_EXTERIEURE", "1 = 1"),
            ("BODACC", $"BDCCR_ID_BDCRC IN ({choisies}) OR BDCCR_ID_BDCRC IN (SELECT BDCCR_ID_PREC_BOD FROM BODACC WHERE BDCCR_ID_BDCRC IN ({choisies})) OR BDCCR_ID_BDCRC IN ({suivantes})"),
            ("BODACC_RCS_XML", $"BDCRCX_ID_BDCRC IN ({choisies})"), ("BODACC_RCS_XML_DET", $"BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC IN ({choisies}))"),
            ("NON_INSCRIT", $"NINSC_ID_NINSC IN ({nonInscrits})"),   // avant sa procedure : le jeu la refuse sans lui
            ("EVENEMENT_PROCEDURE", $"EVNPR_ID_EVNPR IN (SELECT BDCCR_ID_EVNPR FROM BODACC WHERE BDCCR_ID_BDCRC IN ({choisies}))"), ("PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL IN ({procedures})"),
            ("DEBITEUR_AUTRE", $"DBTAT_ID_PRCLL IN ({procedures})"), ("ETABLISSEMENT_PC", $"ETBPC_ID_PRCLL IN ({procedures})"),
            ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})"),
            ("INSCRIPTION_RCS", $"INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM ACTION_RCS WHERE {actions})"), ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM ACTION_RCS WHERE {actions})"),
            ("ACTION_RCS", actions), ("AFFECTATION_PATRIMOINE", $"AFFPA_ID_DSRCS IN ({dossiers})"),
        })
            await Bdf.CopierAsync(Dev, null, v3.Connexion, table, filtre);
        await B.CopierSelection(Dev, v3.Connexion, "rcs.Adresse", $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, ADRBS_NOM_VOIE NomVoie, ADRBS_TYPE_VOIE TypeVoie, ADRBS_LOCALITE_POSTALE Localite, ADRBS_CODE_POSTAL CodePostal, ADRBS_PAYS Pays,
                ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse, ADRBS_BOITE_POSTALE BoitePostale, ADRBS_CEDEX Cedex, CONVERT(bit, 0) EstInconnue FROM ADRESSE_BASE
            WHERE ADRBS_ID_ADRBS IN (SELECT BDCRCX_ID_ADRBS_SP FROM BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC IN ({choisies}) UNION SELECT BDCRCX_ID_ADRBS_EP FROM BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC IN ({choisies})
                UNION SELECT ETBPC_ID_ADRBS FROM ETABLISSEMENT_PC WHERE ETBPC_ID_PRCLL IN ({procedures}))
            """);

        // L'avis que RIG v2 a garde, puis la veille de l'envoi : plus d'avis, plus de bordereau.
        var attendus = new Dictionary<int, XElement>();
        foreach (var l in await B.Lignes(Dev, $"SELECT BDCCR_ID_BDCRC, BDCCR_FLUX_XML FROM BODACC WHERE BDCCR_ID_EVNPR IS NULL AND BDCCR_ID_BDCRC IN ({choisies})")) attendus[(int)l[0]!] = XElement.Parse((string)l[1]!);
        var judiciaires = (await B.Lignes(Dev, $"SELECT BDCCR_IDENTIFIANT_CLIENT, BDCCR_ID_BDCRC, BDCCR_ID_BRDRC FROM BODACC WHERE BDCCR_ID_EVNPR IS NOT NULL AND BDCCR_ID_BDCRC IN ({choisies})")).ToLookup(l => (int)l[2]!);
        foreach (var bordereau in judiciaires)
            foreach (var avis in XElement.Parse("<x>" + await B.Scalaire(Dev, $"SELECT BRDRC_DONNEES_XML FROM BORDEREAU WHERE BRDRC_ID_BRDRC = {bordereau.Key}") + "</x>").Descendants("identifiantClient"))
                if (bordereau.FirstOrDefault(l => (string)l[0]! == avis.Value.Trim()) is { } l) attendus[(int)l[1]!] = avis.Parent!;
        var perdues = await B.Lignes(v3.Connexion, "SELECT b.BDCCR_ID_BDCRC, s.BDCCR_ID_BDCRC FROM jeu.AnnonceV2 AS b JOIN jeu.AnnonceV2 AS s ON s.BDCCR_ID_PREC_BOD = b.BDCCR_ID_BDCRC WHERE b.BDCCR_ID_EVNPR IS NULL AND NOT EXISTS (SELECT 1 FROM rcs.Action WHERE IdAnnonceBodacc = b.BDCCR_ID_BDCRC)");
        // La derniere d'abord : l'annonce corrigee deux fois reprend l'action que sa correction vient de reprendre.
        foreach (var l in perdues.OrderByDescending(l => (int)l[1]!)) await B.Sql(v3.Connexion, "INSERT INTO rcs.Action (IdDossier, IdNonInscrit, IdInscriptionRegistre, IdDepot, IdAnnonceBodacc, DateArrivee, CodeProcessus, EtatAction) SELECT TOP (1) IdDossier, IdNonInscrit, IdInscriptionRegistre, IdDepot, @b, DateArrivee, CodeProcessus, EtatAction FROM rcs.Action WHERE IdAnnonceBodacc = @s", ("@b", l[0]), ("@s", l[1]));
        // Le SIREN d'un non-inscrit qui n'en a pas est celui de sa fiche ENTREPRISE, que l'import range dans son identite.
        foreach (var l in await B.Lignes(Dev, $"SELECT NINSC_ID_NINSC, ENTRP_SIREN FROM NON_INSCRIT JOIN ENTREPRISE ON ENTRP_ID_RPRTR = NINSC_ID_RPRTR WHERE NINSC_NUM_SIREN IS NULL AND ENTRP_SIREN IS NOT NULL AND NINSC_ID_NINSC IN ({nonInscrits})"))
            await B.Sql(v3.Connexion, "UPDATE i SET SirenDeclare = @s FROM rcs.Identite AS i JOIN rcs.Dossier AS d ON d.IdIdentite = i.Id WHERE d.NumeroNonInscrit = @i", ("@s", l[1]), ("@i", l[0]));
        await B.Sql(v3.Connexion, "CREATE INDEX IX_BancAction ON rcs.Action (IdAnnonceBodacc);");
        return attendus;
    }
}

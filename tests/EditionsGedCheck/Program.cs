using RigV3.Bancs;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EnvoiDocuments;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using static EditionsMoteurCheck.MaquetteBanc;

// ============================================================ LE BANC DE LA GED DU GREFFE (lot 15 du plan-78e3a1ea, 21/12/2026)
// SED-009 (ranger chaque document produit ou recu dans la GED du greffe et le retrouver), SED-010 (classer, lier et diffuser les documents
// d'une affaire judiciaire), SED-011 (controler que les documents ranges sont presents et lisibles), R\carnet\socle-editions.json. Un controle
// par critere, qui cite son id ; la numerotation des criteres est celle du compte rendu du lot (le carnet n'est pas sur ce poste) : a recaler
// sur le carnet (docs/reconstruction/editions-ged.md).
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si la GED etait fausse :
//   - un document PRODUIT PAR LE MOTEUR COMMUN (lot 1) pour une procedure collective : non range, range sans son affaire ou sans son empreinte,
//     ou absent de la GED judiciaire, il manque aux controles SED-009 CA01-CA02 et SED-010 CA01 ;
//   - les restes de RIG v2 : une edition dont l'archive a change apres son rangement (ALTERE -- CONTRE-EPREUVE du lot : le controle rendu rouge en
//     retirant la comparaison d'empreinte), une reference sans fichier (ABSENT), une archive partie dans VidiGED (VIDIGED), un « PDF » qui n'en
//     est pas un (ILLISIBLE), un index judiciaire sans copie et un avec copie ;
//   - une PC et sa PC jointe, une instance d'une autre affaire, une prevention sans prevention jointe : la decision hors affaire liee a tort ;
//   - un document deja lie a la decision : le rang du document lie, puis la renumerotation quand l'autre est delie ;
//   - l'agent sans les fonctions de RIG v2 : agirait sans droit.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 970 000 et plus.
var echecs = new List<string>();
var reussis = 0;
void Exiger(bool ok, string quoi)
{
    if (ok) { reussis++; Console.WriteLine("  ok     " + quoi); }
    else { echecs.Add(quoi); Console.WriteLine("  ECHEC  " + quoi); }
}

try { await Banc.JouerAsync(Exiger); }
catch (Exception e)
{
    echecs.Add("exception : " + e);
    Console.WriteLine(e);
}
Console.WriteLine();
Console.WriteLine($"EditionsGedCheck : {reussis} controle(s) passe(s), {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static class Banc
{
    private const string Greffe = "9386", Agent = "banc.ged", Lecteur = "banc.ged.lecteur", Judiciaire = "banc.ged.judiciaire";
    private const int Pc = 3970101, PcJointe = 3970102, PcAutre = 3970103, Prevention = 3970401, Dossier = 3970501, Entreprise = 3970601;
    private const int Instance = 3970201, InstanceJointe = 3970202, InstanceAutre = 3970203;
    private const int Decision = 3970301, DecisionJointe = 3970302, DecisionAutre = 3970303;
    private const string NumeroPc = "2026PC0001", NumeroGestion = "2021B09701", Role = "2026J00001";
    private static readonly Guid DossierVidiged = Guid.Parse("39700000-0000-4000-8000-0000000000d0");
    private static readonly Guid GuidSansCopie = Guid.Parse("39700000-0000-4000-8000-0000000000a1");
    private static readonly Guid GuidAvecCopie = Guid.Parse("39700000-0000-4000-8000-0000000000a2");
    private static readonly Guid GuidDepot = Guid.Parse("39700000-0000-4000-8000-0000000000a3");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Bases(BaseJetable Commune, BaseJetable Greffe) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Greffe.DisposeAsync();
            await Commune.DisposeAsync();
        }
    }

    private static async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<string> Valeur(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }

    private static async Task<byte[]?> Octets(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync() as byte[];
    }

    private static byte[] Zip(string nom, byte[] contenu)
    {
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        using (var e = z.CreateEntry(nom).Open()) e.Write(contenu);
        return m.ToArray();
    }

    private static byte[] Dezipper(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        using var flux = zip.Entries.First(e => e.Name.Length > 0).Open();
        using var copie = new MemoryStream();
        flux.CopyTo(copie);
        return copie.ToArray();
    }

    private static string RacineDepot() => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));

    /// <summary>Une image PNG d'un pixel (la signature d'un vrai PNG).</summary>
    private static byte[] Png() => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");

    /// <summary>Les deux bases, le greffe au catalogue, ses agents (toutes les fonctions de la GED, ou aucune) et les tables V2, aux types de RIG v2.</summary>
    private static async Task<Bases> PreparerAsync(string racine)
    {
        var commune = await BaseJetable.CreerAsync("EdGedCommune");
        var greffe = await BaseJetable.CreerAsync("EdGedGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(greffe.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'GED', N'GED');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_GED', 'Banc de la GED'), ('BANC_GED_LECTURE', 'Banc : sans fonction de la GED'),
                ('BANC_GED_JUD', 'Banc : la GED judiciaire seule');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0
            FROM (VALUES (@a, 'Ged', 'BGED'), (@l, 'Lecteur', 'BGLE'), (@j, 'Judiciaire', 'BGJU')) v (Compte, Prenom, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE CompteWindows WHEN @a THEN 'BANC_GED' WHEN @j THEN 'BANC_GED_JUD' ELSE 'BANC_GED_LECTURE' END FROM soc.Compte;
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
            SELECT v.Code, v.Libelle, 'DLL' FROM (VALUES ('POOL_EDIT', 'Pool d''édition lot 2'), ('GEDMOD', 'Modifier un document GED'),
                ('GED_LIER_DJ', 'Lier un document à une décision'), ('GEDJUD_EDITION', 'Envoyer des documents GED'),
                ('PROC_CONTROLE_VIDIGED', 'Contrôle VidiGED'), ('GEDJUD', 'GED judiciaire')) v (Code, Libelle)
            WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
            INSERT INTO soc.RoleFonction (Role, Fonction)
            SELECT 'BANC_GED', v.Code FROM (VALUES ('POOL_EDIT'), ('GEDMOD'), ('GED_LIER_DJ'), ('GEDJUD_EDITION'), ('PROC_CONTROLE_VIDIGED')) v (Code)
            UNION ALL SELECT 'BANC_GED_JUD', 'GEDJUD';
            """, ("@g", Greffe), ("@a", Agent), ("@l", Lecteur), ("@j", Judiciaire));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc de la GED"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        await LiensDuJeu.PoserAsync(greffe.Connexion, () => Executer(greffe.Connexion, """
            -- La GED de RIG v2, colonnes et nullites de RIG_DEV (lues le 21/12/2026) : GDRG_VIDIGED_X NOT NULL sans defaut.
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3970001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(40) NOT NULL,
                GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(160) NULL, GDRG_REFERENCE varchar(200) NULL,
                GDRG_LOGIN_NT_ARCHIVAGE varchar(35) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_VIDIGED_X int NOT NULL,
                GDRG_GUID_VIDIGED uniqueidentifier NULL, GDRG_BASE_VIDIGED varchar(50) NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_NB_PAGE int NULL);
            CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL PRIMARY KEY, MQTT_LIBELLE varchar(100) NULL, MQTT_NUM_DOCUMENT_DOCX varchar(50) NULL);
            CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(255) NULL, PRMED_NOM_MAJ varchar(255) NULL, PRMED_DE_NOM_MIN varchar(255) NULL,
                PRMED_DE_NOM_MAJ varchar(255) NULL, PRMED_VILLE_MIN varchar(255) NULL, PRMED_VILLE_MAJ varchar(255) NULL, PRMED_DE_VILLE_MIN varchar(255) NULL,
                PRMED_DE_VILLE_MAJ varchar(255) NULL, PRMED_ABREGE_MIN varchar(255) NULL, PRMED_ABREGE_MAJ varchar(255) NULL, PRMED_ADRESSE_MIN varchar(255) NULL,
                PRMED_ADRESSE_MAJ varchar(255) NULL, PRMED_ADRESSE_ENTETE1 varchar(255) NULL, PRMED_ADRESSE_ENTETE2 varchar(255) NULL,
                PRMED_TELEPHONE varchar(255) NULL, PRMED_TELECOPIE varchar(255) NULL, PRMED_ADRESSE_TRIBUNAL varchar(255) NULL);
            CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL,
                R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL);
            CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NULL,
                R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NULL);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_CODE_PROSS varchar(20) NULL,
                DMND_ID_DSRCS int NULL, DMND_NUM_INDICATIF varchar(14) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3970701, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
                DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL,
                DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL, DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL,
                DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_PAPIER varchar(50) NULL, DMNED_NUM_GROUPE varchar(40) NULL, DMNED_NUM_ORDRE_GROUPE int NULL,
                DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_ID_INFDS int NULL, DMNED_DATE_CREATION datetime NULL,
                DMNED_UTILISATEUR varchar(50) NULL, DMNED_ENVOI_AU_COFFRE bit NULL, DMNED_ENVOI_PAR_MAIL bit NULL, DMNED_EMAIL_TYPE varchar(40) NULL,
                DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(max) NULL, DMNED_EMAIL_SUJET varchar(200) NULL, DMNED_EMAIL_CORPS varchar(4000) NULL,
                DMNED_ID_EMAIL_ENVOYE int NULL, DMNED_MODE_ENVOI int NULL, DMNED_NOM_COFFRE_FORT varchar(255) NULL, DMNED_CODE_CFECP varchar(20) NULL,
                DMNED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL, DMNED_TYPE_DOCUMENT varchar(10) NULL, DMNED_NUM_LRAR varchar(50) NULL,
                DMNED_TYPE_DESTINATAIRE varchar(20) NULL, DMNED_MAIL_ENVOYE_VALIDATION bit NULL, DMNED_LIBELLE_SOURCE varchar(100) NULL,
                DMNED_PARAMETRAGE_COPIE_CONFORME varchar(50) NULL, DMNED_ID_DMNED_REEDITEE int NULL, DMNED_INTERLOCUTEUR varchar(50) NULL, DMNED_ETAT_EMISSION varchar(5) NULL, DMNED_MEDIA varchar(10) NULL);
            CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int NOT NULL PRIMARY KEY, INFDS_ID_ADRBS int NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(3970801, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NULL,
                DMEEE_TYPE varchar(40) NULL, DMEEE_SUJET varchar(200) NULL, DMEEE_CORPS varchar(4000) NULL, DMEEE_FROM varchar(200) NULL,
                DMEEE_COPY_TO varchar(max) NULL, DMEEE_CORPS_HTML bit NOT NULL, DMEEE_TO varchar(max) NULL, DMEEE_DATE_CREATION datetime NOT NULL,
                DMEEE_DATE_ENVOI datetime NULL, DMEEE_ERREUR varchar(1000) NULL, DMEEE_RETRY int NULL, DMEEE_DATE_RETRY datetime NULL,
                DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL, DMEEE_DATE_ANNULATION datetime NULL, DMEEE_AUTEUR_ANNULATION varchar(50) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL_RETRY (DMEER_ID_DMEER int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMEER_ID_DMEEE int NOT NULL,
                DMEER_DATE_ENVOI datetime NULL, DMEER_EMAIL varchar(128) NULL, DMEER_ERREUR varchar(max) NULL, DMEER_DATE_CREATION datetime NULL,
                DMEER_IS_A_RENVOYER bit NOT NULL);
            -- Les affaires judiciaires et leurs decisions (les colonnes que la GED lit).
            CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_NUM_PC varchar(11) NULL, PRCLL_ID_PRCLL_PC_JOINTE int NULL);
            CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_NUM_PRV varchar(11) NULL, PREVE_ID_PREVE_JOINTE int NULL);
            CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY, INSTN_NUM_ROLE varchar(11) NULL, INSTN_ID_PRCLL int NULL, INSTN_ID_PREVE int NULL);
            CREATE TABLE v2.MESURE (MSINS_ID_MSINS int NOT NULL PRIMARY KEY, MSINS_NUM_MESURE varchar(11) NULL, MSINS_ID_INSTN int NULL);
            CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEDECISI_LIBELLE_ECRAN varchar(100) NULL);
            CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL, DCJDC_NUM_ORDRE smallint NOT NULL,
                DCJDC_DATE_PREVUE datetime NULL, DCJDC_DATE datetime NULL, DCJDC_TYPE_DECISION varchar(10) NULL);
            -- La GED judiciaire de RIG v2 (VIDIGED_*), colonnes et nullites de RIG_DEV.
            CREATE TABLE v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME (VGPRMCC_ID_VGPRMCC int IDENTITY(1, 1) NOT NULL PRIMARY KEY, VGPRMCC_VALEUR varchar(50) NOT NULL, VGPRMCC_LIBELLE varchar(100) NULL,
                VGPRMCC_ENTETE_TEXTE varchar(max) NULL, VGPRMCC_ENTETE_POSITION varchar(10) NULL, VGPRMCC_ENTETE_PREMIERE_PAGE bit NULL, VGPRMCC_ENTETE_POLICE varchar(50) NULL, VGPRMCC_ENTETE_TAILLE int NULL,
                VGPRMCC_PDP_TEXTE varchar(max) NULL, VGPRMCC_PDP_POSITION varchar(10) NULL, VGPRMCC_PDP_POLICE varchar(50) NULL, VGPRMCC_PDP_TAILLE int NULL, VGPRMCC_PDP_IMAGE varchar(50) NULL,
                VGPRMCC_PDP_EMPLACEMENT varchar(5) NULL);
            INSERT INTO v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME VALUES ('COPIE_CONFORME', 'Copie certifiée conforme', 'EXTRAIT DES MINUTES', '0', 0, 'Times New Roman', 10, 'Pour copie certifiée conforme', '2',
                'Times New Roman', 12, '', '-6');
            CREATE TABLE v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM int IDENTITY(3970901, 1) NOT NULL PRIMARY KEY, VGPRM_CODE varchar(50) NOT NULL,
                VGPRM_LIBELLE varchar(200) NULL, VGPRM_TYPE varchar(50) NOT NULL);
            CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int IDENTITY(3971001, 1) NOT NULL PRIMARY KEY, VGIDX_LIBELLE varchar(200) NULL,
                VGIDX_EXTENSION varchar(10) NOT NULL, VGIDX_DATE_RECEPTION datetime NOT NULL, VGIDX_NATURE_DOC varchar(50) NULL, VGIDX_ID_ENTITE int NULL,
                VGIDX_TYPE_ENTITE varchar(50) NULL, VGIDX_COMMENTAIRE varchar(1000) NULL, VGIDX_GUID_DOSSIER uniqueidentifier NOT NULL,
                VGIDX_GUID_DOCUMENT uniqueidentifier NOT NULL, VGIDX_ETAT varchar(3) NULL, VGIDX_MOTIF_REJET varchar(1000) NULL, VGIDX_NB_PAGES int NULL,
                VGIDX_TAILLE int NULL, VGIDX_ORIGINE varchar(50) NULL);
            CREATE TABLE v2.VIDIGED_DJ (VGDDJ_ID_VGDDJ int IDENTITY(3971101, 1) NOT NULL PRIMARY KEY, VGDDJ_GUID_DOCUMENT uniqueidentifier NULL,
                VGDDJ_ID_DCJDC int NULL, VGDDJ_NUM_ORDRE smallint NULL, VGDDJ_ID_INSTN int NOT NULL);
            CREATE TABLE v2.VIDIGED_HISTO (VGHIS_ID_VGHIS int IDENTITY(3971201, 1) NOT NULL PRIMARY KEY, VGHIS_GUID_DOCUMENT uniqueidentifier NULL,
                VGHIS_LOGIN varchar(50) NULL, VGHIS_DATE datetime NULL, VGHIS_ACTION varchar(200) NULL);

            INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
                'Grenoble', 'GRENOBLE', 'Greffe du banc|Palais du banc', 'GREFFE DU BANC', 'GREFFE DU BANC', 'Palais du banc - 38000 GRENOBLE',
                '04.00.00.00.00', '04.00.00.00.01', 'Palais du banc');
            INSERT INTO v2.CODE_GREFFE VALUES ('9386', 'C', 'GTC Banc');
            INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');
            INSERT INTO v2.DEMANDE VALUES (3970651, 'D2635600001', 'EDIT_BANC', NULL, NULL, 'banc.ged');
            -- Le modele de courriel de la diffusion (soc.ModeleMessage, la reprise d'EMAIL_MODEL) : il donne l'expediteur et la copie cachee.
            INSERT INTO soc.ModeleMessage (Type, Sujet, Corps, CorpsHtml, Expediteur, Copie, LibelleEcran)
            VALUES ('GEDJUD', 'Documents du greffe', 'Veuillez trouver les documents du greffe.', 0, 'greffe@banc.example', 'archives@banc.example', 'GED judiciaire');
            -- Une PC et sa PC jointe (chacune son instance et sa decision), une PC d'une autre affaire, une prevention sans prevention jointe.
            INSERT INTO v2.PROCEDURE_COLLECTIVE VALUES (3970101, '2026PC0001', NULL), (3970102, '2026PC0002', 3970101), (3970103, '2026PC0003', NULL);
            INSERT INTO v2.PREVENTION VALUES (3970401, '2026PR0001', NULL);
            INSERT INTO v2.INSTANCE VALUES (3970201, '2026J00001', 3970101, NULL), (3970202, '2026J00002', 3970102, NULL), (3970203, '2026J00003', 3970103, NULL),
                (3970204, '2026J00004', NULL, 3970401);
            INSERT INTO v2.TYPE_DECISION VALUES ('JGOUV', 'Jugement d''ouverture'), ('JGCLO', 'Jugement de clôture');
            INSERT INTO v2.DECISION_JUDICIAIRE VALUES (3970301, 3970201, 1, '20260301', '20260302', 'JGOUV'), (3970302, 3970202, 1, NULL, '20260310', 'JGOUV'),
                (3970303, 3970203, 1, NULL, '20260315', 'JGCLO'), (3970304, 3970204, 1, NULL, '20260320', 'JGOUV');
            -- Le parametrage de la GED judiciaire de RIG_DEV : les etats, deux natures, la nature par defaut (PARAM_DEFAUT / NATURE_DOC = ASS).
            INSERT INTO v2.VIDIGED_PARAMETRAGE (VGPRM_CODE, VGPRM_LIBELLE, VGPRM_TYPE) VALUES ('V', 'Validé', 'ETAT'), ('A', 'En attente', 'ETAT'),
                ('R', 'Rejeté', 'ETAT'), ('ASS', 'Assignation', 'NATURE_DOC'), ('JUG', 'Jugement', 'NATURE_DOC'), ('ASS', 'NATURE_DOC', 'PARAM_DEFAUT');
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3970601, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
                (3970601, 3970601, '419700001', NULL, 'BANC GED', 'RL');
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                (3970501, 3970601, 'B1', '2021B09701', '419700001', '20210115', 'C', 0, '20210115', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            """));
        // Ce que la demande d'une diffusion et ses destinataires proposes lisent (lot 21 du plan-9ec7f16d) : la serie DMD, la suite de la demande, un juge et une liste.
        await Executer(greffe.Connexion, """
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            ALTER TABLE v2.DEMANDE ADD DMND_ETAT_DEMANDE varchar(1) NULL, DMND_DATE_CREATION datetime NULL, DMND_DATE_VALIDATION datetime NULL, DMND_EN_COURS bit NULL,
                DMND_NOM varchar(255) NULL, DMND_LES_NUMEROS varchar(128) NULL, DMND_ID_AFFRE int NULL;
            CREATE TABLE v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DSSDM_ID_DMND int NOT NULL, DSSDM_CODE_SEQUENCEUR varchar(4) NOT NULL,
                DSSDM_VALEUR_SEQUENCEUR varchar(40) NULL);
            ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NOM_AFFAIRE varchar(255) NULL;
            CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL, DTINS_BLOC_ADRESSE varchar(150) NULL,
                DTINS_TYPE varchar(10) NOT NULL, DTINS_CIVILITE_DEVELOPPEE varchar(500) NULL, DTINS_FORMULE_POLITESSE varchar(1000) NULL, DTINS_ADRESSE_MAIL varchar(1000) NULL,
                DTINS_NOM_COFFRE varchar(100) NULL, DTINS_DATE_DEMARRAGE_COFFRE datetime NULL, DTINS_ACTIF bit NOT NULL);
            CREATE TABLE v2.JUGE (JUG_ID_JUG int NOT NULL PRIMARY KEY, JUG_CIVILITE varchar(5) NULL, JUG_PRENOM varchar(50) NULL, JUG_NOM varchar(50) NULL,
                JUG_ADRESSE_MAIL varchar(100) NULL, JUG_ACTIF bit NULL);
            CREATE TABLE v2.ETRE_JUGE_COMM (ETJCM_ID_ETJCM int NOT NULL PRIMARY KEY, ETJCM_ID_PRCLL int NULL, ETJCM_ID_JUG int NULL, ETJCM_FONCTION_PC varchar(10) NULL, ETJCM_FIN_MISSION bit NULL);
            """);
        await Executer(greffe.Connexion, """
            UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NOM_AFFAIRE = 'BANC GED' WHERE PRCLL_ID_PRCLL = 3970101;
            INSERT INTO v2.JUGE VALUES (1, 'M.', 'Jean', 'COMMISSAIRE', 'jean.commissaire@juge.example', 1), (2, 'Mme', 'Anne', 'SANSMAIL', NULL, 1), (3, 'M.', 'Luc', 'PARTI', 'luc.parti@juge.example', 0);
            INSERT INTO v2.ETRE_JUGE_COMM VALUES (1, 3970101, 1, 'JC', 0), (2, 3970101, 3, 'JC', 1);
            INSERT INTO soc.ListeDiffusion (Code, Libelle, Adresses, Rcs, Judiciaire, Prive, Actif) VALUES ('BANC', 'Mandataires du banc', 'a@banc.example;b@banc.example', 0, 1, '*', 1),
                ('PRIVEE', 'Liste d''un collègue', 'c@banc.example', 0, 1, 'autre.agent', 1), ('VIEILLE', 'Liste inactive', 'd@banc.example', 0, 1, '*', 0);
            """);
        return new Bases(commune, greffe);
    }

    private static async Task<WebApplication> ServeurAsync(Bases b, string depot, string liens)
    {
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = b.Commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
            s.Configuration["Courriels:Depot"] = depot;
            s.Configuration["EnvoiDocuments:Liens"] = liens;
        });
        await app.StartAsync();
        return app;
    }

    private static HttpClient Client(WebApplication app, string compte)
    {
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
        return http;
    }

    private static ClientServeur Pont(WebApplication app, string compte)
    {
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, compte);
        try { return new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
    }

    /// <summary>Un fichier range dans GED_RIG comme RIG v2 (une archive ZIP ; null : la reference seule) ; rend son numero.</summary>
    private static async Task<string> GedRigAsync(Bases b, byte[]? contenu, string extension, Guid? guidVidiged = null, string? baseVidiged = null,
                                                  string reference = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION")
    {
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE,
                                    GDRG_DATE_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED)
            VALUES (@n, @x, @f, @nom, @r, 'banc', SYSDATETIME(), 0, @gv, @bv)
            """, ("@n", numero), ("@x", extension), ("@f", contenu is null ? System.Data.SqlTypes.SqlBinary.Null : new System.Data.SqlTypes.SqlBinary(Zip($"{numero}.{extension}", contenu))),
            ("@nom", $"{numero}.{extension}"), ("@r", reference), ("@gv", guidVidiged), ("@bv", baseVidiged));
        return numero;
    }

    /// <summary>Une edition ; rend son id.</summary>
    private static async Task<int> EditionAsync(Bases b, string libelle, string phase, string? entite, int? source, string? document = null,
                                                string? flux = null, string? maquette = "BANC_GED", DateTime? creee = null)
        => int.Parse(await Valeur(b.Greffe.Connexion, """
            INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_MAQUETTE, DMNED_TYPE_GENERATION,
                DMNED_NUM_DOCUMENT_EDITION, DMNED_NUM_DOCUMENT_FLUX, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_DESIGNATION_DESTINATAIRE,
                DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_IMPRESSION, DMNED_AFF_AVANT_IMPRESSION, DMNED_CODE_PROCESSUS, DMNED_TYPE_PAPIER, DMNED_NOMBRE_EXEMPLAIRE,
                DMNED_ENVOI_AU_COFFRE, DMNED_ENVOI_PAR_MAIL, DMNED_DATE_CREATION, DMNED_UTILISATEUR)
            OUTPUT INSERTED.DMNED_ID_DMNED
            VALUES (3970651, @p, @l, @m, 'FUSION_RIG', @doc, @f, @e, @s, 'Maître Jean MANDATAIRE', '1 rue du Banc|38000 GRENOBLE', 0, 0, 'EDIT_BANC', 'NORMAL', 1,
                    0, 0, @c, 'banc.ged')
            """, ("@p", phase), ("@l", libelle), ("@m", maquette), ("@doc", document), ("@f", flux), ("@e", entite),
            ("@s", source?.ToString(CultureInfo.InvariantCulture)), ("@c", creee ?? DateTime.Now)), CultureInfo.InvariantCulture);

    private static Task<string> DocumentDe(Bases b, int edition)
        => Valeur(b.Greffe.Connexion, "SELECT ISNULL(DMNED_NUM_DOCUMENT_EDITION, '') FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ("@id", edition));

    private static Task<byte[]?> ArchiveDe(Bases b, string numero)
        => Octets(b.Greffe.Connexion, "SELECT TOP (1) CONVERT(varbinary(max), GDRG_FICHIER) FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n ORDER BY GDRG_ID_GED_RIG DESC",
                  ("@n", numero));

    /// <summary>La ligne de rangement d'un document (vide : pas range).</summary>
    private static Task<string> RangementDe(Bases b, string numero) => Valeur(b.Greffe.Connexion, """
        SELECT ISNULL((SELECT CONCAT(Origine, '|', Reference, '|', IdSource, '|', TypeEntite, '|', IdEntite, '|', Extension, '|', Pages, '|', Taille, '|',
                                     CONVERT(varchar(64), Empreinte, 2), '|', RangePar, '|', BaseVidiged, '|', GuidVidiged)
                       FROM sed.DocumentGed WHERE Numero = @n), '')
        """, ("@n", numero));

    /// <summary>L'index judiciaire d'un document (par son GUID ; vide : pas classe).</summary>
    private static Task<string> IndexDe(Bases b, Guid guid) => Valeur(b.Greffe.Connexion, """
        SELECT ISNULL((SELECT TOP (1) CONCAT(VGIDX_TYPE_ENTITE, '|', VGIDX_ID_ENTITE, '|', VGIDX_NATURE_DOC, '|', VGIDX_ETAT, '|', VGIDX_ORIGINE, '|',
                                             VGIDX_EXTENSION, '|', VGIDX_NB_PAGES, '|', VGIDX_TAILLE, '|', VGIDX_GUID_DOSSIER)
                       FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOCUMENT = @g), '')
        """, ("@g", guid));

    /// <summary>Ce qu'un geste change : le rangement, la GED de RIG v2, les index, liens et historiques judiciaires, les editions, la file des
    /// courriels, les controles et le journal.</summary>
    private static Task<string> EtatAsync(Bases b) => Valeur(b.Greffe.Connexion, """
        SELECT CONCAT((SELECT COUNT(*) FROM sed.DocumentGed), '/', (SELECT COUNT(*) FROM v2.GED_RIG), '/', (SELECT COUNT(*) FROM v2.VIDIGED_INDEX), '/',
                      (SELECT CHECKSUM_AGG(CHECKSUM(VGIDX_NATURE_DOC, VGIDX_ETAT)) FROM v2.VIDIGED_INDEX), '/',
                      (SELECT COUNT(*) FROM v2.VIDIGED_DJ), '/', (SELECT CHECKSUM_AGG(CHECKSUM(VGDDJ_GUID_DOCUMENT, VGDDJ_ID_DCJDC, VGDDJ_NUM_ORDRE)) FROM v2.VIDIGED_DJ), '/',
                      (SELECT COUNT(*) FROM v2.VIDIGED_HISTO), '/', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '/', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL), '/',
                      (SELECT COUNT(*) FROM sed.ControleGed), '/', (SELECT COUNT(*) FROM soc.Journal))
        """);

    private static Task<string> DernierJournalAsync(Bases b) => Valeur(b.Greffe.Connexion,
        "SELECT TOP (1) CONCAT(Verbe, '|', Ecran, '|', Famille, '|', IdObjet) FROM soc.Journal ORDER BY Id DESC");

    private static async Task<(HttpStatusCode Statut, ResultatGeste? R)> Poster<T>(HttpClient http, string route, T corps)
    {
        var reponse = await http.PostAsJsonAsync(RoutesGed.Pour(route, Greffe), corps, Json);
        var texte = await reponse.Content.ReadAsStringAsync();
        ResultatGeste? r = null;
        try { r = JsonSerializer.Deserialize<ResultatGeste>(texte, Json); } catch (JsonException) { }
        return (reponse.StatusCode, r);
    }

    private static async Task<(HttpStatusCode Statut, T? Lu)> Lire<T>(HttpClient http, string adresse)
    {
        var reponse = await http.GetAsync(adresse);
        return (reponse.StatusCode, reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<T>(Json) : default);
    }

    private static Task<(HttpStatusCode Statut, DocumentsGed? Lu)> Documents(HttpClient http, string requete)
        => Lire<DocumentsGed>(http, RoutesGed.Pour(RoutesGed.Documents, Greffe) + requete);

    private static string Numeros(DocumentsGed? lus) => lus is null ? "(rien)" : string.Join(",", lus.Documents.Select(d => d.Numero[..8]));

    private static string Refus((HttpStatusCode Statut, ResultatGeste? R) r) => r is (HttpStatusCode.UnprocessableEntity, { } x) ? x.Message : $"(pas un refus : {(int)r.Statut})";

    private static string Hex(byte[]? octets) => octets is null ? "" : Convert.ToHexString(SHA256.HashData(octets));

    /// <summary>La maquette du banc : une page, son titre, puis ce que le flux donne.</summary>
    private static string UnePage()
        => P(T("DOCUMENT DE LA GED")) + P(T("AFFAIRE ") + Champ("TableStart:Affichage_PC") + Champ("TableStart:Infos_PC") + Champ("AffichagePC-InfosPC-NomAffaire")
                                          + Champ("TableEnd:Infos_PC") + Champ("TableEnd:Affichage_PC"));

    private const string Flux = """
        <?xml version="1.0" encoding="ISO-8859-1"?>
        <DOCUMENT LIBELLE="BANC"><ETAPE LIBELLE="Affichage PC"><OPERATION LIBELLE="Infos PC"><ULT LIBELLE="Nom Affaire" VALEUR="La SAS GED BANC"/></OPERATION></ETAPE></DOCUMENT>
        """;

    // ================================================================ LE BANC

    internal static async Task JouerAsync(Action<bool, string> exiger)
    {
        await using var b = await PreparerAsync(RacineDepot());
        var temporaire = Path.Combine(Path.GetTempPath(), "EditionsGedCheck-" + Guid.NewGuid().ToString("N")[..8]);
        var depot = Path.Combine(temporaire, "depot");
        var liens = Path.Combine(temporaire, "liens");
        try
        {
            await JouerSurAsync(b, depot, liens, exiger);
        }
        finally
        {
            try { Directory.Delete(temporaire, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task JouerSurAsync(Bases b, string depot, string liens, Action<bool, string> exiger)
    {
        var docx = Docx(UnePage(), P(T("GED ENTETE")), P(T("GED ENTETE")), P(T("pied du banc")));
        var numeroDocx = await GedRigAsync(b, null, "docx", reference: "MAQUETTE.MQTT_NUM_DOCUMENT_DOCX");
        await Executer(b.Greffe.Connexion, "UPDATE v2.GED_RIG SET GDRG_FICHIER = @f, GDRG_NOM_FICHIER = 'maquette.docx' WHERE GDRG_NUM_DOCUMENT = @n;"
                                           + "INSERT INTO v2.MAQUETTE VALUES ('BANC_GED', 'Banc : la GED', @n);",
                       ("@n", numeroDocx), ("@f", Zip("maquette.docx", docx)));
        async Task<string> FluxAsync() => await GedRigAsync(b, Encoding.Latin1.GetBytes(Flux), "xml", reference: "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX");

        // Ce que RIG v2 a laisse dans la GED judiciaire : un index sans copie dans la base (son fichier dans VidiGED) et un index avec sa copie
        // (GedRig.CreateGedRigFromVidiged : une ligne GED_RIG qui porte le GUID VidiGED), deja lie a la decision 3970301 au rang 1.
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.VIDIGED_INDEX (VGIDX_LIBELLE, VGIDX_EXTENSION, VGIDX_DATE_RECEPTION, VGIDX_NATURE_DOC, VGIDX_ID_ENTITE, VGIDX_TYPE_ENTITE,
                VGIDX_GUID_DOSSIER, VGIDX_GUID_DOCUMENT, VGIDX_ETAT, VGIDX_NB_PAGES, VGIDX_ORIGINE)
            VALUES ('Assignation numérisée', 'pdf', '20240105', 'ASS', 3970201, 'INSTANCE', @dossier, @sans, 'V', 2, 'EDI LA POSTE entrant'),
                   ('Requête numérisée', 'pdf', '20240210', 'ASS', 3970101, 'Procedure_collective', @dossier, @avec, 'V', 1, 'ArchivageRIGGeneralCAB-JUDJ'),
                   -- Le meme GUID indexe une seconde fois (un autre greffe peut en avoir) : la reprise le range une seule fois.
                   ('Assignation numérisée (doublon)', 'pdf', '20240106', 'ASS', 3970201, 'INSTANCE', @dossier, @sans, 'V', 2, 'EDI LA POSTE entrant');
            INSERT INTO v2.VIDIGED_DJ (VGDDJ_GUID_DOCUMENT, VGDDJ_ID_DCJDC, VGDDJ_NUM_ORDRE, VGDDJ_ID_INSTN) VALUES (@avec, 3970301, 1, 3970201);
            """, ("@dossier", DossierVidiged), ("@sans", GuidSansCopie), ("@avec", GuidAvecCopie));

        await using var app = await ServeurAsync(b, depot, liens);
        using var http = Client(app, Agent);
        using var judiciaire = Client(app, Judiciaire);
        using var lecteur = Client(app, Lecteur);
        var client = Pont(app, Agent);

        // ================================================================ SED-009 CA01 : chaque document produit par le moteur commun est range.
        var e1 = await EditionAsync(b, "Jugement d'ouverture", "C", "PROC_COLL", Pc, flux: await FluxAsync());
        var e2 = await EditionAsync(b, "Attestation du dossier", "C", "DOSSIER_RCS", Dossier, flux: await FluxAsync());
        var ePrev = await EditionAsync(b, "Avis de prévention", "C", "PREVENTION", Prevention, flux: await FluxAsync());
        var eRefus = await EditionAsync(b, "Sans maquette", "C", "PROC_COLL", Pc, flux: await FluxAsync(), maquette: "INCONNUE");

        var avantRefus = await EtatAsync(b);
        var refusProduction = await http.PostAsJsonAsync(RoutesEditions.ProduirePour(Greffe), new DemandeProduction([eRefus]), Json);
        exiger(refusProduction.StatusCode == HttpStatusCode.UnprocessableEntity && await EtatAsync(b) == avantRefus,
            $"SED-009 CA01 : une production refusée (maquette inconnue) ne range rien dans la GED ({(int)refusProduction.StatusCode})");

        var production = await http.PostAsJsonAsync(RoutesEditions.ProduirePour(Greffe), new DemandeProduction([e1, e2, ePrev]), Json);
        var (doc1, doc2, docPrev) = (await DocumentDe(b, e1), await DocumentDe(b, e2), await DocumentDe(b, ePrev));
        var archive1 = await ArchiveDe(b, doc1);
        var pdf1 = archive1 is null ? null : Dezipper(archive1);
        exiger(production.StatusCode == HttpStatusCode.OK && doc1.Length > 0 && doc2.Length > 0 && docPrev.Length > 0 && pdf1 is [0x25, 0x50, 0x44, 0x46, ..],
            $"préalable : le moteur commun produit les trois documents ({(int)production.StatusCode})");
        var rang1 = await RangementDe(b, doc1);
        exiger(rang1 == $"PRODUIT|DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION|{e1}|PROCEDURE_COLLECTIVE|{Pc}|pdf|1|{archive1?.Length}|{Hex(archive1)}|{Agent}||",
            $"SED-009 CA01 : le document produit est rangé -- origine, édition qui le référence, affaire (entité source), pages, taille et empreinte "
            + $"SHA-256 de l'archive rangée, agent ({rang1})");
        var rang2 = await RangementDe(b, doc2);
        exiger(rang2.StartsWith($"PRODUIT|DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION|{e2}|DOSSIER_RCS|{Dossier}|pdf|1|", StringComparison.Ordinal)
               && await IndexDe(b, Guid.Parse(doc2)) == "",
            $"SED-009 CA01 : un document d'un dossier RCS est rangé avec son dossier, sans entrer dans la GED judiciaire ({rang2})");

        // ================================================================ SED-010 CA01 : un document produit pour une affaire judiciaire est classe.
        var index1 = await IndexDe(b, Guid.Parse(doc1));
        exiger(index1 == $"PROCEDURE_COLLECTIVE|{Pc}|ASS|V|RIGv3Edition|pdf|1|{pdf1?.Length}|{DossierVidiged.ToString().ToUpperInvariant()}"
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.VIDIGED_HISTO WHERE VGHIS_GUID_DOCUMENT = @g AND VGHIS_ACTION = 'Insertion' AND VGHIS_LOGIN = @a",
                               ("@g", Guid.Parse(doc1)), ("@a", Agent)) == "1",
            $"SED-010 CA01 : le document produit pour la PC entre dans la GED judiciaire -- entité, nature par défaut du greffe (ASS), « Validé », "
            + $"origine, pages, taille du fichier, dossier VidiGED du greffe, historique « Insertion » ({index1})");
        var gedJud = await EcranGedJud.DocumentsAsync(client, Greffe);
        var ligne1 = gedJud.Lignes.FirstOrDefault(l => l.Document == doc1);
        var ouvert1 = await EcranGedJud.OuvrirAsync(client, Greffe, doc1, _ => { });
        exiger(ligne1 is { Instance: NumeroPc, CodeTypeEntite: "PROCEDURE_COLLECTIVE", IdEntite: Pc, CodeNature: "ASS", Nature: "Assignation", DansVidiged: false }
               && ouvert1 is { Mode: EcranDocumentsProduits.Affiche, Pages: 1, Document.Type: "application/pdf" }
               && ouvert1.Document!.Pages[0].AsSpan().SequenceEqual(pdf1),
            $"SED-010 CA01 : l'écran « GED judiciaire » le liste dans l'affaire {NumeroPc} et l'ouvre : le PDF produit, octet pour octet "
            + $"({ligne1?.Instance} {ligne1?.Nature}, {ouvert1.Mode} {ouvert1.Pages})");

        // ================================================================ SED-009 CA02 : retrouver un document range.
        var (stPc, parPc) = await Documents(http, $"?type=PROCEDURE_COLLECTIVE&id={Pc}");
        var (_, parNumeroPc) = await Documents(http, "?affaire=" + NumeroPc);
        var (_, parSource) = await Documents(http, $"?reference=DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION&source={e1}");
        var (_, parGestion) = await Documents(http, "?affaire=" + NumeroGestion);
        var (stLecteur, parLecteur) = await Documents(lecteur, "?affaire=" + NumeroPc);
        var d1 = parPc?.Documents.FirstOrDefault(d => d.Numero == doc1);
        exiger(stPc == HttpStatusCode.OK && Numeros(parPc) == doc1[..8] && Numeros(parNumeroPc) == doc1[..8] && Numeros(parSource) == doc1[..8]
               && Numeros(parGestion) == doc2[..8] && stLecteur == HttpStatusCode.OK && Numeros(parLecteur) == doc1[..8]
               && d1 is { Origine: "PRODUIT", Affaire: NumeroPc, Nature: "Assignation", Etat: "Validé", Extension: "pdf", Pages: 1, DansVidiged: false },
            $"SED-009 CA02 : retrouvé par son affaire (type et id, ou numéro), par l'édition qui le référence, un dossier RCS par son numéro de gestion ; "
            + $"un agent admis sans fonction lit aussi ({Numeros(parPc)}, {Numeros(parNumeroPc)}, {Numeros(parSource)}, {Numeros(parGestion)}, {(int)stLecteur})");
        var (stFichier, fichier1) = await Lire<FichierGedLu>(http, RoutesGed.Pour(RoutesGed.Fichier, Greffe, doc1));
        var (stInconnu, _) = await Lire<FichierGedLu>(http, RoutesGed.Pour(RoutesGed.Fichier, Greffe, Guid.NewGuid().ToString().ToUpperInvariant()));
        exiger(stFichier == HttpStatusCode.OK && fichier1 is { Type: "application/pdf", Pages: 1, Motif: null } && fichier1.Contenu.AsSpan().SequenceEqual(pdf1)
               && stInconnu == HttpStatusCode.NotFound,
            $"SED-009 CA02 : son fichier se relit tel que le moteur l'a produit (PDF, une page) ; un numéro inconnu : 404 ({(int)stFichier}, {fichier1?.Type}, {(int)stInconnu})");

        // ================================================================ SED-009 CA03 : ranger un document recu.
        var assignation = pdf1!;
        var etatDepot = await EtatAsync(b);
        var rVide = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, Instance, "vide.pdf", []));
        var rWord = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, Instance, "note.docx", [0x50, 0x4B, 0x03, 0x04]));
        var rFaux = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, Instance, "scan.pdf", Png()));
        var rAffaire = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, 3979999, "assignation.pdf", assignation));
        var rType = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed("CABINET", Instance, "assignation.pdf", assignation));
        var rNature = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, Instance, "assignation.pdf", assignation, "Assignation", "ZZZ"));
        exiger(Refus(rVide) == "« vide.pdf » est vide : il n'est pas rangé."
               && Refus(rWord) == "« note.docx » n'est pas rangé : seuls les PDF, les images JPG ou PNG et les scans TIFF sont acceptés."
               && Refus(rFaux) == "« scan.pdf » n'est pas un vrai PDF : il n'est pas rangé."
               && Refus(rAffaire) == "Aucune affaire INSTANCE n° 3979999 dans la base du greffe : rien n'est rangé."
               && Refus(rType).StartsWith("« CABINET » n'est pas une affaire où ranger un document", StringComparison.Ordinal)
               && Refus(rNature) == "« ZZZ » n'est pas une nature de document de la liste (paramétrage de la GED, type NATURE_DOC)."
               && await EtatAsync(b) == etatDepot,
            $"SED-009 CA03 : refusés, rien d'écrit -- fichier vide, type non accepté, PNG nommé .pdf, affaire inconnue, type d'affaire, nature hors liste "
            + $"({Refus(rFaux)} ; {Refus(rAffaire)})");
        var rDepot = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, Instance, "assignation.pdf", assignation, "Assignation reçue", "JUG"));
        var docRecu = rDepot.R?.Ids.FirstOrDefault() ?? "";
        var archiveRecu = docRecu.Length > 0 ? await ArchiveDe(b, docRecu) : null;
        var rangRecu = docRecu.Length > 0 ? await RangementDe(b, docRecu) : "";
        var idxRecu = docRecu.Length > 0 ? await IndexDe(b, Guid.Parse(docRecu)) : "";
        var journalDepot = await DernierJournalAsync(b);
        exiger(rDepot.Statut == HttpStatusCode.OK && archiveRecu is not null && Dezipper(archiveRecu).AsSpan().SequenceEqual(assignation)
               && rangRecu.StartsWith($"RECU|VIDIGED_INDEX.VGIDX_GUID_DOCUMENT|", StringComparison.Ordinal) && rangRecu.Contains($"|INSTANCE|{Instance}|pdf|1|{archiveRecu.Length}|{Hex(archiveRecu)}|", StringComparison.Ordinal)
               && idxRecu == $"INSTANCE|{Instance}|JUG|V|GEDJUDInsertionManuelle|pdf|1|{assignation.Length}|{DossierVidiged.ToString().ToUpperInvariant()}"
               && journalDepot == $"a cree|GED du greffe|document-ged|{docRecu}",
            $"SED-009 CA03 : un document reçu pour l'instance {Role} est rangé -- son fichier dans GED_RIG (archive ZIP), son rangement « RECU » avec son "
            + $"empreinte, son index judiciaire (nature choisie, origine GEDJUDInsertionManuelle), le geste au journal ({rDepot.R?.Message} ; {idxRecu})");
        var rRcs = await Poster(http, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.DossierRcs, Dossier, "kbis.png", Png(), "Kbis reçu"));
        var docRcs = rRcs.R?.Ids.FirstOrDefault() ?? "";
        exiger(rRcs.Statut == HttpStatusCode.OK && docRcs.Length > 0 && (await RangementDe(b, docRcs)).StartsWith($"RECU|||DOSSIER_RCS|{Dossier}|png|1|", StringComparison.Ordinal)
               && await IndexDe(b, Guid.Parse(docRcs)) == "",
            $"SED-009 CA03 : une image reçue pour un dossier RCS est rangée avec son dossier, hors de la GED judiciaire ({rRcs.R?.Message})");

        // ================================================================ SED-009 CA05 / SED-010 CA05 / SED-011 CA04 : sans la fonction de RIG v2, rien.
        var etatDroits = await EtatAsync(b);
        var sansDeposer = await Poster(lecteur, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, Instance, "assignation.pdf", assignation));
        var sansLier = await Poster(lecteur, RoutesGed.Lier, new LiensDocumentGed(doc1, [Decision]));
        var sansDiffuser = await Poster(lecteur, RoutesGed.Diffuser, new DiffusionGed([doc1], [new("Me X", "x@etude.example")], "Objet", "", "GEDJUD"));
        var sansControler = await Poster(lecteur, RoutesGed.Controle, new DemandeControleGed());
        var sansReprendre = await Poster(lecteur, RoutesGed.Reprise, new DemandeRepriseGed());
        var (sansLireControle, _) = await Lire<ControleGedLu>(lecteur, RoutesGed.Pour(RoutesGed.Controle, Greffe));
        exiger(sansDeposer.Statut == HttpStatusCode.Forbidden && await EtatAsync(b) == etatDroits,
            $"SED-009 CA05 : sans la fonction GEDMOD, ranger un document reçu rend 403, rien n'est écrit ({(int)sansDeposer.Statut})");
        exiger(sansLier.Statut == HttpStatusCode.Forbidden && sansDiffuser.Statut == HttpStatusCode.Forbidden && await EtatAsync(b) == etatDroits,
            $"SED-010 CA05 : sans GED_LIER_DJ ni GEDJUD_EDITION, lier et diffuser rendent 403, rien n'est écrit ({(int)sansLier.Statut}, {(int)sansDiffuser.Statut})");
        // RIG v2 ouvre ces trois fenetres depuis la GED judiciaire sans verifier de droit (OPE_RESULTAT_TREEVIEW.cs:921, OPE_RECHERCHE_DOC.cs:691,
        // FORM_GED_EDITION.cs:17) : GEDJUD suffit. Chaque demande est mal remplie expres : 422 = le droit est accorde, rien n'est ecrit.
        var judDeposer = await Poster(judiciaire, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.Instance, Instance, "vide.pdf", []));
        var judLier = await Poster(judiciaire, RoutesGed.Lier, new LiensDocumentGed(doc1, [3979999]));
        var judDiffuser = await Poster(judiciaire, RoutesGed.Diffuser, new DiffusionGed([doc1], [], "Objet", "", "GEDJUD"));
        var judRcs = await Poster(judiciaire, RoutesGed.Deposer, new DepotDocumentGed(EntitesGed.DossierRcs, Dossier, "vide.pdf", []));
        exiger(judDeposer.Statut == HttpStatusCode.UnprocessableEntity && judLier.Statut == HttpStatusCode.UnprocessableEntity
               && judDiffuser.Statut == HttpStatusCode.UnprocessableEntity && judRcs.Statut == HttpStatusCode.Forbidden && await EtatAsync(b) == etatDroits,
            $"SED-010 CA05 : la GED judiciaire (GEDJUD) suffit pour insérer un document, lier et diffuser, pas pour un dossier RCS "
            + $"({(int)judDeposer.Statut}, {(int)judLier.Statut}, {(int)judDiffuser.Statut}, RCS {(int)judRcs.Statut})");
        exiger(sansControler.Statut == HttpStatusCode.Forbidden && sansReprendre.Statut == HttpStatusCode.Forbidden && sansLireControle == HttpStatusCode.Forbidden
               && await EtatAsync(b) == etatDroits,
            $"SED-011 CA04 : sans PROC_CONTROLE_VIDIGED, contrôler, reprendre et lire le contrôle rendent 403 ({(int)sansControler.Statut}, {(int)sansReprendre.Statut}, {(int)sansLireControle})");

        // ================================================================ SED-009 CA04 : reprendre la GED que RIG v2 a laissee dans la base.
        var docAncien = await GedRigAsync(b, pdf1, "pdf");
        var eAncien = await EditionAsync(b, "Ancienne notification", "E", "INSTANCE", Instance, document: docAncien, creee: new DateTime(2025, 1, 10));
        var guidDepot = GuidDepot;
        var docRef = await GedRigAsync(b, null, "pdf", guidDepot, "DEPOT");
        var eVidiged = await EditionAsync(b, "Notification archivée", "E", "INSTANCE", Instance, document: docRef, creee: new DateTime(2025, 1, 11));
        var docVide = await GedRigAsync(b, null, "pdf");
        var eVide = await EditionAsync(b, "Référence sans fichier", "E", "INSTANCE", Instance, document: docVide, creee: new DateTime(2025, 1, 12));
        var docFaux = await GedRigAsync(b, Encoding.UTF8.GetBytes("ceci n'est pas un PDF"), "pdf");
        var eFaux = await EditionAsync(b, "Faux PDF", "E", "INSTANCE", Instance, document: docFaux, creee: new DateTime(2025, 1, 13));
        var docCopie = await GedRigAsync(b, pdf1, "pdf", GuidAvecCopie, "JUDICIAIRE", "VIDIGED_INDEX.VGIDX_GUID_DOCUMENT");
        var avantReprise = await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM sed.DocumentGed");
        var rReprise = await Poster(http, RoutesGed.Reprise, new DemandeRepriseGed());
        var apresReprise = await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM sed.DocumentGed");
        var rangAncien = await RangementDe(b, docAncien);
        var rangRef = await RangementDe(b, docRef);
        var rangCopie = await RangementDe(b, docCopie);
        var rangSansCopie = await RangementDe(b, GuidSansCopie.ToString().ToUpperInvariant());
        exiger(rReprise.Statut == HttpStatusCode.OK && avantReprise == "5" && apresReprise == "11"
               && rangAncien.StartsWith($"REPRIS|DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION|{eAncien}|INSTANCE|{Instance}|pdf||", StringComparison.Ordinal)
               && rangAncien.EndsWith($"|{Hex(await ArchiveDe(b, docAncien))}|{Agent}||", StringComparison.Ordinal)
               && rangRef.StartsWith($"REPRIS|DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION|{eVidiged}|INSTANCE|{Instance}|pdf||||{Agent}|DEPOT|{guidDepot.ToString().ToUpperInvariant()}", StringComparison.OrdinalIgnoreCase)
               && rangCopie.StartsWith("REPRIS|VIDIGED_INDEX.VGIDX_GUID_DOCUMENT|", StringComparison.Ordinal) && rangCopie.Contains($"|PROCEDURE_COLLECTIVE|{Pc}|pdf|1|", StringComparison.Ordinal)
               && rangCopie.EndsWith($"|{GuidAvecCopie.ToString().ToUpperInvariant()}", StringComparison.OrdinalIgnoreCase)
               && rangSansCopie.StartsWith("REPRIS|VIDIGED_INDEX.VGIDX_GUID_DOCUMENT|", StringComparison.Ordinal) && rangSansCopie.Contains($"|INSTANCE|{Instance}|pdf|2|", StringComparison.Ordinal)
               && rangSansCopie.EndsWith($"|JUDICIAIRE|{GuidSansCopie}", StringComparison.OrdinalIgnoreCase)
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM sed.DocumentGed WHERE Numero IN (@a, @b)", ("@a", doc1), ("@b", docRecu)) == "2",
            $"SED-009 CA04 : la reprise range les 6 documents laissés par RIG v2, une fois : les documents d'éditions avec leur affaire et leur empreinte "
            + $"(une archive partie dans VidiGED garde sa base et son GUID), l'index judiciaire avec sa copie dans la base (son numéro) ou sans (« JUDICIAIRE », "
            + $"son GUID), sans redoubler les documents déjà rangés ni un GUID indexé deux fois ({rReprise.R?.Message} ; {avantReprise} -> {apresReprise})");
        var rRejouer = await Poster(http, RoutesGed.Reprise, new DemandeRepriseGed());
        exiger(Refus(rRejouer) == "La GED de RIG v2 est déjà rangée dans celle de RIG v3 : rien à reprendre."
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM sed.DocumentGed") == "11",
            $"SED-009 CA04 : rejouée, la reprise ne range rien deux fois ({Refus(rRejouer)})");
        var (_, parInstance) = await Documents(http, $"?type=INSTANCE&id={Instance}");
        exiger(Numeros(parInstance) == string.Join(",", new[] { docRecu, docFaux, docVide, docRef, docAncien, GuidSansCopie.ToString().ToUpperInvariant() }.Select(n => n[..8])),
            $"SED-009 CA02 : les documents d'une affaire, les plus récents d'abord -- le reçu du jour, puis les éditions reprises de janvier 2025, puis le scan de 2024 "
            + $"({Numeros(parInstance)})");

        // ================================================================ SED-010 CA02 : classer un document judiciaire (sa nature).
        var idIndex1 = await Valeur(b.Greffe.Connexion, "SELECT VGIDX_ID_VGIDX FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOCUMENT = @g", ("@g", Guid.Parse(doc1)));
        var etatClasser = await EtatAsync(b);
        var natureInconnue = await EcranGedJud.ModifierAsync(client, Greffe, idIndex1, "V", "", "", "ZZZ");
        var etatApresRefus = await EtatAsync(b);
        var classe = await EcranGedJud.ModifierAsync(client, Greffe, idIndex1, "V", "", "", "JUG");
        var natures = await EcranGedJud.NaturesAsync(client, Greffe);
        exiger(!natureInconnue.Fait && natureInconnue.Message == "« ZZZ » n'est pas une nature de document de la liste (paramétrage de la GED, type NATURE_DOC)."
               && etatApresRefus == etatClasser
               && classe.Fait && (await IndexDe(b, Guid.Parse(doc1))).StartsWith($"PROCEDURE_COLLECTIVE|{Pc}|JUG|V|", StringComparison.Ordinal)
               && await Valeur(b.Greffe.Connexion, "SELECT TOP (1) VGHIS_ACTION FROM v2.VIDIGED_HISTO WHERE VGHIS_GUID_DOCUMENT = @g ORDER BY VGHIS_ID_VGHIS DESC",
                               ("@g", Guid.Parse(doc1))) == "Modification(s) - Nature"
               && string.Join(",", natures.Etats.Select(n => n.Code)) == "ASS,JUG",
            $"SED-010 CA02 : classer -- la nature hors liste refusée (rien d'écrit), « Jugement » enregistré avec l'historique « Modification(s) - Nature » ; "
            + $"la liste des natures ({classe.Message} ; {string.Join(",", natures.Etats.Select(n => n.Code))})");

        // ================================================================ SED-010 CA03 : lier un document aux decisions de son affaire.
        var decisions = await EcranGedJud.DecisionsAsync(client, Greffe, doc1);
        exiger(decisions.Decisions is { Motif: null } dd && string.Join(",", dd.Decisions.Select(x => x.Id)) == $"{Decision},{DecisionJointe}"
               && dd.Decisions.All(x => x.Ordre is null) && dd.Decisions[0] is { Role: Role, Libelle: "Jugement d'ouverture", IdInstance: Instance },
            $"SED-010 CA03 : les décisions liables du document de la PC : celle de son instance et celle de sa PC jointe, pas celle d'une autre affaire "
            + $"({string.Join(",", decisions.Decisions?.Decisions.Select(x => $"{x.Id}:{x.Role}") ?? [])})");
        var lier1 = await EcranGedJud.LierAsync(client, Greffe, doc1, [Decision]);
        var rangLie = await Valeur(b.Greffe.Connexion, "SELECT CONCAT(VGDDJ_ID_INSTN, '|', VGDDJ_NUM_ORDRE) FROM v2.VIDIGED_DJ WHERE VGDDJ_GUID_DOCUMENT = @g AND VGDDJ_ID_DCJDC = @d",
                                     ("@g", Guid.Parse(doc1)), ("@d", Decision));
        var relu = await EcranGedJud.DecisionsAsync(client, Greffe, doc1);
        exiger(lier1.Fait && rangLie == $"{Instance}|2" && relu.Decisions!.Decisions.First(x => x.Id == Decision).Ordre == 2
               && await DernierJournalAsync(b) == $"a modifie|GED du greffe|document-ged|{doc1}",
            $"SED-010 CA03 : lié à la décision, le document prend le rang suivant parmi ses documents (2 : un document y était déjà), au journal "
            + $"({lier1.Message} ; instance|rang {rangLie})");
        var delier = await EcranGedJud.LierAsync(client, Greffe, docCopie, []);
        var rangApres = await Valeur(b.Greffe.Connexion, "SELECT VGDDJ_NUM_ORDRE FROM v2.VIDIGED_DJ WHERE VGDDJ_GUID_DOCUMENT = @g AND VGDDJ_ID_DCJDC = @d",
                                     ("@g", Guid.Parse(doc1)), ("@d", Decision));
        exiger(delier.Fait && rangApres == "1"
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.VIDIGED_DJ WHERE VGDDJ_GUID_DOCUMENT = @g", ("@g", GuidAvecCopie)) == "0",
            $"SED-010 CA03 : l'autre document délié, son lien supprimé et les documents de la décision renumérotés (le nôtre passe au rang 1) ({delier.Message})");
        var etatLier = await EtatAsync(b);
        var horsAffaire = await EcranGedJud.LierAsync(client, Greffe, doc1, [Decision, DecisionAutre]);
        var sansChangement = await EcranGedJud.LierAsync(client, Greffe, doc1, [Decision]);
        var prev = await EcranGedJud.DecisionsAsync(client, Greffe, docPrev);
        var lierPrev = await EcranGedJud.LierAsync(client, Greffe, docPrev, [3970304]);
        exiger(!horsAffaire.Fait && horsAffaire.Message == $"La décision n° {DecisionAutre} n'est pas une décision de l'affaire de ce document : elle ne se lie pas."
               && !sansChangement.Fait && sansChangement.Message == "Aucune modification à enregistrer."
               && prev.Decisions?.Motif == "Il n'y a aucune décision judicaire pour lier le document."
               && !lierPrev.Fait && lierPrev.Message == "Il n'y a aucune décision judicaire pour lier le document."
               && await EtatAsync(b) == etatLier,
            $"SED-010 CA03 : refusés, rien d'écrit -- une décision hors de l'affaire, aucun changement, une prévention sans prévention jointe (RIG v2 ne "
            + $"prend que les instances des préventions jointes) ({horsAffaire.Message} ; {lierPrev.Message})");

        // Les destinataires proposes (OPE_GED_EDITION.DoChargerDonnees) : le juge de la PC (pas celui dont la mission est finie), la liste publique active, les juges actifs.
        var proposes = await EcranGedJud.DestinatairesAsync(client, Greffe, [doc1]);
        var texteProposes = string.Join(" ; ", proposes.Destinataires.Select(p => $"{p.Groupe} > {p.Designation} > {p.Adresse}"));
        var proposesLecteur = await lecteur.GetAsync(RoutesGed.Pour(RoutesGed.Destinataires, Greffe) + $"?documents={doc1}");
        exiger(proposes.Destinataires.Count(p => p.Adresse == "jean.commissaire@juge.example") == 2 && proposes.Destinataires[0].Groupe == GroupesDestinatairesGed.Affaire
               && proposes.Destinataires.Any(p => p is { Groupe: GroupesDestinatairesGed.Listes, Adresse: "a@banc.example;b@banc.example" })
               && !proposes.Destinataires.Any(p => p.Adresse is "luc.parti@juge.example" or "c@banc.example" or "d@banc.example")
               && proposesLecteur.StatusCode == HttpStatusCode.Forbidden,
            $"SED-010 : destinataires proposés à la diffusion, sans adresse absente, mission finie, liste privée ou inactive ({texteProposes}{proposes.Message}) ; sans GEDJUD_EDITION : {(int)proposesLecteur.StatusCode}");

        // ================================================================ SED-010 CA04 : diffuser des documents par courriel.
        var etatDiffuser = await EtatAsync(b);
        var sansDest = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1], [], "Jugement", "", "GEDJUD");
        var sansAdresse = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1], [new("Maître Paul MANDATAIRE", " ")], "Jugement", "", "GEDJUD");
        var invalide = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1], [new("Maître Paul MANDATAIRE", "paul@")], "Jugement", "", "GEDJUD");
        var dansVidiged = await EcranGedJud.DiffuserAsync(client, Greffe, [GuidSansCopie.ToString().ToUpperInvariant()], [new("Me", "me@etude.example")], "Scan", "", "GEDJUD");
        var tropLong = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1],
            [.. Enumerable.Range(1, 80).Select(i => new DestinataireGed($"D{i}", $"destinataire{i:00}@etude-du-banc.example"))], "Jugement", "", "GEDJUD");
        var sansModele = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1], [new("Me", "me@etude.example")], "Jugement", "", "");
        var copieInconnue = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1], [new("Me", "me@etude.example")], "Jugement", "", "GEDJUD", "ZZZ");
        var modeleInconnu = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1], [new("Me", "me@etude.example")], "Jugement", "", "ZZZ");
        exiger(sansDest.Message == "Un mail est requis" && sansAdresse.Message == "Ce destinataire ne dispose pas d'adresse mail : Maître Paul MANDATAIRE"
               && invalide.Message == "Le mail : 'paul@' est incorrect"
               && dansVidiged.Message.StartsWith("« Assignation numérisée » ne se diffuse pas : Repris de RIG v2 : son fichier est encore dans VidiGED", StringComparison.Ordinal)
               && tropLong.Message.StartsWith("La liste des mails est trop grande.", StringComparison.Ordinal) && tropLong.Message.Contains("max autorisés : 2000", StringComparison.Ordinal)
               && sansModele.Message == "Certains champs nécessaires à l'envoi du mail ne sont pas renseignés. Choisissez un modèle de courriel : il donne l'expéditeur."
               && modeleInconnu.Message == "Le modèle d'email ZZZ n'existe pas"
               && copieInconnue.Message == "Le type de copie conforme « ZZZ » n'existe pas au greffe : relisez la liste."
               && new[] { sansDest, sansAdresse, invalide, dansVidiged, tropLong, sansModele, modeleInconnu, copieInconnue }.All(r => !r.Fait) && await EtatAsync(b) == etatDiffuser,
            $"SED-010 CA04 : refusés, rien d'écrit -- aucun destinataire (« Un mail est requis »), sans adresse, adresse invalide, document resté dans VidiGED, "
            + $"liste de plus de 2 000 caractères, sans modèle de courriel (pas d'expéditeur), modèle inconnu ({sansAdresse.Message} ; {dansVidiged.Message} ; {modeleInconnu.Message})");
        var modeles = await EcranGedJud.ModelesAsync(client, Greffe);
        var copiesConformes = await EcranGedJud.CopiesConformesAsync(client, Greffe);
        exiger(copiesConformes.Types is [{ Valeur: "COPIE_CONFORME", Libelle: "Copie certifiée conforme", ParDefaut: false }],
            $"SED-010 : les types de copie conforme du greffe sont proposés, sans défaut quand le greffe n'en règle pas ({copiesConformes.Types.Length})");
        var diffusion = await EcranGedJud.DiffuserAsync(client, Greffe, [doc1],
            [new("Maître Paul MANDATAIRE", "paul.mandataire@etude.example"), new("Tribunal du banc", "tribunal@banc.example")], "Jugement d'ouverture", "Veuillez trouver le jugement.",
            "GEDJUD", "COPIE_CONFORME");
        var editionsDiffusees = await Valeur(b.Greffe.Connexion, """
            SELECT STRING_AGG(CONCAT(e.DMNED_TYPE_GENERATION, '|', e.DMNED_IMPRESSION, '|', e.DMNED_ENVOI_PAR_MAIL, '|', e.DMNED_PHASE_TRAITEMENT, '|',
                                     e.DMNED_DESIGNATION_DESTINATAIRE, '|', e.DMNED_ADRESSE_MAIL_DESTINATAIRE, '|', e.DMNED_EMAIL_SUJET, '|', e.DMNED_CODE_ENTITE_SOURCE, '|',
                                     e.DMNED_VALEUR_ID_SOURCE, '|', e.DMNED_EMAIL_TYPE, '|', m.DMEEE_TO, '|', m.DMEEE_SUJET, '|', m.DMEEE_CORPS, '|', m.DMEEE_TYPE, '|',
                                     m.DMEEE_COPY_TO), ' ; ') WITHIN GROUP (ORDER BY e.DMNED_ID_DMNED)
            FROM v2.DEMANDE_EDITION AS e JOIN v2.DEMANDE_EDITION_EMAIL AS m ON m.DMEEE_ID_DMNED = e.DMNED_ID_DMNED WHERE e.DMNED_TYPE_GENERATION = 'EMISSION_SIMPLE'
            """);
        var copies = await Valeur(b.Greffe.Connexion, """
            SELECT CONCAT(COUNT(DISTINCT e.DMNED_NUM_DOCUMENT_EDITION), '|', MIN(e.DMNED_NUM_DOCUMENT_EDITION)) FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_TYPE_GENERATION = 'EMISSION_SIMPLE'
            """);
        var numeroCopie = copies.Split('|') is [_, var n] ? n : "";
        var archiveCopie = numeroCopie.Length > 0 ? await ArchiveDe(b, numeroCopie) : null;
        exiger(diffusion.Fait && copies.StartsWith("1|", StringComparison.Ordinal) && numeroCopie != doc1 && Hex(archiveCopie) == Hex(archive1)
               && modeles.Modeles is [{ Type: "GEDJUD", Libelle: "GED judiciaire", Sujet: "Documents du greffe" }]
               && editionsDiffusees == $"EMISSION_SIMPLE|0|1|E|Maître Paul MANDATAIRE|paul.mandataire@etude.example|Jugement d'ouverture|PROC_COLL|{Pc}|GEDJUD|paul.mandataire@etude.example|Jugement d'ouverture|Veuillez trouver le jugement.|GEDJUD|archives@banc.example ; "
                                     + $"EMISSION_SIMPLE|0|1|E|Tribunal du banc|tribunal@banc.example|Jugement d'ouverture|PROC_COLL|{Pc}|GEDJUD|tribunal@banc.example|Jugement d'ouverture|Veuillez trouver le jugement.|GEDJUD|archives@banc.example"
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM sed.DocumentGed") == "11",
            $"SED-010 CA04 : diffusé à deux destinataires -- une copie du document (mêmes octets, son propre numéro), une édition d'émission simple par "
            + $"destinataire (sans impression, par courriel, émise, entité source de l'affaire, modèle) et son courriel préparé (objet et texte saisis, "
            + $"type et copie du modèle) ({diffusion.Message} ; {editionsDiffusees})");
        var demandeDiffusion = await Valeur(b.Greffe.Connexion, """
            SELECT STRING_AGG(CONCAT(d.DMND_ETAT_DEMANDE, '|', d.DMND_NOM, '|', d.DMND_NUM_INDICATIF, '|', d.DMND_LES_NUMEROS, '|', s.DSSDM_CODE_SEQUENCEUR, ':', s.DSSDM_VALEUR_SEQUENCEUR, '|',
                n.Editions), ' ; ') FROM v2.DEMANDE AS d LEFT JOIN v2.DOSSIER_DEMANDE AS s ON s.DSSDM_ID_DMND = d.DMND_ID_DMND
            CROSS APPLY (SELECT COUNT(*) AS Editions FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = d.DMND_ID_DMND) AS n
            WHERE d.DMND_CODE_PROSS = 'GEDJUD_EDITION'
            """);
        exiger(demandeDiffusion == $"V||||:|0 ; V|BANC GED|{NumeroPc}|{NumeroPc}|2P:{Pc}|2",
            $"SED-010 : la diffusion écrit la demande du processus, sans nom ni affaire, puis UNE demande GEDJUD_EDITION validée pour l'affaire, ses deux éditions dessous, aucune pour les refus (3884948 de RIG_DEV) ({demandeDiffusion})");
        var passage = await app.Services.GetRequiredService<EnvoiDesDocuments>().PasserAsync(Greffe, DateTime.Now.AddMinutes(10), CancellationToken.None);
        var courriels = Directory.Exists(depot) ? Directory.GetFiles(depot, "*.eml", SearchOption.AllDirectories).Select(File.ReadAllText).ToList() : [];
        exiger(passage.Envoyes == 2 && courriels.Count >= 1 && courriels.Any(m => m.Contains("paul.mandataire@etude.example", StringComparison.Ordinal))
               && courriels.Any(m => m.Contains("tribunal@banc.example", StringComparison.Ordinal)) && courriels.All(m => m.Contains("greffe@banc.example", StringComparison.Ordinal)),
            $"SED-010 CA04 : le passage de la file des courriels (lot 14) les envoie : canal simulé, {courriels.Count} courriel(s) dans la boîte de dépôt "
            + $"({passage.Envoyes} envoyé(s), {passage.Erreurs} erreur(s) : {string.Join(" ", passage.Messages)})");

        // ================================================================ SED-011 : controler le stockage des documents ranges.
        // L'archive de l'ancienne notification change apres son rangement : son empreinte ne correspond plus.
        await Executer(b.Greffe.Connexion, "UPDATE v2.GED_RIG SET GDRG_FICHIER = @f WHERE GDRG_NUM_DOCUMENT = @n",
                       ("@f", Zip($"{docAncien}.pdf", assignation.Concat(Encoding.ASCII.GetBytes("%% ajout")).ToArray())), ("@n", docAncien));
        var tranche1 = await Poster(http, RoutesGed.Controle, new DemandeControleGed(false, 4));
        var (_, lu1) = await Lire<ControleGedLu>(http, RoutesGed.Pour(RoutesGed.Controle, Greffe));
        var tranche2 = await Poster(http, RoutesGed.Controle, new DemandeControleGed(false, 50));
        var (_, lu2) = await Lire<ControleGedLu>(http, RoutesGed.Pour(RoutesGed.Controle, Greffe));
        var etatRien = await EtatAsync(b);
        var rien = await Poster(http, RoutesGed.Controle, new DemandeControleGed(false, 50));
        exiger(tranche1.Statut == HttpStatusCode.OK && lu1 is { Documents: 4, Reste: true, DocumentsRanges: 11 }
               && tranche2.Statut == HttpStatusCode.OK && lu2 is { Documents: 7, Reste: false } && lu2.DernierDocument > lu1.DernierDocument
               && Refus(rien) == "Aucun document rangé depuis le dernier contrôle : « Reprendre de zéro » contrôle à nouveau toute la GED."
               && await EtatAsync(b) == etatRien,
            $"SED-011 CA03 : par tranches -- « Poursuivre » contrôle 4 documents puis reprend après le dernier (les 7 autres) ; plus rien de neuf : refusé "
            + $"({lu1?.Documents}/{lu1?.Reste} puis {lu2?.Documents}/{lu2?.Reste} ; {Refus(rien)})");

        var complet = await EcranControleVidiged.ControlerAsync(client, Greffe, reprendre: true);
        var vueStockage = await EcranControleVidiged.StockageAsync(client, Greffe);
        var c = vueStockage.Controle;
        string Anomalie(string numero) => c?.Anomalies.FirstOrDefault(a => a.Numero == numero) is { } x ? $"{x.Nature}: {x.Detail}" : "aucune";
        exiger(complet.Fait && c is { Documents: 11, Presents: 8, Lisibles: 6, Reste: false } && c.Anomalies.Length == 5
               && await DernierJournalAsync(b) == $"a cree|GED du greffe|document-ged|{c.Id}"
               && new[] { doc1, doc2, docPrev, docRecu, docRcs, docCopie }.All(n => Anomalie(n) == "aucune"),
            $"SED-011 CA01 : « Reprendre de zéro » relit les 11 documents rangés : 8 présents, 6 présents et lisibles, enregistré et au journal ; aucun "
            + $"document lisible n'est signalé ({complet.Message})");
        exiger(Anomalie(docAncien) == "ALTERE: Le fichier a changé depuis son rangement : son empreinte SHA-256 n'est plus la même.",
            $"SED-011 CA02 : une archive changée depuis son rangement est « altérée » ({Anomalie(docAncien)})");
        exiger(Anomalie(docVide) == "ABSENT: La GED n'a que la référence du document, sans son fichier."
               && Anomalie(docFaux) == "ILLISIBLE: Le fichier annoncé « pdf » n'en est pas un : son contenu ne commence pas comme un PDF."
               && Anomalie(docRef).StartsWith("VIDIGED: Repris de RIG v2 : son fichier est encore dans VidiGED (base DEPOT", StringComparison.Ordinal)
               && Anomalie(GuidSansCopie.ToString().ToUpperInvariant()).StartsWith("VIDIGED: Repris de RIG v2 : son fichier est encore dans VidiGED (base JUDICIAIRE", StringComparison.Ordinal),
            $"SED-011 CA02 : les autres anomalies sont nommées -- absent (la référence seule), illisible (un « PDF » qui n'en est pas un), encore dans "
            + $"VidiGED (base DEPOT, base JUDICIAIRE) ({Anomalie(docVide)} ; {Anomalie(docFaux)})");
        var fichierAltere = await GedGreffeFichier(http, docAncien);
        exiger(fichierAltere is { Contenu: null, Motif: "Le fichier a changé depuis son rangement : son empreinte SHA-256 n'est plus la même." },
            $"SED-011 CA02 : la même règle à l'ouverture : le document altéré ne s'ouvre pas, son motif est dit ({fichierAltere?.Motif})");
        exiger(vueStockage is { Mode: "serveur" } && c!.Anomalies.Select(a => a.Nature).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(["ABSENT", "ALTERE", "ILLISIBLE", "VIDIGED", "VIDIGED"]),
            $"SED-011 CA04 : l'écran « Contrôle des scans » lit par son pont le dernier contrôle et ses anomalies, et le lance ({vueStockage.Mode}, {c?.Anomalies.Length} anomalie(s))");
    }

    private static async Task<FichierGedLu?> GedGreffeFichier(HttpClient http, string numero)
        => (await Lire<FichierGedLu>(http, RoutesGed.Pour(RoutesGed.Fichier, Greffe, numero))).Lu;
}

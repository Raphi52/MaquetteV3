using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using UglyToad.PdfPig;

// ============================================================ LE BANC DES LETTRES RECOMMANDEES (lot 8 du plan-78e3a1ea, 20/12/2026)
// TRA-009 (saisir une lettre recommandee et l'editer sur l'imprime de La Poste), TRA-010 (editer le bordereau des recommandes a remettre a
// La Poste), TRA-011 (enregistrer le retour d'un recommande) et TRA-012 (traiter un courrier revenu NPAI), R\carnet\socle-transverse.json.
// Et SED-015 CA05 (lot 35) : une lettre recommandee saisie pour un greffe de Mayotte a 21:30 UTC est datee du lendemain 00:30, son heure.
// Les CAxx sont DEDUITS DES SOURCES V2 et numerotes par le lot (le carnet n'est pas sur ce poste, decision du chef) : « a recaler sur le
// carnet », liste dans docs/reconstruction/transverse-recommandes.md. Un controle par critere, qui cite son id ; tout refus a son jumeau accepte.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si le code etait faux :
//   - les VRAIES maquettes La Poste de RIG_DEV (3801_JLRAR, 3801_JLR) : sans le flux EDIT_LRAR, l'imprime sort sans numero ;
//   - les compteurs LRARN et LRN de la copie de dev (annee 2000, « 2C » / « 2D ») : un numero sans cle, ou de la mauvaise serie, se voit ;
//   - un destinataire vide entre deux pleins, deux exemplaires, une adresse de 4 lignes, 21 destinataires, une plage de LR non commandee ;
//   - des plis du jour emis par RIG v2, un pli simple, un pli de la veille, un pli resume, 1 000 plis d'un autre jour ;
//   - des courriers revenus d'un dossier vivant, radie, cesse, et une lettre sans dossier ;
//   - deux agents : toutes les fonctions (JLR, BORDLR, RETOURLRAR, NPAI), aucune.
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), sa base jetable (BaseJetable), supprimee en sortie : base commune et base
// V3 du greffe T008 a la fois, toutes les migrations jouees, les tables v2.* aux types de RIG_DEV (sys.columns de la copie de dev, 20/12/2026).

// fix-ok: causes mesurees des retouches du banc (20/12/2026) -- un bit lu « 0 » par CONCAT et non « False », un numero de pli du jeu recopie a 12
// chiffres au lieu de 13, une raison sociale de banc plus longue que celle de RIG_DEV (30 caracteres) qui debordait sur la case « Client », et
// PdfPig qui entrelace les mots des cases voisines (le nombre de lettres declarees se lit par sa position, plus par l'ordre du texte).
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string Greffe = "T008";
const string Agent = @"AMITEL\banc.agent";      // BANC Agent, IdV2 101 : JLR, BORDLR, RETOURLRAR, NPAI
const string Limite = @"AMITEL\banc.limite";    // NODROIT Zoe, IdV2 104 : aucune fonction
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var aujourdhui = DateTime.Today;
var sortiePdf = Array.IndexOf(args, "--pdf") is var iPdf and >= 0 ? args.ElementAtOrDefault(iPdf + 1) : null;
if (sortiePdf is not null) Directory.CreateDirectory(sortiePdf);

await using var b = await BaseJetable.CreerAsync("TransverseRecommandesCheck");
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));

async Task Sql(string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
async Task<string> Val(string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
}
static byte[] Zip(string nom, byte[] contenu)
{
    using var m = new MemoryStream();
    using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
    using (var e = z.CreateEntry(nom).Open()) e.Write(contenu);
    return m.ToArray();
}
static string Texte(byte[] pdf)
{
    using var lu = PdfDocument.Open(pdf);
    return string.Join("\n", lu.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
}
// Le nombre de lettres declarees que la derniere page du bordereau imprime dans sa case « Nombre de lettres déclarées pour ce dépôt » : le
// nombre pose sous le mot « Nombre », a la meme marge (PdfPig range les mots par ligne et entrelace les cases voisines : l'ordre ne dit rien).
static string Declarees(byte[] pdf)
{
    using var lu = PdfDocument.Open(pdf);
    var mots = lu.GetPage(lu.NumberOfPages).GetWords().ToList();
    if (mots.FirstOrDefault(m => m.Text == "Nombre") is not { } nombre) return "";
    return mots.Where(m => Regex.IsMatch(m.Text, @"^\d+$") && Math.Abs(m.BoundingBox.Left - nombre.BoundingBox.Left) < 3
                           && m.BoundingBox.Bottom < nombre.BoundingBox.Bottom && nombre.BoundingBox.Bottom - m.BoundingBox.Bottom < 40)
               .OrderByDescending(m => m.BoundingBox.Bottom).Select(m => m.Text).FirstOrDefault() ?? "";
}
static int Pages(byte[] pdf)
{
    using var lu = PdfDocument.Open(pdf);
    return lu.NumberOfPages;
}
static string Serre(string s) => Regex.Replace(s, @"\s+", "");
static string Formate(string n) => n.Length == 13 ? $"{n[..2]} {n[2..5]} {n[5..8]} {n[8..12]} {n[12..]}" : n;

// ============================================================ 0. LA BASE : comptes et fonctions, tables V2, compteurs, maquettes, jeu

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('T008', 'GREF', N'Greffe');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseRecommandes'), ('LIMITE', 'Banc : admis sans fonction');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', 'T008', s.Id, 0
    FROM (VALUES (101, 'banc.agent', 'BANC', 'Agent', 'BAGT'), (104, 'banc.limite', 'NODROIT', 'Zoe', 'ZNOD')) AS v (IdV2, Compte, Nom, Prenom, Abrege)
    CROSS JOIN soc.Service s;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = 'banc.agent' THEN 'BANC' ELSE 'LIMITE' END FROM soc.Compte;
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
    SELECT v.Code, v.Libelle, 'DLL' FROM (VALUES ('JLR', N'Éditer un LR ou LRAR'), ('BORDLR', 'Edition bordereau LR'), ('RETOURLRAR', 'Retour LRAR'),
        ('NPAI', 'NPAI : Traitement des courriers NPAI'), ('LRAR', 'LRAR : Saisir une lettre recommandée pour un dossier')) v (Code, Libelle)
    WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'JLR'), ('BANC', 'BORDLR'), ('BANC', 'RETOURLRAR'), ('BANC', 'NPAI'), ('BANC', 'LRAR');

    CREATE TABLE v2.MODE_ARRIVEE (R_MODEARRIVE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_MODEARRIVE_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_MODEARRIVE_SYNONYME varchar(16) NOT NULL, R_MODEARRIVE_UTILISABLE_SAISIE bit NOT NULL);
    INSERT INTO v2.MODE_ARRIVEE VALUES ('PTT', 'Courrier', 'PTT', 1), ('AUT', 'Autre', 'AUT', 1);
    CREATE TABLE v2.ARRIVEE (ARRV_ID_ARRV int IDENTITY(7069000, 1) NOT NULL PRIMARY KEY, ARRV_NUM_ARRIVEE varchar(11) NULL, ARRV_MODE_ARRIVEE varchar(5) NOT NULL,
        ARRV_DATEHEURE datetime NULL, ARRV_NOM varchar(255) NULL, ARRV_REFERENCES varchar(35) NULL, ARRV_PAIEMENT_JOINT bit NOT NULL DEFAULT (0),
        ARRV_CASE_COURRIER varchar(10) NULL);
    CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(5499000, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NULL, AFFRE_ID_UTLST_EN_COURS int NULL);
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(7032000, 1) NOT NULL PRIMARY KEY, DMND_ID_CTGR int NULL, DMND_ID_UTLST int NULL, DMND_ID_ARRV int NULL,
        DMND_ID_DSRCS int NULL, DMND_ID_DMND_INHIBITRICE int NULL, DMND_ID_AFFRE int NULL, DMND_ID_DMND_MERE int NULL, DMND_ID_AUTRE int NULL,
        DMND_ID_ADRBS int NULL, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL, DMND_NUM_INDICATIF varchar(14) NULL,
        DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL DEFAULT (0), DMND_CODE_PROSS varchar(40) NULL, DMND_LIBELLE varchar(70) NULL,
        DMND_LIBELLE_ECRAN varchar(35) NULL, DMND_NUM_LIAISON varchar(14) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_LES_NUMEROS varchar(128) NULL,
        DMND_INHIBEE bit NOT NULL DEFAULT (0), DMND_DATE_VALIDATION datetime NULL, DMND_DATE_CREATION datetime NULL DEFAULT (getdate()),
        DMND_DATE_MODIFICATION datetime NULL, DMND_FOCUS bit NULL, DMND_INTERROMPU varchar(max) NULL, DMND_ARRIVEE_SAISIE bit NOT NULL DEFAULT (0),
        DMND_EDITION bit NOT NULL DEFAULT (0), DMND_ETAT_PROSS varchar(3) NULL, DMND_TEXTE_PARAMETRE varchar(max) NULL, DMND_ID_ACTRC int NULL);
    CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_LRPGN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LRPGN_ID_DMND int NULL, LRPGN_ID_UTLST int NULL,
        LRPGN_DATE_EFFECTIVE datetime NOT NULL, LRPGN_NUM_LIGNE int NOT NULL, LRPGN_HEURE_DEBUT_SAISIE datetime NULL, LRPGN_HEURE_FIN datetime NULL,
        LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NOT NULL, LRPGN_SERVEUR_APPLI varchar(255) NULL);
    CREATE TABLE v2.MODELE_PROCESSUS (MDPRC_ID_MDPRC int IDENTITY(1, 1) NOT NULL PRIMARY KEY, MDPRC_CODE_PROSS varchar(40) NOT NULL, MDPRC_LIBELLE varchar(255) NULL);
    INSERT INTO v2.MODELE_PROCESSUS (MDPRC_CODE_PROSS, MDPRC_LIBELLE) VALUES ('SDCA', N'Surveillances des dépôts de comptes annuels'),
        ('JLR', N'Edition de LR et LRAR'), ('NPAI', N'Traitement des NPAI');
    CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3980001, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_DATE_CREATION datetime NULL,
        DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
        DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL, DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL,
        DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL, DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL,
        DMNED_BLOC_ADRESSE_DESTINATAIRE text NULL, DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL,
        DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL, DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_LIBELLE_SOURCE varchar(100) NULL,
        DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_UTILISATEUR varchar(32) NULL, DMNED_INTERLOCUTEUR varchar(32) NULL, DMNED_TYPE_PAPIER varchar(10) NULL,
        DMNED_RECTO_VERSO bit NULL, DMNED_NUM_LRAR varchar(50) NULL, DMNED_MODE_ENVOI int NULL, DMNED_DATE_PRE_EMISSION datetime NULL,
        DMNED_NUM_GROUPE varchar(50) NULL, DMNED_RESUME bit NULL, DMNED_HAS_NUMLRAR bit NOT NULL DEFAULT (0), DMNED_MEDIA varchar(10) NULL,
        DMNED_ETAT_EMISSION varchar(1) NULL, DMNED_GROUPAGE_AUTOMATIQUE bit NULL);
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL, PRMED_LIBELLE_DOCUMENT varchar(100) NULL,
        PRMED_TYPE_GENERATION varchar(32) NULL, PRMED_LISTE varchar(max) NULL, PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_CODE_ENTITE_SOURCE varchar(16) NULL,
        PRMED_CODE_PROCESSUS varchar(40) NULL, PRMED_IMPRESSION bit NULL, PRMED_AFFICHER_AVANT_IMPRESSION bit NULL, PRMED_LOT varchar(255) NULL,
        PRMED_TYPE_PAPIER varchar(10) NULL, PRMED_RECTO_VERSO bit NULL, PRMED_NOMBRE_EXEMPLAIRES int NULL);
    -- Les trois parametres de RIG_DEV (PARAMETRE_EDITION, lus le 20/12/2026).
    INSERT INTO v2.PARAMETRE_EDITION VALUES
        ('JLRAR', N'Imprimé LRAR La Poste', N'Imprimé LRAR La Poste', 'FUSION_RIG', NULL, '3801_JLRAR', 'EVT_PROC', 'EDIT_LRAR', 1, 0, 'LRAR_USER', 'LRAR', 0, 1),
        ('JLR', N'Imprimé LR La Poste', N'Imprimé LR La Poste', 'FUSION_RIG', NULL, '3801_JLR', 'EVT_PROC', 'EDIT_LRAR', 1, 0, NULL, 'LRAR', 1, 1),
        ('BORD_LRAR', 'BORDEREAU DE LETTRES RECOMMANDEES AVEC AR', NULL, 'FUSION_CRYSTAL', NULL, 'BORDLRAR_LOT2', NULL, NULL, 1, 0, NULL, NULL, NULL, NULL);
    CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(50) NOT NULL PRIMARY KEY, LRARI_DATE_RECEPTION datetime NULL, LRARI_TYPE varchar(10) NOT NULL,
        LRARI_TYPE_DATE varchar(20) NULL, LRARI_SLN_CITATION bit NOT NULL, LRARI_ID_ENVELOPPE int NULL);
    CREATE TABLE v2.PARAM_LRAR_INFOS (PRMLI_CODE varchar(20) NOT NULL PRIMARY KEY, PRMLI_LIBELLE varchar(100) NULL, PRMLI_A_GERER bit NOT NULL);
    INSERT INTO v2.PARAM_LRAR_INFOS VALUES ('INCOMPLET', N'Incomplet reçu le', 1), ('NON_RECLAME', N'Non réclamé reçu le', 1), ('NPAI', N'NPAI reçu le', 1),
        ('PAS_ENVOYE', N'Non envoyé le', 0), ('PLI_PERDU', N'pli réclamé déclaré perdu par la poste', 1), ('RECEPTION', N'Reçu le', 1),
        ('REFUSE', N'Refusé reçu le', 1);
    CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3980001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
        GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(255) NULL, GDRG_REFERENCE varchar(100) NULL,
        GDRG_LOGIN_NT_ARCHIVAGE varchar(50) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_NB_PAGE int NULL);
    CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL PRIMARY KEY, MQTT_LIBELLE varchar(255) NULL, MQTT_NUM_DOCUMENT_DOCX varchar(50) NULL);
    CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(255) NULL, PRMED_NOM_MAJ varchar(255) NULL, PRMED_DE_NOM_MIN varchar(255) NULL,
        PRMED_DE_NOM_MAJ varchar(255) NULL, PRMED_VILLE_MIN varchar(255) NULL, PRMED_VILLE_MAJ varchar(255) NULL, PRMED_DE_VILLE_MIN varchar(255) NULL,
        PRMED_DE_VILLE_MAJ varchar(255) NULL, PRMED_ABREGE_MIN varchar(255) NULL, PRMED_ABREGE_MAJ varchar(255) NULL, PRMED_ADRESSE_MIN varchar(255) NULL,
        PRMED_ADRESSE_MAJ varchar(255) NULL, PRMED_ADRESSE_ENTETE1 varchar(255) NULL, PRMED_ADRESSE_ENTETE2 varchar(255) NULL,
        PRMED_TELEPHONE varchar(255) NULL, PRMED_TELECOPIE varchar(255) NULL, PRMED_ADRESSE_TRIBUNAL varchar(255) NULL);
    INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
        'Grenoble', 'GRENOBLE', 'Greffe du Tribunal de Commerce de Grenoble', 'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE',
        'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE', 'Palais de Justice Place Firmin Gautier - 38019 GRENOBLE CEDEX 1', '04.56.58.50.50', '04.56.58.50.00', 'Place Firmin Gautier');
    CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL, R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL,
        R_CODEGREFFE_NUM_VOIE varchar(15) NULL, R_CODEGREFFE_COMPLEMENT_NO varchar(7) NULL, R_CODEGREFFE_TYPE_VOIE varchar(4) NULL, R_CODEGREFFE_NOM_VOIE varchar(70) NULL,
        R_CODEGREFFE_BOITE_POSTALE varchar(7) NULL, R_CODEGREFFE_CODE_POSTAL varchar(10) NULL, R_CODEGREFFE_LOCALITE_POSTALE varchar(70) NULL);
    INSERT INTO v2.CODE_GREFFE VALUES ('T008', 'C', 'GTC Banc', NULL, NULL, 'PL', 'FIRMIN GAUTIER', '150', '38019', 'GRENOBLE CEDEX 1');
    CREATE TABLE v2.TYPE_VOIE (R_TYPEVOIE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_TYPEVOIE_LIBELLE_ECRAN varchar(35) NULL);
    INSERT INTO v2.TYPE_VOIE VALUES ('PL', 'PLACE');
    CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NULL,
        R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NULL);
    INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');
    CREATE TABLE v2.INFO_GREFFE (CODE_GREFFE varchar(4) NULL, LRAR_RAISON_SOCIALE varchar(100) NULL, LRAR_SITE_DEPOT varchar(100) NULL,
        LRAR_NUM_COCLICO varchar(20) NULL, LRAR_NUM_CPTE_SUIVI varchar(20) NULL);
    -- La raison sociale et le site de depot de RIG_DEV (INFO_GREFFE, lus le 20/12/2026).
    INSERT INTO v2.INFO_GREFFE VALUES ('T008', 'GREFFE DU TRIBUNAL DE COMMERCE', 'SASSENAGE CTC', '0000123456', '987654');

    -- Les compteurs : DMD et ARRD comme le banc du lot 6 ; LRARN et LRN tels que la copie de dev les porte (num.Compteur, 20/12/2026).
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
    INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
    VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), N'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
    INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono, GestionRendus) VALUES
        ('LRARN', 2000, 0, N'Lettre recommandée nationale avec AR', 'LC', 4, '2C', 10, 347092931, 347399334, 1),
        ('LRN', 2000, 0, N'Lettre recommandée nationale sans AR', 'LC', 4, '2D', 10, 111014223, 111014305, 1);
    """);

// Depuis REF-001 (origin 114904f0, dans main au lot 29), l'expediteur et le n° Coclico du bordereau, l'adresse du greffe et son type sont lus
// dans ref.InformationGreffe, ref.Greffe, ref.TypeVoie (GreffeEditions.ExpediteurAsync), que l'import a sens unique remplit depuis la V2 : les
// lignes V2 du jeu ci-dessus y passent par le vrai moteur et ses regles (lot 30 du plan-78e3a1ea, tests/Communs/ImportReferentiels.cs).
await ImportReferentiels.ImporterAsync(b.Connexion, "TYPE_GREFFE", "TYPE_VOIE", "CODE_GREFFE", "INFO_GREFFE");
// Les copies que la V3 ne lit plus sont retirees : un code revenu a v2.INFO_GREFFE perdrait l'expediteur. Depuis le lot 34, CODE_GREFFE et
// TYPE_GREFFE aussi : les champs du greffe dans les documents (DonneesEdition.cs) se lisent dans ref.Greffe et ref.TypeGreffe (GreffeEditions.TribunalAsync).
await Sql("DROP TABLE v2.INFO_GREFFE, v2.TYPE_VOIE, v2.CODE_GREFFE, v2.TYPE_GREFFE;");

// Les maquettes La Poste de RIG_DEV (MAQUETTE 3801_JLRAR et 3801_JLR, leur .docx de GED_RIG), dans la GED du banc.
foreach (var code in new[] { "3801_JLRAR", "3801_JLR" })
{
    var numero = Guid.NewGuid().ToString().ToUpperInvariant();
    await Sql("""
        INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
        VALUES (@n, 'docx', @f, @nom, 'MAQUETTE.MQTT_NUM_DOCUMENT_DOCX', 'banc', SYSDATETIME());
        INSERT INTO v2.MAQUETTE (MQTT_CODE_MAQUETTE, MQTT_LIBELLE, MQTT_NUM_DOCUMENT_DOCX) VALUES (@c, @c, @n);
        """, ("@n", numero), ("@f", Zip($"maquetteOri{code}.v2.docx", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Maquettes", code + ".docx")))),
        ("@nom", $"maquetteOri{code}.v2.docx"), ("@c", code));
}

// Le jeu : quatre dossiers RCS (vivant, radie, cesse, vivant sans adresse), leurs courriers partis, et des plis emis par RIG v2.
await LiensDuJeu.PoserAsync(b.Connexion, () => Sql("""
    SET IDENTITY_INSERT rcs.Adresse ON;
    INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
        (3980401, '12', 'RUE', 'DU BANC', '38000', 'GRENOBLE', 'FRA'),
        (3980402, '3', 'AV', 'DES RADIES', '38100', 'GRENOBLE', 'FRA'),
        (3980403, '8', 'BD', 'DES CESSES', '38400', 'SAINT-MARTIN-D''HERES', 'FRA');
    SET IDENTITY_INSERT rcs.Adresse OFF;
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature) VALUES (3980301, 'Physique'), (3980302, 'Morale'), (3980303, 'Morale'), (3980304, 'Morale');
    SET IDENTITY_INSERT rcs.Personne OFF;
    SET IDENTITY_INSERT rcs.Identite ON;
    INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
        (3980301, 3980301, 3980401, '418900008', 'La SAS', 'VIVANTE BANC', 'SAS'),
        (3980302, 3980302, 3980402, '418900016', NULL, 'RADIEE BANC', 'SARL'),
        (3980303, 3980303, 3980403, '418900024', NULL, 'CESSEE BANC', 'SARL'),
        (3980304, 3980304, NULL, '418900032', NULL, 'SANS ADRESSE BANC', 'SAS');
    SET IDENTITY_INSERT rcs.Identite OFF;
    SET IDENTITY_INSERT rcs.Dossier ON;
    INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation, DateCessation) VALUES
        (3980201, 3980301, 'B1', '2020B08001', '418900008', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0, NULL, NULL),
        (3980202, 3980302, 'B1', '2020B08002', '418900016', '20200115', 'C', 0, '20200115', '5', 0, 0, 0, 0, 0, '20251001', NULL),
        (3980203, 3980303, 'B1', '2020B08003', '418900024', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0, NULL, '20250601'),
        (3980204, 3980304, 'B1', '2020B08004', '418900032', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0, NULL, NULL);
    SET IDENTITY_INSERT rcs.Dossier OFF;
    -- Les courriers partis : une relance SDCA du dossier vivant (action RCS 904743, sa LRAR 2C03473990410), du radie, du cesse, du sans-adresse.
    INSERT INTO v2.DEMANDE (DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_VALIDATION, DMND_TEXTE_PARAMETRE, DMND_ID_DSRCS, DMND_ID_ACTRC)
    VALUES ('D2699900001', 'VIVANTE BANC', 'V', 'SDCA', '20261201', 'IDDemandeSDCA=4807861;IDUtilisateur=173', 3980201, 904743),
           ('D2699900002', 'RADIEE BANC', 'V', 'SDCA', '20261202', NULL, 3980202, NULL),
           ('D2699900003', 'CESSEE BANC', 'V', 'SDCA', '20261203', NULL, 3980203, NULL),
           ('D2699900004', 'SANS ADRESSE BANC', 'V', 'SDCA', '20261204', 'LstIdExer=11,12', 3980204, NULL);
    INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_SLN_CITATION) VALUES ('2C03473990410', 'LRAR', 0);
    INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMND, DMNED_DATE_CREATION, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
        DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_NUM_LRAR, DMNED_DATE_PRE_EMISSION, DMNED_RESUME, DMNED_UTILISATEUR)
    SELECT DMND_ID_DMND, '20261201', 'E', 'Relance SDCA en LRAR', 'La SAS VIVANTE BANC', '12 RUE DU BANC|38000 GRENOBLE', '2C03473990410', '20261201 10:00', 0, 'banc'
    FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2699900001';
    """));

// Les plis que RIG v2 a emis AUJOURD'HUI (DMNED_DATE_PRE_EMISSION) : deux LRAR (au bordereau), un LR simple et un LRAR resume (pas au bordereau) ;
// un LRAR emis HIER (pas au bordereau du jour) ; 1 000 LRAR emis le 01/06/2026 (le seuil de RIG v2).
await Sql("""
    INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_SLN_CITATION) VALUES
        ('2C03473980011', 'LRAR', 0), ('2C03473980028', 'LRAR', 0), ('2D01110140010', 'LR', 0), ('2C03473980035', 'LRAR', 0), ('2C03473980042', 'LRAR', 0);
    INSERT INTO v2.DEMANDE_EDITION (DMNED_DATE_CREATION, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
        DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_NUM_LRAR, DMNED_DATE_PRE_EMISSION, DMNED_RESUME, DMNED_UTILISATEUR) VALUES
        (@hier, 'E', 'Convocation', 'Maître EMIS UN', '1 RUE V2|38000 GRENOBLE', '2C03473980011', DATEADD(hour, 9, @jour), 0, 'banc'),
        (@hier, 'E', 'Convocation', 'Maître EMIS DEUX', '2 RUE V2|38000 GRENOBLE', '2C03473980028', DATEADD(hour, 15, @jour), 0, 'banc'),
        (@hier, 'E', 'Notification', 'Monsieur SIMPLE', '3 RUE V2|38000 GRENOBLE', '2D01110140010', DATEADD(hour, 10, @jour), 0, 'banc'),
        (@hier, 'E', 'Notification', 'Monsieur RESUME', '4 RUE V2|38000 GRENOBLE', '2C03473980035', DATEADD(hour, 11, @jour), 1, 'banc'),
        (@hier, 'E', 'Notification', 'Madame HIER', '5 RUE V2|38000 GRENOBLE', '2C03473980042', DATEADD(hour, 16, @hier), 0, 'banc');
    INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_SLN_CITATION)
    SELECT '2C9' + RIGHT('000000000' + CONVERT(varchar(10), n), 9) + '0', 'LRAR', 0
    FROM (SELECT TOP (1000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects a CROSS JOIN sys.all_objects b) x;
    INSERT INTO v2.DEMANDE_EDITION (DMNED_DATE_CREATION, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
        DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_NUM_LRAR, DMNED_DATE_PRE_EMISSION, DMNED_RESUME, DMNED_UTILISATEUR)
    SELECT '20260601', 'E', 'Masse', 'DESTINATAIRE ' + LRARI_NUM_LRAR, 'RUE|38000 GRENOBLE', LRARI_NUM_LRAR, '20260601 12:00', 0, 'banc'
    FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR LIKE '2C9%';
    """, ("@jour", aujourdhui), ("@hier", aujourdhui.AddDays(-1)));

// Le greffe T008 au catalogue : sa base V3 est cette base jetable.
var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
await Sql("INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
          "VALUES (@c, N'Greffe du banc des recommandés', @s, 'RIG_BANC_T008', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
          ("@c", Greffe), ("@s", instance), ("@v3", b.Nom));
var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
authentification.Remove("Data Source");

// LRAR (lot 7 du plan-9ec7f16d) : ce que la lettre d'un dossier lit et ecrit -- l'inscrit PM ou PP du dossier, son etablissement, et les tables du processus LRAR de
// RIG v2 aux types de RIG_DEV. Le siege du dossier radie est a l'etranger ; le vivant est une societe (un ancien siege supprime, le nouveau), le cesse une personne physique.
await Sql("""
    CREATE TABLE v2.INSCRIT_PM (INSPM_ID_INSPM int NOT NULL PRIMARY KEY, INSPM_ID_DSRCS int NULL, INSPM_DENOMINATION_USAGE varchar(255) NULL);
    CREATE TABLE v2.INSCRIT_PP (INSPP_ID_INSPP int NOT NULL PRIMARY KEY, INSPP_ID_DSRCS int NULL, INSPP_CIVILITE varchar(7) NULL, INSPP_NOM_USAGE varchar(100) NULL,
        INSPP_PATRONYME varchar(100) NULL, INSPP_PRENOM_USAGE varchar(100) NULL, INSPP_PRENOMS_ETAT_CIVIL varchar(100) NULL);
    CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int NOT NULL PRIMARY KEY, ETBLS_ID_DSRCS int NULL, ETBLS_ID_ADRBS int NULL, ETBLS_TYPE_ADRESSE varchar(5) NULL, ETBLS_NUM_ORDRE int NULL,
        ETBLS_SUPPRIME bit NULL);
    CREATE TABLE v2.COLLECTION (CLLCT_ID_CLLCT int IDENTITY(55169, 1) NOT NULL PRIMARY KEY, CLLCT_LIBELLE varchar(70) NULL, CLLCT_DATE_CREATION datetime NULL);
    CREATE TABLE v2.LETTRE_RECOMMANDEE (LTREC_ID_LTREC int IDENTITY(49363, 1) NOT NULL PRIMARY KEY, LTREC_ID_ADRBS int NULL, LTREC_ID_DSRCS int NULL, LTREC_ID_CLLCT int NULL,
        LTREC_NUM_RECOMMANDE varchar(18) NULL, LTREC_DATE datetime NULL, LTREC_CIVILITE varchar(7) NULL, LTREC_NOM varchar(70) NULL, LTREC_PRENOM varchar(35) NULL,
        LTREC_DENOMINATION varchar(70) NULL, LTREC_COMPLEMENT_NOM varchar(70) NULL, LTREC_REFERENCES_1 varchar(15) NULL, LTREC_REFERENCES_2 varchar(15) NULL,
        LTREC_REFERENCES_3 varchar(15) NULL, LTREC_AVEC_ACCUSE_RECEPTION bit NULL, LTREC_TAUX_RECOMMANDATION varchar(2) NULL, LTREC_LETTRE bit NULL);
    CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int IDENTITY(4857792, 1) NOT NULL PRIMARY KEY, INFDS_TRANSMISSION varchar(3) NULL, INFDS_NOM_DESTINATAIRE varchar(255) NULL,
        INFDS_COMPLEMENT_NOM varchar(50) NULL, INFDS_FORMAT_NON_STRUCTURE bit NULL, INFDS_BLOC_ADRESSE varchar(800) NULL, INFDS_CLIENT bit NULL, INFDS_LOT_PRET bit NULL,
        INFDS_LOT_TRANSMIS bit NULL, INFDS_TYPE_ADRESSE varchar(1) NULL);
    CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int IDENTITY(8295670, 1) NOT NULL PRIMARY KEY, LGEDT_ID_DMND int NULL, LGEDT_ID_INFDS int NULL, LGEDT_ID_UTLST int NULL,
        LGEDT_REGLE_DESTINATAIRE varchar(10) NULL, LGEDT_CODE_MODELE_DOC varchar(50) NULL, LGEDT_TRANSMISSION varchar(20) NULL, LGEDT_NUM_ORDRE smallint NULL, LGEDT_NOMBRE smallint NULL,
        LGEDT_ETAT_EDT varchar(1) NULL, LGEDT_ETAT varchar(1) NULL, LGEDT_ETAT_TRS varchar(1) NULL, LGEDT_SCEAU varchar(255) NULL, LGEDT_IMP_BAC varchar(10) NULL);
    INSERT INTO v2.INSCRIT_PM VALUES (3980501, 3980201, 'VIVANTE BANC'), (3980502, 3980202, 'RADIEE BANC');
    INSERT INTO v2.INSCRIT_PP VALUES (3980503, 3980203, 'MR', NULL, 'CESSE', 'Mohamed', 'Mohamed Ali');
    INSERT INTO v2.ETABLISSEMENT VALUES (3980601, 3980201, 3980401, 'EPM', 1, 0), (3980602, 3980201, 3980403, 'SPM', 2, 0), (3980603, 3980201, 3980402, 'SPM', 1, 1),
        (3980604, 3980202, 3980404, 'SPM', 1, 0), (3980605, 3980203, 3980403, 'EPP', 1, 0);
    """);
await LiensDuJeu.PoserAsync(b.Connexion, () => Sql("""
    SET IDENTITY_INSERT rcs.Adresse ON;
    INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (3980404, '1', NULL, 'Rue de la Loi', '1000', 'BRUXELLES', 'BEL');
    SET IDENTITY_INSERT rcs.Adresse OFF;
    """));

// L'horloge du serveur : celle de la machine, sauf le temps du controle SED-015 CA05 (HorlogeBanc).
var horloge = new HorlogeBanc();
await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Critical);
    s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = b.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
    s.Services.AddSingleton<TimeProvider>(horloge);
});
await app.StartAsync();
var http = app.GetTestClient();
http.Timeout = TimeSpan.FromSeconds(180);

async Task<(HttpStatusCode Code, T? Corps, string Brut)> Appeler<T>(HttpMethod verbe, string route, object? corps, string compte) where T : class
{
    var req = new HttpRequestMessage(verbe, route) { Content = corps is null ? null : JsonContent.Create(corps) };
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    var brut = await r.Content.ReadAsStringAsync();
    T? lu = null;
    try { lu = JsonSerializer.Deserialize<T>(brut, json); } catch (JsonException) { }
    return (r.StatusCode, lu, brut);
}
Task<(HttpStatusCode Code, ResultatGeste? Corps, string Brut)> Saisir(SaisieRecommande s, string compte = Agent)
    => Appeler<ResultatGeste>(HttpMethod.Post, RoutesRecommandes.Pour(RoutesRecommandes.Saisir, Greffe), s, compte);
Task<(HttpStatusCode Code, ResultatGeste? Corps, string Brut)> Bordereau(DemandeBordereau d, string compte = Agent)
    => Appeler<ResultatGeste>(HttpMethod.Post, RoutesRecommandes.Pour(RoutesRecommandes.Bordereau, Greffe), d, compte);
Task<(HttpStatusCode Code, ResultatGeste? Corps, string Brut)> Retour(RetourRecommande r, string compte = Agent)
    => Appeler<ResultatGeste>(HttpMethod.Post, RoutesRecommandes.Pour(RoutesRecommandes.Retour, Greffe), r, compte);
Task<(HttpStatusCode Code, CourrierRevenu? Corps, string Brut)> Flasher(string courrier, string compte = Agent)
    => Appeler<CourrierRevenu>(HttpMethod.Get, RoutesRecommandes.CourrierRevenuPour(Greffe, courrier), null, compte);
Task<(HttpStatusCode Code, ResultatGeste? Corps, string Brut)> Traiter(TraitementNpai t, string compte = Agent)
    => Appeler<ResultatGeste>(HttpMethod.Post, RoutesRecommandes.Pour(RoutesRecommandes.Npai, Greffe), t, compte);
Task<(HttpStatusCode Code, DossierDeLettre? Corps, string Brut)> Dossier(string numero, string compte = Agent)
    => Appeler<DossierDeLettre>(HttpMethod.Get, RoutesRecommandes.DossierPour(Greffe, numero), null, compte);
Task<(HttpStatusCode Code, ResultatGeste? Corps, string Brut)> SaisirDossier(SaisieLettreDossier s, string compte = Agent)
    => Appeler<ResultatGeste>(HttpMethod.Post, RoutesRecommandes.Pour(RoutesRecommandes.Dossier, Greffe), s, compte);
async Task<RecommandesDuGreffe?> Liste(DateTime? jour = null)
    => (await Appeler<RecommandesDuGreffe>(HttpMethod.Get, RoutesRecommandes.Pour(RoutesRecommandes.Liste, Greffe) + (jour is { } j ? $"?jour={j:yyyy-MM-dd}" : ""),
                                          null, Agent)).Corps;
async Task<byte[]?> Document(int idEdition)
    => (await Appeler<DocumentEdition>(HttpMethod.Get, RoutesEcransGeneres.DocumentEditionPour(Greffe, idEdition), null, Agent)).Corps?.Contenu;
async Task<Dictionary<string, string>> Edition(int id)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand("SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", cn);
    cmd.Parameters.AddWithValue("@id", id);
    await using var r = await cmd.ExecuteReaderAsync();
    var valeurs = new Dictionary<string, string>();
    if (await r.ReadAsync())
        for (var i = 0; i < r.FieldCount; i++) valeurs[r.GetName(i)] = r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
    return valeurs;
}
// L'empreinte de ce qu'un geste ecrit : un refus doit la laisser telle quelle (aucun numero consomme, rien dans la GED ni au journal).
async Task<string> Empreinte() => await Val("""
    SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE), '/', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '/', (SELECT COUNT(*) FROM v2.LRAR_INFOS), '/',
                  (SELECT COUNT(*) FROM v2.GED_RIG), '/', (SELECT COUNT(*) FROM soc.Journal), '/',
                  (SELECT STRING_AGG(CONCAT(Type, ':', ISNULL(Chrono, -1)), ',') WITHIN GROUP (ORDER BY Type) FROM num.Compteur WHERE Type IN ('LRARN', 'LRN', 'DMD')), '/',
                  (SELECT STRING_AGG(CONCAT(LRARI_NUM_LRAR, '=', ISNULL(LRARI_TYPE_DATE, '-')), ',') WITHIN GROUP (ORDER BY LRARI_NUM_LRAR) FROM v2.LRAR_INFOS
                   WHERE LRARI_NUM_LRAR NOT LIKE '2C9%'), '/',
                  (SELECT STRING_AGG(CONCAT(DMND_ID_DMND, '=', ISNULL(DMND_TEXTE_PARAMETRE, '')), ',') FROM v2.DEMANDE))
    """);
async Task Ecrire(string nom, byte[]? pdf)
{
    if (sortiePdf is not null && pdf is not null) await File.WriteAllBytesAsync(Path.Combine(sortiePdf, nom), pdf);
}
static bool CleValide(string n) => Regex.IsMatch(n, @"^2[CD]\d{11}$");

Console.WriteLine("TRA-009 : saisir une lettre recommandée et l'éditer sur l'imprimé de La Poste");

// ---- CA01 : une LRAR saisie = une demande JLR validee, une edition JLRAR source DEMANDE, un numero LRARN avec sa cle et sa ligne LRAR_INFOS.
var chronoLrar = await Val("SELECT Chrono FROM num.Compteur WHERE Type = 'LRARN'");
var (code1, r1, brut1) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître Jean DUPONT", "12 rue des Lilas\n38000 GRENOBLE", null)]));
var id1 = r1?.Ids.Length == 1 ? int.Parse(r1.Ids[0], CultureInfo.InvariantCulture) : 0;
var e1 = id1 > 0 ? await Edition(id1) : [];
var numero1 = e1.GetValueOrDefault("DMNED_NUM_LRAR", "");
var demande1 = await Val("SELECT CONCAT(DMND_CODE_PROSS, '|', DMND_ETAT_DEMANDE, '|', DMND_NOM, '|', DMND_NUM_DEMANDE) FROM v2.DEMANDE WHERE DMND_ID_DMND = @id",
                         ("@id", e1.GetValueOrDefault("DMNED_ID_DMND", "0")));
Exiger(code1 == HttpStatusCode.OK && r1?.Fait == true && id1 > 0 && demande1.StartsWith("JLR|V|Maître Jean DUPONT|", StringComparison.Ordinal),
       $"TRA-009 CA01 : la saisie crée la demande du processus JLR, validée, au nom du premier destinataire ({code1}, {demande1}, {r1?.Message ?? brut1})");
Exiger(e1.GetValueOrDefault("DMNED_CODE_MAQUETTE") == "3801_JLRAR" && e1.GetValueOrDefault("DMNED_TYPE_GENERATION") == "FUSION_RIG"
       && e1.GetValueOrDefault("DMNED_CODE_ENTITE_SOURCE") == "DEMANDE" && e1.GetValueOrDefault("DMNED_VALEUR_ID_SOURCE") == e1.GetValueOrDefault("DMNED_ID_DMND")
       && e1.GetValueOrDefault("DMNED_DESIGNATION_DESTINATAIRE") == "Maître Jean DUPONT"
       && e1.GetValueOrDefault("DMNED_BLOC_ADRESSE_DESTINATAIRE") == "12 rue des Lilas|38000 GRENOBLE"
       && e1.GetValueOrDefault("DMNED_LIBELLE_SOURCE") == "Maître Jean DUPONT 1-1" && e1.GetValueOrDefault("DMNED_MODE_ENVOI") == "8"
       && e1.GetValueOrDefault("DMNED_LIBELLE_DOCUMENT") == "Imprimé LRAR La Poste" && e1.GetValueOrDefault("DMNED_TYPE_PAPIER") == "LRAR"
       && e1.GetValueOrDefault("DMNED_CODE_PROCESSUS") == "EDIT_LRAR",
       $"TRA-009 CA01 : l'édition reprend le paramètre JLRAR (maquette 3801_JLRAR, FUSION_RIG, papier LRAR, EDIT_LRAR), source la demande, destinataire, bloc « | », libellé « 1-1 », mode d'envoi 8 ({string.Join(" ; ", e1.Where(kv => kv.Key is "DMNED_CODE_MAQUETTE" or "DMNED_CODE_ENTITE_SOURCE" or "DMNED_LIBELLE_SOURCE" or "DMNED_MODE_ENVOI" or "DMNED_BLOC_ADRESSE_DESTINATAIRE").Select(kv => $"{kv.Key}={kv.Value}"))})");
var typeLrar1 = await Val("SELECT CONCAT(LRARI_TYPE, '|', LRARI_SLN_CITATION) FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR = @n", ("@n", numero1));
var chronoLrarApres = await Val("SELECT Chrono FROM num.Compteur WHERE Type = 'LRARN'");
Exiger(CleValide(numero1) && numero1.StartsWith("2C0" + (long.Parse(chronoLrar, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
       && typeLrar1 == "LRAR|0" && long.Parse(chronoLrarApres, CultureInfo.InvariantCulture) == long.Parse(chronoLrar, CultureInfo.InvariantCulture) + 1,
       $"TRA-009 CA01 : le numéro vient de NUM-017 (série LRARN, année 2000, « 2C », clé de La Poste) et sa ligne LRAR_INFOS de type LRAR ({numero1}, {typeLrar1}, compteur {chronoLrar} -> {chronoLrarApres})");

// ---- CA02 : l'imprime La Poste, produit par le moteur commun (document dans la GED, phase « prête à imprimer »), relu.
var pdf1 = id1 > 0 ? await Document(id1) : null;
var texte1 = pdf1 is null ? "" : Texte(pdf1);
await Ecrire("TRA-009-imprime-LRAR.pdf", pdf1);
Exiger(e1.GetValueOrDefault("DMNED_NUM_DOCUMENT_EDITION").Length > 0 && e1.GetValueOrDefault("DMNED_PHASE_TRAITEMENT") == "P"
       && e1.GetValueOrDefault("DMNED_NUM_DOCUMENT_FLUX").Length > 0 && r1?.Editions is [{ Produite: true }],
       $"TRA-009 CA02 : l'imprimé est produit par le moteur commun : document rangé dans la GED, flux EDIT_LRAR rangé, phase P ({e1.GetValueOrDefault("DMNED_PHASE_TRAITEMENT")})");
Exiger(pdf1 is not null && Serre(texte1).Contains(numero1, StringComparison.Ordinal) && texte1.Contains("DUPONT", StringComparison.Ordinal)
       && texte1.Contains("Lilas", StringComparison.Ordinal) && texte1.Contains("38000", StringComparison.Ordinal)
       && Serre(texte1).Contains(Serre("Greffe du Tribunal de Commerce de Grenoble"), StringComparison.Ordinal),
       $"TRA-009 CA02 : le PDF de la vraie maquette 3801_JLRAR, relu, porte le numéro, le destinataire, son adresse et l'expéditeur (le greffe) : « {texte1[..Math.Min(texte1.Length, 220)].Replace('\n', ' ')} »");

// ---- CA03 : les controles de PROC_JLR, au mot pres ; un refus n'ecrit rien et ne consomme aucun numero.
var avant = await Empreinte();
var (cVide, rVide, _) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("", " ", null), new DestinataireRecommande(null, null, 3)]));
var (cDesig, rDesig, _) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître A", "1 rue A", null), new DestinataireRecommande("", "2 rue B", null)]));
var (cAdr, rAdr, _) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître C", "", null)]));
var (c4, r4, _) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître D", "l1\nl2\nl3\nl4", null)]));
var (c21, r21, _) = await Saisir(new SaisieRecommande("LRAR", [.. Enumerable.Range(1, 21).Select(i => new DestinataireRecommande($"D{i}", "rue", null))]));
var (cType, rType, _) = await Saisir(new SaisieRecommande("LETTRE", [new DestinataireRecommande("Maître E", "1 rue E", null)]));
Exiger(cVide == HttpStatusCode.UnprocessableEntity && rVide?.Message == "Vous devez saisir au moins un recommandé",
       $"TRA-009 CA03 : des destinataires laissés vides ne comptent pas : « Vous devez saisir au moins un recommandé » ({rVide?.Message})");
Exiger(cDesig == HttpStatusCode.UnprocessableEntity && rDesig?.Erreurs is [{ Champ: "Destinataire 2 › Désignation", Message: "Saisie désignation" }],
       $"TRA-009 CA03 : désignation vide d'un destinataire à moitié rempli : « Saisie désignation » sur SON champ ({string.Join(" ; ", rDesig?.Erreurs.Select(e => $"{e.Champ}: {e.Message}") ?? [])})");
Exiger(cAdr == HttpStatusCode.UnprocessableEntity && rAdr?.Erreurs is [{ Champ: "Destinataire 1 › Adresse", Message: "Saisie adresse" }]
       && c4 == HttpStatusCode.UnprocessableEntity && r4?.Erreurs.Any(e => e.Message.Contains("3 lignes", StringComparison.Ordinal)) == true,
       $"TRA-009 CA03 : adresse vide « Saisie adresse », adresse de 4 lignes refusée (3 au plus) ({rAdr?.Message} | {r4?.Message})");
Exiger(c21 == HttpStatusCode.UnprocessableEntity && rType?.Fait == false && await Empreinte() == avant,
       $"TRA-009 CA03 : 21 destinataires et une sorte de lettre inconnue refusés ; aucun refus n'écrit ni ne consomme de numéro ({r21?.Message} | {rType?.Message})");

// ---- CA04 : plusieurs destinataires et exemplaires : un numero et un imprime par exemplaire, libelles « n-i » ; un destinataire vide ignore.
var (c3, r3, b3) = await Saisir(new SaisieRecommande("LRAR",
    [new DestinataireRecommande("Société ALPHA", "1 rue Alpha\n38000 GRENOBLE", 2), new DestinataireRecommande("", "", null),
     new DestinataireRecommande("Société GAMMA", "3 rue Gamma\n38000 GRENOBLE", 0)]));
var ids3 = r3?.Ids.Select(i => int.Parse(i, CultureInfo.InvariantCulture)).ToArray() ?? [];
var e3 = new List<Dictionary<string, string>>();
foreach (var i in ids3) e3.Add(await Edition(i));
var libelles3 = string.Join(",", e3.Select(e => e["DMNED_LIBELLE_SOURCE"]));
var numeros3 = e3.Select(e => e["DMNED_NUM_LRAR"]).ToArray();
Exiger(c3 == HttpStatusCode.OK && ids3.Length == 3 && libelles3 == "Société ALPHA 1-1,Société ALPHA 1-2,Société GAMMA 3-1"
       && numeros3.Distinct().Count() == 3 && numeros3.All(CleValide) && e3.Select(e => e["DMNED_ID_DMND"]).Distinct().Count() == 1
       && e3.All(e => e["DMNED_PHASE_TRAITEMENT"] == "P"),
       $"TRA-009 CA04 : 2 exemplaires + 1 (nombre 0 -> 1), le vide ignoré : 3 lettres de la même demande, 3 numéros, 3 imprimés ({libelles3} ; {string.Join(",", numeros3)} ; {r3?.Message ?? b3})");

// ---- CA05 : la lettre SIMPLE : parametre JLR, serie LRN (« 2D »), LRAR_INFOS de type LR, mode 0 ; plage de LR non commandee = refus (jumeau accepte).
await Sql("UPDATE num.Compteur SET Debut = 1 WHERE Type = 'LRN'");
avant = await Empreinte();
var (cPlage, rPlage, _) = await Saisir(new SaisieRecommande("LR", [new DestinataireRecommande("Monsieur SIMPLE", "4 rue Simple", null)]));
var plageRefusee = cPlage == HttpStatusCode.UnprocessableEntity && rPlage?.Message == "Impossible vous n'avez pas commandé de plage de LR" && await Empreinte() == avant;
var (cAvecAr, _, _) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Monsieur AVEC AR", "5 rue AR", null)]));
await Sql("UPDATE num.Compteur SET Debut = 111014223 WHERE Type = 'LRN'");
var listeAvant = await Liste();
var (cLr, rLr, bLr) = await Saisir(new SaisieRecommande("LR", [new DestinataireRecommande("Monsieur SIMPLE", "4 rue Simple\n38000 GRENOBLE", null)]));
var eLr = rLr?.Ids is [var idLrTexte] ? await Edition(int.Parse(idLrTexte, CultureInfo.InvariantCulture)) : [];
var numeroLr = eLr.GetValueOrDefault("DMNED_NUM_LRAR", "");
var pdfLr = rLr?.Ids is [var idLr2] ? await Document(int.Parse(idLr2, CultureInfo.InvariantCulture)) : null;
await Ecrire("TRA-009-imprime-LR.pdf", pdfLr);
Exiger(plageRefusee && cAvecAr == HttpStatusCode.OK && listeAvant?.PlageLrCommandee == true,
       $"TRA-009 CA05 : plage de LR non commandée (compteur LRN qui commence à 1) : la lettre simple est refusée au mot près, la LRAR reste saisissable ({rPlage?.Message})");
Exiger(cLr == HttpStatusCode.OK && numeroLr.StartsWith("2D0111014306", StringComparison.Ordinal) && CleValide(numeroLr)
       && await Val("SELECT LRARI_TYPE FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR = @n", ("@n", numeroLr)) == "LR"
       && eLr.GetValueOrDefault("DMNED_CODE_MAQUETTE") == "3801_JLR" && eLr.GetValueOrDefault("DMNED_MODE_ENVOI") == "0"
       && pdfLr is not null && Serre(Texte(pdfLr)).Contains(numeroLr, StringComparison.Ordinal),
       $"TRA-009 CA05 : la lettre simple prend la série LRN (« 2D »), une ligne LRAR_INFOS « LR », la maquette 3801_JLR, le mode 0 ; son imprimé porte le numéro ({numeroLr} ; {rLr?.Message ?? bLr})");

// ---- CA06 : droits et parametrage : sans la fonction JLR, 403 au message de RIG v2 ; parametre JLRAR absent, refus (rien d'ecrit).
avant = await Empreinte();
var (cDroit, _, bDroit) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître F", "1 rue F", null)]), Limite);
await Sql("UPDATE v2.PARAMETRE_EDITION SET PRMED_CODE = 'JLRAR_OFF' WHERE PRMED_CODE = 'JLRAR'");
var (cParam, rParam, _) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître G", "1 rue G", null)]));
await Sql("UPDATE v2.PARAMETRE_EDITION SET PRMED_CODE = 'JLRAR' WHERE PRMED_CODE = 'JLRAR_OFF'");
Exiger(cDroit == HttpStatusCode.Forbidden && bDroit.Contains("Vous n'êtes pas autorisé à exécuter le processus 'JLR'.", StringComparison.Ordinal)
       && cParam == HttpStatusCode.UnprocessableEntity && rParam?.Message.Contains("JLRAR n'existe pas", StringComparison.Ordinal) == true
       && await Empreinte() == avant,
       $"TRA-009 CA06 : sans la fonction JLR, refus 403 de RIG v2 ; sans paramètre JLRAR, la V3 refuse et le dit (RIG v2 n'éditait rien sans rien dire) ; rien d'écrit ({cDroit} | {rParam?.Message})");

// ---- CA07 (contre-epreuve du moteur) : une maquette sans document Word : l'imprime ne se produit pas et RIEN ne reste (ni demande, ni numero).
await Sql("UPDATE v2.MAQUETTE SET MQTT_NUM_DOCUMENT_DOCX = NULL WHERE MQTT_CODE_MAQUETTE = '3801_JLRAR'");
avant = await Empreinte();
var (cMaq, rMaq, _) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître H", "1 rue H", null)]));
var sansTrace = await Empreinte() == avant;
await Sql("UPDATE v2.MAQUETTE SET MQTT_NUM_DOCUMENT_DOCX = (SELECT TOP (1) GDRG_NUM_DOCUMENT FROM v2.GED_RIG WHERE GDRG_NOM_FICHIER = 'maquetteOri3801_JLRAR.v2.docx') " +
          "WHERE MQTT_CODE_MAQUETTE = '3801_JLRAR'");
Exiger(cMaq == HttpStatusCode.UnprocessableEntity && rMaq?.Message.Contains("3801_JLRAR", StringComparison.Ordinal) == true && sansTrace,
       $"TRA-009 CA07 : un imprimé qui ne se produit pas (maquette sans .docx) refuse la saisie entière : ni demande, ni numéro, ni document ({rMaq?.Message})");
var journal = await Val("SELECT STRING_AGG(Verbe, ',') WITHIN GROUP (ORDER BY Id) FROM soc.Journal WHERE Ecran = 'PROC_JLR' AND IdObjet = @id", ("@id", id1.ToString(CultureInfo.InvariantCulture)));
Exiger(journal == "a cree,a modifie",
       $"TRA-009 CA07 : la saisie va au journal des gestes (PROC_JLR) : la lettre créée, puis son imprimé produit ({journal})");

Console.WriteLine();
Console.WriteLine("TRA-010 : éditer le bordereau des lettres recommandées à remettre à La Poste");

// ---- CA01 : le bordereau du jour : les LRAR emis aujourd'hui par RIG v2 et ceux dont la V3 a produit l'imprime aujourd'hui ; ni la lettre
// simple, ni le pli resume, ni celui d'hier.
var lrarV3 = await Val($"""
    SELECT STRING_AGG(de.DMNED_NUM_LRAR, ',') WITHIN GROUP (ORDER BY de.DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION de JOIN v2.LRAR_INFOS l ON l.LRARI_NUM_LRAR = de.DMNED_NUM_LRAR
    WHERE l.LRARI_TYPE = 'LRAR' AND de.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
    """);
var attendus = new[] { "2C03473980011", "2C03473980028" }.Concat(lrarV3.Split(',', StringSplitOptions.RemoveEmptyEntries)).ToArray();
var (cB, rB, bB) = await Bordereau(new DemandeBordereau(null, null));
var idB = rB?.Ids is [var idBTexte] ? int.Parse(idBTexte, CultureInfo.InvariantCulture) : 0;
var pdfB = idB > 0 ? await Document(idB) : null;
var texteB = pdfB is null ? "" : Texte(pdfB);
await Ecrire("TRA-010-bordereau.pdf", pdfB);
var serreB = Serre(texteB);
Exiger(cB == HttpStatusCode.OK && pdfB is not null && attendus.All(n => serreB.Contains(Serre(Formate(n)), StringComparison.Ordinal))
       && !serreB.Contains("2D01110140010", StringComparison.Ordinal) && !serreB.Contains(Serre(Formate("2D01110140010")), StringComparison.Ordinal)
       && !texteB.Contains("RESUME", StringComparison.Ordinal) && !texteB.Contains("HIER", StringComparison.Ordinal)
       && !serreB.Contains(Serre(Formate(numeroLr)), StringComparison.Ordinal),
       $"TRA-009/TRA-010 CA01 : le bordereau du jour porte les {attendus.Length} LRAR du jour (2 émis par RIG v2, {attendus.Length - 2} saisis dans la V3), ni la lettre simple, ni le pli résumé, ni celui d'hier ({rB?.Message ?? bB})".Replace("TRA-009/", ""));
Exiger(texteB.Contains("DESCRIPTIF DE PLI", StringComparison.Ordinal) && texteB.Contains("EMIS UN", StringComparison.Ordinal) && texteB.Contains("DUPONT", StringComparison.Ordinal)
       && Serre(texteB).Contains(Serre("Raison Sociale GREFFE DU TRIBUNAL DE COMMERCE"), StringComparison.Ordinal) && Serre(texteB).Contains("SASSENAGECTC", StringComparison.Ordinal)
       && Serre(texteB).Contains("0000123456", StringComparison.Ordinal) && Declarees(pdfB!) == attendus.Length.ToString(CultureInfo.InvariantCulture),
       $"TRA-010 CA01 : le PDF relu : l'en-tête de La Poste, l'expéditeur et le n° Coclico du greffe, chaque destinataire, le nombre de lettres déclarées ({(pdfB is null ? "" : Declarees(pdfB))} sur {attendus.Length})");

// ---- CA02 : les plis coches seulement (la grille de PROC_BORDLRAR, tout coche par defaut).
var idEmisUn = await Val("SELECT DMNED_ID_DMNED FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_LRAR = '2C03473980011'");
var (cSel, rSel, _) = await Bordereau(new DemandeBordereau(null, [int.Parse(idEmisUn, CultureInfo.InvariantCulture), id1]));
var pdfSel = rSel?.Ids is [var idSelTexte] ? await Document(int.Parse(idSelTexte, CultureInfo.InvariantCulture)) : null;
var serreSel = pdfSel is null ? "" : Serre(Texte(pdfSel));
Exiger(cSel == HttpStatusCode.OK && serreSel.Contains(Serre(Formate("2C03473980011")), StringComparison.Ordinal) && serreSel.Contains(Serre(Formate(numero1)), StringComparison.Ordinal)
       && !serreSel.Contains(Serre(Formate("2C03473980028")), StringComparison.Ordinal) && pdfSel is not null && Declarees(pdfSel) == "2",
       $"TRA-010 CA02 : seuls les plis cochés vont au bordereau (2 sur {attendus.Length}, {(pdfSel is null ? "" : Declarees(pdfSel))} déclarées) ({rSel?.Message})");

// ---- CA03 : les controles de RIG v2, au mot pres : rien a editer ; 1 000 plis ou plus. Jumeau : 999 plis passent le seuil.
avant = await Empreinte();
var (cRien, rRien, _) = await Bordereau(new DemandeBordereau(new DateOnly(2026, 1, 15), null));
var (cMille, rMille, _) = await Bordereau(new DemandeBordereau(new DateOnly(2026, 6, 1), null));
var refusSansEcrire = await Empreinte() == avant;
await Sql("UPDATE v2.DEMANDE_EDITION SET DMNED_RESUME = 1 WHERE DMNED_NUM_LRAR = '2C90000000010'");
var (c999, r999, _) = await Bordereau(new DemandeBordereau(new DateOnly(2026, 6, 1), null));
var pdf999 = r999?.Ids is [var id999] ? await Document(int.Parse(id999, CultureInfo.InvariantCulture)) : null;
Exiger(cRien == HttpStatusCode.UnprocessableEntity && rRien?.Message == "Validation inutile vous n'avez rien a éditer. Cliquez sur le bouton Quitter."
       && cMille == HttpStatusCode.UnprocessableEntity && rMille?.Message == "Impossible  de lancer l'édition nombre de recommandé supérieur à 1000." && refusSansEcrire,
       $"TRA-010 CA03 : aucun pli : « {rRien?.Message} » ; 1 000 plis : « {rMille?.Message} » ; rien d'écrit");
Exiger(c999 == HttpStatusCode.OK && pdf999 is not null && Pages(pdf999) == 67 && Declarees(pdf999) == "999",
       $"TRA-010 CA03 : 999 plis passent : 67 pages de 15 plis ({r999?.Message})");

// ---- CA04 : ce qui s'ecrit : l'edition BORD_LRAR, son PDF dans la GED, « prête à imprimer », au journal des gestes avec ses plis.
var eB = idB > 0 ? await Edition(idB) : [];
var journalB = await Val("SELECT CONCAT(Verbe, '|', Apres) FROM soc.Journal WHERE Ecran = 'PROC_BORDLRAR' AND IdObjet = @id", ("@id", idB.ToString(CultureInfo.InvariantCulture)));
Exiger(eB.GetValueOrDefault("DMNED_TYPE_GENERATION") == "FUSION_CRYSTAL" && eB.GetValueOrDefault("DMNED_CODE_MAQUETTE") == "BORDLRAR_LOT2"
       && eB.GetValueOrDefault("DMNED_NUM_DOCUMENT_EDITION").Length > 0 && eB.GetValueOrDefault("DMNED_PHASE_TRAITEMENT") == "P"
       && eB.GetValueOrDefault("DMNED_LIBELLE_DOCUMENT").StartsWith("BORDEREAU DE LETTRES RECOMMANDEES AVEC AR du ", StringComparison.Ordinal)
       && journalB.StartsWith("a cree|", StringComparison.Ordinal) && journalB.Contains(numero1, StringComparison.Ordinal),
       $"TRA-010 CA04 : l'édition BORD_LRAR (maquette BORDLRAR_LOT2) porte le PDF rangé dans la GED, phase P ; le journal des gestes garde ses plis ({eB.GetValueOrDefault("DMNED_LIBELLE_DOCUMENT")})");

// ---- CA05 : droits et parametrage.
avant = await Empreinte();
var (cDroitB, _, bDroitB) = await Bordereau(new DemandeBordereau(null, null), Limite);
await Sql("UPDATE v2.PARAMETRE_EDITION SET PRMED_CODE = 'BORD_OFF' WHERE PRMED_CODE = 'BORD_LRAR'");
var (cParamB, rParamB, _) = await Bordereau(new DemandeBordereau(null, null));
await Sql("UPDATE v2.PARAMETRE_EDITION SET PRMED_CODE = 'BORD_LRAR' WHERE PRMED_CODE = 'BORD_OFF'");
Exiger(cDroitB == HttpStatusCode.Forbidden && bDroitB.Contains("'BORDLR'", StringComparison.Ordinal) && cParamB == HttpStatusCode.UnprocessableEntity
       && rParamB?.Message.Contains("BORD_LRAR n'existe pas", StringComparison.Ordinal) == true && await Empreinte() == avant,
       $"TRA-010 CA05 : sans la fonction BORDLR, 403 ; sans paramètre BORD_LRAR, refus ; rien d'écrit ({rParamB?.Message})");

Console.WriteLine();
Console.WriteLine("TRA-011 : enregistrer le retour d'une lettre recommandée");

// ---- CA01 : le retour « Réception » daté, sur le recommande saisi : modalite et date ecrites, la liste du jour le montre.
var (cRec, rRec, bRec) = await Retour(new RetourRecommande([Formate(numero1)], "Réception", new DateOnly(2026, 12, 18), false));
var lrar1 = await Val("SELECT CONCAT(LRARI_TYPE_DATE, '|', CONVERT(varchar(10), LRARI_DATE_RECEPTION, 23)) FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR = @n", ("@n", numero1));
var liste = await Liste();
var ligne1 = liste?.Lettres.FirstOrDefault(l => l.Numero == numero1);
Exiger(cRec == HttpStatusCode.OK && lrar1 == "RECEPTION|2026-12-18" && ligne1 is { Retour: "Reçu le", Produite: true, Type: "LRAR", Processus: "JLR" }
       && ligne1.DateRetour?.Date == new DateTime(2026, 12, 18),
       $"TRA-011 CA01 : le numéro scanné (espaces compris) reçoit sa modalité et sa date ; la liste du jour le dit « Reçu le 18/12/2026 » ({lrar1} ; {rRec?.Message ?? bRec})");

// ---- CA02 : le retour NPAI, et le pli « non envoyé » (pas a gerer) dont les editions repartent en file d'emission.
var numeroNpai = numeros3[0];
var (cNpai, rNpai, _) = await Retour(new RetourRecommande([numeroNpai], "NPAI", new DateOnly(2026, 12, 19), false));
var lrarNpai = await Val("SELECT CONCAT(LRARI_TYPE_DATE, '|', CONVERT(varchar(10), LRARI_DATE_RECEPTION, 23)) FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR = @n", ("@n", numeroNpai));
var (cPas, rPas, _) = await Retour(new RetourRecommande([numeros3[1]], "Pli non envoyé", null, true));
var ePas = await Edition(ids3[1]);
Exiger(cNpai == HttpStatusCode.OK && lrarNpai == "NPAI|2026-12-19" && rNpai?.Message.Contains("NPAI reçu le 19/12/2026", StringComparison.Ordinal) == true,
       $"TRA-011 CA02 : un retour NPAI enregistré sur un recommandé saisi ({lrarNpai} ; {rNpai?.Message})");
Exiger(cPas == HttpStatusCode.OK && ePas["DMNED_PHASE_TRAITEMENT"] == "E" && ePas["DMNED_DATE_PRE_EMISSION"].StartsWith("01/01/1900", StringComparison.Ordinal)
       && rPas?.Message.Contains("remise en file d'émission", StringComparison.Ordinal) == true,
       $"TRA-011 CA02 : « Pli non envoyé », sans date (case cochée) : modalité pas à gérer, l'édition repart en file d'émission ({rPas?.Message})");

// ---- CA03 : les controles de PROC_RETOURLRAR, au mot pres, sans rien ecrire.
avant = await Empreinte();
var (cSans, rSans, _) = await Retour(new RetourRecommande([], "Réception", new DateOnly(2026, 12, 18), false));
var (cSansDate, rSansDate, _) = await Retour(new RetourRecommande([numeros3[2]], "Réception", null, false));
var (cInconnu, rInconnu, _) = await Retour(new RetourRecommande(["2C99999999999"], "Réception", new DateOnly(2026, 12, 18), false));
Exiger(cSans == HttpStatusCode.UnprocessableEntity && rSans?.Message == "Veuillez saisir le numéro du recommandé"
       && cSansDate == HttpStatusCode.UnprocessableEntity && rSansDate?.Erreurs.Any(e => e.Message == "Si vous n'avez pas de date renseignée, il faut cocher la case 'Date non renseignée'.") == true
       && cInconnu == HttpStatusCode.UnprocessableEntity && rInconnu?.Erreurs.Any(e => e.Message.Contains("n'est pas reconnu", StringComparison.Ordinal)) == true
       && await Empreinte() == avant,
       $"TRA-011 CA03 : aucun numéro, ni date ni case, pli inconnu : les messages de RIG v2, rien d'écrit ({rSans?.Message} | {rInconnu?.Message})");

// ---- CA04 : un retour deja saisi se corrige (« Date ... mise à jour ») ; sans la fonction RETOURLRAR, 403.
var (cCorr, rCorr, _) = await Retour(new RetourRecommande([numero1], "Réception", new DateOnly(2026, 12, 19), false));
var (cDroitR, _, bDroitR) = await Retour(new RetourRecommande([numero1], "Réception", new DateOnly(2026, 12, 19), false), Limite);
Exiger(cCorr == HttpStatusCode.OK && rCorr?.Message.Contains("date réception mise à jour", StringComparison.Ordinal) == true
       && cDroitR == HttpStatusCode.Forbidden && bDroitR.Contains("'RETOURLRAR'", StringComparison.Ordinal),
       $"TRA-011 CA04 : le retour déjà saisi se corrige comme RIG v2 (« {rCorr?.Message} ») ; sans la fonction RETOURLRAR, 403");

Console.WriteLine();
Console.WriteLine("TRA-012 : traiter un courrier revenu NPAI");

// ---- CA01 : le flash : par numero de demande ou par numero de recommande ; la formalite, le dossier, le siege, les actions.
var (cF1, f1, bF1) = await Flasher("D2699900001");
var (cF2, f2, _) = await Flasher("2C 034 739 9041 0");
Exiger(cF1 == HttpStatusCode.OK && f1 is { DejaTraite: null, Actions: [RoutesRecommandes.ActionEnregistrer, RoutesRecommandes.ActionLrarSiege] }
       && f1.Formalite.StartsWith("Demande n°D2699900001 (01/12/2026) VIVANTE BANC\nProcessus SDCA - Surveillances des dépôts de comptes annuels", StringComparison.Ordinal)
       && f1.Dossier == "La SAS VIVANTE BANC — n° de gestion 2020B08001" && f1.Siege == "12 RUE DU BANC, 38000 GRENOBLE"
       && cF2 == HttpStatusCode.OK && f2?.IdDemande == f1.IdDemande,
       $"TRA-012 CA01 : le courrier revenu se retrouve par sa demande ou par son recommandé ; formalité, dossier, siège et actions comme RIG v2 ({f1?.Formalite.Replace('\n', ' ') ?? bF1})");

// ---- CA02 : « Enregistrement du NPAI » : la demande NPAI validee du dossier, la note sur la demande flashee, l'action RCS reprise.
var npaiAvant = await Val("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'NPAI'");
var (cEnr, rEnr, bEnr) = await Traiter(new TraitementNpai("D2699900001", "Enreg"));
var idNpai = rEnr?.Ids is [var idNpaiTexte] ? idNpaiTexte : "0";
var npai = await Val("SELECT CONCAT(DMND_ETAT_DEMANDE, '|', DMND_NOM, '|', DMND_NUM_INDICATIF, '|', DMND_ID_DSRCS, '|', DMND_TEXTE_PARAMETRE, '|', DMND_ID_ACTRC) FROM v2.DEMANDE WHERE DMND_ID_DMND = @id",
                     ("@id", idNpai));
var note = await Val("SELECT DMND_TEXTE_PARAMETRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2699900001'");
Exiger(cEnr == HttpStatusCode.OK && npai == "V|NPAI de la demande n°: D2699900001 - VIVANTE BANC|2020B08001|3980201|typeNPAI=Enreg|904743"
       && note == $"IDDemandeSDCA=4807861;IDUtilisateur=173;Enreg={idNpai}"
       && await Val("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'NPAI'") == (int.Parse(npaiAvant, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture),
       $"TRA-012 CA02 : « Enregistrement du NPAI » : la demande NPAI validée du dossier (nom, n° de gestion, typeNPAI, action RCS), la demande flashée notée « Enreg=id » ({npai} ; {note} ; {rEnr?.Message ?? bEnr})");

// ---- CA03 : un courrier deja traite : le message rouge de RIG v2, aucune action.
var (_, fDeja, _) = await Flasher("D2699900001");
avant = await Empreinte();
var (cDeja, rDeja, _) = await Traiter(new TraitementNpai("D2699900001", "SiegeLR"));
Exiger(fDeja?.Actions.Length == 0 && fDeja.DejaTraite?.StartsWith("Traitement NPAI déja effectué : Enregistrement du NPAI - demande n° ", StringComparison.Ordinal) == true && fDeja.DejaTraite.EndsWith($"({aujourdhui:dd/MM/yyyy})", StringComparison.Ordinal)
       && cDeja == HttpStatusCode.UnprocessableEntity && rDeja?.Message == fDeja.DejaTraite && await Empreinte() == avant,
       $"TRA-012 CA03 : déjà traité : « {fDeja?.DejaTraite} » ; aucune action, rien d'écrit");

// ---- CA04 : « LRAR au siège » : la demande NPAI « NPAI - LRAR - X », la lettre AVEC AR au siege (NUM-017) et son imprime produit, relu.
await Sql("UPDATE v2.DEMANDE SET DMND_TEXTE_PARAMETRE = 'IDDemandeSDCA=4807861' WHERE DMND_NUM_DEMANDE = 'D2699900001'");
var (cLrS, rLrS, bLrS) = await Traiter(new TraitementNpai("2C03473990410", "SiegeLR"));
var idNpaiLr = rLrS?.Ids.FirstOrDefault() ?? "0";
var idEditionLr = rLrS?.Ids.Length == 2 ? int.Parse(rLrS.Ids[1], CultureInfo.InvariantCulture) : 0;
var eSiege = idEditionLr > 0 ? await Edition(idEditionLr) : [];
var pdfSiege = idEditionLr > 0 ? await Document(idEditionLr) : null;
var texteSiege = pdfSiege is null ? "" : Texte(pdfSiege);
await Ecrire("TRA-012-renvoi-LRAR-siege.pdf", pdfSiege);
var npaiLr = await Val("SELECT CONCAT(DMND_NOM, '|', DMND_TEXTE_PARAMETRE) FROM v2.DEMANDE WHERE DMND_ID_DMND = @id", ("@id", idNpaiLr));
Exiger(cLrS == HttpStatusCode.OK && npaiLr == "NPAI - LRAR - VIVANTE BANC|typeNPAI=SiegeLR"
       && await Val("SELECT DMND_TEXTE_PARAMETRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2699900001'") == $"IDDemandeSDCA=4807861;SiegeLR={idNpaiLr}"
       && eSiege.GetValueOrDefault("DMNED_ID_DMND") == idNpaiLr && eSiege.GetValueOrDefault("DMNED_DESIGNATION_DESTINATAIRE") == "La SAS VIVANTE BANC"
       && eSiege.GetValueOrDefault("DMNED_BLOC_ADRESSE_DESTINATAIRE") == "12 RUE DU BANC|38000 GRENOBLE" && CleValide(eSiege.GetValueOrDefault("DMNED_NUM_LRAR", "")),
       $"TRA-012 CA04 : « LRAR au siège » : la demande NPAI « NPAI - LRAR - VIVANTE BANC », la lettre avec AR à l'adresse du siège, numérotée ({npaiLr} ; {eSiege.GetValueOrDefault("DMNED_NUM_LRAR")} ; {rLrS?.Message ?? bLrS})");
Exiger(pdfSiege is not null && Serre(texteSiege).Contains(eSiege.GetValueOrDefault("DMNED_NUM_LRAR", "?"), StringComparison.Ordinal)
       && texteSiege.Contains("VIVANTE BANC", StringComparison.Ordinal) && texteSiege.Contains("DU BANC", StringComparison.Ordinal),
       $"TRA-012 CA04 : l'imprimé du renvoi, produit par le moteur commun et relu, porte le numéro et le siège");

// ---- CA05 : pas d'action : lettre sans dossier, dossier radie, dossier cesse ; action non reprise ; sans la fonction NPAI.
var (_, fSans, _) = await Flasher(numero1);
var (_, fRadie, _) = await Flasher("D2699900002");
var (_, fCesse, _) = await Flasher("D2699900003");
var (_, fSansAdresse, _) = await Flasher("D2699900004");
avant = await Empreinte();
var (cRad, rRad, _) = await Traiter(new TraitementNpai("D2699900002", "Enreg"));
var (cDiri, rDiri, _) = await Traiter(new TraitementNpai("D2699900004", "DiriLS"));
var (cInc, rInc, _) = await Traiter(new TraitementNpai("D0000000000", "Enreg"));
var (cDroitN, _, bDroitN) = await Flasher("D2699900004", Limite);
Exiger(fSans?.Actions.Length == 0 && fSans.SansAction?.Contains("aucun dossier RCS", StringComparison.Ordinal) == true
       && fRadie?.Actions.Length == 0 && fRadie.SansAction?.Contains("radié", StringComparison.Ordinal) == true
       && fCesse?.Actions.Length == 0 && fCesse.SansAction?.Contains("cessé", StringComparison.Ordinal) == true
       && fSansAdresse?.Actions is [RoutesRecommandes.ActionEnregistrer],
       $"TRA-012 CA05 : aucune action sur une lettre sans dossier, un dossier radié, un dossier cessé ; pas de renvoi au siège sans adresse ({fRadie?.SansAction})");
Exiger(cRad == HttpStatusCode.UnprocessableEntity && cDiri == HttpStatusCode.UnprocessableEntity && rDiri?.Message.Contains("n'est pas reprise", StringComparison.Ordinal) == true
       && cInc == HttpStatusCode.UnprocessableEntity && cDroitN == HttpStatusCode.Forbidden && bDroitN.Contains("'NPAI'", StringComparison.Ordinal) && await Empreinte() == avant,
       $"TRA-012 CA05 : dossier radié, action non reprise (lettre aux dirigeants), courrier inconnu refusés sans rien écrire ; sans la fonction NPAI, 403 ({rDiri?.Message})");

// ---- CA06 : le parcours de bout en bout : la lettre saisie revient NPAI (TRA-011), puis le courrier revenu est enregistre (TRA-012) --
// sans dossier RCS, RIG v2 n'y propose rien : le retour reste la trace. Le journal garde chaque geste a son ecran.
var ecrans = await Val("SELECT STRING_AGG(Ecran, ',') WITHIN GROUP (ORDER BY Ecran) FROM (SELECT DISTINCT Ecran FROM soc.Journal) j");
Exiger(ecrans.Contains("PROC_JLR", StringComparison.Ordinal) && ecrans.Contains("PROC_BORDLRAR", StringComparison.Ordinal)
       && ecrans.Contains("Retours LRAR", StringComparison.Ordinal) && ecrans.Contains("PROC_TRAITEMENTNPAI", StringComparison.Ordinal)
       && (await Liste())?.Lettres.Any(l => l.Numero == numeroNpai && l.Retour == "NPAI reçu le") == true,
       $"TRA-012 CA06 : de bout en bout : saisie, bordereau, retour NPAI de la lettre (liste : « NPAI reçu le »), traitement du courrier revenu ; chaque geste au journal à son écran ({ecrans})");

// ---- SED-015 CA05 (lot 35) : la lettre est datee a l'heure du greffe, pas a celle du serveur. Le greffe passe au fuseau de Mayotte (UTC+3) et
// l'horloge du serveur a 21:30 UTC (22:30 a Paris) : a Mayotte, il est deja 00:30 le lendemain. La route lit HorlogeGreffe.MaintenantAsync ;
// une route qui relirait l'horloge du serveur (DateTime.Now) ecrirait l'heure de la machine du banc, et ce controle tomberait.
await Sql(HorlogeBanc.PoserFuseau, ("@f", HorlogeBanc.FuseauMayotte), ("@c", Greffe));
horloge.Fixe = HorlogeBanc.SoireeUtc;
var (cMay, rMay, brutMay) = await Saisir(new SaisieRecommande("LRAR", [new DestinataireRecommande("Maître MAYOTTE", "1 rue du Lagon\n97600 MAMOUDZOU", null)]));
horloge.Fixe = null;
await Sql(HorlogeBanc.PoserFuseau, ("@f", HorlogeBanc.FuseauParis), ("@c", Greffe));
var datesMayotte = await Val("""
    SELECT CONCAT(CONVERT(varchar(16), d.DMND_DATE_CREATION, 120), '|', CONVERT(varchar(16), e.DMNED_DATE_CREATION, 120))
    FROM v2.DEMANDE_EDITION AS e JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND WHERE e.DMNED_ID_DMNED = TRY_CONVERT(int, @e)
    """, ("@e", rMay?.Ids.ElementAtOrDefault(0) ?? ""));
var lendemain = $"{HorlogeBanc.LendemainMayotte}|{HorlogeBanc.LendemainMayotte}";
Exiger(cMay == HttpStatusCode.OK && datesMayotte == lendemain,
       $"SED-015 CA05 : à 21:30 UTC, la lettre recommandée saisie pour un greffe de Mayotte (UTC+3) -- sa demande et son édition -- est datée du " +
       $"LENDEMAIN 00:30, l'heure du greffe, ni celle du serveur, ni UTC (attendu {lendemain}, lu {datesMayotte} ; {cMay} « {rMay?.Message ?? brutMay} »)");

// ============================================================ LRAR : la lettre recommandee d'un dossier RCS (LettreDossier.cs ; lot 7 du plan-9ec7f16d, 23/12/2026)
Console.WriteLine("LRAR : saisir une lettre recommandée pour un dossier");
var (cPm, pm, bPm) = await Dossier("2020 b08001");
Exiger(cPm == HttpStatusCode.OK && pm is { Denomination: "VIVANTE BANC", Nom: "", Reference1: "2020B08001", Avertissement: null } && pm.Adresse == new AdresseLettre("8", "BD", "DES CESSES", "", "38400", "SAINT-MARTIN-D'HERES"),
       $"LRAR : une société est proposée par sa dénomination, à son siège actuel (ni l'établissement principal, ni l'ancien siège supprimé), référence 1 = le n° de gestion ({bPm})");
var (cPp, pp, bPp) = await Dossier("418900024");
Exiger(cPp == HttpStatusCode.OK && pp is { Civilite: "MR", Nom: "CESSE", Prenom: "Mohamed", Denomination: "", Numero: "2020B08003" },
       $"LRAR : une personne physique, trouvée par son SIREN, est proposée par sa civilité, son nom et son prénom d'usage ({bPp})");
Exiger((await Dossier("2020B08002")).Corps?.Avertissement == "Ce dossier est radié depuis le 01/10/2025." && (await Dossier("1999B00000")).Code == HttpStatusCode.NotFound,
       "LRAR : un dossier radié le dit, un numéro inconnu est introuvable (404)");
Exiger((await Dossier("2020B08001", Limite)).Code == HttpStatusCode.Forbidden
       && (await SaisirDossier(new SaisieLettreDossier("2020B08001", "LRAR", "", "", "", "X", "", pm!.Adresse, "", "", "", ""), Limite)).Code == HttpStatusCode.Forbidden,
       "LRAR : sans la fonction LRAR de RIG v2, ni proposition ni saisie (403)");

// Les refus : rien d'ecrit, aucun numero consomme.
var lettreDossier = new SaisieLettreDossier("2020B08001", "LRAR", "", "", "", "VIVANTE BANC", "", pm!.Adresse, "2020B08001", "RR / DCA", "", RoutesRecommandes.CourrierNpai);
var avantLrar = await Empreinte();
var refusLrar = new (string Quoi, SaisieLettreDossier Saisie, string Champ, string Message)[]
{
    ("sans destinataire", lettreDossier with { Denomination = " " }, "Lettre › Destinataire", "Saisissez le nom ou la dénomination du destinataire."),
    ("sans commune", lettreDossier with { Adresse = pm.Adresse! with { Commune = "" } }, "Lettre › Adresse", "Saisie adresse"),
    ("à l'étranger", lettreDossier with { Dossier = "2020B08002", Adresse = (await Dossier("2020B08002")).Corps!.Adresse }, "Lettre › Adresse", "Impossible de générer un recommandé pour une adresse à l'étranger"),
    ("référence de 16 caractères", lettreDossier with { Reference3 = "1234567890123456" }, "Lettre › Référence 3", "« Référence 3 » : 15 caractères au plus (16 saisis)."),
    ("type de voie inconnu", lettreDossier with { Adresse = pm.Adresse! with { TypeVoie = "ZZZ" } }, "Lettre › Adresse", "« ZZZ » n'est pas un type de voie de RIG (R, AV, BD, PL…)."),
    ("dossier inconnu", lettreDossier with { Dossier = "1999B00000" }, "Lettre › Dossier RCS", "Aucun dossier RCS ne porte « 1999B00000 » dans ce greffe."),
};
foreach (var (quoi, saisie, champ, message) in refusLrar)
{
    var (c, r, brut) = await SaisirDossier(saisie);
    Exiger(c == HttpStatusCode.UnprocessableEntity && r?.Erreurs?.Any(e => e.Champ == champ && e.Message == message) == true, $"LRAR refusée {quoi} : « {message} » sous « {champ} » ({c}, {brut})");
}
Exiger(await Empreinte() == avantLrar && await Val("SELECT COUNT(*) FROM v2.LETTRE_RECOMMANDEE") == "0", "LRAR : un refus n'écrit rien et ne consomme aucun numéro");

// Le jumeau accepte : les lignes de RIG v2, colonne par colonne (celles des 20 lettres de RIG_DEV rejouees par RigV3.Repetition rejouer-guichet).
var (cLd, rLd, bLd) = await SaisirDossier(lettreDossier with { Reference3 = "123456789012345" });
var idLd = rLd?.Ids.Length == 1 ? int.Parse(rLd.Ids[0], CultureInfo.InvariantCulture) : 0;
var numeroLd = idLd > 0 ? (await Edition(idLd)).GetValueOrDefault("DMNED_NUM_LRAR", "") : "";
var demandeLd = ("@n", (object?)Formate(numeroLd));
Exiger(cLd == HttpStatusCode.OK && CleValide(numeroLd) && await Val("""
    SELECT CONCAT(d.DMND_CODE_PROSS, '|', d.DMND_ETAT_DEMANDE, '|', d.DMND_NUM_INDICATIF, '|', d.DMND_ID_DSRCS, '|', d.DMND_NOM, '|', CAST(d.DMND_FOCUS AS int), '|', a.ARRV_MODE_ARRIVEE, '|', c.CLLCT_LIBELLE,
                  '|', CASE WHEN d.DMND_ID_AFFRE IS NULL THEN 'sans affaire' ELSE 'affaire' END)
    FROM v2.DEMANDE AS d JOIN v2.ARRIVEE AS a ON a.ARRV_ID_ARRV = d.DMND_ID_ARRV JOIN v2.COLLECTION AS c ON c.CLLCT_ID_CLLCT = d.DMND_ID_AUTRE WHERE d.DMND_LES_NUMEROS = @n
    """, demandeLd) == "LRAR|V|2020B08001|3980201||1|PTT|LRAR|affaire", $"LRAR : la demande validée du dossier, son arrivée PTT, sa collection, son affaire ({cLd}, {bLd})");
Exiger(await Val("""
    SELECT CONCAT(LTREC_ID_ADRBS, '|', LTREC_ID_DSRCS, '|', LTREC_DENOMINATION, '|', LTREC_NOM, '|', LTREC_REFERENCES_1, '|', LTREC_REFERENCES_2, '|', LTREC_REFERENCES_3, '|',
                  CAST(LTREC_AVEC_ACCUSE_RECEPTION AS int), '|', LTREC_TAUX_RECOMMANDATION, '|', CAST(LTREC_LETTRE AS int)) FROM v2.LETTRE_RECOMMANDEE WHERE LTREC_NUM_RECOMMANDE = @n
    """, demandeLd) == "3980403|3980201|VIVANTE BANC||2020B08001|RR / DCA|123456789012345|1|R1|1", "LRAR : la lettre garde l'adresse du dossier (la même fiche), ses trois références, le taux R1");
const string lignesLrar = """
    SELECT STRING_AGG(CONCAT(l.LGEDT_CODE_MODELE_DOC, ' ', l.LGEDT_NUM_ORDRE, ' ', l.LGEDT_IMP_BAC, ' ', l.LGEDT_REGLE_DESTINATAIRE, ' ', i.INFDS_NOM_DESTINATAIRE), ' / ') WITHIN GROUP (ORDER BY l.LGEDT_NUM_ORDRE)
    FROM v2.LIGNE_EDITION AS l JOIN v2.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = l.LGEDT_ID_DMND WHERE d.DMND_LES_NUMEROS = @n
    """;
Exiger(await Val(lignesLrar, demandeLd) == "ILRAR_2_IMP 2 SB3   / ECOURRIER_2_IMP 3 NORMAL PROXIMITE Document interne", $"LRAR : l'imprimé au bac SB3 et le courrier NPAI de l'agent ({await Val(lignesLrar, demandeLd)})");
var pdfLd = idLd > 0 ? await Document(idLd) : null;
await Ecrire("LRAR-dossier.pdf", pdfLd);
var texteLd = pdfLd is null ? "" : Serre(Texte(pdfLd));
Exiger(texteLd.Contains(Serre(Formate(numeroLd)), StringComparison.Ordinal) && texteLd.Contains("VIVANTEBANC", StringComparison.Ordinal) && texteLd.Contains("DESCESSES", StringComparison.Ordinal)
       && texteLd.Contains("2020B08001", StringComparison.Ordinal) && texteLd.Contains(Serre("RR / DCA"), StringComparison.Ordinal),
       $"LRAR : l'imprimé de La Poste porte le numéro, le destinataire, son adresse et les références de l'agent ({texteLd})");
Exiger((await Liste())?.Lettres.Any(l => l.Numero == numeroLd && l.Processus == "LRAR") == true, "LRAR : le pli entre au suivi des recommandés du jour (son retour pourra s'enregistrer)");

// L'adresse corrigee par l'agent : une nouvelle fiche, celle du dossier n'est pas touchee ; une personne physique ; une lettre simple, avec le courrier des impots.
await Sql("UPDATE num.Compteur SET Debut = 111014223 WHERE Type = 'LRN'");
var (cPl, rPl, bPl) = await SaisirDossier(new SaisieLettreDossier("2020B08003", "LR", "MR", "CESSE", "Mohamed", "", "", new AdresseLettre("9", "BD", "DES CESSES", "", "38400", "Saint-Martin-d'Hères"), "2020B08003", "", "", RoutesRecommandes.CourrierNpaiImpots));
var numeroPl = Regex.Match(rPl?.Message ?? "", @"n° (2D [\d ]+\d) enregistrée").Groups[1].Value;
Exiger(cPl == HttpStatusCode.OK && await Val("""
    SELECT CONCAT(l.LTREC_CIVILITE, '|', l.LTREC_NOM, '|', l.LTREC_PRENOM, '|', CAST(l.LTREC_AVEC_ACCUSE_RECEPTION AS int), '|', a.NumeroVoie, '|', a.Localite, '|', (SELECT NumeroVoie FROM rcs.Adresse WHERE Id = 3980403))
    FROM v2.LETTRE_RECOMMANDEE AS l JOIN rcs.Adresse AS a ON a.Id = l.LTREC_ID_ADRBS WHERE l.LTREC_NUM_RECOMMANDE = @n
    """, ("@n", numeroPl)) == "MR|CESSE|Mohamed|0|9|SAINT-MARTIN-D'HÈRES|8", $"LRAR : adresse corrigée = une fiche neuve, celle du dossier intacte ; lettre simple d'une personne physique ({cPl}, {bPl})");
Exiger(await Val(lignesLrar, ("@n", numeroPl)) == "ILRAR_1_IMP 1 SB3   / ECOURRIER_3_IMP 4 NORMAL PROXIMITE Document interne", "LRAR : lettre simple ILRAR_1, courrier NPAI des impôts");

await app.StopAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseRecommandesCheck : tout passe." : $"TransverseRecommandesCheck : {echecs.Count} échec(s).");
return echecs.Count == 0 ? 0 : 1;

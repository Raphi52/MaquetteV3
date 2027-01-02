// Seuls les objets de données et les périphériques sont doublés. Les sources liées dans
// OraclePlieuse.proj font elles-mêmes les SELECT du lot 2, le contrôle du nombre, les délais,
// le regroupement, la garde, le choix du premier destinataire, des numéros et les changements
// d'état. Sauve capture en mémoire ce qui aurait été envoyé au centre. Aucun accès hors du banc.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using RIG.METIER;
using RIG.SQL;
using RigPlieuse;
using RigPlieuse.MetierRig;
using static TemoinPlieuse;

public static class TemoinPlieuse
{
    internal static DbConnection Base;
    internal static string Greffe;
    /// <summary>Les tables que la V3 a réunies, sous leur vue du jeu : LiensDuJeu, que ce projet à part ne voit pas.</summary>
    public static Func<string, string> SousNomsDuJeu = sql => sql;
    internal static readonly Dictionary<int, Demande> Demandes = new();
    internal static readonly List<ImpEnveloppe> Plis = new();
    internal static readonly Dictionary<string, LrarInfo> Lettres = new();
    internal static List<DataRow> Lire(string sql)
    {
        using var c = Base.CreateCommand();
        c.CommandText = sql;
        using var r = c.ExecuteReader();
        var t = new DataTable();
        t.Load(r);
        return t.Rows.Cast<DataRow>().ToList();
    }

    public record Pli(string Adresse, string Numero, string Reference, bool Garde, int Mode, bool Cip, int[] Ids, string[] Etats, string[] Numeros);
    public static Pli[] Importer(DbConnection cn, string greffe, int lot, string file, string algo)
    {
        Base = cn;
        Greffe = greffe;
        Plis.Clear();
        Lettres.Clear();
        Demandes.Clear();
        foreach (var r in Lire("SELECT d.*, u.UTLST_INITIALES FROM jeu.DemandeV2 d LEFT JOIN v2.UTILISATEUR u ON u.UTLST_ID_UTLST=d.DMND_ID_UTLST"))
            Demandes.Add((int)r["DMND_ID_DMND"], new Demande(r));
        foreach (var r in Lire("SELECT * FROM jeu.DemandeEditionV2 WHERE DMNED_ID_DMND IS NOT NULL"))
        {
            var ed = new DemandeEdition(r);
            ed.Demande.DemandesEdition.Add(ed);
        }
        foreach (var r in Lire("SELECT * FROM jeu.LettreSuivieV2"))
        {
            var n = (string)r["LRARI_NUM_LRAR"];
            Lettres[n] = new LrarInfo(n) { LRARI_ID_ENVELOPPE = new(r["LRARI_ID_ENVELOPPE"]) };
        }
        int nb = 0;
        Importation.ImportEnveloppe(greffe, new RigParametre
        {
            PARAM_VALEUR_STRING = new(file), PARAM_VALEUR_TEXT = new(algo), PARAM_VALEUR_INT = new(lot)
        }, ref nb, int.MaxValue);
        // La V2 importe aussi les lettres simples de la file. Seuls les recommandés ont un LRAR_INFOS.
        return Plis.Where(p => p.ModeEnvoi == ImpEnveloppe.eModeEnvoi.Recommandé).Select(p => new Pli(p.Adresse,
            Lettres.Single(l => l.Value.LRARI_ID_ENVELOPPE.Valeur == p.IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE.Valeur).Key,
            p.IENV_CIP_REF_CLIENT.Valeur, p.IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE.Valeur, (int)p.ModeEnvoi, p.IsPliCIP,
            p.Pieces.Select(e => e.Id).ToArray(), p.Pieces.Select(e => e.Etat).ToArray(),
            p.Pieces.Select(e => e.Numero).ToArray())).ToArray();
    }
}

namespace RIG
{
    public static class Common
    {
        public static void LogWrite(TOOLS.eLogLevel niveau, string a, string b, string message, params object[] args)
        {
            if (niveau == TOOLS.eLogLevel.eLog9Crash) throw new Exception(string.Format(message, args));
        }
        public static void LogWrite(Exception ex, string contexte) => throw new Exception(contexte, ex);
    }
}
namespace RIG.TOOLS
{
    public enum eLogLevel { eLog2Info, eLog3Erreur, eLog9Crash }
    public class RigGreffe
    {
        public const string CodeGreffePlieuse = "test";
        public static RigGreffe GetGreffe(string code) => new();
        public bool IsExploit => true;
    }
}
namespace RIG.CACHE
{
    public static class CacheSqlBase
    {
        public static void Add(object x, int n) { }
        public static void Clear(string code, Type t) { }
    }
}
namespace RIG.SQL.GREFFE { }
namespace RIG.SQL
{
    public class Champ<T>
    {
        public Champ(object valeur = null)
        {
            isNull = valeur is null or DBNull;
            _valeur = isNull ? default : (T)Convert.ChangeType(valeur, typeof(T));
        }
        T _valeur;
        public T Valeur { get => _valeur; set { _valeur = value; isNull = false; } }
        public bool isNull;
        // RigTools\SQL\DBObject.cs:133-145 (DBString) : longueur de la colonne, -1 = sans limite ; un GUID n'est jamais tronqué.
        public int LongueurMax = -1;
        public bool VerifieLongueurMax(bool tronque)
        {
            if (_valeur is not string v || LongueurMax == -1 || v.Length <= LongueurMax) return true;
            if (Guid.TryParse(v, out _)) return true;
            if (tronque) Valeur = (T)(object)v.Substring(0, LongueurMax);
            return false;
        }
    }
    public class DBString(string s) { public string ToSQL() => "'" + s.Replace("'", "''") + "'"; }
    public class DBInt(int i) { public string ToSQL() => i.ToString(); }
    public class SqlLock : IDisposable
    {
        public static SqlLock GetSqlLock(string n, int a, int b) => new();
        public bool isLockedByMe => true;
        public Champ<string> LCK_MACHINE = new();
        public void Delete() => throw new NotSupportedException();
        public void Dispose() { }
    }
    public class SqlBase
    {
        public static string MakeComparaisonIN(string champ, List<int> ids) => champ + " IN (" + string.Join(",", ids) + ")";
        public static List<T> GetListe<T>(string sql, string g, object parent, bool cache)
        {
            var ids = Lire(SousNomsDuJeu(sql.Replace("dbo.", "v2."))).Select(r => (int)r[0]).ToHashSet();
            if (typeof(T) == typeof(Demande)) return ids.Select(id => Demandes[id]).Cast<T>().ToList();
            return Demandes.Values.SelectMany(d => d.DemandesEdition).Where(e => ids.Contains(e.Id)).Cast<T>().ToList();
        }
    }
    public class SqlRigDataReader(List<DataRow> rows)
    {
        int i = -1;
        public bool Read() => ++i < rows.Count;
        public Champ<int> GetInt(string c) => new(rows[i][c]);
        public Champ<string> GetString(string c) => new(rows[i][c]);
    }
    public class SqlRigConnection : IDisposable
    {
        public void Dispose() { }
        public void BeginTransaction(string nom) { }
        public void CommitTransaction(string nom) { }
        public void RollbackTransaction(string nom) { }
        public int selectCount(string sql) => throw new NotSupportedException();
    }
    public class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string g) { } }
    public class SqlRigConnectionReadOnly : SqlRigConnection
    {
        public SqlRigConnectionReadOnly(string g) { }
        public List<T> SelectListe<T>(string sql, int n) => Lire(sql).Select(r => (T)r[0]).ToList();
        public SqlRigDataReader select(string sql) => new(Lire(SousNomsDuJeu(System.Text.RegularExpressions.Regex.Replace(sql, @"\[dbo\]\.\[(\w+)\]", "v2.$1"))));
    }
    public class RigParametre
    {
        public Champ<string> PARAM_VALEUR_STRING, PARAM_VALEUR_TEXT;
        public Champ<int> PARAM_VALEUR_INT;
        public Champ<bool> PARAM_VALEUR_BOOL;
        public static RigParametre GetRigParametrePlieuse(string n, string g) => null;
        public static List<RigParametre> GetListRigParametrePlieuse(string n, string g) => new();
    }
}
namespace RIG.METIER.JUDICIAIRE
{
    public class EntiteMere
    {
        public string NumeroRole;
        // EntiteMere.cs:217-221, 301-305 et EvenementProcedure.cs:1442. Le témoin lit
        // le numéro de rôle. C'est Importation.cs:101 qui compose la référence client.
        public static EntiteMere GetEntiteMere(DemandeEdition d)
        {
            string source = new DBString(d.Source).ToSQL();
            string filtre = d.Entite switch
            {
                "INSTANCE" when int.TryParse(d.Source, out int id) && id > 0 => "INSTN_ID_INSTN=" + id,
                "INSTANCE" => "INSTN_NUMERO_SOURCE=" + source,
                "EVT_PROC" => "INSTN_ID_INSTN IN (SELECT EVNPR_ID_INSTN FROM jeu.EvenementV2 WHERE EVNPR_NUMERO_SOURCE=" + source + ")",
                _ => null
            };
            if (filtre == null) return null;
            var role = Lire("SELECT INSTN_NUM_ROLE FROM jeu.InstanceV2 WHERE " + filtre).FirstOrDefault();
            return role == null ? null : new() { NumeroRole = role[0].ToString() };
        }
    }
}
namespace RIG.METIER
{
    public class Parametrage
    {
        public Champ<string> PARAM_VALEUR;
        public static Dictionary<string, Parametrage> GetParametrages(string where, string g) =>
            Lire("SELECT Code, Valeur FROM soc.Reglage WHERE Code LIKE 'DELAI_%'").ToDictionary(r => (string)r[0], r => new Parametrage { PARAM_VALEUR = new(r[1]) });
        public static Parametrage CreateParametrage(string g, string k, string d, string v) => new() { PARAM_VALEUR = new(v) };
        public static string GetValeurParametrage(string k, string def, string g) =>
            Lire("SELECT Valeur FROM soc.Reglage WHERE Code=" + new DBString(k).ToSQL()).FirstOrDefault()?[0].ToString() ?? def;
        public void Sauve() { }
    }
    public class Demande(DataRow r) : SqlBase
    {
        public static bool UseCache;
        public const string Select = "DMND_ID_DMND";
        public string CodeGreffe => Greffe;
        public Champ<int> DMND_ID_DMND_DEMANDE = new(r["DMND_ID_DMND"]), DMND_ID_AFFRE = new(r["DMND_ID_AFFRE"]), DMND_ID_DSRCS = new(r["DMND_ID_DSRCS"]);
        public Champ<string> DMND_CODE_PROSS = new(r["DMND_CODE_PROSS"]), DMND_NUM_DEMANDE = new(r["DMND_NUM_DEMANDE"]),
            DMND_NUM_INDICATIF = new(r.Table.Columns.Contains("DMND_NUM_INDICATIF") ? r["DMND_NUM_INDICATIF"] : null);
        public Champ<DateTime> DMND_DATE_VALIDATION = new(r["DMND_DATE_VALIDATION"]);
        public List<DemandeEdition> DemandesEdition = new();
        public Utilisateur utilisateur = r.IsNull("UTLST_INITIALES") ? null : new() { UTLST_INITIALES = new(r["UTLST_INITIALES"]) };
        public static Demande GetDemande(int id, string g) => Demandes[id];
        public static string ClauseSelect(int n, string where) => "SELECT DMND_ID_DMND FROM jeu.DemandeV2 " + where;
        public static List<Demande> GetListDemandes(string sql, string g) => GetListe<Demande>(sql, g, null, true);
    }
    public class Utilisateur { public Champ<string> UTLST_INITIALES; }
    public interface IPiece { int Id { get; } string Etat { get; } string Numero { get; } }
    public class DemandeEdition(DataRow r) : SqlBase, IPiece
    {
        public const string Select = "DMNED_ID_DMNED", PHASE_TRAITEMENT_EMIS = "E", PHASE_TRAITEMENT_PRET_A_IMPRIMER_ERREUR = "PZ";
        public string CodeGreffe => Greffe;
        public Champ<int> DMNED_ID_DMNED_DEMANDE_EDITION = new(r["DMNED_ID_DMNED"]), DMNED_NUM_ORDRE_GROUPE = new(r["DMNED_NUM_ORDRE_GROUPE"]), DMNED_ID_DMND = new(r["DMNED_ID_DMND"]);
        public Champ<string> DMNED_LOT = new(r["DMNED_LOT"]), DMNED_NUM_LRAR = new(r["DMNED_NUM_LRAR"]), DMNED_NUM_GROUPE = new(r["DMNED_NUM_GROUPE"]),
            DMNED_CODE_MAQUETTE = new(r["DMNED_CODE_MAQUETTE"]), DMNED_PHASE_TRAITEMENT = new(r["DMNED_PHASE_TRAITEMENT"]),
            DMNED_DESIGNATION_DESTINATAIRE = new(r["DMNED_DESIGNATION_DESTINATAIRE"]), DMNED_BLOC_ADRESSE_DESTINATAIRE = new(r["DMNED_BLOC_ADRESSE_DESTINATAIRE"]);
        public int Id => DMNED_ID_DMNED_DEMANDE_EDITION.Valeur;
        public string Etat => DMNED_PHASE_TRAITEMENT.Valeur;
        public string Numero => DMNED_NUM_LRAR.Valeur;
        public string Entite => r["DMNED_CODE_ENTITE_SOURCE"].ToString();
        public string Source => r["DMNED_VALEUR_ID_SOURCE"].ToString();
        public Demande Demande => Demandes[DMNED_ID_DMND.Valeur];
        public JUDICIAIRE.EntiteMere EntiteMere;
        // RigMetier\Edition\DemandeEdition.cs:1124-1158 (V2 ddc54e7cd, 04/11/2026), mot pour mot : rôle de l'entité mère, sinon n° indicatif,
        // sinon n° de gestion du dossier RCS (DossierRCS.NumeroRole = DSSRC_NUM_GESTION, DossierRCS.cs:3387 ; reprise rcs.Dossier.NumeroGestion,
        // Serveur\Recopie\FichesV3.cs), sinon n° de demande.
        public string GetNumeroReferenceCourrier(out string origine)
        {
            if (EntiteMere == null) EntiteMere = JUDICIAIRE.EntiteMere.GetEntiteMere(this);
            origine = "entite mere";
            string reference = EntiteMere != null ? EntiteMere.NumeroRole : "";
            Demande demande = this.Demande;
            if (string.IsNullOrWhiteSpace(reference) && demande != null && demande.DMND_NUM_INDICATIF.isNull == false)
            {
                origine = "numero indicatif";
                reference = demande.DMND_NUM_INDICATIF.Valeur;
            }
            if (string.IsNullOrWhiteSpace(reference) && demande != null && demande.DMND_ID_DSRCS.isNull == false)
            {
                var gestion = Lire("SELECT NumeroGestion FROM rcs.Dossier WHERE Id=" + demande.DMND_ID_DSRCS.Valeur).FirstOrDefault();
                if (gestion != null)
                {
                    origine = "dossier RCS";
                    reference = gestion[0] as string;
                }
            }
            if (string.IsNullOrWhiteSpace(reference) && demande != null)
            {
                origine = "numero de demande";
                reference = demande.DMND_NUM_DEMANDE.Valeur;
            }
            if (reference == null) reference = "";
            return reference.Trim();
        }
        public LrarInfo lrarInfos { get => field ?? LrarInfo.GetLrarInfo(Numero, Greffe); set; }
        public bool IsModeEnvoiEnLRAR() => (Convert.ToInt32(r["DMNED_MODE_ENVOI"]) & 64) != 0;
        public int GetLaPosteModeEnvoiInt() => IsModeEnvoiEnLRAR() ? 3 : 0;
        public static string MakeClauseIn(string c, List<string> ids) => MakeComparaisonIN(c, ids.Select(int.Parse).ToList());
        public void Sauve(SqlRigConnection c = null) { }
    }
    public class GroupeImpression
    {
        public enum ETAT_AFFICHAGE { EMIS }
        public Champ<string> GPIMP_NUM_GROUPE = new(Guid.NewGuid().ToString());
        public static GroupeImpression CreateGroupeImpression(ETAT_AFFICHAGE e, string g) => new();
        public void Sauve(SqlRigConnection c) { }
    }
    public class LrarInfo(string n)
    {
        public const string TYPE_LRAR_CIPREMIUM = "CIPREMIUM_LRAR";
        public Champ<int> LRARI_ID_ENVELOPPE = new();
        public Champ<string> LRARI_NUM_LRAR = new(n), LRARI_SMARTDATA = new(), LRARI_ID_PLI_CIP = new();
        public static LrarInfo GetLrarInfo(string n, string g) => Lettres.GetValueOrDefault(n ?? "");
        public static LrarInfo CreateLrarInfo(string n, DateTime? dt, string t, string g) => new(n);
        public void Sauve(SqlRigConnection c) => Lettres[LRARI_NUM_LRAR.Valeur] = this;
    }
    public class Maquette
    {
        public Champ<bool> MQTT_ENTETE_FORMAT_PLIEUSE;
        public static Maquette GetMaquette(string code, string g) =>
            Lire("SELECT MQTT_ENTETE_FORMAT_PLIEUSE FROM jeu.MaquetteV2 WHERE MQTT_CODE_MAQUETTE=" + new DBString(code).ToSQL())
                .Select(r => new Maquette { MQTT_ENTETE_FORMAT_PLIEUSE = new(r[0]) }).SingleOrDefault();
    }
    public class FileEdition(string nom)
    {
        public static FileEdition GetFileEdition(string f, string g) => new(f);
        public string CodeGreffe => Greffe;
        public List<TraitementEdition> GetTraitementEditionNonFini() =>
            Lire("SELECT TRTED_ID_TRTED FROM jeu.TraitementEditionV2 JOIN jeu.FileEditionV2 ON FLEDT_ID_FLEDT=TRTED_ID_FLEDT WHERE TRTED_FIN_TRANSMISSION=0 AND FLEDT_NOM_RIG="
                + new DBString(nom).ToSQL()).Select(r => new TraitementEdition((int)r[0])).ToList();
        public void GetTraitementEditionOuverte() { }
    }
    public class TraitementEdition(int id)
    {
        public string CodeGreffe => Greffe;
        public Champ<int> TRTED_ID_TRTED_TRAITEMENT_EDITION = new(id);
        public Champ<DateTime> TRTED_DATE_OUVERTURE = new(DateTime.Now);
        public void Cloturer(string f) { }
        // TraitementEdition.cs:383-406, SelectLigneEdition(true, true).
        public List<LigneEdition> SelectLigneEdition(bool imp, bool postal) =>
            Lire("SELECT l.*, i.* FROM jeu.LigneEditionV2 l JOIN jeu.InfoDestinataireV2 i ON INFDS_ID_INFDS=LGEDT_ID_INFDS WHERE INFDS_ID_TRTED="
                + TRTED_ID_TRTED_TRAITEMENT_EDITION.Valeur + " AND INFDS_LOT_TRANSMIS=0 AND (INFDS_TYPE_ADRESSE='P' OR INFDS_TYPE_ADRESSE IS NULL)")
                .Select(r => new LigneEdition(r)).ToList();
    }
    public class LigneEdition(DataRow r) : IPiece
    {
        public Champ<int> LGEDT_ID_INFDS = new(r["LGEDT_ID_INFDS"]), LGEDT_NUM_ORDRE = new(r["LGEDT_NUM_ORDRE"]),
            LGEDT_ID_LGEDT_LIGNE_EDITION = new(r["LGEDT_ID_LGEDT"]), LGEDT_ID_DMND = new(r["LGEDT_ID_DMND"]);
        public Champ<int> DMND_ID_DEMANDE => LGEDT_ID_DMND;
        public InfoDestinataire infoDestinataire = new(r);
        public string CodeGreffe => Greffe;
        public Demande Demande => Demandes[LGEDT_ID_DMND.Valeur];
        public int Id => LGEDT_ID_LGEDT_LIGNE_EDITION.Valeur;
        public string Etat { get; private set; }
        public string Numero => null;
        public void SetEstImprime() => Etat = "E1";
        public bool IsModeEnvoiEnLRAR() => (infoDestinataire.INFDS_MODE_ENVOI.Valeur & 64) != 0;
        public LrarInfo lrarinfo => LrarInfo.GetLrarInfo("IFD" + LGEDT_ID_INFDS.Valeur.ToString("D10"), Greffe);
        public void Sauve(SqlRigConnection c) { }
        public static List<LigneEdition> GetLigneEditionByIdDemande(int id, string g) => throw new NotSupportedException();
    }
    public class InfoDestinataire(DataRow r)
    {
        public string CodeGreffe => Greffe;
        public Champ<int> INFDS_ID_INFDS_INFO_DESTINATAIRE = new(r["INFDS_ID_INFDS"]), INFDS_MODE_ENVOI = new(r["INFDS_MODE_ENVOI"]);
        public Champ<string> INFDS_NOM_DESTINATAIRE = new(r["INFDS_NOM_DESTINATAIRE"]), INFDS_BLOC_ADRESSE = new(r["INFDS_BLOC_ADRESSE"]);
        public void SetEstImprime(bool valeur) { }
    }
    public static class AdresseStandardisation
    {
        public static string NettoyageBlockAdresse(string adresse) => string.Join("|", adresse.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
}
namespace RigPlieuse
{
    public class ImpFileDifferee
    {
        public enum FileDifferee { ImpressionAmitel }
        public string CodeGreffe => "test";
        public int Id => 1;
        public Dictionary<string, ImpEnveloppe> Enveloppes = new();
        public static ImpFileDifferee GetImpFileDifferee(FileDifferee f) => new();
        public void Sauve(SqlRigConnection c)
        {
            foreach (var e in Enveloppes.Values.Where(e => e.IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE.isNull)) e.Sauve(c);
        }
    }
    public class ImpFichier
    {
        public static ImpFichier GetImpFichierByDemandeEdition(int id, string g) => null;
    }
    public class ImpModelDoc
    {
        public Champ<bool> IMD_HAVE_ADRESSE = new();
        public Champ<string> IMD_CODE_MODELE_DOC = new();
        public static ImpModelDoc GetImpModelDoc(string code, string g) => null;
    }
    public class ImpEnveloppe
    {
        public enum eModeEnvoi { Standard, Recommandé = 3 }
        public string Adresse, CodeGreffe;
        public List<IPiece> Pieces = new();
        public Champ<int> IENV_ID_IMP_FILE_DIFFEREE = new(), IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE = new();
        public const int IENV_CIP_REF_CLIENT_LENGTH = 35;   // RigPlieuse\SQL\IMP_ENVELOPPE.cs:463
        public Champ<string> IENV_NOM_FILE_RIG = new(), IENV_CIP_REF_CLIENT = new() { LongueurMax = IENV_CIP_REF_CLIENT_LENGTH }, IENV_CODEGREFFE = new();
        public Champ<bool> IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE = new(), IENV_DELETED = new();
        public bool IsPliCIP;
        public eModeEnvoi ModeEnvoi;
        public static ImpEnveloppe CreateEnveloppe(string cle, string g, string adr) => new() { Adresse = cle, CodeGreffe = g };
        public void SetDemande(Demande d) { }
        public void Delete(string cause) => IENV_DELETED.Valeur = true;
        public void AddDemandeEdition(DemandeEdition e, string p) => Pieces.Add(e);
        public void AddLigneEdition(LigneEdition l, string p) => Pieces.Add(l);
        public void Sauve(SqlRigConnection c)
        {
            Plis.Add(this);
            IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE.Valeur = Lettres.Values.Select(l => l.LRARI_ID_ENVELOPPE.Valeur).DefaultIfEmpty().Max() + Plis.Count;
        }
    }
}
namespace RigPlieuse.MetierRig
{
    // MetierRig\DecoupageEnveloppe.cs (V2 4a5abbc7e, 28/10/2026) : le découpage des demandes mères n'est actif que si le paramètre plieuse
    // IMPORT_LOT2_DECOUPAGE_MERE_ACTIF du greffe vaut 1 (DecoupageEnveloppe.cs:25-30, « paramètre absent = inactif »). Le banc ne le pose pas :
    // l'importeur V2 suit alors le chemin sans découpage, celui que la V3 reproduit. Le découpage lui-même n'est PAS reproduit par la V3
    // (docs\reconstruction\phase-3-bancs.md, lot 26) : s'il était joué ici, le témoin le dirait au lieu de comparer un chemin absent.
    public static class DecoupageEnveloppe
    {
        public static bool IsActif(string codeGreffe) => false;
        private static Exception NonReproduit() => new NotSupportedException("découpage des demandes mères (IMPORT_LOT2_DECOUPAGE_MERE_ACTIF) non reproduit par la V3");
        public static List<List<DemandeEdition>> ExtraireGroupesDemandeMere(List<DemandeEdition> lstEditions) => throw NonReproduit();
        public static bool IsGroupeDemandeMere(List<DemandeEdition> groupe) => throw NonReproduit();
        public static int DecouperDemandesMeres(List<List<DemandeEdition>> lstGroupes, string codeGreffe) => throw NonReproduit();
    }
}

// LE SOCLE MINIMAL DE RIG v2 sous lequel tourne, SANS UNE LIGNE CHANGEE, la transmission des depots a l'INPI (EDI INPI_SUPDOUBLE_DEPOT,
// lot 7 du plan-e9308773, 19/12/2026), compile depuis les sources V2 par OracleInpi.proj (voir sa liste).
//
// Pourquoi un socle et pas les DLL de RIG v2 : RigTools trouve les bases d'un greffe dans le REGISTRE Windows (RigTools\TOOLS\RigGreffe.cs:
// 670-759) ; les y faire pointer vers des bases jetables demanderait d'ecrire le registre du poste. Ce fichier remplace :
//   - la PLOMBERIE : connexions par code de « greffe » (base RIG du greffe ou base EDI), transactions nommees imbriquees, lecture et ecriture
//     d'une ligne (SqlBase : un UPDATE n'ecrit que les champs changes), les champs (DBString : une chaine vide est null), la configuration de
//     l'EDI (EDI_SORTANT, EDI_SORTANT_GREFFE, EDI_SORTANT_PARAMETRE : donnee par la ligne de commande), VidiGED (le PDF d'un GUID : un fichier
//     du dossier --pdf), l'archive zip (System.IO.Compression au lieu de SevenZip : le banc compare le CONTENU), AmiAsposePdf.RemoveFirstPage
//     (PDFsharp au lieu d'Aspose : le banc compare les pages) ;
//   - les OBJETS METIER que l'echange lit (ActeDepose, DepotRcs, ActionRcs, DossierRCS, InscritPM, InscritPP, CIVILITE, Etablissement, AdresseBase, ABREGE_PIECE,
//     FORME_JURIDIQUE_UTI, Exercice, EvenementRcs, InpiTransDepotImr, RigParametre) : leurs requetes et leurs regles sont RECOPIEES de
//     RigMetier et citees (fichier:ligne). Elles sont lues comme la V3 les lit (Serveur\Socle\Echanges\InpiImr.cs) : une erreur de lecture
//     commune aux deux ne se verrait pas ici -- c'est l'ecart nomme du banc (traitements.md).
// Ce que l'echange DECIDE -- quels actes, quel bordereau, quelle demande d'archivage, quels noms Extelia, quel zip, quels etats -- est le code
// V2. Les classes que le code joue nomme sans les appeler sur ce chemin (inscriptions RCS, non-inscrits) sont des coquilles qui levent
// NotSupportedException si elles etaient appelees.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.IO.Compression;
using System.Linq;
using RIG.SQL;
using RIG.TOOLS;

namespace RIG
{
    /// <summary>RIG.Common (RigTools\Common.cs) : le journal, le dossier temporaire et les fichiers temporaires.</summary>
    public static class Common
    {
        public static string CodeGreffeEdi { get; set; } = "EDI";
        public static string CodeGreffeRig { get; set; } = "";
        public static string Tmp { get; set; } = Path.GetTempPath();
        private static readonly List<string> temporaires = new List<string>();

        /// <summary>RigTools\Common.cs:205 : un dossier temporaire neuf.</summary>
        public static string GetTmpPath(string guid = null)
        {
            var dossier = Path.Combine(Tmp, guid ?? Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dossier);
            return dossier;
        }
        public static void AddTmpFile(string fichier) { lock (temporaires) temporaires.Add(fichier); }
        public static void MenageTmpFile()
        {
            lock (temporaires)
            {
                foreach (var f in temporaires) { try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { } }
                temporaires.Clear();
            }
        }
        public static void LogWrite(eLogLevel niveau, string classe, string methode, string message, params object[] args)
        {
            string texte;
            try { texte = args.Length == 0 ? message : string.Format(message, args); }
            catch (FormatException) { texte = message; }
            Console.WriteLine("LOG " + niveau + " " + classe + "." + methode + " : " + texte);
        }
        public static void LogWrite(Exception ex) => Console.WriteLine("LOG eLog3Erreur exception : " + ex.Message);
        public static void LogWrite(Exception ex, string complement) => Console.WriteLine("LOG eLog3Erreur exception : " + ex.Message + " (" + complement + ")");
    }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog0Debug, eLog1Info, eLog2Info, eLog2Warning, eLog3Erreur, eLog9Crash }

    /// <summary>RigGreffe : ici, la chaine de connexion de chaque « greffe » (base RIG d'un greffe, ou base EDI) est donnee ; la connexion
    /// GLOBALE d'un greffe est partagee (RigGreffe.cs:1019-1040).</summary>
    public sealed class RigGreffe
    {
        private static readonly Dictionary<string, string> Connexions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, RigGreffe> Greffes = new Dictionary<string, RigGreffe>(StringComparer.OrdinalIgnoreCase);
        private readonly string code;
        private SqlRigConnection globale;
        private RigGreffe(string code) { this.code = code; }
        public static void Inscrire(string code, string connexion) => Connexions[code.Trim()] = connexion;
        public static string Connexion(string code)
        {
            if (!Connexions.TryGetValue(code.Trim(), out var c)) throw new InvalidOperationException("Greffe inconnu du socle : " + code);
            return c;
        }
        public static RigGreffe GetGreffe(string code)
        {
            if (!Greffes.TryGetValue(code, out var g)) Greffes[code] = g = new RigGreffe(code);
            return g;
        }
        public SqlRigConnection GlobalSqlRigConnection() => globale ?? (globale = new SqlRigConnection(code));
        public SqlRigConnection getNewSqlRigConnection() => new SqlRigConnection(code);
    }

    /// <summary>RigSystem.GetXsdOrXsl (RigTools\TOOLS\RigSystem.cs:53-71) : le premier fichier de ce nom sous PathXsd\dir, ou null.</summary>
    public static class RigSystem
    {
        public static string PathXsd { get; set; } = @"\\ged2\Schema_RIG_XSD$";
        public static string GetXsdOrXsl(string xslName, string dir = null)
        {
            var racine = dir == null ? PathXsd : Path.Combine(PathXsd, dir);
            var trouves = Directory.GetFiles(racine, xslName, SearchOption.AllDirectories);
            return trouves.Length == 0 ? null : trouves[0];
        }
    }

    /// <summary>VidiGED : le PDF d'un document est un fichier « GUID.pdf » du dossier donne par le banc (--pdf).</summary>
    public static class RIGVIDIGED
    {
        public enum eBaseVidiged { DEPOT, JUDICIAIRE, ADMINISTRATIF }
        public static string DossierPdf { get; set; } = "";
        public static byte[] Lire(string guid)
        {
            var f = Path.Combine(DossierPdf, guid + ".pdf");
            return File.Exists(f) ? File.ReadAllBytes(f) : null;
        }
    }
}

namespace RIG.SQL
{
    public interface IChampV2
    {
        object Parametre { get; }
        void Charger(object valeur);
    }

    /// <summary>DBModel de la V2 (RigTools\SQL\DBObject.cs:702-) : une valeur et son « null ».</summary>
    public abstract class DBModel<T> : IChampV2
    {
        protected T __valeur;
        protected bool _isNull = true;
        protected virtual T _valeurNull() => default(T);
        protected DBModel() { __valeur = _valeurNull(); }
        public virtual bool isNull
        {
            get { return _isNull; }
            set { if (_isNull == value) return; __valeur = value ? _valeurNull() : __valeur; _isNull = value; }
        }
        public virtual T Valeur
        {
            get { return _isNull ? _valeurNull() : __valeur; }
            set { if (value == null) _isNull = true; else { __valeur = value; _isNull = false; } }
        }
        public override string ToString() => _isNull ? "" : __valeur.ToString();
        public object Parametre => _isNull ? (object)DBNull.Value : __valeur;
        public abstract void Charger(object valeur);
    }

    public sealed class DBString : DBModel<string>
    {
        private readonly int _longueurMax;
        public DBString() { }
        public DBString(int maxLength) { _longueurMax = maxLength; }
        public DBString(string valeur) { Valeur = valeur; }
        protected override string _valeurNull() => "";   // DBObject.cs:113
        /// <summary>Une chaine vide est null (DBObject.cs:158-174).</summary>
        public override string Valeur
        {
            get { return _isNull ? _valeurNull() : __valeur; }
            set { if (string.IsNullOrEmpty(value)) { _isNull = true; __valeur = _valeurNull(); } else { __valeur = value; _isNull = false; } }
        }
        /// <summary>DBString.ValeurNullable : null si la valeur est null.</summary>
        public string ValeurNullable => _isNull ? null : __valeur;
        public void SetString(string valeur) => Valeur = valeur;
        /// <summary>DBString.ToSQL : le litteral SQL (apostrophes doublees), NULL si null.</summary>
        public string ToSQL() => _isNull ? "NULL" : "'" + __valeur.Replace("'", "''") + "'";
        /// <summary>DBObject.operateurWhere : « = » ou « IS » (null).</summary>
        public string operateurWhere() => _isNull ? " IS " : " = ";
        /// <summary>DBObject.cs:133-145 : tronque a la longueur de la colonne si <paramref name="tronque"/>.</summary>
        public bool VerifieLongueurMax(bool tronque)
        {
            if (_longueurMax <= 0 || _isNull || __valeur.Length <= _longueurMax) return true;
            if (tronque) Valeur = __valeur.Substring(0, _longueurMax);
            return false;
        }
        public override void Charger(object valeur) => Valeur = valeur == null || valeur == DBNull.Value ? null : valeur.ToString();
    }

    public sealed class DBInt : DBModel<int>
    {
        public DBInt() { }
        public DBInt(int valeur) { Valeur = valeur; }
        protected override int _valeurNull() => -1;   // DBObject.cs:232
        public string ToSQL() => _isNull ? "NULL" : __valeur.ToString();
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToInt32(valeur); }
    }

    public sealed class DBBool : DBModel<bool>
    {
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToBoolean(valeur); }
    }

    public sealed class DBDateTime : DBModel<DateTime>
    {
        public DBDateTime() { }
        public DBDateTime(DateTime valeur) { Valeur = valeur; }
        public string ToSQL00Heure() => "'" + Valeur.ToString("yyyyMMdd") + " 00:00:00'";
        public string ToSQL24Heure() => "'" + Valeur.ToString("yyyyMMdd") + " 23:59:59'";
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = (DateTime)valeur; }
    }

    public sealed class DBBinaire : DBModel<byte[]>
    {
        public override void Charger(object valeur) => Valeur = valeur == null || valeur == DBNull.Value ? null : (byte[])valeur;
    }

    /// <summary>SqlRigConnection : une connexion, ses transactions nommees IMBRIQUEES (seule la plus externe valide ; un rollback annule tout),
    /// select et execute.</summary>
    public class SqlRigConnection : IDisposable
    {
        private readonly SqlConnection cn;
        private SqlTransaction tx;
        private int profondeur;
        public SqlRigConnection(string codeGreffe) { CodeGreffe = codeGreffe; cn = new SqlConnection(RigGreffe.Connexion(codeGreffe)); cn.Open(); }
        public string CodeGreffe { get; }
        public void BeginTransaction(string nom) { if (profondeur++ == 0) tx = cn.BeginTransaction(); }
        public void CommitTransaction(string nom) { if (profondeur > 0 && --profondeur == 0) { tx.Commit(); tx = null; } }
        public void RollbackTransaction(string nom) { if (tx != null) { tx.Rollback(); tx = null; } profondeur = 0; }
        public SqlCommand Commande(string sql) => new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        public SqlRigDataReader select(string sql) => new SqlRigDataReader(Commande(sql).ExecuteReader());
        public SqlRigDataReader select(string sql, int timeout, bool nolock) => select(sql);
        public int execute(string sql) => Commande(sql).ExecuteNonQuery();
        public int execute(string sql, int timeout) => Commande(sql).ExecuteNonQuery();
        public void Dispose() { tx?.Dispose(); cn.Dispose(); }
    }

    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string codeGreffe) : base(codeGreffe) { } }
    public sealed class SqlRigConnectionReadOnly : SqlRigConnection { public SqlRigConnectionReadOnly(string codeGreffe) : base(codeGreffe) { } }

    public sealed class SqlRigDataReader : IDisposable
    {
        private readonly SqlDataReader dr;
        internal SqlRigDataReader(SqlDataReader dr) { this.dr = dr; }
        public bool Read() => dr.Read();
        public int GetIntValeur(string colonne) => Convert.ToInt32(dr[colonne]);
        public DBInt GetInt(string colonne) { var i = new DBInt(); i.Charger(dr[colonne]); return i; }
        internal object this[string colonne] => dr[colonne];
        internal bool A(string colonne) { for (var i = 0; i < dr.FieldCount; i++) if (string.Equals(dr.GetName(i), colonne, StringComparison.OrdinalIgnoreCase)) return true; return false; }
        public void Dispose() => dr.Dispose();
    }

    /// <summary>Une ligne d'une table : ses champs par nom de colonne, lus par SELECT *, ecrits par INSERT / UPDATE des seuls champs
    /// changes depuis la lecture (SqlBase.requeteUpdate, SqlBase.cs:469-493).</summary>
    public abstract class SqlBase
    {
        protected abstract string Table { get; }
        protected abstract string Cle { get; }
        public abstract string CodeGreffe { get; }
        private readonly Dictionary<string, IChampV2> champs = new Dictionary<string, IChampV2>();
        private readonly Dictionary<string, object> initiales = new Dictionary<string, object>();
        protected TDB Champ<TDB>(string colonne, TDB champ) where TDB : IChampV2 { champs[colonne] = champ; return champ; }

        public void _loadDR(SqlRigDataReader dr)
        {
            foreach (var c in champs) if (dr.A(c.Key)) { c.Value.Charger(dr[c.Key]); initiales[c.Key] = c.Value.Parametre; }
        }

        protected bool Lire(string requete)
        {
            using (var cn = new SqlRigConnection(CodeGreffe))
            using (var dr = cn.select(requete))
            {
                if (!dr.Read()) return false;
                _loadDR(dr);
                return true;
            }
        }

        protected static List<T> Liste<T>(string codeGreffe, string requete, Func<T> nouveau) where T : SqlBase
        {
            var liste = new List<T>();
            using (var cn = new SqlRigConnection(codeGreffe))
            using (var dr = cn.select(requete))
                while (dr.Read()) { var l = nouveau(); l._loadDR(dr); liste.Add(l); }
            return liste;
        }

        private bool Change(string colonne, object valeur)
            => !initiales.TryGetValue(colonne, out var avant) || !(Equals(avant, valeur) || (avant is byte[] a && valeur is byte[] b && a.SequenceEqual(b)));

        public void Sauve() => Sauve(null);
        public void SauveSansException(SqlRigConnection cnx, int x) => Sauve(cnx);

        /// <summary>SqlBase.SauveSansException (RigTools\SQL\SqlBase.cs:578-590) : sans connexion donnee, la connexion GLOBALE du greffe
        /// (celle de la transaction en cours de l'EDI, s'il y en a une).</summary>
        public virtual void Sauve(SqlRigConnection cnx)
        {
            var propre = false;
            var c = cnx ?? RigGreffe.GetGreffe(CodeGreffe).GlobalSqlRigConnection();
            try
            {
                var cle = (DBInt)champs[Cle];
                var autres = champs.Where(p => p.Key != Cle).ToList();
                if (!cle.isNull) autres = autres.Where(p => Change(p.Key, p.Value.Parametre)).ToList();
                if (!cle.isNull && autres.Count == 0) return;
                var sql = cle.isNull
                    ? "INSERT INTO " + Table + " (" + string.Join(", ", autres.Select(p => p.Key)) + ") VALUES (" + string.Join(", ", autres.Select(p => "@" + p.Key)) + "); SELECT CONVERT(int, SCOPE_IDENTITY());"
                    : "UPDATE " + Table + " SET " + string.Join(", ", autres.Select(p => p.Key + " = @" + p.Key)) + " WHERE " + Cle + " = @" + Cle + "; SELECT @" + Cle + ";";
                using (var cmd = c.Commande(sql))
                {
                    foreach (var p in autres.Append(new KeyValuePair<string, IChampV2>(Cle, cle)))
                    {
                        var parametre = cmd.Parameters.AddWithValue("@" + p.Key, p.Value.Parametre);
                        if (p.Value is DBBinaire) parametre.SqlDbType = SqlDbType.VarBinary;
                        if (p.Value is DBDateTime) parametre.SqlDbType = SqlDbType.DateTime;
                        if (p.Value is DBString) { parametre.SqlDbType = SqlDbType.VarChar; parametre.Size = -1; }
                    }
                    cle.Valeur = Convert.ToInt32(cmd.ExecuteScalar());
                }
                foreach (var p in champs) initiales[p.Key] = p.Value.Parametre;
            }
            finally { if (propre) c.Dispose(); }
        }
    }

    /// <summary>RigParametre.GetRigParametre(nom, greffe) (RigTools\SQL\RigParametre.cs:145-155) : celui du greffe, sinon celui de tous (sans greffe).</summary>
    public sealed class RigParametre : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "RIG_PARAMETRE";
        protected override string Cle => "PARAM_ID";
        public override string CodeGreffe => greffe;
        public DBInt PARAM_ID { get; }
        public DBString PARAM_CODE_GREFFE { get; }
        public DBInt PARAM_VALEUR_INT { get; }
        private RigParametre(string greffe)
        {
            this.greffe = greffe;
            PARAM_ID = Champ("PARAM_ID", new DBInt());
            PARAM_CODE_GREFFE = Champ("PARAM_CODE_GREFFE", new DBString());
            PARAM_VALEUR_INT = Champ("PARAM_VALEUR_INT", new DBInt());
        }
        public static RigParametre GetRigParametre(string nom, string codeGreffe)
        {
            var liste = Liste(codeGreffe, "SELECT * FROM RIG_PARAMETRE WHERE PARAM_NOM = " + new DBString(nom).ToSQL(), () => new RigParametre(codeGreffe));
            return liste.FirstOrDefault(x => x.PARAM_CODE_GREFFE.Valeur == codeGreffe) ?? liste.FirstOrDefault(x => x.PARAM_CODE_GREFFE.isNull);
        }
    }
}

namespace RIG.SQL.EDIGREFFE
{
    /// <summary>CODE_GREFFE de la base EDI (codes Extelia de chaque greffe, CodesGreffes.cs).</summary>
    public sealed class BASE_EDIGREFFE_CODE_GREFFE : SqlBase
    {
        public const string Select = "CODE_GREFFE.*";
        protected override string Table => "CODE_GREFFE";
        protected override string Cle => "CodeGreffeId";
        public override string CodeGreffe => RIG.Common.CodeGreffeEdi;
        public DBInt CodeGreffeId { get; }
        public DBString CodeGreffeRIG { get; }
        public DBString CodeClientExperian { get; }
        public DBString CodeAbonneExperian { get; }
        public DBString CodeGreffeExtelia { get; }
        public DBString CodeGreffeInsee { get; }
        public BASE_EDIGREFFE_CODE_GREFFE()
        {
            CodeGreffeId = Champ("CodeGreffeId", new DBInt());
            CodeGreffeRIG = Champ("CodeGreffeRIG", new DBString());
            CodeClientExperian = Champ("CodeClientExperian", new DBString());
            CodeAbonneExperian = Champ("CodeAbonneExperian", new DBString());
            CodeGreffeExtelia = Champ("CodeGreffeExtelia", new DBString());
            CodeGreffeInsee = Champ("CodeGreffeInsee", new DBString());
        }
    }

    /// <summary>EXTELIA_FICHIER_TYPE de la base EDI (ExteliaFichierTypes.cs).</summary>
    public sealed class BASE_EDIGREFFE_EXTELIA_FICHIER_TYPE : SqlBase
    {
        public const string Select = "EXTELIA_FICHIER_TYPE.*";
        protected override string Table => "EXTELIA_FICHIER_TYPE";
        protected override string Cle => "EXFITY_NUM";
        public override string CodeGreffe => RIG.Common.CodeGreffeEdi;
        public DBInt EXFITY_NUM { get; }
        public DBString EXFITY_ID_EXFITY { get; }
        public DBString EXFITY_VERSION { get; }
        public DBString EXFITY_XML_SCHEMA_VALIDATEUR { get; }
        public DBString EXFITY_EXTENSION { get; }
        public DBString EXFITY_PATH_LOT2 { get; }
        public BASE_EDIGREFFE_EXTELIA_FICHIER_TYPE()
        {
            EXFITY_NUM = Champ("EXFITY_NUM", new DBInt());
            EXFITY_ID_EXFITY = Champ("EXFITY_ID_EXFITY", new DBString());
            EXFITY_VERSION = Champ("EXFITY_VERSION", new DBString());
            EXFITY_XML_SCHEMA_VALIDATEUR = Champ("EXFITY_XML_SCHEMA_VALIDATEUR", new DBString());
            EXFITY_EXTENSION = Champ("EXFITY_EXTENSION", new DBString());
            EXFITY_PATH_LOT2 = Champ("EXFITY_PATH_LOT2", new DBString());
        }
    }

    /// <summary>EXTELIA_PLATEFORME_TYPE de la base EDI (ExteliaPlateformeTypes.cs).</summary>
    public sealed class BASE_EDIGREFFE_EXTELIA_PLATEFORME_TYPE : SqlBase
    {
        public const string Select = "EXTELIA_PLATEFORME_TYPE.*";
        protected override string Table => "EXTELIA_PLATEFORME_TYPE";
        protected override string Cle => "EXPLTY_NUM";
        public override string CodeGreffe => RIG.Common.CodeGreffeEdi;
        public DBInt EXPLTY_NUM { get; }
        public DBString EXPLTY_ID_EXPLTY { get; }
        public DBString EXPLTY_CODE_DESTINATAIRE { get; }
        public BASE_EDIGREFFE_EXTELIA_PLATEFORME_TYPE()
        {
            EXPLTY_NUM = Champ("EXPLTY_NUM", new DBInt());
            EXPLTY_ID_EXPLTY = Champ("EXPLTY_ID_EXPLTY", new DBString());
            EXPLTY_CODE_DESTINATAIRE = Champ("EXPLTY_CODE_DESTINATAIRE", new DBString());
        }
    }
}

namespace RIG.EDI.Extelia
{
    /// <summary>ExteliaZip (EdiTools\Extelia\ExteliaZip.cs:13) : la seule constante que le code joue lit (la classe derive de SharpZipLib).</summary>
    public static class ExteliaZip { public const string ExteliaTypeFichierXmlTechnique = "XMLTC"; }
}

namespace RIG.EDI.EdiINPISupDoubleOrig
{
    /// <summary>INPISupDoubleOrigImrEdiSortant (InpiSupdoubleImr\INPISupDoubleOrigImrEdiSortant.cs) : la demande d'archivage d'une INSCRIPTION lit
    /// son drapeau de reprise ; ce chemin n'est pas joue ici.</summary>
    public static class INPISupDoubleOrigImrEdiSortant { public static bool repriseHisto = false; }
}

namespace RIG.EDI
{
    public interface IEdiSortantExtractionRig { }
    public interface IEdiSortantConstructionFichierMonoGreffe { }
    public interface IEdiSortantDataRig { }

    /// <summary>EdiTools\FluxSortant.cs:349.</summary>
    public enum FluxSortantEtat : int { Annule = 0, ExtractionSucces = 1, IntegrationSucces = 2, ExtractionErreur = 6, IntegrationErreur = 7 }
    /// <summary>EdiTools\FichierSortant.cs:196.</summary>
    public enum FichierSortantEtat : int { Annule = 0, ConstructionSucces = 1, EnvoiSucces = 2, EnvoiCftSucces = 3, ConstructionErreur = 6, EnvoiErreur = 7, EnvoiCftErreur = 8 }
    /// <summary>EdiTools\EdiTools.cs:197-222.</summary>
    public enum FichierType : int { NONE = 0, XML = 1, PDF = 2, TXT = 3, ZIP = 4, JPG = 5, P7F = 6, PNG = 7, TIF = 8 }

    /// <summary>EDI_SORTANT_GREFFE : l'identifiant et la cle de cryptage d'un greffe pour l'EDI.</summary>
    public sealed class EdiSortantGreffe
    {
        public DBString EDSOGR_CODE_GREFFE { get; } = new DBString();
        public DBString EDSOGR_IDENTIFIANT { get; } = new DBString();
        public DBString EDSOGR_CLE_CRYPTAGE { get; } = new DBString();
    }

    /// <summary>EdiSortant de la V2 (EdiTools\EdiSortant.cs) : sa configuration (EDI_SORTANT, EDI_SORTANT_GREFFE, EDI_SORTANT_PARAMETRE) est donnee.</summary>
    public abstract class EdiSortant
    {
        public static List<string> Actifs { get; set; } = new List<string>();
        public static Dictionary<string, string> Parametres { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static Dictionary<string, string> Reglages { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static List<EdiSortantGreffe> Greffes { get; } = new List<EdiSortantGreffe>();

        public DBString EDISOR_CODE_EDI { get; } = new DBString(20);
        public DBString EDISOR_CODE_NUMTRA { get; } = new DBString();
        public DBString EDISOR_EXTELIA_TYPE_FICHIER { get; } = new DBString();
        public DBString EDISOR_EXTELIA_PLATEFORME { get; } = new DBString();
        public DBString EDISOR_CFT_IDF { get; } = new DBString();
        public List<string> GreffesActifs => Actifs;
        public List<EdiSortantGreffe> EdiSortantGreffes => Greffes;
        protected string _codeGreffe => RIG.Common.CodeGreffeEdi;
        protected int DefaultTimeoutSeconde => 120;
        protected bool DefaultWithNolock => true;

        protected EdiSortant(string codeEdi)
        {
            EDISOR_CODE_EDI.Valeur = codeEdi;
            string R(string cle) => Reglages.TryGetValue(cle, out var v) ? v : null;
            EDISOR_CODE_NUMTRA.Valeur = R("EDISOR_CODE_NUMTRA");
            EDISOR_EXTELIA_TYPE_FICHIER.Valeur = R("EDISOR_EXTELIA_TYPE_FICHIER");
            EDISOR_EXTELIA_PLATEFORME.Valeur = R("EDISOR_EXTELIA_PLATEFORME");
            EDISOR_CFT_IDF.Valeur = R("EDISOR_CFT_IDF");
        }

        /// <summary>EdiSortant.cs:197-204 : la valeur du parametre, « » s'il n'existe pas.</summary>
        public string GetParametre(string nomParam) => Parametres.TryGetValue(nomParam, out var v) ? v : "";

        /// <summary>EdiSortant.cs:576-607 (FluxAConcatener(greffeRig, top)) : les flux extraits du greffe, par date de creation.</summary>
        public List<FluxSortant> FluxAConcatener(string greffeRig, int top)
        {
            var flux = new List<FluxSortant>();
            using (var cnx = new SqlRigConnection(RIG.Common.CodeGreffeEdi))
            using (var cmd = cnx.Commande("SELECT TOP (" + top + ") FLUX_SORTANT.* FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = @edi AND FLUSOR_ETAT = @etat AND FLUSOR_CODE_GREFFE = @g ORDER BY FLUSOR_DATE_CREATION"))
            {
                cmd.Parameters.AddWithValue("@edi", EDISOR_CODE_EDI.Valeur);
                cmd.Parameters.AddWithValue("@etat", (int)FluxSortantEtat.ExtractionSucces);
                cmd.Parameters.AddWithValue("@g", greffeRig);
                using (var dr = new SqlRigDataReader(cmd.ExecuteReader()))
                    while (dr.Read()) flux.Add(FluxSortant.Depuis(dr));
            }
            return flux;
        }

        public virtual bool EnvoyerFichier(FichierSortant ficsor) => throw new NotSupportedException("L'envoi (CFT) n'est pas joue par le banc.");
        public string ExtraireDataRigToFile(int idRig, string codeGreffe, object data) => throw new NotSupportedException("ExtraireDataRigToFile n'est pas joue par le banc.");
    }

    /// <summary>FLUX_SORTANT de la base EDI (EdiTools\FluxSortant.cs).</summary>
    public sealed class FluxSortant : SqlBase
    {
        protected override string Table => "FLUX_SORTANT";
        protected override string Cle => "FLUSOR_ID_FLUSOR";
        public override string CodeGreffe => RIG.Common.CodeGreffeEdi;
        public DBInt FLUSOR_ID_FLUSOR_FLUX_SORTANT { get; }
        public DBString FLUSOR_CODE_EDI { get; }
        public DBString FLUSOR_CODE_GREFFE { get; }
        public DBInt FLUSOR_ETAT { get; }
        public DBBinaire FLUSOR_FLUX { get; }
        public DBString FLUSOR_FLUX_TYPE { get; }
        public DBInt FLUSOR_RIG_ID { get; }
        public DBString FLUSOR_REFERENCE { get; }
        public DBInt FLUSOR_ID_FICSOR { get; }
        public DBDateTime FLUSOR_DATE_CREATION { get; }
        public DBDateTime FLUSOR_DATE_FICHIER { get; }
        public DBString FLUSOR_ERREUR { get; }
        private readonly List<PieceJointeSortant> pieces = new List<PieceJointeSortant>();
        private bool piecesLues;

        private FluxSortant()
        {
            FLUSOR_ID_FLUSOR_FLUX_SORTANT = Champ("FLUSOR_ID_FLUSOR", new DBInt());
            FLUSOR_CODE_EDI = Champ("FLUSOR_CODE_EDI", new DBString(20));
            FLUSOR_CODE_GREFFE = Champ("FLUSOR_CODE_GREFFE", new DBString(4));
            FLUSOR_ETAT = Champ("FLUSOR_ETAT", new DBInt());
            FLUSOR_FLUX = Champ("FLUSOR_FLUX", new DBBinaire());
            FLUSOR_FLUX_TYPE = Champ("FLUSOR_FLUX_TYPE", new DBString(3));
            FLUSOR_RIG_ID = Champ("FLUSOR_RIG_ID", new DBInt());
            FLUSOR_REFERENCE = Champ("FLUSOR_REFERENCE", new DBString(1024));
            FLUSOR_ID_FICSOR = Champ("FLUSOR_ID_FICSOR", new DBInt());
            FLUSOR_DATE_CREATION = Champ("FLUSOR_DATE_CREATION", new DBDateTime());
            FLUSOR_DATE_FICHIER = Champ("FLUSOR_DATE_FICHIER", new DBDateTime());
            FLUSOR_ERREUR = Champ("FLUSOR_ERREUR", new DBString());
        }

        internal static FluxSortant Depuis(SqlRigDataReader dr) { var f = new FluxSortant(); f._loadDR(dr); return f; }

        /// <summary>FluxSortant.cs:44-69 : un flux de la meme ligne, pas dans un fichier et pas « IntegrationSucces », est repris, ses pieces effacees.</summary>
        public static FluxSortant CreateFluxSortant(string codeEdi, string greffeRig, int idRig)
        {
            var flusor = new FluxSortant();
            using (var cn = new SqlRigConnection(RIG.Common.CodeGreffeEdi))
            {
                using (var cmd = cn.Commande("SELECT FLUX_SORTANT.* FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = @edi AND FLUSOR_RIG_ID = @rig AND FLUSOR_CODE_GREFFE = @g"
                                             + " AND FLUSOR_ID_FICSOR is NULL AND FLUSOR_ETAT <> " + (int)FluxSortantEtat.IntegrationSucces))
                {
                    cmd.Parameters.AddWithValue("@edi", codeEdi);
                    cmd.Parameters.AddWithValue("@rig", idRig);
                    cmd.Parameters.AddWithValue("@g", greffeRig);
                    using (var dr = new SqlRigDataReader(cmd.ExecuteReader()))
                        if (dr.Read()) flusor._loadDR(dr);
                }
                if (!flusor.FLUSOR_ID_FLUSOR_FLUX_SORTANT.isNull)
                {
                    using (var cmd = cn.Commande("DELETE FROM PIECE_JOINTE_SORTANT WHERE PIJOSO_ID_FLUSOR = " + flusor.FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur)) cmd.ExecuteNonQuery();
                    flusor.piecesLues = true;
                }
            }
            flusor.FLUSOR_ERREUR.isNull = true;
            flusor.FLUSOR_CODE_EDI.Valeur = codeEdi;
            flusor.FLUSOR_CODE_GREFFE.Valeur = greffeRig;
            flusor.FLUSOR_DATE_CREATION.Valeur = DateTime.Now;
            flusor.FLUSOR_RIG_ID.Valeur = idRig;
            return flusor;
        }

        /// <summary>FluxSortant.cs:11-35 : les pieces du flux, lues une fois (par identifiant).</summary>
        public List<PieceJointeSortant> PiecesJointesSortant
        {
            get
            {
                if (!piecesLues && !FLUSOR_ID_FLUSOR_FLUX_SORTANT.isNull)
                {
                    pieces.Clear();
                    pieces.AddRange(PieceJointeSortant.Du(FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur));
                }
                piecesLues = true;
                return pieces;
            }
        }

        /// <summary>FluxSortant.cs AddPieceJointe : une piece nouvelle du flux.</summary>
        public PieceJointeSortant AddPieceJointe(string nomPiece, FichierType typePiece)
        {
            var pj = PieceJointeSortant.CreatePieceJointeSortant(nomPiece, typePiece);
            if (!FLUSOR_ID_FLUSOR_FLUX_SORTANT.isNull) pj.PIJOSO_ID_FLUSOR.Valeur = FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur;
            pieces.Add(pj);
            piecesLues = true;
            return pj;
        }

        /// <summary>FluxSortant.cs:261-282 : le flux puis ses pieces (celles qui sont chargees).</summary>
        public override void Sauve(SqlRigConnection cnx)
        {
            var propre = cnx == null;
            var c = cnx ?? new SqlRigConnection(CodeGreffe);
            try
            {
                c.BeginTransaction("T_SAVE_FLUX_SORTANT");
                base.Sauve(c);
                foreach (var pj in pieces) { pj.PIJOSO_ID_FLUSOR.Valeur = FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur; pj.Sauve(c); }
                c.CommitTransaction("T_SAVE_FLUX_SORTANT");
            }
            catch { c.RollbackTransaction("T_SAVE_FLUX_SORTANT"); throw; }
            finally { if (propre) c.Dispose(); }
        }

        public void FLUSOR_FLUXSetFile(MemoryStream ms, SqlRigConnection cnx)
        {
            FLUSOR_FLUX.Valeur = ms.ToArray();
            if (FLUSOR_ID_FLUSOR_FLUX_SORTANT.isNull || cnx == null) return;
            using (var cmd = cnx.Commande("UPDATE FLUX_SORTANT SET FLUSOR_FLUX = @f WHERE FLUSOR_ID_FLUSOR = @id"))
            {
                cmd.Parameters.Add("@f", SqlDbType.VarBinary, -1).Value = FLUSOR_FLUX.Valeur;
                cmd.Parameters.AddWithValue("@id", FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur);
                cmd.ExecuteNonQuery();
            }
        }

        public bool FLUSOR_FLUXGetFile(Stream ms, SqlRigConnection cnx)
        {
            var octets = FLUSOR_FLUX.Valeur;
            if (octets == null) return false;
            ms.Write(octets, 0, octets.Length);
            return true;
        }

        public void SetErreurExtraction(string className, string methodName, string message, params object[] args) => SetErreur(FluxSortantEtat.ExtractionErreur, className, methodName, message, args);
        public void SetErreurIntegration(string className, string methodName, string message, params object[] args) => SetErreur(FluxSortantEtat.IntegrationErreur, className, methodName, message, args);

        /// <summary>FluxSortant.cs:145-162 (_SetErreur) : etat, message formate, journal ; le courriel a l'administrateur n'est pas envoye.</summary>
        private void SetErreur(FluxSortantEtat etat, string className, string methodName, string message, object[] args)
        {
            string messError;
            try { messError = string.Format(message, args); }
            catch (Exception ex) { messError = message + " (" + ex.Message + ")"; }
            FLUSOR_ETAT.Valeur = (int)etat;
            FLUSOR_ERREUR.Valeur = messError;
            RIG.Common.LogWrite(eLogLevel.eLog3Erreur, className, methodName, messError);
        }
    }

    /// <summary>PIECE_JOINTE_SORTANT de la base EDI (EdiTools\PieceJointeSortant.cs).</summary>
    public sealed class PieceJointeSortant : SqlBase
    {
        protected override string Table => "PIECE_JOINTE_SORTANT";
        protected override string Cle => "PIJOSO_ID_PIJOSO";
        public override string CodeGreffe => RIG.Common.CodeGreffeEdi;
        public DBInt PIJOSO_ID_PIJOSO_PIECE_JOINTE_SORTANT { get; }
        public DBInt PIJOSO_ID_FLUSOR { get; }
        public DBString PIJOSO_PIECE_NOM { get; }
        public DBString PIJOSO_PIECE_TYPE { get; }
        public DBBinaire PIJOSO_PIECE_JOINTE { get; }
        public DBString PIJOSO_BASE_VIDIGED { get; }
        public DBString PIJOSO_GUID_VIDIGED { get; }
        public DBString PIJOSO_GREFFE_BASE_VIDIGED { get; }
        public DBDateTime PIJOSO_DATE_ARCHIVAGE { get; }
        public DBDateTime PIJOSO_DATE_CREATION { get; }

        private PieceJointeSortant()
        {
            PIJOSO_ID_PIJOSO_PIECE_JOINTE_SORTANT = Champ("PIJOSO_ID_PIJOSO", new DBInt());
            PIJOSO_ID_FLUSOR = Champ("PIJOSO_ID_FLUSOR", new DBInt());
            PIJOSO_PIECE_NOM = Champ("PIJOSO_PIECE_NOM", new DBString(128));
            PIJOSO_PIECE_TYPE = Champ("PIJOSO_PIECE_TYPE", new DBString(3));
            PIJOSO_PIECE_JOINTE = Champ("PIJOSO_PIECE_JOINTE", new DBBinaire());
            PIJOSO_BASE_VIDIGED = Champ("PIJOSO_BASE_VIDIGED", new DBString());
            PIJOSO_GUID_VIDIGED = Champ("PIJOSO_GUID_VIDIGED", new DBString());
            PIJOSO_GREFFE_BASE_VIDIGED = Champ("PIJOSO_GREFFE_BASE_VIDIGED", new DBString());
            PIJOSO_DATE_ARCHIVAGE = Champ("PIJOSO_DATE_ARCHIVAGE", new DBDateTime());
            PIJOSO_DATE_CREATION = Champ("PIJOSO_DATE_CREATION", new DBDateTime());
        }

        /// <summary>PieceJointeSortant.CreatePieceJointeSortant (:33-38) : nom, type, date de creation.</summary>
        public static PieceJointeSortant CreatePieceJointeSortant(string nom, FichierType type)
        {
            var pj = new PieceJointeSortant();
            pj.PIJOSO_DATE_CREATION.Valeur = DateTime.Now;
            pj.PIJOSO_PIECE_NOM.Valeur = nom;
            pj.PIJOSO_PIECE_TYPE.Valeur = type.ToString();
            return pj;
        }

        internal static List<PieceJointeSortant> Du(int idFlux)
            => Liste(RIG.Common.CodeGreffeEdi, "SELECT * FROM PIECE_JOINTE_SORTANT WHERE PIJOSO_ID_FLUSOR = " + idFlux, () => new PieceJointeSortant());

        /// <summary>Le contenu d'un flux memoire (ecrit tout de suite si la piece existe).</summary>
        public void PIJOSO_PIECE_JOINTESetFile(MemoryStream ms, SqlRigConnection cnx)
        {
            PIJOSO_PIECE_JOINTE.Valeur = ms.ToArray();
            Sauve(cnx);
        }

        /// <summary>PieceJointeSortant.cs:88-94 : la reference du document dans VidiGED, sans son contenu.</summary>
        public void PIJOSO_PIECE_JOINTESetFile(RIGVIDIGED.eBaseVidiged baseVidiged, string guidVidiged, string codegreffeRigVidiged) => PIJOSO_PIECE_JOINTESetFile(null, baseVidiged, guidVidiged, codegreffeRigVidiged);
        public void PIJOSO_PIECE_JOINTESetFile(SqlRigConnection cnx, RIGVIDIGED.eBaseVidiged baseVidiged, string guidVidiged, string codegreffeRigVidiged)
        {
            PIJOSO_BASE_VIDIGED.Valeur = baseVidiged.ToString();
            PIJOSO_GUID_VIDIGED.Valeur = guidVidiged;
            PIJOSO_GREFFE_BASE_VIDIGED.Valeur = codegreffeRigVidiged;
            PIJOSO_DATE_ARCHIVAGE.Valeur = DateTime.Now;
            Sauve(cnx);
        }

        /// <summary>PieceJointeSortant.cs:133-176 : le contenu, ou le document VidiGED ; false s'il manque (aucun fichier n'est ecrit).</summary>
        public bool PIJOSO_PIECE_JOINTEGetFile(string fileName, SqlRigConnection cnx)
        {
            var octets = PIJOSO_PIECE_JOINTE.isNull ? (PIJOSO_GUID_VIDIGED.isNull ? null : RIGVIDIGED.Lire(PIJOSO_GUID_VIDIGED.Valeur)) : PIJOSO_PIECE_JOINTE.Valeur;
            if (octets == null) return false;
            File.WriteAllBytes(fileName, octets);
            return true;
        }
    }

    /// <summary>FICHIER_SORTANT de la base EDI (EdiTools\FichierSortant.cs).</summary>
    public sealed class FichierSortant : SqlBase
    {
        protected override string Table => "FICHIER_SORTANT";
        protected override string Cle => "FICSOR_ID_FICSOR";
        public override string CodeGreffe => RIG.Common.CodeGreffeEdi;
        public DBInt FICSOR_ID_FICSOR_FICHIER_SORTANT { get; }
        public DBString FICSOR_CODE_EDI { get; }
        public DBInt FICSOR_ETAT { get; }
        public DBString FICSOR_NOM_FICHIER { get; }
        public DBString FICSOR_FICHIER_TYPE { get; }
        public DBString FICSOR_IDF_CFT { get; }
        public DBDateTime FICSOR_DATE_CREATION { get; }
        public DBString FICSOR_ERREUR { get; }
        public DBString FICSOR_FICHIER_XMLT_NOM { get; }
        /// <summary>FICSOR_FICHIER (sa taille) et FICSOR_FICHIER_LEN : lus par EnvoyerFichier seulement, que le banc ne joue pas.</summary>
        public DBInt FICSOR_FICHIER { get; } = new DBInt();
        public DBInt FICSOR_FICHIER_LEN { get; } = new DBInt();

        private FichierSortant()
        {
            FICSOR_ID_FICSOR_FICHIER_SORTANT = Champ("FICSOR_ID_FICSOR", new DBInt());
            FICSOR_CODE_EDI = Champ("FICSOR_CODE_EDI", new DBString(20));
            FICSOR_ETAT = Champ("FICSOR_ETAT", new DBInt());
            FICSOR_NOM_FICHIER = Champ("FICSOR_NOM_FICHIER", new DBString(128));
            FICSOR_FICHIER_TYPE = Champ("FICSOR_FICHIER_TYPE", new DBString(3));
            FICSOR_IDF_CFT = Champ("FICSOR_IDF_CFT", new DBString(128));
            FICSOR_DATE_CREATION = Champ("FICSOR_DATE_CREATION", new DBDateTime());
            FICSOR_ERREUR = Champ("FICSOR_ERREUR", new DBString());
            FICSOR_FICHIER_XMLT_NOM = Champ("FICSOR_FICHIER_XMLT_NOM", new DBString(128));
        }

        /// <summary>FichierSortant.cs:58-64 : « en erreur de construction » jusqu'a preuve du contraire.</summary>
        public static FichierSortant CreateFichierSortant(string codeEdi)
        {
            var ficsor = new FichierSortant();
            ficsor.FICSOR_ETAT.Valeur = (int)FichierSortantEtat.ConstructionErreur;
            ficsor.FICSOR_CODE_EDI.Valeur = codeEdi;
            ficsor.FICSOR_DATE_CREATION.Valeur = DateTime.Now;
            return ficsor;
        }

        public bool FICSOR_FICHIERSetFile(string fullName, SqlRigConnection cnx) => Ecrire("FICSOR_FICHIER", fullName, cnx);
        public bool FICSOR_FICHIER_XMLTSetFile(string fullName, SqlRigConnection cnx) => Ecrire("FICSOR_FICHIER_XMLT", fullName, cnx);

        private bool Ecrire(string colonne, string fullName, SqlRigConnection cnx)
        {
            using (var cmd = cnx.Commande("UPDATE FICHIER_SORTANT SET " + colonne + " = @f WHERE FICSOR_ID_FICSOR = @id"))
            {
                cmd.Parameters.Add("@f", SqlDbType.VarBinary, -1).Value = File.ReadAllBytes(fullName);
                cmd.Parameters.AddWithValue("@id", FICSOR_ID_FICSOR_FICHIER_SORTANT.Valeur);
                return cmd.ExecuteNonQuery() == 1;
            }
        }

        public void SetErreurConstruction(string className, string methodName, string message, params object[] args) => SetErreur(FichierSortantEtat.ConstructionErreur, className, methodName, message, args);
        public void SetErreurEnvoi(string className, string methodName, string message, params object[] args) => SetErreur(FichierSortantEtat.EnvoiErreur, className, methodName, message, args);

        private void SetErreur(FichierSortantEtat etat, string className, string methodName, string message, object[] args)
        {
            string messError;
            try { messError = string.Format(message, args); }
            catch (Exception ex) { messError = message + " (" + ex.Message + ")"; }
            FICSOR_ETAT.Valeur = (int)etat;
            FICSOR_ERREUR.Valeur = messError;
            RIG.Common.LogWrite(eLogLevel.eLog3Erreur, className, methodName, messError);
        }
    }
}

namespace RIG.METIER.TableRef
{
    /// <summary>RigMetier\TableRef\CIVILITE.cs:59-63,109-121. Une civilité absente ne fournit aucun préfixe.</summary>
    public sealed class CIVILITE
    {
        public DBBool R_CIVILITE_SEXE_MASCULIN { get; } = new DBBool();
        public DBBool R_CIVILITE_SEXE_FEMININ { get; } = new DBBool();
        public string AbregeEdit { get; }
        internal CIVILITE(SqlRigDataReader dr)
        {
            R_CIVILITE_SEXE_MASCULIN.Charger(dr["R_CIVILITE_SEXE_MASCULIN"]);
            R_CIVILITE_SEXE_FEMININ.Charger(dr["R_CIVILITE_SEXE_FEMININ"]);
            var valeur = Convert.ToString(dr["R_CIVILITE_VALEUR"]);
            AbregeEdit = valeur != "PM" && valeur != "ND" ? Convert.ToString(dr["R_CIVILITE_ABREGE_EDIT"]) : "";
        }
    }

    /// <summary>ABREGE_PIECE (RigMetier\TableRef\ABREGE_PIECE.cs:60-70) : la ligne de cette valeur, ou null.</summary>
    public sealed class ABREGE_PIECE : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "ABREGE_PIECE";
        protected override string Cle => "R_ABREGEPIEC_ID";
        public override string CodeGreffe => greffe;
        public DBInt R_ABREGEPIEC_ID { get; }
        public DBString R_ABREGEPIEC_INFOGREFFE { get; }
        public DBString R_ABREGEPIEC_LIBELLE_ECRAN { get; }
        private ABREGE_PIECE(string greffe)
        {
            this.greffe = greffe;
            R_ABREGEPIEC_ID = Champ("R_ABREGEPIEC_ID", new DBInt());
            R_ABREGEPIEC_INFOGREFFE = Champ("R_ABREGEPIEC_INFOGREFFE", new DBString());
            R_ABREGEPIEC_LIBELLE_ECRAN = Champ("R_ABREGEPIEC_LIBELLE_ECRAN", new DBString());
        }
        public static ABREGE_PIECE GetABREGE_PIECE(string valeur, string codeGreffe)
        {
            if (string.IsNullOrEmpty(valeur)) return null;
            var a = new ABREGE_PIECE(codeGreffe);
            return a.Lire("SELECT * FROM ABREGE_PIECE WHERE R_ABREGEPIEC_VALEUR = " + new DBString(valeur).ToSQL()) ? a : null;
        }
    }

    /// <summary>FORME_JURIDIQUE_UTI (RigMetier\TableRef\FORME_JURIDIQUE_UTI.cs) : la ligne de cette valeur, ou null.</summary>
    public sealed class FORME_JURIDIQUE_UTI : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "FORME_JURIDIQUE_UTI";
        protected override string Cle => "R_FORMEJURID_ID";
        public override string CodeGreffe => greffe;
        public DBInt R_FORMEJURID_ID { get; }
        public DBString R_FORMEJURID_INFOGREFFE { get; }
        public DBString R_FORMEJURID_DEVELOPPE_EDIT { get; }
        public DBString R_FORMEJURID_SIEGE_ETRANGER { get; }
        public DBBool R_FORMEJURID_COMPTA_B { get; }
        public DBBool R_FORMEJURID_COMPTA_C { get; }
        public DBBool R_FORMEJURID_COMPTA_D { get; }
        private FORME_JURIDIQUE_UTI(string greffe)
        {
            this.greffe = greffe;
            R_FORMEJURID_ID = Champ("R_FORMEJURID_ID", new DBInt());
            R_FORMEJURID_INFOGREFFE = Champ("R_FORMEJURID_INFOGREFFE", new DBString());
            R_FORMEJURID_DEVELOPPE_EDIT = Champ("R_FORMEJURID_DEVELOPPE_EDIT", new DBString());
            R_FORMEJURID_SIEGE_ETRANGER = Champ("R_FORMEJURID_SIEGE_ETRANGER", new DBString());
            R_FORMEJURID_COMPTA_B = Champ("R_FORMEJURID_COMPTA_B", new DBBool());
            R_FORMEJURID_COMPTA_C = Champ("R_FORMEJURID_COMPTA_C", new DBBool());
            R_FORMEJURID_COMPTA_D = Champ("R_FORMEJURID_COMPTA_D", new DBBool());
        }
        public static FORME_JURIDIQUE_UTI GetFORME_JURIDIQUE_UTI(string valeur, string codeGreffe)
        {
            if (string.IsNullOrEmpty(valeur)) return null;
            var f = new FORME_JURIDIQUE_UTI(codeGreffe);
            return f.Lire("SELECT * FROM FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = " + new DBString(valeur).ToSQL()) ? f : null;
        }
        public static FORME_JURIDIQUE_UTI GetFormeJuridiqueUtiByInfogreffeRecep(string a, string codeGreffe, out bool trouve) => throw new NotSupportedException("Chemin des inscriptions, non joue.");
    }
}

namespace RIG.METIER
{
    using RIG.METIER.TableRef;

    /// <summary>RigMetier\_Dossier\InpiTransDepotImr.cs:292-302.</summary>
    public enum InpiTransDepotImrEtat : int { AEnvoyer = 1, Envoye = 2, ErreurEnvoi = 3, EnvoyeInpi = 4, RecuInpi = 5, RejeteExtelia = 6, ValideExtelia = 7, Rejete = 8, Valide = 9 }

    /// <summary>ACTE_DEPOSE (RigMetier\Depot\ActeDepose.cs) : GetActeDepose (:67), DepotRCS (:11-22), AbregePiece (:24-31).</summary>
    public sealed class ActeDepose : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "ACTE_DEPOSE";
        protected override string Cle => "ACTDP_ID_ACDPS";
        public override string CodeGreffe => greffe;
        public DBInt ACTDP_ID_ACDPS_ACTE_DEPOSE { get; }
        public DBInt ACTDP_ID_DPTRC { get; }
        public DBString ACTDP_ABREGE_PIECE { get; }
        public DBString ACTDP_DESCRIPTION { get; }
        public DBString ACTDP_FORME_PIECE { get; }
        public DBInt ACTDP_NUM_ORDRE { get; }
        public DBString ACTDP_GUID_VIDIGED { get; }
        public DBBool ACTDP_PAGE_GARDE { get; }
        public DBString ACTDP_INPI_ETAT { get; }
        private DepotRcs depot;
        private bool depotLu;
        private ActeDepose(string greffe)
        {
            this.greffe = greffe;
            ACTDP_ID_ACDPS_ACTE_DEPOSE = Champ("ACTDP_ID_ACDPS", new DBInt());
            ACTDP_ID_DPTRC = Champ("ACTDP_ID_DPTRC", new DBInt());
            ACTDP_ABREGE_PIECE = Champ("ACTDP_ABREGE_PIECE", new DBString());
            ACTDP_DESCRIPTION = Champ("ACTDP_DESCRIPTION", new DBString());
            ACTDP_FORME_PIECE = Champ("ACTDP_FORME_PIECE", new DBString());
            ACTDP_NUM_ORDRE = Champ("ACTDP_NUM_ORDRE", new DBInt());
            ACTDP_GUID_VIDIGED = Champ("ACTDP_GUID_VIDIGED", new DBString());
            ACTDP_PAGE_GARDE = Champ("ACTDP_PAGE_GARDE", new DBBool());
            ACTDP_INPI_ETAT = Champ("ACTDP_INPI_ETAT", new DBString());
        }
        public static ActeDepose GetActeDepose(int idActeDepose, string codeGreffe)
        {
            var a = new ActeDepose(codeGreffe);
            return a.Lire("SELECT * FROM ACTE_DEPOSE WHERE ACTDP_ID_ACDPS = " + idActeDepose) ? a : null;
        }
        public DepotRcs DepotRCS
        {
            get
            {
                if (!depotLu) { depot = DepotRcs.GetDepotRcs(ACTDP_ID_DPTRC.Valeur, greffe); depotLu = true; }
                return depot;
            }
        }
        public ABREGE_PIECE AbregePiece => ABREGE_PIECE.GetABREGE_PIECE(ACTDP_ABREGE_PIECE.Valeur, greffe);
    }

    /// <summary>DEPOT_RCS (RigMetier\Depot\DepotRcs.cs) : ActionRCS (:184-196, GetActionRcsByDepotRcs), Exercice (:283-295).</summary>
    public sealed class DepotRcs : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "DEPOT_RCS";
        protected override string Cle => "DPTRC_ID_DPTRC";
        public override string CodeGreffe => greffe;
        public DBInt DPTRC_ID_DPTRC_DEPOT_RCS { get; }
        public DBDateTime DPTRC_DATE { get; }
        public DBString DPTRC_NUM_DEPOT { get; }
        public DBString DPTRC_CATEGORIE_DEPOT { get; }
        public DBBool DPTRC_DIFFUSABILITE_CONFIDENTIELLE { get; }
        public DBBool DPTRC_RESULTAT_CONFIDENTIEL { get; }
        public DBBool DPTRC_PRESENTATION_SIMPLIFIEE { get; }
        public DBInt DPTRC_ID_EXRCC { get; }
        private ActionRcs action;
        private bool actionLue;
        private Exercice exercice;
        private bool exerciceLu;
        private DepotRcs(string greffe)
        {
            this.greffe = greffe;
            DPTRC_ID_DPTRC_DEPOT_RCS = Champ("DPTRC_ID_DPTRC", new DBInt());
            DPTRC_DATE = Champ("DPTRC_DATE", new DBDateTime());
            DPTRC_NUM_DEPOT = Champ("DPTRC_NUM_DEPOT", new DBString());
            DPTRC_CATEGORIE_DEPOT = Champ("DPTRC_CATEGORIE_DEPOT", new DBString());
            DPTRC_DIFFUSABILITE_CONFIDENTIELLE = Champ("DPTRC_DIFFUSABILITE_CONFIDENTIELLE", new DBBool());
            DPTRC_RESULTAT_CONFIDENTIEL = Champ("DPTRC_RESULTAT_CONFIDENTIEL", new DBBool());
            DPTRC_PRESENTATION_SIMPLIFIEE = Champ("DPTRC_PRESENTATION_SIMPLIFIEE", new DBBool());
            DPTRC_ID_EXRCC = Champ("DPTRC_ID_EXRCC", new DBInt());
        }
        public static DepotRcs GetDepotRcs(int id, string codeGreffe)
        {
            var d = new DepotRcs(codeGreffe);
            return d.Lire("SELECT * FROM DEPOT_RCS WHERE DPTRC_ID_DPTRC = " + id) ? d : null;
        }
        public ActionRcs ActionRCS
        {
            get
            {
                if (!actionLue) { action = ActionRcs.GetActionRcsByDepotRcs(DPTRC_ID_DPTRC_DEPOT_RCS.Valeur, greffe); actionLue = true; }
                return action;
            }
        }
        public Exercice Exercice
        {
            get
            {
                if (!exerciceLu) { exercice = DPTRC_ID_EXRCC.isNull ? null : Exercice.Get(DPTRC_ID_EXRCC.Valeur, greffe); exerciceLu = true; }
                return exercice;
            }
        }
    }

    /// <summary>EXERCICE.</summary>
    public sealed class Exercice : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "EXERCICE";
        protected override string Cle => "EXRCC_ID_EXRCC";
        public override string CodeGreffe => greffe;
        public DBInt EXRCC_ID_EXRCC { get; }
        public DBDateTime EXRCC_DATE_CLOTURE { get; }
        private Exercice(string greffe)
        {
            this.greffe = greffe;
            EXRCC_ID_EXRCC = Champ("EXRCC_ID_EXRCC", new DBInt());
            EXRCC_DATE_CLOTURE = Champ("EXRCC_DATE_CLOTURE", new DBDateTime());
        }
        internal static Exercice Get(int id, string greffe) { var e = new Exercice(greffe); return e.Lire("SELECT * FROM EXERCICE WHERE EXRCC_ID_EXRCC = " + id) ? e : null; }
    }

    /// <summary>EVENEMENT_RCS : son code.</summary>
    public sealed class EvenementRcs : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "EVENEMENT_RCS";
        protected override string Cle => "EVNRC_ID_EVNRC";
        public override string CodeGreffe => greffe;
        public DBInt EVNRC_ID_EVNRC { get; }
        public DBString EVNRC_CODE_EVENEMENT_RCS { get; }
        internal EvenementRcs(string greffe)
        {
            this.greffe = greffe;
            EVNRC_ID_EVNRC = Champ("EVNRC_ID_EVNRC", new DBInt());
            EVNRC_CODE_EVENEMENT_RCS = Champ("EVNRC_CODE_EVENEMENT_RCS", new DBString());
        }
    }

    /// <summary>ACTION_RCS (RigMetier\ActionRcs\ActionRcs.cs) : GetActionRcsByDepotRcs (:83-94), Dossier (:438), EvenementsRcs (:473-481).
    /// Les membres des inscriptions (PassageCfe, Demandes...) ne sont pas joues ici.</summary>
    public sealed class ActionRcs : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "ACTION_RCS";
        protected override string Cle => "ACTRC_ID_ACTRC";
        public override string CodeGreffe => greffe;
        public DBInt ACTRC_ID_ACTRC_ACTION_RCS { get; }
        public DBInt ACTRC_ID_DSRCS { get; }
        public DBString ACTRC_CODE_PROSS { get; }
        private ActionRcs(string greffe)
        {
            this.greffe = greffe;
            ACTRC_ID_ACTRC_ACTION_RCS = Champ("ACTRC_ID_ACTRC", new DBInt());
            ACTRC_ID_DSRCS = Champ("ACTRC_ID_DSRCS", new DBInt());
            ACTRC_CODE_PROSS = Champ("ACTRC_CODE_PROSS", new DBString());
        }
        public static ActionRcs GetActionRcsByDepotRcs(int idDepotRcs, string codeGreffe)
        {
            var a = new ActionRcs(codeGreffe);
            return a.Lire("SELECT * FROM ACTION_RCS WHERE  ACTRC_ID_DPTRC = " + idDepotRcs) ? a : null;
        }
        public DossierRCS Dossier => ACTRC_ID_DSRCS.isNull ? null : DossierRCS.Get(ACTRC_ID_DSRCS.Valeur, greffe);
        public NonInscrit NonInscrit => null;   // la selection (jointure DOSSIER_RCS) ne prend que des inscrits
        public List<EvenementRcs> EvenementsRcs
            => Liste(greffe, "SELECT * FROM EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = " + ACTRC_ID_ACTRC_ACTION_RCS.Valeur + " order by EVNRC_NUM_ORDRE", () => new EvenementRcs(greffe));
        public PassageCfe PassageCfe => throw new NotSupportedException("Chemin des inscriptions, non joue.");
        public DepotRcs DepotRcs => throw new NotSupportedException("Chemin des inscriptions, non joue.");
        public Demande DemandeFormaliteRcs => throw new NotSupportedException("Chemin des inscriptions, non joue.");
        public List<Demande> Demandes => throw new NotSupportedException("Chemin des inscriptions, non joue.");
        public ActionRcs ActionRcsFormaliteBE => throw new NotSupportedException("Chemin des inscriptions, non joue.");
    }

    /// <summary>DOSSIER_RCS (RigMetier\_Dossier\DossierRCS.cs) : IsPP (:703), IsPM (:740-748), Designation (:599, :615), isType1 (:649-658),
    /// EtablissementReferent (:868-893), EtablissementSiege (:901-920), EtablissementPremierEtblsRessort (:928-950).</summary>
    public sealed class DossierRCS : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "DOSSIER_RCS";
        protected override string Cle => "DSSRC_ID_DSRCS";
        public override string CodeGreffe => greffe;
        public DBInt DSSRC_ID_DSRCS_DOSSIER_RCS { get; }
        public DBString DSSRC_NUM_GESTION { get; }
        public DBString DSSRC_SIREN { get; }
        public DBString DSSRC_TYPE_RCS { get; }
        private InscritPM inscritPm;
        private bool inscritPmLu;
        private InscritPP inscritPp;
        private bool inscritPpLu;
        private DossierRCS(string greffe)
        {
            this.greffe = greffe;
            DSSRC_ID_DSRCS_DOSSIER_RCS = Champ("DSSRC_ID_DSRCS", new DBInt());
            DSSRC_NUM_GESTION = Champ("DSSRC_NUM_GESTION", new DBString());
            DSSRC_SIREN = Champ("DSSRC_SIREN", new DBString());
            DSSRC_TYPE_RCS = Champ("DSSRC_TYPE_RCS", new DBString());
        }
        internal static DossierRCS Get(int id, string greffe) { var d = new DossierRCS(greffe); return d.Lire("SELECT * FROM DOSSIER_RCS WHERE DSSRC_ID_DSRCS = " + id) ? d : null; }

        public InscritPM InscritPM
        {
            get
            {
                if (!inscritPmLu) { inscritPm = InscritPM.Du(this); inscritPmLu = true; }
                return inscritPm;
            }
        }
        public bool IsPM => InscritPM != null;
        private InscritPP InscritPP
        {
            get
            {
                if (!inscritPpLu) { inscritPp = InscritPP.Du(this); inscritPpLu = true; }
                return inscritPp;
            }
        }
        public bool IsPP => InscritPP != null;
        /// <summary>DossierRCS.cs:599,615. Pour une PP, exécuter PersonnePhysiqueEx de RigMetier\Divers\Metier.cs.</summary>
        public string Designation => IsPM ? InscritPM.INSPM_DENOMINATION_USAGE.Valeur : (IsPP ? InscritPP.DesignationAvecCivilite() : "");
        public bool isType1 => DSSRC_TYPE_RCS.Valeur == "AC" || DSSRC_TYPE_RCS.Valeur.Substring(1, 1) == "1";
        public Etablissement EtablissementReferent
        {
            get
            {
                if (DSSRC_TYPE_RCS.Valeur == "AC") return EtablissementPremierEtblsRessort;
                if (IsPM) return isType1 ? (InscritPM.IsSiegeEtranger ? EtablissementPremierEtblsRessort : EtablissementSiege) : EtablissementPremierEtblsRessort;
                return EtablissementPremierEtblsRessort;
            }
        }
        public Etablissement EtablissementSiege
            => !IsPM ? null : Etablissement.Dernier(greffe, "SELECT top 1 * FROM ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE in ('SPM', 'HRM') and ETBLS_SUPPRIME = 0 and ETBLS_ID_DSRCS = " + DSSRC_ID_DSRCS_DOSSIER_RCS.Valeur);
        public Etablissement EtablissementPremierEtblsRessort
            => Etablissement.Dernier(greffe, "SELECT top 1 * FROM ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE in ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM') "
                + "and ETBLS_SUPPRIME = 0 and (ETBLS_CODE_GREFFE is null or ETBLS_CODE_GREFFE = (select CODE_GREFFE_POURADRESSE from INFO_GREFFE))"
                + "and ETBLS_ID_DSRCS = " + DSSRC_ID_DSRCS_DOSSIER_RCS.Valeur
                + " order by case when ETBLS_TYPE_ADRESSE in ('EPP', 'EPM', 'ESM', 'APA') then 1 when  ETBLS_TYPE_ADRESSE= 'EC' then 2 else 3  end, ETBLS_NUM_ORDRE");
        public Entreprise GetEntreprise() => throw new NotSupportedException("Chemin des inscriptions, non joue.");
    }

    /// <summary>RigMetier\_Dossier\InscritPP.cs:88-117 et DossierRCS.cs:686-703. Seule la lecture est adaptée au banc.</summary>
    internal sealed class InscritPP : IPersonnePhysique
    {
        public DBString PpPatronyme { get; }
        public DBString PpNomUsage { get; }
        public DBString PpPrenomUsage { get; }
        public DBString PpPrenoms { get; }
        public CIVILITE Civilite { get; }

        private InscritPP(SqlRigDataReader dr)
        {
            PpPatronyme = new DBString(Convert.ToString(dr["INSPP_PATRONYME"]));
            PpNomUsage = new DBString(Convert.ToString(dr["INSPP_NOM_USAGE"]));
            PpPrenomUsage = new DBString(Convert.ToString(dr["INSPP_PRENOM_USAGE"]));
            PpPrenoms = new DBString(Convert.ToString(dr["INSPP_PRENOMS_ETAT_CIVIL"]));
            if (dr["R_CIVILITE_VALEUR"] != DBNull.Value) Civilite = new CIVILITE(dr);
        }

        internal static InscritPP Du(DossierRCS dossier)
        {
            using (var cn = new SqlRigConnection(dossier.CodeGreffe))
            using (var dr = cn.select("SELECT * FROM INSCRIT_PP LEFT JOIN CIVILITE ON R_CIVILITE_VALEUR = NULLIF(INSPP_CIVILITE, '') "
                + "WHERE INSPP_ID_DSRCS = " + dossier.DSSRC_ID_DSRCS_DOSSIER_RCS.ToSQL()))
                return dr.Read() ? new InscritPP(dr) : null;
        }
    }

    /// <summary>INSCRIT_PM (RigMetier\_Dossier\InscritPM.cs) : Designation (:143), FormeJuridique (:188-197), IsSiegeEtranger (:124-136).</summary>
    public sealed class InscritPM : SqlBase
    {
        private readonly DossierRCS dossier;
        protected override string Table => "INSCRIT_PM";
        protected override string Cle => "INSPM_ID_INSPM";
        public override string CodeGreffe => dossier.CodeGreffe;
        public DBInt INSPM_ID_INSPM { get; }
        public DBString INSPM_DENOMINATION_USAGE { get; }
        public DBString INSPM_FORME_JURIDIQUE_UTI { get; }
        private InscritPM(DossierRCS dossier)
        {
            this.dossier = dossier;
            INSPM_ID_INSPM = Champ("INSPM_ID_INSPM", new DBInt());
            INSPM_DENOMINATION_USAGE = Champ("INSPM_DENOMINATION_USAGE", new DBString());
            INSPM_FORME_JURIDIQUE_UTI = Champ("INSPM_FORME_JURIDIQUE_UTI", new DBString());
        }
        internal static InscritPM Du(DossierRCS d) { var i = new InscritPM(d); return i.Lire("SELECT * FROM INSCRIT_PM WHERE INSPM_ID_DSRCS = " + d.DSSRC_ID_DSRCS_DOSSIER_RCS.Valeur) ? i : null; }
        public FORME_JURIDIQUE_UTI FormeJuridique => FORME_JURIDIQUE_UTI.GetFORME_JURIDIQUE_UTI(INSPM_FORME_JURIDIQUE_UTI.Valeur, dossier.CodeGreffe);
        public bool IsSiegeEtranger
        {
            get
            {
                var siege = dossier.EtablissementSiege;
                var fj = FormeJuridique;
                if (fj == null) return false;
                var etranger = fj.R_FORMEJURID_SIEGE_ETRANGER.Valeur;
                return etranger == "1" || (etranger == "2" && siege != null && ((siege.Adresse != null && siege.Adresse.isEtrangere) || siege.ETBLS_CODE_GREFFE.Valeur == "9999"));
            }
        }
    }

    /// <summary>ETABLISSEMENT : son adresse (ETBLS_ID_ADRBS) et son greffe.</summary>
    public sealed class Etablissement : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "ETABLISSEMENT";
        protected override string Cle => "ETBLS_ID_ETBLS";
        public override string CodeGreffe => greffe;
        public DBInt ETBLS_ID_ETBLS { get; }
        public DBInt ETBLS_ID_ADRBS { get; }
        public DBString ETBLS_CODE_GREFFE { get; }
        private Etablissement(string greffe)
        {
            this.greffe = greffe;
            ETBLS_ID_ETBLS = Champ("ETBLS_ID_ETBLS", new DBInt());
            ETBLS_ID_ADRBS = Champ("ETBLS_ID_ADRBS", new DBInt());
            ETBLS_CODE_GREFFE = Champ("ETBLS_CODE_GREFFE", new DBString());
        }
        /// <summary>La DERNIERE ligne lue (DossierRCS.cs:942-945, « while (dr.Read()) »).</summary>
        internal static Etablissement Dernier(string greffe, string requete) => Liste(greffe, requete, () => new Etablissement(greffe)).LastOrDefault();
        public AdresseBase Adresse => ETBLS_ID_ADRBS.isNull ? null : AdresseBase.Get(ETBLS_ID_ADRBS.Valeur, greffe);
    }

    /// <summary>ADRESSE_BASE (RigMetier\ADRESSE\AdresseBase.cs) : Ligne1 (:860-868), Ligne2 (:872-876), BureauDistributeur (:879-883),
    /// isFrance / isEtrangere (:842-846).</summary>
    public sealed class AdresseBase : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "ADRESSE_BASE";
        protected override string Cle => "ADRBS_ID_ADRBS";
        public override string CodeGreffe => greffe;
        public DBInt ADRBS_ID_ADRBS { get; }
        public DBString ADRBS_NUM_VOIE { get; }
        public DBString ADRBS_COMPLEMENT_NO { get; }
        public DBString ADRBS_TYPE_VOIE { get; }
        public DBString ADRBS_NOM_VOIE { get; }
        public DBString ADRBS_BOITE_POSTALE { get; }
        public DBString ADRBS_SUITE_ADRESSE { get; }
        public DBString ADRBS_LOCALITE_POSTALE { get; }
        public DBString ADRBS_CEDEX { get; }
        public DBString ADRBS_CODE_POSTAL { get; }
        public DBString ADRBS_PAYS { get; }
        private AdresseBase(string greffe)
        {
            this.greffe = greffe;
            ADRBS_ID_ADRBS = Champ("ADRBS_ID_ADRBS", new DBInt());
            ADRBS_NUM_VOIE = Champ("ADRBS_NUM_VOIE", new DBString());
            ADRBS_COMPLEMENT_NO = Champ("ADRBS_COMPLEMENT_NO", new DBString());
            ADRBS_TYPE_VOIE = Champ("ADRBS_TYPE_VOIE", new DBString());
            ADRBS_NOM_VOIE = Champ("ADRBS_NOM_VOIE", new DBString());
            ADRBS_BOITE_POSTALE = Champ("ADRBS_BOITE_POSTALE", new DBString());
            ADRBS_SUITE_ADRESSE = Champ("ADRBS_SUITE_ADRESSE", new DBString());
            ADRBS_LOCALITE_POSTALE = Champ("ADRBS_LOCALITE_POSTALE", new DBString());
            ADRBS_CEDEX = Champ("ADRBS_CEDEX", new DBString());
            ADRBS_CODE_POSTAL = Champ("ADRBS_CODE_POSTAL", new DBString());
            ADRBS_PAYS = Champ("ADRBS_PAYS", new DBString());
        }
        internal static AdresseBase Get(int id, string greffe) { var a = new AdresseBase(greffe); return a.Lire("SELECT * FROM ADRESSE_BASE WHERE ADRBS_ID_ADRBS = " + id) ? a : null; }

        private string Libelle(string requete)
        {
            using (var cn = new SqlRigConnection(greffe))
            using (var dr = cn.select(requete))
                return dr.Read() ? Convert.ToString(dr["L"]) : null;
        }
        public string Ligne0 => "";
        public string Ligne1
        {
            get
            {
                var typeVoie = ADRBS_TYPE_VOIE.isNull ? null : Libelle("SELECT R_TYPEVOIE_LIBELLE_ECRAN AS L FROM TYPE_VOIE WHERE R_TYPEVOIE_VALEUR = " + ADRBS_TYPE_VOIE.ToSQL());
                var ligne1 = (ADRBS_NUM_VOIE.Valeur + " " + ADRBS_COMPLEMENT_NO.Valeur + " " + (typeVoie ?? ADRBS_TYPE_VOIE.Valeur) + " " + ADRBS_NOM_VOIE.Valeur).Trim();
                return new System.Text.RegularExpressions.Regex("[ ]{2,}").Replace(ligne1, " ");
            }
        }
        public string Ligne2 => ((ADRBS_BOITE_POSTALE.Valeur.Length > 0 ? "BP " + ADRBS_BOITE_POSTALE.Valeur + " " : "") + ADRBS_SUITE_ADRESSE.Valeur).Replace("  ", " ").Trim();
        public string BureauDistributeur => ADRBS_LOCALITE_POSTALE.Valeur + (ADRBS_CEDEX.Valeur.Length > 0 ? " CEDEX" + (ADRBS_CEDEX.Valeur != "." ? " " + ADRBS_CEDEX.Valeur : "") : "");
        public bool isFrance
        {
            get
            {
                if (ADRBS_PAYS.isNull) return false;
                var p = Libelle("SELECT R_PAYS_VALEUR AS L FROM PAYS WHERE R_PAYS_VALEUR = " + ADRBS_PAYS.ToSQL());
                return p != null && (p == "FRA" || p == "");
            }
        }
        public bool isEtrangere => !isFrance;
    }

    /// <summary>INPI_TRANS_DEPOT_IMR (RigMetier\_Dossier\InpiTransDepotImr.cs:52-66, CreateInpiTransDepotImr(cnx, acteDepose, ...)).</summary>
    public sealed class InpiTransDepotImr : SqlBase
    {
        private readonly string greffe;
        protected override string Table => "INPI_TRANS_DEPOT_IMR";
        protected override string Cle => "ITDI_ID_ITDI";
        public override string CodeGreffe => greffe;
        public DBInt ITDI_ID_ITDI_INPI_TRANS_DEPOT_IMR { get; }
        public DBInt ITDI_ID_ACDPS { get; }
        public DBBool ITDI_IS_LAST { get; }
        public DBDateTime ITDI_DATE_ENVOI { get; }
        private InpiTransDepotImr(string greffe)
        {
            this.greffe = greffe;
            ITDI_ID_ITDI_INPI_TRANS_DEPOT_IMR = Champ("ITDI_ID_ITDI", new DBInt());
            ITDI_ID_ACDPS = Champ("ITDI_ID_ACDPS", new DBInt());
            ITDI_IS_LAST = Champ("ITDI_IS_LAST", new DBBool());
            ITDI_DATE_ENVOI = Champ("ITDI_DATE_ENVOI", new DBDateTime());
        }
        public static InpiTransDepotImr CreateInpiTransDepotImr(SqlRigConnection cnxRig, ActeDepose acteDepose, DateTime dateEnvoi, string codeGreffe)
        {
            var itdi = new InpiTransDepotImr(codeGreffe);
            itdi.ITDI_ID_ACDPS.Valeur = acteDepose.ACTDP_ID_ACDPS_ACTE_DEPOSE.Valeur;
            itdi.ITDI_DATE_ENVOI.Valeur = dateEnvoi;
            itdi.ITDI_IS_LAST.Valeur = true;
            foreach (var ancien in Liste(codeGreffe, "SELECT * FROM INPI_TRANS_DEPOT_IMR WHERE ITDI_ID_ACDPS = " + acteDepose.ACTDP_ID_ACDPS_ACTE_DEPOSE.Valeur, () => new InpiTransDepotImr(codeGreffe)))
            {
                ancien.ITDI_IS_LAST.Valeur = false;
                ancien.Sauve(cnxRig);
            }
            itdi.Sauve(cnxRig);
            return itdi;
        }
        public static InpiTransDepotImr CreateInpiTransDepotImr(SqlRigConnection cnxRig, InscriptionRCS inscriptionRcs, DateTime dateEnvoi, string codeGreffe)
            => throw new NotSupportedException("Chemin des inscriptions, non joue.");
    }

    // Les coquilles du chemin des inscriptions et des non-inscrits (nommees par les deux classes XML, jamais appelees ici).
    public sealed class InscriptionRCS : SqlBase
    {
        protected override string Table => throw new NotSupportedException();
        protected override string Cle => throw new NotSupportedException();
        public override string CodeGreffe => throw new NotSupportedException();
        public enum TypeInscription { immatriculation = 'I', immatriculationSecondaire = 'S', insertionComplémentaire = 'C', modification = 'M', radiation = 'R', BE = 'B' }
        public TypeInscription INSRC_TYPE_INS_RCS_Enum => throw new NotSupportedException();
        public DBString INSRC_TYPE_INS_RCS { get; } = new DBString();
        public DBInt INSRC_ID_INSRC_INSCRIPTION_RCS { get; } = new DBInt();
        public DBString INSRC_NUM_CHRONO { get; } = new DBString();
        public DBDateTime INSRC_DATE_FORMALITE { get; } = new DBDateTime();
        public ActionRcs ActionRCS => throw new NotSupportedException();
    }
    public sealed class PassageCfe
    {
        public DBString PSSGC_NUM_LIAISON { get; } = new DBString();
        public DBString PSSGC_NUM_LIAISON_OLD { get; } = new DBString();
        public DBString PSSGC_TYPE_LIASSE_CFE { get; } = new DBString();
    }
    public sealed class Demande
    {
        public DBInt DMND_ID_DMND_DEMANDE { get; } = new DBInt();
        public DBString DMND_CODE_PROSS { get; } = new DBString();
        public ActionRcs ActionRCS => throw new NotSupportedException();
        public ActionRcs ActionRcsFormaliteBE => throw new NotSupportedException();
    }
    public sealed class Entreprise
    {
        public DBString ENTRP_CIVILITE { get; } = new DBString();
        public DBString ENTRP_FORME_JURIDIQUE_UTI { get; } = new DBString();
    }
    public sealed class NonInscrit
    {
        public DBInt NINSC_ID_NINSC_NON_INSCRIT { get; } = new DBInt();
        public DBString NINSC_NUM_NON_INSCRIT { get; } = new DBString();
        public DBString NINSC_NUM_SIREN { get; } = new DBString();
        public string Designation => throw new NotSupportedException();
        public bool IsPP => throw new NotSupportedException();
        public bool IsPM => throw new NotSupportedException();
        public FORME_JURIDIQUE_UTI FormeJuridique => throw new NotSupportedException();
        public Etablissement EtablissementReferent => throw new NotSupportedException();
    }
}

namespace AmiSystem
{
    /// <summary>AmiLog : AmiStream.cs:154 ecrit au journal quand un fichier est verrouille ; ici la console.</summary>
    public sealed class AmiLog
    {
        public static bool CanLog(string module) => true;
        public static AmiLog LogDefault { get; } = new AmiLog();
        public void Write(int niveau, string module, string methode, string message, params object[] args) => Console.WriteLine("LOG " + module + "." + methode + " : " + string.Format(message, args));
    }

    /// <summary>AmiSHA.CreateSHA2FromByte (AmiSystem\AmiSHA.cs:29-34), recopiee : le fichier de la V2 tire HashLib et AmiLog pour ses autres fonctions.</summary>
    public static class AmiSHA
    {
        public static byte[] CreateSHA2FromByte(byte[] inputBytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return sha.ComputeHash(inputBytes);
        }
    }

    /// <summary>ListeParametre (AmiSystem\ListeParametre.cs) : SetParametre (:121-133) remplace la valeur d'une cle deja la, sinon l'ajoute ;
    /// ToString (:297-309) : « cle=valeur » separes par « ; », dans l'ordre d'ajout.</summary>
    public sealed class ListeParametre
    {
        private readonly List<KeyValuePair<string, string>> parametres = new List<KeyValuePair<string, string>>();
        public void SetParametre(string param, string valeur)
        {
            var i = parametres.FindIndex(p => string.Equals(p.Key, param, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) parametres[i] = new KeyValuePair<string, string>(parametres[i].Key, valeur);
            else parametres.Add(new KeyValuePair<string, string>(param, valeur));
        }
        public override string ToString() => string.Join(";", parametres.Select(p => p.Key + "=" + p.Value));
    }
}

namespace AmiArchives
{
    /// <summary>AmiArchive (AmiArchives\AmiArchive.cs) : ici System.IO.Compression au lieu de SevenZip ; les fichiers du dossier, a plat.</summary>
    public sealed class AmiArchive : IDisposable
    {
        private readonly string fichier, racine;
        private readonly List<string> aAjouter = new List<string>();
        public AmiArchive(string fileName, string pathRoot) { fichier = fileName; racine = pathRoot; }
        public SevenZip.OutArchiveFormat ArchiveFormat { get; set; }
        public void InsertDirectory(string dossier) => aAjouter.AddRange(Directory.GetFiles(dossier).Where(f => !string.Equals(f, fichier, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal));
        public bool MakeArchive()
        {
            using (var archive = ZipFile.Open(fichier, ZipArchiveMode.Create))
                foreach (var f in aAjouter) archive.CreateEntryFromFile(f, Path.GetFileName(f), CompressionLevel.Optimal);
            return true;
        }
        public void Dispose() { }
    }
}

namespace SevenZip { public enum OutArchiveFormat { SevenZip, Zip, GZip, BZip2, Tar, XZ } }

namespace AmiAspose
{
    /// <summary>AmiAsposePdf.RemoveFirstPage : ici PDFsharp (la V2 passe par Aspose : les octets different, les pages non).</summary>
    public static class AmiAsposePdf
    {
        public static bool OptimizeOnSave { get; set; }
        public static void RemoveFirstPage(string source, string destination)
        {
            byte[] octets;
            using (var entree = new MemoryStream(File.ReadAllBytes(source)))
            using (var document = PdfSharp.Pdf.IO.PdfReader.Open(entree, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify))
            {
                if (document.PageCount > 0) document.Pages.RemoveAt(0);
                using (var sortie = new MemoryStream()) { document.Save(sortie, false); octets = sortie.ToArray(); }
            }
            File.WriteAllBytes(destination, octets);
        }
    }
}

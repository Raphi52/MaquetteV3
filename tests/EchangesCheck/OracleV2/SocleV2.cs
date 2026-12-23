// LE SOCLE MINIMAL DE RIG v2 sous lequel tourne, SANS UNE LIGNE CHANGEE, le code V2 de l'envoi des avis RCS a la Banque de
// France (Edi\DLL\EdiMetier\EdiBanqueFrance\EdiBanqueFranceAvisRCSEdiSortant.cs et EdiBanqueFrance.cs, compiles depuis les
// sources V2 par OracleV2.proj).
//
// Pourquoi un socle et pas les DLL de RIG v2 : RigTools trouve les bases d'un greffe dans le REGISTRE Windows
// (HKLM\SOFTWARE\Wow6432Node\RIG\<greffe>\General, RigTools\TOOLS\RigGreffe.cs:670-759) ; les y faire pointer vers des bases
// jetables demanderait d'ecrire le registre du poste. Ce fichier remplace donc la seule PLOMBERIE (connexions, lecture et
// ecriture d'une ligne) ; ce que l'echange DECIDE -- quels avis, quel texte, quel fichier, quels etats -- est le code V2.
// Chaque morceau qui porte une regle est recopie de la V2 et cite (fichier:ligne). Les noms et la casse suivent la V2.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog0Debug, eLog1Info, eLog2Warning, eLog3Erreur }

    public static class Common
    {
        public static string CodeGreffeRig { get; set; } = "";
        /// <summary>Le « greffe » de la base EDI (RigGreffe.cs, CodeGreffeBaseEdi).</summary>
        public static string CodeGreffeEdi { get; set; } = "EDI";
        public static string Tmp { get; set; } = Path.GetTempPath();
        public static string GetTmpPath() => Tmp;

        public static void LogWrite(eLogLevel niveau, string classe, string methode, string message, params object[] args)
        {
            string texte;
            try { texte = args.Length == 0 ? message : string.Format(message, args); }
            catch (FormatException) { texte = message; }
            Console.WriteLine("LOG " + niveau + " " + classe + "." + methode + " : " + texte);
        }

        public static void LogWrite(Exception ex) => Console.WriteLine("LOG eLog3Erreur exception : " + ex);
    }

    /// <summary>RigGreffe : ici, la chaine de connexion de chaque « greffe » (base RIG d'un greffe, ou base EDI) est donnee.</summary>
    public sealed class RigGreffe
    {
        private static readonly Dictionary<string, string> Connexions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, RIG.SQL.SqlRigConnection> Globales = new Dictionary<string, RIG.SQL.SqlRigConnection>(StringComparer.OrdinalIgnoreCase);
        private readonly string code;
        private RigGreffe(string code) { this.code = code; }

        public static void Inscrire(string code, string connexion) => Connexions[code.Trim()] = connexion;
        public static string Connexion(string code)
        {
            if (!Connexions.TryGetValue(code.Trim(), out var c)) throw new InvalidOperationException("Greffe inconnu du socle : " + code);
            return c;
        }

        public static RigGreffe GetGreffe(string codeGreffe) => new RigGreffe(codeGreffe);

        /// <summary>La connexion partagee du greffe (RigGreffe.GlobalSqlRigConnection, :1021).</summary>
        public RIG.SQL.SqlRigConnection GlobalSqlRigConnection()
        {
            if (!Globales.TryGetValue(code, out var cn)) Globales[code] = cn = new RIG.SQL.SqlRigConnection(Connexion(code));
            return cn;
        }
    }
}

namespace RIG.SQL
{
    /// <summary>Ce que LigneV2 fait d'un champ : sa valeur de parametre et sa lecture depuis la base.</summary>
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

        public virtual string ToSQL() => _isNull ? "null" : __valeur.ToString();
        public override string ToString() => _isNull ? "" : __valeur.ToString();
        public object Parametre => _isNull ? (object)DBNull.Value : __valeur;
        public abstract void Charger(object valeur);
    }

    public sealed class DBString : DBModel<string>
    {
        private readonly int _longueurMax;
        public DBString() { }
        public DBString(string valeur) { Valeur = valeur; }
        public DBString(int maxLength) { _longueurMax = maxLength; }
        protected override string _valeurNull() => "";   // DBObject.cs:113

        /// <summary>Une chaine vide est null (DBObject.cs:158-174).</summary>
        public override string Valeur
        {
            get { return _isNull ? _valeurNull() : __valeur; }
            set { if (string.IsNullOrEmpty(value)) { _isNull = true; __valeur = _valeurNull(); } else { __valeur = value; _isNull = false; } }
        }

        public override string ToSQL() => _isNull ? "null" : "'" + __valeur.Replace("'", "''") + "'";   // DBObject.cs:119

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
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToInt32(valeur); }
    }

    public sealed partial class DBDateTime : DBModel<DateTime>
    {
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = (DateTime)valeur; }
    }

    public sealed class DBBinaire : DBModel<byte[]>
    {
        public override void Charger(object valeur) => Valeur = valeur == null || valeur == DBNull.Value ? null : (byte[])valeur;
    }

    /// <summary>SqlRigConnection : une connexion, sa transaction nommee, et select.</summary>
    // « partial », non scelle : le temoin des avis judiciaires, des MOF / ROF et des correctifs (OracleBdf.proj, SocleBdf.cs) complete ce socle.
    public partial class SqlRigConnection : IDisposable
    {
        private readonly SqlConnection cn;
        private SqlTransaction tx;
        public SqlRigConnection(string connexion) { cn = new SqlConnection(connexion); cn.Open(); }

        // Une transaction ouverte dans une autre se referme avec elle (@@TRANCOUNT), comme sur SQL Server.
        private int profondeur;
        public void BeginTransaction(string nom) { if (tx == null) tx = cn.BeginTransaction(nom); else profondeur++; }
        public void CommitTransaction(string nom) { if (profondeur > 0) { profondeur--; return; } tx.Commit(); tx = null; }
        public void RollbackTransaction(string nom) { if (tx != null) { tx.Rollback(); tx = null; profondeur = 0; } }

        public SqlCommand Commande(string sql) => new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        public SqlRigDataReader select(string sql) => new SqlRigDataReader(Commande(sql).ExecuteReader());
        public void Dispose() { tx?.Dispose(); cn.Dispose(); }
    }

    public sealed partial class SqlRigDataReader : IDisposable
    {
        private readonly SqlDataReader dr;
        internal SqlRigDataReader(SqlDataReader dr) { this.dr = dr; }
        public bool Read() => dr.Read();
        public int GetIntValeur(string colonne) => Convert.ToInt32(dr[colonne]);
        internal object this[string colonne] => dr[colonne];
        internal bool A(string colonne) { for (var i = 0; i < dr.FieldCount; i++) if (dr.GetName(i) == colonne) return true; return false; }
        public void Dispose() => dr.Dispose();
    }

    /// <summary>Une ligne d'une table : ses champs par nom de colonne, lus par SELECT table.*, ecrits par INSERT / UPDATE.</summary>
    public abstract class LigneV2
    {
        protected abstract string Table { get; }
        protected abstract string Cle { get; }
        public abstract string CodeGreffe { get; }
        private readonly Dictionary<string, IChampV2> champs = new Dictionary<string, IChampV2>();

        protected TDB Champ<TDB>(string colonne, TDB champ) where TDB : IChampV2 { champs[colonne] = champ; return champ; }

        internal void Charger(SqlRigDataReader dr)
        {
            foreach (var c in champs) if (dr.A(c.Key)) c.Value.Charger(dr[c.Key]);
        }

        /// <summary>Lit la premiere ligne de la requete (les constructeurs « (requete, codeGreffe) » de la V2).</summary>
        protected bool Lire(string requete)
        {
            using (var cn = new SqlRigConnection(RIG.TOOLS.RigGreffe.Connexion(CodeGreffe)))
            using (var dr = cn.select(requete))
            {
                if (!dr.Read()) return false;
                Charger(dr);
                return true;
            }
        }

        /// <summary>Sauve(cnx) : INSERT si la cle est nulle (puis la cle lue), UPDATE sinon ; <paramref name="cnx"/> null : sa propre connexion.</summary>
        public void Sauve(SqlRigConnection cnx)
        {
            var propre = cnx == null;
            var c = cnx ?? new SqlRigConnection(RIG.TOOLS.RigGreffe.Connexion(CodeGreffe));
            try
            {
                var cle = (DBInt)champs[Cle];
                var autres = champs.Where(p => p.Key != Cle).ToList();
                var sql = cle.isNull
                    ? "INSERT INTO " + Table + " (" + string.Join(", ", autres.Select(p => p.Key)) + ") VALUES (" + string.Join(", ", autres.Select(p => "@" + p.Key)) + "); SELECT CONVERT(int, SCOPE_IDENTITY());"
                    : "UPDATE " + Table + " SET " + string.Join(", ", autres.Select(p => p.Key + " = @" + p.Key)) + " WHERE " + Cle + " = @" + Cle + "; SELECT @" + Cle + ";";
                using (var cmd = c.Commande(sql))
                {
                    foreach (var p in champs)
                    {
                        var valeur = p.Value.Parametre;
                        var parametre = cmd.Parameters.AddWithValue("@" + p.Key, valeur);
                        if (p.Value is DBBinaire) parametre.SqlDbType = SqlDbType.VarBinary;
                        if (p.Value is DBDateTime) parametre.SqlDbType = SqlDbType.DateTime;
                    }
                    cle.Valeur = Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
            finally { if (propre) c.Dispose(); }
        }
    }
}

namespace RIG.METIER.TableRef
{
    /// <summary>RigMetier\TableRef\ETAT_TRAITMENT.cs:12-22.</summary>
    public enum eEtatTraitement : int { IntegreSucces = 1, AEnvoyer = 2, Envoye = 3, ValideExtelia = 4, RefuseGreffe = 5, ValideGreffe = 6, ErreurEnvoi = 8, RejeteExtelia = 9, Cloture = 10 }

    public static class EtatTraitementExtensions
    {
        public static string ToValeur(this eEtatTraitement etat) => ((int)etat).ToString();   // ETAT_TRAITMENT.cs:174-176
    }
}

namespace RIG.METIER
{
    using RIG.SQL;

    /// <summary>EDI_BDF_RCS d'un greffe (RigMetier\Banque de France\EdiBdfRcs.cs, RigBaseGreffe\GREFFE\EDI_BDF_RCS.cs).</summary>
    public sealed class EdiBdfRcs : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "EDI_BDF_RCS";
        protected override string Cle => "DBDRC_ID_DBDRC";
        public override string CodeGreffe => greffe;
        public DBInt DBDRC_ID_DBDRC_EDI_BDF_RCS { get; }
        public DBString DBDRC_NUM_GESTION { get; }
        public DBString DBDRC_NUM_SIREN { get; }
        public DBString DBDRC_CODE_PROCESSUS { get; }
        public DBString DBDRC_ETAT { get; }
        public DBInt DBDRC_ID_TRANSMISSION { get; }
        public DBString DBDRC_AVIS { get; }
        public DBDateTime DBDRC_DATE_ENVOI { get; }

        private EdiBdfRcs(string greffe)
        {
            this.greffe = greffe;
            DBDRC_ID_DBDRC_EDI_BDF_RCS = Champ("DBDRC_ID_DBDRC", new DBInt());
            DBDRC_NUM_GESTION = Champ("DBDRC_NUM_GESTION", new DBString(10));
            DBDRC_NUM_SIREN = Champ("DBDRC_NUM_SIREN", new DBString(9));
            DBDRC_CODE_PROCESSUS = Champ("DBDRC_CODE_PROCESSUS", new DBString(40));
            DBDRC_ETAT = Champ("DBDRC_ETAT", new DBString(2));
            DBDRC_ID_TRANSMISSION = Champ("DBDRC_ID_TRANSMISSION", new DBInt());
            DBDRC_AVIS = Champ("DBDRC_AVIS", new DBString());
            DBDRC_DATE_ENVOI = Champ("DBDRC_DATE_ENVOI", new DBDateTime());
        }

        /// <summary>EdiBdfRcs.cs:22-27 : la ligne, ou null.</summary>
        public static EdiBdfRcs GetEdiBdfRcs(int idRig, string codeGreffe)
        {
            var e = new EdiBdfRcs(codeGreffe);
            return e.Lire("SELECT EDI_BDF_RCS.* FROM EDI_BDF_RCS WHERE DBDRC_ID_DBDRC = " + new DBInt(idRig).ToSQL()) ? e : null;
        }
    }

    /// <summary>DOSSIER_RCS d'un greffe (RigMetier\_Dossier\DossierRCS.cs).</summary>
    public sealed partial class DossierRCS : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "DOSSIER_RCS";
        protected override string Cle => "DSSRC_ID_DSRCS";
        public override string CodeGreffe => greffe;
        public DBInt DSSRC_ID_DSRCS { get; }
        public DBString DSSRC_NUM_GESTION { get; }
        public DBString DSSRC_SIREN { get; }

        private DossierRCS(string greffe)
        {
            this.greffe = greffe;
            DSSRC_ID_DSRCS = Champ("DSSRC_ID_DSRCS", new DBInt());
            DSSRC_NUM_GESTION = Champ("DSSRC_NUM_GESTION", new DBString(10));
            DSSRC_SIREN = Champ("DSSRC_SIREN", new DBString(9));
            Completer();
        }

        partial void Completer();

        /// <summary>DossierRCS.cs:397-400 : ClauseSelect("DSSRC_NUM_GESTION", new DBString(numGestion)).</summary>
        public static DossierRCS GetDossierRCSByNumGestion(string numGestion, string codeGreffe = null)
        {
            var d = new DossierRCS(codeGreffe ?? RIG.TOOLS.Common.CodeGreffeRig);
            return d.Lire("SELECT DOSSIER_RCS.* FROM DOSSIER_RCS WHERE DSSRC_NUM_GESTION = " + new DBString(numGestion).ToSQL()) ? d : null;
        }
    }
}

namespace RIG.EDI
{
    using RIG.SQL;
    using RIG.TOOLS;

    public interface IEdiSortantExtractionRig { }
    public interface IEdiSortantConstructionFichierMultiGreffe { }
    public interface IEdiSortantDataRig { }

    /// <summary>EdiTools\FluxSortant.cs:349-355.</summary>
    public enum FluxSortantEtat : int { Annule = 0, ExtractionSucces = 1, IntegrationSucces = 2, ExtractionErreur = 6, IntegrationErreur = 7 }

    /// <summary>EdiTools\FichierSortant.cs:196-204.</summary>
    public enum FichierSortantEtat : int { Annule = 0, ConstructionSucces = 1, EnvoiSucces = 2, EnvoiCftSucces = 3, ConstructionErreur = 6, EnvoiErreur = 7, EnvoiCftErreur = 8 }

    /// <summary>EdiTools\EdiTools.cs:197-.</summary>
    public enum FichierType : int { NONE = 0, XML = 1, PDF = 2, TXT = 3 }

    /// <summary>EdiSortant de la V2 (EdiTools\EdiSortant.cs) : sa configuration (EDI_SORTANT, EDI_SORTANT_GREFFE) est donnee.</summary>
    public abstract partial class EdiSortant
    {
        public static string CftIdf { get; set; } = "";
        public static List<string> Actifs { get; set; } = new List<string>();

        protected string _codeGreffe = Common.CodeGreffeEdi;
        public DBString EDISOR_CODE_EDI { get; }
        public DBString EDISOR_CFT_IDF { get; }
        public List<string> GreffesActifs => Actifs;

        protected EdiSortant(string codeEdi)
        {
            EDISOR_CODE_EDI = new DBString(codeEdi);
            EDISOR_CFT_IDF = new DBString(CftIdf);
        }

        /// <summary>EdiSortant.cs:576-607 (FluxAConcatener(greffeRig, top)) avec greffeRig vide : tous les greffes actifs.</summary>
        public List<FluxSortant> FluxAConcatener() => FluxAConcatener("");

        public List<FluxSortant> FluxAConcatener(string greffeRig)
        {
            var flux = new List<FluxSortant>();
            var etat = new DBInt((int)FluxSortantEtat.ExtractionSucces);
            var sql = "SELECT FLUX_SORTANT.* FROM FLUX_SORTANT"
                    + " WHERE FLUSOR_CODE_EDI = " + EDISOR_CODE_EDI.ToSQL()
                    + " AND FLUSOR_ETAT = " + etat.ToSQL()
                    + " AND FLUSOR_CODE_GREFFE IN (" + string.Join(", ", GreffesActifs.Where(g => greffeRig == "" || g == greffeRig).Select(g => new DBString(g).ToSQL())) + ")"
                    + " ORDER BY FLUSOR_CODE_GREFFE, FLUSOR_DATE_CREATION";
            try
            {
                using (var cnx = new SqlRigConnection(RigGreffe.Connexion(_codeGreffe)))
                using (var dr = cnx.select(sql))
                    while (dr.Read()) flux.Add(FluxSortant.Depuis(dr));
            }
            catch (SqlException ex)
            {
                Common.LogWrite(ex);
                flux.Clear();
            }
            return flux;
        }

        public string ExtraireDataRigToFile(int idRig, string codeGreffe, object data)
            => throw new NotSupportedException("ExtraireDataRigToFile n'est pas joue par le banc.");
    }

    /// <summary>FLUX_SORTANT de la base EDI (EdiTools\FluxSortant.cs, EdiBase\EDIGREFFE\FLUX_SORTANT.cs).</summary>
    public sealed class FluxSortant : LigneV2
    {
        protected override string Table => "FLUX_SORTANT";
        protected override string Cle => "FLUSOR_ID_FLUSOR";
        public override string CodeGreffe => Common.CodeGreffeEdi;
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

        internal static FluxSortant Depuis(SqlRigDataReader dr) { var f = new FluxSortant(); f.Charger(dr); return f; }

        /// <summary>FluxSortant.cs:44-63 : un flux de la meme ligne, pas dans un fichier et pas « IntegrationSucces », est repris.</summary>
        public static FluxSortant CreateFluxSortant(string codeEdi, string greffeRig, int idRig)
        {
            var sql = "SELECT FLUX_SORTANT.* FROM FLUX_SORTANT"
                    + " WHERE FLUSOR_CODE_EDI = " + new DBString(codeEdi).ToSQL()
                    + " AND FLUSOR_RIG_ID = " + new DBInt(idRig).ToSQL()
                    + " AND FLUSOR_CODE_GREFFE = " + new DBString(greffeRig).ToSQL()
                    + " AND FLUSOR_ID_FICSOR is NULL"
                    + " AND FLUSOR_ETAT <> " + new DBInt((int)FluxSortantEtat.IntegrationSucces).ToSQL();
            var flusor = new FluxSortant();
            if (!flusor.Lire(sql)) flusor = new FluxSortant();
            flusor.FLUSOR_ERREUR.isNull = true;
            flusor.FLUSOR_CODE_EDI.Valeur = codeEdi;
            flusor.FLUSOR_CODE_GREFFE.Valeur = greffeRig;
            flusor.FLUSOR_DATE_CREATION.Valeur = DateTime.Now;
            flusor.FLUSOR_RIG_ID.Valeur = idRig;
            return flusor;
        }

        /// <summary>Le flux est ecrit tout de suite si la ligne existe (sinon au Sauve qui suit).</summary>
        public void FLUSOR_FLUXSetFile(MemoryStream ms, SqlRigConnection cnx)
        {
            FLUSOR_FLUX.Valeur = ms.ToArray();
            if (FLUSOR_ID_FLUSOR_FLUX_SORTANT.isNull) return;
            using (var cmd = cnx.Commande("UPDATE FLUX_SORTANT SET FLUSOR_FLUX = @f WHERE FLUSOR_ID_FLUSOR = @id"))
            {
                cmd.Parameters.Add("@f", SqlDbType.VarBinary, -1).Value = FLUSOR_FLUX.Valeur;
                cmd.Parameters.AddWithValue("@id", FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur);
                cmd.ExecuteNonQuery();
            }
        }

        public void FLUSOR_FLUXGetFile(MemoryStream ms, SqlRigConnection cnx)
        {
            var octets = FLUSOR_FLUX.Valeur ?? throw new InvalidOperationException("FLUSOR_FLUX vide");
            ms.Write(octets, 0, octets.Length);
        }

        /// <summary>FluxSortant.cs:133-162 (_SetErreur) : etat, message, journal ; le courriel a l'administrateur n'est pas envoye par le banc.</summary>
        public void SetErreurIntegration(string className, string methodName, string message, params object[] args)
        {
            string messError;
            try { messError = string.Format(message, args); }
            catch (Exception ex) when (ex is FormatException) { messError = message + " (" + ex.Message + ")"; }
            FLUSOR_ETAT.Valeur = (int)FluxSortantEtat.IntegrationErreur;
            FLUSOR_ERREUR.Valeur = messError;
            Common.LogWrite(eLogLevel.eLog3Erreur, className, methodName, messError);
        }
    }

    /// <summary>FICHIER_SORTANT de la base EDI (EdiTools\FichierSortant.cs, EdiBase\EDIGREFFE\FICHIER_SORTANT.cs).</summary>
    public sealed partial class FichierSortant : LigneV2
    {
        protected override string Table => "FICHIER_SORTANT";
        protected override string Cle => "FICSOR_ID_FICSOR";
        public override string CodeGreffe => Common.CodeGreffeEdi;
        public DBInt FICSOR_ID_FICSOR_FICHIER_SORTANT { get; }
        public DBString FICSOR_CODE_EDI { get; }
        public DBInt FICSOR_ETAT { get; }
        public DBString FICSOR_NOM_FICHIER { get; }
        public DBString FICSOR_FICHIER_TYPE { get; }
        public DBDateTime FICSOR_DATE_CREATION { get; }
        public DBString FICSOR_ERREUR { get; }
        public DBString FICSOR_IDF_CFT { get; }

        private FichierSortant()
        {
            FICSOR_ID_FICSOR_FICHIER_SORTANT = Champ("FICSOR_ID_FICSOR", new DBInt());
            FICSOR_CODE_EDI = Champ("FICSOR_CODE_EDI", new DBString(20));
            FICSOR_ETAT = Champ("FICSOR_ETAT", new DBInt());
            FICSOR_NOM_FICHIER = Champ("FICSOR_NOM_FICHIER", new DBString(128));
            FICSOR_FICHIER_TYPE = Champ("FICSOR_FICHIER_TYPE", new DBString(3));
            FICSOR_DATE_CREATION = Champ("FICSOR_DATE_CREATION", new DBDateTime());
            FICSOR_ERREUR = Champ("FICSOR_ERREUR", new DBString());
            FICSOR_IDF_CFT = Champ("FICSOR_IDF_CFT", new DBString(128));
        }

        /// <summary>FichierSortant.cs:51-57.</summary>
        public static FichierSortant CreateFichierSortant(string codeEdi)
        {
            var ficsor = new FichierSortant();
            ficsor.FICSOR_ETAT.Valeur = (int)FichierSortantEtat.ConstructionErreur;
            ficsor.FICSOR_CODE_EDI.Valeur = codeEdi;
            ficsor.FICSOR_DATE_CREATION.Valeur = DateTime.Now;
            return ficsor;
        }

        /// <summary>Les octets du fichier dans FICSOR_FICHIER ; vrai si ecrit.</summary>
        public bool FICSOR_FICHIERSetFile(string fullName, SqlRigConnection cnx)
        {
            using (var cmd = cnx.Commande("UPDATE FICHIER_SORTANT SET FICSOR_FICHIER = @f WHERE FICSOR_ID_FICSOR = @id"))
            {
                cmd.Parameters.Add("@f", SqlDbType.VarBinary, -1).Value = File.ReadAllBytes(fullName);
                cmd.Parameters.AddWithValue("@id", FICSOR_ID_FICSOR_FICHIER_SORTANT.Valeur);
                return cmd.ExecuteNonQuery() == 1;
            }
        }
    }
}

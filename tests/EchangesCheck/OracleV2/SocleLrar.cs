// LE SOCLE MINIMAL DE RIG v2 sous lequel tourne, SANS UNE LIGNE CHANGEE, l'integration des statuts La Poste des LRAR Premium
// (Edi\DLL\EdiMetier\EdiPlieuse\CmdPlieuseRetourLaPosteEdiEntrant.cs) et les classes metier qu'elle appelle, compilees elles
// aussi depuis les sources V2 par OracleLrar.proj : SuiviEnveloppe.cs, RemboursementEnveloppe.cs, LrarInfo.cs, LrarDemat.cs,
// eTypeReceptionLrar.cs (lot 5 du plan-e9308773, 19/12/2026).
//
// Pourquoi un socle et pas les DLL de RIG v2 : RigTools trouve les bases d'un greffe dans le REGISTRE Windows
// (RigTools\TOOLS\RigGreffe.cs:670-759) ; les y faire pointer vers des bases jetables demanderait d'ecrire le registre du poste.
// Ce fichier remplace donc la seule PLOMBERIE : les connexions par code de « greffe » (un greffe, la base EDI, COMMON et PLIEUSE,
// RigGreffe.cs:41-46), la lecture et l'ecriture d'une ligne (SqlBase), les classes generees des tables (champs, types, tailles de
// RigBaseGreffe\GREFFE\*.cs, RigTools\SQL\COMMON\*.cs, RigPlieuse\SQL\IMP_ENVELOPPE.cs). Ce que l'echange DECIDE -- quel statut,
// quelle date de reception, quel mode, quelle ligne LRAR_DEMAT, quel etat du flux -- est le code V2. Les morceaux du socle qui
// portent une regle sont recopies de la V2 et cites (fichier:ligne). Les noms et la casse suivent la V2.
//
// Socle A PART de SocleV2.cs (avis Banque de France) : ses classes sont scellees et n'ont pas ce que ce code appelle
// (RigGreffe.IsExploit, getNewSqlRigConnection, select(sql, delai, nolock), lignes a cle texte) ; et la V2 a sa classe Common
// dans l'espace RIG (RigTools\Common.cs:15-16), que SocleV2.cs met dans RIG.TOOLS : les deux temoins ne partagent rien.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Reflection;

namespace AmiSystem { internal static class EspaceAmiSystem { } }

namespace EdiPlieuse.PLIEUSE { internal static class EspacePlieuse { } }

namespace RIG
{
    /// <summary>RigTools\Common.cs : les codes des « greffes » techniques et le journal.</summary>
    public static class Common
    {
        public static void Init(string code) => throw new NotSupportedException("Aucune réorientation sur l'environnement V2.");
        /// <summary>Le « greffe » de la base EDI (RigGreffe.cs, CodeGreffeBaseEdi). Sans « DEV » : le temoin n'est pas le serveur EDI de dev.</summary>
        public static string CodeGreffeEdi { get; set; } = "EDI";
        /// <summary>Common.cs:116-120 : COMMON par defaut (RigGreffe.CodeGreffeCommon).</summary>
        public static string CodeGreffeBaseCommmunRig { get; set; } = RIG.TOOLS.RigGreffe.CodeGreffeCommon;
        public static string CodeGreffeRig { get; set; } = "";

        public static void LogWrite(RIG.TOOLS.eLogLevel niveau, string classe, string methode, string message, params object[] args)
        {
            string texte;
            try { texte = args.Length == 0 ? message : string.Format(message, args); }
            catch (FormatException) { texte = message; }
            Console.WriteLine("LOG " + niveau + " " + classe + "." + methode + " : " + texte);
        }

        public static void LogWrite(Exception ex) => Console.WriteLine("LOG eLog3Erreur exception : " + ex.Message);
    }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog0Debug, eLog1Info, eLog2Info, eLog2Warning, eLog3Erreur }

    /// <summary>RigGreffe : ici, la chaine de connexion de chaque « greffe » est donnee ; inconnu = null (RigGreffe.GetGreffe).</summary>
    public sealed class RigGreffe
    {
        /// <summary>RigGreffe.cs:41.</summary>
        public const string CodeGreffeCommon = "COMMON";
        /// <summary>RigGreffe.cs:46 : la base des enveloppes (IMP_ENVELOPPE), celle de COMMUN_RIG (CmdPlieuseRetourLaPosteEdiSortant.cs:60-62 les joint).</summary>
        public const string CodeGreffePlieuse = "PLIEUSE";

        private static readonly Dictionary<string, string> Connexions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Le nom reel de la base COMMUN_RIG du banc : les requetes V2 qui la nomment ([COMMUN_RIG].[dbo]...) y sont dirigees.</summary>
        public static string NomBaseCommuneRig { get; set; }

        private RigGreffe(string code) { CodeGreffe = code; }

        public static void Inscrire(string code, string connexion) => Connexions[code.Trim()] = connexion;

        public static string Connexion(string code)
        {
            if (code == null || !Connexions.TryGetValue(code.Trim(), out var c)) throw new InvalidOperationException("Greffe inconnu du socle : " + code);
            return c;
        }

        public static RigGreffe GetGreffe(string codeGreffe)
            => codeGreffe != null && Connexions.ContainsKey(codeGreffe.Trim()) ? new RigGreffe(codeGreffe) : null;

        public string CodeGreffe { get; }

        // Simuler le circuit RIG du greffe, sur les seules connexions inscrites par le banc.
        public bool IsExploit => true;
        public bool IsRig => true;

        public RIG.SQL.SqlRigConnection getNewSqlRigConnection() => new RIG.SQL.SqlRigConnection(CodeGreffe);
    }
}

// La hotline RCS (LrarInfo.SignalerPliPerduHotlineRcs, V2 ae2c2f5fe) : le temoin ecrit le titre du message, il n'envoie rien.
namespace RIG.TOOLS
{
    public enum eMailSupport { HotlineRcs }
    public enum eTypeMessage { Alert }
    public sealed class MessageSupport
    {
        public MessageSupport(eMailSupport destinataire, string titre, string contenu) { Titre = titre; }
        public string Titre { get; }
        public eTypeMessage TypeMessage { get; set; }
        public bool AvecStackTrace { get; set; }
        public bool AjouterAuLog { get; set; }
    }
    public static class Support { public static void SendMail(string codeGreffe, MessageSupport message) => Console.WriteLine("ALERTE " + message.Titre); }
}

namespace RIG.SQL
{
    public interface ISqlBase { }

    /// <summary>Ce que SqlBase fait d'un champ : sa valeur de parametre, sa lecture, son changement depuis la lecture.</summary>
    public interface IChampV2
    {
        bool isNull { get; set; }
        object Parametre { get; }
        SqlDbType Type { get; }
        bool isChanged { get; }
        void Charger(object valeur);
        void Enregistre();
    }

    /// <summary>DBModel de la V2 (RigTools\SQL\DBObject.cs:702-) : une valeur, son « null », sa valeur initiale.</summary>
    public abstract class DBModel<T> : IChampV2
    {
        protected T __valeur;
        protected bool _isNull = true;
        protected T _valeurInitiale;
        protected bool _isNullInitiale = true;
        protected virtual T _valeurNull() => default(T);
        protected DBModel() { __valeur = _valeurNull(); _valeurInitiale = _valeurNull(); }

        public virtual bool isNull
        {
            get { return _isNull; }
            set { if (_isNull == value) return; __valeur = value ? _valeurNull() : __valeur; _isNull = value; }
        }

        public virtual T Valeur
        {
            get { return _isNull ? _valeurNull() : __valeur; }
            set { if (value == null) { _isNull = true; __valeur = _valeurNull(); } else { __valeur = value; _isNull = false; } }
        }

        /// <summary>isChanged (SqlBase.cs:473 n'ecrit que les champs changes depuis la lecture).</summary>
        public bool isChanged => _isNull != _isNullInitiale || (!_isNull && !EqualityComparer<T>.Default.Equals(__valeur, _valeurInitiale));

        public void Copie(DBModel<T> autre) { if (autre == null || autre.isNull) isNull = true; else Valeur = autre.Valeur; }

        public virtual string ToSQL() => _isNull ? "null" : Convert.ToString(__valeur, System.Globalization.CultureInfo.InvariantCulture);
        public override string ToString() => _isNull ? "" : __valeur.ToString();
        public virtual object Parametre => _isNull ? (object)DBNull.Value : __valeur;
        public abstract SqlDbType Type { get; }
        public void Charger(object valeur) { ChargerValeur(valeur); _isNullInitiale = _isNull; _valeurInitiale = __valeur; }
        protected abstract void ChargerValeur(object valeur);
        public void Enregistre() { _isNullInitiale = _isNull; _valeurInitiale = __valeur; }
    }

    public sealed class DBString : DBModel<string>
    {
        private readonly bool _nullable = true;
        public DBString() { }
        public DBString(string valeur) { Valeur = valeur; }
        public DBString(int maxLength) { }
        public DBString(int maxLength, bool nullable) { _nullable = nullable; }
        protected override string _valeurNull() => "";   // DBObject.cs:113

        /// <summary>Une chaine vide est null (DBObject.cs:158-174).</summary>
        public override string Valeur
        {
            get { return _isNull ? _valeurNull() : __valeur; }
            set { if (string.IsNullOrEmpty(value)) { _isNull = true; __valeur = _valeurNull(); } else { __valeur = value; _isNull = false; } }
        }

        /// <summary>DBObject.cs:120 : null d'une colonne non nulle = ''.</summary>
        public override string ToSQL() => _isNull ? (_nullable ? "null" : "''") : "'" + __valeur.Replace("'", "''") + "'";
        public override object Parametre => _isNull ? (_nullable ? (object)DBNull.Value : "") : __valeur;
        public override SqlDbType Type => SqlDbType.VarChar;
        protected override void ChargerValeur(object valeur) => Valeur = valeur == null || valeur == DBNull.Value ? null : valeur.ToString();
    }

    public sealed class DBInt : DBModel<int>
    {
        public DBInt() { }
        public DBInt(int valeur) { Valeur = valeur; }
        protected override int _valeurNull() => -1;   // DBObject.cs:232
        public override SqlDbType Type => SqlDbType.Int;
        protected override void ChargerValeur(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToInt32(valeur); }
    }

    public sealed class DBBool : DBModel<bool>
    {
        public DBBool() { }
        public DBBool(bool nullable) { }
        public override string ToSQL() => _isNull ? "null" : (__valeur ? "1" : "0");
        public override SqlDbType Type => SqlDbType.Bit;
        protected override void ChargerValeur(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToBoolean(valeur); }
    }

    public sealed class DBDecimal : DBModel<decimal>
    {
        public override SqlDbType Type => SqlDbType.Money;
        protected override void ChargerValeur(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToDecimal(valeur); }
    }

    public class DBDateTime : DBModel<DateTime>
    {
        public DBDateTime() { }
        public DBDateTime(DateTime d) { Valeur = d; }
        /// <summary>DBDateTime.ValeurNull : la valeur d'une date nulle ; l'affecter rend le champ nul.</summary>
        public static readonly DateTime ValeurNull = DateTime.MinValue;
        protected override DateTime _valeurNull() => ValeurNull;
        public override DateTime Valeur
        {
            get { return _isNull ? _valeurNull() : __valeur; }
            set { if (value == ValeurNull) { _isNull = true; __valeur = ValeurNull; } else { __valeur = Arrondir(value); _isNull = false; } }
        }
        protected virtual DateTime Arrondir(DateTime d) => d;
        public override SqlDbType Type => SqlDbType.DateTime;
        protected override void ChargerValeur(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = (DateTime)valeur; }
    }

    /// <summary>DBDate (DBObject.cs:488-527) : la date seule, l'heure remise a 0 (_SetHeure0) a l'affectation comme a la lecture.</summary>
    public sealed class DBDate : DBDateTime
    {
        protected override DateTime Arrondir(DateTime d) => new DateTime(d.Year, d.Month, d.Day);
    }

    /// <summary>SqlRigConnection : une connexion ouverte sur la base d'un « greffe ».</summary>
    public class SqlRigConnection : IDisposable
    {
        private readonly SqlConnection cn;
        public string CodeGreffe { get; }

        public SqlRigConnection(string codeGreffe)
        {
            CodeGreffe = codeGreffe;
            cn = new SqlConnection(RIG.TOOLS.RigGreffe.Connexion(codeGreffe));
            cn.Open();
        }

        /// <summary>Les requetes V2 qui nomment la base commune ([COMMUN_RIG].[dbo]...) visent celle du banc.</summary>
        internal SqlCommand Commande(string sql)
        {
            var nom = RIG.TOOLS.RigGreffe.NomBaseCommuneRig;
            if (!string.IsNullOrEmpty(nom)) sql = sql.Replace("[COMMUN_RIG].", "[" + nom + "].");
            return new SqlCommand(sql, cn) { CommandTimeout = 120 };
        }

        public SqlRigDataReader select(string sql) => new SqlRigDataReader(Commande(sql).ExecuteReader(), CodeGreffe);
        public SqlRigDataReader select(string sql, int delaiSecondes, bool nolock) => select(sql);

        /// <summary>SqlRigConnection.cs:964-970 : la premiere ligne, ou "" ; une valeur nulle rend null (SqlRigDataReader.cs:208-212).</summary>
        public string selectOneString(string requete, string nomChamps)
        {
            string str = "";
            using (var dr = select(requete, -1, true)) { if (dr.Read()) str = dr.GetStringValeur(nomChamps); }
            return str;
        }

        public void Dispose() => cn.Dispose();
    }

    public sealed class SqlRigConnectionReadOnly : SqlRigConnection { public SqlRigConnectionReadOnly(string codeGreffe) : base(codeGreffe) { } }

    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string codeGreffe) : base(codeGreffe) { } }

    public sealed class SqlRigDataReader : IDisposable
    {
        private readonly SqlDataReader dr;
        public string CodeGreffe { get; }
        internal SqlRigDataReader(SqlDataReader dr, string codeGreffe) { this.dr = dr; CodeGreffe = codeGreffe; }
        public bool Read() => dr.Read();
        public int GetIntValeur(string colonne) => Convert.ToInt32(dr[colonne]);
        public string GetStringValeur(string colonne) { var o = dr[colonne]; return o == DBNull.Value ? null : o.ToString(); }
        public DBString GetString(string colonne) => new DBString(GetStringValeur(colonne));
        public bool IsFieldExists(string colonne) { for (var i = 0; i < dr.FieldCount; i++) if (string.Equals(dr.GetName(i), colonne, StringComparison.OrdinalIgnoreCase)) return true; return false; }
        internal object this[string colonne] => dr[colonne];
        public void Dispose() => dr.Dispose();
    }

    /// <summary>
    /// SqlBase de la V2 (RigTools\SQL\SqlBase.cs) reduit a ce que l'echange appelle : lire une ligne (constructeur « requete »), une
    /// liste (GetListe), et Sauve -- INSERT des seuls champs non nuls (requeteInsertWithId, :247-275), UPDATE des seuls champs
    /// changes depuis la lecture (requeteUpdate, :469-492).
    /// </summary>
    public abstract class SqlBase : ISqlBase
    {
        public const int DefaultTimeoutSeconde = 30;
        public const bool DefaultWithNolock = true;
        private readonly List<KeyValuePair<string, IChampV2>> champs = new List<KeyValuePair<string, IChampV2>>();
        private bool lue;

        public string CodeGreffe { get; set; }
        protected abstract string NomTable { get; }
        protected abstract string NomCle { get; }
        protected virtual bool AutoIdentite => true;
        protected abstract void DefinirChamps();
        protected TDB Champ<TDB>(string colonne, TDB champ) where TDB : IChampV2 { champs.Add(new KeyValuePair<string, IChampV2>(colonne, champ)); return champ; }

        protected SqlBase(string codeGreffe) { CodeGreffe = codeGreffe; DefinirChamps(); }

        protected SqlBase(string requete, string codeGreffe) : this(codeGreffe)
        {
            using (var cn = new SqlRigConnection(codeGreffe))
            using (var dr = cn.select(requete))
                if (dr.Read()) Charger(dr);
        }

        protected SqlBase(SqlRigDataReader dr, ISqlBase parent) { CodeGreffe = dr.CodeGreffe; DefinirChamps(); Charger(dr); }

        private void Charger(SqlRigDataReader dr)
        {
            foreach (var c in champs) if (dr.IsFieldExists(c.Key)) c.Value.Charger(dr[c.Key]);
            lue = true;
        }

        public static List<T> GetListe<T>(string requete, string codeGreffe, ISqlBase parent, bool avecCache) where T : SqlBase
        {
            using (var cn = new SqlRigConnection(codeGreffe)) return GetListe<T>(requete, cn, parent, avecCache);
        }

        public static List<T> GetListe<T>(string requete, SqlRigConnection cnx, ISqlBase parent, bool avecCache) where T : SqlBase
        {
            var ctor = typeof(T).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new[] { typeof(SqlRigDataReader), typeof(ISqlBase) }, null) ?? throw new InvalidOperationException(typeof(T).Name + " : pas de constructeur (dr, parent)");
            var liste = new List<T>();
            using (var dr = cnx.select(requete))
                while (dr.Read()) liste.Add((T)ctor.Invoke(new object[] { dr, parent }));
            return liste;
        }

        public void Sauve() { using (var cn = new SqlRigConnection(CodeGreffe)) Sauve(cn); }

        public void Sauve(SqlRigConnection cnx)
        {
            var cle = champs.First(c => c.Key == NomCle).Value;
            List<KeyValuePair<string, IChampV2>> ecrits;
            string sql;
            if (!lue)
            {
                ecrits = champs.Where(c => !c.Value.isNull && !(AutoIdentite && c.Key == NomCle)).ToList();
                sql = "INSERT INTO [" + NomTable + "] (" + string.Join(", ", ecrits.Select(c => "[" + c.Key + "]")) + ") VALUES ("
                    + string.Join(", ", ecrits.Select(c => "@" + c.Key)) + ");" + (AutoIdentite ? " SELECT CONVERT(int, SCOPE_IDENTITY());" : "");
            }
            else
            {
                ecrits = champs.Where(c => c.Key != NomCle && c.Value.isChanged).ToList();
                if (ecrits.Count == 0) return;
                sql = "UPDATE " + NomTable + " SET " + string.Join(", ", ecrits.Select(c => c.Key + " = @" + c.Key)) + " WHERE " + NomCle + " = @" + NomCle + ";";
                ecrits.Add(champs.First(c => c.Key == NomCle));
            }
            using (var cmd = cnx.Commande(sql))
            {
                foreach (var c in ecrits.GroupBy(e => e.Key).Select(g => g.First()))
                    cmd.Parameters.Add(new SqlParameter("@" + c.Key, c.Value.Type) { Value = c.Value.Parametre, Size = c.Value.Type == SqlDbType.VarChar ? -1 : 0 });
                if (!lue && AutoIdentite) ((DBInt)cle).Valeur = Convert.ToInt32(cmd.ExecuteScalar());
                else cmd.ExecuteNonQuery();
            }
            foreach (var c in champs) c.Value.Enregistre();
            lue = true;
        }
    }

    /// <summary>
    /// RigParametre (RigTools\SQL\RigParametre.cs), lu dans RIG_PARAMETRE de la base commune. GetRigParametreByNomV2 (:182-197) :
    /// les parametres du nom pour ce greffe ou sans greffe (GetListRigParametre, :202-207), celui du greffe d'abord
    /// (OrderByDescending sur PARAM_CODE_GREFFE, la valeur nulle valant "") ; aucun : exception.
    /// </summary>
    public sealed class RigParametre : SqlBase
    {
        protected override string NomTable => "RIG_PARAMETRE";
        protected override string NomCle => "PARAM_ID";
        public DBInt PARAM_ID { get; private set; }
        public DBString PARAM_NOM { get; private set; }
        public DBString PARAM_CODE_GREFFE { get; private set; }
        public DBString PARAM_VALEUR_STRING { get; private set; }
        public DBInt PARAM_VALEUR_INT { get; private set; }
        public DBBool PARAM_VALEUR_BOOL { get; private set; }

        public RigParametre(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }

        protected override void DefinirChamps()
        {
            PARAM_ID = Champ("PARAM_ID", new DBInt());
            PARAM_NOM = Champ("PARAM_NOM", new DBString(80, false));
            PARAM_CODE_GREFFE = Champ("PARAM_CODE_GREFFE", new DBString(40));
            PARAM_VALEUR_STRING = Champ("PARAM_VALEUR_STRING", new DBString(1000));
            PARAM_VALEUR_INT = Champ("PARAM_VALEUR_INT", new DBInt());
            PARAM_VALEUR_BOOL = Champ("PARAM_VALEUR_BOOL", new DBBool(true));
        }

        /// <summary>RigParametre.cs:202-207 (le cache est la table entiere, dans l'ordre de sa cle).</summary>
        public static List<RigParametre> GetListRigParametre(string nom, string codeGreffe)
            => GetListe<RigParametre>("SELECT * FROM RIG_PARAMETRE ORDER BY PARAM_ID", RIG.Common.CodeGreffeBaseCommmunRig, null, true)
               .Where(x => x.PARAM_NOM.Valeur == nom && (codeGreffe == null || x.PARAM_CODE_GREFFE.Valeur == codeGreffe || x.PARAM_CODE_GREFFE.isNull)).ToList();

        public static RigParametre GetRigParametreByNomV2(string nom, string codeGreffe)
        {
            var ret = GetListRigParametre(nom, codeGreffe).OrderByDescending(p => p.PARAM_CODE_GREFFE.Valeur).FirstOrDefault();
            if (ret != null) return ret;
            throw new Exception("Le parametre (" + nom + ") n'existe pas");
        }
    }
}

namespace RIG.SQL.COMMON
{
    /// <summary>SUIVI_ENVELOPPE de COMMUN_RIG (RigTools\SQL\COMMON\SUIVI_ENVELOPPE.cs:13-123).</summary>
    public class BASE_COMMON_SUIVI_ENVELOPPE : SqlBase
    {
        public static string Table = "SUIVI_ENVELOPPE";
        public static string ChampsID = "SVE_ID_SUIVI_ENVELOPPE";
        protected override string NomTable => Table;
        protected override string NomCle => ChampsID;
        public DBInt SVE_ID_SUIVI_ENVELOPPE_SUIVI_ENVELOPPE { get; private set; }
        public DBInt SVE_IENV_ID_IMP_ENVELOPPE { get; private set; }
        public DBDate SVE_DATE_DEPOT { get; private set; }
        public DBString SVE_CODE_STATUT { get; private set; }
        public DBDateTime SVE_DATE_HEURE_CHANGEMENT_STATUT { get; private set; }
        public DBString SVE_SITE_CHANGEMENT_STATUT { get; private set; }
        public DBDateTime SVE_DATE_HEURE_ENREGISTREMENT_AMITEL { get; private set; }
        public DBBool SVE_IS_NEW { get; private set; }

        public BASE_COMMON_SUIVI_ENVELOPPE(string codeGreffe) : base(codeGreffe) { }
        public BASE_COMMON_SUIVI_ENVELOPPE(string requete, string codeGreffe) : base(requete, codeGreffe) { }
        public BASE_COMMON_SUIVI_ENVELOPPE(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }

        protected override void DefinirChamps()
        {
            SVE_ID_SUIVI_ENVELOPPE_SUIVI_ENVELOPPE = Champ("SVE_ID_SUIVI_ENVELOPPE", new DBInt());
            SVE_IENV_ID_IMP_ENVELOPPE = Champ("SVE_IENV_ID_IMP_ENVELOPPE", new DBInt());
            SVE_DATE_DEPOT = Champ("SVE_DATE_DEPOT", new DBDate());
            SVE_CODE_STATUT = Champ("SVE_CODE_STATUT", new DBString(40, false));
            SVE_DATE_HEURE_CHANGEMENT_STATUT = Champ("SVE_DATE_HEURE_CHANGEMENT_STATUT", new DBDateTime());
            SVE_SITE_CHANGEMENT_STATUT = Champ("SVE_SITE_CHANGEMENT_STATUT", new DBString(30, false));
            SVE_DATE_HEURE_ENREGISTREMENT_AMITEL = Champ("SVE_DATE_HEURE_ENREGISTREMENT_AMITEL", new DBDateTime());
            SVE_IS_NEW = Champ("SVE_IS_NEW", new DBBool(true));
        }
    }

    /// <summary>SUIVI_ENVELOPPE_CODE_STATUT de COMMUN_RIG (RigTools\SQL\COMMON\SUIVI_ENVELOPPE_CODE_STATUT.cs:13-86).</summary>
    public class BASE_COMMON_SUIVI_ENVELOPPE_CODE_STATUT : SqlBase
    {
        public static string Table = "SUIVI_ENVELOPPE_CODE_STATUT";
        public static string ChampsID = "SVECS_CODE_STATUT";
        protected override string NomTable => Table;
        protected override string NomCle => ChampsID;
        protected override bool AutoIdentite => false;
        public DBString SVECS_CODE_STATUT { get; private set; }
        public DBString SVECS_DESCRIPTION_STATUT { get; private set; }
        public DBString SVECS_FAMILLE_STATUT { get; private set; }
        public DBString SVECS_TYPE_DATE_RIG { get; private set; }

        public BASE_COMMON_SUIVI_ENVELOPPE_CODE_STATUT(string requete, string codeGreffe) : base(requete, codeGreffe) { }
        public BASE_COMMON_SUIVI_ENVELOPPE_CODE_STATUT(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }

        protected override void DefinirChamps()
        {
            SVECS_CODE_STATUT = Champ("SVECS_CODE_STATUT", new DBString(40, false));
            SVECS_DESCRIPTION_STATUT = Champ("SVECS_DESCRIPTION_STATUT", new DBString(200, false));
            SVECS_FAMILLE_STATUT = Champ("SVECS_FAMILLE_STATUT", new DBString(50));
            SVECS_TYPE_DATE_RIG = Champ("SVECS_TYPE_DATE_RIG", new DBString(20));
        }
    }

    /// <summary>REMBOURSEMENT_ENVELOPPE de COMMUN_RIG (RigTools\SQL\COMMON\REMBOURSEMENT_ENVELOPPE.cs:13-82).</summary>
    public class BASE_COMMON_REMBOURSEMENT_ENVELOPPE : SqlBase
    {
        public static string Table = "REMBOURSEMENT_ENVELOPPE";
        public static string ChampsID = "RMB_ID_RMB";
        protected override string NomTable => Table;
        protected override string NomCle => ChampsID;
        public DBInt RMB_ID_RMB_REMBOURSEMENT_ENVELOPPE { get; private set; }
        public DBString RMB_CODEGREFFE { get; private set; }
        public DBDateTime RMB_DATE_REMBOURSEMENT_LA_POSTE { get; private set; }
        public DBInt RMB_ID_IMP_ENVELOPPE { get; private set; }

        public BASE_COMMON_REMBOURSEMENT_ENVELOPPE(string codeGreffe) : base(codeGreffe) { }
        public BASE_COMMON_REMBOURSEMENT_ENVELOPPE(string requete, string codeGreffe) : base(requete, codeGreffe) { }
        public BASE_COMMON_REMBOURSEMENT_ENVELOPPE(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }

        protected override void DefinirChamps()
        {
            RMB_ID_RMB_REMBOURSEMENT_ENVELOPPE = Champ("RMB_ID_RMB", new DBInt());
            RMB_CODEGREFFE = Champ("RMB_CODEGREFFE", new DBString(5, false));
            RMB_DATE_REMBOURSEMENT_LA_POSTE = Champ("RMB_DATE_REMBOURSEMENT_LA_POSTE", new DBDateTime());
            RMB_ID_IMP_ENVELOPPE = Champ("RMB_ID_IMP_ENVELOPPE", new DBInt());
        }
    }
}

namespace RIG.SQL.OBJETS
{
    /// <summary>SuiviEnveloppeCodeStatut : la table des codes ; appelee par SuiviEnveloppe.CodeStatut et LrarDemat.StatutLibelle, que l'integration ne lit pas.</summary>
    public class SuiviEnveloppeCodeStatut : RIG.SQL.COMMON.BASE_COMMON_SUIVI_ENVELOPPE_CODE_STATUT
    {
        public SuiviEnveloppeCodeStatut(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }
        public static List<SuiviEnveloppeCodeStatut> GetAllStatuts()
            => GetListe<SuiviEnveloppeCodeStatut>("SELECT * FROM SUIVI_ENVELOPPE_CODE_STATUT", RIG.Common.CodeGreffeBaseCommmunRig, null, true);
    }
}

namespace RIG.SQL.GREFFE
{
    /// <summary>LRAR_INFOS d'un greffe (RigBaseGreffe\GREFFE\LRAR_INFOS.cs:15-170) : cle texte LRARI_NUM_LRAR, sans identite.</summary>
    public class BASE_GREFFE_LRAR_INFOS : SqlBase
    {
        public static string Table = "LRAR_INFOS";
        public static string ChampsID = "LRARI_NUM_LRAR";
        protected override string NomTable => Table;
        protected override string NomCle => ChampsID;
        protected override bool AutoIdentite => false;
        public DBString LRARI_NUM_LRAR { get; private set; }
        public DBDateTime LRARI_DATE_RECEPTION { get; private set; }
        public DBString LRARI_TYPE { get; private set; }
        public DBDateTime LRARI_DATE_RECEPTION_NPAI_X { get; private set; }
        public DBDateTime LRARI_DATE_NON_RECLAMEE_X { get; private set; }
        public DBDateTime LRARI_DATE_PAS_ENVOYE_X { get; private set; }
        public DBDateTime LRARI_DATE_REFUSE_X { get; private set; }
        public DBString LRARI_TYPE_DATE { get; private set; }
        public DBBool LRARI_SLN_CITATION { get; private set; }
        public DBInt LRARI_ID_ENVELOPPE { get; private set; }
        public DBString LRARI_SMARTDATA { get; private set; }
        public DBString LRARI_ID_PLI_CIP { get; private set; }
        public DBString LRARI_MODE_TRAITEMENT { get; private set; }
        public DBDateTime LRARI_DATE_VALIDATION_RIG { get; private set; }
        public DBString LRARI_UTIL_MODIF { get; private set; }
        public DBString LRARI_NUM_LRAR_RENVOYE { get; private set; }

        protected BASE_GREFFE_LRAR_INFOS(string codeGreffe) : base(codeGreffe) { }
        protected BASE_GREFFE_LRAR_INFOS(string requete, string codeGreffe) : base(requete, codeGreffe) { }
        protected BASE_GREFFE_LRAR_INFOS(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }

        protected override void DefinirChamps()
        {
            LRARI_NUM_LRAR = Champ("LRARI_NUM_LRAR", new DBString(13, false));
            LRARI_DATE_RECEPTION = Champ("LRARI_DATE_RECEPTION", new DBDateTime());
            LRARI_TYPE = Champ("LRARI_TYPE", new DBString(15, false));
            LRARI_DATE_RECEPTION_NPAI_X = Champ("LRARI_DATE_RECEPTION_NPAI_X", new DBDateTime());
            LRARI_DATE_NON_RECLAMEE_X = Champ("LRARI_DATE_NON_RECLAMEE_X", new DBDateTime());
            LRARI_DATE_PAS_ENVOYE_X = Champ("LRARI_DATE_PAS_ENVOYE_X", new DBDateTime());
            LRARI_DATE_REFUSE_X = Champ("LRARI_DATE_REFUSE_X", new DBDateTime());
            LRARI_TYPE_DATE = Champ("LRARI_TYPE_DATE", new DBString(20));
            LRARI_SLN_CITATION = Champ("LRARI_SLN_CITATION", new DBBool(false));
            LRARI_ID_ENVELOPPE = Champ("LRARI_ID_ENVELOPPE", new DBInt());
            LRARI_SMARTDATA = Champ("LRARI_SMARTDATA", new DBString(80));
            LRARI_ID_PLI_CIP = Champ("LRARI_ID_PLI_CIP", new DBString(14));
            LRARI_MODE_TRAITEMENT = Champ("LRARI_MODE_TRAITEMENT", new DBString(40));
            LRARI_DATE_VALIDATION_RIG = Champ("LRARI_DATE_VALIDATION_RIG", new DBDateTime());
            LRARI_UTIL_MODIF = Champ("LRARI_UTIL_MODIF", new DBString());
            LRARI_NUM_LRAR_RENVOYE = Champ("LRARI_NUM_LRAR_RENVOYE", new DBString(13));
        }
    }

    /// <summary>LRAR_DEMAT d'un greffe (RigBaseGreffe\GREFFE\LRAR_DEMAT.cs:136-155).</summary>
    public class BASE_GREFFE_LRAR_DEMAT : SqlBase
    {
        public static string Table = "LRAR_DEMAT";
        public static string ChampsID = "LRDMT_ID_LRDMT";
        protected override string NomTable => Table;
        protected override string NomCle => ChampsID;
        public DBInt LRDMT_ID_LRDMT_LRAR_DEMAT { get; private set; }
        public DBDateTime LRDMT_DATE_DEPOT { get; private set; }
        public DBString LRDMT_CODE_STATUT { get; private set; }
        public DBDateTime LRDMT_DATE_HEURE_CHANGEMENT_STATUT { get; private set; }
        public DBString LRDMT_SITE_CHANGEMENT_STATUT { get; private set; }
        public DBDateTime LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL { get; private set; }
        public DBDateTime LRDMT_DATE_HEURE_CREA_RIG { get; private set; }
        public DBInt LRDMT_ETAT_TRAITEMENT { get; private set; }
        public DBDateTime LRDMT_DATE_TRAITEMENT { get; private set; }
        public DBString LRDMT_LIBELLE_ERREUR { get; private set; }
        public DBString LRDMT_NUM_LRAR { get; private set; }

        protected BASE_GREFFE_LRAR_DEMAT(string codeGreffe) : base(codeGreffe) { }
        protected BASE_GREFFE_LRAR_DEMAT(string requete, string codeGreffe) : base(requete, codeGreffe) { }
        protected BASE_GREFFE_LRAR_DEMAT(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }

        protected override void DefinirChamps()
        {
            LRDMT_ID_LRDMT_LRAR_DEMAT = Champ("LRDMT_ID_LRDMT", new DBInt());
            LRDMT_DATE_DEPOT = Champ("LRDMT_DATE_DEPOT", new DBDateTime());
            LRDMT_CODE_STATUT = Champ("LRDMT_CODE_STATUT", new DBString(40, false));
            LRDMT_DATE_HEURE_CHANGEMENT_STATUT = Champ("LRDMT_DATE_HEURE_CHANGEMENT_STATUT", new DBDateTime());
            LRDMT_SITE_CHANGEMENT_STATUT = Champ("LRDMT_SITE_CHANGEMENT_STATUT", new DBString(30, false));
            LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL = Champ("LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL", new DBDateTime());
            LRDMT_DATE_HEURE_CREA_RIG = Champ("LRDMT_DATE_HEURE_CREA_RIG", new DBDateTime());
            LRDMT_ETAT_TRAITEMENT = Champ("LRDMT_ETAT_TRAITEMENT", new DBInt());
            LRDMT_DATE_TRAITEMENT = Champ("LRDMT_DATE_TRAITEMENT", new DBDateTime());
            LRDMT_LIBELLE_ERREUR = Champ("LRDMT_LIBELLE_ERREUR", new DBString());
            LRDMT_NUM_LRAR = Champ("LRDMT_NUM_LRAR", new DBString(13));
        }
    }
}

namespace RIG.METIER.JUDICIAIRE { internal static class EspaceJudiciaire { } }

namespace RIG.METIER.TableRef
{
    /// <summary>PARAM_LRAR_INFOS (RigMetier\TableRef\PARAM_LRAR_INFOS.cs) : lu par LrarInfo.paramLrarInfos, que l'integration n'appelle pas.</summary>
    public sealed class PARAM_LRAR_INFOS
    {
        public static PARAM_LRAR_INFOS GetPARAM_LRAR_INFOS(string code, string codeGreffe) => throw new NotSupportedException("PARAM_LRAR_INFOS : hors du temoin des retours La Poste");
    }
}

namespace RIG.METIER
{
    using RIG.SQL;

    // Les autorisations et les éditions sources du test sont lues en base.
    // Les clones du témoin sont enregistrés dans une table isolée du banc.
    public sealed class DiligenceRcs
    {
        public NatureDiligence NatureDiligence { get; private set; }
        // Le contenu du message a la hotline (LrarInfo.SignalerPliPerduHotlineRcs) : le banc n'en compare que la lettre et le nombre de renvois.
        public DossierRCS DossierRcs => null;
        public DBInt DLGRC_ID_DLGRC_DILIGENCE_RCS { get; } = new DBInt();
        public DBString DLGRC_NATURE_DILIGENCE { get; } = new DBString();
        public static DiligenceRcs GetDiligenceRcs(int id, string codeGreffe) => new DiligenceRcs
        {
            NatureDiligence = new NatureDiligence(id, codeGreffe)
        };
    }

    public sealed class DossierRCS
    {
        public DBString DSSRC_NUM_GESTION { get; } = new DBString();
        public DBString DSSRC_SIREN { get; } = new DBString();
    }

    /// <summary>Une edition du lot 1, pour le suivi du centre (CmdPlieuseSuiviEdiSortant.ExtraireRigRig).</summary>
    public sealed class LigneEdition
    {
        private int id;
        private string greffe;
        public DBDateTime LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT { get; } = new DBDateTime();
        public DBDateTime LGEDT_PLIEUSE_DATE_IMPRESSION { get; } = new DBDateTime();
        public DBDateTime LGEDT_PLIEUSE_DATE_REMISE { get; } = new DBDateTime();
        public DBDecimal LGEDT_PLIEUSE_PRIX_AFFRANCHISSEMENT { get; } = new DBDecimal();
        public DBInt LGEDT_PLIEUSE_POIDS { get; } = new DBInt();
        public DBInt LGEDT_PLIEUSE_NB_FEUILLE { get; } = new DBInt();

        public static LigneEdition GetLigneEdition(int id, string greffe)
        {
            using (var cn = new SqlRigConnectionReadOnly(greffe))
            using (var cmd = cn.Commande("SELECT 1 FROM LIGNE_EDITION WHERE LGEDT_ID_LGEDT=" + id))
                return cmd.ExecuteScalar() == null ? null : new LigneEdition { id = id, greffe = greffe };
        }

        public void Sauve()
        {
            using (var cn = new SqlRigConnectionWriteOnly(greffe))
            using (var cmd = cn.Commande(@"UPDATE LIGNE_EDITION SET LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT=@a, LGEDT_PLIEUSE_DATE_IMPRESSION=@i, LGEDT_PLIEUSE_DATE_REMISE=@r,
                LGEDT_PLIEUSE_PRIX_AFFRANCHISSEMENT=@p, LGEDT_PLIEUSE_POIDS=@g, LGEDT_PLIEUSE_NB_FEUILLE=@f WHERE LGEDT_ID_LGEDT=" + id))
            {
                foreach (var c in new[] { new KeyValuePair<string, IChampV2>("@a", LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT), new KeyValuePair<string, IChampV2>("@i", LGEDT_PLIEUSE_DATE_IMPRESSION),
                    new KeyValuePair<string, IChampV2>("@r", LGEDT_PLIEUSE_DATE_REMISE), new KeyValuePair<string, IChampV2>("@p", LGEDT_PLIEUSE_PRIX_AFFRANCHISSEMENT),
                    new KeyValuePair<string, IChampV2>("@g", LGEDT_PLIEUSE_POIDS), new KeyValuePair<string, IChampV2>("@f", LGEDT_PLIEUSE_NB_FEUILLE) })
                    cmd.Parameters.Add(new SqlParameter(c.Key, c.Value.Type) { Value = c.Value.Parametre });
                cmd.ExecuteNonQuery();
            }
        }
    }

    public sealed class NatureDiligence
    {
        private readonly int id;
        private readonly string greffe;
        public NatureDiligence(int id, string greffe) { this.id = id; this.greffe = greffe; }
        public bool RenvoiPliPerduManuel => throw new NotSupportedException();
        public bool RenvoiPliPerduAutomatique
        {
            get
            {
                using (var cn = new SqlRigConnectionReadOnly(greffe))
                using (var cmd = cn.Commande(@"SELECT NADIP_VALEUR_PARAM FROM NATURE_DILIGENCE_PARAM
                    JOIN DILIGENCE_RCS ON DLGRC_NATURE_DILIGENCE=NADIP_NATURE_DILIGENCE
                    WHERE DLGRC_ID_DLGRC=@id AND NADIP_TYPE_PARAM='Maquette' AND NADIP_NUM_ORDRE IS NULL
                    AND NADIP_CODE_PARAM='RenvoiPliPerduAutomatique'"))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    var valeur = cmd.ExecuteScalar() as string;
                    return valeur == "1" || string.Equals(valeur, "vrai", StringComparison.OrdinalIgnoreCase) || bool.TryParse(valeur, out var ok) && ok;
                }
            }
        }
    }

    public sealed class DemandeEdition
    {
        public static Dictionary<int, DemandeEdition> GetDemandeEditionDicoByNumLrar(string numLrar, string codeGreffe)
        {
            var resultat = new Dictionary<int, DemandeEdition>();
            using (var cn = new SqlRigConnectionReadOnly(codeGreffe))
            using (var cmd = cn.Commande("SELECT DMNED_ID_DMNED,DMNED_LOT,DMNED_NUM_GROUPE,DMNED_MODE_ENVOI,DMNED_ID_DSRCS FROM DEMANDE_EDITION WHERE DMNED_NUM_LRAR=@n"))
            {
                cmd.Parameters.AddWithValue("@n", numLrar);
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                    {
                        var de = new DemandeEdition();
                        de.DMNED_ID_DMNED_DEMANDE_EDITION.Valeur = r.GetInt32(0);
                        de.DMNED_LOT.Valeur = r.GetString(1);
                        de.DMNED_NUM_GROUPE.Valeur = r.GetString(2);
                        de.DMNED_MODE_ENVOI.Valeur = r.GetInt32(3);
                        de.DMNED_ID_DSRCS.Valeur = r.GetInt32(4);
                        resultat.Add(r.GetInt32(0), de);
                    }
            }
            return resultat;
        }
        private int source;
        public object CreerEditionClone(object destinataires, object coffreFort, object tribunal)
            => new DemandeEdition { source = DMNED_ID_DMNED_DEMANDE_EDITION.Valeur };
        public DBString DMNED_CODE_PROCESSUS => throw new NotSupportedException();
        private string greffe;
        /// <summary>L'edition du suivi du centre : son numero et sa lettre (DemandeEdition.lrarInfos, DemandeEdition.cs:1074-1090).</summary>
        public static DemandeEdition GetDemandeEdition(int i, string g)
        {
            using (var cn = new SqlRigConnectionReadOnly(g))
            using (var cmd = cn.Commande("SELECT ISNULL(DMNED_NUM_LRAR,'') FROM DEMANDE_EDITION WHERE DMNED_ID_DMNED=" + i))
            {
                if (!(cmd.ExecuteScalar() is string numero)) return null;
                var de = new DemandeEdition { greffe = g, lrarInfos = numero == "" ? null : LrarInfo.GetLrarInfo(numero, g) };
                de.DMNED_ID_DMNED_DEMANDE_EDITION.Valeur = i;
                return de;
            }
        }
        public void Sauve()
        {
            using (var cn = new SqlRigConnectionWriteOnly(greffe))
            using (var cmd = cn.Commande("UPDATE DEMANDE_EDITION SET DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT=@a, DMNED_PLIEUSE_DATE_IMPRESSION=@i, DMNED_PLIEUSE_DATE_REMISE=@r WHERE DMNED_ID_DMNED=@id"))
            {
                cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.DateTime) { Value = DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT.Parametre });
                cmd.Parameters.Add(new SqlParameter("@i", SqlDbType.DateTime) { Value = DMNED_PLIEUSE_DATE_IMPRESSION.Parametre });
                cmd.Parameters.Add(new SqlParameter("@r", SqlDbType.DateTime) { Value = DMNED_PLIEUSE_DATE_REMISE.Parametre });
                cmd.Parameters.AddWithValue("@id", DMNED_ID_DMNED_DEMANDE_EDITION.Valeur);
                cmd.ExecuteNonQuery();
            }
        }
        public DBString DMNED_CODE_MAQUETTE { get; } = new DBString();
        public DBInt DMNED_ID_DMND { get; } = new DBInt();
        public DemandeEdition Demande => this;
        public DBString DMND_NUM_DEMANDE => throw new NotSupportedException();
        public object DestinataireTableau => null;
        public object CoffreFortTableau => null;
        public object TribunalTableau => null;
        public DBInt DMNED_ID_DMNED_DEMANDE_EDITION { get; } = new DBInt();
        public DBString DMNED_NUM_LRAR { get; } = new DBString();
        public DBBool DMNED_HAS_NUMLR { get; } = new DBBool();
        public DBBool DMNED_HAS_NUMLRAR { get; } = new DBBool();
        public DBBool DMNED_AFF_AVANT_IMPRESSION { get; } = new DBBool();
        public DBInt DMNED_MODE_ENVOI { get; } = new DBInt();
        public DBString DMNED_PHASE_TRAITEMENT { get; } = new DBString();
        public DBString DMNED_NUM_GROUPE { get; } = new DBString();
        public DBInt DMNED_ID_DSRCS { get; } = new DBInt();
        public DBString DMNED_LOT { get; } = new DBString();
        public DBDateTime DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT { get; } = new DBDateTime();
        public DBDateTime DMNED_PLIEUSE_DATE_IMPRESSION { get; } = new DBDateTime();
        public DBDateTime DMNED_PLIEUSE_DATE_REMISE { get; } = new DBDateTime();
        public LrarInfo lrarInfos { get; set; }
        public void Sauve(SqlRigConnection cnx)
        {
            if (DMNED_ID_DMNED_DEMANDE_EDITION.isNull)
                using (var cmd = cnx.Commande("INSERT CloneEdition(SourceId) VALUES(@id); SELECT CONVERT(int,SCOPE_IDENTITY())"))
                {
                    cmd.Parameters.AddWithValue("@id", source);
                    DMNED_ID_DMNED_DEMANDE_EDITION.Valeur = (int)cmd.ExecuteScalar();
                }
            using (var cmd = cnx.Commande("UPDATE CloneEdition SET Numero=@n, ModeEnvoi=@m, Groupe=@g, Dossier=@d, Phase=@p WHERE Id=@id"))
            {
                cmd.Parameters.AddWithValue("@id", DMNED_ID_DMNED_DEMANDE_EDITION.Valeur);
                cmd.Parameters.AddWithValue("@n", DMNED_NUM_LRAR.Parametre);
                cmd.Parameters.AddWithValue("@m", DMNED_MODE_ENVOI.Valeur);
                cmd.Parameters.AddWithValue("@g", DMNED_NUM_GROUPE.Valeur);
                cmd.Parameters.AddWithValue("@d", DMNED_ID_DSRCS.Valeur);
                cmd.Parameters.AddWithValue("@p", DMNED_PHASE_TRAITEMENT.Valeur);
                cmd.ExecuteNonQuery();
            }
        }
    }

    public sealed class GroupeImpression
    {
        public DBString GPIMP_NUM_GROUPE { get; } = new DBString();
        public static GroupeImpression GetGroupeImpressionEnCoursParLot(string lot, string codeGreffe)
        {
            using (var cn = new SqlRigConnectionReadOnly(codeGreffe))
            using (var cmd = cn.Commande("SELECT TOP 1 GPIMP_NUM_GROUPE FROM GROUPE_IMPRESSION WHERE GPIMP_PHASE_TRAITEMENT='I' AND GPIMP_NOM_LOT=@lot AND GPIMP_DATE_FIN IS NULL ORDER BY GPIMP_DATE_DEBUT DESC"))
            {
                cmd.Parameters.AddWithValue("@lot", lot);
                if (!(cmd.ExecuteScalar() is string numero)) return null;
                var groupe = new GroupeImpression();
                groupe.GPIMP_NUM_GROUPE.Valeur = numero;
                return groupe;
            }
        }
    }
}

namespace RigPlieuse
{
    using RIG.SQL;

    public enum TypeFichier { DemandeEdition, LigneEdition, EdiPieceJointe }

    public sealed class ImpFichier
    {
        public ImpFichier(TypeFichier type, int id, string greffe) { TypeFichier = type; IFIC_FICHIER_ID = new DBInt(id); IFIC_CODE_GREFFE = new DBString(greffe); }
        public TypeFichier TypeFichier { get; }
        public DBInt IFIC_FICHIER_ID { get; }
        public DBString IFIC_CODE_GREFFE { get; }
    }

    /// <summary>
    /// ImpEnveloppe (RigPlieuse\Impression\ImpEnveloppe.cs, table IMP_ENVELOPPE de la base PLIEUSE) : les seuls champs que l'echange lit
    /// (RigPlieuse\SQL\IMP_ENVELOPPE.cs:587-651) et GetEnveloppe (:439-443 : la ligne de cet identifiant, supprimee ou non ; null sinon).
    /// </summary>
    public sealed class ImpEnveloppe : SqlBase
    {
        protected override string NomTable => "IMP_ENVELOPPE";
        protected override string NomCle => "IENV_ID_IMP_ENVELOPPE";
        public DBInt IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE { get; private set; }
        public DBString IENV_CODEGREFFE { get; private set; }
        public DBString IENV_NUM_DEMANDE { get; private set; }
        public DBString IENV_DATAMATRIX_TIMBRE { get; private set; }
        public DBString IENV_TYPE_TIMBRE { get; private set; }
        public DBString IENV_CIP_ID_PLI { get; private set; }
        // Lues par le journal des retours (_GetInfosEnveloppe) depuis la V2 1e3f39e7c (07/10/2026, PR 1227) :
        // CmdPlieuseRetourLaPosteEdiEntrant.cs:235-245 ; types de RigPlieuse\SQL\IMP_ENVELOPPE.cs (:113, :288, :463).
        public DBString IENV_CIP_REF_CLIENT { get; private set; }
        public DBDateTime IENV_DATE_AFFRANCHISSEMENT { get; private set; }
        public DBString IENV_BLOC_ADRESSE_ENV { get; private set; }
        public DBBool IENV_DELETED { get; private set; }
        public DBDateTime IENV_DATE_DISTRIBUTION { get; private set; }
        public bool IsIgnorerDateDistribution { get; set; }
        // Le suivi du centre (CmdPlieuseSuiviEdiSortant.ExtraireRigRig).
        public DBDateTime IENV_DATE_IMPRESSION { get; private set; }
        public DBDecimal IENV_PRIX_AFFRANCHISSEMENT { get; private set; }
        public DBInt IENV_POIDS { get; private set; }
        public DBInt IENV_NB_FEUILLE { get; private set; }
        public DBString IENV_ETAT { get; private set; }
        public List<ImpFichier> Fichiers
        {
            get
            {
                var fichiers = new List<ImpFichier>();
                using (var cn = new SqlRigConnectionReadOnly(CodeGreffe))
                using (var cmd = cn.Commande("SELECT IFIC_FICHIER_TYPE_FICHIER_RIG, IFIC_FICHIER_ID, IFIC_CODE_GREFFE FROM IMP_FICHIER WHERE IFIC_ID_IMP_ENVELOPPE=" + IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE.Valeur + " ORDER BY IFIC_NUM_ORDRE"))
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) fichiers.Add(new ImpFichier((TypeFichier)Enum.Parse(typeof(TypeFichier), r.GetString(0)), r.GetInt32(1), r.GetString(2)));
                return fichiers;
            }
        }
        public void AddDemandeEdition(RIG.METIER.DemandeEdition d, string code) => throw new NotSupportedException();
        public enum TYPE_DOCUMENT_LA_POSTE { ACCUSE_RECEPTION }
        public string GetPathGEDDisqueDefaut(TYPE_DOCUMENT_LA_POSTE type, string nom, string greffe)
            => System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");

        private ImpEnveloppe(string requete) : base(requete, RIG.TOOLS.RigGreffe.CodeGreffePlieuse) { }

        protected override void DefinirChamps()
        {
            IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE = Champ("IENV_ID_IMP_ENVELOPPE", new DBInt());
            IENV_CODEGREFFE = Champ("IENV_CODEGREFFE", new DBString(5));
            IENV_NUM_DEMANDE = Champ("IENV_NUM_DEMANDE", new DBString(20));
            IENV_DATAMATRIX_TIMBRE = Champ("IENV_DATAMATRIX_TIMBRE", new DBString(80));
            IENV_TYPE_TIMBRE = Champ("IENV_TYPE_TIMBRE", new DBString(20));
            IENV_CIP_ID_PLI = Champ("IENV_CIP_ID_PLI", new DBString(14));
            IENV_CIP_REF_CLIENT = Champ("IENV_CIP_REF_CLIENT", new DBString(35));   // IMP_ENVELOPPE.cs:463
            IENV_DATE_AFFRANCHISSEMENT = Champ("IENV_DATE_AFFRANCHISSEMENT", new DBDateTime());
            IENV_BLOC_ADRESSE_ENV = Champ("IENV_BLOC_ADRESSE_ENV", new DBString(880));
            IENV_DELETED = Champ("IENV_DELETED", new DBBool(false));
            IENV_DATE_DISTRIBUTION = Champ("IENV_DATE_DISTRIBUTION", new DBDateTime());
            IENV_DATE_IMPRESSION = Champ("IENV_DATE_IMPRESSION", new DBDateTime());
            IENV_PRIX_AFFRANCHISSEMENT = Champ("IENV_PRIX_AFFRANCHISSEMENT", new DBDecimal());
            IENV_POIDS = Champ("IENV_POIDS", new DBInt());
            IENV_NB_FEUILLE = Champ("IENV_NB_FEUILLE", new DBInt());
            IENV_ETAT = Champ("IENV_ETAT", new DBString(1));
        }

        public static ImpEnveloppe GetEnveloppe(int idEnveloppe)
        {
            var enveloppe = new ImpEnveloppe("SELECT * FROM IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = " + new DBInt(idEnveloppe).ToSQL());
            if (enveloppe.IENV_ID_IMP_ENVELOPPE_IMP_ENVELOPPE.isNull) { return null; }
            return enveloppe;
        }
    }
}

namespace RIG.EDI
{
    using RIG.SQL;

    /// <summary>EdiTools\FluxEntrant.cs:349-.</summary>
    public enum FluxEntrantEtat : int { Annule = 0, ExtractionSucces = 1, IntegrationSucces = 2, IntegrationErreur = 7 }

    public sealed class FichierEntrant { }

    public sealed class PieceTemoin
    {
        public DBString PIJOEN_PIECE_NOM { get; }
        private readonly byte[] contenu;
        public PieceTemoin(string nom, byte[] pdf) { PIJOEN_PIECE_NOM = new DBString(nom); contenu = pdf; }
        public bool PIJOEN_PIECE_JOINTEGetFile(string chemin)
        {
            System.IO.File.WriteAllBytes(chemin, contenu);
            return true;
        }
    }

    public interface IEdiEntrantTraitementFichier
    {
        int TraiterFichier();
        bool TraiterFichier(FichierEntrant ficent);
    }

    public interface IEdiEntrantIntegrationRig
    {
        int IntegrerRig();
        int IntegrerRig(string greffeRig);
        bool IntegrerRig(FluxEntrant fluent);
    }

    /// <summary>FLUX_ENTRANT de la base EDI (EdiTools\FluxEntrant.cs).</summary>
    public sealed class FluxEntrant : SqlBase
    {
        protected override string NomTable => "FLUX_ENTRANT";
        protected override string NomCle => "FLUENT_ID_FLUENT";
        public DBInt FLUENT_ID_FLUENT_FLUX_ENTRANT { get; private set; }
        public DBString FLUENT_CODE_EDI { get; private set; }
        public DBString FLUENT_CODE_GREFFE { get; private set; }
        public DBInt FLUENT_ETAT { get; private set; }
        public DBString FLUENT_FLUX_TYPE { get; private set; }
        public DBInt FLUENT_RIG_ID { get; private set; }
        public DBString FLUENT_REFERENCE { get; private set; }
        public DBDateTime FLUENT_DATE_CREATION { get; private set; }
        public DBDateTime FLUENT_DATE_RIG { get; private set; }
        public DBString FLUENT_ERREUR { get; private set; }

        public FluxEntrant(SqlRigDataReader dr, ISqlBase parent) : base(dr, parent) { }
        private List<PieceTemoin> pieces;
        public List<PieceTemoin> PiecesJointesEntrant
        {
            get
            {
                if (pieces != null) return pieces;
                pieces = new List<PieceTemoin>();
                using (var cn = new SqlRigConnectionReadOnly(CodeGreffe))
                using (var cmd = cn.Commande("SELECT Nom, Pdf FROM Piece WHERE Flux=@f"))
                {
                    cmd.Parameters.AddWithValue("@f", FLUENT_ID_FLUENT_FLUX_ENTRANT.Valeur);
                    using (var r = cmd.ExecuteReader())
                        while (r.Read()) pieces.Add(new PieceTemoin(r.GetString(0), (byte[])r[1]));
                }
                return pieces;
            }
        }

        protected override void DefinirChamps()
        {
            FLUENT_ID_FLUENT_FLUX_ENTRANT = Champ("FLUENT_ID_FLUENT", new DBInt());
            FLUENT_CODE_EDI = Champ("FLUENT_CODE_EDI", new DBString(20, false));
            FLUENT_CODE_GREFFE = Champ("FLUENT_CODE_GREFFE", new DBString(4, false));
            FLUENT_ETAT = Champ("FLUENT_ETAT", new DBInt());
            FLUENT_FLUX_TYPE = Champ("FLUENT_FLUX_TYPE", new DBString(3));
            FLUENT_RIG_ID = Champ("FLUENT_RIG_ID", new DBInt());
            FLUENT_REFERENCE = Champ("FLUENT_REFERENCE", new DBString(1024));
            FLUENT_DATE_CREATION = Champ("FLUENT_DATE_CREATION", new DBDateTime());
            FLUENT_DATE_RIG = Champ("FLUENT_DATE_RIG", new DBDateTime());
            FLUENT_ERREUR = Champ("FLUENT_ERREUR", new DBString());
        }
    }

    /// <summary>EdiEntrant de la V2 (EdiTools\EdiEntrant.cs) : sa configuration (EDI_ENTRANT_GREFFE : les greffes actifs) est donnee.</summary>
    public abstract class EdiEntrant
    {
        public static List<string> Actifs { get; set; } = new List<string>();
        protected readonly DBString EDIENT_CODE_EDI;
        protected string _codeGreffe = RIG.Common.CodeGreffeEdi;

        protected EdiEntrant(string codeEdi) { EDIENT_CODE_EDI = new DBString(codeEdi); }

        public List<string> GreffesActifs => Actifs;

        /// <summary>EdiEntrant.cs:906-934 : les flux « extraits » de cet EDI et de ce greffe, par date de creation.</summary>
        public List<FluxEntrant> FluxAIntegrer(string greffeRig)
        {
            DBString greffe = new DBString(greffeRig);
            DBInt etat = new DBInt((int)FluxEntrantEtat.ExtractionSucces);
            string sql = "SELECT *"
                     + " FROM FLUX_ENTRANT"
                     + " WHERE FLUENT_CODE_EDI = " + EDIENT_CODE_EDI.ToSQL()
                     + " AND FLUENT_ETAT = " + etat.ToSQL();
            sql += " AND FLUENT_CODE_GREFFE = " + greffe.ToSQL()
                 + " ORDER BY FLUENT_DATE_CREATION";
            List<FluxEntrant> fluents = new List<FluxEntrant>();
            try {
                fluents = SqlBase.GetListe<FluxEntrant>(sql, _codeGreffe, null, true);
            } catch (Exception ex) {
                RIG.Common.LogWrite(ex);
                fluents.Clear();
            }
            return fluents;
        }
    }
}

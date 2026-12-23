// LE SOCLE MINIMAL DE RIG v2 sous lequel tourne, SANS UNE LIGNE CHANGEE, l'envoi des annonces BODACC metropole/DROM (lot 6 du
// plan-e9308773, 19/12/2026), compile depuis les sources V2 par OracleBodacc.proj :
//   Edi\DLL\EdiMetier\EdiBodacc\Bodacc{A,B,C,Pcl}EdiSortant.cs et Xsd\Bodacc{A,B,C,Pcl}.cs (extraction, fichier consolide, enveloppes) ;
//   Edi\DLL\EdiClassXSD\EdiBodacc\Metropole\*.cs (classes generees des schemas DILA) ;
//   Outils\AmiDLL\AmiSystem\AmiSerialisation.cs (serialisation XML) et Outils\DLL\RigTools\XML\RigXml.cs (validation par le schema).
//
// Pourquoi un socle et pas les DLL de RIG v2 : RigTools trouve les bases d'un greffe dans le REGISTRE Windows (RigTools\TOOLS\
// RigGreffe.cs:670-759) ; les y faire pointer vers des bases jetables demanderait d'ecrire le registre du poste. Ce fichier remplace
// donc la seule PLOMBERIE : connexions par code de « greffe », lecture et ecriture d'une ligne (SqlBase : un UPDATE n'ecrit que les
// champs changes, SqlBase.cs:469-493), les champs des tables (types de RigBaseGreffe\GREFFE\*.cs), la configuration de l'EDI
// (EDI_SORTANT_PARAMETRE, donnee par la ligne de commande), et l'archive zip (AmiArchives\AmiArchive.cs passe par SevenZip et 7z.dll :
// ici System.IO.Compression ; le banc compare le CONTENU de l'archive, pas ses octets). Ce que l'echange DECIDE -- quelles annonces,
// quel XML, quel fichier, quels etats -- est le code V2. Les morceaux qui portent une regle sont recopies et cites (fichier:ligne).
//
// Socle A PART de SocleV2.cs (Banque de France) et de SocleLrar.cs (lot 5), comme eux : leurs classes sont scellees et n'ont pas ce
// que ce code appelle (connexions WriteOnly / ReadOnly, GetParametre, SetErreurExtraction, Bodacc, Bordereau...).
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog0Debug, eLog1Info, eLog2Warning, eLog3Erreur, eLog9Crash }

    public class Common
    {
        public static string CodeGreffeRig { get; set; } = "";
        /// <summary>Le « greffe » de la base EDI (RigGreffe.cs, CodeGreffeBaseEdi).</summary>
        public static string CodeGreffeEdi { get; set; } = "EDI";
        public static string Tmp { get; set; } = Path.GetTempPath();

        /// <summary>RigTools\Common.cs:205 : un dossier temporaire neuf (BodaccAEdiSortant le vide puis le supprime, :231).</summary>
        public static string GetTmpPath(string guid = null)
        {
            var dossier = Path.Combine(Tmp, guid ?? Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dossier);
            return dossier;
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

    /// <summary>RigGreffe : ici, la chaine de connexion de chaque « greffe » (base RIG d'un greffe, ou base EDI) est donnee.</summary>
    public sealed partial class RigGreffe
    {
        private static readonly Dictionary<string, string> Connexions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static void Inscrire(string code, string connexion) => Connexions[code.Trim()] = connexion;
        public static string Connexion(string code)
        {
            if (!Connexions.TryGetValue(code.Trim(), out var c)) throw new InvalidOperationException("Greffe inconnu du socle : " + code);
            return c;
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
        protected override string _valeurNull() => "";   // DBObject.cs:113

        /// <summary>Une chaine vide est null (DBObject.cs:158-174).</summary>
        public override string Valeur
        {
            get { return _isNull ? _valeurNull() : __valeur; }
            set { if (string.IsNullOrEmpty(value)) { _isNull = true; __valeur = _valeurNull(); } else { __valeur = value; _isNull = false; } }
        }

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
        protected override int _valeurNull() => -1;   // DBObject.cs:232
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToInt32(valeur); }
    }

    public sealed class DBDateTime : DBModel<DateTime>
    {
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = (DateTime)valeur; }
    }

    public sealed class DBBinaire : DBModel<byte[]>
    {
        public override void Charger(object valeur) => Valeur = valeur == null || valeur == DBNull.Value ? null : (byte[])valeur;
    }

    /// <summary>SqlRigConnection : une connexion, sa transaction nommee, et select.</summary>
    public class SqlRigConnection : IDisposable
    {
        private readonly SqlConnection cn;
        private SqlTransaction tx;
        public SqlRigConnection(string codeGreffe) { cn = new SqlConnection(RIG.TOOLS.RigGreffe.Connexion(codeGreffe)); cn.Open(); }

        public void BeginTransaction(string nom) => tx = cn.BeginTransaction(nom);
        public void CommitTransaction(string nom) { tx.Commit(); tx = null; }
        public void RollbackTransaction(string nom) { if (tx != null) { tx.Rollback(); tx = null; } }

        public SqlCommand Commande(string sql) => new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        public SqlRigDataReader select(string sql) => new SqlRigDataReader(Commande(sql).ExecuteReader());
        public void Dispose() { tx?.Dispose(); cn.Dispose(); }
    }

    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string codeGreffe) : base(codeGreffe) { } }
    public sealed class SqlRigConnectionReadOnly : SqlRigConnection { public SqlRigConnectionReadOnly(string codeGreffe) : base(codeGreffe) { } }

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

    /// <summary>Une ligne d'une table : ses champs par nom de colonne, lus par SELECT table.*, ecrits par INSERT / UPDATE des seuls champs
    /// changes depuis la lecture (SqlBase.requeteUpdate, SqlBase.cs:469-493).</summary>
    public abstract class LigneV2
    {
        protected abstract string Table { get; }
        protected abstract string Cle { get; }
        public abstract string CodeGreffe { get; }
        private readonly Dictionary<string, IChampV2> champs = new Dictionary<string, IChampV2>();
        private readonly Dictionary<string, object> initiales = new Dictionary<string, object>();

        protected TDB Champ<TDB>(string colonne, TDB champ) where TDB : IChampV2 { champs[colonne] = champ; return champ; }

        internal void Charger(SqlRigDataReader dr)
        {
            foreach (var c in champs) if (dr.A(c.Key)) { c.Value.Charger(dr[c.Key]); initiales[c.Key] = c.Value.Parametre; }
        }

        protected bool Lire(string requete)
        {
            using (var cn = new SqlRigConnection(CodeGreffe))
            using (var dr = cn.select(requete))
            {
                if (!dr.Read()) return false;
                Charger(dr);
                return true;
            }
        }

        private bool Change(string colonne, object valeur)
            => !initiales.TryGetValue(colonne, out var avant) || !(Equals(avant, valeur) || (avant is byte[] a && valeur is byte[] b && a.SequenceEqual(b)));

        public void Sauve() => Sauve(null);

        public void Sauve(SqlRigConnection cnx)
        {
            var propre = cnx == null;
            var c = cnx ?? new SqlRigConnection(CodeGreffe);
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
}

namespace AmiSystem
{
    /// <summary>ListeParametre (AmiSystem\ListeParametre.cs) : SetParametre(:121-133) remplace la valeur d'une cle deja la (comparee sans
    /// accents ni casse), sinon l'ajoute ; ToString (:297-309) : « cle=valeur » separes par « ; », dans l'ordre d'ajout.</summary>
    public sealed partial class ListeParametre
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

    /// <summary>AmiString.Right (AmiSystem\AmiString.cs:388-391).</summary>
    public static class AmiString
    {
        public static string Right(string text, int lg) => lg >= text.Length ? text : text.Substring(text.Length - lg);
    }

    /// <summary>AmiDirectory.DeleteDirOneLevel (AmiSystem\AmiDirectory.cs:95-107).</summary>
    public static class AmiDirectory
    {
        public static bool DeleteDirOneLevel(string pathName)
        {
            if (!Directory.Exists(pathName)) return true;
            foreach (var f in Directory.GetFiles(pathName)) { try { File.Delete(f); } catch { } }
            foreach (var d in Directory.GetDirectories(pathName)) { try { Directory.Delete(d); } catch { } }
            try { Directory.Delete(pathName); } catch { return false; }
            return true;
        }
    }

    /// <summary>AmiStream (AmiSystem\AmiStream.cs) : les quatre fonctions que le code joue appelle, recopiees.</summary>
    public static class AmiStream
    {
        public static MemoryStream CreateMemoryStreamFromString(string data, System.Text.Encoding encode)   // :56-62
        {
            var ms = new MemoryStream();
            var buf = encode.GetBytes(data);
            ms.Write(buf, 0, buf.Length);
            ms.Seek(0, SeekOrigin.Begin);
            return ms;
        }
        public static MemoryStream CreateMemoryStreamFromFile(string fileName) => new MemoryStream(File.ReadAllBytes(fileName));
        public static void WriteMemoryStreamToFile(string fileName, MemoryStream ms)   // :84-89
        {
            using (var f = new FileStream(fileName, FileMode.Create, FileAccess.Write))
            {
                ms.Seek(0, SeekOrigin.Begin);
                ms.WriteTo(f);
            }
        }
        public static string WriteMemoryStreamToString(MemoryStream ms)   // :130-135
        {
            ms.Seek(0, SeekOrigin.Begin);
            return System.Text.Encoding.UTF8.GetString(ms.ToArray());
        }
    }
}

namespace AmiArchives
{
    /// <summary>AmiArchive (AmiArchives\AmiArchive.cs:53, :246, :361) : ici System.IO.Compression au lieu de SevenZip ; l'entree porte le
    /// nom du fichier relatif a <c>pathRoot</c>, comme l'archive de la V2.</summary>
    public sealed partial class AmiArchive : IDisposable
    {
        private readonly string fichier, racine;
        private readonly List<string> aAjouter = new List<string>();
        public AmiArchive(string fileName, string pathRoot) { fichier = fileName; racine = pathRoot; }
        public bool InsertFile(string fileName, bool throwException = false) { aAjouter.Add(fileName); return true; }
        public bool MakeArchive()
        {
            using (var archive = ZipFile.Open(fichier, ZipArchiveMode.Create))
                foreach (var f in aAjouter)
                    archive.CreateEntryFromFile(f, f.Substring(racine.TrimEnd('\\').Length + 1), CompressionLevel.Optimal);
            return true;
        }
        public void Dispose() { }
    }
}

namespace RIG.METIER.TableRef
{
    /// <summary>TYPE_BODACC (RigMetier\TableRef\TYPE_BODACC.cs, RigBaseGreffe\GREFFE\TYPE_BODACC.cs) : la ligne du type, ou null.</summary>
    public sealed class TYPE_BODACC : RIG.SQL.LigneV2
    {
        private readonly string greffe;
        protected override string Table => "TYPE_BODACC";
        protected override string Cle => "R_TYPEBODACC_ID";
        public override string CodeGreffe => greffe;
        public RIG.SQL.DBString R_TYPEBODACC_VALEUR { get; }
        public RIG.SQL.DBString R_TYPEBODACC_ISO { get; }
        private TYPE_BODACC(string greffe)
        {
            this.greffe = greffe;
            Champ("R_TYPEBODACC_ID", new RIG.SQL.DBInt());
            R_TYPEBODACC_VALEUR = Champ("R_TYPEBODACC_VALEUR", new RIG.SQL.DBString(5));
            R_TYPEBODACC_ISO = Champ("R_TYPEBODACC_ISO", new RIG.SQL.DBString(20));
        }
        public static TYPE_BODACC GetTYPE_BODACC(string valeur, string codeGreffe, object parent)
        {
            var t = new TYPE_BODACC(codeGreffe);
            using (var cn = new RIG.SQL.SqlRigConnection(codeGreffe))
            using (var cmd = cn.Commande("SELECT TYPE_BODACC.* FROM TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = @v"))
            {
                cmd.Parameters.AddWithValue("@v", valeur);
                using (var dr = new RIG.SQL.SqlRigDataReader(cmd.ExecuteReader()))
                {
                    if (!dr.Read()) return null;
                    t.Charger(dr);
                    return t;
                }
            }
        }
    }
}

namespace RIG.METIER
{
    using RIG.SQL;

    /// <summary>BODACC d'un greffe (RigMetier\Bodacc\Bodacc.cs, RigBaseGreffe\GREFFE\BODACC.cs).</summary>
    public sealed partial class Bodacc : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "BODACC";
        protected override string Cle => "BDCCR_ID_BDCRC";
        public override string CodeGreffe => greffe;
        public DBInt BDCCR_ID_BDCRC_BODACC { get; }
        public DBInt BDCCR_ID_BRDRC { get; }
        public DBString BDCCR_TYPE_BODACC { get; }
        public DBString BDCCR_FLUX_XML { get; }
        public DBString BDCCR_ETAT_XML { get; }
        public DBString BDCCR_IDENTIFIANT_CLIENT { get; }
        public DBString BDCCR_TYPE_ANNONCE { get; }

        private Bodacc(string greffe)
        {
            this.greffe = greffe;
            BDCCR_ID_BDCRC_BODACC = Champ("BDCCR_ID_BDCRC", new DBInt());
            BDCCR_ID_BRDRC = Champ("BDCCR_ID_BRDRC", new DBInt());
            BDCCR_TYPE_BODACC = Champ("BDCCR_TYPE_BODACC", new DBString(5));
            BDCCR_FLUX_XML = Champ("BDCCR_FLUX_XML", new DBString());
            BDCCR_ETAT_XML = Champ("BDCCR_ETAT_XML", new DBString(2));
            BDCCR_IDENTIFIANT_CLIENT = Champ("BDCCR_IDENTIFIANT_CLIENT", new DBString(50));
            BDCCR_TYPE_ANNONCE = Champ("BDCCR_TYPE_ANNONCE", new DBString(1));
            Completer();
        }

        partial void Completer();

        /// <summary>Bodacc.cs:201-211 : la ligne, ou null.</summary>
        public static Bodacc GetBodacc(int idBodacc, string codeGreffe)
        {
            var b = new Bodacc(codeGreffe);
            return b.Lire("SELECT BODACC.* FROM BODACC WHERE BDCCR_ID_BDCRC = " + idBodacc) ? b : null;
        }

        /// <summary>Bodacc.cs:48-53 : le type de l'annonce (TYPE_BODACC), null si BDCCR_TYPE_BODACC est vide.</summary>
        public RIG.METIER.TableRef.TYPE_BODACC TypeBodacc
            => BDCCR_TYPE_BODACC.isNull ? null : RIG.METIER.TableRef.TYPE_BODACC.GetTYPE_BODACC(BDCCR_TYPE_BODACC.Valeur, greffe, this);

        private bool actionLue;
        private ActionRcs action;

        /// <summary>Bodacc.cs:302-320 : la premiere ligne d'ACTION_RCS de l'annonce (ACTRC_ID_BDCRC), lue une fois.</summary>
        public ActionRcs ActionRCS
        {
            get
            {
                if (!actionLue) { action = ActionRcs.DeLAnnonce(BDCCR_ID_BDCRC_BODACC.Valeur, greffe); actionLue = true; }
                return action;
            }
        }
    }

    /// <summary>BORDEREAU d'un greffe (RigMetier\Bodacc\Bordereau.cs, RigBaseGreffe\GREFFE\BORDEREAU.cs).</summary>
    public sealed class Bordereau : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "BORDEREAU";
        protected override string Cle => "BRDRC_ID_BRDRC";
        public override string CodeGreffe => greffe;
        public DBInt BRDRC_ID_BRDRC_BORDEREAU { get; }
        public DBString BRDRC_NUMERO_BORDEREAU { get; }
        public DBInt BRDRC_NOMBRE { get; }
        public DBString BRDRC_DATE_TRANSMISSION { get; }
        public DBString BRDRC_DONNEES_XML { get; }
        public DBString BRDRC_ETAT_XML { get; }
        public DBInt BRDRC_ID_TRANSMISSION_XML { get; }

        private Bordereau(string greffe)
        {
            this.greffe = greffe;
            BRDRC_ID_BRDRC_BORDEREAU = Champ("BRDRC_ID_BRDRC", new DBInt());
            BRDRC_NUMERO_BORDEREAU = Champ("BRDRC_NUMERO_BORDEREAU", new DBString(16));
            BRDRC_NOMBRE = Champ("BRDRC_NOMBRE", new DBInt());
            BRDRC_DATE_TRANSMISSION = Champ("BRDRC_DATE_TRANSMISSION", new DBString(24));
            BRDRC_DONNEES_XML = Champ("BRDRC_DONNEES_XML", new DBString());
            BRDRC_ETAT_XML = Champ("BRDRC_ETAT_XML", new DBString(2));
            BRDRC_ID_TRANSMISSION_XML = Champ("BRDRC_ID_TRANSMISSION_XML", new DBInt());
        }

        /// <summary>Bordereau.cs:46-56 : la ligne, ou null.</summary>
        public static Bordereau GetBordereau(int idBordereau, string codeGreffe)
        {
            var b = new Bordereau(codeGreffe);
            return b.Lire("SELECT BORDEREAU.* FROM BORDEREAU WHERE BRDRC_ID_BRDRC = " + idBordereau) ? b : null;
        }
    }

    /// <summary>ACTION_RCS d'un greffe (RigMetier\ActionRcs\ActionRcs.cs) : son dossier (:438-449) et son inscription (:520-530).</summary>
    public sealed partial class ActionRcs : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "ACTION_RCS";
        protected override string Cle => "ACTRC_ID_ACTRC";
        public override string CodeGreffe => greffe;
        public DBInt ACTRC_ID_ACTRC_ACTION_RCS { get; }
        public DBString ACTRC_CODE_PROSS { get; }
        public DBInt ACTRC_ID_DSRCS { get; }
        public DBInt ACTRC_ID_INSRC { get; }

        private ActionRcs(string greffe)
        {
            this.greffe = greffe;
            ACTRC_ID_ACTRC_ACTION_RCS = Champ("ACTRC_ID_ACTRC", new DBInt());
            ACTRC_CODE_PROSS = Champ("ACTRC_CODE_PROSS", new DBString(40));
            ACTRC_ID_DSRCS = Champ("ACTRC_ID_DSRCS", new DBInt());
            ACTRC_ID_INSRC = Champ("ACTRC_ID_INSRC", new DBInt());
            Completer();
        }

        partial void Completer();

        /// <summary>Bodacc._LoadActionRCS (Bodacc.cs:308-316) : « SELECT ... FROM ACTION_RCS WHERE ACTRC_ID_BDCRC = id », la premiere lue.</summary>
        internal static ActionRcs DeLAnnonce(int idBodacc, string greffe)
        {
            var a = new ActionRcs(greffe);
            return a.Lire("SELECT ACTION_RCS.* FROM ACTION_RCS WHERE ACTRC_ID_BDCRC = " + idBodacc) ? a : null;
        }

        public DossierRCS Dossier => ACTRC_ID_DSRCS.isNull ? null : DossierRCS.GetDossierRCS(ACTRC_ID_DSRCS.Valeur, greffe);

        public InscriptionRCS InscriptionRcs => ACTRC_ID_INSRC.isNull ? null : InscriptionRCS.GetInscriptionRCS(ACTRC_ID_INSRC.Valeur, greffe);
    }

    /// <summary>DOSSIER_RCS d'un greffe (RigMetier\_Dossier\DossierRCS.cs).</summary>
    public sealed partial class DossierRCS : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "DOSSIER_RCS";
        protected override string Cle => "DSSRC_ID_DSRCS";
        public override string CodeGreffe => greffe;
        public DBString DSSRC_NUM_GESTION { get; }
        private DossierRCS(string greffe)
        {
            this.greffe = greffe;
            Champ("DSSRC_ID_DSRCS", new DBInt());
            DSSRC_NUM_GESTION = Champ("DSSRC_NUM_GESTION", new DBString(10));
            Completer();
        }

        partial void Completer();
        public static DossierRCS GetDossierRCS(int id, string greffe)
        {
            var d = new DossierRCS(greffe);
            return d.Lire("SELECT DOSSIER_RCS.* FROM DOSSIER_RCS WHERE DSSRC_ID_DSRCS = " + id) ? d : null;
        }
    }

    /// <summary>INSCRIPTION_RCS d'un greffe (RigMetier\InscriptionRCS, RigBaseGreffe\GREFFE\INSCRIPTION_RCS.cs:43).</summary>
    public sealed partial class InscriptionRCS : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "INSCRIPTION_RCS";
        protected override string Cle => "INSRC_ID_INSRC";
        public override string CodeGreffe => greffe;
        public DBString INSRC_NUM_CHRONO { get; }
        private InscriptionRCS(string greffe)
        {
            this.greffe = greffe;
            Champ("INSRC_ID_INSRC", new DBInt());
            INSRC_NUM_CHRONO = Champ("INSRC_NUM_CHRONO", new DBString());
            Completer();
        }

        partial void Completer();
        public static InscriptionRCS GetInscriptionRCS(int id, string greffe)
        {
            var i = new InscriptionRCS(greffe);
            return i.Lire("SELECT INSCRIPTION_RCS.* FROM INSCRIPTION_RCS WHERE INSRC_ID_INSRC = " + id) ? i : null;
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

    /// <summary>EdiTools\EdiTools.cs:197-222.</summary>
    public enum FichierType : int { NONE = 0, XML = 1, PDF = 2, TXT = 3, ZIP = 4, JPG = 5, P7F = 6, PNG = 7, TIF = 8 }

    /// <summary>EdiSortant de la V2 (EdiTools\EdiSortant.cs) : sa configuration (EDI_SORTANT, EDI_SORTANT_GREFFE, EDI_SORTANT_PARAMETRE) est donnee.</summary>
    public abstract partial class EdiSortant
    {
        public static List<string> Actifs { get; set; } = new List<string>();
        /// <summary>EDI_SORTANT_PARAMETRE : « code EDI:nom » -> valeur.</summary>
        public static Dictionary<string, string> Parametres { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public DBString EDISOR_CODE_EDI { get; }
        public List<string> GreffesActifs => Actifs;
        /// <summary>Le « greffe » de la base EDI (EdiSortant herite de SqlBase sur la base EDI).</summary>
        public string CodeGreffe => Common.CodeGreffeEdi;

        protected EdiSortant(string codeEdi) { EDISOR_CODE_EDI = new DBString(20); EDISOR_CODE_EDI.Valeur = codeEdi; }

        /// <summary>EdiSortant.cs:197-204 : la valeur du parametre, « » s'il n'existe pas.</summary>
        public string GetParametre(string nomParam) => Parametres.TryGetValue(EDISOR_CODE_EDI.Valeur + ":" + nomParam, out var v) ? v : "";

        /// <summary>EdiSortant.cs:576-607 (FluxAConcatener(greffeRig, top)) avec greffeRig vide : tous les greffes actifs.</summary>
        public List<FluxSortant> FluxAConcatener()
        {
            var flux = new List<FluxSortant>();
            using (var cnx = new SqlRigConnection(Common.CodeGreffeEdi))
            using (var cmd = cnx.Commande("SELECT FLUX_SORTANT.* FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = @edi AND FLUSOR_ETAT = @etat"
                                          + " AND FLUSOR_CODE_GREFFE IN (" + string.Join(", ", GreffesActifs.Select(g => "'" + g + "'")) + ")"
                                          + " ORDER BY FLUSOR_CODE_GREFFE, FLUSOR_DATE_CREATION"))
            {
                cmd.Parameters.AddWithValue("@edi", EDISOR_CODE_EDI.Valeur);
                cmd.Parameters.AddWithValue("@etat", (int)FluxSortantEtat.ExtractionSucces);
                using (var dr = new SqlRigDataReader(cmd.ExecuteReader()))
                    while (dr.Read()) flux.Add(FluxSortant.Depuis(dr));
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
            var flusor = new FluxSortant();
            using (var cn = new SqlRigConnection(Common.CodeGreffeEdi))
            using (var cmd = cn.Commande("SELECT FLUX_SORTANT.* FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = @edi AND FLUSOR_RIG_ID = @rig AND FLUSOR_CODE_GREFFE = @g"
                                         + " AND FLUSOR_ID_FICSOR is NULL AND FLUSOR_ETAT <> " + (int)FluxSortantEtat.IntegrationSucces))
            {
                cmd.Parameters.AddWithValue("@edi", codeEdi);
                cmd.Parameters.AddWithValue("@rig", idRig);
                cmd.Parameters.AddWithValue("@g", greffeRig);
                using (var dr = new SqlRigDataReader(cmd.ExecuteReader()))
                    if (dr.Read()) flusor.Charger(dr);
            }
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
            Common.LogWrite(eLogLevel.eLog3Erreur, className, methodName, messError);
        }
    }

    /// <summary>FICHIER_SORTANT de la base EDI (EdiTools\FichierSortant.cs, EdiBase\EDIGREFFE\FICHIER_SORTANT.cs).</summary>
    public sealed class FichierSortant : LigneV2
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

        private FichierSortant()
        {
            FICSOR_ID_FICSOR_FICHIER_SORTANT = Champ("FICSOR_ID_FICSOR", new DBInt());
            FICSOR_CODE_EDI = Champ("FICSOR_CODE_EDI", new DBString(20));
            FICSOR_ETAT = Champ("FICSOR_ETAT", new DBInt());
            FICSOR_NOM_FICHIER = Champ("FICSOR_NOM_FICHIER", new DBString(128));
            FICSOR_FICHIER_TYPE = Champ("FICSOR_FICHIER_TYPE", new DBString(3));
            FICSOR_DATE_CREATION = Champ("FICSOR_DATE_CREATION", new DBDateTime());
            FICSOR_ERREUR = Champ("FICSOR_ERREUR", new DBString());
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

        /// <summary>Les octets du fichier dans FICSOR_FICHIER (un fichier absent leve, comme File.ReadAllBytes de la V2).</summary>
        public bool FICSOR_FICHIERSetFile(string fullName, SqlRigConnection cnx)
        {
            using (var cmd = cnx.Commande("UPDATE FICHIER_SORTANT SET FICSOR_FICHIER = @f WHERE FICSOR_ID_FICSOR = @id"))
            {
                cmd.Parameters.Add("@f", SqlDbType.VarBinary, -1).Value = File.ReadAllBytes(fullName);
                cmd.Parameters.AddWithValue("@id", FICSOR_ID_FICSOR_FICHIER_SORTANT.Valeur);
                return cmd.ExecuteNonQuery() == 1;
            }
        }

        /// <summary>FichierSortant.cs:117-134 (_SetErreur).</summary>
        public void SetErreurConstruction(string className, string methodName, string message, params object[] args)
        {
            string messError;
            try { messError = string.Format(message, args); }
            catch (Exception ex) { messError = message + " (" + ex.Message + ")"; }
            FICSOR_ETAT.Valeur = (int)FichierSortantEtat.ConstructionErreur;
            FICSOR_ERREUR.Valeur = messError;
            Common.LogWrite(eLogLevel.eLog3Erreur, className, methodName, messError);
        }
    }
}

// Le programme et le socle d'OracleExperian.proj : l'envoi du soir a Experian et son compte rendu par le code de RIG v2.
//   OracleExperian <base jetable du temoin : tables, vues et procedures de RIG v2> <greffe> envoyer <dossier de sortie>   un passage du soir : extraction puis fichier ; ecrit le nom du fichier
//   OracleExperian <base> <greffe> recevoir <compte rendu>                                                                decoupe le compte rendu et range ses rejets
// Une ligne s'enregistre d'apres les champs de sa classe (Enregistrement) : le socle n'ecrit que ce que le code de RIG v2 a pose.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using RIG.EDI;
using RIG.EDI.EdiSerpent;
using RIG.SQL;
using RIG.TOOLS;

internal static class ProgrammeExperian
{
    private static int Main(string[] args)
    {
        try
        {
            RigGreffe.Base = args[0];
            Common.Greffe = Common.CodeGreffeRig = args[1];
            if (args[2] == "envoyer")
            {
                Common.Dossier = args[3];
                var edi = new EdiSerpentEdiSortant("SERPENT");
                var flux = edi.ExtraireRig();
                var fichiers = edi.ConstruireFichier();
                Console.WriteLine("flux=" + flux + " fichiers=" + fichiers + " graves=" + Common.Graves);
                return fichiers == 1 ? 0 : 1;
            }
            var recu = new FichierEntrant();
            recu.FICENT_NOM_FICHIER.Valeur = Path.GetFileName(args[3]);
            recu.FICENT_ETAT.Valeur = 1;
            recu.FICENT_FICHIER.Valeur = File.ReadAllBytes(args[3]);
            recu.Sauve();
            var retour = new EdiSerpentEdiEntrant("SERPENT");
            var lu = retour.TraiterFichier(recu);
            var ranges = retour.IntegrerRig();
            Console.WriteLine("lu=" + lu + " ranges=" + ranges + " graves=" + Common.Graves);
            return 0;
        }
        catch (Exception e) { Console.WriteLine("ECHEC du temoin V2 : " + e); return 1; }
    }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog2Info, eLog3Erreur, eLog9Crash }

    public static class Common
    {
        internal static string Dossier, Greffe;
        internal static int Graves;
        public static string CodeGreffeRig { get; set; }
        public static string GetTmpPath() => Dossier;
        public static void LogWrite(eLogLevel niveau, string classe, string methode, string message, params object[] args)
        {
            if (niveau != eLogLevel.eLog2Info) Graves++;
            Console.WriteLine("LOG " + string.Format(message, args));
        }
        public static void LogWrite(Exception ex) => Console.WriteLine("LOG " + ex);
    }

    /// <summary>Une seule base porte le greffe, les flux et la numerotation des envois.</summary>
    public sealed class RigGreffe
    {
        internal static string Base;
        public static string CodeGreffeTransInfoGreffe => "TRANS";
        public static string CodeGreffeDevTransInfoGreffe => "TRANS_DEV";
    }
}

namespace RIG.SQL
{
    public class SqlRigConnection : IDisposable
    {
        internal readonly SqlConnection cn = new SqlConnection(RigGreffe.Base);
        internal SqlTransaction tx;
        public string CodeGreffe { get; }
        protected SqlRigConnection(string greffe) { CodeGreffe = greffe; cn.Open(); }
        public void BeginTransaction(string nom) => tx = cn.BeginTransaction();
        public void CommitTransaction(string nom) { tx.Commit(); tx = null; }
        public void RollbackTransaction(string nom) { tx?.Rollback(); tx = null; }
        public SqlRigDataReader select(string sql, int secondes, bool lecture) => new SqlRigDataReader(new SqlCommand(sql, cn, tx) { CommandTimeout = secondes }.ExecuteReader());
        public void Dispose() => cn.Dispose();
    }
    // RIG v2 lit partout « WITH (NOLOCK) » : sans cela, il attendrait la transaction qu'il vient lui-meme d'ouvrir.
    public sealed class SqlRigConnectionReadOnly : SqlRigConnection
    {
        public SqlRigConnectionReadOnly(string greffe) : base(greffe) { new SqlCommand("SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED", cn).ExecuteNonQuery(); }
    }
    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string greffe) : base(greffe) { } }

    public sealed class SqlRigDataReader : IDisposable
    {
        public SqlDataReader sqlDataReader { get; }
        internal SqlRigDataReader(SqlDataReader dr) { sqlDataReader = dr; }
        public bool Read() => sqlDataReader.Read();
        public int GetIntValeur(string colonne) => sqlDataReader[colonne] is DBNull ? 0 : Convert.ToInt32(sqlDataReader[colonne], CultureInfo.InvariantCulture);
        public string GetStringValeur(string colonne) => sqlDataReader[colonne] is DBNull ? null : sqlDataReader[colonne].ToString();
        public void Dispose() => sqlDataReader.Dispose();
    }

    public static class SqlBase
    {
        public const string WHERE = " WHERE ";
        public static string MakeClauseIn(string colonne, List<int> ids) => colonne + " IN (" + string.Join(",", ids) + ")";
    }

    public sealed class DBString
    {
        private readonly string v;
        public DBString(string valeur) { v = valeur; }
        public string ToSQL() => v == null ? "NULL" : "'" + v.Replace("'", "''") + "'";
    }
    public sealed class DBDateTime
    {
        private readonly DateTime v;
        public DBDateTime(DateTime valeur) { v = valeur; }
        public string ToSQLInDateTime() => "CONVERT(datetime, '" + v.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture) + "', 126)";
    }

    internal interface IChamp { object Objet { get; set; } }

    public sealed class Champ<T> : IChamp
    {
        private T v;
        public bool isNull { get; set; } = true;
        public T Valeur { get => v; set { v = value; isNull = value == null; } }
        internal int Longueur;
        public void VerifieLongueurMax(bool tronquer) { if (Longueur > 0 && v is string s && s.Length > Longueur) v = (T)(object)s.Substring(0, Longueur); }
        object IChamp.Objet { get => isNull ? null : (object)v; set { if (value == null || value is DBNull) { v = default; isNull = true; } else Valeur = (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture); } }
    }

    /// <summary>Une ligne : chaque champ public est une colonne, le premier est la cle (son nom finit par celui de la table, comme dans RIG v2).</summary>
    public abstract class Enregistrement
    {
        private readonly string table;
        protected Enregistrement(string table) { this.table = table; }
        private List<KeyValuePair<string, IChamp>> Champs() => GetType().GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => typeof(IChamp).IsAssignableFrom(f.FieldType)).OrderBy(f => f.MetadataToken)
            .Select(f => new KeyValuePair<string, IChamp>(f.Name.EndsWith("_" + table) ? f.Name.Substring(0, f.Name.Length - table.Length - 1) : f.Name, (IChamp)f.GetValue(this))).ToList();

        internal static List<T> Lire<T>(SqlRigConnection cnx, string condition) where T : Enregistrement, new()
        {
            var lues = new List<T>();
            using (var dr = new SqlCommand("SELECT * FROM " + new T().table + " WHERE " + condition, cnx.cn, cnx.tx).ExecuteReader())
                while (dr.Read())
                {
                    var l = new T();
                    foreach (var c in l.Champs()) c.Value.Objet = dr[c.Key];
                    lues.Add(l);
                }
            return lues;
        }
        internal static List<T> Lire<T>(string condition) where T : Enregistrement, new() { using (var cnx = new SqlRigConnectionReadOnly("")) return Lire<T>(cnx, condition); }

        public void Sauve() { using (var cnx = new SqlRigConnectionWriteOnly("")) Sauve(cnx); }
        public void Sauve(SqlRigConnection cnx, bool sansCascade) => Sauve(cnx);
        public void Sauve(SqlRigConnection cnx)
        {
            var champs = Champs();
            var cle = champs[0];
            var autres = champs.Skip(1).ToList();
            var cmd = new SqlCommand { Connection = cnx.cn, Transaction = cnx.tx };
            foreach (var c in autres)
            {
                var p = cmd.Parameters.AddWithValue("@" + c.Key, c.Value.Objet ?? DBNull.Value);
                if (c.Value is Champ<byte[]>) p.SqlDbType = SqlDbType.VarBinary;
                if (c.Value is Champ<DateTime>) p.SqlDbType = SqlDbType.DateTime;
            }
            if (cle.Value.Objet == null)
            {
                cmd.CommandText = "INSERT INTO " + table + " (" + string.Join(",", autres.Select(c => c.Key)) + ") VALUES (" + string.Join(",", autres.Select(c => "@" + c.Key)) + "); SELECT CAST(SCOPE_IDENTITY() AS int)";
                cle.Value.Objet = cmd.ExecuteScalar();
                return;
            }
            cmd.CommandText = "UPDATE " + table + " SET " + string.Join(",", autres.Select(c => c.Key + "=@" + c.Key)) + " WHERE " + cle.Key + "=" + cle.Value.Objet;
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException(table + " " + cle.Value.Objet + " : ligne non ecrite");
        }
    }
}

namespace RIG.METIER
{
    public static class DateTravail { public static DateTime GetDateFraicheurByCodeDateTravail(string code, string greffe) => DateTime.Today; }

    public sealed class EdiIsLot : Enregistrement
    {
        public Champ<int> ISLOT_ID_ISLOT = new Champ<int>();
        public Champ<string> ISLOT_ETAT_TRAITEMENT = new Champ<string>();
        public Champ<DateTime> ISLOT_DATE_CLOTURE = new Champ<DateTime>();
        public EdiIsLot() : base("EDI_IS_LOT") { }
        public static EdiIsLot GetEdiIsLot(int id, string greffe) => Lire<EdiIsLot>("ISLOT_ID_ISLOT = " + id).FirstOrDefault();
    }

    public sealed class Inscription : Enregistrement
    {
        public Champ<int> INEDT_ID_INSCR = new Champ<int>();
        public Champ<string> INEDT_ETAT_TRANSMISSION = new Champ<string>();
        public Champ<DateTime> INEDT_DATE_MODIF_FLAG_TRANS = new Champ<DateTime>();
        public Inscription() : base("INSCRIPTION") { }
        public static string ClauseSelect(int top, string condition) => "SELECT INEDT_ID_INSCR, INEDT_ETAT_TRANSMISSION, INEDT_DATE_MODIF_FLAG_TRANS FROM INSCRIPTION" + condition;
        public static Inscription GetInscription(SqlRigDataReader dr, string greffe)
        {
            var i = new Inscription();
            i.INEDT_ID_INSCR.Valeur = dr.GetIntValeur("INEDT_ID_INSCR");
            i.INEDT_ETAT_TRANSMISSION.Valeur = dr.GetStringValeur("INEDT_ETAT_TRANSMISSION");
            ((IChamp)i.INEDT_DATE_MODIF_FLAG_TRANS).Objet = dr.sqlDataReader["INEDT_DATE_MODIF_FLAG_TRANS"];
            return i;
        }
    }

    public sealed class DebiteurTranscodNumdeb : Enregistrement
    {
        public Champ<int> DEB_TRSCOD_ID_TRSCOD_DEBITEUR_TRANSCOD_NUMDEB = new Champ<int>();
        public Champ<int> DEB_TRSCOD_ID_ENTRP = new Champ<int>();
        public Champ<int> DEB_TRSCOD_ID_ADRBS = new Champ<int>();
        public Champ<DateTime> DEB_TRSCOD_DATE_TRANS_ORPHELIN = new Champ<DateTime>();
        public DebiteurTranscodNumdeb() : base("DEBITEUR_TRANSCOD_NUMDEB") { }
        public static DebiteurTranscodNumdeb GetDebiteurTranscodNumdeb(int entreprise, int adresse, string greffe) => Lire<DebiteurTranscodNumdeb>("DEB_TRSCOD_ID_ENTRP = " + entreprise + " AND DEB_TRSCOD_ID_ADRBS = " + adresse).FirstOrDefault();
        public static DebiteurTranscodNumdeb GetDebiteurTranscodNumdeb(int id, string greffe) => Lire<DebiteurTranscodNumdeb>("DEB_TRSCOD_ID_TRSCOD = " + id).FirstOrDefault();
        public static DebiteurTranscodNumdeb CreateDebiteurTranscodNumdeb(int entreprise, int adresse, string greffe)
        {
            var d = new DebiteurTranscodNumdeb();
            d.DEB_TRSCOD_ID_ENTRP.Valeur = entreprise;
            d.DEB_TRSCOD_ID_ADRBS.Valeur = adresse;
            return d;
        }
    }

    public sealed class RejetSerpent : Enregistrement
    {
        public Champ<int> RJSRP_ID_RJSRP_REJET_SERPENT = new Champ<int>();
        public Champ<string> RJSRP_ETAT_TRAITEMENT = new Champ<string>();
        public Champ<DateTime> RJSRP_DATE_CREATION = new Champ<DateTime>();
        public Champ<int> RJSRP_ID_TRSCOD = new Champ<int>(), RJSRP_ID_INSCR = new Champ<int>(), RJSRP_NUMERO_ENVOI = new Champ<int>(), RJSRP_ID_FLUENT = new Champ<int>();
        public Champ<DateTime> RJSRP_DATE_ENVOI = new Champ<DateTime>(), RJSRP_DATE_COMPTE_RENDU = new Champ<DateTime>();
        public Champ<string> RJSRP_TYPE_SEGMENT = new Champ<string>(), RJSRP_CODE_RUBRIQUE = new Champ<string>(), RJSRP_CODE_ERREUR = new Champ<string>();
        public Champ<string> RJSRP_LIBELLE_ERREUR = new Champ<string> { Longueur = 80 }, RJSRP_LIGNE_REJETEE = new Champ<string> { Longueur = 80 };
        public RejetSerpent() : base("REJET_SERPENT") { }
        public static RejetSerpent CreateRejetSerpent(string greffe)
        {
            var r = new RejetSerpent();
            r.RJSRP_ETAT_TRAITEMENT.Valeur = "A";
            r.RJSRP_DATE_CREATION.Valeur = DateTime.Now;
            return r;
        }
        public static RejetSerpent GetRejetSerpentByFluxEntrant(int flux, string greffe) => Lire<RejetSerpent>("RJSRP_ID_FLUENT = " + flux).FirstOrDefault();
    }
}

namespace RIG.EDI
{
    public enum FichierType { TXT }
    public enum FluxSortantEtat { Annule, ExtractionSucces, IntegrationSucces, ExtractionErreur }
    public enum FichierSortantEtat { ConstructionSucces = 1 }
    public enum FichierEntrantEtat { Recu = 1, TraitementSucces, TraitementErreur }
    public enum FluxEntrantEtat { Recu = 1, IntegrationSucces, IntegrationErreur }

    public interface IEdiSortantExtractionRig { int ExtraireRig(); }
    public interface IEdiSortantConstructionFichierMonoGreffe { int ConstruireFichier(); }
    public interface IEdiSortantDataRig { string ExtraireDataRigToFile(int idRig, string codeGreffe); }
    public interface IEdiEntrantTraitementFichier { bool TraiterFichier(FichierEntrant ficent); }
    public interface IEdiEntrantIntegrationRig { int IntegrerRig(); }

    public abstract class EdiSocle
    {
        protected readonly string _codeGreffe = "EDI";
        public List<string> GreffesActifs => new List<string> { Common.Greffe };
        protected string GetParametre(string nom) => nom == "MODE_ENVOI" ? "GR0" : "";
    }

    public abstract class EdiSortant : EdiSocle
    {
        public Champ<string> EDISOR_CODE_EDI = new Champ<string>(), EDISOR_CFT_IDF = new Champ<string>(), EDISOR_REPERTOIRE_ENVOI = new Champ<string> { Valeur = "C:\\envoi" };
        protected EdiSortant(string codeEdi) { EDISOR_CODE_EDI.Valeur = codeEdi; }
        public List<FluxSortant> FluxAConcatener(string greffe) => Enregistrement.Lire<FluxSortant>("FLUSOR_CODE_EDI = '" + EDISOR_CODE_EDI.Valeur + "' AND FLUSOR_ETAT = 1 AND FLUSOR_CODE_GREFFE = '" + greffe + "' ORDER BY FLUSOR_DATE_CREATION");
        public virtual bool EnvoyerFichier(FichierSortant ficsor) => throw new InvalidOperationException("le temoin n'envoie rien");
    }

    public abstract class EdiEntrant : EdiSocle
    {
        protected EdiEntrant(string codeEdi) { }
        public List<FluxEntrant> FluxAIntegrer(string greffe) => Enregistrement.Lire<FluxEntrant>("FLUENT_ETAT = 1 AND FLUENT_CODE_GREFFE = '" + greffe + "' ORDER BY FLUENT_ID_FLUENT");
    }

    public sealed class FluxSortant : Enregistrement
    {
        public Champ<int> FLUSOR_ID_FLUSOR_FLUX_SORTANT = new Champ<int>();
        public Champ<string> FLUSOR_CODE_EDI = new Champ<string>(), FLUSOR_CODE_GREFFE = new Champ<string>(), FLUSOR_FLUX_TYPE = new Champ<string>(), FLUSOR_ERREUR = new Champ<string>();
        public Champ<string> FLUSOR_REFERENCE = new Champ<string> { Longueur = 250 };
        public Champ<int> FLUSOR_RIG_ID = new Champ<int>(), FLUSOR_ETAT = new Champ<int>(), FLUSOR_ID_FICSOR = new Champ<int>();
        public Champ<DateTime> FLUSOR_DATE_CREATION = new Champ<DateTime>(), FLUSOR_DATE_FICHIER = new Champ<DateTime>();
        public Champ<byte[]> FLUSOR_FLUX = new Champ<byte[]>();
        public FluxSortant() : base("FLUX_SORTANT") { }

        /// <summary>FluxSortant.cs : la ligne qui n'est encore dans aucun fichier est reprise.</summary>
        public static FluxSortant CreateFluxSortant(string codeEdi, string greffe, int idRig)
        {
            var f = Lire<FluxSortant>("FLUSOR_CODE_EDI = '" + codeEdi + "' AND FLUSOR_RIG_ID = " + idRig + " AND FLUSOR_CODE_GREFFE = '" + greffe + "' AND FLUSOR_ID_FICSOR IS NULL AND FLUSOR_ETAT <> 2").FirstOrDefault() ?? new FluxSortant();
            f.FLUSOR_ERREUR.isNull = true;
            f.FLUSOR_CODE_EDI.Valeur = codeEdi;
            f.FLUSOR_CODE_GREFFE.Valeur = greffe;
            f.FLUSOR_DATE_CREATION.Valeur = DateTime.Now;
            f.FLUSOR_RIG_ID.Valeur = idRig;
            return f;
        }
        public static FluxSortant GetFluxSortant(int id) => Lire<FluxSortant>("FLUSOR_ID_FLUSOR = " + id).FirstOrDefault();
        public static List<FluxSortant> GetFluxSortant(int idRig, string codeEdi, string greffe) => Lire<FluxSortant>("FLUSOR_RIG_ID = " + idRig + " AND FLUSOR_CODE_EDI = '" + codeEdi + "' AND FLUSOR_CODE_GREFFE = '" + greffe + "'");
        public void SetErreurExtraction(string classe, string methode, string message, params object[] args) { FLUSOR_ETAT.Valeur = (int)FluxSortantEtat.ExtractionErreur; FLUSOR_ERREUR.Valeur = string.Format(message, args); }
        public void FLUSOR_FLUXSetFile(Stream contenu, SqlRigConnection cnx) { var m = new MemoryStream(); contenu.CopyTo(m); FLUSOR_FLUX.Valeur = m.ToArray(); Sauve(cnx); }
        public bool FLUSOR_FLUXGetFile(Stream vers, SqlRigConnection cnx = null) { if (FLUSOR_FLUX.isNull) return false; vers.Write(FLUSOR_FLUX.Valeur, 0, FLUSOR_FLUX.Valeur.Length); return true; }
    }

    public sealed class FichierSortant : Enregistrement
    {
        public Champ<int> FICSOR_ID_FICSOR_FICHIER_SORTANT = new Champ<int>(), FICSOR_ETAT = new Champ<int>();
        public Champ<string> FICSOR_CODE_EDI = new Champ<string>(), FICSOR_FICHIER_TYPE = new Champ<string>(), FICSOR_IDF_CFT = new Champ<string>(), FICSOR_NOM_FICHIER = new Champ<string>();
        public Champ<byte[]> FICSOR_FICHIER = new Champ<byte[]>();
        public FichierSortant() : base("FICHIER_SORTANT") { }
        public static FichierSortant CreateFichierSortant(string codeEdi) { var f = new FichierSortant(); f.FICSOR_CODE_EDI.Valeur = codeEdi; return f; }
        public void FICSOR_FICHIERSetFile(string chemin, SqlRigConnection cnx) { FICSOR_FICHIER.Valeur = File.ReadAllBytes(chemin); Sauve(cnx); }
    }

    public sealed class FichierEntrant : Enregistrement
    {
        public Champ<int> FICENT_ID_FICENT_FICHIER_ENTRANT = new Champ<int>(), FICENT_ETAT = new Champ<int>();
        public Champ<string> FICENT_NOM_FICHIER = new Champ<string>(), FICENT_ERREUR = new Champ<string> { Longueur = 1000 };
        public Champ<DateTime> FICENT_DATE_TRAITEMENT = new Champ<DateTime>();
        public Champ<byte[]> FICENT_FICHIER = new Champ<byte[]>();
        public string CodeGreffe => "EDI";
        public FichierEntrant() : base("FICHIER_ENTRANT") { }
        public static FichierEntrant GetFichierEntrant(int id, string greffe) => Lire<FichierEntrant>("FICENT_ID_FICENT = " + id).FirstOrDefault();
        public bool FICENT_FICHIERGetFile(Stream vers) { if (FICENT_FICHIER.isNull) return false; vers.Write(FICENT_FICHIER.Valeur, 0, FICENT_FICHIER.Valeur.Length); return true; }
        public FluxEntrant AddFluxEntrant(string greffe, FichierType type)
        {
            var f = new FluxEntrant();
            f.FLUENT_ID_FICENT.Valeur = FICENT_ID_FICENT_FICHIER_ENTRANT.Valeur;
            f.FLUENT_CODE_GREFFE.Valeur = greffe;
            f.FLUENT_ETAT.Valeur = (int)FluxEntrantEtat.Recu;
            return f;
        }
        public void SetErreurTraitement(string classe, string methode, string message, params object[] args) { FICENT_ETAT.Valeur = (int)FichierEntrantEtat.TraitementErreur; FICENT_ERREUR.Valeur = string.Format(message, args); }
    }

    public sealed class FluxEntrant : Enregistrement
    {
        public Champ<int> FLUENT_ID_FLUENT_FLUX_ENTRANT = new Champ<int>(), FLUENT_ID_FICENT = new Champ<int>(), FLUENT_ETAT = new Champ<int>(), FLUENT_RIG_ID = new Champ<int>();
        public Champ<string> FLUENT_CODE_GREFFE = new Champ<string>(), FLUENT_REFERENCE = new Champ<string> { Longueur = 250 }, FLUENT_ERREUR = new Champ<string> { Longueur = 1000 };
        public Champ<DateTime> FLUENT_DATE_RIG = new Champ<DateTime>();
        public Champ<byte[]> FLUENT_FLUX = new Champ<byte[]>();
        public FluxEntrant() : base("FLUX_ENTRANT") { }
        public static FluxEntrant GetFluxEntrant(int id, string greffe) => Lire<FluxEntrant>("FLUENT_ID_FLUENT = " + id).FirstOrDefault();
        public void FLUENT_FLUXSetFile(Stream contenu, SqlRigConnection cnx) { var m = new MemoryStream(); contenu.CopyTo(m); FLUENT_FLUX.Valeur = m.ToArray(); }
        public bool FLUENT_FLUXGetFile(Stream vers) { if (FLUENT_FLUX.isNull) return false; vers.Write(FLUENT_FLUX.Valeur, 0, FLUENT_FLUX.Valeur.Length); return true; }
        public void SetErreurIntegration(string classe, string methode, string message, params object[] args) { FLUENT_ETAT.Valeur = (int)FluxEntrantEtat.IntegrationErreur; FLUENT_ERREUR.Valeur = string.Format(message, args); }
    }
}

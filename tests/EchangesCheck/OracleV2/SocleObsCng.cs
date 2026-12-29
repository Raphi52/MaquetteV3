// Le programme et le socle d'OracleObsCng.proj : l'observatoire statistique par le code de RIG v2.
//   OracleObsCng <dossier de sortie> <schema XSD> <mois : MM/yyyy;MM/yyyy...> <greffe=chaine de connexion> [<greffe=chaine>...] : un fichier flux_<greffe>_<MMyyyy>.xml par flux, puis les fichiers construits.
//   OracleObsCng accuse <accuse.xml> : l'etat du fichier entrant et ses flux.
// Les requetes de CNG_REQUETES lisent la vraie base du greffe, en lecture ; rien ne s'y ecrit.
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using RIG.EDI;
using RIG.SQL;

internal static class ProgrammeObsCng
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        try
        {
            if (args[0] == "accuse")
            {
                var entrant = new FichierEntrant { Contenu = File.ReadAllBytes(args[1]) };
                entrant.FICENT_NOM_FICHIER.Valeur = Path.GetFileName(args[1]);
                var pris = new RIG.EDI.EdiObsCng.EdiObsCngEdiEntrant("OBS_CNG").TraiterFichier(entrant);
                Console.WriteLine($"{pris}|{entrant.FICENT_ETAT.Valeur}|{entrant.FICENT_ERREUR.Valeur}");
                foreach (var f in entrant.Flux) Console.WriteLine($"{f.Greffe}|{f.FLUENT_ETAT.Valeur}|{f.FLUENT_REFERENCE.Valeur}|{f.FLUENT_ERREUR.Valeur}");
                return 0;
            }
            foreach (var g in args.Skip(3)) RigGreffeBases.Par[g.Substring(0, 4)] = g.Substring(5);
            var edi = new RIG.EDI.EdiObsCng.EdiObsCngEdiSortant("OBS_CNG");
            edi.Parametres["MoisStatistiques"] = args[2];
            edi.Parametres[EdiEntrantParametre.SCHEMAVAL] = args[1];
            var extraits = edi.ExtraireRig();
            foreach (var f in FluxSortant.Tous)
                File.WriteAllBytes(Path.Combine(args[0], $"flux_{f.FLUSOR_CODE_GREFFE.Valeur}_{f.FLUSOR_REFERENCE.Valeur.Substring(0, 7).Replace("/", "")}.xml"), f.Contenu);
            foreach (var f in FluxSortant.Tous) Console.WriteLine($"flux {f.FLUSOR_CODE_GREFFE.Valeur}|{f.FLUSOR_ETAT.Valeur}|{f.FLUSOR_REFERENCE.Valeur}");
            var construits = edi.ConstruireFichier();
            foreach (var f in FichierSortant.Tous)
            {
                File.WriteAllBytes(Path.Combine(args[0], f.FICSOR_NOM_FICHIER.Valeur), f.Contenu);
                Console.WriteLine($"fichier {f.FICSOR_NOM_FICHIER.Valeur}|{f.FICSOR_ETAT.Valeur}");
            }
            Console.WriteLine($"extraits={extraits} construits={construits}");
            return 0;
        }
        catch (Exception e) { Console.WriteLine("ECHEC du temoin V2 : " + e); return 1; }
    }
}

internal static class RigGreffeBases { internal static readonly SortedDictionary<string, string> Par = new SortedDictionary<string, string>(StringComparer.Ordinal); }

namespace AmiSystem
{
    public static class AmiStream
    {
        public static MemoryStream CreateMemoryStreamFromFile(string nom) => new MemoryStream(File.ReadAllBytes(nom));
        public static MemoryStream CreateMemoryStreamFromString(string texte, Encoding encodage) => new MemoryStream(encodage.GetBytes(texte));
        public static string WriteMemoryStreamToString(MemoryStream ms) { ms.Seek(0, SeekOrigin.Begin); using (var r = new StreamReader(ms)) return r.ReadToEnd(); }
        public static void WriteMemoryStreamToFile(string nom, MemoryStream ms) => File.WriteAllBytes(nom, ms.ToArray());
    }
    public static class AmiSystem { public static void DeleteDirOneLevel(string dossier) { } }
}

namespace RIG
{
    public static class Common
    {
        public static string CodeGreffeRig;
        public static string GetTmpPath() => Path.GetTempPath();
        public static void AddTmpFile(string nom) { }
        public static void MenageTmpFile() { }
        public static void LogWrite(TOOLS.eLogLevel niveau, string classe, string methode, string message, params object[] args) => Console.WriteLine("LOG " + string.Format(message, args));
        public static void LogWrite(Exception ex) => Console.WriteLine("LOG " + ex);
    }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog3Erreur, eLog9Crash }

    public sealed class RigGreffe
    {
        public static RigGreffe GetGreffe(string code) => new RigGreffe();
        public SqlRigConnection GlobalSqlRigConnection() => new SqlRigConnection("EDI");
    }
}

namespace RIG.SQL
{
    public class SqlRigConnection : IDisposable
    {
        private readonly SqlConnection cn;
        /// <summary>« EDI » : les flux, ranges en memoire ; sinon la vraie base du greffe.</summary>
        public SqlRigConnection(string greffe)
        {
            if (greffe == "EDI") return;
            cn = new SqlConnection(RigGreffeBases.Par[greffe]);
            cn.Open();
        }
        public SqlRigDataReader select(string sql) => cn == null ? new SqlRigDataReader(null)
            : new SqlRigDataReader(new SqlCommand("SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED; " + sql, cn) { CommandTimeout = 1800 }.ExecuteReader());
        public void BeginTransaction(string nom) { }
        public void CommitTransaction(string nom) { }
        public void RollbackTransaction(string nom) { }
        public void Dispose() => cn?.Dispose();
    }
    public sealed class SqlRigConnectionReadOnly : SqlRigConnection { public SqlRigConnectionReadOnly(string greffe) : base(greffe) { } }
    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string greffe) : base("EDI") { } }

    public sealed class SqlRigDataReader : IDisposable
    {
        public SqlDataReader sqlDataReader { get; }
        // _FluxObsCngAConcatener : ETAT = extrait, ORDER BY FLUSOR_REFERENCE, FLUSOR_CODE_GREFFE.
        private readonly IEnumerator<FluxSortant> flux;
        internal FluxSortant Courant => flux.Current;
        internal SqlRigDataReader(SqlDataReader dr)
        {
            sqlDataReader = dr;
            if (dr == null) flux = FluxSortant.Tous.Where(f => f.FLUSOR_ETAT.Valeur == (int)FluxSortantEtat.ExtractionSucces).OrderBy(f => f.FLUSOR_REFERENCE.Valeur, StringComparer.Ordinal)
                .ThenBy(f => f.FLUSOR_CODE_GREFFE.Valeur, StringComparer.Ordinal).ToList().GetEnumerator();
        }
        public bool Read() => sqlDataReader == null ? flux.MoveNext() : sqlDataReader.Read();
        public void Dispose() => sqlDataReader?.Dispose();
    }

    public class Champ<T>
    {
        private T valeur;
        public bool isNull = true;
        public T Valeur { get => valeur; set { valeur = value; isNull = value == null; } }
        public string ToSQL() => isNull ? "NULL" : valeur is string s ? "'" + s.Replace("'", "''") + "'" : Convert.ToString(valeur, CultureInfo.InvariantCulture);
        public void VerifieLongueurMax(bool couper) { if (couper && valeur is string s && s.Length > 1024) valeur = (T)(object)s.Substring(0, 1024); }
    }
    public sealed class DBString : Champ<string> { public DBString() { } public DBString(string v) { Valeur = v; } }
    public sealed class DBInt : Champ<int> { public DBInt() { } public DBInt(int v) { Valeur = v; } }
}

namespace RIG.SQL.GREFFE
{
    /// <summary>La classe generee de CNG_REQUETES, reduite aux colonnes que l'observatoire lit.</summary>
    public class BASE_GREFFE_CNG_REQUETES
    {
        public const string Table = "CNG_REQUETES", Select = "CNGR_ID_CNGR, CNGR_ELEMENT, CNGR_REQUETE_SQL, CNGR_IS_REQUETE";
        public readonly DBInt CNGR_ID_CNGR_CNG_REQUETES = new DBInt();
        public readonly DBString CNGR_ELEMENT = new DBString(), CNGR_REQUETE_SQL = new DBString();
        public readonly Champ<bool> CNGR_IS_REQUETE = new Champ<bool>();
        public static string ClauseSelect(int id) => "SELECT " + Select + " FROM " + Table + " WHERE CNGR_ID_CNGR = " + id;
        protected BASE_GREFFE_CNG_REQUETES(string greffe) { }
        protected BASE_GREFFE_CNG_REQUETES(string requete, string greffe)
        {
            using (var cn = new SqlRigConnectionReadOnly(greffe))
            using (var dr = cn.select(requete))
            {
                if (!dr.Read()) return;
                CNGR_ID_CNGR_CNG_REQUETES.Valeur = dr.sqlDataReader.GetInt32(0);
                CNGR_ELEMENT.Valeur = dr.sqlDataReader.GetValue(1) as string;
                CNGR_REQUETE_SQL.Valeur = dr.sqlDataReader.GetValue(2) as string ?? "";
                CNGR_IS_REQUETE.Valeur = dr.sqlDataReader.GetValue(3) is bool b && b;
            }
        }
    }
}

namespace RIG.METIER.TableRef
{
    public sealed class CODE_GREFFE
    {
        public readonly DBString R_CODEGREFFE_VILLE = new DBString(), R_CODEGREFFE_DEPARTEMENT = new DBString();
        public static CODE_GREFFE GetCODE_GREFFE(string code, string greffe)
        {
            var lu = new CODE_GREFFE();
            using (var cn = new SqlRigConnectionReadOnly(greffe))
            using (var dr = cn.select("SELECT R_CODEGREFFE_VILLE, R_CODEGREFFE_DEPARTEMENT FROM CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = '" + code + "'"))
                if (dr.Read())
                {
                    lu.R_CODEGREFFE_VILLE.Valeur = dr.sqlDataReader.GetValue(0) as string;
                    lu.R_CODEGREFFE_DEPARTEMENT.Valeur = dr.sqlDataReader.GetValue(1) as string;
                }
            return lu;
        }
    }
}

namespace RIG.EDI
{
    public enum FichierType { XML }
    public enum FluxSortantEtat { ExtractionSucces = 1, IntegrationSucces = 2, ExtractionErreur = 6, IntegrationErreur = 7 }
    public enum FichierSortantEtat { ConstructionSucces = 1, ConstructionErreur = 6 }
    public enum FichierEntrantEtat { TraitementSucces = 2, TraitementErreur = 7 }
    public enum FluxEntrantEtat { IntegrationErreur = 7 }
    public interface IEdiSortantExtractionRig { }
    public interface IEdiSortantConstructionFichierMultiGreffe { }
    public interface IEdiEntrantTraitementFichier { }
    public static class EdiEntrantParametre { public const string SCHEMAVAL = "SchemaValidateur"; }
    public static class EdiTools { public static string SQLStringIN(IEnumerable<string> valeurs) => "('" + string.Join("','", valeurs) + "')"; }

    public class EdiSortant
    {
        public readonly Dictionary<string, string> Parametres = new Dictionary<string, string>();
        protected readonly string _codeGreffe = "EDI";
        public readonly DBString EDISOR_CODE_EDI = new DBString(), EDISOR_CFT_IDF = new DBString("STCNG51S");
        protected EdiSortant(string code) { EDISOR_CODE_EDI.Valeur = code; }
        protected IEnumerable<string> GreffesActifs => RigGreffeBases.Par.Keys;
        public string GetParametre(string nom) => Parametres[nom];
    }
    public class EdiEntrant { protected EdiEntrant(string code) { } }

    public sealed class FluxSortant
    {
        internal static readonly List<FluxSortant> Tous = new List<FluxSortant>();
        public const string Select = "*";
        internal byte[] Contenu { get => porteur[0]; set => porteur[0] = value; }
        private readonly byte[][] porteur = new byte[1][];
        public readonly DBInt FLUSOR_ID_FLUSOR_FLUX_SORTANT = new DBInt(), FLUSOR_ETAT = new DBInt(), FLUSOR_RIG_ID = new DBInt(), FLUSOR_ID_FICSOR = new DBInt();
        public readonly DBString FLUSOR_CODE_GREFFE = new DBString(), FLUSOR_FLUX_TYPE = new DBString(), FLUSOR_REFERENCE = new DBString(), FLUSOR_ERREUR = new DBString();
        public readonly Champ<DateTime> FLUSOR_DATE_FICHIER = new Champ<DateTime>();
        private FluxSortant() { }
        /// <summary>Le meme flux, relu : ses champs sont partages.</summary>
        public FluxSortant(SqlRigDataReader dr)
        {
            var f = dr.Courant;
            (porteur, FLUSOR_ID_FLUSOR_FLUX_SORTANT, FLUSOR_ETAT, FLUSOR_RIG_ID, FLUSOR_ID_FICSOR) = (f.porteur, f.FLUSOR_ID_FLUSOR_FLUX_SORTANT, f.FLUSOR_ETAT, f.FLUSOR_RIG_ID, f.FLUSOR_ID_FICSOR);
            (FLUSOR_CODE_GREFFE, FLUSOR_FLUX_TYPE, FLUSOR_REFERENCE, FLUSOR_ERREUR) = (f.FLUSOR_CODE_GREFFE, f.FLUSOR_FLUX_TYPE, f.FLUSOR_REFERENCE, f.FLUSOR_ERREUR);
        }
        public static FluxSortant CreateFluxSortant(string code, string greffe, int rigId)
        {
            var f = new FluxSortant();
            f.FLUSOR_CODE_GREFFE.Valeur = greffe;
            f.FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur = Tous.Count + 1;
            Tous.Add(f);
            return f;
        }
        public void Sauve(SqlRigConnection cn) { }
        public void FLUSOR_FLUXSetFile(MemoryStream ms, SqlRigConnection cn) => Contenu = ms.ToArray();
        public void FLUSOR_FLUXGetFile(MemoryStream ms, SqlRigConnection cn) => ms.Write(Contenu, 0, Contenu.Length);
        public void SetErreurIntegration(string classe, string methode, string message, params object[] args) => Erreur(FluxSortantEtat.IntegrationErreur, message, args);
        public void SetErreurExtraction(string classe, string methode, string message, params object[] args) => Erreur(FluxSortantEtat.ExtractionErreur, message, args);
        private void Erreur(FluxSortantEtat etat, string message, object[] args)
        {
            FLUSOR_ETAT.Valeur = (int)etat;
            FLUSOR_ERREUR.Valeur = args.Length == 0 ? message : string.Format(message, args);
            Console.WriteLine("ERREUR flux : " + FLUSOR_ERREUR.Valeur);
        }
    }

    public sealed class FichierSortant
    {
        internal static readonly List<FichierSortant> Tous = new List<FichierSortant>();
        internal byte[] Contenu;
        public readonly DBInt FICSOR_ID_FICSOR_FICHIER_SORTANT = new DBInt(), FICSOR_ETAT = new DBInt();
        public readonly DBString FICSOR_FICHIER_TYPE = new DBString(), FICSOR_IDF_CFT = new DBString(), FICSOR_ERREUR = new DBString(), FICSOR_NOM_FICHIER = new DBString();
        public static FichierSortant CreateFichierSortant(string code)
        {
            var f = new FichierSortant();
            f.FICSOR_ID_FICSOR_FICHIER_SORTANT.Valeur = Tous.Count + 1;
            Tous.Add(f);
            return f;
        }
        public void Sauve(SqlRigConnection cn) { }
        public void FICSOR_FICHIERSetFile(string nom, SqlRigConnection cn) => Contenu = File.ReadAllBytes(nom);
        public void SetErreurConstruction(string classe, string methode, string message, params object[] args)
        {
            FICSOR_ETAT.Valeur = (int)FichierSortantEtat.ConstructionErreur;
            Console.WriteLine("ERREUR fichier : " + (FICSOR_ERREUR.Valeur = string.Format(message, args)));
        }
    }

    public sealed class FichierEntrant
    {
        internal byte[] Contenu;
        internal readonly List<FluxEntrant> Flux = new List<FluxEntrant>();
        public string CodeGreffe = "EDI";
        public readonly DBInt FICENT_ETAT = new DBInt();
        public readonly DBString FICENT_NOM_FICHIER = new DBString(), FICENT_ERREUR = new DBString();
        public readonly Champ<DateTime> FICENT_DATE_TRAITEMENT = new Champ<DateTime>();
        public bool FICENT_FICHIERGetFile(string nom, SqlRigConnection cn)
        {
            // Le banc donne le fichier tel que recu : le code de RIG v2 le relit a l'adresse ou il l'a demande.
            File.WriteAllBytes(nom, Contenu);
            return true;
        }
        public void SetErreurTraitement(string classe, string methode, string message, params object[] args)
        {
            FICENT_ETAT.Valeur = (int)FichierEntrantEtat.TraitementErreur;
            FICENT_ERREUR.Valeur = string.Format(message, args);
        }
        public FluxEntrant AddFluxEntrant(string greffe, FichierType type) { var f = new FluxEntrant { Greffe = greffe }; Flux.Add(f); return f; }
        public void Sauve(SqlRigConnection cn) { }
    }
    public sealed class FluxEntrant
    {
        internal string Greffe;
        public readonly DBInt FLUENT_ETAT = new DBInt();
        public readonly DBString FLUENT_ERREUR = new DBString(), FLUENT_REFERENCE = new DBString();
        public void Sauve(SqlRigConnection cn) { }
    }
}

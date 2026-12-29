// Le programme et le socle d'OracleSurveillances.proj : la reponse des surveillances par le code de RIG v2.
//   OracleSurveillances <base jetable du temoin : tables EDI_IS_*, ADRESSE_BASE, procedures de RIG v2> <dossier de sortie>
// serpent.txt : la reprise de la version 2026.6.5, tous les lots a la suite, sans les clore ; extracteur.txt : l'extracteur d'origine, qui les passe « emis ».
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Text;
using RIG.SQL;
using RIG.TOOLS;

internal static class ProgrammeSurveillances
{
    private static int Main(string[] args)
    {
        try
        {
            RigGreffe.Base = args[0];
            var ansi = Encoding.GetEncoding(1252);
            var serpent = new RIG.EDI.EdiSerpent.EdiSerpentEdiSortant();
            File.WriteAllText(Path.Combine(args[1], "serpent.txt"), serpent.Rejouer("3801"), ansi);
            int enregistrements = 0, fichiers = 0;
            var texte = new EdiExtracteurSurvInscr.ExtracteurSurvInscr().ObtenirFichier("", "", "3801", ref enregistrements, ref fichiers);
            File.WriteAllText(Path.Combine(args[1], "extracteur.txt"), texte, ansi);
            Console.WriteLine("enregistrements=" + enregistrements + " lots=" + fichiers);
            return 0;
        }
        catch (Exception e) { Console.WriteLine("ECHEC du temoin V2 : " + e); return 1; }
    }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog3Erreur }

    public static class Common
    {
        public static void LogWrite(eLogLevel niveau, string classe, string methode, string message, params object[] args) => Console.WriteLine("LOG " + string.Format(message, args));
        public static void LogWrite(Exception ex) => Console.WriteLine("LOG " + ex);
    }

    public sealed class RigGreffe
    {
        public const string CodeGreffeEdiGreffe = "EDI_GREFFE";
        internal static string Base;
        public static RigGreffe GetGreffe(string code) => new RigGreffe();
        public string getSqlConnectionStringSqlClient() => Base;
    }
}

namespace RIG.SQL
{
    public class SqlRigConnection : IDisposable
    {
        internal readonly SqlConnection cn = new SqlConnection(RigGreffe.Base);
        public string CodeGreffe { get; }
        protected SqlRigConnection(string greffe) { CodeGreffe = greffe; cn.Open(); }
        public SqlRigDataReader select(string sql, int secondes, bool lecture) => new SqlRigDataReader(new SqlCommand(sql, cn) { CommandTimeout = secondes }.ExecuteReader());
        public void Dispose() => cn.Dispose();
    }
    public sealed class SqlRigConnectionReadOnly : SqlRigConnection { public SqlRigConnectionReadOnly(string greffe) : base(greffe) { } }
    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string greffe) : base(greffe) { } }

    public sealed class SqlRigDataReader : IDisposable
    {
        public SqlDataReader sqlDataReader { get; }
        internal SqlRigDataReader(SqlDataReader dr) { sqlDataReader = dr; }
        public bool Read() => sqlDataReader.Read();
        public void Dispose() => sqlDataReader.Dispose();
    }

    public sealed class Champ<T> { public T Valeur; public bool isNull = true; }
}

namespace RIG.METIER
{
    /// <summary>La cloture passe par l'extracteur d'origine : ici, rien ne s'ecrit.</summary>
    public sealed class EdiIsLot
    {
        public Champ<string> ISLOT_ETAT_TRAITEMENT = new Champ<string>();
        public Champ<DateTime> ISLOT_DATE_CLOTURE = new Champ<DateTime>();
        public static EdiIsLot GetEdiIsLot(int id, string greffe) => new EdiIsLot();
        public void Sauve(SqlRigConnection cnx) { }
    }
}

namespace RIG.EDI
{
    public sealed class FluxSortant
    {
        public Champ<int> FLUSOR_ID_FICSOR = new Champ<int>();
        public static List<FluxSortant> GetFluxSortant(int idRig, string codeEdi, string greffe) => new List<FluxSortant>();
    }
}

namespace RIG.EDI.EdiSerpent
{
    /// <summary>Ce que la partie « surveillances » demande a EdiSerpentEdiSortant.cs, reduit a ramasser le contenu de chaque flux.</summary>
    public partial class EdiSerpentEdiSortant
    {
        public const string SURVEILLANCE_ENTETE_FICHIER = "0601", SURVEILLANCE_ENTETE_DOSSIER = "0602", SURVEILLANCE_PIED_DOSSIER = "0697", SURVEILLANCE_PIED_FICHIER = "0698";
        private const string REFERENCE_SURVEILLANCE = "SURV lot", FORMAT_DATE = "yyyyMMdd";
        private const int DECALAGE_ID_LOT = 1000000000, SQL_TIMEOUT = 300;
        private readonly string _codeGreffe = "EDI";
        private readonly Champ<string> EDISOR_CODE_EDI = new Champ<string> { Valeur = "SERPENT" };
        private readonly StringBuilder _ramasse = new StringBuilder();
        private bool IsModeTest => true;

        internal string Rejouer(string greffe) { _ExtraireSurveillances(greffe); return _ramasse.ToString(); }
        private bool _CreerFlux(string greffe, int idRig, string reference, string contenu, Action<SqlRigConnection> mettreAJourRig) { _ramasse.Append(contenu); return true; }
        private void _CreerFluxEnErreur(string greffe, int idRig, string reference, string message) => throw new InvalidOperationException(reference + " : " + message);
        private static void _AjouterLigne(StringBuilder contenu, string ligne) => contenu.Append(ligne).Append('\n');
    }
}

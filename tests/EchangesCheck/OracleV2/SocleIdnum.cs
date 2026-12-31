// Ce que WSIdNum de RIG v2 lit autour de lui (réglages du greffe, journal, cache en base), remplacé pour les témoins OracleIdenum et OracleCnbf.
using System;
using System.Collections.Generic;
using System.Linq;
using InfogreffeWebService.IDENUM;

namespace RIG.SQL
{
    public class DBString { public DBString(string v = null) { valeur = v; } private string valeur; public bool isNull => string.IsNullOrEmpty(valeur); public string Valeur { get => valeur ?? ""; set => valeur = value; } }
    public class DBBool { public DBBool(bool? v = null) { valeur = v; } private readonly bool? valeur; public bool isNull => valeur == null; public bool Valeur => valeur ?? false; }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog2Info, eLog3Erreur, eLog9Crash }
    public class GreffeBDDuBanc
    {
        public static string Url;
        public SQL.DBString GRF_WS_IDNUM_INVERSE_URL = new SQL.DBString(Url), GRF_WS_IDNUM_CODE_SERVICE = new SQL.DBString("GRP_BANC"), GRF_WS_IDNUM_CLEF_API = new SQL.DBString("cle/du banc"), GRF_WS_IDNUM_VERSION = new SQL.DBString("1.0");
    }
    public class RigGreffe
    {
        public const string CLE_CRYPTAGE_GREFFE = "";
        public GreffeBDDuBanc GreffeBD = new GreffeBDDuBanc();
        public bool HasTribunalDigital() => true;
        public static RigGreffe GetGreffe(string code) => new RigGreffe();
    }
    public static class RigStringTools { public static string RigDecrypter(string s, string cle) => s; public static string RigCrypter(string s, string cle) => s; }
}

namespace RIG
{
    public static class Common
    {
        public static void LogWrite(TOOLS.eLogLevel n, string a, string b, string format, params object[] p) { if (n == TOOLS.eLogLevel.eLog3Erreur && Environment.GetEnvironmentVariable("ORACLE_JOURNAL") == "1") Console.Error.WriteLine(string.Format(format, p)); }
    }
    public class RigParametre
    {
        public static readonly Dictionary<string, (string Texte, string Long)> Reglages = new Dictionary<string, (string, string)>();
        public SQL.DBString PARAM_VALEUR_STRING, PARAM_VALEUR_TEXT, PARAM_CODE_GREFFE = new SQL.DBString();
        public SQL.DBBool PARAM_VALEUR_BOOL = new SQL.DBBool();
        public void Sauve() { }
        public static RigParametre GetRigParametreByNom(string nom, string greffe) => null;
        public static RigParametre GetRigParametre(string nom, string defaut, string greffe, string type) => _GetListRigParametre(nom, greffe, type).FirstOrDefault() ?? throw new Exception("absent");
        internal static List<RigParametre> _GetListRigParametre(string nom, string greffe, string type)
            => Reglages.TryGetValue(nom, out var r) ? new List<RigParametre> { new RigParametre { PARAM_VALEUR_STRING = new SQL.DBString(r.Texte), PARAM_VALEUR_TEXT = new SQL.DBString(r.Long) } } : new List<RigParametre>();
    }
}

namespace RIG.IDNUM.CacheBD
{
    internal static class IDNUMSiren
    {
        private static string Clef(string s) => s.Length == 9 ? s : s.Trim().Replace(" ", "");
        internal static string ClefSiren(IIdNumSiren s) => Clef(s.Siren);
        internal static string ClefSiren(Siren s) => Clef(s.siren);
        internal static void AddCache(string greffe, Siren s) { }
        internal static void ClearCache() { }
        internal static Dictionary<string, bool?> InterrogeCache(string greffe, IEnumerable<string> l) => l.ToDictionary(x => x, x => (bool?)null);
        // _funcCalculClefCnbf (IDNUMSiren.cs:112), recopiee : le reste de ce fichier est l'acces a la table de cache.
        internal static string ClefCnbf(string cnbf) => string.IsNullOrEmpty(cnbf) ? "" : cnbf.Trim().Replace(" ", "").ToUpper();
        internal static string ClefCnbf(IIdNumCnbf d) => ClefCnbf(d.Cnbf);
        internal static void ClearCacheCnbf() { }
        internal static void AddCacheCnbf(string greffe, string cnbf, bool td) { }
        internal static void AddCacheCnbf(string greffe, string cnbf, bool td, string siren, bool? idenum) { }
        public static Dictionary<string, bool?> InterrogeCacheCnbf(string greffe, IEnumerable<string> l) => l.Distinct().ToDictionary(x => x, x => (bool?)null);
    }
    internal class IDNUMPersonne
    {
        public SQL.DBString IDNPERS_GUID = new SQL.DBString();
        public IIdNumPersonne Personne;
        private readonly string clef;
        internal IDNUMPersonne(Personne p, IIdNumPersonne d) { Personne = d; clef = ClefPP(p); }
        internal static string ClefPP(Personne p) => p.nom_naissance.ToLower() + "|" + p.premier_prenom.ToLower() + "|" + p.date_naissance + "|" + (string.IsNullOrEmpty(p.telephone) ? (p.email ?? "").ToLower() : p.telephone);
        internal static void AddCache(string greffe, Personne p) { }
        internal static void ClearCache() { }
        internal static Dictionary<string, bool?> InterrogeCache(string greffe, IEnumerable<IDNUMPersonne> l) => l.Select(x => x.clef).Distinct().ToDictionary(x => x, x => (bool?)null);
    }
}

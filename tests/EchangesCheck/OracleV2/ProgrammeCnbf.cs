// Deux emplois :
//   OracleCnbf annuaire <adresse du faux service> <liste> <sortie> : une ligne de <liste> par avocat (siren, designation, cnbf, separes par des tabulations), les deux appels de RIG v2 dans son ordre
//     (TreeViewDestinataire.CallIDENUM : GetTribunalDigitalCnbf, puis GetMonIdenum pour tous) ; une ligne de <sortie> : « joignable par CNBF|compte IDENUM|erreur ».
//   OracleCnbf trid <liste> <dossier> : une ligne par envoi (role, nom de l'affaire, nature, coffre, libelle, siren, idenum, cnbf, joignable, siren de la partie), un fichier XML par envoi.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using InfogreffeWebService.IDENUM;
using RIG.IDNUM;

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
        internal static string ClefPP(Personne p) => p.nom_naissance.ToLower() + "|" + p.premier_prenom.ToLower() + "|" + p.date_naissance;
        internal static void AddCache(string greffe, Personne p) { }
        internal static void ClearCache() { }
        internal static Dictionary<string, bool?> InterrogeCache(string greffe, IEnumerable<IDNUMPersonne> l) => l.Select(x => x.clef).Distinct().ToDictionary(x => x, x => (bool?)null);
    }
}

// Ce que _CreerTRID lit de RIG v2.
namespace RIG.EDI.EdiFluxTRID
{
    using RIG.SQL;
    public enum eTypeEntiteJudiciaire { INSTANCE, PROCEDURE_COLLECTIVE, PREVENTION }
    public interface IEntiteJudiciaire { string NomDemande { get; } eTypeEntiteJudiciaire TypeEntiteJudiciaire { get; } }
    public class DossierRCS { public DBString DSSRC_SIREN; }
    public class NonInscrit { public DBString NINSC_NUM_SIREN; }
    public class ProcedureCollective : IEntiteJudiciaire { public string NomDemande { get; set; } public eTypeEntiteJudiciaire TypeEntiteJudiciaire { get; set; } public DossierRCS dossierRCS; public NonInscrit nonInscrit; }
    public class Prevention : ProcedureCollective { }
    public class TribunalDigitalNatureDoc { public DBString TRDNC_VALEUR; public DBBool TRDNC_ENVOI_COFFRE; }
    public class DemandeEdition { public DBString DMNED_LIBELLE_DOCUMENT; }
    public class DemandeEditionTribunalDigital { public DBString DETD_SIREN, DETD_IDENUM_ID, DETD_CNBF; public DBBool DETD_IS_TD_CNBF; public TribunalDigitalNatureDoc NatureDoc; public DemandeEdition DemandeEdition; }
    public static class CodesGreffes { public static string GetCodeGreffeExtelia(string g) => "3801"; public static string GetCodeClientExtelia(string g) => "CLIENT"; public static string GetCodeAbonneExtelia(string g) => "ABONNE"; }
    public static class ExteliaPlateformeTypes { public static string GetCodeDestinataire(string p) => "SES"; }
    public static class ExteliaFichierTypes { public static string GetVersion(string t) => "V2018.01"; }
    internal static class Extensions
    {
        public static DateTime DateTimeWithoutMilliseconds(this DateTime d) => new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, d.Second);
        public static string Left(this string s, int n) => s.Length <= n ? s : s.Substring(0, n);
        public static string Replaces(this string s, string[] cherches, string par) { foreach (var c in cherches) s = s.Replace(c, par); return s; }
    }
    public partial class ExtraitTrid
    {
        private readonly DBString EDISOR_EXTELIA_PLATEFORME = new DBString("TRID"), EDISOR_EXTELIA_TYPE_FICHIER = new DBString("ENVOI");
        public TRID_ENVOI Creer(DemandeEditionTribunalDigital d, string numero, string fichier, IEntiteJudiciaire e, string role) => _CreerTRID("3801", d, numero, fichier, e, role);
    }
}

internal sealed class Destinataire : IIdNumObjet, IIdNumCnbf
{
    public string Siren { get; set; }
    public string NomNaissance { get; set; }
    public string PremierPrenom => "";
    public DateTime DateNaissance => DateTime.MinValue;
    public string Email => "";
    public string Telephone => "";
    public bool? HasUserAccount { get; set; }
    public string Guid { get; set; }
    public string UserID => "";
    public string Erreur { get; set; }
    public string Cnbf { get; set; }
    public bool? HasTribunalDigitalCnbf { get; set; }
}

internal static class Programme
{
    private static void Main(string[] args)
    {
        if (args[0] == "trid") { Trid(args[1], args[2]); return; }
        RIG.TOOLS.GreffeBDDuBanc.Url = args[1] + "/idenum";
        RIG.RigParametre.Reglages["WS_CNBF_URL"] = (args[1], "");
        RIG.RigParametre.Reglages["WS_CNBF_AUTH"] = ("ext_banc_01", "secret/du banc+1");
        var sorties = new List<string>();
        foreach (var ligne in File.ReadAllLines(args[2]))
        {
            var c = ligne.Split('\t');
            var d = new Destinataire { Siren = c[0], NomNaissance = c[1], Cnbf = c[2] };
            WSIdNum.ClearCache();
            if (d.Cnbf != "") WSIdNum.GetTribunalDigitalCnbf("3801", new List<IIdNumCnbf> { d });
            var erreur = d.Erreur;
            WSIdNum.GetMonIdenum("3801", d);
            sorties.Add((d.HasTribunalDigitalCnbf == null ? "?" : d.HasTribunalDigitalCnbf == true ? "1" : "0") + "|" + (d.HasUserAccount == true ? "1" : "0") + "|" + (string.IsNullOrEmpty(erreur) ? "" : "erreur"));
        }
        File.WriteAllLines(args[3], sorties);
    }

    private static void Trid(string liste, string dossier)
    {
        var serialiseur = new XmlSerializer(typeof(RIG.EDI.EdiFluxTRID.TRID_ENVOI));
        var i = 0;
        foreach (var ligne in File.ReadAllLines(liste))
        {
            var c = ligne.Split('\t');
            var d = new RIG.EDI.EdiFluxTRID.DemandeEditionTribunalDigital
            {
                DETD_SIREN = new RIG.SQL.DBString(c[5]), DETD_IDENUM_ID = new RIG.SQL.DBString(c[6]), DETD_CNBF = new RIG.SQL.DBString(c[7]), DETD_IS_TD_CNBF = new RIG.SQL.DBBool(c[8] == "" ? (bool?)null : c[8] == "1"),
                NatureDoc = new RIG.EDI.EdiFluxTRID.TribunalDigitalNatureDoc { TRDNC_VALEUR = new RIG.SQL.DBString(c[2]), TRDNC_ENVOI_COFFRE = new RIG.SQL.DBBool(c[3] == "1") },
                DemandeEdition = new RIG.EDI.EdiFluxTRID.DemandeEdition { DMNED_LIBELLE_DOCUMENT = new RIG.SQL.DBString(c[4]) },
            };
            var e = new RIG.EDI.EdiFluxTRID.ProcedureCollective
            {
                NomDemande = c[1], TypeEntiteJudiciaire = c[9] == "" ? RIG.EDI.EdiFluxTRID.eTypeEntiteJudiciaire.INSTANCE : RIG.EDI.EdiFluxTRID.eTypeEntiteJudiciaire.PROCEDURE_COLLECTIVE,
                dossierRCS = new RIG.EDI.EdiFluxTRID.DossierRCS { DSSRC_SIREN = new RIG.SQL.DBString(c[9]) },
            };
            using (var f = File.Create(Path.Combine(dossier, i + ".xml"))) serialiseur.Serialize(f, new RIG.EDI.EdiFluxTRID.ExtraitTrid().Creer(d, i.ToString(), "piece.pdf", e, c[0]));
            i++;
        }
    }
}

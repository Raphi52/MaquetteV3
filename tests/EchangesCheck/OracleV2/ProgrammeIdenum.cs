// Appel : OracleIdenum <adresse du faux service> <liste> <sortie>. Une ligne de <liste> : siren, nom, prenom, naissance (aaaa-mm-jj), telephone, courriel, separes par des tabulations ;
// une ligne de <sortie> : « compte|identifiant|erreur », ce que WSIdNum.GetMonIdenum de RIG v2 a pose sur le destinataire.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InfogreffeWebService.IDENUM;
using RIG.IDNUM;

namespace RIG.SQL { public class Texte { public string Valeur; } public class Booleen { public bool Valeur; } }

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog2Info, eLog3Erreur, eLog9Crash }
    public class GreffeBDDuBanc
    {
        public static string Url;
        public SQL.Texte GRF_WS_IDNUM_INVERSE_URL = new SQL.Texte { Valeur = Url }, GRF_WS_IDNUM_CODE_SERVICE = new SQL.Texte { Valeur = "GRP_BANC" },
                         GRF_WS_IDNUM_CLEF_API = new SQL.Texte { Valeur = "cle/du banc" }, GRF_WS_IDNUM_VERSION = new SQL.Texte { Valeur = "1.0" };
    }
    public class RigGreffe { public GreffeBDDuBanc GreffeBD = new GreffeBDDuBanc(); public static RigGreffe GetGreffe(string code) => new RigGreffe(); }
}

namespace RIG
{
    public static class Common { public static void LogWrite(TOOLS.eLogLevel n, string a, string b, string c) { if (n == TOOLS.eLogLevel.eLog3Erreur) Console.Error.WriteLine(c); } }
    public class RigParametre { public SQL.Booleen PARAM_VALEUR_BOOL = new SQL.Booleen(); public static RigParametre GetRigParametreByNom(string nom, string greffe) => null; }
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
    }
    internal class IDNUMPersonne
    {
        public SQL.Texte IDNPERS_GUID = new SQL.Texte();
        public IIdNumPersonne Personne;
        private readonly string clef;
        internal IDNUMPersonne(Personne p, IIdNumPersonne d) { Personne = d; clef = ClefPP(p); }
        internal static string ClefPP(Personne p) => p.nom_naissance.ToLower() + "|" + p.premier_prenom.ToLower() + "|" + p.date_naissance + "|" + (string.IsNullOrEmpty(p.telephone) ? p.email.ToLower() : p.telephone);
        internal static void AddCache(string greffe, Personne p) { }
        internal static void ClearCache() { }
        internal static Dictionary<string, bool?> InterrogeCache(string greffe, IEnumerable<IDNUMPersonne> l) => l.Select(x => x.clef).Distinct().ToDictionary(x => x, x => (bool?)null);
    }
}

internal sealed class Destinataire : IIdNumObjet
{
    public string Siren { get; set; }
    public string NomNaissance { get; set; }
    public string PremierPrenom { get; set; }
    public DateTime DateNaissance { get; set; }
    public string Email { get; set; }
    public string Telephone { get; set; }
    public bool? HasUserAccount { get; set; }
    public string Guid { get; set; }
    public string UserID => "";
    public string Erreur { get; set; }
}

internal static class Programme
{
    private static void Main(string[] args)
    {
        RIG.TOOLS.GreffeBDDuBanc.Url = args[0];
        var sorties = new List<string>();
        foreach (var ligne in File.ReadAllLines(args[1]))
        {
            var c = ligne.Split('\t');
            var d = new Destinataire { Siren = c[0], NomNaissance = c[1], PremierPrenom = c[2], DateNaissance = c[3] == "" ? DateTime.MinValue : DateTime.Parse(c[3]), Telephone = c[4], Email = c[5] };
            WSIdNum.ClearCache();
            WSIdNum.GetMonIdenum("3801", d);
            sorties.Add((d.HasUserAccount == true ? "1" : "0") + "|" + d.Guid + "|" + d.Erreur);
        }
        File.WriteAllLines(args[2], sorties);
    }
}

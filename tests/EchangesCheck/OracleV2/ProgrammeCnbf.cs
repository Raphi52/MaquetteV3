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

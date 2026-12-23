// LE SOCLE MINIMAL sous lequel tournent, SANS UNE LIGNE CHANGEE, les classes de RIG v2 qui ecrivent les reponses aux avocats (OracleRpva.proj).
// Il ne remplace que la plomberie : une ligne lue par SELECT, un champ et son « null ». Ce que la reponse DIT est le code de RIG v2.
// Appel : OracleRpva <chaine de connexion> <dossier> <emetteur> <destinataire> <liste>, ou <liste> a une ligne « famille;id;chrono;date » par reponse ;
// ecrit <dossier>\<famille>-<id>.xml.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;

namespace RIG
{
    public static class Common
    {
        public static void LogWrite(Exception ex) => Console.Error.WriteLine(ex);
        public static void LogWrite(TOOLS.eLogLevel n, string c, string m, string t, params object[] a) => Console.Error.WriteLine(c + "." + m + " : " + t);
    }
}
namespace RIG.SQL
{
    /// <summary>DBModel de RIG v2 (RigTools\SQL\DBObject.cs) : une valeur et son « null » ; la date nulle vaut 01/01/1800 (:531).</summary>
    public abstract class Champ<T>
    {
        private readonly object lu;
        protected Champ(object lu) { this.lu = lu == DBNull.Value ? null : lu; }
        public bool isNull => lu == null || (lu is string s && s.Length == 0);
        protected abstract T Nul { get; }
        public T Valeur => isNull ? Nul : (T)Convert.ChangeType(lu, typeof(T), CultureInfo.InvariantCulture);
        public override string ToString() => isNull ? "" : Valeur.ToString();
    }
    public sealed class DBString : Champ<string> { public DBString(object v) : base(v) { } protected override string Nul => ""; }
    public sealed class DBInt : Champ<int> { public DBInt(object v) : base(v) { } protected override int Nul => -1; }
    public sealed class DBBool : Champ<bool> { public DBBool(object v) : base(v) { } protected override bool Nul => false; }
    public sealed class DBDateTime : Champ<DateTime> { public DBDateTime(object v) : base(v) { } protected override DateTime Nul => new DateTime(1800, 1, 1); }

    public sealed class Ligne
    {
        public static string Connexion;
        private readonly Dictionary<string, object> champs = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        public static List<Ligne> Lire(string sql, object p)
        {
            using (var cn = new SqlConnection(Connexion))
            using (var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 })
            {
                cmd.Parameters.AddWithValue("@p", p);
                cn.Open();
                using (var r = cmd.ExecuteReader())
                {
                    var lues = new List<Ligne>();
                    while (r.Read())
                    {
                        var l = new Ligne();
                        for (var i = 0; i < r.FieldCount; i++) l.champs[r.GetName(i)] = r.GetValue(i);
                        lues.Add(l);
                    }
                    return lues;
                }
            }
        }
        public DBString S(string c) => new DBString(champs[c]);
        public DBInt I(string c) => new DBInt(champs[c]);
        public DBBool B(string c) => new DBBool(champs[c]);
        public DBDateTime D(string c) => new DBDateTime(champs[c]);
    }
}
namespace RIG.TOOLS
{
    public enum eLogLevel { eLog0Debug, eLog1Info, eLog2Info, eLog2Warning, eLog3Erreur, eLog9Crash }
}
namespace AmiSystem { public static class AmiString { public static string Left(string s, int n) => s.Length <= n ? s : s.Substring(0, n); } }
namespace RIG.METIER
{
    using RIG.SQL;
    public sealed class DematRPJCEnr
    {
        public DBString RPJCE_REFERENCE_DEMANDE, RPJCE_CNBF_DEMANDE, RPJCE_NOM_FICHIER_ORIGINE, RPJCE_ETAT_TRAITEMENT_RIG, RPJCE_TYPE_REJET_RIG, RPJCE_MOTIF_REJET_RIG;
        public DBDateTime RPJCE_DATE_DEMANDE, RPJCE_DATE_TRAITEMENT_RIG;
        public DBInt RPJCE_ID_INSTN;
        public DematRPJCEnr(Ligne l)
        {
            RPJCE_REFERENCE_DEMANDE = l.S("RPJCE_REFERENCE_DEMANDE"); RPJCE_CNBF_DEMANDE = l.S("RPJCE_CNBF_DEMANDE"); RPJCE_NOM_FICHIER_ORIGINE = l.S("RPJCE_NOM_FICHIER_ORIGINE");
            RPJCE_ETAT_TRAITEMENT_RIG = l.S("RPJCE_ETAT_TRAITEMENT_RIG"); RPJCE_TYPE_REJET_RIG = l.S("RPJCE_TYPE_REJET_RIG"); RPJCE_MOTIF_REJET_RIG = l.S("RPJCE_MOTIF_REJET_RIG");
            RPJCE_DATE_DEMANDE = l.D("RPJCE_DATE_DEMANDE"); RPJCE_DATE_TRAITEMENT_RIG = l.D("RPJCE_DATE_TRAITEMENT_RIG"); RPJCE_ID_INSTN = l.I("RPJCE_ID_INSTN");
        }
    }
    public sealed class DematRPJCIns
    {
        public DBString RPJCI_REFERENCE_DEMANDE, RPJCI_TYPE_INTERVENANT, RPJCI_NUMERO_CNBF, RPJCI_NUMERO_CNBF_STRUCTURE, RPJCI_TYPE_MAJ, RPJCI_NOM_FICHIER_ORIGINE, RPJCI_ETAT_TRAITEMENT_RIG, RPJCI_MOTIF_TRAITEMENT_RIG;
        public DBDateTime RPJCI_DATE_DEMANDE, RPJCI_DATE_TRAITEMENT_RIG;
        public DematRPJCIns(Ligne l)
        {
            RPJCI_REFERENCE_DEMANDE = l.S("RPJCI_REFERENCE_DEMANDE"); RPJCI_TYPE_INTERVENANT = l.S("RPJCI_TYPE_INTERVENANT"); RPJCI_NUMERO_CNBF = l.S("RPJCI_NUMERO_CNBF");
            RPJCI_NUMERO_CNBF_STRUCTURE = l.S("RPJCI_NUMERO_CNBF_STRUCTURE"); RPJCI_TYPE_MAJ = l.S("RPJCI_TYPE_MAJ"); RPJCI_NOM_FICHIER_ORIGINE = l.S("RPJCI_NOM_FICHIER_ORIGINE");
            RPJCI_ETAT_TRAITEMENT_RIG = l.S("RPJCI_ETAT_TRAITEMENT_RIG"); RPJCI_MOTIF_TRAITEMENT_RIG = l.S("RPJCI_MOTIF_TRAITEMENT_RIG");
            RPJCI_DATE_DEMANDE = l.D("RPJCI_DATE_DEMANDE"); RPJCI_DATE_TRAITEMENT_RIG = l.D("RPJCI_DATE_TRAITEMENT_RIG");
        }
    }
    public sealed class DematRPJCRen
    {
        public DBString RPJCR_REFERENCE_DEMANDE, RPJCR_CNBF_DEMANDE, RPJCR_NOM_FICHIER_ORIGINE, RPJCR_ETAT_TRAITEMENT_RIG, RPJCR_NUMERO_AFFAIRE, RPJCR_CODE_REJET_RIG, RPJCR_MOTIF_REJET_RIG;
        public DBDateTime RPJCR_DATE_DEMANDE, RPJCR_DATE_TRAITEMENT_RIG, RPJCR_DATE_PRONONCE_REJET_RIG;
        public DBInt RPJCR_ID_AUDIENCE_CHOISIE;
        public JUDICIAIRE.Instance instance;
        public DematRPJCRen(Ligne l)
        {
            RPJCR_REFERENCE_DEMANDE = l.S("RPJCR_REFERENCE_DEMANDE"); RPJCR_CNBF_DEMANDE = l.S("RPJCR_CNBF_DEMANDE"); RPJCR_NOM_FICHIER_ORIGINE = l.S("RPJCR_NOM_FICHIER_ORIGINE");
            RPJCR_ETAT_TRAITEMENT_RIG = l.S("RPJCR_ETAT_TRAITEMENT_RIG"); RPJCR_NUMERO_AFFAIRE = l.S("RPJCR_NUMERO_AFFAIRE"); RPJCR_CODE_REJET_RIG = l.S("RPJCR_CODE_REJET_RIG"); RPJCR_MOTIF_REJET_RIG = l.S("RPJCR_MOTIF_REJET_RIG");
            RPJCR_DATE_DEMANDE = l.D("RPJCR_DATE_DEMANDE"); RPJCR_DATE_TRAITEMENT_RIG = l.D("RPJCR_DATE_TRAITEMENT_RIG"); RPJCR_DATE_PRONONCE_REJET_RIG = l.D("RPJCR_DATE_PRONONCE_REJET_RIG");
            RPJCR_ID_AUDIENCE_CHOISIE = l.I("RPJCR_ID_AUDIENCE_CHOISIE");
            instance = JUDICIAIRE.Instance.Depuis("SELECT * FROM INSTANCE WHERE INSTN_NUM_ROLE = @p", RPJCR_NUMERO_AFFAIRE.Valeur);
        }
    }
    public sealed class DematRPJCTrCnc
    {
        public DBString RPJCC_REFERENCE_TRANSMISSION, RPJCC_CNBF_TRANSMISSION, RPJCC_NUMERO_AFFAIRE, RPJCC_ETAT_TRAITEMENT_RIG, RPJCC_MOTIF_TRAITEMENT_RIG;
        public DBDateTime RPJCC_DATE_TRAITEMENT_RIG;
        public DematRPJCTrCnc(Ligne l)
        {
            RPJCC_REFERENCE_TRANSMISSION = l.S("RPJCC_REFERENCE_TRANSMISSION"); RPJCC_CNBF_TRANSMISSION = l.S("RPJCC_CNBF_TRANSMISSION"); RPJCC_NUMERO_AFFAIRE = l.S("RPJCC_NUMERO_AFFAIRE");
            RPJCC_ETAT_TRAITEMENT_RIG = l.S("RPJCC_ETAT_TRAITEMENT_RIG"); RPJCC_MOTIF_TRAITEMENT_RIG = l.S("RPJCC_MOTIF_TRAITEMENT_RIG"); RPJCC_DATE_TRAITEMENT_RIG = l.D("RPJCC_DATE_TRAITEMENT_RIG");
        }
    }
}
namespace RIG.METIER.JUDICIAIRE
{
    using RIG.SQL;
    public sealed class Salle { public DBString R_SECTION_SALLE_AUDIENCE, R_CHAMBRE_SALLE_AUDIENCE; }
    public sealed class AppelAffaire { public DBInt APPAF_ID_ADNC; public DBString APPAF_HEURE_APPEL; }
    public sealed class Instance
    {
        public DBString INSTN_NUM_ROLE;
        public string NumeroRole => INSTN_NUM_ROLE.Valeur;
        public ReadOnlyCollection<AppelAffaire> ListeAppelAffaire;
        public static Instance GetInstance(int id, string greffe) => Depuis("SELECT * FROM INSTANCE WHERE INSTN_ID_INSTN = @p", id);
        internal static Instance Depuis(string sql, object p)
        {
            var l = Ligne.Lire(sql, p).FirstOrDefault();
            return l == null ? null : new Instance
            {
                INSTN_NUM_ROLE = l.S("INSTN_NUM_ROLE"),
                ListeAppelAffaire = Ligne.Lire("SELECT * FROM APPEL_AFFAIRE WHERE APPAF_ID_INSTN = @p ORDER BY APPAF_NUM_ORDRE", l.I("INSTN_ID_INSTN").Valeur)
                    .Select(a => new AppelAffaire { APPAF_ID_ADNC = a.I("APPAF_ID_ADNC"), APPAF_HEURE_APPEL = a.S("APPAF_HEURE_APPEL") }).ToList().AsReadOnly(),
            };
        }
    }
    public sealed class AudienceCabinet
    {
        public DBInt AUDNC_ID_ADNC_AUDIENCE_CABINET;
        public DBDateTime AUDNC_DATE;
        public DBString AUDNC_HEURE, AUDNC_CHAMBRE, AUDNC_CODE_CABINET, AUDNC_SECTION;
        public DBBool AUDNC_AUDIENCE;
        public Salle section = null, chambre = null;
        public static AudienceCabinet GetAudienceCabinet(int id, string greffe)
            => Ligne.Lire("SELECT * FROM AUDIENCE_CABINET WHERE AUDNC_ID_ADNC = @p", id).Select(l => new AudienceCabinet
            {
                AUDNC_ID_ADNC_AUDIENCE_CABINET = l.I("AUDNC_ID_ADNC"), AUDNC_DATE = l.D("AUDNC_DATE"), AUDNC_HEURE = l.S("AUDNC_HEURE"), AUDNC_CHAMBRE = l.S("AUDNC_CHAMBRE"),
                AUDNC_CODE_CABINET = l.S("AUDNC_CODE_CABINET"), AUDNC_SECTION = l.S("AUDNC_SECTION"), AUDNC_AUDIENCE = l.B("AUDNC_AUDIENCE"),
            }).FirstOrDefault();
    }
}
internal static class Programme
{
    private static int Main(string[] a)
    {
        RIG.SQL.Ligne.Connexion = a[0];
        foreach (var texte in File.ReadAllLines(a[4]))
        {
            var c = texte.Split(';');
            var id = int.Parse(c[1]);
            var le = DateTime.Parse(c[3], CultureInfo.InvariantCulture);
            RIG.SQL.Ligne L(string table, string cle) => RIG.SQL.Ligne.Lire("SELECT * FROM " + table + " WHERE " + cle + " = @p", id).Single();
            using (var ms = new MemoryStream())
            {
                try
                {
                    switch (c[0])
                    {
                        case "DEMAT_RPJC_ENR":
                            RIG.EDI.RPJCEnr.RPJCEnrXmlSortant.CreateEdiXmlDocument("rpjc_reponse_enrolement.xsd", new RIG.METIER.DematRPJCEnr(L("DEMAT_RPJC_ENR", "RPJCE_ID_RPJCE")), "V2007.01", a[2], a[3], le, "", "3801", c[2]).Save(ms); break;
                        case "DEMAT_RPJC_INS":
                            RIG.EDI.RPJCIns.RPJCInsXmlSortant.CreateEdiXmlDocument("rpjc_reponse_inscription.xsd", new RIG.METIER.DematRPJCIns(L("DEMAT_RPJC_INS", "RPJCI_ID_RPJCI")), "V2007.01", a[2], a[3], le, "", "3801", c[2]).Save(ms); break;
                        case "DEMAT_RPJC_REN":
                            RIG.EDI.RPJCRen.RPJCRenXmlSortant.CreateEdiXmlDocument("rpjc_reponse_renvoi.xsd", new RIG.METIER.DematRPJCRen(L("DEMAT_RPJC_REN", "RPJCR_ID_RPJCR")), "V2007.01", a[2], a[3], le, "", "3801", c[2]).Save(ms); break;
                        default:
                            RIG.EDI.RPJCTrCnc.RPJCTrCncXmlSortant.CreateEdiXmlDocument("rpjc_accuse_integration_conclusions.xsd", new RIG.METIER.DematRPJCTrCnc(L("DEMAT_RPJC_TRCNC", "RPJCC_ID_RPJCC")), "V2011.02", a[2], a[3], le, "", "3801").Save(ms); break;
                    }
                    File.WriteAllBytes(Path.Combine(a[1], c[0] + "-" + c[1] + ".xml"), ms.ToArray());
                }
                catch (Exception e) when (e.GetType().Name == "MetierException") { File.WriteAllText(Path.Combine(a[1], c[0] + "-" + c[1] + ".erreur"), e.Message); }
            }
        }
        return 0;
    }
}

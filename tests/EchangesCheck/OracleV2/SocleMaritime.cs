// Le programme et le socle d'OracleMaritime.proj : les envois d'une hypotheque maritime par le code de RIG v2.
//   OracleMaritime <cas.json> <dossier de sortie>
// cas.json : [{ "code": "HYPOTHEQUE_MARITIME|HYPO_MARITIME_MODIF|HYPO_MARITIME_RADIE", "greffe": "3801", "colonnes": { "INEDT_NUM_INSCRIPTION": ..., "actes": [...], "creanciers": [...], ... } }]
// Pour le cas n : n.flux et n.fichier (les octets), n.txt (reference, nom du fichier, type du flux, etat laisse, erreur).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using RIG.EDI;
using RIG.EDI.EdiHypothequesMaritimes;
using RIG.METIER;
using RIG.SQL;

internal static class ProgrammeMaritime
{
    private static int Main(string[] args)
    {
        try
        {
            // Le service EDI de RIG v2 tourne sur un poste francais.
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var n = 0;
            foreach (Dictionary<string, object> cas in (IEnumerable)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(args[0])))
            {
                var code = (string)cas["code"];
                var greffe = (string)cas["greffe"];
                Inscription.Courante = new Inscription(new Ligne((Dictionary<string, object>)cas["colonnes"]), greffe);
                FichierSortant.Dernier = null;
                FluxSortant.Dernier = null;
                Func<FluxSortant, bool> construire;
                if (code == "HYPOTHEQUE_MARITIME") { var e = new HypothequesMaritimesEdiSortant(code); e.ExtraireRig(greffe, 1); construire = e.ConstruireFichier; }
                else if (code == "HYPO_MARITIME_MODIF") { var e = new HypothequesMaritimesModifEdiSortant(code); e.ExtraireRig(greffe, 1); construire = e.ConstruireFichier; }
                else { var e = new HypothequesMaritimesRadieEdiSortant(code); e.ExtraireRig(greffe, 1); construire = e.ConstruireFichier; }
                var flux = FluxSortant.Dernier;
                if (flux.Octets != null) construire(flux);
                var ou = Path.Combine(args[1], (n++).ToString());
                File.WriteAllBytes(ou + ".flux", flux.Octets ?? new byte[0]);
                File.WriteAllBytes(ou + ".fichier", FichierSortant.Dernier?.Octets ?? new byte[0]);
                File.WriteAllText(ou + ".txt", string.Join("\n", flux.FLUSOR_REFERENCE.Valeur, FichierSortant.Dernier?.FICSOR_NOM_FICHIER.Valeur, flux.FLUSOR_FLUX_TYPE.Valeur, Inscription.Courante.EtatTraitement, flux.Erreur));
            }
            Console.WriteLine(n + " envois");
            return 0;
        }
        catch (Exception e) { Console.WriteLine("ECHEC du temoin V2 : " + e); return 1; }
    }
}

namespace RIG.SQL
{
    /// <summary>DBModel de la V2 : une valeur et son « null » (RigTools\SQL\DBObject.cs) ; une chaine vide est null.</summary>
    public class DB<T>
    {
        private readonly T vide;
        private T valeur;
        public DB(T vide) { this.vide = vide; valeur = vide; }
        public bool isNull { get; set; } = true;
        public T Valeur
        {
            get { return isNull ? vide : valeur; }
            set { isNull = value == null || value as string == ""; valeur = value; }
        }
        public void SetString(T v) => Valeur = v;
        public string ToSQL() => "'" + valeur + "'";
        public bool VerifieLongueurMax(bool tronque) => true;
    }
    public class DBString : DB<string> { public DBString() : base("") { } public DBString(string v) : base("") { Valeur = v; } }
    public sealed class DBInt : DB<int> { public DBInt() : base(-1) { } }
    public sealed class DBBool : DB<bool> { public DBBool() : base(false) { } }
    public sealed class DBDateTime : DB<DateTime> { public DBDateTime() : base(DateTime.MinValue) { } }
    public sealed class DBMoney : DB<decimal> { public DBMoney() : base(0) { } }     // DBObject.cs:315
    public sealed class DBFloat : DB<double> { public DBFloat() : base(-1) { } }     // DBObject.cs:374

    public class SqlRigConnection : IDisposable
    {
        public SqlRigConnection(string greffe) { }
        public void BeginTransaction(string nom) { }
        public void CommitTransaction(string nom) { }
        public void RollbackTransaction(string nom) { }
        public SqlRigDataReader select(string sql) => new SqlRigDataReader();
        public void Dispose() { }
    }
    public sealed class SqlRigConnectionReadOnly : SqlRigConnection { public SqlRigConnectionReadOnly(string greffe) : base(greffe) { } }
    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string greffe) : base(greffe) { } }
    public sealed class SqlRigDataReader : IDisposable { public bool Read() => false; public DBInt GetInt(string c) => new DBInt(); public void Dispose() { } }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog3Erreur }

    public static class Common
    {
        public static string TmpPath => Path.GetTempPath();
        public static string GetTmpPath() => AmiSystem.AmiSystem.GetTmpPathInPath(TmpPath);
        public static string GetTmpFileInPath(string extension, string dossier, string nom) => Path.Combine(dossier, nom + extension);
        public static void LogWrite(eLogLevel niveau, string classe, string methode, string message, params object[] args) => throw new InvalidOperationException(string.Format(message, args));
        public static void LogWrite(Exception ex) => throw new InvalidOperationException("journal", ex);
    }

    public sealed class RigGreffe
    {
        public static RigGreffe GetGreffe(string code) => new RigGreffe();
        public SqlRigConnection GlobalSqlRigConnection() => new SqlRigConnection("");
        public SqlRigConnection getNewSqlRigConnection() => new SqlRigConnection("");
    }
}

namespace AmiSystem
{
    /// <summary>AmiSystem\AmiSystem.cs : un dossier de travail, puis son effacement.</summary>
    public static class AmiSystem
    {
        public static string GetTmpPathInPath(string dossier) => Directory.CreateDirectory(Path.Combine(dossier, "rigv3-maritime-" + Guid.NewGuid().ToString("N"))).FullName;
        public static void DeleteDirOneLevel(string dossier) => Directory.Delete(dossier, true);
        public static bool IsUrlValide(string url) => throw new NotSupportedException();
    }

    /// <summary>Demandes par AmiString et AmiStream, jamais joues ici.</summary>
    internal static class Inutiles { public static string ConvertToString(this byte[] octets) => throw new NotSupportedException(); }
    internal sealed class AmiLog
    {
        public static readonly AmiLog LogDefault = new AmiLog();
        public static bool CanLog(string classe) => false;
        public void Write(int niveau, params object[] args) { }
    }
}

namespace RIG.METIER.TableRef
{
    public sealed class CODE_GREFFE
    {
        public DBString R_CODEGREFFE_VILLE = new DBString();
        /// <summary>La ville du greffe du debiteur est donnee avec lui.</summary>
        public static CODE_GREFFE GetCODE_GREFFE(string code, string greffe)
        {
            var d = Inscription.Courante.DebiteursEnd.FirstOrDefault(x => x.DBEND_CODE_GREFFE.Valeur == code && !x.Ville.isNull);
            return d == null ? null : new CODE_GREFFE { R_CODEGREFFE_VILLE = d.Ville };
        }
    }
}

namespace RIG.METIER
{
    /// <summary>Une ligne donnee : ses colonnes par leur nom de RIG v2.</summary>
    public sealed class Ligne
    {
        private readonly Dictionary<string, object> champs;
        public Ligne(Dictionary<string, object> champs) { this.champs = champs; }
        private object Lu(string c) => champs.TryGetValue(c, out var v) ? v : null;
        public DBString S(string c) => new DBString(Lu(c) as string);
        public DBInt I(string c) => Lu(c) is int v ? new DBInt { Valeur = v } : new DBInt();
        public DBBool B(string c) => Lu(c) is bool v ? new DBBool { Valeur = v } : new DBBool();
        // SetObj (DBObject.cs:349) reçoit un double : les trois envois gardés portent « 125244,14 », « 150000 » et « 100 », sans zéro de fin.
        public DBMoney M(string c) => Lu(c) is object v ? new DBMoney { Valeur = (decimal)Convert.ToDouble(v, CultureInfo.InvariantCulture) } : new DBMoney();
        public DBFloat F(string c) => Lu(c) is object v ? new DBFloat { Valeur = Convert.ToDouble(v, CultureInfo.InvariantCulture) } : new DBFloat();
        public DBDateTime D(string c) => Lu(c) is string v ? new DBDateTime { Valeur = DateTime.Parse(v, CultureInfo.InvariantCulture) } : new DBDateTime();
        public List<T> Liste<T>(string c, Func<Ligne, T> lire) => ((IEnumerable)Lu(c) ?? new object[0]).Cast<Dictionary<string, object>>().Select(x => lire(new Ligne(x))).ToList();
        public bool A(string c) => Lu(c) != null;
    }

    public enum eEtatTraitementInscription { Nouveau, Modifie, Radie, ModifieEtRadie, EnvoyeBlockchain }

    public sealed class Adresse { public string AdresseComplete; }
    public sealed class DomicileElu { public Adresse Adresse; }
    public sealed class QuartierMaritime { public DBString QRTMAR_QUARTIER; }
    public sealed class CodeActe { public DBString R_CODEACTEEN_VALEUR, R_CODEACTEEN_LIBELLE_ECRAN; }
    public sealed class ActeEndettement { public CodeActe CodeActe; public DBDateTime ACEND_DATE_ACTE; }
    public sealed class MentionMarginale { public DBDateTime MNMRG_DATE; public DBString MNMRG_TEXTE_MENTION; }
    public sealed class RadiationTotale { public DBDateTime RDTTL_DATE_RADIATION; }
    public sealed class CoproprieteBateau { public DBMoney COPBT_PART; }
    public sealed class ZoneNote { public DBBool ZNNT_PUBLIABLE; public DBString ZNNT_TEXTE; }

    public sealed class Bateau
    {
        public DBString BTEAU_NOM, BTEAU_NUM_ENREGISTREMENT, BTEAU_REGISTRE, BTEAU_PORT, BTEAU_DOMAINE_COMMERCE, BTEAU_NATIONALITE, BTEAU_NOM_GARDIEN;
        public DBInt BTEAU_ID_BTEAU_BATEAU = new DBInt();
        public DBFloat BTEAU_JAUGE;
        public QuartierMaritime QuartierMaritime;
    }

    public sealed class CreanceEndettement
    {
        public DBMoney CNEND_MONTANT_TOTAL;
        public DBString CNEND_MONNAIE, CNEND_TAUX_INTERET;
        public DBDateTime CNEND_DATE_EXPIRATION;
        public DBBool CNEND_ARTICLE_244, CNEND_DISPOSITIONS_PARTICULIERES;
    }

    public sealed class Creancier
    {
        public DBString CREND_CIVILITE, CREND_NOM, CREND_FORME_JURIDIQUE_UTI, CREND_NUM_SIREN, CREND_RCS_VILLE;
        public DBInt CREND_ID_CREND_CREANCIER;
        public Adresse Adresse;
        public DomicileElu DomicileElu;
    }

    public sealed class DebiteurEnd
    {
        public DBString DBEND_CIVILITE, DBEND_PATRONYME, DBEND_PRENOMS, DBEND_FORME_JURIDIQUE_UTI, DBEND_DENOMINATION, DBEND_NUM_SIREN, DBEND_CODE_GREFFE, Ville;
        public DBInt DBEND_ID_DBEND_DEBITEUR_END;
        public string CodeGreffe = "";
        public Adresse Adresse;
        public CoproprieteBateau CoproprieteBateau;
    }

    public sealed class Inscription
    {
        internal static Inscription Courante;
        public DBString INEDT_NUM_INSCRIPTION, INEDT_UUID;
        public DBInt INEDT_ID_INSCR_INSCRIPTION, INEDT_ID_INSCR_INSCRIPTION_PRE;
        public DBDateTime INEDT_DATE_INSCRIPTION, INEDT_DATE_EFFET, INEDT_DATE_PEREMPTION, INEDT_DATE_TRAITEMENT = new DBDateTime();
        public string CodeGreffe;
        public Bateau Bateau;
        public CreanceEndettement CreanceEndettement;
        public List<ActeEndettement> ActesEndettement;
        public List<MentionMarginale> MentionsMarginales;
        public List<Creancier> Creancier;
        public List<DebiteurEnd> DebiteursEnd;
        public List<ZoneNote> ZonesNotes;
        public RadiationTotale RadiationTotale;
        public eEtatTraitementInscription EtatTraitement;
        private readonly string precedente;

        internal Inscription(Ligne l, string greffe)
        {
            CodeGreffe = greffe;
            INEDT_NUM_INSCRIPTION = l.S("INEDT_NUM_INSCRIPTION"); INEDT_UUID = l.S("INEDT_UUID"); INEDT_ID_INSCR_INSCRIPTION = l.I("INEDT_ID_INSCR");
            INEDT_DATE_INSCRIPTION = l.D("INEDT_DATE_INSCRIPTION"); INEDT_DATE_EFFET = l.D("INEDT_DATE_EFFET"); INEDT_DATE_PEREMPTION = l.D("INEDT_DATE_PEREMPTION");
            precedente = l.S("PRECEDENTE").Valeur;
            INEDT_ID_INSCR_INSCRIPTION_PRE = precedente == "" ? new DBInt() : new DBInt { Valeur = 2 };
            if (l.A("BTEAU_NOM") || l.A("BTEAU_NUM_ENREGISTREMENT"))
                Bateau = new Bateau
                {
                    BTEAU_NOM = l.S("BTEAU_NOM"), BTEAU_NUM_ENREGISTREMENT = l.S("BTEAU_NUM_ENREGISTREMENT"), BTEAU_REGISTRE = l.S("BTEAU_REGISTRE"), BTEAU_PORT = l.S("BTEAU_PORT"),
                    BTEAU_DOMAINE_COMMERCE = l.S("BTEAU_DOMAINE_COMMERCE"), BTEAU_NATIONALITE = l.S("BTEAU_NATIONALITE"), BTEAU_NOM_GARDIEN = l.S("BTEAU_NOM_GARDIEN"), BTEAU_JAUGE = l.F("BTEAU_JAUGE"),
                    QuartierMaritime = l.A("QRTMAR_QUARTIER") ? new QuartierMaritime { QRTMAR_QUARTIER = l.S("QRTMAR_QUARTIER") } : null,
                };
            CreanceEndettement = new CreanceEndettement
            {
                CNEND_MONTANT_TOTAL = l.M("CNEND_MONTANT_TOTAL"), CNEND_MONNAIE = l.S("CNEND_MONNAIE"), CNEND_TAUX_INTERET = l.S("CNEND_TAUX_INTERET"), CNEND_DATE_EXPIRATION = l.D("CNEND_DATE_EXPIRATION"),
                CNEND_ARTICLE_244 = l.B("CNEND_ARTICLE_244"), CNEND_DISPOSITIONS_PARTICULIERES = l.B("CNEND_DISPOSITIONS_PARTICULIERES"),
            };
            ActesEndettement = l.Liste("actes", a => new ActeEndettement { CodeActe = new CodeActe { R_CODEACTEEN_VALEUR = a.S("code"), R_CODEACTEEN_LIBELLE_ECRAN = a.S("libelle") }, ACEND_DATE_ACTE = a.D("date") });
            MentionsMarginales = l.Liste("mentions", m => new MentionMarginale { MNMRG_DATE = m.D("date"), MNMRG_TEXTE_MENTION = m.S("texte") });
            ZonesNotes = l.Liste("notes", z => new ZoneNote { ZNNT_PUBLIABLE = z.B("publiable"), ZNNT_TEXTE = z.S("texte") });
            Creancier = l.Liste("creanciers", c => new Creancier
            {
                CREND_CIVILITE = c.S("CREND_CIVILITE"), CREND_NOM = c.S("CREND_NOM"), CREND_FORME_JURIDIQUE_UTI = c.S("CREND_FORME_JURIDIQUE_UTI"), CREND_NUM_SIREN = c.S("CREND_NUM_SIREN"), CREND_RCS_VILLE = c.S("CREND_RCS_VILLE"),
                CREND_ID_CREND_CREANCIER = c.I("id"), Adresse = new Adresse { AdresseComplete = c.S("adresse").Valeur },
                DomicileElu = c.A("domicile") ? new DomicileElu { Adresse = new Adresse { AdresseComplete = c.S("domicile").Valeur } } : null,
            });
            DebiteursEnd = l.Liste("debiteurs", d => new DebiteurEnd
            {
                DBEND_CIVILITE = d.S("DBEND_CIVILITE"), DBEND_PATRONYME = d.S("DBEND_PATRONYME"), DBEND_PRENOMS = d.S("DBEND_PRENOMS"), DBEND_FORME_JURIDIQUE_UTI = d.S("DBEND_FORME_JURIDIQUE_UTI"),
                DBEND_DENOMINATION = d.S("DBEND_DENOMINATION"), DBEND_NUM_SIREN = d.S("DBEND_NUM_SIREN"), DBEND_CODE_GREFFE = d.S("DBEND_CODE_GREFFE"), Ville = d.S("ville"),
                DBEND_ID_DBEND_DEBITEUR_END = d.I("id"), Adresse = new Adresse { AdresseComplete = d.S("adresse").Valeur }, CoproprieteBateau = d.A("part") ? new CoproprieteBateau { COPBT_PART = d.M("part") } : null,
            });
            RadiationTotale = l.A("RDTTL_DATE_RADIATION") ? new RadiationTotale { RDTTL_DATE_RADIATION = l.D("RDTTL_DATE_RADIATION") } : null;
            EtatTraitement = (eEtatTraitementInscription)Enum.Parse(typeof(eEtatTraitementInscription), l.S("INEDT_ETAT_TRAITEMENT").Valeur);
        }

        private Inscription(string numero) { INEDT_NUM_INSCRIPTION = new DBString(numero); }
        public static Inscription GetInscription(int id, string greffe) => id == 2 ? new Inscription(Courante.precedente) : Courante;
        public void Sauve(SqlRigConnection cnx) { }
    }
}

namespace RIG.EDI
{
    using RIG.TOOLS;

    public interface IEdiSortantExtractionRig { }
    public interface IEdiSortantConstructionFichierMonoFlux { }
    public interface IEdiSortantDataRig { }
    public enum FluxSortantEtat { ExtractionSucces = 1, IntegrationSucces = 2 }
    public enum FichierSortantEtat { ConstructionSucces = 1, EnvoiCftSucces = 3 }
    public enum FichierType { TXT = 3 }

    public abstract class EdiSortant
    {
        protected string _codeGreffe = "EDI", CodeGreffe = "EDI";
        public DBString EDISOR_CODE_EDI;
        public List<string> GreffesActifs => new List<string>();
        protected EdiSortant(string code) { EDISOR_CODE_EDI = new DBString(code); }
        public List<FluxSortant> FluxAConcatener() => new List<FluxSortant>();
        public abstract bool EnvoyerFichier(FichierSortant ficsor);
        protected string ExtraireDataRigToFile(int id, string greffe, Inscription i) => "";
    }

    public sealed class FluxSortant
    {
        internal static FluxSortant Dernier;
        internal byte[] Octets;
        internal string Erreur = "";
        public DBString FLUSOR_FLUX_TYPE = new DBString(), FLUSOR_CODE_GREFFE = new DBString(), FLUSOR_REFERENCE = new DBString(), FLUSOR_ERREUR = new DBString();
        public DBInt FLUSOR_ETAT = new DBInt(), FLUSOR_RIG_ID = new DBInt(), FLUSOR_ID_FICSOR = new DBInt();
        public DBDateTime FLUSOR_DATE_FICHIER = new DBDateTime();
        public static FluxSortant CreateFluxSortant(string code, string greffe, int id) { var f = new FluxSortant(); f.FLUSOR_RIG_ID.Valeur = id; return Dernier = f; }
        public void Sauve(SqlRigConnection cnx) { }
        public void SetErreurExtraction(string classe, string methode, string message, params object[] args) => Erreur = args.Length == 0 ? message : string.Format(message, args);
        public void SetErreurIntegration(string classe, string methode, string message, params object[] args) => SetErreurExtraction(classe, methode, message, args);
        public bool FLUSOR_FLUXSetFile(string fichier, SqlRigConnection cnx) { Octets = File.ReadAllBytes(fichier); return true; }
        public bool FLUSOR_FLUXSetFile(MemoryStream ms, SqlRigConnection cnx) { Octets = ms.ToArray(); return true; }
        public bool FLUSOR_FLUXGetFile(string fichier, SqlRigConnection cnx) { File.WriteAllBytes(fichier, Octets); return true; }
        public bool FLUSOR_FLUXGetFile(MemoryStream ms, SqlRigConnection cnx) { ms.Write(Octets, 0, Octets.Length); return true; }
    }

    public sealed class FichierSortant
    {
        internal static FichierSortant Dernier;
        internal byte[] Octets;
        public DBString FICSOR_FICHIER_TYPE = new DBString(), FICSOR_NOM_FICHIER = new DBString(), FICSOR_ERREUR = new DBString(), FICSOR_IDT_CFT = new DBString(), FICSOR_IDF_CFT = new DBString(), FICSOR_FICHIER_XMLT_NOM = new DBString();
        public DBInt FICSOR_ETAT = new DBInt(), FICSOR_ID_FICSOR_FICHIER_SORTANT = new DBInt();
        public DBDateTime FICSOR_DATE_ENVOI = new DBDateTime(), FICSOR_DATE_ENVOI_CFT = new DBDateTime();
        public List<FluxSortant> FluxSortants = new List<FluxSortant>();
        public static FichierSortant CreateFichierSortant(string code) => Dernier = new FichierSortant();
        public void Sauve(SqlRigConnection cnx) { }
        public void SetErreurEnvoi(string classe, string methode, string message) { }
        public bool FICSOR_FICHIERSetFile(string fichier, SqlRigConnection cnx) { Octets = File.ReadAllBytes(fichier); return true; }
        public bool FICSOR_FICHIERGetFile(string fichier, SqlRigConnection cnx) => false;
        public void FICSOR_FICHIER_XMLTSetFile(string fichier) { }
    }
}

namespace RigServiceWeb.Hypotheques
{
    internal static class RigParametreHypothequesMaritimes { public static string GetUrlMortGage() => ""; }

    /// <summary>L'appel au portail n'est jamais fait par ce temoin.</summary>
    public static partial class HypothequesMaritimes
    {
        public enum eErrorStatut { NONE }
        public static bool CreateHypothequeMaritimeWithCtrlExistence(string g, string n, string data, out ReponseCreateMaritimeMortgage r, out eErrorStatut s, out string m) => throw new NotSupportedException();
        public static bool ModifyHypothequeMaritime(string g, string u, string data, out ReponseUpdateMaritimeMortgage r, out eErrorStatut s, out string m) => throw new NotSupportedException();
        public static bool RadieHypothequeMaritime(string g, string u, string data, out ReponseUpdateMaritimeMortgage r, out eErrorStatut s, out string m) => throw new NotSupportedException();
    }
}

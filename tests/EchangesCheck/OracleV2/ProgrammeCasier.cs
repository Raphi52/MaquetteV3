// Appel : OracleCasier <entree> <sortie>. L'entree decrit la base d'un greffe et les flux recus, une ligne par objet, champs separes par des tabulations :
//   C id motif sexe lieu arrondissement departement pays guid action | A action inscription(1/0) passage dossier gestion processus | P passage liasse liaison ancienneLiaison actionDuPassage
//   D demande action processus etat | E etat libelle | F flux casier date reference xml(base64) | X casier (Word echoue pour lui)
//   S flux casier xml(base64) et T fichier : TraiterFichier d'abord, sur ces flux envoyes ; L code libelle : LIBELLE_ERREUR.
// La sortie : ce que RIG v2 a ECRIT (les transactions annulees ne comptent pas).
//   casier id etat retour codes libelleRejet guid | flux id casier etat reference erreur pieces | annexe passage libelle guid pages | document guid base index sections | fichier etat erreur
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

/// <summary>Ce qui est vraiment ecrit : une ecriture faite dans une transaction n'existe qu'a son commit.</summary>
internal static class Base
{
    public static readonly Dictionary<string, string> Ecrit = new Dictionary<string, string>();
    public static readonly List<string> Ordre = new List<string>();
    public static void Poser(string cle, string valeur) { if (!Ecrit.ContainsKey(cle)) Ordre.Add(cle); Ecrit[cle] = valeur; }
    public static int Suivant = 1;
}

namespace RIG.SQL
{
    public interface ISqlBase { }
    public class DBModel<T>
    {
        private T valeur; private bool nul = true;
        public DBModel() { }
        public DBModel(T v) { Valeur = v; }
        public virtual T Valeur { get => nul ? Defaut : valeur; set { valeur = value; nul = value == null; } }
        protected virtual T Defaut => default(T);
        public bool isNull { get => nul; set { if (value) { nul = true; valeur = default(T); } } }
        public string ToSQL() => "'" + valeur + "'";
    }
    public class DBString : DBModel<string>
    {
        private readonly int longueur;
        public DBString() { }
        public DBString(string v, int max = 0) : base(v) { longueur = max; }
        // DBString.Valeur : un texte vide est nul (RigTools\SQL\DBObject.cs).
        public override string Valeur { get => base.Valeur; set { if (string.IsNullOrEmpty(value)) isNull = true; else base.Valeur = value; } }
        protected override string Defaut => "";
        public bool VerifieLongueurMax(bool couper) { if (longueur > 0 && Valeur.Length > longueur) Valeur = Valeur.Substring(0, longueur); return true; }
    }
    public class DBInt : DBModel<int> { public DBInt() { } public DBInt(int v) : base(v) { } }
    public class DBBool : DBModel<bool> { }
    public class DBDateTime : DBModel<DateTime> { public DBDateTime() { } public DBDateTime(DateTime v) : base(v) { } }
    public class SqlRigDataReader : IDisposable
    {
        private readonly string libelle; private bool lu;
        public SqlRigDataReader(string l) { libelle = l; }
        public bool Read() { var r = !lu && libelle != null; lu = true; return r; }
        public string GetStringValeur(string c) => libelle;
        public void Dispose() { }
    }
    public class SqlRigConnection : IDisposable
    {
        private readonly List<(string Nom, List<Action> Ecritures)> transactions = new List<(string, List<Action>)>();
        public void BeginTransaction(string nom) => transactions.Add((nom, new List<Action>()));
        public void CommitTransaction(string nom)
        {
            var t = transactions[transactions.Count - 1];
            transactions.RemoveAt(transactions.Count - 1);
            if (transactions.Count > 0) transactions[transactions.Count - 1].Ecritures.AddRange(t.Ecritures); else foreach (var e in t.Ecritures) e();
        }
        public void RollbackTransaction(string nom)
        {
            var i = transactions.FindLastIndex(t => t.Nom == nom);
            if (i >= 0) transactions.RemoveRange(i, transactions.Count - i);
        }
        public void Ecrire(Action e) { if (transactions.Count > 0) transactions[transactions.Count - 1].Ecritures.Add(e); else e(); }
        // GetLibelleErreur : LIBELLE_ERREUR de la base EDI, donnee en entree.
        public SqlRigDataReader select(string sql) { var code = sql.Split('\'')[1]; return new SqlRigDataReader(Jeu.Libelles.TryGetValue(code, out var l) ? l : null); }
        public void Dispose() { }
    }
    public class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string greffe) { } }
    public static class SqlBase { public static string MakeClauseIn(string c, IEnumerable<int> v) => ""; }
}

namespace RIG.TOOLS
{
    public class RigGreffe
    {
        private static readonly SQL.SqlRigConnection Edi = new SQL.SqlRigConnection();
        public static RigGreffe GetGreffe(string code) => new RigGreffe();
        public SQL.SqlRigConnection GlobalSqlRigConnection() => Edi;
        public void SendMail(params object[] p) { }
        public string GetMaquetteLot1(string nom) => Path.Combine(Path.GetTempPath(), nom);
    }
    public static class RigFileSystem { public static void mkdir(string d) => Directory.CreateDirectory(d); }
    public static class RIGVIDIGED { public enum eBaseVidiged { FORMALITE } }
}

namespace RIG
{
    public enum eLogLevel { eLog1Trace, eLog2Info, eLog3Erreur, eLog4Program, eLog9Crash }
    public static class Common
    {
        public static string CodeGreffeEdi = "EDI", CodeGreffeRig = "3801";
        public static void LogWrite(Exception e) { Console.Error.WriteLine(e.Message); }
        public static void LogWrite(eLogLevel n, string a, string b, string format, params object[] p) { if (Environment.GetEnvironmentVariable("ORACLE_JOURNAL") == "1") Console.Error.WriteLine(p.Length == 0 ? format : string.Format(format, p)); }
    }
}

namespace RIG.FUSIONLOT1
{
    // Les champs que la fusion recoit : leur nom et leur valeur, une operation par casier.
    public class ProcessusEdition
    {
        public static string Derniere = "";
        private readonly List<ProcEtap> etapes = new List<ProcEtap>();
        public ProcEtap addEtape(string n) { var e = new ProcEtap(); etapes.Add(e); return e; }
        public bool GenererDocumentLot1(string greffe, string a, string b, string maquette, string sortie, DateTime date)
        {
            var sections = etapes.SelectMany(e => e.Occs).SelectMany(o => o.Operations).SelectMany(o => o.Occs).Where(o => o.Champs.Count > 0).ToList();
            foreach (var s in sections) if (Jeu.Rates.Contains(s.Champs.First(c => c.Nom == "Référence casier").Valeur.Split('-')[1])) return false;
            File.WriteAllText(sortie, date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + "¤" + string.Join("¤", sections.Select(s => string.Join("|", s.Champs.Where(c => c.Nom != "").Select(c => c.Nom + "=" + c.Valeur)))));
            return true;
        }
    }
    public class ProcEtap { public List<ProcEtapOcc> Occs = new List<ProcEtapOcc>(); public ProcEtapOcc addEtapeOcc(string n) { var o = new ProcEtapOcc(); Occs.Add(o); return o; } }
    public class ProcEtapOcc { public List<ProcOpe> Operations = new List<ProcOpe>(); public ProcOpe addOperation(string n) { var o = new ProcOpe(); Operations.Add(o); return o; } }
    public class ProcOpe { public List<ProcOpeOcc> Occs = new List<ProcOpeOcc>(); public ProcOpeOcc addOperationOcc(string n) { var o = new ProcOpeOcc(); Occs.Add(o); return o; } }
    public class ProcOpeOcc { public List<(string Nom, string Valeur)> Champs = new List<(string, string)>(); public ProcUlt addUlt(string n) => new ProcUlt { Occ = this }; }
    public class ProcUlt { public ProcOpeOcc Occ; public void addUltOccFromMemory(string nom, string valeur) => Occ.Champs.Add((nom, valeur)); }
}

namespace RIG.SERVICE
{
    // Word et Aspose : le document garde le texte de la fusion.
    public class RigMessageWord { public string De, Vers; public static RigMessageWord SendDemandePassageEnDOC(string g, string htm, string doc) => new RigMessageWord { De = htm, Vers = doc }; }
}
namespace RIG
{
    public static class RigMessageQueue { public class WordMessage { private SERVICE.RigMessageWord m; public static WordMessage CreateWordMessage(SERVICE.RigMessageWord m) => new WordMessage { m = m }; public bool Wait(int s) { File.Copy(m.De, m.Vers, true); return true; } } }
}
namespace RIG.DOCUMENT
{
    public class Document
    {
        private string chemin;
        public static Document getDocument(string chemin, string greffe = null) => new Document { chemin = chemin };
        public bool toPDFLocal(string pdf) { File.Copy(chemin, pdf, true); return true; }
        public int NbPages => File.ReadAllText(chemin).Split('¤').Length - 1;
    }
}

namespace AmiSystem
{
    public static class AmiSystem
    {
        public static string GetTmpFileUNC(string ext) => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ext);
        public static string ChangeExtension(string f, string ext) => Path.ChangeExtension(f, ext);
    }
    public static class AmiMD5 { public static string ComputeMD5Checksum(string f) => ""; }
    public static class AmiEnvironment { public static string UserName => "amiservice"; }
    // AmiString.NoAccentPourCompareSql, pour les seules clefs des references : des lettres sans accent, compares sans la casse.
    public static class AmiString { public static string NoAccentPourCompareSql(string t, bool a, bool b, bool c) => t.ToLowerInvariant(); }
    public static class Conversions { public static bool ToBool(this string s, bool defaut = false) => s == "1"; public static int ToInt32(this string s) => int.TryParse(s, out var i) ? i : 0; }
    public class Fichier { [Flags] public enum FichierType { eFileMaquette = 1, eFileImage = 2, eFileAll = 4 } public string NomFichier; public bool isMaquette() => false; public string NewPath(string r, string e) => r; public void Copie(string r) { } }
    public class ListeFichiers { public List<Fichier> Fichiers = new List<Fichier>(); public void AddFichiers(string r, string m, Fichier.FichierType t) { } }
}

namespace RIG.METIER
{
    using RIG.SQL;
    public enum CasierJudiciaireEtat { AEnvoyerParLaPoste = 0, AEnvoyer = 1, AVerifierGreffe = 2, ACommuniquerJuge = 3, ConsulterParquet = 4, EnCours = 5, Neant = 8 }
    public class CasierJudiciaire
    {
        public const string Select = "*";
        public DBInt CSRJD_ID_CSRJD_CASIER_JUDICIAIRE = new DBInt();
        public DBString CSRJD_ETAT_CJN = new DBString(), CSRJD_CODE_REJET = new DBString(), CSRJD_LIBELLE_REJET = new DBString(null, 500), CSRJD_SEXE = new DBString(), CSRJD_LIEU_NAISSANCE = new DBString(), CSRJD_ARROND_NAISSANCE = new DBString(),
            CSRJD_DEPARTEMENT_NAISS = new DBString(), CSRJD_PAYS = new DBString(), CSRJD_GUID_REPONSE_B2 = new DBString();
        public DBDateTime CSRJD_RETOUR_CJN = new DBDateTime(), CSRJD_DATE_RECEP_REJET = new DBDateTime();
        public string CodeGreffe => "3801";
        public ActionRcs Action { get; set; }
        public static CasierJudiciaire GetCasierJudiciaire(int id, string greffe) => Jeu.Casiers.TryGetValue(id, out var c) ? c : null;
        public static List<T> GetListe<T>(string sql, string greffe, object o, bool b) => new List<T>();
        public void Sauve(SqlRigConnection cnx)
        {
            var ligne = string.Join("\t", "casier", CSRJD_ID_CSRJD_CASIER_JUDICIAIRE.Valeur, CSRJD_ETAT_CJN.Valeur, CSRJD_RETOUR_CJN.Valeur.ToString("s"), CSRJD_CODE_REJET.Valeur, CSRJD_LIBELLE_REJET.Valeur, CSRJD_GUID_REPONSE_B2.Valeur);
            if (cnx == null) Base.Poser("c" + CSRJD_ID_CSRJD_CASIER_JUDICIAIRE.Valeur, ligne); else cnx.Ecrire(() => Base.Poser("c" + CSRJD_ID_CSRJD_CASIER_JUDICIAIRE.Valeur, ligne));
        }
    }
    public class DossierRCS { public DBString DSSRC_NUM_GESTION = new DBString(); public DBInt DSSRC_ID_DSRCS_DOSSIER_RCS = new DBInt(); }
    public class InscriptionRCS { public DBDateTime INSRC_DATE_FORMALITE = new DBDateTime(new DateTime(2026, 1, 2)); public DBString INSRC_NUM_CHRONO = new DBString("1"); }
    public class ActionRcs
    {
        public DBInt ACTRC_ID_DSRCS = new DBInt(); public DBString ACTRC_CODE_PROSS = new DBString();
        public DossierRCS Dossier; public InscriptionRCS InscriptionRcs; public PassageCfe PassageCfe; public List<Demande> Demandes = new List<Demande>();
    }
    public class Demande
    {
        // Demande.eEtatDemande : la lettre de l'etat (RigMetier\Demande\Demande.cs).
        public enum eEtatDemande { Refusee = 'O', Terminee = 'T', Supprimee = 'X' }
        public DBString DMND_CODE_PROSS = new DBString(), DMND_ETAT_DEMANDE = new DBString(); public string CodeGreffe => "3801";
        public bool EtatDemandeIs(eEtatDemande e) => DMND_ETAT_DEMANDE.Valeur == ((char)e).ToString();
    }
    public class EtatDemandeREF { public DBString R_ETATDEMAND_LIBELLE_ECRAN; public static EtatDemandeREF GetEtatDemande(string v, string g) => Jeu.Etats.TryGetValue(v, out var l) ? new EtatDemandeREF { R_ETATDEMAND_LIBELLE_ECRAN = new DBString(l) } : null; }
    public class PassageCfe
    {
        public DBInt PSSGC_ID_PSSCF_PASSAGE_CFE = new DBInt(); public DBString PSSGC_TYPE_LIASSE_CFE = new DBString(), PSSGC_NUM_LIAISON = new DBString(), PSSGC_NUM_LIAISON_OLD = new DBString();
        public string CodeGreffe => "3801"; public ActionRcs ActionRCS;
    }
    public class PassageCfeGedAnnexes
    {
        private static readonly Dictionary<string, PassageCfeGedAnnexes> Toutes = new Dictionary<string, PassageCfeGedAnnexes>();
        private readonly int rang = Base.Suivant++;
        public DBInt PSSDT_ID_PSSCF = new DBInt(), PSSDT_VIDI_TAILLE_DOC = new DBInt(), PSSDT_VIDI_NB_PAGE = new DBInt();
        public DBString PSSDT_LIBELLE_PIECE = new DBString(), PSSDT_NOM_UTILISATEUR_CREATION = new DBString(), PSSDT_VIDI_SOURCE = new DBString(), PSSDT_VIDI_GUID = new DBString(), PSSDT_VIDI_EXTENTION = new DBString();
        public DBBool PSSDT_IS_DEMAT = new DBBool(); public DBDateTime PSSDT_DATE_CREATION = new DBDateTime(), PSSDT_DATE_PIECE = new DBDateTime(), PSSDT_VIDI_DATE_ARCHIVAGE = new DBDateTime();
        public static PassageCfeGedAnnexes CreatePassageCfeGedAnnexes(string g) => new PassageCfeGedAnnexes();
        public static PassageCfeGedAnnexes GetPassageCfeGedAnnexesByGUIDVidiged(string guid, string g) => Toutes.TryGetValue(guid, out var a) ? a : null;
        public void Sauve(SqlRigConnection cnx)
        {
            var guid = PSSDT_VIDI_GUID.Valeur;
            var ligne = string.Join("\t", "annexe", PSSDT_ID_PSSCF.Valeur, PSSDT_LIBELLE_PIECE.Valeur, guid, PSSDT_VIDI_NB_PAGE.Valeur, PSSDT_VIDI_SOURCE.Valeur, PSSDT_VIDI_EXTENTION.Valeur, PSSDT_IS_DEMAT.Valeur ? 1 : 0);
            cnx.Ecrire(() => { Toutes[guid] = this; Base.Poser("a" + rang, ligne); });
        }
    }
}
namespace RIG.METIER.TableRef { public class TYPE_LIASSE_CFE { public SQL.DBString R_TYPELIASSE_LIBELLE_ECRAN = new SQL.DBString(); public static TYPE_LIASSE_CFE GetTYPE_LIASSE_CFE(string v, string g) => null; } }

namespace RIG.EDI
{
    using RIG.SQL;
    public enum FichierEntrantEtat { Annule = 0, ReceptionSucces = 1, TraitementSucces = 2, ReceptionErreur = 6, TraitementErreur = 7 }
    public enum FluxEntrantEtat { Annule = 0, ExtractionSucces = 1, IntegrationSucces = 2, IntegrationErreur = 7 }
    public enum FichierType { PDF, XML, TXT }
    public interface IEdiEntrantTraitementFichier { }
    public interface IEdiEntrantIntegrationRig { }
    public interface IEdiEntrantRedeposerDocuments { }
    public class EdiEntrant : ISqlBase
    {
        protected string _codeGreffe = "EDI"; public DBString EDIENT_CODE_EDI = new DBString("CASIER_JUD"); public List<string> GreffesActifs = new List<string> { "3801" };
        public EdiEntrant(string code) { }
        public EdiEntrant(SqlRigDataReader dr, ISqlBase parent) { }
        // EdiEntrant.FluxAIntegrer : les flux « extraits », par date de creation, dont les objets sont relus a chaque passage.
        public List<FluxEntrant> FluxAIntegrer(string greffe) => Jeu.Flux.Where(f => f.EtatEcrit == (int)FluxEntrantEtat.ExtractionSucces).OrderBy(f => f.FLUENT_DATE_CREATION.Valeur).ThenBy(f => f.FLUENT_ID_FLUENT_FLUX_ENTRANT.Valeur).ToList();
    }
    public class FichierEntrant
    {
        public byte[] Contenu; public string CodeGreffe => "EDI";
        public DBInt FICENT_ID_FICENT_FICHIER_ENTRANT = new DBInt(1), FICENT_ETAT = new DBInt(1); public DBString FICENT_NOM_FICHIER = new DBString("retour"), FICENT_ERREUR = new DBString(); public DBDateTime FICENT_DATE_TRAITEMENT = new DBDateTime();
        public bool FICENT_FICHIERGetFile(Stream s, SqlRigConnection c) { s.Write(Contenu, 0, Contenu.Length); return true; }
        public void SetErreurTraitement(string a, string b, string format, params object[] p) { FICENT_ETAT.Valeur = (int)FichierEntrantEtat.TraitementErreur; FICENT_ERREUR.Valeur = string.Format(format, p); }
        public FluxEntrant AddFluxEntrant(string greffe, FichierType t)
        {
            var f = new FluxEntrant(); f.FLUENT_ID_FLUENT_FLUX_ENTRANT.Valeur = Jeu.Flux.Count + 1; f.FLUENT_CODE_GREFFE.Valeur = greffe; f.FLUENT_ETAT.Valeur = 1; f.FLUENT_DATE_CREATION.Valeur = DateTime.Now; Jeu.Flux.Add(f); return f;
        }
        public void Sauve(SqlRigConnection c) => c.Ecrire(() => Base.Poser("f", string.Join("\t", "fichier", FICENT_ETAT.Valeur, FICENT_ERREUR.Valeur)));
    }
    public class FichierSortant { public static FichierSortant GetFichierSortant(int id) => null; public void SetErreurConstruction(params object[] p) { } public void Sauve(SqlRigConnection c) { } }
    public class FluxSortant
    {
        public byte[] Flux; public DBInt FLUSOR_ID_FLUSOR_FLUX_SORTANT = new DBInt(), FLUSOR_RIG_ID = new DBInt(), FLUSOR_ID_FLUENT = new DBInt(); public DBString FLUSOR_CODE_GREFFE = new DBString("3801");
        public static FluxSortant GetFluxSortant(int id) => Jeu.Envoyes.TryGetValue(id, out var f) ? f : null;
        public bool FLUSOR_FLUXGetFile(Stream s, SqlRigConnection c) { s.Write(Flux, 0, Flux.Length); return true; }
        public void Sauve(SqlRigConnection c) { }
    }
    public class PieceJointeEntrant
    {
        public DBInt PIJOEN_ID_PIJOEN_PIECE_JOINTE_ENTRANT = new DBInt(), PIJOEN_ID_FLUENT = new DBInt(); public DBString PIJOEN_REFERENCE = new DBString(); public string Nom, Contenu; public FluxEntrant Flux;
        public int Delete(SqlRigConnection c) { c.Ecrire(() => Flux.PiecesEcrites.Remove(this)); return 1; }
        public void Sauve(SqlRigConnection c) { PIJOEN_ID_PIJOEN_PIECE_JOINTE_ENTRANT.Valeur = Base.Suivant++; }
        public bool PIJOEN_PIECE_JOINTESetFile(string f, SqlRigConnection c) { Contenu = File.ReadAllText(f); c.Ecrire(() => Flux.PiecesEcrites.Add(this)); return true; }
    }
    public class FluxEntrant
    {
        public const string Select = "*";
        public byte[] Xml; public int EtatEcrit = 1; public List<PieceJointeEntrant> PiecesEcrites = new List<PieceJointeEntrant>(), PiecesJointesEntrant = new List<PieceJointeEntrant>();
        public DBInt FLUENT_ID_FLUENT_FLUX_ENTRANT = new DBInt(), FLUENT_ID_FICENT = new DBInt(), FLUENT_ETAT = new DBInt(1), FLUENT_RIG_ID = new DBInt(), FLUENT_ID_FLUSOR = new DBInt();
        public DBString FLUENT_CODE_GREFFE = new DBString("3801"), FLUENT_REFERENCE = new DBString(null, 1024), FLUENT_ERREUR = new DBString(); public DBDateTime FLUENT_DATE_CREATION = new DBDateTime(), FLUENT_DATE_RIG = new DBDateTime();
        public static List<T> GetListe<T>(string sql, string greffe, object o, bool b) => new List<T>();
        public bool FLUENT_FLUXGetFile(Stream s, SqlRigConnection c) { s.Write(Xml, 0, Xml.Length); return true; }
        public bool FLUENT_FLUXSetFile(Stream s, SqlRigConnection c) { using (var m = new MemoryStream()) { s.CopyTo(m); Xml = m.ToArray(); } return true; }
        public void SetErreurIntegration(string a, string b, string format, params object[] p) { FLUENT_ETAT.Valeur = (int)FluxEntrantEtat.IntegrationErreur; FLUENT_ERREUR.Valeur = string.Format(format, p); }
        public PieceJointeEntrant AddPieceJointe(string nom, FichierType t) { var p = new PieceJointeEntrant { Nom = nom, Flux = this }; PiecesJointesEntrant.Add(p); return p; }
        public string SetFichierVidiged(TOOLS.RIGVIDIGED.eBaseVidiged b, string fichier, string nom, string repertoire, AmiSystem.ListeParametre index)
        {
            var guid = new Guid(Base.Suivant++, 0, 0, new byte[8]).ToString();
            Base.Poser("d" + guid, string.Join("\t", "document", guid, b, nom, index.GetParametre("PSSGC_ID_PSSCF"), index.GetParametre("NumLiaison"), index.GetParametre("NbPage"), File.ReadAllText(fichier)));
            return guid;
        }
        public void Sauve(SqlRigConnection cnx)
        {
            var (id, etat, reference, erreur) = (FLUENT_ID_FLUENT_FLUX_ENTRANT.Valeur, FLUENT_ETAT.Valeur, FLUENT_REFERENCE.Valeur, FLUENT_ERREUR.Valeur);
            Action ecrire = () => { EtatEcrit = etat; ReferenceEcrite = reference; ErreurEcrite = erreur; };
            if (cnx == null) ecrire(); else cnx.Ecrire(ecrire);
        }
        public string ReferenceEcrite, ErreurEcrite = "";
    }
}

internal static class Jeu
{
    public static readonly Dictionary<int, RIG.METIER.CasierJudiciaire> Casiers = new Dictionary<int, RIG.METIER.CasierJudiciaire>();
    public static readonly Dictionary<string, string> Etats = new Dictionary<string, string>(), Libelles = new Dictionary<string, string>();
    public static readonly List<RIG.EDI.FluxEntrant> Flux = new List<RIG.EDI.FluxEntrant>();
    public static readonly Dictionary<int, RIG.EDI.FluxSortant> Envoyes = new Dictionary<int, RIG.EDI.FluxSortant>();
    public static readonly HashSet<string> Rates = new HashSet<string>();

    private static void Main(string[] args)
    {
        System.Threading.Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
        var (actions, passages, actionDuPassage, actionDuCasier, passageDeLAction, fichier) = (new Dictionary<string, RIG.METIER.ActionRcs>(), new Dictionary<string, RIG.METIER.PassageCfe>(), new Dictionary<string, string>(), new Dictionary<int, string>(), new Dictionary<string, string>(), (string)null);
        foreach (var c in File.ReadAllLines(args[0], Encoding.UTF8).Select(l => l.Split('\t')))
            switch (c[0])
            {
                case "C":
                    var casier = new RIG.METIER.CasierJudiciaire();
                    casier.CSRJD_ID_CSRJD_CASIER_JUDICIAIRE.Valeur = int.Parse(c[1]);
                    (casier.CSRJD_SEXE.Valeur, casier.CSRJD_LIEU_NAISSANCE.Valeur, casier.CSRJD_ARROND_NAISSANCE.Valeur, casier.CSRJD_DEPARTEMENT_NAISS.Valeur, casier.CSRJD_PAYS.Valeur, casier.CSRJD_GUID_REPONSE_B2.Valeur) = (c[3], c[4], c[5], c[6], c[7], c[8]);
                    casier.CSRJD_ETAT_CJN.Valeur = "5";
                    Casiers[int.Parse(c[1])] = casier; actionDuCasier[int.Parse(c[1])] = c[9]; break;
                case "A":
                    var a = new RIG.METIER.ActionRcs { InscriptionRcs = c[2] == "1" ? new RIG.METIER.InscriptionRCS() : null };
                    if (c[4] != "") { a.ACTRC_ID_DSRCS.Valeur = int.Parse(c[4]); a.Dossier = new RIG.METIER.DossierRCS(); a.Dossier.DSSRC_NUM_GESTION.Valeur = c[5]; }
                    a.ACTRC_CODE_PROSS.Valeur = c[6]; actions[c[1]] = a; passageDeLAction[c[1]] = c[3]; break;
                case "P":
                    var p = new RIG.METIER.PassageCfe();
                    p.PSSGC_ID_PSSCF_PASSAGE_CFE.Valeur = int.Parse(c[1]); (p.PSSGC_TYPE_LIASSE_CFE.Valeur, p.PSSGC_NUM_LIAISON.Valeur, p.PSSGC_NUM_LIAISON_OLD.Valeur) = (c[2], c[3], c[4]);
                    passages[c[1]] = p; actionDuPassage[c[1]] = c[5]; break;
                case "D":
                    var d = new RIG.METIER.Demande(); (d.DMND_CODE_PROSS.Valeur, d.DMND_ETAT_DEMANDE.Valeur) = (c[3], c[4]);
                    if (actions.TryGetValue(c[2], out var deLAction)) deLAction.Demandes.Add(d);
                    break;
                case "E": Etats[c[1]] = c[2]; break;
                case "L": Libelles[c[1]] = c[2]; break;
                case "X": Rates.Add(c[1]); break;
                case "F":
                    var f = new RIG.EDI.FluxEntrant { Xml = Convert.FromBase64String(c[5]), ReferenceEcrite = c[4] };
                    f.FLUENT_ID_FLUENT_FLUX_ENTRANT.Valeur = int.Parse(c[1]); f.FLUENT_RIG_ID.Valeur = int.Parse(c[2]); f.FLUENT_DATE_CREATION.Valeur = DateTime.Parse(c[3], CultureInfo.InvariantCulture); f.FLUENT_REFERENCE.Valeur = c[4];
                    Flux.Add(f); break;
                case "S":
                    var s = new RIG.EDI.FluxSortant { Flux = Convert.FromBase64String(c[3]) }; s.FLUSOR_ID_FLUSOR_FLUX_SORTANT.Valeur = int.Parse(c[1]); s.FLUSOR_RIG_ID.Valeur = int.Parse(c[2]); Envoyes[int.Parse(c[1])] = s; break;
                case "T": fichier = c[1]; break;
            }
        foreach (var a in actions) if (passages.TryGetValue(passageDeLAction[a.Key], out var p)) a.Value.PassageCfe = p;
        foreach (var p in passages) if (actions.TryGetValue(actionDuPassage[p.Key], out var a)) p.Value.ActionRCS = a;
        foreach (var c in Casiers) if (actions.TryGetValue(actionDuCasier[c.Key], out var a)) c.Value.Action = a;

        var edi = new RIG.EDI.EdiCasierJudiciaire.CasierJudiciaireEdiEntrant("CASIER_JUD");
        if (fichier != null) edi.TraiterFichier(new RIG.EDI.FichierEntrant { Contenu = File.ReadAllBytes(fichier) });
        else edi.IntegrerRig("3801");
        var sortie = Base.Ordre.Select(o => Base.Ecrit[o]).ToList();
        sortie.AddRange(Flux.Select(f => string.Join("\t", "flux", f.FLUENT_ID_FLUENT_FLUX_ENTRANT.Valeur, f.FLUENT_RIG_ID.Valeur, f.EtatEcrit, f.ReferenceEcrite, f.ErreurEcrite, string.Join("¤¤", f.PiecesEcrites.Select(p => p.Nom + "/" + p.PIJOEN_REFERENCE.Valeur + "/" + p.Contenu)), fichier == null ? "" : Convert.ToBase64String(f.Xml))));
        File.WriteAllLines(args[1], sortie, new UTF8Encoding(false));
    }
}

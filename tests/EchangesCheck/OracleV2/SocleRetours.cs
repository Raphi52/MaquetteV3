// CE QUE SocleBodacc.cs N'A PAS et que demandent les retours et la Polynesie (lot 14 du plan-9ec7f16d, 23/12/2026) : BodaccEdiEntrant.cs, BodaccPFRetourEdiEntrant.cs,
// BodaccPF{Immat,ModifRad,Procedure}EdiSortant.cs, compiles tels quels par OracleRetours.proj. Toujours la seule plomberie : la lecture et l'ecriture d'une ligne, l'EDI
// entrant et ses deux tables. Les DEMANDES d'edition de la V2 (Demande.cs, LigneEdition.cs, des milliers de lignes) ne sont pas refaites : ce que le code V2 en DECIDE
// (processus, nom, numero, liens, modeles, sceau, recto verso, destinataire, adresse) est ecrit sur la sortie, une ligne « DEMANDE » et une « LIGNE » par appel.
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace RIG.TOOLS
{
    public sealed partial class RigGreffe
    {
        private static readonly Dictionary<string, RIG.SQL.SqlRigConnection> Globales = new Dictionary<string, RIG.SQL.SqlRigConnection>(StringComparer.OrdinalIgnoreCase);
        public const string CodeGreffeDevEdiGreffe = "9999";
        private readonly string code;
        private RigGreffe(string code) { this.code = code; }
        public static RigGreffe GetGreffe(string codeGreffe) => new RigGreffe(codeGreffe);
        public RIG.SQL.SqlRigConnection GlobalSqlRigConnection()
        {
            if (!Globales.TryGetValue(code, out var cn)) Globales[code] = cn = new RIG.SQL.SqlRigConnection(code);
            return cn;
        }
    }
}

namespace RIG.TOOLS.IMPRIMANTES { public enum eBac { NORMAL } }

namespace RIG
{
    /// <summary>Common est aussi appele sans « using RIG.TOOLS » (Xsd\BopfRetour.cs).</summary>
    public sealed class Common : RIG.TOOLS.Common { }
}

namespace EdiClassXSD.BrisEnfor { internal static class Vide { } }

namespace RIG.SQL
{
    public sealed class DBBool : DBModel<bool>
    {
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToBoolean(valeur); }
    }

    public sealed class DBDouble : DBModel<double>
    {
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToDouble(valeur); }
    }

    /// <summary>DBModel.SetString : la valeur donnee en texte.</summary>
    public static class ChampsV2
    {
        public static void SetString(this DBString c, string v) => c.Valeur = v;
        public static void SetString(this DBBool c, string v) => c.Valeur = v == "1";
        public static int ToInt32(this string s) => Convert.ToInt32(s);
    }
}

namespace AmiSystem
{
    public sealed partial class ListeParametre { public ListeParametre() { } }
}

namespace AmiArchives
{
    public sealed partial class AmiArchive
    {
        public List<string> FileNames { get; } = new List<string>();
        public void ExtractDirectory(string dossier)
        {
            using (var archive = ZipFile.OpenRead(fichier))
                foreach (var e in archive.Entries) { e.ExtractToFile(Path.Combine(racine, e.Name), true); FileNames.Add(e.Name); }
        }
    }
}

namespace RIG.METIER
{
    using RIG.SQL;

    public sealed partial class Bodacc
    {
        public DBString BDCCR_ETAT_BODACC { get; private set; }
        public DBString BDCCR_NUM_BORDEREAU { get; private set; }
        public DBDateTime BDCCR_DATE_ENVOI { get; private set; }
        public DBDateTime BDCCR_DATE_PUBLICITE { get; private set; }
        public DBString BDCCR_NUM_PARUTION { get; private set; }
        public DBInt BDCCR_NUMERO_ANNONCE { get; private set; }
        public DBString BDCCR_NUM_FACTURE { get; private set; }
        public DBDateTime BDCCR_DATE_FACTURE { get; private set; }
        public DBDouble BDCCR_MONTANT_FACTURE { get; private set; }
        public DBString BDCCR_DEVISE_FACTURE { get; private set; }
        public DBString BDCCR_IDENTIFIANT_REEMISSION { get; private set; }
        public DBString BDCCR_URL_ANNONCE { get; private set; }
        public DBString BDCCR_INFOG_ETAT { get; private set; }
        public DBString BDCCR_CONTROLE_QUALITE { get; private set; }
        public DBBool BDCCR_CONTROLE_QUALITE_VERIFIE { get; private set; }
        public DBString BDCCR_MOTIF_REJET_BODACC_1 { get; private set; }
        public DBString BDCCR_MOTIF_REJET_BODACC_2 { get; private set; }
        public DBString BDCCR_COMMENTAIRE { get; private set; }

        partial void Completer()
        {
            BDCCR_ETAT_BODACC = Champ("BDCCR_ETAT_BODACC", new DBString());
            BDCCR_NUM_BORDEREAU = Champ("BDCCR_NUM_BORDEREAU", new DBString());
            BDCCR_DATE_ENVOI = Champ("BDCCR_DATE_ENVOI", new DBDateTime());
            BDCCR_DATE_PUBLICITE = Champ("BDCCR_DATE_PUBLICITE", new DBDateTime());
            BDCCR_NUM_PARUTION = Champ("BDCCR_NUM_PARUTION", new DBString());
            BDCCR_NUMERO_ANNONCE = Champ("BDCCR_NUMERO_ANNONCE", new DBInt());
            BDCCR_NUM_FACTURE = Champ("BDCCR_NUM_FACTURE", new DBString());
            BDCCR_DATE_FACTURE = Champ("BDCCR_DATE_FACTURE", new DBDateTime());
            BDCCR_MONTANT_FACTURE = Champ("BDCCR_MONTANT_FACTURE", new DBDouble());
            BDCCR_DEVISE_FACTURE = Champ("BDCCR_DEVISE_FACTURE", new DBString());
            BDCCR_IDENTIFIANT_REEMISSION = Champ("BDCCR_IDENTIFIANT_REEMISSION", new DBString());
            BDCCR_URL_ANNONCE = Champ("BDCCR_URL_ANNONCE", new DBString());
            BDCCR_INFOG_ETAT = Champ("BDCCR_INFOG_ETAT", new DBString());
            BDCCR_CONTROLE_QUALITE = Champ("BDCCR_CONTROLE_QUALITE", new DBString());
            BDCCR_CONTROLE_QUALITE_VERIFIE = Champ("BDCCR_CONTROLE_QUALITE_VERIFIE", new DBBool());
            BDCCR_MOTIF_REJET_BODACC_1 = Champ("BDCCR_MOTIF_REJET_BODACC_1", new DBString());
            BDCCR_MOTIF_REJET_BODACC_2 = Champ("BDCCR_MOTIF_REJET_BODACC_2", new DBString());
            BDCCR_COMMENTAIRE = Champ("BDCCR_COMMENTAIRE", new DBString());
        }

        /// <summary>Bodacc.cs:235-249.</summary>
        public static Bodacc GetBodaccByIdentifiantClient(string identifiant, string codeGreffe)
        {
            var b = new Bodacc(codeGreffe);
            return b.Lire("SELECT TOP(1) BODACC.* FROM BODACC WHERE BDCCR_IDENTIFIANT_CLIENT = '" + identifiant.Replace("'", "''") + "'") ? b : null;
        }
    }

    public sealed partial class ActionRcs
    {
        public DBInt ACTRC_ID_NINSC { get; private set; }
        public DBInt ACTRC_ID_BDCRC { get; private set; }

        partial void Completer()
        {
            ACTRC_ID_NINSC = Champ("ACTRC_ID_NINSC", new DBInt());
            ACTRC_ID_BDCRC = Champ("ACTRC_ID_BDCRC", new DBInt());
        }

        public static ActionRcs GetActionRcs(int id, string greffe)
        {
            var a = new ActionRcs(greffe);
            return a.Lire("SELECT ACTION_RCS.* FROM ACTION_RCS WHERE ACTRC_ID_ACTRC = " + id) ? a : null;
        }

        /// <summary>ActionRcs.cs:456-466.</summary>
        public NonInscrit NonInscrit => ACTRC_ID_NINSC.isNull ? null : NonInscrit.GetNonInscrit(ACTRC_ID_NINSC.Valeur, greffe);

        /// <summary>ActionRcs.cs:538-546 : « order by DMND_ID_DMND ».</summary>
        public List<Demande> Demandes => Demande.DeLAction(ACTRC_ID_ACTRC_ACTION_RCS.Valeur, greffe);
    }

    public sealed partial class DossierRCS
    {
        public DBString DSSRC_SIREN { get; private set; }
        public DBBool DSSRC_SIREN_PROVISOIRE { get; private set; }
        private DBInt id;

        partial void Completer()
        {
            DSSRC_SIREN = Champ("DSSRC_SIREN", new DBString(9));
            DSSRC_SIREN_PROVISOIRE = Champ("DSSRC_SIREN_PROVISOIRE", new DBBool());
            id = Champ("DSSRC_ID_DSRCS", new DBInt());
        }

        /// <summary>DossierRCS.cs:1698.</summary>
        public List<Demande> Demandes => Demande.Lire("DMND_ID_DSRCS = " + id.Valeur + " order by DMND_ID_DMND", greffe, d => d.DMND_ID_DSRCS.Valeur == id.Valeur);

        /// <summary>DossierRCS.cs:599-615 et Metier.cs:324-350 : la denomination d'usage de l'inscrit PM, sinon civilite, nom d'usage (ou patronyme), prenom, ne(e).</summary>
        public string Designation
        {
            get
            {
                using (var cn = new SqlRigConnection(greffe))
                {
                    using (var dr = cn.select("SELECT INSPM_DENOMINATION_USAGE AS D FROM INSCRIT_PM WHERE INSPM_ID_DSRCS = " + id.Valeur)) if (dr.Read()) return dr["D"].ToString();
                    using (var dr = cn.select("SELECT p.*, R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT, R_CIVILITE_SEXE_MASCULIN, R_CIVILITE_SEXE_FEMININ FROM INSCRIT_PP AS p LEFT JOIN CIVILITE ON R_CIVILITE_VALEUR = INSPP_CIVILITE WHERE INSPP_ID_DSRCS = " + id.Valeur))
                    {
                        if (!dr.Read()) return "";
                        string T(string c) => dr[c].ToString();
                        var connue = T("R_CIVILITE_VALEUR") != "";
                        var abrege = !connue ? null : T("INSPP_CIVILITE") == "PM" || T("INSPP_CIVILITE") == "ND" ? "" : T("R_CIVILITE_ABREGE_EDIT");
                        var ne = T("R_CIVILITE_SEXE_MASCULIN") == "True" ? " né " : T("R_CIVILITE_SEXE_FEMININ") == "True" ? " née " : " né(e) ";
                        var usage = T("INSPP_NOM_USAGE") == "" ? T("INSPP_PATRONYME") : T("INSPP_NOM_USAGE");
                        var patro = T("INSPP_PATRONYME") == "" ? T("INSPP_NOM_USAGE") : T("INSPP_PATRONYME");
                        var prenom = T("INSPP_PRENOM_USAGE") == "" ? T("INSPP_PRENOMS_ETAT_CIVIL") : T("INSPP_PRENOM_USAGE");
                        return (abrege == null ? "" : abrege + " ") + (usage + " " + prenom + (patro != usage ? ne + patro : "")).Trim();
                    }
                }
            }
        }
    }

    public sealed partial class InscriptionRCS
    {
        public DBDateTime INSRC_DATE_FORMALITE { get; private set; }
        partial void Completer() { INSRC_DATE_FORMALITE = Champ("INSRC_DATE_FORMALITE", new DBDateTime()); }
    }

    /// <summary>NON_INSCRIT d'un greffe (RigMetier\...\NonInscrit.cs:288-293 pour sa designation).</summary>
    public sealed class NonInscrit : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "NON_INSCRIT";
        protected override string Cle => "NINSC_ID_NINSC";
        public override string CodeGreffe => greffe;
        public DBInt NINSC_ID_NINSC_NON_INSCRIT { get; }
        public DBString NINSC_NUM_NON_INSCRIT { get; }
        private readonly DBString denomination, civilite, usage, prenoms, patronyme;
        private readonly DBBool pm;
        private NonInscrit(string greffe)
        {
            this.greffe = greffe;
            NINSC_ID_NINSC_NON_INSCRIT = Champ("NINSC_ID_NINSC", new DBInt());
            NINSC_NUM_NON_INSCRIT = Champ("NINSC_NUM_NON_INSCRIT", new DBString());
            denomination = Champ("NINSC_DENOMINATION", new DBString());
            civilite = Champ("NINSC_CIVILITE", new DBString());
            usage = Champ("NINSC_NOM_USAGE", new DBString());
            prenoms = Champ("NINSC_PRENOMS", new DBString());
            patronyme = Champ("NINSC_PATRONYME", new DBString());
            pm = Champ("NINSC_PM", new DBBool());
        }
        public static NonInscrit GetNonInscrit(int id, string greffe)
        {
            var n = new NonInscrit(greffe);
            return n.Lire("SELECT NON_INSCRIT.* FROM NON_INSCRIT WHERE NINSC_ID_NINSC = " + id) ? n : null;
        }
        /// <summary>NonInscrit.cs:892 : ses demandes, par son numéro.</summary>
        public List<Demande> Demandes => Demande.Lire("DMND_NUM_INDICATIF = '" + NINSC_NUM_NON_INSCRIT.Valeur + "' AND DMND_NUM_INDICATIF like '%ni%'", greffe, d => NINSC_NUM_NON_INSCRIT.Valeur.Contains("ni") && d.DMND_NUM_INDICATIF.Valeur == NINSC_NUM_NON_INSCRIT.Valeur);
        public string Designation => pm.Valeur ? denomination.Valeur
            : civilite + " " + usage + " " + prenoms + (patronyme.Valeur != usage.Valeur ? (civilite.Valeur == "MR" ? " né " : civilite.Valeur == "MME" || civilite.Valeur == "MLLE" ? " née " : " né(e) ") + patronyme : "");
    }

    /// <summary>La demande d'edition : lue pour l'adresse de la formalite d'origine, journalisee quand le code V2 la cree.</summary>
    public sealed class Demande
    {
        private int id;
        private readonly string greffe, processus;
        /// <summary>Les demandes creees pendant ce passage, avec leurs lignes : la V2 les enregistre aussitot (BodaccEdiEntrant.cs, Cloturer puis Sauve), la suivante du meme dossier les relit.</summary>
        private static readonly List<Demande> Creees = new List<Demande>();
        private List<LigneEdition> lignesCreees;
        public DBBool DMND_ARRIVEE_SAISIE { get; } = new DBBool();
        public DBInt DMND_ID_AUTRE { get; } = new DBInt();
        public DBInt DMND_ID_DSRCS { get; } = new DBInt();
        public DBInt DMND_ID_ACTRC { get; } = new DBInt();
        public DBString DMND_NOM { get; } = new DBString();
        public DBString DMND_NUM_INDICATIF { get; } = new DBString();
        public DBInt DMND_ID_DMND_DEMANDE { get; } = new DBInt();
        private Demande(int id, string greffe, string processus) { this.id = id; DMND_ID_DMND_DEMANDE.Valeur = id; this.greffe = greffe; this.processus = processus; }

        public static Demande CreateDemande(string nom, string indicatif, string processus, SqlRigConnection cnx)
        {
            var d = new Demande(0, RIG.TOOLS.Common.CodeGreffeRig, processus);
            d.DMND_NOM.Valeur = nom;
            d.DMND_NUM_INDICATIF.Valeur = indicatif;
            return d;
        }

        public void Cloturer(SqlRigConnection cnx)
        {
            id = 1000000000 + Creees.Count;
            DMND_ID_DMND_DEMANDE.Valeur = id;
            lignesCreees = new List<LigneEdition>();
            Creees.Add(this);
            Console.WriteLine("DEMANDE|" + string.Join("|", processus, DMND_NOM, DMND_NUM_INDICATIF, DMND_ID_DSRCS, DMND_ID_AUTRE, DMND_ID_ACTRC, DMND_ARRIVEE_SAISIE.Valeur ? "1" : "0"));
        }

        private short rang;
        public LigneEdition AddLigneEdition(string modele, string imprimante, RIG.TOOLS.IMPRIMANTES.eBac bac, int exemplaires, bool differe, string sceau, bool rectoVerso)
        {
            var ligne = new LigneEdition { Modele = modele, Rang = ++rang, Sceau = sceau, RectoVerso = rectoVerso, Differe = differe, Imprimante = imprimante };
            ligne.LGEDT_CODE_MODELE_DOC.Valeur = modele;
            ligne.LGEDT_ID_INFDS.Valeur = id;
            lignesCreees.Add(ligne);
            return ligne;
        }

        internal static List<Demande> DeLAction(int action, string greffe) => Lire("DMND_ID_ACTRC = " + action + " order by DMND_ID_DMND", greffe, d => d.DMND_ID_ACTRC.Valeur == action);

        internal static List<Demande> Lire(string filtre, string greffe, Func<Demande, bool> creee)
        {
            var l = new List<Demande>();
            using (var cn = new SqlRigConnection(greffe))
            using (var dr = cn.select("SELECT DMND_ID_DMND, DMND_CODE_PROSS FROM DEMANDE WHERE " + filtre))
                while (dr.Read()) l.Add(new Demande(dr.GetIntValeur("DMND_ID_DMND"), greffe, dr["DMND_CODE_PROSS"].ToString()));
            l.AddRange(Creees.Where(d => d.greffe == greffe && creee(d)));
            return l;
        }

        /// <summary>DemandePourServices.cs:44-67 : « LGEDT_DESTINATION_PHYSIQUE, LGEDT_ID_INFDS, LGEDT_NUM_ORDRE ».</summary>
        public List<LigneEdition> LignesEditions
        {
            get
            {
                if (lignesCreees != null) return lignesCreees;
                var l = new List<LigneEdition>();
                using (var cn = new SqlRigConnection(greffe))
                using (var dr = cn.select("SELECT LIGNE_EDITION.*, INFDS_BLOC_ADRESSE FROM LIGNE_EDITION LEFT JOIN INFO_DESTINATAIRE ON INFDS_ID_INFDS = LGEDT_ID_INFDS WHERE LGEDT_ID_DMND = " + id + " ORDER BY LGEDT_DESTINATION_PHYSIQUE, LGEDT_ID_INFDS, LGEDT_NUM_ORDRE"))
                    while (dr.Read())
                    {
                        var e = new LigneEdition();
                        e.LGEDT_CODE_MODELE_DOC.Charger(dr["LGEDT_CODE_MODELE_DOC"]);
                        e.LGEDT_TRANSMISSION.Charger(dr["LGEDT_TRANSMISSION"]);
                        e.LGEDT_ID_INFDS.Charger(dr["LGEDT_ID_INFDS"]);
                        e.infoDestinataire = new InfoDestinataire();
                        e.infoDestinataire.INFDS_BLOC_ADRESSE.Charger(dr["INFDS_BLOC_ADRESSE"]);
                        l.Add(e);
                    }
                return l;
            }
        }

        /// <summary>Demande.cs:1671-1690 : « DMNED_IMPRIMANTE, DMNED_NUM_ORDRE_GROUPE, DMNED_ID_DMNED ».</summary>
        public List<DemandeEdition> DemandesEdition
        {
            get
            {
                var l = new List<DemandeEdition>();
                using (var cn = new SqlRigConnection(greffe))
                using (var dr = cn.select("SELECT DEMANDE_EDITION.*, INFDS_BLOC_ADRESSE FROM DEMANDE_EDITION LEFT JOIN INFO_DESTINATAIRE ON INFDS_ID_INFDS = DMNED_ID_INFDS WHERE DMNED_ID_DMND = " + id + " ORDER BY DMNED_IMPRIMANTE, DMNED_NUM_ORDRE_GROUPE, DMNED_ID_DMNED"))
                    while (dr.Read())
                    {
                        var e = new DemandeEdition();
                        e.DMNED_CODE_PROCESSUS.Charger(dr["DMNED_CODE_PROCESSUS"]);
                        e.DMNED_ID_INFDS.Charger(dr["DMNED_ID_INFDS"]);
                        e.infoDestinataire.INFDS_BLOC_ADRESSE.Charger(dr["INFDS_BLOC_ADRESSE"]);
                        l.Add(e);
                    }
                return l;
            }
        }
    }

    public sealed class DemandeEdition
    {
        public DBString DMNED_CODE_PROCESSUS { get; } = new DBString();
        public DBInt DMNED_ID_INFDS { get; } = new DBInt();
        public InfoDestinataire infoDestinataire { get; } = new InfoDestinataire();
    }

    public sealed class InfoDestinataire
    {
        internal string Nom = "";
        public DBString INFDS_TRANSMISSION { get; } = new DBString();
        public DBInt INFDS_ID_TRTED { get; } = new DBInt();
        public DBString INFDS_BLOC_ADRESSE { get; } = new DBString();
    }

    public sealed class LigneEdition
    {
        internal string Modele = "", Sceau = "", Imprimante = "";
        internal short Rang;
        internal bool RectoVerso, Differe;
        public DBString LGEDT_CODE_MODELE_DOC { get; } = new DBString();
        public DBString LGEDT_TRANSMISSION { get; } = new DBString();
        public DBInt LGEDT_ID_UTLST { get; } = new DBInt();
        public DBInt LGEDT_ID_INFDS { get; } = new DBInt();
        public InfoDestinataire infoDestinataire { get; set; }
        public string FichierDonneesMoteur { get; } = Path.GetTempFileName();
        public void DisposeFichierDonneesMoteur() => File.Delete(FichierDonneesMoteur);
        public void CreateInfoDestinataire(string nom, bool client) => infoDestinataire = new InfoDestinataire { Nom = nom };

        /// <summary>La V2 enregistre la ligne deux fois : la seconde, quand son destinataire connait son lot d'impression, est la bonne.</summary>
        public void Sauve(SqlRigConnection cnx)
        {
            if (!infoDestinataire.INFDS_ID_TRTED.isNull && !ecrite)
            {
                ecrite = true;
                Console.WriteLine("LIGNE|" + string.Join("|", Modele, Rang, Imprimante, Sceau, RectoVerso ? "1" : "0", Differe ? "1" : "0", LGEDT_TRANSMISSION, infoDestinataire.Nom, infoDestinataire.INFDS_TRANSMISSION,
                    infoDestinataire.INFDS_BLOC_ADRESSE.Valeur.Replace("\r", "\\r").Replace("\n", "\\n")));
            }
        }
        private bool ecrite;
    }

    public sealed class FileEdition
    {
        public DBInt FLEDT_ID_TRTED { get; } = new DBInt();
        public static FileEdition GetFileEdition(string nom, string greffe) { var f = new FileEdition(); f.FLEDT_ID_TRTED.Valeur = 1; return f; }
    }

    public sealed class Utilisateur
    {
        public DBInt UTLST_ID_UTLST_UTILISATEUR { get; } = new DBInt();
        public static Utilisateur GetUtilisateurByName(string nom, string greffe) { var u = new Utilisateur(); u.UTLST_ID_UTLST_UTILISATEUR.Valeur = 1; return u; }
    }
}

namespace RIG.FUSIONLOT1
{
    /// <summary>Le fichier de donnees du document LBODCP : ses valeurs, journalisees dans l'ordre.</summary>
    public sealed class ProcessusEdition
    {
        internal readonly List<string> Valeurs = new List<string>();
        public ProcEtap addEtape(string nom) => new ProcEtap { P = this };
        public void EcrireFichierTexte(string fichier) => Console.WriteLine("LISTE|" + string.Join("|", Valeurs));
    }
    public sealed class ProcEtap { internal ProcessusEdition P; public ProcEtapOcc addEtapeOcc(string nom) => new ProcEtapOcc { P = P }; }
    public sealed class ProcEtapOcc { internal ProcessusEdition P; public ProcOpe addOperation(string nom) => new ProcOpe { P = P }; }
    public sealed class ProcOpe { internal ProcessusEdition P; public ProcOpeOcc addOperationOcc(string nom) => new ProcOpeOcc { P = P }; }
    public sealed class ProcOpeOcc { internal ProcessusEdition P; public ProcUlt addUlt(string nom) => new ProcUlt { P = P }; }
    public sealed class ProcUlt { internal ProcessusEdition P; public void addUltOccFromMemory(string nom, string valeur) => P.Valeurs.Add(nom + "=" + valeur); }
}

namespace RIG.EDI
{
    using RIG.SQL;
    using RIG.TOOLS;

    public interface IEdiSortantConstructionFichierMonoGreffe { }
    public interface IEdiEntrantTraitementFichier { }
    public interface IEdiEntrantIntegrationRig { }

    public abstract partial class EdiSortant
    {
        /// <summary>EdiSortant.cs:576-607, pour un greffe.</summary>
        public List<FluxSortant> FluxAConcatener(string greffe) => FluxAConcatener().Where(f => f.FLUSOR_CODE_GREFFE.Valeur == greffe).ToList();
    }

    /// <summary>EdiTools\FluxEntrant.cs:349-366 et FichierEntrant.cs:240-257.</summary>
    public enum FluxEntrantEtat : int { Annule = 0, ExtractionSucces = 1, IntegrationSucces = 2, IntegrationErreur = 7 }
    public enum FichierEntrantEtat : int { Annule = 0, ReceptionSucces = 1, TraitementSucces = 2, ReceptionErreur = 6, TraitementErreur = 7 }

    /// <summary>EdiEntrant de la V2 (EdiTools\EdiEntrant.cs) : sa configuration est donnee (celle des envois, SocleBodacc.cs).</summary>
    public abstract class EdiEntrant
    {
        protected string _codeGreffe = Common.CodeGreffeEdi;
        private readonly string code;
        public string CodeGreffe => _codeGreffe;
        public List<string> GreffesActifs => EdiSortant.Actifs;
        protected EdiEntrant(string codeEdi) { code = codeEdi; }
        public static string Parametre(string codeEdi, string nom) => EdiSortant.Parametres.TryGetValue(codeEdi + ":" + nom, out var v) ? v : "";
        public string GetParametre(string nom) => Parametre(code, nom);

        /// <summary>EdiEntrant.cs:906-934 : les flux « extraits » du greffe, par date de creation.</summary>
        public List<FluxEntrant> FluxAIntegrer(string greffe)
        {
            var l = new List<FluxEntrant>();
            using (var cn = new SqlRigConnection(_codeGreffe))
            using (var dr = cn.select("SELECT * FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = '" + code + "' AND FLUENT_ETAT = 1 AND FLUENT_CODE_GREFFE = '" + greffe + "' ORDER BY FLUENT_DATE_CREATION"))
                while (dr.Read()) l.Add(FluxEntrant.Depuis(dr));
            return l;
        }
    }

    public sealed class FluxEntrant : LigneV2
    {
        protected override string Table => "FLUX_ENTRANT";
        protected override string Cle => "FLUENT_ID_FLUENT";
        public override string CodeGreffe => Common.CodeGreffeEdi;
        public DBInt FLUENT_ID_FLUENT_FLUX_ENTRANT { get; }
        public DBString FLUENT_CODE_EDI { get; }
        public DBString FLUENT_CODE_GREFFE { get; }
        public DBInt FLUENT_ETAT { get; }
        public DBBinaire FLUENT_FLUX { get; }
        public DBString FLUENT_FLUX_TYPE { get; }
        public DBString FLUENT_REFERENCE { get; }
        public DBInt FLUENT_ID_FICENT { get; }
        public DBDateTime FLUENT_DATE_CREATION { get; }
        public DBDateTime FLUENT_DATE_RIG { get; }
        public DBString FLUENT_ERREUR { get; }

        internal FluxEntrant()
        {
            FLUENT_ID_FLUENT_FLUX_ENTRANT = Champ("FLUENT_ID_FLUENT", new DBInt());
            FLUENT_CODE_EDI = Champ("FLUENT_CODE_EDI", new DBString(20));
            FLUENT_CODE_GREFFE = Champ("FLUENT_CODE_GREFFE", new DBString(4));
            FLUENT_ETAT = Champ("FLUENT_ETAT", new DBInt());
            FLUENT_FLUX = Champ("FLUENT_FLUX", new DBBinaire());
            FLUENT_FLUX_TYPE = Champ("FLUENT_FLUX_TYPE", new DBString(3));
            FLUENT_REFERENCE = Champ("FLUENT_REFERENCE", new DBString(1024));
            FLUENT_ID_FICENT = Champ("FLUENT_ID_FICENT", new DBInt());
            FLUENT_DATE_CREATION = Champ("FLUENT_DATE_CREATION", new DBDateTime());
            FLUENT_DATE_RIG = Champ("FLUENT_DATE_RIG", new DBDateTime());
            FLUENT_ERREUR = Champ("FLUENT_ERREUR", new DBString());
        }

        internal static FluxEntrant Depuis(SqlRigDataReader dr) { var f = new FluxEntrant(); f.Charger(dr); return f; }
        public void FLUENT_FLUXSetFile(MemoryStream ms, SqlRigConnection cnx) { FLUENT_FLUX.Valeur = ms.ToArray(); Sauve(cnx); }
        public void FLUENT_FLUXGetFile(MemoryStream ms, SqlRigConnection cnx) => ms.Write(FLUENT_FLUX.Valeur, 0, FLUENT_FLUX.Valeur.Length);

        /// <summary>FluxEntrant.cs:94-111 : etat, message, journal ; le courriel n'est pas envoye.</summary>
        public void SetErreurIntegration(string classe, string methode, string message, params object[] args)
        {
            string m;
            try { m = string.Format(message, args); } catch (FormatException ex) { m = message + " (" + ex.Message + ")"; }
            FLUENT_ETAT.Valeur = (int)FluxEntrantEtat.IntegrationErreur;
            FLUENT_ERREUR.Valeur = m;
            Common.LogWrite(eLogLevel.eLog3Erreur, classe, methode, m);
        }
    }

    public sealed class FichierEntrant : LigneV2
    {
        protected override string Table => "FICHIER_ENTRANT";
        protected override string Cle => "FICENT_ID_FICENT";
        public override string CodeGreffe => Common.CodeGreffeEdi;
        public DBInt FICENT_ID_FICENT_FICHIER_ENTRANT { get; }
        public DBString FICENT_CODE_EDI { get; }
        public DBInt FICENT_ETAT { get; }
        public DBString FICENT_NOM_FICHIER { get; }
        public DBDateTime FICENT_DATE_TRAITEMENT { get; }
        public DBString FICENT_ERREUR { get; }
        private readonly DBBinaire fichier;

        private FichierEntrant()
        {
            FICENT_ID_FICENT_FICHIER_ENTRANT = Champ("FICENT_ID_FICENT", new DBInt());
            FICENT_CODE_EDI = Champ("FICENT_CODE_EDI", new DBString(20));
            FICENT_ETAT = Champ("FICENT_ETAT", new DBInt());
            FICENT_NOM_FICHIER = Champ("FICENT_NOM_FICHIER", new DBString(128));
            FICENT_DATE_TRAITEMENT = Champ("FICENT_DATE_TRAITEMENT", new DBDateTime());
            FICENT_ERREUR = Champ("FICENT_ERREUR", new DBString());
            fichier = Champ("FICENT_FICHIER", new DBBinaire());
        }

        /// <summary>Les fichiers « recus » de l'EDI (EdiEntrant.cs, TraiterFichiers), par numero.</summary>
        internal static List<FichierEntrant> Recus(string codeEdi)
        {
            var l = new List<FichierEntrant>();
            using (var cn = new SqlRigConnection(Common.CodeGreffeEdi))
            using (var dr = cn.select("SELECT * FROM FICHIER_ENTRANT WHERE FICENT_CODE_EDI = '" + codeEdi + "' AND FICENT_ETAT = 1 ORDER BY FICENT_ID_FICENT"))
                while (dr.Read()) { var f = new FichierEntrant(); f.Charger(dr); l.Add(f); }
            return l;
        }

        public sealed class Configuration { internal string Code; public string GetParametre(string nom) => RIG.EDI.EdiEntrant.Parametre(Code, nom); }
        public Configuration EdiEntrant => new Configuration { Code = FICENT_CODE_EDI.Valeur };
        public void FICENT_FICHIERGetFile(MemoryStream ms, SqlRigConnection cnx) => ms.Write(fichier.Valeur, 0, fichier.Valeur.Length);

        /// <summary>FichierEntrant.cs:143-150.</summary>
        public FluxEntrant AddFluxEntrant(string greffe, FichierType type)
        {
            var f = new FluxEntrant();
            f.FLUENT_CODE_EDI.Valeur = FICENT_CODE_EDI.Valeur;
            f.FLUENT_CODE_GREFFE.Valeur = greffe;
            f.FLUENT_DATE_CREATION.Valeur = DateTime.Now;
            f.FLUENT_ID_FICENT.Valeur = FICENT_ID_FICENT_FICHIER_ENTRANT.Valeur;
            f.FLUENT_FLUX_TYPE.Valeur = type.ToString();
            f.FLUENT_ETAT.Valeur = (int)FluxEntrantEtat.ExtractionSucces;
            return f;
        }

        public void SetErreurTraitement(string classe, string methode, string message, params object[] args)
        {
            string m;
            try { m = string.Format(message, args); } catch (FormatException ex) { m = message + " (" + ex.Message + ")"; }
            FICENT_ETAT.Valeur = (int)FichierEntrantEtat.TraitementErreur;
            FICENT_ERREUR.Valeur = m;
            Common.LogWrite(eLogLevel.eLog3Erreur, classe, methode, m);
        }
    }
}

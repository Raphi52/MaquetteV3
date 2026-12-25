// LE SOCLE MINIMAL DE RIG v2 sous lequel tournent, SANS UNE LIGNE CHANGEE, NotificationXmlSES.cs et NotificationXmlSESReponse.cs (lot 31 du plan-9ec7f16d).
// Il remplace la plomberie (connexion, champs, journal) et les objets metier que ce code LIT : leurs requetes sont RECOPIEES de RigMetier et citees. Une erreur
// de lecture commune a ce socle et a la V3 ne se verrait pas ici ; les references des 747 flux que RIG v2 a gardees (EDI_GREFFE_2025) la verraient.
// La partie « registre » de NotificationXmlSES n'est pas jouee : ses classes sont des coquilles qui levent NotSupportedException.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using RIG.SQL;

/// <summary>Une base qui porte des tables de RIG v2 (dbo) : la lecture d'une ligne, colonne par colonne.</summary>
public static class Donnees
{
    public static string Connexion = "";
    private static SqlConnection ouverte;
    public static List<Dictionary<string, object>> Lire(string sql)
    {
        if (ouverte == null) { ouverte = new SqlConnection(Connexion); ouverte.Open(); }
        using (var cmd = new SqlCommand(sql, ouverte))
        using (var r = cmd.ExecuteReader())
        {
            var lignes = new List<Dictionary<string, object>>();
            while (r.Read()) lignes.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r[i], StringComparer.OrdinalIgnoreCase));
            return lignes;
        }
    }
    public static string Texte(string v) => "'" + v.Replace("'", "''") + "'";
}

namespace RIG.SQL
{
    /// <summary>RigTools\SQL\DBObject.cs : une chaine vide est null (158-174), « Valeur » d'un null est vide.</summary>
    public sealed class DBString { public string Valeur; public bool isNull => Valeur == ""; public DBString(object v) { Valeur = v == null ? "" : v.ToString(); } public DBString(string v) { Valeur = v ?? ""; } }
    public sealed class DBInt { public int Valeur; public bool isNull; public DBInt(object v) { isNull = v == null; Valeur = v == null ? -1 : Convert.ToInt32(v); } }
    public sealed class DBBool { public bool Valeur; public bool isNull; public DBBool(object v) { isNull = v == null; Valeur = v != null && Convert.ToBoolean(v); } }
    public sealed class DBDateTime { public DateTime Valeur; public bool isNull; public DBDateTime(object v) { isNull = v == null; Valeur = v == null ? new DateTime(1900, 1, 1) : (DateTime)v; } }
    public sealed class DBDecimal { public decimal Valeur; public DBDecimal(object v) { Valeur = v == null ? 0m : Convert.ToDecimal(v); } }
    public sealed class SqlRigConnection { }

    /// <summary>Une ligne lue ; les CHAR(n) sont rendus sans leurs blancs, comme SqlRigDataReader.</summary>
    public abstract class Ligne
    {
        protected Dictionary<string, object> L;
        public string CodeGreffe => RIG.Common.CodeGreffeRig;
        protected Ligne(Dictionary<string, object> l) { L = l; }
        protected static Dictionary<string, object> Une(string sql) => Donnees.Lire(sql).FirstOrDefault();
        protected DBString S(string c) => new DBString((object)(L[c] as string)?.TrimEnd());
        protected DBInt I(string c) => new DBInt(L[c]);
        protected DBBool B(string c) => new DBBool(L[c]);
        protected DBDateTime D(string c) => new DBDateTime(L[c]);
    }
}

namespace AmiSystem
{
    public sealed class AmiLog { public static readonly AmiLog LogDefault = new AmiLog(); public static bool CanLog(string n) => false; public void Write(int niveau, string classe, string methode, string message, params object[] a) { } }
    public static class AmiChaine { public static string Left(this string s, int n) => s.Length <= n ? s : s.Substring(0, n); }
}

namespace RIG
{
    public static class Common { public static string CodeGreffeRig = ""; public static void LogWrite(Exception e) => Console.WriteLine("LOG " + e.Message); }
}

namespace RIG.TOOLS { }

namespace RIG.EDI.Extelia
{
    /// <summary>EdiTools\Extelia\ExteliaXmlDocument.cs : un XmlDocument.</summary>
    public class ExteliaXmlDocument : System.Xml.XmlDocument { }
}

namespace RIG.EDI
{
    public static class CodesGreffes { public static string GetCodeClientExtelia(string g) => "0007"; public static string GetCodeAbonneExtelia(string g) => "0031"; }
    public sealed class EdiEntrant { public string GetParametre(string n) => throw new NotSupportedException(); }
    public sealed class FluxSortant
    {
        public byte[] Contenu;
        public bool FLUSOR_FLUXSetFile(Stream s, SqlRigConnection cnx) { using (var m = new MemoryStream()) { s.CopyTo(m); Contenu = m.ToArray(); } return true; }
    }
    public sealed class FluxEntrant { public bool FLUENT_FLUXSetFile(Stream s, SqlRigConnection cnx) => throw new NotSupportedException(); }
}

namespace RIG.METIER.TableRef
{
    public sealed class FORME_JURIDIQUE_UTI : Ligne
    {
        private FORME_JURIDIQUE_UTI(Dictionary<string, object> l) : base(l) { }
        public static FORME_JURIDIQUE_UTI Lire(DBString code) => !code.isNull && Une("SELECT * FROM FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = " + Donnees.Texte(code.Valeur)) is { } l ? new FORME_JURIDIQUE_UTI(l) : null;
        public DBString R_FORMEJURID_INFOGREFFE => S("R_FORMEJURID_INFOGREFFE");
    }
    public sealed class PAYS : Ligne
    {
        private PAYS(Dictionary<string, object> l) : base(l) { }
        public static PAYS GetPAYS(string code, string greffe) => Une("SELECT * FROM PAYS WHERE R_PAYS_VALEUR = " + Donnees.Texte(code)) is { } l ? new PAYS(l) : null;
        public string R_PAYS_INFOGREFFE => S("R_PAYS_INFOGREFFE").Valeur;
    }
    public sealed class CODE_GREFFE : Ligne
    {
        private CODE_GREFFE(Dictionary<string, object> l) : base(l) { }
        public static CODE_GREFFE GetCODE_GREFFE(string code, string greffe) => Une("SELECT * FROM CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = " + Donnees.Texte(code)) is { } l ? new CODE_GREFFE(l) : null;
        public DBString R_CODEGREFFE_VALEUR => S("R_CODEGREFFE_VALEUR");
    }
    public sealed class CODE_MENTION : Ligne
    {
        private CODE_MENTION(Dictionary<string, object> l) : base(l) { }
        public static CODE_MENTION GetCODE_MENTION(string code, string greffe) => Une("SELECT * FROM CODE_MENTION WHERE R_CODEMENTIO_VALEUR = " + Donnees.Texte(code)) is { } l ? new CODE_MENTION(l) : null;
        public string Valeur => S("R_CODEMENTIO_VALEUR").Valeur;
        public DBString R_CODEMENTIO_INFOGREFFE => S("R_CODEMENTIO_INFOGREFFE");
    }
    /// <summary>RigMetier\TableRef\CODE_EVE_PRO.cs:121-129 : « …NI » devient « …PP » s'il existe.</summary>
    public sealed class CODE_EVE_PRO : Ligne
    {
        private CODE_EVE_PRO(Dictionary<string, object> l) : base(l) { }
        public static CODE_EVE_PRO GetCodeEvePro(DBString code) => !code.isNull && Une("SELECT * FROM CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = " + Donnees.Texte(code.Valeur)) is { } l ? new CODE_EVE_PRO(l) : null;
        public string Valeur => S("R_CODEEVEPRO_VALEUR").Valeur;
        public CODE_EVE_PRO CodeEveProNiConvertiPpSiExistant => Valeur.EndsWith("NI") ? GetCodeEvePro(new DBString(Valeur.Substring(0, Valeur.Length - 2) + "PP")) ?? this : this;
        public DBBool R_CODEEVEPRO_AVEC_BODACC => B("R_CODEEVEPRO_AVEC_BODACC");
        public DBBool R_CODEEVEPRO_NOTIF_GREFFE_EXTERIEUR => B("R_CODEEVEPRO_NOTIF_GREFFE_EXTERIEUR");
        public DBString R_CODEEVEPRO_CODE_MENTION => S("R_CODEEVEPRO_CODE_MENTION");
    }
    public sealed class CIVILITE { public DBString R_CIVILITE_NIGD => throw new NotSupportedException(); public static CIVILITE GetCIVILITE(string c, string g) => throw new NotSupportedException(); }
}

namespace RIG.METIER
{
    using RIG.METIER.TableRef;

    public sealed class AdresseBase : Ligne
    {
        private AdresseBase(Dictionary<string, object> l) : base(l) { }
        public static AdresseBase GetAdresseBase(int id, string greffe) => Une("SELECT * FROM ADRESSE_BASE WHERE ADRBS_ID_ADRBS = " + id) is { } l ? new AdresseBase(l) : null;
        public DBString ADRBS_NUM_VOIE => S("ADRBS_NUM_VOIE"); public DBString ADRBS_COMPLEMENT_NO => S("ADRBS_COMPLEMENT_NO"); public DBString ADRBS_TYPE_VOIE => S("ADRBS_TYPE_VOIE");
        public DBString ADRBS_NOM_VOIE => S("ADRBS_NOM_VOIE"); public DBString ADRBS_CODE_INSEE => S("ADRBS_CODE_INSEE"); public DBString ADRBS_LOCALITE_POSTALE => S("ADRBS_LOCALITE_POSTALE");
        public DBString ADRBS_PRE_ADRESSE => S("ADRBS_PRE_ADRESSE"); public DBString ADRBS_SUITE_ADRESSE => S("ADRBS_SUITE_ADRESSE"); public DBString ADRBS_CODE_POSTAL => S("ADRBS_CODE_POSTAL");
        public DBString ADRBS_PAYS => S("ADRBS_PAYS"); public DBString ADRBS_BOITE_POSTALE => S("ADRBS_BOITE_POSTALE"); public DBString ADRBS_CEDEX => S("ADRBS_CEDEX");
    }

    public sealed class Etablissement : Ligne
    {
        private Etablissement(Dictionary<string, object> l) : base(l) { }
        public static Etablissement Lire(string sql) => Une(sql) is { } l ? new Etablissement(l) : null;
        public AdresseBase Adresse => I("ETBLS_ID_ADRBS") is { isNull: false } a ? AdresseBase.GetAdresseBase(a.Valeur, CodeGreffe) : null;
        private const string Ressort = "(ETBLS_CODE_GREFFE is null or ETBLS_CODE_GREFFE = (select CODE_GREFFE_POURADRESSE from INFO_GREFFE))";
        // DossierRCS.cs:907-920, puis 933-950.
        public static Etablissement SiegeDuDossier(int d) => Lire("SELECT top 1 * FROM ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE in ('SPM', 'HRM') and ETBLS_SUPPRIME = 0 and ETBLS_ID_DSRCS = " + d);
        public static Etablissement PremierDuDossier(int d) => Lire("SELECT top 1 * FROM ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE in ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM') and ETBLS_SUPPRIME = 0 and " + Ressort
            + " and ETBLS_ID_DSRCS = " + d + " order by case when ETBLS_TYPE_ADRESSE in ('EPP', 'EPM', 'ESM', 'APA') then 1 when  ETBLS_TYPE_ADRESSE= 'EC' then 2 else 3  end, ETBLS_NUM_ORDRE");
        // NonInscrit.cs:578-592 (toutes les lignes lues, la derniere reste), puis 607-624.
        public static Etablissement SiegeDuNonInscrit(int n) => Donnees.Lire("SELECT * FROM ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE in ('SPM', 'HRM', 'NQS') and ETBLS_SUPPRIME = 0 and ETBLS_ID_NINSC = " + n).LastOrDefault() is { } l ? new Etablissement(l) : null;
        public static Etablissement PremierDuNonInscrit(int n) => Lire("SELECT top 1 * FROM ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE in ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'NQ') and ETBLS_SUPPRIME = 0 and " + Ressort
            + " and ETBLS_ID_NINSC = " + n + " order by case when ETBLS_TYPE_ADRESSE in ('EPP', 'EPM', 'ESM', 'APA') then 1 else 2 end, ETBLS_NUM_ORDRE");
    }

    /// <summary>Le SIREN de l'entreprise, a defaut de celui du dossier : aucun cas tire n'en a besoin ; il leverait.</summary>
    public sealed class Entreprise { public DBString ENTRP_SIREN => throw new NotSupportedException("SIREN porté par la seule entreprise"); }

    public sealed class InscritPM : Ligne
    {
        public InscritPM(Dictionary<string, object> l) : base(l) { }
        public DBString INSPM_DENOMINATION_USAGE => S("INSPM_DENOMINATION_USAGE"); public DBString INSPM_SIGLE => S("INSPM_SIGLE");
        public FORME_JURIDIQUE_UTI FormeJuridique => FORME_JURIDIQUE_UTI.Lire(S("INSPM_FORME_JURIDIQUE_UTI"));
        public string Denomination => throw new NotSupportedException(); public string Sigle => throw new NotSupportedException();
    }

    public sealed class InscritPP : Ligne
    {
        public InscritPP(Dictionary<string, object> l) : base(l) { }
        public DBString INSPP_PATRONYME => S("INSPP_PATRONYME"); public DBString INSPP_PRENOMS_ETAT_CIVIL => S("INSPP_PRENOMS_ETAT_CIVIL");
        public DBString INSPP_PRENOM_USAGE => S("INSPP_PRENOM_USAGE"); public DBString INSPP_PSEUDONYME => S("INSPP_PSEUDONYME");
        public string NomPatronymique => throw new NotSupportedException(); public string Prenoms => throw new NotSupportedException();
        public string NomUsage => throw new NotSupportedException(); public string PseudoNom => throw new NotSupportedException();
    }

    public sealed class NumeroV2 { public string LeNumero => throw new NotSupportedException(); }

    public sealed class DossierRCS : Ligne
    {
        private DossierRCS(Dictionary<string, object> l) : base(l) { }
        public static DossierRCS GetDossierRCS(int id, string greffe) => Une("SELECT * FROM DOSSIER_RCS WHERE DSSRC_ID_DSRCS = " + id) is { } l ? new DossierRCS(l) : null;
        private int Id => I("DSSRC_ID_DSRCS").Valeur;
        public DBString DSSRC_SIREN => S("DSSRC_SIREN"); public DBString DSSRC_NUM_GESTION => S("DSSRC_NUM_GESTION"); public DBBool DSSRC_EIRL => B("DSSRC_EIRL");
        public Entreprise Entreprise => new Entreprise();
        public NumeroV2 NumeroGestion => new NumeroV2();
        public InscritPM InscritPM => Une("SELECT * FROM INSCRIT_PM WHERE INSPM_ID_DSRCS = " + Id) is { } l ? new InscritPM(l) : null;
        public InscritPP InscritPP => Une("SELECT * FROM INSCRIT_PP WHERE INSPP_ID_DSRCS = " + Id) is { } l ? new InscritPP(l) : null;
        public bool IsPM => InscritPM != null; public bool IsPP => InscritPP != null;
        public Etablissement EtablissementSiege => Etablissement.SiegeDuDossier(Id);
        // DossierRCS.cs:874-893 : seul un inscrit personne physique est lu ici.
        public Etablissement EtablissementReferent => Etablissement.PremierDuDossier(Id);
        // DossierRCS.cs:1306-1320.
        public List<AffectationPatrimoine> AffectationsPatrimoine => Donnees.Lire("SELECT * FROM AFFECTATION_PATRIMOINE WHERE AFFPA_ID_DSRCS = " + Id + " ORDER BY AFFPA_DATE_DEPOT_INITIAL").Select(l => new AffectationPatrimoine(l)).ToList();
    }

    public sealed class AffectationPatrimoine : Ligne
    {
        public AffectationPatrimoine(Dictionary<string, object> l) : base(l) { }
        public static AffectationPatrimoine Lire(DBInt id) => !id.isNull && Une("SELECT * FROM AFFECTATION_PATRIMOINE WHERE AFFPA_ID_AFFPA = " + id.Valeur) is { } l ? new AffectationPatrimoine(l) : null;
        public DBInt AFFPA_ID_AFFPA_AFFECTATION_PATRIMOINE => I("AFFPA_ID_AFFPA"); public DBString AFFPA_DENOMINATION => S("AFFPA_DENOMINATION"); public DBString AFFPA_LIEU_REGISTRE => S("AFFPA_LIEU_REGISTRE");
        public DBDateTime AFFPA_DATE_DEPOT_INITIAL => D("AFFPA_DATE_DEPOT_INITIAL"); public DBString AFFPA_NUM_DEPOT_INITIAL => S("AFFPA_NUM_DEPOT_INITIAL");
    }

    public sealed class NonInscrit : Ligne
    {
        private NonInscrit(Dictionary<string, object> l) : base(l) { }
        public static NonInscrit Lire(DBInt id) => !id.isNull && Une("SELECT * FROM NON_INSCRIT WHERE NINSC_ID_NINSC = " + id.Valeur) is { } l ? new NonInscrit(l) : null;
        private int Id => I("NINSC_ID_NINSC").Valeur;
        public DBString NINSC_NUM_SIREN => S("NINSC_NUM_SIREN"); public DBString NINSC_NUM_NON_INSCRIT => S("NINSC_NUM_NON_INSCRIT"); public DBString NINSC_DENOMINATION => S("NINSC_DENOMINATION");
        public DBString NINSC_SIGLE => S("NINSC_SIGLE"); public DBString NINSC_PRENOMS => S("NINSC_PRENOMS"); public DBString NINSC_PATRONYME => S("NINSC_PATRONYME"); public DBString NINSC_NOM_USAGE => S("NINSC_NOM_USAGE");
        public Entreprise entreprise => new Entreprise();
        public bool IsPM => B("NINSC_PM").Valeur; public bool IsPP => !IsPM;   // NonInscrit.cs:239-247
        public FORME_JURIDIQUE_UTI FormeJuridique => FORME_JURIDIQUE_UTI.Lire(S("NINSC_FORME_JURIDIQUE_UTI"));
        public Etablissement EtablissementSiege => Etablissement.SiegeDuNonInscrit(Id);
        public Etablissement EtablissementReferent => Etablissement.PremierDuNonInscrit(Id);
    }

    public sealed class Demande : Ligne
    {
        private Demande(Dictionary<string, object> l) : base(l) { }
        public static Demande GetDemande(int id, string greffe) => Une("SELECT * FROM DEMANDE WHERE DMND_ID_DMND = " + id) is { } l ? new Demande(l) : null;
        public DBString DMND_NUM_DEMANDE => S("DMND_NUM_DEMANDE");
        public EvenementAttendu EvenementAttendu => throw new NotSupportedException();
    }
    public sealed class EvenementAttendu { public List<MotifEvenement> MotifsEvenement => throw new NotSupportedException(); }
    public sealed class MotifEvenement { public DBString MTFEV_TEXTE_MOTIF => throw new NotSupportedException(); }

    public sealed class DematNotif : Ligne
    {
        public DematNotif(int id) : base(Une("SELECT * FROM DEMAT_NOTIF WHERE DMTNTF_ID_DMTNTF = " + id)) { }
        public DBInt DMTNTF_ID_DMND => I("DMTNTF_ID_DMND"); public DBString DMTNTF_MOTIF_REJET => S("DMTNTF_MOTIF_REJET"); public DBString DMTNTF_IDENTIFIANT => new DBString((object)L["DMTNTF_IDENTIFIANT"]?.ToString().TrimEnd());
        public Demande GetDemande() => Demande.GetDemande(DMTNTF_ID_DMND.Valeur, CodeGreffe);
    }

    // La partie « registre » de NotificationXmlSES : nommee par le code, jamais appelee ici.
    public sealed class ActionRcs { public DBInt ACTRC_ID_INSRC, ACTRC_ID_DSRCS; public static ActionRcs GetActionRcs(int id, string g) => throw new NotSupportedException(); }
    public sealed class InscriptionRCS { public DBString INSRC_NUM_CHRONO; public DBDateTime INSRC_DATE_FORMALITE; public static InscriptionRCS GetInscriptionRCS(int id, string g) => throw new NotSupportedException(); }
    public sealed class NotificationRcsXmlDetail { public DBString NTXDT_DESCRIPTIF; }
    public sealed class NotificationRcsXml { public DBInt NTFXML_ID_ACTRC, NTFXML_ID_NTFXML_NOTIFICATION_RCS_XML, NTFXML_ID_NTXMDT; public DBString NTFXML_TYPE_DESTINATAIRE, NTFXML_TEXTE_MENTION; public NotificationRcsXmlDetail NotificationRcsXmlDetail; }
    public sealed class NotificationRCSEvenement
    {
        public DBString TYPNXL_TYPE_NOTIFICATION_EDI, NTFXML_TYPE_ETABLISSEMENT, TYPNXL_SORT_ACTIVITE, TYPNXL_GREFFE_ETAB_ORIGINE; public DBDateTime TYPNXL_DATE_EFFET; public DBInt TYPNXL_ID_ADRBS_ETAB_ORIGINE;
        public static List<NotificationRCSEvenement> GetLesNotificationRCSEvenement(string c, DBInt id, string o, string g) => throw new NotSupportedException();
    }
    public sealed class NotificationRCSMandataire
    {
        public DBString NTXMDT_NOM, NTXMDT_CIVILITE, NTXMDT_PRENOM, NTXMDT_NOM_MANDATAIRE, NTXMDT_DESTINATAIRE_PAIEMENT; public DBInt NTXMDT_ID_ADRBS;
        public static NotificationRCSMandataire GetNotificationRCSMandataire(int id, string g) => throw new NotSupportedException();
    }
}

namespace RIG.METIER.Facture
{
    public sealed class Facture : Ligne
    {
        private Facture(Dictionary<string, object> l) : base(l) { }
        public static Facture GetFactureByNumDemande(string numero, string greffe) => Une("SELECT * FROM FACTURE WHERE FACTU_NUM_DEMANDE = " + Donnees.Texte(numero)) is { } l ? new Facture(l) : null;
        public DBString FACTU_NUMERO_FACTURE => S("FACTU_NUMERO_FACTURE"); public DBDateTime FACTU_DATE_CREATION => D("FACTU_DATE_CREATION"); public DBDecimal FACTU_MONTANT_TTC => new DBDecimal(L["FACTU_MONTANT_TTC"]);
    }
}

namespace RIG.METIER.JUDICIAIRE
{
    using RIG.METIER.TableRef;

    public static class Outils { public static void SendMailJudHL(string greffe, string sujet, string corps) { } }

    /// <summary>NotificationJudXML.cs:25-88.</summary>
    public sealed class NotificationJudXML : Ligne
    {
        public NotificationJudXML(int id) : base(Une("SELECT * FROM NOTIFICATION_JUD_XML WHERE NTFJUDXML_ID_NTFJUDXML = " + id)) { }
        public DBInt NTFJUDXML_ID_NTFJUDXML_NOTIFICATION_JUD_XML => I("NTFJUDXML_ID_NTFJUDXML"); public DBInt NTFJUDXML_ID_EVNPR => I("NTFJUDXML_ID_EVNPR");
        public DBString NTFJUDXML_CODE_GREFFE => S("NTFJUDXML_CODE_GREFFE"); public DBString NTFJUDXML_TYPE_DESTINATAIRE => S("NTFJUDXML_TYPE_DESTINATAIRE"); public DBString NTFJUDXML_TYPE_NOTIFICATION => S("NTFJUDXML_TYPE_NOTIFICATION");
        public DBString NTFJUDXML_TEXTE_NARRATIF => S("NTFJUDXML_TEXTE_NARRATIF"); public DBString NTFJUDXML_COMMENTAIRE => S("NTFJUDXML_COMMENTAIRE"); public DBDateTime NTFJUDXML_DATE_GENERATION => D("NTFJUDXML_DATE_GENERATION");
        public ProcedureCollective ProcedureCollective => ProcedureCollective.Lire(I("NTFJUDXML_ID_PRCLL"));
        public EvenementProcedure EvenementProcedure => EvenementProcedure.Lire(NTFJUDXML_ID_EVNPR);
        public DossierRCS DossierRCS => I("NTFJUDXML_ID_DSRCS") is { isNull: false } d ? DossierRCS.GetDossierRCS(d.Valeur, CodeGreffe) : null;
        public NonInscrit NonInscrit => NonInscrit.Lire(I("NTFJUDXML_ID_NINSC"));
        public AffectationPatrimoine AffectationPatrimoine => AffectationPatrimoine.Lire(I("NTFJUDXML_ID_AFFPA"));
        public CODE_EVE_PRO CodeEvePro => CODE_EVE_PRO.GetCodeEvePro(S("NTFJUDXML_CODE_EVE_PRO"));
    }

    public sealed class EvenementProcedure : Ligne
    {
        private EvenementProcedure(Dictionary<string, object> l) : base(l) { }
        public static EvenementProcedure Lire(DBInt id) => !id.isNull && Une("SELECT * FROM EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = " + id.Valeur) is { } l ? new EvenementProcedure(l) : null;
        public DBDateTime EVNPR_DATE => D("EVNPR_DATE");
        public CODE_EVE_PRO CodeEvePro => CODE_EVE_PRO.GetCodeEvePro(S("EVNPR_CODE_EVE_PRO"));
    }

    public sealed class EtablissementPC : Ligne { public EtablissementPC(Dictionary<string, object> l) : base(l) { } public DBString ETBPC_CODE_GREFFE => S("ETBPC_CODE_GREFFE"); public DBString ETBPC_TYPE_ADRESSE => S("ETBPC_TYPE_ADRESSE"); }

    public sealed class ProcedureCollective : Ligne
    {
        private ProcedureCollective(Dictionary<string, object> l) : base(l) { }
        public static ProcedureCollective Lire(DBInt id) => !id.isNull && Une("SELECT * FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = " + id.Valeur) is { } l ? new ProcedureCollective(l) : null;
        public DBString PRCLL_NUM_PC => S("PRCLL_NUM_PC"); public string NumeroRole => PRCLL_NUM_PC.Valeur;   // ProcedureCollective.cs:229
        public DBDateTime PRCLL_DATE_RETABL_PROF => D("PRCLL_DATE_RETABL_PROF"); public DBDateTime PRCLL_DATE_SAUVEGARDE => D("PRCLL_DATE_SAUVEGARDE");
        public DBDateTime PRCLL_DATE_TRAITEMENT_SORTIE_CRISE => D("PRCLL_DATE_TRAITEMENT_SORTIE_CRISE"); public DBDateTime PRCLL_DATE_OUVERTURE => D("PRCLL_DATE_OUVERTURE"); public DBBool PRCLL_FORFAIT_FACTURE => B("PRCLL_FORFAIT_FACTURE");
        // ProcedureCollective.cs:945-960, EtablissementPC.cs:180-196.
        public List<EtablissementPC> ListeEtablissementsPCExterieurs => Donnees.Lire("SELECT * FROM ETABLISSEMENT_PC WHERE ETBPC_ID_PRCLL = " + I("PRCLL_ID_PRCLL").Valeur + " ORDER BY ETBPC_NUM_ORDRE")
            .Select(l => new EtablissementPC(l)).Where(e => !e.ETBPC_TYPE_ADRESSE.isNull && e.ETBPC_CODE_GREFFE.Valeur != "" && e.ETBPC_CODE_GREFFE.Valeur != CodeGreffe).ToList();
    }
}

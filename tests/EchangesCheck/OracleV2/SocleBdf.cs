// LE COMPLEMENT DE SocleV2.cs pour OracleBdf.proj (lot 14 du plan-9ec7f16d) : ce que les avis judiciaires, les MOF / ROF et les correctifs appellent de RIG v2 en plus
// des avis RCS. Seule la PLOMBERIE est ici : lire une ligne d'une table par ses colonnes (RigBaseGreffe\GREFFE\*.cs), suivre un lien (RigMetier). Une regle recopiee
// de RIG v2 est citee (fichier:ligne). Ce que l'echange DECIDE est le code V2, compile tel quel.
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace RIG
{
    /// <summary>RIG.Common : le nom que EdiMofRofPcEdiSortant emploie en entier ; dans l'espace RIG.EDI, « Common » seul le designe aussi.</summary>
    public static class Common
    {
        public static string CodeGreffeRig { get => RIG.TOOLS.Common.CodeGreffeRig; set => RIG.TOOLS.Common.CodeGreffeRig = value; }
        public static string CodeGreffeEdi => RIG.TOOLS.Common.CodeGreffeEdi;
        public static string GetTmpPath() => RIG.TOOLS.Common.GetTmpPath();
        public static void LogWrite(RIG.TOOLS.eLogLevel n, string c, string m, string message, params object[] a) => RIG.TOOLS.Common.LogWrite(n, c, m, message, a);
        public static void LogWrite(Exception ex) => RIG.TOOLS.Common.LogWrite(ex);
    }
}

namespace RIG.SQL
{
    public sealed class DBBool : DBModel<bool>
    {
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToBoolean(valeur); }
    }

    public sealed partial class DBDateTime
    {
        public DBDateTime() { }
        public DBDateTime(DateTime valeur) { Valeur = valeur; }
        public override string ToSQL() => _isNull ? "null" : "convert(DateTime, '" + __valeur.ToString("yyyy-MM-dd HH:mm:ss.fff") + "', 121)";   // DBObject.cs:530-546
    }

    public partial class SqlRigConnection
    {
        /// <summary>SqlRigConnection.selectOneString : la colonne de la premiere ligne, null sans ligne.</summary>
        public string selectOneString(string sql, string colonne) { using (var dr = select(sql)) return dr.Read() ? dr.GetStringValeur(colonne) : null; }
    }

    public sealed class SqlRigConnectionWriteOnly : SqlRigConnection { public SqlRigConnectionWriteOnly(string codeGreffe) : base(RIG.TOOLS.RigGreffe.Connexion(codeGreffe)) { } }

    public sealed partial class SqlRigDataReader
    {
        public string GetStringValeur(string colonne) => dr[colonne] == DBNull.Value ? "" : dr[colonne].ToString();
        public DBInt GetInt(string colonne) { var v = new DBInt(); v.Charger(dr[colonne]); return v; }
    }
}

namespace AmiSystem
{
    /// <summary>L'aller-retour de l'objet EdiMof dans le flux (AmiSerialisation.SerializeObjet / DeserializeObjet) : ici son identifiant et son greffe, la ligne est
    /// relue. Le contenu du flux n'est pas compare ; celui des fichiers l'est.</summary>
    public static class AmiSerialisation
    {
        public static void SerializeObjet(object objet, out MemoryStream ms)
        {
            var m = (RIG.METIER.JUDICIAIRE.EdiMof)objet;
            ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(m.CodeGreffe + ";" + m.EDIMOF_ID_EDIMOF_EDI_MOF.Valeur));
        }
        public static object DeserializeObjet(string texte, Type type)
        {
            var p = texte.Split(';');
            return RIG.METIER.JUDICIAIRE.EdiMof.GetEdiMof(int.Parse(p[1]), p[0]);
        }
    }

    public static class AmiStream { public static string WriteMemoryStreamToString(MemoryStream ms) => System.Text.Encoding.UTF8.GetString(ms.ToArray()); }
}

namespace RIG.METIER.TableRef
{
    using RIG.SQL;

    /// <summary>Une table de reference, lue par son code (TableRefCache : une valeur absente rend null).</summary>
    public abstract class TableRefV2 : LigneV2
    {
        private readonly string greffe;
        protected TableRefV2(string greffe) { this.greffe = greffe; }
        public override string CodeGreffe => greffe;
        protected static T Get<T>(T t, string colonne, string valeur) where T : TableRefV2
            => string.IsNullOrEmpty(valeur) ? null : t.Lire("SELECT * FROM " + t.Table + " WHERE " + colonne + " = " + new DBString(valeur).ToSQL()) ? t : null;
    }

    public sealed class PAYS : TableRefV2
    {
        protected override string Table => "PAYS"; protected override string Cle => "R_PAYS_VALEUR";
        public DBString R_PAYS_CODE_PAYS_2C { get; }
        private PAYS(string g) : base(g) { R_PAYS_CODE_PAYS_2C = Champ("R_PAYS_CODE_PAYS_2C", new DBString()); }
        public static PAYS GetPAYS(string valeur, string greffe) => Get(new PAYS(greffe), "R_PAYS_VALEUR", valeur);
    }

    public sealed class TYPE_VOIE : TableRefV2
    {
        protected override string Table => "TYPE_VOIE"; protected override string Cle => "R_TYPEVOIE_VALEUR";
        public DBString R_TYPEVOIE_LIBELLE_ECRAN { get; }
        private TYPE_VOIE(string g) : base(g) { R_TYPEVOIE_LIBELLE_ECRAN = Champ("R_TYPEVOIE_LIBELLE_ECRAN", new DBString()); }
        public static TYPE_VOIE GetTYPE_VOIE(string valeur, string greffe) => Get(new TYPE_VOIE(greffe), "R_TYPEVOIE_VALEUR", valeur);
    }

    public sealed class CODE_EVE_PRO : TableRefV2
    {
        protected override string Table => "CODE_EVE_PRO"; protected override string Cle => "R_CODEEVEPRO_VALEUR";
        public DBString R_CODEEVEPRO_CODE_EVENEMENT_RCS { get; }
        public DBString R_CODEEVEPRO_CODE_MENTION { get; }
        private CODE_EVE_PRO(string g) : base(g)
        {
            R_CODEEVEPRO_CODE_EVENEMENT_RCS = Champ("R_CODEEVEPRO_CODE_EVENEMENT_RCS", new DBString());
            R_CODEEVEPRO_CODE_MENTION = Champ("R_CODEEVEPRO_CODE_MENTION", new DBString());
        }
        public static CODE_EVE_PRO GetCODE_EVE_PRO(string valeur, string greffe) => Get(new CODE_EVE_PRO(greffe), "R_CODEEVEPRO_VALEUR", valeur);
    }

    public sealed class CODE_EVENEMENT_RCS : TableRefV2
    {
        protected override string Table => "CODE_EVENEMENT_RCS"; protected override string Cle => "R_CODEEVENEM_VALEUR";
        public DBString R_CODEEVENEM_VALEUR { get; }
        public DBBool R_CODEEVENEM_MARQUANT_BDF { get; }
        public DBString R_CODEEVENEM_NUM_BDF { get; }
        public DBString R_CODEEVENEM_DEVELOPPE_EDIT { get; }
        public DBBool R_CODEEVENEM_NAR_BDF { get; }
        private CODE_EVENEMENT_RCS(string g) : base(g)
        {
            R_CODEEVENEM_VALEUR = Champ("R_CODEEVENEM_VALEUR", new DBString());
            R_CODEEVENEM_MARQUANT_BDF = Champ("R_CODEEVENEM_MARQUANT_BDF", new DBBool());
            R_CODEEVENEM_NUM_BDF = Champ("R_CODEEVENEM_NUM_BDF", new DBString());
            R_CODEEVENEM_DEVELOPPE_EDIT = Champ("R_CODEEVENEM_DEVELOPPE_EDIT", new DBString());
            R_CODEEVENEM_NAR_BDF = Champ("R_CODEEVENEM_NAR_BDF", new DBBool());
        }
        public static CODE_EVENEMENT_RCS GetCODE_EVENEMENT_RCS(string valeur, string greffe) => Get(new CODE_EVENEMENT_RCS(greffe), "R_CODEEVENEM_VALEUR", valeur);
    }

    /// <summary>COMMUNE : GetCOMMUNE et CastNomCommune sont le texte de RigMetier\TableRef\COMMUNE.cs (:22-40 et :139-201), sans ses commentaires.</summary>
    public sealed class COMMUNE : TableRefV2
    {
        protected override string Table => "COMMUNE"; protected override string Cle => "R_COMMUNE_ID_COMMN";
        public DBString R_COMMUNE_CODE_INSEE { get; }
        private COMMUNE(string g) : base(g) { R_COMMUNE_CODE_INSEE = Champ("R_COMMUNE_CODE_INSEE", new DBString()); }

        public static string CastNomCommune(string nomCommune)
        {
            nomCommune = nomCommune.Replace("-", " ").Replace("'", " ").Trim();
            nomCommune = Regex.Replace(nomCommune, "[éèëêÉÈÊ]", "e");
            nomCommune = Regex.Replace(nomCommune, "[öôÔÖ]", "o");
            nomCommune = Regex.Replace(nomCommune, "[ïÏïÎ]", "i");
            nomCommune = Regex.Replace(nomCommune, "[çÇ]", "c");
            nomCommune = Regex.Replace(nomCommune, "[œ]", "oe");
            nomCommune = Regex.Replace(nomCommune, "[âÂäÄàÀ]", "a");
            nomCommune = Regex.Replace(nomCommune, "[üùÜÙ]", "u");
            if (nomCommune.StartsWith("ST ")) nomCommune = "SAINT " + nomCommune.Substring(3);
            if (nomCommune.StartsWith("STE ")) nomCommune = "SAINTE " + nomCommune.Substring(4);
            return nomCommune;
        }

        public static COMMUNE GetCOMMUNE(string Nom, string Pays, string Dpt, string Ardt, string codeGreffe)
        {
            if (Nom == "") return null;
            if ((Pays != "FRA") && (Pays != "")) return null;
            Nom = CastNomCommune(Nom);
            if (new Regex("(?i)PARIS [0-9](?-i)").IsMatch(Nom)) { Ardt = Nom.Substring(("PARIS").Length + 1, Nom.Length - ("PARIS").Length - 1).Trim(); Nom = "PARIS"; }
            if (new Regex("(?i)LYON [0-9](?-i)").IsMatch(Nom)) { Ardt = Nom.Substring(("LYON").Length + 1, Nom.Length - ("LYON").Length - 1).Trim(); Nom = "LYON"; }
            if (new Regex("(?i)MARSEILLE [0-9](?-i)").IsMatch(Nom)) { Ardt = Nom.Substring(("MARSEILLE").Length + 1, Nom.Length - ("MARSEILLE").Length - 1).Trim(); Nom = "MARSEILLE"; }
            if (!Nom.Equals("PARIS", StringComparison.InvariantCultureIgnoreCase) && !Nom.Equals("LYON", StringComparison.InvariantCultureIgnoreCase) && !Nom.Equals("MARSEILLE", StringComparison.InvariantCultureIgnoreCase))
                Ardt = "";
            else
            {
                int arrond_int = 1;
                string arrond_str = "";
                try
                {
                    if (!string.IsNullOrEmpty(Ardt))
                    {
                        Match m = Regex.Match(Ardt, "[^0-9]*([0-9]+)");
                        if (m.Success) { arrond_str = m.Groups[1].Value; arrond_int = int.Parse(arrond_str); }
                    }
                }
                catch { }
                Ardt = arrond_str;
                if (Ardt.Length == 0) Ardt = "01";
                if (Ardt.Length == 1) Ardt = "0" + Ardt;
                if (Ardt == "00" || (Nom.Equals("paris", StringComparison.InvariantCultureIgnoreCase) && arrond_int > 20)
                    || (Nom.Equals("lyon", StringComparison.InvariantCultureIgnoreCase) && arrond_int > 9) || (Nom.Equals("marseille", StringComparison.InvariantCultureIgnoreCase) && arrond_int > 16))
                    Ardt = "01";
            }
            string sql;
            if (String.IsNullOrWhiteSpace(Dpt) == false)
            {
                sql = "SELECT top 1 * FROM COMMUNE WHERE R_COMMUNE_COMMUNE = '" + Nom.Replace("'", "''") + "'" +
                    " and left(" + (Dpt.Length == 2 ? "R_COMMUNE_CODE_INSEE" : "R_COMMUNE_CODE_POSTAL") + ", len('" + Dpt.Replace("'", "") + "')) = '" + Dpt.Replace("'", "") + "'" +
                    (Ardt != "" ? " and right(R_COMMUNE_CODE_POSTAL, 2) = '" + Ardt.Replace("'", "") + "'" : "") +
                    " order by case when R_COMMUNE_CODE_PERIME = 0 then 1 else 2 end";
                var c = new COMMUNE(codeGreffe);
                return c.Lire(sql) ? c : null;
            }
            using (var cn = new SqlRigConnection(RIG.TOOLS.RigGreffe.Connexion(codeGreffe)))
            using (var dr = cn.select("SELECT COUNT(*) AS N FROM COMMUNE WHERE R_COMMUNE_COMMUNE = " + new DBString(Nom).ToSQL()))
            {
                dr.Read();
                if (dr.GetIntValeur("N") != 1) return null;
            }
            return Get(new COMMUNE(codeGreffe), "R_COMMUNE_COMMUNE", Nom);
        }
    }
}

namespace RIG.METIER
{
    using RIG.METIER.TableRef;
    using RIG.SQL;

    /// <summary>EDI_BDF (RigMetier\Banque de France\EdiBdf.cs, RigBaseGreffe\GREFFE\EDI_BDF.cs).</summary>
    public sealed class EdiBdf : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "EDI_BDF"; protected override string Cle => "EDIBDF_ID_EDIBDF"; public override string CodeGreffe => greffe;
        public DBInt EDIBDF_NUMFICHIER { get; }
        public DBDateTime EDIBDF_DATE_INSERTION_DANS_FICHIER { get; }
        public DBString EDIBDF_NUM_GESTION { get; }
        public DBString EDIBDF_TYPE_ENTITE { get; }
        public DBString EDIBDF_NUM_SIREN { get; }
        public DBString EDIBDF_CODE_JGT_BDF { get; }
        public DBDateTime EDIBDF_DATE_EFFET_JGT { get; }
        public DBDateTime EDIBDF_DATE_ECH_JGT { get; }
        public DBDateTime EDIBDF_DATE_CESS_PAIEMENT { get; }
        public DBString EDIBDF_NUM_PC { get; }
        public DBString EDIBDF_CODE_ACTION { get; }
        public DBString EDIBDF_NARRATIF_JGT { get; }
        public DBString EDIBDF_CODE_EVE_PRO_RIG { get; }
        private EdiBdf(string g)
        {
            greffe = g;
            Champ("EDIBDF_ID_EDIBDF", new DBInt());
            EDIBDF_NUMFICHIER = Champ("EDIBDF_NUMFICHIER", new DBInt());
            EDIBDF_DATE_INSERTION_DANS_FICHIER = Champ("EDIBDF_DATE_INSERTION_DANS_FICHIER", new DBDateTime());
            EDIBDF_NUM_GESTION = Champ("EDIBDF_NUM_GESTION", new DBString(10));
            EDIBDF_TYPE_ENTITE = Champ("EDIBDF_TYPE_ENTITE", new DBString(1));
            EDIBDF_NUM_SIREN = Champ("EDIBDF_NUM_SIREN", new DBString(9));
            EDIBDF_CODE_JGT_BDF = Champ("EDIBDF_CODE_JGT_BDF", new DBString(3));
            EDIBDF_DATE_EFFET_JGT = Champ("EDIBDF_DATE_EFFET_JGT", new DBDateTime());
            EDIBDF_DATE_ECH_JGT = Champ("EDIBDF_DATE_ECH_JGT", new DBDateTime());
            EDIBDF_DATE_CESS_PAIEMENT = Champ("EDIBDF_DATE_CESS_PAIEMENT", new DBDateTime());
            EDIBDF_NUM_PC = Champ("EDIBDF_NUM_PC", new DBString(10));
            EDIBDF_CODE_ACTION = Champ("EDIBDF_CODE_ACTION", new DBString(1));
            EDIBDF_NARRATIF_JGT = Champ("EDIBDF_NARRATIF_JGT", new DBString(2000));
            EDIBDF_CODE_EVE_PRO_RIG = Champ("EDIBDF_CODE_EVE_PRO_RIG", new DBString(10));
        }
        public static EdiBdf GetEdiBdf(int id, string g) { var e = new EdiBdf(g); return e.Lire("SELECT * FROM EDI_BDF WHERE EDIBDF_ID_EDIBDF = " + id) ? e : null; }
    }

    /// <summary>ADRESSE_BASE (RigMetier\ADRESSE\AdresseBase.cs).</summary>
    public sealed class AdresseBase : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "ADRESSE_BASE"; protected override string Cle => "ADRBS_ID_ADRBS"; public override string CodeGreffe => greffe;
        public DBString ADRBS_NUM_VOIE { get; }
        public DBString ADRBS_TYPE_VOIE { get; }
        public DBString ADRBS_NOM_VOIE { get; }
        public DBString ADRBS_CODE_POSTAL { get; }
        public DBString ADRBS_LOCALITE_POSTALE { get; }
        public DBString ADRBS_CODE_INSEE { get; }
        public DBString ADRBS_PAYS { get; }
        private AdresseBase(string g)
        {
            greffe = g;
            ADRBS_NUM_VOIE = Champ("ADRBS_NUM_VOIE", new DBString());
            ADRBS_TYPE_VOIE = Champ("ADRBS_TYPE_VOIE", new DBString());
            ADRBS_NOM_VOIE = Champ("ADRBS_NOM_VOIE", new DBString());
            ADRBS_CODE_POSTAL = Champ("ADRBS_CODE_POSTAL", new DBString());
            ADRBS_LOCALITE_POSTALE = Champ("ADRBS_LOCALITE_POSTALE", new DBString());
            ADRBS_CODE_INSEE = Champ("ADRBS_CODE_INSEE", new DBString());
            ADRBS_PAYS = Champ("ADRBS_PAYS", new DBString());
        }
        public TYPE_VOIE TypeVoie => TYPE_VOIE.GetTYPE_VOIE(ADRBS_TYPE_VOIE.Valeur, greffe);
        public PAYS Pays => PAYS.GetPAYS(ADRBS_PAYS.Valeur, greffe);
        public static AdresseBase GetAdresseBase(int id, string g) { var a = new AdresseBase(g); return a.Lire("SELECT * FROM ADRESSE_BASE WHERE ADRBS_ID_ADRBS = " + id) ? a : null; }
    }

    /// <summary>INSCRIT_PP (RigMetier\_Dossier\InscritPP.cs : Adresse :132-147, CommuneNaissance :166-181, PaysNaissance :200-215, LieuNaissance :317).</summary>
    public sealed class InscritPP : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "INSCRIT_PP"; protected override string Cle => "INSPP_ID_INSPP"; public override string CodeGreffe => greffe;
        public DBString INSPP_CIVILITE { get; }
        public DBString INSPP_PATRONYME { get; }
        public DBString INSPP_PRENOMS_ETAT_CIVIL { get; }
        public DBString INSPP_PRENOM_USAGE { get; }
        public DBString INSPP_NOM_USAGE { get; }
        public DBDateTime INSPP_DATE_NAISSANCE { get; }
        public DBString INSPP_DATE_NAISSANCE_NC { get; }
        public DBString INSPP_PAYS { get; }
        public DBString INSPP_LIEU_NAISSANCE { get; }
        public DBString INSPP_DEPARTEMENT_NAISS { get; }
        public DBString INSPP_ARROND_NAISSANCE { get; }
        public DBInt INSPP_ID_ADRBS { get; }
        private InscritPP(string g)
        {
            greffe = g;
            INSPP_CIVILITE = Champ("INSPP_CIVILITE", new DBString());
            INSPP_PATRONYME = Champ("INSPP_PATRONYME", new DBString());
            INSPP_PRENOMS_ETAT_CIVIL = Champ("INSPP_PRENOMS_ETAT_CIVIL", new DBString());
            INSPP_PRENOM_USAGE = Champ("INSPP_PRENOM_USAGE", new DBString());
            INSPP_NOM_USAGE = Champ("INSPP_NOM_USAGE", new DBString());
            INSPP_DATE_NAISSANCE = Champ("INSPP_DATE_NAISSANCE", new DBDateTime());
            INSPP_DATE_NAISSANCE_NC = Champ("INSPP_DATE_NAISSANCE_NC", new DBString());
            INSPP_PAYS = Champ("INSPP_PAYS", new DBString());
            INSPP_LIEU_NAISSANCE = Champ("INSPP_LIEU_NAISSANCE", new DBString());
            INSPP_DEPARTEMENT_NAISS = Champ("INSPP_DEPARTEMENT_NAISS", new DBString());
            INSPP_ARROND_NAISSANCE = Champ("INSPP_ARROND_NAISSANCE", new DBString());
            INSPP_ID_ADRBS = Champ("INSPP_ID_ADRBS", new DBInt());
        }
        public AdresseBase Adresse => INSPP_ID_ADRBS.isNull ? null : AdresseBase.GetAdresseBase(INSPP_ID_ADRBS.Valeur, greffe);
        public COMMUNE CommuneNaissance => COMMUNE.GetCOMMUNE(INSPP_LIEU_NAISSANCE.Valeur, INSPP_PAYS.Valeur, INSPP_DEPARTEMENT_NAISS.Valeur, INSPP_ARROND_NAISSANCE.Valeur, greffe);
        public PAYS PaysNaissance => PAYS.GetPAYS(INSPP_PAYS.Valeur, greffe);
        public string LieuNaissance => INSPP_LIEU_NAISSANCE.Valeur;
        public static InscritPP GetInscritPP(int id, string g) => De("INSPP_ID_INSPP = " + id, g);
        internal static InscritPP De(string filtre, string g) { var i = new InscritPP(g); return i.Lire("SELECT * FROM INSCRIT_PP WHERE " + filtre) ? i : null; }
    }

    /// <summary>NON_INSCRIT (RigMetier\_Dossier\NonInscrit.cs).</summary>
    public sealed class NonInscrit : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "NON_INSCRIT"; protected override string Cle => "NINSC_ID_NINSC"; public override string CodeGreffe => greffe;
        public DBString NINSC_DENOMINATION { get; }
        public DBString NINSC_CIVILITE { get; }
        public DBString NINSC_PATRONYME { get; }
        public DBString NINSC_PRENOMS { get; }
        public DBString NINSC_NOM_USAGE { get; }
        public DBDateTime NINSC_DATE_NAISSANCE { get; }
        public DBString NINSC_DATE_NAISSANCE_NC { get; }
        public DBString NINSC_PAYS { get; }
        public DBString NINSC_LIEU_NAISSANCE { get; }
        public DBString NINSC_DEPARTEMENT_NAISS { get; }
        public DBString NINSC_ARROND_NAISSANCE { get; }
        private NonInscrit(string g)
        {
            greffe = g;
            NINSC_DENOMINATION = Champ("NINSC_DENOMINATION", new DBString());
            NINSC_CIVILITE = Champ("NINSC_CIVILITE", new DBString());
            NINSC_PATRONYME = Champ("NINSC_PATRONYME", new DBString());
            NINSC_PRENOMS = Champ("NINSC_PRENOMS", new DBString());
            NINSC_NOM_USAGE = Champ("NINSC_NOM_USAGE", new DBString());
            NINSC_DATE_NAISSANCE = Champ("NINSC_DATE_NAISSANCE", new DBDateTime());
            NINSC_DATE_NAISSANCE_NC = Champ("NINSC_DATE_NAISSANCE_NC", new DBString());
            NINSC_PAYS = Champ("NINSC_PAYS", new DBString());
            NINSC_LIEU_NAISSANCE = Champ("NINSC_LIEU_NAISSANCE", new DBString());
            NINSC_DEPARTEMENT_NAISS = Champ("NINSC_DEPARTEMENT_NAISS", new DBString());
            NINSC_ARROND_NAISSANCE = Champ("NINSC_ARROND_NAISSANCE", new DBString());
        }
        public COMMUNE CommuneNaissance => COMMUNE.GetCOMMUNE(NINSC_LIEU_NAISSANCE.Valeur, NINSC_PAYS.Valeur, NINSC_DEPARTEMENT_NAISS.Valeur, NINSC_ARROND_NAISSANCE.Valeur, greffe);
        public PAYS PaysNaissance => PAYS.GetPAYS(NINSC_PAYS.Valeur, greffe);
        public static NonInscrit GetNonInscrit(int id) { var n = new NonInscrit(RIG.TOOLS.Common.CodeGreffeRig); return n.Lire("SELECT * FROM NON_INSCRIT WHERE NINSC_ID_NINSC = " + id) ? n : null; }
    }

    public sealed partial class DossierRCS
    {
        public DBDateTime DSSRC_DATE_IMMAT { get; private set; }
        public DBDateTime DSSRC_DATE_RADIATION { get; private set; }
        partial void Completer()
        {
            DSSRC_DATE_IMMAT = Champ("DSSRC_DATE_IMMAT", new DBDateTime());
            DSSRC_DATE_RADIATION = Champ("DSSRC_DATE_RADIATION", new DBDateTime());
        }

        /// <summary>DossierRCS.cs:599-615 et Metier.cs:324-350 : la denomination d'usage de l'inscrit PM, sinon civilite, nom d'usage (ou patronyme), prenom, ne(e).</summary>
        public string Designation
        {
            get
            {
                var cn = RIG.TOOLS.RigGreffe.GetGreffe(CodeGreffe).GlobalSqlRigConnection();
                var pm = cn.selectOneString("SELECT INSPM_DENOMINATION_USAGE FROM INSCRIT_PM WHERE INSPM_ID_DSRCS = " + DSSRC_ID_DSRCS.Valeur, "INSPM_DENOMINATION_USAGE");
                if (pm != null) return pm;
                var p = InscritPP.De("INSPP_ID_DSRCS = " + DSSRC_ID_DSRCS.Valeur, CodeGreffe);
                if (p == null) return "";
                string abrege = null, ne = " né(e) ";
                using (var dr = cn.select("SELECT R_CIVILITE_ABREGE_EDIT, R_CIVILITE_SEXE_MASCULIN, R_CIVILITE_SEXE_FEMININ FROM CIVILITE WHERE R_CIVILITE_VALEUR = " + p.INSPP_CIVILITE.ToSQL()))
                    if (dr.Read())
                    {
                        abrege = p.INSPP_CIVILITE.Valeur == "PM" || p.INSPP_CIVILITE.Valeur == "ND" ? "" : dr.GetStringValeur("R_CIVILITE_ABREGE_EDIT");
                        ne = dr.GetStringValeur("R_CIVILITE_SEXE_MASCULIN") == "True" ? " né " : dr.GetStringValeur("R_CIVILITE_SEXE_FEMININ") == "True" ? " née " : ne;
                    }
                var usage = p.INSPP_NOM_USAGE.isNull ? p.INSPP_PATRONYME.Valeur : p.INSPP_NOM_USAGE.Valeur;
                var patro = p.INSPP_PATRONYME.isNull ? p.INSPP_NOM_USAGE.Valeur : p.INSPP_PATRONYME.Valeur;
                var prenom = p.INSPP_PRENOM_USAGE.isNull ? p.INSPP_PRENOMS_ETAT_CIVIL.Valeur : p.INSPP_PRENOM_USAGE.Valeur;
                return (abrege == null ? "" : abrege + " ") + (usage + " " + prenom + (patro != usage ? ne + patro : "")).Trim();
            }
        }
    }

    public sealed class InscriptionRCS : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "INSCRIPTION_RCS"; protected override string Cle => "INSRC_ID_INSRC"; public override string CodeGreffe => greffe;
        public DBDateTime INSRC_DATE_FORMALITE { get; }
        public DBString INSRC_NUM_CHRONO { get; }
        private InscriptionRCS(string g) { greffe = g; INSRC_DATE_FORMALITE = Champ("INSRC_DATE_FORMALITE", new DBDateTime()); INSRC_NUM_CHRONO = Champ("INSRC_NUM_CHRONO", new DBString()); }
        public static InscriptionRCS GetInscriptionRCS(int id, string g, object parent) { var i = new InscriptionRCS(g); return i.Lire("SELECT * FROM INSCRIPTION_RCS WHERE INSRC_ID_INSRC = " + id) ? i : null; }
    }

    /// <summary>Demande : une variable jamais remplie des deux correctifs.</summary>
    public sealed class Demande { }
}

namespace RIG.METIER.JUDICIAIRE
{
    using RIG.SQL;

    /// <summary>EDI_MOF (RigMetier\JUDICIAIRE\EdiMof.cs, RigBaseGreffe\GREFFE\EDI_MOF.cs).</summary>
    public sealed class EdiMof : LigneV2
    {
        private readonly string greffe;
        protected override string Table => "EDI_MOF"; protected override string Cle => "EDIMOF_ID_EDIMOF"; public override string CodeGreffe => greffe;
        public DBInt EDIMOF_ID_EDIMOF_EDI_MOF { get; }
        public DBString EDIMOF_NUM_PC { get; }
        public DBString EDIMOF_NUM_GESTION { get; }
        public DBInt EDIMOF_ID_EVEPRO { get; }
        public DBString EDIMOF_CODE_EVE_PRO { get; }
        public DBDateTime EDIMOF_DATE_EFFET { get; }
        public DBString EDIMOF_TYPE_MOF { get; }
        public DBString EDIMOF_TEXTE_MOF { get; }
        public DBBool EDIMOF_XML_GENERE { get; }
        public DBDateTime EDIMOF_DATE_JUGEMENT { get; }
        public DBString EDIMOF_DUREE_MENTION { get; }
        public DBDateTime EDIMOF_DATE_EXTRACTION { get; }
        private EdiMof(string g)
        {
            greffe = g;
            EDIMOF_ID_EDIMOF_EDI_MOF = Champ("EDIMOF_ID_EDIMOF", new DBInt());
            EDIMOF_NUM_PC = Champ("EDIMOF_NUM_PC", new DBString());
            EDIMOF_NUM_GESTION = Champ("EDIMOF_NUM_GESTION", new DBString());
            EDIMOF_ID_EVEPRO = Champ("EDIMOF_ID_EVEPRO", new DBInt());
            EDIMOF_CODE_EVE_PRO = Champ("EDIMOF_CODE_EVE_PRO", new DBString());
            EDIMOF_DATE_EFFET = Champ("EDIMOF_DATE_EFFET", new DBDateTime());
            EDIMOF_TYPE_MOF = Champ("EDIMOF_TYPE_MOF", new DBString());
            EDIMOF_TEXTE_MOF = Champ("EDIMOF_TEXTE_MOF", new DBString());
            EDIMOF_XML_GENERE = Champ("EDIMOF_XML_GENERE", new DBBool());
            EDIMOF_DATE_JUGEMENT = Champ("EDIMOF_DATE_JUGEMENT", new DBDateTime());
            EDIMOF_DUREE_MENTION = Champ("EDIMOF_DUREE_MENTION", new DBString());
            EDIMOF_DATE_EXTRACTION = Champ("EDIMOF_DATE_EXTRACTION", new DBDateTime());
        }
        public static EdiMof GetEdiMof(int id, string g) { var e = new EdiMof(g); return e.Lire("SELECT * FROM EDI_MOF WHERE EDIMOF_ID_EDIMOF = " + id) ? e : null; }
    }
}

namespace RIG.EDI
{
    using RIG.SQL;

    public interface IEdiSortantConstructionFichierMonoGreffe { }

    /// <summary>EDI_SORTANT_GREFFE : l'heure de depart des MOF / ROF (EDSOGR_IDENTIFIANT) ; ici l'heure courante, pour jouer le banc a toute heure.</summary>
    public sealed class EdiSortantGreffe
    {
        public DBString EDSOGR_CODE_GREFFE { get; } = new DBString();
        public DBString EDSOGR_IDENTIFIANT { get; } = new DBString();
    }

    public abstract partial class EdiSortant
    {
        public List<EdiSortantGreffe> EdiSortantGreffes => GreffesActifs.Select(g =>
        {
            var e = new EdiSortantGreffe();
            e.EDSOGR_CODE_GREFFE.Valeur = g;
            e.EDSOGR_IDENTIFIANT.Valeur = Math.Max(1, DateTime.Now.Hour).ToString();
            return e;
        }).ToList();

        public virtual bool EnvoyerFichier(FichierSortant ficsor) => throw new NotSupportedException("Aucun envoi dans le banc.");
    }

    public sealed partial class FichierSortant
    {
        public bool FICSOR_FICHIERSetFile(MemoryStream ms, SqlRigConnection cnx)
        {
            using (var cmd = cnx.Commande("UPDATE FICHIER_SORTANT SET FICSOR_FICHIER = @f WHERE FICSOR_ID_FICSOR = @id"))
            {
                cmd.Parameters.Add("@f", System.Data.SqlDbType.VarBinary, -1).Value = ms.ToArray();
                cmd.Parameters.AddWithValue("@id", FICSOR_ID_FICSOR_FICHIER_SORTANT.Valeur);
                return cmd.ExecuteNonQuery() == 1;
            }
        }
    }
}

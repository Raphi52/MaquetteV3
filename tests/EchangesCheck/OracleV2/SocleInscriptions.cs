// Le programme et le socle d'OracleInscriptions.proj : la réponse des inscriptions en masse par le code de RIG v2.
//   OracleInscriptions <connexion RIG_DEV, lue> <connexion de la base EDI jetable> <lots, séparés par des virgules>
// Les classes de RigMetier (Inscription\INS_M, Inscription, ADRESSE, TableRef) réduites aux champs que l'échange lit, avec LEURS requêtes (triées comme les leurs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RIG.SQL;
using RIG.TOOLS;

internal static class ProgrammeInscriptions
{
    private static int Main(string[] args)
    {
        try
        {
            RigGreffe.Inscrire("3801", args[0]);
            RigGreffe.Inscrire(Common.CodeGreffeEdi, args[1]);
            RIG.EDI.EdiSortant.Actifs = new List<string> { "3801" };
            RIG.EDI.EdiSortant.CftIdf = "GPOREAMI";
            Common.Tmp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            var echange = new RIG.EDI.EdiInscription.EdiInscriptionInsMEdiSortant("INS_M");
            var faits = args[2].Split(',').Count(lot => echange.ExtraireRig("3801", int.Parse(lot)));
            Console.WriteLine("extraits=" + faits + " fichiers=" + echange.ConstruireFichier());
            Directory.Delete(Common.Tmp, true);
            return 0;
        }
        catch (Exception e) { Console.WriteLine("ECHEC du temoin V2 : " + e); return 1; }
    }
}

namespace RIG.SQL
{
    public sealed class DBDecimal : DBModel<decimal>
    {
        public override void Charger(object valeur) { if (valeur == null || valeur == DBNull.Value) isNull = true; else Valeur = Convert.ToDecimal(valeur); }
    }
}

namespace RIG.EDI
{
    internal static class FluxEnErreur
    {
        public static void SetErreurExtraction(this FluxSortant flux, string classe, string methode, string message, params object[] args)
        {
            flux.FLUSOR_ETAT.Valeur = (int)FluxSortantEtat.ExtractionErreur;
            flux.FLUSOR_ERREUR.Valeur = message;
        }
    }
}

namespace RIG.METIER
{
    using RIG.METIER.TableRef;

    /// <summary>Une ligne lue de RIG_DEV ; rien ne s'y écrit.</summary>
    public abstract class LigneLue : LigneV2
    {
        protected override string Table => throw new NotSupportedException();
        protected override string Cle => throw new NotSupportedException();
        public override string CodeGreffe => "3801";
        protected DBString S(string c) => Champ(c, new DBString());
        protected DBInt I(string c) => Champ(c, new DBInt());
        protected DBDateTime D(string c) => Champ(c, new DBDateTime());
        protected DBDecimal M(string c) => Champ(c, new DBDecimal());

        internal static T Une<T>(string requete) where T : LigneLue, new() => Toutes<T>(requete).FirstOrDefault();
        internal static List<T> Toutes<T>(string requete) where T : LigneLue, new()
        {
            var lues = new List<T>();
            using (var cn = new SqlRigConnection(RigGreffe.Connexion("3801")))
            using (var dr = cn.select(requete))
                while (dr.Read()) { var t = new T(); t.Charger(dr); lues.Add(t); }
            return lues;
        }
        /// <summary>L'état « émis » et le fichier de départ ne s'écrivent pas dans RIG_DEV.</summary>
        public new void Sauve(SqlRigConnection cnx) { }
    }

    public enum EdiImLotEtatTraitement { A, T, V, F, E }
    public enum EdiImInscriptionEtatTraitement { A, N, V }

    public sealed class EdiImLot : LigneLue
    {
        public DBInt IMLOT_ID_IMLOT, IMLOT_ID_IMCRN, IMLOT_ID_TRANSMISSION_DEPART;
        public DBString IMLOT_NUMERO_EDI, IMLOT_NUMERO_FACTURE, IMLOT_ETAT_TRAITEMENT;
        public EdiImLot()
        {
            (IMLOT_ID_IMLOT, IMLOT_ID_IMCRN, IMLOT_ID_TRANSMISSION_DEPART) = (I("IMLOT_ID_IMLOT"), I("IMLOT_ID_IMCRN"), I("IMLOT_ID_TRANSMISSION_DEPART"));
            (IMLOT_NUMERO_EDI, IMLOT_NUMERO_FACTURE, IMLOT_ETAT_TRAITEMENT) = (S("IMLOT_NUMERO_EDI"), S("IMLOT_NUMERO_FACTURE"), S("IMLOT_ETAT_TRAITEMENT"));
        }
        public static EdiImLot GetEdiImLot(int id, string greffe) => Une<EdiImLot>("SELECT * FROM EDI_IM_LOT WHERE IMLOT_ID_IMLOT = " + id);
        public EdiImCreancier EdiImCreancier => Une<EdiImCreancier>("SELECT * FROM EDI_IM_CREANCIER WHERE IMCRN_ID_IMCRN = " + IMLOT_ID_IMCRN.Valeur);
        // L'ordre des lignes d'un même état n'est pas dit par la V2 : l'identifiant le fixe, pour comparer le fichier entier.
        public List<EdiImInscription> EdiImInscriptions => Toutes<EdiImInscription>("SELECT * FROM EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT = " + IMLOT_ID_IMLOT.Valeur + " ORDER BY IMINS_ETAT_TRAITEMENT DESC, IMINS_ID_IMINS");
    }

    public sealed class EdiImCreancier : LigneLue
    {
        public DBString IMCRN_NUMERO_EDI;
        public EdiImCreancier() { IMCRN_NUMERO_EDI = S("IMCRN_NUMERO_EDI"); }
    }

    public sealed class EdiImInscription : LigneLue
    {
        public DBInt IMINS_ID_IMINS, IMINS_ID_INSCR;
        public DBString IMINS_NUMERO_EDI, IMINS_ETAT_TRAITEMENT, IMINS_REFERENCE_CONTRAT, IMINS_MOTIF_REJET, IMINS_TYPE_INSCRIPTION, IMINS_NUM_INSCRIPTION, IMINS_DESCRIPTION_BIEN, IMINS_MONNAIE;
        public DBDateTime IMINS_DATE_INSCRIPTION, IMINS_DATE_EXPIRATION;
        public DBDecimal IMINS_MONTANT_TOTAL;
        public EdiImInscription()
        {
            (IMINS_ID_IMINS, IMINS_ID_INSCR, IMINS_MONTANT_TOTAL) = (I("IMINS_ID_IMINS"), I("IMINS_ID_INSCR"), M("IMINS_MONTANT_TOTAL"));
            (IMINS_NUMERO_EDI, IMINS_ETAT_TRAITEMENT, IMINS_REFERENCE_CONTRAT, IMINS_MOTIF_REJET) = (S("IMINS_NUMERO_EDI"), S("IMINS_ETAT_TRAITEMENT"), S("IMINS_REFERENCE_CONTRAT"), S("IMINS_MOTIF_REJET"));
            (IMINS_TYPE_INSCRIPTION, IMINS_NUM_INSCRIPTION, IMINS_DESCRIPTION_BIEN, IMINS_MONNAIE) = (S("IMINS_TYPE_INSCRIPTION"), S("IMINS_NUM_INSCRIPTION"), S("IMINS_DESCRIPTION_BIEN"), S("IMINS_MONNAIE"));
            (IMINS_DATE_INSCRIPTION, IMINS_DATE_EXPIRATION) = (D("IMINS_DATE_INSCRIPTION"), D("IMINS_DATE_EXPIRATION"));
        }
        public EdiImInscriptionEtatTraitement EtatTraitement => (EdiImInscriptionEtatTraitement)Enum.Parse(typeof(EdiImInscriptionEtatTraitement), IMINS_ETAT_TRAITEMENT.Valeur);
        public List<EdiImDebiteur> ImDebiteurs => Toutes<EdiImDebiteur>("SELECT * FROM EDI_IM_DEBITEUR WHERE IMDEB_ID_IMINS = " + IMINS_ID_IMINS.Valeur);
        public Inscription Inscription => Une<Inscription>("SELECT * FROM INSCRIPTION WHERE INEDT_ID_INSCR = " + IMINS_ID_INSCR.Valeur);
    }

    public sealed class EdiImDebiteur : LigneLue
    {
        public DBString IMDEB_NUM_SIREN, IMDEB_CIVILITE, IMDEB_DENOMINATION, IMDEB_PATRONYME, IMDEB_PRENOMS, IMDEB_NUMERO_EDI, IMDEB_ACTIVITE, IMDEB_LIBELLE_FORME_JURI, IMDEB_FORME_JURIDIQUE_UTI;
        public DBInt IMDEB_ID_ADRBS;
        public EdiImDebiteur()
        {
            (IMDEB_NUM_SIREN, IMDEB_CIVILITE, IMDEB_DENOMINATION, IMDEB_PATRONYME, IMDEB_PRENOMS) = (S("IMDEB_NUM_SIREN"), S("IMDEB_CIVILITE"), S("IMDEB_DENOMINATION"), S("IMDEB_PATRONYME"), S("IMDEB_PRENOMS"));
            (IMDEB_NUMERO_EDI, IMDEB_ACTIVITE, IMDEB_LIBELLE_FORME_JURI, IMDEB_FORME_JURIDIQUE_UTI) = (S("IMDEB_NUMERO_EDI"), S("IMDEB_ACTIVITE"), S("IMDEB_LIBELLE_FORME_JURI"), S("IMDEB_FORME_JURIDIQUE_UTI"));
            IMDEB_ID_ADRBS = I("IMDEB_ID_ADRBS");
        }
        public AdresseBase Adresse => IMDEB_ID_ADRBS.isNull ? null : AdresseBase.Lire(IMDEB_ID_ADRBS.Valeur);
    }

    public sealed class Inscription : LigneLue
    {
        public DBInt INEDT_ID_INSCR, INEDT_ID_CNEND;
        public DBString INEDT_NUM_INSCRIPTION;
        public DBDateTime INEDT_DATE_INSCRIPTION;
        public Inscription() { (INEDT_ID_INSCR, INEDT_ID_CNEND, INEDT_NUM_INSCRIPTION, INEDT_DATE_INSCRIPTION) = (I("INEDT_ID_INSCR"), I("INEDT_ID_CNEND"), S("INEDT_NUM_INSCRIPTION"), D("INEDT_DATE_INSCRIPTION")); }
        public List<DebiteurEnd> DebiteursEnd => Toutes<DebiteurEnd>("SELECT * FROM DEBITEUR_END WHERE DBEND_ID_INSCR = " + INEDT_ID_INSCR.Valeur);
        public List<BienConcerne> BiensConcerne => Toutes<BienConcerne>("SELECT * FROM BIEN_CONCERNE WHERE BNCNC_ID_INSCR = " + INEDT_ID_INSCR.Valeur + " ORDER BY BNCNC_NUM_ORDRE");
        public CreanceEnd CreanceEndettement => INEDT_ID_CNEND.isNull ? null : Une<CreanceEnd>("SELECT * FROM CREANCE_END WHERE CNEND_ID_CNEND = " + INEDT_ID_CNEND.Valeur);
    }

    public sealed class DebiteurEnd : LigneLue
    {
        public DBString DBEND_NUM_SIREN, DBEND_CIVILITE, DBEND_DENOMINATION, DBEND_PATRONYME, DBEND_PRENOMS;
        public DBInt DBEND_ID_ADRBS;
        public DebiteurEnd()
        {
            (DBEND_NUM_SIREN, DBEND_CIVILITE, DBEND_DENOMINATION, DBEND_PATRONYME, DBEND_PRENOMS) = (S("DBEND_NUM_SIREN"), S("DBEND_CIVILITE"), S("DBEND_DENOMINATION"), S("DBEND_PATRONYME"), S("DBEND_PRENOMS"));
            DBEND_ID_ADRBS = I("DBEND_ID_ADRBS");
        }
        public AdresseBase Adresse => DBEND_ID_ADRBS.isNull ? null : AdresseBase.Lire(DBEND_ID_ADRBS.Valeur);
    }

    public sealed class BienConcerne : LigneLue
    {
        public DBString BNCNC_DESCRIPTION;
        public BienConcerne() { BNCNC_DESCRIPTION = S("BNCNC_DESCRIPTION"); }
    }

    public sealed class CreanceEnd : LigneLue
    {
        public DBDecimal CNEND_MONTANT_TOTAL;
        public DBString CNEND_MONNAIE;
        public DBDateTime CNEND_DATE_EXPIRATION;
        public CreanceEnd() { (CNEND_MONTANT_TOTAL, CNEND_MONNAIE, CNEND_DATE_EXPIRATION) = (M("CNEND_MONTANT_TOTAL"), S("CNEND_MONNAIE"), D("CNEND_DATE_EXPIRATION")); }
    }

    public sealed class AdresseBase : LigneLue
    {
        public DBString ADRBS_PRE_ADRESSE, ADRBS_SUITE_ADRESSE, ADRBS_NUM_VOIE, ADRBS_COMPLEMENT_NO, ADRBS_TYPE_VOIE, ADRBS_NOM_VOIE, ADRBS_CODE_POSTAL, ADRBS_LOCALITE_POSTALE;
        public AdresseBase()
        {
            (ADRBS_PRE_ADRESSE, ADRBS_SUITE_ADRESSE, ADRBS_NUM_VOIE, ADRBS_COMPLEMENT_NO) = (S("ADRBS_PRE_ADRESSE"), S("ADRBS_SUITE_ADRESSE"), S("ADRBS_NUM_VOIE"), S("ADRBS_COMPLEMENT_NO"));
            (ADRBS_TYPE_VOIE, ADRBS_NOM_VOIE, ADRBS_CODE_POSTAL, ADRBS_LOCALITE_POSTALE) = (S("ADRBS_TYPE_VOIE"), S("ADRBS_NOM_VOIE"), S("ADRBS_CODE_POSTAL"), S("ADRBS_LOCALITE_POSTALE"));
        }
        internal static AdresseBase Lire(int id) => Une<AdresseBase>("SELECT * FROM ADRESSE_BASE WHERE ADRBS_ID_ADRBS = " + id);
        public TYPE_VOIE TypeVoie => ADRBS_TYPE_VOIE.isNull ? null : TYPE_VOIE.GetTYPE_VOIE(ADRBS_TYPE_VOIE.Valeur, "3801", null, false);
        // EdiInscription.CreateAdresseBase, de la réception, n'est pas joué par ce témoin.
        public static AdresseBase CreateAdresseBase(params object[] args) => throw new NotSupportedException();
    }
}

namespace RIG.METIER.TableRef
{
    public sealed class TYPE_VOIE : LigneLue
    {
        public DBString R_TYPEVOIE_VALEUR;
        public TYPE_VOIE() { R_TYPEVOIE_VALEUR = S("R_TYPEVOIE_VALEUR"); }
        public static TYPE_VOIE GetTYPE_VOIE(string code, string greffe, object parent, bool valide) => Une<TYPE_VOIE>("SELECT * FROM TYPE_VOIE WHERE R_TYPEVOIE_VALEUR = " + new DBString(code).ToSQL());
        public static TYPE_VOIE GetTypeVoieByTypeVoieInsMInsS(string code, string greffe) => throw new NotSupportedException();
        public static TYPE_VOIE GetTypeVoieByLibelleEcran(string libelle, string greffe) => throw new NotSupportedException();
    }

    public sealed class TYPE_INSCRIPTION : LigneLue
    {
        public DBString R_TYPEINSCRI_PARIS;
        public TYPE_INSCRIPTION() { R_TYPEINSCRI_PARIS = S("R_TYPEINSCRI_PARIS"); }
        public static TYPE_INSCRIPTION GetTYPE_INSCRIPTION(string code, string greffe) => Une<TYPE_INSCRIPTION>("SELECT * FROM TYPE_INSCRIPTION WHERE R_TYPEINSCRI_VALEUR = " + new DBString(code).ToSQL());
    }

    public sealed class FORME_JURIDIQUE_UTI : LigneLue
    {
        public DBString R_FORMEJURID_EXPERIAN;
        public FORME_JURIDIQUE_UTI() { R_FORMEJURID_EXPERIAN = S("R_FORMEJURID_EXPERIAN"); }
        public static FORME_JURIDIQUE_UTI GetFORME_JURIDIQUE_UTI(string code, string greffe) => Une<FORME_JURIDIQUE_UTI>("SELECT * FROM FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = " + new DBString(code).ToSQL());
    }
}

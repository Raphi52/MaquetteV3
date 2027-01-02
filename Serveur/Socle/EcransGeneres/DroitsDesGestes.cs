namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LE DROIT RIG v2 DE CHAQUE ECRAN GENERE, EXIGE PAR LES ROUTES DES GESTES ET DES LOTS (lot 20 du plan-78e3a1ea, 20/12/2026).
//
// LA REGLE DE LA V2 : un ecran (une DLL, un outil d'Expresso, un processus VB6) ne s'ouvre que depuis une entree du menu de RIG v2
// (dbo.PROCESSUS_ET_FONCTIONALITE), et l'accueil n'execute l'entree que si l'agent a la fonction de son code :
// D:\RigApplication\Source\RIG\EXE\Accueil\RigClientAccueil\Formulaires\FormRigClientAccueil.cs:1925 (ALaFonctionnalite(codeProcessus)),
// sinon « Vous n'êtes pas autorisé à exécuter le processus '<code>'. » (:1947 ; l'ancien accueil FORM_ACCUEIL.cs:1619 et :1630, meme regle).
// Sans l'ecran, aucun de ses gestes : la V3 exige donc ce droit avant de jouer un geste ou un lot (ModuleEcransGeneres), par
// ServiceDroits.VerifierAsync (soc.Droit : roles, ancien systeme, menus de comptabilite -- le calcul de ALaFonctionnalite). Refus : 403
// avec ce motif, l'ecrivain n'est pas joue (rien d'ecrit, rien au journal) ; « Vérifier » aussi (la V2 n'ouvre pas l'ecran).
//
// LA FONCTION D'UN ECRAN = le code (PROCF_CODE_PROC) de l'entree du menu V2 qui l'ouvre :
//  - une DLL : l'entree dont PROCF_DLL = <procedure>.dll ; la source citee est la ligne ou la DLL pose ce code (MetierCodeProcessus),
//    ou « menu » quand la DLL ne le pose pas (ou en pose un autre) : alors seule la ligne de RIG_DEV fait foi (lue le 20/12/2026) ;
//  - un outil d'Expresso (Rig_Factu_Expresso.exe, lance avec frm=<code>) : la cle de frmLeft.frm qui ouvre sa fenetre ; Expresso
//    controle en plus son menu (ModGeneral.bas:237, EXPRESSO_DROITS), que la reprise a mis dans soc.Droit (origine « comptabilite ») ;
//  - un processus VB6 (formalite) : son code au menu (« menu »).
// Plusieurs entrees du menu ouvrent la MEME DLL (un mode : DCA et DCADEMAT) : une seule suffit, comme en V2 ; le premier code est celui
// du motif. Les entrees que la V3 porte comme un ecran a part (EPENATTENTE, MPCS, MODCREA, RNSURVDEMAT) et les anciens processus
// (code en « _ ») n'ouvrent que le leur. Le detail et les ecarts : docs\reconstruction\socle-droits-gestes.md.
//
// BRANCHER UN ECRIVAIN (EcrivainEcran.cs, mode d'emploi, point 9) = lui donner ici sa fonction, citee, ou le ranger dans SansFonctionV2
// avec la raison. Un ecrivain dans aucune des deux listes est REFUSE (403) : le banc tests\SocleDroitsGestesCheck le nomme.
// ============================================================

/// <summary>La fonction RIG v2 qu'exige chaque ecran genere pour jouer ses gestes (en-tete du fichier).</summary>
public static class DroitsDesGestes
{
    /// <summary>Le droit d'un ecran : ses <paramref name="Fonctions"/> (une seule suffit, la premiere nomme le refus) et la source V2
    /// (chemin:ligne sous D:\RigApplication\Source, ou « menu » : la seule ligne de dbo.PROCESSUS_ET_FONCTIONALITE de RIG_DEV).</summary>
    public sealed record DroitEcran(string[] Fonctions, string SourceV2);

    /// <summary>La source « menu » : l'entree de dbo.PROCESSUS_ET_FONCTIONALITE (RIG_DEV), sans ligne de code qui pose le code.</summary>
    public const string Menu = "menu";

    /// <summary>Les ecrans et leur fonction V2, par code de procedure.</summary>
    public static readonly IReadOnlyDictionary<string, DroitEcran> ParProcedure = new Dictionary<string, DroitEcran>(StringComparer.Ordinal)
    {
        ["PROC_ACTREJ"] = new(["ACTREJ"], @"menu"),
        ["PROC_ACTREJ_CMD_WEB"] = new(["ACTREJ_CMDWEB"], @"menu"),
        ["PROC_ARTCAT"] = new(["ARTCAT"], @"RIG\DLL\Processus\PROC_ARTCAT\PROC_ARTCAT.Designer.cs:42"),
        ["PROC_ARTEDITTARIF"] = new(["ARTEDITTARIF"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:726"),
        ["PROC_ARTGESTION2"] = new(["ARTGESTION2"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:717"),
        ["PROC_ARTGROUPE"] = new(["ARTGROUPE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:712"),
        ["PROC_ARTICLE"] = new(["ARTICLE"], @"RIG\DLL\Processus\PROC_ARTICLE\PROC_ARTICLE.Designer.cs:60"),
        ["PROC_ARTTVA"] = new(["ARTTVA"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:722"),
        // La fiche s'ecrit par CNAV et XNAV, les entrees du menu (un bateau : CBAT et XBAT, que le menu de RIG_DEV n'a pas) ; RECH_NAV ne fait que chercher.
        ["PROC_BATEAU"] = new(["CNAV", "XNAV"], @"RIG\DLL\Processus\Inscriptions\PROC_BATEAU\PROC_BATEAU\PROC_BATEAU.cs:82"),
        ["PROC_BE"] = new(["CDIBE"], @"RIG\DLL\Processus\PROC_BE\FORM_BE.cs:44"),
        ["PROC_CENTRAVOC"] = new(["CENTRAVOC"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:948"),
        ["PROC_CHM"] = new(["CHJCM"], @"RIG\DLL\Processus\PROC_CHM\PROC_CHJCM\PROC_CHJCM.Designer.cs:88"),
        ["PROC_CINS"] = new(["CINS"], @"RIG\DLL\Processus\Inscriptions\PROC_CINS\PROC_CINS.Designer.cs:112"),
        ["PROC_INS_M"] = new(["INS_M"], @"menu"),
        ["PROC_INS_S"] = new(["INS_S"], @"menu"),
        ["PROC_RADINS"] = new(["RAD_INS"], @"RIG\DLL\Processus\Inscriptions\PROC_RADINS\PROC_RADINS.Designer.cs:119"),
        ["PROC_REN"] = new(["REN"], @"RIG\DLL\Processus\Inscriptions\PROC_REN\PROC_REN.Designer.cs:121"),
        ["PROC_CREANREP"] = new(["CREANREP", "XCREANREP"], @"RIG\DLL\Processus\Inscriptions\PROC_CREANREP\PROC_CREANREP.Designer.cs:53"),
        ["PROC_ROLE"] = new(["GESTROLE"], @"Outils\Exe\Processus\PROC_ROLE\PROC_ROLE.Designer.cs:85"),
        ["PROC_UTILISATEUR"] = new(["GESTUTIL"], @"Outils\Exe\Processus\PROC_UTILISATEUR\PROC_UTILISATEUR.Designer.cs:71"),
        ["PROC_XINS"] = new(["XINS"], @"RIG\DLL\Processus\Inscriptions\PROC_XINS\PROC_XINS.Designer.cs:95"),
        // RSERP n'est pas au menu de RIG v2 : son alerte l'ouvre, et corriger une inscription (XINS) est ce qu'on y fait.
        ["PROC_RSERP"] = new(["XINS"], @"RIG\DLL\Processus\Inscriptions\PROC_RSERP\PROC_RSERP.Designer.cs:43"),
        ["PROC_XXINS"] = new(["XXINS"], @"RIG\DLL\Processus\Inscriptions\PROC_XXINS\PROC_XXINS.Designer.cs:68"),
        ["PROC_TRA_INS"] = new(["TRA_INS"], @"menu"),
        // Un ecran pour plusieurs processus : le geste exige ensuite le droit du sien (EcrivainSuppressions.cs, EcrivainCorrections.cs).
        ["PROC_XXAFF"] = new(["XXAFF", "XXAFFPR", "XXPC", "XXPRV", "XXMESURE", "XXSURV", "XXSDCA"], @"RIG\DLL\Processus\PROC_XXAFF\PROC_XXAFF.Designer.cs:102"),
        ["PROC_XLIENPC"] = new(["XLIENPC", "XLIENPR", "CSDA", "XXEXE", "XNUMERO", "XPARAPH"], @"RIG\DLL\Processus\PROC_XLIEN\PROC_XLIENPC\PROC_XLIENPC.Designer.cs:70"),
        ["PROC_RENTP"] = new(["RENTP"], @"menu"),
        ["PROC_CJRECT"] = new(["CJRECT"], @"menu"),
        ["PROC_CLIBALANCE"] = new(["CLIBALANCE", "CLIBALANCEW"], @"menu"),
        ["PROC_CLIDIVERS"] = new(["CLIDIVERS"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:684"),
        ["PROC_CLIDIVSTATS"] = new(["CLIDIVERS"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:684"),
        ["PROC_CLIETIQUETTE"] = new(["CLIETIQUETTE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:691"),
        ["PROC_CLIEVOLSOLDE"] = new(["CLIEVOLSOLDEW"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1006"),
        ["PROC_CLILISTE"] = new(["CLILISTE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:678"),
        ["PROC_CLIPROVI"] = new(["CLIPROVI"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:578"),
        ["PROC_CLOTJOURNAUX"] = new(["CLOTJOURNAUX"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1114"),
        ["PROC_COMPO"] = new(["COMPO", "COMPOM"], @"RIG\DLL\Processus\PROC_COMPO\PROC_COMPO\PROC_COMPO.Designer.cs:54"),
        ["PROC_COMPTAFOURN"] = new(["COMPTA_FOURN"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1094"),
        ["PROC_COMPTA_ECRITURES"] = new(["COMPTA_ECRITURES"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1084"),
        ["PROC_COMPTA_EDIT"] = new(["COMPTA_EDIT"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1109"),
        ["PROC_COMPTA_EXERCICE"] = new(["COMPTA_EXERCICE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1079"),
        ["PROC_COMPTA_IMPORT"] = new(["COMPTA_IMPORT"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1129"),
        ["PROC_COMPTA_JOURNAUX"] = new(["COMPTA_JOURNAUX"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1074"),
        ["PROC_COMPTA_LCFOURN"] = new(["LCFOURNISSEUR"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1099"),
        ["PROC_COMPTA_MODELES"] = new(["COMPTA_MODELE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1124"),
        ["PROC_COMPTA_PIECES"] = new(["COMPTA_ECRITURES"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1084"),
        ["PROC_COMPTA_RECHERCHE"] = new(["RECHECRITURE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1119"),
        ["PROC_CPTEMANDATAIRE"] = new(["CPTEMANDATAIRE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:806"),
        ["PROC_CPTPLAN"] = new(["CPTPLAN"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1069"),
        ["PROC_CREANCECTRL"] = new(["INTCREANCE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:962"),
        ["PROC_CREANCEPC"] = new(["INTCREANCE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:962"),
        ["PROC_CREANCESCLI"] = new(["RELFACIMP"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1319"),
        ["PROC_CREANCESREEDIT"] = new(["INTCREANCE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:962"),
        ["PROC_DAS"] = new(["DAS"], @"RIG\DLL\Processus\PROC_DAS\PROC_DAS.Designer.cs:121"),
        ["PROC_DASBEN"] = new(["DASBEN", "DASBENDEMAT"], @"RIG\DLL\Processus\PROC_DASBEN\PROC_DASBEN.Designer.cs:108"),
        ["PROC_DBEN_ALERT"] = new(["DBEN_ALERT"], @"menu"),
        ["PROC_DBE_INJ"] = new(["IDBE"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_SRBE\PROC_SRBE\PROC_DBE_INJ\PROC_IDBE.Designer.cs:81"),
        ["PROC_DBE_RELANCE"] = new(["RDBE"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_SRBE\PROC_SRBE\PROC_DBE_RELANCE\PROC_RDBE.Designer.cs:58"),
        ["PROC_DCA"] = new(["DCA", "DCADEMAT"], @"RIG\DLL\Processus\PROC_DCA\PROC_DCA.designer.cs:110"),
        ["PROC_DCA_INJ"] = new(["IDCA"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_SDCA\PROC_DCA_INJ\PROC_INJDCA.Designer.cs:85"),
        ["PROC_DCA_RELANCE"] = new(["RDCA"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_SDCA\PROC_DCA_RELANCE\PROC_RDCA.Designer.cs:58"),
        ["PROC_DEP"] = new(["DEPPC", "DEPPR"], @"RIG\DLL\Processus\PROC_DEP\PROC_DEPPC\PROC_DEPPC.Designer.cs:151"),
        ["PROC_DEPPCM"] = new(["DEPPCM"], @"RIG\DLL\Processus\PROC_DEPPCM\PROC_DEPPCM.Designer.cs:58"),
        ["PROC_DEST_REDA"] = new(["DEST_REDA"], @"menu"),
        ["PROC_EDCHQEMIS"] = new(["EDCHQEMIS", "VCHEQEMI"], @"RIG\DLL\Processus\PROC_EDCHQEMIS\PROC_EDCHQEMIS.Designer.cs:43"),
        // EDI_MOF et EDI_ROF n'ont pas d'entrée au menu de RIG v2 (son robot les passait) : le droit de faire une mention ou une radiation d'office.
        ["PROC_EDI_MOF"] = new(["MOF", "ROF"], @"menu"),
        ["PROC_EDIFIBEN"] = new(["EDIFIBEN"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:943"),
        ["PROC_EDNOTIF"] = new(["EDNOTIF"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:764"),
        ["PROC_EDT_DIFF"] = new(["EDT_DIFF"], @"RIG\DLL\Processus\PROC_EDT_DIFF\PROC_EDT_DIFF.Designer.cs:52"),
        ["PROC_ENCPERDUS"] = new(["ENCPERDUS"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:779"),
        // EPENATTENTE n'est accorde a aucun role et n'est pas executable du menu (PROCF_EXECUTABLE = 0, HABILIT_ROLE_USER_PROCESSUS, RIG_DEV lu le
        // 22/12/2026) : exige seul, il refusait l'ecran a tous. RIG v2 l'ouvre depuis le retour d'audience (ETP_RETAUD.cs:40) : son droit suffit.
        ["PROC_EPENATTENTE"] = new(["RETAUD", "EPENATTENTE"], @"RIG\DLL\Processus\PROC_RETAUD\Processus\PROC_RETAUD.Designer.cs:46"),
        ["PROC_ETATAFFAIRE"] = new(["GESTCOMM"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:548"),
        ["PROC_ETAT_RAPPROCHEMENT"] = new(["ETAT_RAPPROCHEMENT"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1104"),
        ["PROC_EXPERTBALANCE"] = new(["EXPERTBALANCE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1049"),
        ["PROC_EXPERTCOMPTES"] = new(["EXPERTCOMPTES"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1038"),
        ["PROC_EXPERTECRITURES"] = new(["EXPERTCOMPTES"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1038"),
        ["PROC_EXPERTERB"] = new(["EXPERTERB"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1044"),
        ["PROC_EXPERTTRANSFERT"] = new(["EXPERTTRANSFERT"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1060"),
        ["PROC_FACTPCMASSE"] = new(["FACTPCMASSE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:841"),
        ["PROC_FACTPCMASSEACTE"] = new(["FACTPCMASSEACTE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:846"),
        ["PROC_FIGER_EXP"] = new(["FIGER_EXP"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:735"),
        ["PROC_FIMP"] = new(["FIMP"], @"RIG\DLL\Processus\PROC_FIMP\PROC_FIMP.Designer.cs:53"),
        ["PROC_FNIG"] = new(["FNIG"], @"RIG\DLL\Processus\PROC_FNIG\PROC_FNIG.Designer.cs:67"),
        ["PROC_GCLIENT"] = new(["GCLIENT"], @"menu"),
        ["PROC_GCOM"] = new(["GCOM"], @"RIG\DLL\Processus\PROC_GCOM\PROC_GCOM.Designer.cs:60"),
        ["PROC_GCONV"] = new(["GCONV"], @"RIG\DLL\Processus\PROC_GCONV\PROC_GCONV\PROC_GCONV.Designer.cs:47"),
        ["PROC_GESTBANQ"] = new(["GBANQUE", "GESTBANQ"], @"menu"),
        ["PROC_GESTBANQEXP"] = new(["GESTBANQEXP"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1054"),
        ["PROC_GESTDATE"] = new(["GESTDATE"], @"RIG\DLL\Processus\PROC_GESTDATE\PROC_GESTDATE.Designer.cs:46"),
        ["PROC_GESTDROITSEXP"] = new(["GESTDROITSEXP"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:648"),
        ["PROC_GESTMODEPAIEMENT"] = new(["GPAIEMENT", "GESTMODEPAIEMENT"], @"RIG\DLL\Processus\PROC_GESTMODEPAIEMENT\PROC_GESTMODEPAIEMENT.Designer.cs:66"),
        ["PROC_GESTTIERSPAYEURS"] = new(["GPAYEUR"], @"RIG\DLL\Processus\PROC_GESTTIERSPAYEURS\PROC_GESTTIERSPAYEURS.Designer.cs:54"),
        ["PROC_IMMAT"] = new(["B1_C", "B1_T", "D1", "D1_T", "B1_A", "B1_L", "B1_TA", "B1_TL", "C1"], @"menu"),
        ["PROC_IMMATAC"] = new(["IAC"], @"menu"),
        ["PROC_IMMATPP"] = new(["A1_C", "A1_T", "I1", "A1_A", "A1_L"], @"menu"),
        ["PROC_IMMATSEC"] = new(["B2", "C2", "D2"], @"menu"),
        ["PROC_IMPLEG"] = new(["IMPLEG"], @"RIG\DLL\Processus\PROC_IMPLEG\PROC_IMPLEG\Processus\PROC_IMPLEG.Designer.cs:59"),
        ["PROC_INTEGCREANCE"] = new(["INTCREA", "ADDCREA", "INTCREA_EXE"], @"RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\PROC_INTEGCREANCE.Designer.cs:56"),
        ["PROC_IPE"] = new(["IPE", "IPE_TRIDIG"], @"RIG\DLL\Processus\PROC_IPE\PROC_IPE.Designer.cs:188"),
        ["PROC_IPSUIVI"] = new(["IPSUIVI"], @"RIG\DLL\Processus\PROC_IPSUIVI\PROC_IPSUIVI.Designer.cs:54"),
        ["PROC_JCAISSE"] = new(["JCAISSE"], @"RIG\DLL\Processus\PROC_JCAISSE\PROC_JCAISSE\PROC_JCAISSE.Designer.cs:53"),
        ["PROC_JTVA"] = new(["JTVA"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:905"),
        ["PROC_JVENTE"] = new(["JVENTE"], @"RIG\DLL\Processus\PROC_JVENTE\PROC_JVENTE\PROC_JVENTE.Designer.cs:52"),
        ["PROC_LCCLTCPTE"] = new(["LCCLTCPTE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:775"),
        ["PROC_LCGROUPEES"] = new(["LCGROUPEES"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:759"),
        ["PROC_LIBAFFAIRE"] = new(["LIBAFFAIRE"], @"RIG\DLL\Processus\PROC_LIBAFFAIRE\PROC_LIBAFFAIRE.Designer.cs:44"),
        ["PROC_LISTE_DELIBERES"] = new(["LSTDELIB"], @"menu"),
        ["PROC_MA1"] = new(LecteurModificationCommercant.Codes, @"menu"),
        ["PROC_MB1"] = new(LecteurModificationRcs.Codes, @"menu"),
        ["PROC_MDIL"] = new(["MDIL"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_MDIL\PROC_MDIL\PROC_MDIL.Designer.cs:62"),
        ["PROC_MESIN"] = new(["MESIN"], @"RIG\DLL\Processus\PROC_MESIN\PROC_MESIN\Processus\PROC_MESIN.Designer.cs:196"),
        ["PROC_MJUD"] = new(["MJUD", "MJUD_TRIDIG", "MODIPR"], @"RIG\DLL\Processus\PROC_MJUD\Processus\PROC_MJUD.Designer.cs:321"),
        ["PROC_MMA"] = new(["MMA"], @"RIG\DLL\Processus\Inscriptions\PROC_MMA\PROC_MMA.Designer.cs:162"),
        ["PROC_MOF"] = new(["MOF"], @"menu"),
        // Paraphe des livres : le processus PARAPH du moteur VB6 (lot 7 du plan-9ec7f16d).
        ["PROC_PARAPH"] = new(["PARAPH"], @"menu"),
        ["PROC_REGR"] = new(["REGR", "REGE", "VCJNETAT"], @"menu"),
        ["PROC_ETATEND"] = new(["REQUI"], @"menu"),
        ["PROC_RRME"] = new(["RRME"], @"menu"),
        ["PROC_STATNANTI"] = new(["STATNANTI"], @"menu"),
        ["PROC_BOAP"] = new(["BOAP"], @"menu"),
        // Un écran pour quatre processus : chaque geste exige ensuite le sien (EcrivainEnvoisBodacc.cs).
        ["PROC_BORENV"] = new(["BORENV", "TRANSBOD", "BORCOR", "XXBORENV"], @"RIG\DLL\Processus\BODACC\PROC_BORENV\PROC_BORENV.Designer.cs:36"),
        ["PROC_LISTEPC"] = new(["LISTEPC"], @"menu"),
        ["PROC_SURVPC"] = new(["SURVPC"], @"menu"),
        ["PROC_NOTIF"] = new(["NOTIF"], @"menu"),
        ["PROC_SSAC2A"] = new(["SSAC2A"], @"menu"),
        ["PROC_BODCP"] = new(["BODCP"], @"menu"),
        ["PROC_TRCJNRET"] = new(["TRCJNRET"], @"menu"),
        ["PROC_DCOFFRE"] = new(["DCOFFRE"], @"RIG\DLL\Processus\PROC_TRANSDOC\PROC_TRANSDOC\PROC_DCOFFRE\PROC_DCOFFRE_GED.Designer.cs:107"),
        ["PROC_MODCREANCE"] = new(["MODCREA"], @"RIG\DLL\Processus\PROC_INTEGCREANCE\MODCREA\PROC_MODCREANCE.Designer.cs:108"),
        ["PROC_MPC"] = new(["MPC", "MODPR", "MPR"], @"RIG\DLL\Processus\PROC_MPC\PROC_MPC.Designer.cs:511"),
        ["PROC_MPCS"] = new(["MPCS"], @"RIG\DLL\Processus\PROC_RETAUD\PROC_MPCS\PROC_MPCS.Designer.cs:266"),
        ["PROC_NONUTIL"] = new(["NONUTIL"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:925"),
        ["PROC_NPC"] = new(["NPC", "NPR"], @"RIG\DLL\Processus\PROC_NPC\PROC_NPC.Designer.cs:221"),
        // Ecran neuf (lot 3 du plan-2e5c5f29) : les ordonnances du juge-commissaire que PROC_MJUD rend une a une -- sa fonction MJUD.
        ["PROC_OPE"] = new(["OPE", "OPE_TRIDIG"], @"RIG\DLL\Processus\PROC_OPE\PROC_OPE.Designer.cs:211"),
        ["PROC_ORDOJC"] = new(["MJUD"], @"RIG\DLL\Processus\PROC_MJUD\Processus\PROC_MJUD.Designer.cs:321"),
        ["PROC_ORDOSIGN"] = new(["ORDOSIGN", "ORDOSIGN_EXE"], @"RIG\DLL\Processus\PROC_ORDOSIGN\PROC_ORDOSIGN.Designer.cs:135"),
        ["PROC_ORDOTPG"] = new(["OTPG"], @"RIG\DLL\Processus\PROC_ORDOTPG\PROC_ORDOTPG.Designer.cs:88"),
        ["PROC_PARAM"] = new(["PARAM"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:604"),
        ["PROC_PARAMEXPRESSO"] = new(["PARAMEXPRESSO"], @"menu"),
        ["PROC_PASSAGE_COMPTA"] = new(["PASSAGE_COMPTA"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1089"),
        ["PROC_PAYEURAFFECT"] = new(["PAYEURAFFECT"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:791"),
        ["PROC_PCCHANGEPYEUR"] = new(["PAYEURCHANGE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:801"),
        ["PROC_PCENCAISS"] = new(["PCENCAISS"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:826"),
        ["PROC_PCETAT"] = new(["PCETAT"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:831"),
        ["PROC_PCLENCAISS"] = new(["PCETAT"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1255"),
        ["PROC_PCORDTRESOR"] = new(["PCORDTRESOR"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:816"),
        ["PROC_PCREPART"] = new(["PCREPART"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:811"),
        ["PROC_PCTPG"] = new(["PCORDTRESOR"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1250"),
        ["PROC_PREAUD"] = new(["PREAUD", "PREAUDPC", "PRECAB"], @"RIG\DLL\Processus\PROC_PREAUD\PREAUD\PROC_PREAUD.Designer.cs:45"),
        // TRA-015 (lot 10) : trois processus VB6 de RIG v2 reunis en un ecran, un bouton chacun ; l'ecrivain exige en plus celle du bouton.
        ["PROC_RCS_RAPP"] = new(["RCS_RAPP", "RCS_DISS", "XENTREP"], @"menu"),
        ["PROC_RECAPPCPYEUR"] = new(["CPTEMANDATAIRE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:806"),
        ["PROC_RECHENC"] = new(["RECHENC"], @"RIG\DLL\Processus\PROC_RECHENC\PROC_RECHENC.Designer.cs:53"),
        ["PROC_RECHERCHE_INSCRIPTIONS"] = new(["RECH_INS", "VINS"], @"RIG\DLL\Processus\Inscriptions\PROC_RECHERCHE_INSCRIPTIONS\PROC_RECHERCHE_INSCRIPTIONS.Designer.cs:61"),
        ["PROC_REDA_MASSE"] = new(["REDA_MASSE"], @"RIG\DLL\Processus\PROC_REDA_MASSE\PROC_REDA_MASSE.Designer.cs:47"),
        ["PROC_REGENLIGNE"] = new(["REGENLIGNE"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:638"),
        ["PROC_REJET"] = new(["REJET"], @"RIG\DLL\Processus\PROC_REJET\PROC_REJET.Designer.cs:42"),
        ["PROC_REJETS_BILANS"] = new(["VDCAREJ"], @"RIG\DLL\Processus\PROC_REJETS_BILANS\PROC_REJETS_BILANS.designer.cs:55"),
        ["PROC_RELCLI"] = new(["RELCLI"], @"RIG\DLL\Processus\PROC_RELCLI\PROC_RELCLI.Designer.cs:70"),
        // « Gestion des procédures collectives » (GPC) et « des préventions » (GPR) de RIG v2 2026.6.6 y sont réunies : l'un des trois droits suffit.
        ["PROC_RELCPTEPC"] = new(["RELCPTEPC", "GPC", "GPR"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:796"),
        ["PROC_RELVEBOD"] = new(["RELVEBOD"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:929"),
        ["PROC_REMBANQ"] = new(["REMBANQ"], @"RIG\DLL\Processus\PROC_REMBANQ\PROC_REMBANQ.Designer.cs:43"),
        ["PROC_REPRIPM"] = new(["REPRIPM", "REPRIPM2", "REPRIPP", "REPRIPP2", "REPRIAC"], @"menu"),
        ["PROC_REQUETES"] = new(["LISTES"], @"RIG\DLL\Processus\PROC_REQUETES\PROC_REQUETES.Designer.cs:57"),
        ["PROC_RADIATION"] = new([.. EcrivainModificationRcs.Radiation.Processus.Keys], @"menu"),
        ["PROC_RETAUD"] = new(["RETAUD", "MJUDS", "RETCAB"], @"RIG\DLL\Processus\PROC_RETAUD\Processus\PROC_RETAUD.Designer.cs:46"),
        ["PROC_RETOURLRAR"] = new(["RETOURLRAR", "POSTE_STATUTS", "RNDBE", "RNDCA", "RNSURV", "SUIVI_LRAR_DEMAT"], @"RIG\DLL\Processus\PROC_RETOURLRAR\PROC_RETOURLRAR.Designer.cs:109"),
        ["PROC_RNSURVDEMAT"] = new(["RNSURVDEMAT"], @"RIG\DLL\Processus\PROC_RETOURLRAR\Resources\Constantes.cs:17"),
        ["PROC_ROF"] = new(["ROF", "RY"], @"menu"),
        ["PROC_SDEMATJUD"] = new(["SDEMATJUD"], @"RIG\DLL\Processus\PROC_SDEMATJUD\PROC_SDEMATJUD.Designer.cs:78"),
        ["PROC_SIGNJUD"] = new(["SIGNJUD"], @"RIG\DLL\Processus\PROC_SIGNJUD\PROC_SIGNJUD.Designer.cs:78"),
        ["PROC_SRBE_RAPPEL"] = new(["SRBE"], @"RIG\DLL\Processus\PROC_SRBE_RAPPEL\PROC_SRBE\PROC_SRBE_RAPPEL.Designer.cs:58"),
        ["PROC_STATINTERNES"] = new(["STATINTERNES"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:967"),
        ["PROC_STATS"] = new(["STAT_EXP"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:643"),
        ["PROC_SUIVIENCAISS"] = new(["SUIVIENCAISS"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:972"),
        ["PROC_ISURV"] = new(["ISURV"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_ISURV\PROC_ISURV.Designer.cs:32"),
        ["PROC_RSURV"] = new(["RSURV"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_RSURV\PROC_RSURV.Designer.cs:32"),
        ["PROC_SURV"] = new(["SURV"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_SURV\PROC_SURV.Designer.cs:55"),
        ["PROC_SURV_PARAM"] = new(["SURV_PARAM"], @"RIG\DLL\Processus\SURVEILLANCES\PROC_SURV_PARAM\PROC_SURV_PARAM.Designer.cs:97"),
        ["PROC_SURVIP"] = new(["SURVIP"], @"RIG\DLL\Processus\PROC_SURVIP\PROC_SURVIP.Designer.cs:75"),
        ["PROC_TRANSDOC"] = new(["TRANSDOC", "DCOFFRE", "DCOFFRE_GED", "DOC_TRIDIG", "DOC_TRIDIG_GED"], @"RIG\DLL\Processus\PROC_TRANSDOC\PROC_TRANSDOC\PROC_TRANSDOC.Designer.cs:53"),
        ["PROC_TROPPERCU"] = new(["TROPPERCU"], @"VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:754"),
        ["PROC_XACTION"] = new(["XACTION"], @"menu"),
        ["PROC_XDAS"] = new(["XDAS"], @"menu"),
        ["PROC_XDCA"] = new(["XDCA"], @"menu"),
        ["PROC_XAFF"] = new(["XAFF", "XAFFPR"], @"RIG\DLL\Processus\PROC_XAFF\PROC_XAFF.Designer.cs:269"),
        ["PROC_XEX"] = new(["XEX"], @"RIG\DLL\Processus\PROC_XEX\PROC_XEX.Designer.cs:56"),
    };

    /// <summary>Les ecrans dont aucune fonction du menu V2 n'ouvre la fenetre : la route n'exige que l'agent admis (rien d'invente).</summary>
    public static readonly IReadOnlyDictionary<string, string> SansFonctionV2 = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["PROC_BODACCGESTION"] = @"Expresso : clé BODACC (VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:953 et :1320), droit du seul menu d'Expresso (EXPRESSO_DROITS) ; BODACC n'est pas au menu de RIG v2.",
        ["PROC_MOULINETTEPC"] = @"Expresso : clé MOULINETTEPC (frmLeft.frm:977), ni au menu de RIG v2 ni au menu d'Expresso (aucun AjouterMenu).",
        ["PROC_VERIFBASE"] = @"Expresso : clé VERIFBASE (frmLeft.frm:633), ni au menu de RIG v2 ni au menu d'Expresso (aucun AjouterMenu).",
    };

    /// <summary>Le refus de la V2, au mot pres (FormRigClientAccueil.cs:1947).</summary>
    public static string NonAutorise(string fonction) => $"Vous n'êtes pas autorisé à exécuter le processus '{fonction}'.";

    /// <summary>Le refus d'un ecrivain dont le droit n'est pas decide (dans aucune des deux listes).</summary>
    public static string SansDroitDecide(string procedure)
        => $"Aucun droit RIG v2 n'est décidé pour l'écran {procedure} (DroitsDesGestes.cs) : rien n'est enregistré.";

    /// <summary>
    /// Le motif du refus de <paramref name="procedure"/>, ou null si l'agent peut jouer ses gestes : il a l'une de ses fonctions
    /// (<paramref name="aLaFonction"/>, ServiceDroits.VerifierAsync sur la route), ou l'ecran n'a pas de fonction V2.
    /// </summary>
    public static async Task<string?> RefusAsync(string procedure, Func<string, CancellationToken, Task<bool>> aLaFonction, CancellationToken ct)
    {
        if (ParProcedure.TryGetValue(procedure, out var droit))
        {
            foreach (var fonction in droit.Fonctions)
                if (await aLaFonction(fonction, ct)) return null;
            return NonAutorise(droit.Fonctions[0]);
        }
        return SansFonctionV2.ContainsKey(procedure) ? null : SansDroitDecide(procedure);
    }
}

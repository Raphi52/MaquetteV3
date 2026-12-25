using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES MODELES « RIG .html » QUE RIG v2 IMPRIME AVEC LEUR VERSION WORD (MAQUETTE.MQTT_USE_DOCX ; lot 5 du plan-30d57fd7, 24/12/2026). Depuis le 28/08/2026, RIG v2 dev ne
/// fusionne plus leur archive .html mais le .docx de MQTT_NUM_DOCUMENT_DOCX : la mise en page n'est pas la meme. SOURCE : RigEditionLot2\Fusion\FusionRigAspose\FusionDocx.cs
/// (FusionnerDocx) et Fusion\ElementFusionMergingCallback.cs, commit ae2c2f5fe. La V3 fait la meme chose, sans Aspose ni Word :
///   - les donnees : le XML que <see cref="FluxModelesHtml"/> extrait de sa base, et les valeurs du greffe et du destinataire (<see cref="DonneesEdition"/>) ;
///   - la fusion : <see cref="FusionMaquette"/>, regions coupees a leurs marques (<see cref="DonneesFusion.CommeAspose"/>) ;
///   - les images du greffe (ELEMENT_FUSION, champs « --LOGO », « SCEAU »…), aux tailles de RIG v2 (<see cref="Taille"/>) ; le code carre « {# n, code #} ».
/// Le resultat est un .docx (RIG v2 : un .doc de meme contenu). Un courrier dont le greffe a change le texte dans « Modèles de courriers » garde sa version .html.
/// La V3 ne prend la version Word que pour les modeles de <see cref="Repris"/>, compares au document de RIG v2 (tests/EditionsCheck/DocumentsWordLot2.cs).
/// </summary>
internal static class ModelesWord
{
    /// <summary>Les modeles dont la version Word est comparee sans ecart a celle de RIG v2 (« --tirage --word », 24/12/2026). Les autres gardent leur version .html : editions.md nomme leur ecart.</summary>
    internal static readonly IReadOnlySet<string> Repris = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "0603_AVIS_CR_ENQUETE", "0603_AVIS_DEB_ENQUET", "0603_AVIS_RS_ENQUETE", "0603_DELIV_JGT", "3102_NOT_DEB_FINMA", "3102_NOT_DEB_FINMEAC",
        "3801DCAASTR1500 exec", "3801DCAASTR3000 exec", "3801_00ADM", "3801_00RAPCLOTRJ", "3801_01AVISJC_FINRP", "3801_01BF", "3801_01CLOTCEXT", "3801_01CLOTLJ",
        "3801_01CONSULCREANRJ", "3801_01DEBOURS", "3801_01ETATDEB", "3801_01FRAIS", "3801_01FRAISCESSREP", "3801_01FRAISETAT", "3801_01FRAISGREFFE",
        "3801_01FRAISRP", "3801_01INFOJCMAIL", "3801_01LJTCEXT", "3801_01POBSTCEXT", "3801_01PVAUDASS", "3801_01RJLJTCEXT", "3801_01RJTCEXT", "3801_01SAISINEOFF",
        "3801_ACC_DEB_CLOT", "3801_AVISJCSANCTION", "3801_AVIS_CLOT_CTRL", "3801_AVIS_CLOT_PROC", "3801_AVIS_MDJ", "3801_AVIS_MDJ_CLOT", "3801_BILANS_INJ_DEP",
        "3801_BILANS_INJ_DEPH", "3801_BILANS_LIQASTR", "3801_BODACC_ADM", "3801_BODACC_CLOT", "3801_BODACC_COL", "3801_BODACC_CREA", "3801_BODACC_CREA2",
        "3801_BODACC_CS", "3801_BODACC_EXT", "3801_BODACC_GEN", "3801_BODACC_IGFP", "3801_BODACC_INFLJ", "3801_BODACC_LJ", "3801_BODACC_OUV", "3801_BODACC_PLAN",
        "3801_BODACC_PPOCR", "3801_BODACC_REM", "3801_BODACC_REPARTIT", "3801_BODACC_REPCP", "3801_BODACC_RETRACLJ", "3801_BODACC_SUSLJ", "3801_CBCONVOCATION",
        "3801_CERTIF_BOD", "3801_CERTIF_BOD_PR", "3801_CERTIF_JAL", "3801_CERTIF_NONAPPEL", "3801_CERTNRLCJ", "3801_CERT_FAILLITE", "3801_CJLJ", "3801_CJ_CLOT", "3801_CJ_IGFP",
        "3801_CODE_BARRE", "3801_CODE_BARRE_DJ", "3801_CODE_BARRE_MES", "3801_CODE_BARRE_PC", "3801_CODE_BARRE_PR", "3801_CODE_BARRE_PRV", "3801_COM_PROC_ENQUET",
        "3801_CONSULT_ARRET", "3801_CONVOC_ADM", "3801_CONVOC_ARA", "3801_CONVOC_COCONTR", "3801_CONVOC_CONCIJUG", "3801_CONVOC_CX", "3801_CONVOC_CX_LRAR",
        "3801_CONVOC_DCP_I", "3801_CONVOC_DEB_CLOT", "3801_CONVOC_ENT_PR", "3801_CONVOC_JC", "3801_CONVOC_JCLRAR", "3801_CONVOC_JC_LRAR", "3801_CONVOC_PC",
        "3801_CONVOC_PC_48F", "3801_CONVOC_PC_LJ", "3801_CONVOC_PC_MDJ", "3801_CONVOC_PC_RESOL", "3801_CONVOC_PR", "3801_CONVOC_RAD", "3801_CONVOC_REOUV",
        "3801_CONVOC_RESOL", "3801_CONVOC_SANCTION", "3801_CONV_DEB_OP", "3801_CONV_HUIS_CLOT", "3801_CONV_HUIS_PROC", "3801_CONV_HUIS_RESOL", "3801_CONV_HUIS_RP",
        "3801_DCAASTR500 exec", "3801_DCAASTR750 exec", "3801_DEMANDAVIECRIPC", "3801_DEMANDAVISDR", "3801_DEMANDAVISECRIT",
        "3801_DEMANDAVISMJ", "3801_DEM_PROVISION", "3801_DEM_PROVISIONPC", "3801_DEM_PROVISION_P", "3801_DEM_PROV_OUVPC", "3801_DEPDOSPLAID", "3801_DEPDOSPLAID2",
        "3801_DEPOT_INS", "3801_DEPOT_INSPR", "3801_DEPOT_MESURE", "3801_DEPOT_PC", "3801_DEPOT_PRV", "3801_EX_AVIS_MISSION", "3801_EX_COURRIER", "3801_EX_DCI",
        "3801_EX_NOTIF_CADU", "3801_EX_NOTIF_MISSIO", "3801_EX_NOTIF_PRORO", "3801_EX_NOTIF_TAXE_E", "3801_EX_NOTIF_TAXE_P", "3801_EX_NOTIF_VA_EXP",
        "3801_EX_ORDO_CADU", "3801_EX_ORDO_CC", "3801_EX_ORDO_EXT_MIS", "3801_EX_ORDO_JUGE", "3801_EX_ORDO_REMP", "3801_EX_ORDO_TAXE", "3801_EX_ORDO_VA",
        "3801_EX_RLC_DPT_RAPP", "3801_FICHEINFOPC", "3801_FICHE_CON/MAH", "3801_FICHE_PC", "3801_FICHE_PRESIDENT", "3801_FICHE_PRV", "3801_HEVEPC", "3801_INJ-DEP_DOS_DEF",
        "3801_INJ-DEP_DOS_DEM", "3801_INJ_DEP_DOS_DEF", "3801_INVIT_MDJ_SIGNI", "3801_IPE_REJET", "3801_IP_ACCTT", "3801_IP_DOSSIER", "3801_IP_ORDO_EXECU", "3801_IP_ORDO_REJTT",
        "3801_IP_REJET", "3801_IP_REJET_PC", "3801_JC_COM_INCOMP", "3801_JC_NOTIF_INCOMP", "3801_JGT_REMPLADM", "3801_LDEC_LETTRE", "3801_LETTRE_DIR_CS",
        "3801_LETTRE_HUIS_AC", "3801_LETTRE_HUIS_CS", "3801_LETTRE_HUIS_DIR", "3801_LETTRE_HUIS_SAN", "3801_LETTRE_HUIS_STE", "3801_MDFEDIT", "3801_MDFSMD",
        "3801_MDJSMDPM", "3801_MDJSMDPP", "3801_MEATAXPROCCONDI", "3801_NOTE_INFORMATIO", "3801_NOTICONCILTAX", "3801_NOTIF_4CMAND", "3801_NOTIF_DESIST",
        "3801_NOTIF_DISP_PASF", "3801_NOTIF_JREM", "3801_NOTIF_PR", "3801_NOTORDTRES", "3801_NOTORDTRESPR", "3801_NOT_CO_CONTRACT", "3801_NOT_DEB_CLOT_LJ",
        "3801_NOT_DEB_FRAISG", "3801_NOT_DEB_FRAISG2", "3801_NOT_DEB_NOMEACC", "3801_NOT_DEB_OUV_LJ", "3801_NOT_DEB_OUV_RJ", "3801_NOT_DEB_REJ_CS",
        "3801_NOT_DEB_TAX", "3801_NOT_ETCRE", "3801_NOT_ETCRE_INC", "3801_NOT_MAND_FINMIS", "3801_NOT_MEACC", "3801_NOT_PARTIE_COMP", "3801_NOT_PARTIE_INCO",
        "3801_NOT_PRO_NOMEACC", "3801_NOT_RepSal_ jgt", "3801_OPPR_TAXEMANDEA", "3801_OPR_RECTIF", "3801_OP_FMAH_ADJ", "3801_OP_IP_CAD", "3801_OP_IP_NAV",
        "3801_OP_NOTIF_INJ", "3801_OP_PRORO_ADJP", "3801_OP_PRORO_MAH", "3801_OP_REMPLADM", "3801_OP_REMPLCEP", "3801_OP_REMPLMAND", "3801_OP_REMPLPREVMAN",
        "3801_OP_RJAGHDRL", "3801_OP_RJAGHDSA", "3801_OP_SURSIS", "3801_ORDCEC", "3801_ORDCONVOCJC", "3801_ORDO_ADM_CREANC", "3801_ORDO_JC1", "3801_ORDO_JC1L622-17",
        "3801_ORDO_JC1_DR", "3801_ORDO_JC1_EXP", "3801_ORDO_JC1_EXP622", "3801_PDEPPC", "3801_PJAL_ADM", "3801_PJAL_CLOT", "3801_PJAL_COL", "3801_PJAL_CONCIL",
        "3801_PJAL_CS", "3801_PJAL_CT", "3801_PJAL_EXT", "3801_PJAL_IGFP", "3801_PJAL_INFLJ", "3801_PJAL_LJ", "3801_PJAL_LJIEXT", "3801_PJAL_PPOCR", "3801_PJAL_REM",
        "3801_PJAL_REPARTIT", "3801_PJAL_REPARTIT C", "3801_PJAL_REPCP", "3801_PJAL_SUSLJ", "3801_PLACET_A3_IDBE", "3801_PLACET_A3_IDCA", "3801_PPROC_CESS",
        "3801_PPROC_CLOT", "3801_PPROC_CLOTRJSV", "3801_PPROC_INFLJ", "3801_PPROC_LJ", "3801_PPROC_PPO", "3801_PPROC_PPOCR", "3801_PPROC_RJ", "3801_PPROC_RP",
        "3801_PPROC_SUSLJ", "3801_PRCON_AVD", "3801_PRCON_CONVOC", "3801_PRCON_CONV_DIR", "3801_PRCON_OUV_AVD", "3801_PRCON_OUV_CON", "3801_PRCON_PROC",
        "3801_PRCON_PRORO_AVD", "3801_PRCON_PRORO_CON", "3801_PRCON_PRORO_DEB", "3801_PRCS_CLOT", "3801_PRCS_CS", "3801_PRCS_CT", "3801_PRCS_EXT", "3801_PRCS_INFLJ", "3801_PRCS_LJ",
        "3801_PRCS_LJIEXT", "3801_PRCS_LJP", "3801_PRCS_MSUP", "3801_PRCS_OUV", "3801_PRCS_PMCEP", "3801_PRCS_PPO", "3801_PRCS_PPOCR", "3801_PRCS_RAD",
        "3801_PRCS_REM", "3801_PRCS_REPCP", "3801_PRCS_RJEXT", "3801_PRCS_SUPM", "3801_PRHOMOL", "3801_PRHOMOL_CAC", "3801_PRMA_ARRETREM_D", "3801_PRMA_CONVOC_DIR",
        "3801_PRMA_FINMIS_AVD", "3801_PRMA_FINMIS_DEB", "3801_PRMA_FINMIS_MA", "3801_PRMA_OUV_AVD", "3801_PRMA_OUV_MAH", "3801_PRMA_PRORO_AVD",
        "3801_PRMA_PRORO_DEB", "3801_PRMA_PRORO_MA", "3801_PRM_EXT", "3801_PRORD_convdeb", "3801_PROU_N_PVCAR", "3801_PR_CO", "3801_PR_DESIST", "3801_PR_FINMIS_MAH",
        "3801_PR_HONO_CONC", "3801_PR_HONO_MAH", "3801_PR_MREMUMA", "3801_PR_PROMA", "3801_PR_REJCON", "3801_PR_SURSIS", "3801_PR_VIERGE", "3801_PTPG_CLOTRJSV",
        "3801_PTPG_LJ", "3801_PTPG_OUV", "3801_PVAUDINT", "3801_PVAUDPC", "3801_PVAUDPROC", "3801_PVAUD_GEN", "3801_PVAUD_JC", "3801_PVCONCI", "3801_PV_CARENCE",
        "3801_RC_NOTIF", "3801_RELFRAIS", "3801_REOUVDEB", "3801_SOLDE_CREDITEUR", "3801_bodacc_crea_40", "5601_JC_NOTIFCC_DEM", "AVISPROCEMO", "G38DBEINJFNOTIF",
        "G38DBEINJNOTIFPROC", "G38DBEINJREQUETE", "G38DBELETTREHUISS", "G38DBELIQASNOTIFPROC", "G38DBENOTIFASTREINT", "G38DBEORDASTR1000", "G38DBEORDASTR3000", "G38DBEORDRET",
        "G38DBEORDRETDEP", "G38DBEPVNONDEP", "G38DBERENVOI", "G38DBERETROLEPROC", "G38DBEexeORDASTR1000", "G38DBEexeORDASTR3000", "G38DCAINJFORD", "G38DCANOTIFRETDIV", "G38DCANOTIFRETROLE", "G38DCAORDASTR1000",
        "G38DCAORDASTR1500", "G38DCAORDASTR3000", "G38DCAORDASTR500", "G38DCAORDASTR750", "G38DCAORDRET", "G38DCAORDRETDEP", "G38DCAORDRETNPAI", "G38DCAPVNONDEP",
        "G38DCARENVOI", "G38DCARETROLE", "G38DCARETROLEPROC", "LOT2_CCREA_PLACET_A4", "LOT2_CERT_FAILLITE", "LOT2_CERT_OPP", "LOT2_CORDJRCS_RECL", "LOT2_CORDJRCS_REFU", "LOT2_COURRIER_LIBRE",
        "LOT2_DMDE_PROVISION", "LOT2_IP_2ND_EXECUT", "LOT2_IP_ACCTT", "LOT2_IP_CERT_LTR_NOP", "LOT2_IP_CERT_NON_OPP", "LOT2_IP_ENVOI_EXECUT", "LOT2_IP_NOTIF_ACCEP", "LOT2_IP_OPPO",
        "LOT2_IP_OPPO_POD", "LOT2_IP_OPPO_RENV_EX", "LOT2_IP_PV_OPPO", "LOT2_IP_RECL", "LOT2_IP_REFU", "LOT2_IP_REJET", "LOT2_IP_REJET_PC", "LOT2_IP_RETOUR_SIGNI", "LOT2_JCRPGELSOM", "LOT2_JC_AVIS_PROC",
        "LOT2_JC_COMATP_LSE", "LOT2_JC_COMCC_DR", "LOT2_JC_COMCC_PR", "LOT2_JC_COMGAL_L85", "LOT2_JC_COMGAL_LSE", "LOT2_JC_COMPART_LSE", "LOT2_JC_COM_CADUCITE",
        "LOT2_JC_COM_SAS", "LOT2_JC_CONVDEBMJ_CC", "LOT2_JC_LETTRE_JCRPG", "LOT2_JC_LETTRE_ORDO", "LOT2_JC_NOTIFATP_LSE", "LOT2_JC_NOTIFCC_DR", "LOT2_JC_NOTIFCC_PR",
        "LOT2_JC_NOTIFGAL_L85", "LOT2_JC_NOTIFGAL_LSE", "LOT2_JC_NOTIFPAR_LSE", "LOT2_JC_NOTIF_CADUCI", "LOT2_JC_NOTIF_SAS", "LOT2_OJRCS_NPAI", "LOT2_OPN_TRES",
        "LOT2_OP_ABD", "LOT2_OP_AREFHH", "LOT2_OP_CHJCS_MASSE", "LOT2_OP_CHJCT_MASSE", "LOT2_OP_COM_PART", "LOT2_OP_COM_SCISS", "LOT2_OP_COM_TRANS",
        "LOT2_OP_ER_MAT", "LOT2_OP_INSHYPOPROV", "LOT2_OP_INSNANTPROV", "LOT2_OP_IP_NOTIF", "LOT2_OP_IP_NOTIF_REQ", "LOT2_OP_LIQA", "LOT2_OP_NAN_PS",
        "LOT2_OP_NOTIF", "LOT2_OP_NOTIF_INT", "LOT2_OP_PDD", "LOT2_OP_RECL", "LOT2_OP_REFU", "LOT2_OP_REJET", "LOT2_OP_REJRET_FONRL", "LOT2_OP_REJ_AG",
        "LOT2_OP_REP_AG", "LOT2_OP_RET_FON", "LOT2_OP_SAIS_CONS", "LOT2_OP_TAXE", "LOT2_OP_TAXE_NOTIF", "LOT2_OP_VGE", "LOT2_OP_VTEA", "LOT2_PJAL_GEN", "LOT2_RECEPISSE_INS",
        "LOT2_RECU", "SURV_INJDCA_ORDO", "SURV_INJ_COUR_CIT", "SURV_INJ_PV_NON", "SURV_INJ_RETROLE", "SURV_INJ_RETROLE_NPA", "SURV_INJ_RROLE", "SURV_INJ_RROLE_PROC",
        "SURV_OPN_RETDBE", "SURV_OPN_RETNPAI", "SURV_OP_INJDBE", "XXXX_BILANS_LETTRORD",
        // Les bordereaux d'inscription en masse : huit editions sur huit (tests/EditionsCheck/Inscriptions.cs).
        "3801_CODE_BARRE_MES", "IM_BORD_INS_ACC", "IM_BORD_INS_ATT", "IM_BORD_INS_REJ",
    };

    /// <summary>Le document Word de l'edition <paramref name="e"/>, fait avec <paramref name="flux"/> ; null si le modele n'a pas de version Word dans la base V3.</summary>
    /// <param name="maquette">La maquette a prendre au lieu de celle de la base : le banc rejoue une edition avec le modele du jour ou RIG v2 l'a faite.</param>
    internal static async Task<byte[]?> DocumentAsync(SqlConnection cn, MoteurModelesHtml.Edition e, XmlDocument flux, DateTime date, CancellationToken ct, byte[]? maquette = null)
    {
        maquette ??= (await DonneesEdition.MaquetteAsync(cn, null, e.Maquette, ct)).Docx;
        if (maquette is null) return null;
        var simples = await DonneesEdition.GreffeAsync(cn, null, await GreffeEditions.CodeGreffeAsync(cn, ct), date, e.Designation, e.BlocAdresse, e.Reference, ct);
        return Fabriquer(maquette, simples, flux, await MoteurModelesHtml.ElementsAsync(cn, ct));
    }

    /// <summary>La maquette fusionnee, ses images et ses codes carres poses.</summary>
    internal static byte[] Fabriquer(byte[] maquette, IReadOnlyDictionary<string, string> greffe, XmlDocument flux, IReadOnlyDictionary<string, MoteurModelesHtml.ElementFusion> elements)
    {
        var simples = new Dictionary<string, string>(greffe, StringComparer.OrdinalIgnoreCase);
        // Un champ nomme une image par sa reference seule ou precedee de « -- » (ProxyImageMergingCallBack.FieldMerging).
        foreach (var reference in elements.Keys)
        {
            simples.TryAdd(reference, Marque(reference));
            simples.TryAdd("--" + reference, Marque(reference));
        }
        // Les references du dossier, hors de toute region : LOT2_CERT_OPP, « Nos réf : --NumGestion / --Denomination ». Regle lue sur les documents de RIG v2 (4446667, 4448376), pas dans
        // sa source : le commit 864dbb720 ne la porte pas encore.
        var dossier = flux.SelectSingleNode("/DOCUMENT/ETAPE[@LIBELLE='Info sur le Dossier RCS']/OPERATION[@LIBELLE='Info sur le Dossier RCS']");
        foreach (var (champ, ult) in new[] { ("--NumGestion", "Num gestion"), ("--Denomination", "Denomination") })
            if (dossier?.SelectSingleNode($"ULT[@LIBELLE='{ult}']/@VALEUR")?.Value is { } valeur) simples.TryAdd(champ, WebUtility.UrlDecode(valeur));
        var donnees = new DonneesFusion(simples, XElement.Parse(flux.DocumentElement!.OuterXml)) { CommeAspose = true };
        return Poser(FusionMaquette.Fusionner(maquette, donnees), elements);
    }

    private static string Marque(string reference) => $"{{%image:{reference}%}}";

    /// <summary>Une image a poser (<see cref="Marque"/>), un code carre (AmiAsposeWord.FusionnerDatamatrix), ou une balise que RIG v2 efface a l'enregistrement (_deleteTags).</summary>
    private static readonly Regex APoser = new(@"\{%image:(?<image>[^%]+)%\}|\{#(?<code>[^#]+)#\}|\(SB3?\)|\(\$Saut_page_relatif\)|\(\$Fin_Page\)", RegexOptions.CultureInvariant);

    private static byte[] Poser(byte[] docx, IReadOnlyDictionary<string, MoteurModelesHtml.ElementFusion> elements)
    {
        var parties = FusionDocx.Lire(docx);
        var paquet = new FusionDocx.Paquet(parties);
        foreach (var nom in parties.Keys.Where(FusionDocx.EstPartieTexte).ToList())
        {
            var xml = XDocument.Parse(Encoding.UTF8.GetString(parties[nom]).TrimStart('\uFEFF'), LoadOptions.PreserveWhitespace);
            var pose = false;
            foreach (var p in xml.Descendants(FusionMaquette.W + "p").ToList())
                for (var fait = PoserUn(p, nom, paquet, elements); fait; fait = PoserUn(p, nom, paquet, elements)) pose = true;
            if (pose) parties[nom] = FusionDocx.Ecrire(xml);
        }
        return paquet.Ecrire();
    }

    /// <summary>Remplace la premiere marque du paragraphe, meme eclatee sur plusieurs courses (la valeur d'un champ a la sienne) ; faux quand il n'en a plus.</summary>
    private static bool PoserUn(XElement p, string partie, FusionDocx.Paquet paquet, IReadOnlyDictionary<string, MoteurModelesHtml.ElementFusion> elements)
    {
        var w = FusionMaquette.W;
        var textes = p.Descendants(w + "t").Where(t => t.Ancestors(w + "p").First() == p).ToList();
        if (APoser.Match(string.Concat(textes.Select(t => t.Value))) is not { Success: true } m) return false;
        var course = m.Groups["image"].Success && elements.TryGetValue(m.Groups["image"].Value, out var e) && FusionDocx.Image.De(e.Octets) is { } image
            ? paquet.RunImage(partie, image, Taille(e.Reference, image).Largeur, Taille(e.Reference, image).Hauteur, null)
            : m.Groups["code"].Success ? CodeCarre(m.Groups["code"].Value, partie, paquet) : null;
        var position = 0;
        foreach (var t in textes)
        {
            var (debut, texte) = (position, t.Value);
            position += texte.Length;
            var (de, a) = (Math.Max(m.Index - debut, 0), Math.Min(m.Index + m.Length - debut, texte.Length));
            if (de >= texte.Length || a <= 0) continue;
            t.Value = texte[..de];
            t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
            if (debut + de != m.Index && a == texte.Length) continue;
            // La course qui porte le debut de la marque se coupe la : ce qui precede, l'image, ce qui suit.
            var origine = t.Parent!;
            var suite = new XElement(w + "r", origine.Element(w + "rPr") is { } rPr ? new XElement(rPr) : null,
                a < texte.Length ? new XElement(w + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), texte[a..]) : null, t.ElementsAfterSelf().Select(x => new XElement(x)));
            t.ElementsAfterSelf().Remove();
            if (suite.Elements().Any(x => x.Name != w + "rPr")) origine.AddAfterSelf(suite);
            if (debut + de == m.Index && course is not null) origine.AddAfterSelf(course);
        }
        return true;
    }

    /// <summary>La taille d'une image du greffe, en pixels (ElementFusionMergingCallback.ImageFieldMergingManuel) : « SCEAU » au plus 90 de haut ; un autre sceau ou une signature 90 ;
    /// un logo au tiers (33 %) ; les autres a leur taille.</summary>
    private static (int Largeur, int Hauteur) Taille(string reference, FusionDocx.Image i)
    {
        const int hauteurSceau = 90;
        var nom = reference.ToLowerInvariant();
        if (nom == "sceau") return i.HauteurPx > hauteurSceau ? ((int)Math.Round(i.LargeurPx * (double)hauteurSceau / i.HauteurPx), hauteurSceau) : (i.LargeurPx, i.HauteurPx);
        if (nom.Contains("sceau", StringComparison.Ordinal) || nom.Contains("signature", StringComparison.Ordinal)) return (i.LargeurPx * hauteurSceau / i.HauteurPx, hauteurSceau);
        return nom.Contains("logo", StringComparison.Ordinal) ? (i.LargeurPx * 33 / 100, i.HauteurPx * 33 / 100) : (i.LargeurPx, i.HauteurPx);
    }

    /// <summary>
    /// « 40, JUDO123 » : le code carre de RIG v2 (DatamatrixReplacingCallback) ; null si la balise n'a pas de code (RIG v2 la laisse, la V3 l'efface). Un code fait d'un seul blanc en est un pour RIG v2
    /// (« {# 40, #} », la donnee manque : G38DBEexeORDASTR1000, 4447961) : il dessine le plus petit symbole. La taille demandee ne sert pas : l'image
    /// a celle d'AmiAsposeBarCode.GetDataMatrix(code, marge, 96) -- deux pixels par module, douze de marge a gauche et en haut, onze a droite et en bas (51 pour 14 modules, edition 4448070) --
    /// et elle flotte a droite de sa colonne, sans deplacer le texte. Le code se prend avec ses blancs (« {# 35, 2022O01234 #} ») : RIG v2 les encode, et le symbole en grandit d'un cran (4447724).
    /// </summary>
    private static XElement? CodeCarre(string balise, string partie, FusionDocx.Paquet paquet)
    {
        if (balise.Split(',', 2) is not [var demandee, var code] || !int.TryParse(demandee.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _) || code.Length == 0) return null;
        const int pixelsParModule = 2, marge = 12;
        var taille = DataMatrix.Grille(code).GetLength(0) * pixelsParModule + 2 * marge - 1;
        var course = paquet.RunImage(partie, new FusionDocx.Image(DataMatrix.Png(code, taille, marge, pixelsParModule), "png", taille, taille), taille, taille, null);
        XNamespace wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
        var enLigne = course.Descendants(wp + "inline").Single();
        enLigne.ReplaceWith(new XElement(wp + "anchor", new XAttribute("distT", 0), new XAttribute("distB", 0), new XAttribute("distL", 0), new XAttribute("distR", 0), new XAttribute("simplePos", 0),
            new XAttribute("relativeHeight", 251657216), new XAttribute("behindDoc", 0), new XAttribute("locked", 0), new XAttribute("layoutInCell", 1), new XAttribute("allowOverlap", 1),
            new XElement(wp + "simplePos", new XAttribute("x", 0), new XAttribute("y", 0)),
            new XElement(wp + "positionH", new XAttribute("relativeFrom", "column"), new XElement(wp + "align", "right")),
            new XElement(wp + "positionV", new XAttribute("relativeFrom", "paragraph"), new XElement(wp + "posOffset", 0)),
            enLigne.Element(wp + "extent"), new XElement(wp + "wrapNone"), enLigne.Element(wp + "docPr"), new XElement(wp + "cNvGraphicFramePr"), enLigne.Elements().Last()));
        return course;
    }
}

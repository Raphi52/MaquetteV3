using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// UN NUMÉRO QUI N'EST PAS CELUI D'UN DOSSIER RCS : la procédure collective, l'instance ou l'inscription qui le porte, et ce que sa page montre.
/// LECTURE SEULE (LectureV2). Dans la base V3 : DOSSIER_RCS = rcs.Dossier, ENTREPRISE = rcs.Identite, INSCRIPTION = rec.Inscription,
/// CREANCE_END = rec.Creance, ADRESSE_BASE = rcs.Adresse (Serveur/Recopie/FichesV3.cs) ; les autres tables, v2.* telles quelles.
/// Plan-000b8029, lot 6, 17/12/2026.
///
/// SOURCE (ancien RIG ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier).
///   - LE LIEN DE LA DEMANDE À SON AFFAIRE : RIG v2 n'en garde pas d'autre que le numéro. « Envoyer vers VGED » de la recherche des demandes
///     (PROC_DEMANDE\RESULTATS\OPE_RESULTATS.cs:1031-1110) prend le numéro de la ligne (colNumDossier = DMND_NUM_INDICATIF), lui cherche ses
///     types (Numerotation\Numero.cs:259-315, GetTypesNumero) et ouvre ce qui le porte : demande, dossier RCS, non-inscrit, instance, inscription.
///     Une demande « Admission créance » (INTCREA) a pour numéros celui de la PC (CreanceTransitoire.SauveImportation, :1074-1079), sans
///     DMND_ID_DSRCS ; une mention en marge (MMA), celui de l'inscription, avec DMND_ID_INSCR. GetTypesNumero décide sur la FORME (les
///     lettres de numérotation du greffe) : ici, le type est celui de la table qui porte le numéro, PC d'abord, puis instance, puis inscription.
///   - LA PROCÉDURE COLLECTIVE (PROC_VJUD, étape ETP_VJUD_PC ; proc_vjud.md §5) : sa fiche (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\
///     ETP_PROCCOLL_READONLY\OPE_PROCCOLL_READONLY.cs:96-283) -- type, ouverture, cessation des paiements, sauvegarde, acte de saisine,
///     solution, clôture, régimes, catégorie juridique, adresse ; ses ORGANES (:229-283), juges-commissaires (ETRE_JUGE_COMM : JCT, JC, JCS)
///     puis mandataires (GERER_PC : ADJ, RDC, LQJ, LIQ, MDJ, MJ, CEP, COP), ceux dont la mission n'est pas finie, nommés comme
///     Outils.FormerNomComplet (JUDICIAIRE\Fonctions diverses\Outils.cs:663-669). Son titre (ProcedureCollective.MetierTitreBase, :159-200) :
///     le nom de l'affaire (PRCLL_NOM_AFFAIRE). Son débiteur : le dossier RCS PRCLL_ID_DSRCS (OPE_PROCCOLL_READONLY.cs:473 l'ouvre pour son Kbis).
///     Ses DÉCISIONS : celles des instances de la PC (ProcedureCollective.cs:5818-5821, INSTANCE.INSTN_ID_PRCLL puis DECISION_JUDICIAIRE.DCJDC_ID_INSTN),
///     montrées comme OPE_ENTITE_JUDICIAIRE_DECISION_READONLY.cs:215-245 (date, type, minute) ; ses ÉVÉNEMENTS (EVNPR_ID_PRCLL) survenus et à venir
///     (ListeEvenementsProcedureSurvenus / FutursSeuls, ProcedureCollective.cs:565-600 : un événement sans code n'y est pas, un délai expiré non plus) ;
///     ses DOCUMENTS : la GED judiciaire de l'entité (« GED_PC », FORM_VJUD.cs:187-218 ; VIDIGED_INDEX de type PROCEDURE_COLLECTIVE), sans les
///     rejetés (OPE_RECHERCHE_DOC.cs:376), conservés dans VidiGED.
///   - LES ÉDITIONS d'une PC ou d'une instance (conv-3072, 23/12/2026) : celles des demandes que DOSSIER_DEMANDE lui rattache (séquenceur « 2P » ou « 2J »,
///     ProcedureCollective.cs:812, Instance.cs:4761-4767), comme un dossier RCS montre celles des siennes (LecturePiecesDossier.RequeteEditions). Mesuré sur
///     RIG_DEV depuis juin 2025 : ce lien porte 99 % des éditions d'événement, d'instance ou de PC, et 85 % de celles d'une décision rédigée (REDA). ÉCART NOMMÉ :
///     une demande qui sert plusieurs affaires sans leur être rattachée (rédaction en masse) n'y est pas ; les lignes d'édition du lot 1 (LIGNE_EDITION) non plus.
///   - L'INSTANCE (ETP_VJUD_INS, proc_vjud.md §4) : nature de l'affaire, enrôlement, acte introductif, juge, la PC qu'elle sert, ses PARTIES
///     (PARTIE, par qualité puis rang) ; ses décisions (DCJDC_ID_INSTN), ses événements (EVNPR_ID_INSTN) et sa GED (type INSTANCE). Son dossier RCS :
///     celui de la première partie qui en a un (PROC_VDOSSIER\PROC_VGED.cs:258-262, FDDA 18054).
///   - L'INSCRIPTION (PROC_VINS ; Inscription\Inscription.cs) : type, dates d'inscription, d'effet et de péremption, débiteurs (DEBITEUR_END),
///     créance (CREANCE_END), créanciers (CREANCIER), mentions en marge (MENTION_MARGINALE) et radiation (RADIATION_TOTALE) ; ses documents, comme
///     la branche « Inscriptions privilèges » d'un dossier (LecturePiecesDossier.cs) : formalités d'endettement et annexes. Son dossier RCS :
///     celui de l'entreprise débitrice (Inscription.DossiersRCS, :1172-1186). ÉCART NOMMÉ : plusieurs dossiers -> RIG v2 en fait choisir un
///     (PROC_VGED.cs:220-223) ; ici, le plus récent non radié, sinon le plus récent.
///
/// INDEX : les clés primaires exceptées, sont cherchées ou jointes v2.PROCEDURE_COLLECTIVE.PRCLL_NUM_PC, v2.INSTANCE.INSTN_NUM_ROLE et .INSTN_ID_PRCLL,
/// rec.Inscription.NumeroInscription, rcs.Dossier.IdEntreprise, v2.ETRE_JUGE_COMM.ETJCM_ID_PRCLL, v2.GERER_PC.GRRPC_ID_PRCLL,
/// v2.DECISION_JUDICIAIRE.DCJDC_ID_INSTN, v2.EVENEMENT_PROCEDURE.EVNPR_ID_PRCLL et .EVNPR_ID_INSTN, v2.VIDIGED_INDEX.VGIDX_ID_ENTITE (avec
/// VGIDX_TYPE_ENTITE), v2.PARTIE.PRT_ID_INSTN, v2.DEBITEUR_END.DBEND_ID_INSCR, v2.CREANCIER.CREND_ID_INSCR, v2.MENTION_MARGINALE.MNMRG_ID_INSCR,
/// v2.RADIATION_TOTALE.RDTTL_ID_INSCR, v2.FORMALITE_ENDETTEMENT.FMEDT_ID_INSCR, .FMEDT_ID_MNMRG et .FMEDT_ID_RDTTL,
/// v2.INSCRIPTION_GED_ANNEXES.INSGA_ID_INSCR, v2.DOSSIER_DEMANDE.DSSDM_VALEUR_SEQUENCEUR (avec DSSDM_CODE_SEQUENCEUR), v2.DEMANDE_EDITION.DMNED_ID_DMND.
/// </summary>
public static class LectureDossierJudiciaire
{
    // Le type du numéro, lu en base : la table qui le porte.
    private const string RequeteNature = """
        SELECT TOP (1) n.Nature, n.Id FROM (
            SELECT 1 AS Rang, 'procedure-collective' AS Nature, p.PRCLL_ID_PRCLL AS Id FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_NUM_PC = @numero
            UNION ALL SELECT 2, 'instance', i.INSTN_ID_INSTN FROM v2.INSTANCE AS i WHERE i.INSTN_NUM_ROLE = @numero
            UNION ALL SELECT 3, 'inscription', s.Id FROM rec.Inscription AS s WHERE s.NumeroInscription = @numero) AS n
        ORDER BY n.Rang, n.Id DESC
        """;

    private const string Designation = LecteurKbisInterne.Designation;

    private const string RequetePc = $"""
        SELECT p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, p.PRCLL_DATE_OUVERTURE, p.PRCLL_DATE_CESS_PAIEMENT, p.PRCLL_DATE_SAUVEGARDE,
               p.PRCLL_DATE_ACTE, p.PRCLL_DATE_SOLUTION, p.PRCLL_DATE_CLOTURE, p.PRCLL_CODE_CLOTURE, p.PRCLL_ID_ADRBS,
               tp.R_TYPEPC_LIBELLE_ECRAN AS TypePc, so.R_CODESOLUTI_LIBELLE_ECRAN AS Solution, cl.R_CODECLOTUR_LIBELLE_ECRAN AS Cloture,
               ro.R_REGIMEPC_LIBELLE_ECRAN AS RegimeOuverture, rg.R_REGIMEPC_LIBELLE_ECRAN AS Regime, cj.Libelle AS Categorie,
               ap.R_CODEACTEPR_LIBELLE_ECRAN AS ActeSaisine, s.NumeroGestion, COALESCE(s.Siren, e.SirenDeclare) AS Siren, {Designation} AS Designation
        FROM v2.PROCEDURE_COLLECTIVE AS p
        LEFT JOIN v2.TYPE_PC AS tp ON tp.R_TYPEPC_VALEUR = p.PRCLL_TYPE_PC
        LEFT JOIN v2.CODE_SOLUTION AS so ON so.R_CODESOLUTI_VALEUR = p.PRCLL_CODE_SOLUTION
        LEFT JOIN v2.CODE_CLOTURE AS cl ON cl.R_CODECLOTUR_VALEUR = p.PRCLL_CODE_CLOTURE
        LEFT JOIN v2.REGIME_PC AS ro ON ro.R_REGIMEPC_VALEUR = p.PRCLL_REGIME_PC_OUV
        LEFT JOIN v2.REGIME_PC AS rg ON rg.R_REGIMEPC_VALEUR = p.PRCLL_REGIME_PC
        LEFT JOIN ref.CategorieJuridique AS cj ON cj.Code = p.PRCLL_CATEGORIE_JURIDIQUE
        LEFT JOIN v2.CODE_ACTE_PROCE AS ap ON ap.R_CODEACTEPR_VALEUR = p.PRCLL_CODE_ACTE_PROCE
        LEFT JOIN rcs.Dossier AS s ON s.Id = p.PRCLL_ID_DSRCS
        LEFT JOIN rcs.Identite AS e ON e.Id = COALESCE(s.IdIdentite, p.PRCLL_ID_RPRTR)
        WHERE p.PRCLL_ID_PRCLL = @id
        """;

    // Les organes de la PC, mission en cours : les juges-commissaires puis les mandataires, dans l'ordre de OPE_PROCCOLL_READONLY.cs:233-277.
    private const string RequeteOrganes = """
        SELECT o.Rang, o.Fonction, o.Civilite, o.Nom, o.Prenom, f.R_FONCTIONPC_LIBELLE_ECRAN AS Libelle, cv.LibelleAbrege AS Abrege
        FROM (SELECT CASE j.ETJCM_FONCTION_PC WHEN 'JCT' THEN 1 WHEN 'JC' THEN 2 ELSE 3 END AS Rang, j.ETJCM_NUM_ORDRE AS Ordre, j.ETJCM_ID_ETJCM AS Id,
                     j.ETJCM_FONCTION_PC AS Fonction, g.JUG_CIVILITE AS Civilite, g.JUG_NOM AS Nom, g.JUG_PRENOM AS Prenom
              FROM v2.ETRE_JUGE_COMM AS j JOIN v2.JUGE AS g ON g.JUG_ID_JUG = j.ETJCM_ID_JUG
              WHERE j.ETJCM_ID_PRCLL = @id AND ISNULL(j.ETJCM_FIN_MISSION, 0) = 0 AND j.ETJCM_FONCTION_PC IN ('JCT', 'JC', 'JCS')
              UNION ALL
              SELECT 10 + CASE m.GRRPC_FONCTION_PC WHEN 'ADJ' THEN 1 WHEN 'RDC' THEN 2 WHEN 'LQJ' THEN 3 WHEN 'LIQ' THEN 4 WHEN 'MDJ' THEN 5 WHEN 'MJ' THEN 6
                                                   WHEN 'CEP' THEN 7 ELSE 8 END, m.GRRPC_NUM_ORDRE, m.GRRPC_ID_GRRPC,
                     m.GRRPC_FONCTION_PC, x.MNDPC_CIVILITE, x.MNDPC_NOM, x.MNDPC_COMPLEMENT_NOM
              FROM v2.GERER_PC AS m JOIN v2.MANDATAIRE_PC AS x ON x.MNDPC_ID_MNDPC = m.GRRPC_ID_MNDPC
              WHERE m.GRRPC_ID_PRCLL = @id AND ISNULL(m.GRRPC_FIN_MISSION, 0) = 0
                AND m.GRRPC_FONCTION_PC IN ('ADJ', 'RDC', 'LQJ', 'LIQ', 'MDJ', 'MJ', 'CEP', 'COP')) AS o
        LEFT JOIN v2.FONCTION_PC AS f ON f.R_FONCTIONPC_VALEUR = o.Fonction
        LEFT JOIN ref.Civilite AS cv ON cv.Code = o.Civilite
        ORDER BY o.Rang, o.Ordre, o.Id
        """;

    private const string RequeteInstance = """
        SELECT i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, i.INSTN_DATE_ENROLEMENT, i.INSTN_DATE_ACTE, i.INSTN_ID_PRCLL,
               na.R_NATUREAFFA_LIBELLE_ECRAN AS Nature, ap.R_CODEACTEPR_LIBELLE_ECRAN AS Acte, g.JUG_CIVILITE, cv.LibelleAbrege AS Abrege,
               g.JUG_NOM, g.JUG_PRENOM, p.PRCLL_NUM_PC
        FROM v2.INSTANCE AS i
        LEFT JOIN v2.NATURE_AFFAIRE AS na ON na.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE
        LEFT JOIN v2.CODE_ACTE_PROCE AS ap ON ap.R_CODEACTEPR_VALEUR = i.INSTN_CODE_ACTE_PROCE
        LEFT JOIN v2.JUGE AS g ON g.JUG_ID_JUG = i.INSTN_ID_JUG
        LEFT JOIN ref.Civilite AS cv ON cv.Code = g.JUG_CIVILITE
        LEFT JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
        WHERE i.INSTN_ID_INSTN = @id
        """;

    private const string RequeteParties = $"""
        SELECT pa.PRT_ID_PRT, pa.PRT_QUALIF_PARTIE, qp.R_QUALIFPART_LIBELLE_ECRAN AS Qualite, COALESCE(NULLIF(LTRIM(RTRIM(pa.PRT_DESIGNATION)), ''), pa.PRT_NOM) AS Nom,
               pa.PRT_SIREN, s.NumeroGestion, s.Siren, {Designation} AS Designation
        FROM v2.PARTIE AS pa
        LEFT JOIN v2.QUALIF_PARTIE AS qp ON qp.R_QUALIFPART_VALEUR = pa.PRT_QUALIF_PARTIE
        LEFT JOIN rcs.Dossier AS s ON s.Id = pa.PRT_ID_DSRCS
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        WHERE pa.PRT_ID_INSTN = @id
        ORDER BY pa.PRT_QUALIF_PARTIE, pa.PRT_NUM_ORDRE, pa.PRT_ID_PRT
        """;

    // Les décisions des instances visées (/*instances*/ : la PC, ou l'instance elle-même), la plus récente d'abord.
    private const string RequeteDecisions = """
        SELECT d.DCJDC_ID_DCJDC, d.DCJDC_DATE, d.DCJDC_DATE_PREVUE, d.DCJDC_NUM_REPERTOIRE, td.R_TYPEDECISI_LIBELLE_ECRAN AS Type,
               i.INSTN_NUM_ROLE, na.R_NATUREAFFA_LIBELLE_ECRAN AS Nature, g.JUG_CIVILITE, cv.LibelleAbrege AS Abrege, g.JUG_NOM, g.JUG_PRENOM
        FROM v2.DECISION_JUDICIAIRE AS d
        JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
        LEFT JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
        LEFT JOIN v2.NATURE_AFFAIRE AS na ON na.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE
        LEFT JOIN v2.JUGE AS g ON g.JUG_ID_JUG = d.DCJDC_ID_JUG
        LEFT JOIN ref.Civilite AS cv ON cv.Code = g.JUG_CIVILITE
        WHERE /*instances*/
        ORDER BY COALESCE(d.DCJDC_DATE, d.DCJDC_DATE_PREVUE) DESC, i.INSTN_NUM_ROLE DESC, d.DCJDC_NUM_ORDRE DESC, d.DCJDC_ID_DCJDC DESC
        """;

    // Les événements de l'entité (/*entite*/), survenus puis à venir ; ni sans code, ni à délai expiré.
    private const string RequeteEvenements = """
        SELECT v.EVNPR_ID_EVNPR, v.EVNPR_CODE_EVE_PRO, c.R_CODEEVEPRO_LIBELLE_ECRAN AS Libelle, CAST(ISNULL(v.EVNPR_SURVENU, 0) AS bit) AS Survenu,
               v.EVNPR_DATE, v.EVNPR_DATE_FIXE, v.EVNPR_DATE_MINI, v.EVNPR_DATE_MAXI, v.EVNPR_TEXTE
        FROM v2.EVENEMENT_PROCEDURE AS v
        LEFT JOIN v2.CODE_EVE_PRO AS c ON c.R_CODEEVEPRO_VALEUR = v.EVNPR_CODE_EVE_PRO
        WHERE /*entite*/ AND v.EVNPR_CODE_EVE_PRO IS NOT NULL AND (ISNULL(v.EVNPR_SURVENU, 0) = 1 OR ISNULL(v.EVNPR_DELAI_EXPIRE, 0) = 0)
        ORDER BY CASE WHEN ISNULL(v.EVNPR_SURVENU, 0) = 1 THEN 0 ELSE 1 END,
                 CASE WHEN ISNULL(v.EVNPR_SURVENU, 0) = 1 THEN v.EVNPR_DATE ELSE v.EVNPR_DATE_FIXE END DESC, v.EVNPR_ID_EVNPR DESC
        """;

    // Le document d'une édition de l'affaire n'y est pas deux fois : la V3 classe aussi ce qu'elle produit dans la GED judiciaire (GedGreffe.RangerProduitAsync), sous le même
    // identifiant et la nature par défaut du greffe (« Assignation » pour une fiche d'instance, vu sur 2022J00003) ; ses éditions le nomment mieux.
    private const string RequeteGed = """
        SELECT x.VGIDX_ID_VGIDX, x.VGIDX_LIBELLE, x.VGIDX_EXTENSION, x.VGIDX_DATE_RECEPTION, x.VGIDX_NB_PAGES, x.VGIDX_NOM_DEPOSANT, x.VGIDX_GUID_DOCUMENT, n.VGPRM_LIBELLE AS Nature
        FROM v2.VIDIGED_INDEX AS x
        OUTER APPLY (SELECT TOP (1) p.VGPRM_LIBELLE FROM v2.VIDIGED_PARAMETRAGE AS p
                     WHERE p.VGPRM_CODE = x.VGIDX_NATURE_DOC AND p.VGPRM_TYPE = 'NATURE_DOC' ORDER BY p.VGPRM_ID_VGPRM) AS n
        WHERE x.VGIDX_TYPE_ENTITE = @type AND x.VGIDX_ID_ENTITE = @id AND ISNULL(x.VGIDX_ETAT, '') <> 'R'
          AND NOT EXISTS (SELECT 1 FROM v2.DOSSIER_DEMANDE AS l JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = l.DSSDM_ID_DMND
                          WHERE l.DSSDM_VALEUR_SEQUENCEUR = @valeur AND l.DSSDM_CODE_SEQUENCEUR = @sequenceur
                            AND e.DMNED_NUM_DOCUMENT_EDITION = CONVERT(varchar(36), x.VGIDX_GUID_DOCUMENT))
        ORDER BY x.VGIDX_DATE_RECEPTION DESC, x.VGIDX_ID_VGIDX DESC
        """;

    // Les éditions des demandes rattachées à l'affaire. EnBase : le fichier est là, sans le lire (une édition sans numéro de document n'est pas encore
    // produite : le serveur la fabrique ou le dit à l'ouverture), comme LecturePiecesDossier.RequeteEditions. Son libellé est celui du document seul : la source d'une
    // édition judiciaire est un code et une date d'événement (« NOIP - 13/01/2022 (EP n° 1) »).
    private const string RequeteEditions = """
        SELECT e.DMNED_ID_DMNED, COALESCE(NULLIF(LTRIM(RTRIM(e.DMNED_LIBELLE_DOCUMENT)), ''), e.DMNED_LIBELLE_SOURCE) AS Libelle,
               COALESCE(e.DMNED_DATE_PRE_GENERATION, e.DMNED_DATE_CREATION, d.DMND_DATE_CREATION) AS Du,
               e.DMNED_DESIGNATION_DESTINATAIRE, d.DMND_NUM_DEMANDE, g.GDRG_EXTENSION, g.GDRG_NB_PAGE, CONVERT(varchar(36), g.GDRG_GUID_VIDIGED) AS Guid,
               CAST(CASE WHEN e.DMNED_NUM_DOCUMENT_EDITION IS NULL OR g.GDRG_FICHIER IS NOT NULL OR g.GDRG_FICHIER_PDF IS NOT NULL THEN 1 ELSE 0 END AS bit) AS EnBase
        FROM (SELECT DISTINCT l.DSSDM_ID_DMND AS Id FROM v2.DOSSIER_DEMANDE AS l WHERE l.DSSDM_VALEUR_SEQUENCEUR = @valeur AND l.DSSDM_CODE_SEQUENCEUR = @sequenceur) AS n
        JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = n.Id
        JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.DMND_ID_DMND
        LEFT JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
        ORDER BY Du DESC, e.DMNED_ID_DMNED DESC
        """;

    private const string RequeteInscription = """
        SELECT i.Id, i.NumeroInscription, i.DateInscription, i.DateEffet, i.DatePeremption, t.R_TYPEINSCRI_LIBELLE_ECRAN AS Type,
               c.MontantTotal, c.Monnaie, r.RDTTL_DATE_RADIATION
        FROM rec.Inscription AS i
        LEFT JOIN v2.TYPE_INSCRIPTION AS t ON t.R_TYPEINSCRI_VALEUR = i.TypeInscription
        LEFT JOIN rec.Creance AS c ON c.Id = i.IdCreance
        OUTER APPLY (SELECT TOP (1) x.RDTTL_DATE_RADIATION FROM v2.RADIATION_TOTALE AS x WHERE x.RDTTL_ID_INSCR = i.Id ORDER BY x.RDTTL_ID_RDTTL DESC) AS r
        WHERE i.Id = @id
        """;

    // Les débiteurs (DEBITEUR_END, Inscription.cs:521) et le dossier RCS de leur entreprise : le plus récent non radié, sinon le plus récent.
    private static readonly string RequeteDebiteurs = $"""
        SELECT b.DBEND_ID_DBEND, COALESCE(NULLIF(LTRIM(RTRIM(b.DBEND_DENOMINATION)), ''), NULLIF(LTRIM(RTRIM(b.DBEND_DESIGNATION)), ''),
                                          LTRIM(RTRIM(CONCAT(b.DBEND_PATRONYME, ' ', b.DBEND_PRENOMS)))) AS Nom,
               b.DBEND_NUM_SIREN, s.NumeroGestion, s.Siren, {Designation} AS Designation
        FROM v2.DEBITEUR_END AS b
        OUTER APPLY (SELECT TOP (1) d.* FROM rcs.Dossier AS d WHERE d.Genre = 'Rcs' AND {PersonnesRcs.MemePersonne("d.IdIdentite", "b.DBEND_ID_RPRTR")}
                     ORDER BY CASE WHEN d.DateRadiation IS NULL THEN 0 ELSE 1 END, d.Id DESC) AS s
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        WHERE b.DBEND_ID_INSCR = @id
        ORDER BY b.DBEND_NUM_ORDRE, b.DBEND_ID_DBEND
        """;

    // Les créanciers (CREANCIER par CREND_NUM_ORDRE, Inscription.cs:617).
    private const string RequeteCreanciers = """
        SELECT LTRIM(RTRIM(CONCAT(c.CREND_NOM, ' ', c.CREND_PRENOMS))) AS Nom
        FROM v2.CREANCIER AS c
        WHERE c.CREND_ID_INSCR = @id
        ORDER BY c.CREND_NUM_ORDRE, c.CREND_ID_CREND
        """;

    private const string RequeteMentions = """
        SELECT m.MNMRG_ID_MNMRG, m.MNMRG_DATE, m.MNMRG_TYPE_MMA, t.R_TYPEMMA_LIBELLE_ECRAN AS Libelle, m.MNMRG_TEXTE_MENTION
        FROM v2.MENTION_MARGINALE AS m
        LEFT JOIN v2.TYPE_MMA AS t ON t.R_TYPEMMA_VALEUR = m.MNMRG_TYPE_MMA
        WHERE m.MNMRG_ID_INSCR = @id
        ORDER BY m.MNMRG_DATE DESC, m.MNMRG_ID_MNMRG DESC
        """;

    // Les formalités d'endettement de l'inscription (Rang 0), de ses mentions (1) et de sa radiation (2), et les annexes : les mêmes clés que la
    // branche « Inscriptions privilèges » d'un dossier (LecturePiecesDossier.cs).
    private const string RequeteEndettement = """
        SELECT f.FMEDT_ID_FMEDT AS Id, 0 AS Rang, i.DateInscription AS Du, f.FMEDT_VIDI_GUID AS Guid, f.FMEDT_VIDI_NB_PAGE AS Pages
        FROM rec.Inscription AS i JOIN v2.FORMALITE_ENDETTEMENT AS f ON f.FMEDT_ID_INSCR = i.Id AND f.FMEDT_ID_MNMRG IS NULL AND f.FMEDT_ID_RDTTL IS NULL
        WHERE i.Id = @id
        UNION ALL
        SELECT f.FMEDT_ID_FMEDT, 1, m.MNMRG_DATE, f.FMEDT_VIDI_GUID, f.FMEDT_VIDI_NB_PAGE
        FROM v2.MENTION_MARGINALE AS m JOIN v2.FORMALITE_ENDETTEMENT AS f ON f.FMEDT_ID_MNMRG = m.MNMRG_ID_MNMRG
        WHERE m.MNMRG_ID_INSCR = @id
        UNION ALL
        SELECT f.FMEDT_ID_FMEDT, 2, r.RDTTL_DATE_RADIATION, f.FMEDT_VIDI_GUID, f.FMEDT_VIDI_NB_PAGE
        FROM v2.RADIATION_TOTALE AS r JOIN v2.FORMALITE_ENDETTEMENT AS f ON f.FMEDT_ID_RDTTL = r.RDTTL_ID_RDTTL
        WHERE r.RDTTL_ID_INSCR = @id
        UNION ALL
        SELECT x.INSGA_ID_INSGA, 3, x.INSGA_DATE_PIECE, x.INSGA_VIDI_GUID, x.INSGA_VIDI_NB_PAGE
        FROM v2.INSCRIPTION_GED_ANNEXES AS x
        WHERE x.INSGA_ID_INSCR = @id
        ORDER BY Du DESC, Rang, Id
        """;

    /// <summary>L'affaire judiciaire ou l'inscription <paramref name="numero"/> (blancs retirés) de la base du greffe ; null si aucune ne le porte.</summary>
    public static async Task<AffaireJudiciaireLue?> LireAsync(SqlConnection baseGreffe, string numero, CancellationToken ct)
    {
        // Les quatre numéros cherchés sont en varchar : un nvarchar ferait parcourir leurs index (décision du lot 10).
        var n = new SqlParameter("@numero", SqlDbType.VarChar) { Value = CriteresConsultation.Numero(numero) };
        if ((await Rangee.ToutesAsync(baseGreffe, RequeteNature, ct, n)).FirstOrDefault() is not { } trouve) return null;
        var id = trouve.N("Id")!.Value;
        var affaire = trouve.T("Nature") switch
        {
            NaturesAffaire.ProcedureCollective => await ProcedureAsync(baseGreffe, id, ct),
            NaturesAffaire.Instance => await InstanceAsync(baseGreffe, id, ct),
            _ => await InscriptionAsync(baseGreffe, id, ct),
        };
        // Une piece numerisee par RIG v2 s'ouvre si la GED de la base V3 en a le fichier (lot 1 du plan-e7d4ca9f).
        return affaire is null ? null : affaire with
        {
            Documents = await PiecesNumerisees.ResoudreAsync(baseGreffe, affaire.Documents, ct),
            Editions = await PiecesNumerisees.ResoudreAsync(baseGreffe, affaire.Editions, ct),
        };
    }

    // ================= La procédure collective =================

    private static async Task<AffaireJudiciaireLue?> ProcedureAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        if ((await LignesAsync(cn, RequetePc, id, ct)).FirstOrDefault() is not { } p) return null;
        var adresse = p.N("PRCLL_ID_ADRBS") is { } a && (await LectureDossier.AdressesAsync(cn, [a], ct)).TryGetValue(a, out var lue) ? lue.Texte : "";
        var organes = (await LignesAsync(cn, RequeteOrganes, id, ct))
            .GroupBy(o => Majuscule(o.T("Libelle") is { Length: > 0 } l ? l : o.T("Fonction")))
            .Select(g => new ChampAffaireLu(g.Key, string.Join(" ; ", g.Select(o => NomComplet(o.T("Civilite"), o.T("Abrege"), o.T("Nom"), o.T("Prenom"))).Distinct())));
        var cloture = p.D("PRCLL_DATE_CLOTURE");
        ChampAffaireLu[] champs =
        [
            new("Type de procédure", Majuscule(p.T("TypePc"))),
            new("Ouverture", Jour(p.D("PRCLL_DATE_OUVERTURE")), true),
            new("Cessation des paiements", Jour(p.D("PRCLL_DATE_CESS_PAIEMENT")), true),
            new("Sauvegarde", Jour(p.D("PRCLL_DATE_SAUVEGARDE")), true),
            new("Acte de saisine", Joindre(Majuscule(p.T("ActeSaisine")), Du(p.D("PRCLL_DATE_ACTE")))),
            new("Solution", Joindre(Majuscule(p.T("Solution")), Du(p.D("PRCLL_DATE_SOLUTION")))),
            new("Clôture", Joindre(Majuscule(p.T("Cloture")), Du(cloture))),
            new("Régime à l'ouverture", Majuscule(p.T("RegimeOuverture"))),
            new("Régime", Majuscule(p.T("Regime"))),
            new("Catégorie juridique", Majuscule(p.T("Categorie"))),
            .. organes,
            new("Adresse", adresse),
        ];
        return new AffaireJudiciaireLue(NaturesAffaire.ProcedureCollective, id, p.T("PRCLL_NUM_PC"), Majuscule(p.T("TypePc")), p.T("PRCLL_NOM_AFFAIRE"), p.T("Siren"),
            p.T("NumeroGestion") is { Length: > 0 } g ? new DossierLie(g, p.T("Designation")) : null,
            cloture is not null || p.T("PRCLL_CODE_CLOTURE").Length > 0 ? Joindre("clôturée", Du(cloture, "le")) : "",
            Remplis(champs), await DecisionsAsync(cn, "i.INSTN_ID_PRCLL = @id", id, ct), await EvenementsAsync(cn, "v.EVNPR_ID_PRCLL = @id", id, ct),
            await GedAsync(cn, "PROCEDURE_COLLECTIVE", LecteurProceduresCollectives.SequenceurPc, id, ct)) { Editions = await EditionsAsync(cn, LecteurProceduresCollectives.SequenceurPc, id, ct) };
    }

    // ================= L'instance =================

    private static async Task<AffaireJudiciaireLue?> InstanceAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        if ((await LignesAsync(cn, RequeteInstance, id, ct)).FirstOrDefault() is not { } i) return null;
        var parties = await LignesAsync(cn, RequeteParties, id, ct);
        var avecDossier = parties.FirstOrDefault(x => x.T("NumeroGestion").Length > 0);
        ChampAffaireLu[] champs =
        [
            new("Nature de l'affaire", Majuscule(i.T("Nature"))),
            new("Enrôlement", Jour(i.D("INSTN_DATE_ENROLEMENT")), true),
            new("Acte introductif", Joindre(Majuscule(i.T("Acte")), Du(i.D("INSTN_DATE_ACTE")))),
            new("Juge", NomComplet(i.T("JUG_CIVILITE"), i.T("Abrege"), i.T("JUG_NOM"), i.T("JUG_PRENOM"))),
            new("Procédure collective", i.T("PRCLL_NUM_PC"), true),
            .. parties.GroupBy(x => Majuscule(x.T("Qualite") is { Length: > 0 } q ? q : x.T("PRT_QUALIF_PARTIE")))
                      .Select(g => new ChampAffaireLu(g.Key, string.Join(" ; ", g.Select(x => x.T("Nom")).Where(x => x.Length > 0).Distinct()))),
        ];
        return new AffaireJudiciaireLue(NaturesAffaire.Instance, id, i.T("INSTN_NUM_ROLE"), Majuscule(i.T("Nature")), i.T("INSTN_NOM_COURANT"),
            avecDossier?.T("Siren") is { Length: > 0 } siren ? siren : parties.Select(x => x.T("PRT_SIREN")).FirstOrDefault(x => x.Length > 0) ?? "",
            avecDossier is null ? null : new DossierLie(avecDossier.T("NumeroGestion"), avecDossier.T("Designation")), "",
            Remplis(champs), await DecisionsAsync(cn, "i.INSTN_ID_INSTN = @id", id, ct), await EvenementsAsync(cn, "v.EVNPR_ID_INSTN = @id", id, ct),
            await GedAsync(cn, "INSTANCE", VerrouDemandeV2.SequenceurInstance, id, ct)) { Editions = await EditionsAsync(cn, VerrouDemandeV2.SequenceurInstance, id, ct) };
    }

    // ================= L'inscription =================

    private static async Task<AffaireJudiciaireLue?> InscriptionAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        if ((await LignesAsync(cn, RequeteInscription, id, ct)).FirstOrDefault() is not { } i) return null;
        var debiteurs = await LignesAsync(cn, RequeteDebiteurs, id, ct);
        var creanciers = await LignesAsync(cn, RequeteCreanciers, id, ct);
        var avecDossier = debiteurs.FirstOrDefault(x => x.T("NumeroGestion").Length > 0);
        var (radiee, peremption) = (i.D("RDTTL_DATE_RADIATION"), i.D("DatePeremption"));
        ChampAffaireLu[] champs =
        [
            new("Type d'inscription", Majuscule(i.T("Type"))),
            new("Débiteur", string.Join(" ; ", debiteurs.Select(x => x.T("Nom")).Where(x => x.Length > 0))),
            new("Inscription", Jour(i.D("DateInscription")), true),
            new("Effet", Jour(i.D("DateEffet")), true),
            new("Péremption", Jour(peremption), true),
            new("Créance", Montant(i.M("MontantTotal"), i.T("Monnaie"))),
            new("Créancier", string.Join(" ; ", creanciers.Select(x => x.T("Nom")).Where(x => x.Length > 0))),
            new("Radiation", Jour(radiee), true),
        ];
        var mentions = (await LignesAsync(cn, RequeteMentions, id, ct)).Select(m => new EvenementLu($"mention-{m.N("MNMRG_ID_MNMRG")}", m.T("MNMRG_TYPE_MMA"),
            m.T("Libelle") is { Length: > 0 } l ? Majuscule(l) : "Mention en marge", true, m.D("MNMRG_DATE"), null, null, null, m.T("MNMRG_TEXTE_MENTION")));
        var documents = (await LignesAsync(cn, RequeteEndettement, id, ct)).Select(f =>
        {
            var (cle, libelle) = f.N("Rang") switch
            {
                0 => ($"endettement-{f.N("Id")}", "Formalité endettement"),
                1 => ($"endettement-{f.N("Id")}", $"Formalité endettement de la mention du {Jour(f.D("Du"))}"),
                2 => ($"endettement-{f.N("Id")}", $"Formalité endettement de la radiation du {Jour(f.D("Du"))}"),
                _ => ($"annexe-inscription-{f.N("Id")}", "Annexe inscription"),
            };
            return new ElementLu(cle, libelle, f.D("Du"), $"Inscription n°{i.T("NumeroInscription")}", Numerise(f.T("Guid"), "pdf", f.N("Pages")), []);
        });
        return new AffaireJudiciaireLue(NaturesAffaire.Inscription, id, i.T("NumeroInscription"), Majuscule(i.T("Type")),
            debiteurs.Select(x => x.T("Nom")).FirstOrDefault(x => x.Length > 0) ?? "",
            avecDossier?.T("Siren") is { Length: > 0 } siren ? siren : debiteurs.Select(x => x.T("DBEND_NUM_SIREN")).FirstOrDefault(x => x.Length > 0) ?? "",
            avecDossier is null ? null : new DossierLie(avecDossier.T("NumeroGestion"), avecDossier.T("Designation")),
            radiee is not null ? $"radiée le {Jour(radiee)}" : peremption is { } fin && fin.Date < DateTime.Today ? $"périmée le {Jour(fin)}" : "",
            Remplis(champs), [], [.. mentions], [.. documents]);
    }

    // ================= Les listes partagées =================

    private static async Task<DecisionLue[]> DecisionsAsync(SqlConnection cn, string instances, int id, CancellationToken ct)
        => [.. (await LignesAsync(cn, RequeteDecisions.Replace("/*instances*/", instances, StringComparison.Ordinal), id, ct)).Select(d =>
            new DecisionLue($"decision-{d.N("DCJDC_ID_DCJDC")}", d.D("DCJDC_DATE"), d.D("DCJDC_DATE_PREVUE"), Majuscule(d.T("Type")), d.T("DCJDC_NUM_REPERTOIRE"),
                d.T("INSTN_NUM_ROLE"), Majuscule(d.T("Nature")), NomComplet(d.T("JUG_CIVILITE"), d.T("Abrege"), d.T("JUG_NOM"), d.T("JUG_PRENOM"))))];

    private static async Task<EvenementLu[]> EvenementsAsync(SqlConnection cn, string entite, int id, CancellationToken ct)
        => [.. (await LignesAsync(cn, RequeteEvenements.Replace("/*entite*/", entite, StringComparison.Ordinal), id, ct)).Select(v =>
            new EvenementLu($"evenement-{v.N("EVNPR_ID_EVNPR")}", v.T("EVNPR_CODE_EVE_PRO"), Majuscule(v.T("Libelle") is { Length: > 0 } l ? l : v.T("EVNPR_CODE_EVE_PRO")),
                v.B("Survenu"), v.D("EVNPR_DATE"), v.D("EVNPR_DATE_FIXE"), v.D("EVNPR_DATE_MINI"), v.D("EVNPR_DATE_MAXI"), v.T("EVNPR_TEXTE")))];

    private static async Task<ElementLu[]> GedAsync(SqlConnection cn, string type, string sequenceur, int id, CancellationToken ct)
        => [.. (await Rangee.ToutesAsync(cn, RequeteGed, ct, [new SqlParameter("@type", type), new SqlParameter("@id", id), .. Rattachement(sequenceur, id)])).Select(x =>
            // Sa nature et son déposant (« Divers — juge GONON ») : son libellé de VidiGED (« 2023RJ0021-PIECEDIV-JUGE GONON-22/01/2026 10:14:16 ») en dit
            // autant, en codes ; il reste à côté, pour le retrouver dans RIG v2.
            new ElementLu($"ged-{x.N("VGIDX_ID_VGIDX")}",
                x.T("Nature") is { Length: > 0 } nature ? string.Join(" — ", new[] { nature, x.T("VGIDX_NOM_DEPOSANT") }.Where(m => m.Length > 0)) : x.T("VGIDX_LIBELLE"),
                x.D("VGIDX_DATE_RECEPTION"), x.T("Nature").Length > 0 ? x.T("VGIDX_LIBELLE") : "",
                Numerise(x.T("VGIDX_GUID_DOCUMENT"), x.T("VGIDX_EXTENSION").ToLowerInvariant(), x.N("VGIDX_NB_PAGES")), []))];

    /// <summary>Les courriers et les autres éditions des demandes que DOSSIER_DEMANDE rattache à cette affaire, les plus récents d'abord.</summary>
    /// <param name="sequenceur">« 2J » pour une instance, « 2P » pour une procédure collective.</param>
    public static async Task<ElementLu[]> EditionsAsync(SqlConnection cn, string sequenceur, int id, CancellationToken ct)
        => [.. (await Rangee.ToutesAsync(cn, RequeteEditions, ct, Rattachement(sequenceur, id))).Select(e =>
            new ElementLu($"edition-{e.N("DMNED_ID_DMNED")}", Majuscule(e.T("Libelle").Trim()), e.D("Du"),
                $"Édition{(e.T("DMNED_DESIGNATION_DESTINATAIRE") is { Length: > 0 } pour ? " pour " + pour : "")}, demande {e.T("DMND_NUM_DEMANDE")}",
                LecturePiecesDossier.DocumentDeLEdition(e.B("EnBase"), Guid.TryParse(e.T("Guid"), out var g) ? g : null, e.T("GDRG_EXTENSION"), e.N("GDRG_NB_PAGE"),
                                                        e.N("DMNED_ID_DMNED")!.Value), []))];

    /// <summary>L'affaire telle que DOSSIER_DEMANDE la désigne. En varchar : un nvarchar ou un entier ferait parcourir son index.</summary>
    private static SqlParameter[] Rattachement(string sequenceur, int id)
        => [new("@sequenceur", SqlDbType.VarChar) { Value = sequenceur }, new("@valeur", SqlDbType.VarChar) { Value = id.ToString(CultureInfo.InvariantCulture) }];

    // ================= Les mots =================

    private static Task<List<Rangee>> LignesAsync(SqlConnection cn, string sql, int id, CancellationToken ct)
        => Rangee.ToutesAsync(cn, sql, ct, new SqlParameter("@id", id));

    /// <summary>Un document de VidiGED : il y est (son identifiant), ou pas encore numérisé.</summary>
    private static DocumentLu Numerise(string guid, string extension, int? pages)
        => guid.Length > 0 ? new DocumentLu(EtatDocument.VidiGed, extension.Length > 0 ? extension : "pdf", pages, Numerisee: Guid.TryParse(guid, out var g) ? g : null)
                           : new DocumentLu(EtatDocument.NonNumerise);

    /// <summary>Outils.FormerNomComplet (Outils.cs:663-669) : la civilité abrégée, le nom, le prénom ; sans civilité pour une personne morale (PM, ND).</summary>
    private static string NomComplet(string civilite, string abrege, string nom, string prenom)
        => nom.Length == 0 ? "" : (civilite is "PM" or "ND" ? $"{nom} {prenom}" : $"{abrege} {nom} {prenom}").Trim();

    private static ChampAffaireLu[] Remplis(IEnumerable<ChampAffaireLu> champs) => [.. champs.Where(c => c.Valeur.Length > 0)];

    private static string Jour(DateTime? d) => FormeLigne.Date(d);

    private static string Du(DateTime? d, string mot = "du") => d is null ? "" : $"{mot} {Jour(d)}";

    private static string Joindre(params string[] morceaux) => string.Join(" ", morceaux.Where(m => m.Length > 0));

    /// <summary>« liquidation judiciaire » : « Liquidation judiciaire », comme une valeur en tête de ligne.</summary>
    private static string Majuscule(string texte) => texte.Length == 0 ? "" : char.ToUpper(texte[0], CultureInfo.GetCultureInfo("fr-FR")) + texte[1..];

    private static string Montant(decimal? montant, string monnaie)
        => montant is { } m ? $"{m.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"))} {(monnaie.Length > 0 ? monnaie : "EUR")}" : "";
}

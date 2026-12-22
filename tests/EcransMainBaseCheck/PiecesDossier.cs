using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop.Pont;

/// <summary>
/// Le banc des PIÈCES D'UN DOSSIER RCS (Serveur/Socle/EcransMain/LecturePiecesDossier.cs, plan-000b8029, lot 5, 17/12/2026).
///
/// <see cref="JouerAsync"/> : une base à lui, chaque règle de rangement avec sa ligne retenue et sa jumelle écartée ; puis la route et le pont.
///
/// <see cref="ComparerCopieAsync"/> : « EcransMainBaseCheck.exe pieces-copie [numéro...] », sur les données de développement de ce poste. En face
/// de l'arbre de la page, des SELECT écrits à part sur la copie de RIG_DEV, aux tables de RIG v2 : mêmes dépôts, actes, formalités, inscriptions,
/// pièces jointes et éditions, aux mêmes numéros, dates, nombres de pages et libellés, dans le même ordre. Les dossiers témoins du plan sont
/// montrés, puis ceux de la copie qui ont le plus de pièces, sans être montrés. Sort 1 s'il y a un écart.
/// </summary>
internal static class BancPieces
{
    // ================= Les règles, sur une base à elles =================

    private const string Greffe = "9215", GreffeAbsent = "9299";

    // Les tables de RIG v2 que la lecture touche, aux types de RIG_DEV, réduites à ses colonnes.
    private const string Tables = """
        CREATE TABLE v2.EXERCICE (EXRCC_ID_EXRCC int NOT NULL PRIMARY KEY, EXRCC_DATE_CLOTURE datetime NOT NULL, EXRCC_DUREE_EXERCICE varchar(2) NULL, EXRCC_DATE_LIMITE_AGO datetime NULL);
        CREATE TABLE v2.DEPOT_RCS (DPTRC_ID_DPTRC int NOT NULL PRIMARY KEY, DPTRC_NUM_DEPOT varchar(12) NOT NULL, DPTRC_DATE datetime NOT NULL, DPTRC_CATEGORIE_DEPOT varchar(1) NOT NULL,
            DPTRC_ID_EXRCC int NULL, DPTRC_GUID_VIDIGED_BordereauMandataire uniqueidentifier NULL, DPTRC_VIDI_NB_PAGE int NULL, DPTRC_DIFFUSABILITE_CONFIDENTIELLE bit NOT NULL DEFAULT (0),
            DPTRC_RESULTAT_CONFIDENTIEL bit NOT NULL DEFAULT (0), DPTRC_PRESENTATION_SIMPLIFIEE bit NULL, DPTRC_NUM_DEPOT_ANNULE varchar(12) NULL, DPTRC_NUM_DEPOT_REMPLACE varchar(12) NULL);
        CREATE TABLE v2.ABREGE_PIECE (R_ABREGEPIEC_VALEUR varchar(16) NOT NULL PRIMARY KEY, R_ABREGEPIEC_LIBELLE_ECRAN varchar(35) NOT NULL, R_ABREGEPIEC_DEVELOPPE_EDIT varchar(256) NULL);
        CREATE TABLE v2.ACTE_DEPOSE (ACTDP_ID_ACDPS int NOT NULL PRIMARY KEY, ACTDP_ID_DPTRC int NULL, ACTDP_NUM_ORDRE int NOT NULL, ACTDP_ABREGE_PIECE varchar(16) NOT NULL, ACTDP_DATE datetime NULL,
            ACTDP_DESCRIPTION varchar(256) NULL, ACTDP_NBR_PAGES smallint NULL, ACTDP_COMMANDABLE bit NULL, ACTDP_GUID_VIDIGED uniqueidentifier NULL,
            ACTDP_GUID_VIDIGED_BordereauMandataire uniqueidentifier NULL, ACTDP_SANS_DOCUMENT bit NOT NULL);
        CREATE TABLE v2.ACTION_RCS_GED_ANNEXES (ACRGA_ID_ACRGA int NOT NULL PRIMARY KEY, ACRGA_ID_ACTRC int NOT NULL, ACRGA_DATE_CREATION datetime NOT NULL, ACRGA_LIBELLE_PIECE varchar(256) NOT NULL,
            ACRGA_DATE_PIECE datetime NULL, ACRGA_VIDI_GUID uniqueidentifier NULL, ACRGA_VIDI_NB_PAGE int NULL, ACRGA_TYPE_PIECE nvarchar(100) NULL);
        CREATE TABLE v2.INSCRIPTION_RCS (INSRC_ID_INSRC int NOT NULL PRIMARY KEY, INSRC_NUM_CHRONO varchar(10) NOT NULL, INSRC_DATE_FORMALITE datetime NOT NULL);
        CREATE TABLE v2.TYPE_LIASSE_CFE (R_TYPELIASSE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPELIASSE_LIBELLE_ECRAN varchar(35) NOT NULL);
        CREATE TABLE v2.PASSAGE_CFE (PSSGC_ID_PSSCF int NOT NULL PRIMARY KEY, PSSGC_NUM_LIAISON varchar(14) NOT NULL, PSSGC_NUM_LIAISON_OLD varchar(14) NULL, PSSGC_DATE_CFE datetime NULL,
            PSSGC_TYPE_LIASSE_CFE varchar(5) NULL, PSSGC_VIDI_GUID_LIASSE uniqueidentifier NULL, PSSGC_VIDI_NB_PAGE_LIASSE int NULL, PSSGC_VIDI_GUID_LIASSE1 uniqueidentifier NULL,
            PSSGC_VIDI_NB_PAGE_LIASSE1 int NULL, PSSGC_VIDI_GUID_PJ uniqueidentifier NULL, PSSGC_VIDI_NB_PAGE_PJ int NULL);
        CREATE TABLE v2.PASSAGE_CFE_GED_ANNEXES (PSSDT_ID_PSSDT int NOT NULL PRIMARY KEY, PSSDT_ID_PSSCF int NOT NULL, PSSDT_LIBELLE_PIECE varchar(256) NOT NULL, PSSDT_DATE_PIECE datetime NULL,
            PSSDT_VIDI_GUID uniqueidentifier NULL, PSSDT_VIDI_NB_PAGE int NULL);
        CREATE TABLE v2.BODACC (BDCCR_ID_BDCRC int NOT NULL PRIMARY KEY, BDCCR_DATE_PUBLICITE datetime NULL, BDCCR_URL_ANNONCE varchar(max) NULL);
        CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_ID_DSRCS int NULL, DMND_ID_ACTRC int NULL,
            DMND_ID_INSCR int NULL, DMND_NOM varchar(255) NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL DEFAULT ('T'), DMND_NUM_LIAISON varchar(14) NULL,
            DMND_DATE_CREATION datetime NULL DEFAULT ('20260601'), DMND_ID_DMND_MERE int NULL);
        CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_NUM_DOCUMENT_EDITION varchar(40) NULL, DMNED_DATE_PRE_GENERATION datetime NULL,
            DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_LIBELLE_SOURCE varchar(max) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NOT NULL);
        CREATE TABLE v2.GED_RIG (GDRG_NUM_DOCUMENT varchar(40) NOT NULL PRIMARY KEY, GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_FICHIER_PDF varbinary(max) NULL,
            GDRG_NOM_FICHIER varchar(160) NULL, GDRG_NB_PAGE int NULL, GDRG_GUID_VIDIGED uniqueidentifier NULL);
        CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int NOT NULL PRIMARY KEY, LGEDT_ID_DMND int NULL, LGEDT_ID_INFDS int NULL, LGEDT_CODE_MODELE_DOC varchar(50) NOT NULL, LGEDT_DATE_EDT datetime NULL,
            LGEDT_VIDIGED_DOCUMENT_GUID uniqueidentifier NULL);
        CREATE TABLE v2.CODE_MODELE_DOC (R_CODEMODELE_VALEUR varchar(50) NOT NULL PRIMARY KEY, R_CODEMODELE_LIBELLE_ECRAN varchar(35) NOT NULL, R_CODEMODELE_VDAS bit NOT NULL);
        CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int NOT NULL PRIMARY KEY, INFDS_NOM_DESTINATAIRE varchar(255) NULL);
        CREATE TABLE v2.CATEGORIE_VGED (CTGVG_NOM_CAT_VGED varchar(100) NOT NULL PRIMARY KEY, CTGVG_NOM_DOSSIER varchar(100) NULL, CTGVG_GROUPE varchar(100) NULL);
        CREATE TABLE v2.DEBITEUR_END (DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL);
        CREATE TABLE v2.MENTION_MARGINALE (MNMRG_ID_MNMRG int NOT NULL PRIMARY KEY, MNMRG_ID_INSCR int NOT NULL, MNMRG_DATE datetime NULL);
        CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_RDTTL int NOT NULL PRIMARY KEY, RDTTL_ID_INSCR int NOT NULL, RDTTL_DATE_RADIATION datetime NOT NULL);
        CREATE TABLE v2.FORMALITE_ENDETTEMENT (FMEDT_ID_FMEDT int NOT NULL PRIMARY KEY, FMEDT_ID_INSCR int NULL, FMEDT_ID_MNMRG int NULL, FMEDT_ID_RDTTL int NULL, FMEDT_VIDI_GUID uniqueidentifier NULL,
            FMEDT_VIDI_NB_PAGE int NULL, FMEDT_VIDI_GUID_PJ uniqueidentifier NULL, FMEDT_VIDI_NB_PAGE_PJ int NULL);
        CREATE TABLE v2.INSCRIPTION_GED_ANNEXES (INSGA_ID_INSGA int NOT NULL PRIMARY KEY, INSGA_ID_INSCR int NOT NULL, INSGA_DATE_PIECE datetime NULL, INSGA_VIDI_GUID uniqueidentifier NULL, INSGA_VIDI_NB_PAGE int NULL);
        CREATE TABLE v2.FORMALITE_ENDETTEMENT_GED_ANNEXES (FMEGA_ID_FMEGA int NOT NULL PRIMARY KEY, FMEGA_ID_FMEDT int NOT NULL, FMEGA_DATE_PIECE datetime NULL, FMEGA_VIDI_GUID uniqueidentifier NULL, FMEGA_VIDI_NB_PAGE int NULL);
        """;

    // Le dossier 1 est lu ; le 2, d'une autre entreprise, porte les jumelles écartées (leurs libellés commencent par « AUTRE ») ; le 3 n'a rien, pas même
    // une entreprise. @p est un PDF, @g un document de VidiGED.
    private const string Lignes = """
        DECLARE @g uniqueidentifier = NEWID();
        INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
        SET IDENTITY_INSERT rcs.Personne ON;
        INSERT INTO rcs.Personne (Id, Nature) VALUES (1, 'Morale'), (2, 'Morale');
        SET IDENTITY_INSERT rcs.Personne OFF;
        SET IDENTITY_INSERT rcs.Identite ON;
        INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1, 1, '908738420', 'PM', 'ZEIT'), (2, 2, '392000111', 'PM', 'AUTRE');
        SET IDENTITY_INSERT rcs.Identite OFF;
        SET IDENTITY_INSERT rec.DossierRcs ON;
        INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo,
            InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
            SELECT n, e, 'B1', CONCAT('2022B0000', n), '', '20220103', 'C', 0, 0, '20260507', '1', 'C', 0, 0, 0, 0, 0, 0, 0 FROM (VALUES (1, 1), (2, 2), (3, NULL)) AS x (n, e);
        SET IDENTITY_INSERT rec.DossierRcs OFF;

        INSERT INTO v2.EXERCICE VALUES (100, '20251231', '12', NULL), (101, '20241231', '12', '20250630');
        INSERT INTO v2.DEPOT_RCS (DPTRC_ID_DPTRC, DPTRC_NUM_DEPOT, DPTRC_DATE, DPTRC_CATEGORIE_DEPOT, DPTRC_ID_EXRCC, DPTRC_GUID_VIDIGED_BordereauMandataire, DPTRC_VIDI_NB_PAGE,
            DPTRC_RESULTAT_CONFIDENTIEL, DPTRC_NUM_DEPOT_REMPLACE) VALUES
            (10, 'A2026/000001', '20260301', 'A', NULL, @g, 2, 0, NULL), (11, 'A2026/000002', '20260501', 'a', NULL, NULL, NULL, 0, 'A2026/000001'),
            (12, 'B2026/000003', '20260601', 'B', 100, NULL, NULL, 1, NULL), (13, 'O2025/000004', '20250201', 'P', 101, NULL, NULL, 0, NULL),
            (14, 'A2025/000005', '20250301', 'A', 101, NULL, NULL, 0, NULL),   -- rattaché à un exercice : il va aux comptes
            (15, 'A2026/000009', '20260901', 'A', NULL, @g, 1, 0, NULL);
        INSERT INTO v2.ABREGE_PIECE VALUES ('STA', 'Statuts', 'Statuts mis à jour'), ('CPT', 'Comptes annuels', NULL);
        INSERT INTO v2.ACTE_DEPOSE VALUES (20, 10, 2, 'PV', '20260215', 'Procès-verbal d''assemblée', 10, 1, @g, @g, 0), (21, 10, 1, 'STA', NULL, ' ', NULL, 1, NULL, NULL, 0),
            (22, 10, 3, 'CPT', NULL, NULL, NULL, 0, NULL, NULL, 0), (23, 10, 4, 'XXX', NULL, NULL, NULL, 1, NULL, NULL, 1), (24, 15, 1, 'PV', NULL, 'AUTRE acte', 1, 1, @g, NULL, 0);

        INSERT INTO v2.INSCRIPTION_RCS VALUES (30, 'F26/000001', '20260110'), (31, 'F26/000002', '20260210'), (32, 'F26/000003', '20260310'), (33, 'F26/000004', '20260310'), (34, 'F26/000009', '20260910');
        INSERT INTO v2.TYPE_LIASSE_CFE VALUES ('M2', 'M2 - Modification');
        INSERT INTO v2.PASSAGE_CFE VALUES (40, 'G380001', 'OLD0001', '20260109', 'M2', @g, 6, @g, 1, @g, 3), (41, 'G380002', NULL, NULL, 'M2', @g, 6, NULL, NULL, NULL, NULL),
            (42, 'G380003', NULL, NULL, 'ZZ', NULL, NULL, NULL, NULL, NULL, NULL), (43, 'G380009', NULL, NULL, 'M2', @g, 1, NULL, NULL, NULL, NULL), (44, 'G380004', NULL, NULL, 'ZZ', NULL, NULL, NULL, NULL, NULL, NULL);
        INSERT INTO v2.PASSAGE_CFE_GED_ANNEXES VALUES (70, 40, 'Pouvoir', NULL, @g, 1), (71, 43, 'AUTRE annexe', NULL, @g, 1);
        INSERT INTO v2.BODACC VALUES (50, '20260118', 'https://www.bodacc.fr/annonce/1'), (51, '20260218', NULL);
        SET IDENTITY_INSERT rec.ActionRegistre ON;
        INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, IdInscriptionRegistre, IdPassageCfe, IdAnnonceBodacc, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
            (1, 1, 10, NULL, NULL, NULL, 'DEPOT', 'C', 'T', 0), (2, 1, 11, NULL, NULL, NULL, 'DEPOT', 'C', 'T', 0), (3, 1, 12, NULL, NULL, NULL, 'COMPTES', 'C', 'T', 0), (4, 1, 13, NULL, NULL, NULL, 'COMPTES', 'C', 'T', 0),
            (5, 1, 14, NULL, NULL, NULL, 'DEPOT', 'C', 'T', 0), (6, 2, 15, NULL, NULL, NULL, 'DEPOT', 'C', 'T', 0), (7, 1, NULL, 30, 40, 50, 'FORM', 'C', 'T', 0), (8, 1, NULL, 31, 41, 51, 'EDI_MOF', 'C', 'T', 0),
            (9, 1, NULL, 32, 42, NULL, 'FORM', 'C', 'T', 0), (10, 1, NULL, 33, 44, NULL, 'FORM', 'C', 'T', 0), (11, 2, NULL, 34, 43, NULL, 'FORM', 'C', 'T', 0);
        SET IDENTITY_INSERT rec.ActionRegistre OFF;
        INSERT INTO v2.ACTION_RCS_GED_ANNEXES VALUES (60, 1, '20260302', 'Courrier du mandataire', '20260228', @g, 1, NULL), (61, 1, '20260302', 'Acte joint', NULL, @g, 4, 'acte'),
            (62, 3, '20260602', 'Bilan joint', NULL, @g, 5, 'BILAN'), (63, 7, '20260111', 'Acte sans dépôt', NULL, @g, 1, 'ACTE'), (64, 6, '20260902', 'AUTRE jointe', NULL, @g, 1, NULL),
            (65, 2, '20260502', 'Note pas numérisée', NULL, NULL, NULL, '');

        INSERT INTO soc.Fonction (Code, Libelle, TypeV2, CategorieGed) VALUES ('DEPOT', 'Dépôt d''actes', 'PROC', 'DEPOT_ACTES'), ('COMPTES', 'Dépôt des comptes', 'PROC', 'DEPOT_COMPTES_ANNUELS'),
            ('FORM', 'Formalité', 'PROC', 'FORMALITE'), ('CORR', 'Correction', 'PROC', 'CORRECTIONS'), ('CACHE', 'Interne', 'PROC', 'IGNORE'), ('LETTRE', 'Courrier libre', 'PROC', 'COURRIER'),
            ('SURV', 'Surveillance du capital', 'PROC', 'SURVEILLANCE'), ('INSC', 'Inscription', 'PROC', 'INSCRIPTION');
        INSERT INTO v2.CATEGORIE_VGED VALUES ('CORRECTIONS', 'Corrections', 'FORMALITE'), ('COURRIER', 'Courrier', 'DIVERS'), ('DEPOT_ACTES', NULL, NULL), ('IGNORE', NULL, NULL), ('SURVEILLANCE', 'Surveillance', NULL);
        INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_CODE_PROSS, DMND_ID_DSRCS, DMND_ID_ACTRC, DMND_ID_INSCR, DMND_NOM, DMND_ETAT_DEMANDE, DMND_NUM_LIAISON) VALUES
            (100, 'D26000100', 'DEPOT', 1, 1, NULL, NULL, 'T', NULL), (101, 'D26000101', 'DEPOT', 1, NULL, NULL, NULL, 'N', NULL), (102, 'D26000102', 'COMPTES', 1, 3, NULL, NULL, 'T', NULL),
            (103, 'D26000103', 'FORM', 1, 7, NULL, NULL, 'T', NULL), (104, 'D26000104', 'FORM', 1, NULL, NULL, NULL, 'T', 'OLD0001'), (105, 'D26000105', 'CORR', 1, NULL, NULL, NULL, 'T', NULL),
            (106, 'D26000106', 'CACHE', 1, 1, NULL, NULL, 'T', NULL), (107, 'D26000107', 'LETTRE', 1, NULL, NULL, NULL, 'T', NULL), (108, 'D26000108', 'INCONNU', 1, NULL, NULL, NULL, 'T', NULL),
            (109, 'D26000109', 'SURV', 1, NULL, NULL, NULL, 'T', NULL), (110, 'D26000110', 'INSC', 1, NULL, 80, NULL, 'T', NULL), (111, 'D26000111', 'INSC', 1, NULL, 82, NULL, 'T', NULL),
            (112, 'D26000112', 'DEPOT', 2, 6, NULL, NULL, 'T', NULL), (113, 'D26000113', 'FORM', 1, 9, NULL, 'MOFSURV capital', 'T', NULL), (115, 'D26000115', 'COMPTES', 1, NULL, NULL, NULL, 'O', NULL);
        INSERT INTO v2.GED_RIG VALUES ('DOC200', 'PDF', @p, NULL, 'facture.pdf', 1, NULL), ('DOC201', 'DOC', NULL, NULL, NULL, 2, @g), ('DOC203', 'doc', NULL, @p, NULL, 1, NULL), ('DOC204', 'DOC', NULL, NULL, NULL, 1, NULL);
        INSERT INTO v2.DEMANDE_EDITION VALUES (200, 100, 'DOC200', '20260303', 'ZEIT', NULL, 'Facture du dépôt'), (201, 101, 'DOC201', '20260304', NULL, 'Lettre', 'de réclamation'), (202, 102, 'DOC999', '20260603', NULL, NULL, 'Certificat de dépôt'),
            (203, 103, 'DOC203', '20260112', NULL, NULL, 'Extrait après formalité'), (204, 104, 'DOC204', '20260113', NULL, NULL, 'Courrier par liaison'), (205, 105, NULL, NULL, NULL, NULL, 'Extrait corrigé'),
            (206, 106, 'DOC200', '20260303', NULL, NULL, 'AUTRE interne'), (207, 107, 'DOC200', '20260404', NULL, NULL, 'Lettre libre'), (208, 108, 'DOC200', '20260405', NULL, NULL, 'Sans catégorie'),
            (209, 109, 'DOC200', '20260406', NULL, NULL, 'Relance du capital'), (210, 110, 'DOC200', '20240502', NULL, NULL, 'Bordereau d''inscription'), (211, 111, 'DOC200', '20240502', NULL, NULL, 'AUTRE débiteur'),
            (212, 112, 'DOC200', '20260902', NULL, NULL, 'AUTRE dossier'), (213, 115, 'DOC200', '20260604', NULL, NULL, 'Lettre de refus');
        INSERT INTO v2.CODE_MODELE_DOC VALUES ('VDAS1', 'Déclaration au VDAS', 1), ('ORD', 'Modèle ordinaire', 0);
        INSERT INTO v2.INFO_DESTINATAIRE VALUES (1, 'INSEE');
        INSERT INTO v2.LIGNE_EDITION VALUES (300, 103, 1, 'VDAS1', '20260111', @g), (301, 103, NULL, 'MOF_PC', '20260110', NULL);

        SET IDENTITY_INSERT rec.Inscription ON;
        INSERT INTO rec.Inscription (Id, NumeroInscription, TypeInscription, ParTransfert, DateInscription, Renouvelable, EtatInfo, DateDiffusion) VALUES
            (80, '24/00080', 'PRS', 0, '20240501', 0, 'C', '20240501'), (81, '25/00081', 'PRS', 0, '20250101', 0, 'C', '20250101'), (82, '26/00082', 'PRS', 0, '20260101', 0, 'C', '20260101');
        SET IDENTITY_INSERT rec.Inscription OFF;
        INSERT INTO v2.DEBITEUR_END VALUES (1, 80), (1, 80), (1, 81), (1, NULL), (2, 82);   -- débitrice deux fois : montrée une
        INSERT INTO v2.MENTION_MARGINALE VALUES (95, 80, '20240601'), (99, 82, '20260201');
        INSERT INTO v2.RADIATION_TOTALE VALUES (96, 81, '20250901');
        INSERT INTO v2.FORMALITE_ENDETTEMENT VALUES (90, 80, NULL, NULL, @g, 2, @g, 1), (91, 80, 95, NULL, @g, 3, NULL, NULL), (92, NULL, NULL, 96, NULL, NULL, NULL, NULL), (93, 82, NULL, NULL, @g, 1, NULL, NULL);
        INSERT INTO v2.INSCRIPTION_GED_ANNEXES VALUES (97, 80, NULL, @g, 1), (197, 82, NULL, @g, 1);
        INSERT INTO v2.FORMALITE_ENDETTEMENT_GED_ANNEXES VALUES (98, 91, '20240602', @g, 1), (198, 93, NULL, @g, 1);
        """;

    // L'arbre du dossier 1, ligne à ligne : clé, libellé, date, où est le document, ses pages.
    private static readonly (string Rubrique, string Regle, string Attendu)[] Arbre =
    [
        ("jointes", "sans type, ou d'une action sans dépôt ; la dernière ajoutée d'abord ; une édition diverse sous le nom de sa catégorie, une sans catégorie sous « Éditions »", """
            jointes | Pièces jointes
              jointe-65 | Note pas numérisée | 02/05/2026 | NonNumerise
              jointe-60 | Courrier du mandataire | 28/02/2026 | VidiGed | 1 p.
              jointe-63 | Acte sans dépôt | 11/01/2026 | VidiGed | 1 p.
              jointes-editions | Éditions
                edition-208 | Sans catégorie | 05/04/2026 | Base | 1 p.
              jointes-COURRIER | Courrier
                edition-207 | Lettre libre | 04/04/2026 | Base | 1 p.
            """),
        ("actes", "le dépôt le plus récent d'abord, ses actes par numéro d'ordre, au libellé saisi ou à celui de l'abrégé ; un acte sans document le dit ; l'édition d'une demande sans action, à l'état N, en réclamation", """
            actes | Dépôts d'actes
              depot-11 | Actes du dépôt n°A2026/000002 | 01/05/2026
              depot-10 | Actes du dépôt n°A2026/000001 | 01/03/2026
                acte-21 | Statuts mis à jour | 01/03/2026 | NonNumerise
                acte-20 | Procès-verbal d'assemblée | 15/02/2026 | VidiGed | 10 p.
                acte-20-bordereau | Pièce non diffusable | 15/02/2026 | VidiGed
                acte-22 | Comptes annuels | 01/03/2026 | NonNumerisable
                acte-23 | XXX | 01/03/2026 | NonNumerisable
                depot-10-bordereau | Pièce non diffusable | 01/03/2026 | VidiGed | 2 p.
                jointe-61 | Acte joint | 02/03/2026 | VidiGed | 4 p.
                depot-10-editions | Éditions
                  edition-200 | Facture du dépôt | 03/03/2026 | Base | 1 p.
              actes-reclamations | Réclamations
                edition-201 | Lettre de réclamation | 04/03/2026 | VidiGed | 2 p.
            """),
        ("comptes", "catégories B et P, et un dépôt d'actes rattaché à un exercice ; une édition dont la GED n'a rien est absente ; l'état O, en refus", """
            comptes | Dépôts des comptes annuels
              depot-12 | Bilans du dépôt n°B2026/000003 (date clôture : 31/12/2025 sur 12 mois) | 01/06/2026
                jointe-62 | Bilan joint | 02/06/2026 | VidiGed | 5 p.
                depot-12-editions | Éditions
                  edition-202 | Certificat de dépôt | 03/06/2026 | Absent
              depot-14 | Bilans du dépôt n°A2025/000005 (date clôture : 31/12/2024 sur 12 mois) | 01/03/2025
              depot-13 | Ordonnance n°O2025/000004 (date limite AGO : 30/06/2025) | 01/02/2025
              comptes-refus | Refus
                edition-213 | Lettre de refus | 04/06/2026 | Base | 1 p.
            """),
        ("formalites", "la liasse, sauf modification d'office ; l'annonce qui a une adresse ; les éditions de l'action ou du numéro de liaison, celles du VDAS avant les autres ; une correction sans formalité à part", """
            formalites | Formalités
              formalite-32 | Formalité n°F26/000003 (n° liaison : G380003) | 10/03/2026
              formalite-33 | Formalité n°F26/000004 (n° liaison : G380004) | 10/03/2026
                liasse-44 | Type de liasse inconnu | 10/03/2026 | NonNumerise
              formalite-31 | Formalité n°F26/000002 (n° liaison : G380002) | 10/02/2026
              formalite-30 | Formalité n°F26/000001 (n° liaison : G380001) | 10/01/2026
                liasse-40 | M2 - Modification | 09/01/2026 | VidiGed | 6 p.
                liasse-40-feuillet1 | Feuillet n°1 de la liasse | 09/01/2026 | VidiGed | 1 p.
                liasse-40-justificatif | Pièce justificative non diffusable | 09/01/2026 | VidiGed | 3 p.
                annexe-70 | Pouvoir (GED ANNEXE) | 10/01/2026 | VidiGed | 1 p.
                bodacc-50 | Visualiser le bodacc | 18/01/2026 | Web
                formalite-30-editions | Éditions
                  edition-204 | Courrier par liaison | 13/01/2026 | Absent | 1 p.
                  edition-203 | Extrait après formalité | 12/01/2026 | Base | 1 p.
                  ligne-301 | Modification d'office PC | 10/01/2026 | Absent
                ligne-300 | Déclaration au VDAS | 11/01/2026 | VidiGed
              formalites-corrections-105 | Corrections du 01/06/2026 | 01/06/2026
                edition-205 | Extrait corrigé | 01/06/2026 | Base
            """),
        ("inscriptions", "celles dont l'entreprise est débitrice, une fois chacune ; la mention et la radiation, chacune avec ses documents", """
            inscriptions | Inscriptions privilèges
              inscription-81 | Inscription n°25/00081 | 01/01/2025
                radiation-96 | Radiation du 01/09/2025 | 01/09/2025
                  endettement-92 | Formalité endettement | 01/09/2025 | NonNumerise
              inscription-80 | Inscription n°24/00080 | 01/05/2024
                endettement-90 | Formalité endettement | 01/05/2024 | VidiGed | 2 p.
                endettement-90-justificatif | Pièce justificative non diffusable | 01/05/2024 | VidiGed | 1 p.
                annexe-inscription-97 | Annexe inscription | 01/05/2024 | VidiGed | 1 p.
                mention-95 | Mention en marge du 01/06/2024 | 01/06/2024
                  endettement-91 | Formalité endettement | 01/06/2024 | VidiGed | 3 p.
                  annexe-endettement-98 | Annexe formalité endettement | 02/06/2024 | VidiGed | 1 p.
                inscription-80-editions | Éditions
                  edition-210 | Bordereau d'inscription | 02/05/2024 | Base | 1 p.
            """),
        ("surveillances", "une rubrique de plus, montrée parce qu'une édition s'y range, au nom de son traitement", """
            surveillances | Surveillances
              surveillances-Surveillance du capital | Surveillance du capital
                edition-209 | Relance du capital | 06/04/2026 | Base | 1 p.
            """),
    ];

    private static IEnumerable<string> Ecrire(ElementLu e, int marge = 0)
        => e.Elements.SelectMany(x => Ecrire(x, marge + 2)).Prepend(new string(' ', marge) + string.Join(" | ",
            new[] { e.Cle, e.Libelle, Jour(e.Date), e.Document?.Etat.ToString() ?? "", e.Document?.Pages is { } p ? $"{p} p." : "" }.Where(t => t.Length > 0)));

    /// <summary>Chaque règle avec sa ligne retenue et sa jumelle écartée, puis la route, le pont et un vrai document ouvert depuis la page.</summary>
    public static async Task JouerAsync(Action<bool, string> exiger, string racine, string connexionCommune, ClientServeur client, HttpClient http, JsonSerializerOptions json, string agent)
    {
        byte[] pdf = [.. "%PDF-1.4\nune facture du banc\n%%EOF"u8];
        static async Task Executer(string connexion, string sql, params (string Nom, object Valeur)[] p)
        {
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
            await cmd.ExecuteNonQueryAsync();
        }
        await using var b = await BaseJetable.CreerAsync("EcrMainPieces");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(b.Connexion, Tables);
        await Executer(b.Connexion, Lignes, ("@p", pdf));
        await using var cn = new SqlConnection(b.Connexion);
        await cn.OpenAsync();

        var lu = (await LecturePiecesDossier.LireAsync(cn, "2022 b 00001", CancellationToken.None))!;
        exiger(lu.Select(r => r.Cle).SequenceEqual(Arbre.Select(a => a.Rubrique)), $"pièces : les rubriques, dans leur ordre ({string.Join(", ", lu.Select(r => r.Libelle))})");
        foreach (var (rubrique, regle, attendu) in Arbre)
        {
            var (ecrit, voulu) = (Ecrire(lu.Single(r => r.Cle == rubrique)).ToList(), attendu.ReplaceLineEndings("\n").Split('\n'));
            var premier = Enumerable.Range(0, Math.Max(ecrit.Count, voulu.Length)).FirstOrDefault(i => ecrit.ElementAtOrDefault(i) != voulu.ElementAtOrDefault(i), -1);
            exiger(premier < 0, $"pièces, {rubrique} : {regle}{(premier < 0 ? $" ({ecrit.Count} lignes)" : $" ; ligne {premier + 1} : lu « {ecrit.ElementAtOrDefault(premier)} », attendu « {voulu.ElementAtOrDefault(premier)} »")}");
        }
        static IEnumerable<ElementLu> Tous(ElementLu e) => e.Elements.SelectMany(Tous).Prepend(e);
        var tous = lu.SelectMany(Tous).ToList();
        exiger(tous.TrueForAll(e => !e.Libelle.StartsWith("AUTRE", StringComparison.Ordinal)), "pièces : rien d'un autre dossier, ni d'un traitement que la visionneuse de RIG v2 cache");
        exiger(tous.Select(e => e.Cle).Distinct().Count() == tous.Count, $"pièces : {tous.Count} éléments, chacun une fois et à son identité");
        ElementLu Un(string cle) => tous.Single(e => e.Cle == cle);
        exiger((Un("acte-20").Origine, Un("jointe-62").Origine, Un("edition-200").Origine, Un("edition-201").Origine, Un("ligne-300").Origine) == ("Dépôt n°A2026/000001 du 01/03/2026",
                "Dépôt n°B2026/000003 du 01/06/2026 · compte de résultat confidentiel", "Édition pour ZEIT, demande D26000100", "Édition, demande D26000101", "Édition pour INSEE, demande D26000103"),
            $"pièces : chacune dit son dépôt, sa formalité ou sa demande ({Un("jointe-62").Origine} ; {Un("edition-200").Origine})");
        exiger(Un("edition-200").Document is { Edition: 200, Extension: "pdf" } && Un("edition-201").Document is { Edition: null } && Un("bodacc-50").Document!.Adresse == "https://www.bodacc.fr/annonce/1",
            "pièces : seul un document dont le fichier est dans la base s'ouvre par son identifiant");
        // Son jumeau : la pièce de l'édition 201, reprise dans la GED de la base V3 (une ligne qui porte son fichier sous le même GUID,
        // PiecesNumerisees.ResoudreAsync), est en base et s'ouvre par son édition. La ligne est retirée aussitôt : la route et le pont
        // ci-dessous relisent l'arbre d'avant.
        await Executer(b.Connexion, """
            INSERT INTO v2.GED_RIG SELECT 'DOC201R', 'PDF', NULL, @p, 'reprise.pdf', 2, GDRG_GUID_VIDIGED FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = 'DOC201';
            """, ("@p", pdf));
        var repris = (await LecturePiecesDossier.LireAsync(cn, "2022B00001", CancellationToken.None))!.SelectMany(Tous).Single(e => e.Cle == "edition-201").Document;
        await Executer(b.Connexion, "DELETE FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = 'DOC201R';");
        exiger(repris is { Etat: EtatDocument.Base, Edition: 201 }, $"pièces : une pièce numérisée reprise dans la GED de RIG V3 s'ouvre par son édition (vu : {repris?.Etat} / {repris?.Edition})");
        exiger(await LecturePiecesDossier.LireAsync(cn, "2022B00003", CancellationToken.None) is { Length: 5 } vide && vide.All(r => r.Elements.Length == 0), "un dossier sans pièce : ses cinq rubriques, vides");
        exiger(await LecturePiecesDossier.LireAsync(cn, "2026B09999", CancellationToken.None) is null, "un numéro que la base n'a pas : aucune pièce");

        // ---- La route et le pont, au nom d'un agent admis.
        var serveur = new SqlConnectionStringBuilder(b.Connexion);
        await Executer(connexionCommune, """
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@g, 'PIECES', @s, 'AUCUNE_PIECES', @b, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@g", Greffe), ("@s", serveur.DataSource), ("@b", serveur.InitialCatalog));
        await Executer(b.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'PIECES', N'Pièces');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc des pièces');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 1, @a, 'BANC', 'Pièces', 'BANCPIEC', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            """, ("@g", Greffe), ("@a", agent));
        var parRoute = (await http.GetFromJsonAsync<PiecesDemandees>(RoutesPiecesDossier.Pour(Greffe, "2022 B 00001"), json))!.Rubriques!;
        exiger(parRoute.SelectMany(r => Ecrire(r)).SequenceEqual(lu.SelectMany(r => Ecrire(r))), "route des pièces : ce que lit la lecture");
        exiger((await http.GetFromJsonAsync<PiecesDemandees>(RoutesPiecesDossier.Pour(Greffe, "2026B09999"), json))!.Rubriques is null, "route : un numéro inconnu n'est pas une panne, la réponse le dit");
        exiger((await http.GetAsync(RoutesPiecesDossier.Pour(GreffeAbsent, "2022B00001"))).StatusCode == HttpStatusCode.NotFound, "route : greffe absent -> 404, sans repli");
        var parPont = await LectureEcransMain.LireAsync(client, Greffe, "les pièces de ce dossier", (s, g) => s.LireAsync<PiecesDemandees>(RoutesPiecesDossier.Pour(g, "2022B00001")));
        exiger(parPont is { DuServeur: true, Valeur.Rubriques.Length: 6 } && parPont.Valeur.Rubriques.SelectMany(r => Ecrire(r)).SequenceEqual(lu.SelectMany(r => Ecrire(r))), "pont : la même lecture par le client de l'application");
        // Le fichier d'une édition, par la route que la page emploie au clic (RoutesEcransGeneres.DocumentEdition).
        var document = await http.GetFromJsonAsync<DocumentEdition>(RoutesEcransGeneres.DocumentEdition.Replace("{greffe}", Greffe).Replace("{id}", "200"), json);
        exiger(document is { Type: "application/pdf", Contenu: { } contenu } && contenu.SequenceEqual(pdf), $"le document de l'édition 200 : son fichier, tel qu'il est dans la base ({document?.Motif ?? document?.Nom})");
    }

    // ================= Face à la copie de RIG_DEV =================

    private sealed record DonneesDev(string Serveur, string Copie, string BaseV3, string Commune, string Greffe);

    private static readonly string[] Temoins = ["2022B00004", "2014B01417", "2022B00003", "2026A00932", "1990B00687"];

    /// <summary>Une ligne de l'arbre, des deux côtés : sa famille, son identifiant RIG v2, et ce que l'agent en lit.</summary>
    private sealed record Ligne(string Famille, string Cle, string Lu);

    // Une famille par SELECT : la clé de la ligne, ce que l'arbre en montre et, pour une pièce de formalité, la clé de sa formalité ; dans l'ordre
    // de RIG v2.
    private static readonly (string Famille, string Sql)[] RequetesV2 =
    [
        ("Dépôts d'actes", """
            SELECT CONCAT('depot-', p.DPTRC_ID_DPTRC), CONCAT('Actes du dépôt n°', p.DPTRC_NUM_DEPOT, ' | ', CONVERT(varchar(10), p.DPTRC_DATE, 103))
            FROM DEPOT_RCS AS p JOIN ACTION_RCS AS a ON a.ACTRC_ID_DPTRC = p.DPTRC_ID_DPTRC JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS
            JOIN CATEGORIE_DEPOT AS c ON c.R_CATEGORIED_VALEUR = p.DPTRC_CATEGORIE_DEPOT AND c.R_CATEGORIED_COMPTES_ANNUEL <> 1
            WHERE s.DSSRC_NUM_GESTION = @n AND p.DPTRC_CATEGORIE_DEPOT <> 'P' AND ISNULL(p.DPTRC_ID_EXRCC, 0) <= 0
            ORDER BY p.DPTRC_DATE DESC, p.DPTRC_NUM_DEPOT DESC
            """),
        ("Dépôts des comptes annuels", """
            SELECT CONCAT('depot-', p.DPTRC_ID_DPTRC), CONCAT(CASE WHEN p.DPTRC_CATEGORIE_DEPOT = 'P' THEN 'Ordonnance n°' ELSE 'Bilans du dépôt n°' END, p.DPTRC_NUM_DEPOT, ' | ', CONVERT(varchar(10), p.DPTRC_DATE, 103),
                   ' | ', CONVERT(varchar(10), CASE WHEN p.DPTRC_CATEGORIE_DEPOT = 'P' THEN x.EXRCC_DATE_LIMITE_AGO ELSE x.EXRCC_DATE_CLOTURE END, 103))
            FROM DEPOT_RCS AS p JOIN ACTION_RCS AS a ON a.ACTRC_ID_DPTRC = p.DPTRC_ID_DPTRC JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS
            LEFT JOIN EXERCICE AS x ON x.EXRCC_ID_EXRCC = p.DPTRC_ID_EXRCC
            WHERE s.DSSRC_NUM_GESTION = @n AND (p.DPTRC_CATEGORIE_DEPOT IN ('B', 'K', 'G', 'J', 'P') OR p.DPTRC_ID_EXRCC > 0)
            ORDER BY p.DPTRC_DATE DESC, p.DPTRC_NUM_DEPOT DESC
            """),
        ("Actes déposés", """
            SELECT CONCAT('acte-', x.ACTDP_ID_ACDPS), CONCAT(CASE WHEN ISNULL(x.ACTDP_DESCRIPTION, '') <> '' THEN x.ACTDP_DESCRIPTION ELSE ap.R_ABREGEPIEC_DEVELOPPE_EDIT END, ' | ',
                   CONVERT(varchar(10), ISNULL(x.ACTDP_DATE, p.DPTRC_DATE), 103), ' | ', x.ACTDP_NBR_PAGES, ' p. | ', CASE WHEN x.ACTDP_GUID_VIDIGED IS NULL THEN '' ELSE 'VidiGED' END)
            FROM ACTE_DEPOSE AS x JOIN DEPOT_RCS AS p ON p.DPTRC_ID_DPTRC = x.ACTDP_ID_DPTRC LEFT JOIN ABREGE_PIECE AS ap ON ap.R_ABREGEPIEC_VALEUR = x.ACTDP_ABREGE_PIECE
            WHERE EXISTS (SELECT 1 FROM ACTION_RCS AS a JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS WHERE a.ACTRC_ID_DPTRC = p.DPTRC_ID_DPTRC AND s.DSSRC_NUM_GESTION = @n)
            """),
        ("Formalités", """
            SELECT CONCAT('formalite-', i.INSRC_ID_INSRC), CONCAT('Formalité n°', i.INSRC_NUM_CHRONO, ' | ', CONVERT(varchar(10), i.INSRC_DATE_FORMALITE, 103), ' | ',
                   ISNULL(c.PSSGC_NUM_LIAISON, (SELECT TOP (1) m.DMND_NUM_LIAISON FROM DEMANDE AS m WHERE m.DMND_ID_ACTRC = a.ACTRC_ID_ACTRC AND m.DMND_NUM_LIAISON IS NOT NULL ORDER BY m.DMND_ID_DMND)))
            FROM ACTION_RCS AS a JOIN INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS
            LEFT JOIN PASSAGE_CFE AS c ON c.PSSGC_ID_PSSCF = a.ACTRC_ID_PSSCF
            WHERE s.DSSRC_NUM_GESTION = @n ORDER BY i.INSRC_DATE_FORMALITE DESC, i.INSRC_NUM_CHRONO
            """),
        ("Pièces des formalités", """
            SELECT x.Cle, x.Lu, CONCAT('formalite-', i.INSRC_ID_INSRC) FROM ACTION_RCS AS a JOIN INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS
            LEFT JOIN PASSAGE_CFE AS c ON c.PSSGC_ID_PSSCF = a.ACTRC_ID_PSSCF LEFT JOIN BODACC AS b ON b.BDCCR_ID_BDCRC = a.ACTRC_ID_BDCRC
            CROSS APPLY (SELECT CONCAT('liasse-', c.PSSGC_ID_PSSCF) AS Cle, CONCAT(ISNULL((SELECT t.R_TYPELIASSE_LIBELLE_ECRAN FROM TYPE_LIASSE_CFE AS t WHERE t.R_TYPELIASSE_VALEUR = c.PSSGC_TYPE_LIASSE_CFE), 'Type de liasse inconnu'),
                                ' | ', CONVERT(varchar(10), ISNULL(c.PSSGC_DATE_CFE, i.INSRC_DATE_FORMALITE), 103), ' | ', c.PSSGC_VIDI_NB_PAGE_LIASSE, ' p. | ', CASE WHEN c.PSSGC_VIDI_GUID_LIASSE IS NULL THEN '' ELSE 'VidiGED' END) AS Lu
                         WHERE c.PSSGC_ID_PSSCF IS NOT NULL AND a.ACTRC_CODE_PROSS NOT IN ('EDI_MOF', 'EDI_ROF')
                               AND NOT EXISTS (SELECT 1 FROM DEMANDE AS m LEFT JOIN DEMANDE AS n ON n.DMND_ID_DMND = m.DMND_ID_DMND_MERE WHERE m.DMND_ID_DMND = (SELECT MIN(o.DMND_ID_DMND) FROM DEMANDE AS o WHERE o.DMND_ID_ACTRC = a.ACTRC_ID_ACTRC AND o.DMND_CODE_PROSS = a.ACTRC_CODE_PROSS)
                                               AND (m.DMND_NOM LIKE 'ROFSURV%' OR m.DMND_NOM LIKE 'MOFSURV%' OR n.DMND_CODE_PROSS LIKE 'MOFSURV%'))
                         UNION ALL SELECT CONCAT('liasse-', c.PSSGC_ID_PSSCF, '-feuillet1'), CONCAT('Feuillet n°1 de la liasse | ', CONVERT(varchar(10), ISNULL(c.PSSGC_DATE_CFE, i.INSRC_DATE_FORMALITE), 103), ' | ', c.PSSGC_VIDI_NB_PAGE_LIASSE1, ' p. | VidiGED') WHERE c.PSSGC_VIDI_GUID_LIASSE1 IS NOT NULL
                         UNION ALL SELECT CONCAT('liasse-', c.PSSGC_ID_PSSCF, '-justificatif'), CONCAT('Pièce justificative non diffusable | ', CONVERT(varchar(10), ISNULL(c.PSSGC_DATE_CFE, i.INSRC_DATE_FORMALITE), 103), ' | ', c.PSSGC_VIDI_NB_PAGE_PJ, ' p. | VidiGED') WHERE c.PSSGC_VIDI_GUID_PJ IS NOT NULL
                         UNION ALL SELECT CONCAT('bodacc-', b.BDCCR_ID_BDCRC), CONCAT('Visualiser le bodacc | ', CONVERT(varchar(10), ISNULL(b.BDCCR_DATE_PUBLICITE, i.INSRC_DATE_FORMALITE), 103), ' |  p. | ') WHERE b.BDCCR_URL_ANNONCE IS NOT NULL
                         UNION ALL SELECT CONCAT('annexe-', y.PSSDT_ID_PSSDT), CONCAT(y.PSSDT_LIBELLE_PIECE, ' (GED ANNEXE) | ', CONVERT(varchar(10), ISNULL(y.PSSDT_DATE_PIECE, i.INSRC_DATE_FORMALITE), 103), ' | ', y.PSSDT_VIDI_NB_PAGE, ' p. | ', CASE WHEN y.PSSDT_VIDI_GUID IS NULL THEN '' ELSE 'VidiGED' END)
                                   FROM PASSAGE_CFE_GED_ANNEXES AS y WHERE y.PSSDT_ID_PSSCF = c.PSSGC_ID_PSSCF) AS x
            WHERE s.DSSRC_NUM_GESTION = @n
            """),
        ("Pièces jointes", """
            SELECT CONCAT('jointe-', x.ACRGA_ID_ACRGA), CONCAT(x.ACRGA_LIBELLE_PIECE, ' | ', CONVERT(varchar(10), ISNULL(x.ACRGA_DATE_PIECE, x.ACRGA_DATE_CREATION), 103), ' | ', x.ACRGA_VIDI_NB_PAGE, ' p. | ',
                   CASE WHEN x.ACRGA_VIDI_GUID IS NULL THEN '' ELSE 'VidiGED' END)
            FROM ACTION_RCS_GED_ANNEXES AS x JOIN ACTION_RCS AS a ON a.ACTRC_ID_ACTRC = x.ACRGA_ID_ACTRC JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS WHERE s.DSSRC_NUM_GESTION = @n
            """),
        ("Inscriptions privilèges", """
            SELECT CONCAT('inscription-', i.INEDT_ID_INSCR), CONCAT('Inscription n°', i.INEDT_NUM_INSCRIPTION, ' | ', CONVERT(varchar(10), i.INEDT_DATE_INSCRIPTION, 103))
            FROM INSCRIPTION AS i WHERE i.INEDT_ID_INSCR IN (SELECT b.DBEND_ID_INSCR FROM DEBITEUR_END AS b JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_RPRTR = b.DBEND_ID_RPRTR WHERE s.DSSRC_NUM_GESTION = @n)
            ORDER BY i.INEDT_DATE_INSCRIPTION DESC, i.INEDT_ID_INSCR DESC
            """),
        // Les editions que la visionneuse montre : pas celles d'un traitement a la categorie « IGNORE ».
        ("Éditions", """
            SELECT CONCAT('edition-', e.DMNED_ID_DMNED), CONCAT(LTRIM(RTRIM(CONCAT(e.DMNED_LIBELLE_SOURCE, ' ', e.DMNED_LIBELLE_DOCUMENT))), ' | ', CONVERT(varchar(10), ISNULL(e.DMNED_DATE_PRE_GENERATION, m.DMND_DATE_CREATION), 103), ' | ',
                   g.GDRG_NB_PAGE, ' p. | ', CASE WHEN e.DMNED_NUM_DOCUMENT_EDITION IS NULL OR g.GDRG_FICHIER IS NOT NULL OR g.GDRG_FICHIER_PDF IS NOT NULL THEN 'en base' WHEN g.GDRG_GUID_VIDIGED IS NOT NULL THEN 'VidiGED' ELSE 'absent' END)
            FROM DEMANDE_EDITION AS e JOIN DEMANDE AS m ON m.DMND_ID_DMND = e.DMNED_ID_DMND LEFT JOIN GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
            LEFT JOIN PROCESSUS_ET_FONCTIONALITE AS p ON p.PROCF_CODE_PROC = m.DMND_CODE_PROSS
            WHERE ISNULL(p.PROCF_NOM_CAT_VGED, '') <> 'IGNORE'
              AND (EXISTS (SELECT 1 FROM DOSSIER_RCS AS s WHERE s.DSSRC_NUM_GESTION = @n AND s.DSSRC_ID_DSRCS = m.DMND_ID_DSRCS AND m.DMND_ID_INSCR IS NULL)
                OR EXISTS (SELECT 1 FROM ACTION_RCS AS a JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS WHERE a.ACTRC_ID_ACTRC = m.DMND_ID_ACTRC AND a.ACTRC_ID_INSRC IS NOT NULL AND s.DSSRC_NUM_GESTION = @n)
                OR EXISTS (SELECT 1 FROM DEBITEUR_END AS b JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_RPRTR = b.DBEND_ID_RPRTR WHERE b.DBEND_ID_INSCR = m.DMND_ID_INSCR AND s.DSSRC_NUM_GESTION = @n))
            """),
    ];

    /// <summary>La famille d'un élément de l'arbre, d'après sa clé et sa rubrique ; null pour un sous-dossier de rangement ou une ligne d'édition VB6.</summary>
    private static string? Famille(string cle, string rubrique) => cle switch
    {
        _ when cle.EndsWith("-bordereau", StringComparison.Ordinal) || cle.EndsWith("-editions", StringComparison.Ordinal) => null,
        _ when cle.StartsWith("depot-", StringComparison.Ordinal) => rubrique == "actes" ? "Dépôts d'actes" : "Dépôts des comptes annuels",
        _ when cle.StartsWith("acte-", StringComparison.Ordinal) => "Actes déposés",
        _ when cle.StartsWith("formalite-", StringComparison.Ordinal) => "Formalités",
        _ when cle.StartsWith("liasse-", StringComparison.Ordinal) || cle.StartsWith("bodacc-", StringComparison.Ordinal) || cle.StartsWith("annexe-", StringComparison.Ordinal) && !cle.Contains("ment-") && !cle.Contains("tion-") => "Pièces des formalités",
        _ when cle.StartsWith("jointe-", StringComparison.Ordinal) => "Pièces jointes",
        _ when cle.StartsWith("inscription-", StringComparison.Ordinal) => "Inscriptions privilèges",
        _ when cle.StartsWith("edition-", StringComparison.Ordinal) => "Éditions",
        _ => null,
    };

    /// <summary>Les blancs doubles et la mise en forme du titre d'un dépôt ne sont pas un écart.</summary>
    private static string Serre(string texte) => string.Join(' ', texte.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    /// <summary>L'arbre lu, en lignes comparables ; ses titres ramenés à ce que les SELECT écrivent.</summary>
    private static IEnumerable<Ligne> EnLignes(ElementLu element, string rubrique)
    {
        if (Famille(element.Cle, rubrique) is { } famille)
        {
            var titre = element.Libelle;
            var lu = element.Document is { } d
                ? $"{titre} | {Jour(element.Date)} | {d.Pages} p. | {d.Etat switch { EtatDocument.VidiGed => "VidiGED", EtatDocument.Base => "en base", EtatDocument.Absent => "absent", _ => "" }}"
                : famille switch
                {
                    "Formalités" => $"{titre.Split(" (")[0]} | {Jour(element.Date)} | {(titre.Contains("liaison : ") ? titre.Split("liaison : ")[1].TrimEnd(')') : "")}",
                    "Dépôts des comptes annuels" => $"{titre.Split(" (")[0]} | {Jour(element.Date)} | {(titre.Contains(" : ") ? titre.Split(" : ")[1][..10] : "")}",
                    _ => $"{titre} | {Jour(element.Date)}",
                };
            yield return new Ligne(famille, element.Cle, Serre(lu));
        }
        foreach (var ligne in element.Elements.SelectMany(e => EnLignes(e, rubrique))) yield return ligne;
    }

    public static async Task<int> ComparerCopieAsync(string[] numeros)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var d = JsonSerializer.Deserialize<DonneesDev>(
            await File.ReadAllTextAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        async Task<SqlConnection> Ouvrir(string nomBase)
        {
            var cn = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { DataSource = d.Serveur, InitialCatalog = nomBase }.ConnectionString);
            await cn.OpenAsync();
            return cn;
        }
        await using var copie = await Ouvrir(d.Copie);
        await using var v3 = await Ouvrir(d.BaseV3);
        async Task<List<T>> Lire<T>(SqlConnection cn, string sql, Func<SqlDataReader, T> ligne, string? numero = null)
        {
            await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 60 };
            if (numero is not null) cmd.Parameters.AddWithValue("@n", numero);
            await using var r = await cmd.ExecuteReaderAsync();
            var lus = new List<T>();
            while (await r.ReadAsync()) lus.Add(ligne(r));
            return lus;
        }
        // Deux différences entre les deux bases, dites dans le tableau et jamais comptées comme des écarts : ce que l'application a créé depuis la
        // recopie (sans correspondance), et ce que la recopie a refusé parce que l'application en avait déjà donné l'identifiant (rec.Rejet).
        var refuses = (await Lire(v3, """
            SELECT CONCAT(CASE r.TableV2 WHEN 'DEMANDE_EDITION' THEN 'edition-' WHEN 'INSCRIPTION_RCS' THEN 'formalite-' WHEN 'DEPOT_RCS' THEN 'depot-' ELSE 'acte-' END, r.IdV2)
            FROM rec.Rejet AS r WHERE r.TableV2 IN ('DEMANDE_EDITION', 'INSCRIPTION_RCS', 'DEPOT_RCS', 'ACTE_DEPOSE') AND r.Regle = 'complement : identifiant pris'
            """, r => r.GetString(0))).ToHashSet();
        var nes = (await Lire(v3, """
            SELECT CONCAT('acte-', x.ACTDP_ID_ACDPS) FROM v2.ACTE_DEPOSE AS x WHERE NOT EXISTS (SELECT 1 FROM rec.Correspondance AS c WHERE c.TableV2 = 'ACTE_DEPOSE' AND c.IdV3 = CONVERT(nvarchar(200), x.ACTDP_ID_ACDPS))
            UNION ALL SELECT CONCAT('depot-', x.DPTRC_ID_DPTRC) FROM v2.DEPOT_RCS AS x WHERE NOT EXISTS (SELECT 1 FROM rec.Correspondance AS c WHERE c.TableV2 = 'DEPOT_RCS' AND c.IdV3 = CONVERT(nvarchar(200), x.DPTRC_ID_DPTRC))
            UNION ALL SELECT CONCAT('edition-', x.DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION AS x WHERE NOT EXISTS (SELECT 1 FROM rec.Correspondance AS c WHERE c.TableV2 = 'DEMANDE_EDITION' AND c.IdV3 = CONVERT(nvarchar(200), x.DMNED_ID_DMNED))
            UNION ALL SELECT CONCAT('formalite-', x.INSRC_ID_INSRC) FROM v2.INSCRIPTION_RCS AS x WHERE NOT EXISTS (SELECT 1 FROM rec.Correspondance AS c WHERE c.TableV2 = 'INSCRIPTION_RCS' AND c.IdV3 = CONVERT(nvarchar(200), x.INSRC_ID_INSRC))
            """, r => r.GetString(0))).ToHashSet();

        var ecarts = new List<string>();
        var duree = new Stopwatch();
        // Les familles d'un dossier, des deux côtés, et leurs écarts.
        async Task<List<(string Famille, int V2, int Refuses, int V3, int Nes, int Ecarts)>> Comparer(string numero)
        {
            duree.Restart();
            var arbre = await LecturePiecesDossier.LireAsync(v3, numero, CancellationToken.None);
            duree.Stop();
            if (arbre is null) { ecarts.Add($"{numero} : absent de la base V3"); return []; }
            var lignes = arbre.SelectMany(r => EnLignes(r, r.Cle)).ToList();
            var bilan = new List<(string, int, int, int, int, int)>();
            foreach (var (famille, sql) in RequetesV2)
            {
                var tous = await Lire(copie, sql, r => (Ligne: new Ligne(famille, r.GetString(0), Serre(r.GetString(1))), Porteur: r.FieldCount > 2 ? r.GetString(2) : r.GetString(0)), numero);
                var enV2 = tous.Where(l => !refuses.Contains(l.Porteur)).Select(l => l.Ligne).ToList();
                var enV3 = lignes.Where(l => l.Famille == famille).ToList();
                var communs = enV3.Where(l => !nes.Contains(l.Cle)).ToList();
                var avant = ecarts.Count;
                if (enV3.Select(l => l.Cle).Distinct().Count() != enV3.Count) ecarts.Add($"{numero} {famille} : une ligne est montrée deux fois");
                // Dans l'ordre pour ce que RIG v2 ordonne d'un bloc, sinon par identifiant (les actes suivent leur dépôt, les éditions leur demande).
                var ordonnee = sql.Contains("ORDER BY p.", StringComparison.Ordinal) || sql.Contains("ORDER BY i.", StringComparison.Ordinal);
                var (a, b) = ordonnee ? (enV2, communs) : (enV2.OrderBy(l => l.Cle, StringComparer.Ordinal).ToList(), communs.OrderBy(l => l.Cle, StringComparer.Ordinal).ToList());
                for (var i = 0; i < Math.Max(a.Count, b.Count); i++)
                    if (a.ElementAtOrDefault(i) != b.ElementAtOrDefault(i)) ecarts.Add($"{numero} {famille} : « {a.ElementAtOrDefault(i)?.Lu ?? "rien"} » / « {b.ElementAtOrDefault(i)?.Lu ?? "rien"} » ({(a.ElementAtOrDefault(i) ?? b[i]).Cle})");
                bilan.Add((famille, enV2.Count, tous.Count - enV2.Count, communs.Count, enV3.Count - communs.Count, ecarts.Count - avant));
            }
            return bilan;
        }

        Console.WriteLine($"RIG v2 : {d.Copie}. La page : {d.BaseV3}.\n\n| Dossier | Rubrique | SELECT RIG v2 sur la copie | L'arbre de RIG V3 | |\n|---|---|---|---|---|");
        foreach (var numero in numeros.Length > 0 ? numeros : Temoins)
        {
            foreach (var (famille, v2, perdus, lus, nouveaux, faux) in await Comparer(numero))
                if (v2 + perdus + lus + nouveaux > 0)
                    Console.WriteLine($"| {numero} | {famille} | {v2}{(perdus > 0 ? $" (+ {perdus} absent(s) de la base V3 : identifiant déjà pris)" : "")} | {lus}{(nouveaux > 0 ? $" (+ {nouveaux} créé(s) dans RIG V3)" : "")} | {(faux == 0 ? "égal" : $"{faux} ÉCART(S)")} |");
            Console.WriteLine($"| {numero} | Lecture | | {duree.ElapsedMilliseconds} ms | |");
        }

        // Les autres dossiers de la copie qui ont le plus d'actions, plus ceux qui ont des inscriptions ou des pièces jointes.
        var autres = await Lire(copie, """
            SELECT TOP (150) s.DSSRC_NUM_GESTION FROM DOSSIER_RCS AS s
            OUTER APPLY (SELECT COUNT(*) AS n FROM ACTION_RCS AS a WHERE a.ACTRC_ID_DSRCS = s.DSSRC_ID_DSRCS) AS a
            ORDER BY CASE WHEN EXISTS (SELECT 1 FROM DEBITEUR_END AS b WHERE b.DBEND_ID_RPRTR = s.DSSRC_ID_RPRTR AND b.DBEND_ID_INSCR IS NOT NULL)
                            OR EXISTS (SELECT 1 FROM ACTION_RCS AS x JOIN ACTION_RCS_GED_ANNEXES AS g ON g.ACRGA_ID_ACTRC = x.ACTRC_ID_ACTRC WHERE x.ACTRC_ID_DSRCS = s.DSSRC_ID_DSRCS) THEN 0 ELSE 1 END, a.n DESC, s.DSSRC_ID_DSRCS
            """, r => r.GetString(0));
        var (compares, total, plusLong) = (0, new Dictionary<string, (int V2, int V3)>(), 0L);
        foreach (var numero in autres)
        {
            foreach (var (famille, v2, _, lus, _, _) in await Comparer(numero)) total[famille] = (total.GetValueOrDefault(famille).V2 + v2, total.GetValueOrDefault(famille).V3 + lus);
            plusLong = Math.Max(plusLong, duree.ElapsedMilliseconds);
            compares++;
        }
        Console.WriteLine($"\n{compares} autres dossiers comparés : {string.Join(", ", total.Select(t => $"{t.Key} {t.Value.V2}/{t.Value.V3}"))} ; lecture la plus longue {plusLong} ms.");
        Console.WriteLine(ecarts.Count == 0 ? "Aucun écart." : $"{ecarts.Count} ÉCART(S) :\n  " + string.Join("\n  ", ecarts.Take(25)));
        return ecarts.Count == 0 ? 0 : 1;
    }
}

-- « Ordonnances à signer » (PROC_ORDOSIGN) : LA DATE DE CHAQUE ORDONNANCE, le coffre-fort du mandataire, le lien et le numero de la
-- procedure collective (lot 36 du plan-9ec7f16d, 24/12/2026 ; EcrivainOrdonnancesASigner.cs). Pose JUSTE AVANT
-- Jeux/Apres/PROC_ORDOSIGN.gestes (en-tete de Jeux/Apres dans Program.cs) : des lignes de plus dans la liste changeraient celles que
-- PROC_ORDOSIGN.attendu et le bloc 2000108 de PROC_ORDOSIGN.gestes relisent.
--   - 2000170 (2026OS20170, prevue il y a 3 jours) : ordonnance de la PC 2000602 (2026OS0602), type OPM36 (serie JGOSX) -> evenement OSEM36
--     (une maquette « LIQ » et une « CTRL ») et evenement OSEMX36 de la PC (une maquette « LIQ »). Le liquidateur 2000602 a son coffre-fort
--     ouvert depuis 10 jours ; le controleur 2000603, depuis hier seulement : apres la date de la decision, donc pas au coffre (jumeau).
--     La decision a sa piece numerisee, de nature OPH20 (coffre ORDONNANCE_OP_TC, PROC_ORDOSIGN.sql), et l'affaire une facture a reediter ;
--   - 2000171 (2026OS20171, prevue il y a 3 jours) : type OPO20 (minute JGOSX, evenement OSEVE20, expertise EXP20), sans procedure ;
--   - 2000174 (2026OS20174) : une nomination de commissaire à la scission, comme 2000129 (depot RCS induit), dont l'ordonnance est numerisee :
--     le depot a son exemplaire du greffe ;
--   - 2000172 (2026OS20172) : IP européenne, que RIG v2 ne laisse pas cocher ; 2000173, son jumeau ordinaire.
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_NUMERO_SOURCE) VALUES
    (2000602, ''2026OS0602'', ''PC DU BANC OS36'', ''B36C0000-0000-4000-8000-000002000602'');
INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_NOM_COFFRE, MNDPC_DATE_DEMARRAGE_COFFRE) VALUES
    (2000602, ''PM'', ''SELARL LIQUIDATEUR OS36'', ''COFFRE_LIQ_OS36'', DATEADD(day, -10, @aujourdhui)),
    (2000603, ''PM'', ''SELARL CONTROLEUR OS36'', ''COFFRE_CTRL_OS36'', DATEADD(day, -1, @aujourdhui));
INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (2000602, 2000602, 2000602, 1, ''LIQ'', 0), (2000603, 2000603, 2000602, 2, ''CTRL'', 0);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_ID_AFFRE, INSTN_NUMERO_SOURCE, INSTN_IP_EUROPEENNE) VALUES
    (2000170, ''2026OS20170'', ''ORDO DATE PC'', ''RP'', ''OPX20'', ''2025-03-01'', DATEADD(day, -20, @aujourdhui), 2000602, NULL, 2000170, ''B3600000-0000-4000-8000-000002000170'', NULL),
    (2000171, ''2026OS20171'', ''ORDO DATE'', ''RP'', ''OPX20'', ''2025-03-02'', DATEADD(day, -20, @aujourdhui), NULL, NULL, NULL, NULL, NULL),
    (2000172, ''2026OS20172'', ''ORDO EUROPE'', ''RP'', ''OPX20'', ''2025-03-03'', DATEADD(day, -20, @aujourdhui), NULL, NULL, NULL, NULL, 1),
    (2000173, ''2026OS20173'', ''ORDO EUROPE JUMEAU'', ''RP'', ''OPX20'', ''2025-03-04'', DATEADD(day, -20, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (2000174, ''2026OS20174'', ''ORDO GREFFE'', ''RP'', ''OPB20'', ''2025-03-05'', DATEADD(day, -20, @aujourdhui), NULL, NULL, NULL, NULL, NULL);
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_NUMERO_SOURCE) VALUES
    (2000174, 2000174, 1, ''PM'', ''SARL DU BANC ORDOSIGN'', ''D'', 2000125, ''ORDO-BANC-2000174'');
-- Sans redaction (RIG_DEV : 1 par defaut) : le coffre est celui de la nature du document, pas celui du type.
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_DECISION_AVEC_REDACTION) VALUES
    (''OPM36'', ''Ordonnance PC du banc 36'', ''JGOSX'', ''OSEM36'', 0);
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_ACCEPTE) VALUES
    (''OPG36'', ''Ordonnance de nomination du banc 36'', NULL, ''OSEVE20'', 1);
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
                             R_CODEEVEPRO_CODE_EVE_PRO_PC) VALUES
    (''OSEM36'', ''Ordonnance PC du banc 36'', ''S'', 0, ''OSEMX36''), (''OSEMX36'', ''Ordonnance du banc 36, la PC'', ''S'', 0, NULL);
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_NATURE_DOC_GED) VALUES
    (2000170, 2000170, 1, DATEADD(day, -3, @aujourdhui), NULL, ''OPM36'', ''OPH20''), (2000171, 2000171, 1, DATEADD(day, -3, @aujourdhui), NULL, ''OPO20'', NULL),
    (2000172, 2000172, 1, DATEADD(day, -3, @aujourdhui), NULL, ''OPN20'', NULL), (2000173, 2000173, 1, NULL, NULL, ''OPN20'', NULL),
    (2000174, 2000174, 1, DATEADD(day, -3, @aujourdhui), NULL, ''OPG36'', ''OPH20'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''OS36LIQ'', ''LETTRE LIQUIDATEUR 36'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Lettre au liquidateur du banc 36" />'', 1, 0, ''NOTIF'', 1),
    (''OS36CTRL'', ''LETTRE CONTROLEUR 36'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Lettre au controleur du banc 36" />'', 1, 0, ''NOTIF'', 1),
    (''OS36PC'', ''AVIS DE LA PC 36'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Avis de la procedure du banc 36" />'', 1, 0, NULL, 1);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
    (2000170, ''OSEM36'', ''I'', ''OS36LIQ'', ''LIQ,LS''), (2000171, ''OSEM36'', ''I'', ''OS36CTRL'', ''CTRL,LS''), (2000172, ''OSEMX36'', ''P'', ''OS36PC'', ''LIQ'');
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_DCJDC, VGIDX_NATURE_DOC, VGIDX_GUID_DOCUMENT, VGIDX_LIBELLE, VGIDX_EXTENSION) VALUES
    (2000170, 2000170, ''OPH20'', ''B36A0000-0000-4000-8000-000002000170'', ''2026OS20170-OPHP-PRESIDENT'', ''pdf''),
    (2000174, 2000174, ''OPH20'', ''B36A0000-0000-4000-8000-000002000174'', ''2026OS20174-OPHP-PRESIDENT'', ''pdf'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, EstEnCours, IdAffaire,
                        ValideeLe, Nom) VALUES
    (2000170, ''D2620017000'', ''V'', ''MJUD'', ''2026-03-06'', 0, 2000170, ''2026-03-06T15:53:13'', ''MISE AU ROLE DATE PC'');
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE) VALUES (''26-020170'', ''D2620017000'');', N'@aujourdhui datetime', @aujourdhui;
-- « Ordonnance Trésor » (RIG v2 2026.6.6, OPE_LISTE_ORDONNANCES.cs, _ChargerTPG ; #1288, #2987) : le code affaire TPJ20 est celui des ordonnances au Tresor du juge-commissaire.
--   - 2000180 (JC, demande au Tresor « E ») : signee sans reediter la facture de son affaire, sa piece en copie conforme a la mention des OP (aucun JC_TYPE_COPIE ici) ;
--   - 2000181 (demande deja transmise, « T ») et 2000182 (aucune demande) : dans aucune liste, ni « Ordonnance Trésor » ni « JC ».
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ORDOTPG_CODE_AFFAIRE_JC', 'Code affaire des ordonnances au Tresor du juge-commissaire', 'TPJ20');
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_ID_AFFRE, INSTN_NUMERO_SOURCE, INSTN_IP_EUROPEENNE) VALUES
    (2000180, ''2026OS20180'', ''ORDO TRESOR'', ''JC'', ''TPJ20'', ''2025-03-06'', DATEADD(day, -20, @aujourdhui), 2000601, NULL, 2000180, NULL, NULL),
    (2000181, ''2026OS20181'', ''ORDO TRESOR TRANSMISE'', ''JC'', ''TPJ20'', ''2025-03-06'', DATEADD(day, -20, @aujourdhui), 2000601, NULL, NULL, NULL, NULL),
    (2000182, ''2026OS20182'', ''ORDO TRESOR SANS DEMANDE'', ''JC'', ''TPJ20'', ''2025-03-06'', DATEADD(day, -20, @aujourdhui), 2000601, NULL, NULL, NULL, NULL);
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_NATURE_DOC_GED) VALUES
    (2000180, 2000180, 1, DATEADD(day, -2, @aujourdhui), NULL, ''OPO20'', ''OPH20''), (2000181, 2000181, 1, DATEADD(day, -2, @aujourdhui), NULL, ''OPO20'', NULL),
    (2000182, 2000182, 1, DATEADD(day, -2, @aujourdhui), NULL, ''OPO20'', NULL);
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_DCJDC, VGIDX_NATURE_DOC, VGIDX_GUID_DOCUMENT, VGIDX_LIBELLE, VGIDX_EXTENSION) VALUES
    (2000180, 2000180, ''OPH20'', ''B36A0000-0000-4000-8000-000002000180'', ''2026OS20180-OPHP-JUGE'', ''pdf'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, EstEnCours, IdAffaire, ValideeLe, Nom) VALUES
    (2000180, ''D2620018000'', ''V'', ''MJUD'', ''2026-03-06'', 0, 2000180, ''2026-03-06T15:53:13'', ''MISE AU ROLE TRESOR'');
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE) VALUES (''26-020180'', ''D2620018000'');', N'@aujourdhui datetime', @aujourdhui;
SET IDENTITY_INSERT fac.DemandeTresor ON; INSERT INTO fac.DemandeTresor (Id, NumeroDemande, Etat, ValideeLe) VALUES (2000180, 'D9220180', 'E', '20260601'), (2000181, 'D9220181', 'T', '20260601'); SET IDENTITY_INSERT fac.DemandeTresor OFF;
SET IDENTITY_INSERT fac.LigneDemandeTresor ON; INSERT INTO fac.LigneDemandeTresor (Id, IdDemandeTresor, IdDecision, TotalDemande) VALUES (2000180, 2000180, 2000180, 100), (2000181, 2000181, 2000181, 100); SET IDENTITY_INSERT fac.LigneDemandeTresor OFF;

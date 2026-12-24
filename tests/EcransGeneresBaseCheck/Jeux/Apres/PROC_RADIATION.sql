-- Les articles de « Radiation d'une entreprise » (lot 9 du plan-9ec7f16d). Posés juste avant ses gestes Apres : dans Jeux/, ils entreraient dans les lignes de PROC_ARTICLE et de PROC_ARTGROUPE.
EXEC sp_executesql N'
-- Les articles de RIG_DEV (tarif 2026) : 26-RCRPM et 26-RCRPP, titres sans prix ni composition, et leur lignee.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (9120101, ''26-RCRPM'', ''Radiation d''''une personne morale'', 0, ''TI'', ''20260302'', ''A'', ''26-RCRPM'', 2300191), (9120102, ''26-RCRPP'', ''Radiation d''''une personne physique'', 0, ''TI'', ''20260302'', ''A'', ''26-RCRPP'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (9120101, ''21-RCRPM'', ''24-RCRPM'', ''20240501'', ''R-RCRPM'', 5), (9120102, ''24-RCRPM'', ''26-RCRPM'', ''20260302'', ''R-RCRPM'', 6),
    (9120103, ''21-RCRPP'', ''24-RCRPP'', ''20240501'', ''R-RCRPP'', 5), (9120104, ''24-RCRPP'', ''26-RCRPP'', ''20260302'', ''R-RCRPP'', 6);';
-- 9120190 : RADAC réclamée puis validée (lot 34 du plan-9ec7f16d ; 6870112 et 6560333 de RIG_DEV).
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (9120190, ''Physique''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Denomination, Patronyme, NomUsage, Prenom) VALUES (9120190, 9120190, 9120001, ''M.'', NULL, N''AGENTRECLAME'', N''AGENTRECLAME'', N''Leo'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9120190, 9120190, ''AC'', ''2022AC9190'', ''912019008'', ''20220115'', ''C'', 0, ''20220115'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritPhysique (IdInscrit, IdDossier, Civilite, Patronyme, NomUsage, Prenoms, EstConjointCollaborateur, EstSousTutelle, EstSousCuratelle, EstConjointSalarie, EstForain) VALUES (9120190, 9120190, ''MR'', ''AGENTRECLAME'', NULL, ''Leo'', 0, 0, 0, 0, 0);
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre) VALUES (9120290, 9120001, 9120190, ''APA'', 0, 1);
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES (9120190, 9120190, ''26r091290'', ''20261130'', ''RADAC'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS, DMND_ID_DSRCS, DMND_ID_ACTRC, DMND_NUM_LIAISON) VALUES
    (9120190, ''D2691201190'', ''AGENTRECLAME Leo'', ''Q'', ''RADAC'', ''20261130'', 0, 9120190, 9120190, ''J00269120190'');';

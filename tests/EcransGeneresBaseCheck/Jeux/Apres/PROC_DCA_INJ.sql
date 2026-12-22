-- Jeu Apres de « Injonctions comptes annuels » (PROC_DCA_INJ), pose JUSTE AVANT Jeux/Apres/PROC_DCA_INJ.gestes (Program.cs, lot 49 du
-- plan-0b5d53ce, 12/12/2026) : l'injonction FACTUREE d'une nature reglee « Facturer ».
-- RIG v2 du 02/12/2026 (PROC_ISURV.cs:567-568) : « seul un mode de facturation explicitement paramétré à "Facturer" génère une facture » ;
-- NatureDiligence.ModeFacturation lit le reglage ModeFactu (CritereMetier, NatureDiligence.parametre.cs:304-330). Dans RIG_DEV (R10 du
-- chef, 12/12/2026) : SDCA, SDUREE, SADIRPM, SDEADBE, SDEADPM, SDENODI, SFORMDIR en F ; SDBE, SAGREM, SASSOSCI, SPERT, SRCAP en T.
-- Le banc regle deja SDCA en F (PROC_DBE_INJ.sql) mais l'evenement DCAI18 de son type de decision OPDCA18 n'a aucun article : aucune
-- injonction des jeux ordinaires n'est facturee ni tarifee. Ici, et ici seulement (sinon toutes le seraient, et les numeros de facture des
-- jeux suivants decaleraient) :
--   - DCAI18 recoit l'article 26-2 (CEP_ARTICLE de type « I », comme DCAINJF -> 16-TDCAINJF dans RIG_DEV) ;
--   - 1800613 « INJ NU SAS » a enjoindre, comme 1800605 (PROC_DCA_RELANCE.sql) : forme D18A, siege SPM (adresse 1800788), gerant GER18,
--     relance 1 echue hier, exercice 2023 en retard.
-- Le jumeau « Tarifer » (SDBE en T) : Jeux/Apres/PROC_DBE_INJ.sql et .gestes.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1800613, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1800613, 1800613, '518006613', NULL, N'INJ NU SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (1800613, 1800613, 'B1', '2026B18613', '518006613', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES (1800613, 1800613, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex) VALUES
    (1800788, '13', NULL, 'RUE', 'DU SIEGE NU', '80000', 'AMIENS', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION, INSPM_DENOMINATION_USAGE) VALUES (1800613, 'D18A', NULL, 'INJ NU');
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME) VALUES (1800788, 1800788, 1800613, 'SPM', 0);
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES (1800713, 1800613, 'SDCA', '1', '2'); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant)
VALUES (1800733, 1800713, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), 'S', NULL, 0, '3', '1'); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA)
VALUES (1800753, '20231231', 1800613, 1800713, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), '22');
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT) VALUES (1800773, 1800613, 1, 0, 'GER18');
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOM_USAGE) VALUES (1800773, 1800773, 'MR', 'NUGERANT', 'Noe');
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE)
VALUES (2601654, 'DCAI18', 'I', '26-2', '1', NULL, 1);

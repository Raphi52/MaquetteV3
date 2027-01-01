-- Les demandes d'ordonnance au Trésor (Apres/PROC_ORDOTPG.gestes, lot 25 du plan-30d57fd7, 01/01/2027), posées après les autres jeux : des comptes PC et des
-- PC de plus changeraient leurs listes. Identifiants 2251xxx. Le tiers payeur TPG (2400206), le mandataire 2400361 et le mode L15CH : PROC_GEST*.sql ;
-- les juges 1295001 (JCB3) et 1295002 (JCB3P), le greffier 1295003 (GRB3) et la décision OJC.DR : Apres/PROC_ORDOJC.sql.
--   26RJ7501 : 120,00 facturés, 20,00 encaissés au TPG, un juge-commissaire -> ordonnance du juge-commissaire, 100,00 ;
--   26RJ7502 : 60,00 facturés, sans juge-commissaire -> ordonnance du président (le juge par défaut), 60,00 ;
--   26RJ7503 : 30,00 facturés au payeur L14A -> ajoutée à la demande, son compte passe au TPG ;
--   26RJ7504 : 10,00 facturés et 10,00 encaissés -> soldée, refusée.
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) SELECT 'TPG', YEAR(GETDATE()), 'ALC', 4, 'TPG', 4, 1 WHERE NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'TPG');
DELETE FROM soc.Reglage WHERE Code LIKE 'ORDOTPG[_]%';
INSERT INTO soc.Reglage (Code, Libelle, Valeur) SELECT v.c, 'Banc EcransGeneresBase lot 25 (plan-30d57fd7)', v.v FROM (VALUES ('ORDOTPG_CODE_AFFAIRE', 'TPO25'), ('ORDOTPG_CODE_AFFAIRE_JC', 'TPJ25'), ('ORDOTPG_TYPE_INSTN', 'JC'),
    ('ORDOTPG_NOM_DEMANDEUR', 'GREFFIER DEMANDEUR BANC'), ('ORDOTPG_CIVILITE_DEMANDEUR', 'ME'), ('ORDOTPG_ADRESSE_DEMANDEUR', '2251601'), ('ORDOTPG_ID_JUGE_PAR_DEFAUT', '1295002')) AS v (c, v);
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode) VALUES ('L25VI', 'Virement du banc lot 25', 1, 'VI');
INSERT INTO ref.Civilite (Code) SELECT 'ME' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = 'ME');
SET IDENTITY_INSERT rcs.Adresse ON; INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (2251601, '1 place du Greffe', '38000', 'GRENOBLE', 'FRA'), (2251602, '5 rue du Solde', '38000', 'GRENOBLE', 'FRA'); SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES) VALUES (''TPGE25'', ''Notification ordonnance Trésor du banc'', 1);
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE) VALUES (''OPTR25'', ''Ordonnance Trésor du banc'', 1);
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NUM_REPERTOIRE,
    R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA, R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_TYPE_DECISION) VALUES
    (''TPO25'', ''Ordonnance Trésor du président'', ''JROP'', ''RP'', 0, ''0A'', ''TPGE25'', ''Q'', ''DIV'', ''OPTR25''), (''TPJ25'', ''Ordonnance Trésor du juge-commissaire'', ''JRJC'', ''JC'', 0, ''0A'', ''TPGE25'', ''Q'', ''DIV'', ''OJC.DR'');
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb, Groupe) VALUES
    (2251001, ''26RJ7501'', ''41126RJ7501'', ''ARTIMON BATIMENT'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''), (2251002, ''26RJ7502'', ''41126RJ7502'', ''BEAUPRE TRANSPORTS'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2251003, ''26RJ7503'', ''41126RJ7503'', ''CABESTAN SERVICES'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''), (2251004, ''26RJ7504'', ''41126RJ7504'', ''DUNETTE HABITAT'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC'');
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (2251201, ''Morale''), (2251202, ''Morale''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, IdAdresse) VALUES (2251201, 2251201, ''552100554'', ''PM'', ''ARTIMON BATIMENT SARL'', 2251602), (2251202, 2251202, NULL, ''PM'', ''BEAUPRE TRANSPORTS SAS'', NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_ID_CLIEN, PRCLL_ID_PYEUR, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE, PRCLL_ID_RPRTR) VALUES
    (2251101, ''2026RJ7501'', 2251001, 2400206, ''ARTIMON BATIMENT'', DATEADD(DAY, -200, @aujourdhui), 2251201), (2251102, ''2026RJ7502'', 2251002, 2400206, ''BEAUPRE TRANSPORTS'', DATEADD(DAY, -200, @aujourdhui), 2251202),
    (2251103, ''2026RJ7503'', 2251003, 2400201, ''CABESTAN SERVICES'', DATEADD(DAY, -200, @aujourdhui), NULL), (2251104, ''2026RJ7504'', 2251004, 2400206, ''DUNETTE HABITAT'', DATEADD(DAY, -200, @aujourdhui), NULL);
INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES (2251301, 2400361, 2251101, 1, ''LIQ'', 0), (2251302, 2400361, 2251102, 1, ''LIQ'', 0);
INSERT INTO jeu.JugeDesigneV2 (ETJCM_ID_ETJCM, ETJCM_ID_JUG, ETJCM_ID_PRCLL, ETJCM_FONCTION_PC, ETJCM_FIN_MISSION) VALUES (2251311, 1295001, 2251101, ''JC'', 0);
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2251401, DATEADD(DAY, -20, @aujourdhui), ''FACTURE du compte client : 26RJ7501'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, IdPayeur, MontantTtc, MontantTva, DateFacture, DateDemandeTresor, DateComptabilisation) VALUES
    (''25-TPG-001'', ''25PC0000701'', 2251001, 2400206, 120.00, 20.00, DATEADD(DAY, -20, @aujourdhui), NULL, DATEADD(DAY, -15, @aujourdhui)), (''25-TPG-002'', ''25PC0000702'', 2251002, 2400206, 60.00, 10.00, DATEADD(DAY, -20, @aujourdhui), NULL, DATEADD(DAY, -15, @aujourdhui)),
    (''25-TPG-003'', ''25PC0000703'', 2251003, 2400201, 30.00, 5.00, DATEADD(DAY, -20, @aujourdhui), NULL, DATEADD(DAY, -15, @aujourdhui)), (''25-TPG-004'', ''25PC0000704'', 2251004, 2400206, 10.00, 0, DATEADD(DAY, -20, @aujourdhui), NULL, DATEADD(DAY, -15, @aujourdhui));
INSERT INTO jeu.LigneFacture (Id, IdAffaire, MontantTtc, IdClient, CodeArticle, Libelle, PrixUnitaire, Quantite, TauxTva, MontantInpi, MontantBodacc, MontantAutre, CreeLe, NumeroFacture, NumeroDemande) VALUES
    (2251901, 2251401, 120.00, 2251001, ''L25XX'', ''Ouverture'', 100.00, 1, 20, 0, 0, 0, DATEADD(DAY, -20, @aujourdhui), ''25-TPG-001'', ''25PC0000701''), (2251902, 2251401, 60.00, 2251002, ''L25XX'', ''Ouverture'', 50.00, 1, 20, 0, 0, 0, DATEADD(DAY, -20, @aujourdhui), ''25-TPG-002'', ''25PC0000702''),
    (2251903, 2251401, 30.00, 2251003, ''L25XX'', ''Ouverture'', 25.00, 1, 20, 0, 0, 0, DATEADD(DAY, -20, @aujourdhui), ''25-TPG-003'', ''25PC0000703''), (2251904, 2251401, 10.00, 2251004, ''L25XX'', ''Ouverture'', 10.00, 1, 0, 0, 0, 0, DATEADD(DAY, -20, @aujourdhui), ''25-TPG-004'', ''25PC0000704'');
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement, DateComptabilisation) VALUES (2251501, 30.00, DATEADD(DAY, -18, @aujourdhui), ''PROVISION BANC'', ''L25T01'', ''L15CH'', DATEADD(DAY, -15, @aujourdhui));
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation, DateDemandeTresor) VALUES
    (2251511, 2400206, 2251501, 2251401, 2251001, 20.00, DATEADD(DAY, -18, @aujourdhui), NULL), (2251512, 2400206, 2251501, 2251401, 2251004, 10.00, DATEADD(DAY, -18, @aujourdhui), NULL);', N'@aujourdhui datetime', @aujourdhui;

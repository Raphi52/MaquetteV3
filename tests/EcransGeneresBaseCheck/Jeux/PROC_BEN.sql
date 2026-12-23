-- Jeu de LecteurRechercheBeneficiaires (« Rechercher un beneficiaire », PROC_BEN), lot 6 du plan-676a4b19. Identifiants 16001xx
-- (lot 6 : a partir de 1 600 000). Ce qui est retenu ou ecarte, et pourquoi : PROC_BEN.attendu et PROC_BEN.recherches.
-- « Bénéficiaires d'un dossier » (PROC_BE) liste TOUT beneficiaire non partant : ce jeu s'appuie donc sur ceux de PROC_BE.sql,
-- joue avant lui (dossiers 1314001 et 1314002, non radies ; 1314104 partant), et n'en ajoute qu'UN, celui d'un dossier radie,
-- ajoute aussi a PROC_BE.attendu, PROC_BE.recherches et PROC_BE.gestes (regle du plan : un jeu qui ajoute une ligne a un
-- lecteur sans filtre l'ajoute a ses attendus). La divergence en attente vise 1314102 (MARTIN Anne, PROC_BE.sql).
-- Types : ceux de RIG_DEV (SSDT, RigDatabase\dbo\Tables\BENEFICIAIRE_EFFECTIF.sql, DIVERGENCE.sql, DIVERGENCE_DETAIL.sql).

-- Un dossier radie (ecarte par defaut, la case « Dossiers radiés » decochee).
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1600102, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1600102, 1600102, '516001002', NULL, N'BEN RADIEE SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation) VALUES
    (1600102, 1600102, 'B1', '2016B60102', '516001002', '20160101', 'C', 0, '20160101', '1', 0, 0, 0, 0, 0, '20250630');
SET IDENTITY_INSERT rcs.Dossier OFF;
-- L'action RCS du dossier 1314001 qui porte la divergence (DIVER_ID_ACTRC), code processus hors de ceux des autres lecteurs.
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, CodeProcessus, EtatAction) VALUES
    (1600121, 1314001, 'BANCBEN', '2');
SET IDENTITY_INSERT rcs.Action OFF;

-- Le beneficiaire du dossier radie, les divergences ; les colonnes viennent peut-etre d'etre ajoutees : insertion compilee a part.
EXEC sp_executesql N'
INSERT INTO jeu.Beneficiaire (Id, IdDossier, EstSupprime, Patronyme, Prenoms, NomUsage, DateNaissance, DateEffet) VALUES
    -- ECARTE par defaut : dossier radie -- jumeau retenu 1314101 (dossier en vigueur) ; retrouve avec « Dossiers radiés = oui »
    (1600114, 1600102, 0, ''BENRADIE'', ''Anne'', NULL, ''19750615'', ''20230101'');
SET IDENTITY_INSERT rcs.Divergence ON;
INSERT INTO rcs.Divergence (Id, IdAction, IdDossier, Demandeur, CreeLe, Statut) VALUES
    -- en attente de la societe (0) : la ligne de divergence de 1314102
    (1600131, 1600121, 1314001, ''Banque Banc'', ''20261101'', 0),
    -- ECARTEE : traitee (1) -- jumelle retenue 1600131
    (1600132, 1600121, 1314001, ''Notaire Banc'', ''20260901'', 1);
SET IDENTITY_INSERT rcs.Divergence OFF;
SET IDENTITY_INSERT rcs.DivergenceDetail ON;
INSERT INTO rcs.DivergenceDetail (Id, IdBeneficiaireEffectif, IdDivergence, TypeDivergence) VALUES
    (1600141, 1314102, 1600131, ''BE_DIV_NOMPR''), (1600142, 1314102, 1600132, ''BE_DIV_NOMPR'');
SET IDENTITY_INSERT rcs.DivergenceDetail OFF;';

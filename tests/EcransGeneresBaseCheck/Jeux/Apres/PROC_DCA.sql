-- Jeux/Apres/PROC_DCA.sql -- lot 35 du plan-9ec7f16d (24/12/2026) : les ecarts d'un depot de comptes avec RIG v2 (docs/reconstruction/couverture-v2/tirages-lot33.md), blocs 13 a
-- 21 de PROC_DCA.gestes. Dossiers B1, tous au 570A avenue des Comptes :
--   2635001 SIGMA : au guichet, une demande posee par l'arrivee (2635101, qualifiee, avec son affaire), et une demande VIDE laissee par un ecran ferme (2635105) ;
--   2635002 OMEGA : flux INPI du 31/12/2025 dont les COLONNES disent « public » et le XML « resultat confidentiel », paye par carte (payeur, courriel, reference) ;
--   2635003 PHI   : flux INPI, la reclamation a plusieurs motifs et ses frais ;
--   2635004 CHI   : flux INPI au 29/02/2024, exercice depose au 28/02/2024 ;
--   2635005 RO35  : flux INPI au 31/12/2022, reclame sur cet exercice, depose sur le 31/12/2021 ;
--   2635006 TAU35 : flux INPI de comptes CONSOLIDES (typeDeCompte CONSO), sans type dans la colonne.
-- Le courriel de l'INPI : son modele et ses trois reglages ; rien ne l'envoie (le passage EnvoiDocuments est eteint hors production).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
    (2635501, '570', 'A', NULL, 'avenue des Comptes', '38000', 'GRENOBLE', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (2635001, 'Morale'), (2635002, 'Morale'), (2635003, 'Morale'), (2635004, 'Morale'), (2635005, 'Morale'), (2635006, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, IdAdresse) VALUES
    (2635001, 2635001, '526035001', NULL, N'LOT35 SIGMA SAS', 2635501), (2635002, 2635002, '526035002', NULL, N'LOT35 OMEGA SAS', 2635501),
    (2635003, 2635003, '526035003', NULL, N'LOT35 PHI SAS', 2635501), (2635004, 2635004, '526035004', NULL, N'LOT35 CHI SAS', 2635501),
    (2635005, 2635005, '526035005', NULL, N'LOT35 RO SAS', 2635501), (2635006, 2635006, '526035006', NULL, N'LOT35 TAU SAS', 2635501);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2001B35' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Siren, '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0
FROM (VALUES (2635001, '526035001'), (2635002, '526035002'), (2635003, '526035003'), (2635004, '526035004'), (2635005, '526035005'), (2635006, '526035006')) AS v (Id, Siren);
SET IDENTITY_INSERT rcs.Dossier OFF;
IF NOT EXISTS (SELECT 1 FROM soc.ModeleMessage WHERE Type = 'LOT35DEPOT')
    INSERT INTO soc.ModeleMessage (Type, Sujet, Corps, CorpsHtml, Expediteur) VALUES
        ('LOT35DEPOT', 'Depot de vos comptes', 'Votre certificat de depot.', 0, 'noreply@exemple.fr'), ('LOT35RECLA', 'Reclamation sur vos comptes', 'Une piece manque.', 0, 'noreply@exemple.fr');
INSERT INTO soc.Reglage (Code, Libelle, Valeur) SELECT v.c, 'Banc EcransGeneresBase lot 35 (plan-9ec7f16d)', v.v
FROM (VALUES ('INPI_MODELE_EMAIL_DCA', 'LOT35DEPOT'), ('INPI_MODELE_EMAIL_DCA_RECLA', 'LOT35RECLA')) AS v (c, v) WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = v.c);
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (2635301, ''20261020''), (2635302, ''20261020''), (2635303, ''20261020''), (2635304, ''20261020''), (2635305, ''20261020''), (2635306, ''20261020'');
INSERT INTO jeu.Demande (Id, IdDossier, NumeroDemande, Etat, CodeFonction, CreeLe, IdAffaire, EstArriveeSaisie) VALUES
    (2635105, 2635001, ''D2635105'', ''Q'', ''DCA'', ''20261019'', NULL, 0), (2635101, 2635001, ''D2635101'', ''Q'', ''DCA'', ''20261020'', 2635301, 1),
    (2635102, 2635002, ''D2635102'', ''Q'', ''DCADEMAT'', ''20261020'', 2635302, NULL), (2635103, 2635003, ''D2635103'', ''Q'', ''DCADEMAT'', ''20261020'', 2635303, NULL),
    (2635104, 2635004, ''D2635104'', ''Q'', ''DCADEMAT'', ''20261020'', 2635304, NULL),
    (2635106, 2635005, ''D2635106'', ''Q'', ''DCADEMAT'', ''20261020'', 2635305, NULL), (2635107, 2635006, ''D2635107'', ''Q'', ''DCADEMAT'', ''20261020'', 2635306, NULL);
DECLARE @carte nvarchar(max) = N''<paiement><paiementCarteBleue><nomPayeur>CABINET PAYEUR LOT35</nomPayeur><adressePayeur><numeroDeVoie>4</numeroDeVoie><libelleDeVoie>rue du Payeur</libelleDeVoie><codePostal>38000</codePostal><localite>Grenoble</localite><codePays>FR</codePays></adressePayeur><adresseEmail>depot.lot35@exemple.fr</adresseEmail><referencePaiement>REFLOT35</referencePaiement></paiementCarteBleue></paiement>'';
INSERT INTO v2.DEMAT_DCA (DMTDCA_ID_DMTDCA, DMTDCA_ID_DMND, DMTDCA_ORIGINE, DMTDCA_EXERCICE_MILLESIME, DMTDCA_DATE_CLOTURE, DMTDCA_DEPOT_EMETTEUR,
    DMTDCA_CONFIDENTIALITE, DMTDCA_RESULTAT_CONFI, DMTDCA_PRESENTATION_SIMPLIFIEE, DMTDCA_NOM_FICHIER, DMTDCA_NOM_FICHIER_DECLA_CONFI, DMTDCA_NOM_FICHIER_RESULTAT_CONFI, DMTDCA_TYPE_COMPTE, DMTDCA_XML, DMTDCA_XML_PAIEMENT) VALUES
    (2635202, 2635102, ''INPI_DCA'', ''2025'', ''20251231'', ''INPI'', 0, 0, 0, ''bilan-omega.pdf'', ''confi-omega.pdf'', ''resultat-omega.pdf'', ''DCA'', N''<depot><infoDepot><confidentialiteCompteResultat>true</confidentialiteCompteResultat></infoDepot></depot>'', @carte),
    (2635203, 2635103, ''INPI_DCA'', ''2025'', ''20251231'', ''INPI'', 0, 0, 0, ''bilan-phi.pdf'', NULL, NULL, ''DCA'', N''<depot><infoDepot/></depot>'', @carte),
    (2635204, 2635104, ''INPI_DCA'', ''2024'', ''20240229'', ''INPI'', 0, 0, 0, ''bilan-chi.pdf'', ''confi-chi.pdf'', NULL, ''DCA'', N''<depot><infoDepot><confidentialite>true</confidentialite></infoDepot></depot>'', @carte),
    (2635205, 2635106, ''INPI_DCA'', ''2022'', ''20221231'', ''INPI'', 0, 0, 0, ''bilan-ro.pdf'', NULL, NULL, NULL, N''<depot><infoDepot/></depot>'', @carte),
    (2635206, 2635107, ''INPI_DCA'', ''2024'', ''20241231'', ''INPI'', 0, 0, 0, ''bilan-tau.pdf'', NULL, NULL, NULL, N''<depot><identifiantDepot><typeDeCompte>CONSO</typeDeCompte></identifiantDepot><infoDepot/></depot>'', @carte);';

-- VALIDATION RAPIDE (lot 23 du plan-30d57fd7) : deux depots INPI au 31/12/2020, de UPSILON (2635007) et de XI (2635008), que PROC_DCA.gestes reclame puis valide ;
-- la reponse du deposant (DEMAT_MAJFO_DCA, sens E) les met dans l'alerte 59, « Régularisations de DCA démat ».
IF OBJECT_ID('v2.DEMAT_MAJFO_DCA') IS NULL CREATE TABLE v2.DEMAT_MAJFO_DCA (MAJFO_ID_DMND int NULL, MAJFO_SENS varchar(1) NOT NULL, MAJFO_DATE_CREATION datetime NOT NULL);
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('DCADEMAT_VALIDATION_RAPIDE', 'Validation rapide des régularisations', '0');
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (2635007, 'Morale'), (2635008, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, IdAdresse) VALUES
    (2635007, 2635007, '526035007', NULL, N'LOT23 UPSILON SAS', 2635501), (2635008, 2635008, '526035008', NULL, N'LOT23 XI SAS', 2635501);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2001B35' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Siren, '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0
FROM (VALUES (2635007, '526035007'), (2635008, '526035008')) AS v (Id, Siren);
SET IDENTITY_INSERT rcs.Dossier OFF;
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (2635307, ''20261020''), (2635308, ''20261020'');
INSERT INTO jeu.Demande (Id, IdDossier, NumeroDemande, Etat, CodeFonction, CreeLe, IdAffaire, EstArriveeSaisie) VALUES
    (2635108, 2635007, ''D2635108'', ''Q'', ''DCADEMAT'', ''20261020'', 2635307, NULL), (2635109, 2635008, ''D2635109'', ''Q'', ''DCADEMAT'', ''20261020'', 2635308, NULL);
INSERT INTO v2.DEMAT_DCA (DMTDCA_ID_DMTDCA, DMTDCA_ID_DMND, DMTDCA_ORIGINE, DMTDCA_EXERCICE_MILLESIME, DMTDCA_DATE_CLOTURE, DMTDCA_DEPOT_EMETTEUR,
    DMTDCA_CONFIDENTIALITE, DMTDCA_RESULTAT_CONFI, DMTDCA_PRESENTATION_SIMPLIFIEE, DMTDCA_NOM_FICHIER, DMTDCA_TYPE_COMPTE, DMTDCA_XML) VALUES
    (2635207, 2635108, ''INPI_DCA'', ''2020'', ''20201231'', ''INPI'', 0, 0, 0, ''bilan-upsilon.pdf'', ''DCA'', N''<depot><infoDepot/></depot>''),
    (2635208, 2635109, ''INPI_DCA'', ''2020'', ''20201231'', ''INPI'', 0, 0, 0, ''bilan-xi.pdf'', ''DCA'', N''<depot><infoDepot/></depot>'');
INSERT INTO v2.DEMAT_MAJFO_DCA (MAJFO_ID_DMND, MAJFO_SENS, MAJFO_DATE_CREATION) VALUES (2635108, ''E'', ''20990101''), (2635109, ''E'', ''20990101'');';

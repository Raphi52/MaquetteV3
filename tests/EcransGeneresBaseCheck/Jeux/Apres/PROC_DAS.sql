-- Jeux/Apres/PROC_DAS.sql -- lot 23 du plan-30d57fd7 (31/12/2026) : un flux de depot d'actes de l'INPI sur GAMMA (1510102), paye par carte (payeur et courriel dans DMTDAS_XML_PAIEMENT),
-- pour les blocs 6 et 7 de PROC_DAS.gestes : plusieurs motifs, frais envoyes a l'INPI, courriel prepare au deposant. Rien ne l'envoie (EnvoiDocuments est eteint hors production).
IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_XML_PAIEMENT') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_XML_PAIEMENT varchar(max) NULL;
IF NOT EXISTS (SELECT 1 FROM soc.ModeleMessage WHERE Type = 'LOT23DAS')
    INSERT INTO soc.ModeleMessage (Type, Sujet, Corps, CorpsHtml, Expediteur) VALUES ('LOT23DAS', 'Reclamation sur votre depot d''actes', 'Une piece manque.', 0, 'noreply@exemple.fr');
INSERT INTO soc.Reglage (Code, Libelle, Valeur) SELECT 'INPI_MODELE_EMAIL_DAS_RECLA', 'Banc EcransGeneresBase lot 23 (plan-30d57fd7)', 'LOT23DAS'
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'INPI_MODELE_EMAIL_DAS_RECLA');
EXEC sp_executesql N'INSERT INTO ref.Motif (Code, Libelle, LibelleDeveloppe, EstActif, EstReclamationActes, EstRefusActes)
VALUES (''LIB23'', ''Pièce manquante (banc)'', ''Pièce manquante (banc)'', 1, 1, 0);';
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, Nom, NumeroIndicatif, IdDossier, IdNonInscrit, IdAction) VALUES
    (2637101, ''D2637101'', ''Q'', ''DAS'', 1, ''DAS GAMMA SAS'', ''2001B15102'', 1510102, NULL, NULL);
INSERT INTO v2.DEMAT_DAS (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND, DMTDAS_NUMERO_NATIONAL_INPI, DMTDAS_DATE_CREATION, DMTDAS_ETAT_TRAITEMENT, DMTDAS_CODE_EMETTEUR, DMTDAS_XML_PAIEMENT) VALUES
    (2637201, 2637101, ''J23DAS0001'', ''20251218'', ''1'', ''J0001'', N''<paiement><paiementCarteBleue><nomPayeur>CABINET PAYEUR LOT23</nomPayeur><adressePayeur><numeroDeVoie>4</numeroDeVoie><libelleDeVoie>rue du Payeur</libelleDeVoie><codePostal>38000</codePostal><localite>Grenoble</localite><codePays>FR</codePays></adressePayeur><adresseEmail>depot.lot23@exemple.fr</adresseEmail><referencePaiement>REFLOT23</referencePaiement></paiementCarteBleue></paiement>'');';

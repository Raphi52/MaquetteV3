-- UN LOT FICTIF D'INSCRIPTIONS RECUES, pour montrer « Par lot » dans Saisir une inscription et « Inscriptions en masse » (31/12/2026, conv-3309) : la copie de RIG_DEV n'a que
-- des lots deja envoyes. A jouer sur la base V3 des donnees de developpement (« baseV3 » dans donnees-dev.json ; docs/formation/demonstration-endettement.md), jamais sur une base de greffe.
-- REJOUABLE : le lot deja la et a traiter, rien n'est ecrit ; deja valide, un nouveau est pose, au numero suivant. Il n'ajoute que des lignes, n'en modifie et n'en supprime aucune.
-- Cinq inscriptions : deux pretes (credit-bail, location) sur le debiteur de la demonstration, une sans montant (a rejeter), deux au nom d'entreprises inventees (« nouvelle entreprise »).
SET NOCOUNT ON; SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON;
IF EXISTS (SELECT 1 FROM v2.EDI_IM_LOT WHERE IMLOT_NUMERO_EDI LIKE 'E999000[0-9]' AND IMLOT_ETAT_TRAITEMENT = 'A') BEGIN PRINT 'Un lot fictif attend deja : rien n''a ete ecrit.'; RETURN; END;

DECLARE @creancier int = (SELECT MAX(IMCRN_ID_IMCRN) FROM v2.EDI_IM_CREANCIER WHERE IMCRN_NOM = 'SOGELEASE'),
        @siege int = (SELECT TOP (1) i.IdAdresse FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite WHERE d.Siren = '889330395' ORDER BY d.Id DESC),
        -- Le lot doit etre arrive avant la date de travail des inscriptions (EcrivainInscriptionsMasse.DateTravailAvantArrivee).
        @arrivee datetime = DATEADD(day, -1, (SELECT DateTravail FROM ref.DateTravail WHERE Code = 'WINS' AND EstActif = 1)),
        @rang int = (SELECT COUNT(*) + 1 FROM v2.EDI_IM_LOT WHERE IMLOT_NUMERO_EDI LIKE 'E999000[0-9]');
IF @creancier IS NULL OR @siege IS NULL OR @arrivee IS NULL OR @rang > 9 THROW 50000, 'Creancier SOGELEASE, debiteur 889330395 ou date de travail WINS introuvable, ou neuf lots fictifs deja poses.', 1;

DECLARE @recues TABLE (Rang int, Type varchar(5), Expiration datetime, Montant money, Reference varchar(32), Bien varchar(1396), Siren varchar(10), Nom varchar(128), Voie nvarchar(100), Ville nvarchar(60), CodePostal nvarchar(10), AuSiege bit);
INSERT INTO @recues VALUES
    (1, 'C', DATEADD(year, 5, @arrivee), 48000,    'ESSAI-001', '1 VEHICULE UTILITAIRE RENAULT MASTER, NEUF',      '889330395', 'HOME ADEQUATION',         NULL,             NULL,       NULL,    1),
    (2, 'L', DATEADD(year, 4, @arrivee), 12600.50, 'ESSAI-002', '1 CHARIOT ELEVATEUR ELECTRIQUE',                  '889330395', 'HOME ADEQUATION',         'des Essais',     'GRENOBLE', '38000', 0),
    (3, 'C', DATEADD(year, 5, @arrivee), NULL,     'ESSAI-003', '1 NACELLE ARTICULEE',                             '889330395', 'HOME ADEQUATION',         NULL,             NULL,       NULL,    1),
    (4, 'R', DATEADD(year, 3, @arrivee), 23500,    'ESSAI-004', '1 PRESSE PLIEUSE HYDRAULIQUE',                    '000000001', 'MENUISERIE FICTIVE',      'du Modele',      'GRENOBLE', '38000', 0),
    (5, 'C', DATEADD(year, 5, @arrivee), 9800,     'ESSAI-005', '2 POSTES INFORMATIQUES ET 1 IMPRIMANTE',          '000000002', 'ATELIER FICTIF DES ALPES', 'de la Repetition', 'ECHIROLLES', '38130', 0);

DECLARE @numero varchar(15) = 'E999000' + CONVERT(varchar, @rang), @lot int, @n int = 1, @adresse int, @inscription int;
BEGIN TRANSACTION;
INSERT INTO v2.EDI_IM_LOT (IMLOT_ID_IMCRN, IMLOT_NUMERO_EDI, IMLOT_ETAT_TRAITEMENT, IMLOT_DATE_ARRIVEE) VALUES (@creancier, @numero, 'A', @arrivee);
SET @lot = SCOPE_IDENTITY();
WHILE @n <= 5
BEGIN
    SET @adresse = @siege;
    IF (SELECT AuSiege FROM @recues WHERE Rang = @n) = 0
    BEGIN
        INSERT INTO rcs.Adresse (NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) SELECT CONVERT(nvarchar, Rang), 'R', Voie, CodePostal, Ville, 'FRA' FROM @recues WHERE Rang = @n;
        SET @adresse = SCOPE_IDENTITY();
    END;
    INSERT INTO v2.EDI_IM_INSCRIPTION (IMINS_ID_IMLOT, IMINS_NUMERO_EDI, IMINS_TYPE_INSCRIPTION, IMINS_DATE_EXPIRATION, IMINS_ETAT_TRAITEMENT, IMINS_DESCRIPTION_BIEN, IMINS_MONTANT_TOTAL, IMINS_MONNAIE, IMINS_REFERENCE_CONTRAT)
        SELECT @lot, CONVERT(varchar, 9990000 + @rang * 10 + Rang), Type, Expiration, 'A', Bien, Montant, 'EUR', Reference FROM @recues WHERE Rang = @n;
    SET @inscription = SCOPE_IDENTITY();
    INSERT INTO v2.EDI_IM_DEBITEUR (IMDEB_ID_ADRBS, IMDEB_ID_IMINS, IMDEB_NUM_ORDRE, IMDEB_CIVILITE, IMDEB_DENOMINATION, IMDEB_NUM_SIREN, IMDEB_FORME_JURIDIQUE_UTI, IMDEB_LIBELLE_FORME_JURI)
        SELECT @adresse, @inscription, 1, 'PM', Nom, Siren, 'AS', 'Société par Actions Simplifiée' FROM @recues WHERE Rang = @n;
    -- Ce que le creancier a envoye, garde tel quel a cote (le compte rendu au partenaire le compare).
    INSERT INTO v2.EDI_IM_ORIGINE (IMORI_ID_IMINS, IMORI_ID_ADRBS, IMORI_CIVILITE, IMORI_DENOMINATION, IMORI_NUM_SIREN, IMORI_DATE_EXPIRATION, IMORI_DESCRIPTION_BIEN, IMORI_MONTANT_TOTAL, IMORI_MONNAIE)
        SELECT @inscription, @adresse, 'PM', Nom, Siren, Expiration, Bien, Montant, 'EUR' FROM @recues WHERE Rang = @n;
    SET @n += 1;
END;
COMMIT;
PRINT 'Lot fictif ' + @numero + ' pose : cinq inscriptions a traiter.';

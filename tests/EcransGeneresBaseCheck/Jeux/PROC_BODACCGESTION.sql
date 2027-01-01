-- Jeu de « Gestion du BODACC » (PROC_BODACCGESTION ; LecteurGestionBodacc et EcrivainGestionBodacc), lot 26 du plan-0b5d53ce (11/12/2026).
-- Identifiants 26261xx. Aux tables de la V3, sous les noms de RIG v2 (LiensDuJeu.Annonces.cs). Aucun autre jeu ne facture une annonce (BDCCR_NUM_FACTURE).
--   262601 : deux annonces A facturées il y a 10 jours (7 + 7), à payer -> EnCours « à payer » ;
--   262602 : une annonce B facturée il y a 20 jours, payée il y a 5 jours (chèque CHQ26) -> « Payées » ;
--   262603 : une annonce P facturée il y a 400 jours, à payer mais hors des six mois par défaut (jumeau écarté) ;
--   2626104 : une annonce C envoyée il y a 3 jours, non facturée.
EXEC sp_executesql N'
INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_BODACC, BDCCR_NUM_FACTURE, BDCCR_DATE_FACTURE, BDCCR_MONTANT_FACTURE, BDCCR_DATE_ENVOI, BDCCR_COUT_BODACC) VALUES
    (2626101, ''A'', ''262601'', DATEADD(day, -10, @aujourdhui), 7, DATEADD(day, -12, @aujourdhui), 7),
    (2626102, ''A2'', ''262601'', DATEADD(day, -10, @aujourdhui), 7, DATEADD(day, -12, @aujourdhui), 7),
    (2626103, ''B'', ''262602'', DATEADD(day, -20, @aujourdhui), 5.5, DATEADD(day, -22, @aujourdhui), 5.5),
    (2626104, ''C'', NULL, NULL, NULL, DATEADD(day, -3, @aujourdhui), 3),
    (2626105, ''P'', ''262603'', DATEADD(day, -400, @aujourdhui), 4, DATEADD(day, -401, @aujourdhui), 4);
INSERT INTO jeu.PaiementAnnonceV2 (BODPA_ID_BODPA, BODPA_NUM_FACTURE, BODPA_DATE_PAIEMENT, BODPA_NUM_TITRE, BODPA_MONTANT, BODPA_NUMERO_PIECE) VALUES
    (2626151, ''262602'', DATEADD(day, -5, @aujourdhui), ''CHQ26'', 5.5, NULL);
', N'@aujourdhui datetime', @aujourdhui = @aujourdhui;

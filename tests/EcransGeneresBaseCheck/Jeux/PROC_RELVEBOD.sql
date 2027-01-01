-- Jeu du « Relevé BODACC » (PROC_RELVEBOD ; LecteurReleveBodacc et EcrivainReleveBodacc), lot 26 du plan-0b5d53ce. Identifiants 26262xx,
-- publiés au 1er trimestre 2001 (aucun autre jeu n'y publie) ; la table : PROC_BODACCGESTION.sql. FrmReleveBodacc.frm m_RenvoieBodacc (:637-662) :
--   2626201 A payante initiale reversée ; 2626202 A gratuite ; 2626203 B payante rectificative ; 2626204 C payante non reversée (contrôle qualité) ;
--   2626205 P gratuite ; 2626206 A payante publiée le 02/04/2001 (2e trimestre : jumeau écarté).
EXEC sp_executesql N'
INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_BODACC, BDCCR_DATE_PUBLICITE, BDCCR_COUT_BODACC, BDCCR_TYPE_ANNONCE, BDCCR_CONTROLE_QUALITE) VALUES
    (2626201, ''A'', ''20010115'', 1.16, ''C'', NULL), (2626202, ''A'', ''20010116'', 0, ''C'', NULL), (2626203, ''B'', ''20010220'', 1.16, ''M'', NULL),
    (2626204, ''C'', ''20010331 18:00'', 1.16, ''C'', ''KO''), (2626205, ''P'', ''20010301'', 0, ''C'', NULL), (2626206, ''A'', ''20010402'', 1.16, ''C'', NULL);
';

-- Les codes que les jeux portent et que la base exige depuis RCS-002 et PCOL-002 (cles etrangeres des diligences, des relances et des audiences) : poses une
-- fois, avant tous les jeux. Libelles et codes de RIG_DEV (lus le 22/12/2026) ; un jeu qui veut SON libelle ou SES reglages les ecrit par UPDATE, ou choisit un code a lui.
INSERT INTO rcs.TypeRelance (Code, Libelle) VALUES ('A', N'Lettre recommandée avec AR'), ('APRQ', N'Avis au parquet par L.R.A.R.'), ('IDBE', N'Injonction de DBE'), ('IDCA', N'Injonction de DCA'),
    ('ISAGREM', N'Injonction de SAGREM'), ('ISDUREE', N'Injonction de SDUREE'), ('ISPERT', N'Injonction de SPERT'), ('R', N'Lettre recommandée'), ('ROF', N'Radiation d''office'), ('S', N'Lettre simple'), ('SMD', N'Mise en demeure par L.S.');
-- Les deux surveillances dont Program.cs seme les relances, sans libelle : les ecrans montrent leur code.
INSERT INTO rcs.NatureDiligence (Code) VALUES ('S123-131'), ('SSAC2A');
INSERT INTO rcs.MotifDiligence (Code, Libelle) VALUES ('MULTI', N'Modifications non déclarées au RCS'), ('NAD', N'Adresse utilisée inconnue au RCS'), ('NP', N'Non pertinent');
-- Les deux types d'audience des jeux, sans libelle ni saisie : les ecrans montrent leur code, et aucune liste de choix ne les propose.
INSERT INTO pcol.TypeAudience (Code, EstActif, EstAudience) VALUES ('AUD', 0, 1), ('CAB', 0, 0);
-- Les types de voie et les pays des adresses des jeux, sans libelle (RCS-003 : rcs.Adresse les exige). Un code qu'un jeu pose lui-meme reste a lui.
INSERT INTO ref.TypeVoie (Code) VALUES ('AV'), ('BD'), ('R'), ('RUE');
INSERT INTO ref.Pays (Code, EstCee) VALUES ('BEL', 1), ('CHE', 0), ('DEU', 1), ('FRA', 1);
-- Les fonctions des organes et des intervenants d'une procedure : la liste de RIG_DEV (FONCTION_PC, lue le 30/12/2026), que les jeux et les gestes nomment.
INSERT INTO pcol.FonctionOrgane (Code, Libelle, EstOrgane, TypeFonction, TypeCoffre) VALUES
    (N'ADJ', N'administrateur judiciaire', 1, N'2', N'AJMJ'), (N'CEP', N'commissaire à l''exécution du plan', 1, N'2', N'AJMJ'), (N'CI', N'chargé d''inventaire', 0, N'0', NULL),
    (N'COMP', N'co-contractant', 0, N'0', NULL), (N'CON', N'conciliateur', 1, N'4', N'AJMJ'), (N'COP', N'chargé d''inventaire', 1, N'2', N'C-Priseurs'), (N'CREAN', N'Créancier', 0, N'0', NULL),
    (N'CTRL', N'contrôleur', 0, N'0', NULL), (N'EXP', N'expert', 0, N'0', NULL), (N'HUI', N'huissier', 0, N'0', N'Huissiers'), (N'JC', N'juge commis', 1, N'1', NULL),
    (N'JCP', N'juge de la prévention', 1, N'3', NULL), (N'JCS', N'juge commissaire suppléant', 1, N'1', NULL), (N'JCT', N'juge commissaire titulaire', 1, N'1', NULL),
    (N'LIQ', N'liquidateur judiciaire', 1, N'2', N'AJMJ'), (N'LQJ', N'RDC - liquidateur judiciaire', 1, N'2', N'AJMJ'), (N'MAH', N'mandataire ad hoc', 1, N'4', N'AJMJ'),
    (N'MDJ', N'mandataire judiciaire', 1, N'2', N'AJMJ'), (N'MJ', N'mandataire de justice - TSC', 0, N'2', NULL), (N'RDC', N'représentant des créanciers', 1, N'2', N'AJMJ'), (N'SYN', N'Syndic', 0, N'0', NULL);
-- En quelle qualité le tribunal est saisi et selon quelle procédure (QUALIF_JURIDICTION, QUALIF_PROCEDURE de RIG_DEV, lues le 31/12/2026), que PCOL-014 exige de chaque instance.
INSERT INTO pcol.QualiteJuridiction (Code, Libelle) VALUES (N'C1', N'TC formation collégial ordinaire'), (N'C2', N'TC formation collégial PC'), (N'C3', N'TC formation collégial dérogatoire'), (N'CJC', N'TC Juge Commissaire'), (N'CJD', N'TC Juge Délégué'), (N'CJR', N'TC juge rapporteur ou mise état'), (N'CP', N'Président TC sur requête'), (N'CR', N'TC en référé'), (N'PRE', N'Prévention');
INSERT INTO pcol.QualiteProcedure (Code, Libelle) VALUES (N'CN', N'contentieuse débats non publics'), (N'CP', N'contentieuse publicité des débats'), (N'CS', N'contentieuse sans débats'), (N'GD', N'gracieuse sans débats'), (N'GS', N'gracieuse sans débats'), (N'IP', N'procédure injonction de payer'), (N'PN', N'en matière PC débats non publics'), (N'PP', N'en matière PC publicité des débats'), (N'PRE', N'en matière Prévention'), (N'PS', N'en matière PC sans débats');
-- « K » et « 7 » : hors des listes de RIG_DEV, mais portes par ses 19 499 contestations de creances ; l'import les pose inactifs, sans libelle.
INSERT INTO pcol.QualiteJuridiction (Code, EstActif) VALUES (N'K', 0);
INSERT INTO pcol.QualiteProcedure (Code, EstActif) VALUES (N'7', 0);
-- Les etats d'une creance que les gestes ecrivent (ETAT_CREANCE de RIG_DEV) ; « 0 », « 2 » et « 6 » viennent de Jeux\Retires\PROC_ADDCREANCE.sql.
INSERT INTO pcol.EtatCreance (Code, EstActif) VALUES (N'1', 0), (N'3', 0), (N'4', 0), (N'5', 0);

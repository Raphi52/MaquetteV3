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

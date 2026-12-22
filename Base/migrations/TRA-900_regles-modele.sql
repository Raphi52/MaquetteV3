-- apres: TRA-021_interruptions
-- Regles du modele neuf (docs/reconstruction/modele-v3/regles.md) pour le schema tra (socle transverse), comme SOC-900, NUM-900 et EDI-900 pour
-- le leur : lot 33 du plan-78e3a1ea, 22/12/2026. TRA-021 est jouee (copie de dev partagee), donc figee : la conversion est ici. Banc
-- tests/ModeleV3Check.
--   types : 2 colonne(s) de 1 table(s) (2 varchar) : varchar(n) -> nvarchar(n). Aucun index ni contrainte ne les tient ; les lignes en
--   place (la derniere interruption de chaque demande) sont gardees.

-- tra.Interruption : NumeroDemande varchar(11) -> nvarchar(11), Agent varchar(35) -> nvarchar(35)
ALTER TABLE tra.Interruption ALTER COLUMN [NumeroDemande] nvarchar(11) NOT NULL;
ALTER TABLE tra.Interruption ALTER COLUMN [Agent] nvarchar(35) NOT NULL;

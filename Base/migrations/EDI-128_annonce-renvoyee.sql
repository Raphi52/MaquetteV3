-- EDI-128 : UNE ANNONCE REJETEE PUIS RENVOYEE A DEUX ENVOIS (lot 28 du plan-9ec7f16d, 24/12/2026).
-- apres: EDI-001_bodacc-transmission, EDI-900_regles-modele
--
-- edi.BodaccSource ne gardait qu'un envoi par annonce. Le partenaire en rejette une, l'agent la renvoie : elle repart, sous le meme numero, dans un autre bordereau (RIG v2, PROC_GESTBOD
-- puis BORENV). L'unicite porte donc aussi sur le bordereau : la meme annonce dans le meme bordereau reste impossible.
ALTER TABLE edi.BodaccSource DROP CONSTRAINT UQ_BodaccSource_RigId;
ALTER TABLE edi.BodaccSource ADD CONSTRAINT UQ_BodaccSource_RigId UNIQUE NONCLUSTERED (CodeEdi, CodeGreffe, RigId, IdBordereau);

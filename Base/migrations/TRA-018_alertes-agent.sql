-- apres: SOC-016
-- TRA-018 « Recevoir, lire et acquitter ses alertes sur l'accueil » (lot 3 du plan-78e3a1ea, 18/12/2026).
-- Les alertes adressees a un agent restent dans la table de RIG v2, recopiee telle quelle (v2.ALERTE_UTILISATEUR) : RIG v2 et la V3
-- les lisent et les acquittent au meme endroit. Lire une alerte, la remettre non lue ou la marquer traitee (acquitter) est un geste de
-- l'agent : il s'ecrit au journal des gestes du greffe, dans la transaction du geste (Serveur/Socle/Accueil/AlertesDesAgents.cs).
INSERT INTO soc.FamilleJournal (Famille, Libelle, Facturation, ConservationAns)
VALUES ('alerte-agent', 'Alerte adressee a un agent', 0, 6);

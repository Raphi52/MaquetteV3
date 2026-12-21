-- apres: SOC-016
-- TRA-015 et TRA-016 (plan « Reconstruction de RIG — phase 3 », lot 10, 19/12/2026) : les deux familles du journal des gestes que
-- leurs gestes ecrivent (soc.Journal exige une famille de soc.FamilleJournal, cle FK_Journal_Famille de SOC-016_gestes.sql).
--   « entreprise » : rapprocher, dissocier, corriger une entreprise (Serveur\Socle\Entreprises\GestesEntreprises.cs). Le rapprochement
--                    SUPPRIME l'entreprise rapprochee, comme RIG v2 : la ligne du journal garde sa fiche entiere et chaque ligne reportee.
--   « scanner »    : renommer, activer ou desactiver, supprimer un scanner du greffe (Serveur\Socle\Comptes\ScannersGreffe.cs).
-- Les postes d'un agent vont dans la famille « compte » (SOC-016), deja la. Conservation : les 6 ans par defaut de SOC-016 (a valider
-- par le referent Socle, SOC-016-T05) ; aucune ne touche la facturation.
-- Mode d'emploi : docs/reconstruction/transverse-entreprises-agents.md.

INSERT INTO soc.FamilleJournal (Famille, Libelle, Facturation, ConservationAns) VALUES
    ('entreprise', 'Entreprise du registre', 0, 6),
    ('scanner',    'Scanner du greffe',      0, 6);

-- apres: SOC-016_gestes
-- SOC-016 (suite) : un geste ecrit par JARVITEL se voit comme tel au journal des gestes (lot 7 du plan « Jarvitel agit dans RIG »,
-- plan-a1f4ec4b, 19/12/2026).
--
-- Jarvitel ecrit dans RIG par la porte de l'application de l'agent (Pont/PorteJarvitel.cs), avec l'identite, les droits et le greffe
-- de l'agent, et seulement apres son « Confirmer ». L'AUTEUR du geste reste donc l'agent (IdAgent, Agent) ; cette colonne dit en plus
-- qu'il est passe par Jarvitel, et par quel echange : le fil Autowin (« conv-123 », en-tete X-RigV3-Jarvitel, RoutesIdentite.FilJarvitel).
-- Vide pour un geste fait a la main. Le journal le lit « Prenom Nom (par Jarvitel) » (Serveur\Socle\Comptes\JournalGestes.cs).
ALTER TABLE soc.Journal ADD Jarvitel varchar(20) NULL;
GO

-- Seul un geste d'agent (source v3) passe par Jarvitel ; la recopie et le passage jamais.
ALTER TABLE soc.Journal ADD CONSTRAINT CK_Journal_Jarvitel CHECK (Jarvitel IS NULL OR (Source = 'v3' AND Jarvitel LIKE 'conv-[0-9]%'));

-- SOC-125 : LE MODELE DE LA LETTRE D'ENVOI des grosses et des expeditions, a cote des gabarits REDA (soc.GabaritReda, SOC-064 ; lot 25 du
-- plan-9ec7f16d, 24/12/2026). RIG v2 la fusionne depuis un .docx du serveur REDA (RigEditionLot2\REDA\LettreAccompagnementREDA.cs, _Init :
-- « LettreEnvoiAspose_<greffe>.docx » du dossier REDA_TEMPLATES_PATH, sinon « LettreEnvoiAspose.docx ») : aucune base ne le porte. Il est repris
-- avec les autres gabarits (Serveur\Socle\Editions\MinutesAudience.cs, GabaritsReda.ReprendreAsync) : TypeEdition « LettreEnvoi », un document
-- entier, donc une partie de plus que l'en-tete et la fin.
ALTER TABLE soc.GabaritReda DROP CONSTRAINT CK_GabaritReda_Partie;
ALTER TABLE soc.GabaritReda ADD CONSTRAINT CK_GabaritReda_Partie CHECK (Partie IN ('Entete', 'Fin', 'Corps'));

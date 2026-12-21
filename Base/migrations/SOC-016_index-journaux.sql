-- apres: SOC-005_journal, SOC-016_gestes
-- Les journaux grossissent a chaque geste de chaque agent ; SOC-016_gestes ne posait qu'un index, sur la
-- date (IX_Journal_Instant). Chaque recherche par ecran ou par auteur relisait donc le journal en entier.
-- Mesure de l'equipe sur une seule liste (LecteurDiligencesRcs.cs:72-81) : 2,1 s a 300 000 gestes,
-- 13,7 a 15,5 s a 3 millions. Relecture de la base du 21/12/2026.

-- « Cette ligne a-t-elle ete modifiee par cet ecran ? » : Ecran + Verbe + IdObjet, pour chaque ligne des
-- listes (LecteurInstanceJudiciaire, LecteurMesuresProvisoires, LecteurNouvelleInstance,
-- LecteurProceduresCollectives, LecteurBeneficiairesDossier, LecteurDiligencesRcs) ; le dernier passage
-- de l'automate sur chaque commande web (AutomateCommandesWeb.DerniersPassages, filtre aussi sur Famille,
-- d'ou l'INCLUDE) ; la demande mere d'un lot (EcrivainDepotsPcEnMasse, EcrivainInscriptionsEndettement),
-- qui ne lit plus le JSON que des creations de son ecran.
CREATE INDEX IX_Journal_Ecran ON soc.Journal (Ecran, Verbe, IdObjet) INCLUDE (Famille);

-- « Ce compte a-t-il deja agi ? » (ServiceComptes.AAgiAsync) cherche l'auteur dans les trois journaux,
-- par leur cle etrangere vers soc.Compte.
CREATE INDEX IX_Journal_Agent ON soc.Journal (IdAgent);
CREATE INDEX IX_JournalDroits_Auteur ON soc.JournalDroits (IdAuteur);
CREATE INDEX IX_EvenementTechnique_Auteur ON soc.EvenementTechnique (IdAuteur);

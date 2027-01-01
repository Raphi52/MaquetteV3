-- « Registre des procédures collectives » (LISTEPC de RIG v2, lot 39 du plan-9ec7f16d, 25/12/2026) : les demandes deja editees. Une editee, une commencee, une de 2004 dont le titre porte les marques d'alors (« &eaigu; »). Les gestes : Apres/PROC_LISTEPC.gestes.
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours) VALUES
    (3920001, ''D2600392001'', NULL, ''V'', ''LISTEPC'', ''20260103'', 0), (3920002, ''D2600392002'', NULL, ''Q'', ''LISTEPC'', ''20260102'', 0),
    (3920003, ''D0400392003'', NULL, ''V'', ''LISTEPC'', ''20040516'', 0);
INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_PARAMETRE_GENERATION) VALUES
    (3920001, 3920001, ''C'', ''registre des PC-1'', ''<PARAMETRES GREFFENOM="GREFFE" TITREETAT="Liste des 2 procédures collectives du 02/01/2026 au 02/01/2026 - Clôture&#xA;" />''),
    (3920003, 3920003, ''C'', ''registre des PC-1'', ''<PARAMETRES CLE="1" TITREETAT="Liste&amp;nbsp;des&amp;nbsp;proc&amp;eaigu;dures&amp;nbsp;dont&amp;nbsp;le&amp;nbsp;JCT&amp;nbsp;est&amp;nbsp;M.&amp;nbsp;ESSAI" />'');';

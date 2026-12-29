-- Jeu de LecteurEditionTarifs / EcrivainEditionTarifs (« Édition des tarifs », PROC_ARTEDITTARIF), lot 15 du plan-0b5d53ce (04/12/2026).
-- Les articles : ceux des autres jeux, deja au banc, qui couvrent le calcul d'Expresso (frmEditionTarif.frm:441-475) -- un principal avec
-- un debours (L15PR50 et sa charge L15DE01, PROC_ARTGESTION2.sql), un principal en deux versions (L13PR01, PROC_ARTICLE.sql), deux titres
-- composes (L6TI01 de Retires/PROC_TARIFS.sql, L15TI0 de PROC_ARTICLE.sql).
-- LES TRAITEMENTS que lisent les deux etats par processus (rcs.Traitement.CodesArticles : ce que l'import tire des six tables du moteur de RIG v2,
-- frmEditionTarif.frm:324-343 et :631-639) :
--   - L15PRA « Processus banc A du tarif » : son operation ajoute L15PR50 ;
--   - L15PRB « Processus banc B du tarif » : son operation ajoute L15PR50 et L13PR01.
-- Aucun processus n'ajoute les titres 26-RCREJ et 26-RCRET (PROC_IMMAT.sql) : leurs deux etats par processus sont vides, refuses
-- « Aucun élément trouvé » (PROC_ARTEDITTARIF.gestes) -- jumeau : L15PR50 et L13PR01 (Apres/PROC_ARTEDITTARIF.gestes).
INSERT INTO rcs.Traitement (Code, Libelle, CodesArticles) VALUES
    ('L15PRA', 'Processus banc A du tarif', 'L15PR50'),
    ('L15PRB', 'Processus banc B du tarif', 'L13PR01|L15PR50');

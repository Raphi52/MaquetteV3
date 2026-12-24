-- RCS-123 : LA FORME ET LA NATURE QU'UNE PIECE DONNE A L'ACTE DEPOSE (lot 23 du plan-9ec7f16d, 24/12/2026).
-- apres: RCS-005
--
-- RCS-005 les avait laissees de cote (« reglage de saisie que rien ne lit »). RIG v2 les recopie de l'abrege sur chaque acte : STC5 est une expedition (EXP) de statuts (STC),
-- AGO3 un extrait (ECC) d'assemblee ordinaire (AGO), ACTE un original (ORI). 505 des 743 pieces ont une forme, 536 une nature ; les 104 STC5 des immatriculations de
-- societes civiles depuis 2025 les portent toutes. L'import (Serveur/Import/ReglesRegistre.cs) les remplit ; une base deja importee les garde vides jusqu'a son prochain import.
ALTER TABLE rcs.TypeActe ADD FormePiece nvarchar(3) NULL;
ALTER TABLE rcs.TypeActe ADD NatureActe nvarchar(5) NULL;

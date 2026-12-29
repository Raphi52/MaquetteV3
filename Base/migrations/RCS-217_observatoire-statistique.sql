-- RCS-217 : CE QUE L'OBSERVATOIRE STATISTIQUE LIT ET QUE LE MODELE NEUF AVAIT LAISSE A LA V2 (lot 17 du plan-30d57fd7, 29/12/2026).
-- apres: RCS-005, REF-002, PCOL-002
--
-- Les requetes de RIG v2 (v2.CNG_REQUETES, Serveur/Socle/Echanges/ObservatoireActivite.cs) comptent les formalites faites sur la notification d'un autre greffe, rangent
-- les audiences par rubrique de l'observatoire, et le document porte le departement du greffe.
-- L'import (Serveur/Import/ReglesRegistre.cs, ReglesAudiences.cs, ReglesReferentiels.cs) les remplit ; une base deja importee les garde vides jusqu'a son prochain import.
ALTER TABLE rcs.Action ADD EstSurNotification bit NULL;
ALTER TABLE pcol.Chambre ADD RubriqueCng nvarchar(5) NULL;
ALTER TABLE pcol.Section ADD RubriqueCng nvarchar(5) NULL;
ALTER TABLE pcol.Cabinet ADD RubriqueCng nvarchar(5) NULL;
ALTER TABLE ref.Greffe ADD Departement nvarchar(2) NULL;

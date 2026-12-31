-- RCS-220 : LES VALEURS D'UNE EXCLUSION DE SURVEILLANCE (lot 20 du plan-30d57fd7, 31/12/2026).
-- apres: RCS-002
--
-- Un dossier exclu d'une surveillance d'Infogreffe l'est pour CE qui lui etait reproche : le jour ou Infogreffe signale autre chose,
-- l'exclusion tombe (IndicateursInfogreffe.cs, comme IndicateursSurveillances.SuppExclusionsModifiees de RIG v2). RCS-002 avait retire
-- ces deux valeurs, faute de lecteur ; le prochain import les remplit.
ALTER TABLE rcs.DiligenceExclue ADD
    ValeurExistante nvarchar(max) NULL,
    ValeurAttendue nvarchar(max) NULL;

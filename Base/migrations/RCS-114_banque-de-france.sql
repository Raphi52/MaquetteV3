-- apres: RCS-005_registre
-- RCS-114 -- LES ÉVÈNEMENTS DU REGISTRE POUR LA BANQUE DE FRANCE (lot 14 du plan-9ec7f16d, 23/12/2026).
-- Trois réglages de CODE_EVENEMENT_RCS que le correctif des avis « libellé inconnu » lit (EdiCorrEvnEdiBdfRcs.cs, « correction avis »,
-- Serveur/Socle/Echanges/CorrectifsBanqueDeFrance.cs) et que RCS-005 n'avait pas repris, faute de lecteur.
ALTER TABLE rcs.TypeEvenementRegistre ADD
    EstMarquantBanqueFrance bit NOT NULL CONSTRAINT DF_TypeEvenementRegistre_EstMarquantBanqueFrance DEFAULT 0,  -- R_CODEEVENEM_MARQUANT_BDF : l'évènement a ses lignes 27 et 28
    NumeroBanqueFrance nvarchar(5) NULL,                                                                       -- R_CODEEVENEM_NUM_BDF : son numéro dans la ligne 27
    AvecNarratifBanqueFrance bit NULL;                                                                         -- R_CODEEVENEM_NAR_BDF : la ligne 28 finit par le texte de la mention

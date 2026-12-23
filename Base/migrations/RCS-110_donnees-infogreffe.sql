-- Le jeu de donnees d'Infogreffe d'une surveillance (NATURE_DILIGENCE_INDICATEURS.NDILIND_IFG_DATARECORDS de la V2, JSON), que l'ecran des relances de RIG v2 lit dans la
-- base du greffe pour savoir quels dossiers relancer (SDEADPM, SDEADBE, SADIRPM, SDENODI, SFORMDIR). Lot 10 du plan-9ec7f16d, 23/12/2026.
-- Lu par Serveur/Socle/EcransGeneres/RechercheSurveillancesV2.Infogreffe.cs ; rempli par l'import (Serveur/Import/ReglesDiligencesRcs.cs).
-- apres: RCS-002_modele-cible
ALTER TABLE rcs.IndicateurNatureDiligence ADD DonneesInfogreffe nvarchar(max) NULL;

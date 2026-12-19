-- apres: EDI-068
-- EDI-065 : la memoire des statuts La Poste deja vus (lot 5 du plan-e9308773, 19/12/2026 : retours des LRAR Premium,
-- Serveur\Socle\Echanges\LrarRetours.cs). La V2 marque chaque statut traite dans COMMUN_RIG (SUIVI_ENVELOPPE.SVE_IS_NEW = 0,
-- CmdPlieuseRetourLaPosteEdiSortant.cs:99-128) ; la V3 n'ecrit pas dans le centre d'impression : un statut est « vu » s'il a deja
-- un flux POSTE_STATUTS (edi.FluxEntrant.RigId = SVE_ID_SUIVI_ENVELOPPE, table d'EDI-068, lot 8). Chaque page de statuts lue
-- cherche ses identifiants dans cet index (CodeEdi, RigId), tous greffes confondus.

CREATE INDEX IX_FluxEntrant_Statut ON edi.FluxEntrant (CodeEdi, RigId);

-- EDI-116 : LES ACCUSES ET LES RETOURS D'INFOGREFFE (lot 16 du plan-9ec7f16d, 23/12/2026).
-- apres: EDI-900
--
-- RIG v2 (base EDI) relie chaque fichier envoye a l'accuse de reception (AR) et au compte rendu de traitement (CT) recus, chaque fichier recu a l'accuse que le greffe
-- renvoie, et chaque demande a sa reponse : FICSOR_ID_FICENT_AR, FICSOR_DATE_RECEPTION_AR, FICSOR_ID_FICENT_CT, FICSOR_DATE_RECEPTION_CT, FICSOR_ETAT_TRAITEMENT_CT,
-- FICENT_ID_FICSOR_AR, FICENT_DATE_ENVOI_AR, FLUSOR_ID_FLUENT. Ecrits et lus par Serveur/Socle/Echanges/InfogreffeTransmissions.cs.
ALTER TABLE edi.FichierSortant ADD
    IdFichierAccuse       int           NULL CONSTRAINT FK_FichierSortant_FichierAccuse REFERENCES edi.FichierEntrant (Id),
    AccuseRecuLe          datetime2(3)  NULL,
    IdFichierCompteRendu  int           NULL CONSTRAINT FK_FichierSortant_FichierCompteRendu REFERENCES edi.FichierEntrant (Id),
    CompteRenduLe         datetime2(3)  NULL,
    EtatCompteRendu       nvarchar(2)   NULL CONSTRAINT CK_FichierSortant_EtatCompteRendu CHECK (EtatCompteRendu IN (N'TC', N'RP', N'RT'));
ALTER TABLE edi.FichierEntrant ADD
    IdAccuseEnvoye        int           NULL CONSTRAINT FK_FichierEntrant_AccuseEnvoye REFERENCES edi.FichierSortant (Id),
    AccuseEnvoyeLe        datetime2(3)  NULL;
ALTER TABLE edi.FluxSortant ADD
    IdFluxReponse         int           NULL CONSTRAINT FK_FluxSortant_FluxReponse REFERENCES edi.FluxEntrant (Id);
GO
CREATE INDEX IX_FichierSortant_IdFichierAccuse ON edi.FichierSortant (IdFichierAccuse);
CREATE INDEX IX_FichierSortant_IdFichierCompteRendu ON edi.FichierSortant (IdFichierCompteRendu);
CREATE INDEX IX_FichierSortant_Nom ON edi.FichierSortant (Nom);
CREATE INDEX IX_FichierEntrant_IdAccuseEnvoye ON edi.FichierEntrant (IdAccuseEnvoye);
CREATE INDEX IX_FluxSortant_IdFluxReponse ON edi.FluxSortant (IdFluxReponse);

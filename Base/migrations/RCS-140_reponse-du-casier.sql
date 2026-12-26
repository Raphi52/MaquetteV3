-- RCS-140 : LE DOCUMENT QUI PORTE LA REPONSE DU CASIER JUDICIAIRE (lot 40 du plan-9ec7f16d, 25/12/2026).
-- apres: RCS-011
--
-- RCS-011 l'avait laisse de cote (« numero de lot d'une reponse »). C'est le document classe en annexe de la formalite depuis RIG v2 2026.6.5 (CSRJD_GUID_REPONSE_B2), commun aux dirigeants d'une meme
-- formalite : un nouveau depot retrouve par lui l'annexe a remplacer. Repris a l'import (Serveur/Import/ReglesCasier.cs) ; vide sur une base deja importee : un nouveau depot y ajoute une annexe.
ALTER TABLE rcs.DemandeCasier ADD GuidReponse uniqueidentifier NULL;
GO
ALTER VIEW rcs.DemandeCasierNommee AS
SELECT d.Id, d.IdAction, d.IdEvenement, d.IdIdentite, i.IdPersonne, i.Patronyme, i.Prenoms, i.NomUsage, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance, i.DepartementNaissance,
       i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, d.IdAdresse, d.IdCompte, d.Ordre, d.Numero, d.Registre, d.Etat, d.Sexe, d.CommuneNaissance, d.NomPere, d.PrenomsPere,
       d.NomMere, d.PrenomsMere, d.CreeLe, d.EnvoyeeLe, d.RecueLe, d.RejeteeLe, d.CodesRejet, d.LibelleRejet, d.NumeroTransmission, d.EtatFnig, d.NumeroFnig, d.NumeroSource, d.GuidReponse
FROM rcs.DemandeCasier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite;

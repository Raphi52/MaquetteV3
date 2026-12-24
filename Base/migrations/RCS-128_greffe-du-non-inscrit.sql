-- RCS-128 : LE GREFFE OU UN NON-INSCRIT EST LUI-MEME IMMATRICULE (NINSC_CODE_GREFFE ; lot 28 du plan-9ec7f16d, 24/12/2026).
-- apres: RCS-007, RCS-010
--
-- Une societe suivie ici pour sa procedure peut etre immatriculee dans un autre greffe : elle n'a pas de numero de gestion ici, mais RIG v2 la publie au BODACC avec son RCS et la
-- ville de ce greffe, jamais « non inscrit » (GenerationXml.cs, GenererInscriptionRCS). RCS-007 avait laisse la colonne de cote (« lue par aucun ecran de la V3 ») : 102 annonces de
-- procedure collective depuis 2025 en ont besoin. 618 non-inscrits de RIG_DEV sur 36 425 la portent, tous avec un code de ref.Greffe.
-- L'import (Serveur/Import/ReglesNonInscrits.cs) la remplit ; une base deja importee la garde vide jusqu'a son prochain import.
ALTER TABLE rcs.Dossier ADD CodeGreffe nvarchar(4) NULL CONSTRAINT FK_Dossier_CodeGreffe REFERENCES ref.Greffe (Code);
GO
CREATE INDEX IX_Dossier_CodeGreffe ON rcs.Dossier (CodeGreffe);
GO
ALTER VIEW rcs.NonInscrit AS
SELECT d.NumeroNonInscrit AS Id, d.Id AS IdDossier, d.IdIdentite, d.NumeroGestion AS Numero, d.Siren, d.TypeRcs, d.MotifNonInscrit, d.EstPrincipal, d.DateRadiation, d.ModifieLe,
       CONVERT(bit, CASE WHEN m.IdDossier IS NULL THEN 0 ELSE 1 END) AS EstMorale, i.IdAdresse, i.Civilite, i.Denomination, i.Sigle, i.FormeJuridique, i.NomCommercial, i.Enseigne,
       i.Patronyme, i.NomUsage, i.Prenoms, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance, i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance,
       i.Nationalite, m.MontantCapital, m.MonnaieCapital, d.CodeGreffe
FROM rcs.Dossier AS d
LEFT JOIN rcs.DossierMorale AS m ON m.IdDossier = d.Id
LEFT JOIN rcs.DossierPhysique AS p ON p.IdDossier = d.Id
LEFT JOIN rcs.Identite AS i ON i.Id = COALESCE(m.IdIdentite, p.IdIdentite)
WHERE d.Genre = N'NonInscrit';

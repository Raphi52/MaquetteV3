-- apres: RCS-005_registre
-- RCS-006 -- LES INSCRITS (lot 26 du plan-ed72ac5b, 23/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.1, explique dans personnes.md).
--   Une societe ou un commercant inscrit : ce qu'il DECLARE au registre (ses noms, son etat civil) est une identite de sa personne (rcs.Identite), sa vie sociale ou sa
--   situation est sur son dossier. Remplacent INSCRIT_PM, CAPITAL, INSCRIT_PP, INSAISISSABILITE et CODE_DUREE_SOCIETE de RIG v2.
--     rcs.DossierMorale / rcs.DossierPhysique : une ligne par dossier, sa cle est celle du dossier (prolongement un-a-un). Le capital est sur la societe.
--   Le nom declare n'est pas toujours celui que le greffe donne a la personne (rcs.Dossier.IdIdentite, tire d'ENTREPRISE) : le Kbis imprime le premier, l'entete
--   d'un ecran le second. Les deux sont des identites de LA MEME personne.
--   Deux vues les lisent d'un coup, inscrit et identite : rcs.InscritMoral, rcs.InscritPhysique. Une vue ne s'ecrit pas : PersonnesRcs.cs ecrit les identites.

CREATE TABLE rcs.DureeSociete (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_DureeSociete PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_DureeSociete_EstActif DEFAULT 1
);

-- Ce qu'une personne declare de plus au registre : son etat civil complet, ou les autres noms de la societe.
ALTER TABLE rcs.Identite ADD
    Prenoms nvarchar(100) NULL,                 -- tous ceux de l'etat civil ; Prenom est celui dont elle use
    Pseudonyme nvarchar(100) NULL,
    PrenomPseudonyme nvarchar(100) NULL,
    Surnom nvarchar(100) NULL,
    NaissanceNonControlee nvarchar(4) NULL,     -- une date de naissance inconnue du jour ou du mois, telle que saisie
    LieuNaissance nvarchar(100) NULL,
    DepartementNaissance nvarchar(3) NULL,
    ArrondissementNaissance nvarchar(2) NULL,
    PaysNaissance nvarchar(3) NULL CONSTRAINT FK_Identite_PaysNaissance REFERENCES ref.Pays (Code),
    Nationalite nvarchar(35) NULL CONSTRAINT FK_Identite_Nationalite REFERENCES ref.Nationalite (Code),
    SecondeNationalite nvarchar(35) NULL CONSTRAINT FK_Identite_SecondeNationalite REFERENCES ref.Nationalite (Code),
    TypePieceIdentite nvarchar(5) NULL CONSTRAINT FK_Identite_TypePieceIdentite REFERENCES ref.PieceIdentite (Code),
    DatePieceIdentite date NULL,
    NumeroPieceIdentite nvarchar(35) NULL,
    DenominationStatuts nvarchar(max) NULL,
    DenominationAbregee nvarchar(35) NULL,
    NomCommercial nvarchar(2048) NULL,
    Enseigne nvarchar(512) NULL;
GO
CREATE INDEX IX_Identite_PaysNaissance ON rcs.Identite (PaysNaissance);
CREATE INDEX IX_Identite_Nationalite ON rcs.Identite (Nationalite);
CREATE INDEX IX_Identite_SecondeNationalite ON rcs.Identite (SecondeNationalite);
CREATE INDEX IX_Identite_TypePieceIdentite ON rcs.Identite (TypePieceIdentite);

-- INSCRIT_PM et CAPITAL
CREATE TABLE rcs.DossierMorale (
    IdDossier int NOT NULL CONSTRAINT PK_DossierMorale PRIMARY KEY CONSTRAINT FK_DossierMorale_Dossier REFERENCES rcs.Dossier (Id),
    IdIdentite int NOT NULL CONSTRAINT FK_DossierMorale_Identite REFERENCES rcs.Identite (Id),
    EstAssocieUnique bit NOT NULL CONSTRAINT DF_DossierMorale_EstAssocieUnique DEFAULT 0,
    EstSansDuree bit NULL,
    Duree tinyint NULL,
    DureeSociete nvarchar(5) NULL CONSTRAINT FK_DossierMorale_DureeSociete REFERENCES rcs.DureeSociete (Code),
    DateExpiration date NULL,
    ClotureStatutaire nvarchar(4) NULL,         -- « 3112 » : le jour et le mois
    DelaiAssemblee smallint NULL,
    EstDissoute bit NOT NULL CONSTRAINT DF_DossierMorale_EstDissoute DEFAULT 0,
    DateDissolution datetime2(3) NULL,
    DateFormaliteDissolution datetime2(3) NULL,
    DateFinProrogation date NULL,
    JournalAnnonces nvarchar(5) NULL,
    DateAnnonceDissolution date NULL,
    LieuLiquidation nvarchar(5) NULL CONSTRAINT CK_DossierMorale_LieuLiquidation CHECK (LieuLiquidation IN (N'A', N'L', N'S')),
    IdAdresseLiquidation int NULL CONSTRAINT FK_DossierMorale_AdresseLiquidation REFERENCES rcs.Adresse (Id),
    DateLiquidation date NULL,
    DateTransfertPatrimoine date NULL,
    AncienneDenomination nvarchar(max) NULL,
    AncienSigle nvarchar(128) NULL,
    EstAmbulantCessation bit NOT NULL CONSTRAINT DF_DossierMorale_EstAmbulantCessation DEFAULT 0,
    EstRadieeSansSalarie bit NOT NULL CONSTRAINT DF_DossierMorale_EstRadieeSansSalarie DEFAULT 0,
    EstRadieeAvecSalarie bit NOT NULL CONSTRAINT DF_DossierMorale_EstRadieeAvecSalarie DEFAULT 0,
    PublicationBodacc tinyint NULL,
    EstSansDirigeant bit NOT NULL CONSTRAINT DF_DossierMorale_EstSansDirigeant DEFAULT 0,
    EstEconomieSociale bit NOT NULL CONSTRAINT DF_DossierMorale_EstEconomieSociale DEFAULT 0,
    EstCotee bit NOT NULL CONSTRAINT DF_DossierMorale_EstCotee DEFAULT 0,
    EstMission bit NOT NULL CONSTRAINT DF_DossierMorale_EstMission DEFAULT 0,
    DateEffetMission date NULL,
    ChoixStatuts nvarchar(1) NULL,
    StatutLegal nvarchar(60) NULL,
    NumeroRna nvarchar(10) NULL,
    EstCapitalVariable bit NULL,                -- NULL : aucun capital declare
    MontantCapital decimal(19,4) NULL,
    MonnaieCapital nvarchar(3) NULL CONSTRAINT FK_DossierMorale_MonnaieCapital REFERENCES ref.Monnaie (Code),
    CapitalMinimum decimal(19,4) NULL,
    CapitalMaximum decimal(19,4) NULL,
    DateEffetCapital date NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DossierMorale_IdV2 ON rcs.DossierMorale (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DossierMorale_IdIdentite ON rcs.DossierMorale (IdIdentite);
CREATE INDEX IX_DossierMorale_DureeSociete ON rcs.DossierMorale (DureeSociete);
CREATE INDEX IX_DossierMorale_IdAdresseLiquidation ON rcs.DossierMorale (IdAdresseLiquidation);
CREATE INDEX IX_DossierMorale_MonnaieCapital ON rcs.DossierMorale (MonnaieCapital);

-- INSCRIT_PP
CREATE TABLE rcs.DossierPhysique (
    IdDossier int NOT NULL CONSTRAINT PK_DossierPhysique PRIMARY KEY CONSTRAINT FK_DossierPhysique_Dossier REFERENCES rcs.Dossier (Id),
    IdIdentite int NOT NULL CONSTRAINT FK_DossierPhysique_Identite REFERENCES rcs.Identite (Id),
    IdAdresseDomicile int NULL CONSTRAINT FK_DossierPhysique_AdresseDomicile REFERENCES rcs.Adresse (Id),
    EstConjointCollaborateur bit NOT NULL CONSTRAINT DF_DossierPhysique_EstConjointCollaborateur DEFAULT 0,
    EstConjointSalarie bit NOT NULL CONSTRAINT DF_DossierPhysique_EstConjointSalarie DEFAULT 0,
    EstSousTutelle bit NOT NULL CONSTRAINT DF_DossierPhysique_EstSousTutelle DEFAULT 0,
    EstSousCuratelle bit NOT NULL CONSTRAINT DF_DossierPhysique_EstSousCuratelle DEFAULT 0,
    EstForain bit NOT NULL CONSTRAINT DF_DossierPhysique_EstForain DEFAULT 0,
    EstCessationDeces bit NULL,
    DateFinEmploi date NULL,
    CodeInsaisissabilite nvarchar(1) NULL CONSTRAINT CK_DossierPhysique_CodeInsaisissabilite CHECK (CodeInsaisissabilite IN (N'1', N'2', N'3', N'4')),
    LieuInsaisissabilite nvarchar(35) NULL,
    InsaisissabiliteResidence nvarchar(1) NULL,
    LieuInsaisissabiliteResidence nvarchar(100) NULL,
    LieuRenonciationAutresBiens nvarchar(500) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DossierPhysique_IdV2 ON rcs.DossierPhysique (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DossierPhysique_IdIdentite ON rcs.DossierPhysique (IdIdentite);
CREATE INDEX IX_DossierPhysique_IdAdresseDomicile ON rcs.DossierPhysique (IdAdresseDomicile);

-- INSAISISSABILITE : une declaration d'insaisissabilite d'autres biens fonciers que la residence.
CREATE TABLE rcs.Insaisissabilite (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Insaisissabilite PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Insaisissabilite_DossierPhysique REFERENCES rcs.DossierPhysique (IdDossier),
    LieuPublication nvarchar(35) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Insaisissabilite_IdV2 ON rcs.Insaisissabilite (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Insaisissabilite_IdDossier ON rcs.Insaisissabilite (IdDossier);
GO
-- IdInscrit : le numero que visent encore l'entourage, les noms de domaine et les situations matrimoniales de RIG v2 (lots 26 et 27) ; ne sert a rien d'autre.
CREATE VIEW rcs.InscritMoral AS
SELECT m.IdDossier, ISNULL(m.IdV2, m.IdDossier) AS IdInscrit, m.IdIdentite, i.IdPersonne,
       i.Denomination, i.DenominationStatuts, i.DenominationAbregee, i.Sigle, i.NomCommercial, i.Enseigne, i.FormeJuridique, i.Nationalite, i.SecondeNationalite,
       m.EstAssocieUnique, m.EstSansDuree, m.Duree, m.DureeSociete, m.DateExpiration, m.ClotureStatutaire, m.DelaiAssemblee, m.EstDissoute, m.DateDissolution,
       m.DateFormaliteDissolution, m.DateFinProrogation, m.JournalAnnonces, m.DateAnnonceDissolution, m.LieuLiquidation, m.IdAdresseLiquidation, m.DateLiquidation,
       m.DateTransfertPatrimoine, m.AncienneDenomination, m.AncienSigle, m.EstAmbulantCessation, m.EstRadieeSansSalarie, m.EstRadieeAvecSalarie, m.PublicationBodacc,
       m.EstSansDirigeant, m.EstEconomieSociale, m.EstCotee, m.EstMission, m.DateEffetMission, m.ChoixStatuts, m.StatutLegal, m.NumeroRna,
       m.EstCapitalVariable, m.MontantCapital, m.MonnaieCapital, m.CapitalMinimum, m.CapitalMaximum, m.DateEffetCapital
FROM rcs.DossierMorale AS m JOIN rcs.Identite AS i ON i.Id = m.IdIdentite JOIN rcs.Dossier AS d ON d.Id = m.IdDossier AND d.Genre = N'Rcs';
GO
CREATE VIEW rcs.InscritPhysique AS
SELECT p.IdDossier, ISNULL(p.IdV2, p.IdDossier) AS IdInscrit, p.IdIdentite, i.IdPersonne, p.IdAdresseDomicile,
       i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.Prenom, i.Pseudonyme, i.PrenomPseudonyme, i.Surnom, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance,
       i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, i.NomCommercial, i.Enseigne,
       p.EstConjointCollaborateur, p.EstConjointSalarie, p.EstSousTutelle, p.EstSousCuratelle, p.EstForain, p.EstCessationDeces, p.DateFinEmploi,
       p.CodeInsaisissabilite, p.LieuInsaisissabilite, p.InsaisissabiliteResidence, p.LieuInsaisissabiliteResidence, p.LieuRenonciationAutresBiens
FROM rcs.DossierPhysique AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite JOIN rcs.Dossier AS d ON d.Id = p.IdDossier AND d.Genre = N'Rcs';

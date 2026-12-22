-- apres: REF-001_referentiels, PCOL-001_audiences, SOC-001_comptes, SOC-013_preferences, SOC-900_regles-modele
-- REF-002 -- LES REFERENTIELS AU MODELE CIBLE (lot 16 du plan-ed72ac5b, 22/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md §§ 2.3, 4.18 et 6).
-- REF-001 avait renomme les tables V2 une pour une. Ici :
--   1. les 23 listes de codes prennent leur forme unique : Code (cle primaire, sans Id ni IdV2 : le code V2 EST l'identifiant), Libelle,
--      LibelleAbrege, LibelleEdition, LibelleDeveloppe, Ordre, EstActif ; une colonne de plus seulement si le code V3 la lit ;
--   2. les 7 autres tables gardent leurs colonnes lues. Ce qui n'est pas repris, et pourquoi : ReglesReferentiels.cs (Ecartees), colonne par colonne ;
--   3. Commune, GreffierAssermente, MenuOngletSousMenu et MenuSousMenuProcessus prennent l'identifiant V2 pour Id, comme l'import : une table encore
--      en v2 (v2.COMPOSITION.CMPST_ID_GRASS) et une table neuve designent alors le greffier par le meme numero. Le greffier designe son agent par
--      une cle etrangere (IdCompte) au lieu du numero d'utilisateur de RIG v2 ;
--   4. huit tables que le modele cible laisse en archive sont retirees, et ref.TitreSiegeant (deux codes, bornes par un CHECK quand pcol.Siege
--      naitra) ; ref.ParametreUtilisateur rejoint soc.Preference (les favoris des requetes, une preference en JSON par agent).
-- Les lignes en place sont gardees : copiees dans des tables temporaires, la table refaite, puis reecrites. Un lot GO separe la nouvelle table de
-- son remplissage : SQL Server lirait encore les anciennes colonnes.

-- Les favoris des requetes (« ProcRequetes_Fav_NN » = « id;libelle », une ligne par favori) : une preference par agent, dans l'ordre NN.
INSERT INTO soc.Preference (IdCompte, Nom, Valeur)
SELECT c.Id, N'FavorisRequetes',
       (SELECT CAST(LEFT(f.Valeur, CHARINDEX(N';', f.Valeur) - 1) AS int) AS id, SUBSTRING(f.Valeur, CHARINDEX(N';', f.Valeur) + 1, 4000) AS libelle
        FROM ref.ParametreUtilisateur AS f
        WHERE f.IdUtilisateurV2 = c.IdV2 AND f.Nom LIKE N'ProcRequetes[_]Fav[_]%' AND TRY_CAST(LEFT(f.Valeur, NULLIF(CHARINDEX(N';', f.Valeur), 0) - 1) AS int) IS NOT NULL
        ORDER BY f.Nom FOR JSON PATH)
FROM soc.Compte AS c
WHERE EXISTS (SELECT 1 FROM ref.ParametreUtilisateur AS f
              WHERE f.IdUtilisateurV2 = c.IdV2 AND f.Nom LIKE N'ProcRequetes[_]Fav[_]%' AND TRY_CAST(LEFT(f.Valeur, NULLIF(CHARINDEX(N';', f.Valeur), 0) - 1) AS int) IS NOT NULL)
  AND NOT EXISTS (SELECT 1 FROM soc.Preference AS p WHERE p.IdCompte = c.Id AND p.Nom = N'FavorisRequetes');

-- Les lignes en place, mises de cote.
SELECT * INTO #Civilite FROM ref.Civilite;
SELECT * INTO #TypeGreffe FROM ref.TypeGreffe;
SELECT * INTO #TypeVoie FROM ref.TypeVoie;
SELECT * INTO #Pays FROM ref.Pays;
SELECT * INTO #Monnaie FROM ref.Monnaie;
SELECT * INTO #Greffe FROM ref.Greffe;
SELECT * INTO #AncienCodeGreffe FROM ref.AncienCodeGreffe;
SELECT * INTO #FormeJuridique FROM ref.FormeJuridique;
SELECT * INTO #Nationalite FROM ref.Nationalite;
SELECT * INTO #CategorieJuridique FROM ref.CategorieJuridique;
SELECT * INTO #TypeAdresse FROM ref.TypeAdresse;
SELECT * INTO #Calendrier FROM ref.Calendrier;
SELECT * INTO #CodeNaf FROM ref.CodeNaf;
SELECT * INTO #CodeApe FROM ref.CodeApe;
SELECT * INTO #CodeSituation FROM ref.CodeSituation;
SELECT * INTO #Departement FROM ref.Departement;
SELECT * INTO #Statut FROM ref.Statut;
SELECT * INTO #StatutLocal FROM ref.StatutLocal;
SELECT * INTO #QualificationProfession FROM ref.QualificationProfession;
SELECT * INTO #PieceIdentite FROM ref.PieceIdentite;
SELECT * INTO #SensDateEntourage FROM ref.SensDateEntourage;
SELECT * INTO #Entite FROM ref.Entite;
SELECT * INTO #MenuSousMenu FROM ref.MenuSousMenu;
SELECT * INTO #Commune FROM ref.Commune;
SELECT * INTO #InformationGreffe FROM ref.InformationGreffe;
SELECT * INTO #GreffierAssermente FROM ref.GreffierAssermente;
SELECT * INTO #DateTravail FROM ref.DateTravail;
SELECT * INTO #MenuOnglet FROM ref.MenuOnglet;
SELECT * INTO #MenuOngletSousMenu FROM ref.MenuOngletSousMenu;
SELECT * INTO #MenuSousMenuProcessus FROM ref.MenuSousMenuProcessus;

-- L'identifiant V2 pour Id ; une ligne creee en V3 (sans IdV2) recoit un numero apres le dernier.
SELECT x.Id, ISNULL(x.IdV2, ISNULL((SELECT MAX(m.IdV2) FROM #Commune AS m), 0) + ROW_NUMBER() OVER (PARTITION BY CASE WHEN x.IdV2 IS NULL THEN 1 END ORDER BY x.Id)) AS NouvelId INTO #NouvelCommune FROM #Commune AS x;
SELECT x.Id, ISNULL(x.IdV2, ISNULL((SELECT MAX(m.IdV2) FROM #GreffierAssermente AS m), 0) + ROW_NUMBER() OVER (PARTITION BY CASE WHEN x.IdV2 IS NULL THEN 1 END ORDER BY x.Id)) AS NouvelId INTO #NouvelGreffierAssermente FROM #GreffierAssermente AS x;
SELECT x.Id, ISNULL(x.IdV2, ISNULL((SELECT MAX(m.IdV2) FROM #MenuOngletSousMenu AS m), 0) + ROW_NUMBER() OVER (PARTITION BY CASE WHEN x.IdV2 IS NULL THEN 1 END ORDER BY x.Id)) AS NouvelId INTO #NouvelMenuOngletSousMenu FROM #MenuOngletSousMenu AS x;
SELECT x.Id, ISNULL(x.IdV2, ISNULL((SELECT MAX(m.IdV2) FROM #MenuSousMenuProcessus AS m), 0) + ROW_NUMBER() OVER (PARTITION BY CASE WHEN x.IdV2 IS NULL THEN 1 END ORDER BY x.Id)) AS NouvelId INTO #NouvelMenuSousMenuProcessus FROM #MenuSousMenuProcessus AS x;

-- Les audiences suivent leur greffier (leur cle etrangere est reposee par PCOL-002).
ALTER TABLE pcol.Audience DROP CONSTRAINT FK_Audience_GreffierAssermente;
ALTER TABLE pcol.AudienceSupprimee DROP CONSTRAINT FK_AudienceSupprimee_GreffierAssermente;
UPDATE a SET IdGreffierAssermente = n.NouvelId FROM pcol.Audience AS a JOIN #NouvelGreffierAssermente AS n ON n.Id = a.IdGreffierAssermente;
UPDATE a SET IdGreffierAssermente = n.NouvelId FROM pcol.AudienceSupprimee AS a JOIN #NouvelGreffierAssermente AS n ON n.Id = a.IdGreffierAssermente;

-- Les tables qui en visent d'autres d'abord.
DROP TABLE ref.MenuSousMenuProcessus, ref.MenuOngletSousMenu, ref.MenuSousMenu, ref.MenuOnglet, ref.InformationGreffe, ref.AncienCodeGreffe,
           ref.GreffierAssermente, ref.Commune, ref.Greffe;
DROP TABLE ref.Civilite, ref.TypeGreffe, ref.TypeVoie, ref.Pays, ref.Monnaie, ref.FormeJuridique,
           ref.Nationalite, ref.CategorieJuridique, ref.TypeAdresse, ref.Calendrier, ref.CodeNaf, ref.CodeApe,
           ref.CodeSituation, ref.Departement, ref.Statut, ref.StatutLocal, ref.QualificationProfession, ref.PieceIdentite,
           ref.SensDateEntourage, ref.Entite, ref.DateTravail;
-- Hors du modele cible (modele-cible.md § 6).
DROP TABLE ref.ParametreUtilisateur, ref.EtatInformation, ref.TrancheEffectifInsee, ref.Localisation, ref.ParametreReference,
           ref.Partenaire, ref.TitreSiegeant, ref.TypeComplementVoie, ref.TypeLiaisonSecondeAdresse, ref.TypeMot;
GO

CREATE TABLE ref.Civilite (
    Code nvarchar(7) NOT NULL CONSTRAINT PK_Civilite PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Civilite_EstActif DEFAULT 1,
    EstToujoursPersonnePhysique bit NOT NULL CONSTRAINT DF_Civilite_EstToujoursPersonnePhysique DEFAULT 0,
    EstToujoursPersonneMorale bit NOT NULL CONSTRAINT DF_Civilite_EstToujoursPersonneMorale DEFAULT 0,
    EstSexeMasculin bit NOT NULL CONSTRAINT DF_Civilite_EstSexeMasculin DEFAULT 0,
    EstSexeFeminin bit NOT NULL CONSTRAINT DF_Civilite_EstSexeFeminin DEFAULT 0,
    PolitesseSimple nvarchar(128) NULL,
    CodeInfogreffe nvarchar(15) NULL
);

CREATE TABLE ref.TypeGreffe (
    Code nvarchar(15) NOT NULL CONSTRAINT PK_TypeGreffe PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeGreffe_EstActif DEFAULT 1,
    NomGreffeMinuscule nvarchar(100) NULL,
    NomGreffeMajuscule nvarchar(100) NULL,
    NomTribunalMinuscule nvarchar(100) NULL,
    NomTribunalMajuscule nvarchar(100) NULL,
    TypeTribunalBodacc nvarchar(100) NULL
);

CREATE TABLE ref.TypeVoie (
    Code nvarchar(4) NOT NULL CONSTRAINT PK_TypeVoie PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeVoie_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(15) NULL
);

CREATE TABLE ref.Pays (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_Pays PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Pays_EstActif DEFAULT 1,
    CodeDeuxLettres nvarchar(2) NULL,
    EstCee bit NULL,
    MajusculeSansAccent nvarchar(200) NULL,
    CodeNfeaiEmission nvarchar(38) NULL,
    CodeInfogreffe nvarchar(15) NULL
);

CREATE TABLE ref.Monnaie (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_Monnaie PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Monnaie_EstActif DEFAULT 1,
    LibelleMajuscule nvarchar(250) NULL,
    Symbole nvarchar(5) NULL,
    CodeInfogreffe nvarchar(15) NULL
);

CREATE TABLE ref.Greffe (
    Code nvarchar(4) NOT NULL CONSTRAINT PK_Greffe PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Greffe_EstActif DEFAULT 1,
    TypeGreffe nvarchar(15) NULL,
    NomGreffe nvarchar(128) NULL,
    Nom nvarchar(70) NULL,
    NomTribunal nvarchar(128) NULL,
    Ville nvarchar(35) NULL,
    NumeroVoie nvarchar(15) NULL,
    ComplementNumero nvarchar(7) NULL,
    TypeVoie nvarchar(4) NULL,
    NomVoie nvarchar(35) NULL,
    SuiteAdresse nvarchar(max) NULL,
    BoitePostale nvarchar(7) NULL,
    CodePostal nvarchar(9) NULL,
    LocalitePostale nvarchar(35) NULL,
    Cedex nvarchar(3) NULL,
    Pays nvarchar(3) NULL,
    Monnaie nvarchar(3) NULL,
    TauxTva decimal(9,4) NULL,
    PiedPageLigne1 nvarchar(max) NULL,
    PiedPageLigne2 nvarchar(max) NULL,
    PiedPageLigne3 nvarchar(max) NULL,
    ANotificationEdiPc bit NOT NULL CONSTRAINT DF_Greffe_ANotificationEdiPc DEFAULT 0,
    CodeInfogreffe nvarchar(15) NULL,
    CodeGreffeBodacc nvarchar(4) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_Greffe_Etat CHECK (Etat LIKE N'[0-9A-Z]')  -- « 0 » : greffe ferme, hors des listes de choix
);

CREATE TABLE ref.AncienCodeGreffe (
    Code nvarchar(4) NOT NULL CONSTRAINT PK_AncienCodeGreffe PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_AncienCodeGreffe_EstActif DEFAULT 1,
    NouveauCode nvarchar(4) NULL
);

CREATE TABLE ref.FormeJuridique (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_FormeJuridique PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_FormeJuridique_EstActif DEFAULT 1,
    AbregeFrancais nvarchar(16) NULL,
    LibelleExhaustif nvarchar(128) NULL,
    EstMasculin bit NULL,
    FileNumeroGestion nvarchar(1) NULL,
    AComptaC bit NULL,
    AVerificationCapital bit NOT NULL CONSTRAINT DF_FormeJuridique_AVerificationCapital DEFAULT 0,
    DcaObligatoire nvarchar(1) NULL CONSTRAINT CK_FormeJuridique_DcaObligatoire CHECK (DcaObligatoire IN (N'0', N'1', N'2', N'3')),
    ADelaiTenueAgoVariable bit NOT NULL CONSTRAINT DF_FormeJuridique_ADelaiTenueAgoVariable DEFAULT 0,
    CompatibilitePiece nvarchar(1) NULL,
    TypeBeneficiaire tinyint NULL,
    SiegeEtranger nvarchar(1) NULL,
    CodeNfeaiReception nvarchar(64) NULL,
    CodeInfogreffe nvarchar(15) NULL
);

CREATE TABLE ref.Nationalite (
    Code nvarchar(35) NOT NULL CONSTRAINT PK_Nationalite PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Nationalite_EstActif DEFAULT 1,
    LibelleMajuscule nvarchar(250) NULL,
    CodeInfogreffe nvarchar(15) NULL
);

CREATE TABLE ref.CategorieJuridique (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_CategorieJuridique PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CategorieJuridique_EstActif DEFAULT 1
);

CREATE TABLE ref.TypeAdresse (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeAdresse PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeAdresse_EstActif DEFAULT 1,
    EstAncienEtablissement bit NOT NULL CONSTRAINT DF_TypeAdresse_EstAncienEtablissement DEFAULT 0
);

CREATE TABLE ref.Calendrier (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_Calendrier PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Calendrier_EstActif DEFAULT 1,
    CodeEvenementProcedureCreation nvarchar(10) NOT NULL CONSTRAINT DF_Calendrier_CodeEvenementProcedureCreation DEFAULT N'MCAL'
);

CREATE TABLE ref.CodeNaf (
    Code nvarchar(6) NOT NULL CONSTRAINT PK_CodeNaf PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CodeNaf_EstActif DEFAULT 1
);

CREATE TABLE ref.CodeApe (
    Code nvarchar(4) NOT NULL CONSTRAINT PK_CodeApe PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CodeApe_EstActif DEFAULT 1
);

CREATE TABLE ref.CodeSituation (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_CodeSituation PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CodeSituation_EstActif DEFAULT 1
);

CREATE TABLE ref.Departement (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_Departement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Departement_EstActif DEFAULT 1,
    NomMinuscule nvarchar(35) NULL
);

CREATE TABLE ref.Statut (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_Statut PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Statut_EstActif DEFAULT 1
);

CREATE TABLE ref.StatutLocal (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_StatutLocal PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_StatutLocal_EstActif DEFAULT 1
);

CREATE TABLE ref.QualificationProfession (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_QualificationProfession PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_QualificationProfession_EstActif DEFAULT 1
);

CREATE TABLE ref.PieceIdentite (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_PieceIdentite PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_PieceIdentite_EstActif DEFAULT 1
);

CREATE TABLE ref.SensDateEntourage (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_SensDateEntourage PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_SensDateEntourage_EstActif DEFAULT 1
);

CREATE TABLE ref.Entite (
    Code nvarchar(16) NOT NULL CONSTRAINT PK_Entite PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Entite_EstActif DEFAULT 1,
    TeteDeBranche nvarchar(20) NULL
);

CREATE TABLE ref.MenuSousMenu (
    Code nvarchar(40) NOT NULL CONSTRAINT PK_MenuSousMenu PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MenuSousMenu_EstActif DEFAULT 1
);

CREATE TABLE ref.Commune (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Commune PRIMARY KEY,
    Nom nvarchar(50) NULL,
    NomMajuscule nvarchar(50) NULL,
    NomMinuscule nvarchar(50) NULL,
    CodePostal nvarchar(6) NULL,
    CodeInsee nvarchar(6) NULL,
    CodeGreffe nvarchar(4) NULL,
    Departement nvarchar(3) NULL,
    Arrondissement nvarchar(2) NULL,
    LocalitePostale nvarchar(35) NULL,
    EstPerime bit NOT NULL CONSTRAINT DF_Commune_EstPerime DEFAULT 0,
    ACourrierCjn bit NOT NULL CONSTRAINT DF_Commune_ACourrierCjn DEFAULT 0,
    IdV2 int NULL
);

CREATE TABLE ref.InformationGreffe (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_InformationGreffe PRIMARY KEY,
    CodeGreffe nvarchar(4) NOT NULL,
    LigneAdresse nvarchar(70) NULL,
    CodePostal nvarchar(10) NULL,
    Ville nvarchar(70) NULL,
    SiteLocal nvarchar(70) NULL,
    CodeGreffePourAdresse nvarchar(4) NULL,
    CiviliteTgi nvarchar(7) NULL,
    NomTgi nvarchar(40) NULL,
    AdresseTgi nvarchar(70) NULL,
    NomCompletCourAppel nvarchar(100) NULL,
    AdresseCourAppel nvarchar(250) NULL,
    LrarRaisonSociale nvarchar(100) NULL,
    LrarSiteDepot nvarchar(100) NULL,
    LrarNumeroCoclico nvarchar(30) NULL,
    LrarNumeroCompteSuivi nvarchar(30) NULL,
    CourrielRcs nvarchar(70) NULL,
    CourrielJudiciaire nvarchar(70) NULL,
    CourrielNantissements nvarchar(70) NULL,
    CourrielComptabilite nvarchar(70) NULL,
    CourrielSansReponse nvarchar(70) NULL,
    CourrielAccuseEnvoiJudiciaire nvarchar(150) NULL,
    CourrielAccuseEnvoiComptabilite nvarchar(150) NULL,
    CourrielAccuseEnvoiNantissements nvarchar(150) NULL,
    CourrielAccuseEnvoiRcs nvarchar(150) NULL,
    IdV2 nvarchar(4) NULL,
    CONSTRAINT UQ_InformationGreffe_CodeGreffe UNIQUE (CodeGreffe)
);

CREATE TABLE ref.GreffierAssermente (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_GreffierAssermente PRIMARY KEY,
    Abrege nvarchar(16) NULL,
    Civilite nvarchar(7) NULL,
    Nom nvarchar(35) NULL,
    Prenom nvarchar(20) NULL,
    Statut nvarchar(3) NULL,
    Courriel nvarchar(70) NULL,
    Telephone nvarchar(15) NULL,
    Fax nvarchar(15) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_GreffierAssermente_EstActif DEFAULT 0,
    IdCompte int NULL,  -- l'agent (UTILISATEUR de RIG v2)
    IdV2 int NULL
);

CREATE TABLE ref.DateTravail (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DateTravail PRIMARY KEY,
    Code nvarchar(10) NOT NULL,
    DateTravail datetime2(3) NOT NULL,
    DateFraicheur datetime2(3) NULL,
    EstAutomatique bit NOT NULL CONSTRAINT DF_DateTravail_EstAutomatique DEFAULT 0,
    EstActif bit NOT NULL CONSTRAINT DF_DateTravail_EstActif DEFAULT 0,
    IdV2 nvarchar(10) NULL,
    CONSTRAINT UQ_DateTravail_Code UNIQUE (Code)
);

CREATE TABLE ref.MenuOnglet (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MenuOnglet PRIMARY KEY,
    Code nvarchar(40) NOT NULL,
    IdV2 nvarchar(40) NULL,
    CONSTRAINT UQ_MenuOnglet_Code UNIQUE (Code)
);

CREATE TABLE ref.MenuOngletSousMenu (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MenuOngletSousMenu PRIMARY KEY,
    CodeOnglet nvarchar(40) NULL,
    CodeSousMenu nvarchar(40) NULL,
    IdV2 int NULL
);

CREATE TABLE ref.MenuSousMenuProcessus (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MenuSousMenuProcessus PRIMARY KEY,
    CodeSousMenu nvarchar(40) NULL,
    CodeProcessus nvarchar(40) NULL,
    IdV2 int NULL
);

GO

INSERT INTO ref.Civilite (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, EstToujoursPersonnePhysique, EstToujoursPersonneMorale,
       EstSexeMasculin, EstSexeFeminin, PolitesseSimple, CodeInfogreffe)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.EstToujoursPersonnePhysique, x.EstToujoursPersonneMorale, x.EstSexeMasculin, x.EstSexeFeminin, x.PolitesseSimple,
       x.CodeInfogreffe
FROM #Civilite AS x;

INSERT INTO ref.TypeGreffe (Code, Libelle, LibelleDeveloppe, EstActif, NomGreffeMinuscule, NomGreffeMajuscule, NomTribunalMinuscule, NomTribunalMajuscule,
       TypeTribunalBodacc)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionDeveloppee AS LibelleDeveloppe, x.EstUtilisableEnSaisie AS EstActif, x.NomGreffeMinuscule, x.NomGreffeMajuscule,
       x.NomTribunalMinuscule, x.NomTribunalMajuscule, x.TypeTribunalBodacc
FROM #TypeGreffe AS x;

INSERT INTO ref.TypeVoie (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, CodeInfogreffe)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.CodeInfogreffe
FROM #TypeVoie AS x;

INSERT INTO ref.Pays (Code, Libelle, LibelleEdition, LibelleDeveloppe, EstActif, CodeDeuxLettres, EstCee, MajusculeSansAccent, CodeNfeaiEmission, CodeInfogreffe)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe, x.EstUtilisableEnSaisie AS EstActif,
       x.CodeDeuxLettres, x.EstCee, x.MajusculeSansAccent, x.CodeNfeaiEmission, x.CodeInfogreffe
FROM #Pays AS x;

INSERT INTO ref.Monnaie (Code, Libelle, LibelleEdition, LibelleDeveloppe, EstActif, LibelleMajuscule, Symbole, CodeInfogreffe)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe, x.EstUtilisableEnSaisie AS EstActif,
       x.LibelleMajuscule, x.Symbole, x.CodeInfogreffe
FROM #Monnaie AS x;

INSERT INTO ref.Greffe (Code, Libelle, LibelleEdition, LibelleDeveloppe, EstActif, TypeGreffe, NomGreffe, Nom, NomTribunal, Ville, NumeroVoie, ComplementNumero,
       TypeVoie, NomVoie, SuiteAdresse, BoitePostale, CodePostal, LocalitePostale, Cedex, Pays, Monnaie, TauxTva, PiedPageLigne1, PiedPageLigne2, PiedPageLigne3,
       ANotificationEdiPc, CodeInfogreffe, CodeGreffeBodacc, Etat)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe, x.EstUtilisableEnSaisie AS EstActif,
       x.TypeGreffe, x.NomGreffe, x.Nom, x.NomTribunal, x.Ville, x.NumeroVoie, x.ComplementNumero, x.TypeVoie, x.NomVoie, x.SuiteAdresse, x.BoitePostale,
       x.CodePostal, x.LocalitePostale, x.Cedex, x.Pays, x.Monnaie, x.TauxTva, x.PiedPageLigne1, x.PiedPageLigne2, x.PiedPageLigne3, x.ANotificationEdiPc,
       x.CodeInfogreffe, x.CodeGreffeBodacc, x.Etat
FROM #Greffe AS x;

INSERT INTO ref.AncienCodeGreffe (Code, Libelle, NouveauCode)
SELECT x.AncienCode AS Code, x.LibelleGreffe AS Libelle, x.NouveauCode
FROM #AncienCodeGreffe AS x;

INSERT INTO ref.FormeJuridique (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, AbregeFrancais, LibelleExhaustif, EstMasculin,
       FileNumeroGestion, AComptaC, AVerificationCapital, DcaObligatoire, ADelaiTenueAgoVariable, CompatibilitePiece, TypeBeneficiaire, SiegeEtranger,
       CodeNfeaiReception, CodeInfogreffe)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.AbregeFrancais, x.EditionExhaustive AS LibelleExhaustif, x.EstMasculin, x.FileNumeroGestion, x.AComptaC,
       x.AVerificationCapital, x.DcaObligatoire, x.ADelaiTenueAgoVariable, x.CompatibilitePiece, x.TypeBeneficiaire, x.SiegeEtranger, x.CodeNfeaiReception,
       x.CodeInfogreffe
FROM #FormeJuridique AS x;

INSERT INTO ref.Nationalite (Code, Libelle, LibelleEdition, LibelleDeveloppe, EstActif, LibelleMajuscule, CodeInfogreffe)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe, x.EstUtilisableEnSaisie AS EstActif,
       x.LibelleMajuscule, x.CodeInfogreffe
FROM #Nationalite AS x;

INSERT INTO ref.CategorieJuridique (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #CategorieJuridique AS x;

INSERT INTO ref.TypeAdresse (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, EstAncienEtablissement)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.EstAncienEtablissement
FROM #TypeAdresse AS x;

INSERT INTO ref.Calendrier (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, CodeEvenementProcedureCreation)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.CodeEvenementProcedureCreation
FROM #Calendrier AS x;

INSERT INTO ref.CodeNaf (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #CodeNaf AS x;

INSERT INTO ref.CodeApe (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #CodeApe AS x;

INSERT INTO ref.CodeSituation (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #CodeSituation AS x;

INSERT INTO ref.Departement (Code, Libelle, EstActif, NomMinuscule)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EstUtilisableEnSaisie AS EstActif, x.NomMinuscule
FROM #Departement AS x;

INSERT INTO ref.Statut (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #Statut AS x;

INSERT INTO ref.StatutLocal (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #StatutLocal AS x;

INSERT INTO ref.QualificationProfession (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #QualificationProfession AS x;

INSERT INTO ref.PieceIdentite (Code, Libelle, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionDeveloppee AS LibelleDeveloppe, x.EstUtilisableEnSaisie AS EstActif
FROM #PieceIdentite AS x;

INSERT INTO ref.SensDateEntourage (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #SensDateEntourage AS x;

INSERT INTO ref.Entite (Code, Libelle, TeteDeBranche)
SELECT x.Code, x.Libelle, x.TeteDeBranche
FROM #Entite AS x;

INSERT INTO ref.MenuSousMenu (Code, Libelle)
SELECT x.Code, x.Libelle
FROM #MenuSousMenu AS x;

SET IDENTITY_INSERT ref.Commune ON;
INSERT INTO ref.Commune (Id, Nom, NomMajuscule, NomMinuscule, CodePostal, CodeInsee, CodeGreffe, Departement, Arrondissement, LocalitePostale, EstPerime,
       ACourrierCjn, IdV2)
SELECT n.NouvelId, x.Nom, x.NomMajuscule, x.NomMinuscule, x.CodePostal, x.CodeInsee, x.CodeGreffe, x.Departement, x.Arrondissement, x.LocalitePostale, x.EstPerime,
       x.ACourrierCjn, x.IdV2
FROM #Commune AS x JOIN #NouvelCommune AS n ON n.Id = x.Id;
SET IDENTITY_INSERT ref.Commune OFF;

SET IDENTITY_INSERT ref.InformationGreffe ON;
INSERT INTO ref.InformationGreffe (Id, CodeGreffe, LigneAdresse, CodePostal, Ville, SiteLocal, CodeGreffePourAdresse, CiviliteTgi, NomTgi, AdresseTgi,
       NomCompletCourAppel, AdresseCourAppel, LrarRaisonSociale, LrarSiteDepot, LrarNumeroCoclico, LrarNumeroCompteSuivi, CourrielRcs, CourrielJudiciaire,
       CourrielNantissements, CourrielComptabilite, CourrielSansReponse, CourrielAccuseEnvoiJudiciaire, CourrielAccuseEnvoiComptabilite,
       CourrielAccuseEnvoiNantissements, CourrielAccuseEnvoiRcs, IdV2)
SELECT x.Id, x.CodeGreffe, x.LigneAdresse, x.CodePostal, x.Ville, x.SiteLocal, x.CodeGreffePourAdresse, x.CiviliteTgi, x.NomTgi, x.AdresseTgi,
       x.NomCompletCourAppel, x.AdresseCourAppel, x.LrarRaisonSociale, x.LrarSiteDepot, x.LrarNumeroCoclico, x.LrarNumeroCompteSuivi, x.CourrielRcs,
       x.CourrielJudiciaire, x.CourrielNantissements, x.CourrielComptabilite, x.CourrielSansReponse, x.CourrielAccuseEnvoiJudiciaire,
       x.CourrielAccuseEnvoiComptabilite, x.CourrielAccuseEnvoiNantissements, x.CourrielAccuseEnvoiRcs, x.IdV2
FROM #InformationGreffe AS x;
SET IDENTITY_INSERT ref.InformationGreffe OFF;

SET IDENTITY_INSERT ref.GreffierAssermente ON;
INSERT INTO ref.GreffierAssermente (Id, Abrege, Civilite, Nom, Prenom, Statut, Courriel, Telephone, Fax, EstActif, IdCompte, IdV2)
SELECT n.NouvelId, x.Abrege, x.Civilite, x.Nom, x.Prenom, x.Statut, x.Courriel, x.Telephone, x.Fax, x.EstActif,
       (SELECT c.Id FROM soc.Compte AS c WHERE c.IdV2 = x.IdUtilisateurV2) AS IdCompte, x.IdV2
FROM #GreffierAssermente AS x JOIN #NouvelGreffierAssermente AS n ON n.Id = x.Id;
SET IDENTITY_INSERT ref.GreffierAssermente OFF;

SET IDENTITY_INSERT ref.DateTravail ON;
INSERT INTO ref.DateTravail (Id, Code, DateTravail, DateFraicheur, EstAutomatique, EstActif, IdV2)
SELECT x.Id, x.Code, x.DateTravail, x.DateFraicheur, x.EstAutomatique, x.EstActif, x.IdV2
FROM #DateTravail AS x;
SET IDENTITY_INSERT ref.DateTravail OFF;

SET IDENTITY_INSERT ref.MenuOnglet ON;
INSERT INTO ref.MenuOnglet (Id, Code, IdV2)
SELECT x.Id, x.Code, x.IdV2
FROM #MenuOnglet AS x;
SET IDENTITY_INSERT ref.MenuOnglet OFF;

SET IDENTITY_INSERT ref.MenuOngletSousMenu ON;
INSERT INTO ref.MenuOngletSousMenu (Id, CodeOnglet, CodeSousMenu, IdV2)
SELECT n.NouvelId, x.CodeOnglet, x.CodeSousMenu, x.IdV2
FROM #MenuOngletSousMenu AS x JOIN #NouvelMenuOngletSousMenu AS n ON n.Id = x.Id;
SET IDENTITY_INSERT ref.MenuOngletSousMenu OFF;

SET IDENTITY_INSERT ref.MenuSousMenuProcessus ON;
INSERT INTO ref.MenuSousMenuProcessus (Id, CodeSousMenu, CodeProcessus, IdV2)
SELECT n.NouvelId, x.CodeSousMenu, x.CodeProcessus, x.IdV2
FROM #MenuSousMenuProcessus AS x JOIN #NouvelMenuSousMenuProcessus AS n ON n.Id = x.Id;
SET IDENTITY_INSERT ref.MenuSousMenuProcessus OFF;

CREATE INDEX IX_Greffe_TypeGreffe ON ref.Greffe (TypeGreffe);
CREATE INDEX IX_Greffe_TypeVoie ON ref.Greffe (TypeVoie);
CREATE INDEX IX_Greffe_Pays ON ref.Greffe (Pays);
CREATE INDEX IX_Greffe_Monnaie ON ref.Greffe (Monnaie);
CREATE INDEX IX_AncienCodeGreffe_NouveauCode ON ref.AncienCodeGreffe (NouveauCode);
CREATE UNIQUE INDEX UX_Commune_IdV2 ON ref.Commune (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Commune_Departement ON ref.Commune (Departement);
CREATE UNIQUE INDEX UX_InformationGreffe_IdV2 ON ref.InformationGreffe (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_GreffierAssermente_IdV2 ON ref.GreffierAssermente (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_GreffierAssermente_Civilite ON ref.GreffierAssermente (Civilite);
CREATE INDEX IX_GreffierAssermente_Statut ON ref.GreffierAssermente (Statut);
CREATE INDEX IX_GreffierAssermente_IdCompte ON ref.GreffierAssermente (IdCompte);
CREATE UNIQUE INDEX UX_DateTravail_IdV2 ON ref.DateTravail (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_MenuOnglet_IdV2 ON ref.MenuOnglet (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_MenuOngletSousMenu_IdV2 ON ref.MenuOngletSousMenu (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_MenuOngletSousMenu_CodeOnglet ON ref.MenuOngletSousMenu (CodeOnglet);
CREATE INDEX IX_MenuOngletSousMenu_CodeSousMenu ON ref.MenuOngletSousMenu (CodeSousMenu);
CREATE UNIQUE INDEX UX_MenuSousMenuProcessus_IdV2 ON ref.MenuSousMenuProcessus (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_MenuSousMenuProcessus_CodeSousMenu ON ref.MenuSousMenuProcessus (CodeSousMenu);

ALTER TABLE ref.Greffe ADD CONSTRAINT FK_Greffe_TypeGreffe FOREIGN KEY (TypeGreffe) REFERENCES ref.TypeGreffe (Code);
ALTER TABLE ref.Greffe ADD CONSTRAINT FK_Greffe_TypeVoie FOREIGN KEY (TypeVoie) REFERENCES ref.TypeVoie (Code);
ALTER TABLE ref.Greffe ADD CONSTRAINT FK_Greffe_Pays FOREIGN KEY (Pays) REFERENCES ref.Pays (Code);
ALTER TABLE ref.Greffe ADD CONSTRAINT FK_Greffe_Monnaie FOREIGN KEY (Monnaie) REFERENCES ref.Monnaie (Code);
ALTER TABLE ref.AncienCodeGreffe ADD CONSTRAINT FK_AncienCodeGreffe_Greffe FOREIGN KEY (NouveauCode) REFERENCES ref.Greffe (Code);
ALTER TABLE ref.Commune ADD CONSTRAINT FK_Commune_Departement FOREIGN KEY (Departement) REFERENCES ref.Departement (Code);
ALTER TABLE ref.InformationGreffe ADD CONSTRAINT FK_InformationGreffe_Greffe FOREIGN KEY (CodeGreffe) REFERENCES ref.Greffe (Code);
ALTER TABLE ref.GreffierAssermente ADD CONSTRAINT FK_GreffierAssermente_Civilite FOREIGN KEY (Civilite) REFERENCES ref.Civilite (Code);
ALTER TABLE ref.GreffierAssermente ADD CONSTRAINT FK_GreffierAssermente_Statut FOREIGN KEY (Statut) REFERENCES ref.Statut (Code);
ALTER TABLE ref.GreffierAssermente ADD CONSTRAINT FK_GreffierAssermente_Compte FOREIGN KEY (IdCompte) REFERENCES soc.Compte (Id);
ALTER TABLE ref.MenuOngletSousMenu ADD CONSTRAINT FK_MenuOngletSousMenu_MenuOnglet FOREIGN KEY (CodeOnglet) REFERENCES ref.MenuOnglet (Code);
ALTER TABLE ref.MenuOngletSousMenu ADD CONSTRAINT FK_MenuOngletSousMenu_MenuSousMenu FOREIGN KEY (CodeSousMenu) REFERENCES ref.MenuSousMenu (Code);
ALTER TABLE ref.MenuSousMenuProcessus ADD CONSTRAINT FK_MenuSousMenuProcessus_MenuSousMenu FOREIGN KEY (CodeSousMenu) REFERENCES ref.MenuSousMenu (Code);

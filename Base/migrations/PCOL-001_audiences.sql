-- apres: IMP-001_journal-import, REF-001_referentiels
-- PCOL-001 -- LES AUDIENCES ET LEURS ROLES AU MODELE NEUF (lot 6 du plan-ed72ac5b, 21/12/2026 : premier sous-domaine du domaine
-- « procedures collectives et audiences » de docs/reconstruction/modele-v3/inventaire.md). Les 7 tables V2 des audiences et cabinets
-- (AUDIENCE_CABINET), des affaires qui y sont appelees -- le role (APPEL_AFFAIRE) --, des audiences supprimees
-- (AUDIENCE_CABINET_SUPPRIMEE) et de leurs listes (TYPE_AUD_CAB, CHAMBRE, CODE_CABINET, SECTION) dans le schema pcol, aux regles de
-- docs/reconstruction/modele-v3/regles.md. Remplies par l'import a sens unique (Serveur/Import/ReglesAudiences.cs : la correspondance
-- colonne par colonne). Ce qui a ete decide et mesure : docs/reconstruction/modele-v3/audiences.md.
--
-- LA CLE DES TABLES A IDENTIFIANT (audience, appel, audience supprimee) : Id = l'identifiant V2 de la ligne, sans IDENTITY (decision du
-- lot 5) ; une ligne neuve recoit MAX + 1 sous verrou (EcrivainEcran.InsererAsync). Des tables encore en v2 visent ces lignes par leur
-- identifiant V2 (DECISION_JUDICIAIRE.DCJDC_ID_APPAF_PRONONCER, EVENEMENT_PROCEDURE...) : une ligne creee apres l'import y est designee
-- comme une ligne importee. Les listes (types, chambres, cabinets, sections) ont, comme ref, un Id IDENTITY et leur code unique.
--
-- LE JOUR DE L'AUDIENCE (DateAudience) est un jour sans heure (regles.md § 1 : date) ; l'heure est a part (Heure, « 14:00 »), comme en
-- V2. Le controle de l'import (Jours, ReglesAudiences.cs) relit chaque ligne : le jour V3 est celui de la V2, et la V2 n'avait aucune heure
-- que le type date perdrait.
--
-- CLES ETRANGERES : celles que RIG v2 posait entre tables passees au modele neuf -- l'appel vise son audience, l'audience son greffier
-- (ref.GreffierAssermente, traduit par son IdV2 a l'import : la colonne porte l'Id V3 du greffier). L'audience supprimee garde son
-- greffier de la meme facon. Les colonnes qui visent une table pas encore au modele neuf (instance, composition, mesure, juge, parquetier)
-- gardent l'identifiant V2 sans cle etrangere : elle se pose quand la table visee passe au modele neuf, sans recopie. Les codes sans cle
-- etrangere en V2 (type, chambre, section, cabinet de l'audience) n'en ont pas ici, comme au lot 5 (dossiers-rcs.md § 2.3).
-- COLONNES EXIGEES : celles que RIG v2 exigeait sur l'audience et l'appel (type d'audience, numero d'ordre, audience, type de classement...) ;
-- d'une liste, seul le code (comme RCS-001). Les drapeaux sont bit NOT NULL avec un defaut nomme (regles.md § 1 ; EstAudience : 1, une
-- audience, le cabinet etant l'exception), CreeLe a SYSDATETIME() pour defaut.
-- L'ORDRE DES APPELS D'UNE INSTANCE est unique (IDX_APPAF_ID_INSTN_APPAF_NUM_ORDRE de RIG v2) pour un appel qui a son instance : l'index est
-- filtre (UX_AppelAffaire_IdInstance_NumeroOrdre), un appel sans instance ne bloque pas le numero d'ordre d'un autre.
-- Le declencheur T_R_TYPEAUDCAB_UPDATE de RIG v2 (remise a zero du drapeau Experian quand le libelle change) n'est pas repris : la V3
-- n'alimente pas Experian depuis cette liste.

CREATE TABLE pcol.TypeAudience (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TypeAudience PRIMARY KEY,
    Code nvarchar(5) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    Synonyme nvarchar(16) NULL,
    CodeIso nvarchar(20) NULL,
    SynonymeAmitel nvarchar(16) NULL,
    SynonymeAgora nvarchar(100) NULL,
    SynonymeGagi nvarchar(16) NULL,
    SynonymeParis nvarchar(16) NULL,
    AideEnLigne nvarchar(100) NULL,
    Consignes nvarchar(max) NULL,
    TextesLegaux nvarchar(70) NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(100) NULL,
    EditionDeveloppee nvarchar(1000) NULL,
    EditionExhaustive nvarchar(max) NULL,
    EstMasculin bit NULL,
    EstSingulier bit NULL,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_TypeAudience_CreeLe DEFAULT SYSDATETIME(),
    CreePar nvarchar(50) NULL,
    ModifieLe datetime2(3) NULL,
    ModifiePar nvarchar(50) NULL,
    DesactiveLe datetime2(3) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_TypeAudience_Etat CHECK (Etat LIKE N'[0-9A-Z]'),
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_TypeAudience_EstUtilisableEnSaisie DEFAULT 0,
    AParametrageChambre bit NOT NULL CONSTRAINT DF_TypeAudience_AParametrageChambre DEFAULT 0,
    AParametrageCabinet bit NOT NULL CONSTRAINT DF_TypeAudience_AParametrageCabinet DEFAULT 0,
    EstAudience bit NOT NULL CONSTRAINT DF_TypeAudience_EstAudience DEFAULT 1,
    EstPublique bit NOT NULL CONSTRAINT DF_TypeAudience_EstPublique DEFAULT 0,
    JourParDefaut nvarchar(2) NULL,
    HeureParDefaut datetime2(3) NULL,
    EstChaqueSemaine bit NOT NULL CONSTRAINT DF_TypeAudience_EstChaqueSemaine DEFAULT 0,
    EstSemainePaire bit NOT NULL CONSTRAINT DF_TypeAudience_EstSemainePaire DEFAULT 0,
    EstSemaineImpaire bit NOT NULL CONSTRAINT DF_TypeAudience_EstSemaineImpaire DEFAULT 0,
    EstPremierDuMois bit NOT NULL CONSTRAINT DF_TypeAudience_EstPremierDuMois DEFAULT 0,
    EstDeuxiemeDuMois bit NOT NULL CONSTRAINT DF_TypeAudience_EstDeuxiemeDuMois DEFAULT 0,
    EstTroisiemeDuMois bit NOT NULL CONSTRAINT DF_TypeAudience_EstTroisiemeDuMois DEFAULT 0,
    EstQuatriemeDuMois bit NOT NULL CONSTRAINT DF_TypeAudience_EstQuatriemeDuMois DEFAULT 0,
    EstCinquiemeDuMois bit NOT NULL CONSTRAINT DF_TypeAudience_EstCinquiemeDuMois DEFAULT 0,
    ACalculNumeroAppel bit NOT NULL CONSTRAINT DF_TypeAudience_ACalculNumeroAppel DEFAULT 0,
    ACalculHeureAppel bit NOT NULL CONSTRAINT DF_TypeAudience_ACalculHeureAppel DEFAULT 0,
    TotalMaximum smallint NULL,
    TotalRelatif smallint NULL,
    PourMinutesTotal tinyint NULL,
    OrdreParType nvarchar(180) NULL,
    MaximumParType nvarchar(90) NULL,
    HeureDebutParType nvarchar(180) NULL,
    RelatifParType nvarchar(90) NULL,
    PourMinutesParType nvarchar(90) NULL,
    ATopExperian bit NOT NULL CONSTRAINT DF_TypeAudience_ATopExperian DEFAULT 0,
    DateExperian datetime2(3) NULL,
    CodeDedal nvarchar(16) NULL,
    IdV2 nvarchar(5) NULL,
    CONSTRAINT UQ_TypeAudience_Code UNIQUE (Code)
);

CREATE TABLE pcol.Chambre (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Chambre PRIMARY KEY,
    Code nvarchar(5) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    Synonyme nvarchar(16) NULL,
    CodeIso nvarchar(20) NULL,
    SynonymeAmitel nvarchar(16) NULL,
    SynonymeAgora nvarchar(100) NULL,
    SynonymeGagi nvarchar(16) NULL,
    SynonymeParis nvarchar(16) NULL,
    AideEnLigne nvarchar(100) NULL,
    Consignes nvarchar(max) NULL,
    TextesLegaux nvarchar(70) NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(100) NULL,
    EditionDeveloppee nvarchar(1000) NULL,
    EditionExhaustive nvarchar(max) NULL,
    EstMasculin bit NULL,
    EstSingulier bit NULL,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_Chambre_CreeLe DEFAULT SYSDATETIME(),
    CreePar nvarchar(50) NULL,
    ModifieLe datetime2(3) NULL,
    ModifiePar nvarchar(50) NULL,
    DesactiveLe datetime2(3) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_Chambre_Etat CHECK (Etat LIKE N'[0-9A-Z]'),
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_Chambre_EstUtilisableEnSaisie DEFAULT 0,
    AParametrageSection bit NOT NULL CONSTRAINT DF_Chambre_AParametrageSection DEFAULT 0,
    JourParDefaut nvarchar(2) NULL,
    HeureParDefaut datetime2(3) NULL,
    EstChaqueSemaine bit NOT NULL CONSTRAINT DF_Chambre_EstChaqueSemaine DEFAULT 0,
    EstSemainePaire bit NOT NULL CONSTRAINT DF_Chambre_EstSemainePaire DEFAULT 0,
    EstSemaineImpaire bit NOT NULL CONSTRAINT DF_Chambre_EstSemaineImpaire DEFAULT 0,
    EstPremierDuMois bit NOT NULL CONSTRAINT DF_Chambre_EstPremierDuMois DEFAULT 0,
    EstDeuxiemeDuMois bit NOT NULL CONSTRAINT DF_Chambre_EstDeuxiemeDuMois DEFAULT 0,
    EstTroisiemeDuMois bit NOT NULL CONSTRAINT DF_Chambre_EstTroisiemeDuMois DEFAULT 0,
    EstQuatriemeDuMois bit NOT NULL CONSTRAINT DF_Chambre_EstQuatriemeDuMois DEFAULT 0,
    EstCinquiemeDuMois bit NOT NULL CONSTRAINT DF_Chambre_EstCinquiemeDuMois DEFAULT 0,
    ACalculNumeroAppel bit NOT NULL CONSTRAINT DF_Chambre_ACalculNumeroAppel DEFAULT 0,
    ACalculHeureAppel bit NOT NULL CONSTRAINT DF_Chambre_ACalculHeureAppel DEFAULT 0,
    TotalMaximum smallint NULL,
    TotalRelatif smallint NULL,
    PourMinutesTotal tinyint NULL,
    OrdreParType nvarchar(180) NULL,
    MaximumParType nvarchar(90) NULL,
    HeureDebutParType nvarchar(180) NULL,
    RelatifParType nvarchar(90) NULL,
    PourMinutesParType nvarchar(90) NULL,
    QualificationAudience nvarchar(2) NULL,
    AComposition bit NOT NULL CONSTRAINT DF_Chambre_AComposition DEFAULT 1,
    APreaudienceOrdreCroissant bit NOT NULL CONSTRAINT DF_Chambre_APreaudienceOrdreCroissant DEFAULT 1,
    EstAudiencePlacement bit NOT NULL CONSTRAINT DF_Chambre_EstAudiencePlacement DEFAULT 0,
    EstAudienceDiffusable bit NOT NULL CONSTRAINT DF_Chambre_EstAudienceDiffusable DEFAULT 0,
    SalleAudience nvarchar(500) NULL,
    DestinataireCoffreFort nvarchar(100) NULL,
    RubriqueCng nvarchar(5) NULL,
    CodeInfogreffeJ22 nvarchar(10) NULL,
    ATopExperian bit NOT NULL CONSTRAINT DF_Chambre_ATopExperian DEFAULT 0,
    DateExperian datetime2(3) NULL,
    LibelleWeb nvarchar(50) NULL,
    CodeInfogreffeJ32 nvarchar(15) NULL,
    CodeDedal nvarchar(16) NULL,
    ANumerisationPlumitif bit NOT NULL CONSTRAINT DF_Chambre_ANumerisationPlumitif DEFAULT 1,
    IdV2 nvarchar(5) NULL,
    CONSTRAINT UQ_Chambre_Code UNIQUE (Code)
);

CREATE TABLE pcol.Cabinet (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cabinet PRIMARY KEY,
    Code nvarchar(10) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    Synonyme nvarchar(16) NULL,
    CodeIso nvarchar(20) NULL,
    SynonymeAmitel nvarchar(16) NULL,
    SynonymeAgora nvarchar(100) NULL,
    SynonymeGagi nvarchar(16) NULL,
    SynonymeParis nvarchar(16) NULL,
    AideEnLigne nvarchar(100) NULL,
    Consignes nvarchar(max) NULL,
    TextesLegaux nvarchar(70) NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(100) NULL,
    EditionDeveloppee nvarchar(1000) NULL,
    EditionExhaustive nvarchar(max) NULL,
    EstMasculin bit NULL,
    EstSingulier bit NULL,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_Cabinet_CreeLe DEFAULT SYSDATETIME(),
    CreePar nvarchar(50) NULL,
    ModifieLe datetime2(3) NULL,
    ModifiePar nvarchar(50) NULL,
    DesactiveLe datetime2(3) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_Cabinet_Etat CHECK (Etat LIKE N'[0-9A-Z]'),
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_Cabinet_EstUtilisableEnSaisie DEFAULT 0,
    JourParDefaut nvarchar(2) NULL,
    HeureParDefaut datetime2(3) NULL,
    EstChaqueSemaine bit NOT NULL CONSTRAINT DF_Cabinet_EstChaqueSemaine DEFAULT 0,
    EstSemainePaire bit NOT NULL CONSTRAINT DF_Cabinet_EstSemainePaire DEFAULT 0,
    EstSemaineImpaire bit NOT NULL CONSTRAINT DF_Cabinet_EstSemaineImpaire DEFAULT 0,
    EstPremierDuMois bit NOT NULL CONSTRAINT DF_Cabinet_EstPremierDuMois DEFAULT 0,
    EstDeuxiemeDuMois bit NOT NULL CONSTRAINT DF_Cabinet_EstDeuxiemeDuMois DEFAULT 0,
    EstTroisiemeDuMois bit NOT NULL CONSTRAINT DF_Cabinet_EstTroisiemeDuMois DEFAULT 0,
    EstQuatriemeDuMois bit NOT NULL CONSTRAINT DF_Cabinet_EstQuatriemeDuMois DEFAULT 0,
    EstCinquiemeDuMois bit NOT NULL CONSTRAINT DF_Cabinet_EstCinquiemeDuMois DEFAULT 0,
    ACalculNumeroAppel bit NOT NULL CONSTRAINT DF_Cabinet_ACalculNumeroAppel DEFAULT 0,
    ACalculHeureAppel bit NOT NULL CONSTRAINT DF_Cabinet_ACalculHeureAppel DEFAULT 0,
    TotalMaximum smallint NULL,
    TotalRelatif smallint NULL,
    PourMinutesTotal tinyint NULL,
    OrdreParType nvarchar(180) NULL,
    MaximumParType nvarchar(90) NULL,
    HeureDebutParType nvarchar(180) NULL,
    RelatifParType nvarchar(90) NULL,
    PourMinutesParType nvarchar(90) NULL,
    APreaudienceOrdreCroissant bit NOT NULL CONSTRAINT DF_Cabinet_APreaudienceOrdreCroissant DEFAULT 1,
    DestinataireCoffreFort nvarchar(100) NULL,
    RubriqueCng nvarchar(5) NULL,
    CodeInfogreffeJ22 nvarchar(10) NULL,
    ATopExperian bit NOT NULL CONSTRAINT DF_Cabinet_ATopExperian DEFAULT 0,
    DateExperian datetime2(3) NULL,
    LibelleWeb nvarchar(50) NULL,
    CodeDedal nvarchar(16) NULL,
    ANumerisationPlumitif bit NOT NULL CONSTRAINT DF_Cabinet_ANumerisationPlumitif DEFAULT 1,
    IdV2 nvarchar(10) NULL,
    CONSTRAINT UQ_Cabinet_Code UNIQUE (Code)
);

CREATE TABLE pcol.Section (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Section PRIMARY KEY,
    Code nvarchar(10) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    Synonyme nvarchar(16) NULL,
    CodeIso nvarchar(20) NULL,
    SynonymeAmitel nvarchar(16) NULL,
    SynonymeAgora nvarchar(16) NULL,
    SynonymeGagi nvarchar(16) NULL,
    SynonymeParis nvarchar(16) NULL,
    AideEnLigne nvarchar(100) NULL,
    Consignes nvarchar(max) NULL,
    TextesLegaux nvarchar(70) NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(100) NULL,
    EditionDeveloppee nvarchar(1000) NULL,
    EditionExhaustive nvarchar(max) NULL,
    EstMasculin bit NULL,
    EstSingulier bit NULL,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_Section_CreeLe DEFAULT SYSDATETIME(),
    CreePar nvarchar(50) NULL,
    ModifieLe datetime2(3) NULL,
    ModifiePar nvarchar(50) NULL,
    DesactiveLe datetime2(3) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_Section_Etat CHECK (Etat LIKE N'[0-9A-Z]'),
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_Section_EstUtilisableEnSaisie DEFAULT 0,
    JourParDefaut nvarchar(2) NULL,
    HeureParDefaut datetime2(3) NULL,
    EstChaqueSemaine bit NOT NULL CONSTRAINT DF_Section_EstChaqueSemaine DEFAULT 0,
    EstSemainePaire bit NOT NULL CONSTRAINT DF_Section_EstSemainePaire DEFAULT 0,
    EstSemaineImpaire bit NOT NULL CONSTRAINT DF_Section_EstSemaineImpaire DEFAULT 0,
    EstPremierDuMois bit NOT NULL CONSTRAINT DF_Section_EstPremierDuMois DEFAULT 0,
    EstDeuxiemeDuMois bit NOT NULL CONSTRAINT DF_Section_EstDeuxiemeDuMois DEFAULT 0,
    EstTroisiemeDuMois bit NOT NULL CONSTRAINT DF_Section_EstTroisiemeDuMois DEFAULT 0,
    EstQuatriemeDuMois bit NOT NULL CONSTRAINT DF_Section_EstQuatriemeDuMois DEFAULT 0,
    EstCinquiemeDuMois bit NOT NULL CONSTRAINT DF_Section_EstCinquiemeDuMois DEFAULT 0,
    ACalculNumeroAppel bit NOT NULL CONSTRAINT DF_Section_ACalculNumeroAppel DEFAULT 0,
    ACalculHeureAppel bit NOT NULL CONSTRAINT DF_Section_ACalculHeureAppel DEFAULT 0,
    TotalMaximum smallint NULL,
    TotalRelatif smallint NULL,
    PourMinutesTotal tinyint NULL,
    OrdreParType nvarchar(180) NULL,
    MaximumParType nvarchar(90) NULL,
    HeureDebutParType nvarchar(180) NULL,
    RelatifParType nvarchar(90) NULL,
    PourMinutesParType nvarchar(90) NULL,
    APreaudienceOrdreCroissant bit NOT NULL CONSTRAINT DF_Section_APreaudienceOrdreCroissant DEFAULT 1,
    EstAudiencePlacement bit NOT NULL CONSTRAINT DF_Section_EstAudiencePlacement DEFAULT 0,
    EstAudienceDiffusable bit NOT NULL CONSTRAINT DF_Section_EstAudienceDiffusable DEFAULT 0,
    SalleAudience nvarchar(500) NULL,
    DestinataireCoffreFort nvarchar(100) NULL,
    RubriqueCng nvarchar(5) NULL,
    CodeInfogreffeJ22 nvarchar(10) NULL,
    ATopExperian bit NOT NULL CONSTRAINT DF_Section_ATopExperian DEFAULT 0,
    DateExperian datetime2(3) NULL,
    LibelleWeb nvarchar(50) NULL,
    CodeDedal nvarchar(16) NULL,
    ANumerisationPlumitif bit NOT NULL CONSTRAINT DF_Section_ANumerisationPlumitif DEFAULT 1,
    IdV2 nvarchar(10) NULL,
    CONSTRAINT UQ_Section_Code UNIQUE (Code)
);

CREATE TABLE pcol.Audience (
    Id int NOT NULL CONSTRAINT PK_Audience PRIMARY KEY,
    EstAudience bit NOT NULL CONSTRAINT DF_Audience_EstAudience DEFAULT 1,
    TypeAudience nvarchar(5) NOT NULL,
    TypesClassementAdmis nvarchar(128) NULL,
    DateAudience date NULL,
    Heure nvarchar(5) NULL,
    NombreAppels smallint NOT NULL CONSTRAINT DF_Audience_NombreAppels DEFAULT 0,
    ANumerosAppelAttribues bit NOT NULL CONSTRAINT DF_Audience_ANumerosAppelAttribues DEFAULT 0,
    EstPublique bit NOT NULL CONSTRAINT DF_Audience_EstPublique DEFAULT 1,
    Chambre nvarchar(5) NULL,
    Section nvarchar(10) NULL,
    EtatAudience nvarchar(1) NULL CONSTRAINT DF_Audience_EtatAudience DEFAULT N'1' CONSTRAINT CK_Audience_EtatAudience CHECK (EtatAudience LIKE N'[0-9A-Z]'),
    DebutReel nvarchar(5) NULL,
    FinReelle nvarchar(5) NULL,
    IdJuge int NULL,
    IdParquetier int NULL,
    IdGreffierAssermente int NULL,
    Cabinet nvarchar(10) NULL,
    EtatCabinet nvarchar(1) NULL CONSTRAINT DF_Audience_EtatCabinet DEFAULT N'1' CONSTRAINT CK_Audience_EtatCabinet CHECK (EtatCabinet LIKE N'[0-9A-Z]'),
    EstDiffusee bit NOT NULL CONSTRAINT DF_Audience_EstDiffusee DEFAULT 0,
    DiffuseeLe datetime2(3) NULL,
    EstNonDisponibleWeb bit NOT NULL CONSTRAINT DF_Audience_EstNonDisponibleWeb DEFAULT 0,
    IdV2 int NULL
);

CREATE TABLE pcol.AudienceSupprimee (
    Id int NOT NULL CONSTRAINT PK_AudienceSupprimee PRIMARY KEY,
    IdAudience int NOT NULL,
    EstAudience bit NOT NULL CONSTRAINT DF_AudienceSupprimee_EstAudience DEFAULT 1,
    TypeAudience nvarchar(5) NOT NULL,
    TypesClassementAdmis nvarchar(128) NULL,
    DateAudience date NULL,
    Heure nvarchar(5) NULL,
    NombreAppels smallint NOT NULL CONSTRAINT DF_AudienceSupprimee_NombreAppels DEFAULT 0,
    ANumerosAppelAttribues bit NOT NULL CONSTRAINT DF_AudienceSupprimee_ANumerosAppelAttribues DEFAULT 0,
    EstPublique bit NOT NULL CONSTRAINT DF_AudienceSupprimee_EstPublique DEFAULT 0,
    Chambre nvarchar(5) NULL,
    Section nvarchar(10) NULL,
    EtatAudience nvarchar(5) NULL,
    DebutReel nvarchar(5) NULL,
    FinReelle nvarchar(5) NULL,
    IdJuge int NULL,
    IdParquetier int NULL,
    IdGreffierAssermente int NULL,
    Cabinet nvarchar(10) NULL,
    EtatCabinet nvarchar(1) NULL,
    CentraliseeLe datetime2(3) NULL,
    EstNonDisponibleWeb bit NOT NULL CONSTRAINT DF_AudienceSupprimee_EstNonDisponibleWeb DEFAULT 0,
    EstDiffusee bit NOT NULL CONSTRAINT DF_AudienceSupprimee_EstDiffusee DEFAULT 0,
    DiffuseeLe datetime2(3) NULL,
    SupprimeePar nvarchar(255) NOT NULL,
    SupprimeeLe datetime2(3) NOT NULL,
    IdV2 int NULL
);

CREATE TABLE pcol.AppelAffaire (
    Id int NOT NULL CONSTRAINT PK_AppelAffaire PRIMARY KEY,
    IdInstance int NULL,
    NumeroOrdre smallint NOT NULL,
    IdAudience int NOT NULL,
    IdComposition int NULL,
    TypeClassement nvarchar(5) NOT NULL,
    NumeroAppel nvarchar(6) NULL,
    HeureAppel nvarchar(5) NULL,
    EtatPreparation nvarchar(1) NOT NULL CONSTRAINT DF_AppelAffaire_EtatPreparation DEFAULT N'0' CONSTRAINT CK_AppelAffaire_EtatPreparation CHECK (EtatPreparation LIKE N'[0-9A-Z]'),
    EtatRetour nvarchar(1) NOT NULL CONSTRAINT DF_AppelAffaire_EtatRetour DEFAULT N'0' CONSTRAINT CK_AppelAffaire_EtatRetour CHECK (EtatRetour LIKE N'[0-9A-Z]'),
    CodePlumitif nvarchar(16) NULL,
    TextePlumitif nvarchar(255) NULL,
    NumeroEtape smallint NULL,
    NoteAudience nvarchar(4000) NULL,
    TexteResultatAudience nvarchar(1000) NULL,
    IdMesure int NULL,
    IdV2 int NULL
);

CREATE UNIQUE INDEX UX_TypeAudience_IdV2 ON pcol.TypeAudience (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Chambre_IdV2 ON pcol.Chambre (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Cabinet_IdV2 ON pcol.Cabinet (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Section_IdV2 ON pcol.Section (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Audience_IdV2 ON pcol.Audience (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_AudienceSupprimee_IdV2 ON pcol.AudienceSupprimee (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_AppelAffaire_IdInstance_NumeroOrdre ON pcol.AppelAffaire (IdInstance, NumeroOrdre) WHERE IdInstance IS NOT NULL;
CREATE UNIQUE INDEX UX_AppelAffaire_IdV2 ON pcol.AppelAffaire (IdV2) WHERE IdV2 IS NOT NULL;

-- Index des cles etrangeres (regles.md R4) et des colonnes que les ecrans cherchent (index de RIG v2 repris).
CREATE INDEX IX_AppelAffaire_IdAudience ON pcol.AppelAffaire (IdAudience);
CREATE INDEX IX_AppelAffaire_IdComposition ON pcol.AppelAffaire (IdComposition) WHERE IdComposition IS NOT NULL;
CREATE INDEX IX_AppelAffaire_IdMesure ON pcol.AppelAffaire (IdMesure) WHERE IdMesure IS NOT NULL;
CREATE INDEX IX_Audience_DateAudience ON pcol.Audience (DateAudience);
CREATE INDEX IX_Audience_IdJuge ON pcol.Audience (IdJuge);
CREATE INDEX IX_Audience_IdParquetier ON pcol.Audience (IdParquetier);
CREATE INDEX IX_Audience_IdGreffierAssermente ON pcol.Audience (IdGreffierAssermente);
CREATE INDEX IX_AudienceSupprimee_IdAudience ON pcol.AudienceSupprimee (IdAudience);
CREATE INDEX IX_AudienceSupprimee_IdGreffierAssermente ON pcol.AudienceSupprimee (IdGreffierAssermente);

ALTER TABLE pcol.AppelAffaire ADD CONSTRAINT FK_AppelAffaire_Audience FOREIGN KEY (IdAudience) REFERENCES pcol.Audience (Id);
ALTER TABLE pcol.Audience ADD CONSTRAINT FK_Audience_GreffierAssermente FOREIGN KEY (IdGreffierAssermente) REFERENCES ref.GreffierAssermente (Id);
ALTER TABLE pcol.AudienceSupprimee ADD CONSTRAINT FK_AudienceSupprimee_GreffierAssermente FOREIGN KEY (IdGreffierAssermente) REFERENCES ref.GreffierAssermente (Id);

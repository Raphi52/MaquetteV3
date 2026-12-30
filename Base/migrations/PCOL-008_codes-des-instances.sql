-- PCOL-008 : LES CODES DES INSTANCES (lot 21 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/instances.md).
-- apres: PCOL-003, RCS-005_registre
--
-- Cinq listes de RIG v2 a la forme unique (modele-cible.md § 2.3), avec les seuls reglages que l'application lit.

-- TYPE_CLASSEMENT : comment une affaire se presente a une audience (premier appel, renvoi, prononce...).
CREATE TABLE pcol.TypeClassement (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeClassement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeClassement_EstActif DEFAULT 1,
    EstPrononce bit NOT NULL CONSTRAINT DF_TypeClassement_EstPrononce DEFAULT 0,
    EstDeCalendrier bit NOT NULL CONSTRAINT DF_TypeClassement_EstDeCalendrier DEFAULT 0  -- l'appel vient du calendrier de l'instance
);

-- NATURE_AFFAIRE : la nomenclature des affaires, commune aux juridictions.
CREATE TABLE pcol.NatureAffaire (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_NatureAffaire PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_NatureAffaire_EstActif DEFAULT 1,
    CodeIso nvarchar(20) NULL,  -- le code que lit une autre juridiction
    OrigineIso nvarchar(2) NOT NULL CONSTRAINT DF_NatureAffaire_OrigineIso DEFAULT N'07',
    Synonyme nvarchar(16) NULL,  -- le code imprime sur une lettre recommandee
    CodeInfogreffe nvarchar(10) NULL,
    RubriqueWeb nvarchar(10) NULL
);

-- TYPE_DECISION : ce que le tribunal ou le juge peut rendre, et ce que chaque decision entraine.
CREATE TABLE pcol.TypeDecision (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeDecision PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    LibelleExhaustif nvarchar(1000) NULL,  -- la forme des editions de la decision
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeDecision_EstActif DEFAULT 1,
    NomDecision nvarchar(128) NULL,
    CodeIso nvarchar(20) NULL,  -- avec la rubrique, lus par les requetes de l'observatoire
    RubriqueCng nvarchar(5) NULL,
    Synonyme nvarchar(16) NULL,
    EstAcceptee bit NULL,  -- vide : la decision ne dit ni oui ni non (125 sur 389)
    AvantDireDroit nvarchar(1) NULL,  -- les trois suivants : ce que la saisie propose, listes AVANT_DIRE_DROIT, RESSORT et CONTRADICTOIRE (lot 31)
    Ressort nvarchar(1) NULL,
    Contradictoire nvarchar(1) NULL,
    AExpertise bit NOT NULL CONSTRAINT DF_TypeDecision_AExpertise DEFAULT 0,
    EstSursisStatuer bit NOT NULL CONSTRAINT DF_TypeDecision_EstSursisStatuer DEFAULT 0,
    ARedaction bit NOT NULL CONSTRAINT DF_TypeDecision_ARedaction DEFAULT 1,
    EstPublique bit NOT NULL CONSTRAINT DF_TypeDecision_EstPublique DEFAULT 0,
    EstDebatPublic bit NOT NULL CONSTRAINT DF_TypeDecision_EstDebatPublic DEFAULT 0,
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_TypeDecision_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    SerieRepertoire nvarchar(5) NULL,  -- la serie de numeros de la minute ; vide : pas de minute
    TypeMesure nvarchar(5) NULL,  -- liste TYPE_MESURE, jusqu'au lot 22
    ModeleDocument nvarchar(30) NULL,  -- le modele propose a la redaction (MODELE_DOCUMENT, lot 8)
    ParametreEdition nvarchar(20) NULL,
    TexteLoi nvarchar(max) NULL,
    SupplementGrosse nvarchar(100) NOT NULL CONSTRAINT DF_TypeDecision_SupplementGrosse DEFAULT N'0',  -- les copies de plus par qualite de partie
    SupplementCopie nvarchar(100) NOT NULL CONSTRAINT DF_TypeDecision_SupplementCopie DEFAULT N'0',
    SupplementExpedition nvarchar(100) NOT NULL CONSTRAINT DF_TypeDecision_SupplementExpedition DEFAULT N'0',
    APieceNumerisee bit NOT NULL CONSTRAINT DF_TypeDecision_APieceNumerisee DEFAULT 0,
    NaturePiece nvarchar(50) NULL,
    TypeDeposant nvarchar(50) NULL,
    NomDeposant nvarchar(100) NULL,
    NaturePieceCoffre nvarchar(50) NULL,
    NaturePieceTribunalDigital nvarchar(50) NULL
);
CREATE INDEX IX_TypeDecision_TypeEvenement ON pcol.TypeDecision (TypeEvenement);

-- CODE_AFFAIRE : ce que l'agent choisit a l'enrolement : il regle la numerotation, la nature, l'acte et les decisions possibles.
CREATE TABLE pcol.TypeAffaire (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeAffaire PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeAffaire_EstActif DEFAULT 1,
    TypeInstance nvarchar(2) NOT NULL CONSTRAINT DF_TypeAffaire_TypeInstance DEFAULT N'CX',
    SerieRole nvarchar(5) NULL,  -- la serie de numeros du role
    ANumeroRepertoire bit NOT NULL CONSTRAINT DF_TypeAffaire_ANumeroRepertoire DEFAULT 0,
    QualiteJuridiction nvarchar(3) NULL,  -- listes QUALIF_JURIDICTION et QUALIF_PROCEDURE, jusqu'au lot 31
    QualiteProcedure nvarchar(3) NULL,
    NatureAffaire nvarchar(10) NULL CONSTRAINT FK_TypeAffaire_NatureAffaire REFERENCES pcol.NatureAffaire (Code),
    EstAutreNatureAdmise bit NOT NULL CONSTRAINT DF_TypeAffaire_EstAutreNatureAdmise DEFAULT 0,
    NaturesAdmises nvarchar(255) NULL,  -- ces listes de codes separes par « ; » se lisent telles quelles
    NaturesExclues nvarchar(255) NULL,
    NatureParticuliere nvarchar(5) NULL,  -- liste NAT_AFF_PART, jusqu'au lot 31
    TypeActeProcedure nvarchar(3) NULL CONSTRAINT FK_TypeAffaire_TypeActeProcedure REFERENCES pcol.TypeActeProcedure (Code),
    EstAutreActeAdmis bit NOT NULL CONSTRAINT DF_TypeAffaire_EstAutreActeAdmis DEFAULT 0,
    ActesAdmis nvarchar(255) NULL,
    ActesExclus nvarchar(255) NULL,
    TypeClassement nvarchar(5) NULL CONSTRAINT FK_TypeAffaire_TypeClassement REFERENCES pcol.TypeClassement (Code),
    TypeDecision nvarchar(10) NULL CONSTRAINT FK_TypeAffaire_TypeDecision REFERENCES pcol.TypeDecision (Code),
    DecisionsAdmises nvarchar(255) NULL,
    DecisionsExclues nvarchar(255) NULL,
    ChefsAdmis nvarchar(255) NULL,
    EvenementsCreation nvarchar(255) NULL,
    TypeEvenementRegistre nvarchar(5) NULL CONSTRAINT FK_TypeAffaire_TypeEvenementRegistre REFERENCES rcs.TypeEvenementRegistre (Code),
    EstOrdonnanceProcedure bit NOT NULL CONSTRAINT DF_TypeAffaire_EstOrdonnanceProcedure DEFAULT 0,
    EstDefendeurObligatoire bit NOT NULL CONSTRAINT DF_TypeAffaire_EstDefendeurObligatoire DEFAULT 0,
    CodesInfogreffe nvarchar(15) NULL,
    TexteLoi nvarchar(512) NULL
);
CREATE INDEX IX_TypeAffaire_NatureAffaire ON pcol.TypeAffaire (NatureAffaire);
CREATE INDEX IX_TypeAffaire_TypeActeProcedure ON pcol.TypeAffaire (TypeActeProcedure);
CREATE INDEX IX_TypeAffaire_TypeClassement ON pcol.TypeAffaire (TypeClassement);
CREATE INDEX IX_TypeAffaire_TypeDecision ON pcol.TypeAffaire (TypeDecision);
CREATE INDEX IX_TypeAffaire_TypeEvenementRegistre ON pcol.TypeAffaire (TypeEvenementRegistre);

-- CODE_PLUMITIF : ce que l'audience a fait d'une affaire, et ce qui s'ensuit.
CREATE TABLE pcol.TypePlumitif (
    Code nvarchar(16) NOT NULL CONSTRAINT PK_TypePlumitif PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypePlumitif_EstActif DEFAULT 1,
    EstRenvoi bit NOT NULL CONSTRAINT DF_TypePlumitif_EstRenvoi DEFAULT 0,
    EstDelibere bit NOT NULL CONSTRAINT DF_TypePlumitif_EstDelibere DEFAULT 0,
    EstDelibereRepousse bit NOT NULL CONSTRAINT DF_TypePlumitif_EstDelibereRepousse DEFAULT 0,
    EstPrononce bit NOT NULL CONSTRAINT DF_TypePlumitif_EstPrononce DEFAULT 0,
    EstDeCalendrier bit NOT NULL CONSTRAINT DF_TypePlumitif_EstDeCalendrier DEFAULT 0,  -- le resultat impose un calendrier a l'instance
    SuiteAudience nvarchar(1) NULL CONSTRAINT CK_TypePlumitif_SuiteAudience CHECK (SuiteAudience IN (N'0', N'1', N'2')),  -- la suite passe devant : 0 un cabinet, 1 une audience, 2 rien
    DelaiSemaines nvarchar(2) NULL,
    TypeAudience nvarchar(5) NULL CONSTRAINT FK_TypePlumitif_TypeAudience REFERENCES pcol.TypeAudience (Code),
    Chambre nvarchar(5) NULL,  -- une chambre, ou « = » : celle de l'audience tenue ; d'ou l'absence de cle
    TypeClassement nvarchar(5) NULL CONSTRAINT FK_TypePlumitif_TypeClassement REFERENCES pcol.TypeClassement (Code),
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_TypePlumitif_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    TypeDecisionContentieux nvarchar(10) NULL CONSTRAINT FK_TypePlumitif_TypeDecisionContentieux REFERENCES pcol.TypeDecision (Code),
    TypeDecisionRefere nvarchar(10) NULL CONSTRAINT FK_TypePlumitif_TypeDecisionRefere REFERENCES pcol.TypeDecision (Code),
    TypeDecisionProcedure nvarchar(10) NULL CONSTRAINT FK_TypePlumitif_TypeDecisionProcedure REFERENCES pcol.TypeDecision (Code),
    EstCompatibleContentieux bit NOT NULL CONSTRAINT DF_TypePlumitif_EstCompatibleContentieux DEFAULT 0,
    EstCompatibleRefere bit NOT NULL CONSTRAINT DF_TypePlumitif_EstCompatibleRefere DEFAULT 0,
    EstCompatibleProcedure bit NOT NULL CONSTRAINT DF_TypePlumitif_EstCompatibleProcedure DEFAULT 0,
    EstCompatiblePrevention bit NOT NULL CONSTRAINT DF_TypePlumitif_EstCompatiblePrevention DEFAULT 0,
    EstCompatibleJugeCommissaire bit NOT NULL CONSTRAINT DF_TypePlumitif_EstCompatibleJugeCommissaire DEFAULT 0,
    EstCompatibleOrdonnance bit NOT NULL CONSTRAINT DF_TypePlumitif_EstCompatibleOrdonnance DEFAULT 0
);
CREATE INDEX IX_TypePlumitif_TypeAudience ON pcol.TypePlumitif (TypeAudience);
CREATE INDEX IX_TypePlumitif_TypeClassement ON pcol.TypePlumitif (TypeClassement);
CREATE INDEX IX_TypePlumitif_TypeEvenement ON pcol.TypePlumitif (TypeEvenement);
CREATE INDEX IX_TypePlumitif_TypeDecisionContentieux ON pcol.TypePlumitif (TypeDecisionContentieux);
CREATE INDEX IX_TypePlumitif_TypeDecisionRefere ON pcol.TypePlumitif (TypeDecisionRefere);
CREATE INDEX IX_TypePlumitif_TypeDecisionProcedure ON pcol.TypePlumitif (TypeDecisionProcedure);

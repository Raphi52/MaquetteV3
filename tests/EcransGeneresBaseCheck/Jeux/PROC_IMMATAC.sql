-- « Immatriculation d'un agent commercial » (PROC_IMMATAC, processus IAC de RIG v2, MODELE_PROCESSUS 1077) : lot 3 du plan-9ec7f16d, 22/12/2026. Lues par
-- LecteurImmatriculationAgent, ecrites par EcrivainImmatriculation.AgentCommercial.cs. Identifiants 903xxxx. Joue APRES PROC_IMMAT.sql (son client L11DEPOT,
-- ses motifs, ses tables d'editions et de casier) ; ses tables d'un inscrit personne physique viennent de PROC_IMMATPP.sql, joue avant les gestes.
--   9030005 D2690300005  A  guichet « NEGOCE Paul »      « À saisir »  -- validee (Apres)
--   9030006 D2690300006  A  guichet « COURTIER Ida »     « À saisir »  -- reclamee (Apres : sa lettre ARECLAREJ_10_IMP)
--   9030008 D2690300008  X  supprimee                    pas de ligne (jumeau 9030005)
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGAC'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RGAC'', YEAR(@aujourdhui), ''ALC'', 4, ''AC'', 4, 98);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RC6'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES (''RC6'', YEAR(@aujourdhui), ''LASC'', 2, ''F'', ''/'', 6, 178);
-- Les articles de RCSIAC1 (facture 26-019162 de RIG_DEV : 23,21 EUR) : le titre, 61, 63 x 5, 803.
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS) VALUES
    (9030005, ''D2690300005'', ''NEGOCE Paul'', ''A'', ''IAC'', DATEADD(day, -1, @aujourdhui), 0),
    (9030006, ''D2690300006'', ''COURTIER Ida'', ''A'', ''IAC'', DATEADD(day, -2, @aujourdhui), 0),
    (9030008, ''D2690300008'', ''IAC SUPPRIMEE'', ''X'', ''IAC'', DATEADD(day, -3, @aujourdhui), 0);', N'@aujourdhui datetime', @aujourdhui;

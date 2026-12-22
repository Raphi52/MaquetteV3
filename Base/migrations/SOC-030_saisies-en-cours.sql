-- apres: SOC-001_comptes, SOC-900_regles-modele
-- SOC-030 -- LES SAISIES COMMENCEES (lot 1 du plan-faba250a, 22/12/2026 ; docs/reconstruction/socle-preferences.md).
-- Ce qu'un agent a rempli sans l'avoir valide, pour le retrouver apres une fermeture, un plantage ou un changement de serveur RDS. Une ligne
-- par agent, ecran et contexte. A part de soc.Preference : une saisie porte des donnees de dossiers, elle s'efface une fois validee ou
-- abandonnee, et apres 30 jours sans changement (Serveur/Socle/Saisies/MenageSaisies.cs) ; une preference reste.
-- Lecture et ecriture : Serveur/Socle/Saisies/ServiceSaisies.cs.
CREATE TABLE soc.SaisieEnCours (
    IdCompte int NOT NULL CONSTRAINT FK_SaisieEnCours_Compte REFERENCES soc.Compte (Id) ON DELETE CASCADE,
    -- Compares au caractere pres : le classement de la base confondrait deux saisies que le poste distingue par une majuscule ou un accent.
    Ecran nvarchar(60) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Contexte nvarchar(200) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_SaisieEnCours_Contexte DEFAULT N'',  -- affaire, SIREN, fiche ; vide : ecran sans objet
    Contenu nvarchar(max) NOT NULL,          -- le JSON du poste, que le serveur n'interprete pas
    CommenceeLe datetime2(3) NOT NULL CONSTRAINT DF_SaisieEnCours_CommenceeLe DEFAULT SYSDATETIME(),
    ModifieeLe datetime2(3) NOT NULL CONSTRAINT DF_SaisieEnCours_ModifieeLe DEFAULT SYSDATETIME(),
    ModifieeSur nvarchar(64) NULL,           -- le serveur RDS du dernier changement
    -- Une seule saisie par agent, ecran et contexte ; sert aussi la cle etrangere et la lecture des saisies d'un agent.
    CONSTRAINT PK_SaisieEnCours PRIMARY KEY (IdCompte, Ecran, Contexte)
);
-- L'effacement quotidien par date.
CREATE INDEX IX_SaisieEnCours_ModifieeLe ON soc.SaisieEnCours (ModifieeLe);

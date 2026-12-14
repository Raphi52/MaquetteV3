-- « Édition de TVA » (lot 23 du plan-0b5d53ce, 11/12/2026) : PARAMETRE_FACTURATION, où RIG v2 range le résultat du calcul de la TVA d'un mois
-- (« Tmmaaaa<n> », « Récap TVA ») et sa validation (« Tmmaaaa9 » = « Validée ») -- FrmEditionTVA.frm SynthèseMensuelle :3713-3726 et
-- cmdValider_Click :1950-1965. Aux colonnes et aux types de RIG v2 (RigApplication\Source\BaseDeDonnées\RigDatabase\dbo\Tables\
-- PARAMETRE_FACTURATION.sql : identifiant IDENTITY) ; son déclencheur NF525 (TR_PARAMETRE_FACTURATION_JET, code 270 dans JET_STAGING) est celui
-- de la base RIG v2, absent ici. Aucune ligne : le banc n'a aucune TVA validée.
IF OBJECT_ID(N'v2.PARAMETRE_FACTURATION') IS NULL
    CREATE TABLE v2.PARAMETRE_FACTURATION (PMFCT_IDENTIFIANT varchar(8) NULL, PMFCT_LIBELLE varchar(50) NULL, PMFCT_DATE_MISE_A_JOUR datetime NULL,
        PMFCT_VALEUR varchar(128) NULL, PMFCT_ID_PMFCT int IDENTITY(1, 1) NOT NULL PRIMARY KEY);

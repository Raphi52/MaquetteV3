-- apres: REC-001
-- REC-016 : les PARAMETRES COMMUNS de l'ancien RIG (COMMUN_RIG.dbo.RIG_PARAMETRE), transferes TELS QUELS dans le schema commun de la base
-- V3 du greffe, comme REC-001_base-commune.sql et REC-013_vidiged-base.sql. Lot 39 du plan-0b5d53ce, 09/12/2026.
--
-- Pourquoi : l'ARTICLE facture d'une inscription ou d'une mention en marge et son PALIER de montant se lisent dans cette table
-- (Inscription.GetCodeArticle, Outils\DLL\RigMetier\Inscription\Inscription.cs:1220-1252 ; RigParametreInscription, Inscription.parametre.cs:
-- 538-612 et :1455-1530 : PARAM_TYPE « INSCRIPTION_CODE_ARTICLE », cle « TypeInscr=<type>;TypeForma=<formalite>[;TypeMeuble=<meuble>] » dans
-- PARAM_VALEUR_TEXT, palier dans PARAM_VALEUR_INT, article dans PARAM_VALEUR_STRING ; PARAM_TYPE « INSCRIPTION_BORNE_PALIER », bornes
-- BORNE_PALIER_<n>). Sans elle, la V3 ne pouvait que proposer l'article (EcrivainMentionsEnMarge, lot 12). Serveur\Socle\EcransGeneres\
-- ArticlesInscriptionV2.cs la lit.
--
-- Comment : colonnes, types, tailles et NULL de la classe generee de RIG v2 (D:\RigApplication\Source\Outils\DLL\RigTools\SQL\COMMON\
-- RIG_PARAMETRE.cs:40-138), cle PARAM_ID en IDENTITY (HaveAutoIdentity, :15-18) ; reprise par Serveur\Recopie\RepriseCommune.cs (famille
-- Commun), controlee colonne par colonne par tests\RepriseCommuneCheck. Toutes les lignes, tous greffes confondus : le filtre par greffe
-- (PARAM_CODE_GREFFE, sinon la ligne commune NULL) est celui des lectures, comme RIG v2.
-- Aucune instruction avant la table : le schema commun vient de REC-001 (« apres »), et tests\RepriseCommuneCheck rejoue chaque
-- « CREATE TABLE commun. » avec le texte qui le suit jusqu'a la table suivante -- un GO ici serait rejoue avec la table d'avant.

CREATE TABLE commun.RIG_PARAMETRE (
    PARAM_ID                int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_RIG_PARAMETRE PRIMARY KEY,
    PARAM_NOM               varchar(80)     NOT NULL,
    PARAM_CODE_GREFFE       varchar(40)     NULL,
    PARAM_VALEUR_LIBELLE    varchar(80)     NULL,
    PARAM_VALEUR_STRING     varchar(1000)   NULL,
    PARAM_VALEUR_INT        int             NULL,
    PARAM_VALEUR_INT1       int             NULL,
    PARAM_VALEUR_INT2       int             NULL,
    PARAM_VALEUR_BOOL       bit             NULL,
    PARAM_VALEUR_FLOAT      float           NULL,
    PARAM_VALEUR_DATE       datetime        NULL,
    PARAM_VALEUR_TEXT       varchar(max)    NULL,
    PARAM_VALEUR_JSON       varchar(max)    NULL,
    PARAM_TYPE              varchar(80)     NULL
);

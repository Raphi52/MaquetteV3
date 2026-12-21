-- apres: REC-005_reprise, SOC-001_comptes, SOC-002_droits, SOC-003_reglages, SOC-004_services, SOC-005_journal, SOC-006_courriels, SOC-007_catalogue, SOC-008_noms-contraintes, SOC-011_supervision, SOC-013_preferences, SOC-016_gestes, SOC-016_index-journaux, SOC-016_journal-jarvitel, SOC-017_erreurs, SOC-018_chaines, SOC-019_certificat, SOC-022_defauts, SOC-023_visibilite_recherche, SOC-024_domaine_fonction, SOC-025_categorie_ged_fonction, SOC-026_analyse_depots, SOC-027_boite-jarvitel, SOC-028_modifications-dossier, SOC-064_gabarits-reda
-- Regles du modele neuf (docs/reconstruction/modele-v3/regles.md, lot 2 du plan plan-ed72ac5b, 21/12/2026) pour le schema soc (socle).
-- Genere a partir du catalogue d'une base ou toutes les migrations precedentes sont jouees, puis relu ; banc tests/ModeleV3Check.
--   types : 212 colonne(s) de 51 table(s) (11 char, 8 datetime, 193 varchar) :
--     varchar(n) -> nvarchar(n) (au-dela de 4000 : nvarchar(max) et un CHECK garde la borne), char(n) -> nchar(n), datetime -> datetime2(3),
--     smalldatetime -> datetime2(0), float -> decimal(38,12). datetime2(3) et non (7) : .NET lit un datetime arrondi a la
--     milliseconde ; datetime2(3) garde exactement cette valeur, (7) garderait les 1/300 s (.0033333) et la ferait changer.
--   Les index, contraintes (PK, UQ, CHECK, DEFAULT) et colonnes calculees qui tiennent une colonne changee sont defaits
--   puis refaits a l'identique, sous le meme nom (litteraux des filtres et CHECK en N'...').
--   index : 17 cle(s) etrangere(s) sans index en recoivent un (IX_<Table>_<Colonnes>).

-- Les 8 cle(s) etrangere(s) qui tiennent une colonne changee : defaites ici, refaites (WITH CHECK) a la fin.
ALTER TABLE soc.CompteFonction DROP CONSTRAINT [FK_CompteFonction_Fonction];
ALTER TABLE soc.CompteRole DROP CONSTRAINT [FK_CompteRole_Role];
ALTER TABLE soc.DuplicataSigne DROP CONSTRAINT [FK_DuplicataSigne_Facture];
ALTER TABLE soc.GreffeInfoV2 DROP CONSTRAINT [FK_GreffeInfoV2_Greffe];
ALTER TABLE soc.Journal DROP CONSTRAINT [FK_Journal_Famille];
ALTER TABLE soc.ModeleMessageListe DROP CONSTRAINT [FK_ModeleMessageListe_Modele];
ALTER TABLE soc.RoleFonction DROP CONSTRAINT [FK_RoleFonction_Fonction];
ALTER TABLE soc.RoleFonction DROP CONSTRAINT [FK_RoleFonction_Role];

-- soc.AlerteExploitation : Cle varchar(240) -> nvarchar(240), Regle varchar(30) -> nvarchar(30), CodeGreffe varchar(20) -> nvarchar(20), Traitement varchar(100) -> nvarchar(100), Canal varchar(40) -> nvarchar(40)
DROP INDEX [UX_AlerteExploitation_Ouverte] ON soc.AlerteExploitation;
ALTER TABLE soc.AlerteExploitation DROP CONSTRAINT [CK_AlerteExploitation_Regle];
ALTER TABLE soc.AlerteExploitation ALTER COLUMN [Cle] nvarchar(240) NOT NULL;
ALTER TABLE soc.AlerteExploitation ALTER COLUMN [Regle] nvarchar(30) NOT NULL;
ALTER TABLE soc.AlerteExploitation ALTER COLUMN [CodeGreffe] nvarchar(20) NULL;
ALTER TABLE soc.AlerteExploitation ALTER COLUMN [Traitement] nvarchar(100) NOT NULL;
ALTER TABLE soc.AlerteExploitation ALTER COLUMN [Canal] nvarchar(40) NULL;

-- soc.AnalyseDepot : VersionMoteur varchar(20) -> nvarchar(20), EmpreinteFlux char(64) -> nchar(64), EmpreintePieces char(64) -> nchar(64), Etat varchar(10) -> nvarchar(10), Synthese varchar(12) -> nvarchar(12), LanceePar varchar(35) -> nvarchar(35)
DROP INDEX [UX_AnalyseDepot_EnCours] ON soc.AnalyseDepot;
ALTER TABLE soc.AnalyseDepot DROP CONSTRAINT [CK_AnalyseDepot_Etat];
ALTER TABLE soc.AnalyseDepot DROP CONSTRAINT [CK_AnalyseDepot_Fin];
ALTER TABLE soc.AnalyseDepot DROP CONSTRAINT [CK_AnalyseDepot_Finie];
ALTER TABLE soc.AnalyseDepot DROP CONSTRAINT [CK_AnalyseDepot_Raison];
ALTER TABLE soc.AnalyseDepot DROP CONSTRAINT [CK_AnalyseDepot_Synthese];
ALTER TABLE soc.AnalyseDepot ALTER COLUMN [VersionMoteur] nvarchar(20) NOT NULL;
ALTER TABLE soc.AnalyseDepot ALTER COLUMN [EmpreinteFlux] nchar(64) NOT NULL;
ALTER TABLE soc.AnalyseDepot ALTER COLUMN [EmpreintePieces] nchar(64) NOT NULL;
ALTER TABLE soc.AnalyseDepot ALTER COLUMN [Etat] nvarchar(10) NOT NULL;
ALTER TABLE soc.AnalyseDepot ALTER COLUMN [Synthese] nvarchar(12) NULL;
ALTER TABLE soc.AnalyseDepot ALTER COLUMN [LanceePar] nvarchar(35) NOT NULL;

-- soc.ArchiveFiscale : Empreinte char(64) -> nchar(64), Sceau varchar(120) -> nvarchar(120)
ALTER TABLE soc.ArchiveFiscale ALTER COLUMN [Empreinte] nchar(64) NOT NULL;
ALTER TABLE soc.ArchiveFiscale ALTER COLUMN [Sceau] nvarchar(120) NOT NULL;

-- soc.AvisAnalyseDepot : Controle varchar(80) -> nvarchar(80), Agent varchar(35) -> nvarchar(35)
DROP INDEX [UX_AvisAnalyseDepot_Actuel] ON soc.AvisAnalyseDepot;
ALTER TABLE soc.AvisAnalyseDepot ALTER COLUMN [Controle] nvarchar(80) NOT NULL;
ALTER TABLE soc.AvisAnalyseDepot ALTER COLUMN [Agent] nvarchar(35) NOT NULL;

-- soc.Certification : CodeGreffe varchar(20) -> nvarchar(20), Fuseau varchar(64) -> nvarchar(64)
ALTER TABLE soc.Certification ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE soc.Certification ALTER COLUMN [Fuseau] nvarchar(64) NOT NULL;

-- soc.CertificatLogiciel : Logiciel varchar(10) -> nvarchar(10), VersionCouverte varchar(20) -> nvarchar(20)
DROP INDEX [IX_CertificatLogiciel_Logiciel] ON soc.CertificatLogiciel;
ALTER TABLE soc.CertificatLogiciel DROP CONSTRAINT [CK_CertificatLogiciel_Logiciel];
ALTER TABLE soc.CertificatLogiciel ALTER COLUMN [Logiciel] nvarchar(10) NOT NULL;
ALTER TABLE soc.CertificatLogiciel ALTER COLUMN [VersionCouverte] nvarchar(20) NOT NULL;

-- soc.CleSignature : Empreinte char(64) -> nchar(64), Algorithme varchar(30) -> nvarchar(30)
ALTER TABLE soc.CleSignature DROP CONSTRAINT [UQ_CleSignature_Empreinte];
ALTER TABLE soc.CleSignature ALTER COLUMN [Empreinte] nchar(64) NOT NULL;
ALTER TABLE soc.CleSignature ALTER COLUMN [Algorithme] nvarchar(30) NOT NULL;

-- soc.CodeEvenement : Exigibilite char(1) -> nchar(1)
ALTER TABLE soc.CodeEvenement ALTER COLUMN [Exigibilite] nchar(1) NOT NULL;

-- soc.Compte : CompteWindows varchar(35) -> nvarchar(35), Nom varchar(35) -> nvarchar(35), Prenom varchar(35) -> nvarchar(35), Abrege varchar(16) -> nvarchar(16), Civilite varchar(7) -> nvarchar(7), CodeGreffe varchar(4) -> nvarchar(4), DateCreation datetime -> datetime2(3)
ALTER TABLE soc.Compte DROP CONSTRAINT [UQ_Compte_CompteWindows];
ALTER TABLE soc.Compte ALTER COLUMN [CompteWindows] nvarchar(35) NOT NULL;
ALTER TABLE soc.Compte ALTER COLUMN [Nom] nvarchar(35) NOT NULL;
ALTER TABLE soc.Compte ALTER COLUMN [Prenom] nvarchar(35) NOT NULL;
ALTER TABLE soc.Compte ALTER COLUMN [Abrege] nvarchar(16) NOT NULL;
ALTER TABLE soc.Compte ALTER COLUMN [Civilite] nvarchar(7) NOT NULL;
ALTER TABLE soc.Compte ALTER COLUMN [CodeGreffe] nvarchar(4) NULL;
ALTER TABLE soc.Compte ALTER COLUMN [DateCreation] datetime2(3) NULL;

-- soc.CompteFonction : Fonction varchar(40) -> nvarchar(40), Origine varchar(12) -> nvarchar(12), Detail varchar(80) -> nvarchar(80)
ALTER TABLE soc.CompteFonction DROP CONSTRAINT [PK_CompteFonction];
ALTER TABLE soc.CompteFonction DROP CONSTRAINT [CK_CompteFonction_Origine];
ALTER TABLE soc.CompteFonction ALTER COLUMN [Fonction] nvarchar(40) NOT NULL;
ALTER TABLE soc.CompteFonction ALTER COLUMN [Origine] nvarchar(12) NOT NULL;
ALTER TABLE soc.CompteFonction ALTER COLUMN [Detail] nvarchar(80) NULL;

-- soc.CompteRole : Role varchar(40) -> nvarchar(40)
ALTER TABLE soc.CompteRole DROP CONSTRAINT [PK_CompteRole];
ALTER TABLE soc.CompteRole ALTER COLUMN [Role] nvarchar(40) NOT NULL;

-- soc.ConservationTechnique : Journal varchar(20) -> nvarchar(20), Niveau varchar(20) -> nvarchar(20)
ALTER TABLE soc.ConservationTechnique DROP CONSTRAINT [PK_ConservationTechnique];
ALTER TABLE soc.ConservationTechnique ALTER COLUMN [Journal] nvarchar(20) NOT NULL;
ALTER TABLE soc.ConservationTechnique ALTER COLUMN [Niveau] nvarchar(20) NOT NULL;

-- soc.CourrielEnvoye : Sujet varchar(200) -> nvarchar(200), Corps varchar(4000) -> nvarchar(4000), Expediteur varchar(200) -> nvarchar(200), Reponse varchar(200) -> nvarchar(200), Copie varchar(200) -> nvarchar(200), Destinataires varchar(2000) -> nvarchar(2000), DateEnvoi datetime -> datetime2(3), TypeModele varchar(40) -> nvarchar(40)
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [Sujet] nvarchar(200) NOT NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [Corps] nvarchar(4000) NOT NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [Expediteur] nvarchar(200) NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [Reponse] nvarchar(200) NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [Copie] nvarchar(200) NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [Destinataires] nvarchar(2000) NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [DateEnvoi] datetime2(3) NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN [TypeModele] nvarchar(40) NULL;

-- soc.DefautSignale : Suivi char(9) -> nchar(9), CodeGreffe varchar(20) -> nvarchar(20), Compte varchar(35) -> nvarchar(35), Poste varchar(120) -> nvarchar(120), CodeEcran varchar(60) -> nvarchar(60), Version varchar(30) -> nvarchar(30), DerniereErreur char(9) -> nchar(9)
DROP INDEX [IX_DefautSignale_Instant] ON soc.DefautSignale;
ALTER TABLE soc.DefautSignale DROP CONSTRAINT [UX_DefautSignale_Suivi];
ALTER TABLE soc.DefautSignale ALTER COLUMN [Suivi] nchar(9) NOT NULL;
ALTER TABLE soc.DefautSignale ALTER COLUMN [CodeGreffe] nvarchar(20) NULL;
ALTER TABLE soc.DefautSignale ALTER COLUMN [Compte] nvarchar(35) NULL;
ALTER TABLE soc.DefautSignale ALTER COLUMN [Poste] nvarchar(120) NOT NULL;
ALTER TABLE soc.DefautSignale ALTER COLUMN [CodeEcran] nvarchar(60) NULL;
ALTER TABLE soc.DefautSignale ALTER COLUMN [Version] nvarchar(30) NULL;
ALTER TABLE soc.DefautSignale ALTER COLUMN [DerniereErreur] nchar(9) NULL;

-- soc.DocumentAgent : Nature varchar(10) -> nvarchar(10), DeposePar varchar(80) -> nvarchar(80), RemisServeur varchar(64) -> nvarchar(64), RemisSession varchar(64) -> nvarchar(64)
ALTER TABLE soc.DocumentAgent DROP CONSTRAINT [CK_DocumentAgent_Nature];
ALTER TABLE soc.DocumentAgent ALTER COLUMN [Nature] nvarchar(10) NOT NULL;
ALTER TABLE soc.DocumentAgent ALTER COLUMN [DeposePar] nvarchar(80) NOT NULL;
ALTER TABLE soc.DocumentAgent ALTER COLUMN [RemisServeur] nvarchar(64) NULL;
ALTER TABLE soc.DocumentAgent ALTER COLUMN [RemisSession] nvarchar(64) NULL;

-- soc.DuplicataSigne : NumeroFacture varchar(25) -> nvarchar(25), Signature varchar(120) -> nvarchar(120)
ALTER TABLE soc.DuplicataSigne DROP CONSTRAINT [UQ_DuplicataSigne_Rang];
ALTER TABLE soc.DuplicataSigne ALTER COLUMN [NumeroFacture] nvarchar(25) NOT NULL;
ALTER TABLE soc.DuplicataSigne ALTER COLUMN [Signature] nvarchar(120) NOT NULL;

-- soc.EchangeJarvitel : Agent varchar(35) -> nvarchar(35), Greffe varchar(20) -> nvarchar(20), SessionApp varchar(64) -> nvarchar(64), FilAutowin varchar(17) -> nvarchar(17)
DROP INDEX [UX_EchangeJarvitel_Fil] ON soc.EchangeJarvitel;
DROP INDEX [IX_EchangeJarvitel_Agent] ON soc.EchangeJarvitel;
ALTER TABLE soc.EchangeJarvitel DROP CONSTRAINT [CK_EchangeJarvitel_Fil];
ALTER TABLE soc.EchangeJarvitel ALTER COLUMN [Agent] nvarchar(35) NOT NULL;
ALTER TABLE soc.EchangeJarvitel ALTER COLUMN [Greffe] nvarchar(20) NOT NULL;
ALTER TABLE soc.EchangeJarvitel ALTER COLUMN [SessionApp] nvarchar(64) NOT NULL;
ALTER TABLE soc.EchangeJarvitel ALTER COLUMN [FilAutowin] nvarchar(17) NULL;

-- soc.EncaissementSigne : Numero varchar(32) -> nvarchar(32), Signature varchar(120) -> nvarchar(120)
ALTER TABLE soc.EncaissementSigne DROP CONSTRAINT [UQ_EncaissementSigne_Numero];
ALTER TABLE soc.EncaissementSigne ALTER COLUMN [Numero] nvarchar(32) NOT NULL;
ALTER TABLE soc.EncaissementSigne ALTER COLUMN [Signature] nvarchar(120) NOT NULL;

-- soc.ErreurTechnique : Suivi char(9) -> nchar(9), Niveau varchar(13) -> nvarchar(13), Origine varchar(10) -> nvarchar(10), CodeGreffe varchar(20) -> nvarchar(20), Compte varchar(35) -> nvarchar(35), Serveur varchar(120) -> nvarchar(120), Programme varchar(200) -> nvarchar(200), Type varchar(200) -> nvarchar(200)
DROP INDEX [IX_ErreurTechnique_Instant] ON soc.ErreurTechnique;
DROP INDEX [IX_ErreurTechnique_Suivi] ON soc.ErreurTechnique;
ALTER TABLE soc.ErreurTechnique DROP CONSTRAINT [CK_ErreurTechnique_Niveau];
ALTER TABLE soc.ErreurTechnique DROP CONSTRAINT [CK_ErreurTechnique_Origine];
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [Suivi] nchar(9) NOT NULL;
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [Niveau] nvarchar(13) NOT NULL;
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [Origine] nvarchar(10) NOT NULL;
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [CodeGreffe] nvarchar(20) NULL;
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [Compte] nvarchar(35) NULL;
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [Serveur] nvarchar(120) NOT NULL;
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [Programme] nvarchar(200) NOT NULL;
ALTER TABLE soc.ErreurTechnique ALTER COLUMN [Type] nvarchar(200) NULL;

-- soc.EtatChaine : Chaine varchar(3) -> nvarchar(3)
ALTER TABLE soc.EtatChaine DROP CONSTRAINT [PK_EtatChaine];
ALTER TABLE soc.EtatChaine DROP CONSTRAINT [CK_EtatChaine_Chaine];
ALTER TABLE soc.EtatChaine DROP CONSTRAINT [CK_EtatChaine_Exercice];
ALTER TABLE soc.EtatChaine DROP CONSTRAINT [CK_EtatChaine_Purge];
ALTER TABLE soc.EtatChaine ALTER COLUMN [Chaine] nvarchar(3) NOT NULL;

-- soc.EtatGreffe : CodeGreffe varchar(20) -> nvarchar(20), Sante varchar(22) -> nvarchar(22), DerniereMigration varchar(200) -> nvarchar(200)
ALTER TABLE soc.EtatGreffe DROP CONSTRAINT [PK_EtatGreffe];
ALTER TABLE soc.EtatGreffe DROP CONSTRAINT [CK_EtatGreffe_Sante];
ALTER TABLE soc.EtatGreffe ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE soc.EtatGreffe ALTER COLUMN [Sante] nvarchar(22) NOT NULL;
ALTER TABLE soc.EtatGreffe ALTER COLUMN [DerniereMigration] nvarchar(200) NULL;

-- soc.EtatTraitement : Serveur varchar(120) -> nvarchar(120), Traitement varchar(100) -> nvarchar(100), CodeGreffe varchar(20) -> nvarchar(20), Etat varchar(20) -> nvarchar(20)
ALTER TABLE soc.EtatTraitement DROP CONSTRAINT [PK_EtatTraitement];
ALTER TABLE soc.EtatTraitement DROP CONSTRAINT [CK_EtatTraitement_Etat];
ALTER TABLE soc.EtatTraitement ALTER COLUMN [Serveur] nvarchar(120) NOT NULL;
ALTER TABLE soc.EtatTraitement ALTER COLUMN [Traitement] nvarchar(100) NOT NULL;
ALTER TABLE soc.EtatTraitement ALTER COLUMN [CodeGreffe] nvarchar(20) NULL;
ALTER TABLE soc.EtatTraitement ALTER COLUMN [Etat] nvarchar(20) NOT NULL;

-- soc.EtatTraitementHistorique : Serveur varchar(120) -> nvarchar(120), Traitement varchar(100) -> nvarchar(100), CodeGreffe varchar(20) -> nvarchar(20), Etat varchar(20) -> nvarchar(20)
ALTER TABLE soc.EtatTraitementHistorique ALTER COLUMN [Serveur] nvarchar(120) NOT NULL;
ALTER TABLE soc.EtatTraitementHistorique ALTER COLUMN [Traitement] nvarchar(100) NOT NULL;
ALTER TABLE soc.EtatTraitementHistorique ALTER COLUMN [CodeGreffe] nvarchar(20) NULL;
ALTER TABLE soc.EtatTraitementHistorique ALTER COLUMN [Etat] nvarchar(20) NOT NULL;

-- soc.EvenementTechnique : Libelle varchar(120) -> nvarchar(120), Auteur varchar(80) -> nvarchar(80), Chaine varchar(3) -> nvarchar(3), Signature varchar(120) -> nvarchar(120)
DROP INDEX [IX_EvenementTechnique_Instant] ON soc.EvenementTechnique;
DROP INDEX [UX_EvenementTechnique_MaillonJp] ON soc.EvenementTechnique;
DROP INDEX [UX_EvenementTechnique_MaillonJnp] ON soc.EvenementTechnique;
ALTER TABLE soc.EvenementTechnique DROP CONSTRAINT [CK_EvenementTechnique_Chaine];
ALTER TABLE soc.EvenementTechnique DROP CONSTRAINT [CK_EvenementTechnique_Signe];
ALTER TABLE soc.EvenementTechnique ALTER COLUMN [Libelle] nvarchar(120) NOT NULL;
ALTER TABLE soc.EvenementTechnique ALTER COLUMN [Auteur] nvarchar(80) NOT NULL;
ALTER TABLE soc.EvenementTechnique ALTER COLUMN [Chaine] nvarchar(3) NULL;
ALTER TABLE soc.EvenementTechnique ALTER COLUMN [Signature] nvarchar(120) NULL;

-- soc.FactureSignee : Numero varchar(25) -> nvarchar(25), Nature varchar(7) -> nvarchar(7), CodePostal varchar(10) -> nvarchar(10), TvaIntra varchar(15) -> nvarchar(15), Signature varchar(120) -> nvarchar(120)
ALTER TABLE soc.FactureSignee DROP CONSTRAINT [UQ_FactureSignee_Numero];
ALTER TABLE soc.FactureSignee DROP CONSTRAINT [CK_FactureSignee_Nature];
ALTER TABLE soc.FactureSignee ALTER COLUMN [Numero] nvarchar(25) NOT NULL;
ALTER TABLE soc.FactureSignee ALTER COLUMN [Nature] nvarchar(7) NOT NULL;
ALTER TABLE soc.FactureSignee ALTER COLUMN [CodePostal] nvarchar(10) NULL;
ALTER TABLE soc.FactureSignee ALTER COLUMN [TvaIntra] nvarchar(15) NULL;
ALTER TABLE soc.FactureSignee ALTER COLUMN [Signature] nvarchar(120) NOT NULL;

-- soc.FamilleJournal : Famille varchar(30) -> nvarchar(30), Libelle varchar(60) -> nvarchar(60)
ALTER TABLE soc.FamilleJournal DROP CONSTRAINT [PK_FamilleJournal];
ALTER TABLE soc.FamilleJournal ALTER COLUMN [Famille] nvarchar(30) NOT NULL;
ALTER TABLE soc.FamilleJournal ALTER COLUMN [Libelle] nvarchar(60) NOT NULL;

-- soc.FileTraitement : Traitement varchar(100) -> nvarchar(100), CodeGreffe varchar(20) -> nvarchar(20), Etat varchar(10) -> nvarchar(10)
DROP INDEX [IX_FileTraitement_File] ON soc.FileTraitement;
ALTER TABLE soc.FileTraitement DROP CONSTRAINT [CK_FileTraitement_Etat];
ALTER TABLE soc.FileTraitement ALTER COLUMN [Traitement] nvarchar(100) NOT NULL;
ALTER TABLE soc.FileTraitement ALTER COLUMN [CodeGreffe] nvarchar(20) NULL;
ALTER TABLE soc.FileTraitement ALTER COLUMN [Etat] nvarchar(10) NOT NULL;

-- soc.Fonction : Code varchar(40) -> nvarchar(40), Libelle varchar(110) -> nvarchar(110), TypeV2 varchar(40) -> nvarchar(40), CategorieGed varchar(100) -> nvarchar(100)
ALTER TABLE soc.Fonction DROP CONSTRAINT [PK_Fonction];
ALTER TABLE soc.Fonction ALTER COLUMN [Code] nvarchar(40) NOT NULL;
ALTER TABLE soc.Fonction ALTER COLUMN [Libelle] nvarchar(110) NOT NULL;
ALTER TABLE soc.Fonction ALTER COLUMN [TypeV2] nvarchar(40) NOT NULL;
ALTER TABLE soc.Fonction ALTER COLUMN [CategorieGed] nvarchar(100) NULL;

-- soc.GabaritReda : TypeEdition varchar(20) -> nvarchar(20), Partie varchar(6) -> nvarchar(6), Empreinte char(32) -> nchar(32)
ALTER TABLE soc.GabaritReda DROP CONSTRAINT [UQ_GabaritReda];
ALTER TABLE soc.GabaritReda DROP CONSTRAINT [CK_GabaritReda_Partie];
ALTER TABLE soc.GabaritReda ALTER COLUMN [TypeEdition] nvarchar(20) NOT NULL;
ALTER TABLE soc.GabaritReda ALTER COLUMN [Partie] nvarchar(6) NOT NULL;
ALTER TABLE soc.GabaritReda ALTER COLUMN [Empreinte] nchar(32) NOT NULL;

-- soc.GrandTotalEncaissements : Type varchar(5) -> nvarchar(5), Periode varchar(8) -> nvarchar(8), Signature varchar(120) -> nvarchar(120)
ALTER TABLE soc.GrandTotalEncaissements DROP CONSTRAINT [UQ_GrandTotalEncaissements_Periode];
ALTER TABLE soc.GrandTotalEncaissements DROP CONSTRAINT [CK_GrandTotalEncaissements_Type];
ALTER TABLE soc.GrandTotalEncaissements ALTER COLUMN [Type] nvarchar(5) NOT NULL;
ALTER TABLE soc.GrandTotalEncaissements ALTER COLUMN [Periode] nvarchar(8) NOT NULL;
ALTER TABLE soc.GrandTotalEncaissements ALTER COLUMN [Signature] nvarchar(120) NOT NULL;

-- soc.GrandTotalFactures : Type varchar(5) -> nvarchar(5), Periode varchar(8) -> nvarchar(8), Signature varchar(120) -> nvarchar(120)
ALTER TABLE soc.GrandTotalFactures DROP CONSTRAINT [UQ_GrandTotalFactures_Periode];
ALTER TABLE soc.GrandTotalFactures DROP CONSTRAINT [CK_GrandTotalFactures_Type];
ALTER TABLE soc.GrandTotalFactures ALTER COLUMN [Type] nvarchar(5) NOT NULL;
ALTER TABLE soc.GrandTotalFactures ALTER COLUMN [Periode] nvarchar(8) NOT NULL;
ALTER TABLE soc.GrandTotalFactures ALTER COLUMN [Signature] nvarchar(120) NOT NULL;

-- soc.Greffe : CodeGreffe varchar(20) -> nvarchar(20), Nom varchar(80) -> nvarchar(80), Serveur varchar(128) -> nvarchar(128), BaseV2 varchar(128) -> nvarchar(128), BaseV3 varchar(128) -> nvarchar(128), Fuseau varchar(64) -> nvarchar(64), ModifiePar varchar(128) -> nvarchar(128)
ALTER TABLE soc.Greffe DROP CONSTRAINT [UQ_Greffe_BaseV2];
ALTER TABLE soc.Greffe DROP CONSTRAINT [UQ_Greffe_BaseV3];
ALTER TABLE soc.Greffe DROP CONSTRAINT [PK_Greffe];
ALTER TABLE soc.Greffe DROP CONSTRAINT [CK_Greffe_PassageAvecFuseau];
ALTER TABLE soc.Greffe ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE soc.Greffe ALTER COLUMN [Nom] nvarchar(80) NOT NULL;
ALTER TABLE soc.Greffe ALTER COLUMN [Serveur] nvarchar(128) NOT NULL;
ALTER TABLE soc.Greffe ALTER COLUMN [BaseV2] nvarchar(128) NOT NULL;
ALTER TABLE soc.Greffe ALTER COLUMN [BaseV3] nvarchar(128) NOT NULL;
ALTER TABLE soc.Greffe ALTER COLUMN [Fuseau] nvarchar(64) NULL;
ALTER TABLE soc.Greffe ALTER COLUMN [ModifiePar] nvarchar(128) NOT NULL;

-- soc.GreffeHistorique : Operation char(1) -> nchar(1), CodeGreffe varchar(20) -> nvarchar(20), Nom varchar(80) -> nvarchar(80), Serveur varchar(128) -> nvarchar(128), BaseV2 varchar(128) -> nvarchar(128), BaseV3 varchar(128) -> nvarchar(128), Fuseau varchar(64) -> nvarchar(64), ModifiePar varchar(128) -> nvarchar(128)
DROP INDEX [IX_GreffeHistorique_Code] ON soc.GreffeHistorique;
ALTER TABLE soc.GreffeHistorique DROP CONSTRAINT [CK_GreffeHistorique_Operation];
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [Operation] nchar(1) NOT NULL;
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [Nom] nvarchar(80) NOT NULL;
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [Serveur] nvarchar(128) NOT NULL;
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [BaseV2] nvarchar(128) NOT NULL;
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [BaseV3] nvarchar(128) NOT NULL;
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [Fuseau] nvarchar(64) NULL;
ALTER TABLE soc.GreffeHistorique ALTER COLUMN [ModifiePar] nvarchar(128) NOT NULL;

-- soc.GreffeInfoV2 : CodeGreffe varchar(20) -> nvarchar(20), Colonne varchar(128) -> nvarchar(128), TypeV2 varchar(40) -> nvarchar(40)
ALTER TABLE soc.GreffeInfoV2 DROP CONSTRAINT [PK_GreffeInfoV2];
ALTER TABLE soc.GreffeInfoV2 ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE soc.GreffeInfoV2 ALTER COLUMN [Colonne] nvarchar(128) NOT NULL;
ALTER TABLE soc.GreffeInfoV2 ALTER COLUMN [TypeV2] nvarchar(40) NOT NULL;

-- soc.Journal : Source varchar(10) -> nvarchar(10), Agent varchar(80) -> nvarchar(80), CompteV2 varchar(35) -> nvarchar(35), Ecran varchar(80) -> nvarchar(80), Famille varchar(30) -> nvarchar(30), Objet varchar(120) -> nvarchar(120), IdObjet varchar(40) -> nvarchar(40), Verbe varchar(20) -> nvarchar(20), Jarvitel varchar(20) -> nvarchar(20)
DROP INDEX [IX_Journal_Ecran] ON soc.Journal;
ALTER TABLE soc.Journal DROP CONSTRAINT [CK_Journal_Auteur];
ALTER TABLE soc.Journal DROP CONSTRAINT [CK_Journal_Jarvitel];
ALTER TABLE soc.Journal DROP CONSTRAINT [CK_Journal_Source];
ALTER TABLE soc.Journal DROP CONSTRAINT [CK_Journal_Verbe];
ALTER TABLE soc.Journal ALTER COLUMN [Source] nvarchar(10) NOT NULL;
ALTER TABLE soc.Journal ALTER COLUMN [Agent] nvarchar(80) NULL;
ALTER TABLE soc.Journal ALTER COLUMN [CompteV2] nvarchar(35) NULL;
ALTER TABLE soc.Journal ALTER COLUMN [Ecran] nvarchar(80) NULL;
ALTER TABLE soc.Journal ALTER COLUMN [Famille] nvarchar(30) NOT NULL;
ALTER TABLE soc.Journal ALTER COLUMN [Objet] nvarchar(120) NOT NULL;
ALTER TABLE soc.Journal ALTER COLUMN [IdObjet] nvarchar(40) NULL;
ALTER TABLE soc.Journal ALTER COLUMN [Verbe] nvarchar(20) NOT NULL;
ALTER TABLE soc.Journal ALTER COLUMN [Jarvitel] nvarchar(20) NULL;

-- soc.JournalDroits : CompteVise varchar(35) -> nvarchar(35), Role varchar(40) -> nvarchar(40), Sens varchar(7) -> nvarchar(7), Auteur varchar(80) -> nvarchar(80), Ecran varchar(80) -> nvarchar(80)
ALTER TABLE soc.JournalDroits DROP CONSTRAINT [CK_JournalDroits_Sens];
ALTER TABLE soc.JournalDroits ALTER COLUMN [CompteVise] nvarchar(35) NOT NULL;
ALTER TABLE soc.JournalDroits ALTER COLUMN [Role] nvarchar(40) NOT NULL;
ALTER TABLE soc.JournalDroits ALTER COLUMN [Sens] nvarchar(7) NOT NULL;
ALTER TABLE soc.JournalDroits ALTER COLUMN [Auteur] nvarchar(80) NOT NULL;
ALTER TABLE soc.JournalDroits ALTER COLUMN [Ecran] nvarchar(80) NULL;

-- soc.ListeDiffusion : Code varchar(35) -> nvarchar(35), Libelle varchar(200) -> nvarchar(200), Adresses varchar(7000) -> nvarchar(max), Prive varchar(200) -> nvarchar(200)
ALTER TABLE soc.ListeDiffusion ALTER COLUMN [Code] nvarchar(35) NOT NULL;
ALTER TABLE soc.ListeDiffusion ALTER COLUMN [Libelle] nvarchar(200) NOT NULL;
ALTER TABLE soc.ListeDiffusion ALTER COLUMN [Adresses] nvarchar(max) NOT NULL;
ALTER TABLE soc.ListeDiffusion ALTER COLUMN [Prive] nvarchar(200) NULL;

-- soc.MessageJarvitel : Sens varchar(8) -> nvarchar(8), Etat varchar(8) -> nvarchar(8)
DROP INDEX [IX_MessageJarvitel_APrendre] ON soc.MessageJarvitel;
ALTER TABLE soc.MessageJarvitel DROP CONSTRAINT [CK_MessageJarvitel_Sens];
ALTER TABLE soc.MessageJarvitel ALTER COLUMN [Sens] nvarchar(8) NOT NULL;
ALTER TABLE soc.MessageJarvitel ALTER COLUMN [Etat] nvarchar(8) NOT NULL;

-- soc.ModeleCourriel : Code varchar(40) -> nvarchar(40), DateModif datetime -> datetime2(3), AuteurModif varchar(50) -> nvarchar(50)
ALTER TABLE soc.ModeleCourriel DROP CONSTRAINT [PK_ModeleCourriel];
ALTER TABLE soc.ModeleCourriel ALTER COLUMN [Code] nvarchar(40) NOT NULL;
ALTER TABLE soc.ModeleCourriel ALTER COLUMN [DateModif] datetime2(3) NULL;
ALTER TABLE soc.ModeleCourriel ALTER COLUMN [AuteurModif] nvarchar(50) NULL;

-- soc.ModeleMessage : Type varchar(40) -> nvarchar(40), Sujet varchar(200) -> nvarchar(200), Corps varchar(4000) -> nvarchar(4000), Expediteur varchar(200) -> nvarchar(200), Reponse varchar(200) -> nvarchar(200), Copie varchar(200) -> nvarchar(200), LibelleEcran varchar(100) -> nvarchar(100), DestinataireDefaut varchar(200) -> nvarchar(200), Signature varchar(2000) -> nvarchar(2000)
ALTER TABLE soc.ModeleMessage DROP CONSTRAINT [PK_ModeleMessage];
ALTER TABLE soc.ModeleMessage ALTER COLUMN [Type] nvarchar(40) NOT NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [Sujet] nvarchar(200) NOT NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [Corps] nvarchar(4000) NOT NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [Expediteur] nvarchar(200) NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [Reponse] nvarchar(200) NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [Copie] nvarchar(200) NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [LibelleEcran] nvarchar(100) NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [DestinataireDefaut] nvarchar(200) NULL;
ALTER TABLE soc.ModeleMessage ALTER COLUMN [Signature] nvarchar(2000) NULL;

-- soc.ModeleMessageListe : TypeModele varchar(40) -> nvarchar(40)
ALTER TABLE soc.ModeleMessageListe ALTER COLUMN [TypeModele] nvarchar(40) NOT NULL;

-- soc.ModificationDossier : Numero varchar(30) -> nvarchar(30), Processus varchar(40) -> nvarchar(40), VersionLue char(64) -> nchar(64)
ALTER TABLE soc.ModificationDossier ALTER COLUMN [Numero] nvarchar(30) NOT NULL;
ALTER TABLE soc.ModificationDossier ALTER COLUMN [Processus] nvarchar(40) NOT NULL;
ALTER TABLE soc.ModificationDossier ALTER COLUMN [VersionLue] nchar(64) NOT NULL;

-- soc.ParametreGreffe : Colonne varchar(128) -> nvarchar(128), TypeV2 varchar(40) -> nvarchar(40), AuteurModif varchar(50) -> nvarchar(50), DateModif datetime -> datetime2(3)
ALTER TABLE soc.ParametreGreffe DROP CONSTRAINT [PK_ParametreGreffe];
ALTER TABLE soc.ParametreGreffe ALTER COLUMN [Colonne] nvarchar(128) NOT NULL;
ALTER TABLE soc.ParametreGreffe ALTER COLUMN [TypeV2] nvarchar(40) NOT NULL;
ALTER TABLE soc.ParametreGreffe ALTER COLUMN [AuteurModif] nvarchar(50) NULL;
ALTER TABLE soc.ParametreGreffe ALTER COLUMN [DateModif] datetime2(3) NULL;

-- soc.Preference : Nom varchar(60) -> nvarchar(60), ModifieSur varchar(64) -> nvarchar(64)
ALTER TABLE soc.Preference DROP CONSTRAINT [PK_Preference];
ALTER TABLE soc.Preference ALTER COLUMN [Nom] nvarchar(60) NOT NULL;
ALTER TABLE soc.Preference ALTER COLUMN [ModifieSur] nvarchar(64) NULL;

-- soc.Reglage : Code varchar(100) -> nvarchar(100), Libelle varchar(1000) -> nvarchar(1000), Valeur varchar(1000) -> nvarchar(1000), Utilisation varchar(500) -> nvarchar(500), AuteurCreation varchar(50) -> nvarchar(50), DateCreation datetime -> datetime2(3), AuteurModif varchar(50) -> nvarchar(50), DateModif datetime -> datetime2(3)
ALTER TABLE soc.Reglage DROP CONSTRAINT [PK_Reglage];
ALTER TABLE soc.Reglage ALTER COLUMN [Code] nvarchar(100) NOT NULL;
ALTER TABLE soc.Reglage ALTER COLUMN [Libelle] nvarchar(1000) NOT NULL;
ALTER TABLE soc.Reglage ALTER COLUMN [Valeur] nvarchar(1000) NULL;
ALTER TABLE soc.Reglage ALTER COLUMN [Utilisation] nvarchar(500) NULL;
ALTER TABLE soc.Reglage ALTER COLUMN [AuteurCreation] nvarchar(50) NULL;
ALTER TABLE soc.Reglage ALTER COLUMN [DateCreation] datetime2(3) NULL;
ALTER TABLE soc.Reglage ALTER COLUMN [AuteurModif] nvarchar(50) NULL;
ALTER TABLE soc.Reglage ALTER COLUMN [DateModif] datetime2(3) NULL;

-- soc.Role : Nom varchar(40) -> nvarchar(40), Libelle varchar(80) -> nvarchar(80)
ALTER TABLE soc.Role DROP CONSTRAINT [PK_Role];
ALTER TABLE soc.Role ALTER COLUMN [Nom] nvarchar(40) NOT NULL;
ALTER TABLE soc.Role ALTER COLUMN [Libelle] nvarchar(80) NOT NULL;

-- soc.RoleFonction : Role varchar(40) -> nvarchar(40), Fonction varchar(40) -> nvarchar(40)
ALTER TABLE soc.RoleFonction DROP CONSTRAINT [PK_RoleFonction];
ALTER TABLE soc.RoleFonction ALTER COLUMN [Role] nvarchar(40) NOT NULL;
ALTER TABLE soc.RoleFonction ALTER COLUMN [Fonction] nvarchar(40) NOT NULL;

-- soc.Service : CodeGreffe varchar(4) -> nvarchar(4), Abrege varchar(16) -> nvarchar(16), Nom varchar(70) -> nvarchar(70), CodeDirection varchar(4) -> nvarchar(4), HeureDistribution datetime -> datetime2(3)
ALTER TABLE soc.Service ALTER COLUMN [CodeGreffe] nvarchar(4) NOT NULL;
ALTER TABLE soc.Service ALTER COLUMN [Abrege] nvarchar(16) NOT NULL;
ALTER TABLE soc.Service ALTER COLUMN [Nom] nvarchar(70) NULL;
ALTER TABLE soc.Service ALTER COLUMN [CodeDirection] nvarchar(4) NULL;
ALTER TABLE soc.Service ALTER COLUMN [HeureDistribution] datetime2(3) NULL;

-- soc.SessionAgent : Serveur varchar(64) -> nvarchar(64), Session varchar(64) -> nvarchar(64)
ALTER TABLE soc.SessionAgent ALTER COLUMN [Serveur] nvarchar(64) NOT NULL;
ALTER TABLE soc.SessionAgent ALTER COLUMN [Session] nvarchar(64) NOT NULL;

-- soc.TraceEnvoi : DateCreation datetime -> datetime2(3), CodeGreffe varchar(20) -> nvarchar(20), Application varchar(80) -> nvarchar(80), Mode varchar(20) -> nvarchar(20), Etape varchar(50) -> nvarchar(50), IdsLignesEdition varchar(1000) -> nvarchar(1000), Expediteur varchar(300) -> nvarchar(300), Destinataires varchar(2000) -> nvarchar(2000), Copie varchar(2000) -> nvarchar(2000), Reponse varchar(300) -> nvarchar(300), Sujet varchar(300) -> nvarchar(300), Pieces varchar(max) -> nvarchar(max), Urls varchar(max) -> nvarchar(max), SmtpHote varchar(200) -> nvarchar(200), ErreurType varchar(200) -> nvarchar(200), ErreurMessage varchar(max) -> nvarchar(max), Pile varchar(max) -> nvarchar(max), Origine varchar(max) -> nvarchar(max), Machine varchar(100) -> nvarchar(100), UtilisateurWindows varchar(100) -> nvarchar(100), TypeModele varchar(40) -> nvarchar(40)
DROP INDEX [IX_TraceEnvoi_Date] ON soc.TraceEnvoi;
DROP INDEX [IX_TraceEnvoi_LigneEdition] ON soc.TraceEnvoi;
DROP INDEX [IX_TraceEnvoi_Courriel] ON soc.TraceEnvoi;
DROP INDEX [IX_TraceEnvoi_Suivi] ON soc.TraceEnvoi;
ALTER TABLE soc.TraceEnvoi DROP CONSTRAINT [DF_TraceEnvoi_Date];
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [DateCreation] datetime2(3) NOT NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [CodeGreffe] nvarchar(20) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Application] nvarchar(80) NOT NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Mode] nvarchar(20) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Etape] nvarchar(50) NOT NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [IdsLignesEdition] nvarchar(1000) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Expediteur] nvarchar(300) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Destinataires] nvarchar(2000) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Copie] nvarchar(2000) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Reponse] nvarchar(300) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Sujet] nvarchar(300) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Pieces] nvarchar(max) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Urls] nvarchar(max) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [SmtpHote] nvarchar(200) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [ErreurType] nvarchar(200) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [ErreurMessage] nvarchar(max) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Pile] nvarchar(max) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Origine] nvarchar(max) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [Machine] nvarchar(100) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [UtilisateurWindows] nvarchar(100) NULL;
ALTER TABLE soc.TraceEnvoi ALTER COLUMN [TypeModele] nvarchar(40) NULL;

-- soc.VisibiliteRecherche : QuiCherche varchar(128) -> nvarchar(128), Vu varchar(128) -> nvarchar(128), ModifiePar varchar(80) -> nvarchar(80)
ALTER TABLE soc.VisibiliteRecherche DROP CONSTRAINT [PK_VisibiliteRecherche];
ALTER TABLE soc.VisibiliteRecherche DROP CONSTRAINT [CK_VisibiliteRecherche_PasSoiMeme];
ALTER TABLE soc.VisibiliteRecherche ALTER COLUMN [QuiCherche] nvarchar(128) NOT NULL;
ALTER TABLE soc.VisibiliteRecherche ALTER COLUMN [Vu] nvarchar(128) NOT NULL;
ALTER TABLE soc.VisibiliteRecherche ALTER COLUMN [ModifiePar] nvarchar(80) NOT NULL;

GO
-- Ce qui a ete defait est refait a l'identique, sous le meme nom.

-- soc.AlerteExploitation
CREATE UNIQUE NONCLUSTERED INDEX [UX_AlerteExploitation_Ouverte] ON soc.AlerteExploitation ([Cle]) WHERE ([FermeeLe] IS NULL);
ALTER TABLE soc.AlerteExploitation WITH CHECK ADD CONSTRAINT [CK_AlerteExploitation_Regle] CHECK ([Regle]=N'recopie-ecart' OR [Regle]=N'recopie-incident' OR [Regle]=N'echec-numerotation' OR [Regle]=N'migrations-en-retard' OR [Regle]=N'base-injoignable' OR [Regle]=N'file-bloquee' OR [Regle]=N'traitement-en-erreur');

-- soc.AnalyseDepot
CREATE UNIQUE NONCLUSTERED INDEX [UX_AnalyseDepot_EnCours] ON soc.AnalyseDepot ([IdFlux]) WHERE ([Etat]=N'EnCours');
ALTER TABLE soc.AnalyseDepot WITH CHECK ADD CONSTRAINT [CK_AnalyseDepot_Etat] CHECK ([Etat]=N'Impossible' OR [Etat]=N'Finie' OR [Etat]=N'EnCours');
ALTER TABLE soc.AnalyseDepot WITH CHECK ADD CONSTRAINT [CK_AnalyseDepot_Fin] CHECK ([Etat]=N'EnCours' AND [FinLe] IS NULL OR [Etat]<>N'EnCours' AND [FinLe] IS NOT NULL);
ALTER TABLE soc.AnalyseDepot WITH CHECK ADD CONSTRAINT [CK_AnalyseDepot_Finie] CHECK ([Etat]=N'Finie' AND [Synthese] IS NOT NULL OR [Etat]<>N'Finie' AND [Synthese] IS NULL);
ALTER TABLE soc.AnalyseDepot WITH CHECK ADD CONSTRAINT [CK_AnalyseDepot_Raison] CHECK ([Etat]<>N'Impossible' OR [Raison] IS NOT NULL);
ALTER TABLE soc.AnalyseDepot WITH CHECK ADD CONSTRAINT [CK_AnalyseDepot_Synthese] CHECK ([Synthese]=N'AReclamer' OR [Synthese]=N'AReviser' OR [Synthese]=N'PretAValider');

-- soc.AvisAnalyseDepot
CREATE UNIQUE NONCLUSTERED INDEX [UX_AvisAnalyseDepot_Actuel] ON soc.AvisAnalyseDepot ([IdAnalyse], [Controle]) WHERE ([RemplaceLe] IS NULL);

-- soc.CertificatLogiciel
CREATE NONCLUSTERED INDEX [IX_CertificatLogiciel_Logiciel] ON soc.CertificatLogiciel ([Logiciel], [EnregistreLe] DESC, [Id] DESC);
ALTER TABLE soc.CertificatLogiciel WITH CHECK ADD CONSTRAINT [CK_CertificatLogiciel_Logiciel] CHECK ([Logiciel]=N'V3');

-- soc.CleSignature
ALTER TABLE soc.CleSignature ADD CONSTRAINT [UQ_CleSignature_Empreinte] UNIQUE NONCLUSTERED ([Empreinte]);

-- soc.Compte
ALTER TABLE soc.Compte ADD CONSTRAINT [UQ_Compte_CompteWindows] UNIQUE NONCLUSTERED ([CompteWindows]);

-- soc.CompteFonction
ALTER TABLE soc.CompteFonction ADD CONSTRAINT [PK_CompteFonction] PRIMARY KEY CLUSTERED ([IdCompte], [Fonction], [Origine]);
ALTER TABLE soc.CompteFonction WITH CHECK ADD CONSTRAINT [CK_CompteFonction_Origine] CHECK ([Origine]=N'comptabilite' OR [Origine]=N'ancien');

-- soc.CompteRole
ALTER TABLE soc.CompteRole ADD CONSTRAINT [PK_CompteRole] PRIMARY KEY CLUSTERED ([IdCompte], [Role]);

-- soc.ConservationTechnique
ALTER TABLE soc.ConservationTechnique ADD CONSTRAINT [PK_ConservationTechnique] PRIMARY KEY CLUSTERED ([Journal], [Niveau]);

-- soc.DefautSignale
ALTER TABLE soc.DefautSignale ADD CONSTRAINT [UX_DefautSignale_Suivi] UNIQUE NONCLUSTERED ([Suivi]);
CREATE NONCLUSTERED INDEX [IX_DefautSignale_Instant] ON soc.DefautSignale ([Instant] DESC) INCLUDE ([CodeGreffe]);

-- soc.DocumentAgent
ALTER TABLE soc.DocumentAgent WITH CHECK ADD CONSTRAINT [CK_DocumentAgent_Nature] CHECK ([Nature]=N'relire' OR [Nature]=N'afficher');

-- soc.DuplicataSigne
ALTER TABLE soc.DuplicataSigne ADD CONSTRAINT [UQ_DuplicataSigne_Rang] UNIQUE NONCLUSTERED ([NumeroFacture], [Rang]);

-- soc.EchangeJarvitel
CREATE NONCLUSTERED INDEX [IX_EchangeJarvitel_Agent] ON soc.EchangeJarvitel ([Agent], [Greffe]);
CREATE UNIQUE NONCLUSTERED INDEX [UX_EchangeJarvitel_Fil] ON soc.EchangeJarvitel ([FilAutowin]) WHERE ([FilAutowin] IS NOT NULL);
ALTER TABLE soc.EchangeJarvitel WITH CHECK ADD CONSTRAINT [CK_EchangeJarvitel_Fil] CHECK ([FilAutowin] IS NULL OR [FilAutowin] like N'conv-[0-9]%');

-- soc.EncaissementSigne
ALTER TABLE soc.EncaissementSigne ADD CONSTRAINT [UQ_EncaissementSigne_Numero] UNIQUE NONCLUSTERED ([Numero]);

-- soc.ErreurTechnique
CREATE NONCLUSTERED INDEX [IX_ErreurTechnique_Suivi] ON soc.ErreurTechnique ([Suivi]);
CREATE NONCLUSTERED INDEX [IX_ErreurTechnique_Instant] ON soc.ErreurTechnique ([Instant] DESC) INCLUDE ([CodeGreffe], [Compte], [Niveau]);
ALTER TABLE soc.ErreurTechnique WITH CHECK ADD CONSTRAINT [CK_ErreurTechnique_Niveau] CHECK ([Niveau]=N'avertissement' OR [Niveau]=N'erreur' OR [Niveau]=N'grave');
ALTER TABLE soc.ErreurTechnique WITH CHECK ADD CONSTRAINT [CK_ErreurTechnique_Origine] CHECK ([Origine]=N'traitement' OR [Origine]=N'serveur' OR [Origine]=N'ecran');

-- soc.EtatChaine
ALTER TABLE soc.EtatChaine ADD CONSTRAINT [PK_EtatChaine] PRIMARY KEY CLUSTERED ([Chaine], [Exercice]);
ALTER TABLE soc.EtatChaine WITH CHECK ADD CONSTRAINT [CK_EtatChaine_Chaine] CHECK ([Chaine]=N'JP' OR [Chaine]=N'JNP' OR [Chaine]=N'DUP' OR [Chaine]=N'GTE' OR [Chaine]=N'GTF' OR [Chaine]=N'ENC' OR [Chaine]=N'FAC');
ALTER TABLE soc.EtatChaine WITH CHECK ADD CONSTRAINT [CK_EtatChaine_Exercice] CHECK ([Chaine]=N'JP' AND [Exercice]>(0) OR [Chaine]<>N'JP' AND [Exercice]=(0));
ALTER TABLE soc.EtatChaine WITH CHECK ADD CONSTRAINT [CK_EtatChaine_Purge] CHECK ([PurgeJusqua] IS NULL OR [Chaine]=N'JP' AND [PurgeJusqua]<=[DerniereSeq]);

-- soc.EtatGreffe
ALTER TABLE soc.EtatGreffe ADD CONSTRAINT [PK_EtatGreffe] PRIMARY KEY CLUSTERED ([CodeGreffe]);
ALTER TABLE soc.EtatGreffe WITH CHECK ADD CONSTRAINT [CK_EtatGreffe_Sante] CHECK ([Sante]=N'migrations en retard' OR [Sante]=N'injoignable' OR [Sante]=N'pas creee' OR [Sante]=N'ok');

-- soc.EtatTraitement
ALTER TABLE soc.EtatTraitement ADD CONSTRAINT [PK_EtatTraitement] PRIMARY KEY CLUSTERED ([Serveur], [Traitement]);
ALTER TABLE soc.EtatTraitement WITH CHECK ADD CONSTRAINT [CK_EtatTraitement_Etat] CHECK ([Etat]=N'arrete' OR [Etat]=N'en erreur' OR [Etat]=N'en attente' OR [Etat]=N'travaux en cours' OR [Etat]=N'en marche');

-- soc.EvenementTechnique
CREATE UNIQUE NONCLUSTERED INDEX [UX_EvenementTechnique_MaillonJnp] ON soc.EvenementTechnique ([Seq]) WHERE ([Chaine]=N'JNP');
CREATE UNIQUE NONCLUSTERED INDEX [UX_EvenementTechnique_MaillonJp] ON soc.EvenementTechnique ([Exercice], [Seq]) WHERE ([Chaine]=N'JP');
CREATE NONCLUSTERED INDEX [IX_EvenementTechnique_Instant] ON soc.EvenementTechnique ([Instant] DESC) INCLUDE ([Code], [Chaine]);
ALTER TABLE soc.EvenementTechnique WITH CHECK ADD CONSTRAINT [CK_EvenementTechnique_Chaine] CHECK ([Chaine] IS NULL OR ([Chaine]=N'JP' OR [Chaine]=N'JNP'));
ALTER TABLE soc.EvenementTechnique WITH CHECK ADD CONSTRAINT [CK_EvenementTechnique_Signe] CHECK ([Chaine] IS NULL AND [Exercice] IS NULL AND [Seq] IS NULL AND [Signature] IS NULL AND [IdCle] IS NULL AND [SigneLe] IS NULL OR [Chaine] IS NOT NULL AND [Exercice] IS NOT NULL AND [Seq] IS NOT NULL AND [Signature] IS NOT NULL AND [IdCle] IS NOT NULL AND [SigneLe] IS NOT NULL);

-- soc.FactureSignee
ALTER TABLE soc.FactureSignee ADD CONSTRAINT [UQ_FactureSignee_Numero] UNIQUE NONCLUSTERED ([Numero]);
ALTER TABLE soc.FactureSignee WITH CHECK ADD CONSTRAINT [CK_FactureSignee_Nature] CHECK ([Nature]=N'AVOIR' OR [Nature]=N'FACTURE');

-- soc.FamilleJournal
ALTER TABLE soc.FamilleJournal ADD CONSTRAINT [PK_FamilleJournal] PRIMARY KEY CLUSTERED ([Famille]);

-- soc.FileTraitement
CREATE NONCLUSTERED INDEX [IX_FileTraitement_File] ON soc.FileTraitement ([Traitement], [Etat], [Id]);
ALTER TABLE soc.FileTraitement WITH CHECK ADD CONSTRAINT [CK_FileTraitement_Etat] CHECK ([Etat]=N'fait' OR [Etat]=N'en cours' OR [Etat]=N'en attente');

-- soc.Fonction
ALTER TABLE soc.Fonction ADD CONSTRAINT [PK_Fonction] PRIMARY KEY CLUSTERED ([Code]);

-- soc.GabaritReda
ALTER TABLE soc.GabaritReda ADD CONSTRAINT [UQ_GabaritReda] UNIQUE NONCLUSTERED ([TypeEdition], [Partie], [Version]);
ALTER TABLE soc.GabaritReda WITH CHECK ADD CONSTRAINT [CK_GabaritReda_Partie] CHECK ([Partie]=N'Fin' OR [Partie]=N'Entete');

-- soc.GrandTotalEncaissements
ALTER TABLE soc.GrandTotalEncaissements ADD CONSTRAINT [UQ_GrandTotalEncaissements_Periode] UNIQUE NONCLUSTERED ([Type], [Periode]);
ALTER TABLE soc.GrandTotalEncaissements WITH CHECK ADD CONSTRAINT [CK_GrandTotalEncaissements_Type] CHECK ([Type]=N'GTA/E' OR [Type]=N'GTM' OR [Type]=N'GTP');

-- soc.GrandTotalFactures
ALTER TABLE soc.GrandTotalFactures ADD CONSTRAINT [UQ_GrandTotalFactures_Periode] UNIQUE NONCLUSTERED ([Type], [Periode]);
ALTER TABLE soc.GrandTotalFactures WITH CHECK ADD CONSTRAINT [CK_GrandTotalFactures_Type] CHECK ([Type]=N'GTA/E' OR [Type]=N'GTM' OR [Type]=N'GTP');

-- soc.Greffe
ALTER TABLE soc.Greffe ADD CONSTRAINT [PK_Greffe] PRIMARY KEY CLUSTERED ([CodeGreffe]);
ALTER TABLE soc.Greffe ADD CONSTRAINT [UQ_Greffe_BaseV3] UNIQUE NONCLUSTERED ([Serveur], [BaseV3]);
ALTER TABLE soc.Greffe ADD CONSTRAINT [UQ_Greffe_BaseV2] UNIQUE NONCLUSTERED ([Serveur], [BaseV2]);
ALTER TABLE soc.Greffe WITH CHECK ADD CONSTRAINT [CK_Greffe_PassageAvecFuseau] CHECK ([PassageLocal] IS NULL OR [Fuseau] IS NOT NULL);

-- soc.GreffeHistorique
CREATE NONCLUSTERED INDEX [IX_GreffeHistorique_Code] ON soc.GreffeHistorique ([CodeGreffe], [IdHistorique]);
ALTER TABLE soc.GreffeHistorique WITH CHECK ADD CONSTRAINT [CK_GreffeHistorique_Operation] CHECK ([Operation]=N'M' OR [Operation]=N'C');

-- soc.GreffeInfoV2
ALTER TABLE soc.GreffeInfoV2 ADD CONSTRAINT [PK_GreffeInfoV2] PRIMARY KEY CLUSTERED ([CodeGreffe], [Colonne]);

-- soc.Journal
CREATE NONCLUSTERED INDEX [IX_Journal_Ecran] ON soc.Journal ([Ecran], [Verbe], [IdObjet]) INCLUDE ([Famille]);
ALTER TABLE soc.Journal WITH CHECK ADD CONSTRAINT [CK_Journal_Auteur] CHECK ([Source]=N'v3' AND [IdAgent] IS NOT NULL AND [Agent] IS NOT NULL AND [CompteV2] IS NULL OR [Source]=N'recopie-v2' AND [IdAgent] IS NULL AND [CompteV2] IS NOT NULL OR [Source]=N'passage' AND [IdAgent] IS NULL AND [CompteV2] IS NULL);
ALTER TABLE soc.Journal WITH CHECK ADD CONSTRAINT [CK_Journal_Jarvitel] CHECK ([Jarvitel] IS NULL OR [Source]=N'v3' AND [Jarvitel] like N'conv-[0-9]%');
ALTER TABLE soc.Journal WITH CHECK ADD CONSTRAINT [CK_Journal_Source] CHECK ([Source]=N'passage' OR [Source]=N'recopie-v2' OR [Source]=N'v3');
ALTER TABLE soc.Journal WITH CHECK ADD CONSTRAINT [CK_Journal_Verbe] CHECK ([Verbe]=N'a ouvert' OR [Verbe]=N'a valide' OR [Verbe]=N'a supprime' OR [Verbe]=N'a desactive' OR [Verbe]=N'a modifie' OR [Verbe]=N'a cree');

-- soc.JournalDroits
ALTER TABLE soc.JournalDroits WITH CHECK ADD CONSTRAINT [CK_JournalDroits_Sens] CHECK ([Sens]=N'retrait' OR [Sens]=N'ajout');

-- soc.ListeDiffusion
ALTER TABLE soc.ListeDiffusion WITH CHECK ADD CONSTRAINT [CK_ListeDiffusion_Adresses] CHECK (DATALENGTH([Adresses]) <= 14000);   -- varchar(7000) d'origine

-- soc.MessageJarvitel
CREATE NONCLUSTERED INDEX [IX_MessageJarvitel_APrendre] ON soc.MessageJarvitel ([Id]) INCLUDE ([IdEchange], [Etat], [PrisLe]) WHERE ([Sens]=N'agent' AND [Etat]<>N'repondu');
ALTER TABLE soc.MessageJarvitel WITH CHECK ADD CONSTRAINT [CK_MessageJarvitel_Sens] CHECK ([Sens]=N'agent' AND ([Etat]=N'repondu' OR [Etat]=N'pris' OR [Etat]=N'attente') AND [RepondA] IS NULL OR [Sens]=N'jarvitel' AND ([Etat]=N'lu' OR [Etat]=N'nouveau') AND [RepondA] IS NOT NULL AND [Capture] IS NULL);

-- soc.ModeleCourriel
ALTER TABLE soc.ModeleCourriel ADD CONSTRAINT [PK_ModeleCourriel] PRIMARY KEY CLUSTERED ([Code]);

-- soc.ModeleMessage
ALTER TABLE soc.ModeleMessage ADD CONSTRAINT [PK_ModeleMessage] PRIMARY KEY CLUSTERED ([Type]);

-- soc.ParametreGreffe
ALTER TABLE soc.ParametreGreffe ADD CONSTRAINT [PK_ParametreGreffe] PRIMARY KEY CLUSTERED ([Colonne]);

-- soc.Preference
ALTER TABLE soc.Preference ADD CONSTRAINT [PK_Preference] PRIMARY KEY CLUSTERED ([IdCompte], [Nom]);

-- soc.Reglage
ALTER TABLE soc.Reglage ADD CONSTRAINT [PK_Reglage] PRIMARY KEY CLUSTERED ([Code]);

-- soc.Role
ALTER TABLE soc.Role ADD CONSTRAINT [PK_Role] PRIMARY KEY CLUSTERED ([Nom]);

-- soc.RoleFonction
ALTER TABLE soc.RoleFonction ADD CONSTRAINT [PK_RoleFonction] PRIMARY KEY CLUSTERED ([Role], [Fonction]);

-- soc.TraceEnvoi
ALTER TABLE soc.TraceEnvoi ADD CONSTRAINT [DF_TraceEnvoi_Date] DEFAULT (sysdatetime()) FOR [DateCreation];
CREATE NONCLUSTERED INDEX [IX_TraceEnvoi_Suivi] ON soc.TraceEnvoi ([Suivi], [DateCreation]);
CREATE NONCLUSTERED INDEX [IX_TraceEnvoi_Courriel] ON soc.TraceEnvoi ([IdCourriel], [DateCreation]);
CREATE NONCLUSTERED INDEX [IX_TraceEnvoi_LigneEdition] ON soc.TraceEnvoi ([IdLigneEdition], [DateCreation]);
CREATE NONCLUSTERED INDEX [IX_TraceEnvoi_Date] ON soc.TraceEnvoi ([DateCreation]);

-- soc.VisibiliteRecherche
ALTER TABLE soc.VisibiliteRecherche ADD CONSTRAINT [PK_VisibiliteRecherche] PRIMARY KEY CLUSTERED ([QuiCherche], [Vu]);
ALTER TABLE soc.VisibiliteRecherche WITH CHECK ADD CONSTRAINT [CK_VisibiliteRecherche_PasSoiMeme] CHECK ([QuiCherche]<>[Vu]);

-- Les cles etrangeres defaites en tete, refaites et verifiees sur les lignes en place.
ALTER TABLE soc.CompteFonction WITH CHECK ADD CONSTRAINT [FK_CompteFonction_Fonction] FOREIGN KEY ([Fonction]) REFERENCES soc.Fonction ([Code]);
ALTER TABLE soc.CompteRole WITH CHECK ADD CONSTRAINT [FK_CompteRole_Role] FOREIGN KEY ([Role]) REFERENCES soc.Role ([Nom]);
ALTER TABLE soc.DuplicataSigne WITH CHECK ADD CONSTRAINT [FK_DuplicataSigne_Facture] FOREIGN KEY ([NumeroFacture]) REFERENCES soc.FactureSignee ([Numero]);
ALTER TABLE soc.GreffeInfoV2 WITH CHECK ADD CONSTRAINT [FK_GreffeInfoV2_Greffe] FOREIGN KEY ([CodeGreffe]) REFERENCES soc.Greffe ([CodeGreffe]);
ALTER TABLE soc.Journal WITH CHECK ADD CONSTRAINT [FK_Journal_Famille] FOREIGN KEY ([Famille]) REFERENCES soc.FamilleJournal ([Famille]);
ALTER TABLE soc.ModeleMessageListe WITH CHECK ADD CONSTRAINT [FK_ModeleMessageListe_Modele] FOREIGN KEY ([TypeModele]) REFERENCES soc.ModeleMessage ([Type]);
ALTER TABLE soc.RoleFonction WITH CHECK ADD CONSTRAINT [FK_RoleFonction_Fonction] FOREIGN KEY ([Fonction]) REFERENCES soc.Fonction ([Code]);
ALTER TABLE soc.RoleFonction WITH CHECK ADD CONSTRAINT [FK_RoleFonction_Role] FOREIGN KEY ([Role]) REFERENCES soc.Role ([Nom]);

-- R4 : un index pour chaque cle etrangere qui n'en avait pas (17).
CREATE INDEX [IX_ArchiveFiscale_IdCle] ON soc.ArchiveFiscale ([IdCle]);   -- FK_ArchiveFiscale_Cle
CREATE INDEX [IX_ArchiveFiscale_IdEvenement] ON soc.ArchiveFiscale ([IdEvenement]);   -- FK_ArchiveFiscale_Evenement
CREATE INDEX [IX_Compte_IdService] ON soc.Compte ([IdService]);   -- FK_Compte_Service
CREATE INDEX [IX_CompteFonction_Fonction] ON soc.CompteFonction ([Fonction]);   -- FK_CompteFonction_Fonction
CREATE INDEX [IX_CompteRole_Role] ON soc.CompteRole ([Role]);   -- FK_CompteRole_Role
CREATE INDEX [IX_DuplicataSigne_IdCle] ON soc.DuplicataSigne ([IdCle]);   -- FK_DuplicataSigne_Cle
CREATE INDEX [IX_EncaissementSigne_IdCle] ON soc.EncaissementSigne ([IdCle]);   -- FK_EncaissementSigne_Cle
CREATE INDEX [IX_EvenementTechnique_IdCle] ON soc.EvenementTechnique ([IdCle]);   -- FK_EvenementTechnique_Cle
CREATE INDEX [IX_EvenementTechnique_Code] ON soc.EvenementTechnique ([Code]);   -- FK_EvenementTechnique_Code
CREATE INDEX [IX_FactureSignee_IdCle] ON soc.FactureSignee ([IdCle]);   -- FK_FactureSignee_Cle
CREATE INDEX [IX_GrandTotalEncaissements_IdCle] ON soc.GrandTotalEncaissements ([IdCle]);   -- FK_GrandTotalEncaissements_Cle
CREATE INDEX [IX_GrandTotalFactures_IdCle] ON soc.GrandTotalFactures ([IdCle]);   -- FK_GrandTotalFactures_Cle
CREATE INDEX [IX_Journal_Famille] ON soc.Journal ([Famille]);   -- FK_Journal_Famille
CREATE INDEX [IX_ModeleMessageListe_IdListe] ON soc.ModeleMessageListe ([IdListe]);   -- FK_ModeleMessageListe_Liste
CREATE INDEX [IX_ModeleMessageListe_TypeModele] ON soc.ModeleMessageListe ([TypeModele]);   -- FK_ModeleMessageListe_Modele
CREATE INDEX [IX_ModificationDossier_Auteur] ON soc.ModificationDossier ([Auteur]);   -- FK_ModificationDossier_Auteur
CREATE INDEX [IX_RoleFonction_Fonction] ON soc.RoleFonction ([Fonction]);   -- FK_RoleFonction_Fonction
GO
-- Les vues qui lisent ces tables relisent le type de leurs colonnes.
EXEC sys.sp_refreshview N'soc.Droit';

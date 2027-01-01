-- Jeu de LecteurTiersPayeurs / EcrivainTiersPayeursExpresso (« Tiers payeurs », PROC_GESTTIERSPAYEURS), lot 21 du plan-0b5d53ce
-- (Expresso 2/6, 04/12/2026), source VB6 frmPayeurListe / frmPayeurFiche. Identifiants 24002xx (payeurs), 2400291 (ventilation),
-- 2400361 (mandataire PC), abreges « L14... ». Ce qui est retenu ou ecarte, et pourquoi : .attendu, .recherches, .gestes.
-- Les tables aux types de RIG_DEV (PAYEUR.cs, VENTILATION.cs, MANDATAIRE_PC.cs de RigBaseGreffe). Ce jeu est joue APRES PROC_DCA.sql et
-- PROC_DEP.sql (ordre ordinal des fichiers) : ceux-ci creent FACTURE et ajoutent IdPayeur. Ce jeu ajoute a PAYEUR les colonnes qui
-- lui manquent et des DEFAULT sur ses colonnes NOT NULL, cree VENTILATION (la definition exacte de PROC_JCAISSE.sql : celui-ci ne la
-- recrée pas), et garde chaque colonne du mandataire PC qu'il insere (un jeu precedent peut ne pas les avoir ajoutees).

-- fix-ok: cause mesuree au banc du 04/12/2026 : « Invalid column name 'MNDPC_ABREGE' » au jeu PROC_GESTTIERSPAYEURS.sql. Un INSERT qui
-- nomme une colonne ajoutee par un ALTER TABLE du MEME lot SQL echoue a la compilation du lot (la colonne n'existe pas encore) : les
-- insertions qui suivent un ALTER passent donc dans EXEC sp_executesql, comme celle des payeurs (et comme les jeux voisins). MANDATAIRE_PC
-- n'a son abrege qu'au jeu PROC_NPC.sql, joue apres celui-ci (ordre ordinal, Program.cs:466-467) : ce jeu cree les colonnes qu'il insere.
-- Le mandataire PC rattache au payeur L14F : MANDATAIRE_PC (civilite, nom, abrege, actif), colonnes gardees si un jeu precedent les a.
-- La facture du payeur L14G (IdPayeur, ajoute par PROC_DEP.sql) : sa suppression est refusee (frmPayeurListe.frm:247).

EXEC sp_executesql N'
-- Payeurs : colonnes de la fiche VB6 (Abrege, Libelle, adresse, CP, ville, courriel, mandataire PC) ; EstActif
-- n est pas saisi par la fiche VB6 : il vaut 1 (DEFAULT).
INSERT INTO jeu.Payeur (Id, Abrege, Libelle, LigneAdresse, CodePostal, Localite, Courriel,
    IdMandataireJudiciaire, EstPrincipal, EstActif, CreeLe) VALUES
    -- principal, adresse complete : « Enregistré »
    (2400201, ''L14A'', ''TIERS BANC ALPHA'', ''1 rue du Banc'', ''75001'', ''Paris'', ''alpha@exemple.test'', NULL, 1, 1, ''20240101''),
    -- ni code postal ni ville : « Adresse à compléter » ; une ventilation le cite (ci-dessous) : sa suppression est refusee
    (2400202, ''L14B'', ''TIERS BANC BETA'', NULL, NULL, NULL, NULL, NULL, 1, 1, ''20240101''),
    -- sans designation : « Sans désignation » ; l''abrege tient lieu de nom
    (2400203, ''L14C'', NULL, NULL, ''69001'', ''Lyon'', NULL, NULL, 1, 1, ''20240101''),
    -- principal, rien ne le lie : sa suppression est permise
    (2400204, ''L14D'', ''TIERS BANC SUPPRIMABLE'', NULL, ''13001'', ''Marseille'', NULL, NULL, 1, 1, ''20240101''),
    -- ECARTE : non principal (un payeur de procedure collective, Payeur.cs:191) : la liste VB6 ne le montre pas (frmPayeurListe.frm:161)
    (2400205, ''L14E'', ''TIERS BANC PC'', NULL, ''75001'', ''Paris'', NULL, NULL, 0, 1, ''20240101''),
    -- l''abrege reserve TPG : verrouille dans la fiche VB6 (frmPayeurFiche.frm:407), non supprimable (frmPayeurListe.frm:210)
    (2400206, ''TPG'', ''TRESOR PUBLIC BANC'', NULL, ''75001'', ''Paris'', NULL, NULL, 1, 1, ''20240101''),
    -- rattache au mandataire PC L14MND (2400361)
    (2400207, ''L14F'', ''TIERS BANC MANDATE'', NULL, ''75008'', ''Paris'', NULL, 2400361, 1, 1, ''20240101''),
    -- une facture le cite (ci-dessus) : sa suppression est refusee (frmPayeurListe.frm:247)
    (2400208, ''L14G'', ''TIERS BANC FACTURE'', NULL, ''75009'', ''Paris'', NULL, NULL, 1, 1, ''20240101'');
-- La ventilation du payeur L14B, rattachee a aucun encaissement ni affaire : aucun autre ecran ne la lit (ils la cherchent par
-- encaissement ou par affaire).
INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_ABREGE, MNDPC_ACTIF) VALUES (2400361, ''M'', ''MANDATAIRE BANC'', ''L14MND'', 1);
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdPayeur) VALUES (''F14G0001'', ''D14G0001'', 2400208);
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, Montant) VALUES (2400291, 2400202, 2400999, 10);';

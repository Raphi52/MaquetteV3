-- « Envois au BODACC » (LecteurEnvoisBodacc.cs, EcrivainEnvoisBodacc.cs ; lot 26 du plan-30d57fd7). Identifiants 3926xxx. Chaque refus a son jumeau.
-- À PRÉPARER, jusqu'à aujourd'hui : 001 avis préalable, arrivé hier ; 002 A urgent d'il y a 3 jours, 003 du jour (facturé autrement que transmis) ; 004 B urgent (B0005) ; 005 modification ; 006 comptes
-- annuels ; 007 radiation rectificative dont l'annonce d'origine n'a pas paru : son avis ne s'écrit pas. À l'état 8 (après suspension), 008 : un A de 2007, sans borne basse.
-- REFUSÉES : 021 A de demain ; 022 A de 2007 à l'état 1 (jumeau : 008) ; 023 dépôt d'une autre catégorie que B (jumeau : 006) ; 024 suspendue (14) ; 025 déjà portée par un bordereau ; 026 sans contenu.
-- BORDEREAUX : 101 préparé (annonce 031) ; 102 préparé sans avis (032) ; 103 préparé et vide ; 104 transmis il y a 3 jours (033) ; 105 transmis il y a deux mois ; 106 procédures collectives, pas du registre.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RBOE'' AND Annee = YEAR(@aujourdhui))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES (''RBOE'', YEAR(@aujourdhui), ''ALSC'', 2, ''BB'', ''/'', 4, 900);
-- Le greffe du banc et son type, comme PROC_DEP.sql les pose après celui-ci.
IF NOT EXISTS (SELECT 1 FROM ref.TypeGreffe WHERE Code = ''C'') INSERT INTO ref.TypeGreffe (Code, NomGreffeMajuscule) VALUES (''C'', ''GREFFE DU TRIBUNAL DE COMMERCE'');
IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = ''9201'') INSERT INTO ref.Greffe (Code, TypeGreffe) VALUES (''9201'', ''C'');
UPDATE ref.Greffe SET CodeGreffeBodacc = ''9201'' WHERE Code = ''9201'' AND CodeGreffeBodacc IS NULL;
UPDATE t SET TypeTribunalBodacc = ''Greffe du Tribunal de Commerce'' FROM ref.TypeGreffe AS t INNER JOIN ref.Greffe AS g ON g.TypeGreffe = t.Code WHERE g.Code = ''9201'' AND t.TypeTribunalBodacc IS NULL;
UPDATE ref.Greffe SET Ville = ''BANC'' WHERE Code = ''9201'' AND Ville IS NULL;
IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = ''3801'') INSERT INTO ref.Greffe (Code, Libelle) VALUES (''3801'', ''GTC Grenoble'');
INSERT INTO ref.FormeJuridique (Code, Libelle, LibelleExhaustif, FileNumeroGestion) SELECT ''L26S'', ''SARL'', ''Société à responsabilité limitée'', ''B'' WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = ''L26S'');
INSERT INTO ref.Pays (Code, Libelle) SELECT ''FRA'', ''France'' WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = ''FRA'');
DELETE FROM edi.TypeAnnonce WHERE Support = N''Bodacc'' AND Code = ''B0005'' AND TypeBordereau IS NULL;
INSERT INTO edi.TypeAnnonce (Support, Code, Libelle, TypeBordereau, Domaine, EstActif) SELECT N''Bodacc'', v.c, v.c, v.b, ''RCS'', 1
FROM (VALUES (''A2601'', ''AU''), (''A2602'', ''AP''), (''B0005'', ''B''), (''B2601'', ''B''), (''B2602'', ''BR''), (''C2601'', ''C'')) AS v (c, b) WHERE NOT EXISTS (SELECT 1 FROM edi.TypeAnnonce WHERE Support = N''Bodacc'' AND Code = v.c);
INSERT INTO jeu.CategorieAnnonceV2 (R_BODACCCATE_VALEUR, R_BODACCCATE_EXHAUSTIF_EDIT, R_BODACCCATE_TYPE_CATEGORIE)
    SELECT v.c, v.e, v.t FROM (VALUES (''L26V'', ''Achat d''''un fonds par une personne morale (insertion provisoire)'', ''V''), (''L26C'', ''Comptes annuels et rapports'', NULL)) AS v (c, e, t) WHERE NOT EXISTS (SELECT 1 FROM jeu.CategorieAnnonceV2 WHERE R_BODACCCATE_VALEUR = v.c);
INSERT INTO soc.Reglage (Code, Libelle, Valeur) SELECT v.c, v.c, v.v FROM (VALUES (''BODACC_AUTO_URGENTS'', ''O''), (''BODACC_AUTO_NON_URGENTS'', ''QUOTIDIEN_J7''), (''BODACC_AUTO_DCA'', ''NON'')) AS v (c, v) WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = v.c);

SET IDENTITY_INSERT rcs.Adresse ON; INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays, EstInconnue) VALUES (3926001, ''12'', ''RUE DES LILAS'', ''38000'', ''GRENOBLE'', ''FRA'', 0); SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature, Siren) VALUES (3926001, N''Morale'', ''392600112''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, Denomination, FormeJuridique) VALUES (3926001, 3926001, 1, N''ENVOI BODACC'', ''L26S''); SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, Genre, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
    VALUES (3926001, N''Rcs'', 3926001, ''B1'', ''2026B92601'', ''392600112'', ''20260102'', ''C'', 0, ''20260102'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
IF NOT EXISTS (SELECT 1 FROM rcs.DossierMorale WHERE IdDossier = 3926001) INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) VALUES (3926001, 3926001);

SET IDENTITY_INSERT edi.Bordereau ON;
INSERT INTO edi.Bordereau (Id, Numero, TypeBordereau, BorneFin, CreeLe, Etat, EtatXml, TransmisLe, NombreAnnonces) SELECT v.i, v.n, v.t, CONVERT(varchar(10), v.b, 103), v.c, v.e, v.x, v.r, v.a FROM (VALUES
    (3926101, ''26L26/101'', ''AU'', DATEADD(day, -2, @aujourdhui), DATEADD(day, -2, @aujourdhui), ''1'', NULL, NULL, 1), (3926102, ''26L26/102'', ''BR'', NULL, DATEADD(day, -2, @aujourdhui), ''1'', NULL, NULL, 1),
    (3926103, ''26L26/103'', ''C'', NULL, DATEADD(day, -2, @aujourdhui), ''1'', ''1'', NULL, 0), (3926104, ''26L26/104'', ''B'', DATEADD(day, -3, @aujourdhui), DATEADD(day, -3, @aujourdhui), ''2'', ''2'', DATEADD(day, -3, @aujourdhui), 1),
    (3926105, ''26L26/105'', ''A'', NULL, DATEADD(month, -2, @aujourdhui), ''2'', ''2'', DATEADD(month, -2, @aujourdhui), 1), (3926106, ''26L26/106'', ''A_PCL'', NULL, DATEADD(day, -2, @aujourdhui), ''1'', ''1'', NULL, 1)) AS v (i, n, t, b, c, e, x, r, a);
SET IDENTITY_INSERT edi.Bordereau OFF;

DECLARE @a TABLE (Id int, Type nvarchar(5), Genre nvarchar(1), Etat nvarchar(2), Jour date, Bordereau int, Avis bit, Contenu bit, Categorie nvarchar(2));
INSERT INTO @a VALUES
    (3926001, ''A2602'', ''C'', ''1'', DATEADD(day, -1, @aujourdhui), NULL, 0, 1, NULL), (3926002, ''A2601'', ''C'', ''1'', DATEADD(day, -3, @aujourdhui), NULL, 0, 1, NULL), (3926003, ''A2601'', ''C'', ''1'', @aujourdhui, NULL, 0, 1, NULL),
    (3926004, ''B0005'', ''C'', ''1'', DATEADD(day, -1, @aujourdhui), NULL, 0, 1, NULL), (3926005, ''B2601'', ''C'', ''1'', DATEADD(day, -2, @aujourdhui), NULL, 0, 1, NULL), (3926006, ''C2601'', ''C'', ''1'', DATEADD(day, -4, @aujourdhui), NULL, 0, 1, ''B''),
    (3926007, ''B2602'', ''M'', ''1'', DATEADD(day, -1, @aujourdhui), NULL, 0, 1, NULL), (3926008, ''A2601'', ''C'', ''8'', ''20070615'', NULL, 0, 1, NULL),
    (3926021, ''A2601'', ''C'', ''1'', DATEADD(day, 1, @aujourdhui), NULL, 0, 1, NULL), (3926022, ''A2601'', ''C'', ''1'', ''20070615'', NULL, 0, 1, NULL), (3926023, ''C2601'', ''C'', ''1'', DATEADD(day, -4, @aujourdhui), NULL, 0, 1, ''Z''),
    (3926024, ''A2601'', ''C'', ''14'', DATEADD(day, -1, @aujourdhui), NULL, 0, 1, NULL), (3926025, ''A2601'', ''C'', ''1'', DATEADD(day, -1, @aujourdhui), 3926105, 0, 1, NULL), (3926026, ''A2601'', ''C'', ''1'', DATEADD(day, -1, @aujourdhui), NULL, 0, 0, NULL),
    (3926031, ''A2601'', ''C'', ''13'', DATEADD(day, -2, @aujourdhui), 3926101, 1, 1, NULL), (3926032, ''B2601'', ''C'', ''13'', DATEADD(day, -2, @aujourdhui), 3926102, 0, 1, NULL), (3926033, ''B2601'', ''C'', ''2'', DATEADD(day, -3, @aujourdhui), 3926104, 1, 1, NULL);
INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_ANNONCE, BDCCR_ETAT_BODACC, BDCCR_TYPE_BODACC, BDCCR_COUT_BODACC, BDCCR_MONNAIE, BDCCR_ID_PREC_BOD, BDCCR_AP_SUR_NI) SELECT Id, Genre, Etat, Type, 87.5, ''EUR'', CASE WHEN Genre = ''M'' THEN 3926033 END, 0 FROM @a ORDER BY CASE WHEN Id = 3926033 THEN 0 ELSE Id END;
UPDATE b SET IdBordereau = a.Bordereau, NumeroBordereau = r.Numero, FluxXml = CASE WHEN a.Avis = 1 THEN ''<avis/>'' END, EtatXml = CASE WHEN a.Avis = 1 THEN ''1'' END
FROM edi.Annonce AS b INNER JOIN @a AS a ON a.Id = b.Id INNER JOIN edi.Bordereau AS r ON r.Id = a.Bordereau;
INSERT INTO jeu.AnnonceContenuV2 (BDCRCX_ID_BDCRCX, BDCRCX_ID_BDCRC, BDCRCX_STATUT_RCS, BDCRCX_DENOMINATION_USAGE, BDCRCX_FORME_JURIDIQUE_UTI, BDCRCX_ID_ADRBS_SP, BDCRCX_ID_ADRBS_EP, BDCRCX_ACTIVITE_DECLAREE, BDCRCX_DESCRIPTIF, BDCRCX_ORIGINE_FONDS, BDCRCX_TYPE_ADRESSE,
        BDCRCX_OPPOSITIONS, BDCRCX_BODACC_CATEGORIE, BDCRCX_VARIABLE, BDCRCX_RADIATION, BDCRCX_DATE_EFFET, BDCRCX_DATE_CLOTURE, BDCRCX_CODE_GREFFE)
    SELECT Id, Id, ''B'', ''ENVOI BODACC'', ''L26S'', 3926001, 3926001, ''commerce de détail'', CASE WHEN Type <> ''C2601'' THEN ''cession du fonds'' END, ''achat'', ''Etablissement principal'', ''au fonds vendu'', CASE WHEN Type = ''C2601'' THEN ''L26C'' ELSE ''L26V'' END, 0, 0, ''20260101'', ''20251231'', ''3801''
    FROM @a WHERE Contenu = 1;
SET IDENTITY_INSERT rcs.InscriptionRegistre ON; INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) SELECT Id, CONVERT(varchar(9), Id), ''M'', Jour FROM @a WHERE Type NOT IN (''C2601'', ''A2602''); SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
SET IDENTITY_INSERT rcs.Depot ON; INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot, EstSaisieSimplifiee, EstEnvoyeInpi, EstGratuit, EstSansBodacc, EstConfidentiel, EstDispenseAnnexe, EstResultatConfidentiel)
    SELECT Id, CONVERT(varchar(9), Id), Jour, Categorie, 0, 1, 0, 0, 0, 0, 0 FROM @a WHERE Type = ''C2601''; SET IDENTITY_INSERT rcs.Depot OFF;
INSERT INTO rcs.Action (IdDossier, IdInscriptionRegistre, IdDepot, IdAnnonceBodacc, CodeProcessus, EtatAction, DateArrivee)
    SELECT 3926001, CASE WHEN Type NOT IN (''C2601'', ''A2602'') THEN Id END, CASE WHEN Type = ''C2601'' THEN Id END, Id, ''MOD'', ''2'', Jour FROM @a;
-- La demande de 003 facture 30 euros de BODACC ; celle de 002, ce que l''annonce coûte (jumeau).
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours, IdDossier, IdAction)
    SELECT 3926000 + v.n, v.d, ''PM ENVOI BODACC'', ''V'', ''MOD'', DATEADD(day, -1, @aujourdhui), 0, 3926001, a.Id FROM (VALUES (2, ''D2639260002''), (3, ''D2639260003'')) AS v (n, d) INNER JOIN rcs.Action AS a ON a.IdAnnonceBodacc = 3926000 + v.n;
INSERT INTO fac.LigneFacture (NumeroDemande, CodeArticle, Libelle, Quantite, TauxTva, MontantTtc, MontantBodacc) VALUES (''D2639260002'', ''BOD'', ''Bodacc'', 1, 20, 87.5, 87.5), (''D2639260003'', ''BOD'', ''Bodacc'', 1, 20, 30, 30);
', N'@aujourdhui date', @aujourdhui;

-- SOC-023 : QUI VOIT QUOI dans la recherche nationale (pilote plan-d1422f81, lot 4, 10/12/2026). Mode d'emploi :
-- docs/recherche-nationale.md, « Qui voit quoi ».
-- apres: SOC-016
--
-- Une ligne par paire « greffe qui cherche -> greffe vu » : les types de fiche de l'index rig-national que le premier voit
-- du second, qui l'a regle en dernier et quand. Les greffes sont nommes comme l'index les nomme (le nom de leur base V2
-- sans « RIG_ » : DEV, RECETTE, ST_ETIENNE_QUALIF), pas par leur code au catalogue : une copie de dev n'y est pas.
--
-- SANS LIGNE, un greffe ne voit que lui-meme, en entier ; une ligne ne regle donc jamais son propre greffe (contrainte
-- CK_VisibiliteRecherche_PasSoiMeme). Une ligne a zero type est gardee : elle dit qui a retire la visibilite, et quand.
-- La prevention n'est pas reglable : elle n'entre jamais dans l'index (lot 1).
--
-- Lue et ecrite par le serveur seul (Serveur/Socle/RechercheNationale/VisibiliteGreffes.cs), dans la base COMMUNE (celle du
-- catalogue des greffes) ; la table existe aussi, vide, dans chaque base de greffe : toutes les bases V3 ont le meme schema
-- (SOC-008 CA02). Chaque modification est au journal des gestes de la base commune, famille « visibilite », avant et apres.
CREATE TABLE soc.VisibiliteRecherche (
    QuiCherche        varchar(128) NOT NULL,
    Vu                varchar(128) NOT NULL,
    -- Les types de fiche de l'index (AnalyseurIndex.Types). Le « RCS » de l'ecran : les trois premiers ; les « Procedures » :
    -- les deux derniers.
    Entreprise        bit          NOT NULL,
    Etablissement     bit          NOT NULL,
    Dirigeant         bit          NOT NULL,
    DossierJudiciaire bit          NOT NULL,
    Partie            bit          NOT NULL,
    -- Le dernier a l'avoir reglee : « Prenom Nom » de l'agent, comme soc.Journal.Agent, et quand, en UTC comme
    -- soc.Journal.Instant (l'ecran la montre a l'heure du poste).
    ModifiePar        varchar(80)  NOT NULL,
    ModifieLe         datetime2(0) NOT NULL,
    CONSTRAINT PK_VisibiliteRecherche PRIMARY KEY (QuiCherche, Vu),
    CONSTRAINT CK_VisibiliteRecherche_PasSoiMeme CHECK (QuiCherche <> Vu)
);

INSERT INTO soc.FamilleJournal (Famille, Libelle, Facturation, ConservationAns)
VALUES ('visibilite', 'Visibilite de la recherche nationale', 0, 6);

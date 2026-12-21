-- apres: SOC-018_chaines, SOC-016_gestes
-- SED-018 « Certifier le registre chronologique sans laisser de trou entre deux éditions » (lot 16 du plan-78e3a1ea, 21/12/2026).
--
-- RIG v2 (processus REGR, VB6\Bin Ult\ULT_EHEURTIER\ULT_EHEURTIER_SURV\ULT_R9CREG.cls) certifie son registre chronologique ainsi : le
-- registre part de la fin du precedent (« ne pas mettre de trou dans le registreAuthentique, sinon il va manquer des Corrections Internes »,
-- MAX(RGAUT_DATE_MAX)), va jusqu'a la derniere formalite non certifiee du jour choisi, prend un numero RGCH (NUM-013), se range dans
-- REGISTRE_AUTHENTIQUE et rattache ses formalites (INSCRIPTION_RCS.INSRC_ID_RGAUT) ; le PDF est ensuite signe par Oodrive (CertSign).
--
-- La V3 n'a ni Oodrive ni l'ecriture de REGISTRE_AUTHENTIQUE (la recopie porterait INSRC_ID_RGAUT vers un registre que RIG v2 n'a pas) :
-- chaque registre certifie est un MAILLON SIGNE ici, avec la cle ECDSA P-256 du greffe des chaines signees (SOC-018, soc.CleSignature) ;
-- sa pre-image porte la signature du registre precedent, ses bornes exactes, ses numeros, l'empreinte SHA-256 de son PDF et celle de la
-- liste de ses formalites. Retirer, modifier ou deplacer un registre, ou une formalite d'un registre, se voit au controle.
-- Mode d'emploi : docs/reconstruction/editions-chronologique.md ; le service : Serveur\Socle\Chronologique.

CREATE TABLE sed.RegistreChronologique (
    Id                   int            IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RegistreChronologique PRIMARY KEY,
    Rang                 int            NOT NULL CONSTRAINT UQ_RegistreChronologique_Rang UNIQUE,   -- 1, 2, 3... l'ordre de la suite signee
    Numero               varchar(40)    NOT NULL CONSTRAINT UQ_RegistreChronologique_Numero UNIQUE, -- serie RGCH (NUM-013), comme RGAUT_NUM_REGISTRE
    Du                   datetime       NOT NULL,   -- la fin exacte du registre precedent (RGAUT_DATE_MIN), ou sa premiere formalite
    Au                   datetime       NOT NULL,   -- sa derniere formalite (RGAUT_DATE_MAX) : le debut du suivant
    Premier              varchar(40)    NULL,       -- le plus petit numero chronologique (RGAUT_MIN)
    Dernier              varchar(40)    NULL,       -- le plus grand (RGAUT_MAX)
    Formalites           int            NOT NULL,
    Rattrapees           int            NOT NULL,   -- datees avant Du : oubliees d'un registre precedent, rattrapees par celui-ci
    Manquants            int            NOT NULL,   -- numeros declares manquants (NUM-013) que le registre nomme
    IdEdition            int            NOT NULL,   -- v2.DEMANDE_EDITION (le registre produit par le moteur commun)
    Document             varchar(50)    NOT NULL,   -- son PDF dans v2.GED_RIG
    EmpreintePdf         binary(32)     NOT NULL,   -- SHA-256 du PDF produit
    EmpreinteFormalites  binary(32)     NOT NULL,   -- SHA-256 de la liste de ses formalites (id, numero, date), dans l'ordre
    SuiteDe              varchar(40)    NULL,       -- le numero du registre qu'il continue (V3 ou RIG v2)
    Signature            varchar(120)   NOT NULL,   -- E1: + ECDSA P-256 / SHA-256 (Serveur\Socle\Chaines\Signatures.cs)
    IdCle                int            NOT NULL CONSTRAINT FK_RegistreChronologique_Cle REFERENCES soc.CleSignature (Id),
    CertifieLe           datetime       NOT NULL,
    CertifiePar          varchar(80)    NOT NULL,
    CONSTRAINT CK_RegistreChronologique_Periode CHECK (Au >= Du)
);
GO

-- Les formalites de chaque registre certifie : une formalite n'est certifiee qu'une fois (cle = l'inscription).
CREATE TABLE sed.FormaliteRegistre (
    IdInscription  int          NOT NULL CONSTRAINT PK_FormaliteRegistre PRIMARY KEY,   -- v2.INSCRIPTION_RCS.INSRC_ID_INSRC
    IdRegistre     int          NOT NULL CONSTRAINT FK_FormaliteRegistre_Registre REFERENCES sed.RegistreChronologique (Id),
    Numero         varchar(40)  NULL,       -- INSRC_NUM_CHRONO tel qu'il a ete certifie
    DateFormalite  datetime     NOT NULL,   -- INSRC_DATE_FORMALITE telle qu'elle a ete certifiee
    Rattrapee      bit          NOT NULL
);
GO
CREATE INDEX IX_FormaliteRegistre_Registre ON sed.FormaliteRegistre (IdRegistre);
GO

-- Un registre certifie ne se modifie ni ne s'efface, ses formalites non plus (une garde contre l'erreur ; une alteration faite malgre elle
-- est vue par le controle, qui refait chaque signature).
CREATE TRIGGER sed.RegistreChronologique_Inalterable ON sed.RegistreChronologique AFTER UPDATE, DELETE AS
BEGIN
    THROW 51018, N'Un registre chronologique certifié ne se modifie ni ne s''efface (SED-018).', 1;
END;
GO
CREATE TRIGGER sed.FormaliteRegistre_Inalterable ON sed.FormaliteRegistre AFTER UPDATE, DELETE AS
BEGIN
    THROW 51018, N'Une formalité d''un registre chronologique certifié n''en sort pas (SED-018).', 1;
END;
GO

-- La famille des gestes du registre au journal (FK_Journal_Famille de SOC-016) ; conservation : les 6 ans par defaut de SOC-016 (le
-- registre lui-meme, ses formalites et son PDF ne sont jamais purges).
INSERT INTO soc.FamilleJournal (Famille, Libelle, Facturation, ConservationAns) VALUES
    ('registre-chronologique', 'Registre chronologique du RCS', 0, 6);

-- TRA-021 : INTERROMPRE UNE DEMANDE ET LA REPRENDRE LA OU ON L'A LAISSEE (plan « Reconstruction de RIG — phase 3 », lot 2,
-- 18/12/2026). Mode d'emploi : docs/reconstruction/transverse-demandes.md.
-- apres: SOC-016
--
-- RIG v2 garde la saisie d'une demande interrompue dans DEMANDE.DMND_INTERROMPU : un XML de SON moteur (Processus.moteur.cs:1447-1482,
-- InterrompreGenerer : une balise par etape, ses operations et ses objets a sauver), relu a la reprise (_ChargementInterrompu, :1050-1110).
-- La V3 n'ecrit pas ce format : une saisie de la V3 dans DMND_INTERROMPU ferait tomber la reprise de la demande dans RIG v2 (XDocument.Load
-- sans garde, :1056) si le greffe y revenait. Elle garde SA saisie ici, une ligne par demande : la derniere interruption.
--
-- Ecrite et lue par le serveur seul (Serveur/Socle/Demandes/GestesDemande.cs), dans la transaction du geste et avec sa ligne au journal
-- des gestes (famille « demande »). La demande elle-meme (etat I, en cours, ligne du rapport general, verrou de l'affaire) est dans v2.*.
CREATE TABLE tra.Interruption (
    -- La demande (v2.DEMANDE.DMND_ID_DMND) et son numero, pour la lire sans jointure.
    IdDemande     int            NOT NULL,
    NumeroDemande varchar(11)    NOT NULL,
    -- Le rang de l'etape ou l'agent en etait (0 = la premiere), et sa saisie : un texte JSON que l'ecran a envoye, garde tel quel.
    Etape         int            NOT NULL,
    Saisie        nvarchar(max)  NOT NULL,
    -- Qui a interrompu, et quand (heure du serveur, comme LIGNE_RAPP_GENE).
    Agent         varchar(35)    NOT NULL,
    InterrompueLe datetime2(0)   NOT NULL,
    CONSTRAINT PK_Interruption PRIMARY KEY (IdDemande),
    CONSTRAINT CK_Interruption_Etape CHECK (Etape >= 0),
    CONSTRAINT CK_Interruption_Saisie CHECK (LEN(Saisie) <= 1048576)
);

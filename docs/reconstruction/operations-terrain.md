# Les opérations du terrain : état des lieux et V1 du menu et des vues par opération

Relevé du 02/12/2026 (conv-2292). Raphaël Vilain a observé les agents de greffe à leur poste et noté
les codes PROCESSUS qu'ils utilisent vraiment (`brouillons-taches-par-PROC.md`). Constat : ils
travaillent par **opération** (« je fais des DCA »), pas par geste (« Ouvrir », « Modifier ») ; ils
veulent **une opération = un menu**, et une vue « DCA » où tout ce qu'il faut est rangé.

La V1 :
- **Le menu** n'a plus que les opérations, sous « Mes opérations » : `Pont/MenuAccueil.cs`, chacune porte
  un `Ecran` (`OPERATION_DCA`…). Le catalogue par gestes (« Ouvrir », « Trouver », « Modifier »…) et ses
  écrans réunis par geste (« Corriger une affaire judiciaire », « Relances et injonctions »…) sont retirés
  le même jour : « on n'utilisera pas cette approche ». Les 120 écrans qu'aucune opération ne range
  (facturation, réglages, documents…) ne sont plus au menu ; la recherche (Ctrl K) les ouvre encore
  (`MenuAccueil.HorsOperations`), en attendant que le greffe dise s'il s'en sert.
- **Un clic sur une opération ouvre SA vue** : un seul onglet (« DCA »), ses écrans en sous-onglets, dans
  l'ordre du tableau ci-dessous (`MenuAccueil.VuesDesOperations`, `web/src/ecrans/EcranOnglets.tsx`).
  L'opération ne se déplie pas dans le menu.
- **Un écran rangé dans une opération s'ouvre dans sa vue**, sur son onglet, d'où qu'on l'ouvre (palette,
  favori, onglet retenu, barre d'actions d'une affaire) : `MenuAccueil.SyntheseDe`.
- **Le métier de l'agent filtre les sous-onglets** (`Pont/PlanTravailVue.cs`, `VueOngletsReunis`) :
  l'endettement ne voit dans « DCA » que les relances et les injonctions, et ne voit pas « Audiences ».
- Vérifié par `tests/EcransGeneresCheck` (section des opérations et parcours de session), `PlanTravailCheck`,
  `PaletteCheck`, et à l'écran (bureau caché, agent ADMINISTRATEUR, 02/12/2026).

Libellés RIG v2 : table `PROCESSUS_ET_FONCTIONALITE` de RIG_DEV (SQL-DEV\DEV), colonne
`PROCF_CODE_PROC` (le code y est **sans** le préfixe `PROC_`).

Lecture de la colonne « Écran V3 » :
- **lit + écrit** : écran générique (`Pont/EcransGeneres`) branché sur la base par un lecteur ET un
  écrivain (`Serveur/Socle/EcransGeneres`) ;
- **lit** : lecteur seul (consultation) ;
- **fait main** : écran React dédié (`web/src/ecrans`) ;
- **aucun** : rien dans la V3.

## Les 10 opérations de la V1

| Opération | Codes du terrain | Écrans rangés (code V3) |
|---|---|---|
| Formalités | B1_T, B2, D1, MB1, REPRIPM | Demandes reçues (PROC_DEMANDE, fait main), Ouvrir un dossier (OUVERTURE_DOSSIER, fait main), Dossier RCS (lit), Mentions en marge, Diligences RCS, Édition interne d'un Kbis (lit + écrit) |
| DCA | DCA, DCADEMAT | Comptes annuels, Relances, Injonctions, Bilans en rejet (lit + écrit), Chiffres d'un dossier (lit) |
| DBE | DBE | Dépôts bénéficiaires, Relances, Injonctions, Rappels RBE, Bénéficiaires d'un dossier (lit + écrit), Divergences BEN, Rechercher un bénéficiaire (lit) |
| DAS | DAS | Dépôts d'actes RCS, Actes rejetés, Actes web non transmis (lit + écrit), Rétention d'actes (lit), Actes numérisés (fait main) |
| Affaires | VJUD, MJUD, MESIN, EF, TRIDIG, GEDJUD | Dossier judiciaire, Tribunal digital (lit), Nouvelle instance, Instance judiciaire, Mesure provisoire (lit + écrit), Enrôlement judiciaire, Documents judiciaires (fait main) |
| Audiences | PREAUD, PLUMITIF, PRECAB, GCONV, RETAUD, RETCAB | Rôles et cabinets, Audiences (fait main), Composition, Préparation d'audience, Convocations, Mise au point chambres, Retour d'audience, Délibérés (lit + écrit) |
| Décisions | REDA, SIGNJUD, ORDOSIGN, EDT_DIFF | Rédaction (fait main), Rédaction en masse, Destinataires, Signature électronique, Ordonnances à signer, Éditions différées (lit + écrit) |
| Procédures collectives | DEPPC, MPC, MODPC, CLOT, INTCREA | Nouvelle proc. collective, Dépôts d'événement PC, Dépôts PC en masse, Procédure collective (lit + écrit), Intégrer des créances (écrit), Clôture (fait main) |
| Injonctions de payer | IPE | Injonction de payer, Injonctions en attente, Suivi des préventions (lit + écrit) |
| Suivis | SDEMATJUD, VNOTIF, FNIG, SUIVI_LRAR_DEMAT, COFFRE_FORT, REQUETES | Suivi dématérialisation, Demandes FNIG, Retours LRAR, Requêtes métier (lit + écrit), Notifications (lit), Coffre-fort (fait main) |

60 écrans, tous déjà présents dans la V3 : 49 génériques branchés sur la base, 11 faits main.
DCADEMAT n'a pas besoin d'écran à lui : « Comptes annuels » (PROC_DCA) lit les demandes `DCA` et `DCADEMAT`,
les secondes dans le groupe « Dématérialisé (INPI, CREFO) » (`Serveur/Socle/EcransGeneres/LecteurComptesAnnuels.cs`).
PRECAB et RETCAB n'ont pas d'écran propre dans RIG v2 : le cabinet du juge passe par
`PROC_PREAUD` et `PROC_RETAUD` (sources v2, `DLL/Processus/PROC_PREAUD`, `PROC_RETAUD`).

## Les codes sans écran V3 (à porter pour une V2)

| Code | Libellé RIG v2 | Constat |
|---|---|---|
| CINS, CINSM | Saisie d'une inscription d'endettement ; saisie en masse | Sources v2 `Processus/Inscriptions/PROC_CINS(M)`, aucun écran V3 |
| CJRECT | Correction du Casier Judiciaire | Ticket Azure #215 ; seule l'action `XRCASIE` existe (`Metier/ActionsXaction.cs`) |
| SURV, RNSURVDEMAT | Console des surveillances ; retour de notification démat | Sources v2 `SURVEILLANCES/PROC_SURV` ; la V3 n'a que des surveillances séparées (relances DCA, DBE, IP) |
| EXPRESSO, GESTCOMM | Comptabilité et gestion commerciale Expresso ; Gestion commerciale | La V3 n'a que le paramétrage (Configurer › Facturation Expresso) |
| AMIJUD | — | Absent du catalogue des processus ; dans RIG v2, seulement l'impression sous pli (`RigPlieuse`) |
| GO | — | Absent du catalogue des processus ; « GO » n'apparaît dans RIG v2 que comme séparateur SQL |

## Les codes notés mais douteux

| Code | Constat |
|---|---|
| A1_C, B1_C, MB2B1 | Introuvables dans le code mais **présents** dans le catalogue des processus (immatriculation commerçant, immatriculation société, transformation B2 en B1) : rangés avec les Formalités, comme B1_T et B2 |
| MBE, MSTA, PLEG | Ni dans le code, ni dans le catalogue des processus de RIG_DEV : à faire préciser au greffe |
| MESIN, REDA, VJUD | Cités en retour positif, sans tâche : gardés dans leur opération |

## Sujets sans code PROC

- Liquidations d'astreinte (« MIKAB ») : nouveau processus, rien dans la V3.
- Écrans « Demandes » et « Alertes » : existent (PROC_DEMANDE, tuile « À traiter » de l'accueil).
- Transverse (socle, ergonomie) : hors de ce relevé.

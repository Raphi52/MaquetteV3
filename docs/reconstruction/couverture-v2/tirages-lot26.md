# Lot 26 du plan-30d57fd7 : envois au BODACC, comptes des agents, rôles et menu (01/01/2027)

Comparé à RIG v2 2026.6.6 et à ses vraies données (RIG_DEV, lue seulement). Rien n'a été envoyé : l'échange est éteint par défaut et le contrôle s'arrête au dépôt local.

## Les bordereaux du BODACC

Vingt bordereaux du registre transmis depuis 2025, tirés au hasard :

```sql
SELECT TOP (20) BRDRC_ID_BRDRC FROM BORDEREAU AS x
WHERE BRDRC_TYPE_BODACC IN ('AP','AU','A','ANU','BU','B','BR','C','CBC') AND BRDRC_ETAT = '2' AND BRDRC_DATE_CREATION >= '20250101'
  AND EXISTS (SELECT 1 FROM BODACC AS b WHERE b.BDCCR_ID_BRDRC = x.BRDRC_ID_BRDRC AND b.BDCCR_FLUX_XML IS NOT NULL)
ORDER BY HASHBYTES('SHA2_256', CONCAT(BRDRC_ID_BRDRC, 'lot26'))
```

Rejouer : `EchangesCheck --bordereaux lot26`, avec `RIGV3_BODACC_REFERENCE=RIG_DEV`, et `RIGV3_BODACC_DOCUMENTS` pour les documents (`tests/EchangesCheck/BodaccBordereauxReels.cs`). Les annonces sont remises « à préparer » dans une base d'essai, sans leur avis ; l'écran V3 les prépare, les régénère et les transmet ; chaque avis est comparé à celui que RIG v2 a gardé.

Joué le 01/01/2027, code 0 :

- **20 bordereaux identiques sur 20** aux écarts nommés près, dont 18 sans aucun écart (25BB/0038 porte l'accent de la commune, 26BB/0194 l'ordre des dirigeants) : mêmes annonces, mêmes avis ; régénérés sans changement, transmis dans la base d'essai, puis plus supprimables.
- **Suppression** : supprimer un bordereau préparé rend ses 2 annonces à préparer.
- **9 documents de contrôle identiques sur 9** gardés par RIG v2 et comparables (ABORENVAX, BX, CX, CBX) ; 4436109 (APX) et 4445235 (CX) ne le sont pas : le bordereau du premier n'existe plus, le second est vide.
- **3 rapports d'envoi identiques sur 3** (ATRANSBOD_1_IMP), les seuls que RIG v2 garde.

Rapports CBC (`EchangesCheck --redaction 25`, code 0) : 6 identiques sur les 6 facturés ; 743907, que sa demande facture 0 € pour 100 € transmis, est refusé à raison.

Aucun envoi.

### Écarts nommés

- **Ordre des dirigeants** : RIG v2 2026.6.6 le fixe (`GenerateurFluxBodaccRcs.cs:203`), l'ancien programme ne le garantissait pas. Les mêmes dirigeants y sont.
- **Accent d'une commune** : l'avis de 2025 en porte un que le nom de la commune n'a pas aujourd'hui dans la base.
- **Libellé de la catégorie de vente** dans la liste de contrôle : pour huit catégories (VPMA, VPMAC, VPMAP, VPMPS, VPPAC, VPPAP, VPPDO, VPPPA), RIG v2 imprime un libellé plus court, tenu dans une colonne que la V3 n'importe pas. La V3 imprime celui de l'écran. Aucun document comparé n'en portait.
- **Avis préalables** : RIG v2 écrit « total d'insertions » et ajoute un pied de page ; la V3 garde la forme des autres listes.

## Comptes des agents (GESTUTIL, 190 demandes depuis 2025)

Ces demandes ne gardent pas ce que l'agent a changé : rien à rejouer. Les gestes ont été lus dans le code de RIG v2 et joués dans `tests/EcransGeneresBaseCheck/Jeux/PROC_UTILISATEUR.gestes`.

L'écran est écrit mais **n'est pas au menu** : l'utilisateur l'en a fait retirer le 03/12/2026. Il l'a confirmé le 01/01/2027 : il reste hors du menu.

| Geste de RIG v2 | V3 |
|---|---|
| Rechercher, lister actifs, inactifs, Amitel | fait |
| Créer, modifier identité, service, signature | fait |
| Donner et retirer des rôles | fait |
| Importer les rôles d'un autre agent | fait : ils remplacent ceux du compte |
| Désactiver, réactiver | fait |
| Postes de l'agent | fait |
| Supprimer | fait si le compte n'a jamais agi ; sinon refusé, la désactivation est proposée. RIG v2 transfère ses demandes à un remplaçant |
| Exporter en XML (Amitel) | pas repris |

## Rôles et droits (GESTROLE, 6 demandes)

Créer, modifier, cocher les droits, supprimer un rôle libre : faits (`PROC_ROLE.gestes`). La définition d'un rôle ne repart pas vers RIG v2 tant que les deux tournent ensemble.

## Menu (GESTMENU, 11 demandes de 2 agents)

Le menu de la V3 est dans le code (`Pont/MenuAccueil.cs`), le même pour tous. Gestes de `PROC_MENU/Gestion/OPE_GESTION_MENU.cs`, un par un :

| Geste de RIG v2 | Ligne | Ce qui en tient lieu |
|---|---|---|
| Chercher un écran | 279 | la recherche de l'accueil le trouve et l'ouvre |
| Filtrer « avec lien », « sans lien » | 210 | sans objet : `EcransGeneresCheck` refuse un écran qu'on ne peut pas ouvrir |
| Double-clic pour le situer | 133 | la pastille de l'onglet dit son groupe |
| Ranger un écran dans un sous-menu, le retirer | 172, 322 | rien pour l'agent : le rangement se fait dans le code, contrôlé par `MenuGestesCheck`. À trancher par l'utilisateur |
| Valider, annuler | 303, 329 | suit le geste précédent |
| Exporter le menu en XML | 342 | sans objet : le menu est dans Git |
| Masquer ce qu'un agent n'a pas le droit d'ouvrir | — | les écrans interdits sont grisés (`Pont/Accueil.cs`) |

Chaque agent peut aussi ranger sa barre du bas et ses widgets (`web/src/accueil/nouveau/Dock.tsx`, `Widgets.tsx`).

## Ce qui reste, pesé par son usage depuis 2025

Repris par les lots 42 et 43 du plan.

| Écran | Demandes | Ce qui manque |
|---|---:|---|
| GEDMOD, modifier un document de la GED | 1 346 (16 agents) | la V3 dépose et lie les documents ; jamais comparée geste par geste. La demande ne dit ni l'affaire ni le document : pas de rejeu |
| PROC_INPI, bordereau LINPI | 47 (7 agents) | tout : période, trois séries, comptage par tarif, document LINPI_2_IMP |
| PROC_GESTION_SCANNER (Amitel) | 4 | l'écran ; le serveur lit et active déjà les scanners |
| PROC_CJNREJ, PROC_GCOURRIER, PROC_BORDLRAR | 0 | partiels : voir `ecrans.md` |
| PROC_IA_DCA, PROC_DIAG_SDCA, PROC_PARAM_RADIATION, PROC_RSERP | 0 | absents ; PROC_IA_DCA au lot 38, PROC_RSERP au lot 28 |
| PROC_RAPTUVAL | 33 essais d'un développeur | pas encore livré aux greffes : rien à reprendre aujourd'hui |
| PROC_CERTIF, PROC_SUIVI_IMPRESSION | 10 et 0 | retirés de la V3 à la demande de l'utilisateur le 03/12/2026 |

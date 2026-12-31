# Gestes rares de correction (lot 10 du plan-30d57fd7, 31/12/2026)

Deux écrans, un seul mécanisme : choisir l'objet, lire ce qui sera touché, donner un motif, confirmer. Le motif, l'ancienne valeur et la demande restent au journal ;
une ligne supprimée est rangée entière dans `soc.LigneSupprimee`. Référence : RIG v2 au tag 2026.6.6.

- **Supprimer une affaire, une procédure…** (`PROC_XXAFF`) : XXAFF, XXAFFPR, XXPC, XXPRV, XXMESURE, XXSURV, XXSDCA.
- **Corriger ou rattacher** (`PROC_XLIENPC`) : XLIENPC, XLIENPR, CSDA, XXEXE, XNUMERO, XPARAPH.
- Une prévention se corrige dans « Corriger une affaire » (`PROC_XAFF`, droit XAFFPR). XBCORRI et XACORRI : « Informations du dossier ». XXDCA : la correction d'une formalité.

Chaque geste exige le droit de SON code dans RIG v2 (`DroitsDesGestes.cs`), en plus de celui d'ouvrir l'écran.

**Refusé** : ce qui porte une facture, un encaissement, une décision inscrite au répertoire ou déjà rédigée, un document numérisé, ou un objet qui se supprime d'abord ; la raison est écrite. Le document signé d'une affaire supprimée est détaché, jamais effacé.
Un numéro encore porté ne se libère pas.

## Usage depuis 2025 (RIG_DEV)

```
SELECT DMND_CODE_PROSS, COUNT(*), SUM(CASE WHEN DMND_ETAT_DEMANDE = 'V' THEN 1 ELSE 0 END), MAX(DMND_DATE_CREATION) FROM DEMANDE
WHERE DMND_DATE_CREATION >= '20250101' AND DMND_CODE_PROSS IN ('XAFFPR', 'XXAFF', …) GROUP BY DMND_CODE_PROSS
```

Demandes / validées : XAFFPR 343/327 (326 sur la seule affaire 2026LS0085 : essais automatiques) ; XXAFF 136/102 ; XXSURV 74/72 ; MODNI 54/51 ; XNUMERO 54/53 ; XLIENPC 39/28 ; XXKBIS 26/0 ; XXINS 21/11 ;
XUSER 12/0 ; XPARAPH 11/9 ; CSDA 11/10 ; XBCORRI 10/9 ; XLIENPR 10/0 ; XXEXE 10/9 ; XXAFFPR 9/4 ; XXMESURE 6/5 ; XXPC 4/3 ; XACORRI 4/2 ; XXSDCA 3/2 ; XXPRV 2/1 ; XXDCA 2/1 ; NOUVNI 2/1.

**Sans objet** : CSDANI, XAC, XDASNI, XDCAEXO, XDPR, XMENTION, XPC, XSERVICE, XX_ORD, XXDAS, XXNI, XXINPI n'ont depuis 2025 que des demandes abandonnées (état X) le 11/12/2026, jour où 374 codes ont été ouverts
à la suite (833 demandes) ; XUSER et XXKBIS n'en ont aucune validée. La même requête, avec `DMND_ETAT_DEMANDE = 'V'` et sans date, donne la dernière validée citée dans `ecrans.md`.

## Rejeu

Tirage : `ORDER BY CHECKSUM(DMND_ID_DMND, 'lot10')` sur les demandes validées ; toutes quand il y en a moins de 20. Sur un jeu à soi (`demandes-a-soi --judiciaires --demandes <liste>`) :

```
RigV3.Repetition rejouer-gestes-rares --demandes <liste> --serveur http://127.0.0.1:<port> --fichier <jeu>
```

L'objet est remis à ce qu'il était avant, le geste est joué par la route de l'écran, puis l'objet, la demande, ses liens et son action sont comparés à RIG v2.

| code | demandes | rejouées | sans écart | reste |
|---|---|---|---|---|
| XLIENPC | 20 | 20 | 20 | — |
| CSDA | 10 | 7 | 7 | 6530008, 6530036, 6630420 : même société au départ et à l'arrivée dans RIG v2 ; la V3 répond « Rien n'est changé » |
| XAFFPR | 9 | 9 | 7 | 4206312 : un évènement ajouté par l'agent le même jour ; 7093134 : l'agent changeait aussi le nom |
| XXEXE | 9 | 9 | 9 | le mauvais exercice d'origine n'est dit nulle part : un autre du dossier, sinon une copie du bon close un an plus tôt |

XXEXE ne nomme pas le dépôt et XAFFPR ne dit pas ce qui a changé : leur rejeu prouve la demande et le mécanisme, pas la saisie d'origine.
CSDA : le premier passage avait trouvé un vrai défaut (la demande n'était pas reliée à l'action du dépôt), corrigé.

**Relus sans rejeu** (RIG v2 a effacé les objets, ou la demande ne dit pas la saisie) :

- XXAFF : 19 affaires supprimées ne laissent aucune ligne dans 14 tables, comme la V3 ; le nom de la demande est identique.
- XXSURV : 13 demandes ont supprimé une relance, conformes ; une cinquantaine sur 72 n'en supprimaient aucune.
- XNUMERO 53 sur 53 et XPARAPH 9 sur 9 : même trace, aux espaces près.

## Écarts connus

- Le courriel qui annonce une suppression dans RIG v2 ne part pas.
- CSDA : deux demandes de 2024 déplaçaient une formalité sans dépôt ; la V3 ne déplace qu'un dépôt. La fiche information du dépôt n'est pas remise « à traiter ».
- XPARAPH : le pli correspondant de la base commune n'est pas marqué.
- XLIENPC : les procédures « au nom de ses parties » se lisent, mais se recopient dans le champ au lieu de se cliquer.
- XXSURV : 2 demandes restées en état T et 2 ordonnances à signer passées en X dans RIG v2, sans explication trouvée.

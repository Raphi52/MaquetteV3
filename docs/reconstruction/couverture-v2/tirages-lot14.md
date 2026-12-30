# Lot 14 du plan-30d57fd7 : fonds, fusions et noms de domaine dans les modifications (30/12/2026)

Chaque demande est tirée dans RIG_DEV, rejouée dans la V3 par `Outils/Repetition/RejouerModification.cs` (et `RejouerModification.Fonds.cs`) et comparée colonne par colonne. Ce que l'outil ne rejoue pas compte en écart.

## Évènements acceptés

DAAC, FUSI, OETSA, ABDAC, ABDA, ASSO, NODOM, NODET, DALG, AFDC, AFDCC, ACHA, MLGE, APAF, VENTE, RELG, OETSL, RALG, RESLG, GAEAR, EURO, et en plus MLOG et TEPMH.
Part des demandes validées depuis le 01/01/2025 dont tous les évènements s'inscrivent : MB1 11 547 sur 11 597 (99,57 %), MD1 99,82 %, MB2 98,76 %, MA1 98,87 %.

## Encore refusés

Nombre de fois depuis 2025 (les quatre formalités / MB1 seule) : COLPM 8/7, FPOU 7/5, NATID 6/5, TETSH 4/3, NATI 3/1, DPER 3/0.
Deux fois : RUEPA, MLOF, PLGE, MORDI, TETET, AMOBS, TPBE, MDEF, PRENO.
Une fois : REGUL, LICA, RUETS, RECE, SEIRL, INSAI, SESS, AACP, ACONJ, RATSS, MNSTA, FPOUS, MEUID, PSEU, MDCA, CESM2.

```sql
SELECT v.EVNRC_CODE_EVENEMENT_RCS, d.DMND_CODE_PROSS, COUNT(DISTINCT d.DMND_ID_DMND) FROM DEMANDE d
JOIN EVENEMENT_RCS v ON v.EVNRC_ID_ACTRC = d.DMND_ID_ACTRC
WHERE d.DMND_CODE_PROSS IN ('MB1','MD1','MB2','MA1') AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_VALIDATION >= '20250101'
  AND v.EVNRC_CODE_EVENEMENT_RCS NOT IN (<codes acceptés>)
GROUP BY v.EVNRC_CODE_EVENEMENT_RCS, d.DMND_CODE_PROSS
```

## Le tirage de preuve

Trente demandes jamais vues, portant un des codes du lot, jouées une seule fois après la dernière correction :

```sql
SELECT TOP 30 d.DMND_ID_DMND FROM DEMANDE d
WHERE d.DMND_CODE_PROSS IN ('MB1','MD1','MB2','MA1') AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_VALIDATION >= '20250101'
  AND EXISTS (SELECT 1 FROM EVENEMENT_RCS x WHERE x.EVNRC_ID_ACTRC = d.DMND_ID_ACTRC
    AND x.EVNRC_CODE_EVENEMENT_RCS IN ('DAAC','FUSI','OETSA','ABDAC','ABDA','ASSO','NODOM','NODET','DALG','AFDC','ACHA','MLGE'))
ORDER BY HASHBYTES('MD5', CONCAT('lot14-preuve-3', d.DMND_ID_DMND))
```

**Barre de 90 % NON tenue** : 8 sans écart sur 30 (27 %), 12 (40 %) une fois ressaisi le texte que l'agent avait retouché. Aucune refusée, aucune erreur technique.

- Sans écart : 6552339, 6786432, 6856539, 6925165, 6785667, 6505850, 6904533, 6575578.
- Avec le texte ressaisi : 6780240, 6653153, 6667367, 6550862.

| Ce qui reste (lot 27) | Demandes | Cause |
|---|---|---|
| « Établissement déjà connu » coché par la V3 et pas par RIG v2, ou l'inverse | 6550916, 6759469, 6837771 (leur seul écart hors texte), 6610894, 6723022 ; à l'inverse 6924194 | La V3 le dit dès que l'établissement ouvert a un NIC. Vrai 87 fois sur 122 pour DAAC depuis 2025, 97 sur 97 pour DACR : pour DAAC la règle manque, et l'écran n'a pas de champ pour le dire |
| Catégorie de l'établissement (siège et principal, ou principal) | 6520490, 6610894, 6723870 | La V3 compare les adresses du siège et du principal ; RIG v2 garde ici l'autre réponse ; cause non établie |
| Date de début de l'activité, vide dans RIG v2 | 6519624, 6520490, 6713877 | La V3 y porte la date de l'établissement ; cause non établie |
| « Date du premier avis publié au Bodacc » écrite par la V3, absente de RIG v2 | 6519624, 6723022 | Cause non établie |
| Nom de domaine ajouté sans évènement NODOM | 6694712 | L'outil ne le rejoue que si l'évènement est là |
| Enseigne et activité annoncée de la branche | 6825134 | Non rejouées |
| Second avis de presse, activité ambulante de la branche, avis préalable | 6924194 | Non rejoués |
| Fusion : date d'effet de la société apporteuse, ordre des phrases | 6618732 | La V3 n'écrit pas cette date à l'entourage |
| Mise en location-gérance : destination LGT au lieu de LGP, activité identique | 6814454 | La V3 pose toujours LGP |
| Activité réécrite, texte d'exploitation, NIC retiré | 6545170, 6623951, 6713877 | Saisies de l'agent |
| Adresse du vendeur changée depuis | 6642164 | Donnée d'aujourd'hui dans RIG_DEV |
| Branche achetée à un vendeur d'un autre greffe, annonce et mention entièrement récrites | 6740213 | Un établissement et un article d'écart, textes de l'agent |

Tirages de mise au point, avant la preuve (les corrections viennent d'eux) : 56 demandes puis 73, 15 sans écart et 22 avec le texte ressaisi au second.

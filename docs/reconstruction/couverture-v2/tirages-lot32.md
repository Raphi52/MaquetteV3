# Lot 32 du plan-30d57fd7 : opposition à injonction de payer, échéances des procédures, sociétés sans activité, notification (02/01/2027)

**État : le code est écrit, rien n'est encore rejoué.** La base d'essai était fermée aux lots toute la journée du 02/01/2027 (disque du poste plein). Aucun de ces quatre écrans n'est donc compté « couvert ».

## Comment les demandes sont tirées

```sql
SELECT DMND_ID_DMND FROM DEMANDE
WHERE DMND_CODE_PROSS = 'OIPE' AND DMND_DATE_VALIDATION >= '20250101'
  AND DMND_ID_DMND NOT IN (<les demandes de mise au point, ci-dessous>)
ORDER BY HASHBYTES('MD5', CONCAT('lot32-1', DMND_ID_DMND))
```

| Code | Rôle | Demandes |
|---|---|---|
| OIPE | mise au point | celles du lot 11 et les voisines : 6603965, 6982857, 6887593, 6680797, 6580932, 6859236, 6633427, 6860943, 6716522, 6920767, 7014241, 6777592, 6874370, 6920821, 6960513, 6971161, 6654888, 6777616, 6796476, 6874334, 6697974, 7016599, 6537902, 6999045, 6784562, 6964941, 6746129, 6577283, 6887634, 6834593, 6544749, 6887554, 6937227, 7019467, 6682439, 6920791, 6786285, 7027724, 6680845, 6673147 |
| OIPE | **tirage final**, graine « lot32-1 », jamais rejouées ; n'y toucher qu'après la dernière correction | 6807921, 6607149, 6999067, 6550769, 7007354, 6987770, 6573146, 6596251, 6871820, 6710727, 6716769, 7014201, 7019496, 6718896, 6743001, 6711817, 6874365, 6693048, 6693020, 6663386 |
| OIPE | réserve, même graine, rangs suivants (si une correction suit le tirage final) | 6913148, 6875766, 7006154, 6788061, 6855681, 6851852, 6698009, 6667832, 6607250, 6731809 |
| NOTIF | toutes depuis 2025 | 6532205, 6559547, 6621897, 6635124, 6698081, 6867575, 6872138, 7005491, 7006321 |
| SSAC2A | toutes celles qui ont servi un dossier depuis 2025 | 6530201, 6578886, 6581985, 6581986, 6605559, 6611129, 6685752, 6695463, 6712088, 6712089, 6712090, 6712091, 6721890, 6731606, 6740791, 6740792, 6771661, 6771662, 6790922, 6790923, 6790924, 6790925, 6848647, 6861089, 6891649, 6891650, 6891651, 6951759, 6951760, 6999625, 6999626, 6999627, 6999628 |
| SURVPC | sans tirage : les 39 demandes ne gardent ni le choix ni les dates ; c'est la liste qui se compare, sur trois périodes | — |

## Ce qui est mesuré

| Code | Dernière mesure | Ce qui reste à jouer |
|---|---|---|
| OIPE | 0 sans écart sur 20 (lot 11, avant les corrections) | banc PROC_IPSUIVI, les 20 du lot 11, puis le tirage final (visé : 18 sur 20) |
| NOTIF | aucune | banc PROC_NOTIF, les 9 demandes |
| SSAC2A | aucune | banc PROC_SSAC2A, les 33 relances, la lettre AMDRO_3 et l'imprimé ILRAR_2 |
| SURVPC | aucune | banc PROC_SURVPC, la liste comparée à la requête de RIG v2 sur trois périodes |

## Ce qui ne se compare pas, et pourquoi

- OIPE : le numéro de recommandé. La Poste le donne, il ne sort d'aucune règle.
- SSAC2A : la relance 2 de RIG v2 (« liste seule ») n'est pas reprise ; les 210 relances de RIG_DEV sont toutes des premières relances.
- SSAC2A : le texte de la relance n'a plus de colonne dans la base V3.

## Pour jouer le reste

`.\fenetre-sql.ps1 '.\tests.ps1 EcransGeneresBase'`, puis l'outil `RigV3.Repetition` sur un jeu à soi (`demandes-a-soi`, toutes les demandes en un seul appel) : `rejouer-opposition` pour OIPE, `rejouer-guichet` pour NOTIF et SSAC2A (avec `--source` vers RIG_DEV pour comparer la lettre).

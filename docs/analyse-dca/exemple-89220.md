# Analyse du flux DEMAT_DCA 89220 — étage 1 (règles sans IA)

Produit le 18/12/2026 à 01:27 par le banc du lot 1 (`tests\AnalyseDcaCheck`, commande `AnalyseDcaCheck.exe --exemple 89220 <fichier>`),
moteur `dca-1.0.0`, sur la copie de dev `127.0.0.1,14330` / `rigv3_rep_RIGDEV_v3_20261201_195429` (copie de SQL-DEV\DEV / RIG_DEV du 2026-12-01), **en lecture seule**.
Ni lecteur de pièces (lot 2) ni lecture IA (lot 3) ne sont branchés : les contrôles de pièces et d'étage 2 disent « Je ne sais pas » et pourquoi.

**État : Finie** · **Synthèse : AReviser**

22 contrôles : 6 ✅ Conforme · 9 ❔ Je ne sais pas · 7 ➖ Sans objet.

## Ce que dit la base

| | |
|---|---|
| Flux (v2.DEMAT_DCA) | 89220, origine INPI_DCA, émetteur INPI, créé le 02/12/2026 |
| Déclaré par le flux | SIREN 930538426, « BELLOPTIQUE », clôture —, durée — mois, type de compte — |
| Confidentialités du flux | bilan non, résultat non, présentation simplifiée non, dispense d'annexe non |
| Fichiers déclarés | 1-Bilan Complet.pdf (DMTDCA_NOM_FICHIER), 2-Document de synthèse.pdf (DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE) |
| JSON INPI (DMTDCA_XMLT) | SIREN 930538426, « BELLOPTIQUE », exercice du 01/01/2025 au 31/12/2025, niveau de confidentialité 0, — salarié(s), commissaire aux comptes —, dispense d'annexe non |
| Demande (v2.DEMANDE) | 7080016, DCADEMAT, état V, « BELLOPTIQUE (31/12/2025) » |
| Dossier RCS | 2024B01668 (id 201218), SIREN 930538426, « BELLOPTIQUE », Sarl (RL), immatriculé le 04/07/2024 |
| Clôture statutaire, fin, radiation | —, fin de la société —, radiation — |
| Capital, activité | — — ; « — », NAF 7010Z |
| Dirigeants | — |
| Exercices | clos le 31/12/2025, déposé |

## Contrôle par contrôle

| Contrôle | Verdict | Trouvé | Source du trouvé | Attendu | Source de l'attendu | Raison | Motif de réclamation proposé |
|---|---|---|---|---|---|---|---|
| SIREN (`verification_siren`, étage 1) | ✅ Conforme | 930538426 | v2.DEMAT_DCA.DMTDCA_CODE_IDENTIFIANT (flux 89220) | 930538426 | rec.DossierRcs.Siren (dossier 2024B01668) | le SIREN est le même dans le flux, le JSON INPI et le dossier RCS | — |
| Dénomination (`verification_denomination`, étage 1) | ✅ Conforme | BELLOPTIQUE | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.companyName | BELLOPTIQUE | v2.INSCRIT_PM.INSPM_DENOMINATION_STATUT / INSPM_DENOMINATION_USAGE (dossier 2024B01668) | même dénomination, aux accents, à la casse, à la ponctuation et à la forme juridique près | — |
| Date de clôture (`verification_date_cloture`, étage 1) | ✅ Conforme | 31/12/2025 | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.dateCloture | 31/12/2025 | v2.EXERCICE.EXRCC_DATE_CLOTURE (exercice 648329) (dossier 2024B01668) | date seule déclarée : celle du JSON INPI (RIG v2 ne pose DMTDCA_DATE_CLOTURE que pour les flux XBRL) ; c'est celle d'un exercice du dossier | — |
| Clôture à la date statutaire (`cloture_statutaire`, étage 1) | ➖ Sans objet | 31/12 | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.dateCloture | (vide) | v2.INSCRIT_PM.INSPM_CLOTURE_STATUTAIRE (dossier 2024B01668) | le dossier n'a pas de clôture statutaire inscrite (personne physique ou champ vide) | — |
| Date de fin de la société (`verification_date_fin_societe`, étage 1) | ✅ Conforme | 31/12/2025 | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.dateCloture | aucune date de fin inscrite | v2.INSCRIT_PM.INSPM_EXPIRATION_PM / rec.DossierRcs.DateRadiation (dossier 2024B01668) | la société existe à la date de clôture | — |
| Continuité des exercices (`verification_continuite_exercices`, étage 1) | ➖ Sans objet | 01/01/2025 | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.dateDebutExerciceComptable | aucun exercice précédent | v2.EXERCICE (dossier 2024B01668) | premier exercice connu du dossier : pas de clôture précédente à prolonger | — |
| Exercice déjà déposé (`verification_exercice_deja_depose`, étage 1) | ✅ Conforme | aucun dépôt DCA de l'exercice clos le 31/12/2025 | v2.EXERCICE / v2.DEPOT_RCS (dossier 2024B01668) | exercice non déposé, ou déposé par ce flux | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.dateCloture | aucun dépôt antérieur de cet exercice | — |
| Niveau de confidentialité (flux / INPI) (`coherence_niveau_confidentialite`, étage 1) | ✅ Conforme | bilan confidentiel non, résultat confidentiel non, présentation simplifiée non | v2.DEMAT_DCA.DMTDCA_CONFIDENTIALITE / DMTDCA_RESULTAT_CONFI / DMTDCA_PRESENTATION_SIMPLIFIEE (flux 89220) | niveau 0 « non confidentiel » : bilan confidentiel non, résultat confidentiel non, présentation simplifiée non | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite, compteBilan, compteResultat, depotSimplifie | le flux déclare les confidentialités du JSON INPI | — |
| Holding et confidentialité (`coherence_holding`, étage 1) | ➖ Sans objet | niveau 0 « non confidentiel » | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | une confidentialité demandée | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | aucune confidentialité demandée : le contrôle holding ne s'applique pas | — |
| Fichiers déclarés par le flux (`fichiers_declares`, étage 1) | ❔ Je ne sais pas | — | — | — | — | lecture des pièces non branchée | — |
| Pièces lisibles (`bilan_lisible`, étage 1) | ❔ Je ne sais pas | — | — | — | — | lecture des pièces non branchée | — |
| Présence du bilan actif (`presence_bilan_actif`, étage 1) | ❔ Je ne sais pas | — | — | — | — | lecture des pièces non branchée | — |
| Présence du bilan passif (`presence_bilan_passif`, étage 1) | ❔ Je ne sais pas | — | — | — | — | lecture des pièces non branchée | — |
| Présence du compte de résultat (`presence_compte_de_resultat`, étage 1) | ❔ Je ne sais pas | — | — | — | — | lecture des pièces non branchée | — |
| Présence des annexes (`presence_annexes`, étage 1) | ❔ Je ne sais pas | — | — | — | — | lecture des pièces non branchée | — |
| Présence de la déclaration de confidentialité (`presence_declaration_confidentialite`, étage 1) | ➖ Sans objet | aucune confidentialité demandée | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | la déclaration de confidentialité non exigé(e) | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | aucune confidentialité demandée | — |
| Présence du bilan simplifié (`presence_bilan_simplifie`, étage 1) | ➖ Sans objet | pas de présentation simplifiée (non confidentiel) | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | le bilan simplifié non exigé(e) | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | pas de présentation simplifiée (non confidentiel) | — |
| Présence du rapport du commissaire aux comptes (`presence_rapport_cac`, étage 1) | ➖ Sans objet | aucun commissaire aux comptes déclaré | v2.DEMAT_DCA.DMTDCA_NOM_FICHIER_RAPPORT_CAC (flux 89220) | le rapport du commissaire aux comptes non exigé(e) | v2.DEMAT_DCA.DMTDCA_NOM_FICHIER_RAPPORT_CAC (flux 89220) | aucun commissaire aux comptes déclaré | — |
| Présence de l'affectation du résultat (`presence_affectation_resultat`, étage 1) | ❔ Je ne sais pas | — | — | — | — | lecture des pièces non branchée | — |
| Taille de l'entreprise et confidentialité demandée (`taille_entreprise`, étage 2) | ➖ Sans objet | niveau 0 « non confidentiel » | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | une confidentialité ou une présentation simplifiée demandée | JSON INPI du flux 89220 (v2.DEMAT_DCA.DMTDCA_XMLT) : annualAccount.content.comptesAnnuels.niveauConfidentialite | ni confidentialité ni présentation simplifiée demandée : la taille n'a pas à être vérifiée | — |
| Capital social du bilan et du registre (`capital_social_bilan_vs_kbis`, étage 2) | ❔ Je ne sais pas | — | — | — | — | aucun capital inscrit au registre (personne physique ou capital absent) | — |
| Résultat du bilan et de l'affectation (`valeur_bilan_vs_pvag`, étage 2) | ❔ Je ne sais pas | — | — | — | — | résultat au bilan : lecture IA non branchée | — |

## Lecture du résultat (ajoutée à la main, lot 1, 18/12/2026 — perdue si le fichier est régénéré)

- **À revoir, et pas « à réclamer »** : aucune règle ne trouve d'écart. Les 9 « Je ne sais pas » viennent de ce qui n'est pas encore branché
  (lecture des pièces : lot 2 ; lecture IA : lot 3) et du capital, absent de cette base.
- **La date de clôture vient du JSON INPI** : pour un flux INPI, RIG v2 laisse `DMTDCA_DATE_CLOTURE` vide (il ne la remplit que pour les
  anciens flux XBRL, `Edi\DLL\EdiMetier\EdiDematDCA\DematDCADemande.cs:128`) et reprend la date du flux
  (`RIG\DLL\Processus\PROC_DCA\PROC_DCA.cs:1687-1688`). Le moteur fait le même repli (`DossierDca.Cloture()`). La première version du
  moteur ne le faisait pas : elle proposait à tort de réclamer ce dépôt (« le flux ne déclare pas de date de clôture ») — c'est ce vrai
  flux qui a montré l'erreur, corrigée et ajoutée aux dossiers d'essai.
- **Le dossier 2024B01668 est incomplet dans la copie de dev** : ni inscrit personne morale, ni capital, ni dirigeant, ni activité. Ce
  n'est pas la lecture du moteur : la route du serveur de dev qui lit le même dossier par un autre chemin
  (`GET http://127.0.0.1:5080/ecrans-main/3801/dossiers/2024B01668`, `Serveur\Socle\EcransMain\LectureDossier.cs`) rend aussi un extrait
  Kbis vide (`"extrait":[]`). D'où « Sans objet » pour la clôture statutaire et « Je ne sais pas » pour le capital.
- **L'exercice clos le 31/12/2025 est marqué déposé** et la demande du flux (7080016) est validée (état V). Le contrôle « Exercice déjà
  déposé » écarte le dépôt fait par le flux analysé (`DPTRC_ID_DMTDCA`) et ne trouve aucun autre dépôt de cet exercice : conforme.
  Je n'ai pas vérifié à part que le dépôt de cet exercice porte bien ce flux.
- **Une curiosité du flux, pour le lot 2** : la colonne `DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE` porte « 2-Document de synthèse.pdf ».

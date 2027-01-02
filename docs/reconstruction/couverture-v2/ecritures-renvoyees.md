# Ce qu'un agent modifie repart-il le soir ?

Toutes les écritures du serveur sur les tables envoyées à l'interconnexion des juridictions, chacune avec ce que fait RIG v2 2026.6.6 (fichier:ligne). La règle est à un seul endroit, `RemiseAEnvoyer.cs`, appelée par la porte d'écriture des écrans (`GesteEnCours.EcrireAsync` et `InsererAsync`) : un écran neuf en profite sans rien faire.

| Ce qui change | Repart le soir |
| --- | --- |
| une audience (un champ, les numéros d'appel) | oui |
| une procédure collective | oui, aux deux envois : banque de données et Infogreffe |
| une affaire, ses appels, ses parties, ses décisions | oui, avec les audiences de ses appels ; une seule fois par jour si elle n'était pas encore partie |
| une prévention, un dépôt | non : RIG v2 ne les envoie qu'à leur création |
| une fiche ouverte et refermée sans changement | non |
| une suppression | l'audience supprimée part par son propre envoi ; une affaire effacée ne fait rien repartir |

Si la modification ne change rien à ce que le partenaire reçoit (le client d'une procédure, par exemple), la ligne est remise à envoyer comme dans RIG v2, mais la V3 n'envoie pas deux fois un contenu identique (`FluxSortants.DejaPrepareAsync`). RIG v2, lui, le renvoie.

Dans RIG v2, le déclencheur ne remet à envoyer à Infogreffe que la première ligne d'une modification qui en touche plusieurs ; la V3 les remet toutes.

`Passage` : `porte` (la règle s'applique), `ajout` (une ligne neuve, par la porte), `sans renvoi` (par la porte, règle levée parce que RIG v2 n'enregistre pas l'affaire), `directe` (hors de la porte : l'envoi lui-même, une recopie, ou un texte joué plus loin). `EchangesCheck --renvoi` relit le code et rougit si une écriture manque ici, n'existe plus, change de passage ou n'a pas sa règle ; il donne la ligne à ajouter.

## Les écritures

| Table | Écriture | Fichier | Nombre | Passage | RIG v2 | Effet |
| --- | --- | --- | --- | --- | --- | --- |
| AppelAffaire | INSERT | AcceptationEnrolement.cs | 1 | ajout | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | UPDATE | AvocatsRpva.cs | 1 | sans renvoi | RPJCRenEdiEntrant.cs:404 : la demande de renvoi d'un avocat est notée sur l'appel seul | ne repart pas |
| AppelAffaire | INSERT | ContestationsCreancesV2.cs | 1 | ajout | OPE_CREANCE.cs:242, :268 et CreanceTransitoire.cs:1134 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | UPDATE | EcritureCloture.cs | 2 | porte | OPE_SELECT_PC.cs:2494, OPE_ENROLEMENT_REQUETE.cs:1039 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | DELETE | EcrivainCreancesControle.cs | 1 | directe | frmCreanceControle.frm:614-648 ; jouée par EcrireSansRenvoiAsync | ne repart pas |
| AppelAffaire | UPDATE | EcrivainMiseAuPointChambres.cs | 2 | porte | PROC_MPCS.cs:1845, PROC_MJUDS.cs:2251 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | UPDATE | EcrivainPreparationAudience.cs | 1 | sans renvoi | OPE_EDIT_PLUMITIF.cs:324 : les numéros d'appel sont posés sur les appels, sans l'affaire | ne repart pas (l'audience, elle, repart) |
| AppelAffaire | INSERT | EcrivainRetourAudience.cs | 1 | ajout | PROC_MJUDS.cs:2251 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | UPDATE | EcrivainRetourAudience.cs | 1 | porte | PROC_MJUDS.cs:2251 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | INSERT | EcrivainSuiviIp.cs | 1 | ajout | OPE_IPSUIVI.cs:2535 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | DELETE | EtapesInstanceV2.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | UPDATE | EtapesInstanceV2.cs | 3 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | UPDATE | InjonctionsIsurv.cs | 1 | porte | PROC_ISURV.cs:611 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | UPDATE | RegularisationInjonctionV2.cs | 1 | porte | OPE_RETOUR.cs:176, RelanceRcs.cs:175, DiligenceRcs.cs:540 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| AppelAffaire | INSERT | SiteWebEnrolements.cs | 1 | ajout | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Audience | DELETE | EcritureAudiences.cs | 1 | porte | PROC_RECHERCHE_AUDCAB.cs:1058-1240 : la ligne gardée part par l'envoi des audiences supprimées | part comme audience supprimée |
| Audience | INSERT | EcritureAudiences.cs | 1 | ajout | OPE_CREATION_AUDIENCE.cs:143 | part à sa création |
| Audience | UPDATE | EcritureAudiences.cs | 1 | porte | AudienceCabinet.Sauve AudienceCabinet.cs:1299-1323 (OPE_CREATION_AUDIENCE.cs:143) | repart si un champ a changé |
| Audience | UPDATE | EcrivainPreparationAudience.cs | 1 | porte | AudienceCabinet.cs:1630, puis OPE_EDIT_PLUMITIF.cs:324 | repart si un champ a changé |
| Audience | INSERT | InjonctionsIsurv.cs | 1 | ajout | PROC_ISURV.cs:493-500 ; un cabinet créé naît à diffuser | part à sa création |
| Audience | UPDATE | InterJuridictionsExtractions.cs | 3 | directe | l'envoi : EdiINTERJCTInstanceEdiSortant.cs:51-74, EdiINTERJCTEdiSortant.cs:119 | pose ou retire la marque lui-même |
| Decision | UPDATE | ContestationsCreancesV2.cs | 1 | porte | OPE_CREANCE.cs:242, :268 et CreanceTransitoire.cs:1134 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | DELETE | DemandesRcs.cs | 1 | sans renvoi | frmCreanceControle.frm:592-660, frmPCTPG.frm:1192-1283 : l'affaire s'efface | ne repart pas |
| Decision | UPDATE | EcritureRedaction.cs | 1 | sans renvoi | OPE_DECISION_JUDICIAIRE.cs:161 : la décision seule | ne repart pas |
| Decision | INSERT | EcrivainChangementJuge.cs | 1 | ajout | Ordonnance.cs:202 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | INSERT | EcrivainDemandesTresor.cs | 1 | ajout | TpgOrdonnance.cs:409 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | UPDATE | EcrivainImpressionLegale.cs | 1 | sans renvoi | DocumentREDA.cs:462-464 : la décision seule ; l'affaire est remise juste après | voir Instance, même fichier |
| Decision | UPDATE | EcrivainInjonctionsDePayer.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | INSERT | EcrivainMiseAuPointChambres.cs | 1 | ajout | PROC_MPCS.cs:1845, PROC_MJUDS.cs:2251 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | UPDATE | EcrivainOrdonnancePresident.cs | 2 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | UPDATE | EcrivainOrdonnancesASigner.cs | 2 | porte | OPE_LISTE_ORDONNANCES.cs:3320 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | INSERT | EcrivainOrdonnancesTresor.cs | 1 | ajout | TpgOrdonnance.cs:409 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | UPDATE | EcrivainRedactionEnMasse.cs | 4 | sans renvoi | PROC_REDA_MASSE.cs:226, DocumentREDA.cs:462-464 : la décision seule ; l'affaire est remise juste après | voir Instance, même fichier |
| Decision | UPDATE | EcrivainRetourAudience.cs | 1 | porte | PROC_MJUDS.cs:2251 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | UPDATE | EcrivainSurveillanceIp.cs | 1 | porte | OPE_TRAITEMENTS.cs:909, :952 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | DELETE | EtapesInstanceV2.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | UPDATE | InjonctionsIsurv.cs | 1 | porte | PROC_ISURV.cs:611 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Decision | UPDATE | RegularisationInjonctionV2.cs | 2 | porte | OPE_RETOUR.cs:176, RelanceRcs.cs:175, DiligenceRcs.cs:540 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| DepotProcedure | INSERT | DepotsPcV2.cs | 1 | ajout | DepotPC.cs:131 | part à sa création |
| DepotProcedure | INSERT | EcritureDepotsJud.cs | 1 | ajout | DepotPC.cs:148 | part à sa création |
| DepotProcedure | DELETE | EcrivainCreancesControle.cs | 1 | porte | frmCreanceControle.frm:592-660 ; DepotPC.cs:245-262 : aucun renvoi | ne repart pas |
| DepotProcedure | DELETE | EvenementsSaisisPcV2.cs | 1 | porte | DepotPC.cs:270-298 : aucun renvoi | ne repart pas |
| DepotProcedure | UPDATE | EvenementsSaisisPcV2.cs | 1 | porte | DepotPC.cs:245-262 : ni déclencheur ni remise (OPE_DEPOT.cs:219-222) | ne repart pas |
| DepotProcedure | UPDATE | InterJuridictionsProcedures.cs | 1 | directe | l'envoi : EdiINTERJCTEdiSortant.cs:119 | pose la marque lui-même |
| Instance | UPDATE | AcceptationEnrolement.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | ContestationsCreancesV2.cs | 2 | porte | OPE_CREANCE.cs:242, :268 et CreanceTransitoire.cs:1134 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | CreationPcV2.cs | 1 | porte | OPE_ENTREPRISE.cs:334-361 (la procédure créée depuis l'affaire) ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | INSERT | CreationV2.cs | 1 | ajout | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | DELETE | DemandesRcs.cs | 1 | porte | Instance.cs:4588 : effacer ne remet rien à envoyer | ne repart pas |
| Instance | INSERT | EcritureCloture.cs | 2 | ajout | OPE_SELECT_PC.cs:2494, OPE_ENROLEMENT_REQUETE.cs:1039 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | UPDATE | EcrivainChangementJuge.cs | 2 | porte | Ordonnance.cs:202 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | EcrivainCreancesExpresso.cs | 1 | porte | CreanceTransitoire.cs:1134 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | EcrivainDemandesTresor.cs | 2 | porte | TpgOrdonnance.cs:409 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | EcrivainImpressionLegale.cs | 1 | porte | DocumentREDA.cs:464, UpdateCentralisation Instance.cs:4700 | l'affaire repart, sans ses audiences |
| Instance | UPDATE | EcrivainInjonctionsDePayer.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | INSERT | EcrivainOrdonnancePresident.Reclamation.cs | 1 | ajout | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | INSERT | EcrivainOrdonnancePresident.cs | 1 | ajout | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | UPDATE | EcrivainOrdonnancePresident.cs | 2 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | INSERT | EcrivainOrdonnancesTresor.cs | 1 | ajout | TpgOrdonnance.cs:409 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | UPDATE | EcrivainRedactionEnMasse.cs | 2 | porte | DocumentREDA.cs:464, UpdateCentralisation Instance.cs:4700 | l'affaire repart, sans ses audiences |
| Instance | INSERT | EcrivainSuiviIp.cs | 1 | ajout | OPE_IPSUIVI.cs:2535 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | UPDATE | EcrivainSuiviIp.cs | 1 | porte | OPE_IPSUIVI.cs:2535 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | INSERT | EcrivainSurveillanceIp.cs | 1 | ajout | OPE_TRAITEMENTS.cs:909, :952 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | UPDATE | EcrivainSurveillanceIp.cs | 1 | porte | OPE_TRAITEMENTS.cs:909, :952 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | EtapesInstanceV2.cs | 5 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | EtapesMjudV2.cs | 1 | porte | OPE_TRIBUNAL_DIGITAL.cs:127-129, puis OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | InfogreffeTransmissions.cs | 1 | directe | l'envoi : GEIDEDeCIxJudDEEdiSortant.cs:125 | remet l'affaire à envoyer, sans ses audiences |
| Instance | INSERT | InjonctionsIsurv.cs | 1 | ajout | PROC_ISURV.cs:611 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | part à sa création |
| Instance | UPDATE | InterJuridictionsExtractions.cs | 1 | directe | l'envoi : EdiINTERJCTEdiSortant.cs:119 | pose la marque lui-même |
| Instance | UPDATE | PvNonDepot.cs | 1 | porte | EdiPvNonDepotSortant.cs:57 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | RegularisationInjonctionV2.cs | 2 | porte | OPE_RETOUR.cs:176, RelanceRcs.cs:175, DiligenceRcs.cs:540 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Instance | UPDATE | SauvegardeInstanceV2.cs | 2 | porte | Instance.cs:3903 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Partie | UPDATE | EcrivainChangementJuge.cs | 1 | porte | Ordonnance.cs:202 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Partie | DELETE | EcrivainCreancesControle.cs | 1 | sans renvoi | frmCreanceControle.frm:592-660 : l'affaire s'efface, elle n'est pas enregistrée | ne repart pas |
| Partie | DELETE | EcrivainInjonctionsDePayer.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Partie | DELETE | EcrivainOrdonnancesTresor.cs | 1 | sans renvoi | frmPCTPG.frm:1192-1283 : l'affaire s'efface, elle n'est pas enregistrée | ne repart pas |
| Partie | UPDATE | EcrivainSurveillanceIp.cs | 1 | porte | OPE_TRAITEMENTS.cs:909, :952 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Partie | DELETE | EtapesInstanceV2.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Partie | UPDATE | EtapesInstanceV2.cs | 2 | porte | OPE_INSTANCE_SUMMARY.cs:110 ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Partie | UPDATE | InterJuridictionsExtractions.cs | 1 | directe | l'envoi : EdiINTERJCTInstanceEdiSortant.cs:817 renumérote les parties envoyées | ne repart pas |
| Prevention | INSERT | CreationPcV2.cs | 1 | ajout | Prevention.cs:2146-2157 | sa marque naît à 0 |
| Prevention | UPDATE | EcritureClients.cs | 1 | porte | frmClient.frm:6292-6311 ; Prevention.cs:2388 : aucun renvoi | ne repart pas |
| Prevention | UPDATE | EcrivainComptesPc.cs | 1 | porte | Client.cs:1256 ; Prevention.cs:2388 : aucun renvoi | ne repart pas |
| Prevention | UPDATE | EcrivainGestionComptesPc.cs | 1 | porte | MetierActionsGpcCp.cs:706, :738 ; Prevention.cs:2388 : aucun renvoi | ne repart pas |
| Prevention | UPDATE | EcrivainProceduresCollectives.cs | 2 | porte | Prevention.cs:2388-2397 : aucun renvoi | ne repart pas |
| ProcedureCollective | UPDATE | ChampsPcV2.cs | 1 | porte | ProcedureCollective.cs:2984 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | CreancesPcV2.cs | 1 | porte | CreanceTransitoire.cs:1069 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | INSERT | CreationPcV2.cs | 1 | ajout | ProcedureCollective.cs:2984 | part à sa création |
| ProcedureCollective | UPDATE | CreationPcV2.cs | 1 | porte | ProcedureCollective.cs:2984 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | DiffusionPcV2.cs | 1 | porte | ProcedureCollective.cs:2984 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | EcritureClients.cs | 1 | porte | frmClient.frm:6298 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | EcrivainComptabiliteGenerale.cs | 1 | porte | FrmTraitement.frm:805 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | EcrivainComptesPc.cs | 1 | porte | Client.cs:1254 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | EcrivainDemandesTresor.cs | 1 | porte | Client.cs:1254 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | EcrivainGestionComptesPc.cs | 2 | porte | MetierActionsGpcCp.cs:708, :740 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | EcrivainOrdonnancesTresor.cs | 1 | porte | PROC_ORDOTPG.cs:1213 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | EcrivainProceduresCollectives.cs | 4 | porte | ProcedureCollective.cs:2984 ; déclencheur PROCEDURE_COLLECTIVE.sql:160-171 | repart (banque de données et Infogreffe) |
| ProcedureCollective | UPDATE | InfogreffeKbis.cs | 1 | directe | l'envoi : EdiKbisXmlNiEdiSortant.cs:95-99 | pose la marque lui-même |
| Representation | DELETE | Parties.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 (les représentants de la partie) ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Representation | INSERT | Parties.cs | 1 | porte | OPE_INSTANCE_SUMMARY.cs:110 (les représentants de la partie) ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |
| Representation | UPDATE | Parties.cs | 2 | porte | OPE_INSTANCE_SUMMARY.cs:110 (les représentants de la partie) ; Instance.Sauve Instance.cs:3919-3923, déclencheur INSTANCE.sql:141-152 | l'affaire repart, et ses audiences |

## Les écritures hors de la porte dont la table est une variable

Une table en variable qui passe par la porte n'est pas listée : la porte lit la table au moment d'écrire.

| Table | Écriture | Fichier | Nombre | Passage | RIG v2 | Effet |
| --- | --- | --- | --- | --- | --- | --- |
| `{EtatMaritimeV2.Table}` | UPDATE | HypothequesMaritimes.cs | 1 | directe | état des hypothèques maritimes | hors des tables envoyées |
| `{PersonnesRcs.TableDe(c.Table)}` | UPDATE | EcritureInformationsDossier.cs | 1 | directe | la fiche d’un dossier du registre (rcs.*) | hors des tables envoyées |
| `{Sql.Q(baseV2)}` | INSERT | RetourBeta.cs | 1 | directe | retour vers RIG v2 : écrit sa base, et rend à la V3 le numéro repris | hors des tables envoyées |
| `{Table}` | INSERT | SignatureNf525V2.cs | 1 | directe | file de signature (soc.*) | hors des tables envoyées |
| `{V2(baseV2)}` | UPDATE | RetourBeta.cs | 2 | directe | retour vers RIG v2 : écrit sa base, et rend à la V3 le numéro repris | hors des tables envoyées |
| `{b}` | DELETE | DroitsRecopies.cs | 10 | directe | recopie : rôles, droits et comptes (soc.*) | hors des tables envoyées |
| `{b}` | INSERT | DroitsRecopies.cs | 6 | directe | recopie : rôles, droits et comptes (soc.*) | hors des tables envoyées |
| `{b}` | UPDATE | EcritureScannerDefaut.cs | 1 | directe | scanner du poste | hors des tables envoyées |
| `{b}` | UPDATE | PostesAgents.cs | 1 | directe | réglage du poste de l’agent | hors des tables envoyées |
| `{c.NomSql}` | DELETE | CopieTelleQuelle.cs | 1 | directe | recopie de la base RIG v2 : remplace des tables entières avant la mise en service | hors des tables envoyées |
| `{e.Table}` | DELETE | SuppressionEnCascade.cs | 1 | sans renvoi | effacement en cascade : Instance.cs:4255-4590 efface sans enregistrer, rien ne repart | ne repart pas |
| `{f.Table}` | UPDATE | AvocatsRpva.cs | 1 | directe | demandes des avocats (edi.*) | hors des tables envoyées |
| `{f.Table}` | UPDATE | InterJuridictionsProcedures.cs | 1 | directe | l'envoi lui-même : pose la marque de la procédure ou de la prévention (EdiINTERJCTEdiSortant.cs:119) | pose la marque lui-même |
| `{l.Source}` | DELETE | TenueReferences.cs | 1 | directe | valeurs des listes de codes (ref.*) ; elles repartent par la comparaison de leur libellé | hors des tables envoyées |
| `{l.Source}` | UPDATE | TenueReferences.cs | 1 | directe | valeurs des listes de codes (ref.*) ; elles repartent par la comparaison de leur libellé | hors des tables envoyées |
| `{recue}` | UPDATE | PurgeDemandes.cs | 1 | directe | purge des demandes : éditions, flux et documents (edi.*, fac.*, v2.*) | hors des tables envoyées |
| `{role.Table}` | UPDATE | PersonnesRcs.cs | 1 | directe | les rôles d’un dossier du registre (rcs.*), depuis « Informations du dossier » | hors des tables envoyées |
| `{source}` | DELETE | TenueReferences.cs | 1 | directe | valeurs des listes de codes (ref.*) ; elles repartent par la comparaison de leur libellé | hors des tables envoyées |
| `{t.NomV2Sql}` | INSERT | EcrituresRecopie.cs | 1 | directe | recopie de la base RIG v2 : la marque est recopiée avec la ligne | garde la marque de RIG v2 |
| `{t.NomV3Sql}` | INSERT | EcrituresRecopie.cs | 1 | directe | recopie de la base RIG v2 : la marque est recopiée avec la ligne | garde la marque de RIG v2 |
| `{t.NomV3Sql}` | UPDATE | RetourBeta.cs | 1 | directe | retour vers RIG v2 : écrit sa base, et rend à la V3 le numéro repris | hors des tables envoyées |
| `{t.Table}` | UPDATE | InfogreffeRetours.cs | 3 | directe | v2.VIDIGED_INDEX et v2.DEMAT_GEIDE_DDE_EDITION | hors des tables envoyées |
| `{table}` | UPDATE | ArchivageDepotsRecus.cs | 1 | directe | dépôts reçus (edi.*) | hors des tables envoyées |
| `{table}` | DELETE | DemandesRcs.cs | 1 | directe | rcs.LienDemande et rcs.DemandeObjet ; texte joué ensuite par la porte | hors des tables envoyées |
| `{table}` | INSERT | DemandesRcs.cs | 1 | directe | rcs.LienDemande et rcs.DemandeObjet ; texte joué ensuite par la porte | hors des tables envoyées |
| `{table}` | INSERT | EcrivainEcran.cs | 3 | directe | la porte elle-même (InsererAsync), qui applique la règle avant d'écrire | selon la table |
| `{table}` | UPDATE | GestesEntreprises.cs | 1 | directe | rapprochement d’entreprises (ULT_1RAPPROCHE.cls:359-577, ULT_9DISS.cls:94) : pcol.ProcedureCollective remise à envoyer par RemiseAEnvoyer.Remises ; pcol.Prevention, non | la procédure repart, la prévention non |
| `{table}` | DELETE | PurgeDemandes.cs | 1 | directe | purge des demandes : éditions, flux et documents (edi.*, fac.*, v2.*) | hors des tables envoyées |
| `{table}` | INSERT | ServiceChaines.Clotures.cs | 1 | directe | chaînes comptables (soc.*) | hors des tables envoyées |

using System.Text;
using RigV3.Reecriture;

// ============================================================
// RÉÉCRIT LE SQL CONTENU DANS LE CODE C# QUAND UNE TABLE V2 PASSE À SA TABLE V3 (lot 14 du plan-ed72ac5b, 21/12/2026).
//
//   RigV3.Reecriture --tables DILIGENCE_RCS,RELANCE_RCS   (ou --domaine rcs : toutes les tables de ce schéma dans la carte)
//       [--racine <dépôt>]      le code à réécrire ; par défaut le dépôt de l'outil
//       [--migrations <dossier>] les tables V3 et leurs types ; par défaut Base/migrations de la racine
//       [--modele-cible <tsv>]  le sort de chaque table V2 (reprise, découpage, fusion...) ; par défaut modele-v3/modele-cible.tsv de la racine
//       [--fusions]             réécrit aussi une table réunie à une autre (un nom par colonne V2) ; le filtre qui distingue ses lignes reste à ajouter à la main
//       [--ecrire]              applique ; SANS elle, mode essai : le rapport seul, aucun fichier n'est touché
//       [--rapport <fichier.md>] écrit le rapport entier ; la sortie n'en garde que le résumé (--detail : tout)
//       [--sql <dossier>]       chaque requête avant et après, pour la jouer contre une base
//
// La correspondance V2 -> V3 est celle de l'import (Serveur/Import, ModeleNeuf.Tables) : écrire d'abord la carte et la migration du domaine,
// lancer l'outil, puis finir à la main ce qu'il liste. L'ordre : essai, lecture du rapport, --ecrire, compiler.ps1, les bancs.
//
// CE QU'IL FAIT : la table et chaque colonne sous leur nom V3 ; l'alias devant la colonne quand la requête a plusieurs sources ; « AS ancien
// nom » quand le C# lit la colonne par ce nom ; OBJECT_ID, COL_LENGTH ; les appels InsererAsync, ColonnesAsync, ColonneAsync... ; VarChar ->
// NVarChar et DateTime -> DateTime2 des SqlParameter visés. Chaque requête réécrite est relue et rattachée de nouveau (AnalyseSql.Relire).
// CE QU'IL REFUSE, et liste avec le fichier, la ligne et la raison : nom construit par morceaux, SQL assemblé à l'exécution, SELECT *, champ de
// fusion [R_...], SQL de RIG v2 rangé en donnée, colonne sans correspondance, table découpée ou fusionnée, et ce qu'un changement de type
// changerait sans erreur (calcul sur une date, date convertie en texte sans style, égalité datetime / datetime2, DATALENGTH, « r.GetInt16(2) »
// sur une colonne devenue int) ; un lien dont l'import a changé la valeur (la clé V2 devenue l'Id d'une table neuve : le lot 6 en avait un).
//
// Code de sortie : 0 tout est réécrit ; 1 il reste des endroits à la main (listés) ; 3 commande mal formée.
// ============================================================

Console.OutputEncoding = Encoding.UTF8;
return LigneDeCommande.Executer(args, Console.Out);

using RigV3.Import;

// ============================================================
// L'OUTIL DE L'IMPORT A SENS UNIQUE D'UNE BASE RIG V2 DANS LE MODELE NEUF DE SA BASE V3 (lot 3 du plan plan-ed72ac5b, 21/12/2026).
// Le moteur : Serveur/Import/MoteurImport.cs ; les regles de chaque domaine : leurs fichiers (IReglesImport, Serveur/Import/ReglesImport.cs).
//
//   RigV3.Import --v2 <chaine de la base V2> --v3 <chaine de la base V3> [--domaines ref,rcs] [--controle-seul] [--refaire]
//                [--lot 10000] [--exploitation]
//       importe les domaines (tous les domaines declares sans --domaines) de la base V2 (Database=RIG_<GREFFE>, lue dans un instantane,
//       jamais ecrite) dans les tables neuves de sa base V3 (a jour des migrations : IMP-001, IMP-002 et celles des domaines) : un domaine
//       par transaction, ecrit par paquets, puis CONTROLE (lignes, sommes des montants, numeros legaux, liens, CHAQUE VALEUR de chaque colonne
//       reprise, compteurs, lignes et colonnes V2 laissees de cote : docs/reconstruction/modele-v3/regles.md § 14) ; un ecart = le domaine
//       est annule, l'import refuse. Imprime le suivi, puis le rapport : tables, ecarts, rejets. Journal : imp.Import de la base V3.
//   RigV3.Import --fichier-postal <chaine de la base MEDIA_POSTE> --v3 <chaine de la base V3> [--exploitation]
//       remplace le fichier postal du greffe (ref.CommunePostale, ref.VoiePostale : REF-112) par celui de RIG v2, en une transaction ; rien d'autre n'est importe.
//   --controle-seul   n'ecrit rien : compare la V2 et les lignes deja importees de la V3, liste les ecarts.
//   --refaire         DEMANDE EXPLICITE : un domaine deja importe dans cette base V3 l'est de nouveau (sans elle : refuse, code 2). Les
//                     domaines lies se refont ensemble ; un domaine que vise un autre, non demande, est refuse.
//   --exploitation    sans elle, les deux bases doivent etre sur CE poste (SQL Server de docker-compose.yml) : un agent qui lance l'outil
//                     d'ici n'ecrit jamais sur SQL-DEV, SQL-PROD ni un serveur de greffe, et n'y prend pas d'instantane.
// Code de sortie : 0 fini sans ecart ; 1 ecart (import refuse, rien n'est garde du domaine) ; 2 refuse avant toute ecriture (domaine deja
// importe, regle incomplete, table absente...) ; 3 commande mal formee ; 4 interrompu sur un incident (rien n'est garde du domaine en cours).
// ============================================================

return await LigneDeCommande.ExecuterAsync(args, Console.Out);

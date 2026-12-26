using RigV3.Passage;

// ============================================================
// L'OUTIL DU PASSAGE A LA V3 (lot 13 du plan, phase 2, 2026-11-21 : SOC-019, SOC-022, SOC-024, SOC-025, SOC-026).
// Mode d'emploi complet : docs/reconstruction/socle-exploitation.md, sections « Passage d'un greffe » et suivantes.
//
//   RigV3.Passage feu --commune <base commune> [--greffe <code>] [--reglages <C:\RigV3Serveur\reglages-site.json>]
//       le greffe peut-il passer ? 0 : vert ; 1 : rouge, avec la liste de tout ce qui manque. N'ecrit rien.
//       --reglages : dit aussi les echanges et traitements V3 encore eteints pour ce greffe (RigV3.Livraison echanges).
//   RigV3.Passage pieces --commune ... --greffe <code>      les pieces numerisees copiees d'avance, RIG v2 ouvert
//   RigV3.Passage passer --commune ... --greffe <code> [--passage aaaa-mm-jjThh:mm]
//       le passage d'UN greffe, a sens unique, dans l'ordre : le feu, chaines signees ouvertes (SOC-018), reglages et
//       comptes, import (Serveur/Import), compteurs legaux, parametres d'echange, gabarits, pieces numerisees, controle
//       des ecarts, base RIG v2 en archive (lecture seule) et controle rejoue sur elle, ouverture aux agents. Une etape
//       qui echoue : le greffe reste dans RIG v2, intact ; relancer la meme commande reprend.
//   RigV3.Passage rouvrir --commune ... --greffe <code>     RIG v2 restee fermee d'un passage coupe net
//   RigV3.Passage jour-j --commune ... --jour aaaa-mm-jj    le plan du jour J, greffe par greffe a son heure locale
//   RigV3.Passage repeter ... --numero <n> --rapport <f>    une repetition generale sur les copies (SOC-025)
//   RigV3.Passage tableau --dossier <passages>              le tableau de bord du jour J (SOC-024 CA06)
//   RigV3.Passage comparer --repetitions <dossier>          les regles de SOC-025 sur les rapports de repetition
//   RigV3.Passage beta demarrer|terminer|defauts ...        les criteres ecrits de la beta (SOC-022, SOC-019 CA01)
//   RigV3.Passage certification suivi ...                   une version qui touche une fonction certifiee (SOC-019 CA03)
//   RigV3.Passage formation --v2 <base V2> --greffe <code>  le nombre d'agents a former par metier (SOC-026 CA01)
// Sans --exploitation, le catalogue et l'instance du greffe doivent etre sur CE poste (SQL Server de
// docker-compose.yml) : un agent qui lance l'outil d'ici n'ecrit jamais sur SQL-DEV, SQL-PROD ni un serveur de greffe.
// Le passage se lance sous le compte de service de la partie serveur : la cle de signature des chaines du greffe
// est dans son magasin de cles (SOC-018).
// Code de sortie : 0 passe / vert / conforme ; 1 echec, le greffe est reste dans RIG v2 / feu rouge / critere manquant ; 2 refuse, rien
// touche ; 3 commande mal formee ; 4 echec ET base RIG v2 restee fermee (intervention).
// ============================================================

return await LigneDeCommande.ExecuterAsync(args, Console.Out);

// LE PREMIER CHARGEMENT DE JSDOM SE FAIT ICI, AVANT QUE VITEST NE COMPTE (22/12/2026, conv-3074).
// Vitest laisse 60 s, en dur, a chaque processus de test pour demarrer, jsdom compris. La premiere vague lit des paquets que
// personne n'a encore ouverts : l'antivirus examine chaque fichier, le disque est sollicite par tous a la fois. Poste charge, elle depassait ce delai :
// « Failed to start forks worker » sur les PREMIERS fichiers seulement, code 1 sans un seul test rate, et un envoi refuse. Ici,
// aucun delai ne court, et les processus de test trouvent ensuite des fichiers deja lus.
// Rejoue avec des paquets neufs et une limite abaissee a 10 s : sans ce fichier, 3 lancements sur 5 echouent ; avec, 0 sur 4.
import { createRequire } from 'node:module'

export default function prechauffer() {
  createRequire(import.meta.url)('jsdom')
}

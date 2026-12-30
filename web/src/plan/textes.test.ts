// LE DOSSIER OUVERT SE LIT (plan-3f307c79, lot 4, 30/12/2026) : aucun texte d'interface sous 13 px dans la visionneuse, ses panneaux et ses
// fenetres. Le papier (Kbis, pages d'un document) garde ses tailles : c'est la piece, pas l'interface.
import { expect, test } from 'vitest'
import { petitsTextesDe } from '../test/textes'

const DOSSIER = /\.rig-(?:vged|guide|infos|accordeon|editions|classeur|arbre|int|suivi|fil|chrono|tache|impression|ctx|guidee|fiches|fiche__note|bilan|recap|verrou|sceau-|detache|sortie|reste|encours|nature|tuile-nature|proc|tcw__(?:dialogue|fenetre-enveloppe))/
const PAPIER = /\.rig-(?:kbis|apercu__(?:feuille|saisie|folio|page))/
/** Les croix et les chevrons : des dessins. Leur taille est celle du signe. */
const SIGNES = /(?:replier|chevron|fleche|croix|effacer|emoji|svg)/
const vus = (feuille: string) => petitsTextesDe(feuille, [DOSSIER, /\.rig-apercu__(?:titre|message)/, /\.rig-ruban/])
  .filter((t) => !PAPIER.test(t) && !SIGNES.test(t))

test('le dossier ouvert, ses panneaux et ses fenetres : aucun texte sous 13 px', () => {
  expect(vus('wwwroot/rig-accueil.css')).toEqual([])
  expect(petitsTextesDe('wwwroot/rig-dossier.css')).toEqual([])
})

test('le ruban : aucun texte sous 13 px', () => {
  // Un bouton reduit a son icone n'a pas de texte (son nom est dans l'info-bulle) : sa taille est ecrite 0.
  expect(petitsTextesDe('wwwroot/rig-ruban.css').filter((t) => !/ : 0(?:px)?\b/.test(t))).toEqual([])
})

// TOUTE ICONE SUIT LE JEU CHOISI DANS APPARENCE (conv-3361). Des ecrans dessinaient les leurs sur place : le reglage ne les atteignait
// pas, sans la moindre erreur. Une icone se prend dans IconeMenu (`dessin`), un objet dans Objet ou Vignette. Restent traces sur place les
// SIGNES (chevron, croix, coche, plus, fleche) et les figures (anneau, sceau, courbe), comptes ici.

import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { expect, it } from 'vitest'

const src = join(__dirname, '..')
const sources = readdirSync(src, { recursive: true, encoding: 'utf8' })
  .filter((f) => /\.tsx?$/.test(f) && !/\.test\.tsx?$/.test(f) && !/^test[\\/]/.test(f))
  .map((f) => ({ nom: f.replaceAll('\\', '/'), texte: readFileSync(join(src, f), 'utf8').replace(/\/\*[\s\S]*?\*\/|^\s*\/\/.*$/gm, '') }))

/** Les <svg> traces sur place, par fichier. Un nombre qui monte : si c'est une icone, la prendre dans IconeMenu ; si c'est un signe, l'ajouter. */
const SUR_PLACE: Readonly<Record<string, number>> = {
  'accueil/IconeMenu.tsx': 1,
  'accueil/Menu.tsx': 2,
  'accueil/nouveau/contenus.tsx': 1,
  'accueil/nouveau/dessins.tsx': 2,
  'accueil/nouveau/illustrationsBarre.tsx': 1,
  'composants/BarreJarvitel.tsx': 1,
  'composants/BarreListe.tsx': 1,
  'composants/BarreRig.tsx': 1,
  'composants/ChampProbable.tsx': 2,
  'composants/ChampSuggere.tsx': 3,
  'composants/ChatJarvitel.tsx': 1,
  'composants/ExtraitNational.tsx': 1,
  'composants/ListeModerne.tsx': 7,
  'composants/MenuRecherche.tsx': 1,
  'ecrans/DemandesJarvitel.tsx': 1,
  'ecrans/EcranCommandesWeb.tsx': 3,
  'ecrans/EcranCorrespondances.tsx': 1,
  'ecrans/EcranParametres.tsx': 3,
  'ecrans/carnet/Ciel.tsx': 1,
  'ecrans/commandesWeb/FaceAFace.tsx': 2,
  'ecrans/commandesWeb/Illustrations.tsx': 2,
  'ecrans/formes/commun.tsx': 1,
  'plan/AideClavier.tsx': 1,
  'plan/Apercu.tsx': 1,
  'plan/Editions.tsx': 5,
  'plan/Etapes.tsx': 1,
  'plan/Onglets.tsx': 1,
  'plan/Procedure.tsx': 1,
  'plan/Ruban.tsx': 2,
  'plan/ScellementCire.tsx': 2,
  'plan/Suivi.tsx': 2,
  'plan/ToutesActions.tsx': 1,
  'plan/Visionneuse.tsx': 6,
  'plan/enveloppes/Enveloppes.tsx': 1,
}

it('aucun ecran ne dessine une icone sur place', () => {
  const trouves = Object.fromEntries(sources.map(({ nom, texte }) => [nom, texte.match(/<svg[\s>]/g)?.length ?? 0] as const).filter(([, n]) => n > 0))
  expect(trouves).toEqual(SUR_PLACE)
})

it('aucun ecran ne pose un emoji ou un pictogramme de police', () => {
  const signes = /[✓✕★☆⛶]/gu
  const trouves = sources.flatMap(({ nom, texte }) => (texte.replace(signes, '').match(/[\u{1F300}-\u{1FAFF}\u{2600}-\u{27BF}]|&#12[78]\d{3};|\\u\{1F/gu) ?? []).map((e) => `${nom} : ${e}`))
  expect(trouves).toEqual([])
})

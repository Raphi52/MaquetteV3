// POSER LA CHARTE DES TABLEAUX VIVANTS dans wwwroot/rig-charte.css (conv-2681) : npm run charte
//
// Les couleurs viennent des palettes (src/accueil/nouveau/habits.ts), le calcul de src/accueil/nouveau/charte.ts. Affiche
// aussi le fond de page de chaque thème : AccueilEtat.cs (ThemesRig) le répète pour la fenêtre Windows, CharteCheck le vérifie.
// Pose aussi les panneaux pleins (selon le thème, clairs, sombres) de chaque thème dans wwwroot/rig-panneaux.css (plan-206476cf, 19/12/2026).

import { readFileSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { createServer } from 'vite'

const racine = fileURLToPath(new URL('..', import.meta.url))
const feuille = (nom) => fileURLToPath(new URL(`../../wwwroot/${nom}`, import.meta.url))

/** Remplace, dans une feuille, ce qui va d'un repère à l'autre (repères compris) : ses fins de ligne sont gardées. */
function poser(nom, debut, fin, section) {
  const avant = readFileSync(feuille(nom), 'utf8'), saut = avant.includes('\r\n') ? '\r\n' : '\n', i = avant.indexOf(debut), j = avant.indexOf(fin)
  if (i < 0 || j < i) throw new Error(`${nom} n'a plus ses repères « ${debut} » et « ${fin} »`)
  writeFileSync(feuille(nom), avant.slice(0, i) + section.replaceAll('\n', saut) + avant.slice(j + fin.length))
}

const serveur = await createServer({ root: racine, logLevel: 'error', optimizeDeps: { noDiscovery: true }, cacheDir: 'node_modules/.vite-charte', server: { middlewareMode: true, hmr: false } })
try {
  const { DEBUT, FIN, PANNEAUX_DEBUT, PANNEAUX_FIN, TABLEAUX, fondDePage, section, sectionPanneaux } = await serveur.ssrLoadModule('/src/accueil/nouveau/charte.ts')
  const { PALETTES } = await serveur.ssrLoadModule('/src/accueil/nouveau/habits.ts')
  poser('rig-charte.css', DEBUT, FIN, section())
  poser('rig-panneaux.css', PANNEAUX_DEBUT, PANNEAUX_FIN, sectionPanneaux())
  for (const theme of TABLEAUX) console.log(theme, fondDePage(PALETTES[theme]))
} finally {
  await serveur.close()
}

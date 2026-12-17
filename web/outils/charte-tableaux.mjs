// POSER LA CHARTE DES TABLEAUX VIVANTS dans wwwroot/rig-charte.css (conv-2681) : npm run charte
//
// Les couleurs viennent des palettes (src/accueil/nouveau/habits.ts), le calcul de src/accueil/nouveau/charte.ts. Affiche
// aussi le fond de page de chaque thème : AccueilEtat.cs (ThemesRig) le répète pour la fenêtre Windows, CharteCheck le vérifie.

import { readFileSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { createServer } from 'vite'

const racine = fileURLToPath(new URL('..', import.meta.url)), feuille = fileURLToPath(new URL('../../wwwroot/rig-charte.css', import.meta.url))
const serveur = await createServer({ root: racine, logLevel: 'error', optimizeDeps: { noDiscovery: true }, cacheDir: 'node_modules/.vite-charte', server: { middlewareMode: true, hmr: false } })
try {
  const { DEBUT, FIN, TABLEAUX, fondDePage, section } = await serveur.ssrLoadModule('/src/accueil/nouveau/charte.ts')
  const { PALETTES } = await serveur.ssrLoadModule('/src/accueil/nouveau/habits.ts')
  const avant = readFileSync(feuille, 'utf8'), fin = avant.includes('\r\n') ? '\r\n' : '\n', i = avant.indexOf(DEBUT), j = avant.indexOf(FIN)
  if (i < 0 || j < i) throw new Error(`rig-charte.css n'a plus ses repères « ${DEBUT} » et « ${FIN} »`)
  writeFileSync(feuille, avant.slice(0, i) + section().replaceAll('\n', fin) + avant.slice(j + FIN.length))
  for (const theme of TABLEAUX) console.log(theme, fondDePage(PALETTES[theme]))
} finally {
  await serveur.close()
}

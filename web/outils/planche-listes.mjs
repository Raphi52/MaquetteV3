// VOIR TOUTES LES VUES A LISTE DE L'APPLICATION (conv-2696) : chaque ecran ouvert dans la vraie application, photographie et controle.
//
//   node outils/planche-listes.mjs --bureau chat-conv-N --autowin D:/AutoWinOS [--port 5296] [--seul PROC_MDIL,PROC_DEMANDE]
//                                  [--part 1/4] [--theme sombre] [--ecrire "en c"] [--fiche] [--partout] [--sans-photo] [--sortie <dossier>]
//
// Il sert la page (Vite) sur ce port, avec un petit correspondant dedans : lance l'application sur un bureau cache avec
// RIGV3_VITE=http://127.0.0.1:5296/ (CLAUDE.md, « Lancer l'application pour la voir »), avant ou apres lui. WebView2 159 n'ouvre plus le
// port de debogage : c'est le serveur de page qui porte les questions et les reponses, et hdesk-observe.ps1 (Autowin) qui photographie.
// Les codes viennent du menu (Pont/EcransGeneres) et de l'aiguillage des ecrans faits main ; --fiche clique aussi la premiere ligne et
// photographie sa fiche a droite. Controle : une liste ou une barre sur chaque ecran (sauf SANS_LISTE), une barre par liste, rien qui sorte de la fenetre, des lignes sur un seul
// etage, un nom lisible, aucun filtre propose deux fois, la fiche dans la fenetre. --partout photographie aussi les ecrans sans liste ;
// --ecrire tape ce texte dans la barre avant la photo. Fenetre etroite : WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--force-device-scale-factor=1.6.
// --part 1/4 ne joue qu'un quart des ecrans : quatre bancs, quatre ports et quatre bureaux, sans photo, tiennent en une minute. Codes : 0 tout passe, 1 un defaut (liste a la fin), 2 usage ou application absente.

import { execFile } from 'node:child_process'
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createServer } from 'vite'

const args = process.argv.slice(2), opt = (nom, defaut) => { const i = args.indexOf(`--${nom}`); return i < 0 ? defaut : args[i + 1] }
const port = Number(opt('port', 5296)), sortie = opt('sortie', join(tmpdir(), 'planche-listes')), theme = opt('theme', ''), avecFiche = args.includes('--fiche')
const [part, parts] = opt('part', '1/1').split('/').map(Number)
const bureau = opt('bureau', ''), autowin = opt('autowin', '')
if (!port || !bureau || !autowin) { console.error("Usage : voir l'en-tete de outils/planche-listes.mjs"); process.exit(2) }

const racine = fileURLToPath(new URL('../..', import.meta.url)), generes = join(racine, 'Pont/EcransGeneres')
const codesDe = (texte, motif) => [...texte.matchAll(motif)].map((m) => m[1] ?? m[2])
const codes = opt('seul', '') ? opt('seul', '').split(',') : [...new Set([
  ...codesDe(readFileSync(join(racine, 'web/src/plan/Aiguillage.tsx'), 'utf8'), /case '(PROC_\w+)'/g),
  ...readdirSync(generes).filter((f) => f.endsWith('.cs')).flatMap((f) => codesDe(readFileSync(join(generes, f), 'utf8'), /new(?:\s+DescripteurEcran)?\(\s*"(PROC_\w+)"|Code = "(PROC_\w+)"/g)),
])].filter(Boolean)

// Le correspondant : un module servi dans la page, qui joue le code demande et renvoie ce qu'il rend.
const CORRESPONDANT = `
  import.meta.hot.on('planche:jouer', async ({ n }) => {
    let rendu
    try { rendu = { valeur: await (await import('/@planche-code-' + n + '.js')).default } } catch (e) { rendu = { erreur: String(e?.stack ?? e) } }
    import.meta.hot.send('planche:rendu', { n, ...rendu })
  })
  addEventListener('error', (e) => import.meta.hot.send('planche:erreur', String(e.message)))
  addEventListener('unhandledrejection', (e) => import.meta.hot.send('planche:erreur', String(e.reason)))
  import.meta.hot.send('planche:la', {})`
let numero = 0
const codesJoues = new Map(), attentes = new Map(), erreurs = []
// Les ecrans qui n'ont, a raison, ni liste ni barre ; tout autre releve vide est un defaut, jamais un ecran « sans liste » passe au vert.
const SANS_LISTE = ['PROC_PARAMETRES', 'PROC_PREMIERS_PAS', 'PROC_VISIBILITE_RECHERCHE', 'PROC_FICHES_CONFLIT']
const serveur = await createServer({
  root: join(racine, 'web'), logLevel: 'error', server: { port, strictPort: true, host: '127.0.0.1' },
  plugins: [{
    name: 'planche-listes',
    resolveId: (id) => (id.startsWith('/@planche') ? id : undefined),
    load: (id) => (id === '/@planche.js' ? CORRESPONDANT : id.startsWith('/@planche-code-') ? `export default (async () => (${codesJoues.get(Number(/\d+/.exec(id)[0]))}))()` : undefined),
    transformIndexHtml: () => [{ tag: 'script', attrs: { type: 'module', src: '/@planche.js' }, injectTo: 'body' }],
  }],
})
// La page rechargee (Vite prepare ses dependances au premier lancement) a perdu les questions en cours : elles lui sont reposees.
const la = new Promise((ok) => serveur.ws.on('planche:la', () => { ok(); for (const n of attentes.keys()) serveur.ws.send('planche:jouer', { n }) }))
serveur.ws.on('planche:erreur', (e) => erreurs.push(e))
serveur.ws.on('planche:rendu', (r) => { attentes.get(r.n)?.(r); attentes.delete(r.n); codesJoues.delete(r.n) })
await serveur.listen()
const finir = async (code) => { await serveur.close(); process.exit(code) }
if (await Promise.race([la.then(() => false), new Promise((ok) => setTimeout(() => ok(true), 30000))])) {
  console.error(`L'application n'a pas charge la page servie sur http://127.0.0.1:${port}/`); await finir(2)
}
const jouer = async (code) => {
  const n = ++numero
  codesJoues.set(n, code)
  const r = await new Promise((ok) => { attentes.set(n, ok); serveur.ws.send('planche:jouer', { n }) })
  if (r.erreur) throw new Error(r.erreur)
  return r.valeur
}
const pause = (ms) => new Promise((ok) => setTimeout(ok, ms))
const photo = (nom) => args.includes('--sans-photo') ? Promise.resolve() : new Promise((ok) => execFile('powershell', ['-NoProfile', '-File', join(autowin, 'scripts/hdesk-observe.ps1'), '-InstanceId', bureau,
  '-Output', join(sortie, `${nom}.png`)], { windowsHide: true }, (e) => { if (e) erreurs.push(`photo : ${e.message.split('\n')[0]}`); ok() }))
// Le geste « plan » de la page (web/src/pont.ts, rappel) : un numero d'appel que la page n'attend pas, sa reponse est ignoree.
const plan = (nom, valeur) => jouer(`chrome.webview.postMessage({appel:${9e6 + ++numero},nom:'Racine.Rappeler',args:['plan',${JSON.stringify({ nom, valeur })}]})`)

/** Ce que montre l'ecran ouvert : ses listes, leurs barres, et ce qui cloche. */
const RELEVE = `(() => {
  const vu = (e) => e.checkVisibility() && e.getBoundingClientRect().width > 0, tous = (s, d = document) => [...d.querySelectorAll(s)].filter(vu)
  // L'ecran qu'on quitte reste montre le temps que le suivant s'ouvre : il ne compte pas (QUITTER).
  if (tous('[data-planche-quitte]').length) return { listes: 0, barres: 0, lignes: 0, puces: 0, fiche: 0, defauts: [], quitte: true }
  const listes = tous('.rig-lm').filter((l) => tous('.rig-lm-table', l).length > 0), defauts = []
  const deborde = (e, nom) => { const r = e.getBoundingClientRect(); if (r.right > innerWidth + 1 || r.left < -1) defauts.push(nom + ' sort de la fenetre (' + Math.round(r.left) + ' a ' + Math.round(r.right) + ')') }
  for (const l of listes) {
    const barre = l.querySelector('.rig-lm-tete'), champ = barre?.querySelector('input')
    if (!barre && !l.closest('.rig-tcw')) defauts.push('liste sans barre')
    if (barre) { deborde(barre, 'barre'); if (barre.getBoundingClientRect().height > 100) defauts.push('barre haute de ' + Math.round(barre.getBoundingClientRect().height)) }
    if (champ && champ.getBoundingClientRect().width < 140) defauts.push('champ etroit : ' + Math.round(champ.getBoundingClientRect().width))
    for (const c of tous('.rig-table-cadre', l)) if (c.scrollWidth > c.clientWidth + 2 && !c.querySelector('.rig-eg-colonnes, .rig-eg-grille')) defauts.push('tableau plus large que son cadre de ' + (c.scrollWidth - c.clientWidth))
    const lignes = tous('.rig-lm-table tbody tr', l).filter((t) => !t.matches('.rig-lm-detail, .rig-eg-detail, .rig-eg-ligne-erreur, .rig-eg-ligne--edition') && !t.querySelector('.rig-table__vide, input:not([type=checkbox]), select'))
    const hautes = lignes.filter((t) => t.getBoundingClientRect().height > 38)
    // La fiche des correspondances de touches se lit : ses explications vont a la ligne.
    if (hautes.length && !l.querySelector('.rig-fiche-touches')) defauts.push(hautes.length + ' ligne(s) sur plus d un etage (' + Math.round(hautes[0].getBoundingClientRect().height) + ' px)')
    const puces = tous(':is(.rig-lm-vue, .rig-lm-part) > .rig-lm-vue__nom, .rig-lm-carte__titre', l).filter((p) => !p.parentElement.textContent.includes('€')).map((p) => p.textContent.trim().toLowerCase())
    const redits = puces.filter((p, i) => puces.indexOf(p) < i)
    if (redits.length) defauts.push('puce en double : ' + redits.join(', '))
    const noms = lignes.map((t) => t.querySelector('.rig-lm-identite__nom')).filter((n) => n && n.clientWidth < 60 && n.scrollWidth > n.clientWidth + 1)
    if (noms.length) defauts.push(noms.length + ' nom(s) illisible(s) (' + noms[0].clientWidth + ' px)')
    const serres = lignes.map((t) => t.querySelector('.rig-lm-identite__nom')).filter((n) => n && n.scrollWidth > n.clientWidth + 1 && (n.nextElementSibling?.clientWidth ?? 0) > 90)
    if (serres.length) defauts.push(serres.length + ' nom(s) coupe(s) alors que le texte gris a de la place (' + serres[0].textContent + ')')
  }
  for (const f of tous('.rig-lm-fiche')) { deborde(f, 'fiche'); const r = f.getBoundingClientRect(); if (r.height < 160 || r.bottom > innerHeight + 1) defauts.push('fiche haute de ' + Math.round(r.height) + ', bas a ' + Math.round(r.bottom)) }
  return { listes: listes.length, barres: tous('.rig-lm-tete').length, lignes: tous('.rig-lm-table tbody tr').length, puces: tous('.rig-lm-suggestions :is(.rig-lm-vue, .rig-lm-part, .rig-lm-carte)').length, fiche: tous('.rig-lm-fiche').length, defauts }
})()`
const QUITTER = `[...document.querySelectorAll('.rig-proc__corps, .rig-tcw, .rig-rp')].filter((e) => e.checkVisibility()).forEach((e) => e.setAttribute('data-planche-quitte', ''))`
const OUVRIR_FICHE = `(() => {
  const vu = (e) => e.checkVisibility(), forme = [...document.querySelectorAll('.rig-eg')].find(vu)?.dataset.forme
  const chevron = [...document.querySelectorAll('.rig-lm-table tbody tr > td:is(.rig-lm-cellule-chevron) button')].find(vu)
  if (chevron && !forme) { chevron.click(); return true }
  const ligne = [...document.querySelectorAll('[data-forme="Fiche"] tr.rig-eg-ligne--ouvrable, [data-forme="Consultation"] tr.rig-eg-ligne--ouvrable, [aria-label="Acteurs"] tbody tr')].find(vu)
  ligne?.click(); return !!ligne
})()`

const ECRIRE = `(() => {
  const champ = [...document.querySelectorAll('.rig-lm-tete input')].find((e) => e.checkVisibility())
  if (!champ) return false
  champ.focus()
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(champ, ${JSON.stringify(opt('ecrire', ''))})
  champ.dispatchEvent(new Event('input', { bubbles: true })); return true
})()`

mkdirSync(sortie, { recursive: true })
// L'application est la quand son accueil est monte (web/src/racine.tsx), pas quand sa page repond : sur un poste charge, « Chargement... » reste
// une minute, et chaque ecran se lirait vide.
let montee = false
for (let i = 0; i < 240 && !montee; i++) { montee = await jouer(`!!document.querySelector('#app [data-ile]')?.innerText.trim()`); if (!montee) await pause(500) }
if (!montee) { console.error("L'application est restee sur « Chargement... » pendant deux minutes."); await finir(2) }
await pause(2500)
// Les onglets qu'un passage interrompu a laisses au compte d'essai : fermer l'ecran controle activerait le suivant, deja ouvert.
for (let i = 0; i < 300 && await jouer(`(() => { const f = document.querySelector('[data-rig-onglet] .rig-vonglet__fermer'); f?.click(); return !!f })()`); i++) await pause(150)
const bilan = []
for (const code of codes.filter((_, i) => i % parts === part - 1)) {
  erreurs.length = 0
  await jouer(QUITTER)
  await plan('ouvrirCode', code)
  // L'ecran est la quand son onglet est actif (sur un poste charge, l'application met des secondes a l'ouvrir) et ses lignes lues : plus de
  // « Lecture… », et un releve stable. Sans barre ni liste, il n'est peut-etre pas encore charge (Commandes web, Fiche client) : le releve
  // vide n'est cru qu'au bout de trois secondes d'onglet ouvert.
  let releve = null, avant = '', ouvert = false
  for (let i = 0; i < 150 && !ouvert; i++) { ouvert = await jouer(`!!document.querySelector('[data-rig-onglet="${code}"].rig-vonglet--actif')`); if (!ouvert) await pause(110) }
  for (let i = 0; i < 150; i++) {
    await pause(110)
    releve = await jouer(RELEVE)
    const vu = JSON.stringify(releve) + await jouer(`String(/Lecture des lignes/.test(document.body.innerText))`)
    if (!releve.quitte && i > (releve.listes + releve.barres > 0 ? 2 : 22) && vu === avant && !vu.endsWith('true')) break
    avant = vu
  }
  if (releve.quitte || !ouvert) releve.defauts.push("l'ecran ne s'est pas ouvert")
  else if (!releve.listes && !releve.barres && !SANS_LISTE.includes(code)) releve.defauts.push('ni liste ni barre')
  if (theme) await jouer(`document.querySelectorAll('[data-rig-theme]').forEach((e) => e.setAttribute('data-rig-theme', ${JSON.stringify(theme)}))`)
  if (releve.listes > 0 || releve.barres > 0 || args.includes('--partout')) {
    if (opt('ecrire', '')) await jouer(ECRIRE)
    if (!args.includes('--sans-photo')) await pause(opt('ecrire', '') ? 900 : 250)
    await photo(code)
    if (avecFiche && await jouer(OUVRIR_FICHE)) {
      await pause(args.includes('--sans-photo') ? 450 : 1100)
      const apres = await jouer(RELEVE)
      if (apres.fiche !== 1) apres.defauts.push(`${apres.fiche} fiche(s) apres le clic`)
      releve = { ...apres, defauts: [...new Set([...releve.defauts, ...apres.defauts])] }
      await photo(`${code}-fiche`)
    }
  }
  if (erreurs.length) releve.defauts.push(...erreurs.map((e) => `erreur : ${e}`))
  bilan.push({ code, ...releve })
  console.log(code.padEnd(26), `listes ${releve.listes} barres ${releve.barres} lignes ${String(releve.lignes).padStart(3)} puces ${releve.puces}${releve.fiche ? ' fiche' : ''}`, releve.defauts.length ? `<< ${releve.defauts.join(' | ')}` : '')
  await jouer(`(() => { const o = [...document.querySelectorAll('[class*="onglet"][class*="actif"] [aria-label^="Fermer"], [class*="onglet"][class*="actif"] button[title^="Fermer"]')].at(-1); o?.click() })()`)
}
writeFileSync(join(sortie, `bilan-${part}.json`), JSON.stringify(bilan, null, 1))
const fautifs = bilan.filter((b) => b.defauts.length)
console.log(`${bilan.length} ecrans, ${bilan.filter((b) => b.listes).length} avec une liste, ${fautifs.length} avec un defaut. Images : ${sortie}`)
await finir(fautifs.length ? 1 : 0)

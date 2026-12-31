// VOIR LES FONDS DE L'ACCUEIL, tous les thèmes d'un coup, et refaire leurs vignettes (conv-2681).
//
//   node outils/planche-fonds.mjs [--themes sakura,laque] [--accueil] [--reglages] [--taille 1920x1080]
//                                 [--souris .5,-.3] [--clic .5,.5] [--attente 900] [--sortie <dossier>]
//                                 [--sans-carte]   comme une session RDS : une image fixe, calculée par le processeur
//                                 [--vue <json>]   la vue de l'application (tests/NouvelAccueilCheck --vue <json>)
//                                 [--gestes <json>] joue des gestes à la vraie souris dans le vrai accueil, et les vérifie
//                                 [--page planche-courriers.html] une autre page : ce VRAI écran, dans chaque thème
//                                 [--icones relief] [--panneaux verre]   le jeu d'icônes et la matière des panneaux
//                                 [--textes 200] [--dessins 50]   la taille des textes et celle des icônes, en pour cent
//                                 [--serveur http://127.0.0.1:5080 --compte <agent>] les vraies données : /socle y est relayé
//
// --page : la page dit elle-même quand elle est prête (window.prete = true). L'écran des courriers, sur les vraies lettres du greffe :
//   npm run fonds -- --page planche-courriers.html --themes orange,abysses --icones relief --taille 1500x900
//                    --serveur http://127.0.0.1:5080 --compte ADMINISTRATEUR --gestes outils/gestes-courriers.json
//
// --gestes : une liste d'étapes, jouées dans l'ordre sur chaque thème (--accueil est implicite).
//   {"clic": "sélecteur"}  {"survol": "sélecteur"}  {"touche": "Escape", "avec": "Alt Shift"}  {"texte": "à taper"}  {"pause": 400}
//   {"glisser": "sélecteur", "de": [.5, .1], "dans": "sélecteur", "x": .33, "y": -.2, "tenir": true}   de : où le prendre, en part
//          de l'élément ; x, y : le trajet, en part de l'élément « dans » ; tenir : le bouton reste enfoncé (pour l'image)
//   {"attendre": "expression JavaScript"}   jusqu'à ce qu'elle soit vraie, vingt secondes au plus (une réponse du serveur)
//   {"lacher": true}   {"image": "nom"}   {"exige": "expression JavaScript vraie dans la page", "quoi": "ce qu'elle prouve"}
//   node outils/planche-fonds.mjs --vignettes        refait wwwroot/rig-fonds-accueil.webp (panneau des réglages)
//
// Monte la VRAIE page (Vite, composants de src/) dans un Chrome invisible : seul le fond, ou le vrai accueil avec
// --accueil. Une image par thème dans --sortie (par défaut le dossier temporaire). Les vignettes suivent l'ordre de
// FONDS (src/accueil/fond/themes.ts) : un thème ajouté, retiré ou déplacé les refait, themes.test.ts le réclame.
// Code de sortie : 0 tout est dessiné, 1 un fond manque ou une erreur est dans la console, 2 usage.

import { spawn } from 'node:child_process'
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createServer } from 'vite'

const VIGNETTE = { large: 360, haut: 230 }
const args = process.argv.slice(2), a = (nom) => args.includes(`--${nom}`)
const opt = (nom, defaut) => { const i = args.indexOf(`--${nom}`); return i < 0 ? defaut : args[i + 1] }
const couple = (nom) => opt(nom, '').split(',').map(Number)
const [large, haut] = a('vignettes') ? [VIGNETTE.large * 2, VIGNETTE.haut * 2] : opt('taille', '1920x1080').split('x').map(Number)
const gestes = a('gestes') ? JSON.parse(readFileSync(opt('gestes'), 'utf8')) : [], page = opt('page', 'planche-fonds.html')
const accueil = page === 'planche-fonds.html' && (a('accueil') || a('vue') || gestes.length > 0)
const sortie = opt('sortie', join(tmpdir(), 'planche-fonds')), attente = Number(opt('attente', '900'))
const chrome = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'].find(existsSync)
// De grands textes agrandissent la page entiere : le meme calcul que Pont/PageWeb.cs (Agrandissement).
const zoom = Math.max(1, Math.min(Number(opt('textes', 100)) / 120, large / 1000, haut / 600)), pageLarge = Math.round(large / zoom), pageHaut = Math.round(haut / zoom)
if (!chrome || !large || !haut || !attente) { console.error('Usage : voir l\'en-tête de outils/planche-fonds.mjs (Chrome est nécessaire)'); process.exit(2) }

const racine = fileURLToPath(new URL('..', import.meta.url)), pause = (ms) => new Promise((ok) => setTimeout(ok, ms))
const serveur = await createServer({
  // Son propre cache : celui du serveur de dev (dev.ps1) ne doit pas changer sous une fenêtre ouverte.
  root: racine, configFile: join(racine, 'vite.config.ts'), cacheDir: join(racine, 'node_modules/.vite-planche'), logLevel: 'silent',
  server: { port: 0, strictPort: false, hmr: false, ...(a('serveur') ? { proxy: { '/socle': { target: opt('serveur'), headers: { 'X-RigV3-Compte': opt('compte', '') } } } } : {}) },
  plugins: a('vue') ? [{ name: 'vue-reelle', configureServer: (s) => { s.middlewares.use('/vue-reelle.json', (_, reponse) => { reponse.setHeader('Content-Type', 'application/json'); reponse.end(readFileSync(resolve(opt('vue')))) }) } }] : [],
  // Annoncés d'avance : découverts en route, ils feraient recharger une page que rien ne recharge ici.
  optimizeDeps: { include: ['react', 'react-dom', 'react-dom/client', 'react/jsx-runtime', 'react/jsx-dev-runtime', 'three'] },
})
await serveur.listen()
const { FONDS } = await serveur.ssrLoadModule('/src/accueil/fond/themes.ts')
const themes = opt('themes', '') ? opt('themes', '').split(',') : Object.keys(FONDS)
const base = `http://127.0.0.1:${serveur.httpServer.address().port}/outils/${page}`

const profil = mkdtempSync(join(tmpdir(), 'planche-fonds-'))
const navigateur = spawn(chrome, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profil}`, '--no-first-run', '--hide-scrollbars', ...(a('sans-carte') ? ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] : ['--enable-gpu', '--use-angle=d3d11']), 'about:blank'], { stdio: 'ignore', windowsHide: true })
let fautes = 0
try {
  const temoin = join(profil, 'DevToolsActivePort')
  for (let i = 0; !existsSync(temoin) && i < 200; i++) await pause(100)
  const port = readFileSync(temoin, 'utf8').split('\n')[0]
  const cible = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find((c) => c.type === 'page')
  const fil = new WebSocket(cible.webSocketDebuggerUrl), attendues = new Map()
  let numero = 0, plaintes = []
  await new Promise((ok, non) => { fil.onopen = ok; fil.onerror = non })
  fil.onmessage = ({ data }) => {
    const m = JSON.parse(data)
    if (m.id) { attendues.get(m.id)?.(m); attendues.delete(m.id) }
    else if (m.method === 'Runtime.exceptionThrown') plaintes.push(m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text)
    else if (m.method === 'Log.entryAdded' && m.params.entry.level === 'error' && !/favicon/.test(m.params.entry.url ?? '')) plaintes.push(`${m.params.entry.text} ${m.params.entry.url ?? ''}`)
    else if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') plaintes.push(m.params.args.map((x) => x.value ?? x.description).join(' '))
  }
  const dire = (method, params = {}) => new Promise((ok, non) => {
    attendues.set(++numero, (m) => (m.error ? non(new Error(`${method} : ${m.error.message}`)) : ok(m.result)))
    fil.send(JSON.stringify({ id: numero, method, params }))
  })
  const lire = async (expression) => (await dire('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true })).result.value
  await dire('Runtime.enable'); await dire('Log.enable'); await dire('Page.enable')
  await dire('Emulation.setDeviceMetricsOverride', { width: pageLarge, height: pageHaut, deviceScaleFactor: zoom, mobile: false })
  mkdirSync(sortie, { recursive: true })
  const photographier = async (nom) => { const { data } = await dire('Page.captureScreenshot', { format: 'png' }); writeFileSync(join(sortie, `${nom}.png`), Buffer.from(data, 'base64')) }

  let main = { x: 0, y: 0 }
  const souris = (type, plus = {}) => dire('Input.dispatchMouseEvent', { type, ...main, ...plus })
  const versElement = async (selecteur, [px, py] = [.5, .5]) => {
    const r = await lire(`(e=>{if(!e)return null;e.scrollIntoView({block:'nearest'});const r=e.getBoundingClientRect();return{x:r.left+r.width*${px},y:r.top+r.height*${py}}})(document.querySelector(${JSON.stringify(selecteur)}))`)
    if (!r) throw new Error(`introuvable : ${selecteur}`)
    main = r
    await souris('mouseMoved')
  }
  const TOUCHES = { Alt: 1, Control: 2, Shift: 8 }
  const jouer = async (g, theme) => {
    if (g.clic) { await versElement(g.clic, g.de); await souris('mousePressed', { button: 'left', clickCount: 1 }); await souris('mouseReleased', { button: 'left', clickCount: 1 }) }
    if (g.survol) await versElement(g.survol, g.de)
    if (g.glisser) {
      await versElement(g.glisser, g.de)
      await souris('mousePressed', { button: 'left', buttons: 1, clickCount: 1 })
      const depart = { ...main }, [l, h] = await lire(`(e=>[e.clientWidth,e.clientHeight])(document.querySelector(${JSON.stringify(g.dans)}))`)
      for (let i = 1; i <= 16; i++) { main = { x: depart.x + (g.x ?? 0) * l * i / 16, y: depart.y + (g.y ?? 0) * h * i / 16 }; await souris('mouseMoved', { button: 'left', buttons: 1 }); await pause(12) }
    }
    if (g.lacher || (g.glisser && !g.tenir)) await souris('mouseReleased', { button: 'left', clickCount: 1 })
    if (g.touche) for (const type of ['keyDown', 'keyUp']) await dire('Input.dispatchKeyEvent', { type, key: g.touche, code: g.touche, modifiers: (g.avec ?? '').split(' ').reduce((s, t) => s + (TOUCHES[t] ?? 0), 0) })
    if (g.texte) await dire('Input.insertText', { text: g.texte })
    if (g.attendre) for (let i = 0; i < 200 && !await lire(`Boolean(${g.attendre})`); i++) await pause(100)
    await pause(g.pause ?? 120)
    if (g.image) await photographier(`${theme}-${g.image}`)
    if (g.exige) { const vrai = await lire(`Boolean(${g.exige})`); console.log(`${vrai ? 'ok   ' : 'ECHEC'}   ${theme} : ${g.quoi ?? g.exige}`); if (!vrai) plaintes.push(`geste refusé : ${g.quoi ?? g.exige} (vaut ${JSON.stringify(await lire(String(g.vaut ?? g.exige)))})`) }
  }

  const images = []
  for (const theme of themes) {
    plaintes = []
    await dire('Page.navigate', { url: `${base}?theme=${theme}${accueil ? '&accueil' : ''}${a('reglages') ? '&accueil&reglages' : ''}${a('vue') ? '&vue=/vue-reelle.json' : ''}${['icones', 'panneaux', 'textes', 'dessins'].map((nom) => (a(nom) ? `&${nom}=${opt(nom)}` : '')).join('')}` })
    let pret = false
    // Une minute et demie : le premier theme attend aussi que Vite traduise tous les composants.
    for (let i = 0; !pret && !plaintes.length && i < 900; i++) { await pause(100); pret = await lire(`!!(window.prete ?? document.querySelector('.rig-fond-theme--pret'))`) }
    if (!pret && !plaintes.length) plaintes.push(await lire(`location.href+' : '+document.readyState+' '+document.getElementById('app')?.innerHTML.slice(0,200)+' WebGL2 '+typeof WebGL2RenderingContext`))
    const [x, y] = couple('souris'), [cx, cy] = couple('clic')
    if (y !== undefined) await dire('Input.dispatchMouseEvent', { type: 'mouseMoved', x: (x + 1) / 2 * pageLarge, y: (1 - y) / 2 * pageHaut })
    await pause(attente)
    if (cy !== undefined) {
      for (const type of ['mousePressed', 'mouseReleased']) await dire('Input.dispatchMouseEvent', { type, x: cx * pageLarge, y: cy * pageHaut, button: 'left', clickCount: 1 })
      await pause(900)
    }
    if (pret) for (const g of gestes) await jouer(g, theme).catch((e) => plaintes.push(`${JSON.stringify(g)} : ${e.message}`))
    const { data } = await dire('Page.captureScreenshot', { format: 'png' })
    // La taille de la toile dit si la carte graphique tient : scene.ts la divise quand une image coûte trop cher.
    const mouvement = await lire(`(t=>t?t.dataset.mouvement+' '+t.width+'x'+t.height:'')(document.querySelector('.rig-fond-theme'))`)
    if (!a('vignettes')) writeFileSync(join(sortie, `${theme}.png`), Buffer.from(data, 'base64'))
    images.push(data)
    if (!pret || plaintes.length) fautes++
    console.log(`${pret && !plaintes.length ? 'ok   ' : 'ECHEC'} ${theme} ${mouvement ?? ''} ${plaintes.join(' | ').slice(0, 900)}`)
  }

  if (a('vignettes') && !fautes) {
    await lire(`window.feuille=Object.assign(document.createElement('canvas'),{width:${VIGNETTE.large},height:${VIGNETTE.haut * images.length}}),0`)
    for (const [i, data] of images.entries()) {
      await lire(`(async()=>{const m=new Image();m.src='data:image/png;base64,${data}';await m.decode();const c=feuille.getContext('2d');c.imageSmoothingQuality='high';c.drawImage(m,0,${i * VIGNETTE.haut},${VIGNETTE.large},${VIGNETTE.haut});return 0})()`)
    }
    const webp = await lire(`feuille.toDataURL('image/webp',.86).split(',')[1]`)
    writeFileSync(join(racine, '../wwwroot/rig-fonds-accueil.webp'), Buffer.from(webp, 'base64'))
  }
  console.log(a('vignettes') ? 'wwwroot/rig-fonds-accueil.webp' : sortie)
  await dire('Browser.close').catch(() => undefined)
} finally {
  navigateur.kill()
  await serveur.close()
  await pause(300)
  try { rmSync(profil, { recursive: true, force: true, maxRetries: 5 }) } catch { /* Chrome n'a pas encore tout lâché : le dossier temporaire sera balayé. */ }
}
process.exit(fautes ? 1 : 0)

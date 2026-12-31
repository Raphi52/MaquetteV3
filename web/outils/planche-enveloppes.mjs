// VOIR ET ESSAYER LES ENVELOPPES DES ÉDITIONS (conv-2687) : le vrai panneau, dans un Chrome invisible, avec de vrais gestes.
//
//   node outils/planche-enveloppes.mjs [--taille 1500x860] [--theme clair] [--icones or] [--panneaux theme] [--sortie <dossier>] [--seul <nom,nom>] [--fluide]
//
// Joue chaque scène de SCENES sur une page neuve (souris et clavier de Chrome, comme un agent), vérifie ce que le panneau a demandé,
// et garde une image. Sur chaque image, un texte de l'interface (étiquette comprise) qui sort de sa boîte, passe sous 13 px À L'ÉCRAN
// (perspective comprise : la feuille de style seule ne le dit pas) ou se pose sur un autre bandeau, un bouton qui sort de son cadre ou en chevauche un autre
// fait échouer la scène : à jouer aussi en petite fenêtre (--taille 820x560). --fluide mesure aussi les images par seconde pendant un cachet.
// Code de sortie : 0 tout passe, 1 une scène échoue ou une erreur est dans la console, 2 usage.

import { spawn } from 'node:child_process'
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createServer } from 'vite'

const args = process.argv.slice(2), opt = (nom, defaut) => { const i = args.indexOf(`--${nom}`); return i < 0 ? defaut : args[i + 1] }
const [large, haut] = opt('taille', '1500x860').split('x').map(Number), theme = opt('theme', 'clair'), sortie = opt('sortie', join(tmpdir(), 'planche-enveloppes'))
const chrome = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'].find(existsSync)
if (!chrome || !large || !haut) { console.error("Usage : voir l'en-tête de outils/planche-enveloppes.mjs (Chrome est nécessaire)"); process.exit(2) }

const CACHETER = '.rig-env__cacheter', DIT = (texte) => `document.querySelector('.rig-env__mot').textContent.includes(${JSON.stringify(texte)})`
const FICHE = (nom) => `document.querySelector('.rig-env__etiquette h3')?.textContent===${JSON.stringify(nom)}`, COMPTE = (n) => `document.querySelector('.rig-env__tete[data-cote=droite] b')?.textContent==='${n}'`
const VU = (cle) => `!!document.querySelector('[data-feuille*=${JSON.stringify(cle)}]:not([hidden])')`, DEMANDE = (geste) => `JSON.stringify(gestes).includes(${JSON.stringify(JSON.stringify(geste))})`
const BOUTON = (texte) => `[...document.querySelectorAll('.rig-env button')].some((b)=>b.textContent===${JSON.stringify(texte)})`
/** Cachette tout d'un clic sur Cacheter, sauf la facture, dont on choisit d'abord le modèle. */
const TOUT = `(async()=>{for(let i=0;i<12&&!document.querySelector('[aria-label="Toutes les enveloppes sont cachetées"]');i++){const s=document.querySelector('.rig-env__erreurs select');if(s){Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype,'value').set.call(s,'Facture');s.dispatchEvent(new Event('change',{bubbles:true}))}else document.querySelector('${CACHETER}').click();await new Promise(r=>setTimeout(r,60))}})()`
/** Les textes écrits sur un objet de la scène (adresse d'une enveloppe, titre d'un document, motif d'une page) : ils suivent sa taille.
 *  L'étiquette n'en est pas : elle porte des commandes. Leur plus petite taille est imprimée, jamais tue. */
const PAPIER = ['.rig-env__nom', '.rig-env__cap', '.rig-env__apercu-mot']
/** La taille d'un texte À L'ÉCRAN : celle de la feuille de style, fois ce que la perspective (matrix3d) lui fait au milieu de l'élément. */
const TAILLE = `(e)=>{let b=e;while(b&&getComputedStyle(b).transform==='none')b=b.parentElement
  let k=1;if(b){let x=e.offsetWidth/2,y=e.offsetHeight/2;for(let o=e;o&&o!==b;o=o.offsetParent){x+=o.offsetLeft;y+=o.offsetTop}
    const m=new DOMMatrix(getComputedStyle(b).transform),p=(a,c)=>{const q=m.transformPoint(new DOMPoint(a,c));return[q.x/q.w,q.y/q.w]},h=p(x,y-1),d=p(x,y+1);k=Math.hypot(d[0]-h[0],d[1]-h[1])/2}
  return parseFloat(getComputedStyle(e).fontSize)*k}`
/** Pour chaque sorte de texte sur papier, et pour l'étiquette : le plus petit à l'écran, « sorte : N px (texte) ». */
const TAILLES = `(()=>{const taille=${TAILLE},vus=[];for(const q of ${JSON.stringify([...PAPIER, '.rig-env__etiquette'])}){let mini=null
  for(const e of document.querySelectorAll(q+','+q+' *')){if(![...e.childNodes].some(n=>n.nodeType===3&&n.data.trim())||e.closest('option')||!e.checkVisibility({opacityProperty:true,visibilityProperty:true}))continue;const px=taille(e);if(!mini||px<mini[0])mini=[px,e.textContent.trim().slice(0,24)]}
  if(mini)vus.push(q.replace('.rig-env__','')+' '+mini[0].toFixed(1)+' px ('+mini[1]+')')}return vus.join(', ')})()`
/** Ce qui ne se lit pas : [texte, défaut]. Un texte coupé par « … », ou passé en entier à la ligne masquée, est voulu ; la boîte d'un texte en ligne est celle de son parent. */
const ILLISIBLES = `(()=>{const taille=${TAILLE},fautes=[],vu=(e)=>e.checkVisibility({opacityProperty:true,visibilityProperty:true}),dit=(e)=>e.textContent.trim().slice(0,40)
  for(const e of document.querySelectorAll('.rig-env, .rig-env *')){
    const textes=[...e.childNodes].filter(n=>n.nodeType===3&&n.data.trim());if(!textes.length||!vu(e)||e.closest('option, canvas, .rig-env__feuille, .rig-env__lecture'))continue
    const s=getComputedStyle(e);if(!e.closest('${PAPIER.join()}')&&taille(e)<12.95)fautes.push([dit(e),taille(e).toFixed(1)+' px'])
    if(s.textOverflow==='ellipsis'||s.webkitLineClamp!=='none')continue
    let b=e;while(getComputedStyle(b).display.startsWith('inline')&&!/flex|block/.test(getComputedStyle(b).display))b=b.parentElement
    const c=b.closest('.rig-env__astuce, button')??b,z=c.getBoundingClientRect();for(const n of textes){const g=document.createRange();g.selectNodeContents(n);const t=g.getBoundingClientRect();if(getComputedStyle(c).overflowY==='hidden'&&t.top>z.bottom-3)continue
      const d=Math.max(z.left-t.left,t.right-z.right,z.top-t.top-3,t.bottom-z.bottom-3);if(d>1.5)fautes.push([dit(e),'sort de '+Math.round(d)+' px'])}}
  const mot=document.querySelector('.rig-env__mot'),m=mot&&mot.textContent.trim()&&vu(mot)&&mot.getBoundingClientRect()
  if(m)for(const e of document.querySelectorAll('.rig-editions__par-nombre button, .rig-env__tete, .rig-env__bandeau')){const r=e.getBoundingClientRect();if(vu(e)&&Math.min(r.right,m.right)-Math.max(r.left,m.left)>2&&Math.min(r.bottom,m.bottom)-Math.max(r.top,m.top)>2)fautes.push([dit(mot),'sur '+dit(e)])}
  const cadre='.rig-env__bandeau, .rig-env__etiquette, .rig-env__choix, .rig-env__lecture, li',boutons=[...document.querySelectorAll('.rig-env button')].filter(e=>vu(e)&&!e.closest('.rig-env__zones, .rig-env__caps'))
  for(const e of boutons){const c=e.parentElement.closest(cadre);if(!c)continue;const r=e.getBoundingClientRect(),z=c.getBoundingClientRect(),d=Math.max(z.left-r.left,r.right-z.right,z.top-r.top,r.bottom-z.bottom);if(d>1.5)fautes.push([dit(e),'bouton hors de son cadre de '+Math.round(d)+' px'])}
  const blocs=[...boutons,...document.querySelectorAll('.rig-env[data-plat] :is(.rig-env__bandeau, .rig-env__tete, .rig-env__etiquette, .rig-env__lecture, .rig-env__apercu)')]
  blocs.forEach((e,i)=>{const r=e.getBoundingClientRect();for(const f of blocs.slice(i+1)){if(e.contains(f)||f.contains(e))continue;const m=f.getBoundingClientRect();if(Math.min(r.right,m.right)-Math.max(r.left,m.left)>2&&Math.min(r.bottom,m.bottom)-Math.max(r.top,m.top)>2)fautes.push([dit(e),'chevauche '+dit(f)])}})
  return [...new Set(fautes.map(f=>f.join(' : ')))]})()`
const SCENES = {
  ouverture: async (p) => { await p.voir(FICHE('Me SERRANO Philippe')); await p.voir(VU('BODACC')); await p.pause(700) },
  cacheter: async (p) => { await p.voir(VU('BODACC')); await p.cliquer(CACHETER); await p.voir(COMPTE(1)); await p.voir(FICHE('Monsieur le Procureur Guillaume GEORGES')); await p.voir(VU('Procureur')) },
  clavier: async (p) => {
    await p.voir(VU('BODACC')); await p.touche('Enter'); await p.voir(COMPTE(1)); await p.voir(FICHE('Monsieur le Procureur Guillaume GEORGES'))
    await p.touche('z', 2); await p.voir(COMPTE(0)); await p.voir(FICHE('Me SERRANO Philippe')); await p.touche('ArrowRight'); await p.voir(FICHE('Monsieur le Procureur Guillaume GEORGES'))
  },
  glisser: async (p) => {
    await p.voir(VU('BODACC')); await p.appuyer('[data-env^="OFFICE"]'); await p.mener(large * .9, haut * .45); await p.voir(`!!document.querySelector('[data-depot=cacheter]')`); await p.photo('glisser-tenu')
    await p.lacher(); await p.voir(COMPTE(1)); await p.voir(DIT('OFFICE SPECIAL DE PUBLICITE : cachetée')); await p.voir(FICHE('Me SERRANO Philippe'))
  },
  retour: async (p) => {
    await p.voir(VU('BODACC')); await p.cliquer(CACHETER); await p.voir(COMPTE(1)); await p.pause(1500); await p.appuyer('[data-env^="Me SERRANO"]'); await p.mener(large * .12, haut * .45)
    await p.voir(`!!document.querySelector('[data-depot=rouvrir]')`); await p.photo('retour-tenu'); await p.lacher(); await p.voir(COMPTE(0)); await p.voir(FICHE('Me SERRANO Philippe'))
  },
  lecture: async (p) => {
    await p.voir(VU('RCS')); await p.cliquer('[data-feuille*="RCS"]'); await p.voir(BOUTON('Reposer')); await p.pause(900); await p.photo('lecture-page')
    await p.touche('ArrowRight'); await p.pause(600); await p.touche('Escape'); await p.voir(FICHE('Me SERRANO Philippe'))
  },
  tous: async (p) => { await p.voir(VU('BODACC')); await p.cliquer('.rig-env__bandeau[data-categorie=simple] button'); await p.voir(COMPTE(2)); await p.voir(FICHE('Me SERRANO Philippe')) },
  erreur: async (p) => {
    await p.cliquer('[data-env="TRANSNORD SA"]'); await p.voir(VU('Facture')); await p.cliquer(CACHETER); await p.voir(DIT('À régler avant')); await p.photo('erreur-montree')
    await p.choisir('.rig-env__erreurs select', 'Facture'); await p.voir(DEMANDE(['editionModifier', { ligne: 13, canal: 'mel', modele: 'Facture' }])); await p.voir(`!document.querySelector('.rig-env__erreurs')`)
  },
  mode: async (p) => { await p.voir(VU('BODACC')); await p.cliquer('.rig-env__timbres button:first-child'); await p.voir(DEMANDE(['editionModifier', { ligne: 5, canal: 'imp', mode: 'simple' }])); await p.voir(`document.querySelector('.rig-env__timbres [aria-checked=true]').textContent==='Simple'`) },
  retirer: async (p) => {
    await p.voir(VU('BODACC')); await p.viser('[data-feuille*="BODACC"]'); await p.cliquer('[aria-label="Retirer Duplicata BODACC"]'); await p.voir(DEMANDE(['editionSupprimer', { ligne: 5 }]))
    await p.voir(BOUTON('Remettre le document retiré')); await p.pause(700)
  },
  tout: async (p) => { await p.dire(TOUT); await p.voir(`document.querySelector('.rig-env__fini h3')?.textContent==='Tout est cacheté'`); await p.pause(1800) },
  envoi: async (p) => { await p.dire(TOUT); await p.pause(1500); await p.cliquer('.rig-editions__valider'); await p.pause(1900); await p.photo('envoi-vol'); await p.voir(`!!document.querySelector('.rig-env__parties')`); await p.pause(500); await p.photo('envoi-arrive'); await p.cliquer('.rig-env__parties button'); await p.voir(COMPTE(0)); await p.voir(VU('BODACC')) },
  tableau: async (p) => { await p.voir(VU('BODACC')); await p.cliquer('.rig-env__etiquette .rig-env__lien'); await p.voir(`!document.querySelector('.rig-env')&&document.querySelector('.rig-editions__doc').textContent==='Me SERRANO Philippe'`); await p.photo('tableau-vu'); await p.cliquer('.rig-editions__par-choix:last-child'); await p.voir(VU('BODACC')) },
  // Sans WebGL : tout a plat, le premier document entier sous l'etiquette.
  plat: async (p) => { await p.voir(`!!document.querySelector('.rig-env[data-plat] .rig-env__documents')`); await p.voir(`document.querySelector('.rig-env__documents').getBoundingClientRect().top>=document.querySelector('.rig-env__etiquette').getBoundingClientRect().bottom`, 1500) },
  // Les memes colonnes a plat, une fois remplies : la pile a droite, une lecture au milieu, puis vingt-quatre destinataires, le bas de la page montre.
  'plat-pile': async (p) => { await p.dire(`document.querySelector('[data-categorie=simple]').scrollIntoView({block:'center'})`); await p.cliquer('.rig-env__bandeau[data-categorie=simple] button'); await p.voir(COMPTE(2)); await p.dire(`document.querySelector('.rig-env').scrollTo(0,150)`) },
  'plat-lecture': async (p) => { await p.cliquer('.rig-env__document'); await p.voir(BOUTON('Reposer')); await p.pause(500); await p.dire(`document.querySelector('.rig-env').scrollTo(0,9999)`) },
  'plat-foule': async (p) => { await p.voir(FICHE('Creancier numero 1')); await p.dire(`document.querySelector('.rig-env').scrollTo(0,150)`) },
  foule: async (p) => { await p.voir(FICHE('Creancier numero 1')); await p.voir(VU('numero 9')) },
}
const voulues = opt('seul', '') ? opt('seul', '').split(',') : Object.keys(SCENES)

const racine = fileURLToPath(new URL('..', import.meta.url)), pause = (ms) => new Promise((ok) => setTimeout(ok, ms))
const serveur = await createServer({
  root: racine, configFile: join(racine, 'vite.config.ts'), cacheDir: join(racine, 'node_modules/.vite-enveloppes'), logLevel: 'silent', server: { port: 0, strictPort: false, hmr: false },
  optimizeDeps: { include: ['react', 'react-dom', 'react-dom/client', 'react/jsx-runtime', 'react/jsx-dev-runtime', 'three'] },
})
await serveur.listen()
const base = `http://127.0.0.1:${serveur.httpServer.address().port}/outils/planche-enveloppes.html?theme=${theme}&icones=${opt('icones', 'or')}&panneaux=${opt('panneaux', 'theme')}`
const profil = mkdtempSync(join(tmpdir(), 'planche-enveloppes-'))
const navigateur = spawn(chrome, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profil}`, '--no-first-run', '--hide-scrollbars', '--enable-gpu', '--use-angle=d3d11', 'about:blank'], { stdio: 'ignore', windowsHide: true })
let fautes = 0
try {
  const temoin = join(profil, 'DevToolsActivePort')
  for (let i = 0; !existsSync(temoin) && i < 200; i++) await pause(100)
  const cible = (await (await fetch(`http://127.0.0.1:${readFileSync(temoin, 'utf8').split('\n')[0]}/json`)).json()).find((c) => c.type === 'page')
  const fil = new WebSocket(cible.webSocketDebuggerUrl), attendues = new Map()
  let numero = 0, plaintes = []
  await new Promise((ok, non) => { fil.onopen = ok; fil.onerror = non })
  fil.onmessage = ({ data }) => {
    const m = JSON.parse(data)
    if (m.id) { attendues.get(m.id)?.(m); attendues.delete(m.id) }
    else if (m.method === 'Runtime.exceptionThrown') plaintes.push(m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text)
    else if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') plaintes.push(m.params.args.map((x) => x.value ?? x.description).join(' '))
  }
  const cdp = (method, params = {}) => new Promise((ok, non) => {
    attendues.set(++numero, (m) => (m.error ? non(new Error(`${method} : ${m.error.message}`)) : ok(m.result)))
    fil.send(JSON.stringify({ id: numero, method, params }))
  })
  const dire = async (expression) => { const r = await cdp('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text); return r.result.value }
  mkdirSync(sortie, { recursive: true })
  let souris = [0, 0]
  const pointer = (type, plus = {}) => cdp('Input.dispatchMouseEvent', { type, x: souris[0], y: souris[1], button: type === 'mouseMoved' ? 'none' : 'left', clickCount: 1, ...plus })
  const page = {
    dire, pause,
    async voir(condition, ms = 9000) { for (const fin = Date.now() + ms; Date.now() < fin; await pause(60)) if (await dire(condition)) return; throw new Error(`jamais vu : ${condition}`) },
    /** Le centre visible d'un élément, vérifié : c'est bien lui que la souris touche. */
    async viser(q) {
      await page.voir(`(e=>e&&!e.hidden&&e.getBoundingClientRect().width>0)(document.querySelector(${JSON.stringify(q)}))`)
      const point = await dire(`(()=>{const e=document.querySelector(${JSON.stringify(q)}),r=e.getBoundingClientRect();for(const [a,b] of [[.5,.5],[.5,.25],[.3,.6],[.7,.6],[.5,.85],[.2,.3],[.85,.8],[.9,.5]]){const x=r.left+r.width*a,y=r.top+r.height*b;if(e.contains(document.elementFromPoint(x,y)))return [x,y]}return null})()`)
      if (!point) throw new Error(`recouvert : ${q}`)
      souris = point
      await pointer('mouseMoved')
    },
    async appuyer(q) { await page.viser(q); await pointer('mousePressed') },
    lacher: () => pointer('mouseReleased'),
    async cliquer(q) { await page.appuyer(q); await page.lacher() },
    choisir: (q, v) => dire(`(e=>{Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype,'value').set.call(e,${JSON.stringify(v)});e.dispatchEvent(new Event('change',{bubbles:true}))})(document.querySelector(${JSON.stringify(q)}))`),
    /** Une touche enfoncee puis relachee ; `modifiers` : 2 = Ctrl. */
    async touche(key, modifiers = 0) {
      const code = { ' ': 32, Enter: 13, Escape: 27, ArrowLeft: 37, ArrowRight: 39, z: 90 }[key]
      for (const type of ['keyDown', 'keyUp']) await cdp('Input.dispatchKeyEvent', { type, key, modifiers, code: key === ' ' ? 'Space' : key.length === 1 ? `Key${key.toUpperCase()}` : key, windowsVirtualKeyCode: code })
    },
    /** La souris, appuyee, menee jusqu'a (x, y) en douze pas, comme une main. */
    async mener(x, y) {
      const [x0, y0] = souris
      for (let i = 1; i <= 12; i++) { souris = [x0 + (x - x0) * i / 12, y0 + (y - y0) * i / 12]; await pointer('mouseMoved', { button: 'left', buttons: 1 }); await pause(25) }
      await pause(400)
    },
    async photo(nom) { writeFileSync(join(sortie, `${nom}.png`), Buffer.from((await cdp('Page.captureScreenshot', { format: 'png' })).data, 'base64')) },
  }
  await cdp('Runtime.enable'); await cdp('Page.enable'); await cdp('Emulation.setFocusEmulationEnabled', { enabled: true })
  await cdp('Emulation.setDeviceMetricsOverride', { width: large, height: haut, deviceScaleFactor: 1, mobile: false })
  // La premiere page attend que Vite prepare ses paquets : hors du temps des scenes.
  await cdp('Page.navigate', { url: base })
  await page.voir(`!!document.querySelector('[data-env]:not([hidden])')`, 90000)
  for (const nom of voulues) {
    plaintes = []
    const debut = Date.now()
    try {
      await cdp('Page.navigate', { url: base + ['foule', 'plat'].filter((x) => nom.split('-').includes(x)).map((x) => `&${x}`).join('') + `&n=${nom}` })
      await page.voir(`document.readyState==='complete'&&location.search.includes('n=${nom}')&&!!document.querySelector('${nom.startsWith('plat') ? '.rig-env[data-plat]' : '.rig-env canvas'}')`, 20000)
      await SCENES[nom](page)
    } catch (e) { plaintes.push(e.message) }
    await page.photo(nom)
    await page.lacher()
    const illisibles = await dire(ILLISIBLES)
    if (illisibles.length) plaintes.push(`illisible : ${illisibles.join(' ; ')}`)
    if (plaintes.length) fautes++
    console.log(`${plaintes.length ? 'ECHEC' : 'ok   '} ${nom} ${Date.now() - debut} ms ${plaintes.join(' | ').slice(0, 700)}\n        à l'écran, au plus petit : ${await dire(TAILLES) || 'aucun texte sur papier'}`)
  }
  if (args.includes('--fluide')) {
    await page.voir(`!!document.querySelector('${CACHETER}')`)
    await page.cliquer(CACHETER)
    const d = await dire(`new Promise(ok=>{const f=[];let a=performance.now();const t=m=>{f.push(m-a);a=m;f.length<150?requestAnimationFrame(t):ok(f.slice(5).sort((x,y)=>x-y))};requestAnimationFrame(t)})`)
    console.log(`fluidité : ${Math.round(1000 / (d.reduce((s, x) => s + x, 0) / d.length))} images/s, la plus lente ${Math.round(d.at(-1))} ms`)
  }
  console.log(sortie)
  await Promise.race([cdp('Browser.close').catch(() => undefined), pause(1500)])
} finally {
  navigateur.kill()
  await Promise.race([serveur.close(), pause(1500)])
  try { rmSync(profil, { recursive: true, force: true, maxRetries: 3 }) } catch { /* Chrome n'a pas encore tout lâché : le dossier temporaire sera balayé. */ }
}
process.exit(fautes ? 1 : 0)

// VOIR TOUTES LES VUES A LISTE DE L'APPLICATION (conv-2696) : chaque ecran ouvert dans la vraie application, photographie et controle.
//
//   node outils/planche-listes.mjs --bureau chat-conv-N --autowin D:/AutoWinOS [--port 5296] [--seul PROC_MDIL,PROC_DEMANDE]
//                                  [--part 1/4] [--theme sombre] [--ecrire "en c"] [--fiche] [--filtres [--jouer gestes.js]] [--partout] [--sans-photo] [--sortie <dossier>]
//
// Il sert la page (Vite) sur ce port, avec un petit correspondant dedans : lance l'application sur un bureau cache avec
// RIGV3_VITE=http://127.0.0.1:5296/ (CLAUDE.md, « Lancer l'application pour la voir »), avant ou apres lui. WebView2 159 n'ouvre plus le
// port de debogage : c'est le serveur de page qui porte les questions et les reponses, et hdesk-observe.ps1 (Autowin) qui photographie.
// Les codes viennent du menu (Pont/EcransGeneres) et de l'aiguillage des ecrans faits main ; --fiche clique aussi la premiere ligne et
// photographie sa fiche a droite. Controle : une liste ou une barre sur chaque ecran (sauf SANS_LISTE), une barre par liste, rien qui sorte de la fenetre, des lignes sur un seul
// etage, un nom lisible, aucun filtre propose deux fois, la fiche dans la fenetre. --partout photographie aussi les ecrans sans liste ;
// --ecrire tape ce texte dans la barre avant la photo. Fenetre etroite : WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--force-device-scale-factor=1.6.
// --filtres ouvre les filtres de chaque ecran qui en a (bouton de la barre), photographie <code>-filtres.png, compte les lignes encore
// entieres a l'ecran et controle leurs colonnes : rien qui deborde de la barre, rien de coupe, rien qui se recouvre.
// --jouer y joue un fichier (une expression, asynchrone au besoin) dans la page avant la photo, et ecrit ce qu'elle rend.
// --part 1/4 ne joue qu'un quart des ecrans : quatre bancs, quatre ports et quatre bureaux, sans photo, tiennent en une minute. Codes : 0 tout passe, 1 un defaut (liste a la fin), 2 usage ou application absente.

import { execFile } from 'node:child_process'
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createServer } from 'vite'

const args = process.argv.slice(2), opt = (nom, defaut) => { const i = args.indexOf(`--${nom}`); return i < 0 ? defaut : args[i + 1] }
const port = Number(opt('port', 5296)), sortie = opt('sortie', join(tmpdir(), 'planche-listes')), theme = opt('theme', ''), avecFiche = args.includes('--fiche'), avecFiltres = args.includes('--filtres')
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
    const hautes = lignes.filter((t) => t.getBoundingClientRect().height > 44)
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
  // Ce qu'un tableau depasse de son cadre, etats et grilles compris (ils ont le droit de defiler) : de quoi comparer deux versions.
  const depasse = Math.max(0, ...tous('.rig-lm .rig-table-cadre').map((c) => c.scrollWidth - c.clientWidth))
  return { depasse, listes: listes.length, barres: tous('.rig-lm-tete').length, lignes: tous('.rig-lm-table tbody tr').length, puces: tous('.rig-lm-suggestions :is(.rig-lm-vue, .rig-lm-part, .rig-lm-carte)').length, fiche: tous('.rig-lm-fiche').length, defauts }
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

const OUVRIR_FILTRES = `(() => {
  const b = [...document.querySelectorAll('.rig-lm-criteres')].find((e) => e.checkVisibility()); if (!b) return false
  if (b.getAttribute('aria-expanded') !== 'true') b.click(); return true
})()`
/** Les filtres ouverts : leur place, ce qu'ils laissent a la liste, et ce qui cloche dans leurs colonnes. */
const RELEVE_FILTRES = `(() => {
  const vu = (e) => e.checkVisibility() && e.getBoundingClientRect().width > 0, p = [...document.querySelectorAll('.rig-criteres')].find(vu), defauts = []
  // Un ecran sans panneau (Commandes web) pose ses filtres sous le champ, dans la barre : rien a ranger en colonnes.
  const dessous = [...document.querySelectorAll('.rig-lm-tete__dessous')].find(vu)
  if (!p && dessous) return { place: 'sous le champ', lignes: '-', champs: dessous.querySelectorAll('input, select').length, listes: '', bascules: dessous.querySelectorAll('.rig-bascule').length, defauts: dessous.scrollWidth > dessous.clientWidth + 1 ? ['filtres plus larges que la barre'] : [] }
  if (!p) return { defauts: ['filtres ouverts, panneau introuvable'] }
  const corps = p.parentElement, q = p.getBoundingClientRect(), cadre = [...corps.querySelectorAll('.rig-lm .rig-table-cadre')].find(vu)?.getBoundingClientRect()
  const entieres = cadre ? [...corps.querySelectorAll('.rig-lm-table tbody tr')].filter(vu).map((t) => t.getBoundingClientRect()).filter((t) => t.height > 8 && t.top >= cadre.top - 1 && t.bottom <= Math.min(cadre.bottom, innerHeight) + 1).length : 0
  if (p.scrollWidth > p.clientWidth + 1) defauts.push('filtres plus larges que la barre de ' + (p.scrollWidth - p.clientWidth))
  const utiles = [...p.querySelectorAll('input, select, textarea, button, .rig-kicker, .rig-saisie-champ__libelle')].filter(vu).filter((e) => !e.closest('[hidden], .rig-lm-lu'))
  const boites = utiles.map((e) => [e, e.getBoundingClientRect()])
  const dehors = boites.filter(([, b]) => b.right > q.right + 1 || b.left < q.left - 1 || b.bottom > q.bottom + 1)
  // Un panneau de saisie (a gauche, hors de la barre) defile dans sa colonne : c'est sa forme.
  const defile = p.scrollHeight > p.clientHeight + 1
  if (dehors.length && !defile && corps.querySelector(':scope > .rig-lm--filtres')) defauts.push(dehors.length + ' filtre(s) hors de la barre (' + (dehors[0][0].textContent || dehors[0][0].getAttribute('aria-label') || dehors[0][0].tagName).trim().slice(0, 30) + ')')
  const gestes = boites.filter(([e]) => !e.matches('.rig-kicker, .rig-saisie-champ__libelle'))
  for (let i = 0; i < gestes.length; i++) for (let j = i + 1; j < gestes.length; j++) {
    const [a, x] = gestes[i], [b, y] = gestes[j]; if (a.contains(b) || b.contains(a)) continue
    if (Math.min(x.right, y.right) - Math.max(x.left, y.left) > 3 && Math.min(x.bottom, y.bottom) - Math.max(x.top, y.top) > 3) { defauts.push('deux filtres se recouvrent (' + (a.textContent || a.getAttribute('aria-label') || a.tagName).trim().slice(0, 24) + ')'); i = gestes.length; break }
  }
  const coupes = boites.filter(([e]) => e.matches('button, .rig-kicker, .rig-saisie-champ__libelle') && e.scrollWidth > e.clientWidth + 1 && getComputedStyle(e).overflow !== 'visible')
  if (coupes.length) defauts.push(coupes.length + ' nom(s) de filtre coupe(s) (' + coupes[0][0].textContent.trim().slice(0, 30) + ')')
  return { place: [q.left, q.top, q.width, q.height].map(Math.round).join(' '), fenetre: innerWidth + 'x' + innerHeight, lignes: entieres, champs: p.querySelectorAll('input:not([type=checkbox]):not([type=radio])').length,
           listes: [...p.querySelectorAll('select')].map((s) => s.options.length).join(','), bascules: p.querySelectorAll('.rig-bascule').length, saisie: !!p.querySelector('.rig-eg-zone, [data-saisies-action]'), defile, defauts }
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
  if (avecFiltres && releve.barres > 0 && await jouer(OUVRIR_FILTRES)) {
    await pause(args.includes('--sans-photo') ? 450 : 800)
    if (opt('jouer', '')) { console.log(code.padEnd(26), 'joue', JSON.stringify(await jouer(readFileSync(opt('jouer', ''), 'utf8')))); await pause(500) }
    const f = await jouer(RELEVE_FILTRES)
    console.log(code.padEnd(26), `filtres ${f.place} lignes ${f.lignes} | champs ${f.champs} listes [${f.listes}] bascules ${f.bascules}${f.saisie ? ' SAISIE' : ''}${f.defile ? ' DEFILE' : ''}`)
    releve = { ...releve, filtres: f, defauts: [...releve.defauts, ...f.defauts] }
    await photo(`${code}-filtres`)
    await jouer(`(() => { const b = [...document.querySelectorAll('.rig-lm-criteres')].find((e) => e.checkVisibility()); if (b?.getAttribute('aria-expanded') === 'true') b.click() })()`)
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

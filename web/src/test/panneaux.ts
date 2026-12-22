// jsdom ne fait ni mise en page, ni composition des couleurs. On confie à Chrome les arbres
// rendus par React et les feuilles de la page, dans leur ordre réel. Aucun pont ni serveur.
import { Worker } from 'node:worker_threads'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { setTimeout as pause } from 'node:timers/promises'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'
import { PALETTES } from '../accueil/nouveau/habits'
import { lireDepot } from './feuille'

function observer(pages: Record<string, string>, nuits: Record<string, boolean>, file = false) {
  const html = document.documentElement, app = document.getElementById('app')!
  const erreurs = new Set<string>()
  const bilan: Record<string, number[]> = {}
  const positions: { nom: string, defilement: number, premiere: number, derniere: number, hauteur: number, recouvrement: number }[] = []
  const ctx = document.createElement('canvas').getContext('2d', { willReadFrequently: true })!
  const couleurs = new Map<string, number[]>()
  function rvb(css: string) {
    if (!couleurs.has(css)) {
      ctx.clearRect(0, 0, 1, 1)
      ctx.fillStyle = css
      ctx.fillRect(0, 0, 1, 1)
      couleurs.set(css, Array.from(ctx.getImageData(0, 0, 1, 1).data))
    }
    return couleurs.get(css)!
  }
  function luminance(c: number[]) {
    return c.slice(0, 3).reduce((s, v, i) => {
      const t = v / 255
      return s + [0.2126, 0.7152, 0.0722][i]! * (t <= .04045 ? t / 12.92 : ((t + .055) / 1.055) ** 2.4)
    }, .05)
  }
  const elements = new Map<string, HTMLElement[]>()
  function visibles(sel: string) {
    if (!elements.has(sel)) {
      elements.set(sel, [...app.querySelectorAll<HTMLElement>(sel)].filter(e =>
        e.checkVisibility({ opacityProperty: true, visibilityProperty: true }) && e.offsetWidth && e.offsetHeight))
    }
    return elements.get(sel)!
  }
  for (const [nom, contenu] of Object.entries(pages)) {
    app.innerHTML = contenu
    elements.clear()
    // La mesure de ColonnesFiltres prend 0 dans jsdom. Refaire la mesure sur le DOM mis en page.
    for (const volet of visibles('.rig-proc__corps:has(> .rig-lm--filtres) > .rig-criteres')) {
      const barre = volet.parentElement!.querySelector<HTMLElement>(':scope > .rig-lm > .rig-lm-tete')!
      // Rejouer le repli de ColonnesFiltres lorsque les colonnes ne tiennent pas.
      if (file && volet.scrollWidth > volet.clientWidth + 1) volet.dataset.flux = ''
      barre.style.setProperty('--rig-filtres-h', volet.offsetHeight + 'px')
    }
    if (file) {
      // Une ligne peut dépasser son cadre de défilement. Seule sa partie entre
      // l'en-tête collant et le bord visible du cadre peut être recouverte.
      const corps = app.querySelector<HTMLElement>('.rig-eg[data-forme="File"]')!
      const cadre = corps.querySelector<HTMLElement>('.rig-table-cadre')!
      const actions = corps.querySelector<HTMLElement>('.rig-lm-selection')!
      const liste = actions.parentElement!, pied = liste.querySelector('.rig-lm-pied')!
      const lignes = [...cadre.querySelectorAll('tbody tr')]
      const ascenseur = cadre.scrollHeight > cadre.clientHeight ? cadre : corps
      const course = ascenseur.scrollHeight - ascenseur.clientHeight
      const filtres = corps.querySelector('.rig-criteres')!.getBoundingClientRect()
      if (!filtres.height || !filtres.width || course <= 0) erreurs.add(nom + ' sans filtres ouverts ou sans défilement')
      for (const fraction of [0, .5, 1]) {
        ascenseur.scrollTop = course * fraction
        const zone = cadre.getBoundingClientRect(), barre = actions.getBoundingClientRect()
        const panneau = liste.getBoundingClientRect()
        const limite = Math.min(innerHeight, corps.getBoundingClientRect().bottom, panneau.bottom)
        const haut = Math.max(0, corps.getBoundingClientRect().top, zone.top, cadre.querySelector('th')!.getBoundingClientRect().bottom)
        const bas = Math.min(limite, zone.top + cadre.clientHeight)
        const entieres: number[] = []
        let recouvrement = 0
        for (const [i, ligne] of lignes.entries()) {
          const r = ligne.getBoundingClientRect()
          if (r.height && r.top >= haut && r.bottom <= bas) entieres.push(i + 1)
          if (r.left < barre.right && r.right > barre.left)
            recouvrement += Math.max(0, Math.min(r.bottom, bas, barre.bottom) - Math.max(r.top, haut, barre.top))
        }
        const premiere = entieres[0] ?? 0, derniere = entieres.at(-1) ?? 0
        const mesure = { nom, defilement: ascenseur.scrollTop, premiere, derniere, hauteur: barre.height, recouvrement }
        positions.push(mesure)
        if (mesure.defilement && [...cadre.querySelectorAll('th')].some(th => rvb(getComputedStyle(th).backgroundColor)[3] !== 255))
          erreurs.add(nom + ' : les lignes passent sous des titres translucides')
        if (!premiere || recouvrement || !barre.height || barre.top < haut || barre.bottom > limite ||
            pied.getBoundingClientRect().bottom > limite || barre.left < panneau.left || barre.right > panneau.right ||
            (fraction === 0 && premiere !== 1) ||
            (fraction === 1 && derniere !== lignes.length)) erreurs.add(JSON.stringify(mesure))
      }
    }
    const widget = nom.startsWith('widgets/')
    const themes = widget ? [nom.split('/')[1]!] : Object.keys(nuits)
    for (const theme of themes) {
      html.dataset.rigTheme = theme
      for (const el of app.querySelectorAll<HTMLElement>('[data-rig-theme]')) el.dataset.rigTheme = theme
      const modes = ['theme', 'clair', 'sombre', 'verre']
      if (theme === 'abysses' || theme === 'porcelaine') modes.push('theme')
      for (const mode of widget ? [nom.split('/')[2]!] : modes) {
        html.dataset.rigPanneaux = mode
        if (theme === 'abysses' || theme === 'porcelaine') elements.clear()
        const clair = mode === 'clair' || (mode !== 'sombre' && !nuits[theme])
        const alerte = (m: string) => erreurs.add(nom + ' ' + theme + '/' + mode + ' ' + m)
        const cadre = app.querySelector('.rig-tcw,.rig-eg,.rig-vged,.rig-fenetre-peinte') ?? app.querySelector('.rig-proc')
        if (cadre && ['abysses', 'porcelaine'].includes(theme)) {
          const image = getComputedStyle(cadre, '::before')
          if (image.backgroundImage === 'none' || image.content === 'none' || image.opacity === '0') alerte('peinture absente')
          for (const corps of visibles('.rig-proc__corps:not(.rig-eg)')) {
            if (rvb(getComputedStyle(corps).backgroundColor)[3] || getComputedStyle(corps).backgroundImage !== 'none') alerte('peinture recouverte')
          }
        }
        let surfaces = 0, controles = 0
        const commande = nom === 'Coordonnées du destinataire' || nom === 'Confirmer la délivrance'
        const cible = commande ? '.rig-tcw__dialogue' : nom === 'dialogue' ? '.rig-impression' : nom === 'palette' ? '.rig-palette' :
          nom === 'accueil' || widget ? '.rig-tuiles-panneau' : null
        if (widget) {
          const reglage = app.querySelector('.rig-tuiles-panneau')!.getBoundingClientRect()
          if (reglage.left < 0 || reglage.right > innerWidth) alerte('réglages hors écran ' + reglage.left)
        }
        if (cible && !visibles(cible).length) alerte(cible + ' absent')
        // Un filtre sur une tête collée s'ajouterait à celui de la carte. Compter aussi
        // les ancêtres intermédiaires : une classe sur le bon élément ne suffit pas.
        const zones = commande ? ['.rig-tcw__dialogue'] : nom === 'dossier déplié'
          ? ['.rig-infos__tete', '.rig-editions__par', '.rig-editions__rang--tete'] : []
        for (const zone of zones) {
          const e = visibles(zone)[0]
          if (!e) { alerte(zone + ' invisible'); continue }
          const css = getComputedStyle(e), panneau = e.closest('.rig-panneau')
          let flous = 0
          for (let p: Element | null = e; p; p = p.parentElement)
            if (getComputedStyle(p).backdropFilter.includes('blur(')) flous++
          if (flous !== (mode === 'clair' || mode === 'sombre' ? 0 : 1)) alerte(zone + ' flous ' + flous)
          if (commande) {
            if (panneau !== e || css.borderRadius !== '18px') alerte(zone + ' panneau ou rayon ' + css.borderRadius)
            if (!visibles('.rig-tcw__dialogue-pied button').length) alerte('actions absentes')
            if (nom === 'Coordonnées du destinataire' && !visibles('.rig-tcw__adresse input').length) alerte('champ absent')
          } else if (!panneau || css.position !== 'sticky' ||
              String(rvb(css.backgroundColor)) !== String(rvb(getComputedStyle(panneau).getPropertyValue('--rig-surface'))))
            alerte(zone + ' titre sans surface opaque du panneau')
        }
        function verifier(e: HTMLElement, pseudo?: string) {
          const css = getComputedStyle(e, pseudo), fond = rvb(css.backgroundColor)
          if (pseudo && css.content === 'none') alerte(e.className + ' liste sans fond')
          if (e.matches('.rig-proc__corps:has(> .rig-lm--filtres) > .rig-criteres')) {
            // Le volet ouvert est peint par la barre qui passe dessous, sans second verre.
            const barre = e.parentElement!.querySelector(':scope > .rig-lm > .rig-lm-tete')?.getBoundingClientRect()
            const zone = e.getBoundingClientRect()
            if (fond[3] || css.backdropFilter !== 'none' || !barre || barre.bottom + 1 < zone.bottom || barre.top > zone.top)
              alerte('filtres hors de la barre ou second fond')
            return
          }
          if (!fond[3]) { alerte(e.className + ' fond absent'); return }
          surfaces++
          if ((luminance(fond) > .4) !== clair) alerte(e.className + ' fond ' + css.backgroundColor)
          if (mode === 'verre' && fond[3] >= 255) alerte(e.className + ' verre opaque')
          if (e.matches('.rig-lm-tete, .rig-lm.rig-panneau--groupe, .rig-tuiles-panneau, .rig-palette, .rig-impression, .rig-tcw__dialogue')) {
            const part = e.matches('.rig-impression, .rig-tcw__dialogue') ? .75 : .50
            const alpha = mode === 'verre' ? part : mode === 'theme' ? part + (1 - part) * .4 : 1
            if (Math.abs(fond[3]! / 255 - alpha) > .005) alerte(e.className + ' opacité ' + css.backgroundColor)
          }
          if (mode === 'theme' && fond[3] >= 255 && !e.matches('.na-w')) alerte(e.className + ' thème opaque')
          // En sombre sur un tableau, les widgets portent le verre du dock, pas un fond plein (demande du 21/12/2026,
          // conv-3025) : leur couleur doit alors etre exactement celle du dock.
          const verreDuDock = mode === 'sombre' && e.matches('.rig-na--tableau .na-w')
          const dock = verreDuDock ? e.closest('.rig-na')?.querySelector('.na-dock') : null
          if (verreDuDock && (!dock || getComputedStyle(dock).backgroundColor !== css.backgroundColor)) alerte(e.className + ' pas la couleur du dock')
          if ((mode === 'clair' || mode === 'sombre') && fond[3] !== 255 && !verreDuDock) alerte(e.className + ' fond non plein')
        }
        for (const e of visibles('.rig-panneau:not(.rig-panneau--groupe), .rig-lm.rig-panneau--groupe > .rig-lm-tete, .na-w')) verifier(e)
        for (const e of visibles('.rig-lm.rig-panneau--groupe')) verifier(e, '::after')
        if (mode !== 'theme') for (const e of visibles('.rig-barre .rig-vonglet')) verifier(e)
        for (const e of visibles('input:not([type=checkbox],[type=radio]),select,textarea,button:not(:disabled),.rig-tcw__dialogue-titre,.rig-tcw__dialogue .rig-saisie-champ__libelle,.rig-tcw__dialogue .rig-tcw__ligne-statut')) {
          const panneau = e.closest('.rig-panneau')
          if (!panneau || (cible && !e.closest(cible))) continue
          const css = getComputedStyle(e)
          if (!e.textContent?.trim() && e.tagName === 'BUTTON') continue
          const fond = rvb(getComputedStyle(panneau).getPropertyValue('--rig-surface')).slice()
          const couches: Element[] = []
          for (let p: Element | null = e; p && p !== panneau; p = p.parentElement) couches.unshift(p)
          for (const p of couches) {
            const c = rvb(getComputedStyle(p).backgroundColor), a = c[3]! / 255
            for (let i = 0; i < 3; i++) fond[i] = c[i]! * a + fond[i]! * (1 - a)
          }
          // Une pastille active a une encre inversée sur un dégradé et un background-color transparent.
          const arrets = css.backgroundImage.match(/(?:rgba?|color)\([^)]+\)/g)?.map(rvb) ?? []
          const rapports = (arrets.length ? arrets : [fond]).map(support => {
            const ratio = luminance(rvb(css.color)) / luminance(support)
            return Math.max(ratio, 1 / ratio)
          })
          const rapport = Math.min(...rapports)
          if (rapport < 4.5) alerte(e.className + ' contraste ' + rapport.toFixed(2) + ' ' + css.color + ' / ' + fond.map(Math.round))
          controles++
        }
        if (widget && !visibles('.na-w').length) alerte('widgets absents')
        if (!controles && !nom.startsWith('SANS_DESCRIPTEUR/')) alerte('aucun contrôle')
        if (!surfaces) alerte('aucune surface')
        if (nom === 'Application' && !visibles('.rig-barre .rig-vonglet').length) alerte('onglets absents')
        bilan[nom] = [surfaces, controles]
      }
    }
  }
  return { erreurs: [...erreurs], bilan, positions }
}

/** Efface le dossier du test une fois Chrome vraiment parti, dans un processus à part que le test n'attend pas (cinq minutes au plus). */
function effacerApres(pid: number | undefined, dossier: string) {
  const menage = `
    const { rmSync } = require('node:fs'), [pid, dossier] = process.argv.slice(1), fin = Date.now() + 300000
    const vit = () => { try { return pid !== '' && process.kill(Number(pid), 0) } catch { return false } }
    const tour = () => {
      if (Date.now() < fin && vit()) return setTimeout(tour, 500)
      try { rmSync(dossier, { recursive: true, force: true }) } catch { if (Date.now() < fin) setTimeout(tour, 500) }
    }
    tour()`
  spawn(process.execPath, ['-e', menage, String(pid ?? ''), dossier], { detached: true, windowsHide: true, stdio: 'ignore' }).unref()
}

// Comme dans outils/planche-enveloppes.mjs, piloter uniquement le Chrome du test.
// Ses feuilles restent chargées entre les groupes, son DOM est remplacé à chaque vue.
// `dossier` est à lui : il est effacé après la fermeture.
export async function ouvrirMesures(dossier: string) {
  const racine = pathToFileURL(join(import.meta.dirname, '../../../wwwroot/')).href
  const liens = [...lireDepot('wwwroot/index.html').matchAll(/<link rel="stylesheet" href="[^"]+"\s*\/>/g)].map(m => m[0])
  const fichier = join(dossier, 'panneaux.html')
  const nuits = Object.fromEntries(Object.entries(PALETTES).map(([theme, p]) => [theme, !!p.nuit]))
  writeFileSync(fichier, `<!doctype html><meta charset="utf-8"><base href="${racine}">
    <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src file: 'unsafe-inline'; img-src file: data:; font-src file:">
    ${liens.join('\n')}<style>*,*::before,*::after { transition: none !important; animation: none !important }</style>
    <div id="app"></div>`)
  const chrome = process.env.CHROME_BIN ?? (process.platform === 'win32' ? 'C:/Program Files/Google/Chrome/Application/chrome.exe' : 'google-chrome')
  const profil = join(dossier, 'profil')
  const url = pathToFileURL(fichier).href
  const processus = spawn(chrome, ['--headless', '--no-first-run', '--disable-background-networking', '--disable-component-update',
    '--user-data-dir=' + profil, '--remote-debugging-port=0', url], { windowsHide: true, stdio: 'ignore' })
  let fil: Worker | undefined
  const termine = once(processus, 'exit')
  // LA FIN DU TEST N'ATTEND PAS CELLE DU PROCESSUS (22/12/2026, conv-3074). Chrome obéit à Browser.close en 15 à 35 ms : il
  // coupe la connexion. Windows met ensuite jusqu'à 74 s à libérer un Chrome fermé ou tué quand le poste manque de mémoire
  // (mesuré ; Node et PowerShell : quelques ms), et effacer son profil prend 1 à 12 s. Le test échouait sur son délai, ses 13
  // vérifications passées. Un Chrome arrêté AVANT qu'on le lui demande reste une erreur.
  async function fermer(urgence = false) {
    try {
      if (!processus.pid) return
      const arret = processus.exitCode ?? processus.signalCode
      if (arret !== null && !urgence) throw Error('Chrome s’est arrêté pendant les mesures : ' + arret)
      if (!fil || urgence) processus.kill()
      else {
        const canal = fil
        const coupee = new Promise<void>((ok) => { canal.on('message', (m: { ferme?: true }) => { if (m.ferme) ok() }) })
        canal.postMessage({ id: -1, method: 'Browser.close', params: {} })
        await Promise.race([coupee, pause(5000).then(() => { throw Error('Chrome n’obéit pas à l’ordre de fermeture') })])
      }
    } finally {
      await fil?.terminate()
      processus.unref()
      effacerApres(processus.pid, dossier)
    }
  }
  try {
    const port = join(profil, 'DevToolsActivePort')
    const limite = Date.now() + 20000
    while (!existsSync(port)) {
      if (Date.now() > limite) throw Error('Chrome ne publie pas son port de test')
      await Promise.race([pause(100), termine.then(() => { throw Error('Chrome arrêté au démarrage') })])
    }
    const adresse = 'http://127.0.0.1:' + readFileSync(port, 'utf8').split('\n')[0]!.trim()
    const cibles: { type: string, webSocketDebuggerUrl: string }[] = await (await fetch(adresse + '/json')).json()
    const cible = cibles.find(c => c.type === 'page')
    if (!cible) throw Error('Pas de page de mesure dans Chrome')
    // Le navigateur simulé ajoute son origine aux requêtes. Le pilote tourne donc dans
    // Node avec sa WebSocket native, sans ouvrir l'accès de Chrome à une origine web.
    fil = new Worker(`
      const { parentPort, workerData } = require('node:worker_threads')
      const socket = new WebSocket(workerData)
      socket.onopen = () => parentPort.postMessage({ ouvert: true })
      // Browser.close coupe aussi la WebSocket : c'est ce que fermer attend. En cours
      // de mesure, la coupure est signalée à l'appel en attente.
      socket.onerror = () => parentPort.postMessage({ erreur: 'Connexion à Chrome interrompue' })
      socket.onmessage = ({ data }) => {
        const message = JSON.parse(data)
        if (message.id) parentPort.postMessage(message)
      }
      socket.onclose = () => parentPort.postMessage({ ferme: true })
      parentPort.on('message', demande => socket.send(JSON.stringify(demande)))
    `, { eval: true, workerData: cible.webSocketDebuggerUrl })
    const canal = fil
    const [debut] = await once(canal, 'message', { signal: AbortSignal.timeout(5000) })
    if (!debut.ouvert) throw Error('Page de mesure absente')
    let numero = 0
    // Une seule demande à la fois, sans résultat de la vue précédente.
    async function appeler(method: string, params: object) {
      const id = ++numero
      const retour = once(canal, 'message', { signal: AbortSignal.timeout(30000) })
      canal.postMessage({ id, method, params })
      const [message] = await retour
      if (message.erreur) throw Error(message.erreur)
      if (message.id !== id) throw Error('Réponse Chrome manquante pour ' + method)
      const erreur = message.error?.message ?? message.result?.exceptionDetails?.exception?.description
      if (erreur) throw Error(method + ' : ' + erreur)
      return message.result?.result?.value
    }
    const evaluer = (expression: string) => appeler('Runtime.evaluate', { expression, returnByValue: true })
    while (!await evaluer(`location.href === ${JSON.stringify(url)} && document.readyState === 'complete'`)) {
      if (Date.now() > limite) throw Error('La page de mesure n’est pas chargée')
      await pause(50)
    }
    return {
      async mesurer(pages: Record<string, string>, file = false) {
        const widgets = Object.keys(pages).some(n => n.startsWith('widgets/'))
        await appeler('Emulation.setDeviceMetricsOverride', {
          width: widgets ? 900 : 1020, height: widgets ? 946 : 800, deviceScaleFactor: 1, mobile: false,
        })
        return await evaluer(`(${observer.toString()})(${JSON.stringify(pages)},${JSON.stringify(nuits)},${file})`) as ReturnType<typeof observer>
      },
      fermer,
    }
  } catch (erreur) {
    await fermer(true)
    throw erreur
  }
}

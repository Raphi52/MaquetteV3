// LE COUP DE SCEAU (/draft conv-2687, proposition 1 du second tour) : une grande enveloppe dans la lumiere, ses documents en eventail,
// celles qui attendent a droite, la pile cachetee dessous, et le sceau de laiton qui frappe quand on reste appuye.
// React pose les boutons, les textes et l'etat (Enveloppes.tsx) ; ce module dessine derriere, glisse chaque bouton sur son objet, et
// dit une seule chose : telle enveloppe vient d'etre cachetee. Ce fichier et three.js ne se chargent qu'a l'ouverture du mode.

import {
  DirectionalLight, HemisphereLight, Matrix4, Mesh, MeshBasicMaterial, MeshStandardMaterial, PCFShadowMap, PerspectiveCamera, PlaneGeometry, Quaternion,
  Euler, Scene, SphereGeometry, Vector3, WebGLRenderer, type Material, type Object3D, type Sprite, type Texture,
} from 'three'
import {
  borner, brut, CADRE, creerEnveloppe, creerEtincelles, creerFaisceau, creerFeuille, creerFond, creerHalo, creerMoules, creerPoussiere, creerSceau,
  dessinerPage, dessinerRecto, DISTANCE, FEUILLE, HAUT, LARGE, lin, lisse, meler, type Page, type Recto,
} from './objets'

export interface VueScene {
  enveloppes: { cle: string, recto: Recto, erreur: boolean }[]
  /** Les documents de l'enveloppe choisie, dans l'ordre. */
  feuilles: { cle: string, page: Page }[]
  choisie: string | null
  /** Celles qui attendent, la prochaine d'abord ; puis les cachetees, la derniere posee a la fin. */
  file: string[]
  pile: string[]
  /** Le document qu'on lit en grand. */
  lue: string | null
  /** L'envoi a reussi : elles s'envolent. */
  partie: boolean
}
export interface SceneEnveloppes {
  montrer(vue: VueScene): void
  /** Appuyer, puis relacher : le sceau ne frappe que si on reste appuye jusqu'au bout. */
  tenir(appuye: boolean): void
  detruire(): void
}
export interface Suites { cachetee(cle: string): void, relachee(): void }

/** Au-dela, les enveloppes de la file et de la pile se cachent derriere les autres : elles n'existent pas dans la scene. */
const FILE = 7, PILE = 8
/** Le temps de la cire qui coule avant la frappe, puis celui de la regarder. */
const COULEE = .5, POSE = .8, CADENCE = 1.15
/** Le centre de la scene, dans le cadre de 72 x 45. */
const CENTRE = 41.5

interface Pose { p: Vector3, q: Quaternion, s: number }
interface Feuille extends ReturnType<typeof creerFeuille> { cle: string, dessin: string, carte: Texture, pose: Pose, neuve: boolean, survol: number }
interface Enveloppe extends ReturnType<typeof creerEnveloppe>, Pose {
  cle: string, dessin: string, numerique: boolean, halo: Sprite, feuilles: Feuille[]
  /** L'ouverture, en secondes : retournee, cire brisee, rabat leve, documents sortis. */
  t: number
  survol: number, chaleur: number
  depart: Pose | null, trace: Vector3 | null
}

const V = (x = 0, y = 0, z = 0) => new Vector3(x, y, z), Q = (x = 0, y = 0, z = 0) => new Quaternion().setFromEuler(new Euler(x, y, z, 'YXZ'))
const DEMI_TOUR = V(0, 1, 0)

/** Leve si la fenetre n'a pas de WebGL : Enveloppes.tsx montre alors les memes boutons a plat. */
export function creerScene(racine: HTMLElement, suites: Suites): SceneEnveloppes {
  const toile = racine.querySelector('canvas')!, rendu = new WebGLRenderer({ canvas: toile, antialias: true, powerPreference: 'high-performance' })
  rendu.shadowMap.enabled = true
  rendu.shadowMap.type = PCFShadowMap
  const scene = new Scene(), camera = new PerspectiveCamera(30, 1, 4, 700), moules = creerMoules()
  const fond = creerFond(), faisceau = creerFaisceau(), etincelles = creerEtincelles(260), poussiere = creerPoussiere(), sceau = creerSceau()
  const soleil = new DirectionalLight(lin('#fff1d8'), 2.5)
  soleil.position.set(14, 58, 70)
  soleil.castShadow = true
  soleil.shadow.mapSize.set(2048, 2048)
  Object.assign(soleil.shadow.camera, { left: -46, right: 46, top: 46, bottom: -46, near: 1, far: 320 })
  Object.assign(soleil.shadow, { bias: -.0005, normalBias: .06, radius: 5 })
  const voile = new Mesh(new PlaneGeometry(1, 1), new MeshBasicMaterial({ color: lin('#05060a'), transparent: true, opacity: 0, depthWrite: false }))
  voile.renderOrder = 20
  const goutte = new Mesh(new SphereGeometry(1, 32, 24), new MeshStandardMaterial({ color: lin('#c01a12'), emissive: lin('#ff4a10'), emissiveIntensity: .8, roughness: .25 }))
  goutte.visible = false
  scene.add(fond, soleil, soleil.target, new HemisphereLight(lin('#fff3df'), lin('#3a3f5c'), 1.2), faisceau, etincelles, ...poussiere.objets, sceau, goutte, voile)
  sceau.refleter(rendu)

  const braise = lin('#ff5a12'), or = brut('#ffcf87'), rouge = brut('#ff6a4a'), feu = brut('#ff8a3c')
  const envs = new Map<string, Enveloppe>()
  let vue: VueScene = { enveloppes: [], feuilles: [], choisie: null, file: [], pile: [], lue: null, partie: false }
  let large = 0, haut = 0, u = 10, marge = 0, t = 0, secousse = 0, leve = 0, envol = 0, premiere = true
  /** Le coup de sceau en cours ; `fini` : annonce, il attend que React montre la suite. */
  let coup: { cle: string, t: number, frappe: boolean, fini: boolean } | null = null
  const souris = { x: 0, y: 0, vx: 0, vy: 0 }
  let dessus: Element | null = null

  // --- La place des choses : (x, y) dans le cadre, a la distance d. Ce qui est au bord suit le bord d'un panneau plus large. ---
  const ecran = (x: number, y: number, d: number, vers = V()) => camera.localToWorld(vers.set((x - CADRE.large / 2) * d / DISTANCE, (CADRE.haut / 2 - y) * d / DISTANCE, -d))
  const echelle = (largeur: number, d: number) => largeur / LARGE * d / DISTANCE

  let qualite = 1.5
  function mesurer() {
    const r = racine.getBoundingClientRect()
    if (r.width < 40 || r.height < 40) return
    large = r.width
    haut = r.height
    u = Math.min(large / CADRE.large, haut / CADRE.haut)
    // Les memes mesures que la feuille de style (Enveloppes.css, --u et --bord).
    marge = Math.min(13, (large / u - CADRE.large) / 2)
    rendu.setPixelRatio(Math.min(qualite, Math.max(1, Math.sqrt(4.5e6 / (large * haut)))))
    rendu.setSize(Math.round(large), Math.round(haut), false)
    camera.fov = 2 * Math.atan(haut / u / 2 / DISTANCE) * 180 / Math.PI
    camera.aspect = large / haut
    camera.updateProjectionMatrix()
    const grain = rendu.getPixelRatio() * u
    etincelles.ajuster(grain / 9)
    poussiere.ajuster(grain)
    faisceau.position.set(CENTRE - CADRE.large / 2, 18, -14)
    fond.peindre(rendu, large, haut, [large / u, haut / u], CENTRE)
    reveiller()
  }

  // --- Les objets suivent la vue : ceux qui arrivent naissent, ceux qui partent se liberent. ---

  function jeter(f: Feuille) {
    f.groupe.removeFromParent()
    for (const m of [f.face, f.dos]) m.dispose()
    f.carte.dispose()
  }
  function retirer(x: Enveloppe) {
    for (const f of x.feuilles) jeter(f)
    x.groupe.removeFromParent()
    x.halo.removeFromParent()
    for (const m of [x.face, x.cire.material, x.halo.material] as Material[]) m.dispose()
    x.face.map?.dispose()
    x.halo.material.map?.dispose()
    envs.delete(x.cle)
    const bouton = trouver('env', x.cle)
    if (bouton) bouton.hidden = true
  }
  function naitre(cle: string, recto: Recto, dessin: string): Enveloppe {
    const x: Enveloppe = {
      ...creerEnveloppe(moules, dessinerRecto(recto), recto.numerique), cle, dessin, numerique: recto.numerique, halo: creerHalo('#ffc56e'), feuilles: [],
      p: V(), q: new Quaternion(), s: 0, t: 0, survol: 0, chaleur: 0, depart: null, trace: null,
    }
    scene.add(x.groupe, x.halo)
    const c = cible(x)
    x.p.copy(c.p)
    x.q.copy(c.q)
    x.s = premiere ? c.s : .01
    return x
  }
  function montrer(suivante: VueScene) {
    const avant = vue
    vue = suivante
    if (coup?.fini || (coup && coup.cle !== vue.choisie)) coup = null
    if (vue.partie && !avant.partie) envol = 0
    if (!vue.partie && avant.partie) for (const x of envs.values()) x.depart = null
    const presentes = new Set([...(vue.choisie === null ? [] : [vue.choisie]), ...vue.file.slice(0, FILE), ...vue.pile.slice(-PILE)])
    for (const x of [...envs.values()]) if (!presentes.has(x.cle)) retirer(x)
    for (const { cle, recto } of vue.enveloppes) {
      if (!presentes.has(cle)) continue
      const dessin = JSON.stringify(recto), x = envs.get(cle)
      if (!x) { envs.set(cle, naitre(cle, recto, dessin)); continue }
      if (x.dessin === dessin) continue
      // Le papier devient du verre (ou l'inverse) : l'enveloppe est refaite, a la meme place. Sinon, son recto seul est redessine.
      if (x.numerique !== recto.numerique) {
        const neuve = { ...naitre(cle, recto, dessin), p: x.p, q: x.q, s: x.s, t: x.t, feuilles: x.feuilles }
        x.feuilles = []
        retirer(x)
        envs.set(cle, neuve)
        continue
      }
      x.face.map?.dispose()
      x.face.map = dessinerRecto(recto)
      x.dessin = dessin
    }
    const choisie = vue.choisie === null ? undefined : envs.get(vue.choisie)
    if (choisie) {
      if (avant.pile.includes(choisie.cle)) poussiere.eclater(choisie.cire.getWorldPosition(V()), rouge, 54, 3 * choisie.s)
      for (const f of choisie.feuilles) if (!vue.feuilles.some((x) => x.cle === f.cle)) { poussiere.eclater(f.groupe.position, brut('#ffc56e'), 60, 9); jeter(f) }
      choisie.feuilles = vue.feuilles.map(({ cle, page }) => {
        const dessin = JSON.stringify(page), f = choisie.feuilles.find((x) => x.cle === cle)
        if (f && f.dessin === dessin) return f
        const carte = dessinerPage(page)
        if (f) { f.carte.dispose(); f.face.map = f.face.emissiveMap = f.carte = carte; f.dessin = dessin; return f }
        const neuve = { ...creerFeuille(carte), cle, dessin, carte, pose: { p: V(), q: new Quaternion(), s: 1 }, neuve: true, survol: 0 }
        scene.add(neuve.groupe)
        return neuve
      })
    }
    premiere = false
    reveiller(4500)
  }

  // --- Ou chacun doit etre. ---

  const c: Pose & { vite: number, tourne: number | null } = { p: V(), q: new Quaternion(), s: 1, vite: 3.6, tourne: null }
  function cible(x: Enveloppe): typeof c {
    const rang = vue.pile.indexOf(x.cle), sous = Math.max(0, vue.pile.length - PILE)
    c.tourne = null
    c.vite = 3.6
    if (rang >= 0) {
      const toutes = vue.choisie === null, r = rang - sous
      ecran((toutes ? CENTRE : 64.6 + marge) + (r % 2) * .5, toutes ? 35 - r * 1.15 : 39 - r * .5, 90, c.p)
      c.q.copy(Q(-1.12, .1 * Math.sin(rang * 5), .12 * Math.sin(rang * 3)))
      c.s = echelle(toutes ? 20 : 9.4, 90)
      c.tourne = 1
      c.vite = 3.2
    } else if (coup?.cle === x.cle) {
      ecran(CENTRE, 30.5, 70, c.p)
      c.q.copy(Q(-.98, 0, 0))
      c.s = echelle(25, 70)
      c.tourne = 1
    } else if (x.cle === vue.choisie) {
      ecran(CENTRE, 33.2, 72, c.p)
      c.q.copy(Q(-.1 + souris.y * .05, souris.x * .12, 0))
      c.s = echelle(20.5, 72)
    } else {
      const n = Math.max(0, vue.file.indexOf(x.cle))
      ecran(64.4 + marge + n * .4, 31 - n * .75, 92 + n * 5, c.p)
      c.q.copy(Q(-.06, -.4, .02 * Math.sin(t * .7 + n)))
      c.s = echelle(9.6, 92)
    }
    return c
  }
  const o: Pose = { p: V(), q: new Quaternion(), s: 1 }
  function placeFeuille(f: Feuille, j: number, n: number): Pose {
    if (f.cle === vue.lue) { ecran(29, 22.4, 46, o.p); o.q.copy(camera.quaternion); o.s = 36 / FEUILLE.haut * 46 / DISTANCE; return o }
    const a = (j - (n - 1) / 2) * (n > 1 ? Math.min(.29, .88 / (n - 1)) : 0), r = 31.5 + 1.6 * f.survol, d = 66 - j * 1.1 - 3 * f.survol
    ecran(CENTRE + r * Math.sin(a), 49.5 - r * Math.cos(a) + .2 * Math.sin(t * .9 + j), d, o.p)
    o.q.copy(Q(-.05 + souris.y * .04, souris.x * .1, -a))
    o.s = 16.2 / FEUILLE.haut * 66 / DISTANCE
    return o
  }

  // --- Une image. ---

  const v1 = V(), v2 = V(), v3 = V(), demi = new Quaternion()
  /** Pose un bouton sur son objet : le rectangle qui l'entoure, decoupe a sa forme. */
  function cadrer(el: HTMLElement, m: Matrix4, l: number, h: number) {
    const points = ([[-1, 1], [1, 1], [1, -1], [-1, -1]] as const).map(([a, b]) => {
      v1.set(a * l / 2, b * h / 2, 0).applyMatrix4(m).project(camera)
      return [(v1.x + 1) / 2 * large, (1 - v1.y) / 2 * haut] as const
    })
    const x0 = Math.min(...points.map((p) => p[0])), y0 = Math.min(...points.map((p) => p[1])), x1 = Math.max(...points.map((p) => p[0])), y1 = Math.max(...points.map((p) => p[1]))
    el.style.transform = `translate(${x0.toFixed(1)}px,${y0.toFixed(1)}px)`
    el.style.width = `${(x1 - x0).toFixed(1)}px`
    el.style.height = `${(y1 - y0).toFixed(1)}px`
    el.style.clipPath = `polygon(${points.map(([x, y]) => `${(x - x0).toFixed(1)}px ${(y - y0).toFixed(1)}px`).join(',')})`
  }
  const devant = (p: Vector3) => String(Math.max(1, Math.round(900 - camera.position.distanceTo(p) * 3)))
  const trouver = (nom: string, cle: string) => racine.querySelector<HTMLElement>(`[data-${nom}="${CSS.escape(cle)}"]`)
  const survole = (nom: string, cle: string) => dessus?.getAttribute(`data-${nom}`) === cle || dessus?.getAttribute(`data-${nom}-liste`) === cle ? 1 : 0

  function avancerFeuille(x: Enveloppe, f: Feuille, j: number, dt: number, ouverture: number) {
    const n = x.feuilles.length, pas = Math.min(.13, .9 / n), e = lisse(.98 + pas * j, 1.95 + pas * j, x.t), lue = f.cle === vue.lue, b = placeFeuille(f, j, n)
    f.survol += (survole('feuille', f.cle) - f.survol) * (1 - Math.exp(-dt * 10))
    const k = f.neuve || vue.partie || e < .02 ? 1 : 1 - Math.exp(-dt * 7)
    f.neuve = false
    f.pose.p.lerp(b.p, k)
    f.pose.q.slerp(b.q, k)
    f.pose.s += (b.s - f.pose.s) * k
    f.groupe.visible = e > 0 || ouverture > .02
    if (e >= 1) {
      f.groupe.position.copy(f.pose.p)
      f.groupe.quaternion.copy(f.pose.q)
      f.groupe.scale.setScalar(f.pose.s * (lue ? 1 : 1 + .07 * f.survol))
      f.charniere.rotation.x = 0
    } else {
      // De l'enveloppe a sa place : elle glisse vers le haut, puis se deplie en s'ecartant.
      const s = x.groupe.scale.x
      v1.set(0, .74, .002 + .0032 * j).applyMatrix4(x.corps.matrixWorld)
      v2.copy(v1).addScaledVector(v3.set(0, 1, 0).applyQuaternion(x.groupe.quaternion), HAUT * 1.7 * s)
      f.groupe.position.set(0, 0, 0).addScaledVector(v1, (1 - e) ** 2).addScaledVector(v2, 2 * e * (1 - e)).addScaledVector(f.pose.p, e * e)
      f.groupe.quaternion.copy(x.groupe.quaternion).slerp(f.pose.q, lisse(.35, 1, e))
      f.groupe.scale.setScalar(s + (f.pose.s - s) * lisse(.25, 1, e))
      f.charniere.rotation.x = Math.PI * (1 - lisse(.4, .95, e))
    }
    f.charniere.position.z = .004 * (1 - lisse(.85, 1, e))
    f.courbe.value = lue ? .015 : .05 * lisse(.6, 1, e) + .16 * Math.sin(Math.PI * lisse(.45, 1, e))
    f.face.emissiveIntensity = lue ? .06 : .16 + .16 * f.survol
    const el = trouver('feuille', f.cle)
    if (!el) return
    el.hidden = !(f.groupe.visible && e > .97 && x.cle === vue.choisie && (vue.lue === null || lue))
    if (el.hidden) return
    f.groupe.updateMatrixWorld()
    cadrer(el, f.groupe.matrixWorld, FEUILLE.large, FEUILLE.haut)
    el.style.zIndex = devant(f.groupe.position)
  }

  function avancerEnveloppe(x: Enveloppe, i: number, dt: number) {
    const ouverte = x.cle === vue.choisie && !coup && !vue.partie, n = x.feuilles.length
    x.t = borner(x.t + (ouverte ? dt : -dt * (vue.partie ? 2.8 : 2)) * CADENCE, 0, 1.95 + Math.min(.13, .9 / Math.max(1, n)) * n)
    if (x.t <= 0 && x.cle !== vue.choisie && n > 0) { for (const f of x.feuilles) jeter(f); x.feuilles = [] }
    const b = cible(x)
    let k = 1 - Math.exp(-dt * b.vite), tourne = b.tourne ?? lisse(0, .6, x.t), vol = 0
    if (vue.partie) {
      vol = (envol - .9 - i * .17) / 1.5
      if (vol > 0) {
        const d = x.depart ??= { p: x.p.clone(), q: x.q.clone(), s: x.s }, e = borner(vol, 0, 1)
        b.p.copy(d.p).lerp(ecran(CENTRE, 25, 70, v1), lisse(0, .5, e))
        b.p.y += 78 * e ** 3
        b.q.copy(d.q).slerp(Q(-.5, 0, 0), lisse(0, .4, e))
        b.s = d.s * (1 - .2 * e)
        tourne = k = 1
        if (e > .06 && e < 1 && (!x.trace || x.trace.distanceTo(b.p) > x.s * .22)) { poussiere.trainer(b.p, x.numerique ? brut('#72afff') : or, x.s * .62); x.trace = b.p.clone() }
      }
    }
    x.p.lerp(b.p, k)
    x.q.slerp(b.q, k)
    x.s += (b.s - x.s) * k
    const liee = survole('env', x.cle)
    x.survol += (liee - x.survol) * (1 - Math.exp(-dt * 10))
    x.groupe.visible = x.s > .02 && vol < 1
    x.groupe.position.copy(x.p)
    x.groupe.quaternion.copy(x.q).multiply(demi.setFromAxisAngle(DEMI_TOUR, Math.PI * (1 - tourne)))
    x.groupe.scale.setScalar(Math.max(.0001, x.s * (1 + .07 * x.survol * (x.cle === vue.choisie ? 0 : 1))))
    const rabat = lisse(.62, 1.15, x.t)
    x.pivot.rotation.x = -.035 * (1 - rabat) - Math.PI * .985 * rabat
    x.pivot.position.z = .041 * (1 - rabat) - .0078 * rabat

    // La cire n'existe qu'une fois l'enveloppe cachetee ; elle rougeoie, puis refroidit.
    const coule = coup?.cle === x.cle && x.t <= 0, g = coule && !coup!.frappe ? lisse(0, COULEE, coup!.t) : 1, g1 = Math.max(g, .001)
    x.cire.visible = coule || vue.pile.includes(x.cle)
    x.cire.scale.set(g1, g1, g1 * (coule && !coup!.frappe ? .5 : 1))
    x.chaleur = Math.max(0, x.chaleur - dt / 2.8)
    x.cire.material.emissive.copy(x.froide).lerp(braise, coule && !coup!.frappe ? .9 : x.chaleur ** 1.5)
    x.groupe.updateMatrixWorld()

    const faute = vue.enveloppes.find((e) => e.cle === x.cle)?.erreur ?? false
    x.halo.position.copy(x.p).addScaledVector(v1.copy(x.p).sub(camera.position).normalize(), 3)
    x.halo.scale.set(x.s * 5.2, x.s * 4.4, 1)
    x.halo.material.color.copy(lin(faute ? '#ff5a3c' : x.numerique ? '#5c9dff' : '#e8a545'))
    x.halo.material.opacity = !x.groupe.visible ? 0 : .16 * (x.cle === vue.choisie ? 1.2 : faute ? 1 + .6 * Math.sin(t * 4) : .5) + .4 * x.survol
    x.feuilles.forEach((f, j) => avancerFeuille(x, f, j, dt, rabat))
    const el = trouver('env', x.cle)
    if (!el) return
    el.hidden = !x.groupe.visible || vue.lue !== null || vue.partie
    if (el.hidden) return
    cadrer(el, x.corps.matrixWorld, LARGE, HAUT)
    el.style.zIndex = devant(x.p)
  }

  const repos = V(), frappe = V(), debout = Q(Math.PI / 2, 0, 0), auRepos = new Quaternion(), enMain = new Quaternion()
  function avancerSceau(dt: number) {
    const x = coup && envs.get(coup.cle), bouton = racine.querySelector<HTMLElement>('[data-sceau]')
    if (coup && x && !coup.fini && x.t <= 0) {
      coup.t += dt * CADENCE
      if (!coup.frappe && coup.t > COULEE) {
        coup.frappe = true
        secousse = x.chaleur = 1
        x.cire.getWorldPosition(v1)
        poussiere.onduler(v1, x.groupe.quaternion, or, x.s * .42)
        poussiere.eclater(v1, feu, 64, 2.4 * x.s)
      }
      if (coup.t > COULEE + POSE) { coup.fini = true; suites.cachetee(coup.cle) }
    }
    ecran(64.8 + marge * .94, 19.6, 62, repos)
    auRepos.copy(camera.quaternion).multiply(new Quaternion().setFromEuler(new Euler(.32, t * .3, -.2, 'XZY')))
    goutte.visible = false
    if (coup && x) {
      const normale = v2.set(0, 0, 1).applyQuaternion(x.groupe.quaternion), c0 = x.cire.getWorldPosition(v1)
      const h = coup.frappe ? .05 + 1.1 * lisse(.16, .7, coup.t - COULEE) : x.t > 0 ? 1.05 : 1.05 * (1 - lisse(COULEE - .14, COULEE, coup.t) * .985)
      frappe.copy(c0).addScaledVector(normale, h * x.s)
      enMain.copy(x.groupe.quaternion).multiply(debout)
      const chute = coup.t / (COULEE * .55)
      if (x.t <= 0 && chute < 1) { goutte.visible = true; goutte.position.copy(c0).addScaledVector(normale, 1.02 * x.s * (1 - chute * chute)); goutte.scale.set(.05 * x.s, .05 * x.s * (1 + chute), .05 * x.s) }
    }
    leve = borner(leve + (coup && x ? dt * 2.1 : -dt * 1.6), 0, 1)
    const e = lisse(0, 1, leve)
    sceau.position.copy(repos).lerp(frappe, e)
    sceau.quaternion.copy(auRepos).slerp(enMain, e)
    sceau.scale.setScalar(meler(7.4, x ? x.s : sceau.scale.x, e))
    sceau.visible = !vue.partie && vue.lue === null && (vue.choisie !== null || e > 0)
    if (bouton) {
      v1.copy(sceau.position).project(camera)
      bouton.hidden = !sceau.visible || vue.choisie === null
      bouton.style.transform = `translate(${((v1.x + 1) / 2 * large).toFixed(1)}px,${((1 - v1.y) / 2 * haut).toFixed(1)}px)`
    }
    const pas = !coup || !x ? 0 : x.t > 0 ? .62 * (1 - x.t / (1.95 + Math.min(.13, .9 / Math.max(1, x.feuilles.length)) * x.feuilles.length)) : .62 + .38 * Math.min(1, coup.t / COULEE)
    racine.style.setProperty('--appui', pas.toFixed(3))
    racine.toggleAttribute('data-appui', coup !== null)
  }

  function avancer(dt: number) {
    t += dt
    if (vue.partie) envol += dt
    souris.x += (souris.vx - souris.x) * Math.min(1, dt * 4)
    souris.y += (souris.vy - souris.y) * Math.min(1, dt * 4)
    secousse = Math.max(0, secousse - dt * 2.4)
    camera.position.set(souris.x * 2.4, souris.y * 1.5, DISTANCE)
    camera.lookAt(0, 0, 0)
    camera.position.x += secousse ** 2 * .55 * Math.sin(t * 71)
    camera.position.y += secousse ** 2 * .55 * Math.sin(t * 89 + 1)
    camera.updateMatrixWorld()
    avancerSceau(dt)
    Array.from(envs.values()).forEach((x, i) => avancerEnveloppe(x, i, dt))
    voile.material.opacity += ((vue.lue === null ? 0 : .8) - voile.material.opacity) * (1 - Math.exp(-dt * 7))
    voile.visible = voile.material.opacity > .01
    ecran(CADRE.large / 2, CADRE.haut / 2, 52, voile.position)
    voile.quaternion.copy(camera.quaternion)
    voile.scale.set(large / u, haut / u, 1)
    faisceau.avancer(t)
    etincelles.avancer(t)
    poussiere.avancer(dt)
  }

  // --- La boucle : pleine vitesse pendant un geste, 30 images/s ensuite, arretee quand on travaille ailleurs (comme le carnet). ---

  let image = 0, dernier = 0, jusque = 0, detruite = false, lentes = 0
  function reveiller(duree = 900) {
    jusque = Math.max(jusque, performance.now() + duree)
    if (!image && !detruite) { dernier = performance.now(); image = requestAnimationFrame(boucle) }
  }
  function boucle(maintenant: number) {
    image = 0
    const actif = maintenant < jusque || coup !== null || vue.partie, ecoule = maintenant - dernier
    if (large && (actif || ecoule >= 30)) {
      dernier = maintenant
      avancer(borner(ecoule / 1000, 0, actif ? .05 : .12))
      rendu.render(scene, camera)
      // Une carte qui ne suit pas (session a distance, machine chargee) : moins de points, plutot qu'une animation hachee.
      lentes = actif && ecoule > 45 && ecoule < 400 ? lentes + 1 : Math.max(0, lentes - 1)
      if (lentes > 24 && qualite > .6) { lentes = 0; qualite = qualite > 1 ? 1 : .6; mesurer() }
    }
    if (maintenant < jusque || coup !== null || vue.partie || document.hasFocus()) image = requestAnimationFrame(boucle)
  }

  // --- La souris incline la scene, et dit ce qu'elle survole. ---

  const bouger = (e: PointerEvent) => {
    const r = racine.getBoundingClientRect()
    souris.vx = borner((e.clientX - r.left) / r.width * 2 - 1, -1, 1)
    souris.vy = borner(1 - (e.clientY - r.top) / r.height * 2, -1, 1)
    reveiller()
  }
  const entrer = (e: PointerEvent) => { dessus = (e.target as Element).closest('[data-env],[data-env-liste],[data-feuille],[data-feuille-liste]') }
  const sortir = () => { dessus = null; souris.vx = souris.vy = 0; reveiller() }
  const revenir = () => reveiller()
  const perdre = (e: Event) => e.preventDefault()
  const retrouver = () => { sceau.refleter(rendu); mesurer() }
  const taille = new ResizeObserver(mesurer)
  racine.addEventListener('pointermove', bouger)
  racine.addEventListener('pointerover', entrer)
  racine.addEventListener('pointerleave', sortir)
  addEventListener('focus', revenir)
  toile.addEventListener('webglcontextlost', perdre)
  toile.addEventListener('webglcontextrestored', retrouver)
  taille.observe(racine)
  mesurer()
  avancer(0)

  return {
    montrer,
    tenir(appuye) {
      if (appuye) { if (!coup && vue.choisie !== null && vue.lue === null && !vue.partie) { coup = { cle: vue.choisie, t: 0, frappe: false, fini: false }; reveiller() } }
      else if (coup && !coup.frappe) { coup = null; suites.relachee(); reveiller(3000) }
    },
    detruire() {
      detruite = true
      cancelAnimationFrame(image)
      taille.disconnect()
      removeEventListener('focus', revenir)
      racine.removeEventListener('pointermove', bouger)
      racine.removeEventListener('pointerover', entrer)
      racine.removeEventListener('pointerleave', sortir)
      toile.removeEventListener('webglcontextlost', perdre)
      toile.removeEventListener('webglcontextrestored', retrouver)
      for (const x of [...envs.values()]) retirer(x)
      fond.liberer()
      scene.traverse((x: Object3D) => { if (x instanceof Mesh) for (const m of [x.material].flat() as Material[]) m.dispose() })
      for (const m of Object.values(moules.matieres)) { m.map?.dispose(); m.dispose() }
      for (const g of [moules.poche, moules.rabat, moules.dos, moules.cire, moules.creux]) g.dispose()
      rendu.dispose()
    },
  }
}

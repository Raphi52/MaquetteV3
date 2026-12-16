// LE CIEL EN MOUVEMENT du carnet Jarvitel (conv-2629, maquette « la 1 avec des lunes »).
// React pose les boutons (planetes, lunes), les noms et le panneau (Ciel.tsx) ; ce module dessine l'espace derriere et
// glisse chaque bouton sur son astre. Rien ici ne connait le carnet : il recoit des noms, des etats, des anneaux.
// Ce fichier et three.js ne se chargent qu'a l'ouverture du carnet (import() de Ciel.tsx).

import {
  Color, Group, LinearSRGBColorSpace, Mesh, PerspectiveCamera, Scene, Texture, Vector3, WebGLRenderer, WebGLRenderTarget,
  type ShaderMaterial, type Sprite,
} from 'three'
import { anneaux, type Anneau, type Statut } from './modele'
import {
  aLEcart, boites, caler, DISTANCE, ecartAngle, nomAuDessus, ORBITE, placerNom, RAYONS, SOLEIL, surAnneau,
  type Astre, type Boite, type Cadre, type Point, type Repere,
} from './placement'
import { creerAnneau, creerEtoiles, creerSoleil, creerTrainee, halo, matiereGlobe, peindreFond, sphere } from './matieres'

export interface VueCiel {
  mondes: { nom: string, anneau: Anneau | null, lunes: { fil: string, etat: Statut }[] }[]
  /** L'ecran et la demande qu'on lit. */
  ici: string | null, choisie: string | null
}
export interface Ciel {
  montrer(vue: VueCiel): void
  /** La capture d'un ecran habille sa planete. */
  habiller(nom: string, image: HTMLImageElement): void
  detruire(): void
}

const TEINTES = ['#f0e2c4', '#e0b48a', '#d9c07a', '#a9b8c9', '#b9c9a6', '#d89a7a', '#c9b8a6', '#e8cfa0']
const TOUR = Math.PI * 2, LUNE = 1.5, VOYAGE = 2.4, ELAN = .75

const doux = (e: number) => e < .5 ? 4 * e ** 3 : 1 - (-2 * e + 2) ** 3 / 2
const borner = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v))
/** La teinte d'un ecran sort de son nom : la meme d'un jour a l'autre. La graine donne aux cinq ecrans de la maquette les leurs. */
const numero = (nom: string) => Array.from(nom).reduce((n, c) => { const m = Math.imul(n ^ c.charCodeAt(0), 29) >>> 0; return (m ^ m >>> 7) >>> 0 }, 1267)

interface Corps { m: Mesh<typeof sphere, ShaderMaterial>, h: Sprite, p: Vector3, r: number, c: Color }
interface Lune extends Corps { etat: Statut, tour: number | null }
interface Planete extends Corps {
  nom: string, anneau: Anneau | null, orbite: Group, trait: ReturnType<typeof creerAnneau>
  angle: number, but: number, phase: number, lunes: Map<string, Lune>
  voyage: { t: number, a: Vector3, r: number, angle: number, rayon: number | null } | null
}

/** Leve si la fenetre n'a pas de WebGL : Ciel.tsx montre alors les memes boutons a plat. */
export function creerCiel(racine: HTMLElement, sobre: boolean): Ciel {
  const trouver = <T extends Element>(q: string) => racine.querySelector<T>(q)!
  const toile = trouver<HTMLCanvasElement>('canvas'), zone = trouver<HTMLElement>('[data-zone]'), fil = trouver<SVGPathElement>('[data-lien]')
  // Les couleurs des etats sont celles des noms et des pastilles : la feuille de style les declare, une seule fois.
  const style = getComputedStyle(racine), lire = (nom: string) => style.getPropertyValue(nom).trim()
  const couleurs: Record<Statut, string> = {
    AAccorder: lire('--jv-attente'), Lancee: lire('--jv-cours'), Faite: lire('--jv-faite'), Refusee: lire('--jv-gris'), Annulee: lire('--jv-gris'),
  }
  const rendu = new WebGLRenderer({ canvas: toile, antialias: true })
  rendu.outputColorSpace = LinearSRGBColorSpace
  const scene = new Scene(), camera = new PerspectiveCamera(30, 1, 1, 600), fond = new WebGLRenderTarget(2, 2, { depthBuffer: false })
  const systeme = new Group(), soleil = creerSoleil(SOLEIL), etoiles = creerEtoiles(640), trainee = creerTrainee()
  const traits = anneaux.map((e, i) => creerAnneau(RAYONS[e], couleurs[e], 2.4, 1 - i * .1, .05))
  systeme.rotation.order = 'ZXY'
  systeme.add(...traits)
  scene.background = fond.texture
  scene.add(etoiles, systeme, soleil, ...trainee.objets)

  const repere: Repere = { centre: { x: 0, y: 0 }, pente: -.66, roulis: -.1 }
  const penche = { pente: -.66, roulis: -.1, dp: 0, dr: 0 }
  const planetes = new Map<string, Planete>()
  const noms = new Map(anneaux.map(e => [e, { angle: -1.3, but: -1.3, depuis: 0 }]))
  let vue: VueCiel = { mondes: [], ici: null, choisie: null }, cadre: Cadre = { gauche: -30, droite: 10, haut: 20, bas: -20 }
  let largeur = 0, hauteur = 0, u = 10, t = 0, premier = true, cale = '', astres: Astre[] = []
  const etiquettes = new Map<string, HTMLElement>(), boutons = new Map<string, HTMLElement>(), tailles = new Map<Anneau, [number, number]>()
  const a3 = (p: Point, v: Vector3) => v.set(p.x, p.y, p.z), proj = new Vector3(), v = new Vector3(), cible = new Vector3()

  function mesurer() {
    const tout = racine.getBoundingClientRect(), libre = zone.getBoundingClientRect()
    if (tout.width < 40 || tout.height < 40) return
    largeur = tout.width
    hauteur = tout.height
    u = Math.max(5, Math.min(libre.width / 46, (libre.height - 44) / 37))
    rendu.setPixelRatio(sobre ? 1 : Math.min(1.5, Math.max(1, Math.sqrt(4.5e6 / (largeur * hauteur)))))
    rendu.setSize(largeur, hauteur, false)
    camera.fov = 2 * Math.atan(hauteur / u / 2 / DISTANCE) * 180 / Math.PI
    camera.aspect = largeur / hauteur
    camera.updateProjectionMatrix()
    const x = (px: number) => (px - tout.left - largeur / 2) / u, y = (py: number) => (hauteur / 2 - (py - tout.top)) / u
    cadre = { gauche: x(libre.left) + .4, droite: x(libre.right) - .2, haut: y(libre.top) - .3, bas: y(libre.bottom) + .5 }
    repere.centre = { x: x(libre.left + libre.width / 2), y: y(libre.top + libre.height / 2) + .6 }
    for (const o of [systeme, soleil]) o.position.set(repere.centre.x, repere.centre.y, 0)
    etoiles.ajuster(u)
    trainee.ajuster(u)
    peindre()
    cale = ''
    reveiller()
  }
  function peindre() {
    const ech = Math.min(1, 1600 / largeur)
    fond.setSize(Math.round(largeur * ech), Math.round(hauteur * ech))
    peindreFond(rendu, fond, [largeur / u, hauteur / u], [largeur / u / 2 + repere.centre.x, hauteur / u / 2 - repere.centre.y])
  }

  // --- Les astres suivent la vue : ceux qui arrivent naissent, ceux qui partent s'effacent. ---

  function corps(teinte: string, lune: boolean): Corps {
    const c: Corps = { m: new Mesh(sphere, matiereGlobe(teinte, lune)), h: halo('#fff', .5, lune ? 2.2 : 2.4), p: new Vector3(), r: .01, c: new Color('#fff') }
    c.m.material.uniforms.soleil!.value = soleil.position
    scene.add(c.m, c.h)
    return c
  }
  function retirer(c: Corps) {
    scene.remove(c.m, c.h)
    ;(c.m.material.uniforms.carte!.value as Texture | null)?.dispose()
    c.m.material.dispose()
    c.h.material.dispose()
  }
  function naitre(nom: string, anneau: Anneau | null): Planete {
    const n = numero(nom), prises = new Set(Array.from(planetes.keys(), x => teintes.get(x)))
    let i = n % TEINTES.length
    while (prises.size < TEINTES.length && prises.has(i)) i = (i + 1) % TEINTES.length
    teintes.set(nom, i)
    const trait = creerAnneau(ORBITE, '#f0e0c0', .28, .8, .008), orbite = new Group().add(trait)
    orbite.rotation.set(-1.14 - .06 * (n % 3), n % 2 ? .1 : -.1, .16 * (n % 3 - 1))
    scene.add(orbite)
    return { ...corps(TEINTES[i]!, false), nom, anneau, orbite, trait, angle: n % 7, but: 0, phase: n % 6, lunes: new Map(), voyage: null }
  }
  const teintes = new Map<string, number>()

  function montrer(suivante: VueCiel) {
    vue = suivante
    for (const [nom, p] of planetes) if (!vue.mondes.some(m => m.nom === nom)) {
      for (const l of p.lunes.values()) retirer(l)
      retirer(p)
      scene.remove(p.orbite)
      p.trait.geometry.dispose()
      p.trait.material.dispose()
      planetes.delete(nom)
    }
    for (const m of vue.mondes) {
      const neuve = !planetes.has(m.nom), p = planetes.get(m.nom) ?? naitre(m.nom, m.anneau)
      planetes.set(m.nom, p)
      if (p.anneau !== m.anneau) {
        p.voyage = { t: -ELAN, a: p.p.clone(), r: p.r, angle: p.angle, rayon: p.anneau && RAYONS[p.anneau] }
        p.anneau = m.anneau
      }
      for (const [id, l] of p.lunes) if (!m.lunes.some(x => x.fil === id)) { retirer(l); p.lunes.delete(id) }
      for (const x of m.lunes) {
        const l = p.lunes.get(x.fil)
        if (!l) p.lunes.set(x.fil, { ...corps('#fff', true), etat: x.etat, tour: null })
        else if (l.etat !== x.etat) { l.etat = x.etat; l.tour = 0 }
      }
      p.lunes = new Map(m.lunes.map(x => [x.fil, p.lunes.get(x.fil)!]))
      if (neuve) p.c.set(couleurs[m.anneau ?? 'Refusee'])
    }
    etiquettes.clear()
    boutons.clear()
    tailles.clear()
    for (const b of racine.querySelectorAll<HTMLElement>('[data-monde]')) etiquettes.set(b.dataset.monde!, b)
    for (const b of racine.querySelectorAll<HTMLElement>('[data-lune]')) boutons.set(b.dataset.lune!, b)
    cale = ''
    if (premier && largeur) { premier = false; for (let i = 0; i < 60; i++) avancer(.05, true) }
    reveiller()
  }

  // --- Une image. ---

  const rayonDe = (p: Planete) => {
    const n = vue.mondes.length
    return (p.nom === vue.ici ? 4.1 : n <= 6 ? 2.45 : n <= 9 ? 2.05 : n <= 16 ? 1.6 : 1.25) * (p.anneau ? 1 : .62)
  }
  function calerLeCiel() {
    const cle = [vue.ici, ...vue.mondes.map(m => m.nom + m.anneau)].join()
    if (cle === cale) return
    cale = cle
    astres = vue.mondes.map(m => {
      const e = etiquettes.get(m.nom)?.querySelector<HTMLElement>('em')
      return { nom: m.nom, anneau: m.anneau, rayon: rayonDe(planetes.get(m.nom)!), etiquette: [(e?.offsetWidth ?? 80) / u / 2 + .2, (e?.offsetHeight ?? 20) / u / 2] }
    })
    const depart = new Map(Array.from(planetes.values(), p => [p.nom, p.angle]))
    for (const [nom, angle] of caler(astres, vue.ici, { ...repere, pente: penche.pente, roulis: penche.roulis }, cadre, depart)) planetes.get(nom)!.but = angle
  }
  const ecrire = (el: HTMLElement | undefined, p: Vector3 | Point, rayon?: number) => {
    proj.set(p.x, p.y, p.z).project(camera)
    if (!el) return
    el.style.transform = `translate(${((proj.x + 1) / 2 * largeur).toFixed(1)}px,${((1 - proj.y) / 2 * hauteur).toFixed(1)}px)`
    if (rayon !== undefined) {
      el.style.setProperty('--r', (rayon * u * DISTANCE / (DISTANCE - p.z)).toFixed(1) + 'px')
      el.style.zIndex = String(Math.round(p.z * 2) + 200)
    }
  }
  const eclairer = (c: Corps, taille: number, opacite: number) => {
    c.m.position.copy(c.p)
    c.m.scale.setScalar(c.r)
    c.h.position.copy(c.p)
    c.h.scale.setScalar(c.r * taille)
    c.h.material.color.copy(c.c)
    c.h.material.opacity = opacite
    ;(c.m.material.uniforms.bord!.value as Color).copy(c.c)
  }

  /** Avance de `dt` secondes ; rend vrai tant qu'un geste est en cours (sinon le ciel peut ralentir). */
  function avancer(dt: number, direct = false): boolean {
    const vers = (k: number) => direct ? 1 : 1 - Math.exp(-dt * k)
    let bouge = false
    const suivre = (de: number, a: number, k: number) => { const d = a - de; if (Math.abs(d) > .004) bouge = true; return de + d * vers(k) }
    t += dt
    camera.position.set(0, 0, DISTANCE)
    camera.lookAt(0, 0, 0)
    camera.updateMatrixWorld()
    repere.pente = borner(penche.pente + penche.dp, -1.25, -.25)
    repere.roulis = borner(penche.roulis - penche.dr, -.6, .5) + .02 * Math.sin(t * .23)
    systeme.rotation.set(repere.pente, 0, repere.roulis)
    calerLeCiel()
    const ecart = aLEcart(astres, cadre), prises: Boite[] = []

    for (const p of planetes.values()) {
      const ici = p.nom === vue.ici, couleur = new Color(couleurs[p.anneau ?? 'Refusee']), rayon = rayonDe(p), q = p.m.material.uniforms
      p.angle = p.voyage ? p.but : suivre(p.angle, p.angle + ecartAngle(p.but - p.angle), 2.8)
      a3(p.anneau ? surAnneau(p.angle, RAYONS[p.anneau], repere) : ecart.get(p.nom) ?? p.p, cible)
      if (p.voyage) {
        bouge = true
        p.voyage.t += dt
        const e = Math.min(1, p.voyage.t / VOYAGE), g = doux(Math.max(0, e))
        if (p.voyage.t >= 0) {
          const de = p.voyage.rayon, a = p.anneau && RAYONS[p.anneau]
          // D'un anneau a l'autre, un tour complet ; vers ou depuis l'ecart, une courbe qui passe devant.
          if (de && a) a3(surAnneau(p.voyage.angle + TOUR * g * (a > de ? 1 : -1) + ecartAngle(p.but - p.voyage.angle) * g, de + (a - de) * g, repere), p.p)
          else p.p.copy(p.voyage.a).multiplyScalar((1 - g) ** 2).addScaledVector(v.set(repere.centre.x, repere.centre.y - 26, 30), 2 * g * (1 - g)).addScaledVector(cible, g * g)
          p.r = p.voyage.r + (rayon - p.voyage.r) * g
          trainee.semer(p.p, p.c, p.r * .9)
          if (e >= 1) { p.voyage = null; trainee.arriver(p.p, p.c, p.r * 1.2) }
        }
      } else {
        p.p.lerp(cible, vers(5))
        p.r = suivre(p.r, rayon, 5)
      }
      p.c.lerp(couleur, vers(2.2))
      eclairer(p, 4, p.anneau ? ici ? .75 : .42 : .12)
      q.gris!.value = suivre(q.gris!.value as number, p.anneau ? 0 : 1, 3)
      q.pan!.value = .05 * Math.sin(t * .25 + p.nom.length)
      if (q.carte!.value) q.image!.value = suivre(q.image!.value as number, 1, 3)
      p.orbite.position.copy(p.p)
      p.orbite.scale.setScalar(p.r)
      p.orbite.updateMatrixWorld()
      p.trait.avancer(t)
      p.trait.force(ici ? 1.15 : .6)
      const b = etiquettes.get(p.nom)
      ecrire(b, p.p, p.r)
      if (b) b.dataset.cote = p.voyage && p.voyage.t > 0 ? 'aucun' : !p.anneau ? 'droite' : nomAuDessus(p.p.y, repere) && !ici ? 'haut' : 'bas'
      const astre = astres.find(a => a.nom === p.nom)
      if (astre) prises.push(...boites(p.p, astre, ici, repere))

      const l = Array.from(p.lunes), rang = l.findIndex(([id]) => id === vue.choisie)
      if (rang >= 0) p.phase = suivre(p.phase, p.phase + ecartAngle(-.5 - rang * TOUR / l.length - p.phase), 3)
      else p.phase += dt * .16
      l.forEach(([id, x], i) => {
        const lue = id === vue.choisie
        let a = p.phase + i * TOUR / l.length, vireAuNeuf = true
        if (x.tour !== null) {
          bouge = true
          x.tour += dt
          const e = Math.min(1, x.tour / LUNE)
          a += TOUR * doux(e)
          vireAuNeuf = e > .35
          if (e >= 1) { x.tour = null; if (!p.voyage) trainee.arriver(x.p, x.c, x.r * 1.3) }
        }
        x.p.set(ORBITE * Math.cos(a), ORBITE * Math.sin(a), 0).applyMatrix4(p.orbite.matrixWorld)
        x.r = suivre(x.r, lue ? 1.12 : ici ? .82 : Math.max(.38, rayon * .24), 5)
        if (vireAuNeuf) x.c.lerp(new Color(couleurs[x.etat]), vers(5))
        if (x.tour !== null) trainee.semer(x.p, x.c, x.r * 1.5)
        eclairer(x, lue ? 7.5 : 5.5, x.etat === 'Refusee' || x.etat === 'Annulee' ? .08 : lue ? .8 : .5)
        ecrire(boutons.get(id), x.p, x.r)
      })
    }

    trouver<HTMLElement>('[data-soleil]').style.setProperty('--u', u + 'px')
    ecrire(trouver<HTMLElement>('[data-soleil]'), soleil.position)
    for (const e of anneaux) {
      const el = trouver<HTMLElement>(`[data-anneau=${e}]`), n = noms.get(e)!
      const taille = tailles.get(e) ?? [el.offsetWidth / u / 2, el.offsetHeight / u / 2]
      tailles.set(e, taille)
      const rayon = RAYONS[e] + .5 + taille[1]
      if (direct || t - n.depuis > .4) { n.depuis = t; n.but = placerNom(rayon, taille, repere, cadre, prises, n.but) }
      n.angle = suivre(n.angle, n.angle + ecartAngle(n.but - n.angle), 6)
      const p = surAnneau(n.angle, rayon, repere), k = DISTANCE / (DISTANCE - p.z)
      prises.push([p.x * k, p.y * k, ...taille])
      ecrire(el, p)
    }
    relier()
    soleil.avancer(t)
    etoiles.avancer(t)
    for (const x of traits) x.avancer(t)
    trainee.avancer(dt)
    return bouge || !trainee.finie
  }

  /** Le pointille va de la lune qu'on lit au panneau. */
  function relier() {
    const p = vue.ici ? planetes.get(vue.ici) : undefined, l = p && vue.choisie ? p.lunes.get(vue.choisie) : undefined
    const panneau = racine.querySelector('[data-panneau]')?.getBoundingClientRect(), tout = racine.getBoundingClientRect()
    if (!p || !l || !panneau || p.voyage || l.tour !== null || panneau.top - tout.top > hauteur / 3) { fil.setAttribute('d', ''); return }
    proj.copy(l.p).project(camera)
    const bx = panneau.left - tout.left, x = (proj.x + 1) / 2 * largeur, y = (1 - proj.y) / 2 * hauteur, r = (l.r + .7) * u
    const by = panneau.top - tout.top + panneau.height * (p.anneau ? .26 : .8)
    fil.setAttribute('d', p.anneau ? `M${x + r} ${y}C${x + r + 3 * u} ${y} ${bx - 3.5 * u} ${by} ${bx} ${by}`
      : `M${x} ${y + r}C${x + 2 * u} ${hauteur} ${bx - 9 * u} ${hauteur} ${bx} ${by}`)
  }

  // --- La boucle : pleine vitesse pendant un geste, au ralenti ensuite, arretee quand on travaille ailleurs. ---

  let image = 0, dernier = 0, jusque = 0, detruit = false
  const repos = sobre ? 80 : 30
  function reveiller() {
    jusque = performance.now() + 600
    if (!image && !detruit) { dernier = performance.now(); image = requestAnimationFrame(boucle) }
  }
  function boucle(maintenant: number) {
    image = 0
    const actif = maintenant < jusque
    if (largeur && (actif || maintenant - dernier >= repos)) {
      const dt = Math.min(actif ? .05 : .12, Math.max(0, (maintenant - dernier) / 1000))
      dernier = maintenant
      if (avancer(dt)) jusque = Math.max(jusque, maintenant + 300)
      rendu.render(scene, camera)
    }
    if (maintenant < jusque || document.hasFocus()) image = requestAnimationFrame(boucle)
  }

  // --- Incliner le systeme en glissant le fond. ---

  let prise: { x: number, y: number } | null = null
  const saisir = (e: PointerEvent) => { if (e.button === 0 && !(e.target as Element).closest('button,input,textarea,[data-panneau]')) prise = { x: e.clientX, y: e.clientY } }
  const glisser = (e: PointerEvent) => {
    if (!prise) return
    penche.dr = (e.clientX - prise.x) / u * .012
    penche.dp = (e.clientY - prise.y) / u * .016
    reveiller()
  }
  const lacher = () => {
    if (!prise) return
    prise = null
    penche.pente = borner(penche.pente + penche.dp, -1.25, -.25)
    penche.roulis = borner(penche.roulis - penche.dr, -.6, .5)
    penche.dp = penche.dr = 0
    cale = ''
    reveiller()
  }
  // Un bureau a distance qui se reconnecte, ou la carte graphique qui redemarre, vide la memoire de dessin.
  const perdre = (e: Event) => e.preventDefault()
  const retrouver = () => { peindre(); reveiller() }
  const taille = new ResizeObserver(mesurer)
  racine.addEventListener('pointerdown', saisir)
  addEventListener('pointermove', glisser)
  addEventListener('pointerup', lacher)
  addEventListener('focus', reveiller)
  toile.addEventListener('webglcontextlost', perdre)
  toile.addEventListener('webglcontextrestored', retrouver)
  taille.observe(racine)
  taille.observe(zone)
  mesurer()

  return {
    montrer,
    habiller(nom, source) {
      const p = planetes.get(nom)
      if (!p) return
      const texture = new Texture(source), q = p.m.material.uniforms
      texture.anisotropy = 8
      texture.needsUpdate = true
      ;(q.carte!.value as Texture | null)?.dispose()
      q.carte!.value = texture
      // Un carre pris apres le menu de gauche et sous les onglets : c'est la qu'on reconnait un ecran.
      const l = Math.min(1, .84 * source.naturalHeight / source.naturalWidth)
      q.cadre!.value.set(Math.min(.17, 1 - l), .1, l, .84)
      reveiller()
    },
    detruire() {
      detruit = true
      cancelAnimationFrame(image)
      taille.disconnect()
      removeEventListener('pointermove', glisser)
      removeEventListener('pointerup', lacher)
      removeEventListener('focus', reveiller)
      racine.removeEventListener('pointerdown', saisir)
      toile.removeEventListener('webglcontextlost', perdre)
      toile.removeEventListener('webglcontextrestored', retrouver)
      for (const p of planetes.values()) { for (const l of p.lunes.values()) retirer(l); retirer(p) }
      fond.dispose()
      rendu.dispose()
    },
  }
}

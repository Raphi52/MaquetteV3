// LE FOND DE L'ACCUEIL EN MOUVEMENT (conv-2630) : une toile derriere le menu et le plan de travail.
// Il ne doit jamais couter au travail de l'agent :
// - trente images par seconde au plus, aucune quand la fenetre est cachee ou qu'un ecran couvre l'accueil ;
// - sans carte graphique (une session RDS, un poste nu), UNE image fixe : calculer une animation au processeur
//   chargerait le serveur partage du greffe ;
// - une carte trop lente rend d'abord moins de points, puis moins d'images par seconde ;
// - changer de theme ne fige jamais la page. Mesure du 18/12/2026 (conv-2763, Intel UHD 730, WebGL par Direct3D 11) :
//   la page restait bloquee jusqu'a 2,2 s le temps que la carte compile le dessin (0,1 a 0,3 s pour un tableau), puis
//   0,3 a 0,9 s de plus pendant que chaque image de mesure attendait la carte (readPixels). Le dessin se compile donc
//   en arriere-plan (compileAsync) et la carte est chronometree sans l'attendre (EXT_disjoint_timer_query_webgl2).
// - quand l'agent travaille AILLEURS (fenetre sans le focus, souris partie depuis REGARD_MS), le dessin s'arrete sur
//   son image, comme le carnet et les enveloppes (ecrans/carnet/scene.ts, plan/enveloppes/scene.ts). Mesure du
//   19/12/2026 (conv-2907) : fenetre de RIG affichee derriere une autre, le processus graphique de sa page tournait a
//   42 % d'un coeur en continu ; sur la meme carte (Intel UHD 730, Chrome sans fenetre), le fond nympheas anime coute
//   15 % d'un coeur, 0 % a l'arret. La sonde des gels (Pont/SondeGels.cs) ne le voit pas : rien ne fige, tout ralentit.
// Ce fichier et three.js ne se chargent qu'apres l'affichage de l'accueil (import() de FondTheme.tsx).

import { LinearSRGBColorSpace, Mesh, Points, Texture, WebGLRenderer, type Material } from 'three'
import { creerDecor } from './matieres'
import { creerTableau } from './tableau'
import { fondDe } from './themes'

export interface FondAnime {
  /** Faux : un ecran couvre l'accueil, le dessin s'arrete la ou il est. */
  animer(oui: boolean): void
  detruire(): void
}

const IMAGE = 1000 / 30, ELAN = 3.2, POINTS = 2.2e6
/** Budget (ms) par image à 30 images/s, mesuré jusqu'à ce que la carte ait fini. */
const LENT = 14
/** À définition minimale, espacer les images à coût égal par seconde, sans figer le décor. */
export const intervalleFond = (ms: number) => IMAGE * Math.max(1, ms / LENT)

/** Une souris passee sur l'accueil le garde anime ce temps-la, meme fenetre sans le focus (un second ecran qu'on regarde). */
export const REGARD_MS = 10_000

/** L'agent regarde-t-il le fond ? Fenetre active, ou souris passee dessus il y a moins de REGARD_MS. */
export const regarde = (focus: boolean, maintenant: number, survol: number) => focus || maintenant - survol < REGARD_MS

/** Vrai quand WebGL est calcule par le processeur, faute de carte graphique. */
export const sansCarte = (nom: string) => /swiftshader|llvmpipe|software|basic render/i.test(nom)

/** Leve sans WebGL ou sans l'image d'un tableau : l'accueil garde alors la couleur unie de son theme. */
export async function creerFond(toile: HTMLCanvasElement, theme: string): Promise<FondAnime> {
  const fond = fondDe(theme), decor = fond.matiere === 'tableau' ? await creerTableau(theme, fond.vie) : creerDecor(fond)
  const zone = toile.parentElement!, rendu = new WebGLRenderer({ canvas: toile, antialias: true, powerPreference: 'low-power' })
  rendu.outputColorSpace = LinearSRGBColorSpace
  // La carte compile le dessin pendant que la page vit : le premier rendu ne l'attend plus. La couleur unie du theme
  // reste a l'ecran d'ici la (FondTheme.tsx). Sans KHR_parallel_shader_compile, three.js revient au rendu qui attend.
  await rendu.compileAsync(decor.scene, decor.camera)
  const u = decor.uniformes, gl = rendu.getContext() as WebGL2RenderingContext
  const infos = gl.getExtension('WEBGL_debug_renderer_info')
  let fixe = sansCarte(String(gl.getParameter(infos ? infos.UNMASKED_RENDERER_WEBGL : gl.RENDERER)))
  let actif = true, finesse = 1, demande = 0, precedente = 0, t = 6, depart = -ELAN, largeur = 0, hauteur = 0, mesures: number[] = []
  let survol = -Infinity
  const vu = () => regarde(document.hasFocus(), performance.now(), survol)
  const but = { x: 0, y: 0 }

  function dessiner() {
    const e = (t - depart) / ELAN
    u.t.value = t
    u.o.value = e >= 0 && e < 1 ? 1 - e : 0
    decor.avancer?.(t, toile.height)
    rendu.render(decor.scene, decor.camera)
  }
  function mesurer() {
    largeur = zone.clientWidth
    hauteur = zone.clientHeight
    if (largeur < 40 || hauteur < 40) return
    rendu.setPixelRatio(Math.min(1.5, window.devicePixelRatio || 1, Math.sqrt(POINTS * finesse / (largeur * hauteur))))
    rendu.setSize(largeur, hauteur, false)
    u.cote.value = decor.camera.aspect = largeur / hauteur
    decor.camera.updateProjectionMatrix()
    // Changer la taille efface la toile : elle se redessine aussitot, sinon le fond clignote.
    dessiner()
  }
  /** Les premières images déterminent la définition puis la cadence du fond. */
  let intervalle = IMAGE, juge = false, definition = 0
  function juger(ms: number) {
    mesures.push(ms)
    if (mesures.length < 8) return
    const milieu = mesures.slice(2).sort((a, b) => a - b)[3]!
    mesures = []
    if (milieu > LENT && finesse > .3) { finesse *= .5; definition++; mesurer(); return }
    intervalle = intervalleFond(milieu)
    juge = true
  }
  // Le chronometre de la carte : le temps d'une image se lit quelques images plus tard, sans l'attendre. Une mesure
  // prise a l'ancienne definition, ou pendant que la carte changeait de regime (disjoint), ne compte pas.
  const chrono = gl.getExtension('EXT_disjoint_timer_query_webgl2') as { TIME_ELAPSED_EXT: number, GPU_DISJOINT_EXT: number } | null
  let enCours: { requete: WebGLQuery, definition: number }[] = []
  function relever() {
    if (!chrono) return
    const perturbee = gl.getParameter(chrono.GPU_DISJOINT_EXT) as boolean
    while (enCours[0] && gl.getQueryParameter(enCours[0].requete, gl.QUERY_RESULT_AVAILABLE)) {
      const mesure = enCours.shift()!
      const ns = gl.getQueryParameter(mesure.requete, gl.QUERY_RESULT) as number
      gl.deleteQuery(mesure.requete)
      if (!juge && !perturbee && mesure.definition === definition) juger(ns / 1e6)
    }
  }
  const temoin = new Uint8Array(4)
  function tourner(instant: number) {
    demande = 0
    if (fixe || !actif || document.hidden || !vu()) return
    demande = requestAnimationFrame(tourner)
    if (instant - precedente < intervalle - 4) return
    const dt = Math.min(Math.max(100, intervalle), instant - precedente) / 1000
    precedente = instant
    if (largeur < 40 || hauteur < 40) return
    t += dt
    const suivre = 1 - Math.exp(-dt * 4), s = u.s.value
    s.set(s.x + (but.x - s.x) * suivre, s.y + (but.y - s.y) * suivre)
    if (juge) { dessiner(); return }
    if (chrono) {
      relever()
      const requete = gl.createQuery()!
      gl.beginQuery(chrono.TIME_ELAPSED_EXT, requete)
      dessiner()
      gl.endQuery(chrono.TIME_ELAPSED_EXT)
      enCours.push({ requete, definition })
      return
    }
    // Sans chronometre, lire un point attend que la carte ait fini : sans cela, on ne chronometre que l'envoi du travail.
    const debut = performance.now()
    dessiner()
    gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, temoin)
    juger(performance.now() - debut)
  }
  const reveiller = () => { if (!demande && !fixe && actif && !document.hidden && vu()) demande = requestAnimationFrame(tourner) }
  const suivreSouris = (e: PointerEvent) => {
    survol = performance.now()
    reveiller()
    const r = zone.getBoundingClientRect()
    but.x = (e.clientX - r.left) / r.width * 2 - 1
    but.y = 1 - (e.clientY - r.top) / r.height * 2
  }
  /** Un clic donne un elan a la matiere, a l'endroit du clic. */
  const elancer = (e: PointerEvent) => {
    const r = zone.getBoundingClientRect()
    u.oc.value.set((e.clientX - r.left) / r.height, 1 - (e.clientY - r.top) / r.height)
    depart = t
  }
  const perdre = (e: Event) => { e.preventDefault(); fixe = true; toile.hidden = true }

  const taille = new ResizeObserver(mesurer)
  taille.observe(zone)
  zone.addEventListener('pointermove', suivreSouris)
  zone.addEventListener('pointerdown', elancer)
  document.addEventListener('visibilitychange', reveiller)
  addEventListener('focus', reveiller)
  toile.addEventListener('webglcontextlost', perdre)
  mesurer()
  toile.dataset.mouvement = fixe ? 'fixe' : 'anime'
  reveiller()

  return {
    animer(oui) { actif = oui; reveiller() },
    detruire() {
      fixe = true
      cancelAnimationFrame(demande)
      taille.disconnect()
      zone.removeEventListener('pointermove', suivreSouris)
      zone.removeEventListener('pointerdown', elancer)
      document.removeEventListener('visibilitychange', reveiller)
      removeEventListener('focus', reveiller)
      toile.removeEventListener('webglcontextlost', perdre)
      for (const { requete } of enCours) gl.deleteQuery(requete)
      enCours = []
      decor.scene.traverse((objet) => {
        if (!(objet instanceof Mesh || objet instanceof Points)) return
        objet.geometry.dispose()
        ;(objet.material as Material).dispose()
      })
      for (const { value } of Object.values(u)) if (value instanceof Texture) value.dispose()
      rendu.dispose()
    },
  }
}

// LE MODE « ENVELOPPES » DU PANNEAU DES EDITIONS, « 4 · Glisser pour cacheter » (/draft conv-2693, sur la Terre de « La ligne du
// jour ») : a gauche les enveloppes a traiter, en escalier par envoi (LRAR, LR, Simple, Courriel) ; au centre l'ouverte, ses documents
// en arc au-dessus ; a droite la pile des cachetees. Un clic sur « Cacheter » (ou Entree) cachette l'ouverte et ouvre la suivante ;
// Ctrl+Z rouvre la derniere. Une enveloppe glissee de gauche sur la pile se cachette sans s'ouvrir ; tiree de la pile vers la gauche,
// elle se rouvre. Un clic sur un document l'ouvre en page entiere, avec le vrai document produit quand la base en a un (Apercu.tsx) ;
// fleches et molette passent au voisin, Echap le repose.
// React pose les textes, les boutons et l'etat ; scene.ts dessine, pose chaque texte sur son objet, et ne se charge qu'ici (import()).
// Sans WebGL, les memes listes et boutons se montrent a plat (data-plat), et un clic cachette.
//
// CACHETER EST UN REPERE de relecture : rien ne part au C#. Les vrais changements (mode d'envoi, modele du courriel, document retire)
// sont les gestes du tableau, sur les memes lignes ; « Envoyer » est celui de la barre. Les enveloppes ne s'envolent que si l'envoi a
// REUSSI (`envois`, que le C# compte) : jamais sur la demonstration, ou rien ne part.

import { useEffect, useMemo, useRef, useState, type PointerEvent as Appui, type ReactNode } from 'react'
import { appeler } from '../../pont'
import { CANAUX, etatCanal, MODES, trait } from '../canauxEdition'
import type { EditionErreur, EditionFigee, GestePlan, LigneEdition } from '../types'
import type { EntreeCatalogue } from '../../composants/ChampSuggere'
import {
  annuler, aRelire, cachetees, cacheter, cacheterSansOuvrir, cacheterTous, enLumiere, enveloppes, ouvrir, rangees, RELEVE_VIDE,
  type DocumentPlie, type Enveloppe, type Rangee, type Releve,
} from './modele'
import type { SceneEnveloppes, VueScene } from './scene'
import { Apercu } from './Apercu'
import styles from './Enveloppes.css?inline'

const sansWebGL = () => typeof WebGL2RenderingContext === 'undefined'

interface Proprietes {
  editions: readonly LigneEdition[]
  erreurs: readonly EditionErreur[]
  figees: readonly EditionFigee[]
  /** Les modeles de courriel du greffe : l'erreur « sans modele » se regle ici. */
  modeles: readonly EntreeCatalogue[]
  affaire: { numero: string, objet: string }
  releve: Releve
  poserReleve: (r: Releve) => void
  /** Combien d'envois ont reussi sur cette affaire : quand il monte, les enveloppes s'envolent. */
  envois: number
  avis: string | null
  plan: GestePlan
  /** Montre ce destinataire dans le tableau, ou tout se modifie. */
  versTableau: (destinataire: string) => void
  /** Le choix Documents · Destinataires · Enveloppes, en tete comme dans le tableau. */
  children: ReactNode
}

const dessin = (chemins: ReactNode) => <svg viewBox="0 0 24 24" aria-hidden="true" {...trait}>{chemins}</svg>
const CORBEILLE = dessin(<path d="M4 7h16M9.5 7V4.5h5V7M6.5 7l1 13h9l1-13M10 11v5.5M14 11v5.5"></path>)
const CADENAS = dessin(<><rect x="5" y="11" width="14" height="9" rx="2"></rect><path d="M8 11V8a4 4 0 0 1 8 0v3"></path></>)
const ALERTE = dessin(<path d="M12 3 22 20H2zM12 10v4M12 17v.5"></path>)
const FERMER = dessin(<path d="M6 6l12 12M18 6 6 18"></path>)
const OUVRIR = dessin(<><path d="M14 4h6v6M20 4l-9 9"></path><path d="M18 14v5a1.5 1.5 0 0 1-1.5 1.5h-11A1.5 1.5 0 0 1 4 19V8a1.5 1.5 0 0 1 1.5-1.5H10"></path></>)
const FEUILLE = <svg viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.4" strokeLinejoin="round"><path d="M3.5 1.7h6l3 3v9.6h-9zM9.3 1.9v3h3"></path></svg>

const nomMode = (e: LigneEdition) => MODES.find((m) => m.code === (e.modeEnvoi ?? 'simple'))!.nom
const cleFeuille = (e: Enveloppe, d: DocumentPlie) => `${e.cle}|${d.ligne}|${d.titre}`
const documents = (n: number) => `${n} document${n > 1 ? 's' : ''}`
/** Le nom ecrit sur l'enveloppe ; la base a des lignes sans destinataire (vu sur RIG_DEV, 2026A00932) : le tableau les laisse vides. */
const nommer = (e: Enveloppe) => e.nom.trim() || 'Sans destinataire'
const pareil = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase()
/** Les lignes de l'adresse, sans celles qui redisent le nom (la designation, ou un « a l'attention de » identique). */
const lignes = (e: Enveloppe) => e.adresse.filter((l) => !pareil(l, e.nom))
/** La demande d'edition de la base qui porte le document produit de la ligne (EcranGenere.ApercuEdition, .OuvrirDansSonLogiciel) ; null
 *  sur la demonstration et pour une ligne ajoutee. */
const produit = (e: LigneEdition) => e.idEdition ?? null
/** Ce que « Ouvrir » a fait (Pont/ApercuEditionPlan.cs, OuvertureEdition) : le logiciel de Windows qui a recu le document, ou null ; le
 *  message le dit, ou dit pourquoi rien ne s'est ouvert. */
interface OuvertureEditionVue { logiciel: string | null, message: string }
const OUVRIR_LOGICIEL = 'EcranGenere.OuvrirDansSonLogiciel'
/** « Impression ×1 · LRAR · Coffre-fort » : ce que le pied d'une feuille dit de son envoi. */
function envoi(e: LigneEdition): string {
  const canaux = CANAUX.filter((c) => etatCanal(e, c.code).coche)
    .map((c) => c.code === 'imp' ? `Impression ×${e.exemplaires} · ${nomMode(e)}` : c.nom)
  return canaux.length > 0 ? canaux.join(' · ') : 'Aucun envoi coché'
}

type Cote = 'gauche' | 'pile'
interface Tire { cle: string, depuis: Cote, x0: number, y0: number, loin: boolean }

export function Enveloppes({ editions, erreurs, figees, modeles, affaire, releve, poserReleve, envois, avis, plan, versTableau, children }: Proprietes) {
  const racine = useRef<HTMLDivElement>(null)
  const scene = useRef<SceneEnveloppes | null>(null)
  const [plat, aplatir] = useState(sansWebGL)
  const [prete, annoncer] = useState(false)
  const [lue, lire] = useState<string | null>(null)
  const [partie, partir] = useState(false)
  const [arrivee, arriver] = useState(false)
  const [mot, dire] = useState<string | null>(null)
  const [tirage, poserTirage] = useState<Cote | null>(null)
  /** Ce que la fenetre de la colonne de gauche cache de l'escalier, plus haut et plus bas (la scene le dit). */
  const [cache, cacher] = useState({ haut: 0, bas: 0 })
  const tire = useRef<Tire | null>(null), glissee = useRef(false), molette = useRef(0)

  const toutes = useMemo(() => enveloppes(editions, erreurs, figees), [editions, erreurs, figees])
  const pleines = toutes.filter((e) => e.documents.length > 0), pile = cachetees(toutes, releve)
  const choisie = partie ? null : enLumiere(toutes, releve), rangs = partie ? [] : rangees(toutes, releve)
  const gauche = rangs.flatMap((r) => r.enveloppes), empilees = pile.flatMap((cle) => toutes.filter((e) => e.cle === cle))
  const file = aRelire(toutes, releve, choisie?.cle ?? null).filter((e) => e !== choisie)
  const lu = choisie?.documents.find((d) => cleFeuille(choisie, d) === lue) ?? null

  // Ce que la scene dessine ; la cle evite de la reveiller pour un rendu qui ne change rien a l'image.
  const vue: VueScene = {
    enveloppes: pleines.map((e) => ({ cle: e.cle, recto: { adresse: e.adresse, mode: e.mode, numerique: e.numerique, affaire } })),
    feuilles: choisie?.documents.map((d) => ({
      cle: cleFeuille(choisie, d), page: { titre: d.titre, suite: d.suite, destinataire: nommer(choisie), envoi: envoi(d.edition), affaire },
    })) ?? [],
    choisie: choisie && choisie.documents.length > 0 ? choisie.cle : null,
    gauche: rangs.map((r) => ({ categorie: r.categorie, cles: r.enveloppes.map((e) => e.cle) })),
    pile: partie ? pleines.map((e) => e.cle) : pile,
    lue: lu && choisie ? cleFeuille(choisie, lu) : null, partie,
    part: pleines.length > 0 ? pile.length / pleines.length : 0,
  }
  const cleVue = JSON.stringify(vue)

  useEffect(() => {
    if (plat) return
    let parti = false
    void import('./scene').then(({ creerScene }) => {
      if (parti || !racine.current) return
      scene.current = creerScene(racine.current, { cache: cacher })
      annoncer(true)
    }).catch((erreur: unknown) => {
      console.error('[éditions] scène des enveloppes non dessinée', erreur)
      if (!parti) aplatir(true)
    })
    return () => {
      parti = true
      scene.current?.detruire()
      scene.current = null
      annoncer(false)
      cacher({ haut: 0, bas: 0 })
    }
  }, [plat])
  useEffect(() => { if (prete) scene.current?.montrer(JSON.parse(cleVue) as VueScene) }, [prete, cleVue])
  // L'ouverte le reste. Tant qu'on ne l'a pas choisie, elle n'est que la premiere a relire : changer son envoi (LRAR -> Simple)
  // en ferait passer une autre devant, qui s'ouvrirait a sa place.
  const ouverte = choisie?.cle ?? null
  useEffect(() => { if (ouverte !== null && releve.choisie !== ouverte) poserReleve({ ...releve, choisie: ouverte }) }, [ouverte, releve, poserReleve])

  useEffect(() => {
    if (mot === null) return
    const id = window.setTimeout(() => dire(null), 3200)
    return () => window.clearTimeout(id)
  }, [mot])

  // L'envoi a reussi : le temps du vol, puis ce que le serveur a repondu.
  const vus = useRef(envois)
  useEffect(() => {
    const reussi = envois > vus.current
    vus.current = envois
    if (!reussi) return
    lire(null)
    partir(true)
    arriver(plat)
    const id = window.setTimeout(() => arriver(true), 4200)
    return () => window.clearTimeout(id)
  }, [envois, plat])
  const revoir = () => { partir(false); arriver(false); poserReleve(RELEVE_VIDE) }

  // --- Les gestes. ---
  const nom = (cle: string) => { const e = toutes.find((x) => x.cle === cle); return e ? nommer(e) : cle }
  const choisir = (cle: string) => { lire(null); poserReleve(ouvrir(releve, cle)) }
  const rouvrir = (cle: string) => { lire(null); poserReleve(ouvrir(releve, cle)); dire(`${nom(cle)} : rouverte`) }
  const suivante = () => { if (file[0]) choisir(file[0].cle) }
  const precedente = () => { const e = file.at(-1); if (e) choisir(e.cle) }
  /** « Cacheter » : l'ouverte rejoint la pile, la suivante s'ouvre deja. */
  const sceller = () => {
    if (!choisie || choisie.documents.length === 0) return
    if (choisie.erreurs.length > 0) { dire('À régler avant de cacheter'); return }
    lire(null)
    poserReleve(cacheter(toutes, releve, choisie.cle))
    dire(`${nommer(choisie)} : cachetée`)
  }
  /** Glissee de gauche sur la pile : cachetee sans etre ouverte. */
  const empiler = (cle: string) => {
    const e = toutes.find((x) => x.cle === cle)
    if (!e) return
    if (e.erreurs.length > 0) { dire('À régler avant de cacheter'); return }
    poserReleve(cacheterSansOuvrir(toutes, releve, cle))
    dire(`${nommer(e)} : cachetée`)
  }
  const toutCacheter = (r: Rangee) => { poserReleve(cacheterTous(toutes, releve, r.categorie)); dire(`${r.pretes} enveloppes cachetées`) }
  /** Ctrl+Z : la derniere cachetee se rouvre. */
  const defaire = () => {
    const derniere = releve.cachets.at(-1)
    if (!derniere) return
    lire(null)
    poserReleve(annuler(releve))
    dire(`${nom(derniere.cle)} : rouverte`)
  }
  const voisin = (sens: number) => {
    if (!choisie || !lu) return
    const docs = choisie.documents, i = docs.indexOf(lu), d = docs[(i + sens + docs.length) % docs.length]
    if (d) lire(cleFeuille(choisie, d))
  }
  const changerMode = (mode: string) => {
    for (const d of choisie?.documents ?? []) if (d.edition.imprimer && (d.edition.modeEnvoi ?? 'simple') !== mode) plan('editionModifier', { ligne: d.ligne, canal: 'imp', mode })
  }
  const ouvrirDocument = (d: DocumentPlie) => {
    const id = produit(d.edition)
    if (id === null || !choisie) { if (choisie) versTableau(choisie.cle); return }
    // La page entiere le montre deja : « Ouvrir » le confie au logiciel que Windows associe a son type (un PDF au lecteur PDF du poste,
    // un .doc a Word, comme RIG v2), et dit ce qui s'est passe.
    void appeler<OuvertureEditionVue>(OUVRIR_LOGICIEL, id)
      .then((v) => dire(v.message))
      // Le pont prefixe le message du C# par le nom de l'appel : il ne dit rien a l'agent.
      .catch((erreur: unknown) => dire(`Le document ne s’ouvre pas : ${(erreur instanceof Error ? erreur.message : String(erreur)).replace(`${OUVRIR_LOGICIEL} : `, '')}`))
  }

  // Le glisser : un appui sur une enveloppe des listes, puis le pointeur qui s'eloigne ; lachee sur la zone qui se montre, elle change
  // de cote. Un appui sans mouvement reste un clic.
  const attraper = (cle: string, depuis: Cote) => ({
    onPointerDown: (e: Appui) => {
      glissee.current = false
      if (e.button === 0 && lue === null && !partie) tire.current = { cle, depuis, x0: e.clientX, y0: e.clientY, loin: false }
    },
  })
  /** Le clic que le navigateur envoie juste apres un lacher n'en est pas un : il est consomme, les suivants passent. */
  const cliquer = (geste: () => void) => () => { if (glissee.current) glissee.current = false; else geste() }
  const actes = {
    bouger(e: PointerEvent) {
      const t = tire.current
      if (!t) return
      if (!t.loin && Math.hypot(e.clientX - t.x0, e.clientY - t.y0) > 6) { t.loin = true; poserTirage(t.depuis) }
      const r = t.loin ? racine.current?.getBoundingClientRect() : undefined
      if (r) scene.current?.tirer(t.cle, e.clientX - r.left, e.clientY - r.top)
    },
    lacher(e: PointerEvent | null) {
      const t = tire.current
      tire.current = null
      if (!t?.loin) return
      poserTirage(null)
      scene.current?.tirer(null)
      // Le clic qui suit le lacher (dans la meme tache que lui) n'est pas un clic ; lache ailleurs, il ne vient pas : la tache suivante oublie.
      glissee.current = true
      window.setTimeout(() => { glissee.current = false })
      const depot = e?.target instanceof Element ? e.target.closest('[data-depot]')?.getAttribute('data-depot') : null
      if (t.depuis === 'gauche' && depot === 'cacheter') empiler(t.cle)
      else if (t.depuis === 'pile' && depot === 'rouvrir') rouvrir(t.cle)
    },
    /** Les touches de la scene : Entree, Ctrl+Z, les fleches, Echap. Elles valent quand le focus est dans le panneau, ou nulle part
     *  (un bouton touche puis cache par la scene le rend a la page) ; jamais dans un champ, ni ailleurs dans l'application. */
    clavier(e: KeyboardEvent) {
      const cible = e.target instanceof Element ? e.target : null
      if (!cible || cible.closest('select, input, textarea') || (cible !== document.body && cible !== document.documentElement && !racine.current?.contains(cible))) return
      const annule = (e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === 'z', fleche = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0
      if (annule) { if (partie || releve.cachets.length === 0) return; if (!e.repeat) defaire() }
      // Entree cachette, ou que soit le focus dans la scene : elle ne presse pas aussi le bouton touche.
      else if (e.key === 'Enter' && !e.ctrlKey && !e.altKey && !e.shiftKey) { if (!e.repeat) sceller() }
      else if (e.key === 'Escape' && lue !== null) lire(null)
      else if (fleche && !e.ctrlKey && !e.altKey && !e.shiftKey) { if (lu) voisin(fleche); else if (fleche > 0) suivante(); else precedente() }
      else return
      e.stopPropagation()
      e.preventDefault()
    },
    tourner(e: WheelEvent) {
      if (lue === null) return
      e.preventDefault()
      if (performance.now() - molette.current < 130) return
      molette.current = performance.now()
      voisin(Math.sign(e.deltaY))
    },
  }
  const derniers = useRef(actes)
  useEffect(() => { derniers.current = actes })
  useEffect(() => {
    const el = racine.current
    const bouger = (e: PointerEvent) => derniers.current.bouger(e), lacher = (e: PointerEvent) => derniers.current.lacher(e), perdre = () => derniers.current.lacher(null)
    const tourner = (e: WheelEvent) => derniers.current.tourner(e), clavier = (e: KeyboardEvent) => derniers.current.clavier(e)
    // A la capture : la scene parle avant tout autre ecouteur de la fenetre (l'Echap qui fermerait aussi l'affaire).
    addEventListener('keydown', clavier, true)
    addEventListener('pointermove', bouger)
    addEventListener('pointerup', lacher)
    addEventListener('pointercancel', perdre)
    el?.addEventListener('wheel', tourner, { passive: false })
    return () => {
      removeEventListener('keydown', clavier, true)
      removeEventListener('pointermove', bouger)
      removeEventListener('pointerup', lacher)
      removeEventListener('pointercancel', perdre)
      el?.removeEventListener('wheel', tourner)
    }
  }, [])

  const peutCacheter = choisie !== null && choisie.documents.length > 0 && choisie.erreurs.length === 0
  return (
    <div className="rig-env" ref={racine} tabIndex={-1} data-plat={plat || undefined} data-lit={lu ? '' : undefined} data-tire={tirage ?? undefined}>
      <style>{styles}</style>
      <canvas aria-hidden="true" />
      {!plat && (
        <div className="rig-env__zones" aria-hidden="true">
          {gauche.map((e) => <button key={e.cle} type="button" tabIndex={-1} hidden data-env={e.cle} title={nommer(e)} {...attraper(e.cle, 'gauche')} onClick={cliquer(() => choisir(e.cle))} />)}
          {empilees.map((e) => <button key={e.cle} type="button" tabIndex={-1} hidden data-env={e.cle} title={`Rouvrir : ${nommer(e)}`} {...attraper(e.cle, 'pile')} onClick={cliquer(() => rouvrir(e.cle))} />)}
          {choisie?.documents.map((d) => {
            const cle = cleFeuille(choisie, d)
            return <button key={cle} type="button" tabIndex={-1} hidden data-feuille={cle} title={lue === cle ? 'Reposer' : `${d.titre} : lire en entier`} onClick={() => lire(lue === cle ? null : cle)} />
          })}
        </div>
      )}
      {!plat && (
        <div className="rig-env__pans" aria-hidden="true">
          {gauche.map((e) => <Adresse key={e.cle} enveloppe={e} cachetee={false} />)}
          {empilees.map((e) => <Adresse key={e.cle} enveloppe={e} cachetee />)}
        </div>
      )}
      {!plat && choisie && (
        <div className="rig-env__caps">
          {choisie.documents.map((d, j) => (
            <div key={d.ligne} className="rig-env__cap" data-cap={cleFeuille(choisie, d)} hidden>
              <div><em>{j + 1}</em><b>{d.titre}</b>{d.suite && <small>{d.suite}</small>}</div>
              <Retirer pli={d} plan={plan} />
            </div>
          ))}
        </div>
      )}
      <div className="rig-env__choix">{children}</div>
      {!partie && <p className="rig-env__tete" data-cote="gauche">À traiter <b>{pleines.length - pile.length}</b></p>}
      {!partie && <p className="rig-env__tete" data-cote="droite">Traitées <b>{pile.length}</b></p>}

      <div className="rig-env__gauche" role="group" aria-label="À traiter">
        {gauche.length > 0 && <p className="rig-env__astuce" data-bandeau="astuce"><span>Glissez sur la pile</span><span>{' pour cacheter →'}</span></p>}
        {/* L'escalier ne tient plus dans la colonne : la molette le fait defiler, ces reperes disent ce qui est cache. */}
        {!plat && cache.haut > 0 && <p className="rig-env__plus" data-bandeau="plus-haut">{cache.haut} de plus plus haut</p>}
        {!plat && cache.bas > 0 && <p className="rig-env__plus" data-bandeau="plus-bas">{cache.bas} de plus plus bas</p>}
        {rangs.map((r) => (
          <div key={r.categorie} className="rig-env__rang" role="group" aria-label={r.nom}>
            <div className="rig-env__bandeau" data-bandeau={r.categorie} data-categorie={r.categorie}>
              <span>{r.nom}<i>{r.enveloppes.length}</i></span>
              {r.pretes > 1 && <button type="button" onClick={() => toutCacheter(r)}>Cacheter les {r.pretes}</button>}
            </div>
            {plat && (
              <ul className="rig-env__liste">
                {r.enveloppes.map((e) => (
                  <li key={e.cle}>
                    <button type="button" aria-label={`${nommer(e)}${e.erreurs.length > 0 ? ', à régler' : ''}`} {...attraper(e.cle, 'gauche')} onClick={cliquer(() => choisir(e.cle))}>
                      <b>{nommer(e)}</b><small>{e.erreurs.length > 0 && <em>à régler · </em>}{documents(e.documents.length)}</small>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        ))}
      </div>
      {plat && empilees.length > 0 && (
        <ul className="rig-env__pile" aria-label="Traitées">
          {[...empilees].reverse().map((e) => (
            <li key={e.cle}>
              <button type="button" aria-label={`Rouvrir ${nommer(e)}`} {...attraper(e.cle, 'pile')} onClick={cliquer(() => rouvrir(e.cle))}><b>{nommer(e)}</b></button>
            </li>
          ))}
        </ul>
      )}
      {tirage === 'gauche' && <div className="rig-env__depot" data-depot="cacheter"><span>Lâchez ici pour cacheter</span></div>}
      {tirage === 'pile' && <div className="rig-env__depot" data-depot="rouvrir"><span>Lâchez ici pour rouvrir</span></div>}

      {choisie && !lu && (
        <Etiquette key={choisie.cle} enveloppe={choisie} posee={!plat && choisie.documents.length > 0} plat={plat} modeles={modeles} plan={plan}
                   changerMode={changerMode} versTableau={() => versTableau(choisie.cle)} />
      )}
      {plat && choisie && !lu && (
        <ol className="rig-env__documents" aria-label="Documents">
          {choisie.documents.map((d) => (
            <li key={d.ligne}>
              <button type="button" className="rig-env__document" title={d.edition.nomDocument} onClick={() => lire(cleFeuille(choisie, d))}>
                {d.titre}{d.edition.nouvelle && <em>nouvelle</em>}
              </button>
              <Retirer pli={d} plan={plan} />
            </li>
          ))}
          {choisie.retires.map((d) => (
            <li key={d.ligne} data-retire>
              <span className="rig-env__document" title={d.edition.nomDocument}>{d.titre}</span>
              <button type="button" className="rig-env__lien" aria-label={`Rétablir ${d.titre}`} onClick={() => plan('editionRetablir', { ligne: d.ligne })}>Rétablir</button>
            </li>
          ))}
        </ol>
      )}
      {plat && choisie && lu && (
        <Lecture enveloppe={choisie} pli={lu} aussi={pleines.filter((e) => e !== choisie && e.documents.some((d) => d.edition.nomDocument === lu.edition.nomDocument))} choisir={choisir} />
      )}
      {/* Le vrai document, sur la page entiere (ou sous la lecture, a plat) ; son motif quand il n'y en a pas. */}
      {choisie && lu && <Apercu key={cleFeuille(choisie, lu)} edition={lu.edition} titre={lu.titre} />}

      <div className="rig-env__bas">
        {choisie && lu && (
          <>
            <button type="button" className="rig-env__pastille" autoFocus onClick={() => lire(null)}>{FERMER}Reposer</button>
            <button type="button" className="rig-env__pastille" onClick={() => ouvrirDocument(lu)}>{OUVRIR}{produit(lu.edition) === null ? 'Modifier dans le tableau' : 'Ouvrir'}</button>
            {lu.edition.nonSupprimable === null
              ? <button type="button" className="rig-env__pastille" data-ko onClick={() => { plan('editionSupprimer', { ligne: lu.ligne }); lire(null) }}>{CORBEILLE}Retirer</button>
              : <span className="rig-env__pastille" aria-disabled="true" title={lu.edition.nonSupprimable}>{CADENAS}Retirer</span>}
          </>
        )}
        {choisie && (
          <button type="button" className="rig-env__cacheter" aria-disabled={!peutCacheter} title={choisie.erreurs.length > 0 ? 'À régler avant de cacheter' : undefined} onClick={sceller}>
            Cacheter<kbd aria-hidden="true">Entrée</kbd>
          </button>
        )}
      </div>
      {!choisie && !partie && (
        <aside className="rig-env__fini" aria-label="Toutes les enveloppes sont cachetées">
          <h3>Tout est cacheté</h3>
          <p>Cliquez « Envoyer » pour les faire partir ensemble.</p>
        </aside>
      )}
      {partie && arrivee && (
        <div className="rig-env__parties" role="status">
          <b>{avis ?? 'Éditions envoyées'}</b>
          <button type="button" className="rig-env__cacheter" onClick={revoir}>Revoir les enveloppes</button>
        </div>
      )}
      <p className="rig-env__mot" role="status">{mot}</p>
    </div>
  )
}

/** L'adresse d'une enveloppe des listes, ecrite comme sur une vraie ; la scene la pose sur l'enveloppe et dit comment l'ecrire : en
 *  entier (data-ecrit="plein"), par son bas, ou au dos d'une cachetee (data-dos). En entier, elle passe sous la vignette d'une
 *  recommandee, que le recto porte (data-vignette). */
function Adresse({ enveloppe: e, cachetee }: { enveloppe: Enveloppe, cachetee: boolean }) {
  const n = e.documents.length
  return (
    <div className="rig-env__nom" data-nom={e.cle} data-vignette={e.mode === 'lr' || e.mode === 'lrar' || undefined} hidden>
      <div className="rig-env__nom-a">
        <b className={'rig-env__nom-n' + (e.nom.length > 34 ? ' rig-env__nom-n--long' : '')} data-vide={e.nom.trim() === '' || undefined}>{nommer(e)}</b>
        <span className="rig-env__nom-l">{lignes(e).map((l, i) => <span key={i}>{l}</span>)}</span>
        {!cachetee && (
          <span className="rig-env__nom-i">
            {e.erreurs.length > 0 ? <em>{ALERTE}à régler</em> : <span className="rig-env__nom-d">{documents(n)}</span>}
            <span className="rig-env__nom-c">{FEUILLE}{n}</span>
          </span>
        )}
      </div>
    </div>
  )
}

/** L'etiquette collee sur l'enveloppe ouverte : a qui, par ou elle part, ce qui l'empeche de partir ; a cote, les timbres de l'impression.
 *  `posee` : la scene la pose sur l'enveloppe (sinon, elle se montre a plat). */
function Etiquette({ enveloppe: e, posee, plat, modeles, plan, changerMode, versTableau }:
  { enveloppe: Enveloppe, posee: boolean, plat: boolean, modeles: readonly EntreeCatalogue[], plan: GestePlan, changerMode: (mode: string) => void, versTableau: () => void }) {
  const long = e.nom.length > 42 ? 'rig-env__tres-long' : e.nom.length > 24 ? 'rig-env__long' : undefined, adresse = lignes(e)
  const vers = e.canaux.filter((c) => c.code !== 'imp')
  return (
    <aside className="rig-env__etiquette" aria-label="Enveloppe ouverte" data-etiquette={posee ? e.cle : undefined} data-libre={posee ? undefined : ''} hidden={posee}>
      <div className="rig-env__etiq">
        <h3 className={long} data-vide={e.nom.trim() === '' || undefined}>{nommer(e)}</h3>
        {e.qualite !== null && <p className="rig-env__qualite">{e.qualite}</p>}
        {adresse.length > 0 && <p className="rig-env__adresse">{adresse.map((l, i) => <span key={i}>{l}</span>)}</p>}
        {e.documents.length > 0 && e.canaux.length === 0 && <p className="rig-env__alerte">{ALERTE}Aucun envoi coché : rien ne partira.</p>}
        {vers.length > 0 && (
          <ul className="rig-env__canaux">
            {vers.map(({ code, cibles }) => {
              const c = CANAUX.find((x) => x.code === code)!
              return (
                <li key={code} data-erreur={e.erreurs.some((x) => x.canal === code) || undefined} title={[c.nom, ...cibles].join('\n')}>
                  {c.icone}<span>{cibles[0] ?? c.nom}{cibles.length > 1 && ` + ${cibles.length - 1}`}</span>
                </li>
              )
            })}
          </ul>
        )}
        <Erreurs enveloppe={e} modeles={modeles} plan={plan} versTableau={versTableau} />
        {e.documents.length === 0 && <p>Plus aucun document : rien ne partira vers ce destinataire.</p>}
      </div>
      <div className="rig-env__etiq-cote">
        {e.mode !== null && (
          <div className="rig-env__timbres" role="radiogroup" aria-label="Envoi de l'impression">
            {MODES.map((m) => (
              <button key={m.code} type="button" role="radio" aria-checked={e.mode === m.code} disabled={e.modeFige !== null}
                      title={[m.titre, e.modeFige].filter(Boolean).join('\n')} onClick={() => changerMode(m.code)}><span><b>{m.nom}</b></span></button>
            ))}
          </div>
        )}
        <button type="button" className="rig-env__lien" onClick={versTableau}>Modifier dans le tableau</button>
        {!plat && e.retires.length > 0 && (
          <button type="button" className="rig-env__lien" onClick={() => { for (const d of e.retires) plan('editionRetablir', { ligne: d.ligne }) }}>
            {e.retires.length > 1 ? `Remettre les ${e.retires.length} documents retirés` : 'Remettre le document retiré'}
          </button>
        )}
      </div>
    </aside>
  )
}

/** Ce qui empeche d'envoyer. Un courriel sans modele se regle ici, pour tous les documents en faute ; le reste, dans le tableau. */
function Erreurs({ enveloppe: e, modeles, plan, versTableau }: { enveloppe: Enveloppe, modeles: readonly EntreeCatalogue[], plan: GestePlan, versTableau: () => void }) {
  if (e.erreurs.length === 0) return null
  const sansModele = modeles.length === 0 ? [] : e.erreurs.filter((x) => {
    const d = e.documents.find((y) => y.ligne === x.ligne)?.edition.detail
    return x.canal === 'mel' && (d?.courriel ?? '').trim() !== '' && (d?.modeleCourriel ?? '') === ''
  })
  return (
    <div className="rig-env__erreurs" role="alert">
      {[...new Set(e.erreurs.map((x) => x.message))].map((m) => <p key={m}>{ALERTE}{m}</p>)}
      {sansModele.length > 0 && (
        <select value="" aria-label="Modèle du courriel" onChange={(ev) => { for (const x of sansModele) plan('editionModifier', { ligne: x.ligne, canal: 'mel', modele: ev.target.value }) }}>
          <option value="" disabled>Choisir le modèle…</option>
          {modeles.map((m) => <option key={m.valeur} value={m.valeur}>{m.detail && m.detail !== m.valeur ? `${m.valeur} — ${m.detail}` : m.valeur}</option>)}
        </select>
      )}
      {sansModele.length < e.erreurs.length && <button type="button" onClick={versTableau}>Corriger dans le tableau</button>}
    </div>
  )
}

/** La corbeille d'un document ; un cadenas et son motif quand RIG v2 refuse de le retirer. */
function Retirer({ pli: d, plan }: { pli: DocumentPlie, plan: GestePlan }) {
  if (d.edition.nonSupprimable !== null) return <span className="rig-env__verrou" role="img" aria-label={`${d.titre} ne se retire pas`} title={d.edition.nonSupprimable}>{CADENAS}</span>
  return <button type="button" className="rig-env__retirer" title="Retirer ce document" aria-label={`Retirer ${d.titre}`} onClick={() => plan('editionSupprimer', { ligne: d.ligne })}>{CORBEILLE}</button>
}

/** A plat, un document lu : ce que l'edition en dit, et qui d'autre le recoit. Dans la scene, c'est la page entiere. */
function Lecture({ enveloppe, pli: d, aussi, choisir }: { enveloppe: Enveloppe, pli: DocumentPlie, aussi: readonly Enveloppe[], choisir: (cle: string) => void }) {
  const e = d.edition, partent = CANAUX.map((c) => ({ c, ...etatCanal(e, c.code) })).filter((x) => x.coche)
  return (
    <aside className="rig-env__lecture" aria-label={d.titre}>
      <h3>{d.titre}</h3>
      {d.suite && <p>{d.suite}</p>}
      <p>Dans l'enveloppe de <b>{nommer(enveloppe)}</b></p>
      <dl>
        {partent.map(({ c, valeur }) => (
          <div key={c.code}>
            <dt>{c.icone}{c.nom}</dt>
            <dd>{[c.code === 'imp' && `×${e.exemplaires}, ${nomMode(e)}`, valeur, c.code === 'mel' && e.detail?.modeleCourriel && `modèle ${e.detail.modeleCourriel}`].filter(Boolean).join(' · ') || 'coché'}</dd>
          </div>
        ))}
        {partent.length === 0 && <div><dt>Envoi</dt><dd>aucun canal coché</dd></div>}
      </dl>
      {aussi.length > 0 && (
        <div className="rig-env__aussi">Aussi envoyé à
          {aussi.map((x) => <button key={x.cle} type="button" className="rig-env__lien" onClick={() => choisir(x.cle)}>{nommer(x)}</button>)}
        </div>
      )}
      {produit(e) === null && <p className="rig-env__note">Page schématique : son en-tête et son envoi sont ceux de l'édition, pas le texte du courrier.</p>}
    </aside>
  )
}

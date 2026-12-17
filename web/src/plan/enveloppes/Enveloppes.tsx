// LE MODE « ENVELOPPES » DU PANNEAU DES EDITIONS (/draft conv-2687, 17/12/2026 : « implémenter le 1 en gardant l'ancien tableau
// d'édition avec switch de mode »). Une enveloppe par destinataire passe sous la lumiere avec ses documents ; on reste appuye, elle se
// ferme, la cire coule, le sceau frappe, et la suivante vient. React pose les textes, les boutons et l'etat ; scene.ts dessine, et ne
// se charge qu'ici (import()). Sans WebGL, les memes textes et boutons se montrent a plat (data-plat), et un clic cachette.
//
// CACHETER EST UN REPERE de relecture : rien ne part au C#. Les vrais changements (mode d'envoi, modele du courriel, document retire)
// sont les gestes du tableau, sur les memes lignes ; « Envoyer » est celui de la barre. Les enveloppes ne s'envolent que si l'envoi a
// REUSSI (`envois`, que le C# compte) : jamais sur la demonstration, ou rien ne part.

import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from 'react'
import { CANAUX, etatCanal, MODES, trait } from '../canauxEdition'
import type { EditionErreur, EditionFigee, GestePlan, LigneEdition } from '../types'
import type { EntreeCatalogue } from '../../composants/ChampSuggere'
import { aRelire, cachetees, cacheter, enLumiere, enveloppes, ouvrir, RELEVE_VIDE, type DocumentPlie, type Enveloppe, type Releve } from './modele'
import type { SceneEnveloppes, VueScene } from './scene'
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
const GAUCHE = dessin(<path d="M15 5l-7 7 7 7"></path>), DROITE = dessin(<path d="m9 5 7 7-7 7"></path>)
const CORBEILLE = dessin(<path d="M4 7h16M9.5 7V4.5h5V7M6.5 7l1 13h9l1-13M10 11v5.5M14 11v5.5"></path>)
const CADENAS = dessin(<><rect x="5" y="11" width="14" height="9" rx="2"></rect><path d="M8 11V8a4 4 0 0 1 8 0v3"></path></>)
const ALERTE = dessin(<path d="M12 3 22 20H2zM12 10v4M12 17v.5"></path>)

const nomMode = (e: LigneEdition) => MODES.find((m) => m.code === (e.modeEnvoi ?? 'simple'))!.nom
const cleFeuille = (e: Enveloppe, d: DocumentPlie) => `${e.cle}|${d.ligne}|${d.titre}`
/** « Impression ×1 · LRAR · Coffre-fort » : ce que le pied d'une feuille dit de son envoi. */
function envoi(e: LigneEdition): string {
  const canaux = CANAUX.filter((c) => etatCanal(e, c.code).coche)
    .map((c) => c.code === 'imp' ? `Impression ×${e.exemplaires} · ${nomMode(e)}` : c.nom)
  return canaux.length > 0 ? canaux.join(' · ') : 'Aucun envoi coché'
}

export function Enveloppes({ editions, erreurs, figees, modeles, affaire, releve, poserReleve, envois, avis, plan, versTableau, children }: Proprietes) {
  const racine = useRef<HTMLDivElement>(null)
  const scene = useRef<SceneEnveloppes | null>(null)
  const [plat, aplatir] = useState(sansWebGL)
  const [prete, annoncer] = useState(false)
  const [lue, lire] = useState<string | null>(null)
  const [partie, partir] = useState(false)
  const [arrivee, arriver] = useState(false)
  const [mot, dire] = useState<string | null>(null)

  const toutes = useMemo(() => enveloppes(editions, erreurs, figees), [editions, erreurs, figees])
  const pleines = toutes.filter((e) => e.documents.length > 0), pile = cachetees(toutes, releve)
  const choisie = partie ? null : enLumiere(toutes, releve), file = aRelire(toutes, releve, choisie?.cle ?? null).filter((e) => e !== choisie)
  const lu = choisie?.documents.find((d) => cleFeuille(choisie, d) === lue) ?? null

  // Ce que la scene dessine ; la cle evite de la reveiller pour un rendu qui ne change rien a l'image.
  const vue: VueScene = {
    enveloppes: pleines.map((e) => ({ cle: e.cle, recto: { adresse: e.adresse, mode: e.mode, numerique: e.numerique, affaire }, erreur: e.erreurs.length > 0 })),
    feuilles: choisie?.documents.map((d) => ({
      cle: cleFeuille(choisie, d), page: { titre: d.titre, suite: d.suite, destinataire: choisie.nom, envoi: envoi(d.edition), affaire },
    })) ?? [],
    choisie: choisie && choisie.documents.length > 0 ? choisie.cle : null,
    file: file.map((e) => e.cle), pile: partie ? pleines.map((e) => e.cle) : pile, lue: lu && choisie ? cleFeuille(choisie, lu) : null, partie,
  }
  const cleVue = JSON.stringify(vue)

  // La scene est creee une fois ; ce qu'elle annonce s'applique toujours au dernier etat.
  const sceller = (cle: string) => {
    poserReleve(cacheter(toutes, releve, cle))
    dire(`${toutes.find((e) => e.cle === cle)?.nom ?? cle} : enveloppe cachetée`)
  }
  const dernier = useRef(sceller)
  useEffect(() => { dernier.current = sceller })
  useEffect(() => {
    if (plat) return
    let parti = false
    void import('./scene').then(({ creerScene }) => {
      if (parti || !racine.current) return
      scene.current = creerScene(racine.current, { cachetee: (cle) => dernier.current(cle), relachee: () => dire("Restez appuyé jusqu'au coup de sceau") })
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
    }
  }, [plat])
  useEffect(() => { if (prete) scene.current?.montrer(JSON.parse(cleVue) as VueScene) }, [prete, cleVue])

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

  const choisir = (cle: string) => { lire(null); poserReleve(ouvrir(releve, cle)) }
  const suivante = () => { if (file[0]) choisir(file[0].cle) }
  const precedente = () => { const e = file.at(-1); if (e) choisir(e.cle) }
  const peutCacheter = () => {
    if (!choisie || choisie.documents.length === 0) return false
    if (choisie.erreurs.length > 0) { dire('À régler avant de cacheter'); return false }
    return true
  }
  const tenir = (appuye: boolean) => { if (!appuye || peutCacheter()) scene.current?.tenir(appuye) }
  // Rester appuye, a la souris ou au clavier ; a plat, ou par un clic sans souris (lecteur d'ecran), un geste suffit.
  const appui = {
    onPointerDown: (e: PointerEvent) => { if (e.button === 0) { e.currentTarget.setPointerCapture?.(e.pointerId); tenir(true) } },
    onPointerUp: () => tenir(false),
    onLostPointerCapture: () => tenir(false),
    onKeyDown: (e: KeyboardEvent) => { if ((e.key === ' ' || e.key === 'Enter') && !plat) { e.preventDefault(); if (!e.repeat) tenir(true) } },
    onKeyUp: () => tenir(false),
    onBlur: () => tenir(false),
    onClick: (e: { detail: number }) => { if ((plat || e.detail === 0) && peutCacheter() && choisie) sceller(choisie.cle) },
  }
  const clavier = (e: KeyboardEvent) => {
    const libre = lue === null && !(e.target instanceof HTMLSelectElement)
    if (e.key === 'Escape' && lue !== null) lire(null)
    else if (e.key === 'ArrowRight' && libre) suivante()
    else if (e.key === 'ArrowLeft' && libre) precedente()
    else return
    e.stopPropagation()
    e.preventDefault()
  }
  const changerMode = (mode: string) => {
    for (const d of choisie?.documents ?? []) if (d.edition.imprimer && (d.edition.modeEnvoi ?? 'simple') !== mode) plan('editionModifier', { ligne: d.ligne, canal: 'imp', mode })
  }

  const compte = <p className="rig-env__compte">{`${pile.length} sur ${pleines.length} ${pile.length > 1 ? 'cachetées' : 'cachetée'}`}</p>
  return (
    <div className="rig-env" ref={racine} data-plat={plat || undefined} onKeyDown={clavier}>
      <style>{styles}</style>
      <canvas aria-hidden="true" />
      {!plat && (
        <div className="rig-env__zones" aria-hidden="true">
          {pleines.map((e) => <button key={e.cle} type="button" tabIndex={-1} hidden data-env={e.cle} title={e.nom} onClick={() => { if (e !== choisie) choisir(e.cle) }} />)}
          {choisie?.documents.map((d) => {
            const cle = cleFeuille(choisie, d)
            return <button key={cle} type="button" tabIndex={-1} hidden data-feuille={cle} title={`${d.titre} — ${lue === cle ? 'reposer' : 'lire en grand'}`} onClick={() => lire(lue === cle ? null : cle)} />
          })}
          <button type="button" tabIndex={-1} hidden data-sceau title="Rester appuyé pour cacheter" {...appui} />
        </div>
      )}
      <div className="rig-env__choix">{children}</div>

      {choisie && !lu && (
        <aside className="rig-env__fiche" aria-label="Enveloppe ouverte" key={choisie.cle}>
          <div className="rig-env__jetons">
            {pleines.map((e) => (
              <button key={e.cle} type="button" data-env-liste={e.cle} title={e.nom} aria-label={`${e.nom}${pile.includes(e.cle) ? ', cachetée' : ''}${e.erreurs.length > 0 ? ', à régler' : ''}`}
                      aria-current={e === choisie ? 'true' : undefined} data-etat={pile.includes(e.cle) ? 'cachetee' : e.erreurs.length > 0 ? 'erreur' : undefined}
                      onClick={() => choisir(e.cle)}></button>
            ))}
          </div>
          {compte}
          <h3>{choisie.nom}</h3>
          {choisie.qualite !== null && <p>{choisie.qualite}</p>}
          <Canaux enveloppe={choisie} changerMode={changerMode} />
          <Erreurs enveloppe={choisie} modeles={modeles} plan={plan} versTableau={() => versTableau(choisie.cle)} />
          <ol className="rig-env__documents">
            {choisie.documents.map((d) => (
              <li key={d.ligne}>
                <button type="button" className="rig-env__document" data-feuille-liste={cleFeuille(choisie, d)} title={d.edition.nomDocument} onClick={() => lire(cleFeuille(choisie, d))}>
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
          {choisie.documents.length === 0 && <p>Plus aucun document : rien ne partira vers ce destinataire.</p>}
          <button type="button" className="rig-env__lien" onClick={() => versTableau(choisie.cle)}>Modifier dans le tableau</button>
        </aside>
      )}
      {choisie && !lu && (
        <div className="rig-env__bas">
          <button type="button" className="rig-env__rond" aria-label="Enveloppe précédente" title="Enveloppe précédente" disabled={file.length === 0} onClick={precedente}>{GAUCHE}</button>
          <button type="button" className="rig-env__bouton rig-env__bouton--or rig-env__tenir" aria-disabled={choisie.documents.length === 0} {...appui}>
            <i></i><span>{plat ? 'Cacheter' : 'Rester appuyé pour cacheter'}</span>
          </button>
          <button type="button" className="rig-env__rond" aria-label="Enveloppe suivante" title="Enveloppe suivante" disabled={file.length === 0} onClick={suivante}>{DROITE}</button>
        </div>
      )}
      {choisie && lu && (
        <Lecture enveloppe={choisie} pli={lu} aussi={pleines.filter((e) => e !== choisie && e.documents.some((d) => d.edition.nomDocument === lu.edition.nomDocument))}
                 fermer={() => lire(null)} choisir={choisir} plan={plan} />
      )}
      {!choisie && !partie && (
        <aside className="rig-env__fiche" aria-label="Toutes les enveloppes sont cachetées">
          <div className="rig-env__jetons">
            {pleines.map((e) => <button key={e.cle} type="button" data-env-liste={e.cle} data-etat="cachetee" title={`Rouvrir : ${e.nom}`} aria-label={`Rouvrir ${e.nom}`} onClick={() => choisir(e.cle)}></button>)}
          </div>
          {compte}
          <h3>Tout est cacheté</h3>
          <p>Cliquez « Envoyer » pour les faire partir ensemble.</p>
        </aside>
      )}
      {partie && arrivee && (
        <div className="rig-env__parties" role="status">
          <b>{avis ?? 'Éditions envoyées'}</b>
          <button type="button" className="rig-env__bouton rig-env__bouton--or" onClick={revoir}>Revoir les enveloppes</button>
        </div>
      )}
      <p className="rig-env__mot" role="status">{mot}</p>
    </div>
  )
}

/** Comment l'enveloppe part : ses canaux et leurs cibles ; l'impression porte le choix Simple · LR · LRAR, pour tous ses documents. */
function Canaux({ enveloppe: e, changerMode }: { enveloppe: Enveloppe, changerMode: (mode: string) => void }) {
  if (e.documents.length === 0) return null
  if (e.canaux.length === 0) return <p className="rig-env__alerte">{ALERTE}Aucun envoi coché : rien ne partira.</p>
  return (
    <ul className="rig-env__canaux">
      {e.canaux.map(({ code, cibles }) => {
        const c = CANAUX.find((x) => x.code === code)!
        return (
          <li key={code} data-erreur={e.erreurs.some((x) => x.canal === code) || undefined} title={[c.nom, ...cibles].join('\n')}>
            {c.icone}
            {code === 'imp' ? (
              <span className="rig-env__modes" role="radiogroup" aria-label="Envoi de l'impression">
                {MODES.map((m) => (
                  <button key={m.code} type="button" role="radio" aria-checked={e.mode === m.code} disabled={e.modeFige !== null}
                          title={[m.titre, e.modeFige].filter(Boolean).join('\n')} onClick={() => changerMode(m.code)}>{m.nom}</button>
                ))}
              </span>
            ) : <span>{cibles[0] ?? c.nom}{cibles.length > 1 && ` + ${cibles.length - 1}`}</span>}
          </li>
        )
      })}
    </ul>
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
      {sansModele.length < e.erreurs.length && <button type="button" className="rig-env__bouton" onClick={versTableau}>Corriger dans le tableau</button>}
    </div>
  )
}

/** La corbeille d'un document ; un cadenas et son motif quand RIG v2 refuse de le retirer. */
function Retirer({ pli: d, plan, apres }: { pli: DocumentPlie, plan: GestePlan, apres?: () => void }) {
  if (d.edition.nonSupprimable !== null) return <span className="rig-env__verrou" role="img" aria-label={`${d.titre} ne se retire pas`} title={d.edition.nonSupprimable}>{CADENAS}</span>
  return (
    <button type="button" className="rig-env__retirer" title="Retirer ce document" aria-label={`Retirer ${d.titre}`}
            onClick={() => { plan('editionSupprimer', { ligne: d.ligne }); apres?.() }}>{CORBEILLE}</button>
  )
}

/** Un document lu en grand : ce que l'edition en dit, et qui d'autre le recoit. */
function Lecture({ enveloppe, pli: d, aussi, fermer, choisir, plan }:
  { enveloppe: Enveloppe, pli: DocumentPlie, aussi: readonly Enveloppe[], fermer: () => void, choisir: (cle: string) => void, plan: GestePlan }) {
  const e = d.edition, partent = CANAUX.map((c) => ({ c, ...etatCanal(e, c.code) })).filter((x) => x.coche)
  return (
    <aside className="rig-env__lecture" aria-label={d.titre}>
      <h3>{d.titre}</h3>
      {d.suite && <p>{d.suite}</p>}
      <p>Dans l'enveloppe de <b>{enveloppe.nom}</b></p>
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
          {aussi.map((x) => <button key={x.cle} type="button" className="rig-env__lien" onClick={() => choisir(x.cle)}>{x.nom}</button>)}
        </div>
      )}
      <p className="rig-env__note">Page schématique : son en-tête et son envoi sont ceux de l'édition, pas le texte du courrier.</p>
      <div className="rig-env__gestes">
        <button type="button" className="rig-env__bouton rig-env__bouton--or" autoFocus onClick={fermer}>Reposer</button>
        <Retirer pli={d} plan={plan} apres={fermer} />
      </div>
    </aside>
  )
}

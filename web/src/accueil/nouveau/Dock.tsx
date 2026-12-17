// LE DOCK du nouvel accueil et ses DEUX VOLETS (/draft conv-2680, 17/12/2026, version « Les volets »). Une pastille par
// operation, cernee de ce qui y attend ; elle grossit sous la souris et ouvre deux volets : ses ecrans d'un cote, ce qui
// attend dans l'ecran vise de l'autre. Aller a un ecran ne passe donc plus par ses cartes.
//
//   survol ou fleches haut et bas   ouvre les volets, vise un ecran
//   molette                         passe d'un ecran a l'autre sans quitter la pastille
//   clic sur la pastille            ouvre l'ecran vise ; sans ecran vise, montre le groupe en cartes
//   clic dans un volet              ouvre l'ecran, ou directement un type de dossiers
//
// La loupe et la place des volets s'ecrivent a meme les elements : rien ne se redessine a chaque pas de souris.

import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type FocusEvent, type KeyboardEvent, type PointerEvent } from 'react'
import { IconeMenu } from '../IconeMenu'
import type { NouvelAccueilVue } from '../types'
import { TEINTE_ETAT } from './geometrie'
import { boutonsOperations, cartesDe, compte, etats, insecable, onglets, somme, type Action, type BoutonOperation, type CarteAccueil, type Morceau } from './groupes'

/** Le temps d'arret qui ouvre un bouton, qui passe au suivant volets ouverts, et celui qui les referme. */
const OUVRIR = 90, CHANGER = 60, FERMER = 280
/** De combien grossit la pastille sous la souris, et sur quelle largeur ses voisines la suivent (en diametres de pastille). */
const LOUPE = .6, PORTEE = 1.78
/** Un cran de molette vaut 100 ; un pave tactile envoie de petits pas qui s'additionnent. */
const CRAN = 60
/** Au-dela, les types les moins pressants du volet se reunissent en une ligne. */
const TYPES_AU_PLUS = 5
const borner = (min: number, x: number, max: number) => Math.min(max, Math.max(min, x))

/** L'anneau d'une pastille : une part par etat, le plus pressant d'abord. */
function Cerne({ morceaux }: { morceaux: Morceau[] }) {
  const total = somme(morceaux), parts = etats(morceaux)
  let debut = 0
  return (
    <svg className="na-cerne" viewBox="0 0 32 32" fill="none" aria-hidden="true">
      <circle cx="16" cy="16" r="14.6" />
      {parts.map(([gravite, nombre]) => {
        const part = nombre / total * 100, trait = Math.max(.7, part - (parts.length > 1 ? 1 : 0)), depuis = debut
        debut += part
        return <circle key={gravite} className={`na-${TEINTE_ETAT[gravite]}`} cx="16" cy="16" r="14.6" pathLength={100} strokeDasharray={`${trait} 100`} strokeDashoffset={-depuis} />
      })}
    </svg>
  )
}

/** Le compteur, a la teinte de l'etat le plus pressant. */
const Nombre = ({ morceaux }: { morceaux: Morceau[] }) => <b className={`na-${TEINTE_ETAT[etats(morceaux)[0]?.[0] ?? 1]}`}>{somme(morceaux)}</b>

/** « Procédures collectives » tient sur deux lignes, « Dossiers RCS » sur une. */
function Nom({ nom }: { nom: string }) {
  const i = nom.length > 13 ? nom.indexOf(' ') : -1
  return <span>{i < 0 ? nom : <>{nom.slice(0, i)} <br />{nom.slice(i + 1)}</>}</span>
}

/** Le second volet : ce qui attend dans l'ecran vise ; pour une operation de la comptabilite, ses ecrans. */
function Detail({ vue, ligne, faire }: { vue: NouvelAccueilVue, ligne: CarteAccueil, faire: (a: Action) => void }) {
  const { action, morceaux } = ligne, ecrans = action && 'groupe' in action ? cartesDe(vue, action.groupe) : null
  const types = morceaux.length > TYPES_AU_PLUS ? morceaux.slice(0, TYPES_AU_PLUS - 1) : morceaux, reste = morceaux.slice(types.length)
  return (
    <div className="na-volet" aria-live="polite">
      <header>
        <i><IconeMenu {...ligne.icone} classe="na-icone" /></i>
        <div><strong>{ligne.nom}</strong><small>{ligne.detail}</small></div>
      </header>
      {morceaux.length > 0 && (
        <>
          <p className="na-volet__total"><b>{ligne.nombre}</b> en attente</p>
          <span className="na-jauge" aria-hidden="true">{etats(morceaux).map(([g, n]) => <i key={g} className={`na-${TEINTE_ETAT[g]}`} style={{ flexGrow: n }} />)}</span>
          <div className="na-volet__lignes">
            {types.map((m) => (
              <button key={m.id} type="button" className={`na-${TEINTE_ETAT[m.gravite]}`} onClick={() => faire({ geste: 'alerte', valeur: m.id })}><i /><span>{insecable(m.nom)}</span><b>{m.nombre}</b></button>
            ))}
            {reste.length > 0 && action && <button type="button" onClick={() => faire(action)}><i /><span>{compte(reste.length, 'autre')} {reste.length > 1 ? 'types' : 'type'}</span><b>{somme(reste)}</b></button>}
          </div>
        </>
      )}
      {ecrans
        ? <div className="na-volet__lignes">{ecrans.map((e) => e.action && <button key={e.cle} type="button" onClick={() => faire(e.action!)}><span>{e.nom}</span>{e.morceaux.length > 0 && <Nombre morceaux={e.morceaux} />}</button>)}</div>
        : !morceaux.length && <p>Rien en attente ici.</p>}
      {action && !(ecrans && ecrans.length > 6) && <button type="button" className="na-volet__ouvrir" onClick={() => faire(action)}>{ecrans ? 'Voir les cartes' : 'Ouvrir l\'écran'}</button>}
    </div>
  )
}

export function Dock({ vue, allume, couvert, basculer, agir }: {
  vue: NouvelAccueilVue
  /** Le groupe montre en cartes. */
  allume: string
  /** Un ecran est ouvert par-dessus : les volets se referment. */
  couvert: boolean
  basculer: (groupe: string) => void
  agir: (action: Action) => void
}) {
  const boutons = useMemo(() => boutonsOperations(vue), [vue])
  // `choix` : la ligne visee, -1 tant que rien n'est vise (le clic montre alors les cartes).
  const [ouvert, poser] = useState<{ groupe: string, choix: number } | null>(null)
  const groupe = ouvert?.groupe ?? ''
  const bouton: BoutonOperation | undefined = boutons.find((b) => b.groupe === groupe)
  const lignes = useMemo(() => groupe ? cartesDe(vue, groupe) : [], [vue, groupe])
  const choix = Math.min(ouvert?.choix ?? -1, lignes.length - 1)
  // Rien de vise : le volet montre le premier ecran ou quelque chose attend, sans le choisir.
  const montree = choix >= 0 ? choix : Math.max(0, lignes.findIndex((l) => l.morceaux.length > 0)), ligne = lignes[montree]

  const barre = useRef<HTMLElement>(null), dock = useRef<HTMLDivElement>(null), volets = useRef<HTMLDivElement>(null)
  const attente = useRef(0), souris = useRef({ x: 0, y: 0 })
  /** Le bouton qu'on vient de cliquer ne se rouvre pas sous la souris immobile. */
  const muet = useRef('')
  /** Le bouton qui va s'ouvrir : son temps court depuis l'entree, une main qui tremble ne le relance pas. */
  const prochain = useRef('')
  const renoncer = useCallback(() => { window.clearTimeout(attente.current); prochain.current = '' }, [])
  const attendre = (ms: number, f: () => void, g = '') => { renoncer(); prochain.current = g; attente.current = window.setTimeout(() => { prochain.current = ''; f() }, ms) }

  /** La pastille visee grossit, son nom la suit ; les deux bouts du dock ne bougent pas. `x` null : tout revient. */
  const loupe = useCallback((x: number | null) => {
    const l = [...dock.current?.querySelectorAll<HTMLElement>('.na-touche') ?? []], taille = l[0]?.querySelector<HTMLElement>('.na-touche__rond')?.offsetWidth
    const centres = l.map((b) => b.offsetLeft + b.offsetWidth / 2), largeur = (centres.at(-1) ?? 0) - (centres[0] ?? 0)
    if (!taille || !largeur) return
    const grossis = centres.map((c) => x === null ? 0 : LOUPE * Math.exp(-(((c - x) / taille) ** 2) / PORTEE ** 2))
    const pousses = centres.map((_, i) => grossis.reduce((t, g, j) => t + (j < i ? g : j > i ? -g : 0), 0) * taille * .42), debut = pousses[0]!, pente = (pousses.at(-1)! - debut) / largeur
    l.forEach((b, i) => {
      b.style.transform = x === null ? '' : `translateX(${(pousses[i]! - debut - pente * (centres[i]! - centres[0]!)).toFixed(2)}px)`
      b.querySelector<HTMLElement>('.na-touche__rond')!.style.transform = x === null ? '' : `scale(${(1 + grossis[i]!).toFixed(3)})`
    })
  }, [])

  const fermer = useCallback(() => { renoncer(); poser(null); loupe(null) }, [loupe, renoncer])
  const viser = (rang: number) => poser((o) => o && { ...o, choix: rang })
  const faire = (action: Action) => { muet.current = groupe; fermer(); agir(action) }
  useEffect(() => renoncer, [renoncer])
  useEffect(() => { if (couvert) fermer() }, [couvert, fermer])

  const nombre = lignes.length
  const choisir = useCallback((sens: 1 | -1) => poser((o) => o && nombre ? { ...o, choix: o.choix < 0 ? (sens > 0 ? 0 : nombre - 1) : (o.choix + sens + nombre) % nombre } : o), [nombre])
  // La molette : un ecouteur a nous, celui de React ne peut pas retenir le defilement.
  useEffect(() => {
    const element = barre.current
    if (!groupe || !element) return
    let pas = 0
    const tourner = (e: WheelEvent) => {
      if (e.ctrlKey) return
      e.preventDefault()
      pas += e.deltaMode ? e.deltaY * 34 : e.deltaY
      if (Math.abs(pas) < CRAN) return
      choisir(pas < 0 ? 1 : -1)
      pas = 0
    }
    element.addEventListener('wheel', tourner, { passive: false })
    return () => element.removeEventListener('wheel', tourner)
  }, [groupe, choisir])

  /** Les volets au-dessus de leur pastille, le detail du cote ou il y a la place ; les onglets qu'elle toucherait s'effacent. */
  const rang = boutons.findIndex((b) => b.groupe === groupe)
  useLayoutEffect(() => {
    const p = volets.current, b = dock.current?.querySelectorAll<HTMLElement>('.na-touche')[rang], element = barre.current
    if (!p || !b || !element) return
    const liste = p.querySelector<HTMLElement>('.na-ecrans')!.offsetWidth, total = p.offsetWidth, place = element.clientWidth, centre = b.offsetLeft + b.offsetWidth / 2
    const u = b.querySelector<HTMLElement>('.na-touche__rond')!.offsetWidth / 2.75, droite = centre < place * .565
    const gauche = borner(0, centre - liste / 2 - (droite ? 0 : total - liste), place - total)
    p.dataset.cote = droite ? 'droite' : 'gauche'
    p.style.left = `${gauche}px`
    p.style.setProperty('--na-bec', `${borner(u * 1.6, centre - gauche, total - u * 1.6)}px`)
    element.style.setProperty('--na-visee', `${centre}px`)
    const touches = [...element.querySelectorAll<HTMLElement>('.na-onglets button')].filter((o) => o.offsetLeft < centre + u * 5 && o.offsetLeft + o.offsetWidth > centre - u * 4)
    for (const o of touches) o.classList.add('na-onglet--efface')
    return () => { for (const o of touches) o.classList.remove('na-onglet--efface') }
  }, [rang, lignes])

  const suivre = (e: PointerEvent<HTMLDivElement>) => {
    const g = (e.target as Element).closest<HTMLElement>('.na-touche')?.dataset.groupe, dx = e.clientX - souris.current.x, dy = e.clientY - souris.current.y
    souris.current = { x: e.clientX, y: e.clientY }
    loupe(e.clientX - e.currentTarget.getBoundingClientRect().left)
    if (!g || g === groupe || g === muet.current) return renoncer()
    muet.current = ''
    // La souris monte vers les volets : elle frole d'autres pastilles sans les ouvrir.
    if (groupe && dy < 0 && -dy > Math.abs(dx) * .8) return renoncer()
    if (g !== prochain.current) attendre(groupe ? CHANGER : OUVRIR, () => poser({ groupe: g, choix: -1 }), g)
  }
  const parcourir = (e: PointerEvent<HTMLDivElement>) => {
    const r = (e.target as Element).closest<HTMLElement>('[data-rang]')?.dataset.rang, cote = Math.abs(e.clientX - souris.current.x) > 1.6 * Math.abs(e.clientY - souris.current.y)
    souris.current = { x: e.clientX, y: e.clientY }
    // La souris file de cote, vers le detail : il ne change pas en route.
    if (r !== undefined && Number(r) !== choix && !(cote && choix >= 0)) viser(Number(r))
  }
  const auClavier = (e: FocusEvent<HTMLDivElement>) => {
    const b = (e.target as Element).closest<HTMLElement>('.na-touche')
    if (!b || !b.matches(':focus-visible')) return
    loupe(b.offsetLeft + b.offsetWidth / 2)
    poser({ groupe: b.dataset.groupe!, choix: -1 })
  }
  const touche = (e: KeyboardEvent<HTMLElement>) => {
    if (e.key === 'Escape' && ouvert) { e.stopPropagation(); fermer() }
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return
    const g = (e.target as Element).closest<HTMLElement>('.na-touche')?.dataset.groupe
    if (!ouvert && !g) return
    e.preventDefault()
    if (ouvert) choisir(e.key === 'ArrowUp' ? 1 : -1)
    else poser({ groupe: g!, choix: 0 })
  }
  const cliquer = (g: string) => {
    const action = g === groupe && choix >= 0 ? lignes[choix]?.action : undefined
    muet.current = g
    fermer()
    if (action) agir(action)
    else basculer(g)
  }

  return (
    <nav ref={barre} className={'na-barre' + (bouton ? ' na-barre--ouverte' : '')} aria-label="Groupes de l'accueil" onKeyDown={touche}
         onPointerEnter={renoncer} onPointerLeave={() => { muet.current = ''; loupe(null); attendre(FERMER, fermer) }}
         onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) fermer() }}>
      <span className="na-barre__voile" aria-hidden="true" />
      <div className="na-onglets">
        {onglets(vue).map((o) => (
          <button key={o.groupe} type="button" aria-pressed={allume === o.groupe} onClick={() => basculer(o.groupe)}><span>{o.nom}</span><b>{o.nombre}</b></button>
        ))}
      </div>
      <div ref={dock} className="na-dock" onPointerMove={suivre} onFocus={auClavier}>
        {boutons.map((b) => (
          <button key={b.groupe} type="button" data-groupe={b.groupe} className={`na-touche na-teinte--${b.domaine}${b.groupe === groupe ? ' na-touche--visee' : ''}`}
                  aria-pressed={allume === b.groupe} aria-expanded={b.groupe === groupe} onClick={() => cliquer(b.groupe)}>
            <i className="na-touche__rond">
              <Cerne morceaux={b.morceaux} />
              {b.operation ? <IconeMenu operation={b.operation} classe="na-icone" /> : <IconeMenu dessin="calculatrice" classe="na-icone" />}
              {b.morceaux.length > 0 && <b>{somme(b.morceaux)}</b>}
            </i>
            <Nom nom={b.nom} />
          </button>
        ))}
      </div>
      {bouton && ligne && (
        <div ref={volets} className={`na-volets na-teinte--${bouton.domaine}`} role="group" aria-label={`Écrans de ${bouton.nom}`}>
          <div className="na-ecrans" onPointerMove={parcourir}>
            <button type="button" className="na-ecrans__titre" title="Voir les cartes" onClick={() => faire({ groupe: bouton.groupe })}>
              <strong>{bouton.nom}</strong>
              <span>{bouton.morceaux.length ? `${somme(bouton.morceaux)} en attente` : compte(nombre, bouton.operation ? 'écran' : 'opération')}</span>
            </button>
            <div className={'na-ecrans__liste' + (nombre > 8 ? ' na-ecrans__liste--double' : '')}>
              {lignes.map((l, i) => (
                <button key={l.cle} type="button" data-rang={i} className={i === choix ? 'na-ecran--vise' : i === montree ? 'na-ecran--montre' : ''} onClick={() => l.action && faire(l.action)}>
                  <IconeMenu {...l.icone} classe="na-icone" /><span>{l.nom}</span>{l.morceaux.length > 0 && <Nombre morceaux={l.morceaux} />}
                </button>
              ))}
            </div>
          </div>
          <Detail vue={vue} ligne={ligne} faire={faire} />
        </div>
      )}
    </nav>
  )
}

// LE DOCK du nouvel accueil et ses DEUX VOLETS (/draft conv-2680, 17/12/2026, version « Les volets »). Une icone par
// operation, sans rond (demande du 20/12/2026), son compteur cerne a la teinte du plus pressant ; elle grossit sous la souris et ouvre deux volets : ses ecrans d'un cote, ce qui
// attend dans l'ecran vise de l'autre. Le milieu de la page garde toujours les widgets (conv-2689).
//
//   survol ou fleches haut et bas   ouvre les volets, vise un ecran
//   molette                         passe d'un ecran a l'autre sans quitter la pastille
//   clic sur la pastille            ouvre l'ecran vise ; sans ecran vise, garde les volets ouverts (un second clic les ferme)
//   clic dans un volet              ouvre l'ecran, ou directement un type de dossiers ; l'etoile le met en favori
//
// Au bout, la BOITE A OUTILS (conv-3082, 22/12/2026) : Apparence et les scanners, dans un seul volet. Elle remplace le bouton des
// scanners qui etait en haut a droite de la fenetre.
//
// La loupe et la place des volets s'ecrivent a meme les elements : rien ne se redessine a chaque pas de souris.
// Les pastilles portent les objets d'or de l'accueil (illustrationsDock.tsx) et grossissent par crans.

import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type FocusEvent, type KeyboardEvent, type PointerEvent } from 'react'
import { IconeMenu } from '../IconeMenu'
import { refus } from '../Menu'
import type { NouvelAccueilVue } from '../types'
import { boiteAOutils, boutonsDuDock, compte, etats, insecable, somme, TEINTE_ETAT, type Action, type BoutonDock, type LigneDock, type Morceau } from './operations'
import { IconeDock } from './illustrationsDock'

/** Le temps d'arret qui ouvre un bouton, qui passe au suivant volets ouverts, et celui qui les referme. */
const OUVRIR = 90, CHANGER = 60, FERMER = 280
/** De combien grossit la pastille sous la souris, et sur quelle largeur ses voisines la suivent (en diametres de pastille). */
const LOUPE = .6, PORTEE = 1.78
/** La loupe avance par crans : 1, 1,2, 1,4 puis 1,6 fois sa taille. */
const PALIER = LOUPE / 3
/** Un cran de molette vaut 100 ; un pave tactile envoie de petits pas qui s'additionnent. */
const CRAN = 60
/** Au-dela, les types les moins pressants du volet se reunissent en une ligne. */
const TYPES_AU_PLUS = 5
/** Le blanc garde entre deux noms du dock, et le plus petit nom lisible, en pixels. */
const ECART = 7, NOM_MIN = 13
/** Ce que prend une icone a la taille normale, en unites de la page ; jusqu'ou elle grandit sur la barre ; les noms aussi. */
const ICONE = 3.3, ICONE_MAX = 1.5, NOM_MAX = 1.5
/** Jusqu'a cette taille, la barre garde une seule rangee. */
const UNE_RANGEE = 1.25
const borner = (min: number, x: number, max: number) => Math.min(max, Math.max(min, x))

/** TRA-019 : un ecran que l'agent n'a pas le droit d'ouvrir reste au dock, grise comme au menu (meme source : `menu.interdites`) ;
 *  le clic remonte quand meme, le pont le refuse et NouvelAccueil montre le refus dans l'en-tete. */
const MARQUE_INTERDIT = { 'aria-disabled': 'true' as const, style: { opacity: 0.5 } }
const droit = (interdites: string[], l: LigneDock): { code?: string | undefined, className?: string, title?: string, 'aria-disabled'?: 'true', style?: { opacity: number } } => {
  const valeur = l.ouvrir?.geste === 'ouvrir' ? l.ouvrir.valeur : undefined
  const code = typeof valeur === 'object' ? valeur.code : valeur
  return code !== undefined && interdites.includes(code) ? { code, ...MARQUE_INTERDIT, title: refus(code), className: 'na-interdit' } : { code }
}

/** Le compteur, a la teinte de l'etat le plus pressant. */
const Nombre = ({ morceaux }: { morceaux: Morceau[] }) => <b className={`na-${TEINTE_ETAT[etats(morceaux)[0]?.[0] ?? 1]}`}>{somme(morceaux)}</b>

/** « Procédures collectives » tient sur deux lignes, « Dossiers RCS » sur une. */
function Nom({ nom }: { nom: string }) {
  const i = nom.length > 13 ? nom.indexOf(' ') : -1
  return <span>{i < 0 ? nom : <>{nom.slice(0, i)} <br />{nom.slice(i + 1)}</>}</span>
}

/** Le second volet : ce qui attend dans l'ecran vise ; pour une operation de la comptabilite, ses ecrans. */
function Detail({ ligne, interdites, faire, agir }: { ligne: LigneDock, interdites: string[], /** Ferme les volets, puis agit. */ faire: (a: Action) => void, agir: (a: Action) => void }) {
  const { ouvrir, morceaux, ecrans, favori } = ligne
  const types = morceaux.length > TYPES_AU_PLUS ? morceaux.slice(0, TYPES_AU_PLUS - 1) : morceaux, reste = morceaux.slice(types.length)
  return (
    <div className="na-volet" aria-live="polite">
      <header>
        <i><IconeMenu {...ligne.icone} classe="na-volet__vue" /></i>
        <div><strong>{ligne.nom}</strong><small>{ligne.detail}</small></div>
        {ouvrir && <button type="button" className={'na-etoile' + (favori ? ' na-etoile--allumee' : '')} title={favori ? 'Retirer des favoris' : 'Mettre en favori'} aria-label={`${favori ? 'Retirer des favoris' : 'Mettre en favori'} : ${ligne.nom}`}
                           aria-pressed={favori} onClick={() => agir({ geste: 'favori', valeur: ligne.cle })}>{favori ? '★' : '☆'}</button>}
      </header>
      {morceaux.length > 0 && (
        <>
          <p className="na-volet__total"><b>{somme(morceaux)}</b> en attente</p>
          <span className="na-jauge" aria-hidden="true">{etats(morceaux).map(([g, n]) => <i key={g} className={`na-${TEINTE_ETAT[g]}`} style={{ flexGrow: n }} />)}</span>
          <div className="na-volet__lignes">
            {types.map((m) => (
              <button key={m.id} type="button" className={`na-${TEINTE_ETAT[m.gravite]}`} onClick={() => faire({ geste: 'alerte', valeur: m.id })}><i /><span>{insecable(m.nom)}</span><b>{m.nombre}</b></button>
            ))}
            {reste.length > 0 && ouvrir && <button type="button" onClick={() => faire(ouvrir)}><i /><span>{compte(reste.length, 'autre')} {reste.length > 1 ? 'types' : 'type'}</span><b>{somme(reste)}</b></button>}
          </div>
        </>
      )}
      {ecrans
        ? <div className="na-volet__lignes">{ecrans.map((e) => { const { code: _, ...marque } = droit(interdites, e); return <button key={e.cle} type="button" {...marque} onClick={() => e.ouvrir && faire(e.ouvrir)}><span>{e.nom}</span>{e.morceaux.length > 0 && <Nombre morceaux={e.morceaux} />}</button> })}</div>
        : !morceaux.length && <p>Rien en attente ici.</p>}
      {ouvrir && <button type="button" {...(({ code: _, className: c, ...m }) => ({ ...m, className: 'na-volet__ouvrir' + (c ? ' ' + c : '') }))(droit(interdites, ligne))} onClick={() => faire(ouvrir)}>Ouvrir l'écran</button>}
    </div>
  )
}

/** Le volet de la boite a outils : un grand choix par ligne, son objet, son nom et ce qu'on y regle. */
function Outillage({ lignes, choix, interdites, faire }: { lignes: LigneDock[], choix: number, interdites: string[], faire: (a: Action) => void }) {
  return (
    <div className="na-outillage">
      {lignes.map((l, i) => {
        const { code: _, className, ...marque } = droit(interdites, l)
        return (
          <button key={l.cle} type="button" data-rang={i} {...marque} className={(i === choix ? 'na-ecran--vise' : '') + (className ? ' ' + className : '')} onClick={() => l.ouvrir && faire(l.ouvrir)}>
            <IconeDock cle={l.cle} classe="na-outillage__objet" /><span><strong>{l.nom}</strong><small>{l.detail}</small></span>
          </button>
        )
      })}
    </div>
  )
}

export function Dock({ vue, interdites = [], ecranScanners, couvert, lettre = 1, icone = 1, agir }: {
  /** `menu.interdites` : les ecrans que l'agent n'a pas le droit d'ouvrir. */
  interdites?: string[]
  /** Le code de l'ecran des scanners et imprimantes, donne par le C# : la boite a outils y mene. */
  ecranScanners?: string | undefined
  vue: NouvelAccueilVue
  /** Un ecran est ouvert par-dessus : les volets se referment. */
  couvert: boolean
  /** La taille des textes et celle des icones (1 : normale). */
  lettre?: number
  icone?: number
  agir: (action: Action) => void
}) {
  const boutons = useMemo(() => [...boutonsDuDock(vue), boiteAOutils(ecranScanners)], [vue, ecranScanners])
  // `choix` : la ligne visee, -1 tant que rien n'est vise. `garde` : un clic a epingle les volets, la souris peut partir.
  const [ouvert, poser] = useState<{ cle: string, choix: number, garde?: boolean } | null>(null)
  const cle = ouvert?.cle ?? '', bouton = boutons.find((b) => b.cle === cle), lignes = useMemo(() => bouton?.lignes ?? [], [bouton])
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

  /** La pastille visee grossit, son nom la suit ; les deux bouts du dock ne bougent pas. `x` null : tout revient. Sur deux rangees,
   *  seule celle de `y` bouge, et d'un seul cran : ses icones sont deja grandes, et les noms de l'autre rangee sont juste au-dessus. */
  const loupe = useCallback((x: number | null, y = 0) => {
    const toutes = [...dock.current?.querySelectorAll<HTMLElement>('.na-touche') ?? []], rangee = x === null ? null : toutes.filter((b) => b.offsetTop <= y).at(-1)?.offsetTop ?? toutes[0]?.offsetTop
    const l = toutes.filter((b) => {
      if (rangee === null || b.offsetTop === rangee) return true
      b.style.transform = b.querySelector<HTMLElement>('.na-touche__rond')!.style.transform = ''
      return false
    }), taille = l[0]?.querySelector<HTMLElement>('.na-touche__rond')?.offsetWidth
    const centres = l.map((b) => b.offsetLeft + b.offsetWidth / 2), largeur = (centres.at(-1) ?? 0) - (centres[0] ?? 0)
    if (!taille || !largeur) return
    const grossis = centres.map((c) => x === null ? 0 : Math.round((l.length < toutes.length ? PALIER : LOUPE) * Math.exp(-(((c - x) / taille) ** 2) / PORTEE ** 2) / PALIER) * PALIER)
    const pousses = centres.map((_, i) => grossis.reduce((t, g, j) => t + (j < i ? g : j > i ? -g : 0), 0) * taille * .42), debut = pousses[0]!, pente = (pousses.at(-1)! - debut) / largeur
    l.forEach((b, i) => {
      b.style.transform = x === null ? '' : `translateX(${(pousses[i]! - debut - pente * (centres[i]! - centres[0]!)).toFixed(2)}px)`
      b.querySelector<HTMLElement>('.na-touche__rond')!.style.transform = x === null ? '' : `scale(${(1 + grossis[i]!).toFixed(3)})`
    })
  }, [])

  /** Les icones et les noms tiennent sans se toucher, sur une rangee, ou deux quand ils sont grands : leur taille suit la place (--na-pastille,
   *  --na-nom, poses sur la page : le panneau des reglages s'arrete au-dessus de la barre). Trop petits, les noms se cachent, sauf celui de la pastille visee. */
  useLayoutEffect(() => {
    const element = dock.current
    if (!element || typeof ResizeObserver === 'undefined') return
    const ajuster = () => {
      const l = [...element.querySelectorAll<HTMLElement>('.na-touche')], style = getComputedStyle(element), page = element.closest<HTMLElement>('.na-page')
      if (!l[0] || !page) return
      const place = element.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight), mini = parseFloat(getComputedStyle(l[0]).minWidth), u = mini / 3.5, zone = document.createRange()
      const nomMin = NOM_MIN * borner(11 / 13, lettre, 1), voulu = Math.max(nomMin, parseFloat(getComputedStyle(l[0]).fontSize) * Math.min(lettre, NOM_MAX))
      // La largeur de chaque nom, en parts de sa taille : elle ne depend pas de la taille du moment.
      const parts = l.map((b) => { const nom = b.lastElementChild!; zone.selectNodeContents(nom); return zone.getBoundingClientRect().width / parseFloat(getComputedStyle(nom).fontSize) })
      const ranger = (colonnes: number) => { page.style.setProperty('--na-colonnes', String(colonnes)); page.style.setProperty('--na-rangees', String(Math.ceil(l.length / colonnes))); element.toggleAttribute('data-rangees', colonnes < l.length) }
      const largeur = (taille: number) => parts.reduce((t, p) => t + Math.max(mini, p * taille + ECART), 0)
      const etroit = icone > UNE_RANGEE && ICONE * Math.min(icone, ICONE_MAX) * u * l.length > place, serre = lettre > UNE_RANGEE && largeur(voulu / UNE_RANGEE) > place
      const colonnes = (etroit || serre) && l.length > 3 ? Math.ceil(l.length / 2) : l.length
      ranger(colonnes)
      const tient = (taille: number) => colonnes < l.length ? Math.max(...parts) * taille + ECART <= place / colonnes : largeur(taille) <= place
      let taille = voulu
      while (taille > nomMin && !tient(taille)) taille -= .25
      page.style.setProperty('--na-nom', `${Math.max(nomMin, taille)}px`)
      page.style.setProperty('--na-pastille', String(Math.min(icone, Math.max(1.2, Math.min(ICONE_MAX, place / colonnes / u / ICONE)))))
      element.toggleAttribute('data-serre', !tient(nomMin))
    }
    const regard = new ResizeObserver(ajuster)
    regard.observe(element)
    return () => regard.disconnect()
  }, [boutons, lettre, icone])

  const fermer = useCallback(() => { renoncer(); poser(null); loupe(null) }, [loupe, renoncer])
  const viser = (rang: number) => poser((o) => o && { ...o, choix: rang })
  const faire = (action: Action) => { muet.current = cle; fermer(); agir(action) }
  useEffect(() => renoncer, [renoncer])
  useEffect(() => { if (couvert) fermer() }, [couvert, fermer])

  const nombre = lignes.length
  /** Une pastille dont chaque ecran est interdit : elle ne mene nulle part, elle est grisee entiere. */
  const toutInterdit = (b: BoutonDock) => { const e = b.lignes.flatMap((l) => l.ecrans ?? [l]); return e.length > 0 && e.every((l) => droit(interdites, l).className) }
  /** Les attributs de grisage d'une ligne (sans `code` ni `className`, que l'appelant compose). */
  const marque = (l: LigneDock) => { const { code: _, className: __, ...m } = droit(interdites, l); return m }
  const choisir = useCallback((sens: 1 | -1) => poser((o) => o && nombre ? { ...o, choix: o.choix < 0 ? (sens > 0 ? 0 : nombre - 1) : (o.choix + sens + nombre) % nombre } : o), [nombre])
  // La molette : un ecouteur a nous, celui de React ne peut pas retenir le defilement.
  useEffect(() => {
    const element = barre.current
    if (!cle || !element) return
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
  }, [cle, choisir])

  /** Les volets au-dessus de leur pastille, le detail du cote ou il y a la place. */
  const rang = boutons.findIndex((b) => b.cle === cle)
  useLayoutEffect(() => {
    const p = volets.current, b = dock.current?.querySelectorAll<HTMLElement>('.na-touche')[rang], element = barre.current
    if (!p || !b || !element) return
    const u = parseFloat(getComputedStyle(b).minWidth) / 3.5 || 0
    // De grands textes : les volets s'arretent a la place qu'il y a au-dessus de la barre.
    p.style.setProperty('--na-lettre', String(lettre))
    const page = element.closest<HTMLElement>('.na-page'), libre = page ? element.offsetTop + p.offsetTop + p.offsetHeight - (page.querySelector('.na-tete')!.getBoundingClientRect().bottom - page.getBoundingClientRect().top) - u * .5 : 0
    if (libre > 0 && lettre > 1) p.style.setProperty('--na-lettre', String(Math.max(.8, lettre * Math.min(1, libre / p.offsetHeight, element.clientWidth / p.offsetWidth))))
    const liste = p.querySelector<HTMLElement>('.na-ecrans')!.offsetWidth, total = p.offsetWidth, place = element.clientWidth, centre = b.offsetLeft + b.offsetWidth / 2
    const droite = centre < place * .565
    const gauche = borner(0, centre - liste / 2 - (droite ? 0 : total - liste), place - total)
    p.dataset.cote = droite ? 'droite' : 'gauche'
    p.style.left = `${gauche}px`
    p.style.setProperty('--na-bec', `${borner(u * 1.6, centre - gauche, total - u * 1.6)}px`)
    element.style.setProperty('--na-visee', `${centre}px`)
  }, [rang, lignes, lettre, icone])

  const suivre = (e: PointerEvent<HTMLDivElement>) => {
    const g = (e.target as Element).closest<HTMLElement>('.na-touche')?.dataset.cle, dx = e.clientX - souris.current.x, dy = e.clientY - souris.current.y
    souris.current = { x: e.clientX, y: e.clientY }
    const bord = e.currentTarget.getBoundingClientRect()
    loupe(e.clientX - bord.left, e.clientY - bord.top)
    if (ouvert?.garde) return
    if (!g || g === cle || g === muet.current) return renoncer()
    muet.current = ''
    // La souris monte vers les volets : elle frole d'autres pastilles sans les ouvrir.
    if (cle && dy < 0 && -dy > Math.abs(dx) * .8) return renoncer()
    if (g !== prochain.current) attendre(cle ? CHANGER : OUVRIR, () => poser({ cle: g, choix: -1 }), g)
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
    loupe(b.offsetLeft + b.offsetWidth / 2, b.offsetTop)
    poser({ cle: b.dataset.cle!, choix: -1 })
  }
  const touche = (e: KeyboardEvent<HTMLElement>) => {
    if (e.key === 'Escape' && ouvert) { e.stopPropagation(); fermer() }
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return
    const g = (e.target as Element).closest<HTMLElement>('.na-touche')?.dataset.cle
    if (!ouvert && !g) return
    e.preventDefault()
    if (ouvert) choisir(e.key === 'ArrowUp' ? 1 : -1)
    else poser({ cle: g!, choix: 0 })
  }
  const cliquer = (g: string) => {
    const action = g === cle && choix >= 0 ? lignes[choix]?.ouvrir : undefined
    if (action) return faire(action)
    if (g === cle && ouvert?.garde) { muet.current = g; return fermer() }
    renoncer()
    poser({ cle: g, choix: g === cle ? choix : -1, garde: true })
  }

  return (
    <nav ref={barre} className={'na-barre' + (bouton ? ' na-barre--ouverte' : '')} aria-label="Opérations" onKeyDown={touche}
         onPointerEnter={renoncer} onPointerLeave={() => { muet.current = ''; loupe(null); if (!ouvert?.garde) attendre(FERMER, fermer) }}
         onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) fermer() }}>
      <span className="na-barre__voile" aria-hidden="true" />
      <div ref={dock} className="na-dock" onPointerMove={suivre} onFocus={auClavier}>
        {boutons.map((b) => (
          <button key={b.cle} type="button" data-cle={b.cle} className={`na-touche na-teinte--${b.domaine}${b.cle === cle ? ' na-touche--visee' : ''}${toutInterdit(b) ? ' na-interdit' : ''}`}
                  {...(toutInterdit(b) ? MARQUE_INTERDIT : {})} aria-expanded={b.cle === cle} onClick={() => cliquer(b.cle)}>
            <i className="na-touche__rond">
              <IconeDock cle={b.cle} />
              {b.morceaux.length > 0 && <Nombre morceaux={b.morceaux} />}
            </i>
            <Nom nom={b.nom} />
          </button>
        ))}
      </div>
      {bouton && ligne && (
        <div ref={volets} className={`na-volets na-teinte--${bouton.domaine}${bouton.outils ? ' na-volets--outils' : ''}`} role="group" aria-label={bouton.outils ? bouton.nom : `Écrans de ${bouton.nom}`}>
          <div className="na-ecrans" onPointerMove={parcourir}>
            <p className="na-ecrans__titre">
              <strong>{bouton.nom}</strong>
              {!bouton.outils && <span>{bouton.morceaux.length ? `${somme(bouton.morceaux)} en attente` : compte(nombre, bouton.operation ? 'écran' : 'opération')}</span>}
            </p>
            {bouton.outils ? <Outillage lignes={lignes} choix={choix} interdites={interdites} faire={faire} /> : <div className={'na-ecrans__liste' + (nombre > 8 ? ' na-ecrans__liste--double' : '')}>
              {lignes.map((l, i) => (
                <button key={l.cle} type="button" data-rang={i} {...marque(l)} className={(i === choix ? 'na-ecran--vise' : i === montree ? 'na-ecran--montre' : '') + (droit(interdites, l).className ? ' na-interdit' : '')} onClick={() => l.ouvrir ? faire(l.ouvrir) : poser({ cle, choix: i, garde: true })}>
                  <IconeMenu {...l.icone} classe="na-icone" /><span>{l.nom}</span>{l.morceaux.length > 0 && <Nombre morceaux={l.morceaux} />}
                </button>
              ))}
            </div>}
          </div>
          {!bouton.outils && <Detail ligne={ligne} interdites={interdites} faire={faire} agir={agir} />}
        </div>
      )}
    </nav>
  )
}

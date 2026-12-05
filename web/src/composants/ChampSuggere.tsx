// UN CHAMP A SUGGESTIONS (demande du 04/12/2026, « cet autocomplete est super moche dans les editions, fais un truc
// beau et standard ») : la liste du <datalist> natif s'ouvrait dans WebView2 en bulle noire a fleche, sans survol ni
// valeur courante lisibles. Ici, une liste deroulante classique sous le champ, aux couleurs du theme :
//   - elle s'ouvre pendant la frappe (filtree par ce qu'on tape, sans casse ni accents, la partie trouvee en gras), au
//     clic dans le champ et sur Fleche bas (toutes les valeurs, celle du champ cochee) ;
//   - Fleches haut/bas choisissent, Entree ou un clic prend la valeur, Echap ou Tab referme sans rien changer ;
//   - prendre une valeur la remonte par `changer`, comme une frappe ;
//   - avec un `catalogue`, la liste finit par un bouton « + Ajouter une imprimante… » (demande du 05/12/2026 : « un bouton
//     en bas de liste du drop down avec un bouton ajouter qui ouvrait un menu qui permettait de trouver notre imprimante ou
//     notre coffre fort existant ») : il ouvre, a la place de la liste, un MENU avec sa recherche sur tout ce que le greffe
//     connait (valeur et detail : le titulaire d'un coffre). Choisir une entree la met dans le champ et, si la liste ne
//     l'avait pas, la remonte par `catalogue.ajouter`, qui la retient pour les prochaines fois. Echap, Tab ou un clic
//     ailleurs le referment ; sa fleche revient a la liste.
// La liste est en position FIXE, calee sur `ancre` (le cadre visible du champ, sinon le champ) : le tableau qui defile
// l'aurait coupee. Sans place dessous (panneau en bas de fenetre), elle s'ouvre au-dessus. Son menu s'ouvre du MEME cote, plus
// court s'il le faut (05/12/2026 : il partait au-dessus d'une liste ouverte dessous, faute de ses 340 px).
// fix-ok: remplace le <datalist> natif des editions, pas un correctif.

import { useId, useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties, FocusEvent, KeyboardEvent, RefObject } from 'react'
import { Saisie } from '../session'
import type { ProprietesSaisie } from '../session'

/** Le texte compare sans casse ni accents : « tresor » trouve « Trésor ». */
const plat = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').toLocaleLowerCase('fr')
const pareil = (a: string, b: string) => plat(a.trim()) === plat(b.trim())
const contient = (valeur: string, texte: string) => plat(valeur).includes(texte)

/** Les valeurs qui contiennent `texte` (sans casse ni accents), dans l'ordre recu ; toutes quand il est vide. */
export function filtrerSuggestions(valeurs: readonly string[], texte: string): string[] {
  const t = plat(texte.trim())
  return t === '' ? [...valeurs] : valeurs.filter((v) => contient(v, t))
}

/** Une entree du menu « Ajouter » : la valeur qu'elle met dans le champ, et ce qui aide a la reconnaitre (vide : rien). */
export interface EntreeCatalogue { valeur: string, detail: string }

/** Les entrees dont la valeur ou le detail contient `texte` (sans casse ni accents) ; toutes quand il est vide. */
export function filtrerCatalogue(entrees: readonly EntreeCatalogue[], texte: string): EntreeCatalogue[] {
  const t = plat(texte.trim())
  return t === '' ? [...entrees] : entrees.filter((e) => contient(e.valeur, t) || contient(e.detail, t))
}

/** La valeur, la partie qui correspond au texte en gras. */
function Libelle({ valeur, texte }: { valeur: string, texte: string }) {
  const t = plat(texte.trim())
  const p = plat(valeur)
  // Une valeur aux accents decomposes change de longueur une fois aplatie : rien n'y est mis en gras.
  const i = t === '' || p.length !== valeur.length ? -1 : p.indexOf(t)
  if (i < 0) return <>{valeur}</>
  return <>{valeur.slice(0, i)}<b>{valeur.slice(i, i + t.length)}</b>{valeur.slice(i + t.length)}</>
}

/** La hauteur maximale de la liste, puis du menu, en pixels ; la largeur minimale du menu. */
const HAUTEUR_MAX = 264
const HAUTEUR_MENU = 340
const LARGEUR_MENU = 340
/** Le menu reste du cote de sa liste tant que ce cote lui laisse sa tete, sa recherche et une entree ou deux (elles defilent). */
const HAUTEUR_MENU_MIN = 140

/** Une liste ouverte : ce qui la filtre (vide : tout), et la valeur du champ, cochee dans la liste. */
interface Ouverture { filtre: string, courante: string }

/** Ce que le bouton « Ajouter » en bas de la liste ouvre. */
export interface CatalogueChamp {
  /** Le bouton, sans ses points : « Ajouter une imprimante ». */
  bouton: string
  /** Le titre du menu : « Imprimantes du greffe ». */
  titre: string
  /** Ce que sa recherche dit, vide : « Rechercher une imprimante ». */
  recherche: string
  /** Tout ce que le menu propose ; vide, pas de bouton. */
  entrees: readonly EntreeCatalogue[]
  /** Retient une entree choisie que la liste n'avait pas. */
  ajouter: (valeur: string) => void
}

export interface ProprietesChampSuggere extends ProprietesSaisie {
  /** Les valeurs proposees ; vide (et sans catalogue), le champ n'ouvre rien. */
  suggestions: readonly string[]
  /** Le cadre sur lequel la liste se cale (largeur, bord bas) ; le champ lui-meme sans lui. */
  ancre?: RefObject<HTMLElement | null>
  /** Le menu du bouton « Ajouter » en bas de la liste ; sans lui (ou vide), pas de bouton. */
  catalogue?: CatalogueChamp | undefined
}

export function ChampSuggere({ suggestions, ancre, catalogue, changer, onKeyDown, onFocus, onBlur, onClick, ...saisie }: ProprietesChampSuggere) {
  const id = useId()
  // Le champ, pris sur ses evenements : Saisie tient sa propre reference.
  const champ = useRef<HTMLInputElement | null>(null)
  const liste = useRef<HTMLDivElement>(null)
  const champRecherche = useRef<HTMLInputElement>(null)
  const [ouverture, poserOuverture] = useState<Ouverture | null>(null)
  const [enMenu, poserEnMenu] = useState(false)
  const [recherche, poserRecherche] = useState('')
  const [active, poserActive] = useState(-1)
  const [place, poserPlace] = useState<CSSProperties>({})
  // Le cote ou la liste s'est ouverte, que son menu reprend (« la popup doit etre du meme cote », 05/12/2026).
  const listeDessous = useRef(true)
  const menu = catalogue !== undefined && catalogue.entrees.length > 0 ? catalogue : null
  const inerte = saisie.readOnly === true || saisie.disabled === true || (suggestions.length === 0 && menu === null)
  const ouvert = ouverture !== null && !inerte
  const menuOuvert = ouvert && enMenu && menu !== null
  const proposees = ouvert && !menuOuvert ? filtrerSuggestions(suggestions, ouverture.filtre) : []
  const trouvees = menuOuvert ? filtrerCatalogue(menu.entrees, recherche) : []
  // Le bouton « Ajouter » : la derniere ligne de la liste (a la place `proposees.length`).
  const avecBouton = ouvert && !menuOuvert && menu !== null
  const nombre = menuOuvert ? trouvees.length : proposees.length + (avecBouton ? 1 : 0)
  const ouverte = menuOuvert || nombre > 0
  const idOption = (i: number) => `${id}-${i}`
  const idEntree = (i: number) => `${id}-m${i}`

  // Toutes les valeurs, celle du champ cochee et choisie (clic dans le champ, fleches).
  const ouvrirTout = (el: HTMLInputElement, sinon: number) => {
    const i = suggestions.findIndex((v) => pareil(v, el.value))
    poserOuverture({ filtre: '', courante: el.value })
    poserEnMenu(false)
    poserActive(i >= 0 ? i : sinon)
  }
  const fermer = () => { poserOuverture(null); poserEnMenu(false); poserRecherche(''); poserActive(-1) }
  const prendre = (v: string) => {
    const el = champ.current
    if (el) { el.value = v; el.setSelectionRange?.(v.length, v.length) }
    fermer()
    changer(v)
  }
  // Le menu s'ouvre sur ce qu'on tapait : « ddfip » sans suggestion y cherche « ddfip ».
  const ouvrirMenu = () => {
    poserEnMenu(true)
    poserRecherche(ouverture?.filtre ?? '')
    poserActive(-1)
  }
  // Retour a la liste (fleche du menu) : le champ reprend le focus.
  const revenirALaListe = () => {
    poserEnMenu(false)
    poserActive(-1)
    champ.current?.focus()
  }
  // Une entree du menu : dans le champ, comme une suggestion, puis retenue si la liste ne l'avait pas ; le focus revient au champ.
  const choisirEntree = (e: EntreeCatalogue) => {
    const nouvelle = !suggestions.some((v) => pareil(v, e.valeur))
    prendre(e.valeur)
    champ.current?.focus()
    if (nouvelle) menu?.ajouter(e.valeur)
  }
  const prendreLigne = (i: number) => {
    if (i < proposees.length) prendre(proposees[i]!)
    else if (avecBouton) ouvrirMenu()
  }
  // Le focus qui passe du champ au menu (ou l'inverse) ne referme rien ; ailleurs, tout se referme.
  const resteDedans = (e: FocusEvent) => {
    const vers = e.relatedTarget as Node | null
    return vers !== null && (vers === champ.current || liste.current?.contains(vers) === true)
  }

  // La place de la liste, recalculee quand elle s'ouvre, change de taille ou de forme, ou que la page defile dessous.
  useLayoutEffect(() => {
    if (!ouverte) return
    const caler = () => {
      const cadre = ancre?.current ?? champ.current
      if (!cadre) return
      const r = cadre.getBoundingClientRect()
      const dessous = window.innerHeight - r.bottom - 8
      const dessus = r.top - 8
      // La liste se met dessous si elle y tient (ou s'il y a plus de place) ; son menu la suit, plus court s'il le faut, sauf si
      // ce cote ne lui laisse pas HAUTEUR_MENU_MIN et que l'autre en a plus.
      let enBas: boolean
      if (menuOuvert) {
        const [memeCote, autreCote] = listeDessous.current ? [dessous, dessus] : [dessus, dessous]
        enBas = (memeCote >= HAUTEUR_MENU_MIN || memeCote >= autreCote) === listeDessous.current
      } else {
        enBas = dessous >= Math.min(HAUTEUR_MAX, nombre * 32 + 10) || dessous >= dessus
        listeDessous.current = enBas
      }
      const haut = menuOuvert ? HAUTEUR_MENU : HAUTEUR_MAX
      // Le menu, plus large qu'une case etroite, reste dans la fenetre.
      const largeur = menuOuvert ? Math.min(Math.max(r.width, LARGEUR_MENU), window.innerWidth - 16) : 0
      poserPlace({
        ...(menuOuvert
          ? { left: Math.max(8, Math.min(r.left, window.innerWidth - largeur - 8)), width: largeur }
          : { left: r.left, minWidth: r.width, maxWidth: Math.max(r.width, window.innerWidth - r.left - 8) }),
        ...(enBas ? { top: r.bottom + 4, maxHeight: Math.min(haut, dessous) }
                  : { bottom: window.innerHeight - r.top + 4, maxHeight: Math.min(haut, dessus) }),
      })
    }
    caler()
    const surDefile = (e: Event) => { if (!liste.current?.contains(e.target as Node)) caler() }
    window.addEventListener('scroll', surDefile, true)
    window.addEventListener('resize', caler)
    return () => { window.removeEventListener('scroll', surDefile, true); window.removeEventListener('resize', caler) }
  }, [ouverte, nombre, ancre, menuOuvert])

  // Le menu ouvert prend le focus dans sa recherche.
  useLayoutEffect(() => {
    if (menuOuvert) champRecherche.current?.focus()
  }, [menuOuvert])

  // La ligne choisie au clavier reste visible dans une longue liste.
  useLayoutEffect(() => {
    if (ouverte && active >= 0) document.getElementById(menuOuvert ? idEntree(active) : idOption(active))?.scrollIntoView?.({ block: 'nearest' })
  }, [ouverte, active, id, menuOuvert])

  const surTouche = (e: KeyboardEvent<HTMLInputElement>) => {
    onKeyDown?.(e)
    champ.current = e.currentTarget
    if (e.defaultPrevented || inerte) return
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault()
        if (!ouverte) ouvrirTout(e.currentTarget, 0)
        else poserActive((active + 1) % nombre)
        return
      case 'ArrowUp':
        e.preventDefault()
        if (!ouverte) ouvrirTout(e.currentTarget, suggestions.length - 1)
        else poserActive(active <= 0 ? nombre - 1 : active - 1)
        return
      case 'Enter':
        if (ouverte && active >= 0) { e.preventDefault(); prendreLigne(active) }
        else if (ouverte) fermer()
        return
      case 'Escape':
        // Traitee : Echap ne ferme que la liste, l'affaire reste ouverte (ecouterEchap la laisse passer).
        if (ouverte) { e.preventDefault(); e.stopPropagation(); fermer() }
        return
      case 'Tab':
        fermer()
    }
  }

  // Les touches de la recherche du menu : les fleches parcourent les entrees, Entree prend la choisie, Echap revient au champ.
  const surToucheRecherche = (e: KeyboardEvent<HTMLInputElement>) => {
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault()
        if (trouvees.length > 0) poserActive((active + 1) % trouvees.length)
        return
      case 'ArrowUp':
        e.preventDefault()
        if (trouvees.length > 0) poserActive(active <= 0 ? trouvees.length - 1 : active - 1)
        return
      case 'Enter': {
        e.preventDefault()
        const choisie = trouvees[active >= 0 ? active : trouvees.length === 1 ? 0 : -1]
        if (choisie) choisirEntree(choisie)
        return
      }
      case 'Escape':
        e.preventDefault(); e.stopPropagation()
        fermer()
        champ.current?.focus()
        return
      case 'Tab':
        fermer()
    }
  }

  const etiquette = typeof saisie['aria-label'] === 'string' ? saisie['aria-label'] : ''
  return (
    <>
      {/* Sans valeur a proposer ni menu (ou fige), un champ ordinaire : rien n'annonce de liste. */}
      <Saisie {...saisie} autoComplete="off"
              {...(inerte ? {} : {
                role: 'combobox', 'aria-autocomplete': 'list' as const, 'aria-expanded': ouverte,
                'aria-controls': ouverte ? id : undefined,
                'aria-activedescendant': ouverte && !menuOuvert && active >= 0 ? idOption(active) : undefined,
              })}
              onKeyDown={surTouche}
              onFocus={(e) => { champ.current = e.currentTarget; onFocus?.(e) }}
              onBlur={(e) => { if (!resteDedans(e)) fermer(); onBlur?.(e) }}
              onClick={(e) => {
                onClick?.(e)
                champ.current = e.currentTarget
                if (inerte) return
                if (ouverte) fermer()
                else ouvrirTout(e.currentTarget, -1)
              }}
              changer={(v) => {
                if (!inerte) { poserOuverture({ filtre: v, courante: v }); poserEnMenu(false); poserActive(-1) }
                changer(v)
              }} />
      {ouverte && !menuOuvert && (
        <div ref={liste} id={id} className="rig-suggestions" role="listbox" style={place}
             aria-label={etiquette ? `Suggestions : ${etiquette}` : 'Suggestions'}
             // Le champ garde le focus : un clic dans la liste ne le fait pas sortir (sa sortie referme la liste).
             onMouseDown={(e) => e.preventDefault()}>
          {proposees.map((v, i) => {
            const courante = pareil(v, ouverture!.courante)
            return (
              <div key={v} id={idOption(i)} role="option" aria-selected={i === active}
                   className={'rig-suggestions__option' + (courante ? ' rig-suggestions__option--courante' : '')}
                   onMouseEnter={() => poserActive(i)} onClick={() => prendre(v)}>
                <span className="rig-suggestions__valeur"><Libelle valeur={v} texte={ouverture!.filtre} /></span>
                {courante && (
                  <svg className="rig-suggestions__coche" viewBox="0 0 16 16" aria-hidden="true"><path d="M3.5 8.5l3 3 6-7"></path></svg>
                )}
              </div>
            )
          })}
          {avecBouton && (
            <div id={idOption(proposees.length)} role="option" aria-selected={active === proposees.length} aria-haspopup="dialog"
                 className={'rig-suggestions__option rig-suggestions__pied' + (proposees.length > 0 ? ' rig-suggestions__pied--apres' : '')}
                 onMouseEnter={() => poserActive(proposees.length)} onClick={ouvrirMenu}>
              <svg className="rig-suggestions__plus" viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3.5v9M3.5 8h9"></path></svg>
              <span className="rig-suggestions__valeur">{menu.bouton}…</span>
              <svg className="rig-suggestions__suite" viewBox="0 0 16 16" aria-hidden="true"><path d="M6 3.5l4.5 4.5L6 12.5"></path></svg>
            </div>
          )}
        </div>
      )}
      {menuOuvert && (
        <div ref={liste} id={id} className="rig-suggestions rig-suggestions--menu" role="dialog" aria-label={menu.titre} style={place}
             // La recherche garde le focus : un clic sur une entree ne la fait pas sortir ; elle-meme se clique.
             onMouseDown={(e) => { if (e.target !== champRecherche.current) e.preventDefault() }}>
          <div className="rig-suggestions__tete">
            <button type="button" className="rig-suggestions__retour" aria-label="Revenir à la liste" title="Revenir à la liste"
                    onClick={revenirALaListe}>
              <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M10 3.5L5.5 8l4.5 4.5"></path></svg>
            </button>
            <span className="rig-suggestions__titre">{menu.titre}</span>
            <span className="rig-suggestions__compte">{menu.entrees.length}</span>
          </div>
          <label className="rig-suggestions__recherche">
            <svg className="rig-suggestions__loupe" viewBox="0 0 16 16" aria-hidden="true"><circle cx="7" cy="7" r="4.5"></circle><path d="M10.5 10.5l3 3"></path></svg>
            <input ref={champRecherche} type="search" value={recherche} placeholder={menu.recherche} aria-label={menu.recherche}
                   autoComplete="off" spellCheck={false} role="combobox" aria-expanded={trouvees.length > 0}
                   aria-controls={`${id}-entrees`} aria-autocomplete="list"
                   aria-activedescendant={active >= 0 ? idEntree(active) : undefined}
                   onChange={(e) => { poserRecherche(e.currentTarget.value); poserActive(-1) }}
                   onKeyDown={surToucheRecherche}
                   onBlur={(e) => { if (!resteDedans(e)) fermer() }} />
          </label>
          <div id={`${id}-entrees`} className="rig-suggestions__entrees" role="listbox" aria-label={menu.titre}>
            {trouvees.length === 0 && <div className="rig-suggestions__aucun">Aucun résultat pour « {recherche.trim()} »</div>}
            {trouvees.map((e, i) => {
              const deja = suggestions.some((v) => pareil(v, e.valeur))
              return (
                <div key={e.valeur} id={idEntree(i)} role="option" aria-selected={i === active}
                     className="rig-suggestions__option rig-suggestions__entree"
                     onMouseEnter={() => poserActive(i)} onClick={() => choisirEntree(e)}>
                  <span className="rig-suggestions__textes">
                    <span className="rig-suggestions__valeur"><Libelle valeur={e.valeur} texte={recherche} /></span>
                    {e.detail && <span className="rig-suggestions__detail" title={e.detail}><Libelle valeur={e.detail} texte={recherche} /></span>}
                  </span>
                  {deja && <span className="rig-suggestions__deja">Dans la liste</span>}
                </div>
              )
            })}
          </div>
        </div>
      )}
    </>
  )
}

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
// court s'il le faut (05/12/2026 : il partait au-dessus d'une liste ouverte dessous, faute de ses 340 px). Ce menu est
// MenuRecherche.tsx, partage avec le bouton « Ajouter un destinataire » des editions (plan-b3b4f134 lot 1).
// fix-ok: remplace le <datalist> natif des editions, pas un correctif ; le menu en est extrait (MenuRecherche), pas un correctif.

import { useId, useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties, FocusEvent, KeyboardEvent, RefObject } from 'react'
import { Saisie } from '../session'
import type { ProprietesSaisie } from '../session'
import { contient, Libelle, MenuRecherche, phraseDabord, plat } from './MenuRecherche'
import type { EntreeMenu } from './MenuRecherche'

const pareil = (a: string, b: string) => plat(a.trim()) === plat(b.trim())

/** Les valeurs qui portent `texte` (sans casse ni accents, mots dans n'importe quel ordre), celles qui le portent tel quel
 *  d'abord, sinon dans l'ordre recu ; toutes quand il est vide. */
export function filtrerSuggestions(valeurs: readonly string[], texte: string): string[] {
  const t = plat(texte.trim())
  return t === '' ? [...valeurs] : phraseDabord(valeurs.filter((v) => contient(v, t)), t, (v) => v)
}

/** Une entree du menu « Ajouter » : la valeur qu'elle met dans le champ, et ce qui aide a la reconnaitre (vide : rien) ; le titre
 *  de son groupe ; et, quand elle ne se choisit pas, pourquoi (`ecart`) : elle se montre en rouge avec sa raison (demande du
 *  09/12/2026, « faut que l'utilisateur voie son imprimante dans la liste mais en rouge avec un message qui dit pourquoi »). */
export interface EntreeCatalogue { valeur: string, detail: string, groupe?: string | null, ecart?: string | null }

/** L'entree du catalogue vue par le menu : groupee, et en rouge, inactive, avec sa raison quand elle s'ecarte ; « Dans la liste »
 *  quand le champ la propose deja. */
export function entreeDuMenu(e: EntreeCatalogue, dejaDansLaListe: boolean): EntreeMenu {
  return {
    cle: `${e.groupe ?? ''}
${e.valeur}`, valeur: e.valeur, detail: e.detail,
    ...(e.groupe ? { groupe: e.groupe } : {}),
    ...(e.ecart ? { inactive: true, alerte: e.ecart } : dejaDansLaListe ? { marque: 'Dans la liste' } : {}),
  }
}

/** La hauteur maximale de la liste, en pixels. */
const HAUTEUR_MAX = 264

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
  const [ouverture, poserOuverture] = useState<Ouverture | null>(null)
  const [enMenu, poserEnMenu] = useState(false)
  const [active, poserActive] = useState(-1)
  const [place, poserPlace] = useState<CSSProperties>({})
  // Le cote ou la liste s'est ouverte, que son menu reprend (« la popup doit etre du meme cote », 05/12/2026).
  const listeDessous = useRef(true)
  const menu = catalogue !== undefined && catalogue.entrees.length > 0 ? catalogue : null
  const inerte = saisie.readOnly === true || saisie.disabled === true || (suggestions.length === 0 && menu === null)
  const ouvert = ouverture !== null && !inerte
  const menuOuvert = ouvert && enMenu && menu !== null
  const proposees = ouvert && !menuOuvert ? filtrerSuggestions(suggestions, ouverture.filtre) : []
  // Le bouton « Ajouter » : la derniere ligne de la liste (a la place `proposees.length`).
  const avecBouton = ouvert && !menuOuvert && menu !== null
  const nombre = proposees.length + (avecBouton ? 1 : 0)
  const listeOuverte = !menuOuvert && nombre > 0
  const ouverte = menuOuvert || listeOuverte
  const idOption = (i: number) => `${id}-${i}`

  // Toutes les valeurs, celle du champ cochee et choisie (clic dans le champ, fleches).
  const ouvrirTout = (el: HTMLInputElement, sinon: number) => {
    const i = suggestions.findIndex((v) => pareil(v, el.value))
    poserOuverture({ filtre: '', courante: el.value })
    poserEnMenu(false)
    poserActive(i >= 0 ? i : sinon)
  }
  const fermer = () => { poserOuverture(null); poserEnMenu(false); poserActive(-1) }
  const prendre = (v: string) => {
    const el = champ.current
    if (el) { el.value = v; el.setSelectionRange?.(v.length, v.length) }
    fermer()
    changer(v)
  }
  // Le menu s'ouvre sur ce qu'on tapait (rechercheDepart) : « ddfip » sans suggestion y cherche « ddfip ».
  const ouvrirMenu = () => {
    poserEnMenu(true)
    poserActive(-1)
  }
  // Retour a la liste (fleche du menu) : le champ reprend le focus.
  const revenirALaListe = () => {
    poserEnMenu(false)
    poserActive(-1)
    champ.current?.focus()
  }
  // Une entree du menu : dans le champ, comme une suggestion, puis retenue si la liste ne l'avait pas ; le focus revient au champ.
  const choisirEntree = (e: EntreeMenu) => {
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

  // La place de la liste, recalculee quand elle s'ouvre, change de taille, ou que la page defile dessous. Elle se met dessous si
  // elle y tient (ou s'il y a plus de place) ; son menu (MenuRecherche) reprend ce cote.
  useLayoutEffect(() => {
    if (!listeOuverte) return
    const caler = () => {
      const cadre = ancre?.current ?? champ.current
      if (!cadre) return
      const r = cadre.getBoundingClientRect()
      const dessous = window.innerHeight - r.bottom - 8
      const dessus = r.top - 8
      const enBas = dessous >= Math.min(HAUTEUR_MAX, nombre * 32 + 10) || dessous >= dessus
      listeDessous.current = enBas
      poserPlace({
        left: r.left, minWidth: r.width, maxWidth: Math.max(r.width, window.innerWidth - r.left - 8),
        ...(enBas ? { top: r.bottom + 4, maxHeight: Math.min(HAUTEUR_MAX, dessous) }
                  : { bottom: window.innerHeight - r.top + 4, maxHeight: Math.min(HAUTEUR_MAX, dessus) }),
      })
    }
    caler()
    const surDefile = (e: Event) => { if (!liste.current?.contains(e.target as Node)) caler() }
    window.addEventListener('scroll', surDefile, true)
    window.addEventListener('resize', caler)
    return () => { window.removeEventListener('scroll', surDefile, true); window.removeEventListener('resize', caler) }
  }, [listeOuverte, nombre, ancre])

  // La ligne choisie au clavier reste visible dans une longue liste.
  useLayoutEffect(() => {
    if (listeOuverte && active >= 0) document.getElementById(idOption(active))?.scrollIntoView?.({ block: 'nearest' })
  }, [listeOuverte, active, id])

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
        <MenuRecherche id={id} cadre={liste} ancre={ancre ?? champ} dessous={listeDessous.current}
                       titre={menu.titre} recherche={menu.recherche} rechercheDepart={ouverture!.filtre}
                       entrees={menu.entrees.map((e) => entreeDuMenu(e, suggestions.some((v) => pareil(v, e.valeur))))}
                       choisir={choisirEntree} retour={revenirALaListe}
                       // Echap revient au champ ; Tab, ou le focus qui part ailleurs, referme tout.
                       fermer={(echap) => { fermer(); if (echap) champ.current?.focus() }}
                       sortie={(e) => { if (!resteDedans(e)) fermer() }} />
      )}
    </>
  )
}

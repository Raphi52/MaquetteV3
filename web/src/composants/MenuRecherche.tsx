// LE MENU AVEC RECHERCHE, partage (demande du 05/12/2026, plan-b3b4f134 lot 1 : « extrais un composant de menu partage plutot que
// de dupliquer »). Ne au bouton « Ajouter un coffre-fort… » de la liste d'un champ (ChampSuggere.tsx), il sert aussi au bouton
// « Ajouter un destinataire » du panneau des editions (plan/Editions.tsx). Sa forme :
//   - en tete, la fleche de retour (seulement s'il y a ou revenir), le titre et le nombre d'entrees ;
//   - la recherche, qui prend le focus : sans casse ni accents, sur la valeur et le detail, la partie trouvee en gras ;
//   - les entrees sur deux lignes (la valeur, puis son detail en gris), rangees sous le titre de leur groupe s'il y en a, une
//     marque a droite (« Dans la liste », « Déjà destinataire ») ; une entree inactive se voit mais ne se choisit pas ;
//   - Fleches haut/bas parcourent les entrees, Entree prend la choisie (ou la seule trouvee), Echap et Tab referment.
// Il est en position FIXE, cale sur `ancre` (le tableau qui defile l'aurait coupe) : du cote `dessous` qu'on lui demande, plus
// court s'il le faut, et de l'autre seulement si ce cote-la ne lui laisse pas sa tete, sa recherche et une entree ou deux (05/12/2026 :
// il partait au-dessus d'une liste ouverte dessous).
// fix-ok: pas un correctif -- composant neuf, extrait de ChampSuggere ; ses retouches : l'echappement des accents de `plat`
// (la commande sed l'avait abime) et `retour` explicitement facultatif (exactOptionalPropertyTypes).

import { useId, useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties, FocusEvent, KeyboardEvent, RefObject } from 'react'
import { repereFixe } from './placeListe'

/** Le texte compare sans casse ni accents : « tresor » trouve « Trésor ». */
export const plat = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').toLocaleLowerCase('fr')
/** Vrai si `texte` (deja aplati) s'y trouve tel quel, ou si CHACUN de ses mots s'y trouve, dans n'importe quel ordre :
 *  « dupont boulangerie » trouve « Boulangerie Dupont » (recherche assouplie, 09/12/2026). */
export const contient = (valeur: string, texte: string) => {
  const p = plat(valeur)
  return p.includes(texte) || texte.split(/\s+/).filter((m) => m !== '').every((m) => p.includes(m))
}

/** Les elements retenus, ceux qui portent `texte` (deja aplati) tel quel d'abord, puis ceux qui n'en ont que les mots ;
 *  l'ordre recu dans chaque groupe. */
export function phraseDabord<T>(retenus: readonly T[], texte: string, lu: (x: T) => string): T[] {
  const exacts = retenus.filter((x) => plat(lu(x)).includes(texte))
  return [...exacts, ...retenus.filter((x) => !exacts.includes(x))]
}

/** La valeur, la partie qui correspond au texte en gras. */
export function Libelle({ valeur, texte }: { valeur: string, texte: string }) {
  const t = plat(texte.trim())
  const p = plat(valeur)
  // Une valeur aux accents decomposes change de longueur une fois aplatie : rien n'y est mis en gras.
  const i = t === '' || p.length !== valeur.length ? -1 : p.indexOf(t)
  if (i < 0) return <>{valeur}</>
  return <>{valeur.slice(0, i)}<b>{valeur.slice(i, i + t.length)}</b>{valeur.slice(i + t.length)}</>
}

/** Les entrees dont la valeur et le detail portent `texte` (sans casse ni accents, mots dans n'importe quel ordre), celles qui
 *  le portent tel quel d'abord, sinon dans l'ordre recu ; toutes quand il est vide. */
export function filtrerEntrees<T extends { valeur: string, detail: string }>(entrees: readonly T[], texte: string): T[] {
  const t = plat(texte.trim())
  const lu = (e: T) => `${e.valeur}\n${e.detail}`
  return t === '' ? [...entrees] : phraseDabord(entrees.filter((e) => contient(lu(e), t)), t, lu)
}

/** Une entree du menu : ce qu'elle montre (valeur, detail gris), son groupe, sa marque a droite ; inactive, elle ne se choisit pas. */
export interface EntreeMenu {
  /** Ce qui la distingue des autres (la cle React) ; la valeur sans lui. */
  cle?: string
  valeur: string
  detail: string
  /** Le titre sous lequel elle se range ; les entrees d'un meme groupe se suivent. */
  groupe?: string
  /** Ce qui s'affiche a sa droite : « Dans la liste ». */
  marque?: string
  inactive?: boolean
  /** Pourquoi elle ne marchera pas (« Désactivée dans les imprimantes du greffe ») : l'entree est en rouge, la raison dessous. */
  alerte?: string
}

/** Le menu reste du cote demande tant que ce cote lui laisse sa tete, sa recherche et une entree ou deux (elles defilent). */
const HAUTEUR_MENU = 340
const HAUTEUR_MENU_MIN = 140
const LARGEUR_MENU = 340

export interface ProprietesMenuRecherche<T extends EntreeMenu> {
  /** Ce qui l'ouvre : il s'y cale (bord, largeur minimale). */
  ancre: RefObject<HTMLElement | null>
  /** Le cote ou il s'ouvre s'il y a la place : dessous (sinon dessus). */
  dessous: boolean
  /** Sa largeur minimale, en pixels (340 par defaut) ; il reste dans la fenetre. */
  largeur?: number
  titre: string
  /** Ce que sa recherche dit, vide. */
  recherche: string
  /** La recherche de depart : ce qu'on tapait avant de l'ouvrir. */
  rechercheDepart?: string
  entrees: readonly T[]
  choisir: (e: T) => void
  /** La fleche de retour ; sans elle, pas de fleche. */
  retour?: (() => void) | undefined
  /** Echap (`echap`) ou Tab : le menu se referme. */
  fermer: (echap: boolean) => void
  /** Le focus quitte sa recherche : a celui qui l'a ouvert de dire si c'est pour ailleurs. */
  sortie?: (e: FocusEvent<HTMLInputElement>) => void
  /** Son identifiant (aria-controls de ce qui l'ouvre) ; sinon le sien. */
  id?: string
  /** Son cadre, que celui qui l'ouvre lit (le focus qui y passe ne referme rien). */
  cadre?: RefObject<HTMLDivElement | null>
}

export function MenuRecherche<T extends EntreeMenu>({ ancre, dessous, largeur = LARGEUR_MENU, titre, recherche: invite,
  rechercheDepart = '', entrees, choisir, retour, fermer, sortie, id: idDonne, cadre }: ProprietesMenuRecherche<T>) {
  const idPropre = useId()
  const id = idDonne ?? idPropre
  const interne = useRef<HTMLDivElement>(null)
  const racine = cadre ?? interne
  const champRecherche = useRef<HTMLInputElement>(null)
  const [recherche, poserRecherche] = useState(rechercheDepart)
  const [active, poserActive] = useState(-1)
  const [place, poserPlace] = useState<CSSProperties>({})
  // Un autre menu (le titre change : du destinataire a son document) repart d'une recherche vide.
  const [pourTitre, poserPourTitre] = useState(titre)
  if (pourTitre !== titre) {
    poserPourTitre(titre)
    poserRecherche('')
    poserActive(-1)
  }
  const trouvees = filtrerEntrees(entrees, recherche)
  const idEntree = (i: number) => `${id}-m${i}`

  // Sa place, recalculee quand la page defile dessous ou que la fenetre change de taille.
  useLayoutEffect(() => {
    const caler = () => {
      const cadreAncre = ancre.current
      if (!cadreAncre) return
      const r = cadreAncre.getBoundingClientRect()
      const enDessous = window.innerHeight - r.bottom - 8
      const enDessus = r.top - 8
      const [memeCote, autreCote] = dessous ? [enDessous, enDessus] : [enDessus, enDessous]
      const enBas = (memeCote >= HAUTEUR_MENU_MIN || memeCote >= autreCote) === dessous
      // Plus large qu'une case etroite, il reste dans la fenetre ; ses coordonnees, rapportees a son repere reel (placeListe.ts).
      const large = Math.min(Math.max(r.width, largeur), window.innerWidth - 16)
      const o = racine.current ? repereFixe(racine.current) : { x: 0, y: 0, bas: window.innerHeight }
      poserPlace({
        left: Math.max(8, Math.min(r.left, window.innerWidth - large - 8)) - o.x, width: large,
        ...(enBas ? { top: r.bottom + 4 - o.y, maxHeight: Math.min(HAUTEUR_MENU, enDessous) }
                  : { bottom: o.bas - r.top + 4, maxHeight: Math.min(HAUTEUR_MENU, enDessus) }),
      })
    }
    caler()
    const surDefile = (e: Event) => { if (!racine.current?.contains(e.target as Node)) caler() }
    window.addEventListener('scroll', surDefile, true)
    window.addEventListener('resize', caler)
    return () => { window.removeEventListener('scroll', surDefile, true); window.removeEventListener('resize', caler) }
  }, [ancre, dessous, largeur, racine])

  // Ouvert, il prend le focus dans sa recherche.
  useLayoutEffect(() => { champRecherche.current?.focus() }, [])

  // L'entree choisie au clavier reste visible dans une longue liste.
  useLayoutEffect(() => {
    if (active >= 0) document.getElementById(idEntree(active))?.scrollIntoView?.({ block: 'nearest' })
  }, [active, id])

  const prendre = (e: T | undefined) => { if (e && !e.inactive) choisir(e) }

  const surTouche = (e: KeyboardEvent<HTMLInputElement>) => {
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault()
        if (trouvees.length > 0) poserActive((active + 1) % trouvees.length)
        return
      case 'ArrowUp':
        e.preventDefault()
        if (trouvees.length > 0) poserActive(active <= 0 ? trouvees.length - 1 : active - 1)
        return
      case 'Enter':
        e.preventDefault()
        prendre(trouvees[active >= 0 ? active : trouvees.length === 1 ? 0 : -1])
        return
      case 'Escape':
        // Traitee : Echap ne ferme que le menu, l'affaire reste ouverte (ecouterEchap la laisse passer).
        e.preventDefault(); e.stopPropagation()
        fermer(true)
        return
      case 'Tab':
        fermer(false)
    }
  }

  return (
    <div ref={racine} id={id} className="rig-suggestions rig-suggestions--menu" role="dialog" aria-label={titre} style={place}
         // La recherche garde le focus : un clic sur une entree ne la fait pas sortir ; elle-meme se clique.
         onMouseDown={(e) => { if (e.target !== champRecherche.current) e.preventDefault() }}>
      <div className="rig-suggestions__tete">
        {retour && (
          <button type="button" className="rig-suggestions__retour" aria-label="Revenir à la liste" title="Revenir à la liste"
                  onClick={retour}>
            <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M10 3.5L5.5 8l4.5 4.5"></path></svg>
          </button>
        )}
        <span className="rig-suggestions__titre" title={titre}>{titre}</span>
        <span className="rig-suggestions__compte">{entrees.length}</span>
      </div>
      <label className="rig-suggestions__recherche">
        <svg className="rig-suggestions__loupe" viewBox="0 0 16 16" aria-hidden="true"><circle cx="7" cy="7" r="4.5"></circle><path d="M10.5 10.5l3 3"></path></svg>
        <input ref={champRecherche} type="search" value={recherche} placeholder={invite} aria-label={invite}
               autoComplete="off" spellCheck={false} role="combobox" aria-expanded={trouvees.length > 0}
               aria-controls={`${id}-entrees`} aria-autocomplete="list"
               aria-activedescendant={active >= 0 ? idEntree(active) : undefined}
               onChange={(e) => { poserRecherche(e.currentTarget.value); poserActive(-1) }}
               onKeyDown={surTouche}
               onBlur={sortie} />
      </label>
      <div id={`${id}-entrees`} className="rig-suggestions__entrees" role="listbox" aria-label={titre}>
        {trouvees.length === 0 && <div className="rig-suggestions__aucun">Aucun résultat pour « {recherche.trim()} »</div>}
        {trouvees.map((e, i) => (
          <EntreeAvecGroupe key={e.cle ?? e.valeur} entree={e} groupe={e.groupe !== undefined && e.groupe !== trouvees[i - 1]?.groupe}
                            id={idEntree(i)} active={i === active} recherche={recherche}
                            survol={() => poserActive(i)} prendre={() => prendre(e)} />
        ))}
      </div>
    </div>
  )
}

/** Une entree, precedee du titre de son groupe quand elle l'ouvre. */
function EntreeAvecGroupe({ entree: e, groupe, id, active, recherche, survol, prendre }:
  { entree: EntreeMenu, groupe: boolean, id: string, active: boolean, recherche: string, survol: () => void, prendre: () => void }) {
  return (
    <>
      {groupe && <div className="rig-suggestions__groupe" role="presentation">{e.groupe}</div>}
      <div id={id} role="option" aria-selected={active} aria-disabled={e.inactive || undefined}
           className={'rig-suggestions__option rig-suggestions__entree' + (e.inactive ? ' rig-suggestions__entree--inactive' : '')
                      + (e.alerte ? ' rig-suggestions__entree--alerte' : '')}
           onMouseEnter={survol} onClick={prendre}>
        <span className="rig-suggestions__textes">
          <span className="rig-suggestions__valeur"><Libelle valeur={e.valeur} texte={recherche} /></span>
          {e.detail && <span className="rig-suggestions__detail" title={e.detail}><Libelle valeur={e.detail} texte={recherche} /></span>}
          {e.alerte && <span className="rig-suggestions__alerte">{e.alerte}</span>}
        </span>
        {e.marque && <span className="rig-suggestions__deja">{e.marque}</span>}
      </div>
    </>
  )
}

// « TOUTES LES ACTIONS » DU DOSSIER (conv-3132, 23/12/2026 : « que la vue du dossier soit centrale et pouvoir faire toutes les actions
// depuis cette vue, sans repasser par l'accueil et les boutons de la bottom barre »).
//
// Un bouton de l'entete, a cote de la barre d'actions, ou la touche +, ouvre par-dessus la page tout ce que l'accueil et sa barre du bas
// ouvrent (Pont/PlanTravailToutesActions.cs) :
//   - SUR CE DOSSIER : les actions de la barre, puis les ecrans qui s'ouvrent sur lui, ranges par operation (memes noms, memes dessins) ;
//   - LE RESTE DU GREFFE : les ecrans qui ne designent pas un dossier (la composition d'une audience, le plan comptable).
// Un ecran s'ouvre dans son onglet, avec le retour « ← Dossier » ; fermer l'onglet ramene au dossier.
//
// Au clavier : la frappe filtre aussitot (chaque mot, dans le nom, ce que fait l'ecran et son operation), les fleches choisissent, Entree
// ouvre, Echap efface la frappe puis ferme.

import { useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react'
import { cleOnglet, IconeHaut } from '../accueil/nouveau/illustrationsBarre'
import { normaliser } from '../composants/ListeModerne'
import { demanderSignalement } from '../composants/SignalementDefaut'
import { infobulle, jouerAction } from './ActionsDossier'
import { ecouterEchapDabord } from './clavier'
import type { GestePlan, ToutesActionsVue, VerbeActionsVue } from './types'
import { Intitule } from '../composants/Vignette'

/** Une ligne : un ecran du greffe, ou une action de la barre du dossier. */
interface Ligne { cle: string; nom: string; detail: string; touche: string | null; ecran: boolean; refus: string | null; jouer: () => void }
interface Bloc { nom: string; domaine: string | null; lignes: Ligne[] }
interface Partie { titre: string; blocs: Bloc[] }

const nombre = (p: Partie) => p.blocs.reduce((n, b) => n + b.lignes.length, 0)

/** Les blocs dont une ligne repond a chaque mot tape ; le nom de l'operation compte pour toutes ses lignes (« dca », « audience compo »). */
export function filtrer(parties: Partie[], texte: string): Partie[] {
  const mots = normaliser(texte).split(/\s+/).filter(Boolean)
  if (mots.length === 0) return parties
  return parties.map((p) => ({
    ...p,
    blocs: p.blocs.map((b) => ({ ...b, lignes: b.lignes.filter((l) => {
      const dit = normaliser(`${b.nom} ${l.nom} ${l.detail}`)
      return mots.every((m) => dit.includes(m))
    }) })).filter((b) => b.lignes.length > 0),
  })).filter((p) => p.blocs.length > 0)
}

/** Le bouton de l'entete. */
export function BoutonToutesActions({ ouvert, plan }: { ouvert: boolean; plan: GestePlan }) {
  return (
    <button type="button" className={'rig-ta__bouton' + (ouvert ? ' rig-ta__bouton--ouvert' : '')} aria-expanded={ouvert} aria-haspopup="dialog"
            title="Tout ce que le greffe sait faire, ce dossier d'abord — touche +"
            onClick={() => plan(ouvert ? 'toutesActionsFermer' : 'toutesActionsOuvrir')}>
      <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3 3h4v4H3zM9 3h4v4H9zM3 9h4v4H3zM11 9v4M9 11h4" /></svg>
      Toutes les actions
    </button>
  )
}

export interface ProprietesToutesActions {
  vue: ToutesActionsVue
  verbes: VerbeActionsVue[]
  numero: string
  nom: string
  plan: GestePlan
  /** La copie avec avis de la page (useCopie, ActionsDossier.tsx). */
  copier: (texte: string, quoi: string) => void
}

export function ToutesActions({ vue, verbes, numero, nom, plan, copier }: ProprietesToutesActions) {
  const [texte, poserTexte] = useState('')
  const [choix, poserChoix] = useState(0)
  const boite = useRef<HTMLDivElement>(null), champ = useRef<HTMLInputElement>(null)

  const parties = useMemo<Partie[]>(() => {
    const ecrans = (surLeDossier: boolean): Bloc[] => vue.groupes.map((g) => ({
      nom: g.nom, domaine: g.domaine,
      lignes: g.ecrans.filter((e) => e.surLeDossier === surLeDossier).map((e): Ligne => ({
        cle: `${g.nom} ${e.code}`, nom: e.nom, detail: e.refus ?? e.detail, touche: null, ecran: true, refus: e.refus,
        jouer: () => plan('ecranDuDossier', { operation: g.nom, code: e.code }),
      })),
    }))
    const barre = verbes.map((v): Bloc => ({ nom: v.verbe, domaine: null, lignes: v.actions.map((a): Ligne => ({
      cle: a.code, nom: a.libelle, detail: infobulle(a), touche: a.touche, ecran: a.ecran, refus: a.refus ?? null,
      jouer: () => { plan('toutesActionsFermer'); jouerAction(a, plan, copier) },
    })) }))
    return [{ titre: 'Sur ce dossier', blocs: [...barre, ...ecrans(true)] }, { titre: 'Le reste du greffe', blocs: ecrans(false) }]
      .map((p) => ({ ...p, blocs: p.blocs.filter((b) => b.lignes.length > 0) })).filter((p) => p.blocs.length > 0)
  }, [vue, verbes, plan, copier])
  const montrees = useMemo(() => filtrer(parties, texte), [parties, texte])
  const lignes = useMemo(() => montrees.flatMap((p) => p.blocs.flatMap((b) => b.lignes)), [montrees])
  const vise = lignes[Math.min(choix, lignes.length - 1)]

  const fermer = () => plan('toutesActionsFermer')
  // Les ecoutes de la page ne se rebranchent pas a chaque frappe.
  const echap = useRef(fermer)
  echap.current = () => { if (texte) { poserTexte(''); poserChoix(0) } else fermer() }
  const dehors = useRef(fermer)
  dehors.current = fermer
  useEffect(() => {
    const avant = document.activeElement instanceof HTMLElement ? document.activeElement : null
    champ.current?.focus()
    const arreter = ecouterEchapDabord(() => echap.current())
    const pointer = (e: PointerEvent) => {
      const cible = e.target as Element
      // Son bouton le ferme lui-meme : ferme ici aussi, son clic le rouvrirait.
      if (!boite.current?.contains(cible) && !cible.closest?.('.rig-ta__bouton')) dehors.current()
    }
    document.addEventListener('pointerdown', pointer)
    return () => { arreter(); document.removeEventListener('pointerdown', pointer); if (avant?.isConnected) avant.focus() }
  }, [])
  // Il descend jusqu'au bas de la fenetre, d'ou que parte l'entete (une ou trois lignes de puces).
  useLayoutEffect(() => {
    const borner = () => { if (boite.current) boite.current.style.maxHeight = `${Math.max(220, window.innerHeight - boite.current.getBoundingClientRect().top - 14)}px` }
    borner()
    window.addEventListener('resize', borner)
    return () => window.removeEventListener('resize', borner)
  }, [])
  useEffect(() => { boite.current?.querySelector('.rig-ta__ligne--visee')?.scrollIntoView?.({ block: 'nearest' }) }, [vise?.cle])

  const touche = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault()
      if (lignes.length > 0) poserChoix((c) => (Math.min(c, lignes.length - 1) + (e.key === 'ArrowDown' ? 1 : -1) + lignes.length) % lignes.length)
    } else if (e.key === 'Enter' && vise) { e.preventDefault(); vise.jouer() }
  }

  return (
    <div ref={boite} className="rig-ta" role="dialog" aria-label={`Toutes les actions — dossier ${numero}`}>
      <div className="rig-ta__tete">
        <svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="7" cy="7" r="4.5" /><path d="m10.5 10.5 3.5 3.5" /></svg>
        <input ref={champ} type="text" className="rig-ta__champ" value={texte} placeholder={`Que faire sur ${numero}${nom && nom !== numero ? ` ${nom}` : ''} ?`}
               aria-label="Chercher une action" onChange={(e) => { poserTexte(e.target.value); poserChoix(0) }} onKeyDown={touche} />
        <button type="button" className="rig-ta__outil" onClick={() => { fermer(); plan('paletteOuvrir') }}>Chercher un autre dossier<kbd>Ctrl K</kbd></button>
        <button type="button" className="rig-ta__outil" onClick={() => { fermer(); demanderSignalement() }}>Signaler un défaut</button>
        <button type="button" className="rig-ta__croix" title="Fermer (Echap)" aria-label="Fermer" onClick={fermer}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6 6 18" /></svg>
        </button>
      </div>
      <div className="rig-ta__corps">
        {montrees.map((p) => (
          <section key={p.titre} aria-label={p.titre}>
            <Intitule balise="h2" className="rig-ta__partie">{p.titre}<b>{nombre(p)}</b></Intitule>
            <div className="rig-ta__blocs">
              {p.blocs.map((b) => (
                <div key={b.nom} className="rig-ta__bloc" role="group" aria-label={b.nom}>
                  <h3 className="rig-ta__operation">{b.domaine && <IconeHaut cle={cleOnglet({ titre: b.nom, teinte: b.domaine })} />}{b.nom}</h3>
                  {b.lignes.map((l) => (
                    <button key={l.cle} type="button" title={l.detail} className={'rig-ta__ligne' + (texte && l === vise ? ' rig-ta__ligne--visee' : '')}
                            {...(l.refus ? { 'aria-disabled': 'true' as const } : {})} onClick={l.jouer}>
                      <span>{l.nom}</span>
                      {l.touche !== null && <>{' '}<kbd>{l.touche}</kbd></>}
                    </button>
                  ))}
                </div>
              ))}
            </div>
          </section>
        ))}
        {lignes.length === 0 && (
          <p className="rig-ta__rien" role="status">Aucune action ne porte « {texte.trim()} ».{' '}
            <button type="button" onClick={() => { fermer(); plan('paletteOuvrir') }}>Chercher un dossier, une société…</button></p>
        )}
      </div>
    </div>
  )
}

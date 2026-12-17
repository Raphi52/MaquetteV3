// LE NOUVEL ACCUEIL (conv-2630, 16/12/2026) : la recherche sur toute la largeur, huit cartes au plus, et une barre en
// bas qui change de groupe. Ni menu de gauche, ni grille de tuiles : l'ancien accueil les garde (composants/Accueil.tsx),
// un interrupteur des reglages passe de l'un a l'autre.
//
// Au repos, une carte par famille de dossiers qui attend. Un bouton de la barre, une fleche ou une carte montre un autre
// groupe, TOUJOURS a la meme place. Le contenu vient de Pont/NouvelAccueil.cs, range par groupes.ts ; chaque theme a sa
// matiere de cartes (habits.ts) et son fond (../fond/). Le groupe montre n'est pas retenu : l'accueil s'ouvre au repos.

import { useCallback, useEffect, useRef, useState } from 'react'
import type { GestePlan, PaletteVue } from '../../plan/types'
import { demanderSignalement } from '../../composants/SignalementDefaut'
import { FondTheme } from '../FondTheme'
import { fondDe } from '../fond/themes'
import { IconeMenu } from '../IconeMenu'
import { Recherche } from '../Recherche'
import { RondProfil } from '../RondProfil'
import { arreter, type GesteAccueil, type NouvelAccueilVue, type VuePlanAccueil } from '../types'
import { Definitions } from './anneaux'
import { Carte } from './Carte'
import { boutonAllume, boutonsOperations, colonnes, groupeDe, onglets, retourDe, totalEnAttente, voisin, type Action } from './groupes'
import { habitDe } from './habits'
import { Reglages } from './Reglages'

export interface ProprietesNouvelAccueil {
  vue: VuePlanAccueil
  nouveau: NouvelAccueilVue
  theme: string
  /** Un ecran ou un dossier est ouvert par-dessus : le fond ne se dessine plus. */
  couvert: boolean
  geste: GesteAccueil
  palette: PaletteVue | null
  plan?: GestePlan
}

function Chevron({ vers }: { vers: 'gauche' | 'droite' }) {
  return <svg className="na-icone" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.3" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={vers === 'gauche' ? 'm15 18-6-6 6-6' : 'm9 18 6-6-6-6'} /></svg>
}

// Maquette de conv-2630, message 21, fin.js (demo). Une seule lecture par thème.
// Les rangs partent de zéro. Les billets restent au dos jusqu'à la fin de la séquence.
const CADRANS = [0, 1, 3, 7], BILLETS = [0, 3, 6]
function useApercu(theme: string, billet: boolean, disponible: boolean, nombre: number) {
  const [etape, avancer] = useState<number | null>(-1)
  const suite = billet ? BILLETS : CADRANS
  const longueur = suite.filter((rang) => rang < nombre).length
  useEffect(() => { avancer(-1) }, [theme])
  useEffect(() => {
    if (!disponible || !longueur || etape === null) return
    const fin = etape + 1 >= longueur
    const delai = etape < 0 ? 4000 : fin ? 1300 + 900 : 1300
    const attente = window.setTimeout(() => avancer(fin ? null : etape + 1), delai)
    return () => window.clearTimeout(attente)
  }, [disponible, longueur, etape, theme])

  // Le clic qui ferme les réglages du nouveau thème doit laisser commencer son aperçu.
  const arreter = disponible && etape !== null ? () => avancer(null) : undefined
  const apercu = (rang: number) => {
    if (!disponible || etape === null) return null
    const i = suite.indexOf(rang)
    return i >= 0 && (billet ? i <= etape : i === etape) ? i : null
  }
  return { apercu, arreter, enCours: etape !== null && etape >= 0 }
}

export function NouvelAccueil({ vue, nouveau, theme, couvert, geste, palette, plan }: ProprietesNouvelAccueil) {
  const [demande, montrer] = useState('')
  const habit = habitDe(theme), groupe = groupeDe(nouveau, demande), { entete } = vue, { phrase } = entete
  const arrivees = nouveau.familles.find((f) => f.code === 'arrivees')?.attentes.reduce((s, a) => s + a.nombre, 0) ?? 0
  const allume = groupe.groupe && boutonAllume(nouveau, groupe.groupe), attend = totalEnAttente(nouveau)
  const billet = habit.matiere === 'billet'
  const { apercu, arreter: interrompre, enCours } = useApercu(theme, billet,
    !couvert && !groupe.groupe && !palette && !entete.panneauOuvert, groupe.cartes.length)

  // `agir` ne change jamais d'un rendu a l'autre : les cartes inchangees ne se redessinent pas.
  const gesteCourant = useRef(geste)
  useEffect(() => { gesteCourant.current = geste }, [geste])
  const agir = useCallback((action: Action) => {
    if ('groupe' in action) montrer(action.groupe)
    else gesteCourant.current(action.geste, action.valeur)
  }, [])
  /** Le bouton du groupe deja montre le referme. */
  const basculer = (g: string) => montrer(allume === g ? '' : g)

  return (
    <div className={`rig-na rig-na--${habit.matiere}${habit.matiere === 'billet' ? '' : ' rig-na--cadran'}${habit.nuit ? ' rig-na--nuit' : ''}${fondDe(theme).matiere === 'tableau' ? ' rig-na--tableau' : ''}`} style={habit.style}
         onPointerDownCapture={interrompre} onClickCapture={interrompre} onKeyDownCapture={interrompre}
         onKeyDown={(e) => { if (e.key === 'Escape' && groupe.groupe && !palette && !entete.panneauOuvert) { e.stopPropagation(); montrer(retourDe(nouveau, groupe.groupe)) } }}>
      <Definitions habit={habit} />
      {/* Une toile neuve par theme : le dessin precedent part avec la sienne. */}
      <FondTheme key={theme} theme={theme} visible={!couvert} />
      <div className="na-page">
        <div className="na-tete">
          <Recherche geste={geste} palette={palette} {...(plan ? { plan } : {})} />
          <div className="na-resume">
            <div className="na-titre">
              {groupe.groupe
                ? (
                  <>
                    <button type="button" className="na-retour" title="Revenir" aria-label="Revenir" onClick={() => montrer(retourDe(nouveau, groupe.groupe))}><Chevron vers="gauche" /></button>
                    <h1>{groupe.titre}</h1>
                    <span>{[groupe.detail, groupe.pages > 1 ? `page ${groupe.page} sur ${groupe.pages}` : ''].filter(Boolean).join(', ')}</span>
                  </>
                )
                : <h1><b>{attend}</b> {attend > 1 ? 'dossiers attendent' : 'dossier attend'}</h1>}
            </div>
            <div className="na-chiffres">
              <span><b>{arrivees}</b> {arrivees > 1 ? 'arrivées' : 'arrivée'}</span>
              {phrase.traites !== null && <span><b>{phrase.traites.replace(/ /g, ' ')}</b> traités</span>}
              {phrase.horsDelaiConnu && <span className={phrase.horsDelai > 0 ? 'na-chiffres__alerte' : ''}><b>{phrase.horsDelai}</b> hors délai légal</span>}
              <span className="na-outils">
                <button type="button" className={'na-outil' + (entete.panneauOuvert ? ' na-outil--ouvert' : '')} title="Réglages de l'accueil : thème, ancien accueil" aria-label="Réglages de l'accueil"
                        aria-expanded={entete.panneauOuvert} onClick={() => geste('panneauTuiles')} onMouseDown={arreter}><IconeMenu dessin="curseurs" classe="na-icone" /></button>
                {entete.panneauOuvert && entete.panneau && <Reglages panneau={entete.panneau} ancien={false} geste={geste} />}
                <button type="button" className="na-outil" title="Signaler un défaut à Amitel (Ctrl Maj D)" aria-label="Signaler un défaut" onClick={() => demanderSignalement()} onMouseDown={arreter}><IconeMenu dessin="drapeau" classe="na-icone" /></button>
                {entete.profil && <RondProfil profil={entete.profil} geste={geste} />}
              </span>
            </div>
          </div>
        </div>

        <main className="na-milieu">
          <button type="button" className="na-fleche na-fleche--gauche" aria-label="Groupe précédent" title="Groupe précédent" onClick={() => montrer(voisin(nouveau, groupe.groupe, -1))}><Chevron vers="gauche" /></button>
          {/* Une cle par groupe : ses cartes arrivent l'une apres l'autre, sans herite de l'etat des precedentes. */}
          <div key={`${groupe.groupe}|${theme}`} className="na-cartes" data-cartes={groupe.cartes.length} style={{ gridTemplateColumns: `repeat(${colonnes(groupe.cartes.length)}, minmax(0, 1fr))` }}
               onPointerMove={!billet && interrompre ? (e) => {
                 if (enCours || (e.target as Element).closest('.na-zone')) interrompre()
               } : undefined} onFocusCapture={interrompre}>
            {groupe.cartes.map((carte, rang) => <Carte key={carte.cle} carte={carte} rang={rang} habit={habit} agir={agir} apercu={apercu(rang)} />)}
            {!groupe.cartes.length && <p className="na-vide">{groupe.groupe ? 'Rien à montrer ici pour l\'instant.' : 'Rien n\'attend.'}</p>}
          </div>
          <button type="button" className="na-fleche na-fleche--droite" aria-label="Groupe suivant" title="Groupe suivant" onClick={() => montrer(voisin(nouveau, groupe.groupe, 1))}><Chevron vers="droite" /></button>
        </main>

        <nav className="na-barre" aria-label="Groupes de l'accueil">
          <div className="na-onglets">
            {onglets(nouveau).map((o) => (
              <button key={o.groupe} type="button" aria-pressed={allume === o.groupe} onClick={() => basculer(o.groupe)}><span>{o.nom}</span><b>{o.nombre}</b></button>
            ))}
          </div>
          <div className="na-operations">
            {boutonsOperations(nouveau).map((b) => (
              <button key={b.groupe} type="button" className={`na-operation na-operation--${b.domaine}`} title={b.ecrans} aria-pressed={allume === b.groupe} onClick={() => basculer(b.groupe)}>
                {b.operation ? <IconeMenu operation={b.operation} classe="na-icone" /> : <IconeMenu dessin="calculatrice" classe="na-icone" />}
                <span>{b.nom.replace(' de ', ' de ')}</span>
              </button>
            ))}
          </div>
        </nav>
      </div>
    </div>
  )
}

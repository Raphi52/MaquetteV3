// SCELLEMENT DE CIRE & PILE QUI GLISSE (/draft conv-2396, 06/12/2026,
// tour 3 proposition 1 « Goutte coulee & poincon »).
// Au clic sur « Valider le dossier » :
//   1. Goutte coulee : la flaque de cire brique-terracotta vernie s'etale ;
//   2. Poincon : le blason or (balance + VALIDE + code greffe) s'y enfonce
//      avec reflet diagonal, onde doree, eclats, recul du dossier et cascade
//      1->N sur les pastilles des etapes ;
//   3. Enchainement : le compteur laiton roule dans l'entete (N -> N+1 valides)
//      puis, s'il reste un dossier suivant, le dossier scelle glisse a gauche
//      et le suivant remonte aussitot de la pile.

import { useCallback, useEffect, useRef, useState } from 'react'
import type { DossierSuivantVue, GestePlan, ScellementVue } from './types'

export type PhaseScellement = 'repos' | 'frappe' | 'glisse' | 'pose' | 'entree'

/** Durees de la choregraphie (ms) : nerveuse pour pousser a enchainer. */
export const DELAI_GLISSE_MS = 1280
export const DELAI_SUIVANT_MS = 1660
export const DELAI_POSE_MS = 1150
export const DELAI_ENTREE_MS = 320

export interface EtatScellement {
  phase: PhaseScellement
  /** Cle incrementee a chaque frappe pour rejouer proprement les animations CSS. */
  cle: number
  /** Compteur roulant affiche pendant et apres la frappe. */
  avant: number
  apres: number
  roule: boolean
  /** Prochain dossier capture au clic (affiche sur la carte de pile pendant le glissement). */
  suivant: DossierSuivantVue | null
  /** Vrai tant qu'une animation de scellement ou le sceau pose est a l'ecran. */
  afficherSceau: boolean
  /** Vrai quand le compteur doit figurer dans l'entete (au moins 1 valide ou frappe en cours). */
  afficherCompteur: boolean
  /** Declenche la validation C# et lance la sequence « Goutte coulee & poincon ». */
  declencher: () => void
  /** Annule le glissement automatique vers le dossier suivant (ex. Echap ou Rouvrir). */
  annulerEnchainement: () => void
}

export function useScellementCire({
  numero,
  valide,
  scellement,
  plan,
}: {
  numero: string
  valide: boolean
  scellement: ScellementVue | null
  plan: GestePlan
}): EtatScellement {
  const [phase, setPhase] = useState<PhaseScellement>('repos')
  const [cle, setCle] = useState(0)
  const [avant, setAvant] = useState(scellement?.valides ?? 0)
  const [apres, setApres] = useState(scellement?.valides ?? 0)
  const [roule, setRoule] = useState(false)
  const [cible, setCible] = useState<DossierSuivantVue | null>(null)

  const timers = useRef<number[]>([])
  const attenteEntree = useRef<string | null>(null)
  const numeroPrecedent = useRef(numero)
  const validePrecedent = useRef(valide)
  const planCourant = useRef(plan)
  planCourant.current = plan

  const viderTimers = useCallback(() => {
    for (const id of timers.current) window.clearTimeout(id)
    timers.current = []
  }, [])

  useEffect(() => () => viderTimers(), [viderTimers])

  // Changement de dossier : soit on vient d'enchainer (entree depuis la pile), soit navigation libre.
  useEffect(() => {
    if (numeroPrecedent.current === numero) return
    numeroPrecedent.current = numero
    viderTimers()
    setRoule(false)
    setCible(null)
    if (attenteEntree.current === numero) {
      attenteEntree.current = null
      setPhase('entree')
      timers.current.push(window.setTimeout(() => setPhase('repos'), DELAI_ENTREE_MS))
    } else {
      attenteEntree.current = null
      setPhase('repos')
    }
  }, [numero, viderTimers])

  // « Rouvrir la saisie » (valide passe de true a false sur le meme dossier) : retire le sceau et annule la suite.
  useEffect(() => {
    const etaitValide = validePrecedent.current
    validePrecedent.current = valide
    if (etaitValide && !valide) {
      viderTimers()
      attenteEntree.current = null
      setRoule(false)
      setCible(null)
      setPhase('repos')
    }
  }, [valide, viderTimers])

  // Synchronise le compteur au repos avec le compte reel du C#.
  const totalReel = scellement?.valides ?? 0
  useEffect(() => {
    if (phase === 'repos' || phase === 'entree') {
      setAvant(totalReel)
      setApres(totalReel)
      setRoule(false)
    }
  }, [totalReel, phase])

  const annulerEnchainement = useCallback(() => {
    viderTimers()
    attenteEntree.current = null
    setCible(null)
    setPhase((courant) => (courant === 'frappe' || courant === 'glisse' ? 'pose' : courant))
  }, [viderTimers])

  // Echap pendant la pause apres frappe garde l'utilisateur sur le dossier scelle au lieu de glisser.
  useEffect(() => {
    if (phase !== 'frappe' || !cible) return
    const surTouche = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return
      e.preventDefault()
      e.stopImmediatePropagation()
      annulerEnchainement()
    }
    window.addEventListener('keydown', surTouche, true)
    return () => window.removeEventListener('keydown', surTouche, true)
  }, [phase, cible, annulerEnchainement])

  const declencher = useCallback(() => {
    // La validation C# part aussitot : aucune donnee ne depend de la fin de l'animation.
    planCourant.current('valider')
    viderTimers()

    const base = scellement?.valides ?? 0
    const prochain = scellement?.suivant ?? null
    setAvant(base)
    setApres(base + 1)
    setRoule(true)
    setCible(prochain)
    setCle((n) => n + 1)
    setPhase('frappe')

    if (prochain) {
      timers.current.push(window.setTimeout(() => setPhase('glisse'), DELAI_GLISSE_MS))
      timers.current.push(
        window.setTimeout(() => {
          attenteEntree.current = prochain.numero
          planCourant.current('dossierSuivant', prochain.numero)
        }, DELAI_SUIVANT_MS)
      )
    } else {
      timers.current.push(window.setTimeout(() => setPhase('pose'), DELAI_POSE_MS))
    }
  }, [scellement, viderTimers])

  return {
    phase,
    cle,
    avant,
    apres,
    roule,
    suivant: cible,
    afficherSceau: phase === 'frappe' || phase === 'glisse' || phase === 'pose',
    afficherCompteur: totalReel > 0 || phase === 'frappe' || phase === 'glisse' || phase === 'pose',
    declencher,
    annulerEnchainement,
  }
}

/** Separe le prefixe commun de la fin qui roule (ex. 12->13 : prefixe « 1 », rouleau « 2 »->« 3 »). */
function decouperRouleau(avant: number, apres: number): { fixe: string; bas: string; haut: string } {
  const a = String(avant)
  const b = String(apres)
  if (a === b) return { fixe: a, bas: '', haut: '' }
  if (a.length !== b.length) return { fixe: '', bas: a, haut: b }
  let i = 0
  while (i < a.length && a[i] === b[i]) i++
  return { fixe: a.slice(0, i), bas: a.slice(i), haut: b.slice(i) }
}

/** Pastille laiton de l'entete : compte les dossiers valides avec rouleau mecanique N -> N+1. */
export function CompteurScellement({
  avant,
  apres,
  roule,
  cle,
  suivant,
}: {
  avant: number
  apres: number
  roule: boolean
  cle: number
  suivant: DossierSuivantVue | null
}) {
  const { fixe, bas, haut } = decouperRouleau(avant, apres)
  const totalAffiche = roule ? apres : avant
  const libelle = totalAffiche <= 1 ? 'validé' : 'validés'
  const titre = suivant
    ? `${totalAffiche} dossier(s) validé(s) — suivant : ${suivant.numero} ${suivant.objet}`
    : `${totalAffiche} dossier(s) validé(s)`

  return (
    <span
      key={roule ? `pop-${cle}` : 'fixe'}
      className={'rig-sceau-compteur' + (roule ? ' rig-sceau-compteur--pop' : '')}
      title={titre}
      aria-live="polite"
    >
      <svg viewBox="0 0 16 16" className="rig-sceau-compteur__ico" aria-hidden="true">
        <rect x="2" y="3" width="12" height="9" rx="1.6" fill="none" stroke="currentColor" strokeWidth="1.5" />
        <path d="M4.5 14h7" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" />
      </svg>
      <span className="rig-sceau-compteur__chiffres">
        {fixe && <span>{fixe}</span>}
        {bas && (
          <span className="rig-sceau-compteur__rouleau">
            <span className="rig-sceau-compteur__col">
              <span>{bas}</span>
              <span>{haut}</span>
            </span>
          </span>
        )}
      </span>
      <span className="rig-sceau-compteur__libelle">{libelle}</span>
    </span>
  )
}

/** Formate la date du jour au format JJ/MM/AAAA pour le bandeau de scellement. */
function dateDuJour(): string {
  const maintenant = new Date()
  const j = String(maintenant.getDate()).padStart(2, '0')
  const m = String(maintenant.getMonth() + 1).padStart(2, '0')
  return `${j}/${m}/${maintenant.getFullYear()}`
}

/**
 * La couche « Goutte coulee & poincon » + barre noire de scellement + carte de pile :
 *   - derriere le corps : apercu du dossier suivant (« SUIVANT ») qui remonte au glissement ;
 *   - en surcouche pendant la frappe : voile fume leger et barre noire a double filet or
 *     portant le numero/objet du dossier et le greffe/date ;
 *   - au centre de la barre : flaque de cire brique-terracotta vernie puis blason or grave
 *     du code greffe, anneau dore et 6 eclats radiaux (pointer-events: none, ne bloque aucun clic).
 */
export function SceauCire({
  phase,
  cle,
  numero,
  objet,
  greffe,
  suivant,
  avecDocument,
}: {
  phase: PhaseScellement
  cle: number
  numero: string
  objet: string
  greffe: string
  suivant: DossierSuivantVue | null
  avecDocument: boolean
}) {
  const codeGreffe = greffe.trim() || 'RCS'
  const classePosition =
    phase === 'pose'
      ? avecDocument
        ? 'rig-sceau-zone--doc'
        : 'rig-sceau-zone--centre'
      : 'rig-sceau-zone--barre'
  const libelleGreffe = greffe.trim() ? 'GREFFE ' + greffe.trim() : 'RCS'

  return (
    <>
      {suivant && (phase === 'frappe' || phase === 'glisse') && (
        <div
          className={'rig-sceau-pile' + (phase === 'glisse' ? ' rig-sceau-pile--monte' : '')}
          aria-hidden="true"
        >
          <div className="rig-sceau-pile__carte">
            <div className="rig-sceau-pile__entete">
              <span className="rig-sceau-pile__kicker">DOSSIER SUIVANT</span>
              <span className="rig-sceau-pile__badge">SUIVANT</span>
            </div>
            <div className="rig-sceau-pile__titre">
              <span className="rig-sceau-pile__num">{suivant.numero}</span>
              <span className="rig-sceau-pile__obj">{suivant.objet}</span>
            </div>
            {suivant.siren && (
              <div className="rig-sceau-pile__meta">SIREN {suivant.siren}</div>
            )}
          </div>
        </div>
      )}
      <div
        key={'voile-' + cle}
        className={'rig-sceau-voile rig-sceau-voile--' + phase}
        aria-hidden="true"
      />
      <div
        key={'barre-' + cle}
        className={'rig-sceau-barre rig-sceau-barre--' + phase}
        aria-hidden="true"
      >
        <div className="rig-sceau-barre__meta">
          <span className="rig-sceau-barre__titre">{'DOSSIER ' + numero}</span>
          <span className="rig-sceau-barre__sous">{objet}</span>
        </div>
        <div className="rig-sceau-barre__meta rig-sceau-barre__meta--droite">
          <span className="rig-sceau-barre__titre">{libelleGreffe}</span>
          <span className="rig-sceau-barre__sous">{'VALIDÉ · ' + dateDuJour()}</span>
        </div>
      </div>
      <div
        key={cle}
        className={
          'rig-sceau-zone ' +
          classePosition +
          ' rig-sceau-zone--' +
          phase
        }
        aria-hidden="true"
      >
        <div className="rig-sceau-pose">
          <div className="rig-sceau-anneau" />
          <span className="rig-sceau-eclat rig-sceau-eclat--1" />
          <span className="rig-sceau-eclat rig-sceau-eclat--cire rig-sceau-eclat--2" />
          <span className="rig-sceau-eclat rig-sceau-eclat--3" />
          <span className="rig-sceau-eclat rig-sceau-eclat--4" />
          <span className="rig-sceau-eclat rig-sceau-eclat--cire rig-sceau-eclat--5" />
          <span className="rig-sceau-eclat rig-sceau-eclat--6" />
          <div className="rig-sceau-medaille">
            <div className="rig-sceau-flaque">
              <svg viewBox="0 0 120 120" className="rig-sceau-svg">
                <defs>
                  <radialGradient id="rigCireFlaque" cx="34%" cy="28%" r="72%">
                    <stop offset="0%" stopColor="#F29463" />
                    <stop offset="42%" stopColor="#B84922" />
                    <stop offset="82%" stopColor="#7B250F" />
                    <stop offset="100%" stopColor="#4A1306" />
                  </radialGradient>
                </defs>
                <path
                  d="M60 4 C68 4,72 10,79 9 C86 8,92 14,96 20 C102 25,109 29,111 37 C114 44,117 51,115 59 C114 66,117 73,113 80 C109 87,107 95,100 99 C93 104,88 111,79 112 C71 113,65 117,57 115 C49 113,41 116,34 111 C27 107,20 105,15 98 C10 91,6 85,7 76 C8 68,4 61,7 53 C9 45,9 36,15 29 C21 22,25 14,34 11 C42 8,51 4,60 4 Z"
                  fill="url(#rigCireFlaque)"
                  stroke="#471307"
                  strokeWidth="1.5"
                />
                <path
                  d="M27 36 A38 38 0 0 1 82 23"
                  fill="none"
                  stroke="#FFF6E0"
                  strokeWidth="4.5"
                  strokeLinecap="round"
                  opacity="0.38"
                />
                <circle cx="88" cy="34" r="3.4" fill="#FFF2D6" opacity="0.32" />
              </svg>
            </div>
            <div className="rig-sceau-poincon">
              <svg viewBox="0 0 120 120" className="rig-sceau-svg">
                <defs>
                  <radialGradient id="rigCireCreux" cx="56%" cy="60%" r="58%">
                    <stop offset="0%" stopColor="#9B3818" />
                    <stop offset="100%" stopColor="#531708" />
                  </radialGradient>
                  <linearGradient id="rigCireOr" x1="0" y1="0" x2="1" y2="1">
                    <stop offset="0%" stopColor="#FFF0C4" />
                    <stop offset="50%" stopColor="#D8A03F" />
                    <stop offset="100%" stopColor="#8A5E14" />
                  </linearGradient>
                </defs>
                <circle cx="60" cy="60" r="42" fill="url(#rigCireCreux)" stroke="url(#rigCireOr)" strokeWidth="3" />
                <circle
                  cx="60"
                  cy="60"
                  r="36"
                  fill="none"
                  stroke="#F8DF9E"
                  strokeWidth="1"
                  strokeDasharray="2.5 2.5"
                  opacity="0.9"
                />
                <g stroke="#FCE7B2" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" fill="none">
                  <path d="M60 35v22" />
                  <path d="M47 41h26" />
                  <path d="M49 41l-4 9h8z" />
                  <path d="M71 41l-4 9h8z" />
                  <path d="M53 57h14" />
                </g>
                <text
                  x="60"
                  y="72"
                  textAnchor="middle"
                  fill="#FFF0C4"
                  fontFamily="Segoe UI, sans-serif"
                  fontSize="11.5"
                  fontWeight="800"
                  letterSpacing="1.8"
                >
                  VALIDÉ
                </text>
                <text
                  x="60"
                  y="84"
                  textAnchor="middle"
                  fill="#ECC980"
                  fontFamily="Consolas, monospace"
                  fontSize="7.5"
                  fontWeight="700"
                  letterSpacing="1"
                >
                  {'GREFFE ' + codeGreffe}
                </text>
              </svg>
              <div className="rig-sceau-reflet" />
            </div>
          </div>
        </div>
      </div>
    </>
  )
}

// LES SIX CADRANS (conv-2630) : le fond et l'anneau de chaque matiere. Le rangement, lui, est le meme partout
// (Carte.tsx) : le nombre au centre, un morceau d'anneau par type de dossiers, les etats a droite.
//
// Sous la souris, chaque part a une ZONE qui ne bouge jamais : seul le dessin au-dessous reagit (`lu`), sinon le
// morceau qui grossit fuirait la souris. Les couleurs et les effets sont dans wwwroot/rig-nouvel-accueil.css.

import type { CSSProperties, ReactNode } from 'react'
import { brillants, ETOILES, FACETTES, hasard, partsDe, PIERRES, point, rayons, rosace, secteur, sertir, trait, vitresAutour, vitresDe, type Part, type Parts } from './geometrie'
import type { CarteAccueil, Morceau } from './groupes'
import type { Habit, Matiere } from './habits'

export type MatiereCadran = Exclude<Matiere, 'billet'>

interface Contexte {
  carte: CarteAccueil
  parts: Parts
  /** Le rang de la carte dans le groupe : chaque carte a son dessin. */
  rang: number
  habit: Habit
  /** Le morceau sous la souris. */
  lu: string | null
}
interface Cadran {
  /** Le vide entre deux parts, et la plus petite part qui se vise encore. */
  ecart: number
  minimum: number
  fond: (c: Contexte) => ReactNode
  anneau: (c: Contexte) => ReactNode
}

const variables = (v: Record<string, string | number>) => v as CSSProperties
const NUANCES = [0, 16, 30, 42]
/** Les types d'un meme etat gardent sa teinte, de plus en plus attenuee. */
const nuance = (part: Part, force = 1) => variables({ '--na-nuance': `${Math.round(NUANCES[Math.min(3, part.rang)]! * force)}%` })

/** Les parts de l'anneau, une par type ; celle qu'on lit porte `na-lu`. */
function Pleines({ parts, lu, force = 1, classe = 'na-part', children }: { parts: Parts, lu: string | null, force?: number, classe?: string, children: (part: Part, i: number) => ReactNode }) {
  return parts.pleines.map((part, i) => (
    <g key={part.morceau?.id ?? i} className={`${classe} na-${part.teinte}${part.morceau && part.morceau.id === lu ? ' na-lu' : ''}`} style={nuance(part, force)}>{children(part, i)}</g>
  ))
}
const reste = (parts: Parts, r0: number, r1: number, bord = .008) => parts.reste && <path className="na-reste" d={secteur(r0, r1, parts.reste[0] + bord, parts.reste[1] - bord)} />
const objectif = (parts: Parts, r0: number, r1: number) => parts.objectif !== undefined && <path className="na-objectif" d={trait(r0, r1, parts.objectif)} />
const email = (part: Part, r0: number, r1: number) => <><path className="na-email" d={secteur(r0, r1, part.a, part.b)} /><path className="na-brillant" d={secteur(r0, r1, part.a, part.b)} /></>

const CADRANS: Record<MatiereCadran, Cadran> = {
  // Une carte gravee au metal, comme un titre : l'anneau est au coeur de la rosace.
  gravure: {
    ecart: .012, minimum: .022,
    fond: ({ rang }) => <><i className="na-rosace" style={{ maskImage: rosace(rang) }} /><i className="na-voile-gravure" /></>,
    anneau: ({ parts, lu }) => (
      <>
        <circle className="na-metal" r="20.6" strokeWidth=".45" />
        <circle className="na-metal" r="13.4" strokeWidth=".3" />
        {reste(parts, 14.4, 19.6)}
        {parts.pleines.length
          ? <Pleines parts={parts} lu={lu}>{(p) => email(p, 14.4, 19.6)}</Pleines>
          : Array.from({ length: 36 }, (_, j) => <path key={j} className="na-metal" strokeWidth=".55" d={trait(14.8, j % 3 ? 17.4 : 19.4, j / 36)} />)}
        {objectif(parts, 12.6, 21.6)}
      </>
    ),
  },

  // Un cadran de montre : le repere de metal court jusqu'au type qu'on lit, puis revient a sa place.
  horloge: {
    ecart: .012, minimum: .022,
    fond: () => null,
    anneau: ({ parts, lu }) => {
      const lue = parts.pleines.find((p) => p.morceau?.id === lu) ?? parts.pleines[0]
      return (
        <>
          <circle className="na-lunette" r="21.4" strokeWidth="2.6" />
          <circle className="na-rehaut" r="19.9" strokeWidth=".4" />
          {Array.from({ length: 60 }, (_, j) => <path key={j} className="na-metal" strokeWidth={j % 5 ? '.22' : '.62'} d={trait(j % 5 ? 18.5 : 17.9, 19.4, j / 60)} />)}
          {reste(parts, 13.7, 17, .01)}
          {parts.pleines.length
            ? <Pleines parts={parts} lu={lu} force={1.05}>{(p) => email(p, 13.7, 17)}</Pleines>
            : Array.from({ length: 12 }, (_, j) => <path key={j} className="na-metal" strokeWidth="1.15" strokeLinecap="round" d={trait(13.9, 16.6, j / 12)} />)}
          {objectif(parts, 13.2, 17.6)}
          <g className="na-repere" style={variables({ '--na-angle': `${((lue ? (lue.a + lue.b) / 2 : 0) * 360).toFixed(1)}deg` })}><path d="M0 -13.3L-2.1 -9.3L0 -10.3L2.1 -9.3Z" /></g>
        </>
      )
    },
  },

  // Un anneau serti : des brillants a la couleur de l'etat, des diamants pour ce qui reste.
  pierres: {
    ecart: 0, minimum: .045,
    fond: () => <i className="na-reflet" />,
    anneau: ({ parts, lu, rang }) => {
      const serties = sertir(parts), prises = serties.reduce((n, l) => n + l.length, 0), vides = Array.from({ length: PIERRES - prises }, (_, j) => prises + j), orne = !parts.pleines.length
      return (
        <>
          <circle className="na-lunette" r="17" strokeWidth="7.2" />
          <circle className="na-gorge" r="17" strokeWidth="6.1" />
          {Array.from({ length: PIERRES }, (_, j) => [14.15, 19.85].map((r) => <circle key={`${j}-${r}`} className="na-griffe" transform={`translate(${point(r, j / PIERRES)})`} r=".62" />))}
          {orne && <g className="na-domaine"><Brillants rangs={vides.filter((j) => j % 2)} /></g>}
          {vides.length > 0 && <g className="na-diamant"><Brillants rangs={orne ? vides.filter((j) => !(j % 2)) : vides} /></g>}
          <Pleines parts={parts} lu={lu} force={.6}>{(_, i) => <Brillants rangs={serties[i] ?? []} />}</Pleines>
          {objectif(parts, 12.2, 22.4)}
          {[.04, .4, .71].map((part, j) => (
            <path key={part} className="na-eclat" style={variables({ '--na-retard': `${(rang * .7 + j * 1.9).toFixed(1)}s` })}
                  transform={`translate(${point(18.4, (Math.floor((part + hasard(rang * 7 + j) * .22) * PIERRES) + .42) / PIERRES)}) scale(${(.75 + .6 * hasard(rang + j * 3)).toFixed(2)})`}
                  d="M0 -3Q.22 -.22 3 0Q.22 .22 0 3Q-.22 .22 -3 0Q-.22 -.22 0 -3Z" />
          ))}
        </>
      )
    },
  },

  // Un disque noir et sa couronne de lumiere ; la part qu'on lit s'embrase.
  eclipse: {
    ecart: .01, minimum: .022,
    fond: ({ rang }) => (
      <>
        <i className="na-etoiles" style={{ backgroundImage: ETOILES, backgroundPosition: `${(rang * 37) % 100}% ${(rang * 61) % 100}%` }} />
        <i className="na-halo" />
        <i className="na-rayons" style={variables({ '--na-rayons': rayons(rang) })} />
      </>
    ),
    anneau: ({ parts, lu }) => (
      <>
        <Pleines parts={parts} lu={lu} classe="na-flamme">{(p) => <><path filter="url(#na-flou-large)" opacity=".72" d={secteur(14, 24, p.a, p.b)} /><path filter="url(#na-flou-fin)" d={secteur(15.4, 20.5, p.a, p.b)} /></>}</Pleines>
        <circle className="na-disque" r="16.6" />
        {reste(parts, 16.1, 17)}
        {parts.pleines.length
          ? <Pleines parts={parts} lu={lu} force={0}>{(p) => <><path className="na-email" d={secteur(15.9, 17.5, p.a, p.b)} /><path className="na-filament" d={secteur(16.5, 17, p.a, p.b)} /></>}</Pleines>
          : <circle className="na-cercle-domaine" r="16.7" strokeWidth="1.3" />}
        {parts.objectif !== undefined && <circle className="na-etoile-objectif" transform={`translate(${point(16.7, parts.objectif)})`} r="1.5" />}
      </>
    ),
  },

  // Un film irise dont les couleurs glissent quand la carte penche ; les parts qu'on ne lit pas passent a l'argent.
  hologramme: {
    ecart: .012, minimum: .022,
    fond: () => <><i className="na-film" /><i className="na-trame" /><i className="na-lueur" /></>,
    anneau: ({ parts, lu }) => (
      <>
        <circle className="na-base" r="17" strokeWidth="8.4" />
        {reste(parts, 13.6, 20.4)}
        {parts.pleines.length
          ? (
            <Pleines parts={parts} lu={lu} force={.86}>
              {(p) => { const bord = Math.min(.008, (p.b - p.a) / 4); return <><path className="na-email" d={secteur(13.6, 20.4, p.a, p.b)} /><path className="na-verni" d={secteur(17.6, 19.7, p.a + bord, p.b - bord)} /><path className="na-brillant" d={secteur(13.6, 20.4, p.a, p.b)} /></> }}
            </Pleines>
          )
          : Array.from({ length: 48 }, (_, j) => <path key={j} className={j % 2 ? 'na-grain na-grain--court' : 'na-grain'} d={secteur(j % 2 ? 15.4 : 14, j % 2 ? 18.6 : 20, j / 48 + .004, (j + 1) / 48 - .004)} />)}
        {objectif(parts, 12.4, 21.8)}
      </>
    ),
  },

  // Une rosace de verre plombe ; la lumiere suit la souris derriere le verre.
  vitrail: {
    ecart: 0, minimum: .03,
    fond: ({ habit, rang }) => (
      <>
        <span className="na-rose">
          <svg viewBox="-48 -48 96 96" aria-hidden="true">{vitresAutour(habit, rang).map((v, i) => <path key={i} className="na-vitre-fond" fill={v.teinte} d={v.d} />)}</svg>
        </span>
        <i className="na-bandeau" />
        <i className="na-jour" />
      </>
    ),
    anneau: ({ parts, lu }) => (
      <>
        <circle className="na-plomb-fond" r="22" />
        <circle className="na-oculus" r="12.6" />
        {!parts.pleines.length && <g className="na-domaine"><Vitres a={0} b={1} vitres={16} /></g>}
        {parts.reste && <g className="na-verre-clair"><Vitres a={parts.reste[0]} b={parts.reste[1]} vitres={22} /></g>}
        <Pleines parts={parts} lu={lu} force={0}>{(p) => <Vitres a={p.a} b={p.b} vitres={22} />}</Pleines>
        {parts.pleines.map((p, i) => <path key={i} className="na-plomb" d={trait(12.6, 22, p.a)} />)}
        <circle className="na-plomb" r="21.7" />
        <circle className="na-plomb" r="12.6" />
        {objectif(parts, 11.6, 23.4)}
      </>
    ),
  },
}

function Brillants({ rangs }: { rangs: readonly number[] }) {
  const { corps, facettes } = brillants(rangs)
  return <><path className="na-pierre" d={corps} />{FACETTES.map((f) => facettes[f] && <path key={f} className={`na-facette na-facette--${f}`} d={facettes[f]} />)}</>
}
function Vitres({ a, b, vitres }: { a: number, b: number, vitres: number }) {
  return vitresDe(a, b, vitres).map((v, i) => <path key={i} className="na-vitre" style={variables({ '--na-melange': v.melange, '--na-vers': v.vers })} d={v.d} />)
}

export const partsDuCadran = (matiere: MatiereCadran, carte: CarteAccueil) => partsDe(carte, CADRANS[matiere].ecart, CADRANS[matiere].minimum)

export function FondCadran(contexte: Contexte & { matiere: MatiereCadran }) {
  return CADRANS[contexte.matiere].fond(contexte)
}

/** L'anneau et, par-dessus, la zone de chaque type : la survoler le lit, la cliquer l'ouvre. */
export function Anneau({ lire, ouvrir, ...contexte }: Contexte & { matiere: MatiereCadran, lire: (m: Morceau | null) => void, ouvrir: (m: Morceau) => void }) {
  return (
    <svg className="na-tour" viewBox="-24 -24 48 48" fill="none" aria-hidden="true">
      {CADRANS[contexte.matiere].anneau(contexte)}
      {contexte.parts.pleines.map(({ a, b, morceau }) => morceau && (
        <path key={morceau.id} className="na-zone" d={secteur(10.5, 22.5, a, b)} onPointerEnter={() => lire(morceau)} onPointerLeave={() => lire(null)}
              onClick={(e) => { e.stopPropagation(); ouvrir(morceau) }} />
      ))}
    </svg>
  )
}

/** Les flous et les degrades que toutes les cartes partagent, aux couleurs du theme. */
export function Definitions({ habit }: { habit: Habit }) {
  const [sombre, eclat, moyen] = habit.palette.metal
  return (
    <svg className="na-definitions" width="0" height="0" aria-hidden="true">
      <defs>
        <filter id="na-flou-fin" x="-60%" y="-60%" width="220%" height="220%"><feGaussianBlur stdDeviation="1.1" /></filter>
        <filter id="na-flou-large" x="-80%" y="-80%" width="260%" height="260%"><feGaussianBlur stdDeviation="3.1" /></filter>
        <linearGradient id="na-brillant" gradientUnits="userSpaceOnUse" x1="-14" y1="-19" x2="13" y2="19">
          <stop offset="0" stopColor="#fff" stopOpacity=".58" /><stop offset=".34" stopColor="#fff" stopOpacity=".08" />
          <stop offset=".62" stopColor="#000" stopOpacity="0" /><stop offset="1" stopColor="#000" stopOpacity=".34" />
        </linearGradient>
        <linearGradient id="na-metal" gradientUnits="userSpaceOnUse" x1="-20" y1="-20" x2="20" y2="20">
          <stop offset="0" stopColor={eclat} /><stop offset=".22" stopColor={moyen} /><stop offset=".45" stopColor={sombre} />
          <stop offset=".6" stopColor={eclat} /><stop offset=".8" stopColor={moyen} /><stop offset="1" stopColor={sombre} />
        </linearGradient>
      </defs>
    </svg>
  )
}

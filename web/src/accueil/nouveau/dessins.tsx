// Un objet du greffe par carte, à cheval sur le coin haut gauche (conv-2900, « Sur la tranche »).
// L'encre, la laque, le papier et les trois tons de métal suivent le thème.
// Les dates des délais et des ordonnances reprennent aussi le motif dans la liste.

import type { CSSProperties, ReactElement } from 'react'

const encre = 'var(--na-encre)', laque = 'var(--na-laque)', reflet = 'var(--na-reflet)'
const bronze = 'var(--na-metal-1)', or = 'var(--na-metal-3)', eclat = 'var(--na-metal-2)'
const papier = 'var(--na-papier)', tranche = 'var(--na-tranche-papier)', cire = 'var(--na-relancer)'

/** Le titre actionne une seule pièce, à la souris ou au clavier. */
function mobile(geste: string, origine = '0 0') {
  return { className: 'na-w__mobile', style: { '--na-geste': geste, transformOrigin: origine } as CSSProperties }
}

/** Les deux tailles de stylo partagent la même plume. L'origine est au bout de la pointe. */
const plume = (
  <g strokeLinejoin="round">
    <path d="M0 0L-9-18L-6-28H6L9-18Z" fill="var(--na-metal-3)" stroke="var(--na-encre)" strokeWidth="1.25" />
    <path d="M-8-18L-5-27H0L-1-4Z" fill="var(--na-metal-2)" />
    <path d="M6-26L8-18L2-6Z" fill="var(--na-metal-1)" />
    <path d="M0-13V0M-6-21Q0-17 6-21" fill="none" stroke="var(--na-encre)" />
    <circle cy="-14" r="2" fill="var(--na-encre)" />
  </g>
)

const horloge = (
  <>
    <path d="M9 35L29 14L49 35V138L29 154L9 138Z" fill="var(--na-laque)" stroke="var(--na-metal-3)" strokeWidth="1.8" />
    <rect x="14" y="43" width="30" height="95" rx="13" fill="var(--na-encre)" stroke="var(--na-metal-1)" strokeWidth="1.6" />
    <g className="na-w__balancier">
      <path d="M29 52V120" stroke="var(--na-metal-3)" strokeWidth="3" />
      <circle cx="29" cy="119" r="10" fill="var(--na-metal-1)" stroke="var(--na-metal-3)" strokeWidth="1.5" />
      <circle cx="29" cy="118" r="7" fill="var(--na-metal-3)" />
      <circle cx="27" cy="116" r="3" fill="var(--na-metal-2)" />
    </g>
    <g fill="var(--na-metal-1)" stroke="var(--na-encre)">
      <path d="M14 150L29 167L44 150Z" />
      <rect x="5" y="139" width="48" height="5" rx="2" />
      <rect x="10" y="146" width="38" height="4" rx="2" />
      <rect x="12" y="13" width="34" height="4" rx="2" />
    </g>
    <path d="M7 140H51M12 147H46M14 14H44" stroke="var(--na-metal-2)" strokeWidth="1.5" />
    <circle cx="29" cy="156" r="3" fill="var(--na-metal-2)" />
    <circle cx="29" cy="9" r="5" fill="var(--na-metal-3)" stroke="var(--na-metal-1)" />
    <g transform="translate(29 42) scale(1.08)">
      <circle r="25" fill="var(--na-metal-1)" stroke="var(--na-encre)" />
      <circle r="23.4" fill="var(--na-metal-3)" stroke="var(--na-metal-2)" />
      <circle r="21" fill="var(--na-papier)" stroke="var(--na-metal-1)" strokeWidth="1.5" />
      {Array.from({ length: 12 }, (_, i) => <path key={i} transform={`rotate(${i * 30})`} d={i % 3 ? 'M0-18.5V-16' : 'M0-18.5V-14'} stroke="var(--na-metal-1)" strokeWidth={i % 3 ? 1.15 : 2.2} />)}
      <path d="M0 0L-8-6" stroke="var(--na-encre)" strokeWidth="2.4" />
      <path className="na-w__aiguille" d="M0 3V-15" stroke="var(--na-relancer)" strokeWidth="1.8" />
      <circle r="2.4" fill="var(--na-metal-3)" stroke="var(--na-metal-1)" />
    </g>
  </>
)

const stylo = (
  <>
    <g className="na-w__plume">
      <g transform="translate(29 169) scale(1.48)">{plume}</g>
      <rect x="18" y="64" width="22" height="63" rx="5" fill="var(--na-encre)" stroke="var(--na-metal-3)" strokeWidth="1.25" />
      <rect x="21" y="67" width="4" height="42" rx="2" fill="var(--na-reflet)" />
      <path d="M35 83V110" stroke="var(--na-metal-1)" strokeWidth="1.4" />
      <path d="M16 113H42M16 122H42M17 128H41" stroke="var(--na-metal-3)" strokeWidth="4" />
      <path d="M17 112H40M17 121H40M18 127H40" stroke="var(--na-metal-2)" />
    </g>
    <rect x="14" y="9" width="30" height="78" rx="11" fill="var(--na-laque)" stroke="var(--na-metal-1)" strokeWidth="1.5" />
    <rect x="17" y="14" width="24" height="64" rx="4" fill="var(--na-reflet)" />
    <rect x="20" y="14" width="20" height="64" rx="4" fill="var(--na-encre)" />
    <path d="M23 16V76" stroke="var(--na-metal-1)" strokeWidth="2" />
    <path d="M28 17H35L32 62L29 69L27 62Z" fill="var(--na-metal-3)" stroke="var(--na-metal-1)" />
    <circle cx="30" cy="61" r="2.4" fill="var(--na-relancer)" />
    <g fill="var(--na-metal-3)" stroke="var(--na-metal-1)">
      <rect x="13" y="77" width="32" height="8" rx="3" />
      <rect x="13" y="12" width="32" height="5" rx="2" />
      <rect x="18" y="6" width="22" height="5" rx="2" />
    </g>
    <path d="M30 19V58M15 79H42M15 13H42M20 7H37" stroke="var(--na-metal-2)" strokeWidth="1.5" />
  </>
)

const planchette = (
  <>
    <rect x="3" y="12" width="56" height="96" rx="6" fill={laque} stroke={bronze} strokeWidth="2" />
    <rect x="7" y="18" width="48" height="84" rx="2" fill={tranche} />
    <path d="M7 16H55V86L44 97H7Z" fill={papier} stroke={bronze} />
    <path d="M44 97V86H55" fill={eclat} stroke={bronze} />
    <path d="M15 22V12Q15 9 23 9A8 8 0 0 1 39 9Q47 9 47 12V22Z" fill={or} stroke={bronze} strokeWidth="2" />
    <circle cx="31" cy="9" r="3" fill={encre} />
    <path d="M18 15H44" stroke={eclat} strokeWidth="3" />
    {[33, 54, 75].map((y, i) => <g key={y} transform={`translate(13 ${y})`}>
      <rect width="10" height="10" rx="2" fill="none" stroke={bronze} strokeWidth="1.75" />
      {i < 2 && <path d="M1 3L5 7L13-3" stroke={laque} strokeWidth="3" fill="none" />}
      <path d="M17 2H34M17 8H28" stroke={reflet} strokeWidth="2.5" />
    </g>)}
    <g {...mobile('translate(-4px, -7px)')}>
      <g transform="translate(30 103) rotate(27)">
        <rect x="-5" y="-62" width="10" height="51" rx="2" fill={or} stroke={encre} strokeWidth="1.5" />
        <path d="M-5-11H5L0 0Z" fill={papier} stroke={encre} />
        <path d="M-2-5H2L0 0Z" fill={encre} />
        <path d="M-2-50V-13" stroke={eclat} strokeWidth="3" />
        <path d="M-5-54H5" stroke={laque} strokeWidth="5" />
        <path d="M-3-59H3" stroke={cire} strokeWidth="4" />
      </g>
    </g>
  </>
)

const balance = (
  <>
    <path d="M37 14L41 3L45 14L41 25Z" fill={or} stroke={bronze} strokeWidth="2" />
    <path d="M36 29H46L48 132H34Z" fill={laque} stroke={or} strokeWidth="2" />
    <path d="M39 44L38 124" stroke={reflet} strokeWidth="3" />
    <path d="M34 47H48M33 115H49" stroke={or} strokeWidth="6" />
    <path d="M34 45H47M33 113H48" stroke={eclat} strokeWidth="2" />
    <path d="M18 146Q34 138 33 122H49Q48 138 64 146Z" fill={bronze} stroke={encre} />
    <path d="M30 141Q36 136 37 125H43L46 141Z" fill={or} />
    <rect x="13" y="144" width="56" height="10" rx="3" fill={laque} stroke={or} strokeWidth="2" />
    <path d="M18 146H61" stroke={eclat} strokeWidth="2" />
    <g {...mobile('rotate(10deg)', '41px 30px')}>
      <path d="M13 39Q27 40 41 25Q54 32 69 29" fill="none" stroke={bronze} strokeWidth="7" />
      <path d="M13 38Q27 39 41 24Q54 31 69 28" fill="none" stroke={eclat} strokeWidth="2" />
      {[[17, 40], [65, 30]].map(([x, y]) => <g key={x} transform={`translate(${x} ${y})`}>
        <circle r="4" fill={or} stroke={encre} />
        <g {...mobile('rotate(-10deg)')}>
          <path d="M-12 44L0 3L12 44M0 4V44" fill="none" stroke={bronze} strokeWidth="1.8" />
          <path d="M-14 44H14Q10 55 0 55T-14 44" fill={or} stroke={bronze} strokeWidth="1.5" />
          <path d="M-11 45H11M-8 49L-5 51" stroke={eclat} strokeWidth="2" />
        </g>
      </g>)}
    </g>
    <circle cx="41" cy="30" r="9" fill={or} stroke={bronze} strokeWidth="2" />
    <circle cx="41" cy="30" r="5" fill={laque} stroke={eclat} />
  </>
)

const cadenas = (
  <>
    <path d="M13 47V27A17 17 0 0 1 47 27V47" fill="none" stroke={bronze} strokeWidth="12" />
    <path d="M12 47V27A17 17 0 0 1 46 27V47" fill="none" stroke={or} strokeWidth="7" />
    <path d="M11 40V26Q11 11 28 9" fill="none" stroke={eclat} strokeWidth="3" />
    <rect x="3" y="39" width="54" height="48" rx="8" fill={laque} stroke={or} strokeWidth="2" />
    <path d="M7 53Q7 44 14 44H52L9 79Z" fill={reflet} />
    <path d="M5 46H55M5 80H55" stroke={or} strokeWidth="4" />
    <path d="M8 45H51M8 79H51" stroke={eclat} />
    <circle cx="30" cy="63" r="14" fill={or} stroke={bronze} strokeWidth="2" />
    <path d="M27 63A5 5 0 1 1 33 63L35 72H25Z" fill={encre} />
    <g {...mobile('rotate(18deg)', '30px 64px')}>
      <path d="M30 64L39 95" stroke={encre} strokeWidth="6" />
      <path d="M29 64L38 95" stroke={eclat} strokeWidth="3" />
      <circle cx="40" cy="102" r="10" fill={bronze} stroke={encre} />
      <circle cx="40" cy="102" r="7" fill={laque} stroke={or} strokeWidth="3" />
    </g>
  </>
)

const courrier = (
  <>
    <path d="M6 74L12 52H54L60 74V108H6Z" fill={reflet} stroke={bronze} strokeWidth="2" />
    <g {...mobile('translateY(12px)')}>
      <g transform="translate(10 10) rotate(-10 22 15)">
        <rect width="44" height="30" rx="3" fill={papier} stroke={bronze} strokeWidth="2" />
        <path d="M2 28L22 11L42 28" fill={tranche} stroke={bronze} />
        <path d="M1 2L22 19L43 2" fill={papier} stroke={bronze} strokeWidth="2" />
        <circle cx="22" cy="18" r="4" fill={cire} />
      </g>
    </g>
    <path d="M25 42V51H18L33 66L48 51H41V42L33 48Z" fill={or} stroke={bronze} strokeWidth="1.5" />
    <path d="M3 70H20L25 79H41L46 70H63V107Q63 113 57 113H9Q3 113 3 107Z" fill={laque} stroke={or} strokeWidth="2.5" />
    <path d="M7 75H17L22 83H7ZM7 103H59" fill={reflet} stroke={reflet} strokeWidth="4" />
    <rect x="18" y="87" width="30" height="12" rx="3" fill={or} stroke={bronze} />
    <rect x="22" y="90" width="22" height="5" rx="1" fill={papier} />
    <path d="M6 72H18M48 72H60M10 109H56" stroke={eclat} strokeWidth="2" />
  </>
)

const gazette = (
  <>
    <path d="M12 18H59V101Q59 111 50 111H12Z" fill={laque} stroke={bronze} strokeWidth="2" />
    <path d="M4 6H51V101Q51 110 57 110H12Q4 110 4 102Z" fill={papier} stroke={bronze} strokeWidth="2" />
    <path d="M55 25V99" stroke={or} strokeWidth="2" />
    <path d="M10 15H45M10 23H45" stroke={laque} strokeWidth="4" />
    <path d="M10 30H45M10 93H42M10 99H34" stroke={bronze} strokeWidth="2" />
    <rect x="10" y="36" width="35" height="31" rx="1" fill={laque} />
    <path d="M13 47L27 39L42 47Z" fill={or} />
    <path d="M17 51V60M24 51V60M31 51V60M38 51V60M14 63H41" stroke={eclat} strokeWidth="2.8" />
    <path d="M10 74H25M31 74H45M10 80H25M31 80H45M10 86H25M31 86H41" stroke={reflet} strokeWidth="2.5" />
    <g {...mobile('translateY(-5px)')}>
      <path d="M31 100L28 114L36 111L41 117L44 101" fill={bronze} stroke={encre} />
      <circle cx="38" cy="94" r="13" fill={cire} stroke={bronze} strokeWidth="2" />
      <circle cx="38" cy="94" r="9" stroke={eclat} fill="none" />
      <path d="M34 97L38 89L42 97M36 95H40" fill="none" stroke={papier} strokeWidth="2" />
    </g>
  </>
)

const encrier = (
  <>
    <g {...mobile('rotate(-7deg)', '23px 105px')}>
      <path d="M20 88Q4 52 50 6Q60 28 51 49L42 55L50 54Q46 77 25 89Z" fill={or} stroke={bronze} strokeWidth="2" />
      <path d="M20 85Q16 66 29 42L30 52L35 33L49 10Q32 47 20 85Z" fill={eclat} />
      <path d="M28 77L39 66M34 59L45 47M40 43L47 33" stroke={bronze} strokeWidth="2" />
      <path d="M20 108Q27 64 47 20" fill="none" stroke={encre} strokeWidth="3" />
    </g>
    <path d="M14 102H41V111L52 120V141Q52 146 47 146H8Q3 146 3 141V120L14 111Z" fill={laque} stroke={bronze} strokeWidth="2.5" />
    <path d="M10 123L18 115H34L22 123V140H10Z" fill={reflet} />
    <path d="M14 126V136" stroke={eclat} strokeWidth="3" />
    <rect x="10" y="100" width="35" height="9" rx="2" fill={or} stroke={bronze} strokeWidth="2" />
    <path d="M14 102H38M8 142H47" stroke={eclat} strokeWidth="2" />
    <path d="M35 119Q22 136 35 136Q48 136 35 119" fill={or} />
  </>
)

const compteur = (
  <>
    <rect x="10" y="36" width="50" height="74" rx="9" fill={laque} stroke={bronze} strokeWidth="2.5" />
    <path d="M14 61V102M56 61V102" stroke={reflet} strokeWidth="3" />
    <circle cx="35" cy="37" r="32" fill={or} stroke={bronze} strokeWidth="2.5" />
    <circle cx="35" cy="37" r="27" fill={laque} stroke={eclat} strokeWidth="2" />
    <path d="M14 41A21.5 21.5 0 0 1 56 41" fill="none" stroke={eclat} strokeWidth="5" strokeDasharray="2 4.65" />
    <path d="M48 20Q56 28 56 39" stroke={cire} strokeWidth="5" fill="none" />
    <path {...mobile('rotate(60deg)', '35px 39px')} d="M37 45L21 23L32 48Z" fill={or} stroke={eclat} />
    <circle cx="35" cy="39" r="4" fill={bronze} stroke={eclat} strokeWidth="2" />
    <rect x="25" y="51" width="20" height="5" rx="2" fill={reflet} />
    {[8, 15, 23].map((h, i) => <rect key={h} x={21 + i * 10} y={98 - h} width="7" height={h} rx="1" fill={i === 2 ? eclat : or} />)}
    <path d="M18 101H52" stroke={bronze} strokeWidth="2" />
    <rect x="6" y="107" width="58" height="7" rx="3" fill={or} stroke={bronze} strokeWidth="2" />
  </>
)

const signet = (
  <>
    <path d="M7 16H51V129L29 111L7 129Z" fill={laque} stroke={bronze} strokeWidth="2.5" />
    <path d="M12 19H22V110L12 118Z" fill={reflet} />
    <path d="M12 21V118L29 104L46 118V21" fill="none" stroke={eclat} strokeDasharray="3 4" strokeWidth="1.5" />
    <rect x="2" y="8" width="54" height="12" rx="4" fill={or} stroke={bronze} strokeWidth="2" />
    <path d="M6 11H50" stroke={eclat} strokeWidth="3" />
    <path d="M29 22V42" stroke={or} strokeWidth="3" />
    <g {...mobile('rotate(-16deg)', '29px 56px')}>
      <path d="M29 32L36 47L52 49L40 61L43 78L29 70L14 78L17 61L6 49L22 47Z" fill={or} stroke={bronze} strokeWidth="2" />
      <path d="M29 35V56L10 50L23 49ZM29 56L40 74L29 68Z" fill={eclat} />
      <path d="M29 56L49 50L38 60L40 74ZM29 56L16 74L19 60Z" fill={bronze} />
    </g>
    <path d="M29 85V97M23 91H35" stroke={eclat} strokeWidth="2" />
  </>
)

const portrait = (
  <>
    <circle r="16" fill={laque} stroke={or} strokeWidth="2" />
    <circle cy="-4" r="5.5" fill={papier} />
    <path d="M-10 9C-10 0 10 0 10 9Q0 17-10 9" fill={tranche} />
  </>
)

const equipe = (
  <>
    <path d="M32 43V58H12V87M32 58H52V87" fill="none" stroke={bronze} strokeWidth="4" />
    <g transform="translate(32 27) scale(1.38)">{portrait}</g>
    <g transform="translate(18 90) scale(.91)">{portrait}</g>
    <g transform="translate(46 90) scale(.91)">{portrait}</g>
    <g {...mobile('translateY(-6px)')}>
      <path d="M3 121H17L24 114L31 130L39 108L45 121H61" fill="none" stroke={bronze} strokeWidth="5" />
      <path d="M3 121H17L24 114L31 130L39 108L45 121H61" fill="none" stroke={eclat} strokeWidth="2" />
    </g>
  </>
)

const calendrier = (
  <svg className="na-w__feuillet" aria-hidden="true" viewBox="0 0 90 53" preserveAspectRatio="none">
    <rect x="5" y="7" width="82" height="43" rx="5" fill="var(--na-metal-1)" stroke="var(--na-encre)" />
    <rect x="4" y="5" width="82" height="42" rx="5" fill="var(--na-tranche-papier)" stroke="var(--na-metal-1)" />
    <g className="na-w__page">
      <rect x="3" y="5" width="82" height="40" rx="4" fill="var(--na-papier)" stroke="var(--na-metal-1)" />
      <path d="M3 16V9Q3 5 7 5H81Q85 5 85 10V16Z" fill="var(--na-c, var(--na-metal-3))" />
      <path d="M9 39H79" stroke="var(--na-tranche-papier)" />
    </g>
    {[17, 69].map((x) => <g key={x}>
      <circle cx={x} cy="11" r="3.8" fill="var(--na-encre)" />
      <rect x={x - 1.6} y="1" width="3.2" height="11" rx="1.5" fill="var(--na-metal-3)" stroke="var(--na-metal-1)" />
    </g>)}
  </svg>
)

const acte = (
  <svg className="na-w__feuillet" aria-hidden="true" viewBox="0 0 90 53" preserveAspectRatio="none">
    <path d="M7 7H70L81 17V45H7Z" fill="var(--na-tranche-papier)" stroke="var(--na-metal-1)" />
    <path d="M4 4H66L78 15V42H4Z" fill="var(--na-papier)" stroke="var(--na-metal-1)" />
    <path d="M66 4V15H78Z" fill="var(--na-tranche-papier)" stroke="var(--na-metal-1)" />
    <path d="M11 10H38M43 10H57M11 36H60" stroke="var(--na-metal-1)" />
    <g transform="translate(69 36) rotate(33) scale(.87)">
      <g className="na-w__pointe">
        <g transform="scale(.54)">{plume}</g>
        <rect x="-3.9" y="-41" width="7.8" height="27" rx="1.4" fill="var(--na-laque)" stroke="var(--na-metal-3)" />
        <path d="M-4-38H4" stroke="var(--na-metal-3)" strokeWidth="2" />
      </g>
    </g>
  </svg>
)

/** Le dessin et la place qu'il prend, en part de la hauteur commune (Widgets.tsx).
 * La boîte est celle du motif au repos, traits compris, mesurée au pixel : la marge vient de la carte, pas du dessin.
 * Tous gardent la même surface ; seul un motif plus élancé que AIRE, le stylo, plafonne à la hauteur commune. */
function surLaTranche([x, y, l, h]: readonly [number, number, number, number], motif: ReactElement, feuillet?: ReactElement) {
  const hauteur = Math.min(1, Math.sqrt(AIRE * h / l))
  return {
    hauteur, largeur: hauteur * l / h, feuillet,
    dessin: <svg className="na-w__dessin na-w__tranche" viewBox={`${x} ${y} ${l} ${h}`} aria-hidden="true">{motif}</svg>,
  }
}

/** La surface commune, en carré de la hauteur commune : le plus trapu, le compteur, garde 72 % de cette hauteur. */
const AIRE = .31

export const TRANCHES: Readonly<Record<string, ReturnType<typeof surLaTranche>>> = {
  taches: surLaTranche([2, 0, 60.7, 109], planchette),
  delais: surLaTranche([1.4, 3.5, 55.2, 164.3], horloge, calendrier),
  audiences: surLaTranche([2.3, .1, 77.8, 154.9], balance),
  ordonnances: surLaTranche([1.5, 5.5, 33, 151.5], <g transform="translate(-11 0)">{stylo}</g>, acte),
  collegues: surLaTranche([2, 4, 56, 108.5], cadenas),
  arrivees: surLaTranche([1.7, 5.8, 62.6, 108.5], courrier),
  actualites: surLaTranche([3, 5, 57, 113.1], gazette),
  note: surLaTranche([1.7, 4.2, 54.6, 143.1], encrier),
  performance: surLaTranche([1.7, 3.7, 66.6, 111.3], compteur),
  favoris: surLaTranche([1, 7, 56, 124.7], signet),
  equipe: surLaTranche([2.5, 3.5, 59, 133.3], equipe),
}

/** La largeur du plus large, en part de la hauteur commune : elle fixe où commence le texte de toutes les cartes. */
export const LARGEUR_TRANCHE = Math.max(...Object.values(TRANCHES).map((t) => t.largeur))

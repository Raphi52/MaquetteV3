// Les délais et les ordonnances portent leur dessin sur la tranche et sur leurs dates (conv-2900, 2 + 3).
// Les autres gardent leur gravure (/draft conv-2894, 19/12/2026, proposition 1 « Gravure et ressort ») : un dessin au trait,
// fin et pale, que le coin du bas a droite du widget coupe. Il se pose sous le contenu, dans l'or du theme
// (--na-metal-1), et grandit avec le widget (rig-nouvel-accueil.css, .na-w__dessin).
//
// Meme parti que IconeMenu : un SVG trace en `currentColor`, des constantes de ce fichier, jamais une donnee saisie.
// Cadre de 120 x 120 ; ce qui depasse x = 106 ou y = 103 est coupe par le bord, le sujet tient dans le reste.
// Widgets.test.tsx refuse un widget de contenus.tsx sans sa gravure.

import type { ReactElement } from 'react'

const GRAVURES: Readonly<Record<string, string>> = {
  // La balance de la justice.
  audiences: `<circle cx='60' cy='17' r='4'/><path d='M60 21v79'/><path d='M22 37Q60 28 98 37'/><path d='M30 37 16 70M30 37l14 33'/><path d='M11 70a19 8 0 0 0 38 0z'/><path d='M90 37 76 63M90 37l14 26'/><path d='M71 63a19 8 0 0 0 38 0z'/><path d='M40 106h40'/><path d='M47 106c0-8 5-12 13-12s13 4 13 12'/><path d='M54 52h12M55 64h10'/>`,
  // La planchette cochee et son crayon.
  taches: `<rect x='24' y='22' width='62' height='84' rx='6'/><rect x='43' y='14' width='24' height='13' rx='3'/><path d='M35 47l5 5 9-10M35 67l5 5 9-10'/><rect x='35' y='83' width='11' height='11' rx='2'/><path d='M58 49h20M58 69h20M58 89h13'/><path d='M101 44l10 10-31 31-14 4 4-14z'/><path d='M95 50l10 10'/>`,
  // L'encrier et sa plume.
  note: `<path d='M32 84h42l-5 24H37z'/><path d='M43 84v-9h20v9'/><path d='M55 78C61 54 80 30 109 13C103 38 88 60 64 74z'/><path d='M53 83 103 21'/><path d='M71 60l-7-5M80 49l-7-6M89 38l-6-6M73 64l9 1M83 54l9 0M92 43l8-1'/>`,
  // Le cadenas et sa cle.
  collegues: `<rect x='18' y='50' width='60' height='48' rx='8'/><path d='M30 50V36a18 18 0 0 1 36 0v14'/><path d='M38 50V36a10 10 0 0 1 20 0v14'/><circle cx='48' cy='70' r='6'/><path d='M48 76v10'/><path d='M26 60h44' stroke-dasharray='1.5 5'/><circle cx='96' cy='30' r='9'/><circle cx='96' cy='30' r='3'/><path d='M96 39v50M96 64h8M96 76h6'/>`,
  // La corbeille ou tombe le courrier.
  arrivees: `<path d='M12 72l12-17h72l12 17v24a4 4 0 0 1-4 4H16a4 4 0 0 1-4-4z'/><path d='M12 72h30l5 8h26l5-8h30'/><rect x='26' y='18' width='42' height='28' rx='2'/><path d='M26 20l21 15 21-15'/><path d='M74 8l30 7-5 22-30-7z'/><path d='M74 8l13 15 17-8'/><path d='M12 28h8M10 37h10' stroke-dasharray='1.5 4'/>`,
  // Le porte-voix du greffe.
  actualites: `<path d='M20 50h14l38-20v60L34 70H20a4 4 0 0 1-4-4V54a4 4 0 0 1 4-4z'/><ellipse cx='72' cy='60' rx='5' ry='30'/><path d='M34 50v20'/><path d='M27 70l5 20a5 5 0 0 0 9.6-2.6L38 70'/><path d='M44 47v26M52 43v34M60 39v42' stroke-dasharray='1.5 4.5'/><path d='M86 50a12 12 0 0 1 0 20'/><path d='M93 42a22 22 0 0 1 0 36'/>`,
  // Le cadran et son aiguille.
  performance: `<path d='M14 78a46 46 0 0 1 92 0z'/><path d='M24 78a36 36 0 0 1 72 0' stroke-dasharray='1.5 6.5'/><path d='M16 78h7M21.9 56l5.2 3M38 39.9l3 5.2M60 34v6M82 39.9l-3 5.2M98.1 56l-5.2 3M104 78h-7'/><path d='M60 78 80.6 53.5'/><circle cx='60' cy='78' r='5'/><rect x='44' y='88' width='32' height='10' rx='2'/>`,
  // Le signet a l'etoile.
  favoris: `<path d='M36 10h40v88L56 82 36 98z'/><path d='M42 16h28v68' stroke-dasharray='1.5 5'/><path d='M56 28l3.3 9.5 10 .2-8 6 2.9 9.6-8.2-5.7-8.2 5.7 2.9-9.6-8-6 10-.2z'/><path d='M92 30v12M86 36h12'/><path d='M18 60v8M14 64h8'/>`,
  // L'equipe et son activite.
  equipe: `<circle cx='60' cy='44' r='13'/><path d='M34 98v-8a18 18 0 0 1 18-18h16a18 18 0 0 1 18 18v8'/><circle cx='28' cy='52' r='10'/><path d='M10 98v-6a14 14 0 0 1 14-14h8'/><circle cx='92' cy='52' r='10'/><path d='M106 98v-6a14 14 0 0 0-14-14h-8'/><path d='M8 98h104'/><path d='M74 24l9-8 7 5 14-13'/><path d='M98 8h6v6'/>`,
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

/** Les deux montants sont centrés en x = 29. Le cadre réserve leur largeur hors marges. */
function surLaTranche(largeur: number, motif: ReactElement, feuillet: ReactElement) {
  const hauteur = 176
  return {
    rapport: largeur / hauteur, feuillet,
    dessin: <svg className="na-w__dessin na-w__tranche" viewBox={`${29 - largeur / 2} 0 ${largeur} ${hauteur}`} aria-hidden="true">{motif}</svg>,
  }
}

export const TRANCHES: Readonly<Record<string, ReturnType<typeof surLaTranche> | undefined>> = {
  delais: surLaTranche(58, horloge, calendrier),
  ordonnances: surLaTranche(36, stylo, acte),
}

export const GRAVES = [...Object.keys(GRAVURES), ...Object.keys(TRANCHES)]

/** La gravure d'un widget, sous son contenu ; rien pour un widget qui n'en a pas. */
export function Gravure({ id }: { id: string }) {
  const tranche = TRANCHES[id]
  if (tranche) return tranche.dessin
  const trait = GRAVURES[id]
  return trait ? <svg className="na-w__dessin" viewBox="0 0 120 120" aria-hidden="true" dangerouslySetInnerHTML={{ __html: trait }} /> : null
}

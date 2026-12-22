// Les 19 illustrations de Commandes web (conv-2983). Le papier et les métaux
// suivent la palette de l’accueil. Les objets appartiennent à la commande.
import { memo, useSyncExternalStore } from 'react'
import { habitDe } from '../../accueil/nouveau/habits'
import styles from './Illustrations.css?inline'

/** Previent quand le theme ou les panneaux de l'application changent (useSyncExternalStore). */
export function suivreTheme(actualiser: () => void) {
  const suivi = new MutationObserver(actualiser)
  suivi.observe(document.documentElement, { attributeFilter: ['data-rig-theme', 'data-rig-panneaux'] })
  return () => suivi.disconnect()
}

function palette() {
  const { rigTheme, rigPanneaux } = document.documentElement.dataset
  const matiere = rigPanneaux === 'clair' || rigPanneaux === 'sombre' || rigPanneaux === 'verre' ? rigPanneaux : 'theme'
  return habitDe(rigTheme ?? 'clair', matiere)
}

/** Les couleurs des dessins (papier, encre, metaux du theme) posees sur `portee` : hors de l'accueil, les variables
 *  --na-* n'existent pas. */
function tons(portee: string, habit: ReturnType<typeof palette>) {
  const tons = Object.entries(habit.style).map(([nom, valeur]) => `${nom}:${valeur}`).join(';')
  const ombre = habit.nuit ? 'color-mix(in srgb, rgb(var(--na-ombre)) 90%, var(--na-texte))' : 'rgb(var(--na-ombre))'
  const feuille = habit.nuit ? '57%, var(--na-texte)' : '38%, var(--na-surface)'
  return `${portee}{${tons};--na-encre:${ombre};--na-papier:color-mix(in srgb, var(--na-metal-2) ${feuille})}`
}

// Un seul abonnement pour l'écran entier, y compris dans une fenêtre détachée.
export const StyleIllustrations = memo(function StyleIllustrations() {
  const habit = useSyncExternalStore(suivreTheme, palette)
  return <style>{tons('.rig-tcw .tcw-dessin', habit) + styles}</style>
})

/** Les tons des petits objets de la barre du haut (illustrationsBarre.tsx) : la teinte du metal et du rouge du theme, a une clarte
 *  fixe. Un metal pale (Barbie) reste ainsi lisible sur du blanc, et l'objet garde le relief des grands de l'accueil. */
function tonsObjets(nuit: boolean) {
  const ton = (clarte: number, part = 1, vif = .2) => `oklch(from var(--na-metal-1) ${clarte} calc(min(c, ${vif}) * ${part}) h)`
  const rouge = (clarte: number) => `oklch(from var(--na-relancer) ${clarte} c h)`
  return Object.entries({
    bord: ton(nuit ? .36 : .4, 1, .15), lien: ton(nuit ? .74 : .4, 1, .15), ombre: ton(nuit ? .62 : .54), metal: ton(nuit ? .74 : .66),
    clair: ton(.82, .85), reflet: ton(.94, .4), ivoire: ton(.9, .25), blanc: ton(.98, .1), rouge: rouge(.55), 'rouge-clair': rouge(.68),
  }).map(([nom, valeur]) => `--objet-${nom}:${valeur}`).join(';')
}

/** Leurs quatre matieres : un degrade, la lumiere en haut a gauche. */
const MATIERES: [string, number, [number, string][]][] = [
  ['metal', .5, [[0, 'reflet'], [.35, 'clair'], [1, 'metal']]],
  ['fonce', .5, [[0, 'clair'], [.45, 'metal'], [1, 'ombre']]],
  ['ivoire', .4, [[0, 'blanc'], [1, 'ivoire']]],
  ['email', .4, [[0, 'rouge-clair'], [1, 'rouge']]],
]

/** Les couleurs et les matieres des dessins de la barre du haut (onglets, maison, Jarvitel), hors de l'accueil, et le lisere du
 *  dock autour de chaque onglet (.rig-vonglet::before, conv-3025). Une seule fois par page : les matieres ont un identifiant. */
export const StyleDessinsBarre = memo(function StyleDessinsBarre() {
  const habit = useSyncExternalStore(suivreTheme, palette)
  return <>
    <style>{`${tons('.rig-matieres,.rig-dessin-barre,.rig-vonglet', habit)}.rig-matieres,.rig-dessin-barre{${tonsObjets(habit.nuit)}}`}</style>
    {/* Sans place, mais pas « display: none » : un degrade non affiche ne peint rien. */}
    <svg className="rig-matieres" width="0" height="0" style={{ position: 'absolute' }} aria-hidden="true" focusable="false">
      <defs>
        {MATIERES.map(([nom, x2, arrets]) => (
          <linearGradient key={nom} id={`rig-objet-${nom}`} x1="0" y1="0" x2={x2} y2="1">
            {arrets.map(([place, ton]) => <stop key={place} offset={place} stopColor={`var(--objet-${ton})`} />)}
          </linearGradient>
        ))}
      </defs>
    </svg>
  </>
})

const encre = 'var(--na-encre)', laque = 'var(--na-laque)', reflet = 'var(--na-reflet)'
const bronze = 'var(--na-metal-1)', or = 'var(--na-metal-3)', eclat = 'var(--na-metal-2)'
const papier = 'var(--na-papier)', tranche = 'var(--na-tranche-papier)', cire = 'var(--na-relancer)'
const vert = 'var(--na-traiter-texte)', accent = 'var(--na-accent-texte)'

export const feuillet = <>
  <path d="M20 6H65L78 19V84H20Z" fill={tranche} stroke={encre} strokeWidth="2" />
  <path d="M20 6H65L76 18V81H20Z" fill={papier} stroke={bronze} strokeWidth="1.3" />
  <path d="M65 6V19H77" fill={or} stroke={encre} strokeWidth="1.4" />
</>

export const fiche = <>
  <rect x="23" y="11" width="54" height="67" rx="3" fill={papier} stroke={encre} strokeWidth="2" />
  <rect x="29" y="18" width="18" height="7" rx="1" fill={bronze} />
  <path d="M29 32H68M29 39H59M29 46H65" stroke={encre} strokeWidth="2" />
</>

export const sceau = <>
  <path d="M-10 5L-15 26L-8 22L-4 28L1 8L6 27L10 21L17 24L10 4Z" fill={or} stroke={encre} strokeWidth="1.7" />
  <path d="M0 -16L5 -14L10 -14L13 -10L16 -7L15 -1L17 3L13 8L11 13L6 14L1 17L-4 15L-9 15L-12 11L-16 8L-15 2L-17 -2L-14 -7L-13 -12L-7 -13Z" fill={cire} stroke={encre} strokeWidth="1.6" />
  <circle cx="0" cy="0" r="11" stroke={eclat} strokeWidth="1.4" />
  <path d="M0-8L2-3L8-2L4 2L5 7L0 4L-5 7L-4 1L-8-2L-3-3Z" fill={eclat} />
</>

export const globe = <>
  <circle cx="0" cy="0" r="24" fill={or} stroke={encre} strokeWidth="2" />
  <path d="M-23 0H23M-20-12Q0-8 20-12M-20 12Q0 8 20 12M0-24Q-21 0 0 24Q21 0 0-24V24" stroke={encre} strokeWidth="1.6" />
  <path d="M-19-9Q-14-19-6-20" stroke={eclat} strokeWidth="2.4" />
</>

export const loupe = <>
  <path d="M60 63L66 59L91 82Q96 88 88 92Q85 93 83 90Z" fill={laque} stroke={encre} strokeWidth="2" />
  <path d="M71 68L88 85" stroke={or} strokeWidth="2.4" />
  <path d="M72 65L66 71M77 69L70 76" stroke={bronze} strokeWidth="3" />
  <circle cx="52" cy="49" r="22" fill={or} stroke={encre} strokeWidth="2.8" />
  <circle cx="52" cy="49" r="17.4" fill={papier} stroke={bronze} strokeWidth="2" />
  <path d="M37 47A16 16 0 0 1 49 34" stroke={eclat} strokeWidth="3.3" />
  <path d="M43 44H60M43 50H57M43 56H51" stroke={encre} strokeWidth="2.6" />
</>

export const chemise = <>
  <path d="M8 75V24Q8 19 13 19H33L40 26H84Q88 26 88 31V76Z" fill={laque} stroke={encre} strokeWidth="2" />
  <path d="M12 23H32L39 30H84" stroke={or} strokeWidth="2" />
</>

export const etoile = <>
  <path d="M0-8Q1-1 6 0Q1 1 0 8Q-1 1-6 0Q-1-1 0-8Z" fill={or} stroke={bronze} strokeWidth="1" />
</>

export const piece = <>
  <path d="M-16-3Q0-10 16-3V4Q0 11-16 4Z" fill={or} stroke={encre} strokeWidth="1.8" />
  <path d="M-10 0V5M-6 1V6M9 0V5" stroke={bronze} strokeWidth="1.8" />
  <path d="M-16-3Q0 4 16-3Q0-11-16-3" fill={eclat} stroke={encre} strokeWidth="1.2" />
</>

const dessins = {
  dossier: <>
    {chemise}
    <g transform="rotate(-7 40 60)">{fiche}</g>
    <path d="M8 76L14 38Q15 35 19 35H90L84 77Z" fill={or} stroke={encre} strokeWidth="2" />
    <path d="M10 73L84 40L80 74Z" fill={bronze} />
    <path d="M18 39H84" stroke={eclat} strokeWidth="2" />
    <rect x="18" y="47" width="18" height="8" rx="2" fill={papier} stroke={encre} strokeWidth="1.4" />
    <g className="tcw-loupe">{loupe}</g>
    <g transform="translate(86 12) scale(0.95)">{etoile}</g>
  </>,

  certificat: <>
    <g transform="rotate(-7 48 45)">
      {feuillet}
      <rect x="25" y="12" width="44" height="63" rx="1" stroke={bronze} strokeWidth="1.4" />
      <path d="M38 20H58V23H38Z" fill={encre} />
      <path d="M28 31h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M29 44H60M29 50H44" stroke={encre} strokeWidth="1.5" />
      <path d="M30 66Q45 50 38 62T52 63" stroke={accent} strokeWidth="2" />
    </g>
    <g className="tcw-balance">
      <g transform="translate(67 63) scale(1.08)">{sceau}</g>
    </g>
    <g transform="translate(87 41)">{etoile}</g>
  </>,

  imprimante: <>
    <rect x="22" y="9" width="56" height="40" rx="4" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="27" y="4" width="46" height="31" rx="1" fill={papier} stroke={encre} strokeWidth="2" />
    <path d="M32 11H57M32 17H68" stroke={bronze} strokeWidth="2" />
    <path d="M7 39L15 25H85L93 39Z" fill={bronze} stroke={encre} strokeWidth="2" />
    <rect x="7" y="37" width="86" height="35" rx="6" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="8" y="36" width="84" height="20" rx="5" fill={or} stroke={encre} strokeWidth="1.7" />
    <path d="M14 39H84" stroke={eclat} strokeWidth="2" />
    <rect x="15" y="43" width="23" height="6" rx="2" fill={laque} />
    <circle cx="80" cy="46" r="3" fill={vert} stroke={encre} strokeWidth="1" />
    <circle cx="71" cy="46" r="2" fill={papier} stroke={encre} strokeWidth="1" />
    <rect x="19" y="54" width="62" height="11" rx="4" fill={encre} stroke={bronze} strokeWidth="1.6" />
    <g className="tcw-sort">
      <path d="M26 59H74L80 87H19Z" fill={papier} stroke={encre} strokeWidth="1.9" />
      <path d="M30 66H65M29 72H56M28 78H46" stroke={bronze} strokeWidth="2.1" />
      <path d="M60 78L64 81L71 73" stroke={vert} strokeWidth="3" />
    </g>
  </>,

  web: <>
    <rect x="9" y="12" width="80" height="61" rx="6" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="10" y="10" width="78" height="59" rx="5" fill={papier} stroke={encre} strokeWidth="2" />
    <path d="M10 24V15Q10 10 16 10H82Q88 10 88 16V24Z" fill={laque} stroke={encre} strokeWidth="1.5" />
    <circle cx="18" cy="17" r="1.9" fill={or} />
    <circle cx="25" cy="17" r="1.9" fill={or} />
    <circle cx="32" cy="17" r="1.9" fill={or} />
    <rect x="43" y="15" width="37" height="4" rx="2" fill={tranche} />
    <g transform="translate(35 46) scale(.74)">{globe}</g>
    <path d="M59 33H79M59 39H73" stroke={bronze} strokeWidth="2.3" />
    <g className="tcw-sort">
      <path d="M56 49H72V65H83L64 86L45 65H56Z" fill={accent} stroke={encre} strokeWidth="2" />
      <path d="M60 54V69H55L63 78" stroke={eclat} strokeWidth="1.8" />
    </g>
  </>,

  attente: <>
    <g transform="rotate(-11 47 45) scale(.9)">
      {feuillet}
      <path d="M28 24h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M28 37h36m-36 6h24" stroke={bronze} strokeWidth="2" />
    </g>
    <g className="tcw-incline">
      <path d="M42 25C42 45 52 46 58 51C50 58 42 60 42 80H86C86 60 77 57 70 51C77 45 86 43 86 25Z" fill={papier} stroke={encre} strokeWidth="2.3" />
      <path d="M48 34H80Q76 41 65 47V59H63V47Q52 42 48 34M46 76L64 61L82 76Z" fill={bronze} />
      <rect x="37" y="18" width="54" height="9" rx="3" fill={laque} stroke={encre} strokeWidth="2" />
      <rect x="37" y="77" width="54" height="9" rx="3" fill={laque} stroke={encre} strokeWidth="2" />
      <path d="M42 21H86M42 80H86" stroke={or} strokeWidth="2" />
    </g>
  </>,

  validee: <>
    <g transform="rotate(5 50 60)">
      <path d="M16 49H86L92 84H8Z" fill={papier} stroke={encre} strokeWidth="2" />
      <path d="M19 69H43M18 75H35" stroke={bronze} strokeWidth="2" />
      <path d="M58 71L65 77L80 65" stroke={vert} strokeWidth="4.6" />
    </g>
    <g className="tcw-abaisse">
      <g transform="rotate(-9 47 49)">
        <path d="M35 42C42 30 28 27 30 15C32 0 63 0 65 15C67 26 53 31 60 42Z" fill={laque} stroke={encre} strokeWidth="2" />
        <path d="M36 17Q37 10 47 10M41 32L42 38" stroke={or} strokeWidth="3" />
        <rect x="31" y="38" width="33" height="8" rx="3" fill={or} stroke={encre} strokeWidth="2" />
        <rect x="16" y="45" width="63" height="12" rx="3" fill={laque} stroke={encre} strokeWidth="2" />
        <rect x="18" y="56" width="59" height="5" rx="1" fill={bronze} stroke={encre} strokeWidth="1.5" />
        <path d="M20 48H74" stroke={reflet} strokeWidth="2" />
      </g>
    </g>
    <g transform="translate(79 24)">{etoile}</g>
  </>,

  manuelles: <>
    <g transform="rotate(-6 44 45)">{fiche}</g>
    <rect x="6" y="47" width="81" height="35" rx="4" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="6" y="44" width="81" height="34" rx="4" fill={or} stroke={encre} strokeWidth="2" />
    {Array.from({ length: 14 }, (_, i) => (
      <rect key={i} x={11 + i % 7 * 10.4} y={i < 7 ? 49 : 58} width="7.4" height="6" rx="1.3" fill={papier} stroke={encre} strokeWidth="1.2" />
    ))}
    <rect x="27" y="67" width="39" height="6" rx="2" fill={papier} stroke={encre} strokeWidth="1" />
    <g className="tcw-balance">
      <path d="M57 69L63 53L85 19Q90 14 95 24L72 60Z" fill={or} stroke={encre} strokeWidth="2" />
      <path d="M63 53L85 19Q91 14 95 24L72 60Z" fill={laque} stroke={encre} strokeWidth="1.7" />
      <path d="M66 51L85 23M80 27L89 33" stroke={eclat} strokeWidth="2" />
      <path d="M57 69L60 61L63 65Z" fill={encre} />
    </g>
  </>,

  portail: <>
    <g transform="translate(45 32) scale(1.13)">{globe}</g>
    <g transform="translate(13 23) scale(.71)">{fiche}</g>
    <g className="tcw-incline">
      <path d="M55 41L88 60L74 64L83 79L74 84L65 67L55 76Z" fill={laque} stroke={encre} strokeWidth="2" />
      <path d="M59 49L79 59L69 61L78 78" stroke={or} strokeWidth="2" />
    </g>
    <g transform="translate(79 24)">{etoile}</g>
  </>,

  recu: <>
    <g transform="rotate(7 50 42)">
      <path d="M21 7H79V85L72 80L65 85L58 80L51 85L44 80L37 85L30 80L21 85Z" fill={papier} stroke={encre} strokeWidth="2" />
      <text fill={encre} x="50" y="30" fontSize="19" textAnchor="middle" fontWeight="800" fontFamily="Georgia,serif">IG</text>
      <path d="M28 39h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M29 52H51" stroke={encre} strokeWidth="2" />
      {Array.from({ length: 12 }, (_, i) => <path key={i} d={`M${29 + i * 3.6} 62v10`} stroke={encre} strokeWidth={i % 3 + 1} />)}
    </g>
    <g className="tcw-balance">
      <g transform="translate(48 -1) scale(.45)">{globe}</g>
    </g>
  </>,

  rapprochement: <>
    <g transform="rotate(9 52 50)">
      {feuillet}
      <path d="M28 25h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M28 40h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M28 55h36m-36 6h24" stroke={bronze} strokeWidth="2" />
    </g>
    <g className="tcw-loupe">
      <g transform="translate(-4 2)">{loupe}</g>
    </g>
  </>,

  automate: <>
    <rect x="9" y="65" width="182" height="21" rx="10" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="13" y="69" width="174" height="13" rx="7" fill={or} stroke={bronze} strokeWidth="2" />
    {Array.from({ length: 11 }, (_, i) => <circle key={i} cx={21 + i * 16} cy="75" r="4" fill={laque} stroke={encre} />)}
    <g transform="translate(1 5) scale(.7)">{fiche}</g>
    <g transform="translate(97 49)">
      <g className="tcw-roue">
        {Array.from({ length: 8 }, (_, i) => (
          <rect key={i} transform={`rotate(${i * 45})`} x="-5" y="-33" width="10" height="15" rx="2" fill={or} stroke={encre} strokeWidth="2" />
        ))}
        <circle cx="0" cy="0" r="25" fill={or} stroke={encre} strokeWidth="2.5" />
        <circle cx="0" cy="0" r="20" fill={laque} stroke={bronze} strokeWidth="2" />
        {Array.from({ length: 5 }, (_, i) => <path key={i} transform={`rotate(${i * 72})`} d="M0 0V17" stroke={or} strokeWidth="4" />)}
        <circle cx="0" cy="0" r="9" fill={bronze} stroke={encre} strokeWidth="2" />
        <circle cx="0" cy="0" r="5" fill={papier} stroke={encre} strokeWidth="1.5" />
      </g>
    </g>
    <g className="tcw-leve">
      <g transform="translate(129 4) scale(.71)">
        {fiche}
        <path d="M37 60L47 69L68 47" stroke={vert} strokeWidth="5" />
      </g>
    </g>
    <path d="M60 14H72L67 9M141 14H129M141 14L136 19" stroke={accent} strokeWidth="2.4" />
  </>,

  destinataire: <>
    <g transform="translate(-4 4) rotate(-9 48 53)">
      <rect x="10" y="27" width="84" height="54" rx="4" fill={papier} stroke={encre} strokeWidth="2" />
      <rect x="17" y="45" width="46" height="24" rx="3" fill={tranche} stroke={bronze} strokeWidth="1.2" />
      <path d="M23 52H51M23 58H56M23 63H45" stroke={encre} strokeWidth="1.6" />
      <rect x="73" y="32" width="14" height="16" rx="1" fill={or} stroke={encre} />
      <path d="M75 41H92M75 45H92" stroke={bronze} strokeWidth="2" />
    </g>
    <g className="tcw-leve">
      <path d="M62 7C42 7 34 31 62 57C91 31 83 7 62 7Z" fill={accent} stroke={encre} strokeWidth="2" />
      <circle cx="62" cy="24" r="8" fill={papier} stroke={encre} strokeWidth="1.8" />
    </g>
  </>,

  kbis: <>
    <g transform="rotate(-7 48 44)">
      {feuillet}
      <rect x="26" y="20" width="45" height="21" rx="2" fill={or} stroke={encre} strokeWidth="1.6" />
      <text fill={encre} x="48" y="36" fontSize="17" textAnchor="middle" fontWeight="800" fontFamily="Georgia,serif">Kbis</text>
      <path d="M28 49h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M29 61H46M29 72Q34 61 39 69T49 65" stroke={encre} strokeWidth="1.6" />
    </g>
    <g className="tcw-balance">
      <g transform="translate(72 65) scale(0.89)">{sceau}</g>
    </g>
  </>,

  synthese: <>
    <g transform="rotate(6 48 43)">
      {feuillet}
      <path d="M28 23h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M28 36h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M28 49h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M28 62h36m-36 6h24" stroke={bronze} strokeWidth="2" />
    </g>
    <g className="tcw-incline">
      <circle cx="67" cy="61" r="23" fill={or} stroke={encre} strokeWidth="2" />
      <path d="M67 61V38A23 23 0 0 1 89 68Z" fill={accent} stroke={encre} strokeWidth="1.7" />
      <path d="M67 61L89 68A23 23 0 0 1 54 80Z" fill={papier} stroke={encre} strokeWidth="1.7" />
    </g>
  </>,

  ressort: <>
    <path d="M6 22L37 12L64 22L94 12V73L64 83L37 73L6 83Z" fill={papier} stroke={encre} strokeWidth="2" />
    <path d="M37 12L64 22V83L37 73Z" fill={tranche} stroke={bronze} strokeWidth="2" />
    <path d="M8 68L38 32L65 65L93 44" stroke={bronze} strokeWidth="4" />
    <rect x="11" y="28" width="44" height="21" rx="2" fill={or} stroke={encre} strokeWidth="1.3" />
    <text fill={encre} x="33" y="44" fontSize="17" textAnchor="middle" fontWeight="800" fontFamily="Georgia,serif">Kbis</text>
    <g className="tcw-leve">
      <path d="M73 13C53 13 48 35 73 59C99 35 91 13 73 13Z" fill={accent} stroke={encre} strokeWidth="2" />
      <circle cx="73" cy="30" r="7" fill={papier} stroke={encre} strokeWidth="1.6" />
    </g>
  </>,

  rne: <>
    <g transform="rotate(-4 50 50)">
      {feuillet}
      <text fill={encre} x="47" y="30" fontSize="17" textAnchor="middle" fontWeight="800" fontFamily="Georgia,serif">RNE</text>
      <path d="M48 43V54H32V61M48 54H64V61" stroke={encre} strokeWidth="2.4" />
      <rect x="39" y="36" width="18" height="10" rx="2" fill={or} stroke={encre} strokeWidth="2" />
      <rect x="25" y="60" width="14" height="10" rx="2" fill={bronze} stroke={encre} strokeWidth="2" />
      <rect x="57" y="60" width="14" height="10" rx="2" fill={bronze} stroke={encre} strokeWidth="2" />
    </g>
  </>,

  toutes: <>
    <g transform="rotate(-13 45 64) translate(-5 0) scale(1 .9)">{fiche}</g>
    <g transform="rotate(14 48 65) translate(7 -2) scale(1 .9)">{fiche}</g>
    <g className="tcw-leve">
      <g transform="translate(-4 15) scale(1.07 .83)">
        {chemise}
        <path d="M9 39H32L39 46H90L84 77H8Z" fill={or} stroke={encre} strokeWidth="2" />
        <rect x="29" y="54" width="36" height="14" rx="2" fill={papier} stroke={encre} strokeWidth="1.8" />
        <path d="M35 61H59" stroke={bronze} strokeWidth="3" />
      </g>
    </g>
  </>,

  endettement: <>
    <g transform="translate(-7 0) rotate(-6 50 50)">
      {feuillet}
      <path d="M28 18h36m-36 6h24" stroke={bronze} strokeWidth="2" />
      <path d="M30 50H67M31 44V37M40 44V32M49 44V36M58 44V27" stroke={encre} strokeWidth="3.3" />
    </g>
    <g transform="translate(29 77)">
      {Array.from({ length: 3 }, (_, i) => <g key={i} transform={`translate(0 ${-7 * i})`}>{piece}</g>)}
    </g>
    <g transform="translate(56 76)">
      {Array.from({ length: 5 }, (_, i) => <g key={i} transform={`translate(0 ${-7 * i})`}>{piece}</g>)}
    </g>
    <g className="tcw-leve">
      <circle cx="75" cy="63" r="18" fill={or} stroke={encre} strokeWidth="2" />
      <circle cx="75" cy="63" r="14" stroke={bronze} strokeWidth="1.8" />
      <path d="M81 56Q79 54 76 54C67 54 67 72 76 72Q79 72 81 70M67 61H78M67 65H76" stroke={encre} strokeWidth="2.5" />
    </g>
  </>,

  faillite: <>
    <g transform="rotate(-5 46 47)">
      {feuillet}
      <rect x="26" y="12" width="34" height="8" rx="2" fill={laque} />
      <path d="M27 27H65M27 33H57M27 39H63" stroke={bronze} strokeWidth="2" />
      <path d="M28 52L42 44L56 52Z" fill={laque} stroke={encre} strokeWidth="1.6" />
      <path d="M29 56H55M32 59V69M39 59V69M46 59V69M53 59V69M29 72H55" stroke={encre} strokeWidth="2.4" />
    </g>
    <g className="tcw-balance">
      <g transform="translate(72 62) scale(1.04)">{sceau}</g>
    </g>
  </>,
}

export type Motif = keyof typeof dessins

export function Illustration({ motif, classe = '' }: { motif: Motif; classe?: string }) {
  return (
    <svg className={`tcw-dessin ${classe}`} data-dessin={motif} aria-hidden="true" focusable="false"
         viewBox={motif === 'automate' ? '0 0 200 96' : '0 0 100 96'} fill="none" strokeLinecap="round" strokeLinejoin="round">
      {motif !== 'automate' && <path d="M9 85Q50 81 91 85Q50 91 9 85" fill={bronze} />}
      {dessins[motif]}
    </svg>
  )
}

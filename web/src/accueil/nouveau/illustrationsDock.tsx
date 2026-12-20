// LES ICONES DE LA BARRE DU BAS, dessinees comme celles de la barre du bas de Commandes web (demande du 20/12/2026,
// conv-3004) : papier, laque, or et bronze du theme, encre sombre, un objet par metier. Elles reprennent les pieces de
// dessin de Commandes web (commandesWeb/Illustrations.tsx : feuillet, fiche, sceau, loupe, piece...) ; leurs couleurs
// viennent des metaux de l'accueil (.na-dessin, rig-nouvel-accueil.css). Le menu de gauche et les volets gardent IconeMenu.
//
// Les boutons sont reperes par leur cle dans le dock : le titre de l'operation, ou le domaine quand il tient en un seul
// bouton (« compta »). illustrationsDock.test.tsx relit Pont/MenuAccueil.cs : un bouton sans dessin le fait echouer.

import type { ReactNode } from 'react'
import {
  accent, bronze, chemise, cire, eclat, encre, etoile, feuillet, fiche, laque, loupe, or, papier, piece, reflet, sceau, tranche, vert,
} from '../../ecrans/commandesWeb/Illustrations'

const lignes = (y: number) => <path d={`M28 ${y}h36m-36 6h24`} stroke={bronze} strokeWidth="2" />

export const DESSINS_DOCK: Readonly<Record<string, ReactNode>> = {
  // Le presse-papier : la pince en or, la formalite cochee.
  'Formalités': <>
    <rect x="16" y="12" width="62" height="74" rx="5" fill={laque} stroke={encre} strokeWidth="2" />
    <path d="M23 19H71V80H23Z" fill={papier} stroke={bronze} strokeWidth="1.4" />
    <path d="M36 6H58Q61 6 61 9V18H33V9Q33 6 36 6Z" fill={or} stroke={encre} strokeWidth="2" />
    <path d="M38 11H56" stroke={eclat} strokeWidth="2" />
    <path d="M30 30H64M30 37H55M30 44H61" stroke={bronze} strokeWidth="2" />
    <path d="M33 60L42 69L60 51" stroke={vert} strokeWidth="5" />
    <g className="tcw-leve"><g transform="translate(82 18)">{etoile}</g></g>
  </>,

  // La chemise du dossier, sa fiche et son etiquette.
  'Dossiers RCS': <>
    {chemise}
    <g transform="rotate(-7 40 60)">{fiche}</g>
    <g className="tcw-leve">
      <path d="M8 76L14 38Q15 35 19 35H90L84 77Z" fill={or} stroke={encre} strokeWidth="2" />
      <path d="M18 39H84" stroke={eclat} strokeWidth="2" />
      <rect x="30" y="48" width="38" height="16" rx="2" fill={papier} stroke={encre} strokeWidth="1.6" />
      <text fill={encre} x="49" y="61" fontSize="13" textAnchor="middle" fontWeight="800" fontFamily="Georgia,serif">RCS</text>
    </g>
  </>,

  // Les comptes annuels : le bilan et sa courbe qui monte, la pile de pieces.
  'DCA': <>
    <g transform="rotate(-6 46 46)">
      {feuillet}
      {lignes(18)}
      <path d="M29 66H67M30 60V52M40 60V45M50 60V48M60 60V36" stroke={encre} strokeWidth="3.4" />
      <path d="M29 47L40 39L50 42L64 28" stroke={accent} strokeWidth="2.2" />
    </g>
    <g className="tcw-leve"><g transform="translate(76 80)">
      {Array.from({ length: 4 }, (_, i) => <g key={i} transform={`translate(0 ${-7 * i})`}>{piece}</g>)}
    </g></g>
  </>,

  // Les beneficiaires effectifs : la societe et, sous elle, ceux qui la detiennent.
  'DBE': <>
    <g transform="rotate(-4 50 50)">
      {feuillet}
      <rect x="35" y="15" width="26" height="17" rx="2" fill={or} stroke={encre} strokeWidth="1.8" />
      <path d="M40 21H56M40 26H51" stroke={encre} strokeWidth="1.6" />
      <path d="M48 32V42M31 42H65M31 42V48M65 42V48M48 42V48" stroke={encre} strokeWidth="2.2" />
    </g>
    {[[30, 0], [48, 1], [66, 0]].map(([x, haut]) => (
      <g key={x} className={haut ? 'tcw-leve' : undefined}>
        <circle cx={x} cy={57} r="6" fill={papier} stroke={encre} strokeWidth="1.8" />
        <path d={`M${x! - 10} 78Q${x! - 10} 65 ${x} 65Q${x! + 10} 65 ${x! + 10} 78Z`} fill={haut ? or : laque} stroke={encre} strokeWidth="1.8" />
      </g>
    ))}
  </>,

  // Le depot des actes : deux actes qui descendent dans la corbeille du greffe.
  'DAS': <>
    <g transform="translate(6 -4) rotate(8 50 40) scale(.82)">{feuillet}{lignes(24)}</g>
    <g className="tcw-sort"><g transform="translate(-6 -2) rotate(-6 50 40) scale(.82)">
      {feuillet}
      {lignes(24)}
      {lignes(40)}
    </g></g>
    <path d="M8 58H92L86 84H14Z" fill={laque} stroke={encre} strokeWidth="2" />
    <path d="M8 58H92V63H8Z" fill={or} stroke={encre} strokeWidth="1.8" />
    <path d="M14 61H86" stroke={eclat} strokeWidth="1.5" />
    <path d="M38 70H62" stroke={reflet} strokeWidth="3" />
  </>,

  // La surveillance : l'oeil grand ouvert, la pupille d'or, la loupe.
  'Surveillances': <>
    <path d="M6 44Q40 8 84 44Q40 80 6 44Z" fill={papier} stroke={encre} strokeWidth="2.4" />
    <circle cx="45" cy="44" r="17" fill={or} stroke={encre} strokeWidth="2" />
    <circle cx="45" cy="44" r="12" stroke={bronze} strokeWidth="1.8" />
    <circle cx="45" cy="44" r="7" fill={encre} />
    <circle cx="40" cy="39" r="3" fill={eclat} />
    <path d="M14 30L8 22M30 20L27 11M50 18V9M68 23L73 14" stroke={encre} strokeWidth="2.2" />
    <g className="tcw-loupe"><g transform="translate(28 22) scale(.62)">{loupe}</g></g>
  </>,

  // Les affaires du tribunal : la balance, le fleau d'or.
  'Affaires': <>
    <rect x="30" y="78" width="40" height="8" rx="3" fill={laque} stroke={encre} strokeWidth="2" />
    <path d="M47 18H53V79H47Z" fill={or} stroke={encre} strokeWidth="1.8" />
    <circle cx="50" cy="14" r="5" fill={or} stroke={encre} strokeWidth="1.8" />
    <g className="tcw-balance">
      <path d="M12 26H88" stroke={encre} strokeWidth="5" />
      <path d="M12 26H88" stroke={or} strokeWidth="2.4" />
      <path d="M16 27L6 56M16 27L26 56M84 27L74 56M84 27L94 56" stroke={bronze} strokeWidth="1.6" />
      <path d="M3 56H29Q16 70 3 56Z" fill={laque} stroke={encre} strokeWidth="2" />
      <path d="M71 56H97Q84 70 71 56Z" fill={laque} stroke={encre} strokeWidth="2" />
    </g>
  </>,

  // Le calendrier des audiences : l'en-tete laque, les anneaux d'or, le jour marque.
  'Audiences': <>
    <rect x="13" y="16" width="74" height="66" rx="5" fill={papier} stroke={encre} strokeWidth="2" />
    <path d="M13 34V21Q13 16 18 16H82Q87 16 87 21V34Z" fill={laque} stroke={encre} strokeWidth="2" />
    <path d="M19 22H81" stroke={reflet} strokeWidth="2" />
    {[30, 50, 70].map((x) => <rect key={x} x={x - 3} y="8" width="6" height="16" rx="3" fill={or} stroke={encre} strokeWidth="1.6" />)}
    {Array.from({ length: 12 }, (_, i) => (
      <rect key={i} x={21 + i % 4 * 15} y={42 + Math.floor(i / 4) * 12} width="10" height="7" rx="1.5" fill={i === 6 ? cire : tranche} stroke={i === 6 ? encre : bronze} strokeWidth="1.2" />
    ))}
    <g className="tcw-leve"><g transform="translate(80 74) scale(.62)">{sceau}</g></g>
  </>,

  // Les decisions : le marteau du juge, la tete laque cerclee d'or, sur son socle.
  'Décisions': <>
    <g transform="translate(2 28) rotate(-8 40 45) scale(.62)">{fiche}</g>
    <rect x="44" y="72" width="48" height="11" rx="3" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="49" y="66" width="38" height="8" rx="2" fill={or} stroke={encre} strokeWidth="1.8" />
    <g className="tcw-balance">
      <path d="M38 40L44 34L84 74Q86 78 82 80Q79 81 78 78Z" fill={bronze} stroke={encre} strokeWidth="1.8" />
      <g transform="rotate(-45 33 31)">
        <rect x="13" y="20" width="40" height="22" rx="5" fill={laque} stroke={encre} strokeWidth="2" />
        <rect x="18" y="18" width="6" height="26" rx="2" fill={or} stroke={encre} strokeWidth="1.6" />
        <rect x="42" y="18" width="6" height="26" rx="2" fill={or} stroke={encre} strokeWidth="1.6" />
        <path d="M27 25H39" stroke={reflet} strokeWidth="2" />
      </g>
    </g>
  </>,

  // Les procedures collectives : la bouee, ses quartiers d'or et de cire.
  'Procédures collectives': <>
    <g className="tcw-incline">
      <circle cx="50" cy="46" r="34" fill={papier} stroke={encre} strokeWidth="2.4" />
      {[0, 90, 180, 270].map((a) => (
        <path key={a} transform={`rotate(${a} 50 46)`} d="M50 12A34 34 0 0 1 74 22L64 32A20 20 0 0 0 50 26Z" fill={cire} stroke={encre} strokeWidth="1.8" />
      ))}
      <circle cx="50" cy="46" r="20" fill={laque} stroke={encre} strokeWidth="2.2" />
      <circle cx="50" cy="46" r="27" stroke={or} strokeWidth="1.6" strokeDasharray="5 4" />
      <path d="M26 30A30 30 0 0 1 40 18" stroke={eclat} strokeWidth="3" />
    </g>
  </>,

  // Les injonctions de payer : la facture et ses pieces.
  'Injonctions de payer': <>
    <g transform="rotate(-7 48 44)">
      <path d="M20 7H78V85L71 80L64 85L57 80L50 85L43 80L36 85L29 80L20 85Z" fill={papier} stroke={encre} strokeWidth="2" />
      <rect x="27" y="14" width="30" height="8" rx="2" fill={cire} />
      {lignes(30)}
      <path d="M29 50H66M29 58H66" stroke={encre} strokeWidth="1.6" />
      <text fill={encre} x="62" y="73" fontSize="13" textAnchor="end" fontWeight="800" fontFamily="Georgia,serif">€</text>
    </g>
    <g className="tcw-leve">
      <circle cx="75" cy="64" r="17" fill={or} stroke={encre} strokeWidth="2" />
      <circle cx="75" cy="64" r="13" stroke={bronze} strokeWidth="1.8" />
      <path d="M81 57Q79 55 76 55C68 55 68 73 76 73Q79 73 81 71M68 62H78M68 66H76" stroke={encre} strokeWidth="2.4" />
    </g>
  </>,

  // Les suivis : le moniteur et son pouls, la derniere mesure en or.
  'Suivis': <>
    <rect x="8" y="14" width="84" height="56" rx="6" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="14" y="20" width="72" height="44" rx="3" fill={papier} stroke={bronze} strokeWidth="1.4" />
    <path d="M18 34H82M18 50H82" stroke={tranche} strokeWidth="1.2" />
    <path d="M18 44H34L40 30L48 58L55 38L60 44H70" stroke={encre} strokeWidth="2.6" />
    <circle className="tcw-leve" cx="74" cy="44" r="4.5" fill={or} stroke={encre} strokeWidth="1.6" />
    <path d="M40 70H60L64 80H36Z" fill={bronze} stroke={encre} strokeWidth="1.8" />
    <rect x="28" y="78" width="44" height="6" rx="2" fill={or} stroke={encre} strokeWidth="1.6" />
  </>,

  // La comptabilite (un bouton pour tout le domaine) : la calculatrice, son ecran d'or, son ticket.
  'compta': <>
    <g className="tcw-sort">
      <path d="M58 6H84V40L80 37L76 40L72 37L68 40L64 37L58 40Z" fill={papier} stroke={encre} strokeWidth="1.8" />
      <path d="M63 14H79M63 20H75M63 26H79" stroke={bronze} strokeWidth="1.8" />
    </g>
    <rect x="14" y="16" width="56" height="70" rx="6" fill={laque} stroke={encre} strokeWidth="2" />
    <rect x="20" y="23" width="44" height="15" rx="2" fill={or} stroke={encre} strokeWidth="1.6" />
    <path d="M46 30H59" stroke={encre} strokeWidth="2.4" />
    {Array.from({ length: 12 }, (_, i) => (
      <rect key={i} x={20 + i % 4 * 11.3} y={44 + Math.floor(i / 4) * 12.6} width="8.6" height="9" rx="1.6" fill={i === 11 ? cire : papier} stroke={encre} strokeWidth="1.2" />
    ))}
  </>,

  // LA BARRE DU HAUT (conv-3004) : la maison, premier onglet (BarreRig.tsx), toit laque et porte en or.
  'Accueil': <>
    <rect x="66" y="18" width="9" height="20" rx="1" fill={bronze} stroke={encre} strokeWidth="1.8" />
    <rect x="21" y="44" width="58" height="42" rx="2" fill={papier} stroke={encre} strokeWidth="2" />
    <path d="M10 50L50 13L90 50Q91 54 86 54L50 22L14 54Q9 54 10 50Z" fill={laque} stroke={encre} strokeWidth="2" />
    <path d="M19 47L50 18L81 47" stroke={or} strokeWidth="2.4" />
    <rect x="41" y="60" width="18" height="26" rx="2" fill={or} stroke={encre} strokeWidth="1.8" />
    <circle cx="54" cy="74" r="1.8" fill={encre} />
    <rect x="27" y="58" width="10" height="10" rx="1" fill={eclat} stroke={encre} strokeWidth="1.4" />
    <rect x="63" y="58" width="10" height="10" rx="1" fill={eclat} stroke={encre} strokeWidth="1.4" />
  </>,

  // Le champ Jarvitel (BarreJarvitel.tsx) : la bulle de la question, l'etincelle en or.
  'Jarvitel': <>
    <path d="M16 14H84Q90 14 90 20V60Q90 66 84 66H46L28 84V66H16Q10 66 10 60V20Q10 14 16 14Z" fill={papier} stroke={encre} strokeWidth="2" />
    <path d="M17 20H83" stroke={bronze} strokeWidth="1.4" />
    <g transform="translate(50 41) scale(3.2)">{etoile}</g>
    <g className="tcw-leve"><g transform="translate(76 26) scale(1.3)">{etoile}</g></g>
  </>,

  // Un bouton inconnu : la feuille.
  'feuille': <>
    <g transform="rotate(-5 48 46)">{feuillet}{lignes(24)}{lignes(40)}{lignes(56)}</g>
  </>,
}

/** Le dessin de l'onglet d'une vue : celui du bouton du dock qui range son operation (son titre, ou son domaine
 *  regroupe en un bouton, « compta »), sinon la feuille. */
export function cleOnglet(verbe: { titre: string, teinte: string }): string {
  return DESSINS_DOCK[verbe.titre] ? verbe.titre : DESSINS_DOCK[verbe.teinte] ? verbe.teinte : 'feuille'
}

/** L'icone d'un bouton du dock ; un bouton sans dessin prend la feuille. */
export function IconeDock({ cle, classe = '' }: { cle: string, classe?: string }) {
  return (
    <svg className={`na-dessin ${classe}`.trim()} data-dessin={DESSINS_DOCK[cle] ? cle : 'feuille'} viewBox="0 0 100 96" fill="none"
         strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
      <path d="M9 87Q50 83 91 87Q50 93 9 87" fill={bronze} />
      {DESSINS_DOCK[cle] ?? DESSINS_DOCK.feuille}
    </svg>
  )
}

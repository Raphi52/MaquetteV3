// LES ICONES DE LA BARRE DU HAUT (onglets, maison, champ Jarvitel), conv-3004 du 20/12/2026. Les dessins de la barre
// du bas (illustrationsDock.tsx), reduits a 20 px, devenaient des taches sombres : ici chaque objet est redessine pour
// sa taille, sur une grille de 24, comme les icones de la barre de Commandes web : papier creme bien clair, or franc,
// un seul trait d'encre, et une lueur doree posee en CSS (.rig-dessin-haut, rig-accueil.css). Les couleurs viennent du
// theme par StyleDessinsBarre (commandesWeb/Illustrations.tsx), posee sur .rig-dessin-barre.
//
// Memes cles que la barre du bas (cleOnglet) : un onglet prend l'objet du bouton de son operation.
// illustrationsBarre.test.tsx exige un dessin du haut pour chaque bouton de la barre du bas.

import type { ReactNode } from 'react'
import { bronze, cire, eclat, encre, or, papier, vert } from '../../ecrans/commandesWeb/Illustrations'

const T = { stroke: encre, strokeWidth: 1.3 } as const
const ligne = (d: string, couleur: string = encre, epaisseur = 1.3) =>
  <path d={d} stroke={couleur} strokeWidth={epaisseur} />

/** L'etincelle a quatre branches, centree en (x, y), de rayon r. */
const etincelle = (x: number, y: number, r: number) => {
  const c = r * .3
  return <path d={`M${x} ${y - r}L${x + c} ${y - c}L${x + r} ${y}L${x + c} ${y + c}L${x} ${y + r}L${x - c} ${y + c}L${x - r} ${y}L${x - c} ${y - c}Z`}
               fill={or} {...T} />
}

export const DESSINS_HAUT: Readonly<Record<string, ReactNode>> = {
  // Le presse-papier : pince d'or, coche verte.
  'Formalités': <>
    <rect x="4.5" y="4" width="15" height="18" rx="2" fill={papier} {...T} />
    <rect x="8" y="2" width="8" height="4.5" rx="1.2" fill={or} {...T} />
    {ligne('M8 15l2.6 2.6L16.5 11', vert, 2.2)}
  </>,

  // La chemise d'or, sa feuille et l'etiquette RCS.
  'Dossiers RCS': <>
    <path d="M2.5 19.5V5.5Q2.5 4.5 3.5 4.5H9l2 2h9.5q1 0 1 1v12Z" fill={bronze} {...T} />
    <rect x="5" y="6.5" width="14" height="8" rx="1" fill={papier} {...T} />
    <path d="M2 10.5H22L20.8 20.5H3.2Z" fill={or} {...T} />
    <rect x="8.5" y="13" width="7" height="3.6" rx=".8" fill={papier} {...T} />
  </>,

  // Les comptes annuels : le bilan et sa pile de pieces d'or.
  'DCA': <>
    <rect x="3" y="2.5" width="13" height="17" rx="1.6" fill={papier} {...T} />
    {ligne('M6.5 15.5V12M9.5 15.5V8.5M12.5 15.5V10.5', encre, 2)}
    {[0, 1, 2].map((i) => <ellipse key={i} cx="17.5" cy={20.5 - i * 2.6} rx="4.5" ry="1.8" fill={or} {...T} />)}
  </>,

  // Les beneficiaires effectifs : la societe en or, ceux qui la detiennent dessous.
  'DBE': <>
    <rect x="7.5" y="2" width="9" height="6" rx="1.2" fill={or} {...T} />
    {ligne('M12 8v3.5M5 11.5h14M5 11.5v2M12 11.5v2M19 11.5v2')}
    {[5, 12, 19].map((x) => <circle key={x} cx={x} cy="17.5" r="3.6" fill={x === 12 ? or : papier} {...T} />)}
  </>,

  // Le depot des actes : deux feuilles qui tombent dans la corbeille d'or.
  'DAS': <>
    <rect x="9" y="2" width="10" height="13" rx="1.2" fill={papier} {...T} transform="rotate(10 14 8)" />
    <rect x="5" y="3" width="10" height="13" rx="1.2" fill={papier} {...T} transform="rotate(-6 10 9)" />
    <path d="M2 13H22L20.5 21.5H3.5Z" fill={or} {...T} />
    {ligne('M8.5 17h7', eclat, 1.6)}
  </>,

  // La surveillance : l'oeil grand ouvert, l'iris d'or.
  'Surveillances': <>
    <path d="M1.5 12Q12 1.5 22.5 12Q12 22.5 1.5 12Z" fill={papier} {...T} />
    <circle cx="12" cy="12" r="4.6" fill={or} {...T} />
    <circle cx="12" cy="12" r="1.9" fill={encre} />
    <circle cx="10.4" cy="10.4" r="1" fill={eclat} />
  </>,

  // Les affaires du tribunal : la balance d'or, ses plateaux clairs.
  'Affaires': <>
    <path d="M11 4.5h2V20h-2Z" fill={or} {...T} />
    <rect x="6.5" y="19.5" width="11" height="2.5" rx="1" fill={or} {...T} />
    <path d="M3 6.5h18" stroke={encre} strokeWidth="3.4" strokeLinecap="round" />
    <path d="M3 6.5h18" stroke={or} strokeWidth="1.6" strokeLinecap="round" />
    {ligne('M4.5 7L2 13.5M4.5 7l2.5 6.5M19.5 7L17 13.5M19.5 7l2.5 6.5', encre, 1)}
    <path d="M1 13.5h7Q4.5 18 1 13.5Z" fill={papier} {...T} />
    <path d="M16 13.5h7Q19.5 18 16 13.5Z" fill={papier} {...T} />
    <circle cx="12" cy="3.5" r="1.8" fill={or} {...T} />
  </>,

  // Le calendrier des audiences : en-tete d'or, le jour marque a la cire.
  'Audiences': <>
    <rect x="3" y="4.5" width="18" height="17" rx="2" fill={papier} {...T} />
    <path d="M3 9.5V6.5q0-2 2-2h14q2 0 2 2v3Z" fill={or} {...T} />
    {ligne('M8 2.5v4M16 2.5v4', encre, 2)}
    {[0, 1, 2, 3, 4, 5].map((i) => (
      <rect key={i} x={6 + i % 3 * 4.5} y={12 + Math.floor(i / 3) * 4.5} width="3" height="2.6" rx=".6"
            fill={i === 4 ? cire : bronze} />
    ))}
  </>,

  // Les decisions : le marteau du juge, tete d'or, sur son socle.
  'Décisions': <>
    <path d="M10.5 11.5l9 9" stroke={encre} strokeWidth="3.4" strokeLinecap="round" />
    <path d="M10.5 11.5l9 9" stroke={bronze} strokeWidth="1.6" strokeLinecap="round" />
    <rect x="3" y="5" width="11" height="6" rx="1.4" fill={or} {...T} transform="rotate(-45 8.5 8)" />
    <rect x="2" y="19" width="10" height="3" rx="1" fill={papier} {...T} />
  </>,

  // Les procedures collectives : la bouee, ses quartiers a la cire.
  'Procédures collectives': <>
    <circle cx="12" cy="12" r="9.5" fill={papier} {...T} />
    {[0, 90, 180, 270].map((a) => (
      <path key={a} transform={`rotate(${a} 12 12)`} d="M12 2.5A9.5 9.5 0 0 1 18.7 5.3L15.2 8.8A4.5 4.5 0 0 0 12 7.5Z" fill={cire} {...T} />
    ))}
    <circle cx="12" cy="12" r="4.5" fill={or} {...T} />
  </>,

  // Les injonctions de payer : la facture et sa piece d'or a l'euro.
  'Injonctions de payer': <>
    <path d="M3.5 2.5h12v19l-2-1.4-2 1.4-2-1.4-2 1.4-2-1.4-2 1.4Z" fill={papier} {...T} />
    {ligne('M6.5 7h6M6.5 10.5h4', bronze, 1.6)}
    <circle cx="16.5" cy="15.5" r="6" fill={or} {...T} />
    {ligne('M18.6 13.2q-.7-.7-1.8-.7c-2.6 0-2.6 6 0 6q1.1 0 1.8-.7M14 15h3.4M14 16.4h3')}
  </>,

  // Les suivis : le moniteur d'or et son pouls.
  'Suivis': <>
    <rect x="1.5" y="3" width="21" height="14" rx="2" fill={or} {...T} />
    <rect x="3.5" y="5" width="17" height="10" rx="1" fill={papier} {...T} />
    {ligne('M4.5 10.5h3.5l1.5-3.5 2.5 6 1.5-4 1 1.5h4', encre, 1.6)}
    <path d="M9.5 17h5l1 3.5h-7Z" fill={bronze} {...T} />
    <rect x="6" y="20" width="12" height="2.2" rx="1" fill={or} {...T} />
  </>,

  // La comptabilite : la calculatrice d'or, son ecran clair.
  'compta': <>
    <rect x="4" y="1.5" width="16" height="21" rx="2.4" fill={or} {...T} />
    <rect x="6.5" y="4" width="11" height="4.5" rx=".8" fill={papier} {...T} />
    {Array.from({ length: 9 }, (_, i) => (
      <rect key={i} x={6.5 + i % 3 * 4} y={10.5 + Math.floor(i / 3) * 3.8} width="3" height="2.6" rx=".6"
            fill={i === 8 ? cire : papier} {...T} strokeWidth=".9" />
    ))}
  </>,

  // La maison : murs clairs, toit d'or, porte sombre.
  'Accueil': <>
    <path d="M5 11.5V21h14v-9.5" fill={papier} {...T} />
    <path d="M1.8 12.2L12 3l10.2 9.2" stroke={encre} strokeWidth="3.6" strokeLinecap="round" strokeLinejoin="round" />
    <path d="M1.8 12.2L12 3l10.2 9.2" stroke={or} strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" />
    <rect x="9.6" y="14.5" width="4.8" height="6.5" rx="1" fill={or} {...T} />
  </>,

  // Jarvitel : la bulle de la question, l'etincelle d'or.
  'Jarvitel': <>
    <path d="M4 3h16q2 0 2 2v10q0 2-2 2h-8l-5 4.5V17H4q-2 0-2-2V5q0-2 2-2Z" fill={papier} {...T} />
    {etincelle(12, 10, 5.4)}
    <circle cx="18.5" cy="6" r="1" fill={or} />
  </>,

  // Un onglet sans operation connue : la feuille, son coin d'or.
  'feuille': <>
    <path d="M5 2.5h10l4.5 4.5v14.5H5Z" fill={papier} {...T} />
    <path d="M15 2.5V7h4.5Z" fill={or} {...T} />
    {ligne('M8 11h8M8 14.5h8M8 18h5', bronze, 1.6)}
  </>,
}

/** Le dessin de l'onglet d'une vue : celui du bouton qui range son operation (son titre, ou son domaine regroupe en
 *  un bouton, « compta »), sinon la feuille. */
export function cleOnglet(verbe: { titre: string, teinte: string }): string {
  return DESSINS_HAUT[verbe.titre] ? verbe.titre : DESSINS_HAUT[verbe.teinte] ? verbe.teinte : 'feuille'
}

/** L'icone de la barre du haut ; une cle inconnue prend la feuille. */
export function IconeHaut({ cle, classe = '' }: { cle: string, classe?: string }) {
  return (
    <svg className={`rig-dessin-barre rig-dessin-haut ${classe}`.trim()} data-dessin={DESSINS_HAUT[cle] ? cle : 'feuille'}
         viewBox="0 0 24 24" fill="none" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
      {DESSINS_HAUT[cle] ?? DESSINS_HAUT.feuille}
    </svg>
  )
}

// LES ICONES DE LA BARRE DU HAUT (onglets, maison, champ Jarvitel) : les objets de l'accueil (dessins.tsx) en petit, conv-3057
// du 22/12/2026. L'or poli reduit a 20 px devient une tache : chacun est redessine pour cette taille, sur une grille de 20.
// Une unite = un pixel, chaque bord tombe sur un pixel entier. Lumiere en haut a gauche ; aucun trait d'encre, le bord est le
// metal dans l'ombre ; une seule touche de rouge.
//
// LES AUTRES JEUX D'ICONES (jeux.ts, conv-3066) se lisent a cette taille : un onglet y montre l'image meme de son bouton. La
// maison et Jarvitel, qui n'en ont pas, gardent leur trace d'ici dans les matieres du jeu.
//
// Les matieres (metal, ivoire, email) et leurs tons viennent de matieres.ts, par StyleDessinsBarre (commandesWeb/Illustrations.tsx).
//
// Memes cles que la barre du bas (cleOnglet) : un onglet prend l'objet du bouton de son operation.
// illustrationsBarre.test.tsx exige un dessin du haut pour chaque bouton de la barre du bas.

import type { ReactNode } from 'react'
import { useApparence } from './apparence'
import { Objet } from './dessins'
import { OBJETS_DOCK } from './illustrationsDock'

const metal = 'url(#rig-objet-metal)', fonce = 'url(#rig-objet-fonce)', ivoire = 'url(#rig-objet-ivoire)', email = 'url(#rig-objet-email)'
const bord = 'var(--objet-bord)', blanc = 'var(--objet-blanc)', moyen = 'var(--objet-metal)', clair = 'var(--objet-clair)'

/** Un pave donne par ses pixels (x, y, largeur, hauteur) : son bord d'un pixel tient dedans. */
const Pave = ({ en: [x, y, l, h], r, fond }: { en: [number, number, number, number], r: number, fond: string }) =>
  <rect x={x + .5} y={y + .5} width={l - 1} height={h - 1} rx={r} fill={fond} stroke={bord} />

/** Un aplat, sans bord. */
const Aplat = ({ en: [x, y, l, h], r = 0, fond }: { en: [number, number, number, number], r?: number, fond: string }) =>
  <rect x={x} y={y} width={l} height={h} rx={r} fill={fond} />

const Forme = ({ d, fond }: { d: string, fond: string }) => <path d={d} fill={fond} stroke={bord} />
const Rond = ({ x, y, r, fond }: { x: number, y: number, r: number, fond: string }) => <circle cx={x} cy={y} r={r} fill={fond} stroke={bord} />
const Trait = ({ d, e = 1.5, ton = bord }: { d: string, e?: number, ton?: string }) => <path d={d} stroke={ton} strokeWidth={e} />

/** La perle d'email rouge et son reflet. */
const Perle = ({ x, y, r }: { x: number, y: number, r: number }) => <>
  <circle cx={x} cy={y} r={r} fill={email} />
  <circle cx={x - r * .35} cy={y - r * .4} r={r * .3} fill={blanc} opacity=".8" />
</>

export const DESSINS_HAUT: Readonly<Record<string, ReactNode>> = {
  // Le presse-papier et sa medaille cochee.
  'Formalités': <>
    <Pave en={[1, 2, 14, 17]} r={2.5} fond={metal} />
    <Aplat en={[3, 5, 10, 12]} r={1} fond={ivoire} />
    <Pave en={[4, 0, 8, 5]} r={2} fond={metal} />
    <Trait d="M5 8h6M5 11h3" />
    <Rond x={14} y={14} r={5.5} fond={fonce} />
    <Trait d="M11.6 14.2l1.8 1.8 3-3.7" e={1.9} ton={blanc} />
  </>,

  // La chemise, sa feuille et son etiquette.
  'Dossiers RCS': <>
    <Forme d="M1.5 16V4Q1.5 2.5 3 2.5H7.2L9 4.5H16Q17.5 4.5 17.5 6V12Z" fond={fonce} />
    <Pave en={[4, 6, 12, 6]} r={1} fond={ivoire} />
    <Forme d="M.5 10Q.5 8.5 2 8.5H18Q19.5 8.5 19.5 10L18.9 16Q18.7 17.5 17.2 17.5H2.8Q1.3 17.5 1.1 16Z" fond={metal} />
    <Aplat en={[6, 11, 8, 4]} r={1.4} fond={blanc} />
    <Perle x={10} y={13} r={1.6} />
  </>,

  // Les comptes annuels : le bilan et sa pile de pieces.
  'DCA': <>
    <Pave en={[1, 1, 14, 17]} r={2} fond={ivoire} />
    <Aplat en={[3, 11, 2, 5]} r={.5} fond={bord} />
    <Aplat en={[6, 7, 2, 9]} r={.5} fond={bord} />
    <Aplat en={[9, 4, 2, 6]} r={.5} fond={bord} />
    <Pave en={[9, 15, 11, 4]} r={1.5} fond={metal} />
    <Pave en={[9, 12, 11, 4]} r={1.5} fond={email} />
    <Pave en={[9, 9, 11, 4]} r={1.5} fond={metal} />
  </>,

  // Les beneficiaires effectifs : la societe, ceux qui la detiennent dessous.
  'DBE': <>
    <Trait d="M10 6v3M3.5 13V9.5h13V13M10 9v4" e={1.6} ton="var(--objet-lien)" />
    <Pave en={[4, 0, 12, 7]} r={1.8} fond={metal} />
    <Rond x={3.6} y={15.4} r={3.1} fond={ivoire} />
    <Rond x={16.4} y={15.4} r={3.1} fond={ivoire} />
    <Rond x={10} y={15.4} r={3.1} fond={email} />
  </>,

  // Le depot des actes : deux feuilles dans la corbeille.
  'DAS': <>
    <Pave en={[5, 1, 10, 8]} r={1.2} fond={ivoire} />
    <Pave en={[3, 4, 14, 8]} r={1.2} fond={ivoire} />
    <Forme d="M2 9.5H6L7.5 12H12.5L14 9.5H18Q19.5 9.5 19.4 11L18.7 16.6Q18.5 18.5 16.6 18.5H3.4Q1.5 18.5 1.3 16.6L.6 11Q.5 9.5 2 9.5Z" fond={metal} />
    <Perle x={10} y={15} r={1.7} />
  </>,

  // Les registres et les parutions : le tiroir a fiches, son etiquette et son intercalaire rouge.
  // Les annonces : le journal plié, son titre et sa pastille rouge.
  'Annonces au BODACC': <>
    <Pave en={[3, 2, 17, 17]} r={1.6} fond={metal} />
    <Pave en={[0, 0, 16, 19]} r={1.6} fond={ivoire} />
    <Aplat en={[3, 3, 10, 4]} r={0.8} fond={blanc} />
    <Trait d="M3 10.5h10M3 14h6" />
    <Perle x={17} y={4} r={2.4} />
  </>,
  'Registres et parutions': <>
    <Pave en={[3, 1, 8, 8]} r={1.2} fond={email} />
    <Pave en={[4, 3, 13, 8]} r={1.2} fond={ivoire} />
    <Trait d="M7 6h7" />
    <Pave en={[0, 8, 20, 11]} r={1.8} fond={metal} />
    <Aplat en={[6, 11, 8, 5]} r={1} fond={blanc} />
    <Trait d="M8 13.5h4" />
  </>,

  // La surveillance : l'oeil grand ouvert.
  'Surveillances': <>
    <Forme d="M.5 10Q10-2.4 19.5 10Q10 22.4 .5 10Z" fond={fonce} />
    <path d="M2 10Q10 .9 18 10Q10 19.1 2 10Z" fill={ivoire} />
    <Rond x={10} y={10} r={4.4} fond={fonce} />
    <Perle x={10} y={10} r={2.3} />
  </>,

  // Les affaires du tribunal : le livre de droit, sa balance et son signet.
  'Affaires': <>
    <Forme d="M2.5 3.5Q2.5 .5 5.5 .5H16.5Q17.5 .5 17.5 1.5V14.5H2.5Z" fond={fonce} />
    <Forme d="M2.5 16Q2.5 13.5 5 13.5H17.5V18.5H5Q2.5 18.5 2.5 16Z" fond={ivoire} />
    <Aplat en={[4.5, 1, 1, 12]} fond={bord} />
    <Trait d="M11.5 3v8M9.5 11.2h4M8 4.5h7" e={1.3} ton={blanc} />
    <path d="M6.6 7.4h3a1.5 1.7 0 0 1-3 0ZM13.4 7.4h3a1.5 1.7 0 0 1-3 0Z" fill={blanc} />
    <path d="M12 15h3v5l-1.5-1.3L12 20Z" fill={email} />
  </>,

  // Le calendrier des audiences, le jour marque de rouge.
  'Audiences': <>
    <Pave en={[1, 2, 18, 17]} r={2.5} fond={ivoire} />
    <Forme d="M1.5 7.5V5q0-2.5 2.5-2.5h12q2.5 0 2.5 2.5v2.5Z" fond={fonce} />
    <Pave en={[4, 0, 3, 5]} r={1.2} fond={metal} />
    <Pave en={[13, 0, 3, 5]} r={1.2} fond={metal} />
    {[0, 1, 2, 3, 4].map((i) => <Aplat key={i} en={[3 + i % 3 * 5, 9 + Math.floor(i / 3) * 4, 4, 3]} r={.8} fond={moyen} />)}
    <Aplat en={[13, 13, 4, 4]} r={.8} fond={email} />
  </>,

  // Les decisions : le marteau du juge sur son socle.
  'Décisions': <>
    <Trait d="M9.8 8.2L17 14.6" e={4} />
    <Trait d="M9.8 8.2L17 14.6" e={2.2} ton={clair} />
    <g transform="rotate(-50 7 6.2)">
      <Pave en={[1, 3, 12, 7]} r={1.6} fond={fonce} />
      <Aplat en={[5, 3.5, 4, 6]} fond={blanc} />
    </g>
    <Pave en={[2, 13, 9, 4]} r={1} fond={email} />
    <Pave en={[0, 16, 13, 4]} r={1.4} fond={metal} />
  </>,

  // Les procedures collectives : la bouee, ses quartiers rouges.
  'Procédures collectives': <>
    <path fillRule="evenodd" d="M10 .5a9.5 9.5 0 1 1 0 19a9.5 9.5 0 1 1 0-19ZM10 6a4 4 0 1 0 0 8a4 4 0 1 0 0-8Z" fill={ivoire} stroke={bord} />
    {[0, 90, 180, 270].map((a) => (
      <path key={a} transform={`rotate(${a} 10 10)`} d="M6.6 1.1Q10-.1 13.4 1.1L11.6 6.3Q10 5.7 8.4 6.3Z" fill={email} stroke={bord} />
    ))}
  </>,

  // Les injonctions de payer : la facture et sa piece a l'euro.
  'Injonctions de payer': <>
    <Forme d="M1.5 3Q1.5 1.5 3 1.5H12Q13.5 1.5 13.5 3V18.5L11.5 17 9.5 18.5 7.5 17 5.5 18.5 3.5 17 1.5 18.5Z" fond={ivoire} />
    <Trait d="M4 5h7M4 8h4" />
    <Rond x={13.8} y={13.3} r={5.7} fond={fonce} />
    <Trait d="M15.8 11.2q-.7-.7-1.7-.7c-2.6 0-2.6 5.6 0 5.6q1 0 1.7-.7M11.2 12.4h3.4M11.2 14.2h3" e={1.3} ton={blanc} />
  </>,

  // L'endettement : le certificat de la garantie inscrite, son sceau rouge.
  'Endettement': <>
    <Pave en={[0, 2, 20, 13]} r={1.6} fond={ivoire} />
    <Trait d="M3.5 5.5h9M3.5 8.5h7M3.5 11.5h5" />
    <path d="M12 13l-1 6.5 3.5-2 3.5 2-1-6.5Z" fill={metal} stroke={bord} />
    <Perle x={14.5} y={11.5} r={4} />
  </>,

  // Les etats et registres de l'endettement : deux certificats, l'un passe a l'autre.
  'États et registres': <>
    <Pave en={[0, 1, 12, 9]} r={1.4} fond={metal} />
    <Trait d="M2.5 4h6M2.5 6.5h4" />
    <Pave en={[8, 9, 12, 10]} r={1.4} fond={ivoire} />
    <Trait d="M10.5 12h6.5M10.5 14.5h4" />
    <Perle x={16.5} y={16} r={2.2} />
  </>,

  // Les suivis : le moniteur et son pouls.
  'Suivis': <>
    <Aplat en={[8, 14, 4, 4]} fond={bord} />
    <Pave en={[5, 16, 10, 3]} r={1} fond={metal} />
    <Pave en={[0, 1, 20, 14]} r={2.5} fond={fonce} />
    <Aplat en={[2, 3, 16, 10]} r={1.2} fond={ivoire} />
    <Trait d="M3.5 8.5h2.3l1.6-3 2.4 5.5 1.5-2.5h1.4" e={1.6} />
    <Perle x={15} y={8.4} r={1.7} />
  </>,

  // Les corrections : le crayon sur la feuille, sa gomme rouge.
  'Corrections et suppressions': <>
    <Pave en={[1, 1, 14, 18]} r={2} fond={ivoire} />
    <Trait d="M4 5.5h7M4 9.5h4" e={1.6} />
    <path d="M7 16.5l1-4L15 5.5l3 3L11 15.5z" fill={metal} stroke={bord} />
    <Perle x={17} y={5.5} r={2.4} />
  </>,

  // La comptabilite : la calculatrice, sa grande touche rouge.
  'compta': <>
    <Pave en={[2, 0, 16, 20]} r={2.8} fond={fonce} />
    <Aplat en={[4, 2, 12, 5]} r={1} fond={blanc} />
    {[0, 1, 3, 4].map((i) => <Aplat key={i} en={[4 + i % 3 * 4.5, 9 + Math.floor(i / 3) * 5, 3, 4]} r={.8} fond={blanc} />)}
    <Aplat en={[13, 9, 3, 9]} r={.8} fond={email} />
  </>,

  // La maison : murs clairs, toit de metal, porte rouge.
  'Accueil': <>
    <Pave en={[3, 8, 14, 12]} r={1.5} fond={ivoire} />
    <Forme d="M7.5 19.5V14Q7.5 12.5 9 12.5H11Q12.5 12.5 12.5 14V19.5Z" fond={email} />
    <Trait d="M2 10L10 3l8 7" e={4} />
    <Trait d="M2 10L10 3l8 7" e={2.2} ton={clair} />
  </>,

  // Jarvitel : la bulle de la question et l'etincelle.
  'Jarvitel': <>
    <Forme d="M4 .5H16Q19.5 .5 19.5 4V11Q19.5 14.5 16 14.5H10.5L6 19V14.5H4Q.5 14.5 .5 11V4Q.5 .5 4 .5Z" fond={fonce} />
    <Aplat en={[2.5, 2.5, 15, 10]} r={1.8} fond={ivoire} />
    <path d="M8.6 2.9Q9.3 6.8 13.2 7.5 9.3 8.2 8.6 12.1 7.9 8.2 4 7.5 7.9 6.8 8.6 2.9Z" fill={bord} />
    <Perle x={14.6} y={5} r={1.4} />
  </>,

  // Un onglet sans operation connue : la feuille et son sceau.
  'feuille': <>
    <Forme d="M2.5 3Q2.5 .5 5 .5H12L17.5 6V17Q17.5 19.5 15 19.5H5Q2.5 19.5 2.5 17Z" fond={metal} />
    <path d="M4.5 4Q4.5 2.5 6 2.5H11.4L15.5 6.6V16Q15.5 17.5 14 17.5H6Q4.5 17.5 4.5 16Z" fill={ivoire} />
    <Forme d="M11.5 1V4.5Q11.5 6.5 13.5 6.5H17Z" fond={fonce} />
    <Trait d="M6.5 9h6M6.5 12h3.5" />
    <Perle x={13} y={15} r={2.2} />
  </>,
}

/** Le dessin de l'onglet d'une vue : celui du bouton qui range son operation (son titre, ou son domaine regroupe en
 *  un bouton, « compta »), sinon la feuille. */
export function cleOnglet(verbe: { titre: string, teinte: string }): string {
  return DESSINS_HAUT[verbe.titre] ? verbe.titre : DESSINS_HAUT[verbe.teinte] ? verbe.teinte : 'feuille'
}

/** L'icone de la barre du haut ; une cle inconnue prend la feuille. */
export function IconeHaut({ cle, classe = '' }: { cle: string, classe?: string }) {
  const { jeu } = useApparence(), image = jeu === 'or' ? undefined : OBJETS_DOCK[DESSINS_HAUT[cle] ? cle : 'feuille']
  if (image) return <Objet nom={image} classe={`rig-dessin-barre rig-dessin-haut ${classe}`.trim()} />
  return (
    <svg className={`rig-dessin-barre rig-dessin-haut ${classe}`.trim()} data-dessin={DESSINS_HAUT[cle] ? cle : 'feuille'}
         viewBox="0 0 20 20" fill="none" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
      {DESSINS_HAUT[cle] ?? DESSINS_HAUT.feuille}
    </svg>
  )
}

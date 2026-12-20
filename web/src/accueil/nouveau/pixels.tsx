// LES ICONES PIXEL DE LA BARRE DU BAS (/draft conv-3004, « 06 · Pixel chic », 20/12/2026) : une geometrie retro et
// franche, propre au dock ; le menu de gauche et les volets gardent les traits de IconeMenu.
//
// Chaque icone est une grille de 12 x 12 cases : « # » le corps, a la couleur du metier (currentColor), « o » l'or,
// « . » le vide. Les boutons sont reperes par leur cle dans le dock : le titre de l'operation, ou le domaine quand il
// tient en un seul bouton (« compta »). pixels.test.tsx relit Pont/MenuAccueil.cs : un bouton sans grille le fait echouer.
//
// Une case vide separe l'or du corps : sur la pastille saumon du registre, l'or touchant le corps s'y fondait (capture du
// 20/12/2026). Seule la bouee garde ses quartiers jointifs, c'est son dessin.

export const COTE_PIXELS = 12

export const PIXELS: Readonly<Record<string, readonly string[]>> = {
  // Le presse-papier : la pince en or, la coche evidee.
  'Formalités': [
    '....oooo....',
    '.##.oooo.##.',
    '.##......##.',
    '.##########.',
    '.#######.##.',
    '.######..##.',
    '.##.##..###.',
    '.##....####.',
    '.###..#####.',
    '.##########.',
    '.##########.',
    '............',
  ],
  // La chemise : l'onglet en or, l'etiquette evidee.
  'Dossiers RCS': [
    '............',
    '.oooo.......',
    '.oooooooooo.',
    '............',
    '.##########.',
    '.##########.',
    '.###....###.',
    '.##########.',
    '.##########.',
    '.##########.',
    '............',
    '............',
  ],
  // Les comptes annuels : trois barres qui montent, les axes en or.
  'DCA': [
    '............',
    '.o.......##.',
    '.o.......##.',
    '.o....##.##.',
    '.o....##.##.',
    '.o.##.##.##.',
    '.o.##.##.##.',
    '.o.##.##.##.',
    '.o.##.##.##.',
    '.o..........',
    '.oooooooooo.',
    '............',
  ],
  // Les beneficiaires effectifs : la societe et ses liens en or, ses deux porteurs.
  'DBE': [
    '............',
    '....oooo....',
    '....oooo....',
    '....oooo....',
    '.....oo.....',
    '.oooooooooo.',
    '.o........o.',
    '............',
    '####....####',
    '####....####',
    '####....####',
    '............',
  ],
  // Le depot des actes : la feuille au coin plie, celle d'avant en filet d'or.
  'DAS': [
    '............',
    '...oooooooo.',
    '...o......o.',
    '..........o.',
    '.######...o.',
    '.#######..o.',
    '.########.o.',
    '.#......#.o.',
    '.########...',
    '.#......#...',
    '.########...',
    '............',
  ],
  // L'oeil qui surveille : la pupille en or.
  'Surveillances': [
    '............',
    '............',
    '....####....',
    '..########..',
    '.###....###.',
    '###..oo..###',
    '###..oo..###',
    '.###....###.',
    '..########..',
    '....####....',
    '............',
    '............',
  ],
  // La balance : le fleau en or.
  'Affaires': [
    '............',
    '.....oo.....',
    '.oooooooooo.',
    '............',
    '.#...##...#.',
    '#.#..##..#.#',
    '###..##..###',
    '.....##.....',
    '.....##.....',
    '.....##.....',
    '...######...',
    '............',
  ],
  // Le calendrier des audiences : les anneaux et l'en-tete en or, les jours evides.
  'Audiences': [
    '............',
    '...o....o...',
    '.oooooooooo.',
    '.oooooooooo.',
    '............',
    '.##########.',
    '.#..#..#..#.',
    '.##########.',
    '.#..#..#..#.',
    '.##########.',
    '............',
    '............',
  ],
  // Le marteau du juge : la tete en or, le manche, le socle.
  'Décisions': [
    '......o.....',
    '.....ooo....',
    '....ooooo...',
    '.....ooooo..',
    '......ooooo.',
    '.....#.ooo..',
    '....##..o...',
    '...##.......',
    '..##........',
    '.##...######',
    '.#....######',
    '............',
  ],
  // La bouee : quatre quartiers d'or.
  'Procédures collectives': [
    '............',
    '....####....',
    '..oo####oo..',
    '.ooo####ooo.',
    '.###o..o###.',
    '.###....###.',
    '.###....###.',
    '.###o..o###.',
    '.ooo####ooo.',
    '..oo####oo..',
    '....####....',
    '............',
  ],
  // Le billet : la piece d'or au milieu.
  'Injonctions de payer': [
    '............',
    '............',
    '############',
    '#.########.#',
    '####....####',
    '###..oo..###',
    '###..oo..###',
    '####....####',
    '#.########.#',
    '############',
    '............',
    '............',
  ],
  // Le pouls : la derniere mesure en or.
  'Suivis': [
    '............',
    '....#.......',
    '...###......',
    '...#.#......',
    '...#.#......',
    '..##.#......',
    '###..#...ooo',
    '.....#..#...',
    '.....##.#...',
    '......###...',
    '.......#....',
    '............',
  ],
  // La comptabilite (un bouton pour tout le domaine) : la calculatrice et son ecran d'or.
  'compta': [
    '............',
    '..########..',
    '..#......#..',
    '..#.oooo.#..',
    '..#.oooo.#..',
    '..#......#..',
    '..########..',
    '..#..##..#..',
    '..########..',
    '..#..##..#..',
    '..########..',
    '............',
  ],
  // Un bouton inconnu : la feuille au coin coupe, une ligne d'or.
  'feuille': [
    '............',
    '..#####.....',
    '..######....',
    '..#######...',
    '..########..',
    '..#......#..',
    '..#.oooo.#..',
    '..#......#..',
    '..########..',
    '..########..',
    '..########..',
    '............',
  ],
}

/** Le trace des cases d'une encre : une bande par suite de cases voisines sur une ligne. */
export function tracePixels(grille: readonly string[], encre: string): string {
  let d = ''
  grille.forEach((ligne, y) => {
    for (const suite of ligne.matchAll(new RegExp(`\\${encre}+`, 'g'))) d += `M${suite.index} ${y}h${suite[0].length}v1h-${suite[0].length}z`
  })
  return d
}

/** L'icone pixel d'un bouton du dock ; un bouton sans grille prend la feuille. */
export function IconePixel({ cle, classe }: { cle: string, classe?: string }) {
  const grille = PIXELS[cle] ?? PIXELS.feuille!
  return (
    <svg className={classe} viewBox={`0 0 ${COTE_PIXELS} ${COTE_PIXELS}`} shapeRendering="crispEdges"
         aria-hidden="true" focusable="false">
      <path fill="currentColor" d={tracePixels(grille, '#')} />
      <path className="na-pixels__or" d={tracePixels(grille, 'o')} />
    </svg>
  )
}

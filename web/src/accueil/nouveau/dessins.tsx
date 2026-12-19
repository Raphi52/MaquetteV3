// LA GRAVURE DE CHAQUE WIDGET (/draft conv-2894, 19/12/2026, proposition 1 « Gravure et ressort ») : un dessin au trait,
// fin et pale, que le coin du bas a droite du widget coupe. Il se pose sous le contenu, dans l'or du theme
// (--na-metal-1), et grandit avec le widget (rig-nouvel-accueil.css, .na-w__dessin).
//
// Meme parti que IconeMenu : un SVG trace en `currentColor`, des constantes de ce fichier, jamais une donnee saisie.
// Cadre de 120 x 120 ; ce qui depasse x = 106 ou y = 103 est coupe par le bord, le sujet tient dans le reste.
// Widgets.test.tsx refuse un widget de contenus.tsx sans sa gravure.

const GRAVURES: Readonly<Record<string, string>> = {
  // La balance de la justice.
  audiences: `<circle cx='60' cy='17' r='4'/><path d='M60 21v79'/><path d='M22 37Q60 28 98 37'/><path d='M30 37 16 70M30 37l14 33'/><path d='M11 70a19 8 0 0 0 38 0z'/><path d='M90 37 76 63M90 37l14 26'/><path d='M71 63a19 8 0 0 0 38 0z'/><path d='M40 106h40'/><path d='M47 106c0-8 5-12 13-12s13 4 13 12'/><path d='M54 52h12M55 64h10'/>`,
  // Le reveil a deux cloches.
  delais: `<circle cx='58' cy='64' r='33'/><circle cx='58' cy='64' r='27' stroke-dasharray='1.5 6.5'/><path d='M58 64V47M58 64l12 8'/><circle cx='58' cy='64' r='2.5'/><path d='M27 39a15 15 0 0 1 21-18z'/><path d='M89 39a15 15 0 0 0-21-18z'/><path d='M58 31v-7M51 24h14'/><path d='M36 92l-8 11M80 92l8 11'/>`,
  // La planchette cochee et son crayon.
  taches: `<rect x='24' y='22' width='62' height='84' rx='6'/><rect x='43' y='14' width='24' height='13' rx='3'/><path d='M35 47l5 5 9-10M35 67l5 5 9-10'/><rect x='35' y='83' width='11' height='11' rx='2'/><path d='M58 49h20M58 69h20M58 89h13'/><path d='M101 44l10 10-31 31-14 4 4-14z'/><path d='M95 50l10 10'/>`,
  // L'encrier et sa plume.
  note: `<path d='M32 84h42l-5 24H37z'/><path d='M43 84v-9h20v9'/><path d='M55 78C61 54 80 30 109 13C103 38 88 60 64 74z'/><path d='M53 83 103 21'/><path d='M71 60l-7-5M80 49l-7-6M89 38l-6-6M73 64l9 1M83 54l9 0M92 43l8-1'/>`,
  // L'ordonnance signee et son sceau.
  ordonnances: `<path d='M24 14h52l16 16v70H24z'/><path d='M76 14v16h16'/><path d='M34 32h30M34 42h46M34 52h46M34 62h38'/><path d='M34 80c5-9 9-12 10-8s-4 9 0 9 7-11 11-11-2 9 2 9 5-3 8-5'/><path d='M34 90h28'/><circle cx='82' cy='84' r='11'/><circle cx='82' cy='84' r='6.5' stroke-dasharray='1.5 3.5'/><path d='M75 93l-6 15 6-3 4 5 3-13M89 93l6 15-6-3-4 5-3-13'/>`,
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

/** Les widgets qui ont leur gravure. */
export const GRAVES = Object.keys(GRAVURES)

/** La gravure d'un widget, sous son contenu ; rien pour un widget qui n'en a pas. */
export function Gravure({ id }: { id: string }) {
  const trait = GRAVURES[id]
  return trait ? <svg className="na-w__dessin" viewBox="0 0 120 120" aria-hidden="true" dangerouslySetInnerHTML={{ __html: trait }} /> : null
}

// LES OBJETS DE L'ACCUEIL (/draft conv-3057, 21/12/2026) : un par carte dans son coin, un par bouton de la barre du bas
// (illustrationsDock.tsx). Des images de wwwroot/objets/<jeu>/ : l'agent choisit son jeu (jeux.ts, conv-3066), teinte.ts le
// repeint aux couleurs du thème. Pour en ajouter une : web/outils/decouper-objets.py, qui donne aussi la consigne de
// dessin des objets d'or. dessins.test.tsx refuse un objet sans son image, et une image que personne ne montre.
// Les dates des délais et des ordonnances reprennent un motif dans la liste, aux couleurs du thème.

import { useEffect, useState, type ReactElement } from 'react'
import { useApparence } from './apparence'
import { imageDe, jeuDe } from './jeux'
import { objetPeint, peindreObjet } from './teinte'

/** Un objet du jeu choisi, aux couleurs du thème ; la popup montre ceux des autres jeux (`jeu`). Il est décoratif : le
 *  nom de la carte ou du bouton est écrit à côté. Caché le temps d'être peint : l'or passerait sinon à l'écran. Au changement
 *  de thème ou de jeu, l'ancien reste jusqu'au nouveau. */
export function Objet({ nom, classe, jeu }: { nom: string, classe: string, jeu?: string }) {
  const montre = useImage(nom, jeu), { jeu: affiche } = useApparence()
  return <img className={classe} src={montre ?? imageDe(nom, jeuDe(jeu ?? affiche))} style={montre ? undefined : { visibility: 'hidden' }} alt="" draggable={false} />
}

/** L'image peinte d'un objet, prete a montrer ; pas encore peinte, rien. */
export function useImage(nom: string, impose?: string): string | undefined {
  const { theme, nuit, jeu: affiche } = useApparence(), jeu = impose ?? affiche
  const [montre, montrer] = useState(() => objetPeint(nom, theme, jeu, nuit))
  useEffect(() => {
    let perime = false
    void peindreObjet(nom, theme, jeu, nuit).then((url) => { if (!perime) montrer(url) })
    return () => { perime = true }
  }, [nom, theme, jeu, nuit])
  return montre
}

/** La plume du stylo qui signe un acte. L'origine est au bout de la pointe. */
const plume = (
  <g strokeLinejoin="round">
    <path d="M0 0L-9-18L-6-28H6L9-18Z" fill="var(--na-metal-3)" stroke="var(--na-encre)" strokeWidth="1.25" />
    <path d="M-8-18L-5-27H0L-1-4Z" fill="var(--na-metal-2)" />
    <path d="M6-26L8-18L2-6Z" fill="var(--na-metal-1)" />
    <path d="M0-13V0M-6-21Q0-17 6-21" fill="none" stroke="var(--na-encre)" />
    <circle cy="-14" r="2" fill="var(--na-encre)" />
  </g>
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

/** L'objet d'une carte et le feuillet de ses lignes. */
function objet(nom: string, feuillet?: ReactElement) {
  return { feuillet, dessin: <Objet nom={nom} classe="na-w__dessin" /> }
}

export const DESSINS: Readonly<Record<string, ReturnType<typeof objet>>> = {
  taches: objet('taches'),
  delais: objet('delais', calendrier),
  audiences: objet('audiences'),
  ordonnances: objet('ordonnances', acte),
  collegues: objet('collegues'),
  arrivees: objet('arrivees'),
  actualites: objet('actualites'),
  note: objet('note'),
  performance: objet('performance'),
  favoris: objet('favoris'),
  equipe: objet('equipe'),
  // La cloche des convocations : les dix-huit jeux l'ont, et aucune autre carte ne la montre.
  alertes: objet('convocation'),
}

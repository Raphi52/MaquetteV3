// LE BANDEAU D'UNE SAISIE REVENUE : ce qu'elle dit, et « Repartir à vide » (plan-faba250a). Le cadre des ecrans (Procedure.tsx), le Fil, la
// tache, les fenetres posees sur une affaire et « Signaler un défaut » montrent le meme.

import { createContext, useContext, useSyncExternalStore } from 'react'
import { SaisieCourante } from '../brouillons'

export function Reprise({ texte, repartir, className = '' }: { texte: string | null | undefined, repartir: () => void, className?: string }) {
  if (!texte) return null
  return (
    <span className={'rig-proc__reprise ' + className} role="status">
      {texte}
      <button type="button" onClick={repartir}>Repartir à vide</button>
    </span>
  )
}

/** Pour ce qui se commence hors d'un ecran d'onglet : la page (Application.tsx) dit comment en repartir a vide. */
export const RepartirAVide = createContext<(() => void) | null>(null)

const rien = () => () => {}

/** Le bandeau de la saisie qui porte ce composant ; rien hors de la page. */
export function RepriseDeLaSaisie() {
  const saisie = useContext(SaisieCourante)
  const repartir = useContext(RepartirAVide)
  const texte = useSyncExternalStore(saisie?.abonner ?? rien, () => saisie?.avis() ?? null)
  return repartir && <Reprise texte={texte} repartir={repartir} className="rig-reprise--dans" />
}

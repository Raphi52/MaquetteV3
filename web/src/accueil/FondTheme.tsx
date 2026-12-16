// LE FOND DE L'ACCUEIL, UN PAR THEME (conv-2630) : une toile derriere les cartes du nouvel accueil, qui ne se clique
// pas. Le dessin (fond/scene.ts et three.js) arrive apres l'accueil ; tant qu'il n'est pas la, et pour de bon sans
// WebGL, on voit la couleur unie du theme (--rig-fond), comme avant. Un ecran ouvert couvre l'accueil sans le demonter :
// `visible` devient faux, la toile se cache (elle depasserait au-dessus de l'ecran) et ne dessine plus.

import { useEffect, useRef, useState } from 'react'
import type { FondAnime } from './fond/scene'

const sansWebGL = () => typeof WebGL2RenderingContext === 'undefined'

export function FondTheme({ theme, visible }: { theme: string, visible: boolean }) {
  const toile = useRef<HTMLCanvasElement>(null)
  const [fond, retenir] = useState<FondAnime | null>(null)

  useEffect(() => {
    if (sansWebGL()) return
    let parti = false, dessine: FondAnime | null = null
    void import('./fond/scene').then(({ creerFond }) => {
      if (parti || !toile.current) return
      dessine = creerFond(toile.current, theme, window.matchMedia('(prefers-reduced-motion: reduce)').matches)
      retenir(dessine)
    }).catch((erreur: unknown) => console.error('[accueil] fond du theme non dessine', erreur))
    return () => {
      parti = true
      dessine?.detruire()
      retenir(null)
    }
  }, [theme])
  useEffect(() => { fond?.animer(visible) }, [fond, visible])

  return <canvas ref={toile} className={'rig-fond-theme ' + (fond && visible ? 'rig-fond-theme--pret' : '')} aria-hidden="true" />
}

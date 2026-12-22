// LE FOND DE L'ACCUEIL, UN PAR THEME (conv-2630) : une toile derriere les widgets du nouvel accueil, qui ne se clique
// pas. Le dessin (fond/scene.ts et three.js) arrive apres l'accueil ; tant qu'il n'est pas la, et pour de bon sans
// WebGL, on voit la couleur unie du theme (--rig-fond), comme avant. Un ecran ouvert couvre l'accueil sans le demonter :
// `visible` devient faux, la toile se cache (elle depasserait au-dessus de l'ecran) et ne dessine plus.
// `fige` : une seule image, pour un ecran de travail qui garde le fond de l'accueil derriere ses panneaux (Modèles de courriers).

import { useEffect, useRef, useState } from 'react'
import type { FondAnime } from './fond/scene'

const sansWebGL = () => typeof WebGL2RenderingContext === 'undefined'

export function FondTheme({ theme, visible, fige = false }: { theme: string, visible: boolean, fige?: boolean }) {
  const toile = useRef<HTMLCanvasElement>(null)
  const [fond, retenir] = useState<FondAnime | null>(null)

  useEffect(() => {
    if (sansWebGL()) return
    let parti = false, dessine: FondAnime | null = null
    void import('./fond/scene').then(async ({ creerFond }) => {
      if (parti || !toile.current) return
      const cree = await creerFond(toile.current, theme)
      // Le theme a change pendant que la peinture se chargeait.
      if (parti) { cree.detruire(); return }
      dessine = cree
      retenir(cree)
    }).catch((erreur: unknown) => console.error('[accueil] fond du theme non dessine', erreur))
    return () => {
      parti = true
      dessine?.detruire()
      retenir(null)
    }
  }, [theme])
  useEffect(() => { fond?.animer(visible && !fige) }, [fond, visible, fige])

  return <canvas ref={toile} className={'rig-fond-theme ' + (fond && visible ? 'rig-fond-theme--pret' : '')} aria-hidden="true" />
}

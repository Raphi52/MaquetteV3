// LA BARRE DU BAS de « Modèles de courriers » : les dix familles (familles.ts), comme les opérations dans la barre de l'accueil.
//
//   survol, ou Tab           ouvre le volet de la famille : ses modèles, les plus envoyés d'abord
//   clic                     le garde ouvert ; un second clic, Échap ou un clic ailleurs le ferme
//   flèche haut, puis bas    entre dans la liste, et la parcourt
//   clic sur un modèle       pose la lettre et ferme le volet

import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'
import { Objet } from '../../accueil/nouveau/dessins'
import { FAMILLES, parFamille, rangFamille } from './familles'
import { ListeModeles, parcourir, type ModeleResume } from './Cartes'

/** Le temps d'arrêt qui ouvre une famille, qui passe à la suivante volet ouvert, et celui qui le referme (accueil/nouveau/Dock.tsx). */
const OUVRIR = 90, CHANGER = 60, FERMER = 280

export function BarreFamilles({ modeles, courant, choisir }: { modeles: readonly ModeleResume[], courant: ModeleResume | undefined, choisir: (code: string) => void }) {
  const familles = useMemo(() => parFamille(modeles), [modeles]), allumee = courant ? rangFamille(courant) : -1
  const [volet, poser] = useState<{ rang: number, garde: boolean } | null>(null)
  const barre = useRef<HTMLElement>(null), panneau = useRef<HTMLDivElement>(null)
  const attente = useRef(0), prochaine = useRef(-1), souris = useRef({ x: 0, y: 0 })
  /** La famille qu'on vient de fermer d'un clic ne se rouvre pas sous la souris immobile. */
  const muette = useRef(-1)

  const renoncer = useCallback(() => { window.clearTimeout(attente.current); prochaine.current = -1 }, [])
  const attendre = (ms: number, f: () => void, rang = -1) => { renoncer(); prochaine.current = rang; attente.current = window.setTimeout(() => { prochaine.current = -1; f() }, ms) }
  const fermer = useCallback(() => { renoncer(); poser(null) }, [renoncer])
  useEffect(() => renoncer, [renoncer])

  // Gardé ouvert, le volet se ferme au premier clic ailleurs.
  const garde = volet?.garde === true
  useEffect(() => {
    if (!garde) return
    const ailleurs = (e: Event) => { if (!(e.target instanceof Node && barre.current?.contains(e.target))) fermer() }
    document.addEventListener('pointerdown', ailleurs)
    return () => document.removeEventListener('pointerdown', ailleurs)
  }, [garde, fermer])

  // Le volet au-dessus de sa famille, sans sortir de la barre.
  useLayoutEffect(() => {
    const p = panneau.current, b = volet && barre.current?.querySelectorAll<HTMLElement>('.rig-mc-famille')[volet.rang]
    if (!p || !b || !barre.current) return
    const place = barre.current.getBoundingClientRect(), bouton = b.getBoundingClientRect(), centre = bouton.left + bouton.width / 2 - place.left
    const gauche = Math.max(0, Math.min(centre - p.offsetWidth / 2, place.width - p.offsetWidth))
    p.style.left = `${gauche}px`
    p.style.setProperty('--mc-bec', `${centre - gauche}px`)
  }, [volet])

  const suivre = (e: PointerEvent) => {
    const rang = Number((e.target as Element).closest<HTMLElement>('.rig-mc-famille')?.dataset.rang ?? -1)
    const dx = e.clientX - souris.current.x, dy = e.clientY - souris.current.y
    souris.current = { x: e.clientX, y: e.clientY }
    if (garde) return
    if (rang < 0 || rang === volet?.rang || rang === muette.current) return renoncer()
    muette.current = -1
    // La souris monte vers le volet : elle frôle d'autres familles sans les ouvrir.
    if (volet && dy < 0 && -dy > Math.abs(dx) * .8) return renoncer()
    if (rang !== prochaine.current) attendre(volet ? CHANGER : OUVRIR, () => poser({ rang, garde: false }), rang)
  }
  const cliquer = (rang: number) => {
    renoncer()
    if (garde && volet?.rang === rang) { muette.current = rang; poser(null) }
    else poser({ rang, garde: true })
  }
  const touche = (e: KeyboardEvent<HTMLElement>) => {
    if (e.key === 'Escape' && volet) {
      // Échap ne ferme que le volet, pas l'onglet (plan/clavier.ts).
      e.preventDefault()
      barre.current?.querySelectorAll<HTMLElement>('.rig-mc-famille')[volet.rang]?.focus()
      fermer()
    }
    parcourir(e, panneau.current)
  }

  const ouverte = volet && familles[volet.rang]
  return (
    <nav ref={barre} className="rig-mc-barre" aria-label="Familles de modèles" onKeyDown={touche}
         onPointerEnter={renoncer} onPointerLeave={() => { muette.current = -1; if (garde) renoncer(); else attendre(FERMER, fermer) }}
         onBlur={(e) => { if (!garde && e.relatedTarget && !e.currentTarget.contains(e.relatedTarget)) fermer() }}>
      {volet && ouverte && (
        <div ref={panneau} key={volet.rang} className="rig-mc-volet rig-panneau" role="group" aria-label={FAMILLES[volet.rang]!.nom}>
          <h3>{FAMILLES[volet.rang]!.nom} <i>{ouverte.length}</i></h3>
          <div className="rig-mc-defile">
            <ListeModeles modeles={ouverte} nom={`Modèles : ${FAMILLES[volet.rang]!.nom}`} courant={courant?.code} barres choisir={(code) => { fermer(); choisir(code) }} />
          </div>
        </div>
      )}
      <div className="rig-mc-dock rig-panneau" onPointerMove={suivre}>
        {FAMILLES.map((f, i) => (
          <button key={f.cle} type="button" data-rang={i} aria-expanded={volet?.rang === i} aria-current={i === allumee}
                  className={'rig-mc-famille' + (volet?.rang === i ? ' rig-mc-famille--visee' : '')} disabled={familles[i]!.length === 0}
                  onClick={() => cliquer(i)} onFocus={(e) => { if (!volet?.garde && e.currentTarget.matches(':focus-visible')) poser({ rang: i, garde: false }) }}>
            <Objet nom={f.objet} classe="rig-mc-objet" />
            <em>{familles[i]!.length}</em>
            <span>{f.nom}</span>
          </button>
        ))}
      </div>
    </nav>
  )
}

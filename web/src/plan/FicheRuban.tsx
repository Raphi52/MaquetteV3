// LA FICHE SOMMAIRE A DROITE DU RUBAN (Ruban.tsx) : les champs d'identite que RIG v2 affiche au-dessus du treeview (PROC_VDOSSIER), en
// puces ; chaque champ VIDE a disparu avant d'arriver ici, libelle compris.
//
// ELLE N'ETIRE JAMAIS LE RUBAN (24/12/2026, conv-3132). Un dossier RCS a trois lignes de puces, une instance quatre ; une procedure
// collective en avait dix, et le ruban prenait 250 px, vide sous les icones. Quatre lignes au plus ; au-dela, trois, et le reste sous
// « Fiche +8 », la regle des groupes du ruban : rien ne disparait.

import { useLayoutEffect, useRef, useState } from 'react'
import { Deroulant } from './Ruban'
import type { ChampSommaireVue, GestePlan, SommaireVue } from './types'

const LIGNES = 4
/** L'ecart entre deux lignes de puces (.rig-vged__puces, gap). */
const ECART = 4

/** Combien de puces montrer, selon le haut de chacune : toutes si elles tiennent en quatre lignes (hauteur null), sinon trois lignes, et
 *  la hauteur ou elles s'arretent. Dans une ligne, deux polices decalent les hauts d'un pixel : une ligne commence quand on descend de 8. */
export function placeDeLaFiche(hauts: number[]): { montrees: number, hauteur: number | null } {
  const debuts: number[] = []
  hauts.forEach((haut, i) => { if (i === 0 || haut > hauts[debuts.at(-1)!]! + 8) debuts.push(i) })
  if (debuts.length <= LIGNES) return { montrees: hauts.length, hauteur: null }
  const premiere = debuts[LIGNES - 1]!
  return { montrees: premiere, hauteur: hauts[premiere]! - hauts[0]! - ECART }
}

function Puce({ champ: c, rangee = false, plan, copier }: { champ: ChampSommaireVue, rangee?: boolean, plan: GestePlan, copier: (texte: string, quoi: string) => void }) {
  const contenu = <>
    <span className="rig-vged__puce-libelle">{c.libelle}</span>{' '}
    <span className={'rig-vged__puce-valeur' + (c.mono ? ' rig-vged__puce-valeur--mono' : '')}>{c.valeur}</span>
  </>
  const { ouvre } = c
  const classe = (genre = '') => 'rig-vged__puce' + genre + (rangee ? ' rig-vged__puce--rangee' : '')
  if (ouvre) return <button type="button" className={classe(' rig-vged__puce--lien')} title={`Ouvrir le dossier ${ouvre}`} onClick={() => plan('ouvrirNumero', ouvre)}>{contenu}</button>
  if (c.libelle === 'SIREN' && /\d/.test(c.valeur))
    return <button type="button" className={classe(' rig-vged__puce--copie')} title="Copier le SIREN" onClick={() => copier(c.valeur, 'SIREN')}>{contenu}</button>
  return <span className={classe()} title={c.libelle + ' ' + c.valeur}>{contenu}</span>
}

export function FicheRuban({ sommaire: { champs, mention }, avisCopie, plan, copier }: {
  sommaire: SommaireVue, avisCopie: string | null, plan: GestePlan, copier: (texte: string, quoi: string) => void
}) {
  const cadre = useRef<HTMLDivElement>(null)
  const [place, poserPlace] = useState<ReturnType<typeof placeDeLaFiche>>({ montrees: champs.length, hauteur: null })
  // Avant l'affichage, puis a chaque changement de largeur. Les puces rangees gardent leur place, invisibles : ranger ne deplace rien de
  // ce qui se mesure, donc aucune boucle. La mention et l'avis de copie, qui changent d'endroit, ne sont pas mesures.
  useLayoutEffect(() => {
    const c = cadre.current
    if (!c) return
    const lire = () => {
      const lue = placeDeLaFiche([...c.querySelectorAll<HTMLElement>(':scope > .rig-vged__puce')].map((p) => p.offsetTop))
      poserPlace((avant) => avant.montrees === lue.montrees && avant.hauteur === lue.hauteur ? avant : lue)
    }
    lire()
    if (typeof ResizeObserver === 'undefined') return
    const observateur = new ResizeObserver(lire)
    observateur.observe(c)
    return () => observateur.disconnect()
  }, [champs])
  const { hauteur } = place
  const montrees = hauteur === null ? champs.length : place.montrees
  const reste = champs.slice(montrees)
  const avis = <>
    {mention.length > 0 && <span className="rig-vged__mention">{mention}</span>}
    {avisCopie && <span className="rig-vged__copie" role="status">{avisCopie}</span>}
  </>
  return (
    <div className="rig-ruban__fiche">
      <div ref={cadre} className={'rig-vged__puces' + (reste.length > 0 ? ' rig-vged__puces--bornees' : '')} aria-label="Fiche sommaire"
           style={reste.length > 0 ? { height: hauteur! } : undefined}>
        {champs.map((c, i) => <Puce key={i} champ={c} rangee={i >= montrees} plan={plan} copier={copier} />)}
        {reste.length === 0 && avis}
      </div>
      {reste.length > 0 && (
        <div className="rig-ruban__pied">
          {avis}
          <Deroulant nom="Fiche" nombre={reste.length} quoi="champ" detail={reste.map((c) => c.libelle).join(' · ')} aDroite>
            {(fermer) => (
              <div className="rig-ruban__menu rig-ruban__menu--fiche" onClick={(e) => { if ((e.target as Element).closest('button')) fermer() }}>
                {reste.map((c, i) => <Puce key={i} champ={c} plan={plan} copier={copier} />)}
              </div>
            )}
          </Deroulant>
        </div>
      )}
    </div>
  )
}

// L'extrait Kbis d'un VRAI dossier, sur autant de feuilles A4 qu'il en faut (plan-000b8029, lot 9, 17/12/2026).
// Source : wwwroot/kbis/KbisFromXMLPreformatPDF - xsd 0.35 - xsl 1.24.xsl. En-tete et pied sont repetes sur chaque page ; la
// zone d'en-tete fait 2,8 cm sur la premiere, 3,5 cm sur les suivantes ; un titre de rubrique garde la ligne qui le suit.
// Les rubriques et leurs lignes arrivent du serveur (FeuilleNationaleKbis.cs) : rien n'est calcule ici que la coupe des pages.
//
// Chaque feuille est composee a la taille A4 (794 px = 21 cm) puis reduite a sa colonne par le viewBox du svg. fix-ok: mesurer a
// la largeur de la colonne ferait dependre les retours a la ligne, donc « N page(s) », de la fenetre de chacun.

import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { EnTeteNationalVue, LigneKbisVue, VueKbis } from './ApercuKbis'

const LARGEUR = 794
const CM = LARGEUR / 21
const HAUTEUR = Math.round(29.7 * CM)
const ENTETE_SUIVANTES = 3.5 * CM

/** Une ligne de la feuille : sa hauteur, et si elle doit garder la suivante sur sa page. */
export interface Bloc {
  hauteur: number
  garde: boolean
}

/** Coupe les blocs en pages : le premier bloc de chacune. Un bloc plus haut que la page l'occupe seul, la feuille s'allonge. */
export function repartir(blocs: Bloc[], premiere: number, suivantes: number): number[] {
  const debuts = [0]
  let reste = premiere
  for (let i = 0; i < blocs.length;) {
    let fin = i
    while (fin < blocs.length - 1 && blocs[fin]!.garde) fin++
    const hauteur = blocs.slice(i, fin + 1).reduce((h, b) => h + b.hauteur, 0)
    if (hauteur > reste && i > debuts[debuts.length - 1]!) {
      debuts.push(i)
      reste = suivantes
    }
    reste -= hauteur
    i = fin + 1
  }
  return debuts
}

/** Les lignes de l'extrait a la suite, chaque rubrique precedee de son titre. */
type Rangee = { section: string } | LigneKbisVue
const rangees = (vue: VueKbis): Rangee[] => vue.sections.flatMap((s) => [{ section: s.titre }, ...s.lignes])

/** Un titre de rubrique, et la qualite d'un dirigeant (en gras, sans valeur), ne finissent pas une page. */
const garde = (r: Rangee) => 'section' in r || (r.genre === 'seul' && !!r.gras)

function Ligne({ r }: { r: Rangee }) {
  if ('section' in r) return <tr><td colSpan={2} className="rig-kbis__section">{r.section}</td></tr>
  const libelle = r.gras ? 'rig-kbis__gras' : undefined
  const retrait = r.retrait ? ' rig-kbis__retrait' : ''
  switch (r.genre) {
    case 'filet': return <tr className="rig-kbis__filet"><td colSpan={2}></td></tr>
    case 'saut': return <tr className="rig-kbis__saut"><td colSpan={2}></td></tr>
    case 'seul': return <tr className="rig-kbis__ligne"><td colSpan={2} className={'rig-kbis__ligne-titre' + retrait + (r.gras ? ' rig-kbis__gras' : '')}>{r.libelle}</td></tr>
    default: return (
      <tr className="rig-kbis__ligne">
        <td className={'rig-kbis__ligne-titre' + retrait}>{r.titre}</td>
        <td className={libelle}>{r.libelle}</td>
      </tr>
    )
  }
}

function Page({ vue, n, lignes, page, pages }: { vue: VueKbis, n: EnTeteNationalVue, lignes: Rangee[], page: number, pages: number }) {
  return (
    <div className={'rig-kbis rig-kbis--page' + (page > 1 ? ' rig-kbis--suite' : '')}>
      <div className="rig-kbis__entete">
        <div className="rig-kbis__greffe-libelle">{vue.greffeLibelle}</div>
        {vue.greffeAdresse.length > 0 && <div>{vue.greffeAdresse}</div>}
        <div className="rig-kbis__gestion">N° de gestion {vue.gestion}</div>
      </div>
      {page === 1 && (
        <div className="rig-kbis__intitule">
          {n.kbis && <div className="rig-kbis__kbis">Extrait Kbis</div>}
          <div className="rig-kbis__titre">{n.titre}</div>
          <div className="rig-kbis__fraicheur">à jour au {vue.fraicheur}</div>
        </div>
      )}
      <table className="rig-kbis__corps">
        <colgroup><col className="rig-kbis__col-titre" /><col /></colgroup>
        <tbody>{lignes.map((r, i) => <Ligne key={i} r={r} />)}</tbody>
      </table>
      {page === pages && (
        <div className="rig-kbis__bas">
          <div className="rig-kbis__signature">Le Greffier</div>
          <div>FIN DE L'EXTRAIT</div>
        </div>
      )}
      <div className="rig-kbis__pied">
        <span>{n.sigle} {vue.villeRcs} - {vue.horodatage}</span>
        <span>page {page}/{pages}</span>
      </div>
    </div>
  )
}

/** Les feuilles : le premier bloc de chacune et sa hauteur. */
interface Coupe { cle: string, debuts: number[], hauteurs: number[] }

function couper(essai: HTMLElement, cle: string, lignes: Rangee[]): Coupe {
  const boite = essai.getBoundingClientRect()
  const echelle = boite.width > 0 ? LARGEUR / boite.width : 1
  const haut = (selecteur: string) => (essai.querySelector(selecteur)?.getBoundingClientRect().height ?? 0) * echelle
  const pied = haut('.rig-kbis__pied')
  const entete = haut('.rig-kbis__entete')
  const reste = [HAUTEUR - entete - haut('.rig-kbis__intitule') - pied, HAUTEUR - Math.max(entete, ENTETE_SUIVANTES) - pied] as const
  const blocs: Bloc[] = [...essai.querySelectorAll('tr')].map((tr, i) => ({
    hauteur: tr.getBoundingClientRect().height * echelle,
    garde: garde(lignes[i]!) || i === lignes.length - 1,   // la signature ne part pas seule sur une page
  }))
  blocs.push({ hauteur: haut('.rig-kbis__bas'), garde: false })
  const debuts = repartir(blocs, ...reste)
  const hauteurs = debuts.map((d, p) => {
    const corps = blocs.slice(d, debuts[p + 1] ?? blocs.length).reduce((h, b) => h + b.hauteur, 0)
    return HAUTEUR + Math.max(0, Math.ceil(corps - (p === 0 ? reste[0] : reste[1])))
  })
  return { cle, debuts, hauteurs }
}

export function ExtraitNational({ vue, national, compter }: { vue: VueKbis, national: EnTeteNationalVue, compter: (pages: number) => void }) {
  const essai = useRef<HTMLDivElement>(null)
  const [coupe, poser] = useState<Coupe | null>(null)
  const lignes = rangees(vue)
  // L'heure du pied change a chaque rendu : elle ne deplace aucune ligne.
  const cle = JSON.stringify([vue.sections, vue.greffeLibelle, vue.greffeAdresse, national])
  const lue = coupe?.cle === cle ? coupe : null
  useLayoutEffect(() => {
    if (!lue && essai.current) poser(couper(essai.current, cle, lignes))
  })
  const pages = lue?.debuts.length ?? 0
  useEffect(() => { if (pages > 0) compter(pages) }, [pages, compter])

  if (!lue) {
    return <div className="rig-kbis-essai" ref={essai} aria-hidden="true"><Page vue={vue} n={national} lignes={lignes} page={1} pages={1} /></div>
  }
  return lue.debuts.map((debut, p) => (
    <div key={p} className="rig-apercu__feuille rig-apercu__feuille--kbis">
      <svg className="rig-kbis-feuille" viewBox={`0 0 ${LARGEUR} ${lue.hauteurs[p]}`}>
        <foreignObject width={LARGEUR} height={lue.hauteurs[p]}>
          <div className="rig-kbis-a4">
            <Page vue={vue} n={national} lignes={lignes.slice(debut, lue.debuts[p + 1])} page={p + 1} pages={pages} />
          </div>
        </foreignObject>
      </svg>
    </div>
  ))
}

// L'APERCU DU VRAI DOCUMENT, en page entiere (plan-5f5dda2c lot 5 ; /draft conv-2693, Raphael Vilain : « quand on clique sur un
// document ça met son aperçu complet »). Le document lu de la vue Enveloppes montre son document PRODUIT quand la base en a un : le C#
// le lit par la ligne (LigneEdition.idEdition, la demande d'edition DMNED_ID_DMNED) et le rend en pages (EcranGenere.ApercuEdition,
// Pont/ApercuEditionPlan.cs) -- un PDF tel quel, que la visionneuse du navigateur pagine nettement ; une image ; un document Word
// converti en PDF par le Word du poste. Sinon, le MOTIF se montre a la place (pas encore produit, pas dans la GED, demonstration).
// Dans la scene, la page se pose sur la feuille 3D posee en page entiere (scene.ts, PLACE.page) ; a plat, sous la lecture.

import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { appeler } from '../../pont'
import type { DocumentFicheVue } from '../../ecrans/formes/commun'
import type { LigneEdition } from '../types'
import styles from './Apercu.css?inline'

/** Pourquoi une ligne sans demande d'edition en base (idEdition absent) n'a pas de document. */
export const SANS_DOCUMENT = {
  nouvelle: 'Nouvelle édition : elle n’existe qu’après « Envoyer », et son document qu’une fois produit par le service d’édition de RIG v2.',
  demonstration: 'Exemple de démonstration : aucun document n’est produit pour cette édition.',
} as const

const APPEL = 'EcranGenere.ApercuEdition'
const octets = (base64: string) => Uint8Array.from(atob(base64), (c) => c.charCodeAt(0))
/** Le nombre de pages d'un PDF, lu a son arbre des pages (« /Type /Pages ... /Count n », le plus grand : la racine) ; null quand il ne
 *  se lit pas (arbre dans un flux compresse). Il dit qu'il y a d'autres pages a faire defiler. */
export function pagesPdf(contenu: Uint8Array): number | null {
  const texte = new TextDecoder('latin1').decode(contenu)
  let pages: number | null = null
  for (const [dico] of texte.matchAll(/<<(?:(?!<<|>>)[\s\S]){0,600}?\/Type\s*\/Pages\b(?:(?!<<|>>)[\s\S]){0,600}?>>/g)) {
    const n = Number(/\/Count\s+(\d+)/.exec(dico)?.[1] ?? NaN)
    if (Number.isFinite(n) && n > (pages ?? 0)) pages = n
  }
  return pages
}

const DOCUMENT = <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinejoin="round" strokeLinecap="round"><path d="M6 2.8h8l4 4v14.4H6z"></path><path d="M13.6 3v4h4M9 12.5h6M9 15.5h6M9 18.5h3.5"></path></svg>

interface Lu { id: number, fiche: DocumentFicheVue }

export function Apercu({ edition, titre }: { edition: LigneEdition, titre: string }) {
  const id = edition.idEdition ?? null
  const [lu, poserLu] = useState<Lu | null>(null)
  useEffect(() => {
    if (id === null) return
    let parti = false
    appeler<DocumentFicheVue>(APPEL, id)
      .then((fiche) => { if (!parti) poserLu({ id, fiche }) })
      .catch((erreur: unknown) => {
        // Le pont prefixe le message du C# par le nom de l'appel : il ne dit rien a l'agent.
        const message = (erreur instanceof Error ? erreur.message : String(erreur)).replace(`${APPEL} : `, '')
        if (!parti) poserLu({ id, fiche: { type: '', pages: [], motif: `Le document ne se montre pas : ${message}` } })
      })
    return () => { parti = true }
  }, [id])

  const fiche = lu !== null && lu.id === id ? lu.fiche : null
  const pdf = fiche?.type === 'application/pdf' ? fiche.pages[0] ?? null : null
  const images = fiche?.type.startsWith('image/') ? fiche.pages : []
  const lecture = useMemo(() => {
    if (pdf === null) return null
    const contenu = octets(pdf)
    return { url: URL.createObjectURL(new Blob([contenu], { type: 'application/pdf' })), pages: pagesPdf(contenu) }
  }, [pdf])
  const url = lecture?.url ?? null, pages = lecture?.pages ?? images.length
  useEffect(() => () => { if (url) URL.revokeObjectURL(url) }, [url])

  // La molette fait defiler les pages du document, pas passer au document voisin (Enveloppes.tsx ecoute la molette du panneau).
  const page = useRef<HTMLDivElement>(null)
  const montre = url !== null || images.length > 0
  // Ecouter avant le premier affichage : la molette peut arriver des que la feuille est visible.
  useLayoutEffect(() => {
    const el = page.current
    if (!el || !montre) return
    const garder = (e: WheelEvent) => e.stopPropagation()
    el.addEventListener('wheel', garder)
    return () => el.removeEventListener('wheel', garder)
  }, [montre])

  const motif = id === null ? (edition.nouvelle ? SANS_DOCUMENT.nouvelle : SANS_DOCUMENT.demonstration)
    : fiche === null || montre ? null
    : fiche.motif ?? `Ce document (${fiche.type || 'format inconnu'}) n’a pas d’aperçu ici.`
  const etat = motif !== null ? 'motif' : fiche === null ? 'lecture' : 'document'
  return (
    <div className="rig-env__apercu" data-etat={etat} ref={page} aria-label={`Aperçu — ${titre}`} role={etat === 'document' ? 'document' : 'status'}>
      <style>{styles}</style>
      {etat === 'lecture' && <p className="rig-env__apercu-mot">Lecture du document…</p>}
      {motif !== null && <p className="rig-env__apercu-mot">{DOCUMENT}<span>{motif}</span></p>}
      {pages > 1 && <p className="rig-env__apercu-pages">{pages} pages · la molette les fait défiler</p>}
      {url !== null && <iframe title={`Document — ${titre}`} src={`${url}#toolbar=0&navpanes=0&view=FitH`} />}
      {url === null && fiche && images.map((p, i) => <img key={i} alt={`${titre} — page ${i + 1}`} src={`data:${fiche.type};base64,${p}`} />)}
    </div>
  )
}

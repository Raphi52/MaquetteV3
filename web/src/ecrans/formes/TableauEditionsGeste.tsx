// LE TABLEAU DES EDITIONS D'UN GESTE (lot 5 du plan-0b5d53ce, decision du chef : « montrer les editions de la demande, ouvrir le document
// produit ») : les editions qu'un geste vient de mettre dans la file (ResultatGeste.Editions, EditionsV2.DuGesteAsync) -- document,
// destinataire, file, etat -- et le document produit : un PDF s'affiche ici, un Word part a Word par le pont (RIG v2 : Document.cs:559).
// Le bouton s'appelle « Visualiser », comme l'action de RIG v2 qui l'ouvre (Demande.VisualiserFacture / AfficherFacture, RigMetier
// Demande\Demande.cs:1752-1760 ; « Visualiser le document », frmCmdDAS.Designer.cs:456) : decision du chef pour le lot 47 du plan-0b5d53ce.
// Sorti du recapitulatif de la Saisie (FormeSaisie.tsx) au lot 8 du plan-0b5d53ce (04/12/2026) pour servir aussi la File : « Intégrer
// les créances » (PROC_INTEGCREANCE) y pose les avis d'admission, que l'ecran liste ne montrait pas (mesure du controle final).

import { useEffect, useState } from 'react'
import { appeler } from '../../pont'
import type { EditionGesteVue, VueDocumentEditionVue } from './commun'

export function TableauEditionsGeste({ editions }: { editions: readonly EditionGesteVue[] }) {
  const [ouvert, poserOuvert] = useState<VueDocumentEditionVue | null>(null)
  const [pdf, poserPdf] = useState<{ url: string; titre: string } | null>(null)
  useEffect(() => () => { if (pdf) URL.revokeObjectURL(pdf.url) }, [pdf])
  const ouvrir = (e: EditionGesteVue) => void appeler<VueDocumentEditionVue>('EcranGenere.OuvrirEdition', e.idEdition).then((v) => {
    poserOuvert(v)
    const page = v?.mode === 'pdf' ? v.document?.pages[0] : undefined
    poserPdf(page && v.document
      ? { url: URL.createObjectURL(new Blob([Uint8Array.from(atob(page), (c) => c.charCodeAt(0))], { type: v.document.type })), titre: e.document }
      : null)
  })
  if (editions.length === 0) return null
  return (
    <>
      <table className="rig-eg-recap__editions" aria-label="Éditions mises dans la file">
        <thead><tr><th>Document</th><th>Destinataire</th><th>Impression</th><th>État</th><th /></tr></thead>
        <tbody>
          {editions.map((e, i) => (
            <tr key={i}>
              <td>{e.document}</td><td>{e.destinataire}</td><td>{e.file || 'immédiate'}</td><td>{e.etat}</td>
              <td>{e.produite && e.idEdition !== undefined
                ? <button type="button" className="rig-lm-outil" onClick={() => ouvrir(e)}>Visualiser</button>
                : <span className="rig-eg-note">pas encore produit</span>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {ouvert?.mode === 'erreur' || ouvert?.mode === 'word' ? <p className="rig-eg-note" role="status">{ouvert.message}</p> : null}
      {pdf && <iframe className="rig-eg-recap__document" title={`Document — ${pdf.titre}`} src={pdf.url} />}
    </>
  )
}

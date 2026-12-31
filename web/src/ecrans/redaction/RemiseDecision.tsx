// « Remettre la decision » : expedition, copie ou grosse aux destinataires coches (lot 20 du plan-30d57fd7, 31/12/2026). RIG v2 : les boutons « Expédition », « Copie »,
// « Première Grosse », « Grosse supplémentaire » de OPE_REDA_4 et OPE_REDA_5, puis le choix des destinataires au tableau des editions. Un destinataire qui a un
// coffre-fort l'y recoit. Le choix commence revient apres fermeture (useRepere).

import { useEffect, useState } from 'react'
import { useRepere } from '../../brouillons'
import { appeler } from '../../pont'

interface Destinataire { cle: string; nom: string; code: string; coffre: boolean }

const Documents: Array<[string, string, boolean]> = [
  ['expedition', 'Expédition', false], ['copie', 'Copie', false],
  ['premiere-grosse', 'Première grosse', true], ['grosse-supplementaire', 'Grosse supplémentaire', true],
]

export function RemiseDecision({ decision, signee, envoi, remettre }: {
  decision: number
  signee: boolean
  envoi: boolean
  remettre: (document: string, destinataires: string[], lettre: boolean) => Promise<boolean>
}) {
  const [document, setDocument] = useRepere(`décision ${decision} document à remettre`, '')
  const [coches, setCoches] = useRepere<string[]>(`décision ${decision} destinataires cochés`, [])
  const [lettre, setLettre] = useRepere(`décision ${decision} lettre d'envoi`, false)
  const [lus, setLus] = useState<Destinataire[] | null>(null)
  const [panne, setPanne] = useState<string | null>(null)

  useEffect(() => {
    if (document === '') return
    let perime = false
    void appeler<{ destinataires: Destinataire[]; message?: string | null }>('EcranRedaction.Destinataires', decision)
      .then((v) => { if (!perime) { setLus(v.destinataires); setPanne(v.message ?? null) } })
      .catch(() => { if (!perime) setPanne('Les destinataires n’ont pas pu être lus.') })
    return () => { perime = true }
  }, [decision, document === ''])

  function fermer() {
    setDocument('')
    setCoches([])
    setLettre(false)
  }

  // Un destinataire coche puis retire de l'affaire ne part pas en silence : seuls ceux que l'agent voit.
  const choisis = coches.filter((c) => lus?.some((d) => d.cle === c))
  const nom = Documents.find(([code]) => code === document)?.[1] ?? ''

  return (
    <div style={{ paddingTop: 'var(--rig-esp-2)' }}>
      {Documents.filter(([, , grosse]) => signee || !grosse).map(([code, libelle]) => (
        <button key={code} className={`rig-bouton${document === code ? ' rig-bouton--fort' : ''}`} aria-pressed={document === code} disabled={envoi} style={{ marginRight: 'var(--rig-esp-2)' }}
                onClick={() => setDocument(code)}>{libelle}</button>
      ))}
      {document !== '' && (
        <div role="group" aria-label={`${nom} : destinataires`} style={{ paddingTop: 'var(--rig-esp-2)' }}>
          {panne && <p className="rig-eg-note" role="note">{panne}</p>}
          {lus?.length === 0 && !panne && <p className="rig-eg-note" role="note">Aucun destinataire dans l’affaire.</p>}
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(320px, 1fr))', columnGap: 'var(--rig-esp-4)' }}>
          {lus?.map((d) => (
            <label key={d.cle} className="rig-eg-case">
              <input type="checkbox" checked={coches.includes(d.cle)}
                     onChange={(e) => setCoches(e.target.checked ? [...coches, d.cle] : coches.filter((c) => c !== d.cle))} />
              <span>{d.nom}{d.coffre ? ' — coffre-fort' : ''}</span>
            </label>
          ))}
          </div>
          <label className="rig-eg-case">
            <input type="checkbox" checked={lettre} onChange={(e) => setLettre(e.target.checked)} />
            <span>Avec la lettre d’envoi</span>
          </label>
          <div style={{ paddingTop: 'var(--rig-esp-2)' }}>
            <button className="rig-bouton rig-bouton--fort" disabled={envoi || choisis.length === 0}
                    onClick={() => void remettre(document, choisis, lettre).then((fait) => { if (fait) fermer() })}>Remettre</button>{' '}
            <button className="rig-bouton rig-bouton--plat" onClick={fermer}>Annuler</button>
          </div>
        </div>
      )}
    </div>
  )
}

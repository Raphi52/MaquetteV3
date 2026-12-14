import { useEffect, useRef, useState, type ReactNode } from 'react'
import { appeler } from '../pont'

const statuts = {
  Attente: 'En attente de prise en charge', Analyse: 'Analyse en cours', Correction: 'Correction en cours',
  Tests: 'Tests en cours', ADecider: 'Décision en attente', LivreVerifie: 'Livré et vérifié',
  Echec: 'Échec du traitement', RetourArriere: 'Retour arrière', Refuse: 'Intervention refusée',
}

interface Echange {
  suivi: string
  revision: number
  etat: keyof typeof statuts
  messages: { instant: string, source: 'Declarant' | 'Jarvitel', texte: string }[]
}

interface Props {
  recu: string | null
  saisie: boolean
  occupe: boolean
  limite: number
  fermer: () => void
  nouveau: () => void
  children: ReactNode
}

const secondaire = { fontSize: 'var(--rig-fs-dense)', color: 'var(--rig-texte-2)' }
const ligne = { display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: 'var(--rig-esp-2)' } as const
const date = new Intl.DateTimeFormat('fr-FR', { dateStyle: 'short', timeStyle: 'short' })

/** Un nouveau reçu remonte le composant : une lecture tardive du fil précédent ne peut pas le remplacer. */
export function FilJarvitel({ recu, saisie, occupe, limite, fermer, nouveau, children }: Props) {
  const [fils, setFils] = useState<Echange[]>([])
  const [choix, setChoix] = useState<string | null>(recu)
  const [lecture, setLecture] = useState(0)
  const [chargement, setChargement] = useState(true)
  const [panne, setPanne] = useState(false)
  const [envoi, setEnvoi] = useState(false)
  const [refus, setRefus] = useState(false)
  const [brouillons, setBrouillons] = useState<Record<string, string>>({})
  const historique = useRef<HTMLDivElement>(null)

  useEffect(() => {
    let ouvert = true
    void appeler<Echange[]>('FilJarvitel.MesEchanges').then(liste => {
      if (!ouvert) return
      setFils(liste)
      setPanne(false)
    }, () => { if (ouvert) setPanne(true) }).finally(() => { if (ouvert) setChargement(false) })
    return () => { ouvert = false }
  }, [lecture])

  // Ne pas prendre une liste pas encore lue pour un premier échange.
  // Conserver le reçu et les saisies lors des actualisations.
  const premiereLecture = chargement && !recu && !saisie && !fils.length && !panne
  const fil = choix === null ? (saisie ? undefined : fils[0]) : fils.find(f => f.suivi === choix)
  const indisponible = panne || (!chargement && choix && !fil)
  const texte = fil ? brouillons[fil.suivi] ?? '' : ''
  const changer = (suivi: string) => { setChoix(suivi); setRefus(false) }
  const relire = () => { if (fil) changer(fil.suivi); setChargement(true); setLecture(n => n + 1) }

  useEffect(() => {
    const liste = historique.current
    if (liste) liste.scrollTop = liste.scrollHeight
  }, [fil])

  async function completer(echange: Echange) {
    setEnvoi(true)
    try {
      const suite = await appeler<Echange>('FilJarvitel.Completer', echange.suivi, echange.revision, texte.trim())
      setFils(liste => liste.map(f => f.suivi === suite.suivi ? suite : f))
      setBrouillons(b => ({ ...b, [suite.suivi]: '' }))
      setRefus(false)
    } catch { setRefus(true) }
    finally { setEnvoi(false) }
  }

  return (
    <>
      <div style={ligne}>
        <strong style={{ fontSize: '1.2em' }}>Jarvitel</strong>
        {fil && <button className="rig-bouton" style={{ marginLeft: 'auto' }} disabled={envoi}
                        onClick={() => { changer(''); nouveau() }}>Nouveau signalement</button>}
        {(fils.length > 1 || (!fil && fils.length > 0)) && (
          <select className="rig-saisie-champ__saisie" style={{ flex: fil ? '1 1 100%' : 1, minWidth: 0, textOverflow: 'ellipsis' }}
                  title={fil?.messages[0]?.texte}
                  aria-label="Mes échanges" value={fil?.suivi ?? ''} disabled={envoi || occupe}
                  onChange={e => changer(e.target.value)}>
            {!fil && <option value="">Mes échanges</option>}
            {fils.map(f => {
              const debut = f.messages[0]?.texte ?? ''
              return <option key={f.suivi} value={f.suivi}>{f.suivi} · {debut.length > 60 ? debut.slice(0, 60).trimEnd() + '…' : debut}</option>
            })}
          </select>
        )}
      </div>
      {indisponible && (
        <div style={ligne} role="alert">
          <span style={secondaire}>Jarvitel est indisponible. {recu ? 'Gardez votre numéro de suivi.' : 'Vous pouvez toujours signaler un défaut.'}</span>
          <button className="rig-bouton" onClick={relire} disabled={chargement || envoi}>Réessayer</button>
        </div>
      )}
      {premiereLecture ? (
        <div style={ligne}>
          <span role="status" style={secondaire}>Chargement des échanges…</span>
          <button className="rig-bouton" style={{ marginLeft: 'auto' }} onClick={fermer}>Fermer</button>
        </div>
      ) : !fil ? children : (
        <>
          <div style={ligne}>
            <strong className="rig-table__mono" aria-label="Identifiant de suivi" style={{ fontSize: '1.25em' }}>{fil.suivi}</strong>
            <span role="status" className={'rig-etat rig-etat--' + (fil.etat === 'LivreVerifie' ? 'ok' :
              fil.etat === 'Echec' || fil.etat === 'RetourArriere' ? 'alerte' : 'attente')}>{statuts[fil.etat]}</span>
            {!panne && <button className="rig-bouton" style={{ marginLeft: 'auto' }} disabled={chargement || envoi}
                               onClick={relire}>Actualiser</button>}
          </div>
          <div ref={historique} role="log" aria-label="Échange avec Jarvitel"
               style={{ display: 'grid', gap: 'var(--rig-esp-3)', maxHeight: '32vh', overflowY: 'auto' }}>
            {fil.messages.map((m, i) => (
              <div key={i} style={{ borderLeft: '2px solid var(--rig-bord)', paddingLeft: 'var(--rig-esp-3)', minWidth: 0 }}>
                <div style={secondaire}>
                  <b>{m.source === 'Declarant' ? 'Vous' : 'Jarvitel'}</b> · <time dateTime={m.instant}>{date.format(new Date(m.instant))}</time>
                </div>
                <div style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{m.texte}</div>
              </div>
            ))}
          </div>
          {fil.etat !== 'Refuse' && <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Compléter le signalement</span>
            <textarea className="rig-saisie-champ__saisie" rows={2} maxLength={limite} disabled={envoi} value={texte}
                      onChange={e => setBrouillons({ ...brouillons, [fil.suivi]: e.target.value })} />
          </label>}
          {refus && <div role="alert" style={secondaire}>Envoi non confirmé. Actualisez l’échange avant de réessayer.</div>}
          <div className="rig-impression__pied">
            {fil.etat !== 'Refuse' && <button className="rig-bouton rig-bouton--fort" disabled={envoi || chargement || !texte.trim()}
                    onClick={() => void completer(fil)}>Ajouter le complément</button>}
            <button className="rig-bouton" onClick={fermer}>Fermer</button>
          </div>
        </>
      )}
    </>
  )
}

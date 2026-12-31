// L'EVENEMENT ATTENDU D'UNE DEMANDE (etape 1DMDATT de MDEMANDE) ET SA LIASSE XML (etape X_EDI de MDEMANDE et de XDEMANDE), dans les panneaux de
// TraitementDemande.tsx (lot 2 du plan-30d57fd7, 23/12/2026). Les regles : Serveur/Socle/Demandes/EvenementsAttendusV2.cs et LiasseDemandeV2.cs.

import { useEffect, useState } from 'react'
import { useRepere } from '../../brouillons'
import { appeler } from '../../pont'
import { Annonce } from '../formes/commun'
import { VisionneuseDocument } from '../../plan/Visionneuse'
import { horodatage, type ChoixActivite, type VueTraitement } from './TraitementDemande'
import { Intitule } from '../../composants/Vignette'

export interface SuiteAttendue { id: number; traitement: string | null; suite: string; reception: string | null }
export interface MotifAttendu { id: number | null; code: string; texte: string | null }
export interface MotifPossible { valeur: string; libelle: string; texte: string }
export interface EvenementAttendu {
  id: number | null; type: string; survenu: boolean; transmission: string | null; dossier: string | null; demande: string | null
  suites: SuiteAttendue[]; motifs: MotifAttendu[]
}
export interface ComplementModification {
  agent: number | null; agents: ChoixActivite[]; arriveeRegistre: string | null; auRegistre: boolean; evenements: EvenementAttendu[]
  typesEvenement: ChoixActivite[]; motifs: MotifPossible[]
}

/** « 2026-03-06T00:00:00 » <-> le champ date ; l'heure d'une date que l'agent ne touche pas reste la sienne. */
export const jourDe = (iso: string | null) => (iso ?? '').slice(0, 10)
export const isoDe = (jour: string) => (jour === '' ? null : `${jour}T00:00:00`)

const grille = { display: 'grid', gap: 'var(--rig-esp-2)' } as const

interface ProprietesEvenements {
  evenements: EvenementAttendu[]
  types: ChoixActivite[]
  motifs: MotifPossible[]
  fige: boolean
  changer: (evenements: EvenementAttendu[]) => void
}

export function EvenementsAttendus({ evenements, types, motifs, fige, changer }: ProprietesEvenements) {
  const poser = (i: number, maj: Partial<EvenementAttendu>) => changer(evenements.map((e, j) => (j === i ? { ...e, ...maj } : e)))
  return (
    <fieldset disabled={fige} style={{ ...grille, border: 0, margin: 0, padding: 0, minWidth: 0 }}>
      <Intitule balise="legend" className="rig-kicker" style={{ padding: 0 }}>Évènement attendu</Intitule>
      {evenements.map((e, i) => {
        const motif = (j: number, maj: Partial<MotifAttendu>) => poser(i, { motifs: e.motifs.map((m, k) => (k === j ? { ...m, ...maj } : m)) })
        return (
          <div key={e.id ?? `neuf ${i}`} role="group" aria-label={`Évènement attendu ${i + 1}`} className="rig-bloc rig-lm-t-orange">
            <Intitule className="rig-bloc__tete"><span className="rig-bloc__titre">{evenements.length > 1 ? `Évènement ${i + 1}` : 'Évènement'}</span></Intitule>
            <div className="rig-bloc__corps" style={grille}>
            <div className="rig-criteres__paire">
              <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Évènement attendu</span>
                <select className="rig-saisie-champ__saisie" value={e.type} onChange={(x) => poser(i, { type: x.target.value })}>
                  {e.type === '' && <option value="">Choisir…</option>}
                  {e.type !== '' && !types.some((t) => t.valeur === e.type) && <option value={e.type}>{e.type}</option>}
                  {types.map((t) => <option key={t.valeur} value={t.valeur}>{t.libelle}</option>)}
                </select></label>
              <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Date de transmission</span>
                <input className="rig-saisie-champ__saisie" type="date" value={jourDe(e.transmission)} onChange={(x) => poser(i, { transmission: isoDe(x.target.value) })} /></label>
            </div>
            {(['CDA', 'VDA'].includes(e.type) || ['VDM', 'VDA'].includes(e.type)) && (
              <div className="rig-criteres__paire">
                {['CDA', 'VDA'].includes(e.type) && (
                  <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">N° de dossier attendu</span>
                    <input className="rig-saisie-champ__saisie" maxLength={10} value={e.dossier ?? ''} onChange={(x) => poser(i, { dossier: x.target.value })} /></label>)}
                {['VDM', 'VDA'].includes(e.type) && (
                  <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">N° de demande attendue</span>
                    <input className="rig-saisie-champ__saisie" maxLength={10} value={e.demande ?? ''} onChange={(x) => poser(i, { demande: x.target.value })} /></label>)}
              </div>
            )}
            <label style={{ display: 'inline-flex', gap: 'var(--rig-esp-2)', alignItems: 'center' }}>
              <input type="checkbox" checked={e.survenu} onChange={(x) => poser(i, { survenu: x.target.checked })} /><span>État survenu</span>
            </label>
            {e.suites.map((s) => (
              <label key={s.id} className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">{`Régularisation reçue le — ${s.suite || 'suite donnée'} du ${horodatage(s.traitement, true)}`}</span>
                <input className="rig-saisie-champ__saisie" type="date" value={jourDe(s.reception)}
                       onChange={(x) => poser(i, { suites: e.suites.map((y) => (y.id === s.id ? { ...y, reception: isoDe(x.target.value) } : y)) })} />
              </label>
            ))}
            {e.motifs.map((m, j) => (
              <div key={m.id ?? `neuf ${j}`} role="group" aria-label={`Motif ${j + 1}`} style={grille}>
                <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">{`Motif ${j + 1}`}</span>
                  {/* Changer de motif reprend le texte du motif choisi (ULT 3CDD). */}
                  <select className="rig-saisie-champ__saisie" value={m.code}
                          onChange={(x) => motif(j, { code: x.target.value, texte: motifs.find((p) => p.valeur === x.target.value)?.texte ?? '' })}>
                    {m.code === '' && <option value="">Choisir…</option>}
                    {m.code !== '' && !motifs.some((p) => p.valeur === m.code) && <option value={m.code}>{m.code}</option>}
                    {motifs.map((p) => <option key={p.valeur} value={p.valeur}>{p.libelle}</option>)}
                  </select></label>
                <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">{`Texte du motif ${j + 1}, pour l’avis`}</span>
                  <textarea className="rig-saisie-champ__saisie" rows={3} value={m.texte ?? ''} onChange={(x) => motif(j, { texte: x.target.value })} /></label>
                <div><button type="button" className="rig-lm-outil" aria-label={`Retirer le motif ${j + 1}`}
                             onClick={() => poser(i, { motifs: e.motifs.filter((_, k) => k !== j) })}>Retirer ce motif</button></div>
              </div>
            ))}
            <div className="rig-criteres__actions">
              <button type="button" className="rig-lm-outil" onClick={() => poser(i, { motifs: [...e.motifs, { id: null, code: '', texte: '' }] })}>Ajouter un motif</button>
              {/* Un evenement de la base ne se retire pas : RIG v2 non plus. */}
              {e.id === null && <button type="button" className="rig-lm-outil" onClick={() => changer(evenements.filter((_, j) => j !== i))}>Ne pas ajouter d’évènement</button>}
            </div>
            </div>
          </div>
        )
      })}
      {evenements.length === 0 && (
        <div><button type="button" className="rig-lm-outil"
                     onClick={() => changer([{ id: null, type: '', survenu: true, transmission: null, dossier: null, demande: null, suites: [], motifs: [{ id: null, code: '', texte: '' }] }])}>
          Ajouter un évènement attendu</button></div>
      )}
    </fieldset>
  )
}

// ---------------------------------------------------------------- la liasse XML

interface FichierLiasse { titre: string; contenu: string }
/** « document » : le numero dans la GED de ce que la demande a recu a la place d'une liasse, une notification BRIS (lot 19 du plan-30d57fd7). */
interface LiassesDemande { fichiers: FichierLiasse[]; message: string | null; document?: string | null }
interface VueDocumentOuvert { mode: string; message: string | null; document: { type: string; pages: string[] } | null; pages: number }

/** Un XML sur une ligne, remis en retraits : une balise par ligne, le texte seul reste avec la sienne. */
export function enRetraits(xml: string): string {
  const morceaux = xml.replace(/>\s+</g, '><').trim().split(/(?=<)|(?<=>)(?=[^<])/)
  const lignes: string[] = []
  let fond = 0
  for (const m of morceaux) {
    if (m.startsWith('</')) {
      fond = Math.max(0, fond - 1)
      const derniere = lignes[lignes.length - 1] ?? ''
      // « <nom>texte</nom> » tient sur sa ligne.
      if (derniere.includes('>') && derniere.trimStart().startsWith(`<${m.slice(2, -1)}`) && !derniere.includes('</')) lignes[lignes.length - 1] = derniere + m
      else lignes.push('  '.repeat(fond) + m)
    } else if (m.startsWith('<')) {
      lignes.push('  '.repeat(fond) + m)
      if (!m.endsWith('/>') && !m.startsWith('<?') && !m.startsWith('<!')) fond++
    } else if (lignes.length > 0) lignes[lignes.length - 1] += m
    else lignes.push(m)
  }
  return lignes.join('\n')
}

/** Le document recu, dans la visionneuse des documents de la GED. */
function DocumentRecu({ numero, fermer }: { numero: string; fermer: () => void }) {
  const [vue, setVue] = useState<VueDocumentOuvert | null>(null)
  useEffect(() => {
    let perime = false
    void appeler<VueDocumentOuvert>('EcranGedJud.Ouvrir', numero).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [numero])
  if (vue === null) return <p className="rig-eg-annonce">Lecture du document…</p>
  const page = vue.document?.pages[0]
  if (!page || !vue.document) return <Annonce texte={{ refus: vue.message ?? 'Le document ne s’affiche pas.' }} />
  return (
    <section aria-label="Notification reçue" style={{ height: 'min(70vh, 640px)', minHeight: 320 }}>
      <VisionneuseDocument document={{ titre: 'Notification BRIS', origine: 'Registres européens', type: vue.document.type, contenu: page, pages: vue.pages }} fermer={fermer} />
    </section>
  )
}

/** La liasse, lue seulement quand l'agent l'ouvre ; la reouverture de l'ecran la retrouve ouverte. */
export function LiasseXml({ numero, correction, quoi = 'liasse XML' }: { numero: string; correction: boolean; quoi?: string }) {
  const [ouverte, setOuverte] = useRepere(`liasse de la demande ${numero}`, false)
  const [vue, setVue] = useState<VueTraitement<LiassesDemande> | null>(null)
  useEffect(() => {
    if (!ouverte) return
    let perime = false
    void appeler<VueTraitement<LiassesDemande>>('EcranDemandes.Liasses', numero, correction).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [ouverte, numero, correction])
  return (
    <div style={{ ...grille, minWidth: 0 }}>
      <div><button type="button" className="rig-lm-outil" aria-expanded={ouverte} onClick={() => setOuverte(!ouverte)}>{`${ouverte ? 'Masquer' : 'Voir'} la ${quoi}`}</button></div>
      {ouverte && vue === null && <p className="rig-eg-annonce">Lecture de la liasse…</p>}
      {ouverte && vue && vue.valeur === null && <Annonce texte={{ refus: vue.message ?? 'La liasse ne se lit pas.' }} />}
      {ouverte && vue?.valeur?.message && <p className="rig-eg-annonce" role="status">{vue.valeur.message}</p>}
      {ouverte && vue?.valeur?.document && <DocumentRecu numero={vue.valeur.document} fermer={() => setOuverte(false)} />}
      {ouverte && vue?.valeur?.fichiers.map((f, i) => (
        <details key={f.titre} open={i === 0}>
          <summary>{f.titre}</summary>
          <pre tabIndex={0} aria-label={f.titre} style={{ maxHeight: 360, overflow: 'auto', margin: 0, fontSize: 'var(--rig-lettre-petite)', whiteSpace: 'pre' }}>{enRetraits(f.contenu)}</pre>
        </details>
      ))}
    </div>
  )
}

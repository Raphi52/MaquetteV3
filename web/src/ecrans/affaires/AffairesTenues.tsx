// TRA-007 — LIBERER UNE AFFAIRE RESTEE VERROUILLEE PAR UN AGENT (plan « Reconstruction de RIG — phase 3 », lot 7, 18/12/2026).
//
// L'ecran « Dossiers verrouilles » (EcranVerrous.tsx) montre, sur sa bascule « Affaires verrouillees », les affaires qu'un agent tient
// (AFFRE_ID_UTLST_EN_COURS : un poste arrete en pleine facturation la laisse verrouillee, et plus personne ne peut la traiter). Le pont
// (Pont/EcranVerrousBase.cs : EcranVerrous.Affaires, EcranVerrous.Liberer) lit et libere par le serveur (Serveur/Socle/Affaires/
// ModuleAffaires.cs : fonction LIBAFFAIRE de RIG v2, l'ecrivain de « Libérer une affaire »). RIG v2 libere sans confirmation
// (FrmLibereAffaire.frm, OPE_LISTAFFAIRE.cs:74-86) : « Libérer » aussi. Fait, la liste relit la base : l'affaire liberee en sort.

import { useEffect, useState } from 'react'
import { appeler } from '../../pont'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, PiedListe, actionsExportCopie, normaliser,
  useSelectionListe,
} from '../../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../../provenance'
import { Annonce, type CompteRendu, type ResultatGesteVue } from '../formes/commun'

export interface AffaireVerrouillee {
  id: number
  libelle: string
  /** « M. Paul MARTIN », comme RIG v2 l'ecrit. */
  tenuePar: string
  compte: string
  demandes: string[]
  creation: string | null
}

export interface VueAffairesTenues {
  affaires: AffaireVerrouillee[]
  mode?: ModeLecture
  message?: string | null
}

/** Les colonnes : case, Affaire, Tenue par, Demandes, le bouton. */
const NbColonnes = 5

export function AffairesTenues({ utilisateur, moiCompris }: { utilisateur: string; moiCompris: boolean }) {
  const [vue, setVue] = useState<VueAffairesTenues | null>(null)
  const [relecture, setRelecture] = useState(0)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [enCours, setEnCours] = useState(false)

  useEffect(() => {
    let perime = false
    void appeler<VueAffairesTenues>('EcranVerrous.Affaires', utilisateur, moiCompris).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [utilisateur, moiCompris, relecture])

  const [rapide, setRapide] = useState('')
  const cherche = normaliser(rapide.trim())
  const toutes = vue?.affaires ?? []
  const affichees = cherche === '' ? toutes
    : toutes.filter((a) => normaliser(`${a.id} ${a.libelle} ${a.tenuePar} ${a.compte} ${a.demandes.join(' ')}`).includes(cherche))
  const selection = useSelectionListe(affichees.map((a) => String(a.id)))
  const cochees = affichees.filter((a) => selection.estCochee(String(a.id)))
  const detenteurs = new Set(affichees.map((a) => a.tenuePar)).size

  /** « Libérer » : le serveur libere celles qu'il peut, dit les autres ; une liberee au moins, la liste relit la base. */
  async function liberer(ids: string[]) {
    setEnCours(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranVerrous.Liberer', ids)
      const restees = (r.erreurs ?? []).map((e) => e.message)
      setAnnonce(r.fait ? [r.message, ...restees].join(' ') : { refus: r.message })
      if (r.fait) { selection.vider(); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est libéré." })
    } finally {
      setEnCours(false)
    }
  }

  return (
    <ListeModerne etiquette="Affaires verrouillees">
      <EnteteListe titre="Affaires verrouillees"
                   synthese={vue && <>{affichees.length}{' affaire(s)'}{affichees.length > 0 && <>{' · '}<b>{detenteurs}</b>{' agent(s)'}</>}</>}
                   filtre={{ valeur: rapide, changer: setRapide, indication: 'Aller a une affaire…' }} />
      {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Affaires verrouillées" />}
      <Annonce texte={annonce} />

      <div className="rig-table-cadre">
        <table className="rig-table rig-lm-table">
          <colgroup>
            <col style={{ width: 34 }} /><col /><col style={{ width: '22%' }} /><col style={{ width: '26%' }} /><col style={{ width: 96 }} />
          </colgroup>
          <thead>
            <tr>
              <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affichees.length === 0} />
              <th>Affaire</th>
              <th>Tenue par</th>
              <th>Demandes</th>
              <th aria-label="Libérer"></th>
            </tr>
          </thead>
          <tbody>
            {affichees.map((a) => {
              const cle = String(a.id)
              const cochee = selection.estCochee(cle)
              return (
                <tr key={cle} className={cochee ? 'rig-lm-cochee' : undefined}>
                  <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)} libelle={`Cocher l'affaire ${a.id}`} />
                  <CelluleIdentite nom={a.libelle || `Affaire n° ${a.id}`} titre={`${a.libelle} · affaire n° ${a.id}`}
                                   objet={<>{'Affaire n° '}<span>{a.id}</span></>} />
                  <td title={a.compte}>{a.tenuePar}</td>
                  <td className="rig-table__mono" title={a.demandes.join(', ')}>{a.demandes.length > 0 ? a.demandes.join(', ') : 'sans demande'}</td>
                  <td className="rig-lm-droite">
                    <button type="button" className="rig-bouton" disabled={enCours} title={`Libérer l'affaire ${a.id} (tenue par ${a.tenuePar})`}
                            onClick={() => { void liberer([cle]) }}>Libérer</button>
                  </td>
                </tr>
              )
            })}
            {vue && toutes.length === 0 && (
              <tr><td colSpan={NbColonnes} className="rig-table__vide">
                {vue.mode === 'serveur' ? "Aucune affaire n'est verrouillée par un autre agent." : 'Les affaires verrouillées se lisent dans la base du greffe.'}
              </td></tr>
            )}
            {toutes.length > 0 && affichees.length === 0 && (
              <tr><td colSpan={NbColonnes} className="rig-table__vide">{`Aucune des ${toutes.length} affaires ne contient « ${rapide.trim()} ».`}</td></tr>
            )}
          </tbody>
        </table>
      </div>

      <BarreSelection nombre={cochees.length} vider={selection.vider} actions={[
        { libelle: 'Libérer', desactive: enCours,
          icone: <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4.5 7.5V5a3.5 3.5 0 0 1 6.8-1.2M3.5 7.5h9v6h-9z" /></svg>,
          agir: () => { void liberer(cochees.map((a) => String(a.id))) } },
        ...actionsExportCopie({
          fichier: 'affaires-verrouillees.csv',
          entetes: ['Affaire', 'Libelle', 'Tenue par', 'Compte', 'Demandes'],
          lignes: () => cochees.map((a) => [String(a.id), a.libelle, a.tenuePar, a.compte, a.demandes.join(', ')]),
        }),
      ]} />

      <PiedListe aide="« Libérer » rend l'affaire libre pour tous les postes.">
        <span><b>{affichees.length}</b>{' affaire(s) affichee(s)'}</span>
      </PiedListe>
    </ListeModerne>
  )
}

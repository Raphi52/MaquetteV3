// Ecran PROC_VERROUS : les dossiers actuellement OUVERTS PAR UN TIERS.
// Destination de l'alerte « dossier(s) ouvert(s) par un tiers » de l'accueil.
// Les lignes sont CALCULEES par Pont/EcranVerrous.cs sur les demandes connues
// (JeuDemo), jamais ecrites ici : une demande encore en cours portee par un
// autre login est un verrou.
//
// Porte depuis Components/Ecrans/EcranVerrous.razor (lot 1). La coquille .razor monte cet ecran et recoit ouvrirDossier.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 6) : la liste prend les briques de
// composants/ListeModerne.tsx -- tete (synthese, « Aller a un dossier… » Ctrl K qui filtre la liste affichee),
// societe en gras, objet et numero en gris, etat en point colore, pied. Cinq colonnes : pas de ligne
// depliee ; aucun critere d'etat ou de type : pas de vues. Le clic ouvre toujours l'affaire.
//
// LES AFFAIRES VERROUILLEES (TRA-007, plan « Reconstruction de RIG — phase 3 », lot 7) : la bascule « Affaires verrouillees » montre
// les affaires qu'un agent tient et les libere (affaires/AffairesTenues.tsx) ; « Mon login » et « Inclure mes propres dossiers » valent
// pour les deux listes.
//
// « MON LOGIN » PART DE L'AGENT CONNECTE (TRA-007 CA06, lot 36, 22/12/2026) : le pont le donne (EcranVerrous.MonLogin, tel que ses
// demandes le portent ; la demonstration, son compte de depart). Rien n'est lu avant : la liste filtrerait sur un autre agent. Une
// frappe arrivee avant la reponse est gardee.

import { useEffect, useState } from 'react'
import { appeler } from '../pont'
import { AffairesTenues } from './affaires/AffairesTenues'
import type { ContexteDossierVue } from '../plan/types'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, PiedListe, PointEtat, actionsExportCopie, normaliser,
  teinteStatut, useSelectionListe,
} from '../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

export interface LigneVerrou {
  dossier: string
  nom: string
  statut: string
  etat: string
  utilisateur: string
  age: number
}

export interface DetenteurVerrous {
  utilisateur: string
  nombre: number
}

export interface VueVerrous {
  lignes: LigneVerrou[]
  detenteurs: DetenteurVerrous[]
  /** D'ou viennent les lignes (Pont/LectureEcranMain.cs, lot 9) : la base du greffe, ou la demonstration (« exemple »). */
  mode?: ModeLecture
  message?: string | null
}

export interface ProprietesEcranVerrous {
  /** Remonte le NUMERO clique : l'ecran ne connait pas la visionneuse. */
  ouvrirDossier: (numero: string) => void
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) ; absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

/** « Depot de bilan - TRANSNORD SA » : la societe (apres « - ») et l'objet (avant). */
export function societeEtObjet(nom: string): { societe: string; objet: string } {
  const tiret = nom.indexOf(' - ')
  return tiret < 0 ? { societe: nom, objet: '' } : { societe: nom.slice(tiret + 3), objet: nom.slice(0, tiret) }
}

/** Les colonnes du tableau : case, Dossier, Etat, Detenu par, Depuis. */
const NbColonnes = 5

export function EcranVerrous({ ouvrirDossier, dossier = null }: ProprietesEcranVerrous) {
  // null tant que le pont n'a pas dit qui est connecte.
  const [utilisateur, setUtilisateur] = useState<string | null>(null)
  const [moiCompris, setMoiCompris] = useState(false)
  // Les dossiers retenus par une demande (la liste d'origine), ou les affaires qu'un agent tient (TRA-007).
  const [voirAffaires, setVoirAffaires] = useState(false)
  // Ouvert depuis une affaire : la liste se limite a elle (« qui la tient ? ») ;
  // la bascule, montree seulement alors, rend la liste entiere.
  const [surLeDossier, setSurLeDossier] = useState(dossier !== null)
  const filtre = surLeDossier ? dossier : null
  // null tant que le pont n'a pas repondu : on n'affiche alors ni ligne ni
  // « aucun dossier », qui serait faux pendant ce court instant.
  const [vue, setVue] = useState<VueVerrous | null>(null)

  useEffect(() => {
    let perime = false
    void appeler<string>('EcranVerrous.MonLogin').then((moi) => { if (!perime) setUtilisateur((u) => u ?? moi) })
    return () => { perime = true }
  }, [])

  useEffect(() => {
    if (utilisateur === null) return
    let perime = false
    void appeler<VueVerrous>('EcranVerrous.Verrouilles', utilisateur, moiCompris)
      .then((v) => { if (!perime) setVue(v) })
    // Une frappe rapide dans « Mon login » lance plusieurs appels : seule la
    // reponse du DERNIER etat compte, meme si une plus ancienne arrive apres.
    return () => { perime = true }
  }, [utilisateur, moiCompris])

  const tous = vue?.lignes ?? []
  const verrouilles = filtre ? tous.filter((v) => v.dossier === filtre.numero) : tous

  // « Aller a un dossier… » (Ctrl K) : filtre la liste AFFICHEE, sans redemander au pont.
  const [rapide, setRapide] = useState('')
  const cherche = normaliser(rapide.trim())
  // Cle par rang dans la liste lue (un dossier peut porter plusieurs demandes) : stable quand le filtre rapide change.
  const verrouillesAvecCle = verrouilles.map((v, i) => ({ v, cle: `${i}:${v.dossier}` }))
  const affichesAvecCle = cherche === '' ? verrouillesAvecCle
    : verrouillesAvecCle.filter(({ v }) => normaliser(`${v.dossier} ${v.nom} ${v.utilisateur}`).includes(cherche))
  const affiches = affichesAvecCle.map((x) => x.v)
  const selection = useSelectionListe(affichesAvecCle.map((x) => x.cle))
  const coches = affichesAvecCle.filter((x) => selection.estCochee(x.cle)).map((x) => x.v)
  const detenteurs = new Set(affiches.map((v) => v.utilisateur)).size
  const plusAncien = affiches.reduce((m, v) => (v.age > m ? v.age : m), 0)

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Verrous</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Mon login</span>
          <input className="rig-saisie-champ__saisie" value={utilisateur ?? ''}
                 onChange={(e) => setUtilisateur(e.target.value)} />
        </label>

        <button className={`rig-bascule${moiCompris ? ' rig-bascule--actif' : ''}`}
                onClick={() => setMoiCompris(!moiCompris)}>
          <span className="rig-bascule__temoin"></span>
          <span>Inclure mes propres dossiers</span>
        </button>

        <button className={`rig-bascule${voirAffaires ? ' rig-bascule--actif' : ''}`} aria-pressed={voirAffaires}
                onClick={() => setVoirAffaires(!voirAffaires)}>
          <span className="rig-bascule__temoin"></span>
          <span>Affaires verrouillées</span>
        </button>

        {dossier && (
          <button className={`rig-bascule${surLeDossier ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setSurLeDossier(!surLeDossier)}>
            <span className="rig-bascule__temoin"></span>
            <span>Dossier {dossier.numero} seulement</span>
          </button>
        )}

        <Mosaique><Bloc titre="Detenteurs" teinte="violet" classe="rig-cadre-bloc" compte={vue?.detenteurs?.length || undefined} large>
          {(vue?.detenteurs ?? []).map((d) => (
            <div className="rig-alerte" key={d.utilisateur}>
              <span className="rig-filet-v rig-filet-v--attente"></span>
              <span className="rig-alerte__corps" style={{ minWidth: 'max-content' }}>
                <span className="rig-alerte__titre">{d.utilisateur}</span>{' '}
                <span className="rig-alerte__detail">{d.nombre} dossier(s)</span>
              </span>
            </div>
          ))}
        </Bloc></Mosaique>
      </aside>

      {voirAffaires ? utilisateur !== null && <AffairesTenues utilisateur={utilisateur} moiCompris={moiCompris} /> : (
      <ListeModerne etiquette="Dossiers verrouilles">
        <EnteteListe titre="Dossiers verrouilles"
                     synthese={vue && <>{affiches.length}{' dossier(s)'}{affiches.length > 0 && <>{' · '}<b>{detenteurs}</b>{' detenteur(s) · plus ancien '}<b>{plusAncien} j</b></>}</>}
                     filtre={{ valeur: rapide, changer: setRapide, indication: 'Aller à un dossier…',
                               valider: () => { if (affiches.length === 1) ouvrirDossier(affiches[0]!.dossier) } }} />
        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Verrous" />}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col /><col style={{ width: '20%' }} /><col style={{ width: '22%' }} /><col style={{ width: '12%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affiches.length === 0} />
                <th>Dossier</th>
                <th>État</th>
                <th>Détenu par</th>
                <th className="rig-lm-droite">Depuis</th>
              </tr>
            </thead>
            <tbody>
              {/* Cle par rang : un dossier peut porter plusieurs demandes. */}
              {affichesAvecCle.map(({ v, cle }) => {
                const { societe, objet } = societeEtObjet(v.nom)
                const cochee = selection.estCochee(cle)
                return (
                  <tr key={cle} onClick={() => ouvrirDossier(v.dossier)} className={cochee ? 'rig-lm-cochee' : undefined}
                      title={`Ouvrir l'affaire ${v.dossier}`}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)} libelle={`Cocher le dossier ${v.dossier}`} />
                    <CelluleIdentite nom={societe} titre={`${v.nom} · ${v.dossier}`}
                                     objet={<>{objet}{objet !== '' ? ' · ' : ''}<span>{v.dossier}</span></>} />
                    <td title={v.etat}><PointEtat teinte={teinteStatut(v.statut)}>{v.etat}</PointEtat></td>
                    <td title={v.utilisateur}>{v.utilisateur}</td>
                    <td className="rig-lm-droite rig-table__mono">{v.age} j</td>
                  </tr>
                )
              })}
              {vue && verrouilles.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {filtre ? `Le dossier ${filtre.numero} n'est retenu par aucun autre poste.` : "Aucun dossier n'est retenu par un autre poste."}
                </td></tr>
              )}
              {verrouilles.length > 0 && affiches.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">{`Aucun des ${verrouilles.length} dossiers ne contient « ${rapide.trim()} ».`}</td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={coches.length} vider={selection.vider}
                        actions={actionsExportCopie({
                          fichier: 'verrous-selection.csv',
                          entetes: ['Dossier', 'Nom', 'État', 'Détenu par', 'Depuis (jours)'],
                          lignes: () => coches.map((v) => [v.dossier, v.nom, v.etat, v.utilisateur, String(v.age)]),
                        })} />

        <PiedListe aide="Clic sur une ligne pour ouvrir l'affaire.">
          <span><b>{affiches.length}</b>{' dossier(s) affiché(s)'}</span>
        </PiedListe>
      </ListeModerne>
      )}
    </div>
  )
}

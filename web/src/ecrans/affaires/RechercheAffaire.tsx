// TRA-006 — RECHERCHER UNE AFFAIRE ET Y RATTACHER UNE DEMANDE (plan « Reconstruction de RIG — phase 3 », lot 7, 18/12/2026).
//
// « Recherche Affaire » de RIG v2 (processus RECHAFF, ouvert sur une demande : PROC_RECHAFF.cs) : les criteres (n° d'affaire, de demande,
// de facture, de titre, payeur, client, dates de creation), les affaires trouvees (n°, libelle, creation, solde, demandes, factures) et
// « Valider » qui y deplace la demande. L'ecran « Demandes » l'ouvre sur la demande cochee (EcranDemandes.tsx, barre de selection). Le
// pont : Pont/EcranRechAffairesBase.cs (EcranRechAffaires.Rechercher, .Rattacher) ; les regles et leurs sources V2 :
// Serveur/Socle/Affaires/. Comme frmFusion (« Confirmez-vous le déplacement… », :1238-1248), le rattachement se confirme ; fait, la
// recherche est relue : la demande apparait dans sa nouvelle affaire.

import { useState } from 'react'
import { appeler } from '../../pont'
import { Annonce, type CompteRendu, type ResultatGesteVue } from '../formes/commun'
import { Intitule } from '../../composants/Vignette'
import { MosaiqueDe } from '../guichet/MosaiqueDe'

export interface AffaireTrouvee {
  id: number
  libelle: string
  creation: string | null
  solde: number
  demandes: string[]
  factures: string[]
  /** L'agent qui la tient ; null : libre. */
  tenuePar: string | null
}

export interface VueRechercheAffaires {
  affaires: AffaireTrouvee[]
  message: string
  mode: string
  /** Le message est un refus ou une panne (aucun critere, droit manquant, pas de serveur), pas un resultat. */
  refus: boolean
}

/** Les criteres envoyes au pont (Contrats/Socle/Affaires.cs, CriteresAffaire) ; une date : « aaaa-mm-jj ». */
export interface CriteresAffaire {
  affaire: string; demande: string; facture: string; titre: string; payeur: string; client: string
  du: string | null; au: string | null; plafond: number
}

const Vides: CriteresAffaire = { affaire: '', demande: '', facture: '', titre: '', payeur: '', client: '', du: null, au: null, plafond: 50 }

/** « 2026-01-10T09:00:00 » -> « 10/01/2026 ». */
export function dateCourte(iso: string | null): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso ?? '')
  return m ? `${m[3]}/${m[2]}/${m[1]}` : ''
}

const euros = (n: number) => n.toLocaleString('fr-FR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + ' €'

export interface ProprietesRechercheAffaire {
  /** La demande a rattacher (son numero). */
  demande: string
  fermer: () => void
  /** Rattachee : l'ecran qui l'a ouverte relit sa liste. */
  rattachee: (message: string) => void
}

export function RechercheAffaire({ demande, fermer, rattachee }: ProprietesRechercheAffaire) {
  const [c, setC] = useState<CriteresAffaire>(Vides)
  const [vue, setVue] = useState<VueRechercheAffaires | null>(null)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [choisie, setChoisie] = useState<AffaireTrouvee | null>(null)
  const [enCours, setEnCours] = useState(false)
  const poser = (cle: keyof CriteresAffaire) => (e: { target: { value: string } }) =>
    setC((x) => ({ ...x, [cle]: cle === 'du' || cle === 'au' ? (e.target.value || null) : cle === 'plafond' ? Number(e.target.value) || 50 : e.target.value }))

  async function rechercher(criteres: CriteresAffaire = c) {
    setEnCours(true)
    try {
      setVue(await appeler<VueRechercheAffaires>('EcranRechAffaires.Rechercher', criteres))
    } catch {
      setVue({ affaires: [], message: "Le pont n'a pas répondu : aucune affaire n'est cherchée.", mode: 'erreur', refus: true })
    } finally {
      setEnCours(false)
    }
  }

  async function rattacher(a: AffaireTrouvee) {
    setChoisie(null)
    setEnCours(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranRechAffaires.Rattacher', demande, a.id)
      // Fait, l'ecran qui a ouvert le panneau le dit (rattachee) : le panneau ne le repete pas. Refuse, le panneau dit pourquoi.
      setAnnonce(r.fait ? null : { refus: r.message })
      if (r.fait) {
        rattachee(r.message)
        // Relue : la demande est maintenant dans les demandes de l'affaire choisie.
        await rechercher()
      }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est rattaché." })
    } finally {
      setEnCours(false)
    }
  }

  const champ = (libelle: string, cle: 'affaire' | 'demande' | 'facture' | 'titre' | 'payeur' | 'client', indication = '') => (
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      <input className="rig-saisie-champ__saisie" value={c[cle]} placeholder={indication} onChange={poser(cle)}
             onKeyDown={(e) => { if (e.key === 'Enter') void rechercher() }} />
    </label>
  )

  return (
    <section className="rig-recherche-affaire" aria-label={`Rattacher la demande ${demande} à une affaire`}>
      <Intitule className="rig-kicker">{`Rattacher la demande ${demande} à une affaire`}</Intitule>
      <MosaiqueDe groupes={[
        { titre: 'Affaire et facture', champs: 4, teinte: 'bleu', contenu: (
          <div className="rig-bloc__champs">
            {champ("N° d'affaire", 'affaire')}
            {champ('N° de demande', 'demande')}
            {champ('N° de facture', 'facture', '123 ou 25-45')}
            {champ('N° de titre', 'titre')}
          </div>
        ) },
        { titre: 'Client et dates', champs: 4, teinte: 'violet', contenu: (
          <div className="rig-bloc__champs">
            {champ('Payeur', 'payeur')}
            {champ('Client (nom ou abrégé)', 'client')}
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Affaire créée du</span>
              <input type="date" className="rig-saisie-champ__saisie" value={c.du ?? ''} onChange={poser('du')} />
            </label>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">au</span>
              <input type="date" className="rig-saisie-champ__saisie" value={c.au ?? ''} onChange={poser('au')} />
            </label>
          </div>
        ) },
      ]} />
      <div className="rig-registre-gestes rig-gestes-hauts">
        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Au plus</span>
          <select className="rig-saisie-champ__saisie" value={c.plafond} onChange={poser('plafond')}>
            {[10, 50, 100, 200].map((n) => <option key={n} value={n}>{`${n} affaires`}</option>)}
          </select>
        </label>
        <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={enCours} onClick={() => { void rechercher() }}>Rechercher</button>
        <button type="button" className="rig-lm-outil" onClick={() => { setC(Vides); setVue(null); setAnnonce(null) }}>Effacer</button>
        <button type="button" className="rig-lm-outil" onClick={fermer}>Fermer</button>
      </div>

      <Annonce texte={annonce} />
      {vue && <p className="rig-eg-annonce" role={vue.refus ? 'alert' : 'status'}>{vue.message}</p>}
      {choisie && (
        <div className="rig-lm-selection" role="alertdialog" aria-label="Confirmer le rattachement">
          <span className="rig-lm-selection__question">{`Rattacher la demande ${demande} à l'affaire ${choisie.id} ?`}</span>
          <button type="button" className="rig-lm-selection__action rig-lm-selection__action--fort" onClick={() => { void rattacher(choisie) }}>Oui</button>
          <button type="button" className="rig-lm-selection__action" onClick={() => setChoisie(null)}>Non</button>
        </div>
      )}

      {vue && vue.affaires.length > 0 && (
        <div className="rig-table-cadre">
          <table className="rig-table">
            <thead>
              <tr><th>N° Affaire</th><th>Libellé</th><th>Création</th><th className="rig-lm-droite">Solde</th><th>Demandes</th><th>Factures</th><th></th></tr>
            </thead>
            <tbody>
              {vue.affaires.map((a) => {
                const deja = a.demandes.includes(demande)
                return (
                  <tr key={a.id}>
                    <td className="rig-table__mono">{a.id}</td>
                    <td>{a.libelle}</td>
                    <td className="rig-table__mono">{dateCourte(a.creation)}</td>
                    <td className="rig-lm-droite rig-table__mono">{euros(a.solde)}</td>
                    <td className="rig-table__mono">{a.demandes.join(', ')}</td>
                    <td className="rig-table__mono">{a.factures.join(', ')}</td>
                    <td className="rig-lm-droite">
                      <button type="button" className="rig-bouton" disabled={enCours || deja}
                              title={deja ? `La demande ${demande} est déjà dans cette affaire`
                                : a.tenuePar ? `Verrouillée par ${a.tenuePar}` : `Rattacher la demande ${demande} à l'affaire ${a.id}`}
                              onClick={() => setChoisie(a)}>{deja ? 'Déjà ici' : 'Rattacher'}</button>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

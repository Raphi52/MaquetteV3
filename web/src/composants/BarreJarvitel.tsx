// JARVITEL VIT DANS SA BARRE, AU-DESSUS DES ONGLETS (demande du 14/12/2026, conv-2487) : un champ toujours visible,
// sur toute la largeur de la barre jusqu'aux boutons de la fenetre, d'ou l'agent ecrit a Jarvitel depuis n'importe quel
// ecran. Pleine largeur parce qu'en bureau a distance plein ecran la barre de connexion RDP cache le haut-centre : le
// texte reste a gauche. Cette ligne est la premiere de la fenetre : elle porte, a droite, « Carnet », la roue « Paramètres » et
// Reduire, Agrandir, Fermer (BoutonsFenetre.tsx, remontes de la barre des onglets le 14/12/2026, conv-2544).
// Jarvitel est un CHATBOT : Entree envoie la phrase a Autowin, qui repond (ChatJarvitel.tsx, Pont/ChatJarvitel.cs), par le
// serveur RIG (plan-9741df71, lot 3, 19/12/2026) : chez un greffier comme chez Amitel. En demonstration (sans serveur), la
// barre dit que Jarvitel n'est pas disponible et ne prend rien (ChatJarvitel.Disponible).
// Un bug ou une envie decrit dans le chat entre au CARNET JARVITEL, sans rapport ni formulaire : un bug y part en
// correction, une envie y attend l'accord d'Amitel, et chaque modification s'y lit et s'y annule. Sur un poste d'Amitel
// (Autowin et le depot de RIG installes), le bouton « Carnet », juste apres le champ, l'ouvre dans sa fenetre (Pont/CarnetJarvitel.cs). Avant d'ouvrir
// l'echange, la barre capture l'ecran tel que l'agent le voit : la capture part avec ses messages. L'echange se deplie
// JUSTE DESSOUS, centre sans voile : l'ecran ouvert reste utilisable. Ce champ est la SEULE
// saisie (demande du 14/12/2026, conv-2544 : ni bouton « Jarvitel », ni second champ dans l'echange) : tant que
// l'echange est ouvert, une phrase de la barre le continue. Echap et « Fermer » le referment. Le drapeau de l'accueil
// et Ctrl Maj D gardent le formulaire direct (SignalementDefaut.tsx). Un appui sur la barre HORS du champ et des
// boutons deplace la fenetre, comme sur la barre des onglets (BarreRig.tsx).
// Juste avant « Carnet », « Conversations » (demande du 16/12/2026, conv-2655) deplie, au meme endroit que l'echange,
// la liste de tous les echanges passes avec Jarvitel (HistoriqueJarvitel.tsx) : un clic en rouvre un, que la barre continue.
// Il est la des que Jarvitel peut repondre, greffier compris ; le carnet reste aux postes d'Amitel.
// LES CONFIRMATIONS (plan « Jarvitel agit dans RIG », lot 3, 18/12/2026) : quand Jarvitel veut ecrire dans RIG, la porte
// de l'application (Pont/PorteJarvitel.cs) le dit a la page (evenement « jarvitel-demandes ») ; la barre s'ouvre si elle
// est repliee et l'echange montre la carte Confirmer / Refuser (ConfirmationJarvitel.tsx). La barre garde chaque demande
// et sa decision : la carte reste dans l'echange comme trace, et une demande qui attend encore revient dans le suivant.

import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { flushSync } from 'react-dom'
import { IconeHaut } from '../accueil/nouveau/illustrationsBarre'
import { arreter, type GesteIle } from '../accueil/types'
import { SaisieCourante, useBrouillon } from '../brouillons'
import { appeler, ecouter } from '../pont'
import { useSaisieAPart } from '../saisieAPart'
import type { DepotSaisies } from '../saisies'
import { ecouterEchapDabord } from '../plan/clavier'
import type { GestePlan } from '../plan/types'
import { BoutonsFenetre } from './BoutonsFenetre'
import { ChatJarvitel, type DemandeJarvitel, type RepriseJarvitel } from './ChatJarvitel'
import type { ConfirmationJarvitel, DecisionJarvitel, DemandeEcriture } from './ConfirmationJarvitel'
import { HistoriqueJarvitel, type EchangeJarvitel } from './HistoriqueJarvitel'
import { PHRASE_AU_PLUS, type EcranOuvert } from './SignalementDefaut'

export interface ProprietesBarreJarvitel {
  /** L'ecran ouvert sous la barre : l'echange part de lui. */
  ecran: EcranOuvert
  /** Le code de l'ecran « Paramètres » (scanners, imprimantes) que la roue ouvre. */
  ecranParametres: string
  geste: (g: GesteIle) => void
  plan: GestePlan
  /** Les saisies gardees (Application.tsx) ; null : pas encore lues, ou rien ne les garde. */
  depot?: DepotSaisies | null
}

interface Echange {
  ecran: EcranOuvert
  /** La capture prise a l'ouverture (Pont/ChatJarvitel.cs, Capturer), ou null. */
  capture: string | null
  /** Un echange ferme puis rouvert est un echange neuf : un autre fil Autowin. */
  numero: number
  /** Un echange passe, rouvert depuis « Conversations » : la barre le continue dans son fil. */
  reprise?: RepriseJarvitel
}

/**
 * Les demandes d'ecriture apres une lecture de la porte : chaque nouvelle entre, en attente. Une liste COMPLETE (l'evenement
 * de la porte) dit aussi qu'une demande absente n'attend plus : sans decision d'ici, elle est passee (delai, fermeture).
 */
function fusionnerDemandes(courantes: ConfirmationJarvitel[], enAttente: DemandeEcriture[], complete: boolean): ConfirmationJarvitel[] {
  const attendent = new Set(enAttente.map(d => d.id))
  const connues = new Set(courantes.map(c => c.demande.id))
  const suivies = courantes.map(c => complete && c.decision.etat === 'attente' && !attendent.has(c.demande.id)
    ? { ...c, decision: { etat: 'expire' } as const } : c)
  const neuves = enAttente.filter(d => !connues.has(d.id)).map(demande => ({ demande, decision: { etat: 'attente' } as const }))
  return neuves.length || suivies.some((c, i) => c !== courantes[i]) ? [...suivies, ...neuves] : courantes
}

/** Ce que dit le champ quand Jarvitel ne peut pas repondre : la demonstration, sans serveur RIG. */
export const INDISPONIBLE = 'Jarvitel n’est pas disponible dans la démonstration.'

/** Capture l'ecran avant que l'echange ne le couvre ; sans capture, le message part quand meme. */
async function capturer(): Promise<string | null> {
  try { return await appeler<string | null>('ChatJarvitel.Capturer') }
  catch { return null }
}

/** La question commencee survit a la fermeture du programme (plan-faba250a, lot 9) : elle revient dans le champ, et ne part que si l'agent l'envoie. */
export function BarreJarvitel({ depot = null, ...barre }: ProprietesBarreJarvitel) {
  return <SaisieCourante.Provider value={useSaisieAPart(depot, 'BARRE_JARVITEL')}><Barre {...barre} /></SaisieCourante.Provider>
}

function Barre({ ecran, ecranParametres, geste, plan }: Omit<ProprietesBarreJarvitel, 'depot'>) {
  const [saisie, setSaisie] = useBrouillon('question', '')
  const [echange, setEchange] = useState<Echange | null>(null)
  const [demande, setDemande] = useState<DemandeJarvitel | null>(null)
  const [historique, setHistorique] = useState(false)
  const [carnet, setCarnet] = useState(false)
  /** Jarvitel peut-il repondre (ChatJarvitel.Disponible) ? null tant que RIG ne l'a pas dit : le champ reste ouvert. */
  const [disponible, setDisponible] = useState<boolean | null>(null)
  const [confirmations, setConfirmations] = useState<ConfirmationJarvitel[]>([])
  /** Monte a chaque demande d'ecriture neuve : la barre s'ouvre pour la montrer. */
  const [appel, setAppel] = useState(0)
  const numero = useRef(0)
  const ouverture = useRef(false)
  const demandesVues = useRef(new Set<string>())

  // Jarvitel repond partout ou RIG est relie a son serveur ; le carnet n'existe que sur un poste d'Amitel.
  useEffect(() => {
    let vivant = true
    appeler<boolean>('ChatJarvitel.Disponible').then(oui => { if (vivant) setDisponible(oui !== false) }, () => {})
    appeler<boolean>('CarnetJarvitel.Disponible').then(oui => { if (vivant) setCarnet(oui === true) }, () => {})
    return () => { vivant = false }
  }, [])
  const ferme = disponible === false

  // Les demandes d'ecriture de Jarvitel : celles qui attendent deja, puis chaque changement que la porte annonce.
  useEffect(() => {
    let vivant = true
    const recevoir = (valeur: unknown, complete: boolean) => {
      if (!vivant || !Array.isArray(valeur)) return
      const liste = valeur as DemandeEcriture[]
      const neuves = liste.filter(d => !demandesVues.current.has(d.id))
      neuves.forEach(d => demandesVues.current.add(d.id))
      setConfirmations(c => fusionnerDemandes(c, liste, complete))
      if (neuves.length) setAppel(n => n + 1)
    }
    let cesser = () => {}
    try { cesser = ecouter('jarvitel-demandes', v => recevoir(v, true)) }
    catch { /* page hors d'une fenetre RIG : aucune porte a ecouter */ }
    appeler<DemandeEcriture[]>('PorteJarvitel.EnAttente').then(l => recevoir(l, false), () => {})
    return () => { vivant = false; cesser() }
  }, [])

  // Une demande neuve ouvre l'echange s'il est replie (la liste des conversations laisse la place).
  useEffect(() => {
    if (appel === 0) return
    setHistorique(false)
    if (!echange) setEchange({ ecran, capture: null, numero: ++numero.current })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [appel])

  const decidee = useCallback((id: string, decision: DecisionJarvitel) => {
    setConfirmations(liste => liste.map(c => c.demande.id === id ? { ...c, decision } : c))
  }, [])

  const ouvrir = async (premier: string) => {
    if (ouverture.current) return
    ouverture.current = true
    try {
      // La capture montre l'ecran, pas la liste des conversations : celle-ci se referme d'abord.
      if (historique) flushSync(() => setHistorique(false))
      const capture = await capturer()
      setEchange({ ecran, capture, numero: ++numero.current })
      setDemande({ texte: premier, n: numero.current * 1000 })
    } finally { ouverture.current = false }
  }
  const fermer = useCallback(() => { setEchange(null); setDemande(null); setHistorique(false) }, [])

  const basculerHistorique = () => {
    const montrer = !historique
    setEchange(null)
    setDemande(null)
    setHistorique(montrer)
  }
  const reprendre = (e: EchangeJarvitel) => {
    setHistorique(false)
    setDemande(null)
    setEchange({ ecran, capture: null, numero: ++numero.current,
                 reprise: { fil: e.fil, numero: e.numero, messages: e.messages.map(m => m.de === 'ecriture'
                   ? { de: m.de, texte: m.texte, resultat: m.resultat ?? null, instant: m.instant }
                   : { de: m.de, texte: m.texte }) } })
  }

  // Echap ferme l'echange ou la liste seuls : l'ecran ou l'affaire dessous restent ouverts.
  const ouvert = echange !== null || historique
  useEffect(() => (ouvert ? ecouterEchapDabord(fermer) : undefined), [ouvert, fermer])

  const envoyer = (e: FormEvent) => {
    e.preventDefault()
    const texte = saisie.trim()
    if (!texte || ferme) return
    setSaisie('')
    if (echange) setDemande(d => ({ texte, n: (d?.n ?? numero.current * 1000) + 1 }))
    else void ouvrir(texte)
  }

  return (
    <div className="rig-jarvitel rig-panneau rig-panneau--groupe" data-saisie-tenue="" onMouseDown={() => geste({ nom: 'deplacer', valeur: null })}>
      <div className="rig-jarvitel__zone" onMouseDown={arreter}>
        <form className="rig-jarvitel__champ" onSubmit={envoyer}>
          {/* La bulle et son etincelle, dessinees pour la barre du haut (illustrationsBarre.tsx, conv-3004). */}
          <IconeHaut cle="Jarvitel" classe="rig-jarvitel__etoile" />
          <input className="rig-jarvitel__saisie" type="text" value={ferme ? '' : saisie} maxLength={PHRASE_AU_PLUS}
                 aria-label="Écrire à Jarvitel" autoComplete="off" spellCheck disabled={ferme}
                 placeholder={ferme ? INDISPONIBLE : 'Une question, un problème ? Écrivez à Jarvitel…'}
                 title={ferme ? 'Jarvitel répond quand RIG est relié à son serveur.' : undefined}
                 onChange={e => setSaisie(e.target.value)} />
          <button type="submit" className="rig-jarvitel__envoyer" aria-label="Demander à Jarvitel"
                  title="Demander à Jarvitel (Entrée)" disabled={ferme || !saisie.trim()}>
            <svg viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor"
                 strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
              <path d="M13 3.5v4.5a2 2 0 0 1-2 2H3.5M6.5 7 3.5 10l3 3" />
            </svg>
          </button>
        </form>
        {echange && (
          <section className="rig-jarvitel__panneau rig-panneau" role="dialog" aria-label="Jarvitel">
            <ChatJarvitel key={echange.numero} ecran={echange.ecran} capture={echange.capture} demande={demande}
                          reprise={echange.reprise} confirmations={confirmations} decidee={decidee}
                          nonParti={texte => setSaisie(avant => avant || texte)} fermer={fermer} />
          </section>
        )}
        {historique && !echange && (
          <section className="rig-jarvitel__panneau rig-panneau" role="dialog" aria-label="Conversations avec Jarvitel">
            <HistoriqueJarvitel ouvrir={reprendre} fermer={fermer} />
          </section>
        )}
      </div>
      {disponible && (
        <button type="button" className="rig-jarvitel__conversations" onMouseDown={arreter}
                aria-label="Conversations" aria-pressed={historique} title="Toutes vos conversations avec Jarvitel"
                onClick={basculerHistorique}>
          <svg viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor"
               strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
            <path d="M2.5 3.5h11v7h-6l-3 2.5v-2.5h-2zM5 6h6M5 8.2h4" />
          </svg>
          <span>Conversations</span>
        </button>
      )}
      {carnet && (
        <button type="button" className="rig-jarvitel__carnet" onMouseDown={arreter}
                title="Carnet Jarvitel : ce qui a été demandé, ce qui a changé, et l’annuler"
                onClick={() => { appeler('CarnetJarvitel.Ouvrir').catch(() => {}) }}>
          Carnet
        </button>
      )}
      <BoutonsFenetre ecranParametres={ecranParametres} geste={geste} plan={plan} />
    </div>
  )
}

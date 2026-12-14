// JARVITEL VIT DANS SA BARRE, AU-DESSUS DES ONGLETS (demande du 14/12/2026, conv-2487) : un champ toujours visible,
// sur TOUTE la largeur de la barre, d'ou l'agent ecrit a Jarvitel depuis n'importe quel ecran. Pleine largeur parce
// qu'en bureau a distance plein ecran la barre de connexion RDP cache le haut-centre : bouton et texte restent a gauche.
// Entree ouvre l'echange JUSTE DESSOUS, sans voile : l'ecran ouvert reste utilisable. Le bouton « Jarvitel » ouvre
// (ou referme) les echanges sans rien ecrire ; Echap et « Fermer » les referment.
// L'echange est celui de SignalementDefaut.tsx (BoiteSignalement, mode dialogue) : aide locale hors pilote, fil du
// pilote quand Jarvitel est branche (Pont/EcranSignalement.cs), ou la phrase de la barre part des Entree. Le drapeau
// de l'accueil et Ctrl Maj D gardent le formulaire direct. Un appui sur la barre HORS du champ deplace la fenetre,
// comme sur la barre des onglets (BarreRig.tsx).

import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { arreter, type GesteIle } from '../accueil/types'
import { ecouterEchapDabord } from '../plan/clavier'
import { BoiteSignalement, PHRASE_AU_PLUS, type EcranOuvert } from './SignalementDefaut'

export interface ProprietesBarreJarvitel {
  /** L'ecran ouvert sous la barre : l'echange part de lui. */
  ecran: EcranOuvert
  geste: (g: GesteIle) => void
}

interface Echange {
  ecran: EcranOuvert
  premier: string
  /** Chaque phrase de la barre ouvre un echange neuf, meme quand le precedent est encore affiche. */
  numero: number
}

export function BarreJarvitel({ ecran, geste }: ProprietesBarreJarvitel) {
  const [saisie, setSaisie] = useState('')
  const [echange, setEchange] = useState<Echange | null>(null)
  const ouvrir = (premier: string) => setEchange(e => ({ ecran, premier, numero: (e?.numero ?? 0) + 1 }))
  const fermer = useCallback(() => setEchange(null), [])

  // Echap ferme l'echange seul : l'ecran ou l'affaire dessous restent ouverts.
  const ouvert = echange !== null
  useEffect(() => (ouvert ? ecouterEchapDabord(fermer) : undefined), [ouvert, fermer])

  const envoyer = (e: FormEvent) => {
    e.preventDefault()
    const texte = saisie.trim()
    if (!texte) return
    setSaisie('')
    ouvrir(texte)
  }

  return (
    <div className="rig-jarvitel" onMouseDown={() => geste({ nom: 'deplacer', valeur: null })}>
      <div className="rig-jarvitel__zone" onMouseDown={arreter}>
        <form className="rig-jarvitel__champ" onSubmit={envoyer}>
          <button type="button" className="rig-jarvitel__nom" aria-haspopup="dialog" aria-expanded={ouvert}
                  title={ouvert ? 'Refermer l’échange avec Jarvitel' : 'Ouvrir mes échanges avec Jarvitel'}
                  onClick={() => (ouvert ? fermer() : ouvrir(''))}>
            <svg viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor"
                 strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round">
              <path d="M5 2h6a3 3 0 0 1 3 3v4a3 3 0 0 1-3 3H7l-4 2 .7-2.3A3 3 0 0 1 2 9V5a3 3 0 0 1 3-3Z M5 6h6 M5 8.5h3.5" />
            </svg>
            Jarvitel
          </button>
          <input className="rig-jarvitel__saisie" type="text" value={saisie} maxLength={PHRASE_AU_PLUS}
                 aria-label="Écrire à Jarvitel" autoComplete="off" spellCheck
                 placeholder={`Un problème sur « ${ecran.nom} » ? Décrivez-le à Jarvitel…`}
                 onChange={e => setSaisie(e.target.value)} />
          <button type="submit" className="rig-jarvitel__envoyer" aria-label="Demander à Jarvitel"
                  title="Demander à Jarvitel (Entrée)" disabled={!saisie.trim()}>
            <svg viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor"
                 strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
              <path d="M13 3.5v4.5a2 2 0 0 1-2 2H3.5M6.5 7 3.5 10l3 3" />
            </svg>
          </button>
        </form>
        {echange && (
          <section className="rig-impression rig-jarvitel__panneau" role="dialog" aria-label="Jarvitel">
            <BoiteSignalement key={echange.numero} ecran={echange.ecran} dialogue premier={echange.premier} fermer={fermer} />
          </section>
        )}
      </div>
    </div>
  )
}

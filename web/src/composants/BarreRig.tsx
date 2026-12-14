// LA BARRE DU HAUT de la fenetre RIG, « comme Brave » (19/11/2026) : la
// maison (retour a l'accueil), les onglets des vues ouvertes, le « + » qui
// ouvre l'accueil, puis, a droite, la roue « Paramètres », Jarvitel et les trois boutons
// de la fenetre. Rien d'autre : la marque, la version, le rond de profil et le
// panneau de reglages en sont partis -- le theme se choisit dans les reglages
// de l'accueil (Entete.tsx), le profil reste a droite du titre de l'accueil.
// La roue (demande du 11/12/2026 : « mets y le bouton pour la vue scanners
// imprimantes ») ouvre l'ecran « Paramètres » depuis N'IMPORTE QUEL ecran, par
// le code que le C# donne ; elle est dans le bloc de la fenetre, apres la
// marge de deplacement, a l'ecart de « Reduire ».
// Un appui sur la barre HORS d'un onglet ou d'un bouton DEPLACE la fenetre.
//
// Deux rappels : « geste » pour la fenetre (SessionAccueil.Agir, Pont/Accueil.cs,
// qui en fait une DemandeAccueil executee par FenetreInterop), « plan » pour
// les onglets (SessionPlanTravail.Agir : activer, fermer, glisser, arracher).

import { arreter, type GesteAccueil, type GesteIle } from '../accueil/types'
import { Onglets } from '../plan/Onglets'
import type { GestePlan, OngletBarreVue } from '../plan/types'
import { demanderSignalement } from './SignalementDefaut'

export interface ProprietesBarreRig {
  /** Nul quand aucune vue n'est ouverte : la barre ne garde que ses boutons. */
  onglets: OngletBarreVue[] | null
  /** Avance quand le C# a termine lui-meme un glisser d'onglet (onglet arrache). */
  finsDeGlisse: number
  /** Rien ne recouvre l'accueil (ni ecran, ni affaire) : la maison est l'onglet actif. */
  accueil: boolean
  /** Le code de l'ecran « Paramètres » (scanners, imprimantes) que la roue ouvre. */
  ecranParametres: string
  geste: (g: GesteIle) => void
  plan: GestePlan
}

export function BarreRig({ onglets, finsDeGlisse, accueil, ecranParametres, geste, plan }: ProprietesBarreRig) {
  const agir: GesteAccueil = (nom, valeur) => { geste({ nom, valeur: valeur ?? null }) }
  return (
    <header className="rig-barre" onMouseDown={() => agir('deplacer')}>
      {/* LA MAISON, premier onglet (19/11/2026) : retour a l'accueil, les
          onglets restent ouverts (SessionPlanTravail.AllerALAccueil). Toujours
          la, meme sans onglet : une affaire ouverte n'en a pas. Hors de
          #rig-vonglets et sans data-rig-onglet : elle ne se glisse pas. */}
      <button className={'rig-vonglet rig-vonglet--maison' + (accueil ? ' rig-vonglet--actif' : '')}
              title="Accueil" aria-label="Accueil" aria-current={accueil ? 'page' : undefined}
              onClick={() => plan('accueil')} onMouseDown={arreter}>
        <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2 7.6 8 2.8l6 4.8M3.8 6.3v6.9h3.1V9.8h2.2v3.4h3.1V6.3" fill="none" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round"></path></svg>
      </button>
      {onglets && <Onglets onglets={onglets} finsDeGlisse={finsDeGlisse} plan={plan} />}
      {/* LE « + » au bout des onglets, comme dans Brave (demande de conv-2007,
          rappelee le 19/11/2026) : il ouvre l'accueil, d'ou l'on choisit quoi
          ouvrir, sans fermer les onglets. Toujours la, meme sans onglet. Il a
          la FORME d'un onglet, comme la maison (« pas un bouton rond »,
          19/11/2026) ; sans data-rig-onglet, il ne se glisse pas. */}
      <button className="rig-vonglet rig-vonglet--plus" title="Nouvel onglet : choisir quoi ouvrir depuis l'accueil"
              aria-label="Nouvel onglet" onClick={() => plan('accueil')} onMouseDown={arreter}>
        <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3.25v9.5M3.25 8h9.5" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round"></path></svg>
      </button>
      <div className="rig-fenetre">
        <button className="rig-barre__parametres" title="Paramètres : scanners, imprimantes" aria-label="Paramètres"
                onClick={() => plan('ouvrirCode', ecranParametres)} onMouseDown={arreter}>
          <svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="2.4" fill="none" stroke="currentColor" strokeWidth="1.4"></circle><path d="M8 1.8v2M8 12.2v2M1.8 8h2M12.2 8h2M3.6 3.6l1.4 1.4M11 11l1.4 1.4M3.6 12.4 5 11M11 5l1.4-1.4" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round"></path></svg>
        </button>
        <button className="rig-bouton" aria-haspopup="dialog" title="Échanger avec Jarvitel sur cet écran"
                style={{ display: 'inline-flex', alignItems: 'center', gap: 6, padding: '4px 10px', marginRight: 10,
                         fontSize: '13px', fontWeight: 600, borderRadius: '16px' }}
                onMouseDown={arreter} onClick={() => demanderSignalement(window, 'jarvitel')}>
          <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor"
               strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round">
            <path d="M5 2h6a3 3 0 0 1 3 3v4a3 3 0 0 1-3 3H7l-4 2 .7-2.3A3 3 0 0 1 2 9V5a3 3 0 0 1 3-3Z M5 6h6 M5 8.5h3.5" />
          </svg>
          Jarvitel
        </button>
        <button className="rig-fenetre__bouton" title="Reduire"
                onClick={() => agir('reduire')} onMouseDown={arreter}>{'–'}</button>
        <button className="rig-fenetre__bouton" title="Agrandir"
                onClick={() => agir('agrandir')} onMouseDown={arreter}>{'□'}</button>
        <button className="rig-fenetre__bouton rig-fenetre__bouton--fermer" title="Fermer"
                onClick={() => agir('fermer')} onMouseDown={arreter}>{'✕'}</button>
      </div>
    </header>
  )
}

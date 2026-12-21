// LA BARRE DES ONGLETS de la fenetre RIG, « comme Brave » (19/11/2026) : la
// maison (retour a l'accueil), les onglets des vues ouvertes, le « + » qui
// ouvre l'accueil. Jarvitel vit dans sa propre ligne, juste au-dessus
// (BarreJarvitel.tsx, 14/12/2026), qui porte aussi, a droite, la roue
// « Paramètres » et les trois boutons de la fenetre (BoutonsFenetre.tsx,
// remontes le 14/12/2026, conv-2544). Rien d'autre : la marque, la version, le
// rond de profil et le panneau de reglages en sont partis -- le theme se choisit
// dans les reglages de l'accueil (Entete.tsx), le profil reste a droite du titre
// de l'accueil.
// Un appui sur la barre HORS d'un onglet ou d'un bouton DEPLACE la fenetre.
//
// Deux rappels : « geste » pour la fenetre (SessionAccueil.Agir, Pont/Accueil.cs,
// qui en fait une DemandeAccueil executee par FenetreInterop), « plan » pour
// les onglets (SessionPlanTravail.Agir : activer, fermer, glisser, arracher).

import { arreter, type GesteIle } from '../accueil/types'
import { IconeHaut } from '../accueil/nouveau/illustrationsBarre'
import { StyleDessinsBarre } from '../ecrans/commandesWeb/Illustrations'
import { Onglets } from '../plan/Onglets'
import type { GestePlan, OngletBarreVue } from '../plan/types'

export interface ProprietesBarreRig {
  /** Nul quand aucune vue n'est ouverte : la barre ne garde que ses boutons. */
  onglets: OngletBarreVue[] | null
  /** Avance quand le C# a termine lui-meme un glisser d'onglet (onglet arrache). */
  finsDeGlisse: number
  /** Rien ne recouvre l'accueil (ni ecran, ni affaire) : la maison est l'onglet actif. */
  accueil: boolean
  geste: (g: GesteIle) => void
  plan: GestePlan
}

export function BarreRig({ onglets, finsDeGlisse, accueil, geste, plan }: ProprietesBarreRig) {
  return (
    <header className="rig-barre rig-panneau rig-panneau--groupe" onMouseDown={() => geste({ nom: 'deplacer', valeur: null })}>
      {/* Les couleurs des dessins de la maison, des onglets et du champ Jarvitel, qui l'accompagne
          toujours (Application.tsx) : hors de l'accueil, le theme ne les pose pas (conv-3004). */}
      <StyleDessinsBarre />
      {/* LA MAISON, premier onglet (19/11/2026) : retour a l'accueil, les
          onglets restent ouverts (SessionPlanTravail.AllerALAccueil). Toujours
          la, meme sans onglet : une affaire ouverte n'en a pas. Hors de
          #rig-vonglets et sans data-rig-onglet : elle ne se glisse pas. */}
      <button className={'rig-vonglet rig-vonglet--maison' + (accueil ? ' rig-vonglet--actif' : '')}
              title="Accueil" aria-label="Accueil" aria-current={accueil ? 'page' : undefined}
              onClick={() => plan('accueil')} onMouseDown={arreter}>
        {/* Dessinee pour la barre du haut (illustrationsBarre.tsx, conv-3004). */}
        <IconeHaut cle="Accueil" />
      </button>
      {onglets && <Onglets onglets={onglets} finsDeGlisse={finsDeGlisse} plan={plan} />}
      {/* LE « + » au bout des onglets, comme dans Brave (demande de conv-2007,
          rappelee le 19/11/2026) : il ouvre l'accueil, d'ou l'on choisit quoi
          ouvrir, sans fermer les onglets. Toujours la, meme sans onglet. Il a
          la matiere et le lisere d'un onglet, en galet rond (17/12/2026), un
          vrai cercle depuis le 21/12/2026 (conv-3027, rig-accueil.css) ; sans
          data-rig-onglet, il ne se glisse pas. */}
      <button className="rig-vonglet rig-vonglet--plus" title="Nouvel onglet : choisir quoi ouvrir depuis l'accueil"
              aria-label="Nouvel onglet" onClick={() => plan('accueil')} onMouseDown={arreter}>
        <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3.25v9.5M3.25 8h9.5" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round"></path></svg>
      </button>
    </header>
  )
}

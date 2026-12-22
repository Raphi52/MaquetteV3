// L'ACCUEIL DE RIG. Depuis le 16/12/2026 (conv-2630), deux accueils : le NOUVEAU, en widgets (accueil/nouveau/), que la vue
// porte par defaut, et l'ANCIEN, dessine ici, pour l'agent qui le garde (reglages de l'accueil, « Ancien accueil »).
//
// L'ancien : le menu de gauche (les metiers du greffe) et le plan de
// travail de l'accueil -- entete, recherche, chiffres du jour, grille de tuiles.
//
// Porte en React (lot 1 du plan « finir le passage a React », 19/11/2026)
// depuis le <div class="rig-accueil"> de Components/Pages/Home.razor : meme
// balisage, memes classes CSS (rig-accueil.css inchange), memes morceaux de
// texte. Home.razor monte cette ile avec la vue calculee par SessionAccueil
// (Pont/Accueil.cs) et recoit chaque geste par le rappel « geste » ; un ecran
// ouvert (plan de travail, lot 2) recouvre l'accueil sans le demonter.

import { Chiffres, Proue } from '../accueil/Chiffres'
import { Entete } from '../accueil/Entete'
import { Grille } from '../accueil/Grille'
import { Menu } from '../accueil/Menu'
import { NouvelAccueil } from '../accueil/nouveau/NouvelAccueil'
import { Recherche } from '../accueil/Recherche'
import type { GesteAccueil, GesteIle, VuePlanAccueil } from '../accueil/types'
import type { GestePlan, PaletteVue } from '../plan/types'

export interface ProprietesAccueil {
  vue: VuePlanAccueil
  geste: (g: GesteIle) => void
  /** Le theme choisi : il donne au nouvel accueil son fond et ses couleurs. */
  theme?: string
  /** Un ecran ou un dossier est ouvert par-dessus l'accueil. */
  couvert?: boolean
  /** La palette ouverte depuis la barre de recherche : elle pend sous la barre. */
  palette?: PaletteVue | null
  plan?: GestePlan
  /** Le code de l'ecran des scanners et imprimantes : la boite a outils du nouvel accueil y mene. */
  ecranScanners?: string
}

export function Accueil({ vue, geste, theme = 'clair', couvert = false, palette = null, plan, ecranScanners }: ProprietesAccueil) {
  const agir: GesteAccueil = (nom, valeur) => { geste({ nom, valeur: valeur ?? null }) }
  function revenirAccueil() {
    if (vue.chiffres.deplie !== null) agir('chiffre', vue.chiffres.deplie)
    if (vue.entete.panneauOuvert) agir('fermerPanneauTuiles')
    if (vue.entete.profil?.ouvert) agir('fermerProfil')
    plan?.('accueil')
  }
  if (vue.nouveau) {
    return <NouvelAccueil vue={vue} nouveau={vue.nouveau} theme={theme} couvert={couvert} geste={agir} palette={palette} ecranScanners={ecranScanners} {...(plan ? { plan } : {})} />
  }
  return (
    <div className={'rig-accueil ' + (vue.menuReduit ? 'rig-accueil--menu-reduit' : '')}>
      <Menu menu={vue.menu} reduit={vue.menuReduit} geste={agir} surAccueil={revenirAccueil} />
      {' '}
      <div className="rig-plan">
        {/* La portée donne les couleurs aux deux zones sans filtrer leurs menus. */}
        <div className="rig-plan__tete rig-panneau rig-panneau--groupe">
          <Entete entete={vue.entete} geste={agir} />
          {' '}
          <Recherche geste={agir} palette={palette} {...(plan ? { plan } : {})} />
        </div>
        {' '}
        {vue.comptes.note && <div className="rig-vide" title={vue.comptes.detail ?? undefined}>{vue.comptes.note}</div>}
        <Chiffres vue={vue.chiffres} geste={agir} />
        {vue.proue && <Proue proue={vue.proue} geste={agir} />}
        <Grille tuiles={vue.tuiles} repliee={vue.chiffres.deplie !== null} signal={vue.signal} geste={agir} />
      </div>
    </div>
  )
}

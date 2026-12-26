// L'ECRAN DE PROCEDURE (div.rig-proc) de Components/Pages/Home.razor, porte au
// lot 2 du plan « finir le passage a React » (19/11/2026). Le cadre est
// commun ; chaque procedure a son composant dans src/ecrans/, monte par
// l'aiguillage (Aiguillage.tsx). Les procedures sans ecran dedie tombent sur
// EcranNonMaquette, qui se nomme.
//
// Le cadre ne porte plus rien au-dessus de l'ecran (19/11/2026, conv-2010, a la
// demande de l'utilisateur : « ca prend de la place pour rien ») : ni la ligne
// du titre (etoile, Fermer), ni le bandeau des ecrans voisins du meme sujet.
// L'onglet porte le titre et sa croix ferme l'ecran ; l'etoile reste dans le
// menu de gauche.
//
// `cachee` : l'onglet de cet ecran est ouvert mais ne se montre pas. L'ecran
// reste monte (son etat survit au changement d'onglet, Application.tsx) ; seul
// son cadre sort de la page.
//
// Exception, une ligne fine : l'ecran ouvert DEPUIS UNE AFFAIRE (barre d'actions
// du dossier, 20/11/2026) montre la puce « ← Dossier 004176 SCI DU PARC », qui
// y ramene (geste « retourDossier ») ; fermer son onglet y ramene aussi (C#).
// Dans la fenetre d'un onglet sorti, elle nomme le dossier sans y ramener.
// Sur la meme ligne, un ecran REVENU avec une saisie qui n'etait pas finie le dit
// et propose de repartir a vide (22/12/2026, conv-3074), de meme celui dont la saisie gardee ne se lit plus, ou que le serveur refuse.

import { Component, memo, useLayoutEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react'
import { SaisieCourante, SaisieDeLEcran, montrerSaisie } from '../brouillons'
import { HabitDesListes } from '../composants/ListeModerne'
import { AideTouchesEcran } from '../ecrans/EcranCorrespondances'
import { RelireEcran } from '../provenance'
import { Aiguillage } from './Aiguillage'
import { Reprise } from './Reprise'
import type { GestePlan, ProcVue } from './types'
import { EcranVisible } from './visibilite'

export interface ProprietesProcedure {
  proc: ProcVue
  plan: GestePlan
  cachee?: boolean
  /** La saisie de cet ecran, tenue par la page (ecransGardes.ts) ; absente, le cadre tient la sienne. */
  saisie?: SaisieDeLEcran
  /** Remplace l'ecran revenu par un ecran neuf (fonction stable : Procedure est memoisee). `illisible` : il ne sait pas lire sa saisie gardee. */
  repartir?: (saisie: SaisieDeLEcran, illisible?: boolean) => void
}

/** Un ecran qui casse sur la saisie qu'on lui rend (une version l'a changee) s'ouvre a vide au lieu d'emporter la page. Toute autre erreur
 *  passe, comme avant. */
class LectureDeLaSaisie extends Component<{ relue: () => boolean; vider: () => void; children: ReactNode }, { erreur: unknown }> {
  override state = { erreur: null }
  static getDerivedStateFromError(erreur: unknown) { return { erreur } }
  override componentDidCatch() { this.props.vider() }
  override render() {
    if (this.state.erreur === null) return this.props.children
    if (this.props.relue()) return null
    throw this.state.erreur
  }
}

// memo : un onglet cache garde la meme vue (Application.tsx, garderEcrans) et le
// meme rappel `plan` (useCallback stable) ; il ne se recalcule donc plus a chaque
// vue neuve de l'ecran montre. On ne paie que l'onglet ouvert.
export const Procedure = memo(function Procedure({ proc, plan, cachee = false, saisie, repartir }: ProprietesProcedure) {
  const propre = useRef<SaisieDeLEcran | null>(null)
  const tenue = saisie ?? (propre.current ??= new SaisieDeLEcran())
  const avis = useSyncExternalStore(tenue.abonner, tenue.avis)
  useLayoutEffect(() => (cachee ? undefined : montrerSaisie(tenue)), [cachee, tenue])
  const [lecture, relire] = useState(0)
  const montrerAvis = avis !== null && repartir
  return (
    // display:none en ligne : .rig-proc pose display:flex, qui l'emporterait sur l'attribut hidden.
    <div className="rig-proc" {...(cachee ? { style: { display: 'none' }, 'aria-hidden': true } : {})}>
      {(proc.ecran.dossier || montrerAvis) && (
        <div className="rig-proc__dossier">
          {proc.ecran.dossier?.sortie && (
            <span className="rig-proc__dossier-retour rig-panneau">{'Dossier '}<b>{proc.ecran.dossier.numero}</b>{' '}<span>{proc.ecran.dossier.nom}</span></span>
          )}
          {proc.ecran.dossier && !proc.ecran.dossier.sortie && (
            <button type="button" className="rig-proc__dossier-retour rig-panneau" title="Revenir a l'affaire"
                    onClick={() => plan('retourDossier')}>
              <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M19 12H5"></path><path d="M12 19l-7-7 7-7"></path></svg>
              {'Dossier '}<b>{proc.ecran.dossier.numero}</b>{' '}<span>{proc.ecran.dossier.nom}</span>
            </button>
          )}
          {montrerAvis && (
            <Reprise texte={avis} repartir={() => repartir(tenue)} className="rig-panneau" />
          )}
        </div>
      )}
      <SaisieCourante.Provider value={tenue}>
        <EcranVisible.Provider value={!cachee}>
          <HabitDesListes.Provider value="rig-panneau">
            <RelireEcran.Provider value={() => relire((n) => n + 1)}>
            {repartir
              ? <LectureDeLaSaisie key={lecture} relue={tenue.estRelue} vider={() => repartir(tenue, true)}><Aiguillage proc={proc} plan={plan} /></LectureDeLaSaisie>
              : <Aiguillage key={lecture} proc={proc} plan={plan} />}
            </RelireEcran.Provider>
          </HabitDesListes.Provider>
        </EcranVisible.Provider>
      </SaisieCourante.Provider>
      {/* SOC-027 CA03 : « ? » montre les touches de l'ecran visible, l'ancienne touche de la V2 a cote. */}
      <AideTouchesEcran code={proc.code} actif={!cachee} />
    </div>
  )
})

// LES ONGLETS (esprit navigateur), portes de Components/Pages/Home.razor
// (lot 2 du plan « finir le passage a React », 19/11/2026). Depuis le
// 19/11/2026 (« comme Brave ») ils vivent DANS la barre du haut (BarreRig.tsx) :
// un appui sur un onglet ne doit donc pas deplacer la fenetre.
// Chaque vue ouverte prend un onglet. On les reordonne en les glissant ;
// glisse HORS de la fenetre, un onglet part dans sa PROPRE fenetre (FenetreVue),
// qu'on peut poser sur un second ecran (demande du 17/09/2026). L'agencement
// est retenu d'une session a l'autre (SessionPlanTravail.RetenirAgencement).

import { useEffect } from 'react'
import { arreter } from '../accueil/types'
import { Objet } from '../accueil/nouveau/dessins'
import { cleOnglet, IconeHaut } from '../accueil/nouveau/illustrationsBarre'
import { OBJETS_HORS_MENU } from '../accueil/nouveau/illustrationsDock'
import { objetDe } from '../composants/sujets'
import { ecouterGlisse, finirSuivi, mesurerOnglets } from './glisse'
import type { GestePlan, OngletBarreVue } from './types'

export interface ProprietesOnglets {
  onglets: OngletBarreVue[]
  /** Avance quand le C# a termine lui-meme le geste (onglet arrache) : l'onglet reprend sa place. */
  finsDeGlisse: number
  plan: GestePlan
}

/** Hors du menu, l'onglet d'un dossier montre le dossier (son titre est un nom propre) ; celui d'un ecran, le sujet de son titre (conv-3290). */
const objetHorsMenu = ({ code, libelle }: OngletBarreVue) =>
  code.startsWith('AFFAIRE:') ? 'dossiers-rcs' : OBJETS_HORS_MENU[code] ?? objetDe(libelle) ?? 'feuille'

export function Onglets({ onglets, finsDeGlisse, plan }: ProprietesOnglets) {
  useEffect(() => ecouterGlisse(), [])
  // finirGlisseOnglet de rig-accueil.js : appele quand l'onglet vient de partir dans sa fenetre.
  useEffect(() => { if (finsDeGlisse > 0) finirSuivi() }, [finsDeGlisse])

  return (
    <div className="rig-vonglets" id="rig-vonglets">
      {onglets.map((onglet) => (
        <div className={'rig-vonglet ' + (onglet.actif ? 'rig-vonglet--actif' : '') + ' ' + (onglet.detache ? 'rig-vonglet--sorti' : '') + ' ' + (onglet.glisse ? 'rig-vonglet--glisse' : '')}
             key={onglet.code}
             data-rig-onglet={onglet.code}
             title={onglet.detache ? 'Ouvert dans sa propre fenêtre' : 'Glissez l\'onglet hors de la fenêtre pour le sortir sur un autre écran'}
             onPointerDown={(e) => plan('ongletDebut', { code: onglet.code, x: e.clientX, y: e.clientY, mesure: mesurerOnglets() })}
             // Sans bouton enfonce, le C# n'a rien a faire d'un mouvement (GlisseCode
             // nul) : on ne lui envoie que ceux d'un geste en cours.
             onPointerMove={(e) => { if (e.buttons !== 0) plan('ongletGlisse', { x: e.clientX, y: e.clientY }) }}
             onPointerUp={(e) => plan('ongletFin', { x: e.clientX, y: e.clientY })}
             // La barre deplace la fenetre au mousedown : sur un onglet, ce serait
             // la fenetre qui partirait au lieu de l'onglet.
             onMouseDown={arreter}
             onClick={() => plan('ongletActiver', onglet.code)}>
          {/* Le dessin de l'operation, le meme objet que son bouton de la barre du bas, redessine a 20 px sans rond
              (conv-3004 ; c'etait la lettre du verbe dans une pastille) : son survol nomme l'operation. */}
          {onglet.verbe && (
            <span className="rig-vonglet__verbe" title={onglet.verbe.titre}>
              <IconeHaut cle={cleOnglet(onglet.verbe)} />
            </span>
          )}
          {!onglet.verbe && <span className="rig-vonglet__verbe"><Objet nom={objetHorsMenu(onglet)} classe="rig-dessin-barre" /></span>}
          <span className="rig-vonglet__titre">{onglet.libelle}</span>
          {onglet.detache && <span className="rig-vonglet__sorti" aria-label="sorti dans sa fenêtre">{'↗'}</span>}
          {/* La croix est DESSINEE (le caractere « × » d'avant etait trop fin a
              cote du « + » et de la maison de BarreRig.tsx). Dessin « Fine »,
              choisi par l'utilisateur parmi cinq essais le 19/11/2026 : la plus
              legere, un peu plus fine que le « + ». */}
          <button className="rig-vonglet__fermer" aria-label={'Fermer ' + onglet.libelle}
                  onClick={(e) => { e.stopPropagation(); plan('ongletFermer', onglet.code) }}
                  onPointerDown={(e) => e.stopPropagation()}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M18 6 6 18M6 6l12 12" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round"></path></svg>
          </button>
        </div>
      ))}
    </div>
  )
}

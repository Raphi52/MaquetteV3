// LE MENU DE GAUCHE : les OPERATIONS du terrain (Pont/MenuAccueil.cs).
//
// Chaque operation porte la couleur de son monde (le RCS, le JUDICIAIRE, les
// suivis communs) : on reconnait ou on est avant meme d'avoir lu. Le menu reste
// TOUJOURS visible : reduit, il laisse un rail ou les pastilles de couleur
// restent cliquables ; il ne disparait jamais.
//
// Porte en React (lot 1 du plan « finir le passage a React ») depuis le
// <nav class="rig-menu"> de Home.razor ; la vue (operations visibles pour le
// login, favoris) est calculee par SessionAccueil.

import { useEffect, useRef, useState, useSyncExternalStore } from 'react'
import { chargementEnCours, suivreChargement } from '../pont'
import type { GesteAccueil, MenuVue } from './types'

/** Une passe du reflet sur le filet (animation rig-marque-court de rig-accueil.css). */
const PASSE_DU_FILET_MS = 1200

/**
 * Vrai pendant un chargement, et au moins une passe du reflet apres son debut : la plupart des
 * appels au C# repondent en moins de 200 ms, et un filet calque sur leur seule duree ne se
 * voyait jamais (constate par l'utilisateur le 03/12/2026, « pas de liseré animé »).
 */
function useFiletDeChargement(): boolean {
  const charge = useSyncExternalStore(suivreChargement, chargementEnCours)
  const [prolonge, setProlonge] = useState(false)
  const debut = useRef(0)
  useEffect(() => {
    if (charge) {
      debut.current = Date.now()
      setProlonge(true)
      return
    }
    const reste = PASSE_DU_FILET_MS - (Date.now() - debut.current)
    if (reste <= 0) {
      setProlonge(false)
      return
    }
    const minuteur = setTimeout(() => setProlonge(false), reste)
    return () => clearTimeout(minuteur)
  }, [charge])
  return charge || prolonge
}

export function Menu({ menu, reduit, geste }: { menu: MenuVue, reduit: boolean, geste: GesteAccueil }) {
  const charge = useFiletDeChargement()
  return (
    <nav className="rig-menu">
      <div className="rig-menu__entete">
        {/* LE LOGO (« Filet fantome », /draft conv-2323, 03/12/2026) : le nom seul au repos, « N » sur
            le rail. Son filet n'apparait que pendant un chargement -- un appel au C# en attente --
            et y court au moins une passe. */}
        <div className={'rig-menu__marque' + (charge ? ' rig-menu__marque--charge' : '')}>
          <span className="rig-menu__nom">{reduit ? 'N' : 'NéoRIG'}</span>
          <span className="rig-menu__filet-marque" aria-hidden="true" />
        </div>
        {/* Plus de bouton « « » de repli : retire a la demande de l'utilisateur (03/12/2026),
            le menu reste deplie. */}
      </div>

      {/* FAVORIS : les ecrans etoiles, en haut du menu. Ce groupe ne vient PAS
          du catalogue : son contenu est choisi par l'utilisateur et vit dans
          accueil.json. Tant qu'aucune etoile n'est allumee, il ne prend pas de
          place. L'etoile est un bouton FRERE du lien, jamais imbrique : un
          bouton dans un bouton declencherait les deux gestes. */}
      {menu.favoris.length > 0 && (
        <div className={'rig-menu__groupe rig-menu__groupe--fav ' + (menu.favorisOuverts ? 'rig-menu__groupe--ouvert' : '')}>
          <button className="rig-menu__tete" title="Favoris" onClick={() => geste('favorisOuverts')}>
            <span className="rig-menu__chevron">{'▸'}</span>
            {' '}
            <span className="rig-menu__pastille">{'★'}</span>
            {' '}
            <span className="rig-menu__titre">Favoris</span>
            {' '}
            <span className="rig-menu__compte">{menu.favoris.length}</span>
          </button>
          {menu.favorisOuverts && (
            <ul className="rig-menu__liste">
              {menu.favoris.map((e) => (
                <li key={e.code} className="rig-menu__ligne">
                  <button className={'rig-menu__lien rig-menu__lien--metier ' + (e.actif ? 'rig-menu__lien--actif' : '')}
                          title={e.detail}
                          onClick={() => geste('ouvrir', e.code)}>
                    <span className="rig-menu__quoi">{e.libelle}</span>
                  </button>
                  {' '}
                  <button className="rig-menu__etoile rig-menu__etoile--allumee"
                          title="Retirer des favoris"
                          onClick={() => geste('favori', e.code)}>{'★'}</button>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}

      {/* Les OPERATIONS du terrain (02/12/2026) : le menu n'a plus qu'elles, sous un titre qui les separe des
          favoris. En ACCORDEON (03/12/2026) : un clic sur l'operation (« DCA ») la deplie sur ses ecrans, un
          clic sur un ecran l'ouvre dans SON onglet de la barre du haut (Pont/MenuAccueil.cs). Repliee, la tete
          d'une operation dont un ecran est montre garde sa couleur : on sait ou l'on est sans deplier. */}
      {menu.moments.length > 0 && <div className="rig-menu__rubrique">Mes opérations</div>}
      {menu.moments.map((moment) => (
        <div key={moment.titre}
             className={'rig-menu__groupe rig-menu__groupe--' + moment.teinte + (moment.ouvert ? ' rig-menu__groupe--ouvert' : '')}>
          <button className={'rig-menu__tete' + (moment.actif && !moment.ouvert ? ' rig-menu__tete--actif' : '')}
                  title={moment.titre} aria-expanded={moment.ouvert}
                  onClick={() => geste('moment', moment.titre)}>
            <span className="rig-menu__chevron">{'▸'}</span>
            {' '}
            <span className="rig-menu__pastille">{moment.signe}</span>
            {' '}
            <span className="rig-menu__titre">{moment.titre}</span>
            {' '}
            <span className="rig-menu__compte">{moment.compte}</span>
          </button>
          {moment.ouvert && (
            <ul className="rig-menu__liste">
              {moment.ecrans.map((e) => (
                <li key={e.code} className="rig-menu__ligne">
                  {/* Le code technique n'est JAMAIS affiche : il reste l'identifiant interne, l'agent lit le besoin. */}
                  <button className={'rig-menu__lien rig-menu__lien--metier ' + (e.actif ? 'rig-menu__lien--actif' : '')}
                          title={e.detail} aria-current={e.actif ? 'page' : undefined}
                          onClick={() => geste('ouvrir', e.code)}>
                    <span className="rig-menu__quoi">{e.libelle}</span>
                  </button>
                  {' '}
                  <button className={'rig-menu__etoile ' + (e.favori ? 'rig-menu__etoile--allumee' : '')}
                          title={e.favori ? 'Retirer des favoris' : 'Mettre en favori'}
                          onClick={() => geste('favori', e.code)}>{e.favori ? '★' : '☆'}</button>
                </li>
              ))}
            </ul>
          )}
        </div>
      ))}
    </nav>
  )
}

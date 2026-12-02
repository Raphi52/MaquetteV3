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

import type { GesteAccueil, MenuVue } from './types'

export function Menu({ menu, reduit, geste }: { menu: MenuVue, reduit: boolean, geste: GesteAccueil }) {
  return (
    <nav className="rig-menu">
      <div className="rig-menu__entete">
        <button className="rig-menu__replier" onClick={() => geste('menu')}
                title={reduit ? 'Deployer le menu' : 'Reduire le menu'}>
          {reduit ? '»' : '«'}
        </button>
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
          favoris. Une operation (« DCA ») est un seul menu : un clic ouvre SON ecran, ou ses ecrans sont des
          onglets (Pont/MenuAccueil.cs, VuesDesOperations). Elle ne se deplie pas, et n'a donc pas de chevron. */}
      {menu.moments.length > 0 && <div className="rig-menu__rubrique">Mes opérations</div>}
      {menu.moments.map((moment) => (
        <div key={moment.titre} className={'rig-menu__groupe rig-menu__groupe--' + moment.teinte}>
          <button className={'rig-menu__tete' + (moment.actif ? ' rig-menu__tete--actif' : '')} title={moment.titre}
                  aria-current={moment.actif ? 'page' : undefined}
                  onClick={() => geste('ouvrir', moment.operation)}>
            <span className="rig-menu__pastille">{moment.signe}</span>
            {' '}
            <span className="rig-menu__titre">{moment.titre}</span>
            {' '}
            <span className="rig-menu__compte">{moment.compte}</span>
          </button>
        </div>
      ))}
    </nav>
  )
}

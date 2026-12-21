// LE MENU DE GAUCHE : les OPERATIONS du terrain (Pont/MenuAccueil.cs).
//
// « PILULE + COMPTEUR » (/draft conv-2352, 03/12/2026) : un menu EPURE, sur le modele de la liste
// d'amis jointe par l'utilisateur. Plus de gros bloc dore sur l'operation ouverte, plus de capitales
// espacees ni de carre de couleur : l'ecran montre se marque d'un gris discret. En tete, deux onglets
// en pilule, « Tout » et « Favoris N », puis la recherche des ecrans. Le menu reste TOUJOURS visible :
// reduit, il laisse un rail ou les pastilles de couleur restent cliquables ; il ne disparait jamais.
//
// Porte en React (lot 1 du plan « finir le passage a React ») depuis le
// <nav class="rig-menu"> de Home.razor ; la vue (operations visibles pour le
// login, favoris, onglet montre) est calculee par SessionAccueil.

import { useState, type KeyboardEvent, type ReactNode } from 'react'
import type { EntreeVue, GesteAccueil, MenuVue } from './types'
import { IconeMenu } from './IconeMenu'

/** Le texte compare par la recherche : sans casse ni accents (« edition » trouve « Édition »). */
function plat(texte: string): string {
  return texte.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
}

/** Le chevron d'une operation : il pointe a droite et tourne vers le bas quand elle est depliee. */
function Chevron() {
  return (
    <span className="rig-menu__chevron" aria-hidden="true">
      <svg width="12" height="12" viewBox="0 0 24 24"><path d="M9 6l6 6-6 6" /></svg>
    </span>
  )
}

/** Le refus de RIG v2 pour un ecran interdit (FORM_ACCUEIL._ExecuteProcessusFromMenu) : le meme que DroitsDuMenu.Refus cote C#. */
export const refus = (code: string) => `Vous n'êtes pas autorisé à exécuter le processus '${code}'.`

/** Ce que le clic sur une entree envoie (geste « ouvrir », Pont/Accueil.cs) : son code ; une entree a groupe (« Ordonnances du
 *  juge-commissaire », EntreeMenu.Groupe) envoie aussi son operation, et son ecran s'ouvre filtre sur ce groupe (plan-2e5c5f29, lot 1). */
export const ouvrirEntree = (ecran: { code: string, groupe?: string | null }, operation?: string) =>
  ecran.groupe && operation ? { code: ecran.code, operation } : ecran.code

/** Un ecran : un clic l'ouvre dans SON onglet de la barre du haut. L'etoile est un bouton FRERE du
 *  lien, jamais imbrique : un bouton dans un bouton declencherait les deux gestes.
 *  TRA-019 : un ecran que l'agent n'a pas le droit d'ouvrir reste au menu, grise, comme dans RIG v2 ; le clic remonte quand meme et le
 *  pont le refuse avec le message de RIG v2 (Pont/ChiffresAccueil.cs, PeutOuvrir). */
function Ligne({ ecran, favori, devant, interdite, geste, operation }: {
  ecran: Omit<EntreeVue, 'favori'>, favori: boolean, devant?: ReactNode, interdite: boolean, geste: GesteAccueil
  /** L'operation ou la ligne est montree : une entree a groupe la renvoie avec son code (ouvrirEntree). */
  operation?: string
}) {
  return (
    <li className="rig-menu__ligne">
      {/* Le code technique n'est JAMAIS affiche : il reste l'identifiant interne, l'agent lit le besoin. */}
      <button className={'rig-menu__lien rig-menu__lien--metier ' + (ecran.actif ? 'rig-menu__lien--actif' : '') + (interdite ? ' rig-menu__lien--interdit' : '')}
              title={interdite ? refus(ecran.code) : ecran.detail} aria-current={ecran.actif ? 'page' : undefined}
              aria-disabled={interdite ? 'true' : undefined} style={interdite ? { opacity: 0.5 } : undefined}
              onClick={() => geste('ouvrir', ouvrirEntree(ecran, operation))}>
        {devant}
        <IconeMenu ecran={ecran.code} />
        <span className="rig-menu__quoi">{ecran.libelle}</span>
      </button>
      {' '}
      <button className={'rig-menu__etoile ' + (favori ? 'rig-menu__etoile--allumee' : '')}
              title={favori ? 'Retirer des favoris' : 'Mettre en favori'}
              onClick={() => geste('favori', ecran.code)}>{favori ? '★' : '☆'}</button>
    </li>
  )
}

export function Menu({ menu, reduit, geste, surAccueil }: {
  menu: MenuVue, reduit: boolean, geste: GesteAccueil, surAccueil?: () => void
}) {
  const [cherche, setCherche] = useState('')
  const q = plat(cherche.trim())
  const surFavoris = menu.favorisOuverts
  const trouve = (e: { libelle: string, detail: string }, operation: string) =>
    q === '' || plat(`${e.libelle} ${e.detail} ${operation}`).includes(q)
  /** L'operation d'un favori (sa lettre, sa teinte) : celle de son entree sans groupe, sinon la premiere ou l'ecran se range. */
  const operationDe = (code: string) => {
    const ecran = menu.ecrans.find((e) => e.code === code && !e.groupe) ?? menu.ecrans.find((e) => e.code === code)
    return ecran && menu.moments.find((m) => m.titre === ecran.operation)
  }

  // Ce que montre l'onglet, filtre par la recherche. Une recherche sur « Tout » parcourt TOUS les
  // ecrans (menu.ecrans), operations repliees comprises, et les montre sous leur operation.
  const favoris = menu.favoris.filter((f) => trouve(f, operationDe(f.code)?.titre ?? ''))
  const trouves = q === '' ? [] : menu.moments
    .map((m) => ({ m, ecrans: menu.ecrans.filter((e) => e.operation === m.titre && trouve(e, m.titre)) }))
    .filter((g) => g.ecrans.length > 0)
  const premier = surFavoris ? favoris[0]?.code : trouves[0]?.ecrans[0] && ouvrirEntree(trouves[0].ecrans[0], trouves[0].m.titre)
  const interdite = (code: string) => menu.interdites.includes(code)

  function touche(ev: KeyboardEvent<HTMLInputElement>) {
    if (ev.key === 'Escape') setCherche('')
    else if (ev.key === 'Enter' && q !== '' && premier) geste('ouvrir', premier)
  }

  function revenirAccueil() {
    setCherche('')
    surAccueil?.()
  }

  return (
    <nav className="rig-menu rig-panneau">
      <div className="rig-menu__entete">
        {/* LE LOGO Seal « Médaillon vertical » (/draft conv-2394, 06/12/2026) :
            grand cachet à double anneau perlé au-dessus de « — SEAL — » en capitales
            espacées (cachet seul sur le rail réduit). Clic -> retour à l'accueil ;
            survol de l'en-tête -> pastille discrète pour replier/déplier le rail. */}
        <button type="button" className="rig-menu__marque"
                title="Revenir à l'accueil" aria-label="Seal — Revenir à l'accueil"
                onClick={revenirAccueil}>
          <span className="rig-menu__identite">
            <img className="rig-menu__sceau" src="logo/seal.svg" alt={reduit ? 'Seal' : ''} draggable={false} />
            {!reduit && (
              <span className="rig-menu__titre-marque">
                <span className="rig-menu__trait" aria-hidden="true" />
                <span className="rig-menu__nom">SEAL</span>
                <span className="rig-menu__trait" aria-hidden="true" />
              </span>
            )}
          </span>
        </button>
        <button type="button" className="rig-menu__replier"
                title={reduit ? 'Déplier le menu' : 'Replier le menu en rail'}
                aria-label={reduit ? 'Déplier le menu' : 'Replier le menu en rail'}
                onClick={() => geste('menu')}>
          <svg width="12" height="12" viewBox="0 0 24 24" aria-hidden="true">
            {reduit
              ? <path d="M9 6l6 6-6 6" />
              : <path d="M15 6l-6 6 6 6" />}
          </svg>
        </button>
      </div>

      {/* LES ONGLETS : « Tout » (les operations) et « Favoris » (les ecrans etoiles, leur nombre a cote).
          L'onglet montre est tenu par la session (`favorisOuverts`, que le geste du meme nom bascule) :
          il reste le meme au retour sur l'accueil. */}
      <div className="rig-menu__onglets" role="tablist">
        <button role="tab" aria-selected={!surFavoris}
                className={'rig-menu__onglet' + (surFavoris ? '' : ' rig-menu__onglet--actif')}
                onClick={() => { if (surFavoris) geste('favorisOuverts') }}>
          <span className="rig-menu__onglet-libelle">Tout</span>
        </button>
        <button role="tab" aria-selected={surFavoris}
                className={'rig-menu__onglet' + (surFavoris ? ' rig-menu__onglet--actif' : '')}
                onClick={() => { if (!surFavoris) geste('favorisOuverts') }}>
          <span className="rig-menu__onglet-libelle">
            Favoris
            {menu.favoris.length > 0 && <> <span className="rig-menu__onglet-compte">{menu.favoris.length}</span></>}
          </span>
        </button>
      </div>

      {/* LA RECHERCHE des ecrans de l'onglet montre : Entree ouvre le premier trouve, Echap efface. */}
      <label className="rig-menu__cherche">
        <svg width="13" height="13" viewBox="0 0 24 24" aria-hidden="true">
          <circle cx="11" cy="11" r="7" /><path d="M16.5 16.5L21 21" />
        </svg>
        <input type="text" value={cherche} placeholder="Rechercher un écran" aria-label="Rechercher un écran"
               onChange={(ev) => setCherche(ev.target.value)} onKeyDown={touche} />
      </label>
      {menu.refus && <p className="rig-menu__vide" role="alert">{menu.refus}</p>}

      {surFavoris ? (
        favoris.length > 0 ? (
          <ul className="rig-menu__liste rig-menu__liste--favoris">
            {favoris.map((f) => {
              const op = operationDe(f.code)
              // La lettre de l'operation, a sa teinte : celle-ci vient de la classe de groupe du theme.
              const lettre = (
                <span className={'rig-menu__lettre' + (op ? ' rig-menu__groupe--' + op.teinte : '')} aria-hidden="true">
                  {op?.signe}
                </span>
              )
              return <Ligne key={f.code} ecran={f} favori devant={lettre} interdite={interdite(f.code)} geste={geste} />
            })}
          </ul>
        ) : (
          <p className="rig-menu__vide">
            {menu.favoris.length > 0 ? 'Aucun favori ne correspond.' : 'Aucun favori : l’étoile d’un écran l’ajoute ici.'}
          </p>
        )
      ) : q !== '' ? (
        trouves.length > 0 ? trouves.map(({ m, ecrans }) => (
          <div key={m.titre} className={'rig-menu__groupe rig-menu__groupe--' + m.teinte + ' rig-menu__groupe--ouvert'}>
            <div className="rig-menu__tete">
              <Chevron />
              <IconeMenu operation={m.titre} />
              <span className="rig-menu__titre">{m.titre}</span>
              <span className="rig-menu__compte">{ecrans.length}</span>
            </div>
            <ul className="rig-menu__liste">
              {ecrans.map((e) => <Ligne key={e.code} ecran={e} favori={e.favori} interdite={interdite(e.code)} geste={geste} operation={m.titre} />)}
            </ul>
          </div>
        )) : <p className="rig-menu__vide">Aucun écran ne correspond.</p>
      ) : (
        /* Les OPERATIONS du terrain, en ACCORDEON : un clic sur l'operation (« DCA ») la deplie sur ses
           ecrans, un clic sur un ecran l'ouvre dans SON onglet de la barre du haut (Pont/MenuAccueil.cs).
           Repliee, la tete d'une operation dont un ecran est montre l'ecrit en clair : on sait ou l'on
           est sans deplier. La pastille de couleur ne se voit plus que sur le rail reduit. */
        menu.moments.map((moment) => (
          <div key={moment.titre}
               className={'rig-menu__groupe rig-menu__groupe--' + moment.teinte + (moment.ouvert ? ' rig-menu__groupe--ouvert' : '')}>
            <button className={'rig-menu__tete' + (moment.actif && !moment.ouvert ? ' rig-menu__tete--actif' : '')}
                    title={moment.titre} aria-expanded={moment.ouvert}
                    onClick={() => geste('moment', moment.titre)}>
              <Chevron />
              {' '}
              <span className="rig-menu__pastille">{moment.signe}</span>
              <IconeMenu operation={moment.titre} />
              {' '}
              <span className="rig-menu__titre">{moment.titre}</span>
              {' '}
              <span className="rig-menu__compte">{moment.compte}</span>
            </button>
            {moment.ouvert && (
              <ul className="rig-menu__liste">
                {moment.ecrans.map((e) => <Ligne key={e.code} ecran={e} favori={e.favori} interdite={interdite(e.code)} geste={geste}
                                                 operation={moment.titre} />)}
              </ul>
            )}
          </div>
        ))
      )}
    </nav>
  )
}

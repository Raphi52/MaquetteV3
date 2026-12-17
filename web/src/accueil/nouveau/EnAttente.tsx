// « 406 DOSSIERS ATTENDENT » : le total de l'accueil ouvre la liste de tout ce qui attend, famille par famille. Certains types
// n'ont pas d'ecran dans le dock (notifications, erreurs d'envoi) : c'est ici qu'on les trouve.
//
// Les comptes viennent de la base du greffe (Pont/ComptesAlertes.cs). Pas encore lus, ou le serveur ne repond pas : la note
// prend la place du total. Lus en partie, ou il y a un moment : elle le dit a cote.

import type { ComptesVue, NouvelAccueilVue } from '../types'
import { insecable, somme, TEINTE_ETAT, totalEnAttente, type Action } from './operations'
import { Menu } from './Widgets'

export function EnAttente({ vue, comptes, agir }: { vue: NouvelAccueilVue, comptes: ComptesVue, agir: (a: Action) => void }) {
  const note = comptes.note && <small title={comptes.detail ?? undefined}>{comptes.note}</small>
  if (!comptes.connus) return <h1>{note}</h1>
  const total = totalEnAttente(vue), texte = <><b>{total}</b> {total > 1 ? 'dossiers attendent' : 'dossier attend'}</>
  if (!total) return <h1>{texte}{note}</h1>
  return (
    <h1>
      <Menu classe="na-total" titre="Voir tout ce qui attend" libelle={texte}>
        {(fermer) => (
          <span className="na-attente">
            {vue.familles.map((f) => (
              <section key={f.code}>
                <strong>{f.nom}<b>{somme(f.attentes)}</b></strong>
                {f.attentes.map((a) => (
                  <button key={a.id} type="button" className={`na-${TEINTE_ETAT[a.gravite]}`} onClick={() => { fermer(); agir({ geste: 'alerte', valeur: a.id }) }}><i /><span>{insecable(a.nom)}</span><b>{a.nombre}</b></button>
                ))}
              </section>
            ))}
          </span>
        )}
      </Menu>
      {note}
    </h1>
  )
}

// Les PARAMETRES EN ROUGE d'un Etat (lot 15 du plan-0b5d53ce, 04/12/2026 ; decision du chef : la forme qu'un lot utilise recoit le
// mecanisme du lot 1). Ecran vise : « Édition des tarifs » (PROC_ARTEDITTARIF) -- EcrivainEditionTarifs refuse un parametre par son
// libelle (« Type d'état » hors de la liste de RIG v2). « Visualiser » refuse : CE parametre en rouge (aria-invalid) avec son
// message ; jumeau : un refus sur un autre parametre ne le rougit pas ; le saisir de nouveau retire le rouge.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { premiereDonnee } from '../../test/cellules'

afterEach(() => { cleanup(); retirerFauxPont() })

const TypeEtat = 'Type d’état', Type = 'Type', Principaux = 'Principaux'
const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_TARIF', titre: 'Tarifs test', forme: 'Etat', sujet: 'articles', recherche: 'Rechercher…', criteres: [],
  valider: 'Visualiser', rang: 6,
  etats: [{ code: 'Validee', libelle: 'Au tarif', icone: 'validee' }],
  groupes: [Principaux], marches: [], gestes: ['Visualiser'], lignes: [], sections: [],
  parametres: [
    { libelle: Type, type: 'Liste', options: ['Tous', 'Principaux', 'Titres'] },
    { libelle: TypeEtat, type: 'Liste', options: ['Nomenclature', 'Processus - Articles', 'Articles - Processus'] },
  ],
  colonnes: [{ libelle: 'Article', type: 'Texte', options: [] }, { libelle: 'TTC', type: 'Montant', options: [] }],
}
const ligne: LigneEcranVue = { nom: '26-1', precisions: 'principal', groupe: Principaux, etat: 'Validee', faites: [], id: '42', valeurs: ['26-1', '39.42'] }
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] })
const motif = '« Type d’état » : Nomenclature, Processus - Articles, Articles - Processus (les types d’états de RIG v2), « Tarif complet » saisi.'
const refus = (champ: string) => ({ fait: false, message: motif, sansEcrivain: false, ids: [], erreurs: [{ champ, message: motif }] })

const parametre = (c: HTMLElement, libelle: string) => c.querySelector(`aside [aria-label="${libelle}"]`) as HTMLSelectElement | null
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)

async function visualiserRefuse(reponse: unknown) {
  installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Geste': () => reponse })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(premiereDonnee(container)?.textContent).toContain('26-1'))
  fireEvent.change(parametre(container, TypeEtat)!, { target: { value: 'Processus - Articles' } })
  fireEvent.click(bouton(container, 'Visualiser')!)
  return container
}

describe('Etat : un parametre que l’ecrivain refuse passe en rouge', () => {
  it('« Type d’état » refusé : ce paramètre en rouge avec son message ; le saisir de nouveau retire le rouge', async () => {
    const c = await visualiserRefuse(refus(TypeEtat))
    await waitFor(() => expect(parametre(c, TypeEtat)!.getAttribute('aria-invalid')).toBe('true'))
    expect(c.querySelector('aside')!.textContent).toContain(motif)
    expect(parametre(c, Type)!.getAttribute('aria-invalid')).toBeNull()
    fireEvent.change(parametre(c, TypeEtat)!, { target: { value: 'Nomenclature' } })
    expect(parametre(c, TypeEtat)!.getAttribute('aria-invalid')).toBeNull()
  })

  it('jumeau : un refus sur un autre paramètre ne rougit pas « Type d’état »', async () => {
    const c = await visualiserRefuse(refus(Type))
    await waitFor(() => expect(parametre(c, Type)!.getAttribute('aria-invalid')).toBe('true'))
    expect(parametre(c, TypeEtat)!.getAttribute('aria-invalid')).toBeNull()
  })
})

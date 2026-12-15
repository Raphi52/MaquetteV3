// LES TOTAUX D'UN ETAT (repasse du lot 46, 11/12/2026, demande du chef du plan-0b5d53ce) : le bas d'un Etat totalise ses colonnes Montant
// et Nombre (FormeEtat.tsx), SAUF celles que le descripteur marque sans total (ChampEcran.SansTotal, Pont/EcransGeneres/Descripteur.cs).
// Statistiques d'Expresso (PROC_STATS) affichait « Total moyenne 79,04 € » et « Total plus gros 1 489,91 € » : additionner des moyennes ou
// des maxima n'a aucun sens (capture du lot 26, 23-stats-octobre-2002.png). Jumeau : Nombre et Montant de la meme grille gardent leur total.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { montant } from '../../composants/ListeModerne'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur = {
  code: 'PROC_STATS', titre: 'Statistiques', forme: 'Etat', sujet: 'statistiques', recherche: 'Rechercher…',
  criteres: [], valider: 'Imprimer', rang: 5,
  etats: [{ code: 'Validee', libelle: 'Mouvements', icone: 'validee' }],
  groupes: ['Encaissements'], marches: [], sections: [],
  colonnes: [
    { libelle: 'Ligne', type: 'Texte' }, { libelle: 'Nombre', type: 'Nombre' }, { libelle: 'Montant', type: 'Montant' },
    { libelle: 'Moyenne', type: 'Montant', sansTotal: true }, { libelle: 'Plus gros', type: 'Montant', sansTotal: true },
    { libelle: 'Plus petit', type: 'Montant', sansTotal: true },
  ],
  parametres: [], gestes: ['Imprimer'], lignes: [],
} as unknown as DescripteurEcranVue

const ligne = (nom: string, valeurs: string[]): LigneEcranVue =>
  ({ nom, precisions: '', groupe: 'Encaissements', etat: 'Validee', faites: [], id: nom, valeurs: [nom, ...valeurs] }) as LigneEcranVue
const base = (lignes: LigneEcranVue[]): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })
const lignes = [ligne('Chèque', ['10', '1000', '100', '400', '20']), ligne('Espèces', ['5', '250', '50', '90', '10'])]
const totaux = (c: HTMLElement) => [...c.querySelectorAll('.rig-eg-total')].map((t) => t.textContent)

describe('Etat : les totaux du bas de la grille', () => {
  it('une colonne sans total (Moyenne, Plus gros, Plus petit) n’a pas de total ; Nombre et Montant gardent le leur', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base(lignes), 'EcranGenere.Chercher': () => base(lignes) })
    const { container: c } = render(<EcranGenere descripteur={descripteur} />)
    await waitFor(() => expect(totaux(c)).toHaveLength(2))
    expect(totaux(c)).toEqual(['Total nombre 15', `Total montant ${montant(1250)}`])
  })

  it('jumeau : sans marqueur, la même colonne Montant est totalisée', async () => {
    const sansMarqueur = { ...descripteur, colonnes: descripteur.colonnes.map((col) => ({ ...col, sansTotal: false })) } as DescripteurEcranVue
    installerFauxPont({ 'EcranGenere.Lignes': () => base(lignes), 'EcranGenere.Chercher': () => base(lignes) })
    const { container: c } = render(<EcranGenere descripteur={sansMarqueur} />)
    await waitFor(() => expect(totaux(c)).toHaveLength(5))
    expect(totaux(c).map((t) => t!.split(' ').slice(0, 2).join(' ')))
      .toEqual(['Total nombre', 'Total montant', 'Total moyenne', 'Total plus', 'Total plus'])
  })
})

// LE GESTE MIS EN AVANT VAUT POUR LA SELECTION (lot 6 du plan-2e5c5f29, 22/12/2026). Sur « Injonctions comptes annuels » (PROC_DCA_INJ),
// une seule « Ordonnance à facturer » cochee, la barre de selection mettait en avant « Générer les injonctions » -- le premier geste de
// l'ecran, que l'ecrivain refuse sur cette ligne (EcrivainInjonctionsComptesAnnuels : « Seul un dossier à enjoindre s'enjoint ») -- et non
// « Facturer les ordonnances ». Chaque geste de cet ecran vise un seul genre de ligne (descripteur : groupesGestes, Pont/EcransGeneres/
// Surveiller.cs) : l'autre est grise avec sa raison, la barre met en avant celui qui vaut. Un ecran qui ne declare pas de groupes garde sa
// regle (le premier geste), meme quand ce geste est grise par l'etat de la ligne.
//
// L'entree qui ferait echouer ce test si la correction etait fausse : la seule ligne « Ordonnance à facturer » (instance:487764) cochee --
// avec la regle d'avant (fort = premier geste, l'etat seul decide), « Générer les injonctions » y est mis en avant et cliquable.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const GENERER = 'Générer les injonctions', FACTURER = 'Facturer les ordonnances'

// Le descripteur de PROC_DCA_INJ (Pont/EcransGeneres/Surveiller.cs), reduit a ce que le test lit.
const injonctions: DescripteurEcranVue = {
  code: 'PROC_DCA_INJ', titre: 'Injonctions comptes annuels', forme: 'File', sujet: 'dépôts de comptes annuels', recherche: 'Rechercher…',
  criteres: [], valider: GENERER, gestes: [GENERER, FACTURER], rang: 5,
  etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
          { code: 'Validee', libelle: 'Déposée', icone: 'validee' }],
  groupes: ['Relance restée sans effet', 'Injonction à suivre', 'Ordonnance à facturer'], marches: [], sections: [], colonnes: [], lignes: [],
  parametres: [],
  groupesGestes: { [GENERER]: ['Relance restée sans effet'], [FACTURER]: ['Ordonnance à facturer'] },
}
const relance: LigneEcranVue = { nom: 'ALPHA SERVICES SARL', precisions: '1 exercice à enjoindre', groupe: 'Relance restée sans effet',
                                 etat: 'AFaire', faites: [], id: 'dossier:1800601' }
const ordonnance: LigneEcranVue = { nom: 'SAS HALIO INVEST', precisions: 'Ordonnance OPDCAASTRE · rôle 2025OP06268 · à facturer',
                                    groupe: 'Ordonnance à facturer', etat: 'AFaire', faites: [0, 1, 2], id: 'instance:487764' }

/** Les boutons de la barre de selection, par libelle. */
function barre(c: HTMLElement): Map<string, HTMLButtonElement> {
  const b = c.querySelector('[role="toolbar"][aria-label="Actions sur la sélection"]')
  expect(b).not.toBeNull()
  return new Map([...b!.querySelectorAll('button')].map((x) => [x.textContent ?? '', x]))
}
const fort = (b: HTMLButtonElement | undefined) => b?.className.includes('rig-lm-selection__action--fort') ?? false

async function cocher(d: DescripteurEcranVue, lignes: LigneEcranVue[], cochees: string[]) {
  installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] }) })
  const { container } = render(<EcranGenere descripteur={d} />)
  await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]').length).toBe(lignes.length))
  const cases = [...container.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')]
  for (const nom of cochees) fireEvent.click(cases[lignes.findIndex((l) => l.nom === nom)]!)
  return barre(container)
}

describe('barre de sélection : le geste mis en avant vaut pour les lignes cochées', () => {
  it('une seule « Ordonnance à facturer » cochée : « Facturer les ordonnances » en avant, « Générer les injonctions » grisé avec sa raison', async () => {
    const b = await cocher(injonctions, [relance, ordonnance], [ordonnance.nom])
    expect(fort(b.get(FACTURER))).toBe(true)
    expect(b.get(FACTURER)!.disabled).toBe(false)
    expect(fort(b.get(GENERER))).toBe(false)
    expect(b.get(GENERER)!.disabled).toBe(true)
    expect(b.get(GENERER)!.title).toContain('« Relance restée sans effet »')
  })

  it('jumeau : une seule relance cochée : « Générer les injonctions » en avant, « Facturer les ordonnances » grisé', async () => {
    const b = await cocher(injonctions, [relance, ordonnance], [relance.nom])
    expect(fort(b.get(GENERER))).toBe(true)
    expect(b.get(GENERER)!.disabled).toBe(false)
    expect(fort(b.get(FACTURER))).toBe(false)
    expect(b.get(FACTURER)!.disabled).toBe(true)
    expect(b.get(FACTURER)!.title).toContain('« Ordonnance à facturer »')
  })

  it('les deux genres cochés : chaque geste vaut pour les siennes, le premier reste en avant', async () => {
    const b = await cocher(injonctions, [relance, ordonnance], [relance.nom, ordonnance.nom])
    expect(fort(b.get(GENERER))).toBe(true)
    expect(b.get(GENERER)!.disabled).toBe(false)
    expect(b.get(FACTURER)!.disabled).toBe(false)
  })

  it('un écran sans groupes déclarés garde sa règle : le premier geste en avant, même grisé par l’état de la ligne', async () => {
    // PROC_FIMP (Pont/EcransGeneres/ExpressoClients.cs) : « Lettres de relance » vaut aussi pour une facture « Validee », le premier non.
    const fimp: DescripteurEcranVue = {
      ...injonctions, code: 'PROC_FIMP', gestes: ['Abaisser le niveau de relance des factures cochées', 'Lettres de relance'],
      valider: 'Lettres de relance', groupes: ['Factures'], groupesGestes: {},
      etatsGestes: { 'Lettres de relance': ['AFaire', 'EnCours', 'Validee'] },
    }
    const facture: LigneEcranVue = { nom: 'Facture 26-000001', precisions: '', groupe: 'Factures', etat: 'Validee', faites: [], id: 'f:1' }
    const b = await cocher(fimp, [facture], [facture.nom])
    expect(fort(b.get('Abaisser le niveau de relance des factures cochées'))).toBe(true)
    expect(b.get('Abaisser le niveau de relance des factures cochées')!.disabled).toBe(true)
    expect(fort(b.get('Lettres de relance'))).toBe(false)
  })
})

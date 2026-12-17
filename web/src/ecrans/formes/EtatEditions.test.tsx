// L'ETAT POSE ET SON APERCU (lot 54 du plan-0b5d53ce, 12/12/2026). Ecran vise : « Édition des tarifs » (PROC_ARTEDITTARIF) -- RIG v2 affiche
// l'etat a l'ecran quand l'agent clique « Visualiser » (frmEditionTarif.frm:230-276, FrmCrystal). La V3 le pose dans la file des editions et
// l'ecrivain le rend (ResultatGeste.Editions) : l'Etat montre le tableau des editions sous le message, dont « Visualiser » ouvre l'apercu
// (ApercuEtatV2.cs). Mesure : capture b13 du lot 54, « placé dans la file des éditions » sans aucun tableau. Jumeau : un geste sans edition
// n'en montre aucun. Et le bandeau d'un refus : un motif qui ne recopie pas le message des champs reste tel quel (motifDuRefus).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { premiereDonnee } from '../../test/cellules'

afterEach(() => { cleanup(); retirerFauxPont() })

const Principaux = 'Principaux'
const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_TARIFS', titre: 'Édition test', forme: 'Etat', sujet: 'articles du tarif', recherche: 'Rechercher…', criteres: [],
  valider: 'Visualiser', rang: 5,
  etats: [{ code: 'Validee', libelle: 'Tarif', icone: 'validee' }],
  groupes: [Principaux], marches: [], gestes: ['Visualiser'], lignes: [], sections: [],
  parametres: [{ libelle: 'Type d’état', type: 'Texte', options: [] }],
  colonnes: [{ libelle: 'Article', type: 'Texte', options: [] }, { libelle: 'TTC', type: 'Montant', options: [] }],
}
const ligne: LigneEcranVue = { nom: '101', precisions: 'Acte de greffe', groupe: Principaux, etat: 'Validee', faites: [], id: '101', valeurs: ['101', '1.56'] }
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] })
const titre = 'Edition du tarif en vigueur le 12/12/2026'
const pose = (editions: unknown[]) => ({
  fait: true, message: `${titre} : 1 article, 1,56 € TTC, placé dans la file des éditions.`, sansEcrivain: false, ids: ['77'], editions,
})

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].filter((b) => b.textContent === texte)
const tableau = (c: HTMLElement) => c.querySelector('table[aria-label="Éditions mises dans la file"]')

async function visualiser(reponse: unknown) {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Geste': () => reponse })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(premiereDonnee(container)?.textContent).toContain('101'))
  fireEvent.click(bouton(container, 'Visualiser')[0]!)
  return { container, pont }
}

describe('Etat : l’état posé se montre sous le message, et s’ouvre', () => {
  it('« Visualiser » pose l’état : le tableau des éditions le montre, avec « Visualiser » pour l’ouvrir', async () => {
    const { container } = await visualiser(pose([{ document: titre, destinataire: '', file: '', etat: 'Produite', idEdition: 77, produite: true }]))
    await waitFor(() => expect(tableau(container)).not.toBeNull())
    expect(tableau(container)!.textContent).toContain(titre)
    // Le geste de l'Etat ET l'ouverture de l'etat pose portent le meme mot que RIG v2.
    expect(bouton(tableau(container) as HTMLElement, 'Visualiser')).toHaveLength(1)
  })

  it('jumeau : un geste qui ne pose aucune édition ne montre aucun tableau', async () => {
    const { container } = await visualiser(pose([]))
    await waitFor(() => expect(container.querySelector('.rig-eg-annonce')?.textContent).toContain('placé dans la file'))
    expect(tableau(container)).toBeNull()
  })

  it('un refus dont le motif ne recopie pas le message du champ garde son motif dans le bandeau', async () => {
    const motif = 'Choisissez le type d’état : Nomenclature, Processus - Articles ou Articles - Processus.'
    const { container } = await visualiser({ fait: false, message: motif, sansEcrivain: false, ids: [],
      erreurs: [{ champ: 'Type d’état', message: '« ZZ » n’est pas un type d’état de RIG v2.' }] })
    await waitFor(() => expect(container.querySelector('.rig-eg-annonce')?.textContent).toBe(`Refus ${motif}`))
  })
})

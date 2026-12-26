// LES CRITERES D'UNE FILE (5e passage du lot 10 du plan-0b5d53ce, 03/12/2026) : « Ordonnances à signer » et « Signature électronique »
// (forme File) declarent des criteres que leur lecteur cherche dans la base (« N° rôle d'une ordonnance à rééditer », « Juge »...) ;
// la forme File n'en montrait aucun (SANS_CRITERE) : l'agent ne pouvait pas les saisir. La file montre maintenant les criteres que la base
// applique (vue.criteresCherches, rendu par le serveur) et les envoie a EcranGenere.Chercher. Jumeaux : un critere declare que la base
// n'applique pas n'est pas montre (champ sans effet) ; une file dont le lecteur ne cherche pas reste sans panneau de criteres.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const etats = [{ code: 'AFaire', libelle: 'À signer', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Signée', icone: 'validee' }]
const reedition = "N° rôle d'une ordonnance à rééditer"
const file: DescripteurEcranVue = {
  code: 'PROC_TEST_ORDO', titre: 'Ordonnances test', forme: 'File', sujet: 'ordonnances', recherche: 'Rechercher…',
  criteres: ['Type ordonnance', reedition], valider: 'Signer la sélection', rang: 1, etats, groupes: ['OP'], marches: [],
  parametres: [{ libelle: 'LRAR', type: 'Case', options: [] }], gestes: ['Signer la sélection', 'Rééditer la sélection'],
  etatsGestes: { 'Rééditer la sélection': ['Validee'] }, lignes: [], colonnes: [], sections: [],
}
const aSigner: LigneEcranVue = { nom: 'OP A', precisions: 'Rôle 2026OP01643', groupe: 'OP', etat: 'AFaire', faites: [], id: '1' }
const signee: LigneEcranVue = { nom: 'OP B', precisions: 'Rôle 2026OP01642 · signée', groupe: 'OP', etat: 'Validee', faites: [], id: '2' }
const vue = (lignes: LigneEcranVue[], criteresCherches?: string[], cherchees: string[] = []): VueLignesEcran =>
  ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], cherchees,
     ...(criteresCherches === undefined ? {} : { recherche: true, criteresCherches }) })
const champ = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`input[aria-label="${libelle}"]`)

describe('File : les critères que la base cherche se saisissent', () => {
  it('« N° rôle d’une ordonnance à rééditer » saisi part à EcranGenere.Chercher, et la ligne signée trouvée se coche', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => vue([aSigner], [reedition]),
      'EcranGenere.Chercher': () => vue([aSigner, signee], [reedition], ['OP']),
    })
    const { container } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(champ(container, reedition)).not.toBeNull())
    // Un seul panneau (la liste moderne replie le premier aside.rig-criteres) : le critere ET la saisie de l'action LRAR.
    expect(container.querySelectorAll('aside.rig-criteres')).toHaveLength(1)
    expect(container.querySelector('aside.rig-criteres')!.textContent).toContain('LRAR')
    // Un critere declare que la base n'applique pas n'est pas un champ.
    expect(champ(container, 'Type ordonnance')).toBeNull()

    fireEvent.change(champ(container, reedition)!, { target: { value: '2026OP01642' } })
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Chercher', 'PROC_TEST_ORDO', '', { [reedition]: '2026OP01642' }))
    await waitFor(() => expect(container.textContent).toContain('OP B'))
    const caseSignee = [...container.querySelectorAll('tbody tr')].find((tr) => tr.textContent?.includes('OP B'))!
      .querySelector<HTMLInputElement>('input[type="checkbox"]')!
    expect(caseSignee.disabled).toBe(false)
  })

  it('jumeau : un lecteur qui ne cherche pas, aucun critère ; la saisie de l’action reste seule dans son panneau', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => vue([aSigner]) })
    const { container } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(container.querySelector('tbody tr')).not.toBeNull())
    expect(champ(container, reedition)).toBeNull()
    expect(container.querySelectorAll('aside.rig-criteres')).toHaveLength(1)
    expect(container.querySelector('aside.rig-criteres')!.getAttribute('aria-label')).toContain('Saisies de l’action')
  })

  // Un critere qui est aussi une saisie de l'action (« Créances clients », les relances) : deux champs du meme nom s'ecrasaient (lot 18 du plan-9ec7f16d).
  it('un critère qui est aussi une saisie de l’action n’a qu’un champ, et la recherche part avec lui', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => vue([aSigner], [reedition]),
      'EcranGenere.Chercher': () => vue([signee], [reedition], ['OP']),
    })
    const { container } = render(<EcranGenere descripteur={{ ...file, parametresCherchent: true,
      parametres: [{ libelle: reedition, type: 'Texte', options: [] }] }} />)
    await waitFor(() => expect(champ(container, reedition)).not.toBeNull())
    expect(container.querySelectorAll(`[aria-label="${reedition}"]`)).toHaveLength(1)
    fireEvent.change(champ(container, reedition)!, { target: { value: '2026OP01642' } })
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Chercher', 'PROC_TEST_ORDO', '', { [reedition]: '2026OP01642' }))
  })
})

// LE DOCUMENT PRODUIT D'UNE EDITION ET LES EDITIONS D'UNE DEMANDE VALIDEE (lot 5 du plan-0b5d53ce, 03/12/2026 ; decision du chef : « le
// lot 5 montre sur le DCA les éditions de la demande (document, destinataire, file, état) comme le tableau de RIG v2, et ouvre le document
// produit : PDF dans l'appli, .doc avec Word comme RIG v2 (Document.cs:559) »). Une ligne de la liste (une demande de la base) rouvre le
// tableau de ses editions en lecture seule ; « Visualiser » sur une edition produite montre le PDF, ou dit que Word l'a ouvert. Le faux pont
// joue le C# (Pont/EcranGenereEditions.cs).

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const dca: DescripteurEcranVue = {
  code: 'ECRAN_TEST', titre: 'Comptes annuels', forme: 'Saisie', sujet: 'dépôts', recherche: 'Rechercher…', criteres: [], valider: 'Valider',
  rang: 1, etats: [
    { code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' },
    { code: 'Validee', libelle: 'Validée', icone: 'validee' },
  ],
  groupes: ['Guichet'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  marches: [{ titre: 'Dossier RCS', consigne: '', obligatoire: true, champs: [{ libelle: 'Numéro de gestion', type: 'Texte', options: [] }] }],
}
const base = {
  mode: 'base', message: null, greffe: '3801', exemples: [],
  lignes: [{ nom: 'ALPHA SARL · SIREN 900 300 001', precisions: 'Exercice clos le 31/12/2025', groupe: 'Guichet', etat: 'Validee', faites: [0], id: '4242' }],
}
const editions = [
  { document: 'Facture', destinataire: 'ALPHA SARL', file: 'AMIDCA', etat: 'émise', idEdition: 11, produite: true },
  { document: 'Certificat de dépôt des comptes', destinataire: 'ALPHA SARL', file: 'AMIDCA', etat: 'émise', idEdition: 12, produite: true },
  { document: 'Extrait Kbis', destinataire: 'Document interne', file: '', etat: 'à générer', idEdition: 13, produite: false },
]
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].filter((b) => b.textContent === texte)

describe('Saisie : les éditions d’une demande validée et leur document produit', () => {
  it('une ligne de la base rouvre le tableau de ses éditions ; « Visualiser » n’est offert que sur une édition produite', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.EditionsDemande': () => editions })
    const { container } = render(<EcranGenere descripteur={dca} />)
    const ligne = await waitFor(() => { const l = container.querySelector('.rig-eg-ligne--ouvrable'); expect(l).not.toBeNull(); return l! })
    fireEvent.click(ligne)
    const tableau = await waitFor(() => { const t = container.querySelector('table[aria-label="Éditions mises dans la file"]'); expect(t).not.toBeNull(); return t! })
    expect(pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.EditionsDemande')?.[1]).toBe('4242')
    expect(tableau.querySelectorAll('tbody tr')).toHaveLength(3)
    expect(bouton(container, 'Visualiser')).toHaveLength(2)
    expect(tableau.querySelectorAll('tbody tr')[2]!.textContent).toContain('pas encore produit')
  })

  it('la fiche ouverte se montre en haut, sans le refus ni les étapes cochées de la saisie commencée', async () => {
    Element.prototype.scrollIntoView = vi.fn()
    installerFauxPont({
      'EcranGenere.Lignes': () => base, 'EcranGenere.EditionsDemande': () => editions,
      'EcranGenere.Geste': () => ({ fait: false, sansEcrivain: false, ids: [], message: 'Ce dossier est radié.', erreurs: [], editions: [] }),
    })
    const { container, getByLabelText } = render(<EcranGenere descripteur={dca} />)
    const ligne = await waitFor(() => { const l = container.querySelector('.rig-eg-ligne--ouvrable'); expect(l).not.toBeNull(); return l! })
    fireEvent.change(getByLabelText('Numéro de gestion'), { target: { value: '2020B00101' } })
    fireEvent.click(bouton(container, 'Créer')[0]!)
    await waitFor(() => expect(container.textContent).toContain('Ce dossier est radié.'))
    expect(container.querySelector('.rig-frise__pas--complet')).not.toBeNull()
    // Le cadre qui défile est la forme elle-même : lui demander de se montrer ne bouge pas son contenu.
    const cadre = container.querySelector('[data-forme="Saisie"]')!
    cadre.scrollTop = 900
    fireEvent.click(ligne)
    await waitFor(() => expect(container.querySelector('.rig-eg-recap')).not.toBeNull())
    expect(container.textContent).not.toContain('Ce dossier est radié.')
    expect(container.querySelector('.rig-frise__pas--complet')).toBeNull()
    expect(cadre.scrollTop).toBe(0)
    // La saisie commencée n'est pas perdue.
    fireEvent.click(bouton(container, 'Nouvelle saisie')[0]!)
    expect((getByLabelText('Numéro de gestion') as HTMLInputElement).value).toBe('2020B00101')
  })

  it('« Visualiser » un PDF le montre dans l’appli ; un Word est ouvert par Windows et l’écran le dit', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base, 'EcranGenere.EditionsDemande': () => editions,
      'EcranGenere.OuvrirEdition': (id: unknown) => id === 11
        ? { mode: 'pdf', message: null, document: { type: 'application/pdf', pages: [btoa('%PDF-1.4')], motif: null } }
        : { mode: 'word', message: '« certificat.doc » est ouvert dans une fenêtre à part.', document: null },
    })
    const { container } = render(<EcranGenere descripteur={dca} />)
    fireEvent.click(await waitFor(() => { const l = container.querySelector('.rig-eg-ligne--ouvrable'); expect(l).not.toBeNull(); return l! }))
    await waitFor(() => expect(bouton(container, 'Visualiser')).toHaveLength(2))
    fireEvent.click(bouton(container, 'Visualiser')[0]!)
    const cadre = await waitFor(() => { const f = container.querySelector('iframe.rig-eg-recap__document'); expect(f).not.toBeNull(); return f! })
    expect(cadre.getAttribute('title')).toBe('Document — Facture')
    fireEvent.click(bouton(container, 'Visualiser')[1]!)
    await waitFor(() => expect(container.querySelector('[role="status"]')?.textContent).toContain('certificat.doc'))
    expect(container.querySelector('iframe.rig-eg-recap__document')).toBeNull()
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.OuvrirEdition').map((x) => x[1])).toEqual([11, 12])
  })
})

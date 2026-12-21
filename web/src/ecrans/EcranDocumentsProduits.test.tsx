// fix-ok: deux ajustements du test sur causes mesurees le 20/12/2026 -- deux elements portent le titre du document (l'entete et le cadre PDF) ;
// le faux pont rendait le meme PDF apres rotation (en vrai, le PDF pivote a d'autres octets, donc une autre adresse).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import {
  EcranDocumentsProduits, QUESTION_ANNULER, type CourrielDuDocumentVue, type DocumentProduitVue, type VueDocumentsProduits,
} from './EcranDocumentsProduits'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

// Les regles (verdict de suppression de RIG v2, reprise, restauration, rotation ecrite dans le PDF, droit POOL_EDIT) sont celles du serveur,
// jouees par tests/EditionsSuiviCheck (SED-003 CA01 a CA08, SED-013 CA01 a CA03). Ici : l'ecran AFFICHE la liste que le pont rend, ENVOIE
// au pont le geste de la ligne choisie, et la visionneuse montre la page choisie, la fait pivoter (PDF : par le serveur, puis relu ; image :
// a l'ecran seulement). Numerotation des criteres : celle du lot 12 (carnet absent du poste), a recaler sur le carnet.

const creer = URL.createObjectURL, revoquer = URL.revokeObjectURL
let blobs = 0
beforeEach(() => {
  blobs = 0
  URL.createObjectURL = vi.fn(() => `blob:document-${++blobs}`)
  URL.revokeObjectURL = vi.fn()
})
afterEach(() => { cleanup(); retirerFauxPont(); URL.createObjectURL = creer; URL.revokeObjectURL = revoquer })

const doc = (d: Partial<DocumentProduitVue>): DocumentProduitVue => ({
  idEdition: 1, demande: 'D2635400001', libelle: 'Certificat de faillite', destinataire: 'Maître Jean MANDATAIRE', phase: 'E',
  etat: '5 - Emise / Terminée', creee: '2026-12-20T10:00:00', emise: '2026-12-20T10:00:00', utilisateur: 'banc', reedition: 'Originale',
  idReeditee: null, idReeditrice: null, pages: 2, type: 'application/pdf', supprimee: false, auteurSuppression: null, dateSuppression: null,
  motifNonSupprimable: null, ...d,
})

const liste: VueDocumentsProduits = {
  mode: 'serveur', message: null, total: 3,
  documents: [
    doc({ idEdition: 11, reedition: 'Originale Rééditée' }),
    doc({ idEdition: 12, libelle: 'Lettre au débiteur', destinataire: 'SARL BELLEVISION', reedition: 'Réédition', idReeditee: 11,
          motifNonSupprimable: 'Vous ne pouvez pas supprimer cette édition car elle a été déposée dans un coffre-fort.' }),
    doc({ idEdition: 13, libelle: 'Avis supprimé', supprimee: true, auteurSuppression: 'banc.editions', dateSuppression: '2026-12-19T09:00:00' }),
  ],
}

const fait = (message: string, ids: string[] = []) => ({ fait: true, message, sansEcrivain: false, ids })
const pdf = (pages: number, octets = '%PDF-1.4 banc') => ({ mode: 'document', message: null, document: { type: 'application/pdf', pages: [btoa(octets)], motif: null }, pages })

describe('EcranDocumentsProduits', () => {
  it('SED-003 CA01 / CA02 : montre les documents produits, leur état, leur réédition et les supprimées avec leur auteur', async () => {
    installerFauxPont({ 'EcranDocumentsProduits.Lire': () => liste })
    render(<EcranDocumentsProduits />)
    const premiere = (await screen.findAllByText('Certificat de faillite'))[0]!.closest('tr')!
    expect(within(premiere).getByText('Originale Rééditée')).toBeTruthy()
    expect(within(premiere).getByText('5 - Emise / Terminée')).toBeTruthy()
    expect(within(screen.getByText('Lettre au débiteur').closest('tr')!).getByText('Réédition')).toBeTruthy()
    expect(within(screen.getByText('Avis supprimé').closest('tr')!).getByText('Supprimée le 19/12/2026 par banc.editions')).toBeTruthy()
  })

  it('envoie les critères au pont : « Inclure les supprimées » relit la liste', async () => {
    const faux = installerFauxPont({ 'EcranDocumentsProduits.Lire': () => liste })
    render(<EcranDocumentsProduits />)
    await screen.findByText('Lettre au débiteur')
    fireEvent.change(screen.getByLabelText('Libellé'), { target: { value: 'faillite' } })
    fireEvent.click(screen.getByRole('button', { name: 'Inclure les supprimées' }))
    await waitFor(() => expect(faux.appels).toHaveBeenLastCalledWith('EcranDocumentsProduits.Lire',
      { numero: '', libelle: 'faillite', destinataire: '', du: '', au: '', mesEditions: false, avecSupprimees: true }))
  })

  it('SED-003 CA06 : « Supprimer » est grisé avec le motif de RIG v2 ; une édition supprimable se supprime après confirmation', async () => {
    const faux = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => liste,
      'EcranDocumentsProduits.Agir': () => fait('L\'édition « Certificat de faillite » est supprimée.'),
    })
    render(<EcranDocumentsProduits />)
    fireEvent.click(await screen.findByText('Lettre au débiteur'))
    const refusee = screen.getByRole('button', { name: 'Supprimer' }) as HTMLButtonElement
    expect(refusee.disabled).toBe(true)
    expect(refusee.title).toContain('déposée dans un coffre-fort')
    fireEvent.click(screen.getAllByText('Certificat de faillite')[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Supprimer' }))
    fireEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Oui, supprimer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir', { action: 'supprimer', id: 11 }))
    expect(await screen.findByText(/est supprimée/)).toBeTruthy()
  })

  it('SED-003 CA03 / CA05 / CA07 : rééditer (reprise et ancienne supprimée) puis restaurer une supprimée, par le pont', async () => {
    const faux = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => liste,
      'EcranDocumentsProduits.Agir': (g) => (g as { action: string }).action === 'reediter'
        ? fait('L\'édition « Certificat de faillite » est remplacée par une nouvelle (n° 14).', ['14'])
        : fait('L\'édition « Avis supprimé » est restaurée (n° 15).', ['15']),
    })
    render(<EcranDocumentsProduits />)
    fireEvent.click((await screen.findAllByText('Certificat de faillite'))[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Rééditer…' }))
    fireEvent.click(screen.getByRole('radio', { name: 'Régénération du document' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Supprimer l\'ancienne édition' }))
    fireEvent.click(screen.getByRole('button', { name: 'Rééditer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir',
      { action: 'reediter', id: 11, modeReprise: 'document', remplacer: true }))
    fireEvent.click(screen.getByText('Avis supprimé'))
    fireEvent.click(screen.getByRole('button', { name: 'Restaurer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir', { action: 'restaurer', id: 13 }))
    expect(await screen.findByText(/est restaurée \(n° 15\)/)).toBeTruthy()
  })

  it('SED-013 CA04 : la visionneuse montre la page choisie d\'un PDF, la fait pivoter par le serveur, puis relit le document', async () => {
    let lectures = 0
    const faux = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => liste,
      // Relu apres la rotation, le PDF a d'autres octets (la page 2 porte /Rotate 90).
      'EcranDocumentsProduits.Document': () => pdf(2, ++lectures === 1 ? '%PDF-1.4 banc' : '%PDF-1.4 banc pivote'),
      'EcranDocumentsProduits.Agir': () => fait('La page 2 du document « Certificat de faillite » a pivoté de 90° : elle est enregistrée ainsi.'),
    })
    render(<EcranDocumentsProduits />)
    fireEvent.click((await screen.findAllByText('Certificat de faillite'))[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Voir le document' }))
    const visionneuse = await screen.findByRole('region', { name: 'Visionneuse' })
    expect(within(visionneuse).getByText('PDF · 2 pages')).toBeTruthy()
    expect(visionneuse.querySelector('iframe')!.src).toBe('blob:document-1#page=1&view=FitH')
    fireEvent.click(within(visionneuse).getByRole('button', { name: 'Page suivante' }))
    expect(within(visionneuse).getByText('Page 2 / 2')).toBeTruthy()
    fireEvent.click(within(visionneuse).getByRole('button', { name: 'Pivoter la page de 90° (sens horaire)' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir', { action: 'pivoter', id: 11, page: 2, angle: 90 }))
    // Le document relu (une seconde lecture) s'affiche toujours a la page 2.
    await waitFor(() => expect(faux.appels.mock.calls.filter(([n]) => n === 'EcranDocumentsProduits.Document')).toHaveLength(2))
    await waitFor(() => expect(visionneuse.querySelector('iframe')!.src).toBe('blob:document-2#page=2&view=FitH'))
    expect(await screen.findByText(/a pivoté de 90°/)).toBeTruthy()
  })

  it('SED-013 CA04 : une image pivote à l\'écran seulement, sans geste au serveur', async () => {
    const faux = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => liste,
      'EcranDocumentsProduits.Document': () => ({ mode: 'document', message: null, document: { type: 'image/png', pages: [btoa('PNG')], motif: null }, pages: 1 }),
    })
    render(<EcranDocumentsProduits />)
    fireEvent.click((await screen.findAllByText('Certificat de faillite'))[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Voir le document' }))
    const image = await screen.findByAltText('Certificat de faillite')
    fireEvent.click(screen.getByRole('button', { name: 'Pivoter la page de -90° (sens anti-horaire)' }))
    expect((image as HTMLImageElement).style.transform).toBe('rotate(270deg)')
    expect(screen.getByText(/pivote à l'écran seulement/)).toBeTruthy()
    expect(faux.appels.mock.calls.some(([n]) => n === 'EcranDocumentsProduits.Agir')).toBe(false)
  })

  it('SED-003 CA06 / CA07 : les lignes cochées se suppriment ou se restaurent ensemble, un geste par édition, chaque refus dit', async () => {
    const faux = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => liste,
      'EcranDocumentsProduits.Agir': (g) => (g as { id: number }).id === 12
        ? { fait: false, message: 'Vous ne pouvez pas supprimer cette édition car elle a été déposée dans un coffre-fort.', sansEcrivain: false, ids: [] }
        : fait('fait', [String((g as { id: number }).id)]),
    })
    render(<EcranDocumentsProduits />)
    await screen.findByText('Lettre au débiteur')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'édition 11' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'édition 12' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'édition 13' }))
    fireEvent.click(screen.getByRole('button', { name: 'Supprimer les 2 éditions' }))
    fireEvent.click(within(screen.getByRole('alertdialog', { name: 'Confirmer la suppression des lignes cochées' })).getByRole('button', { name: 'Oui, supprimer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir', { action: 'supprimer', id: 12 }))
    expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir', { action: 'supprimer', id: 11 })
    expect(await screen.findByText(/1 édition\(s\) supprimée\(s\)\. Lettre au débiteur \(n° 12\) : Vous ne pouvez pas supprimer/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Restaurer les 1 éditions' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir', { action: 'restaurer', id: 13 }))
  })

  // SED-008 (lot 14) : les regles de l'envoi (file, relance, regroupement, annulation, droit) sont jouees par tests/EditionsEnvoiCheck ; ici,
  // l'ecran MONTRE l'etat du courriel que le pont rend et le motif de chaque geste grise, et ENVOIE au pont le geste choisi.
  const envoi = (c: Partial<CourrielDuDocumentVue>): CourrielDuDocumentVue => ({
    etat: 'aucun', libelle: '', erreur: null, envoyeLe: null, destinataires: 'maitre@etude.example', motifNonEnvoyable: null,
    motifNonRelancable: 'Cette édition ne peut être renvoyée par courriel', motifNonAnnulable: 'Aucun courriel n\'est rattaché à cette édition.', ...c,
  })
  const listeCourriels: VueDocumentsProduits = {
    mode: 'serveur', message: null, total: 2,
    documents: [
      doc({ idEdition: 21, libelle: 'Certificat envoyé', courriel: envoi({ etat: 'envoye', libelle: 'Envoyé le 21/12/2026 10:00 à maitre@etude.example',
            motifNonAnnulable: 'Ce courriel est déjà parti : son envoi ne peut plus être annulé.' }) }),
      doc({ idEdition: 22, libelle: 'Avis en erreur', courriel: envoi({ etat: 'erreur', libelle: 'En erreur : Envoie Mail : dépôt impossible',
            erreur: 'Envoie Mail : dépôt impossible', motifNonRelancable: null, motifNonAnnulable: null,
            motifNonEnvoyable: 'Le courriel de « Avis en erreur » est en erreur : relancez-le (« Relancer l\'envoi »), il repartira à l\'adresse que vous corrigez.' }) }),
    ],
  }

  it('SED-008 CA11 : l\'état du courriel de chaque document, ses trois gestes grisés avec le motif du serveur ; relancer part avec l\'adresse corrigée', async () => {
    const faux = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => listeCourriels,
      'EcranDocumentsProduits.Agir': () => fait('Le courriel de « Avis en erreur » est parti à greffe@nouvelle.example.', ['22']),
    })
    render(<EcranDocumentsProduits />)
    const envoye = (await screen.findAllByText('Certificat envoyé'))[0]!.closest('tr')!
    expect(within(envoye).getByText('Envoyé le 21/12/2026 10:00 à maitre@etude.example')).toBeTruthy()
    expect(within(screen.getAllByText('Avis en erreur')[0]!.closest('tr')!).getByText('En erreur : Envoie Mail : dépôt impossible')).toBeTruthy()
    fireEvent.click(screen.getAllByText('Certificat envoyé')[0]!)
    const annulerParti = screen.getByRole('button', { name: 'Annuler l\'envoi' }) as HTMLButtonElement
    expect(annulerParti.disabled).toBe(true)
    expect(annulerParti.title).toBe('Ce courriel est déjà parti : son envoi ne peut plus être annulé.')
    expect((screen.getByRole('button', { name: 'Relancer l\'envoi' }) as HTMLButtonElement).title).toBe('Cette édition ne peut être renvoyée par courriel')
    fireEvent.click(screen.getAllByText('Avis en erreur')[0]!)
    const envoyer = screen.getByRole('button', { name: 'Envoyer par courriel' }) as HTMLButtonElement
    expect(envoyer.disabled).toBe(true)
    expect(envoyer.title).toContain('est en erreur : relancez-le')
    expect((screen.getByLabelText('Adresse du destinataire') as HTMLInputElement).value).toBe('maitre@etude.example')
    fireEvent.change(screen.getByLabelText('Adresse du destinataire'), { target: { value: 'greffe@nouvelle.example' } })
    fireEvent.click(screen.getByRole('button', { name: 'Relancer l\'envoi' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir',
      { action: 'courriel-relancer', id: 22, adresse: 'greffe@nouvelle.example' }))
    expect(await screen.findByText(/est parti à greffe@nouvelle\.example/)).toBeTruthy()
  })

  it('SED-008 CA10 : « Annuler l\'envoi » pose d\'abord la question de RIG v2 ; « Non » n\'envoie rien, « Oui » part au pont', async () => {
    const faux = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => listeCourriels,
      'EcranDocumentsProduits.Agir': () => fait('L\'envoi du courriel de « Avis en erreur » est annulé : il ne partira plus.', ['22']),
    })
    render(<EcranDocumentsProduits />)
    fireEvent.click((await screen.findAllByText('Avis en erreur'))[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Annuler l\'envoi' }))
    const question = screen.getByRole('alertdialog', { name: 'Confirmer l\'annulation de l\'envoi' })
    expect(within(question).getByText(QUESTION_ANNULER)).toBeTruthy()
    fireEvent.click(within(question).getByRole('button', { name: 'Non' }))
    expect(faux.appels.mock.calls.some(([n]) => n === 'EcranDocumentsProduits.Agir')).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Annuler l\'envoi' }))
    fireEvent.click(within(screen.getByRole('alertdialog', { name: 'Confirmer l\'annulation de l\'envoi' })).getByRole('button', { name: 'Oui, annuler l\'envoi' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranDocumentsProduits.Agir', { action: 'courriel-annuler', id: 22 }))
    expect(await screen.findByText(/est annulé : il ne partira plus/)).toBeTruthy()
  })

  it('sans serveur : la démonstration est dite, aucune ligne', async () => {
    installerFauxPont({ 'EcranDocumentsProduits.Lire': () => ({ mode: 'demo', message: 'Sans serveur RIG', documents: [], total: 0 }) })
    render(<EcranDocumentsProduits />)
    expect(await screen.findByText(/de démonstration/)).toBeTruthy()
    expect(screen.getByText('Aucun document produit ne répond à ces critères.')).toBeTruthy()
  })
})

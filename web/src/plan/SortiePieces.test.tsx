import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { SortiePieces } from './SortiePieces'
import type { GestePlan, SortiePiecesVue } from './types'

// La fenetre « Imprimer » / « Envoyer par mail » d'un dossier du greffe : ce qu'elle montre a chaque etat et les gestes qu'elle remonte. Ce que le C# en fait :
// tests/DossierReelCheck/Sortie.cs ; ce que le serveur en fait : tests/SortiePiecesCheck.

const vue = (v: Partial<SortiePiecesVue> = {}): SortiePiecesVue => ({
  numero: 1, mail: false, titre: 'Statuts mis à jour', pieces: 1, sansFichier: 0, etat: 'saisie', message: '', pret: true, imprimantes: ['Guichet', 'Production'], imprimante: 'Production',
  exemplaires: 1, simulee: false, modeles: [{ type: 'PIECE', libelle: 'Une pièce' }, { type: 'HTML', libelle: '' }], modele: '', destinataires: '', sujet: '', corps: '', texteFige: false,
  confidentiel: false, accepte: false, reprise: null, ...v,
})
function rendre(v: Partial<SortiePiecesVue> = {}) {
  const plan = vi.fn<GestePlan>()
  const r = render(<SortiePieces vue={vue(v)} plan={plan} />)
  return { ...r, gestes: () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur ?? null]) }
}
const bouton = (nom: string) => screen.getByRole<HTMLButtonElement>('button', { name: nom })
afterEach(cleanup)

describe('Imprimer', () => {
  it('l\'imprimante et les exemplaires ; « Imprimer » part, « Annuler » et le voile ferment', () => {
    const { container, gestes } = rendre()
    expect(screen.getByRole('dialog', { name: 'Imprimer « Statuts mis à jour »' })).not.toBeNull()
    const nombre = screen.getByLabelText('Exemplaires')
    fireEvent.change(nombre, { target: { value: '3' } })
    fireEvent.blur(nombre)
    fireEvent.click(bouton('Imprimer'))
    fireEvent.click(bouton('Annuler'))
    fireEvent.click(container.querySelector('.rig-voile')!)
    expect(gestes()).toEqual([['sortieExemplaires', '3'], ['sortieLancer', null], ['sortieFermer', null], ['sortieFermer', null]])
  })

  it('un clic dans la fenetre ne la ferme pas ; sans imprimante choisie, rien ne part', () => {
    const { gestes } = rendre({ imprimante: '', pret: false })
    fireEvent.click(screen.getByRole('dialog'))
    fireEvent.click(bouton('Imprimer'))
    expect(gestes()).toEqual([])
    expect(screen.getByText('Choisir une imprimante…')).not.toBeNull()
  })

  it('une impression simulee se dit avant le clic ; une vraie ne dit rien', () => {
    rendre({ simulee: true })
    expect(screen.getByRole('note').textContent).toContain('aucune feuille ne sort')
    cleanup()
    rendre()
    expect(screen.queryByRole('note')).toBeNull()
  })

  it('un greffe sans imprimante le dit', () => {
    rendre({ imprimantes: [], imprimante: '', pret: false })
    expect(screen.getByText(/aucune imprimante/)).not.toBeNull()
  })

  it('une rubrique : combien de pieces sortent, combien restent de cote', () => {
    rendre({ pieces: 3, sansFichier: 2 })
    expect(screen.getByText('3 pièces, en un seul envoi ; 2 pièces sans fichier, laissées de côté.')).not.toBeNull()
  })
})

describe('Les etats', () => {
  it('lecture : elle le dit, sans champ ni bouton d\'action', () => {
    rendre({ etat: 'lecture', pret: false })
    expect(screen.getByRole('status').textContent).toBe('Lecture des imprimantes du greffe…')
    expect(screen.queryByRole('button', { name: 'Imprimer' })).toBeNull()
  })

  it('envoi : les champs sont tenus et le bouton ne repart pas deux fois', () => {
    const { container, gestes } = rendre({ etat: 'envoi', pret: false })
    expect(container.querySelector('fieldset')!.disabled).toBe(true)
    fireEvent.click(bouton('Impression…'))
    expect(gestes()).toEqual([])
  })

  it('refus : la raison, et la saisie reste a corriger', () => {
    rendre({ message: 'L\'imprimante « Fantôme » n\'est pas déclarée dans le greffe.' })
    expect(screen.getByRole('alert').textContent).toContain('Fantôme')
    expect(bouton('Imprimer').disabled).toBe(false)
  })

  it.each([['fait', 'status'], ['ferme', 'alert']] as const)('%s : le message et « Fermer », plus rien a saisir', (etat, role) => {
    const { container } = rendre({ etat, message: 'Voilà.', pret: false })
    expect(screen.getByRole(role).textContent).toBe('Voilà.')
    expect(container.querySelector('fieldset')).toBeNull()
    expect(bouton('Fermer')).not.toBeNull()
  })
})

describe('Envoyer par mail', () => {
  const mail = { mail: true, modele: 'PIECE', destinataires: 'a@b.fr', sujet: 'Votre pièce', corps: 'Bonjour,\nvoici.' }

  it('sans modele choisi, ni objet ni texte ; avec, ils se changent', () => {
    const { rerender } = rendre({ mail: true, pret: false })
    expect(screen.queryByLabelText('Objet')).toBeNull()
    const plan = vi.fn<GestePlan>()
    rerender(<SortiePieces vue={vue(mail)} plan={plan} />)
    fireEvent.input(screen.getByLabelText('Destinataires'), { target: { value: 'a@b.fr ; c@d.fr' } })
    fireEvent.input(screen.getByLabelText('Objet'), { target: { value: 'Vos statuts' } })
    fireEvent.change(screen.getByLabelText('Texte'), { target: { value: 'Bonjour.' } })
    fireEvent.click(bouton('Envoyer'))
    expect(plan.mock.calls).toEqual([['sortieDestinataires', 'a@b.fr ; c@d.fr'], ['sortieSujet', 'Vos statuts'], ['sortieCorps', 'Bonjour.'], ['sortieLancer']])
  })

  it('un modele mis en forme : son texte se lit, il ne se change pas', () => {
    rendre({ ...mail, texteFige: true })
    expect(screen.getByLabelText<HTMLTextAreaElement>(/mis en forme/).readOnly).toBe(true)
  })

  it('un document confidentiel : la question de RIG v2, a cocher', () => {
    const { gestes } = rendre({ ...mail, confidentiel: true, pret: false })
    expect(bouton('Envoyer').disabled).toBe(true)
    fireEvent.click(screen.getByRole('checkbox', { name: /confidentiels/ }))
    expect(gestes()).toEqual([['sortieConfidentiel', null]])
  })

  it('une saisie revenue le dit et peut repartir a vide', () => {
    const { gestes } = rendre({ ...mail, reprise: 'Votre saisie est revenue, rien n’est parti.' })
    fireEvent.click(bouton('Repartir à vide'))
    expect(gestes()).toEqual([['sortieRepartir', null]])
  })
})

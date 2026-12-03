// La zone « Édition & impression » des Commandes web (Documents.tsx) : une case « Par mail » cochée sans modèle à prendre ne coche rien
// et n'affiche aucun message ; le curseur va sur « Appliquer à tous » (PrendreLeModeleDuGreffe, DetailCommandeWebNode.cs:2655-2668 de
// NéoRIG). Le pont le dit en faisant grandir curseurTous (Pont/EcranCommandesWebEditions.cs) ; la règle elle-même est jouée en base par
// tests/CommandesWebCheck (BaseDocuments.cs, I3). Lot 2 du plan-d8defb72 (03/12/2026).
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import { EditionDocuments, type EditionCw } from './Documents'

afterEach(cleanup)

const edition = (curseurTous: number): EditionCw => ({
  barre: '2 documents à éditer',
  modeles: [{ type: 'RCS_LETTRE', affichage: 'Lettre' }],
  modeleTous: '',
  objet: '',
  lignes: [{ document: "Lettre d'accompagnement", exemplaires: '1', parMail: false, caseModifiable: true, modele: null,
             adresse: 'requerant@exemple.fr', adresseModifiable: false }],
  adresseDefaut: 'requerant@exemple.fr',
  imprimantes: ['IMP_A'],
  imprimante: 'IMP_A',
  resumeMail: 'Envoi par mail : requerant@exemple.fr',
  resumeImprimante: 'Imprimante : IMP_A',
  avertissement: null,
  curseurTous,
})

describe('EditionDocuments — le curseur sur « Appliquer à tous »', () => {
  it('va sur la liste quand curseurTous grandit, comme ChoixModeleMail.Focus() de NéoRIG', () => {
    const { rerender } = render(<EditionDocuments e={edition(2)} geste={() => {}} />)
    const tous = screen.getByLabelText('Appliquer à tous')
    expect(document.activeElement).not.toBe(tous)
    rerender(<EditionDocuments e={edition(3)} geste={() => {}} />)
    expect(document.activeElement).toBe(tous)
  })

  it("ne bouge pas au premier affichage, même avec un compteur déjà grand (une zone qui se réaffiche)", () => {
    render(<EditionDocuments e={edition(5)} geste={() => {}} />)
    expect(document.activeElement).not.toBe(screen.getByLabelText('Appliquer à tous'))
  })
})

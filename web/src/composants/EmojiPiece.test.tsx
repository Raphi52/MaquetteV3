import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, render } from '@testing-library/react'
import { Emoji, EmojiPiece, EMOJI_NATURE, emojiDeNature, emojiDeRubrique } from './EmojiPiece'

afterEach(cleanup)

// /draft du 03/12/2026 (conv-2328), proposition 6 « Emoji + item actif Autowin ».
// tests/GedCheck verifie que CHAQUE code de nature du C# (AccesGed.Natures,
// AccesGed.NaturesDuLibelle) a son emoji ici.

describe('emojiDeNature', () => {
  it('donne a chaque nature lue dans le nom un emoji qui la dit', () => {
    expect(emojiDeNature('kbis')).toBe('🏢')
    expect(emojiDeNature('certificat')).toBe('📜')
    expect(emojiDeNature('bail')).toBe('🔑')
    expect(emojiDeNature('facture')).toBe('🧾')
    expect(emojiDeNature('bodacc')).toBe('📰')
    expect(emojiDeNature('dossier')).toBe('📁')
    expect(emojiDeNature('note')).toBe('ℹ️')
  })

  it('retombe sur la feuille pour une nature inconnue', () => {
    expect(emojiDeNature('image')).toBe('📄')
    expect(emojiDeNature('')).toBe('📄')
  })

  it('ne donne pas le meme emoji a deux natures de pieces differentes (hors dossier / sous-dossier)', () => {
    const pieces = Object.entries(EMOJI_NATURE).filter(([code]) => code !== 'sous-dossier')
    expect(new Set(pieces.map(([, e]) => e)).size).toBe(pieces.length)
  })
})

describe('emojiDeRubrique', () => {
  it('reconnait les rubriques du dossier RCS et du judiciaire, accents compris', () => {
    expect(emojiDeRubrique('Pieces jointes')).toBe('📎')
    expect(emojiDeRubrique("Depots d'actes")).toBe('🏛️')
    expect(emojiDeRubrique('Dépôts des comptes annuels')).toBe('📊')
    expect(emojiDeRubrique('Formalités')).toBe('🗂️')
    expect(emojiDeRubrique('Inscriptions privileges')).toBe('🔒')
    expect(emojiDeRubrique('Decisions judiciaires')).toBe('⚖️')
    expect(emojiDeRubrique('Mesures d instruction')).toBe('🔍')
  })

  it('pose le dossier ouvert devant les pieces hors rubrique, le dossier ferme devant une rubrique inconnue', () => {
    expect(emojiDeRubrique('')).toBe('📂')
    expect(emojiDeRubrique('Divers')).toBe('📁')
  })
})

describe('Emoji', () => {
  it("dessine l'emoji par la feuille de style : la ligne garde son seul libelle comme texte", () => {
    const { container } = render(<p><EmojiPiece nature="kbis" />Kbis a jour</p>)
    const icone = container.querySelector('.rig-emoji')!
    expect(icone.getAttribute('data-emoji')).toBe('🏢')
    expect(icone.getAttribute('aria-hidden')).toBe('true')
    expect(container.textContent).toBe('Kbis a jour')
  })

  it('ajoute la classe demandee a rig-emoji', () => {
    const { container } = render(<Emoji emoji="📎" classe="autre" />)
    expect(container.querySelector('span')!.className).toBe('rig-emoji autre')
  })
})

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, screen } from '@testing-library/react'
import { ApercuCommande, type PieceApercue } from './Apercu'
import { programme } from '../test/programme-rouvert'
import { retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

describe('La piece en correction d\'une commande (plan-faba250a, lot 8)', () => {
  const piece: PieceApercue = { commande: 7, maquette: 'KBIS', titre: 'Kbis', controle: false,
                                vue: { version: 'v1', html: '<p></p>', textes: ['un', 'deux'], refus: null } }

  it('ses textes corriges reviennent, seuls ; un texte change entre-temps est dit, et rien ne part tout seul', () => {
    const plan = vi.fn()
    const poste = programme(<ApercuCommande piece={piece} plan={plan} />)
    poste.ouvrir({})
    fireEvent.click(screen.getByRole('button', { name: 'Éditer' }))
    expect(poste.garde()).toBeNull()   // rien de corrige encore
    fireEvent.change(screen.getByLabelText('Texte 2'), { target: { value: 'deux bis' } })
    expect(poste.garde()).not.toContain('un')
    poste.ouvrir({})
    expect((screen.getByLabelText('Texte 2') as HTMLTextAreaElement).value).toBe('deux bis')
    expect(screen.queryByRole('alert')).toBeNull()
    piece.vue = { ...piece.vue, version: 'v2', textes: ['UN', 'DEUX'] }
    poste.ouvrir({})
    expect([1, 2].map((n) => (screen.getByLabelText('Texte ' + n) as HTMLTextAreaElement).value)).toEqual(['UN', 'deux bis'])
    expect(screen.getByRole('alert').textContent).toContain('a changé depuis votre saisie (texte 2)')
    expect(plan).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Contrôler le résultat' }))
    expect(plan).toHaveBeenCalledWith('editionControler', { commande: 7, maquette: 'KBIS', version: 'v2', textes: ['UN', 'deux bis'] })
    expect(poste.garde()).toBeNull()
  })
})

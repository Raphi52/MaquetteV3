import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { EcranHorsGreffe } from './EcranHorsGreffe'
import type { HorsGreffeVue } from '../plan/types'

afterEach(cleanup)

// LA PAGE « HORS DU GREFFE » : ce qu'ouvre le clic d'une ligne « Hors du greffe » de la recherche (10/12/2026).

const sources: HorsGreffeVue['sources'] = [
  { code: 'FIBEN', nom: 'FIBEN', objet: 'cotation et incidents de paiement, Banque de France', ecran: '', ecranLibelle: '' },
  { code: 'IDG', nom: 'Interdits de gérer', objet: 'fichier national des interdits de gérer', ecran: 'CODE_FNIG', ecranLibelle: 'Demandes FNIG' },
  { code: 'RBE', nom: 'Bénéficiaires effectifs', objet: 'registre des bénéficiaires effectifs', ecran: 'CODE_BE', ecranLibelle: 'Bénéficiaires d\'un dossier' },
]

function rendre(vue: HorsGreffeVue | null) {
  const plan = vi.fn<(nom: string, valeur?: unknown) => void>()
  const r = render(<EcranHorsGreffe vue={vue} plan={plan} />)
  const bouton = (texte: string) => [...r.container.querySelectorAll('button')].find((b) => b.textContent === texte)
  return { ...r, plan, bouton }
}

describe('EcranHorsGreffe', () => {
  it('la société, chaque fichier dit non branche, celui de la ligne marque ; ses gestes ouvrent le dossier et l écran de RIG', () => {
    const p = rendre({ choisie: 'RBE', nom: 'TRANSNORD SA', siren: '318 552 004', numero: '004151', sources })
    expect(p.container.querySelector('.rig-nonmaq__titre')!.textContent).toBe('TRANSNORD SA')
    expect([...p.container.querySelectorAll('.rig-hg__societe > span')].map((s) => s.textContent)).toEqual(['SIREN 318 552 004', 'dossier 004151'])
    const blocs = [...p.container.querySelectorAll('.rig-hg__source')]
    expect(p.container.querySelector('.rig-proc__corps--simple > .rig-zone--defile.rig-panneau .rig-hg__sources')).not.toBeNull()
    expect(p.container.querySelector('.rig-panneau .rig-panneau')).toBeNull()
    expect(blocs.map((b) => b.querySelector('.rig-bloc__titre')!.textContent)).toEqual(['FIBEN', 'Interdits de gérer', 'Bénéficiaires effectifs'])
    expect(blocs.every((b) => b.textContent!.includes('Pas encore branché : RIG V3 n\'interroge pas ce fichier pour cette société.'))).toBe(true)
    // Le fichier clique dans la recherche est marque ; FIBEN n'a pas d'ecran dans RIG.
    expect(p.container.querySelector('.rig-hg__source[aria-current] .rig-bloc--actif .rig-bloc__titre')!.textContent).toBe('Bénéficiaires effectifs')
    expect(blocs[0]!.querySelector('.rig-hg__ecran')).toBeNull()

    fireEvent.click(p.bouton('Ouvrir le dossier')!)
    fireEvent.click(p.bouton('Bénéficiaires d\'un dossier')!)
    fireEvent.click(p.bouton('Copier le SIREN')!)
    expect(p.plan.mock.calls).toEqual([['ouvrirNumero', '004151'], ['ouvrirCode', 'CODE_BE']])
    expect(p.bouton('SIREN copié')).toBeDefined()
  })

  it('un SIREN tape seul, sans dossier connu : pas de « Ouvrir le dossier »', () => {
    const p = rendre({ choisie: 'FIBEN', nom: '', siren: '552 100 554', numero: '', sources })
    expect(p.container.querySelector('.rig-nonmaq__titre')!.textContent).toBe('SIREN 552 100 554')
    // Le titre dit deja le SIREN : la ligne de la societe ne le repete pas.
    expect(p.container.querySelector('.rig-hg__societe')!.textContent).not.toContain('552 100 554')
    expect(p.bouton('Ouvrir le dossier')).toBeUndefined()
  })

  it('rouverte au démarrage, sans société : elle dit quoi faire, et montre quand même les fichiers', () => {
    const p = rendre({ choisie: '', nom: '', siren: '', numero: '', sources })
    expect(p.container.querySelector('.rig-nonmaq__titre')!.textContent).toBe('Aucune société choisie')
    expect(p.container.textContent).toContain('puis clique une de ses lignes « Hors du greffe »')
    expect(p.container.querySelector('.rig-hg__source--choisie')).toBeNull()
    expect(p.container.querySelectorAll('.rig-hg__source')).toHaveLength(3)
  })
})

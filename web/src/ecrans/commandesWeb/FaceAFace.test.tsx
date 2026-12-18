import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { PAUSE_FRAPPE } from '../../composants/ChampProbable'
import type { EntiteCw, NonOppositionCw, RapprochementCw } from '../EcranCommandesWeb'
import { FaceAFace, FaceType, type FaceCw, type PropositionCw } from './FaceAFace'

afterEach(() => { cleanup(); vi.useRealTimers() })

// Les comparaisons, l'ordre des dossiers et les phrases sont calcules par le pont et EXECUTES par tests/CommandesWebCheck
// (Pont/EcranCommandesWebPropositions.cs, Metier/VraisemblanceDossier.cs). Ici : l'ecran les montre, et remonte le bon geste.

function dossier(d: Partial<EntiteCw> = {}): EntiteCw {
  return {
    cle: 'D1', nonInscrit: false, gestion: '004151', designation: 'TRANSNORD SA', siren: '318 552 007', type: 'PM', radie: false, retenue: false,
    lignes: [{ nature: 'SIÈGE', adresse: 'ZI Nord, 80440 BOVES', nbInscriptions: 21, distingue: false }], ecarts: [], nbAdresses: 1, nbInscriptions: 21,
    sirenConcorde: true, raisonConcorde: true, gestionConcorde: null, distinctions: [], ...d,
  }
}
const face = (f: Partial<FaceCw> = {}): FaceCw => ({
  dossier: dossier(), lienGestion: 'absent', lienSiren: 'pareil', lienRaison: 'pareil', ressemblance: 100, niveau: 'Très probable', conseil: null,
  procedureCollective: false, ...f,
})
const propositions: PropositionCw[] = [
  { cle: 'D1', gestion: '004151', designation: 'TRANSNORD SA', siren: '318 552 007', adresse: 'ZI Nord, 80440 BOVES', ressemblance: 100, niveau: 'Très probable',
    indices: [{ texte: 'Même SIREN', sorte: 'pareil' }, { texte: 'Même nom', sorte: 'pareil' }], marque: 'Le plus probable', nonInscrit: false },
  { cle: 'D2', gestion: '004155', designation: 'TRANSNORD LOGISTIQUE', siren: '882 875 149', adresse: '', ressemblance: 24, niveau: 'À vérifier',
    indices: [{ texte: 'SIREN différent', sorte: 'different' }, { texte: 'Nom proche', sorte: 'proche' }], marque: null, nonInscrit: false },
]
function rapprochement(r: Partial<RapprochementCw> = {}): RapprochementCw {
  return {
    debiteur: false, faillite: true, aRetenue: false, deplie: false, traitee: false, retenue: null, rechSiren: '', rechRaison: '', tousDebiteurs: false,
    tousEtablissements: false, message: null, entites: [], resumeRapprochement: '', commandeSiren: '318 552 007', commandeRaison: 'TRANSNORD SA',
    commandeGestion: '—', rechercheOuverte: false, face: face(), propositions, texteDossier: '', pourquoi: null, ...r,
  }
}
const liens = (c: Element) => [...c.querySelectorAll('.rig-tcw__face-ligne')].map((l) => [l.querySelector('.rig-tcw__face-libelle')!.textContent, l.getAttribute('data-lien')])

describe('FaceAFace : la commande face a un dossier', () => {
  it('comme l\'image de la demande : trois lignes reliees, le verdict, ce qui distingue le dossier, « Retenir »', () => {
    const geste = vi.fn()
    const { container } = render(<FaceAFace geste={geste} r={rapprochement({ face: face({ dossier: dossier({ distinctions: ['gestion'] }) }) })} />)
    expect(liens(container)).toEqual([['N° de gestion', 'absent'], ['SIREN', 'pareil'], ['Raison sociale', 'pareil']])
    // Le lien se lit aussi sans la couleur.
    expect(screen.getAllByRole('img').map((f) => f.getAttribute('aria-label'))).toEqual(['rien à comparer', 'identique', 'identique'])
    expect(screen.getByRole<HTMLInputElement>('combobox', { name: 'Dossier concerné' }).value).toBe('004151')
    expect(container.querySelector('.rig-tcw__verdict')!.textContent).toBe('Aucun écart avec la commandeSe distingue par : n° de gestionRetenir')
    expect(container.querySelector('.rig-tcw__niveau')!.textContent).toBe('Très probable · 100 %')
    fireEvent.click(screen.getByText('Retenir'))
    expect(geste.mock.calls).toEqual([['Retenir', 'D1']])
  })

  it('une faute de frappe : les chiffres et les mots qui changent sont marques, le conseil precede les ecarts', () => {
    const { container } = render(<FaceAFace geste={vi.fn()} r={rapprochement({ commandeSiren: '318 550 207', commandeRaison: 'TRANSNORD', face: face({
      lienSiren: 'proche', lienRaison: 'proche', ressemblance: 80, niveau: 'Probable', conseil: 'Le SIREN ne diffère que d\'un rien.',
      dossier: dossier({ ecarts: ['SIREN reçu : 318 550 207 ≠ 318 552 007'] }) }) })} />)
    expect([...container.querySelectorAll('mark')].map((m) => m.textContent)).toEqual(['2', '0', 'SA'])
    const verdict = container.querySelector('.rig-tcw__verdict')!
    expect(verdict.className).toContain('rig-tcw__ligne-statut--attente')
    expect(verdict.textContent).toBe('Le SIREN ne diffère que d\'un rien.Diffère par : SIREN, raison socialeRetenir')
    expect(screen.getByText('Retenir').className).not.toContain('prudent')
  })

  it('une autre societe : le fil est coupe, le verdict le dit en rouge et « Retenir » n\'y invite pas', () => {
    const { container } = render(<FaceAFace geste={vi.fn()} r={rapprochement({ face: face({ lienSiren: 'different', ressemblance: 24, niveau: 'À vérifier',
      conseil: 'SIREN différent : sans doute une autre société.', dossier: dossier({ siren: '882 875 149', ecarts: ['SIREN reçu : a ≠ b'] }) }) })} />)
    expect(container.querySelector('[data-lien="different"] .rig-tcw__fil')!.textContent).toBe('≠')
    expect(container.querySelector('.rig-tcw__verdict')!.className).toContain('rig-tcw__ligne-statut--rejet')
    expect(screen.getByText('Retenir').className).toContain('rig-tcw__retenir--prudent')
  })

  it('le dossier est le bon mais une procedure collective y est ouverte : jamais « Aucun écart » en vert', () => {
    const { container } = render(<FaceAFace geste={vi.fn()} r={rapprochement({ face: face({ procedureCollective: true }) })} />)
    expect(container.querySelector('.rig-tcw__verdict')!.className).toContain('rig-tcw__ligne-statut--rejet')
    expect(container.querySelector('.rig-tcw__verdict')!.textContent).toContain('la non-faillite ne peut pas être certifiée')
  })

  it('aucun dossier ne ressemble : la commande reste lue, le SIREN inconnu est dit, rien a retenir, le champ invite a chercher', () => {
    const { container } = render(<FaceAFace geste={vi.fn()} r={rapprochement({ face: null, propositions: [] })} />)
    // Rien a comparer n'est pas une difference (demande du 18/12/2026, conv-2765) : « à compléter » en orange, jamais le ≠ rouge.
    expect(liens(container)).toEqual([['N° de gestion', 'absent'], ['SIREN', 'completer'], ['Raison sociale', 'completer']])
    expect(container.querySelector('.rig-tcw__fil--different')).toBeNull()
    expect(container.querySelector('.rig-tcw__face')!.textContent).not.toContain('≠')
    expect(screen.getAllByRole('img').map((f) => f.getAttribute('aria-label'))).toEqual(['rien à comparer', 'à compléter', 'à compléter'])
    expect(container.textContent).toContain('inconnu du greffe')
    expect(screen.queryByText('Retenir')).toBeNull()
    const champ = screen.getByRole<HTMLInputElement>('combobox')
    expect(champ.placeholder).toBe('Chercher un nom, un SIREN, une ville…')
    fireEvent.click(champ)
    expect(screen.getByRole('listbox').textContent).toContain('Aucun dossier ni non-inscrit du greffe ne ressemble à cette commande.')
  })

  it('chaque fil a sa bulle : ce que veut dire identique, presque, different, rien a comparer, a completer', () => {
    const bulles = (c: Element) => [...c.querySelectorAll('.rig-tcw__fil')].map((f) => f.getAttribute('title'))
    const { container, rerender } = render(<FaceAFace geste={vi.fn()} r={rapprochement({ face: face({ lienSiren: 'proche', lienRaison: 'different' }) })} />)
    const [absent, proche, different] = bulles(container)
    expect(absent).toMatch(/^Rien à comparer/)
    expect(proche).toMatch(/^Presque identique/)
    expect(different).toMatch(/^Différent/)
    rerender(<FaceAFace geste={vi.fn()} r={rapprochement({ face: face() })} />)
    expect(bulles(container)[1]).toMatch(/^Identique/)
    rerender(<FaceAFace geste={vi.fn()} r={rapprochement({ face: null, propositions: [] })} />)
    expect(bulles(container)[1]).toMatch(/^À compléter : le greffe ne connaît pas cette valeur/)
    expect(bulles(container).every((b) => b !== null && b.length > 0)).toBe(true)
  })

  it('certificat de non-faillite bloque : la procedure collective est une ligne coupee', () => {
    const { container } = render(<FaceAFace geste={vi.fn()} r={rapprochement({ face: face({ procedureCollective: true }) })} />)
    expect(liens(container)[3]).toEqual(['Certificat', 'different'])
    expect(container.textContent).toContain('Procédure collective ouverte')
  })
})

describe('FaceAFace : le champ qui propose le dossier le plus probable', () => {
  it('un clic ouvre les dossiers classes, la premiere ligne choisie ; Entree la prend, pour la comparer', () => {
    const geste = vi.fn()
    render(<FaceAFace geste={geste} r={rapprochement()} />)
    const champ = screen.getByRole('combobox')
    fireEvent.click(champ)
    const lignes = screen.getAllByRole('option')
    expect(lignes.map((l) => l.getAttribute('aria-selected'))).toEqual(['true', 'false'])
    expect(lignes[0]!.textContent).toContain('TRANSNORD SALe plus probable')
    expect(within(lignes[1]!).getByText('SIREN différent').className).toContain('rig-suggestions__indice--different')
    expect(within(lignes[1]!).getByText('24 %')).toBeTruthy()
    fireEvent.keyDown(champ, { key: 'ArrowDown' })
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(geste.mock.calls).toEqual([['Comparer', 'D2']])
    expect(screen.queryByRole('listbox')).toBeNull()
  })

  it('taper cherche apres une pause, une seule fois ; tant que la reponse manque, Entree ne prend pas une ligne d\'avant', () => {
    vi.useFakeTimers()
    const geste = vi.fn()
    const { rerender } = render(<FaceAFace geste={geste} r={rapprochement()} />)
    const champ = screen.getByRole('combobox')
    fireEvent.click(champ)
    fireEvent.change(champ, { target: { value: 'log' } })
    fireEvent.change(champ, { target: { value: 'logis' } })
    expect(screen.getByRole('status').textContent).toBe('Recherche de « logis »…')
    fireEvent.keyDown(champ, { key: 'Enter' })
    act(() => { vi.advanceTimersByTime(PAUSE_FRAPPE) })
    expect(geste.mock.calls).toEqual([['Proposer', 'logis']])
    rerender(<FaceAFace geste={geste} r={rapprochement({ texteDossier: 'logis', propositions: [propositions[1]!] })} />)
    expect(screen.getAllByRole('option')).toHaveLength(1)
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(geste.mock.calls.at(-1)).toEqual(['Comparer', 'D2'])
  })

  it('Echap ou quitter le champ referme sans rien prendre, et revient aux propositions de la commande', () => {
    vi.useFakeTimers()
    const geste = vi.fn()
    render(<FaceAFace geste={geste} r={rapprochement()} />)
    const champ = screen.getByRole<HTMLInputElement>('combobox')
    fireEvent.click(champ)
    fireEvent.change(champ, { target: { value: 'zzz' } })
    act(() => { vi.advanceTimersByTime(PAUSE_FRAPPE) })
    fireEvent.keyDown(champ, { key: 'Escape' })
    expect(geste.mock.calls).toEqual([['Proposer', 'zzz'], ['Proposer', '']])
    expect(champ.value).toBe('004151')
  })
})

describe('FaceType : le type que nomme le code produit', () => {
  const type = (n: Partial<NonOppositionCw> = {}): NonOppositionCw => ({
    sousTypes: [['FusionScission', 'Fusion ou scission', false], ['ReductionCapital', 'Réduction de capital', false], ['InjonctionDePayer', 'Injonction de payer', true]]
      .map(([valeur, libelle, inerte]) => ({ valeur: valeur as string, libelle: libelle as string, inerte: inerte as boolean, coche: false })),
    quantite: 1, quantiteActive: true, certificatDOpposition: false, controle: null, produit: 'CNO-RC', typeProbable: 'ReductionCapital', ...n,
  })

  it('un non-inscrit se dit non-inscrit, dans la liste comme en tete du comparatif', () => {
    const ni = { cle: 'N7', gestion: '2026NI00186', designation: 'GAMBIER Clément', nonInscrit: true }
    const { container } = render(<FaceAFace geste={vi.fn()} r={rapprochement({ face: face({ dossier: dossier(ni) }), propositions: [{ ...propositions[0]!, ...ni }] })} />)
    expect(container.querySelector('.rig-tcw__face-tete')!.textContent).toContain('NON-INSCRIT2026NI00186')
    fireEvent.click(screen.getByRole('combobox'))
    expect(screen.getByRole('option').textContent).toContain('Non-inscrit 2026NI00186 · SIREN 318 552 007')
  })

  it('CNO-RC propose « Réduction de capital » en premier, sa raison dite ; le prendre coche la case', () => {
    const geste = vi.fn()
    render(<FaceType n={type()} geste={geste} />)
    const champ = screen.getByRole('combobox', { name: 'Type de certificat' })
    fireEvent.click(champ)
    const lignes = screen.getAllByRole('option')
    expect(lignes[0]!.textContent).toBe('Réduction de capitalLe plus probableLa commande dit CNO-RC')
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(geste.mock.calls).toEqual([['SousType', { valeur: 'ReductionCapital', coche: true }]])
  })

  it('un type qui ne se delivre pas ici se lit mais ne se prend pas ; sans code produit, rien ne s\'affiche', () => {
    const geste = vi.fn()
    const { container, rerender } = render(<FaceType n={type({ produit: 'CNO-IP', typeProbable: 'InjonctionDePayer' })} geste={geste} />)
    fireEvent.click(screen.getByRole('combobox'))
    fireEvent.click(screen.getAllByRole('option')[0]!)
    expect(geste).not.toHaveBeenCalled()
    rerender(<FaceType n={type({ produit: '', typeProbable: null })} geste={geste} />)
    expect(container.textContent).toBe('')
  })

  it('un type qui ne se delivre pas ici (CNO-IP) n\'est jamais « Le plus probable » : le fil se coupe et la ligne le dit', () => {
    const { container } = render(<FaceType geste={vi.fn()} n={type({ produit: 'CNO-IP', typeProbable: 'InjonctionDePayer' })} />)
    expect(container.querySelector('.rig-tcw__face-ligne')!.getAttribute('data-lien')).toBe('different')
    expect(container.querySelector('.rig-tcw__ligne-statut--rejet')!.textContent).toBe('Injonction de payer : ce certificat relève du processus IP suivi, il ne se délivre pas ici.')
    fireEvent.click(screen.getByRole('combobox'))
    expect(screen.queryByText('Le plus probable')).toBeNull()
    expect(screen.getByText('La commande dit CNO-IP').className).toContain('rig-suggestions__indice--different')
  })
})

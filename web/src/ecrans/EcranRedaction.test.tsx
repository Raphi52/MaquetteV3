import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranRedaction, type Decision, type VueRedaction } from './EcranRedaction'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone, valeurAffichee } from '../test/zones'

afterEach(() => { cleanup(); retirerFauxPont() })

const compte = (c: HTMLElement) => c.querySelector('.rig-resultats-proc__compte')!.textContent
const valeur = valeurAffichee

// Les decisions que le pont rend (Pont/EcranRedaction.cs) : deux deliberees (sans appel prononce), deux prononcees.
const decision = (d: Partial<Decision> & Pick<Decision, 'id' | 'numero' | 'affaire' | 'delibere'>): Decision => ({
  typeDecision: '', sensGeneral: '', ressort: '', date: '', datePrevue: '', miseEnDelibere: '', prononce: '',
  avantDireDroit: '', contradictoire: '', executionProvisoire: '', debatsPublics: false, decisionPublique: false,
  mesureInstruction: false, documents: 0, mesures: [], ...d,
})
const decisions: Decision[] = [
  decision({ id: 1, numero: '2026J00121', affaire: 'AMITEL SAS - ouverture', delibere: true, typeDecision: 'Jugement d\'ouverture',
             ressort: 'Premier ressort', avantDireDroit: 'Non', contradictoire: 'Oui', executionProvisoire: 'Oui',
             miseEnDelibere: '20/02/2026 14:00 - Chambre 2', debatsPublics: true, decisionPublique: true, mesureInstruction: true,
             documents: 4, mesures: ['Expertise n°26EXP00114'] }),
  decision({ id: 2, numero: '2026J00121', affaire: 'AMITEL SAS - ouverture', delibere: true, typeDecision: 'Ordonnance' }),
  decision({ id: 3, numero: '2025J00088', affaire: 'MARTIN EURL - clôture', delibere: false, prononce: '20/09/2026', documents: 0 }),
]
const vue = (v: Partial<VueRedaction> = {}): VueRedaction => ({ decisions, mode: 'serveur', message: null, ...v })

describe('EcranRedaction', () => {
  it('garde la recherche, les appels et la décision sur trois panneaux indépendants en consultation et en saisie', async () => {
    const listes = [{ champ: 'Ressort', obligatoire: false, valeurs: [{ valeur: 'P', libelle: 'Premier ressort' }] }]
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue(), 'EcranRedaction.Listes': () => ({ listes }) })
    const { container } = render(<EcranRedaction />)
    const modifier = await screen.findByRole('button', { name: 'Modifier la décision' })
    const panneaux = container.querySelectorAll('.rig-proc__corps > .rig-panneau')
    expect(panneaux).toHaveLength(3)
    expect(screen.getByLabelText('Rechercher une affaire, un numéro…').closest('.rig-panneau')).toBe(panneaux[0])
    expect(container.querySelector('.rig-bascule--actif')?.closest('.rig-panneau')).toBe(panneaux[1])
    expect(screen.getByText('Expertise n°26EXP00114').closest('.rig-panneau')).toBe(panneaux[2])
    fireEvent.click(modifier)
    const choix = screen.getByRole('combobox', { name: 'Ressort' })
    expect(choix.closest('.rig-panneau')).toBe(panneaux[2])
    expect(choix.closest('.rig-zone--defile')).toBe(panneaux[2])
    expect(container.querySelector('.rig-panneau .rig-panneau')).toBeNull()
  })

  it('ouvre sur la première décision délibérée, ses champs, ses listes, ses caractères et ses mesures', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue() })
    const { container } = render(<EcranRedaction />)
    await screen.findByText('Expertise n°26EXP00114')
    expect(compte(container)).toBe('Décision judiciaire liée à 4 documents')
    expect(screen.getAllByRole('button', { name: '2026J00121 — AMITEL SAS - ouverture' })[0]!.className).toBe('rig-bascule rig-bascule--actif')
    expect(valeur('Type de décision')).toBe('Jugement d\'ouverture')
    expect(valeur('Mise en délibéré le')).toBe('20/02/2026 14:00 - Chambre 2')
    // Une date absente s'affiche « — » ; avant dire droit, contradictoire, execution provisoire : le libelle de leur liste.
    expect(valeur('Prononcé le')).toBe('—')
    expect([valeur('Avant dire droit'), valeur('Contradictoire'), valeur('Exécution provisoire')]).toEqual(['Non', 'Oui', 'Oui'])
    expect([...container.querySelectorAll('.rig-etat')].map((e) => `${e.textContent}:${e.className}`)).toEqual([
      'Débats publics:rig-etat rig-etat--ok', 'Décision publique:rig-etat rig-etat--ok', 'Mesure d\'instruction:rig-etat rig-etat--ok',
    ])
    expect(screen.getByText('Expertise n°26EXP00114').className).toBe('rig-table__mono')
  })

  it('deux décisions de la même instance restent deux lignes ; la seconde se choisit seule', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue() })
    const { container } = render(<EcranRedaction />)
    const lignes = await screen.findAllByRole('button', { name: '2026J00121 — AMITEL SAS - ouverture' })
    expect(lignes).toHaveLength(2)
    fireEvent.click(lignes[1]!)
    expect(lignes.map((b) => b.className)).toEqual(['rig-bascule', 'rig-bascule rig-bascule--actif'])
    expect(valeur('Type de décision')).toBe('Ordonnance')
    expect(compte(container)).toBe('Décision judiciaire liée à 0 documents')
  })

  it('la barre cherche dans la liste, par numéro ou par affaire ; Entrée choisit la première trouvée', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue() })
    const { container } = render(<EcranRedaction />)
    await screen.findByText('Expertise n°26EXP00114')
    const champ = screen.getByLabelText('Rechercher une affaire, un numéro…')
    const appels = () => container.querySelectorAll('.rig-criteres .rig-bascule').length
    fireEvent.change(champ, { target: { value: 'martin' } })
    expect([appels(), screen.queryByText('Aucune décision ne contient « martin ».') !== null]).toEqual([0, true])
    fireEvent.click(screen.getByRole('button', { name: 'Prononcé' }))
    expect(appels()).toBe(1)
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(valeur('Prononcé le')).toBe('20/09/2026')
  })

  it('l\'onglet Prononce liste les décisions prononcées ; une décision sans mesure le dit', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue() })
    const { container } = render(<EcranRedaction />)
    await screen.findByText('Expertise n°26EXP00114')
    fireEvent.click(screen.getByRole('button', { name: 'Prononcé' }))
    expect(screen.getByRole('button', { name: 'Prononcé' }).className).toBe('rig-onglet rig-onglet--actif')
    expect(screen.queryByRole('button', { name: '2026J00121 — AMITEL SAS - ouverture' })).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: '2025J00088 — MARTIN EURL - clôture' }))
    expect(compte(container)).toBe('Décision judiciaire liée à 0 documents')
    expect(valeur('Prononcé le')).toBe('20/09/2026')
    expect(screen.getByText('Aucune mesure liée à cette décision.')).toBeTruthy()
  })
})

// « À saisir / À lire » (conv-2576) : la decision se lit en tuiles ; « Modifier la décision » ouvre la tuile « À saisir » AVANT elles.
describe('EcranRedaction : « À saisir / À lire »', () => {
  it('« Modifier la décision » : les listes et les dates à saisir, l\'anneau des requis, puis « Valider » par le pont', async () => {
    const listes = [
      { champ: 'Sens général', obligatoire: true, valeurs: [{ valeur: 'F', libelle: 'Favorable' }] },
      { champ: 'Ressort', obligatoire: false, valeurs: [{ valeur: 'P', libelle: 'Premier ressort' }] },
    ]
    const pont = installerFauxPont({ 'EcranRedaction.Decisions': () => vue(), 'EcranRedaction.Listes': () => ({ listes }),
      'EcranRedaction.Valider': () => ({ fait: false, message: 'Refus du banc.', sansEcrivain: false, ids: [] }) })
    render(<EcranRedaction />)
    const lues = ['Type de décision', 'Sens général', 'Ressort', 'Exécution provisoire', 'Avant dire droit', 'Contradictoire', 'Date', 'Date prévue',
      'Mise en délibéré le', 'Prononcé le']
    fireEvent.click(await screen.findByRole('button', { name: 'Modifier la décision' }))
    expect(libellesZone('Décision judiciaire', 'à lire')).toEqual(lues)
    expect(libellesZone('Décision judiciaire', 'à saisir')).toEqual(['Sens général', 'Ressort', 'Date', 'Date prévue', 'Débats publics', 'Décision publique'])
    const [saisir, lire] = ['.rig-eg-zone--saisir', '.rig-eg-zone--lire'].map((z) => document.querySelector(z)!)
    expect(saisir!.compareDocumentPosition(lire!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    const anneau = () => document.querySelector('.rig-eg-requis')!.textContent
    expect(anneau()).toBe('Champs requis 0 / 1')
    fireEvent.change(screen.getByLabelText('Sens général', { selector: 'select, input' }), { target: { value: 'F' } })
    expect(anneau()).toBe('Champs requis 1 / 1')
    fireEvent.click(screen.getByRole('button', { name: 'Valider' }))
    expect((await screen.findByRole('alert')).textContent).toBe('Refus Refus du banc.')
    expect(pont.appels).toHaveBeenCalledWith('EcranRedaction.Valider', 1, expect.objectContaining({ 'Sens général': 'F', 'Ressort': 'P', 'Débats publics': '1' }))
  })
})

// D'ou viennent les decisions (plan « RIG v3 100 % fonctionnel », lot 10) : la demonstration est marquee « exemple », la base
// ne l'est pas, une panne montre son motif et AUCUNE decision (Pont/EcranRedactionBase.cs).
describe('EcranRedaction : provenance des décisions', () => {
  it('sans serveur, les décisions de démonstration sont marquées « exemple »', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue({ mode: 'demo' }) })
    const { container } = render(<EcranRedaction />)
    await screen.findByText('Expertise n°26EXP00114')
    expect(container.querySelector('[role="note"]')!.textContent).toContain('Décisions de démonstration')
  })

  it('branche au serveur, les décisions de la base, sans mention', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue() })
    const { container } = render(<EcranRedaction />)
    await screen.findByText('Expertise n°26EXP00114')
    expect(container.querySelector('[role="note"]')).toBeNull()
  })

  // La lecture s'arrete au plafond (LectureRedaction.Plafond, 500 ; 689 decisions dans la copie de dev) : l'ecran le dit.
  it('liste coupée au plafond : « n décisions affichées sur total »', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue({ total: 5 }) })
    const { container } = render(<EcranRedaction />)
    await screen.findByText('Expertise n°26EXP00114')
    expect(container.querySelector('[role="note"]')!.textContent).toBe('3 décisions affichées sur 5 : la liste s\'arrête au plafond de lecture.')
  })

  it('liste complete (total = décisions lues) : rien à dire', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => vue({ total: 3 }) })
    const { container } = render(<EcranRedaction />)
    await screen.findByText('Expertise n°26EXP00114')
    expect(container.querySelector('[role="note"]')).toBeNull()
  })

  it('en panne, le motif et aucune décision (jamais la démonstration a la place)', async () => {
    installerFauxPont({ 'EcranRedaction.Decisions': () => ({ decisions: [], mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.' }) })
    const { container } = render(<EcranRedaction />)
    expect((await screen.findByRole('alert')).textContent).toContain('La base du greffe 3801 ne répond pas.')
    expect(container.querySelectorAll('.rig-bascule')).toHaveLength(0)
    expect(screen.getByText('Aucun appel d\'affaire délibéré')).toBeTruthy()
  })
})

// « Imprimer la Minute seule » (OPE_REDA_3_PROJET_REVISE_A_RENDRE ; lot 8 du plan-9ec7f16d) : offert a l'etat « révisé à rendre » seulement.
describe('EcranRedaction : imprimer la minute seule', () => {
  const listes = [{ champ: 'Ressort', obligatoire: false, valeurs: [{ valeur: 'P', libelle: 'Premier ressort' }] }]
  const reponses = (minute: () => unknown) => ({ 'EcranRedaction.Decisions': () => vue({ decisions: [
    decision({ id: 1, numero: '2026J1', affaire: 'A', delibere: true, reviseARendre: true }), decision({ id: 2, numero: '2026J2', affaire: 'B', delibere: true })] }),
  'EcranRedaction.Listes': () => ({ listes }), 'EcranRedaction.ImprimerMinute': minute })

  it('la demande pour la décision ouverte et montre son édition, sous elle seule', async () => {
    const pont = installerFauxPont(reponses(() => ({ fait: true, message: 'Minute au tableau.', sansEcrivain: false, ids: ['1'],
      editions: [{ document: '2026J1 MINUTE', destinataire: '', lot: '', etat: 'À générer', idEdition: 77 }] })))
    render(<EcranRedaction />)
    fireEvent.click(await screen.findByRole('button', { name: 'Imprimer la minute seule' }))
    expect(await screen.findByText('Minute au tableau.')).toBeTruthy()
    expect(pont.appels).toHaveBeenCalledWith('EcranRedaction.ImprimerMinute', 1)
    expect(screen.getByText('2026J1 MINUTE')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: '2026J2 — B' }))
    expect(screen.queryByText('2026J1 MINUTE')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Imprimer la minute seule' })).toBeNull()
  })

  it('« Impression légale » s’offre aux deux états de RIG v2, et la décision se relit après elle', async () => {
    let lues = 0
    const pont = installerFauxPont({ ...reponses(() => null),
      'EcranRedaction.Decisions': () => { lues++; return vue({ decisions: [decision({ id: 1, numero: '2026J1', affaire: 'A', delibere: true, imprimable: true }),
        decision({ id: 2, numero: '2026J2', affaire: 'B', delibere: true })] }) },
      'EcranRedaction.ImprimerLegale': () => ({ fait: true, message: 'Impression légale faite.', sansEcrivain: false, ids: ['1'],
        editions: [{ document: '2026J1 GROSSE', destinataire: 'Maître', lot: '', etat: 'À générer', idEdition: 78 }] }) })
    render(<EcranRedaction />)
    fireEvent.click(await screen.findByRole('button', { name: 'Impression légale' }))
    expect(await screen.findByText('Impression légale faite.')).toBeTruthy()
    expect(pont.appels).toHaveBeenCalledWith('EcranRedaction.ImprimerLegale', 1)
    expect(screen.getByText('2026J1 GROSSE')).toBeTruthy()
    await waitFor(() => expect(lues).toBe(2))
    fireEvent.click(screen.getByRole('button', { name: '2026J2 — B' }))
    expect(screen.queryByRole('button', { name: 'Impression légale' })).toBeNull()
  })

  it('un refus se dit, sans édition', async () => {
    installerFauxPont(reponses(() => ({ fait: false, message: 'La décision est bloquée.', sansEcrivain: false, ids: [] })))
    render(<EcranRedaction />)
    fireEvent.click(await screen.findByRole('button', { name: 'Imprimer la minute seule' }))
    expect(await screen.findByText('La décision est bloquée.')).toBeTruthy()
    expect(screen.queryByText(/MINUTE/)).toBeNull()
  })

  it('remet une expédition aux destinataires coches ; la grosse attend la signature', async () => {
    const recus: unknown[][] = []
    const listes = [{ champ: 'Ressort', obligatoire: false, valeurs: [] }]
    installerFauxPont({
      'EcranRedaction.Decisions': () => vue({ decisions: [decision({ id: 7, numero: '2026J00007', affaire: 'ALFA', delibere: true, remettable: true })] }),
      'EcranRedaction.Listes': () => ({ listes }),
      'EcranRedaction.Destinataires': () => ({ destinataires: [{ cle: 'LIQ/6', nom: 'Le liquidateur', code: 'LIQ', coffre: true }, { cle: 'PART_D/9', nom: 'La partie', code: 'PART_D', coffre: false }] }),
      'EcranRedaction.Remettre': (...a: unknown[]) => { recus.push(a); return { fait: true, message: 'Expédition remise.' } },
    })
    render(<EcranRedaction />)
    fireEvent.click(await screen.findByRole('button', { name: 'Expédition' }))
    expect(screen.queryByRole('button', { name: 'Première grosse' })).toBeNull()
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Le liquidateur — coffre-fort' }))
    fireEvent.click(screen.getByRole('button', { name: 'Remettre' }))
    await screen.findByText('Expédition remise.')
    expect(recus).toEqual([[7, 'expedition', ['LIQ/6'], false]])
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Remettre' })).toBeNull())
  })
})

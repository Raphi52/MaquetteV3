import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { EcranJarvitel } from './EcranJarvitel'

afterEach(() => { cleanup(); retirerFauxPont() })
const initial = { instant: '2026-12-13T10:00:00Z', revision: 1, auteur: 'Jarvitel', etat: 'Attente', motif: 'Import du journal' }
const blocage = { ...initial, etat: 'ADecider', motif: 'Format inconnu',
  conseil: { options: [{ choix: 'Multiligne', consequence: 'Garde le texte' }], recommandation: 'Demander le format' } }
const dossier = { suivi: '82GB-7D34', revision: 1, greffe: '9901', origine: 'Signalement', etat: 'ADecider',
  messages: [{ instant: initial.instant, source: 'Declarant', texte: '<script>exemple</script>' }], carnet: [initial, blocage] }
const tests = { ...dossier, suivi: '87CD-8TQP', origine: 'Detection', etat: 'Tests', messages: [],
  carnet: [initial, { ...initial, etat: 'Tests', motif: 'Proposition testée' }] }
const serveur = (...interventions: unknown[]) => ({ mode: 'serveur', message: null, interventions })
const ouvrir = () => render(<EcranJarvitel theme="sombre" limite={1000} fenetre={vi.fn()} />)
const bouton = (name: RegExp) => screen.getByRole('button', { name })
const decisions = () => fireEvent.click(bouton(/Décisions en attente/))

it('garde la détection et montre le déclarant du fil actif, même après un message automatique', async () => {
  const automatique = { instant: initial.instant, source: 'Jarvitel', texte: 'Analyse ouverte.' }
  const signalement = { ...automatique, source: 'Declarant', texte: 'La cellule est coupée.' }
  let messages = [automatique]
  installerFauxPont({ 'EcranJarvitel.Lire': () => serveur({ ...tests, etat: 'ADecider', messages,
    carnet: [initial, blocage] }) })
  ouvrir()
  await screen.findByRole('button', { name: /87CD-8TQP/ })
  decisions()
  expect(screen.queryByLabelText('Demander une précision')).toBeNull()
  messages = [automatique, signalement]
  fireEvent.click(bouton(/Actualiser/))
  const ligne = await screen.findByRole('button', { name: /La cellule est coupée/ })
  expect(ligne.textContent).toContain('Détection automatique')
  expect(screen.getByRole('article').textContent).toContain(signalement.texte)
  expect(screen.getByRole('article').textContent).toContain(automatique.texte)
  expect(screen.getByLabelText('Demander une précision')).toBeTruthy()
})

it('conserve le dernier blocage et ses choix après rattachement, question et complément', async () => {
  const question = { instant: initial.instant, source: 'Jarvitel', texte: 'Quel tableur ?' }
  const complement = { ...question, source: 'Declarant', texte: 'Celui du poste de test.' }
  const trace = { ...initial, etat: 'ADecider' }
  const mixte = { ...dossier, origine: 'Detection', revision: 4, messages: [...dossier.messages, question, complement],
    carnet: [initial, { ...trace, motif: 'Ancien blocage' }, { ...initial, action: 'Repondre' }, blocage,
      { ...trace, motif: 'Signalement SOC-022 rattaché.' }, { ...trace, action: 'Preciser', motif: question.texte },
      { ...trace, motif: 'Complément reçu.' }] }
  installerFauxPont({ 'EcranJarvitel.Lire': () => serveur(mixte) })
  ouvrir()
  const article = await screen.findByRole('article')
  expect(article.textContent).toContain('<script>exemple</script>')
  expect(article.textContent).toContain(complement.texte)
  decisions()
  const section = screen.getByRole('heading', { name: 'Pourquoi le travail est suspendu' }).parentElement!
  expect(within(section).getByText(blocage.motif)).toBeTruthy()
  expect(within(section).getByText('Garde le texte')).toBeTruthy()
  expect(within(section).getByText('Demander le format')).toBeTruthy()
  expect(screen.getByRole('article').textContent).toContain(complement.texte)
  fireEvent.click(bouton(/Multiligne/))
  expect((screen.getByRole('textbox') as HTMLTextAreaElement).value).toBe('Multiligne')
})

it('sépare les tests des livraisons, filtre les attentes au clavier et traite le texte comme du texte', async () => {
  installerFauxPont({ 'EcranJarvitel.Lire': () => serveur(tests, dossier) })
  ouvrir()
  expect(await screen.findByText('Proposition testée')).toBeTruthy()
  expect(screen.queryByText(/livré et vérifié/i)).toBeNull()
  fireEvent.keyDown(window, { key: '2', ctrlKey: true })
  expect(screen.queryByText(/87CD-8TQP/)).toBeNull()
  expect(screen.getByText('Garde le texte')).toBeTruthy()
  expect(screen.getByText('Demander le format')).toBeTruthy()
  fireEvent.click(bouton(/Multiligne/))
  expect((screen.getByLabelText('Trancher') as HTMLInputElement).checked).toBe(true)
  expect((screen.getByRole('textbox') as HTMLTextAreaElement).value).toBe('Multiligne')
  expect(document.activeElement).toBe(screen.getByRole('textbox'))
  expect(screen.getAllByText('<script>exemple</script>').length).toBeGreaterThan(0)
  expect(document.querySelector('script')).toBeNull()
  fireEvent.keyDown(window, { key: '1', ctrlKey: true })
  expect(bouton(/87CD-8TQP/)).toBeTruthy()
})

it('montre la version restaurée et les mesures du reçu, même si la candidate est différente', async () => {
  const livraison = { pilote: 'local', preuve: 'reçu vérifié', version: 'candidate', servie: 'précédente',
    commandes: [{ commande: 'GET essai local', code: 200, empreinte: 'empreinte HTTP' }] }
  const restauration = { ...initial, etat: 'RetourArriere', livraison, motif: 'Retour contrôlé' }
  installerFauxPont({ 'EcranJarvitel.Lire': () => serveur({ ...tests, etat: restauration.etat, carnet: [initial, restauration] }) })
  ouvrir()
  fireEvent.click(await screen.findByText('Contrôles et reçu (1)'))
  expect(screen.getByText('Version servie').nextElementSibling?.textContent).toBe('précédente')
  expect(screen.getByText('Version candidate').nextElementSibling?.textContent).toBe('candidate')
  expect(screen.getByText('Code 200')).toBeTruthy()
  expect(screen.getByText('Page reçue')).toBeTruthy()
  expect(screen.queryByText(/livré et vérifié/i)).toBeNull()
})

it('isole la question publique, refuse le double clic et garde le suivi au carnet', async () => {
  let terminer!: (valeur: ReturnType<typeof serveur>) => void
  const reponse = new Promise<ReturnType<typeof serveur>>(resolve => { terminer = resolve })
  const pont = installerFauxPont({ 'EcranJarvitel.Lire': () => serveur(dossier), 'EcranJarvitel.Decider': () => reponse })
  ouvrir()
  await screen.findByRole('button', { name: /82GB-7D34/ })
  decisions()
  fireEvent.click(screen.getByLabelText('Trancher'))
  const texte = '  Conserver\nle texte. '
  fireEvent.change(screen.getByRole('textbox'), { target: { value: texte } })
  fireEvent.click(screen.getByLabelText('Demander une précision'))
  expect((screen.getByRole('textbox') as HTMLTextAreaElement).value).toBe('')
  expect(bouton(/Envoyer la question/).hasAttribute('disabled')).toBe(true)
  fireEvent.click(screen.getByLabelText('Trancher'))
  const boutonDecision = bouton(/Enregistrer et reprendre/)
  fireEvent.click(boutonDecision)
  fireEvent.click(boutonDecision)
  expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranJarvitel.Decider')).toEqual([
    ['EcranJarvitel.Decider', { suivi: dossier.suivi, revision: 1, action: 'Trancher', texte }],
  ])
  terminer(serveur({ ...dossier, etat: 'Attente', revision: 2,
    carnet: [...dossier.carnet, { ...initial, auteur: 'banc.exploitation', action: 'Trancher', revision: 2, motif: texte }] }))
  expect(await screen.findByText(/Aucune décision en attente/)).toBeTruthy()
  fireEvent.click(bouton(/Carnet des interventions/))
  expect(screen.getByText(/banc.exploitation/)).toBeTruthy()
  expect(screen.getByText('Conserver le texte.').textContent).toBe(texte)
})

it('signale un conflit, interdit la répétition et relit le refus', async () => {
  let liste = serveur(dossier)
  installerFauxPont({ 'EcranJarvitel.Lire': () => liste,
    'EcranJarvitel.Decider': () => ({ mode: 'conflit', message: 'Révision dépassée', interventions: [] }) })
  ouvrir()
  await screen.findByRole('button', { name: /82GB-7D34/ })
  decisions()
  fireEvent.change(screen.getByRole('textbox'), { target: { value: 'Instruction interne' } })
  fireEvent.keyDown(screen.getByRole('textbox'), { key: 'Enter', ctrlKey: true })
  expect((await screen.findByRole('alert')).textContent).toContain('Révision dépassée')
  expect(bouton(/Enregistrer et reprendre/).hasAttribute('disabled')).toBe(true)
  liste = serveur({ ...dossier, etat: 'Refuse', revision: 2 })
  fireEvent.keyDown(window, { key: 'F5' })
  expect(await screen.findByText(/Aucune décision en attente/)).toBeTruthy()
})

it('affiche le chargement, l’erreur, le vide et efface les données après un refus', async () => {
  let n = 0
  installerFauxPont({ 'EcranJarvitel.Lire': () => {
    if (++n === 1) throw new Error('détail technique')
    if (n === 2) return serveur()
    if (n === 3) return serveur(dossier)
    return { mode: 'refus', message: 'Accès refusé', interventions: [] }
  } })
  ouvrir()
  expect(screen.getByText(/Chargement/)).toBeTruthy()
  expect((await screen.findByRole('alert')).textContent).not.toContain('technique')
  fireEvent.click(bouton(/Actualiser/))
  expect(await screen.findByText(/Aucune intervention/)).toBeTruthy()
  fireEvent.click(bouton(/Actualiser/))
  await screen.findByRole('button', { name: /82GB-7D34/ })
  fireEvent.click(bouton(/Actualiser/))
  await waitFor(() => expect(screen.getByRole('alert').textContent).toContain('Accès refusé'))
  expect(screen.queryByText(/82GB-7D34/)).toBeNull()
})

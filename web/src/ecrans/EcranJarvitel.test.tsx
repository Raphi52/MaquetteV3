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

// Les demandes du chat (Pont/CarnetJarvitel.cs) : hors pilote, l'écran ne montre qu'elles ; Amitel y voit ce qui a été
// demandé, pourquoi, ce qui a changé (commits et fichiers), accepte ou refuse une envie, et annule une modification.
const message = (fil: string, texte: string) =>
  ({ fil, instant: '2026-12-14T09:49:00+01:00', ecran: 'Accueil', codeEcran: null, agent: 'FSI ADMINSINTES', greffe: 'RIG_DEV (3801)', texte, capture: 'c.png' })
const envie = { demande: { message: message('conv-2543', 'tu peux mettre une meilleure police sur les onglets ?'), nature: 'Envie',
  pourquoi: 'Un changement d’apparence souhaité.', etat: 'AAccorder', decisions: [], annulation: [] }, commits: [], annulations: [] }
const commit = { sha: 'a'.repeat(40), court: '58308eb3', instant: '2026-12-14T10:04:03+01:00',
  sujet: 'fix(onglets): police plus lisible (conv-2600)', fichiers: ['wwwroot/rig-accueil.css'] }
const faite = { demande: { message: message('conv-2600', 'l’export sort 20 dossiers sur 48'), nature: 'Bug',
  pourquoi: 'Un résultat faux.', etat: 'Lancee', annulation: [],
  decisions: [{ instant: '2026-12-14T09:50:00+01:00', auteur: 'Jarvitel', action: 'Correction lancée (bug)', motif: null }] },
  commits: [commit], annulations: [] }

it('hors pilote, montre les demandes du chat : pourquoi, ce qui a changé, accepter et annuler', async () => {
  let demandes: unknown[] = [envie, faite]
  const pont = installerFauxPont({
    'EcranJarvitel.Lire': () => ({ mode: 'absent', message: null, interventions: [] }),
    'EcranJarvitel.Demandes': () => ({ message: null, demandes }),
    'EcranJarvitel.Accepter': () => {
      demandes = [{ ...envie, demande: { ...envie.demande, etat: 'Lancee' } }, faite]
      return { message: 'Accordé : Autowin lance la modification.', demandes }
    },
    'EcranJarvitel.Annuler': () => {
      demandes = [demandes[0], { ...faite, demande: { ...faite.demande, etat: 'Annulee' }, annulations: [{ ...commit, court: 'b1b2b3b4', sujet: 'Revert "fix(onglets)…"' }] }]
      return { message: 'Annulé : 1 modification(s) défaite(s) dans le dépôt local.', demandes }
    },
  })
  ouvrir()
  await screen.findByRole('button', { name: /meilleure police/ })
  expect(screen.queryByRole('button', { name: /Carnet des interventions/ })).toBeNull()
  expect(screen.queryByRole('alert')).toBeNull()
  expect(screen.getByRole('button', { name: /À accorder/ }).textContent).toContain('1')
  const article = screen.getByRole('article')
  expect(article.textContent).toContain('En attente d’accord')
  expect(article.textContent).toContain('Un changement d’apparence souhaité.')
  expect(article.textContent).toContain('conv-2543')
  expect(article.textContent).toContain('Rien : le code n’a pas été modifié.')
  fireEvent.change(screen.getByLabelText(/Motif/), { target: { value: 'Validé par Raphaël' } })
  fireEvent.click(bouton(/Accepter et lancer/))
  expect(await screen.findByText('Accordé : Autowin lance la modification.')).toBeTruthy()
  expect(pont.appels).toHaveBeenCalledWith('EcranJarvitel.Accepter', { fil: 'conv-2543', motif: 'Validé par Raphaël' })
  expect(screen.getByRole('article').textContent).toContain('Correction en cours')

  fireEvent.click(screen.getByRole('button', { name: /export sort 20 dossiers/ }))
  const detail = screen.getByRole('article')
  expect(detail.textContent).toContain('Ce qui a changé (1)')
  expect(detail.textContent).toContain('58308eb3')
  expect(detail.textContent).toContain('wwwroot/rig-accueil.css')
  fireEvent.click(bouton(/Annuler cette modification/))
  expect(pont.appels).not.toHaveBeenCalledWith('EcranJarvitel.Annuler', expect.anything())
  fireEvent.click(bouton(/Confirmer l’annulation/))
  expect(await screen.findByText(/Annulé : 1 modification/)).toBeTruthy()
  expect(pont.appels).toHaveBeenCalledWith('EcranJarvitel.Annuler', { fil: 'conv-2600', motif: null })
  expect(screen.getByRole('article').textContent).toContain('Annulé par')
  expect(screen.queryByRole('button', { name: /Annuler cette modification/ })).toBeNull()
})

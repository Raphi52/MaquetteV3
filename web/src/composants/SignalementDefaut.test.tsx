import { afterEach, describe, expect, it } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { Application } from './Application'
import { demanderSignalement, estToucheSignalement, SignalementDefaut, type ContexteSignalement, type ResultatSignalement } from './SignalementDefaut'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { vueApplication } from '../test/plan'

afterEach(() => { cleanup(); retirerFauxPont() })

// Ce qui part sans saisie (ecran, greffe, agent, version, heure, derniere erreur) est pris par Pont/EcranSignalement.cs ;
// l'identifiant de suivi est donne par le serveur (tests/SocleBetaCheck, SOC-022 CA06). Ici : le geste et ce que voit l'agent.
function contexte(partiel: Partial<ContexteSignalement> = {}): ContexteSignalement {
  return {
    mode: 'serveur', ecran: 'Compteurs de numéros', codeEcran: 'PROC_COMPTEURS_NUM', codeGreffe: '4302', greffe: 'Le Puy (4302)',
    agent: 'Jeanne Dupont', version: '2026.1.0', heure: '21/11/2026 14:32', derniereErreur: 'Q3VZ-81HD', ...partiel,
  }
}

function resultat(partiel: Partial<ResultatSignalement> = {}): ResultatSignalement {
  return {
    envoye: true, suivi: 'H8RZ-4K2Q', contexte: contexte(),
    message: 'Défaut signalé à Amitel. Identifiant de suivi H8RZ-4K2Q : donnez-le si l\'assistance d\'Amitel vous rappelle.', ...partiel,
  }
}

describe('SignalementDefaut', () => {
  it('Jarvitel reprend le même suivi après un complément et une réouverture au clavier', async () => {
    const messages = [{ instant: '2026-12-13T12:00:00Z', source: 'Declarant', texte: 'Le tri disparaît.' }]
    const fil = () => ({ suivi: 'H8RZ-4K2Q', revision: messages.length, etat: 'Attente', messages })
    let envoye = false
    const pont = installerFauxPont({
      'EcranSignalement.Preparer': () => contexte({ jarvitel: true }),
      'EcranSignalement.Envoyer': () => { envoye = true; return resultat({ contexte: contexte({ jarvitel: true }) }) },
      'FilJarvitel.MesEchanges': () => envoye ? [fil()] : [],
      'FilJarvitel.Completer': (_suivi, _revision, texte) => {
        messages.push({ instant: '2026-12-13T12:02:00Z', source: 'Declarant', texte: String(texte) })
        return fil()
      },
    })
    render(<SignalementDefaut ecran={{ nom: 'Accueil', code: null }} />)
    const ouvrir = () => fireEvent.keyDown(document, { key: 'D', ctrlKey: true, shiftKey: true })
    ouvrir()
    fireEvent.change(await screen.findByRole('textbox'), { target: { value: messages[0]!.texte } })
    fireEvent.click(screen.getByText('Envoyer à Amitel'))
    expect(await screen.findByText('En attente de prise en charge')).toBeTruthy()
    expect(screen.getByLabelText('Identifiant de suivi').textContent).toBe('H8RZ-4K2Q')
    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'Au retour à la liste.' } })
    fireEvent.click(screen.getByText('Ajouter le complément'))
    expect(await screen.findByText('Au retour à la liste.')).toBeTruthy()
    fireEvent.click(screen.getByText('Nouveau signalement'))
    await screen.findByRole('combobox', { name: 'Mes échanges' })
    expect(screen.getByLabelText('Ce que vous avez constaté, en une phrase')).toBeTruthy()
    fireEvent.click(screen.getByText('Annuler'))
    ouvrir()
    expect(await screen.findByText('Au retour à la liste.')).toBeTruthy()
    expect(screen.getByText('Le tri disparaît.')).toBeTruthy()
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranSignalement.Envoyer')).toHaveLength(1)
    expect(pont.appels).toHaveBeenCalledWith('FilJarvitel.Completer', 'H8RZ-4K2Q', 1, 'Au retour à la liste.')
  })

  it('la panne de Jarvitel laisse envoyer et garde le reçu SOC-022', async () => {
    const c = contexte({ jarvitel: true })
    installerFauxPont({
      'EcranSignalement.Preparer': () => c,
      'EcranSignalement.Envoyer': () => resultat({ contexte: c }),
      'FilJarvitel.MesEchanges': () => { throw new Error('panne interne') },
    })
    render(<SignalementDefaut ecran={{ nom: 'Accueil', code: null }} />)
    act(() => demanderSignalement())
    fireEvent.change(await screen.findByRole('textbox'), { target: { value: 'Le tri disparaît.' } })
    fireEvent.click(screen.getByText('Envoyer à Amitel'))
    expect((await screen.findByLabelText('Identifiant de suivi')).textContent).toBe('H8RZ-4K2Q')
    expect(await screen.findByText(/Jarvitel est indisponible/)).toBeTruthy()
    expect(screen.queryByText(/panne interne|En attente de prise en charge/)).toBeNull()
  })
  it('SOC-022 CA06 : le bouton de l\'en-tete ouvre la boite sur l\'ecran ouvert, avec ce qui part sans saisie', async () => {
    const pont = installerFauxPont({ 'EcranSignalement.Preparer': () => contexte() })
    render(<SignalementDefaut ecran={{ nom: 'Compteurs de numéros', code: 'PROC_COMPTEURS_NUM' }} />)
    expect(screen.queryByRole('dialog')).toBeNull()
    act(() => demanderSignalement())
    const boite = await screen.findByRole('dialog', { name: 'Signaler un défaut' })
    expect(pont.appels).toHaveBeenCalledWith('EcranSignalement.Preparer', 'Compteurs de numéros', 'PROC_COMPTEURS_NUM')
    const part = screen.getByLabelText('Ce qui part avec votre phrase').textContent!
    for (const t of ['Compteurs de numéros', 'Le Puy (4302)', 'Jeanne Dupont', '2026.1.0', '21/11/2026 14:32', 'Q3VZ-81HD']) expect(part).toContain(t)
    expect((screen.getByRole('button', { name: 'Envoyer à Amitel' }) as HTMLButtonElement).disabled).toBe(true)
    expect(boite).toBeTruthy()
  })

  it('SOC-022 CA06 : l\'agent ecrit une phrase, envoie, et lit l\'identifiant de suivi', async () => {
    const pont = installerFauxPont({ 'EcranSignalement.Preparer': () => contexte(), 'EcranSignalement.Envoyer': () => resultat() })
    render(<SignalementDefaut ecran={{ nom: 'Compteurs de numéros', code: 'PROC_COMPTEURS_NUM' }} />)
    act(() => demanderSignalement())
    fireEvent.change(await screen.findByLabelText('Ce que vous avez constaté, en une phrase'),
      { target: { value: 'Le numéro rendu ne réapparaît pas.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Envoyer à Amitel' }))
    expect((await screen.findByLabelText('Identifiant de suivi')).textContent).toBe('H8RZ-4K2Q')
    expect(screen.getByRole('status').textContent).toBe('Défaut signalé')
    expect(pont.appels).toHaveBeenCalledWith('EcranSignalement.Envoyer',
      { phrase: 'Le numéro rendu ne réapparaît pas.', ecran: 'Compteurs de numéros', codeEcran: 'PROC_COMPTEURS_NUM' })
    fireEvent.click(screen.getByRole('button', { name: 'Fermer' }))
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('SOC-022 CA06 : Ctrl Maj D ouvre la boite de partout, meme dans un champ ; Echap la ferme seule', async () => {
    installerFauxPont({ 'EcranSignalement.Preparer': () => contexte({ ecran: 'Accueil', codeEcran: null, derniereErreur: null }) })
    render(<><input aria-label="un champ" /><SignalementDefaut ecran={{ nom: 'Accueil', code: null }} /></>)
    fireEvent.keyDown(screen.getByLabelText('un champ'), { key: 'D', ctrlKey: true, shiftKey: true })
    expect(await screen.findByRole('dialog')).toBeTruthy()
    expect(screen.getByLabelText('Ce qui part avec votre phrase').textContent).toContain('aucune dans cette session')
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('sans serveur, rien ne part : la boite le dit et ne montre aucun identifiant', async () => {
    installerFauxPont({
      'EcranSignalement.Preparer': () => contexte({ mode: 'demo' }),
      'EcranSignalement.Envoyer': () => resultat({ envoye: false, suivi: null, contexte: contexte({ mode: 'demo' }),
        message: 'Démonstration : sans serveur de RIG, le défaut ne part pas chez Amitel (aucun identifiant de suivi).' }),
    })
    render(<SignalementDefaut ecran={{ nom: 'Accueil', code: null }} />)
    act(() => demanderSignalement())
    fireEvent.change(await screen.findByLabelText('Ce que vous avez constaté, en une phrase'), { target: { value: 'essai' } })
    fireEvent.click(screen.getByRole('button', { name: 'Envoyer à Amitel' }))
    expect((await screen.findByRole('alert')).textContent).toContain('ne part pas chez Amitel')
    expect(screen.queryByLabelText('Identifiant de suivi')).toBeNull()
  })

  it('la touche : Ctrl (ou Cmd) + Maj + D, sans Alt (AltGr), pas une touche tenue', () => {
    const t = (p: Partial<KeyboardEvent>) => estToucheSignalement({ ctrlKey: false, metaKey: false, shiftKey: false, altKey: false, key: '', repeat: false, ...p })
    expect(t({ ctrlKey: true, shiftKey: true, key: 'D' })).toBe(true)
    expect(t({ metaKey: true, shiftKey: true, key: 'd' })).toBe(true)
    expect(t({ ctrlKey: true, key: 'd' })).toBe(false)
    expect(t({ ctrlKey: true, shiftKey: true, altKey: true, key: 'D' })).toBe(false)
    expect(t({ ctrlKey: true, shiftKey: true, key: 'D', repeat: true })).toBe(false)
  })
})

// LE COMPLEMENT COMMENCE NE SE PERD PAS (23/12/2026, plan-faba250a, lot 13) : la page est l'application entiere, demontee puis remontee ; seul
// ce que le C# garde (Pont/SaisiesServeur.cs, simule ici par `base`) passe d'une ouverture a l'autre.
describe('Compléter un signalement, le programme fermé puis rouvert', () => {
  const A = '82GB-7D34', B = 'Y9J6-T8AR', NEUF = 'H8RZ-4K2Q'
  type Gardee = { ecran: string; contexte: string; contenu: string; le: string }
  const base = new Map<string, Gardee>()
  let suivis: { suivi: string; revision: number; etat: string; messages: object[] }[] = []
  const echange = (suivi: string, texte: string) =>
    ({ suivi, etat: 'Attente', revision: 1, messages: [{ source: 'Declarant', instant: '2026-12-23T10:00:00Z', texte }] })
  afterEach(() => { base.clear() })

  function demarrer(completer: (suivi: string, texte: string) => unknown = () => { throw new Error('409') }) {
    cleanup()
    const c = contexte({ jarvitel: true })
    installerFauxPont({
      'Saisies.Lire': () => [...base.values()],
      'Saisies.Deposer': (_page, ecran, ctx, contenu) => {
        const cle = `${String(ecran)}|${String(ctx)}`
        if (contenu === null) base.delete(cle)
        else base.set(cle, { ecran: String(ecran), contexte: String(ctx), contenu: String(contenu), le: '2026-12-23T14:05:00' })
      },
      'EcranAide.AOuvrirAuDemarrage': () => null,
      'EcranSignalement.Preparer': () => c,
      'EcranSignalement.Envoyer': () => { suivis = [echange(NEUF, 'Neuf.'), ...suivis]; return resultat({ suivi: NEUF, contexte: c }) },
      'FilJarvitel.MesEchanges': () => suivis,
      'FilJarvitel.Completer': (suivi, _revision, texte) => completer(String(suivi), String(texte)),
    })
    render(<Application vue={vueApplication({ barre: true, proc: null })} geste={() => {}} plan={() => Promise.resolve(null)} saisies />)
  }
  const ouvrir = async () => {
    await act(async () => {})
    fireEvent.keyDown(document, { key: 'D', ctrlKey: true, shiftKey: true })
    await screen.findByRole('combobox', { name: 'Mes échanges' })
  }
  const choisir = (suivi: string) => fireEvent.change(screen.getByRole('combobox', { name: 'Mes échanges' }), { target: { value: suivi } })
  const complement = () => screen.getByLabelText('Compléter le signalement') as HTMLTextAreaElement
  const phrase = () => screen.getByLabelText('Ce que vous avez constaté, en une phrase') as HTMLTextAreaElement
  const ecrire = (champ: HTMLTextAreaElement, value: string) => fireEvent.change(champ, { target: { value } })
  const gardees = (n: number) => waitFor(() => expect(base.size).toBe(n))
  const bandeau = () => screen.getByRole('dialog', { name: 'Signaler un défaut' }).querySelector('.rig-proc__reprise')?.textContent ?? null

  it('chaque suivi retrouve le sien ; un envoi réussi l\'efface, lui seul', async () => {
    suivis = [echange(A, 'Écran vide.'), echange(B, 'Tri perdu.')]
    demarrer()
    await ouvrir()
    choisir(B)
    ecrire(complement(), 'Le matin seulement')
    choisir(A)
    expect(complement().value).toBe('')
    ecrire(complement(), 'Sur deux postes')
    await gardees(2)

    demarrer((suivi, texte) => {
      const s = suivis.find((x) => x.suivi === suivi)!
      return { ...s, revision: 2, messages: [...s.messages, { source: 'Declarant', instant: '2026-12-23T11:00:00Z', texte }] }
    })
    await ouvrir()
    choisir(B)
    expect(complement().value).toBe('Le matin seulement')
    expect(bandeau()).toContain('Votre saisie du 23/12 à 14 h 05 est revenue')
    fireEvent.click(screen.getByText('Ajouter le complément'))
    await waitFor(() => expect(complement().value).toBe(''))
    expect(screen.getByRole('log').textContent).toContain('Le matin seulement')
    await gardees(1)
    choisir(A)
    expect(complement().value).toBe('Sur deux postes')
  })

  it('un envoi refusé le garde, même après une autre fermeture ; « Repartir à vide » l\'efface', async () => {
    suivis = [echange(A, 'Écran vide.'), echange(B, 'Tri perdu.')]
    demarrer()
    await ouvrir()
    choisir(B)
    ecrire(complement(), 'Le matin seulement')
    fireEvent.click(screen.getByText('Ajouter le complément'))
    expect((await screen.findByRole('alert')).textContent).toContain('non confirmé')
    expect(complement().value).toBe('Le matin seulement')
    demarrer()
    await ouvrir()
    choisir(B)
    expect(complement().value).toBe('Le matin seulement')
    fireEvent.click(screen.getByRole('button', { name: 'Repartir à vide' }))
    expect(complement().value).toBe('')
    await gardees(0)
  })

  it('la phrase d\'un nouveau signalement et un complément ne s\'effacent pas l\'un l\'autre', async () => {
    suivis = [echange(A, 'Écran vide.'), echange(B, 'Tri perdu.')]
    demarrer()
    await ouvrir()
    ecrire(complement(), 'Sur deux postes')
    fireEvent.click(screen.getByText('Nouveau signalement'))
    expect(bandeau()).toBeNull()   // le complement n'est pas la phrase
    ecrire(phrase(), 'Le total est faux')
    await gardees(2)
    demarrer()
    await ouvrir()
    expect(phrase().value).toBe('Le total est faux')
    fireEvent.click(screen.getByRole('button', { name: 'Repartir à vide' }))
    await gardees(1)
    ecrire(phrase(), 'Le total est faux')
    fireEvent.click(screen.getByText('Envoyer à Amitel'))
    // Le nouveau recu remonte le composant : le complement de l'autre suivi y survit.
    await waitFor(() => expect(screen.getByLabelText('Identifiant de suivi').textContent).toBe(NEUF))
    expect(complement().value).toBe('')
    choisir(A)
    expect(complement().value).toBe('Sur deux postes')
    await gardees(1)
  })
})

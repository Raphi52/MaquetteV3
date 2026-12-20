import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { BarreJarvitel, INDISPONIBLE } from './BarreJarvitel'
import { INJOIGNABLE, type ReponseChat } from './ChatJarvitel'
import type { DemandeEcriture } from './ConfirmationJarvitel'
import type { GesteIle } from '../accueil/types'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont(); vi.restoreAllMocks() })

const CAPTURE = 'capture-20261214-091500-0123456789abcdef0123456789abcdef.png'

function rendre() {
  const geste = vi.fn<(g: GesteIle) => void>()
  const plan = vi.fn()
  const r = render(<BarreJarvitel ecran={{ nom: 'Factures', code: 'PROC_FACTURE' }} ecranParametres="code-des-parametres"
                                  geste={geste} plan={plan} />)
  const saisie = screen.getByRole('textbox', { name: 'Écrire à Jarvitel' }) as HTMLInputElement
  const ecrire = (texte: string) => {
    fireEvent.change(saisie, { target: { value: texte } })
    fireEvent.submit(saisie.form!)
  }
  return { ...r, geste, plan, saisie, ecrire }
}

const repondu = (texte: string, fil = 'conv-42', numero = 3): ReponseChat =>
  ({ fil, texte, enCours: false, erreur: null, numero, echange: 9, message: 31, joignable: true })

/** Une reponse pas encore arrivee : la page reprend l'attente du message. */
const enCoursDe = (message: number, o: Partial<ReponseChat> = {}): ReponseChat =>
  ({ fil: null, texte: null, enCours: true, erreur: null, numero: null, echange: 9, message, joignable: true, ...o })

/** Les appels du chat, sans les questions posees au montage de la barre : « Jarvitel peut-il répondre ? », « le carnet
 *  est-il sur ce poste ? » et « des écritures de Jarvitel attendent-elles l'agent ? ». */
const MONTAGE = ['ChatJarvitel.Disponible', 'CarnetJarvitel.Disponible', 'PorteJarvitel.EnAttente']
const duChat = (appels: unknown[][]) => appels.filter(([nom]) => !MONTAGE.includes(nom as string))

/** Une demande d'ecriture de la porte (Pont/PorteJarvitel.cs, DemandeJarvitelVue), comme commandes-web-traiter la prepare. */
const TRAITER: DemandeEcriture = {
  id: '9f3a1c07d2e4b685', outil: 'commandes-web-traiter', description: 'Traite des commandes web comme l’automate.',
  resume: 'Valider 2 commande(s) web au nom de Jeanne Dupont ; 1 à voir, rien n’y est écrit.',
  lignes: ['Je valide 2026-0010 (SARL Exemple, commande 3195400) sur le dossier 2026B00490 SARL Exemple : Kbis ; envoi courrier.',
           'Je valide 2026-0011 (SAS Autre, commande 3195401) sur le dossier 2026B00491 SAS Autre : Kbis ; envoi courrier.',
           'À voir 2026-0042 (SARL Durand, commande 3195403) : Aucun débiteur trouvé'],
  depuis: new Date(2026, 11, 18, 10, 32).toISOString(), expire: new Date(2026, 11, 18, 10, 42).toISOString(),
}

/** Une promesse tenue a la main : Jarvitel « reflechit » tant qu'on ne la tient pas. */
function enAttente<T>() {
  let tenir!: (v: T) => void
  const promesse = new Promise<T>(r => { tenir = r })
  return { promesse, tenir }
}

describe('BarreJarvitel (le chatbot Jarvitel, au-dessus des onglets)', () => {
  it('un champ toujours visible ; rien ne s\'ouvre ni ne part tant qu\'on n\'ecrit pas', () => {
    const pont = installerFauxPont({})
    const { saisie } = rendre()
    expect(saisie.placeholder).toBe('Une question, un problème ? Écrivez à Jarvitel…')
    expect(saisie.maxLength).toBe(1000)
    expect((screen.getByRole('button', { name: 'Demander à Jarvitel' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.submit(saisie.form!)
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(duChat(pont.appels.mock.calls)).toEqual([])
  })

  it('une question : l\'ecran est capture AVANT l\'ouverture, la phrase part (par le serveur) et la reponse s\'affiche, sans formulaire', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => CAPTURE,
      'ChatJarvitel.Envoyer': () => repondu('Le XAFF, c’est « Correction d’instance », dans le menu Affaires.'),
    })
    const { container, saisie, ecrire } = rendre()
    ecrire('  c\'est quoi l\'équivalent du XAFF ici ?  ')
    expect(saisie.value).toBe('')
    expect(await screen.findByText('Le XAFF, c’est « Correction d’instance », dans le menu Affaires.')).toBeTruthy()
    const log = screen.getByRole('log', { name: 'Échange avec Jarvitel' })
    expect(log.textContent).toContain('c\'est quoi l\'équivalent du XAFF ici ?')
    expect(log.textContent).toContain('Capture de votre écran jointe')
    expect(duChat(pont.appels.mock.calls)).toEqual([
      ['ChatJarvitel.Capturer'],
      ['ChatJarvitel.Envoyer', { fil: null, echange: null, texte: 'c\'est quoi l\'équivalent du XAFF ici ?', ecran: 'Factures', codeEcran: 'PROC_FACTURE', capture: CAPTURE }],
    ])
    // Aucune trace de l'ancienne aide locale ni d'un rapport a preparer ; pas de voile sur l'ecran.
    expect(screen.queryByText(/Quelle action a déclenché le problème/)).toBeNull()
    expect(screen.queryByRole('button', { name: /Préparer le signalement/ })).toBeNull()
    expect(screen.getByRole('dialog', { name: 'Jarvitel' }).getAttribute('aria-modal')).toBeNull()
    expect(container.querySelector('.rig-voile')).toBeNull()
  })

  it('les messages suivants partent de la barre, dans la meme conversation et le meme echange du serveur, sans nouvelle capture', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => CAPTURE,
      'ChatJarvitel.Envoyer': (d: unknown) => repondu('Réponse à « ' + (d as { texte: string }).texte + ' ».'),
    })
    const { ecrire } = rendre()
    ecrire('Premier')
    await screen.findByText('Réponse à « Premier ».')
    ecrire('Deuxième')
    await screen.findByText('Réponse à « Deuxième ».')
    ecrire('Troisième')
    await screen.findByText('Réponse à « Troisième ».')
    const envois = pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Envoyer')
      .map(([, d]) => d as { fil: string | null, echange: number | null, texte: string })
    expect(envois.map(d => [d.fil, d.echange, d.texte])).toEqual([[null, null, 'Premier'], ['conv-42', 9, 'Deuxième'], ['conv-42', 9, 'Troisième']])
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Capturer')).toHaveLength(1)
    // L'en-tete montre le numero de la conversation de l'agent, jamais Autowin ni son fil (demande du 17/12/2026, conv-2674).
    const fenetre = screen.getByRole('dialog', { name: 'Jarvitel' })
    expect(fenetre.classList.contains('rig-panneau')).toBe(true)
    expect(fenetre.querySelector('.rig-panneau')).toBeNull()
    expect(fenetre.querySelector('.rig-chat__tete')!.textContent).toBe('JarvitelConversation n° 3Fermer')
    expect(fenetre.innerHTML).not.toMatch(/autowin|conv-\d/i)
    // La capture reste dans la premiere bulle, meme apres plusieurs echanges.
    const piece = screen.getByText('Capture de votre écran jointe')
    expect(screen.getByText('Premier').closest('.rig-chat__msg--agent')?.contains(piece)).toBe(true)
  })

  it('le gras de Jarvitel ressort sans interpreter le HTML ni reformater la question', async () => {
    installerFauxPont({
      'ChatJarvitel.Capturer': () => null,
      'ChatJarvitel.Envoyer': () => repondu('Pour **Amitel** et **le greffe**. <br>'),
    })
    const { ecrire } = rendre()
    ecrire('Pour **qui** ?')
    await screen.findByText('Amitel')
    const log = screen.getByRole('log')
    expect([...log.querySelectorAll('strong')].map(b => b.textContent)).toEqual(['Amitel', 'le greffe'])
    expect(log.textContent).toContain('Pour **qui** ?')
    expect(log.textContent).toContain('Pour Amitel et le greffe. <br>')
  })

  it('pendant que Jarvitel reflechit, l\'attente est dite et un second message attend son tour', async () => {
    const premiere = enAttente<ReponseChat>()
    let n = 0
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => null,
      'ChatJarvitel.Envoyer': () => (++n === 1 ? premiere.promesse : repondu('Deuxième réponse.')),
    })
    const { ecrire } = rendre()
    ecrire('Un')
    expect(await screen.findByRole('status')).toBeTruthy()
    expect(screen.getByRole('status').textContent).toContain('Jarvitel réfléchit')
    ecrire('Deux')
    await act(async () => { await Promise.resolve() })
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Envoyer')).toHaveLength(1)
    await act(async () => { premiere.tenir(repondu('Première réponse.')) })
    await screen.findByText('Deuxième réponse.')
    // Le second message s'affiche des qu'il est ecrit ; les reponses arrivent ensuite, dans l'ordre.
    expect(screen.getByRole('log').textContent).toMatch(/Un.*Deux.*Première réponse\..*Deuxième réponse\./s)
    expect(screen.queryByRole('status')).toBeNull()
    expect(screen.queryByText('Capture de votre écran jointe')).toBeNull()
  })

  it('une reponse longue : la page reprend l\'attente du meme message', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => CAPTURE,
      'ChatJarvitel.Envoyer': () => enCoursDe(11, { fil: 'conv-7', numero: 5 }),
      'ChatJarvitel.Attendre': () => repondu('Pris en charge : l’équipe corrige l’export.', 'conv-7', 5),
    })
    const { ecrire } = rendre()
    ecrire('L’export Excel ne sort que 20 dossiers sur 48.')
    await screen.findByText('Pris en charge : l’équipe corrige l’export.')
    expect(screen.getByRole('dialog').querySelector('.rig-chat__fil')!.textContent).toBe('Conversation n° 5')
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Attendre')).toEqual([['ChatJarvitel.Attendre', 11]])
  })

  // Une TACHE (plan « Jarvitel agit dans RIG », lot 3) dure bien plus qu'un appel : la page attend tant que le tour
  // tourne, sans message d'erreur, et dit « Jarvitel travaille… ».
  it('une tache longue : la page reprend l\'attente tant que le tour tourne, sans erreur, et dit « Jarvitel travaille… »', async () => {
    const enCours = enCoursDe(12, { fil: 'conv-7', numero: 5 })
    const sixieme = enAttente<ReponseChat>()
    let attentes = 0
    // Chaque attente du serveur dure ici une minute : passe le tour ordinaire (170 s), c'est une tache.
    let maintenant = Date.parse('2026-12-19T10:00:00Z')
    vi.spyOn(Date, 'now').mockImplementation(() => maintenant)
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => null, 'ChatJarvitel.Envoyer': () => enCours,
      'ChatJarvitel.Attendre': () => { maintenant += 60_000; return ++attentes < 6 ? { ...enCours, numero: null } : sixieme.promesse },
    })
    const { ecrire } = rendre()
    ecrire('traite les commandes web du jour')
    await act(async () => { for (let i = 0; i < 40 && attentes < 6; i++) await new Promise(r => setTimeout(r, 0)) })
    expect(attentes).toBe(6)
    expect(screen.getByRole('status').textContent).toBe('Jarvitel travaille…')
    expect(screen.queryByRole('alert')).toBeNull()
    // Le numero connu reste affiche quand une reprise de l'attente n'en rend pas.
    expect(screen.getByRole('dialog').querySelector('.rig-chat__fil')!.textContent).toBe('Conversation n° 5')
    await act(async () => { sixieme.tenir(repondu('8 commandes validées ; 2 restent à voir.', 'conv-7', 5)) })
    await screen.findByText('8 commandes validées ; 2 restent à voir.')
    expect(screen.queryByRole('status')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Attendre').every(([, message]) => message === 12)).toBe(true)
    expect(screen.getByRole('dialog').textContent).not.toMatch(/autowin/i)
  })

  it('une attente sans message connu : la fenetre invite a reecrire, sans nommer Autowin', async () => {
    installerFauxPont({
      'ChatJarvitel.Capturer': () => null,
      'ChatJarvitel.Envoyer': () => enCoursDe(0, { message: null }),
    })
    const { ecrire } = rendre()
    ecrire('L’export plante')
    expect((await screen.findByRole('alert')).textContent).toBe('Jarvitel travaille encore. Réécrivez-lui dans quelques minutes.')
    expect(screen.getByRole('dialog').textContent).not.toMatch(/autowin/i)
  })

  // LES CONFIRMATIONS (lot 3) : une ecriture demandee par Jarvitel arrive de la porte de l'application.
  it('une demande d\'ecriture ouvre la barre repliee et montre la carte ; « Confirmer » decide, la carte reste comme trace', async () => {
    const pont = installerFauxPont({ 'PorteJarvitel.EnAttente': () => [], 'PorteJarvitel.Decider': () => true })
    const { geste } = rendre()
    await act(async () => { await Promise.resolve() })
    expect(screen.queryByRole('dialog')).toBeNull()
    act(() => pont.pousser('jarvitel-demandes', [TRAITER]))
    const carte = await screen.findByRole('region', { name: 'Jarvitel demande votre accord' })
    expect(screen.getByRole('dialog', { name: 'Jarvitel' }).contains(carte)).toBe(true)
    expect(screen.getByRole('log', { name: 'Échange avec Jarvitel' }).contains(carte)).toBe(true)
    expect(carte.textContent).toContain(TRAITER.resume)
    expect(carte.textContent).toContain('À voir : 1')
    fireEvent.mouseDown(carte)
    expect(geste).not.toHaveBeenCalled()
    fireEvent.click(within(carte).getByRole('button', { name: 'Confirmer' }))
    // La porte annonce aussitot la liste sans la demande decidee : la decision d'ici l'emporte.
    act(() => pont.pousser('jarvitel-demandes', []))
    expect((await within(carte).findByRole('status')).textContent).toMatch(/^Confirmé à \d\d:\d\d$/)
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'PorteJarvitel.Decider')).toEqual([['PorteJarvitel.Decider', TRAITER.id, true]])
    expect(within(carte).queryByRole('button')).toBeNull()
  })

  it('« Refuser » sur une carte de l\'echange en cours : Decider(id, false), la carte dit « Refusé », Jarvitel continue', async () => {
    const reponse = enAttente<ReponseChat>()
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => null, 'ChatJarvitel.Envoyer': () => reponse.promesse,
      'PorteJarvitel.EnAttente': () => [], 'PorteJarvitel.Decider': () => true,
    })
    const { ecrire } = rendre()
    ecrire('traite les commandes web du jour')
    await screen.findByRole('status')
    act(() => pont.pousser('jarvitel-demandes', [TRAITER]))
    const carte = await screen.findByRole('region', { name: 'Jarvitel demande votre accord' })
    // La carte prend sa place dans l'echange, apres la phrase de l'agent ; l'attente reste dessous.
    expect(screen.getByRole('log').textContent).toMatch(/traite les commandes web du jour.*Valider 2 commande.*Jarvitel réfléchit/s)
    fireEvent.click(within(carte).getByRole('button', { name: 'Refuser' }))
    expect((await within(carte).findByText('Refusé : rien n’a été écrit.'))).toBeTruthy()
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'PorteJarvitel.Decider')).toEqual([['PorteJarvitel.Decider', TRAITER.id, false]])
    await act(async () => { reponse.tenir(repondu('Rien n’a été validé : vous avez refusé.')) })
    expect(screen.getByRole('log').textContent).toMatch(/Refusé : rien n’a été écrit\..*Rien n’a été validé : vous avez refusé\./s)
  })

  it('une demande qui attend deja au montage ouvre la barre ; sans reponse, la porte la retire et la carte le dit', async () => {
    const pont = installerFauxPont({ 'PorteJarvitel.EnAttente': () => [TRAITER] })
    rendre()
    const carte = await screen.findByRole('region', { name: 'Jarvitel demande votre accord' })
    act(() => pont.pousser('jarvitel-demandes', []))
    expect((await within(carte).findByRole('status')).textContent).toBe('Sans réponse à temps : rien n’a été écrit.')
  })

  it('une carte en attente revient dans l\'echange suivant ; une carte decidee reste dans le sien', async () => {
    const autre: DemandeEcriture = { ...TRAITER, id: '0123456789abcdef', resume: 'Rejeter la commande 3195404' }
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => null, 'ChatJarvitel.Envoyer': () => repondu('Oui.'),
      'PorteJarvitel.EnAttente': () => [], 'PorteJarvitel.Decider': () => true,
    })
    const { ecrire } = rendre()
    act(() => pont.pousser('jarvitel-demandes', [TRAITER, autre]))
    const avant = await screen.findAllByRole('region', { name: 'Jarvitel demande votre accord' })
    expect(avant).toHaveLength(2)
    const premiere = avant[0]!
    fireEvent.click(within(premiere).getByRole('button', { name: 'Confirmer' }))
    await within(premiere).findByRole('status')
    fireEvent.click(screen.getByRole('button', { name: 'Fermer' }))
    expect(screen.queryByRole('dialog')).toBeNull()
    ecrire('Bonjour')
    await screen.findByText('Oui.')
    const cartes = screen.getAllByRole('region', { name: 'Jarvitel demande votre accord' })
    expect(cartes.map(c => c.querySelector('.rig-confirmation__resume')!.textContent)).toEqual(['Rejeter la commande 3195404'])
  })

  it('le serveur de RIG ne repond pas : la barre le dit, la phrase de l\'agent reste a l\'ecran', async () => {
    const muet = 'Jarvitel est injoignable pour l\'instant : le serveur de RIG ne répond pas. Votre message n\'est pas parti, réessayez.'
    installerFauxPont({
      'ChatJarvitel.Capturer': () => { throw new Error('pas de fenêtre') },
      'ChatJarvitel.Envoyer': (): ReponseChat => ({ fil: null, texte: null, enCours: false, numero: null, echange: null, message: null,
        joignable: true, erreur: muet }),
    })
    const { ecrire } = rendre()
    ecrire('Bonjour')
    expect((await screen.findByRole('alert')).textContent).toBe(muet)
    expect(screen.getByRole('log').textContent).toContain('Bonjour')
    expect(screen.getByRole('dialog').querySelector('.rig-chat__fil')).toBeNull()
  })

  it('un appui hors du champ deplace la fenetre ; dans le champ ou le chat, il ne la deplace pas', async () => {
    installerFauxPont({ 'ChatJarvitel.Capturer': () => null, 'ChatJarvitel.Envoyer': () => repondu('Oui.') })
    const { container, geste, saisie, ecrire } = rendre()
    fireEvent.mouseDown(container.querySelector('.rig-jarvitel')!)
    expect(geste.mock.calls.map(([g]) => g)).toEqual([{ nom: 'deplacer', valeur: null }])
    geste.mockClear()
    fireEvent.mouseDown(saisie)
    ecrire('Bonjour')
    fireEvent.mouseDown(await screen.findByRole('dialog', { name: 'Jarvitel' }))
    expect(geste).not.toHaveBeenCalled()
  })

  // Les boutons de la fenetre remontes sur la ligne de Jarvitel (demande du 14/12/2026, conv-2544) ; la roue
  // « Parametres » (demande du 11/12/2026) ouvre l'ecran par le code du C# (geste « ouvrirCode » du plan de travail).
  it('au bout de la ligne : la roue « Paramètres », Reduire, Agrandir, Fermer -- sans deplacer la fenetre', () => {
    installerFauxPont({})
    const { container, geste, plan } = rendre()
    const ligne = container.querySelector('.rig-jarvitel')!
    const fenetre = ligne.querySelector('.rig-fenetre')!
    expect(ligne.lastElementChild).toBe(fenetre)
    const roue = fenetre.firstElementChild!
    expect([roue.className, roue.getAttribute('aria-label'), roue.getAttribute('title')])
      .toEqual(['rig-barre__parametres', 'Paramètres', 'Paramètres : scanners, imprimantes'])
    expect(roue.querySelector('svg')).not.toBeNull()
    expect([...fenetre.children].slice(1).map((b) => [b.getAttribute('title'), b.textContent]))
      .toEqual([['Reduire', '–'], ['Agrandir', '□'], ['Fermer', '✕']])
    for (const b of fenetre.children) { fireEvent.mouseDown(b); fireEvent.click(b) }
    expect(geste.mock.calls.map(([g]) => [g.nom, g.valeur])).toEqual([['reduire', null], ['agrandir', null], ['fermer', null]])
    expect(plan.mock.calls.map(([nom, valeur]) => [nom, valeur])).toEqual([['ouvrirCode', 'code-des-parametres']])
    fireEvent.mouseDown(fenetre)
    expect(geste.mock.calls.at(-1)![0]).toEqual({ nom: 'deplacer', valeur: null })
  })

  it('une seule barre de saisie : ni bouton « Jarvitel » ni second champ dans l\'echange ; Echap et « Fermer » le referment', async () => {
    installerFauxPont({ 'ChatJarvitel.Capturer': () => null, 'ChatJarvitel.Envoyer': () => repondu('Oui.') })
    const { saisie, ecrire } = rendre()
    expect(screen.queryByRole('button', { name: 'Jarvitel' })).toBeNull()
    ecrire('Bonjour')
    await screen.findByText('Oui.')
    expect(screen.getAllByRole('textbox')).toEqual([saisie])
    expect(screen.queryByRole('button', { name: 'Envoyer' })).toBeNull()
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
    ecrire('Encore')
    await screen.findByText('Oui.')
    fireEvent.click(screen.getByRole('button', { name: 'Fermer' }))
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('sur un poste d\'Amitel, « Carnet » ouvre le carnet Jarvitel sans deplacer la fenetre ; ailleurs, pas de bouton', async () => {
    const pont = installerFauxPont({ 'ChatJarvitel.Disponible': () => true, 'CarnetJarvitel.Disponible': () => true, 'CarnetJarvitel.Ouvrir': () => null })
    const { container, geste } = rendre()
    const carnet = await screen.findByRole('button', { name: 'Carnet' })
    // L'ordre de la ligne : champ, Conversations, Carnet, puis roue, Reduire, Agrandir, Fermer (conv-2544, conv-2655).
    const conversations = screen.getByRole('button', { name: 'Conversations' })
    expect(conversations.previousElementSibling).toBe(container.querySelector('.rig-jarvitel__zone'))
    expect(carnet.previousElementSibling).toBe(conversations)
    expect(carnet.nextElementSibling).toBe(container.querySelector('.rig-jarvitel .rig-fenetre'))
    fireEvent.mouseDown(carnet)
    fireEvent.click(carnet)
    expect(geste).not.toHaveBeenCalled()
    expect(pont.appels).toHaveBeenCalledWith('CarnetJarvitel.Ouvrir')
    cleanup()
    retirerFauxPont()
    // Chez un greffier : Jarvitel repond (par le serveur) et ses conversations se relisent, mais pas de carnet.
    installerFauxPont({ 'ChatJarvitel.Disponible': () => true, 'CarnetJarvitel.Disponible': () => false })
    rendre()
    expect(await screen.findByRole('button', { name: 'Conversations' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Carnet' })).toBeNull()
  })

  // Plan-9741df71, lot 3 : le chat passe par le serveur RIG. Sans lui (demonstration), Jarvitel ne peut pas repondre.
  it('en demonstration (sans serveur), la barre dit que Jarvitel n\'est pas disponible et ne prend rien', async () => {
    const pont = installerFauxPont({ 'ChatJarvitel.Disponible': () => false, 'CarnetJarvitel.Disponible': () => false })
    const { saisie, ecrire } = rendre()
    await act(async () => { await Promise.resolve() })
    expect(saisie.placeholder).toBe(INDISPONIBLE)
    expect(saisie.placeholder).toBe('Jarvitel n’est pas disponible dans la démonstration.')
    expect(saisie.disabled).toBe(true)
    ecrire('Bonjour')
    await act(async () => { await Promise.resolve() })
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(duChat(pont.appels.mock.calls)).toEqual([])
    expect(screen.queryByRole('button', { name: 'Conversations' })).toBeNull()
    // Son jumeau : relie au serveur, le meme champ est ouvert et invite a ecrire.
    cleanup()
    retirerFauxPont()
    installerFauxPont({ 'ChatJarvitel.Disponible': () => true })
    const relie = rendre()
    await act(async () => { await Promise.resolve() })
    expect(relie.saisie.disabled).toBe(false)
    expect(relie.saisie.placeholder).toBe('Une question, un problème ? Écrivez à Jarvitel…')
  })

  it('sans relais vivant : « Jarvitel n\'est pas joignable pour le moment », le message est garde puis repart a son retour', async () => {
    const injoignable = enAttente<ReponseChat>()
    const revenu = enAttente<ReponseChat>()
    const reponse = enAttente<ReponseChat>()
    const attentes = [injoignable, revenu, reponse]
    let n = 0
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => null,
      'ChatJarvitel.Envoyer': () => enCoursDe(41, { echange: 7, joignable: false }),
      'ChatJarvitel.Attendre': () => attentes[n++]!.promesse,
    })
    const { ecrire } = rendre()
    ecrire('c’est quoi le XAFF ?')
    const statut = await screen.findByRole('status')
    await act(async () => { await Promise.resolve() })
    expect(statut.textContent).toBe(INJOIGNABLE)
    expect(statut.textContent).toContain('Jarvitel n\'est pas joignable pour le moment')
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.getByRole('log').textContent).toContain('c’est quoi le XAFF ?')
    // Toujours pas de relais : la barre le dit encore, et attend le MEME message.
    await act(async () => { injoignable.tenir(enCoursDe(41, { echange: 7, joignable: false })) })
    expect(screen.getByRole('status').textContent).toBe(INJOIGNABLE)
    // Le relais revient et prend le message : Jarvitel reflechit.
    await act(async () => { revenu.tenir(enCoursDe(41, { echange: 7, fil: 'conv-88', numero: 4 })) })
    expect(screen.getByRole('status').textContent).toBe('Jarvitel réfléchit… (une à deux minutes)')
    await act(async () => { reponse.tenir(repondu('Le XAFF, c’est « Correction d’instance ».', 'conv-88', 4)) })
    expect(await screen.findByText('Le XAFF, c’est « Correction d’instance ».')).toBeTruthy()
    expect(screen.queryByRole('status')).toBeNull()
    // Le message n'est parti qu'une fois : la page a attendu sa reponse, sans le renvoyer.
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Envoyer')).toHaveLength(1)
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Attendre')).toEqual([
      ['ChatJarvitel.Attendre', 41], ['ChatJarvitel.Attendre', 41], ['ChatJarvitel.Attendre', 41]])
    expect(screen.getByRole('dialog').querySelector('.rig-chat__fil')!.textContent).toBe('Conversation n° 4')
  })

  // « Conversations » (demande du 16/12/2026, conv-2655) : tous les echanges passes avec Jarvitel, notes par RIG.
  const passes = [
    { fil: 'conv-2642', numero: 8, ecran: 'Accueil', debut: '2026-12-16T09:00:00+01:00', dernier: '2026-12-16T09:02:00+01:00',
      messages: [{ de: 'agent', texte: 'J’aime pas trop ce thème', instant: '2026-12-16T09:00:00+01:00' },
                 { de: 'jarvitel', texte: 'C’est transmis à l’équipe Amitel.', instant: '2026-12-16T09:02:00+01:00' }] },
    { fil: 'conv-2548', numero: 3, ecran: 'Commandes web', debut: '2026-12-14T10:00:00+01:00', dernier: '2026-12-14T10:01:00+01:00',
      messages: [{ de: 'agent', texte: 'c’est quoi l’écran XAFF ?', instant: '2026-12-14T10:00:00+01:00' },
                 { de: 'jarvitel', texte: 'Le XAFF, c’est « Correction d’instance ».', instant: '2026-12-14T10:01:00+01:00' }] },
  ]

  it('« Conversations » deplie la liste des echanges passes, sans deplacer la fenetre ; Echap et un second clic la referment', async () => {
    const pont = installerFauxPont({ 'ChatJarvitel.Disponible': () => true, 'HistoriqueJarvitel.Lister': () => passes })
    const { geste } = rendre()
    const bouton = await screen.findByRole('button', { name: 'Conversations' })
    fireEvent.mouseDown(bouton)
    fireEvent.click(bouton)
    expect(geste).not.toHaveBeenCalled()
    expect(bouton.getAttribute('aria-pressed')).toBe('true')
    const liste = await screen.findByRole('list', { name: 'Vos conversations avec Jarvitel' })
    expect(liste.closest('[role="dialog"].rig-panneau')).not.toBeNull()
    const lignes = [...liste.querySelectorAll('li')].map(li => li.textContent)
    expect(lignes).toHaveLength(2)
    expect(lignes[0]).toContain('J’aime pas trop ce thème')
    expect(lignes[0]).toContain('n° 8')
    expect(lignes[0]).toContain('Accueil')
    expect(lignes[0]).toContain('2 messages')
    expect(lignes[1]).toContain('c’est quoi l’écran XAFF ?')
    expect(lignes[1]).toContain('n° 3')
    expect(lignes[1]).toContain('Commandes web')
    expect(screen.getByRole('dialog', { name: 'Conversations avec Jarvitel' }).textContent).toContain('2 échanges avec Jarvitel')
    expect(pont.appels).toHaveBeenCalledWith('HistoriqueJarvitel.Lister')
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
    fireEvent.click(bouton)
    await screen.findByRole('list', { name: 'Vos conversations avec Jarvitel' })
    fireEvent.click(bouton)
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('un echange rouvert montre ses messages, et la barre le continue dans son fil, sans nouvelle capture', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Disponible': () => true,
      'HistoriqueJarvitel.Lister': () => passes,
      'ChatJarvitel.Envoyer': () => repondu('Le MJUD, c’est « Jugements ».', 'conv-2548'),
    })
    const { ecrire } = rendre()
    fireEvent.click(await screen.findByRole('button', { name: 'Conversations' }))
    fireEvent.click(await screen.findByRole('button', { name: /c’est quoi l’écran XAFF/ }))
    const log = screen.getByRole('log', { name: 'Échange avec Jarvitel' })
    expect(log.textContent).toMatch(/c’est quoi l’écran XAFF \?.*Le XAFF, c’est « Correction d’instance »\./s)
    expect(screen.getByRole('dialog').querySelector('.rig-chat__fil')!.textContent).toBe('Conversation n° 3')
    expect(screen.queryByText(/conv-\d/)).toBeNull()
    expect(screen.queryByText('Capture de votre écran jointe')).toBeNull()
    ecrire('Et le MJUD ?')
    await screen.findByText('Le MJUD, c’est « Jugements ».')
    expect(duChat(pont.appels.mock.calls).filter(([nom]) => nom !== 'HistoriqueJarvitel.Lister')).toEqual([
      ['ChatJarvitel.Envoyer', { fil: 'conv-2548', echange: null, texte: 'Et le MJUD ?', ecran: 'Factures', codeEcran: 'PROC_FACTURE', capture: null }],
    ])
  })

  // Lot 7 du plan « Jarvitel agit dans RIG » : chaque ecriture confirmee est notee dans la conversation (Pont/HistoriqueJarvitel.cs).
  it('une ecriture confirmee se relit dans la conversation : la liste la compte, l\'echange rouvert dit son heure, son resume et son resultat', async () => {
    const avecEcriture = [{ fil: 'conv-2830', numero: 12, ecran: 'Commandes web', debut: '2026-12-19T09:00:00+01:00', dernier: '2026-12-19T09:04:00+01:00',
      messages: [{ de: 'agent', texte: 'traite les commandes web du jour', instant: '2026-12-19T09:00:00+01:00' },
                 { de: 'ecriture', texte: 'Valider 2 commande(s) web au nom de Agent BANC.', resultat: '2 commande(s) validée(s), 0 refusée(s) par le serveur.',
                   instant: '2026-12-19T09:03:00+01:00' },
                 { de: 'jarvitel', texte: 'C’est fait : 2 commandes validées.', instant: '2026-12-19T09:04:00+01:00' }] }]
    installerFauxPont({ 'ChatJarvitel.Disponible': () => true, 'HistoriqueJarvitel.Lister': () => avecEcriture })
    rendre()
    fireEvent.click(await screen.findByRole('button', { name: 'Conversations' }))
    const ligne = (await screen.findByRole('list', { name: 'Vos conversations avec Jarvitel' })).querySelector('li')!.textContent
    expect(ligne).toContain('2 messages')
    expect(ligne).toContain('1 écriture confirmée')
    fireEvent.click(screen.getByRole('button', { name: /traite les commandes web du jour/ }))
    const texte = screen.getByRole('log', { name: 'Échange avec Jarvitel' }).textContent ?? ''
    // L'heure telle que le poste l'affiche (son fuseau), entre la phrase de l'agent et la reponse de Jarvitel.
    const heure = new Intl.DateTimeFormat('fr-FR', { dateStyle: 'short', timeStyle: 'short' }).format(new Date('2026-12-19T09:03:00+01:00'))
    const morceaux = ['traite les commandes web du jour', `Écriture confirmée · ${heure}`, 'Valider 2 commande(s) web au nom de Agent BANC.',
                      'Résultat : 2 commande(s) validée(s), 0 refusée(s) par le serveur.', 'C’est fait : 2 commandes validées.']
    const places = morceaux.map(m => texte.indexOf(m))
    expect(places.every(p => p >= 0), texte).toBe(true)
    expect([...places].sort((a, b) => a - b)).toEqual(places)
  })

  it('liste ouverte, une phrase dans la barre ouvre un echange neuf, capture comprise', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Disponible': () => true,
      'HistoriqueJarvitel.Lister': () => passes,
      'ChatJarvitel.Capturer': () => CAPTURE,
      'ChatJarvitel.Envoyer': () => repondu('Bonjour !'),
    })
    const { ecrire } = rendre()
    fireEvent.click(await screen.findByRole('button', { name: 'Conversations' }))
    await screen.findByRole('list', { name: 'Vos conversations avec Jarvitel' })
    ecrire('Bonjour')
    await screen.findByText('Bonjour !')
    expect(screen.queryByRole('list', { name: 'Vos conversations avec Jarvitel' })).toBeNull()
    expect(pont.appels.mock.calls.find(([nom]) => nom === 'ChatJarvitel.Envoyer')![1]).toMatchObject({ fil: null, echange: null, capture: CAPTURE })
  })

  it('aucune conversation, ou un fichier illisible : la liste le dit', async () => {
    installerFauxPont({ 'ChatJarvitel.Disponible': () => true, 'HistoriqueJarvitel.Lister': () => [] })
    rendre()
    fireEvent.click(await screen.findByRole('button', { name: 'Conversations' }))
    expect(await screen.findByText(/Aucune conversation avec Jarvitel pour l’instant/)).toBeTruthy()
    cleanup()
    retirerFauxPont()
    installerFauxPont({ 'ChatJarvitel.Disponible': () => true, 'HistoriqueJarvitel.Lister': () => { throw new Error('illisible') } })
    rendre()
    fireEvent.click(await screen.findByRole('button', { name: 'Conversations' }))
    expect((await screen.findByRole('alert')).textContent).toBe('Vos conversations ne se lisent pas pour l’instant.')
  })

  it('Galets Libres sur Marbre (conv-2724) : etoile decorative dans la capsule, bandeaux transparents et fond continu des y = 0', () => {
    installerFauxPont({})
    const { container } = rendre()
    const etoile = container.querySelector('.rig-jarvitel__champ .rig-jarvitel__etoile')
    expect(etoile).not.toBeNull()
    expect(etoile!.getAttribute('aria-hidden')).toBe('true')
    const css = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-jarvitel.css'), 'utf8')
    expect(css).toContain('--rig-bandeau-h: 86px')
    expect(css).toMatch(/\.rig-filet-marque\s*\{\s*height:\s*0\s*;\s*\}/)
    expect(css).toMatch(/\.rig-jarvitel\s*\{[^}]*background:\s*transparent/)
    expect(css).toMatch(/\.rig-jarvitel\s+\.rig-barre__parametres\s*\{[^}]*border-radius:\s*50%/)
  })
})

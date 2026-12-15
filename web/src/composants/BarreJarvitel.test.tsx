import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { BarreJarvitel } from './BarreJarvitel'
import type { ReponseChat } from './ChatJarvitel'
import type { GesteIle } from '../accueil/types'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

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

const repondu = (texte: string, fil = 'conv-42'): ReponseChat => ({ fil, texte, enCours: false, erreur: null })

/** Les appels du chat, sans la question « le carnet est-il sur ce poste ? » posee au montage de la barre. */
const duChat = (appels: unknown[][]) => appels.filter(([nom]) => nom !== 'CarnetJarvitel.Disponible')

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

  it('une question : l\'ecran est capture AVANT l\'ouverture, la phrase part a Autowin et la reponse s\'affiche, sans formulaire', async () => {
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
      ['ChatJarvitel.Envoyer', { fil: null, texte: 'c\'est quoi l\'équivalent du XAFF ici ?', ecran: 'Factures', codeEcran: 'PROC_FACTURE', capture: CAPTURE }],
    ])
    // Aucune trace de l'ancienne aide locale ni d'un rapport a preparer ; pas de voile sur l'ecran.
    expect(screen.queryByText(/Quelle action a déclenché le problème/)).toBeNull()
    expect(screen.queryByRole('button', { name: /Préparer le signalement/ })).toBeNull()
    expect(screen.getByRole('dialog', { name: 'Jarvitel' }).getAttribute('aria-modal')).toBeNull()
    expect(container.querySelector('.rig-voile')).toBeNull()
  })

  it('les messages suivants partent de la barre, dans le meme fil Autowin, sans nouvelle capture', async () => {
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
    const envois = pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Envoyer').map(([, d]) => d as { fil: string | null, texte: string })
    expect(envois.map(d => [d.fil, d.texte])).toEqual([[null, 'Premier'], ['conv-42', 'Deuxième'], ['conv-42', 'Troisième']])
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Capturer')).toHaveLength(1)
    expect(screen.getByText('conv-42')).toBeTruthy()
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

  it('une reponse longue : la page reprend l\'attente du meme fil', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => CAPTURE,
      'ChatJarvitel.Envoyer': (): ReponseChat => ({ fil: 'conv-7', texte: null, enCours: true, erreur: null }),
      'ChatJarvitel.Attendre': () => repondu('Pris en charge : Autowin corrige l’export.', 'conv-7'),
    })
    const { ecrire } = rendre()
    ecrire('L’export Excel ne sort que 20 dossiers sur 48.')
    await screen.findByText('Pris en charge : Autowin corrige l’export.')
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Attendre')).toEqual([['ChatJarvitel.Attendre', 'conv-7']])
  })

  it('Autowin absent : la barre le dit, sans perdre le message', async () => {
    installerFauxPont({
      'ChatJarvitel.Capturer': () => { throw new Error('pas de fenêtre') },
      'ChatJarvitel.Envoyer': (): ReponseChat => ({ fil: null, texte: null, enCours: false,
        erreur: 'Autowin n\'est pas lancé sur ce poste : Jarvitel ne peut pas répondre pour l\'instant.' }),
    })
    const { ecrire } = rendre()
    ecrire('Bonjour')
    expect((await screen.findByRole('alert')).textContent).toBe('Autowin n\'est pas lancé sur ce poste : Jarvitel ne peut pas répondre pour l\'instant.')
    expect(screen.getByRole('log').textContent).toContain('Bonjour')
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
    const pont = installerFauxPont({ 'CarnetJarvitel.Disponible': () => true, 'CarnetJarvitel.Ouvrir': () => null })
    const { container, geste } = rendre()
    const carnet = await screen.findByRole('button', { name: 'Carnet' })
    // L'ordre de la ligne : champ, Carnet, puis roue, Reduire, Agrandir, Fermer (conv-2544).
    expect(carnet.previousElementSibling).toBe(container.querySelector('.rig-jarvitel__zone'))
    expect(carnet.nextElementSibling).toBe(container.querySelector('.rig-jarvitel .rig-fenetre'))
    fireEvent.mouseDown(carnet)
    fireEvent.click(carnet)
    expect(geste).not.toHaveBeenCalled()
    expect(pont.appels).toHaveBeenCalledWith('CarnetJarvitel.Ouvrir')
    cleanup()
    retirerFauxPont()
    installerFauxPont({ 'CarnetJarvitel.Disponible': () => false })
    rendre()
    await act(async () => { await Promise.resolve() })
    expect(screen.queryByRole('button', { name: 'Carnet' })).toBeNull()
  })
})

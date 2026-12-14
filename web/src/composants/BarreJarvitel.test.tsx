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
  const r = render(<BarreJarvitel ecran={{ nom: 'Factures', code: 'PROC_FACTURE' }} geste={geste} />)
  const saisie = screen.getByRole('textbox', { name: 'Écrire à Jarvitel' }) as HTMLInputElement
  const ecrire = (texte: string) => {
    fireEvent.change(saisie, { target: { value: texte } })
    fireEvent.submit(saisie.form!)
  }
  return { ...r, geste, saisie, ecrire }
}

const repondu = (texte: string, fil = 'conv-42'): ReponseChat => ({ fil, texte, enCours: false, erreur: null })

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
    expect(pont.appels).not.toHaveBeenCalled()
  })

  it('une question : l\'ecran est capture AVANT l\'ouverture, la phrase part a Autowin et la reponse s\'affiche, sans formulaire', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => CAPTURE,
      'ChatJarvitel.Envoyer': () => repondu('Le XAFF, c’est « Nouvelle instance », dans le menu Affaires.'),
    })
    const { container, saisie, ecrire } = rendre()
    ecrire('  c\'est quoi l\'équivalent du XAFF ici ?  ')
    expect(saisie.value).toBe('')
    expect(await screen.findByText('Le XAFF, c’est « Nouvelle instance », dans le menu Affaires.')).toBeTruthy()
    const log = screen.getByRole('log', { name: 'Échange avec Jarvitel' })
    expect(log.textContent).toContain('c\'est quoi l\'équivalent du XAFF ici ?')
    expect(log.textContent).toContain('Capture de votre écran jointe')
    expect(pont.appels.mock.calls).toEqual([
      ['ChatJarvitel.Capturer'],
      ['ChatJarvitel.Envoyer', { fil: null, texte: 'c\'est quoi l\'équivalent du XAFF ici ?', ecran: 'Factures', codeEcran: 'PROC_FACTURE', capture: CAPTURE }],
    ])
    // Aucune trace de l'ancienne aide locale ni d'un rapport a preparer ; pas de voile sur l'ecran.
    expect(screen.queryByText(/Quelle action a déclenché le problème/)).toBeNull()
    expect(screen.queryByRole('button', { name: /Préparer le signalement/ })).toBeNull()
    expect(screen.getByRole('dialog', { name: 'Jarvitel' }).getAttribute('aria-modal')).toBeNull()
    expect(container.querySelector('.rig-voile')).toBeNull()
  })

  it('les messages suivants restent dans le meme fil Autowin, depuis la barre comme depuis le chat, sans nouvelle capture', async () => {
    const pont = installerFauxPont({
      'ChatJarvitel.Capturer': () => CAPTURE,
      'ChatJarvitel.Envoyer': (d: unknown) => repondu('Réponse à « ' + (d as { texte: string }).texte + ' ».'),
    })
    const { ecrire } = rendre()
    ecrire('Premier')
    await screen.findByText('Réponse à « Premier ».')
    ecrire('Depuis la barre')
    await screen.findByText('Réponse à « Depuis la barre ».')
    fireEvent.change(screen.getByRole('textbox', { name: 'Message à Jarvitel' }), { target: { value: 'Depuis le chat' } })
    fireEvent.click(screen.getByRole('button', { name: 'Envoyer' }))
    await screen.findByText('Réponse à « Depuis le chat ».')
    const envois = pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Envoyer').map(([, d]) => d as { fil: string | null, texte: string })
    expect(envois.map(d => [d.fil, d.texte])).toEqual([[null, 'Premier'], ['conv-42', 'Depuis la barre'], ['conv-42', 'Depuis le chat']])
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'ChatJarvitel.Capturer')).toHaveLength(1)
    expect(screen.getByText('conv-42')).toBeTruthy()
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

  it('un appui hors du champ deplace la fenetre ; dans le champ, le chat ou le bouton, il ne la deplace pas', async () => {
    installerFauxPont({ 'ChatJarvitel.Capturer': () => null })
    const { container, geste, saisie } = rendre()
    fireEvent.mouseDown(container.querySelector('.rig-jarvitel')!)
    expect(geste.mock.calls.map(([g]) => g)).toEqual([{ nom: 'deplacer', valeur: null }])
    geste.mockClear()
    fireEvent.mouseDown(saisie)
    fireEvent.mouseDown(screen.getByRole('button', { name: 'Jarvitel' }))
    fireEvent.click(screen.getByRole('button', { name: 'Jarvitel' }))
    fireEvent.mouseDown(await screen.findByRole('dialog', { name: 'Jarvitel' }))
    expect(geste).not.toHaveBeenCalled()
  })

  it('le bouton « Jarvitel » ouvre le chat sans rien envoyer, puis le referme ; Echap et « Fermer » le referment aussi', async () => {
    const pont = installerFauxPont({ 'ChatJarvitel.Capturer': () => null })
    rendre()
    const bouton = screen.getByRole('button', { name: 'Jarvitel' })
    expect(bouton.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(bouton)
    await screen.findByText(/Bonjour, je suis Jarvitel/)
    expect(bouton.getAttribute('aria-expanded')).toBe('true')
    expect(pont.appels.mock.calls.map(([nom]) => nom)).toEqual(['ChatJarvitel.Capturer'])
    fireEvent.click(bouton)
    expect(screen.queryByRole('dialog')).toBeNull()
    fireEvent.click(bouton)
    await screen.findByRole('textbox', { name: 'Message à Jarvitel' })
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
    fireEvent.click(bouton)
    await screen.findByRole('textbox', { name: 'Message à Jarvitel' })
    fireEvent.click(screen.getByRole('button', { name: 'Fermer' }))
    expect(screen.queryByRole('dialog')).toBeNull()
  })
})

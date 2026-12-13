import { afterEach, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { FilJarvitel } from './FilJarvitel'

afterEach(() => { cleanup(); retirerFauxPont() })

const affichage = { recu: null, saisie: false, occupe: false, fermer: () => {}, nouveau: () => {}, limite: 1000 }
const premier = {
  suivi: '82GB-7D34', etat: 'Attente', revision: 1,
  messages: [{ source: 'Declarant', instant: '2026-12-13T10:00:00Z', texte: 'Écran vide.' }],
}

it('garde le complément dans le bon échange, même en cas de révision dépassée', async () => {
  let etat = 'Attente'
  installerFauxPont({
    'FilJarvitel.MesEchanges': () => [{ ...premier, etat }, { ...premier, suivi: 'Y9J6-T8AR', etat: 'Tests' }],
    'FilJarvitel.Completer': () => { throw new Error('409') },
  })
  render(<FilJarvitel {...affichage}>Formulaire</FilJarvitel>)
  const liste = await screen.findByRole('combobox')
  fireEvent.change(screen.getByRole('textbox'), { target: { value: 'Le matin' } })
  fireEvent.change(liste, { target: { value: 'Y9J6-T8AR' } })
  expect(screen.getByText('Tests en cours')).toBeTruthy()
  expect((screen.getByRole('textbox') as HTMLTextAreaElement).value).toBe('')
  fireEvent.change(liste, { target: { value: premier.suivi } })
  fireEvent.click(screen.getByText('Ajouter le complément'))
  expect((await screen.findByRole('alert')).textContent).toContain('non confirmé')
  etat = 'ADecider'
  fireEvent.click(screen.getByText('Actualiser'))
  expect(await screen.findByText('Décision en attente')).toBeTruthy()
  expect((screen.getByRole('textbox') as HTMLTextAreaElement).value).toBe('Le matin')
})

it('un nouveau reçu absent de la file ne montre jamais un ancien fil à sa place', async () => {
  installerFauxPont({ 'FilJarvitel.MesEchanges': () => [premier] })
  render(<FilJarvitel {...affichage} recu="Y9J6-T8AR">Reçu Y9J6-T8AR</FilJarvitel>)
  expect(await screen.findByText(/Gardez votre numéro/)).toBeTruthy()
  expect(screen.getByText('Reçu Y9J6-T8AR')).toBeTruthy()
  expect(screen.queryByRole('log')).toBeNull()
})

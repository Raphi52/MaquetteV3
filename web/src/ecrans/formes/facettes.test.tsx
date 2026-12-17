// Les filtres que les lignes d'un ecran genere offrent a la barre (facettes.ts), sur le scenario de la maquette choisie : « Diligences RCS ».
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const ligne = (id: string, nom: string, numero: string, suite: string, etat = 'AFaire'): LigneEcranVue =>
  ({ nom, precisions: `Dossier RCS ${numero} · ${suite}`, groupe: 'Diligences', etat, faites: [], id })
const listeDeTravail = [
  ligne('1', 'BANDE JAUNE', '2024 B 00408', 'en cours'), ligne('2', 'ATRIA GROUPE', '2024 B 00378', 'en cours', 'Modifiee'),
  ligne('3', 'NOVEA', '2023 D 00713', 'clôturée'),
]
const trouvee = ligne('9', 'GREEN CATCH', '2001 D 00594', 'clôturée')
const diligences: DescripteurEcranVue = {
  code: 'PROC_MDIL', titre: 'Diligences RCS', forme: 'Fiche', sujet: 'diligences', recherche: 'Rechercher une diligence…', criteres: [],
  valider: 'Enregistrer', rang: 1, groupes: ['Diligences'], marches: [], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  etats: [{ code: 'AFaire', libelle: 'À modifier', icone: 'a-traiter' }, { code: 'Modifiee', libelle: 'Modifiée', icone: 'validee' }],
}

async function ouvrir(travail = listeDeTravail) {
  const base = (lignes: LigneEcranVue[], cherchees: string[] = []) =>
    ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], recherche: true, cherchees })
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => base(travail),
    'EcranGenere.Chercher': (_code, texte) => base(
      texte === '2024' ? travail.filter((l) => l.precisions.includes('2024')) : texte === '' ? travail : [trouvee], ['Diligences']),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: null }),
  })
  const { container } = render(<EcranGenere descripteur={diligences} />)
  const noms = () => [...container.querySelectorAll('.rig-lm-identite__nom')].map((n) => n.textContent)
  await waitFor(() => expect(noms()).toHaveLength(travail.length))
  const champ = container.querySelector<HTMLInputElement>('.rig-lm-cherche__saisie')!
  return {
    pont, champ, noms,
    ecrire: (value: string) => fireEvent.change(champ, { target: { value } }),
    puces: () => [...container.querySelectorAll('.rig-lm-suggestions .rig-lm-vue')].map((p) => p.textContent),
    jetons: () => [...container.querySelectorAll('.rig-lm-jeton')].map((j) => j.textContent),
    suite: () => container.querySelector('.rig-lm-cherche__suite')?.textContent ?? null,
  }
}

describe('les filtres offerts par les lignes', () => {
  it('etats, annees et natures en puces, avec leur compte ; un clic filtre et pose un jeton', async () => {
    const e = await ouvrir()
    expect(e.puces()).toEqual(['à modifier 2', 'modifiée 1', '2024 2', '2023 1', 'en cours 2', 'clôturée 1'])
    fireEvent.click([...document.querySelectorAll('.rig-lm-vue')].find((p) => p.textContent === 'clôturée 1')!)
    expect([e.jetons(), e.noms()]).toEqual([['clôturée'], ['NOVEA']])
  })

  // Vu dans l'application le 17/12/2026 : « abrégé AACE 1 », « adminkebbabi 1 », « la SARL CM COMMUNICATION 1 » en puces. Ce qui est propre a
  // une ligne l'identifie, il ne la classe pas ; il se trouve toujours en l'ecrivant.
  it('ce qui est propre a une ligne n\'est pas une puce ; une nature qui revient en est une, meme seule', async () => {
    const clients = Array.from({ length: 24 }, (_, i) => ligne(`c${i}`, `CLIENT ${i}`, `2024 B ${10000 + i}`, `abrégé ${'ABCDEFGHIJKLMNOPQRSTUVWX'[i]}${i < 6 ? ' · retour de courrier' : ''}`))
    expect((await ouvrir(clients)).puces()).toEqual(['retour de courrier 6'])
    cleanup(); retirerFauxPont()
    expect((await ouvrir(clients.slice(6, 10))).puces()).toEqual([])
  })

  // Entree qui ferait echouer ce test (vue dans l'application le 17/12/2026) : « en c » part chercher dans la base, qui ne rend que
  // « GREEN CATCH » ; les filtres lus dans ces seules lignes ne savaient plus completer « en cours ».
  it('le critere qu\'on ecrit reste offert quand la base ne rend que d\'autres lignes', async () => {
    const e = await ouvrir()
    e.ecrire('en c')
    await waitFor(() => expect(e.noms()).toEqual(['GREEN CATCH']))
    expect(e.suite()).toBe('en coursTab')
    fireEvent.keyDown(e.champ, { key: 'Tab' })
    await waitFor(() => expect(e.noms()).toEqual(['BANDE JAUNE', 'ATRIA GROUPE']))
    expect([e.champ.value, e.jetons()]).toEqual(['', ['en cours']])
  })

  it('une annee part chercher dans la base, au-dela des lignes montrees ; les autres annees restent offertes', async () => {
    const e = await ouvrir()
    e.ecrire('2024')
    e.ecrire('2024 ')
    await waitFor(() => expect(e.pont.appels).toHaveBeenCalledWith('EcranGenere.Chercher', 'PROC_MDIL', '2024', {}))
    await waitFor(() => expect(e.noms()).toEqual(['BANDE JAUNE', 'ATRIA GROUPE']))
    expect(e.jetons()).toEqual(['2024'])
    expect(e.puces()).toContain('2023 1')
  })
})

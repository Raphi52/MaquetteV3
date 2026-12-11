// LA FICHE EN « SOMMAIRE SOMBRE » (/draft du 11/12/2026, conv-2476 : Raphael a choisi la proposition 4 du tour 3 -- le sommaire des
// sections a gauche, habille comme le menu de gauche de RigV3, et chaque section en carte qui s'ouvre et se ferme). Maquette :
// D:\AutoWinOS\.autowin-tmp\conv-2476\generer3.mjs (s4). FicheSommaire.tsx, monte par FormeFiche.tsx.
// Ce qui est prouve : le sommaire liste les sections avec leurs champs requis et son pied les compte ; la premiere carte est ouverte,
// les autres fermees montrent un resume ; un clic dans le sommaire ouvre la carte et la marque ; Tout ouvrir / Tout fermer ; une carte
// qui porte un champ en rouge s'ouvre d'elle-meme (l'agent est amene au champ, jamais cache derriere une carte fermee).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type = 'Texte', obligatoire = false) => ({ libelle, type, options: [], ...(obligatoire ? { obligatoire } : {}) })
const instance = {
  code: 'PROC_MJUD', titre: 'Instance judiciaire', forme: 'Fiche', sujet: 'instances judiciaires', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 2,
  etats: [{ code: 'AFaire', libelle: 'À modifier', icone: 'a-faire' }],
  groupes: ['Au fond'], marches: [], parametres: [], gestes: [], lignes: [], colonnes: [],
  sections: [
    { titre: 'Instance', consigne: 'La saisine du tribunal ne dépasse pas l’enrôlement.', obligatoire: false,
      champs: [champ('Numéro de rôle'), champ('Date de l’acte', 'Date', true), champ('Saisine tribunal', 'Date', true)] },
    { titre: 'Parties', consigne: 'Demandeurs et défendeurs, chacun dans sa liste.', obligatoire: false,
      champs: [champ('Demandeurs', 'Tableau'), champ('Défendeurs', 'Tableau')] },
    { titre: 'Note sur l’instance', consigne: 'Une note à la fois.', obligatoire: false, champs: [champ('Texte de la note', 'Zone')] },
  ],
} as unknown as DescripteurEcranVue

const ligne: LigneEcranVue = { nom: 'DURAND c/ MARTIN', precisions: 'Rôle 2026OP01716', groupe: 'Au fond', etat: 'AFaire', faites: [], id: '1716' }
const lu = (libelle: string, valeur: string, modifiable = true) => ({ libelle, valeur, modifiable, colonnes: [], lignes: [] })
const liste = (libelle: string, lignes: string[][]) => ({ libelle, valeur: '', modifiable: false, colonnes: ['Désignation'], lignes })

async function ouvrir(geste?: () => unknown) {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] }),
    'EcranGenere.Fiche': () => ({
      mode: 'base', message: null,
      fiche: { procedure: 'PROC_MJUD', id: '1716', nom: ligne.nom, lectureSeule: false, motif: null, sections: [
        { titre: 'Instance', champs: [lu('Numéro de rôle', '2026OP01716', false), lu('Date de l’acte', '2026-10-06'), lu('Saisine tribunal', '2026-10-06')] },
        { titre: 'Parties', champs: [liste('Demandeurs', [['ME DURAND']]), liste('Défendeurs', [['MR MARTIN'], ['MME MARTIN']])] },
        { titre: 'Note sur l’instance', champs: [lu('Texte de la note', '')] },
      ] },
    }),
    ...(geste ? { 'EcranGenere.Geste': geste } : {}),
  })
  const rendu = render(<EcranGenere descripteur={instance} />)
  const c = rendu.container
  await waitFor(() => expect(c.querySelector('.rig-lm-identite__nom')).not.toBeNull())
  fireEvent.click([...c.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom'))!)
  await waitFor(() => expect(c.textContent).toContain('Fiche lue dans la base du greffe 3801.'))
  return { c, pont }
}

const sommaire = (c: HTMLElement) => c.querySelector<HTMLElement>('nav.rig-eg-sommaire')
const entrees = (c: HTMLElement) => [...c.querySelectorAll<HTMLButtonElement>('.rig-eg-sommaire__entree')]
const entree = (c: HTMLElement, titre: string) => entrees(c).find((b) => b.querySelector('.rig-eg-sommaire__titre')?.textContent === titre)!
const carte = (c: HTMLElement, titre: string) => c.querySelector<HTMLElement>(`section.rig-eg-carte[aria-label="${titre}"]`)!
const tete = (c: HTMLElement, titre: string) => carte(c, titre).querySelector<HTMLButtonElement>('button.rig-eg-carte__tete')!
const ouverte = (c: HTMLElement, titre: string) => tete(c, titre).getAttribute('aria-expanded') === 'true'
const corps = (c: HTMLElement, titre: string) => carte(c, titre).querySelector<HTMLElement>('.rig-eg-carte__corps')!
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!

describe('Fiche : sommaire sombre et sections en cartes repliables', () => {
  it('le sommaire liste les sections, leurs champs requis et le compte des lignes lues ; son pied compte sections et requis', async () => {
    const { c } = await ouvrir()
    expect(sommaire(c)).not.toBeNull()
    expect(entrees(c).map((b) => b.querySelector('.rig-eg-sommaire__titre')!.textContent)).toEqual(['Instance', 'Parties', 'Note sur l’instance'])
    expect(entree(c, 'Instance').querySelector('.rig-eg-sommaire__compte')!.textContent).toBe('2 requis')
    expect(entree(c, 'Parties').querySelector('.rig-eg-sommaire__compte')!.textContent).toBe('3')
    expect(entree(c, 'Note sur l’instance').querySelector('.rig-eg-sommaire__compte')).toBeNull()
    expect(c.querySelector('.rig-eg-sommaire__bilan')!.textContent).toBe('3 sections · 2 champs requis')
  })

  it('la premiere carte est ouverte et marquee ; les autres fermees montrent leur resume, leur corps reste cache', async () => {
    const { c } = await ouvrir()
    expect(ouverte(c, 'Instance')).toBe(true)
    expect(corps(c, 'Instance').hidden).toBe(false)
    expect(entree(c, 'Instance').getAttribute('aria-current')).toBe('true')
    expect(ouverte(c, 'Parties')).toBe(false)
    expect(corps(c, 'Parties').hidden).toBe(true)
    expect(tete(c, 'Parties').querySelector('.rig-eg-carte__resume')!.textContent).toBe('Demandeurs : 1 · Défendeurs : 2')
    expect(tete(c, 'Note sur l’instance').querySelector('.rig-eg-carte__resume')!.textContent).toBe('Une note à la fois.')
    // Ouverte, une carte n'a plus de resume : sa consigne est dans son corps.
    expect(tete(c, 'Instance').querySelector('.rig-eg-carte__resume')).toBeNull()
  })

  it('un clic dans le sommaire ouvre la carte et la marque ; un clic sur l’en-tete d’une carte la ferme ; plusieurs restent ouvertes', async () => {
    const { c } = await ouvrir()
    fireEvent.click(entree(c, 'Parties'))
    expect(ouverte(c, 'Parties')).toBe(true)
    expect(ouverte(c, 'Instance')).toBe(true)
    expect(entree(c, 'Parties').getAttribute('aria-current')).toBe('true')
    expect(entree(c, 'Instance').getAttribute('aria-current')).toBeNull()
    fireEvent.click(tete(c, 'Instance'))
    expect(ouverte(c, 'Instance')).toBe(false)
    expect(corps(c, 'Instance').hidden).toBe(true)
  })

  it('Tout ouvrir ouvre chaque carte, Tout fermer les ferme toutes', async () => {
    const { c } = await ouvrir()
    fireEvent.click(bouton(c, 'Tout ouvrir'))
    expect(['Instance', 'Parties', 'Note sur l’instance'].map((t) => ouverte(c, t))).toEqual([true, true, true])
    fireEvent.click(bouton(c, 'Tout fermer'))
    expect(['Instance', 'Parties', 'Note sur l’instance'].map((t) => ouverte(c, t))).toEqual([false, false, false])
  })

  it('une carte fermee qui porte un champ en rouge s’ouvre d’elle-meme, et l’agent est amene au champ', async () => {
    const motif = '« Texte de la note » : 100 caractères au plus.'
    const { c } = await ouvrir(() => ({ fait: false, message: motif, sansEcrivain: false, ids: [],
      erreurs: [{ champ: 'Note sur l’instance › Texte de la note', message: motif }] }))
    fireEvent.change(c.querySelector('textarea[aria-label="Texte de la note"]')!, { target: { value: 'x'.repeat(120) } })
    expect(ouverte(c, 'Note sur l’instance')).toBe(false)
    fireEvent.click(bouton(c, 'Enregistrer'))
    await waitFor(() => expect(ouverte(c, 'Note sur l’instance')).toBe(true))
    expect(corps(c, 'Note sur l’instance').hidden).toBe(false)
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Texte de la note')
  })
})

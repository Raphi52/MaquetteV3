// L'OBJET A MODIFIER SE CHOISIT DANS LA GRILLE DE LA FICHE (lot 48 du plan-0b5d53ce, 10/12/2026 ; commun.tsx, TableauLu ; FicheEcran.cs, ChampFiche.Choix) :
// l'evenement, l'etablissement ou l'intervenant d'une PC se coche dans son tableau, au lieu d'un numero tape. La ligne cochee pose son n° (sa
// premiere cellule) dans le champ « N° ... a modifier », qui se lit sans se taper ; la barre noire de selection, sous la liste
// (ListeModerne.BarreSelection, regle d'interface du 09/12/2026), le dit et la decoche. Jumeau : un tableau sans choix reste en lecture, sans case.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })
const SECTION = 'Établissements de la PC'
const NUMERO = 'N° de l\'établissement à modifier'

const mpc: DescripteurEcranVue = {
  code: 'PROC_MPC', titre: 'Procedure collective', forme: 'Fiche', sujet: 'procédures collectives', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 2, etats: [{ code: 'AFaire', libelle: 'À modifier', icone: 'a-traiter' }],
  groupes: ['Procédure collective (PC)'], marches: [], colonnes: [], parametres: [], gestes: [], lignes: [], parLot: false,
  sections: [
    { titre: SECTION, consigne: '', obligatoire: false, champs: [
      champ('Établissements de la procédure', 'Tableau'), champ(NUMERO), champ('Nouvelle enseigne'), champ('Organes', 'Tableau')] },
  ],
}

const ligne: LigneEcranVue = { nom: 'MPC ZETA', precisions: '', groupe: 'Procédure collective (PC)', etat: 'AFaire', faites: [], id: 'P-1316106' }

function monter() {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] }),
    'EcranGenere.Fiche': () => ({
      mode: 'base', message: null,
      fiche: { procedure: 'PROC_MPC', id: 'P-1316106', nom: ligne.nom, lectureSeule: false, motif: null,
        sections: [{ titre: SECTION, champs: [
          { libelle: 'Établissements de la procédure', valeur: '', modifiable: false, colonnes: ['N°', 'Type d’adresse', 'Enseigne'],
            lignes: [['1', 'SPM', 'ENSEIGNE BANC'], ['2', 'SEC', '']], choix: NUMERO },
          { libelle: NUMERO, valeur: '', modifiable: true, colonnes: [], lignes: [] },
          { libelle: 'Nouvelle enseigne', valeur: '', modifiable: true, colonnes: [], lignes: [] },
          { libelle: 'Organes', valeur: '', modifiable: false, colonnes: ['N°', 'Abrégé'], lignes: [['1', 'MPCLIQ']] },
        ] }] },
    }),
    'EcranGenere.Geste': () => ({ fait: true, message: 'Procédure collective modifiée : établissement n° 2 modifié.', sansEcrivain: false, ids: ['P-1316106'] }),
  })
  return { pont, ...render(<EcranGenere descripteur={mpc} />) }
}

async function ouvrir(c: HTMLElement) {
  await waitFor(() => expect([...c.querySelectorAll('tr')].some((tr) => tr.textContent?.includes(ligne.nom))).toBe(true))
  fireEvent.doubleClick([...c.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === ligne.nom)!)
  await waitFor(() => expect(c.textContent).toContain('Fiche lue dans la base du greffe 3801.'))
}

const caseDe = (c: HTMLElement, n: string) => c.querySelector<HTMLInputElement>(`input[aria-label="Choisir la ligne n° ${n}"]`)
const numeroLu = (c: HTMLElement) => c.querySelector(`.rig-eg-lu__valeur[aria-label="${NUMERO}"]`)?.textContent
const barre = (c: HTMLElement) => c.querySelector('[role="toolbar"][aria-label="Actions sur la sélection"]')

describe('Fiche : la ligne a modifier se coche dans son tableau', () => {
  it('cocher la ligne n° 2 pose son n° (le champ ne se tape pas) et l’envoie avec la saisie ; la barre de sélection le dit', async () => {
    const { pont, container } = monter()
    await ouvrir(container)
    expect(container.querySelector(`input[aria-label="${NUMERO}"]`)).toBeNull()
    expect(numeroLu(container)).toBe('— (cochez une ligne de « Établissements de la procédure »)')
    expect(barre(container)).toBeNull()
    fireEvent.click(caseDe(container, '2')!)
    expect(caseDe(container, '2')!.checked).toBe(true)
    expect(caseDe(container, '1')!.checked).toBe(false)
    expect(numeroLu(container)).toBe('2')
    expect(barre(container)?.textContent).toContain('Ligne n° 2 : les champs ci-dessous s’appliquent à elle.')
    fireEvent.change(container.querySelector<HTMLInputElement>('input[aria-label="Nouvelle enseigne"]')!, { target: { value: 'ENSEIGNE DEUX' } })
    fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Enregistrer')!)
    await waitFor(() => expect(container.textContent).toContain('établissement n° 2 modifié'))
    const geste = pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Geste')!
    expect(geste[6]).toEqual({ [`${SECTION} › ${NUMERO}`]: '2', [`${SECTION} › Nouvelle enseigne`]: 'ENSEIGNE DEUX' })
  })

  it('une seule ligne cochée à la fois ; « Vider la sélection » la décoche et vide le n°', async () => {
    const { container } = monter()
    await ouvrir(container)
    fireEvent.click(caseDe(container, '1')!)
    fireEvent.click(caseDe(container, '2')!)
    expect([caseDe(container, '1')!.checked, caseDe(container, '2')!.checked]).toEqual([false, true])
    fireEvent.click(container.querySelector('button[aria-label="Vider la sélection"]')!)
    expect(caseDe(container, '2')!.checked).toBe(false)
    expect(barre(container)).toBeNull()
    expect(numeroLu(container)).toBe('— (cochez une ligne de « Établissements de la procédure »)')
  })

  it('jumeau : un tableau sans choix reste en lecture, sans case à cocher', async () => {
    const { container } = monter()
    await ouvrir(container)
    const organes = container.querySelector('table[aria-label="Organes"]')!
    expect(organes.querySelector('input[type=checkbox]')).toBeNull()
    expect(organes.textContent).toContain('MPCLIQ')
  })
})

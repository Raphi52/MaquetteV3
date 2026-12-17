// LES PARAMETRES PROPOSES d'un Etat (lot 26 du plan-0b5d53ce, 11/12/2026). Ecran vise : « Relevé BODACC » (PROC_RELVEBOD) -- RIG v2 montre les
// prix de l'annee dans ses champs avant d'imprimer (FrmReleveBodacc.frm MAJMontantGratuit) ; EcrivainReleveBodacc refuse un « Imprimer » aux
// prix vides en les PROPOSANT (ResultatGeste.Propositions, au libelle du parametre). L'ecran les pose dans les parametres restes vides, en rouge ;
// jumeau : un prix deja saisi n'est pas remplace.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { premiereDonnee } from '../../test/cellules'

afterEach(() => { cleanup(); retirerFauxPont() })

const PrixA = 'Prix BODACC A', PrixB = 'Prix BODACC B', Payantes = 'Payantes'
const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_RELEVE', titre: 'Relevé test', forme: 'Etat', sujet: 'annonces', recherche: 'Rechercher…', criteres: [],
  valider: 'Imprimer', rang: 5,
  etats: [{ code: 'Validee', libelle: 'Annonces', icone: 'validee' }],
  groupes: [Payantes], marches: [], gestes: ['Imprimer'], lignes: [], sections: [],
  parametres: [
    { libelle: PrixA, type: 'Montant', options: [] },
    { libelle: PrixB, type: 'Montant', options: [] },
  ],
  colonnes: [{ libelle: 'Annonces', type: 'Texte', options: [] }, { libelle: 'A', type: 'Nombre', options: [] }],
}
const ligne: LigneEcranVue = { nom: 'Annonces payantes', precisions: '1er trimestre 2001', groupe: Payantes, etat: 'Validee', faites: [], id: 'P', valeurs: ['Payantes', '2'] }
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] })
const motif = 'Prix BODACC du 1er trimestre 2001 proposés comme RIG v2 : vérifiez-les, puis « Imprimer ».'
const verifier = 'Prix de RIG v2 pour 2001 proposé : vérifiez-le.'
const refus = {
  fait: false, message: motif, sansEcrivain: false, ids: [],
  erreurs: [{ champ: PrixA, message: verifier }, { champ: PrixB, message: verifier }],
  propositions: { [PrixA]: '1.16', [PrixB]: '1.16' },
}

const parametre = (c: HTMLElement, libelle: string) => c.querySelector(`aside [aria-label="${libelle}"]`) as HTMLInputElement | null
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)

async function imprimer(saisir?: [string, string]) {
  installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Geste': () => refus })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(premiereDonnee(container)?.textContent).toContain('Payantes'))
  if (saisir) fireEvent.change(parametre(container, saisir[0])!, { target: { value: saisir[1] } })
  fireEvent.click(bouton(container, 'Imprimer')!)
  return container
}

describe('Etat : ce que l’ecrivain propose remplit les parametres restes vides', () => {
  it('prix vides : les prix proposés sont posés dans leurs champs, en rouge avec leur message', async () => {
    const c = await imprimer()
    await waitFor(() => expect(parametre(c, PrixA)!.value).toBe('1.16'))
    expect(parametre(c, PrixB)!.value).toBe('1.16')
    expect(parametre(c, PrixA)!.getAttribute('aria-invalid')).toBe('true')
    expect(c.querySelector('aside')!.textContent).toContain(verifier)
  })

  it('jumeau : un prix déjà saisi n’est pas remplacé ; le champ vide reçoit le sien', async () => {
    const c = await imprimer([PrixA, '1.20'])
    await waitFor(() => expect(parametre(c, PrixB)!.value).toBe('1.16'))
    expect(parametre(c, PrixA)!.value).toBe('1.20')
  })
})

// UN ENREGISTREMENT QUI SUPPRIME L'OBJET (lot 10 du plan-30d57fd7, 31/12/2026 ; FormeFiche.tsx) : la fiche ne se relit plus, l'ecran revient a la liste avec le compte rendu du geste.
// Jumeau : la fiche qui se relit reste ouverte.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur: DescripteurEcranVue = {
  code: 'PROC_FICTIF', titre: 'Corriger un dépôt', forme: 'Fiche', sujet: 'dépôts', recherche: 'Rechercher…', criteres: [], valider: 'Valider', rang: 2,
  etats: [{ code: 'AFaire', libelle: 'À corriger', icone: 'a-traiter' }], groupes: ['Dépôts'], marches: [], colonnes: [], parametres: [], gestes: [], lignes: [], parLot: false,
  sections: [{ titre: 'Dépôt', consigne: '', obligatoire: false, champs: [{ libelle: 'Motif', type: 'Texte', options: [] }] }],
}
const ligne: LigneEcranVue = { nom: 'DEPOT 1', precisions: '', groupe: 'Dépôts', etat: 'AFaire', faites: [], id: '1' }
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!

async function supprimer(resteLa: boolean) {
  let fait = false
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: fait && !resteLa ? [] : [ligne], exemples: [] }),
    'EcranGenere.Fiche': () => fait && !resteLa ? { mode: 'exemple', message: "Rien ne porte l'identifiant 1 dans la base du greffe 3801.", fiche: null }
      : { mode: 'base', message: null, fiche: { procedure: 'PROC_FICTIF', id: '1', nom: ligne.nom, lectureSeule: false, motif: null,
          sections: [{ titre: 'Dépôt', champs: [{ libelle: 'Motif', valeur: '', modifiable: true, colonnes: [], lignes: [] }] }] } },
    'EcranGenere.Geste': () => { fait = true; return { fait: true, message: 'Le dépôt 1 est supprimé.', sansEcrivain: false, ids: ['1'] } },
  })
  const { container: c } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(c.textContent).toContain('DEPOT 1'))
  fireEvent.doubleClick([...c.querySelectorAll('tr')].find((tr) => tr.textContent?.includes('DEPOT 1'))!)
  await waitFor(() => expect(c.querySelector('input[aria-label="Motif"]')).not.toBeNull())
  fireEvent.change(c.querySelector('input[aria-label="Motif"]')!, { target: { value: 'saisi par erreur' } })
  fireEvent.click(bouton(c, 'Enregistrer'))
  await waitFor(() => expect(c.textContent).toContain('Le dépôt 1 est supprimé.'))
  return c
}

describe('Fiche : l’objet supprimé par son enregistrement', () => {
  it('la liste revient, avec le compte rendu', async () => {
    const c = await supprimer(false)
    await waitFor(() => expect(c.querySelector('input[aria-label="Motif"]')).toBeNull())
    expect(c.textContent).toContain('Le dépôt 1 est supprimé.')
    expect(c.textContent).not.toContain('Fiche figée')
    expect(c.textContent).not.toContain('Rien ne porte')
  })

  it('jumeau : la fiche qui existe encore reste ouverte', async () => {
    const c = await supprimer(true)
    await waitFor(() => expect(c.querySelector('input[aria-label="Motif"]')).not.toBeNull())
  })
})

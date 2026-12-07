// « À corriger : N » en tete d'une liste qui a des lignes en rouge (decision du chef du plan-0b5d53ce : « une liste avec des lignes rouges
// montre aussi leur nombre » ; 4e passage du lot 10, 03/12/2026). Ecrans vises : « Signature électronique » (PROC_SIGNJUD, forme File :
// « Pas de requête en GED » lu en erreur) et « Destinataires » (PROC_DEST_REDA, forme Referentiel : la cellule refusee). Le nombre vient du
// resume commun des listes (synthese, commun.tsx). Jumeaux : une liste sans ligne rouge ne dit rien.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const etats = [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' }]
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent?.startsWith(texte))!
const base = (lignes: LigneEcranVue[]): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })

// ------------------------------------------------------------------ File (« Signature électronique »)
const file: DescripteurEcranVue = {
  code: 'PROC_TEST_FILE', titre: 'Signature test', forme: 'File', sujet: 'décisions', recherche: 'Rechercher…', criteres: [], valider: 'Envoyer au juge',
  rang: 1, etats, groupes: ['Pour le juge'], marches: [], parametres: [], gestes: ['Envoyer au juge'], lignes: [], colonnes: [], sections: [],
}
const sansRequete: LigneEcranVue = { nom: 'IP A', precisions: 'Rôle 2010IP01208', groupe: 'Pour le juge', etat: 'AFaire', faites: [], id: '1',
  erreur: 'Pas de requête en GED' }
const saine: LigneEcranVue = { nom: 'IP B', precisions: 'Rôle 2010IP01209', groupe: 'Pour le juge', etat: 'AFaire', faites: [], id: '2' }

describe('File : le nombre de lignes en rouge en tête de la liste', () => {
  it('une ligne lue en erreur : « À corriger : 1 » ; un geste refusé sur une autre ligne : « À corriger : 2 »', async () => {
    installerFauxPont({
      'EcranGenere.Lignes': () => base([sansRequete, saine]),
      'EcranGenere.Geste': () => ({ fait: false, message: 'Rôle 2010IP01209 : Pas de mail pour le juge', sansEcrivain: false, ids: [],
        erreurs: [{ champ: '', message: 'Pas de mail pour le juge', id: '2' }] }),
    })
    const { container } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(container.textContent).toContain('À corriger : 1'))
    fireEvent.click(container.querySelector('tbody input[type="checkbox"]:not([disabled])')!)
    fireEvent.click(bouton(container, 'Envoyer au juge'))
    await waitFor(() => expect(container.textContent).toContain('À corriger : 2'))
  })

  // Lot 18 du plan-0b5d53ce : un geste FAIT dont une ligne est refusee (la relance a 3 lignes, 1 rouge et 2 ecrites) : la ligne refusee passe
  // en rouge avec son message, la liste dit ce qui a ete ecrit, et les autres lignes ne sont pas touchees.
  it('un geste fait qui refuse une ligne : la ligne refusée est en rouge, le message dit ce qui est écrit', async () => {
    const autre: LigneEcranVue = { nom: 'IP C', precisions: 'Rôle 2010IP01210', groupe: 'Pour le juge', etat: 'AFaire', faites: [], id: '3' }
    installerFauxPont({
      'EcranGenere.Lignes': () => base([saine, autre]),
      'EcranGenere.Geste': () => ({ fait: true, message: 'Relance 1 faite pour 1 dossier. 1 ligne refusée en rouge : rien n’est écrit pour elle.',
        sansEcrivain: false, ids: ['3'], erreurs: [{ champ: '', message: 'Pas de mail pour le juge', id: '2' }] }),
    })
    const { container } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]:not([disabled])').length).toBe(2))
    container.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]:not([disabled])').forEach((c) => fireEvent.click(c))
    fireEvent.click(bouton(container, 'Envoyer au juge'))
    await waitFor(() => expect(container.textContent).toContain('À corriger : 1'))
    expect(container.textContent).toContain('1 ligne refusée en rouge')
    expect(container.textContent).toContain('Pas de mail pour le juge')
  })

  it('jumeau : sans ligne en erreur, la liste ne dit rien à corriger', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base([saine]) })
    const { container } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(container.querySelector('.rig-lm-identite__nom')).not.toBeNull())
    expect(container.textContent).not.toContain('À corriger')
  })
})

// ------------------------------------------------------------------ Referentiel (« Destinataires »)
const referentiel: DescripteurEcranVue = {
  code: 'PROC_TEST_REF', titre: 'Destinataires test', forme: 'Referentiel', sujet: 'destinataires', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 1, etats, groupes: ['Destinataires divers'], marches: [], parametres: [], gestes: [], lignes: [], sections: [],
  colonnes: [{ libelle: 'Destinataire', type: 'Texte', options: [] }, { libelle: 'Édition', type: 'Texte', options: [] }],
}
const destinataire: LigneEcranVue = { nom: 'HUISSIER', precisions: 'expédition', groupe: 'Destinataires divers', etat: 'EnCours', faites: [], id: 'D-1',
  valeurs: ['HUISSIER', 'E'] }
const doublon = 'Ce destinataire est déjà dans la liste !'

async function ajouter(reponse: unknown) {
  installerFauxPont({ 'EcranGenere.Lignes': () => base([destinataire]), 'EcranGenere.Geste': () => reponse })
  const { container } = render(<EcranGenere descripteur={referentiel} />)
  await waitFor(() => expect(container.querySelector('tbody tr')).not.toBeNull())
  fireEvent.click(bouton(container, 'Ajouter'))
  const [nom] = [...container.querySelectorAll('tr.rig-eg-ligne--edition input[type=text]')] as HTMLInputElement[]
  fireEvent.change(nom!, { target: { value: 'HUISSIER' } })
  fireEvent.click(bouton(container, 'Enregistrer'))
  return container
}

describe('Referentiel : la ligne refusée comptée en tête de la liste', () => {
  it('une cellule refusée : « À corriger : 1 » ; annuler la ligne retire le compte', async () => {
    const c = await ajouter({ fait: false, message: doublon, sansEcrivain: false, ids: [], erreurs: [{ champ: 'Destinataire', message: doublon }] })
    await waitFor(() => expect(c.textContent).toContain('À corriger : 1'))
    fireEvent.click(bouton(c, 'Annuler'))
    expect(c.textContent).not.toContain('À corriger')
  })

  it('jumeau : un refus sans cellule nommée ne compte aucune ligne à corriger', async () => {
    const c = await ajouter({ fait: false, message: 'Refus général.', sansEcrivain: false, ids: [] })
    await waitFor(() => expect(c.textContent).toContain('Refus général.'))
    expect(c.textContent).not.toContain('À corriger')
  })
})

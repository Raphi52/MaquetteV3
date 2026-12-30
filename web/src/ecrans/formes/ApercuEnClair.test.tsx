// L'APERCU D'UNE FICHE (Resultats.tsx) montrait les valeurs brutes du serveur : « 2025-10-14 », « oui », « [] » et le JSON d'une liste editable (vu a l'ecran sur PROC_XACTION, lot 2 du
// plan-30d57fd7, 23/12/2026). Il les dit comme la fiche ouverte (enClair, commun.tsx).
import { afterEach, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: ChampEcranVue['type'], colonnes: string[] = []) => ({ libelle, type, options: [], colonnes, visibleSi: null, bloqueSi: null, obligatoire: false }) as unknown as ChampEcranVue
const d: DescripteurEcranVue = {
  code: 'PROC_XACTION', titre: "Correction d'une formalité", forme: 'Fiche', sujet: 'formalités', recherche: 'Rechercher…', criteres: [], valider: 'Enregistrer', gestes: [], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À corriger', icone: 'a-traiter' }], groupes: ['Sans annonce'], marches: [], parametres: [], colonnes: [], lignes: [],
  sections: [{ titre: 'Action', consigne: '', obligatoire: false, champs: [champ("Date d'arrivée", 'Date'), champ('Passage direct', 'Case'), champ('Évènements', 'ListeEditable', ['Ordre', 'Texte']), champ('Mentions', 'ListeEditable', ['Texte'])] }],
}

it("l'aperçu dit une date, une case et une liste comme la fiche ouverte", async () => {
  const lu = (libelle: string, valeur: string) => ({ libelle, valeur, modifiable: true, colonnes: [], lignes: [] })
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [{ nom: 'CORRIGE ALPHA', precisions: '', groupe: 'Sans annonce', etat: 'AFaire', faites: [], id: '1' }], exemples: [] }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, greffe: '3801', fiche: { procedure: 'PROC_XACTION', id: '1', nom: 'CORRIGE ALPHA', lectureSeule: false, motif: null,
      sections: [{ titre: 'Action', champs: [lu("Date d'arrivée", '2025-10-14'), lu('Passage direct', 'oui'), lu('Évènements', '[{"id":"7","Ordre":"1","Texte":"Changement"}]'), lu('Mentions', '[]')] }] } }),
  })
  const { container } = render(<EcranGenere descripteur={d} />)
  await waitFor(() => expect(screen.getByText('CORRIGE ALPHA')).toBeTruthy())
  fireEvent.click(screen.getByText('CORRIGE ALPHA'))
  await waitFor(() => expect(container.textContent).toContain('14/10/2025'))
  expect(container.textContent).toContain('Oui')
  expect(container.textContent).toContain('1 · Changement')
  expect(container.textContent).not.toMatch(/\[|2025-10-14/)
})

it("l'aperçu dit le libellé d'un code du greffe, pas le code (« Type d'exercice : 2 », PROC_XDCA)", async () => {
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [{ nom: 'CORRIGE ALPHA', precisions: '', groupe: 'Sans annonce', etat: 'AFaire', faites: [], id: '1' }], exemples: [] }),
    'EcranGenere.Choix': () => ({ dossier: null, motif: null, inscrits: {}, listes: { typesExercice: [{ code: '2', libelle: 'Exercice statutaire standard' }] } }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, greffe: '3801', fiche: { procedure: 'PROC_XDCA', id: '1', nom: 'CORRIGE ALPHA', lectureSeule: false, motif: null,
      sections: [{ titre: 'Exercice', champs: [{ libelle: "Type d'exercice", valeur: '2', modifiable: true, colonnes: [], lignes: [] }] }] } }),
  })
  render(<EcranGenere descripteur={{ ...d, code: 'PROC_XDCA', sections: [{ titre: 'Exercice', consigne: '', obligatoire: false, champs: [{ ...champ("Type d'exercice", 'Texte'), listeDeCodes: 'typesExercice' } as ChampEcranVue] }] }} />)
  await waitFor(() => expect(screen.getByText('CORRIGE ALPHA')).toBeTruthy())
  fireEvent.click(screen.getByText('CORRIGE ALPHA'))
  await waitFor(() => expect(screen.getByText('Exercice statutaire standard (2)')).toBeTruthy())
})

it("l'aperçu dit un montant en clair, et saute une section de saisie encore vide", async () => {
  const lu = (libelle: string, valeur: string) => ({ libelle, valeur, modifiable: true, colonnes: [], lignes: [] })
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [{ nom: 'CORRIGE ALPHA', precisions: '', groupe: 'Sans annonce', etat: 'AFaire', faites: [], id: '1' }], exemples: [] }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, greffe: '3801', fiche: { procedure: 'PROC_XINS', id: '1', nom: 'CORRIGE ALPHA', lectureSeule: false, motif: null,
      sections: [{ titre: 'Décision', champs: [lu('Motif du refus', '')] }, { titre: 'Créance', champs: [lu('Montant total', '120000.00')] }] } }),
  })
  const { container } = render(<EcranGenere descripteur={{ ...d, code: 'PROC_XINS', sections: [{ titre: 'Décision', consigne: '', obligatoire: false, champs: [champ('Motif du refus', 'Texte')] }, { titre: 'Créance', consigne: '', obligatoire: false, champs: [champ('Montant total', 'Montant')] }] }} />)
  await waitFor(() => expect(screen.getByText('CORRIGE ALPHA')).toBeTruthy())
  fireEvent.click(screen.getByText('CORRIGE ALPHA'))
  await waitFor(() => expect(container.textContent?.replace(/\s/g, ' ')).toContain('120 000,00'))
  expect(container.textContent).not.toContain('Motif du refus')
})

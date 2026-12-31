// UNE FICHE POSE CE QUE L'ECRIVAIN PROPOSE (lot 12 du plan-0b5d53ce, 04/12/2026 ; FormeFiche.tsx, montrer) : la validation d'une mention
// en marge refuse tant que l'agent n'a pas vu ses articles (EcrivainMentionsEnMarge : RIG v2 lit l'article dans une table commune que la
// V3 n'a pas) et les PROPOSE (ResultatGeste.Propositions) ; la fiche les pose dans le champ vide, qui reste en rouge avec son message, et
// le second « Enregistrer » envoie ce que l'agent a vu. Jumeau : un champ que l'agent a deja rempli n'est pas ecrase.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue =>
  ({ libelle, type, options: [], ...partiel })

const mma: DescripteurEcranVue = {
  code: 'PROC_MMA', titre: 'Mentions en marge', forme: 'Fiche', sujet: 'mentions en marge', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 2, etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }],
  groupes: ['Autres inscriptions'], marches: [], colonnes: [], parametres: [], gestes: [], lignes: [], parLot: false,
  sections: [
    { titre: 'Décision', consigne: '', obligatoire: true, champs: [
      champ('Décision', 'Liste', { options: ['Valider', 'Réclamer', 'Refuser', 'Mettre en attente'] })] },
    { titre: 'Facturation', consigne: '', obligatoire: false, champs: [champ('Client à facturer'), champ('Articles', 'Zone')] },
  ],
}

const ligne: LigneEcranVue = { nom: 'MMA sur l’inscription 2026-13701', precisions: '', groupe: 'Autres inscriptions', etat: 'AFaire', faites: [], id: '1317103' }
const lu = (libelle: string) => ({ libelle, valeur: '', modifiable: true, colonnes: [], lignes: [] })
const articles = '24-PNVFMMC · Mention en marge de vendeur · 0,00 € HT · TVA 0 % · 0,00 € TTC · commentaire : |N° 2026-13701 : Alpha\n' +
                 '↳ 24-101 · Mention de changement de siège · 1,08 € HT · TVA 20 % · 1,30 € TTC\n24-98 · Ensemble des formalités · 3,19 € HT · TVA 20 % · 3,83 € TTC'
const motif = 'Articles proposés d’après les factures du greffe : vérifiez-les, corrigez-les s’il le faut, puis enregistrez.'

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`:is(input, select, textarea)[aria-label="${libelle}"]`)
function rouge(c: HTMLElement, libelle: string): string | null {
  const saisie = saisieDe(c, libelle)
  if (saisie?.getAttribute('aria-invalid') !== 'true') return null
  return c.querySelector(`#${CSS.escape(saisie.getAttribute('aria-describedby')!)}`)?.textContent ?? ''
}

function monter(descripteur = mma) {
  let appel = 0
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] }),
    // Le creancier est un client divers : les clients en compte ne le connaissent pas, et sa liste n'a pas de colonne d'abrege.
    'EcranGenere.Chercher': (procedure: unknown) => ({ mode: 'base', message: null, greffe: '3801', exemples: [],
      lignes: procedure !== 'PROC_CLIDIVERS' ? [] : [{ nom: 'PM SOGELEASE FRANCE', precisions: 'abrégé DIVBANC · 59 AVENUE DE CHATOU', groupe: 'Clients divers',
        etat: 'Validee', faites: [], id: '9', valeurs: ['PM', 'SOGELEASE FRANCE', '', 'A'] }] }),
    'EcranGenere.Fiche': () => ({
      mode: 'base', message: null,
      fiche: { procedure: 'PROC_MMA', id: '1317103', nom: ligne.nom, lectureSeule: false, motif: null,
        sections: [{ titre: 'Décision', champs: [lu('Décision')] }, { titre: 'Facturation', champs: [lu('Client à facturer'), lu('Articles')] }] },
    }),
    // 1er envoi : refus qui propose les articles et le client ; 2e : ecrit.
    'EcranGenere.Geste': () => ++appel === 1
      ? { fait: false, message: motif, sansEcrivain: false, ids: [], erreurs: [{ champ: 'Facturation › Articles', message: motif }],
          propositions: { 'Facturation › Articles': articles, 'Facturation › Client à facturer': 'DIVBANC' } }
      : { fait: true, message: 'Mention en marge enregistrée ; facture 26-000001.', sansEcrivain: false, ids: ['1317103'] },
  })
  const rendu = render(<EcranGenere descripteur={descripteur} />)
  return { pont, ...rendu }
}

async function ouvrir(c: HTMLElement) {
  await waitFor(() => expect([...c.querySelectorAll('tr')].some((tr) => tr.textContent?.includes(ligne.nom))).toBe(true))
  fireEvent.doubleClick([...c.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === ligne.nom)!)
  await waitFor(() => expect(c.textContent).toContain('Fiche lue dans la base du greffe 3801.'))
}

describe('Fiche : ce que l’écrivain propose se pose dans les champs vides', () => {
  it('le refus pose les articles proposes dans le champ, en rouge ; le second Enregistrer envoie ce que l’agent a vu', async () => {
    const { pont, container } = monter()
    await ouvrir(container)
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Valider' } })
    fireEvent.click(bouton(container, 'Enregistrer'))
    await waitFor(() => expect(saisieDe(container, 'Articles')!.value).toBe(articles))
    expect(rouge(container, 'Articles')).toBe(motif)
    expect(saisieDe(container, 'Client à facturer')!.value).toBe('DIVBANC')
    fireEvent.click(bouton(container, 'Enregistrer'))
    await waitFor(() => expect(container.textContent).toContain('facture 26-000001'))
    const gestes = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')
    expect(gestes).toHaveLength(2)
    expect(gestes[0]![6]).toEqual({ 'Décision › Décision': 'Valider' })
    expect(gestes[1]![6]).toEqual({ 'Décision › Décision': 'Valider', 'Facturation › Articles': articles, 'Facturation › Client à facturer': 'DIVBANC' })
  })

  it('jumeau : un champ deja rempli par l’agent garde sa saisie, seul le champ vide recoit la proposition', async () => {
    const { container } = monter()
    await ouvrir(container)
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Valider' } })
    fireEvent.change(saisieDe(container, 'Client à facturer')!, { target: { value: 'MONCLIENT' } })
    fireEvent.click(bouton(container, 'Enregistrer'))
    await waitFor(() => expect(saisieDe(container, 'Articles')!.value).toBe(articles))
    expect(saisieDe(container, 'Client à facturer')!.value).toBe('MONCLIENT')
  })

  // Controle final du plan-502d009e (31/12/2026) : « Vérifier » posait « DI00376542 » dans le champ de l'agent.
  it('un client propose se lit par son nom, et la saisie envoie son abrege', async () => {
    const { pont, container } = monter({ ...mma, sections: mma.sections.map((s) => ({ ...s, champs: s.champs.map((c) => (c.libelle === 'Client à facturer' ? { ...c, type: 'Client' as const } : c)) })) })
    await ouvrir(container)
    expect(saisieDe(container, 'Chercher : Client à facturer')).not.toBeNull()
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Valider' } })
    fireEvent.click(bouton(container, 'Enregistrer'))
    await waitFor(() => expect(container.querySelector('.rig-insc__choisi b')?.textContent).toBe('SOGELEASE FRANCE'))
    expect(container.textContent).not.toContain('DIVBANC')
    fireEvent.click(bouton(container, 'Enregistrer'))
    await waitFor(() => expect(container.textContent).toContain('facture 26-000001'))
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')[1]![6]).toMatchObject({ 'Facturation › Client à facturer': 'DIVBANC' })
  })

  it('un client divers se cherche aussi par son nom', async () => {
    const { container } = monter({ ...mma, sections: mma.sections.map((s) => ({ ...s, champs: s.champs.map((c) => (c.libelle === 'Client à facturer' ? { ...c, type: 'Client' as const } : c)) })) })
    await ouvrir(container)
    fireEvent.change(saisieDe(container, 'Chercher : Client à facturer')!, { target: { value: 'SOGELEASE' } })
    await waitFor(() => expect(container.querySelector('ul[aria-label^="Résultats"] button')?.textContent).toContain('SOGELEASE FRANCE'))
    fireEvent.click(container.querySelector('ul[aria-label^="Résultats"] button')!)
    await waitFor(() => expect(container.querySelector('.rig-insc__choisi b')?.textContent).toBe('SOGELEASE FRANCE'))
  })
})

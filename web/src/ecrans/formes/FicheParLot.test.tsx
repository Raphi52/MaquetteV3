// UNE FICHE PAR LOT (lot 12 du plan-0b5d53ce, 04/12/2026 ; FicheParLot.tsx) : plusieurs mentions en marge cochees, la decision saisie une
// fois, le geste unitaire joue sur CHAQUE ligne (EcranGenere.Geste, un id par appel) ; une ligne refusee passe en rouge avec son message et
// le champ commun qu'elle nomme, sans arreter les autres. Jumeaux : le geste nomme (« Supprimer la diligence ») sur deux lignes, toutes
// deux ecrites ; et le descripteur qui exclut le lot (parLot faux) n'offre pas le choix.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue =>
  ({ libelle, type, options: [], ...partiel })

const mma = (partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue => ({
  code: 'PROC_MMA', titre: 'Mentions en marge', forme: 'Fiche', sujet: 'mentions en marge', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 2,
  etats: [
    { code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' },
    { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
    { code: 'Validee', libelle: 'Validée', icone: 'validee' },
    { code: 'EnAttente', libelle: 'En attente', icone: 'en-attente' },
  ],
  groupes: ['Autres inscriptions'], marches: [], colonnes: [], parametres: [], gestes: ['Nouvelle mention sur l’inscription'], lignes: [],
  sections: [
    { titre: 'Mention en marge', consigne: '', obligatoire: true, champs: [
      champ('Type de mention', 'Texte', { obligatoire: true }), champ('Mention marginale', 'Zone', { obligatoire: true }),
      champ('Date de la mention', 'Date')] },
    { titre: 'Débiteurs et biens', consigne: '', obligatoire: false, champs: [champ('Débiteurs', 'Tableau')] },
    { titre: 'Décision', consigne: '', obligatoire: true, champs: [
      champ('Décision', 'Liste', { obligatoire: true, options: ['Valider', 'Réclamer', 'Refuser', 'Mettre en attente'] }), champ('Code du motif')] },
  ],
  ...partiel,
})

const ligne = (id: string, nom: string, etat = 'AFaire'): LigneEcranVue =>
  ({ nom, precisions: '', groupe: 'Autres inscriptions', etat, faites: [], id })
const lignes = [ligne('7079910', 'MMA sur l’inscription 2024G000001'), ligne('7079911', 'MMA sur l’inscription 2025N000286'),
                ligne('7079912', 'MMA sur l’inscription 2025N000287', 'EnAttente')]
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const annonce = (c: HTMLElement) => c.querySelector('.rig-eg-annonce')?.textContent ?? null
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`:is(input, select, textarea)[aria-label="${libelle}"]`)
const cocher = (c: HTMLElement, nom: string) => fireEvent.click(c.querySelector(`input[aria-label="Cocher ${nom}"]`)!)
// Le lot n'offre un champ qu'une fois lue la fiche d'une ligne cochee qui le laisse modifier (FicheParLot, useModifiables).
async function saisir(c: HTMLElement, libelle: string, valeur: string) {
  await waitFor(() => expect(saisieDe(c, libelle)).not.toBeNull())
  fireEvent.change(saisieDe(c, libelle)!, { target: { value: valeur } })
}
const lu = (libelle: string, valeur: string, modifiable: boolean) => ({ libelle, valeur, modifiable, colonnes: [], lignes: [] })
/** La fiche lue (EcranGenere.Fiche) d'une ligne de <d> : chaque champ modifiable, sauf <nonModifiables> (lus) et <nonLus> (absents). */
const ficheDe = (d: DescripteurEcranVue, { nonModifiables = [] as string[], nonLus = [] as string[] } = {}) =>
  (_c: unknown, _g: unknown, id: unknown) => ({ mode: 'base', message: null, fiche: {
    procedure: d.code, id, nom: `MMA ${String(id)}`, lectureSeule: false, motif: null,
    sections: d.sections.map((s) => ({ titre: s.titre, champs: s.champs.filter((x) => !nonLus.includes(x.libelle))
      .map((x) => lu(x.libelle, '', x.type !== 'Tableau' && !nonModifiables.includes(x.libelle))) })),
  } })

async function parLot(c: HTMLElement) {
  await waitFor(() => expect(bouton(c, 'Par lot')).toBeDefined())
  fireEvent.click(bouton(c, 'Par lot'))
  await waitFor(() => expect(c.querySelector('[data-par-lot="oui"]')).not.toBeNull())
}

describe('Fiche par lot : la meme decision sur plusieurs lignes, une transaction par ligne', () => {
  it('deux mentions refusees d’un coup : une ecrite, l’autre en rouge avec son champ, la decision saisie une fois', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheDe(mma()),
      'EcranGenere.Geste': (_code: unknown, _groupe: unknown, _type: unknown, _nom: unknown, ids: unknown) =>
        (ids as string[])[0] === '7079910'
          ? { fait: true, message: 'Refus de la mention en marge enregistré.', sansEcrivain: false, ids: ['7079910'] }
          : { fait: false, message: 'Le client à facturer n’a pas d’adresse.', sansEcrivain: false, ids: [],
              erreurs: [{ champ: 'Facturation › Client à facturer', message: 'Le client 0011 n’a pas d’adresse.' }] },
    })
    const { container } = render(<EcranGenere descripteur={mma()} />)
    await parLot(container)
    // Les tableaux lus (« Débiteurs ») ne se saisissent pas pour un lot ; une ligne en attente (figee a l'ecran) se coche : la base decide.
    expect(saisieDe(container, 'Débiteurs')).toBeNull()
    expect(container.querySelector<HTMLInputElement>('input[aria-label="Cocher MMA sur l’inscription 2025N000287"]')!.disabled).toBe(false)
    cocher(container, 'MMA sur l’inscription 2024G000001')
    cocher(container, 'MMA sur l’inscription 2025N000286')
    await saisir(container, 'Décision', 'Refuser')
    await saisir(container, 'Code du motif', '9LIB')
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toContain('1 ligne traitée ; 1 ligne refusée, en rouge'))
    // UN appel par ligne, un id chacun, les memes valeurs communes.
    const gestes = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')
    expect(gestes.map((x) => x[5])).toEqual([['7079910'], ['7079911']])
    for (const x of gestes) expect(x[6]).toEqual({ 'Décision › Décision': 'Refuser', 'Décision › Code du motif': '9LIB' })
    // La ligne refusee en rouge, son message dessous ; l'ecrite non.
    const rouges = [...container.querySelectorAll('tr.rig-eg-ligne--erreur')]
    expect(rouges).toHaveLength(1)
    expect(rouges[0]!.textContent).toContain('2025N000286')
    expect(rouges[0]!.nextElementSibling?.querySelector('.rig-eg-ligne__erreur')?.textContent).toBe('Le client 0011 n’a pas d’adresse.')
  })

  it('jumeau : un geste nomme sur deux lignes, toutes deux ecrites, sans champ saisi', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheDe(mma()),
      'EcranGenere.Geste': (_c: unknown, _g: unknown, _t: unknown, _n: unknown, ids: unknown) =>
        ({ fait: true, message: 'Demande créée.', sansEcrivain: false, ids: ids as string[] }),
    })
    const { container } = render(<EcranGenere descripteur={mma()} />)
    await parLot(container)
    cocher(container, 'MMA sur l’inscription 2024G000001')
    cocher(container, 'MMA sur l’inscription 2025N000286')
    fireEvent.click(bouton(container, 'Nouvelle mention sur l’inscription'))
    await waitFor(() => expect(annonce(container)).toBe('« Nouvelle mention sur l’inscription » : 2 lignes traitées.'))
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste').map((x) => [x[4], x[5]]))
      .toEqual([['Nouvelle mention sur l’inscription', ['7079910']], ['Nouvelle mention sur l’inscription', ['7079911']]])
    expect(container.querySelector('tr.rig-eg-ligne--erreur')).toBeNull()
  })

  // Decision du 09/12/2026 avec le chef du plan-0b5d53ce (conv-2427) : les gestes du lot sont dans la barre noire de selection, sous la liste.
  it('les gestes du lot : absents sans ligne cochee ; une cochee, dans la barre noire avec son compte, « Enregistrer le lot » en tete', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Fiche': ficheDe(mma()) })
    const { container } = render(<EcranGenere descripteur={mma()} />)
    await parLot(container)
    expect(container.querySelector('.rig-lm-selection')).toBeNull()
    expect(bouton(container, 'Enregistrer le lot')).toBeUndefined()
    cocher(container, 'MMA sur l’inscription 2024G000001')
    const barre = container.querySelector('[role=toolbar][aria-label="Actions sur la sélection"]')!
    expect(barre.querySelector('.rig-lm-selection__nombre')!.textContent).toBe('1')
    expect([...barre.querySelectorAll('.rig-lm-selection__action')].map((b) => [b.textContent, b.classList.contains('rig-lm-selection__action--fort')]))
      .toEqual([['Enregistrer le lot', true], ['Vérifier le lot', false], ['Nouvelle mention sur l’inscription', false],
                ['Copier', false], ['Exporter', false]])
    fireEvent.click(barre.querySelector('button[aria-label="Vider la sélection"]')!)
    expect(container.querySelector('.rig-lm-selection')).toBeNull()
  })

  it('« Enregistrer le lot » sans rien saisir : rien ne part', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Fiche': ficheDe(mma()) })
    const { container } = render(<EcranGenere descripteur={mma()} />)
    await parLot(container)
    cocher(container, 'MMA sur l’inscription 2024G000001')
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toContain('aucun champ n’est saisi pour le lot, rien n’est envoyé'))
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')).toHaveLength(0)
  })

  // Ce que l'ecrivain PROPOSE pour une ligne (les articles d'une mention validee, EcrivainMentionsEnMarge) : montre sur SA ligne, et renvoye
  // pour elle seule au lot suivant joue avec les memes champs communs -- chaque ligne garde ses articles et leur commentaire.
  const facturee = () => mma({ sections: [...mma().sections,
    { titre: 'Facturation', consigne: '', obligatoire: false, champs: [champ('Client à facturer'), champ('Articles', 'Zone')] }] })
  const proposes: Record<string, string> = {
    '7079910': '26-PNGDMMC · Mention en marge de gage · 9,63 € HT · TVA 20 % · 11,56 € TTC · commentaire : |N° 2024G000001 : Alpha\n21-98 · Certificat · 3,19 € HT',
    '7079911': '26-PNFCMMC · Mention en marge de nantissement · 9,63 € HT · TVA 20 % · 11,56 € TTC · commentaire : |N° 2025N000286 : Beta\n21-98 · Certificat · 3,19 € HT',
  }
  const motif = 'Articles proposés : ceux que le greffe a facturés. Vérifiez-les, puis enregistrez.'
  function monterValidation() {
    return installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheDe(facturee()),
      'EcranGenere.Geste': (_c: unknown, _g: unknown, _t: unknown, _n: unknown, ids: unknown, valeurs: unknown) => {
        const id = (ids as string[])[0]!
        return (valeurs as Record<string, string>)['Facturation › Articles'] === proposes[id]
          ? { fait: true, message: 'Mention en marge enregistrée.', sansEcrivain: false, ids: [id] }
          : { fait: false, message: motif, sansEcrivain: false, ids: [], erreurs: [{ champ: 'Facturation › Articles', message: motif }],
              propositions: { 'Facturation › Articles': proposes[id] } }
      },
    })
  }

  it('validation par lot : les articles proposes s’affichent sur chaque ligne et repartent, chacun avec les siens, au lot suivant', async () => {
    const pont = monterValidation()
    const { container } = render(<EcranGenere descripteur={facturee()} />)
    await parLot(container)
    cocher(container, 'MMA sur l’inscription 2024G000001')
    cocher(container, 'MMA sur l’inscription 2025N000286')
    await saisir(container, 'Décision', 'Valider')
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toContain('2 lignes refusées'))
    // Chaque ligne montre SES articles ; le champ commun n'est pas rouge : il n'y a rien a y taper.
    const messages = [...container.querySelectorAll('.rig-eg-ligne__erreur')].map((e) => e.textContent ?? '')
    expect(messages).toHaveLength(2)
    expect(messages[0]).toContain('26-PNGDMMC · Mention en marge de gage')
    expect(messages[0]).toContain('|N° 2024G000001 : Alpha')
    expect(messages[1]).toContain('26-PNFCMMC · Mention en marge de nantissement')
    expect(saisieDe(container, 'Articles')!.getAttribute('aria-invalid')).not.toBe('true')
    // Le lot rejoue tel quel : chaque ligne part avec ses articles, les deux sont ecrites.
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toBe('« Enregistrer le lot » : 2 lignes traitées.'))
    const seconds = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste').slice(2)
    expect(seconds.map((x) => [x[5], (x[6] as Record<string, string>)['Facturation › Articles']]))
      .toEqual([[['7079910'], proposes['7079910']], [['7079911'], proposes['7079911']]])
    for (const x of seconds) expect((x[6] as Record<string, string>)['Décision › Décision']).toBe('Valider')
  })

  it('jumeau : un champ commun change entre deux envois, les articles proposes ne repartent pas', async () => {
    const pont = monterValidation()
    const { container } = render(<EcranGenere descripteur={facturee()} />)
    await parLot(container)
    cocher(container, 'MMA sur l’inscription 2024G000001')
    await saisir(container, 'Décision', 'Valider')
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toContain('1 ligne refusée'))
    // L'agent passe au refus : des articles proposes pour une validation ne se facturent pas a un refus.
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Refuser' } })
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')).toHaveLength(2))
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')[1]![6]).toEqual({ 'Décision › Décision': 'Refuser' })
  })

  // Le lot ne fait saisir que ce que la FICHE des lignes cochees laisse modifier (ChampFicheVue.modifiable, comme la fiche d'un seul
  // objet) : « Créance ou endettement » est lu, « Frais postaux » n'est pas lu (controle final du lot 12, 04/12/2026, capture lot12r-c04).
  const avecCreance = () => mma({ sections: [...mma().sections,
    { titre: 'Créance et facturation', consigne: '', obligatoire: false, champs: [
      champ('Créance ou endettement'), champ('Facturation', 'Tableau'), champ('Frais postaux', 'Montant')] }] })

  it('les champs que la fiche ne laisse pas modifier ne se saisissent pas par lot, et ne partent pas', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheDe(avecCreance(), { nonModifiables: ['Créance ou endettement'], nonLus: ['Frais postaux'] }),
      'EcranGenere.Geste': (_c: unknown, _g: unknown, _t: unknown, _n: unknown, ids: unknown) =>
        ({ fait: true, message: 'Refus enregistré.', sansEcrivain: false, ids: ids as string[] }),
    })
    const { container } = render(<EcranGenere descripteur={avecCreance()} />)
    await parLot(container)
    cocher(container, 'MMA sur l’inscription 2024G000001')
    cocher(container, 'MMA sur l’inscription 2025N000286')
    await waitFor(() => expect(saisieDe(container, 'Code du motif')).not.toBeNull())
    // Lu dans la fiche, non modifiable : ni « Créance ou endettement », ni « Frais postaux » (que la fiche ne lit pas) ne se saisissent.
    expect(saisieDe(container, 'Créance ou endettement')).toBeNull()
    expect(saisieDe(container, 'Frais postaux')).toBeNull()
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Fiche').map((x) => x[3])).toEqual(['7079910', '7079911'])
    await saisir(container, 'Décision', 'Refuser')
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toBe('« Enregistrer le lot » : 2 lignes traitées.'))
    for (const x of pont.appels.mock.calls.filter((c) => c[0] === 'EcranGenere.Geste')) expect(x[6]).toEqual({ 'Décision › Décision': 'Refuser' })
  })

  it('jumeau : un champ que la fiche laisse modifier se saisit par lot et part', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheDe(avecCreance(), { nonLus: ['Frais postaux'] }),
      'EcranGenere.Geste': (_c: unknown, _g: unknown, _t: unknown, _n: unknown, ids: unknown) =>
        ({ fait: true, message: 'Enregistré.', sansEcrivain: false, ids: ids as string[] }),
    })
    const { container } = render(<EcranGenere descripteur={avecCreance()} />)
    await parLot(container)
    cocher(container, 'MMA sur l’inscription 2024G000001')
    await waitFor(() => expect(saisieDe(container, 'Créance ou endettement')).not.toBeNull())
    expect(saisieDe(container, 'Frais postaux')).toBeNull()
    await saisir(container, 'Créance ou endettement', '1 000,00 EUR')
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toBe('« Enregistrer le lot » : 1 ligne traitée.'))
    expect(pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Geste')![6]).toEqual({ 'Créance et facturation › Créance ou endettement': '1 000,00 EUR' })
  })

  it('un descripteur qui exclut le lot n’offre pas le choix', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base() })
    const { container } = render(<EcranGenere descripteur={mma({ parLot: false })} />)
    await waitFor(() => expect(container.textContent).toContain('2024G000001'))
    expect([...container.querySelectorAll('button')].some((b) => b.textContent === 'Par lot')).toBe(false)
  })
})

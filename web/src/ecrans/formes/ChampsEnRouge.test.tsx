// LES CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : ce que l'agent doit corriger se montre SUR le champ, la section ou la
// ligne, en rouge avec son message -- jamais une seule phrase en bas d'ecran. Avant l'envoi, les controles que RIG v2 fait dans le champ
// (exige vide, date, montant, SIREN et sa cle, numero de gestion) bloquent le geste ; apres, ceux de l'ecrivain (ResultatGeste.Erreurs).
// « Vérifier » joue les controles sans rien ecrire (EcranGenere.Verifier). Chaque refus a son jumeau accepte. Le faux pont joue le C#.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import {
  DATE_INVALIDE, MONTANT_INVALIDE, NUMERO_INVALIDE, SIREN_INVALIDE, controleChamp, formatFaux, sirenValide,
} from './commun'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue =>
  ({ libelle, type, options: [], ...partiel })

function descripteur(partiel: Partial<DescripteurEcranVue>): DescripteurEcranVue {
  return {
    code: 'ECRAN_TEST', titre: 'Ecran test', forme: 'Fiche', sujet: 'demandes', recherche: 'Rechercher…', criteres: [], valider: 'Valider',
    rang: 1, etats: [
      { code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' },
      { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
      { code: 'Validee', libelle: 'Validée', icone: 'validee' },
    ],
    groupes: ['Autres'], marches: [], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
    ...partiel,
  }
}
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const annonce = (c: HTMLElement) => c.querySelector('.rig-eg-annonce')?.textContent ?? null
/** Le controle du champ (pas sa section, qui peut porter le meme libelle : « Décision »). */
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`:is(input, select, textarea)[aria-label="${libelle}"]`)
/** Le message rouge sous le champ (aria-describedby), ou null s'il n'est pas en rouge. */
function rouge(c: HTMLElement, libelle: string): string | null {
  const saisie = saisieDe(c, libelle)
  if (saisie?.getAttribute('aria-invalid') !== 'true') return null
  return c.querySelector(`#${CSS.escape(saisie.getAttribute('aria-describedby')!)}`)?.textContent ?? ''
}
const appelsA = (pont: ReturnType<typeof installerFauxPont>, nom: string) => pont.appels.mock.calls.filter((x) => x[0] === nom)

// ------------------------------------------------------------------ Une Fiche comme « Mentions en marge » (PROC_MMA)
describe('Fiche : les champs exiges, en rouge avant l’envoi, et les refus de l’écrivain champ par champ', () => {
  const mma = descripteur({
    groupes: ['Autres inscriptions'],
    sections: [
      { titre: 'Mention en marge', consigne: '', obligatoire: true, champs: [
        champ('Type de mention', 'Texte', { obligatoire: true }), champ('Mention marginale', 'Zone', { obligatoire: true }),
        champ('Date de la mention', 'Date')] },
      { titre: 'Décision', consigne: '', obligatoire: true, champs: [champ('Décision', 'Liste', { obligatoire: true, options: ['Valider', 'Réclamer'] })] },
    ],
  })
  const ligne: LigneEcranVue = { nom: 'MMA sur l’inscription 2026-13701', precisions: '', groupe: 'Autres inscriptions', etat: 'AFaire', faites: [], id: '1317103' }
  const fiche = () => ({
    mode: 'base', message: null,
    fiche: {
      procedure: 'ECRAN_TEST', id: '1317103', nom: ligne.nom, lectureSeule: false, motif: null,
      sections: [
        { titre: 'Mention en marge', champs: [
          { libelle: 'Type de mention', valeur: '', modifiable: true, colonnes: [], lignes: [] },
          { libelle: 'Mention marginale', valeur: '', modifiable: true, colonnes: [], lignes: [] },
          { libelle: 'Date de la mention', valeur: '', modifiable: true, colonnes: [], lignes: [] }] },
        { titre: 'Décision', champs: [{ libelle: 'Décision', valeur: '', modifiable: true, colonnes: [], lignes: [] }] },
      ],
    },
  })
  async function ouvrir(reponses: Record<string, (...args: unknown[]) => unknown> = {}) {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '9201', lignes: [ligne], exemples: [] }),
      'EcranGenere.Fiche': fiche,
      ...reponses,
    })
    const { container } = render(<EcranGenere descripteur={mma} />)
    await waitFor(() => expect(container.querySelector('.rig-lm-identite__nom')).not.toBeNull())
    fireEvent.doubleClick([...container.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom'))!)
    await waitFor(() => expect(container.textContent).toContain('Fiche lue dans la base du greffe 9201.'))
    return { container, pont }
  }
  const saisir = (c: HTMLElement, libelle: string, valeur: string) => fireEvent.change(saisieDe(c, libelle)!, { target: { value: valeur } })

  it('Enregistrer sans mention : chaque champ exige vide est rouge avec son message, l’agent est sur le premier, rien ne part', async () => {
    const { container, pont } = await ouvrir()
    fireEvent.click(bouton(container, 'Enregistrer'))
    expect(rouge(container, 'Type de mention')).toBe('« Type de mention » est obligatoire.')
    expect(rouge(container, 'Mention marginale')).toBe('« Mention marginale » est obligatoire.')
    expect(rouge(container, 'Décision')).toBe('« Décision » est obligatoire.')
    expect(rouge(container, 'Date de la mention')).toBeNull()   // facultative : jamais rouge vide
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Type de mention')
    expect(annonce(container)).toBe('Refus 3 erreurs à corriger, en rouge : rien n’est envoyé.')
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(0)
    // Corriger un champ retire SON rouge, pas celui des autres.
    saisir(container, 'Type de mention', 'ADR')
    expect(rouge(container, 'Type de mention')).toBeNull()
    expect(rouge(container, 'Mention marginale')).toBe('« Mention marginale » est obligatoire.')
  })

  it('jumeau : tout est rempli, le geste part avec les champs changés', async () => {
    const { container, pont } = await ouvrir({ 'EcranGenere.Geste': () => ({ fait: true, message: 'Mention enregistrée.', sansEcrivain: false, ids: ['1317103'] }) })
    saisir(container, 'Type de mention', 'ADR')
    saisir(container, 'Mention marginale', 'Transfert du siège')
    saisir(container, 'Décision', 'Valider')
    fireEvent.click(bouton(container, 'Enregistrer'))
    await waitFor(() => expect(annonce(container)).toBe('Mention enregistrée.'))
    expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'ECRAN_TEST', 'Autres inscriptions', 'Enregistrer', null, ['1317103'],
      { 'Mention en marge › Type de mention': 'ADR', 'Mention en marge › Mention marginale': 'Transfert du siège', 'Décision › Décision': 'Valider' })
    expect(container.querySelector('[aria-invalid="true"]')).toBeNull()
  })

  it('l’écrivain refuse un champ (type absent de TYPE_MMA) : CE champ est rouge avec le message de RIG v2, la saisie reste', async () => {
    const motif = '« Type de mention » : ZZZ n\'est pas un type de mention de la base du greffe (TYPE_MMA).'
    const { container } = await ouvrir({
      'EcranGenere.Geste': () => ({ fait: false, message: motif, sansEcrivain: false, ids: [], erreurs: [{ champ: 'Mention en marge › Type de mention', message: motif }] }),
    })
    saisir(container, 'Type de mention', 'ZZZ')
    saisir(container, 'Mention marginale', 'Mention inconnue')
    saisir(container, 'Décision', 'Valider')
    fireEvent.click(bouton(container, 'Enregistrer'))
    await waitFor(() => expect(rouge(container, 'Type de mention')).toBe(motif))
    expect(rouge(container, 'Mention marginale')).toBeNull()
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Type de mention')
    expect(saisieDe(container, 'Type de mention')!.value).toBe('ZZZ')
    // Le message est SOUS le champ, pas recopie dans le bandeau : celui-ci compte et nomme le champ (lot 54, capture a11 du 12/12/2026).
    expect(annonce(container)).toBe('Refus 1 erreur à corriger, en rouge : Type de mention. Rien n’est enregistré.')
  })

  it('« Vérifier » : les mêmes contrôles avant l’envoi, rien ne part', async () => {
    const { container, pont } = await ouvrir()
    fireEvent.click(bouton(container, 'Vérifier'))
    expect(rouge(container, 'Mention marginale')).toBe('« Mention marginale » est obligatoire.')
    expect(annonce(container)).toBe('Refus Vérification : 3 erreurs à corriger, en rouge : rien n’est envoyé.')
    expect(appelsA(pont, 'EcranGenere.Verifier')).toHaveLength(0)
  })

  it('« Vérifier » va à l’écrivain sans rien écrire : ses erreurs en rouge, ou « les contrôles passent » ; jamais relu, la saisie reste', async () => {
    const motif = '« Type de mention » : ZZZ n\'est pas un type de mention de la base du greffe (TYPE_MMA).'
    let refuse = true
    const { container, pont } = await ouvrir({
      'EcranGenere.Verifier': () => refuse
        ? { fait: false, message: motif, sansEcrivain: false, ids: [], erreurs: [{ champ: 'Mention en marge › Type de mention', message: motif }] }
        : { fait: false, message: 'Vérification : les contrôles de RIG v2 passent, rien n\'est écrit.', sansEcrivain: false, ids: [], controlesPasses: true },
    })
    saisir(container, 'Type de mention', 'ZZZ')
    saisir(container, 'Mention marginale', 'Mention inconnue')
    saisir(container, 'Décision', 'Valider')
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(rouge(container, 'Type de mention')).toBe(motif))
    expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Verifier', 'ECRAN_TEST', 'Autres inscriptions', 'Enregistrer', null, ['1317103'],
      { 'Mention en marge › Type de mention': 'ZZZ', 'Mention en marge › Mention marginale': 'Mention inconnue', 'Décision › Décision': 'Valider' })
    // Jumeau : les controles passent -- un compte rendu sans badge « Refus », plus aucun rouge, ni geste ecrit ni relecture.
    refuse = false
    saisir(container, 'Type de mention', 'ADR')
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(annonce(container)).toBe('Vérification : les contrôles de RIG v2 passent, rien n\'est écrit.'))
    expect(container.querySelector('.rig-eg-annonce')!.getAttribute('role')).toBe('status')
    expect(container.querySelector('[aria-invalid="true"]')).toBeNull()
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(0)
    expect(appelsA(pont, 'EcranGenere.Lignes')).toHaveLength(1)
    expect(saisieDe(container, 'Type de mention')!.value).toBe('ADR')
  })
})

// ------------------------------------------------------------------ Les formats, avant l'envoi (Saisie)
describe('Saisie : les formats faux en rouge avant l’envoi (SIREN et sa clé, numéro de gestion, montant)', () => {
  const saisie = descripteur({
    forme: 'Saisie', valider: 'Créer',
    marches: [{ titre: 'Société', consigne: '', obligatoire: true, champs: [
      champ('SIREN'), champ('Numéro de gestion'), champ('Montant du capital', 'Montant'), champ('Désignation', 'Texte', { obligatoire: true })] }],
  })
  const base = { mode: 'base', message: null, greffe: '9201', lignes: [], exemples: [] }
  it('un SIREN sans sa clé, un numéro de gestion et un montant illisibles : chacun rouge avec le message de RIG v2 ; jumeau : il part', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Geste': () => ({ fait: true, message: 'Créé.', sansEcrivain: false, ids: ['1'] }) })
    const { container } = render(<EcranGenere descripteur={saisie} />)
    await waitFor(() => expect(container.querySelector('.rig-eg-note')).not.toBeNull())
    const saisir = (libelle: string, valeur: string) => fireEvent.change(saisieDe(container, libelle)!, { target: { value: valeur } })
    saisir('SIREN', '732 829 321')
    saisir('Numéro de gestion', 'B2026')
    saisir('Montant du capital', '12,345')
    fireEvent.click(bouton(container, 'Créer'))
    expect(rouge(container, 'SIREN')).toBe(SIREN_INVALIDE)
    expect(rouge(container, 'Numéro de gestion')).toBe(NUMERO_INVALIDE)
    expect(rouge(container, 'Montant du capital')).toBe(MONTANT_INVALIDE)
    expect(rouge(container, 'Désignation')).toBe('« Désignation » est obligatoire.')
    expect(document.activeElement?.getAttribute('aria-label')).toBe('SIREN')
    expect(container.querySelector('.rig-frise__pas--erreur')).not.toBeNull()
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(0)
    saisir('SIREN', '732 829 320')
    saisir('Numéro de gestion', '2026B00701')
    saisir('Montant du capital', '12 000,50 €')
    saisir('Désignation', 'Alpha SARL')
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(1))
    expect(container.querySelector('[aria-invalid="true"]')).toBeNull()
  })

  it('les règles de RIG v2, champ par champ (chaque refus a son jumeau)', () => {
    expect(formatFaux(champ('Date de la mention', 'Date'), '2026-02-30')).toBe(DATE_INVALIDE)
    expect(formatFaux(champ('Date de la mention', 'Date'), '2026-02-28')).toBeNull()
    expect(formatFaux(champ('Période', 'Periode'), '2026-01-01|2026-13-01')).toBe(DATE_INVALIDE)
    expect(formatFaux(champ('Période', 'Periode'), '2026-01-01|')).toBeNull()
    expect(sirenValide('732829320')).toBe(true)
    expect(sirenValide('732829321')).toBe(false)
    expect(formatFaux(champ('N° de Siren'), '73282932A')).toBe(SIREN_INVALIDE)          // RegEx.Siren : chiffres seuls
    expect(formatFaux(champ('SIREN du dirigeant'), '732829320')).toBeNull()
    expect(formatFaux(champ('Numéro de gestion ou SIREN'), 'n’importe quoi')).toBeNull()  // deux formats possibles : pas controle
    expect(formatFaux(champ('Numéro de gestion RCS'), '2026B007011')).toBe(NUMERO_INVALIDE)
    expect(formatFaux(champ('Numéro de gestion RCS'), '2026B00701')).toBeNull()
    expect(formatFaux(champ('Montant TTC', 'Montant'), '-180.5')).toBeNull()
    expect(formatFaux(champ('Montant TTC', 'Montant'), '1.2.3')).toBe(MONTANT_INVALIDE)
    expect(controleChamp(champ('Motif', 'Zone', { obligatoire: true }), '  ')).toBe('« Motif » est obligatoire.')
    expect(controleChamp(champ('Motif', 'Zone'), '  ')).toBeNull()
    // Une valeur LUE dans la base (pas saisie) ne se controle pas en format : elle ne bloque pas l'enregistrement des autres champs.
    expect(controleChamp(champ('SIREN'), '123', false)).toBeNull()
  })
})

// ------------------------------------------------------------------ Une File comme « Signature électronique » (PROC_SIGNJUD)
describe('File : une ligne en erreur est rouge, avec son message', () => {
  const file = descripteur({
    forme: 'File', groupes: ['Pour le juge'], gestes: ['Envoyer au juge'], valider: 'Envoyer au juge',
    sections: [{ titre: 'Contrôle de la décision', consigne: 'Juge, greffier.', obligatoire: true, champs: [champ('Juge')] }],
  })
  const sansJuge: LigneEcranVue = { nom: 'REDA B', precisions: 'Rôle 2026RM20802 · pas de juge', groupe: 'Pour le juge', etat: 'AFaire', faites: [], id: '2000802',
    erreur: 'Pas de juge ; Pas de greffier' }
  const sansMail: LigneEcranVue = { nom: 'SIGN B', precisions: 'Rôle 2026SJ20302', groupe: 'Pour le juge', etat: 'AFaire', faites: [], id: '2000302' }
  const base = (lignes: LigneEcranVue[]) => ({ mode: 'base', message: null, greffe: '9201', lignes, exemples: [] })
  const rangee = (c: HTMLElement, nom: string) => [...c.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === nom)!

  it('lue en erreur (« Pas de juge ») : rouge, son message dessous, elle ne se coche pas ; jumeau : la ligne sans erreur se coche', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base([sansJuge, sansMail]) })
    const { container } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(container.querySelector('.rig-lm-identite__nom')).not.toBeNull())
    const rouge = rangee(container, 'REDA B')
    expect(rouge.classList.contains('rig-eg-ligne--erreur')).toBe(true)
    expect(rouge.nextElementSibling?.querySelector('.rig-eg-ligne__erreur')?.textContent).toBe('Pas de juge ; Pas de greffier')
    expect((rouge.querySelector('input[type="checkbox"]') as HTMLInputElement).disabled).toBe(true)
    const saine = rangee(container, 'SIGN B')
    expect(saine.classList.contains('rig-eg-ligne--erreur')).toBe(false)
    expect((saine.querySelector('input[type="checkbox"]') as HTMLInputElement).disabled).toBe(false)
  })

  it('un geste refusé met en rouge la ligne que l’écrivain refuse, avec son message, et y amène l’agent', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base([sansMail]),
      'EcranGenere.Geste': () => ({ fait: false, message: 'Rôle 2026SJ20302 : Pas de mail pour le juge', sansEcrivain: false, ids: [],
        erreurs: [{ champ: '', message: 'Pas de mail pour le juge', id: '2000302' }] }),
    })
    const { container } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(container.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
    expect(rangee(container, 'SIGN B').classList.contains('rig-eg-ligne--erreur')).toBe(false)
    fireEvent.click(container.querySelector('tbody input[type="checkbox"]')!)
    fireEvent.click(bouton(container, 'Envoyer au juge'))
    await waitFor(() => expect(rangee(container, 'SIGN B').classList.contains('rig-eg-ligne--erreur')).toBe(true))
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(1)
    expect(rangee(container, 'SIGN B').nextElementSibling?.textContent).toBe('Pas de mail pour le juge')
    expect(document.activeElement).toBe(rangee(container, 'SIGN B'))
    // Jumeau du bandeau des champs : un refus sur une LIGNE garde son message entier dans le bandeau (lot 54).
    expect(annonce(container)).toBe('Refus Rôle 2026SJ20302 : Pas de mail pour le juge')
  })
})

// ------------------------------------------------------------------ Les couleurs : le theme, jamais en dur
it('le rouge des champs, sections et lignes vient de la variable du thème (--rig-erreur), aucune couleur en dur', () => {
  const css = readFileSync(join(__dirname, '../../../../wwwroot/rig-ecrans-generes.css'), 'utf-8')
  const bloc = css.slice(css.indexOf('LES CHAMPS EN ROUGE'))
  expect(bloc).toContain('var(--rig-erreur)')
  for (const classe of ['.rig-saisie-champ--erreur', '.rig-saisie-champ__erreur', '.rig-eg-section--erreur', 'tr.rig-eg-ligne--erreur', '.rig-frise__pas--erreur'])
    expect(bloc).toContain(classe)
  expect(bloc).not.toMatch(/#[0-9a-fA-F]{3,8}\b|rgba?\(/)
  // Chaque theme definit la variable (rig-charte.css) : sombre, clair, et les autres.
  expect((readFileSync(join(__dirname, '../../../../wwwroot/rig-charte.css'), 'utf-8').match(/--rig-erreur:/g) ?? []).length).toBeGreaterThanOrEqual(5)
})

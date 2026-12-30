// LA FICHE EN MOSAÏQUE (« La coulée nette », plan-3f307c79 lot 2) : FicheSommaire.tsx, monte par FormeFiche.tsx et FormeConsultation.tsx.
// Ce qui est prouve : le passeport porte l'objet ouvert (procedure, nom, precisions, etat, source), ses sections numerotees avec leurs
// champs requis ou leurs lignes lues, et le bilan ; TOUTES les sections se voient, en blocs teintes ; un clic a gauche ou Ctrl+chiffre
// mene au bloc et le surligne ; un refus mene au premier champ en rouge ; « Autres étapes » ferme cache ses blocs ; une frappe ne redessine
// que son bloc ; « ← Résultats » revient a la liste. Le partage « À saisir / À lire » d'une section : SaisirLire.test.tsx.
// jsdom ne mesure rien : ou defile le cadre se lit sur les appels a scrollTo.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { useState } from 'react'
import { act, cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue, MarcheEcranVue } from '../../plan/types'
import { FicheSommaire } from './FicheSommaire'
import type { FicheVue } from './commun'
import { EcranVisible } from '../../plan/visibilite'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { petitsTextesDe } from '../../test/textes'
import { horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../../test/feuille'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type = 'Texte', obligatoire = false) => ({ libelle, type, options: [], ...(obligatoire ? { obligatoire } : {}) })
const instance = {
  code: 'PROC_MJUD', titre: 'Modifier une instance', forme: 'Fiche', sujet: 'instances judiciaires', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 2,
  etats: [{ code: 'AFaire', libelle: 'À modifier', icone: 'a-faire' }],
  groupes: ['Ordonnances présidentielles'], marches: [], parametres: [], gestes: [], lignes: [], colonnes: [],
  sections: [
    { titre: 'Instance', consigne: 'La saisine du tribunal ne dépasse pas l’enrôlement.', obligatoire: false,
      champs: [champ('Numéro de rôle'), champ('Date de l’acte', 'Date', true), champ('Saisine tribunal', 'Date', true)] },
    { titre: 'Parties', consigne: 'Demandeurs et défendeurs, chacun dans sa liste.', obligatoire: false,
      champs: [champ('Demandeurs', 'Tableau'), champ('Défendeurs', 'Tableau')] },
    { titre: 'Note sur l’instance', consigne: 'Une note à la fois.', obligatoire: false, champs: [champ('Texte de la note', 'Zone')] },
  ],
} as unknown as DescripteurEcranVue

const ligne: LigneEcranVue = { nom: 'DURAND c/ MARTIN', precisions: 'Rôle 2026OP01716', groupe: 'Ordonnances présidentielles', etat: 'AFaire', faites: [], id: '1716' }
const lu = (libelle: string, valeur: string, modifiable = true) => ({ libelle, valeur, modifiable, colonnes: [], lignes: [] })
const liste = (libelle: string, lignes: string[][]) => ({ libelle, valeur: '', modifiable: false, colonnes: ['Désignation'], lignes })

/** sectionsUtiles : celles que la fiche lue dit utiles au metier de l'objet (FicheEcran.SectionsUtiles) ; absent, toutes. */
const installerPont = (geste?: () => unknown, sectionsUtiles?: string[]) => installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] }),
    'EcranGenere.Fiche': () => ({
      mode: 'base', message: null,
      fiche: { procedure: 'PROC_MJUD', id: '1716', nom: ligne.nom, lectureSeule: false, motif: null, ...(sectionsUtiles ? { sectionsUtiles } : {}), sections: [
        { titre: 'Instance', champs: [lu('Numéro de rôle', '2026OP01716', false), lu('Date de l’acte', '2026-10-06'), lu('Saisine tribunal', '2026-10-06')] },
        { titre: 'Parties', champs: [liste('Demandeurs', [['ME DURAND']]), liste('Défendeurs', [['MR MARTIN'], ['MME MARTIN']])] },
        { titre: 'Note sur l’instance', champs: [lu('Texte de la note', '')] },
      ] },
    }),
    ...(geste ? { 'EcranGenere.Geste': geste } : {}),
})

/** Ouvre la fiche de la ligne dans l'ecran rendu dans c. */
async function ouvrirFiche(c: HTMLElement) {
  await waitFor(() => expect(c.querySelector('.rig-lm-identite__nom')).not.toBeNull())
  fireEvent.doubleClick([...c.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom'))!)
  await waitFor(() => expect(c.textContent).toContain('Fiche lue dans la base du greffe 3801.'))
}

async function ouvrir(geste?: () => unknown, sectionsUtiles?: string[]) {
  const pont = installerPont(geste, sectionsUtiles)
  const c = render(<EcranGenere descripteur={instance} />).container
  await ouvrirFiche(c)
  return { c, pont }
}

const passeport = (c: HTMLElement) => c.querySelector<HTMLElement>('aside.rig-eg-passeport')!
const libelle = (b: HTMLElement) => b.querySelector('.rig-frise__libelle')!.textContent
const entrees = (c: HTMLElement) => [...passeport(c).querySelectorAll<HTMLButtonElement>('.rig-frise__bouton')]
const entree = (c: HTMLElement, titre: string) => entrees(c).find((b) => libelle(b) === titre)!
const enErreur = (c: HTMLElement, titre: string) => entree(c, titre).closest('li')!.classList.contains('rig-frise__pas--erreur')
const section = (c: HTMLElement, titre: string) => c.querySelector<HTMLElement>(`section.rig-bloc[aria-label="${titre}"]`)!
const titres = (blocs: Iterable<Element>) => [...blocs].map((s) => s.getAttribute('aria-label'))
/** Les blocs que la fiche montre : tous, sauf ceux de « Autres étapes » tant que le pli est ferme. */
const montrees = (c: HTMLElement) => titres([...c.querySelectorAll('section.rig-bloc')].filter((s) => !s.closest('[hidden]')))
/** Le bloc surligne : lui seul, et la meme entree a gauche. */
const surligne = (c: HTMLElement) => {
  const actifs = titres(c.querySelectorAll('.rig-bloc--actif'))
  expect(entrees(c).filter((b) => b.getAttribute('aria-current') === 'step').map(libelle)).toEqual(actifs)
  return actifs
}
const defilement = (c: HTMLElement) => {
  const defiler = vi.fn()
  c.querySelector<HTMLElement>('.rig-parcours__defile')!.scrollTo = defiler as unknown as HTMLElement['scrollTo']
  return defiler
}
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!

it('la fiche ouverte : le passeport et les sections sont deux panneaux côte à côte, comme Commandes web', async () => {
  const { c } = await ouvrir()
  const fiche = c.querySelector('.rig-parcours__defile')!
  // Deux zones sous la racine, chacune son panneau (web/README.md, « Habit des écrans ») ; rien d'autre n'y tombe sur la peinture.
  expect([...c.querySelectorAll('.rig-eg > *')].map((e) => [e.tagName, e.classList.contains('rig-panneau')]))
    .toEqual([['ASIDE', true], ['SECTION', true]])
  expect(passeport(c).parentElement).toBe(c.querySelector('.rig-eg'))
  expect(fiche.closest('.rig-panneau')).toBe(c.querySelector('.rig-eg > .rig-lm'))
  expect(fiche.querySelector('.rig-panneau')).toBeNull()
  expect(passeport(c).querySelector('.rig-panneau')).toBeNull()
  expect(c.querySelector('.rig-eg > .rig-lm .rig-eg-principaux')).not.toBeNull()
  expect(horsDuPanneau(passeport(c), lireRegles(lireDepot('wwwroot/rig-ecrans-generes.css')), jetonsDuPanneauCss())).toEqual([])
  expect(fiche.querySelector('.rig-eg-saisir input')).not.toBeNull()
  expect(fiche.querySelector('.rig-eg-lire .rig-eg-lu__valeur')).not.toBeNull()
  const regles = lireRegles(lireDepot('wwwroot/rig-ecrans-generes.css'))
  expect(horsDuPanneau(fiche, regles, jetonsDuPanneauCss())).toEqual([])
})

describe('Fiche : passeport et toutes les sections en blocs', () => {
  it('le passeport porte l’objet ouvert, ses sections numerotees (requis, lignes lues), son etat, sa source et le bilan', async () => {
    const { c } = await ouvrir()
    const p = passeport(c)
    expect(p.querySelector('.rig-eg-passeport__procedure')!.textContent).toBe('Modifier une instance')
    expect(p.querySelector('.rig-eg-passeport__nom')!.textContent).toBe('DURAND c/ MARTIN')
    expect(p.querySelector('.rig-eg-passeport__precisions')!.textContent).toBe('Rôle 2026OP01716')
    expect(entrees(c).map((b) => [b.querySelector('.rig-frise__pastille')!.textContent, libelle(b)]))
      .toEqual([['1', 'Instance'], ['2', 'Parties'], ['3', 'Note sur l’instance']])
    expect(entree(c, 'Instance').querySelector('.rig-parcours__dit')!.textContent).toBe('2 requis')
    expect(entree(c, 'Parties').querySelector('.rig-parcours__dit')!.textContent).toBe('3')
    expect(entree(c, 'Note sur l’instance').querySelector('.rig-parcours__dit')).toBeNull()
    const pied = p.querySelector('.rig-eg-passeport__pied')!
    expect(pied.querySelector('.rig-lm-etat')!.textContent).toBe('À modifier')
    expect(pied.textContent).toContain('Fiche lue dans la base du greffe 3801.')
    expect(pied.querySelector('.rig-eg-passeport__bilan')!.textContent).toBe('3 sections · 2 champs requis')
    // L'ancien en-tete de liste a quitte la fiche : l'objet ouvert n'est ecrit qu'une fois.
    expect(c.querySelector('.rig-lm-titre')).toBeNull()
  })

  it('toutes les sections sont montrees, en blocs a la teinte de leur entree ; la premiere est surlignee', async () => {
    const { c } = await ouvrir()
    expect(montrees(c)).toEqual(['Instance', 'Parties', 'Note sur l’instance'])
    expect(surligne(c)).toEqual(['Instance'])
    for (const [titre, teinte] of [['Instance', 'bleu'], ['Parties', 'violet'], ['Note sur l’instance', 'orange']] as const) {
      expect(section(c, titre).classList).toContain(`rig-lm-t-${teinte}`)
      expect(entree(c, titre).closest('li')!.classList).toContain(`rig-lm-t-${teinte}`)
    }
    expect(section(c, 'Parties').querySelector('.rig-bloc__compte')!.textContent).toBe('3 lignes')
    expect(section(c, 'Instance').querySelector('.rig-eg-zone--saisir')).not.toBeNull()
    expect(section(c, 'Instance').querySelector('.rig-eg-zone--lire')).not.toBeNull()
  })

  it('un clic a gauche mene au bloc et le surligne ; Ctrl+chiffre de meme, au rang ecrit', async () => {
    const { c } = await ouvrir()
    const defiler = defilement(c)
    fireEvent.click(entree(c, 'Parties'))
    expect(surligne(c)).toEqual(['Parties'])
    expect(defiler).toHaveBeenCalledTimes(1)
    fireEvent.keyDown(window, { key: '3', ctrlKey: true })
    expect(surligne(c)).toEqual(['Note sur l’instance'])
    expect(defiler).toHaveBeenCalledTimes(2)
    fireEvent.keyDown(window, { key: '1', ctrlKey: true })
    expect(surligne(c)).toEqual(['Instance'])
    // Un rang sans section ne change rien.
    fireEvent.keyDown(window, { key: '7', ctrlKey: true })
    expect(surligne(c)).toEqual(['Instance'])
    expect(montrees(c)).toHaveLength(3)
  })

  it('le curseur dans un champ surligne son bloc', async () => {
    const { c } = await ouvrir()
    fireEvent.focus(c.querySelector('textarea[aria-label="Texte de la note"]')!)
    expect(surligne(c)).toEqual(['Note sur l’instance'])
  })

  it('un refus mene a la section qui porte le champ en rouge, et le curseur y est', async () => {
    const motif = '« Texte de la note » : 100 caractères au plus.'
    const { c } = await ouvrir(() => ({ fait: false, message: motif, sansEcrivain: false, ids: [],
      erreurs: [{ champ: 'Note sur l’instance › Texte de la note', message: motif }] }))
    fireEvent.change(c.querySelector('textarea[aria-label="Texte de la note"]')!, { target: { value: 'x'.repeat(120) } })
    expect(surligne(c)).toEqual(['Instance'])
    fireEvent.click(bouton(c, 'Enregistrer'))
    await waitFor(() => expect(surligne(c)).toEqual(['Note sur l’instance']))
    expect(enErreur(c, 'Note sur l’instance')).toBe(true)
    expect(section(c, 'Note sur l’instance').classList).toContain('rig-bloc--erreur')
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Texte de la note')
  })

  // Relecture du 11/12/2026 (run judge-implemente-3-saisir-lire-toutes-mxj6q9dg, objection majeure) : deux sections en rouge, l'agent
  // corrige la premiere -- a la premiere frappe, la fiche passait sur l'autre et le champ en cours disparaissait.
  const deuxRouges = () => ({ fait: false, message: 'Refusé par RIG v2.', sansEcrivain: false, ids: [], erreurs: [
    { champ: 'Instance › Date de l’acte', message: 'La date de l’acte dépasse l’enrôlement.' },
    { champ: 'Note sur l’instance › Texte de la note', message: '« Texte de la note » : 100 caractères au plus.' },
  ] })

  it('corriger un champ rouge garde la section choisie, meme quand une autre section garde un rouge', async () => {
    const { c } = await ouvrir(deuxRouges)
    fireEvent.change(c.querySelector('input[aria-label="Date de l’acte"]')!, { target: { value: '2026-10-07' } })
    fireEvent.click(bouton(c, 'Enregistrer'))
    await waitFor(() => expect(enErreur(c, 'Note sur l’instance')).toBe(true))
    expect(surligne(c)).toEqual(['Instance'])
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Date de l’acte')
    // La correction retire le rouge du champ : le surlignage ne bouge pas, l'autre section garde le sien.
    const defiler = defilement(c)
    fireEvent.change(c.querySelector('input[aria-label="Date de l’acte"]')!, { target: { value: '2026-10-05' } })
    expect(surligne(c)).toEqual(['Instance'])
    expect(defiler).not.toHaveBeenCalled()
    expect(enErreur(c, 'Instance')).toBe(false)
    expect(enErreur(c, 'Note sur l’instance')).toBe(true)
  })

  it('deux sections en rouge, l’agent sur la seconde : il est mene a la premiere, son champ sous le curseur', async () => {
    const { c } = await ouvrir(deuxRouges)
    fireEvent.keyDown(window, { key: '3', ctrlKey: true })
    fireEvent.change(c.querySelector('textarea[aria-label="Texte de la note"]')!, { target: { value: 'x'.repeat(120) } })
    fireEvent.click(bouton(c, 'Enregistrer'))
    await waitFor(() => expect(enErreur(c, 'Instance')).toBe(true))
    expect(surligne(c)).toEqual(['Instance'])
    await waitFor(() => expect(document.activeElement?.getAttribute('aria-label')).toBe('Date de l’acte'))
  })

  it('« ← Résultats » du passeport referme la fiche et revient a la liste', async () => {
    const { c } = await ouvrir()
    fireEvent.click(bouton(passeport(c), '← Résultats'))
    await waitFor(() => expect(c.querySelector('aside.rig-eg-passeport')).toBeNull())
    expect(c.querySelector('.rig-lm-identite__nom')!.textContent).toBe('DURAND c/ MARTIN')
  })
})

// LES SECTIONS UTILES D'ABORD (plan-2e5c5f29, lot 2, 21/12/2026) : la fiche lue dit les sections dont le metier de l'instance se sert
// (LecteurInstanceJudiciaire.SectionsUtilesDe, mesure sur RIG_DEV ; le banc EcransGeneresBaseCheck tient la liste de chaque type). Ici :
// Note sur l'instance n'est pas utile (comme pour le juge-commissaire, 0,7 % des MJUD) ; aucune section n'est retiree.
describe('Fiche : les sections utiles du metier d’abord, les autres sous « Autres étapes »', () => {
  const utilesSansNote = ['Instance', 'Parties']
  const pli = (c: HTMLElement) => c.querySelector<HTMLDetailsElement>('aside details.rig-parcours__pli')
  const repliees = (c: HTMLElement) => entrees(c).filter((b) => b.closest('details')).map(libelle)
  const depliees = (c: HTMLElement) => entrees(c).filter((b) => !b.closest('details')).map(libelle)

  it('les sections utiles sont numerotees d’abord, hors du pli ; les autres sont dans le pli, ferme ; aucune n’est retiree', async () => {
    const { c } = await ouvrir(undefined, utilesSansNote)
    expect(depliees(c)).toEqual(['Instance', 'Parties'])
    expect(repliees(c)).toEqual(['Note sur l’instance'])
    expect(pli(c)!.open).toBe(false)
    expect(pli(c)!.querySelector('summary')!.textContent).toBe('Autres étapes1')
    expect(entrees(c).map((b) => b.querySelector('.rig-frise__pastille')!.textContent)).toEqual(['1', '2', '3'])
    // Repliee, la section reste dans la fiche avec ses champs, et le bilan la compte.
    expect(section(c, 'Note sur l’instance').querySelector('textarea[aria-label="Texte de la note"]')).not.toBeNull()
    expect(c.querySelector('.rig-eg-passeport__bilan')!.textContent).toBe('3 sections · 2 champs requis')
    expect(montrees(c)).toEqual(['Instance', 'Parties'])
    expect(surligne(c)).toEqual(['Instance'])
  })

  it('une section utile n’est jamais dans le pli, quel que soit son rang dans le descripteur', async () => {
    // Note sur l'instance, derniere du descripteur, utile ; Parties, avant elle, repliee : Note passe avant Parties.
    const { c } = await ouvrir(undefined, ['Instance', 'Note sur l’instance'])
    expect(depliees(c)).toEqual(['Instance', 'Note sur l’instance'])
    expect(repliees(c)).toEqual(['Parties'])
    fireEvent.keyDown(window, { key: '2', ctrlKey: true })
    expect(surligne(c)).toEqual(['Note sur l’instance'])
    expect(montrees(c)).toEqual(['Instance', 'Note sur l’instance'])
    expect(section(c, 'Note sur l’instance').querySelector('.rig-bloc__pastille')!.textContent).toBe('2')
  })

  it('une section repliee s’atteint : Ctrl+chiffre ouvre le pli, montre son bloc et y mene', async () => {
    const { c } = await ouvrir(undefined, utilesSansNote)
    const defiler = defilement(c)
    fireEvent.keyDown(window, { key: '3', ctrlKey: true })
    expect(montrees(c)).toEqual(['Instance', 'Parties', 'Note sur l’instance'])
    expect(surligne(c)).toEqual(['Note sur l’instance'])
    expect(section(c, 'Note sur l’instance').querySelector('.rig-bloc__pastille')!.textContent).toBe('3')
    expect(pli(c)!.open).toBe(true)
    expect(defiler).toHaveBeenCalledTimes(1)
  })

  it('le pli montre et cache ses blocs ; referme sur la section choisie, la premiere reprend le surlignage', async () => {
    const { c } = await ouvrir(undefined, utilesSansNote)
    const cliquerPli = () => fireEvent.click(pli(c)!.querySelector('summary')!)
    cliquerPli()
    expect(pli(c)!.open).toBe(true)
    expect(montrees(c)).toHaveLength(3)
    // L'ouvrir ne deplace pas l'agent ; le refermer non plus s'il est ailleurs.
    expect(surligne(c)).toEqual(['Instance'])
    fireEvent.click(entree(c, 'Parties'))
    cliquerPli()
    expect(montrees(c)).toEqual(['Instance', 'Parties'])
    expect(surligne(c)).toEqual(['Parties'])
    cliquerPli()
    fireEvent.click(entree(c, 'Note sur l’instance'))
    cliquerPli()
    expect(pli(c)!.open).toBe(false)
    expect(montrees(c)).toEqual(['Instance', 'Parties'])
    expect(surligne(c)).toEqual(['Instance'])
  })

  it('un champ rouge dans une section repliee ouvre le pli, montre son bloc, et l’agent est amene au champ', async () => {
    const motif = '« Texte de la note » : 100 caractères au plus.'
    const { c } = await ouvrir(() => ({ fait: false, message: motif, sansEcrivain: false, ids: [],
      erreurs: [{ champ: 'Note sur l’instance › Texte de la note', message: motif }] }), utilesSansNote)
    fireEvent.change(c.querySelector('textarea[aria-label="Texte de la note"]')!, { target: { value: 'x'.repeat(120) } })
    expect(pli(c)!.open).toBe(false)
    fireEvent.click(bouton(c, 'Enregistrer'))
    await waitFor(() => expect(surligne(c)).toEqual(['Note sur l’instance']))
    expect(pli(c)!.open).toBe(true)
    expect(montrees(c)).toHaveLength(3)
    expect(enErreur(c, 'Note sur l’instance')).toBe(true)
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Texte de la note')
  })

  it('sans sections utiles dans la fiche lue (tout autre ecran), aucun pli : toutes les sections dans l’ordre du descripteur', async () => {
    const { c } = await ouvrir()
    expect(pli(c)).toBeNull()
    expect(depliees(c)).toEqual(['Instance', 'Parties', 'Note sur l’instance'])
  })

  it('le pli est habille avec les jetons du panneau, comme les entrees du passeport', async () => {
    const { c } = await ouvrir(undefined, utilesSansNote)
    expect(horsDuPanneau(passeport(c), lireRegles(lireDepot('wwwroot/rig-ecrans-generes.css')), jetonsDuPanneauCss())).toEqual([])
  })
})

// Relecture du 11/12/2026 (objection mineure) : le passeport comptait comme requis un champ masque (visibleSi, case decochee) ou bloque
// (bloqueSi, case cochee), que l'anneau « Champs requis » de la section ne compte pas : les deux chiffres differaient.
describe('Fiche : le passeport et l’anneau comptent les memes champs requis', () => {
  it('un champ requis masque ou bloque ne compte ni dans le passeport ni dans l’anneau', () => {
    const sections = [{ titre: 'Instance', consigne: '', obligatoire: false, champs: [
      champ('Date de l’acte', 'Date', true),
      champ('Avec délai', 'Case'), { ...champ('Délai', 'Texte', true), visibleSi: 'Avec délai' },
      champ('Clos', 'Case'), { ...champ('Motif', 'Texte', true), bloqueSi: 'Clos' },
    ] }] as unknown as MarcheEcranVue[]
    const fiche = { procedure: 'PROC_MJUD', id: '1', nom: 'X', lectureSeule: false, motif: null, sections: [{ titre: 'Instance', champs: [
      lu('Date de l’acte', '2026-10-06'), lu('Avec délai', ''), lu('Délai', ''), lu('Clos', 'oui'), lu('Motif', ''),
    ] }] } as unknown as FicheVue
    const { container: c } = render(
      <FicheSommaire sections={sections} saisies={{}} changer={() => {}} lecture={false} fiche={fiche} erreurs={{}} etiquette="X"
                     passeport={{ procedure: 'Modifier une instance', nom: 'X', retour: () => {}, etat: null }} />)
    expect(c.querySelector('section[aria-label="Instance"] .rig-eg-requis')!.textContent).toBe('Champs requis 1 / 1')
    expect(entree(c, 'Instance').querySelector('.rig-parcours__dit')!.textContent).toBe('1 requis')
    expect(c.querySelector('.rig-eg-passeport__bilan')!.textContent).toBe('1 section · 1 champ requis')
  })
})

// Relecture du 11/12/2026 (run judge-1-corrige-defaut-majeur-fiche-mxj8gqig) : l'application garde montes les ecrans des onglets caches
// (Application.tsx). Le repli « À lire » commun a toute la fenetre agissait aussi sur eux : « Replier » dans un onglet repliait les autres,
// Alt+L decidait sur un onglet cache, et un bloc ouvert apres un repli demarrait deplie. Ctrl+chiffre changeait aussi la section des
// fiches cachees. Un ecran CACHE (plan/visibilite.ts) ne doit rien en ressentir.
describe('Fiche : un onglet cache ne ressent ni le repli de « À lire » ni Ctrl+chiffre', () => {
  /** Deux onglets du meme ecran : A montre, B cache (EcranVisible faux, comme Procedure.tsx le pose). */
  function deuxOnglets() {
    installerPont()
    const { container } = render(<>
      <div data-onglet="A"><EcranGenere descripteur={instance} /></div>
      <EcranVisible.Provider value={false}><div data-onglet="B"><EcranGenere descripteur={instance} /></div></EcranVisible.Provider>
    </>)
    return { A: container.querySelector<HTMLElement>('[data-onglet="A"]')!, B: container.querySelector<HTMLElement>('[data-onglet="B"]')! }
  }
  /** Les tuiles « À lire » de l'onglet : cachees (vrai) ou montrees. */
  const repliees = (e: HTMLElement) => [...e.querySelectorAll<HTMLElement>('.rig-eg-lire')].map((t) => t.hidden)
  const replier = (e: HTMLElement) => fireEvent.click(e.querySelector<HTMLButtonElement>('.rig-eg-zone__replier')!)

  it('« Replier » dans l’onglet montre ne replie pas l’onglet cache ; Alt+L ne joue que sur l’onglet montre', async () => {
    const { A, B } = deuxOnglets()
    await ouvrirFiche(A)
    await ouvrirFiche(B)
    replier(A)
    expect(repliees(A).every(Boolean)).toBe(true)
    expect(repliees(B).some(Boolean)).toBe(false)
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    expect(repliees(A).some(Boolean)).toBe(false)
    expect(repliees(B).some(Boolean)).toBe(false)
  })

  it('apres un repli dans A, une fiche ouverte dans l’onglet cache B ne change pas ce que fait Alt+L sur A', async () => {
    const { A, B } = deuxOnglets()
    await ouvrirFiche(A)
    replier(A)
    await ouvrirFiche(B)
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    expect(repliees(A).some(Boolean)).toBe(false)
    expect(repliees(B).some(Boolean)).toBe(false)
  })

  it('Ctrl+chiffre change la section de la fiche montree, pas celle de l’onglet cache', async () => {
    const { A, B } = deuxOnglets()
    await ouvrirFiche(A)
    await ouvrirFiche(B)
    fireEvent.keyDown(window, { key: '3', ctrlKey: true })
    expect(surligne(A)).toEqual(['Note sur l’instance'])
    expect(surligne(B)).toEqual(['Instance'])
  })

  it('dans un meme ecran, une fiche rouverte apres un repli demarre repliee : le choix vaut pour l’ecran', async () => {
    const { c } = await ouvrir()
    replier(c)
    fireEvent.click(bouton(passeport(c), '← Résultats'))
    await waitFor(() => expect(c.querySelector('aside.rig-eg-passeport')).toBeNull())
    await ouvrirFiche(c)
    expect(repliees(c).length).toBeGreaterThan(0)
    expect(repliees(c).every(Boolean)).toBe(true)
  })
})

// Relecture du 11/12/2026 (run judge-1-corrige-repli-lire-doit-mxj939ju, remarque retenue par le controle final) : Alt+L tenait compte des
// zones « À lire » des sections CACHEES -- il basculait le choix sans rien changer a l'ecran, et l'agent le decouvrait plus tard.
describe('Fiche : Alt+L ne joue que sur ce que la fiche montre', () => {
  it('la seule zone « À lire » est dans le pli ferme : Alt+L ne fait rien ; le pli ouvert, il la replie', async () => {
    const { c } = await ouvrir(undefined, ['Note sur l’instance'])
    expect(montrees(c)).toEqual(['Note sur l’instance'])
    expect(section(c, 'Note sur l’instance').querySelector('.rig-eg-zone--lire')).toBeNull()
    const tuiles = () => [...section(c, 'Instance').querySelectorAll<HTMLElement>('.rig-eg-lire')].map((t) => t.hidden)
    const alt = new KeyboardEvent('keydown', { key: 'l', altKey: true, bubbles: true, cancelable: true })
    act(() => { window.dispatchEvent(alt) })
    expect(alt.defaultPrevented).toBe(false)
    fireEvent.keyDown(window, { key: '2', ctrlKey: true })
    expect(tuiles()).toEqual([false])
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    expect(tuiles()).toEqual([true])
  })
})

describe('Fiche : beaucoup de sections, rien ne fige', () => {
  /** Une fiche ou chaque lecture des lignes d'une sous-liste se compte : une section redessinee les relit. */
  function grande() {
    const lectures: Record<string, number> = {}
    const noms = Array.from({ length: 12 }, (_, i) => `Étape ${i + 1}`)
    const sections = noms.map((titre) => ({ titre, consigne: '', obligatoire: false, champs: [champ('Motif'), champ('Lignes', 'Tableau')] })) as unknown as MarcheEcranVue[]
    const fiche = { procedure: 'X', id: '1', nom: 'X', lectureSeule: false, motif: null, sections: noms.map((titre) => {
      const lignes = Array.from({ length: 40 }, (_, k) => [`${titre} ligne ${k}`])
      return { titre, champs: [lu('Motif', ''), { ...liste('Lignes', lignes), get lignes() { lectures[titre] = (lectures[titre] ?? 0) + 1; return lignes } }] }
    }) } as unknown as FicheVue
    return { lectures, sections, fiche }
  }
  function Vue({ sections, fiche }: { sections: MarcheEcranVue[]; fiche: FicheVue }) {
    const [saisies, poser] = useState<Record<string, string>>({})
    return <FicheSommaire sections={sections} saisies={saisies} changer={(cle, v) => poser((s) => ({ ...s, [cle]: v }))} lecture={false} fiche={fiche} erreurs={{}} etiquette="X"
                          passeport={{ procedure: 'X', nom: 'X', retour: () => {}, etat: null }} />
  }

  it('une frappe ne redessine que le bloc touche, et la valeur tapee s’y voit', () => {
    const { lectures, sections, fiche } = grande()
    const { container: c } = render(<Vue sections={sections} fiche={fiche} />)
    for (const n of Object.keys(lectures)) lectures[n] = 0
    const motif = section(c, 'Étape 3').querySelector<HTMLInputElement>('input[aria-label="Motif"]')!
    fireEvent.change(motif, { target: { value: 'abc' } })
    expect(motif.value).toBe('abc')
    expect(Object.keys(lectures).filter((n) => lectures[n]! > 0)).toEqual(['Étape 3'])
    // La section d'un clic a gauche ne redessine aucun contenu.
    lectures['Étape 3'] = 0
    fireEvent.click(entree(c, 'Étape 9'))
    expect(Object.keys(lectures).filter((n) => lectures[n]! > 0)).toEqual([])
  })

  it('Entree passe au champ suivant sans traverser le filtre des listes a lire', () => {
    const { sections, fiche } = grande()
    const { container: c } = render(<Vue sections={sections} fiche={fiche} />)
    const motif = (n: number) => section(c, `Étape ${n}`).querySelector<HTMLInputElement>('input[aria-label="Motif"]')!
    expect(section(c, 'Étape 1').querySelectorAll('.rig-eg-zone--lire input').length).toBeGreaterThan(0)
    motif(1).focus()
    fireEvent.keyDown(motif(1), { key: 'Enter' })
    expect(document.activeElement).toBe(motif(2))
  })
})

it('aucun texte sous 13 px dans une fiche, une consultation, une liste de lignes, les inscrits et une adresse', () => {
  expect(petitsTextesDe('wwwroot/rig-ecrans-generes.css', [
    /\.rig-eg-(zone|requis|tuile|lu__valeur|non-lu|tableau|section|case|periode|note|annonce|passeport|principaux)/,
    /\.rig-(inscrits|fiche-ligne|liste-editable|saisie-adresse|saisie-commune)/,
  ])).toEqual([])
  expect(petitsTextesDe('wwwroot/rig-blocs.css')).toEqual([])
})

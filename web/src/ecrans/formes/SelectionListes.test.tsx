// FILTRER ET TOUT SELECTIONNER DANS LES ECRANS GENERES (plan-d19f5870, lot 2) : chaque liste ou l'on manipule plusieurs lignes se coche,
// a sa case « Tout cocher » (a demi cochee quand une partie l'est), et sa barre noire copie (texte tabule, collable dans Excel) ou exporte
// (CSV) les lignes cochees. Cocher puis filtrer ne laisse jamais une ligne masquee dans la selection, et elle ne revient pas cochee quand
// le filtre s'enleve. Jumeaux : une sous-liste lue d'une seule ligne n'a ni case ni barre ; une sous-liste a choix unique garde son choix.

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, FormeEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { cellulesDonnees } from '../../test/cellules'

const champ = (libelle: string, type: TypeChampVue = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })

const descripteur = (forme: FormeEcranVue, partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue => ({
  code: `PROC_SEL_${forme.toUpperCase()}`, titre: 'Sélection test', forme, sujet: 'dossiers', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 1, etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }],
  groupes: ['Dossiers'], marches: [], parametres: [], gestes: [], lignes: [], sections: [], colonnes: [],
  ...partiel,
})

const ligne = (nom: string, precisions: string, valeurs?: string[]): LigneEcranVue =>
  ({ nom, precisions, groupe: 'Dossiers', etat: 'AFaire', faites: [], id: `ID-${nom}`, ...(valeurs ? { valeurs } : {}) })
const lignes = [ligne('ALPHA', 'Paris'), ligne('BETA', 'Lyon'), ligne('GAMMA', 'Lille')]
const base = (l: LigneEcranVue[] = lignes): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: l, exemples: [] })

function monter(d: DescripteurEcranVue, vue: VueLignesEcran = base(), autres: Parameters<typeof installerFauxPont>[0] = {}) {
  installerFauxPont({
    'EcranGenere.Lignes': () => vue, 'EcranGenere.Chercher': () => vue,
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: null }), ...autres,
  })
  return render(<EcranGenere descripteur={d} />).container
}

const barre = (c: HTMLElement) => c.querySelector<HTMLElement>('[role=toolbar][aria-label="Actions sur la sélection"]')
const actions = (c: HTMLElement) => [...(barre(c)?.querySelectorAll('.rig-lm-selection__action') ?? [])].map((b) => b.textContent)
const nombre = (c: HTMLElement) => barre(c)?.querySelector('.rig-lm-selection__nombre')?.textContent ?? null
const bouton = (racine: ParentNode, texte: string) => [...racine.querySelectorAll('button')].find((b) => b.textContent === texte)!
const chercher = (c: HTMLElement, texte: string) =>
  fireEvent.change(c.querySelector('.rig-lm-cherche__saisie')!, { target: { value: texte } })
/** La case d'une ligne d'une TableLignes (une case a cocher native) ou d'une grille (le bouton rond CelluleCase). */
const caseDe = (c: HTMLElement, nom: string) => c.querySelector<HTMLElement>(`[aria-label="Cocher ${nom}"]`)!
const cochee = (c: HTMLElement, nom: string) => {
  const e = caseDe(c, nom)
  return e instanceof HTMLInputElement ? e.checked : e.getAttribute('aria-checked') === 'true'
}

// Le presse-papiers et le telechargement : ce que Copier et Exporter ont ecrit.
let copie: ReturnType<typeof vi.fn>
let exports: Blob[]
const urlAvant = URL.createObjectURL
const revoquerAvant = URL.revokeObjectURL
beforeEach(() => {
  copie = vi.fn().mockResolvedValue(undefined)
  exports = []
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: copie } })
  URL.createObjectURL = vi.fn((b: Blob) => { exports.push(b); return 'blob:test' })
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
})
afterEach(() => {
  cleanup()
  retirerFauxPont()
  vi.restoreAllMocks()
  URL.createObjectURL = urlAvant
  URL.revokeObjectURL = revoquerAvant
  delete (navigator as { clipboard?: unknown }).clipboard
})

const lireExport = () => new Promise<string>((ok) => {
  const lecteur = new FileReader()
  lecteur.onload = () => ok(String(lecteur.result))
  lecteur.readAsText(exports[0]!, 'utf-8')
})

async function copierEtExporter(c: HTMLElement) {
  fireEvent.click(bouton(barre(c)!, 'Copier'))
  await waitFor(() => expect(copie).toHaveBeenCalledTimes(1))
  fireEvent.click(bouton(barre(c)!, 'Exporter'))
  expect(exports).toHaveLength(1)
  return { tsv: copie.mock.calls[0]![0] as string, csv: await lireExport() }
}

describe('TableLignes : « Tout cocher » a demi coche quand une partie des lignes l’est', () => {
  it('une ligne cochee : la case de tete est indeterminate (« mixed ») ; la cocher coche tout, la recocher vide', async () => {
    const c = monter(descripteur('Consultation'))
    await waitFor(() => expect(caseDe(c, 'ALPHA')).not.toBeNull())
    const tete = c.querySelector<HTMLInputElement>('thead input[aria-label="Tout cocher"]')!
    expect([tete.checked, tete.indeterminate, tete.getAttribute('aria-checked')]).toEqual([false, false, 'false'])
    fireEvent.click(caseDe(c, 'ALPHA'))
    expect([tete.checked, tete.indeterminate, tete.getAttribute('aria-checked')]).toEqual([false, true, 'mixed'])
    // Cocher la case n'ouvre pas l'apercu de la ligne.
    expect(c.querySelector('tr[aria-current]')).toBeNull()
    fireEvent.click(tete)
    expect(['ALPHA', 'BETA', 'GAMMA'].map((n) => cochee(c, n))).toEqual([true, true, true])
    expect([tete.checked, tete.indeterminate, tete.getAttribute('aria-checked')]).toEqual([true, false, 'true'])
    expect(nombre(c)).toBe('3')
    fireEvent.click(tete)
    expect(['ALPHA', 'BETA', 'GAMMA'].map((n) => cochee(c, n))).toEqual([false, false, false])
    expect(barre(c)).toBeNull()
  })
})

// PROC_RSURV et PROC_ISURV (plan-9ec7f16d, 23/12/2026) : un dossier « À vérifier » (cessation, procedure collective) se coche a la main, jamais par
// « Tout cocher » -- RIG v2 le laisse decoche d'office, il ne recoit pas de courrier sans qu'un agent l'ait voulu.
describe('File : « Tout cocher » ne prend que les etats que l’ecran declare (etatsToutCocher)', () => {
  const file = (partiel: Partial<DescripteurEcranVue>) => descripteur('File', {
    gestes: ['Relancer'], etats: [{ code: 'AFaire', libelle: 'À relancer', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'À vérifier', icone: 'en-cours' }], ...partiel,
  })
  const vue = base([lignes[0]!, { ...lignes[1]!, etat: 'EnCours' }, lignes[2]!])
  const etats = (c: HTMLElement) => ['ALPHA', 'BETA', 'GAMMA'].map((n) => cochee(c, n))
  const teteDe = (c: HTMLElement) => c.querySelector<HTMLInputElement>('thead input[aria-label="Tout cocher"]')!

  it('la ligne a verifier reste decochee, se coche a la main, et la case de tete vide tout', async () => {
    const c = monter(file({ etatsToutCocher: ['AFaire'] }), vue)
    await waitFor(() => expect(caseDe(c, 'BETA')).not.toBeNull())
    fireEvent.click(teteDe(c))
    expect([etats(c), nombre(c), teteDe(c).checked]).toEqual([[true, false, true], '2', true])
    fireEvent.click(caseDe(c, 'BETA'))
    expect([etats(c), nombre(c), teteDe(c).checked]).toEqual([[true, true, true], '3', true])
    fireEvent.click(teteDe(c))
    expect(etats(c)).toEqual([false, false, false])
    fireEvent.click(caseDe(c, 'BETA'))
    expect([teteDe(c).checked, teteDe(c).indeterminate]).toEqual([false, true])
  })

  it('jumeau : sans etat declare, « Tout cocher » prend toutes les lignes', async () => {
    const c = monter(file({}), vue)
    await waitFor(() => expect(caseDe(c, 'BETA')).not.toBeNull())
    fireEvent.click(teteDe(c))
    expect(etats(c)).toEqual([true, true, true])
  })
})

describe('Consultation et Fiche : les lignes cochees se copient et s’exportent', () => {
  for (const forme of ['Consultation', 'Fiche'] as const) {
    it(`${forme} : Copier (texte tabule) et Exporter (CSV) portent les seules lignes cochees, aux colonnes de la liste`, async () => {
      const c = monter(descripteur(forme, { parLot: false }))
      await waitFor(() => expect(caseDe(c, 'BETA')).not.toBeNull())
      fireEvent.click(caseDe(c, 'ALPHA'))
      fireEvent.click(caseDe(c, 'GAMMA'))
      expect(nombre(c)).toBe('2')
      expect(actions(c)).toEqual(['Copier', 'Exporter'])
      const { tsv, csv } = await copierEtExporter(c)
      expect(tsv).toBe('Dossiers\tPrécisions\tÉtat\r\nALPHA\tParis\tÀ traiter\r\nGAMMA\tLille\tÀ traiter')
      expect(csv).toBe('Dossiers;Précisions;État\r\nALPHA;Paris;À traiter\r\nGAMMA;Lille;À traiter')
    })
  }

  it('Consultation : une ligne cochee puis sortie par la recherche quitte la selection, et ne revient pas cochee', async () => {
    const c = monter(descripteur('Consultation'))
    await waitFor(() => expect(caseDe(c, 'BETA')).not.toBeNull())
    fireEvent.click(caseDe(c, 'ALPHA'))
    fireEvent.click(caseDe(c, 'BETA'))
    chercher(c, 'alpha')
    await waitFor(() => expect(nombre(c)).toBe('1'))
    chercher(c, '')
    await waitFor(() => expect(caseDe(c, 'BETA')).not.toBeNull())
    expect([cochee(c, 'ALPHA'), cochee(c, 'BETA')]).toEqual([true, false])
  })
})

describe('Referentiel et Etat : une case par rangee de la grille, Copier et Exporter aux colonnes du descripteur', () => {
  const colonnes = [champ('Code'), champ('Libellé'), champ('Actif', 'Case')]
  const grille = [ligne('ESP', '', ['ESP', 'Espèces', 'oui']), ligne('CHQ', '', ['CHQ', 'Chèque', '']), ligne('VIR', '', ['VIR', 'Virement', 'oui'])]

  for (const forme of ['Referentiel', 'Etat'] as const) {
    it(`${forme} : « Tout cocher » en tete (mixed sur une partie), les valeurs lisibles copiees et exportees`, async () => {
      const c = monter(descripteur(forme, { colonnes, parLot: false }), base(grille))
      await waitFor(() => expect(caseDe(c, 'CHQ')).not.toBeNull())
      const tete = c.querySelector<HTMLElement>('thead [role=checkbox][aria-label="Tout cocher"]')!
      expect(tete.closest('th')).toBe(c.querySelector('thead th'))
      expect(cellulesDonnees(caseDe(c, 'CHQ').closest('tr')).map((td) => td.textContent).slice(0, 3)).toEqual(['CHQ', 'Chèque', 'Non'])
      fireEvent.click(caseDe(c, 'CHQ'))
      expect(tete.getAttribute('aria-checked')).toBe('mixed')
      fireEvent.click(caseDe(c, 'VIR'))
      expect(nombre(c)).toBe('2')
      expect(actions(c)).toEqual(['Copier', 'Exporter'])
      const { tsv, csv } = await copierEtExporter(c)
      expect(tsv).toBe('Code\tLibellé\tActif\r\nCHQ\tChèque\tNon\r\nVIR\tVirement\tOui')
      expect(csv).toBe('Code;Libellé;Actif\r\nCHQ;Chèque;Non\r\nVIR;Virement;Oui')
      fireEvent.click(tete)
      expect(tete.getAttribute('aria-checked')).toBe('true')
      expect(nombre(c)).toBe('3')
    })
  }

  it('Referentiel : la recherche retire de la selection les lignes qu’elle masque', async () => {
    const c = monter(descripteur('Referentiel', { colonnes, parLot: false }), base(grille))
    await waitFor(() => expect(caseDe(c, 'CHQ')).not.toBeNull())
    fireEvent.click(c.querySelector('thead [aria-label="Tout cocher"]')!)
    expect(nombre(c)).toBe('3')
    chercher(c, 'virement')
    await waitFor(() => expect(nombre(c)).toBe('1'))
    chercher(c, '')
    await waitFor(() => expect(caseDe(c, 'ESP')).not.toBeNull())
    expect(['ESP', 'CHQ', 'VIR'].map((n) => cochee(c, n))).toEqual([false, false, true])
  })
})

describe('File, Audience, Operation et les modes par lot : la selection se resserre sur les lignes affichees', () => {
  /** Monte l'ecran, passe en « Par lot » si demande, et attend les cases des lignes. */
  async function ouvrir(d: DescripteurEcranVue, parLot = false) {
    const c = monter(d)
    if (parLot) {
      await waitFor(() => expect(bouton(c, 'Par lot')).toBeDefined())
      fireEvent.click(bouton(c, 'Par lot'))
      await waitFor(() => expect(c.querySelector('[data-par-lot="oui"]')).not.toBeNull())
    }
    await waitFor(() => expect(caseDe(c, 'GAMMA')).not.toBeNull())
    return c
  }
  const cas: [string, () => DescripteurEcranVue, boolean, string[]][] = [
    ['File', () => descripteur('File', { gestes: ['Relancer'] }), false, ['Relancer', 'Copier', 'Exporter']],
    ['Audience', () => descripteur('Audience', { gestes: ['Renvoyer'] }), false, ['Renvoyer', 'Copier', 'Exporter']],
    ['Operation', () => descripteur('Operation', { sections: [{ titre: 'Conséquences', consigne: '', obligatoire: false, champs: [champ('Motif')] }] }),
      false, ['Suivant', 'Copier', 'Exporter']],
    ['Fiche par lot', () => descripteur('Fiche'), true, ['Enregistrer le lot', 'Vérifier le lot', 'Copier', 'Exporter']],
    ['Referentiel par lot', () => descripteur('Referentiel', { colonnes: [champ('Nom')] }), true,
      ['Enregistrer le lot', 'Vérifier le lot', 'Supprimer le lot', 'Copier', 'Exporter']],
  ]
  for (const [nom, d, parLot, attendues] of cas) {
    it(`${nom} : cocher deux lignes puis filtrer en garde une ; sans filtre, la masquee reste decochee ; Copier ne porte que l’affichee`,
      async () => {
        const c = await ouvrir(d(), parLot)
        fireEvent.click(caseDe(c, 'ALPHA'))
        fireEvent.click(caseDe(c, 'BETA'))
        expect(nombre(c)).toBe('2')
        // Les gestes metier d'abord, dans leur ordre ; Copier et Exporter a la fin.
        expect(actions(c)).toEqual(attendues)
        chercher(c, 'alpha')
        await waitFor(() => expect(nombre(c)).toBe('1'))
        fireEvent.click(bouton(barre(c)!, 'Copier'))
        await waitFor(() => expect(copie).toHaveBeenCalledTimes(1))
        expect(copie.mock.calls[0]![0]).toBe('Dossiers\tPrécisions\tÉtat\r\nALPHA\tParis\tÀ traiter')
        chercher(c, '')
        await waitFor(() => expect(caseDe(c, 'BETA')).not.toBeNull())
        expect([cochee(c, 'ALPHA'), cochee(c, 'BETA'), cochee(c, 'GAMMA')]).toEqual([true, false, false])
        expect(nombre(c)).toBe('1')
      })
  }
})

describe('Un tableau lu dans une fiche, en lecture : filtrer, cocher, copier', () => {
  const SECTION = 'Historique'
  const fiche = (lignesLues: string[][], libelle = 'Inscriptions') => ({
    mode: 'base', message: null,
    fiche: { procedure: 'PROC_SEL_FICHE', id: 'ID-ALPHA', nom: 'ALPHA', lectureSeule: false, motif: null,
      sections: [{ titre: SECTION, champs: [{ libelle, valeur: '', modifiable: false, colonnes: ['N°', 'Nature'], lignes: lignesLues }] }] },
  })
  const d = descripteur('Fiche', { parLot: false, sections: [{ titre: SECTION, consigne: '', obligatoire: false, champs: [champ('Inscriptions', 'Tableau')] }] })
  const inscriptions = [['1', 'Privilège du Trésor'], ['2', 'Nantissement'], ['3', 'Privilège URSSAF'], ['4', 'Gage'], ['5', 'Crédit-bail']]

  async function ouvrirFiche(lignesLues: string[][]) {
    const c = monter(d, base([ligne('ALPHA', 'Paris')]), { 'EcranGenere.Fiche': () => fiche(lignesLues) })
    await waitFor(() => expect(c.querySelector('.rig-lm-identite__nom')).not.toBeNull())
    fireEvent.doubleClick(c.querySelector('.rig-lm-identite__nom')!.closest('tr')!)
    await waitFor(() => expect(c.querySelector('table[aria-label="Inscriptions"]')).not.toBeNull())
    return c
  }
  const tableau = (c: HTMLElement) => c.querySelector<HTMLElement>('table[aria-label="Inscriptions"]')!
  const numeros = (c: HTMLElement) => [...tableau(c).querySelectorAll('tbody tr')].map((tr) => cellulesDonnees(tr)[0]?.textContent)

  it('5 lignes : le filtre (sans casse ni accents) resserre la liste et la selection ; Copier et Exporter portent les cochees', async () => {
    const c = await ouvrirFiche(inscriptions)
    const tete = tableau(c).querySelector<HTMLElement>('thead [role=checkbox][aria-label="Tout cocher"]')!
    fireEvent.click(tete)
    expect(nombre(c)).toBe('5')
    fireEvent.change(c.querySelector('input[aria-label="Filtrer Inscriptions"]')!, { target: { value: 'PRIVILEGE' } })
    expect(numeros(c)).toEqual(['1', '3'])
    await waitFor(() => expect(nombre(c)).toBe('2'))
    expect(tete.getAttribute('aria-checked')).toBe('true')
    fireEvent.click(tableau(c).querySelector('[aria-label="Cocher la ligne 3"]')!)
    expect(tete.getAttribute('aria-checked')).toBe('mixed')
    const { tsv, csv } = await copierEtExporter(c)
    expect(tsv).toBe('N°\tNature\r\n1\tPrivilège du Trésor')
    expect(csv).toBe('N°;Nature\r\n1;Privilège du Trésor')
    // Le filtre enleve : les lignes sorties reviennent decochees.
    fireEvent.change(c.querySelector('input[aria-label="Filtrer Inscriptions"]')!, { target: { value: '' } })
    expect(numeros(c)).toEqual(['1', '2', '3', '4', '5'])
    expect(nombre(c)).toBe('1')
  })

  it('jumeaux : moins de 5 lignes, pas de filtre mais des cases ; une seule ligne, ni case ni barre', async () => {
    const c = await ouvrirFiche(inscriptions.slice(0, 2))
    expect(c.querySelector('input[aria-label="Filtrer Inscriptions"]')).toBeNull()
    expect(numeros(c)).toEqual(['1', '2'])
    cleanup()
    retirerFauxPont()
    const seule = await ouvrirFiche(inscriptions.slice(0, 1))
    expect(tableau(seule).querySelector('[role=checkbox]')).toBeNull()
    expect([...tableau(seule).querySelectorAll('tbody td')].map((td) => td.textContent)).toEqual(['1', 'Privilège du Trésor'])
  })
})

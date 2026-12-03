import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { EditionsDossier } from './Editions'
import type { ProprietesEditions } from './Editions'
import type { DetailEdition, GestePlan, LigneEdition } from './types'

afterEach(cleanup)

// LE PANNEAU DES EDITIONS (demandes du 03/12/2026, conv-2338) : le tableau des editions de
// RIG v2 en panneau du BAS de la vue, qui se deplie. Le repli et la hauteur tenus par le C#
// sont joues par tests/PlanTravailCheck ; ici, le balisage rendu et les gestes remontes au
// plan de travail.

const vide: DetailEdition = {
  designation: '', attentionDe: '', adressePostale: '', typePapier: '', telephone: '', siren: '',
  natureCoffreFort: '', coffreFort: '', natureTribunalDigital: '', tribunalDigital: '', erreurTribunalDigital: '',
  courriel: '', conserverPjOrigine: false, observation: '',
}
function groupe(libelle: string, niveau: number): LigneEdition {
  return {
    destinataire: libelle, nomDocument: '', agrafage: false, coffreFort: false, tribunalDigital: false, envoiParMail: false,
    exemplaires: 0, imprimer: false, imprimante: '', fileImprimante: '', affAvantImpression: false, rectoVerso: false,
    fileDifferee: '', impressionSupplementaire: false, niveau, estGroupe: true, detail: null,
  }
}
function edition(destinataire: string, document: string, autres: Partial<LigneEdition> = {}): LigneEdition {
  return {
    ...groupe(destinataire, 2), estGroupe: false, nomDocument: document, exemplaires: 1, imprimer: true,
    imprimante: '\\\\srv-print\\GREFFE-01', fileImprimante: 'Production (PS)', fileDifferee: 'Production (PS)',
    detail: { ...vide, designation: destinataire }, ...autres,
  }
}
// La forme de ArbreDemo.Editions (Metier/ArbreGed.cs) : processus, dossier d'edition, destinataires.
const editions: LigneEdition[] = [
  groupe('Processus : MPC', 0),
  groupe('004176 SCI DU PARC', 1),
  edition('Monsieur le Procureur', 'Publicite Procureur : 1 LIR', {
    coffreFort: true, envoiParMail: true, rectoVerso: true,
    detail: { ...vide, designation: 'Monsieur le Procureur de la Republique', adressePostale: 'Parquet\nPlace Firmin Gautier',
              coffreFort: '3801_PARQUET', courriel: 'parquet@justice.fr', tribunalDigital: 'Pas de tribunal', conserverPjOrigine: true },
  }),
  edition('Mme SIVERA Brigitte', 'Information par mail du JC', {
    imprimer: false, envoiParMail: true, detail: { ...vide, designation: 'Madame SIVERA Brigitte', courriel: 'b.sivera@greffe.fr' },
  }),
  groupe('Facture du dossier', 1),
  // Un courriel connu du destinataire, mais le canal n'est pas coche.
  edition('SCI DU PARC', 'Facture : SCI DU PARC', { detail: { ...vide, designation: 'SCI DU PARC', courriel: 'compta@amitel.fr' } }),
]

function rendre(e: LigneEdition[] = editions, replie = false, hauteur = 360, barre: Partial<ProprietesEditions> = {}) {
  const plan = vi.fn<GestePlan>()
  const r = render(<EditionsDossier editions={e} replie={replie} hauteur={hauteur} plan={plan} {...barre} />)
  return { ...r, plan, gestes: () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur ?? null]) }
}

describe('Panneau des editions : replie en barre', () => {
  it('la barre seule : sa bascule remonte « editionsDeplier », le nombre d\'editions sans les groupes', () => {
    const { container, gestes } = rendre(editions, true)
    const panneau = container.querySelector('section')!
    expect(panneau.className).toBe('rig-vged__editions rig-vged__editions--replie')
    // Replie, il prend la hauteur de sa barre : ni hauteur posee, ni poignee, ni liste.
    expect(panneau.style.height).toBe('')
    expect([...panneau.children].map((e) => e.className)).toEqual(['rig-editions__barre'])
    const bascule = panneau.querySelector('.rig-editions__basculer')!
    expect(bascule.textContent).toBe('Éditions3')
    expect(bascule.getAttribute('aria-expanded')).toBe('false')
    expect(bascule.getAttribute('title')).toBe('Déplier les éditions')
    expect(bascule.querySelector('.rig-editions__nombre')!.getAttribute('title')).toBe('3 éditions')
    fireEvent.click(bascule)
    expect(gestes()).toEqual([['editionsDeplier', null]])
  })

  it('sans edition, la barre n\'a pas de nombre', () => {
    const { container } = rendre([], true)
    expect(container.querySelector('.rig-editions__nombre')).toBeNull()
  })
})

describe('Panneau des editions : deplie', () => {
  it('la poignee, le tableau, puis la barre TOUJOURS EN BAS ; sa bascule remonte « editionsReplier »', () => {
    const { container, gestes } = rendre(editions, false, 320)
    const panneau = container.querySelector('section')!
    expect(panneau.className).toBe('rig-vged__editions')
    expect(panneau.style.height).toBe('320px')
    expect([...panneau.children].map((e) => e.className))
      .toEqual(['rig-editions__poignee', 'rig-editions__panneau', 'rig-editions__barre'])
    const bascule = panneau.querySelector('.rig-editions__basculer')!
    expect(bascule.textContent).toBe('Éditions3')
    expect(bascule.getAttribute('aria-expanded')).toBe('true')
    expect(bascule.getAttribute('title')).toBe('Replier les éditions')
    fireEvent.click(bascule)
    expect(gestes()).toEqual([['editionsReplier', null]])
  })

  // LA BARRE : Annuler et Valider, au meme endroit replie comme deplie (demande du 03/12/2026).
  const boutons = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__barre > .rig-editions__actions > button')] as HTMLButtonElement[]

  it.each([true, false])('replie=%s : la barre, derniere du panneau, porte Annuler puis Valider', (replie) => {
    const { container } = rendre(editions, replie)
    const panneau = container.querySelector('section')!
    expect(panneau.lastElementChild!.className).toBe('rig-editions__barre')
    expect(boutons(container).map((b) => [b.textContent, b.disabled])).toEqual([['Annuler', true], ['Valider', false]])
  })

  it('Valider remonte « editionsValider » ; Annuler, actif quand des editions ont change, « editionsAnnuler »', () => {
    const { container, gestes } = rendre(editions, true, 360, { changees: true })
    const [annuler, valider] = boutons(container)
    expect(annuler!.disabled).toBe(false)
    fireEvent.click(valider!)
    fireEvent.click(annuler!)
    expect(gestes()).toEqual([['editionsValider', null], ['editionsAnnuler', null]])
  })

  it('une erreur bloque Valider, se compte dans la barre et se montre sur SON champ', () => {
    const erreurs = [{ ligne: 2, canal: 'mel', message: 'Le courriel (x) n\'est pas correct.' }]
    const { container } = rendre(editions, false, 360, { erreurs })
    const [, valider] = boutons(container)
    expect(valider!.disabled).toBe(true)
    expect(valider!.getAttribute('title')).toBe('Corrigez les erreurs avant de valider')
    const compte = container.querySelector('.rig-editions__erreurs')!
    expect([compte.textContent, compte.getAttribute('title')]).toEqual(['1 erreur', 'Le courriel (x) n\'est pas correct.'])
    const enFaute = [...container.querySelectorAll('.rig-editions__champ--erreur')]
    expect(enFaute).toHaveLength(1)
    expect(enFaute[0]!.querySelector('.rig-editions__saisie')!.getAttribute('aria-label')).toBe('Courriel : cible pour Monsieur le Procureur')
    expect(enFaute[0]!.getAttribute('title')).toBe('Le courriel (x) n\'est pas correct.')
  })

  it("l'avis de Valider s'affiche dans la barre ; sans édition, Valider est éteint", () => {
    const { container } = rendre([groupe('Processus : MPC', 0)], true, 360, { avis: 'Non envoyé : test' })
    expect(container.querySelector('.rig-editions__avis[role="status"]')!.textContent).toBe('Non envoyé : test')
    expect(boutons(container)[1]!.disabled).toBe(true)
  })

  it('la poignee : glisser vers le HAUT agrandit, depuis la hauteur RENDUE ; lachee, elle ne suit plus', () => {
    const { container, gestes } = rendre(editions, false, 900)
    // Une fenetre basse plafonne le panneau sous la hauteur du C# : on part de ce qui est rendu.
    container.querySelector('section')!.getBoundingClientRect = () => ({ height: 400 }) as DOMRect
    const poignee = container.querySelector('.rig-editions__poignee')!
    fireEvent.pointerMove(poignee, { clientY: 500 })
    expect(gestes()).toEqual([])
    fireEvent.pointerDown(poignee, { clientY: 600 })
    fireEvent.pointerMove(poignee, { clientY: 560 })
    fireEvent.pointerMove(poignee, { clientY: 650.4 })
    fireEvent.pointerUp(poignee, { clientY: 650 })
    fireEvent.pointerMove(poignee, { clientY: 300 })
    expect(gestes()).toEqual([['editionsHauteur', 440], ['editionsHauteur', 350]])
  })

  // LE TABLEAU « CONFORT » (/draft du 03/12/2026) : une ligne par destinataire, une colonne par
  // canal ; chaque case est un champ qui porte son interrupteur.
  const rangs = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__rang:not(.rig-editions__rang--tete)')]
  const champs = (rang: Element) => [...rang.querySelectorAll('.rig-editions__champ')]
  const etat = (champ: Element) => champ.className.replace('rig-editions__champ rig-editions__champ--', '')

  it("l'en-tête : « Destinataire », puis un canal par colonne avec son total", () => {
    const { container } = rendre()
    const tete = container.querySelector('.rig-editions__rang--tete')!
    expect(tete.querySelector('.rig-editions__titre')!.textContent).toBe('Destinataire')
    expect([...tete.querySelectorAll('.rig-editions__colonne')].map((c) => [
      c.querySelector('.rig-editions__colonne-nom')!.textContent, c.querySelector('.rig-editions__total')!.textContent,
    ])).toEqual([['Impression', '2'], ['Coffre-fort', '1'], ['Courriel', '2'], ['Tribunal digital', '0']])
    expect(tete.querySelectorAll('.rig-editions__rond svg')).toHaveLength(4)
  })

  it('une ligne par édition, sans les groupes : destinataire, document, et le détail en infobulle', () => {
    const { container } = rendre()
    expect(rangs(container).map((r) => [
      r.querySelector('.rig-editions__dest')!.textContent, r.querySelector('.rig-editions__doc')!.textContent, champs(r).length,
    ])).toEqual([
      ['Monsieur le Procureur', 'Publicite Procureur : 1 LIR', 4],
      ['Mme SIVERA Brigitte', 'Information par mail du JC', 4],
      ['SCI DU PARC', 'Facture : SCI DU PARC', 4],
    ])
    // Le destinataire d'OPE_DESTINATAIRE reste lisible : seuls ses champs renseignes, l'adresse sur une ligne.
    expect(rangs(container)[0]!.querySelector('.rig-editions__qui')!.getAttribute('title')).toBe([
      'Monsieur le Procureur', 'Publicite Procureur : 1 LIR', 'Désignation : Monsieur le Procureur de la Republique',
      'Adresse postale : Parquet, Place Firmin Gautier', 'Coffre-fort : 3801_PARQUET', 'Tribunal digital : Pas de tribunal',
      'Courriel : parquet@justice.fr', "PJ au format d'origine : conservées, sans conversion en PDF",
    ].join('\n'))
  })

  it('chaque champ porte son interrupteur : allumé, éteint (valeur connue) ou vide (pointillés, mot gris)', () => {
    const { container } = rendre()
    const [procureur, sivera, sci] = rangs(container)
    const lu = (r: Element) => champs(r).map((c) => [
      etat(c), c.querySelector('[role="switch"]')!.getAttribute('aria-checked'),
      (c.querySelector('.rig-editions__saisie') as HTMLInputElement).value,
      c.querySelector('.rig-editions__saisie')!.getAttribute('placeholder'),
    ])
    expect(lu(procureur!)).toEqual([
      ['allume', 'true', '\\\\srv-print\\GREFFE-01', 'impression'], ['allume', 'true', '3801_PARQUET', 'coffre'],
      ['allume', 'true', 'parquet@justice.fr', 'courriel'],
      // « Pas de tribunal » est le choix « aucun » de RIG v2 : le champ est vide.
      ['vide', 'false', '', 'tribunal'],
    ])
    expect(lu(sivera!).slice(0, 3)).toEqual([
      ['eteint', 'false', '\\\\srv-print\\GREFFE-01', 'impression'], ['vide', 'false', '', 'coffre'],
      ['allume', 'true', 'b.sivera@greffe.fr', 'courriel'],
    ])
    expect(lu(sci!)[2]).toEqual(['eteint', 'false', 'compta@amitel.fr', 'courriel'])
  })

  it("l'interrupteur et la saisie remontent « editionModifier », à la place de la ligne dans le tableau du C#", () => {
    const { container, gestes } = rendre()
    const [procureur, , sci] = rangs(container)
    fireEvent.click(champs(procureur!)[2]!.querySelector('[role="switch"]')!)
    fireEvent.click(champs(sci!)[1]!.querySelector('[role="switch"]')!)
    fireEvent.input(champs(sci!)[2]!.querySelector('.rig-editions__saisie')!, { target: { value: 'compta@sci.fr' } })
    fireEvent.input(champs(procureur!)[3]!.querySelector('.rig-editions__saisie')!, { target: { value: '' } })
    // Les groupes comptent : le Procureur est la ligne 2, la SCI la ligne 5.
    expect(gestes()).toEqual([
      ['editionModifier', { ligne: 2, canal: 'mel', coche: false }],
      ['editionModifier', { ligne: 5, canal: 'cof', coche: true }],
      ['editionModifier', { ligne: 5, canal: 'mel', valeur: 'compta@sci.fr' }],
      ['editionModifier', { ligne: 2, canal: 'trib', valeur: '' }],
    ])
  })

  it("les exemplaires devant l'imprimante : un nombre part, un texte illisible reste à l'écran sans partir", () => {
    const { container, gestes } = rendre()
    const ex = rangs(container)[0]!.querySelector('.rig-editions__ex-saisie') as HTMLInputElement
    expect(ex.value).toBe('1')
    expect(ex.closest('.rig-editions__ex')!.textContent).toBe('×·')
    fireEvent.input(ex, { target: { value: '3' } })
    fireEvent.input(ex, { target: { value: 'a' } })
    expect(gestes()).toEqual([['editionModifier', { ligne: 2, canal: 'imp', exemplaires: 3 }]])
    expect(ex.value).toBe('a')
  })

  it("la case Impression : les réglages de RIG v2 en infobulle ; vide, elle n'a pas d'exemplaires", () => {
    const { container } = rendre([edition('X', 'Doc', { rectoVerso: true }), edition('Y', 'Doc', { imprimer: false, imprimante: '' })])
    const [x, y] = rangs(container)
    expect(champs(x!)[0]!.getAttribute('title')).toBe([
      'Exemplaires : 1', 'Imprimante : \\\\srv-print\\GREFFE-01', 'File ou imprimante : Production (PS)',
      'File différée : Production (PS)', 'Options : recto/verso',
    ].join('\n'))
    expect(etat(champs(y!)[0]!)).toBe('vide')
    expect(champs(y!)[0]!.querySelector('.rig-editions__ex')).toBeNull()
  })

  it('sans édition : le tableau le dit, sans en-tête', () => {
    const { container } = rendre([groupe('Processus : MPC', 0)])
    expect(container.querySelector('.rig-editions__tableau .rig-suivi__vide')!.textContent).toBe('Aucune édition sur ce dossier.')
    expect(container.querySelector('.rig-editions__rang--tete')).toBeNull()
    expect(container.querySelector('.rig-editions__intitule')!.textContent).toBe('Éditions')
  })
})

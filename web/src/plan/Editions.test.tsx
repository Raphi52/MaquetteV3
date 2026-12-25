import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EditionsDossier } from './Editions'
import type { ProprietesEditions } from './Editions'
import { auRepos, horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../test/feuille'
import type { DestinataireEdition, DetailEdition, DocumentAjoutable, GestePlan, LigneEdition, SuggestionsEditions } from './types'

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
    nouvelle: false, retiree: false, nonSupprimable: null,
  }
}
function edition(destinataire: string, document: string, autres: Partial<LigneEdition> = {}): LigneEdition {
  return {
    ...groupe(destinataire, 2), estGroupe: false, nomDocument: document, exemplaires: 1, imprimer: true,
    imprimante: '\\\\srv-print\\GREFFE-01', fileImprimante: 'Production (PS)', fileDifferee: 'Production (PS)',
    detail: { ...vide, designation: destinataire }, ...autres,
  }
}
// La forme de ArbreDemo.Editions (Metier/ArbreGed.cs) : processus, dossier d'edition, destinataires. Les trois recoivent le meme
// document : le tableau ne montre que les lignes du document choisi dans la liste (proposition 5 du /draft conv-2446).
const DOC = "Notification du jugement d'ouverture"
const editions: LigneEdition[] = [
  groupe('Processus : MPC', 0),
  groupe('004176 SCI DU PARC', 1),
  edition('Monsieur le Procureur', DOC, {
    coffreFort: true, envoiParMail: true, rectoVerso: true,
    detail: { ...vide, designation: 'Monsieur le Procureur de la Republique', adressePostale: 'Parquet\nPlace Firmin Gautier',
              coffreFort: '3801_PARQUET', courriel: 'parquet@justice.fr', tribunalDigital: 'Pas de tribunal', conserverPjOrigine: true },
  }),
  edition('Mme SIVERA Brigitte', DOC, {
    imprimer: false, envoiParMail: true, detail: { ...vide, designation: 'Madame SIVERA Brigitte', courriel: 'b.sivera@greffe.fr' },
  }),
  groupe('Facture du dossier', 1),
  // Un courriel connu du destinataire, mais le canal n'est pas coche ; un tribunal digital connu, non coche : sa colonne reste ouverte.
  edition('SCI DU PARC', DOC, { detail: { ...vide, designation: 'SCI DU PARC', courriel: 'compta@amitel.fr', tribunalDigital: 'TC GRENOBLE' } }),
]
// Un document par destinataire : les menus d'« Ajouter un destinataire » en proposent plusieurs.
const parDocument = editions.map((e, i) => e.estGroupe ? e
  : { ...e, nomDocument: ['Publicite Procureur : 1 LIR', 'Information par mail du JC', 'Facture : SCI DU PARC'][[2, 3, 5].indexOf(i)]! })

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
    expect([...panneau.children].map((e) => e.className)).toEqual(['rig-editions__barre rig-panneau'])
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

// CE QUE L'AGENT AVAIT CHANGE EST REVENU (plan-faba250a, lot 12) : le C# le dit, le panneau le montre partout, meme replie.
describe('Panneau des editions : la saisie revenue', () => {
  const reprise = 'Votre saisie du 23/12 à 3 h 10 est revenue, rien n’est envoyé.'
  it.each([['replie', true, false], ['deplie', false, false], ['en enveloppes', false, true]])('%s : elle est dite au-dessus de la barre, avec « Repartir à vide »', (_, replie, scene) => {
    if (scene) sessionStorage.setItem('rig-editions-enveloppes', 'oui')
    try {
      const { container, getByRole, gestes } = rendre(editions, replie, 360, { reprise })
      expect(container.querySelector('.rig-vged__editions--scene') !== null).toBe(scene)
      const bandeau = container.querySelector('.rig-proc__reprise')
      expect(bandeau?.textContent).toBe(reprise + 'Repartir à vide')
      expect(bandeau?.nextElementSibling).toBe(container.querySelector('.rig-editions__barre'))
      fireEvent.click(getByRole('button', { name: 'Repartir à vide' }))
      expect(gestes()).toEqual([['editionsRepartir', null]])
    } finally { sessionStorage.removeItem('rig-editions-enveloppes') }
  })

  it('rien de revenu : pas de bandeau', () => {
    expect(rendre(editions, true).container.querySelector('.rig-proc__reprise')).toBeNull()
  })
})

describe('Panneau des editions : deplie', () => {
  it('la poignee, le tableau, puis la barre TOUJOURS EN BAS ; sa bascule remonte « editionsReplier »', () => {
    const { container, gestes } = rendre(editions, false, 320)
    const panneau = container.querySelector('section')!
    expect(panneau.className).toBe('rig-vged__editions')
    expect(panneau.style.height).toBe('320px')
    expect([...panneau.children].map((e) => e.className))
      .toEqual(['rig-editions__poignee', 'rig-editions__panneau', 'rig-editions__barre rig-panneau'])
    const bascule = panneau.querySelector('.rig-editions__basculer')!
    expect(bascule.textContent).toBe('Éditions3')
    expect(bascule.getAttribute('aria-expanded')).toBe('true')
    expect(bascule.getAttribute('title')).toBe('Replier les éditions')
    fireEvent.click(bascule)
    expect(gestes()).toEqual([['editionsReplier', null]])
  })

  // LA BARRE : le seul bouton « Envoyer », au meme endroit replie comme deplie (demandes du 03 et du
  // 04/12/2026 : « Annuler » retire, « Valider » renomme « Envoyer »).
  const boutons = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__barre > .rig-editions__actions > button')] as HTMLButtonElement[]

  // Dans la vue du dossier, la barre est un panneau (portee .rig-panneau, 19/12/2026) : elle suit le reglage Panneaux.
  it.each([true, false])('replie=%s : la barre, derniere du panneau, porte le seul bouton Envoyer', (replie) => {
    const { container } = rendre(editions, replie)
    const panneau = container.querySelector('section')!
    expect(panneau.lastElementChild!.className).toBe('rig-editions__barre rig-panneau')
    expect(boutons(container).map((b) => [b.textContent, b.disabled, b.getAttribute('title')]))
      .toEqual([['Envoyer', false, 'Envoyer les éditions']])
    expect(container.querySelector('.rig-editions__annuler')).toBeNull()
  })

  it('montee dans une commande web (integre), la barre n\'est pas un panneau : celui de la commande la porte deja', () => {
    const { container } = rendre(editions, true, 360, { integre: true })
    expect(container.querySelector('section')!.lastElementChild!.className).toBe('rig-editions__barre')
  })

  it('Envoyer remonte « editionsValider »', () => {
    const { container, gestes } = rendre(editions, true)
    fireEvent.click(boutons(container)[0]!)
    expect(gestes()).toEqual([['editionsValider', null]])
  })

  it('une erreur bloque Envoyer, se compte dans la barre et se montre sur SON champ', () => {
    const erreurs = [{ ligne: 2, canal: 'mel', message: 'Le courriel (x) n\'est pas correct.' }]
    const { container } = rendre(editions, false, 360, { erreurs })
    const [envoyer] = boutons(container)
    expect(envoyer!.disabled).toBe(true)
    expect(envoyer!.getAttribute('title')).toBe("Corrigez les erreurs avant d'envoyer")
    const compte = container.querySelector('.rig-editions__erreurs')!
    expect([compte.textContent, compte.getAttribute('title')]).toEqual(['1 erreur', 'Le courriel (x) n\'est pas correct.'])
    const enFaute = [...container.querySelectorAll('.rig-editions__champ--erreur')]
    expect(enFaute).toHaveLength(1)
    expect(enFaute[0]!.querySelector('.rig-editions__saisie')!.getAttribute('aria-label')).toBe('Courriel : cible pour Monsieur le Procureur')
    expect(enFaute[0]!.getAttribute('title')).toBe('Le courriel (x) n\'est pas correct.')
  })

  it("l'avis d'Envoyer s'affiche dans la barre ; sans édition, Envoyer est éteint", () => {
    const { container } = rendre([groupe('Processus : MPC', 0)], true, 360, { avis: 'Non envoyé : test' })
    expect(container.querySelector('.rig-editions__avis[role="status"]')!.textContent).toBe('Non envoyé : test')
    expect(boutons(container)[0]!.disabled).toBe(true)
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
    // L'icone du canal, seule devant son nom, sans rond (maquette c3-5 du /draft conv-2446).
    expect(tete.querySelectorAll('.rig-editions__colonne > svg')).toHaveLength(4)
    expect(tete.querySelector('.rig-editions__rond')).toBeNull()
  })

  it('une ligne par édition du document, sans les groupes : destinataire (le document en titre), et le détail en infobulle', () => {
    const { container } = rendre()
    expect(container.querySelector('.rig-editions__entete .rig-editions__doc')!.textContent).toBe(DOC)
    expect(rangs(container).map((r) => [
      r.querySelector('.rig-editions__dest')!.textContent, r.querySelector('.rig-editions__qualite'), champs(r).length,
    ])).toEqual([
      ['Monsieur le Procureur', null, 4],
      ['Mme SIVERA Brigitte', null, 4],
      ['SCI DU PARC', null, 4],
    ])
    // Le destinataire d'OPE_DESTINATAIRE reste lisible : seuls ses champs renseignes, l'adresse sur une ligne.
    expect(rangs(container)[0]!.querySelector('.rig-editions__qui')!.getAttribute('title')).toBe([
      'Monsieur le Procureur', DOC, 'Désignation : Monsieur le Procureur de la Republique',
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

  // LES SUGGESTIONS (demande du 04/12/2026, « faut de l'autocomplete dans mon panel d'éditions ») : chaque champ
  // d'un canal ouvre la liste de son canal, que le C# remplit. Plus de <datalist> natif (« cet autocomplete est
  // super moche », 04/12/2026) : la liste de ChampSuggere, filtrée par la frappe, au clavier comme à la souris.
  // L'Impression et le Coffre-fort ont en plus le catalogue du greffe, que le bouton « Ajouter » ouvre (05/12/2026).
  const suggestions: SuggestionsEditions = {
    imp: ['\\\\srv-print\\GREFFE-01', 'IMP-GREFFE-02'], cof: ['3801_PARQUET'], mel: ['b.sivera@greffe.fr', 'parquet@justice.fr'], trib: [],
    catalogue: {
      imp: [{ valeur: '\\\\srv-print\\GREFFE-01', detail: '' }, { valeur: 'IMP-GREFFE-02', detail: '' }, { valeur: 'IMP-ACCUEIL', detail: '' }],
      cof: [{ valeur: '3801_ETUDE_MEYNET', detail: 'SCP Meynet et associés' }, { valeur: '3801_GRENOBLE_DDFIP', detail: "DDFIP de l'Isère · Trésor public" },
            { valeur: '3801_PARQUET', detail: 'Parquet du tribunal judiciaire' }],
    },
  }
  const liste = () => document.querySelector('.rig-suggestions[role="listbox"]')
  const menu = () => document.querySelector('.rig-suggestions--menu')
  // Les suggestions de la liste, sans son bouton « Ajouter » (bouton()).
  const options = () => [...(liste()?.querySelectorAll('[role="option"]:not(.rig-suggestions__pied)') ?? [])]
  const bouton = () => liste()?.querySelector('[role="option"].rig-suggestions__pied') ?? null
  const valeurs = () => options().map((o) => o.textContent)
  const entrees = () => [...(menu()?.querySelectorAll('[role="option"]') ?? [])]
  const recherche = () => menu()?.querySelector('input') ?? null
  const saisies = (r: Element) => champs(r).map((c) => c.querySelector('.rig-editions__saisie') as HTMLInputElement)

  it("chaque champ ouvre au clic les valeurs de son canal, les mêmes sur chaque ligne, sans l'historique du navigateur", () => {
    const { container } = rendre(editions, false, 360, { suggestions })
    const [procureur, sivera] = rangs(container)
    expect(container.querySelector('datalist')).toBeNull()
    // Le Tribunal digital, sans valeur ni catalogue, est un champ ordinaire ; aucun n'a l'historique du navigateur.
    expect(saisies(procureur!).map((s) => [s.getAttribute('role'), s.getAttribute('autocomplete'), s.getAttribute('list')]))
      .toEqual([['combobox', 'off', null], ['combobox', 'off', null], ['combobox', 'off', null], [null, 'off', null]])
    const ouvrir = (s: HTMLInputElement) => {
      fireEvent.click(s)
      const vues = liste() ? valeurs() : null
      fireEvent.blur(s)
      return vues
    }
    expect(saisies(procureur!).map(ouvrir)).toEqual([suggestions.imp, suggestions.cof, suggestions.mel, null])
    expect(saisies(sivera!).map(ouvrir)).toEqual([suggestions.imp, suggestions.cof, suggestions.mel, null])
    // Les exemplaires n'ont pas de liste.
    expect((procureur!.querySelector('.rig-editions__ex-saisie') as HTMLInputElement).getAttribute('role')).toBeNull()
  })

  it('au clic, la valeur du champ est cochée et choisie dans la liste', () => {
    const { container } = rendre(editions, false, 360, { suggestions })
    const mel = saisies(rangs(container)[0]!)[2]!
    fireEvent.click(mel)
    const [sivera, parquet] = options()
    expect([mel.getAttribute('aria-expanded'), mel.getAttribute('aria-activedescendant')]).toEqual(['true', parquet!.id])
    expect([sivera!.getAttribute('aria-selected'), parquet!.getAttribute('aria-selected')]).toEqual(['false', 'true'])
    expect(parquet!.classList.contains('rig-suggestions__option--courante')).toBe(true)
    expect(parquet!.querySelector('.rig-suggestions__coche')).not.toBeNull()
    expect(sivera!.querySelector('.rig-suggestions__coche')).toBeNull()
    // Un second clic referme la liste.
    fireEvent.click(mel)
    expect([liste(), mel.getAttribute('aria-expanded')]).toEqual([null, 'false'])
  })

  it('la frappe filtre la liste, la partie tapée en gras ; Entrée ou un clic remonte la valeur, comme une frappe', () => {
    const { container, gestes } = rendre(editions, false, 360, { suggestions })
    const mel = saisies(rangs(container)[1]!)[2]!
    fireEvent.focus(mel)
    fireEvent.input(mel, { target: { value: 'PARQ' } })
    expect(valeurs()).toEqual(['parquet@justice.fr'])
    expect(liste()!.querySelector('b')!.textContent).toBe('parq')
    // Rien n'est choisi pendant la frappe : Entree garde ce qu'on a tape.
    expect(mel.getAttribute('aria-activedescendant')).toBeNull()
    fireEvent.keyDown(mel, { key: 'ArrowDown' })
    expect(mel.getAttribute('aria-activedescendant')).toBe(options()[0]!.id)
    expect(fireEvent.keyDown(mel, { key: 'Enter' })).toBe(false)
    expect([liste(), mel.value]).toEqual([null, 'parquet@justice.fr'])
    // Au clic dans le champ, toutes les valeurs ; un clic sur l'une la prend.
    fireEvent.click(mel)
    expect(valeurs()).toEqual(suggestions.mel)
    fireEvent.click(options()[0]!)
    expect([liste(), mel.value]).toEqual([null, 'b.sivera@greffe.fr'])
    expect(gestes()).toEqual([
      ['editionModifier', { ligne: 3, canal: 'mel', valeur: 'PARQ' }],
      ['editionModifier', { ligne: 3, canal: 'mel', valeur: 'parquet@justice.fr' }],
      ['editionModifier', { ligne: 3, canal: 'mel', valeur: 'b.sivera@greffe.fr' }],
    ])
  })

  it("les flèches parcourent la liste en boucle ; Échap la ferme sans fermer l'affaire, Tab sans rien prendre", () => {
    const { container, gestes } = rendre(editions, false, 360, { suggestions })
    const mel = saisies(rangs(container)[1]!)[2]!
    fireEvent.focus(mel)
    // Fleche bas ouvre la liste sur la valeur du champ (la premiere), puis descend et revient en haut.
    fireEvent.keyDown(mel, { key: 'ArrowDown' })
    const choisie = () => options().findIndex((o) => o.getAttribute('aria-selected') === 'true')
    expect([valeurs(), choisie()]).toEqual([suggestions.mel, 0])
    fireEvent.keyDown(mel, { key: 'ArrowDown' })
    expect(choisie()).toBe(1)
    fireEvent.keyDown(mel, { key: 'ArrowDown' })
    expect(choisie()).toBe(0)
    fireEvent.keyDown(mel, { key: 'ArrowUp' })
    expect(choisie()).toBe(1)
    // Echap est traitee (ecouterEchap la laisse alors passer) ; liste fermee, Echap repart vers l'affaire.
    expect(fireEvent.keyDown(mel, { key: 'Escape' })).toBe(false)
    expect(liste()).toBeNull()
    expect(fireEvent.keyDown(mel, { key: 'Escape' })).toBe(true)
    fireEvent.keyDown(mel, { key: 'ArrowUp' })
    expect(liste()).not.toBeNull()
    fireEvent.keyDown(mel, { key: 'Tab' })
    expect(liste()).toBeNull()
    expect(gestes()).toEqual([])
  })

  // LE BOUTON « AJOUTER » (demande du 05/12/2026 : « un bouton en bas de liste du drop down avec un bouton ajouter qui ouvrait
  // un menu qui permettait de trouver notre imprimante ou notre coffre fort existant ») : la liste de l'Impression et du
  // Coffre-fort finit par lui ; il ouvre le menu du catalogue du greffe, avec sa recherche. L'entree choisie va dans le champ, et
  // le C# retient (« editionAjouterValeur ») celle que la liste n'avait pas.
  it("l'Impression et le Coffre-fort finissent leur liste par le bouton « Ajouter » ; le courriel n'en a pas, ni une valeur libre", () => {
    const { container } = rendre(editions, false, 360, { suggestions })
    const [imp, cof, mel] = saisies(rangs(container)[0]!)
    fireEvent.click(imp!)
    expect([valeurs(), bouton()!.textContent]).toEqual([suggestions.imp, 'Ajouter une imprimante…'])
    expect(bouton()!.classList.contains('rig-suggestions__pied--apres')).toBe(true)
    fireEvent.blur(imp!)
    fireEvent.click(cof!)
    expect(bouton()!.textContent).toBe('Ajouter un coffre-fort…')
    // Une frappe qu'aucune valeur ne porte : la liste n'a plus que le bouton, sans filet au-dessus, et plus de ligne « Ajouter « frappe » ».
    fireEvent.input(cof!, { target: { value: 'ddfip' } })
    expect([valeurs(), bouton()!.textContent, bouton()!.classList.contains('rig-suggestions__pied--apres')])
      .toEqual([[], 'Ajouter un coffre-fort…', false])
    fireEvent.blur(cof!)
    fireEvent.click(mel!)
    expect([valeurs(), bouton()]).toEqual([suggestions.mel, null])
    fireEvent.input(mel!, { target: { value: 'nouveau@greffe.fr' } })
    expect(liste()).toBeNull()
  })

  it('le bouton ouvre le menu du greffe sur la frappe ; sa recherche trouve aussi le titulaire ; choisir une entrée la met dans le champ et la retient', () => {
    const { container, gestes } = rendre(editions, false, 360, { suggestions })
    const cof = saisies(rangs(container)[1]!)[1]!
    fireEvent.focus(cof)
    fireEvent.input(cof, { target: { value: 'ddfip' } })
    // Au clavier : fleche bas choisit le bouton, Entree ouvre le menu, qui prend le focus dans sa recherche.
    fireEvent.keyDown(cof, { key: 'ArrowDown' })
    expect([cof.getAttribute('aria-activedescendant'), bouton()!.getAttribute('aria-selected')]).toEqual([bouton()!.id, 'true'])
    expect(fireEvent.keyDown(cof, { key: 'Enter' })).toBe(false)
    expect([liste(), menu()!.getAttribute('role'), menu()!.getAttribute('aria-label')]).toEqual([null, 'dialog', 'Coffres-forts du greffe'])
    expect(menu()!.querySelector('.rig-suggestions__compte')!.textContent).toBe('3')
    expect([recherche()!.value, document.activeElement]).toEqual(['ddfip', recherche()])
    expect(entrees().map((e) => e.querySelector('.rig-suggestions__valeur')!.textContent)).toEqual(['3801_GRENOBLE_DDFIP'])
    expect(entrees()[0]!.querySelector('.rig-suggestions__detail')!.textContent).toBe("DDFIP de l'Isère · Trésor public")
    // Le titulaire se cherche aussi, sans casse ni accents ; rien de trouve, le menu le dit.
    fireEvent.change(recherche()!, { target: { value: 'ASSOCIES' } })
    expect(entrees().map((e) => e.querySelector('.rig-suggestions__valeur')!.textContent)).toEqual(['3801_ETUDE_MEYNET'])
    expect(entrees()[0]!.querySelector('.rig-suggestions__detail b')!.textContent).toBe('associés')
    fireEvent.change(recherche()!, { target: { value: 'xyz' } })
    expect([entrees(), menu()!.querySelector('.rig-suggestions__aucun')!.textContent]).toEqual([[], 'Aucun résultat pour « xyz »'])
    // Une seule entree trouvee : Entree la prend. Le menu se ferme, le focus revient au champ.
    fireEvent.change(recherche()!, { target: { value: 'meynet' } })
    expect(fireEvent.keyDown(recherche()!, { key: 'Enter' })).toBe(false)
    expect([menu(), liste(), cof.value, document.activeElement]).toEqual([null, null, '3801_ETUDE_MEYNET', cof])
    expect(gestes()).toEqual([
      ['editionModifier', { ligne: 3, canal: 'cof', valeur: 'ddfip' }],
      ['editionModifier', { ligne: 3, canal: 'cof', valeur: '3801_ETUDE_MEYNET' }],
      ['editionAjouterValeur', { canal: 'cof', valeur: '3801_ETUDE_MEYNET' }],
    ])
  })

  // RIEN N'EST TU (demande du 09/12/2026 : « faut que l'utilisateur voit son imprimante dans la liste mais en rouge avec un message
  // qui dit pourquoi c'est pas joignable ») : une imprimante qui ne marchera pas se montre sous son groupe, en rouge, sa raison
  // dessous ; ni le clic ni Entree ne la prennent.
  it('une imprimante écartée se voit en rouge avec sa raison, sous son groupe, et ne se choisit pas', () => {
    const raison = 'Inconnue de RIG pour ce greffe : installée sur ce poste seulement.'
    const avecEcart: SuggestionsEditions = {
      ...suggestions,
      catalogue: {
        ...suggestions.catalogue,
        imp: [{ valeur: 'IMP-GREFFE-02', detail: '', groupe: 'Imprimantes du greffe', ecart: null },
              { valeur: '\\\\srv-print\\HP 5e', detail: '', groupe: 'Installées sur ce poste', ecart: raison }],
      },
    }
    const { container, gestes } = rendre(editions, false, 360, { suggestions: avecEcart })
    const imp = saisies(rangs(container)[0]!)[0]!
    fireEvent.click(imp)
    fireEvent.click(bouton()!)
    expect([...menu()!.querySelectorAll('.rig-suggestions__groupe')].map((g) => g.textContent))
      .toEqual(['Imprimantes du greffe', 'Installées sur ce poste'])
    const rouge = entrees()[1]!
    expect([rouge.classList.contains('rig-suggestions__entree--alerte'), rouge.getAttribute('aria-disabled'),
            rouge.querySelector('.rig-suggestions__alerte')?.textContent, rouge.querySelector('.rig-suggestions__deja')])
      .toEqual([true, 'true', raison, null])
    expect(entrees()[0]!.classList.contains('rig-suggestions__entree--alerte')).toBe(false)
    const avant = gestes().length
    fireEvent.click(rouge)
    fireEvent.change(recherche()!, { target: { value: 'hp 5e' } })
    expect(fireEvent.keyDown(recherche()!, { key: 'Enter' })).toBe(false)
    expect([menu() !== null, imp.value === '\\\\srv-print\\HP 5e', gestes().length]).toEqual([true, false, avant])
  })

  it("une entrée déjà dans la liste est marquée et ne se retient pas ; Échap referme le menu, sa flèche revient à la liste", () => {
    const { container, gestes } = rendre(editions, false, 360, { suggestions })
    const imp = saisies(rangs(container)[0]!)[0]!
    fireEvent.click(imp)
    fireEvent.click(bouton()!)
    expect([recherche()!.value, recherche()!.getAttribute('placeholder')]).toEqual(['', 'Rechercher une imprimante'])
    expect(entrees().map((e) => [e.querySelector('.rig-suggestions__valeur')!.textContent, e.querySelector('.rig-suggestions__deja')?.textContent ?? null]))
      .toEqual([['\\\\srv-print\\GREFFE-01', 'Dans la liste'], ['IMP-GREFFE-02', 'Dans la liste'], ['IMP-ACCUEIL', null]])
    // Les fleches parcourent les entrees ; un clic sur une entree deja proposee la prend sans la retenir.
    fireEvent.keyDown(recherche()!, { key: 'ArrowDown' })
    fireEvent.keyDown(recherche()!, { key: 'ArrowDown' })
    expect(recherche()!.getAttribute('aria-activedescendant')).toBe(entrees()[1]!.id)
    fireEvent.click(entrees()[1]!)
    expect([menu(), imp.value]).toEqual([null, 'IMP-GREFFE-02'])
    // Echap dans la recherche : traitee (l'affaire reste ouverte), menu ferme, focus au champ.
    fireEvent.click(imp)
    fireEvent.click(bouton()!)
    expect(fireEvent.keyDown(recherche()!, { key: 'Escape' })).toBe(false)
    expect([menu(), liste(), document.activeElement]).toEqual([null, null, imp])
    // La fleche du menu revient a la liste.
    fireEvent.click(imp)
    fireEvent.click(bouton()!)
    fireEvent.click(menu()!.querySelector('.rig-suggestions__retour')!)
    expect([menu(), valeurs()]).toEqual([null, suggestions.imp])
    expect(gestes()).toEqual([['editionModifier', { ligne: 2, canal: 'imp', valeur: 'IMP-GREFFE-02' }]])
  })

  // LE MENU S'OUVRE DU COTE DE LA LISTE (demande du 05/12/2026 : « la popup est tjrs au dessus mais elle doit etre du meme cote
  // que la popup ou ya le bouton pour ajouter ») : une liste ouverte sous la case laisse son menu dessous, plus court s'il le
  // faut (ses entrees defilent) ; il ne passe de l'autre cote que si ce cote-la ne lui laisse pas de quoi montrer une entree.
  it('le menu s\'ouvre du même côté que la liste qui porte le bouton, même plus court ; trop serré, il passe de l\'autre côté', () => {
    // La case a 570 px du haut d'une fenetre de 768 px : 190 px dessous, assez pour la liste (2 lignes), pas pour un menu entier.
    const cadre = (haut: number) => vi.spyOn(Element.prototype, 'getBoundingClientRect').mockReturnValue(
      { top: haut, bottom: haut + 30, left: 100, right: 300, width: 200, height: 30, x: 100, y: haut, toJSON: () => ({}) })
    const place = (el: Element | null) => {
      const s = (el as HTMLElement).style
      return { top: s.top, bottom: s.bottom, maxHeight: s.maxHeight }
    }
    expect(window.innerHeight).toBe(768)
    const espion = cadre(540)
    try {
      const { container } = rendre(editions, false, 360, { suggestions })
      const cof = saisies(rangs(container)[1]!)[1]!
      fireEvent.click(cof)
      expect(place(liste())).toEqual({ top: '574px', bottom: '', maxHeight: '190px' })
      fireEvent.click(bouton()!)
      expect(place(menu())).toEqual({ top: '574px', bottom: '', maxHeight: '190px' })
      // Revenu a la liste puis rouvert : toujours dessous.
      fireEvent.click(menu()!.querySelector('.rig-suggestions__retour')!)
      expect(place(liste())).toEqual({ top: '574px', bottom: '', maxHeight: '190px' })
      fireEvent.blur(cof)
      // La case tout en bas : 80 px dessous, assez pour la liste mais pas pour le menu, qui passe au-dessus (votre place, 650 px).
      espion.mockReturnValue({ top: 650, bottom: 680, left: 100, right: 300, width: 200, height: 30, x: 100, y: 650, toJSON: () => ({}) })
      fireEvent.click(cof)
      expect(place(liste())).toEqual({ top: '684px', bottom: '', maxHeight: '80px' })
      fireEvent.click(bouton()!)
      expect(place(menu())).toEqual({ top: '', bottom: '122px', maxHeight: '340px' })
    } finally {
      espion.mockRestore()
    }
  })

  it("choisir une suggestion remonte la valeur, comme une frappe ; un champ figé n'en propose pas, ni de bouton « Ajouter »", () => {
    const figees = [{ ligne: 2, canal: 'cof', cibleSeule: false, motif: 'Non modifiable dans la phase « 4 - Impression ».' }]
    const { container, gestes } = rendre(editions, false, 360, { suggestions, figees })
    const [procureur, sivera] = rangs(container)
    const fige = saisies(procureur!)[1]!
    expect(fige.getAttribute('role')).toBeNull()
    fireEvent.click(fige)
    fireEvent.keyDown(fige, { key: 'ArrowDown' })
    expect([liste(), menu()]).toEqual([null, null])
    fireEvent.input(saisies(sivera!)[1]!, { target: { value: '3801_PARQUET' } })
    expect(gestes()).toEqual([['editionModifier', { ligne: 3, canal: 'cof', valeur: '3801_PARQUET' }]])
  })

  // LA FILE DES EDITIONS DE LA BASE (plan-8b84ee34, lot 3) : le C# dit ce que montre un tableau vide
  // et quelles cases sont figees ; le panneau les rend.
  it("sans édition en attente : le tableau dit ce que le C# lui donne", () => {
    const { container } = rendre([], false, 360, { vide: 'Aucune édition en attente' })
    expect(container.querySelector('.rig-editions__tableau .rig-suivi__vide')!.textContent).toBe('Aucune édition en attente')
  })

  // Lot 29 du plan-9ec7f16d : l'annuaire branche, la case se coche et la nature se choisit ; son SIREN ne se tape pas.
  it("le Tribunal digital coché : la nature du document se choisit parmi celles du greffe", () => {
    const natures = [{ valeur: 'ORDO_JC', detail: 'Ordonnance Juge Commissaire' }, { valeur: 'JUGEMENT', detail: 'Jugement' }]
    const coche = editions.map((e, i) => (i === 2 ? { ...e, tribunalDigital: true } : e))
    const figees = [{ ligne: 2, canal: 'trib', cibleSeule: true, motif: "Vient de l'annuaire." }]
    const { container, gestes } = rendre(coche, false, 360, { figees, suggestions: { imp: [], cof: [], mel: [], trib: [], catalogue: { imp: [], cof: [] }, natures } })
    const trib = champs(rangs(container)[0]!)[3]!
    const choix = trib.querySelector('select') as HTMLSelectElement
    expect([choix.getAttribute('aria-label')!.startsWith('Nature au Tribunal digital pour '), choix.disabled, choix.value]).toEqual([true, false, ''])
    expect([...choix.options].map((o) => o.textContent)).toEqual(['nature…', 'ORDO_JC — Ordonnance Juge Commissaire', 'JUGEMENT — Jugement'])
    expect([(trib.querySelector('[role="switch"]') as HTMLButtonElement).disabled, (trib.querySelector('.rig-editions__saisie') as HTMLInputElement).readOnly]).toEqual([false, true])
    fireEvent.change(choix, { target: { value: 'ORDO_JC' } })
    expect(gestes()).toEqual([['editionModifier', { ligne: 2, canal: 'trib', modele: 'ORDO_JC' }]])
    // Jumeau : sans annuaire (aucune nature), pas de liste.
    expect(rendre(coche, false, 360, {}).container.querySelector('select[aria-label^="Nature"]')).toBeNull()
  })

  it("une case figée : interrupteur et champs inertes, le motif en infobulle ; une cible seule figée garde son interrupteur", () => {
    const figees = [
      { ligne: 2, canal: 'trib', cibleSeule: false, motif: 'Le Tribunal digital ne se coche pas sur une édition déjà en file.' },
      { ligne: 2, canal: 'imp', cibleSeule: true, motif: "Déjà dans le groupe d'impression 12." },
    ]
    const { container, gestes } = rendre(editions, false, 360, { figees })
    const [procureur, sivera] = rangs(container)
    const [imp, , mel, trib] = champs(procureur!)
    // Le Tribunal digital, fige en entier : pale, interrupteur eteint au clic, champ en lecture seule.
    expect(trib!.classList.contains('rig-editions__champ--fige')).toBe(true)
    expect(trib!.getAttribute('title')).toBe('Le Tribunal digital ne se coche pas sur une édition déjà en file.')
    const interTrib = trib!.querySelector('[role="switch"]') as HTMLButtonElement
    expect([interTrib.disabled, (trib!.querySelector('.rig-editions__saisie') as HTMLInputElement).readOnly]).toEqual([true, true])
    fireEvent.click(interTrib)
    // L'imprimante seule figee : la case garde son allure et son interrupteur, les exemplaires restent libres.
    expect(imp!.classList.contains('rig-editions__champ--fige')).toBe(false)
    expect(imp!.getAttribute('title')!.split('\n')[0]).toBe("Déjà dans le groupe d'impression 12.")
    expect([(imp!.querySelector('[role="switch"]') as HTMLButtonElement).disabled,
            (imp!.querySelector('.rig-editions__saisie') as HTMLInputElement).readOnly,
            (imp!.querySelector('.rig-editions__ex-saisie') as HTMLInputElement).readOnly]).toEqual([false, true, false])
    fireEvent.click(imp!.querySelector('[role="switch"]')!)
    // Jumeaux : une case non figee de la meme ligne, et la meme case d'une autre ligne, restent libres.
    fireEvent.click(mel!.querySelector('[role="switch"]')!)
    fireEvent.click(champs(sivera!)[3]!.querySelector('[role="switch"]')!)
    expect(gestes()).toEqual([
      ['editionModifier', { ligne: 2, canal: 'imp', coche: false }],
      ['editionModifier', { ligne: 2, canal: 'mel', coche: false }],
      ['editionModifier', { ligne: 3, canal: 'trib', coche: true }],
    ])
  })

  // LE MODELE DU COURRIEL (demande du 10/12/2026, conv-2444 : un courriel coche sans modele etait refuse par le serveur, et rien ne
  // permettait d'en choisir un) : apres l'adresse d'un courriel qui part, la liste des modeles du greffe que le C# rend.
  it("un courriel qui part porte la liste des modèles du greffe ; choisir remonte le modèle sans toucher à l'interrupteur", () => {
    const modeles = [{ valeur: 'Info JC ouverture PC', detail: 'Info JC ouverture PC' }, { valeur: 'PREV', detail: 'Envoi en prévention' }]
    const avecModele = editions.map((e) => e.destinataire === 'Monsieur le Procureur' ? { ...e, detail: { ...e.detail!, modeleCourriel: 'Jugement' } } : e)
    const figees = [{ ligne: 3, canal: 'mel', cibleSeule: false, motif: 'Non modifiable dans la phase « 4 - Impression ».' }]
    const { container, gestes } = rendre(avecModele, false, 360, { suggestions: { ...suggestions, modeles }, figees })
    const [procureur, sivera, facture] = rangs(container)
    const modele = (r: Element) => r.querySelector('.rig-editions__modele') as HTMLSelectElement | null
    // Le Procureur : son modele, que la liste du greffe n'a plus, reste propose ; un libelle different du type le suit.
    expect(modele(procureur!)!.value).toBe('Jugement')
    expect([...modele(procureur!)!.options].map((o) => o.textContent))
      .toEqual(['modèle…', 'Info JC ouverture PC', 'PREV — Envoi en prévention', 'Jugement'])
    // SIVERA : courriel coche sans modele, « modèle… » en gris ; sa case figee rend la liste inerte.
    expect([modele(sivera!)!.value, modele(sivera!)!.classList.contains('rig-editions__modele--vide'), modele(sivera!)!.disabled])
      .toEqual(['', true, true])
    // La facture : courriel connu mais non coche, sans modele -- pas de liste.
    expect(modele(facture!)).toBeNull()
    fireEvent.change(modele(procureur!)!, { target: { value: 'PREV' } })
    expect(gestes()).toEqual([['editionModifier', { ligne: 2, canal: 'mel', modele: 'PREV' }]])
  })
})

// AJOUTER ET RETIRER UN DESTINATAIRE (demande du 05/12/2026, « faut pouvoir ajouter et supprimer un destinataire aussi »,
// plan-b3b4f134 lot 1). RIG v2 (PROC_TABLEAU_LOT3, TreeviewEditions.cs) : « Ajouter un destinataire pour cette edition » ouvre
// OPE_ChoixDestinataire -- les destinataires de la source, puis les institutionnels, avec une recherche -- et la nouvelle
// edition reprend le DOCUMENT d'une edition du tableau. Ici, un bouton sous le tableau ouvre le menu des destinataires (celui
// de ChampSuggere : MenuRecherche), puis celui du document si l'affaire en a plusieurs. Une corbeille par ligne ; une ligne
// retiree reste barree avec « Retablir » ; une ligne ajoutee porte « nouvelle ». Le C# tient tout (tests/PlanTravailCheck).
// fix-ok: pas un correctif -- tests nouveaux de l'ajout et du retrait d'un destinataire, poses en plusieurs pas.
describe('Panneau des editions : ajouter et retirer un destinataire', () => {
  const adresse = (a: string) => ({ ...vide, adressePostale: a })
  const destinataires: DestinataireEdition[] = [
    { id: 'DIR', nom: 'M. MARTIN Paul (Dirigeant)', institutionnel: false, detail: adresse('3 rue des Alpes\n38000 GRENOBLE') },
    { id: 'JC', nom: 'Mme SIVERA Brigitte', institutionnel: false, detail: { ...vide, attentionDe: 'Juge commissaire' } },
    { id: 'URSSAF', nom: 'URSSAF Rhône-Alpes (Organisme social)', institutionnel: true, detail: adresse('6 rue du 19 Mars 1962\n38000 GRENOBLE') },
  ]
  const bouton = () => document.querySelector('.rig-editions__ajouter') as HTMLButtonElement | null
  const menu = () => document.querySelector('.rig-suggestions--menu')
  const recherche = () => menu()?.querySelector('input') ?? null
  const entrees = () => [...(menu()?.querySelectorAll('[role="option"]') ?? [])]
  const lues = () => entrees().map((e) => [
    e.querySelector('.rig-suggestions__valeur')!.textContent, e.querySelector('.rig-suggestions__detail')?.textContent ?? null,
    e.querySelector('.rig-suggestions__deja')?.textContent ?? null,
  ])
  const groupes = () => [...(menu()?.querySelectorAll('.rig-suggestions__groupe') ?? [])].map((g) => g.textContent)
  const rangs = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__rang:not(.rig-editions__rang--tete)')]

  it('le bouton « Ajouter un destinataire », SOUS le tableau, ouvre le menu : sa recherche, les destinataires du dossier puis les institutionnels', () => {
    const { container } = rendre(parDocument, false, 360, { destinataires })
    const tableau = container.querySelector('.rig-editions__tableau')!
    // Tout en bas du tableau, comme la derniere ligne (demande du 05/12/2026) : plus colle en bas de la fenetre.
    expect([tableau.lastElementChild!.className, tableau.lastElementChild!.firstElementChild]).toEqual(['rig-editions__pied', bouton()])
    const css = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')
    const pied = /(?:^|\n)\.rig-editions__pied\s*\{([^}]*)\}/.exec(css)?.[1] ?? ''
    expect(pied).not.toMatch(/\bposition\s*:\s*sticky\b/)
    expect(pied).toMatch(/\bmin-height\s*:\s*48px\b/)
    expect(pied).toMatch(/\bborder-top\s*:\s*1px solid var\(--rig-bord-faible\)/)
    expect([bouton()!.textContent, bouton()!.getAttribute('aria-haspopup'), bouton()!.getAttribute('aria-expanded')])
      .toEqual(['Ajouter un destinataire', 'dialog', 'false'])
    expect(bouton()!.querySelector('svg')).not.toBeNull()
    fireEvent.click(bouton()!)
    expect([menu()!.getAttribute('role'), menu()!.getAttribute('aria-label'), bouton()!.getAttribute('aria-expanded')])
      .toEqual(['dialog', 'Ajouter un destinataire', 'true'])
    // Le premier menu n'a nulle part ou revenir : pas de fleche ; son nombre, sa recherche qui prend le focus.
    expect([menu()!.querySelector('.rig-suggestions__retour'), menu()!.querySelector('.rig-suggestions__compte')!.textContent]).toEqual([null, '3'])
    expect([recherche()!.getAttribute('placeholder'), document.activeElement]).toEqual(['Rechercher un nom, une adresse ou une fonction', recherche()])
    // Le nom, puis l'adresse sur une ligne ; sans adresse, la fonction (« à l'attention de »).
    expect(groupes()).toEqual(['Destinataires du dossier', 'Destinataires institutionnels'])
    expect(lues()).toEqual([
      ['M. MARTIN Paul (Dirigeant)', '3 rue des Alpes, 38000 GRENOBLE', null],
      // Elle recoit deja une edition, mais pas toutes : elle reste proposee.
      ['Mme SIVERA Brigitte', 'Juge commissaire', null],
      ['URSSAF Rhône-Alpes (Organisme social)', '6 rue du 19 Mars 1962, 38000 GRENOBLE', null],
    ])
    // La recherche, sans casse ni accents, porte sur le nom et le detail ; les groupes vides disparaissent.
    fireEvent.change(recherche()!, { target: { value: 'rhone' } })
    expect([lues().map((l) => l[0]), groupes()]).toEqual([['URSSAF Rhône-Alpes (Organisme social)'], ['Destinataires institutionnels']])
    fireEvent.change(recherche()!, { target: { value: 'GRENOBLE' } })
    expect(lues().map((l) => l[0])).toEqual(['M. MARTIN Paul (Dirigeant)', 'URSSAF Rhône-Alpes (Organisme social)'])
    // Le bouton referme le menu ; Echap aussi, et rend le focus au bouton.
    fireEvent.click(bouton()!)
    expect(menu()).toBeNull()
    fireEvent.click(bouton()!)
    expect(fireEvent.keyDown(recherche()!, { key: 'Escape' })).toBe(false)
    expect([menu(), document.activeElement]).toEqual([null, bouton()])
  })

  it("choisir un destinataire, puis son document quand l'affaire en a plusieurs, remonte « editionAjouterDestinataire »", () => {
    const { gestes } = rendre(parDocument, false, 360, { destinataires })
    fireEvent.click(bouton()!)
    fireEvent.click(entrees()[0]!)
    // Le second menu : le document, avec sa fleche de retour ; chaque document dit combien de destinataires il a deja.
    expect([menu()!.getAttribute('aria-label'), menu()!.querySelector('.rig-suggestions__compte')!.textContent, recherche()!.value])
      .toEqual(['Document pour M. MARTIN Paul (Dirigeant)', '3', ''])
    expect(lues()).toEqual([
      ['Publicite Procureur : 1 LIR', '1 destinataire', null],
      ['Information par mail du JC', '1 destinataire', null],
      ['Facture : SCI DU PARC', '1 destinataire', null],
    ])
    expect(gestes()).toEqual([])
    // La fleche revient aux destinataires.
    fireEvent.click(menu()!.querySelector('.rig-suggestions__retour')!)
    expect([menu()!.getAttribute('aria-label'), lues().length]).toEqual(['Ajouter un destinataire', 3])
    // Au clavier : la recherche trouve le destinataire, Entree le prend, puis le document.
    fireEvent.change(recherche()!, { target: { value: 'urssaf' } })
    expect(fireEvent.keyDown(recherche()!, { key: 'Enter' })).toBe(false)
    fireEvent.change(recherche()!, { target: { value: 'facture' } })
    fireEvent.keyDown(recherche()!, { key: 'Enter' })
    expect([menu(), document.activeElement]).toEqual([null, bouton()])
    expect(gestes()).toEqual([['editionAjouterDestinataire', { destinataire: 'URSSAF', document: 'Facture : SCI DU PARC' }]])
  })

  it("un seul document : choisir le destinataire l'ajoute ; un document qu'il reçoit déjà est marqué et ne se choisit pas", () => {
    const unSeul = [edition('Mme SIVERA Brigitte', 'Doc unique'), edition('Monsieur le Procureur', 'Doc unique')]
    const r1 = rendre(unSeul, false, 360, { destinataires })
    fireEvent.click(bouton()!)
    // Elle recoit deja l'unique document : marquee, et le clic ne fait rien.
    expect(lues()[1]).toEqual(['Mme SIVERA Brigitte', 'Juge commissaire', 'Déjà destinataire'])
    fireEvent.click(entrees()[1]!)
    expect(menu()).not.toBeNull()
    fireEvent.click(entrees()[2]!)
    expect([menu(), r1.gestes()]).toEqual([null, [['editionAjouterDestinataire', { destinataire: 'URSSAF', document: 'Doc unique' }]]])
    r1.unmount()
    // Deux documents, dont un qu'elle recoit : le second menu le marque, et seul l'autre se choisit.
    const r2 = rendre(parDocument, false, 360, { destinataires })
    fireEvent.click(bouton()!)
    fireEvent.click(entrees()[1]!)
    expect(lues()[1]).toEqual(['Information par mail du JC', '1 destinataire', 'Déjà destinataire'])
    fireEvent.click(entrees()[1]!)
    expect(r2.gestes()).toEqual([])
    fireEvent.click(entrees()[0]!)
    expect(r2.gestes()).toEqual([['editionAjouterDestinataire', { destinataire: 'JC', document: 'Publicite Procureur : 1 LIR' }]])
  })

  // plan-b3b4f134 lot 4 : pour une affaire de la base, les documents de la source que lit le serveur (DocumentsProposables,
  // OPE_ChoixEdition de RIG v2) suivent ceux du tableau ; celui que le tableau porte deja n'est pas repete.
  it("pour une affaire de la base, les autres documents lus suivent ceux du tableau et partent avec leur code", () => {
    const documents: DocumentAjoutable[] = [
      { code: 'CERT_INSC', libelle: "Certificat d'inscription" },
      { code: 'FACT', libelle: ' facture : sci du parc' },
    ]
    const { gestes } = rendre(parDocument, false, 360, { destinataires, documents })
    fireEvent.click(bouton()!)
    fireEvent.click(entrees()[0]!)
    expect(menu()!.querySelector('.rig-suggestions__compte')!.textContent).toBe('4')
    expect(groupes()).toEqual(['Documents du tableau', "Autres documents de l'affaire"])
    expect(lues()).toEqual([
      ['Publicite Procureur : 1 LIR', '1 destinataire', null],
      ['Information par mail du JC', '1 destinataire', null],
      ['Facture : SCI DU PARC', '1 destinataire', null],
      ["Certificat d'inscription", 'CERT_INSC', null],
    ])
    // La recherche trouve un document lu par son code, comme « Code / Libellé » de RIG v2.
    fireEvent.change(recherche()!, { target: { value: 'cert_insc' } })
    expect(lues().map((l) => l[0])).toEqual(["Certificat d'inscription"])
    fireEvent.change(recherche()!, { target: { value: '' } })
    fireEvent.click(entrees()[2]!)
    fireEvent.click(bouton()!)
    fireEvent.click(entrees()[0]!)
    fireEvent.click(entrees()[3]!)
    expect(gestes()).toEqual([
      ['editionAjouterDestinataire', { destinataire: 'DIR', document: 'Facture : SCI DU PARC' }],
      ['editionAjouterDestinataire', { destinataire: 'DIR', document: "Certificat d'inscription", code: 'CERT_INSC' }],
    ])
  })

  it("un seul document au tableau et un autre lu : le menu du document s'ouvre, et qui a celui du tableau reste proposé", () => {
    const unSeul = [edition('Mme SIVERA Brigitte', 'Doc unique')]
    const { gestes } = rendre(unSeul, false, 360, { destinataires, documents: [{ code: 'CERT_INSC', libelle: "Certificat d'inscription" }] })
    fireEvent.click(bouton()!)
    expect(lues()[1]).toEqual(['Mme SIVERA Brigitte', 'Juge commissaire', null])
    fireEvent.click(entrees()[1]!)
    expect(lues()).toEqual([['Doc unique', '1 destinataire', 'Déjà destinataire'], ["Certificat d'inscription", 'CERT_INSC', null]])
    fireEvent.click(entrees()[0]!)
    expect(gestes()).toEqual([])
    fireEvent.click(entrees()[1]!)
    expect(gestes()).toEqual([['editionAjouterDestinataire', { destinataire: 'JC', document: "Certificat d'inscription", code: 'CERT_INSC' }]])
  })

  // Deux documents lus de meme libelle (« … » et sa variante _DEMAT, comme LOT2_CDCA_CERTIF_DEP sur la base de dev) : une ligne du
  // tableau ne dit pas lequel elle porte, les deux restent, chacun avec son code ; le doublon se juge au libelle (RIG v2, le serveur).
  // fix-ok: cause lue -- le menu ecartait tout document lu dont le libelle figure au tableau (Editions.tsx, filtre de `autres`), les
  // deux homonymes ensemble : sur 2024B00006, 29 entrees au lieu de toutes les variantes (controle final du 05/12/2026).
  it("deux documents lus de même nom restent tous deux, avec leur code, même quand le tableau porte ce nom", () => {
    const documents: DocumentAjoutable[] = [
      { code: 'INFO_JC', libelle: 'Information par mail du JC' },
      { code: 'INFO_JC_DEMAT', libelle: 'information par mail du JC ' },
      { code: 'FACT', libelle: 'Facture : SCI DU PARC' },
    ]
    const r1 = rendre(parDocument, false, 360, { destinataires, documents })
    fireEvent.click(bouton()!)
    fireEvent.click(entrees()[0]!)
    // Le nom unique que le tableau porte n'est pas repete ; les homonymes, si.
    expect(lues()).toEqual([
      ['Publicite Procureur : 1 LIR', '1 destinataire', null],
      ['Information par mail du JC', '1 destinataire', null],
      ['Facture : SCI DU PARC', '1 destinataire', null],
      ['Information par mail du JC', 'INFO_JC', null],
      ['information par mail du JC ', 'INFO_JC_DEMAT', null],
    ])
    fireEvent.click(entrees()[4]!)
    expect(r1.gestes()).toEqual([
      ['editionAjouterDestinataire', { destinataire: 'DIR', document: 'information par mail du JC ', code: 'INFO_JC_DEMAT' }],
    ])
    // Qui recoit deja ce nom : ses variantes sont marquees et ne se choisissent pas.
    fireEvent.click(bouton()!)
    fireEvent.click(entrees()[1]!)
    expect(lues().slice(3)).toEqual([
      ['Information par mail du JC', 'INFO_JC', 'Déjà destinataire'],
      ['information par mail du JC ', 'INFO_JC_DEMAT', 'Déjà destinataire'],
    ])
    fireEvent.click(entrees()[4]!)
    expect(r1.gestes()).toHaveLength(1)
    r1.unmount()
    // Qui recoit le seul nom de l'affaire, porte par deux documents lus, est marque des le premier menu.
    const unSeul = [edition('Mme SIVERA Brigitte', 'Doc unique')]
    rendre(unSeul, false, 360, { destinataires, documents: [{ code: 'DOC', libelle: 'Doc unique' }, { code: 'DOC_DEMAT', libelle: 'Doc unique' }] })
    fireEvent.click(bouton()!)
    expect(lues()[1]).toEqual(['Mme SIVERA Brigitte', 'Juge commissaire', 'Déjà destinataire'])
  })

  it('sans destinataire à proposer, ou sans édition, pas de bouton', () => {
    rendre(editions, false, 360, {}).unmount()
    expect(bouton()).toBeNull()
    rendre([groupe('Processus : MPC', 0)], false, 360, { destinataires })
    expect(bouton()).toBeNull()
  })

  it('une corbeille par ligne remonte « editionSupprimer » ; une ligne que RIG v2 refuse de supprimer n\'en a pas, le motif en infobulle', () => {
    const motif = 'En cours de traitement par la chaîne d\'édition de RIG v2 : elle ne se supprime pas.'
    const lignes = editions.map((e, i) => i === 3 ? { ...e, nonSupprimable: motif } : e)
    const { container, gestes } = rendre(lignes, false, 360, { destinataires })
    const [procureur, sivera] = rangs(container)
    const corbeille = procureur!.querySelector('.rig-editions__retirer') as HTMLButtonElement
    expect([corbeille.getAttribute('aria-label'), corbeille.getAttribute('title')])
      .toEqual(['Retirer Monsieur le Procureur', 'Retirer ce destinataire'])
    fireEvent.click(corbeille)
    expect(sivera!.querySelector('.rig-editions__retirer')).toBeNull()
    expect(sivera!.querySelector('.rig-editions__verrou')!.getAttribute('title')).toBe(motif)
    expect(gestes()).toEqual([['editionSupprimer', { ligne: 2 }]])
  })

  it('une ligne retirée reste, barrée, inerte, avec « Rétablir » ; elle ne compte plus ; une ligne ajoutée porte « nouvelle »', () => {
    const lignes = editions.map((e, i) => i === 2 ? { ...e, retiree: true } : i === 5 ? { ...e, nouvelle: true } : e)
    const { container, gestes } = rendre(lignes, false, 360, { destinataires })
    const [procureur, sivera, sci] = rangs(container)
    expect(rangs(container).map((r) => r.className)).toEqual([
      'rig-editions__rang rig-editions__rang--retiree', 'rig-editions__rang', 'rig-editions__rang rig-editions__rang--nouvelle',
    ])
    // Barree : ses cases sont inertes, la corbeille devient « Retablir ».
    expect(procureur!.querySelector('.rig-editions__retirer')).toBeNull()
    expect([...procureur!.querySelectorAll('[role="switch"]')].map((b) => (b as HTMLButtonElement).disabled)).toEqual([true, true, true, true])
    expect([...procureur!.querySelectorAll('.rig-editions__saisie')].every((s) => (s as HTMLInputElement).readOnly)).toBe(true)
    fireEvent.click(procureur!.querySelector('[role="switch"]')!)
    const retablir = procureur!.querySelector('.rig-editions__retablir') as HTMLButtonElement
    expect([retablir.textContent, retablir.getAttribute('aria-label')]).toEqual(['Rétablir', 'Rétablir Monsieur le Procureur'])
    fireEvent.click(retablir)
    // Ni le nombre de la barre ni les totaux ne la comptent ; Envoyer reste possible.
    expect(container.querySelector('.rig-editions__nombre')!.textContent).toBe('2')
    expect([...container.querySelectorAll('.rig-editions__total')].map((t) => t.textContent)).toEqual(['1', '0', '1', '0'])
    // La ligne ajoutee : « nouvelle » a cote de son nom, et sa corbeille.
    expect([sci!.querySelector('.rig-editions__dest')!.textContent, sci!.querySelector('.rig-editions__nouvelle')!.textContent])
      .toEqual(['SCI DU PARC', 'nouvelle'])
    expect(sivera!.querySelector('.rig-editions__nouvelle')).toBeNull()
    fireEvent.click(sci!.querySelector('.rig-editions__retirer')!)
    expect(gestes()).toEqual([['editionRetablir', { ligne: 2 }], ['editionSupprimer', { ligne: 5 }]])
  })

  it('toutes les lignes retirées : Envoyer reste possible (les suppressions partent)', () => {
    const lignes = editions.map((e) => e.estGroupe ? e : { ...e, retiree: true })
    const { container } = rendre(lignes, true, 360, { destinataires })
    expect([container.querySelector('.rig-editions__nombre'), (container.querySelector('.rig-editions__valider') as HTMLButtonElement).disabled])
      .toEqual([null, false])
  })
})

// LA PROPOSITION 5 « COLONNE VIDE REPLIEE » (/draft conv-2446, plan-b3a40c25 lot 1) : a gauche la liste des documents, qui filtre le
// tableau et ses totaux ; des pastilles dans les cases (un tiret pour une case vide) ; Simple · LR · LRAR dans la case Impression qui
// part (geste « editionModifier », champ `mode`) ; une colonne sans aucune adresse dans le document repliee en « + », rouverte au clic.
describe('Panneau des editions : liste des documents, colonne repliée, mode d\'envoi', () => {
  const lignes: LigneEdition[] = [
    groupe('Processus : LJ', 0),
    edition('M. MARTIN Paul (Dirigeant)', "Notification du jugement d'ouverture", { modeEnvoi: 'lrar' }),
    edition('Me SERRANO Philippe (Liquidateur judiciaire)', "Notification du jugement d'ouverture", {
      imprimer: false, coffreFort: true, detail: { ...vide, coffreFort: '3801_MANDATAIRE', courriel: 'serrano@mandataire.fr' },
    }),
    edition('OFFICE SPECIAL DE PUBLICITE (Bodacc)', 'Avis au BODACC', { modeEnvoi: 'lr', detail: { ...vide, tribunalDigital: 'TC GRENOBLE' } }),
    groupe('Facture du dossier', 1),
    // Un courriel coche sans adresse : sa colonne reste ouverte (et le C# le compte en erreur).
    edition('SCI DU PARC', 'Facture', { imprimer: false, imprimante: '', envoiParMail: true }),
  ]
  const documents = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__document')] as HTMLButtonElement[]
  const rangs = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__rang:not(.rig-editions__rang--tete)')]
  const totaux = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__colonne')].map((col) => [
    col.querySelector('.rig-editions__colonne-nom')!.textContent, col.querySelector('.rig-editions__total')!.textContent,
  ])
  const interrupteurs = (r: Element) => [...r.querySelectorAll('[role="switch"]')].map((s) => s.getAttribute('aria-label'))
  const titre = (c: HTMLElement) => [
    c.querySelector('.rig-editions__entete .rig-editions__doc')!.textContent, c.querySelector('.rig-editions__entete .rig-editions__compte')!.textContent,
  ]
  const css = () => readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')

  it("à gauche, les documents dans l'ordre : nom, destinataires, canaux qui partent, « à régler » ; le choisi filtre le tableau et ses totaux", () => {
    const erreurs = [{ ligne: 5, canal: 'mel', message: "Le courriel coché n'a pas d'adresse." }]
    const { container, gestes } = rendre(lignes, false, 360, { erreurs })
    const liste = container.querySelector('.rig-editions__docs')!
    expect(liste.getAttribute('aria-label')).toBe('Documents')
    expect(documents(container).map((d) => [
      d.querySelector('.rig-editions__document-nom')!.textContent, d.querySelector('.rig-editions__document-compte')!.textContent,
      d.querySelector('.rig-editions__document-canaux')?.getAttribute('title') ?? null,
      d.querySelectorAll('.rig-editions__document-canaux svg').length, d.querySelector('.rig-editions__a-regler')?.textContent ?? null,
    ])).toEqual([
      ["Notification du jugement d'ouverture", '2 destinataires', 'Part par : Impression, Coffre-fort', 2, null],
      ['Avis au BODACC', '1 destinataire', 'Part par : Impression', 1, null],
      ['Facture', '1 destinataire', 'Part par : Courriel', 1, 'à régler'],
    ])
    // Le premier est choisi (filet or, fond orange : rig-editions__document--choisi) ; le tableau n'a que ses lignes.
    expect(documents(container).map((d) => [d.getAttribute('aria-current'), d.classList.contains('rig-editions__document--choisi')]))
      .toEqual([['true', true], [null, false], [null, false]])
    expect(titre(container)).toEqual(["Notification du jugement d'ouverture", '2 destinataires'])
    // Le nom, puis sa qualite (« Nom (Qualité) » de RIG v2) dessous.
    expect(rangs(container).map((r) => [r.querySelector('.rig-editions__dest')!.textContent, r.querySelector('.rig-editions__qualite')!.textContent]))
      .toEqual([['M. MARTIN Paul', 'Dirigeant'], ['Me SERRANO Philippe', 'Liquidateur judiciaire']])
    expect(totaux(container)).toEqual([['Impression', '1'], ['Coffre-fort', '1'], ['Courriel', '0']])
    // La barre compte toujours toutes les editions.
    expect(container.querySelector('.rig-editions__nombre')!.textContent).toBe('4')
    fireEvent.click(documents(container)[2]!)
    expect(documents(container).map((d) => d.getAttribute('aria-current'))).toEqual([null, null, 'true'])
    expect(titre(container)).toEqual(['Facture', '1 destinataire'])
    expect(rangs(container).map((r) => r.querySelector('.rig-editions__dest')!.textContent)).toEqual(['SCI DU PARC'])
    expect(totaux(container)).toEqual([['Courriel', '1']])
    // Son erreur reste sur sa case : la ligne garde sa place dans le tableau du C#.
    expect(rangs(container)[0]!.querySelector('.rig-editions__champ--erreur [role="switch"]')!.getAttribute('aria-label')).toBe('Courriel pour SCI DU PARC')
    fireEvent.click(rangs(container)[0]!.querySelector('[role="switch"]')!)
    expect(gestes()).toEqual([['editionModifier', { ligne: 5, canal: 'mel', coche: false }]])
  })

  it('une colonne sans adresse ni coche dans le document se replie en « + » ; un clic la rouvre ; changer de document la replie de nouveau', () => {
    const { container, gestes } = rendre(lignes)
    // La grille : une colonne repliee prend 34 px, a droite des colonnes ouvertes.
    const gabarit = () => (container.querySelector('.rig-editions__tableau') as HTMLElement).style.getPropertyValue('--rig-editions-cols')
    const replis = () => [...container.querySelectorAll('.rig-editions__repli button')].map((b) => b.getAttribute('title'))
    const notes = () => [...container.querySelectorAll('.rig-editions__note')].map((n) => n.textContent)
    // Notification : ni MARTIN ni SERRANO n'ont de tribunal digital ; le courriel connu de SERRANO garde sa colonne.
    expect(replis()).toEqual(['Tribunal digital : aucune adresse — cliquer pour ouvrir la colonne'])
    expect(container.querySelector('.rig-editions__repli svg')).not.toBeNull()
    expect(notes()).toEqual(['Tribunal digital : aucune adresse, colonne repliée'])
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.4fr) minmax(150px, 1fr) minmax(170px, 1.1fr) 34px 76px')
    expect(interrupteurs(rangs(container)[1]!)).toEqual([
      'Impression pour Me SERRANO Philippe (Liquidateur judiciaire)', 'Coffre-fort pour Me SERRANO Philippe (Liquidateur judiciaire)',
      'Courriel pour Me SERRANO Philippe (Liquidateur judiciaire)',
    ])
    // La case de la colonne repliee reste, vide : les colonnes restent alignees.
    expect(rangs(container)[1]!.children).toHaveLength(6)
    fireEvent.click(container.querySelector('.rig-editions__repli button')!)
    expect([replis(), notes(), gabarit()]).toEqual([[], [], 'minmax(170px, 1.1fr) minmax(250px, 1.4fr) minmax(150px, 1fr) minmax(170px, 1.1fr) minmax(140px, 0.8fr) 76px'])
    expect(interrupteurs(rangs(container)[1]!)).toHaveLength(4)
    // Avis au BODACC : un tribunal digital connu, ni coffre-fort ni courriel.
    fireEvent.click(documents(container)[1]!)
    expect(replis()).toEqual([
      'Coffre-fort : aucune adresse — cliquer pour ouvrir la colonne', 'Courriel : aucune adresse — cliquer pour ouvrir la colonne',
    ])
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.4fr) minmax(140px, 0.8fr) 34px 34px 76px')
    // Facture : le courriel coche sans adresse garde sa colonne, les trois autres se replient.
    fireEvent.click(documents(container)[2]!)
    expect(interrupteurs(rangs(container)[0]!)).toEqual(['Courriel pour SCI DU PARC'])
    // De retour sur Notification, le Tribunal digital est replie de nouveau.
    fireEvent.click(documents(container)[0]!)
    expect(replis()).toEqual(['Tribunal digital : aucune adresse — cliquer pour ouvrir la colonne'])
    expect(gestes()).toEqual([])
  })

  // Les « + » TOUJOURS A DROITE (demande du 10/12/2026, conv-2446, capture demande-plus-a-droite.png) : les colonnes ouvertes dans
  // l'ordre des canaux, puis les repliees dans le meme ordre, puis la corbeille ; en-tete, cases et gabarit de la grille ensemble.
  it('les colonnes repliées passent à droite, avant la corbeille : en-tête, cases de chaque ligne et grille dans le même ordre', () => {
    const courriel: LigneEdition[] = [
      groupe('Processus : RCS', 0),
      edition('M. DURAND Luc (Gérant)', 'Publicite RCS', { imprimer: false, imprimante: '', detail: { ...vide, courriel: 'durand@sarl.fr' } }),
      edition('SARL DURAND', 'Publicite RCS', { imprimer: false, imprimante: '', envoiParMail: true, detail: { ...vide, courriel: 'compta@sarl.fr' } }),
    ]
    const { container } = rendre(courriel)
    const tete = () => [...container.querySelectorAll('.rig-editions__rang--tete [role="columnheader"]')].map((h) =>
      h.classList.contains('rig-editions__repli') ? '+ ' + h.getAttribute('aria-label')
        : h.querySelector('.rig-editions__colonne-nom')?.textContent ?? (h.textContent || h.getAttribute('aria-label')))
    // Chaque case d'une ligne : le canal de son interrupteur, vide pour une colonne repliee.
    const cases = (r: Element) => [...r.children].map((c) => c.getAttribute('role') !== 'cell' ? c.className
      : c.classList.contains('rig-editions__case') ? c.querySelector('[role="switch"]')?.getAttribute('aria-label')?.split(' pour ')[0] ?? ''
        : c.className)
    const gabarit = () => (container.querySelector('.rig-editions__tableau') as HTMLElement).style.getPropertyValue('--rig-editions-cols')
    expect(tete()).toEqual(['Destinataire', 'Courriel', '+ Impression', '+ Coffre-fort', '+ Tribunal digital', 'Retirer ou rétablir'])
    expect(rangs(container).map(cases)).toEqual([
      ['rig-editions__qui', 'Courriel', '', '', '', 'rig-editions__geste'],
      ['rig-editions__qui', 'Courriel', '', '', '', 'rig-editions__geste'],
    ])
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(170px, 1.1fr) 34px 34px 34px 76px')
    // Rouvert, le Coffre-fort reprend sa place parmi les colonnes ouvertes, devant le Courriel ; les « + » restent a droite.
    fireEvent.click(container.querySelector('.rig-editions__repli[aria-label="Coffre-fort"] button')!)
    expect(tete()).toEqual(['Destinataire', 'Coffre-fort', 'Courriel', '+ Impression', '+ Tribunal digital', 'Retirer ou rétablir'])
    expect(cases(rangs(container)[0]!)).toEqual(['rig-editions__qui', 'Coffre-fort', 'Courriel', '', '', 'rig-editions__geste'])
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(150px, 1fr) minmax(170px, 1.1fr) 34px 34px 76px')
  })

  // LE SEPARATEUR DE COLONNE (demande du 10/12/2026, conv-2446) : entre deux colonnes ouvertes de l'en-tete, il donne a celle de
  // gauche ce qu'il prend a sa voisine de droite, chacune bornee a sa largeur minimale ; double-clic, les largeurs d'origine.
  it("le séparateur entre deux colonnes ouvertes : la flèche Droite élargit sa colonne et rétrécit la voisine d'autant ; double-clic, les largeurs d'origine", () => {
    const { container } = rendre(lignes)
    const separateurs = () => [...container.querySelectorAll('.rig-editions__rang--tete [role="separator"]')] as HTMLElement[]
    const gabarit = () => (container.querySelector('.rig-editions__tableau') as HTMLElement).style.getPropertyValue('--rig-editions-cols')
    // jsdom ne mesure rien : chaque boite rend la largeur qu'on lui donne (1 fr = 200 px ici).
    const largeur = (el: Element, px: number) => {
      el.getBoundingClientRect = () => ({ width: px, height: 0, top: 0, left: 0, right: px, bottom: 0, x: 0, y: 0, toJSON: () => ({}) })
    }
    const mesurer = () => {
      const [dest, imp, cof, mel] = [...container.querySelectorAll('.rig-editions__rang--tete [role="columnheader"]')]
      ;[[dest, 220], [imp, 280], [cof, 200], [mel, 220]].forEach(([el, px]) => largeur(el as Element, px as number))
      largeur(container.querySelector('.rig-editions__rang--tete')!, 1200)
      separateurs().forEach((s) => largeur(s, 6))
    }
    // Notification : Impression, Coffre-fort et Courriel ouverts, le Tribunal digital replie. Pas de separateur sur le « + » ni la
    // corbeille : le dernier est celui du Coffre-fort, entre lui et le Courriel.
    expect(separateurs().map((s) => [s.getAttribute('aria-label'), s.getAttribute('aria-orientation'), s.tabIndex])).toEqual([
      ['Redimensionner la colonne Destinataire', 'vertical', 0],
      ['Redimensionner la colonne Impression', 'vertical', 0],
      ['Redimensionner la colonne Coffre-fort', 'vertical', 0],
    ])
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.4fr) minmax(150px, 1fr) minmax(170px, 1.1fr) 34px 76px')
    // Chacun au bord droit de SA colonne : hors du flux, une ligne de fin « auto » vaudrait le bord de l'en-tete, et tous les
    // separateurs s'empilaient a droite de la corbeille (capture du bureau cache, 10/12/2026).
    expect(separateurs().map((s) => s.className)).toEqual([1, 2, 3].map((n) => `rig-editions__separateur rig-editions__separateur--${n}`))
    for (const n of [1, 2, 3, 4]) expect(css()).toContain(`.rig-editions__separateur--${n} { grid-column: ${n} / span 1; }`)
    mesurer()
    // Impression 280 + 16 = 296 px, Coffre-fort 200 - 16 = 184 px : les autres colonnes ne bougent pas.
    fireEvent.keyDown(separateurs()[1]!, { key: 'ArrowRight' })
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.48fr) minmax(150px, 0.92fr) minmax(170px, 1.1fr) 34px 76px')
    // Glisser bien plus loin : le Coffre-fort s'arrete a ses 150 px (480 - 150 = 330 px a l'Impression) ; dans l'autre sens,
    // l'Impression s'arrete a ses 250 px.
    fireEvent.pointerDown(separateurs()[1]!, { clientX: 500, button: 0, pointerId: 1 })
    fireEvent.pointerMove(separateurs()[1]!, { clientX: 1000 })
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.65fr) minmax(150px, 0.75fr) minmax(170px, 1.1fr) 34px 76px')
    fireEvent.pointerMove(separateurs()[1]!, { clientX: 0 })
    fireEvent.pointerUp(separateurs()[1]!)
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.25fr) minmax(150px, 1.15fr) minmax(170px, 1.1fr) 34px 76px')
    // La largeur vaut pour le canal, pas pour le document : sur l'Avis au BODACC, l'Impression la garde.
    fireEvent.click(documents(container)[1]!)
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.25fr) minmax(140px, 0.8fr) 34px 34px 76px')
    fireEvent.click(documents(container)[0]!)
    fireEvent.doubleClick(separateurs()[0]!)
    expect(gabarit()).toBe('minmax(170px, 1.1fr) minmax(250px, 1.4fr) minmax(150px, 1fr) minmax(170px, 1.1fr) 34px 76px')
  })

  it("l'Impression qui part porte Simple · LR · LRAR, collé à sa pastille, le cran de son mode actif ; un autre cran remonte son `mode`", () => {
    const { container, gestes } = rendre(lignes)
    const [martin, serrano] = rangs(container)
    const groupeModes = martin!.querySelector('[role="radiogroup"]')!
    expect(groupeModes.getAttribute('aria-label')).toBe("Envoi de l'impression pour M. MARTIN Paul (Dirigeant)")
    // DANS la pastille de l'Impression, apres l'imprimante (maquette c3-5 : icone, ×1 · imprimante, puis les crans).
    expect(groupeModes.parentElement!.classList.contains('rig-editions__champ--allume')).toBe(true)
    expect(groupeModes.previousElementSibling!.classList.contains('rig-editions__saisie')).toBe(true)
    const crans = [...groupeModes.querySelectorAll('[role="radio"]')]
    expect(crans.map((b) => [b.textContent, b.getAttribute('aria-checked'), b.classList.contains('rig-editions__mode--actif')]))
      .toEqual([['Simple', 'false', false], ['LR', 'false', false], ['LRAR', 'true', true]])
    // SERRANO n'imprime pas : pas de crans.
    expect(serrano!.querySelector('[role="radiogroup"]')).toBeNull()
    // Le cran actif ne remonte rien ; LR remonte le mode.
    fireEvent.click(crans[2]!)
    fireEvent.click(crans[1]!)
    fireEvent.click(documents(container)[1]!)
    fireEvent.click(rangs(container)[0]!.querySelectorAll('[role="radio"]')[2]!)
    expect(gestes()).toEqual([
      ['editionModifier', { ligne: 1, canal: 'imp', mode: 'lr' }],
      ['editionModifier', { ligne: 3, canal: 'imp', mode: 'lrar' }],
    ])
  })

  it("sans `modeEnvoi`, l'Impression part en Simple et LRAR remonte { canal: 'imp', mode: 'lrar' } ; figée ou retirée, ses crans sont inertes", () => {
    const crans = (r: Element) => [...r.querySelectorAll('[role="radio"]')] as HTMLButtonElement[]
    const figees = [
      { ligne: 5, canal: 'imp', cibleSeule: false, motif: 'Non modifiable dans la phase « 4 - Impression ».' },
      // L'imprimante seule figee (deja groupee) : le mode d'envoi reste libre, comme les exemplaires.
      { ligne: 2, canal: 'imp', cibleSeule: true, motif: "Déjà dans le groupe d'impression 12." },
    ]
    const r1 = rendre(editions, false, 360, { figees })
    const [procureur, sivera, sci] = rangs(r1.container)
    expect(crans(procureur!).map((b) => [b.textContent, b.getAttribute('aria-checked'), b.disabled]))
      .toEqual([['Simple', 'true', false], ['LR', 'false', false], ['LRAR', 'false', false]])
    expect(crans(sivera!)).toEqual([])
    expect(crans(sci!).map((b) => b.disabled)).toEqual([true, true, true])
    fireEvent.click(crans(procureur!)[2]!)
    fireEvent.click(crans(sci!)[2]!)
    expect(r1.gestes()).toEqual([['editionModifier', { ligne: 2, canal: 'imp', mode: 'lrar' }]])
    r1.unmount()
    const r2 = rendre(editions.map((e, i) => i === 2 ? { ...e, retiree: true } : e))
    expect(crans(rangs(r2.container)[0]!).map((b) => b.disabled)).toEqual([true, true, true])
  })

  it("une édition de la base (case figée du canal « mode ») : son mode lu reste actif, ses crans inertes avec le motif ; la case Impression reste libre", () => {
    // Le motif du C# (ModeEnvoiEdition.Fige, plan-b3a40c25 lot 3) : RIG v2 pose le mode a la creation de l'edition.
    const motif = "Le mode d'envoi (Simple, LR, LRAR) ne se change pas sur une édition déjà en file : RIG v2 le pose à la création de l'édition."
    const { container, gestes } = rendre(lignes, false, 360, { figees: [{ ligne: 1, canal: 'mode', cibleSeule: false, motif }] })
    const [martin] = rangs(container)
    const crans = [...martin!.querySelectorAll('[role="radio"]')] as HTMLButtonElement[]
    expect(crans.map((b) => [b.textContent, b.getAttribute('aria-checked'), b.disabled, b.title.endsWith(motif)]))
      .toEqual([['Simple', 'false', true, true], ['LR', 'false', true, true], ['LRAR', 'true', true, true]])
    fireEvent.click(crans[0]!)
    // Jumeau : l'interrupteur de l'Impression de la meme ligne, lui, n'est pas fige.
    fireEvent.click(martin!.querySelector('[role="switch"]')!)
    expect(gestes()).toEqual([['editionModifier', { ligne: 1, canal: 'imp', coche: false }]])
  })

  it("une case vide montre un tiret « — » qui ouvre son champ au clic ; une case qui a une valeur ou une coche n'en a pas", () => {
    const { container } = rendre(editions)
    const [procureur, sivera] = rangs(container)
    const tirets = (r: Element) => [...r.querySelectorAll('.rig-editions__champ')].map((c) => c.querySelector('.rig-editions__tiret')?.textContent ?? null)
    expect(tirets(procureur!)).toEqual([null, null, null, '—'])
    expect(tirets(sivera!)).toEqual([null, '—', null, '—'])
    expect(procureur!.querySelector('.rig-editions__tiret')!.getAttribute('aria-hidden')).toBe('true')
    // Le champ reste sous le tiret, etale sur la case tant qu'il n'a pas le focus : le clic sur la case le prend et l'ouvre.
    const saisie = /\n\.rig-editions__champ--vide:not\(:focus-within\) \.rig-editions__saisie \{([^}]*)\}/.exec(css())?.[1] ?? ''
    expect(saisie).toMatch(/\bposition: absolute;/)
    expect(saisie).toMatch(/\binset: 0;/)
  })

  it('fenêtre étroite : la liste des documents passe au-dessus du tableau, en étiquettes', () => {
    const feuille = css()
    expect(/\n\.rig-editions__panneau \{([^}]*)\}/.exec(feuille)?.[1] ?? '').toMatch(/\bcontainer: rig-editions \/ inline-size;/)
    const etroite = /\n@container rig-editions \(max-width: 639px\) \{([\s\S]*?)\n\}/.exec(feuille)?.[1] ?? ''
    expect(etroite).toMatch(/\.rig-editions__corps \{[^}]*grid-template-columns: minmax\(0, 1fr\);/)
    expect(etroite).toMatch(/\.rig-editions__docs \{[^}]*flex-direction: row;[^}]*flex-wrap: wrap;/)
    // Une hauteur FIXE, la liste defile au-dela : un pourcentage, dans une rangee de grille a hauteur automatique, ne se
    // resout pas -- la rangee prenait toutes les etiquettes, la liste etait coupee a 30 % et le tableau n'avait plus de place.
    expect(etroite).toMatch(/\.rig-editions__docs \{[^}]*max-height: \d+px;/)
    expect(etroite).not.toMatch(/\.rig-editions__docs \{[^}]*max-height: [\d.]+%/)
    expect(etroite).toMatch(/\.rig-editions__document-pied \{[^}]*display: none;/)
  })

  it('un destinataire ajouté à un autre document : la liste passe sur ce document', () => {
    const destinataires: DestinataireEdition[] = [{ id: 'URSSAF', nom: 'URSSAF Rhône-Alpes', institutionnel: true, detail: vide }]
    const { container, gestes } = rendre(lignes, false, 360, { destinataires })
    const entrees = () => [...document.querySelectorAll('.rig-suggestions--menu [role="option"]')]
    fireEvent.click(container.querySelector('.rig-editions__ajouter')!)
    fireEvent.click(entrees()[0]!)
    fireEvent.click(entrees()[1]!)
    expect(gestes()).toEqual([['editionAjouterDestinataire', { destinataire: 'URSSAF', document: 'Avis au BODACC' }]])
    expect(documents(container).map((d) => d.getAttribute('aria-current'))).toEqual([null, 'true', null])
  })
})

// DOCUMENTS OU DESTINATAIRES (demande du 17/12/2026, conv-2682 : « dans la partie de gauche il me faut pouvoir choisir entre document
// et destinataire et que ca switch le bloc de mode ») : en tete de la liste de gauche, deux choix. En « Destinataires », la liste porte
// les destinataires et le tableau les documents de celui qu'on choisit ; les gestes visent toujours la ligne du tableau du C#.
describe('Panneau des editions : ranger par document ou par destinataire', () => {
  const OUVERTURE = "Notification du jugement d'ouverture"
  const BODACC = 'Avis au BODACC'
  const MARTIN = 'M. MARTIN Paul (Dirigeant)'
  const SERRANO = 'Me SERRANO Philippe (Liquidateur judiciaire)'
  const lignes: LigneEdition[] = [
    groupe('Processus : LJ', 0),
    edition(MARTIN, OUVERTURE),
    edition(SERRANO, OUVERTURE, { imprimer: false, coffreFort: true, detail: { ...vide, coffreFort: '3801_MANDATAIRE' } }),
    edition('OFFICE SPECIAL DE PUBLICITE (Bodacc)', BODACC),
    edition(SERRANO, BODACC, { imprimer: false, imprimante: '', envoiParMail: true, detail: { ...vide, courriel: 'serrano@mandataire.fr' } }),
    edition('SCI DU PARC', 'Facture'),
  ]
  const choix = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__par [role="radio"]')] as HTMLButtonElement[]
  const entrees = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__document')] as HTMLButtonElement[]
  const choisie = (c: HTMLElement) => c.querySelector('.rig-editions__document[aria-current="true"] .rig-editions__document-nom')!.textContent
  const rangs = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__rang:not(.rig-editions__rang--tete)')]
  const noms = (c: HTMLElement) => rangs(c).map((r) => r.querySelector('.rig-editions__dest')!.textContent)
  const menu = () => [...document.querySelectorAll('.rig-suggestions--menu [role="option"]')]
  const ajouts = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__ajouter')] as HTMLButtonElement[]

  // Le choix tient d'un panneau a l'autre, comme le repli et la hauteur : chaque cas repart des documents.
  afterEach(() => { sessionStorage.clear() })

  it('en tête de la liste, les trois choix et leur nombre ; Documents au départ', () => {
    const { container } = rendre(lignes)
    const groupeDeChoix = container.querySelector('.rig-editions__docs')!.firstElementChild!
    expect([groupeDeChoix.getAttribute('role'), groupeDeChoix.getAttribute('aria-label')]).toEqual(['radiogroup', 'Ranger les éditions par'])
    expect(choix(container).map((b) => [b.textContent, b.getAttribute('aria-checked')])).toEqual([['Documents 3', 'true'], ['Destinataires 4', 'false'], ['Enveloppes 4', 'false']])
    expect(container.querySelector('.rig-editions__titre')!.textContent).toBe('Destinataire')
  })

  it('Destinataires : à gauche chaque destinataire, sa qualité, ses documents et ses canaux ; à droite ses documents', () => {
    const erreurs = [{ ligne: 4, canal: 'mel', message: 'Le courriel coché n\'a pas de modèle.' }]
    const { container, gestes } = rendre(lignes, false, 360, { erreurs })
    fireEvent.click(choix(container)[1]!)
    expect(choix(container).map((b) => b.getAttribute('aria-checked'))).toEqual(['false', 'true', 'false'])
    expect(container.querySelector('.rig-editions__docs')!.getAttribute('aria-label')).toBe('Destinataires')
    expect(entrees(container).map((d) => [
      d.querySelector('.rig-editions__document-nom')!.textContent, d.querySelector('.rig-editions__document-compte')!.textContent,
      d.querySelector('.rig-editions__document-canaux')?.getAttribute('title') ?? null, d.querySelector('.rig-editions__a-regler')?.textContent ?? null,
    ])).toEqual([
      ['M. MARTIN Paul Dirigeant', '1 document', 'Part par : Impression', null],
      ['Me SERRANO Philippe Liquidateur judiciaire', '2 documents', 'Part par : Coffre-fort, Courriel', 'à régler'],
      ['OFFICE SPECIAL DE PUBLICITE Bodacc', '1 document', 'Part par : Impression', null],
      ['SCI DU PARC', '1 document', 'Part par : Impression', null],
    ])
    fireEvent.click(entrees(container)[1]!)
    expect([container.querySelector('.rig-editions__entete .rig-editions__doc')!.textContent, container.querySelector('.rig-editions__entete .rig-editions__compte')!.textContent])
      .toEqual(['Me SERRANO Philippe', 'Liquidateur judiciaire · 2 documents'])
    expect(container.querySelector('.rig-editions__titre')!.textContent).toBe('Document')
    expect(noms(container)).toEqual([OUVERTURE, BODACC])
    expect([...container.querySelectorAll('.rig-editions__total')].map((t) => t.textContent)).toEqual(['0', '1', '1'])
    // Chaque case se nomme par SON document, et son geste vise la ligne du tableau du C#.
    const courriel = rangs(container)[1]!.querySelector('[aria-label="Courriel pour Avis au BODACC"]')!
    expect(courriel.closest('.rig-editions__champ--erreur')).not.toBeNull()
    fireEvent.click(courriel)
    const corbeille = rangs(container)[0]!.querySelector('.rig-editions__retirer')!
    expect([corbeille.getAttribute('aria-label'), corbeille.getAttribute('title')]).toEqual(['Retirer ' + OUVERTURE, 'Retirer ce document'])
    fireEvent.click(corbeille)
    expect(gestes()).toEqual([['editionModifier', { ligne: 4, canal: 'mel', coche: false }], ['editionSupprimer', { ligne: 2 }]])
  })

  it('une ligne retirée, par destinataire : ses cases et son bouton parlent du document', () => {
    const { container } = rendre(lignes.map((e, i) => i === 5 ? { ...e, retiree: true } : e))
    fireEvent.click(choix(container)[1]!)
    fireEvent.click(entrees(container)[3]!)
    expect(entrees(container)[3]!.querySelector('.rig-editions__document-compte')!.textContent).toBe('0 documents')
    expect(rangs(container)[0]!.querySelector('.rig-editions__champ')!.getAttribute('title')).toContain('Document retiré : rétablissez-le')
    const retablir = rangs(container)[0]!.querySelector('.rig-editions__retablir')!
    expect([retablir.getAttribute('aria-label'), retablir.getAttribute('title')]).toEqual(['Rétablir Facture', 'Remettre ce document dans les éditions'])
  })

  it('changer de rangement suit la ligne affichée, et revenir retrouve le choix quitté', () => {
    const { container } = rendre(lignes)
    fireEvent.click(entrees(container)[1]!)
    expect(choisie(container)).toBe(BODACC)
    // L'Avis au BODACC part d'abord a l'OFFICE SPECIAL.
    fireEvent.click(choix(container)[1]!)
    expect(choisie(container)).toBe('OFFICE SPECIAL DE PUBLICITE Bodacc')
    // SERRANO recoit l'ouverture puis l'avis : l'avis, quitte plus tot, est l'un des siens.
    fireEvent.click(entrees(container)[1]!)
    fireEvent.click(choix(container)[0]!)
    expect([choisie(container), noms(container)]).toEqual([BODACC, ['OFFICE SPECIAL DE PUBLICITE', 'Me SERRANO Philippe']])
    // SCI DU PARC n'a pas l'avis : la liste passe sur son document.
    fireEvent.click(choix(container)[1]!)
    fireEvent.click(entrees(container)[3]!)
    fireEvent.click(choix(container)[0]!)
    expect(choisie(container)).toBe('Facture')
  })

  it("le rangement tient d'une affaire à l'autre (le panneau est remonté)", () => {
    const premier = rendre(lignes)
    fireEvent.click(choix(premier.container)[1]!)
    premier.unmount()
    const { container } = rendre(editions)
    expect(choix(container).map((b) => b.getAttribute('aria-checked'))).toEqual(['false', 'true', 'false'])
    expect(entrees(container)).toHaveLength(3)
  })

  // Vu dans l'application le 17/12/2026 : une feuille de style modifiee recharge la page (dev.ps1), et le panneau revenait aux documents.
  it('le rangement survit au rechargement de la page : il se relit du navigateur', () => {
    const premier = rendre(lignes)
    fireEvent.click(choix(premier.container)[1]!)
    expect(Object.values({ ...sessionStorage })).toEqual(['destinataire'])
    const [cle] = Object.keys({ ...sessionStorage })
    premier.unmount()
    const remonte = () => {
      const { container, unmount } = rendre(lignes)
      const lu = choix(container).map((b) => b.getAttribute('aria-checked'))
      unmount()
      return lu
    }
    expect(remonte()).toEqual(['false', 'true', 'false'])
    // Une valeur inconnue, ou rien : les documents.
    sessionStorage.setItem(cle!, 'autre')
    expect(remonte()).toEqual(['true', 'false', 'false'])
    sessionStorage.clear()
    expect(remonte()).toEqual(['true', 'false', 'false'])
  })

  it('par destinataire, « Ajouter un document » propose les documents à celui qui est choisi ; « Ajouter un destinataire » reste', () => {
    const destinataires: DestinataireEdition[] = [
      { id: 'DIR', nom: MARTIN, institutionnel: false, detail: vide }, { id: 'URSSAF', nom: 'URSSAF Rhône-Alpes', institutionnel: true, detail: vide },
    ]
    const { container, gestes, rerender, plan } = rendre(lignes, false, 360, { destinataires })
    expect(ajouts(container).map((b) => b.textContent)).toEqual(['Ajouter un destinataire'])
    fireEvent.click(choix(container)[1]!)
    expect(ajouts(container).map((b) => b.textContent)).toEqual(['Ajouter un document', 'Ajouter un destinataire'])
    fireEvent.click(ajouts(container)[0]!)
    expect(document.querySelector('.rig-suggestions--menu')!.textContent).toContain('Document pour ' + MARTIN)
    expect(menu().map((e) => [e.querySelector('.rig-suggestions__valeur')!.textContent, e.querySelector('.rig-suggestions__deja')?.textContent ?? null]))
      .toEqual([[OUVERTURE, 'Déjà destinataire'], [BODACC, null], ['Facture', null]])
    fireEvent.click(menu()[1]!)
    expect([gestes(), choisie(container)]).toEqual([[['editionAjouterDestinataire', { destinataire: 'DIR', document: BODACC }]], 'M. MARTIN Paul Dirigeant'])
    // Un nouveau destinataire : la liste passe sur lui des que le C# l'a ajoute.
    fireEvent.click(ajouts(container)[1]!)
    fireEvent.click(menu()[1]!)
    fireEvent.click(menu()[2]!)
    expect(gestes()[1]).toEqual(['editionAjouterDestinataire', { destinataire: 'URSSAF', document: 'Facture' }])
    rerender(<EditionsDossier editions={[...lignes, edition('URSSAF Rhône-Alpes', 'Facture', { nouvelle: true })]} plan={plan} destinataires={destinataires} />)
    expect([choisie(container), noms(container)]).toEqual(['URSSAF Rhône-Alpes', ['Facture']])
    // Un destinataire que le greffe ne propose pas ne recoit pas de document d'ici.
    fireEvent.click(entrees(container)[3]!)
    expect(ajouts(container).map((b) => b.textContent)).toEqual(['Ajouter un destinataire'])
  })
})

// FILTRER ET COCHER PLUSIEURS LIGNES (plan-d19f5870, lot 6) : des deux lignes, un filtre au-dessus du tableau et une case ronde par
// ligne (« Tout cocher » dans la premiere colonne de l'en-tete) ; la barre de selection retire ou retablit les lignes cochees.
describe('Panneau des editions : filtre et sélection de plusieurs lignes', () => {
  afterEach(() => { sessionStorage.clear() })
  const rangs = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__rang:not(.rig-editions__rang--tete)')]
  const noms = (c: HTMLElement) => rangs(c).map((r) => r.querySelector('.rig-editions__dest')!.textContent)
  const filtre = (c: HTMLElement) => c.querySelector<HTMLInputElement>('input[aria-label="Filtrer les lignes"]')
  const toutCocher = (c: HTMLElement) => c.querySelector<HTMLButtonElement>('.rig-editions__rang--tete [role="checkbox"][aria-label="Tout cocher"]')
  const cases = (c: HTMLElement) => rangs(c).map((r) => r.querySelector('.rig-editions__qui [role="checkbox"]') as HTMLButtonElement)
  const barre = (c: HTMLElement) => c.querySelector('.rig-lm-selection')
  const actions = (c: HTMLElement) => [...(barre(c)?.querySelectorAll('.rig-lm-selection__action') ?? [])] as HTMLButtonElement[]

  it('le filtre resserre les lignes sur le nom, le document et les valeurs des canaux ; Échap le vide', () => {
    const { container } = rendre()
    expect(filtre(container)!.getAttribute('placeholder')).toBe('Filtrer les lignes…')
    // Au-dessus du tableau, pas dedans : la grille et ses colonnes ne changent pas.
    expect(filtre(container)!.closest('.rig-editions__tableau')).toBeNull()
    fireEvent.change(filtre(container)!, { target: { value: 'sivéra' } })
    expect(noms(container)).toEqual(['Mme SIVERA Brigitte'])
    // La valeur d'un canal : l'adresse du courriel du Procureur.
    fireEvent.change(filtre(container)!, { target: { value: 'PARQUET@' } })
    expect(noms(container)).toEqual(['Monsieur le Procureur'])
    fireEvent.change(filtre(container)!, { target: { value: 'personne' } })
    expect(noms(container)).toEqual([])
    expect(container.querySelector('.rig-editions__tableau .rig-suivi__vide')!.textContent).toBe('Aucune ligne ne correspond au filtre.')
    expect(toutCocher(container)!.disabled).toBe(true)
    fireEvent.keyDown(filtre(container)!, { key: 'Escape' })
    expect(noms(container)).toEqual(['Monsieur le Procureur', 'Mme SIVERA Brigitte', 'SCI DU PARC'])
  })

  it('les cases vivent dans les cellules : en-tête « Destinataire », cases et grille inchangées', () => {
    const { container } = rendre()
    expect(container.querySelector('.rig-editions__titre')!.textContent).toBe('Destinataire')
    // « Tout cocher » et le nom de la colonne dans le meme cadre que la case et le nom d'une ligne (rig-editions__nom, son ecart) :
    // posee seule devant le nom, la case le touchait (capture du lot 8).
    expect(toutCocher(container)!.parentElement!.className).toBe('rig-editions__nom')
    expect(cases(container)[0]!.parentElement!.className).toBe('rig-editions__nom')
    expect(rangs(container).map((r) => [...r.children].map((c) => c.className))[0]).toEqual([
      'rig-editions__qui', 'rig-editions__case', 'rig-editions__case', 'rig-editions__case', 'rig-editions__case', 'rig-editions__geste',
    ])
    expect(cases(container).map((b) => [b.getAttribute('aria-label'), b.getAttribute('aria-checked')])).toEqual([
      ['Sélectionner Monsieur le Procureur', 'false'], ['Sélectionner Mme SIVERA Brigitte', 'false'], ['Sélectionner SCI DU PARC', 'false'],
    ])
    expect(barre(container)).toBeNull()
  })

  it('« Tout cocher » : partiel puis toutes ; une ligne sortie par le filtre quitte la sélection', () => {
    const { container } = rendre()
    fireEvent.click(cases(container)[1]!)
    expect(toutCocher(container)!.getAttribute('aria-checked')).toBe('mixed')
    expect(rangs(container)[1]!.classList.contains('rig-lm-cochee')).toBe(true)
    expect(barre(container)!.querySelector('.rig-lm-selection__nombre')!.textContent).toBe('1')
    fireEvent.click(toutCocher(container)!)
    expect(toutCocher(container)!.getAttribute('aria-checked')).toBe('true')
    expect(barre(container)!.querySelector('.rig-lm-selection__nombre')!.textContent).toBe('3')
    fireEvent.change(filtre(container)!, { target: { value: 'sci' } })
    expect(barre(container)!.querySelector('.rig-lm-selection__nombre')!.textContent).toBe('1')
    fireEvent.change(filtre(container)!, { target: { value: '' } })
    expect(cases(container).map((b) => b.getAttribute('aria-checked'))).toEqual(['false', 'false', 'true'])
  })

  it('la barre retire les lignes cochées qui se retirent et rétablit les retirées, chacune par son geste', () => {
    // SIVERA retiree ; la SCI, que RIG v2 refuse de supprimer.
    const lignes = editions.map((e, i) => i === 3 ? { ...e, retiree: true } : i === 5 ? { ...e, nonSupprimable: 'Édition déjà émise' } : e)
    const { container, gestes } = rendre(lignes)
    fireEvent.click(toutCocher(container)!)
    expect(actions(container).map((a) => [a.textContent, a.disabled])).toEqual([
      ['Retirer (1)', false], ['Rétablir (1)', false], ['Copier', false], ['Exporter', false],
    ])
    fireEvent.click(actions(container)[0]!)
    expect(gestes()).toEqual([['editionSupprimer', { ligne: 2 }]])
    // Le geste fait, la selection se vide.
    expect(barre(container)).toBeNull()
    fireEvent.click(cases(container)[2]!)
    expect(actions(container).map((a) => [a.textContent, a.disabled, a.title])).toEqual([
      ['Retirer', true, 'Aucun destinataire coché ne se retire'], ['Rétablir', true, "Aucun destinataire coché n'est retiré"],
      ['Copier', false, 'Copier la sélection (collable dans Excel)'], ['Exporter', false, 'Exporter la sélection en CSV'],
    ])
    fireEvent.click(cases(container)[1]!)
    fireEvent.click(actions(container)[1]!)
    expect(gestes()).toEqual([['editionSupprimer', { ligne: 2 }], ['editionRetablir', { ligne: 3 }]])
  })

  // Lot 8 : les actions standard de toute liste a selection multiple, apres celles du panneau.
  it('Copier et Exporter après Retirer / Rétablir : le texte tabulé des lignes cochées et montrées, en-têtes = colonnes ouvertes', async () => {
    const ecrire = vi.fn().mockResolvedValue(undefined)
    const avant = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
    try {
      const { container, gestes } = rendre()
      fireEvent.click(cases(container)[0]!)
      fireEvent.click(cases(container)[2]!)
      expect(toutCocher(container)!.getAttribute('aria-checked')).toBe('mixed')
      expect(actions(container).map((a) => a.textContent)).toEqual(['Retirer (2)', 'Rétablir', 'Copier', 'Exporter'])
      fireEvent.click(actions(container)[2]!)
      await waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
      // Le Procureur : trois canaux qui partent, pas de tribunal. La SCI : l'impression part, le courriel et le tribunal sont connus
      // mais coupes. SIVERA, non cochee, n'y est pas.
      expect(ecrire.mock.calls[0]![0]).toBe([
        'Destinataire\tImpression\tCoffre-fort\tCourriel\tTribunal digital',
        'Monsieur le Procureur\t\\\\srv-print\\GREFFE-01\t3801_PARQUET\tparquet@justice.fr\t',
        'SCI DU PARC\t\\\\srv-print\\GREFFE-01\t\tcompta@amitel.fr (éteint)\tTC GRENOBLE (éteint)',
      ].join('\r\n'))
      // Copier ne touche pas aux editions et garde la selection.
      expect(gestes()).toEqual([])
      expect(barre(container)!.querySelector('.rig-lm-selection__nombre')!.textContent).toBe('2')

      // Le filtre ecarte la SCI : seule la ligne montree part ; une colonne repliee (sans adresse) n'est pas un en-tete.
      fireEvent.change(filtre(container)!, { target: { value: 'procureur' } })
      fireEvent.click(actions(container)[2]!)
      await waitFor(() => expect(ecrire).toHaveBeenCalledTimes(2))
      expect(ecrire.mock.calls[1]![0]).toBe('Destinataire\tImpression\tCoffre-fort\tCourriel\tTribunal digital\r\n'
        + 'Monsieur le Procureur\t\\\\srv-print\\GREFFE-01\t3801_PARQUET\tparquet@justice.fr\t')
      cleanup()
      const sansTribunal = editions.map((e, i) => i === 5 ? { ...e, detail: { ...vide, designation: 'SCI DU PARC' } } : e)
      const autre = rendre(sansTribunal)
      fireEvent.click(toutCocher(autre.container)!)
      fireEvent.click(actions(autre.container)[2]!)
      await waitFor(() => expect(ecrire).toHaveBeenCalledTimes(3))
      expect(ecrire.mock.calls[2]![0]!.split('\r\n')[0]).toBe('Destinataire\tImpression\tCoffre-fort\tCourriel')
    } finally {
      if (avant) Object.defineProperty(navigator, 'clipboard', avant)
      else delete (navigator as { clipboard?: unknown }).clipboard
    }
  })

  it("une seule ligne : ni filtre, ni case, ni barre", () => {
    const { container } = rendre([groupe('Processus : MPC', 0), edition('Monsieur le Procureur', DOC)])
    expect(filtre(container)).toBeNull()
    expect(container.querySelector('.rig-editions__tableau [role="checkbox"]')).toBeNull()
    expect(container.querySelector('.rig-editions__titre')!.children).toHaveLength(0)
  })

  it('en enveloppes : ni filtre ni cases', () => {
    sessionStorage.setItem('rig-editions-enveloppes', 'oui')
    const { container } = rendre()
    expect(container.querySelector('section')!.className).toContain('rig-vged__editions--scene')
    expect(filtre(container)).toBeNull()
    expect(container.querySelector('[aria-label="Tout cocher"]')).toBeNull()
  })
})

// L'HABIT DES REFERENCES (19/12/2026, plan-206476cf, lot 4) : deplie dans la vue du dossier, le tableau des editions est pose dans
// SA carte, un panneau qui suit le reglage Panneaux ; en Clair et en Sombre, la portee y re-declare les jetons de la charte. L'or du
// theme (le document choisi, la ligne ou l'on saisit, Envoyer, le cran choisi) ne les suivait pas. Les lignes sont celles de la liste
// de Commandes web : ni filet ni fond au repos. Les regles de rig-accueil.css sont lues et jouees sur le vrai DOM.
describe('Panneau des editions deplie : l\'habit des references, dans les jetons du panneau', () => {
  const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css'))
  const permis = jetonsDuPanneauCss()
  const suggestions: SuggestionsEditions = { imp: ['IMP-GREFFE-02'], cof: [], mel: ['b.sivera@greffe.fr'], trib: [], catalogue: { imp: [], cof: [] } }
  // Une ligne retiree, une ajoutee, un courriel en erreur, une case figee : tous les etats d'une ligne et d'un champ.
  const lignes = editions.map((e, i) => i === 2 ? { ...e, retiree: true } : i === 5 ? { ...e, nouvelle: true } : e)
  function dansLeDossier(barre: Partial<ProprietesEditions> = {}) {
    const { container } = render(<div className="rig-vged"><EditionsDossier editions={lignes} replie={false} hauteur={360} plan={vi.fn<GestePlan>()}
      erreurs={[{ ligne: 3, canal: 'mel', message: 'Le courriel coche n\'a pas d\'adresse.' }]}
      figees={[{ ligne: 5, canal: 'imp', cibleSeule: false, motif: 'Non modifiable.' }]} suggestions={suggestions} {...barre} /></div>)
    return container.querySelector('section')!
  }

  it('dans la vue du dossier, la carte depliee est un panneau ; montee dans une commande web, celui de la commande la porte', () => {
    expect(dansLeDossier().querySelector('.rig-editions__panneau > .rig-editions__carte')!.className).toBe('rig-editions__carte rig-editions__corps rig-panneau')
    cleanup()
    expect(dansLeDossier({ integre: true }).querySelector('.rig-editions__carte')!.className).toBe('rig-editions__carte rig-editions__corps')
  })

  it('documents, rangement, tableau, champs allumes, eteints, vides, en erreur et figes, liste des suggestions : chaque couleur est un jeton du panneau', () => {
    const section = dansLeDossier()
    // Le test ne passe pas a vide : tous les etats sont rendus, la liste des suggestions ouverte dans la carte.
    for (const etat of ['allume', 'eteint', 'vide', 'erreur', 'fige'])
      expect(section.querySelector('.rig-editions__champ--' + etat), etat).not.toBeNull()
    for (const e of ['rang--retiree', 'rang--nouvelle', 'document--choisi', 'par-choix--actif', 'mode--actif', 'nouvelle'])
      expect(section.querySelector('.rig-editions__' + e), e).not.toBeNull()
    fireEvent.click(section.querySelector('.rig-editions__rang:not(.rig-editions__rang--retiree) .rig-editions__champ--allume:not(.rig-editions__champ--fige) .rig-editions__saisie')!)
    expect(section.querySelector('.rig-editions__carte .rig-suggestions[role="listbox"] [aria-selected]')).not.toBeNull()
    expect(horsDuPanneau(section, regles, permis)).toEqual([])
  })

  it('jumeau : l\'or du theme d\'avant serait vu sur le document choisi et Envoyer ; leurs jetons passent', () => {
    const section = dansLeDossier()
    const essai = (selecteur: string, declarations: string) => horsDuPanneau(section, [{ selecteur, declarations }], permis)
    expect(essai('.rig-editions__document--choisi', 'background: linear-gradient(90deg, var(--rig-or) 0 3px, transparent 3px)')).toHaveLength(1)
    expect(essai('.rig-editions__valider', 'background: var(--rig-or); color: var(--rig-or-texte)')).toHaveLength(2)
    expect(essai('.rig-editions__valider', 'background: var(--rig-accent); color: var(--rig-surface)')).toEqual([])
  })

  it('les lignes du tableau et des documents sont douces : ni filet ni fond au repos, la ligne choisie en carte teintee d\'accent', () => {
    const section = dansLeDossier()
    const de = (e: Element) => auRepos(e, regles).map((r) => r.declarations).join(';')
    const rang = section.querySelector('.rig-editions__rang:not(.rig-editions__rang--tete):not(.rig-editions__rang--nouvelle)')!
    expect(de(rang)).toContain('border-radius: 12px')
    expect(de(rang)).not.toMatch(/border(?:-top)?: 1px/)
    expect(de(rang)).not.toMatch(/background/)
    expect(regles.find((r) => r.selecteur === '.rig-editions__rang:not(.rig-editions__rang--tete):focus-within')!.declarations)
      .toContain('color-mix(in srgb, var(--rig-surface) 88%, var(--rig-accent))')
    expect(de(section.querySelector('.rig-editions__document--choisi')!)).toContain('color-mix(in srgb, var(--rig-surface) 88%, var(--rig-accent))')
    // Les titres masquent les lignes qui défilent. Seule la carte porte le flou.
    for (const tete of ['.rig-editions__rang--tete', '.rig-editions__par']) {
      const style = de(section.querySelector(tete)!)
      expect(style, tete).toContain('position: sticky')
      expect(style, tete).toContain('background: var(--rig-surface)')
      expect(style, tete).not.toContain('backdrop-filter')
    }
  })
})

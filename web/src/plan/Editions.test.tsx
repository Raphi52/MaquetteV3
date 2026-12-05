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

  // LA BARRE : le seul bouton « Envoyer », au meme endroit replie comme deplie (demandes du 03 et du
  // 04/12/2026 : « Annuler » retire, « Valider » renomme « Envoyer »).
  const boutons = (c: HTMLElement) => [...c.querySelectorAll('.rig-editions__barre > .rig-editions__actions > button')] as HTMLButtonElement[]

  it.each([true, false])('replie=%s : la barre, derniere du panneau, porte le seul bouton Envoyer', (replie) => {
    const { container } = rendre(editions, replie)
    const panneau = container.querySelector('section')!
    expect(panneau.lastElementChild!.className).toBe('rig-editions__barre')
    expect(boutons(container).map((b) => [b.textContent, b.disabled, b.getAttribute('title')]))
      .toEqual([['Envoyer', false, 'Envoyer les éditions']])
    expect(container.querySelector('.rig-editions__annuler')).toBeNull()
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

  // LES SUGGESTIONS (demande du 04/12/2026, « faut de l'autocomplete dans mon panel d'éditions ») : chaque champ
  // d'un canal ouvre la liste de son canal, que le C# remplit. Plus de <datalist> natif (« cet autocomplete est
  // super moche », 04/12/2026) : la liste de ChampSuggere, filtrée par la frappe, au clavier comme à la souris.
  const suggestions = { imp: ['\\\\srv-print\\GREFFE-01', 'IMP-GREFFE-02'], cof: ['3801_PARQUET'],
                        mel: ['b.sivera@greffe.fr', 'parquet@justice.fr'], trib: [] }
  const liste = () => document.querySelector('[role="listbox"]')
  // Les suggestions de la liste, sans sa ligne « Ajouter » (ajout()).
  const options = () => [...(liste()?.querySelectorAll('[role="option"]:not(.rig-suggestions__ajouter)') ?? [])]
  const ajout = () => liste()?.querySelector('[role="option"].rig-suggestions__ajouter') ?? null
  const valeurs = () => options().map((o) => o.textContent)
  const saisies = (r: Element) => champs(r).map((c) => c.querySelector('.rig-editions__saisie') as HTMLInputElement)

  it("chaque champ ouvre au clic les valeurs de son canal, les mêmes sur chaque ligne, sans l'historique du navigateur", () => {
    const { container } = rendre(editions, false, 360, { suggestions })
    const [procureur, sivera] = rangs(container)
    expect(container.querySelector('datalist')).toBeNull()
    // Chaque canal a sa liste, meme sans valeur a proposer (le Tribunal digital : on peut y ajouter) ; aucun n'a l'historique du navigateur.
    expect(saisies(procureur!).map((s) => [s.getAttribute('role'), s.getAttribute('autocomplete'), s.getAttribute('list')]))
      .toEqual([['combobox', 'off', null], ['combobox', 'off', null], ['combobox', 'off', null], ['combobox', 'off', null]])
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
    const imp = saisies(rangs(container)[0]!)[0]!
    fireEvent.focus(imp)
    // Fleche bas ouvre la liste sur la valeur du champ (la premiere), puis descend et revient en haut.
    fireEvent.keyDown(imp, { key: 'ArrowDown' })
    const choisie = () => options().findIndex((o) => o.getAttribute('aria-selected') === 'true')
    expect([valeurs(), choisie()]).toEqual([suggestions.imp, 0])
    fireEvent.keyDown(imp, { key: 'ArrowDown' })
    expect(choisie()).toBe(1)
    fireEvent.keyDown(imp, { key: 'ArrowDown' })
    expect(choisie()).toBe(0)
    fireEvent.keyDown(imp, { key: 'ArrowUp' })
    expect(choisie()).toBe(1)
    // Echap est traitee (ecouterEchap la laisse alors passer) ; liste fermee, Echap repart vers l'affaire.
    expect(fireEvent.keyDown(imp, { key: 'Escape' })).toBe(false)
    expect(liste()).toBeNull()
    expect(fireEvent.keyDown(imp, { key: 'Escape' })).toBe(true)
    fireEvent.keyDown(imp, { key: 'ArrowUp' })
    expect(liste()).not.toBeNull()
    fireEvent.keyDown(imp, { key: 'Tab' })
    expect(liste()).toBeNull()
    expect(gestes()).toEqual([])
  })

  // LE BOUTON « AJOUTER » (demande du 05/12/2026, « faut un bouton pour pouvoir ajouter d'autres trucs qui sont pas proposés ») :
  // une valeur tapée qu'aucune suggestion ne porte a la dernière ligne de la liste ; la prendre la garde dans le champ et la
  // remonte au C# (« editionAjouterValeur »), qui la retient et la propose ensuite partout.
  it("une valeur qui n'est pas proposée s'ajoute par la dernière ligne de la liste, au clavier ou au clic", () => {
    const { container, gestes } = rendre(editions, false, 360, { suggestions })
    const cof = saisies(rangs(container)[1]!)[1]!
    fireEvent.focus(cof)
    fireEvent.input(cof, { target: { value: '3801_HUIS' } })
    expect(valeurs()).toEqual([])
    expect(ajout()!.textContent).toBe('Ajouter « 3801_HUIS »')
    expect(ajout()!.querySelector('b')!.textContent).toBe('3801_HUIS')
    fireEvent.keyDown(cof, { key: 'ArrowDown' })
    expect([cof.getAttribute('aria-activedescendant'), ajout()!.getAttribute('aria-selected')]).toEqual([ajout()!.id, 'true'])
    expect(fireEvent.keyDown(cof, { key: 'Enter' })).toBe(false)
    expect([liste(), cof.value]).toEqual([null, '3801_HUIS'])
    // Au clic, sous les suggestions qui contiennent la frappe, separee d'elles ; la valeur est prise sans ses blancs.
    fireEvent.input(cof, { target: { value: ' 3801 ' } })
    expect(valeurs()).toEqual(['3801_PARQUET'])
    expect(ajout()!.classList.contains('rig-suggestions__ajouter--apres')).toBe(true)
    fireEvent.click(ajout()!)
    expect([liste(), cof.value]).toEqual([null, '3801'])
    expect(gestes()).toEqual([
      ['editionModifier', { ligne: 3, canal: 'cof', valeur: '3801_HUIS' }],
      ['editionAjouterValeur', { canal: 'cof', valeur: '3801_HUIS' }],
      ['editionModifier', { ligne: 3, canal: 'cof', valeur: ' 3801 ' }],
      ['editionModifier', { ligne: 3, canal: 'cof', valeur: '3801' }],
      ['editionAjouterValeur', { canal: 'cof', valeur: '3801' }],
    ])
  })

  it("rien à ajouter pour une valeur déjà proposée (sans la casse) ; un canal sans suggestion propose l'ajout", () => {
    const { container } = rendre(editions, false, 360, { suggestions })
    const [procureur, sivera] = rangs(container)
    const cof = saisies(sivera!)[1]!
    fireEvent.focus(cof)
    fireEvent.input(cof, { target: { value: '3801_parquet' } })
    expect([valeurs(), ajout()]).toEqual([['3801_PARQUET'], null])
    fireEvent.blur(cof)
    // Au clic sur une valeur deja proposee : la liste, sans « Ajouter ».
    const mel = saisies(procureur!)[2]!
    fireEvent.click(mel)
    expect([valeurs(), ajout()]).toEqual([suggestions.mel, null])
    fireEvent.blur(mel)
    // Le Tribunal digital ne propose rien : la frappe n'ouvre que « Ajouter ».
    const trib = saisies(sivera!)[3]!
    fireEvent.click(trib)
    expect(liste()).toBeNull()
    fireEvent.input(trib, { target: { value: 'TC LYON' } })
    expect([valeurs(), ajout()!.textContent]).toEqual([[], 'Ajouter « TC LYON »'])
  })

  it("choisir une suggestion remonte la valeur, comme une frappe ; un champ figé n'en propose pas", () => {
    const figees = [{ ligne: 2, canal: 'cof', cibleSeule: false, motif: 'Non modifiable dans la phase « 4 - Impression ».' }]
    const { container, gestes } = rendre(editions, false, 360, { suggestions, figees })
    const [procureur, sivera] = rangs(container)
    const fige = saisies(procureur!)[1]!
    expect(fige.getAttribute('role')).toBeNull()
    fireEvent.click(fige)
    fireEvent.keyDown(fige, { key: 'ArrowDown' })
    expect(liste()).toBeNull()
    fireEvent.input(saisies(sivera!)[1]!, { target: { value: '3801_PARQUET' } })
    expect(gestes()).toEqual([['editionModifier', { ligne: 3, canal: 'cof', valeur: '3801_PARQUET' }]])
  })

  // LA FILE DES EDITIONS DE LA BASE (plan-8b84ee34, lot 3) : le C# dit ce que montre un tableau vide
  // et quelles cases sont figees ; le panneau les rend.
  it("sans édition en attente : le tableau dit ce que le C# lui donne", () => {
    const { container } = rendre([], false, 360, { vide: 'Aucune édition en attente' })
    expect(container.querySelector('.rig-editions__tableau .rig-suivi__vide')!.textContent).toBe('Aucune édition en attente')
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
})

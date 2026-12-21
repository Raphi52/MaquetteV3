import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { EcranModelesCourriers } from './EcranModelesCourriers'
import {
  Corps, CourrierInitial, DossiersExemple, Fenetre, Page, essayer, joindre, lireJetons, passagesTouches, pixels,
} from './modelesCourriers/courrier'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => {
  cleanup()
  retirerFauxPont()
  vi.restoreAllMocks()
  document.body.classList.remove('rig-mc-imprime')
})

const lettre = () => screen.getByRole('region', { name: 'La lettre' })
const zones = () => within(lettre()).getAllByRole('textbox')
const zone = (n: number) => zones()[n - 1]!
// Les zones dans l'ordre de la feuille : la fenetre d'adresse (1 a 4), puis le corps (5 « Grenoble, le », 7 « Madame, Monsieur, »,
// 11 « Faute de régularisation », 13 la formule de fin, 14 la signature).

/** Pose le curseur dans une zone : apres <c>decalage</c> caracteres du noeud <c>enfant</c> (texte), ou a la fin. */
function curseur(el: HTMLElement, enfant?: number, decalage?: number) {
  const r = document.createRange()
  const n = enfant === undefined ? undefined : el.childNodes[enfant]
  if (n && decalage !== undefined) r.setStart(n, decalage)
  else r.setStart(el, el.childNodes.length)
  r.collapse(true)
  const s = window.getSelection()!
  s.removeAllRanges()
  s.addRange(r)
}

const taper = (el: HTMLElement, ...touches: string[]) => { for (const key of touches) fireEvent.keyDown(el, { key }) }

/** Ecrit des caracteres comme l'application les recoit : un « beforeinput » par caractere, SANS appui de touche (AltGr, touche morte,
 *  methode de saisie, message WM_CHAR du bureau cache). Le caractere que l'ecran n'a pas retenu s'ajoute au texte, comme le ferait le
 *  navigateur. */
function saisir(el: HTMLElement, texte: string) {
  for (const data of texte) {
    const insere = fireEvent(el, new InputEvent('beforeinput', { inputType: 'insertText', data, bubbles: true, cancelable: true }))
    if (insere) {
      el.append(data)
      fireEvent.input(el)
    }
  }
}

/** La feuille imprimee : le portail hors de l'application. */
const feuilleImprimee = () => document.body.querySelector<HTMLElement>(':scope > .rig-mc-impression .rig-mc-feuille')!
const textesParagraphes = (racine: ParentNode) => [...racine.querySelectorAll('.rig-mc-para')].map((p) => p.textContent)

describe('modelesCourriers/courrier', () => {
  it('la page est celle du modèle G38DCARELANCE1 : A4, marges, fenêtre d’adresse', () => {
    expect(Page).toEqual({ largeur: 595.3, hauteur: 841.9, haut: 55.15, droite: 70.85, bas: 70.85, gauche: 56.7 })
    expect(Fenetre).toEqual({ x: 322.85, y: 141.75, largeur: 257.4, hauteur: 113.1 })
    expect(Corps.largeur).toBeCloseTo(467.75, 2)
    expect(Corps.fin).toBeCloseTo(771.05, 2)
    expect(pixels(Page.largeur)).toBeCloseTo(793.73, 1)
  })

  it('l’essai trouve les quatre dossiers à revoir, et oublie un champ que la lettre n’utilise plus', () => {
    const r = essayer(CourrierInitial, DossiersExemple)
    const parNumero = Object.fromEntries(r.map((x) => [x.dossier.numero, x.problemes]))
    expect(r.filter((x) => x.problemes.length > 0).map((x) => x.dossier.numero)).toEqual(['2019B00412', '2011B02233', '2021B00877', '2009B00954'])
    expect(parNumero['2019B00412']).toEqual(['Représentant légal vide dans ce dossier'])
    expect(parNumero['2011B02233']).toEqual(['Date de clôture vide dans ce dossier'])
    expect(parNumero['2021B00877']).toEqual(['Adresse du siège trop longue pour la fenêtre de l’enveloppe (43 caractères, 38 au plus)'])
    expect(parNumero['2009B00954']![0]).toMatch(/^Raison sociale trop longue/)
    const sansRepresentant = CourrierInitial.map((p) => (p.id === 'd2' ? { ...p, jetons: [{ texte: 'À l’attention du représentant légal' }] } : p))
    expect(essayer(sansRepresentant, DossiersExemple).find((x) => x.dossier.numero === '2019B00412')!.problemes).toEqual([])
  })

  it('une lettre qui déborde de la page (mesuré) est à revoir', () => {
    const r = essayer(CourrierInitial, DossiersExemple, new Map([['2018B00231', 20.4]]))
    expect(r[0]!.problemes).toEqual(['La lettre dépasse la page de 21 pt : la fin partirait sur une page 2'])
  })

  it('lit la zone editable : texte et pastilles par leur champ, sans les balises ni le <br> du navigateur', () => {
    const div = document.createElement('div')
    div.innerHTML = 'Madame <span data-champ="DENOMINATION">ATELIERS DU GRÉSIVAUDAN</span><span>, bonjour</span>\u00A0!<br>'
    expect(lireJetons(div)).toEqual([{ texte: 'Madame ' }, { champ: 'DENOMINATION' }, { texte: ', bonjour !' }])
    expect(joindre([{ texte: 'a' }], [{ texte: 'b' }, { champ: 'SIREN' }])).toEqual([{ texte: 'ab' }, { champ: 'SIREN' }])
  })

  it('un passage commun change est repere', () => {
    const avant = [...CourrierInitial]
    const change = avant.map((p) => (p.id === 'p9' ? { ...p, jetons: [{ texte: 'Bien à vous.' }] } : p))
    expect(passagesTouches(avant, change)).toEqual(['FORMULE_FIN'])
    expect(passagesTouches(avant, avant)).toEqual([])
  })
})

describe('EcranModelesCourriers', () => {
  it('la lettre est la feuille du modele, remplie avec le dossier : les pastilles montrent les valeurs', () => {
    render(<EcranModelesCourriers />)
    expect(zones()).toHaveLength(14)
    const representant = zone(2).querySelector('[data-champ="REPRESENTANT"]')!
    expect(representant.textContent).toBe('Mme Claire Rolland, Présidente')
    expect(representant.getAttribute('title')).toBe('Champ : Représentant légal')
    expect(representant.getAttribute('contenteditable')).toBe('false')
    expect(zone(5).textContent).toBe('Grenoble, le 21/12/2026')
    const feuille = lettre().querySelector<HTMLElement>('.rig-mc-feuille')!
    expect([feuille.style.width, feuille.style.height]).toEqual(['595.3pt', '841.9pt'])
    expect(lettre().querySelector<HTMLElement>('.rig-mc-fenetre')!.style.left).toBe('322.85pt')
    const commun = screen.getByRole('group', { name: 'Passage commun : Formule de fin et signature' })
    expect(within(commun).getAllByRole('textbox')).toHaveLength(2)
    expect(commun.textContent).toContain('179')
    expect(screen.getByText('1 page A4')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Enregistrer…' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('la feuille imprimee est la meme que la feuille de l’ecran, et suit chaque frappe', () => {
    render(<EcranModelesCourriers />)
    expect(textesParagraphes(feuilleImprimee())).toEqual(textesParagraphes(lettre().querySelector('.rig-mc-feuille')!))
    // Les classes qui font la mise en page sont les memes, paragraphe par paragraphe (droite, gras, corps).
    const classes = (racine: ParentNode) => [...racine.querySelectorAll('.rig-mc-para')].map((p) =>
      [...p.classList].filter((c) => c !== 'rig-mc-para--modifie').join(' '))
    expect(classes(feuilleImprimee())).toEqual(classes(lettre().querySelector('.rig-mc-feuille')!))
    const z = zone(11)
    z.append(' Merci.')
    fireEvent.input(z)
    expect(textesParagraphes(feuilleImprimee())[10]).toMatch(/vos comptes\. Merci\.$/)
    // Rien de l'ecran dans la feuille imprimee : ni zone editable, ni aide.
    expect(feuilleImprimee().querySelector('[contenteditable], .rig-mc-ecran-seul')).toBeNull()
  })

  it('changer de dossier remplit la lettre avec ses valeurs ; un champ vide ne prend aucune place', () => {
    render(<EcranModelesCourriers />)
    fireEvent.change(screen.getByRole('combobox', { name: 'Dossier de la lettre' }), { target: { value: '2' } })
    expect(zone(1).textContent).toBe('TRANSPORTS MOREL ET FILS')
    const vide = zone(2).querySelector<HTMLElement>('[data-champ="REPRESENTANT"]')!
    expect(vide.textContent).toBe('\u200B')
    expect(vide.className).toContain('rig-mc-pastille--vide')
    expect(vide.title).toBe('Champ : Représentant légal — vide dans ce dossier')
    fireEvent.click(screen.getByRole('button', { name: 'Afficher les repères' }))
    expect(lettre().closest('.rig-mc')!.className).toContain('rig-mc-repere')
  })

  it('« { » ouvre la liste des champs ; taper filtre, Entree insere la pastille (valeur du dossier) au curseur', () => {
    render(<EcranModelesCourriers />)
    const z = zone(7)   // « Madame, Monsieur, »
    z.focus()
    curseur(z)
    // Defaut vu dans l'application le 21/12/2026 : « {repr » arrivait en texte, l'ecran ne guettait que l'appui de la touche « { ».
    saisir(z, '{')
    const liste = screen.getByRole('listbox', { name: 'Champs à insérer' })
    expect(within(liste).getAllByRole('option').length).toBeGreaterThan(5)
    saisir(z, 'repr')
    expect(within(liste).getAllByRole('option').map((o) => o.querySelector('span')?.textContent)).toEqual(['Représentant légal'])
    expect(z.textContent).toBe('Madame, Monsieur,')
    taper(z, 'Enter')
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(z.querySelector('[data-champ="REPRESENTANT"]')?.textContent).toBe('Mme Claire Rolland, Présidente')
    expect(z.className).toContain('rig-mc-para--modifie')
    expect(textesParagraphes(feuilleImprimee())[6]).toBe('Madame, Monsieur,Mme Claire Rolland, Présidente')
    fireEvent.click(screen.getByRole('tab', { name: /À essayer/ }))
    expect(within(screen.getByRole('list', { name: 'Gestes à essayer' })).getAllByText('Fait')).toHaveLength(1)
  })

  it('Echap referme la liste des champs sans rien inserer', () => {
    render(<EcranModelesCourriers />)
    const z = zone(7)
    z.focus()
    curseur(z)
    saisir(z, '{')
    taper(z, 'Escape')
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(z.querySelector('[data-champ]')).toBeNull()
    saisir(z, '!')
    expect(z.textContent).toBe('Madame, Monsieur,!')
  })

  it('l’essai liste les dossiers à revoir et suit la lettre ; un dossier cliqué remplit la lettre', () => {
    render(<EcranModelesCourriers />)
    fireEvent.click(screen.getByRole('tab', { name: 'Essai sur dossiers' }))
    fireEvent.click(screen.getByRole('button', { name: 'Essayer sur les 8 dossiers' }))
    const resultat = screen.getByRole('list', { name: 'Résultat de l’essai' })
    expect(within(resultat).getAllByText('À revoir')).toHaveLength(4)
    fireEvent.click(within(resultat).getByRole('button', { name: /TRANSPORTS MOREL/ }))
    expect(zone(1).textContent).toBe('TRANSPORTS MOREL ET FILS')
    // L'agent retire la pastille du representant : ce dossier passe.
    const z = zone(2)
    z.querySelector('[data-champ="REPRESENTANT"]')!.remove()
    fireEvent.input(z)
    expect(within(resultat).getAllByText('À revoir')).toHaveLength(3)
  })

  it('une lettre qui ne tient pas sur la page (hauteur mesuree) est signalee, et ne s’imprime pas', () => {
    // jsdom ne met rien en page : la hauteur du corps est simulee d'apres la longueur de son texte (1 pt pour 4 caracteres : la lettre
    // d'origine, environ 1 200 caracteres, tient dans les 504 pt du corps).
    vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockImplementation(function (this: HTMLElement) {
      return this.dataset.mesure ? pixels((this.textContent ?? '').length / 4) : 0
    })
    render(<EcranModelesCourriers />)
    expect(screen.getByText('1 page A4')).toBeTruthy()
    const z = zone(12)
    z.append(' Texte ajouté.'.repeat(80))
    fireEvent.input(z)
    expect(screen.getByText('Ne tient pas sur la page')).toBeTruthy()
    expect(within(lettre()).getByRole('note').textContent).toMatch(/^Fin de la page : \d+ pt de texte n’y tiennent pas$/)
    expect((screen.getByRole('button', { name: 'Imprimer…' }) as HTMLButtonElement).disabled).toBe(true)
    expect((screen.getByRole('button', { name: 'Aperçu PDF' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(screen.getByRole('tab', { name: 'Essai sur dossiers' }))
    fireEvent.click(screen.getByRole('button', { name: 'Essayer sur les 8 dossiers' }))
    expect(screen.getAllByText(/^La lettre dépasse la page de \d+ pt/)).toHaveLength(8)
  })

  it('Imprimer… imprime la feuille seule, le temps de l’impression', () => {
    render(<EcranModelesCourriers />)
    let pendant = false
    vi.spyOn(window, 'print').mockImplementation(() => { pendant = document.body.classList.contains('rig-mc-imprime') })
    fireEvent.click(screen.getByRole('button', { name: 'Imprimer…' }))
    expect(pendant).toBe(true)
    window.dispatchEvent(new Event('afterprint'))
    expect(document.body.classList.contains('rig-mc-imprime')).toBe(false)
  })

  it('Aperçu PDF passe par le pont, feuille seule le temps de la fabrication', async () => {
    let pendant = false
    const pont = installerFauxPont({
      'EcranModelesCourriers.Pdf': () => { pendant = document.body.classList.contains('rig-mc-imprime'); return 'C:\\Temp\\courrier-2018B00231.pdf' },
    })
    render(<EcranModelesCourriers />)
    fireEvent.click(screen.getByRole('button', { name: 'Aperçu PDF' }))
    expect((await screen.findByRole('status')).textContent).toContain('courrier-2018B00231.pdf')
    expect(pont.appels).toHaveBeenCalledWith('EcranModelesCourriers.Pdf', '2018B00231', true)
    expect(pendant).toBe(true)
    expect(document.body.classList.contains('rig-mc-imprime')).toBe(false)
  })

  it('un passage commun modifié : l’enregistrement demande « les 179 » ou « ce courrier seulement », puis une version se rétablit', () => {
    render(<EcranModelesCourriers />)
    const z = zone(13)
    z.textContent = 'Recevez, Madame, Monsieur, nos salutations.'
    fireEvent.input(z)
    expect(screen.getByText('Passage commun modifié : touchera 179 modèles')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer…' }))
    const dialogue = screen.getByRole('dialog', { name: 'Enregistrer une version' })
    expect(dialogue.textContent).toContain('179 modèles de la base de test')
    expect(dialogue.textContent).toContain('4 dossiers à revoir')
    fireEvent.click(within(dialogue).getByRole('radio', { name: /Ce courrier seulement/ }))
    fireEvent.click(within(dialogue).getByRole('button', { name: 'Enregistrer la version 2' }))
    expect(screen.queryByRole('group', { name: /Passage commun/ })).toBeNull()
    expect(zone(13).textContent).toBe('Recevez, Madame, Monsieur, nos salutations.')
    expect(screen.getByRole('status').textContent).toContain('Version 2 enregistrée')
    fireEvent.click(screen.getByRole('tab', { name: 'Versions (2)' }))
    expect(screen.getByText('1 paragraphe modifié ; formule propre à ce courrier')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Rétablir la version 1' }))
    expect(zone(13).textContent).toBe('Veuillez agréer, Madame, Monsieur, nos salutations distinguées.')
    expect(screen.getByRole('group', { name: 'Passage commun : Formule de fin et signature' })).toBeTruthy()
  })

  it('Entrée coupe le paragraphe au curseur ; Retour arrière en début le recolle', () => {
    render(<EcranModelesCourriers />)
    const z = zone(7)
    z.focus()
    curseur(z, 0, 7)   // apres « Madame, »
    taper(z, 'Enter')
    expect(zones()).toHaveLength(15)
    expect(zone(7).textContent).toBe('Madame,')
    expect(zone(8).textContent).toBe(' Monsieur,')
    expect(document.activeElement).toBe(zone(8))
    curseur(zone(8), 0, 0)
    taper(zone(8), 'Backspace')
    expect(zones()).toHaveLength(14)
    expect(zone(7).textContent).toBe('Madame, Monsieur,')
  })

  it('Retour arrière en tête du corps ne recolle pas le corps à l’adresse', () => {
    render(<EcranModelesCourriers />)
    const z = zone(5)
    z.focus()
    curseur(z, 0, 0)
    taper(z, 'Backspace')
    expect(zones()).toHaveLength(14)
  })
})

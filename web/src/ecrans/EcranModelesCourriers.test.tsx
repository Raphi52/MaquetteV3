import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { EcranModelesCourriers } from './EcranModelesCourriers'
import {
  CourrierInitial, DossiersExemple, LignesParPage, essayer, joindre, lignesEstimees, lireJetons, passagesTouches, type Paragraphe,
} from './modelesCourriers/courrier'

afterEach(cleanup)

const zones = () => screen.getAllByRole('textbox')
const zone = (n: number) => zones()[n - 1]!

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

describe('modelesCourriers/courrier', () => {
  it('la relance d’origine tient sur une page pour chaque dossier d’exemple', () => {
    for (const d of DossiersExemple) expect(lignesEstimees(CourrierInitial, d)).toBeLessThanOrEqual(LignesParPage)
  })

  it('l’essai trouve les quatre dossiers à revoir, et oublie un champ que le modèle n’utilise plus', () => {
    const r = essayer(CourrierInitial, DossiersExemple)
    const parNumero = Object.fromEntries(r.map((x) => [x.dossier.numero, x.problemes]))
    expect(r.filter((x) => x.problemes.length > 0).map((x) => x.dossier.numero)).toEqual(['2019B00412', '2011B02233', '2021B00877', '2009B00954'])
    expect(parNumero['2019B00412']).toEqual(['Représentant légal vide dans ce dossier'])
    expect(parNumero['2011B02233']).toEqual(['Date de clôture vide dans ce dossier'])
    expect(parNumero['2021B00877']).toEqual(['Adresse du siège trop longue pour la fenêtre de l’enveloppe (43 caractères, 38 au plus)'])
    expect(parNumero['2009B00954']![0]).toMatch(/^Raison sociale trop longue/)
    const sansRepresentant = CourrierInitial.map((p) => (p.id === 'p3' ? { ...p, jetons: [{ texte: 'À l’attention du représentant légal' }] } : p))
    expect(essayer(sansRepresentant, DossiersExemple).find((x) => x.dossier.numero === '2019B00412')!.problemes).toEqual([])
  })

  it('une lettre trop longue passe sur deux pages', () => {
    const long: Paragraphe = { id: 'x', jetons: [{ texte: 'Texte ajouté. '.repeat(40) }] }
    expect(essayer([...CourrierInitial, long], DossiersExemple).every((x) => x.problemes.includes('La lettre passe sur deux pages'))).toBe(true)
  })

  it('lit la zone editable : texte et pastilles, sans les balises ni le <br> que pose le navigateur', () => {
    const div = document.createElement('div')
    div.innerHTML = 'Madame <span data-champ="DENOMINATION">Raison sociale</span><span>, bonjour</span>\u00A0!<br>'
    expect(lireJetons(div)).toEqual([{ texte: 'Madame ' }, { champ: 'DENOMINATION' }, { texte: ', bonjour !' }])
    expect(joindre([{ texte: 'a' }], [{ texte: 'b' }, { champ: 'SIREN' }])).toEqual([{ texte: 'ab' }, { champ: 'SIREN' }])
  })

  it('un passage commun change, ou detache de son passage, est repere', () => {
    const avant = [...CourrierInitial]
    const change = avant.map((p) => (p.id === 'p12' ? { ...p, jetons: [{ texte: 'Bien à vous.' }] } : p))
    expect(passagesTouches(avant, change)).toEqual(['FORMULE_FIN'])
    expect(passagesTouches(avant, avant)).toEqual([])
  })
})

describe('EcranModelesCourriers', () => {
  it('montre le modele en pastilles, la lettre remplie et le passage commun', () => {
    render(<EcranModelesCourriers />)
    expect(zones()).toHaveLength(13)
    expect(zone(3).querySelector('[data-champ="REPRESENTANT"]')?.textContent).toBe('Représentant légal')
    expect(zone(3).querySelector('[data-champ]')?.getAttribute('contenteditable')).toBe('false')
    const lettre = screen.getByRole('region', { name: 'La lettre remplie' })
    expect(within(lettre).getByText('Mme Claire Rolland, Présidente')).toBeTruthy()
    const commun = screen.getByRole('group', { name: 'Passage commun : Formule de fin et signature' })
    expect(commun.textContent).toContain('179 modèles')
    expect(within(commun).getAllByRole('textbox')).toHaveLength(2)
    expect(screen.getByText(/1 page · ≈ \d+\/36 lignes/)).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Enregistrer…' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('« { » ouvre la liste des champs ; taper filtre, Entree insere la pastille au curseur', () => {
    render(<EcranModelesCourriers />)
    const z = zone(8)   // « Madame, Monsieur, »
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
    expect(z.querySelector('[data-champ="REPRESENTANT"]')).toBeTruthy()
    const lettre = screen.getByRole('region', { name: 'La lettre remplie' })
    expect(within(lettre).getByRole('button', { name: /^Madame, Monsieur,Mme Claire Rolland/ })).toBeTruthy()
    expect(z.className).toContain('rig-mc-para--modifie')
    fireEvent.click(screen.getByRole('tab', { name: /À essayer/ }))
    const guide = screen.getByRole('list', { name: 'Gestes à essayer' })
    expect(within(guide).getAllByText('Fait')).toHaveLength(1)
  })

  it('Echap referme la liste des champs sans rien inserer', () => {
    render(<EcranModelesCourriers />)
    const z = zone(8)
    z.focus()
    curseur(z)
    saisir(z, '{')
    taper(z, 'Escape')
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(z.querySelector('[data-champ]')).toBeNull()
    saisir(z, '!')
    expect(z.textContent).toBe('Madame, Monsieur,!')
  })

  it('un clic sur une phrase de la lettre met le curseur dans son paragraphe du modele', () => {
    render(<EcranModelesCourriers />)
    const lettre = screen.getByRole('region', { name: 'La lettre remplie' })
    fireEvent.click(within(lettre).getByRole('button', { name: /^Faute de régularisation/ }))
    expect(document.activeElement).toBe(zone(11))
    expect(zone(11).className).toContain('rig-mc-para--vu')
  })

  it('l’essai liste les dossiers a revoir et suit le modele ; un dossier clique remplit la lettre', () => {
    render(<EcranModelesCourriers />)
    fireEvent.click(screen.getByRole('tab', { name: 'Essai sur dossiers' }))
    fireEvent.click(screen.getByRole('button', { name: 'Essayer sur les 8 dossiers' }))
    const resultat = screen.getByRole('list', { name: 'Résultat de l’essai' })
    expect(within(resultat).getAllByText('À revoir')).toHaveLength(4)
    fireEvent.click(within(resultat).getByRole('button', { name: /TRANSPORTS MOREL/ }))
    const lettre = screen.getByRole('region', { name: 'La lettre remplie' })
    expect(within(lettre).getByText('[Représentant légal vide]')).toBeTruthy()
    // L'agent retire la pastille du representant : ce dossier passe.
    const z = zone(3)
    z.querySelector('[data-champ="REPRESENTANT"]')!.remove()
    fireEvent.input(z)
    expect(within(resultat).getAllByText('À revoir')).toHaveLength(3)
  })

  it('un passage commun modifie : l’enregistrement demande « les 179 » ou « ce courrier seulement », puis une version se retablit', () => {
    render(<EcranModelesCourriers />)
    const z = zone(12)
    z.textContent = 'Recevez, Madame, Monsieur, nos salutations.'
    fireEvent.input(z)
    expect(screen.getByText('Modifié : touchera 179 modèles')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer…' }))
    const dialogue = screen.getByRole('dialog', { name: 'Enregistrer une version' })
    expect(dialogue.textContent).toContain('179 modèles de la base de test')
    expect(dialogue.textContent).toContain('4 dossiers à revoir')
    fireEvent.click(within(dialogue).getByRole('radio', { name: /Ce courrier seulement/ }))
    fireEvent.click(within(dialogue).getByRole('button', { name: 'Enregistrer la version 2' }))
    expect(screen.queryByRole('group', { name: /Passage commun/ })).toBeNull()
    expect(zone(12).textContent).toBe('Recevez, Madame, Monsieur, nos salutations.')
    expect(screen.getByRole('status').textContent).toContain('Version 2 enregistrée')
    fireEvent.click(screen.getByRole('tab', { name: 'Versions (2)' }))
    expect(screen.getByText('1 paragraphe modifié ; formule propre à ce courrier')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Rétablir la version 1' }))
    expect(zone(12).textContent).toBe('Veuillez agréer, Madame, Monsieur, nos salutations distinguées.')
    expect(screen.getByRole('group', { name: 'Passage commun : Formule de fin et signature' })).toBeTruthy()
  })

  it('Entree coupe le paragraphe au curseur ; Retour arriere en debut le recolle', () => {
    render(<EcranModelesCourriers />)
    const z = zone(8)
    z.focus()
    curseur(z, 0, 7)   // apres « Madame, »
    taper(z, 'Enter')
    expect(zones()).toHaveLength(14)
    expect(zone(8).textContent).toBe('Madame,')
    expect(zone(9).textContent).toBe(' Monsieur,')
    expect(document.activeElement).toBe(zone(9))
    curseur(zone(9), 0, 0)
    taper(zone(9), 'Backspace')
    expect(zones()).toHaveLength(13)
    expect(zone(8).textContent).toBe('Madame, Monsieur,')
  })
})

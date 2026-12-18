// Les filtres en colonnes dans la barre (/draft du 17/12/2026, conv-2714, « Les colonnes »). Le rendu lui-meme (largeurs, rangees) se
// controle dans la vraie application : outils/planche-listes.mjs --filtres. jsdom ne mesure rien : les mesures d'ici sont posees a la main.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { useState, type ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { CartesChiffrees, EnteteListe, ListeModerne, oublierRepliCriteres, type Facette } from './ListeModerne'
import { enPaires } from '../ecrans/formes/commun'
import { titreDesGroupes } from '../ecrans/formes/facettes'

afterEach(() => { cleanup(); act(() => oublierRepliCriteres()) })

const ETATS = ['Arrivée', 'Refus', 'Validée', 'En attente']
const PROCESSUS = Array.from({ length: 30 }, (_, i) => `Processus ${i}`)

/** Un ecran comme Demandes : une liste courte, une longue, des etats a bascules, un « Effacer », et l'annee que portent ses lignes. */
function Ecran({ relance, enPlus, parts = [['Validée', 48], ['Refus', 2], ['Arrivée', 0]] }: { relance?: () => void; enPlus?: ReactNode; parts?: [string, number][] }) {
  const [chambre, poserChambre] = useState('')
  const [etats, poserEtats] = useState<string[]>([])
  const [annee, poserAnnee] = useState<string | null>(null)
  const facettes: Facette[] = ['2026', '2024'].map((a, i) => ({ cle: `annee-${a}`, libelle: a, compte: 9 - i, colonne: 'Année', actif: annee === a, basculer: () => poserAnnee(annee === a ? null : a) }))
  // Comme dans les ecrans : la liste est relue telle que le dernier rendu l'a vue.
  const basculer = (e: string) => poserEtats(etats.includes(e) ? etats.filter((x) => x !== e) : [...etats, e])
  return (
    <div className="rig-proc__corps">
      <aside className="rig-criteres">
        <div className="rig-kicker">Filtres</div>
        <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Chambre</span>
          <select value={chambre} onChange={(e) => poserChambre(e.target.value)}><option value="">Toutes</option><option value="1">Première</option><option value="2">Seconde</option></select>
        </label>
        <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Processus</span>
          <select defaultValue=""><option value="">Tous</option>{PROCESSUS.map((p) => <option key={p}>{p}</option>)}</select>
        </label>
        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Etats</div>
          {ETATS.map((e) => <button key={e} className={`rig-bascule${etats.includes(e) ? ' rig-bascule--actif' : ''}`} onClick={() => basculer(e)}><span className="rig-bascule__temoin" /><span>{e}</span></button>)}
        </div>
        {enPlus}
        {relance && <button type="button" className="rig-bouton rig-bouton--fort" onClick={relance}>Rechercher</button>}
        <div className="rig-criteres__actions"><button type="button" className="rig-bouton" onClick={() => { poserChambre(''); poserEtats([]) }}>Effacer</button></div>
      </aside>
      <ListeModerne etiquette="Demandes">
        <EnteteListe titre="Demandes" facettes={facettes} />
        <CartesChiffrees cartes={[{ cle: 'etats', titre: 'Etats', valeur: 50, segments: parts.map(([libelle, valeur]) => ({ cle: libelle, libelle, valeur, texte: String(valeur), teinte: 'vert', choisir: () => basculer(libelle) })) }]} />
      </ListeModerne>
    </div>
  )
}
const panneau = () => document.querySelector<HTMLElement>('.rig-criteres')!
const ouvrir = () => fireEvent.click(screen.getByRole('button', { name: /^(Filtres|Saisie)/ }), { detail: 1 })
const valeur = (nom: string) => [...panneau().querySelectorAll<HTMLButtonElement>('.rig-filtre-valeur')].find((b) => b.textContent === nom)!
const etat = (nom: string) => [...panneau().querySelectorAll<HTMLButtonElement>('.rig-bascule')].find((b) => b.textContent === nom)!
const poses = () => ETATS.filter((e) => etat(e).classList.contains('rig-bascule--actif'))
const jetons = () => [...document.querySelectorAll('.rig-lm-jeton')].map((j) => j.textContent)

// La feuille du panneau, lue sur le disque (wwwroot/ est hors de la racine de Vite), commentaires retires.
const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-listes.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')
/** Les declarations que rig-listes.css donne a un selecteur imbrique (« & <selecteur> { ... } »), toutes regles reunies dans l'ordre. */
const declarationsImbriquees = (selecteur: string): Record<string, string> => Object.fromEntries([...feuille.matchAll(/([^{};]+)\{([^{}]*)\}/g)]
  .filter(([, tete]) => tete!.split(',').some((s) => s.trim().replace(/^&\s*/, '').replace(/\s+/g, ' ') === selecteur))
  .flatMap(([, , corps]) => corps!.split(';').flatMap((d) => (d.includes(':') ? [[d.slice(0, d.indexOf(':')).trim(), d.slice(d.indexOf(':') + 1).trim()]] : []))))

describe('« Filtres » range le panneau dans la barre', () => {
  it('une liste courte montre ses valeurs ; un clic pose la vraie liste, un second revient a « Toutes »', () => {
    render(<Ecran />)
    expect(valeur('Première')).toBeUndefined()
    ouvrir()
    expect(document.querySelector('.rig-lm')!.classList.contains('rig-lm--filtres')).toBe(true)
    const liste = panneau().querySelector('select')!
    fireEvent.click(valeur('Première'))
    expect(liste.value).toBe('1')
    expect(valeur('Première').getAttribute('aria-pressed')).toBe('true')
    expect(jetons()).toEqual(['Chambre : Première'])
    fireEvent.click(valeur('Première'))
    expect(liste.value).toBe('')
    expect(valeur('Toutes')).toBeUndefined()
  })

  it('une liste longue reste deroulante', () => {
    render(<Ecran />)
    ouvrir()
    expect(valeur('Processus 1')).toBeUndefined()
    expect(panneau().querySelectorAll('label[data-colonne]')).toHaveLength(1)
  })

  it('une valeur choisie relance la recherche d\'un ecran qui ne cherche qu\'a la demande', async () => {
    const relance = vi.fn()
    render(<Ecran relance={relance} />)
    ouvrir()
    fireEvent.click(valeur('Seconde'))
    await vi.waitFor(() => expect(relance).toHaveBeenCalledTimes(1))
  })

  it('les filtres des lignes ont leur colonne, avec leur compte ; leur puce quitte la ligne du dessous', () => {
    render(<Ecran />)
    const dessous = () => document.querySelector('.rig-lm-suggestions')!.textContent
    expect(dessous()).toContain('2026')
    ouvrir()
    const colonne = panneau().querySelector('[role="group"][aria-label="Année"]')!
    expect([...colonne.querySelectorAll('button')].map((b) => [b.textContent, b.dataset.compte])).toEqual([['2026', '9'], ['2024', '8']])
    expect(dessous()).not.toContain('2026')
    expect(dessous()).not.toContain('Validée')
  })

  it('un etat du panneau prend le compte de ses lignes ; zero ne s\'ecrit pas : la base peut en avoir d\'autres', () => {
    render(<Ecran />)
    ouvrir()
    expect(ETATS.map((e) => etat(e).dataset.compte)).toEqual([undefined, '2', '48', undefined])
    expect(panneau().querySelector('[role="group"][aria-label="Etats"]')).toBeNull()
  })

  it('une valeur que deux filtres portent ne recoit aucun compte : rien ne dit duquel il parle', () => {
    render(<Ecran parts={[['Validée', 48], ['Refus', 2]]} enPlus={<div className="rig-criteres__bloc"><div className="rig-kicker">Controle</div>
      {['Validée', 'Autre'].map((e) => <button key={e} className="rig-bascule"><span>{e}</span></button>)}</div>} />)
    ouvrir()
    expect(etat('Validée').dataset.compte).toBeUndefined()
    expect(etat('Refus').dataset.compte).toBe('2')
  })

  it('« Effacer » vide les filtres de l\'ecran et ceux des lignes ; il ne se montre que si un filtre est pose', () => {
    render(<Ecran />)
    ouvrir()
    expect(panneau().hasAttribute('data-poses')).toBe(false)
    fireEvent.click(valeur('2024'))
    fireEvent.click(valeur('Seconde'))
    expect(panneau().hasAttribute('data-poses')).toBe(true)
    expect(jetons()).toHaveLength(2)
    fireEvent.click(screen.getByRole('button', { name: 'Effacer' }))
    expect(jetons()).toEqual([])
  })

  it('Echap dans un filtre referme, sans atteindre l\'application', () => {
    const application = vi.fn()
    render(<div onKeyDown={application}><Ecran /></div>)
    ouvrir()
    fireEvent.keyDown(panneau().querySelector('select')!, { key: 'Escape' })
    expect(document.querySelector('.rig-lm')!.classList.contains('rig-lm--criteres-replies')).toBe(true)
    expect(application).not.toHaveBeenCalled()
  })

  it('un panneau de SAISIE n\'est pas un filtre : il reste a gauche, et son bouton le dit', () => {
    render(<Ecran enPlus={<div className="rig-eg-zone">À saisir</div>} />)
    expect(screen.getByRole('button', { name: 'Saisie' })).toBeTruthy()
    ouvrir()
    const liste = document.querySelector('.rig-lm')!
    expect([liste.classList.contains('rig-lm--filtres'), liste.classList.contains('rig-lm--criteres-replies')]).toEqual([false, false])
    expect(valeur('Première')).toBeUndefined()
  })
})

describe('tirer la souris sur plusieurs etats', () => {
  const tirer = (...noms: string[]) => {
    fireEvent.pointerDown(etat(noms[0]!), { button: 0 })
    for (const n of noms.slice(1)) fireEvent.pointerOver(etat(n))
    fireEvent.pointerUp(window)
  }
  it('prend tout ce qui est entre le depart et l\'arrivee, meme si la souris saute des valeurs', () => {
    render(<Ecran />)
    ouvrir()
    tirer('Arrivée', 'En attente')
    expect(poses()).toEqual(ETATS)
  })
  it('revenir en arriere rend les valeurs depassees ; partir d\'une valeur posee retire', () => {
    render(<Ecran />)
    ouvrir()
    tirer('Arrivée', 'Validée', 'Refus')
    expect(poses()).toEqual(['Arrivée', 'Refus'])
    tirer('Refus', 'Arrivée')
    expect(poses()).toEqual([])
  })
  it('sans bouger, le clic reste un clic', () => {
    render(<Ecran />)
    ouvrir()
    tirer('Refus')
    expect(poses()).toEqual([])
    fireEvent.click(etat('Refus'))
    expect(poses()).toEqual(['Refus'])
  })
})

describe('trop de jetons pour la barre', () => {
  it('les plus anciens se rangent dans « +2 », le dernier pose reste ; un clic ouvre les filtres', () => {
    // Trois jetons de 100 px et un « +n » de 40 dans 150 px.
    const large = vi.spyOn(Element.prototype, 'scrollWidth', 'get').mockImplementation(function (this: Element) {
      return this.matches('.rig-lm-jetons') ? [...this.children].filter((j) => !(j as HTMLElement).hidden).length * 100 - (this.querySelector('.rig-lm-jetons__plus:not([hidden])') ? 60 : 0) : 0
    })
    const place = vi.spyOn(Element.prototype, 'clientWidth', 'get').mockImplementation(function (this: Element) { return this.matches('.rig-lm-jetons') ? 150 : 0 })
    render(<Ecran />)
    for (const e of ['Validée', 'Arrivée', 'Refus']) fireEvent.click(etat(e))
    const visibles = [...document.querySelectorAll<HTMLElement>('.rig-lm-jetons > *')].filter((j) => !j.hidden).map((j) => j.textContent)
    expect(visibles).toEqual(['+2', 'Refus'])
    fireEvent.click(screen.getByRole('button', { name: '2 autres filtres posés' }))
    expect(document.querySelector('.rig-lm')!.classList.contains('rig-lm--filtres')).toBe(true)
    large.mockRestore()
    place.mockRestore()
  })
})

describe('les filtres des ecrans generes', () => {
  it('deux bornes qui se suivent tiennent sur une ligne, les autres restent seules', () => {
    expect(enPaires(['Exercice', 'Date du', 'Date au', 'Montant entre', 'Montant et', 'Date de début', 'Date de fin', 'Créée du', 'Sens']))
      .toEqual([['Exercice'], ['Date du', 'Date au'], ['Montant entre', 'Montant et'], ['Date de début', 'Date de fin'], ['Créée du'], ['Sens']])
  })
  it('la colonne des groupes porte le mot qu\'ils partagent', () => {
    expect(titreDesGroupes(['Avec relance', 'Sans relance'])).toBe('Relance')
    expect(titreDesGroupes(['Sans réponse', 'Réclamation'])).toBe('Groupe')
  })
})

describe('colonne multi-choix : bouton Tout / Aucun et filtre local', () => {
  it('injecte « Tout / Aucun » en tete de chaque colonne [data-valeurs] : coche puis decoche toutes les bascules via flushSync', () => {
    render(<Ecran enPlus={
      <div className="rig-criteres__bloc">
        <div className="rig-kicker">Controle</div>
        {['Oui', 'Non'].map((c) => <button key={c} className="rig-bascule"><span>{c}</span></button>)}
      </div>
    } />)
    ouvrir()
    // Etats (4 bascules) : bouton Tout + champ de filtre.
    const boutonEtats = screen.getByRole('button', { name: 'Tout cocher (Etats)' })
    expect(boutonEtats.className).toBe('rig-filtre-tout')
    expect(boutonEtats.textContent).toBe('Tout')
    expect(screen.getByRole('textbox', { name: 'Filtrer Etats' })).toBeTruthy()
    // Controle (2 bascules < 4) : bouton Tout seul, aucun champ de filtre.
    expect(screen.getByRole('button', { name: 'Tout cocher (Controle)' }).textContent).toBe('Tout')
    expect(screen.queryByRole('textbox', { name: 'Filtrer Controle' })).toBeNull()

    // Clic sur « Tout » coche les 4 etats malgre la fermeture etat de l'ecran, et le bouton passe a « Aucun ».
    fireEvent.click(boutonEtats)
    expect(poses()).toEqual(ETATS)
    const boutonAucun = screen.getByRole('button', { name: 'Tout décocher (Etats)' })
    expect(boutonAucun.textContent).toBe('Aucun')

    // Clic sur « Aucun » decoche les 4 etats et revient a « Tout ».
    fireEvent.click(boutonAucun)
    expect(poses()).toEqual([])
    expect(screen.getByRole('button', { name: 'Tout cocher (Etats)' }).textContent).toBe('Tout')
  })

  it('filtre les bascules par [hidden] sans creer de jeton ; Tout/Aucun porte uniquement sur les bascules visibles', () => {
    render(<Ecran />)
    ouvrir()
    const champ = screen.getByRole('textbox', { name: 'Filtrer Etats' }) as HTMLInputElement
    expect(champ.className).toBe('rig-filtre-colonne-cherche')
    expect(champ.placeholder).toBe('Filtrer…')

    // Cocher « Refus » avant de filtrer : il restera coche mais masque par le filtre « ee ».
    fireEvent.click(etat('Refus'))
    expect(poses()).toEqual(['Refus'])

    // Saisie sans accent ni casse : « EE » garde « Arrivée » et « Validée » (masque « Refus » et « En attente »).
    fireEvent.change(champ, { target: { value: 'EE' } })
    expect(ETATS.map((e) => etat(e).hidden)).toEqual([false, true, false, true])
    // La saisie du filtre local ne devient ni un jeton ni un critere compte au bouton Filtres.
    expect(jetons()).toEqual(['Refus'])
    expect(screen.getByRole('button', { name: /^Filtres/ }).textContent).toBe('Filtres1')

    // « Tout » coche seulement les bascules visibles (« Arrivée » et « Validée »), sans toucher a « En attente ».
    fireEvent.click(screen.getByRole('button', { name: 'Tout cocher (Etats)' }))
    expect(poses()).toEqual(['Arrivée', 'Refus', 'Validée'])
    expect(screen.getByRole('button', { name: 'Tout décocher (Etats)' }).textContent).toBe('Aucun')

    // « Aucun » decoche seulement les visibles (« Arrivée » et « Validée ») et preserve « Refus » (masque).
    fireEvent.click(screen.getByRole('button', { name: 'Tout décocher (Etats)' }))
    expect(poses()).toEqual(['Refus'])

    // Filtre sans correspondance : toutes les bascules masquees, bouton desactive, colonne jamais « vacante ».
    fireEvent.change(champ, { target: { value: 'introuvable' } })
    expect(ETATS.every((e) => etat(e).hidden)).toBe(true)
    expect((screen.getByRole('button', { name: 'Tout cocher (Etats)' }) as HTMLButtonElement).disabled).toBe(true)
    expect(champ.closest('[data-colonne]')!.hasAttribute('data-vacante')).toBe(false)
  })

  it('Effacer, Echap dans le champ et la fermeture des filtres reinitialisent la saisie et reaffichent toutes les bascules', () => {
    render(<Ecran />)
    ouvrir()
    const champ = () => screen.getByRole('textbox', { name: 'Filtrer Etats' }) as HTMLInputElement

    // 1. Echap dans le champ non vide vide d'abord la saisie sans refermer les filtres ; un second Echap referme.
    fireEvent.change(champ(), { target: { value: 'val' } })
    expect(ETATS.map((e) => etat(e).hidden)).toEqual([true, true, false, true])
    fireEvent.keyDown(champ(), { key: 'Escape' })
    expect(champ().value).toBe('')
    expect(ETATS.every((e) => !etat(e).hidden)).toBe(true)
    expect(document.querySelector('.rig-lm')!.classList.contains('rig-lm--filtres')).toBe(true)

    // 2. Effacer reinitialise le filtre de colonne et reaffiche toutes les bascules.
    fireEvent.click(etat('Validée'))
    fireEvent.change(champ(), { target: { value: 'val' } })
    expect(etat('Refus').hidden).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Effacer' }))
    expect(champ().value).toBe('')
    expect(ETATS.every((e) => !etat(e).hidden)).toBe(true)

    // 3. Fermer puis rouvrir les filtres reaffiche tout et remet le champ vide.
    fireEvent.change(champ(), { target: { value: 'ref' } })
    expect(etat('Arrivée').hidden).toBe(true)
    ouvrir() // referme
    expect(ETATS.every((e) => !etat(e).hidden)).toBe(true)
    ouvrir() // rouvre
    expect(champ().value).toBe('')
    expect(ETATS.every((e) => !etat(e).hidden)).toBe(true)
  })

  it('ranger() compte le champ de filtre en ligne 2 et suivreLeTire ignore les bascules [hidden] et le champ', () => {
    render(<Ecran enPlus={
      <div className="rig-criteres__bloc">
        <div className="rig-kicker">Courts</div>
        {['A', 'B', 'C'].map((c) => <button key={c} className="rig-bascule"><span>{c}</span></button>)}
      </div>
    } />)
    ouvrir()
    // Avec 5 rangees : Etats a titre + filtre (2 rangees d'en-tete) + 4 valeurs -> 3 valeurs/cote -> 2 cotes.
    // Courts a titre seul (1 rangee d'en-tete) + 3 valeurs -> 4 valeurs/cote -> 1 cote.
    const blocEtats = etat('Arrivée').closest<HTMLElement>('[data-colonne]')!
    const blocCourts = [...panneau().querySelectorAll<HTMLElement>('[data-colonne]')].find((c) => c.querySelector('.rig-kicker')?.textContent === 'Courts')!
    expect(blocEtats.style.getPropertyValue('--rig-filtres-cote')).toBe('2')
    expect(blocCourts.style.getPropertyValue('--rig-filtres-cote')).toBe('1')

    // Filtrer sur « e » qui masque « Refus » ? « a » garde Arrivée, Validée, En attente (masque « Refus »).
    const champ = screen.getByRole('textbox', { name: 'Filtrer Etats' })
    fireEvent.change(champ, { target: { value: 'a' } })
    expect(ETATS.map((e) => etat(e).hidden)).toEqual([false, true, false, false])

    // Tirer de « Arrivée » a « Validée » saute « Refus » (masque), qui ne doit jamais etre coche.
    fireEvent.pointerDown(etat('Arrivée'), { button: 0 })
    fireEvent.pointerOver(etat('Refus'))
    fireEvent.pointerOver(champ)
    fireEvent.pointerOver(etat('Validée'))
    fireEvent.pointerUp(window)
    expect(poses()).toEqual(['Arrivée', 'Validée'])

    // Un pointerdown sur le champ de filtre ou le bouton Tout ne lance aucun tire.
    fireEvent.pointerDown(champ, { button: 0 })
    fireEvent.pointerOver(etat('En attente'))
    fireEvent.pointerUp(window)
    expect(poses()).toEqual(['Arrivée', 'Validée'])
  })

  // Relecture finale du plan-d19f5870 : « re » tape dans les Etats de Demandes faisait passer la colonne voisine de 995 a 757 px. Les choix
  // ecartes sortaient de la grille de la colonne : moins de choix, moins de cotes, une colonne plus etroite.
  it('« Filtrer… » fige la largeur de sa colonne, mesuree avec tous ses choix ; la vider (effacement, Echap, Effacer) la rend', () => {
    render(<Ecran />)
    ouvrir()
    const bloc = etat('Arrivée').closest<HTMLElement>('[data-valeurs]')!
    // jsdom ne mesure rien : la colonne mesure ici 100 px par choix montre, comme une colonne qui perd ses cotes en se filtrant.
    bloc.getBoundingClientRect = () => new DOMRect(0, 0, 100 * ETATS.filter((e) => !etat(e).hidden).length, 135)
    const figee = () => [bloc.hasAttribute('data-largeur-figee'), bloc.style.getPropertyValue('--rig-filtre-largeur')]
    const gabarit = () => [bloc.style.getPropertyValue('--rig-filtres-cote'), panneau().style.getPropertyValue('--rig-filtres-rangees')]
    const avant = gabarit()
    expect(avant).toEqual(['2', '5'])
    expect(figee()).toEqual([false, ''])

    const champ = () => screen.getByRole('textbox', { name: 'Filtrer Etats' }) as HTMLInputElement
    fireEvent.change(champ(), { target: { value: 're' } })
    expect(ETATS.map((e) => etat(e).hidden)).toEqual([true, false, true, true])
    // La largeur des QUATRE choix, pas celle du seul qui reste ; cotes et rangees n'ont pas bouge.
    expect(figee()).toEqual([true, '400px'])
    expect(gabarit()).toEqual(avant)
    // La feuille tient la colonne a cette largeur (jsdom ne dessine rien : la regle se lit).
    expect(declarationsImbriquees('[data-valeurs][data-largeur-figee]')).toMatchObject({ 'box-sizing': 'border-box', width: 'var(--rig-filtre-largeur)', 'min-width': '0' })

    // Effacement de la saisie : chaque choix revient, la largeur n'est plus figee.
    fireEvent.change(champ(), { target: { value: '' } })
    expect(ETATS.every((e) => !etat(e).hidden)).toBe(true)
    expect(figee()).toEqual([false, ''])
    expect(gabarit()).toEqual(avant)

    // Echap dans le champ, puis « Effacer » : meme retour.
    fireEvent.change(champ(), { target: { value: 'val' } })
    expect(figee()).toEqual([true, '400px'])
    fireEvent.keyDown(champ(), { key: 'Escape' })
    expect(figee()).toEqual([false, ''])
    fireEvent.click(etat('Validée'))
    fireEvent.change(champ(), { target: { value: 'att' } })
    expect(figee()).toEqual([true, '400px'])
    fireEvent.click(screen.getByRole('button', { name: 'Effacer' }))
    expect(figee()).toEqual([false, ''])
    expect(ETATS.every((e) => !etat(e).hidden)).toBe(true)
  })
})

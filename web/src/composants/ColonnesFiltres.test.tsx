// Les filtres en colonnes dans la barre (/draft du 17/12/2026, conv-2714, « Les colonnes »). Le rendu lui-meme (largeurs, rangees) se
// controle dans la vraie application : outils/planche-listes.mjs --filtres. jsdom ne mesure rien : les mesures d'ici sont posees a la main.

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

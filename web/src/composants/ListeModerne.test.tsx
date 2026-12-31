import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState, type ReactNode } from 'react'
import { createRoot } from 'react-dom/client'
import {
  AuPied, BarreChoixMultiples, BarreSelection, BoutonOuvrir, CartesChiffrees, CelluleCase, CelluleChevron, CelluleDouble, CelluleIdentite, ChoixTri,
  EnteteCase, EnteteListe, HabitDesListes, LigneDetail, ListeModerne, MenuLigne, MontantBarre,
  Pastille, PiedListe, PointEtat, TeintesAvatar, VuesListe, actionsExportCopie, copierSelection, initiales, montant, normaliser, oublierVuesDeSession, rangAvatar,
  oublierRepliCriteres, teinteStatut, texteCsv, texteTsv, useSelectionListe, useVuesDeSession, type ActionLigne, type VuesDeSession,
} from './ListeModerne'
import { EcranVisible } from '../plan/visibilite'
import { readFileSync } from 'node:fs'
import { join } from 'node:path'

// La feuille du socle, lue sur le disque : wwwroot/ est hors de la racine de Vite, qui refuse de l'importer en ?raw
// (et sous jsdom, URL est celle de jsdom, que readFileSync ne prend pas : on passe un chemin).
const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-listes.css'), 'utf8')
// La feuille des ecrans, ou vit le panneau des criteres qui se pose a cote de la liste.
const feuilleEcrans = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')

// fix-ok: les manques de ce socle ont ete MESURES par les lots 2 a 7 du plan des listes modernes (decisions notees du
// plan-9386cb20) : chaque test ci-dessous nomme son lot, sa mesure et l'entree qui le ferait echouer sur l'ancien code.
afterEach(cleanup)

/** Une regle de rig-listes.css : media = le texte de la regle @media qui l'entoure, null hors de toute regle @media. */
interface Regle { media: string | null; selecteurs: string[]; declarations: Record<string, string> }

/** Les regles d'une feuille (rig-listes.css par defaut), dans l'ordre de la feuille, commentaires retires. */
function regles(texteFeuille: string = feuille): Regle[] {
  const sortie: Regle[] = []
  const parcourir = (texte: string, dans: string | null) => {
    let i = 0
    for (;;) {
      const ouvre = texte.indexOf('{', i)
      if (ouvre < 0) return
      let profondeur = 1
      let j = ouvre + 1
      for (; j < texte.length && profondeur > 0; j++) profondeur += texte[j] === '{' ? 1 : texte[j] === '}' ? -1 : 0
      const tete = texte.slice(i, ouvre).trim()
      const corps = texte.slice(ouvre + 1, j - 1)
      if (tete.startsWith('@media')) parcourir(corps, tete)
      else {
        const declarations: Record<string, string> = {}
        for (const d of corps.split(';')) {
          const deux = d.indexOf(':')
          if (deux > 0) declarations[d.slice(0, deux).trim()] = d.slice(deux + 1).trim()
        }
        sortie.push({ media: dans, selecteurs: tete.split(',').map((s) => s.trim().replace(/\s+/g, ' ')), declarations })
      }
      i = j
    }
  }
  parcourir(texteFeuille.replace(/\/\*[\s\S]*?\*\//g, ''), null)
  return sortie
}

/**
 * Les declarations d'un selecteur de rig-listes.css, dans l'ordre de la feuille (la derniere l'emporte, comme la
 * cascade a poids egal). media = le texte de la regle @media qui l'entoure, null hors de toute regle @media.
 * Ce que jsdom ne dessine pas (une hauteur, un alignement) se verifie ainsi sur la feuille elle-meme.
 */
function declarations(selecteur: string, media: string | null = null, texteFeuille: string = feuille): Record<string, string> {
  const sortie: Record<string, string> = {}
  for (const r of regles(texteFeuille)) if (r.media === media && r.selecteurs.includes(selecteur)) Object.assign(sortie, r.declarations)
  return sortie
}

const ETROIT = '@media (max-width: 1100px)'

/** Une cellule du socle se pose dans une vraie ligne de tableau ; la ligne note ses clics. */
function dansUneLigne(cellules: ReactNode, surClic = vi.fn(), surDouble = vi.fn()) {
  return render(<table><tbody><tr onClick={surClic} onDoubleClick={surDouble}>{cellules}</tr></tbody></table>)
}

describe('ListeModerne', () => {
  it('le cadre : la colonne des resultats en carte de surface, nommee', () => {
    render(<ListeModerne etiquette="Affaires"><p>contenu</p></ListeModerne>)
    const cadre = screen.getByRole('region', { name: 'Affaires' })
    expect(cadre.tagName).toBe('SECTION')
    expect(cadre.className).toBe('rig-resultats-proc rig-lm')
    expect(cadre.textContent).toBe('contenu')
  })

  // Lot 7 du plan, mesure a 900x700 : overflow:hidden coupait tout ce qui passait sous la carte (pied a 1236 px,
  // carte finie a 688, rien ne defilait). Entree qui ferait echouer ce test si la correction etait fausse : une
  // feuille ou .rig-lm reste en overflow:hidden, ou ou la carte garde la hauteur plancher de 300 px en fenetre etroite.
  it('le cadre ne coupe rien : coins arrondis gardes, contenu atteignable ; en fenetre etroite, la carte prend sa hauteur', () => {
    const cadre = declarations('.rig-lm')
    expect(cadre['border-radius']).toBe('12px')
    // auto coupe aux coins arrondis comme hidden, mais ce qui depasse se fait defiler au lieu de disparaitre.
    expect(cadre.overflow).toBe('auto')
    // Sous 1100 px le corps empile et defile : la carte doit faire la hauteur de son contenu (pied compris),
    // pas les 300 px de .rig-proc__corps > .rig-resultats-proc.
    expect(declarations('.rig-proc__corps > .rig-resultats-proc.rig-lm', ETROIT).flex).toBe('1 0 auto')
  })

  // Capture du 25/11/2026 (Recherche d'affaires) : les criteres de gauche restaient a meme le fond gris, champs gris
  // sur gris, a cote de la liste blanche. Entree qui ferait echouer ce test : une feuille ou .rig-criteres n'a pas le
  // fond, les coins ou le filet de .rig-lm (l'ancien code n'avait qu'un filet a droite, sans fond ni coins).
  it('les criteres de gauche sont la meme carte que la liste : fond, coins et filet identiques', () => {
    const liste = declarations('.rig-lm')
    const criteres = declarations('.rig-criteres', null, feuilleEcrans)
    for (const propriete of ['background', 'border-radius', 'box-shadow']) {
      expect({ propriete, valeur: criteres[propriete] }).toEqual({ propriete, valeur: liste[propriete] })
    }
    // Leurs champs sont blancs sur blanc, pas le gris du fond de l'ecran.
    expect(declarations('.rig-criteres .rig-saisie-champ__saisie', null, feuilleEcrans).background).toBe('var(--rig-surface)')
  })

  // Capture du 25/11/2026 (Factures) : le bloc Encaissement, pose DANS la carte de la liste, gardait la saisie grise de
  // base (.rig-saisie-champ__saisie, fond --rig-fond-2) sous un panneau de criteres passe au blanc. Entree qui ferait
  // echouer ce test : une feuille ou les champs de .rig-lm n'ont pas exactement le libelle et la saisie des criteres.
  it('les champs poses dans la liste ont le meme style que ceux des criteres', () => {
    for (const element of ['.rig-saisie-champ__saisie', '.rig-saisie-champ__libelle']) {
      const criteres = declarations(`.rig-criteres ${element}`, null, feuilleEcrans)
      expect(Object.keys(criteres).length).toBeGreaterThan(0)
      expect({ element, style: declarations(`.rig-lm ${element}`, null, feuilleEcrans) }).toEqual({ element, style: criteres })
    }
  })

  // Relecture du lot 8, capture a 900x700 (d2-rechaff-bas.png) : la grille bornee a 70vh defilait DANS la colonne
  // qui defile. Colonne descendue, l'en-tete collant de la grille restait colle au haut de SA zone : coupe a moitie
  // par le bord de la colonne, pose sur la premiere ligne. Entree qui ferait echouer ce test si la correction etait
  // fausse : une regle de fenetre etroite qui rend a .rig-table-cadre une hauteur bornee (max-height: 70vh, l'ancien
  // code) ou fixe (height).
  it('en fenetre etroite, une seule zone defile : la grille ne borne pas sa hauteur dans la colonne', () => {
    const bornees = regles()
      .filter((r) => r.media === ETROIT && r.selecteurs.some((s) => s.includes('.rig-table-cadre')))
      .filter((r) => 'max-height' in r.declarations || 'height' in r.declarations)
      .map((r) => `${r.selecteurs.join(', ')} { max-height: ${r.declarations['max-height']}; height: ${r.declarations.height} }`)
    expect(bornees).toEqual([])
  })
})

describe('outils de texte', () => {
  it('initiales : les deux premiers mots qui comptent, sans forme juridique ni mot de liaison (avatars de la maquette)', () => {
    expect(initiales('AMIENS BILLARDS')).toBe('AB')
    expect(initiales('BATIPRO SARL')).toBe('B')
    expect(initiales('SCI DU PARC')).toBe('P')
    expect(initiales('MENUISERIE PICARDE')).toBe('MP')
    expect(initiales('MARTIN EURL')).toBe('M')
    expect(initiales('COMPTOIR DU NORD')).toBe('CN')
    expect(initiales('SOMME LOGISTIQUE')).toBe('SL')
    expect(initiales('LEROY Michel')).toBe('LM')
    expect(initiales('Société Générale')).toBe('SG')
    // Un nom fait SEULEMENT de mots sans initiale en garde quand meme une ; un nom vide, un « ? ».
    expect(initiales('SA')).toBe('S')
    expect(initiales('')).toBe('?')
  })

  // Lot 2 (capture Gestion des audiences) : « Mme LEROY » donnait ML, « M. DUVAL » MD. Entree qui ferait echouer
  // ce test si la correction etait fausse : « Mme LEROY » (ou « Maître DUPONT », accent compris).
  it('initiales : une civilite ne donne pas d\'initiale (juges, experts)', () => {
    expect(initiales('Mme LEROY')).toBe('L')
    expect(initiales('M. DUVAL')).toBe('D')
    expect(initiales('MLLE PETIT Anne')).toBe('PA')
    expect(initiales('Me MARTIN')).toBe('M')
    expect(initiales('Maître DUPONT Paul')).toBe('DP')
    expect(initiales('Dr BERNARD')).toBe('B')
    // Une civilite seule garde son initiale ; un mot qui COMMENCE comme une civilite reste un mot.
    expect(initiales('M.')).toBe('M')
    expect(initiales('MERCIER DRUON')).toBe('MD')
  })

  // Lot 6 : chaque ecran recopiait le normaliser() de la Recherche d'affaires. Entree qui ferait echouer ce test :
  // « Clôturée » (accent et casse) contre « cloturee ».
  it('normaliser : sans casse ni accents, la cle du filtre « Aller a… »', () => {
    expect(normaliser('Clôturée ÉLAN Dépôt')).toBe('cloturee elan depot')
    expect(normaliser('Clôturée').includes(normaliser('CLOTUREE'))).toBe(true)
    expect(normaliser('')).toBe('')
  })

  // Lot 3 : le capital EUR/CHF/USD de l'Ouverture de dossier se formatait a part. Entree qui ferait echouer ce
  // test : 50 000 CHF, que l'ancien montant() ecrivait « 50 000,00 € ».
  it('montant : une autre devise et un nombre de decimales, l\'euro a deux decimales par defaut', () => {
    expect(montant(50000, { devise: 'CHF', decimales: 0 })).toBe('50 000 CHF')
    expect(montant(11000, { devise: 'EUR', decimales: 0 })).toBe('11 000 EUR')
    expect(montant(0.5, { devise: 'USD' })).toBe('0,50 USD')
    expect(montant(1379.3, {})).toBe('1 379,30 €')
  })

  // Lot 6 : CoffreFort, DepotsJud, GedJud, Supervision et Verrous recopiaient la meme table. Entree qui ferait
  // echouer ce test : « attente », qui doit prendre l'orange, et un statut inconnu, qui doit prendre le gris.
  it('teinteStatut : les statuts de la charte (rig-etat--*) en teinte de liste, gris pour le reste', () => {
    expect(['ok', 'alerte', 'action', 'attente'].map(teinteStatut)).toEqual(['vert', 'rouge', 'bleu', 'orange'])
    expect(teinteStatut('')).toBe('gris')
    expect(teinteStatut(null)).toBe('gris')
    expect(teinteStatut(undefined)).toBe('gris')
    expect(teinteStatut('inconnu')).toBe('gris')
  })

  it('rangAvatar : une teinte stable par nom, toujours dans la palette declaree', () => {
    const noms = ['AMIENS BILLARDS', 'BATIPRO SARL', 'SCI DU PARC', 'MARTIN EURL', 'COMPTOIR DU NORD', 'X', '']
    for (const nom of noms) {
      const rang = rangAvatar(nom)
      expect(rang).toBeGreaterThanOrEqual(1)
      expect(rang).toBeLessThanOrEqual(TeintesAvatar)
      expect(rangAvatar(nom)).toBe(rang)
    }
    expect(rangAvatar('amiens billards ')).toBe(rangAvatar('AMIENS BILLARDS'))
    expect(new Set(noms.map(rangAvatar)).size).toBeGreaterThan(1)
  })

  it('montant : a la francaise, deux decimales, euro', () => {
    expect(montant(1379.3).replace(/\s/g, ' ')).toBe('1 379,30 €')
    expect(montant(0)).toBe('0,00 €')
  })

  it('montant : milliers separes par une espace insecable normale, pas l\'espace fine quasi invisible a 12 px', () => {
    expect(montant(1379.3)).toBe('1\u00a0379,30 €')
    expect(montant(1379.3)).not.toContain('\u202f')
  })

  it('texteCsv : point-virgule, guillemets doubles seulement quand il le faut', () => {
    expect(texteCsv(['N°', 'Libelle'], [['004176', 'Modification - SCI "DU" PARC'], ['1', 'a;b']]))
      .toBe('N°;Libelle\r\n004176;"Modification - SCI ""DU"" PARC"\r\n1;"a;b"')
  })
})

describe('EnteteListe', () => {
  it('titre, synthese et champ « Aller a… » qui filtre ; Echap vide le champ sans aller plus loin', () => {
    const changer = vi.fn()
    const valider = vi.fn()
    render(<EnteteListe titre="Affaires" synthese={<>15 resultats</>} detail="7 instance"
                        filtre={{ valeur: 'sci', changer, indication: 'Aller a une affaire…', valider }} />)
    // L'onglet dit deja le titre : avec un champ, il n'est que lu par un lecteur d'ecran.
    expect(screen.getByText('Affaires').className).toBe('rig-lm-titre rig-lm-lu')
    expect(screen.getByText('15 resultats').title).toBe('7 instance')
    const champ = screen.getByLabelText('Aller a une affaire…')
    fireEvent.change(champ, { target: { value: 'scib' } })
    expect(changer).toHaveBeenLastCalledWith('scib')
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(valider).toHaveBeenCalledTimes(1)
    expect(fireEvent.keyDown(champ, { key: 'Escape' })).toBe(false)
    expect(changer).toHaveBeenLastCalledWith('')
  })

  it('Echap dans un champ deja vide n\'est pas retenu : l\'application le recoit', () => {
    render(<EnteteListe titre="Affaires" filtre={{ valeur: '', changer: vi.fn(), indication: 'Aller a…' }} />)
    expect(fireEvent.keyDown(screen.getByLabelText('Aller a…'), { key: 'Escape' })).toBe(true)
  })

  it('Ctrl K pose le curseur dans le champ et garde la touche (la palette ne s\'ouvre pas)', () => {
    render(<EnteteListe titre="Affaires" filtre={{ valeur: '', changer: vi.fn(), indication: 'Aller a…' }} />)
    const touche = new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true, cancelable: true })
    window.dispatchEvent(touche)
    expect(touche.defaultPrevented).toBe(true)
    expect(document.activeElement).toBe(screen.getByLabelText('Aller a…'))
  })

  // Rouge intermittent d'EcranSupervision.test.tsx dans la suite complete, sous la charge de tests.ps1 (25/11/2026) :
  // le champ etait affiche, mais l'ecoute de Ctrl K, posee par un effet DIFFERE, ne l'etait pas encore. Ici, Ctrl K
  // part dans la micro-tache ou le champ apparait, avant tout effet differe. Entree qui ferait echouer ce test :
  // l'ecoute posee par useEffect (touche non prise).
  it('Ctrl K est pris des que le champ est affiche, pas un effet differe plus tard', async () => {
    const drapeau = globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean | undefined }
    const avant = drapeau.IS_REACT_ACT_ENVIRONMENT
    drapeau.IS_REACT_ACT_ENVIRONMENT = false
    const hote = document.body.appendChild(document.createElement('div'))
    const racine = createRoot(hote)
    try {
      const pris = await new Promise<boolean>((fini) => {
        const veille = new MutationObserver(() => {
          if (!hote.querySelector('input')) return
          veille.disconnect()
          const touche = new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true, cancelable: true })
          window.dispatchEvent(touche)
          fini(touche.defaultPrevented)
        })
        veille.observe(hote, { childList: true, subtree: true })
        racine.render(<EnteteListe titre="Affaires" filtre={{ valeur: '', changer: () => {}, indication: 'Aller a…' }} />)
      })
      expect(pris).toBe(true)
    } finally {
      racine.unmount()
      hote.remove()
      drapeau.IS_REACT_ACT_ENVIRONMENT = avant
    }
  })

  it('ecran cache (onglet non montre) : Ctrl K n\'est ni pris ni detourne', () => {
    render(<EcranVisible.Provider value={false}>
      <EnteteListe titre="Affaires" filtre={{ valeur: '', changer: vi.fn(), indication: 'Aller a…' }} />
    </EcranVisible.Provider>)
    const touche = new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true, cancelable: true })
    window.dispatchEvent(touche)
    expect(touche.defaultPrevented).toBe(false)
    expect(document.activeElement).not.toBe(screen.getByLabelText('Aller a…'))
  })

  it('le titre se montre quand il dit plus que l\'onglet (titreMontre), ou quand il n\'y a pas de champ', () => {
    const filtre = { valeur: '', changer: vi.fn(), indication: 'Aller a…' }
    render(<><EnteteListe titre="Contacts" titreMontre filtre={filtre} /><EnteteListe titre="Articles de la facture F1" /></>)
    expect(screen.getByText('Contacts').className).toBe('rig-lm-titre')
    expect(screen.getByText('Articles de la facture F1').className).toBe('rig-lm-titre')
  })

  it('sans filtre, ni champ ni Ctrl K', () => {
    render(<EnteteListe titre="Factures" />)
    expect(screen.queryByRole('textbox')).toBeNull()
    const touche = new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true, cancelable: true })
    window.dispatchEvent(touche)
    expect(touche.defaultPrevented).toBe(false)
  })
})

describe('CartesChiffrees', () => {
  // Sept natures pleines et une vide (GED judiciaire en montrait onze sur trois lignes) : six puces, les plus fournies, dans l'ordre de l'ecran.
  it('une carte montre ses six parts les plus fournies, jamais une vide, sauf celle qui est posee', () => {
    const parts = (posee?: string) => ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'vide'].map((l, i) => ({
      cle: l, libelle: l, valeur: l === 'vide' ? 0 : i + 1, teinte: 'bleu' as const, actif: l === posee, choisir: vi.fn() }))
    const { container, rerender } = render(<CartesChiffrees cartes={[{ cle: 'n', titre: 'Nature', valeur: 7, segments: parts() }]} />)
    const puces = () => [...container.querySelectorAll('.rig-lm-part')].map((p) => p.textContent)
    expect(puces()).toEqual(['b', 'c', 'd', 'e', 'f', 'g'])
    expect(container.querySelector('.rig-lm-carte__valeur')).toBeNull()
    rerender(<CartesChiffrees cartes={[{ cle: 'n', titre: 'Nature', valeur: 7, segments: parts('vide') }]} />)
    expect(puces()).toEqual(['c', 'd', 'e', 'f', 'g', 'vide'])
  })

  it('clic carte ou part : chacun son filtre, la part ne declenche pas la carte', () => {
    const carte = vi.fn()
    const instance = vi.fn()
    const mesure = vi.fn()
    const { container } = render(<CartesChiffrees cartes={[
      { cle: 'solde', titre: 'Solde total', valeur: '1 379,30 €', choisir: carte, actif: false, segments: [
        { cle: 'instance', libelle: 'Instance', valeur: 334.3, teinte: 'bleu', texte: '334,30 €', actif: true, choisir: instance },
        { cle: 'mesure', libelle: 'Mesure', valeur: 12, teinte: 'vert', texte: '12,00 €', choisir: mesure },
      ] },
      { cle: 'en-cours', titre: 'En cours', valeur: 12, complement: 'sur 15', teinte: 'bleu' },
      { cle: 'ventile', titre: 'Ventile', valeur: '200,00 €', complement: 'sur 500,00 €' },
    ]} />)

    const parts = container.querySelectorAll('.rig-lm-part')
    expect([...parts].map((p) => p.textContent)).toEqual(['Instance 334,30 €', 'Mesure 12,00 €'])
    expect(parts[0]!.className).toBe('rig-lm-part rig-lm-t-bleu rig-lm-part--active')
    fireEvent.click(parts[0]!)
    expect(instance).toHaveBeenCalledTimes(1)
    expect(carte).not.toHaveBeenCalled()

    fireEvent.click(screen.getByRole('button', { name: 'Mesure 12,00 €' }))
    expect(mesure).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('button', { name: 'Instance 334,30 €', pressed: true })).toBeTruthy()

    fireEvent.click(screen.getByText('Solde total'))
    expect(carte).toHaveBeenCalledTimes(1)
    fireEvent.keyDown(screen.getByText('Solde total').parentElement!, { key: 'Enter' })
    expect(carte).toHaveBeenCalledTimes(2)

    // La carte sans filtre n'est pas un bouton. Un compte se lit seul, son total au survol ; un montant garde son total a cote.
    const enCours = screen.getByText('En cours').parentElement!
    expect(enCours.getAttribute('role')).toBeNull()
    expect(enCours.textContent).toBe('En cours12')
    expect(enCours.title).toBe('12 sur 15')
    expect(enCours.querySelector('.rig-lm-carte__point')!.className).toBe('rig-lm-carte__point rig-lm-t-bleu')
    expect(screen.getByText('Ventile').parentElement!.textContent).toBe('Ventile200,00 € sur 500,00 €')
  })

  // Vu par le chef en fenetre etroite (Encaissements) : une carte retrecie coupait son montant (« 200,00 … »).
  // Entree qui ferait echouer ce test : une puce qui revient a la ligne, ou une ligne de puces qui ne passe pas a la suivante.
  it('une puce ne coupe pas son chiffre : la ligne de puces passe a la suivante', () => {
    expect(regles().find((r) => r.selecteurs.includes('.rig-lm-carte'))!.declarations['white-space']).toBe('nowrap')
    expect(declarations('.rig-lm-suggestions')['flex-wrap']).toBe('wrap')
    expect(declarations('.rig-lm-cartes')['flex-wrap']).toBe('wrap')
  })
})

describe('VuesListe et ChoixTri', () => {
  it('puces avec compte, puce active, choix d\'une vue', () => {
    const choisir = vi.fn()
    render(<VuesListe vues={[{ cle: 'toutes', libelle: 'Toutes', compte: 15 }, { cle: 'clo', libelle: 'Cloturees', compte: 2 },
                             { cle: 'neuve', libelle: 'Sans compte' }]} active="toutes" choisir={choisir} />)
    expect(screen.getByRole('button', { name: 'Toutes 15', pressed: true })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Cloturees 2', pressed: false })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Sans compte' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Cloturees 2' }))
    expect(choisir).toHaveBeenCalledWith('clo')
    // Sans « enregistrer », pas de « + Nouvelle vue ».
    expect(screen.queryByText('+ Nouvelle vue')).toBeNull()
  })

  it('« + Nouvelle vue » demande un nom : Entree enregistre, Echap ou un nom vide n\'enregistrent rien', () => {
    const enregistrer = vi.fn()
    render(<VuesListe vues={[]} active={null} choisir={vi.fn()} enregistrer={enregistrer}>
      <button>Exporter</button>
    </VuesListe>)
    expect(screen.getByText('Exporter').parentElement!.className).toBe('rig-lm-outils')

    fireEvent.click(screen.getByRole('button', { name: '+ Nouvelle vue' }))
    fireEvent.keyDown(screen.getByLabelText('Nom de la nouvelle vue'), { key: 'Escape' })
    fireEvent.click(screen.getByRole('button', { name: '+ Nouvelle vue' }))
    fireEvent.keyDown(screen.getByLabelText('Nom de la nouvelle vue'), { key: 'Enter' })
    expect(enregistrer).not.toHaveBeenCalled()

    fireEvent.click(screen.getByRole('button', { name: '+ Nouvelle vue' }))
    fireEvent.change(screen.getByLabelText('Nom de la nouvelle vue'), { target: { value: '  Mes RCS ' } })
    fireEvent.keyDown(screen.getByLabelText('Nom de la nouvelle vue'), { key: 'Enter' })
    expect(enregistrer).toHaveBeenCalledWith('Mes RCS')
    expect(screen.queryByLabelText('Nom de la nouvelle vue')).toBeNull()
  })

  // Lot 2 (Experts) : deux groupes de puces dans une liste s'appelaient tous deux « Vues ». Entree qui ferait
  // echouer ce test : etiquette="Vues des mesures", rendue « Vues » par l'ancien composant.
  it('l\'etiquette nomme le groupe de puces (« Vues » par defaut) : deux groupes d\'une liste se distinguent', () => {
    render(<>
      <VuesListe vues={[{ cle: 'a', libelle: 'Actifs' }]} active="a" choisir={vi.fn()} />
      <VuesListe etiquette="Vues des mesures" vues={[{ cle: 'm', libelle: 'Mesures en cours' }]} active="m" choisir={vi.fn()} />
    </>)
    expect(screen.getByRole('group', { name: 'Vues' }).textContent).toBe('Actifs')
    expect(screen.getByRole('group', { name: 'Vues des mesures' }).textContent).toBe('Mesures en cours')
  })

  it('« Trier » : l\'ordre d\'origine puis les cles de l\'ecran ; le sens s\'inverse seulement sur une cle', () => {
    const choisir = vi.fn()
    const inverser = vi.fn()
    const { rerender } = render(<ChoixTri cles={[['Nom', 'Nom'], ['Solde', 'Solde']]} cleActive={null} ascendant
                                          choisir={choisir} inverser={inverser} origine="Plus recentes" />)
    const liste = screen.getByLabelText('Trier') as HTMLSelectElement
    expect([...liste.options].map((o) => o.text)).toEqual(['Plus recentes', 'Nom', 'Solde'])
    expect((screen.getByRole('button', { name: /inverser/ }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.change(liste, { target: { value: 'Solde' } })
    expect(choisir).toHaveBeenLastCalledWith('Solde')

    rerender(<ChoixTri cles={[['Nom', 'Nom'], ['Solde', 'Solde']]} cleActive="Solde" ascendant={false}
                       choisir={choisir} inverser={inverser} origine="Plus recentes" />)
    fireEvent.click(screen.getByRole('button', { name: 'Ordre decroissant, inverser' }))
    expect(inverser).toHaveBeenCalledTimes(1)
    fireEvent.change(screen.getByLabelText('Trier'), { target: { value: '' } })
    expect(choisir).toHaveBeenLastCalledWith(null)
  })
})

describe('useVuesDeSession', () => {
  afterEach(() => oublierVuesDeSession())
  interface Criteres { nature: string; soldeMin: string }
  const memes = (a: Criteres, b: Criteres) => a.nature === b.nature && a.soldeMin === b.soldeMin
  const prereglees = [{ cle: 'toutes', libelle: 'Toutes', criteres: { nature: '', soldeMin: '' } }]
  let dernier: VuesDeSession<Criteres> | null = null
  function Ecran({ ecran, criteres }: { ecran: string; criteres: Criteres }) {
    dernier = useVuesDeSession(ecran, prereglees, criteres, memes)
    return <ul>{dernier.vues.map((v) => <li key={v.cle}>{v.libelle}</li>)}</ul>
  }

  // Lot 3 : six ecrans recopiaient leur tableau de module, son « enregistrer » et son « oublier ». Entree qui
  // ferait echouer ce test : fermer puis rouvrir l'ecran (la vue doit rester), ou un autre ecran (il ne la voit pas).
  it('enregistre les criteres courants pour la session : la vue survit a la fermeture de l\'ecran, pas aux autres ecrans', () => {
    const vue = render(<Ecran ecran="RechAffaires" criteres={{ nature: 'collective', soldeMin: '' }} />)
    expect(dernier!.active).toBeNull()
    act(() => dernier!.enregistrer('Mes collectives'))
    expect(dernier!.vues.map((v) => v.cle)).toEqual(['toutes', 'session-1'])
    expect(dernier!.vues[1]!.criteres).toEqual({ nature: 'collective', soldeMin: '' })
    // Les criteres courants sont ceux de la vue enregistree : elle est la vue active.
    expect(dernier!.active).toBe('session-1')

    // Fermer l'onglet puis le rouvrir : la vue est toujours la (tableau de module), avec sa cle.
    vue.unmount()
    render(<Ecran ecran="RechAffaires" criteres={{ nature: '', soldeMin: '' }} />)
    expect(screen.getAllByRole('listitem').map((l) => l.textContent)).toEqual(['Toutes', 'Mes collectives'])
    expect(dernier!.active).toBe('toutes')
    act(() => dernier!.enregistrer('Deuxieme'))
    expect(dernier!.vues.map((v) => v.cle)).toEqual(['toutes', 'session-1', 'session-2'])

    // Un autre ecran a ses propres vues.
    cleanup()
    render(<Ecran ecran="Demandes" criteres={{ nature: '', soldeMin: '' }} />)
    expect(dernier!.vues.map((v) => v.cle)).toEqual(['toutes'])
  })

  it('oublierVuesDeSession repart d\'une session sans vue ajoutee (les tests des ecrans s\'en servent)', () => {
    const premier = render(<Ecran ecran="Clients" criteres={{ nature: 'x', soldeMin: '' }} />)
    act(() => dernier!.enregistrer('X'))
    premier.unmount()
    oublierVuesDeSession()
    render(<Ecran ecran="Clients" criteres={{ nature: 'x', soldeMin: '' }} />)
    expect(dernier!.vues.map((v) => v.cle)).toEqual(['toutes'])
  })

})

describe('cellules du tableau', () => {
  it('identite, pastille, point d\'etat : nom gras, objet gris, sans rond d\'initiales', () => {
    const { container } = dansUneLigne(<>
      <CelluleIdentite nom="SCI DU PARC" objet="Modification · 004176" titre="tout" apres={<span className="rig-badge">V2</span>} />
      <td><Pastille teinte="orange">Procedure collective</Pastille></td>
      <td><PointEtat teinte="rouge">Radiee</PointEtat></td>
    </>)
    expect(container.querySelector('.rig-lm-avatar')).toBeNull()
    expect(screen.getByText('SCI DU PARC').tagName).toBe('B')
    expect(screen.getByText('Modification · 004176').className).toBe('rig-lm-identite__objet')
    expect(container.querySelector('td')!.title).toBe('tout')
    expect(screen.getByText('Procedure collective').className).toBe('rig-lm-pastille rig-lm-t-orange')
    expect(screen.getByText('Radiee').className).toBe('rig-lm-etat rig-lm-t-rouge')
  })

  // Lot 5 (Correspondances, capture orange) : un etat revenu a la ligne centrait son point ENTRE les deux lignes.
  // Entree qui ferait echouer ce test : une feuille ou .rig-lm-etat reste en align-items:center.
  it('PointEtat : le point face a la PREMIERE ligne quand le texte revient a la ligne', () => {
    expect(declarations('.rig-lm-etat')['align-items']).toBe('flex-start')
    // Le point (9 px) centre dans la hauteur d'une ligne : (1lh - 9px) / 2 au-dessus de lui.
    expect(declarations('.rig-lm-etat i')['margin-top']).toBe('calc((1lh - 9px) / 2)')
    expect(declarations('.rig-lm-etat i').height).toBe('9px')
  })

  // Lot 3 (captures orange) : en inline-flex, text-overflow n'a aucun effet, « Recommande » sortait « Recommanc ».
  // Entree qui ferait echouer ce test : une pastille restee en display:inline-flex.
  it('Pastille : un bloc en ligne qui coupe son texte par « … »', () => {
    const pastille = declarations('.rig-lm-pastille')
    expect(pastille.display).toBe('inline-block')
    expect([pastille.overflow, pastille['white-space'], pastille['text-overflow']]).toEqual(['hidden', 'nowrap', 'ellipsis'])
    // Le point garde son milieu sur celui du texte, sans conteneur flex.
    expect(declarations('.rig-lm-pastille i')['vertical-align']).toBe('middle')
  })

  it('MontantBarre : barre proportionnelle au plus grand, zero gris sans barre', () => {
    const { container } = render(<>
      <MontantBarre valeur={142.5} max={415} texte="142,50 €" />
      <MontantBarre valeur={0} max={415} texte="0,00 €" />
      <MontantBarre valeur={415} max={415} texte="415,00 €" />
    </>)
    const barres = [...container.querySelectorAll<HTMLElement>('.rig-lm-montant__barre b')].map((b) => b.style.width)
    expect(barres).toEqual(['34%', '0%', '100%'])
    expect(screen.getByText('0,00 €').className).toContain('rig-lm-montant__texte--zero')
    expect(screen.getByText('142,50 €').className).not.toContain('--zero')
  })

  it('le chevron deplie sans choisir la ligne ni l\'ouvrir', () => {
    const basculer = vi.fn()
    const surClic = vi.fn()
    const surDouble = vi.fn()
    dansUneLigne(<CelluleChevron ouverte={false} basculer={basculer} />, surClic, surDouble)
    const chevron = screen.getByRole('button', { name: 'Deplier la ligne' })
    expect(chevron.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(chevron)
    fireEvent.doubleClick(chevron)
    expect(basculer).toHaveBeenCalledTimes(1)
    expect(surClic).not.toHaveBeenCalled()
    expect(surDouble).not.toHaveBeenCalled()
  })

  it('LigneDetail couvre toutes les colonnes : la fiche a droite, son nom et son avatar, champs (vide = tiret), actions, fermeture', () => {
    const ouvrir = vi.fn()
    const fermer = vi.fn()
    const { container } = render(<table><tbody>
      <LigneDetail nom="SCI DU PARC" precisions="004176" fermer={fermer}
                   colonnes={7} champs={[{ libelle: 'Id instance', valeur: '55210' }, { libelle: 'SIREN', valeur: '' }]}
                   actions={[{ libelle: 'Ouvrir', fort: true, agir: ouvrir }, { libelle: 'Historique', agir: vi.fn(), desactive: true }]}>
        <span>compte rendu</span>
      </LigneDetail>
    </tbody></table>)
    expect(container.querySelector('tr.rig-lm-detail > td')!.getAttribute('colspan')).toBe('7')
    const fiche = screen.getByRole('complementary', { name: 'Fiche — SCI DU PARC' })
    expect(fiche.querySelector('.rig-lm-fiche__precisions')!.textContent).toBe('004176')
    const avatar = fiche.querySelector('.rig-lm-avatar')!
    expect(avatar.textContent).toBe('P')
    expect(avatar.className).toContain(`rig-lm-avatar--${rangAvatar('SCI DU PARC')}`)
    expect([...container.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent)).toEqual(['Id instance55210', 'SIREN—'])
    fireEvent.click(screen.getByRole('button', { name: 'Ouvrir' }))
    expect(ouvrir).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('button', { name: 'Ouvrir' }).className).toContain('rig-lm-outil--fort')
    expect((screen.getByRole('button', { name: 'Historique' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('compte rendu')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Fermer la fiche' }))
    // Echap la ferme aussi, sans aller plus loin (il fermerait l'ecran).
    expect(fireEvent.keyDown(fiche, { key: 'Escape' })).toBe(false)
    expect(fermer).toHaveBeenCalledTimes(2)
  })

  // La fiche est ecrite DANS le tableau qui defile, et se lit a cote de lui : ancree a son cadre, posee dans la liste. Entree qui ferait
  // echouer ce test : une feuille ou la fiche n'a plus d'ancre, ou un cadre positionne (elle serait alors coupee par lui).
  it('la fiche s\'ancre au cadre du tableau, qui lui laisse sa place', () => {
    const fiche = declarations('.rig-lm-fiche')
    expect(fiche).toMatchObject({ position: 'absolute', 'position-anchor': '--rig-lm-tableau', top: 'anchor(top)', bottom: 'anchor(bottom)' })
    expect(declarations('.rig-lm').position).toBe('relative')
    expect(declarations('.rig-table-cadre', null, feuilleEcrans).position).toBeUndefined()
    const laisse = regles().filter((r) => r.declarations['anchor-name'] === '--rig-lm-tableau')
    expect(laisse).toHaveLength(1)
    expect(laisse[0]!.declarations['margin-right']).toContain('var(--rig-lm-fiche)')
  })

  it('MenuLigne : « … » ouvre les actions sans toucher a la ligne ; une action ferme le menu ; Echap ne va pas plus loin', () => {
    const ouvrir = vi.fn()
    const surClic = vi.fn()
    const surDouble = vi.fn()
    dansUneLigne(<td><MenuLigne libelle="Actions de 004176" actions={[{ libelle: 'Ouvrir', agir: ouvrir }, { libelle: 'Historique', agir: vi.fn() }]} /></td>,
                 surClic, surDouble)
    const bouton = screen.getByRole('button', { name: 'Actions de 004176' })
    expect(screen.queryByRole('menu')).toBeNull()
    fireEvent.click(bouton)
    fireEvent.doubleClick(bouton)
    expect(bouton.getAttribute('aria-expanded')).toBe('true')
    expect(screen.getAllByRole('menuitem').map((m) => m.textContent)).toEqual(['Ouvrir', 'Historique'])
    expect(document.activeElement).toBe(screen.getByRole('menuitem', { name: 'Ouvrir' }))
    expect(fireEvent.keyDown(screen.getByRole('menuitem', { name: 'Ouvrir' }), { key: 'Escape' })).toBe(false)
    expect(screen.queryByRole('menu')).toBeNull()

    fireEvent.click(bouton)
    fireEvent.click(screen.getByRole('menuitem', { name: 'Ouvrir' }))
    expect(ouvrir).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('menu')).toBeNull()
    expect(surClic).not.toHaveBeenCalled()
    expect(surDouble).not.toHaveBeenCalled()

    // Un clic ailleurs referme le menu.
    fireEvent.click(bouton)
    fireEvent.mouseDown(document.body)
    expect(screen.queryByRole('menu')).toBeNull()
  })

  // Dans une liste en PANNEAU flou (ecrans generes, plan-72560f4a, lot 9), le panneau devient le repere des boites en position fixe
  // (backdrop-filter) : placee aux coordonnees de la fenetre, la liste du menu tombait decalee de la place du panneau. jsdom n'a pas
  // de mise en page : les cadres sont simules, le repere pose en (200, 50) -- la boite suit ses left/top, decalee d'autant.
  it('MenuLigne : la liste se cale sous le bouton, même si le panneau perd son flou en restant ouvert', async () => {
    const repere = { x: 200, y: 50 }
    const racine = document.documentElement
    const panneaux = racine.dataset.rigPanneaux
    racine.dataset.rigPanneaux = 'verre'
    const avant = Element.prototype.getBoundingClientRect
    const mesure = vi.spyOn(Element.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
      if (this.classList.contains('rig-lm-menu')) return { left: 860, right: 884, top: 300, bottom: 322, width: 24, height: 22, x: 860, y: 300 } as DOMRect
      if (this.classList.contains('rig-lm-menu__liste')) {
        const left = (parseFloat(this.style.left) || 0) + repere.x, top = (parseFloat(this.style.top) || 0) + repere.y
        return { left, top, right: left + 190, bottom: top + 60, width: 190, height: 60, x: left, y: top } as DOMRect
      }
      return avant.call(this)
    })
    try {
      dansUneLigne(<td><MenuLigne libelle="Actions de 004176" actions={[{ libelle: 'Ouvrir', agir: vi.fn() }]} /></td>)
      fireEvent.click(screen.getByRole('button', { name: 'Actions de 004176' }))
      const liste = screen.getByRole('menu')
      // Sous le bouton (322 + 2) et son bord droit sur le sien (884 - 190), rapportes au repere.
      expect([liste.style.left, liste.style.top, liste.style.right]).toEqual([`${884 - 190 - repere.x}px`, `${322 + 2 - repere.y}px`, ''])
      // Le réglage change depuis une autre vue. Le bouton n'a ni bougé ni changé de taille.
      repere.x = 0; repere.y = 0
      await act(async () => { racine.dataset.rigPanneaux = 'clair' })
      expect([liste.style.left, liste.style.top]).toEqual(['694px', '324px'])
      expect(document.activeElement).toBe(screen.getByRole('menuitem'))
      cleanup()
      // Jumeau : sans repere (la fenetre), les memes coordonnees que la fenetre.
      dansUneLigne(<td><MenuLigne libelle="Actions de 004176" actions={[{ libelle: 'Ouvrir', agir: vi.fn() }]} /></td>)
      fireEvent.click(screen.getByRole('button', { name: 'Actions de 004176' }))
      expect([screen.getByRole('menu').style.left, screen.getByRole('menu').style.top]).toEqual(['694px', '324px'])
    } finally {
      mesure.mockRestore()
      if (panneaux === undefined) delete racine.dataset.rigPanneaux
      else racine.dataset.rigPanneaux = panneaux
    }
  })

  it('MenuLigne suit le bouton quand les filtres grandissent après le redimensionnement', () => {
    let haut = 470
    let recalculer: (() => void) | undefined
    const debrancher = vi.fn()
    vi.stubGlobal('ResizeObserver', class {
      relire: () => void
      constructor(relire: () => void) { this.relire = relire }
      observe(element: Element, options?: ResizeObserverOptions) {
        if (element.classList.contains('rig-lm-tete') && options?.box === 'border-box') recalculer = this.relire
      }
      disconnect = debrancher
    })
    const mesure = vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
      return this.classList.contains('rig-lm-menu') ? new DOMRect(700, haut, 24, 22) : new DOMRect(0, 0, 190, 36)
    })
    try {
      render(<div className="rig-eg" data-forme="File"><section className="rig-lm"><div className="rig-lm-tete" />
        <MenuLigne actions={[{ libelle: 'Valider', agir: vi.fn() }]} />
      </section></div>)
      const bouton = screen.getByRole('button')
      bouton.scrollIntoView = vi.fn(() => { haut = 360 })
      fireEvent.click(bouton)
      const menu = screen.getByRole('menu')
      expect(menu.style.top).toBe('494px')
      fireEvent.resize(window)
      haut += 150
      act(() => recalculer?.())
      expect(menu.style.top).toBe('644px')
      expect(document.activeElement).toBe(screen.getByRole('menuitem'))
      expect(bouton.scrollIntoView).not.toHaveBeenCalled()
      // À 900 × 700, les filtres ouverts repoussent la première ligne hors de la fenêtre.
      haut = window.innerHeight + 9
      act(() => recalculer?.())
      expect(bouton.scrollIntoView).toHaveBeenCalledOnce()
      expect(menu.style.top).toBe('384px')
      fireEvent.scroll(window)
      expect(bouton.scrollIntoView).toHaveBeenCalledOnce()
      fireEvent.keyDown(menu, { key: 'Escape' })
      expect(debrancher).toHaveBeenCalled()
    } finally {
      mesure.mockRestore()
      vi.unstubAllGlobals()
    }
  })

  it('MenuLigne : remonte au-dessus de la derniere ligne quand le menu serait coupe en bas', () => {
    const mesure = vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
      if (this.classList.contains('rig-lm-menu')) return new DOMRect(500, window.innerHeight - 40, 24, 22)
      return new DOMRect(0, 0, 190, 96)
    })
    try {
      dansUneLigne(<td><MenuLigne actions={[{ libelle: 'Ouvrir', agir: vi.fn() }]} /></td>)
      fireEvent.click(screen.getByRole('button', { name: 'Actions de la ligne' }))
      expect(screen.getByRole('menu').style.top).toBe(`${window.innerHeight - 40 - 2 - 96}px`)
    } finally {
      mesure.mockRestore()
    }
  })

  it('HabitDesListes : la classe va aux listes posees a la racine de l\'ecran, jamais a une liste dans une liste ; sans elle, rien', () => {
    const { container } = render(
      <HabitDesListes.Provider value="rig-panneau">
        <ListeModerne etiquette="Dehors"><ListeModerne etiquette="Dedans"><p>ligne</p></ListeModerne></ListeModerne>
        <ListeModerne etiquette="Voisine" />
        {/* Commandes web place son tableau dans un panneau de liste qui porte aussi le titre et les actions. */}
        <section className="rig-panneau"><div><ListeModerne etiquette="Tableau" /></div></section>
      </HabitDesListes.Provider>)
    const classes = Object.fromEntries([...container.querySelectorAll('section.rig-lm')].map((s) => [s.getAttribute('aria-label'), s.classList.contains('rig-panneau')]))
    expect(classes).toEqual({ Dehors: true, Dedans: false, Voisine: true, Tableau: false })
    cleanup()
    // Jumeau : les autres ecrans (aucun habit donne) gardent leur liste d'avant.
    render(<ListeModerne etiquette="Seule" />)
    expect(screen.getByRole('region', { name: 'Seule' }).className).toBe('rig-resultats-proc rig-lm')
  })

  it('PiedListe : les totaux, l\'aide, puis d\'ou viennent les lignes', () => {
    const { container } = render(<PiedListe aide="Double-clic…"><span><b>15</b> affaires</span></PiedListe>)
    expect(container.querySelector('.rig-lm-pied')!.textContent).toBe('15 affairesDouble-clic…')
    expect(screen.getByText('Double-clic…').className).toBe('rig-lm-pied__aide')
    cleanup()
    // AuPied, ecrit n'importe ou dans la liste, se pose au bout du pied ; sans pied, il reste ou il est ecrit.
    const r = render(<ListeModerne><AuPied><p>provenance</p></AuPied><PiedListe aide="aide" /></ListeModerne>)
    expect(r.container.querySelector('.rig-lm-pied__source')!.textContent).toBe('provenance')
    cleanup()
    render(<ListeModerne etiquette="L"><AuPied><p>provenance</p></AuPied></ListeModerne>)
    expect(screen.getByRole('region', { name: 'L' }).textContent).toBe('provenance')
  })
})

// /draft du 17/12/2026 (conv-2696) : Raphael a choisi « La barre », partout -- des lignes sur UN etage, un trait de la couleur de l'etat,
// plus de carte par ligne ni d'en-tete noir (conv-2427, dont reste la selection). Entree qui ferait echouer ces tests : le socle du 09/12.
describe('lignes a un etage', () => {
  const P = '.rig-lm .rig-table.rig-lm-table'
  it('une ligne tient en 40 px, un filet la separe de la suivante', () => {
    expect(declarations(P)).toMatchObject({ 'border-collapse': 'separate', 'border-spacing': '0' })
    expect(declarations(`${P} tbody td`)).toMatchObject({ 'box-sizing': 'border-box', height: '40px', background: 'transparent',
                                                          'border-bottom': '1px solid var(--rig-bord-faible)' })
    // La rangee qui porte la fiche a droite ne prend aucune hauteur dans le tableau.
    expect(declarations(`${P} tbody tr.rig-lm-detail td`)).toMatchObject({ height: '0', padding: '0', border: '0' })
  })

  it('le trait de gauche prend la couleur de l\'etat que la ligne porte, dans les huit teintes ; une alerte et une erreur passent devant', () => {
    for (const t of ['bleu', 'orange', 'ardoise', 'vert', 'rouge', 'violet', 'cyan', 'gris'])
      expect(declarations(`${P} tbody tr:has(.rig-lm-etat.rig-lm-t-${t})`)['--rig-lm-trait']).toBe(`var(--rig-liste-${t})`)
    expect(declarations(`${P} tbody tr.rig-table__ligne--alerte`)['--rig-lm-trait']).toBe('var(--rig-alerte)')
    expect(declarations(`${P} tbody tr.rig-eg-ligne--erreur`)['--rig-lm-trait']).toBe('var(--rig-erreur)')
    expect(declarations(`${P} tbody td:first-child::before`).background).toBe('var(--rig-lm-trait)')
  })

  it('les titres de colonne tiennent dans un bandeau à l’accent ; la colonne triee se lit en accent', () => {
    expect(declarations(`${P} thead th`)).toMatchObject({ background: 'color-mix(in srgb, var(--rig-accent) 13%, var(--rig-lm-fond))', color: 'var(--rig-texte)' })
    expect(declarations(`${P} thead th[aria-sort="ascending"]`).color).toBe('var(--rig-accent)')
    expect(declarations(`${P} thead th[aria-sort="descending"]`).color).toBe('var(--rig-accent)')
  })

  // Demande du 09/12/2026 : « regarde bien les vues que le lot d'Arthur a generees ». Les ecrans generes
  // (web/src/ecrans/formes, TableLignes) posent le meme tableau du socle, avec leurs propres rangees : ligne en erreur et son
  // message dessous, ligne depliee rig-eg-detail, case native. Entree qui ferait echouer ce test : une ligne dont le fond
  // efface le rouge de rig-ecrans-generes.css (moins precis), ou un message d'erreur separe de sa ligne par un filet.
  it('ecrans generes : la ligne en erreur garde son rouge, son message et son detail se lisent avec elle', () => {
    expect(regles().some((r) => r.selecteurs.some((s) => s.startsWith(`${P} tbody tr:is(.rig-eg-ligne--erreur`))
      && r.declarations.background?.includes('var(--rig-erreur)'))).toBe(true)
    // La rangee suivie de sa suite n'a pas de filet (selecteur :has, coupe aux virgules par le lecteur de feuille).
    const suivies = regles().filter((r) => r.selecteurs.some((s) => s.includes('tr:has(+ tr.rig-eg-detail')))
    expect(suivies.some((r) => r.declarations['border-bottom-width'] === '0')).toBe(true)
    expect(declarations('.rig-lm .rig-lm-table .rig-eg-case-cellule input[type="checkbox"]')['border-radius']).toBe('50%')
  })

  it('CelluleIdentite : l\'objet a la suite du nom ; il prend ce que le nom laisse, sans disparaitre', () => {
    const { container } = dansUneLigne(<CelluleIdentite nom="SCI DU PARC" objet="Modification · 004176" />)
    expect([...container.querySelector('.rig-lm-identite')!.children].map((e) => e.className)).toEqual(['rig-lm-identite__nom', 'rig-lm-identite__objet'])
    expect(declarations('.rig-lm-identite__nom').flex).toBe('0 1 auto')
    expect(declarations('.rig-lm-identite__objet')).toMatchObject({ flex: '1 1 0', 'min-width': 'min(70px, 30%)', 'max-width': 'max-content' })
  })

  it('CelluleDouble : un haut en gras, un bas en gris a la suite ; la date peut etre en chasse fixe', () => {
    const { container } = dansUneLigne(<>
      <CelluleDouble haut="Demandes" bas="Dossier 004176" titre="Demandes" />
      <CelluleDouble haut="01/09/2026" bas="R. VILAIN" mono />
    </>)
    const [traitement, creation] = [...container.querySelectorAll('td')]
    expect(traitement!.title).toBe('Demandes')
    expect(traitement!.querySelector('b.rig-lm-double__haut')!.textContent).toBe('Demandes')
    expect(traitement!.querySelector('.rig-lm-double__bas')!.textContent).toBe('Dossier 004176')
    expect(creation!.querySelector('.rig-lm-double')!.className).toBe('rig-lm-double rig-lm-double--mono')
  })

  it('BoutonOuvrir et le chevron de droite : agissent sans choisir la ligne', () => {
    const ouvrir = vi.fn()
    const basculer = vi.fn()
    const surClic = vi.fn()
    const { container } = dansUneLigne(<>
      <td><BoutonOuvrir libelle="Ouvrir le dossier 004176" agir={ouvrir} /></td>
      <CelluleChevron aDroite ouverte={false} basculer={basculer} />
    </>, surClic)
    fireEvent.click(screen.getByRole('button', { name: 'Ouvrir le dossier 004176' }))
    fireEvent.click(screen.getByRole('button', { name: 'Deplier la ligne' }))
    expect([ouvrir.mock.calls.length, basculer.mock.calls.length, surClic.mock.calls.length]).toEqual([1, 1, 0])
    expect(container.querySelectorAll('td')[1]!.className).toBe('rig-lm-cellule-chevron rig-lm-cellule-chevron--droite')
  })
})

describe('selection de plusieurs lignes', () => {
  function Liste({ cles, actions }: { cles: string[]; actions: (cochees: string[]) => ActionLigne[] }) {
    const selection = useSelectionListe(cles)
    return (<>
      <table><thead><tr><EnteteCase etat={selection.etat} basculer={selection.basculerToutes} /></tr></thead>
        <tbody>{cles.map((c) => (
          <tr key={c} className={selection.estCochee(c) ? 'rig-lm-cochee' : undefined}>
            <CelluleCase cochee={selection.estCochee(c)} basculer={() => selection.basculer(c)} libelle={`Cocher ${c}`} />
          </tr>))}
        </tbody></table>
      <BarreSelection nombre={selection.cochees.length} actions={actions(selection.cochees)} vider={selection.vider} />
    </>)
  }

  it('cocher une ligne ne la choisit pas ; la barre compte et agit sur les cochees ; la croix vide la selection', () => {
    const agir = vi.fn()
    const surClic = vi.fn()
    const { container } = render(<div onClick={surClic}><Liste cles={['D1', 'D2', 'D3']}
      actions={(cochees) => [{ libelle: 'Exporter la selection', agir: () => agir(cochees) }]} /></div>)
    expect(screen.queryByRole('toolbar')).toBeNull()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D3' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D1' }))
    expect(surClic).not.toHaveBeenCalled()
    expect(screen.getByRole('checkbox', { name: 'Cocher D1' }).getAttribute('aria-checked')).toBe('true')
    expect([...container.querySelectorAll('tr.rig-lm-cochee')]).toHaveLength(2)
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('2sélectionnées')
    // Dans l'ordre de la liste, pas dans l'ordre des clics.
    fireEvent.click(screen.getByRole('button', { name: 'Exporter la selection' }))
    expect(agir).toHaveBeenCalledWith(['D1', 'D3'])
    fireEvent.click(screen.getByRole('button', { name: 'Vider la sélection' }))
    expect(screen.queryByRole('toolbar')).toBeNull()
  })

  it('la case de l\'en-tete : partielle, puis toutes, puis aucune', () => {
    render(<Liste cles={['D1', 'D2']} actions={() => []} />)
    const tout = screen.getByRole('checkbox', { name: 'Tout cocher' })
    expect(tout.getAttribute('aria-checked')).toBe('false')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D2' }))
    expect(tout.getAttribute('aria-checked')).toBe('mixed')
    fireEvent.click(tout)
    expect(tout.getAttribute('aria-checked')).toBe('true')
    expect(screen.getByRole('toolbar').textContent).toContain('2sélectionnées')
    fireEvent.click(tout)
    expect(tout.getAttribute('aria-checked')).toBe('false')
  })

  it('la barre des vues generees : geste fort en accent, raison d\'un geste grise au survol, note apres les gestes', () => {
    render(<BarreSelection nombre={2} vider={() => {}} actions={[
      { libelle: 'Valider', agir: () => {}, fort: true },
      { libelle: 'Rejeter', agir: () => {}, desactive: true, titre: 'Aucune ligne cochée ne se rejette' },
    ]}><span>Par lot : une ligne refusée n’arrête pas les autres.</span></BarreSelection>)
    expect(screen.getByRole('button', { name: 'Valider' }).className).toBe('rig-lm-selection__action rig-lm-selection__action--fort')
    const grise = screen.getByRole('button', { name: 'Rejeter' }) as HTMLButtonElement
    expect([grise.disabled, grise.title]).toEqual([true, 'Aucune ligne cochée ne se rejette'])
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('Par lot : une ligne refusée')
  })

  it('une question a confirmer prend la place des gestes, meme sans ligne cochee (geste du menu « … »)', () => {
    const oui = vi.fn()
    const non = vi.fn()
    render(<BarreSelection nombre={0} vider={() => {}} actions={[{ libelle: 'Valider', agir: () => {} }]}
                           question={{ geste: 'Valider', texte: 'Valider 1 ligne ?', oui, non }} />)
    const boite = screen.getByRole('alertdialog', { name: 'Confirmer « Valider »' })
    expect(boite.className).toBe('rig-lm-selection')
    expect(boite.textContent).toContain('Valider 1 ligne ?')
    expect(screen.queryByRole('button', { name: 'Valider' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Oui' }))
    fireEvent.click(screen.getByRole('button', { name: 'Non' }))
    expect([oui.mock.calls.length, non.mock.calls.length]).toEqual([1, 1])
  })

  it('une ligne qui quitte la liste quitte la selection', () => {
    const { rerender } = render(<Liste cles={['D1', 'D2']} actions={() => []} />)
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D1' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D2' }))
    rerender(<Liste cles={['D2']} actions={() => []} />)
    expect(screen.getByRole('toolbar').textContent).toContain('1sélectionnée')
  })
})

// Demande du 25/11/2026 (conv-2132) : « replie le panneau de criteres des listes derriere un bouton, pour que la liste
// prenne toute la largeur comme sur la maquette » (la maquette « Tout reuni » n'a pas de panneau a gauche).
describe('panneau de criteres replie derriere un bouton', () => {
  afterEach(() => { act(() => oublierRepliCriteres()) })

  /** Un ecran comme les vrais : le panneau de criteres et la liste, freres dans le corps de l'ecran. */
  function Ecran({ avecPanneau = true, criteres, children }: { avecPanneau?: boolean; criteres?: ReactNode; children?: ReactNode }) {
    return (
      <div className="rig-proc__corps">
        {avecPanneau && (
          <aside className="rig-criteres">
            <input aria-label="N° Affaire" />
            <select aria-label="Nature" defaultValue=""><option value="">Toutes</option><option value="c">Collective</option></select>
            <input aria-label="Nombre maxi" type="number" defaultValue="50" />
            {criteres}
          </aside>
        )}
        <ListeModerne etiquette="Affaires"><EnteteListe titre="Affaires" />{children}</ListeModerne>
      </div>
    )
  }
  const bouton = () => screen.queryByRole('button', { name: /Filtres/ })
  const cadre = (c: HTMLElement) => c.querySelector('section.rig-lm')!

  it('sans panneau de criteres a cote, aucun bouton : la liste est deja pleine largeur', () => {
    const { container } = render(<Ecran avecPanneau={false} />)
    expect(bouton()).toBeNull()
    expect(cadre(container).classList.contains('rig-lm--criteres-replies')).toBe(false)
  })

  it('replie par defaut, comme la maquette ; un clic l\'ouvre, un second le replie', () => {
    const { container } = render(<Ecran />)
    expect(bouton()!.getAttribute('aria-expanded')).toBe('false')
    expect(cadre(container).classList.contains('rig-lm--criteres-replies')).toBe(true)
    fireEvent.click(bouton()!)
    expect(bouton()!.getAttribute('aria-expanded')).toBe('true')
    expect(cadre(container).classList.contains('rig-lm--criteres-replies')).toBe(false)
    fireEvent.click(bouton()!)
    expect(cadre(container).classList.contains('rig-lm--criteres-replies')).toBe(true)
  })

  it('le choix vaut pour toute la session : un autre ecran ouvert ensuite garde le panneau ouvert', () => {
    const premier = render(<Ecran />)
    fireEvent.click(bouton()!)
    premier.unmount()
    const { container } = render(<Ecran />)
    expect(bouton()!.getAttribute('aria-expanded')).toBe('true')
    expect(cadre(container).classList.contains('rig-lm--criteres-replies')).toBe(false)
  })

  it('le bouton compte les criteres remplis : un filtre cache ne passe pas inapercu', () => {
    render(<Ecran />)
    expect(bouton()!.textContent).toBe('Filtres')
    fireEvent.change(screen.getByLabelText('N° Affaire'), { target: { value: '004176' } })
    fireEvent.change(screen.getByLabelText('Nature'), { target: { value: 'c' } })
    expect(bouton()!.textContent).toBe('Filtres2')
    // Une valeur par defaut (Nombre maxi 50) n'est pas un critere rempli ; remise a vide, le compte redescend.
    fireEvent.change(screen.getByLabelText('N° Affaire'), { target: { value: '' } })
    expect(bouton()!.textContent).toBe('Filtres1')
  })

  it('chaque critere rempli est un jeton de la barre ; un clic le vide dans le panneau et relance la recherche de l\'ecran', async () => {
    const rechercher = vi.fn()
    render(<Ecran criteres={<><label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Depuis le</span><input type="date" /></label>
                            <button type="button" className="rig-bouton rig-bouton--fort" onClick={rechercher}>Rechercher</button></>} />)
    const jetons = () => [...document.querySelectorAll('.rig-lm-jeton')].map((j) => j.textContent)
    expect(jetons()).toEqual([])
    fireEvent.change(screen.getByLabelText('N° Affaire'), { target: { value: '004176' } })
    fireEvent.change(screen.getByLabelText('Nature'), { target: { value: 'c' } })
    fireEvent.change(screen.getByLabelText('Depuis le'), { target: { value: '2026-12-01' } })
    expect(jetons()).toEqual(['N° Affaire : 004176', 'Nature : Collective', 'Depuis le : 01/12/2026'])
    fireEvent.click(screen.getByRole('button', { name: 'Retirer le filtre Nature : Collective' }))
    expect((screen.getByLabelText('Nature') as HTMLSelectElement).value).toBe('')
    expect(jetons()).toEqual(['N° Affaire : 004176', 'Depuis le : 01/12/2026'])
    await vi.waitFor(() => expect(rechercher).toHaveBeenCalledTimes(1))
  })

  it('une saisie de l\'ACTION, dans le meme panneau, se compte au bouton mais n\'est pas un critere de la barre', () => {
    render(<Ecran criteres={<div data-saisies-action><input aria-label="Cabinet" /></div>} />)
    fireEvent.change(screen.getByLabelText('Cabinet'), { target: { value: 'CB18' } })
    expect(bouton()!.textContent).toBe('Filtres1')
    expect(document.querySelector('.rig-lm-jeton')).toBeNull()
  })

  it('la feuille cache le panneau et donne toute la largeur a la liste quand il est replie', () => {
    const regle = (selecteur: string) => {
      const i = feuille.indexOf(selecteur + ' {')
      return i < 0 ? '' : feuille.slice(i, feuille.indexOf('}', i))
    }
    expect(regle('.rig-proc__corps:has(> .rig-lm--criteres-replies) > .rig-criteres')).toMatch(/display:\s*none/)
    expect(regle('.rig-proc__corps:has(> .rig-lm--criteres-replies)')).toMatch(/grid-template-columns:\s*minmax\(0,\s*1fr\)/)
  })
})

// La barre (/draft du 17/12/2026, conv-2696, proposition 4) : les criteres s'ecrivent dans le champ.
describe('la barre : un critere s\'ecrit, se pose et se retire', () => {
  /** Une liste avec un champ, deux vues, une carte qui filtre et des facettes : ses filtres poses sont les siens. */
  function Liste({ annees = ['2026', '2024'] }: { annees?: string[] }) {
    const [texte, poserTexte] = useState('')
    const [vue, poserVue] = useState('toutes')
    const [enCours, poserEnCours] = useState(false)
    const [annee, poserAnnee] = useState<string | null>(null)
    return (
      <ListeModerne etiquette="Diligences">
        <EnteteListe titre="Diligences" filtre={{ valeur: texte, changer: poserTexte, indication: 'Rechercher…' }}
                     facettes={annees.map((a, i) => ({ cle: a, libelle: a, compte: 9, actif: annee === a, annee: true, discrete: i > 0, basculer: () => poserAnnee(annee === a ? null : a) }))} />
        <CartesChiffrees cartes={[{ cle: 'ec', titre: 'En cours', valeur: 3, actif: enCours, choisir: () => poserEnCours(!enCours) }]} />
        <VuesListe vues={[{ cle: 'toutes', libelle: 'Toutes' }, { cle: 'clo', libelle: 'Clôturées', compte: 2 }]} active={vue} choisir={poserVue} />
      </ListeModerne>
    )
  }
  const champ = () => screen.getByLabelText('Rechercher…') as HTMLInputElement
  const ecrire = (value: string) => fireEvent.change(champ(), { target: { value } })
  const jetons = () => [...document.querySelectorAll('.rig-lm-jeton')].map((j) => j.textContent)
  const suite = () => document.querySelector('.rig-lm-cherche__suite')?.textContent ?? null

  it('cartes, vues et facettes se rangent sous la barre ; une valeur discrete n\'a pas de puce', () => {
    render(<Liste />)
    const ligne = document.querySelector('.rig-lm-tete + .rig-lm-suggestions')!
    expect([...ligne.querySelectorAll('.rig-lm-vue, .rig-lm-carte')].map((p) => p.textContent)).toEqual(['2026 9', 'En cours3', 'Toutes', 'Clôturées 2'])
  })

  it('le debut d\'un critere montre sa suite ; Tab le pose, ce qui le precede reste la recherche', () => {
    render(<Liste />)
    ecrire('opale en c')
    expect(suite()).toBe('opale en coursTab')
    expect(fireEvent.keyDown(champ(), { key: 'Tab' })).toBe(false)
    // L'espace reste : le mot ecrit ensuite ne se colle pas a « opale ».
    expect(champ().value).toBe('opale ')
    expect(jetons()).toEqual(['En cours'])
    expect(suite()).toBeNull()
  })

  it('sans accent ni casse, et une valeur discrete se complete aussi ; sans critere en vue, Tab quitte le champ', () => {
    render(<Liste />)
    ecrire('CLOT')
    fireEvent.keyDown(champ(), { key: 'Tab' })
    expect(jetons()).toEqual(['Clôturées'])
    ecrire('202')
    expect(suite()).toBe('2026Tab')
    ecrire('2024')
    fireEvent.keyDown(champ(), { key: 'Tab' })
    expect(jetons()).toEqual(['Clôturées', '2024'])
    ecrire('atria')
    expect(suite()).toBeNull()
    expect(fireEvent.keyDown(champ(), { key: 'Tab' })).toBe(true)
  })

  it('l\'espace pose un critere entier, pas un debut de mot', () => {
    render(<Liste />)
    ecrire('en c ')
    expect(champ().value).toBe('en c ')
    ecrire('en cours ')
    expect([champ().value, jetons()]).toEqual(['', ['En cours']])
  })

  // Le geste le plus courant de RIG : un numero de dossier ecrit avec ses espaces. Entree qui ferait echouer ce test : l'annee gardee en
  // critere, et « B 00490 » cherche seul.
  it('« 2026 B 00490 » est un numero de dossier : l\'annee posee a l\'espace redevient du texte', () => {
    render(<Liste />)
    ecrire('2026')
    ecrire('2026 ')
    expect([champ().value, jetons()]).toEqual(['', ['2026']])
    ecrire('B')
    expect([champ().value, jetons()]).toEqual(['B', ['2026']])
    ecrire('B 0')
    expect([champ().value, jetons()]).toEqual(['2026 B 0', []])
    ecrire('2026 B 00490')
    expect([champ().value, jetons()]).toEqual(['2026 B 00490', []])
  })

  it('un jeton se retire d\'un clic, ou par Retour arriere dans un champ vide ; la vue neutre n\'en est pas un', () => {
    render(<Liste />)
    expect(jetons()).toEqual([])
    // Dans l'ordre ou l'agent les pose : Retour arriere retire le dernier.
    fireEvent.click(screen.getByText('En cours'))
    fireEvent.click(screen.getByRole('button', { name: 'Clôturées 2' }))
    expect(jetons()).toEqual(['En cours', 'Clôturées'])
    ecrire('a')
    expect(fireEvent.keyDown(champ(), { key: 'Backspace' })).toBe(true)
    ecrire('')
    fireEvent.keyDown(champ(), { key: 'Backspace' })
    expect(jetons()).toEqual(['En cours'])
    expect(screen.getByRole('button', { name: 'Toutes' }).getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(screen.getByRole('button', { name: 'Retirer le filtre En cours' }))
    expect(jetons()).toEqual([])
    expect(document.activeElement).toBe(champ())
  })

  it('des vues sans « Toutes » sont des onglets : la vue montree n\'est pas un critere qu\'on retire', () => {
    render(<ListeModerne><EnteteListe titre="Annonces" filtre={{ valeur: '', changer: vi.fn(), indication: 'Aller a…' }} />
      <VuesListe vues={[{ cle: 'a', libelle: 'A envoyer' }, { cle: 'b', libelle: 'Deja envoyees' }]} active="a" choisir={vi.fn()} /></ListeModerne>)
    expect(jetons()).toEqual([])
  })

  it('la croix vide la recherche et rend le curseur au champ ; les fleches passent a l\'ecran', () => {
    const changer = vi.fn()
    const parcourir = vi.fn()
    render(<EnteteListe titre="A" filtre={{ valeur: 'opale', changer, indication: 'Aller a…', parcourir }} />)
    fireEvent.click(screen.getByRole('button', { name: 'Effacer la recherche' }))
    expect(changer).toHaveBeenCalledWith('')
    expect(document.activeElement).toBe(screen.getByLabelText('Aller a…'))
    fireEvent.keyDown(screen.getByLabelText('Aller a…'), { key: 'ArrowDown' })
    fireEvent.keyDown(screen.getByLabelText('Aller a…'), { key: 'ArrowUp' })
    expect(parcourir.mock.calls).toEqual([[1], [-1]])
  })

  // Le tour de lumiere : au repos, rien ne se redessine (RIG se sert aussi en bureau a distance). Entree qui ferait echouer ce test : une
  // animation sans fin, ou posee hors du focus.
  it('le tour de lumiere ne tourne que lorsque le curseur entre dans la barre, et s\'arrete', () => {
    expect(declarations('.rig-lm-tete__tour i').animation).toBeUndefined()
    expect(declarations('.rig-lm-tete:focus-within .rig-lm-tete__tour i').animation).toMatch(/linear 3$/)
  })
})

describe('texteTsv, copierSelection et actionsExportCopie', () => {
  afterEach(() => { vi.restoreAllMocks() })

  it('texteTsv : cellules separees par \\t, lignes par \\r\\n, sauts de ligne et tabulations internes remplaces par un espace', () => {
    expect(texteTsv(['N°\tDossier', 'Libellé\nComplet'], [
      ['004176', 'Ligne 1\r\nLigne 2\tSuite'],
      ['004177', 'Autre\rcas\nfin'],
    ])).toBe('N° Dossier\tLibellé Complet\r\n004176\tLigne 1 Ligne 2 Suite\r\n004177\tAutre cas fin')
  })

  it('copierSelection : passe par navigator.clipboard.writeText puis repli sur si absent ou refuse', async () => {
    const ecrire = vi.fn().mockResolvedValue(undefined)
    const avant = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    try {
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
      await expect(copierSelection(['A', 'B'], [['1', '2']])).resolves.toBe(true)
      expect(ecrire).toHaveBeenCalledWith('A\tB\r\n1\t2')

      // API absente et execCommand absent : repli sur -> false sans exception.
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: undefined })
      await expect(copierSelection(['A'], [['1']])).resolves.toBe(false)

      // API qui rejette + execCommand present : repli execCommand('copy').
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: vi.fn().mockRejectedValue(new Error('refuse')) } })
      const execAvant = (document as { execCommand?: ((cmd: string) => boolean) | undefined }).execCommand
      const execCopie = vi.fn(() => true)
      ;(document as { execCommand?: (cmd: string) => boolean }).execCommand = execCopie
      try {
        await expect(copierSelection(['A'], [['1']])).resolves.toBe(true)
        expect(execCopie).toHaveBeenCalledWith('copy')
      } finally {
        if (execAvant === undefined) delete (document as { execCommand?: (cmd: string) => boolean }).execCommand
        else document.execCommand = execAvant
      }
    } finally {
      if (avant) Object.defineProperty(navigator, 'clipboard', avant)
      else delete (navigator as { clipboard?: unknown }).clipboard
    }
  })

  it('actionsExportCopie : Copier (TSV) et Exporter (CSV BOM), icones SVG 13x13 trait 1.8, libelles personnalisables', async () => {
    const ecrire = vi.fn().mockResolvedValue(undefined)
    const avantClip = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    const urlAvant = URL.createObjectURL
    const revoquerAvant = URL.revokeObjectURL
    const blobs: Blob[] = []
    URL.createObjectURL = vi.fn((b: Blob) => { blobs.push(b); return 'blob:test' })
    URL.revokeObjectURL = vi.fn()
    const apresCopie = vi.fn()
    try {
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
      const actions = actionsExportCopie({
        fichier: 'selection.csv',
        entetes: ['Code', 'Nom'],
        lignes: () => [['D1', 'Alpha'], ['D2', 'Beta;Plus']],
        apresCopie,
      })
      expect(actions.map((a) => a.libelle)).toEqual(['Copier', 'Exporter'])

      const { container } = render(<BarreSelection nombre={2} actions={actions} vider={vi.fn()} />)
      const svgs = [...container.querySelectorAll('.rig-lm-selection__action svg')]
      expect(svgs).toHaveLength(2)
      for (const svg of svgs) {
        expect(svg.getAttribute('width')).toBe('13')
        expect(svg.getAttribute('height')).toBe('13')
        expect(svg.getAttribute('stroke-width')).toBe('1.8')
      }

      fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
      await vi.waitFor(() => expect(apresCopie).toHaveBeenCalledWith(true))
      expect(ecrire).toHaveBeenCalledWith('Code\tNom\r\nD1\tAlpha\r\nD2\tBeta;Plus')

      const clicLien = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
      fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
      expect(clicLien).toHaveBeenCalledTimes(1)
      expect(blobs).toHaveLength(1)
      const contenuCsv = await new Promise<string>((ok) => {
        const lecteur = new FileReader()
        lecteur.onload = () => ok(String(lecteur.result))
        lecteur.readAsText(blobs[0]!, 'utf-8')
      })
      expect(contenuCsv).toBe('Code;Nom\r\nD1;Alpha\r\nD2;"Beta;Plus"')

      const perso = actionsExportCopie({
        fichier: 'f.csv', entetes: ['A'], lignes: [['1']],
        libelleCopier: 'Copier 2 lignes', libelleExporter: 'Exporter CSV',
      })
      expect(perso.map((a) => a.libelle)).toEqual(['Copier 2 lignes', 'Exporter CSV'])
    } finally {
      if (avantClip) Object.defineProperty(navigator, 'clipboard', avantClip)
      else delete (navigator as { clipboard?: unknown }).clipboard
      URL.createObjectURL = urlAvant
      URL.revokeObjectURL = revoquerAvant
    }
  })
})

describe('selection par plage (Shift+clic), EnteteCase desactive et BarreChoixMultiples', () => {
  function ListePlage({ cles }: { cles: string[] }) {
    const selection = useSelectionListe(cles)
    return (
      <>
        <table>
          <thead><tr><EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={cles.length === 0} /></tr></thead>
          <tbody>
            {cles.map((c) => (
              <tr key={c}>
                <CelluleCase cochee={selection.estCochee(c)} basculer={(plage) => selection.basculer(c, plage)} libelle={`Cocher ${c}`} />
              </tr>
            ))}
          </tbody>
        </table>
        <output data-testid="cochees">{selection.cochees.join(',')}</output>
        <button type="button" onClick={selection.vider}>Vider</button>
      </>
    )
  }

  it('Shift+clic coche ou decoche tout l\'intervalle entre la derniere cle basculee et la cle cliquee', () => {
    render(<ListePlage cles={['D1', 'D2', 'D3', 'D4', 'D5']} />)
    const cochees = () => screen.getByTestId('cochees').textContent
    // Sans ancre prealable, Shift+clic bascule seulement la ligne cliquee.
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D2' }), { shiftKey: true })
    expect(cochees()).toBe('D2')
    // Plage descendante : D2 -> D4 coche D2, D3, D4.
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D4' }), { shiftKey: true })
    expect(cochees()).toBe('D2,D3,D4')
    // Plage ascendante pour decocher : clic normal sur D4 (decoche D4), puis Shift+clic sur D3 decoche D3 et D4.
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D4' }))
    expect(cochees()).toBe('D2,D3')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D3' }), { shiftKey: true })
    expect(cochees()).toBe('D2')
    // Plage ascendante pour cocher : clic sur D5 puis Shift+clic sur D3 coche D3, D4, D5 (D2 reste coche).
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D5' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D3' }), { shiftKey: true })
    expect(cochees()).toBe('D2,D3,D4,D5')
    // Apres vider(), l'ancre est oubliee.
    fireEvent.click(screen.getByRole('button', { name: 'Vider' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher D4' }), { shiftKey: true })
    expect(cochees()).toBe('D4')
  })

  it('EnteteCase desactive : bouton disabled, aria-checked false et clic sans effet', () => {
    const basculer = vi.fn()
    render(<table><thead><tr><EnteteCase etat="toutes" basculer={basculer} desactive /></tr></thead></table>)
    const tout = screen.getByRole('checkbox', { name: 'Tout cocher' }) as HTMLButtonElement
    expect(tout.disabled).toBe(true)
    expect(tout.getAttribute('aria-checked')).toBe('false')
    expect(tout.className).toBe('rig-lm-case')
    fireEvent.click(tout)
    expect(basculer).not.toHaveBeenCalled()
  })

  it('BarreChoixMultiples : filtre texte des 4 choix, bouton Tout/Aucun avec aria-label explicite', () => {
    const basculerTout = vi.fn()
    const changerFiltre = vi.fn()
    // Moins de 4 choix : aucun champ de filtre, bouton « Tout » seul.
    const { rerender } = render(
      <BarreChoixMultiples etiquette="Etats" total={3} actifs={1} basculerTout={basculerTout} filtre="" changerFiltre={changerFiltre} />)
    expect(screen.queryByRole('textbox')).toBeNull()
    const bouton = screen.getByRole('button', { name: 'Tout cocher (Etats)' })
    expect(bouton.textContent).toBe('Tout')
    fireEvent.click(bouton)
    expect(basculerTout).toHaveBeenLastCalledWith(true)

    // A partir de 4 choix avec changerFiltre : champ de filtre + bouton « Aucun » quand tous les visibles sont actifs.
    rerender(
      <BarreChoixMultiples etiquette="Inscriptions" total={6} visibles={2} actifs={2}
                           basculerTout={basculerTout} filtre="nant" changerFiltre={changerFiltre} />)
    const champ = screen.getByRole('textbox', { name: 'Filtrer Inscriptions' }) as HTMLInputElement
    expect(champ.placeholder).toBe('Filtrer…')
    fireEvent.change(champ, { target: { value: 'gage' } })
    expect(changerFiltre).toHaveBeenLastCalledWith('gage')
    // Echap vide le champ non vide sans propager.
    expect(fireEvent.keyDown(champ, { key: 'Escape' })).toBe(false)
    expect(changerFiltre).toHaveBeenLastCalledWith('')
    const aucun = screen.getByRole('button', { name: 'Tout décocher (Inscriptions)' })
    expect(aucun.textContent).toBe('Aucun')
    fireEvent.click(aucun)
    expect(basculerTout).toHaveBeenLastCalledWith(false)

    // Aucun choix visible : bouton desactive.
    rerender(<BarreChoixMultiples etiquette="Inscriptions" total={6} visibles={0} actifs={0} basculerTout={basculerTout} />)
    expect((screen.getByRole('button', { name: 'Tout cocher (Inscriptions)' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('rig-listes.css : styles des nouveaux composants presents et sans couleur en dur', () => {
    for (const sel of ['.rig-filtre-tout', '.rig-filtre-colonne-cherche', '.rig-choix-multiples', '.rig-choix-multiples__filtre', '.rig-choix-multiples__tout']) {
      const style = declarations(sel)
      expect(Object.keys(style).length, sel).toBeGreaterThan(0)
      for (const valeur of Object.values(style)) {
        expect(valeur, sel).not.toMatch(/#[0-9a-f]{3,8}\b|\brgba?\(/i)
      }
    }
  })
})

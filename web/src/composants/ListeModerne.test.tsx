import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import type { ReactNode } from 'react'
import { createRoot } from 'react-dom/client'
import {
  BarreSelection, BoutonOuvrir, CartesChiffrees, CelluleCase, CelluleChevron, CelluleDeuxEtages, CelluleIdentite, ChoixTri,
  EnteteCase, EnteteListe, LigneDetail, ListeModerne, MenuLigne, MontantBarre,
  Pastille, PiedListe, PointEtat, TeintesAvatar, VuesListe, initiales, montant, normaliser, oublierVuesDeSession, rangAvatar,
  oublierRepliCriteres, teinteStatut, texteCsv, useSelectionListe, useVuesDeSession, type ActionLigne, type VuesDeSession,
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
    expect(screen.getByText('Affaires').className).toBe('rig-lm-titre')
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

  it('sans filtre, ni champ ni Ctrl K', () => {
    render(<EnteteListe titre="Factures" />)
    expect(screen.queryByRole('textbox')).toBeNull()
    const touche = new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true, cancelable: true })
    window.dispatchEvent(touche)
    expect(touche.defaultPrevented).toBe(false)
  })
})

describe('CartesChiffrees', () => {
  it('clic carte, segment ou legende : chacun son filtre, le segment ne declenche pas la carte', () => {
    const carte = vi.fn()
    const instance = vi.fn()
    const mesure = vi.fn()
    const { container } = render(<CartesChiffrees cartes={[
      { cle: 'solde', titre: 'Solde total', valeur: '1 379,30 €', legende: true, choisir: carte, actif: false, segments: [
        { cle: 'instance', libelle: 'Instance', valeur: 334.3, teinte: 'bleu', texte: '334,30 €', actif: true, choisir: instance },
        { cle: 'mesure', libelle: 'Mesure', valeur: 0, teinte: 'vert', texte: '0,00 €', choisir: mesure },
      ] },
      { cle: 'en-cours', titre: 'En cours', valeur: 12, complement: 'sur 15', anneau: { part: 12, total: 15 } },
    ]} />)

    // Un segment a zero ne se dessine pas (largeur nulle), sa legende reste et filtre.
    const segments = container.querySelectorAll('.rig-lm-segment')
    expect(segments).toHaveLength(1)
    expect(segments[0]!.className).toContain('rig-lm-t-bleu')
    expect(segments[0]!.className).toContain('rig-lm-segment--actif')
    fireEvent.click(segments[0]!)
    expect(instance).toHaveBeenCalledTimes(1)
    expect(carte).not.toHaveBeenCalled()

    fireEvent.click(screen.getByRole('button', { name: 'Mesure 0,00 €' }))
    expect(mesure).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('button', { name: 'Instance 334,30 €', pressed: true })).toBeTruthy()

    fireEvent.click(screen.getByText('Solde total'))
    expect(carte).toHaveBeenCalledTimes(1)
    fireEvent.keyDown(screen.getByText('Solde total').parentElement!, { key: 'Enter' })
    expect(carte).toHaveBeenCalledTimes(2)

    // La carte sans filtre n'est pas un bouton ; son anneau dit 12 sur 15.
    const enCours = screen.getByText('En cours').parentElement!
    expect(enCours.getAttribute('role')).toBeNull()
    expect(enCours.textContent).toBe('En cours12 sur 15')
    const plein = enCours.querySelector('.rig-lm-anneau__plein')!.getAttribute('stroke-dasharray')!
    expect(Number(plein.split(' ')[0]) / Number(plein.split(' ')[1])).toBeCloseTo(12 / 15, 2)
  })

  // Vu par le chef en fenetre etroite (Encaissements) : une carte retrecie coupait son montant (« 200,00 … »).
  // Entree qui ferait echouer ce test : une carte restee en min-width:0.
  it('une carte ne retrecit pas sous son contenu : elle passe a la ligne au lieu de couper son chiffre', () => {
    expect(declarations('.rig-lm-carte')['min-width']).toBe('min-content')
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
  it('identite, pastille, point d\'etat : avatar d\'initiales a teinte stable, nom gras, objet gris', () => {
    const { container } = dansUneLigne(<>
      <CelluleIdentite nom="SCI DU PARC" objet="Modification · 004176" titre="tout" apres={<span className="rig-badge">V2</span>} />
      <td><Pastille teinte="orange">Procedure collective</Pastille></td>
      <td><PointEtat teinte="rouge">Radiee</PointEtat></td>
    </>)
    const avatar = container.querySelector('.rig-lm-avatar')!
    expect(avatar.textContent).toBe('P')
    expect(avatar.className).toContain(`rig-lm-avatar--${rangAvatar('SCI DU PARC')}`)
    expect(screen.getByText('SCI DU PARC').tagName).toBe('B')
    expect(screen.getByText('Modification · 004176').className).toBe('rig-lm-identite__objet')
    expect(container.querySelector('td')!.title).toBe('tout')
    expect(screen.getByText('Procedure collective').className).toBe('rig-lm-pastille rig-lm-t-orange')
    expect(screen.getByText('Radiee').className).toBe('rig-lm-etat rig-lm-t-rouge')
  })

  // Lot 4 (Factures) : un article de facture n'est ni un client ni un dossier, il n'a pas d'avatar ; l'ecran
  // ecrivait la cellule a la main. Entree qui ferait echouer ce test : avatar={false}, ignore par l'ancien composant.
  it('CelluleIdentite sans avatar : nom en gras et objet en gris, sans rond d\'initiales', () => {
    const { container } = dansUneLigne(<CelluleIdentite avatar={false} nom="Frais de greffe" objet="FG01" titre="FG01 Frais de greffe" />)
    expect(container.querySelector('.rig-lm-avatar')).toBeNull()
    expect(screen.getByText('Frais de greffe').className).toBe('rig-lm-identite__nom')
    expect(screen.getByText('FG01').className).toBe('rig-lm-identite__objet')
    expect(container.querySelector('td')!.title).toBe('FG01 Frais de greffe')
  })

  // Lot 5 (Correspondances, capture orange) : un etat revenu a la ligne centrait son point ENTRE les deux lignes.
  // Entree qui ferait echouer ce test : une feuille ou .rig-lm-etat reste en align-items:center.
  it('PointEtat : le point face a la PREMIERE ligne quand le texte revient a la ligne', () => {
    expect(declarations('.rig-lm-etat')['align-items']).toBe('flex-start')
    // Le point (7 px) centre dans la hauteur d'une ligne : (1lh - 7px) / 2 au-dessus de lui.
    expect(declarations('.rig-lm-etat i')['margin-top']).toBe('calc((1lh - 7px) / 2)')
    expect(declarations('.rig-lm-etat i').height).toBe('7px')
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

  it('LigneDetail couvre toutes les colonnes : champs (vide = tiret), actions', () => {
    const ouvrir = vi.fn()
    const { container } = render(<table><tbody>
      <LigneDetail colonnes={7} champs={[{ libelle: 'Id instance', valeur: '55210' }, { libelle: 'SIREN', valeur: '' }]}
                   actions={[{ libelle: 'Ouvrir', fort: true, agir: ouvrir }, { libelle: 'Historique', agir: vi.fn(), desactive: true }]}>
        <span>compte rendu</span>
      </LigneDetail>
    </tbody></table>)
    expect(container.querySelector('tr.rig-lm-detail > td')!.getAttribute('colspan')).toBe('7')
    expect([...container.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent)).toEqual(['Id instance55210', 'SIREN—'])
    fireEvent.click(screen.getByRole('button', { name: 'Ouvrir' }))
    expect(ouvrir).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('button', { name: 'Ouvrir' }).className).toContain('rig-lm-outil--fort')
    expect((screen.getByRole('button', { name: 'Historique' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('compte rendu')).toBeTruthy()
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

  it('PiedListe : les totaux puis l\'aide', () => {
    const { container } = render(<PiedListe aide="Double-clic…"><span><b>15</b> affaires</span></PiedListe>)
    expect(container.querySelector('.rig-lm-pied')!.textContent).toBe('15 affairesDouble-clic…')
    expect(screen.getByText('Double-clic…').className).toBe('rig-lm-pied__aide')
  })
})

// /draft du 09/12/2026 (conv-2427) : Raphael a choisi « Capture resserree » (une carte par ligne, deux etages, 44 px)
// avec la selection de la 5 et la barre d'en-tete noire de la 6. Entree qui ferait echouer ces tests : l'ancien socle
// (tableau a filets de 32 px, nom et objet sur une meme ligne, aucune case ni barre de selection).
describe('cartes a deux etages', () => {
  it('chaque ligne est une carte de 44 px separee de la suivante, sur le fond de l\'ecran', () => {
    const P = '.rig-lm .rig-table.rig-lm-table'
    expect(declarations(P)).toMatchObject({ 'border-collapse': 'separate', 'border-spacing': '0' })
    const cellule = declarations(`${P} tbody td`)
    expect(cellule).toMatchObject({ 'box-sizing': 'border-box', height: '50px', 'border-top': '6px solid transparent',
                                    'background-clip': 'padding-box', 'background-color': 'var(--rig-surface)' })
    expect(declarations(`${P} tbody td:first-child`)['border-left']).toBe('1px solid var(--rig-bord)')
    expect(declarations(`${P} tbody td:last-child`)['border-right']).toBe('1px solid var(--rig-bord)')
    expect(declarations('.rig-lm .rig-table-cadre:has(> .rig-lm-table)').background).toBe('var(--rig-fond)')
    // La ligne depliee prolonge SA carte : ni ecart au-dessus, ni coins hauts.
    expect(declarations(`${P} tbody tr.rig-lm-detail td`)).toMatchObject({ 'border-top': '0', 'border-radius': '0 0 9px 9px' })
  })

  it('l\'en-tete est une barre noire arrondie ; la colonne triee se lit en accent', () => {
    const P = '.rig-lm .rig-table.rig-lm-table'
    expect(declarations(`${P} thead th`).background).toBe('var(--rig-texte)')
    expect(declarations(`${P} thead th:first-child`)['border-radius']).toBe('8px 0 0 8px')
    expect(declarations(`${P} thead th[aria-sort="ascending"]`).color).toContain('var(--rig-or)')
    expect(declarations(`${P} thead th[aria-sort="descending"]`).color).toContain('var(--rig-or)')
  })

  // Demande du 09/12/2026 : « regarde bien les vues que le lot d'Arthur a generees ». Les ecrans generes
  // (web/src/ecrans/formes, TableLignes) posent le meme tableau du socle, avec leurs propres rangees : ligne en erreur et son
  // message dessous, ligne depliee rig-eg-detail, case native. Entree qui ferait echouer ce test : une carte dont le fond
  // efface le rouge de rig-ecrans-generes.css (moins precis), ou un message d'erreur pose en carte separee de sa ligne.
  it('ecrans generes : la ligne en erreur garde son rouge, son message et son detail restent dans sa carte', () => {
    const P = '.rig-lm .rig-table.rig-lm-table'
    expect(declarations(`${P} tbody tr.rig-eg-ligne--erreur td`)['background-color']).toContain('var(--rig-erreur)')
    expect(declarations(`${P} tbody tr.rig-eg-ligne-erreur td`)).toMatchObject({ 'border-top': '0', 'border-radius': '0 0 9px 9px' })
    expect(declarations(`${P} tbody tr.rig-eg-detail td`)).toMatchObject({ 'border-top': '0', 'border-radius': '0 0 9px 9px' })
    // La rangee suivie de sa suite ne ferme pas sa carte (selecteur :has, coupe aux virgules par le lecteur de feuille).
    const ouvertes = regles().filter((r) => r.selecteurs.some((s) => s.includes('tr:has(+ tr.rig-lm-detail')))
    expect(ouvertes.some((r) => r.declarations['border-bottom-width'] === '0')).toBe(true)
    expect(declarations('.rig-lm .rig-lm-table .rig-eg-case-cellule input[type="checkbox"]')['border-radius']).toBe('50%')
  })

  it('CelluleIdentite : le nom au-dessus de l\'objet, dans une meme colonne', () => {
    const { container } = dansUneLigne(<CelluleIdentite avatar={false} nom="SCI DU PARC" objet="Modification · 004176" />)
    const textes = container.querySelector('.rig-lm-identite__textes')!
    expect([...textes.children].map((e) => e.className)).toEqual(['rig-lm-identite__nom', 'rig-lm-identite__objet'])
    expect(declarations('.rig-lm-identite__textes')['flex-direction']).toBe('column')
  })

  it('CelluleDeuxEtages : un haut en gras, un bas en gris ; la date peut etre en chasse fixe', () => {
    const { container } = dansUneLigne(<>
      <CelluleDeuxEtages haut="Demandes" bas="Dossier 004176" titre="Demandes" />
      <CelluleDeuxEtages haut="01/09/2026" bas="R. VILAIN" mono />
    </>)
    const [traitement, creation] = [...container.querySelectorAll('td')]
    expect(traitement!.title).toBe('Demandes')
    expect(traitement!.querySelector('b.rig-lm-etages__haut')!.textContent).toBe('Demandes')
    expect(traitement!.querySelector('.rig-lm-etages__bas')!.textContent).toBe('Dossier 004176')
    expect(creation!.querySelector('.rig-lm-etages')!.className).toBe('rig-lm-etages rig-lm-etages--mono')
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
  function Ecran({ avecPanneau = true, children }: { avecPanneau?: boolean; children?: ReactNode }) {
    return (
      <div className="rig-proc__corps">
        {avecPanneau && (
          <aside className="rig-criteres">
            <input aria-label="N° Affaire" />
            <select aria-label="Nature" defaultValue=""><option value="">Toutes</option><option value="c">Collective</option></select>
            <input aria-label="Nombre maxi" type="number" defaultValue="50" />
          </aside>
        )}
        <ListeModerne etiquette="Affaires"><EnteteListe titre="Affaires" />{children}</ListeModerne>
      </div>
    )
  }
  const bouton = () => screen.queryByRole('button', { name: /Criteres/ })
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
    expect(bouton()!.textContent).toBe('Criteres')
    fireEvent.change(screen.getByLabelText('N° Affaire'), { target: { value: '004176' } })
    fireEvent.change(screen.getByLabelText('Nature'), { target: { value: 'c' } })
    expect(bouton()!.textContent).toBe('Criteres2')
    // Une valeur par defaut (Nombre maxi 50) n'est pas un critere rempli ; remise a vide, le compte redescend.
    fireEvent.change(screen.getByLabelText('N° Affaire'), { target: { value: '' } })
    expect(bouton()!.textContent).toBe('Criteres1')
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

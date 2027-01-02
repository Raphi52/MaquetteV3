import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { bornerListe, styleDepuisTexte, Visionneuse } from './Visionneuse'
import { jetonsDuPanneau, PLEINES } from '../accueil/nouveau/charte'
import { contraste, meler, PALETTES } from '../accueil/nouveau/habits'
import { auRepos, horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../test/feuille'
import { morceaux } from '../test/morceaux'
import { actionsRcs, apercu, dossier, etapes, historique, ligneArbre, tache } from '../test/plan'
import type { DossierVue, GestePlan, RecapVue } from './types'

afterEach(cleanup)

// LA VISIONNEUSE D'AFFAIRE (lot 2 du passage a React). Ses regles (defauts,
// etapes, tache, colonnes) sont jouees par tests/PlanTravailCheck ; ici, le
// balisage rendu -- memes classes, MEMES MORCEAUX DE TEXTE que Razor (lus dans
// le code genere de Home.razor) -- et les gestes remontes au plan de travail.
function rendre(d: DossierVue = dossier()) {
  const plan = vi.fn<GestePlan>()
  const r = render(<Visionneuse dossier={d} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
  // « etapeVisible » part des que la zone des etapes est montee (teste a part).
  return { ...r, plan, gestes: () => plan.mock.calls.filter(([nom]) => nom !== 'etapeVisible').map(([nom, valeur]) => [nom, valeur ?? null]) }
}

describe('Visionneuse : entête, fiche sommaire en puces, points à corriger', () => {
  it('l\'entête : retour, filet du statut, identité, onglets du ruban, pastille des défauts, croix ; le ruban dessous', () => {
    const { container } = rendre()
    expect([...container.querySelector('.rig-vged > .rig-vged__entete')!.children].map((e) => e.className)).toEqual(['rig-ruban__tete', 'rig-ruban rig-ruban--dossier'])
    const entete = container.querySelector('.rig-vged__entete > .rig-ruban__tete')!
    // L'identite, les onglets, « Toutes les actions » (conv-3132), les points a corriger, la croix.
    expect(morceaux(entete)).toEqual(['<button>', ' ', '<span>', ' ', '<img>', ' ', '<div>', '<div>', '<button>', '<div>', '<button>'])
    expect([...entete.children].slice(4, 6).map((e) => e.textContent)).toEqual(['Dossier', 'Toutes les actions'])
    expect(entete.children[1]!.className).toBe('rig-filet-v rig-filet-v--alerte')
    // Le numero est un bouton : un clic le copie (barre d'actions du dossier, 20/11/2026).
    expect(morceaux(entete.querySelector('.rig-vged__titre')!)).toEqual(['<button>', ' ', '<span>'])
    expect(entete.querySelector('.rig-vged__titre')!.textContent).toBe('004176 Modification - SCI DU PARC')
    expect(entete.lastElementChild!.getAttribute('aria-label')).toBe("Fermer l'affaire")
  })

  it('dans la fenêtre d\'un onglet sorti, pas de flèche « Retour » (il n\'y a pas d\'accueil) ; la croix reste', () => {
    const { container, gestes } = rendre(dossier({ sortie: true }))
    const entete = container.querySelector('.rig-vged__entete > .rig-ruban__tete')!
    expect(morceaux(entete)).toEqual([' ', '<span>', ' ', '<img>', ' ', '<div>', '<div>', '<div>', '<button>'])
    expect(container.querySelector('[aria-label="Retour a l\'accueil"]')).toBeNull()
    fireEvent.click(entete.lastElementChild!)
    expect(gestes()).toEqual([['fermerDossier', null]])
  })

  it('« Document » n\'apparaît que si la pièce est ouverte et la colonne fermée', () => {
    const { container, gestes } = rendre(dossier({ boutonDocument: true }))
    const doc = [...container.querySelectorAll('button')].find((b) => b.textContent === 'Document')!
    fireEvent.click(doc)
    expect(gestes()).toEqual([['afficherDocument', null]])
  })

  it('la fiche sommaire : une puce par champ, a droite du ruban ; la mention en rouge si elle existe', () => {
    const { container, rerender, plan } = rendre()
    const puces = container.querySelectorAll('.rig-vged__entete .rig-vged__puces > .rig-vged__puce')
    expect(puces).toHaveLength(2)
    expect(morceaux(puces[0]!)).toEqual(['<span>', ' ', '<span>'])
    expect(puces[0]!.textContent).toBe('SIREN 812 445 901')
    expect(puces[0]!.lastElementChild!.className).toBe('rig-vged__puce-valeur rig-vged__puce-valeur--mono')
    expect(puces[1]!.lastElementChild!.className).toBe('rig-vged__puce-valeur')
    expect(container.querySelector('.rig-vged__mention')).toBeNull()
    const radiee = dossier()
    radiee.sommaire = { ...radiee.sommaire, mention: 'Radiée' }
    rerender(<Visionneuse dossier={radiee} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelector('.rig-vged__puces > .rig-vged__mention')!.textContent).toBe('Radiée')
  })

  it('la puce du dossier RCS du débiteur d\'une procédure collective est un lien : un clic ouvre ce dossier (plan-000b8029, lot 6)', () => {
    const pc = dossier()
    pc.sommaire = { ...pc.sommaire, champs: [{ libelle: 'Type', valeur: 'Procédure collective', mono: false },
      { libelle: 'Dossier RCS', valeur: '1995B00907 GROUPE GO SPORT', mono: true, ouvre: '1995B00907' }] }
    const { container, gestes } = rendre(pc)
    const puces = container.querySelectorAll('.rig-vged__puces > .rig-vged__puce')
    expect(puces[0]!.tagName).toBe('SPAN')
    expect(puces[1]!.tagName).toBe('BUTTON')
    expect(puces[1]!.className).toBe('rig-vged__puce rig-vged__puce--lien')
    expect(puces[1]!.getAttribute('title')).toBe('Ouvrir le dossier 1995B00907')
    expect(puces[1]!.textContent).toBe('Dossier RCS 1995B00907 GROUPE GO SPORT')
    fireEvent.click(puces[1]!)
    expect(gestes()).toEqual([['ouvrirNumero', '1995B00907']])
  })

  it('les points à corriger : une pastille dans l\'entête, qui deroule le suivi -- reste à faire, puis bilan du contrôle', () => {
    const { container, gestes } = rendre()
    const defauts = container.querySelector('.rig-ruban__tete > .rig-vged__defauts')!
    expect(defauts.className).toBe('rig-vged__defauts rig-vged__defauts--erreur')
    expect(defauts.getAttribute('role')).toBe('alert')
    expect(morceaux(defauts.querySelector('summary')!)).toEqual(['<svg>', '<b>', ' ', 'point à corriger'])
    // Rien en cours sur 004176 : le reste a faire, puis le bilan de la saisie ouverte.
    const liste = defauts.querySelector('.rig-vged__defauts-liste')!
    expect([...liste.children].map((e) => e.className)).toEqual(['rig-reste', 'rig-vged__defauts-bilan'])
    expect(liste.querySelector('.rig-vged__defauts-bilan > .rig-bilan')).not.toBeNull()
    const ligne = liste.querySelector('.rig-reste__ligne')!
    expect(ligne.textContent).toBe('Identite1 point')
    fireEvent.click(ligne)
    expect(gestes()).toEqual([['allerAuDefautBandeau', { etape: 1, fiche: 0 }]])
  })

  it('sans saisie ouverte (une fiche a sa place) : la liste n\'a pas de bilan', () => {
    const { container } = rendre(dossier({ etapes: null }))
    expect(container.querySelector('.rig-vged__defauts-bilan')).toBeNull()
    expect(container.querySelector('.rig-vged__defauts-liste > .rig-reste')).not.toBeNull()
  })

  it('la liste des points à corriger se referme au clic ailleurs et après le choix d\'une ligne', () => {
    const { container } = rendre()
    const liste = container.querySelector('.rig-vged__defauts details') as HTMLDetailsElement
    liste.open = true
    fireEvent.pointerDown(liste.querySelector('summary')!)
    expect(liste.open).toBe(true)
    fireEvent.pointerDown(container.querySelector('.rig-vged__arbre')!)
    expect(liste.open).toBe(false)
    liste.open = true
    fireEvent.click(liste.querySelector('.rig-reste__ligne')!)
    expect(liste.open).toBe(false)
  })

  it('sans défaut ni travail en cours, pas de pastille', () => {
    const { container } = rendre(dossier({ bandeau: null }))
    expect(container.querySelector('.rig-vged__defauts')).toBeNull()
  })
})

describe('Visionneuse : l\'historique des pièces, dans l\'onglet Suivi', () => {
  it('TOUTES les pièces : date, point, puis libellé et origine sur deux lignes ; la pièce ouverte marquée', () => {
    const { container } = rendre()
    const milieu = container.querySelector('.rig-vged__corps > .rig-vged__milieu')!
    expect([...milieu.children].map((e) => e.className)).toEqual(['rig-vged__guide rig-vged__donnees rig-accordeon'])
    const suivi = container.querySelector('.rig-vged__corps > .rig-vged__suivi')!
    expect(suivi.querySelector('.rig-chrono__titre')!.textContent).toBe('Historique des pièces 9')
    const pieces = suivi.querySelectorAll('.rig-chrono__piece')
    expect(pieces).toHaveLength(9)
    // Plus de « tout voir » : la liste defile dans sa carte.
    expect(suivi.querySelector('.rig-chrono__tout')).toBeNull()
    expect(morceaux(pieces[0]!)).toEqual(['<span>', '<span>', '<span>'])
    expect(morceaux(pieces[0]!.querySelector('.rig-chrono__texte'))).toEqual(['<span>', '<span>'])
    expect(pieces[0]!.querySelector('.rig-chrono__libelle')!.textContent).toBe('Kbis a jour')
    expect(pieces[0]!.querySelector('.rig-chrono__origine')!.textContent).toBe('Edition greffe')
    expect(pieces[0]!.className).toBe('rig-chrono__piece rig-chrono__piece--actif')
    expect(pieces[0]!.getAttribute('aria-current')).toBe('true')
    expect(pieces[0]!.getAttribute('title')).toBe('19/11/2026 · Dossier RCS · Edition greffe · 1 p.')
    // L'annee en tete de ses pieces, comme dans le draft : 2026 (2 pieces), 2024 (6), puis 2023.
    expect([...suivi.querySelectorAll('.rig-chrono__liste > li')].map((l) => l.className || l.querySelector('.rig-chrono__date')!.textContent))
      .toEqual(['rig-chrono__annee', '19/11', '15/09', 'rig-chrono__annee', '12/12', '15/11', '12/11', '15/10', '08/10', '18/06',
                'rig-chrono__annee', '03/03'])
    expect([...suivi.querySelectorAll('.rig-chrono__annee')].map((a) => a.textContent)).toEqual(['2026', '2024', '2023'])
    expect(pieces[0]!.querySelector('.rig-chrono__point')!.className).toBe('rig-chrono__point rig-chrono__point--rcs')
    expect(pieces[1]!.className).toBe('rig-chrono__piece')
  })

  it('le point d\'une pièce rangée dans une rubrique prend la couleur du liseré de l\'arbre', () => {
    const { container } = rendre()
    const pieces = container.querySelectorAll('.rig-chrono__piece')
    // n12 : « Depots sur la procedure », sous la rubrique Procedures collectives (teinte 7).
    const point = pieces[2]!.querySelector('.rig-chrono__point') as HTMLElement
    expect(point.className).toBe('rig-chrono__point rig-chrono__point--jud rig-chrono__point--groupe')
    expect(point.style.getPropertyValue('--rig-chrono-teinte')).toBe('var(--rig-groupe-7)')
    // Le Kbis a jour, hors rubrique, garde l'or du dossier RCS.
    expect((pieces[0]!.querySelector('.rig-chrono__point') as HTMLElement).style.getPropertyValue('--rig-chrono-teinte')).toBe('')
  })

  it('un clic sur une pièce remonte « historiqueOuvrir » avec son identifiant', () => {
    const { container, gestes } = rendre()
    fireEvent.click(container.querySelectorAll('.rig-chrono__piece')[3]!)
    expect(gestes()).toEqual([['historiqueOuvrir', 'n13']])
  })

  it('un dossier du greffe : la lecture des pièces se dit dans l\'arbre et l\'historique ; en panne, elle se relance', () => {
    const avis = { etat: 'lecture' as const, titre: 'Pièces du dossier', texte: 'Lecture des pièces dans la base du greffe…', relire: false }
    const { container, gestes, plan, rerender } = rendre(dossier({ historique: [], avisPieces: avis }))
    expect([...container.querySelectorAll('.rig-vged__avis--lecture p')].map((p) => p.textContent)).toEqual([avis.texte, avis.texte])
    expect(container.querySelector('.rig-vged__arbre .rig-vged__avis, .rig-chrono .rig-vged__avis')).not.toBeNull()
    expect(container.querySelector('.rig-vged__avis button')).toBeNull()
    const panne = { ...avis, etat: 'panne' as const, texte: 'La base du greffe 3801 ne répond pas.', relire: true }
    rerender(<Visionneuse dossier={dossier({ avisPieces: panne })} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelectorAll('.rig-chrono__piece').length).toBeGreaterThan(0)
    fireEvent.click(container.querySelector('.rig-chrono .rig-vged__avis--panne button')!)
    expect(gestes()).toEqual([['ouvrirNumero', '004176']])
  })

  it('un dossier du greffe : l\'avis de la colonne des données se ferme, comme la fiche qu\'il remplace', () => {
    const avis = { etat: 'panne' as const, titre: 'Informations non lues', texte: 'Accès au dossier refusé.', relire: true }
    const { container, gestes } = rendre(dossier({ etapes: null, fiche: null, avis }))
    const croix = container.querySelector('.rig-vged__milieu .rig-vged__avis-tete button[aria-label="Fermer"]')!
    expect(croix.textContent).toBe('×')
    fireEvent.click(croix)
    expect(gestes()).toEqual([['ficheFermer', null]])
  })

  it('aucune pièce datée : pas d\'historique', () => {
    const { container, rerender, plan } = rendre(dossier({ historique: dossier().historique.slice(0, 2) }))
    expect(container.querySelectorAll('.rig-chrono__piece')).toHaveLength(2)
    rerender(<Visionneuse dossier={dossier({ historique: [] })} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelector('.rig-chrono')).toBeNull()
  })

  it('colonne des données fermée : l\'historique reste dans la colonne de suivi', () => {
    const { container } = rendre(dossier({ etapes: null, fiche: null, poignee2: false }))
    expect(container.querySelector('.rig-vged__milieu')).toBeNull()
    expect(container.querySelector('.rig-vged__suivi .rig-chrono')).not.toBeNull()
  })

  it('la pièce ouverte change : l\'arbre defile jusqu\'a sa ligne choisie, une seule fois', () => {
    const defiler = vi.fn()
    const original = Element.prototype.scrollIntoView
    Element.prototype.scrollIntoView = defiler
    try {
      const { container, rerender, plan } = rendre()
      defiler.mockClear()
      const rapport = dossier({
        arbre: ligneArbre('n1', '004176 Modification - SCI DU PARC', [{ ...ligneArbre('n13', 'Dépôt du rapport du mandataire', [], 1), actif: true }]),
        historique: historique().map((p) => ({ ...p, actif: p.id === 'n13' })),
      })
      const vue = (d: DossierVue) => <Visionneuse dossier={d} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />
      rerender(vue(rapport))
      expect(defiler).toHaveBeenCalledTimes(1)
      expect(defiler.mock.contexts[0]).toBe(container.querySelector('.rig-vged__arbre .rig-arbre__ligne--actif'))
      expect(defiler).toHaveBeenCalledWith({ block: 'nearest' })
      rerender(vue({ ...rapport }))
      expect(defiler).toHaveBeenCalledTimes(1)
    } finally {
      Element.prototype.scrollIntoView = original
    }
  })
})

describe('Visionneuse : les colonnes', () => {
  it('le style des colonnes calcule par le C# devient le style du corps', () => {
    expect(styleDepuisTexte('grid-template-columns: 400px 6px minmax(0, 1fr); user-select: none'))
      .toEqual({ gridTemplateColumns: '400px 6px minmax(0, 1fr)', userSelect: 'none' })
    const { container } = rendre()
    expect((container.querySelector('.rig-vged__corps') as HTMLElement).style.gridTemplateColumns)
      .toBe('400px 6px 420px 6px minmax(0px, 1fr)')
  })

  it('arbre, poignée, DOCUMENT au centre, poignée, données, poignée, fil et historique : dans cet ordre', () => {
    const { container } = rendre()
    expect([...container.querySelector('.rig-vged__corps')!.children].map((e) => e.className)).toEqual([
      'rig-vged__arbre rig-panneau', 'rig-vged__poignee', 'rig-vged__guide rig-vged__apercu rig-panneau', 'rig-vged__poignee',
      'rig-vged__milieu rig-panneau', 'rig-vged__poignee rig-vged__poignee--suivi', 'rig-vged__suivi',
    ])
  })

  it('le panneau des éditions court SOUS les zones, replie en barre ; deplie, a la hauteur du C#', () => {
    const { container } = rendre()
    expect([...container.querySelector('.rig-vged')!.children].map((e) => e.className)).toEqual([
      'rig-vged__entete rig-panneau', 'rig-vged__corps', 'rig-vged__editions rig-vged__editions--replie',
    ])
    cleanup()
    const deplie = rendre(dossier({ editionsReplie: false, editionsHauteur: 340 })).container
    const panneau = deplie.querySelector('.rig-vged > .rig-vged__editions') as HTMLElement
    expect(panneau.className).toBe('rig-vged__editions')
    expect(panneau.style.height).toBe('340px')
    expect(deplie.querySelectorAll('.rig-vged__corps > .rig-vged__editions')).toHaveLength(0)
  })

  it('les poignees remontent leur colonne et l\'abscisse ; le voile suit le pointeur puis lache', () => {
    const { container, gestes } = rendre(dossier({ voile: true }))
    const [p1, p2, p3] = container.querySelectorAll('.rig-vged__poignee')
    // La troisieme envoie aussi la largeur RENDUE du suivi : sa largeur souple
    // (un cinquieme de la fenetre) n'est pas connue du C#.
    const suivi = container.querySelector('.rig-vged__suivi')!
    suivi.getBoundingClientRect = () => ({ width: 312 }) as DOMRect
    fireEvent.pointerDown(p1!, { clientX: 400 })
    fireEvent.pointerDown(p2!, { clientX: 820 })
    fireEvent.pointerDown(p3!, { clientX: 1500 })
    const voile = container.querySelector('.rig-vged__voile')!
    fireEvent.pointerMove(voile, { clientX: 450, clientY: 10 })
    fireEvent.pointerUp(voile)
    expect(gestes()).toEqual([
      ['redimDebut', { colonne: 1, x: 400 }], ['redimDebut', { colonne: 2, x: 820 }],
      ['redimDebut', { colonne: 3, x: 1500, largeur: 312 }],
      ['redim', { x: 450, y: 10 }], ['redimFin', null],
    ])
  })

  it('l\'entête de l\'arbre, le filtre et sa croix', () => {
    const { container, gestes, rerender, plan } = rendre()
    expect(morceaux(container.querySelector('.rig-arbre__entete')!)).toEqual(['<span>', ' ', '<button>', ' ', '<button>'])
    // Le libelle reste « Visualisation du dossier · N pieces » (decision du plan : un habit garde ses libelles) : « 42 pieces » se
    // LIT dans la pilule, pas seulement au survol (objection du juge final, plan-206476cf, lot 6).
    expect(container.querySelector('.rig-arbre__entete .rig-arbre__libelle')!.textContent).toBe('Visualisation du dossier 42 pièces')
    expect(container.querySelector('.rig-arbre__entete .rig-arbre__pieces')!.textContent).toBe('42 pièces')
    const filtre = container.querySelector('.rig-arbre__filtre') as HTMLInputElement
    expect(filtre.getAttribute('placeholder')).toBe("Filtrer l'arbre...")
    expect(container.querySelector('.rig-arbre__filtre-effacer')).toBeNull()
    fireEvent.input(filtre, { target: { value: 'Kb' } })
    rerender(<Visionneuse dossier={dossier({ filtre: 'Kb' })} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    fireEvent.click(container.querySelector('.rig-arbre__filtre-effacer')!)
    expect(gestes()).toEqual([['filtre', 'Kb'], ['effacerFiltre', null]])
  })

  it('une seule pièce : le titre de l\'arbre dit « 1 pièce », au singulier', () => {
    const { container } = rendre(dossier({ pieces: 1 }))
    expect(container.querySelector('.rig-arbre__entete .rig-arbre__pieces')!.textContent).toBe('1 pièce')
  })

  it('le classeur est rendu sous .rig-arbre et ses gestes partent au plan de travail', () => {
    const { container, gestes } = rendre()
    // Le classeur ne montre plus la ligne racine (l'affaire, deja dans l'entete) : la piece seule.
    const lignes = container.querySelectorAll('.rig-arbre .rig-arbre__ligne')
    expect([...lignes].map((l) => l.textContent!.trim())).toEqual(['Statuts signés⋮'])
    fireEvent.click(lignes[0]!)
    expect(gestes()[0]).toEqual(['arbreActiver', 'n2'])
  })
})

describe('Visionneuse : la saisie guidée en accordéon, numéros en colonne, contrôle en bas', () => {
  // jsdom ne mesure rien : chaque ligne d'etape est posee a 40 px de la precedente.
  function poserLesEtapes() {
    const original = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetTop')!
    Object.defineProperty(HTMLElement.prototype, 'offsetTop', {
      configurable: true,
      get(this: HTMLElement) { return this.dataset.etape ? Number(this.dataset.etape) * 40 : 0 },
    })
    return () => Object.defineProperty(HTMLElement.prototype, 'offsetTop', original)
  }

  it('la zone des étapes dit au C# son étape des qu\'elle apparaît (celle du haut, ou celle demandée), puis joue le défilement demande', () => {
    const plan = vi.fn<GestePlan>()
    const joue = { current: 0 }
    const scrollTo = vi.fn()
    const original = HTMLElement.prototype.scrollTo
    HTMLElement.prototype.scrollTo = scrollTo as unknown as typeof original
    const retirer = poserLesEtapes()
    try {
      // Sans defilement demande : l'etape du haut.
      const sans = render(<Visionneuse dossier={dossier()} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
      expect(plan.mock.calls).toEqual([['etapeVisible', 0]])
      sans.unmount()
      plan.mockClear()
      // Une piece ouverte sur l'etape 3 : c'est elle que le pied annonce, meme
      // si la zone ne peut pas la monter jusqu'en haut (src/plan/pagination.ts).
      const { rerender } = render(<Visionneuse dossier={dossier()} pagination={0} defilement={{ numero: 4, index: 2, doux: false }}
                                               defilementJoue={joue} plan={plan} />)
      expect(plan.mock.calls).toEqual([['etapeVisible', 2]])
      expect(scrollTo).toHaveBeenCalledWith({ top: 80, behavior: 'auto' })
      expect(joue.current).toBe(4)
      // Le meme numero n'est pas rejoue ; un numero neuf l'est, en douceur.
      rerender(<Visionneuse dossier={dossier()} pagination={0} defilement={{ numero: 4, index: 2, doux: false }} defilementJoue={joue} plan={plan} />)
      rerender(<Visionneuse dossier={dossier()} pagination={0} defilement={{ numero: 5, index: 1, doux: true }} defilementJoue={joue} plan={plan} />)
      expect(scrollTo).toHaveBeenCalledTimes(2)
      expect(scrollTo).toHaveBeenLastCalledWith({ top: 40, behavior: 'smooth' })
    } finally {
      HTMLElement.prototype.scrollTo = original
      retirer()
    }
  })

  it('les numéros en colonne a gauche des étapes, le pied ensuite (champs du contrôle, Valider, croix), sans oeil quand le document est affiché', () => {
    const { container, gestes } = rendre()
    const donnees = container.querySelector('.rig-vged__donnees')!
    expect(donnees.className).toBe('rig-vged__guide rig-vged__donnees rig-accordeon')
    expect(donnees.querySelector('.rig-guide__entete')).toBeNull()
    const cadre = donnees.firstElementChild!
    expect(cadre.className).toBe('rig-accordeon__cadre')
    expect([...cadre.children].map((e) => e.className)).toEqual(['rig-accordeon__numeros', 'rig-accordeon__etapes'])
    const pied = donnees.lastElementChild!
    expect(pied.className).toBe('rig-guide__controle rig-guide__controle--bloque')
    // Ordre du balisage = ordre de tabulation : validation, Valider, outils. Plus de
    // titre ni de bilan : la piece est nommee en tete du document, le bilan se
    // deroule sous la pastille de l'entete.
    expect([...pied.children].map((e) => e.className)).toEqual(
      ['rig-guide__validation', 'rig-bouton rig-bouton--fort rig-guide__valider', 'rig-guide__outils'])
    expect(morceaux(pied)).toEqual(['<div>', ' ', '<button>', ' ', '<div>'])
    expect(pied.querySelector('.rig-kicker')).toBeNull()
    expect(pied.querySelector('.rig-bilan')).toBeNull()
    expect(pied.querySelector('[aria-label="Afficher le document"]')).toBeNull()
    fireEvent.click(pied.querySelector('.rig-guide__fermer')!)
    expect(gestes()).toEqual([['fermerEtapes', null]])
  })

  it('la colonne de numéros : le numéro de chaque étape, la visible allumée, celle à corriger en alerte ; un clic y va', () => {
    const { container, gestes } = rendre()
    const numeros = [...container.querySelectorAll('.rig-accordeon__numeros > .rig-accordeon__numero')]
    // Le numero, meme quand la pastille de la ligne dit « OK » ou « ! ».
    expect(numeros.map((n) => n.textContent)).toEqual(['1', '2', '3', '4'])
    expect(numeros.map((n) => n.getAttribute('title'))).toEqual(['Demande', 'Identite', 'Capital', 'Siege et etablissements'])
    expect(numeros.map((n) => n.className)).toEqual([
      'rig-accordeon__numero rig-accordeon__numero--complet',
      'rig-accordeon__numero rig-accordeon__numero--refuse rig-accordeon__numero--manque rig-accordeon__numero--courant',
      'rig-accordeon__numero rig-accordeon__numero--partiel',
      'rig-accordeon__numero rig-accordeon__numero--partiel rig-accordeon__numero--manque',
    ])
    expect(numeros.map((n) => n.getAttribute('aria-current'))).toEqual([null, 'step', null, null])
    fireEvent.click(numeros[3]!)
    expect(gestes()).toEqual([['allerEtape', 3]])
  })

  it('l\'oeil descend dans le pied, a cote de la croix', () => {
    const { container, gestes } = rendre(dossier({ etapes: etapes({ oeil: true }) }))
    const outils = container.querySelector('.rig-guide__controle .rig-guide__outils')!
    // « Interrompre » (TRA-021, lot 2 de la phase 3) precede l'oeil et la croix.
    expect(morceaux(outils)).toEqual(['<span>', '<button>', '<button>'])
    expect(outils.querySelector('.rig-guide__interrompre button')?.textContent).toBe('Interrompre')
    fireEvent.click(outils.querySelector('[aria-label="Afficher le document"]')!)
    expect(gestes()).toEqual([['afficherDocument', null]])
  })

  it('une ligne par étape : pastille, nom, resume et compte en morceaux ; un clic la deplie ou la replie', () => {
    const { container, gestes } = rendre()
    const sections = container.querySelectorAll('.rig-accordeon__etape')
    expect(sections).toHaveLength(4)
    expect(sections[1]!.className).toBe('rig-bloc rig-lm-t-violet rig-accordeon__etape rig-accordeon__etape--refuse rig-accordeon__etape--ouverte rig-accordeon__etape--courante')
    expect(sections[1]!.id).toBe('rig-etape-1')
    expect(sections[1]!.getAttribute('data-etape')).toBe('1')
    expect(sections[3]!.className).toBe('rig-bloc rig-lm-t-vert rig-accordeon__etape rig-accordeon__etape--partiel')
    const identite = sections[1]!.querySelector('.rig-accordeon__ligne')!
    expect(morceaux(identite)).toEqual(['<span>', ' ', '<img>', ' ', '<span>', ' ', '<span>', ' ', '<span>', '<svg>'])
    expect(identite.getAttribute('aria-expanded')).toBe('true')
    expect(identite.getAttribute('title')).toBe('Identite')
    expect(identite.querySelector('.rig-accordeon__pastille')!.textContent).toBe('!')
    expect(identite.querySelector('.rig-accordeon__nom')!.textContent).toBe('Identite')
    expect(morceaux(identite.querySelector('.rig-accordeon__defaut')!)).toEqual(['1', ' valeur(s) refusée(s)'])
    expect(morceaux(identite.querySelector('.rig-accordeon__compte')!)).toEqual(['11', ' / ', '14'])
    // Repliee : les fiches et les requis manquants restent dans le resume.
    const siege = sections[3]!.querySelector('.rig-accordeon__ligne')!
    expect(siege.getAttribute('aria-expanded')).toBe('false')
    expect(morceaux(siege.querySelector('.rig-accordeon__fiches')!)).toEqual(['2', ' ', 'etablissement', 's'])
    expect(morceaux(siege.querySelector('.rig-accordeon__requis')!)).toEqual(['2', ' requis manquant(s)'])
    // Depliee et sans defaut : le resume nomme sa table.
    expect(sections[0]!.querySelector('.rig-accordeon__source')!.textContent).toBe('table DEMANDE')
    expect(sections[2]!.querySelector('.rig-accordeon__source')).toBeNull()
    fireEvent.click(identite)
    fireEvent.click(siege)
    expect(gestes()).toEqual([['basculerEtape', 1], ['basculerEtape', 3]])
  })

  it('seules les étapes dépliées portent leurs champs', () => {
    const { container } = rendre()
    const sections = container.querySelectorAll('.rig-accordeon__etape')
    expect(sections[1]!.querySelector('.rig-accordeon__corps')).not.toBeNull()
    expect(sections[2]!.querySelector('.rig-accordeon__corps')).toBeNull()
    expect(sections[3]!.querySelector('.rig-accordeon__corps')).toBeNull()
  })

  it('un champ : libellé et « requis », saisie, refus ou manque, colonne ; frappe et sortie remontent', () => {
    const { container, gestes } = rendre()
    const labels = container.querySelectorAll('.rig-accordeon__etape--courante .rig-saisie-champ')
    expect(labels[0]!.className).toBe('rig-saisie-champ rig-saisie-champ--moitie rig-saisie-champ--refuse')
    expect(labels[2]!.className).toBe('rig-saisie-champ rig-saisie-champ--pleine rig-saisie-champ--manque')
    expect(morceaux(labels[0]!)).toEqual(['<span>', '<input>', '<span>', '<span>'])
    expect(morceaux(labels[0]!.firstElementChild!)).toEqual(['SIREN', '<span>'])
    expect(labels[0]!.querySelector('.rig-saisie-champ__refus')!.textContent).toBe('cle de controle du SIREN incorrecte')
    expect(labels[2]!.querySelector('.rig-saisie-champ__manque')!.textContent).toBe('à renseigner')
    const saisie = labels[0]!.querySelector('input') as HTMLInputElement
    expect(saisie.value).toBe('402 118 447')
    fireEvent.input(saisie, { target: { value: '109 678 235' } })
    fireEvent.change(saisie, { target: { value: '109 678 235' } })
    const liste = labels[1]!.querySelector('select') as HTMLSelectElement
    expect([...liste.options].map((o) => o.value)).toEqual(['', 'Personne morale', 'Personne physique'])
    expect(liste.value).toBe('Personne morale')
    fireEvent.change(liste, { target: { value: 'Personne physique' } })
    expect(gestes()).toEqual([
      ['saisie', { etape: 'IDENTITE', colonne: 'DSSRC_SIREN', valeur: '109 678 235' }],
      ['ecrire', { etape: 'IDENTITE', colonne: 'DSSRC_SIREN', valeur: '109 678 235' }],
      ['ecrire', { etape: 'IDENTITE', colonne: 'DSSRC_TYPE_RCS', valeur: 'Personne physique' }],
    ])
  })

  it('une étape multiple : ses fiches en onglets, ajout et retrait', () => {
    const e = etapes()
    e.pages[3] = { ...e.pages[3]!, ouverte: true }
    const { container, gestes } = rendre(dossier({ etapes: e }))
    const fiches = container.querySelector('.rig-fiches')!
    expect(morceaux(fiches)).toEqual(['<button>', '<button>', '<button>', '<button>'])
    const [f1, f2, ajout, retrait] = fiches.querySelectorAll('button')
    expect(f2!.className).toBe('rig-fiches__onglet rig-fiches__onglet--actif')
    expect(morceaux(f1!)).toEqual(['Etablissement', ' ', '1'])
    fireEvent.click(f1!)
    fireEvent.click(ajout!)
    fireEvent.click(retrait!)
    expect(gestes()).toEqual([['choisirFiche', { etape: 'SIEGE', index: 0 }], ['ajouterFiche', 'SIEGE'], ['supprimerFiche', 'SIEGE']])
  })

  it('le contrôle : ce qui bloque sous la pastille de l\'entête, les champs de l\'étape Contrôle a cote de Valider dans le pied, éteint tant qu\'un point bloque', () => {
    const recapBloque: RecapVue = { valide: false, nombre: 2, titre: '2 points bloquent la validation', aManquer: 1, refusees: 1, groupes: [
      { indexEtape: 1, fiche: 0, etape: 'Identité', multi: false, unite: 'Fiche', nombre: 1, points: [
        { champ: 'SIREN', motif: 'clé incorrecte', colonne: 'DSSRC_SIREN', manquant: false }] },
      { indexEtape: 6, fiche: 0, etape: 'Contrôle', multi: false, unite: 'Fiche', nombre: 1, points: [
        { champ: 'État du dossier', motif: 'à renseigner', colonne: 'DSSRC_ETAT_DOSSIER', manquant: true }] }] }
    const { container, gestes, rerender, plan } = rendre(dossier({ etapes: etapes({ recap: recapBloque }) }))
    // Aucune ligne « Controle » dans la liste : ses champs sont dans le pied.
    expect([...container.querySelectorAll('.rig-accordeon__nom')].map((n) => n.textContent)).not.toContain('Contrôle')
    expect(container.querySelector('.rig-guide__controle .rig-bilan')).toBeNull()
    const bilan = container.querySelector('.rig-vged__entete .rig-vged__defauts-bilan > .rig-bilan')!
    expect(morceaux(bilan)).toEqual(['<span>', ' ', '<button>'])
    expect(bilan.querySelector('.rig-recap__pastille')!.className).toBe('rig-recap__pastille rig-recap__pastille--bloque')
    expect(bilan.querySelector('.rig-bilan__titre')!.textContent).toBe('2 points bloquent la validation')
    // Deux morceaux insecables, separes par « · » : la ligne ne se coupe qu'entre eux.
    const detail = bilan.querySelector('.rig-bilan__detail')!
    expect(morceaux(detail)).toEqual(['<span>', ' · ', '<span>'])
    expect([...detail.children].map((s) => morceaux(s))).toEqual([['1', ' à renseigner'], ['1', ' valeur(s) refusée(s)']])

    // La rangee de validation : les champs de Controle ; l'etat du dossier dit
    // pourquoi il bloque. Valider, a part, reste eteint.
    const validation = container.querySelector('.rig-guide__controle .rig-guide__validation')!
    expect(morceaux(validation)).toEqual(['<div>'])
    expect([...validation.querySelectorAll('.rig-saisie-champ__libelle')].map((l) => l.firstChild!.textContent))
      .toEqual(['Texte de la mention', 'Etat du dossier'])
    expect(validation.querySelector('.rig-saisie-champ--refuse .rig-saisie-champ__refus')!.textContent)
      .toBe('a passer a « Conforme » pour valider le dossier')
    const valider = container.querySelector('.rig-guide__controle > .rig-guide__valider') as HTMLButtonElement
    expect(valider.textContent).toBe('Valider le dossier')
    expect(valider.className).toBe('rig-bouton rig-bouton--fort rig-guide__valider')
    expect(valider.disabled).toBe(true)
    // Les champs ecrivent dans l'etape CONTROLE, comme dans la liste.
    fireEvent.input(validation.querySelector('input')!, { target: { value: 'Radiation d\'office' } })
    fireEvent.change(validation.querySelector('select')!, { target: { value: 'Conforme' } })
    // Le texte du bilan mene au premier point DE LA LISTE (Identite), pas au controle deja a l'ecran.
    fireEvent.click(bilan.querySelector('.rig-bilan__texte--lien')!)

    // Seul un point du controle bloque : il est sous les yeux, le bilan n'est plus un lien.
    const seulControle: RecapVue = { ...recapBloque, nombre: 1, refusees: 0, groupes: [recapBloque.groupes[1]!] }
    rerender(<Visionneuse dossier={dossier({ etapes: etapes({ recap: seulControle }) })} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelector('.rig-bilan__texte--lien')).toBeNull()

    // Plus rien ne bloque : Valider s'allume, le filet passe au vert (classe --pret).
    const pret: RecapVue = { valide: false, nombre: 0, titre: 'Rien ne bloque la validation', aManquer: 0, refusees: 0, groupes: [] }
    rerender(<Visionneuse dossier={dossier({ etapes: etapes({ recap: pret }) })} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelector('.rig-guide__controle')!.className).toBe('rig-guide__controle rig-guide__controle--pret')
    expect((container.querySelector('.rig-guide__valider') as HTMLButtonElement).disabled).toBe(false)
    fireEvent.click(container.querySelector('.rig-guide__valider')!)

    // Dossier valide : « Rouvrir la saisie » prend la place de Valider, a cote des memes champs.
    const ok: RecapVue = { valide: true, nombre: 0, titre: '', aManquer: 0, refusees: 0, groupes: [] }
    rerender(<Visionneuse dossier={dossier({ etapes: etapes({ recap: ok }) })} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelector('.rig-guide__controle')!.className).toBe('rig-guide__controle rig-guide__controle--valide')
    expect(container.querySelector('.rig-bilan')!.className).toBe('rig-bilan rig-bilan--valide')
    expect(container.querySelector('.rig-guide__valider')!.textContent).toBe('Rouvrir la saisie')
    expect(container.querySelector('.rig-guide__validation .rig-champs')).not.toBeNull()
    fireEvent.click(container.querySelector('.rig-guide__valider')!)
    expect(gestes()).toEqual([
      ['saisie', { etape: 'CONTROLE', colonne: 'OBSRC_TEXTE_MENTION', valeur: 'Radiation d\'office' }],
      ['ecrire', { etape: 'CONTROLE', colonne: 'DSSRC_ETAT_DOSSIER', valeur: 'Conforme' }],
      ['allerAuDefaut', { etape: 1, fiche: 0 }], ['valider', null], ['rouvrir', null]])
  })
})

describe('Visionneuse : le document et le mode tache', () => {
  it('l\'aperçu : kicker en morceaux, six actions nommées, valeurs saisies sur la 1re feuille, folio', () => {
    const { container, gestes } = rendre()
    const a = container.querySelector('.rig-apercu')!
    expect(morceaux(a.querySelector('.rig-kicker')!)).toEqual(['<img>', 'PDF', ' · ', '2', ' page(s)', ' · ', '12/03/2024'])
    const actions = [...a.querySelectorAll('.rig-apercu__actions button')]
    expect(actions.map((b) => b.getAttribute('aria-label'))).toEqual(['Imprimer', 'Éditer', 'Détacher', 'Sauvegarder', 'Envoyer par mail', 'Fermer'])
    actions.forEach((b) => fireEvent.click(b))
    expect(gestes().map(([n]) => n)).toEqual(['imprimer', 'editer', 'detacher', 'sauvegarder', 'envoiMail', 'fermerApercu'])
    const feuilles = a.querySelectorAll('.rig-apercu__feuille')
    expect(morceaux(feuilles[0]!)).toEqual(['<dl>', '<div>', ' ', '<div>'])
    expect(morceaux(feuilles[0]!.querySelector('dl')!)).toEqual(['<dt>', '<dd>'])
    expect(morceaux(feuilles[1]!)).toEqual(['<div>', ' ', '<div>'])
    expect(morceaux(feuilles[1]!.querySelector('.rig-apercu__folio')!)).toEqual(['2', ' / ', '2'])
  })

  it('un document qu\'aucune étape ne remplit (courrier écrit pour l\'affaire) n\'a pas « Éditer » ; les autres actions restent', () => {
    const { container, gestes } = rendre(dossier({ apercu: { detachees: 0, apercu: apercu({ editable: false }) } }))
    const actions = [...container.querySelectorAll('.rig-apercu__actions button')]
    expect(actions.map((b) => b.getAttribute('aria-label'))).toEqual(['Imprimer', 'Détacher', 'Sauvegarder', 'Envoyer par mail', 'Fermer'])
    actions.forEach((b) => fireEvent.click(b))
    expect(gestes().map(([n]) => n)).toEqual(['imprimer', 'detacher', 'sauvegarder', 'envoiMail', 'fermerApercu'])
  })

  it('un PDF s ouvre a sa page : celle du passage lu quand la page Recherche l a ouvert', () => {
    const { container } = rendre(dossier({ apercu: { detachees: 0, apercu: apercu({ pdf: true, fichier: 'documents/synthese.pdf', page: 4, feuilles: [] }) } }))
    expect(container.querySelector('iframe.rig-apercu__pdf')!.getAttribute('src')).toBe('documents/synthese.pdf#page=4&view=FitH')
  })

  it('une pièce du greffe sans fichier : l\'aperçu dit lequel et pourquoi, situe la pièce, et grise les gestes avec leur raison', () => {
    const refus = { imprimer: 'L\'impression n\'est pas branchée.', detacher: 'Rien à montrer.', sauvegarder: 'Aucun fichier.', envoiMail: 'L\'envoi n\'est pas branché.' }
    const { container, gestes } = rendre(dossier({ apercu: { detachees: 0, apercu: apercu({ editable: false, pages: 0, feuilles: [], origine: 'Dépôt n°A2025/008570 du 10/07/2025', refus,
      document: { etat: 'absent', titre: 'Document conservé dans VidiGED', texte: 'Il s\'ouvre dans RIG v2.', adresse: '', bouton: null } }) } }))
    const a = container.querySelector('.rig-apercu')!
    expect(a.querySelector('.rig-kicker')!.textContent).toBe('PDF · 12/03/2024')
    expect(a.querySelector('.rig-apercu__entete .rig-guide__source')!.textContent).toBe('Dépôt n°A2025/008570 du 10/07/2025')
    expect(a.querySelector('.rig-vged__avis--absent p')!.textContent).toBe('Il s\'ouvre dans RIG v2.')
    expect(a.querySelector('.rig-vged__avis button, .rig-apercu__feuille, iframe')).toBeNull()
    const actions = [...a.querySelectorAll<HTMLButtonElement>('.rig-apercu__actions button')]
    expect(actions.map((b) => [b.disabled, b.title])).toEqual([[true, refus.imprimer], [true, refus.detacher], [true, refus.sauvegarder], [true, refus.envoiMail], [false, 'Fermer l\'aperçu']])
    actions.forEach((b) => fireEvent.click(b))
    expect(gestes()).toEqual([['fermerApercu', null]])
  })

  it('un Word de la base : un bouton l\'ouvre dans son logiciel', () => {
    const { container, gestes } = rendre(dossier({ apercu: { detachees: 0, apercu: apercu({ feuilles: [],
      document: { etat: 'externe', titre: 'Document Word', texte: 'Il ne s\'affiche pas dans cette page.', adresse: '', bouton: 'Ouvrir dans son logiciel' } }) } }))
    fireEvent.click(container.querySelector('.rig-vged__avis button')!)
    expect(gestes()).toEqual([['documentOuvrir', null]])
  })

  it('sans valeur saisie, la liste reste VIDE (rig-apercu__saisie:empty la masque)', () => {
    const { container } = rendre(dossier({ apercu: { detachees: 0, apercu: apercu({ feuilles: [{ numero: 1, total: 1, texte: 'x', valeurs: [] }] }) } }))
    expect(container.querySelector('.rig-apercu__saisie')!.childNodes).toHaveLength(0)
  })

  it('les documents sortis : leur nombre et « Tout rattacher » ; un message sous l\'entête', () => {
    const { container, gestes } = rendre(dossier({ apercu: { detachees: 2, apercu: apercu({ message: 'Envoyé à FILE1' }) } }))
    expect(morceaux(container.querySelector('.rig-vged__detachees .rig-guide__source')!))
      .toEqual(['2', ' fenêtre(s) ouverte(s) — chacune revient toujours à la même place.'])
    expect(container.querySelector('.rig-apercu__message')!.textContent).toBe('Envoyé à FILE1')
    fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Tout rattacher')!)
    expect(gestes()).toEqual([['rattacher', null]])
  })

  it('le bandeau de la tache : comptes en morceaux, Terminer éteint avec sa raison', () => {
    const { container, gestes } = rendre(dossier({ tache: tache() }))
    const bandeau = container.querySelector('.rig-tache__bandeau')!
    expect(morceaux(bandeau)).toEqual(['<span>', ' ', '<span>', ' ', '<button>', '<span>', ' ', '<button>', ' ', '<button>'])
    const etat = bandeau.querySelector('.rig-tache__etat')!
    expect(etat.className).toBe('rig-tache__etat rig-tache__etat--ok')
    expect(morceaux(etat)).toEqual(['1', ' / ', '1', ' champs renseignés\n', '<span>'])
    expect(morceaux(etat.querySelector('.rig-tache__reste')!)).toEqual(['+ ', '1', ' facultatif(s)'])
    const terminer = bandeau.querySelector('.rig-tache__terminer') as HTMLButtonElement
    expect(terminer.disabled).toBe(true)
    expect(terminer.getAttribute('title')).toBe('Reste a traiter : Transmission INPI (registre national)')
    fireEvent.click(bandeau.querySelector('.rig-tache__tout')!)
    expect(gestes()).toEqual([['basculerTout', null]])
  })

  // 04/12/2026, conv-2369 : « les taches je veux plus les voir dans le treeview, tout
  // uniquement dans cette popup ».
  it('la tache n\'est QUE dans la liste deroulee de la pastille : la colonne de l\'arbre n\'en a plus rien', () => {
    const { container } = rendre(dossier({ tache: tache() }))
    expect(container.querySelector('.rig-vged__arbre .rig-tache, .rig-vged__arbre [class^="rig-tache"]')).toBeNull()
    expect(container.querySelectorAll('.rig-tache')).toHaveLength(1)
    const liste = container.querySelector('.rig-vged__entete .rig-vged__defauts-liste')!
    expect([...liste.children].map((e) => e.className)).toEqual(['rig-tache', 'rig-reste', 'rig-vged__defauts-bilan'])
    const section = liste.querySelector('.rig-tache')!
    expect([...section.children].map((e) => e.className))
      .toEqual(['rig-suivi__titre', 'rig-tache__bandeau', 'rig-tache__effets', 'rig-tache__effets'])
    expect(section.querySelector('.rig-suivi__titre')!.textContent).toBe('Tâche ouverte')
  })

  it('une tache ouverte deroule la liste, et son code est rappele dans la pastille', () => {
    const { container } = rendre(dossier({ tache: tache() }))
    const details = container.querySelector('.rig-vged__defauts details') as HTMLDetailsElement
    expect(details.open).toBe(true)
    expect(details.querySelector('summary .rig-vged__defauts-tache')!.textContent).toBe(tache().code)
  })

  it('sans défaut ni travail en cours, une tache ouverte garde la pastille, nommée « Tâche »', () => {
    const { container } = rendre(dossier({ bandeau: null, tache: tache() }))
    const pastille = container.querySelector('.rig-vged__defauts-pastille')!
    expect(pastille.className).toBe('rig-vged__defauts-pastille rig-vged__defauts-pastille--encours')
    expect(pastille.textContent).toBe('Tâche' + tache().code)
    expect(container.querySelector('.rig-vged__defauts-liste > .rig-tache')).not.toBeNull()
  })

  it('les checklists de la tache : la preuve coche, l\'effet sans preuve se coche a la main', () => {
    const { container, gestes } = rendre(dossier({ tache: tache() }))
    const [saisir, entraine] = container.querySelectorAll('.rig-vged__defauts-liste .rig-tache__effets')
    expect(morceaux(saisir!.querySelector('.rig-tache__effets-compte')!)).toEqual(['1', '\n / ', '1', ' renseignés\n'])
    const [bodacc, inpi] = entraine!.querySelectorAll('.rig-tache__effet')
    expect(bodacc!.className).toBe('rig-tache__effet  rig-tache__effet--prouve ')
    expect((bodacc!.querySelector('input') as HTMLInputElement).disabled).toBe(true)
    expect(morceaux(bodacc!)).toEqual(['<input>', ' ', '<button>', ' ', '<span>', '<span>'])
    fireEvent.click(inpi!.querySelector('input')!)
    fireEvent.click(inpi!.querySelector('.rig-tache__effet-libelle')!)
    expect(gestes()).toEqual([['basculerEffet', 1], ['viserEffet', 1]])
  })
})

// L'HABIT DES REFERENCES (19/12/2026, plan-206476cf, lot 2) : le dossier ouvert suit Commandes web et l'accueil -- la peinture du
// theme derriere tout l'ecran, chaque zone en PANNEAU pose dessus. La portee .rig-panneau (wwwroot/rig-panneaux.css, chargee la
// derniere) peint chaque panneau de la matiere choisie dans les reglages (selon le theme, Clair, Sombre, Verre) ; une regle de
// rig-accueil.css plus precise qu'une classe seule qui poserait un fond ou une ombre passerait devant elle, et ce panneau ne
// suivrait plus le reglage. Les regles sont lues dans la feuille et jouees sur le vrai DOM.
describe('Visionneuse : la peinture du thème derrière, chaque zone en panneau', () => {
  // Toutes les regles, un selecteur a la fois ; celles des @media aussi (le test en est plus strict).
  const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css'))
  /** Les regles qui s'appliquent AU REPOS (ni survol ni focus) a l'element lui-meme (pas a ses pseudo-elements). */
  const appliquees = (e: Element, liste = regles) => auRepos(e, liste)
  const PEINT = /(?:^|[;\s])(background(?:-color|-image)?|box-shadow|backdrop-filter):/
  /** Repeint le panneau a la place de la portee : un fond, un flou, une ombre -- sauf l'ombre qui PROLONGE la sienne (elle commence
   *  par var(--rig-panneau-ombre) et suit donc le reglage : l'ombre a halo des ecrans de reference, plus bas). */
  const repeint = (declarations: string) => declarations.split(';').some((d) => {
    const propriete = d.slice(0, d.indexOf(':')).trim(), valeur = d.slice(d.indexOf(':') + 1).trim()
    return /^(background(-color|-image)?|box-shadow|backdrop-filter)$/.test(propriete)
      && !(propriete === 'box-shadow' && valeur.startsWith('var(--rig-panneau-ombre)'))
  })
  /** Les regles plus precises qu'une classe seule qui repeindraient le panneau : elles passeraient devant .rig-panneau. */
  const devant = (p: Element, liste = regles) =>
    appliquees(p, liste).filter((r) => repeint(r.declarations) && !/^\.[\w-]+$/.test(r.selecteur)).map((r) => r.selecteur)

  it('l\'entête, l\'arbre, le document, les données, le fil, l\'historique et la barre des éditions sont des panneaux ; replies, les deux rails aussi', () => {
    const { container } = rendre()
    const nom = (e: Element) => e.className.replace(' rig-panneau', '')
    expect([...container.querySelectorAll('.rig-panneau')].map(nom)).toEqual([
      'rig-vged__entete', 'rig-vged__arbre', 'rig-vged__guide rig-vged__apercu', 'rig-vged__milieu', 'rig-fil', 'rig-chrono', 'rig-editions__barre',
    ])
    cleanup()
    const replies = rendre(dossier({ arbreReplie: true, suiviReplie: true })).container
    expect([...replies.querySelectorAll('.rig-vged__rail-arbre > .rig-panneau, .rig-vged__suivi--replie > .rig-panneau')].map((e) => e.getAttribute('aria-label')))
      .toEqual(['Rouvrir l\'arbre du dossier', 'Rouvrir le fil et l\'historique'])
  })

  it('le menu ouvert sur les colonnes emprunte ses couleurs à l’entête, sans second panneau', () => {
    const { container } = rendre(dossier({ actions: actionsRcs() }))
    const entete = container.querySelector('.rig-vged__entete.rig-panneau')!
    const verbe = entete.querySelector('details.rig-ruban__autres')!
    fireEvent.click(verbe.querySelector('summary')!)
    const menu = verbe.querySelector('details[open] > [role="menu"]')!
    expect(menu.closest('.rig-panneau')).toBe(entete)
    expect(horsDuPanneau(menu, [...regles, ...lireRegles(lireDepot('wwwroot/rig-ruban.css'))], jetonsDuPanneauCss())).toEqual([])
  })

  it('l’aide clavier ouverte au-dessus du dossier suit les couleurs des dialogues, touches comprises', () => {
    const { getByRole } = render(<Visionneuse dossier={dossier({ actions: actionsRcs() })} pagination={0}
      defilement={null} defilementJoue={{ current: 0 }} plan={vi.fn()} clavier />)
    fireEvent.keyDown(document.body, { key: '?' })
    const aide = getByRole('dialog', { name: 'Raccourcis clavier' })
    expect(aide.querySelector('kbd')).toBeTruthy()
    expect(devant(aide)).toEqual([])
    expect(appliquees(aide).some(r => r.declarations.includes('--rig-panneau-fond:'))).toBe(true)
    expect(horsDuPanneau(aide, regles, jetonsDuPanneauCss())).toEqual([])
    expect(aide.parentElement!.closest('.rig-panneau')).toBeNull()
    expect(aide.querySelector('.rig-panneau')).toBeNull()
  })

  it('seule une règle d\'une classe seule (même poids que .rig-panneau, chargée avant) peut poser le fond ou l\'ombre d\'un panneau', () => {
    for (const d of [dossier(), dossier({ arbreReplie: true, suiviReplie: true })]) {
      const { container } = rendre(d)
      const panneaux = [...container.querySelectorAll('.rig-panneau')]
      expect(panneaux.length).toBeGreaterThan(3)
      for (const p of panneaux) expect(devant(p), p.className).toEqual([])
      cleanup()
    }
    // Jumeau : la carte d'avant (le fond de la surface, sur deux classes) remise dans la feuille serait vue, et la carte d'une
    // classe seule, elle, laissee a la portee.
    const { container } = rendre()
    const historique = container.querySelector('.rig-chrono')!
    const avant = [...regles, { selecteur: '.rig-vged__suivi .rig-chrono', declarations: 'background: var(--rig-surface);' },
      { selecteur: '.rig-chrono', declarations: 'background: var(--rig-surface);' }]
    expect(devant(historique, avant)).toEqual(['.rig-vged__suivi .rig-chrono'])
    // Jumeau de l'ombre : celle qui REMPLACE l'ombre de la portee est vue ; celle qui la prolonge (le halo) lui est laissee.
    const ombres = [...regles, { selecteur: '.rig-vged__suivi .rig-chrono', declarations: 'box-shadow: 0 0 26px -6px var(--rig-accent);' },
      { selecteur: '.rig-vged .rig-chrono', declarations: 'box-shadow: var(--rig-panneau-ombre), 0 0 4px var(--rig-accent);' }]
    expect(devant(historique, ombres)).toEqual(['.rig-vged__suivi .rig-chrono'])
  })

  it('chaque panneau du dossier porte l\'ombre a halo de Commandes web : la même règle, le halo recalcule dans le panneau', () => {
    // Une seule regle pour les deux ecrans de reference : lue un selecteur a la fois, elle donne deux entrees aux memes declarations.
    const ombre = (selecteur: string) => regles.filter((r) => r.selecteur === selecteur && r.declarations.includes('box-shadow'))
    const dossierHalo = ombre('.rig-vged .rig-panneau'), commandes = ombre('.rig-tcw .rig-panneau')
    expect(dossierHalo).toHaveLength(1)
    expect(dossierHalo[0]!.declarations).toBe(commandes[0]!.declarations)
    expect(dossierHalo[0]!.declarations).toMatch(/box-shadow:\s*var\(--rig-panneau-ombre\), 0 0 26px -6px var\(--rig-panneau-halo\)/)
    // Le halo est declare SUR chaque panneau : en Clair ou Sombre, il y suit l'accent et la surface que la portee re-declare.
    const halo = regles.filter((r) => /--rig-panneau-halo\s*:/.test(r.declarations)).map((r) => r.selecteur)
    expect(halo).toEqual(expect.arrayContaining(['.rig-tcw .rig-panneau', '.rig-vged .rig-panneau']))
    // Joue sur le vrai DOM, zones ouvertes puis repliees : chaque panneau du dossier recoit l'ombre a halo.
    for (const d of [dossier(), dossier({ arbreReplie: true, suiviReplie: true })]) {
      const { container } = rendre(d)
      const panneaux = [...container.querySelectorAll('.rig-panneau')]
      expect(panneaux.length).toBeGreaterThan(3)
      for (const p of panneaux) expect(appliquees(p, dossierHalo), p.className).toHaveLength(1)
      cleanup()
    }
  })

  it('la peinture du thème est celle de Commandes web, et rien ne la couvre entre les panneaux : ni la vue, ni le corps, ni la colonne de suivi, ni le pied', () => {
    const peinture = regles.find((r) => r.selecteur === '.rig-vged::before')!
    expect(peinture.declarations).toContain('background: var(--rig-peinture)')
    expect(regles.find((r) => r.selecteur === '.rig-tcw::before')!.declarations).toBe(peinture.declarations)
    expect(regles.find((r) => r.selecteur === '.rig-vged::after')!.declarations).toBe(regles.find((r) => r.selecteur === '.rig-tcw::after')!.declarations)
    const { container } = rendre()
    for (const zone of ['.rig-vged__corps', '.rig-vged__suivi', '.rig-vged > .rig-vged__editions']) {
      const e = container.querySelector(zone)!
      expect(appliquees(e).filter((r) => PEINT.test(r.declarations)).map((r) => r.selecteur), zone).toEqual([])
    }
    // Jumeau : la vue garde le fond du theme SOUS la peinture (un theme sans peinture n'est pas transparent).
    expect(appliquees(container.querySelector('.rig-vged')!).some((r) => r.declarations.includes('background: var(--rig-fond)'))).toBe(true)
  })

  it('l\'entête ne garde aucune couleur de l\'ancienne proue sombre : ses textes sont ceux du panneau', () => {
    const { container } = rendre(dossier({ actions: actionsRcs() }))
    const entete = container.querySelector('.rig-vged__entete')!
    expect(entete.querySelector('.rig-ruban__bouton')).not.toBeNull()
    expect(entete.querySelector('.rig-vged__defauts-pastille')).not.toBeNull()
    // Les regles qui portent une couleur de la proue (le rail de la charte, l'or clair), puis celles qui touchent l'entete.
    const sombres = regles.filter((r) => /--rig-rail|--rig-or-clair/.test(r.declarations))
    expect(sombres.length).toBeGreaterThan(0)
    const proue = [entete, ...entete.querySelectorAll('*')].flatMap((e) => appliquees(e, sombres)).map((r) => r.selecteur)
    expect([...new Set(proue)]).toEqual([])
    // Jumeau : la regle lue est bien celle qui colore le numero, dans l'accent du panneau.
    expect(appliquees(entete.querySelector('.rig-vged__numero')!).map((r) => r.declarations).join(';')).toContain('color: var(--rig-accent)')
  })

  it('la pastille laiton « N valides » de l\'entête se lit dans chaque thème, dans les quatre matières (4,5:1)', () => {
    const compteur = regles.find((r) => r.selecteur === '.rig-sceau-compteur')!.declarations
    expect(compteur).toContain('color: color-mix(in srgb, var(--rig-or) 45%, var(--rig-texte))')
    expect(compteur).toContain('color-mix(in srgb, var(--rig-or) 22%, transparent)')
    const charte = lireDepot('wwwroot/rig-charte.css')
    const jeton = (theme: string, nom: string) =>
      [...charte.matchAll(new RegExp(`\\[data-rig-theme="${theme}"\\] \\{([^}]*)\\}`, 'g'))]
        .map((m) => new RegExp(`--rig-${nom}:\\s*(#[0-9A-Fa-f]{6})\\s*;`).exec(m[1]!)?.[1]).find(Boolean)!
    const illisibles = Object.keys(PALETTES).flatMap((theme) => {
      const or = jeton(theme, 'or')
      const panneaux: [string, string, string][] = [
        ['verre', jeton(theme, 'surface'), jeton(theme, 'texte')],
        ...PLEINES.map((m): [string, string, string] => { const j = jetonsDuPanneau(PALETTES[theme]!, m); return [m, j.surface!, j.texte!] }),
      ]
      return panneaux.flatMap(([matiere, surface, texte]) => {
        // L'encre : l'or a 45 % dans le texte ; le fond : l'or a 22 % (le plus fort du degrade) sur la surface du panneau.
        const encre = meler(texte, or, .45), fond = meler(surface, or, .22), rapport = contraste(encre, fond)
        return rapport < 4.5 ? [`${theme} ${matiere} : ${encre} sur ${fond} = ${rapport.toFixed(2)}`] : []
      })
    })
    expect(illisibles).toEqual([])
    expect(Object.keys(PALETTES).length).toBeGreaterThan(20)
  })
})

// LA PASSE D'ENSEMBLE (19/12/2026, plan-206476cf, lot 5) : le dossier pose a cote de Commandes web, dans deux themes et les quatre
// matieres des panneaux (captures du bureau cache). Ce qui en a ete corrige reste tenu ici.
describe('Visionneuse : a cote de Commandes web, passe d\'ensemble', () => {
  const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css'))

  it('l\'arbre, le fil et l\'historique portent le titre de la liste de Commandes web : l\'accent a la taille commune, le nombre dans une pilule', () => {
    const { container } = rendre()
    const liste = regles.find((r) => r.selecteur === '.rig-tcw__liste-titre')!.declarations
    expect(liste).toMatch(/color: var\(--rig-accent\).*font-weight: 600; font-size: var\(--rig-lettre\)/)
    const titres = ['.rig-vged__arbre .rig-arbre__entete > .rig-arbre__libelle', '.rig-fil__entete > .rig-suivi__titre', '.rig-chrono__titre']
    for (const s of titres) {
      const titre = container.querySelector(s)!
      const siennes = auRepos(titre, regles).filter((r) => r.declarations.includes('font: 600 var(--rig-lettre)/1.3 var(--rig-font)'))
      expect(siennes.map((r) => r.selecteur), s).toEqual([s])
      expect(siennes[0]!.declarations).toContain('color: var(--rig-accent)')
      // Plus precise que le surtitre mono d'une classe seule (.rig-suivi__titre) : elle passe devant lui.
      expect(s.split(/[ >]+/).length, s).toBeGreaterThanOrEqual(titre.matches('.rig-suivi__titre') ? 2 : 1)
      const nombre = titre.querySelector('b')!
      expect(auRepos(nombre, regles).some((r) => r.declarations.includes('border-radius: 999px')
        && r.declarations.includes('background: color-mix(in srgb, var(--rig-texte) 9%, transparent)')), s).toBe(true)
    }
    // Jumeau : le surtitre mono reste celui des sections de la liste deroulee (« Tache ouverte »).
    cleanup()
    const deroulee = rendre(dossier({ tache: tache() })).container.querySelector('.rig-vged__defauts-liste .rig-suivi__titre')!
    expect(auRepos(deroulee, regles).some((r) => r.declarations.includes('var(--rig-font-mono)'))).toBe(true)
    expect(auRepos(deroulee, regles).some((r) => r.declarations.includes('font: 600 var(--rig-lettre)/1.3 var(--rig-font)'))).toBe(false)
  })

  it('deroulee, la liste de la pastille s\'arrete a 12 px du bas de la fenêtre, mesurée a l\'ouverture et quand la fenêtre change ; fermée, rien ne bouge', () => {
    const { container } = rendre(dossier({ tache: tache() }))
    const details = container.querySelector('.rig-vged__defauts details') as HTMLDetailsElement
    const liste = details.querySelector('.rig-vged__defauts-liste') as HTMLElement
    vi.spyOn(liste, 'getBoundingClientRect').mockReturnValue({ top: 170 } as DOMRect)
    const avant = window.innerHeight
    const fenetre = (h: number) => Object.defineProperty(window, 'innerHeight', { value: h, configurable: true })
    try {
      fenetre(900)
      details.open = false
      liste.style.maxHeight = ''
      bornerListe(details)
      expect(liste.style.maxHeight).toBe('')
      details.open = true
      fireEvent(details, new Event('toggle'))
      expect(liste.style.maxHeight).toBe('718px')
      fenetre(1000)
      fireEvent(window, new Event('resize'))
      expect(liste.style.maxHeight).toBe('818px')
      // Une fenetre basse garde une liste lisible : 160 px au moins (elle defile).
      fenetre(250)
      fireEvent(window, new Event('resize'))
      expect(liste.style.maxHeight).toBe('160px')
    } finally { fenetre(avant) }
  })

  it('dans la liste étroite, « Afficher tout le dossier (…) » passe a la ligne au lieu de sortir par son bord', () => {
    const { container } = rendre(dossier({ tache: tache() }))
    const bouton = container.querySelector('.rig-vged__defauts-liste .rig-tache__tout')!
    expect(auRepos(bouton, regles).some((r) => r.selecteur === '.rig-vged__defauts-liste .rig-tache__tout'
      && r.declarations.includes('white-space: normal'))).toBe(true)
  })
})

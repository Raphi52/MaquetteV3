import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcritureCourrier, EnvoiMail, Impression, MenuNoeud, Nouveau } from './Modales'
import { morceaux } from '../test/morceaux'
import { auRepos, horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../test/feuille'
import type { GestePlan } from './types'

afterEach(cleanup)

function geste() {
  const plan = vi.fn<GestePlan>()
  return { plan, gestes: () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur ?? null]) }
}

describe('Modales du plan de travail', () => {
  it('Imprimer : libellé en morceaux, trois listes, exemplaires, recto-verso ; le voile ferme, le cadre non', () => {
    const { plan, gestes } = geste()
    const { container } = render(<Impression plan={plan} vue={{
      libelle: 'Kbis a jour', imprimantes: ['FILE1', 'FILE2'], files: ['Aucune'], papiers: ['NORMAL'],
      imprimante: 'FILE1', file: 'Aucune', papier: 'NORMAL', exemplaires: 1, rectoVerso: false,
    }} />)
    const cadre = container.querySelector('.rig-impression')!
    expect(morceaux(cadre.querySelector('.rig-kicker')!)).toEqual(['<img>', 'Imprimer « ', 'Kbis a jour', ' »'])
    // Deux blocs teintes, leurs champs dans l'ordre d'avant.
    expect(morceaux(cadre)).toEqual(['<div>', ' ', '<section>', ' ', '<section>', ' ', '<div>'])
    expect([...cadre.querySelectorAll('.rig-bloc')].map((b) => [b.getAttribute('aria-label'), morceaux(b.querySelector('.rig-bloc__corps')!)])).toEqual([
      ['Où imprimer', ['<label>', ' ', '<label>']], ['Comment', ['<label>', ' ', '<label>', ' ', '<button>']],
    ])
    expect(morceaux(cadre.querySelector('label')!)).toEqual(['<span>', ' ', '<select>'])
    expect(cadre.querySelector('.rig-bascule')!.className).toBe('rig-bascule ')
    fireEvent.change(cadre.querySelector('select')!, { target: { value: 'FILE2' } })
    const nombre = cadre.querySelector('input[type="number"]') as HTMLInputElement
    expect(nombre.value).toBe('1')
    expect(nombre.getAttribute('min')).toBe('1')
    fireEvent.change(nombre, { target: { value: '3' } })
    fireEvent.click(cadre.querySelector('.rig-bascule')!)
    fireEvent.click(cadre)
    fireEvent.click(container.querySelector('.rig-voile')!)
    expect(gestes()).toEqual([['imprimante', 'FILE2'], ['exemplaires', '3'], ['rectoVerso', null], ['fermerImpression', null]])
  })

  it('Envoyer par mail : destinataire en direct, message type, Envoyer éteint sans destinataire', () => {
    const { plan, gestes } = geste()
    const { container } = render(<EnvoiMail plan={plan} vue={{
      libelle: 'Kbis a jour', destinataires: ['a@exemple.fr'], messages: ['Transmission de pièce', 'Convocation'],
      message: 0, corps: 'Madame, Monsieur', destinataire: '', peutEnvoyer: false,
    }} />)
    const cadre = container.querySelector('.rig-impression')!
    expect(morceaux(cadre.querySelector('.rig-kicker')!)).toEqual(['<img>', 'Envoyer par mail « ', 'Kbis a jour', ' »'])
    const champ = cadre.querySelector('input[type="email"]') as HTMLInputElement
    expect(champ.getAttribute('list')).toBe('rig-mail-destinataires')
    expect(morceaux(champ.parentElement!)).toEqual(['<span>', ' ', '<input>', ' ', '<datalist>'])
    const envoyer = [...cadre.querySelectorAll('button')].find((b) => b.textContent === 'Envoyer') as HTMLButtonElement
    expect(envoyer.disabled).toBe(true)
    fireEvent.input(champ, { target: { value: 'g' } })
    fireEvent.change(cadre.querySelector('select')!, { target: { value: '1' } })
    expect(gestes()).toEqual([['destinataire', 'g'], ['message', '1']])
  })

  // Plan-faba250a, lot 8 : une saisie revenue le dit, et « Repartir à vide » la remet a neuf (le contenu est tenu par le C#).
  it('Écrire et Envoyer par mail : une saisie revenue le dit et propose de repartir à vide ; sinon rien de plus', () => {
    const { plan, gestes } = geste()
    const mail = { libelle: 'Kbis', destinataires: [], messages: ['Transmission'], message: 0, corps: '', destinataire: 'a@exemple.fr', peutEnvoyer: true, reprise: null }
    const courrier = { numero: 1, libelle: 'Courrier', dossier: 'ZEIT', libre: false, destinataire: '', adresse: '', texte: '', canal: 'courrier',
                       courriel: '', modeleCourriel: '', modelesCourriel: [], reprise: null }
    const { container, rerender } = render(<><EnvoiMail plan={plan} vue={mail} /><EcritureCourrier plan={plan} vue={courrier} /></>)
    expect(container.querySelector('[role=status]')).toBeNull()
    const texte = 'Votre saisie du 22/12 à 14 h 05 est revenue.'
    rerender(<><EnvoiMail plan={plan} vue={{ ...mail, reprise: texte }} /><EcritureCourrier plan={plan} vue={{ ...courrier, reprise: texte }} /></>)
    expect([...container.querySelectorAll('[role=status]')].map((e) => e.textContent)).toEqual([texte + 'Repartir à vide', texte + 'Repartir à vide'])
    for (const b of container.querySelectorAll('[role=status] button')) fireEvent.click(b)
    expect(gestes()).toEqual([['mailRepartir', null], ['courrierRepartir', null]])
  })

  // Lot 39 du plan-9ec7f16d : le courrier vide ne demande que ses cases, cochees au depart comme dans RIG v2.
  it('Écrire un courrier vide : quatre cases, ni destinataire ni canal ; une case décochée part au C#', () => {
    const { plan, gestes } = geste()
    const { container } = render(<EcritureCourrier plan={plan} vue={{
      numero: 1, libelle: 'Courrier vide', dossier: '2026B00914 GRILLE CONSEIL', libre: false, destinataire: '', adresse: '', texte: '', canal: 'courrier', courriel: '', modeleCourriel: '', modelesCourriel: [],
      elements: [{ code: 'villeDate', libelle: 'Ville, le Date', coche: true }, { code: 'sceau', libelle: 'Sceau', coche: false }], sansDestinataire: true,
    }} />)
    const cases = [...container.querySelectorAll<HTMLInputElement>('input')]
    expect(cases.map((c) => [c.type, c.checked, c.parentElement!.textContent!.trim()])).toEqual([['checkbox', true, 'Ville, le Date'], ['checkbox', false, 'Sceau']])
    expect(container.querySelector('textarea')).toBeNull()
    // Lot 24 du plan-30d57fd7 : il part aussi en recommande de La Poste ; ni courriel ni envoi par Amitel (RIG v2 : une edition du lot 1).
    expect([...container.querySelectorAll('option')].map((o) => o.value)).toEqual(['courrier', 'lrar', 'lr'])
    fireEvent.click(cases[0]!)
    fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Écrire')!)
    expect(gestes()).toEqual([['courrierElement', 'villeDate'], ['courrierEcrire', null]])
  })

  // Lot 24 du plan-30d57fd7 (PROC_COURRIER du 2026.6.6) : plusieurs courriers a la fois, et l'envoi recommande.
  it('Écrire : un autre courrier se coche ; l’envoi par Amitel n’est proposé que si le greffe l’a', () => {
    const { plan, gestes } = geste()
    const vue = { numero: 1, libelle: 'Courrier divers', dossier: '2026B00914 ZEIT', libre: false, destinataire: 'ZEIT', adresse: '38000 GRENOBLE', texte: '', canal: 'courrier', courriel: '',
                  modeleCourriel: '', modelesCourriel: [], aussi: [{ code: 'NEUF', libelle: 'Relance', coche: false }], envoiAmitel: false }
    const { container, rerender } = render(<EcritureCourrier plan={plan} vue={vue} />)
    const canaux = () => [...container.querySelectorAll('option')].map((o) => o.value)
    expect(canaux()).toEqual(['courrier', 'courriel', 'lrar', 'lr'])
    rerender(<EcritureCourrier plan={plan} vue={{ ...vue, envoiAmitel: true }} />)
    expect(canaux()).toEqual(['courrier', 'courriel', 'lrar', 'lr', 'lrar-amitel'])
    fireEvent.click(container.querySelector('input[type=checkbox]')!)
    fireEvent.change(container.querySelector('select')!, { target: { value: 'lrar' } })
    expect(gestes()).toEqual([['courrierAussi', 'NEUF'], ['courrierCanal', 'lrar']])
  })

  // Lot 24 du plan-78e3a1ea (TRA-013) : la fenetre « Écrire » d'un courrier de la barre, avant de l'ecrire -- destinataire, adresse, canal ;
  // le courriel ne montre son adresse et son modele que choisi ; « Écrire » part au C#, le voile ferme.
  it('Écrire un courrier : destinataire et adresse de la page, canal courrier puis courriel (adresse, modèle), Écrire', () => {
    const { plan, gestes } = geste()
    const vue = {
      numero: 1, libelle: 'Courrier Divers RCS', dossier: '2026B00914 GRILLE CONSEIL', libre: false, destinataire: 'GRILLE CONSEIL',
      adresse: '25 Avenue Félix Viallet\n38000 GRENOBLE', texte: '', canal: 'courrier', courriel: '', modeleCourriel: '',
      modelesCourriel: [{ type: 'COURRIER_RCS', libelle: 'Courrier du registre' }, { type: 'DOC_SEUL', libelle: '' }],
    }
    const { container, rerender } = render(<EcritureCourrier plan={plan} vue={vue} />)
    const cadre = container.querySelector('.rig-impression')!
    expect(morceaux(cadre.querySelector('.rig-kicker')!)).toEqual(['<img>', 'Écrire « ', 'Courrier Divers RCS', ' »'])
    expect((cadre.querySelector('input') as HTMLInputElement).value).toBe('GRILLE CONSEIL')
    expect((cadre.querySelector('textarea') as HTMLTextAreaElement).value).toBe('25 Avenue Félix Viallet\n38000 GRENOBLE')
    expect(cadre.querySelector('input[type="email"]')).toBeNull()
    fireEvent.change(cadre.querySelector('select')!, { target: { value: 'courriel' } })
    rerender(<EcritureCourrier plan={plan} vue={{ ...vue, canal: 'courriel' }} />)
    const courriel = cadre.querySelector('input[type="email"]') as HTMLInputElement
    const modeles = cadre.querySelectorAll('select')[1] as HTMLSelectElement
    expect([...modeles.options].map((o) => o.textContent)).toEqual(['Choisir un modèle…', 'COURRIER_RCS — Courrier du registre', 'DOC_SEUL'])
    fireEvent.input(courriel, { target: { value: 'greffe@exemple.invalid' } })
    fireEvent.change(modeles, { target: { value: 'COURRIER_RCS' } })
    fireEvent.click([...cadre.querySelectorAll('button')].find((b) => b.textContent === 'Écrire')!)
    fireEvent.click(cadre)
    fireEvent.click(container.querySelector('.rig-voile')!)
    expect(gestes()).toEqual([['courrierCanal', 'courriel'], ['courrierCourriel', 'greffe@exemple.invalid'], ['courrierModeleCourriel', 'COURRIER_RCS'],
                              ['courrierEcrire', null], ['fermerCourrier', null]])
  })

  it('Écrire un courrier libre : son texte se saisit ; sans courrier libre, pas de zone de texte', () => {
    const { plan, gestes } = geste()
    const vue = {
      numero: 2, libelle: 'Courrier libre', dossier: '2025R09001', libre: true, destinataire: '', adresse: '', texte: '', canal: 'courrier',
      courriel: '', modeleCourriel: '', modelesCourriel: [],
    }
    const { container } = render(<EcritureCourrier plan={plan} vue={vue} />)
    const zones = container.querySelectorAll('textarea')
    expect(zones).toHaveLength(2)
    fireEvent.change(zones[1]!, { target: { value: 'Ligne une' } })
    fireEvent.input(container.querySelector('input')!, { target: { value: 'Maître X' } })
    expect(gestes()).toEqual([['courrierTexte', 'Ligne une'], ['courrierDestinataire', 'Maître X']])
  })

  it('Nouvel élément : la cible, une tuile par nature avec son icône, Annuler', () => {
    const { plan, gestes } = geste()
    const { container } = render(<Nouveau plan={plan} vue={{
      cible: 'Dossier RCS', natures: [{ code: 'dossier', titre: 'Nouveau dossier', extension: '' }, { code: 'pdf', titre: 'Document PDF', extension: 'PDF' }],
    }} />)
    expect(morceaux(container.querySelector('.rig-kicker')!)).toEqual(['<img>', 'Nouvel élément dans « ', 'Dossier RCS', ' »'])
    const [dossierN, pdf] = container.querySelectorAll('.rig-tuile-nature')
    expect(morceaux(dossierN!)).toEqual(['<svg>', ' ', '<span>'])
    expect(morceaux(pdf!)).toEqual(['<svg>', ' ', '<span>', '<span>'])
    expect(pdf!.querySelector('svg')!.getAttribute('class')).toMatch(/^rig-nature__icone rig-vue /)
    fireEvent.click(pdf!)
    fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Annuler')!)
    expect(gestes()).toEqual([['ajouterElement', 'pdf'], ['fermerNouveau', null]])
  })

  // Les vues du menu, comme Pont/PlanTravail.cs (VueMenuNoeud) les rend.
  const dossier = { titre: 'Dépôt n A2024/038654', x: 300, y: 400.5, estPiece: false, pieces: 2, copie: 'A2024/038654', copieNumero: true }
  const piece = { titre: 'Kbis a jour', x: 1, y: 1, estPiece: true, pieces: 0, copie: 'Kbis a jour', copieNumero: false }
  const items = (c: Element) => [...c.querySelectorAll('.rig-ctx button')].map((b) => b.textContent)

  it('Menu du clic droit : pose sous le pointeur ; un dossier s\'imprime et s\'envoie ENTIER, ses pièces annoncees', () => {
    const { plan, gestes } = geste()
    const { container } = render(<MenuNoeud plan={plan} vue={dossier} />)
    const menu = container.querySelector('.rig-ctx') as HTMLElement
    expect(menu.style.left).toBe('300px')
    expect(menu.style.top).toBe('400.5px')
    expect(morceaux(menu)).toEqual(['<div>', ' ', '<button>', '<button>', '<button>', '<div>', ' ', '<button>', '<button>', ' ', '<button>', ' ', '<button>', '<button>', ' ', '<div>', ' ', '<button>'])
    expect(items(menu)).toEqual(['Imprimer (2 pièces)', 'Envoyer par mail (2 pièces)', 'Copier le n° A2024/038654',
      'Renommer', 'Nouvel élément ici…', 'Tout déplier', 'Tout replier', 'Dupliquer', 'Supprimer'])
    fireEvent.click(menu.querySelectorAll('button')[0]!)
    fireEvent.click(menu.querySelectorAll('button')[1]!)
    expect(gestes()).toEqual([['menuImprimer', null], ['menuEnvoyer', null]])
  })

  it('une pièce s\'ouvre dans une fenêtre, s\'imprime, s\'envoie, se copie par son libellé ; pas d\'opération de dossier', () => {
    const { plan, gestes } = geste()
    const { container } = render(<MenuNoeud plan={plan} vue={piece} />)
    expect(items(container)).toEqual(['Ouvrir dans une fenêtre', 'Imprimer', 'Envoyer par mail', 'Copier le libellé', 'Renommer', 'Dupliquer', 'Supprimer'])
    fireEvent.click(container.querySelectorAll('.rig-ctx button')[0]!)
    fireEvent.contextMenu(container.querySelector('.rig-voile')!)
    fireEvent.click(container.querySelector('.rig-ctx__item--danger')!)
    expect(gestes()).toEqual([['menuFenetre', null], ['fermerMenu', null], ['menuSupprimer', null]])
  })

  it('une pièce du greffe : les gestes qu\'elle n\'a pas sont grisés, leur raison dans l\'info-bulle', () => {
    const { plan, gestes } = geste()
    const { container } = render(<MenuNoeud plan={plan} vue={{ ...piece, refus: { imprimer: 'Pas encore branchée', detacher: null, sauvegarder: null, envoiMail: 'Pas encore branché' } }} />)
    const [fenetre, imprimer, envoyer] = container.querySelectorAll<HTMLButtonElement>('.rig-ctx button')
    expect([fenetre!.disabled, imprimer!.disabled, envoyer!.disabled]).toEqual([false, true, true])
    expect(imprimer!.title).toBe('Pas encore branchée')
    fireEvent.click(imprimer!)
    fireEvent.click(fenetre!)
    expect(gestes()).toEqual([['menuFenetre', null]])
  })

  it('ouvert pres du bord (carte du bas), le menu remonte et recule pour rester entier dans la fenêtre', () => {
    // jsdom ne mesure rien : le menu fait ici 180 x 300 px, la fenetre 1024 x 768.
    const mesure = vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect')
      .mockReturnValue({ width: 180, height: 300, x: 0, y: 0, top: 0, left: 0, right: 180, bottom: 300, toJSON: () => ({}) })
    const { plan } = geste()
    const { container } = render(<MenuNoeud plan={plan} vue={{ ...dossier, x: 1000, y: 700 }} />)
    const menu = container.querySelector('.rig-ctx') as HTMLElement
    expect([menu.style.left, menu.style.top]).toEqual([`${window.innerWidth - 180 - 8}px`, `${window.innerHeight - 300 - 8}px`])
    mesure.mockRestore()
  })

  it('une fiche ou un dossier vide : rien à imprimer ni à envoyer ; un dossier d\'une pièce le dit au singulier', () => {
    const { plan } = geste()
    const { container, rerender } = render(<MenuNoeud plan={plan} vue={{ ...dossier, titre: 'Informations des dépôts', pieces: 0, copie: 'Informations des dépôts', copieNumero: false }} />)
    expect(items(container)).toEqual(['Copier le libellé', 'Renommer', 'Nouvel élément ici…', 'Tout déplier', 'Tout replier', 'Dupliquer', 'Supprimer'])
    rerender(<MenuNoeud plan={plan} vue={{ ...dossier, titre: 'Dépôt n 2024/0141', pieces: 1, copie: '2024/0141' }} />)
    expect(items(container).slice(0, 3)).toEqual(['Imprimer (1 pièce)', 'Envoyer par mail (1 pièce)', 'Copier le n° 2024/0141'])
  })

  it('Copier : le n° du dossier part au presse-papiers et le menu se ferme ; un presse-papiers refuse se dit', async () => {
    const ecrire = vi.fn<(t: string) => Promise<void>>().mockResolvedValueOnce(undefined).mockRejectedValueOnce(new Error('refuse'))
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: ecrire }, configurable: true })
    const { plan, gestes } = geste()
    const { container } = render(<MenuNoeud plan={plan} vue={dossier} />)
    const copier = () => [...container.querySelectorAll('.rig-ctx button')].find((b) => b.textContent!.startsWith('Cop'))!
    fireEvent.click(copier())
    await waitFor(() => expect(gestes()).toEqual([['fermerMenu', null]]))
    expect(ecrire).toHaveBeenCalledWith('A2024/038654')
    fireEvent.click(copier())
    await waitFor(() => expect(copier().textContent).toBe('Copie impossible'))
    expect(gestes()).toEqual([['fermerMenu', null]])
  })
})

// L'HABIT DES REFERENCES (19/12/2026, plan-206476cf, lot 4) : les fenetres ouvertes depuis le dossier (imprimer, envoyer par mail,
// « Nouveau ») et le menu du clic droit sont des PANNEAUX, comme ceux de Commandes web et du dossier : la portee .rig-panneau les
// peint de la matiere choisie dans les reglages de l'accueil et, en Clair et en Sombre, re-declare dedans les jetons de la charte.
// Une couleur ecrite en dur, la couleur de la page en fond ou un jeton qu'elle ne re-declare pas ne suivraient pas. Les regles de
// rig-accueil.css sont lues et jouees sur le vrai DOM.
describe('Modales du plan de travail : des panneaux, dans les jetons du panneau', () => {
  const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css'))
  const permis = jetonsDuPanneauCss()
  // L'interrupteur commun (Recto-verso ; rig-accueil.css, « L'interrupteur lui-meme ») garde le degrade vif de son theme et son
  // palet blanc dans chaque matiere : ce n'est pas un texte, et il appartient aux reglages de l'accueil, hors de cette fenetre.
  const sansInterrupteur = (fautes: string[]) => fautes.filter((f) => !f.startsWith('.rig-bascule--actif .rig-bascule__temoin')
    && !f.startsWith('.rig-bascule__temoin'))
  const fenetres = () => {
    const { plan } = geste()
    return [
      render(<Impression plan={plan} vue={{ libelle: 'Kbis a jour', imprimantes: ['FILE1'], files: ['Aucune'], papiers: ['NORMAL'],
        imprimante: 'FILE1', file: 'Aucune', papier: 'NORMAL', exemplaires: 1, rectoVerso: true }} />).container,
      render(<EnvoiMail plan={plan} vue={{ libelle: 'Kbis a jour', destinataires: [], messages: ['Transmission de pièce'], message: 0,
        corps: 'Madame, Monsieur', destinataire: '', peutEnvoyer: false }} />).container,
      render(<Nouveau plan={plan} vue={{ cible: 'Dossier RCS', natures: [{ code: 'pdf', titre: 'Document PDF', extension: 'PDF' }] }} />).container,
      render(<MenuNoeud plan={plan} vue={{ titre: 'Kbis a jour', x: 1, y: 1, estPiece: true, pieces: 0, copie: 'Kbis a jour', copieNumero: false }} />).container,
    ]
  }

  it('imprimer, envoyer par mail, « Nouveau » et le menu du clic droit sont des panneaux, poses hors du dossier (au-dessus de la page)', () => {
    expect(fenetres().map((c) => c.querySelector('.rig-panneau')!.className)).toEqual([
      'rig-impression rig-panneau', 'rig-impression rig-panneau', 'rig-impression rig-impression--large rig-panneau', 'rig-ctx rig-panneau',
    ])
  })

  it('chaque couleur des quatre cadres et de ce qu\'ils portent est un jeton du panneau ; la couleur de la page n\'y est plus', () => {
    for (const c of fenetres()) {
      const cadre = c.querySelector('.rig-panneau')!
      expect(sansInterrupteur(horsDuPanneau(cadre, regles, permis)), cadre.className).toEqual([])
    }
  })

  it('jumeau : une fenêtre sans panneau garde le fond opaque de la page ; dans un panneau, il serait vu', () => {
    const { container } = render(<div className="rig-voile rig-voile--haut"><div className="rig-impression"></div></div>)
    const boite = container.querySelector('.rig-impression')!
    expect(auRepos(boite, regles).map((r) => r.declarations).join(';')).toContain('background: var(--rig-fond)')
    const cadre = fenetres()[0]!.querySelector('.rig-impression')!
    expect(auRepos(cadre, regles).map((r) => r.declarations).join(';')).not.toContain('var(--rig-fond)')
    expect(horsDuPanneau(cadre, [{ selecteur: '.rig-impression', declarations: 'background: var(--rig-fond)' }], permis)).toHaveLength(1)
    expect(horsDuPanneau(cadre, [{ selecteur: '.rig-ctx__item--danger', declarations: 'color: #F04438' }], permis)).toEqual([])
    const menu = fenetres()[3]!.querySelector('.rig-ctx')!
    expect(horsDuPanneau(menu, [{ selecteur: '.rig-ctx__item--danger:hover', declarations: 'color: #F04438' }], permis)).toHaveLength(1)
  })

  it('une fenêtre flotte sur le dossier, pas sur la peinture : sa part de surface va a mi-chemin du plein (Verre 75 %), tirée des jetons', () => {
    // En Verre (50 %), le blanc du Kbis passait sous les libelles de l'impression (abysses, capture du 19/12/2026).
    for (const c of fenetres()) {
      const cadre = c.querySelector('.rig-panneau')!
      expect(auRepos(cadre, regles).map((r) => r.declarations).join(';'), cadre.className)
        .toContain('--rig-panneau-fond: color-mix(in srgb, var(--rig-surface) calc((var(--rig-panneau-part) + 100%) / 2), transparent)')
    }
  })

  it('les champs de l\'impression et du mail sont des pilules ; les gestes du pied aussi, au bout', () => {
    for (const c of fenetres().slice(0, 2)) {
      const cadre = c.querySelector('.rig-impression')!
      const saisies = [...cadre.querySelectorAll('.rig-saisie-champ__saisie')]
      expect(saisies.length).toBeGreaterThan(1)
      for (const s of saisies) expect(auRepos(s, regles).map((r) => r.declarations).join(';'), s.tagName).toContain('border-radius: 999px')
      for (const b of cadre.querySelectorAll('.rig-impression__pied .rig-bouton'))
        expect(auRepos(b, regles).map((r) => r.declarations).join(';')).toContain('border-radius: 999px')
      expect(auRepos(cadre.querySelector('.rig-impression__pied')!, regles).map((r) => r.declarations).join(';')).toContain('justify-content: flex-end')
    }
  })

  it('le geste premier du pied (Imprimer, Envoyer) est cercle d\'accent, le second (Annuler) dans le texte : celui de la commande ouverte de Commandes web', () => {
    // Passe d'ensemble du 19/12/2026 (lot 5) : Annuler gardait l'accent de la charte (.rig-bouton) et Imprimer le texte, le geste
    // second ressortait plus que le premier (captures cote a cote du dossier 004151 et de Commandes web).
    const couleur = (b: Element) => auRepos(b, regles).map((r) => r.declarations).join(';').match(/(?:^|[;\s])color: ([^;]+)/g)?.pop()?.trim()
    const [impression, mail] = fenetres()
    const [imprimer, annuler] = [...impression!.querySelectorAll('.rig-impression__pied .rig-bouton')]
    expect([imprimer!.textContent, imprimer!.className]).toEqual(['Imprimer', 'rig-bouton rig-bouton--fort'])
    expect(couleur(imprimer!)).toBe('color: var(--rig-accent)')
    expect(auRepos(imprimer!, regles).map((r) => r.declarations).join(';')).toContain('box-shadow: inset 0 0 0 1.5px var(--rig-accent)')
    expect([annuler!.textContent, couleur(annuler!)]).toEqual(['Annuler', 'color: var(--rig-texte)'])
    // Jumeau : « Envoyer » eteint (aucun destinataire) n'appelle pas, il reste dans le texte comme Annuler.
    const envoyer = mail!.querySelector('.rig-impression__pied .rig-bouton--fort') as HTMLButtonElement
    expect([envoyer.textContent, envoyer.disabled, couleur(envoyer)]).toEqual(['Envoyer', true, 'color: var(--rig-texte)'])
  })
})

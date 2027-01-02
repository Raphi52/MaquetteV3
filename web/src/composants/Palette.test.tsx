import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { ATTENTE_BARRE, Palette } from './Palette'
import type { ActionPaletteVue, PaletteVue, TravailPaletteVue } from '../plan/types'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { auRepos, lireDepot, lireRegles } from '../test/feuille'
import { DelaiRecherche } from '../ecrans/annoncesBodacc'

afterEach(() => { cleanup(); retirerFauxPont() })

const moi = { signature: 'R. VILAIN', initiales: 'RV', nom: 'Raphael' }
const benier = { signature: 'C. BENIER', initiales: 'CB', nom: 'C. BENIER' }

function ligne(partiel: Partial<TravailPaletteVue>): TravailPaletteVue {
  return {
    nature: 'dem', numero: '004151', cle: '004151', ecran: 'PROC_DEMANDE', ecranLibelle: 'Demandes', titre: 'Dépôt de bilan - TRANSNORD SA',
    detail: 'Demande du 29/08/2026 · TRANSNORD', etat: 'J+11', ton: 'al', filet: 'alerte', qui: benier,
    aMoi: false, enCours: true, attribuable: true, delai: 'Délai légal de 7 jours dépassé de 4 jours', jours: 11, delaiLegal: 7, siren: '318 552 004',
    activite: [{ agent: 'Raphael', verbe: 'a valide', objet: 'dépôt du dossier 004151', depuis: 'il y a 7 min' }],
    ...partiel,
  }
}

function vue(partiel: Partial<PaletteVue> = {}): PaletteVue {
  return {
    texte: 'transnord', filtre: 'tout',
    filtres: [
      { code: 'tout', libelle: 'Tout', nombre: 2 }, { code: 'moi', libelle: 'A moi', nombre: 0 },
      { code: 'horsDelai', libelle: 'Hors délai', nombre: 1 }, { code: 'semaine', libelle: 'Cette semaine', nombre: 0 },
    ],
    moi,
    agents: [moi, { signature: 'C. MARTIN', initiales: 'CM', nom: 'Claire' }],
    travail: [
      ligne({}),
      ligne({ nature: 'aff', numero: 'J-00931', cle: 'J-00931', ecran: '', ecranLibelle: '', etat: 'JUD', ton: 'al', qui: null, attribuable: false, enCours: false, delai: null, activite: [] }),
    ],
    travailTrouve: 2,
    pieces: [{
      libelle: 'Liste des souscripteurs', chemin: ['Dossier RCS', 'Liste des souscripteurs'], lieu: 'Dossier RCS',
      avant: 'Nom / Actions / Montant · ', trouve: 'TRANSNORD', apres: ' Jean 600', passages: 2, pages: 2,
      date: '12/03/2024', origine: 'Dépôt guichet', annonce: false,
      texte: 'LISTE · Nom / Actions / Montant · TRANSNORD Jean 600', positions: [34], longueurs: [9], fichier: '',
      pagesDesPassages: [1], nbPages: 1,
    }],
    dossierDesPieces: '2026B01067 AMIENS BILLARDS', numeroDesPieces: '2026B01067',
    horsGreffe: [{ code: 'FIBEN', source: 'FIBEN', objet: 'cotation et incidents de paiement, Banque de France', sujet: 'TRANSNORD SA · 318 552 004',
                   nom: 'TRANSNORD SA', siren: '318 552 004', numero: '004151' }],
    bilan: { jour: 'mercredi 9 septembre', horsDelai: 2, arriveesDuJour: 3, mAttendent: 4, plusAncienne: 4 },
    sirenInconnu: null,
    ecrans: [],
    elements: [],
    ancree: false,
    depots: [],
    avis: null,
    actions: [],
    nationale: null,
    ...partiel,
  }
}

function rendre(v: PaletteVue = vue()) {
  const plan = vi.fn<(nom: string, valeur?: unknown) => void>()
  const r = render(<Palette vue={v} plan={plan} />)
  const champ = () => r.container.querySelector<HTMLInputElement>('.rig-palette__champ')!
  const touche = (key: string, plus: object = {}) => fireEvent.keyDown(champ(), { key, ...plus })
  const appels = () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur])
  const titres = () => [...r.container.querySelectorAll('.rig-palette__liste > .rig-palette__groupe > .rig-palette__titre')].map((t) => t.textContent)
  const choisie = () => r.container.querySelector('.rig-palette__ligne--choisie')?.textContent ?? ''
  const apercu = () => r.container.querySelector('.rig-palette__apercu')!.textContent ?? ''
  const onglets = () => [...r.container.querySelectorAll('.rig-palette__source')].map((o) => o.textContent)
  const actif = () => r.container.querySelector('.rig-palette__source[aria-selected="true"]')?.textContent ?? ''
  const gestesApercu = () => [...r.container.querySelectorAll('.rig-palette__apercu .rig-palette__geste')].map((g) => g.textContent)
  const pied = () => r.container.querySelector('.rig-palette__pied')!.textContent ?? ''
  return { ...r, plan, champ, touche, appels, titres, choisie, apercu, onglets, actif, gestesApercu, pied }
}

describe('Palette Ctrl K (/draft « Page Recherche », propositions 3 et 6)', () => {
  it.each([false, true])('un seul panneau pour les résultats, la saisie garde le focus (ancrée %s)', ancree => {
    const plan = vi.fn()
    const contenu = () => <Palette vue={vue({ ancree })} plan={plan} ancree={ancree} />
    const p = render(contenu())
    const champ = p.getByLabelText('Rechercher') as HTMLInputElement
    const dialogue = p.getByRole('dialog')
    expect(dialogue.classList.contains('rig-panneau')).toBe(true)
    expect(dialogue.querySelector('.rig-panneau')).toBeNull()
    fireEvent.change(champ, { target: { value: 'trans' } })
    fireEvent.keyDown(champ, { key: 'ArrowDown' })
    p.rerender(contenu())
    expect(document.activeElement).toBe(champ)
    expect(champ.value).toBe('trans')
    expect(p.container.querySelector('.rig-palette__ligne--choisie')).not.toBeNull()
  })

  it('avant de taper : les sources en onglets, le travail à traiter, les filtres comptes, et déjà l aperçu de la ligne choisie', () => {
    const p = rendre(vue({ texte: '', pieces: [], horsGreffe: [] }))
    // Verre liquide (conv-2723) : le texte des pieces et les annonces ne sont pas encore cherches, « – » plutot que 0.
    expect(p.onglets()).toEqual(['Partout2', 'Mon travail2', 'Écrans0', 'Hors du greffe0', 'Texte des pièces–', 'BODACC–'])
    expect(p.actif()).toBe('Partout2')
    expect(p.container.querySelector('.rig-palette__mini')!.textContent).toBe('2hors délai4m attendent')
    expect(p.titres()).toEqual(['À traiter maintenant2'])
    expect([...p.container.querySelectorAll('.rig-palette__filtre')].map((f) => f.textContent))
      .toEqual(['Tout2', 'A moi0', 'Hors délai1', 'Cette semaine0'])
    expect(p.container.querySelector('.rig-palette__filtre--actif')!.textContent).toBe('Tout2')
    // L'apercu montre la ligne choisie, plus le bilan du jour ni « Chercher dans » (les onglets les remplacent).
    expect(p.apercu()).toContain('Aperçu004151Dépôt de bilanTRANSNORD SADemande du 29/08/2026 · TRANSNORD')
    expect(p.apercu()).not.toContain('Chercher dans')
    expect(p.container.querySelector('.rig-palette__moi')).toBeNull()
    expect(document.activeElement).toBe(p.champ())
  })

  it('avec une saisie : le plus urgent d\'abord, puis les pièces, les annonces et hors du greffe', async () => {
    const p = rendre(vue({ texte: 'redressement transnord' }))
    expect(p.titres()).toEqual(['Le plus urgent d\'abord2', 'Dans le texte des pièces1', 'Hors du greffe1'])
    cleanup()
    // Sans serveur, le pont rend « demo » : la palette cherche les annonces d'exemple de l'ecran BODACC, marquees.
    const pont = installerFauxPont({ 'EcranBodacc.Chercher': () => ({ mode: 'demo', message: null, annonces: [], total: 0 }) })
    const p2 = rendre(vue({ texte: 'redressement', travail: [], horsGreffe: [], pieces: [] }))
    await waitFor(() => expect(p2.titres()).toEqual(['Annonces BODACC1']))
    expect(p2.choisie()).toContain('A2026-1190')
    expect(p2.choisie()).toContain('Ouverture de redressement')
    expect(p2.container.querySelector('.rig-palette__ligne--choisie .rig-tcw__exemple')!.textContent).toBe('exemple')
    expect(pont.appels).toHaveBeenCalledWith('EcranBodacc.Chercher', 'redressement')
  })

  it('branchée au serveur : les annonces BODACC de la base, sans « exemple » ; jamais l exemple a la place (lot 20)', async () => {
    const base = {
      numAnnonce: '7', numPc: '2001RJ0004', typeAnnonce: 'Création', codeEvePro: '1RJ', dateEvePro: '2001-03-02', prevueEnvoi: '2001-03-05',
      envoi: '2001-03-05', numParution: '', parution: null, numBord: 'B1', numFact: '', texte: 'Jugement d ouverture de redressement judiciaire',
      dossier: '2001B00012', transmission: null, envoyee: false,
    }
    installerFauxPont({ 'EcranBodacc.Chercher': () => ({ mode: 'serveur', message: null, annonces: [base], total: 1 }) })
    const p = rendre(vue({ texte: 'redressement', travail: [], horsGreffe: [], pieces: [] }))
    await waitFor(() => expect(p.titres()).toEqual(['Annonces BODACC1']))
    expect(p.choisie()).toContain('Jugement d ouverture de redressement judiciaire')
    expect(p.choisie()).toContain('À envoyer')
    expect(p.container.textContent).toContain('Envoi prévu le 05/03/2001')
    expect(p.choisie()).not.toContain('A2026-1190')
    expect(p.container.querySelector('.rig-tcw__exemple')).toBeNull()
    // Le clic ouvre son DOSSIER, comme dans l'ecran BODACC (qui ne montre que la periode de RIG v2 : 2001 n'y est pas).
    // Entree : son dossier, le premier geste de l'apercu.
    expect(p.gestesApercu()).toEqual(['Ouvrir le dossierEntrée', 'Copier le n° d\'annonceCtrl C'])
    // Ce que fait le clic, et lui seul : la recherche dans tous les greffes part d'un minuteur de 250 ms pose au rendu
    // (useRechercheNationale), qu'une suite chargee laisse passer avant ce point.
    const avant = p.appels().length
    fireEvent.click(p.container.querySelector('.rig-palette__ligne--choisie')!)
    expect(p.appels().slice(avant)).toEqual([['paletteAller', { nature: 'aff', cle: '2001B00012' }]])
    // L'ecran reste a un geste : → puis le second.
    p.touche('ArrowRight')
    expect([...p.container.querySelectorAll('.rig-palette__liste .rig-palette__t1')].map((t) => t.textContent))
      .toEqual(['Ouvrir le dossier', 'Ouvrir l\'écran BODACC', 'Copier le n° d\'annonce'])
    cleanup()
    // Avis déjà transmis d'un bordereau partiel ancien, sans date effective connue.
    installerFauxPont({ 'EcranBodacc.Chercher': () => ({ mode: 'serveur', message: null, annonces: [{ ...base, envoyee: true, envoi: null }], total: 1 }) })
    const partiel = rendre(vue({ texte: 'redressement', travail: [], horsGreffe: [], pieces: [] }))
    await waitFor(() => expect(partiel.choisie()).toContain('Envoyée'))
    expect(partiel.container.textContent).not.toContain('Envoi prévu')
    cleanup()
    // Base injoignable : aucune annonce, pas l'exemple.
    installerFauxPont({ 'EcranBodacc.Chercher': () => ({ mode: 'erreur', message: 'La base ne répond pas.', annonces: [], total: 0 }) })
    const panne = rendre(vue({ texte: 'redressement', travail: [], horsGreffe: [], pieces: [] }))
    await new Promise((r) => setTimeout(r, DelaiRecherche + 50))
    expect(panne.titres()).toEqual([])
  })

  it('la ligne de travail montre son filet, son état, qui s\'en occupe, et surligne ce qui est tapé', () => {
    const p = rendre()
    const l = p.container.querySelector('.rig-palette__ligne--choisie')!
    expect(l.querySelector('.rig-palette__filet')!.className).toBe('rig-palette__filet rig-filet-v--alerte')
    expect(l.querySelector('.rig-palette__etat')!.className).toBe('rig-palette__etat rig-palette__etat--al')
    expect(l.querySelector('.rig-palette__etat')!.textContent).toBe('J+11')
    expect(l.querySelector('.rig-palette__avatar')!.textContent).toBe('CB')
    // Le titre et le detail, comme la maquette.
    expect([...l.querySelectorAll('mark')].map((m) => m.textContent)).toEqual(['TRANSNORD', 'TRANSNORD'])
    expect(p.container.querySelector('.rig-palette__aw')!.textContent).toBe('CBC. BENIER')
    expect(p.container.querySelector('.rig-palette__aj .rig-palette__al')!.textContent).toBe('Délai légal de 7 jours dépassé de 4 jours')
    // La jauge : une case par jour du delai legal (7), toutes passees (11 jours), rouges.
    const jauge = p.container.querySelector('.rig-palette__jauge')!
    expect(jauge.className).toBe('rig-palette__jauge rig-palette__jauge--depasse')
    expect([jauge.children.length, jauge.querySelectorAll('.rig-palette__plein').length]).toEqual([7, 7])
    expect(p.apercu()).toContain('Raphael a valide dépôt du dossier 004151il y a 7 min')
  })

  it('taper remonte le texte au plan de travail ; les flèches et Entrée ouvrent la ligne choisie', () => {
    const p = rendre()
    fireEvent.change(p.champ(), { target: { value: 'transnord sa' } })
    expect(p.appels()).toEqual([['paletteTexte', 'transnord sa']])
    p.touche('ArrowDown')
    expect(p.choisie()).toContain('J-00931')
    p.touche('Enter')
    expect(p.appels().at(-1)).toEqual(['paletteAller', { nature: 'aff', cle: 'J-00931' }])
  })

  it("→ ouvre les gestes du résultat ; M'attribuer ; Échap revient aux résultats sans fermer", () => {
    const p = rendre()
    p.touche('ArrowRight')
    expect(p.container.querySelector('.rig-palette__fil')!.textContent).toBe('004151 · Dépôt de bilan›')
    const libelles = [...p.container.querySelectorAll('.rig-palette__liste .rig-palette__t1')].map((t) => t.textContent)
    // Les memes mots que la barre du dossier (« Copier le n° », Metier/ActionsDossier.cs) et que
    // la colonne de suivi (« M'attribuer », Suivi.tsx) : la palette disait « Copier le numero »
    // et « Me l attribuer » pour les memes gestes (parcours du lot 6, 20/11/2026).
    expect(libelles).toEqual(['Ouvrir la demande', 'Ouvrir l\'écran Demandes', "M'attribuer", 'Attribuer a Claire',
                              'Copier le n°', 'Copier le SIREN'])
    p.touche('ArrowDown'); p.touche('ArrowDown')
    p.touche('Enter')
    expect(p.appels()).toEqual([['paletteAttribuer', { numero: '004151', signature: null }]])
    // Apres une attribution, on revient aux resultats.
    expect(p.container.querySelector('.rig-palette__fil')).toBeNull()
    p.touche('ArrowRight')
    const doc = vi.fn()
    document.addEventListener('keydown', doc)
    p.touche('Escape')
    document.removeEventListener('keydown', doc)
    expect(p.container.querySelector('.rig-palette__fil')).toBeNull()
    expect(doc).not.toHaveBeenCalled()
    expect(p.appels().filter(([n]) => n === 'paletteFermer')).toEqual([])
    // Puis Echap efface la saisie (Verre liquide), et seulement ensuite ferme.
    p.touche('Escape')
    expect(p.appels().at(-1)).toEqual(['paletteTexte', ''])
    expect(p.champ().value).toBe('')
    p.touche('Escape')
    expect(p.appels().at(-1)).toEqual(['paletteFermer', undefined])
  })

  it('les gestes se filtrent en tapant', () => {
    const p = rendre()
    p.touche('ArrowRight')
    fireEvent.change(p.champ(), { target: { value: 'claire' } })
    expect([...p.container.querySelectorAll('.rig-palette__liste .rig-palette__t1')].map((t) => t.textContent)).toEqual(['Attribuer a Claire'])
    p.touche('Enter')
    expect(p.appels()).toEqual([['paletteAttribuer', { numero: '004151', signature: 'C. MARTIN' }]])
  })

  it('Ctrl M attribue sans ouvrir les gestes ; Tab passe a la source suivante, plus au filtre suivant', () => {
    const p = rendre()
    p.touche('m', { ctrlKey: true })
    expect(p.appels()).toEqual([['paletteAttribuer', { numero: '004151', signature: null }]])
    expect(p.pied()).toBe("↑ ↓choisir Entréeouvrir Tabsource suivante Ctrl Mm'attribuer Ctrl Ccopier Échapeffacer")
    p.touche('Tab')
    expect(p.actif()).toBe('Mon travail2')
    expect(p.titres()).toEqual(['Le plus urgent d\'abord2'])
    p.touche('Tab', { shiftKey: true })
    p.touche('Tab', { shiftKey: true })
    expect(p.actif()).toBe('BODACC0')
    // Les filtres ne viennent plus au clavier : aucun « paletteFiltre ».
    expect(p.appels().filter(([n]) => n === 'paletteFiltre')).toEqual([])
  })

  it('une pièce montre son passage et s ouvre dépliée dans son affaire', () => {
    const p = rendre()
    p.touche('ArrowDown'); p.touche('ArrowDown')
    expect(p.choisie()).toContain('« Nom / Actions / Montant · TRANSNORD Jean 600 »')
    expect(p.apercu()).toContain('Dossier RCS · 2026B01067 AMIENS BILLARDS2 pages · 12/03/2024 · Dépôt guichet')
    expect(p.apercu()).toContain('2 passages trouvés')
    p.touche('Enter')
    expect(p.appels()).toEqual([['palettePiece', ['Dossier RCS', 'Liste des souscripteurs']]])
  })

  it('hors du greffe le dit : rien n est encore branche ; le clic ouvre sa page sur la société, son dossier reste à un geste', () => {
    const p = rendre()
    p.touche('ArrowDown'); p.touche('ArrowDown'); p.touche('ArrowDown')
    // Le fichier et la societe, puis ce qu'il dit et le SIREN (maquette Verre liquide).
    expect(p.choisie()).toContain('FIBEN · TRANSNORD SAcotation et incidents de paiement, Banque de France · SIREN 318 552 004')
    expect(p.choisie()).toContain('à brancher')
    expect(p.apercu()).toContain('Pas encore branché')
    expect(p.gestesApercu()).toEqual(['Ouvrir la consultation FIBENEntrée', 'Copier le SIRENCtrl C'])
    // Avant (10/12/2026) : Entree et le clic ne faisaient que copier le SIREN.
    p.touche('Enter')
    fireEvent.click(p.container.querySelector('.rig-palette__ligne--choisie')!)
    const page = { code: 'FIBEN', nom: 'TRANSNORD SA', siren: '318 552 004', numero: '004151' }
    expect(p.appels()).toEqual([['paletteHorsGreffe', page], ['paletteHorsGreffe', page]])
    p.touche('ArrowRight')
    expect([...p.container.querySelectorAll('.rig-palette__liste .rig-palette__t1')].map((t) => t.textContent))
      .toEqual(['Ouvrir la consultation FIBEN', 'Ouvrir le dossier', 'Copier le SIREN'])
  })

  it('un SIREN inconnu : la liste dit quoi en faire, sans « aucun résultat », et Entrée ouvre un dossier pour lui', () => {
    const p = rendre(vue({
      texte: '552 100 554', travail: [], travailTrouve: 0, pieces: [], sirenInconnu: '552 100 554',
      horsGreffe: [{ code: 'FIBEN', source: 'FIBEN', objet: 'cotation', sujet: '552 100 554', nom: '', siren: '552 100 554', numero: '' }],
    }))
    expect(p.container.querySelector('.rig-palette__rien')).toBeNull()
    expect(p.titres()).toEqual(['Que faire de ce SIREN', 'Hors du greffe1'])
    expect(p.apercu()).toContain('Aperçu552 100 554Ouvrir un dossier pour ce SIRENle SIREN 552 100 554 est déjà rempli')
    expect(p.gestesApercu()).toEqual(['Ouvrir un dossier pour ce SIRENEntrée', 'Copier le SIRENCtrl C'])
    p.touche('Enter')
    expect(p.appels()).toEqual([['paletteAller', { nature: 'siren', cle: '552 100 554' }]])
  })

  it('les écrans du menu et les éléments de l arbre : ce que la barre de l accueil trouvait', () => {
    const p = rendre(vue({
      texte: 'trans', pieces: [], horsGreffe: [],
      ecrans: [{ code: 'CODE_TELETRANS', libelle: 'Télétransmissions (EDI)' }],
      elements: [{ libelle: 'Dépôt n 2024/0141', chemin: ['Dossier RCS', 'Dépôts d\'actes', 'Dépôt n 2024/0141'], lieu: 'Dépôts d\'actes', piece: false }],
    }))
    expect(p.titres()).toEqual(['Le plus urgent d\'abord2', 'Écrans1', 'Dans l\'arbre du dossier1'])
    p.touche('ArrowDown'); p.touche('ArrowDown')
    expect(p.choisie()).toContain('Télétransmissions (EDI)')
    expect([...p.container.querySelector('.rig-palette__ligne--choisie')!.querySelectorAll('mark')].map((m) => m.textContent)).toEqual(['trans'])
    p.touche('Enter')
    p.touche('ArrowDown')
    expect(p.choisie()).toContain('Dépôt n 2024/0141')
    expect(p.apercu()).toContain('Dépôts d\'actes · 2026B01067 AMIENS BILLARDS')
    p.touche('Enter')
    expect(p.appels()).toEqual([
      ['paletteAller', { nature: 'ecran', cle: 'CODE_TELETRANS' }],
      ['palettePiece', ['Dossier RCS', 'Dépôts d\'actes', 'Dépôt n 2024/0141']],
    ])
  })

  it('sur un tableau, la barre ne bloque pas le flou des résultats ancrés', () => {
    const { container } = render(
      <div className="rig-na rig-na--tableau rig-na--nuit">
        <div className="na-tete"><Palette vue={vue({ ancree: true })} plan={vi.fn()} ancree /></div>
      </div>,
    )
    const barre = container.querySelector('.rig-recherche--palette')!
    const regles = lireRegles(lireDepot('wwwroot/rig-nouvel-accueil.css'))
    expect(auRepos(barre, regles).filter(r => /backdrop-filter:\s*blur/.test(r.declarations))).toEqual([])
  })

  it('accrochee a la barre de l accueil : la saisie dans la pilule, la liste pendue dessous, sans voile', () => {
    const plan = vi.fn<(nom: string, valeur?: unknown) => void>()
    const dehors = document.createElement('div')
    document.body.appendChild(dehors)
    const { container } = render(<Palette vue={vue({ ancree: true, texte: 'transnord' })} plan={plan} ancree />)
    const barre = container.firstElementChild!
    expect(barre.className).toBe('rig-recherche rig-recherche--fixe rig-recherche--palette')
    const champ = barre.querySelector<HTMLInputElement>('input.rig-recherche__saisie')!
    expect(champ.placeholder).toBe(ATTENTE_BARRE)
    expect(document.activeElement).toBe(champ)
    // La liste est DANS la barre (elle pend dessous en CSS), et rien ne voile l'accueil.
    expect(barre.querySelector('.rig-palette.rig-palette--ancree .rig-palette__liste')).not.toBeNull()
    expect(container.querySelector('.rig-palette__voile')).toBeNull()
    expect(container.querySelector('.rig-palette__saisie')).toBeNull()
    // Un clic dans la liste la garde ouverte ; un clic ailleurs dans la page la ferme.
    fireEvent.mouseDown(barre.querySelector('.rig-palette__liste')!)
    expect(plan).not.toHaveBeenCalled()
    fireEvent.mouseDown(dehors)
    expect(plan.mock.calls).toEqual([['paletteFermer']])
    // Le clavier est le meme : la frappe cherche, Echap efface la saisie puis ferme.
    fireEvent.change(champ, { target: { value: 'transnord sa' } })
    fireEvent.keyDown(champ, { key: 'Escape' })
    fireEvent.keyDown(champ, { key: 'Escape' })
    expect(plan.mock.calls.slice(1)).toEqual([['paletteTexte', 'transnord sa'], ['paletteTexte', ''], ['paletteFermer']])
    dehors.remove()
  })

  it('« Ouvrir en page » etale la même recherche dans un onglet', () => {
    const p = rendre()
    fireEvent.click(p.getByText('Ouvrir en page'))
    expect(p.appels()).toEqual([['paletteEnPage', undefined]])
  })

  it('un clic sur le voile ferme la palette ; un clic dedans, non', () => {
    const p = rendre()
    fireEvent.mouseDown(p.container.querySelector('.rig-palette')!)
    expect(p.appels()).toEqual([])
    fireEvent.mouseDown(p.container.querySelector('.rig-palette__voile')!)
    expect(p.appels()).toEqual([['paletteFermer', undefined]])
  })

  it('un clic sur une ligne l ouvre ; son chevron montre ses gestes', () => {
    const p = rendre()
    const lignes = p.container.querySelectorAll('.rig-palette__liste .rig-palette__ligne')
    fireEvent.click(lignes[1]!.querySelector('.rig-palette__vers')!)
    expect(p.container.querySelector('.rig-palette__fil')!.textContent).toBe('J-00931 · Dépôt de bilan›')
    expect(p.appels()).toEqual([])
    p.touche('ArrowLeft')
    fireEvent.click(p.container.querySelectorAll('.rig-palette__liste .rig-palette__ligne')[0]!)
    expect(p.appels()).toEqual([['paletteAller', { nature: 'dem', cle: '004151' }]])
    expect(screen.getByRole('dialog', { name: 'Rechercher partout' })).toBeTruthy()
  })
})

// « SUR CE DOSSIER » (plan « Vue du dossier = coeur des actions », lot 5, 20/11/2026) :
// sur une affaire ouverte, les actions de sa barre viennent en tete, filtrees par le C#
// (Metier/RecherchePalette.cs : Actions, joue par tests/PaletteCheck) ; Entree en joue une
// par le geste de la barre. Hors affaire, la vue n'en porte aucune : la palette d'avant.
describe('Palette : « Sur ce dossier »', () => {
  const action = (code: string, verbe: string, libelle: string, touche: string | null, ecran: boolean, copie: string | null = null): ActionPaletteVue =>
    ({ code, verbe, libelle, touche, detail: libelle + ' (infobulle)', ecran, copie })
  const factures = action('factures', 'Facturer', 'Factures', 'F', true)
  const encaissements = action('encaissements', 'Facturer', 'Encaissements', null, true)
  const surDossier = { dossierDesPieces: '004176 SCI DU PARC', numeroDesPieces: '004176' }

  it('« fac » sur l\'affaire : ses actions EN TETE, Factures choisie, Entrée la joue (« actionDossier »)', () => {
    const p = rendre(vue({ texte: 'fac', actions: [factures, encaissements], ...surDossier }))
    expect(p.titres()).toEqual(['Sur ce dossier2', 'Le plus urgent d\'abord2', 'Dans le texte des pièces1', 'Hors du greffe1'])
    const ligne = p.container.querySelector('.rig-palette__ligne--choisie')!
    expect(ligne.querySelector('.rig-palette__t1')!.innerHTML).toBe('<mark>Fac</mark>tures')
    expect(ligne.querySelector('.rig-palette__t2')!.textContent).toBe('Facturer · Factures (infobulle)')
    // La lettre de l'action, qui la joue aussi hors de la palette.
    expect(ligne.querySelector('.rig-palette__touche')!.textContent).toBe('F')
    expect(p.apercu()).toContain('Factures')
    expect(p.apercu()).toContain('004176 SCI DU PARC')
    p.touche('Enter')
    expect(p.appels()).toEqual([['actionDossier', 'factures']])
  })

  it('les flèches passent d une action a l autre, puis au travail', () => {
    const p = rendre(vue({ texte: 'fac', actions: [factures, encaissements], ...surDossier }))
    p.touche('ArrowDown')
    p.touche('Enter')
    p.touche('ArrowDown')
    p.touche('Enter')
    expect(p.appels()).toEqual([['actionDossier', 'encaissements'], ['paletteAller', { nature: 'dem', cle: '004151' }]])
  })

  it('avant de taper : toutes les actions de l\'affaire, puis le travail ; l aperçu suit l action choisie', () => {
    const p = rendre(vue({ texte: '', pieces: [], horsGreffe: [], actions: [factures, encaissements], ...surDossier }))
    expect(p.titres()).toEqual(['Sur ce dossier2', 'À traiter maintenant2'])
    expect(p.apercu()).toContain('AperçuFacturesFactures (infobulle)Facturer · dossier 004176 SCI DU PARC')
    expect(p.gestesApercu()).toEqual(['FacturesEntrée'])
    // « Sur ce dossier » n'est que sous « Partout » : son compte s'y ajoute.
    expect(p.onglets().slice(0, 2)).toEqual(['Partout4', 'Mon travail2'])
    p.touche('ArrowDown')
    p.touche('ArrowDown')
    expect(p.apercu()).toContain('Aperçu004151Dépôt de bilanTRANSNORD SA')
  })

  it('une action de copie copie dans la page, sans remonter au C#', () => {
    const ecrire = vi.fn<(texte: string) => Promise<void>>().mockResolvedValue(undefined)
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: ecrire }, configurable: true })
    const p = rendre(vue({ texte: 'siren', travail: [], pieces: [], horsGreffe: [],
                           actions: [action('copierSiren', 'Suivre', 'Copier le SIREN', 'S', false, '812 445 901')], ...surDossier }))
    p.touche('Enter')
    expect(ecrire).toHaveBeenCalledWith('812 445 901')
    expect(p.appels()).toEqual([])
    expect(p.container.querySelector('.rig-palette__copie')!.textContent).toBe('SIREN copié')
  })

  it('seules des actions répondent : pas de « Aucun résultat »', () => {
    const p = rendre(vue({ texte: 'fac', travail: [], pieces: [], horsGreffe: [], actions: [factures] }))
    expect(p.titres()).toEqual(['Sur ce dossier1'])
    expect(p.container.querySelector('.rig-palette__rien')).toBeNull()
  })

  it('hors affaire (aucune action dans la vue) : la palette est inchangée', () => {
    const p = rendre(vue({ texte: 'fac', actions: [] }))
    expect(p.titres()).toEqual(['Le plus urgent d\'abord2', 'Dans le texte des pièces1', 'Hors du greffe1'])
    expect(p.container.textContent).not.toContain('Sur ce dossier')
  })
})

// « VERRE LIQUIDE » (/draft du 17/12/2026, conv-2723, proposition 6 sur la mise en page de la 5) : les sources en onglets,
// l'apercu de la ligne choisie avec ses gestes a touche, Echap qui efface avant de fermer, la plaque et la pastille qui
// coulent. La lumiere (une toile 2D) ne tourne pas sous jsdom : elle se prouve par la capture de l'application.
describe('Palette : Verre liquide', () => {
  it('les sources en onglets : leur compte suit la recherche ; Tab ou un clic passe a une source, la liste ne garde que la sienne', () => {
    const p = rendre()
    expect(p.onglets()).toEqual(['Partout4', 'Mon travail2', 'Écrans0', 'Hors du greffe1', 'Texte des pièces1', 'BODACC0'])
    expect(p.titres()).toEqual(['Le plus urgent d\'abord2', 'Dans le texte des pièces1', 'Hors du greffe1'])
    p.touche('Tab')
    expect(p.titres()).toEqual(['Le plus urgent d\'abord2'])
    expect(p.container.querySelector('.rig-palette__filtres')).not.toBeNull()
    p.touche('Tab')
    // Une source vide le dit ; les filtres de « Mon travail » ne sont que sous Partout et Mon travail.
    expect(p.actif()).toBe('Écrans0')
    expect(p.titres()).toEqual([])
    expect(p.container.querySelector('.rig-palette__liste .rig-palette__rien')!.textContent).toBe('Rien dans « Écrans » pour « transnord »')
    expect(p.container.querySelector('.rig-palette__filtres')).toBeNull()
    p.touche('Tab')
    expect(p.titres()).toEqual(['Hors du greffe1'])
    expect(p.choisie()).toContain('FIBEN · TRANSNORD SA')
    p.touche('Enter')
    expect(p.appels().at(-1)?.[0]).toBe('paletteHorsGreffe')
    fireEvent.click(p.getByRole('tab', { name: 'Texte des pièces1' }))
    expect(p.titres()).toEqual(['Dans le texte des pièces1'])
    expect(p.choisie()).toContain('Liste des souscripteurs')
    expect(document.activeElement).toBe(p.champ())
  })

  it('le texte des pièces et les annonces disent « – » tant qu ils ne sont pas cherchés (moins de trois caractères)', () => {
    const p = rendre(vue({ texte: 'tr', pieces: [] }))
    expect(p.onglets().slice(4)).toEqual(['Texte des pièces–', 'BODACC–'])
    fireEvent.click(p.getByRole('tab', { name: 'BODACC–' }))
    expect(p.container.querySelector('.rig-palette__liste .rig-palette__rien')!.textContent).toBe('Les annonces BODACC se cherchent à partir de trois caractères.')
  })

  it('Échap efface la saisie, puis ferme la palette ; le pied dit lequel', () => {
    const p = rendre()
    expect(p.pied()).toContain('Échapeffacer')
    p.touche('Escape')
    expect(p.appels()).toEqual([['paletteTexte', '']])
    expect(p.champ().value).toBe('')
    expect(p.pied()).toContain('Échapfermer')
    p.touche('Escape')
    expect(p.appels()).toEqual([['paletteTexte', ''], ['paletteFermer', undefined]])
  })

  it('l aperçu montre les gestes qui ont une touche, le premier en avant ; un clic en joue un ; les autres restent à →', () => {
    const p = rendre()
    expect(p.gestesApercu()).toEqual(['Ouvrir la demandeEntrée', "M'attribuerCtrl M", 'Copier le n°Ctrl C'])
    expect(p.container.querySelector('.rig-palette__apercu .rig-palette__geste--fort')!.textContent).toBe('Ouvrir la demandeEntrée')
    fireEvent.click(p.container.querySelectorAll('.rig-palette__apercu .rig-palette__geste')[1]!)
    expect(p.appels()).toEqual([['paletteAttribuer', { numero: '004151', signature: null }]])
    expect(document.activeElement).toBe(p.champ())
    p.touche('ArrowRight')
    expect([...p.container.querySelectorAll('.rig-palette__liste .rig-palette__t1')].map((t) => t.textContent)).toContain('Attribuer a Claire')
  })

  it('le pied grise Ctrl M sur une ligne qu on ne peut pas s attribuer, Ctrl C sur une ligne sans copie', () => {
    const p = rendre(vue({ ecrans: [{ code: 'CODE_TELETRANS', libelle: 'Télétransmissions (EDI)' }], pieces: [], horsGreffe: [] }))
    const eteints = () => [...p.container.querySelectorAll('.rig-palette__raccourci--off')].map((r) => r.textContent)
    expect(eteints()).toEqual([])
    p.touche('ArrowDown')
    expect(eteints()).toEqual(["Ctrl Mm'attribuer"])
    p.touche('ArrowDown')
    expect(p.choisie()).toContain('Télétransmissions (EDI)')
    expect(eteints()).toEqual(["Ctrl Mm'attribuer", 'Ctrl Ccopier'])
  })

  // fix-ok: cause mesuree -- un clic d'onglet ou de filtre pendant les gestes ramenait la ligne choisie a la premiere de
  //   la nouvelle liste sans quitter les gestes : ils passaient en silence a une autre ligne (ce test, rouge sans le correctif).
  it('un onglet ou un filtre clique pendant les gestes en sort : les gestes ne passent pas a la ligne d une autre liste', () => {
    const p = rendre()
    const fil = () => p.container.querySelector('.rig-palette__fil')?.textContent ?? null
    p.touche('ArrowDown'); p.touche('ArrowRight')
    expect(fil()).toBe('J-00931 · Dépôt de bilan›')
    fireEvent.click(p.getByRole('tab', { name: 'Mon travail2' }))
    // La premiere ligne de « Mon travail » est 004151 : on revient a la liste, ses gestes ne s'ouvrent pas a sa place.
    expect(fil()).toBeNull()
    expect(p.titres()).toEqual(['Le plus urgent d\'abord2'])
    expect(p.choisie()).toContain('004151')
    p.touche('ArrowDown'); p.touche('ArrowRight')
    expect(fil()).toBe('J-00931 · Dépôt de bilan›')
    fireEvent.click(p.getByRole('button', { name: 'Hors délai1' }))
    expect(p.appels().at(-1)).toEqual(['paletteFiltre', 'horsDelai'])
    expect(fil()).toBeNull()
  })

  it('la jauge du délai : une case par jour du délai légal, les jours passes remplis, sans rouge avant le dépassement', () => {
    const p = rendre(vue({ travail: [ligne({ jours: 4, ton: '', filet: 'action', etat: 'En contrôle', delai: 'Reste 3 jours sur le délai légal' })], travailTrouve: 1 }))
    const jauge = p.container.querySelector('.rig-palette__jauge')!
    expect(jauge.className).toBe('rig-palette__jauge')
    expect([jauge.children.length, jauge.querySelectorAll('.rig-palette__plein').length]).toEqual([7, 4])
    expect(p.container.querySelector('.rig-palette__aj')!.textContent).toBe('Reste 3 jours sur le délai légal')
    expect(p.container.querySelector('.rig-palette__aj .rig-palette__al')).toBeNull()
    // Sans delai (une affaire) : pas de jauge, son etat.
    p.touche('ArrowDown')
    expect(p.container.querySelector('.rig-palette__jauge')).toBeNull()
  })

  it('la plaque et la pastille COULENT : a mi-course elles couvrent l ancienne place et la nouvelle, un peu ecrasees', () => {
    // jsdom ne place rien et n'a pas Web Animations : les lignes sont posees a 50 px l'une de l'autre, les onglets a 100 px.
    const rang = (e: Element, choix: string) => [...document.querySelectorAll(choix)].indexOf(e)
    const avant = ['offsetTop', 'offsetHeight', 'offsetLeft', 'offsetWidth', 'animate', 'getAnimations'].map((k) => [k, Object.getOwnPropertyDescriptor(HTMLElement.prototype, k)] as const)
    const mesure = (f: (e: HTMLElement) => number) => ({ configurable: true, get(this: HTMLElement) { return f(this) } })
    Object.defineProperty(HTMLElement.prototype, 'offsetTop', mesure((e) => Math.max(0, rang(e, '.rig-palette__ligne')) * 50))
    Object.defineProperty(HTMLElement.prototype, 'offsetHeight', mesure(() => 46))
    Object.defineProperty(HTMLElement.prototype, 'offsetLeft', mesure((e) => Math.max(0, rang(e, '.rig-palette__source')) * 100))
    Object.defineProperty(HTMLElement.prototype, 'offsetWidth', mesure(() => 90))
    const animer = vi.fn()
    Object.defineProperty(HTMLElement.prototype, 'animate', { configurable: true, writable: true, value: animer })
    Object.defineProperty(HTMLElement.prototype, 'getAnimations', { configurable: true, writable: true, value: () => [] })
    try {
      const p = rendre()
      const plaque = p.container.querySelector<HTMLElement>('.rig-palette__plaque')!
      expect([plaque.style.transform, plaque.style.height, plaque.dataset.ton]).toEqual(['translateY(0px)', '46px', 'alerte'])
      expect(animer).not.toHaveBeenCalled()
      p.touche('ArrowDown')
      expect(plaque.style.transform).toBe('translateY(50px)')
      expect(animer).toHaveBeenCalledTimes(1)
      expect(animer.mock.contexts[0]).toBe(plaque)
      expect(animer.mock.calls[0]).toEqual([[
        { transform: 'translateY(0px)', height: '46px', scale: '1 1' },
        { transform: 'translateY(0px)', height: '96px', scale: '.965 1', offset: .38 },
        { transform: 'translateY(50px)', height: '46px', scale: '1 1' },
      ], { duration: 560, easing: 'cubic-bezier(.3,.9,.3,1)' }])
      // Hors du travail, la plaque prend l'accent du theme.
      p.touche('ArrowDown')
      expect(plaque.dataset.ton).toBe('focus')
      const pastille = p.container.querySelector<HTMLElement>('.rig-palette__pastille')!
      p.touche('Tab')
      expect(pastille.style.transform).toBe('translateX(100px)')
      expect(animer.mock.contexts.at(-1)).toBe(pastille)
      expect(animer.mock.calls.at(-1)![0][1]).toEqual({ transform: 'translateX(0px)', width: '190px', scale: '1 .9', offset: .38 })
    } finally {
      for (const [k, d] of avant) {
        if (d) Object.defineProperty(HTMLElement.prototype, k, d)
        else Reflect.deleteProperty(HTMLElement.prototype, k)
      }
    }
  })
})

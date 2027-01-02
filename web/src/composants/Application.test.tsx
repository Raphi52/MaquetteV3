import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { Application, type GestePlanIle } from './Application'
import { morceaux } from '../test/morceaux'
import { vuePlan } from '../test/accueil'
import { dossier, paletteVue, proc as procPlan, vueApplication } from '../test/plan'
import type { GesteIle } from '../accueil/types'
import type { OngletBarreVue, VueApplication } from '../plan/types'
import type { VueCommandesWeb } from '../ecrans/EcranCommandesWeb'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(cleanup)

// Compte, par code d'ecran, les fois ou l'aiguillage est recalcule (le vrai aiguillage rend toujours l'ecran).
const rendusEcran = vi.hoisted(() => new Map<string, number>())
vi.mock('../plan/Aiguillage', async (original) => {
  const vrai = await original<typeof import('../plan/Aiguillage')>()
  return {
    ...vrai,
    Aiguillage: (p: Parameters<typeof vrai.Aiguillage>[0]) => {
      rendusEcran.set(p.proc.code, (rendusEcran.get(p.proc.code) ?? 0) + 1)
      return vrai.Aiguillage(p)
    },
  }
})

// Un ecran sans pont (l'ecran qui se nomme) : l'aiguillage n'appelle aucun C# ici.
const proc = (partiel: Parameters<typeof procPlan>[0] = {}) => procPlan({ code: 'PROC_CREANCE', ...partiel })

// L'APPLICATION ENTIERE (lot 2 du passage a React) : ce que Home.razor rendait.
// Les regles du plan de travail sont jouees par tests/PlanTravailCheck (C#) ;
// ici, la racine de la page, l'ordre des blocs, le clavier, et la regle propre
// a la page : une vue plus ancienne que le dernier geste n'est jamais montree.
function rendre(vue: VueApplication = vueApplication()) {
  const geste = vi.fn<(g: GesteIle) => void>()
  const plan = vi.fn<(g: GestePlanIle) => Promise<unknown>>(() => Promise.resolve(null))
  const r = render(<Application vue={vue} geste={geste} plan={plan} />)
  return { ...r, geste, plan, gestes: () => plan.mock.calls.map(([g]) => [g.nom, g.valeur, g.numero]) }
}

describe('Application : la racine de la page', () => {
  it('pose le thème et la colonne de la page, puis le filet de marque (style du div racine de Home.razor)', () => {
    const { container } = rendre(vueApplication({ theme: 'sombre' }))
    const racine = container.firstElementChild as HTMLElement
    expect(racine.getAttribute('data-rig-theme')).toBe('sombre')
    expect(racine.style.cssText).toBe('background: var(--rig-fond); color: var(--rig-texte); height: 100vh; overflow: hidden; display: flex; flex-direction: column;')
    expect(morceaux(racine)).toEqual(['<div>', '<style>', '<svg>'])
    expect(racine.firstElementChild!.className).toBe('rig-filet-marque')
    expect(document.documentElement.getAttribute('data-rig-theme')).toBe('sombre')
  })

  it('pose la matière des panneaux sur <html>, a cote du thème, et la change avec la vue (réglages de l\'accueil, onglet sorti)', () => {
    // Le reglage « Panneaux » de l'accueil vaut pour tous les ecrans (plan-206476cf) : wwwroot/rig-panneaux.css lit data-rig-panneaux
    // sur <html>. La vue de l'application le porte (VueApplication.Panneaux), dans la fenetre principale comme dans un onglet sorti.
    const { rerender } = rendre(vueApplication({ theme: 'abysses', panneaux: 'clair' }))
    expect(document.documentElement.getAttribute('data-rig-panneaux')).toBe('clair')
    expect(document.documentElement.getAttribute('data-rig-theme')).toBe('abysses')
    for (const panneaux of ['verre', 'sombre', 'theme'] as const) {
      rerender(<Application vue={vueApplication({ theme: 'abysses', panneaux, barre: false })} geste={vi.fn()} plan={vi.fn(() => Promise.resolve(null))} />)
      expect(document.documentElement.getAttribute('data-rig-panneaux')).toBe(panneaux)
    }
  })

  it('la barre de Jarvitel, la barre (ses onglets DEDANS, « comme Brave »), puis l\'accueil, l\'écran et l\'affaire', () => {
    const vue = vueApplication({
      barre: true, accueil: vuePlan(),
      onglets: [{ code: 'PROC_FACTURE', libelle: 'Factures', actif: true, detache: false, glisse: false, verbe: null }],
      proc: proc(), dossier: dossier(),
    })
    const { container } = rendre(vue)
    const enfants = [...container.firstElementChild!.querySelectorAll(':scope > :not(style, .rig-matieres)')].map((e) => e.tagName.toLowerCase() + '.' + e.className.split(' ')[0])
    expect(enfants).toEqual(['div.rig-filet-marque', 'div.rig-jarvitel', 'header.rig-barre', 'div.rig-accueil', 'div.rig-proc', 'div.rig-vged'])
    expect(container.querySelector('header.rig-barre > #rig-vonglets')).not.toBeNull()
    // Les deux lignes partagent les couleurs des panneaux, sans peindre les espaces entre les boutons.
    for (const cible of ['.rig-jarvitel__champ', '.rig-vonglet--maison', '[data-rig-onglet]', '.rig-vonglet--plus']) {
      expect(container.querySelector(cible)!.closest('.rig-panneau.rig-panneau--groupe'), cible).not.toBeNull()
    }
  })

  it('dans la fenêtre d\'un onglet sorti : ni barre ni accueil, l\'écran seul', () => {
    const { container } = rendre(vueApplication({ proc: proc() }))
    expect(container.querySelector('.rig-barre')).toBeNull()
    expect(container.querySelector('.rig-jarvitel')).toBeNull()
    expect(container.querySelector('.rig-accueil')).toBeNull()
    expect(container.querySelector('.rig-proc')).not.toBeNull()
  })

  it('l\'écran commence par son contenu : ni ligne du titre (étoile, Fermer), ni bandeau des écrans voisins', () => {
    const { container } = rendre(vueApplication({ proc: proc() }))
    const ecran = container.querySelector('.rig-proc')!
    expect([...ecran.children].map((e) => e.className)).toEqual(['rig-nonmaq'])
    expect(ecran.querySelector('.rig-vged__entete, .rig-sujet, .rig-vue__etoile')).toBeNull()
    expect([...ecran.querySelectorAll('button')].some((b) => b.textContent === 'Fermer')).toBe(false)
  })
})

describe('Application : les gestes du plan de travail', () => {
  it('chaque geste part numerote, avec sa valeur (null si absente)', () => {
    const onglets = [{ code: 'PROC_CREANCE', libelle: 'Creances', actif: true, detache: false, glisse: false, verbe: null }]
    const { container, gestes } = rendre(vueApplication({ barre: true, onglets, proc: proc() }))
    fireEvent.keyDown(document, { key: 'Escape' })
    fireEvent.click(container.querySelector('.rig-vonglet__fermer')!)
    expect(gestes()).toEqual([['echap', null, 1], ['ongletFermer', 'PROC_CREANCE', 2]])
  })

  it('une vue plus ancienne que le dernier geste n\'est pas montrée ; celle qui le porte l\'est', () => {
    const { container, rerender, geste, plan } = rendre(vueApplication({ proc: proc({ libelle: 'Factures' }) }))
    const titre = () => container.querySelector('.rig-proc .rig-nonmaq .rig-bloc__titre')!.textContent
    fireEvent.keyDown(document, { key: 'Escape' })
    fireEvent.keyDown(document, { key: 'Escape' })
    // La reponse au 1er geste arrive : le 2e est encore en route, rien ne bouge.
    rerender(<Application vue={vueApplication({ geste: 1, proc: proc({ libelle: 'Intermediaire' }) })} geste={geste} plan={plan} />)
    expect(titre()).toBe('Factures')
    // La reponse au dernier geste : elle est montree.
    rerender(<Application vue={vueApplication({ geste: 2, proc: proc({ libelle: 'Encaissements' }) })} geste={geste} plan={plan} />)
    expect(titre()).toBe('Encaissements')
  })

  it('Échap, ou que soit le focus, remonte « echap » ; les autres touches rien', () => {
    const { gestes } = rendre(vueApplication({ proc: proc() }))
    fireEvent.keyDown(document, { key: 'Enter' })
    fireEvent.keyDown(document.body, { key: 'Escape' })
    expect(gestes()).toEqual([['echap', null, 1]])
  })

  it('liste des points à corriger ouverte : Échap la referme SEULE, l\'affaire reste ouverte', () => {
    // Defaut vu au lot 1 du plan « Vue du dossier » : Echap fermait toute l'affaire.
    const { container, gestes } = rendre(vueApplication({ dossier: dossier() }))
    // Les etapes remontent leur etape visible au montage : seul Echap est lu ici.
    const echaps = () => gestes().filter(([nom]) => nom === 'echap').length
    const liste = container.querySelector<HTMLDetailsElement>('.rig-vged__defauts details')!
    liste.open = true
    fireEvent.keyDown(liste.querySelector('summary')!, { key: 'Escape' })
    expect(liste.open).toBe(false)
    expect(echaps()).toBe(0)
    // Refermee, Echap retrouve son sens : fermer l'affaire.
    fireEvent.keyDown(liste.querySelector('summary')!, { key: 'Escape' })
    expect(echaps()).toBe(1)
  })

  it('les gestes de l\'accueil passent par le rappel « geste », sans numéro', () => {
    const { container, geste, plan } = rendre(vueApplication({ barre: true, accueil: vuePlan() }))
    fireEvent.click(container.querySelector('.rig-menu__tete[title="Audiences"]')!)
    expect(geste).toHaveBeenCalledWith({ nom: 'moment', valeur: 'Audiences' })
    expect(plan).not.toHaveBeenCalled()
  })
})

describe('Application : la barre d\'onglets', () => {
  const onglets = [
    { code: 'PROC_FACTURE', libelle: 'Factures', actif: false, detache: false, glisse: false, verbe: null },
    { code: 'PROC_ENCAISS', libelle: 'Encaissements', actif: true, detache: true, glisse: true, verbe: null },
  ]

  it('un onglet : titre, marque « sorti », croix ; mêmes classes et titres que Razor', () => {
    const { container } = rendre(vueApplication({ barre: true, onglets }))
    const barre = container.querySelector('#rig-vonglets')!
    expect(barre.className).toBe('rig-vonglets')
    const [a, b] = barre.querySelectorAll('.rig-vonglet')
    expect(a!.className).toBe('rig-vonglet   ')
    expect(b!.className).toBe('rig-vonglet rig-vonglet--actif rig-vonglet--sorti rig-vonglet--glisse')
    expect(a!.getAttribute('title')).toBe('Glissez l\'onglet hors de la fenêtre pour le sortir sur un autre écran')
    expect(b!.getAttribute('title')).toBe('Ouvert dans sa propre fenêtre')
    expect(morceaux(a!)).toEqual(['<span>', '<span>', '<button>'])
    expect(morceaux(b!)).toEqual(['<span>', '<span>', '<span>', '<button>'])
    expect(b!.querySelector('.rig-vonglet__sorti')!.textContent).toBe('↗')
    expect(a!.querySelector('.rig-vonglet__fermer')!.getAttribute('aria-label')).toBe('Fermer Factures')
    // Une croix dessinee, et non plus le caractere « × » : le dessin « Fine »,
    // choisi par l'utilisateur parmi cinq le 19/11/2026.
    expect(a!.querySelector('.rig-vonglet__fermer svg')!.getAttribute('viewBox')).toBe('0 0 24 24')
    expect(a!.querySelector('.rig-vonglet__fermer svg path')!.getAttribute('stroke-width')).toBe('2')
    expect(a!.querySelector('.rig-vonglet__fermer')!.textContent).toBe('')
  })

  it('appui, glisser et lâcher partent au C# avec la mesure de la barre ; la croix ne déclenché pas l\'onglet', () => {
    const { container, gestes } = rendre(vueApplication({ barre: true, onglets }))
    const a = container.querySelector('[data-rig-onglet="PROC_FACTURE"]')!
    fireEvent.pointerDown(a, { clientX: 30, clientY: 12 })
    fireEvent.pointerMove(a, { clientX: 31, clientY: 12, buttons: 0 })
    fireEvent.pointerMove(a, { clientX: 80, clientY: 12, buttons: 1 })
    fireEvent.pointerUp(a, { clientX: 80, clientY: 12 })
    fireEvent.click(a)
    fireEvent.pointerDown(a.querySelector('.rig-vonglet__fermer')!)
    fireEvent.click(a.querySelector('.rig-vonglet__fermer')!)
    const g = gestes()
    expect(g.map(([nom]) => nom)).toEqual(['ongletDebut', 'ongletGlisse', 'ongletFin', 'ongletActiver', 'ongletFermer'])
    expect(g[0]![1]).toMatchObject({ code: 'PROC_FACTURE', x: 30, y: 12, mesure: { cases: [[0, 0], [0, 0]] } })
    expect((g[0]![1] as { mesure: { page: number[] } }).mesure.page).toHaveLength(3)
    expect(g[1]![1]).toEqual({ x: 80, y: 12 })
    expect(g[4]![1]).toBe('PROC_FACTURE')
  })
})

// Le geste de l'utilisateur (conv-2017) : une commande ouverte a droite dans
// « Commandes web », un autre onglet, puis retour. L'ecran est le VRAI
// EcranCommandesWeb, sa session C# simulee par le faux pont.
describe('Application : un onglet quitte garde son écran', () => {
  const onglet = (code: string, libelle: string, partiel: Partial<OngletBarreVue> = {}): OngletBarreVue =>
    ({ code, libelle, actif: false, detache: false, glisse: false, verbe: null, ...partiel })
  const commandes = procPlan({ code: 'PROC_COMMANDES_WEB', libelle: 'Commandes web' })
  const creances = proc({ libelle: 'Creances' })
  const deux = [onglet('PROC_COMMANDES_WEB', 'Commandes web'), onglet('PROC_CREANCE', 'Creances')]

  function sessionCommandes() {
    const ligne = { id: 7, rang: 5, nom: 'SCI DU PARC', precisions: 'IG-12399', type: 'Faillite', direct: false, avancement: null, prete: false,
                    date: '13/11/2026', reference: 'IG-12399', raison: null, sorteRaison: null, valideePar: null, etat: 'À traiter' }
    const fermee: VueCommandesWeb = {
      session: 'S', tuiles: [], rapide: '', rechercheOuverte: false, rechercheAffinee: false, resumeCriteres: '', criteresAppliques: '',
      recherche: { famille: '', familles: [], du: '', au: '', siren: '', reference: '', enAttenteEnvoi: false, dateTravail: '19/11/2026' },
      message: null, tableau: 'ATraiter', etiquettes: [], statistiques: null, lignes: [{ ...ligne, active: false }],
      panneau: null, coordonnees: null,
    }
    const ouverte: VueCommandesWeb = {
      ...fermee, lignes: [{ ...ligne, active: true }],
      panneau: {
        id: 7, titre: 'Faillite — SCI DU PARC', rang: 5, type: 'Faillite', etat: null, nom: 'SCI DU PARC', reference: 'IG-12399',
        sirenConsultation: '', enveloppe: null, saisie: null, donneesRecues: [], traitee: null, motifAttente: null, rapprochement: null, types: null,
        nonOpposition: null, certificats: null, pied: null, etapes: [], choixDeplie: false,
      },
    }
    let vue = fermee
    return installerFauxPont({
      'EcranCommandesWeb.Ouvrir': () => fermee,
      'EcranCommandesWeb.Agir': (_s, g) => { if (g === 'Choisir') vue = ouverte; return vue },
      'EcranCommandesWeb.Fermer': () => undefined,
    })
  }

  afterEach(retirerFauxPont)

  it('la commande ouverte a droite est toujours la au retour sur l\'onglet ; la session n\'est fermée qu\'avec l\'onglet', async () => {
    const pont = sessionCommandes()
    const { container, rerender, geste, plan } = rendre(vueApplication({ barre: true, onglets: deux, proc: commandes }))
    const montrer = (v: VueApplication) => rerender(<Application vue={v} geste={geste} plan={plan} />)
    fireEvent.click((await screen.findByText('SCI DU PARC')).closest('tr')!)
    const panneau = await screen.findByRole('region', { name: 'Faillite — SCI DU PARC' })

    // Un autre onglet : l'ecran des commandes est cache, pas detruit.
    montrer(vueApplication({ barre: true, onglets: deux, proc: creances }))
    const ecrans = [...container.querySelectorAll<HTMLElement>('.rig-proc')]
    expect(ecrans.map((e) => e.style.display)).toEqual(['none', ''])
    expect(ecrans[1]!.querySelector('.rig-nonmaq .rig-bloc__titre')!.textContent).toBe('Creances')

    // Retour : le meme panneau (meme noeud, rien n'a ete reconstruit), visible.
    montrer(vueApplication({ barre: true, onglets: deux, proc: commandes }))
    expect(screen.getByRole('region', { name: 'Faillite — SCI DU PARC' })).toBe(panneau)
    expect(container.querySelector<HTMLElement>('.rig-proc')!.style.display).toBe('')
    const noms = () => pont.appels.mock.calls.map(([nom]) => nom)
    expect(noms().filter((n) => n === 'EcranCommandesWeb.Ouvrir')).toHaveLength(1)
    expect(noms()).not.toContain('EcranCommandesWeb.Fermer')

    // L'onglet se ferme : l'ecran part, et sa session avec lui.
    montrer(vueApplication({ barre: true, onglets: [deux[1]!], proc: creances }))
    expect(container.querySelectorAll('.rig-proc')).toHaveLength(1)
    await waitFor(() => expect(noms()).toContain('EcranCommandesWeb.Fermer'))
  })

  it('un onglet cache ne se recalcule pas quand l\'écran montre change (on ne paie que l\'onglet ouvert)', () => {
    const autre = proc({ code: 'PROC_AUTRE', libelle: 'Autre' })
    const onglets = [onglet('PROC_CREANCE', 'Creances'), onglet('PROC_AUTRE', 'Autre')]
    const { rerender, geste, plan } = rendre(vueApplication({ barre: true, onglets, proc: creances }))
    const montrer = (v: VueApplication) => rerender(<Application vue={v} geste={geste} plan={plan} />)
    montrer(vueApplication({ barre: true, onglets, proc: autre }))
    rendusEcran.clear()
    // Chaque frappe dans l'ecran montre renvoie une vue neuve du C# : seul cet ecran se redessine.
    for (const libelle of ['A', 'Au', 'Aut']) montrer(vueApplication({ barre: true, onglets, proc: proc({ code: 'PROC_AUTRE', libelle }) }))
    expect(rendusEcran.get('PROC_AUTRE')).toBe(3)
    expect(rendusEcran.get('PROC_CREANCE')).toBeUndefined()
  })

  it('un onglet sorti dans sa propre fenêtre quitte la page principale (sa fenêtre monte le sien)', async () => {
    sessionCommandes()
    const { container, rerender, geste, plan } = rendre(vueApplication({ barre: true, onglets: deux, proc: commandes }))
    await screen.findByText('SCI DU PARC')
    const sorti = [onglet('PROC_COMMANDES_WEB', 'Commandes web', { detache: true }), deux[1]!]
    rerender(<Application vue={vueApplication({ barre: true, onglets: sorti, proc: null })} geste={geste} plan={plan} />)
    expect(container.querySelector('.rig-proc')).toBeNull()
  })

  it('ouverte sur l\'accueil (barre ou Ctrl K), la palette pend sous la barre ; sur un écran, elle flotte au milieu', () => {
    const { container, rerender, geste, plan } = rendre(vueApplication({ barre: true, accueil: vuePlan(), palette: paletteVue({ ancree: true, texte: 'transnord' }) }))
    expect(container.querySelector('.rig-plan__tete .rig-recherche--palette .rig-palette--ancree')).not.toBeNull()
    expect(container.querySelector('.rig-palette__voile')).toBeNull()
    expect(container.querySelectorAll('.rig-palette')).toHaveLength(1)
    rerender(<Application vue={vueApplication({ barre: true, accueil: vuePlan(), palette: paletteVue({ ancree: false }) })} geste={geste} plan={plan} />)
    expect(container.querySelector('.rig-palette__voile > .rig-palette')).not.toBeNull()
    expect(container.querySelector('.rig-recherche--palette')).toBeNull()
    expect(container.querySelectorAll('.rig-palette')).toHaveLength(1)
  })

  it('cache, l\'écran des commandes ne prend plus Ctrl K : la touche va a la palette de l\'écran montre', async () => {
    sessionCommandes()
    const { rerender, geste, plan } = rendre(vueApplication({ barre: true, onglets: deux, proc: commandes }))
    const champ = await screen.findByPlaceholderText('Rechercher une commande, un SIREN, un n° IG-…')
    rerender(<Application vue={vueApplication({ barre: true, onglets: deux, proc: creances })} geste={geste} plan={plan} />)
    const palettes = () => plan.mock.calls.filter(([g]) => g.nom === 'paletteOuvrir').length
    // fireEvent rend faux quand un ecouteur a appele preventDefault : ici la
    // palette Ctrl K (19/11/2026), pas le champ cache des commandes.
    expect(fireEvent.keyDown(window, { key: 'k', ctrlKey: true })).toBe(false)
    expect(document.activeElement).not.toBe(champ)
    expect(palettes()).toBe(1)
    // De retour sur son onglet (vue du C# APRES ce geste numero 1 : une vue
    // plus ancienne serait ignoree), Ctrl K y pose de nouveau le curseur, et
    // la palette lui cede la touche.
    rerender(<Application vue={vueApplication({ barre: true, onglets: deux, proc: commandes, geste: 1 })} geste={geste} plan={plan} />)
    expect(fireEvent.keyDown(window, { key: 'k', ctrlKey: true })).toBe(false)
    expect(document.activeElement).toBe(champ)
    expect(palettes()).toBe(1)
  })
})

// Lot 17 de la reconstruction (21/11/2026) : l'aide de la premiere ouverture (SOC-026 CA06) et le signalement d'un defaut
// (SOC-022 CA06), montes par la page. « Deja vue » suit l'agent par sa preference AideVue (tests/SocleBetaCheck) ; ici,
// la page ouvre l'aide quand le pont le demande, et la boite du signalement recoit l'ecran ouvert.
describe('Application : première ouverture et signalement d\'un défaut', () => {
  afterEach(retirerFauxPont)

  const contexte = (ecran: string, codeEcran: string | null) => ({
    mode: 'serveur', ecran, codeEcran, codeGreffe: '4302', greffe: 'Le Puy (4302)', agent: 'Jeanne Dupont', version: '2026.1.0',
    heure: '21/11/2026 14:32', derniereErreur: null,
  })

  it('SOC-026 CA06 : a la première ouverture, la page ouvre « Premiers pas » ; déjà vue, elle n\'ouvre rien', async () => {
    installerFauxPont({ 'EcranAide.AOuvrirAuDemarrage': () => 'PROC_PREMIERS_PAS' })
    const premiere = rendre(vueApplication({ barre: true }))
    await waitFor(() => expect(premiere.gestes()).toContainEqual(['ouvrirCode', 'PROC_PREMIERS_PAS', 1]))
    cleanup()
    retirerFauxPont()
    const pont = installerFauxPont({ 'EcranAide.AOuvrirAuDemarrage': () => null })
    const deja = rendre(vueApplication({ barre: true }))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranAide.AOuvrirAuDemarrage'))
    await new Promise((r) => setTimeout(r, 10))
    expect(deja.gestes().filter(([nom]) => nom === 'ouvrirCode')).toEqual([])
  })

  it('SOC-026 CA06 : la fenêtre d\'un onglet sorti (sans barre) ne rouvre pas l\'aide', async () => {
    const pont = installerFauxPont({ 'EcranAide.AOuvrirAuDemarrage': () => 'PROC_PREMIERS_PAS' })
    const { gestes } = rendre(vueApplication({ barre: false }))
    await new Promise((r) => setTimeout(r, 10))
    expect(pont.appels).not.toHaveBeenCalledWith('EcranAide.AOuvrirAuDemarrage')
    expect(gestes()).toEqual([])
  })

  it('Jarvitel, depuis une affaire : la phrase de la barre part (par le serveur) avec l’écran de l’affaire et sa capture, la réponse s’affiche', async () => {
    const pont = installerFauxPont({
      'EcranAide.AOuvrirAuDemarrage': () => null,
      'ChatJarvitel.Capturer': () => 'capture-20261214-091500-0123456789abcdef0123456789abcdef.png',
      'ChatJarvitel.Envoyer': () => ({ fil: 'conv-42', texte: 'Le XAFF, c’est « Correction d’instance », dans le menu Affaires.', enCours: false, erreur: null, numero: 1,
                                       echange: 3, message: 5, joignable: true }),
    })
    const affaire = dossier()
    const { geste } = rendre(vueApplication({ barre: true, dossier: affaire }))
    const saisie = screen.getByRole('textbox', { name: 'Écrire à Jarvitel' })
    fireEvent.mouseDown(saisie)
    fireEvent.change(saisie, { target: { value: 'c’est quoi l’équivalent du XAFF ici ?' } })
    fireEvent.submit((saisie as HTMLInputElement).form!)
    expect(await screen.findByText('Le XAFF, c’est « Correction d’instance », dans le menu Affaires.')).toBeTruthy()
    expect(geste).not.toHaveBeenCalled()
    expect(pont.appels).toHaveBeenCalledWith('ChatJarvitel.Envoyer', {
      fil: null, echange: null, texte: 'c’est quoi l’équivalent du XAFF ici ?', ecran: `Page du dossier ${affaire.numero}`, codeEcran: 'DOSSIER',
      capture: 'capture-20261214-091500-0123456789abcdef0123456789abcdef.png',
    })
    expect(pont.appels.mock.calls.map(([nom]) => nom)).not.toContain('EcranSignalement.Preparer')
  })

  it('Ctrl Maj D ouvre le formulaire dès la touche, même si RIG tarde ou ne fournit pas le contexte', async () => {
    let echouer!: () => void
    const attente = new Promise<never>((_, rejet) => { echouer = () => rejet(new Error('contexte inaccessible')) })
    const preparer = vi.fn().mockReturnValueOnce(attente).mockReturnValue(contexte('Accueil', null))
    installerFauxPont({
      'EcranAide.AOuvrirAuDemarrage': () => null,
      'EcranSignalement.Preparer': preparer,
    })
    rendre(vueApplication({ barre: true, accueil: vuePlan() }))
    fireEvent.keyDown(window, { key: 'D', ctrlKey: true, shiftKey: true })
    expect(screen.getByRole('dialog', { name: 'Signaler un défaut' }).textContent).toContain('Ouverture')
    expect(screen.queryByLabelText('Ce que vous avez constaté, en une phrase')).toBeNull()
    echouer()
    expect((await screen.findByRole('alert')).textContent).toContain('écran')
    fireEvent.click(screen.getByRole('button', { name: 'Réessayer' }))
    expect(await screen.findByLabelText('Ce que vous avez constaté, en une phrase')).toBeTruthy()
    expect(preparer).toHaveBeenCalledTimes(2)
    expect(preparer).toHaveBeenLastCalledWith('Accueil', null)
  })

  it('pilote connecté, sans historique : Ctrl Maj D permet un premier message puis affiche la réponse du même suivi', async () => {
    const c = { ...contexte('Accueil', null), jarvitel: true }
    let envoye = false
    const pont = installerFauxPont({
      'EcranAide.AOuvrirAuDemarrage': () => null,
      'EcranSignalement.Preparer': () => c,
      'FilJarvitel.MesEchanges': () => envoye ? [{ suivi: 'ABCD-1234', revision: 1, etat: 'Attente', messages: [
        { instant: '2026-12-13T10:00:00Z', source: 'Declarant', texte: 'Mon export est incomplet.' },
        { instant: '2026-12-13T10:01:00Z', source: 'Jarvitel', texte: 'Quel export ?' },
      ] }] : [],
      'EcranSignalement.Envoyer': () => {
        envoye = true
        return { envoye: true, suivi: 'ABCD-1234', contexte: c }
      },
    })
    rendre(vueApplication({ barre: true, accueil: vuePlan() }))
    fireEvent.keyDown(window, { key: 'D', ctrlKey: true, shiftKey: true })
    const message = await screen.findByLabelText('Ce que vous avez constaté, en une phrase')
    expect(screen.getByLabelText('Ce qui part avec votre phrase').textContent).toContain('Accueil')
    fireEvent.change(message, { target: { value: 'Mon export est incomplet.' } })
    expect(envoye).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Envoyer à Amitel' }))
    expect((await screen.findByRole('log')).textContent).toContain('Quel export ?')
    expect(screen.getByLabelText('Identifiant de suivi').textContent).toBe('ABCD-1234')
    expect(pont.appels).toHaveBeenCalledWith('EcranSignalement.Envoyer', { phrase: 'Mon export est incomplet.', ecran: 'Accueil', codeEcran: null })
    fireEvent.click(screen.getByRole('button', { name: 'Nouveau signalement' }))
    expect((screen.getByLabelText('Ce que vous avez constaté, en une phrase') as HTMLTextAreaElement).value).toBe('')
  })

  it('pilote connecté : Ctrl Maj D sur l’accueil ouvre directement les échanges du pilote', async () => {
    let charger!: () => void
    const attente = new Promise<void>(resolve => { charger = resolve })
    installerFauxPont({
      'EcranAide.AOuvrirAuDemarrage': () => null,
      'EcranSignalement.Preparer': () => ({ ...contexte('Accueil', null), jarvitel: true }),
      'FilJarvitel.MesEchanges': () => attente.then(() => [{ suivi: 'ABCD-1234', revision: 1, etat: 'Analyse',
        messages: [{ instant: '2026-12-13T10:00:00Z', source: 'Jarvitel', texte: 'Quel export ?' }] }]),
    })
    rendre(vueApplication({ barre: true, accueil: vuePlan() }))
    fireEvent.keyDown(window, { key: 'D', ctrlKey: true, shiftKey: true })
    expect(screen.getByRole('dialog', { name: 'Signaler un défaut' })).toBeTruthy()
    await screen.findByText('Chargement des échanges…')
    expect(screen.queryByLabelText('Ce que vous avez constaté, en une phrase')).toBeNull()
    charger()
    expect((await screen.findByRole('log')).textContent).toContain('Quel export ?')
    expect(screen.getByLabelText('Identifiant de suivi').textContent).toBe('ABCD-1234')
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('SOC-022 CA06 : Ctrl Maj D sur un écran signale CET écran ; le bouton de l\'en-tete, l\'accueil', async () => {
    const pont = installerFauxPont({
      'EcranAide.AOuvrirAuDemarrage': () => null,
      'EcranSignalement.Preparer': (ecran, code) => contexte(ecran as string, code as string | null),
    })
    const { rerender, geste, plan } = rendre(vueApplication({ barre: true, proc: proc({ libelle: 'Creances' }) }))
    fireEvent.keyDown(window, { key: 'D', ctrlKey: true, shiftKey: true })
    expect((await screen.findByLabelText('Ce qui part avec votre phrase')).textContent).toContain('Creances')
    expect(pont.appels).toHaveBeenCalledWith('EcranSignalement.Preparer', 'Creances', 'PROC_CREANCE')
    fireEvent.click(screen.getByRole('button', { name: 'Annuler' }))
    rerender(<Application vue={vueApplication({ barre: true, accueil: vuePlan() })} geste={geste} plan={plan} />)
    fireEvent.click(screen.getByRole('button', { name: 'Signaler un défaut' }))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranSignalement.Preparer', 'Accueil', null))
    expect(screen.getByRole('dialog', { name: 'Signaler un défaut' })).toBeTruthy()
  })
})

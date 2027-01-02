import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import { Accueil } from './Accueil'
import { morceaux } from '../test/morceaux'
import { ligne, panneauTuiles, tuile, vuePlan } from '../test/accueil'
import type { GesteIle, VuePlanAccueil } from '../accueil/types'

afterEach(cleanup)

// Les REGLES de l'accueil (menu du login, chiffres, dispositions, poses,
// alertes...) vivent dans Pont/Accueil.cs et sont jouees par les bancs C#
// (tests/ActiviteCheck, CharteCheck, PerfCheck, MenuGestesCheck, ThemeCheck).
// Ici : le balisage (memes classes, memes morceaux de texte que Razor) et les
// gestes que React remonte a la session par le rappel « geste ».
function rendre(vue: VuePlanAccueil = vuePlan()) {
  const geste = vi.fn<(g: GesteIle) => void>()
  const r = render(<Accueil vue={vue} geste={geste} />)
  return { ...r, geste, gestes: () => geste.mock.calls.map(([g]) => [g.nom, g.valeur]) }
}

describe('Accueil : la coquille et le menu', () => {
  it('ancien accueil : les quatre matières près du thème, sans perdre le focus ni changer de disposition', () => {
    const vue = vuePlan()
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles({ panneaux: 'theme' })
    const p = rendre(vue)
    const choix = p.getByRole('group', { name: 'Panneaux' })
    const boutons = [...choix.querySelectorAll('button')]
    expect(boutons.map(b => b.textContent)).toEqual(['Selon le thème', 'Clair', 'Sombre', 'Verre'])
    expect(choix.closest('.rig-tuiles-panneau')!.querySelector('#rig-choix-theme')).not.toBeNull()
    for (const [i, panneaux] of (['theme', 'clair', 'sombre', 'verre'] as const).entries()) {
      const bouton = boutons[i]!
      bouton.focus()
      fireEvent.click(bouton)
      p.rerender(<Accueil vue={{ ...vue, entete: { ...vue.entete, panneau: panneauTuiles({ panneaux }) } }} geste={p.geste} />)
      expect(document.activeElement).toBe(bouton)
      expect(choix.querySelector('[aria-pressed="true"]')).toBe(bouton)
    }
    expect(p.gestes()).toEqual(['theme', 'clair', 'sombre', 'verre'].map(code => ['panneaux', code]))
  })

  it('pose rig-accueil et sa réduction, le menu puis le plan de travail', () => {
    const { container, rerender, geste } = rendre()
    const racine = container.firstElementChild!
    expect(racine.className).toBe('rig-accueil ')
    expect(morceaux(racine)).toEqual(['<nav>', ' ', '<div>'])
    expect(morceaux(racine.querySelector('.rig-plan'))).toEqual(['<div>', ' ', '<div>', '<div>'])
    const tete = racine.querySelector('.rig-plan')!.firstElementChild!
    expect(tete.className).toBe('rig-plan__tete rig-panneau rig-panneau--groupe')
    expect(morceaux(tete)).toEqual(['<div>', ' ', '<div>'])
    expect(Array.from(tete.children, (e) => e.className)).toEqual(['rig-entete', 'rig-recherche rig-recherche--fixe'])
    rerender(<Accueil vue={vuePlan({ menuReduit: true })} geste={geste} />)
    expect(container.firstElementChild!.className).toBe('rig-accueil rig-accueil--menu-reduit')
  })

  it('le logo Seal ramene a l\'accueil et la pastille de survol replie le menu en rail (conv-2394)', () => {
    const plan = vi.fn()
    const geste = vi.fn<(g: GesteIle) => void>()
    const vue = vuePlan()
    vue.chiffres.deplie = 1
    vue.entete.panneauOuvert = true
    const { container } = render(<Accueil vue={vue} geste={geste} plan={plan} />)
    fireEvent.click(container.querySelector('.rig-menu__replier')!)
    fireEvent.click(container.querySelector('.rig-menu__marque')!)
    expect(geste.mock.calls.map(([g]) => [g.nom, g.valeur])).toEqual([
      ['menu', null],
      ['chiffre', 1],
      ['fermerPanneauTuiles', null],
    ])
    expect(plan).toHaveBeenCalledWith('accueil')
  })

  it('une opération se deplie en accordéon : chevron, pastille (rail réduit), icône, titre, compte ; un clic la deplie ou la replie', () => {
    const { container, gestes } = rendre()
    const groupes = container.querySelectorAll('.rig-menu__groupe')
    expect([...groupes].map((g) => g.className)).toEqual(
      ['rig-menu__groupe rig-menu__groupe--rcs rig-menu__groupe--ouvert', 'rig-menu__groupe rig-menu__groupe--jud'])
    const [dca, audiences] = [...groupes].map((g) => g.querySelector('.rig-menu__tete')!)
    // L'icone de l'operation (IconeMenu.tsx, conv-2475) suit la pastille, masquee comme elle selon le rail.
    expect(morceaux(dca!)).toEqual(['<span>', ' ', '<span>', '<svg>', ' ', '<span>', ' ', '<span>'])
    // « Pilule + compteur » (/draft conv-2352) : le chevron est un trait fin dessine, plus le glyphe « ▸ ».
    expect(dca!.querySelector('.rig-menu__chevron svg path')).not.toBeNull()
    expect(dca!.textContent).toBe(' C DCA 2')
    expect(dca!.getAttribute('aria-expanded')).toBe('true')
    expect(audiences!.getAttribute('aria-expanded')).toBe('false')
    // Repliee, une operation ne montre aucun ecran.
    expect(groupes[1]!.querySelector('.rig-menu__liste')).toBeNull()
    fireEvent.click(audiences!)
    fireEvent.click(dca!)
    expect(gestes()).toEqual([['moment', 'Audiences'], ['moment', 'DCA']])
  })

  it('une opération dépliée montre ses écrans : un clic ouvre l\'écran dans son onglet, l\'étoile le met en favori', () => {
    const { container, gestes } = rendre()
    const lignes = [...container.querySelectorAll('.rig-menu__groupe--rcs .rig-menu__ligne')]
    expect(lignes.map((l) => l.querySelector('.rig-menu__quoi')!.textContent)).toEqual(['Comptes annuels', 'Relances comptes annuels'])
    const [comptes, relances] = lignes.map((l) => l.querySelector('.rig-menu__lien')!)
    // L'ecran montre est marque ; sa tete, depliee, ne double pas la marque.
    expect(comptes!.className).toBe('rig-menu__lien rig-menu__lien--metier rig-menu__lien--actif')
    expect(comptes!.getAttribute('aria-current')).toBe('page')
    expect(relances!.getAttribute('aria-current')).toBeNull()
    expect(container.querySelector('.rig-menu__groupe--rcs .rig-menu__tete')!.className).toBe('rig-menu__tete')
    expect(lignes.map((l) => l.querySelector('.rig-menu__etoile')!.textContent)).toEqual(['☆', '★'])
    fireEvent.click(relances!)
    fireEvent.click(lignes[0]!.querySelector('.rig-menu__etoile')!)
    expect(gestes()).toEqual([['ouvrir', 'CODE_RELANCES'], ['favori', 'CODE_COMPTES']])
  })

  it('repliée, l\'opération dont un écran est montré garde la marque sur sa tete', () => {
    const vue = vuePlan()
    vue.menu.moments[0] = { ...vue.menu.moments[0]!, ouvert: false, ecrans: [] }
    const { container } = rendre(vue)
    expect(container.querySelector('.rig-menu__groupe--rcs .rig-menu__tete')!.className).toBe('rig-menu__tete rig-menu__tete--actif')
    expect(container.querySelector('.rig-menu__liste')).toBeNull()
  })

  it('les opérations suivent l\'en-tete, les onglets et la recherche, sans titre « Mes opérations » ni groupe Favoris', () => {
    const { container, geste, rerender } = rendre()
    const nav = container.querySelector('.rig-menu')!
    const suite = () => [...nav.children].map((e) => e.querySelector('.rig-menu__titre')?.textContent ?? e.className)
    expect(suite()).toEqual(['rig-menu__entete', 'rig-menu__onglets', 'rig-menu__cherche', 'DCA', 'Audiences'])
    const vue = vuePlan()
    vue.menu.favoris = [{ code: 'CODE_B', libelle: 'Ouvrir un dossier', detail: 'une société arrive', actif: false }]
    rerender(<Accueil vue={vue} geste={geste} />)
    // Les favoris ont quitte la liste pour leur onglet (« Pilule + compteur », /draft conv-2352).
    expect(suite()).toEqual(['rig-menu__entete', 'rig-menu__onglets', 'rig-menu__cherche', 'DCA', 'Audiences'])
    expect(nav.textContent).not.toContain('Mes opérations')
  })
})

describe('Accueil : les onglets Tout · Favoris du menu (« Pilule + compteur », /draft conv-2352)', () => {
  const favoris = [
    { code: 'CODE_RELANCES', libelle: 'Relances comptes annuels', detail: 'DCA en retard', actif: true },
    { code: 'CODE_B', libelle: 'Ouvrir un dossier', detail: 'une société arrive', actif: false },
  ]
  const onglets = (c: HTMLElement) => [...c.querySelectorAll('.rig-menu__onglet')]

  it('le menu s\'ouvre sur « Tout » ; « Favoris » porte le nombre d\'étoiles, et seul l\'autre onglet envoie un geste', () => {
    const { container, gestes, rerender, geste } = rendre()
    expect(onglets(container).map((o) => o.textContent)).toEqual(['Tout', 'Favoris'])
    expect(onglets(container).map((o) => [o.className, o.getAttribute('aria-selected')])).toEqual([
      ['rig-menu__onglet rig-menu__onglet--actif', 'true'], ['rig-menu__onglet', 'false']])
    const vue = vuePlan()
    vue.menu.favoris = favoris
    rerender(<Accueil vue={vue} geste={geste} />)
    expect(onglets(container)[1]!.textContent).toBe('Favoris 2')
    expect(onglets(container)[1]!.querySelector('.rig-menu__onglet-compte')!.textContent).toBe('2')
    fireEvent.click(onglets(container)[0]!)
    fireEvent.click(onglets(container)[1]!)
    expect(gestes()).toEqual([['favorisOuverts', null]])
  })

  it('« Favoris » montre les écrans étoiles a plat, la lettre de leur opération devant, a sa teinte', () => {
    const vue = vuePlan()
    vue.menu.favoris = favoris
    vue.menu.favorisOuverts = true
    const { container, gestes } = rendre(vue)
    expect(container.querySelector('.rig-menu__groupe')).toBeNull()
    const lignes = [...container.querySelectorAll('.rig-menu__liste--favoris .rig-menu__ligne')]
    expect(lignes.map((l) => l.querySelector('.rig-menu__quoi')!.textContent)).toEqual(['Relances comptes annuels', 'Ouvrir un dossier'])
    // CODE_B ne se range sous aucune operation visible : pas de lettre, pas de teinte.
    expect(lignes.map((l) => [l.querySelector('.rig-menu__lettre')!.className, l.querySelector('.rig-menu__lettre')!.textContent]))
      .toEqual([['rig-menu__lettre rig-menu__groupe--rcs', 'C'], ['rig-menu__lettre', '']])
    expect(lignes[0]!.querySelector('.rig-menu__lien')!.getAttribute('aria-current')).toBe('page')
    expect(lignes.map((l) => l.querySelector('.rig-menu__etoile')!.className)).toEqual(
      ['rig-menu__etoile rig-menu__etoile--allumee', 'rig-menu__etoile rig-menu__etoile--allumee'])
    fireEvent.click(lignes[1]!.querySelector('.rig-menu__lien')!)
    fireEvent.click(lignes[1]!.querySelector('.rig-menu__etoile')!)
    fireEvent.click(onglets(container)[0]!)
    expect(gestes()).toEqual([['ouvrir', 'CODE_B'], ['favori', 'CODE_B'], ['favorisOuverts', null]])
  })

  it('« Favoris » sans étoile dit comment en ajouter', () => {
    const vue = vuePlan()
    vue.menu.favorisOuverts = true
    const { container } = rendre(vue)
    expect(container.querySelector('.rig-menu__vide')!.textContent).toBe('Aucun favori : l’étoile d’un écran l’ajoute ici.')
  })
})

describe('Accueil : la recherche du menu', () => {
  const champ = (c: HTMLElement) => c.querySelector<HTMLInputElement>('.rig-menu__cherche input')!
  const taper = (c: HTMLElement, texte: string) => fireEvent.change(champ(c), { target: { value: texte } })
  const trouves = (c: HTMLElement) => [...c.querySelectorAll('.rig-menu__groupe')].map((g) =>
    [g.querySelector('.rig-menu__titre')!.textContent, ...[...g.querySelectorAll('.rig-menu__quoi')].map((q) => q.textContent)])

  it('cherche dans TOUS les écrans, opérations repliées comprises, sans casse ni accents', () => {
    const { container } = rendre()
    expect(champ(container).placeholder).toBe('Rechercher un écran')
    taper(container, 'ROLE')
    expect(trouves(container)).toEqual([['Audiences', 'Rôle d\'audience']])
    // Une tete de resultat ne se replie pas : ce n'est pas un bouton.
    expect(container.querySelector('.rig-menu__groupe .rig-menu__tete')!.tagName).toBe('DIV')
    expect(container.querySelector('.rig-menu__groupe .rig-menu__compte')!.textContent).toBe('1')
    taper(container, 'retard')
    expect(trouves(container)).toEqual([['DCA', 'Relances comptes annuels']])
    taper(container, 'dca')
    expect(trouves(container)).toEqual([['DCA', 'Comptes annuels', 'Relances comptes annuels']])
    taper(container, 'zzz')
    expect(trouves(container)).toEqual([])
    expect(container.querySelector('.rig-menu__vide')!.textContent).toBe('Aucun écran ne correspond.')
  })

  it('Entrée ouvre le premier écran trouve, Échap efface la recherche', () => {
    const { container, gestes } = rendre()
    fireEvent.keyDown(champ(container), { key: 'Enter' })
    taper(container, 'renv')
    fireEvent.keyDown(champ(container), { key: 'Enter' })
    expect(gestes()).toEqual([['ouvrir', 'CODE_RENVOIS']])
    fireEvent.keyDown(champ(container), { key: 'Escape' })
    expect(champ(container).value).toBe('')
    expect(container.querySelectorAll('button.rig-menu__tete')).toHaveLength(2)
  })

  it('sur l\'onglet Favoris, elle filtre les favoris', () => {
    const vue = vuePlan()
    vue.menu.favorisOuverts = true
    vue.menu.favoris = [
      { code: 'CODE_RELANCES', libelle: 'Relances comptes annuels', detail: 'DCA en retard', actif: false },
      { code: 'CODE_B', libelle: 'Ouvrir un dossier', detail: 'une société arrive', actif: false },
    ]
    const { container } = rendre(vue)
    taper(container, 'dossier')
    expect([...container.querySelectorAll('.rig-menu__quoi')].map((q) => q.textContent)).toEqual(['Ouvrir un dossier'])
    taper(container, 'zzz')
    expect(container.querySelector('.rig-menu__vide')!.textContent).toBe('Aucun favori ne correspond.')
  })
})

describe('Accueil : l\'entête', () => {
  it('la phrase du jour garde les morceaux de Razor', () => {
    const { container } = rendre()
    const phrase = container.querySelector('.rig-proue__phrase')!
    expect(morceaux(phrase)).toEqual(['<b>', ' dépassent le délai légal', '<span>', '<b>', ' à traiter\n', '<span>', ' ', '<b>', ' ', '<span>'])
    expect(morceaux(phrase.querySelector('.rig-proue__alerte'))).toEqual(['2', ' ', 'dossiers'])
    expect(morceaux(phrase.querySelectorAll('b')[1]!)).toEqual(['66', ' ', 'arrivées'])
    expect(morceaux(container.querySelector('.rig-titre'))).toEqual(['\n                    Bonjour ', '<b>'])
  })

  it('les arrivées pas encore comptees : ni dans la phrase, ni un zéro dans leur tuile', () => {
    const vue = vuePlan()
    vue.entete.phrase.arrivees = null
    vue.chiffres = { ...vue.chiffres, arrivees: null, detail1: '' }
    const { container } = rendre(vue)
    expect(container.querySelector('.rig-proue__phrase')!.textContent).not.toContain('arrivee')
    expect(container.querySelector('.rig-chiffre--1 .rig-chiffre__valeur')!.textContent).toBe('-')
  })

  it('au singulier, puis sans hors-délai ni traites relevés', () => {
    const vue = vuePlan()
    vue.entete.phrase = { horsDelaiConnu: true, horsDelai: 0, arrivees: 1, traites: null }
    const { container } = rendre(vue)
    const phrase = container.querySelector('.rig-proue__phrase')!
    expect(morceaux(phrase)).toEqual(['<span>', '<span>', '<b>', ' à traiter\n'])
    expect(phrase.textContent).toBe('Aucun dossier hors délai légal·1 arrivée à traiter\n')
  })

  it('le panneau des tuiles : thème, dispositions, bascules, reinitialisation ; le voile le ferme', () => {
    const vue = vuePlan()
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles()
    const { container, gestes } = rendre(vue)
    expect(container.querySelector('.rig-entete__action')!.className).toBe('rig-entete__action rig-entete__action--ouvert')
    const panneau = container.querySelector('.rig-tuiles-panneau')!
    // « Ancien accueil » (conv-2630) sous le thème, le fond uni (conv-3321) et le choix des panneaux, puis les deux bascules de tuiles ; le lien « Paramètres (scanner)… » de son pied est parti pour la roue dentee (11/12/2026).
    expect(morceaux(panneau)).toEqual(['<label>', '<label>', '<div>', '<button>', '<div>', ' ', '<span>', ' ', '<div>', '<button>', '<button>'])
    expect([...panneau.querySelectorAll('.rig-disposition')].map((b) => b.className)).toEqual(['rig-disposition rig-disposition--actif', 'rig-disposition '])
    expect([...panneau.querySelectorAll('.rig-bascule')].map((b) => b.className)).toEqual(['rig-bascule rig-bascule--actif', 'rig-bascule rig-bascule--actif', 'rig-bascule '])
    fireEvent.click(panneau.querySelector('.rig-tuiles-panneau__reset')!)
    fireEvent.click(panneau.querySelectorAll('.rig-disposition')[1]!)
    fireEvent.click(panneau.querySelectorAll('.rig-bascule')[2]!)
    fireEvent.click(container.querySelector('.rig-voile-clic')!)
    expect(gestes()).toEqual([['reinitialiser', null], ['disposition', 'metiers'], ['tuile', 'activite'], ['fermerPanneauTuiles', null]])
  })

  it('un fond uni choisi a sa ligne dans la liste des thèmes ; en reprendre un rend son image', () => {
    const vue = vuePlan()
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles({ fondUni: '#1d4e89' })
    const { container, gestes } = rendre(vue), liste = container.querySelector<HTMLSelectElement>('#rig-choix-theme')!
    expect([liste.selectedOptions[0]!.textContent, container.querySelector<HTMLInputElement>('.rig-tuiles-panneau__uni')!.value]).toEqual(['Fond uni', '#1d4e89'])
    fireEvent.change(liste, { target: { value: 'clair' } })
    expect(gestes()).toEqual([['theme', 'clair']])
  })

  // L'ecran « Parametres » (scanners) s'ouvre par la boite a outils du nouvel accueil ou la recherche (conv-3082) : l'entete garde le
  // reglage de l'accueil (glyphe des tuiles), le signalement et le profil.
  it('l\'entête : le réglage de l\'accueil, le signalement, le profil', () => {
    const { container } = rendre(vuePlan())
    const outils = [...container.querySelector('.rig-entete__outils')!.children].map((e) => e.getAttribute('aria-label') ?? e.className)
    expect(outils).toEqual(["Réglages de l'accueil", 'Signaler un défaut', 'rig-profil-ancre'])
  })

  // Le theme etait dans un panneau de la barre du haut : depuis le 19/11/2026
  // (la barre ne porte plus que les onglets), il est en tete de ces reglages.
  it('réglages de l\'accueil : la liste des thèmes ; le choix part a la session', () => {
    const vue = vuePlan()
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles({ theme: 'clair' })
    const { container, gestes } = rendre(vue)
    const champ = container.querySelector('.rig-tuiles-panneau')!.firstElementChild!
    expect(champ.className).toBe('rig-saisie-champ rig-tuiles-panneau__theme')
    expect(champ.querySelector('.rig-saisie-champ__libelle')!.textContent).toBe('Thème')
    const liste = champ.querySelector<HTMLSelectElement>('select#rig-choix-theme')!
    expect(liste.className).toBe('rig-saisie-champ__saisie')
    expect([...liste.options].map((o) => [o.value, o.textContent])).toEqual([['clair', 'Clair'], ['sombre', 'Sombre']])
    expect(liste.value).toBe('clair')
    expect(container.textContent).not.toContain('Mode sombre')
    fireEvent.change(liste, { target: { value: 'sombre' } })
    expect(gestes()).toEqual([['theme', 'sombre']])
  })

  it('la liste des thèmes garde le choix de l\'utilisateur jusqu\'a la réponse, puis suit la session', () => {
    const avec = (theme: string) => {
      const vue = vuePlan()
      vue.entete.panneauOuvert = true
      vue.entete.panneau = panneauTuiles({ theme })
      return vue
    }
    const { container, rerender, geste } = rendre(avec('clair'))
    const liste = container.querySelector<HTMLSelectElement>('#rig-choix-theme')!
    fireEvent.change(liste, { target: { value: 'sombre' } })
    rerender(<Accueil vue={avec('clair')} geste={geste} />)
    expect(liste.value).toBe('sombre')
    rerender(<Accueil vue={avec('sombre')} geste={geste} />)
    rerender(<Accueil vue={avec('clair')} geste={geste} />)
    expect(liste.value).toBe('clair')
  })

  it('le rond de profil est A DROITE DU TITRE quand l\'accueil est visible ; il change le login', () => {
    const vue = vuePlan()
    vue.entete.profil = {
      ouvert: true, initiales: 'RV', titre: 'rvilain · Greffier (RCS + JUD) : changer de login', login: 'rvilain',
      comptes: [
        { login: 'rvilain', initiales: 'RV', profil: 'Greffier', domaines: 'RCS + JUD', actif: true },
        { login: 'pjudic', initiales: 'PJ', profil: 'Redacteur judiciaire', domaines: 'JUD', actif: false },
      ],
    }
    const { container, gestes } = rendre(vue)
    const outils = container.querySelector('.rig-entete__outils')!
    expect(outils.lastElementChild!.className).toBe('rig-profil-ancre')
    const rond = outils.querySelector('.rig-profil')!
    expect(rond.className).toBe('rig-profil rig-profil--ouvert')
    expect(rond.getAttribute('aria-label')).toBe('Profil rvilain : changer de login')
    expect(rond.getAttribute('aria-expanded')).toBe('true')
    const comptes = outils.querySelectorAll('.rig-compte')
    expect([...comptes].map((c) => c.getAttribute('aria-pressed'))).toEqual(['true', 'false'])
    expect(morceaux(comptes[1]!.querySelector('.rig-compte__nom'))).toEqual(['pjudic', ' · ', 'Redacteur judiciaire'])
    fireEvent.click(comptes[1]!)
    fireEvent.click(outils.querySelector('.rig-voile-clic')!)
    fireEvent.click(rond)
    expect(gestes()).toEqual([['login', 'pjudic'], ['fermerProfil', null], ['profil', null]])
  })

  it('un écran recouvre l\'accueil : plus de rond dans l\'entête', () => {
    const vue = vuePlan()
    vue.entete.profil = null
    const { container } = rendre(vue)
    expect(container.querySelector('.rig-entete__outils .rig-profil-ancre')).toBeNull()
  })
})

describe('Accueil : la recherche', () => {
  it('la barre n\'affiche pas de badge « Ctrl K » (conv-3077) : la loupe et le champ, rien d\'autre', () => {
    const { container } = rendre()
    const barre = container.querySelector('.rig-recherche')!
    expect(barre.querySelector('.rig-touche')).toBeNull()
    expect(barre.textContent).not.toContain('Ctrl')
  })

  it('la barre est la porte de la palette : un clic l\'ouvre, une frappe l\'ouvre avec la lettre tapée', () => {
    const { container, gestes } = rendre()
    const saisie = container.querySelector<HTMLInputElement>('.rig-recherche__saisie')!
    expect(saisie.placeholder).toBe('Rechercher un SIREN, une société, un dirigeant, un n° de demande…')
    // Le clic ne pose pas le curseur dans la barre : la saisie de la palette le prend.
    expect(fireEvent.mouseDown(saisie)).toBe(false)
    fireEvent.change(saisie, { target: { value: 't' } })
    expect(gestes()).toEqual([['palette', ''], ['palette', 't']])
    // La barre reste vide et n'a plus de liste a elle : la palette l'a remplacee.
    expect(saisie.value).toBe('')
    expect(container.querySelector('.rig-recherche')!.querySelectorAll('div')).toHaveLength(0)
  })
})

describe('Accueil : chiffres du jour et « Proue »', () => {
  it('trois boutons chiffres ; les anneaux portent leur cible ; le troisième bat en alerte', () => {
    const { container, gestes } = rendre()
    const chiffres = container.querySelectorAll('.rig-chiffre')
    expect([...chiffres].map((c) => c.className)).toEqual(['rig-chiffre rig-panneau rig-chiffre--1 ', 'rig-chiffre rig-panneau rig-chiffre--2 ', 'rig-chiffre rig-panneau rig-chiffre--3 '])
    expect(container.querySelectorAll('.rig-chiffre__rond')).toHaveLength(3)
    expect(chiffres[0]!.getAttribute('title')).toBe('Déplier la liste des arrivées')
    expect(chiffres[0]!.getAttribute('aria-expanded')).toBe('false')
    expect((chiffres[1]!.querySelector('.rig-chiffre__cercle') as HTMLElement).style.getPropertyValue('--rig-anneau-cible')).toBe('44')
    expect(chiffres[2]!.querySelector('.rig-chiffre__anneau')!.className).toBe('rig-chiffre__anneau rig-chiffre__anneau--alerte')
    expect(chiffres[0]!.querySelector('.rig-chiffre__detail')!.getAttribute('title')).toBe('DAS')
    fireEvent.click(chiffres[2]!)
    expect(gestes()).toEqual([['chiffre', 3]])
    expect(container.querySelector('.rig-grille')!.className).toBe('rig-grille ')
  })

  it('le chiffre deplie : sa liste, puis les tuiles en resume ; la grille se replie', () => {
    const vue = vuePlan()
    vue.chiffres.deplie = 3
    vue.proue = {
      rang: 3, compte: '2', lien: true, arrivees: [], mesures: [],
      horsDelai: [{ dossier: 'J-00931', nom: 'TRANSNORD SA', jours: 11, numero: '004151', creation: '08/11/2026' }],
      resumes: [
        { id: 'alertes', titre: 'À traiter', ligne: [{ morceaux: [{ texte: '66', gras: true }, { texte: ' ', gras: false }, { texte: 'Arrivées', gras: false }], blancAvant: false }] },
        { id: 'performance', titre: 'Performance', ligne: [
          { morceaux: [{ texte: 'Rejets', gras: false }, { texte: ' ', gras: false }, { texte: '1', gras: true }], blancAvant: false },
          { morceaux: [{ texte: 'obj. <= 1', gras: false }], blancAvant: true },
        ] },
      ],
    }
    const { container, gestes } = rendre(vue)
    expect(container.querySelector('.rig-chiffre--3')!.className).toBe('rig-chiffre rig-panneau rig-chiffre--3 rig-chiffre--deplie')
    expect(container.querySelector('.rig-proue-pointe')!.className).toBe('rig-proue-pointe rig-proue-pointe--3')
    const liste = container.querySelector('.rig-proue-liste')!
    expect(liste.getAttribute('aria-label')).toBe('Hors délai légal')
    expect(morceaux(liste.querySelector('.rig-proue-liste__titre'))).toEqual(['Hors délai légal · ', '<b>'])
    const detail = liste.querySelector('.rig-alerte__detail')!
    expect(morceaux(detail)).toEqual(['J+', '11', ' · demande ', '004151', ' · créée le ', '08/11/2026'])
    expect(morceaux(liste.querySelector('.rig-alerte__vers'))).toEqual(['affaire ', 'J-00931', ' ›'])
    const lignes = container.querySelectorAll('.rig-proue-resume__ligne')
    expect(morceaux(lignes[0]!)).toEqual(['<span>'])
    expect(morceaux(lignes[0]!.firstElementChild)).toEqual(['<b>', ' ', 'Arrivées'])
    expect(morceaux(lignes[1]!)).toEqual(['<span>', ' ', '<span>'])
    expect(container.querySelector('.rig-grille')!.className).toBe('rig-grille rig-grille--repliee')
    fireEvent.click(liste.querySelector('.rig-proue-liste__lien')!)
    fireEvent.click(liste.querySelector('.rig-alerte')!)
    fireEvent.click(container.querySelectorAll('.rig-proue-resume')[1]!)
    expect(gestes()).toEqual([['voirTuile', 'taches'], ['numero', 'J-00931'], ['voirTuile', 'performance']])
  })

  it('les arrivées dépliées remontent l\'alerte cliquee ; sans tuile visible, pas de lien', () => {
    const vue = vuePlan()
    vue.chiffres.deplie = 1
    vue.proue = { rang: 1, compte: '22', lien: false, arrivees: [ligne('a1', 22, 'DAS à numériser')], mesures: [], horsDelai: [], resumes: [] }
    const { container, gestes } = rendre(vue)
    expect(container.querySelector('.rig-proue-liste__lien')).toBeNull()
    expect(morceaux(container.querySelector('.rig-proue-liste .rig-alerte__vers'))).toEqual(['Ecran a1', ' ›'])
    fireEvent.click(container.querySelector('.rig-proue-liste .rig-alerte')!)
    expect(gestes()).toEqual([['alerte', 'a1']])
  })
})

describe('Accueil : la grille de tuiles', () => {
  it('chaque tuile porte sa pose (data-* et style) et son rang ; un widget métier n\'a pas de titre d\'en-tete', () => {
    const vue = vuePlan()
    vue.tuiles.push(tuile('metier-das', { colonne: 10, ligne: 6, largeur: 3, hauteur: 3, rang: 96, devant: true, maitresse: false }))
    vue.tuiles[0]!.maitresse = true
    const { container } = rendre(vue)
    const [alertes, , metier] = [...container.querySelectorAll<HTMLElement>('.rig-widget')]
    expect(alertes!.className).toBe('rig-widget rig-panneau rig-widget--maitresse ')
    expect(alertes!.dataset).toMatchObject({ tuile: 'alertes', col: '7', ligne: '1', larg: '6', haut: '3' })
    expect(alertes!.style.gridColumn).toBe('7 / span 6')
    expect(alertes!.style.gridRow).toBe('1 / span 3')
    expect(alertes!.style.zIndex).toBe('2')
    expect(metier!.className).toBe('rig-widget rig-panneau  rig-widget--devant')
    expect(metier!.style.zIndex).toBe('96')
    expect(morceaux(alertes!)).toEqual(['<header>', ' ', '<div>', ' ', '<span>'])
    expect(morceaux(alertes!.querySelector('.rig-widget__tete'))).toEqual(['<span>', '<span>', '<button>'])
    expect(morceaux(metier!.querySelector('.rig-widget__tete'))).toEqual(['<span>', '<button>'])
    expect(alertes!.querySelector('.rig-widget__poignee')!.textContent).toBe('⋮⋮')
  })

  it('l\'engrenage d\'une tuile remonte « reglagesTuile » et n\'amorce pas de déplacement', () => {
    const { container, gestes } = rendre()
    const bouton = container.querySelector('.rig-widget__reglages')!
    fireEvent.pointerDown(bouton, { button: 0, clientX: 10, clientY: 10 })
    expect(container.querySelector('.rig-grille')!.className).toBe('rig-grille ')
    fireEvent.click(bouton)
    expect(gestes()).toEqual([['reglagesTuile', 'alertes']])
  })

  it('GLISSER-DEPOSER : la tuile suit le pointeur case par case, puis sa case part au C#', () => {
    const { container, gestes, geste, rerender } = rendre()
    const grille = container.querySelector<HTMLElement>('.rig-grille')!
    // 12 colonnes de 88 px + 11 ecarts de 12 px = 1188 px : un pas de 100 px.
    grille.getBoundingClientRect = () => ({ width: 1188, height: 600, top: 0, left: 0, right: 1188, bottom: 600, x: 0, y: 0, toJSON: () => '' })
    const perf = container.querySelector<HTMLElement>('[data-tuile="performance"]')!
    fireEvent.pointerDown(perf.querySelector('.rig-widget__titre')!, { button: 0, clientX: 50, clientY: 20, pointerId: 1 })
    expect(grille.className).toBe('rig-grille  rig-grille--pose')
    expect(perf.className).toContain('rig-widget--saisi')
    expect(perf.style.zIndex).toBe('60')
    act(() => { window.dispatchEvent(new MouseEvent('pointermove', { clientX: 350, clientY: 20 + 128 * 2 })) })
    expect(perf.style.gridColumn).toBe('4 / span 6')
    expect(perf.style.gridRow).toBe('6 / span 2')
    expect(perf.dataset.col).toBe('4')
    // Jamais au-dela du bord droit : 12 - 6 + 1 = 7.
    act(() => { window.dispatchEvent(new MouseEvent('pointermove', { clientX: 5000, clientY: 20 })) })
    expect(perf.style.gridColumn).toBe('7 / span 6')
    act(() => { window.dispatchEvent(new MouseEvent('pointerup', {})) })
    expect(gestes()).toEqual([['poser', { id: 'performance', colonne: 7, ligne: 4 }]])
    expect(grille.className).toBe('rig-grille ')
    expect(perf.className).not.toContain('rig-widget--saisi')
    // Jusqu'au retour de la vue, la tuile reste ou on l'a lachee (rang d'origine).
    expect(perf.style.gridColumn).toBe('7 / span 6')
    expect(perf.style.zIndex).toBe('3')
    const vue = vuePlan()
    vue.tuiles[1] = { ...vue.tuiles[1]!, colonne: 7, rang: 9 }
    rerender(<Accueil vue={vue} geste={geste} />)
    expect(perf.style.gridColumn).toBe('7 / span 6')
    expect(perf.style.zIndex).toBe('9')
  })

  it('REDIMENSIONNER par la poignée : 3 colonnes au moins, jamais au-dela du bord', () => {
    const { container, gestes } = rendre()
    const grille = container.querySelector<HTMLElement>('.rig-grille')!
    grille.getBoundingClientRect = () => ({ width: 1188, height: 600, top: 0, left: 0, right: 1188, bottom: 600, x: 0, y: 0, toJSON: () => '' })
    const alertes = container.querySelector<HTMLElement>('[data-tuile="alertes"]')!
    fireEvent.pointerDown(alertes.querySelector('.rig-widget__taille')!, { button: 0, clientX: 600, clientY: 300, pointerId: 1 })
    act(() => { window.dispatchEvent(new MouseEvent('pointermove', { clientX: 0, clientY: 300 + 128 })) })
    expect(alertes.style.gridColumn).toBe('7 / span 3')
    expect(alertes.style.gridRow).toBe('1 / span 4')
    act(() => { window.dispatchEvent(new MouseEvent('pointermove', { clientX: 5000, clientY: 300 })) })
    expect(alertes.style.gridColumn).toBe('7 / span 6')
    act(() => { window.dispatchEvent(new MouseEvent('pointerup', {})) })
    expect(gestes()).toEqual([['dimensionner', { id: 'alertes', largeur: 6, hauteur: 3 }]])
  })

  it('un appui hors de l\'en-tete ou du bouton gauche ne deplace rien', () => {
    const { container, gestes } = rendre()
    const alertes = container.querySelector<HTMLElement>('[data-tuile="alertes"]')!
    fireEvent.pointerDown(alertes.querySelector('.rig-widget__corps')!, { button: 0, clientX: 1, clientY: 1 })
    fireEvent.pointerDown(alertes.querySelector('.rig-widget__titre')!, { button: 2, clientX: 1, clientY: 1 })
    act(() => { window.dispatchEvent(new MouseEvent('pointerup', {})) })
    expect(gestes()).toEqual([])
  })

  it('« Proue » : la tuile signalée defile dans la vue et s\'entoure d\'or un instant', () => {
    vi.useFakeTimers()
    try {
      const { container, geste, rerender } = rendre()
      const defiler = vi.fn()
      Element.prototype.scrollIntoView = defiler
      rerender(<Accueil vue={vuePlan({ signal: { id: 'performance', numero: 1 } })} geste={geste} />)
      const perf = container.querySelector<HTMLElement>('[data-tuile="performance"]')!
      expect(defiler).toHaveBeenCalledWith({ block: 'nearest', behavior: 'smooth' })
      expect(perf.className).toContain('rig-widget--signale')
      // Une nouvelle vue (meme numero) ne relance pas le signal ni ne coupe la minuterie.
      rerender(<Accueil vue={vuePlan({ signal: { id: 'performance', numero: 1 } })} geste={geste} />)
      expect(defiler).toHaveBeenCalledTimes(1)
      act(() => { vi.advanceTimersByTime(1400) })
      expect(perf.className).not.toContain('rig-widget--signale')
    } finally {
      vi.useRealTimers()
    }
  })
})

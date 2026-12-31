// @vitest-environment node
// L'ALLURE « LA COULÉE NETTE » TIENT SUR TOUTES LES VUES (plan-3f307c79, lot 8, 31/12/2026 ; mode d'emploi : web/README.md, « Les blocs
// teintés »). Deux garde-fous lisent les sources : aucun texte d'interface sous 13 px dans AUCUNE feuille, aucun champ a remplir hors d'un
// bloc teinte. Une exception se declare ici, avec sa raison ; une exception devenue inutile rougit aussi.
import { readdirSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { Habit } from '../ecrans/modelesCourriers/habit'
import { champsHorsBloc } from './champs-en-bloc'
import { petitsTextes } from './textes'
import { lireDepot } from './feuille'

// ------------------------------------------------------------------------------------------------ Les textes

/** Le debut du selecteur → pourquoi il reste petit. */
const PETITS_PERMIS: Readonly<Record<string, string>> = {
  '.rig-kbis': 'papier : l’extrait Kbis suit la largeur de sa feuille (cqw)',
  '.rig-apercu__feuille-texte': 'papier : la page d’une pièce',
  '.rig-apercu__saisie': 'papier : l’en-tête imprimé d’une pièce',
  '.rig-apercu__folio': 'papier : le numéro de page',
  '.rig-int__onglet .rig-arbre__chevron': 'icône : la flèche d’un onglet',
  '.rig-classeur__it .rig-arbre__chevron': 'icône : la flèche d’une ligne',
  '.rig-env__nom': 'papier : l’adresse écrite sur une enveloppe de la scène, à sa taille',
  '.rig-env__cap': 'papier : le titre écrit sur un document de la scène, à sa taille',
  '.rig-env__etiquette h3': 'papier : le nom sur l’étiquette collée, réduit quand il est très long',
  '.rig-env__etiquette': 'papier : le corps de l’étiquette collée, à l’échelle de la scène',
  '.rig-env .rig-env__qualite': 'papier : la qualité, sur l’étiquette',
  '.rig-env .rig-env__adresse': 'papier : l’adresse, sur l’étiquette',
  '.rig-env__canaux': 'papier : le coffre-fort et le courriel, sur l’étiquette ; plus gros, ils dépassaient le nom et se coupaient',
  '.rig-env__timbres b': 'papier : le mot écrit sur un timbre',
  '.rig-env__apercu-mot': 'papier : le motif écrit sur la page, à l’échelle de la scène',
  '.rig-ruban__tete .rig-ta__bouton': 'icône : le bouton du ruban replié n’a pas de texte',
}

/** Toutes les feuilles : celles de wwwroot/, celles posees a cote d'un composant, et celle que Modèles de courriers ecrit lui-meme. */
const FEUILLES: Readonly<Record<string, string>> = {
  ...Object.fromEntries(readdirSync(join(import.meta.dirname, '../../../wwwroot')).filter((f) => f.endsWith('.css')).map((f) => [`wwwroot/${f}`, lireDepot(`wwwroot/${f}`)])),
  ...Object.fromEntries(readdirSync(join(import.meta.dirname, '..'), { recursive: true, encoding: 'utf8' }).filter((f) => f.endsWith('.css'))
    .map((f) => `web/src/${f.replace(/\\/g, '/')}`).map((f) => [f, lireDepot(f)])),
  'web/src/ecrans/modelesCourriers/habit.ts': Habit,
}
const petitsDe = (css: string) => (/(?:^|[;{\s])font(?:-size)?\s*:/.test(css) ? petitsTextes(css) : [])
const permis = (petit: string) => Object.keys(PETITS_PERMIS).find((s) => petit.startsWith(s))

describe('les textes', () => {
  it('aucun texte d’interface sous 13 px, dans aucune feuille', () => {
    expect(Object.keys(FEUILLES).length).toBeGreaterThan(18)
    const petits = Object.entries(FEUILLES).flatMap(([f, css]) => petitsDe(css).map((p) => ({ f, p })))
    expect(petits.filter(({ p }) => !permis(p)).map(({ f, p }) => `${f} — ${p}`)).toEqual([])
    // Une exception que plus rien n'emploie se retire.
    expect(Object.keys(PETITS_PERMIS).filter((s) => !petits.some(({ p }) => permis(p) === s))).toEqual([])
  })

  it('12 px est refusé, 13 px passe', () => {
    expect(petitsDe('.rig-essai { font-size: 12px; }').filter((p) => !permis(p))).toEqual(['.rig-essai : 12px = 12 px'])
    expect(petitsDe('.rig-essai { font: 600 13px/1.3 var(--rig-font); }')).toEqual([])
    // Une echelle posee deux fois : sa pire valeur compte, pas la derniere ; bornee par max(), elle passe.
    const echelles = (petite: string) => `.a { --e: ${petite}; } .b { --e: 15.2px; }`
    expect(petitsDe(`${echelles('8px')} .rig-essai { font-size: var(--e); }`)).toEqual(['.rig-essai : var(--e) = 8 px'])
    expect(petitsDe(`${echelles('100cqw')} .rig-essai { font-size: var(--e); }`)).toEqual(['.rig-essai : var(--e) (illisible)'])
    expect(petitsDe(`${echelles('8px')} .rig-essai { font-size: max(13px, var(--e)); }`)).toEqual([])
    expect(petitsDe(`${echelles('14px')} .rig-essai { font-size: var(--e); }`)).toEqual([])
  })
})

// ------------------------------------------------------------------------------------------------ Les fenêtres

describe('les fenêtres en blocs', () => {
  // « Créer et retenir » et « Créer le courrier » défilaient hors de vue, et la barre des onglets cachait le titre (1500 x 900, 31/12/2026).
  const regle = (css: string, selecteur: string) => css.split(`\n${selecteur} {`)[1]?.split('}')[0] ?? ''
  const accueil = lireDepot('wwwroot/rig-accueil.css').replace(/\r/g, '')
  it('leurs boutons restent en vue quand leurs blocs défilent', () => {
    expect(regle(accueil, '.rig-tcw__dialogue > .rig-tcw__dialogue-pied')).toContain('position: sticky')
    expect(regle(Habit, '.rig-mc-dialogue > .rig-zone__actions')).toContain('position: sticky')
  })
  it('elles tiennent sous la barre des onglets et ne dépassent pas leur voile', () => {
    expect(regle(accueil, '.rig-proc .rig-voile')).toContain('top: var(--rig-bandeau-h')
    expect(regle(accueil, '.rig-tcw__dialogue')).toContain('max-height: 100%')
    expect(regle(Habit, '.rig-mc-dialogue')).not.toContain('max-height')
  })
})

// ------------------------------------------------------------------------------------------------ Les champs

/** La vue → combien de champs elle garde hors d'un bloc, et pourquoi. Un de plus, un de moins : la ligne se relit. */
const HORS_BLOC_PERMIS: Readonly<Record<string, readonly [nombre: number, raison: string]>> = {
  Application: [22, 'le cadre et l’accueil gardent leur agencement : recherche, réglages, pense-bête, échanges, tâche, éditions, enveloppes, une saisie guidée d’un champ'],
  EcranCommandesWeb: [16, 'agencement gardé par décision du plan : ses zones numérotées'],
  EcranJarvitel: [1, 'le motif facultatif d’un refus, dans la conversation'],
  EcranCoffreFort: [1, 'le coffre par défaut, dernier réglage du volet de critères'],
  EcranEtiquettes: [1, 'le jour de la planche : un critère de la barre'],
  EcranFicheClient: [1, 'la liste qui passe d’un client à l’autre'],
  EcranModelesCourriers: [2, 'une question de confirmation : changer le passage ici ou partout'],
  EcranRecherche: [1, 'le dépôt où joindre la pièce, dans la ligne trouvée'],
  EcranDemandes: [1, 'le nombre de lignes de la recherche d’une affaire'],
  EcranRequisitions: [1, 'les critères de la recherche, dans leur volet : la session les tient comme des saisies'],
  FormeAudience: [15, 'le volet de l’audience s’ouvre dans les colonnes de la liste (rig-listes.css)'],
  FormeEtat: [15, 'le volet des paramètres s’ouvre dans les colonnes de la liste (rig-listes.css)'],
  FormeFile: [15, 'les saisies de l’action, teintées en orange dans le volet de la liste (rig-listes.css)'],
}

const sources = import.meta.glob<string>(['../**/*.tsx', '!../**/*.test.tsx', '!../test/**'], { query: '?raw', import: 'default', eager: true })

describe('les champs à remplir', () => {
  it('chacun est dans un bloc, un tableau ou le volet de critères ; les exceptions disent pourquoi', () => {
    const lus = champsHorsBloc(sources)
    expect(Object.keys(sources).length).toBeGreaterThan(150)
    const nombres = (o: Readonly<Record<string, number>>) => Object.entries(o).sort(([a], [b]) => a.localeCompare(b)).map(([v, n]) => `${v} : ${n}`)
    expect(nombres(Object.fromEntries(Object.entries(lus).map(([v, c]) => [v, c.length]))), JSON.stringify(lus, null, 1))
      .toEqual(nombres(Object.fromEntries(Object.entries(HORS_BLOC_PERMIS).map(([v, [n]]) => [v, n]))))
  })

  const ecran = (corps: string, autour = '') => champsHorsBloc({ './EcranEssai.tsx': `${autour}\nexport function EcranEssai() { const [v, poser] = useBrouillon('essai', ''); ${corps} }` })
  const Champ = '<label>Nom<input value={v} onChange={(e) => poser(e.target.value)} /></label>'

  it('un champ posé à même l’écran est refusé, directement ou par une fonction', () => {
    expect(ecran(`return <div className="rig-proc__corps">${Champ}</div>`)).toEqual({ EcranEssai: ['EcranEssai : input'] })
    expect(ecran(`const champ = () => ${Champ}; return <div>{champ()}</div>`)).toEqual({ EcranEssai: ['EcranEssai : input'] })
    // Une vraie saisie ne se cache pas parmi les criteres.
    expect(ecran(`return <aside className="rig-criteres">${Champ}</aside>`)).toEqual({ EcranEssai: ['EcranEssai : input'] })
  })

  it('le même champ passe dans un bloc, un groupe de MosaiqueDe, un composant qui encadre ses enfants, un tableau', () => {
    expect(ecran(`return <Bloc titre="Identité" teinte="bleu">${Champ}</Bloc>`)).toEqual({})
    expect(ecran(`const champ = () => ${Champ}; return <MosaiqueDe groupes={[{ titre: 'Identité', champs: 1, contenu: champ() }]} />`)).toEqual({})
    expect(ecran(`return <Cadre>${Champ}</Cadre>`, 'function Cadre({ children }) { return <Bloc titre="Identité" teinte="bleu">{children}</Bloc> }')).toEqual({})
    expect(ecran(`return <table><tbody><tr><td>${Champ}</td></tr></tbody></table>`)).toEqual({})
  })
})

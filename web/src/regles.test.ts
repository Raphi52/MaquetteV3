// Regles de structure de web/src, verifiees sur les SOURCES (lues brutes par
// Vite). Elles tiennent ce que web/README.md promet aux lots suivants.

import { describe, expect, it } from 'vitest'

const sources = import.meta.glob<string>(['./**/*.ts', './**/*.tsx', '!./**/*.test.ts', '!./**/*.test.tsx', '!./test/**'], {
  query: '?raw',
  import: 'default',
  eager: true,
})

describe('regles de web/src', () => {
  it('lit bien les sources (garde-fou contre un glob vide)', () => {
    expect(Object.keys(sources)).toContain('./pont.ts')
    expect(Object.keys(sources).length).toBeGreaterThanOrEqual(6)
  })

  it('pont.ts est le SEUL fichier qui parle au C# (chrome.webview ; ni DotNet ni invokeMethodAsync, retires avec Blazor)', () => {
    const fautifs = Object.entries(sources)
      .filter(([chemin]) => chemin !== './pont.ts')
      .filter(([, texte]) => /\bchrome\??\.webview\b|\bpostMessage\b|\bDotNet\b|invokeMethodAsync/.test(texte))
      .map(([chemin]) => chemin)
    expect(fautifs).toEqual([])
  })

  it('pont.ts reste generique : aucun nom d\'ecran dedans', () => {
    expect(sources['./pont.ts']).not.toMatch(/\bEcran[A-Z]\w*/)
  })

  it('chaque ecran exporte un composant nomme comme son fichier (registre de iles.ts)', () => {
    for (const [chemin, texte] of Object.entries(sources)) {
      const m = /^\.\/(?:ecrans|composants)\/(\w+)\.tsx$/.exec(chemin)
      if (!m) continue
      expect(texte, chemin).toMatch(new RegExp(`export function ${m[1]}\\b`))
    }
  })

  it('chaque appel au pont vise un identifiant <NomEcran>.<Methode> de SON ecran', () => {
    for (const [chemin, texte] of Object.entries(sources)) {
      const m = /^\.\/ecrans\/(\w+)\.tsx$/.exec(chemin)
      if (!m) continue
      for (const appel of texte.matchAll(/appeler<[^>]*>\(\s*'([^']+)'/g)) {
        expect(appel[1], chemin).toMatch(new RegExp(`^${m[1]}\\.\\w+$`))
      }
    }
  })

  // « À SAISIR / À LIRE » partout (demande d'un agent de greffe, 15/12/2026, conv-2576 : « il reste des views ou ya pas la separation ») :
  // une valeur que personne ne peut changer se lit dans une tuile (ZoneLire, TuileLue : ecrans/formes/commun.tsx), jamais dans un champ
  // bloque, qui a l'air d'attendre une saisie. readOnly={condition} reste permis : le champ s'ouvre selon une autre saisie.
  it('aucun ecran ne montre une valeur a lire dans un champ bloque (readOnly sans condition)', () => {
    const fautifs = Object.entries(sources)
      .filter(([chemin]) => chemin.startsWith('./ecrans/'))
      .filter(([, texte]) => /\breadOnly\b(?!\s*[=:?}])/.test(texte.replace(/\/\*[\s\S]*?\*\/|\/\/[^\n]*/g, '')))
      .map(([chemin]) => chemin.replace(/^\.\/ecrans\/|\.tsx$/g, ''))
    expect(fautifs).toEqual([])
  })

  // « Dans toutes mes listes je dois pouvoir les filtrer et tout sélectionner » (plan-d19f5870, conv-2725, 18/12/2026). Un fichier qui
  // monte <ListeModerne> avec un tableau -- une <table> « rig-lm-table » écrite chez lui, ou la TableLignes des écrans générés
  // (ecrans/formes/commun.tsx) -- tient les deux :
  //   - un FILTRE rapide visible : `filtre` passé à <EnteteListe> ou <BarreListe>, chez lui ou dans l'écran qui l'importe
  //     (commandesWeb/Tableaux.tsx reçoit ses lignes déjà filtrées par la barre d'EcranCommandesWeb) ;
  //   - la SÉLECTION MULTIPLE : chaque <table> « rig-lm-table » porte <EnteteCase> (« Tout cocher », état partiel) et <CelluleCase>, chaque
  //     <TableLignes> reçoit `cases` ; la sélection est resserrée aux lignes affichées (useSelectionListe, ou useCocheesVisibles).
  describe('listes en tableau : filtrer et tout cocher', () => {
    it('la règle n\'est pas muette : elle signale un tableau sans « Tout cocher » et une liste sans filtre', () => {
      const fautif = `<ListeModerne><EnteteListe titre="x" /><table className="rig-table rig-lm-table" aria-label="Essai"><tbody /></table>
        <TableLignes d={d} lignes={l} ouvrir={(x) => <b />} /></ListeModerne>`
      expect(fautesDeListes({ './essai.tsx': fautif })).toEqual([
        'essai.tsx › Essai : manque <EnteteCase>, <CelluleCase>',
        'essai.tsx › TableLignes : manque cases',
        'essai.tsx : manque le filtre (`filtre` sur <EnteteListe> ou <BarreListe>, ici ou dans l\'écran qui l\'importe)',
        'essai.tsx : manque la sélection resserrée aux lignes affichées (useSelectionListe ou useCocheesVisibles)',
      ])
      const conforme = `const s = useSelectionListe(cles)
        <ListeModerne><EnteteListe titre="x" filtre={{ valeur, changer }} />
        <table className={\`rig-table rig-lm-table\`}><thead><tr><EnteteCase etat={s.etat} basculer={s.basculerToutes} /></tr></thead>
        <tbody><tr><CelluleCase cochee basculer={b} libelle="l" /></tr></tbody></table></ListeModerne>`
      expect(fautesDeListes({ './essai.tsx': conforme })).toEqual([])
      // Le filtre de l'écran qui AFFICHE le tableau compte ; celui d'un écran qui n'en affiche qu'un autre composant (ChoixMode), non.
      const enfant = `const s = useSelectionListe(c)
export function Tableau() { return <ListeModerne><table className="rig-table rig-lm-table"><thead><tr><EnteteCase /></tr></thead>
  <tbody><tr><CelluleCase /></tr></tbody></table></ListeModerne> }
export function Outil() { return <button /> }`
      expect(fautesDeListes({ './enfant.tsx': enfant, './parent.tsx': `import { Tableau } from './enfant'\n<BarreListe filtre={{ v }} /><Tableau />` }))
        .toEqual([])
      expect(fautesDeListes({ './enfant.tsx': enfant, './parent.tsx': `import { Outil } from './enfant'\n<EnteteListe filtre={{ v }} /><Outil />` }))
        .toEqual(['enfant.tsx : manque le filtre (`filtre` sur <EnteteListe> ou <BarreListe>, ici ou dans l\'écran qui l\'importe)'])
    })

    it('chaque liste en tableau se filtre et se coche en entier', () => {
      const tableaux = Object.entries(sources).flatMap(([chemin, texte]) => tableauxDe(texte).map((t) => `${chemin} › ${t.nom}`))
      // Garde-fou contre une détection vide (glob ou motif cassé) : 38 fichiers et 43 tableaux mesurés le 18/12/2026.
      expect(new Set(tableaux.map((t) => t.split(' › ')[0])).size).toBeGreaterThanOrEqual(35)
      expect(tableaux.length).toBeGreaterThanOrEqual(40)
      expect(fautesDeListes(sources)).toEqual([])
    })

    it('chaque exception nomme un tableau qui existe encore', () => {
      const tableaux = new Set(Object.entries(sources).flatMap(([chemin, texte]) =>
        tableauxDe(texte).map((t) => `${chemin.replace(/^\.\//, '')} › ${t.nom}`)))
      expect(Object.keys(ListesSansSelection).filter((cle) => !tableaux.has(cle))).toEqual([])
    })
  })
})

/**
 * Les tableaux de liste qui ne se cochent pas, par « fichier › nom du tableau » (son aria-label, ou « TableLignes »), et pourquoi. Un
 * fichier dont TOUS les tableaux sont ici n'a pas non plus de filtre à porter. Hors de cette liste, aucune exception : un écran neuf
 * qui monte une liste en tableau la rend filtrable et cochable.
 */
const ListesSansSelection: Record<string, string> = {
  'ecrans/formes/ObjetUniqueParLot.tsx › Résultat du lot':
    'compte rendu du lot qui vient de partir : une ligne par numéro envoyé et son résultat, rien à choisir ni à chercher',
  'ecrans/formes/SaisieParLot.tsx › Lignes du lot':
    'grille de saisie : chaque rangée se tape, se colle ou se retire (« Retirer ») ; la liste du greffe, dessous, se coche',
  'ecrans/formes/ReferentielParLot.tsx › .rig-eg-grille':
    'grille des lignes NEUVES à créer : chaque rangée se tape ou se retire (« Retirer ») ; les lignes du référentiel, dessus, se cochent',
  'ecrans/formes/FormeSaisie.tsx › TableLignes':
    'consultation sous le formulaire de création : une ligne rouvre les éditions de SA demande, aucun geste ne vise plusieurs lignes '
    + '(comme un TableauLu à choix unique, hors périmètre du plan-d19f5870) ; le mode « Par lot » (SaisieParLot) coche et filtre',
}

/** Le texte sans ses commentaires : un exemple en commentaire (ListeModerne.tsx) n'est pas un tableau. */
const sansCommentaires = (texte: string) => texte.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|\s)\/\/[^\n]*/g, '$1')

/** La balise ouvrante qui commence à `debut` (« <table …> », « <TableLignes … /> »), jusqu'à son « > » hors accolades. */
function balise(texte: string, debut: number): string {
  let profondeur = 0
  for (let k = debut + 1; k < texte.length; k++) {
    const c = texte[k]
    if (c === '{') profondeur++
    else if (c === '}') profondeur--
    else if (c === '>' && profondeur === 0) return texte.slice(debut, k + 1)
  }
  return texte.slice(debut)
}

/** Les attributs d'une balise, sans ce qui est entre accolades (« ouvrir={(l) => …} » ne donne que « ouvrir »). */
function attributs(b: string): Set<string> {
  let profondeur = 0
  let plat = ''
  for (const c of b) {
    if (c === '{') profondeur++
    if (profondeur === 0) plat += c
    if (c === '}') profondeur--
  }
  return new Set([...plat.matchAll(/\s([A-Za-z][\w-]*)=/g)].map((m) => m[1] ?? ''))
}

/** Les tableaux de liste d'un fichier qui monte <ListeModerne>, avec ce qui leur manque pour se cocher en entier. */
function tableauxDe(texte: string): { nom: string; manque: string[] }[] {
  const t = sansCommentaires(texte)
  if (!/<ListeModerne\b/.test(t)) return []
  const trouves: { nom: string; manque: string[] }[] = []
  let rang = 0
  for (const m of t.matchAll(/<table\b/g)) {
    const b = balise(t, m.index)
    if (!/\brig-lm-table\b/.test(b)) continue
    rang++
    const fin = t.indexOf('</table>', m.index)
    const corps = t.slice(m.index, fin < 0 ? undefined : fin)
    // Son nom : l'aria-label, sinon sa classe la plus précise (« .rig-eg-grille »), sinon son rang dans le fichier.
    const classe = (/className=\{?["'`]([^"'`]*)/.exec(b)?.[1] ?? '').split(/\s+/)
      .filter((c) => /^[\w-]+$/.test(c) && c !== 'rig-table' && c !== 'rig-lm-table').pop()
    trouves.push({
      nom: /aria-label="([^"]+)"/.exec(b)?.[1] ?? (classe ? `.${classe}` : `tableau ${rang}`),
      manque: ['EnteteCase', 'CelluleCase'].filter((c) => !new RegExp(`<${c}\\b`).test(corps)).map((c) => `<${c}>`),
    })
  }
  for (const m of t.matchAll(/<TableLignes\b/g)) {
    trouves.push({ nom: 'TableLignes', manque: attributs(balise(t, m.index)).has('cases') ? [] : ['cases'] })
  }
  return trouves
}

/** Le filtre rapide visible de la liste : `filtre` passé à <EnteteListe> ou <BarreListe>. */
function aUnFiltre(texte: string): boolean {
  const t = sansCommentaires(texte)
  return [...t.matchAll(/<(?:EnteteListe|BarreListe)\b/g)].some((m) => attributs(balise(t, m.index)).has('filtre'))
}

/** « ./ecrans/X.tsx » importe « ./commandesWeb/Tableaux » : « ./ecrans/commandesWeb/Tableaux ». */
function resoudre(depuis: string, vers: string): string {
  const parts = depuis.split('/').slice(0, -1)
  for (const p of vers.split('/')) {
    if (p === '..') parts.pop()
    else if (p !== '.') parts.push(p)
  }
  return parts.join('/')
}

/** Les fonctions d'un fichier dont le corps monte la liste (<ListeModerne>, une table « rig-lm-table », une <TableLignes>). */
function composantsALaListe(texte: string): Set<string> {
  const t = sansCommentaires(texte)
  const debuts = [...t.matchAll(/^(?:export\s+)?function\s+(\w+)/gm)]
  return new Set(debuts
    .filter((m, k) => /<ListeModerne\b|\brig-lm-table\b|<TableLignes\b/.test(t.slice(m.index, debuts[k + 1]?.index)))
    .map((m) => m[1] ?? ''))
}

/** Les fichiers qui AFFICHENT le composant de `chemin` qui porte la liste (« import { Tableau } from './commandesWeb/Tableaux' » puis
 *  « <Tableau … ») : importer un type, ou afficher un autre composant du fichier (ChoixMode de SaisieParLot), ne prête pas son filtre. */
function ecransQuiLeMontent(fichiers: Record<string, string>, chemin: string): string[] {
  const module = chemin.replace(/\.tsx?$/, '')
  const aLaListe = composantsALaListe(fichiers[chemin] ?? '')
  return Object.entries(fichiers).filter(([autre, source]) => {
    const t = sansCommentaires(source)
    return [...t.matchAll(/import\s+\{([^}]*)\}\s+from\s+'(\.[^']+)'/g)]
      .filter((m) => resoudre(autre, m[2] ?? '') === module)
      .flatMap((m) => (m[1] ?? '').split(','))
      .map((nom) => nom.trim())
      .filter((nom) => !nom.startsWith('type '))
      .map((nom) => nom.split(/\s+as\s+/).pop() ?? '')
      .some((nom) => aLaListe.has(nom) && new RegExp(`<${nom}\\b`).test(t))
  }).map(([, source]) => source)
}

function fautesDeListes(fichiers: Record<string, string>): string[] {
  const fautes: string[] = []
  for (const [chemin, texte] of Object.entries(fichiers)) {
    const court = chemin.replace(/^\.\//, '')
    const aCocher = tableauxDe(texte).filter((t) => !(`${court} › ${t.nom}` in ListesSansSelection))
    if (aCocher.length === 0) continue
    for (const t of aCocher) if (t.manque.length > 0) fautes.push(`${court} › ${t.nom} : manque ${t.manque.join(', ')}`)
    if (!aUnFiltre(texte) && !ecransQuiLeMontent(fichiers, chemin).some((source) => aUnFiltre(source))) {
      fautes.push(`${court} : manque le filtre (\`filtre\` sur <EnteteListe> ou <BarreListe>, ici ou dans l'écran qui l'importe)`)
    }
    if (!/\buse(?:SelectionListe|CocheesVisibles)\(/.test(sansCommentaires(texte))) {
      fautes.push(`${court} : manque la sélection resserrée aux lignes affichées (useSelectionListe ou useCocheesVisibles)`)
    }
  }
  return fautes
}

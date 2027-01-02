// @vitest-environment node
import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { it } from 'vitest'
import { accentuerTournures, Identifiants, textesSansAccent } from './test/sansAccent'

const depot = join(import.meta.dirname, '../..')
const lex = new Map<string, string[]>()
for (const l of readFileSync(join(depot, '.autowin-tmp/conv-3390/lexique.txt'), 'utf8').split('\n')) {
  const [k, , v] = l.split('\t')
  if (k && v) lex.set(k, [...v.matchAll(/\('([^']+)', (\d+)\)/g)].map((m) => m[1]!))
}
// Les formes à deux accentuations : le nom (ou le présent) l'emporte, le participe est choisi par la tournure.
const Choix: Record<string, string> = {
  entree: 'entrée', depassent: 'dépassent', acceptes: 'acceptés', abrege: 'abrégé', echap: 'échap', numerises: 'numérisés', comptabilite: 'comptabilité',
  peuplee: 'peuplée', repondu: 'répondu', repondue: 'répondue',
  cree: 'créé', depose: 'dépose', genere: 'généré', reserve: 'réserve', regle: 'règle', rejete: 'rejeté', repete: 'répète', protege: 'protège', execute: 'exécute', integre: 'intégré', libere: 'libéré', reclame: 'réclame', declare: 'déclare', mere: 'mère', pese: 'pèse', repond: 'répond', procede: 'procède', prefere: 'préfère', revele: 'révèle',
  cloture: 'clôture', controle: 'contrôle', controlee: 'contrôlée', controles: 'contrôles', crees: 'créés', deja: 'déjà', depasse: 'dépasse',
  depot: 'dépôt', depots: 'dépôts', different: 'différent', evenement: 'évènement', evenements: 'évènements', parametre: 'paramètre', parametres: 'paramètres',
  parametrage: 'paramétrage', parametrer: 'paramétrer', precedent: 'précédent', releve: 'relevé', reference: 'référence', prepare: 'prépare',
  apres: 'après', selectionnee: 'sélectionnée', interesse: 'intéressé', defini: 'défini', delibere: 'délibéré',
}
const accentuer = (mot: string, forme: string) => {
  const maj = mot[0] !== mot[0]!.toLowerCase()
  if (mot.length > 1 && mot === mot.toUpperCase()) return forme.toUpperCase()
  return maj ? forme[0]!.toUpperCase() + forme.slice(1) : forme
}

it('corrige', () => {
  const inconnus = new Set<string>()
  const journal: string[] = []
  const parFichier = new Map<string, ReturnType<typeof textesSansAccent>>()
  for (const t of textesSansAccent(depot)) parFichier.set(t.fichier, [...(parFichier.get(t.fichier) ?? []), t])
  for (const [fichier, textes] of parFichier) {
    let code = readFileSync(join(depot, fichier), 'utf8')
    for (const t of [...textes].sort((a, b) => b.debut - a.debut)) {
      const brut = code.slice(t.debut, t.fin)
      // Les trous d'interpolation et les chemins ne se touchent pas.
      const protege = fichier.endsWith('.cs') ? /(\{\{|\}\}|\{(?:[^{}"]|"[^"]*"|\{[^{}]*\})*\}|\S*(?:\\\\|[/_]|[.:](?=\p{L}{2}|\{))\S*|\\.)/gu : /(\S*(?:_|\/(?=\S*[_./])|[.:](?=\p{L}{2}|\{))\S*|\\.)/gu
      const morceaux = brut.split(new RegExp(`(${Identifiants.source}|${protege.source.slice(1, -1)})`, 'gu'))
      for (let r = 0; r < morceaux.length; r += 2) {
        let m = morceaux[r]!
        // Les participes d'abord : leur auxiliaire (« a ete signe ») se lit dans sa forme d'origine.
        for (const faute of [...t.fautes].sort((a, b) => Number(b.includes(' ')) - Number(a.includes(' ')))) {
          if (faute.startsWith('«')) continue
          if (faute.includes(' ')) {
            const mot = faute.split(' ').pop()!
            const bas = mot.toLowerCase()
            const base = bas.replace(/s$/, '')
            const connue = lex.get(bas)?.find((f) => /és?$/.test(f))
            const forme = connue ?? (lex.get(base)?.find((f) => f.endsWith('é')) ?? base.slice(0, -1) + 'é') + (bas.endsWith('s') ? 's' : '')
            const avant = faute.slice(0, -mot.length)
            m = m.replaceAll(new RegExp(`(${avant}(?:(?:pas|plus|déjà|bien|été|ete|jamais|encore|aussi)\\s+)*)${mot}(?![\\p{L}\\p{N}_'’-])`, 'gu'), (_x, a: string) => a + accentuer(mot, forme))
          } else {
            const bas = faute.toLowerCase()
            const formes = lex.get(bas)
            const forme = Choix[bas] ?? formes?.[0] ?? (/^(depose|delivre|detecte|detache|determine|developpe|echoue|edite|elimine|declenche|selectionne|verifie|ecarte|efface|evite|reglemente)/.test(bas) ? bas.replace('e', 'é') : undefined)
            if (!forme) { inconnus.add(bas); continue }
            m = m.replaceAll(new RegExp(`(?<![\\p{L}\\p{N}_])${faute}(?![\\p{L}\\p{N}_])`, 'gu'), accentuer(faute, forme))
          }
        }
        morceaux[r] = accentuerTournures(m)
      }
      const neuf = morceaux.join('')
      if (neuf !== brut) journal.push(`${fichier}\t${JSON.stringify(brut)}\t${JSON.stringify(neuf)}`)
      code = code.slice(0, t.debut) + neuf + code.slice(t.fin)
    }
    writeFileSync(join(depot, fichier), code)
  }
  writeFileSync(join(depot, '.autowin-tmp/conv-3390/journal.tsv'), journal.join('\n'))
  console.log('corrigés', journal.length, 'inconnus', [...inconnus].join(' '))
})

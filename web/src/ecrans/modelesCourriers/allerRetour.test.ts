// OUVRIR PUIS ENREGISTRER UN VRAI MODELE SANS Y TOUCHER NE CHANGE PAS LA LETTRE (conv-3072). Les modeles viennent de la base de dev, extraits par le banc
// tests/ModelesCourriersCheck (dossier de la variable RIGV3_MODELES : un corps par fichier, « <code>.html ») : ils portent des noms et des signatures de
// vraies personnes, ils ne sont donc jamais recopies dans le depot. Sans la variable (vitest seul), ce fichier ne joue que ses contre-epreuves.
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { ecrireModele, lireModele, reperesEntiers } from './modele'

const dossier = process.env.RIGV3_MODELES ?? ''
const fichiers = dossier && existsSync(dossier) ? readdirSync(dossier).filter((f) => f.endsWith('.html')) : []

const lire = (html: string) => new DOMParser().parseFromString(`<html><head></head><body>${html}</body></html>`, 'text/html').body

/** Ce qu'un aller-retour change (vide : rien) : le document que lit le navigateur, les champs dans leur ordre, les paragraphes. */
export function ecarts(source: string): string[] {
  const lu = lireModele(source)
  const sortie = ecrireModele(lu.corps, lu.jetons)
  const relu = lireModele(sortie)
  const e: string[] = []
  if (!lire(source).isEqualNode(lire(sortie))) e.push('document')
  if (lu.jetons.map((j) => j.brut).join('\n') !== relu.jetons.map((j) => j.brut).join('\n')) e.push('champs')
  if (lu.corps.querySelectorAll('p').length !== relu.corps.querySelectorAll('p').length) e.push('paragraphes')
  if (ecrireModele(relu.corps, relu.jetons) !== sortie) e.push('second passage')
  return e
}

/** Les paragraphes que l'ecran et le serveur ne numerotent pas pareil. Un paragraphe qui en contient un autre (cadre de Word) : son debut seulement. */
function rangs(source: string, serveur: string[]): string[] {
  const ps = Array.from(lire(source).querySelectorAll('p'))
  if (ps.length !== serveur.length) return [`${ps.length} paragraphes a l'ecran, ${serveur.length} au serveur`]
  const differents = ps.filter((p, i) => {
    const t = (p.textContent ?? '').replace(/[\s\p{Cc}]/gu, '')
    return p.querySelector('p') ? !t.startsWith(serveur[i]!) : t !== serveur[i]
  })
  return differents.length > 0 ? [`${differents.length} paragraphes au texte different`] : []
}

describe('aller-retour d’un modele', () => {
  it('garde les champs, les passages, les commentaires de Word et les entites', () => {
    const source = "<div class=WordSection1> <p class=MsoNormal style='tab-stops:right 411.1pt'><b><span style='font-family:\"Times\",serif'>{~ société & NI ~{¤ op ¤['le'] [DENO]¤}"
      + ' ~}</span></b>&nbsp;(VilleMin), 1500 € <![if !supportLists]>q<![endif]><!--[if gte vml 1]><v:shape>[x]</v:shape><![endif]--><o:p></o:p></p> [hors passage] %%SCEAU%%</div>'
    expect(ecarts(source)).toEqual([])
    const { jetons, corps } = lireModele(source)
    expect(jetons.map((j) => j.nom)).toEqual(['société & NI', 'op', "'le'", 'DENO', 'op', 'société & NI', 'VilleMin', 'SCEAU'])
    expect(reperesEntiers(corps, jetons)).toBe(true)
    expect(ecrireModele(corps, jetons)).toContain('{~ société & NI ~{¤ op ¤')
  })

  it.skipIf(fichiers.length === 0)('les vrais modeles du greffe ressortent tels quels', { timeout: 600_000 }, () => {
    // Le serveur numerote les paragraphes dans le TEXTE (Paragraphes, ModelesCourriers.cs), l'ecran dans le document : un passage commun ne designe le meme
    // paragraphe des deux cotes que si leurs rangs sont les memes. « paragraphes.json » : par modele, le texte de chacun, sans blancs, lu par le serveur.
    const serveur = JSON.parse(readFileSync(join(dossier, 'paragraphes.json'), 'utf8')) as Record<string, string[]>
    const bilan = fichiers.map((f) => {
      const source = readFileSync(join(dossier, f), 'utf8')
      return { f, e: [...ecarts(source), ...rangs(source, serveur[f.slice(0, -5)] ?? [])] }
    })
    const changes = bilan.filter((b) => b.e.length > 0)
    writeFileSync(join(dossier, 'aller-retour.txt'), `${fichiers.length} modeles, ${changes.length} changes\n${changes.map((c) => `${c.f} : ${c.e.join(', ')}`).join('\n')}`)
    expect(changes).toEqual([])
  })
})

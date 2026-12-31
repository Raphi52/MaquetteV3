// AUCUNE VUE SANS ICONE (conv-3290). Les titres se relisent la ou ils sont ecrits : le menu (Pont/MenuAccueil.cs), les ecrans generes
// (Pont/EcransGeneres/, leurs titres et leurs sections) et les intertitres des ecrans ecrits a la main. Un titre dont sujets.ts ne
// connait pas le sujet prendrait la feuille : il fait echouer ce test.

import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { BarreListe } from './BarreListe'
import { CartesChiffrees, ListeModerne, VuesListe } from './ListeModerne'
import { ThemeRig } from './ThemeRig'
import { objetDe } from './sujets'
import { Intitule, texteDe } from './Vignette'

afterEach(cleanup)

const racine = join(import.meta.dirname, '../../..')
const lire = (dossier: string, fin: string) => readdirSync(join(racine, dossier), { recursive: true, encoding: 'utf8' })
  .filter((f) => f.endsWith(fin) && !f.includes('.test.')).map((f) => [f.replace(/\\/g, '/'), readFileSync(join(racine, dossier, f), 'utf8')] as const)
const tous = (texte: string, motif: RegExp) => [...texte.matchAll(motif)].map((m) => m[1]!)
const sansSujet = (titres: string[]) => [...new Set(titres)].filter((t) => objetDe(t) === undefined)
const noms = (dans: ParentNode) => [...dans.querySelectorAll('img.rig-vignette')].map((i) => /([^/]+)\.webp$/.exec(i.getAttribute('src')!)![1])

describe('chaque titre a son dessin', () => {
  it('les entrees du menu', () => {
    const titres = tous(readFileSync(join(racine, 'Pont/MenuAccueil.cs'), 'utf8'), /new\("([^"]+)",\s*"[^"]*",\s*"[A-Z]/g)
    expect(titres.length).toBeGreaterThan(130)
    expect(sansSujet(titres)).toEqual([])
  })

  it('les ecrans generes et leurs sections', () => {
    const code = lire('Pont/EcransGeneres', '.cs').map(([, t]) => t).join('\n')
    const sections = tous(code, /\b(?:Marche|Section|new MarcheEcran)\("([^"]+)"/g)
    expect(sections.length).toBeGreaterThan(300)
    expect(sansSujet([...tous(code, /\bTitre\s*[:=]\s*"([^"]+)"/gi), ...sections])).toEqual([])
  })

  it('les intertitres des ecrans ecrits a la main', () => {
    const titres = lire('web/src', '.tsx').flatMap(([, t]) => tous(t, /<Intitule\b[^>]*>([^<{]*[a-zà-ÿ][^<{]*)</gi))
    expect(titres.length).toBeGreaterThan(110)
    expect(sansSujet(titres.map((t) => t.trim()))).toEqual([])
  })

  it('les blocs des ecrans ecrits a la main (MosaiqueDe) : leur titre, ou le sujet qu\'ils donnent', () => {
    const sujets = lire('web/src/ecrans', '.tsx').flatMap(([, t]) => [...t.matchAll(/\btitre: (['"])(.+?)\1(?:, sujet: '([^']+)')?, champs:/g)].map((m) => m[3] ?? m[2]!))
    expect(sujets.length).toBeGreaterThan(35)
    expect(sansSujet(sujets)).toEqual([])
  })

  it('un intertitre passe par Intitule : aucun n\'est ecrit sans son dessin', () => {
    // « Page 2 / 5 » compte les pages d'une image, ce n'est pas un titre ; le bouton d'un groupe de tuiles porte son propre signe.
    const nus = lire('web/src', '.tsx').flatMap(([f, t]) => tous(t, /<((?!Intitule\b)\w+)\s[^>]*className="rig-(?:kicker|zone__titre|palette__titre|suivi__titre|tcw__section)\b/g).map((b) => `${f} <${b}>`))
    expect(nus).toEqual(['accueil/Tuiles.tsx <button>', 'plan/Visionneuse.tsx <span>'])
  })
})

describe('le dessin', () => {
  it('dit le sujet du titre, le meme partout', () => {
    expect(['Dirigeants', 'Bénéficiaires effectifs', 'Facturation', 'Siège et établissement', 'Audiences', 'Date de dépôt', 'Pièces jointes', 'Kbis'].map(objetDe))
      .toEqual(['identite', 'dbe', 'injonctions', 'siege', 'audiences', 'das', 'trombone', 'certificat'])
    expect(objetDe('Xyz')).toBeUndefined()
  })

  it('precede le texte sans le changer, et ne se lit pas', () => {
    const { container, getByText } = render(<Intitule balise="h3" className="rig-kicker">Dates <b>2</b></Intitule>)
    const titre = container.querySelector('h3.rig-kicker')!
    expect([titre.textContent, titre.firstElementChild!.getAttribute('alt'), noms(titre)]).toEqual(['Dates 2', '', ['calendrier']])
    expect(getByText('Dates')).toBe(titre)
    expect(texteDe(<>Numéro {3} <i>de</i></>)).toContain('Numéro')
  })

  it('un nom propre laisse dire son sujet', () => {
    expect(noms(render(<Intitule sujet="Document">DUPONT</Intitule>).container)).toEqual(['pdf'])
  })

  it('la barre d\'une liste, ses compteurs et ses vues portent le leur', () => {
    const { container } = render(
      <ListeModerne>
        <BarreListe titre="Audiences" />
        <CartesChiffrees cartes={[{ cle: 'r', titre: 'En retard', valeur: 3 }]} />
        <VuesListe vues={[{ cle: 't', libelle: 'Toutes' }, { cle: 's', libelle: 'À signer', icone: <b>x</b> }]} active="t" choisir={() => {}} />
      </ListeModerne>)
    expect(noms(container)).toEqual(['audiences', 'delais', 'liste'])
  })

  it('les listes vides recoivent le leur par la feuille', async () => {
    render(<ThemeRig theme="clair" icones="vives" />)
    await expect.poll(() => document.documentElement.style.getPropertyValue('--rig-objet-vide')).toMatch(/^url\("http.*objets\/vives\/essai\.webp"\)$/)
  })
})

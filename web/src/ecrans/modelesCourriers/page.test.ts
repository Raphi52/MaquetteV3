// CE QUE LA FEUILLE LIT DES STYLES DE WORD (page.ts). La mise en page elle-meme demande un vrai navigateur : elle a ete comparee a 145 vraies lettres de RIG
// v2 (conv-3072, 22/12/2026 : meme nombre de pages pour 143, 99 % des mots a moins de 2 mm de leur place dans la lettre mediane).
import { describe, expect, it } from 'vitest'
import { creerFeuille, lireColonnes, lireGeometrie, lireTaquets, lireZones, mettreEnPage, reglesDuModele } from './page'

const Styles = `/* Style Definitions */ p.MsoNormal {margin:0cm; tab-stops:right 16.0cm;}
@page WordSection1 {size:595.3pt 841.9pt; margin:42.55pt 70.85pt 1.0cm 70.85pt; mso-header-margin:35.4pt; mso-footer-margin:17.85pt; mso-title-page:yes;
 mso-header:url("maquette_fichiers/header.html") h1; mso-footer:url("maquette_fichiers/header.html") f1; mso-first-header:url("maquette_fichiers/header.html") fh1;}
div.WordSection1 {page:WordSection1;}
@page WordSection2 {size:595.3pt 841.9pt; mso-columns:2 not-even 209.1pt 35.4pt 209.1pt;}
@page WordSection3 {mso-columns:1;}`

describe('les styles de Word que la feuille refait', () => {
  it('lit la page, ses marges et ses en-tetes : la premiere page a les siens', () => {
    const g = lireGeometrie(Styles)
    expect(g).toMatchObject({ largeur: 595.3, hauteur: 841.9, haut: 42.55, droite: 70.85, gauche: 70.85, entete: 35.4, pied: 17.85 })
    expect(g.bas).toBeCloseTo(28.35, 1)
    expect(g.premier).toEqual({ entete: 'fh1' })
    expect(g.suite).toEqual({ entete: 'h1', pied: 'f1' })
  })

  it('ne lit des colonnes que dans une section qui en a plusieurs', () => {
    expect(lireColonnes(Styles)).toEqual([{ classe: 'WordSection2', nombre: 2, ecart: 35.4 }])
    expect(lireColonnes('@page Section1 {mso-columns:3 even 20.0pt;}')).toEqual([{ classe: 'Section1', nombre: 3, ecart: 20 }])
  })

  it('lit les taquets, leur sens et leurs points de conduite, dans l’ordre', () => {
    expect(lireTaquets('right dotted 16.0cm left 63.8pt').map((t) => [Math.round(t.position), t.sens, t.conduite])).toEqual([[64, 'gauche', false], [454, 'droite', true]])
  })

  it('laisse au navigateur les regles qu’il sait lire, sans les pages de Word', () => {
    expect(reglesDuModele(Styles).replace(/\s+/g, ' ').trim()).toBe('p.MsoNormal {margin:0cm; tab-stops:right 16.0cm;} div.WordSection1 {;}')
  })

  it('lit une zone de texte, que son texte soit dans le dessin ou juste apres (Word recent)', () => {
    const forme = (boite: string) => `[if gte vml 1]><v:shape style='position:absolute;margin-left:266.2pt;margin-top:90.8pt;width:208.75pt;height:81pt;`
      + `mso-position-vertical-relative:text' stroked="f">${boite}</v:shape><![endif]`
    const [ancienne] = lireZones(forme('<v:textbox inset="2mm,0,0,0"><div>Adresse</div></v:textbox>'))
    expect(ancienne).toMatchObject({ flottante: true, texteApres: false, x: 266.2, y: 90.8, largeur: 208.75, trait: false, html: '<div>Adresse</div>' })
    const [recente] = lireZones(forme('<v:textbox inset="2mm,2mm,2mm,2mm"/>'))
    expect(recente).toMatchObject({ flottante: true, texteApres: true, largeur: 208.75 })
    // Une adresse posee sur la page, dans le tableau que Word ecrit pour les autres logiciels : seul son texte compte.
    const [page] = lireZones("[if gte vml 1]><v:shape style='position:absolute;margin-left:322.85pt;margin-top:141.75pt;width:257.4pt;height:113.1pt;"
      + "mso-position-horizontal-relative:page;mso-position-vertical-relative:page'><v:textbox><![if !mso]><table><tr><td><![endif]><div><p>12 rue</p></div>"
      + '<![if !mso]></td></tr></table><![endif]></v:textbox></v:shape><![endif]')
    expect(page).toMatchObject({ x: 322.85, y: 141.75, surPageX: true, surPageY: true, trait: true, html: '<div><p>12 rue</p></div>' })
    expect(lireZones('[if gte mso 9]><xml></xml><![endif]')).toEqual([])
  })

  it('ne touche ni au texte ni aux styles du modele : seuls des attributs data-rv-* s’ajoutent, et une seconde mise en page n’empile rien', () => {
    const hote = document.createElement('div')
    document.body.append(hote)
    const f = creerFeuille(hote, Styles)
    const corps = "<p class=\"MsoNormal\" style=\"mso-margin-top-alt:auto;text-align:justify\"><u style=\"text-decoration:none\">Un</u> texte</p>"
      + '<div class="WordSection2"><p>Une colonne</p><br style="mso-column-break-before:always"><p>L’autre</p></div>'
    f.corps.innerHTML = corps
    expect(mettreEnPage(f)).toBe(1)
    const regles = f.regles.sheet?.cssRules.length
    expect(f.corps.querySelectorAll('p')[2]!.hasAttribute('data-rv-colonne')).toBe(true)
    mettreEnPage(f)
    expect(f.regles.sheet?.cssRules.length).toBe(regles)
    expect(f.corps.innerHTML.replace(/ data-rv-[\w-]+="[^"]*"/g, '')).toBe(corps)
    hote.remove()
  })
})

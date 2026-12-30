// CE QUE LA FEUILLE LIT DES STYLES DE WORD (page.ts). La mise en page elle-meme demande un vrai navigateur : elle a ete comparee a 145 vraies lettres de RIG
// v2 (conv-3072, 22/12/2026 : meme nombre de pages pour 143, 99 % des mots a moins de 2 mm de leur place dans la lettre mediane).
import { describe, expect, it } from 'vitest'
import { creerFeuille, lireColonnes, lireGeometrie, lireTaquets, lireZones, mettreEnPage, poserEntete, reglesDuModele } from './page'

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

  // Les ecarts trouves le 30/12/2026 (conv-3317) contre 76 lettres imprimees par RIG v2.
  const monter = (corps: string, entete: string | null = null) => {
    const hote = document.createElement('div')
    document.body.append(hote)
    const f = creerFeuille(hote, Styles)
    f.corps.innerHTML = corps
    poserEntete(f, entete)
    mettreEnPage(f)
    return f
  }

  it('une cellule a la largeur que Word lui donne, marges interieures comprises : sinon le cadre des references passe sur l’adresse', () => {
    const f = monter('<table><tr><td style="width:241pt;padding:0cm 5.4pt 0cm 5.4pt">Références</td></tr></table>')
    expect(getComputedStyle(f.corps.querySelector('td')!).boxSizing).toBe('border-box')
  })

  it('l’espace « automatique » vaut 14 pt, sauf en tete du texte, et disparait entre paragraphes serres du meme style', () => {
    const auto = 'mso-margin-top-alt:auto;mso-margin-bottom-alt:auto'
    const f = monter(`<p class="MsoNormalCxSpMiddle" style="${auto};mso-add-space:auto">Titre</p><p class="MsoNormalCxSpMiddle" style="${auto};mso-add-space:auto">Suite</p>`
      + `<p class="MsoNormal">Madame</p><p class="MsoNormal" style="${auto}">Texte</p>`)
    const lus = Array.from(f.corps.querySelectorAll('p')).map((p) => [p.getAttribute('data-rv-haut'), p.getAttribute('data-rv-bas')])
    expect(lus).toEqual([['0', '0'], ['0', '0'], ['0', null], ['14', '14']])
  })

  it('un morceau « text-decoration:none » dans un <u> n’est pas souligne : pas de tiret sur les lignes vides', () => {
    const f = monter('<p><u><span><span style="text-decoration:none">&nbsp;</span></span></u></p><p><u><span>Article</span></u></p>')
    expect(Array.from(f.corps.querySelectorAll('u')).map((u) => u.getAttribute('data-rv-trait'))).toEqual(['sans', null])
  })

  it('numerote les pages de l’en-tete au lieu de garder le compte que Word y a laisse', () => {
    const page = "<!--[if supportFields]><span><span style='mso-element:field-begin'></span>PAGE<span> </span>\\* Arabic<span style='mso-element:field-separator'></span></span><![endif]-->"
      + "<span>9</span><!--[if supportFields]><span style='mso-element:field-end'></span><![endif]-->"
    const f = monter('<p>Texte</p>', `<div id="fh1"><p>${page}/<span style='mso-field-code:"NUMPAGES \\* Arabic"'><span>9</span></span> suite 9</p></div>`)
    expect(f.lettre.querySelector('.rv-marge')!.textContent).toBe('1/1 suite 9')
  })

  it('le cadre d’un paragraphe se trace dans les marges : son texte garde sa largeur', () => {
    const f = monter('<div style="mso-element:para-border-div;border:1pt solid black;padding:1pt 4pt 1pt 4pt"><p>Important</p></div>')
    expect(f.corps.querySelector('div')!.hasAttribute('data-rv-encadre')).toBe(true)
  })

  it('une zone de texte dont le dessin ne dit rien a son texte juste apres', () => {
    const [z] = lireZones("[if gte vml 1]><v:shape type=\"#_x0000_t202\" style='position:absolute;margin-left:-2.45pt;width:530.55pt;height:45.65pt' filled=\"f\"><v:path arrowok=\"t\"/></v:shape><![endif]")
    expect(z).toMatchObject({ texteApres: true, largeur: 530.55, trait: true })
  })
})

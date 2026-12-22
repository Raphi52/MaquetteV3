import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranModelesCourriers } from './EcranModelesCourriers'
import { ecrireModele, lireModele, lireValeurs, passageA, poserValeurs, reperesEntiers } from './modelesCourriers/modele'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => {
  cleanup()
  retirerFauxPont()
  vi.restoreAllMocks()
  document.body.classList.remove('rig-mc-imprime')
})

// Un modele d'essai, bati comme ceux de RIG v2 (page web de Word), aux noms inventes.
const Styles = `<!-- /* Page Definitions */ @page WordSection1 {size:595.3pt 841.9pt; margin:55.15pt 70.85pt 70.85pt 2.0cm; mso-header-margin:0cm; mso-title-page:yes;
  mso-header:url("maquette_fichiers/header.html") h1; mso-first-header:url("maquette_fichiers/header.html") fh1;}
  div.WordSection1 {page:WordSection1;} p.MsoNormal {margin:0cm; font-size:12.0pt;} p.MsoHeader {tab-stops:center 8.0cm right 16.0cm;} -->`
const Corps = '<div class=WordSection1>'
  + '<p class=MsoNormal>(VilleMin), le (Date)</p>'
  + "<p class=MsoNormal style='mso-pagination:none'><b>Objet : {~ exercice ~{¤ OPE ¤['clos le'] [DATE_CLOTURE]¤} ~}</b></p>"
  + '<p class=MsoNormal>Madame, Monsieur,</p>'
  + '<p class=MsoNormal>Votre société n’a pas déposé ses comptes.</p>'
  + '<p class=MsoNormal>{~ mandataire ~{¤ nom ¤Copie à [NOM_MANDATAIRE]¤}~}</p>'
  + '<p class=MsoNormal>Veuillez agréer, Madame, Monsieur, nos salutations distinguées.</p>'
  + '</div>'

/** Le serveur, en petit : il remplit la lettre comme la fusion de RIG v2 (un dossier a deux exercices et sans mandataire). */
function remplir(corps: string, dossier: string) {
  const champs: Record<string, string> = { "'clos le'": 'Exercice clos le', DATE_CLOTURE: dossier === 'E11' ? '' : '31/12/2025' }
  return corps
    .replace(/\{~ (\w+) ~([\s\S]*?)~\}/g, (_, etape: string, contenu: string) => (etape === 'mandataire' ? ''
      : contenu.replace(/\{¤ (\w+) ¤([\s\S]*?)¤\}/g, (__, _op: string, c: string) => c.replace(/\[([^\]<>]+)\]/g, (___, u: string) => champs[u] ?? ''))))
    .replace(/\(VilleMin\)/g, 'Grenoble').replace(/\(Date\)/g, '22/12/2026')
}

const dossiers = [
  { cle: 'E10', libelle: 'ATELIERS DUPONT', demande: 'D1', le: '2026-11-23T09:00:00' },
  { cle: 'E11', libelle: 'BOULANGERIE MARTIN', demande: 'D2', le: '2026-11-20T09:00:00' },
]
const modele = (plus: object = {}) => ({
  code: 'RELANCE', libelle: 'Relance des comptes', styles: Styles, corps: Corps, version: 1, derniere: 1,
  versions: [{ numero: 1, auteur: 'RIG v2', le: null, resume: 'le modèle repris de RIG v2' }],
  images: [], fusion: [{ nom: 'SCEAU', donnees: 'data:image/gif;base64,R0lGODlhAQABAAAAACw=' }], dossiers, peutModifier: true, ...plus,
})
const liste = [
  { code: 'RELANCE', libelle: 'Relance des comptes', editions: 22, version: 1, modifieLe: null },
  { code: 'KBIS_ENVOI', libelle: 'Lettre d’envoi du Kbis', editions: 3, version: 2, modifieLe: '2026-12-01T10:00:00' },
]

function installer(plus: Record<string, (...a: never[]) => unknown> = {}, m = modele()) {
  return installerFauxPont({
    'EcranModelesCourriers.Ouvrir': () => ({ mode: 'serveur', message: null, modeles: liste }),
    'EcranModelesCourriers.Modele': (code: string) => ({ message: null, modele: { ...m, code } }),
    'EcranModelesCourriers.Passages': () => [{ paragraphe: 5, modeles: 179 }],
    'EcranModelesCourriers.Remplir': (_code: string, corps: string | null, cles: string[]) => ({
      message: null,
      lettres: (cles.length > 0 ? cles : ['']).map((dossier) => ({
        dossier, motif: null, corps: dossier === '' ? (corps ?? Corps).replace('(VilleMin)', 'Grenoble') : remplir(corps ?? Corps, dossier), entete: null, images: [],
        champs: [{ etape: 'exercice', operation: 'OPE', ult: 'DATE_CLOTURE', valeur: '31/12/2025' }, { etape: 'societe', operation: 'identite', ult: 'DENO', valeur: 'ATELIERS DUPONT' }],
      })),
    }),
    ...plus,
  } as never)
}

const lettre = () => screen.getByRole('textbox', { name: 'Texte de la lettre' })
/** Le dossier qui remplit la lettre : la ligne allumée de la carte « Essai ». */
const dossierOuvert = () => screen.getByRole('list', { name: 'Dossiers de la lettre' }).querySelector('[aria-current="true"]')?.textContent
/** Le texte que la feuille montre : sans ce que le dossier ne remplit pas. */
const visible = () => {
  const c = lettre().cloneNode(true) as HTMLElement
  c.querySelectorAll('[data-rv-absent]').forEach((e) => e.remove())
  return [...c.querySelectorAll('p, li')].map((p) => (p.textContent ?? '').trim())
}
const monter = async (...a: Parameters<typeof installer>) => {
  const pont = installer(...a)
  render(<EcranModelesCourriers />)
  await waitFor(() => expect(visible()[0]).toBe('Grenoble, le 22/12/2026'))
  return pont
}
function curseur(noeud: Node, decalage: number, fin?: [Node, number]) {
  const r = document.createRange()
  r.setStart(noeud, decalage)
  if (fin) r.setEnd(fin[0], fin[1])
  else r.collapse(true)
  const s = document.getSelection()!
  s.removeAllRanges()
  s.addRange(r)
}
const paragraphe = (n: number) => lettre().querySelectorAll('p')[n]!
/** Ecrit comme le navigateur : le document change, puis « input ». */
const ecrire = (n: number, texte: string) => {
  const p = paragraphe(n)
  curseur(p.firstChild!, 0)
  p.firstChild!.nodeValue = texte
  fireEvent.input(lettre())
}
const taper = (data: string) => fireEvent(lettre(), new InputEvent('beforeinput', { inputType: 'insertText', data, bubbles: true, cancelable: true }))
const enregistre = (pont: { appels: ReturnType<typeof vi.fn> }) => pont.appels.mock.calls.filter((c) => c[0] === 'EcranModelesCourriers.Enregistrer').map((c) => c[1] as {
  code: string; base: number; corps: string; resume: string; communs: { paragraphe: number; html: string }[]
})

describe('modelesCourriers/modele', () => {
  it('les valeurs du dossier entrent dans les pastilles, et un passage sans données disparaît de la feuille', () => {
    const { corps, jetons } = lireModele(Corps)
    poserValeurs(corps, jetons, lireValeurs(remplir(ecrireModele(corps, jetons, 'remplir'), 'E10')))
    const absents = [...corps.querySelectorAll('[data-rv-absent]')].map((e) => e.textContent).join('|')
    expect(absents).toContain('Copie à')
    expect(corps.querySelector('b')!.textContent).toBe('Objet : Exercice clos le 31/12/2025 ')
    // Rien de tout cela ne s'ecrit : le modele ressort tel quel, ses champs compris.
    expect(lireModele(ecrireModele(corps, jetons)).jetons.map((j) => j.brut)).toEqual(lireModele(Corps).jetons.map((j) => j.brut))
    expect(ecrireModele(corps, jetons)).not.toMatch(/data-rv|rv-|contenteditable/)
  })

  it('un signe de la fusion tapé dans le texte s’écrit sans casser la lettre', () => {
    const { corps, jetons } = lireModele('<p>{~ e ~{¤ o ¤ici [X]¤}~}</p>')
    corps.querySelector('p')!.insertBefore(document.createTextNode('~ µ [sic] '), corps.querySelectorAll('[data-rv-j]')[2]!)
    const ecrit = ecrireModele(corps, jetons)
    expect(ecrit).toContain('&#126; &#181; &#91;sic&#93; [X]')
    expect(lireModele(ecrit).jetons.map((j) => j.nom)).toEqual(['e', 'o', 'X', 'o', 'e'])
    expect(corps.textContent).toContain('~ µ [sic]')
  })

  it('dit dans quel passage on se trouve, et si un passage est resté entier', () => {
    const { corps, jetons } = lireModele(Corps)
    const r = document.createRange()
    r.setStartAfter(corps.querySelector('.rv-champ')!)
    expect(passageA(corps, jetons, r)).toEqual({ etape: 'exercice', operation: 'OPE' })
    r.selectNodeContents(corps.querySelectorAll('p')[2]!)
    expect(passageA(corps, jetons, r)).toEqual({})
    expect(reperesEntiers(corps, jetons)).toBe(true)
    corps.querySelector('.rv-repere')!.remove()
    expect(reperesEntiers(corps, jetons)).toBe(false)
  })
})

describe('EcranModelesCourriers', () => {
  it('ouvre le modèle le plus utilisé, rempli avec le dernier vrai courrier', async () => {
    await monter()
    expect(visible()).toEqual(['Grenoble, le 22/12/2026', 'Objet : Exercice clos le 31/12/2025', 'Madame, Monsieur,', 'Votre société n’a pas déposé ses comptes.', '',
      'Veuillez agréer, Madame, Monsieur, nos salutations distinguées.'])
    expect(dossierOuvert()).toContain('ATELIERS DUPONT')
    expect(screen.getByRole('button', { name: 'Enregistrer…' })).toHaveProperty('disabled', true)
  })

  it('la recherche ouvre les modèles trouvés ; Entrée prend le premier, Échap referme sans fermer l’onglet', async () => {
    const pont = await monter(), champ = screen.getByRole('searchbox', { name: 'Chercher un modèle' })
    const l = (nom: string) => within(screen.getByRole('list', { name: nom })).getAllByRole('button').map((b) => b.textContent)
    expect(l('Modèles les plus envoyés')).toEqual(['Relance des comptesRELANCE · 22 courriers', 'Lettre d’envoi du Kbisv2KBIS_ENVOI · 3 courriers'])
    expect(screen.queryByRole('list', { name: 'Modèles trouvés' })).toBeNull()
    fireEvent.change(champ, { target: { value: 'kbis' } })
    expect(l('Modèles trouvés')).toEqual(['Lettre d’envoi du Kbisv2KBIS_ENVOI · 3 courriers'])
    // La carte garde les plus envoyés : la recherche a sa propre place.
    expect(l('Modèles les plus envoyés')).toHaveLength(2)
    expect(fireEvent.keyDown(champ, { key: 'Escape' })).toBe(false)
    expect(screen.queryByRole('list', { name: 'Modèles trouvés' })).toBeNull()
    fireEvent.change(champ, { target: { value: 'xyz' } })
    expect(screen.getByRole('group', { name: 'Modèles trouvés' }).textContent).toContain('Aucun modèle ne correspond.')
    fireEvent.change(champ, { target: { value: 'envoi kbis' } })
    fireEvent.keyDown(champ, { key: 'Enter' })
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranModelesCourriers.Modele', 'KBIS_ENVOI', null))
    expect(screen.queryByRole('list', { name: 'Modèles trouvés' })).toBeNull()
  })

  it('la barre du bas compte chaque famille ; un clic garde son volet ouvert, un modèle s’y ouvre, et celle de la lettre est allumée', async () => {
    const pont = await monter(), barre = within(screen.getByRole('navigation', { name: 'Familles de modèles' }))
    expect(barre.getAllByRole('button').map((b) => b.textContent)).toEqual(['0Certificats', '0Convocations', '0Notifications', '0Ordonnances', '0Injonctions de payer',
      '0Publicités', '1Comptes annuels', '0Bénéficiaires', '0Fiches et étiquettes', '1Lettres'])
    const famille = (nom: RegExp) => barre.getByRole('button', { name: nom })
    expect([famille(/Comptes/).getAttribute('aria-current'), famille(/Lettres$/).getAttribute('aria-current')]).toEqual(['true', 'false'])
    // Une famille vide ne s’ouvre pas.
    expect(famille(/Certificats/)).toHaveProperty('disabled', true)
    fireEvent.click(famille(/Lettres$/))
    expect(famille(/Lettres$/).getAttribute('aria-expanded')).toBe('true')
    expect(fireEvent.keyDown(famille(/Lettres$/), { key: 'Escape' })).toBe(false)
    expect(barre.queryByRole('group')).toBeNull()
    fireEvent.click(famille(/Lettres$/))
    fireEvent.pointerDown(lettre())
    expect(barre.queryByRole('group')).toBeNull()
    fireEvent.click(famille(/Lettres$/))
    fireEvent.click(within(barre.getByRole('group', { name: 'Lettres' })).getByRole('button', { name: /Lettre d’envoi/ }))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranModelesCourriers.Modele', 'KBIS_ENVOI', null))
    expect(barre.queryByRole('group')).toBeNull()
  })

  it('la souris ouvre le volet d’une famille après un temps d’arrêt, et il se referme quand elle s’en va', async () => {
    await monter()
    const nav = screen.getByRole('navigation', { name: 'Familles de modèles' }), barre = within(nav), bouton = barre.getByRole('button', { name: /Comptes/ })
    vi.useFakeTimers()
    try {
      const passer = (ms: number) => act(() => { vi.advanceTimersByTime(ms) })
      fireEvent.pointerMove(bouton, { clientX: 5, clientY: 5 })
      passer(60)
      expect(barre.queryByRole('group')).toBeNull()
      passer(60)
      expect(barre.getByRole('group', { name: 'Comptes annuels' })).toBeTruthy()
      fireEvent.pointerLeave(nav)
      passer(200)
      expect(barre.queryByRole('group')).not.toBeNull()
      passer(200)
      expect(barre.queryByRole('group')).toBeNull()
      // Au clavier : la flèche entre dans la liste.
      fireEvent.click(bouton)
      fireEvent.keyDown(bouton, { key: 'ArrowUp' })
      expect(document.activeElement!.textContent).toContain('Relance des comptes')
    } finally { vi.useRealTimers() }
  })

  it('les vrais dossiers sont dans la carte « Essai » : un clic remplit la lettre avec un autre', async () => {
    const pont = await monter()
    fireEvent.click(within(screen.getByRole('list', { name: 'Dossiers de la lettre' })).getByRole('button', { name: /BOULANGERIE MARTIN/ }))
    expect(dossierOuvert()).toContain('BOULANGERIE MARTIN')
    await waitFor(() => expect(pont.appels.mock.calls.some((c) => c[0] === 'EcranModelesCourriers.Remplir' && String(c[3]) === 'E11')).toBe(true))
  })

  it('un message se ferme, et rien d’autre ne l’efface', async () => {
    await monter({ 'EcranModelesCourriers.Pdf': () => null })
    fireEvent.click(screen.getByRole('button', { name: 'Aperçu PDF' }))
    await screen.findByText('L’aperçu PDF n’a pas pu être fabriqué.')
    fireEvent.click(screen.getByRole('button', { name: 'Fermer ce message' }))
    expect(screen.queryByText('L’aperçu PDF n’a pas pu être fabriqué.')).toBeNull()
  })

  it('enregistre le texte du modèle, champs compris, avec sa version de départ', async () => {
    const pont = await monter({ 'EcranModelesCourriers.Enregistrer': () => ({ ok: true, message: 'Version 2 enregistrée.', version: { numero: 2, autresModeles: [] } }) })
    ecrire(3, 'Vous n’avez pas déposé vos comptes.')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Enregistrer…' })).toHaveProperty('disabled', false))
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer…' }))
    expect(screen.getByRole('dialog', { name: 'Enregistrer une version' }).textContent).toContain('Version 2 : 1 paragraphe modifié.')
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer la version 2' }))
    await screen.findByText('Version 2 enregistrée.')
    const [s] = enregistre(pont)
    expect(s).toMatchObject({ code: 'RELANCE', base: 1, resume: '1 paragraphe modifié', communs: [] })
    expect(s!.corps).toBe(Corps.replace('Votre société n’a pas déposé ses comptes.', 'Vous n’avez pas déposé vos comptes.')
      .replace(/class=(\w+)/g, 'class="$1"').replace("style='mso-pagination:none'", 'style="mso-pagination:none"'))
  })

  it('une version rétablie s’enregistre comme une version neuve, qui dit d’où elle vient', async () => {
    const ancienne = Corps.replace('n’a pas déposé ses comptes', 'doit déposer ses comptes')
    const versions = [{ numero: 1, auteur: 'RIG v2', le: null, resume: 'le modèle repris de RIG v2' }, { numero: 2, auteur: 'Agent TEST', le: '2026-12-20T10:00:00', resume: '1 paragraphe modifié' }]
    const pont = await monter({
      'EcranModelesCourriers.Modele': (_: string, v: number | null) => ({ message: null, modele: modele({ version: v ?? 2, derniere: 2, versions, corps: v === 1 ? ancienne : Corps }) }),
      'EcranModelesCourriers.Enregistrer': () => ({ ok: true, message: 'Version 3 enregistrée.', version: { numero: 3, autresModeles: [] } }),
    })
    fireEvent.click(within(screen.getByRole('list', { name: 'Versions de la lettre' })).getByRole('button', { name: 'Rétablir la version 1' }))
    await waitFor(() => expect(visible().join('|')).toContain('doit déposer ses comptes'))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Enregistrer…' })).toHaveProperty('disabled', false))
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer…' }))
    expect(screen.getByRole('dialog').textContent).toContain('Version 3 : version 1 rétablie.')
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer la version 3' }))
    await screen.findByText('Version 3 enregistrée.')
    expect(enregistre(pont)[0]).toMatchObject({ base: 2, resume: 'version 1 rétablie' })
  })

  it('un passage commun modifié : l’agent dit où le changer avant d’enregistrer', async () => {
    const pont = await monter({ 'EcranModelesCourriers.Enregistrer': () => ({ ok: true, message: 'ok', version: { numero: 2, autresModeles: ['A'] } }) })
    ecrire(5, 'Veuillez agréer nos salutations les meilleures.')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Enregistrer…' })).toHaveProperty('disabled', false))
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer…' }))
    const bouton = screen.getByRole('button', { name: 'Enregistrer la version 2' })
    expect(screen.getByRole('dialog').textContent).toContain('179 modèles')
    expect(bouton).toHaveProperty('disabled', true)
    fireEvent.click(screen.getByRole('radio', { name: /tous les/ }))
    fireEvent.click(bouton)
    await waitFor(() => expect(enregistre(pont)).toHaveLength(1))
    expect(enregistre(pont)[0]!.communs).toEqual([{ paragraphe: 5, html: 'Veuillez agréer nos salutations les meilleures.' }])
  })

  it('un refus du serveur garde la saisie', async () => {
    await monter({ 'EcranModelesCourriers.Enregistrer': () => ({ ok: false, message: 'Rien n’est enregistré : refusé.', version: null }) })
    ecrire(3, 'Texte neuf.')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Enregistrer…' })).toHaveProperty('disabled', false))
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer…' }))
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer la version 2' }))
    await screen.findByText('Rien n’est enregistré : refusé.')
    expect(visible()[3]).toBe('Texte neuf.')
  })

  it('« { » ouvre la liste, qui se filtre par la valeur ; le champ posé porte le passage qui le remplit', async () => {
    const pont = await monter({ 'EcranModelesCourriers.Enregistrer': () => ({ ok: true, message: 'ok', version: { numero: 2, autresModeles: [] } }) })
    curseur(paragraphe(2).firstChild!, 0)
    expect(taper('{')).toBe(false)
    for (const c of 'dupont') expect(taper(c)).toBe(false)
    // « Entrée » tout de suite, avant que la liste filtree ne soit dessinee : c'est bien le champ filtre qui se pose.
    fireEvent.keyDown(lettre(), { key: 'Enter' })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Enregistrer…' })).toHaveProperty('disabled', false))
    expect(screen.queryByRole('listbox')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer…' }))
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer la version 2' }))
    await waitFor(() => expect(enregistre(pont)).toHaveLength(1))
    expect(enregistre(pont)[0]!.corps).toContain('{~ societe ~{¤ identite ¤[DENO]¤}~}Madame, Monsieur,')
  })

  it('le sceau du greffe se pose comme un champ', async () => {
    await monter()
    curseur(paragraphe(5).firstChild!, 0)
    taper('{')
    for (const c of 'sceau') taper(c)
    fireEvent.click(await screen.findByRole('option', { name: /SCEAU/ }))
    await waitFor(() => expect(paragraphe(5).querySelector('.rv-image')).not.toBeNull())
  })

  it('dans un passage rempli par une autre donnée, le champ est refusé', async () => {
    await monter()
    const pastille = paragraphe(1).querySelector('.rv-champ')!
    curseur(pastille.nextSibling!, 0)
    taper('{')
    for (const c of 'deno') taper(c)
    fireEvent.click(await screen.findByRole('option', { name: /DENO/ }))
    await screen.findByText(/dans un passage rempli par « OPE »/)
    expect(visible()[1]).toBe('Objet : Exercice clos le 31/12/2025')
  })

  it('supprimer le début d’un passage sans sa fin est annulé', async () => {
    await monter()
    paragraphe(1).querySelector('.rv-repere')!.remove()
    fireEvent.input(lettre())
    await screen.findByText(/Ce geste aurait coupé en deux/)
    expect(paragraphe(1).querySelectorAll('.rv-repere')).toHaveLength(4)
  })

  it('les listes : deux paragraphes en puces, puis de nouveau en paragraphes ; annuler et refaire', async () => {
    await monter()
    const choisir = () => { const b = [...lettre().querySelectorAll('p, li')]; curseur(b[2]!.firstChild!, 0, [b[3]!.firstChild!, 4]) }
    choisir()
    fireEvent.click(screen.getByRole('button', { name: 'Liste à puces' }))
    expect([...lettre().querySelectorAll('ul > li')].map((l) => l.textContent)).toEqual(['Madame, Monsieur,', 'Votre société n’a pas déposé ses comptes.'])
    fireEvent.click(screen.getByRole('button', { name: 'Annuler (Ctrl+Z)' }))
    expect(lettre().querySelector('ul')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Refaire (Ctrl+Y)' }))
    expect(lettre().querySelectorAll('ul > li')).toHaveLength(2)
    choisir()
    fireEvent.click(screen.getByRole('button', { name: 'Liste à puces' }))
    expect(lettre().querySelector('ul, li')).toBeNull()
    expect(visible()).toHaveLength(6)
  })

  it('l’essai signale le champ vide d’un vrai dossier', async () => {
    await monter()
    fireEvent.click(screen.getByRole('button', { name: 'Essayer sur 2 vrais courriers' }))
    await screen.findByText('Correcte')
    expect(screen.getByRole('region', { name: 'Essai' }).textContent).toMatch(/1 correcte.*1 à revoir/)
    const resultats = screen.getByRole('list', { name: 'Dossiers de la lettre' })
    expect(within(resultats).getByRole('button', { name: /BOULANGERIE MARTIN/ }).textContent).toContain('« DATE_CLOTURE » est vide dans ce dossier')
    expect(within(resultats).getByRole('button', { name: /ATELIERS DUPONT/ }).textContent).toContain('Correcte')
  })

  it('sans le droit MAQUETTE, la lettre se lit sans se modifier', async () => {
    await monter({}, modele({ peutModifier: false }))
    expect(screen.getByText('Lecture seule')).toBeTruthy()
    expect(lettre().getAttribute('contenteditable')).toBe('false')
    expect(screen.getByRole('button', { name: 'Gras (Ctrl+B)' })).toHaveProperty('disabled', true)
  })

  it('changer de modèle avec des changements non enregistrés demande d’abord', async () => {
    const pont = await monter()
    ecrire(3, 'Texte neuf.')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Enregistrer…' })).toHaveProperty('disabled', false))
    fireEvent.click(within(screen.getByRole('list', { name: 'Modèles les plus envoyés' })).getByRole('button', { name: /Lettre d’envoi/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Rester sur ce courrier' }))
    expect(pont.appels).not.toHaveBeenCalledWith('EcranModelesCourriers.Modele', 'KBIS_ENVOI', null)
    expect(visible()[3]).toBe('Texte neuf.')
  })

  it('l’aperçu PDF imprime la lettre remplie, seule, le temps de l’impression', async () => {
    let pendant = ''
    const pont = await monter({
      'EcranModelesCourriers.Pdf': () => {
        pendant = document.body.classList.contains('rig-mc-imprime') ? document.body.querySelector(':scope > .rig-mc-impression .rv-corps')!.textContent ?? '' : ''
        return 'C:\\Temp\\courrier-RELANCE-10.pdf'
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Aperçu PDF' }))
    await screen.findByText(/Aperçu PDF ouvert \(courrier-RELANCE-10\.pdf\)/)
    expect(pendant).toContain('Exercice clos le 31/12/2025')
    expect(pendant).not.toMatch(/\{~|¤|Copie à/)
    expect(document.body.classList.contains('rig-mc-imprime')).toBe(false)
    expect(pont.appels).toHaveBeenCalledWith('EcranModelesCourriers.Pdf', 'RELANCE-E10', true)
  })

  // Un courrier cree ici : le serveur le range, la liste le montre en tete, et il se remplit avec un dossier du greffe.
  const neuf = { code: 'V3_RAPPEL', libelle: 'Rappel des pièces', editions: 0, version: 1, modifieLe: '2026-12-22T15:00:00', entite: 'DOSSIER_RCS' }
  const avecNeuf = () => {
    let cree = false
    let retire = false
    return installer({
      'EcranModelesCourriers.Ouvrir': () => ({ mode: 'serveur', message: null, modeles: cree ? [{ ...neuf, retire }, ...liste] : liste }),
      'EcranModelesCourriers.Modele': (code: string) => ({ message: null, modele: code === 'V3_RAPPEL'
        ? modele({ ...neuf, dossiers: [{ cle: 'D7', libelle: 'SOCIÉTÉ LEROY', demande: '2024B00063', le: null }] }) : modele({ code }) }),
      'EcranModelesCourriers.Creer': () => { cree = true; return { ok: true, message: '« Rappel des pièces » est créé.', code: 'V3_RAPPEL' } },
      'EcranModelesCourriers.Retirer': (_code: string, r: boolean) => { retire = r; return { ok: true, message: r ? 'Ce courrier est retiré.' : 'Ce courrier est de nouveau proposé.' } },
      'EcranModelesCourriers.Dossiers': (_code: string, texte: string) => (texte === 'inconnu' ? []
        : [{ cle: 'D8', libelle: 'GARAGE MOREL', demande: '2025B00100', le: null }, { cle: 'D9', libelle: 'MOREL FRÈRES', demande: '2023B00007', le: null }]),
    } as never)
  }
  /** La liste « Créés par le greffe », en tête de la carte « Modèles ». */
  const crees = () => [...screen.getByRole('list', { name: 'Créés par le greffe' }).querySelectorAll('li')].map((li) => li.textContent)
  const appels = (pont: { appels: ReturnType<typeof vi.fn> }, methode: string) => pont.appels.mock.calls.filter((x) => x[0] === `EcranModelesCourriers.${methode}`).map((x) => x.slice(1))

  it('crée un courrier en copiant la lettre ouverte : il faut un nom et un genre de dossier, puis il s’ouvre', async () => {
    const pont = avecNeuf()
    render(<EcranModelesCourriers />)
    await waitFor(() => expect(visible()[0]).toBe('Grenoble, le 22/12/2026'))
    fireEvent.click(screen.getByRole('button', { name: 'Nouveau courrier…' }))
    const fenetre = screen.getByRole('dialog', { name: 'Nouveau courrier' })
    expect(within(fenetre).getByRole('radio', { name: /La copie de « Relance des comptes »/ })).toHaveProperty('checked', true)
    const valider = within(fenetre).getByRole('button', { name: 'Créer le courrier' })
    expect(valider).toHaveProperty('disabled', true)
    fireEvent.change(within(fenetre).getByRole('textbox'), { target: { value: ' Rappel des pièces ' } })
    expect(valider).toHaveProperty('disabled', true)
    fireEvent.click(within(fenetre).getByRole('radio', { name: 'Les dossiers du registre (RCS)' }))
    fireEvent.click(valider)
    await waitFor(() => expect(screen.getByRole('status').textContent).toBe('« Rappel des pièces » est créé.'))
    expect(appels(pont, 'Creer')).toEqual([[{ libelle: 'Rappel des pièces', entite: 'DOSSIER_RCS', depuis: 'RELANCE', enTete: false }]])
    expect(screen.queryByRole('dialog', { name: 'Nouveau courrier' })).toBeNull()
    expect(dossierOuvert()).toContain('SOCIÉTÉ LEROY')
    expect(crees()).toEqual(['Rappel des piècesDossier du registre'])
  })

  it('crée un courrier depuis une page à l’en-tête du greffe, sans modèle à copier', async () => {
    const pont = avecNeuf()
    render(<EcranModelesCourriers />)
    await waitFor(() => expect(visible()[0]).toBe('Grenoble, le 22/12/2026'))
    fireEvent.click(screen.getByRole('button', { name: 'Nouveau courrier…' }))
    const fenetre = screen.getByRole('dialog', { name: 'Nouveau courrier' })
    fireEvent.change(within(fenetre).getByRole('textbox'), { target: { value: 'Rappel' } })
    fireEvent.click(within(fenetre).getByRole('radio', { name: /Une page à l’en-tête du greffe/ }))
    fireEvent.click(within(fenetre).getByRole('radio', { name: 'Les affaires' }))
    fireEvent.click(within(fenetre).getByRole('button', { name: 'Créer le courrier' }))
    await waitFor(() => expect(appels(pont, 'Creer')).toEqual([[{ libelle: 'Rappel', entite: 'INSTANCE', depuis: null, enTete: true }]]))
  })

  it('un courrier créé se remplit avec le dossier cherché, et se retire des dossiers', async () => {
    const pont = avecNeuf()
    render(<EcranModelesCourriers />)
    await waitFor(() => expect(visible()[0]).toBe('Grenoble, le 22/12/2026'))
    // Un modele repris ne se remplit qu'avec ses propres courriers, et ne se retire pas.
    expect(screen.queryByRole('searchbox', { name: 'Chercher un dossier' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Retirer…' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Nouveau courrier…' }))
    fireEvent.change(within(screen.getByRole('dialog')).getByRole('textbox'), { target: { value: 'Rappel des pièces' } })
    fireEvent.click(screen.getByRole('radio', { name: 'Les dossiers du registre (RCS)' }))
    fireEvent.click(screen.getByRole('button', { name: 'Créer le courrier' }))
    const champ = await screen.findByRole('searchbox', { name: 'Chercher un dossier' })
    fireEvent.change(champ, { target: { value: 'inconnu' } })
    fireEvent.keyDown(champ, { key: 'Enter' })
    await waitFor(() => expect(screen.getByRole('status').textContent).toBe('Aucun dossier ne porte « inconnu ».'))
    fireEvent.change(champ, { target: { value: 'morel' } })
    fireEvent.keyDown(champ, { key: 'Enter' })
    await waitFor(() => expect(dossierOuvert()).toContain('GARAGE MOREL'))
    expect(screen.getByRole('status').textContent).toContain('2 dossiers correspondent')
    await waitFor(() => expect(appels(pont, 'Remplir').at(-1)![2]).toEqual(['D8']))
    fireEvent.click(screen.getByRole('button', { name: 'Retirer…' }))
    fireEvent.click(within(screen.getByRole('dialog', { name: 'Retirer ce courrier' })).getByRole('button', { name: 'Retirer' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Remettre en service' })).toBeTruthy())
    expect(appels(pont, 'Retirer')).toEqual([['V3_RAPPEL', true]])
    expect(crees()).toEqual(['Rappel des piècesDossier du registre · retiré'])
  })

  it('sans serveur, l’écran le dit', async () => {
    installerFauxPont({ 'EcranModelesCourriers.Ouvrir': () => ({ mode: 'demo', message: 'Démonstration : branchez RIG.', modeles: [] }) } as never)
    render(<EcranModelesCourriers />)
    await screen.findByText('Démonstration : branchez RIG.')
  })
})

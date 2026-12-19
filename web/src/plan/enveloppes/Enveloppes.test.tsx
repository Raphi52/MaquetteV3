// fix-ok: reecrit pour la maquette 4 (clic sur Cacheter, Entree, Ctrl+Z, « Cacheter les N », glisser vers la pile et retour), puis corrige : le clic qui suivait le lacher arrivait dans la meme tache, sans appui, une suite qu'aucune souris ne produit ; le clic simple joue maintenant un vrai toucher (appui, lacher, puis clic).
// Le mode « Enveloppes », par le panneau qui le porte. jsdom n'a pas de WebGL : on joue le chemin a plat, ou les memes listes et boutons
// se montrent sans scene, ou un clic cachette, et ou le glisser se joue avec les memes evenements de pointeur que dans la scene.
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EditionsDossier, type ProprietesEditions } from '../Editions'
import type { DetailEdition, GestePlan, LigneEdition } from '../types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { arc, BANDE, ecrireNom, enVue, FENETRE, placer, prochaine, rang, tient, TIREE, type Place, type Suites, type VueScene } from './scene'

// La scene ne se dessine pas dans jsdom (ni WebGL ni toile 2D) : quand un test pose WebGL, le panneau la charge, et recoit celle-ci, qui
// retient ce qu'on lui montre et ce qu'on tire, et ce qu'elle peut lui dire (suites). Ses fonctions pures (arc, placer, ecrireNom) restent
// les vraies.
const faux = vi.hoisted(() => ({ scenes: [] as { montrer: import('vitest').Mock, tirer: import('vitest').Mock, suites: Suites }[] }))
vi.mock('./scene', async (original) => ({
  ...await original<typeof import('./scene')>(),
  creerScene: (_racine: HTMLElement, suites: Suites) => { const s = { montrer: vi.fn(), tirer: vi.fn(), detruire: vi.fn(), suites }; faux.scenes.push(s); return s },
}))

const detail = (autres: Partial<DetailEdition>): DetailEdition => ({
  designation: '', attentionDe: '', adressePostale: '', typePapier: '', telephone: '', siren: '', natureCoffreFort: '', coffreFort: '', natureTribunalDigital: '',
  tribunalDigital: '', erreurTribunalDigital: '', courriel: '', conserverPjOrigine: false, observation: '', ...autres,
})
const ligne = (destinataire: string, nomDocument: string, autres: Partial<LigneEdition> = {}): LigneEdition => ({
  destinataire, nomDocument, agrafage: false, coffreFort: false, tribunalDigital: false, envoiParMail: false, exemplaires: 1, imprimer: true, imprimante: 'GREFFE-01',
  fileImprimante: '', affAvantImpression: false, rectoVerso: false, fileDifferee: '', impressionSupplementaire: false, niveau: 2, estGroupe: false, detail: detail({}),
  nouvelle: false, retiree: false, nonSupprimable: null, ...autres,
})
const SERRANO = 'Me SERRANO Philippe (Liquidateur judiciaire)', RCS = 'Publicite RCS (ouverture) : 1 LIR - 10/09/2026'
const editions = [
  ligne('Processus : LJ', '', { estGroupe: true }),
  ligne(SERRANO, RCS, { modeEnvoi: 'lrar' }),
  ligne(SERRANO, 'Duplicata BODACC', { modeEnvoi: 'lrar', nonSupprimable: 'Déjà émise.' }),
  ligne('Registre du Commerce', RCS),
  ligne('TRANSNORD SA', 'Facture : TRANSNORD SA', { imprimer: false, envoiParMail: true, detail: detail({ courriel: 'compta@amitel.fr' }) }),
]
/** Trois lettres simples a gauche, dont une en erreur : « Cacheter les 2 ». */
const simples = [
  ...editions,
  ligne('OFFICE SPECIAL DE PUBLICITE (Bodacc)', 'Duplicata BODACC'),
  ligne('Monsieur le Procureur', 'Publicite Procureur', { imprimante: '' }),
]
const SANS_MODELE = { ligne: 4, canal: 'mel', message: 'Choisissez son modèle.' }
const suggestions = { imp: [], cof: [], mel: [], trib: [], catalogue: { imp: [], cof: [] }, modeles: [{ valeur: 'Facture', detail: 'Facture du greffe' }] }

function rendre(props: Partial<ProprietesEditions> = {}) {
  const plan = vi.fn<GestePlan>(), element = (p: Partial<ProprietesEditions>) => <EditionsDossier editions={editions} plan={plan} suggestions={suggestions} {...props} {...p} />
  const r = render(element({}))
  return { ...r, plan, redonner: (p: Partial<ProprietesEditions>) => r.rerender(element(p)) }
}
const bouton = (nom: string | RegExp) => screen.getByRole('button', { name: nom })
const enveloppe = () => screen.getByRole('heading', { level: 3 }).textContent
const fiche = () => screen.getByRole('complementary', { name: 'Enveloppe ouverte' })
const panneau = () => document.querySelector<HTMLElement>('.rig-env')!
/** « À traiter 2 · Traitées 1 » : ce que disent les deux etiquettes du haut. */
const comptes = () => [...document.querySelectorAll('.rig-env__tete')].map((x) => x.textContent).join(' · ')
const touche = (key: string, autres: object = {}) => fireEvent.keyDown(panneau(), { key, ...autres })
/** Appuyer sur une enveloppe des listes, l'emmener loin, et la lacher sur `ou` (l'element sous le pointeur). Comme le navigateur, le clic
 *  qui suit part a l'ancetre commun de l'appui et du lacher. */
function glisser(depuis: HTMLElement, ou: () => Element) {
  fireEvent.pointerDown(depuis, { button: 0, clientX: 20, clientY: 20 })
  fireEvent.pointerMove(document.body, { clientX: 220, clientY: 40 })
  const cible = ou()
  fireEvent.pointerUp(cible, { clientX: 220, clientY: 40 })
  let commun: Element | null = depuis
  while (commun && !commun.contains(cible)) commun = commun.parentElement
  fireEvent.click(commun ?? document.body)
}

describe('Le mode « Enveloppes »', () => {
  beforeEach(() => sessionStorage.setItem('rig-editions-enveloppes', 'oui'))
  afterEach(() => { cleanup(); sessionStorage.clear(); retirerFauxPont() })

  it('se choisit à côté de Documents et Destinataires, remplace le tableau, et le tableau revient tel quel', () => {
    sessionStorage.clear()
    const { container } = rendre()
    const avant = container.innerHTML
    fireEvent.click(screen.getByRole('radio', { name: 'Enveloppes 3' }))
    expect([container.querySelector('.rig-editions__tableau'), container.querySelector('section')!.className]).toEqual([null, 'rig-vged__editions rig-vged__editions--scene'])
    // La barre et « Envoyer » restent en bas, au meme endroit.
    expect(container.querySelector('section')!.lastElementChild!.className).toBe('rig-editions__barre rig-panneau')
    expect(screen.getAllByRole('radio', { name: /Documents|Destinataires|Enveloppes/ }).map((r) => r.getAttribute('aria-checked'))).toEqual(['false', 'false', 'true'])
    fireEvent.click(screen.getByRole('radio', { name: 'Documents 3' }))
    expect(container.innerHTML).toBe(avant)
  })

  it("se retient d'une affaire à l'autre ; sans édition, le panneau dit pourquoi, comme avant", () => {
    rendre()
    expect(enveloppe()).toBe('Me SERRANO Philippe')
    cleanup()
    rendre({ editions: [], vide: 'Aucune édition en attente' })
    expect(screen.getByText('Aucune édition en attente')).toBeTruthy()
  })

  it("n'existe pas dans une commande web, où le panneau est dans la page", () => {
    const { container } = rendre({ integre: true })
    expect([container.querySelector('.rig-env'), screen.queryByRole('radio', { name: /Enveloppes/ })]).toEqual([null, null])
  })

  it("à gauche, l'escalier par envoi (LRAR, LR, Simple, Courriel) sans l'ouverte ; à droite, la pile", () => {
    rendre({ editions: simples })
    const gauche = screen.getByRole('group', { name: 'À traiter' })
    expect(within(gauche).getAllByRole('group').map((g) => g.getAttribute('aria-label'))).toEqual(['Simple', 'Courriel'])
    expect(within(within(gauche).getByRole('group', { name: 'Simple' })).getAllByRole('button').map((b) => b.textContent))
      .toEqual(['Cacheter les 3', 'Registre du Commerce1 document', 'OFFICE SPECIAL DE PUBLICITE1 document', 'Monsieur le Procureur1 document'])
    expect([comptes(), screen.queryByRole('list', { name: 'Traitées' })]).toEqual(['À traiter 5 · Traitées 0', null])
  })

  it('un clic sur Cacheter cachette et ouvre la suivante, sans rien demander au C# ; un clic sur la pile rouvre', () => {
    const { plan } = rendre()
    fireEvent.click(bouton('Cacheter'))
    expect([enveloppe(), comptes(), screen.getByText('Me SERRANO Philippe : cachetée') !== null]).toEqual(['Registre du Commerce', 'À traiter 2 · Traitées 1', true])
    fireEvent.click(bouton('Cacheter'))
    fireEvent.click(bouton('Cacheter'))
    expect([enveloppe(), plan.mock.calls]).toEqual(['Tout est cacheté', []])
    expect(within(screen.getByRole('list', { name: 'Traitées' })).getAllByRole('button').map((b) => b.getAttribute('aria-label')))
      .toEqual(['Rouvrir TRANSNORD SA', 'Rouvrir Registre du Commerce', 'Rouvrir Me SERRANO Philippe'])
    fireEvent.click(bouton('Rouvrir Me SERRANO Philippe'))
    expect([enveloppe(), comptes()]).toEqual(['Me SERRANO Philippe', 'À traiter 1 · Traitées 2'])
  })

  it('Entrée cachette ; Ctrl+Z rouvre la dernière, puis la précédente ; sans cachet, Ctrl+Z ne prend rien', () => {
    rendre()
    touche('Enter')
    touche('Enter')
    expect([enveloppe(), comptes()]).toEqual(['TRANSNORD SA', 'À traiter 1 · Traitées 2'])
    touche('z', { ctrlKey: true })
    expect([enveloppe(), comptes(), screen.getByText('Registre du Commerce : rouverte') !== null]).toEqual(['Registre du Commerce', 'À traiter 2 · Traitées 1', true])
    touche('Z', { ctrlKey: true, shiftKey: true })
    expect([enveloppe(), comptes()]).toEqual(['Me SERRANO Philippe', 'À traiter 3 · Traitées 0'])
    const ailleurs = vi.fn()
    window.addEventListener('keydown', ailleurs)
    touche('z', { ctrlKey: true })
    window.removeEventListener('keydown', ailleurs)
    expect([ailleurs.mock.calls.length, comptes()]).toEqual([1, 'À traiter 3 · Traitées 0'])
  })

  it("le focus rendu à la page (un bouton touché puis caché par la scène), Entrée et Ctrl+Z valent encore ; venues d'ailleurs dans l'application, non", () => {
    rendre()
    fireEvent.keyDown(document.body, { key: 'Enter' })
    expect(comptes()).toBe('À traiter 2 · Traitées 1')
    fireEvent.keyDown(document.body, { key: 'z', ctrlKey: true })
    expect([enveloppe(), comptes()]).toEqual(['Me SERRANO Philippe', 'À traiter 3 · Traitées 0'])
    // La barre du bas, sous le panneau : son bouton garde Entrée pour lui.
    const barre = document.querySelector<HTMLElement>('.rig-editions__barre button')!
    fireEvent.keyDown(barre, { key: 'Enter' })
    expect([panneau().contains(barre), comptes()]).toEqual([false, 'À traiter 3 · Traitées 0'])
  })

  it('« Cacheter les N » cachette les prêtes de cet envoi, sans ouvrir ; celle à régler reste à gauche', () => {
    const { plan } = rendre({ editions: simples, erreurs: [{ ligne: 6, canal: 'imp', message: 'Imprimante incorrecte.' }] })
    const rang = within(screen.getByRole('group', { name: 'À traiter' })).getByRole('group', { name: 'Simple' })
    fireEvent.click(within(rang).getByRole('button', { name: 'Cacheter les 2' }))
    expect([enveloppe(), comptes(), plan.mock.calls]).toEqual(['Me SERRANO Philippe', 'À traiter 3 · Traitées 2', []])
    expect(within(rang).getAllByRole('button').map((b) => b.getAttribute('aria-label'))).toEqual(['Monsieur le Procureur, à régler'])
    expect(screen.getByText('2 enveloppes cachetées')).toBeTruthy()
  })

  it("glisser une enveloppe de gauche sur la pile la cachette sans l'ouvrir ; pendant le glisser, la zone où la lâcher se montre", () => {
    rendre()
    fireEvent.pointerDown(bouton('Registre du Commerce'), { button: 0, clientX: 20, clientY: 20 })
    expect(screen.queryByText('Lâchez ici pour cacheter')).toBeNull()
    fireEvent.pointerMove(document.body, { clientX: 220, clientY: 40 })
    expect([panneau().dataset.tire, screen.queryByText('Lâchez ici pour rouvrir')]).toEqual(['gauche', null])
    fireEvent.pointerUp(screen.getByText('Lâchez ici pour cacheter'), { clientX: 220, clientY: 40 })
    expect([enveloppe(), comptes(), screen.getByText('Registre du Commerce : cachetée') !== null]).toEqual(['Me SERRANO Philippe', 'À traiter 2 · Traitées 1', true])
    expect([screen.queryByText('Lâchez ici pour cacheter'), panneau().dataset.tire, bouton('Rouvrir Registre du Commerce') !== null]).toEqual([null, undefined, true])
  })

  it("tirer une enveloppe de la pile vers la gauche la rouvre ; lâchée ailleurs, rien ne change ; un clic simple garde son effet", () => {
    rendre()
    fireEvent.click(bouton('Cacheter'))
    glisser(bouton('Rouvrir Me SERRANO Philippe'), () => document.body)
    expect([enveloppe(), comptes()]).toEqual(['Registre du Commerce', 'À traiter 2 · Traitées 1'])
    glisser(bouton('Rouvrir Me SERRANO Philippe'), () => screen.getByText('Lâchez ici pour rouvrir'))
    expect([enveloppe(), comptes(), screen.queryByText('Lâchez ici pour rouvrir')]).toEqual(['Me SERRANO Philippe', 'À traiter 3 · Traitées 0', null])
    // Sans mouvement, l'appui reste un clic : l'enveloppe s'ouvre, elle ne change pas de cote.
    const transnord = bouton('TRANSNORD SA')
    fireEvent.pointerDown(transnord, { button: 0, clientX: 20, clientY: 20 })
    fireEvent.pointerUp(transnord, { clientX: 21, clientY: 20 })
    fireEvent.click(transnord)
    expect([enveloppe(), comptes()]).toEqual(['TRANSNORD SA', 'À traiter 3 · Traitées 0'])
  })

  it("changer l'envoi vaut pour tous les documents de l'enveloppe, sur leurs lignes du tableau", () => {
    const { plan } = rendre()
    fireEvent.click(within(fiche()).getByRole('radio', { name: 'LR' }))
    expect(plan.mock.calls).toEqual([['editionModifier', { ligne: 1, canal: 'imp', mode: 'lr' }], ['editionModifier', { ligne: 2, canal: 'imp', mode: 'lr' }]])
  })

  it("l'ouverte reste ouverte quand son envoi change, même si une autre passe alors devant elle", () => {
    const procureur = ligne('Monsieur le Procureur', 'Publicite Procureur', { modeEnvoi: 'lr' }), avant = [...editions, procureur]
    const { redonner } = rendre({ editions: avant })
    fireEvent.click(within(fiche()).getByRole('radio', { name: 'Simple' }))
    redonner({ editions: avant.map((e) => e.destinataire === SERRANO ? { ...e, modeEnvoi: 'simple' as const } : e) })
    expect([enveloppe(), within(fiche()).getByRole('radio', { name: 'Simple' }).getAttribute('aria-checked')]).toEqual(['Me SERRANO Philippe', 'true'])
  })

  it("une ligne sans destinataire (la base en a) s'écrit « Sans destinataire » ; l'adresse ne redit pas le nom", () => {
    rendre({ editions: [...editions, ligne('', 'KBis'), ligne('Non Affecté', 'Etat', { detail: detail({ designation: 'Non affecté', attentionDe: 'Non Affecté', adressePostale: '69100 VILLEURBANNE' }) })] })
    expect(bouton('Sans destinataire')).toBeTruthy()
    fireEvent.click(bouton('Non Affecté'))
    expect(fiche().querySelector('.rig-env__adresse')!.textContent).toBe('69100 VILLEURBANNE')
  })

  it("les étiquettes gardent leurs marges : la remise à zéro des titres et paragraphes du panneau ne passe pas devant elles", () => {
    // Vitest ne charge pas les feuilles (l'import `?inline` de la vue est vide) : on pose la sienne, jsdom en applique la priorite.
    const feuille = document.head.appendChild(document.createElement('style'))
    feuille.textContent = readFileSync(join(import.meta.dirname, 'Enveloppes.css'), 'utf8')
    try {
      rendre({ editions: [...editions, ligne('Non Affecté', 'Etat', { detail: detail({ adressePostale: '69100 VILLEURBANNE' }) })] })
      fireEvent.click(bouton('Non Affecté'))
      const style = (selecteur: string) => getComputedStyle(document.querySelector(selecteur)!)
      const marges = [style('.rig-env__tete').paddingLeft, style('.rig-env__adresse').marginTop]
      expect(marges.map((v) => parseFloat(v) > 0), marges.join(' · ')).toEqual([true, true])
    } finally {
      feuille.remove()
    }
  })

  it("un mode figé par la base reste montré, avec son motif", () => {
    rendre({ figees: [{ ligne: 1, canal: 'mode', cibleSeule: false, motif: 'Posé à la création.' }] })
    const lrar = within(fiche()).getByRole('radio', { name: 'LRAR' }) as HTMLButtonElement
    expect([lrar.disabled, lrar.getAttribute('aria-checked'), lrar.title]).toEqual([true, 'true', 'Lettre recommandée avec accusé de réception\nPosé à la création.'])
  })

  it("l'étiquette dit à qui, par où, et mène au tableau", () => {
    const { container } = rendre({ editions: [...editions, ligne('Mme SIVERA Brigitte (Juge commissaire)', 'Information du JC', { imprimer: false, coffreFort: true, envoiParMail: true, detail: detail({ coffreFort: '3801_JC', courriel: 'b.sivera@greffe.fr', adressePostale: 'Tribunal de commerce' }) })] })
    fireEvent.click(bouton('Mme SIVERA Brigitte'))
    expect(fiche().textContent).toBe('Mme SIVERA BrigitteJuge commissaireTribunal de commerce3801_JCb.sivera@greffe.frModifier dans le tableau')
    expect(within(fiche()).queryAllByRole('radio')).toEqual([])
    fireEvent.click(within(fiche()).getByRole('button', { name: 'Modifier dans le tableau' }))
    expect([container.querySelector('.rig-env'), container.querySelector('.rig-editions__doc')!.textContent]).toEqual([null, 'Mme SIVERA Brigitte'])
  })

  it('un document se retire et se rétablit ; celui que RIG v2 garde a son cadenas', () => {
    const { plan, redonner } = rendre()
    fireEvent.click(bouton('Retirer Publicite RCS (ouverture)'))
    expect(screen.getByRole('img', { name: 'Duplicata BODACC ne se retire pas' }).title).toBe('Déjà émise.')
    redonner({ editions: editions.map((e, i) => i === 1 ? { ...e, retiree: true } : e) })
    fireEvent.click(bouton('Rétablir Publicite RCS (ouverture)'))
    expect(plan.mock.calls).toEqual([['editionSupprimer', { ligne: 1 }], ['editionRetablir', { ligne: 1 }]])
  })

  it("une erreur empêche de cacheter, au clic comme au glisser ; un courriel sans modèle se règle sur place", () => {
    const { plan } = rendre({ erreurs: [SANS_MODELE] })
    glisser(bouton('TRANSNORD SA, à régler'), () => screen.getByText('Lâchez ici pour cacheter'))
    expect([comptes(), screen.getByText('À régler avant de cacheter') !== null]).toEqual(['À traiter 3 · Traitées 0', true])
    fireEvent.pointerDown(bouton('TRANSNORD SA, à régler'), { button: 0 })
    fireEvent.click(bouton('TRANSNORD SA, à régler'))
    fireEvent.click(bouton('Cacheter'))
    expect([enveloppe(), comptes(), bouton('Cacheter').getAttribute('aria-disabled')]).toEqual(['TRANSNORD SA', 'À traiter 3 · Traitées 0', 'true'])
    fireEvent.change(screen.getByRole('combobox', { name: 'Modèle du courriel' }), { target: { value: 'Facture' } })
    expect(plan.mock.calls).toEqual([['editionModifier', { ligne: 4, canal: 'mel', modele: 'Facture' }]])
  })

  it('une autre erreur se corrige dans le tableau, ouvert sur ce destinataire ; la relecture attend', () => {
    const { container } = rendre({ erreurs: [{ ligne: 3, canal: 'imp', message: 'Imprimante incorrecte.' }] })
    fireEvent.click(bouton('Cacheter'))
    fireEvent.click(bouton('Corriger dans le tableau'))
    expect([container.querySelector('.rig-env'), container.querySelector('.rig-editions__doc')!.textContent]).toEqual([null, 'Registre du Commerce'])
    fireEvent.click(screen.getByRole('radio', { name: 'Enveloppes 3' }))
    expect(comptes()).toBe('À traiter 2 · Traitées 1')
  })

  it("un document s'ouvre en page entière : ← → et la molette passent au voisin, Échap le repose", () => {
    const { container, plan } = rendre()
    fireEvent.click(bouton('Publicite RCS (ouverture)'))
    const page = screen.getByRole('complementary', { name: 'Publicite RCS (ouverture)' })
    expect(page.textContent).toContain('Impression×1, LRAR · GREFFE-01')
    expect(page.textContent).toContain('Page schématique')
    expect(within(page).getByRole('button', { name: 'Registre du Commerce' })).toBeTruthy()
    // En bas : Reposer, le document (sans identifiant, le tableau), Retirer, et toujours Cacheter.
    expect([...container.querySelector('.rig-env__bas')!.children].map((b) => b.textContent)).toEqual(['Reposer', 'Modifier dans le tableau', 'Retirer', 'CacheterEntrée'])
    touche('ArrowRight')
    expect(screen.getByRole('complementary', { name: 'Duplicata BODACC' })).toBeTruthy()
    // Le document que RIG v2 garde ne se retire pas, en page entiere non plus.
    expect(container.querySelector('.rig-env__bas [aria-disabled]')!.getAttribute('title')).toBe('Déjà émise.')
    fireEvent.wheel(panneau(), { deltaY: 120 })
    expect(screen.getByRole('complementary', { name: 'Publicite RCS (ouverture)' })).toBeTruthy()
    fireEvent.click(bouton('Retirer'))
    expect([plan.mock.calls, container.querySelector('.rig-env__lecture'), enveloppe()]).toEqual([[['editionSupprimer', { ligne: 1 }]], null, 'Me SERRANO Philippe'])
    fireEvent.click(bouton('Publicite RCS (ouverture)'))
    const ailleurs = vi.fn()
    window.addEventListener('keydown', ailleurs)
    fireEvent.keyDown(bouton('Reposer'), { key: 'Escape' })
    window.removeEventListener('keydown', ailleurs)
    // L'Echap du panneau ne ferme pas aussi l'affaire.
    expect([ailleurs.mock.calls.length, enveloppe(), container.querySelector('.rig-env__lecture')]).toEqual([0, 'Me SERRANO Philippe', null])
  })

  it('« Ouvrir » confie un PDF déjà montré dans la page au logiciel de Windows, et dit lequel', async () => {
    // La page entiere montre deja le document (Apercu) : « Ouvrir » l'ouvre dans son logiciel, un PDF comme un .doc (lot 7, chef
    // conv-2693). Avant, il demandait EcranGenere.OuvrirEdition, qui rend un PDF a l'ecran sans rien ouvrir : « Document ouvert ».
    const pont = installerFauxPont({
      'EcranGenere.ApercuEdition': () => ({ type: 'application/pdf', pages: [btoa('%PDF-1.7\n')], motif: null }),
      'EcranGenere.OuvrirDansSonLogiciel': () => ({ logiciel: 'Adobe Acrobat', message: '« 4435498_FACT_3_IMP.pdf » est ouvert dans Adobe Acrobat.' }),
      'EcranGenere.OuvrirEdition': () => ({ mode: 'pdf', message: null, document: { type: 'application/pdf', pages: [btoa('%PDF-1.7\n')], motif: null } }),
    })
    rendre({ editions: [editions[0]!, ligne(SERRANO, 'Facture du greffe', { modeEnvoi: 'lrar', idEdition: 4435498 })] })
    fireEvent.click(bouton('Facture du greffe'))
    fireEvent.click(bouton('Ouvrir'))
    await waitFor(() => expect(screen.getByText('« 4435498_FACT_3_IMP.pdf » est ouvert dans Adobe Acrobat.')).toBeTruthy())
    expect(pont.appels.mock.calls).toEqual([['EcranGenere.ApercuEdition', 4435498], ['EcranGenere.OuvrirDansSonLogiciel', 4435498]])
    expect(screen.queryByText('Document ouvert')).toBeNull()
  })

  it('« Ouvrir » qui n’ouvre rien dit pourquoi, au mot près', async () => {
    installerFauxPont({
      'EcranGenere.ApercuEdition': () => ({ type: '', pages: [], motif: 'Le document n’est pas encore produit.' }),
      'EcranGenere.OuvrirDansSonLogiciel': () => ({ logiciel: null, message: 'Le document n’est pas encore produit.' }),
    })
    rendre({ editions: [editions[0]!, ligne(SERRANO, RCS, { modeEnvoi: 'lrar', idEdition: 77 })] })
    fireEvent.click(bouton('Publicite RCS (ouverture)'))
    fireEvent.click(bouton('Ouvrir'))
    // Le motif se lit deux fois : sur la page (l'apercu) et dans l'annonce du geste.
    await waitFor(() => expect(screen.getAllByText('Le document n’est pas encore produit.')).toHaveLength(2))
  })

  it("elles ne partent que sur un envoi réussi : ni un refus, ni la démonstration", () => {
    const { redonner } = rendre({ envois: 2 })
    redonner({ envois: 2, avis: 'Non envoyé : ces éditions sont encore des exemples' })
    expect(enveloppe()).toBe('Me SERRANO Philippe')
    redonner({ envois: 3, avis: '2 éditions enregistrées.' })
    expect(screen.getAllByText('2 éditions enregistrées.')).toHaveLength(2)
    fireEvent.click(bouton('Revoir les enveloppes'))
    expect([enveloppe(), comptes()]).toEqual(['Me SERRANO Philippe', 'À traiter 3 · Traitées 0'])
  })
})

describe("L'enveloppe tirée, dans la scène", () => {
  beforeEach(() => sessionStorage.setItem('rig-editions-enveloppes', 'oui'))
  afterEach(() => { cleanup(); sessionStorage.clear(); vi.unstubAllGlobals(); faux.scenes.length = 0 })

  it('passe devant tout le panneau, sur son recto opaque, de gauche vers la pile comme de la pile vers la gauche', async () => {
    vi.stubGlobal('WebGL2RenderingContext', class {})
    // La vraie feuille : les rangs des bandeaux, des etiquettes et de la zone ou lacher sont les siens.
    const feuille = document.head.appendChild(document.createElement('style'))
    feuille.textContent = readFileSync(join(import.meta.dirname, 'Enveloppes.css'), 'utf8')
    try {
      rendre({ editions: simples })
      await waitFor(() => expect(faux.scenes[0]?.montrer).toHaveBeenCalled())
      const scene = faux.scenes[0]!, vue = () => scene.montrer.mock.lastCall![0] as VueScene
      const de = (cle: string, quoi: 'env' | 'nom') => [...panneau().querySelectorAll<HTMLElement>(`[data-${quoi}]`)].find((x) => x.dataset[quoi] === cle)!
      /** Ce que la scene fait des adresses a l'image suivante : la tiree a sa place de tiree, les autres a la leur dans les listes. */
      const ecrire = (tiree: string | null) => {
        const { places } = placer(vue().gauche, vue().pile, 13)
        for (const nom of panneau().querySelectorAll<HTMLElement>('[data-nom]')) {
          const L = nom.dataset.nom === tiree ? TIREE : places.get(nom.dataset.nom!)
          if (!L) continue
          nom.hidden = false
          ecrireNom(nom, L, 1, L.dos, () => 'url("data:image/jpeg;base64,UkVDVE8=")')
        }
      }
      const rangDe = (el: Element) => Number(getComputedStyle(el).zIndex) || 0
      /** La tiree : son rang, et celui de tout le reste du panneau (le mot de la scene a part) ; ses parents n'enferment pas son rang. */
      const devant = (cle: string) => {
        const nom = de(cle, 'nom'), mot = panneau().querySelector('.rig-env__mot')!
        const autres = [...panneau().querySelectorAll('*')].filter((el) => el !== nom && el !== mot && !nom.contains(el)).map(rangDe)
        const parents: string[] = []
        for (let p = nom.parentElement; p && p !== panneau(); p = p.parentElement) parents.push(getComputedStyle(p).zIndex)
        const fond = getComputedStyle(nom)
        return {
          devantTout: rangDe(nom) > Math.max(...autres), sousLeMot: rangDe(nom) < rangDe(mot), parents: parents.every((z) => z === '' || z === 'auto'),
          opaque: !['', 'transparent', 'rgba(0, 0, 0, 0)'].includes(fond.backgroundColor), recto: nom.style.getPropertyValue('--recto').includes('UkVDVE8='),
        }
      }
      const TOUT = { devantTout: true, sousLeMot: true, parents: true, opaque: true, recto: true }

      // De gauche vers la pile : elle passe devant les adresses de la colonne, ses bandeaux et la zone « Lâchez ici pour cacheter ».
      const office = vue().gauche.flatMap((g) => g.cles).find((c) => c.startsWith('OFFICE'))!
      fireEvent.pointerDown(de(office, 'env'), { button: 0, clientX: 20, clientY: 20 })
      fireEvent.pointerMove(document.body, { clientX: 220, clientY: 40 })
      ecrire(office)
      expect([scene.tirer.mock.lastCall?.[0], screen.getByText('Lâchez ici pour cacheter') !== null, devant(office)]).toEqual([office, true, TOUT])
      fireEvent.pointerUp(screen.getByText('Lâchez ici pour cacheter'), { clientX: 220, clientY: 40 })
      ecrire(null)
      // Lachee, elle retourne dans sa liste (la pile) : son adresse n'a plus de fond, elle reprend son rang.
      expect([scene.tirer.mock.lastCall, vue().pile, de(office, 'nom').hasAttribute('data-tire'), rangDe(de(office, 'nom')) < rang(TIREE, 0)])
        .toEqual([[null], [office], false, true])

      // De la pile vers la gauche : la meme, devant la zone « Lâchez ici pour rouvrir », qui couvre la colonne.
      fireEvent.pointerDown(de(office, 'env'), { button: 0, clientX: 600, clientY: 20 })
      fireEvent.pointerMove(document.body, { clientX: 60, clientY: 40 })
      ecrire(office)
      expect([scene.tirer.mock.lastCall?.[0], screen.getByText('Lâchez ici pour rouvrir') !== null, devant(office)]).toEqual([office, true, TOUT])
      fireEvent.pointerUp(screen.getByText('Lâchez ici pour rouvrir'), { clientX: 60, clientY: 40 })
      expect([vue().pile, comptes()]).toEqual([[], 'À traiter 5 · Traitées 0'])
    } finally {
      feuille.remove()
    }
  })

  it('en entier, une adresse trop longue perd ses dernières lignes entières, jamais son compte de documents', async () => {
    // Vu dans l'app (lot 7, demonstration 004151) : le Directeur des Finances publiques, nom sur trois lignes et recommande, poussait
    // « 1 document » sous l'enveloppe suivante. Les lignes d'adresse cedent la place ; celles qui ne tiennent pas passent dans une
    // colonne cachee, entieres (jsdom ne mesure rien : c'est la regle qu'on verifie, sa vue est dans les captures du lot 7).
    vi.stubGlobal('WebGL2RenderingContext', class {})
    const feuille = document.head.appendChild(document.createElement('style'))
    feuille.textContent = readFileSync(join(import.meta.dirname, 'Enveloppes.css'), 'utf8')
    try {
      rendre({ editions: simples })
      await waitFor(() => expect(faux.scenes[0]?.montrer).toHaveBeenCalled())
      const nom = panneau().querySelector<HTMLElement>('[data-nom]')!
      ecrireNom(nom, { ...TIREE, ordre: 0 }, 0, false, () => 'none')
      const l = getComputedStyle(nom.querySelector('.rig-env__nom-l')!), i = getComputedStyle(nom.querySelector('.rig-env__nom-i')!)
      expect([nom.dataset.ecrit, l.flexWrap, l.flexDirection, l.overflow, l.minHeight, i.flexShrink])
        .toEqual(['plein', 'wrap', 'column', 'hidden', '0px', '0'])
    } finally { feuille.remove() }
  })

  it('sur la pile, un nom long recouvert tient en deux lignes, sous sa cire ; en haut de la pile, il en a trois', async () => {
    // Vu dans l'app (lot 7, demonstration 004151, deux LRAR cachetees) : sous Me SERRANO, « Monsieur le Directeur Departemental des
    // Finances Publiques » s'ecrivait sur trois lignes et montait sur la cire de son enveloppe, que la precedente laisse depasser.
    vi.stubGlobal('WebGL2RenderingContext', class {})
    const feuille = document.head.appendChild(document.createElement('style'))
    feuille.textContent = readFileSync(join(import.meta.dirname, 'Enveloppes.css'), 'utf8')
    try {
      rendre({ editions: [...simples, ligne('Monsieur le Directeur Departemental des Finances Publiques (Tresor public general)', 'Publicite Tresorerie')] })
      await waitFor(() => expect(faux.scenes[0]?.montrer).toHaveBeenCalled())
      const cles = [...panneau().querySelectorAll<HTMLElement>('[data-nom]')].map((n) => n.dataset.nom!)
      const ddfip = cles.find((c) => c.startsWith('Monsieur le Directeur'))!, autre = cles.find((c) => c.startsWith('OFFICE'))!
      const nom = panneau().querySelector<HTMLElement>(`[data-nom="${CSS.escape(ddfip)}"]`)!
      const lignesDuNom = (pile: string[]) => {
        ecrireNom(nom, placer([], pile, 13).places.get(ddfip)!, 0, true, () => 'none')
        return getComputedStyle(nom.querySelector('.rig-env__nom-n--long')!).getPropertyValue('-webkit-line-clamp')
      }
      expect([lignesDuNom([ddfip, autre]), lignesDuNom([autre, ddfip])]).toEqual(['2', '3'])
    } finally { feuille.remove() }
  })

  it('aucune enveloppe des listes ne passe devant la tirée, même sur une longue pile ; aucune ne passe sous la toile, même au bas d’un long escalier', () => {
    const { places } = placer([{ categorie: 'simple', cles: Array.from({ length: 60 }, (_, i) => `g${i}`) }], Array.from({ length: 120 }, (_, i) => `p${i}`), 13)
    expect(Math.max(...[...places.values()].map((L) => rang(L, 1) + 2))).toBeLessThan(rang(TIREE, 0))
    // La toile est au rang 0 (Enveloppes.css) : une zone de rang negatif passe dessous, et l'enveloppe atteinte en faisant defiler ne se
    // clique plus (la 26e d'un escalier tombait a 100 - 4 x 25).
    expect(Math.min(...[...places.values()].map((L) => rang(L, 0)))).toBeGreaterThan(0)
  })
})

describe("L'escalier de gauche, quand il ne tient plus : il défile", () => {
  beforeEach(() => sessionStorage.setItem('rig-editions-enveloppes', 'oui'))
  afterEach(() => { cleanup(); sessionStorage.clear(); vi.unstubAllGlobals(); faux.scenes.length = 0 })

  const cles = (n: number, nom = 's') => Array.from({ length: n }, (_, i) => `${nom}${i}`)
  const beaucoup = [{ categorie: 'lrar', cles: cles(3, 'r') }, { categorie: 'simple', cles: cles(14) }, { categorie: 'courriel', cles: cles(4, 'c') }]
  const gauche = (places: Map<string, Place>) => [...places.values()].filter((L) => L.d === 0)
  /** Le haut et le bas d'une enveloppe de l'escalier, en unites du cadre. */
  const bords = (L: Place) => [L.y - L.w * 1.62 / 2.29 / 2, L.y + L.w * 1.62 / 2.29 / 2] as const
  const DDFIP = 'Monsieur le Directeur Departemental des Finances Publiques (Tresor public general)'

  it("chaque bande garde la place de deux lignes de nom et du nombre de documents ; ce qui ne tient plus se compte, plus bas", () => {
    const { places, colonne } = placer(beaucoup, [], 13)
    const bandes = gauche(places).filter((L) => L.ecrit === 'bas').map((L) => L.vu)
    expect([bandes.length, Math.min(...bandes) >= BANDE, gauche(places).some((L) => 'serre' in L)]).toEqual([20, true, false])
    expect([colonne.defile, colonne.max > 0, colonne.haut, colonne.bas > 0]).toEqual([0, true, 0, true])
    // Peu d'enveloppes : rien ne defile, rien n'est cache.
    expect(placer([{ categorie: 'lr', cles: ['a'] }, { categorie: 'simple', cles: cles(2) }], [], 13).colonne).toEqual({ defile: 0, max: 0, haut: 0, bas: 0 })
  })

  it("la molette fait monter l'escalier et ses bandeaux ; au bout, les dernières sont dans la fenêtre et le repère dit ce qui est plus haut", () => {
    const repos = placer(beaucoup, [], 13), un = placer(beaucoup, [], 13, 6), bout = placer(beaucoup, [], 13, 999)
    expect([...new Set([...repos.places].map(([c, L]) => +(L.y - un.places.get(c)!.y).toFixed(6)))]).toEqual([6])
    expect(['astuce', 'lrar', 'simple', 'courriel'].map((b) => +(repos.bandes.get(b)!.y - un.bandes.get(b)!.y).toFixed(6))).toEqual([6, 6, 6, 6])
    expect([bout.colonne.defile, bout.colonne.bas, bout.colonne.haut > 0]).toEqual([bout.colonne.max, 0, true])
    const derniere = bout.places.get('c3')!
    expect(bords(derniere)[1]).toBeLessThanOrEqual(FENETRE.bas)
    // Les repères sont dans la fenetre, sous « À traiter » et au-dessus du bas du cadre ; ils ne bougent pas avec l'escalier.
    for (const r of ['plus-haut', 'plus-bas']) {
      const b = bout.bandes.get(r)!
      expect([b.y >= FENETRE.haut, b.y + b.h <= FENETRE.bas, b.y === repos.bandes.get(r)!.y]).toEqual([true, true, true])
    }
  })

  it("en défilant, aucune enveloppe ne montre son papier sans son nom, en haut comme en bas, ni un bandeau sans son texte ; le repère compte celles qu'on ne voit plus", () => {
    // La demonstration 004151 completee en session (lot 8) : l'URSSAF en LRAR, entiere en haut de la colonne, puis 2 LR, 8 Simple et un
    // courriel. Apres trois crans, l'URSSAF restait un grand papier vide sous « 1 de plus plus haut » (juge final, B-defile-final.png).
    const demo = [{ categorie: 'lrar', cles: ['urssaf'] }, { categorie: 'lr', cles: cles(2, 'l') }, { categorie: 'simple', cles: cles(8) }, { categorie: 'courriel', cles: ['c0'] }]
    /** Ou s'ecrit son nom (Enveloppes.css) : en entier, de 41 % de sa hauteur a 0,6 unite du bas ; par son bas, deux lignes de 1,26 x 1,13
     *  unites, 0,5 au-dessus du bas. Le papier qu'on en voit : sa bande sous la precedente, ou toute l'enveloppe pour la premiere. */
    const nomDe = (L: Place): [number, number] => { const [h, b] = bords(L); return L.ecrit === 'bas' ? [b - .5 - 2 * 1.26 * 1.13, b - .5] : [h + .41 * (b - h), b - .6] }
    const papier = (L: Place): [number, number] => { const [h, b] = bords(L); return [L.vu ? b - L.vu : h, b] }
    for (const [nom, g] of [['004151', demo], ['beaucoup', beaucoup]] as const) {
      const bout = placer(g, [], 13, 999).colonne.max
      for (const [d, defile] of [0, 1, 2, 3].flatMap((n) => [[`${n} cran(s)`, n * BANDE], [`${n} cran(s) avant le bout`, bout - n * BANDE]] as const)) {
        const { places, bandes, colonne } = placer(g, [], 13, defile), ou = `${nom}, ${d}`
        // Ce qui se lit en entier : sous le fondu du haut, au-dessus de celui du bas.
        const net = [FENETRE.haut + Math.min(FENETRE.fondu, colonne.defile), FENETRE.bas - Math.min(FENETRE.fondu, colonne.max - colonne.defile)] as const
        const lu = ([a, b]: [number, number]) => a >= net[0] - .01 && b <= net[1] + .01
        const cachees = { haut: 0, bas: 0 }
        for (const [cle, L] of [...places].filter(([, L]) => L.d === 0)) {
          const [a, b] = papier(L), montre = !L.cachee && Math.min(b, FENETRE.bas) - Math.max(a, FENETRE.haut) > .05
          if (montre) expect(lu(nomDe(L)), `${ou} : ${cle} montre son papier, son nom ne s'y lit pas en entier`).toBe(true)
          else cachees[a + b < FENETRE.haut + FENETRE.bas ? 'haut' : 'bas']++
        }
        expect([colonne.haut, colonne.bas], `${ou} : le repère compte celles qu'on ne voit plus`).toEqual([cachees.haut, cachees.bas])
        for (const c of ['astuce', ...g.map((r) => r.categorie)]) {
          const b = bandes.get(c)!, dedans = Math.min(b.y + b.h, FENETRE.bas) - Math.max(b.y, FENETRE.haut) > .05
          if (dedans && !b.cachee) expect(lu([b.y, b.y + b.h]), `${ou} : le bandeau ${c} se montre sans se lire en entier`).toBe(true)
        }
      }
    }
    // La premiere, en partie sortie par le haut, garde son nom dans ce qu'on en voit, ecrit par son bas comme les autres bandes.
    const urssaf = (n: number) => placer(demo, [], 13, n * BANDE).places.get('urssaf')!, un = urssaf(1), trois = urssaf(3)
    expect([un.ecrit, un.cachee, trois.ecrit, trois.cachee]).toEqual(['plein', false, 'bas', false])
  })

  it("après un cachet, la prochaine reste en vue : la première de la colonne après « Cacheter », la voisine après un glisser", () => {
    const vue = (g: VueScene['gauche'], pile: string[], choisie: string | null): VueScene => ({ enveloppes: [], feuilles: [], choisie, gauche: g, pile, lue: null, partie: false, part: 0 })
    const simples = (exclues: string[]) => [{ categorie: 'simple', cles: cles(20).filter((c) => !exclues.includes(c)) }]
    // « Cacheter » (ou Entree), defile au bout : l'ouverte part sur la pile, s0 s'ouvre, s1 est la prochaine ; l'escalier remonte la montrer.
    const apres = vue(simples(['s0']), ['o'], 's0')
    expect(prochaine(vue(simples([]), [], 'o'), apres)).toBe('s1')
    const d = enVue(apres.gauche, apres.pile, 13, 999, 's1'), s1 = placer(apres.gauche, apres.pile, 13, d).places.get('s1')!
    expect([bords(s1)[0] >= FENETRE.haut, bords(s1)[1] <= FENETRE.bas]).toEqual([true, true])
    // s15 glissee sur la pile : s16 prend sa place, l'escalier ne saute pas en haut.
    const glisse = vue(simples(['s15']), ['s15'], 'o')
    expect(prochaine(vue(simples([]), [], 'o'), glisse)).toBe('s16')
    const bas = placer(simples([]), [], 13, 999).colonne.defile, garde = enVue(glisse.gauche, glisse.pile, 13, bas, 's16')
    const s16 = placer(glisse.gauche, glisse.pile, 13, garde).places.get('s16')!
    expect([garde > 0, s16.y + s16.w * 1.62 / 2.29 / 2 <= FENETRE.bas, s16.y + s16.w * 1.62 / 2.29 / 2 - s16.vu >= FENETRE.haut]).toEqual([true, true, true])
    // Sans cachet (un clic qui ouvre, Ctrl+Z), rien a garder.
    expect(prochaine(glisse, vue(simples(['s15', 's3']), ['s15'], 's3'))).toBeNull()
  })

  it("dans l'escalier, chaque nom s'écrit sur deux lignes, jamais coupé sur une seule avec « … », même avec beaucoup d'enveloppes", async () => {
    vi.stubGlobal('WebGL2RenderingContext', class {})
    const feuille = document.head.appendChild(document.createElement('style'))
    feuille.textContent = readFileSync(join(import.meta.dirname, 'Enveloppes.css'), 'utf8')
    try {
      rendre({ editions: [...simples, ligne(DDFIP, 'Publicite Tresorerie')] })
      await waitFor(() => expect(faux.scenes[0]?.montrer).toHaveBeenCalled())
      const L = gauche(placer(beaucoup, [], 13).places).find((x) => x.ecrit === 'bas')!
      const lignesDe = (debut: string) => {
        const nom = [...panneau().querySelectorAll<HTMLElement>('[data-nom]')].find((n) => n.dataset.nom!.startsWith(debut))!
        nom.hidden = false
        ecrireNom(nom, L, 0, false, () => 'none')
        const n = getComputedStyle(nom.querySelector('.rig-env__nom-n')!)
        return { serre: nom.hasAttribute('data-serre'), uneLigne: n.whiteSpace === 'nowrap' || n.textOverflow === 'ellipsis', lignes: n.getPropertyValue('-webkit-line-clamp') }
      }
      expect([lignesDe('OFFICE'), lignesDe('Monsieur le Directeur')]).toEqual([{ serre: false, uneLigne: false, lignes: '2' }, { serre: false, uneLigne: false, lignes: '2' }])
    } finally { feuille.remove() }
  })

  it("un nom qui tient en deux lignes garde sa taille ; seul celui qui en demande une troisième s'écrit plus petit", () => {
    // Mesure dans Chromium (Segoe UI gras, interligne 1,13, coupe a deux lignes, 340 px) : les lettres debordent un peu de leurs lignes,
    // le texte entier depasse ses deux lignes de 1 px par ligne meme quand il y tient. Ces noms passaient a 60 % (vu sur 004151).
    const ligne = 25.63
    expect([tient(27, 26, ligne), tient(53, 51, ligne), tient(104, 51, ligne), tient(65, 42, 21.02)]).toEqual([true, true, false, false])
  })

  it('à plat aussi, le nom de chaque enveloppe de gauche tient sur deux lignes', () => {
    const feuille = document.head.appendChild(document.createElement('style'))
    feuille.textContent = readFileSync(join(import.meta.dirname, 'Enveloppes.css'), 'utf8')
    try {
      rendre({ editions: [...simples, ligne(DDFIP, 'Publicite Tresorerie')] })
      const b = within(screen.getByRole('group', { name: 'À traiter' })).getByRole('button', { name: /^Monsieur le Directeur/ }).querySelector('b')!
      const n = getComputedStyle(b)
      expect([n.getPropertyValue('-webkit-line-clamp'), n.whiteSpace === 'nowrap']).toEqual(['2', false])
    } finally { feuille.remove() }
  })

  it('le repère, écrit sur papier, dit combien sont cachées plus haut et plus bas', async () => {
    vi.stubGlobal('WebGL2RenderingContext', class {})
    rendre({ editions: simples })
    await waitFor(() => expect(faux.scenes[0]?.montrer).toHaveBeenCalled())
    const reperes = () => [...panneau().querySelectorAll<HTMLElement>('.rig-env__plus')].map((p) => [p.dataset.bandeau, p.textContent])
    expect(reperes()).toEqual([])
    act(() => faux.scenes[0]!.suites.cache({ haut: 0, bas: 3 }))
    expect(reperes()).toEqual([['plus-bas', '3 de plus plus bas']])
    act(() => faux.scenes[0]!.suites.cache({ haut: 2, bas: 1 }))
    expect(reperes()).toEqual([['plus-haut', '2 de plus plus haut'], ['plus-bas', '1 de plus plus bas']])
    // Le repere est une etiquette de la colonne : la molette et les clics passent au travers, vers les enveloppes.
    expect(within(screen.getByRole('group', { name: 'À traiter' })).getByText('2 de plus plus haut')).toBeTruthy()
  })
})

describe("L'arc des documents", () => {
  const feuilles = (n: number, marge = 13) => Array.from({ length: n }, (_, j) => arc(j, n, false, marge))
  it('jusqu’à neuf, un seul arc, comme la maquette ; au-delà, deux rangs où chaque feuille garde de la place pour son titre', () => {
    expect(new Set(feuilles(9).map((f) => Math.round(f.y - 74 * (1 - Math.cos(f.a))))).size).toBe(1)
    const dixSept = feuilles(17)
    expect(dixSept.every((f) => f.w > 4.5 && f.x - f.w / 2 > 2 && f.x + f.w / 2 < 70 && f.y - f.w * 29.7 / 21 / 2 > 2)).toBe(true)
    // Sur un meme rang, deux voisines ne se chevauchent pas.
    for (const rang of [dixSept.slice(0, 9), dixSept.slice(9)]) for (let j = 1; j < rang.length; j++) expect(rang[j]!.x - rang[j - 1]!.x).toBeGreaterThan(rang[j]!.w * .95)
  })
})

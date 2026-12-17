// Le mode « Enveloppes », par le panneau qui le porte. jsdom n'a pas de WebGL : on joue le chemin a plat, ou les memes textes et boutons
// se montrent sans scene et ou un clic cachette. La scene, elle, se joue par web/outils/planche-enveloppes.mjs.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { EditionsDossier, type ProprietesEditions } from '../Editions'
import type { DetailEdition, GestePlan, LigneEdition } from '../types'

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

describe('Le mode « Enveloppes »', () => {
  beforeEach(() => sessionStorage.setItem('rig-editions-enveloppes', 'oui'))
  afterEach(() => { cleanup(); sessionStorage.clear() })

  it('se choisit à côté de Documents et Destinataires, remplace le tableau, et le tableau revient tel quel', () => {
    sessionStorage.clear()
    const { container } = rendre()
    const avant = container.innerHTML
    fireEvent.click(screen.getByRole('radio', { name: 'Enveloppes 3' }))
    expect([container.querySelector('.rig-editions__tableau'), container.querySelector('section')!.className]).toEqual([null, 'rig-vged__editions rig-vged__editions--scene'])
    // La barre et « Envoyer » restent en bas, au meme endroit.
    expect(container.querySelector('section')!.lastElementChild!.className).toBe('rig-editions__barre')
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

  it('cacheter passe à la suivante sans rien demander au C# ; toucher un cachet rouvre', () => {
    const { plan } = rendre()
    fireEvent.click(bouton('Cacheter'))
    expect([enveloppe(), screen.getByText('1 sur 3 cachetée') !== null]).toEqual(['Registre du Commerce', true])
    fireEvent.click(bouton('Cacheter'))
    fireEvent.click(bouton('Cacheter'))
    expect([enveloppe(), plan.mock.calls]).toEqual(['Tout est cacheté', []])
    fireEvent.click(bouton('Rouvrir Me SERRANO Philippe (Liquidateur judiciaire)'.replace(' (Liquidateur judiciaire)', '')))
    expect([enveloppe(), screen.getByText('2 sur 3 cachetées') !== null]).toEqual(['Me SERRANO Philippe', true])
  })

  it('les flèches du clavier passent d\'une enveloppe à l\'autre', () => {
    const { container } = rendre()
    fireEvent.keyDown(container.querySelector('.rig-env')!, { key: 'ArrowRight' })
    expect(enveloppe()).toBe('Registre du Commerce')
    fireEvent.keyDown(container.querySelector('.rig-env')!, { key: 'ArrowLeft' })
    expect(enveloppe()).toBe('Me SERRANO Philippe')
  })

  it("changer l'envoi vaut pour tous les documents de l'enveloppe, sur leurs lignes du tableau", () => {
    const { plan } = rendre()
    fireEvent.click(within(fiche()).getByRole('radio', { name: 'LR' }))
    expect(plan.mock.calls).toEqual([['editionModifier', { ligne: 1, canal: 'imp', mode: 'lr' }], ['editionModifier', { ligne: 2, canal: 'imp', mode: 'lr' }]])
  })

  it("un mode figé par la base reste montré, avec son motif", () => {
    rendre({ figees: [{ ligne: 1, canal: 'mode', cibleSeule: false, motif: 'Posé à la création.' }] })
    const lrar = within(fiche()).getByRole('radio', { name: 'LRAR' }) as HTMLButtonElement
    expect([lrar.disabled, lrar.getAttribute('aria-checked'), lrar.title]).toEqual([true, 'true', 'Lettre recommandée avec accusé de réception\nPosé à la création.'])
  })

  it('un document se retire et se rétablit ; celui que RIG v2 garde a son cadenas', () => {
    const { plan, redonner } = rendre()
    fireEvent.click(bouton('Retirer Publicite RCS (ouverture)'))
    expect(screen.getByRole('img', { name: 'Duplicata BODACC ne se retire pas' }).title).toBe('Déjà émise.')
    redonner({ editions: editions.map((e, i) => i === 1 ? { ...e, retiree: true } : e) })
    fireEvent.click(bouton('Rétablir Publicite RCS (ouverture)'))
    expect(plan.mock.calls).toEqual([['editionSupprimer', { ligne: 1 }], ['editionRetablir', { ligne: 1 }]])
  })

  it("une erreur empêche de cacheter ; un courriel sans modèle se règle sur place", () => {
    const { plan } = rendre({ erreurs: [SANS_MODELE] })
    fireEvent.click(bouton('TRANSNORD SA, à régler'))
    fireEvent.click(bouton('Cacheter'))
    expect([enveloppe(), screen.getByText('À régler avant de cacheter') !== null]).toEqual(['TRANSNORD SA', true])
    fireEvent.change(screen.getByRole('combobox', { name: 'Modèle du courriel' }), { target: { value: 'Facture' } })
    expect(plan.mock.calls).toEqual([['editionModifier', { ligne: 4, canal: 'mel', modele: 'Facture' }]])
  })

  it('une autre erreur se corrige dans le tableau, ouvert sur ce destinataire ; la relecture attend', () => {
    const { container } = rendre({ erreurs: [{ ligne: 3, canal: 'imp', message: 'Imprimante incorrecte.' }] })
    fireEvent.click(bouton('Cacheter'))
    fireEvent.click(bouton('Corriger dans le tableau'))
    expect([container.querySelector('.rig-env'), container.querySelector('.rig-editions__doc')!.textContent]).toEqual([null, 'Registre du Commerce'])
    fireEvent.click(screen.getByRole('radio', { name: 'Enveloppes 3' }))
    expect(screen.getByText('1 sur 3 cachetée')).toBeTruthy()
  })

  it("un document se lit en grand : son envoi, qui d'autre le reçoit, et que son texte n'est pas là ; Échap le repose", () => {
    const { container } = rendre()
    fireEvent.click(bouton('Publicite RCS (ouverture)'))
    const page = screen.getByRole('complementary', { name: 'Publicite RCS (ouverture)' })
    expect(page.textContent).toContain('Impression×1, LRAR · GREFFE-01')
    expect(page.textContent).toContain('Page schématique')
    expect(within(page).getByRole('button', { name: 'Registre du Commerce' })).toBeTruthy()
    const ailleurs = vi.fn()
    window.addEventListener('keydown', ailleurs)
    fireEvent.keyDown(bouton('Reposer'), { key: 'Escape' })
    window.removeEventListener('keydown', ailleurs)
    // L'Echap du panneau ne ferme pas aussi l'affaire.
    expect([ailleurs.mock.calls.length, enveloppe(), container.querySelector('.rig-env__lecture')]).toEqual([0, 'Me SERRANO Philippe', null])
  })

  it("elles ne partent que sur un envoi réussi : ni un refus, ni la démonstration", () => {
    const { redonner } = rendre({ envois: 2 })
    redonner({ envois: 2, avis: 'Non envoyé : ces éditions sont encore des exemples' })
    expect(enveloppe()).toBe('Me SERRANO Philippe')
    redonner({ envois: 3, avis: '2 éditions enregistrées.' })
    expect(screen.getAllByText('2 éditions enregistrées.')).toHaveLength(2)
    fireEvent.click(bouton('Revoir les enveloppes'))
    expect([enveloppe(), screen.getByText('0 sur 3 cachetée') !== null]).toEqual(['Me SERRANO Philippe', true])
  })
})

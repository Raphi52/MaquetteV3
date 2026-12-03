import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { EditionsDossier } from './Editions'
import type { DetailEdition, GestePlan, LigneEdition } from './types'

afterEach(cleanup)

// LE PANNEAU DES EDITIONS (demandes du 03/12/2026, conv-2338) : le tableau des editions de
// RIG v2 en panneau du BAS de la vue, qui se deplie. Le repli et la hauteur tenus par le C#
// sont joues par tests/PlanTravailCheck ; ici, le balisage rendu et les gestes remontes au
// plan de travail.

const vide: DetailEdition = {
  designation: '', attentionDe: '', adressePostale: '', typePapier: '', telephone: '', siren: '',
  natureCoffreFort: '', coffreFort: '', natureTribunalDigital: '', tribunalDigital: '', erreurTribunalDigital: '',
  courriel: '', conserverPjOrigine: false, observation: '',
}
function groupe(libelle: string, niveau: number): LigneEdition {
  return {
    destinataire: libelle, nomDocument: '', agrafage: false, coffreFort: false, tribunalDigital: false, envoiParMail: false,
    exemplaires: 0, imprimer: false, imprimante: '', fileImprimante: '', affAvantImpression: false, rectoVerso: false,
    fileDifferee: '', impressionSupplementaire: false, niveau, estGroupe: true, detail: null,
  }
}
function edition(destinataire: string, document: string, autres: Partial<LigneEdition> = {}): LigneEdition {
  return {
    ...groupe(destinataire, 2), estGroupe: false, nomDocument: document, exemplaires: 1, imprimer: true,
    imprimante: '\\\\srv-print\\GREFFE-01', fileImprimante: 'Production (PS)', fileDifferee: 'Production (PS)',
    detail: { ...vide, designation: destinataire }, ...autres,
  }
}
// La forme de ArbreDemo.Editions (Metier/ArbreGed.cs) : processus, dossier d'edition, destinataires.
const editions: LigneEdition[] = [
  groupe('Processus : MPC', 0),
  groupe('004176 SCI DU PARC', 1),
  edition('Monsieur le Procureur', 'Publicite Procureur : 1 LIR', {
    coffreFort: true, envoiParMail: true, rectoVerso: true,
    detail: { ...vide, designation: 'Monsieur le Procureur de la Republique', adressePostale: 'Parquet\nPlace Firmin Gautier',
              courriel: 'parquet@justice.fr', conserverPjOrigine: true },
  }),
  edition('Mme SIVERA Brigitte', 'Information par mail du JC', { imprimer: false, envoiParMail: true }),
  groupe('Facture du dossier', 1),
  edition('SCI DU PARC', 'Facture : SCI DU PARC'),
]

function rendre(e: LigneEdition[] = editions, replie = false, hauteur = 280) {
  const plan = vi.fn<GestePlan>()
  const r = render(<EditionsDossier editions={e} replie={replie} hauteur={hauteur} plan={plan} />)
  return { ...r, plan, gestes: () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur ?? null]) }
}

describe('Panneau des editions : replie en barre', () => {
  it('la barre seule, tout entiere bouton : « editionsDeplier », le nombre d\'editions sans les groupes', () => {
    const { container, gestes } = rendre(editions, true)
    const panneau = container.querySelector('section')!
    expect(panneau.className).toBe('rig-vged__editions rig-vged__editions--replie')
    // Replie, il prend la hauteur de sa barre : ni hauteur posee, ni poignee, ni liste.
    expect(panneau.style.height).toBe('')
    expect([...panneau.children].map((e) => e.className)).toEqual(['rig-editions__barre'])
    const barre = panneau.querySelector('.rig-editions__barre')!
    expect(barre.textContent).toBe('Éditions3')
    expect(barre.getAttribute('aria-expanded')).toBe('false')
    expect(barre.getAttribute('title')).toBe('Déplier les éditions')
    expect(barre.querySelector('.rig-editions__nombre')!.getAttribute('title')).toBe('3 éditions')
    fireEvent.click(barre)
    expect(gestes()).toEqual([['editionsDeplier', null]])
  })

  it('sans edition, la barre n\'a pas de nombre', () => {
    const { container } = rendre([], true)
    expect(container.querySelector('.rig-editions__nombre')).toBeNull()
  })
})

describe('Panneau des editions : deplie', () => {
  it('la poignee, la barre au meme endroit, qui remonte « editionsReplier », puis la liste et le detail', () => {
    const { container, gestes } = rendre(editions, false, 320)
    const panneau = container.querySelector('section')!
    expect(panneau.className).toBe('rig-vged__editions')
    expect(panneau.style.height).toBe('320px')
    expect([...panneau.children].map((e) => e.className))
      .toEqual(['rig-editions__poignee', 'rig-editions__barre', 'rig-editions__panneau'])
    const barre = panneau.querySelector('.rig-editions__barre')!
    expect(barre.textContent).toBe('Éditions3')
    expect(barre.getAttribute('aria-expanded')).toBe('true')
    expect(barre.getAttribute('title')).toBe('Replier les éditions')
    fireEvent.click(barre)
    expect(gestes()).toEqual([['editionsReplier', null]])
  })

  it('la poignee : glisser vers le HAUT agrandit, depuis la hauteur RENDUE ; lachee, elle ne suit plus', () => {
    const { container, gestes } = rendre(editions, false, 900)
    // Une fenetre basse plafonne le panneau sous la hauteur du C# : on part de ce qui est rendu.
    container.querySelector('section')!.getBoundingClientRect = () => ({ height: 400 }) as DOMRect
    const poignee = container.querySelector('.rig-editions__poignee')!
    fireEvent.pointerMove(poignee, { clientY: 500 })
    expect(gestes()).toEqual([])
    fireEvent.pointerDown(poignee, { clientY: 600 })
    fireEvent.pointerMove(poignee, { clientY: 560 })
    fireEvent.pointerMove(poignee, { clientY: 650.4 })
    fireEvent.pointerUp(poignee, { clientY: 650 })
    fireEvent.pointerMove(poignee, { clientY: 300 })
    expect(gestes()).toEqual([['editionsHauteur', 440], ['editionsHauteur', 350]])
  })

  it('les groupes de RIG v2 en intertitres, puis une ligne par edition : destinataire, document, canaux', () => {
    const { container } = rendre()
    expect(container.querySelector('.rig-editions__carte--liste > .rig-suivi__titre')!.textContent).toBe('À envoyer · 3')
    expect([...container.querySelectorAll('.rig-editions__liste > li')].map((li) => li.className)).toEqual([
      'rig-editions__groupe rig-editions__groupe--n0', 'rig-editions__groupe rig-editions__groupe--n1', '', '',
      'rig-editions__groupe rig-editions__groupe--n1', '',
    ])
    const lignes = [...container.querySelectorAll('.rig-editions__ligne')]
    expect(lignes.map((l) => [
      l.querySelector('.rig-editions__dest')!.textContent,
      l.querySelector('.rig-editions__doc')!.textContent,
      [...l.querySelectorAll('.rig-editions__canal')].map((c) => c.textContent),
    ])).toEqual([
      ['Monsieur le Procureur', 'Publicite Procureur : 1 LIR', ['Impression ×1', 'Coffre-fort', 'Courriel']],
      ['Mme SIVERA Brigitte', 'Information par mail du JC', ['Courriel']],
      ['SCI DU PARC', 'Facture : SCI DU PARC', ['Impression ×1']],
    ])
  })

  it('le detail attend un choix ; un clic montre l\'envoi et le destinataire, un second clic le referme', () => {
    const { container, gestes } = rendre()
    const detail = () => container.querySelector('.rig-editions__carte--detail')!
    expect(detail().querySelector('.rig-suivi__vide')!.textContent).toBe('Choisissez une édition pour voir son envoi et son destinataire.')
    const procureur = container.querySelectorAll('.rig-editions__ligne')[0]!
    fireEvent.click(procureur)
    expect(procureur.className).toBe('rig-editions__ligne rig-editions__ligne--actif')
    expect(procureur.getAttribute('aria-pressed')).toBe('true')
    const champs = (i: number) => [...detail().querySelectorAll('.rig-editions__champs')[i]!.children]
      .map((c) => [c.querySelector('dt')!.textContent, c.querySelector('dd')!.textContent])
    expect([...detail().querySelectorAll('.rig-editions__sous-titre')].map((t) => t.textContent)).toEqual(['Envoi', 'Destinataire'])
    expect(champs(0)).toEqual([
      ['Document', 'Publicite Procureur : 1 LIR'], ['Canaux', 'Impression ×1, Coffre-fort, Courriel'],
      ['Exemplaires', '1'], ['Imprimante', '\\\\srv-print\\GREFFE-01'], ['File ou imprimante', 'Production (PS)'],
      ['File différée', 'Production (PS)'], ['Options', 'recto/verso'],
    ])
    // Seuls les champs renseignes du destinataire, l'adresse sur ses lignes.
    expect(champs(1)).toEqual([
      ['Désignation', 'Monsieur le Procureur de la Republique'], ['Adresse postale', 'Parquet\nPlace Firmin Gautier'],
      ['Courriel', 'parquet@justice.fr'], ["PJ au format d'origine", 'conservées, sans conversion en PDF'],
    ])
    fireEvent.click(procureur)
    expect(procureur.className).toBe('rig-editions__ligne')
    expect(detail().querySelector('.rig-editions__champs')).toBeNull()
    // Choisir une edition est un etat de l'ecran : rien ne part au C#.
    expect(gestes()).toEqual([])
  })

  it('une edition qui ne s\'imprime pas le dit, sans imprimante ni file', () => {
    const { container } = rendre()
    fireEvent.click(container.querySelectorAll('.rig-editions__ligne')[1]!)
    expect([...container.querySelectorAll('.rig-editions__carte--detail .rig-editions__champs')[0]!.children]
      .map((c) => c.querySelector('dt')!.textContent + ' : ' + c.querySelector('dd')!.textContent))
      .toEqual(['Document : Information par mail du JC', 'Canaux : Courriel', 'Impression : aucune'])
  })

  it('sans edition : la liste le dit, pas de carte de detail', () => {
    const { container } = rendre([groupe('Processus : MPC', 0)])
    expect(container.querySelector('.rig-editions__carte--liste .rig-suivi__vide')!.textContent).toBe('Aucune édition sur ce dossier.')
    expect(container.querySelector('.rig-editions__carte--detail')).toBeNull()
    expect(container.querySelector('.rig-editions__intitule')!.textContent).toBe('Éditions')
  })
})

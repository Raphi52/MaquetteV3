import { afterEach, describe, expect, it, onTestFinished, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { EcranGestionAudiences } from './EcranGestionAudiences'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

/** Le presse-papiers et le téléchargement espionnés : ce que « Copier » et « Exporter » de la barre de sélection reçoivent. */
function espionnerCopieExport() {
  const copier = vi.fn().mockResolvedValue(undefined)
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: copier } })
  const telecharger = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
  const url = URL.createObjectURL
  const revoquer = URL.revokeObjectURL
  URL.createObjectURL = vi.fn(() => 'blob:test')
  URL.revokeObjectURL = vi.fn()
  onTestFinished(() => {
    delete (navigator as { clipboard?: unknown }).clipboard
    telecharger.mockRestore()
    URL.createObjectURL = url
    URL.revokeObjectURL = revoquer
  })
  return { copier, telecharger }
}

// La demonstration du pont (Pont/EcranGestionAudiences.cs, Exemple), telle que le pont la serialise : sans mode (cabinet: null).
const l = (jour: string, date: string, heure: string, type: string, codeCabinet: string, typeCabinet: string, juge: string, section: string,
           chambre: string, greffier: string, typeClassement: string, pub: boolean, auteurSuppression: string, dateSuppression: string,
           envoiSuppression: string, cabinet: boolean | null = null) =>
  ({ jour, date, heure, type, codeCabinet, typeCabinet, juge, section, chambre, greffier, typeClassement, public: pub, auteurSuppression,
     dateSuppression, envoiSuppression, cabinet })
const exemple = {
  mode: 'demo', message: null, total: 5,
  lignes: [
    l('Lundi', '14/09/2026', '09h00', 'Audience de procedure', 'CAB-01', 'Cabinet du president', 'Mme LEROY', '1re section', '1re chambre', 'M. PETIT', 'Renvoi', true, '', '', ''),
    l('Lundi', '14/09/2026', '10h30', 'Audience publique', 'CAB-01', 'Cabinet du president', 'Mme LEROY', '1re section', '1re chambre', 'M. PETIT', 'Mise en delibere', true, '', '', ''),
    l('Mardi', '15/09/2026', '14h00', 'Cabinet du juge', 'CAB-03', 'Cabinet du rapporteur', 'M. DUVAL', '2e section', '2e chambre', 'Mme FAURE', 'Renvoi', false, '', '', ''),
    l('Jeudi', '17/09/2026', '09h30', 'Audience publique', '', '', 'M. DUVAL', '2e section', '2e chambre', '', 'Radiation', true, 'rvilain', '02/09/2026', 'Envoye'),
    l('Vendredi', '18/09/2026', '11h00', 'Audience de procedure', 'CAB-02', 'Cabinet du president', 'Mme LEROY', '3e section', '1re chambre', 'M. PETIT', 'Clos', true, '', '', ''),
  ],
}

/** L'ecran monte, une fois les lignes du pont arrivees. */
async function ouvrir(vue: unknown = exemple) {
  const pont = installerFauxPont({ 'EcranGestionAudiences.Vue': () => vue })
  const rendu = render(<EcranGestionAudiences />)
  await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGestionAudiences.Vue'))
  // La vue arrivee : ses lignes affichees, ou (sans ligne) la provenance dite.
  await vi.waitFor(() => expect(rendu.container.querySelectorAll('tbody tr:not(.rig-lm-detail):not(.rig-table__ligne--inerte)').length
                                + rendu.container.querySelectorAll('.rig-eg-note').length).toBeGreaterThan(0))
  return rendu
}

const espaces = (t: string | null | undefined) => (t ?? '').replace(/\s/g, ' ')
const entetes = (c: HTMLElement) => [...c.querySelectorAll('thead th')].map((th) => th.textContent)
/** La phrase de synthese : « n sur max maximum », puis les publiques et les supprimees. */
const synthese = (c: HTMLElement) => espaces(c.querySelector('.rig-lm-synthese')!.textContent)
const rangees = (c: HTMLElement) => [...c.querySelectorAll<HTMLTableRowElement>('tbody tr:not(.rig-lm-detail)')]
const options = (libelle: string) =>
  [...(screen.getByLabelText(libelle) as HTMLSelectElement).options].map((o) => o.textContent)
/** Les colonnes secondaires d'une rangee, dans sa ligne depliee : [libelle, valeur]. */
function deplier(rangee: HTMLTableRowElement): string[][] {
  fireEvent.click(within(rangee).getByRole('button', { name: 'Deplier la ligne' }))
  return [...rangee.nextElementSibling!.querySelectorAll('.rig-lm-champ')].map((c) => [
    c.querySelector('.rig-lm-champ__libelle')!.textContent!, c.querySelector('.rig-lm-champ__valeur')!.textContent!])
}

describe('EcranGestionAudiences', () => {
  it('affiche les cinq audiences en mode cabinets ; les treize colonnes v2, Greffier compris, entre la ligne et sa ligne depliee', async () => {
    const { container } = await ouvrir()
    expect(synthese(container)).toBe('5 sur 100 maximum · 4 publiques · 1 supprimee')
    expect(entetes(container)).toEqual(['', '', 'Jour', 'Date', 'Heure', 'Type', 'Juge', 'Type de classement'])
    const premiere = rangees(container)[0]!
    expect([...premiere.querySelectorAll('td:not(.rig-lm-cellule-case)')].slice(1, 4).map((td) => td.textContent)).toEqual(['Lundi', '14/09/2026', '09h00'])
    expect(premiere.querySelector('.rig-lm-pastille')!.textContent).toBe('Audience de procedure')
    // Le juge est une personne : avatar et nom.
    expect(premiere.querySelector('.rig-lm-identite__nom')!.textContent).toBe('Mme LEROY')
    const classement = premiere.querySelector('.rig-lm-etat')!
    expect([classement.textContent, classement.className]).toEqual(['Renvoi', 'rig-lm-etat rig-lm-t-orange'])
    expect(deplier(premiere)).toEqual([
      ['Code de cabinet', 'CAB-01'], ['Greffier', 'M. PETIT'], ['Public', 'Oui'], ['Auteur suppression', '—'],
      ['Date suppression', '—'], ['Envoi suppression Infogreffe', '—'], ['Web (non dispo.)', 'non dispo.']])
    expect(premiere.nextElementSibling!.querySelector('td')!.getAttribute('colspan')).toBe('8')
    // L'audience supprimee : sans cabinet ni greffier, sa suppression dite.
    expect(deplier(rangees(container)[3]!)).toEqual([
      ['Code de cabinet', '—'], ['Greffier', '—'], ['Public', 'Oui'], ['Auteur suppression', 'rvilain'],
      ['Date suppression', '02/09/2026'], ['Envoi suppression Infogreffe', 'Envoye'], ['Web (non dispo.)', 'non dispo.']])
  })

  // conv-3050 : « il se passe rien quand je click sur un element de la liste » -- seul le chevron depliait la ligne.
  it('un clic sur la ligne la deplie comme son chevron ; un second la replie', async () => {
    const { container } = await ouvrir()
    const premiere = rangees(container)[0]!
    fireEvent.click(premiere.querySelectorAll('td')[2]!)
    expect(premiere.nextElementSibling?.className).toBe('rig-lm-detail')
    fireEvent.click(premiere.querySelectorAll('td')[2]!)
    expect(container.querySelector('.rig-lm-detail')).toBeNull()
  })

  it('hors mode cabinets, la colonne unique devient Section et Greffier disparait', async () => {
    const { container } = await ouvrir()
    fireEvent.click(screen.getByRole('button', { name: 'Recherche par cabinets' }))
    expect(entetes(container)[6]).toBe('Section')
    expect(entetes(container)).not.toContain('Juge')
    const premiere = rangees(container)[0]!
    expect(premiere.querySelectorAll('td:not(.rig-lm-cellule-case)')[5]!.textContent).toBe('1re section')
    const champs = deplier(premiere).map(([libelle]) => libelle)
    expect(champs).toHaveLength(6)
    expect(champs).not.toContain('Greffier')
  })

  it('les listes de choix sont les valeurs distinctes, triees comme Order()', async () => {
    await ouvrir()
    expect(options('Juge')).toEqual(['Tous', 'M. DUVAL', 'Mme LEROY'])
    expect(options('Type de classement')).toEqual(['Tous', 'Clos', 'Mise en delibere', 'Radiation', 'Renvoi'])
    // Un cabinet vide n'est pas propose.
    expect(options('Code de cabinet')).toEqual(['Tous', 'CAB-01', 'CAB-02', 'CAB-03'])
  })

  it('filtre par juge et par dates, et borne au nombre maximum', async () => {
    const { container } = await ouvrir()
    fireEvent.change(screen.getByLabelText('Juge'), { target: { value: 'M. DUVAL' } })
    expect(synthese(container)).toBe('2 sur 100 maximum · 1 publique · 1 supprimee')
    fireEvent.change(screen.getByLabelText('Juge'), { target: { value: '' } })

    fireEvent.change(screen.getByLabelText('Du'), { target: { value: '2026-09-15' } })
    fireEvent.change(screen.getByLabelText('Au'), { target: { value: '2026-09-17' } })
    expect(synthese(container)).toBe('2 sur 100 maximum · 1 publique · 1 supprimee')

    fireEvent.change(screen.getByLabelText('Nombre de resultats maximum'), { target: { value: '1' } })
    expect(synthese(container)).toBe('1 sur 1 maximum · 0 publique · 0 supprimee')
    // Une saisie illisible garde la derniere valeur lisible.
    fireEvent.change(screen.getByLabelText('Nombre de resultats maximum'), { target: { value: '' } })
    expect(synthese(container)).toBe('1 sur 1 maximum · 0 publique · 0 supprimee')
  })

  it('dit qu\'aucune audience ne repond, sur toute la largeur', async () => {
    const { container } = await ouvrir()
    fireEvent.change(screen.getByLabelText('Du'), { target: { value: '2027-01-01' } })
    const vide = screen.getByText('Aucune audience ne repond a ces filtres.')
    expect(vide.getAttribute('colspan')).toBe(String(entetes(container).length))
    expect(vide.parentElement!.className).toBe('rig-table__ligne--inerte')
    expect(synthese(container)).toBe('0 sur 100 maximum · 0 publique · 0 supprimee')
  })

  it('« Tout cocher », un filtre resserre la sélection, Copier et Exporter portent les cochées', async () => {
    const { container } = await ouvrir()
    const { copier, telecharger } = espionnerCopieExport()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('5sélectionnées')
    fireEvent.change(screen.getByLabelText('Aller a une audience…'), { target: { value: 'faure' } })
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('1sélectionnée')
    fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(copier).toHaveBeenCalledTimes(1))
    expect(String(copier.mock.calls[0]![0]).split('\r\n')[1]).toBe('Mardi\t15/09/2026\t14h00\tCabinet du juge\tM. DUVAL\tRenvoi\tnon\t')
    fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
    expect(telecharger).toHaveBeenCalledTimes(1)
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'audience du 15/09/2026 14h00' }))
    expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()
    expect(container.querySelectorAll('tbody .rig-lm-case--cochee')).toHaveLength(0)
  })

  it('les vues preregent le type d\'audience ; « Aller a une audience… » (Ctrl K) filtre la liste affichee', async () => {
    const { container } = await ouvrir()
    const groupe = screen.getByRole('group', { name: 'Vues' })
    expect([...groupe.querySelectorAll('.rig-lm-vue')].map((v) => espaces(v.textContent)))
      .toEqual(['Toutes 5', 'Audience de procedure 2', 'Audience publique 2', 'Cabinet du juge 1'])
    fireEvent.click(within(groupe).getByRole('button', { name: 'Audience publique 2' }))
    expect((screen.getByLabelText('Type d\'audience') as HTMLSelectElement).value).toBe('Audience publique')
    expect(synthese(container)).toBe('2 sur 100 maximum · 2 publiques · 1 supprimee')
    fireEvent.click(within(groupe).getByRole('button', { name: 'Toutes 5' }))
    expect((screen.getByLabelText('Type d\'audience') as HTMLSelectElement).value).toBe('')

    const champ = screen.getByLabelText('Aller a une audience…')
    const touche = new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true, cancelable: true })
    window.dispatchEvent(touche)
    expect(touche.defaultPrevented).toBe(true)
    expect(document.activeElement).toBe(champ)
    fireEvent.change(champ, { target: { value: 'faure' } })
    expect(rangees(container).map((r) => r.querySelectorAll('td:not(.rig-lm-cellule-case)')[1]!.textContent)).toEqual(['Mardi'])
    expect([...container.querySelectorAll('.rig-lm-pied > :not(.rig-lm-pied__source)')].map((e) => espaces(e.textContent)))
      .toEqual(['1 audience affichee', 'Publiques 0', 'Supprimees 0'])
    // Sans casse ni accents, comme la Recherche d'affaires : « procédure » trouve les deux « Audience de procedure ».
    fireEvent.change(champ, { target: { value: 'procédure' } })
    expect(rangees(container).map((r) => r.querySelectorAll('td:not(.rig-lm-cellule-case)')[1]!.textContent)).toEqual(['Lundi', 'Vendredi'])
  })

  it('branche a la base : aucune mention d\'exemple ; la bascule choisit le mode de RIG v2 (cabinets ou audiences supprimes)', async () => {
    const { container } = await ouvrir({
      mode: 'serveur', message: null, total: 2,
      lignes: [
        l('Mardi', '03/03/2026', '09:00', 'CAB', 'C1 - Cabinet un', 'CAB', 'J1 - M. MARTIN Paul', '', '', 'G1 - Mme DURAND Anne', '', false, 'agent.x', '04/03/2026', '', true),
        l('Jeudi', '05/03/2026', '14:00', 'AUD', '', '', '', 'S1', '01 - Chambre un', '', 'REN', true, 'agent.y', '06/03/2026', '07/03/2026', false),
      ],
    })
    expect(screen.queryByRole('note')).toBeNull()
    expect(rangees(container).map((r) => r.querySelectorAll('td:not(.rig-lm-cellule-case)')[1]!.textContent)).toEqual(['Mardi'])
    fireEvent.click(screen.getByRole('button', { name: 'Recherche par cabinets' }))
    expect(rangees(container).map((r) => r.querySelectorAll('td:not(.rig-lm-cellule-case)')[1]!.textContent)).toEqual(['Jeudi'])
  })

  // En base, la recherche de RIG v2 est faite par le serveur (lot 9 du parcours complet) : « Rechercher » envoie les CODES (chambre,
  // classement, juge par son numero) et les dates ; les lignes affichees sont celles qu'il rend, sans filtre de l'ecran.
  it('en base, « Rechercher » envoie les criteres en codes au serveur et montre ce qu\'il rend ; sans date de debut, son motif', async () => {
    const audience = { ...l('Mardi', '10/03/2026', '09:00', 'AU', '', '', '', 'K.A', 'K - Chambre K', '', 'R1;X1', true, 'agent.y', '11/03/2026', '', false),
                       codeChambre: 'K', codeCab: '', idJuge: null }
    const autre = { ...l('Jeudi', '12/03/2026', '10:00', 'AU', '', '', '', 'H.A', 'H - Chambre H', '', 'X1', true, 'agent.y', '13/03/2026', '', false),
                    codeChambre: 'H', codeCab: '', idJuge: null }
    const rechercher = vi.fn((...args: unknown[]) => (args[0] as { audienceDu: string | null }).audienceDu === null
      ? { mode: 'serveur', message: 'Aucune recherche : RIG v2 cherche à partir d\'une date de début, d\'audience ou de suppression.', total: 0, lignes: [] }
      : { mode: 'serveur', message: null, total: 1, lignes: [audience] })
    installerFauxPont({
      'EcranGestionAudiences.Vue': () => ({ mode: 'serveur', message: null, total: 2, lignes: [audience, autre] }),
      'EcranGestionAudiences.Rechercher': rechercher,
    })
    const { container } = render(<EcranGestionAudiences />)
    fireEvent.click(await screen.findByRole('button', { name: 'Recherche par cabinets' }))
    expect(rangees(container)).toHaveLength(2)
    // Les criteres portent les codes : la chambre « K », chaque classement admis separement.
    const valeurs = (libelle: string) => [...(screen.getByLabelText(libelle) as HTMLSelectElement).options].map((o) => [o.value, o.textContent])
    expect(valeurs('Chambre')).toEqual([['', 'Toutes'], ['H', 'H - Chambre H'], ['K', 'K - Chambre K']])
    expect(valeurs('Type de classement')).toEqual([['', 'Tous'], ['R1', 'R1'], ['X1', 'X1']])
    fireEvent.click(screen.getByRole('button', { name: 'Rechercher' }))
    expect((await screen.findByRole('status')).textContent).toContain('Aucune recherche')
    expect(container.querySelector('.rig-table__vide')!.textContent).toBe('Aucune audience ne repond a ces filtres.')
    fireEvent.change(screen.getByLabelText('Du'), { target: { value: '2026-03-01' } })
    fireEvent.change(screen.getByLabelText('Au'), { target: { value: '2026-03-31' } })
    fireEvent.change(screen.getByLabelText('Chambre'), { target: { value: 'K' } })
    fireEvent.change(screen.getByLabelText('Type de classement'), { target: { value: 'R1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Rechercher' }))
    await vi.waitFor(() => expect(rangees(container).map((r) => r.querySelectorAll('td:not(.rig-lm-cellule-case)')[1]!.textContent)).toEqual(['Mardi']))
    expect(rechercher).toHaveBeenLastCalledWith({ cabinets: false, audienceDu: '2026-03-01', audienceAu: '2026-03-31', suppressionDu: null,
      suppressionAu: null, type: null, chambre: 'K', section: null, juge: null, codeCabinet: null, typeClassement: 'R1', max: 100 })
  })

  it('base injoignable : le motif, aucune ligne', async () => {
    const { container } = await ouvrir({ mode: 'erreur', message: 'Le serveur ne répond pas.', total: 0, lignes: [] })
    expect(screen.getByRole('alert').textContent).toContain('Le serveur ne répond pas.')
    expect(synthese(container)).toBe('0 sur 100 maximum · 0 publique · 0 supprimee')
  })

  it('un type de classement vide laisse sa cellule vide : aucune puce sans texte (RIG_DEV, lot 10 du plan-d19f5870)', async () => {
    const { container } = await ouvrir({ ...exemple, lignes: exemple.lignes.map((x, i) => (i === 1 ? { ...x, typeClassement: '' } : x)) })
    const classementDe = (heure: string) => {
      const tr = rangees(container).find((r) => r.textContent!.includes(heure))!
      return tr.cells[tr.cells.length - 1]!
    }
    expect(classementDe('09h00').querySelector('.rig-lm-etat')!.textContent).toBe('Renvoi')
    expect(classementDe('10h30').querySelector('.rig-lm-etat')).toBeNull()
    expect(classementDe('10h30').textContent).toBe('')
  })
})

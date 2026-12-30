import { afterEach, describe, expect, it, onTestFinished, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { EcranActeurs, type VueActeurs } from './EcranActeurs'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone, valeurAffichee } from '../test/zones'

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

// Valeurs attendues : celles de l'ecran Blazor (EcranActeurs.razor) : 5 acteurs dont 4 actifs.
const valeur = valeurAffichee
const puces = (c: HTMLElement) => [...c.querySelectorAll('.rig-chip')].map((p) => p.textContent)

// Sans serveur, le pont rend le mode « demo » : l'ecran montre ses acteurs d'exemple, marques (Pont/EcranActeursBase.cs).
const Demo: VueActeurs = { mode: 'demo', message: null, acteurs: [], total: 0 }
async function ouvrir(v: VueActeurs = Demo) {
  const pont = installerFauxPont({ 'EcranActeurs.Acteurs': () => v })
  const r = render(<EcranActeurs />)
  await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranActeurs.Acteurs'))
  await vi.waitFor(() => expect(compte(r.container)).not.toBe('0 acteur'))
  return r
}
const compte = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')!.textContent
const lignes = (c: HTMLElement) => [...c.querySelectorAll<HTMLElement>('tbody tr')]
const ligne = (nom: string) => fireEvent.click(screen.getAllByText(nom, { selector: '.rig-lm-identite__nom' })[0]!)
const fiche = (c: HTMLElement) => c.querySelector('.rig-lm-fiche__nom')?.textContent ?? null

/** Un acteur lu en base, aux champs du pont. */
const lu = (abrege: string, type: string, cle: string, actif = true) => ({
  abrege, civilite: 'MR', nom: abrege + 'NOM', prenom: '', complementNom: '', adresse: '', tel: '', fax: '', mail: '', qualif: '', statut: '',
  chambre: '', section: '', debut: '', fin: null, bureau: '', nomCoffre: '', actif, type, siren: '', utilisateur: '', cle,
})

describe('EcranActeurs', () => {
  it('affiche les acteurs actifs ; un clic montre la fiche du mandataire LEROY a droite, un second la ferme', async () => {
    const { container } = await ouvrir()
    expect(compte(container)).toBe('4 acteurs')
    expect(lignes(container)).toHaveLength(4)
    expect(fiche(container)).toBeNull()
    ligne('Maitre LEROY Antoine')
    expect(fiche(container)).toBe('Maitre LEROY Antoine')
    expect(valeur('Debut de fonction')).toBe('08/01/2018')
    expect(valeur('Fin de fonction')).toBe('—')
    expect(valeur('SIREN')).toBe('402 118 553')
    expect(puces(container)).toEqual([
      'Administrateur judiciaire', 'Commissaire a l\'execution du plan',
      'Commissaire priseur', 'Mandataire conciliation', 'RDC liquidation MDJ',
    ])
    // Statuts : Distinct().Order() apres « Tous ».
    expect([...(screen.getByLabelText('Statut', { selector: 'select' }) as HTMLSelectElement).options].map((o) => o.text))
      .toEqual(['Tous', 'En fonction', 'Retiree'])
    expect(screen.getByRole('note').textContent).toContain('de démonstration')
    ligne('Maitre LEROY Antoine')
    expect(fiche(container)).toBeNull()
  })

  it('la barre cherche un nom, parcourt la liste aux fleches, et les types d\'acteur en sont les puces', async () => {
    const { container } = await ouvrir()
    const champ = screen.getByLabelText('Rechercher un nom, un abrégé…') as HTMLInputElement
    fireEvent.change(champ, { target: { value: 'bla' } })
    expect(lignes(container)).toHaveLength(1)
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(fiche(container)).toBe('Maitre BLANC Sophie')
    fireEvent.change(champ, { target: { value: '' } })
    fireEvent.keyDown(champ, { key: 'ArrowUp' })
    expect(fiche(container)).toBe('Maitre LEROY Antoine')
    // Les types presents parmi les actifs, avec leur compte ; un mot ecrit dans la barre pose aussi un choix du panneau.
    expect([...container.querySelectorAll('.rig-lm-vue')].map((p) => p.textContent)).toEqual(['Greffier 1', 'Juge 1', 'Mandataire 2'])
    // « manda » ne trouve aucun nom : le type reste offert, Tab le pose.
    fireEvent.change(champ, { target: { value: 'manda' } })
    expect(compte(container)).toBe('0 acteur')
    fireEvent.keyDown(champ, { key: 'Tab' })
    expect(compte(container)).toBe('2 acteurs')
    fireEvent.change(champ, { target: { value: '2e' } })
    fireEvent.keyDown(champ, { key: 'Tab' })
    expect([...container.querySelectorAll('.rig-lm-jeton')].map((j) => j.textContent)).toEqual(['Mandataire', 'Chambre : 2e'])
    expect(lignes(container)).toHaveLength(1)
  })

  it('« Tout cocher » sans ouvrir de fiche ; la recherche resserre la sélection ; Copier et Exporter portent les cochées', async () => {
    const { container } = await ouvrir()
    const { copier, telecharger } = espionnerCopieExport()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('4sélectionnées')
    expect(fiche(container)).toBeNull()
    fireEvent.change(screen.getByLabelText('Rechercher un nom, un abrégé…'), { target: { value: 'bla' } })
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('1sélectionnée')
    fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(copier).toHaveBeenCalledTimes(1))
    expect(String(copier.mock.calls[0]![0]).split('\r\n')[1])
      .toBe('BLANC\tBLANC\tSophie\tMandataire\tAdministrateur judiciaire\t2e\tB\tEn fonction\t03 26 40 55 01\ts.blanc@exemple.fr')
    fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
    expect(telecharger).toHaveBeenCalledTimes(1)
    // Decocher la case de la ligne ne choisit pas l'acteur.
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'acteur Maitre BLANC Sophie (BLANC)' }))
    expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()
    expect(fiche(container)).toBeNull()
  })

  it('le type commande les champs : juge, greffier, expert inactif', async () => {
    const { container } = await ouvrir()
    ligne('M. PETIT Jean')
    expect(screen.queryByLabelText('SIREN')).toBeNull()
    expect(puces(container)).toHaveLength(12)

    ligne('Mme DUVAL Helene')
    expect(valeur('Compte utilisateur lie')).toBe('hduval')

    fireEvent.click(screen.getByRole('button', { name: 'Acteurs actifs uniquement' }))
    expect(compte(container)).toBe('5 acteurs')
    ligne('Mme MOREAU Claire')
    expect(valeur('Fin de fonction')).toBe('31/12/2024')
    expect(container.querySelector('.rig-lm-fiche__etat .rig-lm-etat')!.textContent).toBe('Inactif')
  })

  // Branche sur la base (lot 14) : les acteurs du pont, sans un exemple ; deux acteurs de meme abrege (deux tables) restent deux.
  it('en base, les acteurs lus et eux seuls, chacun par sa cle ; en panne, le motif et aucun acteur', async () => {
    const enBase: VueActeurs = { mode: 'serveur', message: null, total: 3,
      acteurs: [lu('J14A', 'Juge', 'Juge-1'), lu('J14A', 'Mandataire', 'Mandataire-1'), lu('X14', 'Expert', 'Expert-2', false)] }
    const { container } = await ouvrir(enBase)
    expect(compte(container)).toBe('2 acteurs')
    expect(screen.queryByText(/LEROY/)).toBeNull()
    expect(screen.queryByRole('note')).toBeNull()
    fireEvent.click(lignes(container)[1]!)
    expect(valeur('Type d\'acteur')).toBe('Mandataire')
    cleanup()
    retirerFauxPont()
    await ouvrirPanne()
  })

  // « Enregistrer les coordonnees » (lot 9 du parcours complet) : en base, telephone, fax et courriel partent au pont avec la cle de
  // la ligne ; fait, l'ecran relit la base ; refuse, le motif de RIG v2. La demonstration reste en lecture, sans bouton.
  it('en base, « Enregistrer les coordonnees » envoie la cle et les coordonnees, puis relit ; un refus est dit', async () => {
    let fait = false
    const enregistrer = vi.fn((...args: unknown[]) => {
      const tel = args[1] as string
      if (tel === '12') return { fait: false, message: '« Téléphone » : Numéro de téléphone invalide.', sansEcrivain: false, ids: [] }
      fait = true
      return { fait: true, message: 'Coordonnées du juge J14ANOM enregistrées.', sansEcrivain: false, ids: ['Parquetier-1'] }
    })
    const pont = installerFauxPont({
      'EcranActeurs.Acteurs': () => ({ mode: 'serveur', message: null, total: 1,
        acteurs: [{ ...lu('J14A', 'Parquetier', 'Parquetier-1'), tel: fait ? '0123456789' : '' }] }),
      'EcranActeurs.EnregistrerCoordonnees': enregistrer,
    })
    render(<EcranActeurs />)
    await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranActeurs.Acteurs'))
    await screen.findByText('MR J14ANOM')
    ligne('MR J14ANOM')
    const tel = await screen.findByLabelText('Telephone') as HTMLInputElement
    // « À saisir / À lire » (conv-2576) : les trois coordonnees se saisissent, le reste de la fiche se lit.
    expect(libellesZone('Coordonnees', 'à saisir')).toEqual(['Telephone', 'Fax', 'E-mail'])
    expect(libellesZone('Identite', 'à lire')).toEqual(['Civilite', 'Abrege', 'Nom', 'Prenom', 'Complement de nom', 'Adresse'])
    expect(libellesZone('Fonction', 'à saisir')).toBeNull()
    fireEvent.change(tel, { target: { value: '12' } })
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer les coordonnees' }))
    expect((await screen.findByRole('alert')).textContent).toBe('Refus « Téléphone » : Numéro de téléphone invalide.')
    fireEvent.change(screen.getByLabelText('Telephone'), { target: { value: '0123456789' } })
    fireEvent.change(screen.getByLabelText('E-mail'), { target: { value: 'juge@exemple.fr' } })
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer les coordonnees' }))
    expect((await screen.findByRole('status')).textContent).toBe('Coordonnées du juge J14ANOM enregistrées.')
    expect(enregistrer).toHaveBeenLastCalledWith('Parquetier-1', '0123456789', '', 'juge@exemple.fr')
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranActeurs.Acteurs')).toHaveLength(2)
    await vi.waitFor(() => expect(valeur('Telephone')).toBe('0123456789'))
    cleanup()
    retirerFauxPont()
    await ouvrir()
    ligne('Maitre LEROY Antoine')
    expect(document.querySelector('.rig-eg-zone--saisir')).toBeNull()
    expect(libellesZone('Identite', 'à lire')).toContain('Telephone')
    expect(screen.queryByRole('button', { name: 'Enregistrer les coordonnees' })).toBeNull()
  })
})

async function ouvrirPanne() {
  const panne: VueActeurs = { mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.', acteurs: [], total: 0 }
  const pont = installerFauxPont({ 'EcranActeurs.Acteurs': () => panne })
  const { container } = render(<EcranActeurs />)
  await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranActeurs.Acteurs'))
  await vi.waitFor(() => expect(screen.getByText(/ne répond pas/)).toBeTruthy())
  expect(compte(container)).toBe('0 acteur')
}

describe('La fiche d’un juge', () => {
  const champ = (titre: string, valeur = '', plus = {}) => ({ titre, section: 'Identité', nature: 'texte', taille: 35, obligatoire: false, valeur, choix: [], ...plus })
  const Roles = [{ code: '0', libelle: '0 - Non' }, { code: '1', libelle: '1 - Oui' }, { code: '9', libelle: '9 - Indéterminé' }]
  const ficheDe = (id: number, nom: string) => ({ mode: 'serveur', message: null, fiche: { id, champs: [champ('Nom', nom, { obligatoire: true }), champ('Abrégé', nom), champ('Actif', 'oui', { nature: 'case' }),
    champ('Juge rapporteur', '9', { section: 'Rôles', nature: 'choix', obligatoire: true, choix: Roles })] } })
  const vue: VueActeurs = { mode: 'serveur', message: null, total: 1, acteurs: [lu('J14A', 'Juge', 'Juge-7')] }

  it('montre ses champs, n’envoie que ceux qui changent, met le refus en rouge sur le sien ; « Supprimer » se confirme', async () => {
    let refus = true
    const enregistrer = vi.fn((..._: unknown[]) => refus
      ? { fait: false, message: "L'abrégé d'un juge doit être unique.", sansEcrivain: false, ids: [], erreurs: [{ champ: 'Identité › Abrégé', message: "L'abrégé d'un juge doit être unique.", id: null }] }
      : { fait: true, message: 'Juge X enregistré.', sansEcrivain: false, ids: ['7'] })
    const supprimer = vi.fn((..._: unknown[]) => ({ fait: true, message: 'Juge X supprimé.', sansEcrivain: false, ids: ['7'] }))
    installerFauxPont({ 'EcranActeurs.Acteurs': () => vue, 'FicheJuge.Lire': () => ficheDe(7, 'J14A'), 'FicheJuge.Enregistrer': enregistrer, 'FicheJuge.Supprimer': supprimer })
    render(<EcranActeurs />)
    fireEvent.click(await screen.findByText('MR J14ANOM', { selector: '.rig-lm-identite__nom' }))
    fireEvent.change(await screen.findByLabelText(/^Abrégé/), { target: { value: 'X' } })
    fireEvent.change(screen.getByLabelText(/^Juge rapporteur/), { target: { value: '1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Actif' }))
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    await vi.waitFor(() => expect(enregistrer).toHaveBeenCalledWith(7, { 'Abrégé': 'X', 'Juge rapporteur': '1', Actif: '' }))
    await vi.waitFor(() => expect(screen.getByLabelText('Abrégé').getAttribute('aria-invalid')).toBe('true'))
    refus = false
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    await vi.waitFor(() => expect(screen.queryByRole('button', { name: 'Abandonner la saisie' })).toBeNull())
    fireEvent.click(screen.getByRole('button', { name: 'Supprimer' }))
    expect(supprimer).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Oui, supprimer ce juge' }))
    await vi.waitFor(() => expect(supprimer).toHaveBeenCalledWith(7))
  })

  it('« Nouveau juge » ouvre une fiche vierge et la crée', async () => {
    const creer = vi.fn((..._: unknown[]) => ({ fait: true, message: 'Juge NEUF créé.', sansEcrivain: false, ids: ['8'] }))
    installerFauxPont({ 'EcranActeurs.Acteurs': () => vue, 'FicheJuge.Lire': (id) => ficheDe(Number(id), ''), 'FicheJuge.Enregistrer': creer })
    render(<EcranActeurs />)
    fireEvent.click(await screen.findByRole('button', { name: 'Nouveau juge' }))
    fireEvent.change(await screen.findByLabelText(/^Nom/), { target: { value: 'NEUF' } })
    fireEvent.click(screen.getByRole('button', { name: 'Créer le juge' }))
    await vi.waitFor(() => expect(creer).toHaveBeenCalledWith(0, { Nom: 'NEUF', Actif: 'oui', 'Juge rapporteur': '9' }))
    expect(await screen.findByText('Juge NEUF créé.')).toBeTruthy()
  })
})

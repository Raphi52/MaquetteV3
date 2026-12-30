import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranActualites, type VueActualites } from './EcranActualites'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone } from '../test/zones'

afterEach(() => { cleanup(); retirerFauxPont() })

const espaces = (t: string | null | undefined) => (t ?? '').replace(/\s/g, ' ')

// La liste et le depot partage vivent dans Pont/EcranActualites.cs (ecran a
// session), execute par tests/ActualitesCheck sur un depot jetable. Ici :
// l'ecran affiche la vue de la session et lui remonte chaque geste.
const types = [
  { code: 'fraude', libelle: 'Fraude', filet: 'alerte', aide: 'Vigilance nominative — reste affichee jusqu\'a retrait' },
  { code: 'info', libelle: 'Info', filet: 'attente', aide: 'Simple information — 7 jours' },
]

function vue(partiel: Partial<VueActualites> = {}): VueActualites {
  return {
    session: 's1', titre: '', message: '', type: 'info', auteur: 'Greffe', jours: '7', peutPublier: false, types,
    compteRendu: '', statutRendu: 'ok', cheminPartage: 'C:\\partage\\bulletins.json',
    liste: [{ filet: 'act-fraude', libelle: 'Fraude', titre: 'Alerte CNG', message: 'Vigilance', auteur: 'Greffe', horodatage: '17/09 08:40', retire: '—' }],
    ...partiel,
  }
}

describe('EcranActualites', () => {
  it('ouvre une session et affiche la liste, la source partagee et les types colores', async () => {
    const pont = installerFauxPont({ 'EcranActualites.Ouvrir': () => vue() })
    const { container } = render(<EcranActualites />)
    expect(screen.getByRole('status').closest('.rig-panneau')?.textContent).toContain('Chargement')
    await screen.findByText('Alerte CNG')
    expect(container.querySelector('.rig-criteres.rig-panneau textarea')).toBeTruthy()
    expect(container.querySelector('.rig-panneau .rig-panneau')).toBeNull()
    expect(pont.appels).toHaveBeenCalledWith('EcranActualites.Ouvrir')
    expect(espaces(container.querySelector('.rig-lm-synthese')!.textContent)).toBe('1 actualite · 1 epinglee · 1 alerte')
    expect(screen.getByText('C:\\partage\\bulletins.json')).toBeTruthy()
    // « À saisir / À lire » (conv-2576).
    expect(libellesZone(document.querySelector('.rig-criteres .rig-bloc__titre')!.textContent!, 'à saisir')).toEqual(
      ['Titre', 'Message', 'Type', 'Signature', 'Retirer apres (jours) — 0 = epingle'])
    expect(container.querySelector('.rig-eg-zone__detail')!.textContent).toBe('5 champs')
    const choix = container.querySelectorAll('.rig-actualite__choix')
    expect(choix[1]!.className).toBe('rig-actualite__choix rig-actualite__choix--pris')
    expect(choix[0]!.getAttribute('title')).toBe('Vigilance nominative — reste affichee jusqu\'a retrait')
    expect((screen.getByRole('button', { name: 'Publier l\'actualite' }) as HTMLButtonElement).disabled).toBe(true)
    expect(container.querySelectorAll('tbody tr')[0]!.querySelectorAll('td:not(.rig-lm-cellule-case)')[5]!.textContent).toBe('—')
  })

  it('liste moderne : type en pastille de sa couleur, signature en gras, pied des totaux', async () => {
    // fix-ok: test ajoute pour le socle des listes modernes (lot 7), pas un correctif.
    installerFauxPont({
      'EcranActualites.Ouvrir': () => vue({
        liste: [
          ...vue().liste,
          { filet: 'act-info', libelle: 'Info', titre: 'Fermeture jeudi', message: 'Le greffe ferme a 16 h.', auteur: 'Lucie Martin', horodatage: '18/09 09:10', retire: '25/09' },
          { filet: 'act-procedure', libelle: 'Procedure', titre: 'Nouveau formulaire', message: '', auteur: 'Greffe', horodatage: '18/09 09:30', retire: '30/09' },
          { filet: 'act-inconnu', libelle: 'Autre', titre: 'Essai', message: '', auteur: 'Greffe', horodatage: '18/09 10:00', retire: '19/09' },
        ],
      }),
    })
    const { container } = render(<EcranActualites />)
    await screen.findByText('Fermeture jeudi')
    expect(screen.getByText('Actualites publiees', { selector: '.rig-lm-titre' })).toBeTruthy()
    expect(espaces(container.querySelector('.rig-lm-synthese')!.textContent)).toBe('4 actualites · 1 epinglee · 1 alerte')
    expect(container.querySelector<HTMLElement>('.rig-lm-synthese')!.title).toBe('C:\\partage\\bulletins.json')
    const rangees = [...container.querySelectorAll('tbody tr')]
    // Procedure (filet dore) prend l'orange, la teinte du socle la plus proche ; un type inconnu reste lisible, en gris.
    expect(rangees.map((r) => r.querySelector('.rig-lm-pastille')!.className.split(' ')[1])).toEqual(['rig-lm-t-rouge', 'rig-lm-t-bleu', 'rig-lm-t-orange', 'rig-lm-t-gris'])
    expect(rangees.map((r) => r.querySelector('.rig-lm-identite__nom')!.textContent)).toEqual(['Greffe', 'Lucie Martin', 'Greffe', 'Greffe'])
    expect(rangees[1]!.querySelectorAll<HTMLTableCellElement>('td:not(.rig-lm-cellule-case)')[2]!.title).toBe('Le greffe ferme a 16 h.')
    expect(container.querySelectorAll('col')).toHaveLength(8)
    expect(espaces(container.querySelector('.rig-lm-pied')!.textContent)).toBe('4 actualites affichees' + 'Epinglees 1' + 'Alertes 1')
  })

  it('saisir, choisir un type et publier passent par la session ; le compte rendu s\'affiche', async () => {
    const pont = installerFauxPont({
      'EcranActualites.Ouvrir': () => vue(),
      'EcranActualites.Agir': (_s: unknown, geste: unknown, valeur: unknown) => {
        if (geste === 'Titre') return vue({ titre: String(valeur), peutPublier: true })
        if (geste === 'ChoisirType') return vue({ titre: 'INPI HS', peutPublier: true, type: 'fraude', jours: '0' })
        return vue({ compteRendu: 'Actualite publiee : elle s\'affichera sur l\'accueil des postes.' })
      },
    })
    const { container } = render(<EcranActualites />)
    await screen.findByText('Alerte CNG')

    fireEvent.input(screen.getByLabelText('Titre'), { target: { value: 'INPI HS' } })
    await waitFor(() => expect((screen.getByRole('button', { name: 'Publier l\'actualite' }) as HTMLButtonElement).disabled).toBe(false))
    expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Titre', 'INPI HS')

    fireEvent.click(screen.getByRole('button', { name: 'Fraude' }))
    // Choisir un type REPOSITIONNE la duree : le champ suit la session.
    await waitFor(() => expect((screen.getByLabelText(/^Retirer apres/) as HTMLInputElement).value).toBe('0'))

    fireEvent.click(screen.getByRole('button', { name: 'Publier l\'actualite' }))
    await screen.findByText('Actualite publiee : elle s\'affichera sur l\'accueil des postes.')
    expect(container.querySelector('.rig-alerte .rig-filet-v')!.className).toBe('rig-filet-v rig-filet-v--ok')
    // « Publier » a vide le titre dans la session : le champ est reecrit.
    expect((screen.getByLabelText('Titre') as HTMLInputElement).value).toBe('')
  })

  it('« Retirer » remonte la place de l\'actualite dans la liste', async () => {
    const pont = installerFauxPont({ 'EcranActualites.Ouvrir': () => vue(), 'EcranActualites.Agir': () => vue({ liste: [] }) })
    render(<EcranActualites />)
    fireEvent.click(await screen.findByRole('button', { name: 'Retirer' }))
    await screen.findByText('Aucune actualite. La premiere publiee s\'affichera sur l\'accueil de tous les postes.')
    expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Retirer', 0)
  })

  // Lot 20 (plan « RIG v3 100 % fonctionnel ») : sans serveur, la liste est le fichier partage ; l'ecran dit d'ou viennent les
  // actualites (SessionActualites.SourceV2), et marque « exemple » les deux actualites de depart (Pont/EcranActualites.cs).
  it('dit ou RIG v2 tient ses actualites et marque « exemple » les actualites de depart, pas celles redigees', async () => {
    const source = 'Démonstration : sans serveur, cette liste est le fichier partagé de la V3.'
    installerFauxPont({
      'EcranActualites.Ouvrir': () => vue({
        sourceV2: source,
        liste: [
          { ...vue().liste[0]!, exemple: true },
          { filet: 'act-info', libelle: 'Info', titre: 'Fermeture jeudi', message: '', auteur: 'Greffe', horodatage: '18/09 09:10', retire: '25/09', exemple: false },
        ],
      }),
    })
    const { container } = render(<EcranActualites />)
    await screen.findByText('Fermeture jeudi')
    expect(screen.getByRole('note').textContent).toBe(source)
    const rangees = [...container.querySelectorAll('tbody tr')]
    expect(rangees[0]!.querySelector('.rig-tcw__exemple')!.textContent).toBe('exemple')
    expect(rangees[1]!.querySelector('.rig-tcw__exemple')).toBeNull()
  })

  // Lot 5 du plan « Copie de dev de RIG v3 enrichie » : branche, l'ecran montre les actualites du greffe (NEWS_RIG) ; la saisie est celle
  // de RIG v2, signee du compte Windows (plus de champ Signature) ; « Retirer » se grise avec la raison de RIG v2.
  it('branche : la source est la base, sans champ Signature, « Retirer » grise avec la raison de RIG v2', async () => {
    const pont = installerFauxPont({
      'EcranActualites.Ouvrir': () => vue({
        mode: 'serveur', motifLecture: null, cheminPartage: 'Base du greffe 9201', sourceV2: 'Actualités du greffe lues dans sa base.', auteur: '', jours: '0',
        types: [{ code: 'INCIDENT', libelle: 'Incident', filet: 'act-panne', aide: 'Signalement' }, { code: 'INFO', libelle: 'Info', filet: 'act-info', aide: 'Information' }],
        type: 'INFO',
        liste: [
          { filet: 'act-info', libelle: 'Info', titre: 'Formation des agents', message: '', auteur: 'support', horodatage: '28/11/2026', retire: '—', id: 300008, pourquoiPas: '' },
          { filet: 'act-info', libelle: 'Info', titre: 'Nouveautes de la version', message: 'Deux greffes concernes.', auteur: 'support', horodatage: '26/11/2026', retire: '—',
            id: 300012, pourquoiPas: 'Vous ne pouvez pas modifier une actualité car celle-ci appartient à un autre greffe.' },
        ],
      }),
      'EcranActualites.Agir': () => vue({ mode: 'serveur', liste: [] }),
    })
    const { container } = render(<EcranActualites />)
    await screen.findByText('Formation des agents')
    expect(screen.queryByLabelText('Signature')).toBeNull()
    // La saisie de RIG v2 : « Du », « Au » et le lien, plus de duree en jours ; « Actualite activee » : « Retirer » la decoche.
    expect(screen.queryByLabelText(/jours/)).toBeNull()
    expect(screen.getByLabelText('Du')).toBeTruthy()
    expect(screen.getByLabelText(/^Au/)).toBeTruthy()
    expect(screen.getByLabelText('Lien')).toBeTruthy()
    expect(container.querySelector('.rig-eg-zone__detail')!.textContent).toBe('6 champs')
    expect(within(container.querySelector('aside')!).queryByRole('checkbox')).toBeNull()
    // « Modifier » se grise avec « Retirer » ; « Dupliquer » est ouvert a tous (OPE_RESULTAT._SelectionChanged).
    expect((screen.getAllByRole('button', { name: 'Modifier' }) as HTMLButtonElement[]).map((b) => b.disabled)).toEqual([false, true])
    expect((screen.getAllByRole('button', { name: 'Dupliquer' }) as HTMLButtonElement[]).map((b) => b.disabled)).toEqual([false, false])
    expect(screen.getByText('Base du greffe 9201', { selector: '.rig-alerte__detail' })).toBeTruthy()
    expect(container.querySelector('[role="note"]')!.textContent).toBe('Actualités du greffe lues dans sa base.')
    const boutons = screen.getAllByRole('button', { name: 'Retirer' }) as HTMLButtonElement[]
    expect(boutons.map((b) => b.disabled)).toEqual([false, true])
    expect(boutons[1]!.title).toBe('Vous ne pouvez pas modifier une actualité car celle-ci appartient à un autre greffe.')
    fireEvent.click(boutons[0]!)
    await waitFor(() => expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Retirer', 0))
  })

  // Refus du chef (lot 5) : RIG v2 a « Modifier... » complet et « Dupliquer... » (OPE_RESULTAT.Designer.cs:94-148).
  // fix-ok: tests ajoutes pour deux gestes neufs, rouges sur l'ecran d'origine (3 sur 9) puis verts ; la case « Actualite activee »
  // retiree (SoclePreferencesCheck:466-474 tient tout <input> brut pour un critere de recherche).
  const ligneBase = { filet: 'act-fraude', libelle: 'Alerte', titre: 'Portail INPI indisponible', message: 'Depuis 9 h.', auteur: 'agent',
    horodatage: '29/11/2026', retire: '02/12/2026', id: 300013, pourquoiPas: '' }
  const vueBase = (partiel: Partial<VueActualites> = {}) => vue({ mode: 'serveur', motifLecture: null, cheminPartage: 'Base du greffe 9201',
    auteur: '', jours: '0', type: 'ALERTE', du: '2026-11-29', au: '', lien: '', edition: 'ajout', liste: [ligneBase], ...partiel })

  it('branche : « Modifier » reprend l\'actualite, « Enregistrer la modification » remonte les dates corrigees', async () => {
    const pont = installerFauxPont({
      'EcranActualites.Ouvrir': () => vueBase(),
      'EcranActualites.Agir': (_s: unknown, geste: unknown, valeur: unknown) => {
        if (geste === 'Modifier') return vueBase({ edition: 'modification', titre: 'Portail INPI indisponible', message: 'Depuis 9 h.', au: '2026-12-02', peutPublier: true })
        if (geste === 'Au') return vueBase({ edition: 'modification', titre: 'Portail INPI indisponible', message: 'Depuis 9 h.', au: String(valeur), peutPublier: true })
        if (geste === 'Annuler') return vueBase()
        return vueBase({ compteRendu: 'Actualité « Portail INPI indisponible » modifiée.' })
      },
    })
    render(<EcranActualites />)
    fireEvent.click(await screen.findByRole('button', { name: 'Modifier' }))
    await screen.findByText('Modifier une actualite')
    expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Modifier', 0)
    expect((screen.getByLabelText('Titre') as HTMLInputElement).value).toBe('Portail INPI indisponible')
    expect((screen.getByLabelText(/^Au/) as HTMLInputElement).value).toBe('2026-12-02')
    expect(screen.queryByRole('button', { name: 'Publier l\'actualite' })).toBeNull()

    fireEvent.change(screen.getByLabelText(/^Au/), { target: { value: '2026-12-05' } })
    await waitFor(() => expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Au', '2026-12-05'))
    fireEvent.click(await screen.findByRole('button', { name: 'Enregistrer la modification' }))
    await screen.findByText('Actualité « Portail INPI indisponible » modifiée.')
    expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Enregistrer', null)
    expect(screen.getByText('Nouvelle actualite')).toBeTruthy()
  })

  it('branche : « Dupliquer » reprend la copie, « Publier la copie » l\'ecrit ; « Annuler » revient a la saisie neuve', async () => {
    const pont = installerFauxPont({
      'EcranActualites.Ouvrir': () => vueBase(),
      'EcranActualites.Agir': (_s: unknown, geste: unknown) => geste === 'Dupliquer'
        ? vueBase({ edition: 'duplication', titre: 'Portail INPI indisponible', message: 'Depuis 9 h.', type: '', peutPublier: true })
        : vueBase(),
    })
    render(<EcranActualites />)
    fireEvent.click(await screen.findByRole('button', { name: 'Dupliquer' }))
    await screen.findByText('Dupliquer une actualite')
    expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Dupliquer', 0)
    expect((screen.getByLabelText('Message') as HTMLTextAreaElement).value).toBe('Depuis 9 h.')
    expect(screen.getByRole('button', { name: 'Publier la copie' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Annuler' }))
    await screen.findByText('Nouvelle actualite')
    expect(pont.appels).toHaveBeenLastCalledWith('EcranActualites.Agir', 's1', 'Annuler', null)
    expect(screen.queryByRole('button', { name: 'Annuler' })).toBeNull()
  })

  it('branche en panne : le motif, aucune ligne', async () => {
    installerFauxPont({
      'EcranActualites.Ouvrir': () => vue({ mode: 'erreur', motifLecture: 'La base du greffe 9201 ne répond pas.', liste: [], sourceV2: '' }),
    })
    render(<EcranActualites />)
    await screen.findByText(/La base du greffe 9201 ne répond pas/)
    expect(screen.getByText(/Aucune actualite/)).toBeTruthy()
  })

  it('filtre rapide dans EnteteListe : filtre sur type, titre, message, auteur et garde la synthese coherente', async () => {
    installerFauxPont({
      'EcranActualites.Ouvrir': () => vue({
        liste: [
          { filet: 'act-fraude', libelle: 'Fraude', titre: 'Alerte CNG', message: 'Vigilance', auteur: 'Greffe', horodatage: '17/09 08:40', retire: '—', id: 1 },
          { filet: 'act-info', libelle: 'Info', titre: 'Fermeture jeudi', message: 'Le greffe ferme a 16 h.', auteur: 'Lucie Martin', horodatage: '18/09 09:10', retire: '25/09', id: 2 },
        ],
      }),
    })
    const { container } = render(<EcranActualites />)
    await screen.findByText('Fermeture jeudi')
    const champ = screen.getByLabelText('Aller a une actualite…')
    fireEvent.change(champ, { target: { value: 'lucie' } })
    expect(container.querySelectorAll('tbody tr')).toHaveLength(1)
    expect(screen.getByText('Fermeture jeudi')).toBeTruthy()
    expect(espaces(container.querySelector('.rig-lm-synthese')!.textContent)).toBe('1 actualite · 0 epinglee · 0 alerte')
    fireEvent.change(champ, { target: { value: 'vigilance' } })
    expect(container.querySelectorAll('tbody tr')).toHaveLength(1)
    expect(screen.getByText('Alerte CNG')).toBeTruthy()
    expect(espaces(container.querySelector('.rig-lm-synthese')!.textContent)).toBe('1 actualite · 1 epinglee · 1 alerte')
    fireEvent.change(champ, { target: { value: 'introuvable' } })
    expect(screen.getByText('Aucune des 2 actualites ne contient « introuvable ».')).toBeTruthy()
    expect(container.querySelector('tbody td.rig-table__vide')!.getAttribute('colspan')).toBe('8')
  })

  it('selection multiple : Tout cocher, Retirer la selection en ordre decroissant, grisé si non retirable, Copier et Exporter', async () => {
    const ecrire = vi.fn().mockResolvedValue(undefined)
    const avantClip = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    const retires: number[] = []
    const pont = installerFauxPont({
      'EcranActualites.Ouvrir': () => vue({
        mode: 'serveur',
        liste: [
          { filet: 'act-fraude', libelle: 'Fraude', titre: 'Actu 0', message: 'M0', auteur: 'A0', horodatage: '17/09', retire: '—', id: 10, pourquoiPas: '' },
          { filet: 'act-info', libelle: 'Info', titre: 'Actu 1', message: 'M1', auteur: 'A1', horodatage: '18/09', retire: '25/09', id: 20, pourquoiPas: 'Autre greffe' },
          { filet: 'act-info', libelle: 'Info', titre: 'Actu 2', message: 'M2', auteur: 'A2', horodatage: '19/09', retire: '26/09', id: 30, pourquoiPas: '' },
        ],
      }),
      'EcranActualites.Agir': (_s: unknown, geste: unknown, valeur: unknown) => {
        if (geste === 'Retirer') retires.push(Number(valeur))
        return vue({
          mode: 'serveur',
          liste: [{ filet: 'act-info', libelle: 'Info', titre: 'Actu 1', message: 'M1', auteur: 'A1', horodatage: '18/09', retire: '25/09', id: 20, pourquoiPas: 'Autre greffe' }],
        })
      },
    })
    try {
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
      const { container } = render(<EcranActualites />)
      await screen.findByText('Actu 2')
      expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()

      // Cocher uniquement la ligne non retirable : le bouton est grise avec son infobulle.
      fireEvent.click(screen.getByRole('checkbox', { name: "Cocher l'actualité Actu 1" }))
      const btnRetirer = screen.getByRole('button', { name: 'Retirer la sélection' }) as HTMLButtonElement
      expect(btnRetirer.disabled).toBe(true)
      expect(btnRetirer.title).toBe('Autre greffe')

      // Tout cocher -> toutes les lignes portent rig-lm-cochee, Copier copie les 3 lignes en TSV, Retirer agit en ordre decroissant (2 puis 0).
      fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
      expect([...container.querySelectorAll('tbody tr')].every((tr) => tr.className.includes('rig-lm-cochee'))).toBe(true)
      fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
      await waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
      expect(ecrire.mock.calls[0]![0]).toContain('Type\tTitre\tMessage\tSignature\tPublie\tRetire\r\nFraude\tActu 0')
      expect(screen.getByRole('button', { name: 'Exporter' })).toBeTruthy()

      fireEvent.click(screen.getByRole('button', { name: 'Retirer la sélection' }))
      await waitFor(() => expect(retires).toEqual([2, 0]))
      expect(pont.appels.mock.calls.filter((c) => c[2] === 'Retirer').map((c) => c[3])).toEqual([2, 0])
    } finally {
      if (avantClip) Object.defineProperty(navigator, 'clipboard', avantClip)
      else delete (navigator as { clipboard?: unknown }).clipboard
    }
  })
})

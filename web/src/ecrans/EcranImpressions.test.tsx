import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranImpressions, type VueImpressions } from './EcranImpressions'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

// Les regles (mise en file, cloture et impression en une fois par le moteur commun, relance, imprimantes declarees, retenue et liberation
// PaperCut, droits de RIG v2) sont celles du serveur, jouees par tests/EditionsImpressionCheck (SED-004 a SED-007, CA01 a CA05). Ici : l'ecran
// AFFICHE chaque partie que le pont rend et ENVOIE au pont le geste de la ligne choisie ou des lignes cochees. Numerotation des criteres : celle
// du lot 13 (carnet absent du poste), a recaler sur le carnet.

afterEach(() => { cleanup(); retirerFauxPont() })

const vue = (attenteActive = true): VueImpressions => ({
  mode: 'serveur', message: null,
  files: {
    mode: 'serveur', message: null,
    valeur: {
      files: [{
        groupe: 'G-1', lot: 'FILE_BANC', imprimante: 'IMP_ACCUEIL', ouverte: '2026-12-21T09:00:00', documents: 3, nePasImprimer: 0,
        detail: [
          { idEdition: 1, libelle: 'Pièce un', destinataire: 'Maître Jean', exemplaires: 1, imprimer: true, produit: false, phase: 'C' },
          { idEdition: 2, libelle: 'Pièce deux', destinataire: 'Maître Jean', exemplaires: 2, imprimer: true, produit: false, phase: 'C' },
          { idEdition: 3, libelle: 'Pièce trois', destinataire: 'Maître Jean', exemplaires: 1, imprimer: true, produit: true, phase: 'P' },
        ],
      }],
      lotsDifferes: ['FILE_BANC', 'FILE_ERREUR'], imprimantes: ['IMP_ACCUEIL', 'IMP_FANTOME'],
    },
  },
  lots: {
    mode: 'serveur', message: null,
    valeur: {
      erreurs: 1,
      lots: [{
        nom: 'FILE_ERREUR', direct: false, actif: true, imprimante: 'IMP_FANTOME', erreurs: 1,
        groupes: [{ groupe: 'G-2', lot: 'FILE_ERREUR', imprimante: 'IMP_FANTOME', phase: 'PZ', etat: 'Erreur', debut: '2026-12-21T09:00:00', fin: '2026-12-21T09:05:00',
                    editions: 1, imprimees: 0, relancable: true, motif: 'L\'imprimante « IMP_FANTOME » n\'est pas déclarée dans le greffe.' }],
      }],
      travaux: [{ id: 7, titre: 'Lot FILE_ERREUR', imprimante: 'IMP_FANTOME', soumis: '2026-12-21T09:05:00', fin: null, statut: 'ImpressionEchouee', fichiers: 1,
                  pages: 0, raison: 'L\'imprimante « IMP_FANTOME » n\'est pas déclarée dans le greffe.', utilisateur: 'banc', sortie: null }],
    },
  },
  imprimantes: {
    mode: 'serveur', message: null,
    valeur: { imprimantes: [{ nom: 'IMP_ACCUEIL', physique: 'ACCUEIL-ETAGE', typesPapier: ['A3', 'NORMAL'], reserveeAmitel: false, appels: 2 }],
              aDeclarer: [{ nom: 'IMP_FANTOME', editions: 0, groupes: 1, lots: 1 }] },
  },
  attente: {
    mode: 'serveur', message: null,
    valeur: attenteActive
      ? { actif: true, motif: null, imprimantes: [{ physique: 'ACCUEIL-ETAGE', retenir: true, enAttente: 1 }],
          impressions: [
            { id: 31, imprimante: 'ACCUEIL-ETAGE', titreLot: 'Lot FILE_BANC', titre: 'Lot FILE_BANC : 2 document(s)', retenue: '2026-12-21T10:00:00', documents: 2, feuilles: 2, imprimee: null, nePasImprimer: false },
            { id: 32, imprimante: 'ACCUEIL-ETAGE', titreLot: 'Lot FILE_BANC', titre: 'Déjà sortie', retenue: '2026-12-21T08:00:00', documents: 1, feuilles: 1, imprimee: '2026-12-21T08:30:00', nePasImprimer: false },
          ] }
      : { actif: false, motif: 'Papercut n\'est pas actif pour le moment.', imprimantes: [], impressions: [] },
  },
})

const fait = (message: string, ids: string[] = []) => ({ fait: true, message, sansEcrivain: false, ids })

describe('EcranImpressions', () => {
  it('SED-004 CA01 : montre la file ouverte et ses documents dans l\'ordre, ceux à produire marqués', async () => {
    installerFauxPont({ 'EcranImpressions.Lire': () => vue() })
    render(<EcranImpressions />)
    fireEvent.click(await screen.findByText('File FILE_BANC'))
    const choisie = screen.getByRole('region', { name: 'Ligne choisie' })
    const pieces = within(choisie).getAllByRole('listitem').map((li) => li.textContent)
    expect(pieces).toEqual(['Pièce un — Maître Jean · à produire', 'Pièce deux — Maître Jean · 2 exemplaires · à produire', 'Pièce trois — Maître Jean'])
  })

  it('SED-004 CA03 : « Imprimer la file en une fois » envoie la file et l\'imprimante choisie au pont, puis relit l\'écran', async () => {
    const faux = installerFauxPont({
      'EcranImpressions.Lire': () => vue(),
      'EcranImpressions.Agir': () => fait('File FILE_BANC imprimée en une fois : 3 documents, 4 pages sur « IMP_ACCUEIL » (ACCUEIL-ETAGE, imprimante simulée (fichier)).', ['G-1']),
    })
    render(<EcranImpressions />)
    fireEvent.click(await screen.findByText('File FILE_BANC'))
    fireEvent.change(screen.getByLabelText('Imprimante'), { target: { value: 'IMP_FANTOME' } })
    fireEvent.click(screen.getByRole('button', { name: 'Imprimer la file en une fois' }))
    await screen.findByText(/imprimée en une fois : 3 documents, 4 pages/)
    expect(faux.appels).toHaveBeenCalledWith('EcranImpressions.Agir', { action: 'imprimer-file', groupe: 'G-1', imprimante: 'IMP_FANTOME' })
    await waitFor(() => expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranImpressions.Lire').length).toBe(2))
  })

  it('SED-004 CA02 : « Mettre en file » envoie la file choisie et les numéros d\'édition saisis', async () => {
    const faux = installerFauxPont({ 'EcranImpressions.Lire': () => vue(), 'EcranImpressions.Agir': () => fait('3 éditions mises dans la file FILE_ERREUR.') })
    render(<EcranImpressions />)
    await screen.findByText('File FILE_BANC')
    fireEvent.change(screen.getByLabelText('File'), { target: { value: 'FILE_ERREUR' } })
    fireEvent.change(screen.getByLabelText('N° d\'édition(s)'), { target: { value: '11, 12 13' } })
    fireEvent.click(screen.getByRole('button', { name: 'Mettre en file' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranImpressions.Agir', { action: 'mettre-en-file', lot: 'FILE_ERREUR', ids: [11, 12, 13] }))
  })

  it('SED-005 CA01 / CA03 : le groupe en erreur dit son motif ; « Imprimer » et « Tout réimprimer » le relancent par le pont', async () => {
    const faux = installerFauxPont({ 'EcranImpressions.Lire': () => vue(), 'EcranImpressions.Agir': () => fait('Lot FILE_ERREUR relancé (imprimer) : 1 document.') })
    render(<EcranImpressions />)
    fireEvent.click(await screen.findByRole('tab', { name: /Lots/ }))
    const ligne = screen.getByText('Lot FILE_ERREUR', { selector: '.rig-lm-identite *' }).closest('tr')!
    expect(within(ligne).getByText('Erreur')).toBeTruthy()
    fireEvent.click(ligne)
    expect(screen.getAllByText(/n'est pas déclarée dans le greffe/).length).toBeGreaterThan(0)
    fireEvent.click(screen.getByRole('button', { name: 'Tout réimprimer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranImpressions.Agir', { action: 'relancer', groupe: 'G-2', tout: true }))
  })

  it('SED-006 CA01 : les imprimantes déclarées et les noms à déclarer ; un nom à déclarer se déclare par la saisie', async () => {
    const faux = installerFauxPont({ 'EcranImpressions.Lire': () => vue(), 'EcranImpressions.Agir': () => fait('Imprimante « IMP_FANTOME » déclarée.') })
    render(<EcranImpressions />)
    fireEvent.click(await screen.findByRole('tab', { name: /Imprimantes/ }))
    expect(within(screen.getByText('ACCUEIL-ETAGE').closest('tr')!).getByText('A3, NORMAL')).toBeTruthy()
    fireEvent.click(screen.getByText('à déclarer').closest('tr')!)
    fireEvent.click(screen.getByRole('button', { name: 'Déclarer' }))
    fireEvent.change(screen.getByLabelText('Imprimante physique'), { target: { value: 'FANTOME-1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranImpressions.Agir',
      { action: 'declarer', nom: 'IMP_FANTOME', physique: 'FANTOME-1', typesPapier: '' }))
  })

  it('SED-007 CA03 : libérer les impressions cochées ; une impression déjà sortie demande la confirmation de RIG v2', async () => {
    const faux = installerFauxPont({ 'EcranImpressions.Lire': () => vue(), 'EcranImpressions.Agir': () => fait('2 impressions libérées sur « ACCUEIL-ETAGE ».') })
    render(<EcranImpressions />)
    fireEvent.click(await screen.findByRole('tab', { name: /En attente/ }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'impression 31' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'impression 32' }))
    fireEvent.click(screen.getByRole('button', { name: 'Libérer les 2 impressions' }))
    const question = screen.getByRole('alertdialog', { name: 'Confirmer la réimpression' })
    expect(faux.appels.mock.calls.some((c) => c[0] === 'EcranImpressions.Agir')).toBe(false)
    fireEvent.click(within(question).getByRole('button', { name: 'Oui' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranImpressions.Agir',
      { action: 'liberer', imprimante: 'ACCUEIL-ETAGE', ids: [31, 32], reimprimer: true }))
  })

  it('SED-007 CA04 : sans PaperCut pour le greffe, l\'écran dit le message de RIG v2 et n\'offre rien à libérer', async () => {
    installerFauxPont({ 'EcranImpressions.Lire': () => vue(false) })
    render(<EcranImpressions />)
    fireEvent.click(await screen.findByRole('tab', { name: /En attente/ }))
    expect(screen.getByRole('note').textContent).toBe('Papercut n\'est pas actif pour le moment.')
    expect(screen.queryByRole('group', { name: 'Imprimantes partagées' })).toBeNull()
  })

  it('une partie refusée (sans la fonction de RIG v2) dit son motif sans masquer les autres', async () => {
    const refusee = vue()
    refusee.imprimantes = { mode: 'refuse', message: 'Vous n\'êtes pas autorisé à exécuter le processus \'IMP_WIN\'.', valeur: null }
    installerFauxPont({ 'EcranImpressions.Lire': () => refusee })
    render(<EcranImpressions />)
    await screen.findByText('File FILE_BANC')
    fireEvent.click(screen.getByRole('tab', { name: /Imprimantes/ }))
    expect(await screen.findByText(/IMP_WIN/)).toBeTruthy()
  })
})

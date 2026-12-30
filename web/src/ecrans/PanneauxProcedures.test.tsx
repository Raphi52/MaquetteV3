import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import { Procedure } from '../plan/Procedure'
import type { ProcVue } from '../plan/types'
import { contexteDossier } from '../test/dossier'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// Passer par le cadre réel : il fournit la matière aux listes et garde le retour à l'affaire hors de la grille.
// Les deux écrans à session (Réquisitions, Tâches par lot) exercent les mêmes zones avec leurs propres jeux de données.
it.each([
  ['PROC_ACTES_NUM', 'EcranActes.Trouver', { categories: [], lignes: [] }, 'Lister actes non numerisables', 'Aller a un acte…'],
  ['PROC_ARRIVEE', 'EcranArrivee.Trouver', { modes: [], lignes: [], total: 0, aNumeriser: 0 }, 'Filtres', 'Aller a une arrivee…'],
  ['OUVERTURE_DOSSIER', 'EcranOuvertureDossier.Vue', { ouverts: [], aujourdhui: '2026-09-09' }, "Date d'immatriculation", 'Aller a un dossier…'],
  ['PROC_CLOT', 'EcranCloture.Affaires', { lignes: [], total: 0, aujourdhui: '2026-09-09' }, "Filtres d'examen", 'Aller a une affaire…'],
  ['PROC_ARCHIRAD', 'EcranArchivage.Dossiers', { lignes: [], total: 0, types: [], maxBordereau: 150 }, 'Date mini.', 'Aller a une formalite…'],
  ['BODACC', 'EcranBodacc.Annonces', { annonces: [], total: 0, aujourdhui: '2026-09-09', periode: '' }, "Type d'annonce", 'Aller a une annonce…'],
  ['PROC_TELETRANS', 'EcranTeletransmission.Flux', { flux: [], dernier: '' }, 'Dossier 004176 seulement', 'Aller a un flux…'],
  ['PROC_VERROUS', 'EcranVerrous.Verrouilles', { lignes: [], detenteurs: [] }, 'Dossier 004176 seulement', 'Aller a un dossier…'],
] as const)('%s garde ses critères, sa recherche et le motif de panne dans les bonnes zones', async (code, appel, donnees, critere, recherche) => {
  const dossier = ['PROC_CLOT', 'BODACC', 'PROC_TELETRANS', 'PROC_VERROUS'].includes(code) ? contexteDossier() : null
  const proc: ProcVue = {
    code, libelle: code,
    ecran: { valides: [], cleOuverture: '', sirenDemande: null, lot: null, motif: null, recherche: null, descripteur: null, dossier },
  }
  // « Dossiers verrouilles » demande d'abord qui est connecte (EcranVerrous.MonLogin, TRA-007 CA06) ; les autres ecrans ne l'appellent pas.
  installerFauxPont({ [appel]: () => ({ ...donnees, mode: 'erreur', message: 'Lecture indisponible' }), 'EcranVerrous.MonLogin': () => 'A. MARTIN' })
  const { container } = render(<Procedure proc={proc} plan={vi.fn()} />)
  const alerte = await screen.findByText(/Lecture indisponible/)
  const corps = container.querySelector('.rig-proc > .rig-proc__corps')!
  // L'ouverture de dossier n'a pas de criteres : sa fiche, toujours visible, est a cote de la liste.
  const criteres = corps.querySelector(':scope > :is(.rig-criteres, .rig-fiche-et-liste__fiche).rig-panneau')
  const liste = corps.querySelector(':scope > .rig-lm.rig-panneau--groupe')
  expect(criteres).toBeTruthy()
  expect(liste).toBeTruthy()
  expect(criteres!.textContent).toContain(critere)
  expect(screen.getByPlaceholderText(recherche).closest('.rig-lm-tete')).toBe(liste!.firstElementChild)
  expect(alerte.closest('[role="alert"]')?.closest('.rig-panneau')).toBe(liste)
  expect(screen.getByRole('table').closest('.rig-panneau')).toBe(liste)
  expect(corps.querySelectorAll('.rig-panneau')).toHaveLength(2)
  if (dossier) expect(screen.getByTitle("Revenir a l'affaire").classList.contains('rig-panneau')).toBe(true)
})

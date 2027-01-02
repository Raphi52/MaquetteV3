// @vitest-environment node
// AUCUN TEXTE LU À L'ÉCRAN SANS SES ACCENTS (lot 15, 02/01/2027) : « Validee », « Creation », « Aller a une demande »… La règle et
// ce qu'elle ignore : test/sansAccent.ts.
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { fautes, textesDuCSharp, textesSansAccent } from './test/sansAccent'

const depot = join(import.meta.dirname, '../..')

describe('les textes lus à l’écran', () => {
  it('la règle voit un mot, une tournure, et laisse le français juste', () => {
    expect(fautes('Depot de bilan')).toEqual(['Depot'])
    expect(fautes('Aller a une demande…')).toEqual(['« a » pour « à »'])
    expect(fautes('La demande a été refuse.')).toHaveLength(1)
    expect(fautes('Le greffier valide la demande, qui a un dossier ; PROC_DEPOT et web/ecrans/depot.tsx.')).toEqual([])
    // Des mots justes sans accent, que la règle a d'abord refusés : le texte avait été « corrigé » en « Visualisé l'acte », « les bornés ».
    expect(fautes('Visualise l’acte déposé et les bornes de la grille')).toEqual([])
    expect(fautes('L’acte est visualise')).toHaveLength(1)
    expect(textesDuCSharp('// Depot de bilan\nvar a = $"Depot {n} sur {m["cle"]}"; /* Creation du dossier */').map((t) => t.texte))
      .toEqual(['Depot   sur  '])
  })

  // Relit toutes les sources du dépôt (4,5 s mesurées seul, 12 s machine chargée) : le délai d'un test unitaire ne lui va pas.
  it('gardent tous leurs accents', { timeout: 60_000 }, () => {
    expect(textesSansAccent(depot).map((t) => `${t.fichier}:${t.ligne} [${t.fautes.join(', ')}] ${t.texte}`)).toEqual([])
  })
})

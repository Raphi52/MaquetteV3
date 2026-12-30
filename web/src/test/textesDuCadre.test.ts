// AUCUN TEXTE SOUS 13 PX dans les vues du cadre et des ecrans faits main (plan-3f307c79, lot 7) : l'accueil, la palette, les menus,
// Jarvitel, Commandes web, les modeles de courriers. Le courrier redige, lui, garde sa taille : c'est du papier.
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { Habit } from '../ecrans/modelesCourriers/habit'
import { petitsTextes, petitsTextesDe } from './textes'

const depot = join(import.meta.dirname, '../../..')

describe('les textes des vues du cadre', () => {
  it.each([
    ['wwwroot/rig-charte.css', ['.rig-kicker', '.rig-touche', '.rig-actualite']],
    ['wwwroot/rig-nouvel-accueil.css', ['.na-', '.rig-na', '.rig-']],
    ['wwwroot/rig-palette.css', ['.rig-palette', '.rig-nationale', '.rig-hg', '.rig-saut', '.rig-menu']],
    ['wwwroot/rig-toutes-actions.css', ['.rig-']],
    ['wwwroot/rig-jarvitel.css', ['.rig-', '.jv']],
    ['wwwroot/rig-cadre.css', ['.rig-']],
    ['web/src/ecrans/Jarvitel.css', ['.jv']],
    ['web/src/ecrans/commandesWeb/Illustrations.css', ['.']],
    ['wwwroot/rig-accueil.css', ['.rig-tcw', '.rig-parametres', '.rig-visibilite', '.rig-nonmaq', '.rig-compte', '.rig-tuile', '.rig-menu', '.rig-actualite',
      '.rig-recherche', '.rig-suggestions', '.rig-onglet', '.rig-vonglet', '.rig-alerte', '.rig-vide', '.rig-chip', '.rig-profil', '.rig-choix-greffe', '.rig-refus',
      '.rig-signalement', '.rig-barre', '.rig-fenetre', '.rig-entete', '.rig-chiffre', '.rig-saisie-champ__requis']],
  ])('%s', (feuille, selecteurs) => {
    expect(petitsTextesDe(feuille, selecteurs)).toEqual([])
  })

  it('l’habit des modeles de courriers', () => {
    expect(petitsTextes(Habit, ['.'])).toEqual([])
    expect(readFileSync(join(depot, 'wwwroot/index.html'), 'utf8')).toContain('rig-cadre.css')
  })
})

// LE THEME D'AFFICHAGE sur la page entiere : data-rig-theme pose sur <html>.
//
// Le theme ne peut pas rester porte par le seul accueil : sans lui sur <html>,
// le fond de la page hote reste sombre et cerne le mode clair d'un cadre noir.
// Cette ile ne dessine rien ; Home.razor la monte dans TOUTES ses fenetres
// (une fenetre d'onglet sorti n'a ni barre ni accueil, mais garde le theme).
// Le fond de la fenetre WPF, lui, reste pose cote C# (FenetreInterop.AppliquerFond).
//
// Porte en React (lot 1 du plan « finir le passage a React ») depuis
// appliquerTheme de wwwroot/rig-accueil.js.
//
// LES PANNEAUX (19/12/2026, plan-206476cf) : la matiere choisie a cote du theme dans les reglages de l'accueil
// (AccueilEtat.Panneaux) va a cote, en data-rig-panneaux. wwwroot/rig-panneaux.css en tire les jetons de la portee
// .rig-panneau, que chaque ecran pose sur ses panneaux. Les fenetres sans reglage (choix du greffe, refus, Jarvitel)
// ne la donnent pas : l'attribut reste ce que la fenetre de l'application a pose.

import { useEffect } from 'react'
import type { MatierePanneaux } from '../accueil/types'

export function ThemeRig({ theme, panneaux }: { theme: string, panneaux?: MatierePanneaux }) {
  useEffect(() => {
    document.documentElement.setAttribute('data-rig-theme', theme)
  }, [theme])
  useEffect(() => {
    if (panneaux) document.documentElement.setAttribute('data-rig-panneaux', panneaux)
  }, [panneaux])
  return null
}

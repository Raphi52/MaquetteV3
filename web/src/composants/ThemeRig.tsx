// LE THEME D'AFFICHAGE sur la page entiere : data-rig-theme pose sur <html>.
//
// Le theme ne peut pas rester porte par le seul accueil : sans lui sur <html>,
// le fond de la page hote reste sombre et cerne le mode clair d'un cadre noir.
// Cette ile ne montre rien ; elle est montee dans TOUTES ses fenetres
// (une fenetre d'onglet sorti n'a ni barre ni accueil, mais garde le theme).
// Le fond de la fenetre WPF, lui, reste pose cote C# (FenetreInterop.AppliquerFond).
//
// Porte en React (lot 1 du plan « finir le passage a React ») depuis
// appliquerTheme de wwwroot/rig-accueil.js.
//
// LES PANNEAUX (19/12/2026, plan-206476cf) : la matiere choisie a cote du theme dans les reglages de l'accueil
// (AccueilEtat.Panneaux) va a cote, en data-rig-panneaux. wwwroot/rig-panneaux.css en tire les jetons de la portee
// .rig-panneau. A chaque changement de racine, une preference absente revient au theme.
//
// LE FOND UNI (conv-3321), a la place de l'image du theme : data-rig-fond-uni et sa couleur, --rig-fond-uni. rig-accueil.css en fait la
// peinture de tous les ecrans ; sans lui, l'attribut n'est pas la et le theme garde son image.
//
// LE JEU D'ICONES (conv-3066) va aussi a cote, en data-rig-icones : les onglets, l'accueil et l'icone de chaque vue le lisent
// (accueil/nouveau/apparence.ts). Dans son propre effet : un autre theme n'interrompt pas un jeu essaye a la souris.
//
// LA TAILLE DES TEXTES (31/12/2026, conv-3309), la jauge de l'accueil : data-rig-textes et --rig-textes. wwwroot/rig-tailles.css en tire les
// tailles de TOUS les ecrans ; avant, l'accueil seul la suivait. A 100 %, rien n'est pose. La lettre s'arrete a 120 % : au-dela, c'est la page
// entiere que Pont/PageWeb.cs agrandit (Agrandissement, conv-3365), et tout suit la lettre.

import { useLayoutEffect } from 'react'
import type { MatierePanneaux } from '../accueil/types'
import { useImage } from '../accueil/nouveau/dessins'
import { StyleDessinsBarre } from '../ecrans/commandesWeb/Illustrations'

export interface ApparenceRig { theme: string, fondUni?: string | undefined, panneaux?: MatierePanneaux | undefined, icones?: string | undefined, /** En pour cent de la taille normale. */ tailleTextes?: number | undefined }

/** La plus grande lettre que les ecrans portent seule (PageWeb.Agrandissement prend la suite). */
export const LETTRE_MAX = 1.2

export function ThemeRig({ theme, fondUni = '', panneaux = 'theme', icones = 'or', tailleTextes = 100 }: ApparenceRig) {
  useLayoutEffect(() => {
    document.documentElement.setAttribute('data-rig-theme', theme)
    document.documentElement.setAttribute('data-rig-panneaux', panneaux)
  }, [theme, panneaux])
  useLayoutEffect(() => {
    const { dataset, style } = document.documentElement
    if (fondUni) { dataset.rigFondUni = fondUni; style.setProperty('--rig-fond-uni', fondUni) }
    else { delete dataset.rigFondUni; style.removeProperty('--rig-fond-uni') }
  }, [fondUni])
  useLayoutEffect(() => document.documentElement.setAttribute('data-rig-icones', icones), [icones])
  useLayoutEffect(() => {
    const { dataset, style } = document.documentElement
    if (tailleTextes !== 100) { dataset.rigTextes = String(tailleTextes); style.setProperty('--rig-textes', String(Math.min(LETTRE_MAX, tailleTextes / 100))) }
    else { delete dataset.rigTextes; style.removeProperty('--rig-textes') }
  }, [tailleTextes])
  // L'objet des listes vides (rig-listes.css, --rig-objet-vide) : leur texte est ecrit dans quatre-vingts endroits, le dessin s'y pose par
  // la feuille. Adresse entiere : relative, elle se lirait depuis la feuille.
  const vide = useImage('essai')
  useLayoutEffect(() => {
    if (vide) document.documentElement.style.setProperty('--rig-objet-vide', `url("${new URL(vide, document.baseURI).href}")`)
  }, [vide])
  // Les matieres du jeu, pour toutes les fenetres : celle d'un document sorti et le choix du greffe n'ont pas de barre (conv-3361).
  return <StyleDessinsBarre />
}

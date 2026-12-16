// Ce qu'un ecran montre dans ses deux zones, « À saisir » et « À lire » (ZoneSaisir, ZoneLire, TuileLue : src/ecrans/formes/commun.tsx).

import { screen } from '@testing-library/react'

/** La valeur affichee sous un libelle : celle du champ a saisir, sinon celle de la tuile « À lire » (le vide s'y ecrit « — »). */
export function valeurAffichee(libelle: string): string {
  const e = screen.getByLabelText(libelle)
  return e instanceof HTMLInputElement || e instanceof HTMLSelectElement || e instanceof HTMLTextAreaElement ? e.value : e.textContent ?? ''
}

/** Les libelles d'une zone, dans l'ordre de l'ecran ; null si la section n'a pas cette zone. */
export function libellesZone(titre: string, zone: 'à saisir' | 'à lire'): string[] | null {
  const z = document.querySelector(`[role="group"][aria-label="${titre} : ${zone}"]`)
  if (z && zone === 'à lire' && z.querySelector('input, select, textarea')) throw new Error(`« ${titre} : à lire » porte un champ a remplir.`)
  return z && [...z.querySelectorAll('.rig-saisie-champ__libelle, .rig-eg-case, .rig-bascule')].map((e) => (e.textContent ?? '').replace(/requis$/, '').trim())
}

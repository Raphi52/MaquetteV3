// LE PANNEAU DE FILTRES D'UN ECRAN, LU SUR L'ECRAN : une trentaine de panneaux (aside.rig-criteres) sont ecrits a la main, aucun ne declare
// ses filtres. La barre (ListeModerne.tsx) en tire ses jetons et ce qu'elle complete a la frappe, les colonnes (ColonnesFiltres.tsx) leurs
// valeurs. Ecrire passe par le vrai champ : l'ecran recoit la saisie comme si l'agent l'avait faite.

import type { Offert } from './BarreListe'

/** Un critere rempli dans le panneau de l'ecran. */
export interface CritereRempli {
  cle: string; libelle: string; retirer: () => void
  /** Une saisie de l'action d'une File (data-saisies-action), dans le meme panneau : comptee au bouton, elle ne filtre rien, donc pas de jeton. */
  action: boolean
}

export type ChampCritere = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement | HTMLButtonElement
export const texteDe = (e: Element | null | undefined) => (e?.textContent ?? '').replace(/\s+/g, ' ').trim()
export const aBascule = (c: ChampCritere): boolean => c instanceof HTMLButtonElement || c.type === 'checkbox' || c.type === 'radio'

// La valeur de depart d'un champ du panneau : vide pour une saisie de texte ou de date (« ex. 55339 » n'est qu'une
// indication), la valeur affichee au premier regard pour le reste (« Nombre maxi 50 », « Toutes », une bascule).
export const departs = new WeakMap<Element, string>()
export function etatChamp(champ: ChampCritere): string {
  if (champ instanceof HTMLButtonElement) return String(champ.classList.contains('rig-bascule--actif'))
  return aBascule(champ) ? String((champ as HTMLInputElement).checked) : champ.value
}
export function champsDuPanneau(panneau: HTMLElement): ChampCritere[] {
  const champs = [...panneau.querySelectorAll<ChampCritere>('input, select, textarea, button.rig-bascule')]
  for (const champ of champs) {
    if (departs.has(champ)) continue
    const texte = champ instanceof HTMLTextAreaElement
      || (champ instanceof HTMLInputElement && ['text', 'search', 'date', 'email', 'tel', ''].includes(champ.type))
    departs.set(champ, texte ? '' : etatChamp(champ))
  }
  return champs
}
function libelleChamp(champ: ChampCritere): string {
  if (champ instanceof HTMLButtonElement) return texteDe(champ)
  const etiquette = champ.closest('label')
  return champ.getAttribute('aria-label') ?? texteDe(etiquette?.querySelector('.rig-saisie-champ__libelle') ?? etiquette)
}
function valeurLisible(champ: ChampCritere): string {
  if (champ instanceof HTMLSelectElement) return texteDe(champ.selectedOptions[0]) || champ.value
  const jour = champ.type === 'date' ? /^(\d{4})-(\d\d)-(\d\d)$/.exec(champ.value) : null
  return jour ? `${jour[3]}/${jour[2]}/${jour[1]}` : champ.value.trim()
}
/** Ecrit dans un champ comme l'agent : React recoit la saisie. Puis relance la recherche d'un ecran qui ne cherche qu'a la demande. */
export function ecrireChamp(panneau: HTMLElement, champ: ChampCritere, valeur: string) {
  if (aBascule(champ)) champ.click()
  else {
    const type = champ instanceof HTMLSelectElement ? HTMLSelectElement : champ instanceof HTMLTextAreaElement ? HTMLTextAreaElement : HTMLInputElement
    Object.getOwnPropertyDescriptor(type.prototype, 'value')!.set!.call(champ, valeur)
    champ.dispatchEvent(new Event(champ instanceof HTMLSelectElement ? 'change' : 'input', { bubbles: true }))
  }
  const relance = [...panneau.querySelectorAll<HTMLButtonElement>('button.rig-bouton--fort')].find((b) => /^(rechercher|actualiser)$/i.test(texteDe(b)))
  if (relance) setTimeout(() => relance.click(), 0)
}
export function criteresRemplis(panneau: HTMLElement): CritereRempli[] {
  return champsDuPanneau(panneau).flatMap((champ, i) => {
    if (etatChamp(champ) === departs.get(champ)) return []
    // Un bouton radio eteint n'est pas un critere : celui qui l'a remplace l'est.
    const radio = champ.type === 'radio'
    if (radio && !(champ as HTMLInputElement).checked) return []
    // Une liste que l'ecran vient de remplir peut se vider : rien de choisi, pas de critere.
    if (!aBascule(champ) && valeurLisible(champ) === '') return []
    const nom = libelleChamp(champ)
    const libelle = !aBascule(champ) ? `${nom} : ${valeurLisible(champ)}` : etatChamp(champ) === 'true' ? nom : `${nom} : non`
    const retirer = () => {
      // Relu au clic : un ecran redessine peut avoir remplace l'element.
      const champs = champsDuPanneau(panneau)
      const ici = champs[i]
      const deDepart = radio && ici ? champs.find((c) => c.type === 'radio' && c.name === ici.name && departs.get(c) === 'true') : ici
      if (deDepart) ecrireChamp(panneau, deDepart, departs.get(deDepart) ?? '')
    }
    return [{ cle: String(i), libelle, retirer, action: champ.closest('[data-saisies-action]') !== null }]
  })
}
export function criteresOfferts(panneau: HTMLElement): Offert[] {
  return champsDuPanneau(panneau).flatMap((champ, i): Offert[] => {
    if (champ.closest('[data-saisies-action]')) return []
    if (aBascule(champ)) {
      return etatChamp(champ) === 'true' || libelleChamp(champ) === '' ? []
        : [{ cle: `panneau-${i}`, libelle: libelleChamp(champ), poser: () => ecrireChamp(panneau, champ, '') }]
    }
    if (!(champ instanceof HTMLSelectElement)) return []
    return [...champ.options].filter((o) => o.value !== champ.value && o.value !== departs.get(champ) && texteDe(o) !== '')
      .map((o) => ({ cle: `panneau-${i}-${o.value}`, libelle: texteDe(o), poser: () => ecrireChamp(panneau, champ, o.value) }))
  })
}

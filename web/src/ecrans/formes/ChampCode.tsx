// UN CHAMP A CODE DE RIG v2 (lot 16 du plan-30d57fd7, 25/12/2026) : l'agent choisit un libelle (« Gérant »), la saisie garde le code (GERAN) que l'ecrivain attend ; taper le code
// marche toujours. La liste est celle du greffe (ChoixEcran.Listes) ; vide (sans serveur), le champ est un texte libre. Le menu est ChampSuggere, commun a toute l'application.

import { useState } from 'react'
import { ChampSuggere } from '../../composants/ChampSuggere'
import type { CodeVue } from '../../plan/types'
import { codeDe, direCode } from './choixDuDossier'

const sansAccent = (texte: string) => texte.trim().normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase('fr')

export function ChampCode({ codes, valeur, changer, ...reste }: {
  codes: readonly CodeVue[]; valeur: string; changer: (valeur: string) => void
  'aria-label': string; className?: string; disabled?: boolean; placeholder?: string; 'aria-invalid'?: true | undefined; 'aria-describedby'?: string | undefined
}) {
  // Ce que l'agent est en train de taper ; le champ quitte, il montre le libelle du code retenu.
  const [frappe, poserFrappe] = useState<string | null>(null)
  const connu = codes.find((c) => c.code.toLocaleLowerCase('fr') === valeur.trim().toLocaleLowerCase('fr'))
  // « Gér » : « Gérant » avant « Dirigeant à l'étranger ».
  const debut = sansAccent(frappe ?? '')
  const suggestions = codes.map(direCode).sort((a, b) => Number(sansAccent(b).startsWith(debut)) - Number(sansAccent(a).startsWith(debut)))
  return (
    <ChampSuggere {...reste} valeur={frappe ?? (connu ? direCode(connu) : valeur)} suggestions={suggestions}
                  changer={(v) => {
                    const choisi = codes.find((c) => direCode(c) === v)
                    poserFrappe(choisi ? null : v)
                    changer(choisi ? choisi.code : v)
                  }}
                  onBlur={() => {
                    if (frappe === null) return
                    const trouve = codeDe(frappe, codes)
                    if (trouve) changer(trouve.code)
                    poserFrappe(null)
                  }} />
  )
}

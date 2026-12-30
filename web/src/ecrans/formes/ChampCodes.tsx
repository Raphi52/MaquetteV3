// PLUSIEURS CODES D'UNE LISTE (plan-502d009e, lot 2, 30/12/2026) : les types d'inscriptions que porte un etat. Chacun se choisit a son libelle et se retire d'un clic ; la saisie garde les codes
// separes par des virgules, comme l'ecrivain les lit.
import { ChampCode } from './ChampCode'
import type { CodeVue } from '../../plan/types'

export function ChampCodes({ codes, valeur, changer, disabled = false, ...reste }: {
  codes: readonly CodeVue[]; valeur: string; changer: (valeur: string) => void; 'aria-label': string; className?: string; disabled?: boolean
}) {
  const choisis = valeur.split(',').map((x) => x.trim()).filter((x) => x !== '')
  const nom = (code: string) => codes.find((c) => c.code.toLowerCase() === code.toLowerCase())?.libelle ?? code
  return (
    <span className="rig-eg-codes">
      {choisis.map((code) => (
        <button key={code} type="button" className="rig-eg-codes__choisi" disabled={disabled} aria-label={`Retirer ${nom(code)}`} onClick={() => changer(choisis.filter((x) => x !== code).join(', '))}>{nom(code)} <span aria-hidden="true">×</span></button>
      ))}
      {/* Neuf a chaque choix : le champ se vide pour le suivant. */}
      {!disabled && <ChampCode {...reste} key={choisis.length} codes={codes.filter((c) => !choisis.includes(c.code))} valeur="" placeholder={choisis.length > 0 ? 'Ajouter un autre type' : 'Choisir un type'}
                 changer={(v) => { if (codes.some((c) => c.code === v)) changer([...choisis, v].join(', ')) }} />}
    </span>
  )
}

// LE CHOIX QUI ACCOMPAGNE L'ACTION D'UNE FILE (DescripteurEcran.ChoixDeLAction ; lot 10 du plan-502d009e, 30/12/2026) : les inscriptions a
// porter sur un etat d'endettement, au-dessus de « Éditer l'état ». fix-ok: cause lue -- les parametres d'une File vivent dans le panneau
// « Filtres », replie : l'agent cliquait l'action sans les avoir vus, et elle etait refusee.

import { famillesDe } from '../../composants/blocs'
import { Bloc } from '../../composants/Mosaique'
import type { ChampEcranVue, ChoixDeLActionVue } from '../../plan/types'
import { ChampSaisie, type Saisies } from './commun'

const OUI = 'oui', NON = 'non'

/** Les cases que la case de depart couvre : toutes, sauf elle-meme et ses exceptions. */
const couvertes = (choix: ChoixDeLActionVue, champs: readonly ChampEcranVue[]) =>
  champs.map((c) => c.libelle).filter((l) => l !== choix.parDefaut && !choix.horsDefaut.includes(l))

/** Ce qui part avec l'action : la case de depart est cochee tant qu'aucune case qu'elle couvre ne l'est, et que l'agent ne l'a pas decochee. */
export function avecChoixParDefaut(choix: ChoixDeLActionVue | null | undefined, champs: readonly ChampEcranVue[], saisies: Saisies): Saisies {
  if (!choix) return saisies
  const precis = couvertes(choix, champs).some((l) => saisies[l] === OUI)
  return { ...saisies, [choix.parDefaut]: precis || saisies[choix.parDefaut] === NON ? NON : OUI }
}

/** Les saisies apres un clic : la case de depart remet les autres a zero ; la derniere case precise decochee la retablit. */
export function apresLeChoix(choix: ChoixDeLActionVue, champs: readonly ChampEcranVue[], saisies: Saisies, libelle: string, valeur: string): Saisies {
  if (libelle === choix.parDefaut) {
    return { ...saisies, ...Object.fromEntries(couvertes(choix, champs).map((l) => [l, ''])), [libelle]: valeur === OUI ? OUI : NON }
  }
  return { ...saisies, [libelle]: valeur, ...(choix.horsDefaut.includes(libelle) ? {} : { [choix.parDefaut]: '' }) }
}

export function ChoixDeLAction({ choix, champs, saisies, erreurs, changer }: {
  choix: ChoixDeLActionVue; champs: readonly ChampEcranVue[]
  /** Celles de avecChoixParDefaut. */
  saisies: Saisies
  erreurs: Record<string, string | undefined>
  changer: (libelle: string, valeur: string) => void
}) {
  const enTete = champs.filter((c) => c.libelle === choix.parDefaut)
  const autres = champs.filter((c) => c.libelle !== choix.parDefaut)
  const champ = (c: ChampEcranVue) =>
    <ChampSaisie key={c.libelle} champ={c} valeur={saisies[c.libelle] ?? ''} erreur={erreurs[c.libelle]} changer={(v) => changer(c.libelle, v)} />
  return (
    <div className="rig-eg-choix" role="group" aria-label={choix.titre}>
      <Bloc titre={choix.titre} teinte={famillesDe([choix.titre])[0]!.teinte} compte={choix.avis} large>
        <div className="rig-eg-choix__cases">{[...enTete, ...autres].map(champ)}</div>
      </Bloc>
    </div>
  )
}

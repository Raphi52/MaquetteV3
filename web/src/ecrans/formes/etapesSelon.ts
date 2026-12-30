// CE QU'UNE VALEUR CHOISIE MONTRE ET EXIGE (plan-502d009e, lot 1, 30/12/2026) : le descripteur nomme le champ (regleSelon, le type d'une inscription), le serveur donne la regle de chaque
// valeur (ChoixEcran.Regles), et les etapes de l'ecran en sortent masquees ou exigees. Le meme calcul que l'ecrivain (Serveur/Socle/EcransGeneres/ReglesDeSaisie.cs), qui reste juge.
// Sans regleSelon, sans regle lue ou avant le choix : les etapes du descripteur, inchangees.

import type { ChoixEcranVue, ConditionDeSaisieVue, DescripteurEcranVue, MarcheEcranVue, RegleDeSaisieVue } from '../../plan/types'

type Lire = (cle: string) => string | undefined
const cleDe = (etape: string, champ: string) => `${etape} › ${champ}`

/** La valeur que compare la regle : le code seul (« C · Crédit bail » vaut « C ») ; une liste sans ligne est vide. */
const valeur = (v: string | undefined) => { const x = (v ?? '').split(' · ')[0]!.trim(); return x === '[]' ? '' : x }

const tenue = (c: ConditionDeSaisieVue, lire: Lire) => {
  const v = valeur(lire(c.champ))
  return c.valeurs.length === 0 ? v !== '' : c.valeurs.some((x) => x.toLowerCase() === v.toLowerCase())
}

const etatPropre = (regle: RegleDeSaisieVue, cle: string, parDefaut: boolean, lire: Lire): 'Masque' | 'Facultatif' | 'Obligatoire' => {
  const r = regle.champs[cle]
  if (!r) return parDefaut ? 'Obligatoire' : 'Facultatif'
  if (r.etat === 'Masque' || (r.montreSi && !tenue(r.montreSi, lire))) return 'Masque'
  const exige = r.etat === 'Obligatoire' || (!!r.exigeSi && tenue(r.exigeSi, lire))
  return exige && !r.saufSi.some((c) => valeur(lire(c)) !== '') ? 'Obligatoire' : 'Facultatif'
}

/** La regle de la valeur choisie ; undefined : l'ecran n'en suit pas, ou elle n'est pas connue. */
export const regleChoisie = (d: DescripteurEcranVue, choix: ChoixEcranVue | null, lire: Lire): RegleDeSaisieVue | undefined =>
  d.regleSelon ? choix?.regles?.[valeur(lire(d.regleSelon))] : undefined

/** Les etapes telles que la regle les montre : une etape masquee ou sans champ montre disparait ; un champ exige d'une etape facultative ne l'est qu'une fois l'etape commencee. */
export function etapesSelon(etapes: MarcheEcranVue[], regle: RegleDeSaisieVue | undefined, lire: Lire): MarcheEcranVue[] {
  if (!regle) return etapes
  return etapes.flatMap((e) => {
    const etat = etatPropre(regle, e.titre, !!e.obligatoire, lire)
    if (etat === 'Masque') return []
    const commencee = etat === 'Obligatoire' || e.champs.some((c) => valeur(lire(cleDe(e.titre, c.libelle))) !== '')
    const champs = e.champs.flatMap((c) => {
      const cle = cleDe(e.titre, c.libelle)
      const sien = etatPropre(regle, cle, !!c.obligatoire, lire)
      if (sien === 'Masque') return []
      const liste = regle.champs[cle]?.liste
      return [{ ...c, obligatoire: sien === 'Obligatoire' && (commencee || !regle.champs[cle]), ...(liste ? { listeDeCodes: liste } : {}) }]
    })
    return champs.length > 0 ? [{ ...e, obligatoire: etat === 'Obligatoire', champs }] : []
  })
}

/** Les saisies a envoyer : sans celles des champs que la regle ne montre pas. Elles restent a l'ecran, pour l'agent qui revient sur son choix. */
export function saisiesMontrees(toutes: MarcheEcranVue[], montrees: MarcheEcranVue[], saisies: Readonly<Record<string, string>>): Record<string, string> {
  if (toutes === montrees) return { ...saisies }
  const cles = (etapes: MarcheEcranVue[]) => new Set(etapes.flatMap((e) => e.champs.map((c) => cleDe(e.titre, c.libelle))))
  const [connues, vues] = [cles(toutes), cles(montrees)]
  return Object.fromEntries(Object.entries(saisies).filter(([k]) => vues.has(k) || !connues.has(k)))
}

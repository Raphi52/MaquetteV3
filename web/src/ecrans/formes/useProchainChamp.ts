// « PROCHAIN CHAMP » D'UNE SAISIE (FormeSaisie.tsx ; /draft du 29/12/2026, conv-3290) : le premier champ exige encore vide apres le
// curseur, et le geste qui y mene dans la mosaïque (composants/useMosaique.ts).
import { useState, type FocusEvent } from 'react'
import { COMMANDES, type ConduiteMosaique } from '../../composants/useMosaique'
import type { MarcheEcranVue } from '../../plan/types'
import { cleChamp, etatDeSection, masque, saisissable, type Saisies } from './commun'

interface Place { etape: number; libelle: string }

/** Les champs que l'agent doit encore remplir, dans l'ordre de la fiche : un exige vide ; d'une section obligatoire sans exige, le premier. */
function attendus(etapes: readonly MarcheEcranVue[], saisies: Saisies): Place[] {
  return etapes.flatMap((s, etape) => {
    if (etatDeSection(s, saisies).reste === 0) return []
    const montres = s.champs.filter((c) => c.type !== 'Tableau' && !masque(s, c, saisies, null))
    const exiges = montres.filter((c) => c.obligatoire)
    const vides = exiges.length > 0
      ? exiges.filter((c) => (saisies[cleChamp(s.titre, c.libelle)] ?? '').trim() === '' && !(c.bloqueSi && saisies[cleChamp(s.titre, c.bloqueSi)] === 'oui'))
      : saisissable(s) ? montres.slice(0, 1) : []
    return vides.map((c) => ({ etape, libelle: c.libelle }))
  })
}

export function useProchainChamp({ etapes, saisies, courante, mosaique }: {
  etapes: readonly MarcheEcranVue[]; saisies: Saisies; courante: number; mosaique: ConduiteMosaique
}) {
  // Le champ ou est le curseur : « Prochain champ » part de lui.
  const [curseur, poserCurseur] = useState<Place | null>(null)
  const suivreCurseur = (e: FocusEvent) => {
    const libelle = e.target.getAttribute('aria-label')?.split(' : ')[0]
    const etape = Number(e.target.closest<HTMLElement>('[data-etape]')?.dataset.etape ?? NaN)
    if (libelle && !Number.isNaN(etape)) poserCurseur({ etape, libelle })
  }

  const liste = attendus(etapes, saisies)
  // Le suivant apres le curseur ; au bout, le premier.
  const place = (x: Place) => x.etape * 1000 + (etapes[x.etape]?.champs.findIndex((c) => c.libelle === x.libelle) ?? 0)
  const depart = curseur && curseur.etape === courante ? place(curseur) : courante * 1000 - 1
  const cible = liste.find((x) => place(x) > depart) ?? liste[0]
  const aller = () => {
    const bloc = cible && mosaique.blocDe(cible.etape)
    if (!bloc) return
    const commandes = [...bloc.querySelectorAll<HTMLElement>(COMMANDES)]
    const champ = commandes.find((e) => { const nom = e.getAttribute('aria-label') ?? ''; return nom === cible.libelle || nom.startsWith(`${cible.libelle} : `) })
    const vers = champ ?? commandes[0]
    mosaique.mener(cible.etape, false)
    vers?.focus({ preventScroll: true })
    mosaique.amener(vers ?? bloc, vers !== undefined)
  }
  return { libelle: cible?.libelle ?? null, aller, suivreCurseur }
}

// UNE SAISIE HORS D'UN ECRAN DE PROCEDURE (plan-faba250a, lot 9) : le champ de Jarvitel au-dessus des onglets, la fenetre du carnet. Aucun
// cadre (src/plan/Procedure.tsx) n'y tient la saisie : ce crochet la fait naitre de ce qui est garde et depose chaque changement, comme
// Application.tsx le fait pour ses ecrans. A donner a SaisieCourante ; dessous, useBrouillon et useRepere s'emploient comme partout.

import { useEffect, useRef, useState } from 'react'
import { SaisieDeLEcran } from './brouillons'
import type { DepotSaisies } from './saisies'

/** `depot` null : les saisies gardees ne sont pas encore lues. Ce que l'agent a commence entre-temps l'emporte sur ce qui revient. */
export function useSaisieAPart(depot: DepotSaisies | null, ecran: string): SaisieDeLEcran {
  const reprise = useRef<string | undefined>(undefined)
  const naitre = () => {
    const gardee = depot?.prendre(ecran, '')
    reprise.current = gardee?.contenu
    return new SaisieDeLEcran(gardee)
  }
  const [saisie, poser] = useState(naitre)
  useEffect(() => {
    if (!depot) return
    let remplacee = false, prevu = false
    const reprendre = () => {
      const gardee = depot.prendre(ecran, '')
      if (!gardee || gardee.contenu === reprise.current || saisie.enCours()) return
      remplacee = true
      poser(naitre)
    }
    const deposer = () => {
      if (prevu) return
      prevu = true
      // Une fois par tour de boucle : un geste qui change plusieurs brouillons n'en depose que le resultat.
      queueMicrotask(() => {
        prevu = false
        const contenu = saisie.contenu()
        if (!remplacee && contenu !== undefined) depot.deposer(ecran, '', contenu, saisie.prendrePresse())
      })
    }
    reprendre()
    if (remplacee) return
    deposer()   // ce qui a ete commence avant que les saisies soient lues
    const fins = [saisie.abonner(deposer), depot.ecouter((c) => {
      if (c.ecran !== ecran) return
      if (c.quoi === 'jugee') saisie.juger(c.refus)
      else if (c.quoi === 'posee') reprendre()   // le serveur revenu d'une panne d'ouverture
    })]
    return () => { for (const fin of fins) fin() }
  }, [depot, ecran, saisie])   // eslint-disable-line react-hooks/exhaustive-deps
  return saisie
}

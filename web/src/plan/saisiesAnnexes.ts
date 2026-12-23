// CE QUI SE COMMENCE HORS DES ECRANS D'ONGLET (plan-faba250a, lot 8, 22/12/2026) : le Fil d'une affaire, la phrase de « Signaler un défaut »,
// le complement d'un signalement. Chacun a sa saisie (src/brouillons.tsx), une par affaire ou par numero de suivi : elle attend que l'agent y revienne, meme si l'onglet de l'affaire ne se rouvre
// pas. Les ecrans d'onglet, eux, restent montes tant que leur saisie n'est pas finie : ecransGardes.ts.

import { createContext } from 'react'
import { SaisieDeLEcran } from '../brouillons'
import type { DepotSaisies } from '../saisies'

/** Leur nom dans la base (soc.SaisieEnCours.Ecran) ; le C# range les siennes sous AFFAIRE_… (Pont/SaisieTenue.cs). */
export const AFFAIRE = 'AFFAIRE', SIGNALEMENT = 'SIGNALEMENT', COMPLEMENT = 'SIGNALEMENT_COMPLEMENT'

/** Les saisies annexes de la page (Application.tsx), pour un composant qui en a une PAR OBJET : il donne lui-meme celle de l'objet montre a
 *  SaisieCourante, et `repartir` a RepartirAVide. Null hors de la page. */
export const AnnexesDeLaPage = createContext<{
  de: (ecran: string, contexte: string) => SaisieDeLEcran
  repartir: (ecran: string, contexte: string) => () => void
} | null>(null)

interface Annexe { ecran: string; contexte: string; saisie: SaisieDeLEcran; quitter: () => void }

export class SaisiesAnnexes {
  private annexes: Annexe[] = []
  /** Une saisie change : la page refait ses annonces (Application.tsx). */
  surChangement: () => void = () => {}

  constructor(private readonly depot: DepotSaisies | null) {}

  /** La saisie de cet objet, relue de ce qui est garde la premiere fois. Peut tourner pendant le rendu : le meme objet rend la meme. */
  de(ecran: string, contexte: string): SaisieDeLEcran {
    const connue = this.trouver(ecran, contexte)
    if (connue) return connue.saisie
    // Les autres objets du meme ecran, sans rien a finir, n'ont plus a etre tenus.
    for (const a of this.annexes.filter((x) => x.ecran === ecran && !x.saisie.enCours())) this.retirer(a)
    const saisie = new SaisieDeLEcran(this.depot?.prendre(ecran, contexte))
    let prevu = false
    const quitter = saisie.abonner(() => {
      this.surChangement()
      if (prevu || !this.depot) return
      prevu = true   // un geste qui change plusieurs brouillons n'en depose que le resultat
      queueMicrotask(() => {
        prevu = false
        const contenu = saisie.contenu()
        if (contenu !== undefined && this.trouver(ecran, contexte)?.saisie === saisie) this.depot!.deposer(ecran, contexte, contenu, saisie.prendrePresse())
      })
    })
    this.annexes.push({ ecran, contexte, saisie, quitter })
    return saisie
  }

  /** « Repartir à vide ». */
  oublier(ecran: string, contexte: string): void {
    const a = this.trouver(ecran, contexte)
    if (a) this.retirer(a)
    this.depot?.deposer(ecran, contexte, null)
    this.surChangement()
  }

  /** Une autre fenetre, ou le serveur, a change cette saisie. Vrai : celle d'ici est oubliee, la page se redessine sur ce qui est garde. */
  changee(ecran: string, contexte: string, quoi: 'posee' | 'effacee' | 'jugee', refus: string | null, montree: boolean): boolean {
    const a = this.trouver(ecran, contexte)
    if (!a) return false
    if (quoi === 'jugee') { a.saisie.juger(refus); return false }
    if (montree && a.saisie.enCours()) return false   // l'agent est dessus : ce qu'il a sous les yeux l'emporte
    this.retirer(a)
    return true
  }

  /** Les affaires dont la saisie se perdrait hors de cette page. */
  affairesRetenues(): string[] {
    return this.annexes.filter((a) => a.ecran === AFFAIRE && a.saisie.enCours() && !(this.depot && a.saisie.entiere())).map((a) => a.contexte)
  }

  private trouver(ecran: string, contexte: string): Annexe | undefined {
    return this.annexes.find((a) => a.ecran === ecran && a.contexte === contexte)
  }

  private retirer(a: Annexe): void {
    a.quitter()
    this.annexes = this.annexes.filter((x) => x !== a)
  }
}

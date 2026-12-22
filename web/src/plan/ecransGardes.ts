// LES ECRANS QUE LA PAGE GARDE MONTES (Application.tsx).
//
// Ceux des onglets ouverts (19/11/2026, conv-2017) : changer d'onglet ne fait que les cacher, comme un onglet de navigateur. Avant, seul
// l'ecran montre etait rendu : revenir sur un onglet reconstruisait son ecran a neuf et perdait ce qu'on y avait ouvert.
//
// Et ceux dont la SAISIE N'EST PAS FINIE (22/12/2026, conv-3074, src/brouillons.tsx), meme quand leur onglet se ferme ou s'ouvre pour une
// autre affaire : ils attendent en RESERVE et reviennent tels quels quand l'agent rouvre le meme ecran, pour la meme affaire. L'ecran
// revenu le dit et propose de repartir a vide (Procedure.tsx). Sans saisie, il est demonte comme avant (sa session C# fermee) et
// l'ecran rouvert relit la base.
//
// LE PROGRAMME ROUVERT (22/12/2026, conv-3081) : un ecran neuf dont une saisie est gardee pour le meme code et le meme contexte nait avec
// elle (src/saisies.ts). L'onglet sorti dans sa fenetre y retrouve la sienne : cette page n'en garde alors pas une copie, qui vieillirait.

import { SaisieDeLEcran } from '../brouillons'
import type { DepotSaisies } from '../saisies'
import { cleDeLEcran } from './Aiguillage'
import type { ProcVue } from './types'

export interface EcranGarde {
  /** La cle React : un ecran neuf en a une neuve. */
  id: number
  /** Ce que l'ecran sert (affaire, SIREN, fiche) : rouvert pour la meme chose, il est retrouve. */
  contexte: string
  /** La derniere vue recue quand l'ecran etait montre. */
  proc: ProcVue
  saisie: SaisieDeLEcran
  /** La derniere ouverture que cet ecran a servie : par un geste (OuvertureEcranVue.numero) ou par une entree du menu (GroupeEcranVue.numero). */
  ouverture: string
  /** Son onglet est ouvert ; sinon il attend en reserve. */
  ouvert: boolean
}

let dernierId = 0

/** La fiche ouverte compte, pas le numero de l'ouverture : la meme fiche rouverte retrouve sa saisie. */
function contexteDe(proc: ProcVue): string {
  const o = proc.ecran.ouverture
  // Le groupe du menu n'est qu'un filtre pose sur la liste. Son numero et celui de la session du traitement en lot, neuve a chaque
  // ouverture, ne se retrouvent pas d'un demarrage a l'autre.
  const lot = proc.ecran.lot && { ...proc.ecran.lot, session: '' }
  return o ? `${o.groupe}\u0000${o.id}` : cleDeLEcran({ ...proc, ecran: { ...proc.ecran, groupe: null, lot } })
}

const ouvertureDe = ({ ecran }: ProcVue) => `${ecran.ouverture?.numero ?? ''}@${ecran.groupe?.numero ?? ''}`

export const ecranNeuf = (proc: ProcVue, saisie: SaisieDeLEcran): EcranGarde =>
  ({ id: ++dernierId, contexte: contexteDe(proc), proc, saisie, ouverture: ouvertureDe(proc), ouvert: true })

/**
 * Met `gardes` d'accord avec la vue : les onglets ouverts ici (ni fermes, ni sortis dans leur fenetre) et l'ecran montre.
 * Idempotente pour une meme vue : elle peut tourner pendant le rendu. `depot` : les saisies gardees ; absent, rien ne survit a la page.
 */
export function garderEcrans(gardes: EcranGarde[], onglets: readonly { code: string; detache: boolean }[], montre: ProcVue | null,
                             depot: DepotSaisies | null = null): void {
  const sortis = new Set(onglets.filter((o) => o.detache).map((o) => o.code))
  const quitter = (g: EcranGarde) => {
    const suitSonOnglet = depot !== null && sortis.has(g.proc.code) && g.saisie.entiere()
    if (g.saisie.enCours() && !suitSonOnglet) g.ouvert = false
    else gardes.splice(gardes.indexOf(g), 1)
  }
  if (montre) {
    const contexte = contexteDe(montre)
    const ouverture = ouvertureDe(montre)
    let g = gardes.find((x) => x.ouvert && x.proc.code === montre.code)
    // Un autre objet, ou le meme rouvert par un geste (son ecran est alors monte a neuf) : sans saisie en cours, l'ancien s'en va.
    if (g && (g.contexte !== contexte || (g.ouverture !== ouverture && !g.saisie.enCours()))) {
      quitter(g)
      g = undefined
    }
    if (!g) {
      g = gardes.find((x) => !x.ouvert && x.proc.code === montre.code && x.contexte === contexte)
      if (g) { g.ouvert = true; g.saisie.revenir() }
      else gardes.push(g = ecranNeuf(montre, new SaisieDeLEcran(depot?.prendre(montre.code, contexte))))
    }
    g.ouverture = ouverture
    // L'ecran garde l'ouverture sur laquelle il est monte : sa cle dans l'aiguillage en porte le numero.
    const montee = g.proc.ecran.ouverture ?? null
    g.proc = montee?.numero === montre.ecran.ouverture?.numero ? montre : { ...montre, ecran: { ...montre.ecran, ouverture: montee } }
  }
  const ici = new Set(onglets.filter((o) => !o.detache).map((o) => o.code))
  if (montre) ici.add(montre.code)
  for (const g of [...gardes]) if (g.ouvert && !ici.has(g.proc.code)) quitter(g)
}

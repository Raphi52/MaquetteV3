// L'ECRAN GENERIQUE : l'AIGUILLEUR des procedures du menu decrites en donnees (Pont/EcransGeneres/, un fichier par
// verbe). Il ne connait aucune procedure : une de plus = un descripteur de plus, sans une ligne de React.
//
// Jusqu'au 25/11/2026, cet ecran mettait TOUTES les procedures en escalier (tuiles, etapes « Terminer l'etape »,
// Valider n/m) -- une recherche, une table de reglage ou un journal aussi ; Raphael, sur « Corriger une affaire » :
// absurde pour corriger une fiche. Chaque descripteur porte desormais sa FORME (Pont/EcransGeneres/Descripteur.cs,
// FormeEcran), choisie d'apres le role de sa fiche RIG v2, et cet ecran monte le composant de cette forme
// (web/src/ecrans/formes/Forme<Nom>.tsx) : File, Consultation, Fiche, Saisie, Referentiel, Etat, Audience, Document,
// Operation. Les listes y reprennent le socle des listes modernes (composants/ListeModerne.tsx).
//
// Un descripteur est celui d'UNE procedure (les ecrans reunis en liste sont retires le 02/12/2026), ouverte dans son
// propre onglet de la barre du haut (03/12/2026).
//
// LES LIGNES : demandees au pont a l'ouverture (EcranGenere.Lignes, Pont/EcranGenere.cs ; formes/commun.tsx). Branche
// sur le serveur, l'ecran montre les lignes de la base du greffe ; sans serveur, sans lecteur ou en panne, les lignes
// d'exemple du descripteur, marquees « exemple ». LES GESTES ne font rien tant qu'aucun ecrivain n'existe, et le disent :
// « Demonstration : rien n'est enregistre ».
// OUVRIR UN AUTRE ECRAN (lot 19 du plan-0b5d53ce) : la page donne de quoi ouvrir l'onglet d'un ecran cherche (ouvrir, le geste
// « ouvrirEcran ») et la recherche avec laquelle un geste a ouvert celui-ci (ouverture) ; les formes les lisent (formes/commun.tsx).

import { useMemo, useRef } from 'react'
import type { DescripteurEcranVue } from '../plan/types'
import { OuvertureEcran, OuvrirEcran } from './formes/commun'
import { FormeAudience } from './formes/FormeAudience'
import { FormeConsultation } from './formes/FormeConsultation'
import { FormeEtat } from './formes/FormeEtat'
import { FormeFiche } from './formes/FormeFiche'
import { FormeFile } from './formes/FormeFile'
import { FormeOperation } from './formes/FormeOperation'
import { FormeReferentiel } from './formes/FormeReferentiel'
import { FormeSaisie } from './formes/FormeSaisie'

export type { VueLignesEcran } from './formes/commun'

export interface ProprietesEcranGenere {
  descripteur: DescripteurEcranVue
  /** Ouvre l'onglet d'un ecran genere, cherche (ResultatGeste.Ouvrir) ; absent hors de la page : rien ne s'ouvre. */
  ouvrir?: ((code: string, recherche: string) => void) | undefined
  /** La recherche avec laquelle un geste a ouvert cet ecran ; absente : ouvert d'ailleurs. */
  ouverture?: string | null | undefined
}

export function EcranGenere({ descripteur: d, ouvrir, ouverture = null }: ProprietesEcranGenere) {
  // Une ouverture vaut pour ce montage (la page remonte l'ecran a chaque ouverture) : sa fiche ne s'ouvre qu'une fois.
  const consommee = useRef(false)
  const vue = useMemo(() => (ouverture === null ? null : { recherche: ouverture, consommee }), [ouverture])
  return (
    <OuvrirEcran.Provider value={ouvrir ?? null}>
      <OuvertureEcran.Provider value={vue}>
        <Forme d={d} />
      </OuvertureEcran.Provider>
    </OuvrirEcran.Provider>
  )
}

/** Le composant de la forme du descripteur. key : une autre procedure (un autre onglet) est un ecran neuf. */
function Forme({ d }: { d: DescripteurEcranVue }) {
  switch (d.forme) {
    case 'File': return <FormeFile key={d.code} d={d} />
    case 'Consultation': return <FormeConsultation key={d.code} d={d} />
    case 'Fiche': return <FormeFiche key={d.code} d={d} />
    case 'Saisie': return <FormeSaisie key={d.code} d={d} />
    case 'Referentiel': return <FormeReferentiel key={d.code} d={d} />
    case 'Etat': return <FormeEtat key={d.code} d={d} />
    case 'Audience': return <FormeAudience key={d.code} d={d} />
    case 'Operation': return <FormeOperation key={d.code} d={d} />
  }
}

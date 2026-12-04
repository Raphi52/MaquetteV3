// LA RECHERCHE COMMUNE des formes qui retrouvent un objet avant d'agir dessus (Consultation, Fiche) : les criteres de
// la fiche RIG v2 dans le panneau de gauche, la liste des resultats a droite (liste moderne), une ligne cliquee
// s'ouvre. Les criteres filtrent les lignes a l'ecran : chaque critere rempli doit se lire dans la ligne.
// DANS LA BASE (plan « RIG v3 100 % fonctionnel », lot 2) : quand un lecteur de l'ecran sait chercher (vue.recherche),
// le texte et les criteres partent aussi au serveur, un instant apres la frappe ; les lignes ainsi cherchees ne sont pas
// refiltrees a l'ecran : la base a deja choisi. La regle est celle de toutes les formes (useRecherche, commun.tsx).
// OUVERT PAR UN GESTE (lot 19 du plan-0b5d53ce, 04/12/2026 : « Envoyer au VGED » ouvre « Dossier RCS » sur le depot) : la recherche rendue
// par le geste (OuvertureEcran) remplit le champ et part dans la base ; quand elle ne trouve qu'une ligne, sa fiche s'ouvre, comme RIG v2
// ouvre le processus VGED sur le dossier. Une recherche qui trouve plusieurs lignes, ou aucune, laisse la liste a l'agent.

import { useContext, useEffect, useState } from 'react'
import { EnteteListe, ListeModerne, PiedListe } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  NoteRecherche, OuvertureEcran, PanneauCriteres, Provenance, TableLignes, memeRecherche, synthese, useRecherche, type LignesTenues,
  type LigneTenue, type Saisies,
} from './commun'

export function Resultats({ d, lignes: lues, ouvrir, forme, invite }: {
  d: DescripteurEcranVue; lignes: LignesTenues; ouvrir: (l: LigneTenue) => void; forme: string; invite: string
}) {
  const { vue, lignes, cherchee } = lues
  const ouverture = useContext(OuvertureEcran)
  const [texte, poserTexte] = useState(ouverture?.recherche ?? '')
  const [criteres, poserCriteres] = useState<Saisies>({})
  const { visibles, enBase } = useRecherche(lues, texte, criteres)
  // La fiche de la seule ligne trouvee par la recherche de l'ouverture, une fois (revenir aux resultats ne la rouvre pas).
  useEffect(() => {
    if (ouverture === null || ouverture.consommee.current || !memeRecherche(cherchee, { texte: ouverture.recherche, criteres: {} })) return
    ouverture.consommee.current = true
    if (texte === ouverture.recherche && visibles.length === 1) ouvrir(visibles[0]!)
  }, [ouverture, cherchee, texte, visibles, ouvrir])
  return (
    <div className="rig-proc__corps rig-eg" data-forme={forme}>
      <PanneauCriteres d={d} criteres={criteres} changer={(c, v) => poserCriteres((avant) => ({ ...avant, [c]: v }))}
                       effacer={() => poserCriteres({})} />
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={synthese(d, vue, lignes)}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche,
                               valider: () => { const premiere = visibles[0]; if (premiere) ouvrir(premiere) } }} />
        {vue && <Provenance vue={vue} />}
        <NoteRecherche enBase={enBase} />
        <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length} ouvrir={ouvrir} />
        <PiedListe aide={invite}>
          <span><b>{visibles.length}</b> résultat{visibles.length > 1 ? 's' : ''}</span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}


import { Intitule } from '../composants/Vignette'// Ecran des procedures du menu qui n'ont PAS d'ecran porte.
// Avant, elles retombaient sur l'ecran des Demandes : en demonstration,
// cela laissait croire que « Cloture » ou « Factures » affichaient les
// demandes. Un ecran qui se nomme est plus honnete qu'un ecran qui ment.
//
// Depuis le portage de septembre 2026, toutes les procedures du menu ont
// leur ecran SAUF celles dont RIG v2 ne contient rien a porter : le motif
// est alors affiche tel quel, avec le constat fait dans les sources v2.
//
// La largeur de lecture du motif reste celle de rig-nonmaq. Le panneau
// garde ainsi la hauteur du texte, meme dans une grande fenetre.

export interface ProprietesEcranNonMaquette {
  code: string
  libelle: string
  /** Raison precise, quand elle est connue, de l'absence d'ecran. */
  motif?: string | null
}

export function EcranNonMaquette({ libelle, motif }: ProprietesEcranNonMaquette) {
  return (
    <div className="rig-nonmaq">
      <div className="rig-proc__corps rig-proc__corps--simple">
        <section className="rig-zone rig-panneau">
          <div className="rig-nonmaq__kicker">Ecran a venir</div>
          <Intitule className="rig-nonmaq__titre rig-zone__titre">{libelle}</Intitule>
          <p className="rig-nonmaq__texte">{motif?.trim() ? motif : "Cet ecran n'est pas encore disponible."}</p>
        </section>
      </div>
    </div>
  )
}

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
// OUVRIR UN AUTRE ECRAN (lot 19 du plan-0b5d53ce) : la page donne de quoi ouvrir l'onglet d'un ecran sur une fiche (ouvrir, le geste
// « ouvrirEcran ») et la fiche sur laquelle un geste a ouvert celui-ci (ouverture) ; les formes les lisent (formes/commun.tsx).
// fix-ok: cause mesuree le 04/12/2026 (serveur du lot 19 sur la copie de dev) -- l'ouverture par RECHERCHE rendait 500 apres 120 s, la fiche
// « D-100 » se lit en 0,09 s : l'ouverture porte la fiche, plus de recherche ni de drapeau « consommee » a tenir ici.
// LE REPLI DE « À LIRE » (formes/commun.tsx, RepliLireEcran) vaut pour l'ecran, onglet par onglet : pose ici, il ne touche pas les autres.
// L'HABIT DES REFERENCES (plan-72560f4a, lot 9, 19/12/2026 ; regle « Habit des ecrans » de web/README.md) : la peinture du theme derriere
// chaque forme (.rig-eg::before, rig-accueil.css, celle de Commandes web) et chaque zone en PANNEAU -- les listes par HabitDesListes, ici,
// les panneaux de criteres par leur classe (formes/commun.tsx, FormeFile, FormeAudience, FormeEtat). Sous la racine d'une forme il n'y a
// que ces deux zones : rien d'autre ne tombe sur la peinture.

import { useMemo } from 'react'
import { HabitDesListes } from '../composants/ListeModerne'
import { EcranBateaux } from './EcranBateaux'
import { EcranCreanciersRepertories } from './EcranCreanciersRepertories'
import { EcranInscriptionEndettement } from './EcranInscriptionEndettement'
import { EcranInscriptionsMasse } from './EcranInscriptionsMasse'
import type { ContexteDossierVue, DescripteurEcranVue, FicheAOuvrirVue } from '../plan/types'
import { DossierDeLEcran, GroupeOuvert, OuvertureEcran, OuvrirDossier, OuvrirEcran, RepliLireEcran, type OuvrirEcranVue } from './formes/commun'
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
  /** Ouvre l'onglet d'un ecran genere sur une fiche (ResultatGeste.Ouvrir) ; absent hors de la page : rien ne s'ouvre. */
  ouvrir?: ((o: OuvrirEcranVue) => void) | undefined
  /** La fiche sur laquelle un geste a ouvert cet ecran ; absente : ouvert d'ailleurs. La page remonte l'ecran a chaque ouverture. */
  ouverture?: FicheAOuvrirVue | null | undefined
  /** Ouvre la page d'un dossier par son numero (geste « ouvrirNumero ») : le clic sur une ligne de file (conv-3050) ; absent hors de la page. */
  ouvrirDossier?: ((numero: string) => void) | undefined
  /** Le groupe sur lequel une entree du menu a ouvert cet ecran (EntreeMenu.Groupe) : sa liste s'ouvre filtree sur lui ; absent, toute la
   *  liste. La page remonte l'ecran quand il change. */
  groupe?: string | null | undefined
  /** Le dossier depuis lequel l'ecran a ete ouvert : il s'ouvre sur lui (formes/commun.tsx, DossierDeLEcran) ; absent ou null, ouvert d'ailleurs.
   *  La page remonte l'ecran quand il change. */
  dossier?: ContexteDossierVue | null | undefined
}

export function EcranGenere({ descripteur: d, ouvrir, ouverture = null, ouvrirDossier, groupe = null, dossier = null }: ProprietesEcranGenere) {
  // Le meme objet a chaque rendu : la page rend un contexte neuf a chaque vue, l'arrivee sur le dossier ne se joue qu'une fois.
  const { numero, siren = '', champ = null } = dossier ?? {}
  const surLeDossier = useMemo(() => (numero === undefined ? null : { numero, siren, champ, arrive: false }), [numero, siren, champ])
  return (
    <OuvrirEcran.Provider value={ouvrir ?? null}>
      <OuvrirDossier.Provider value={ouvrirDossier ?? null}>
        <OuvertureEcran.Provider value={ouverture}>
          <GroupeOuvert.Provider value={groupe}>
            <DossierDeLEcran.Provider value={surLeDossier}>
              <HabitDesListes.Provider value="rig-panneau">
                <RepliLireEcran><Forme d={d} /></RepliLireEcran>
              </HabitDesListes.Provider>
            </DossierDeLEcran.Provider>
          </GroupeOuvert.Provider>
        </OuvertureEcran.Provider>
      </OuvrirDossier.Provider>
    </OuvrirEcran.Provider>
  )
}

/** Le composant de la forme du descripteur. key : une autre procedure (un autre onglet) est un ecran neuf. */
function Forme({ d }: { d: DescripteurEcranVue }) {
  // Une file dont une ligne s'ouvre chez elle : le lot d'inscriptions recu, controle ligne par ligne (INS_M, lot 11 du plan-9ec7f16d).
  if (d.contenuDuLot) return <EcranInscriptionsMasse key={d.code} descripteur={d} />
  // Un repertoire qui se cherche a gauche et se tient a droite (CREANREP, lot 6 du plan-502d009e).
  if (d.code === 'PROC_CREANREP') return <EcranCreanciersRepertories key={d.code} descripteur={d} />
  // Les bateaux et navires, la meme mise en page (PROC_BATEAU, lot 7 du plan-502d009e).
  if (d.code === 'PROC_BATEAU') return <EcranBateaux key={d.code} descripteur={d} />
  // L'inscription d'endettement : le type d'abord, le recapitulatif toujours visible (PROC_CINS, lot 2 du plan-502d009e).
  if (d.code === 'PROC_CINS') return <EcranInscriptionEndettement key={d.code} descripteur={d} />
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

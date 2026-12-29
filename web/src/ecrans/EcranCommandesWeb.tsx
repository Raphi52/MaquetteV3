// Ecran PROC_COMMANDES_WEB — « Traitement des commandes » de NeoRIG, porte dans
// la maquette pour le voir avec ses themes.
//
// fix-ok: pas un correctif a l'aveugle -- lot 19 (plan-f4fb097f) : le récapitulatif dit « dans la file des éditions » pour
// les documents poses en base (fileEditions), la zone des types dit les types recus sans case (nonReconnus) ; cause mesuree :
// captures lot7\commandes-web-7 et -8 (aucune edition posee, types du flux non lus).
//
// MISE EN PAGE « PROUE » : direction n° 1 choisie par l'utilisateur au /draft du
// 19/11/2026, l'accueil applique tel quel. En haut, la RECHERCHE EN PILULE de
// l'accueil, qui filtre a chaque frappe (l'en-tete date + compte « à traiter »
// a ete retire le meme jour, conv-2010 : il prenait de la place, les tuiles
// donnent deja ces chiffres) ; puis une TUILE CHIFFREE par etat (grand rond, anneau qui se
// remplit de sa part des commandes), qui filtre la liste sur son etat. La liste
// est a gauche, la commande choisie s'ouvre a droite. Elle remplace les
// « Colonnes de statut » essayees le meme jour, et reprend la liste a plat de
// la « Boite de tri » (conv-1984), dont les onglets deviennent les tuiles.
//
// COMMANDE EN « ESCALIER » : direction choisie au /draft du 19/11/2026 (conv-1993).
// Chaque carte dit ses marches faites (« 2/3 »). Le detail descend en trois MARCHES
// reliees par un trait — dossier, choix (types ou certificats), edition — avec
// leur voyant ; une marche faite se replie en une ligne, celle qui manque reste
// ouverte, et Valider est le bout du trait (« Valider 2 / 3 »). Les marches sont
// calculees par le pont, sur la regle meme qui ferme Valider.
//
// OUVERTURE EN « FONDU SUR PLACE » : direction choisie au /draft du 19/11/2026
// (conv-2021). Ouvrir une commande resserre la liste en colonne pendant que le
// detail glisse a cote ; la fermeture rejoue le chemin a l'envers (useBascule).
//
// HABIT « COMMANDE OUVERTE » : variante 6 choisie au /draft du 18/12/2026 (conv-2786, « un truc futuriste dans l'esprit de
// l'accueil »). La peinture du theme derriere l'ecran (--rig-peinture), des panneaux de VERRE ; en haut, la recherche en pilule ; un
// BANDEAU de pastilles d'etat (le nombre sur son degrade, qui ROULE quand il change) et l'automate au bout ; la liste a gauche (nom,
// raison, jour) ; la commande ouverte a droite en grand panneau de verre au bord irise, ses trois marches EN LIGNE sous le titre, les
// decisions en bas a droite ; les familles en pastilles rondes tout en bas. Rien n'est retire : documents, enveloppe, donnees recues,
// face-a-face et consignes restent dans le panneau.
//
// TUILES QUI CHOISISSENT LE TABLEAU, ETIQUETTES, STATISTIQUES : maquette validee par l'utilisateur le 03/12/2026 (plan « Commandes
// web : automate de traitement + écrans réussies / ratées / manuelles », lot 2). Les tuiles chiffrees gardent leur forme et
// choisissent le tableau : « À traiter » (ce que l'automate a laisse, et les rejetees), « Mise en attente », « Validée »,
// « Commandes manuelles » (les saisies au guichet). Sous elles, les etiquettes de famille filtrent le tableau, et « Lancer
// l'automate ». Dans « À traiter », les statistiques de l'automate au-dessus du tableau. Le tableau, ses colonnes, les etiquettes et
// les statistiques : commandesWeb/Tableaux.tsx. Il remplace la liste en « accordeon » par groupe (conv-2024).
//
// Contenu repris de D:\RIG-V3 (lu sans y toucher) :
//   ListeCommandesWebNode.cs   « Nouvelle commande », ordre par type,
//                              pastille « Rapprochement direct ».
//   DetailCommandeWebNode.cs   zones selon le type (ZonesCommandeWebRegle),
//                              edition repliee et decisions en pied.
// Les libelles sont ceux de Libelles.resx ; les regles sont dans
// Metier/TraitementCommandes.cs, controlees par tests/CommandesWebCheck.
// Sans serveur, aucune base n'est branchee : un jeu neuf a chaque ouverture, marque « exemple ».
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026) : les commandes viennent de v2.COMMANDE_WEB
// (Pont/EcranCommandesWebBase.cs, Serveur/Socle/EcransMain/LectureCommandesWeb.cs) ; les gestes qui ecrivent (decider,
// saisir au guichet, corriger l'adresse) refusent et disent pourquoi ; en panne, le motif et aucune commande.
//
// Porte depuis Components/Ecrans/EcranCommandesWeb.razor (lot 2, 18/11/2026) :
// meme balisage, memes classes CSS. ECRAN A SESSION (src/session.tsx) : l'etat
// et les regles de l'ancien @code vivent dans Pont/EcranCommandesWeb.cs
// (SessionCommandesWeb) ; cet ecran affiche la vue et remonte chaque geste.

import { useEffect, useId, useLayoutEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from 'react'
import { Illustration, StyleIllustrations, type Motif } from './commandesWeb/Illustrations'
import { BarreListe, Filtrer, type Jeton, type Offert } from '../composants/BarreListe'
import { BarreChoixMultiples, copierTexte } from '../composants/ListeModerne'
import { contientSansCasse } from '../criteres'
import { PoigneeColonne } from '../composants/PoigneeColonne'
import { appeler, ecouter } from '../pont'
import { useConsultation } from './commandesWeb/Consultation'
import { Coordonnees, type CoordonneesCw } from './commandesWeb/Coordonnees'
import { ConfirmationDecision, DecisionCertificat, type DecisionCw } from './commandesWeb/Decisions'
import { Saisie, useSession, type Geste, type PontDeSession, type VueDeSession } from '../session'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import type { ContexteDossierVue, EditionFigee, LigneEdition, SuggestionsEditions } from '../plan/types'
import { toucheDeRecherche } from '../plan/clavier'
import { EditionsDossier } from '../plan/Editions'
import { ApercuCommande, type PieceApercue } from '../plan/Apercu'
import { CarteGuichet, ChoixClient, type GuichetCw } from './commandesWeb/ChoixClient'
import { FaceAFace, FaceType, type FaceCw, type PropositionCw } from './commandesWeb/FaceAFace'
import { Automate, Etiquettes, Statistiques, Tableau, type EtiquetteCw, type LigneCw, type StatistiquesCw } from './commandesWeb/Tableaux'
import { Intitule } from '../composants/Vignette'

export interface OptionCw { valeur: string; libelle: string }
export interface MessageCw { texte: string; severite: string }
export interface RechercheCw {
  famille: string
  familles: OptionCw[]
  du: string
  au: string
  siren: string
  reference: string
  enAttenteEnvoi: boolean
  dateTravail: string
}
export interface TuileCw {
  etat: string
  libelle: string
  nombre: number
  actif: boolean
  part: number
  detail: string
}
export interface EtatCw { icone: string; libelle: string }
export interface MembreCw { id: number; titre: string; icone: string; libelle: string }
export interface EnveloppeCw { reference: string; membres: MembreCw[]; etat: string; envoiEnAttente: boolean }
export interface ChampCw { libelle: string; valeur: string }
export interface DocumentCw { document: string; bac: string; exemplaires: string; origine: string }
export interface SaisieCw { famille: string; familles: OptionCw[]; denomination: string; siren: string; requerant: string }
/** Une commande traitee ; rattachement : le dossier et la demande de sa validation lus en base (lot 7 du plan « RIG v3 complet ») ;
 *  fileEditions : ses documents sont ceux de la file des editions de la base, qui attendent le service d'edition de RIG v2 (lot 19). */
export interface TraiteeCw {
  rejetee: boolean
  motif: string
  reference: string
  envoyes: DocumentCw[]
  rattachement?: string | null
  fileEditions?: boolean
}
/** distingue : cette adresse departage le dossier des autres dossiers trouves (voir EntiteCw.distinctions). */
export interface LigneEntiteCw { nature: string; adresse: string; nbInscriptions: number; distingue: boolean }
export interface EntiteCw {
  cle: string
  nonInscrit: boolean
  gestion: string
  designation: string
  siren: string
  type: string
  radie: boolean
  retenue: boolean
  lignes: LigneEntiteCw[]
  ecarts: string[]
  /** Toutes ses adresses et inscriptions, filtres ignores (lignes n'a que les visibles). */
  nbAdresses: number
  nbInscriptions: number
  /** La commande et le dossier concordent-ils ? null : rien a comparer. */
  sirenConcorde: boolean | null
  raisonConcorde: boolean | null
  gestionConcorde: boolean | null
  /**
   * Quand plusieurs dossiers trouves concordent TOUS avec la commande : ce qui
   * departage celui-ci des autres (« gestion », « siren », « raison », « adresse »),
   * mis en avant dans sa carte. Vide sinon.
   */
  distinctions: string[]
}
export interface RetenueCw { code: string; designation: string; radie: boolean; detail: string; ecarts: string[] }
export interface RapprochementCw {
  debiteur: boolean
  faillite: boolean
  aRetenue: boolean
  deplie: boolean
  traitee: boolean
  retenue: RetenueCw | null
  rechSiren: string
  rechRaison: string
  tousDebiteurs: boolean
  tousEtablissements: boolean
  message: string | null
  entites: EntiteCw[]
  resumeRapprochement: string
  /** Ce que la commande a reçu : la colonne « Commande » de la Correspondance. */
  commandeSiren: string
  commandeRaison: string
  /** Seul le certificat de non-faillite (faillite) montre et compare le n° de gestion. */
  commandeGestion: string
  /** Les champs de recherche sont montres (le lien « Chercher un autre dossier »). */
  rechercheOuverte: boolean
  /** Le dossier mis face a la commande ; null quand rien ne lui ressemble (commandesWeb/FaceAFace.tsx). */
  face: FaceCw | null
  /** Les dossiers du champ, le plus vraisemblable d'abord, pour ce que l'agent y a tape (texteDossier ; vide : pour la commande). */
  propositions: PropositionCw[]
  texteDossier: string
  /** Pourquoi l'automate n'a pas valide cette commande, en clair ; null quand rien ne bloque ici. */
  pourquoi: string | null
  /** Aucun dossier ni non-inscrit du greffe pour cette commande en cours (la regle du pont) : l'encart « Que faire ? » ; absent d'un pont d'avant. */
  rienNeCorrespond?: boolean
  /** « Créer le non-inscrit… » de l'encart (Pont/EcranCommandesWebPropositions.cs) ; nul sans encart, absent d'un pont d'avant. */
  creation?: CreationNonInscritCw | null
}
/**
 * Ce que montre la confirmation de « Créer le non-inscrit… » : la denomination, le SIREN et l'adresse de l'entreprise lus dans le flux
 * (« — » pour ce qui manque). motif : pourquoi le bouton est desactive (le refus de NéoRIG sans adresse), en bulle ; nul quand il s'offre.
 * ouverte : la confirmation est ouverte ; refus : le message de NéoRIG qui a refuse la derniere creation.
 */
export interface CreationNonInscritCw { denomination: string; siren: string; adresse: string; motif: string | null; ouverte: boolean; refus: string | null }
export interface ItemTypeCw { regroupement: boolean; code: string; libelle: string; enfant: boolean; coche: boolean }
/** nonReconnus : les types recus sans case (« Types reçus sans case correspondante : … »), nul sinon. */
export interface TypesCw { dateTravail: string; toutCoche: boolean; items: ItemTypeCw[]; quantite: number; nonReconnus?: string | null }
export interface SousTypeCw { valeur: string; libelle: string; inerte: boolean; coche: boolean }
export interface ControleCw { derniereFormalite: string; delai: string; seuil: number; issue: string; motif: string | null }
export interface NonOppositionCw {
  sousTypes: SousTypeCw[]
  quantite: number
  quantiteActive: boolean
  certificatDOpposition: boolean
  controle: ControleCw | null
  /** Pourquoi le controle n'est pas montre : aucun type coche, ou en base (Pont/EcranCommandesWeb.cs, SansControle). */
  sansControle?: string | null
  /** Le code produit recu (« CNO-RC ») et le type qu'il nomme ; vide et null quand la commande n'en dit rien. */
  produit: string
  typeProbable: string | null
}
export interface CertificatCw { valeur: string; libelle: string; quantite: number; actif: boolean; bloque: boolean; motif: string | null }
export interface CertificatsCw { dateTravail: string; lignes: CertificatCw[]; basculeFaillite: boolean; certificatDeFaillite: boolean }
export interface BandeCw { rejet: boolean; motifSaisi: string; confirmerRefuse: boolean; longueurMax: number }
/** Les editions prevues de la commande ouverte, montrees par le panneau Editions de la vue du dossier (plan/Editions.tsx, demande du
 *  10/12/2026, conv-2445) : une ligne par document, ses canaux Impression et Courriel (Pont/EcranCommandesWebEditions.cs). */
export interface EditionsCw {
  pieces?: ({ commande: number; maquette: string; corrigee: boolean } | null)[]
  apercu?: PieceApercue | null
  editions: LigneEdition[]
  replie: boolean
  figees: EditionFigee[]
  vide: string
  avis: string | null
  suggestions: SuggestionsEditions
}
export interface PiedCw {
  bande: BandeCw | null
  barre: string
  documents: DocumentCw[]
  attenteRefusee: boolean
  blocage: string | null
  avancement: string
  /** Les editions prevues, au format du panneau Editions du dossier ; absentes d'un pont d'avant : le tableau des documents. */
  edition?: EditionsCw | null
  /** Ce que le pied dit a la place de blocage quand rien ne correspond : la sortie ; Valider garde blocage en bulle. */
  sortie?: string | null
}
export interface EtapeCw { nom: string; faite: boolean; resume: string; manque: string | null }
export interface PanneauCw {
  id: number
  titre: string
  rang: number
  type: string
  etat: EtatCw | null
  nom: string
  reference: string
  sirenConsultation: string
  enveloppe: EnveloppeCw | null
  saisie: SaisieCw | null
  donneesRecues: ChampCw[]
  traitee: TraiteeCw | null
  motifAttente: string | null
  rapprochement: RapprochementCw | null
  types: TypesCw | null
  nonOpposition: NonOppositionCw | null
  certificats: CertificatsCw | null
  pied: PiedCw | null
  etapes: EtapeCw[]
  choixDeplie: boolean
  /** Une commande au guichet lue en base : la carte « Client et envoi » (lot 3 du plan-d8defb72, commandesWeb/ChoixClient.tsx). */
  guichet?: GuichetCw | null
  /** Une commande a traiter : ce que l'automate en a dit (la cause de son echec, ou qu'il ne l'a pas encore vue), en tete du detail. */
  raison?: string | null
  /** Apres la cause : ce qui manquait a son passage, mot pour mot (la consigne de l'escalier), quand il dit plus qu'elle. */
  consigne?: string | null
  decision?: DecisionCw | null
  passageReussi?: boolean | null
}
export interface VueCommandesWeb extends VueDeSession {
  tuiles: TuileCw[]
  rapide: string
  rechercheOuverte: boolean
  rechercheAffinee: boolean
  resumeCriteres: string
  recherche: RechercheCw
  message: MessageCw | null
  /** Le tableau de la tuile active (ATraiter, EnAttente, Validee, Manuelles) : ses colonnes. */
  tableau: string
  etiquettes: EtiquetteCw[]
  /** Les statistiques de l'automate, dans « À traiter » seulement. */
  statistiques: StatistiquesCw | null
  lignes: LigneCw[]
  panneau: PanneauCw | null
  coordonnees: CoordonneesCw | null
  /** D'ou viennent les commandes (Pont/LectureEcranMain.cs) ; absent d'un pont d'avant le lot 20. */
  mode?: ModeLecture
  /** Le motif d'une panne (mode autre que « serveur » et « demo »). */
  provenance?: string | null
  /** L'ecran suit la passe de l'automate qu'il a lancee : « passe en cours », relue par « SuivreAutomate » jusqu'a sa fin. */
  automateEnCours?: boolean
  /** Le tableau coupe au plafond de la lecture, dit en clair (« 500 premières sur 3 322… ») ; absent quand il est entier. */
  plafond?: string | null
  /** Les criteres appliques entiers, en une cle (TraitementCommandes.Cle) : elle change avec un filtre, pas avec une decision. */
  criteresAppliques: string
  /** L'interrupteur « Automate : éteint / allumé » : le reglage du greffe ; null ou absent sans base -- pas d'interrupteur. */
  automateAllume?: boolean | null
}

/** Les gestes qui ecrivent la commande ; leur message dit s'ils ont abouti. */
const EcritUneCommande: ReadonlySet<string> = new Set([
  'Decider', 'EnregistrerSaisie', 'AnnulerSaisie', 'ConfirmerAnnulerSaisie', 'EnregistrerAdresse', 'RevenirAdresseRecue', 'CreerNonInscrit',
])
const pont: PontDeSession<VueCommandesWeb> = {
  ouvrir: () => appeler<VueCommandesWeb>('EcranCommandesWeb.Ouvrir'),
  rouvrir: (saisie) => appeler<VueCommandesWeb>('EcranCommandesWeb.Rouvrir', saisie),
  agir: (session, geste, valeur) => appeler<VueCommandesWeb>('EcranCommandesWeb.Agir', session, geste, valeur),
  fermer: (session) => appeler<void>('EcranCommandesWeb.Fermer', session),
  finit: (geste, vue) => EcritUneCommande.has(geste) && vue.message?.severite === 'succes',
}

const InfobulleTypes = "Reçus dans la commande\nCommande web : seuls les types commandés sont affichés, pré-cochés. "
  + "Un regroupement (VN, ST…) inclut les types qu'il contient, affichés grisés. La quantité vaut pour chaque type coché."

/** Le compteur « − n + » ; « Un clic met 1, un autre remet 0 » au clic sur la valeur. */
function Compteur({ cible, valeur, actif, geste }: { cible: string; valeur: number; actif: boolean; geste: Geste }) {
  const poser = (sens: string) => geste('Compteur', { cible, sens })
  return (
    <span className={`rig-tcw__compteur-qte ${actif ? '' : 'rig-tcw__compteur-qte--inerte'}`}>
      <button className="rig-tcw__qte-bouton" title="Diminuer" aria-label="Diminuer" disabled={!actif || valeur <= 0}
              onClick={() => poser('moins')}>−</button>
      <button className="rig-tcw__qte-valeur" title="Un clic met 1, un autre remet 0" disabled={!actif}
              onClick={() => poser('valeur')}>{actif ? valeur : 0}</button>
      <button className="rig-tcw__qte-bouton" title="Augmenter" aria-label="Augmenter" disabled={!actif || valeur >= 99}
              onClick={() => poser('plus')}>+</button>
    </span>
  )
}

/** colonneOrigine : l'en-tete de la derniere colonne -- la regle qui produit le document (apercu), ou son etat dans la file des
 *  editions pour les documents poses en base (lot 19). */
function Documents({ documents, titreLigne, colonneOrigine = 'Origine de la règle' }:
  { documents: DocumentCw[]; titreLigne?: string; colonneOrigine?: string }) {
  return (
    <table className="rig-table rig-tcw__table">
      <thead><tr><th>Document</th><th>Bac</th><th>Ex.</th><th>{colonneOrigine}</th></tr></thead>
      <tbody>
        {documents.map((d, i) => (
          <tr key={i} title={titreLigne}>
            {/* La ligne tient sur une ligne (.rig-table tbody td) : l'origine, longue (imprimante, mail, mention de l'état), se lit entière au survol. */}
            <td>{d.document}</td><td>{d.bac}</td><td>{d.exemplaires}</td><td title={d.origine}>{d.origine}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

/**
 * « QUE FAIRE ? » quand rien ne correspond (demande du 18/12/2026, conv-2765 : « j'ai des cases rouges et je sais pas quoi faire »).
 * La regle est celle du pont (rienNeCorrespond) ; ici, les sorties en un clic : d'abord « Créer le non-inscrit… » (lot 3 du plan-0bad6f9f,
 * comme « Créer NI » de NéoRIG), qui ouvre une CONFIRMATION de ce qui sera cree -- rien n'est ecrit avant son « Créer » ; cree ou repris,
 * le pont le retient et l'encart s'efface. Puis chercher autrement, creer le non-inscrit dans RIG V2 (le SIREN et le nom copies, un par ligne,
 * puis chercher a nouveau) -- la sortie quand la creation est refusee, ou sans adresse de l'entreprise dans le flux --, rejeter ou mettre en attente.
 */
function QueFaire({ r, attenteRefusee, geste }: { r: RapprochementCw; attenteRefusee: boolean; geste: Geste }) {
  const [copie, setCopie] = useState<boolean | null>(null)
  const valeurs = [r.commandeSiren === '—' ? '' : r.commandeSiren.replace(/\s/g, ''), r.commandeRaison === '—' ? '' : r.commandeRaison].filter((v) => v !== '')
  const qui = r.debiteur ? 'Ce débiteur' : 'Ce dossier'
  const creation = r.creation ?? null
  return (
    <div className="rig-tcw__que-faire" role="region" aria-label="Que faire ?">
      <b className="rig-tcw__que-faire-titre">Que faire ?</b>
      <span>{creation === null
        ? `${qui} n'est pas connu du greffe. Si la commande est juste, créez le non-inscrit dans RIG V2, puis cherchez à nouveau ; sinon, rejetez-la.`
        : creation.motif === null
          ? `${qui} n'est pas connu du greffe. Si la commande est juste, « Créer le non-inscrit… » le crée et le retient comme `
            + `${r.debiteur ? 'débiteur' : 'dossier concerné'} ; sinon, rejetez-la.`
          : `${qui} n'est pas connu du greffe, et la commande ne porte pas d'adresse d'entreprise : si elle est juste, créez le non-inscrit `
            + 'dans RIG V2, puis cherchez à nouveau ; sinon, rejetez-la.'}</span>
      {creation?.ouverte ? (
        <div className="rig-tcw__creation" role="group" aria-label="Créer le non-inscrit">
          <b>Créer le non-inscrit</b>
          <dl className="rig-tcw__creation-champs">
            <dt>Dénomination</dt><dd>{creation.denomination}</dd>
            <dt>SIREN</dt><dd>{creation.siren}</dd>
            <dt>Adresse de l'entreprise</dt><dd>{creation.adresse}</dd>
          </dl>
          <span className="rig-tcw__discret">
            Lus dans la commande ; l'adresse est celle de l'entreprise, pas celle de livraison. Rien n'est écrit avant « Créer ».
          </span>
          <div className="rig-tcw__que-faire-boutons">
            <button className="rig-bouton rig-bouton--fort rig-tcw__bouton" onClick={() => geste('CreerNonInscrit')}>Créer</button>
            <button className="rig-bouton rig-tcw__bouton" onClick={() => geste('AnnulerCreationNonInscrit')}>Annuler</button>
          </div>
        </div>
      ) : (
        <div className="rig-tcw__que-faire-boutons">
          {creation && (
            <button className="rig-bouton rig-bouton--fort rig-tcw__bouton" disabled={creation.motif !== null}
                    title={creation.motif ?? 'Montre ce qui sera créé ; rien n\'est écrit avant « Créer ».'}
                    onClick={() => geste('OuvrirCreationNonInscrit')}>Créer le non-inscrit…</button>
          )}
          {!r.rechercheOuverte && (
            <button className="rig-bouton rig-tcw__bouton" onClick={() => geste('Basculer', 'RechercheRapprochementOuverte')}>Chercher autrement</button>
          )}
          {valeurs.length > 0 && (
            <button className="rig-bouton rig-tcw__bouton" onClick={() => { void copierTexte(valeurs.join('\r\n')).then(setCopie) }}>Copier pour RIG V2</button>
          )}
          <button className="rig-bouton rig-tcw__bouton" onClick={() => geste('RelancerRapprochement')}>Je l'ai créé : chercher à nouveau</button>
          <button className="rig-bouton rig-tcw__bouton rig-tcw__rejeter" onClick={() => geste('OuvrirBande', 'Rejeter')}>Rejeter…</button>
          <button className="rig-bouton rig-tcw__bouton" disabled={attenteRefusee} onClick={() => geste('OuvrirBande', 'MettreEnAttente')}>Mettre en attente…</button>
        </div>
      )}
      {creation?.refus && (
        <>
          <div role="alert" className="rig-tcw__ligne-statut rig-tcw__ligne-statut--rejet">{creation.refus}</div>
          <span className="rig-tcw__discret">Créez-le dans RIG V2 (« Copier pour RIG V2 »), puis « Je l'ai créé : chercher à nouveau ».</span>
        </>
      )}
      <span className="rig-tcw__discret">Suivant passe à la commande d'après sans rien décider.</span>
      {copie !== null && (
        <span role="status" className="rig-tcw__discret">{copie
          ? `Copié : ${valeurs.join(' puis ')}, un par ligne. Collez-les dans la création du non-inscrit de RIG V2.`
          : `La copie a échoué : recopiez ${valeurs.join(' et ')} dans RIG V2.`}</span>
      )}
    </div>
  )
}

/** `dite` : la raison de l'automate est deja en tete du panneau, la zone ne la repete pas. */
function ZoneRapprochement({ r, dite, attenteRefusee, geste }: { r: RapprochementCw; dite: boolean; attenteRefusee: boolean; geste: Geste }) {
  const resume = r.aRetenue && !r.deplie
  const texte = (champ: string) => (valeur: string) => geste('Texte', { champ, valeur })
  // La recherche par criteres (SIREN, elements du nom, tous les debiteurs) se replie derriere ce lien : le champ du dossier cherche deja.
  const lienRecherche = !resume
  const lienDossier = r.aRetenue && !r.traitee
  // Sous l'encart « Que faire ? », la ligne de la recherche reste : le pont en ote seulement la phrase qui redit l'encart
  // (SessionCommandesWeb.VueRapprochement) ; une recherche a la main vide ou mal tapee y dit pourquoi rien n'a ete cherche.
  const queFaire = r.rienNeCorrespond === true && !r.traitee
  return (
    <section className="rig-tcw__zone">
      <div className="rig-tcw__zone-tete">
        <Intitule balise="span" className="rig-tcw__section">{r.debiteur ? 'Débiteur — rapprochement' : 'Dossier concerné'}</Intitule>
        {!r.debiteur && !resume && r.pourquoi === null && (
          <span className="rig-tcw__discret">{r.faillite
            ? 'Résolution directe par le n° de gestion reçu : aucune recherche à faire dans le cas nominal.'
            : 'Un seul dossier attendu. Si la recherche ne ramène rien, la création du non-inscrit se fait dans RIG V2.'}</span>
        )}
        {(lienRecherche || lienDossier) && <span className="rig-tcw__espace"></span>}
        {lienRecherche && (
          <button className="rig-tcw__lien" aria-expanded={r.rechercheOuverte}
                  onClick={() => geste('Basculer', 'RechercheRapprochementOuverte')}>
            {r.rechercheOuverte ? 'Masquer la recherche' : 'Chercher un autre dossier'}
          </button>
        )}
        {lienDossier && (
          <button className="rig-tcw__lien" onClick={() => geste('Basculer', 'RapprochementDeplie')}>{resume ? 'Changer de dossier' : 'Replier'}</button>
        )}
      </div>
      {resume && r.retenue ? (
        <>
          {/* Le dossier retenu en UNE ligne (maquette « Boite de tri ») : son
              n° de gestion, son nom, la pastille, et l'adresse du siege. */}
          <div className="rig-tcw__retenue">
            <span className="rig-tcw__retenue-code">{r.retenue.code}</span>
            <b>{r.retenue.designation}</b>
            <span className="rig-tcw__pastille rig-tcw__pastille--retenue">RETENUE</span>
            {r.retenue.radie && <span className="rig-tcw__pastille rig-tcw__pastille--radie">RADIÉ</span>}
            <span className="rig-tcw__retenue-detail">{r.retenue.detail}</span>
          </div>
          {r.retenue.ecarts.map((ecart, i) => (
            <div key={i} className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente">≠ {ecart}</div>
          ))}
        </>
      ) : (
        <>
          {r.rechercheOuverte && <div className="rig-tcw__rech-debiteur">
            <Saisie className="rig-saisie-champ__saisie" aria-label="SIREN" placeholder="SIREN"
                    valeur={r.rechSiren} changer={texte('RechSiren')} />
            <Saisie className="rig-saisie-champ__saisie" aria-label="Raison sociale" placeholder="Raison sociale"
                    valeur={r.rechRaison} changer={texte('RechRaison')} />
            <button className="rig-bouton rig-tcw__bouton" onClick={() => geste('RelancerRapprochement')}>Rechercher</button>
            {r.debiteur && (
              <>
                <button className={`rig-bascule ${r.tousDebiteurs ? 'rig-bascule--actif' : ''}`} onClick={() => geste('Basculer', 'TousDebiteurs')}>
                  <span className="rig-bascule__temoin"></span><span>Tous les débiteurs</span>
                </button>
                <button className={`rig-bascule ${r.tousEtablissements ? 'rig-bascule--actif' : ''}`} onClick={() => geste('Basculer', 'TousEtablissements')}>
                  <span className="rig-bascule__temoin"></span><span>Tous les établissements</span>
                </button>
              </>
            )}
          </div>}
          {r.pourquoi !== null && !dite && <p className="rig-tcw__face-pourquoi">{r.pourquoi}</p>}
          {queFaire && (
            <QueFaire key={`${r.commandeSiren}|${r.commandeRaison}`} r={r} attenteRefusee={attenteRefusee} geste={geste} />
          )}
          {r.message !== null && (r.rechercheOuverte || r.face === null || r.pourquoi === null) && (
            <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--info">{r.message}</div>
          )}
          <FaceAFace r={r} geste={geste} />
          {r.rechercheOuverte && r.entites.length > 0 && <div className="rig-tcw__resume">{r.resumeRapprochement}</div>}
        </>
      )}
    </section>
  )
}

/** Le filtre local d'une liste de cases ou de certificats, des 4 choix : il ne resserre que l'affichage, aucun geste du pont ne change
 *  (Échap le vide). */
function FiltreCases({ etiquette, total, valeur, changer }: { etiquette: string; total: number; valeur: string; changer: (v: string) => void }) {
  if (total < 4) return null
  return (
    <div className="rig-choix-multiples">
      <input type="text" className="rig-choix-multiples__filtre" placeholder="Filtrer…" aria-label={`Filtrer ${etiquette}`}
             spellCheck={false} autoComplete="off" value={valeur} onChange={(e) => changer(e.target.value)}
             onKeyDown={(e) => { if (e.key === 'Escape' && valeur !== '') { e.preventDefault(); e.stopPropagation(); changer('') } }} />
    </div>
  )
}

/** Un choix garde par le filtre local (vide : tous) : son code ou son libelle le contient, sans tenir compte de la casse. */
const garde = (filtre: string, ...textes: string[]) => filtre.trim() === '' || textes.some((t) => contientSansCasse(t, filtre.trim()))

function ZoneTypes({ t, geste }: { t: TypesCw; geste: Geste }) {
  const [filtre, setFiltre] = useState('')
  const cases = t.items.filter((k) => !k.regroupement)
  // Filtre pose : les cases qui le gardent, sans les titres de regroupement.
  const montres = filtre.trim() === '' ? t.items : cases.filter((k) => garde(filtre, k.code, k.libelle))
  return (
    <section className="rig-tcw__zone"
             title={InfobulleTypes}>
      <div className="rig-tcw__zone-tete">
        <Intitule balise="span" className="rig-tcw__section">Types d'inscription commandés</Intitule>
      </div>
      <div className="rig-tcw__discret">Travail {t.dateTravail} · Fraîcheur {t.dateTravail}</div>
      {t.items.length === 0 ? (
        <div className="rig-tcw__discret">Aucun type d'inscription n'a été reçu avec cette commande.</div>
      ) : (
        <>
          <FiltreCases etiquette="types d'inscription" total={cases.length} valeur={filtre} changer={setFiltre} />
          <label className="rig-tcw__case rig-tcw__case--tout">
            <input type="checkbox" checked={t.toutCoche} onChange={(e) => geste('CocherTous', e.currentTarget.checked)} />
            <span>Tout cocher</span>
          </label>
          {montres.length === 0 && <div className="rig-tcw__discret">Aucun type ne répond à ce filtre.</div>}
          {montres.map((k) => k.regroupement ? (
            <div key={`g:${k.code}`} className="rig-tcw__regroupement">{k.code} — {k.libelle}</div>
          ) : (
            <label key={k.code} className={`rig-tcw__case ${k.enfant ? 'rig-tcw__case--enfant' : ''}`}>
              <input type="checkbox" checked={k.coche}
                     onChange={(e) => geste('CocherType', { code: k.code, coche: e.currentTarget.checked })} />
              <span className="rig-tcw__case-code">{k.code}</span><span>{k.libelle}</span>
            </label>
          ))}
          <div className="rig-tcw__quantite">
            <span>Qté</span>
            <Compteur cible="QuantiteInscriptions" valeur={t.quantite} actif={true} geste={geste} />
          </div>
        </>
      )}
      {t.nonReconnus && <div className="rig-tcw__discret">{t.nonReconnus}</div>}
    </section>
  )
}

function ZoneNonOpposition({ n, decision, geste }: { n: NonOppositionCw; decision: DecisionCw | null; geste: Geste }) {
  const controle = n.controle
  const [filtre, setFiltre] = useState('')
  const montres = n.sousTypes.filter((st) => garde(filtre, st.libelle))
  const cochables = montres.filter((st) => !st.inerte)
  return (
    <>
      <section className="rig-tcw__zone">
        <div className="rig-tcw__zone-tete"><Intitule balise="span" className="rig-tcw__section">Type de certificat de non-opposition</Intitule></div>
        <FaceType n={n} geste={geste} />
        <div className="rig-tcw__discret">Coché d'après le sous-type reçu dans le flux ; les autres s'ajoutent à la main. CNO-IP reste affiché mais non sélectionnable : il relève du processus IP suivi.</div>
        {n.sousTypes.length >= 4 && (
          // « Tout » / « Aucun » coche les sous-types montrés par le même geste qu'une case (un inerte, CNO-IP, reste tel quel).
          <BarreChoixMultiples etiquette="sous-types" total={n.sousTypes.length} visibles={cochables.length}
                               actifs={cochables.filter((st) => st.coche).length} filtre={filtre} changerFiltre={setFiltre}
                               basculerTout={(cocher) => {
                                 for (const st of cochables) if (st.coche !== cocher) geste('SousType', { valeur: st.valeur, coche: cocher })
                               }} />
        )}
        {montres.map((st) => (
          <label key={st.valeur} className={`rig-tcw__case ${st.inerte ? 'rig-tcw__case--inerte' : ''}`}>
            <input type="checkbox" disabled={st.inerte} checked={st.coche}
                   onChange={(e) => geste('SousType', { valeur: st.valeur, coche: e.currentTarget.checked })} />
            <span>{st.libelle}</span>
          </label>
        ))}
        <div className="rig-tcw__quantite">
          <span>Qté</span>
          <Compteur cible="QuantiteCno" valeur={n.quantite} actif={n.quantiteActive} geste={geste} />
        </div>
        <label className="rig-tcw__case" title="À cocher si une opposition a été formée : le certificat d'opposition remplace alors les certificats de non-opposition commandés.">
          <input type="checkbox" checked={n.certificatDOpposition} disabled={!!decision && !decision.oppositionPossible && !n.certificatDOpposition}
                 onChange={(e) => geste('CertificatDOpposition', e.currentTarget.checked)} />
          <span>Délivrer le certificat d'opposition</span>
        </label>
      </section>

      {!decision && <section className="rig-tcw__zone">
        <div className="rig-tcw__zone-tete"><Intitule balise="span" className="rig-tcw__section">Contrôle de délivrance</Intitule></div>
        {controle === null ? (
          <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente">{n.sansControle}</div>
        ) : (
          <>
            <div className="rig-tcw__mesures">
              <div><span className="rig-tcw__libelle-fiche">Dernière formalité</span><b>{controle.derniereFormalite}</b></div>
              <div><span className="rig-tcw__libelle-fiche">Délai</span><b>{controle.delai}</b></div>
            </div>
            <div className="rig-tcw__discret">Le certificat se délivre lorsque {controle.seuil} jours se sont écoulés depuis la dernière formalité enregistrée sur l'entreprise.</div>
            {controle.issue === 'Delivrance' ? (
              <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--ok">Délivrance possible : le délai est dépassé.</div>
            ) : controle.issue === 'Reserve' ? (
              <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente">{controle.motif} Délivrance possible malgré cette réserve. Vous pouvez aussi mettre la commande en attente.</div>
            ) : (
              <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--rejet">{controle.motif}</div>
            )}
          </>
        )}
      </section>}
    </>
  )
}

function ZoneCertificats({ c, geste }: { c: CertificatsCw; geste: Geste }) {
  const [filtre, setFiltre] = useState('')
  return (
    <section className="rig-tcw__zone">
      <div className="rig-tcw__zone-tete">
        <Intitule balise="span" className="rig-tcw__section">Certificats</Intitule>
        <span className="rig-tcw__discret">Travail {c.dateTravail}</span>
      </div>
      <FiltreCases etiquette="certificats" total={c.lignes.length} valeur={filtre} changer={setFiltre} />
      {c.lignes.filter((cert) => garde(filtre, cert.libelle)).map((cert) => (
        <div key={cert.valeur} className={`rig-tcw__certificat ${cert.bloque ? 'rig-tcw__certificat--bloque' : ''}`}>
          <span className="rig-tcw__certificat-nom">{cert.libelle}</span>
          <Compteur cible={cert.valeur} valeur={cert.quantite} actif={cert.actif} geste={geste} />
          {cert.motif !== null && <span className="rig-tcw__motif">{cert.motif}</span>}
        </div>
      ))}
      {c.basculeFaillite && (
        <label className="rig-tcw__case" title="Le certificat de faillite remplace le certificat de non-faillite.">
          <input type="checkbox" checked={c.certificatDeFaillite} onChange={(e) => geste('CertificatDeFaillite', e.currentTarget.checked)} />
          <span>Délivrer le certificat de faillite</span>
        </label>
      )}
    </section>
  )
}

/** Une marche de l'escalier : son contenu, sous les marches en ligne du haut du panneau, qui portent son voyant. */
function Marche({ e, children }: { e: EtapeCw; children: ReactNode }) {
  return (
    <div className={`rig-tcw__marche ${e.faite ? 'rig-tcw__marche--faite' : 'rig-tcw__marche--a-faire'}`}>
      <div className="rig-tcw__marche-corps">{children}</div>
    </div>
  )
}

const illustrationsEtapes = ['dossier', 'certificat', 'imprimante'] as const

/** Ouvrir un résumé ne change ni l'étape à faire, ni les choix de l'agent. */
function Marches({ p }: { p: PanneauCw }) {
  const [ouverte, ouvrir] = useState<number | null>(null)
  const id = useId()
  const enCours = p.etapes.findIndex(e => !e.faite)
  const etape = ouverte === null ? null : p.etapes[ouverte]
  return <>
    <ol className="rig-tcw__marches" aria-label="Marches de la commande">
      {p.etapes.map((e, i) => (
        <li key={e.nom} className={['rig-tcw__pas', e.faite && 'rig-tcw__pas--fait', i === enCours && 'rig-tcw__pas--en-cours'].filter(Boolean).join(' ')}>
          <span className="rig-tcw__voyant" role="img" aria-label={e.faite ? `${e.nom} : fait` : `${e.nom} : à faire`}
                title={e.manque ?? e.nom}>{i + 1}</span>
          <button type="button" className="tcw-etape" aria-expanded={ouverte === i} aria-controls={id}
                  title={e.manque ?? e.nom} onClick={() => ouvrir(ouverte === i ? null : i)}>
            <Illustration motif={illustrationsEtapes[i] ?? 'dossier'} />
            <b className="rig-tcw__pas-nom">{e.nom}</b>
          </button>
        </li>
      ))}
    </ol>
    <div id={id} className="tcw-resume" hidden={!etape}>
      {etape && <>
        {ouverte === 0 && <b>{p.rapprochement?.retenue?.designation ?? p.nom}</b>}
        <span>{etape.manque || etape.resume || etape.nom}</span>
        {ouverte === 2 && p.pied?.documents.map((d, i) =>
          <span key={i}>{[d.document, d.bac, d.exemplaires && `× ${d.exemplaires}`].filter(Boolean).join(' · ')}</span>)}
      </>}
    </div>
  </>
}

/** La commande sous celle qui est ouverte, dans l'ordre du tableau montre ; la premiere quand la commande ouverte n'y est plus (la
 *  recherche l'a filtree) ; null a la derniere. */
function commandeSuivante(lignes: LigneCw[]): LigneCw | null {
  return lignes[lignes.findIndex((l) => l.active) + 1] ?? null
}

/** « Suivant », en bas a droite du detail (demande du 17/12/2026) : ouvre la commande suivante sans rien decider de celle-ci, comme un
 *  clic sur sa ligne -- y compris la liste repliee. */
function Suivant({ suivante, geste }: { suivante: LigneCw | null; geste: Geste }) {
  return (
    <button className="rig-bouton rig-tcw__bouton rig-tcw__suivant" disabled={suivante === null}
            title={suivante === null ? 'Dernière commande de la liste' : `Commande suivante : ${suivante.nom}`}
            onClick={() => { if (suivante) geste('Choisir', suivante.id) }}>
      Suivant
      <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12h14M13 6l6 6-6 6" /></svg>
    </button>
  )
}

// NéoRIG 75b5223b3, DetailCommandeWebNode.cs:739-791 : l'envoi concerne les documents réellement envoyés.
function titreTraitement(t: TraiteeCw) {
  if (t.rejetee) return 'Commande rejetée'
  if (t.envoyes.length === 0) return 'Documents de la commande'
  return t.fileEditions ? 'File des éditions' : 'Ce qui a été envoyé'
}

/** `sortant` : la commande vient d'etre fermee ; le panneau reste le temps de la
 *  bascule, INERTE (ni clic ni focus : la session ne la connait plus) et cache aux
 *  lecteurs d'ecran, pendant que la CSS le fait ressortir. */
function Panneau({ session, p, suivante, geste, sortant = false }: { session: string; p: PanneauCw; suivante: LigneCw | null; geste: Geste; sortant?: boolean }) {
  const consultation = useConsultation(session, p, sortant)
  const [envoi, envoyer] = useState<EnveloppeCw | null>(null)
  if (!sortant && consultation.vue) return consultation.vue
  const texte = (champ: string) => (valeur: string) => geste('Texte', { champ, valeur })
  const pied = p.pied
  const apercu = !p.traitee && !sortant ? pied?.edition?.apercu : null
  const agirPiece = (nom: string, valeur?: unknown) => {
    if (nom === 'editionSupprimer' || nom === 'editionRetablir') {
      const piece = pied?.edition?.pieces?.[(valeur as { ligne: number }).ligne]
      if (!piece) return
      valeur = { commande: piece.commande, maquette: piece.maquette }
    }
    geste('Edition', { nom, valeur })
  }
  if (apercu && apercu.commande === p.id)
    return <ApercuCommande key={JSON.stringify([session, p.id, apercu.maquette, apercu.controle, apercu.vue.textes])}
                           piece={apercu} plan={agirPiece} />
  // Le rapprochement sait POURQUOI (« le SIREN … n'est dans aucun dossier du greffe ») : il le dit en tete, a la place de la consigne que le
  // pied repete deja.
  const suite = p.rapprochement?.pourquoi ?? p.consigne
  const [dossier, choix, edition] = p.etapes
  return (
    <section className="rig-tcw__panneau rig-panneau" aria-label={p.titre} inert={sortant}>
      <div className="tcw-lecture">
      <div className="rig-tcw__panneau-haut">
        <div className="rig-tcw__panneau-tete">
          <Illustration motif={p.rapprochement?.debiteur ? 'rapprochement' : p.guichet || p.saisie ? 'manuelles' : 'recu'} />
          <span className={`rig-tcw__type rig-tcw__rang-${p.rang}`}>{p.type}</span>
          {p.etat && (
            <span className="rig-tcw__etat"><span className={`rig-tcw__icone rig-tcw__icone--${p.etat.icone}`}></span>{p.etat.libelle}</span>
          )}
          <span className="rig-tcw__reference">{p.reference}</span>
          <span className="rig-tcw__espace"></span>
          <button className="rig-tcw__fermer rig-tcw__fermer--rond" title="Fermer" aria-label="Fermer" onClick={() => geste('FermerPanneau')}>×</button>
        </div>
        <div className="rig-tcw__titre">{p.nom}</div>
        {/* Les memes conditions que l'escalier du detail : une commande a decider. */}
        {pied && dossier && choix && edition && !p.traitee && !p.saisie && <Marches p={p} />}
        {consultation.boutons(geste)}
        {p.enveloppe && (
          <div className="rig-tcw__enveloppe">
            <svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="5.5" width="18" height="13" rx="2" /><path d="M3.5 7l8.5 6 8.5-6" /></svg>
            {/* Un blanc apres « — avec » et un avant « · » : dans le .razor, ils
                finissaient et ouvraient un texte NON vide, que Razor garde (il ne
                retire que les blancs SEULS autour du @foreach, donc rien entre deux
                membres). Vu a la comparaison des captures du 19/11/2026 (IG-90812). */}
            <span className="rig-tcw__enveloppe-texte">
              <b>Enveloppe · {p.enveloppe.reference}</b> — avec{' '}{p.enveloppe.membres.map((mb) => (
                <button key={mb.id} className="rig-tcw__membre" title={mb.titre} onClick={() => geste('Choisir', mb.id)}>
                  <span className={`rig-tcw__icone rig-tcw__icone--${mb.icone}`}></span>{mb.libelle}
                </button>
              ))}{' '}· <span className="rig-tcw__discret">{p.enveloppe.etat}</span>
            </span>
            {p.enveloppe.envoiEnAttente && (
              <button className="rig-tcw__lien" disabled={envoi === p.enveloppe} onClick={() => {
                envoyer(p.enveloppe)
                geste('EnvoyerSansAttendre', { id: p.id })
              }}>{envoi === p.enveloppe ? 'Mise en file…' : 'Envoyer sans attendre'}</button>
            )}
          </div>
        )}
      </div>

      <div className="rig-tcw__detail">
        {/* La raison en tete : ce que l'automate a dit de cette commande a traiter (lot 2 du plan de l'automate). */}
        {p.passageReussi && p.traitee && <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--ok">Validée par l’automate</div>}
        {p.raison && (
          <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--rejet rig-tcw__raison-tete" role="note">
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 4l9 16H3zM12 10v4M12 17v.5" /></svg>
            <span>{p.passageReussi === false && 'À reprendre après le passage de l’automate · '}<b>{suite ? p.raison.replace(/\.$/, '') : p.raison}</b>{suite && <span className="rig-tcw__consigne"> — {suite}</span>}
              {p.passageReussi === false && p.consigne && p.consigne !== suite && <span className="rig-tcw__consigne"> {p.consigne}</span>}
            </span>
          </div>
        )}
        {p.guichet ? <CarteGuichet g={p.guichet} geste={geste} /> : p.saisie ? (
          <section className="rig-tcw__zone">
            <div className="rig-tcw__zone-tete">
              <Intitule balise="span" className="rig-tcw__section">Informations saisies</Intitule>
            </div>
            <div className="rig-tcw__saisie">
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Type de commande</span>
                <select className="rig-saisie-champ__saisie" value={p.saisie.famille}
                        onChange={(e) => geste('ChoisirTypeSaisi', e.currentTarget.value)}>
                  {p.saisie.familles.map((f) => <option key={f.valeur} value={f.valeur}>{f.libelle}</option>)}
                </select>
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Raison sociale</span>
                <Saisie className="rig-saisie-champ__saisie" valeur={p.saisie.denomination} changer={texte('Denomination')} />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">SIREN</span>
                <Saisie className="rig-saisie-champ__saisie" valeur={p.saisie.siren} changer={texte('Siren')} />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Nom du requérant</span>
                <Saisie className="rig-saisie-champ__saisie" valeur={p.saisie.requerant} changer={texte('Requerant')} />
              </label>
            </div>
            <div className="rig-tcw__actions-saisie">
              <button className="rig-bouton" onClick={() => geste('AnnulerSaisie')}>Annuler la commande</button>
              <button className="rig-bouton rig-bouton--fort" onClick={() => geste('EnregistrerSaisie')}>Enregistrer la saisie</button>
            </div>
          </section>
        ) : (
          <details className="rig-tcw__zone rig-tcw__recues">
            <Intitule balise="summary" className="rig-tcw__section">Données reçues</Intitule>
            <dl className="rig-tcw__champs">
              {p.donneesRecues.map((d, i) => [<dt key={`t${i}`}>{d.libelle}</dt>, <dd key={`d${i}`}>{d.valeur}</dd>])}
            </dl>
          </details>
        )}

        {p.traitee ? (
          <section className="rig-tcw__zone">
            <div className="rig-tcw__zone-tete"><Intitule balise="span" className="rig-tcw__section">{titreTraitement(p.traitee)}</Intitule></div>
            {p.traitee.rattachement && <div className="rig-tcw__ligne-statut">{p.traitee.rattachement}</div>}
            {p.traitee.rejetee ? (
              <>
                <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--rejet">Motif du rejet : {p.traitee.motif}</div>
                <div className="rig-tcw__discret">Aucun document n'a été édité pour cette demande.</div>
              </>
            ) : p.traitee.envoyes.length === 0 ? (
              <div className="rig-tcw__discret">Aucun document n'a été édité pour cette demande.</div>
            ) : (
              <>
                <div className="rig-tcw__discret">
                  Demande n° {p.traitee.reference} · {p.traitee.envoyes.length} document(s)
                  {p.traitee.fileEditions ? ' dans la file des éditions' : ' envoyé(s)'}
                </div>
                <Documents documents={p.traitee.envoyes}
                           colonneOrigine={p.traitee.fileEditions ? 'État dans la file' : 'Origine de la règle'} />
              </>
            )}
            <div className="rig-tcw__discret">Commande traitée : consultation seule, aucune action possible.</div>
          </section>
        ) : !p.saisie && (
          <>
            {p.motifAttente !== null && (
              <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente">Motif de la mise en attente : {p.motifAttente}</div>
            )}
            {pied && dossier && choix && edition && (
              <div className="rig-tcw__escalier">
                <Marche e={dossier}>
                  {p.rapprochement && <ZoneRapprochement r={p.rapprochement} dite={!!p.raison} attenteRefusee={!!p.pied?.attenteRefusee} geste={geste} />}
                </Marche>
                <Marche e={choix}>
                  {choix.faite && !p.choixDeplie ? (
                    <div className="rig-tcw__marche-ligne">
                      <Intitule balise="span" className="rig-tcw__section">{choix.nom}</Intitule>
                      <span className="rig-tcw__marche-resume">{choix.resume}</span>
                      <button className="rig-tcw__lien" onClick={() => geste('Basculer', 'ChoixDeplie')}>Modifier</button>
                    </div>
                  ) : (
                    <>
                      {p.types && <ZoneTypes t={p.types} geste={geste} />}
                      {p.nonOpposition && <ZoneNonOpposition n={p.nonOpposition} decision={p.decision ?? null} geste={geste} />}
                      {p.certificats && <ZoneCertificats c={p.certificats} geste={geste} />}
                      {choix.faite && (
                        <button className="rig-tcw__lien rig-tcw__marche-replier" onClick={() => geste('Basculer', 'ChoixDeplie')}>Replier</button>
                      )}
                    </>
                  )}
                  {p.decision && <DecisionCertificat p={p} d={p.decision} geste={geste} />}
                </Marche>
                <Marche e={edition}>
                  {/* Le panneau Editions de la vue du dossier, dans le flux de la marche ; ses gestes partent sous « Edition ». */}
                  {pied.edition ? (
                    <EditionsDossier editions={pied.edition.editions} replie={pied.edition.replie} figees={pied.edition.figees}
                                     vide={pied.edition.vide} avis={pied.edition.avis} suggestions={pied.edition.suggestions}
                                     plan={agirPiece} integre actionsPiece={ligne => {
                                       const piece = pied.edition?.pieces?.[ligne]
                                       if (!piece || piece.commande !== p.id || p.traitee) return null
                                       const cle = { commande: piece.commande, maquette: piece.maquette }
                                       return <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4 }}>
                                         <button type="button" className="rig-tcw__doc"
                                           onClick={() => agirPiece('editionVoir', cle)}>{piece.corrigee ? 'Voir la correction' : 'Voir'}</button>
                                         {piece.corrigee && <button type="button" className="rig-tcw__doc"
                                           onClick={() => agirPiece('editionAnnuler', cle)}>Annuler la correction</button>}
                                       </div>
                                     }} />
                  ) : (
                    <details className="rig-tcw__edition">
                      <summary title="Édition & impression">{pied.barre}</summary>
                      <Documents documents={pied.documents}
                                 titreLigne="Voir le document tel que la validation l'éditera (rien n'est imprimé). Double-clic sur la ligne : même effet." />
                    </details>
                  )}
                </Marche>
              </div>
            )}
          </>
        )}
      </div>
      </div>

      {!pied ? (
        // Rien a decider (commande traitee, ou saisie en cours) : le pied ne garde que « Suivant ».
        <footer className="rig-tcw__pied">
          <div className="rig-tcw__pied-ligne"><Suivant suivante={suivante} geste={geste} /></div>
        </footer>
      ) : (
        <footer className="rig-tcw__pied">
          {pied.bande && (
            <div className={`rig-tcw__bande ${pied.bande.rejet ? 'rig-tcw__bande--rejet' : 'rig-tcw__bande--attente'}`}>
              <label className="rig-tcw__bande-champ">
                <span>{pied.bande.rejet ? 'Motif du rejet' : 'Motif de la mise en attente (facultatif)'}</span>
                <Saisie className="rig-saisie-champ__saisie" maxLength={pied.bande.longueurMax}
                        placeholder="Saisir le motif…" valeur={pied.bande.motifSaisi} changer={texte('MotifSaisi')} />
              </label>
              <button className={`rig-bouton rig-tcw__bouton ${pied.bande.rejet ? 'rig-tcw__bouton--danger' : 'rig-bouton--fort'}`}
                      disabled={pied.bande.confirmerRefuse}
                      {...(pied.bande.rejet ? { title: 'Obligatoire pour un rejet' } : {})}
                      onClick={() => geste('Decider', pied.bande!.rejet ? 'Rejeter' : 'MettreEnAttente')}>{pied.bande.rejet ? 'Confirmer le rejet' : 'Confirmer la mise en attente'}</button>
              <button className="rig-bouton rig-tcw__bouton" onClick={() => geste('FermerBande')}>Annuler</button>
            </div>
          )}
          <div className="rig-tcw__pied-ligne">
            <div className="rig-tcw__decisions">
              {/* Une saisie au guichet ne se rejette ni ne se met en attente : elle se valide ou s'annule (TraiterCommandeWebService.cs:422-425). */}
              {!p.guichet && (
                <button className="rig-bouton rig-tcw__bouton rig-tcw__rejeter"
                        onClick={() => geste('OuvrirBande', 'Rejeter')}>Rejeter…</button>
              )}
              {!p.guichet && (
                <button className="rig-bouton rig-tcw__bouton"
                        disabled={pied.attenteRefusee}
                        onClick={() => geste('OuvrirBande', 'MettreEnAttente')}>Mettre en attente…</button>
              )}
              <button className="rig-bouton rig-bouton--fort rig-tcw__valider" disabled={pied.blocage !== null}
                      {...(pied.blocage !== null ? { title: pied.blocage } : {})} onClick={() => geste('Decider', 'Valider')}>{p.guichet ? p.guichet.valider : <>Valider</>}<b className="rig-tcw__valider-compte">{pied.avancement}</b></button>
            </div>
            <Suivant suivante={suivante} geste={geste} />
          </div>
          {pied.blocage !== null && <div className="rig-tcw__blocage">{pied.sortie ?? pied.blocage}</div>}
        </footer>
      )}
      {p.guichet?.choix && <ChoixClient c={p.guichet.choix} geste={geste} />}
    </section>
  )
}

// ------------------------------------------------------------ tuiles de statut

const motifTuile: Readonly<Record<string, Motif>> = {
  ATraiter: 'web', EnAttente: 'attente', Validee: 'validee', Manuelles: 'manuelles',
}

/** Le libelle court d'une pastille, celui de la maquette 6 ; le libelle du pont reste dans l'infobulle. */
const LibelleBandeau: Record<string, string> = { Manuelles: 'Manuelles' }

/** Combien de temps l'ancien nombre d'une pastille reste monte apres un changement, en ms : la lueur de la pastille qui gagne une
 *  commande (rig-accueil.css, rig-tcw-luire, .9s) ; le roulement lui-meme (rig-tcw-sortir-haut, rig-tcw-entrer-bas) dure .45s. */
export const DureeRoulement = 900

// fix-ok: cause mesuree -- le total seul ne distingue pas un filtre d'un deplacement : passer de « État d'endettement » (2/1/2/0) a
// « Non-opposition » (3/0/1/1), meme total de 5, allumait « À traiter » (test « un filtre qui GARDE le total », rouge avant correction) ;
// le resume des criteres ecrit la periode en jour/mois : la meme periode un an plus tot allumait « Validée » (test « un an plus tot »).
/** Vrai quand le dernier changement des nombres des pastilles est un DEPLACEMENT : des commandes ont change de tableau (une decision,
 *  une passe de l'automate), a total egal et sous les memes criteres APPLIQUES que la vue d'avant ; faux apres un filtre, et avant tout
 *  changement. Les criteres appliques sont ceux que le pont a joues (criteresAppliques, TraitementCommandes.Cle : tous, dates a
 *  l'annee), pas ceux en cours de saisie dans « Filtres ». Tenu jusqu'au changement suivant des nombres, sans delai : une decision
 *  prise pendant que les nombres d'un filtre roulent encore est bien un deplacement. Pose PENDANT le rendu, comme la bascule
 *  (useBascule) : les pastilles le lisent dans le rendu meme ou leur nombre change. */
function useDeplacement(vue: VueCommandesWeb | null): boolean {
  const nombres = vue?.tuiles.map((t) => t.nombre).join(' ') ?? null
  const total = vue?.tuiles.reduce((somme, t) => somme + t.nombre, 0) ?? null
  const criteres = vue?.criteresAppliques ?? null
  const [vu, poserVu] = useState({ nombres, total, criteres, deplacement: false })
  if (nombres !== vu.nombres || criteres !== vu.criteres) {
    // Un changement de criteres seul (une autre tuile choisie) ne touche pas aux nombres : le dernier verdict tient.
    const deplacement = nombres === vu.nombres ? vu.deplacement
      : vu.total !== null && total === vu.total && criteres === vu.criteres
    poserVu({ nombres, total, criteres, deplacement })
  }
  return vu.deplacement
}

/** Le nombre d'avant quand celui d'une pastille vient de changer, le temps qu'il roule, et si elle luit ; null sinon. Elle luit quand
 *  elle a GAGNE une commande dans un deplacement, lu au moment du changement : un filtre qui suit n'allume pas un nombre monte avant
 *  lui. Il change PENDANT le rendu, comme la bascule (useBascule) : l'ancien et le nouveau nombre arrivent dans la meme image. */
function useRoulement(nombre: number, deplacement: boolean): { avant: number; luit: boolean } | null {
  const [vu, poserVu] = useState(nombre)
  const [roule, poserRoule] = useState<{ avant: number; luit: boolean } | null>(null)
  if (nombre !== vu) {
    poserVu(nombre)
    poserRoule({ avant: vu, luit: deplacement && nombre > vu })
  }
  useEffect(() => {
    if (roule === null) return
    const fin = window.setTimeout(() => poserRoule(null), DureeRoulement)
    return () => window.clearTimeout(fin)
  }, [roule])
  return roule
}

/** Une pastille du bandeau (maquette 6) : le nombre sur le degrade de son tableau, puis son libelle ; un clic montre son tableau. Quand
 *  le nombre change, l'ancien monte et sort, le nouveau entre par le bas ; quand une commande PASSE d'un tableau a l'autre (une
 *  decision, une passe de l'automate : memes criteres, meme total, <c>deplacement</c>), celle qui la gagne luit -- un filtre
 *  fait rouler les nombres sans rien allumer. Le detail du pont (« dont 28 par l'automate ») est dans l'infobulle ; le nom accessible
 *  dit le libelle entier, puis le nombre et le detail. */
function Tuile({ t, deplacement, geste }: { t: TuileCw; deplacement: boolean; geste: Geste }) {
  const roule = useRoulement(t.nombre, deplacement)
  return (
    <button type="button" aria-pressed={t.actif ? 'true' : 'false'} title={t.detail === '' ? t.libelle : `${t.libelle} : ${t.detail}`}
            aria-label={`${t.libelle} : ${t.nombre}${t.detail === '' ? '' : ` (${t.detail})`}`}
            className={['rig-tcw__tuile', `rig-tcw__tuile--${t.etat}`,
                        roule !== null && 'rig-tcw__tuile--roule', roule?.luit && 'rig-tcw__tuile--hausse']
                         .filter(Boolean).join(' ')}
            onClick={() => geste('ChoisirOnglet', t.etat)}>
      <Illustration motif={motifTuile[t.etat] ?? 'web'} />
      <b className="rig-tcw__tuile-nombre">
        {roule !== null && <span key={`avant-${roule.avant}`} className="rig-tcw__tuile-avant" aria-hidden="true">{roule.avant}</span>}
        <span key={`nombre-${t.nombre}`} className="rig-tcw__tuile-valeur">{t.nombre}</span>
      </b>
      <span className="rig-tcw__tuile-libelle">{LibelleBandeau[t.etat] ?? t.libelle}</span>
    </button>
  )
}

/** Duree de la BASCULE liste <-> colonne, en ms : le « fondu sur place » choisi au
 *  /draft du 19/11/2026 (conv-2021). L'ecran la pose dans --tcw-duree, que lit
 *  toute l'animation (rig-accueil.css), et garde ce temps-la le panneau ferme. */
export const DureeBascule = 450

/** L'evenement de la page apres une ecriture de Jarvitel (Pont/PorteJarvitel.cs, EvenementEcriture) ; sa valeur : le nom de l'outil. */
export const EvenementEcritureJarvitel = 'jarvitel-ecriture'

/** Tous les combien l'ecran relit la passe de l'automate qu'il suit, en ms (« SuivreAutomate ») : la passe tourne sur le serveur, la
 *  route qui la lance a repondu aussitot. */
export const SuiviAutomate = 2000

/** La bascule en cours quand une commande s'ouvre ou se ferme, et le panneau qui
 *  sort. Les deux changent PENDANT le rendu (« garder l'etat du rendu precedent »,
 *  doc React) : la classe de bascule et le panneau sortant arrivent dans la meme
 *  image que le changement de mise en page. Poses apres coup, dans un effet, la
 *  transition n'aurait pas de depart et le panneau, demonte puis remonte,
 *  repartirait en haut de son defilement. */
function useBascule(panneau: PanneauCw | null) {
  const [ouvert, poserOuvert] = useState(false)
  const [bascule, poserBascule] = useState<'ouverture' | 'fermeture' | null>(null)
  const [sortant, poserSortant] = useState<PanneauCw | null>(null)
  // Le dernier panneau MONTRE (rendu valide) : c'est lui qui ressort a la fermeture.
  const dernier = useRef<PanneauCw | null>(null)
  if ((panneau !== null) !== ouvert) {
    poserOuvert(panneau !== null)
    poserBascule(panneau !== null ? 'ouverture' : 'fermeture')
    poserSortant(panneau !== null ? null : dernier.current)
  }
  useEffect(() => { if (panneau) dernier.current = panneau }, [panneau])
  useEffect(() => {
    if (bascule === null) return
    const fin = window.setTimeout(() => { poserBascule(null); poserSortant(null) }, DureeBascule)
    return () => window.clearTimeout(fin)
  }, [bascule])
  return { bascule: bascule !== null, sortant }
}

export interface ProprietesEcranCommandesWeb {
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) ; absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

export function EcranCommandesWeb({ dossier = null }: ProprietesEcranCommandesWeb) {
  const [vue, geste, reprise] = useSession(pont)
  const { bascule, sortant } = useBascule(vue?.panneau ?? null)
  const deplacement = useDeplacement(vue)
  // Largeur de la liste choisie a la poignee (px), null = celle d'origine (26 %).
  // Reglage d'affichage : il tient tant que l'ecran est ouvert, d'une commande a
  // l'autre, sans passer par la session.
  const liste = useRef<HTMLElement>(null)
  const [largeurListe, poserLargeurListe] = useState<number | null>(null)
  // La liste REPLIEE en un rail a gauche de la commande ouverte (demande du 17/12/2026) : meme sorte de reglage que sa largeur.
  const [listeRepliee, poserListeRepliee] = useState(false)

  // Ouvert depuis une affaire : des que la session repond, ses commandes sont
  // cherchees par son SIREN (critere « SIREN » puis « Rechercher », les gestes de
  // l'agent). Une seule fois : ensuite, les criteres sont les siens. Sans SIREN
  // (affaire de test), la liste reste celle de l'accueil. Rouvert avec une
  // commande preparee, chercher la refermerait : ses criteres reviennent.
  const preRempli = useRef(false)
  const ouverte = vue !== null
  useEffect(() => {
    if (!ouverte || dossier === null || dossier.siren.length === 0 || preRempli.current || reprise) return
    preRempli.current = true
    geste('Texte', { champ: 'SirenCherche', valeur: dossier.siren })
    geste('Rechercher')
  }, [ouverte, dossier, geste, reprise])

  // La passe de l'automate lancee tourne sur le serveur : tant qu'elle est en cours, l'ecran relit son etat ; a sa fin, le pont relit
  // tuiles, statistiques et tableau, et la vue ne la dit plus en cours.
  const automateEnCours = vue?.automateEnCours ?? false
  useEffect(() => {
    if (!automateEnCours) return
    const minuterie = window.setInterval(() => geste('SuivreAutomate'), SuiviAutomate)
    return () => window.clearInterval(minuterie)
  }, [automateEnCours, geste])

  // Une ecriture de Jarvitel, confirmee par l'agent et faite (lot 8 du plan « Jarvitel agit dans RIG ») : la fenetre le dit a sa page
  // (« jarvitel-ecriture », MainWindow.xaml.cs), et l'ecran se relit par sa session, onglet, filtres et commande ouverte gardes
  // (« Relire », EcranCommandesWebBase.cs). Sans cela, l'agent voyait encore « à traiter » des commandes deja validees.
  useEffect(() => ecouter(EvenementEcritureJarvitel, () => geste('Relire')), [geste])

  // Le texte de la barre : la frappe est tenue ici, la session la rejoint (comme Saisie, session.tsx, reecrite quand la session change).
  const [rapide, poserRapide] = useState('')
  const rapideTenu = vue?.rapide ?? ''
  useLayoutEffect(() => { poserRapide(rapideTenu) }, [rapideTenu])

  // Avant la premiere reponse du pont : le cadre seul, sans aucune valeur fausse.
  if (!vue) return <div className="rig-tcw"></div>

  const r = vue.recherche
  const texte = (champ: string) => (valeur: string) => geste('Texte', { champ, valeur })
  const rechercher = () => geste('Rechercher')
  const surToucheRecherche = (e: KeyboardEvent) => {
    // Entree, F5 ou F7 dans un critere lance la recherche (plan/clavier.ts : les touches de l'ancien RIG).
    if (toucheDeRecherche(e)) rechercher()
  }

  // Les criteres de la barre : la famille choisie sous les tuiles, et ceux de la recherche detaillee. Ils s'y retirent d'un clic ; une
  // famille s'y pose aussi en l'ecrivant. La periode, jamais vide, reste dans « Filtres », qui dit quand la recherche est affinee.
  const vider = (cle: string, nom: string, valeur: string, champ: string): Jeton[] => (valeur.trim() === '' ? []
    : [{ cle, libelle: `${nom} : ${valeur.trim()}`, retirer: () => { geste('Texte', { champ, valeur: '' }); rechercher() } }])
  const jetons: Jeton[] = [
    ...(r.famille === '' ? [] : [{
      cle: 'type', libelle: `Type : ${r.familles.find((f) => f.valeur === r.famille)?.libelle ?? r.famille}`,
      retirer: () => { geste('Famille', ''); rechercher() },
    }]),
    ...vider('siren', 'SIREN', r.siren, 'SirenCherche'),
    ...vider('reference', 'N° commande', r.reference, 'ReferenceCherchee'),
    ...(r.enAttenteEnvoi ? [{ cle: 'envoi', libelle: "Validées en attente d'envoi", retirer: () => geste('Basculer', 'EnAttenteEnvoi') }] : []),
    ...vue.etiquettes.filter((e) => e.active && e.famille !== '')
      .map((e) => ({ cle: `famille-${e.famille}`, libelle: e.libelle, retirer: () => geste('ChoisirFamille', '') })),
  ]
  const offerts: Offert[] = vue.etiquettes.filter((e) => !e.active && e.famille !== '')
    .map((e) => ({ cle: `famille-${e.famille}`, libelle: e.libelle, poser: () => geste('ChoisirFamille', e.famille) }))

  const suivante = commandeSuivante(vue.lignes)
  const tuileActive = vue.tuiles.find((t) => t.actif) ?? null
  // Le rail n'existe qu'a cote d'une commande ouverte : sans elle, la liste EST l'ecran.
  const enRail = listeRepliee && vue.panneau !== null

  // Les filtres, dans la barre sous le champ (conv-2714) ; la periode n'est jamais vide.
  const filtres = (
    <section className="rig-tcw__recherche" onKeyDown={surToucheRecherche}>
      <div className="rig-tcw__criteres">
        <label className="rig-saisie-champ rig-tcw__champ">
          <span className="rig-saisie-champ__libelle">Type</span>
          <select className="rig-saisie-champ__saisie" value={r.famille} onChange={(e) => geste('Famille', e.currentTarget.value)}>
            <option value="">Toutes</option>
            {r.familles.map((f) => <option key={f.valeur} value={f.valeur}>{f.libelle}</option>)}
          </select>
        </label>

        <div className="rig-saisie-champ rig-tcw__champ">
          <span className="rig-saisie-champ__libelle">Période du</span>
          <div className="rig-tcw__periode">
            <Saisie type="date" className="rig-saisie-champ__saisie" aria-label="Période du" quand="change"
                    valeur={r.du} changer={(v) => geste('Du', v)} />
            <span className="rig-tcw__discret">au</span>
            <Saisie type="date" className="rig-saisie-champ__saisie" aria-label="au" quand="change"
                    valeur={r.au} changer={(v) => geste('Au', v)} />
          </div>
        </div>

        <label className="rig-saisie-champ rig-tcw__champ rig-tcw__champ--court">
          <span className="rig-saisie-champ__libelle">SIREN</span>
          <Saisie className="rig-saisie-champ__saisie" placeholder="123456789" valeur={r.siren} changer={texte('SirenCherche')} />
        </label>

        <label className="rig-saisie-champ rig-tcw__champ rig-tcw__champ--court">
          <span className="rig-saisie-champ__libelle">N° commande</span>
          <Saisie className="rig-saisie-champ__saisie" placeholder="IG-12345" valeur={r.reference} changer={texte('ReferenceCherchee')} />
        </label>

        <button className={`rig-bascule ${r.enAttenteEnvoi ? 'rig-bascule--actif' : ''} rig-tcw__bascule-recherche`}
                onClick={() => geste('Basculer', 'EnAttenteEnvoi')}>
          <span className="rig-bascule__temoin"></span><span>Validées en attente d'envoi</span>
        </button>

        <button className="rig-bouton rig-bouton--fort" onClick={rechercher}>Rechercher</button>
      </div>

      <div className="rig-tcw__date">
        <span className="rig-tcw__libelle-fiche">Date de travail</span>
        <b className="rig-tcw__date-valeur">{r.dateTravail}</b>
      </div>
    </section>
  )

  return (
    <>
    <StyleIllustrations />
    <div className="rig-tcw" data-saisie-tenue="">
      {/* La barre des listes : chaque frappe filtre tuiles et liste. « Filtres » ouvre la recherche detaillee (type, periode…).
          L'infobulle de la loupe de NéoRIG (Filtre_Saisie_Infobulle, PR 1951), au mot près : la syntaxe est lue par
          Metier/RechercheParElements.cs (Criteres) ; en base, le serveur la cherche dans toute la base (LectureCommandesWeb.cs).
          Elle est un PANNEAU, comme le bandeau, la liste, la commande et les familles : la portee .rig-panneau les peint de la matiere
          choisie dans les reglages de l'accueil (wwwroot/rig-panneaux.css). */}
      <BarreListe titre="Commandes web" classe="rig-panneau" jetons={jetons} offerts={offerts} dessous={vue.rechercheOuverte ? filtres : undefined}
                  montrerTout={vue.rechercheOuverte ? undefined : () => geste('Basculer', 'RechercheOuverte')}
                  filtre={{
                    valeur: rapide, changer: (texte) => { poserRapide(texte); geste('FiltrerRapide', texte) }, indication: 'Rechercher une commande, un SIREN, un n° IG-…',
                    infobulle: 'Tapez ce que vous avez : n° de commande ou de suivi, SIREN ou SIRET, dénomination ; un morceau suffit, en chiffres comme en lettres.\n'
                      + '"mots exacts" : ces mots entiers, dans cet ordre.\n' + "a + b : les deux exigés, dans n'importe quel ordre.",
                  }}>
        <button type="button" title={vue.resumeCriteres} aria-expanded={vue.rechercheOuverte} onClick={() => geste('Basculer', 'RechercheOuverte')}
                className={`rig-lm-outil rig-lm-criteres${vue.rechercheOuverte || vue.rechercheAffinee ? ' rig-lm-criteres--ouvert' : ''}`}>
          {Filtrer}
          Filtres
        </button>
      </BarreListe>

      {/* D'ou viennent les commandes (lot 20) : sous la barre, qui reste en haut. */}
      <ProvenanceEcran mode={vue.mode} message={vue.provenance} quoi="Commandes" classe="rig-panneau" />

      {/* Le BANDEAU (maquette 6) : une pastille par tableau, qui CHOISIT le tableau montre ; l'automate au bout. */}
      <div className="rig-tcw__bandeau rig-panneau">
        <div className="rig-tcw__tuiles" role="group" aria-label="Commandes par tableau">
          {vue.tuiles.map((t) => <Tuile key={t.etat} t={t} deplacement={deplacement} geste={geste} />)}
        </div>
        <span className="rig-tcw__espace"></span>
        <Automate enCours={automateEnCours} allume={vue.automateAllume ?? null} geste={geste} />
      </div>

      {vue.message && (
        <div className={`rig-tcw__message rig-tcw__message--${vue.message.severite}`} role="status">
          <span>{vue.message.texte}</span>
          <button className="rig-tcw__fermer" title="Fermer" aria-label="Fermer" onClick={() => geste('FermerMessage')}>×</button>
        </div>
      )}

      {/* Escalier : une commande ouverte se pose A COTE de la liste, qui se resserre
          en colonne (nom et marches faites) au lieu d'etre recouverte. La poignee
          entre les deux regle la largeur de la liste (--tcw-liste). L'ouverture et
          la fermeture sont une BASCULE animee (--bascule, --tcw-duree). */}
      <div className={['rig-tcw__scene', vue.panneau && 'rig-tcw__scene--ouverte', bascule && 'rig-tcw__scene--bascule',
                       listeRepliee && 'rig-tcw__scene--repliee']
                        .filter(Boolean).join(' ')}
           style={{ '--tcw-duree': `${DureeBascule}ms`,
                    ...(largeurListe === null ? {} : { '--tcw-liste': `${largeurListe}px` }) } as CSSProperties}>
        <section className="rig-tcw__liste rig-panneau" aria-label="Commandes" ref={liste}>
          {enRail ? (
            // Le rail de l'arbre du dossier (plan/Visionneuse.tsx) : tout entier bouton pour rouvrir, il garde le nombre de commandes.
            <button type="button" className="rig-suivi__rouvrir" title="Rouvrir la liste des commandes"
                    aria-label="Rouvrir la liste des commandes" onClick={() => poserListeRepliee(false)}>
              <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 6l6 6-6 6" /></svg>
              <span className="rig-suivi__rouvrir-libelle">Commandes</span>
              <b className="rig-suivi__nombre">{vue.lignes.length}</b>
            </button>
          ) : <>
          {vue.statistiques && vue.panneau === null && <Statistiques s={vue.statistiques} />}
          <div className="rig-tcw__liste-entete">
            {/* Le titre de la liste (maquette 6) : le tableau montre et son nombre, ceux de sa pastille. */}
            {tuileActive && (
              <span className="rig-tcw__liste-titre"><Illustration motif="portail" />{tuileActive.libelle}
                <b className="rig-tcw__liste-nombre">{tuileActive.nombre}</b></span>
            )}
            {/* Au-dela du plafond de la lecture, l'ecran le dit : combien sont montrees, sur combien, et que la recherche atteint les autres. */}
            <span className="rig-tcw__espace rig-tcw__discret" role={vue.plafond ? 'note' : undefined}>{vue.plafond}</span>
            {/* A cote d'une commande ouverte, la colonne est etroite : le « + » seul, son libelle dans l'infobulle. */}
            <button className="rig-bouton rig-tcw__bouton rig-tcw__nouvelle" title="Nouvelle commande saisie au guichet"
                    aria-label="Nouvelle commande saisie au guichet" onClick={() => geste('NouvelleCommande')}>
              +<span className="rig-tcw__nouvelle-libelle">&nbsp;&nbsp;Nouvelle commande saisie au guichet</span>
            </button>
            {vue.panneau && (
              <button type="button" className="rig-arbre__replier" title="Replier la liste des commandes"
                      aria-label="Replier la liste des commandes" onClick={() => poserListeRepliee(true)}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M15 6l-6 6 6 6" /></svg>
              </button>
            )}
          </div>

          {vue.lignes.length === 0 ? (
            <div className="rig-tcw__vide">Aucune commande ne correspond aux critères.</div>
          ) : (
            <Tableau tableau={vue.tableau} lignes={vue.lignes} compact={vue.panneau !== null} geste={geste} />
          )}
          </>}
        </section>

        {/* resteMin : a 420 px, les trois decisions du pied (Rejeter…, Mettre en
            attente…, Valider) tiennent encore sur une ligne ; le reste du panneau
            passe a la ligne (vu sur capture, bureau cache, 19/11/2026). */}
        {vue.panneau && !enRail && (
          <PoigneeColonne className="rig-tcw__poignee" libelle="Largeur de la liste des commandes"
                          colonne={liste} min={210} resteMin={420} changer={poserLargeurListe} />
        )}

        {/* key : chaque commande ouverte est un panneau NEUF, qui glisse a
            nouveau et repart en haut de son defilement. Une commande qui vient
            d'etre fermee garde le sien (meme key : rien ne se remonte) le temps
            de ressortir. */}
        {vue.panneau ? <Panneau key={vue.session + ':' + vue.panneau.id} session={vue.session} p={vue.panneau} suivante={suivante} geste={geste} />
          : sortant && <Panneau key={vue.session + ':' + sortant.id} session={vue.session} p={sortant} suivante={suivante} geste={geste} sortant />}
      </div>

      {/* Les familles, en pastilles rondes tout en bas (maquette 6) : elles filtrent le tableau. */}
      <Etiquettes etiquettes={vue.etiquettes} geste={geste} />

      {vue.coordonnees && <Coordonnees key={vue.session + ':' + vue.coordonnees.id} d={vue.coordonnees} geste={geste} />}
      {vue.panneau?.decision?.confirmation && <ConfirmationDecision p={vue.panneau} d={vue.panneau.decision} geste={geste} />}
    </div>
    </>
  )
}

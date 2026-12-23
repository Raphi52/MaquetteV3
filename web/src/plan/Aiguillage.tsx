// L'AIGUILLAGE des ecrans de procedure : le @switch (ProcOuverte.Code) de
// Components/Pages/Home.razor, porte au lot 2 du plan « finir le passage a
// React » (19/11/2026). C'est le SEUL fichier de l'application qui aiguille par
// code de procedure (tests/NomMetierCheck le tient) : chaque ecran est un
// composant React monte ICI, directement, avec les memes parametres que sa
// coquille .razor lui passait -- les ecrans s'appellent entre eux sans plus
// repasser par Blazor.
//
// Un ecran qui « ouvre un dossier » remonte le NUMERO : la page
// (SessionPlanTravail.OuvrirParNumero) retrouve l'affaire et ouvre la
// visionneuse ; les ecrans n'ont rien a savoir de la visionneuse. L'ecran des
// arrivees remonte, lui, le numero d'une DEMANDE (« ouvrirDemande », lot 48 du
// plan-78e3a1ea) : la page ouvre l'ecran Demandes sur elle (ecran.ouverture,
// Pont/PlanTravailVue.cs OuvrirDemande), monte a neuf a chaque ouverture.
//
// Dans l'autre sens, un ecran ouvert DEPUIS une affaire (barre d'actions de sa
// page, Pont/PlanTravailActions.cs) en recoit le contexte (ecran.dossier) et
// arrive pre-rempli sur elle (plan « Vue du dossier = coeur des actions »,
// lot 2) : critere de recherche rempli, liste filtree, ou affaire pre-choisie
// pour une creation. Il est monte avec la CLE de cette affaire : rouvert pour
// une autre (ou depuis l'accueil, sans contexte), il repart de ses valeurs de
// depart au lieu de garder les criteres de la precedente. Sans contexte, la
// propriete vaut null et l'ecran est celui d'avant.

import { EcranActes } from '../ecrans/EcranActes'
import { EcranAide } from '../ecrans/EcranAide'
import { EcranActeurs } from '../ecrans/EcranActeurs'
import { EcranActualites } from '../ecrans/EcranActualites'
import { EcranArchivage } from '../ecrans/EcranArchivage'
import { EcranArrivee } from '../ecrans/EcranArrivee'
import { EcranAudiences } from '../ecrans/EcranAudiences'
import { EcranBodacc } from '../ecrans/EcranBodacc'
import { EcranRecherche } from '../ecrans/EcranRecherche'
import { EcranHorsGreffe } from '../ecrans/EcranHorsGreffe'
import { EcranCloture } from '../ecrans/EcranCloture'
import { EcranCoffreFort } from '../ecrans/EcranCoffreFort'
import { EcranCommandesWeb } from '../ecrans/EcranCommandesWeb'
import { EcranConflits } from '../ecrans/EcranConflits'
import { EcranCorrespondances } from '../ecrans/EcranCorrespondances'
import { EcranConsultationJud } from '../ecrans/EcranConsultationJud'
import { EcranControleVidiged } from '../ecrans/EcranControleVidiged'
import { EcranDemandes } from '../ecrans/EcranDemandes'
import { EcranDepotsJud } from '../ecrans/EcranDepotsJud'
import { EcranDocDemat } from '../ecrans/EcranDocDemat'
import { EcranEncaissements } from '../ecrans/EcranEncaissements'
import { EcranFactures } from '../ecrans/EcranFactures'
import { EcranFicheClient } from '../ecrans/EcranFicheClient'
import { EcranGedJud } from '../ecrans/EcranGedJud'
import { EcranGestionAudiences } from '../ecrans/EcranGestionAudiences'
import { EcranMessagerie } from '../ecrans/EcranMessagerie'
import { EcranModelesCourriers } from '../ecrans/EcranModelesCourriers'
import { EcranNonMaquette } from '../ecrans/EcranNonMaquette'
import { EcranGenere } from '../ecrans/EcranGenere'
import { EcranOuvertureDossier } from '../ecrans/EcranOuvertureDossier'
import { EcranParametres } from '../ecrans/EcranParametres'
import { EcranRedaction } from '../ecrans/EcranRedaction'
import { EcranRequisitions } from '../ecrans/EcranRequisitions'
import { EcranTachesLot } from '../ecrans/EcranTachesLot'
import { EcranTeletransmission } from '../ecrans/EcranTeletransmission'
import { EcranInscriptionsMasse } from '../ecrans/EcranInscriptionsMasse'
import { EcranVerrous } from '../ecrans/EcranVerrous'
import { EcranVisibiliteRecherche } from '../ecrans/EcranVisibiliteRecherche'
import { EcranRecommandes } from '../ecrans/EcranRecommandes'
import { EcranDocumentsProduits } from '../ecrans/EcranDocumentsProduits'
import { EcranImpressions } from '../ecrans/EcranImpressions'
import { EcranEtiquettes } from '../ecrans/EcranEtiquettes'
import type { GestePlan, ProcVue } from './types'

/**
 * La cle de montage de l'ecran de cette procedure, celle de l'aiguillage ci-dessous : elle change avec l'affaire, le SIREN ou l'ouverture
 * que CET ecran suit, et reste vide pour les autres. src/plan/ecransGardes.ts y reconnait la saisie qu'un ecran rouvert doit retrouver.
 */
export function cleDeLEcran(proc: ProcVue): string {
  return Aiguillage({ proc, plan: () => undefined })?.key ?? ''
}

export interface ProprietesAiguillage {
  proc: ProcVue
  plan: GestePlan
}

export function Aiguillage({ proc, plan }: ProprietesAiguillage) {
  const ouvrirParNumero = (numero: string) => plan('ouvrirNumero', numero)
  const ouvrirDemande = (numero: string) => plan('ouvrirDemande', numero)
  const ecran = proc.ecran
  // L'affaire d'ou l'ecran a ete ouvert, et sa cle de montage (voir l'en-tete). Un ecran qui ne designe pas un dossier, ouvert depuis
  // « Toutes les actions », s'ouvre entier : il n'en garde que la puce de retour (Procedure.tsx).
  const dossier = ecran.dossier?.vise === false ? null : ecran.dossier
  const cle = dossier?.numero
  switch (proc.code) {
    case 'PROC_ACTES_NUM':
      return <EcranActes ouvrirDossier={ouvrirParNumero} />

    case 'PROC_ARRIVEE':
      return <EcranArrivee ouvrirDemande={ouvrirDemande} />

    case 'OUVERTURE_DOSSIER':
      // La cle change avec le SIREN : l'ecran est RECONSTRUIT (le @key du .razor).
      return <EcranOuvertureDossier key={ecran.cleOuverture} sirenDemande={ecran.sirenDemande} />

    case 'PROC_DEMANDE':
      // Ouvert sur une demande (une arrivee, la palette) : monte a neuf a chaque ouverture, sur elle.
      return <EcranDemandes key={ecran.ouverture ? `demande#${ecran.ouverture.numero}` : cle} valides={ecran.valides} ouvrir={ouvrirParNumero}
                            dossier={dossier} demande={ecran.ouverture?.id ?? null} />

    case 'PROC_REQUI':
      return <EcranRequisitions key={cle} dossier={dossier} />

    case 'PROC_COMMANDES_WEB':
      // Ecran NEUF de NeoRIG (« Traitement des commandes ») : la V2 traitait
      // les commandes web depuis PROC_REQUI.
      return <EcranCommandesWeb key={cle} dossier={dossier} />

    case 'PROC_CLOT':
      return <EcranCloture key={cle} ouvrirDossier={ouvrirParNumero} dossier={dossier} />

    case 'PROC_ARCHIRAD':
      // Sans l'affaire : la v2 (OPE_ARCHRSEL) choisit les dossiers par PLAGE de dates de
      // radiation, aucun critere ne vise un dossier -- rien a pre-remplir sans l'inventer.
      return <EcranArchivage ouvrirDossier={ouvrirParNumero} />

    case 'BODACC':
      return <EcranBodacc key={cle} ouvrirDossier={ouvrirParNumero} dossier={dossier} />

    case 'RECHERCHE':
      // La palette Ctrl K etalee en page, avec la liseuse des pieces (« Ouvrir en page »).
      return <EcranRecherche vue={ecran.recherche} plan={plan} />

    case 'HORS_GREFFE':
      // Une ligne « Hors du greffe » de la recherche, cliquee : la societe et les fichiers hors du greffe (non branches).
      return <EcranHorsGreffe vue={ecran.horsGreffe ?? null} plan={plan} />

    case 'PROC_DEPOTJUD':
      return <EcranDepotsJud key={cle} ouvrirDossier={ouvrirParNumero} dossier={dossier} />

    case 'PROC_ACTEUR_JUD':
      return <EcranActeurs />

    case 'PROC_CJUD':
      return <EcranConsultationJud key={cle} ouvrirDossier={ouvrirParNumero} dossier={dossier} />

    case 'PROC_AUDIENCE':
      // Sans l'affaire : l'ecran cree une AUDIENCE (date, chambre, types admis), pas une
      // ligne d'affaire ; ses audiences programmees ne portent aucun numero d'affaire.
      return <EcranAudiences />

    case 'PROC_GESTAUDS':
      return <EcranGestionAudiences />

    case 'PROC_GEDJUD':
      return <EcranGedJud key={cle} ouvrirDossier={ouvrirParNumero} dossier={dossier} />

    case 'PROC_REDA':
      // Sans l'affaire : l'ecran n'a ni critere ni liste a son numero (decisions « sur
      // delibere » du jeu de l'ecran) ; rien a pre-remplir sans l'inventer.
      return <EcranRedaction />

    case 'PROC_DOC_DEMAT':
      return <EcranDocDemat ouvrirDossier={ouvrirParNumero} />

    case 'PROC_CONTROLE_VIDIGED':
      return <EcranControleVidiged />

    case 'PROC_COFFRE_FORT':
      return <EcranCoffreFort />

    case 'PROC_FACTURE':
      return <EcranFactures key={cle} dossier={dossier} />

    case 'PROC_ENCAISS':
      return <EcranEncaissements key={cle} dossier={dossier} />

    case 'PROC_FCLIENT':
      return <EcranFicheClient />

    case 'PROC_ACTUALITES':
      return <EcranActualites />

    case 'PROC_TOUCHES':
      // Ecran NEUF de la V3 (« a maquetter », SOC-027) : la fiche « ancienne touche, nouvelle touche » ; chaque ligne
      // ouvre l'ecran de la V3 ou essayer la touche.
      return <EcranCorrespondances ouvrir={(code) => plan('ouvrirCode', code)} />

    case 'PROC_PREMIERS_PAS':
      // Ecran NEUF de la V3 (« a maquetter », SOC-026 CA06) : l'aide de la premiere ouverture -- les gestes principaux et
      // l'acces a la fiche des touches ; ouverte d'elle-meme une fois (Application.tsx), puis depuis le menu.
      return <EcranAide ouvrir={(code) => plan('ouvrirCode', code)} />

    case 'PROC_FICHES_CONFLIT':
      // Ecran NEUF de la V3 (« a maquetter », REC-004 T03) : les fiches partagees modifiees dans l'ancien RIG et dans la V3
      // entre deux passages de la recopie ; chaque fiche ouvre son affaire ou l'ecran de sa fiche (sans RIGV3_SERVEUR : demonstration).
      return <EcranConflits ouvrirDossier={ouvrirParNumero} ouvrir={(code) => plan('ouvrirCode', code)} />

    case 'PROC_GESTEMAIL':
      return <EcranMessagerie />

    case 'PROC_MODELES_COURRIERS':
      // Ecran NEUF de la V3 (21/12/2026, conv-3050 ; modeles du greffe et courriers crees, conv-3072) : l'editeur des courriers sans Word ; chaque
      // version est enregistree dans la base de la V3 (edi.VersionModele, edi.ModeleCourrier).
      return <EcranModelesCourriers />

    case 'PROC_PARAMETRES':
      // Ecran NEUF de la V3 (demande du 09/12/2026) : le scanner de l'agent, ceux qui ne marcheront pas en rouge avec la raison ;
      // ouvert par la recherche (Ctrl K) et par le reglage de l'entete de l'accueil.
      return <EcranParametres />

    case 'PROC_VISIBILITE_RECHERCHE':
      // Ecran NEUF de la V3 (pilote de la recherche nationale, plan-d1422f81 lot 4) : qui voit quoi dans la recherche « Dans tous les
      // greffes », une ligne par greffe qui cherche, une colonne par greffe vu ; ouvert par la recherche (Ctrl K).
      return <EcranVisibiliteRecherche />

    case 'PROC_RECOMMANDES':
      // Ecran NEUF de la V3 (« a maquetter », TRA-009 a TRA-012, plan-78e3a1ea lot 8) : saisir une lettre recommandee et produire son imprime,
      // le bordereau a remettre a La Poste, le retour d'un pli et le traitement d'un courrier revenu NPAI (Pont/EcranRecommandes.cs).
      return <EcranRecommandes />

    case 'PROC_DOCUMENTS_PRODUITS':
      // Ecran NEUF de la V3 (« a maquetter », SED-003 et SED-013, plan-78e3a1ea lot 12) : la « File des éditions » de RIG v2 reprise pour les
      // documents produits -- suivre, rééditer, supprimer, restaurer -- et la visionneuse qui en fait pivoter les pages (Pont/EcranDocumentsProduits.cs).
      return <EcranDocumentsProduits />

    case 'PROC_IMPRESSIONS':
      // Ecran NEUF de la V3 (« a maquetter », SED-004 a SED-007, plan-78e3a1ea lot 13) : accumuler dans une file et l'imprimer en une fois, les
      // lots et leur relance, les imprimantes du greffe, les impressions retenues a liberer (Pont/EcranImpressions.cs).
      return <EcranImpressions />

    case 'PROC_RETIQ1':
      // Ecran NEUF de la V3 (TRA-014, plan-78e3a1ea lot 37) : RETIQ1 de RIG v2, les etiquettes des declarations inscrites au RCS un jour,
      // planche PDF du serveur ouverte dans la visionneuse (Pont/EcranEtiquettes.cs).
      return <EcranEtiquettes />

    case 'PROC_TACHES_LOT':
      // Traitement EN LOT : la meme recette sur plusieurs affaires. La session
      // est ouverte par le C# avec l'etat vivant de l'accueil (Pont/PlanTravailVue.cs).
      return ecran.lot
        ? <EcranTachesLot key={ecran.lot.session} session={ecran.lot.session} version={ecran.lot.version} />
        : null

    case 'PROC_INS_M':
      // Les lots d'inscriptions recus (INS_M, lot 11 du plan-9ec7f16d) : la file commune, et un lot ouvert controle ligne par ligne.
      return ecran.descripteur ? <EcranInscriptionsMasse key={proc.code} descripteur={ecran.descripteur} /> : <EcranNonMaquette code={proc.code} libelle={proc.libelle} motif={ecran.motif} />

    case 'PROC_VERROUS':
      return <EcranVerrous key={cle} ouvrirDossier={ouvrirParNumero} dossier={dossier} />

    case 'PROC_TELETRANS':
      return <EcranTeletransmission key={cle} ouvrirDossier={ouvrirParNumero} dossier={dossier} />

    default:
      // Un ecran GENERIQUE (Pont/EcransGeneres/) : sa procedure porte son descripteur, que
      // EcranGenere met en page. Sans descripteur, l'ecran est « a venir ». Ouvert par le geste d'un autre ecran (ecran.ouverture,
      // « Envoyer au VGED »), il est monte a neuf sur sa fiche (cle : le numero de l'ouverture) ; ses gestes ouvrent un autre ecran sur une
      // fiche par « ouvrirEcran » (lot 19 du plan-0b5d53ce). Ouvert par une entree du menu a groupe (ecran.groupe, « Ordonnances du
      // juge-commissaire »), sa liste s'ouvre filtree sur ce groupe ; un autre groupe le remonte a neuf (plan-2e5c5f29, lot 1). Ouvert depuis
      // un dossier, il s'ouvre sur lui (formes/commun.tsx, DossierDeLEcran), et un autre dossier le remonte a neuf (conv-3132).
      if (ecran.descripteur)
        return <EcranGenere key={`${ecran.ouverture ? `${proc.code}#${ecran.ouverture.numero}` : proc.code}${ecran.groupe ? `@${ecran.groupe.numero}` : ''}${cle ? `=${cle}` : ''}`}
                            descripteur={ecran.descripteur}
                            ouverture={ecran.ouverture ?? null}
                            groupe={ecran.groupe?.groupe ?? null} dossier={dossier}
                            ouvrir={(o) => plan('ouvrirEcran', o)} ouvrirDossier={ouvrirParNumero} />
      return <EcranNonMaquette code={proc.code} libelle={proc.libelle} motif={ecran.motif} />
  }
}

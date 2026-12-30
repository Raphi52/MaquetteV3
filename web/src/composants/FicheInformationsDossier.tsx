// « Informations du dossier » (Dossier RCS) : la vue du milieu en formulaire.
// Les sections et les champs viennent de Metier/InformationsDossier.cs, liste
// generee a partir des processus RIG v2 REPRIAC, REPRIPP, REPRIPP2, REPRIPM2,
// XACORRI et XBCORRI. Un bloc par table v2, repliable ; un filtre retrouve un
// champ parmi les centaines de la liste. Le meme formulaire sert
// « Informations des Formalites » (XACTION, Metier/InformationsFormalite.cs).
//
// Porte en React (lot 6 de la migration, 19/11/2026) depuis
// Components/FicheInformationsDossier.razor : meme balisage, memes classes CSS.
// Etat et regles (etapes nommees, vues de remplissage, saisie guidee, verrou
// KBIS, mode tache) vivent dans la session de
// Pont/FicheInformationsDossier.cs, que la COQUILLE ouvre avec l'etat vivant de
// l'accueil : React recoit son identifiant (session) et « version », qui change
// quand un rendu de l'accueil change ce que la fiche affiche. Chaque geste part
// a la session ; les rappels qu'il leve (champModifie, toutAffiche) reviennent
// dans la vue et sont remontes a la coquille.
//
// Un dossier DU GREFFE (17/12/2026, plan-000b8029) s'y lit aussi : les valeurs viennent de sa
// base (Pont/DossierDuGreffeInformations.cs), et un bloc montre TOUTES ses lignes, chacune
// nommee -- 33 dirigeants, 33 lignes a deplier (LignesDuBloc).

import { useCallback, useEffect, useLayoutEffect, useRef, useState, type CSSProperties, type MutableRefObject, type ReactNode } from 'react'
import { appeler } from '../pont'
import { Reprise } from '../plan/Reprise'
import { Saisie } from '../session'
import { blocsLarges, famillesDe } from './blocs'
import { Bloc, Mosaique } from './Mosaique'
import { Intitule } from './Vignette'

export interface TacheFicheVue { code: string, titre: string, tousChamps: boolean, caches: number }

export interface VerrouFicheVue {
  enAttente: boolean
  attente: number
  enEdition: boolean
  brouillon: number
  duGreffe?: boolean
  peutDemander?: boolean
  demande?: {
    id: number
    auteur: string
    destinataire: string
    peutDecider: boolean
    corrections: { cle: string, avant: string, apres: string }[]
  } | null
  message?: string
  erreur?: string
  /** Ce que l'agent lit d'une modification gardee : revenue, corrigee entre-temps, ou empechee. */
  reprise?: string | null
}

export interface PasFriseVue {
  index: number
  titre: string
  blocs: number
  remplis: number
  total: number
  /** complet, encours, partiel ou vide. */
  etat: string
  courant: boolean
  bloquants: number
  /** Largeur du filet de progression, en %. */
  jauge: number
}

export interface FriseFicheVue {
  page: number
  precedentInactif: boolean
  suivantInactif: boolean
  pas: PasFriseVue[]
}

export interface RemplissageVue {
  /** 0 renseignes, 1 a saisir, 2 tous. */
  choix: number
  remplis: number
  aSaisir: number
  total: number
  aucunChamp: boolean
  guide: boolean
  /** Faux sur un dossier du greffe en lecture seule : rien a saisir. */
  guidePossible: boolean
}

export interface GuideVue {
  vide: boolean
  rang: number
  total: number
  nbRequis: number
  requis: boolean
  partRequis: number
  avance: number
  etape: string
  section: string
  libelle: string
  cle: string
  valeur: string
  suivant: string
  /** Change chaque fois que le champ doit reprendre le focus. */
  focus: number
}

export interface ChampFicheVue {
  c: number
  libelle: string
  processus: string
  cle: string
  valeur: string
  titreColonne: string
  protege?: boolean
}

export interface SectionFicheVue {
  s: number
  titre: string
  table: string
  champs: ChampFicheVue[]
  /** Les lignes de la base que ce bloc montre, chacune nommee ; vide sur la demonstration. */
  lignes: LigneFicheVue[]
  /** Combien il en a pour ce dossier : un filtre peut n'en montrer qu'une partie. */
  nbLignes: number
}

/** Un dirigeant, un etablissement, une mention. */
export interface LigneFicheVue {
  /** Sa cle dans la base : deux lignes de meme nom restent deux lignes. */
  l: number
  /** Sa place dans le bloc, a partir de 1 ; un filtre ne la change pas. */
  rang: number
  nom: string
  champs: ChampFicheVue[]
}

export interface VueFiche {
  session: string
  domaine: string
  champs: number
  etapes: number
  blocs: number
  titre: string
  numero: string
  sources: string
  tache: TacheFicheVue | null
  verrou: VerrouFicheVue | null
  filtre: string
  frise: FriseFicheVue | null
  remplissage: RemplissageVue | null
  guide: GuideVue | null
  lectureSeule: boolean
  sections: SectionFicheVue[]
  /** Les rappels que le dernier geste leve ; vide hors geste. */
  rappels: string[]
  /** Les valeurs sont celles de la base du greffe, pas la demonstration. */
  duGreffe: boolean
  /** Les lignes lues, tous blocs confondus : un champ y compte une fois par ligne. */
  lignes: number
  /** Les blocs et les champs que la base de ce greffe n'a pas. */
  absents: string[]
}

export interface ProprietesFicheInformationsDossier {
  /** La session ouverte par la coquille (Pont/FicheInformationsDossier.cs). */
  session: string
  /** Change quand un rendu de l'accueil a change ce que la fiche affiche. */
  version: number
  fermer: () => void
  /** Un clic sur « Afficher tous les champs » : il se COMPTE. */
  toutAffiche: () => void
  /** Un champ vient d'etre ecrit : la vue qui porte la tache recompte. */
  champModifie: () => void
}

type Geste = (geste: string, valeur?: unknown) => void
/** Une frappe dans une case pas encore quittee : le C# la retient et la garde, sans redessiner la fiche. */
type Frappe = (cle: string, valeur: string) => void

function signaler(erreur: unknown): void {
  console.error('[pont] appel en echec', erreur)
}

/**
 * La vue de la session, relue a chaque changement de session ou de version.
 * Seule la reponse du DERNIER appel est affichee (meme regle que useSession) ;
 * les rappels d'un geste sont toujours remontes, meme si sa vue est depassee :
 * le champ, lui, a bien ete ecrit.
 */
function useVueFiche(session: string, version: number,
                     rappels: Record<string, () => void>): [VueFiche | null, Geste, boolean, boolean] {
  const [vue, setVue] = useState<VueFiche | null>(null)
  const dernier = useRef(0)
  const [envoi, setEnvoi] = useState(false)
  const transmissionEnCours = useRef<string | null>(null)
  const [erreur, setErreur] = useState(false)
  const courants = useRef(rappels)
  useEffect(() => { courants.current = rappels })
  useLayoutEffect(() => {
    setVue(null)
    setErreur(false)
    setEnvoi(false)
    transmissionEnCours.current = null
  }, [session])

  useEffect(() => {
    if (transmissionEnCours.current === session) return
    const numero = ++dernier.current
    appeler<VueFiche>('FicheInformationsDossier.Vue', session).then((v) => {
      if (numero === dernier.current) setVue(v)
    }, signaler)
  }, [session, version])

  const geste = useCallback<Geste>((nom, valeur) => {
    // Une réponse locale (filtre, étape...) ne doit pas masquer l’issue du dépôt ou de la décision.
    if (transmissionEnCours.current === session) return
    const transmission = ['envoyerDemande', 'validerDemande', 'refuserDemande'].includes(nom)
    if (transmission) {
      transmissionEnCours.current = session
      setEnvoi(true)
    }
    setErreur(false)
    const numero = ++dernier.current
    appeler<VueFiche>('FicheInformationsDossier.Agir', session, nom, valeur ?? null).then((v) => {
      for (const r of v.rappels) {
        const rappel = courants.current[r]
        if (!rappel) throw new Error(`Rappel inconnu de la fiche : « ${r} ».`)
        rappel()
      }
      if (numero === dernier.current) setVue(v)
    }).catch((e: unknown) => {
      if (numero === dernier.current) setErreur(true)
      signaler(e)
    }).finally(() => {
      if (transmission && transmissionEnCours.current === session) {
        transmissionEnCours.current = null
        setEnvoi(false)
      }
    })
  }, [session])

  return [vue, geste, envoi, erreur]
}

export function FicheInformationsDossier({ session, version, fermer, toutAffiche, champModifie }: ProprietesFicheInformationsDossier) {
  const [vue, geste, envoi, erreur] = useVueFiche(session, version, { toutAffiche, champModifie })
  // Le dernier focus rendu au champ guide (RendreFocus du .razor) : un compteur
  // de la session qui avance quand le champ doit reprendre la main.
  const focusRendu = useRef(0)
  // Un dossier du greffe a des etapes longues (33 dirigeants) : l'etape, la vue ou le filtre qui
  // change se lit depuis le haut, pas du milieu de la precedente.
  const corps = useRef<HTMLDivElement>(null)
  const lecture = vue?.duGreffe ? `${vue.frise?.page} ${vue.remplissage?.choix} ${vue.filtre}` : ''
  useLayoutEffect(() => { if (lecture !== '' && corps.current) corps.current.scrollTop = 0 }, [lecture])
  if (vue === null) return null
  const frapper: Frappe | undefined = vue.verrou?.enEdition && !envoi
    ? (cle, valeur) => { appeler<void>('FicheInformationsDossier.Frapper', session, cle, valeur).catch(signaler) } : undefined
  const classes = classesDesSections(vue.sections)

  return (
    <>
      <div className="rig-guide__entete">
        <div>
          <Intitule className="rig-kicker">{vue.domaine} &middot; {vue.champs} champs &middot; {vue.etapes} &eacute;tapes &middot; {vue.blocs} blocs{vue.duGreffe && ` · ${vue.lignes} lignes`}</Intitule>
          <Intitule balise="h3" className="rig-guide__titre">{vue.titre}</Intitule>
          {/* Une ligne, coupee en « … » dans une colonne etroite : le texte entier en infobulle. */}
          {vue.duGreffe
            ? <div className="rig-guide__source">{vue.numero} &middot; lu dans la base du greffe</div>
            : <div className="rig-guide__source" title={'source RIG v2 : ' + vue.sources}>{vue.numero} &middot; source RIG v2 : {vue.sources}</div>}
        </div>
        {/* Ni « Actions » ni « Historique » ici (04/12/2026) : le panneau de droite
            les porte deja (le Fil de l'affaire reprend les modifications). */}
        <div className="rig-fiche__outils">
          <button className="rig-guide__fermer" title="Fermer" onClick={() => fermer()}>&times;</button>
        </div>
      </div>

      <div className={vue.duGreffe ? 'rig-infos rig-infos--greffe' : 'rig-infos'} ref={corps}>
        {/* MODE TACHE : la recette declare les champs a modifier ; la fiche ne
            montre qu'eux. Le bouton rouvre les 523 champs SANS fermer la tache. */}
        {vue.tache !== null && (
          <div className="rig-tache__bandeau">
            <span className="rig-tache__code">{vue.tache.code}</span>
            <span className="rig-tache__titre">{vue.tache.titre}</span>
            <button className="rig-bouton rig-bouton--plat rig-tache__tout"
                    aria-pressed={vue.tache.tousChamps ? 'true' : undefined}
                    title="Afficher tous les champs de la fiche sans quitter la tâche"
                    onClick={() => geste('tousChamps')}>
              {vue.tache.tousChamps
                ? 'Revenir aux champs de la tâche'
                : 'Afficher tous les champs (' + vue.tache.caches + ' masqués)'}
            </button>
          </div>
        )}
        {/* VERROU KBIS (maquette du 18/09/2026, agent SANS droits) : la fiche
            s'ouvre en lecture seule ; « Demander une modification » ouvre les
            champs, « Envoyer la demande » part vers un responsable et le KBIS
            reste celui en vigueur, marque « Modification en attente ». */}
        {envoi && <div role="status">Transmission en cours…</div>}
        {erreur && <div role="alert">Geste non confirmé. Relisez la fiche avant de réessayer.</div>}
        {vue.verrou?.erreur && <div role="alert">{vue.verrou.erreur}</div>}
        <Reprise texte={vue.verrou?.reprise} repartir={() => geste('repartirAVide')} className="rig-reprise--dans" />
        {vue.verrou?.message && <div role="status">{vue.verrou.message}</div>}
        {vue.verrou?.demande && (
          <Bloc titre="Demande de modification" teinte="orange" sujet="Demande" classe="rig-infos__demande">
            <b>Demande n° {vue.verrou.demande.id}</b> · {vue.verrou.demande.auteur} → {vue.verrou.demande.destinataire}
            <ul>{vue.verrou.demande.corrections.map(({ cle, avant, apres }) =>
              <li key={cle} style={{ whiteSpace: 'pre-wrap' }}>
                <b>{cle}</b> · {avant || '(vide)'} → {apres || '(vide)'}
              </li>)}</ul>
            {vue.verrou.demande.peutDecider && <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 8 }}>
              <button className="rig-bouton rig-bouton--plat" disabled={envoi} onClick={() => geste('refuserDemande')}>Refuser</button>
              <button className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => geste('validerDemande')}>Valider la demande</button>
            </div>}
          </Bloc>
        )}
        {vue.verrou !== null && (
          <div className={`rig-verrou ${vue.verrou.enAttente ? 'rig-verrou--attente' : vue.verrou.enEdition ? 'rig-verrou--edition' : ''}`}>
            {vue.verrou.enAttente ? (
              <>
                <span className="rig-verrou__badge">Modification en attente</span>
                <span className="rig-verrou__texte">{vue.verrou.attente} champ(s) soumis à la validation d'un responsable &mdash; le KBIS affiché reste celui en vigueur.</span>
              </>
            ) : vue.verrou.enEdition ? (
              <>
                <span className="rig-verrou__texte">Modification en cours &mdash; {vue.verrou.brouillon} champ(s) modifié(s).</span>
                <button className="rig-bouton rig-bouton--plat" disabled={envoi} onClick={() => geste('annulerEdition')}>Annuler</button>
                <button className="rig-bouton rig-bouton--fort" disabled={envoi || vue.verrou.brouillon === 0}
                        onClick={() => geste('envoyerDemande')}>Envoyer la demande</button>
              </>
            ) : (
              <>
                <span className="rig-verrou__cadenas" aria-hidden="true">&#128274;</span>
                <span className="rig-verrou__texte">Lecture seule &mdash; {vue.duGreffe ? 'le KBIS reste inchangé jusqu’à validation.' : "vous n'avez pas les droits de modification du KBIS."}</span>
                {(!vue.duGreffe || vue.verrou.peutDemander) &&
                  <button className="rig-bouton rig-bouton--fort" onClick={() => geste('demanderModification')}>Demander une modification</button>}
              </>
            )}
          </div>
        )}
        {/* Le filtre, la recherche de Commandes web : une pilule, la loupe devant la saisie (19/12/2026). */}
        <label className="rig-infos__cherche">
          <svg className="rig-infos__loupe" viewBox="0 0 24 24" aria-hidden="true"><circle cx="11" cy="11" r="7"></circle><path d="m20 20-3.5-3.5"></path></svg>
          <Saisie className="rig-saisie-champ__saisie rig-infos__filtre" type="search"
                  placeholder={vue.duGreffe ? 'Filtrer un champ, un nom ou une valeur…' : 'Filtrer un champ (libellé ou colonne)…'}
                  title={vue.duGreffe ? 'Filtrer un champ, un nom ou une valeur' : 'Filtrer un champ (libellé ou colonne)'}
                  valeur={vue.filtre} changer={(texte) => geste('filtre', texte)} />
        </label>

        {vue.absents.length > 0 && (
          <div className="rig-infos__absents" role="status">La base de ce greffe n'a pas : {vue.absents.join(', ')}.</div>
        )}

        {/* FRISE A JAUGES, la meme que l'ecran de saisie d'une formalite
            (Home.razor, .rig-frise--h) : pastille OK / numero, libelle,
            avancement « remplis / total » et filet de progression. Une etape a
            la fois (EtapesInfoDossier) ; un filtre actif montre tout ce qui
            correspond. En mode tache, la frise n'est pas rendue. */}
        {/* LA TETE COLLEE : la frise puis les vues, un seul bloc colle en haut quand on defile. */}
        {(vue.frise !== null || vue.remplissage !== null) && (
          <div className="rig-infos__tete">
            {vue.frise !== null && <Frise frise={vue.frise} geste={geste} />}

            {/* Le VIDE est un choix, plus un mur : par defaut on ne montre que les
                champs RENSEIGNES (41 sur 523 dans un dossier courant). Chaque vue, une
                pastille du bandeau de Commandes web : son libelle, puis son nombre dans sa bulle. */}
            {vue.remplissage !== null && (
              <div className="rig-infos__vue" title={vue.duGreffe && vue.lignes > 0 ? 'Un champ compte une fois par ligne : pour 33 dirigeants, 33 fois.' : undefined}>
                <button className={`rig-infos__vue-choix ${vue.remplissage.choix === 0 ? 'rig-infos__vue-choix--actif' : ''}`}
                        onClick={() => geste('remplissage', 0)}>Renseignés <span className="rig-infos__vue-nombre">{vue.remplissage.remplis}</span></button>
                <button className={`rig-infos__vue-choix ${vue.remplissage.choix === 1 ? 'rig-infos__vue-choix--actif' : ''}`}
                        onClick={() => geste('remplissage', 1)}>À saisir <span className="rig-infos__vue-nombre">{vue.remplissage.aSaisir}</span></button>
                <button className={`rig-infos__vue-choix ${vue.remplissage.choix === 2 ? 'rig-infos__vue-choix--actif' : ''}`}
                        onClick={() => geste('remplissage', 2)}>Tous <span className="rig-infos__vue-nombre">{vue.remplissage.total}</span></button>
                {/* SAISIE GUIDEE : un champ a la fois, au clavier. Elle prend TOUS
                    les champs de l'etape (pas seulement ceux de la vue courante). */}
                {vue.remplissage.guidePossible && (
                  <button className={`rig-infos__vue-guide ${vue.remplissage.guide ? 'rig-infos__vue-guide--actif' : ''}`}
                          title="Saisir les champs de l'étape un par un, au clavier"
                          onClick={() => geste('guide')}>{vue.remplissage.guide ? 'Quitter la saisie guidée' : 'Saisie guidée'}</button>
                )}
              </div>
            )}
          </div>
        )}

        {/* VUE VIDE : la carte ne reste pas blanche sous « aucun champ » (un
            dossier sans aucun champ renseigne s'ouvrait ainsi) ; elle dit
            pourquoi et propose la vue qui en montre. */}
        {vue.guide === null && vue.remplissage?.aucunChamp && (
          <div className="rig-infos__vide">
            <b>{vue.remplissage.choix === 0 && vue.remplissage.remplis === 0
              ? 'Aucun champ renseigné pour ce dossier.'
              : 'Aucun champ dans cette vue.'}</b>
            {vue.remplissage.choix !== 1 && vue.remplissage.aSaisir > 0 && (
              <button className="rig-bouton rig-bouton--plat" onClick={() => geste('remplissage', 1)}>
                Voir les champs à saisir ({vue.remplissage.aSaisir})
              </button>
            )}
            {vue.remplissage.choix !== 0 && vue.remplissage.remplis > 0 && (
              <button className="rig-bouton rig-bouton--plat" onClick={() => geste('remplissage', 0)}>
                Voir les champs renseignés ({vue.remplissage.remplis})
              </button>
            )}
          </div>
        )}
        {vue.guide !== null ? (
          vue.guide.vide
            ? <div className="rig-guidee__vide">Cette étape n'a aucun champ à saisir.</div>
            : <Guidee guide={vue.guide} geste={geste} frapper={frapper} focusRendu={focusRendu} />
        ) : <Mosaique>{vue.sections.map((bloc, i) => bloc.lignes.length > 0 ? (
          <LignesDuBloc key={bloc.s} classe={classes[i]!} bloc={bloc} toutes={vue.filtre !== ''} lectureSeule={envoi || vue.lectureSeule} geste={geste} frapper={frapper} />
        ) : (
          <details key={bloc.s} className={classes[i]} open>
            <Intitule balise="summary" className="rig-bloc__tete rig-infos__titre">
              {bloc.titre}
              <span className="rig-infos__table">{vue.duGreffe ? (bloc.nbLignes === 0 ? 'aucune ligne dans ce dossier' : '') : bloc.table}</span>
              <span className="rig-infos__compte">{bloc.champs.length}</span>
            </Intitule>
            <div className="rig-champs rig-bloc__champs">
              {bloc.champs.map((c) => (
                <CaseChamp key={vue.duGreffe ? c.cle + String(vue.lectureSeule) : c.c} champ={c} frapper={frapper}>
                  {vue.duGreffe && estLongue(c.valeur) ? (
                    <SaisieLongue valeur={c.valeur} readOnly={envoi || vue.lectureSeule || !!c.protege} changer={(texte) => geste('saisir', { s: bloc.s, c: c.c, valeur: texte })} />
                  ) : (
                    <Saisie className="rig-saisie-champ__saisie" valeur={c.valeur} readOnly={envoi || vue.lectureSeule || !!c.protege}
                            quand="change" changer={(texte) => geste('saisir', { s: bloc.s, c: c.c, valeur: texte })} />
                  )}
                </CaseChamp>
              ))}
            </div>
          </details>
        ))}</Mosaique>}
      </div>
    </>
  )
}

/** Les classes de chaque section : un bloc a la teinte de sa famille, en pleine ligne quand il est grand ou qu'il porte une liste. Il se
 *  replie (<details>), ce que <Bloc/> ne fait pas : il en prend les classes. */
function classesDesSections(sections: readonly SectionFicheVue[]): string[] {
  const familles = famillesDe(sections.map((s) => s.titre))
  const larges = blocsLarges(sections.map((s) => ({ champs: s.champs.length, liste: s.lignes.length > 0 })))
  return sections.map((_, i) => `rig-infos__section rig-bloc rig-lm-t-${familles[i]!.teinte}${larges[i] ? ' rig-bloc--large' : ''}`)
}

/** Un champ : son libelle, sa case, et sa cle au survol. */
function CaseChamp({ champ: c, frapper, children }: { champ: ChampFicheVue, frapper: Frappe | undefined, children: ReactNode }) {
  return (
    <label className="rig-saisie-champ rig-saisie-champ--moitie" title={c.processus}
           onInput={(e) => { if (e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement) frapper?.(c.cle, e.target.value) }}>
      <span className="rig-saisie-champ__libelle">{c.libelle}</span>
      {children}
      {/* Sous le champ : la cle de trace. En infobulle, la COLONNE
          REELLE de la base -- « INSPP_PATRONYME » et non « PATRONYME ». */}
      <span className="rig-saisie-champ__colonne" title={c.titreColonne}>{c.cle}</span>
    </label>
  )
}

/** Une valeur de la base qui ne tient pas dans une case : une adresse, le texte d'une mention. Elle se lit en entier. */
const estLongue = (valeur: string) => valeur.length > 22 || valeur.includes('\n')

/** La case d'une valeur longue : elle grandit avec son texte (rig-infos__long) et part au meme moment qu'une case, en la quittant. */
function SaisieLongue({ valeur, readOnly, changer }: { valeur: string, readOnly: boolean, changer: (texte: string) => void }) {
  return (
    <textarea key={valeur} className="rig-saisie-champ__saisie rig-infos__long" rows={1} defaultValue={valeur} readOnly={readOnly}
              onBlur={(e) => { if (!readOnly && e.currentTarget.value !== valeur) changer(e.currentTarget.value) }} />
  )
}

/**
 * Un bloc d'un dossier du greffe : toutes ses lignes, chacune nommee. Seule, une ligne est ouverte ;
 * des deux, le bloc s'ouvre sur la liste de leurs NOMS, a deplier (33 dirigeants deplies ne se
 * parcourent pas). Un filtre les ouvre (toutes) : ce qu'il a trouve est dedans.
 */
function LignesDuBloc({ bloc, classe, toutes, lectureSeule, geste, frapper }: { bloc: SectionFicheVue, classe: string, toutes: boolean, lectureSeule: boolean, geste: Geste, frapper: Frappe | undefined }) {
  const [choix, setChoix] = useState<boolean | null>(null)
  const ouvertes = toutes || (choix ?? bloc.nbLignes === 1)
  const n = bloc.lignes.length
  return (
    <details className={classe} open>
      <Intitule balise="summary" className="rig-bloc__tete rig-infos__titre">
        {bloc.titre}
        <span className="rig-infos__compte">{n < bloc.nbLignes ? `${n} sur ${bloc.nbLignes} lignes` : n === 1 ? '1 ligne' : `${n} lignes`}</span>
        {n > 1 && !toutes && (
          <button type="button" className="rig-infos__deplier"
                  onClick={(e) => { e.preventDefault(); setChoix(!ouvertes) }}>{ouvertes ? 'Tout replier' : 'Tout déplier'}</button>
        )}
      </Intitule>
      {bloc.lignes.map((ligne) => (
        // La cle change avec « Tout deplier » et le filtre : chacun repose l'etat de toutes les lignes, un clic garde la sienne.
        <details key={`${ligne.l} ${ouvertes}`} className="rig-infos__ligne" open={ouvertes}>
          <summary className="rig-infos__ligne-nom">
            <span className="rig-infos__rang">{ligne.rang}</span>
            <span>{ligne.nom}</span>
            <span className="rig-infos__compte">{ligne.champs.length}</span>
          </summary>
          <div className="rig-champs rig-bloc__champs">
            {ligne.champs.map((c) => {
              const changer = (texte: string) => geste('saisir', { s: bloc.s, l: ligne.l, c: c.c, valeur: texte })
              return (
                <CaseChamp key={c.cle + String(lectureSeule) + c.c} champ={c} frapper={frapper}>
                  {estLongue(c.valeur)
                    ? <SaisieLongue valeur={c.valeur} readOnly={lectureSeule || !!c.protege} changer={changer} />
                    : <Saisie className="rig-saisie-champ__saisie" valeur={c.valeur} readOnly={lectureSeule || !!c.protege} quand="change" changer={changer} />}
                </CaseChamp>
              )
            })}
            {ligne.champs.length === 0 && <p className="rig-infos__rien">Rien n'est renseigné sur cette ligne.</p>}
          </div>
        </details>
      ))}
    </details>
  )
}

function Frise({ frise, geste }: { frise: FriseFicheVue, geste: Geste }) {
  // Colonne etroite : les etapes defilent entre les deux fleches, et l'etape ouverte revient au milieu. Sans cela, sur un
  // dossier du greffe (6 etapes, 418 px), « Mentions et observations » s'ouvrait hors de vue.
  const barre = useRef<HTMLOListElement>(null)
  const courante = frise.pas.findIndex((g) => g.courant)
  useLayoutEffect(() => {
    const pas = barre.current?.querySelectorAll<HTMLElement>('.rig-frise__pas')[courante]
    if (barre.current && pas) barre.current.scrollLeft = pas.offsetLeft - (barre.current.clientWidth - pas.offsetWidth) / 2
  }, [courante])
  return (
    <ol ref={barre} className="rig-frise rig-frise--h rig-infos__frise">
      <li className="rig-frise__fleche">
        <button className="rig-frise__fleche-bouton" title="Étape précédente"
                disabled={frise.precedentInactif}
                onClick={() => geste('page', frise.page - 1)}>&#8249;</button>
      </li>
      {frise.pas.map((g) => (
        <li key={g.index} className={`rig-frise__pas rig-frise__pas--${g.etat} ${g.courant ? 'rig-frise__pas--courant' : ''}`}>
          <button className="rig-frise__bouton"
                  title={g.titre + ' - ' + g.blocs + ' bloc(s), ' + g.total + ' champs'}
                  onClick={() => geste('etape', g.index)}>
            <span className="rig-frise__libelle">{g.titre}</span>
            {g.bloquants > 0
              ? <span className="rig-frise__requis-restants">{g.bloquants} requis</span>
              : <span className="rig-frise__compte">{g.remplis} / {g.total}</span>}
            <span className="rig-frise__jauge">
              <span className="rig-frise__jauge-part" style={{ width: g.jauge + '%' }}></span>
            </span>
          </button>
        </li>
      ))}
      <li className="rig-frise__fleche">
        <button className="rig-frise__fleche-bouton" title="Étape suivante"
                disabled={frise.suivantInactif}
                onClick={() => geste('page', frise.page + 1)}>&#8250;</button>
      </li>
    </ol>
  )
}

interface ProprietesGuidee {
  guide: GuideVue
  geste: Geste
  frapper: Frappe | undefined
  focusRendu: MutableRefObject<number>
}

/**
 * La SAISIE GUIDEE : un champ a la fois, au clavier. Entree passe au suivant,
 * Maj+Entree revient, Echap sort (regles dans la session : ClavierGuide).
 *
 * Le champ est recree a chaque champ guide (key = sa cle) : il montre la valeur
 * de CE champ. Dans le .razor, le meme <input> servait tous les champs et le
 * texte tape restait affiche dans le suivant sans y etre ecrit (vu le 19/11 sur
 * la capture « avant »). Le texte tape part avec le geste qui le valide.
 */
function Guidee({ guide, geste, frapper, focusRendu }: ProprietesGuidee) {
  const champ = useRef<HTMLInputElement>(null)
  const saisie = useRef('')

  // useLayoutEffect pour les deux (19/11/2026) : ils tournent pendant que
  // React ecrit le nouveau champ dans la page. Un useEffect peut etre repousse
  // a une tache suivante (rendu de plus de 5 ms, machine chargee) : le champ
  // etait alors a l'ecran sans focus, et une frappe tombee entre les deux etait
  // effacee par la remise a zero (meme cause que Saisie, session.tsx).

  // Un nouveau champ guide : rien n'y est encore tape.
  useLayoutEffect(() => { saisie.current = '' }, [guide.cle])

  // Le champ guide prend le focus : sans cela, il faudrait cliquer dans la case
  // apres chaque Entree -- la saisie au clavier perdrait tout son interet.
  useLayoutEffect(() => {
    if (guide.focus === focusRendu.current) return
    focusRendu.current = guide.focus
    champ.current?.focus()
  }, [guide.focus, guide.cle, focusRendu])

  const valider = () => {
    const texte = saisie.current
    saisie.current = ''
    geste('validerGuide', texte)
  }

  return (
    <div className="rig-guidee">
      {/* Le FOND de la jauge marque la portion obligatoire du parcours ; la part
          qui avance passe du rouge (on est dans les requis) a l'accent. La fiche ne
          donne que la longueur de cette portion : sa couleur, l'alerte du panneau,
          est dans la feuille (un rose ecrit ici ne suivait pas les panneaux sombres). */}
      <div className="rig-guidee__jauge"
           style={{ '--rig-guidee-requis': guide.partRequis + '%' } as CSSProperties}>
        <span className={`rig-guidee__jauge-part ${guide.requis ? 'rig-guidee__jauge-part--requis' : ''}`}
              style={{ width: guide.avance + '%' }}></span>
      </div>
      <Intitule className="rig-kicker">
        {guide.requis && (
          <>
            <span className="rig-guidee__requis">Requis {guide.rang} / {guide.nbRequis}</span>
            {' · '}
          </>
        )}
        {guide.etape}{' · '}{guide.section}{' · champ '}{guide.rang}{' / '}{guide.total}
      </Intitule>
      <Intitule balise="h2" className="rig-guidee__libelle">{guide.libelle}</Intitule>
      <input key={guide.cle} ref={champ}
             className={`rig-guidee__saisie ${guide.requis ? 'rig-guidee__saisie--requis' : ''}`}
             defaultValue={guide.valeur}
             onInput={(e) => {
               saisie.current = e.currentTarget.value
               frapper?.(guide.cle, saisie.current || guide.valeur)   // vide, la case ne change rien (ValiderGuide)
             }}
             onKeyDown={(e) => {
               // Seules Entree et Echap ont un effet (ClavierGuide) : les autres
               // touches ne font pas l'aller-retour.
               if (e.key !== 'Enter' && e.key !== 'Escape') return
               const texte = saisie.current
               if (e.key === 'Enter') saisie.current = ''
               geste('clavierGuide', { key: e.key, shiftKey: e.shiftKey, saisie: texte })
             }} />
      <div className="rig-guidee__aide">
        <span><b>Entrée</b> valider et suivant</span>
        <span><b>Maj+Entrée</b> revenir</span>
        <span><b>Échap</b> tout voir</span>
        <span className="rig-guidee__suivant">suivant : {guide.suivant}</span>
      </div>
      <div className="rig-guidee__pied">
        <button className="rig-bouton rig-bouton--plat" disabled={guide.rang === 1}
                onClick={() => geste('precedentGuide')}>&#8249; Précédent</button>
        <button className="rig-bouton rig-bouton--plat" disabled={guide.rang === guide.total}
                onClick={valider}>Suivant &#8250;</button>
        <span className="rig-guidee__colonne">{guide.cle}</span>
      </div>
    </div>
  )
}

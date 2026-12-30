// LA SAISIE GUIDEE de la visionneuse, en ACCORDEON (proposition 6 « En-tete en
// bas » du /draft du 19/11/2026, conv-2022). Chaque etape est une ligne
// (pastille, nom, defaut, compte) qui se deplie, plusieurs a la fois, dans une
// seule colonne qui defile a la verticale : toute la hauteur du haut va aux
// etapes. A sa gauche, la COLONNE DE NUMEROS (proposition 3 du /draft du
// 03/12/2026, conv-2344) : un numero par etape, celui de l'etape visible allume,
// un clic l'ouvre et l'amene en vue. Le PIED ne porte plus que les champs de
// l'etape Controle (etat du dossier, mention), « Valider le dossier », l'oeil et
// la croix ; le bilan (ce qui bloque) est passe sous la pastille des points a
// corriger de l'entete. Controle n'est pas une ligne de la liste (19/11/2026).
// Seules les etapes ouvertes portent leurs champs (le C# ne
// calcule pas les autres). Les etapes et leurs champs sont calques sur les
// tables reelles du dossier RCS de RIG v2 ; leurs regles (visibilite, refus,
// requis, controle final) sont dans Pont/PlanTravail.cs, la vue de chaque champ
// arrive calculee.
//
// INTERROMPRE (plan « Reconstruction de RIG — phase 3 », lot 2, TRA-021, 18/12/2026) : le pied porte le bouton « Interrompre » du
// moteur de RIG v2 (Processus.Interrompre, Processus.moteur.cs:1484-1492). Il envoie au serveur la demande saisie (etape Demande,
// DMND_NUM_DEMANDE), l'etape courante et la saisie des etapes depliees (Pont/EcranDemandesBase.cs, EcranDemandes.Interrompre) : la
// demande passe « Interrompue » et « Traiter » (ecran Demandes) la rend la ou on l'a laissee. Le refus du serveur s'affiche tel quel.

import { Fragment, useEffect, useRef, useState, type MutableRefObject } from 'react'
import { Liste } from '../accueil/Liste'
import { appeler } from '../pont'
import { Saisie } from '../session'
import { allerEtape, suivreEtapeVisible } from './pagination'
import type { ChampSaisieVue, DefilementVue, EtapesVue, GestePlan, PageEtapeVue, PasEtapeVue, RecapVue } from './types'
import { famillesDe } from '../composants/blocs'
import type { Teinte } from '../composants/ListeModerne'
import { Vignette } from '../composants/Vignette'

export interface ProprietesEtapes {
  etapes: EtapesVue
  /** Avance quand le C# demande de rebrancher le suivi de l'etape visible (affaire ouverte). */
  pagination: number
  /** Le dernier defilement demande par le C# : joue UNE fois, apres le rendu de la zone. */
  defilement: DefilementVue | null
  /** Le numero du dernier defilement joue : tenu par l'application, il survit a la fermeture des etapes. */
  defilementJoue: MutableRefObject<number>
  plan: GestePlan
  /** Rappel pose par la visionneuse pour declencher le scellement de cire au clic sur Valider. */
  onValider?: () => void
  /** Vrai pendant la frappe du sceau (onde dorée sur le bouton). */
  enFrappe?: boolean
  /** « Interrompre », que le ruban de l'entete joue aussi (useInterruption, Visionneuse.tsx). */
  interruption: Interruption
  /** L'etape que le ruban de l'entete vise ; -1, aucune. */
  choisie?: number
  /** Le curseur entre dans un champ de cette etape : le ruban la suit. */
  choisir?: (index: number) => void
  /** « Champ manquant » du ruban vient d'etre clique : le prochain defilement pose le curseur dans le premier champ a corriger. */
  viser?: MutableRefObject<boolean>
}

export function Etapes({ etapes, pagination, defilement, defilementJoue, plan, onValider, enFrappe = false, interruption, choisie = -1, choisir, viser }: ProprietesEtapes) {
  const zone = useRef<HTMLDivElement>(null)
  const planCourant = useRef(plan)
  useEffect(() => { planCourant.current = plan }, [plan])

  // Ouvrir une piece, suivre un defaut ou deplier une etape amene SA ligne en
  // vue : le C# l'a deja ouverte dans la vue qu'on vient de rendre.
  const numero = defilement?.numero ?? 0
  useEffect(() => {
    if (!defilement || defilement.numero <= defilementJoue.current) return
    defilementJoue.current = defilement.numero
    allerEtape(zone.current, defilement.index, defilement.doux)
    if (!viser?.current) return
    viser.current = false
    zone.current?.querySelector<HTMLElement>(`#rig-etape-${defilement.index} :is(.rig-saisie-champ--refuse, .rig-saisie-champ--manque) .rig-saisie-champ__saisie`)?.focus()
  }, [numero]) // eslint-disable-line react-hooks/exhaustive-deps

  // L'observateur de defilement : branche quand la zone apparait, rebranche
  // quand une autre affaire s'ouvre.
  useEffect(() => {
    const z = zone.current
    if (!z) return
    return suivreEtapeVisible(z, (index) => planCourant.current('etapeVisible', index))
  }, [pagination])

  const familles = famillesDe(etapes.pas.map((p) => p.titre))
  return (
    <div className="rig-vged__guide rig-vged__donnees rig-accordeon">
      <div className="rig-accordeon__cadre">
        <Numeros etapes={etapes} plan={plan} />
        <div className="rig-accordeon__etapes" ref={zone}>
          {etapes.pages.map((page, index) => {
            const pas = etapes.pas[index]
            return pas
              ? <Etape key={index} pas={pas} page={page} index={index} teinte={familles[index]!.teinte} choisie={index === choisie} choisir={choisir} plan={plan} />
              : null
          })}
        </div>
      </div>{' '}
      <Pied etapes={etapes} plan={plan} onValider={onValider} enFrappe={enFrappe} interruption={interruption} />
    </div>
  )
}

/**
 * LA COLONNE DE NUMEROS, le long de l'accordeon : le numero de chaque etape (1, 2,
 * 3... meme quand sa pastille dit « OK » ou « ! »). Celui de l'etape visible s'allume (l'observateur de defilement la tient a
 * jour, geste « etapeVisible ») ; une etape ou il manque un requis, ou une valeur est
 * refusee, garde un contour d'alerte. Un clic l'ouvre et l'amene en vue (« allerEtape »).
 */
function Numeros({ etapes, plan }: { etapes: EtapesVue, plan: GestePlan }) {
  return (
    <nav className="rig-accordeon__numeros" aria-label="Aller a une etape">
      {etapes.pages.map((_, index) => {
        const pas = etapes.pas[index]
        if (!pas) return null
        const classes = 'rig-accordeon__numero rig-accordeon__numero--' + pas.etat
          + (pas.refuses > 0 || pas.manquants > 0 ? ' rig-accordeon__numero--manque' : '')
          + (pas.courant ? ' rig-accordeon__numero--courant' : '')
        return (
          <button key={index} type="button" className={classes} title={pas.titre}
                  aria-current={pas.courant ? 'step' : undefined}
                  onClick={() => plan('allerEtape', index)}>{index + 1}</button>
        )
      })}
    </nav>
  )
}

/** Une etape de l'accordeon : un bloc a la teinte de sa famille. Sa ligne en est le bandeau, ses champs viennent dessous quand elle est depliee. */
function Etape({ pas, page, index, teinte, choisie, choisir, plan }:
  { pas: PasEtapeVue, page: PageEtapeVue, index: number, teinte: Teinte, choisie: boolean, choisir: ((index: number) => void) | undefined, plan: GestePlan }) {
  const classes = 'rig-bloc rig-lm-t-' + teinte + ' rig-accordeon__etape rig-accordeon__etape--' + pas.etat
    + (page.ouverte ? ' rig-accordeon__etape--ouverte' : '')
    + (pas.courant ? ' rig-accordeon__etape--courante' : '')
    + (choisie ? ' rig-accordeon__etape--choisie' : '')
  return (
    // Saisir dans un de ses champs la choisit : le ruban la suit (sa ligne et son numero la choisissent deja, cote C#).
    <section className={classes} id={'rig-etape-' + index} data-etape={index}
             onFocus={choisir && ((e) => { if ((e.target as Element).closest('.rig-accordeon__corps')) choisir(index) })}>
      <button className="rig-accordeon__ligne" title={pas.titre} aria-expanded={page.ouverte}
              onClick={() => plan('basculerEtape', index)}>
        <span className="rig-accordeon__pastille">{pas.pastille}</span>{' '}
        <Vignette de={pas.titre} />{' '}
        <span className="rig-accordeon__nom">{pas.titre}</span>{' '}
        <span className="rig-accordeon__resume">
          {pas.fiches > 0 && <span className="rig-accordeon__fiches">{pas.fiches}{' '}{pas.unite}{'s'}</span>}
          {pas.refuses > 0
            ? <span className="rig-accordeon__defaut">{pas.refuses}{' valeur(s) refusee(s)'}</span>
            : pas.manquants > 0
              ? <span className="rig-accordeon__requis">{pas.manquants}{' requis manquant(s)'}</span>
              : page.ouverte ? <span className="rig-accordeon__source">{page.source}</span> : null}
        </span>{' '}
        <span className="rig-accordeon__compte">{pas.remplis}{' / '}{pas.total}</span>
        <svg className="rig-accordeon__chevron" viewBox="0 0 12 12" aria-hidden="true"><path d="M4.5 3 7.5 6 4.5 9"></path></svg>
      </button>
      {page.ouverte && <Corps page={page} plan={plan} />}
    </section>
  )
}

function Corps({ page, plan }: { page: PageEtapeVue, plan: GestePlan }) {
  const fiches = page.fiches
  return (
    <div className="rig-accordeon__corps">
      {/* Une etape multiple presente ses fiches en onglets. */}
      {fiches && (
        <div className="rig-fiches">
          {Array.from({ length: fiches.nombre }, (_, indexFiche) => (
            <button key={indexFiche} className={'rig-fiches__onglet ' + (indexFiche === fiches.actif ? 'rig-fiches__onglet--actif' : '')}
                    onClick={() => plan('choisirFiche', { etape: page.code, index: indexFiche })}>
              {fiches.unite}{' '}{indexFiche + 1}
            </button>
          ))}
          <button className="rig-fiches__ajout" title="Ajouter"
                  onClick={() => plan('ajouterFiche', page.code)}>+ Ajouter</button>
          {fiches.nombre > 1 && (
            <button className="rig-fiches__retrait" title="Retirer cette fiche"
                    onClick={() => plan('supprimerFiche', page.code)}>Retirer</button>
          )}
        </div>
      )}

      <Champs code={page.code} fiche={fiches?.actif ?? 0} champs={page.champs} plan={plan} />
    </div>
  )
}

/**
 * LE PIED : les champs de l'etape Controle -- mention, etat du dossier --,
 * « Valider le dossier » (« Rouvrir la saisie » quand le dossier est valide),
 * oeil et croix. Son filet haut dit l'etat d'un coup d'oeil : alerte (brique en
 * clair, jaune en sombre) tant qu'un point bloque, vert des que plus rien ne
 * bloque. Le titre de la piece et le bilan n'y sont plus (proposition 3 du
 * /draft du 03/12/2026) : la piece est nommee en tete du document, au centre,
 * et le bilan se deroule sous la pastille de l'entete. L'ordre du balisage est
 * celui de la tabulation (champs, Valider, outils).
 */
function Pied({ etapes, plan, onValider, enFrappe, interruption }:
  { etapes: EtapesVue, plan: GestePlan, onValider?: (() => void) | undefined, enFrappe: boolean, interruption: Interruption }) {
  const { recap } = etapes
  const etat = recap.valide ? 'valide' : recap.nombre > 0 ? 'bloque' : 'pret'
  const n = recap.nombre
  const classeFrappe = enFrappe ? ' rig-guide__valider--frappe' : ''
  return (
    <div className={'rig-guide__controle rig-guide__controle--' + etat}>
      <div className="rig-guide__validation">
        <Champs code="CONTROLE" fiche={0} champs={etapes.controle} plan={plan} />
      </div>{' '}
      {/* Valider n'est possible que sans aucun defaut -- l'etat du dossier
          « Conforme » compris -- et le C# le reverifie. */}
      {recap.valide
        ? <button className={'rig-bouton rig-guide__valider' + classeFrappe} onClick={() => plan('rouvrir')}>Rouvrir la saisie</button>
        : <button className={'rig-bouton rig-bouton--fort rig-guide__valider' + classeFrappe}
                  disabled={n > 0}
                  onClick={() => (onValider ? onValider() : plan('valider'))}>Valider le dossier</button>}{' '}
      <div className="rig-guide__outils">
        <Interrompre {...interruption} />
        {/* Oeil : rouvre le document, au centre, depuis le pied des etapes. */}
        {etapes.oeil && (
          <button className="rig-bouton rig-bouton--icone rig-bouton--plat"
                  title="Afficher le document" aria-label="Afficher le document"
                  onClick={() => plan('afficherDocument')}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12z"></path><circle cx="12" cy="12" r="3"></circle></svg>
          </button>
        )}
        <button className="rig-guide__fermer" title="Fermer les etapes"
                onClick={() => plan('fermerEtapes')}>{'×'}</button>
      </div>
    </div>
  )
}

/** Le numero de la demande saisie (etape DEMANDE, colonne DMND_NUM_DEMANDE) ; null tant que l'etape est repliee ou le champ vide. */
export function numeroDemandeSaisie(etapes: EtapesVue): string | null {
  const valeur = etapes.pages.find((p) => p.code === 'DEMANDE')?.champs.find((c) => c.colonne === 'DMND_NUM_DEMANDE')?.valeur.trim() ?? ''
  return valeur === '' ? null : valeur
}

/** La saisie a garder : les champs renseignes des etapes depliees (fiche affichee), par etape puis colonne. */
export function saisieAGarder(etapes: EtapesVue): string {
  const parEtape: Record<string, Record<string, string>> = {}
  for (const page of etapes.pages) {
    const remplis = page.champs.filter((c) => c.valeur.trim() !== '')
    if (remplis.length > 0) parEtape[page.code] = Object.fromEntries(remplis.map((c) => [c.colonne, c.valeur]))
  }
  const controle = etapes.controle.filter((c) => c.valeur.trim() !== '')
  if (controle.length > 0) parEtape['CONTROLE'] = Object.fromEntries(controle.map((c) => [c.colonne, c.valeur]))
  return JSON.stringify({ etapes: parEtape })
}

/** « Interrompre » : le numero de la demande (null, rien a interrompre), le compte rendu du dernier essai, et le geste. */
export interface Interruption { numero: string | null, message: { fait: boolean; texte: string } | null, interrompre: () => void }

/** « Interrompre » : la demande saisie passe « Interrompue » cote serveur, avec son etape et sa saisie. Le ruban de l'entete et le pied
 *  des etapes jouent le meme geste ; son compte rendu se lit sous le bouton du pied. */
export function useInterruption(etapes: EtapesVue | null): Interruption {
  const [message, setMessage] = useState<{ fait: boolean; texte: string } | null>(null)
  const numero = etapes && numeroDemandeSaisie(etapes)
  async function interrompre() {
    if (etapes === null || numero === null) return
    try {
      const r = await appeler<{ fait: boolean; message: string }>('EcranDemandes.Interrompre', numero, etapes.courante, saisieAGarder(etapes))
      setMessage({ fait: r.fait, texte: r.message })
    } catch {
      setMessage({ fait: false, texte: "Le pont n'a pas répondu : rien n'est interrompu." })
    }
  }
  return { numero, message, interrompre: () => { void interrompre() } }
}

function Interrompre({ numero, message, interrompre }: Interruption) {
  return (
    <span className="rig-guide__interrompre">
      <button type="button" className="rig-bouton" disabled={numero === null}
              title={numero === null ? 'Dépliez l’étape Demande : son numéro dit quelle demande interrompre' : `Interrompre la demande ${numero}`}
              onClick={interrompre}>Interrompre</button>
      {message && <span role={message.fait ? 'status' : 'alert'} className={message.fait ? undefined : 'rig-saisie-champ__refus'}>{' '}{message.texte}</span>}
    </span>
  )
}

/** Le bilan du controle final, au pied de la liste des points a corriger de
 *  l'entete (Visionneuse.tsx). Tant qu'un point bloque dans la LISTE des etapes,
 *  son texte mene au premier : l'etape se deplie, le champ dit son motif. Un
 *  point du controle lui-meme est deja sous les yeux, dans le pied. */
export function Bilan({ recap, total, plan }: { recap: RecapVue, total: number, plan: GestePlan }) {
  if (recap.valide) {
    return (
      <div className="rig-bilan rig-bilan--valide">
        <span className="rig-recap__pastille rig-recap__pastille--ok">OK</span>{' '}
        <span className="rig-bilan__texte"><span className="rig-bilan__titre">Dossier valide</span>{' '}
          <span className="rig-bilan__detail">{' Les etapes et le controle sont complets et acceptes. '}</span></span>
      </div>
    )
  }
  const n = recap.nombre
  const premier = recap.groupes.find((g) => g.indexEtape < total)
  const texte = (
    <>
      <span className="rig-bilan__titre">{recap.titre}</span>{' '}
      {/* Deux morceaux insecables : en colonne etroite, la ligne se coupe au
          « · », jamais au milieu de « 1 valeur(s) refusee(s) ». */}
      <span className="rig-bilan__detail">
        <span>{recap.aManquer}{' a renseigner'}</span>{' · '}<span>{recap.refusees}{' valeur(s) refusee(s)'}</span>
      </span>
    </>
  )
  return (
    <div className="rig-bilan">
      <span className={'rig-recap__pastille ' + (n === 0 ? 'rig-recap__pastille--ok' : 'rig-recap__pastille--bloque')}>
        {n === 0 ? 'OK' : String(n)}
      </span>{' '}
      {premier
        ? <button className="rig-bilan__texte rig-bilan__texte--lien" title={'Aller a ' + premier.etape}
                  onClick={() => plan('allerAuDefaut', { etape: premier.indexEtape, fiche: premier.fiche })}>{texte}</button>
        : <span className="rig-bilan__texte">{texte}</span>}
    </div>
  )
}

/**
 * Les champs d'une etape, source UNIQUE (ChampsSaisie du .razor). Chaque
 * frappe porte la valeur sur l'apercu et les fenetres detachees (« saisie »,
 * EcrireEnDirect) ; la sortie du champ l'enregistre et la journalise
 * (« ecrire », Ecrire). Un champ CACHE par sa condition n'arrive pas ici.
 */
function Champs({ code, fiche, champs, plan }: { code: string, fiche: number, champs: ChampSaisieVue[], plan: GestePlan }) {
  return (
    <div className="rig-champs">
      {champs.map((c) => {
        const etatChamp = c.refus !== null ? 'rig-saisie-champ--refuse' : c.manque ? 'rig-saisie-champ--manque' : ''
        const ecrire = (valeur: string) => plan('ecrire', { etape: code, colonne: c.colonne, valeur })
        // La cle porte la fiche : passer au dirigeant suivant RECREE les champs
        // (jamais le texte d'une fiche affiche dans la suivante).
        return (
          <Fragment key={fiche + ':' + c.colonne}>
            <label className={'rig-saisie-champ rig-saisie-champ--' + c.largeur + ' ' + etatChamp}>
              <span className="rig-saisie-champ__libelle">
                {c.libelle}
                {c.obligatoire && <span className="rig-saisie-champ__requis">requis</span>}
              </span>
              {c.choix.length > 0
                ? (
                  <Liste className="rig-saisie-champ__saisie" valeur={c.valeur} changer={ecrire}>
                    <option value=""></option>
                    {c.choix.map((choix) => <option key={choix} value={choix}>{choix}</option>)}
                  </Liste>
                )
                : (
                  <Saisie className="rig-saisie-champ__saisie" type={c.type} placeholder={c.exemple}
                          valeur={c.valeur}
                          changer={(valeur) => plan('saisie', { etape: code, colonne: c.colonne, valeur })}
                          finir={ecrire} />
                )}
              {c.refus !== null
                ? <span className="rig-saisie-champ__refus">{c.refus}</span>
                : c.manque ? <span className="rig-saisie-champ__manque">a renseigner</span> : null}
              <span className="rig-saisie-champ__colonne">{c.colonne}</span>
            </label>
          </Fragment>
        )
      })}
    </div>
  )
}

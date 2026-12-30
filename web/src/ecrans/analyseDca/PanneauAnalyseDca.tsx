// LE PANNEAU « ANALYSE DU DÉPÔT » de l'ecran des comptes annuels (procedure generee PROC_DCA ; plan-d1e0a60a, lot 5 ; cadrage :
// docs/analyse-dca/cadrage.md). Il remplace, pour un depot DEMATERIALISE (INPI, CREFO), l'analyse IA de RIG v2 (DMTDCA_JSON_IA, jugee non
// fiable) par l'analyse PROUVEE du serveur V3 (Serveur/Socle/AnalyseDepots/) : chaque controle avec son verdict, la valeur trouvee et
// attendue, et d'ou chacune vient -- un champ de la base, ou une piece, sa page et la phrase citee.
//
// Ou : sous l'etape « Pièces jointes » de la saisie (FormeSaisie.tsx, panneauAnalyseDca), quand l'origine est « Dématérialisé (INPI,
// CREFO) ». Le flux analyse se retrouve par le dossier saisi (numero de gestion ou SIREN) et la date de cloture (AnalyseDca.Flux).
// Rien n'est calcule ici : verdicts, synthese, peremption et texte de reclamation viennent du serveur (Pont/AnalyseDca.cs). Le panneau ne
// valide ni ne reclame rien : « Réclamer avec ces motifs » PREREMPLIT l'etape « Réclamation ou refus » (decision « Réclamer », motif = le
// texte propose) ; le greffier choisit le code du motif et enregistre lui-meme par « Créer ». « Valider le dépôt » n'est pas touche.
// Le geste prend le flux de la date de cloture saisie : le bouton n'est ouvert que si ce flux est le flux ANALYSE (pourquoiPasCeFlux),
// sinon il est grise avec la raison -- jamais les motifs d'un depot sur un autre (relecture finale, objection 1). Le preremplissage pose
// aussi le FLUX ANALYSE (« Réclamation ou refus › Flux analysé », lot 22) : la date changee APRES lui, le geste retrouve un autre flux et
// refuse avec la raison (EcrivainComptesAnnuels.FluxAnalyseAsync) ; vide, une reclamation saisie a la main, comme avant.

import { useEffect, useRef, useState } from 'react'
import { useBrouillon, useRepere } from '../../brouillons'
import { appeler } from '../../pont'
import { Pastille, PointEtat, type Teinte } from '../../composants/ListeModerne'
import { dateCourte } from '../../criteres'
import type { DescripteurEcranVue, MarcheEcranVue } from '../../plan/types'
import { cleChamp, partiesDe, type Saisies } from '../formes/commun'
import { Intitule } from '../../composants/Vignette'
import { MosaiqueDe } from '../guichet/MosaiqueDe'

// ------------------------------------------------------------------------------------------------------------------------------
// Ce que le pont rend (Contrats/Socle/AnalyseDepots.cs, Pont/AnalyseDca.cs ; JSON camelCase)
// ------------------------------------------------------------------------------------------------------------------------------

/** VueAnalyseDca<T> : « serveur », « demo », « sans-greffe », « refuse », « refus » (400 / 404 et son motif), « erreur ». */
export interface VueAnalyseDca<T> { mode: string; message: string | null; valeur: T | null }

export interface FluxDcaDuDossier { idFlux: number; idDemande: number; etatDemande: string; origine: string; cloture: string | null; recuLe: string | null }
export interface FluxDuDossier { numeroGestion: string; flux: FluxDcaDuDossier[] }

/** lecture : comment la page a ete lue quand ce n'est pas sa couche texte (« lue par reconnaissance de texte (confiance 91 %) », lot 7). */
export interface SourcePreuve { champ: string | null; piece: string | null; page: number | null; phrase: string | null; lecture?: string | null }
export interface PreuveControle { trouve: string; deTrouve: SourcePreuve; attendu: string; dAttendu: SourcePreuve }
export type VerdictControle = 'Conforme' | 'NonConforme' | 'JeNeSaisPas' | 'SansObjet'
export interface ResultatControle {
  id: string; libelle: string; theme: string; verdict: VerdictControle; preuve: PreuveControle | null; raison: string
  motifReclamation: string | null; etage: number
}
export interface AvisControle { controle: string; dAccord: boolean; commentaire: string | null; agent: string; nomAgent: string; donneLe: string; remplaces: number }
export interface AnalyseEnregistree {
  id: number; idFlux: number; versionMoteur: string; etat: 'EnCours' | 'Finie' | 'Impossible'; raison: string | null
  synthese: 'PretAValider' | 'AReviser' | 'AReclamer' | null; texteReclamation: string | null; resultats: ResultatControle[] | null
  lanceePar: string; debutLe: string; finLe: string | null; perimee: boolean | null; raisonPerimee: string | null; avis: AvisControle[]
}
export interface AnalyseDuFlux { idFlux: number; analyse: AnalyseEnregistree | null }

// ------------------------------------------------------------------------------------------------------------------------------
// Le point d'accroche dans la saisie generee
// ------------------------------------------------------------------------------------------------------------------------------

/** Les noms du descripteur PROC_DCA (Pont/EcransGeneres/FonctionsRetrouvees.cs ; EcrivainComptesAnnuels.cs), au mot pres. */
export const Dca = {
  etapePieces: 'Pièces jointes',
  origine: cleChamp('Dossier RCS', 'Origine'),
  demat: 'Dématérialisé (INPI, CREFO)',
  numero: cleChamp('Dossier RCS', 'Numéro de gestion'),
  siren: cleChamp('Dossier RCS', 'SIREN'),
  cloture: cleChamp('Exercices', 'Date de clôture'),
  etapeReclamation: 'Réclamation ou refus',
  decision: cleChamp('Réclamation ou refus', 'Décision'),
  motif: cleChamp('Réclamation ou refus', 'Motif'),
  /** Le flux dont l'analyse a prerempli les motifs (EcrivainComptesAnnuels.ChampFluxAnalyse) : le geste refuse un autre depot. */
  fluxAnalyse: cleChamp('Réclamation ou refus', 'Flux analysé'),
  reclamer: 'Réclamer',
} as const

/** Le panneau a montrer sous l'etape courante : l'etape « Pièces jointes » d'un depot DCA dematerialise ; null sinon. */
export function panneauAnalyseDca(d: DescripteurEcranVue, etape: MarcheEcranVue | undefined, saisies: Saisies): { dossier: string; cloture: string } | null {
  // Reconnu par ce que le descripteur porte (l'etape de reclamation, ou le panneau n'aurait nulle part ou mener), non par un code.
  if (!partiesDe(d).some((e) => e.titre === Dca.etapeReclamation) || etape?.titre !== Dca.etapePieces || saisies[Dca.origine] !== Dca.demat) return null
  const numero = (saisies[Dca.numero] ?? '').trim()
  return { dossier: numero !== '' ? numero : (saisies[Dca.siren] ?? '').trim(), cloture: (saisies[Dca.cloture] ?? '').trim() }
}

/** Ce que « Réclamer avec ces motifs » pose dans la saisie : la decision « Réclamer », le texte propose en motif et le flux analyse,
 *  que le geste exige de retrouver par la date de cloture saisie (lot 22). */
export function saisiesReclamation(texte: string, idFlux: number): Record<string, string> {
  return { [Dca.decision]: Dca.reclamer, [Dca.motif]: texte, [Dca.fluxAnalyse]: String(idFlux) }
}

/** Les etats d'une demande qui ATTEND (DemandesRcs.Etats) : qualifiee, interrompue, reclamee -- les seules que le geste reclame. */
const EtatsEnAttente: ReadonlySet<string> = new Set(['Q', 'I', 'N'])

/**
 * LE DEPOT QUE VISE LA RECLAMATION DE L'ECRAN (relecture finale, objection 1) : le geste « Créer » prend lui-meme le flux par la date de
 * cloture saisie (EcrivainComptesAnnuels.DematAsync), puis refuse s'il n'est pas le flux analyse prerempli (lot 22) -- la demande DCADEMAT du dossier saisi qui attend (etat Q, I ou N) dont le
 * flux a la date de cloture saisie (colonne, sinon JSON INPI : la meme regle que FluxDesDossiers), la plus recente (DMND_ID_DMND
 * decroissant). Null : aucune, le geste refusera.
 */
export function fluxVise(liste: readonly FluxDcaDuDossier[], clotureSaisie: string): FluxDcaDuDossier | null {
  const cloture = isoDe(clotureSaisie)
  if (cloture === '') return null
  return liste.filter((f) => f.cloture === cloture && EtatsEnAttente.has(f.etatDemande))
    .reduce<FluxDcaDuDossier | null>((plus, f) => (plus === null || f.idDemande > plus.idDemande ? f : plus), null)
}

/**
 * Pourquoi les motifs du flux ANALYSE ne doivent pas partir par « Réclamer avec ces motifs » : le geste les enregistrerait sur un
 * AUTRE depot (fluxVise) -- autre exercice saisi, demande qui n'attend plus, flux plus recent du meme
 * exercice -- ou sur aucun. Null : le flux analyse est celui que le geste reclamera. Jamais de motifs envoyes vers un autre depot.
 */
export function pourquoiPasCeFlux(analyse: FluxDcaDuDossier, liste: readonly FluxDcaDuDossier[], clotureSaisie: string): string | null {
  if (analyse.cloture === null)
    return `le flux analysé (n° ${analyse.idFlux}) ne déclare pas de date de clôture : le geste ne peut pas le retrouver pour la réclamation`
  const saisie = isoDe(clotureSaisie)
  if (saisie !== analyse.cloture)
    return `le flux analysé (clôture ${dateCourte(analyse.cloture)}) n’est pas l’exercice saisi (${saisie === '' ? 'aucune date de clôture saisie' : `clôture ${dateCourte(saisie)}`}) : `
      + 'la réclamation partirait sur un autre dépôt. Choisissez le flux de cet exercice, ou saisissez sa date de clôture (étape « Exercices »).'
  if (!EtatsEnAttente.has(analyse.etatDemande))
    return `la demande du flux analysé est ${EtatDemande[analyse.etatDemande] ?? `à l’état « ${analyse.etatDemande} »`} : seule une demande qui attend (qualifiée, interrompue ou réclamée) se réclame.`
  const vise = fluxVise(liste, clotureSaisie)
  if (vise?.idFlux !== analyse.idFlux)
    return vise ? `un flux plus récent du même exercice (n° ${vise.idFlux}) attend : la réclamation partirait sur lui. Analysez-le avant de réclamer.`
      : 'aucune demande de cet exercice n’attend : la réclamation ne viserait aucun dépôt.'
  return null
}

// ------------------------------------------------------------------------------------------------------------------------------
// Les libelles
// ------------------------------------------------------------------------------------------------------------------------------

const LibelleVerdict: Record<VerdictControle, string> = {
  NonConforme: 'Non conforme', JeNeSaisPas: 'Je ne sais pas', Conforme: 'Conforme', SansObjet: 'Sans objet',
}
const TeinteVerdict: Record<VerdictControle, Teinte> = { NonConforme: 'rouge', JeNeSaisPas: 'orange', Conforme: 'vert', SansObjet: 'gris' }
/** « Je ne sais pas » et « Non conforme » d'abord : ce que le greffier doit regarder. */
const RangVerdict: Record<VerdictControle, number> = { NonConforme: 0, JeNeSaisPas: 1, Conforme: 2, SansObjet: 3 }

const LibelleSynthese = { PretAValider: 'Prêt à valider', AReviser: 'À revoir', AReclamer: 'À réclamer' } as const
const TeinteSynthese: Record<keyof typeof LibelleSynthese, Teinte> = { PretAValider: 'vert', AReviser: 'orange', AReclamer: 'rouge' }

/** Les themes du moteur (ReglesDca.cs, QuestionsDca.cs), dans l'ordre du panneau : pieces, signature, confidentialite, coherence. */
const OrdreThemes = ['Cohérence des pièces', 'Signature', 'Confidentialité', 'Contrôle dossier', 'Exercices']

/** L'etat RIG v2 de la demande du flux (DemandesRcs.Etats). */
export const EtatDemande: Record<string, string> = {
  A: 'arrivée', Q: 'qualifiée', R: 'réservée', I: 'interrompue', W: 'en attente', N: 'réclamée', V: 'validée', T: 'terminée', O: 'refusée',
}

/** « 2026-12-18T01:27:05 » -> « 18/12/2026 à 01:27 » (l'heure du serveur, sans conversion de fuseau). */
export function quand(iso: string | null): string {
  if (!iso) return ''
  const m = /^(\d{4}-\d{2}-\d{2})(?:T(\d{2}:\d{2}))?/.exec(iso)
  if (!m) return iso
  return m[2] ? `${dateCourte(m[1]!)} à ${m[2]}` : dateCourte(m[1]!)
}

/** Une date de cloture saisie (« 31/12/2025 » ou « 2025-12-31 ») en « aaaa-mm-jj » ; vide si illisible. */
export function isoDe(saisie: string): string {
  const s = saisie.trim()
  if (/^\d{4}-\d{2}-\d{2}$/.test(s)) return s
  const m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(s)
  return m ? `${m[3]}-${m[2]!.padStart(2, '0')}-${m[1]!.padStart(2, '0')}` : ''
}

/** Les controles groupes par theme (ordre du panneau, puis les themes inconnus), « Non conforme » et « Je ne sais pas » d'abord. */
export function groupes(resultats: readonly ResultatControle[]): { theme: string; controles: ResultatControle[] }[] {
  const themes = [...new Set(resultats.map((r) => r.theme))]
    .sort((a, b) => (OrdreThemes.indexOf(a) + 1 || 99) - (OrdreThemes.indexOf(b) + 1 || 99))
  return themes.map((theme) => ({
    theme,
    controles: resultats.filter((r) => r.theme === theme).sort((a, b) => RangVerdict[a.verdict] - RangVerdict[b.verdict]),
  }))
}

function libelleFlux(f: FluxDcaDuDossier): string {
  return [`Flux n° ${f.idFlux}`, f.origine, f.cloture ? `clos le ${dateCourte(f.cloture)}` : 'clôture non déclarée',
    f.recuLe ? `reçu le ${quand(f.recuLe).slice(0, 10)}` : '', `demande ${EtatDemande[f.etatDemande] ?? `« ${f.etatDemande} »`}`]
    .filter((x) => x !== '').join(' · ')
}

const enPanne = (e: unknown): VueAnalyseDca<never> => ({ mode: 'erreur', message: e instanceof Error ? e.message : String(e), valeur: null })

// ------------------------------------------------------------------------------------------------------------------------------
// Le panneau
// ------------------------------------------------------------------------------------------------------------------------------

export function PanneauAnalyseDca({ dossier, cloture, reclamer }: {
  /** Le numero de gestion saisi, sinon le SIREN. */
  dossier: string
  /** La date de cloture saisie (« Exercices › Date de clôture »), pour choisir le flux de cet exercice. */
  cloture: string
  /** Preremplit l'etape « Réclamation ou refus » avec ce texte et le flux analyse (sans rien enregistrer). */
  reclamer: (texte: string, idFlux: number) => void
}) {
  const [ouvert, poserOuvert] = useRepere('analyse : panneau ouvert', true)
  const [fluxLus, poserFluxLus] = useState<VueAnalyseDca<FluxDuDossier> | null>(null)
  const [choisi, poserChoisi] = useRepere<number | null>('analyse : flux', null)
  const [vue, poserVue] = useState<VueAnalyseDca<AnalyseDuFlux> | null>(null)
  const [annonce, poserAnnonce] = useState<string | null>(null)
  const [occupe, poserOccupe] = useState(false)

  const cle = dossier.trim()
  // Les flux du dossier saisi (relus quand le dossier change).
  useEffect(() => {
    if (!ouvert || cle === '') { poserFluxLus(null); return }
    let actif = true
    poserFluxLus(null)
    appeler<VueAnalyseDca<FluxDuDossier>>('AnalyseDca.Flux', cle).catch(enPanne).then((v) => { if (actif) poserFluxLus(v) })
    return () => { actif = false }
  }, [cle, ouvert])

  const liste = fluxLus?.valeur?.flux ?? []
  const parDefaut = liste.find((f) => f.cloture !== null && f.cloture === isoDe(cloture)) ?? liste[0]
  const idFlux = choisi !== null && liste.some((f) => f.idFlux === choisi) ? choisi : (parDefaut?.idFlux ?? null)
  // Un commentaire est celui d'UN flux : le meme controle existe sur chacun.
  const [commentaires, poserCommentaires] = useBrouillon<Record<string, string>>(`analyse : commentaires ${idFlux ?? ''}`, {})

  // Le flux courant : une reponse d'un autre flux (l'agent en a choisi un autre entre-temps) est ignoree.
  const courant = useRef<number | null>(null)
  courant.current = idFlux
  const recevoir = (v: VueAnalyseDca<AnalyseDuFlux>, pour: number) => {
    if (courant.current !== pour) return
    if (v.mode === 'serveur') { poserVue(v); return }
    poserVue((avant) => avant?.valeur ? avant : v)
    poserAnnonce(v.message)
  }

  useEffect(() => {
    poserVue(null)
    poserAnnonce(null)
    if (idFlux === null) return
    void appeler<VueAnalyseDca<AnalyseDuFlux>>('AnalyseDca.Lire', idFlux).catch(enPanne).then((v) => recevoir(v, idFlux))
    // recevoir ne lit que des references stables (courant, poseurs d etat) : seul le flux relance la lecture.
  }, [idFlux])

  const analyse = vue?.valeur?.analyse ?? null
  // En cours : relue toutes les deux secondes jusqu'a « Finie » ou « Impossible » (POST 202, puis GET : ModuleAnalyseDepots.cs).
  useEffect(() => {
    if (analyse?.etat !== 'EnCours' || idFlux === null) return
    const minuteur = setTimeout(() => {
      void appeler<VueAnalyseDca<AnalyseDuFlux>>('AnalyseDca.Lire', idFlux).catch(enPanne).then((v) => recevoir(v, idFlux))
    }, 2000)
    return () => clearTimeout(minuteur)
  }, [analyse, idFlux])

  const lancer = (forcer: boolean) => {
    if (idFlux === null) return
    poserOccupe(true)
    poserAnnonce(null)
    void appeler<VueAnalyseDca<AnalyseDuFlux>>('AnalyseDca.Lancer', idFlux, forcer).catch(enPanne)
      .then((v) => { poserOccupe(false); recevoir(v, idFlux) })
  }

  const avisDe = (controle: string) => analyse?.avis.find((a) => a.controle === controle)
  /** Revenu a ce que l'avis donne en disait, un commentaire n'est plus une saisie. */
  const commenter = (controle: string, texte: string) => poserCommentaires(({ [controle]: _, ...autres }) =>
    (texte === (avisDe(controle)?.commentaire ?? '') ? autres : { ...autres, [controle]: texte }))
  const donnerAvis = (r: ResultatControle, dAccord: boolean) => {
    if (!analyse || idFlux === null) return
    const commentaire = commentaires[r.id] ?? avisDe(r.id)?.commentaire ?? ''
    poserOccupe(true)
    void appeler<VueAnalyseDca<AnalyseDuFlux>>('AnalyseDca.DonnerAvis', analyse.id, r.id, dAccord, commentaire).catch(enPanne)
      .then((v) => {
        poserOccupe(false)
        recevoir(v, idFlux)
        if (v.mode !== 'serveur') return
        poserCommentaires(({ [r.id]: _, ...autres }) => autres)
        poserAnnonce(`Avis enregistré sur « ${r.libelle} » : ${dAccord ? 'd’accord' : 'pas d’accord'}.`)
      })
  }

  const resultats = analyse?.resultats ?? []
  const compte = (v: VerdictControle) => resultats.filter((r) => r.verdict === v).length
  const avisFermes = analyse?.perimee === true ? `Analyse périmée : ${analyse.raisonPerimee ?? ''} Relancez-la avant de donner votre avis.` : null
  const texte = analyse?.etat === 'Finie' && analyse.synthese === 'AReclamer' ? (analyse.texteReclamation ?? '') : ''
  // La reclamation porte le depot ANALYSE : le geste prend le flux de la cloture saisie (pourquoiPasCeFlux) -- sinon le bouton se ferme.
  const fluxAnalyse = liste.find((f) => f.idFlux === idFlux && f.idFlux === analyse?.idFlux)
  const pourquoiPasReclamer = texte === '' ? 'Aucun motif de réclamation proposé : aucun contrôle non conforme n’en porte.'
    : analyse?.perimee === true ? 'Analyse périmée : relancez-la avant de réclamer.'
    : fluxAnalyse === undefined ? 'Le flux analysé n’est plus dans la liste du dossier : relisez le dossier avant de réclamer.'
    : pourquoiPasCeFlux(fluxAnalyse, liste, cloture)

  return (
    <section className="rig-adca" aria-label="Analyse du dépôt" data-saisie-tenue="">
      <div className="rig-adca__barre rig-gestes-hauts">
        <Intitule balise="span" className="rig-kicker">Analyse du dépôt dématérialisé</Intitule>
        <span className="rig-eg-espace" />
        <button type="button" className="rig-lm-outil" aria-expanded={ouvert} onClick={() => poserOuvert(!ouvert)}>
          {ouvert ? 'Masquer l’analyse' : 'Afficher l’analyse'}
        </button>
      </div>
      {ouvert && (
        <div className="rig-adca__corps">
          {cle === '' && <p className="rig-adca__note">Saisissez le numéro de gestion ou le SIREN du dossier (étape « Dossier RCS ») : l’analyse porte sur le flux de ce dossier.</p>}
          {cle !== '' && fluxLus === null && <p className="rig-adca__note" role="status">Recherche des flux du dossier {cle}…</p>}
          {fluxLus !== null && fluxLus.mode !== 'serveur' && <p className="rig-adca__note" role="alert">{fluxLus.message}</p>}
          {fluxLus?.valeur && liste.length === 0 && (
            <p className="rig-adca__note">Le dossier {fluxLus.valeur.numeroGestion} n’a aucun dépôt dématérialisé (INPI, CREFO) : rien à analyser.</p>
          )}
          {liste.length > 1 && (
            <label className="rig-adca__flux">
              <span>Flux analysé</span>
              <select aria-label="Flux analysé" value={idFlux ?? ''} onChange={(e) => poserChoisi(Number(e.target.value))}>
                {liste.map((f) => <option key={f.idFlux} value={f.idFlux}>{libelleFlux(f)}</option>)}
              </select>
            </label>
          )}
          {liste.length === 1 && parDefaut && <p className="rig-adca__flux">{libelleFlux(parDefaut)}</p>}

          {idFlux !== null && vue === null && <p className="rig-adca__note" role="status">Lecture de l’analyse du flux {idFlux}…</p>}
          {vue?.valeur && (
            <>
              <EnteteAnalyse analyse={analyse} compte={compte} total={resultats.length} />
              <div className="rig-adca__actions rig-gestes-hauts">
                <button type="button" className="rig-lm-outil" disabled={occupe || analyse?.etat === 'EnCours'} onClick={() => lancer(analyse !== null)}
                        title={analyse === null ? 'Lit les pièces et la base, contrôle par contrôle' : 'Refait l’analyse avec la version du moteur du serveur'}>
                  {analyse?.etat === 'EnCours' ? 'Analyse en cours…' : analyse === null ? 'Lancer l’analyse' : 'Relancer'}
                </button>
                <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={occupe || pourquoiPasReclamer !== null}
                        title={pourquoiPasReclamer ?? 'Préremplit l’étape « Réclamation ou refus » avec ce texte, sans rien enregistrer'}
                        onClick={() => { if (pourquoiPasReclamer === null && fluxAnalyse) reclamer(texte, fluxAnalyse.idFlux) }}>Réclamer avec ces motifs</button>
              </div>
              {texte !== '' && pourquoiPasReclamer !== null && <p className="rig-adca__note" role="note" aria-label="Réclamation fermée">Réclamation fermée : {pourquoiPasReclamer}</p>}
              {texte !== '' && <pre className="rig-adca__texte" aria-label="Texte de réclamation proposé">{texte}</pre>}
            </>
          )}
          {annonce && <p className="rig-eg-annonce" role="status">{annonce}</p>}
          {analyse?.etat === 'Finie' && (
            <MosaiqueDe groupes={groupes(resultats).map((g) => ({
              titre: g.theme, champs: g.controles.length, liste: true, compte: g.controles.length, contenu: (
                <ul className="rig-adca__controles">
                  {g.controles.map((r) => (
                    <Controle key={r.id} r={r} avis={avisDe(r.id)} ferme={avisFermes} occupe={occupe}
                              commentaire={commentaires[r.id] ?? avisDe(r.id)?.commentaire ?? ''}
                              commenter={(t) => commenter(r.id, t)}
                              donner={(dAccord) => donnerAvis(r, dAccord)} />
                  ))}
                </ul>
              ),
            }))} />
          )}
        </div>
      )}
    </section>
  )
}

/** La synthese, la date et la version, la peremption, le compte des verdicts ; ou l'analyse en cours, impossible, absente. */
function EnteteAnalyse({ analyse, compte, total }: { analyse: AnalyseEnregistree | null; compte: (v: VerdictControle) => number; total: number }) {
  if (analyse === null) return <p className="rig-adca__note">Ce flux n’a jamais été analysé.</p>
  if (analyse.etat === 'EnCours') return <p className="rig-adca__note" role="status">Analyse en cours depuis le {quand(analyse.debutLe)} (lancée par {analyse.lanceePar})…</p>
  return (
    <div className="rig-adca__entete">
      {analyse.etat === 'Impossible'
        ? <p className="rig-adca__impossible" role="alert"><PointEtat teinte="rouge">Analyse impossible</PointEtat>{' : '}{analyse.raison}</p>
        : analyse.synthese && <Pastille teinte={TeinteSynthese[analyse.synthese]}>{LibelleSynthese[analyse.synthese]}</Pastille>}
      <span className="rig-adca__quand">analysé le {quand(analyse.finLe ?? analyse.debutLe)} par la version {analyse.versionMoteur}</span>
      {analyse.perimee === true && <span className="rig-adca__perimee" role="alert">périmée : {analyse.raisonPerimee}</span>}
      {analyse.perimee === null && <span className="rig-adca__quand">à jour non vérifié : {analyse.raisonPerimee}</span>}
      {analyse.etat === 'Finie' && (
        <span className="rig-adca__compte">
          {total} contrôles : {compte('NonConforme')} non conforme(s) · {compte('JeNeSaisPas')} je ne sais pas · {compte('Conforme')} conforme(s) · {compte('SansObjet')} sans objet
        </span>
      )}
    </div>
  )
}

/** D'ou vient une valeur : un champ de la base, ou une piece, sa page et la phrase citee. */
function Source({ s }: { s: SourcePreuve }) {
  if (s.piece) return <span className="rig-adca__source">pièce « {s.piece} », page {s.page ?? '?'}{s.lecture ? `, ${s.lecture}` : null}{s.phrase ? <> : <q>{s.phrase}</q></> : null}</span>
  if (s.champ) return <span className="rig-adca__source">champ de base : {s.champ}</span>
  return <span className="rig-adca__source">source non citée</span>
}

/** Au-dela, une raison est coupee (« Lire tout » la deplie) : celle d'une piece scannee cite chaque page, des centaines de mots
 *  (flux 89220 de la copie de dev, capture du 18/12/2026), et noyait les controles suivants. */
export const RaisonCourte = 280

function Raison({ texte }: { texte: string }) {
  const [toute, poserToute] = useState(false)
  const longue = texte.length > RaisonCourte
  return (
    <p className="rig-adca__raison">
      {longue && !toute ? `${texte.slice(0, RaisonCourte).trimEnd()}…` : texte}
      {longue && <>{' '}<button type="button" className="rig-adca__lien" aria-expanded={toute} onClick={() => poserToute(!toute)}>{toute ? 'Réduire' : 'Lire tout'}</button></>}
    </p>
  )
}

function Controle({ r, avis, ferme, occupe, commentaire, commenter, donner }: {
  r: ResultatControle; avis: AvisControle | undefined; ferme: string | null; occupe: boolean; commentaire: string
  commenter: (texte: string) => void; donner: (dAccord: boolean) => void
}) {
  return (
    <li className="rig-adca__controle" data-verdict={r.verdict}>
      <div className="rig-adca__tete">
        <PointEtat teinte={TeinteVerdict[r.verdict]}>{LibelleVerdict[r.verdict]}</PointEtat>
        <b className="rig-adca__libelle">{r.libelle}</b>
        <span className="rig-badge">{r.etage === 2 ? 'lecture IA' : 'règle'}</span>
      </div>
      {r.preuve && (
        <dl className="rig-adca__preuve">
          <dt>Trouvé</dt><dd>{r.preuve.trouve || '(vide)'} — <Source s={r.preuve.deTrouve} /></dd>
          <dt>Attendu</dt><dd>{r.preuve.attendu || '(vide)'} — <Source s={r.preuve.dAttendu} /></dd>
        </dl>
      )}
      {r.raison && <Raison texte={r.raison} />}
      {r.motifReclamation && <p className="rig-adca__raison">Motif de réclamation proposé : {r.motifReclamation}</p>}
      <div className="rig-adca__avis rig-gestes-hauts" role="group" aria-label={`Votre avis sur « ${r.libelle} »`}>
        <button type="button" className="rig-lm-outil" aria-pressed={avis?.dAccord === true} disabled={occupe || ferme !== null}
                title={ferme ?? undefined} onClick={() => donner(true)}>D’accord</button>
        <button type="button" className="rig-lm-outil" aria-pressed={avis?.dAccord === false} disabled={occupe || ferme !== null}
                title={ferme ?? undefined} onClick={() => donner(false)}>Pas d’accord</button>
        <input type="text" className="rig-saisie-champ__saisie rig-adca__commentaire" aria-label={`Commentaire sur « ${r.libelle} »`}
               placeholder="Commentaire (facultatif)" maxLength={1000} value={commentaire} disabled={ferme !== null}
               onChange={(e) => commenter(e.target.value)} />
        {avis && (
          <span className="rig-adca__avis-donne">
            {avis.dAccord ? 'D’accord' : 'Pas d’accord'} — {avis.nomAgent}, le {quand(avis.donneLe)}{avis.remplaces > 0 ? ` (${avis.remplaces} avis précédent(s) gardé(s))` : ''}
          </span>
        )}
      </div>
    </li>
  )
}

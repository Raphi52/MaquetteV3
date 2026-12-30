// Ecran PROC_RECOMMANDES « Lettres recommandées » : ecran NEUF de la V3, « a maquetter » (plan-78e3a1ea, lot 8, 20/12/2026 ; mode d'emploi :
// docs/reconstruction/transverse-recommandes.md). Il reunit quatre ecrans de RIG v2 : PROC_JLR (saisir une lettre recommandee et l'editer sur
// l'imprime de La Poste, TRA-009), PROC_BORDLRAR (le bordereau des plis a remettre a La Poste, TRA-010), PROC_RETOURLRAR (le retour d'un pli,
// TRA-011) et PROC_TraitementNpai (le courrier revenu « n'habite pas a l'adresse indiquee », TRA-012).
//
// A DROITE, la liste du jour : chaque lettre recommandee creee ce jour-la (toutes origines), son numero, la demande qui l'a creee, son imprime et
// son retour ; les lignes cochees vont au bordereau. A GAUCHE, le jour et le geste a mener ; son panneau s'ouvre au-dessus de la liste, et le
// resultat du serveur s'affiche tel quel (refus de RIG v2 champ par champ, documents produits a « Visualiser »).
//
// LE PROGRAMME ROUVERT (22/12/2026, web/README.md) : ce que l'agent a rempli dans les panneaux revient, sur le panneau et au jour ou il en
// etait ; un geste fait efface la sienne. Le type de lettre et la modalite de retour restent pour la suivante, comme avant. Le courrier revenu
// n'est jamais garde : seul son numero l'est, le courrier est relu.
//
// Le SERVEUR decide de tout (Pont/EcranRecommandes.cs, routes /socle/greffes/{greffe}/recommandes) : aucune regle n'est recopiee ici.

import { useEffect, useState } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../brouillons'
import { appeler } from '../pont'
import {
  CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, PiedListe, PointEtat, normaliser, useSelectionListe,
} from '../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { aujourdhui } from '../format'
import { Annonce, type CompteRendu, type EditionGesteVue, type ResultatGesteVue } from './formes/commun'
import { TableauEditionsGeste } from './formes/TableauEditionsGeste'
import { avecChamp } from './guichet/saisie'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { blocsLarges } from '../composants/blocs'
import { Intitule } from '../composants/Vignette'

/** Une lettre recommandee du jour (Contrats/Socle/Recommandes.cs, LettreRecommandee). */
export interface LettreRecommandeeVue {
  idEdition: number
  numero: string
  type: string
  destinataire: string
  adresse: string
  demande: string
  processus: string
  creee: string | null
  phase: string
  produite: boolean
  retour: string | null
  dateRetour: string | null
}

/** Ce que le pont rend (Pont/EcranRecommandes.cs, VueRecommandes) : le mode des ecrans faits main, la liste du jour. */
export interface VueRecommandes {
  mode: ModeLecture
  message: string | null
  jour: string
  lettres: LettreRecommandeeVue[]
  plageLrCommandee: boolean
}

/** Le courrier revenu flashe (Contrats CourrierRevenu) et sa vue (Pont VueCourrierRevenu). */
export interface CourrierRevenuVue {
  idDemande: number; numeroDemande: string; formalite: string; dossier: string | null; siege: string | null
  dejaTraite: string | null; actions: string[]; sansAction: string | null
}
export interface VueCourrierRevenu { mode: ModeLecture | 'inconnu'; message: string | null; courrier: CourrierRevenuVue | null }

/** L'adresse d'une lettre, et le dossier RCS dont on saisit la lettre (Contrats AdresseLettre, DossierDeLettre ; Pont VueDossierLettre). */
export interface AdresseLettreVue { numero: string; typeVoie: string; voie: string; complement: string; codePostal: string; commune: string }
export interface DossierLettreVue {
  idDossier: number; numero: string; civilite: string; nom: string; prenom: string; denomination: string
  adresse: AdresseLettreVue | null; reference1: string; avertissement: string | null
}
export interface VueDossierLettre { mode: ModeLecture | 'inconnu'; message: string | null; dossier: DossierLettreVue | null }

/** Les gestes de l'ecran, un panneau chacun. */
type Geste = 'dossier' | 'saisir' | 'bordereau' | 'retour' | 'npai'
const GESTES: { cle: Geste; libelle: string }[] = [
  { cle: 'dossier', libelle: 'Lettre pour un dossier' },
  { cle: 'saisir', libelle: 'Lettre libre' },
  { cle: 'bordereau', libelle: 'Bordereau La Poste' },
  { cle: 'retour', libelle: 'Retour d\'un pli' },
  { cle: 'npai', libelle: 'Courrier revenu (NPAI)' },
]

/** Les modalites de retour de RIG v2 (eTypeReceptionLrar), « Réception » par defaut. */
export const MODALITES = ['Réception', 'NPAI', 'Non réclamé', 'Pli non envoyé', 'Refusé', 'Incomplet']

/** Le libelle d'une action NPAI (getLibelleTypeNpai de RIG v2). */
export const ACTIONS_NPAI: Record<string, string> = { Enreg: 'Enregistrement du NPAI', SiegeLR: 'Renvoi en LRAR au siège' }

/** « 2C03473993350 » comme le bordereau l'imprime : « 2C 034 739 9335 0 ». */
export function numeroLisible(n: string): string {
  return n.length === 13 ? `${n.slice(0, 2)} ${n.slice(2, 5)} ${n.slice(5, 8)} ${n.slice(8, 12)} ${n.slice(12)}` : n
}

interface DestinataireSaisi { designation: string; adresse: string; exemplaires: string }
const DestinataireVide: DestinataireSaisi = { designation: '', adresse: '', exemplaires: '1' }
const estVide = (d: DestinataireSaisi) => (Object.keys(DestinataireVide) as (keyof DestinataireSaisi)[]).every((c) => d[c] === DestinataireVide[c])

/** La lettre d'un dossier (processus LRAR de RIG v2) : ce que l'agent a CHANGE du destinataire propose par le serveur, ses references, le courrier NPAI. */
interface LettreDossierSaisie extends AdresseLettreVue {
  type: 'LRAR' | 'LR'; civilite: string; nom: string; prenom: string; denomination: string; complementNom: string
  reference1: string; reference2: string; reference3: string; courrierNpai: '' | 'NPAI' | 'IMPOTS'
}
const COURRIERS_NPAI: { cle: LettreDossierSaisie['courrierNpai']; libelle: string }[] = [
  { cle: 'NPAI', libelle: 'Courrier NPAI' }, { cle: 'IMPOTS', libelle: 'Courrier NPAI impôts' }, { cle: '', libelle: 'Aucun courrier joint' },
]
/** Les champs du destinataire d'une societe, d'une personne, puis son adresse : le libelle, la largeur. */
type ChampLettre = Exclude<keyof LettreDossierSaisie, 'type' | 'courrierNpai'>
const CHAMPS_ADRESSE: [ChampLettre, string][] = [
  ['numero', 'N°'], ['typeVoie', 'Type de voie'], ['voie', 'Voie'], ['complement', 'Complément d\'adresse'], ['codePostal', 'Code postal'], ['commune', 'Commune'],
]
const CHAMPS_REFERENCES: [ChampLettre, string][] = [['reference1', 'Référence 1'], ['reference2', 'Référence 2'], ['reference3', 'Référence 3']]

/** Le retour des plis, hors leurs numeros. */
interface Retour { modalite: string; date: string; sansDate: boolean }

export function EcranRecommandes() {
  const [jourChoisi, setJourChoisi] = useRepere<string | null>('jour', null)
  const jour = jourChoisi ?? aujourdhui()
  const [vue, setVue] = useState<VueRecommandes | null>(null)
  const [relire, setRelire] = useState(0)
  const [geste, setGeste] = useRepere<Geste>('geste', 'saisir')
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [erreurs, setErreurs] = useState<Record<string, string>>({})
  const [editions, setEditions] = useState<EditionGesteVue[]>([])
  const [envoi, setEnvoi] = useState(false)
  // Les saisies des quatre panneaux : ce que l'agent a CHANGE. Ce qui vaut pour la lettre ou le pli suivant reste apres l'ecriture.
  const [{ type = 'LRAR' }, setType] = useBrouillon<{ type?: 'LRAR' | 'LR' }>('type de lettre', {}, { resteApresEcriture: true })
  const [destinatairesSaisis, setDestinatairesSaisis] = useBrouillon<DestinataireSaisi[]>('destinataires', [])
  const destinataires = destinatairesSaisis.length > 0 ? destinatairesSaisis : [DestinataireVide]
  const setDestinataires = (d: DestinataireSaisi[]) => setDestinatairesSaisis(d.length === 1 && d[0] && estVide(d[0]) ? [] : d)
  const [numeros, setNumeros] = useBrouillon('numéros des plis revenus', '')
  const [retourSaisi, setRetourSaisi] = useBrouillon<Partial<Retour>>('modalité du retour', {}, { resteApresEcriture: true })
  const retourPropose: Retour = { modalite: 'Réception', date: aujourdhui(), sansDate: false }
  const retour = { ...retourPropose, ...retourSaisi }
  const saisirRetour = <C extends keyof Retour>(champRetour: C, valeur: Retour[C]) =>
    setRetourSaisi((avant) => avecChamp<Partial<Retour>, C>(avant, champRetour, valeur, retourPropose[champRetour]))
  const finir = useFinDeSaisie()
  // La lettre d'un dossier : le numero tape, le dossier lu (relu a la reouverture), et ce que l'agent a change de la proposition.
  const [numeroDossier, setNumeroDossier] = useBrouillon('dossier de la lettre', '')
  const [dossierLu, setDossierLu] = useRepere('dossier ouvert', '')
  const [lecturesDossier, setLecturesDossier] = useState(0)
  const [dossier, setDossier] = useState<VueDossierLettre | null>(null)
  const [lettreSaisie, setLettreSaisie] = useBrouillon<Partial<LettreDossierSaisie>>('lettre du dossier', {})
  useEffect(() => {
    if (dossierLu === '' && lecturesDossier === 0) return
    let perime = false
    void appeler<VueDossierLettre>('EcranRecommandes.Dossier', dossierLu).then((v) => { if (!perime) setDossier(v) })
    return () => { perime = true }
  }, [dossierLu, lecturesDossier])
  const [courrier, setCourrier] = useBrouillon('courrier revenu', '')
  // Le numero flashe ; le courrier lui-meme est lu, a chaque « Rechercher » et a la reouverture.
  const [flashe, setFlashe] = useRepere('courrier recherché', '')
  const [lectures, setLectures] = useState(0)
  const [revenu, setRevenu] = useState<VueCourrierRevenu | null>(null)
  useEffect(() => {
    if (flashe === '' && lectures === 0) return
    let perime = false
    void appeler<VueCourrierRevenu>('EcranRecommandes.Courrier', flashe).then((v) => { if (!perime) setRevenu(v) })
    return () => { perime = true }
  }, [flashe, lectures])

  useEffect(() => {
    let perime = false
    void appeler<VueRecommandes>('EcranRecommandes.Lire', jour).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [jour, relire])

  const lettres = vue?.lettres ?? []
  const [rapide, setRapide] = useRepere('filtre rapide', '')
  const cherche = normaliser(rapide.trim())
  const affichees = cherche === '' ? lettres
    : lettres.filter((l) => normaliser(`${l.numero} ${l.destinataire} ${l.adresse} ${l.demande}`).includes(cherche))
  const selection = useSelectionListe(affichees.map((l) => String(l.idEdition)))
  const cochees = affichees.filter((l) => selection.estCochee(String(l.idEdition)))
  const enAttente = lettres.filter((l) => l.retour === null).length

  /** Joue un geste par le pont : son message (ou son refus, champ par champ), ses documents, puis la liste relue. */
  async function jouer(methode: string, ...args: unknown[]) {
    setEnvoi(true)
    setAnnonce(null)
    setErreurs({})
    try {
      const r = await appeler<ResultatGesteVue>(methode, ...args)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      setErreurs(Object.fromEntries((r.erreurs ?? []).filter((e) => e.champ !== '').map((e) => [e.champ, e.message])))
      setEditions(r.editions ?? [])
      // Dit ici aussi : apres un refus, une reussite sans rien retaper ne finit pas d'elle-meme ce qui reste pour la suivante (brouillons.tsx).
      if (r.fait) { finir(); setRelire((n) => n + 1) }
      return r
    } catch {
      setAnnonce({ refus: 'Le pont n\'a pas répondu : rien n\'est enregistré.' })
      return null
    } finally {
      setEnvoi(false)
    }
  }

  const saisir = async () => {
    const r = await jouer('EcranRecommandes.Saisir', {
      type,
      destinataires: destinataires.map((d) => ({ designation: d.designation, adresse: d.adresse, exemplaires: Number.parseInt(d.exemplaires, 10) || null })),
    })
    if (r?.fait) setDestinataires([])
  }
  const d = dossier?.dossier ?? null
  const vide: AdresseLettreVue = { numero: '', typeVoie: '', voie: '', complement: '', codePostal: '', commune: '' }
  const lettreProposee: LettreDossierSaisie = {
    ...(d?.adresse ?? vide), type: 'LRAR', civilite: d?.civilite ?? '', nom: d?.nom ?? '', prenom: d?.prenom ?? '', denomination: d?.denomination ?? '',
    complementNom: '', reference1: d?.reference1 ?? '', reference2: '', reference3: '', courrierNpai: 'NPAI',
  }
  const lettre = { ...lettreProposee, ...lettreSaisie }
  const saisirLettre = <C extends keyof LettreDossierSaisie>(c: C, valeur: LettreDossierSaisie[C]) =>
    setLettreSaisie((avant) => avecChamp<Partial<LettreDossierSaisie>, C>(avant, c, valeur, lettreProposee[c]))
  const ouvrirDossier = () => {
    setAnnonce(null)
    setErreurs({})
    setEditions([])
    if (numeroDossier.trim() !== dossierLu) { setDossier(null); setLettreSaisie({}) }
    setDossierLu(numeroDossier.trim())
    setLecturesDossier((n) => n + 1)
  }
  const saisirDossier = async () => {
    const { numero, typeVoie, voie, complement, codePostal, commune, complementNom, ...reste } = lettre
    const r = await jouer('EcranRecommandes.SaisirDossier', {
      ...reste, dossier: d?.numero ?? '', complement: complementNom, adresse: { numero, typeVoie, voie, complement, codePostal, commune },
    })
    if (r?.fait) { setLettreSaisie({}); setNumeroDossier(''); setDossierLu(''); setLecturesDossier(0); setDossier(null) }
  }
  const zone = ([c, libelle]: [ChampLettre, string]) => (
    <label key={c} className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      <input className="rig-saisie-champ__saisie" aria-label={libelle} maxLength={c.startsWith('reference') ? 15 : undefined} value={lettre[c]}
             onChange={(e) => saisirLettre(c, e.target.value)} />
      {champ(`Lettre › ${libelle}`)}
    </label>
  )
  const [typeLarge, ...larges] = blocsLarges([{ champs: 2 }, ...destinataires.map(() => ({ champs: 3 }))])
  const bordereau = () => void jouer('EcranRecommandes.Bordereau', jour, cochees.filter((l) => l.type === 'LRAR').map((l) => l.idEdition))
  const enregistrerRetour = async () => {
    const r = await jouer('EcranRecommandes.Retour', {
      numeros: numeros.split(/[\n,;]+/).map((n) => n.trim()).filter((n) => n !== ''),
      modalite: retour.modalite, date: retour.sansDate ? null : retour.date, sansDate: retour.sansDate,
    })
    if (r?.fait) setNumeros('')
  }
  const flasher = () => {
    setAnnonce(null)
    setEditions([])
    setRevenu(null)
    setFlashe(courrier)
    setLectures((n) => n + 1)
  }
  const traiter = async (action: string) => {
    // Le courrier MONTRE, pas ce que l'agent a pu taper depuis dans le champ.
    const r = await jouer('EcranRecommandes.Npai', flashe, action)
    if (r?.fait) { setCourrier(''); setLectures((n) => n + 1) }
  }
  const champ = (cle: string) => erreurs[cle] ? <span className="rig-saisie-champ__erreur" role="alert">{erreurs[cle]}</span> : null
  const changer = (i: number, d: Partial<DestinataireSaisi>) => setDestinataires(destinataires.map((x, k) => (k === i ? { ...x, ...d } : x)))

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">
      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Lettres recommandées</Intitule>
        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Jour</span>
          <input className="rig-saisie-champ__saisie" type="date" aria-label="Jour des lettres" value={jour}
                 onChange={(e) => setJourChoisi(e.target.value === aujourdhui() ? null : e.target.value || null)} />
        </label>
        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Geste</Intitule>
          {GESTES.map((g) => (
            <button key={g.cle} className={`rig-bascule${geste === g.cle ? ' rig-bascule--actif' : ''}`} aria-pressed={geste === g.cle}
                    onClick={() => { setGeste(g.cle); setAnnonce(null); setErreurs({}); setEditions([]) }}>
              <span className="rig-bascule__temoin"></span>
              <span>{g.libelle}</span>
            </button>
          ))}
        </div>
      </aside>

      <ListeModerne etiquette="Lettres recommandées">
        <EnteteListe titre="Lettres recommandées"
                     synthese={vue && <>{lettres.length}{' lettre(s) du jour'}{lettres.length > 0 && <>{' · '}<b>{enAttente}</b>{' sans retour'}</>}</>}
                     filtre={{ valeur: rapide, changer: setRapide, indication: 'Chercher un numéro, un destinataire…', valider: () => {} }} />
        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Lettres recommandées" />}

        <section className="rig-panneau rig-recommandes__geste" aria-label={GESTES.find((g) => g.cle === geste)?.libelle}>
          {geste === 'dossier' && (
            <Mosaique>
              <Bloc titre="Le dossier" teinte="vert" large>
                <div className="rig-bloc__champs">
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Dossier RCS (n° de gestion ou SIREN)</span>
                    <input className="rig-saisie-champ__saisie" aria-label="Dossier RCS" placeholder="2026B00123" value={numeroDossier}
                           onChange={(e) => setNumeroDossier(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') ouvrirDossier() }} />
                    {champ('Lettre › Dossier RCS')}
                  </label>
                  <button type="button" className="rig-bouton" onClick={ouvrirDossier}>Ouvrir le dossier</button>
                </div>
                {dossier && dossier.mode !== 'serveur' && <p className="rig-eg-note" role="alert">{dossier.message}</p>}
              </Bloc>
              {d && (
                <div aria-label={`Lettre du dossier ${d.numero}`} role="group" style={{ display: 'contents' }}>
                  <Bloc titre="Type de lettre" teinte="bleu">
                    {d.avertissement && <p className="rig-eg-note" role="note"><PointEtat teinte="rouge">{d.avertissement}</PointEtat></p>}
                    <div role="radiogroup" aria-label="Type de lettre du dossier" className="rig-bloc__champs">
                      {(['LRAR', 'LR'] as const).map((t) => (
                        <button key={t} role="radio" aria-checked={lettre.type === t} className={`rig-bascule${lettre.type === t ? ' rig-bascule--actif' : ''}`}
                                disabled={t === 'LR' && vue?.plageLrCommandee === false} onClick={() => saisirLettre('type', t)}>
                          <span className="rig-bascule__temoin"></span>
                          <span>{t === 'LRAR' ? 'Avec accusé de réception' : 'Lettre simple'}</span>
                        </button>
                      ))}
                    </div>
                  </Bloc>
                  <Bloc titre="Destinataire" teinte="violet">
                    <div className="rig-bloc__champs">
                      {(d.nom === '' ? [['denomination', 'Dénomination']] as [ChampLettre, string][]
                        : [['civilite', 'Civilité'], ['nom', 'Nom'], ['prenom', 'Prénom']] as [ChampLettre, string][]).map(zone)}
                      {zone(['complementNom', 'Complément'])}
                      {champ('Lettre › Destinataire')}
                    </div>
                  </Bloc>
                  <Bloc titre="Adresse" teinte="violet">
                    <div className="rig-bloc__champs">{CHAMPS_ADRESSE.map(zone)}</div>
                    {champ('Lettre › Adresse')}
                  </Bloc>
                  <Bloc titre="Références" teinte="orange">
                    <div className="rig-bloc__champs">
                      {CHAMPS_REFERENCES.map(zone)}
                      <label className="rig-saisie-champ">
                        <span className="rig-saisie-champ__libelle">Courrier joint</span>
                        <select className="rig-saisie-champ__saisie" aria-label="Courrier joint" value={lettre.courrierNpai}
                                onChange={(e) => saisirLettre('courrierNpai', e.target.value as LettreDossierSaisie['courrierNpai'])}>
                          {COURRIERS_NPAI.map((n) => <option key={n.cle} value={n.cle}>{n.libelle}</option>)}
                        </select>
                      </label>
                      <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void saisirDossier()}>Éditer la lettre</button>
                    </div>
                  </Bloc>
                </div>
              )}
            </Mosaique>
          )}
          {geste === 'saisir' && (
            <Mosaique>
              <Bloc titre="Type de lettre" teinte="bleu" large={typeLarge}>
                <div role="radiogroup" aria-label="Type de lettre" className="rig-bloc__champs">
                  {(['LRAR', 'LR'] as const).map((t) => (
                    <button key={t} role="radio" aria-checked={type === t} className={`rig-bascule${type === t ? ' rig-bascule--actif' : ''}`}
                            disabled={t === 'LR' && vue?.plageLrCommandee === false} onClick={() => setType(t === 'LRAR' ? {} : { type: t })}>
                      <span className="rig-bascule__temoin"></span>
                      <span>{t === 'LRAR' ? 'Avec accusé de réception' : 'Lettre simple'}</span>
                    </button>
                  ))}
                </div>
                {vue?.plageLrCommandee === false && <p className="rig-eg-note">Impossible vous n'avez pas commandé de plage de LR</p>}
                {champ('Lettre › Type de lettre')}
              </Bloc>
              {destinataires.map((d, i) => (
                <Bloc key={i} titre={destinataires.length > 1 ? `Destinataire ${i + 1}` : 'Destinataire'} teinte="violet" large={larges[i]}>
                  <div className="rig-bloc__champs">
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Désignation</span>
                      <input className="rig-saisie-champ__saisie" aria-label={`Désignation du destinataire ${i + 1}`} value={d.designation}
                             onChange={(e) => changer(i, { designation: e.target.value })} />
                      {champ(`Destinataire ${i + 1} › Désignation`)}
                    </label>
                    <label className="rig-saisie-champ rig-saisie-champ--pleine">
                      <span className="rig-saisie-champ__libelle">Adresse (3 lignes au plus)</span>
                      <textarea className="rig-saisie-champ__saisie" rows={3} aria-label={`Adresse du destinataire ${i + 1}`} value={d.adresse}
                                onChange={(e) => changer(i, { adresse: e.target.value })} />
                      {champ(`Destinataire ${i + 1} › Adresse`)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Exemplaires</span>
                      <input className="rig-saisie-champ__saisie" inputMode="numeric" aria-label={`Exemplaires du destinataire ${i + 1}`}
                             value={d.exemplaires} onChange={(e) => changer(i, { exemplaires: e.target.value.replace(/\D/g, '') })} />
                    </label>
                    {destinataires.length > 1 && (
                      <button type="button" className="rig-bouton" aria-label={`Retirer le destinataire ${i + 1}`}
                              onClick={() => setDestinataires(destinataires.filter((_, k) => k !== i))}>Retirer</button>
                    )}
                  </div>
                </Bloc>
              ))}
              <div className="rig-lettres__gestes">
                <button type="button" className="rig-bouton" disabled={destinataires.length >= 20}
                        onClick={() => setDestinataires([...destinataires, DestinataireVide])}>Ajouter un destinataire</button>
                <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void saisir()}>Éditer les lettres</button>
              </div>
            </Mosaique>
          )}
          {geste === 'bordereau' && (
            <Mosaique>
              <Bloc titre="Bordereau La Poste" teinte="orange" large>
                <p className="rig-eg-note">
                  Le bordereau du {jour.split('-').reverse().join('/')} : les lettres avec accusé de réception émises ce jour-là
                  {cochees.length > 0 ? `, ${cochees.filter((l) => l.type === 'LRAR').length} cochée(s) seulement` : ', toutes (cochez des lignes pour n\'en garder que certaines)'}.
                </p>
                <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={bordereau}>Éditer le bordereau</button>
              </Bloc>
            </Mosaique>
          )}
          {geste === 'retour' && (
            <Mosaique>
              <Bloc titre="Retour d'un pli" teinte="orange" large>
                <div className="rig-bloc__champs">
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Numéro du recommandé (scanné)</span>
                    <input className="rig-saisie-champ__saisie" aria-label="Numéro du recommandé" placeholder="2C 034 739 9335 0" value={numeros}
                           onChange={(e) => setNumeros(e.target.value)} />
                  </label>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Modalité de retour</span>
                    <select className="rig-saisie-champ__saisie" aria-label="Modalité de retour" value={retour.modalite}
                            onChange={(e) => saisirRetour('modalite', e.target.value)}>
                      {MODALITES.map((m) => <option key={m} value={m}>{m}</option>)}
                    </select>
                  </label>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Date de réception</span>
                    <input className="rig-saisie-champ__saisie" type="date" aria-label="Date de réception" value={retour.date} disabled={retour.sansDate}
                           onChange={(e) => saisirRetour('date', e.target.value)} />
                    {champ('Retour › Date de réception')}
                  </label>
                  <label className="rig-eg-case">
                    <input type="checkbox" aria-label="Date non renseignée" checked={retour.sansDate}
                           onChange={(e) => saisirRetour('sansDate', e.target.checked)} />
                    <span>Date non renseignée</span>
                  </label>
                  <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void enregistrerRetour()}>Enregistrer le retour</button>
                </div>
              </Bloc>
            </Mosaique>
          )}
          {geste === 'npai' && (
            <Mosaique>
              <Bloc titre="Courrier revenu (NPAI)" teinte="orange" large>
                <div className="rig-bloc__champs">
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">N° de demande ou de recommandé du courrier revenu</span>
                    <input className="rig-saisie-champ__saisie" aria-label="Courrier revenu" placeholder="D2635400001" value={courrier}
                           onChange={(e) => setCourrier(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') flasher() }} />
                  </label>
                  <button type="button" className="rig-bouton" onClick={flasher}>Rechercher</button>
                </div>
                {revenu && revenu.mode !== 'serveur' && <p className="rig-eg-note" role="alert">{revenu.message}</p>}
              </Bloc>
              {revenu?.courrier && (
                <Bloc titre="Ce que dit le courrier" teinte="ardoise" sujet="Courrier" large>
                  <p style={{ whiteSpace: 'pre-line', margin: 0 }}>{revenu.courrier.formalite}</p>
                  {revenu.courrier.dossier && <p style={{ margin: 0 }}>{revenu.courrier.dossier}{revenu.courrier.siege ? ` · siège : ${revenu.courrier.siege}` : ''}</p>}
                  {(revenu.courrier.dejaTraite ?? revenu.courrier.sansAction) && (
                    <p className="rig-eg-note" role="note"><PointEtat teinte="rouge">Aucune action</PointEtat>{' '}{revenu.courrier.dejaTraite ?? revenu.courrier.sansAction}</p>
                  )}
                  <div className="rig-lettres__gestes">
                    {revenu.courrier.actions.map((a) => (
                      <button key={a} type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void traiter(a)}>
                        {ACTIONS_NPAI[a] ?? a}
                      </button>
                    ))}
                  </div>
                </Bloc>
              )}
            </Mosaique>
          )}
        </section>

        <Annonce texte={annonce} />
        <TableauEditionsGeste editions={editions} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col /><col style={{ width: '18%' }} /><col style={{ width: '16%' }} /><col style={{ width: '14%' }} /><col style={{ width: '18%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affichees.length === 0} />
                <th>Destinataire</th>
                <th>N° de recommandé</th>
                <th>Demande</th>
                <th>Imprimé</th>
                <th>Retour</th>
              </tr>
            </thead>
            <tbody>
              {affichees.map((l) => {
                const cle = String(l.idEdition)
                const cochee = selection.estCochee(cle)
                return (
                  <tr key={cle} className={cochee ? 'rig-lm-cochee' : undefined}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)} libelle={`Cocher le recommandé ${l.numero}`} />
                    <CelluleIdentite nom={l.destinataire} titre={`${l.destinataire} · ${l.adresse}`}
                                     objet={<>{l.type === 'LRAR' ? 'avec AR' : 'simple'}{' · '}<span>{l.adresse}</span></>} />
                    <td className="rig-table__mono">{numeroLisible(l.numero)}</td>
                    <td className="rig-table__mono" title={l.processus}>{l.demande}{l.processus ? ` · ${l.processus}` : ''}</td>
                    <td><PointEtat teinte={l.produite ? 'vert' : 'orange'}>{l.produite ? 'produit' : l.phase}</PointEtat></td>
                    <td>{l.retour
                      ? <PointEtat teinte={l.retour.startsWith('Reçu') ? 'vert' : 'rouge'}>{`${l.retour} ${l.dateRetour ? new Date(l.dateRetour).toLocaleDateString('fr-FR') : ''}`.trim()}</PointEtat>
                      : <span className="rig-table__sans">sans retour</span>}</td>
                  </tr>
                )
              })}
              {vue && lettres.length === 0 && (
                <tr><td colSpan={6} className="rig-table__vide">Aucune lettre recommandée ce jour-là.</td></tr>
              )}
              {lettres.length > 0 && affichees.length === 0 && (
                <tr><td colSpan={6} className="rig-table__vide">{`Aucune des ${lettres.length} lettres ne contient « ${rapide.trim()} ».`}</td></tr>
              )}
            </tbody>
          </table>
        </div>

        <PiedListe aide="Cochez des lignes pour les mettre seules au bordereau.">
          <span><b>{affichees.length}</b>{' lettre(s) affichée(s)'}</span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

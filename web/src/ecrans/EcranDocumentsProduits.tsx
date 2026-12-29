// Ecran PROC_DOCUMENTS_PRODUITS « Documents produits » : ecran NEUF de la V3, « a maquetter » (plan-78e3a1ea, lot 12, 20/12/2026 ; mode d'emploi :
// docs/reconstruction/editions-suivi.md). SED-003 : suivre, reediter, supprimer ou restaurer un document deja produit -- la « File des éditions »
// de RIG v2 (PROC_POOLEDITION) ; SED-013 : afficher le document produit (un PDF ou une image) et en faire pivoter les pages.
//
// A GAUCHE, les criteres de la File des editions (numero, libelle, destinataire, dates de creation, « Uniquement mes éditions », « Inclure les
// supprimées »). A DROITE, les documents produits, les plus recents d'abord ; la ligne choisie porte les gestes de RIG v2 -- « Voir le document »,
// « Rééditer » (simple réémission, régénération du document ou des données, l'ancienne gardée ou supprimée), « Supprimer » (grise avec le motif
// de RIG v2), « Restaurer » pour une supprimee. Les lignes COCHEES se suppriment ou se restaurent ensemble : un geste par edition, chacune jugee
// par le serveur comme seule (la File des editions de RIG v2 le fait une a une). Le document s'ouvre dessous, dans la zone document de la
// visionneuse (VisionneuseDocument), qui en fait pivoter les pages.
//
// Le SERVEUR decide de tout (Pont/EcranDocumentsProduits.cs, routes /socle/greffes/{greffe}/editions/suivi) : aucune regle n'est recopiee ici.
// fix-ok: troisieme retouche sur cause mesuree le 21/12/2026 -- web/src/regles.test.ts (« chaque liste en tableau se filtre et se coche en
// entier ») exige <EnteteCase>, <CelluleCase> et useSelectionListe sur toute table rig-lm-table ; la ligne cliquee garde ses gestes.
// fix-ok: lot 14 (SED-008), le courriel de chaque document ajoute en plusieurs retouches (types, colonne « Courriel », panneau et ses trois
// gestes) ; la derniere sur cause vue a l'ecran (bureau cache, 21/12/2026) : le compte rendu d'un geste restait affiche sous un autre document.

//
// UNE SAISIE COMMENCEE NE SE PERD PAS (plan-faba250a, lot 9, 22/12/2026) : la reedition preparee et l'adresse du courriel, rangees par document,
// reviennent apres la fermeture du programme avec les criteres et le document choisi. Rien n'est reedite ni envoye a la reprise.

import { useEffect, useState } from 'react'
import { useBrouillon, useOublierBrouillon, useRepere } from '../brouillons'
import { avecChamp } from './guichet/saisie'
import { appeler } from '../pont'
import {
  CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, PiedListe, PointEtat, normaliser, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { VisionneuseDocument, type DocumentVisionneuse } from '../plan/Visionneuse'
import { Annonce, type CompteRendu, type DocumentFicheVue, type ResultatGesteVue } from './formes/commun'
import { Intitule } from '../composants/Vignette'

/** Un document produit (Contrats/Socle/EditionsSuivi.cs, DocumentProduit). */
export interface DocumentProduitVue {
  idEdition: number
  demande: string
  libelle: string
  destinataire: string
  phase: string
  etat: string
  creee: string | null
  emise: string | null
  utilisateur: string
  reedition: string
  idReeditee: number | null
  idReeditrice: number | null
  pages: number | null
  type: string
  supprimee: boolean
  auteurSuppression: string | null
  dateSuppression: string | null
  motifNonSupprimable: string | null
  /** L'envoi du document par courriel (SED-008, lot 14) ; absent ou null pour une supprimee. */
  courriel?: CourrielDuDocumentVue | null
}

/** Le courriel d'un document (Contrats/Socle/EnvoiDocuments.cs, CourrielDuDocument) : son etat et le motif de chacun de ses trois gestes
 * (null : le geste se fait), decides par le serveur avec les regles memes des gestes. */
export interface CourrielDuDocumentVue {
  etat: 'aucun' | 'a-envoyer' | 'envoye' | 'erreur' | 'annule'
  libelle: string
  erreur: string | null
  envoyeLe: string | null
  destinataires: string | null
  motifNonEnvoyable: string | null
  motifNonRelancable: string | null
  motifNonAnnulable: string | null
}

/** La question de RIG v2 avant d'annuler un envoi (MessagesEnvoiDocuments.QuestionAnnuler, OPE_POOL.cs:700-701). */
export const QUESTION_ANNULER = 'Annuler définitivement l\'envoi de ce courriel ? Il sera retiré de la file d\'expédition et ne pourra plus être renvoyé.'

/** La teinte de l'etat du courriel (OPE_POOL.GetItem) : en file orange, en erreur rouge, annule gris, parti vert. */
export function teinteCourriel(c: CourrielDuDocumentVue): Teinte {
  if (c.etat === 'erreur') return 'rouge'
  if (c.etat === 'a-envoyer') return 'orange'
  if (c.etat === 'annule') return 'gris'
  return 'vert'
}

/** Ce que le pont rend (Pont/EcranDocumentsProduits.cs, VueDocumentsProduits). */
export interface VueDocumentsProduits { mode: ModeLecture; message: string | null; documents: DocumentProduitVue[]; total: number }

/** Le document ouvert (VueDocumentProduit). */
export interface VueDocumentProduit { mode: 'document' | 'word' | 'erreur'; message: string | null; document: DocumentFicheVue | null; pages: number }

/** Les criteres de l'ecran (CriteresDocumentsVue). */
interface Criteres { numero: string; libelle: string; destinataire: string; du: string; au: string; mesEditions: boolean; avecSupprimees: boolean }
const SANS_CRITERE: Criteres = { numero: '', libelle: '', destinataire: '', du: '', au: '', mesEditions: false, avecSupprimees: false }

/** Les reprises de PoolEditionProprietes (ModesReedition du contrat). */
export const REPRISES: { mode: string; libelle: string }[] = [
  { mode: 'simple', libelle: 'Simple réémission' },
  { mode: 'document', libelle: 'Régénération du document' },
  { mode: 'donnees', libelle: 'Régénération des données' },
]

/** Une date de la base en jj/mm/aaaa ; vide sans date. */
export function date(iso: string | null): string {
  return iso ? new Date(iso).toLocaleDateString('fr-FR') : ''
}

/** La cle d'une ligne : une supprimee garde l'identifiant qu'elle avait, d'ou le prefixe. */
const cle = (d: DocumentProduitVue) => `${d.supprimee ? 's' : 'e'}${d.idEdition}`

/** La teinte de l'etat : emise en vert, en erreur en rouge, en cours ou en attente en orange, supprimee en rouge. */
function teinte(d: DocumentProduitVue): Teinte {
  if (d.supprimee || d.phase.endsWith('Z')) return 'rouge'
  if (d.phase.endsWith('T')) return 'orange'
  return d.phase === 'E' ? 'vert' : 'bleu'
}

export function EcranDocumentsProduits() {
  const [criteres, setCriteres] = useRepere<Criteres>('critères', SANS_CRITERE)
  const [cherches, setCherches] = useRepere<Criteres>('critères cherchés', SANS_CRITERE)
  const [vue, setVue] = useState<VueDocumentsProduits | null>(null)
  const [relire, setRelire] = useState(0)
  const [choisi, setChoisi] = useRepere<number | null>('document choisi', null)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  // Ce que l'agent remplit pour le document choisi : les seuls champs changes.
  const [reedition, setReedition] = useBrouillon<{ mode?: string; remplacer?: boolean }>(`réédition ${choisi}`, {})
  const [envoiSaisi, setEnvoiSaisi] = useBrouillon<{ adresse?: string }>(`courriel ${choisi}`, {})
  const oublier = useOublierBrouillon()
  const [volet, setVolet] = useRepere('volet de réédition', false)
  const commence = Object.keys(reedition).length > 0 || envoiSaisi.adresse !== undefined
  const reprise = { mode: 'simple', remplacer: false, ...reedition }
  const [confirmer, setConfirmer] = useState(false)
  const [ouvert, setOuvert] = useState<{ id: number; document: DocumentVisionneuse } | null>(null)
  const [rapide, setRapide] = useState('')
  const [confirmerAnnulation, setConfirmerAnnulation] = useState(false)

  useEffect(() => {
    let perime = false
    void appeler<VueDocumentsProduits>('EcranDocumentsProduits.Lire', cherches).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [cherches, relire])

  const documents = vue?.documents ?? []
  const cherche = normaliser(rapide.trim())
  const affiches = cherche === '' ? documents
    : documents.filter((d) => normaliser(`${d.libelle} ${d.destinataire} ${d.demande} ${d.idEdition}`).includes(cherche))
  const ligne = documents.find((d) => d.idEdition === choisi) ?? null
  const destinataires = ligne?.courriel?.destinataires ?? ''
  const adresse = envoiSaisi.adresse ?? destinataires
  const selection = useSelectionListe(affiches.map(cle))
  const cochees = affiches.filter((d) => selection.estCochee(cle(d)))
  const [confirmerLot, setConfirmerLot] = useState(false)

  /** Ouvre le document de l'edition <id> dans la visionneuse (son motif s'il ne s'affiche pas). */
  async function ouvrir(id: number, titre: string) {
    const v = await appeler<VueDocumentProduit>('EcranDocumentsProduits.Document', id)
    const page = v.mode === 'document' ? v.document?.pages[0] : undefined
    if (page && v.document) setOuvert({ id, document: { titre, type: v.document.type, contenu: page, pages: v.pages, origine: `Édition n° ${id}` } })
    else { setOuvert(null); setAnnonce(v.mode === 'word' ? v.message : { refus: v.message ?? 'Le document ne s\'affiche pas.' }) }
  }
  /** « Voir le document » : le compte rendu d'un document ouvert avant ne reste pas affiché. */
  const voir = (d: DocumentProduitVue) => { setAnnonce(null); void ouvrir(d.idEdition, d.libelle) }

  /** Joue un geste par le pont : son message ou son refus, puis la liste relue. */
  async function jouer(geste: { action: string; id: number; modeReprise?: string; remplacer?: boolean; page?: number; angle?: number; adresse?: string | null }) {
    setEnvoi(true)
    setAnnonce(null)
    try {
      const r = await appeler<ResultatGesteVue>('EcranDocumentsProduits.Agir', geste)
      setAnnonce(r.fait ? (r.avertissement ? { aVerifier: r.message } : r.message) : { refus: r.message })
      if (r.fait) setRelire((n) => n + 1)
      return r
    } catch {
      setAnnonce({ refus: 'Le pont n\'a pas répondu : rien n\'est enregistré.' })
      return null
    } finally {
      setEnvoi(false)
    }
  }

  /** Les lignes cochees, une par une : chacune son geste, son refus eventuel au mot pres ; puis la liste relue. */
  async function enLot(action: 'supprimer' | 'restaurer', lignes: DocumentProduitVue[]) {
    setConfirmerLot(false)
    setEnvoi(true)
    setAnnonce(null)
    const faits: string[] = [], refus: string[] = []
    for (const d of lignes) {
      try {
        const r = await appeler<ResultatGesteVue>('EcranDocumentsProduits.Agir', { action, id: d.idEdition })
        if (r.fait) {
          faits.push(r.message)
          if (action === 'supprimer') { oublier(`réédition ${d.idEdition}`); oublier(`courriel ${d.idEdition}`) }
        } else refus.push(`${d.libelle} (n° ${d.idEdition}) : ${r.message}`)
      } catch {
        refus.push(`${d.libelle} (n° ${d.idEdition}) : le pont n'a pas répondu, rien n'est enregistré.`)
      }
    }
    setEnvoi(false)
    const bilan = `${faits.length} édition(s) ${action === 'supprimer' ? 'supprimée(s)' : 'restaurée(s)'}.`
    setAnnonce(refus.length === 0 ? bilan : { refus: `${bilan} ${refus.join(' ')}` })
    if (faits.length > 0) setRelire((n) => n + 1)
  }
  const cocheesActives = cochees.filter((d) => !d.supprimee), cocheesSupprimees = cochees.filter((d) => d.supprimee)

  const reediter = async () => {
    if (!ligne) return
    const r = await jouer({ action: 'reediter', id: ligne.idEdition, modeReprise: reprise.mode, remplacer: reprise.remplacer })
    if (r?.fait) { setReedition({}); setVolet(false); setChoisi(Number(r.ids?.[0] ?? ligne.idEdition)) }
  }
  const supprimer = async () => {
    if (!ligne) return
    setConfirmer(false)
    const r = await jouer({ action: 'supprimer', id: ligne.idEdition })
    if (!r?.fait) return
    setReedition({})
    setEnvoiSaisi({})
    if (ouvert?.id === ligne.idEdition) setOuvert(null)
  }
  const restaurer = async () => {
    if (!ligne) return
    const r = await jouer({ action: 'restaurer', id: ligne.idEdition })
    if (r?.fait) setChoisi(Number(r.ids?.[0] ?? ligne.idEdition))
  }
  /** Les gestes du courriel (SED-008) : l'adresse saisie part si elle differe de celle du document, sinon le serveur garde la sienne. */
  const courriel = async (action: 'courriel-envoyer' | 'courriel-relancer' | 'courriel-annuler') => {
    if (!ligne) return
    setConfirmerAnnulation(false)
    const saisie = adresse.trim()
    const changee = saisie !== '' && saisie !== destinataires.trim()
    const r = await jouer(action === 'courriel-annuler' ? { action, id: ligne.idEdition } : { action, id: ligne.idEdition, adresse: changee ? saisie : null })
    if (r?.fait && action !== 'courriel-annuler') setEnvoiSaisi((apres) => (apres === envoiSaisi ? {} : apres))
  }
  const choisir = (d: DocumentProduitVue) => {
    // Le compte rendu d'un geste parle de SON document : il ne reste pas sous un autre (vu a l'ecran, lot 14).
    if (d.idEdition !== choisi) setAnnonce(null)
    setChoisi(d.idEdition)
    setConfirmer(false)
    setConfirmerAnnulation(false)
  }
  const pivoter = async (page: number, angle: number) => {
    if (!ouvert) return
    const r = await jouer({ action: 'pivoter', id: ouvert.id, page, angle })
    if (r?.fait) await ouvrir(ouvert.id, ouvert.document.titre)
  }
  const champ = (cle: keyof Criteres, libelle: string, type = 'text') => (
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      <input className="rig-saisie-champ__saisie" type={type} aria-label={libelle} value={criteres[cle] as string}
             onChange={(e) => setCriteres({ ...criteres, [cle]: e.target.value })}
             onKeyDown={(e) => { if (e.key === 'Enter') setCherches(criteres) }} />
    </label>
  )
  const bascule = (cle: 'mesEditions' | 'avecSupprimees', libelle: string) => (
    <button type="button" className={`rig-bascule${criteres[cle] ? ' rig-bascule--actif' : ''}`} aria-pressed={criteres[cle]}
            onClick={() => { const c = { ...criteres, [cle]: !criteres[cle] }; setCriteres(c); setCherches(c) }}>
      <span className="rig-bascule__temoin"></span>
      <span>{libelle}</span>
    </button>
  )

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">
      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Documents produits</Intitule>
        {champ('numero', 'Dossier, demande ou n° d\'édition')}
        {champ('libelle', 'Libellé')}
        {champ('destinataire', 'Destinataire ou courriel')}
        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Date de création</Intitule>
          {champ('du', 'Du', 'date')}
          {champ('au', 'Au', 'date')}
        </div>
        <div className="rig-criteres__bloc">
          {bascule('mesEditions', 'Uniquement mes éditions')}
          {bascule('avecSupprimees', 'Inclure les supprimées')}
        </div>
        <div style={{ display: 'flex', gap: 'var(--rig-esp-2)' }}>
          <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => setCherches(criteres)}>Rechercher</button>
          <button type="button" className="rig-bouton" onClick={() => { setCriteres(SANS_CRITERE); setCherches(SANS_CRITERE) }}>Effacer</button>
        </div>
      </aside>

      <ListeModerne etiquette="Documents produits">
        <EnteteListe titre="Documents produits"
                     synthese={vue && <>{vue.total}{' document(s)'}{vue.total > documents.length && <>{' · '}{documents.length}{' affichés'}</>}</>}
                     filtre={{ valeur: rapide, changer: setRapide, indication: 'Chercher un document, un destinataire…', valider: () => {} }} />
        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Documents produits" />}

        <section className="rig-panneau" aria-label="Document choisi" style={{ padding: 'var(--rig-esp-3)', display: 'grid', gap: 'var(--rig-esp-2)' }}>
          {ligne ? (
            <>
              <div><b>{ligne.libelle}</b>{' — '}{ligne.destinataire || 'document interne'}{' · n° '}{ligne.idEdition}</div>
              <div style={{ display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap' }}>
                {!ligne.supprimee && (
                  <>
                    <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => voir(ligne)}>Voir le document</button>
                    <button type="button" className="rig-bouton" disabled={envoi} aria-expanded={volet}
                            onClick={() => setVolet(!volet)}>Rééditer…</button>
                    <button type="button" className="rig-bouton" disabled={envoi || ligne.motifNonSupprimable !== null}
                            title={ligne.motifNonSupprimable ?? 'Supprimer une édition'} onClick={() => setConfirmer(true)}>Supprimer</button>
                  </>
                )}
                {ligne.supprimee && (
                  <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void restaurer()}>Restaurer</button>
                )}
              </div>
              {!ligne.supprimee && ligne.motifNonSupprimable && <p className="rig-eg-note" role="note">{ligne.motifNonSupprimable}</p>}
              {confirmer && (
                <div role="alertdialog" aria-label="Confirmer la suppression" style={{ display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center', flexWrap: 'wrap' }}>
                  <span>{`Etes-vous sûr de vouloir supprimer l'édition ${ligne.libelle} ?`}</span>
                  <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void supprimer()}>Oui, supprimer</button>
                  <button type="button" className="rig-bouton" onClick={() => setConfirmer(false)}>Non</button>
                </div>
              )}
              {volet && !ligne.supprimee && (
                <div role="group" aria-label="Rééditer" style={{ display: 'flex', gap: 'var(--rig-esp-3)', flexWrap: 'wrap', alignItems: 'center' }}>
                  <div role="radiogroup" aria-label="Reprise" style={{ display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap' }}>
                    {REPRISES.map((r) => (
                      <button key={r.mode} type="button" role="radio" aria-checked={reprise.mode === r.mode}
                              className={`rig-bascule${reprise.mode === r.mode ? ' rig-bascule--actif' : ''}`} onClick={() => setReedition((s) => avecChamp(s, 'mode', r.mode, 'simple'))}>
                        <span className="rig-bascule__temoin"></span><span>{r.libelle}</span>
                      </button>
                    ))}
                  </div>
                  <label style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
                    <input type="checkbox" checked={reprise.remplacer} onChange={(e) => { const oui = e.target.checked; setReedition((s) => avecChamp(s, 'remplacer', oui, false)) }} />
                    Supprimer l'ancienne édition
                  </label>
                  <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void reediter()}>Rééditer</button>
                </div>
              )}
              {!ligne.supprimee && ligne.courriel && (
                <div role="group" aria-label="Courriel du document" style={{ display: 'grid', gap: 'var(--rig-esp-2)' }}>
                  <div style={{ display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center', flexWrap: 'wrap' }}>
                    <Intitule balise="span" className="rig-kicker">Courriel</Intitule>
                    {ligne.courriel.libelle
                      ? <PointEtat teinte={teinteCourriel(ligne.courriel)}>{ligne.courriel.libelle}</PointEtat>
                      : <span className="rig-eg-note">Aucun courriel envoyé pour ce document.</span>}
                  </div>
                  <div style={{ display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'flex-end', flexWrap: 'wrap' }}>
                    <label className="rig-saisie-champ" style={{ minWidth: 260, flex: '1 1 260px' }}>
                      <span className="rig-saisie-champ__libelle">Adresse du destinataire</span>
                      <input className="rig-saisie-champ__saisie" aria-label="Adresse du destinataire" value={adresse} placeholder="nom@domaine.fr ; ou une liste de diffusion"
                             onChange={(e) => { const v = e.target.value; setEnvoiSaisi((s) => avecChamp(s, 'adresse', v, destinataires)) }} />
                    </label>
                    <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi || ligne.courriel.motifNonEnvoyable !== null}
                            title={ligne.courriel.motifNonEnvoyable ?? 'Envoyer le document produit par courriel, maintenant'}
                            onClick={() => void courriel('courriel-envoyer')}>Envoyer par courriel</button>
                    <button type="button" className="rig-bouton" disabled={envoi || ligne.courriel.motifNonRelancable !== null}
                            title={ligne.courriel.motifNonRelancable ?? 'Renvoyer le courriel en erreur, à l\'adresse saisie'}
                            onClick={() => void courriel('courriel-relancer')}>Relancer l'envoi</button>
                    <button type="button" className="rig-bouton" disabled={envoi || ligne.courriel.motifNonAnnulable !== null}
                            title={ligne.courriel.motifNonAnnulable ?? 'Retirer le courriel de la file d\'expédition'}
                            onClick={() => setConfirmerAnnulation(true)}>Annuler l'envoi</button>
                  </div>
                  {ligne.courriel.etat === 'erreur' && ligne.courriel.motifNonRelancable === null && (
                    <p className="rig-eg-note" role="note">Corrigez l'adresse si besoin, puis « Relancer l'envoi » : le courriel repart aussitôt.</p>
                  )}
                  {confirmerAnnulation && (
                    <div role="alertdialog" aria-label="Confirmer l'annulation de l'envoi" style={{ display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center', flexWrap: 'wrap' }}>
                      <span>{QUESTION_ANNULER}</span>
                      <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void courriel('courriel-annuler')}>Oui, annuler l'envoi</button>
                      <button type="button" className="rig-bouton" onClick={() => setConfirmerAnnulation(false)}>Non</button>
                    </div>
                  )}
                </div>
              )}
            </>
          ) : (
            <span className="rig-eg-note" role={vue && commence ? 'status' : undefined}>
              {vue && commence ? `Le document n° ${choisi} n’est pas dans cette liste, votre saisie l’attend. Changez les critères, ou choisissez-en un autre.`
                : 'Choisissez un document dans la liste.'}
            </span>
          )}
        </section>

        {cochees.length > 0 && (
          <section className="rig-panneau" aria-label="Lignes cochées" style={{ padding: 'var(--rig-esp-3)', display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center', flexWrap: 'wrap' }}>
            <b>{cochees.length}{' ligne(s) cochée(s)'}</b>
            {cocheesActives.length > 0 && (
              <button type="button" className="rig-bouton" disabled={envoi} onClick={() => setConfirmerLot(true)}>{`Supprimer les ${cocheesActives.length} éditions`}</button>
            )}
            {cocheesSupprimees.length > 0 && (
              <button type="button" className="rig-bouton" disabled={envoi} onClick={() => void enLot('restaurer', cocheesSupprimees)}>{`Restaurer les ${cocheesSupprimees.length} éditions`}</button>
            )}
            {confirmerLot && (
              <span role="alertdialog" aria-label="Confirmer la suppression des lignes cochées" style={{ display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center' }}>
                <span>{`Etes-vous sûr de vouloir supprimer ces ${cocheesActives.length} éditions ?`}</span>
                <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void enLot('supprimer', cocheesActives)}>Oui, supprimer</button>
                <button type="button" className="rig-bouton" onClick={() => setConfirmerLot(false)}>Non</button>
              </span>
            )}
          </section>
        )}

        <Annonce texte={annonce} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup><col style={{ width: 34 }} /><col /><col style={{ width: '13%' }} /><col style={{ width: '16%' }} /><col style={{ width: '18%' }} /><col style={{ width: '10%' }} /><col style={{ width: '12%' }} /></colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affiches.length === 0} />
                <th>Document</th><th>Demande</th><th>État</th><th>Courriel</th><th>Créé le</th><th>Réédition</th>
              </tr>
            </thead>
            <tbody>
              {affiches.map((d) => (
                <tr key={cle(d)} aria-selected={d.idEdition === choisi}
                    className={d.idEdition === choisi ? 'rig-lm-cochee' : undefined} style={{ cursor: 'pointer' }}
                    onClick={() => choisir(d)}
                    onDoubleClick={() => { if (!d.supprimee) voir(d) }}>
                  <CelluleCase cochee={selection.estCochee(cle(d))} basculer={(plage) => selection.basculer(cle(d), plage)} libelle={`Cocher l'édition ${d.idEdition}`} />
                  <CelluleIdentite nom={d.libelle} titre={`${d.libelle} · ${d.destinataire}`}
                                   objet={<>{d.destinataire || 'document interne'}{d.pages ? ` · ${d.pages} page(s)` : ''}</>} />
                  <td className="rig-table__mono">{d.demande}</td>
                  <td><PointEtat teinte={teinte(d)}>{d.supprimee ? `Supprimée le ${date(d.dateSuppression)}${d.auteurSuppression ? ` par ${d.auteurSuppression}` : ''}` : d.etat}</PointEtat></td>
                  <td title={d.courriel?.erreur ?? undefined}>{d.courriel?.libelle ? <PointEtat teinte={teinteCourriel(d.courriel)}>{d.courriel.libelle}</PointEtat> : ''}</td>
                  <td>{date(d.creee)}</td>
                  <td>{d.reedition}</td>
                </tr>
              ))}
              {vue && documents.length === 0 && (
                <tr><td colSpan={7} className="rig-table__vide">Aucun document produit ne répond à ces critères.</td></tr>
              )}
              {documents.length > 0 && affiches.length === 0 && (
                <tr><td colSpan={7} className="rig-table__vide">{`Aucun des ${documents.length} documents ne contient « ${rapide.trim()} ».`}</td></tr>
              )}
            </tbody>
          </table>
        </div>

        {ouvert && (
          <section aria-label="Visionneuse" style={{ height: 'min(70vh, 640px)', minHeight: 320, marginTop: 'var(--rig-esp-3)' }}>
            <VisionneuseDocument document={ouvert.document} enCours={envoi} pivoter={(page, angle) => void pivoter(page, angle)} fermer={() => setOuvert(null)} />
          </section>
        )}

        <PiedListe aide="Un clic choisit le document, un double-clic l'ouvre ; les lignes cochées se suppriment ou se restaurent ensemble.">
          <span><b>{affiches.length}</b>{' document(s) affiché(s)'}</span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

// Ecran PROC_IMPRESSIONS « Impressions » : ecran NEUF de la V3, « a maquetter » (plan-78e3a1ea, lot 13, 21/12/2026 ; mode d'emploi :
// docs/reconstruction/editions-impression.md). Quatre parties, chacune derriere la fonction de RIG v2 de l'ecran qu'elle reprend :
//   - « Files »        SED-004 : accumuler des documents dans une file differee, puis l'imprimer EN UNE FOIS (PROC_EDT_DIFF) ;
//   - « Lots »         SED-005 : les groupes d'impression de chaque lot, leur etat, leurs travaux, et la relance (PROC_RELANCELOT) ;
//   - « Imprimantes »  SED-006 : les imprimantes du greffe et les noms que les documents utilisent, a declarer (PROC_IMP_WIN) ;
//   - « En attente »   SED-007 : mes impressions retenues sur l'imprimante partagee, a liberer (PROC_PAPERCUT).
// EN TETE, les quatre parties (onglets) et la saisie de la partie ouverte, toujours visibles ; DESSOUS, sa liste : la ligne cliquee porte ses
// gestes, les lignes cochees partent ensemble (un geste serveur par ligne, ou par imprimante pour les impressions retenues).
//
// Le SERVEUR decide de tout (Pont/EcranImpressions.cs, routes /socle/greffes/{greffe}/impression/...) : aucune regle n'est recopiee ici. En
// developpement, l'imprimante est SIMULEE (un PDF ecrit par envoi) : le message du serveur le dit.

//
// UNE SAISIE COMMENCEE NE SE PERD PAS (plan-faba250a, lot 9, 22/12/2026) : la mise en file, la declaration d'une imprimante et l'imprimante
// choisie pour une file reviennent apres la fermeture du programme. Rien ne s'imprime a la reprise.

import { useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { avecChamp } from './guichet/saisie'
import {
  CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, PiedListe, PointEtat, normaliser, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Annonce, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { Intitule } from '../composants/Vignette'

// ---- Ce que le pont rend (Contrats/Socle/Impression.cs, Pont/EcranImpressions.cs).
export interface DocumentEnFileVue { idEdition: number; libelle: string; destinataire: string; exemplaires: number | null; imprimer: boolean; produit: boolean; phase: string }
export interface FileVue { groupe: string; lot: string; imprimante: string; ouverte: string | null; documents: number; nePasImprimer: number; detail: DocumentEnFileVue[] }
export interface FilesVue { files: FileVue[]; lotsDifferes: string[]; imprimantes: string[] }
export interface GroupeVue {
  groupe: string; lot: string; imprimante: string; phase: string; etat: string; debut: string | null; fin: string | null
  editions: number; imprimees: number; relancable: boolean; motif: string | null
}
export interface LotVue { nom: string; direct: boolean; actif: boolean; imprimante: string; erreurs: number; groupes: GroupeVue[] }
export interface TravailVue { id: number; titre: string; imprimante: string; soumis: string; fin: string | null; statut: string; fichiers: number; pages: number; raison: string | null; utilisateur: string; sortie: string | null }
export interface LotsVue { lots: LotVue[]; erreurs: number; travaux: TravailVue[] }
export interface ImprimanteVue { nom: string; physique: string; typesPapier: string[]; reserveeAmitel: boolean; appels: number }
export interface NomADeclarerVue { nom: string; editions: number; groupes: number; lots: number }
export interface ImprimantesVue { imprimantes: ImprimanteVue[]; aDeclarer: NomADeclarerVue[] }
export interface RetenueVue { id: number; imprimante: string; titreLot: string; titre: string; retenue: string; documents: number; feuilles: number; imprimee: string | null; nePasImprimer: boolean }
export interface PartageeVue { physique: string; retenir: boolean; enAttente: number }
export interface AttenteVue { actif: boolean; motif: string | null; imprimantes: PartageeVue[]; impressions: RetenueVue[] }
export interface PartieVue<T> { mode: ModeLecture; message: string | null; valeur: T | null }
export interface VueImpressions {
  mode: ModeLecture; message: string | null
  files: PartieVue<FilesVue>; lots: PartieVue<LotsVue>; imprimantes: PartieVue<ImprimantesVue>; attente: PartieVue<AttenteVue>
}

type Partie = 'files' | 'lots' | 'imprimantes' | 'attente'
const PARTIES: { cle: Partie; libelle: string }[] = [
  { cle: 'files', libelle: 'Files' }, { cle: 'lots', libelle: 'Lots' }, { cle: 'imprimantes', libelle: 'Imprimantes' }, { cle: 'attente', libelle: 'En attente' },
]

/** Une date de la base en jj/mm/aaaa hh:mm ; vide sans date. */
export function dateHeure(iso: string | null): string {
  return iso ? new Date(iso).toLocaleString('fr-FR', { dateStyle: 'short', timeStyle: 'short' }) : ''
}

/** La teinte d'un groupe : emis en vert, en erreur en rouge, en cours ou pret en orange, ouvert en bleu. */
export function teinteGroupe(phase: string): Teinte {
  if (phase === 'E') return 'vert'
  if (phase.endsWith('Z')) return 'rouge'
  if (phase === 'P' || phase === 'PT') return 'orange'
  return 'bleu'
}

interface MiseEnFile { lot?: string; editions?: string }
interface Declaration { nom?: string; physique?: string; types?: string }

/** Une ligne de la partie « Lots » : un groupe et son lot. */
interface LigneGroupe { lot: LotVue; groupe: GroupeVue }

export function EcranImpressions() {
  const [vue, setVue] = useState<VueImpressions | null>(null)
  const [relire, setRelire] = useState(0)
  const [partie, setPartie] = useRepere<Partie>('partie', 'files')
  const [choisi, setChoisi] = useRepere<string | null>('ligne choisie', null)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [rapide, setRapide] = useState('')
  // Ce que l'agent remplit : les seuls champs changes.
  const [enFile, setEnFile] = useBrouillon<MiseEnFile>('mise en file', {})
  const [declaration, setDeclaration] = useBrouillon<Declaration>('déclaration', {})
  /** Le nom d'imprimante que « Modifier » ou « Déclarer » a pose dans la saisie : ses autres champs se lisent dans la base. */
  const [modifiee, setModifiee] = useRepere<string | null>('imprimante modifiée', null)
  /** L'imprimante choisie pour chaque file, par groupe. */
  const [choixFiles, setChoixFiles] = useBrouillon<Record<string, string>>('imprimante des files', {})
  const [parties, setParties] = useState(false)
  const [confirmer, setConfirmer] = useState<null | (() => void)>(null)

  useEffect(() => {
    let perime = false
    void appeler<VueImpressions>('EcranImpressions.Lire').then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [relire])

  // Une file imprimee ou videe entre-temps n'attend plus d'imprimante : l'agent l'apprend, et son choix est oublie.
  useEffect(() => {
    const lues = vue?.files.mode === 'serveur' ? vue.files.valeur?.files : undefined
    if (!lues) return
    const restent = Object.entries(choixFiles).filter(([groupe]) => lues.some((f) => f.groupe === groupe))
    if (restent.length === Object.keys(choixFiles).length) return
    setChoixFiles(Object.fromEntries(restent))
    setParties(true)
  }, [vue])   // eslint-disable-line react-hooks/exhaustive-deps

  const files = vue?.files.valeur?.files ?? []
  const lignesGroupes: LigneGroupe[] = (vue?.lots.valeur?.lots ?? []).flatMap((lot) => lot.groupes.map((groupe) => ({ lot, groupe })))
  const imprimantes = vue?.imprimantes.valeur?.imprimantes ?? []
  const aDeclarer = vue?.imprimantes.valeur?.aDeclarer ?? []
  const attente = vue?.attente.valeur ?? null
  const retenues = attente?.impressions ?? []
  const cherche = normaliser(rapide.trim())
  const garde = (texte: string) => cherche === '' || normaliser(texte).includes(cherche)

  const cles: string[] =
    partie === 'files' ? files.filter((f) => garde(`${f.lot} ${f.imprimante} ${f.detail.map((d) => d.libelle).join(' ')}`)).map((f) => f.groupe)
    : partie === 'lots' ? lignesGroupes.filter((l) => garde(`${l.lot.nom} ${l.groupe.etat} ${l.groupe.imprimante} ${l.groupe.motif ?? ''}`)).map((l) => l.groupe.groupe)
    : partie === 'imprimantes' ? [...imprimantes.map((i) => i.nom), ...aDeclarer.map((n) => n.nom)].filter(garde)
    : retenues.filter((r) => garde(`${r.titre} ${r.titreLot} ${r.imprimante}`)).map((r) => String(r.id))
  const selection = useSelectionListe(cles)
  const cochees = cles.filter((c) => selection.estCochee(c))
  const partieCourante = vue?.[partie]
  const aModifier = imprimantes.find((i) => i.nom === modifiee)
  const lue = { nom: modifiee ?? '', physique: aModifier?.physique ?? '', types: aModifier?.typesPapier.join(', ') ?? '' }
  const saisie = { ...lue, ...declaration }
  const declarer = (champ: keyof Declaration, v: string) => setDeclaration((d) => avecChamp(d, champ, v, lue[champ]))
  const lotsDifferes = vue?.files.valeur?.lotsDifferes ?? []
  const lotChoisi = lotsDifferes.includes(enFile.lot ?? '') ? enFile.lot! : ''

  /** Joue un geste par le pont : son message ou son refus, puis l'ecran relu. */
  async function jouer(geste: Record<string, unknown>): Promise<ResultatGesteVue | null> {
    setEnvoi(true)
    setAnnonce(null)
    try {
      const r = await appeler<ResultatGesteVue>('EcranImpressions.Agir', geste)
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

  /** Le geste fait efface ce qui a ete envoye ; refuse, ou change pendant l'envoi, il reste. */
  const mettreEnFile = async () => {
    const r = await jouer({ action: 'mettre-en-file', lot: lotChoisi, ids: (enFile.editions ?? '').split(/[\s,;]+/).filter(Boolean).map(Number) })
    if (r?.fait) setEnFile((apres) => (apres === enFile ? {} : apres))
  }
  const enregistrer = async () => {
    const r = await jouer({ action: 'declarer', nom: saisie.nom, physique: saisie.physique, typesPapier: saisie.types })
    if (r?.fait) { setDeclaration((apres) => (apres === declaration ? {} : apres)); setModifiee(null) }
  }
  const oublierChoix = (groupes: string[]) => setChoixFiles((c) => Object.fromEntries(Object.entries(c).filter(([g]) => !groupes.includes(g))))
  const imprimerFile = async (groupe: string, choix: string) => {
    const r = await jouer({ action: 'imprimer-file', groupe, imprimante: choix || null })
    if (r?.fait) oublierChoix([groupe])
  }

  /** Plusieurs gestes a la suite (les lignes cochees) : chacun juge seul par le serveur, le bilan dit les refus au mot pres. */
  async function enSerie(gestes: { libelle: string; geste: Record<string, unknown> }[]) {
    setEnvoi(true)
    setAnnonce(null)
    const faits: string[] = [], refus: string[] = []
    for (const g of gestes) {
      try {
        const r = await appeler<ResultatGesteVue>('EcranImpressions.Agir', g.geste)
        if (typeof g.geste.groupe === 'string' && r.fait) oublierChoix([g.geste.groupe])
        if (r.fait) faits.push(r.message); else refus.push(`${g.libelle} : ${r.message}`)
      } catch { refus.push(`${g.libelle} : le pont n'a pas répondu, rien n'est enregistré.`) }
    }
    setEnvoi(false)
    const bilan = faits.join(' ')
    setAnnonce(refus.length === 0 ? bilan : { refus: [bilan, ...refus].filter(Boolean).join(' ') })
    if (faits.length > 0) setRelire((n) => n + 1)
  }

  const changerPartie = (p: Partie) => { setPartie(p); setChoisi(null); setRapide(''); setConfirmer(null); setAnnonce(null); setParties(false) }
  const file = files.find((f) => f.groupe === choisi) ?? null
  const imprimantesDeFile = vue?.files.valeur?.imprimantes ?? []
  const choixDeFile = file && imprimantesDeFile.includes(choixFiles[file.groupe] ?? '') ? choixFiles[file.groupe]! : ''
  const ligneGroupe = lignesGroupes.find((l) => l.groupe.groupe === choisi) ?? null
  const imprimanteChoisie = imprimantes.find((i) => i.nom === choisi) ?? null
  const nomChoisi = aDeclarer.find((n) => n.nom === choisi) ?? null

  /** Liberer les impressions cochees : un geste par imprimante ; une impression deja sortie demande confirmation (RIG v2). */
  function liberer(confirme: boolean) {
    const choisies = retenues.filter((r) => cochees.includes(String(r.id)))
    if (!confirme && choisies.some((r) => r.imprimee)) { setConfirmer(() => () => liberer(true)); return }
    setConfirmer(null)
    const parImprimante = new Map<string, number[]>()
    for (const r of choisies) parImprimante.set(r.imprimante, [...(parImprimante.get(r.imprimante) ?? []), r.id])
    void enSerie([...parImprimante].map(([imp, ids]) => ({ libelle: imp, geste: { action: 'liberer', imprimante: imp, ids, reimprimer: confirme } })))
  }

  const compte = (p: Partie): string => {
    const v = vue?.[p]
    if (!v || v.mode !== 'serveur') return v ? '—' : '…'
    if (p === 'files') return String(files.length)
    if (p === 'lots') return vue?.lots.valeur?.erreurs ? `${vue.lots.valeur.erreurs} erreur(s)` : String(lignesGroupes.length)
    if (p === 'imprimantes') return aDeclarer.length > 0 ? `${aDeclarer.length} à déclarer` : String(imprimantes.length)
    return String(retenues.filter((r) => !r.imprimee && !r.nePasImprimer).length)
  }

  const champ = (libelle: string, valeur: string, changer: (v: string) => void, liste?: string) => (
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      <input className="rig-saisie-champ__saisie" aria-label={libelle} value={valeur} list={liste} onChange={(e) => changer(e.target.value)} />
    </label>
  )

  return (
    <div className="rig-proc__corps rig-proc__corps--simple" data-saisie-tenue="">
      <ListeModerne etiquette="Impressions">
        <EnteteListe titre={PARTIES.find((p) => p.cle === partie)!.libelle}
                     synthese={vue && <>{compte(partie)}</>}
                     filtre={{ valeur: rapide, changer: setRapide, indication: 'Chercher une file, un lot, une imprimante…', valider: () => {} }} />
        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Impressions" />}
        {partieCourante && partieCourante.mode !== 'serveur' && vue?.mode === 'serveur' && (
          <ProvenanceEcran mode={partieCourante.mode} message={partieCourante.message} quoi={PARTIES.find((p) => p.cle === partie)!.libelle} />
        )}
        {partie === 'attente' && attente && !attente.actif && <p className="rig-eg-note" role="note">{attente.motif}</p>}
        <div role="tablist" aria-label="Parties" style={{ display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap', margin: 'var(--rig-esp-2) 0' }}>
          {PARTIES.map((p) => (
            <button key={p.cle} type="button" role="tab" aria-selected={partie === p.cle}
                    className={`rig-bascule${partie === p.cle ? ' rig-bascule--actif' : ''}`} onClick={() => changerPartie(p.cle)}>
              <span className="rig-bascule__temoin"></span><span>{p.libelle}</span><span className="rig-eg-note">{compte(p.cle)}</span>
            </button>
          ))}
        </div>

        {partie === 'files' && vue?.files.valeur && (
          <div className="rig-panneau" style={{ padding: 'var(--rig-esp-3)', display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap', alignItems: 'end', marginBottom: 'var(--rig-esp-2)' }} role="group" aria-label="Mettre en file">
            <Intitule className="rig-kicker">Accumuler dans une file</Intitule>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">File</span>
              <select className="rig-saisie-champ__saisie" aria-label="File" value={lotChoisi} onChange={(e) => setEnFile((s) => avecChamp(s, 'lot', e.target.value, ''))}>
                <option value="">Choisir…</option>
                {lotsDifferes.map((l) => <option key={l} value={l}>{l}</option>)}
              </select>
            </label>
            {champ('N° d\'édition(s)', enFile.editions ?? '', (v) => setEnFile((s) => avecChamp(s, 'editions', v, '')))}
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi}
                    onClick={() => void mettreEnFile()}>
              Mettre en file
            </button>
          </div>
        )}

        {partie === 'imprimantes' && vue?.imprimantes.valeur && (
          <div className="rig-panneau" style={{ padding: 'var(--rig-esp-3)', display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap', alignItems: 'end', marginBottom: 'var(--rig-esp-2)' }} role="group" aria-label="Déclarer une imprimante">
            <Intitule className="rig-kicker">Déclarer ou rediriger</Intitule>
            <datalist id="rig-imp-noms">{aDeclarer.map((n) => <option key={n.nom} value={n.nom} />)}</datalist>
            {champ('Nom utilisé par les documents', saisie.nom, (v) => declarer('nom', v), 'rig-imp-noms')}
            {champ('Imprimante physique', saisie.physique, (v) => declarer('physique', v))}
            {champ('Types de papier', saisie.types, (v) => declarer('types', v))}
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi}
                    onClick={() => void enregistrer()}>
              Enregistrer
            </button>
          </div>
        )}

        {partie === 'attente' && attente?.actif && (
          <div className="rig-panneau" style={{ padding: 'var(--rig-esp-3)', display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap', alignItems: 'end', marginBottom: 'var(--rig-esp-2)' }} role="group" aria-label="Imprimantes partagées">
            <Intitule className="rig-kicker">Retenir mes impressions</Intitule>
            {attente.imprimantes.map((i) => (
              <button key={i.physique} type="button" className={`rig-bascule${i.retenir ? ' rig-bascule--actif' : ''}`} aria-pressed={i.retenir} disabled={envoi}
                      onClick={() => void jouer({ action: 'retenir', imprimante: i.physique, retenir: !i.retenir })}>
                <span className="rig-bascule__temoin"></span><span>{i.physique}</span>{i.enAttente > 0 && <span className="rig-eg-note">{i.enAttente} en attente</span>}
              </button>
            ))}
          </div>
        )}

        <section className="rig-panneau" aria-label="Ligne choisie" style={{ padding: 'var(--rig-esp-3)', display: 'grid', gap: 'var(--rig-esp-2)' }}>
          {partie === 'files' && file && (
            <>
              <div><b>{`File ${file.lot}`}</b>{` — ${file.documents} document(s), ouverte le ${dateHeure(file.ouverte)}`}</div>
              <ol style={{ margin: 0 }}>
                {file.detail.map((d) => (
                  <li key={d.idEdition} style={{ textDecoration: d.imprimer ? undefined : 'line-through' }}>
                    {`${d.libelle} — ${d.destinataire || 'document interne'}${d.exemplaires && d.exemplaires > 1 ? ` · ${d.exemplaires} exemplaires` : ''}${d.produit ? '' : ' · à produire'}`}
                  </li>
                ))}
              </ol>
              <div style={{ display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap', alignItems: 'end' }}>
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Imprimante</span>
                  <select className="rig-saisie-champ__saisie" aria-label="Imprimante" value={choixDeFile || file.imprimante}
                          onChange={(e) => { const v = e.target.value; if (v === '' || v === file.imprimante) oublierChoix([file.groupe]); else setChoixFiles((c) => ({ ...c, [file.groupe]: v })) }}>
                    <option value="">Choisir…</option>
                    {imprimantesDeFile.map((i) => <option key={i} value={i}>{i}</option>)}
                  </select>
                </label>
                <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi}
                        onClick={() => void imprimerFile(file.groupe, choixDeFile)}>
                  Imprimer la file en une fois
                </button>
              </div>
            </>
          )}
          {partie === 'lots' && ligneGroupe && (
            <>
              <div><b>{`Lot ${ligneGroupe.lot.nom}`}</b>{` — ${ligneGroupe.groupe.etat}, ${ligneGroupe.groupe.imprimees}/${ligneGroupe.groupe.editions} imprimée(s)`}</div>
              {ligneGroupe.groupe.motif && <p className="rig-eg-note" role="note">{ligneGroupe.groupe.motif}</p>}
              <div style={{ display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap' }}>
                <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi || !ligneGroupe.groupe.relancable}
                        onClick={() => void jouer({ action: 'relancer', groupe: ligneGroupe.groupe.groupe, tout: false })}>Imprimer</button>
                <button type="button" className="rig-bouton" disabled={envoi || !ligneGroupe.groupe.relancable}
                        onClick={() => void jouer({ action: 'relancer', groupe: ligneGroupe.groupe.groupe, tout: true })}>Tout réimprimer</button>
              </div>
            </>
          )}
          {partie === 'imprimantes' && (imprimanteChoisie || nomChoisi) && (
            <div style={{ display: 'flex', gap: 'var(--rig-esp-2)', flexWrap: 'wrap', alignItems: 'center' }}>
              <b>{choisi}</b>
              <button type="button" className="rig-bouton" disabled={envoi}
                      onClick={() => { setModifiee(choisi); setDeclaration({}) }}>
                {imprimanteChoisie ? 'Modifier' : 'Déclarer'}
              </button>
              {imprimanteChoisie && (
                <button type="button" className="rig-bouton" disabled={envoi} onClick={() => void jouer({ action: 'supprimer-imprimante', nom: imprimanteChoisie.nom })}>Supprimer</button>
              )}
            </div>
          )}
          {!choisi && <span className="rig-eg-note">Choisissez une ligne dans la liste.</span>}
        </section>

        {cochees.length > 0 && (
          <section className="rig-panneau" aria-label="Lignes cochées" style={{ padding: 'var(--rig-esp-3)', display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center', flexWrap: 'wrap' }}>
            <b>{cochees.length}{' ligne(s) cochée(s)'}</b>
            {partie === 'files' && (
              <button type="button" className="rig-bouton" disabled={envoi}
                      onClick={() => void enSerie(files.filter((f) => cochees.includes(f.groupe)).map((f) => ({ libelle: `File ${f.lot}`, geste: { action: 'imprimer-file', groupe: f.groupe } })))}>
                {`Imprimer les ${cochees.length} files`}
              </button>
            )}
            {partie === 'lots' && (
              <button type="button" className="rig-bouton" disabled={envoi}
                      onClick={() => void enSerie(lignesGroupes.filter((l) => cochees.includes(l.groupe.groupe)).map((l) => ({ libelle: `Lot ${l.lot.nom}`, geste: { action: 'relancer', groupe: l.groupe.groupe, tout: false } })))}>
                {`Relancer les ${cochees.length} groupes`}
              </button>
            )}
            {partie === 'attente' && (
              <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => liberer(false)}>{`Libérer les ${cochees.length} impressions`}</button>
            )}
            {confirmer && (
              <span role="alertdialog" aria-label="Confirmer la réimpression" style={{ display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center' }}>
                <span>Un document déjà imprimé va l'être à nouveau, souhaitez-vous imprimer quand même la sélection ?</span>
                <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => confirmer()}>Oui</button>
                <button type="button" className="rig-bouton" onClick={() => setConfirmer(null)}>Non</button>
              </span>
            )}
          </section>
        )}

        {parties && (
          <p className="rig-eg-note" role="status">Une file pour laquelle vous aviez choisi une imprimante n’est plus en attente : ce choix est oublié.</p>
        )}
        <Annonce texte={annonce} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table" aria-label={`Impressions : ${partie}`}>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={cles.length === 0} />
                {partie === 'files' && <><th>File</th><th>Imprimante</th><th>Documents</th><th>Ouverte le</th></>}
                {partie === 'lots' && <><th>Lot</th><th>État</th><th>Imprimante</th><th>Imprimées</th><th>Clos le</th></>}
                {partie === 'imprimantes' && <><th>Nom utilisé par les documents</th><th>Imprimante physique</th><th>Types de papier</th><th>Appels</th></>}
                {partie === 'attente' && <><th>Impression</th><th>Imprimante</th><th>Feuilles</th><th>État</th></>}
              </tr>
            </thead>
            <tbody>
              {partie === 'files' && files.filter((f) => cles.includes(f.groupe)).map((f) => (
                <tr key={f.groupe} aria-selected={f.groupe === choisi} className={f.groupe === choisi ? 'rig-lm-cochee' : undefined} style={{ cursor: 'pointer' }}
                    onClick={() => setChoisi(f.groupe)}>
                  <CelluleCase cochee={selection.estCochee(f.groupe)} basculer={(plage) => selection.basculer(f.groupe, plage)} libelle={`Cocher la file ${f.lot}`} />
                  <CelluleIdentite nom={`File ${f.lot}`} titre={f.groupe} objet={f.detail.slice(0, 3).map((d) => d.libelle).join(', ')} />
                  <td>{f.imprimante || <PointEtat teinte="orange">à choisir</PointEtat>}</td>
                  <td>{f.documents}{f.nePasImprimer > 0 ? ` (${f.nePasImprimer} à ne pas imprimer)` : ''}</td>
                  <td>{dateHeure(f.ouverte)}</td>
                </tr>
              ))}
              {partie === 'lots' && lignesGroupes.filter((l) => cles.includes(l.groupe.groupe)).map((l) => (
                <tr key={l.groupe.groupe} aria-selected={l.groupe.groupe === choisi} className={l.groupe.groupe === choisi ? 'rig-lm-cochee' : undefined}
                    style={{ cursor: 'pointer' }} onClick={() => setChoisi(l.groupe.groupe)}>
                  <CelluleCase cochee={selection.estCochee(l.groupe.groupe)} basculer={(plage) => selection.basculer(l.groupe.groupe, plage)} libelle={`Cocher le groupe du lot ${l.lot.nom}`} />
                  <CelluleIdentite nom={`Lot ${l.lot.nom}`} titre={l.groupe.groupe} objet={l.lot.direct ? 'impression directe' : 'file différée'} />
                  <td><PointEtat teinte={teinteGroupe(l.groupe.phase)}>{l.groupe.etat}</PointEtat></td>
                  <td>{l.groupe.imprimante}</td>
                  <td>{`${l.groupe.imprimees}/${l.groupe.editions}`}</td>
                  <td>{dateHeure(l.groupe.fin)}</td>
                </tr>
              ))}
              {partie === 'imprimantes' && imprimantes.filter((i) => cles.includes(i.nom)).map((i) => (
                <tr key={i.nom} aria-selected={i.nom === choisi} className={i.nom === choisi ? 'rig-lm-cochee' : undefined} style={{ cursor: 'pointer' }}
                    onClick={() => setChoisi(i.nom)}>
                  <CelluleCase cochee={selection.estCochee(i.nom)} basculer={(plage) => selection.basculer(i.nom, plage)} libelle={`Cocher l'imprimante ${i.nom}`} />
                  <CelluleIdentite nom={i.nom} titre={i.nom} objet={i.reserveeAmitel ? 'réservée à Amitel' : 'déclarée'} />
                  <td>{i.physique}</td>
                  <td>{i.typesPapier.join(', ')}</td>
                  <td>{i.appels}</td>
                </tr>
              ))}
              {partie === 'imprimantes' && aDeclarer.filter((n) => cles.includes(n.nom)).map((n) => (
                <tr key={n.nom} aria-selected={n.nom === choisi} className={n.nom === choisi ? 'rig-lm-cochee' : undefined} style={{ cursor: 'pointer' }}
                    onClick={() => setChoisi(n.nom)}>
                  <CelluleCase cochee={selection.estCochee(n.nom)} basculer={(plage) => selection.basculer(n.nom, plage)} libelle={`Cocher le nom ${n.nom}`} />
                  <CelluleIdentite nom={n.nom} titre={n.nom} objet="utilisé sans être déclaré" />
                  <td><PointEtat teinte="rouge">à déclarer</PointEtat></td>
                  <td></td>
                  <td>{n.editions + n.groupes + n.lots}</td>
                </tr>
              ))}
              {partie === 'attente' && retenues.filter((r) => cles.includes(String(r.id))).map((r) => (
                <tr key={r.id} aria-selected={String(r.id) === choisi} className={String(r.id) === choisi ? 'rig-lm-cochee' : undefined} style={{ cursor: 'pointer' }}
                    onClick={() => setChoisi(String(r.id))}>
                  <CelluleCase cochee={selection.estCochee(String(r.id))} basculer={(plage) => selection.basculer(String(r.id), plage)} libelle={`Cocher l'impression ${r.id}`} />
                  <CelluleIdentite nom={r.titre} titre={r.titreLot} objet={`${r.titreLot} · retenue le ${dateHeure(r.retenue)}`} />
                  <td>{r.imprimante}</td>
                  <td>{`${r.feuilles} (${r.documents} doc.)`}</td>
                  <td>
                    {r.imprimee ? <PointEtat teinte="vert">{`Sortie le ${dateHeure(r.imprimee)}`}</PointEtat>
                      : r.nePasImprimer ? <PointEtat teinte="gris">Écartée</PointEtat> : <PointEtat teinte="orange">En attente</PointEtat>}
                  </td>
                </tr>
              ))}
              {vue && cles.length === 0 && (
                <tr><td colSpan={6} className="rig-table__vide">{cherche !== '' ? `Rien ne contient « ${rapide.trim()} ».` : 'Rien à montrer dans cette partie.'}</td></tr>
              )}
            </tbody>
          </table>
        </div>

        {partie === 'lots' && (vue?.lots.valeur?.travaux.length ?? 0) > 0 && (
          <section aria-label="Derniers travaux d'impression" style={{ marginTop: 'var(--rig-esp-3)' }}>
            <Intitule className="rig-kicker">Derniers travaux d'impression</Intitule>
            <table className="rig-table">
              <thead><tr><th>Travail</th><th>Imprimante</th><th>Statut</th><th>Pages</th><th>Sortie ou raison</th></tr></thead>
              <tbody>
                {vue!.lots.valeur!.travaux.map((t) => (
                  <tr key={t.id}>
                    <td>{`${t.titre} · ${dateHeure(t.soumis)}`}</td>
                    <td>{t.imprimante}</td>
                    <td><PointEtat teinte={t.statut === 'ImpressionReussie' ? 'vert' : 'rouge'}>{t.statut === 'ImpressionReussie' ? 'Réussi' : 'Échoué'}</PointEtat></td>
                    <td>{t.pages}</td>
                    <td className="rig-table__mono">{t.raison ?? t.sortie ?? 'retenu (PaperCut)'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        )}

        <PiedListe aide="Un clic choisit la ligne et ses gestes ; les lignes cochées partent ensemble.">
          <span><b>{cles.length}</b>{' ligne(s) affichée(s)'}</span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

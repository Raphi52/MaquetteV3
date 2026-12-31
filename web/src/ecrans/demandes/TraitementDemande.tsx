// LE TRAITEMENT D'UNE DEMANDE dans l'ecran « Demandes » (plan « Reconstruction de RIG — phase 3 », lot 2, 18/12/2026) :
//   - « Modifier la demande » (TRA-001, MDEMANDE de RIG v2) : la fiche, ses etats permis, le traitement modifiable seulement a
//     l'arrivee ou qualifiee ; « Enregistrer » envoie l'empreinte lue (une demande modifiee depuis est refusee) ;
//   - « Corriger la demande » (XDEMANDE, lot 4 du plan-9ec7f16d) : le meme panneau, avec les champs et les etats que la correction seule rouvre ;
//     « Modifier » porte aussi l'agent, l'arrivee au registre et l'evenement attendu, les deux la liasse XML (EvenementsAttendus.tsx) ;
//   - « Rapport de la demande » (TRA-002, RAP_DEM) : les lignes du rapport general ;
//   - « Traiter » (TRA-021, _ReprendreProcessus) : la reprise, et la saisie gardee a l'interruption (l'etape, les valeurs) ;
//   - « Activité des agents » (TRA-002, CTRLACT) : les sessions d'une periode, par agent.
// Le pont : Pont/EcranDemandesBase.cs ; le serveur : Serveur/Socle/Demandes/ ; les regles et leurs sources V2 y sont citees.

import { useEffect, useState } from 'react'
import { useRepere } from '../../brouillons'
import { appeler } from '../../pont'
import { dateSaisie } from '../../saisie'
import { EtatDemande } from '../analyseDca/PanneauAnalyseDca'
import { AvisCroises, ChampTenu, enErreurs } from '../formes/entreTemps'
import { choixDe, useFicheModifiee } from '../ficheModifiee'
import { AvisDeChangement } from '../guichet/saisie'
import { Annonce, useErreurs, type CompteRendu } from '../formes/commun'
import { EvenementsAttendus, isoDe, jourDe, LiasseXml, type ComplementModification, type EvenementAttendu } from './EvenementsAttendus'
import { Intitule } from '../../composants/Vignette'
import { MosaiqueDe } from '../guichet/MosaiqueDe'

export interface VueTraitement<T> { mode: string; message?: string | null; valeur: T | null }
export interface EtatPossible { valeur: string; libelle: string }
export interface FicheDemande {
  numero: string; nom: string; libelle: string; libelleEcran: string; dossier: string; liaison: string
  processus: string; processusLibelle: string; etat: string; etatLibelle: string; enCours: boolean; enCoursPar: string; agent: string
  creation: string | null; validation: string | null; etatsPossibles: EtatPossible[]; processusModifiable: boolean; peutCorriger: boolean
  empreinte: string; saisieGardee: boolean
  /** Les champs de « Corriger » (XDEMANDE) ; null dans la fiche de « Modifier ». */
  correction?: ChampsCorrection | null
  /** Ce que « Modifier » (MDEMANDE) montre en plus ; null dans la fiche de « Corriger ». */
  modification?: ComplementModification | null
}
export interface ChampsCorrection {
  lesNumeros: string; poste: string; arriveeSaisie: boolean; edition: boolean; inhibee: boolean; raisonInhibition: string
}
/** La fiche tenue par le panneau : les champs de la correction a plat, pour que chacun se garde et se croise seul. */
type FichePlate = Omit<FicheDemande, 'correction'> & Partial<ChampsCorrection> & { idAgent?: string; arriveeRegistre?: string; evenements?: EvenementAttendu[] }
const aplatir = ({ correction, ...fiche }: FicheDemande): FichePlate => ({
  ...fiche, ...(correction ?? {}),
  ...(fiche.modification ? { idAgent: String(fiche.modification.agent ?? ''), arriveeRegistre: jourDe(fiche.modification.arriveeRegistre), evenements: fiche.modification.evenements } : {}),
})
export interface ResultatDemande { fait: boolean; message: string; fiche?: FicheDemande | null; avertissement?: string | null }
export interface LigneHistorique {
  ligne: number; le: string | null; etatSortie: string; etatSortieLibelle: string; debut: string | null; fin: string | null; poste: string; agent: string
}
export interface HistoriqueDemande { numero: string; nom: string; etat: string; lignes: LigneHistorique[] }
export interface RepriseDemande {
  fait: boolean; message: string; dossier: string; processus: string; etape: number | null; saisie: string | null
  interrompueLe: string | null; aQualifier: boolean
}
export interface ChoixActivite { valeur: string; libelle: string }
export interface LigneActivite {
  agent: string; debut: string | null; fin: string | null; numero: string; processus: string; etat: string; etatLibelle: string; dossier: string; poste: string
}
export interface ActiviteAgents {
  nombre: number; lignes: LigneActivite[]; message: string | null; agents: ChoixActivite[]; services: ChoixActivite[]; etats: ChoixActivite[]
}

/** « 2026-03-02T09:00:00 » -> « 02/03/2026 09:00 » ; sans heure si minuit et <paramref name="jourSeul"/>. */
export function horodatage(iso: string | null | undefined, jourSeul = false): string {
  if (!iso) return ''
  const m = /^(\d{4})-(\d{2})-(\d{2})(?:T(\d{2}):(\d{2}))?/.exec(iso)
  if (!m) return iso
  const jour = `${m[3]}/${m[2]}/${m[1]}`
  return jourSeul || m[4] === undefined ? jour : `${jour} ${m[4]}:${m[5]}`
}

/** La mise en page d'un panneau : ses blocs les uns sous les autres, espaces comme les criteres (aucune feuille de style a part). */

/** Le compte rendu d'un geste : son message, en refus s'il n'est pas fait. */
function compteRendu(fait: boolean, message: string): CompteRendu {
  return fait ? message : { refus: message }
}

// ---------------------------------------------------------------- Modifier la demande (TRA-001)

interface ProprietesModifier {
  numero: string
  /** Les traitements de la liste « Processus » de l'ecran (codes et libelles). */
  traitements: string[]
  libellesTraitements: string[]
  /** Apres un enregistrement fait : la liste relit la base. */
  corrigee: () => void
  /** « Corriger » (XDEMANDE) plutot que « Modifier » (MDEMANDE). */
  correction?: boolean
}

const LIBELLES: Partial<Record<keyof FichePlate, string>> = {
  nom: 'Nom de la demande', libelle: 'Libellé complet', libelleEcran: 'Libellé écran', dossier: 'N° du dossier affecté', liaison: 'N° de liaison',
  processus: 'Traitement', etat: 'État de la demande', lesNumeros: 'Les numéros', poste: 'Utilisateur', arriveeSaisie: 'Demande saisie par arrivée',
  edition: 'Édition', enCours: 'Demande en cours', inhibee: 'Reprise sans sa saisie', raisonInhibition: 'Raison',
  idAgent: 'Agent de la demande', arriveeRegistre: 'Date d’arrivée au registre', evenements: 'Évènement attendu',
}

/** Ce qui ne se change plus sur la fiche relue ne repart pas : le serveur le refuserait, et la liste montrerait autre chose. L'agent le lit. */
const admis = (champ: keyof FichePlate, valeur: unknown, lue: FichePlate) =>
  champ === 'etat' ? lue.etatsPossibles.some((e) => e.valeur === valeur) : champ !== 'processus' || lue.processusModifiable

export function PanneauModifier({ numero, traitements, libellesTraitements, corrigee, correction = false }: ProprietesModifier) {
  const [vue, setVue] = useState<VueTraitement<FichePlate> | null>(null)
  const titre = correction ? 'Corriger la demande' : 'Modifier la demande'
  const lire = () => appeler<VueTraitement<FicheDemande>>(correction ? 'EcranDemandes.FicheCorrection' : 'EcranDemandes.Fiche', numero)
    .then((v) => ({ ...v, valeur: v.valeur && aplatir(v.valeur) }))
  // Chaque demande garde la correction commencee quand l'agent passe a une autre (src/brouillons.tsx) : les SEULS champs changes, poses sur
  // la fiche relue -- garder toute la fiche reecrirait, sous son empreinte neuve, ce qu'un collegue a corrige entre-temps. L'empreinte neuve ne
  // protege plus LE MEME champ corrige des deux cotes : il se choisit d'abord (choix).
  const tenue = useFicheModifiee<FichePlate>(`${correction ? 'correction de la ' : ''}demande ${numero}`, vue?.valeur ?? null, { admis })
  const { fiche: saisie, modifiee, changer: poser, oublier } = tenue
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const rouges = useErreurs()
  const [envoi, setEnvoi] = useState(false)

  useEffect(() => {
    let perime = false
    void lire().then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [numero, correction])   // eslint-disable-line react-hooks/exhaustive-deps

  if (vue === null) return <p className="rig-eg-annonce">Lecture de la demande…</p>
  const fiche = vue.valeur
  if (fiche === null || saisie === null) return <Annonce texte={{ refus: vue.message ?? 'La demande ne se lit pas.' }} />

  const complement = fiche.modification ?? null
  const agentDe = (id: string) => complement?.agents.find((a) => a.valeur === id)?.libelle ?? (id === '' ? 'Aucun' : id)
  const changer = (champ: keyof FichePlate, valeur: string | boolean | EvenementAttendu[]) => poser((f) => ({ ...f, [champ]: valeur }))
  const traitement = (code: string) => libellesTraitements[traitements.indexOf(code)] ?? code
  const choix = choixDe(tenue, { libelles: LIBELLES, choisi: () => setAnnonce(null),
    dire: (champ, lue) => (champ === 'etat' ? lue.etatLibelle : champ === 'processus' ? lue.processusLibelle || traitement(lue.processus)
      : champ === 'idAgent' ? agentDe(lue.idAgent ?? '') : champ === 'arriveeRegistre' ? horodatage(lue.arriveeRegistre, true)
      : champ === 'evenements' ? `${lue.evenements?.length ?? 0} évènement(s), ${(lue.evenements ?? []).reduce((n, e) => n + e.motifs.length, 0)} motif(s)` : undefined) })
  const enRouge = enErreurs(choix)
  // La fiche ne nomme plus un etat qu'elle ne permet plus : son libelle vient de la table des etats de RIG v2.
  const nomDe = (champ: string, code: string) => {
    const nom = champ === 'etat' ? EtatDemande[code] ?? code : traitement(code)
    return nom.charAt(0).toUpperCase() + nom.slice(1)
  }
  const refuses = Object.entries(tenue.refuses).map(([champ, code]) => `« ${nomDe(champ, String(code))} » (${LIBELLES[champ as keyof FichePlate] ?? champ})`)

  async function enregistrer() {
    if (fiche === null || saisie === null) return
    if (rouges.retenir(choix, setAnnonce)) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatDemande>('EcranDemandes.Corriger', {
        numero: fiche.numero, empreinte: fiche.empreinte,
        nom: saisie.nom, libelle: saisie.libelle, libelleEcran: saisie.libelleEcran, dossier: saisie.dossier, liaison: saisie.liaison,
        processus: saisie.processus, etat: saisie.etat,
        correction: correction ? {
          lesNumeros: saisie.lesNumeros, poste: saisie.poste, arriveeSaisie: saisie.arriveeSaisie, edition: saisie.edition, enCours: saisie.enCours,
          inhibee: saisie.inhibee, raisonInhibition: saisie.raisonInhibition,
        } : null,
        ...(complement ? {
          enCours: saisie.enCours, agent: saisie.idAgent ? Number(saisie.idAgent) : null, evenements: saisie.evenements,
          arriveeRegistre: isoDe(saisie.arriveeRegistre ?? ''),
        } : {}),
      })
      setAnnonce(compteRendu(r.fait, r.avertissement ? `${r.message} ${r.avertissement}` : r.message))
      // Refusee, la correction reste, posee sur la fiche relue : modifiee entre-temps, elle montre ce qu'un collegue a change.
      const relue = r.fiche ? { mode: 'serveur', valeur: aplatir(r.fiche) } : r.fait ? null : await lire()
      if (relue?.valeur) setVue(relue)
      if (r.fait) { oublier(); corrigee() }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est modifié." })
    } finally {
      setEnvoi(false)
    }
  }

  const champ = (libelle: string, cle: 'nom' | 'libelle' | 'libelleEcran' | 'dossier' | 'liaison' | 'lesNumeros' | 'poste' | 'raisonInhibition', max: number) => (
    <ChampTenu libelle={libelle} erreur={enRouge[cle]}>{(controle) => (
      <input {...controle} value={saisie[cle] ?? ''} maxLength={max} disabled={!fiche.peutCorriger} onChange={(e) => changer(cle, e.target.value)} />
    )}</ChampTenu>
  )
  const coche = (libelle: string, cle: 'arriveeSaisie' | 'edition' | 'enCours' | 'inhibee', fige = false) => (
    <label className="rig-eg-case">
      <input type="checkbox" checked={saisie[cle] ?? false} disabled={!fiche.peutCorriger || fige} onChange={(e) => changer(cle, e.target.checked)} />
      <span>{libelle}</span>
    </label>
  )
  // « Reprise sans sa saisie » (WIN inhibé) : une demande en attente, interrompue ou en reclamation seulement (ULT_0V_ET_DMD).
  const gardable = ['W', 'I', 'N'].includes(saisie.etat)
  return (
    <div className="rig-demande-traitement rig-registre-pile" data-saisie-tenue="" ref={rouges.racine} aria-label={`${titre} ${fiche.numero}`}>
      <Intitule className="rig-kicker">{titre}</Intitule>
      {fiche.enCours && <p className="rig-eg-annonce" role="status">{`En cours${fiche.enCoursPar}.`}</p>}
      {fiche.saisieGardee && <p className="rig-eg-annonce" role="status">Une saisie interrompue attend sa reprise (« Traiter »).</p>}
      <AvisCroises choix={choix} />
      {refuses.length > 0 && (
        <AvisDeChangement texte={`Vous aviez choisi ${refuses.join(' et ')} : la demande, maintenant « ${fiche.etatLibelle} », ne le permet plus. Ce choix n’est pas repris.`}
                          verifier={tenue.oublierRefuses} geste="J’ai compris" />
      )}
      <MosaiqueDe groupes={[
        { titre: 'La demande', champs: 5, contenu: (
          <div className="rig-bloc__champs">
            <div className="rig-registre-pleine">{champ('Nom de la demande', 'nom', 255)}</div>
            {champ('Libellé complet', 'libelle', 70)}
            {champ('Libellé écran', 'libelleEcran', 35)}
            {champ('N° du dossier affecté', 'dossier', 14)}
            {champ('N° de liaison', 'liaison', 14)}
          </div>
        ) },
        { titre: 'Traitement et état', champs: correction || !complement ? 2 : 5, teinte: 'cyan', contenu: (
          <div className="rig-bloc__champs">
            <div className="rig-registre-pleine">
              <ChampTenu libelle="Traitement" erreur={enRouge.processus}>{(controle) => (
                <select {...controle} value={saisie.processus} disabled={!fiche.peutCorriger || !fiche.processusModifiable}
                        title={fiche.processusModifiable ? undefined : 'Le traitement ne se change qu’à l’arrivée ou qualifiée'}
                        onChange={(e) => changer('processus', e.target.value)}>
                  {!traitements.includes(fiche.processus) && <option value={fiche.processus}>{fiche.processusLibelle}</option>}
                  {traitements.map((t, i) => <option key={t} value={t}>{libellesTraitements[i] ?? t}</option>)}
                </select>
              )}</ChampTenu>
            </div>
            <ChampTenu libelle="État de la demande" erreur={enRouge.etat}>{(controle) => (
              <select {...controle} value={saisie.etat} disabled={!fiche.peutCorriger}
                      onChange={(e) => changer('etat', e.target.value)}>
                {fiche.etatsPossibles.map((e) => <option key={e.valeur} value={e.valeur}>{e.libelle}</option>)}
              </select>
            )}</ChampTenu>
            {complement && <>
              <ChampTenu libelle="Agent de la demande" erreur={enRouge.idAgent}>{(controle) => (
                <select {...controle} value={saisie.idAgent ?? ''} disabled={!fiche.peutCorriger} onChange={(e) => changer('idAgent', e.target.value)}>
                  {fiche.idAgent === '' && <option value="">Aucun</option>}
                  {fiche.idAgent !== '' && !complement.agents.some((a) => a.valeur === fiche.idAgent) && <option value={fiche.idAgent}>{fiche.idAgent}</option>}
                  {complement.agents.map((a) => <option key={a.valeur} value={a.valeur}>{a.libelle}</option>)}
                </select>
              )}</ChampTenu>
              {complement.auRegistre && (
                <ChampTenu libelle="Date d’arrivée au registre" erreur={enRouge.arriveeRegistre}>{(controle) => (
                  <input {...controle} type="date" value={saisie.arriveeRegistre ?? ''} disabled={!fiche.peutCorriger} onChange={(e) => changer('arriveeRegistre', e.target.value)} />
                )}</ChampTenu>
              )}
              {coche('Demande en cours', 'enCours')}
            </>}
          </div>
        ) },
        correction && { titre: 'Correction', sujet: 'La demande', champs: 7, teinte: 'orange', contenu: (
          <div className="rig-bloc__champs">
            {champ('Les numéros', 'lesNumeros', 128)}
            {champ('Utilisateur', 'poste', 255)}
            {coche('Demande en cours', 'enCours')}
            {coche('Demande saisie par arrivée', 'arriveeSaisie')}
            {coche('Édition', 'edition')}
            {coche('Reprise sans sa saisie', 'inhibee', !gardable)}
            {gardable && saisie.inhibee && champ('Raison', 'raisonInhibition', 255)}
          </div>
        ) },
      ]} />
      {complement && (
        <>
          {enRouge.evenements && <div className="rig-saisie-champ__erreur">{enRouge.evenements}</div>}
          <EvenementsAttendus evenements={saisie.evenements ?? []} types={complement.typesEvenement} motifs={complement.motifs} fige={!fiche.peutCorriger}
                              changer={(evenements) => changer('evenements', evenements)} />
        </>
      )}
      <LiasseXml numero={fiche.numero} correction={correction} quoi={fiche.nom.startsWith('Notification BRIS') ? 'notification BRIS' : 'liasse XML'} />
      <Annonce texte={annonce} />
      <div className="rig-registre-gestes rig-gestes-hauts">
        <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={!fiche.peutCorriger || envoi}
                title={fiche.peutCorriger ? undefined : correction ? 'Il vous faut la fonction XDEMANDE (Modification d’une demande)' : 'Il vous faut la fonction MDEMANDE (Modifier une demande)'}
                onClick={() => { void enregistrer() }}>Enregistrer</button>
        <button type="button" className="rig-lm-outil" disabled={!modifiee || envoi} onClick={() => { oublier(); setAnnonce(null) }}>Annuler</button>
      </div>
    </div>
  )
}

// ---------------------------------------------------------------- Rapport de la demande (TRA-002)

export function PanneauRapport({ numero }: { numero: string }) {
  const [vue, setVue] = useState<VueTraitement<HistoriqueDemande> | null>(null)
  useEffect(() => {
    let perime = false
    void appeler<VueTraitement<HistoriqueDemande>>('EcranDemandes.Historique', numero).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [numero])
  if (vue === null) return <p className="rig-eg-annonce">Lecture du rapport…</p>
  if (vue.valeur === null) return <Annonce texte={{ refus: vue.message ?? 'Le rapport ne se lit pas.' }} />
  const h = vue.valeur
  return (
    <div className="rig-demande-traitement rig-registre-pile" aria-label={`Rapport de la demande ${h.numero}`}>
      {/* Une session sur deux lignes : le panneau de la ligne depliee est etroit, un tableau a 7 colonnes y collait ses cellules
          (capture du 18/12/2026, copie de dev, demande D2632000017). */}
      <MosaiqueDe groupes={[
        { titre: 'Rapport général', champs: h.lignes.length, liste: true, teinte: 'bleu', compte: `${h.lignes.length} session(s) · ${h.etat}`, contenu: (
          <ol className="rig-registre-sessions">
            {h.lignes.map((l) => (
              <li key={l.ligne + ':' + (l.debut ?? '')} className="rig-demande-traitement__session">
                <div><b>{`Session ${l.ligne}`}</b>{` · ${horodatage(l.le, true)} · `}<b>{l.etatSortie === '' ? 'en cours' : l.etatSortieLibelle}</b></div>
                <div>{`${horodatage(l.debut)}${l.fin ? ` → ${horodatage(l.fin)}` : ''}${l.agent ? ` · ${l.agent}` : ''}${l.poste ? ` · ${l.poste}` : ''}`}</div>
              </li>
            ))}
            {h.lignes.length === 0 && <li>Aucune ligne au rapport général.</li>}
          </ol>
        ) },
      ]} />
    </div>
  )
}

// ---------------------------------------------------------------- Traiter : la reprise (TRA-021)

/** La saisie gardee, lisible : « etape › champ : valeur », un par ligne (le JSON envoye par la saisie guidee, Etapes.tsx). */
export function lignesSaisie(saisie: string | null): string[] {
  if (!saisie) return []
  const lignes: string[] = []
  const parcourir = (v: unknown, chemin: string) => {
    if (v !== null && typeof v === 'object') {
      for (const [k, x] of Object.entries(v as Record<string, unknown>)) parcourir(x, chemin === '' ? k : `${chemin} › ${k}`)
    } else if (v !== '' && v !== null && v !== undefined) {
      lignes.push(`${chemin} : ${String(v)}`)
    }
  }
  try { parcourir(JSON.parse(saisie), '') } catch { return [saisie] }
  return lignes
}

export function PanneauReprise({ reprise, ouvrir, qualifier }: { reprise: RepriseDemande; ouvrir: (dossier: string) => void; qualifier: () => void }) {
  const saisie = lignesSaisie(reprise.saisie)
  return (
    <div className="rig-demande-traitement rig-registre-pile" aria-label="Reprise de la demande">
      <MosaiqueDe groupes={[
        { titre: 'Traiter la demande', champs: 3, teinte: 'bleu', contenu: <>
          <Annonce texte={compteRendu(reprise.fait, reprise.message)} />
          {reprise.etape !== null && (
            <>
              <p className="rig-eg-annonce">{`Vous en étiez à l’étape ${reprise.etape + 1}` +
                (reprise.interrompueLe ? `, interrompue le ${horodatage(reprise.interrompueLe)}.` : '.')}</p>
              {saisie.length > 0 && <ul className="rig-demande-traitement__saisie">{saisie.map((l) => <li key={l}>{l}</li>)}</ul>}
            </>
          )}
          <div className="rig-registre-gestes rig-gestes-hauts">
            {reprise.fait && reprise.dossier !== '' && (
              <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={() => ouvrir(reprise.dossier)}>{`Ouvrir le dossier ${reprise.dossier}`}</button>
            )}
            {reprise.aQualifier && <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={qualifier}>Modifier la demande</button>}
          </div>
        </> },
      ]} />
    </div>
  )
}

// ---------------------------------------------------------------- Activité des agents (TRA-002)

export function PanneauActivite({ traitements, libellesTraitements, fermer }: {
  traitements: string[]; libellesTraitements: string[]; fermer: () => void
}) {
  const [du, setDu] = useRepere('activité : du', '')
  const [au, setAu] = useRepere('activité : au', '')
  const [agent, setAgent] = useRepere('activité : agent', '')
  const [processus, setProcessus] = useRepere('activité : processus', '')
  const [etat, setEtat] = useRepere('activité : etat', '')
  const [service, setService] = useRepere('activité : service', '')
  const [dossier, setDossier] = useRepere('activité : dossier', '')
  const [vue, setVue] = useState<VueTraitement<ActiviteAgents> | null>(null)

  async function controler() {
    setVue(await appeler<VueTraitement<ActiviteAgents>>('EcranDemandes.Activite', {
      du: dateSaisie(du), au: dateSaisie(au), agent: agent || null, processus: processus || null, etat: etat || null,
      service: service === '' ? null : Number(service), dossier: dossier || null,
    }))
  }
  // Les listes (agents, services, etats) viennent du serveur : une premiere lecture sans periode les rend.
  useEffect(() => { void controler() }, []) // eslint-disable-line react-hooks/exhaustive-deps

  const a = vue?.valeur ?? null
  return (
    <section className="rig-demande-traitement rig-demande-traitement--activite rig-registre-pile" aria-label="Activité des agents">
      <MosaiqueDe groupes={[
        { titre: 'Activité des agents', champs: 9, teinte: 'cyan', contenu: <>
          <div className="rig-bloc__champs">
            <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Du</span>
              <input className="rig-saisie-champ__saisie" type="date" value={du} onChange={(e) => setDu(e.target.value)} /></label>
            <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Au</span>
              <input className="rig-saisie-champ__saisie" type="date" value={au} onChange={(e) => setAu(e.target.value)} /></label>
            <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Agent</span>
              <select className="rig-saisie-champ__saisie" value={agent} onChange={(e) => setAgent(e.target.value)}>
                <option value="">Tous</option>
                {(a?.agents ?? []).map((x) => <option key={x.valeur} value={x.valeur}>{x.libelle}</option>)}
              </select></label>
            <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Service</span>
              <select className="rig-saisie-champ__saisie" value={service} onChange={(e) => setService(e.target.value)}>
                <option value="">Tous</option>
                {(a?.services ?? []).map((x) => <option key={x.valeur} value={x.valeur}>{x.libelle}</option>)}
              </select></label>
            <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">Traitement</span>
              <select className="rig-saisie-champ__saisie" value={processus} onChange={(e) => setProcessus(e.target.value)}>
                <option value="">Tous</option>
                {traitements.map((t, i) => <option key={t} value={t}>{libellesTraitements[i] ?? t}</option>)}
              </select></label>
            <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">État de la demande</span>
              <select className="rig-saisie-champ__saisie" value={etat} onChange={(e) => setEtat(e.target.value)}>
                <option value="">Tous</option>
                {(a?.etats ?? []).map((x) => <option key={x.valeur} value={x.valeur}>{x.libelle}</option>)}
              </select></label>
            <label className="rig-saisie-champ"><span className="rig-saisie-champ__libelle">N° de dossier</span>
              <input className="rig-saisie-champ__saisie" value={dossier} onChange={(e) => setDossier(e.target.value)} /></label>
          </div>
          <div className="rig-registre-gestes rig-gestes-hauts">
            <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={() => { void controler() }}>Contrôler l’activité</button>
            <button type="button" className="rig-lm-outil" onClick={fermer}>Fermer</button>
          </div>
        </> },
      ]} />
      {vue && a === null && <Annonce texte={{ refus: vue.message ?? 'L’activité ne se lit pas.' }} />}
      {a && a.message && <p className="rig-eg-annonce" role="status">{a.message}</p>}
      {a && a.lignes.length > 0 && (
        <div className="rig-table-cadre">
          <table className="rig-table">
            <thead><tr><th>Agent</th><th>Début</th><th>Fin</th><th>Demande</th><th>Traitement</th><th>État</th><th>Dossier</th><th>Poste</th></tr></thead>
            <tbody>
              {a.lignes.map((l, i) => (
                <tr key={i}>
                  <td>{l.agent}</td><td>{horodatage(l.debut)}</td><td>{horodatage(l.fin)}</td><td>{l.numero}</td><td>{l.processus}</td>
                  <td>{l.etatLibelle}</td><td>{l.dossier}</td><td>{l.poste}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="rig-eg-annonce">{`${a.nombre} session(s)`}</p>
        </div>
      )}
    </section>
  )
}

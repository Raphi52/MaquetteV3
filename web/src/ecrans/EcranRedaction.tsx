// Ecran de la procedure PROC_REDA — redaction d'une decision judiciaire.
//
// Sources RIG v2 (D:/RigApplication/Source/RIG/DLL/Processus/PROC_REDA) :
//   - ETP_REDA/OPE_DECISION_JUDICIAIRE.Designer.cs : tout le formulaire.
//     Listes deroulantes : Type de decision (ultCBTypeDecision), Sens
//     general (ultCBSensGeneral), Ressort (ultCBRessort).
//     Dates : Date (ultDJDate), Date prevue (ultDJDatePrevue), « Mise en
//     delibere le » et « Prononce le ».
//     Avant dire droit (ultCBAvantDireDroit), Contradictoire
//     (ultCBContradictoire) et Execution provisoire (ultCBExecutionProvisoire)
//     sont aussi des LISTES (ULT_COMBO_*, Designer.cs:43-46) : leur libelle.
//     Cases a cocher : Debats publics, Decision publique ; « Mesure
//     d'instruction » est l'operation que RIG v2 montre quand le type de
//     decision porte une mesure liee.
//     Boutons de la barre : « Rechercher Delibere » (ultBtnDelibere),
//     « Rechercher Prononce » (ultBtnPrononce), « Gestion Document GED »
//     (OperationGestionDoc).
//     Les deux messages d'absence de resultat sont repris tels quels :
//     « Aucun appel d'affaire delibere » / « Aucun appel d'affaire
//     prononce ».
//   - Le compteur « Decision judiciaire liee a N documents » vient du meme
//     fichier : c'est la GED rattachee, pas un decompte d'affaires.
//
// Porte depuis Components/Ecrans/EcranRedaction.razor (lot 5) : meme balisage,
// memes classes CSS. Depuis le lot 10 du plan « RIG v3 100 % fonctionnel »
// (27/11/2026), les decisions viennent du pont (Pont/EcranRedactionBase.cs) :
// la base du greffe (Serveur/Socle/EcransMain/LectureRedaction.cs, regles de
// RIG v2 citees), ou, sans serveur, la demonstration, marquee « exemple ».
// Son geste (lot 8 du plan « parcours complet », 28/11/2026) : « Modifier la decision » puis Valider, comme le bouton Valider
// de OPE_DECISION_JUDICIAIRE -- ses listes (lues dans la base), ses dates et ses deux cases --, ecrit par le serveur
// (Serveur/Socle/EcransMain/EcritureRedaction.cs) ; la decision se relit ensuite.
//
// LA MODIFICATION COMMENCEE REVIENT APRES FERMETURE (22/12/2026, plan-faba250a, lot 5) : par decision, les champs CHANGES seulement, poses
// sur la decision relue. Une decision disparue se dit : aucune autre ne s'ouvre a sa place. Un champ qu'un collegue a corrige aussi se choisit
// avant de valider (lot 11).

import { useEffect, useState } from 'react'
import { useRepere } from '../brouillons'
import { BarreListe } from '../composants/BarreListe'
import { contientSansCasse, dateCourte } from '../criteres'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { AvisCroises, ChampTenu, enErreurs } from './formes/entreTemps'
import { choixDe, useFicheModifiee } from './ficheModifiee'
import { RemiseDecision } from './redaction/RemiseDecision'
import { TableauEditionsGeste } from './formes/TableauEditionsGeste'
import { Annonce, TuileLue, ZoneLire, ZoneSaisir, useErreurs, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

export interface Decision {
  id: number
  numero: string
  affaire: string
  /** Sous l'onglet « Delibere » tant que la decision n'a pas d'appel d'affaire prononce. */
  delibere: boolean
  typeDecision: string
  sensGeneral: string
  ressort: string
  date: string
  datePrevue: string
  miseEnDelibere: string
  prononce: string
  avantDireDroit: string
  contradictoire: string
  executionProvisoire: string
  debatsPublics: boolean
  decisionPublique: boolean
  mesureInstruction: boolean
  documents: number
  mesures: string[]
  /** « Projet révisé à rendre » : le seul etat ou RIG v2 offre « Imprimer la Minute seule » (OPE_REDA_3). */
  reviseARendre?: boolean
  /** « Révisé à rendre » ou « rendu avant signature » : les deux etats ou RIG v2 offre « Impression légale » (OPE_REDA_3 et 4). */
  imprimable?: boolean
  /** Rendue : une expedition ou une copie se remet (OPE_REDA_4 et 5) ; signee : une grosse aussi (OPE_REDA_5). */
  remettable?: boolean
  signee?: boolean
}

export interface VueRedaction {
  decisions: Decision[]
  /** D'ou viennent les decisions (Pont/LectureEcranMain.cs, lot 10) : la base du greffe, ou la demonstration (« exemple »). */
  mode?: ModeLecture
  message?: string | null
  /** Branche : combien la base en compte. La lecture s'arrete au plafond (LectureRedaction.Plafond) : au-dela, l'ecran le dit. */
  total?: number
}

/** Une liste de la fiche (Pont/EcranRedaction.cs, ListeDecision) : le titre de son champ dans RIG v2 et ses valeurs. */
interface ListeDecision { champ: string; obligatoire: boolean; valeurs: { valeur: string; libelle: string }[] }

/** Le libelle que la vue montre pour chaque champ-liste de la fiche (ValidationDecision, Contrats/EcransMain/LectureRedaction.cs). */
const LibelleDe: Record<string, (d: Decision) => string> = {
  'Sens général': (d) => d.sensGeneral, 'Ressort': (d) => d.ressort, 'Avant dire droit': (d) => d.avantDireDroit,
  'Contradictoire': (d) => d.contradictoire, 'Exécution provisoire': (d) => d.executionProvisoire,
}

/** jj/mm/aaaa -> aaaa-mm-jj (vide si vide). */
const versIso = (jour: string): string => (/^\d{2}\/\d{2}\/\d{4}$/.test(jour) ? `${jour.slice(6)}-${jour.slice(3, 5)}-${jour.slice(0, 2)}` : '')

/** Les champs de la modification, a leurs valeurs de la base. */
function champsDe(dec: Decision, listes: readonly ListeDecision[]): Record<string, string> {
  const champs: Record<string, string> = {}
  for (const l of listes) champs[l.champ] = l.valeurs.find((v) => v.libelle === (LibelleDe[l.champ]?.(dec) ?? ''))?.valeur ?? ''
  champs['Date'] = versIso(dec.date)
  champs['Date prévue'] = versIso(dec.datePrevue)
  champs['Débats publics'] = dec.debatsPublics ? '1' : '0'
  champs['Décision publique'] = dec.decisionPublique ? '1' : '0'
  return champs
}

const caracteres = (d: Decision): Array<[string, boolean]> => [
  ['Débats publics', d.debatsPublics],
  ['Décision publique', d.decisionPublique],
  ['Mesure d\'instruction', d.mesureInstruction],
]

export function EcranRedaction() {
  const [surDelibere, setSurDelibere] = useRepere('onglet délibéré', true)
  // null tant que le pont n'a pas repondu : ni decision ni « aucun appel », qui serait faux pendant ce court instant.
  const [vue, setVue] = useState<VueRedaction | null>(null)
  const [selection, setSelection] = useRepere<number | null>('décision', null)
  // « Valider » de OPE_DECISION_JUDICIAIRE (lot 8 du plan « parcours complet ») : les listes de la base, la saisie, le compte rendu.
  const [relecture, setRelecture] = useState(0)
  const [recherche, setRecherche] = useRepere('recherche', '')
  const [listes, setListes] = useState<ListeDecision[]>([])
  // Chaque decision garde la sienne quand l'agent passe a une autre. fix-ok: cause lue (22/12/2026, conv-3074) -- une seule saisie pour
  // tout l'ecran : une autre decision choisie en cours de modification montrait les valeurs de la premiere, et « Valider » les y ecrivait.
  // Les listes de la base disent les valeurs de la decision : sans elles, rien ne se compare ni ne se modifie.
  const decisions = vue?.decisions ?? []
  const d = decisions.find((x) => x.id === selection) ?? null
  const tenue = useFicheModifiee(`décision ${selection ?? ''}`, vue?.mode === 'serveur' && d && listes.length > 0 ? champsDe(d, listes) : null)
  const rouges = useErreurs()
  // La modification est ouverte : l'ouvrir n'est pas encore saisir.
  const [enModification, setEnModification] = useRepere(`décision ${selection ?? ''} en modification`, false)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  // La minute que le dernier geste a mise au tableau des editions, sous sa decision.
  const [editions, setEditions] = useState<{ decision: number; lignes: NonNullable<ResultatGesteVue['editions']> } | null>(null)

  useEffect(() => {
    let perime = false
    void appeler<VueRedaction>('EcranRedaction.Decisions').then((v) => {
      if (perime) return
      setVue(v)
      // Comme avant le branchement : l'ecran s'ouvre sur la premiere decision deliberee ; relue, la decision choisie reste. Celle dont une
      // saisie attend reste choisie meme absente (disparue, base en panne) : l'agent le lit au lieu d'en voir une autre a sa place.
      setSelection((avant) => (avant !== null && (tenue.commencee || v.decisions.some((x) => x.id === avant))) ? avant
        : v.decisions.find((x) => x.delibere)?.id ?? v.decisions[0]?.id ?? null)
    })
    return () => { perime = true }
  }, [relecture])

  useEffect(() => {
    let perime = false
    void appeler<{ listes: ListeDecision[] }>('EcranRedaction.Listes')
      .then((v) => { if (!perime) setListes(v?.listes ?? []) })
      .catch(() => { /* pas de pont : pas de geste */ })
    return () => { perime = true }
  }, [])

  function modifier() {
    setAnnonce(null)
    setEnModification(true)
  }

  const changer = (champ: string, valeur: string) => tenue.changer((f) => ({ ...f, [champ]: valeur }))
  const choix = choixDe(tenue, { libelles: {}, choisi: () => setAnnonce(null),
    dire: (c, lue) => (c.startsWith('Date') ? lue[c] && dateCourte(lue[c]) : listes.find((l) => l.champ === c)?.valeurs.find((v) => v.valeur === lue[c])?.libelle) })
  const enRouge = enErreurs(choix)

  function fermer() {
    tenue.oublier()
    setEnModification(false)
  }

  async function valider(dec: Decision) {
    if (rouges.retenir(choix, setAnnonce)) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranRedaction.Valider', dec.id, tenue.fiche)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { fermer(); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  async function imprimer(dec: Decision, geste: 'ImprimerMinute' | 'ImprimerLegale' | 'Remettre', ...choix: unknown[]): Promise<boolean> {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>(`EcranRedaction.${geste}`, dec.id, ...choix)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      setEditions(r.fait && r.editions?.length ? { decision: dec.id, lignes: r.editions } : null)
      // L'impression legale fait avancer la decision : ses boutons suivent son etat.
      if (r.fait && geste === 'ImprimerLegale') setRelecture((n) => n + 1)
      return r.fait
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est demandé." })
      return false
    } finally {
      setEnvoi(false)
    }
  }

  const appels = decisions.filter((a) => a.delibere === surDelibere && contientSansCasse(`${a.numero} ${a.affaire}`, recherche.trim()))
  const exigees = listes.filter((l) => l.obligatoire)
  // Ce que montre la modification : la decision relue, et par-dessus ce que l'agent a change.
  const valeurs = enModification || tenue.modifiee ? tenue.fiche : null
  const disparue = vue?.mode === 'serveur' && selection !== null && d === null

  return (
    <div className="rig-proc__corps" data-saisie-tenue="" ref={rouges.racine}>
      <BarreListe classe="rig-panneau" titre="Rédaction des décisions" synthese={<><b>{appels.length}</b>{appels.length > 1 ? ' décisions' : ' décision'}</>}
                  filtre={{ valeur: recherche, changer: setRecherche, indication: 'Rechercher une affaire, un numéro…',
                            valider: () => { if (appels[0]) setSelection(appels[0].id) } }} />

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Appels d'affaires</Intitule>
        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Décisions" />}
        {vue && (vue.total ?? 0) > decisions.length && (
          // fix-ok: liste coupee sans le dire -- la route de dev rend total 689 pour 500 lignes (LectureRedaction.Plafond) et le
          // pont perdait ce total (Pont/EcranRedactionBase.cs) ; l'ecran dit maintenant « n affichees sur total ».
          <p className="rig-eg-note" role="note">
            {decisions.length} décisions affichées sur {vue.total} : la liste s'arrête au plafond de lecture.
          </p>
        )}

        <div className="rig-onglets">
          <button className={`rig-onglet${surDelibere ? ' rig-onglet--actif' : ''}`}
                  onClick={() => setSurDelibere(true)}>Délibéré</button>
          <button className={`rig-onglet${!surDelibere ? ' rig-onglet--actif' : ''}`}
                  onClick={() => setSurDelibere(false)}>Prononcé</button>
        </div>

        <div className="rig-criteres__bloc">
          {appels.map((ap) => (
            <button key={ap.id} className={`rig-bascule${selection === ap.id ? ' rig-bascule--actif' : ''}`}
                    onClick={() => setSelection(ap.id)}>
              <span className="rig-bascule__temoin"></span>
              <span>{ap.numero} — {ap.affaire}</span>
            </button>
          ))}
          {vue && appels.length === 0 && (
            // Messages repris mot pour mot de la v2.
            <div className="rig-table__vide" style={{ padding: 'var(--rig-esp-3)' }}>
              {recherche.trim() !== '' ? `Aucune décision ne contient « ${recherche.trim()} ».`
                : surDelibere ? 'Aucun appel d\'affaire délibéré' : 'Aucun appel d\'affaire prononcé'}
            </div>
          )}
        </div>
      </aside>

      <section className="rig-resultats-proc rig-panneau rig-zone--defile">
        <div className="rig-resultats-proc__entete">
          <Intitule className="rig-kicker">Décision judiciaire</Intitule>
          <span className="rig-resultats-proc__compte">
            {d ? `Décision judiciaire liée à ${d.documents} documents` : 'aucune décision sélectionnée'}
          </span>
        </div>

        {d ? (
          <div className="rig-cadre-blocs"><Mosaique>
            {vue?.mode === 'serveur' && listes.length > 0 && (
              <Bloc titre={valeurs === null ? 'Traiter la décision' : 'Décision judiciaire — Valider'} teinte="bleu" large>
                {valeurs === null ? (
                  <div>
                    <button className="rig-bouton" onClick={modifier}>Modifier la décision</button>{' '}
                    {d.reviseARendre && (
                      <button className="rig-bouton" disabled={envoi} onClick={() => void imprimer(d, 'ImprimerMinute')}>Imprimer la minute seule</button>
                    )}{' '}
                    {d.imprimable && (
                      <button className="rig-bouton" disabled={envoi} onClick={() => void imprimer(d, 'ImprimerLegale')}>Impression légale</button>
                    )}
                    {d.remettable && <RemiseDecision key={d.id} decision={d.id} signee={d.signee === true} envoi={envoi}
                                                      remettre={(...choix) => imprimer(d, 'Remettre', ...choix)} />}
                  </div>
                ) : (
                  <>
                    <AvisCroises choix={choix} />
                    <ZoneSaisir titre="Décision judiciaire" nombre={listes.length + 4}
                                requis={{ total: exigees.length, faits: exigees.filter((l) => (valeurs[l.champ] ?? '') !== '').length }}>
                      {listes.map((l) => (
                        <ChampTenu key={l.champ} libelle={l.champ} requis={l.obligatoire} erreur={enRouge[l.champ]}>{(controle) => (
                          <select {...controle} aria-label={l.champ} value={valeurs[l.champ] ?? ''} onChange={(e) => changer(l.champ, e.target.value)}>
                            <option value="">—</option>
                            {valeurs[l.champ] && !l.valeurs.some((v) => v.valeur === valeurs[l.champ])
                              && <option value={valeurs[l.champ]}>{valeurs[l.champ]} (n’est plus proposé)</option>}
                            {l.valeurs.map((v) => <option key={v.valeur} value={v.valeur}>{v.libelle}</option>)}
                          </select>
                        )}</ChampTenu>
                      ))}
                      {(['Date', 'Date prévue'] as const).map((c) => (
                        <ChampTenu key={c} libelle={c} erreur={enRouge[c]}>{(controle) => (
                          <input {...controle} type="date" value={valeurs[c] ?? ''} onChange={(e) => changer(c, e.target.value)} />
                        )}</ChampTenu>
                      ))}
                      {(['Débats publics', 'Décision publique'] as const).map((c) => (
                        <label key={c} className="rig-eg-case">
                          <input type="checkbox" checked={valeurs[c] === '1'} onChange={(e) => changer(c, e.target.checked ? '1' : '0')} />
                          <span>{c}</span>
                        </label>
                      ))}
                    </ZoneSaisir>
                    <div style={{ paddingTop: 'var(--rig-esp-2)' }}>
                      <button className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void valider(d)}>Valider</button>{' '}
                      <button className="rig-bouton rig-bouton--plat" onClick={fermer}>Annuler</button>
                    </div>
                  </>
                )}
                <Annonce texte={annonce} />
                {editions?.decision === d.id && <TableauEditionsGeste editions={editions.lignes} />}
              </Bloc>
            )}

            <Bloc titre="Décision judiciaire" teinte="orange" large>
              <ZoneLire titre="Décision judiciaire">
                <TuileLue libelle="Type de décision" valeur={d.typeDecision} />
                <TuileLue libelle="Sens général" valeur={d.sensGeneral} />
                <TuileLue libelle="Ressort" valeur={d.ressort} />
                <TuileLue libelle="Exécution provisoire" valeur={d.executionProvisoire} />
                <TuileLue libelle="Avant dire droit" valeur={d.avantDireDroit} />
                <TuileLue libelle="Contradictoire" valeur={d.contradictoire} />
                <TuileLue libelle="Date" valeur={d.date} />
                <TuileLue libelle="Date prévue" valeur={d.datePrevue} />
                <TuileLue libelle="Mise en délibéré le" valeur={d.miseEnDelibere} />
                <TuileLue libelle="Prononcé le" valeur={d.prononce} />
              </ZoneLire>
            </Bloc>

            <Bloc titre="Caractères de la décision" teinte="violet">
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 'var(--rig-esp-2)' }}>
                {caracteres(d).map(([libelle, oui]) => (
                  <span key={libelle} className={`rig-etat rig-etat--${oui ? 'ok' : 'attente'}`}>{libelle}</span>
                ))}
              </div>
            </Bloc>

            <Bloc titre="Mesures d'instruction liées" teinte="cyan">
              {d.mesures.length === 0
                ? <div className="rig-table__vide" style={{ padding: 'var(--rig-esp-3)' }}>Aucune mesure liée à cette décision.</div>
                : d.mesures.map((m) => <div key={m} className="rig-table__mono">{m}</div>)}
            </Bloc>
          </Mosaique></div>
        ) : (
          <div className="rig-table__vide" style={{ padding: 'var(--rig-esp-4)' }}>
            {vue === null ? 'Lecture des décisions…'
              : disparue ? 'La décision que vous modifiiez n’est plus dans la liste. Votre saisie n’est reportée sur aucune autre : « Repartir à vide » l’efface.'
              : 'Choisissez un appel d\'affaire dans la liste de gauche.'}
          </div>
        )}
      </section>
    </div>
  )
}

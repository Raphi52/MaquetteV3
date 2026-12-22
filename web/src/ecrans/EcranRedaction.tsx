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
// sur la decision relue. Une decision disparue se dit : aucune autre ne s'ouvre a sa place.

import { useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { BarreListe } from '../composants/BarreListe'
import { contientSansCasse } from '../criteres'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Annonce, TuileLue, ZoneLire, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'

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

const caracteres = (d: Decision): Array<[string, boolean]> => [
  ['Debats publics', d.debatsPublics],
  ['Decision publique', d.decisionPublique],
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
  const [saisie, setSaisie] = useBrouillon<Record<string, string>>(`décision ${selection ?? ''}`, {})
  // La modification est ouverte : l'ouvrir n'est pas encore saisir.
  const [enModification, setEnModification] = useRepere(`décision ${selection ?? ''} en modification`, false)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)

  useEffect(() => {
    let perime = false
    void appeler<VueRedaction>('EcranRedaction.Decisions').then((v) => {
      if (perime) return
      setVue(v)
      // Comme avant le branchement : l'ecran s'ouvre sur la premiere decision deliberee ; relue, la decision choisie reste. Celle dont une
      // saisie attend reste choisie meme absente (disparue, base en panne) : l'agent le lit au lieu d'en voir une autre a sa place.
      setSelection((avant) => (avant !== null && (Object.keys(saisie).length > 0 || v.decisions.some((x) => x.id === avant))) ? avant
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

  /** Les champs de la modification, a leurs valeurs de la base. */
  function champsDe(dec: Decision): Record<string, string> {
    const champs: Record<string, string> = {}
    for (const l of listes) champs[l.champ] = l.valeurs.find((v) => v.libelle === (LibelleDe[l.champ]?.(dec) ?? ''))?.valeur ?? ''
    champs['Date'] = versIso(dec.date)
    champs['Date prévue'] = versIso(dec.datePrevue)
    champs['Débats publics'] = dec.debatsPublics ? '1' : '0'
    champs['Décision publique'] = dec.decisionPublique ? '1' : '0'
    return champs
  }

  function modifier() {
    setAnnonce(null)
    setEnModification(true)
  }

  /** Un champ remis a sa valeur lue n'est plus une saisie. */
  function changer(dec: Decision, champ: string, valeur: string) {
    setSaisie((avant) => {
      const { [champ]: _, ...reste } = avant
      return valeur === champsDe(dec)[champ] ? reste : { ...reste, [champ]: valeur }
    })
  }

  function fermer() {
    setSaisie({})
    setEnModification(false)
  }

  async function valider(dec: Decision) {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranRedaction.Valider', dec.id, { ...champsDe(dec), ...saisie })
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { fermer(); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  const decisions = vue?.decisions ?? []
  const appels = decisions.filter((a) => a.delibere === surDelibere && contientSansCasse(`${a.numero} ${a.affaire}`, recherche.trim()))
  const d = decisions.find((x) => x.id === selection) ?? null
  const exigees = listes.filter((l) => l.obligatoire)
  // Ce que montre la modification : la decision relue, et par-dessus ce que l'agent a change.
  const valeurs = d && (enModification || Object.keys(saisie).length > 0) ? { ...champsDe(d), ...saisie } : null
  const disparue = vue?.mode === 'serveur' && selection !== null && d === null

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">
      <BarreListe classe="rig-panneau" titre="Rédaction des décisions" synthese={<><b>{appels.length}</b>{appels.length > 1 ? ' décisions' : ' décision'}</>}
                  filtre={{ valeur: recherche, changer: setRecherche, indication: 'Rechercher une affaire, un numéro…',
                            valider: () => { if (appels[0]) setSelection(appels[0].id) } }} />

      <aside className="rig-criteres rig-panneau">
        <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Appels d'affaires</div>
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
                  onClick={() => setSurDelibere(true)}>Delibere</button>
          <button className={`rig-onglet${!surDelibere ? ' rig-onglet--actif' : ''}`}
                  onClick={() => setSurDelibere(false)}>Prononce</button>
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
                : surDelibere ? 'Aucun appel d\'affaire delibere' : 'Aucun appel d\'affaire prononce'}
            </div>
          )}
        </div>
      </aside>

      <section className="rig-resultats-proc rig-panneau rig-zone--defile">
        <div className="rig-resultats-proc__entete">
          <div className="rig-kicker">Decision judiciaire</div>
          <span className="rig-resultats-proc__compte">
            {d ? `Decision judiciaire liee a ${d.documents} documents` : 'aucune decision selectionnee'}
          </span>
        </div>

        {d ? (
          <>
            {vue?.mode === 'serveur' && listes.length > 0 && (
              <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
                {valeurs === null ? (
                  <div>
                    <button className="rig-bouton" onClick={modifier}>Modifier la décision</button>
                  </div>
                ) : (
                  <>
                    <div className="rig-kicker">Décision judiciaire — Valider</div>
                    <ZoneSaisir titre="Décision judiciaire" nombre={listes.length + 4}
                                requis={{ total: exigees.length, faits: exigees.filter((l) => (valeurs[l.champ] ?? '') !== '').length }}>
                      {listes.map((l) => (
                        <label key={l.champ} className="rig-saisie-champ">
                          <span className="rig-saisie-champ__libelle">{l.champ}{l.obligatoire && <span className="rig-saisie-champ__requis">requis</span>}</span>
                          <select className="rig-saisie-champ__saisie" aria-label={l.champ} value={valeurs[l.champ] ?? ''}
                                  onChange={(e) => changer(d, l.champ, e.target.value)}>
                            <option value="">—</option>
                            {valeurs[l.champ] && !l.valeurs.some((v) => v.valeur === valeurs[l.champ])
                              && <option value={valeurs[l.champ]}>{valeurs[l.champ]} (n’est plus proposé)</option>}
                            {l.valeurs.map((v) => <option key={v.valeur} value={v.valeur}>{v.libelle}</option>)}
                          </select>
                        </label>
                      ))}
                      {(['Date', 'Date prévue'] as const).map((c) => (
                        <label key={c} className="rig-saisie-champ">
                          <span className="rig-saisie-champ__libelle">{c}</span>
                          <input className="rig-saisie-champ__saisie" type="date" value={valeurs[c] ?? ''}
                                 onChange={(e) => changer(d, c, e.target.value)} />
                        </label>
                      ))}
                      {(['Débats publics', 'Décision publique'] as const).map((c) => (
                        <label key={c} className="rig-eg-case">
                          <input type="checkbox" checked={valeurs[c] === '1'} onChange={(e) => changer(d, c, e.target.checked ? '1' : '0')} />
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
              </div>
            )}

            <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
              <ZoneLire titre="Decision judiciaire">
                <TuileLue libelle="Type de decision" valeur={d.typeDecision} />
                <TuileLue libelle="Sens general" valeur={d.sensGeneral} />
                <TuileLue libelle="Ressort" valeur={d.ressort} />
                <TuileLue libelle="Execution provisoire" valeur={d.executionProvisoire} />
                <TuileLue libelle="Avant dire droit" valeur={d.avantDireDroit} />
                <TuileLue libelle="Contradictoire" valeur={d.contradictoire} />
                <TuileLue libelle="Date" valeur={d.date} />
                <TuileLue libelle="Date prevue" valeur={d.datePrevue} />
                <TuileLue libelle="Mise en delibere le" valeur={d.miseEnDelibere} />
                <TuileLue libelle="Prononce le" valeur={d.prononce} />
              </ZoneLire>
            </div>

            <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
              <div className="rig-kicker">Caracteres de la decision</div>
              {/* Le bloc parent est une colonne flexible : sans ce conteneur,
                  chaque pastille serait etiree sur toute la largeur. */}
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 'var(--rig-esp-2)' }}>
                {caracteres(d).map(([libelle, oui]) => (
                  <span key={libelle} className={`rig-etat rig-etat--${oui ? 'ok' : 'attente'}`}>{libelle}</span>
                ))}
              </div>
            </div>

            <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
              <div className="rig-kicker">Mesures d'instruction liees</div>
              {d.mesures.length === 0
                ? <div className="rig-table__vide" style={{ padding: 'var(--rig-esp-3)' }}>Aucune mesure liee a cette decision.</div>
                : d.mesures.map((m) => <div key={m} className="rig-table__mono">{m}</div>)}
            </div>
          </>
        ) : (
          <div className="rig-table__vide" style={{ padding: 'var(--rig-esp-4)' }}>
            {vue === null ? 'Lecture des decisions…'
              : disparue ? 'La décision que vous modifiiez n’est plus dans la liste. Votre saisie n’est reportée sur aucune autre : « Repartir à vide » l’efface.'
              : 'Choisissez un appel d\'affaire dans la liste de gauche.'}
          </div>
        )}
      </section>
    </div>
  )
}

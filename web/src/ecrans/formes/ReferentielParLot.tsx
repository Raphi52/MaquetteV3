// LE MODE « PAR LOT » D'UN REFERENTIEL (lot 21 du plan-0b5d53ce, 05/12/2026 ; exigence 2 du plan : « chaque saisie unitaire a aussi son mode par
// lot, plusieurs dossiers d'un coup, resultat ligne par ligne »). Une table de reference (clients en compte, tiers payeurs) se traite par lot :
//  - LES LIGNES COCHEES : ce qui leur est commun (les colonnes et les champs de section que leurs fiches laissent modifier) se saisit UNE fois.
//    « Enregistrer le lot » joue la modification sur chacune (Modifier, ses ids), « Vérifier le lot » ses controles sans rien ecrire,
//    « Supprimer le lot » sa suppression, et chaque geste nomme du descripteur (Agir) se joue sur chacune ;
//  - LES LIGNES NEUVES : une ligne par objet a creer, ses colonnes dans la ligne, ses champs de section (sectionsAjout du groupe) saisis une
//    fois ; « Enregistrer les lignes neuves » joue l'ajout (Ajouter) sur chacune.
// Chaque ligne rend son resultat, sans arreter les autres : ecrite (decochee, ou retiree), ou refusee en rouge avec son message et les champs
// qu'elle nomme. Le geste de chaque ligne est celui de la saisie unitaire : le meme ecrivain, sa propre transaction, ses propres controles.
// FicheParLot.tsx (la fiche par lot) ne sert pas ici : sa forme est une Fiche (un geste Enregistrer), une table a des colonnes et un Ajouter.
// Le calcul « ce que la ligne laisse modifier » est celui de FicheParLot (useModifiables), lu ici sur les colonnes (modifiablesDeRef).
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : les lignes cochees, le commun, les lignes neuves et leur groupe reviennent. Une ligne se
// decoche, une ligne neuve sort de la grille, des qu'elle est ecrite ; celle dont la reponse manque ne repart que si l'agent le demande.

import { useRef, useState, type ReactNode } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../../brouillons'
import { BarreSelection, EnteteListe, ListeModerne, PiedListe } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  SAISIES_QUI_RESTENT,
  Annonce, BlocDeChamps, ChampSaisie, NoteRecherche, Provenance, SectionsEnBlocs, TableLignes, champLu, cleChamp, cleLigne, deLaBase, envoyerGeste, erreursDeChamps,
  figee, refus, saisissable, synthese, useAnnonce, useErreurs, type Erreurs, type FicheVue, type LignesTenues,
  type Saisies, type TypeGesteVue,
  EnvoiInterrompu, aPuEcrire, actionsCopieLignes, resultatInconnu, sansFichiers, useCocheesVisibles, useEnvois,
} from './commun'
import { useRechercheEtFacettes } from './facettes'
import { SANS_CRITERE, useModifiables, type Modifiables } from './FicheParLot'
import { Intitule } from '../../composants/Vignette'

const pluriel = (n: number, un: string, plusieurs: string) => `${n} ${n > 1 ? plusieurs : un}`

/** Sans la cle : les erreurs restantes (une cle corrigee ne reste pas en rouge). */
const sans = (erreurs: Erreurs, cle: string): Erreurs => Object.fromEntries(Object.entries(erreurs).filter(([c]) => c !== cle))

/**
 * Ce qu'une ligne de la table laisse modifier : ses colonnes (libelle nu) et ses champs de section (« Section › libelle ») que sa fiche dit
 * modifiables. Une fiche lue en lecture seule ne laisse rien ; sans fiche lue, tout champ, sauf sur une ligne figee (comme FicheParLot).
 */
export function modifiablesDeRef(d: DescripteurEcranVue, fiche: FicheVue | null, etat: string): Modifiables {
  if (!fiche) return figee(etat) ? new Set() : 'tous'
  if (fiche.lectureSeule) return new Set()
  const cles = new Set<string>()
  for (const c of d.colonnes)
    if (fiche.sections.some((s) => s.champs.some((x) => x.libelle === c.libelle && x.modifiable))) cles.add(c.libelle)
  for (const s of d.sections)
    for (const c of s.champs) if (champLu(fiche, s.titre, c.libelle)?.modifiable) cles.add(cleChamp(s.titre, c.libelle))
  return cles
}

/** Une ligne neuve : ses colonnes (libelle nu) saisies dans la ligne. */
interface LigneNeuve { cle: number; valeurs: Saisies }

/** Le refus d'une ligne neuve : son message, et ses champs en rouge (libelle nu pour une colonne, « Section › libelle » pour une section). */
interface RefusNeuve { message: string; champs: Erreurs }

export function ReferentielParLot({ d, lues, mode }: { d: DescripteurEcranVue; lues: LignesTenues; mode: ReactNode }) {
  const { vue, lignes, relire } = lues
  const [texte, poserTexte] = useRepere('lot : recherche', '')
  const { visibles, enBase, filtre, etablie, facettes } = useRechercheEtFacettes(d, lues, texte, SANS_CRITERE, { garde: 'lot : filtres' })
  const communsGardes = { ...SAISIES_QUI_RESTENT, jamaisGarde: sansFichiers(d.sections) }
  const [communs, poserCommuns] = useBrouillon<Saisies>('lot : champs communs', {}, communsGardes)
  const [occupe, poserOccupe] = useState(false)
  const [annonce, annoncer] = useAnnonce()
  const rouges = useErreurs()
  const [neuves, poserNeuves] = useBrouillon<LigneNeuve[]>('lot : lignes neuves', [])
  const envoisNeuves = useEnvois('lot : lignes neuves : envoi')
  const interrompue = (n: LigneNeuve) => envoisNeuves.interrompues.includes(String(n.cle))
  const finir = useFinDeSaisie()
  const suivante = useRef(0)
  const [groupeGarde, poserGroupeNeuves] = useRepere<string | null>('lot : groupe des lignes neuves', null)
  const groupeNeuves = groupeGarde !== null && d.groupes.includes(groupeGarde) ? groupeGarde : d.groupes[0] ?? d.titre
  const [communsNeuves, poserCommunsNeuves] = useBrouillon<Saisies>('lot : champs communs des lignes neuves', {}, communsGardes)
  const [refusNeuves, poserRefusNeuves] = useState<Record<number, RefusNeuve>>({})
  const [rougesCommunsNeuves, poserRougesCommunsNeuves] = useState<Erreurs>({})

  // Resserrees sur les lignes affichees (plan-d19f5870, lot 2) : un filtre ne laisse jamais une ligne masquee cochee.
  const coches = useCocheesVisibles('lot : lignes cochées', lues, visibles, etablie, { cochable: (l) => !l.erreur && (deLaBase(vue, l) || !figee(l.etat)) })
  const { choisies } = coches
  const modifiables = useModifiables(d, vue, choisies, (fiche, etat) => modifiablesDeRef(d, fiche, etat))
  // Ce qui se saisit une fois pour les lignes cochees : les colonnes et les champs de section qu'une ligne au moins laisse modifier.
  const colonnesCommunes = d.colonnes.filter((c) => modifiables.saisit(c.libelle))
  const sectionsCommunes = d.sections.filter(saisissable)
    .map((s) => ({ ...s, champs: s.champs.filter((c) => c.type !== 'Tableau' && modifiables.saisit(cleChamp(s.titre, c.libelle))) }))
    .filter((s) => s.champs.length > 0)
  const offerts = new Set([...colonnesCommunes.map((c) => c.libelle), ...sectionsCommunes.flatMap((s) => s.champs.map((c) => cleChamp(s.titre, c.libelle)))])
  // Une valeur commune non vide, qui se saisit encore (une ligne decochee ne la porte plus).
  const valeurs: Saisies = Object.fromEntries(Object.entries(communs).filter(([c, v]) => v.trim() !== '' && offerts.has(c)))
  const aEnvoyer = choisies.filter((l) => deLaBase(vue, l))
  const changerCommun = (cle: string, v: string) => { poserCommuns((avant) => ({ ...avant, [cle]: v })); rouges.retirer(cle) }

  // Les lignes neuves : les champs de section de leur groupe (sectionsAjout, sans les colonnes, saisies dans la ligne).
  const estColonne = (libelle: string) => d.colonnes.some((c) => c.libelle === libelle)
  const sectionsNeuves = (d.sectionsAjout?.[groupeNeuves] ?? []).flatMap((t) => d.sections.filter((s) => s.titre === t))
    .map((s) => ({ ...s, champs: s.champs.filter((c) => !estColonne(c.libelle)) }))
    .filter(saisissable)

  // Le lot joue un geste par ligne cochee de la base : chacune sa transaction, son resultat (ecrite, ou refusee en rouge sur sa ligne et ses champs).
  const lot = async (libelle: string, type: TypeGesteVue, nom: string | undefined, envoyees: Saisies, verifier: boolean) => {
    if (aEnvoyer.length === 0) { annoncer(refus(libelle, `sur ${pluriel(choisies.length, 'ligne', 'lignes')} : rien n’est enregistré`)); return }
    if (type === 'Modifier' && Object.keys(envoyees).length === 0) {
      annoncer({ refus: `« ${libelle} » : aucun champ n’est saisi pour le lot, rien n’est envoyé.` })
      return
    }
    const rougesLot: Record<string, string> = {}
    let faites = 0
    let enRouge = 0
    poserOccupe(true)
    try {
      for (const l of aEnvoyer) {
        if (!verifier) coches.suivi.partir([l])
        const r = await envoyerGeste(d, { type, nom, groupe: l.groupe, ids: [l.id], valeurs: envoyees, verifier })
        // Ecrite, elle se decoche aussitot ; refusee, elle reste cochee, a corriger puis a rejouer.
        if (!verifier) coches.suivi.revenir([l], aPuEcrire(r))
        if (r !== null && !r.sansEcrivain && (r.fait || r.controlesPasses)) { faites++; continue }
        enRouge++
        rougesLot[cleLigne(l)] = (r === null ? 'Le pont n’a pas répondu : rien n’est enregistré pour cette ligne.'
          : (r.erreurs ?? []).map((e) => e.message).join(' ') || r.message)
        if (r !== null) Object.assign(rougesLot, erreursDeChamps(r))
      }
    } finally {
      poserOccupe(false)
    }
    rouges.poser(rougesLot as Erreurs)
    const compte = `« ${libelle} » : ${verifier ? pluriel(faites, 'ligne vérifiée, rien n’est écrit', 'lignes vérifiées, rien n’est écrit') : pluriel(faites, 'ligne traitée', 'lignes traitées')}`
      + (enRouge > 0 ? ` ; ${pluriel(enRouge, 'ligne refusée', 'lignes refusées')}, en rouge, rien d’écrit pour ${enRouge > 1 ? 'elles' : 'elle'}` : '') + '.'
    annoncer(enRouge > 0 ? { refus: compte } : compte)
    if (!verifier && faites > 0) relire()
  }

  // Les lignes neuves : un Ajouter par ligne, ses colonnes et les champs de section communs. Une ligne ajoutee sort de la grille ; une refusee y reste en rouge.
  const envoyerNeuves = async (verifier: boolean) => {
    if (neuves.length === 0) { annoncer({ refus: 'Aucune ligne neuve : ajoutez-en une avant de l’enregistrer.' }); return }
    const libelle = verifier ? 'Vérifier les lignes neuves' : 'Enregistrer les lignes neuves'
    const aJouer = neuves.filter((n) => !interrompue(n))
    let reussies = 0
    const refusees: Record<number, RefusNeuve> = {}
    poserOccupe(true)
    try {
      for (const n of aJouer) {
        const colonnes = Object.fromEntries(d.colonnes.map((c) => [c.libelle, n.valeurs[c.libelle] ?? '']))
        const sections = Object.fromEntries(sectionsNeuves.flatMap((s) => s.champs.map((c): [string, string] => {
          const cle = cleChamp(s.titre, c.libelle)
          return [cle, communsNeuves[cle] ?? '']
        })))
        if (!verifier) envoisNeuves.partir([String(n.cle)])
        const r = await envoyerGeste(d, { type: 'Ajouter', groupe: groupeNeuves, ids: [], valeurs: { ...colonnes, ...sections }, verifier })
        if (!verifier) {
          if (r?.fait) { finir(); poserNeuves((avant) => avant.filter((x) => x.cle !== n.cle)) }
          if (r !== null && resultatInconnu(r)) envoisNeuves.douter([String(n.cle)])
          else envoisNeuves.revenir([String(n.cle)])
        }
        if (r !== null && !r.sansEcrivain && (r.fait || r.controlesPasses)) { reussies++; continue }
        refusees[n.cle] = r === null
          ? { message: 'Le pont n’a pas répondu : rien n’est enregistré pour cette ligne.', champs: {} }
          : { message: (r.erreurs ?? []).map((e) => e.message).join(' ') || r.message, champs: erreursDeChamps(r) }
      }
    } finally {
      poserOccupe(false)
    }
    // Les champs de section refuses se rougissent une fois, sous les champs communs ; les colonnes restent dans leur ligne.
    poserRougesCommunsNeuves(Object.fromEntries(Object.values(refusees).flatMap((r) => Object.entries(r.champs).filter(([c]) => c.includes(' › ')))))
    poserRefusNeuves(refusees)
    const enRouge = Object.keys(refusees).length
    const compte = `« ${libelle} » : ${verifier ? pluriel(reussies, 'ligne vérifiée, rien n’est écrit', 'lignes vérifiées, rien n’est écrit') : pluriel(reussies, 'ligne ajoutée', 'lignes ajoutées')}`
      + (enRouge > 0 ? ` ; ${pluriel(enRouge, 'ligne refusée', 'lignes refusées')}, en rouge, rien d’écrit pour ${enRouge > 1 ? 'elles' : 'elle'}` : '') + '.'
    annoncer(enRouge > 0 ? { refus: compte } : compte)
  }

  const ajouterNeuve = () => {
    // Apres celles qui sont revenues : deux lignes de meme cle se rempliraient ensemble.
    const cle = suivante.current = Math.max(suivante.current, ...neuves.map((n) => n.cle)) + 1
    poserNeuves((avant) => [...avant, { cle, valeurs: {} }])
  }
  const changerNeuve = (cle: number, colonne: string, v: string) => {
    poserNeuves((avant) => avant.map((n) => (n.cle === cle ? { ...n, valeurs: { ...n.valeurs, [colonne]: v } } : n)))
    poserRefusNeuves((avant) => (avant[cle] ? { ...avant, [cle]: { ...avant[cle], champs: sans(avant[cle].champs, colonne) } } : avant))
  }
  const retirerNeuve = (cle: number) => {
    poserNeuves((avant) => avant.filter((n) => n.cle !== cle))
    poserRefusNeuves((avant) => Object.fromEntries(Object.entries(avant).filter(([k]) => Number(k) !== cle)))
  }

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Referentiel" data-par-lot="oui" ref={rouges.racine}>
      <ListeModerne etiquette={`${d.titre} — par lot`}>
        <EnteteListe titre={d.titre} synthese={synthese(d, vue, lignes, { erreurs: rouges.erreurs, montrees: filtre ? visibles.length : undefined })}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }} facettes={facettes} mode={mode} />
        <p className="rig-eg-note" role="note">
          Par lot : cochez les {d.sujet}, saisissez une fois ce qui leur est commun, puis choisissez le geste. Chaque ligne est jouée seule,
          dans sa transaction : une ligne refusée passe en rouge avec son message et n’arrête pas les autres. Les lignes neuves se saisissent
          en bas : une par objet, leurs champs communs une seule fois.
        </p>
        {vue && <Provenance vue={vue} />}
        <NoteRecherche enBase={enBase} />
        <div className="rig-eg-parlot">
          <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length} erreurs={rouges.erreurs}
                       cases={coches} />
          <section className="rig-eg-parlot__communs" aria-label="Champs communs du lot">
            <Intitule balise="h3" className="rig-eg-parlot__titre">Saisis une fois pour toutes les lignes cochées</Intitule>
            {(choisies.length === 0 || modifiables.enLecture) && (
              <p className="rig-eg-note" role="note">
                {choisies.length === 0 ? 'Cochez des lignes : les champs que leurs fiches laissent modifier s’affichent ici.' : 'Lecture des fiches cochées…'}
              </p>
            )}
            {colonnesCommunes.length > 0 && (
              <BlocDeChamps titre="Colonnes des lignes cochées">
                <div className="rig-bloc__champs">
                  {colonnesCommunes.map((c) => (
                    <ChampSaisie key={c.libelle} champ={c} valeur={communs[c.libelle] ?? ''} changer={(v) => changerCommun(c.libelle, v)}
                                 erreur={rouges.erreurs[c.libelle]} />
                  ))}
                </div>
              </BlocDeChamps>
            )}
            <SectionsEnBlocs sections={sectionsCommunes} saisies={communs} erreurs={rouges.erreurs} changer={changerCommun} />
          </section>
          {d.ajout !== false && (
            <section className="rig-eg-parlot__neuves" aria-label="Lignes neuves du lot">
              <BlocDeChamps titre="Lignes neuves">
                {d.groupes.length > 1 && (
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Groupe des lignes neuves</span>
                    <select className="rig-saisie-champ__saisie" value={groupeNeuves} onChange={(e) => poserGroupeNeuves(e.target.value)}>
                      {d.groupes.map((g) => <option key={g} value={g}>{g}</option>)}
                    </select>
                  </label>
                )}
                <div className="rig-table-cadre">
                  <table className="rig-table rig-lm-table rig-eg-table rig-eg-grille">
                    <thead>
                      <tr>{d.colonnes.map((c) => <th key={c.libelle} title={c.libelle}>{c.libelle}</th>)}<th aria-label="Actions" /></tr>
                    </thead>
                    <tbody>
                      {neuves.map((n) => (
                        <tr key={n.cle} className={refusNeuves[n.cle] ? 'rig-eg-ligne--erreur' : undefined}>
                          {d.colonnes.map((c) => (
                            <td key={c.libelle}>
                              <ChampSaisie champ={c} valeur={n.valeurs[c.libelle] ?? ''} changer={(v) => changerNeuve(n.cle, c.libelle, v)}
                                           erreur={refusNeuves[n.cle]?.champs[c.libelle]} compact />
                            </td>
                          ))}
                          <td>
                            {refusNeuves[n.cle] && <span className="rig-eg-note" role="note">{refusNeuves[n.cle]?.message}</span>}
                            <button type="button" className="rig-lm-outil" onClick={() => retirerNeuve(n.cle)}>Retirer</button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <button type="button" className="rig-lm-outil" onClick={ajouterNeuve}>Ajouter une ligne neuve</button>
              </BlocDeChamps>
              <SectionsEnBlocs sections={sectionsNeuves} saisies={communsNeuves} erreurs={rougesCommunsNeuves}
                        changer={(k, v) => {
                          poserCommunsNeuves((avant) => ({ ...avant, [k]: v }))
                          poserRougesCommunsNeuves((avant) => sans(avant, k))
                        }} />
            </section>
          )}
        </div>
        {/* Les gestes sur les lignes cochees : la barre noire de selection sous la liste, a la place du compte en haut et des boutons du pied
            (decision du 09/12/2026 avec le chef du plan-0b5d53ce, conv-2427). */}
        <BarreSelection nombre={choisies.length} vider={coches.vider} actions={[
          { libelle: 'Enregistrer le lot', fort: true, desactive: occupe, agir: () => void lot('Enregistrer le lot', 'Modifier', undefined, valeurs, false) },
          { libelle: 'Vérifier le lot', desactive: occupe, agir: () => void lot('Vérifier le lot', 'Modifier', undefined, valeurs, true),
            titre: 'Joue les contrôles de RIG v2 sur chaque ligne, sans rien enregistrer' },
          ...(d.suppression !== false
            ? [{ libelle: 'Supprimer le lot', desactive: occupe, agir: () => void lot('Supprimer le lot', 'Supprimer', undefined, {}, false) }] : []),
          ...d.gestes.map((g) => ({ libelle: g, desactive: occupe, agir: () => void lot(g, 'Agir', g, {}, false) })),
          ...actionsCopieLignes(d, () => choisies),
        ]} />
        <Annonce texte={annonce} />
        {coches.reprise}
        <EnvoiInterrompu noms={neuves.flatMap((n, k) => (interrompue(n) ? [`ligne neuve ${k + 1}`] : []))} geste="Renvoyer"
                         renvoyer={() => envoisNeuves.revenir(envoisNeuves.interrompues)} />
        {/* Les lignes neuves ne se cochent pas : leurs gestes restent au pied. */}
        <PiedListe aide="Cochez des lignes et saisissez ce qui leur est commun, ou ajoutez des lignes neuves, puis choisissez le geste.">
          {d.ajout !== false && (
            <>
              <button type="button" className="rig-lm-outil" disabled={occupe || neuves.length === 0}
                      onClick={() => void envoyerNeuves(false)}>Enregistrer les lignes neuves</button>
              <button type="button" className="rig-lm-outil" disabled={occupe || neuves.length === 0}
                      onClick={() => void envoyerNeuves(true)}>Vérifier les lignes neuves</button>
            </>
          )}
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

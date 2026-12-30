// UNE FICHE PAR LOT (lot 12 du plan-0b5d53ce, 04/12/2026 ; exigence 2 du plan : « chaque saisie unitaire a aussi son mode par lot, plusieurs
// dossiers d'un coup, resultat ligne par ligne »). La forme Fiche corrige UN objet ; « Par lot » (FormeFiche.tsx) coche plusieurs lignes
// de la liste, fait saisir UNE fois ce qui leur est commun (les champs que la fiche d'une ligne cochee au moins laisse modifier, sans ses
// tableaux lus : useModifiables), puis joue le
// geste choisi -- « Enregistrer », « Vérifier » ou un geste nomme du descripteur -- sur CHAQUE ligne, l'une apres l'autre, par le geste
// unitaire (EcranGenere.Geste) : le meme ecrivain, sa propre transaction, ses propres controles. Un champ laisse vide n'est pas envoye :
// chaque fiche garde sa valeur de la base. Une ligne refusee passe en rouge avec son message (et le champ commun qu'il nomme), sans
// arreter les autres ; ecrites, les lignes se decochent et la liste est relue, les refusees restent cochees a corriger puis rejouer.
// Exemples : refuser ou reclamer plusieurs mentions en marge d'un coup (PROC_MMA), supprimer plusieurs diligences (PROC_MDIL).
// Une ligne lue dans la base se coche quel que soit son etat : l'ecrivain dit s'il la refuse (une demande close, un objet verrouille) ;
// une ligne d'exemple, seulement si elle n'est pas figee, et le lot n'en envoie aucune (la demonstration le dit).
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : les champs communs, la recherche et les lignes cochees reviennent. Chaque ligne se decoche
// des qu'elle est ecrite : ferme au milieu du lot, il ne reste que les autres, et celle dont la reponse manque attend l'agent (useCocheesVisibles).

import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useBrouillon, useRepere } from '../../brouillons'
import { BarreSelection, EnteteListe, ListeModerne, PiedListe } from '../../composants/ListeModerne'
import { appeler } from '../../pont'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  SAISIES_QUI_RESTENT,
  Annonce, NoteRecherche, Provenance, Sections, TableLignes, aCorriger, cleChamp, cleLigne, controlerSections, deLaBase, envoyerGeste,
  erreursDeChamps, figee, refus, saisissable, synthese, useAnnonce, useErreurs, type Erreurs, type FicheVue, type LignesTenues,
  type LigneTenue, type Saisies, type VueFicheEcran, type VueLignesEcran,
  aPuEcrire, actionsCopieLignes, sansFichiers, useCocheesVisibles,
} from './commun'
import { useRechercheEtFacettes } from './facettes'
import { Intitule } from '../../composants/Vignette'
import { blocsLarges, famillesDe, tailleDeSection } from '../../composants/blocs'
import { Bloc, Mosaique } from '../../composants/Mosaique'

/** Le lot n'a pas de panneau de criteres ; un objet stable : la recherche part a chaque nouvel objet. */
export const SANS_CRITERE: Saisies = {}

const pluriel = (n: number, un: string, plusieurs: string) => `${n} ${n > 1 ? plusieurs : un}`

/** Ce qu'une ligne laisse saisir : les cles « Section › Libelle » des champs que sa fiche dit modifiables, ou tous les champs. */
export type Modifiables = ReadonlySet<string> | 'tous'

// Comme la fiche d'un seul objet (FormeFiche, Sections) : une fiche lue en lecture seule ne laisse rien saisir, sinon ses champs
// modifiables ; sans fiche lue (ecran sans lecteur, lecture en erreur, ligne d'exemple), tout champ, sauf sur une ligne figee.
const modifiablesDe = (fiche: FicheVue | null, etat: string): Modifiables =>
  fiche ? new Set(fiche.lectureSeule ? [] : fiche.sections.flatMap((s) => s.champs.filter((c) => c.modifiable).map((c) => cleChamp(s.titre, c.libelle))))
    : figee(etat) ? new Set() : 'tous'

/**
 * Ce que les lignes cochees laissent saisir au lot (fix-ok: controle final du lot 12 du plan-0b5d53ce, 04/12/2026 -- le lot proposait
 * tout champ du descripteur hors tableaux, quand la fiche d'une mention en marge lit « Créance ou endettement » sans le laisser modifier
 * et ne lit pas « Frais postaux » : l'agent les tapait, l'ecrivain les ignorait sans rien dire ; FicheParLot.test, rouge puis vert).
 * La fiche de chaque ligne cochee de la base est lue une fois (EcranGenere.Fiche) ; un champ se saisit si une fiche au moins le laisse
 * modifier. enLecture : des fiches cochees ne sont pas encore lues. oublier : apres une ecriture, les fiches se relisent.
 * fix-ok: cause MESUREE (revue du lot 21 : « une fiche client ou tiers payeur ne passe pas par le lot ») : ce calcul ne lisait que les SECTIONS
 * d'une Fiche ; un Referentiel (clients, tiers payeurs) porte ses champs en COLONNES, lues autrement (FormeReferentiel.champDeColonne). Rendu
 * paramétrable (lireModifiables) : ReferentielParLot.tsx s'en sert sans le recopier.
 * lireModifiables : ce que la fiche lue laisse modifier, selon la forme (une Fiche : ses sections ; un Referentiel : ses colonnes, ReferentielParLot).
 */
export function useModifiables(d: DescripteurEcranVue, vue: VueLignesEcran | null, choisies: LigneTenue[],
                               lireModifiables: (fiche: FicheVue | null, etat: string) => Modifiables = modifiablesDe) {
  const [lues, poserLues] = useState<Record<string, Modifiables>>({})
  // Les fiches demandees, et la generation qui les a demandees : une lecture d'avant « oublier » ne compte plus.
  const suivi = useRef({ generation: 0, demandees: new Set<string>(), monte: true })
  useEffect(() => { suivi.current.monte = true; return () => { suivi.current.monte = false } }, [])
  const enBase = choisies.filter((l) => deLaBase(vue, l))
  const cles = enBase.map(cleLigne)
  useEffect(() => {
    const s = suivi.current
    for (const l of enBase) {
      const cle = cleLigne(l)
      if (s.demandees.has(cle)) continue
      s.demandees.add(cle)
      const generation = s.generation
      appeler<VueFicheEcran>('EcranGenere.Fiche', d.code, l.groupe, l.id).then((v) => v?.fiche ?? null, () => null).then((fiche) => {
        if (s.monte && s.generation === generation) poserLues((avant) => ({ ...avant, [cle]: lireModifiables(fiche, l.etat) }))
      })
    }
    // enBase : ses cles suffisent (un redessin rend des lignes neuves de memes cles, qui ne relisent pas leur fiche).
  }, [d.code, cles.join('\u0001')])
  // Une ligne d'exemple n'a pas de fiche lue : elle laisse saisir ce que sa fiche montre, tout champ.
  const parLigne = choisies.map((l) => deLaBase(vue, l) ? lues[cleLigne(l)] : lireModifiables(null, l.etat))
  const oublier = () => { suivi.current.generation++; suivi.current.demandees.clear(); poserLues({}) }
  return {
    saisit: (cle: string) => parLigne.some((m) => m === 'tous' || (m !== undefined && m.has(cle))),
    enLecture: parLigne.some((m) => m === undefined),
    oublier,
  }
}

export function FicheParLot({ d, lues, mode }: { d: DescripteurEcranVue; lues: LignesTenues; mode: ReactNode }) {
  const { vue, lignes, relire } = lues
  const [texte, poserTexte] = useRepere('lot : recherche', '')
  const { visibles, enBase, filtre, etablie, facettes } = useRechercheEtFacettes(d, lues, texte, SANS_CRITERE, { garde: 'lot : filtres' })
  const [saisies, poserSaisies] = useBrouillon<Saisies>('lot : champs communs', {}, { ...SAISIES_QUI_RESTENT, jamaisGarde: sansFichiers(d.sections) })
  const [occupe, poserOccupe] = useState(false)
  const [annonce, annoncer] = useAnnonce()
  const rouges = useErreurs()
  // Ce que l'ecrivain a PROPOSE pour une ligne refusee (ResultatGeste.Propositions : les articles d'une mention en marge a valider,
  // EcrivainMentionsEnMarge), par cleLigne, avec le geste et les champs communs qui l'ont obtenu. Montre sur SA ligne, il repart pour elle
  // seule au lot suivant joue avec les MEMES champs communs (comme le second « Enregistrer » de la fiche, FormeFiche.montrer) ; un champ
  // commun change le perime : des articles proposes pour une validation ne se facturent pas a un refus.
  // fix-ok: mesure (lot 12 du plan-0b5d53ce, 04/12/2026, controle final) -- le lot ignorait r.propositions : chaque mention validee par lot
  // etait refusee « Vérifiez-les » sans que ses articles soient montres ni renvoyables (FicheParLot.test, rouge puis vert).
  const [proposees, poserProposees] = useState<Record<string, { pour: string; valeurs: Saisies }>>({})

  // Resserrees sur les lignes affichees (plan-d19f5870, lot 2) : un filtre ne laisse jamais une ligne masquee cochee.
  const coches = useCocheesVisibles('lot : lignes cochées', lues, visibles, etablie, { cochable: (l) => !l.erreur && (deLaBase(vue, l) || !figee(l.etat)) })
  const { choisies } = coches
  const modifiables = useModifiables(d, vue, choisies)
  // Ce qui se saisit une fois pour le lot : les champs que la fiche d'une ligne cochee au moins laisse modifier, sans les tableaux (ils
  // se lisent dans chaque fiche). Rien de coche : rien a saisir.
  const sections = d.sections.filter(saisissable)
    .map((s) => ({ ...s, champs: s.champs.filter((c) => c.type !== 'Tableau' && modifiables.saisit(cleChamp(s.titre, c.libelle))) }))
    .filter((s) => s.champs.length > 0)
  const [familles, larges] = [famillesDe(sections.map((s) => s.titre)), blocsLarges(sections.map(tailleDeSection))]
  const offerts = new Set(sections.flatMap((s) => s.champs.map((c) => cleChamp(s.titre, c.libelle))))
  // Une saisie d'un champ qui n'est plus offert (ses lignes decochees) ne part pas.
  const valeurs = Object.fromEntries(Object.entries(saisies).filter(([c, v]) => v.trim() !== '' && offerts.has(c)))
  const changer = (cle: string, v: string) => {
    poserSaisies((avant) => ({ ...avant, [cle]: v }))
    rouges.retirer(cle, cle.split(' › ')[0]!)
  }

  const jouer = async (nom: string | undefined, verifier: boolean) => {
    const libelle = verifier ? 'Vérifier le lot' : nom ?? 'Enregistrer le lot'
    // Les formats de ce qui est saisi d'abord (un champ vide garde la valeur de chaque fiche : seul l'ecrivain dit s'il manque).
    const fautives = controlerSections(sections, (s, c) => {
      const v = saisies[cleChamp(s.titre, c.libelle)]
      return v === undefined ? null : { valeur: v, saisie: true }
    }, false)
    rouges.poser(fautives)
    if (Object.keys(fautives).length > 0) { annoncer({ refus: aCorriger(Object.keys(fautives).length) }); return }
    if (nom === undefined && Object.keys(valeurs).length === 0) {
      annoncer({ refus: `« ${libelle} » : aucun champ n’est saisi pour le lot, rien n’est envoyé.` })
      return
    }
    const aEnvoyer = choisies.filter((l) => deLaBase(vue, l))
    if (aEnvoyer.length === 0) { annoncer(refus(libelle, `sur ${pluriel(choisies.length, 'ligne', 'lignes')} : rien n’est enregistré`)); return }

    const rougesLot: Record<string, string> = {}
    let faites = 0, enRouge = 0
    // Le geste et les champs communs de cet envoi : les propositions d'un envoi ne repartent qu'avec les memes.
    const pour = JSON.stringify([nom ?? '', Object.entries(valeurs).sort(([a], [b]) => a.localeCompare(b))])
    const gardees = { ...proposees }
    poserOccupe(true)
    try {
      for (const l of aEnvoyer) {
        const cle = cleLigne(l)
        const reprises = gardees[cle]?.pour === pour ? gardees[cle].valeurs : {}
        delete gardees[cle]
        if (!verifier) coches.suivi.partir([l])
        const r = await envoyerGeste(d, { type: 'Enregistrer', nom, groupe: l.groupe, ids: [l.id], valeurs: { ...reprises, ...valeurs }, verifier })
        // Ecrite, elle se decoche aussitot ; refusee, elle reste cochee, a corriger puis a rejouer.
        if (!verifier) coches.suivi.revenir([l], aPuEcrire(r))
        if (r !== null && !r.sansEcrivain && (r.fait || r.controlesPasses)) {
          // Verifiee avec ses propositions : « Enregistrer le lot » les renverra.
          if (verifier && Object.keys(reprises).length > 0) gardees[cle] = { pour, valeurs: reprises }
          faites++
          continue
        }
        enRouge++
        // Une proposition pour un champ que le lot laisse vide : montree sur la ligne, gardee pour elle ; le champ commun ne passe pas en
        // rouge pour elle (il n'y a rien a y taper).
        const proposes = Object.entries(r?.propositions ?? {}).filter(([c, v]) => v.trim() !== '' && !(c in valeurs))
        if (proposes.length > 0 || Object.keys(reprises).length > 0)
          gardees[cle] = { pour, valeurs: { ...reprises, ...Object.fromEntries(proposes) } }
        rougesLot[cle] = (r === null ? 'Le pont n’a pas répondu : rien n’est enregistré pour cette ligne.'
          : (r.erreurs ?? []).map((e) => e.message).join(' ') || r.message)
          + (proposes.length === 0 ? '' : ` Proposé pour cette ligne — ${proposes.map(([c, v]) => `${c} : ${v.replace(/\n/g, ' ; ')}`).join(' — ')}.`
            + ' Rejouez le lot sans changer les champs communs pour les enregistrer, ou ouvrez sa fiche pour les corriger.')
        if (r !== null) Object.assign(rougesLot, Object.fromEntries(Object.entries(erreursDeChamps(r)).filter(([c]) => !proposes.some(([p]) => p === c))))
      }
    } finally {
      poserOccupe(false)
    }
    poserProposees(gardees)
    rouges.poser(rougesLot as Erreurs)
    const exemples = choisies.length - aEnvoyer.length
    const compte = `« ${libelle} » : ${verifier ? pluriel(faites, 'ligne vérifiée, rien n’est écrit', 'lignes vérifiées, rien n’est écrit') : pluriel(faites, 'ligne traitée', 'lignes traitées')}`
      + (enRouge > 0 ? ` ; ${pluriel(enRouge, 'ligne refusée', 'lignes refusées')}, en rouge, rien d’écrit pour ${enRouge > 1 ? 'elles' : 'elle'}` : '')
      + (exemples > 0 ? ` ; ${pluriel(exemples, 'ligne d’exemple non envoyée', 'lignes d’exemple non envoyées')}` : '') + '.'
    annoncer(enRouge > 0 ? { refus: compte } : compte)
    if (!verifier && faites > 0) {
      modifiables.oublier()
      relire()
    }
  }

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Fiche" data-par-lot="oui" ref={rouges.racine}>
      <ListeModerne etiquette={`${d.titre} — par lot`}>
        <EnteteListe titre={d.titre} synthese={synthese(d, vue, lignes, { erreurs: rouges.erreurs, montrees: filtre ? visibles.length : undefined })}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }} facettes={facettes} mode={mode} />
        <p className="rig-eg-note" role="note">
          Par lot : cochez les {d.sujet}, saisissez une fois ce qui leur est commun, puis choisissez le geste. Chaque ligne est jouée seule,
          dans sa transaction, comme sa fiche : une ligne refusée passe en rouge avec son message et n’arrête pas les autres. Un champ laissé
          vide garde la valeur de chaque fiche.
        </p>
        {vue && <Provenance vue={vue} />}
        <NoteRecherche enBase={enBase} />
        {/* Le conteneur du lot de SaisieParLot (rig-eg-parlot) : la liste a cocher garde sa hauteur au-dessus des champs communs. Sans lui,
            le cadre de la table (flex 1, hauteur minimale 0) cedait toute la place aux sections : capture du bureau cache, 04/12/2026. */}
        <div className="rig-eg-parlot">
          <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length} erreurs={rouges.erreurs}
                       cases={coches} />
          <section className="rig-eg-parlot__communs" aria-label="Champs communs du lot">
            <Intitule balise="h3" className="rig-eg-parlot__titre">Saisis une fois pour toutes les lignes cochées</Intitule>
            {(choisies.length === 0 || modifiables.enLecture || sections.length === 0) && (
              <p className="rig-eg-note" role="note">
                {choisies.length === 0 ? 'Cochez des lignes : les champs que leurs fiches laissent modifier s’affichent ici.'
                  : modifiables.enLecture ? 'Lecture des fiches cochées…'
                    : 'Les fiches cochées ne laissent rien modifier : seuls les gestes nommés s’y jouent.'}
              </p>
            )}
            {sections.length > 0 && (
              <Mosaique>
                {sections.map((s, i) => (
                  <Bloc key={s.titre} titre={s.titre} teinte={familles[i]!.teinte} large={larges[i]} enErreur={!!rouges.erreurs[s.titre]}>
                    <Sections sections={[s]} sansCadre saisies={saisies} erreurs={rouges.erreurs} changer={changer} />
                  </Bloc>
                ))}
              </Mosaique>
            )}
          </section>
        </div>
        {/* Les gestes sur les lignes cochees : la barre noire de selection sous la liste, a la place du compte en haut et des boutons du pied
            (decision du 09/12/2026 avec le chef du plan-0b5d53ce, conv-2427). */}
        <BarreSelection nombre={choisies.length} vider={coches.vider} actions={[
          { libelle: 'Enregistrer le lot', fort: true, desactive: occupe, agir: () => void jouer(undefined, false) },
          { libelle: 'Vérifier le lot', desactive: occupe, agir: () => void jouer(undefined, true),
            titre: 'Contrôle chaque ligne sans rien enregistrer' },
          ...d.gestes.map((g) => ({ libelle: g, desactive: occupe, agir: () => void jouer(g, false) })),
          ...actionsCopieLignes(d, () => choisies),
        ]} />
        <Annonce texte={annonce} />
        {coches.reprise}
        <PiedListe aide="Cochez des lignes, saisissez ce qui leur est commun, puis choisissez le geste." />
      </ListeModerne>
    </div>
  )
}

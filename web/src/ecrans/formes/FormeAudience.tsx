// FORME « AUDIENCE » : composition, preparation, convocations, retour d'audience, deliberes. On CHOISIT l'audience
// (ses parametres de la fiche RIG v2 : la date, la chambre ou le cabinet), on voit les affaires au role, et on joue le
// geste de la fiche (decision, renvoi, convocation...) sur les affaires cochees, ou sur une affaire par son menu. Le geste
// va a l'ecrivain de la procedure (type Decider, son nom, les parametres de l'audience) ; ecrit, le role est relu (plan
// « RIG v3 100 % fonctionnel », lot 2). Sans ecrivain, il ne change rien et le dit.
// LA BASE (lot 2) : quand le lecteur sait chercher, le texte et les parametres de l'audience (au libelle du descripteur)
// choisissent le role DANS la base (useRecherche) ; une affaire se deplie sur SA fiche lue, en lecture (FicheLue).
// LES CHAMPS ROUGES (lot 16 du plan-0b5d53ce, 04/12/2026, mecanisme du lot 1) : les parametres se controlent avant l'envoi
// (controlerChamps : exige vide, format faux), en rouge sous le champ ; un refus de l'ecrivain met en rouge le parametre qu'il nomme
// (ResultatGesteVue.erreurs sans id) et chaque affaire qu'il refuse (avec son id), et la synthese compte « À corriger : N ».
// PAR LOT (lot 16, exigence 2 du plan : « plusieurs dossiers d'un coup, resultat ligne par ligne ») : plusieurs affaires cochees
// partent par la route des lots (EcranGenere.Lot) -- une affaire par ligne, chacune dans SA transaction, les parametres de
// l'audience en valeurs communes. Une affaire refusee passe en rouge avec son message et n'annule pas les autres. Les controles qui
// portent sur la SELECTION ENTIERE (une instance cochee deux fois aux convocations, OPE_CITATIONS.cs:306-318) se jouent d'abord sur
// toute la selection, sans rien ecrire (« Vérifier ») : une affaire qu'ils refusent reste en rouge, hors du lot ; un refus qui ne
// nomme aucune affaire (le parametre manque, la maquette n'a pas d'huissier) arrete tout, comme RIG v2. Une seule affaire : le geste
// unitaire, comme avant. fix-ok: mesure (lot 16) -- un renvoi sur dix affaires dont une verrouillee etait refuse en entier, une phrase
// en bas d'ecran, sans dire laquelle.
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : l'audience choisie, la recherche et les affaires cochees reviennent ; d'un lot joue a
// moitie, les seules affaires qui restent a ecrire (useCocheesVisibles, suivi).

import { useState } from 'react'
import { useBrouillon, useRepere } from '../../brouillons'
import { BarreSelection, EnteteListe, ListeModerne, PiedListe } from '../../composants/ListeModerne'
import { appeler } from '../../pont'
import type { ChampEcranVue, DescripteurEcranVue } from '../../plan/types'
import {
  SAISIES_QUI_RESTENT,
  Annonce, ChampSaisie, FicheLue, NoteRecherche, Provenance, TableLignes, aCorriger, cleLigne, controlerChamps, envoyerGeste,
  erreursDeChamps, erreursDeLignes, figee, gestesDe, refus, synthese, useAnnonce, useErreurs, useGesteEnLot, useLignes,
  versLaBase, type EditionGesteVue, type Erreurs, type LigneTenue, type ResultatGesteVue, type Saisies,
  actionsCopieLignes, sansFichiersParmi, useSaisiesAVue, useCocheesVisibles,
} from './commun'
import { useRechercheEtFacettes } from './facettes'
import { lisible } from './FormeReferentiel'
import type { ResultatLotVue } from './SaisieParLot'
import { TableauEditionsGeste } from './TableauEditionsGeste'
import { Intitule } from '../../composants/Vignette'

const pluriel = (n: number, un: string, plusieurs: string) => `${n} ${n > 1 ? plusieurs : un}`

/** L'audience choisie dans la synthese, comme l'agent l'ecrit : une date en jj/mm/aaaa (lisible), une case cochee par son libelle.
 *  Lot 55 du plan-0b5d53ce : la synthese de Composition montrait « audience 2026-05-20 », la valeur brute du champ date. */
const enClair = (p: ChampEcranVue, v: string) => (p.type === 'Case' ? p.libelle : lisible(p, v))

export function FormeAudience({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const [audience, poserAudience] = useBrouillon<Saisies>('audience', {}, { ...SAISIES_QUI_RESTENT, jamaisGarde: sansFichiersParmi(d.parametres) })
  useSaisiesAVue(audience)
  const [texte, poserTexte] = useRepere('recherche', '')
  const [annonce, annoncer] = useAnnonce()
  const [occupe, poserOccupe] = useState(false)
  // En rouge : les parametres de l'audience (par libelle) et les affaires refusees (par cleLigne).
  const rouges = useErreurs()
  // Les editions que le geste a mises dans la file (ResultatGesteVue.editions), comme FormeFile : l'impression legale y montre les minutes,
  // avec « Visualiser » (lot 4 du plan-e9308773 ; RIG v2 ouvre son tableau des editions apres l'impression legale, OPE_IMPLEG.cs:367-404).
  const [editions, poserEditions] = useState<EditionGesteVue[]>([])

  // Les parametres choisissent le role dans la base ; a l'ecran, seul le texte filtre (une date ne se lit pas dans une ligne).
  const { visibles, enBase, filtre, etablie, facettes } = useRechercheEtFacettes(d, lues, texte, audience, { criteresALEcran: false, garde: 'filtres' })
  // Resserrees sur les lignes affichees (plan-d19f5870, lot 2) : un filtre ne laisse jamais une ligne masquee cochee.
  const coches = useCocheesVisibles('affaires cochées', lues, visibles, etablie)
  const { choisies } = coches
  const choix = d.parametres.filter((p) => (audience[p.libelle] ?? '').trim() !== '').map((p) => enClair(p, (audience[p.libelle] ?? '').trim()))
  const enLot = useGesteEnLot(d, vue, annoncer)
  const remplies = () => Object.fromEntries(Object.entries(audience).filter(([, v]) => v.trim() !== ''))
  const demonstration = (geste: string) => (n: number) => refus(geste, `sur ${n} affaire${n > 1 ? 's' : ''} : le rôle n’est pas modifié`)

  // UNE affaire (ou une procedure qui ne se traite pas par lot) : le geste unitaire, ses refus en rouge.
  const jouerUne = async (geste: string, visees: LigneTenue[]) => {
    const resultats = await enLot('Decider', geste, visees, audience, demonstration(geste), relire, coches.suivi)
    poserEditions(resultats.flatMap((x) => x.resultat.editions ?? []))
    rouges.poser(Object.assign({}, erreursDeLignes(resultats), ...resultats.map((x) => erreursDeChamps(x.resultat))))
  }

  // PLUSIEURS affaires : les controles de la selection entiere, puis une affaire par ligne (route des lots), groupe par groupe.
  const jouerParLot = async (geste: string, visees: LigneTenue[]) => {
    const groupes = [...new Set(visees.map((l) => l.groupe))]
    const enBaseGroupes = groupes.filter((g) => versLaBase(vue, { type: 'Decider', groupe: g, ids: visees.filter((l) => l.groupe === g).map((l) => l.id), valeurs: {} }))
    if (enBaseGroupes.length === 0) { annoncer(demonstration(geste)(visees.length)); return }
    const rougesLot: Record<string, string> = {}
    let faites = 0, refusees = 0, horsLot = 0
    const messages: string[] = []
    const posees: EditionGesteVue[] = []
    poserOccupe(true)
    try {
      for (const groupe of enBaseGroupes) {
        const duGroupe = visees.filter((l) => l.groupe === groupe)
        // 1. Les controles de toute la selection, rien d'ecrit ; les affaires qu'ils refusent sortent du lot, et les controles se rejouent
        //    sur les autres (une instance cochee deux fois peut suivre une affaire refusee) jusqu'a passer, au plus une fois par affaire.
        let aJouer = duGroupe
        let arret = false
        for (let tour = 0; tour <= duGroupe.length && aJouer.length > 0; tour++) {
          const verifie = await envoyerGeste(d, { type: 'Decider', nom: geste, groupe, ids: aJouer.map((l) => l.id), valeurs: remplies(), verifier: true })
          if (verifie === null) { messages.push(`${groupe} : ${refus(geste, ': le pont n’a pas répondu, rien n’est enregistré')}`); arret = true; break }
          if (verifie.sansEcrivain) { messages.push(`${groupe} : ${demonstration(geste)(aJouer.length)}`); arret = true; break }
          if (verifie.fait || verifie.controlesPasses) break
          const erreurs = verifie.erreurs ?? []
          const parLigne = erreurs.filter((e) => e.id)
          const fautives = new Set(parLigne.map((e) => e.id))
          if (parLigne.length === 0 || parLigne.length < erreurs.length || !aJouer.some((l) => fautives.has(l.id ?? ''))) {
            // Un refus qui ne nomme pas (seulement) des affaires : rien ne part, le parametre ou la phrase en rouge.
            Object.assign(rougesLot, erreursDeChamps(verifie), erreursDeLignes([{ groupe, resultat: verifie }]))
            messages.push(`${groupe} : ${verifie.message}`)
            refusees += aJouer.length
            arret = true
            break
          }
          Object.assign(rougesLot, erreursDeLignes([{ groupe, resultat: verifie }]))
          horsLot += aJouer.filter((l) => fautives.has(l.id ?? '')).length
          aJouer = aJouer.filter((l) => !fautives.has(l.id ?? ''))
        }
        if (arret || aJouer.length === 0) continue
        // 2. Une affaire par ligne, chacune dans sa transaction.
        let lot: ResultatLotVue | null
        coches.suivi.partir(aJouer)
        try {
          lot = await appeler<ResultatLotVue>('EcranGenere.Lot', d.code, groupe, 'Decider', geste, remplies(),
            aJouer.map((l) => ({ cle: l.id ?? String(l.i), ids: [l.id], valeurs: {} })), false, null, true)
        } catch {
          lot = null
        }
        // Ecrites, elles se decochent aussitot ; les refusees restent cochees, a corriger puis a rejouer.
        const ecrite = (l: LigneTenue) => lot?.lignes.find((x) => x.cle === (l.id ?? String(l.i)))?.resultat.fait === true
        coches.suivi.revenir(aJouer.filter(ecrite), true)
        coches.suivi.revenir(aJouer.filter((l) => !ecrite(l)), false)
        if (lot === null) { messages.push(`${groupe} : ${refus(geste, ': le pont n’a pas répondu, rien n’est enregistré')}`); continue }
        const parCle = new Map(lot.lignes.map((x) => [x.cle, x.resultat]))
        for (const l of aJouer) {
          const r: ResultatGesteVue | undefined = parCle.get(l.id ?? String(l.i))
          if (!r) continue
          if (r.fait) { faites++; posees.push(...(r.editions ?? [])); continue }
          refusees++
          // Le message de la ligne, ou ceux de ses champs : sous l'affaire, en rouge.
          const detail = (r.erreurs ?? []).map((e) => e.message).join(' ') || r.message
          rougesLot[cleLigne(l)] = detail
          Object.assign(rougesLot, erreursDeChamps(r))
        }
      }
    } finally {
      poserOccupe(false)
    }
    rouges.poser(rougesLot as Erreurs)
    poserEditions(posees)
    const enRouge = refusees + horsLot
    const texte = `« ${geste} » : ${pluriel(faites, 'affaire traitée', 'affaires traitées')}`
      + (enRouge > 0 ? ` ; ${pluriel(enRouge, 'affaire refusée', 'affaires refusées')}, en rouge, rien d’écrit pour ${enRouge > 1 ? 'elles' : 'elle'}` : '')
      + (messages.length > 0 ? `. ${messages.join(' ')}` : '.')
    annoncer(enRouge > 0 || messages.length > 0 ? { refus: texte } : texte)
    if (faites > 0) relire()
  }

  const jouer = (geste: string, visees: LigneTenue[]) => {
    // Les parametres de l'audience d'abord : un exige vide ou un format faux en rouge, rien ne part.
    const fautives = controlerChamps(d.parametres, audience)
    rouges.poser(fautives)
    if (Object.keys(fautives).length > 0) { annoncer({ refus: aCorriger(Object.keys(fautives).length) }); return }
    void (visees.length > 1 && d.parLot !== false ? jouerParLot(geste, visees) : jouerUne(geste, visees))
  }

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Audience" ref={rouges.racine}>
      <aside className="rig-criteres rig-panneau" aria-label={`Audience — ${d.titre}`}>
        <Intitule className="rig-kicker">Audience</Intitule>
        {d.parametres.map((p) => (
          <ChampSaisie key={p.libelle} champ={p} valeur={audience[p.libelle] ?? ''} erreur={rouges.erreurs[p.libelle]}
                       changer={(v) => { poserAudience((avant) => ({ ...avant, [p.libelle]: v })); rouges.retirer(p.libelle) }} />
        ))}
        <div className="rig-criteres__actions">
          <button type="button" className="rig-bouton rig-bouton--plat"
                  onClick={() => { poserAudience({}); rouges.retirer(...d.parametres.map((p) => p.libelle)) }}>Effacer</button>
        </div>
      </aside>
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} facettes={facettes}
                     synthese={<>{synthese(d, vue, lignes, { erreurs: rouges.erreurs, montrees: filtre ? visibles.length : undefined })}{choix.length > 0 ? ` · audience ${choix.join(' · ')}` : ' · choisissez l’audience'}</>}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }} />
        {vue && <Provenance vue={vue} />}
        <NoteRecherche enBase={enBase} />
        <Annonce texte={annonce} />
        {coches.reprise}
        <TableauEditionsGeste editions={editions} />
        <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length} erreurs={rouges.erreurs}
                     detail={(l) => <FicheLue d={d} l={l} vue={vue} />}
                     cases={coches}
                     actions={(l) => gestesDe(d).map((g) => ({ libelle: g, desactive: figee(l.etat) || occupe, agir: () => jouer(g, [l]) }))} />
        {/* Les gestes sur les affaires cochees : la barre noire de selection sous la liste, a la place de la barre d'actions en haut
            (decision du 09/12/2026 avec le chef du plan-0b5d53ce, conv-2427). */}
        <BarreSelection nombre={choisies.length} vider={coches.vider}
                        actions={[...gestesDe(d).map((g, k) => ({ libelle: g, fort: k === 0, desactive: occupe, agir: () => jouer(g, choisies) })),
                                 ...actionsCopieLignes(d, () => choisies)]}>
          {choisies.length > 1 && d.parLot !== false && (
            <span role="note">Par lot : une affaire par ligne, une affaire refusée n’arrête pas les autres.</span>
          )}
        </BarreSelection>
        <PiedListe aide="Cochez des affaires, puis choisissez le geste.">
          <span><b>{visibles.length}</b> au rôle</span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

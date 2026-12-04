// UNE FICHE PAR LOT (lot 12 du plan-0b5d53ce, 04/12/2026 ; exigence 2 du plan : « chaque saisie unitaire a aussi son mode par lot, plusieurs
// dossiers d'un coup, resultat ligne par ligne »). La forme Fiche corrige UN objet ; « Par lot » (FormeFiche.tsx) coche plusieurs lignes
// de la liste, fait saisir UNE fois ce qui leur est commun (les sections saisissables de la fiche, sans ses tableaux lus), puis joue le
// geste choisi -- « Enregistrer », « Vérifier » ou un geste nomme du descripteur -- sur CHAQUE ligne, l'une apres l'autre, par le geste
// unitaire (EcranGenere.Geste) : le meme ecrivain, sa propre transaction, ses propres controles. Un champ laisse vide n'est pas envoye :
// chaque fiche garde sa valeur de la base. Une ligne refusee passe en rouge avec son message (et le champ commun qu'il nomme), sans
// arreter les autres ; ecrites, les lignes se decochent et la liste est relue, les refusees restent cochees a corriger puis rejouer.
// Exemples : refuser ou reclamer plusieurs mentions en marge d'un coup (PROC_MMA), supprimer plusieurs diligences (PROC_MDIL).
// Une ligne lue dans la base se coche quel que soit son etat : l'ecrivain dit s'il la refuse (une demande close, un objet verrouille) ;
// une ligne d'exemple, seulement si elle n'est pas figee, et le lot n'en envoie aucune (la demonstration le dit).

import { useState, type ReactNode } from 'react'
import { EnteteListe, ListeModerne, PiedListe } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  Annonce, NoteRecherche, Provenance, Sections, TableLignes, aCorriger, cleChamp, cleLigne, controlerSections, deLaBase, envoyerGeste,
  erreursDeChamps, figee, refus, saisissable, synthese, useAnnonce, useErreurs, useRecherche, type Erreurs, type LignesTenues, type LigneTenue,
  type Saisies,
} from './commun'

const pluriel = (n: number, un: string, plusieurs: string) => `${n} ${n > 1 ? plusieurs : un}`

export function FicheParLot({ d, lues, mode }: { d: DescripteurEcranVue; lues: LignesTenues; mode: ReactNode }) {
  const { vue, lignes, relire } = lues
  const [texte, poserTexte] = useState('')
  const { visibles, enBase } = useRecherche(lues, texte, {})
  const [cochees, poserCochees] = useState<ReadonlySet<number>>(() => new Set())
  const [saisies, poserSaisies] = useState<Saisies>({})
  const [occupe, poserOccupe] = useState(false)
  const [annonce, annoncer] = useAnnonce()
  const rouges = useErreurs()

  // Ce qui se saisit une fois pour le lot : les champs de la fiche, sans les tableaux (ils se lisent dans chaque fiche).
  const sections = d.sections.filter(saisissable).map((s) => ({ ...s, champs: s.champs.filter((c) => c.type !== 'Tableau') }))
  const choisies = lignes.filter((l) => cochees.has(l.i))
  const valeurs = Object.fromEntries(Object.entries(saisies).filter(([, v]) => v.trim() !== ''))
  const cochable = (l: LigneTenue) => !l.erreur && (deLaBase(vue, l) || !figee(l.etat))
  const basculer = (i: number) => poserCochees((avant) => {
    const apres = new Set(avant)
    if (!apres.delete(i)) apres.add(i)
    return apres
  })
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
    poserOccupe(true)
    try {
      for (const l of aEnvoyer) {
        const r = await envoyerGeste(d, { type: 'Enregistrer', nom, groupe: l.groupe, ids: [l.id], valeurs, verifier })
        if (r !== null && !r.sansEcrivain && (r.fait || r.controlesPasses)) { faites++; continue }
        enRouge++
        rougesLot[cleLigne(l)] = r === null ? 'Le pont n’a pas répondu : rien n’est enregistré pour cette ligne.'
          : (r.erreurs ?? []).map((e) => e.message).join(' ') || r.message
        if (r !== null) Object.assign(rougesLot, erreursDeChamps(r))
      }
    } finally {
      poserOccupe(false)
    }
    rouges.poser(rougesLot as Erreurs)
    const exemples = choisies.length - aEnvoyer.length
    const compte = `« ${libelle} » : ${verifier ? pluriel(faites, 'ligne vérifiée, rien n’est écrit', 'lignes vérifiées, rien n’est écrit') : pluriel(faites, 'ligne traitée', 'lignes traitées')}`
      + (enRouge > 0 ? ` ; ${pluriel(enRouge, 'ligne refusée', 'lignes refusées')}, en rouge, rien d’écrit pour ${enRouge > 1 ? 'elles' : 'elle'}` : '')
      + (exemples > 0 ? ` ; ${pluriel(exemples, 'ligne d’exemple non envoyée', 'lignes d’exemple non envoyées')}` : '') + '.'
    annoncer(enRouge > 0 ? { refus: compte } : compte)
    if (!verifier && faites > 0) {
      // Les lignes ecrites se decochent ; les refusees restent cochees, a corriger puis a rejouer.
      poserCochees((avant) => new Set([...avant].filter((i) => { const l = lignes.find((x) => x.i === i); return l !== undefined && cleLigne(l) in rougesLot })))
      relire()
    }
  }

  const desactive = choisies.length === 0 || occupe
  return (
    <div className="rig-proc__corps rig-eg" data-forme="Fiche" data-par-lot="oui" ref={rouges.racine}>
      <ListeModerne etiquette={`${d.titre} — par lot`}>
        <EnteteListe titre={d.titre} synthese={synthese(d, vue, lignes, rouges.erreurs)}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }} />
        <div className="rig-lm-outils">
          {mode}
          <span className="rig-eg-lot__compte"><b>{choisies.length}</b> cochée{choisies.length > 1 ? 's' : ''}</span>
        </div>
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
                       cases={{ cochees, basculer, cochable,
                                toutes: (cocher) => poserCochees(cocher ? new Set(visibles.filter(cochable).map((l) => l.i)) : new Set()) }} />
          <section className="rig-eg-parlot__communs" aria-label="Champs communs du lot">
            <h3 className="rig-eg-parlot__titre">Saisis une fois pour toutes les lignes cochées</h3>
            <Sections sections={sections} saisies={saisies} erreurs={rouges.erreurs} changer={changer} />
          </section>
        </div>
        <Annonce texte={annonce} />
        <PiedListe aide="Cochez des lignes, saisissez ce qui leur est commun, puis choisissez le geste.">
          <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={desactive} onClick={() => void jouer(undefined, false)}>Enregistrer le lot</button>
          <button type="button" className="rig-lm-outil" disabled={desactive} onClick={() => void jouer(undefined, true)}
                  title="Joue les contrôles de RIG v2 sur chaque ligne, sans rien enregistrer">Vérifier le lot</button>
          {d.gestes.map((g) => (
            <button key={g} type="button" className="rig-lm-outil" disabled={desactive} onClick={() => void jouer(g, false)}>{g}</button>
          ))}
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

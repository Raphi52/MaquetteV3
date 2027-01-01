// LES INSCRITS DU DOSSIER, EN TETE D'UNE ETAPE (lot 16 du plan-30d57fd7, 25/12/2026) : comme RIG v2, qui charge les dirigeants du dossier et demande ce qui change pour chacun
// (ULT_CMPMNTOBS.cls:1553). Une ligne par personne, etablissement ou beneficiaire inscrit : sa fonction en clair, son nom, ce qui le distingue ; l'agent choisit ce qui lui arrive.
// Choisir ajoute la ligne deja designee dans la liste qui le porte, dessous (choixDuDossier.ts) : il ne reste qu'a completer. La croix l'en retire.
// La premiere etape qui montre une source offre tous ses gestes (« Déménage » des « Dirigeants ») et mene a l'etape qui les complete ; les suivantes n'offrent que les leurs.

import { useEffect } from 'react'
import { useRepere } from '../../brouillons'
import type { ChoixEcranVue, InscritVue, MarcheEcranVue } from '../../plan/types'
import { lireLignes } from './lignes'
import { gestesDeSource, lignesDAilleurs, offert, porte, poserGeste, retirerGeste, retirerLignes, type GestePossible } from './choixDuDossier'
import { Intitule } from '../../composants/Vignette'

const TITRES: Record<string, string> = {
  dirigeants: 'Dirigeants et associés inscrits', representants: 'Représentants permanents inscrits', etablissements: 'Établissements inscrits', beneficiaires: 'Bénéficiaires effectifs inscrits',
  commercant: 'Le commerçant inscrit', exterieures: 'Établissements hors du ressort',
}
const cle = (p: GestePossible) => `${p.etape.titre} › ${p.champ.libelle}`

export function InscritsDuDossier({ etape, etapes, choix, lire, changer, aller }: {
  etape: MarcheEcranVue; etapes: readonly MarcheEcranVue[]; choix: ChoixEcranVue | null
  lire: (cle: string) => string; changer: (valeurs: Record<string, string>) => void; aller: (titre: string) => void
}) {
  const sources = [...new Set(etape.champs.flatMap((c) => (c.inscrits ?? []).map((g) => g.source)))]
  if (sources.length === 0) return null
  // Sans dossier connu, une seule section le dit : toutes sont a l'ecran ensemble (la mosaïque, conv-3290).
  if (!choix?.dossier && etapes.find((e) => e.champs.some((c) => (c.inscrits ?? []).length > 0)) !== etape) return null
  if (!choix?.dossier)
    return <p className="rig-inscrits__vide" role="note">{choix?.motif ?? 'Saisissez d’abord la demande : ce qui est inscrit au dossier s’affichera ici.'}</p>
  return (
    <div className="rig-inscrits">
      <div className="rig-inscrits__dossier">{choix.dossier}</div>
      {sources.map((source) => {
        const premiere = etapes.find((e) => e.champs.some((c) => (c.inscrits ?? []).some((g) => g.source === source)))
        const possibles = gestesDeSource(etapes, source).filter((p) => premiere === etape || p.etape === etape)
        const inscrits = choix.inscrits[source] ?? []
        // Une societe sans dirigeant personne morale n'a pas de representant : rien a en dire.
        if (inscrits.length === 0 && source === 'representants') return null
        return (
          <section key={source} aria-label={TITRES[source] ?? source}>
            <Intitule className="rig-inscrits__titre">{TITRES[source] ?? source}</Intitule>
            {inscrits.length === 0 && <p className="rig-inscrits__vide">Aucun au dossier.</p>}
            <ul className="rig-inscrits__liste">
              {inscrits.map((i, n) => <Inscrit key={n} i={i} possibles={possibles.filter((p) => offert(p.geste, i))} etape={etape} choix={choix} lire={lire} changer={changer} aller={aller} />)}
            </ul>
          </section>
        )
      })}
    </div>
  )
}

/** LA DEMANDE A CHANGE DE DOSSIER (lot 27 du plan-30d57fd7, 01/01/2027) : ce qui a ete choisi pour les personnes de l'autre dossier reste dans la saisie, et le dit. L'agent le retire
 *  d'un clic, ou remet l'ancien numero : rien ne s'efface seul. Le dossier d'ou viennent les choix se garde avec la saisie ; il suit la demande des que plus rien ne vient d'ailleurs. */
export function ChoixDUnAutreDossier({ etapes, choix, lire, changer }: {
  etapes: readonly MarcheEcranVue[]; choix: ChoixEcranVue | null; lire: (cle: string) => string; changer: (valeurs: Record<string, string>) => void
}) {
  const [origine, poserOrigine] = useRepere('dossier des choix', '')
  const dossier = choix?.dossier ?? ''
  const ailleurs = choix?.dossier && origine !== '' && origine !== dossier ? lignesDAilleurs(etapes, lire, choix) : []
  const suivre = dossier !== '' && origine !== dossier && ailleurs.length === 0
  useEffect(() => { if (suivre) poserOrigine(dossier) }, [suivre, dossier, poserOrigine])
  if (!choix || ailleurs.length === 0) return null
  const plusieurs = ailleurs.length > 1
  return (
    <div className="rig-inscrits__ailleurs" role="alert">
      <p>La demande porte maintenant sur <b>{dossier}</b>. {plusieurs ? `${ailleurs.length} lignes ont été choisies` : 'Une ligne a été choisie'} pour <b>{origine}</b> :</p>
      <ul>{ailleurs.map((a) => <li key={`${a.etape.titre} ${a.champ.libelle} ${a.rang}`}>{a.etape.titre} : <b>{a.qui}</b>, « {a.geste} »</li>)}</ul>
      <button type="button" className="rig-lm-outil" onClick={() => changer(retirerLignes(ailleurs, lire, choix))}>{plusieurs ? `Retirer ces ${ailleurs.length} lignes` : 'Retirer cette ligne'}</button>
    </div>
  )
}

function Inscrit({ i, possibles, etape, choix, lire, changer, aller }: {
  i: InscritVue; possibles: GestePossible[]; etape: MarcheEcranVue; choix: ChoixEcranVue
  lire: (cle: string) => string; changer: (valeurs: Record<string, string>) => void; aller: (titre: string) => void
}) {
  const choisis = possibles.filter((p) => lireLignes(lire(cle(p))).some((l) => porte(l, p.geste, i)))
  const restants = possibles.filter((p) => !choisis.includes(p))
  return (
    <li className={`rig-inscrits__ligne${choisis.length > 0 ? ' rig-inscrits__ligne--change' : ''}`}>
      <div className="rig-inscrits__qui">
        <span className="rig-inscrits__qualite">{i.qualite}</span>
        <b>{i.nom}</b>
        {i.detail !== '' && <span className="rig-inscrits__detail">{i.detail}</span>}
      </div>
      <div className="rig-inscrits__gestes">
        {choisis.map((p) => (
          <span key={cle(p) + p.geste.libelle} className="rig-inscrits__choisi">
            {/* Un geste qui se complete a une autre etape y mene : son adresse, son pourcentage. */}
            {p.etape !== etape && (p.geste.demande?.length ?? 1) > 0
              ? <button type="button" className="rig-inscrits__aller" title={`À compléter à l’étape « ${p.etape.titre} »`} onClick={() => aller(p.etape.titre)}>{p.geste.libelle} : compléter →</button>
              : p.geste.libelle}
            <button type="button" className="rig-inscrits__retirer" aria-label={`Annuler « ${p.geste.libelle} » pour ${i.nom}`} title="Annuler"
                    onClick={() => changer(retirerGeste(p, i, lire, choix))}>×</button>
          </span>
        ))}
        {restants.length > 0 && (
          <select className="rig-saisie-champ__saisie rig-inscrits__choix" aria-label={`Ce qui arrive à ${i.nom} (${i.qualite})`} value=""
                  onChange={(e) => { const p = restants[Number(e.target.value)]; if (e.target.value !== '' && p) changer(poserGeste(p, i, lire)) }}>
            <option value="">{choisis.length > 0 ? 'Et aussi…' : 'Inchangé'}</option>
            {restants.map((p, n) => <option key={n} value={n}>{p.geste.libelle}</option>)}
          </select>
        )}
      </div>
    </li>
  )
}

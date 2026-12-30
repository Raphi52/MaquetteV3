// DES RESULTATS EN COLONNES : une Consultation dont le descripteur nomme des colonnes (lot 3 du plan-502d009e, 30/12/2026, « Rechercher une inscription »). Des criteres a
// leur type a gauche (une periode, une liste, des types a cocher), un tableau qui se trie et s'exporte a droite ; un clic ou Entree sur une ligne ouvre sa fiche. Les autres Consultations gardent
// Resultats.tsx.
// LA REGLE DE RIG v2 : au moins un critere, l'etat seul n'en est pas un ; une date de debut avant la date de fin. L'ecran le dit, la base ne rend rien (LecteurRechercheInscriptions.cs).
// Les criteres et le tri reviennent quand l'agent ferme la fiche (useRepere).

import { useContext, useEffect, useState } from 'react'
import { useRepere } from '../../brouillons'
import { BarreSelection, CelluleCase, EnCours, EnteteCase, EnteteListe, ListeModerne, PiedListe, PointEtat, actionsExportCopie, useSelectionListe } from '../../composants/ListeModerne'
import { EnteteTriable } from '../../composants/EnteteTriable'
import { Intitule } from '../../composants/Vignette'
import type { ChampEcranVue, DescripteurEcranVue } from '../../plan/types'
import { ChoixDuDossier } from './choixDuDossier'
import { CasesSansValeurs, cellules, lisible, sansValeurs } from './FormeReferentiel'
import {
  Annonce, ChampSaisie, DossierDeLEcran, NoteRecherche, Provenance, cleLigne, etatDe, nombreDe, synthese, teinteEtat, useRecherche, useRienPourLeDossier, useTexteDeDepart,
  type CompteRendu, type LignesTenues, type LigneTenue, type Saisies, type VueLignesEcran,
} from './commun'

const AuMoinsUn = 'Remplissez au moins un critère de recherche.'
const DatesInversees = 'La date « du » doit être avant la date « au ».'
const enChiffres = (c: ChampEcranVue) => c.type === 'Montant' || c.type === 'Nombre'

/** Deux cellules dans l'ordre de leur colonne ; une cellule vide passe toujours apres (elle n'est pas un debut). */
function comparer(c: ChampEcranVue, a: string, b: string): number {
  if (!enChiffres(c)) return a.localeCompare(b, 'fr', { numeric: true })
  const [x, y] = [nombreDe(a), nombreDe(b)]
  return Number.isNaN(x) || Number.isNaN(y) ? a.localeCompare(b, 'fr') : x - y
}

/** Un critere a plusieurs codes (« C,N ») : une bascule par libelle. La barre des filtres en fait une colonne, avec son « Filtrer… » et son « Tout » (ColonnesFiltres.tsx). */
function CodesACocher({ champ, valeur, changer }: { champ: ChampEcranVue; valeur: string; changer: (maj: (avant: string) => string) => void }) {
  const codes = useContext(ChoixDuDossier)?.listes[champ.listeDeCodes ?? ''] ?? []
  const lire = (v: string) => new Set(v.split(',').filter((c) => c !== ''))
  const poses = lire(valeur)
  const basculer = (code: string) => changer((avant) => { const suite = lire(avant); if (!suite.delete(code)) suite.add(code); return [...suite].join(',') })
  return (
    <div className="rig-criteres__bloc">
      <Intitule className="rig-kicker">{champ.libelle}</Intitule>
      {codes.map((c) => (
        <button key={c.code} type="button" className={`rig-bascule${poses.has(c.code) ? ' rig-bascule--actif' : ''}`} aria-pressed={poses.has(c.code)} title={c.libelle} onClick={() => basculer(c.code)}>
          <span className="rig-bascule__temoin" aria-hidden="true" /><span>{c.libelle}</span>
        </button>
      ))}
    </div>
  )
}

type Tri = { cle: string; ascendant: boolean } | null

/** Les lignes dans l'ordre de la colonne triee, une cellule vide en dernier ; sans tri, l'ordre recu. */
function trierLignes(d: DescripteurEcranVue, lignes: LigneTenue[], tri: Tri): LigneTenue[] {
  const k = tri === null ? -1 : d.colonnes.findIndex((c) => c.libelle === tri.cle)
  return k < 0 ? lignes : [...lignes].sort((a, b) => {
    const [x, y] = [cellules(d, a)[k]!, cellules(d, b)[k]!]
    return x === '' || y === '' ? Number(x === '') - Number(y === '') : comparer(d.colonnes[k]!, x, y) * (tri!.ascendant ? 1 : -1)
  })
}

/** Les vraies colonnes d'une Fiche (Resultats.tsx) : ses lignes triees, et ce que TableLignes met a la place de l'identite. Sans colonnes au descripteur : rien ne change.
 *  Lot 4 du plan-502d009e, 30/12/2026 : numero, type, debiteur, creancier, montant et dates d'une inscription se lisaient bout a bout. */
export function useColonnes(d: DescripteurEcranVue, vue: VueLignesEcran | null, visibles: LigneTenue[]) {
  const [tri, poserTri] = useState<Tri>(null)
  if (d.colonnes.length === 0) return { rangees: visibles, colonnes: undefined }
  const trier = (cle: string) => poserTri((avant) => (avant?.cle === cle ? { cle, ascendant: !avant.ascendant } : { cle, ascendant: true }))
  return {
    rangees: trierLignes(d, visibles, tri),
    colonnes: {
      nombre: d.colonnes.length,
      entetes: d.colonnes.map((c) => <EnteteTriable key={c.libelle} libelle={c.libelle} cle={c.libelle} cleActive={tri?.cle ?? null} ascendant={tri?.ascendant ?? true} trier={trier}
                                                    {...(enChiffres(c) ? { classe: 'rig-lm-droite' } : {})} />),
      cellules: (l: LigneTenue) => sansValeurs(l) ? <CasesSansValeurs d={d} vue={vue} l={l} /> : cellules(d, l).map((v, n) => {
        const c = d.colonnes[n]!
        const dit = v === '' ? '' : lisible(c, v)
        return <td key={c.libelle} title={dit} className={enChiffres(c) ? 'rig-lm-droite' : undefined}>{dit}</td>
      }),
    },
  }
}

export function ResultatsEnColonnes({ d, lignes: lues, ouvrir, annonce }: { d: DescripteurEcranVue; lignes: LignesTenues; ouvrir: (l: LigneTenue) => void; annonce: CompteRendu }) {
  const { vue } = lues
  const dossier = useContext(DossierDeLEcran)
  const [texte, poserTexte] = useRepere('recherche', useTexteDeDepart())
  const [criteres, poserCriteres] = useRepere<Saisies>('critères', {})
  const [tri, poserTri] = useRepere<{ cle: string; ascendant: boolean } | null>('tri', null)
  const { visibles, enBase, filtre, etablie } = useRecherche(lues, texte, criteres, false)
  const rien = useRienPourLeDossier(texte, poserTexte, etablie)

  // La seule inscription du dossier d'ou l'agent vient s'ouvre a l'arrivee, et une fois (Resultats.tsx).
  const arrivee = dossier !== null && !dossier.arrive && etablie && texte === dossier.numero
  useEffect(() => {
    if (!arrivee) return
    dossier.arrive = true
    if (visibles.length === 1) ouvrir(visibles[0]!)
  }, [arrivee])

  const dates = Object.fromEntries(d.parametres.filter((p) => p.type === 'Periode').map((p) => {
    const [du = '', au = ''] = (criteres[p.libelle] ?? '').split('|')
    return [p.libelle, du !== '' && au !== '' && du >= au ? DatesInversees : undefined]
  }))
  // L'etat, seule liste des criteres, ne suffit pas a chercher.
  const cherche = texte.trim() !== '' || d.parametres.some((p) => p.type !== 'Liste' && (criteres[p.libelle] ?? '').replace('|', '').trim() !== '')
  const invite = !enBase ? null : Object.values(dates).find((e) => e !== undefined) ?? (cherche ? null : AuMoinsUn)

  const rangees = trierLignes(d, visibles, tri)
  const trier = (cle: string) => poserTri((avant) => (avant?.cle === cle ? { cle, ascendant: !avant.ascendant } : { cle, ascendant: true }))
  const cleDe = (l: LigneTenue) => (l.id ? cleLigne(l) : String(l.i))
  const selection = useSelectionListe(rangees.map(cleDe))
  const affichee = (l: LigneTenue) => cellules(d, l).map((v, n) => (v === '' ? '' : lisible(d.colonnes[n]!, v)))
  const entetes = d.colonnes.map((c) => c.libelle)
  return (
    <div className="rig-proc__corps rig-eg" data-forme="Consultation">
      <aside className="rig-criteres rig-panneau" aria-label={`Critères — ${d.titre}`}>
        <Intitule className="rig-kicker">Critères</Intitule>
        {d.parametres.map((p) => {
          const changer = (maj: (avant: string) => string) => poserCriteres((avant) => { const v = maj(avant[p.libelle] ?? ''); return { ...avant, [p.libelle]: v === '|' ? '' : v } })
          return p.listeDeCodes
            ? <CodesACocher key={p.libelle} champ={p} valeur={criteres[p.libelle] ?? ''} changer={changer} />
            : <ChampSaisie key={p.libelle} champ={p} valeur={criteres[p.libelle] ?? ''} erreur={dates[p.libelle]} changer={(v) => changer(() => v)} />
        })}
        <div className="rig-criteres__actions">
          <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => poserCriteres({})}>Effacer</button>
        </div>
      </aside>
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={synthese(d, vue, rangees)} filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche, valider: () => { if (rangees.length === 1) ouvrir(rangees[0]!) } }}
                     exporter={{ entetes, lignes: () => rangees.map(affichee) }} />
        <Annonce texte={annonce} />
        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table rig-eg-table rig-eg-colonnes">
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={rangees.length === 0} />
                {d.colonnes.map((c) => <EnteteTriable key={c.libelle} libelle={c.libelle} cle={c.libelle} cleActive={tri?.cle ?? null} ascendant={tri?.ascendant ?? true} trier={trier}
                                                      {...(enChiffres(c) ? { classe: 'rig-lm-droite' } : {})} />)}
              </tr>
            </thead>
            <tbody>
              {rangees.map((l) => (
                <tr key={cleDe(l)} className="rig-eg-ligne--ouvrable" tabIndex={0} onClick={() => ouvrir(l)} onKeyDown={(e) => { if (e.key === 'Enter' && e.target === e.currentTarget) ouvrir(l) }}>
                  <CelluleCase cochee={selection.estCochee(cleDe(l))} basculer={(plage) => selection.basculer(cleDe(l), plage)} libelle={`Cocher ${l.nom}`} />
                  {cellules(d, l).map((v, n) => {
                    const c = d.colonnes[n]!
                    const dit = lisible(c, v)
                    return <td key={c.libelle} title={dit} className={enChiffres(c) ? 'rig-lm-droite' : undefined}>
                      {c.libelle === 'État' ? <PointEtat teinte={teinteEtat(etatDe(d, l))}>{dit}</PointEtat> : dit}
                    </td>
                  })}
                </tr>
              ))}
              {rangees.length === 0 && (
                <tr><td colSpan={d.colonnes.length + 1} className="rig-table__vide">
                  {invite ?? (vue === null || enBase && filtre && !etablie && vue.mode !== 'erreur' ? <EnCours>Recherche en cours…</EnCours> : rien ?? 'Rien ne correspond à la recherche.')}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>
        <BarreSelection nombre={selection.cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({ fichier: `${d.titre}.csv`, entetes, lignes: () => rangees.filter((l) => selection.estCochee(cleDe(l))).map(affichee) })} />
        <PiedListe aide={`${cherche || !d.invite ? '' : `${d.invite} `}Cliquez une ligne pour lire sa fiche.`}>
          {vue && <Provenance vue={vue} />}
          <NoteRecherche enBase={enBase} />
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

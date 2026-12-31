// « BATEAUX ET NAVIRES » (Procedures RIG v2 : RECH_NAV, XNAV, CNAV, RECH_BAT, XBAT, CBAT ; lot 7 du plan-502d009e, 30/12/2026). A gauche la liste, cherchee dans la base du greffe ; a droite la
// fiche, la meme pour creer et pour corriger : la nature choisie montre les champs d'un navire (de mer) ou d'un bateau fluvial. Serveur : LecteurBateaux.cs, EcrivainBateaux.cs.
// Un navire corrige prend une nouvelle fiche : l'ecran la rouvre d'apres l'identifiant rendu. Les filets sont ceux des creanciers repertories (rig-insm, rig-crep, rig-ecrans-generes.css).
import { useContext, useEffect, useRef, useState, type RefObject } from 'react'
import { useBrouillon, useBrouillonCommence, useRepere } from '../brouillons'
import { EnCours, PointEtat } from '../composants/ListeModerne'
import { Intitule } from '../composants/Vignette'
import type { ChampEcranVue, DescripteurEcranVue } from '../plan/types'
import { MosaiqueDe } from './guichet/MosaiqueDe'
import { TableauEditionsGeste } from './formes/TableauEditionsGeste'
import { ChoixDuDossier, useChoixDuDossier } from './formes/choixDuDossier'
import {
  Annonce, ChampSaisie, ENCOURS, OuvrirEcran, SAISIES, aCorriger, champLu, cleChamp, erreursDeChamps, formatFaux, obligatoire, useAnnonce, useErreurs, useFiche, useFicheOuverte, useGeste, useLignes,
  useRecherche, type EditionGesteVue, type Erreurs, type FicheVue, type LigneTenue, type LignesTenues, type Saisies,
} from './formes/commun'
import { Cellule, ecrireLignes, lireLignes, type LigneEditable } from './formes/ListeEditable'

const NOUVEAU = 'nouveau'
const BATEAU = 'Bateau', COPROPRIETE = 'Copropriété', PARTS = 'Copropriétaires', NATURE = 'Nature', NAVIRE = 'Navire', FLUVIAL = 'Bateau fluvial'
const LIEES = 'Inscriptions liées', PRECEDENTES = 'Fiches précédentes'
const ETAT = "Éditer l'état des inscriptions"
const FILTRES = [['', 'Tous'], ['Navire', 'Navires'], ['Bateau fluvial', 'Bateaux fluviaux']] as const
/** Les champs d'une seule nature ; « Nom » est des deux. */
const DU_FLUVIAL = ["Numéro d'immatriculation", "Date d'immatriculation", "Lieu d'immatriculation", 'Propriétaire', 'Description']
/** Les colonnes d'une personne physique, celles d'une societe. */
const DE_PERSONNE = ['Civilité', 'Prénoms', "Nom d'usage", 'Nationalité'], DE_SOCIETE = ['SIREN', 'Forme juridique']
const MORALE = 'PM'

const nombre = (texte: string | undefined) => Number((texte ?? '').replace(/\s/g, '').replace(',', '.')) || 0
/** La somme des parts, en clair ; 33,33 + 33,33 + 33,34 font 100. */
export const sommeDesParts = (lignes: readonly LigneEditable[]) => Math.round(lignes.reduce((s, l) => s + nombre(l['Part (%)']), 0) * 1e6) / 1e6

/** Compte les retours sur l'ecran : hors de son onglet, il reste monte mais cache (Procedure.tsx), et une inscription a pu etre prise ou radiee ailleurs. */
function useRetours(ecran: RefObject<HTMLElement | null>): number {
  const [retours, poserRetours] = useState(0)
  useEffect(() => {
    if (!ecran.current || typeof IntersectionObserver === 'undefined') return
    let cache = false
    const io = new IntersectionObserver((entrees) => {
      const visible = entrees.at(-1)?.isIntersecting === true
      if (visible && cache) poserRetours((n) => n + 1)
      cache = !visible
    })
    io.observe(ecran.current)
    return () => io.disconnect()
  }, [ecran])
  return retours
}

export function EcranBateaux({ descripteur: d }: { descripteur: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const [demandee] = useFicheOuverte()
  const [texte, poserTexte] = useRepere('recherche', '')
  const [nature, poserNature] = useRepere<string>('nature', '')
  const [ouvert, ouvrir] = useRepere<string | null>('bateau ouvert', null)
  const [criteres, poserCriteres] = useState<Saisies>(nature === '' ? {} : { Nature: nature })
  const montrer = (valeur: string) => { poserNature(valeur); poserCriteres(valeur === '' ? {} : { Nature: valeur }) }
  // Ouvert depuis une inscription : sur un bateau, ou sur « Nouveau bateau » (id « nouveau ») de la nature que son type demande.
  useEffect(() => { if (demandee?.id) { ouvrir(demandee.id); montrer(demandee.groupe === d.groupes[1] ? FLUVIAL : NAVIRE) } }, [])
  const { visibles, etablie } = useRecherche(lues, texte, criteres, false)
  const lignes = visibles.filter((l) => nature === '' || l.groupe === (nature === NAVIRE ? d.groupes[0] : d.groupes[1]))
  const [annonce, annoncer] = useAnnonce()
  const choix = useChoixDuDossier(d, '', '')
  const commence = useBrouillonCommence()
  const ecran = useRef<HTMLDivElement>(null)
  const retours = useRetours(ecran), { relire } = lues
  useEffect(() => { if (retours > 0) relire() }, [retours, relire])

  return (
    <ChoixDuDossier.Provider value={choix}>
      <div className="rig-proc__corps rig-eg rig-insm rig-crep" data-forme="Bateaux et navires" data-saisie-tenue ref={ecran}>
        <aside className="rig-zone rig-panneau rig-insm__lot" aria-label="Les bateaux">
          <input className="rig-saisie-champ__saisie rig-crep__recherche" type="search" aria-label="Rechercher un bateau" placeholder={d.recherche} value={texte} onChange={(e) => poserTexte(e.target.value)} />
          <div className="rig-crep__filtres" role="group" aria-label="Afficher">
            {FILTRES.map(([valeur, libelle]) => (
              <button key={valeur} type="button" className="rig-lm-outil" aria-pressed={nature === valeur} onClick={() => montrer(valeur)}>{libelle}</button>
            ))}
          </div>
          <ul className="rig-insm__recues">
            {lignes.map((l) => (
              <li key={l.id ?? l.nom}>
                <button type="button" aria-current={(l.id ?? l.nom) === ouvert} onClick={() => { ouvrir(l.id ?? l.nom); annoncer(null) }}>
                  <span className="rig-insm__debiteur">{l.nom}</span>
                  <span className="rig-insm__precisions">{l.precisions}</span>
                  {l.etat === ENCOURS && <PointEtat teinte="orange">Grevé</PointEtat>}
                  {l.id && commence(`bateau ${l.id}`) && <PointEtat teinte="orange">Non enregistré</PointEtat>}
                </button>
              </li>
            ))}
            {lignes.length === 0 && <li><p className="rig-eg-note" role="note">{etablie || lues.vue?.mode === 'exemple' ? 'Aucun bateau ne répond à cette recherche.' : 'Lecture des bateaux…'}</p></li>}
          </ul>
          {lues.vue?.message && <p className="rig-eg-note" role="note">{lues.vue.message}</p>}
          <div className="rig-gestes-hauts"><button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={() => { ouvrir(NOUVEAU); annoncer(null) }}>Nouveau bateau</button></div>
        </aside>
        <section className="rig-zone rig-panneau rig-insm__fiche" aria-label="Le bateau">
          <Annonce texte={annonce} />
          {ouvert === null ? <p className="rig-eg-note" role="note">Choisissez un bateau dans la liste, ou créez-en un.</p>
            : <Bateau key={ouvert} d={d} cle={ouvert} ligne={lues.lignes.find((l) => (l.id ?? l.nom) === ouvert)} lues={lues} nature={nature || NAVIRE} annoncer={annoncer} ouvrir={ouvrir} retours={retours} />}
        </section>
      </div>
    </ChoixDuDossier.Provider>
  )
}

function Bateau({ d, cle, ligne, lues, nature: naturePrevue, annoncer, ouvrir, retours }: {
  d: DescripteurEcranVue; cle: string; ligne: LigneTenue | undefined; lues: LignesTenues; nature: string; annoncer: ReturnType<typeof useAnnonce>[1]; ouvrir: (cle: string | null) => void; retours: number
}) {
  const neuf = cle === NOUVEAU, groupe = ligne?.groupe ?? d.groupes[0]!
  const { fiche: lue, relire } = useFiche(d, neuf || (ligne && !ligne.id) ? undefined : { i: -1, id: cle, groupe, nom: '', precisions: '', etat: '', faites: [] }, lues.vue)
  const [fiche, poserFiche] = useState<FicheVue | null>(null)
  useEffect(() => { if (lue?.fiche) poserFiche(lue.fiche) }, [lue])
  // La saisie en cours n'y perd rien : elle est tenue a part de la fiche lue.
  const retourLu = useRef(retours)
  useEffect(() => { if (retourLu.current !== retours) { retourLu.current = retours; relire() } })
  const [saisies, poserSaisies] = useBrouillon<Saisies>(`bateau ${cle}`, {}, SAISIES)
  const jouer = useGeste(d, lues.vue, annoncer)
  const rouges = useErreurs()
  const [occupe, poserOccupe] = useState(false)
  const [editions, poserEditions] = useState<EditionGesteVue[]>([])
  const exemple = ligne !== undefined && !ligne.id
  const deLaBase = (section: string, libelle: string): string => champLu(fiche, section, libelle)?.valeur
    ?? (libelle === NATURE ? (neuf ? naturePrevue : groupe === d.groupes[1] ? FLUVIAL : NAVIRE) : libelle === PARTS ? '[]'
      : exemple ? ligne.valeurs?.[libelle.startsWith('Numéro d') ? 0 : d.colonnes.findIndex((c) => c.libelle === libelle)] : undefined) ?? ''
  const v = (section: string, libelle: string) => saisies[cleChamp(section, libelle)] ?? deLaBase(section, libelle)
  const poser = (section: string, libelle: string, valeur: string) => {
    const c = cleChamp(section, libelle)
    poserSaisies((avant) => (valeur === deLaBase(section, libelle) ? Object.fromEntries(Object.entries(avant).filter(([k]) => k !== c)) : { ...avant, [c]: valeur }))
    rouges.retirer(c)
  }
  const navire = v(BATEAU, NATURE) === NAVIRE
  const lecture = fiche?.lectureSeule === true
  const champs = (d.sections.find((s) => s.titre === BATEAU)?.champs ?? []).filter((c) => c.libelle !== NATURE && (c.libelle === 'Nom' || DU_FLUVIAL.includes(c.libelle) !== navire))
  const liste = d.sections.find((s) => s.titre === COPROPRIETE)?.champs[0]
  const parts = lireLignes(v(COPROPRIETE, PARTS))
  const poserParts = (lignes: LigneEditable[]) => poser(COPROPRIETE, PARTS, ecrireLignes(lignes))
  const somme = sommeDesParts(parts)
  // La nature seule ne fait pas une saisie : « Nouveau bateau » puis « fluvial » n'a encore rien a perdre.
  const commencee = Object.keys(saisies).some((k) => k !== cleChamp(BATEAU, NATURE))

  /** Ce que le serveur refuserait, dit avant l'envoi. */
  const controler = (): Erreurs => {
    const fautes = champs.flatMap((c) => {
      const valeur = v(BATEAU, c.libelle).trim()
      const message = valeur === '' ? (c.obligatoire ? obligatoire(c.libelle) : null) : formatFaux(c, valeur)
      return message ? [[cleChamp(BATEAU, c.libelle), message] as const] : []
    })
    const sansNom = parts.some((l) => !(l['Nom ou raison sociale'] ?? '').trim())
    const copropriete = !navire ? null : parts.length === 0 ? 'Un navire a au moins un copropriétaire.' : sansNom ? 'Chaque copropriétaire porte un nom.'
      : parts.some((l) => nombre(l['Part (%)']) === 0) ? 'Les parts de détention ne peuvent pas être égales à 0.' : somme !== 100 ? `La somme des parts est différente de 100 (${somme.toLocaleString('fr-FR')}).` : null
    return Object.fromEntries([...fautes, ...(copropriete ? [[cleChamp(COPROPRIETE, PARTS), copropriete] as const] : [])])
  }

  const enregistrer = async () => {
    if (occupe || !commencee || lecture) return
    const fautes = controler()
    rouges.poser(fautes)
    const n = Object.keys(fautes).length
    if (n > 0) { annoncer({ refus: aCorriger(n) }); return }
    poserOccupe(true)
    try {
      // Les champs de l'autre nature, saisis avant d'en changer, ne partent pas.
      const envoyees = Object.fromEntries(Object.entries({ ...saisies, [cleChamp(BATEAU, NATURE)]: v(BATEAU, NATURE) })
        .filter(([k]) => k === cleChamp(BATEAU, NATURE) || champs.some((c) => cleChamp(BATEAU, c.libelle) === k) || (navire && k === cleChamp(COPROPRIETE, PARTS))))
      const r = await jouer({ type: neuf ? 'Ajouter' : 'Modifier', groupe, ids: neuf ? [] : [cle], valeurs: envoyees }, 'Démonstration : rien n’est enregistré.', lues.relire)
      rouges.poser(erreursDeChamps(r))
      if (!r?.fait) return
      poserSaisies({})
      if (r.ids[0] && r.ids[0] !== cle) ouvrir(r.ids[0]); else relire()
    } finally { poserOccupe(false) }
  }
  const editer = async () => {
    poserOccupe(true)
    try {
      const r = await jouer({ type: 'Agir', nom: ETAT, groupe, ids: [cle], valeurs: {} }, 'Démonstration : aucun état n’est édité.')
      poserEditions(r?.editions ?? [])
    } finally { poserOccupe(false) }
  }

  if (!neuf && !exemple && fiche === null) return <p className="rig-eg-note" role="note">{lue?.message ?? 'Lecture du bateau…'}</p>
  const inscriptions = champLu(fiche, LIEES, 'Inscriptions du bateau')?.lignes ?? []
  const anciennes = champLu(fiche, PRECEDENTES, 'Anciennes fiches')
  const fautePart = rouges.erreurs[cleChamp(COPROPRIETE, PARTS)]
  return (
    <div className="rig-insm__recue" ref={rouges.racine} onKeyDown={(e) => { if (e.ctrlKey && e.key === 'Enter') { e.preventDefault(); void enregistrer() } }}>
      {/* Hors de ce qui défile : demandé du bas de la fiche, l’état se voit et s’ouvre sans remonter. */}
      <TableauEditionsGeste editions={editions} />
      <div className="rig-insm__defile">
        <header>
          <Intitule className="rig-kicker">{neuf ? 'Nouveau bateau' : `${navire ? 'Navire' : 'Bateau fluvial'} ${deLaBase(BATEAU, navire ? "Numéro d'enregistrement" : "Numéro d'immatriculation")}`}</Intitule>
          {v(BATEAU, 'Nom') && <h2>{v(BATEAU, 'Nom')}</h2>}
        </header>
        {lecture && fiche?.motif && <p className="rig-eg-note" role="note">{fiche.motif}</p>}
        <MosaiqueDe groupes={[
          { titre: navire ? NAVIRE : BATEAU, champs: 8, sujet: BATEAU, contenu: <fieldset disabled={occupe || lecture}>
            {neuf && (
              <div role="radiogroup" aria-label={NATURE} className="rig-insm__choix">
                {[[NAVIRE, 'Navire (de mer)'], [FLUVIAL, 'Bateau fluvial']].map(([x, dit]) => (
                  <label key={x} className={v(BATEAU, NATURE) === x ? 'rig-insm__choisi' : undefined}>
                    <input type="radio" name="nature-du-bateau" checked={v(BATEAU, NATURE) === x} onChange={() => poser(BATEAU, NATURE, x!)} />{dit}
                  </label>
                ))}
              </div>
            )}
            <div className="rig-insm__champs rig-bloc__champs">
              {champs.map((c) => <ChampSaisie key={c.libelle} champ={c} valeur={v(BATEAU, c.libelle)} erreur={rouges.erreurs[cleChamp(BATEAU, c.libelle)]} changer={(x) => poser(BATEAU, c.libelle, x)} />)}
            </div>
          </fieldset> },
          navire && !!liste && !exemple && { titre: PARTS, champs: 1, liste: true, contenu: <fieldset disabled={occupe || lecture} aria-label={PARTS} aria-invalid={fautePart ? true : undefined}>
            {parts.map((l, i) => (
              <Coproprietaire key={l.id ?? `neuf-${i}`} champ={liste} ligne={l} rang={i + 1} lecture={occupe || lecture} seul={parts.length === 1}
                              changer={(x) => poserParts(parts.map((p, j) => (j === i ? { ...p, ...x } : p)))} retirer={() => poserParts(parts.filter((_, j) => j !== i))} />
            ))}
            {parts.length === 0 && <p className="rig-insm__adresse">Ajoutez ceux à qui le navire appartient : leurs parts font 100 % ensemble.</p>}
            {fautePart ? <p className="rig-insm__alerte" role="alert">{fautePart}</p>
              : parts.length > 0 && <p className={somme === 100 ? 'rig-insm__adresse' : 'rig-insm__alerte'} role="status">Parts : {somme.toLocaleString('fr-FR')} % sur 100 %</p>}
            {!lecture && <div><button type="button" className="rig-lm-outil" onClick={() => poserParts([...parts, parts.length === 0 ? { Civilité: MORALE, 'Part (%)': '100', Gérant: 'oui' }
              : { Civilité: MORALE, ...(somme < 100 ? { 'Part (%)': String(Math.round((100 - somme) * 1e6) / 1e6).replace('.', ',') } : {}) }])}>Ajouter un copropriétaire</button></div>}
          </fieldset> },
          !neuf && !exemple && { titre: LIEES, champs: 1, liste: true, compte: inscriptions.length, contenu: <>
            <Inscriptions lignes={inscriptions} />
            {!navire && <p className="rig-insm__adresse">L’état des inscriptions d’un bateau fluvial s’édite au nom de son débiteur, dans « État d’endettement ».</p>}
          </> },
          !!anciennes && anciennes.lignes.length > 0 && { titre: PRECEDENTES, champs: 1, liste: true, contenu: <Tableau colonnes={anciennes.colonnes} lignes={anciennes.lignes} /> },
        ]} />
      </div>
      <footer className="rig-insm__pied rig-gestes-hauts">
        <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={occupe || !commencee || lecture} onClick={() => void enregistrer()}>{neuf ? 'Créer le bateau' : 'Enregistrer'}</button>
        <span>Ctrl+Entrée</span>
        {commencee && <button type="button" className="rig-lm-outil" disabled={occupe} onClick={() => { poserSaisies({}); rouges.poser({}); annoncer(null) }}>Annuler la saisie</button>}
        {navire && !neuf && !exemple && !lecture && <button type="button" className="rig-lm-outil" disabled={occupe || commencee} onClick={() => void editer()}>{ETAT}</button>}
        {occupe && <EnCours>En cours…</EnCours>}
      </footer>
    </div>
  )
}

/** Un coproprietaire : societe ou personne, sa part, et ce qui l'identifie. */
function Coproprietaire({ champ, ligne, rang, seul, lecture, changer, retirer }: {
  champ: ChampEcranVue; ligne: LigneEditable; rang: number; seul: boolean; lecture: boolean; changer: (valeurs: LigneEditable) => void; retirer: () => void
}) {
  const choix = useContext(ChoixDuDossier)
  const societe = ligne['Civilité'] === MORALE
  const sansMorale = choix && { ...choix, listes: { ...choix.listes, civilites: (choix.listes['civilites'] ?? []).filter((c) => c.code !== MORALE && c.code !== 'ND') } }
  const colonnes = (champ.colonnes ?? []).filter((c) => (societe ? !DE_PERSONNE.includes(c) : !DE_SOCIETE.includes(c)))
  return (
    <div className="rig-fiche-ligne" role="group" aria-label={`Copropriétaire ${rang}`}>
      <div className="rig-fiche-ligne__tete">
        <div role="radiogroup" aria-label={`Copropriétaire ${rang} : société ou personne`} className="rig-insm__choix">
          {[[true, 'Société'], [false, 'Personne physique']].map(([x, dit]) => (
            <label key={String(x)} className={societe === x ? 'rig-insm__choisi' : undefined}>
              <input type="radio" name={`copropriétaire-${rang}`} checked={societe === x} onChange={() => changer({ Civilité: x ? MORALE : '' })} />{dit}
            </label>
          ))}
        </div>
        {!(seul && !ligne.id) && <button type="button" className="rig-bouton rig-bouton--plat" disabled={lecture} onClick={retirer}>Retirer</button>}
      </div>
      <div className="rig-champs rig-eg-champs">
        {colonnes.map((c) => <Cellule key={c} champ={champ} choix={sansMorale} colonne={c} ligne={ligne} rang={rang} lecture={lecture} changer={changer} />)}
      </div>
    </div>
  )
}

/** Les inscriptions prises sur le bateau ; une inscription en vigueur s'ouvre dans la mention en marge ou la radiation, deja choisie. */
function Inscriptions({ lignes }: { lignes: readonly (readonly string[])[] }) {
  const ouvrirEcran = useContext(OuvrirEcran)
  if (lignes.length === 0) return <p className="rig-insm__adresse">Aucune inscription liée</p>
  return (
    <div className="rig-crep__inscriptions">
      <table>
        <thead><tr>{['Inscription', 'Date', 'Type', 'Débiteurs', 'Situation'].map((c) => <th key={c} scope="col">{c}</th>)}{ouvrirEcran && <th scope="col">Suite</th>}</tr></thead>
        <tbody>
          {lignes.map(([numero, date, type, debiteurs, situation, id]) => (
            <tr key={id}>
              <td>{numero}</td><td>{date}</td><td>{type}</td><td>{debiteurs}</td><td>{situation}</td>
              {ouvrirEcran && <td>{situation === 'En vigueur' && (
                <div className="rig-insm__gestes">
                  {[['PROC_MMA', 'Mention'], ['PROC_RADINS', 'Radier']].map(([code, dit]) => (
                    <button key={code} type="button" className="rig-lm-outil" aria-label={`${dit} ${numero}`} onClick={() => ouvrirEcran({ code: code!, groupe: 'Inscriptions', id: `I${id}`, nom: debiteurs ?? '' })}>{dit}</button>
                  ))}
                </div>
              )}</td>}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

const Tableau = ({ colonnes, lignes }: { colonnes: readonly string[]; lignes: readonly (readonly string[])[] }) => (
  <div className="rig-crep__inscriptions">
    <table>
      <thead><tr>{colonnes.map((c) => <th key={c} scope="col">{c}</th>)}</tr></thead>
      <tbody>{lignes.map((l, i) => <tr key={i}>{l.map((x, k) => <td key={k}>{x}</td>)}</tr>)}</tbody>
    </table>
  </div>
)

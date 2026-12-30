// « CRÉANCIERS RÉPERTORIÉS » (Procedures RIG v2 : CREANREP et XCREANREP ; lot 6 du plan-502d009e, 30/12/2026) : les creanciers habituels, retrouves par leur abrege. A gauche la
// liste, cherchee dans la base du greffe ; a droite la fiche, la meme pour creer et pour corriger. Serveur : LecteurCreanciersRepertories.cs, EcrivainCreanciersRepertories.cs.
// La saisie commencee est gardee creancier par creancier (useBrouillon) : en ouvrir un autre ne la perd pas. Seul ce qui change part au serveur.
// Les mots et les filets sont ceux du lot d'inscriptions ouvert (rig-insm, rig-ecrans-generes.css) : la meme mise en page, deux panneaux.
import { useEffect, useState } from 'react'
import { useBrouillon, useBrouillonCommence, useRepere } from '../brouillons'
import { EnCours, PointEtat } from '../composants/ListeModerne'
import { Intitule } from '../composants/Vignette'
import type { ChampEcranVue, DescripteurEcranVue } from '../plan/types'
import { MosaiqueDe } from './guichet/MosaiqueDe'
import { ChoixDuDossier, useChoixDuDossier } from './formes/choixDuDossier'
import {
  AFAIRE, Annonce, ChampSaisie, ENCOURS, SAISIES, aCorriger, champLu, cleChamp, envoyerGeste, erreursDeChamps, formatFaux, obligatoire, sirenValide, useAnnonce, useErreurs, useFiche, useGeste, useLignes,
  useRecherche, type Erreurs, type FicheVue, type LigneTenue, type LignesTenues, type Saisies,
} from './formes/commun'

const NOUVEAU = 'nouveau'
const CREANCIER = 'Créancier', ADRESSE = 'Adresse', RETRAIT = 'Désactivation', LIEES = 'Inscriptions liées'
const TYPE = 'Type de créancier', PHYSIQUE = 'Personne physique'
const FILTRES = [['', 'Tous'], ['Actif', 'Proposés à la saisie'], ['Désactivé', 'Désactivés']] as const

export function EcranCreanciersRepertories({ descripteur: d }: { descripteur: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const [texte, poserTexte] = useRepere('recherche', '')
  const [etat, poserEtat] = useRepere<string>('état', '')
  const [ouvert, ouvrir] = useRepere<string | null>('créancier ouvert', null)
  const [criteres, poserCriteres] = useState<Saisies>(etat === '' ? {} : { État: etat })
  const { visibles, etablie } = useRecherche(lues, texte, criteres, false)
  const lignes = visibles.filter((l) => etat === '' || l.etat === (etat === 'Actif' ? AFAIRE : ENCOURS))
  const [annonce, annoncer] = useAnnonce()
  const choix = useChoixDuDossier(d, '', '')
  const commence = useBrouillonCommence()

  return (
    <ChoixDuDossier.Provider value={choix}>
      <div className="rig-proc__corps rig-eg rig-insm rig-crep" data-forme="Créanciers répertoriés" data-saisie-tenue>
        <aside className="rig-zone rig-panneau rig-insm__lot" aria-label="Les créanciers">
          <input className="rig-saisie-champ__saisie rig-crep__recherche" type="search" aria-label="Rechercher un créancier" placeholder={d.recherche} value={texte} onChange={(e) => poserTexte(e.target.value)} />
          <div className="rig-crep__filtres" role="group" aria-label="Afficher">
            {FILTRES.map(([valeur, libelle]) => (
              <button key={valeur} type="button" className="rig-lm-outil" aria-pressed={etat === valeur} onClick={() => { poserEtat(valeur); poserCriteres(valeur === '' ? {} : { État: valeur }) }}>{libelle}</button>
            ))}
          </div>
          <ul className="rig-insm__recues">
            {lignes.map((l) => (
              <li key={l.id ?? l.nom}>
                <button type="button" aria-current={(l.id ?? l.nom) === ouvert} onClick={() => { ouvrir(l.id ?? l.nom); annoncer(null) }}>
                  <span className="rig-insm__debiteur">{l.nom}</span>
                  <span className="rig-insm__precisions">{l.precisions}</span>
                  {l.etat === ENCOURS && <PointEtat teinte="gris">Désactivé</PointEtat>}
                  {l.id && commence(`créancier ${l.id}`) && <PointEtat teinte="orange">Non enregistré</PointEtat>}
                </button>
              </li>
            ))}
            {lignes.length === 0 && <li><p className="rig-eg-note" role="note">{etablie || lues.vue?.mode === 'exemple' ? 'Aucun créancier ne répond à cette recherche.' : 'Lecture du répertoire…'}</p></li>}
          </ul>
          {lues.vue?.message && <p className="rig-eg-note" role="note">{lues.vue.message}</p>}
          <div className="rig-gestes-hauts"><button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={() => { ouvrir(NOUVEAU); annoncer(null) }}>Nouveau créancier</button></div>
        </aside>
        <section className="rig-zone rig-panneau rig-insm__fiche" aria-label="Le créancier">
          <Annonce texte={annonce} />
          {ouvert === null ? <p className="rig-eg-note" role="note">Choisissez un créancier dans la liste, ou créez-en un.</p>
            : <Creancier key={ouvert} d={d} cle={ouvert} ligne={lues.lignes.find((l) => (l.id ?? l.nom) === ouvert)} lues={lues} annoncer={annoncer} ouvrir={ouvrir} />}
        </section>
      </div>
    </ChoixDuDossier.Provider>
  )
}

function Creancier({ d, cle, ligne, lues, annoncer, ouvrir }: {
  d: DescripteurEcranVue; cle: string; ligne: LigneTenue | undefined; lues: LignesTenues; annoncer: ReturnType<typeof useAnnonce>[1]; ouvrir: (cle: string | null) => void
}) {
  const neuf = cle === NOUVEAU, groupe = ligne?.groupe ?? d.groupes[0]!
  // La fiche se lit par sa cle : un creancier que la recherche ne montre plus reste ouvert.
  const { fiche: lue, relire } = useFiche(d, neuf || (ligne && !ligne.id) ? undefined : { i: -1, id: cle, groupe, nom: '', precisions: '', etat: '', faites: [] }, lues.vue)
  const [fiche, poserFiche] = useState<FicheVue | null>(null)
  useEffect(() => { if (lue?.fiche) poserFiche(lue.fiche) }, [lue])
  const [saisies, poserSaisies] = useBrouillon<Saisies>(`créancier ${cle}`, {}, SAISIES)
  const jouer = useGeste(d, lues.vue, annoncer)
  const rouges = useErreurs()
  const [occupe, poserOccupe] = useState(false)
  const exemple = ligne !== undefined && !ligne.id
  const deLaBase = (section: string, libelle: string): string => champLu(fiche, section, libelle)?.valeur
    ?? (exemple && section !== RETRAIT ? ligne.valeurs?.[d.colonnes.findIndex((c) => c.libelle === libelle)] : undefined) ?? (libelle === TYPE ? 'Personne morale' : neuf && libelle === 'Pays' ? 'FRA' : '')
  const v = (section: string, libelle: string) => saisies[cleChamp(section, libelle)] ?? deLaBase(section, libelle)
  const poser = (section: string, libelle: string, valeur: string) => {
    const c = cleChamp(section, libelle)
    poserSaisies((avant) => (valeur === deLaBase(section, libelle) && libelle !== TYPE ? Object.fromEntries(Object.entries(avant).filter(([k]) => k !== c)) : { ...avant, [c]: valeur }))
    rouges.retirer(c)
  }
  const physique = v(CREANCIER, TYPE) === PHYSIQUE
  const montre = (libelle: string) => (physique ? libelle !== 'Forme juridique' : !['Civilité', 'Prénoms', "Nom d'usage"].includes(libelle))
  const champs = (section: string): ChampEcranVue[] => (d.sections.find((s) => s.titre === section)?.champs ?? []).filter((c) => c.libelle !== TYPE && montre(c.libelle))
  const commencee = Object.keys(saisies).length > 0
  const siren = v(CREANCIER, 'SIREN').replace(/\s/g, '')

  /** Ce que le serveur refuserait, dit avant l'envoi. Une valeur reprise de l'ancien logiciel et laissee telle quelle n'est pas redemandee. */
  const controler = (): Erreurs => Object.fromEntries([CREANCIER, ADRESSE].flatMap((s) => champs(s).flatMap((c) => {
    const k = cleChamp(s, c.libelle), valeur = v(s, c.libelle).trim()
    if (!neuf && !(k in saisies) && !(c.libelle === 'Civilité' && cleChamp(CREANCIER, TYPE) in saisies)) return []
    const message = valeur === '' ? (c.obligatoire ? obligatoire(physique && c.libelle === 'Désignation' ? 'Nom' : c.libelle) : null) : formatFaux(c, valeur)
    return message ? [[k, message] as const] : []
  })))
  const valeurs = (): Saisies => (neuf ? { [cleChamp(CREANCIER, TYPE)]: v(CREANCIER, TYPE), ...saisies } : saisies)

  const enregistrer = async () => {
    if (occupe || !commencee) return
    const fautes = controler()
    rouges.poser(fautes)
    const n = Object.keys(fautes).length
    if (n > 0) { annoncer({ refus: aCorriger(n) }); return }
    poserOccupe(true)
    try {
      const r = await jouer({ type: neuf ? 'Ajouter' : 'Modifier', groupe, ids: neuf ? [] : [cle], valeurs: valeurs() }, 'Démonstration : rien n’est enregistré.', lues.relire)
      rouges.poser(erreursDeChamps(r))
      if (!r?.fait) return
      if (r.avertissement) annoncer({ aVerifier: r.message })
      poserSaisies({})
      if (neuf && r.ids[0]) ouvrir(r.ids[0]); else relire()
    } finally { poserOccupe(false) }
  }
  /** Le nom, la forme et l'adresse que le greffe a deja pour ce SIREN remplissent les champs vides. */
  const reprendre = async () => {
    poserOccupe(true)
    try {
      const r = await envoyerGeste(d, { type: neuf ? 'Ajouter' : 'Modifier', groupe, ids: neuf ? [] : [cle], valeurs: valeurs(), verifier: true })
      const repris = Object.entries(r?.propositions ?? {})
      if (repris.length > 0) {
        poserSaisies((avant) => ({ ...avant, ...Object.fromEntries(repris) }))
        rouges.retirer(...repris.map(([k]) => k))
        annoncer(`Repris de ce que le greffe connaît : ${repris.map(([k]) => k.split(' › ')[1]!.toLowerCase()).join(', ')}.`)
      } else if (r?.message.includes('le greffe connaît')) annoncer({ aVerifier: r.message })
      else if (r) annoncer('Rien à reprendre : le greffe n’a pas d’autre information sous ce SIREN.')
    } finally { poserOccupe(false) }
  }

  if (!neuf && !exemple && fiche === null) return <p className="rig-eg-note" role="note">{lue?.message ?? 'Lecture du créancier…'}</p>
  const saisie = (section: string) => champs(section).map((c) => (
    <ChampSaisie key={c.libelle} champ={c.libelle === 'Désignation' && physique ? { ...c, libelle: 'Nom' } : c} valeur={v(section, c.libelle)} erreur={rouges.erreurs[cleChamp(section, c.libelle)]}
                 changer={(x) => poser(section, c.libelle, x)} />
  ))
  const nombre = champLu(fiche, LIEES, "Nombre d'inscriptions")?.valeur ?? ''
  const inscriptions = champLu(fiche, LIEES, 'Dernières inscriptions')
  return (
    <div className="rig-insm__recue" ref={rouges.racine} onKeyDown={(e) => { if (e.ctrlKey && e.key === 'Enter') { e.preventDefault(); void enregistrer() } }}>
      <div className="rig-insm__defile">
        <header>
          <Intitule className="rig-kicker">{neuf ? 'Nouveau créancier' : `Créancier ${deLaBase(CREANCIER, 'Code abrégé')}`}</Intitule>
          {v(CREANCIER, 'Désignation') && <h2>{v(CREANCIER, 'Désignation')}</h2>}
          {!neuf && <PointEtat teinte={deLaBase(RETRAIT, 'Désactivé') === 'oui' ? 'gris' : 'vert'}>{deLaBase(RETRAIT, 'Désactivé') === 'oui' ? 'Désactivé : plus proposé à la saisie' : 'Proposé à la saisie'}</PointEtat>}
        </header>
        <fieldset disabled={occupe}>
          <MosaiqueDe groupes={[
            { titre: CREANCIER, champs: 8, sujet: 'Créancier', contenu: <>
              <div role="radiogroup" aria-label={TYPE} className="rig-insm__choix">
                {['Personne morale', PHYSIQUE].map((x) => (
                  <label key={x} className={v(CREANCIER, TYPE) === x ? 'rig-insm__choisi' : undefined}>
                    <input type="radio" name={`type-${cle}`} checked={v(CREANCIER, TYPE) === x} onChange={() => poser(CREANCIER, TYPE, x)} />{x}
                  </label>
                ))}
              </div>
              <div className="rig-insm__champs rig-bloc__champs">{saisie(CREANCIER)}</div>
              {commencee && sirenValide(siren) && <div><button type="button" className="rig-lm-outil" onClick={() => void reprendre()}>Reprendre ce que le greffe connaît de ce SIREN</button></div>}
            </> },
            { titre: ADRESSE, champs: 6, contenu: <div className="rig-insm__champs rig-bloc__champs">{saisie(ADRESSE)}</div> },
            !neuf && { titre: RETRAIT, champs: 2, contenu: <>
              {saisie(RETRAIT)}
              <p className="rig-insm__adresse">{d.sections.find((s) => s.titre === RETRAIT)?.consigne}</p>
            </> },
            inscriptions && { titre: LIEES, champs: 1, liste: true, compte: Number(nombre).toLocaleString('fr-FR'), contenu: <>
              {inscriptions.lignes.length === 0 && <p className="rig-insm__adresse">Aucune inscription liée</p>}
              {inscriptions.lignes.length > 0 && (
                <div className="rig-crep__inscriptions">
                  <table>
                    <thead><tr>{inscriptions.colonnes.map((c) => <th key={c} scope="col">{c}</th>)}</tr></thead>
                    <tbody>{inscriptions.lignes.map((l) => <tr key={l[0]}>{l.map((x, k) => <td key={k}>{x}</td>)}</tr>)}</tbody>
                  </table>
                </div>
              )}
              {Number(nombre) > inscriptions.lignes.length && <p className="rig-insm__adresse">Les {inscriptions.lignes.length} plus récentes.</p>}
            </> },
          ]} />
        </fieldset>
      </div>
      <footer className="rig-insm__pied rig-gestes-hauts">
        <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={occupe || !commencee} onClick={() => void enregistrer()}>{neuf ? 'Créer le créancier' : 'Enregistrer'}</button>
        <span>Ctrl+Entrée</span>
        {commencee && <button type="button" className="rig-lm-outil" disabled={occupe} onClick={() => { poserSaisies({}); rouges.poser({}); annoncer(null) }}>Annuler la saisie</button>}
        {occupe && <EnCours>Enregistrement…</EnCours>}
      </footer>
    </div>
  )
}

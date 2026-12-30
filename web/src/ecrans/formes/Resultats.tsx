// LA RECHERCHE COMMUNE des formes qui retrouvent un objet avant d'agir dessus (Consultation, Fiche) : les criteres de
// la fiche RIG v2 dans le panneau de gauche, la liste des resultats a droite (liste moderne). Les criteres filtrent les
// lignes a l'ecran : chaque critere rempli doit se lire dans la ligne.
// DANS LA BASE (plan « RIG v3 100 % fonctionnel », lot 2) : quand un lecteur de l'ecran sait chercher (vue.recherche),
// le texte et les criteres partent aussi au serveur, un instant apres la frappe ; les lignes ainsi cherchees ne sont pas
// refiltrees a l'ecran : la base a deja choisi. La regle est celle de toutes les formes (useRecherche, commun.tsx).
// L'APERCU (/draft du 17/12/2026, conv-2696, « La barre ») : une ligne cliquee, ou atteinte aux fleches depuis le champ ou la liste, montre
// sa fiche a droite sans quitter la liste ; « Modifier », le double-clic ou Entree ouvrent la fiche entiere. Ses gestes nommes y partent
// aussi, sur les valeurs que la fiche lue affiche.
// OUVERT DEPUIS UN DOSSIER (conv-3132) : la recherche part de son numero ; une seule ligne pour lui, sa fiche s'ouvre d'elle-meme.

import { useContext, useEffect, useRef, useState, type ReactNode } from 'react'
import {
  BarreSelection, ChampsFiche, EnteteListe, FicheLaterale, ListeModerne, Pastille, PiedListe, PointEtat, useSelectionListe,
  type ActionLigne,
} from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  Annonce, DossierDeLEcran, NoteRecherche, PanneauCriteres, Provenance, TableLignes, actionsCopieLignes, cleLigne, deLaBase, enClair, etatDe, synthese, teinteEtat, teinteGroupe, useFiche, useRienPourLeDossier,
  type CompteRendu, type FicheVue, type LignesTenues, type LigneTenue, type Saisies, type VueLignesEcran,
} from './commun'
import { ChoixDuDossier, direCode } from './choixDuDossier'
import { useRechercheEtFacettes } from './facettes'
import { useColonnes } from './ResultatsEnColonnes'
import { Intitule } from '../../composants/Vignette'

/** Ce que l'apercu d'une ligne sait faire : le libelle du bouton qui ouvre la fiche entiere, et les gestes nommes. */
export interface GestesApercu {
  ouvrir: (l: LigneTenue, fiche: FicheVue | null) => string
  gestes: (l: LigneTenue, fiche: FicheVue | null) => ActionLigne[]
}

/** Le temps qu'une ligne reste choisie avant que sa fiche soit lue : aux fleches, les lignes traversees ne chargent pas le serveur. */
const DELAI_LECTURE = 150

function Apercu({ d, l, vue, fermer, ouvrir, gestes }: {
  d: DescripteurEcranVue; l: LigneTenue; vue: VueLignesEcran | null; fermer: () => void; ouvrir: () => void; gestes: GestesApercu
}) {
  const cle = cleLigne(l)
  const [lue, poserLue] = useState(l)
  useEffect(() => {
    const minuterie = setTimeout(() => poserLue(l), DELAI_LECTURE)
    return () => clearTimeout(minuterie)
    // l : sa cle suffit (un redessin rend une ligne neuve de meme cle).
  }, [cle])
  const aJour = cleLigne(lue) === cle
  const { fiche: vueFiche } = useFiche(d, lue, vue)
  const fiche = aJour ? vueFiche?.fiche ?? null : null
  const enLecture = deLaBase(vue, l) && (!aJour || vueFiche === null)
  const etat = etatDe(d, l)
  const listes = useContext(ChoixDuDossier)?.listes
  // Comme la fiche ouverte : un code du greffe a son libelle, une date en jj/mm/aaaa, une case en Oui / Non, une liste editable en lignes (enClair) ; un champ que le descripteur n'a pas reste tel quel.
  const dire = (section: string, libelle: string, valeur: string) => {
    const decrit = d.sections.find((s) => s.titre === section)?.champs.find((c) => c.libelle === libelle)
    const code = listes?.[decrit?.listeDeCodes ?? '']?.find((c) => c.code === valeur)
    return code ? direCode(code) : decrit ? enClair(decrit, valeur) : valeur
  }
  // L'apercu montre ce que l'objet PORTE : une section de saisie encore vide (Decision, Facturation) attend la fiche ouverte.
  const sections = fiche?.sections.map((s) => ({ ...s, champs: s.champs.filter((c) => c.colonnes.length === 0) })).filter((s) => s.champs.some((c) => c.valeur.trim() !== '')) ?? []
  const [nom = '', ...numeros] = l.nom.split(' · ')
  return (
    <FicheLaterale nom={nom} precisions={[...numeros, l.precisions].filter((t) => t !== '').join(' · ')} fermer={fermer} actions={enLecture ? [] : [
      { libelle: gestes.ouvrir(l, fiche), fort: true, agir: ouvrir }, ...gestes.gestes(l, fiche)]}>
      <p className="rig-lm-fiche__etat">
        <PointEtat teinte={teinteEtat(etat)}>{etat?.libelle ?? l.etat}</PointEtat>
        {d.groupes.length > 1 && <Pastille teinte={teinteGroupe(d, l.groupe)}>{l.groupe}</Pastille>}
      </p>
      {enLecture && <p className="rig-eg-note" role="status">Lecture de la fiche…</p>}
      {aJour && vueFiche?.message && vueFiche.mode !== 'base' && <p className="rig-eg-note" role="note">{vueFiche.message}</p>}
      {fiche?.lectureSeule && fiche.motif && <p className="rig-eg-note" role="note">Verrouillé : {fiche.motif}.</p>}
      {sections.map((s) => (
        <section key={s.titre}>
          {sections.length > 1 && <Intitule balise="h3" className="rig-lm-fiche__section">{s.titre}</Intitule>}
          <ChampsFiche champs={s.champs.map((c) => ({ libelle: c.libelle, valeur: dire(s.titre, c.libelle, c.valeur.trim()) }))} />
        </section>
      ))}
    </FicheLaterale>
  )
}

export function Resultats({ d, lignes: lues, ouvrir, forme, invite, mode, annonce, gestes }: {
  d: DescripteurEcranVue; lignes: LignesTenues; ouvrir: (l: LigneTenue) => void; forme: string; invite: string
  /** A droite de la barre (une Fiche : le choix « Un dossier | Par lot », FicheParLot.tsx) ; absent, rien. */
  mode?: ReactNode
  /** Le compte rendu d'un geste parti de l'apercu. */
  annonce: CompteRendu
  gestes: GestesApercu
}) {
  const { vue, lignes } = lues
  const dossier = useContext(DossierDeLEcran)
  const [texte, poserTexte] = useState(dossier?.numero ?? '')
  const [criteres, poserCriteres] = useState<Saisies>({})
  const { visibles: trouvees, enBase, filtre, etablie, facettes } = useRechercheEtFacettes(d, lues, texte, criteres)
  const { rangees: visibles, colonnes } = useColonnes(d, vue, trouvees)
  const rien = useRienPourLeDossier(texte, poserTexte, etablie)
  // La fiche unique du dossier s'ouvre a l'arrivee, et une fois : revenu aux resultats (« ← Résultats »), l'agent y reste.
  const arrivee = dossier !== null && !dossier.arrive && etablie && texte === dossier.numero
  useEffect(() => {
    if (!arrivee) return
    dossier.arrive = true
    if (visibles.length === 1) ouvrir(visibles[0]!)
    // Les lignes etablies de l'arrivee : la suite ne rejoue rien.
  }, [arrivee])
  // La ligne de l'apercu, par son objet : une relecture renumerote les lignes. Sortie de la liste, l'apercu se ferme.
  const [apercue, poserApercue] = useState<string | null>(null)
  const rang = apercue === null ? -1 : visibles.findIndex((l) => cleDApercu(l) === apercue)
  const ligne = visibles[rang]
  const corps = useRef<HTMLDivElement>(null)
  useEffect(() => { corps.current?.querySelector('tr[aria-current]')?.scrollIntoView?.({ block: 'nearest' }) }, [apercue])
  const montrer = (l: LigneTenue | undefined) => { if (l) poserApercue(cleDApercu(l)) }
  const parcourir = (sens: 1 | -1) => montrer(visibles[ligne ? Math.min(visibles.length - 1, Math.max(0, rang + sens)) : 0])
  const valider = () => { if (ligne) ouvrir(ligne); else montrer(visibles[0]) }
  // Les lignes cochees, par leur objet (cleDApercu) : une relecture renumerote l.i ; sorties par un filtre, elles quittent la selection.
  const selection = useSelectionListe(visibles.map(cleDApercu))
  const cochees = new Set(visibles.filter((l) => selection.estCochee(cleDApercu(l))).map((l) => l.i))
  return (
    <div className="rig-proc__corps rig-eg" data-forme={forme} ref={corps}>
      <PanneauCriteres d={d} criteres={criteres} changer={(c, v) => poserCriteres((avant) => ({ ...avant, [c]: v }))}
                       effacer={() => poserCriteres({})} />
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={synthese(d, vue, lignes, { montrees: filtre ? visibles.length : undefined })}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche, valider, parcourir }} facettes={facettes} mode={mode} />
        <Annonce texte={annonce} />
        <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length} ouverte={ligne?.i} ouvrirEntiere={ouvrir} rien={rien} colonnes={colonnes}
                     ouvrir={(l) => poserApercue(apercue === cleDApercu(l) ? null : cleDApercu(l))}
                     clavier={{ parcourir, valider, fermer: ligne ? () => poserApercue(null) : undefined }}
                     cases={{
                       cochees, cochable: () => true, toutes: () => selection.basculerToutes(),
                       basculer: (i) => { const l = visibles.find((x) => x.i === i); if (l) selection.basculer(cleDApercu(l)) },
                     }} />
        {/* La fiche s'ancre au cadre du tableau adjacent, y compris quand une sélection affiche ses actions. */}
        {ligne && <Apercu d={d} l={ligne} vue={vue} fermer={() => poserApercue(null)} ouvrir={() => ouvrir(ligne)} gestes={gestes} />}
        <BarreSelection nombre={selection.cochees.length} vider={selection.vider}
                        actions={actionsCopieLignes(d, () => visibles.filter((l) => selection.estCochee(cleDApercu(l))))} />
        <PiedListe aide={invite}>
          {vue && <Provenance vue={vue} />}
          <NoteRecherche enBase={enBase} />
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

/** Une ligne d'exemple n'a pas d'identifiant : son nom et ses precisions la distinguent. */
const cleDApercu = (l: LigneTenue) => (l.id ? cleLigne(l) : `${l.groupe}\u0000${l.nom}\u0000${l.precisions}`)

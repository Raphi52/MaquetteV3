// FORME « CONSULTATION » : les ecrans « Trouver ». Criteres, resultats, puis la fiche de la ligne en LECTURE SEULE,
// par sections (les anciennes marches de l'escalier). Les gestes que la fiche RIG v2 nomme (Exporter, Signaler...)
// se posent sur la fiche ouverte. Une ligne de la base ouvre sa fiche LUE (useFiche, plan « RIG v3 100 % fonctionnel »,
// lot 2) ; ses gestes vont a l'ecrivain de la procedure (type Agir), sinon ils disent « Demonstration ».
// Ouvert par le geste d'un autre ecran (« Envoyer au VGED » ouvre « Dossier RCS », lot 19 du plan-0b5d53ce), l'ecran s'ouvre sur la fiche
// rendue par ce geste (useFicheOuverte), lue sans recherche ; « ← Résultats » revient a la liste.
// LE PASSEPORT ET LA MOSAÏQUE (plan-3f307c79, lot 2) : comme la Fiche (FicheSommaire.tsx), l'objet ouvert et ses sections numerotees dans le
// passeport, toutes ses sections en blocs teintes, leurs valeurs en tuiles « À lire ».

import { useContext, useEffect, useRef, useState } from 'react'
import { PointEtat } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import { EcranVisible } from '../../plan/visibilite'
import { ChoixDuDossier, useChoixDuDossier } from './choixDuDossier'
import { Resultats } from './Resultats'
import { ResultatsEnColonnes } from './ResultatsEnColonnes'
import { FicheSommaire } from './FicheSommaire'
import { Annonce, DossierDeLEcran, OuvrirDossier, type Erreurs, etatDe, gestesDe, refus, teinteEtat, useAnnonce, useFiche, useFicheOuverte, useGeste, useLignes, type LigneTenue,
} from './commun'

/** Une fiche en lecture n'a jamais de rouge : le meme objet a chaque rendu (FicheSommaire compare ses rouges d'un rendu a l'autre). */
const AUCUN_ROUGE: Erreurs = {}

export function FormeConsultation({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const [ouverte, poserOuverte] = useState<number | null>(null)
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  // « ← Résultats » : la fiche unique du dossier d'ou l'ecran vient ne se rouvre pas d'elle-meme (Resultats.tsx).
  const dossier = useContext(DossierDeLEcran)
  // La fiche qu'un geste a fait ouvrir dans cet ecran (« Envoyer au VGED », lot 19 du plan-0b5d53ce), sinon la ligne choisie.
  const [ouverteParGeste, fermerOuverteParGeste] = useFicheOuverte()
  const sel = ouverteParGeste ?? (ouverte === null ? undefined : lignes.find((l) => l.i === ouverte))
  const { fiche } = useFiche(d, sel, vue)
  // La liste se relit quand on y revient (de l'onglet où l'on a radié, renouvelé... ou de sa fiche) : elle montrait encore l'état d'avant.
  // Jamais sous une fiche ouverte : la ligne choisie est tenue par son rang.
  const enListe = useContext(EcranVisible) && !sel
  const etaitEnListe = useRef(true)
  useEffect(() => {
    if (enListe && !etaitEnListe.current) relire()
    etaitEnListe.current = enListe
  }, [enListe, relire])
  const codes = useChoixDuDossier(d, '', '')
  const ouvrirPage = useContext(OuvrirDossier)

  const gestes = gestesDe(d).filter((g) => g !== 'Valider' && g !== 'Rechercher')
  const agir = (g: string, l: LigneTenue) => void jouer({ type: 'Agir', nom: g, groupe: l.groupe, ids: [l.id], valeurs: {} }, refus(g, `: « ${l.nom} »`), relire)
  if (!sel) {
    if (d.colonnes.length > 0) {
      return <ChoixDuDossier.Provider value={codes}>
        <ResultatsEnColonnes d={d} lignes={lues} annonce={annonce} ouvrir={(l) => { poserOuverte(l.i); annoncer(null) }} />
      </ChoixDuDossier.Provider>
    }
    return <Resultats d={d} lignes={lues} forme="Consultation" invite="Choisissez une ligne pour lire sa fiche." annonce={annonce}
                      gestes={{ ouvrir: () => 'Ouvrir la fiche', gestes: (l) => gestes.map((g) => ({ libelle: g, agir: () => agir(g, l) })) }}
                      ouvrir={(l) => { poserOuverte(l.i); annoncer(null) }} />
  }
  const etat = etatDe(d, sel)
  // Un bouton gris dit pourquoi, sous la barre et au survol ; une meme raison pour plusieurs boutons ne se dit qu'une fois.
  const inactifs = fiche?.fiche?.gestesInactifs ?? {}
  const raisons = [...new Set(gestes.flatMap((g) => inactifs[g] ?? []))].map((r) => `${gestes.filter((g) => inactifs[g] === r).join(', ')} : ${r}`)
  const page = fiche?.fiche?.numeroDeLaPage
  const retour = () => { if (dossier) dossier.arrive = true; fermerOuverteParGeste(); poserOuverte(null); annoncer(null) }
  return (
    <div className="rig-proc__corps rig-eg" data-forme="Consultation">
      {/* Le passeport et les sections en deux panneaux, comme la Fiche (FicheSommaire.tsx). */}
      <FicheSommaire key={`${sel.groupe}|${sel.id ?? sel.i}`} sections={d.sections} saisies={{}} changer={() => {}} lecture fiche={fiche?.fiche ?? null}
                     erreurs={AUCUN_ROUGE} etiquette={`${d.titre} — ${sel.nom}`} passeport={{
                       procedure: d.titre, nom: sel.nom, precisions: sel.precisions, retour,
                       etat: <PointEtat teinte={teinteEtat(etat)}>{etat?.libelle ?? sel.etat}</PointEtat>,
                       source: fiche?.fiche ? `Fiche lue dans la base du greffe${vue?.greffe ? ` ${vue.greffe}` : ''}.` : null,
                     }}
                     entete={<>
                       {gestes.length > 0 && <div className="rig-lm-outils rig-gestes-hauts">
                         {page && ouvrirPage && <button type="button" className="rig-lm-outil" onClick={() => ouvrirPage(page)}>Voir les pièces et éditions</button>}
                         <span className="rig-eg-espace" />
                         {/* Le bouton de la fiche quand c'est un geste (Exporter, Signaler, Archiver...) ; « Valider » ou « Rechercher »
                             n'en sont pas sur une fiche en lecture. fix-ok: mesure (releve des 11 descripteurs Consultation) -- aucun
                             ne declare de Gestes, leur geste V2 est leur bouton Valider (« Exporter », « Signaler »...) : d.gestes seul
                             n'affichait rien. */}
                         {gestes.map((g) => (
                           <button key={g} type="button" className="rig-lm-outil" disabled={!!inactifs[g]} title={inactifs[g]} onClick={() => agir(g, sel)}>{g}</button>
                         ))}
                       </div>}
                       {raisons.map((r) => <p key={r} className="rig-eg-note" role="note">{r}</p>)}
                       <Annonce texte={annonce} />
                       {fiche && fiche.mode !== 'base' && fiche.message && <p className="rig-eg-note" role="note">{fiche.message}</p>}
                     </>} />
    </div>
  )
}

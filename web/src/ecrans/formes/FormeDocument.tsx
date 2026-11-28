// FORME « DOCUMENT » : une visionneuse (un PDF, une image, des pages a pivoter, une page web, l'aide du greffe). A
// gauche les documents (les lignes), a droite la page ouverte et les outils de la fiche RIG v2. Pivoter tourne la page
// A L'ECRAN (une vue, rien n'est ecrit) ; tout autre geste (Enregistrer le PDF, Imprimer...) le dit : rien n'est
// enregistre tant qu'aucun ecrivain n'existe. En demonstration, aucun fichier : la page dit ce qu'elle montrerait.
// LA PIECE OUVERTE (plan « RIG v3 complet », lot 3, 28/11/2026) : une ligne de la base ouvre sa FICHE lue (le fichier, la piece, le
// titre, les pages, selon la procedure).
// SES PAGES (lot 17 du meme plan) : la fiche porte le document (FicheEcran.Document, Serveur/Socle/EcransGeneres/FichierGed.cs). Un PDF
// s'affiche dans le lecteur PDF du navigateur, comme le navigateur integre de RIG v2 (OPE_PDF._ChargerFichier, OPE_PDF.cs:295-299) ;
// une image page a page, la navigation (premiere, precedente, suivante, derniere) n'apparaissant qu'au-dela d'une page
// (OPE_IMAGE.cs:28-35) ; « Ajuster à la fenêtre » (APERCU, :35) bascule entre l'image ajustee et sa taille reelle, a l'ecran. Un
// document sans page dit pourquoi (le motif du serveur).

import { useEffect, useState } from 'react'
import { EnteteListe, ListeModerne, normaliser } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  Annonce, Provenance, Sections, TableLignes, deLaBase, gestesDe, parcoursDe, refus, synthese, texteLigne,
  useAnnonce, useFiche, useLignes,
} from './commun'
import type { DocumentFicheVue } from './commun'

/** Un geste de la fiche qui tourne la page : il change la vue, pas le fichier. */
const tourne = (geste: string) => /pivot|rotation|tourner/i.test(geste)

/** Le geste qui ajuste l'image a la fenetre (APERCU de Voir une image, OPE_IMAGE.cs:35) : il change la vue, pas le fichier. */
const ajuste = (geste: string) => /ajuster/i.test(geste)

/** Les octets d'une page (base64, le JSON d'un byte[] du serveur). */
const octets = (base64: string) => Uint8Array.from(atob(base64), (c) => c.charCodeAt(0))

/** Les adresses locales (blob:) des pages du document, rendues au navigateur quand il change. */
function usePages(document: DocumentFicheVue | null | undefined): string[] {
  const [urls, poserUrls] = useState<string[]>([])
  useEffect(() => {
    const crees = (document?.pages ?? []).map((p) => URL.createObjectURL(new Blob([octets(p)], { type: document!.type })))
    poserUrls(crees)
    return () => crees.forEach((u) => URL.revokeObjectURL(u))
  }, [document])
  return urls
}

export function FormeDocument({ d }: { d: DescripteurEcranVue }) {
  const { vue, lignes } = useLignes(d)
  const [texte, poserTexte] = useState('')
  const [ouverte, poserOuverte] = useState<number | null>(null)
  const [angle, poserAngle] = useState(0)
  const [page, poserPage] = useState(0)
  const [ajustee, poserAjustee] = useState(true)
  const [annonce, annoncer] = useAnnonce()
  const cherche = normaliser(texte.trim())
  const visibles = lignes.filter((l) => cherche === '' || normaliser(texteLigne(l)).includes(cherche))
  const sel = lignes.find((l) => l.i === ouverte) ?? visibles[0]
  const p = sel ? parcoursDe(d, sel.groupe) : d
  const { fiche } = useFiche(d, sel, vue)
  const document = fiche?.fiche?.document ?? null
  const urls = usePages(document)
  const pdf = document?.type === 'application/pdf'
  const n = urls.length
  const courante = Math.min(page, Math.max(n - 1, 0))
  useEffect(() => { poserPage(0); poserAjustee(true) }, [document])
  const jouer = (geste: string) => {
    if (tourne(geste)) { poserAngle((a) => (a + 90) % 360); annoncer(`Page tournée à l’écran (${(angle + 90) % 360}°) : le fichier n’est pas modifié.`); return }
    if (ajuste(geste) && n > 0 && !pdf) {
      annoncer(ajustee ? 'Image à sa taille réelle, à l’écran.' : 'Image ajustée à la fenêtre, à l’écran.')
      poserAjustee(!ajustee)
      return
    }
    annoncer(refus(geste, sel ? `: « ${sel.nom} » n’est pas modifié` : undefined))
  }
  // Ce que la page dit quand elle ne montre pas le document : en lecture, ce qui l'empeche (motif du serveur), ou la demonstration.
  const pourquoi = !sel ? 'Aucun document à montrer.'
    : !deLaBase(vue, sel) ? 'Aperçu indisponible : aucun fichier n’est ouvert en démonstration.'
      : fiche === null ? 'Lecture de la pièce dans la base du greffe…'
        : fiche.mode !== 'base' ? (fiche.message ?? 'La pièce n’a pas pu être lue dans la base du greffe.')
          : document?.motif ?? 'La fiche de la pièce ne porte pas de fichier.'

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Document">
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={synthese(d, vue, lignes)}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }} />
        {vue && <Provenance vue={vue} />}
        <div className="rig-eg-visionneuse">
          <div className="rig-eg-visionneuse__liste">
            <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length} filtre={cherche !== ''} ouverte={sel?.i ?? null}
                         ouvrir={(l) => { poserOuverte(l.i); poserAngle(0); annoncer(null) }} />
          </div>
          <section className="rig-eg-visionneuse__vue" aria-label={sel ? `Document — ${sel.nom}` : 'Document'}>
            <div className="rig-lm-outils" role="toolbar" aria-label="Outils de la visionneuse">
              {gestesDe(p).map((g, k) => (
                <button key={g} type="button" className={`rig-lm-outil${k === 0 ? ' rig-lm-outil--fort' : ''}`}
                        disabled={!sel} onClick={() => jouer(g)}>{g}</button>
              ))}
            </div>
            <Annonce texte={annonce} />
            {sel && n > 1 && !pdf && (
              <div className="rig-lm-outils rig-eg-pages" role="toolbar" aria-label="Pages du document">
                <button type="button" className="rig-lm-outil" onClick={() => poserPage(0)}>Première page</button>
                <button type="button" className="rig-lm-outil" onClick={() => poserPage(Math.max(courante - 1, 0))}>Page précédente</button>
                <span className="rig-eg-pages__numero">Page {courante + 1} / {n}</span>
                <button type="button" className="rig-lm-outil" onClick={() => poserPage(Math.min(courante + 1, n - 1))}>Page suivante</button>
                <button type="button" className="rig-lm-outil" onClick={() => poserPage(n - 1)}>{`Dernière page (p.${n})`}</button>
              </div>
            )}
            <div className={`rig-eg-page${sel && n > 0 ? ' rig-eg-page--document' : ''}`} style={{ transform: `rotate(${angle}deg)` }} data-angle={angle}>
              {sel && n > 0 ? (
                pdf
                  ? <iframe key={urls[0]} className="rig-eg-page__pdf" src={`${urls[0]}#view=FitH`} title={sel.nom}></iframe>
                  : <img className={`rig-eg-page__image${ajustee ? '' : ' rig-eg-page__image--reelle'}`} src={urls[courante]}
                         alt={`Page ${courante + 1} sur ${n}`} />
              ) : sel ? (
                <>
                  <b className="rig-eg-page__titre">{sel.nom}</b>
                  <span className="rig-eg-page__detail">{sel.precisions}</span>
                  <span className="rig-eg-page__vide">{pourquoi}</span>
                </>
              ) : <span className="rig-eg-page__vide">{pourquoi}</span>}
            </div>
            {fiche && fiche.mode !== 'base' && fiche.message && <p className="rig-eg-note" role="note">{fiche.message}</p>}
            <Sections sections={p.sections} saisies={{}} changer={() => {}} lecture fiche={fiche?.fiche ?? null} />
          </section>
        </div>
      </ListeModerne>
    </div>
  )
}

// Contenu de la FENETRE DETACHEE du document : le meme apercu que la 3e zone
// de l'ecran VDossier, seul dans sa fenetre, avec sur le cote la LISTE DES
// PIECES du dossier (demande du 03/12/2026) : un clic y ouvre une autre piece
// dans CETTE fenetre, sans revenir a la fenetre principale.
//
// La liste est rangee en INTERCALAIRES (demande du 03/12/2026 ; dessin : /draft du
// meme jour, conv-2328, proposition 3 « Onglets vifs » des affinages) : un onglet
// de classeur par domaine (« Dossier RCS 21 | Judiciaire 23 »), les pieces hors
// rubrique, puis une rubrique par intercalaire -- onglet en couleur pleine (celle
// de sa carte dans le classeur), nombre de pieces en pastille, date de la plus
// recente a droite, filet de sa couleur. PLUSIEURS rubriques s'ouvrent a la fois,
// avec « Tout ouvrir · Tout fermer ». Le classeur de la vue du dossier a les memes
// intercalaires (ClasseurArbre.tsx) : classes .rig-int* communes de rig-accueil.css.
//
// Porte en React (lot 6 de la migration, 19/11/2026) depuis
// Components/DocumentDetacheVue.razor : meme balisage, memes classes CSS.
// RacineDocumentDetache (Pont/Racines.cs) suit l'emplacement de SA fenetre et
// passe ici la piece et la liste calculees par Pont/DocumentDetacheVue.cs
// (piece null quand aucune n'est ouverte, liste vide pour un document recu du
// serveur, qui n'a pas de dossier : la fenetre montre alors le document seul).

import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties } from 'react'
import { AvisGreffe, type AvisGreffeVue } from './AvisGreffe'
import { Emoji, EmojiPiece, emojiDeRubrique } from './EmojiPiece'
import { ThemeRig, type ApparenceRig } from './ThemeRig'
import { Intitule } from './Vignette'

/** Une valeur du formulaire portee au document (ValeurDocumentVue). */
export interface ValeurDocumentVue {
  libelle: string
  valeur: string
}

/** Une feuille de l'apercu (FeuilleDocumentVue). */
export interface FeuilleDocumentVue {
  numero: number
  texte: string
}

/** La piece affichee (PieceDetacheeVue). */
export interface PieceDetacheeVue {
  extension: string
  pages: number
  date: string
  libelle: string
  aPdf: boolean
  fichier: string
  valeurs: ValeurDocumentVue[]
  feuilles: FeuilleDocumentVue[]
  /** Une piece du greffe dont le fichier ne s'affiche pas : ce qui se dit a sa place (le bouton, lui, reste dans la page). */
  document?: AvisGreffeVue | null
}

/** Une piece de la liste laterale (PieceSommaireVue) : sa cle est ce que « choisir » renvoie. */
export interface PieceSommaireVue {
  cle: number
  libelle: string
  icone: string
  date: string
  pages: number
}

/** Un groupe de la liste laterale (GroupeSommaireVue) : une rubrique, ou les pieces hors rubrique (titre vide). */
export interface GroupeSommaireVue {
  domaine: string
  titre: string
  pieces: PieceSommaireVue[]
  /** La couleur de son intercalaire, celle de sa carte dans le classeur (1 a 8) ; 0 hors rubrique. */
  teinte: number
}

export interface ProprietesDocumentDetacheVue extends Partial<ApparenceRig> {
  piece: PieceDetacheeVue | null
  /** Les pieces du dossier entre lesquelles la fenetre navigue ; vide = pas de liste. */
  sommaire?: GroupeSommaireVue[]
  /** La cle de la piece affichee dans la liste, null quand elle n'y est pas. */
  courante?: number | null
  /** Ouvre dans cette fenetre la piece de cette cle (rappel du C#). */
  choisir?: (cle: number) => void
}

/** Le texte compare par le filtre : sans casse ni accents (« piece » trouve « Pièce »). */
export const sansAccents = (texte: string) => texte.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase()

/** Les groupes reduits aux pieces dont le nom contient le filtre ; un groupe vide disparait. */
export function filtrerSommaire(sommaire: GroupeSommaireVue[], filtre: string): GroupeSommaireVue[] {
  const cherche = sansAccents(filtre.trim())
  if (!cherche) return sommaire
  return sommaire
    .map((g) => ({ ...g, pieces: g.pieces.filter((p) => sansAccents(p.libelle).includes(cherche)) }))
    .filter((g) => g.pieces.length > 0)
}

const nombreDePieces = (n: number) => n + (n > 1 ? ' pièces' : ' pièce')

/** Les domaines (onglets) dans l'ordre de la liste. */
export const domainesDuSommaire = (sommaire: GroupeSommaireVue[]) => [...new Set(sommaire.map((g) => g.domaine))]

/** « 14/02/2022 » -> « 2022-02-14 », pour comparer. */
const cleDate = (d: string) => d.slice(6) + '-' + d.slice(3, 5) + '-' + d.slice(0, 2)

/** La date de la piece la plus recente du groupe (jj/mm/aaaa), vide quand aucune n'est datee. */
export function derniereDate(pieces: PieceSommaireVue[]): string {
  return pieces.reduce((d, p) => p.date.length === 10 && (d === '' || cleDate(p.date) > cleDate(d)) ? p.date : d, '')
}

/** Le groupe qui range la piece de cette cle, ou undefined. */
const groupeDe = (sommaire: GroupeSommaireVue[], cle: number | null) =>
  cle === null ? undefined : sommaire.find((g) => g.pieces.some((p) => p.cle === cle))

/** L'identite d'une rubrique dans la liste (deux domaines peuvent avoir une rubrique du meme nom). */
const idRubrique = (g: GroupeSommaireVue) => g.domaine + '|' + g.titre

/** Largeur / hauteur d'une page A4 en portrait. */
const RAPPORT_A4 = 210 / 297

/**
 * L'ajustement d'ouverture qui montre la page ENTIERE dans une zone de cette taille
 * (demande du 03/12/2026) : a la hauteur (FitV) quand la zone est plus large qu'une
 * page A4, a la largeur (FitH) sinon. La visionneuse PDF de WebView2 ignore
 * #view=Fit (page entiere) et ouvre alors a 100 %, bas de page coupe ; FitV seul
 * coupe le bord droit dans une fenetre etroite (constate au bureau cache le 03/12/2026).
 */
export const ajustementPdf = (largeur: number, hauteur: number) =>
  hauteur > 0 && largeur / hauteur > RAPPORT_A4 ? 'FitV' : 'FitH'

/**
 * Le vrai PDF (wwwroot/documents) dans la visionneuse de WebView2. La zone est
 * mesuree AVANT de charger le document : l'ajustement se lit a l'ouverture, et le
 * changer ensuite rechargerait le PDF. Une piece = un cadre (cle = fichier).
 */
export function CadrePdf({ fichier, titre }: { fichier: string; titre: string }) {
  const zone = useRef<HTMLDivElement>(null)
  const [ajustement, setAjustement] = useState<string | null>(null)
  useLayoutEffect(() => {
    const { width, height } = zone.current!.getBoundingClientRect()
    setAjustement(ajustementPdf(width, height))
  }, [])
  return (
    <div ref={zone} className="rig-apercu__pages rig-apercu__pages--pdf">
      {ajustement && <iframe className="rig-apercu__pdf" src={fichier + '#view=' + ajustement} title={titre}></iframe>}
    </div>
  )
}

/**
 * La liste laterale en INTERCALAIRES : un onglet par domaine, les pieces hors rubrique,
 * un intercalaire par rubrique. L'onglet suit la piece affichee ; un autre choisi a la
 * main vaut tant qu'elle ne change pas, comme dans le classeur. Les rubriques ouvertes
 * le restent : un clic ouvre ou ferme la sienne sans toucher aux autres, et celle de
 * chaque nouvelle piece affichee s'ouvre. Pendant une recherche, chaque rubrique qui
 * garde une piece s'ouvre, et l'onglet passe a un domaine qui en garde quand le sien
 * n'en a plus.
 */
function ListePieces({ sommaire, courante, choisir, replier }: {
  sommaire: GroupeSommaireVue[]
  courante: number | null
  choisir: (cle: number) => void
  replier: () => void
}) {
  const deLaPiece = groupeDe(sommaire, courante)
  const [filtre, setFiltre] = useState('')
  const [onglet, setOnglet] = useState<{ domaine: string, courante: number | null } | null>(null)
  const [ouvertes, setOuvertes] = useState<ReadonlySet<string>>(() => new Set(deLaPiece ? [idRubrique(deLaPiece)] : []))
  // Une nouvelle piece affichee ouvre sa rubrique, pendant le rendu meme (pas d'image
  // intermediaire ou elle serait encore fermee).
  const [suivie, setSuivie] = useState(courante)
  if (suivie !== courante) {
    setSuivie(courante)
    if (deLaPiece) setOuvertes((o) => new Set(o).add(idRubrique(deLaPiece)))
  }
  const active = useRef<HTMLButtonElement>(null)
  // La piece ouverte reste en vue dans la liste (44 pieces ne tiennent pas en hauteur).
  useEffect(() => { active.current?.scrollIntoView?.({ block: 'nearest' }) }, [courante])

  const total = sommaire.reduce((n, g) => n + g.pieces.length, 0)
  const recherche = filtre.trim().length > 0
  const groupes = filtrerSommaire(sommaire, filtre)
  const domaines = domainesDuSommaire(sommaire)
  const voulu = (onglet !== null && onglet.courante === courante ? onglet.domaine : undefined)
                ?? deLaPiece?.domaine ?? domaines[0] ?? ''
  const affiche = recherche && !groupes.some((g) => g.domaine === voulu) ? groupes[0]?.domaine ?? voulu : voulu
  const duDomaine = groupes.filter((g) => g.domaine === affiche)
  const rubriques = duDomaine.filter((g) => g.titre !== '').map(idRubrique)
  const estOuverte = (id: string) => recherche || ouvertes.has(id)
  const nbOuvertes = rubriques.filter(estOuverte).length
  const changer = (ids: string[], ouvrir: boolean) => setOuvertes((o) => {
    const suite = new Set(o)
    for (const id of ids) { if (ouvrir) suite.add(id); else suite.delete(id) }
    return suite
  })

  const ligne = (p: PieceSommaireVue) => {
    const affichee = p.cle === courante
    return (
      <button key={p.cle} type="button" ref={affichee ? active : undefined}
              className={'rig-arbre__ligne rig-detache__piece' + (affichee ? ' rig-arbre__ligne--actif' : '')}
              aria-current={affichee ? 'true' : undefined} title={p.libelle}
              onClick={() => { if (!affichee) choisir(p.cle) }}>
        <EmojiPiece nature={p.icone} />
        <span className="rig-arbre__texte">{p.libelle}</span>
        {p.pages > 0 && <span className="rig-classeur__pages">{p.pages} p.</span>}
        {p.date && <span className="rig-classeur__date">{p.date}</span>}
      </button>
    )
  }
  return (
    <aside className="rig-detache__pieces rig-panneau" aria-label="Pièces du dossier">
      <div className="rig-detache__pieces-entete">
        <Intitule balise="span" className="rig-kicker">Pièces du dossier &middot; {total}</Intitule>
        <button type="button" className="rig-detache__bascule" title="Masquer la liste des pieces"
                aria-label="Masquer la liste des pieces" onClick={replier}>&lsaquo;</button>
      </div>
      <div className="rig-arbre__recherche">
        <input type="search" className="rig-arbre__filtre" placeholder="Filtrer les pièces..."
               aria-label="Filtrer les pièces" value={filtre} onChange={(e) => setFiltre(e.target.value)} />
        {filtre && (
          <button type="button" className="rig-arbre__filtre-effacer" title="Effacer le filtre"
                  aria-label="Effacer le filtre" onClick={() => setFiltre('')}>&times;</button>
        )}
      </div>
      {domaines.length > 1 && (
        <div className="rig-int-domaines" role="tablist" aria-label="Classeurs du dossier">
          {domaines.map((d) => (
            <button key={d} type="button" role="tab" aria-selected={d === affiche}
                    className={'rig-int-domaine' + (d === affiche ? ' rig-int-domaine--on' : '')}
                    onClick={() => setOnglet({ domaine: d, courante })}>
              {d} <b>{groupes.filter((g) => g.domaine === d).reduce((n, g) => n + g.pieces.length, 0)}</b>
            </button>
          ))}
        </div>
      )}
      {rubriques.length > 0 && (
        <div className="rig-int-barre">
          <span>{rubriques.length} {rubriques.length > 1 ? 'rubriques' : 'rubrique'} &middot; {nbOuvertes} {nbOuvertes > 1 ? 'ouvertes' : 'ouverte'}</span>
          <span>
            <button type="button" disabled={recherche || nbOuvertes === rubriques.length}
                    onClick={() => changer(rubriques, true)}>Tout ouvrir</button>
            {' · '}
            <button type="button" disabled={recherche || nbOuvertes === 0}
                    onClick={() => changer(rubriques, false)}>Tout fermer</button>
          </span>
        </div>
      )}
      <nav className="rig-detache__liste rig-classeur">
        {duDomaine.map((g) => {
          // L'intercalaire : onglet en couleur pleine (emoji, nom, nombre de pieces en
          // pastille), date a droite sur le filet de sa couleur ; dessous, ses pieces.
          const pastille = <span className="rig-int__n" title={nombreDePieces(g.pieces.length)}>{g.pieces.length}</span>
          if (g.titre === '') {
            return (
              <section key={idRubrique(g)} className="rig-int rig-int--hors" aria-label={g.domaine + ' hors rubrique'}>
                <div className="rig-int__tete">
                  <span className="rig-int__onglet">
                    <Emoji emoji={emojiDeRubrique('')} /><span className="rig-arbre__texte">{g.domaine}</span>{pastille}
                  </span>
                  <span className="rig-int__date">hors rubrique</span>
                </div>
                <div className="rig-int__corps">{g.pieces.map(ligne)}</div>
              </section>
            )
          }
          const id = idRubrique(g)
          const ouvert = estOuverte(id)
          const date = derniereDate(g.pieces)
          return (
            <section key={id} className="rig-int"
                     style={{ '--g': `var(--rig-groupe-${g.teinte})` } as CSSProperties} aria-label={g.titre}>
              <button type="button" aria-expanded={ouvert} className="rig-int__tete"
                      onClick={() => changer([id], !ouvert)}>
                <span className="rig-int__onglet">
                  <Emoji emoji={emojiDeRubrique(g.titre)} /><span className="rig-arbre__texte">{g.titre}</span>{pastille}
                  <span className={'rig-arbre__chevron' + (ouvert ? ' rig-arbre__chevron--ouvert' : '')} aria-hidden="true">&#9656;</span>
                </span>
                {date && <span className="rig-int__date">{date}</span>}
              </button>
              {ouvert && <div className="rig-int__corps">{g.pieces.map(ligne)}</div>}
            </section>
          )
        })}
        {duDomaine.length === 0 && <div className="rig-classeur__vide">Aucune pièce ne correspond.</div>}
      </nav>
    </aside>
  )
}

export function DocumentDetacheVue({ piece, sommaire = [], courante = null, choisir, theme = 'clair', fondUni, panneaux, icones, tailleTextes }: ProprietesDocumentDetacheVue) {
  // La liste laterale se replie pour rendre toute la largeur au document.
  const [listeVisible, setListeVisible] = useState(true)

  const apercu = piece === null ? (
    <div className="rig-guide__entete rig-panneau">
      <div>
        <Intitule className="rig-kicker">Document</Intitule>
        <Intitule balise="h3" className="rig-guide__titre">Aucune pièce ouverte</Intitule>
        <div className="rig-guide__source">Cliquez une pièce dans l'arbre de la fenêtre principale.</div>
      </div>
    </div>
  ) : (
    <div className="rig-apercu rig-apercu--detache">
      <div className="rig-apercu__entete rig-panneau">
        <div>
          <Intitule sujet="Document" className="rig-kicker">{piece.extension}{piece.pages > 0 && <> &middot; {piece.pages} page(s)</>}{piece.date && <> &middot; {piece.date}</>}</Intitule>
          <div className="rig-apercu__titre">{piece.libelle}</div>
        </div>
      </div>
      {piece.aPdf ? (
        <CadrePdf key={piece.fichier} fichier={piece.fichier} titre={piece.libelle} />
      ) : (
        <div className="rig-apercu__pages" data-rig-theme="sombre">
          {piece.document && <AvisGreffe avis={piece.document} />}
          {piece.feuilles.map((feuille) => (
            <div key={feuille.numero} className="rig-apercu__feuille">
              {feuille.numero === 1 && (
                /* Valeurs du formulaire, relues a chaque frappe (EcrireEnDirect). */
                <dl className="rig-apercu__saisie">
                  {piece.valeurs.map((v, i) => [
                    <dt key={'t' + i}>{v.libelle}</dt>, <dd key={'d' + i}>{v.valeur}</dd>,
                  ])}
                </dl>
              )}
              <div className="rig-apercu__feuille-texte">{feuille.texte}</div>
              <div className="rig-apercu__folio">{feuille.numero} / {piece.feuilles.length}</div>
            </div>
          ))}
        </div>
      )}
    </div>
  )

  return (
    <div className="rig-document-detache rig-fenetre-peinte">
      <ThemeRig theme={theme} fondUni={fondUni} panneaux={panneaux} icones={icones} tailleTextes={tailleTextes} />
      {sommaire.length === 0 || !choisir ? apercu : (
        <div className="rig-detache">
          {listeVisible ? (
            <ListePieces sommaire={sommaire} courante={courante} choisir={choisir}
                         replier={() => setListeVisible(false)} />
          ) : (
            <button type="button" className="rig-detache__bascule rig-detache__deplier rig-panneau"
                    title="Afficher la liste des pieces" aria-label="Afficher la liste des pieces"
                    onClick={() => setListeVisible(true)}>&rsaquo;</button>
          )}
          <div className="rig-detache__document">{apercu}</div>
        </div>
      )}
    </div>
  )
}

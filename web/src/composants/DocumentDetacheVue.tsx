// Contenu de la FENETRE DETACHEE du document : le meme apercu que la 3e zone
// de l'ecran VDossier, seul dans sa fenetre, avec sur le cote la LISTE DES
// PIECES du dossier (demande du 03/12/2026) : un clic y ouvre une autre piece
// dans CETTE fenetre, sans revenir a la fenetre principale.
//
// Porte en React (lot 6 de la migration, 19/11/2026) depuis
// Components/DocumentDetacheVue.razor : meme balisage, memes classes CSS.
// RacineDocumentDetache (Pont/Racines.cs) suit l'emplacement de SA fenetre et
// passe ici la piece et la liste calculees par Pont/DocumentDetacheVue.cs
// (piece null quand aucune n'est ouverte, liste vide pour un document recu du
// serveur, qui n'a pas de dossier : la fenetre montre alors le document seul).

import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { Emoji, EmojiPiece, emojiDeRubrique } from './EmojiPiece'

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
}

export interface ProprietesDocumentDetacheVue {
  piece: PieceDetacheeVue | null
  /** Les pieces du dossier entre lesquelles la fenetre navigue ; vide = pas de liste. */
  sommaire?: GroupeSommaireVue[]
  /** La cle de la piece affichee dans la liste, null quand elle n'y est pas. */
  courante?: number | null
  /** Ouvre dans cette fenetre la piece de cette cle (rappel du C#). */
  choisir?: (cle: number) => void
}

const FOND = { background: 'var(--rig-fond)', color: 'var(--rig-texte)', height: '100vh', overflow: 'auto' }

/** L'objectif suivant, borne a 4,0 et arrondi au centieme (Math.Round(x, 2) du .razor). */
export const zoomPlus = (zoom: number) => Math.min(4.0, Math.round((zoom + 0.25) * 100) / 100)

/** L'objectif precedent, borne a 0,5. */
export const zoomMoins = (zoom: number) => Math.max(0.5, Math.round((zoom - 0.25) * 100) / 100)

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

const nombreDePieces = (n: number) => n + (n > 1 ? ' pieces' : ' piece')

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
function CadrePdf({ fichier, titre }: { fichier: string; titre: string }) {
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

/** La liste laterale : les pieces du dossier, par domaine puis par rubrique, filtrables. */
function ListePieces({ sommaire, courante, choisir, replier }: {
  sommaire: GroupeSommaireVue[]
  courante: number | null
  choisir: (cle: number) => void
  replier: () => void
}) {
  const [filtre, setFiltre] = useState('')
  const active = useRef<HTMLButtonElement>(null)
  // La piece ouverte reste en vue dans la liste (44 pieces ne tiennent pas en hauteur).
  useEffect(() => { active.current?.scrollIntoView?.({ block: 'nearest' }) }, [courante])

  const total = sommaire.reduce((n, g) => n + g.pieces.length, 0)
  const groupes = filtrerSommaire(sommaire, filtre)
  return (
    <aside className="rig-detache__pieces" aria-label="Pieces du dossier">
      <div className="rig-detache__pieces-entete">
        <span className="rig-kicker">Pieces du dossier &middot; {total}</span>
        <button type="button" className="rig-detache__bascule" title="Masquer la liste des pieces"
                aria-label="Masquer la liste des pieces" onClick={replier}>&lsaquo;</button>
      </div>
      <div className="rig-arbre__recherche">
        <input type="search" className="rig-arbre__filtre" placeholder="Filtrer les pieces..."
               aria-label="Filtrer les pieces" value={filtre} onChange={(e) => setFiltre(e.target.value)} />
        {filtre && (
          <button type="button" className="rig-arbre__filtre-effacer" title="Effacer le filtre"
                  aria-label="Effacer le filtre" onClick={() => setFiltre('')}>&times;</button>
        )}
      </div>
      <nav className="rig-detache__liste">
        {groupes.map((g, i) => (
          <section key={g.domaine + '|' + g.titre} className="rig-detache__groupe">
            {(i === 0 || groupes[i - 1]!.domaine !== g.domaine) && (
              <div className="rig-kicker rig-detache__domaine">{g.domaine}</div>
            )}
            <div className="rig-classeur__hors-titre">
              <Emoji emoji={emojiDeRubrique(g.titre)} />
              {g.titre || 'Hors rubrique'} <span>{nombreDePieces(g.pieces.length)}</span>
            </div>
            {g.pieces.map((p) => {
              const ouverte = p.cle === courante
              return (
                <button key={p.cle} type="button" ref={ouverte ? active : undefined}
                        className={'rig-arbre__ligne rig-detache__piece' + (ouverte ? ' rig-arbre__ligne--actif' : '')}
                        aria-current={ouverte ? 'true' : undefined} title={p.libelle}
                        onClick={() => { if (!ouverte) choisir(p.cle) }}>
                  <EmojiPiece nature={p.icone} />
                  <span className="rig-arbre__texte">{p.libelle}</span>
                  {p.pages > 0 && <span className="rig-classeur__pages">{p.pages} p.</span>}
                  {p.date && <span className="rig-classeur__date">{p.date}</span>}
                </button>
              )
            })}
          </section>
        ))}
        {groupes.length === 0 && <div className="rig-classeur__vide">Aucune piece ne correspond.</div>}
      </nav>
    </aside>
  )
}

export function DocumentDetacheVue({ piece, sommaire = [], courante = null, choisir }: ProprietesDocumentDetacheVue) {
  // Objectif (zoom) PROPRE a cette fenetre : il vit dans CE composant, il n'est
  // PAS dans DocumentPartage, donc chaque fenetre detachee grossit le document
  // independamment de la principale (0,5 a 4,0).
  const [zoom, setZoom] = useState(1.0)
  // La liste laterale se replie pour rendre toute la largeur au document.
  const [listeVisible, setListeVisible] = useState(true)

  const apercu = piece === null ? (
    <div className="rig-guide__entete">
      <div>
        <div className="rig-kicker">Document</div>
        <h3 className="rig-guide__titre">Aucune piece ouverte</h3>
        <div className="rig-guide__source">Cliquez une piece dans l'arbre de la fenetre principale.</div>
      </div>
    </div>
  ) : (
    <div className="rig-apercu rig-apercu--detache">
      <div className="rig-apercu__entete">
        <div>
          <div className="rig-kicker">{piece.extension} &middot; {piece.pages} page(s) &middot; {piece.date}</div>
          <div className="rig-apercu__titre">{piece.libelle}</div>
        </div>
        {/* Les boutons « - » et « + » ont un nom (title, aria-label) : le .razor
            n'en avait pas, et tests/AriaCheck refuse un bouton-icone muet. */}
        <div className="rig-apercu__actions rig-zoom">
          <button className="rig-bouton" title="Reduire le document" aria-label="Reduire le document"
                  onClick={() => setZoom(zoomMoins)}>&minus;</button>
          <span className="rig-zoom__taux">{Math.round(zoom * 100)} %</span>
          <button className="rig-bouton" title="Agrandir le document" aria-label="Agrandir le document"
                  onClick={() => setZoom(zoomPlus)}>+</button>
          <button className="rig-bouton rig-bouton--plat" onClick={() => setZoom(1.0)}>100 %</button>
        </div>
      </div>
      {piece.aPdf ? (
        <CadrePdf key={piece.fichier} fichier={piece.fichier} titre={piece.libelle} />
      ) : (
        <div className="rig-apercu__pages" style={{ zoom }}>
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
    <div data-rig-theme="sombre" style={FOND}>
      {sommaire.length === 0 || !choisir ? apercu : (
        <div className="rig-detache">
          {listeVisible ? (
            <ListePieces sommaire={sommaire} courante={courante} choisir={choisir}
                         replier={() => setListeVisible(false)} />
          ) : (
            <button type="button" className="rig-detache__bascule rig-detache__deplier"
                    title="Afficher la liste des pieces" aria-label="Afficher la liste des pieces"
                    onClick={() => setListeVisible(true)}>&rsaquo;</button>
          )}
          <div className="rig-detache__document">{apercu}</div>
        </div>
      )}
    </div>
  )
}

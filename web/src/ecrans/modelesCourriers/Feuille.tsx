// LA FEUILLE DU COURRIER, telle qu'elle sort de l'imprimante : la page A4 du modele G38DCARELANCE1 (courrier.ts : Page, Fenetre, References,
// Corps, Police), dessinee en points. L'ecran « Modèles de courriers » la montre (editable), la mesure (une par dossier de l'essai) et
// l'imprime : les trois passent par CE composant et ces regles, si bien que l'ecran et le papier ont la meme mise en page, ligne pour
// ligne. Les aides de l'ecran (passage commun encadre, paragraphe modifie, champs reperes) ne prennent aucune place : elles sont dessinees
// hors du flux (contour, pseudo-element, position absolue), ne s'impriment pas (classe rig-mc-ecran-seul, @media print) et ne se montrent
// qu'avec « Afficher les repères » (classe rig-mc-repere de l'ecran) : au repos, l'ecran est le papier. Seule la fin de page d'une lettre
// qui deborde se montre toujours (elle ne s'imprime pas : l'impression est alors refusee).

import { Fragment, type ReactNode } from 'react'
import {
  Corps, Fenetre, Page, Police, References, passage, textePastille, titrePastille, type Dossier, type Paragraphe,
} from './courrier'

const pt = (v: number) => `${v}pt`

/** Les classes d'un paragraphe : celles qui decident de sa mise en page, les memes a l'ecran et a l'impression. */
export function classesParagraphe(p: Paragraphe): string {
  return ['rig-mc-para', p.aDroite ? 'rig-mc-para--droite' : '', p.gras ? 'rig-mc-para--gras' : ''].filter(Boolean).join(' ')
}

/** Un paragraphe rendu par React (impression, mesure) : les memes noeuds que la zone editable remplie par poserJetons. */
function ParagrapheFixe({ p, dossier }: { p: Paragraphe; dossier: Dossier }) {
  return (
    <div className={classesParagraphe(p)}>
      {p.jetons.map((j, i) => ('champ' in j
        ? <span key={i} className={dossier.valeurs[j.champ] ? 'rig-mc-pastille' : 'rig-mc-pastille rig-mc-pastille--vide'} data-champ={j.champ}
                title={titrePastille(j.champ, dossier)}>{textePastille(j.champ, dossier)}</span>
        : <Fragment key={i}>{j.texte}</Fragment>))}
    </div>
  )
}

export interface ProprietesFeuille {
  paras: readonly Paragraphe[]
  dossier: Dossier
  /** La zone d'un paragraphe a l'ecran (editable) ; absent : le texte fixe (impression, mesure). */
  paragraphe?: (p: Paragraphe) => ReactNode
  /** Les aides de l'ecran (passage commun, fin de page). */
  ecran?: boolean
  /** Les points de la lettre qui passent sous la marge du bas (mesures) : a l'ecran, un trait marque la fin de la page. */
  debord?: number
  /** Le numero du dossier de cette feuille, pour la mesure de son corps. */
  mesure?: string
  /** Les passages communs modifies depuis la derniere version (a l'ecran, leur cadre devient plein). */
  touches?: readonly string[]
}

export function Feuille({ paras, dossier, paragraphe, ecran = false, debord = 0, mesure, touches = [] }: ProprietesFeuille) {
  const rendre = paragraphe ?? ((p: Paragraphe) => <ParagrapheFixe key={p.id} p={p} dossier={dossier} />)
  const v = dossier.valeurs
  const destinataire = paras.filter((p) => p.zone === 'destinataire')
  const groupes: { partage?: string; paras: Paragraphe[] }[] = []
  for (const p of paras.filter((x) => x.zone !== 'destinataire')) {
    const g = groupes[groupes.length - 1]
    if (g && p.partage && g.partage === p.partage) g.paras.push(p)
    else groupes.push(p.partage ? { partage: p.partage, paras: [p] } : { paras: [p] })
  }

  return (
    <div className={`rig-mc-feuille${ecran ? ' rig-mc-feuille--ecran' : ''}`} style={{ width: pt(Page.largeur), height: pt(Page.hauteur) }}>
      <div className="rig-mc-bloc rig-mc-entete" style={{ left: pt(Page.gauche - 5.4), top: pt(28.35), width: pt(Corps.largeur) }}>
        <div className="rig-mc-entete__juridictions">
          <div><b>TRIBUNAL JUDICIAIRE</b><br />Parquet du Procureur de la République</div>
          <div><b>TRIBUNAL DE COMMERCE</b><br />Cabinet du Président</div>
        </div>
        <p className="rig-mc-entete__titre"><b>DÉPÔT DES COMPTES ANNUELS</b><br />RELANCE avant injonction sous astreinte</p>
      </div>

      <div className="rig-mc-bloc rig-mc-references"
           style={{ left: pt(References.x), top: pt(References.y), width: pt(References.largeur), height: pt(References.hauteur) }}>
        <p>Références : dossier {v.NUMERO_GESTION} / {v.SIREN}</p>
        <p>{v.DENOMINATION}</p>
        <p>Interlocuteur : greffe de {v.VILLE_GREFFE}</p>
      </div>

      <div className="rig-mc-bloc rig-mc-fenetre"
           style={{ left: pt(Fenetre.x), top: pt(Fenetre.y), width: pt(Fenetre.largeur), height: pt(Fenetre.hauteur) }}>
        <p className="rig-mc-expediteur">Expéditeur : Greffe du Tribunal de Commerce de {v.VILLE_GREFFE}</p>
        {destinataire.map(rendre)}
      </div>

      <div className="rig-mc-bloc rig-mc-corps" data-mesure={mesure} style={{ left: pt(Corps.x), top: pt(Corps.y), width: pt(Corps.largeur) }}>
        {groupes.map((g) => {
          if (!g.partage) return g.paras.map(rendre)
          const pc = passage(g.partage)
          return (
            <div key={`${g.partage}#${g.paras[0]?.id}`}
                 className={`rig-mc-commun${ecran && touches.includes(g.partage) ? ' rig-mc-commun--modifie' : ''}`} role={ecran ? 'group' : undefined}
                 aria-label={ecran ? `Passage commun : ${pc?.libelle ?? g.partage}` : undefined}>
              {ecran && (
                <span className="rig-mc-ecran-seul rig-mc-commun__marque" title={`Passage commun « ${pc?.libelle} » : utilisé par ${pc?.modeles} modèles`}>
                  ⇄ {pc?.modeles}
                </span>
              )}
              {g.paras.map(rendre)}
            </div>
          )
        })}
      </div>

      <div className="rig-mc-bloc rig-mc-pied" style={{ left: pt(Corps.x), top: pt(Corps.fin + 14), width: pt(Corps.largeur) }}>
        {v.ADRESSE_GREFFE}
      </div>

      {ecran && debord > 0 && (
        <div className="rig-mc-ecran-seul rig-mc-fin-page" style={{ top: pt(Corps.fin) }} role="note">
          Fin de la page : {Math.ceil(debord)} pt de texte n’y tiennent pas
        </div>
      )}
    </div>
  )
}

// Les regles de la feuille : en points et en police du modele, sans rien heriter de l'ecran (la feuille imprimee n'est pas dans l'ecran,
// voir EcranModelesCourriers : impression). Le papier est blanc et l'encre noire quel que soit le theme : c'est la couleur du papier, pas
// celle de l'application.
export const FeuilleCss = `
.rig-mc-feuille { --rig-mc-papier: #fff; --rig-mc-encre: #000; position: relative; box-sizing: border-box; overflow: hidden;
  background: var(--rig-mc-papier); color: var(--rig-mc-encre); font-family: ${Police.famille}; font-size: ${Police.taille}pt;
  line-height: ${Police.interligne}; font-weight: normal; font-style: normal; letter-spacing: normal; word-spacing: normal;
  text-transform: none; text-align: left; text-indent: 0; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
.rig-mc-feuille p { margin: 0; }
.rig-mc-feuille .rig-mc-bloc { position: absolute; box-sizing: border-box; }
.rig-mc-feuille .rig-mc-entete { font-size: 10pt; }
.rig-mc-feuille .rig-mc-entete__juridictions { display: flex; justify-content: space-between; gap: 12pt; }
.rig-mc-feuille .rig-mc-entete__titre { margin-top: 14pt; font-size: 12pt; }
.rig-mc-feuille .rig-mc-references { padding: 3.6pt 7.2pt; font-size: 8pt; line-height: 1.2; }
.rig-mc-feuille .rig-mc-fenetre { padding: 3.6pt 7.2pt; }
.rig-mc-feuille .rig-mc-expediteur { margin-bottom: 10pt; font-size: 8pt; }
.rig-mc-feuille .rig-mc-para { position: relative; min-height: ${Police.interligne}em; white-space: pre-wrap; overflow-wrap: break-word; outline: none; }
.rig-mc-feuille .rig-mc-corps .rig-mc-para { padding: 6pt 0; text-align: justify; }
.rig-mc-feuille .rig-mc-para--droite, .rig-mc-feuille .rig-mc-corps .rig-mc-para--droite { text-align: right; }
.rig-mc-feuille .rig-mc-para--gras { font-weight: bold; }
.rig-mc-feuille .rig-mc-pastille { font: inherit; color: inherit; }
.rig-mc-feuille .rig-mc-commun { position: relative; }
.rig-mc-feuille .rig-mc-pied { padding-top: 2pt; border-top: .75pt solid var(--rig-mc-encre); font-size: 8pt; text-align: center; }
@media screen {
  .rig-mc-feuille--ecran { outline: 1px solid var(--rig-bord); }
  .rig-mc-feuille--ecran .rig-mc-para:focus { caret-color: var(--rig-mc-encre); }
  .rig-mc-feuille--ecran .rig-mc-commun__marque { display: none; }
  .rig-mc-repere .rig-mc-feuille--ecran .rig-mc-para--modifie::before { content: ""; position: absolute; left: -10pt; top: 4pt; bottom: 4pt;
    width: 2.5pt; border-radius: 2pt; background: var(--rig-accent); }
  .rig-mc-repere .rig-mc-feuille--ecran .rig-mc-commun { outline: 1px dashed var(--rig-accent); outline-offset: 2pt; }
  .rig-mc-repere .rig-mc-feuille--ecran .rig-mc-commun--modifie { outline-style: solid; }
  .rig-mc-repere .rig-mc-feuille--ecran .rig-mc-commun__marque { display: block; position: absolute; right: calc(100% + 7pt); top: 6pt;
    white-space: nowrap; font: 600 7.5pt/1.2 var(--rig-font); color: var(--rig-accent); }
  .rig-mc-feuille--ecran .rig-mc-pastille:hover,
  .rig-mc-repere .rig-mc-feuille--ecran .rig-mc-pastille { background: color-mix(in srgb, var(--rig-accent) 22%, transparent); }
  .rig-mc-repere .rig-mc-feuille--ecran .rig-mc-pastille--vide { outline: 1.5px solid var(--rig-erreur); }
  .rig-mc-feuille--ecran .rig-mc-fin-page { position: absolute; left: 0; right: 0; border-top: 1.5px dashed var(--rig-erreur);
    padding: 2pt 8pt; font: 600 8pt var(--rig-font); color: var(--rig-erreur); text-align: right; }
}
@media print { .rig-mc-ecran-seul { display: none !important; } }
`

// LA PAGE « RECHERCHE » : la palette Ctrl K etalee dans un onglet, en LISEUSE.
//
// /draft « Page Recherche », tour 4, proposition 4 « Lecteur » (conv-2018, 19/11/2026) :
// la liste des resultats a gauche -- le texte des pieces d'abord, puis le travail le plus
// urgent, les ecrans, l'arbre, les annonces, hors du greffe -- et la PIECE en grand a
// droite, chaque passage trouve surligne, le passage courant en or, avec passage suivant
// et precedent (N et Maj N, ou F3 et Maj F3 depuis la saisie). Un vrai document (PDF) se
// lit PAGE par page : la liseuse montre la page du passage courant (« page 3 sur 13 »), en
// texte surligne ou, au choix, le PDF lui-meme ouvert a cette page. « Joindre a ce depot »
// pose une copie de la piece dans un depot de l'affaire (Pont/PlanTravailPalette.cs).
// Pas d'equivalent dans RIG v2 : PROC_RECHAFF (« Recherche d'affaires ») n'y cherchait que
// des affaires, jamais dans le texte des pieces.
//
// La recherche est celle de la palette (Metier/RecherchePalette.cs) : le plan de travail la
// calcule sur le texte de CETTE barre (Pont/PlanTravailPalette.cs, VuePageRecherche) et la
// passe dans la vue de l'ecran. Ce composant ne tient que l'affichage : la piece lue, le
// passage courant, la frappe en cours. Les ouvertures passent par les gestes de la palette.
//
// « Dans tous les greffes » (pilote plan-d1422f81, lot 3) : la section de la palette, ici aussi
// (accueil/RechercheNationale.tsx) ; la frappe de CETTE barre part quand elle se pose. Lot 5 : une ligne
// par societe, son detail a deplier dessous. Toutes les lignes : le total, et la suite en defilant. Le clic
// sur une ligne ou une sous-ligne ouvre son dossier, ou cherche son SIREN quand elle n'a pas de numero (clicFiche).

import { useEffect, useMemo, useRef, useState } from 'react'
import type { KeyboardEvent as ToucheReact, ReactNode } from 'react'
import { IconeMenu } from '../accueil/IconeMenu'
import { BarreListe } from '../composants/BarreListe'
import { annonceRepond, Avatar, ouvrirHorsGreffe, Picto, Surligne, Touche } from '../composants/Palette'
import {
  ChoixGreffes, clicFiche, compteNationale, correspondanceLisible, DeplierGroupe, detailFiche, DetailGroupe, EtatNationale,
  SuiteNationale, useRechercheNationale,
} from '../accueil/RechercheNationale'
import { useAnnoncesCherchees } from './annoncesBodacc'
import { Exemple } from './formes/commun'
import type { DepotPaletteVue, GestePlan, PaletteVue, PiecePaletteVue } from '../plan/types'
import { Intitule } from '../composants/Vignette'

export interface ProprietesEcranRecherche {
  /** Null tant que la vue n'est pas arrivee. */
  vue: PaletteVue | null
  plan: GestePlan
}

/**
 * Les morceaux de la PAGE n (a partir de 1) d'une piece : hors passage, ou le passage
 * numero k de la piece (0 = le premier). Les pages sont separees par \f dans le texte.
 */
export function morceauxDeLaPage(piece: PiecePaletteVue, n: number): Array<{ t: string, k: number | null }> {
  const pages = piece.texte.split('\f')
  let debut = 0
  for (let i = 0; i < n - 1 && i < pages.length; i++) debut += (pages[i] ?? '').length + 1
  const page = pages[n - 1] ?? ''
  const r: Array<{ t: string, k: number | null }> = []
  let i = 0
  piece.positions.forEach((p, k) => {
    const lg = piece.longueurs[k] ?? 0
    if (p < debut || p >= debut + page.length) return
    const local = p - debut
    if (local > i) r.push({ t: page.slice(i, local), k: null })
    r.push({ t: page.slice(local, local + lg), k })
    i = local + lg
  })
  if (i < page.length) r.push({ t: page.slice(i), k: null })
  return r
}

/** Ce qui distingue une piece d'une autre dans la liste : son chemin dans l'arbre. */
const cleDe = (p: PiecePaletteVue) => p.chemin.join('/')

export function EcranRecherche({ vue, plan }: ProprietesEcranRecherche) {
  // « Ouvrir en page » réutilise l'onglet. La vue fournit le texte, sauf si le
  // clavier a déjà pris de l'avance sur la réponse à une frappe précédente.
  const [frappes, poserFrappes] = useState<string[]>([])
  const recu = vue?.texte ?? ''
  const saisie = frappes.at(-1) ?? recu
  useEffect(() => {
    poserFrappes(enCours => {
      if (!enCours.length) return enCours
      const position = enCours.indexOf(recu)
      return position < 0 ? [] : enCours.slice(position + 1)
    })
  }, [recu])
  // La piece lue, retenue par son CHEMIN (pas son rang) : « Joindre a ce depot » ajoute sa
  // copie a la liste, qui se reordonne ; la liseuse doit rester sur la meme piece.
  const [lue, lire] = useState<string | null>(null)
  const [passage, poserPassage] = useState(0)
  const [toutLeTravail, voirToutLeTravail] = useState(false)
  const [enPdf, voirEnPdf] = useState(false)
  const [depotVoulu, vouloirDepot] = useState<string | null>(null)
  // Les societes de « Dans tous les greffes » depliees (cle : l'id de leur ligne).
  const [deplies, poserDeplies] = useState<ReadonlySet<string>>(new Set())
  const feuille = useRef<HTMLDivElement>(null)
  // La liste qui defile : le bas de « Dans tous les greffes » y demande la suite quand il approche.
  const liste = useRef<HTMLDivElement>(null)

  const texte = vue?.texte.trim() ?? ''
  const pieces = vue?.pieces ?? []
  const piece: PiecePaletteVue | undefined = pieces.find((p) => cleDe(p) === lue) ?? pieces[0]
  const cleLue = piece ? cleDe(piece) : ''
  // Les annonces BODACC de la base (l'exemple sans serveur, marque), filtrees comme dans la palette (plan « RIG v3 100 %
  // fonctionnel », lot 20 : avant, l'exemple de l'ecran BODACC meme branchee au serveur).
  // fix-ok: cause mesuree -- la page filtrait la constante AnnoncesBodacc (EcranBodacc.tsx:92, l'exemple) ; trois
  //   remplacements cibles : l'import, la source (useAnnoncesCherchees) et la ligne (cle unique, mention « exemple »).
  const cherchees = useAnnoncesCherchees(texte)
  const annonces = useMemo(() => cherchees.annonces.filter((a) => annonceRepond(a, texte)), [cherchees, texte])
  useRechercheNationale(saisie, plan)

  // Une autre recherche, ou une autre piece : on repart du premier passage.
  useEffect(() => { lire(null); poserPassage(0) }, [texte])
  useEffect(() => { poserPassage(0); voirEnPdf(false) }, [cleLue])
  // Le passage courant reste a l'ecran dans la feuille.
  useEffect(() => {
    feuille.current?.querySelector('[data-courant="oui"]')?.scrollIntoView?.({ block: 'center' })
  }, [passage, piece])

  if (!vue) return <div className="rig-rp"></div>

  const nb = piece?.positions.length ?? 0
  const page = piece?.pagesDesPassages[passage] ?? 1
  // « Ce depot » : celui choisi dans la liste, sinon celui selectionne dans l'affaire, sinon le premier.
  const depot: DepotPaletteVue | undefined = vue.depots.find((d) => d.chemin.join('/') === depotVoulu)
    ?? vue.depots.find((d) => d.choisi) ?? vue.depots[0]
  const dejaDedans = !!piece && !!depot && depot.pieces.includes(piece.libelle)
  const allerPassage = (sens: number) => { if (nb > 0) poserPassage((passage + sens + nb) % nb) }
  // La piece s'ouvre dans son affaire, son PDF a la page du passage lu (celle de son
  // premier passage pour une autre ligne de la liste).
  const ouvrirPiece = (p: PiecePaletteVue | undefined) => {
    if (p) plan('rechercheOuvrir', { chemin: p.chemin, page: p === piece ? page : (p.pagesDesPassages[0] ?? 1) })
  }
  const aller = (nature: string, cle: string) => plan('paletteAller', { nature, cle })
  // Une ligne des greffes sans dossier : sa barre cherche son SIREN, comme s'il etait tape.
  const chercher = (t: string) => { poserFrappes(enCours => [...enCours, t]); plan('rechercheTexte', t) }

  function surTouche(e: ToucheReact<HTMLDivElement>) {
    const dansSaisie = (e.target as HTMLElement).tagName === 'INPUT'
    if (e.key === 'F3' || (!dansSaisie && e.key.toLowerCase() === 'n' && !e.ctrlKey && !e.altKey)) {
      e.preventDefault(); allerPassage(e.shiftKey ? -1 : 1)
    } else if (!dansSaisie && e.key === 'Enter') {
      e.preventDefault(); ouvrirPiece(piece)
    }
  }

  const horsDelai = vue.filtres.find((f) => f.code === 'horsDelai')?.nombre ?? 0
  const nationale = vue.nationale
  const fiches = nationale?.fiches ?? []
  // Les greffes comptent toutes leurs lignes, pas seulement celles deja chargees.
  const dansLesGreffes = nationale?.etat === 'pret' ? Math.max(nationale.total, fiches.length) : fiches.length
  const total = vue.travailTrouve + vue.ecrans.length + vue.elements.length + pieces.length + annonces.length + vue.horsGreffe.length
    + dansLesGreffes
  const resume = [
    `${vue.travailTrouve} à traiter`, horsDelai > 0 ? `${horsDelai} hors délai` : '',
    pieces.length > 0 ? `${pieces.length} ${pieces.length > 1 ? 'pièces' : 'pièce'}` : '',
    annonces.length > 0 ? `${annonces.length} ${annonces.length > 1 ? 'annonces' : 'annonce'}` : '',
    dansLesGreffes > 0 ? `${nationale?.totalEstime ? '≈ ' : ''}${dansLesGreffes.toLocaleString('fr-FR')} dans les greffes` : '',
    vue.horsGreffe.length > 0 ? `${vue.horsGreffe.length} hors du greffe` : '',
  ].filter((t) => t.length > 0).join(' · ')
  const travail = toutLeTravail ? vue.travail : vue.travail.slice(0, 3)

  const titre = (t: string, n?: number | string, droite?: ReactNode) => (
    <Intitule className="rig-palette__titre">{t}{n !== undefined && <b>{n}</b>}{droite}</Intitule>
  )

  return (
    <div className="rig-rp rig-proc__corps rig-proc__corps--simple" onKeyDown={surTouche}>
      {/* ---- La barre des listes ; Ctrl K y reste a la palette, dont cette page est la version etalee ---- */}
      <div className="rig-rp__tete rig-panneau">
        <BarreListe titre="Recherche" filtre={{
          valeur: saisie, changer: chercher, ctrlK: false, infobulle: 'F3 : passage suivant dans la pièce lue',
          indication: 'Rechercher un SIREN, une société, un n° de demande, un mot dans les pièces…',
        }} />
        <div className="rig-rp__som">
          {texte.length === 0
            ? <>Tape un nom, un numéro ou un mot : la recherche fouille aussi le <b>texte des pièces</b>.</>
            : total === 0 && nationale && nationale.etat !== 'pret'
              ? <>{nationale.etat === 'indisponible' ? nationale.motif : 'Recherche en cours dans les greffes…'}</>
              : total === 0
              ? <><b>Aucun résultat</b> pour « {texte} »</>
              : <><b>{nationale?.totalEstime ? '≈ ' : ''}{total.toLocaleString('fr-FR')} résultats</b> pour « {texte} » · {resume}</>}
        </div>
      </div>

      <div className="rig-rp__corps">
        {/* ---- A gauche : les resultats, le texte des pieces d'abord ---- */}
        <div className="rig-rp__liste rig-panneau" ref={liste} role="listbox" aria-label="Résultats">
          {pieces.length > 0 && <>
            {titre('Dans le texte des pièces', pieces.length)}
            {pieces.map((p) => (
              <div key={cleDe(p)} role="option" aria-selected={p === piece}
                   className={'rig-palette__ligne' + (p === piece ? ' rig-palette__ligne--choisie' : '')}
                   onClick={() => lire(cleDe(p))} onDoubleClick={() => ouvrirPiece(p)}>
                <Picto nom={p.annonce ? 'annonce' : 'piece'} />
                <span className="rig-palette__texte">
                  <span className="rig-palette__t1">{p.libelle}</span>
                  <span className="rig-palette__extrait">« {p.avant}<mark>{p.trouve}</mark>{p.apres} »</span>
                </span>
                <span className="rig-palette__meta">{p.passages > 1 ? `${p.passages} passages` : '1 passage'}</span>
              </div>
            ))}
          </>}

          {vue.travail.length > 0 && <>
            {titre(texte.length === 0 ? 'À traiter maintenant' : 'Le plus urgent d\'abord', vue.travailTrouve,
              vue.travail.length > 3 && (
                <button type="button" className="rig-rp__voir" onClick={() => voirToutLeTravail(!toutLeTravail)}>
                  {toutLeTravail ? 'n\'en voir que 3' : `voir les ${vue.travail.length}`}
                </button>))}
            {travail.map((t, i) => (
              <div key={t.numero + i} className="rig-palette__ligne"
                   onClick={() => aller(t.cle ? t.nature : 'ecran', t.cle || t.ecran)}>
                <span className={'rig-palette__filet rig-filet-v--' + t.filet}></span>
                <Picto nom={t.nature} />
                <span className="rig-palette__texte">
                  <span className="rig-palette__t1"><span className="rig-palette__num">{t.numero}</span><Surligne texte={t.titre} saisie={texte} /></span>
                  <span className="rig-palette__t2">{t.detail}</span>
                </span>
                <span className={'rig-palette__etat' + (t.ton ? ' rig-palette__etat--' + t.ton : '')}>{t.etat}</span>
                {t.qui ? <span title={t.qui.signature}><Avatar initiales={t.qui.initiales} moi={t.aMoi} /></span>
                       : <span className="rig-palette__avatar rig-palette__avatar--vide"></span>}
              </div>
            ))}
          </>}

          {vue.ecrans.length > 0 && <>
            {titre('Ecrans', vue.ecrans.length)}
            {vue.ecrans.map((e) => (
              <div key={e.code} className="rig-palette__ligne" onClick={() => aller('ecran', e.code)}>
                <IconeMenu ecran={e.code} classe="rig-palette__vue" />
                <span className="rig-palette__texte"><span className="rig-palette__t1"><Surligne texte={e.libelle} saisie={texte} /></span>
                  <span className="rig-palette__t2">Ouvrir l'écran</span></span>
              </div>
            ))}
          </>}

          {vue.elements.length > 0 && <>
            {titre('Dans l\'arbre du dossier', vue.elements.length)}
            {vue.elements.map((el) => (
              <div key={el.chemin.join('/')} className="rig-palette__ligne" onClick={() => plan('palettePiece', el.chemin)}>
                <Picto nom={el.piece ? 'doc' : 'aff'} />
                <span className="rig-palette__texte"><span className="rig-palette__t1"><Surligne texte={el.libelle} saisie={texte} /></span>
                  <span className="rig-palette__t2">{el.lieu}</span></span>
              </div>
            ))}
          </>}

          {annonces.length > 0 && <>
            {titre('Annonces BODACC', annonces.length)}
            {annonces.map((a, i) => (
              // Son dossier, comme un clic dans l'ecran BODACC (qui ne montre que la periode de RIG v2) ; sans dossier, l'ecran.
              <div key={`${a.numAnnonce}-${i}`} className="rig-palette__ligne"
                   onClick={() => (a.dossier ? aller('aff', a.dossier) : aller('ecran', 'BODACC'))}
                   title={a.dossier ? `Ouvrir le dossier ${a.dossier}` : 'Ouvrir l\'écran BODACC'}>
                <Picto nom="annonce" />
                <span className="rig-palette__texte"><span className="rig-palette__t1"><span className="rig-palette__num">{a.numAnnonce}</span><Surligne texte={a.texte} saisie={texte} /></span>
                  <span className="rig-palette__t2">{cherchees.exemple && <><Exemple />{' '}</>}{a.typeAnnonce} · dossier {a.dossier}</span></span>
              </div>
            ))}
          </>}

          {nationale && <>
            {titre(nationale.titre, compteNationale(nationale), <ChoixGreffes nationale={nationale} plan={plan} />)}
            <EtatNationale nationale={nationale} />
            {fiches.map((f) => {
              // Le clic : son dossier, ou la recherche recentree sur son SIREN (clicFiche) ; sans l'un ni l'autre (une
              // fiche seule : le serveur ne regroupe que par SIREN), la ligne reste inerte.
              const clic = clicFiche(f, plan, chercher)
              const basculer = () => poserDeplies((d) => { const n = new Set(d); if (!n.delete(f.id)) n.add(f.id); return n })
              return (
              <div key={f.id}>
                <div className={'rig-palette__ligne' + (clic ? '' : ' rig-rp__inerte')} onClick={clic?.faire}
                     title={clic ? `${clic.libelle} · ${clic.detail}` : undefined}>
                  <Picto nom="hors" />
                  <span className="rig-palette__texte"><span className="rig-palette__t1"><Surligne texte={f.libelle} saisie={texte} /></span>
                    <span className="rig-palette__t2">{detailFiche(f)}</span>
                    <DeplierGroupe fiche={f} deplie={deplies.has(f.id)} basculer={basculer} /></span>
                  <span className="rig-palette__etat">{f.greffe}</span>
                  <span className="rig-palette__meta rig-nationale__genre">{correspondanceLisible(f.correspondance)}</span>
                </div>
                {deplies.has(f.id) && <DetailGroupe fiche={f} saisie={texte} Surligne={Surligne} plan={plan} chercher={chercher} />}
              </div>
              )
            })}
            <SuiteNationale nationale={nationale} plan={plan} defilant={liste} />
          </>}

          {vue.sirenInconnu && <>
            {titre('Que faire de ce SIREN')}
            <div className="rig-palette__ligne" onClick={() => aller('siren', vue.sirenInconnu!)}>
              <Picto nom="siren" />
              <span className="rig-palette__texte"><span className="rig-palette__t1">Ouvrir un dossier pour ce SIREN</span>
                <span className="rig-palette__t2">le SIREN {vue.sirenInconnu} est déjà rempli</span></span>
            </div>
          </>}

          {vue.horsGreffe.length > 0 && <>
            {titre('Hors du greffe', vue.horsGreffe.length)}
            {vue.horsGreffe.map((h) => (
              // La page « Hors du greffe » sur cette societe (rien n'y est branche, elle le dit).
              <div key={h.code} className="rig-palette__ligne" onClick={() => ouvrirHorsGreffe(h, plan)}
                   title={`Ouvrir la consultation ${h.source}`}>
                <Picto nom="hors" />
                <span className="rig-palette__texte"><span className="rig-palette__t1">{h.source} · {h.sujet}</span>
                  <span className="rig-palette__t2">{h.objet}</span></span>
                <span className="rig-palette__etat">à brancher</span>
              </div>
            ))}
          </>}
        </div>

        {/* ---- A droite : la liseuse ---- */}
        <div className="rig-rp__lecteur rig-panneau">
          {piece ? <>
            <div className="rig-rp__barre-lecteur">
              <b>{piece.libelle}</b>
              <span className="rig-rp__pale">{piece.lieu} · {piece.date}</span>
              {(piece.nbPages > 1 || piece.fichier) && <span className="rig-rp__page">page <b>{page}</b> sur {piece.nbPages}</span>}
              {piece.fichier && (
                <span className="rig-rp__vues" role="group" aria-label="Voir la pièce">
                  <button type="button" className={'rig-rp__vue' + (enPdf ? '' : ' rig-rp__vue--on')} onClick={() => voirEnPdf(false)}>Texte</button>
                  <button type="button" className={'rig-rp__vue' + (enPdf ? ' rig-rp__vue--on' : '')} onClick={() => voirEnPdf(true)}>PDF</button>
                </span>
              )}
              <span className="rig-rp__nav">
                passage <b>{passage + 1}</b> sur {nb}
                <button type="button" className="rig-rp__fleche" title="Passage précédent (Maj N)" onClick={() => allerPassage(-1)}>‹</button>
                <button type="button" className="rig-rp__fleche" title="Passage suivant (N)" onClick={() => allerPassage(1)}>›</button>
                <Touche>N</Touche><Touche>Maj N</Touche>
              </span>
              <button type="button" className="rig-rp__ouvrir" onClick={() => ouvrirPiece(piece)}>Ouvrir la pièce <Touche>Entrée</Touche></button>
            </div>
            {enPdf && piece.fichier
              ? <iframe key={piece.fichier + '#' + page} className="rig-rp__pdf" title={piece.libelle + ', page ' + page}
                        src={piece.fichier + '#page=' + page + '&view=FitH'}></iframe>
              : (
                <div className="rig-rp__feuille" ref={feuille} aria-label={'Texte de la pièce ' + piece.libelle + ', page ' + page}>
                  {morceauxDeLaPage(piece, page).map((m, i) =>
                    m.k === null
                      ? <span key={i}>{m.t}</span>
                      : <mark key={i} data-courant={m.k === passage ? 'oui' : undefined}
                              className={'rig-rp__m' + (m.k === passage ? ' rig-rp__m--courant' : '')}>{m.t}</mark>)}
                </div>
              )}
            {depot && (
              <div className="rig-rp__joindre">
                <span className="rig-rp__pale">Joindre a</span>
                <select className="rig-rp__depots" aria-label="Dépôt ou joindre la pièce" value={depot.chemin.join('/')}
                        onChange={(e) => vouloirDepot(e.target.value)}>
                  {vue.depots.map((d) => (
                    <option key={d.chemin.join('/')} value={d.chemin.join('/')}>{d.libelle} · {d.lieu}</option>
                  ))}
                </select>
                <button type="button" className="rig-rp__bouton" disabled={dejaDedans}
                        onClick={() => plan('rechercheJoindre', { piece: piece.chemin, depot: depot.chemin })}>
                  {dejaDedans ? 'Déjà dans ce dépôt' : 'Joindre à ce dépôt'}
                </button>
                {vue.avis && <span className="rig-rp__avis" role="status">{vue.avis}</span>}
              </div>
            )}
          </> : (
            <div className="rig-rp__vide">
              <Picto nom="piece" />
              <span>{texte.length < 3
                ? <>Le texte des pièces se cherche à partir de trois lettres.</>
                : <>Aucune pièce ne contient « {texte} ».</>}</span>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}

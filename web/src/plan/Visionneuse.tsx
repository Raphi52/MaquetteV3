// LA VISIONNEUSE D'AFFAIRE (esprit VGED, div.rig-vged) de
// Components/Pages/Home.razor, portee au lot 2 du plan « finir le passage a
// React » (19/11/2026). Quatre zones cote a cote (proposition 3 « Colonne de
// numeros » du /draft du 03/12/2026, conv-2344) : l'ARBRE documentaire, replie
// au depart en un rail a gauche ; le DOCUMENT au centre ; les DONNEES (fiche
// d'informations ou saisie guidee, numeros des etapes en colonne) a sa droite ;
// et la colonne du FIL et de l'HISTORIQUE des pieces, qui se replie a droite.
// La pastille des points a corriger de l'entete deroule le suivi : la tache
// ouverte, ce qui est en cours, le reste a faire, le bilan du controle. Les donnees et le document se
// ferment, et les separateurs se glissent pour regler les largeurs -- celle de
// la colonne de droite comprise. Depuis le
// 03/12/2026 (conv-2338), le panneau des EDITIONS court SOUS ces quatre zones : une
// barre qui se deplie vers le haut, a la hauteur glissee a sa poignee (Editions.tsx).
// Depuis le 20/12/2026 (plan-78e3a1ea, lot 12, SED-013), la ZONE DOCUMENT se prete seule a un ecran : VisionneuseDocument (en fin de
// fichier) montre un document produit -- un PDF ou une image -- page par page, et en fait pivoter les pages (Documents produits).

import { useEffect, useMemo, useRef, useState } from 'react'
import type { CSSProperties, MutableRefObject } from 'react'
import { ClasseurArbre } from '../composants/ClasseurArbre'
import { FicheInformationsDossier } from '../composants/FicheInformationsDossier'
import { Saisie } from '../session'
import { useCopie } from './ActionsDossier'
import { RaccourcisDossier } from './AideClavier'
import { Apercu } from './Apercu'
import { EditionsDossier } from './Editions'
import { Bilan, Etapes, useInterruption } from './Etapes'
import { AvisPieces } from './Historique'
import { groupesDuDossier, OngletsRuban, Ruban, teinteDuRuban } from './Ruban'
import { groupesDeLElement } from './rubanElement'
import { CompteurScellement, SceauCire, useScellementCire } from './ScellementCire'
import { EnCoursDossier, ResteAFaire, SuiviDossier, titreEnCours } from './Suivi'
import { TacheDossier } from './Tache'
import { BoutonToutesActions, ToutesActions } from './ToutesActions'
import type { DefilementVue, DossierVue, GestePlan } from './types'

/**
 * Le style des colonnes calcule par le C# (StyleCorps), en objet React :
 * « grid-template-columns: 400px 6px minmax(0, 1fr); user-select: none ».
 */
export function styleDepuisTexte(css: string): CSSProperties {
  const style: Record<string, string> = {}
  for (const declaration of css.split(';')) {
    const i = declaration.indexOf(':')
    if (i < 0) continue
    const nom = declaration.slice(0, i).trim().replace(/-([a-z])/g, (_, c: string) => c.toUpperCase())
    if (nom) style[nom] = declaration.slice(i + 1).trim()
  }
  return style as CSSProperties
}

/**
 * La liste deroulee sous la pastille de l'entete TIENT DANS LA FENETRE : sa hauteur se mesure a l'ouverture, du haut de la liste au
 * bas de la fenetre (passe d'ensemble du 19/12/2026, plan-206476cf, lot 5). Le plafond de la feuille (100vh - 140px) supposait le
 * haut de la liste a 140 px ; sous les barres du haut et une entete de deux lignes de puces, une tache ouverte la deroulait 30 px
 * sous le bord de la fenetre (dossier 004151, capture du bureau cache). Fermee, rien ne bouge.
 */
export function bornerListe(details: HTMLDetailsElement | null) {
  const liste = details?.open ? details.querySelector<HTMLElement>('.rig-vged__defauts-liste') : null
  if (liste) liste.style.maxHeight = Math.max(160, window.innerHeight - liste.getBoundingClientRect().top - 12) + 'px'
}

export interface ProprietesVisionneuse {
  dossier: DossierVue
  pagination: number
  defilement: DefilementVue | null
  defilementJoue: MutableRefObject<number>
  plan: GestePlan
  /** Les raccourcis d'une lettre ecoutent la page : aucune fenetre n'est ouverte par-dessus
   *  (Application.tsx). Absent : pas de raccourcis. */
  clavier?: boolean
}

export function Visionneuse({ dossier: d, pagination, defilement, defilementJoue, plan, clavier = false }: ProprietesVisionneuse) {
  const s = d.sommaire
  // Une piece ouverte DEPUIS L'HISTORIQUE peut etre loin dans l'arbre (branche
  // Judiciaire, 40 lignes plus bas) : quand la piece ouverte change, l'arbre
  // defile jusqu'a sa ligne choisie. « nearest » : une ligne deja visible (clic
  // dans l'arbre lui-meme) ne bouge pas.
  const colonneArbre = useRef<HTMLDivElement>(null)
  const pieceOuverte = d.historique.find((p) => p.actif)?.id
  useEffect(() => {
    colonneArbre.current?.querySelector('.rig-arbre__ligne--actif')?.scrollIntoView?.({ block: 'nearest' })
  }, [pieceOuverte])
  // La liste des points a corriger se deroule PAR-DESSUS le document : un clic
  // ailleurs, ou le choix d'une ligne, la referme.
  const defauts = useRef<HTMLDetailsElement>(null)
  useEffect(() => {
    const fermer = (e: PointerEvent) => {
      const liste = defauts.current
      if (liste?.open && !liste.contains(e.target as Node)) liste.open = false
    }
    document.addEventListener('pointerdown', fermer)
    return () => document.removeEventListener('pointerdown', fermer)
  }, [])
  useEffect(() => {
    const borner = () => bornerListe(defauts.current)
    window.addEventListener('resize', borner)
    return () => window.removeEventListener('resize', borner)
  }, [])
  // UNE TACHE QUI S'OUVRE deroule la liste : elle n'a plus d'autre place a l'ecran
  // (04/12/2026, conv-2369 : retiree de la colonne de l'arbre).
  const tacheOuverte = d.tache ? d.tache.code + '|' + d.tache.titre : null
  useEffect(() => {
    if (tacheOuverte && defauts.current) defauts.current.open = true
  }, [tacheOuverte])
  // Le numero et la puce SIREN se copient d'un clic, comme les actions « Copier » de
  // la barre ; un avis bref le confirme a la suite des puces.
  const [avisCopie, copier] = useCopie()
  const enCours = d.enCours.travail.length
  const avisPieces = d.avisPieces ? { numero: d.numero, avis: d.avisPieces } : null
  // Le code de la tache ouverte, rappele dans la pastille quelle que soit sa teinte.
  const puceTache = d.tache && (
    <span className="rig-vged__defauts-tache" title={'Tache ouverte : ' + d.tache.titre}>{d.tache.code}</span>
  )
  const scellement = useScellementCire({
    numero: d.numero,
    valide: d.etapes?.recap.valide ?? false,
    scellement: d.scellement ?? null,
    plan,
  })
  const classeScellement =
    scellement.phase === 'frappe' ? ' rig-vged--scelle-frappe'
      : scellement.phase === 'glisse' ? ' rig-vged--scelle-glisse'
        : scellement.phase === 'entree' ? ' rig-vged--scelle-entree'
          : ''
  const statutFilet = scellement.afficherSceau || d.etapes?.recap.valide ? 'ok' : d.statut
  // LE RUBAN suit ce que l'agent touche (Pont/PlanTravailRuban.cs). Une ligne ou un champ deja vise ne remonte rien : le curseur y
  // passe a chaque case.
  const { surElement, element } = d.ruban
  const interruption = useInterruption(d.etapes)
  const [ajouts, poserAjouts] = useState(0)
  const champAViser = useRef(false)
  const etapeChoisie = element?.genre === 'etape' ? element.etape : -1
  const editionChoisie = element?.genre === 'edition' ? element.ligne : -1
  const teinte = teinteDuRuban(d.ruban, d.etapes)
  const groupes = surElement && element
    ? groupesDeLElement(element, d, plan, {
        valider: scellement.declencher, demande: interruption.numero, interrompre: interruption.interrompre,
        ajouterDestinataire: () => poserAjouts((n) => n + 1),
        viserLeChamp: () => { champAViser.current = true; plan('elementAgir', 'champ') },
      })
    : groupesDuDossier(d.actions, plan, copier)
  return (
    <div className={'rig-vged' + classeScellement}>
      <div className="rig-vged__entete rig-panneau">
        <div className="rig-ruban__tete">
          {/* La fleche ramene a l'accueil comme la maison : l'onglet de l'affaire
              reste dans la barre (19/11/2026). La croix, a droite, la ferme.
              Dans la fenetre d'un onglet SORTI, il n'y a pas d'accueil : pas de fleche
              (fermer la fenetre ramene l'affaire dans son onglet). */}
          {!d.sortie && (
            <button className="rig-bouton rig-bouton--icone rig-bouton--plat" title="Retour à l'accueil" aria-label="Retour à l'accueil" onClick={() => plan('accueil')}>
              <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M19 12H5"></path><path d="M12 19l-7-7 7-7"></path></svg>
            </button>
          )}{' '}
          <span className={'rig-filet-v rig-filet-v--' + statutFilet}></span>{' '}
          {/* L'IDENTITE, puis les onglets du ruban : « Dossier », et l'element choisi. */}
          <div className="rig-vged__titre">
            <button type="button" className="rig-vged__numero" title="Copier le n°"
                    onClick={() => copier(d.numero, 'n°')}>{d.numero}</button>{' '}<span title={d.objet}>{d.objet}</span>
            {d.exemple && <span className="rig-vged__exemple" title="Une affaire de démonstration : ses valeurs ne viennent d'aucun greffe.">Exemple</span>}
          </div>
          <OngletsRuban dossier={d} plan={plan} />
          {/* TOUT LE RESTE, sans repasser par l'accueil (conv-3132) : le catalogue du greffe, ce dossier d'abord. La fenetre d'un onglet sorti
              n'a ni onglets ni accueil ou ouvrir un ecran. */}
          {!d.sortie && <BoutonToutesActions ouvert={Boolean(d.toutesActions)} plan={plan} />}
          {d.boutonDocument && (
            <button className="rig-bouton rig-bouton--plat" title="Reafficher le document au centre"
                    onClick={() => plan('afficherDocument')}>Document</button>
          )}
          {/* LES POINTS A CORRIGER, en pastille : visible des qu'un requis manque
              ou qu'une valeur est refusee -- ou, sans defaut, des qu'un travail est en
              cours ou une tache ouverte. Elle deroule le SUIVI du dossier (proposition 3
              du /draft du 03/12/2026, conv-2344 : « le dropdown ca doit etre le suivi ») :
              la TACHE ouverte (son seul endroit depuis le 04/12/2026), EN COURS quand
              l'affaire en a, le RESTE A FAIRE (une ligne par etape, un clic l'ouvre)
              et le bilan du controle quand la saisie est ouverte. */}
          {(d.bandeau || enCours > 0 || d.tache) && (
            <div className={'rig-vged__defauts' + (d.bandeau?.erreur ? ' rig-vged__defauts--erreur' : '')}
                 role={d.bandeau ? 'alert' : undefined}>
              {/* Echap referme la liste SEULE : la touche marquee traitee, l'ecoute du
                  document (clavier.ts) ne ferme pas l'affaire. */}
              <details ref={defauts} onToggle={(e) => bornerListe(e.currentTarget)} onKeyDown={(e) => {
                if (e.key !== 'Escape' || !e.currentTarget.open) return
                e.preventDefault()
                e.currentTarget.open = false
              }}>
                {d.bandeau
                  ? (
                    <summary className="rig-vged__defauts-pastille" title="Voir les sections a corriger">
                      <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3 22 20H2z"></path><path d="M12 10v4"></path><path d="M12 17v.5"></path></svg>
                      <b>{d.bandeau.nombre}</b>{' '}{d.bandeau.nombre === 1 ? 'point a corriger' : 'points a corriger'}
                      {puceTache}
                    </summary>
                  )
                  : enCours > 0
                    ? (
                      <summary className="rig-vged__defauts-pastille rig-vged__defauts-pastille--encours" title={titreEnCours(d.enCours)}>
                        <svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="6"></circle><path d="M8 4.5V8l2.5 1.5"></path></svg>
                        <b>{enCours}</b>{' en cours'}
                        {puceTache}
                      </summary>
                    )
                    : (
                      <summary className="rig-vged__defauts-pastille rig-vged__defauts-pastille--encours" title="Voir la tache ouverte">
                        <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3 4h10"></path><path d="M3 8h10"></path><path d="M3 12h6"></path></svg>
                        {'Tache'}
                        {puceTache}
                      </summary>
                    )}
                {/* Le choix d'une ligne (ou de tout bouton de la liste) la referme. */}
                <div className="rig-vged__defauts-liste" onClick={(e) => {
                  if ((e.target as Element).closest('button') && defauts.current) defauts.current.open = false
                }}>
                  {d.tache && <TacheDossier tache={d.tache} plan={plan} />}
                  {enCours > 0 && <EnCoursDossier enCours={d.enCours} plan={plan} />}
                  <ResteAFaire liens={d.bandeau?.liens ?? []} plan={plan} />
                  {d.etapes && (
                    <div className="rig-vged__defauts-bilan">
                      <Bilan recap={d.etapes.recap} total={d.etapes.total} plan={plan} />
                    </div>
                  )}
                </div>
              </details>
            </div>
          )}
          {scellement.afficherCompteur && (
            <CompteurScellement avant={scellement.avant} apres={scellement.apres}
                                roule={scellement.roule} cle={scellement.cle}
                                suivant={d.scellement?.suivant ?? null} />
          )}
          <button className="rig-bouton rig-bouton--icone rig-bouton--plat" title="Fermer l'affaire" aria-label="Fermer l'affaire" onClick={() => plan('fermerDossier')}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12"></path><path d="M18 6L6 18"></path></svg>
          </button>
        </div>
        {/* LE RUBAN : les grandes icones de l'onglet montre, et a droite la FICHE SOMMAIRE en puces -- les champs d'identite que RIG v2
            affiche au-dessus du treeview (PROC_VDOSSIER) ; chaque champ VIDE disparait, libelle compris. La cle rejoue l'arrivee des
            boutons quand l'onglet ou l'element change. */}
        <div id="rig-ruban" className={'rig-ruban rig-ruban--' + teinte.ton} style={teinte.style} role="tabpanel" aria-label={surElement && element ? element.titre : 'Dossier'}>
          <Ruban key={surElement && element ? [element.genre, element.id, element.etape, element.ligne].join(' ') : 'dossier'} groupes={groupes} />
          <div className="rig-vged__puces" aria-label="Fiche sommaire">
            {s.champs.map((c, i) => {
              const contenu = <>
                <span className="rig-vged__puce-libelle">{c.libelle}</span>{' '}
                <span className={'rig-vged__puce-valeur' + (c.mono ? ' rig-vged__puce-valeur--mono' : '')}>{c.valeur}</span>
              </>
              const ouvre = c.ouvre
              return ouvre
                ? <button key={i} type="button" className="rig-vged__puce rig-vged__puce--lien" title={`Ouvrir le dossier ${ouvre}`}
                          onClick={() => plan('ouvrirNumero', ouvre)}>{contenu}</button>
                : c.libelle === 'SIREN' && /\d/.test(c.valeur)
                ? <button key={i} type="button" className="rig-vged__puce rig-vged__puce--copie" title="Copier le SIREN"
                          onClick={() => copier(c.valeur, 'SIREN')}>{contenu}</button>
                : <span key={i} className="rig-vged__puce" title={c.libelle + ' ' + c.valeur}>{contenu}</span>
            })}
            {s.mention.length > 0 && <span className="rig-vged__mention">{s.mention}</span>}
            {avisCopie && <span className="rig-vged__copie" role="status">{avisCopie}</span>}
          </div>
        </div>
        {d.toutesActions && <ToutesActions vue={d.toutesActions} verbes={d.actions} numero={d.numero} nom={d.objet} plan={plan} copier={copier} />}
      </div>

      <div className="rig-vged__corps" style={styleDepuisTexte(d.styleCorps)}>

        {/* ---- Arbre REPLIE (au depart) : un rail etroit a gauche, tout entier
            bouton pour le rouvrir, qui garde le nombre de pieces (proposition 3 du
            /draft du 03/12/2026). Il couvre sa colonne et la gouttiere qui la suit. ---- */}
        {d.arbreReplie && (
          <div className="rig-vged__rail-arbre">
            <button type="button" className="rig-suivi__rouvrir rig-panneau" title="Rouvrir l'arbre du dossier"
                    aria-label="Rouvrir l'arbre du dossier" onClick={() => plan('arbreDeplier')}>
              <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 4v14a2 2 0 0 0 2 2h3"></path><path d="M5 9h5"></path><rect x="11" y="6.5" width="8" height="5" rx="1"></rect><rect x="11" y="16.5" width="8" height="5" rx="1"></rect></svg>
              <span className="rig-suivi__rouvrir-libelle">Arbre</span>
              <b className="rig-suivi__nombre" title={d.pieces + (d.pieces === 1 ? ' pièce' : ' pièces')}>{d.pieces}</b>
            </button>
          </div>
        )}

        {/* ---- Arbre documentaire, colonnes de TreeviewGed (v2) ---- */}
        {!d.arbreReplie && (
        <div className="rig-vged__arbre rig-panneau" ref={colonneArbre}>
          <div className="rig-arbre__entete">
            <span className="rig-arbre__libelle">Visualisation du dossier <b className="rig-arbre__pieces">{d.pieces + (d.pieces === 1 ? ' pièce' : ' pièces')}</b></span>{' '}
            <button className="rig-arbre__nouveau" title="Ajouter un dossier ou une pièce dans l'arbre"
                    onClick={() => plan('ouvrirNouveau')}>+ Nouveau</button>{' '}
            <button type="button" className="rig-arbre__replier" title="Replier l'arbre" aria-label="Replier l'arbre"
                    onClick={() => plan('arbreReplier')}>
              <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M15 6l-6 6 6 6"></path></svg>
            </button>
          </div>
          {/* RECHERCHE : filtre les elements visibles de l'arbre. */}
          <div className="rig-arbre__recherche">
            <Saisie type="search" className="rig-arbre__filtre" placeholder="Filtrer l'arbre..."
                    aria-label="Filtrer les elements de l'arbre"
                    valeur={d.filtre} changer={(v) => plan('filtre', v)} />
            {d.filtre.length > 0 && (
              <button type="button" className="rig-arbre__filtre-effacer" title="Effacer le filtre"
                      onClick={() => plan('effacerFiltre')}>{'×'}</button>
            )}
          </div>{' '}
          {/* LE CLASSEUR (/draft du 19/11/2026, « Chronologie ») : un onglet par
              domaine, un intercalaire par rubrique, la piece ouverte rappelee. */}
          <div className="rig-arbre">
            {avisPieces && <AvisPieces {...avisPieces} plan={plan} />}
            <ClasseurArbre arbre={d.arbre} chemin={d.chemin} filtre={d.filtre} tri={d.triClasseur}
                           trier={(tri) => plan('arbreTri', tri)}
                           activer={(id) => plan('arbreActiver', id)}
                           rubrique={(id) => plan('arbreRubrique', id)}
                           toutes={(domaine, ouvrir) => plan('arbreRubriques', { domaine, ouvrir })}
                           replier={(id) => plan('arbreReplierDossier', id)}
                           renommer={(r) => plan('arbreRenommer', r)}
                           menuContextuel={(souris) => plan('arbreMenu', souris)}
                           joindre={(fichier) => plan('arbreJoindre', fichier)}
                           choisi={element?.genre === 'rubrique' ? element.id : ''} />
          </div>
        </div>
        )}

        {/* ---- Separateur deplacable : regle la largeur de l'arbre ----
            preventDefault : sans lui, le navigateur demarre une SELECTION de
            texte des l'appui et toute la vue se couvre de surlignage bleu. */}
        {d.poignee && (
          <div className="rig-vged__poignee" title="Glisser pour ajuster l'arbre"
               onPointerDown={(e) => { e.preventDefault(); plan('redimDebut', { colonne: 1, x: e.clientX }) }}></div>
        )}

        {/* ---- ZONE 2 : LE DOCUMENT, au centre ---- */}
        {d.apercu && <Apercu colonne={d.apercu} plan={plan} />}

        {/* Seconde poignee : entre le document et les donnees, a sa droite. */}
        {d.poignee2 && (
          <div className="rig-vged__poignee" title="Glisser pour ajuster les donnees"
               onPointerDown={(e) => { e.preventDefault(); plan('redimDebut', { colonne: 2, x: e.clientX }) }}></div>
        )}

        {/* ---- ZONE 3 : LES DONNEES, a droite du document ---- la fiche
            d'informations quand une fiche est choisie dans l'arbre, sinon les etapes
            de la saisie (le controle est dans leur pied). L'historique des pieces est
            dans la colonne de droite, sous le fil. */}
        {(d.fiche || d.etapes || d.avis) && (
          <div className="rig-vged__milieu rig-panneau">
            {/* Un dossier du greffe : ou en est la lecture de ses informations (Pont/DossierDuGreffe.cs).
                Sa croix ferme la colonne, comme celle de la fiche qu'il remplace (« ficheFermer »). */}
            {d.avis && (
              <div key="avis" className={'rig-vged__avis rig-vged__avis--' + d.avis.etat} role={d.avis.etat === 'panne' ? 'alert' : 'status'}>
                <div className="rig-vged__avis-tete">
                  <div className="rig-kicker">{d.avis.titre}</div>
                  <button type="button" className="rig-guide__fermer" title="Fermer" aria-label="Fermer" onClick={() => plan('ficheFermer')}>&times;</button>
                </div>
                <p>{d.avis.texte}</p>
                {d.avis.relire && (
                  <button type="button" className="rig-bouton" onClick={() => plan('ouvrirNumero', d.numero)}>Réessayer</button>
                )}
              </div>
            )}
            {d.fiche && (
              <div key="fiche" className="rig-vged__guide rig-vged__donnees">
                <FicheInformationsDossier key={d.fiche.session} session={d.fiche.session} version={d.fiche.version}
                                          fermer={() => plan('ficheFermer')}
                                          toutAffiche={() => plan('toutAffiche')}
                                          champModifie={() => plan('champModifie')} />
              </div>
            )}
            {d.etapes && (
              <Etapes key="etapes" etapes={d.etapes} pagination={pagination} defilement={defilement}
                      defilementJoue={defilementJoue} plan={plan}
                      onValider={scellement.declencher} enFrappe={scellement.phase === 'frappe'} interruption={interruption} viser={champAViser}
                      choisie={etapeChoisie} choisir={(index) => { if (!surElement || index !== etapeChoisie) plan('etapeChoisir', index) }} />
            )}
          </div>
        )}

        {/* Troisieme poignee : devant la colonne de suivi, qu'elle elargit vers la
            gauche. Le C# ne connait pas la largeur rendue de la colonne souple : elle
            part avec la saisie. Repliee, la colonne n'a plus de poignee. */}
        {!d.suiviReplie && (
          <div className="rig-vged__poignee rig-vged__poignee--suivi" title="Glisser pour ajuster le suivi"
               onPointerDown={(e) => {
                 e.preventDefault()
                 const suivi = e.currentTarget.parentElement?.querySelector('.rig-vged__suivi')
                 plan('redimDebut', { colonne: 3, x: e.clientX, largeur: suivi?.getBoundingClientRect().width ?? 0 })
               }}></div>
        )}

        {/* ---- ZONE 4 : LE FIL puis L'HISTORIQUE ---- toujours a droite. */}
        <SuiviDossier historique={d.historique} avisPieces={avisPieces} fil={d.fil} replie={d.suiviReplie} exemple={d.exemple !== false} plan={plan} />

        {d.voile && (
          <div className="rig-vged__voile"
               onPointerMove={(e) => plan('redim', { x: e.clientX, y: e.clientY })}
               onPointerUp={() => plan('redimFin')}
               onPointerLeave={() => plan('redimFin')}></div>
        )}
      </div>
      {/* ---- LE PANNEAU DES EDITIONS ---- en bas, sous les quatre zones ; replie en
          barre au depart. Remonte a chaque affaire (key) : l'edition choisie ne la suit pas. */}
      <EditionsDossier key={d.numero} editions={d.editions} replie={d.editionsReplie}
                       hauteur={d.editionsHauteur} erreurs={d.editionsErreurs} figees={d.editionsFigees}
                       vide={d.editionsVide} avis={d.editionsAvis} suggestions={d.editionsSuggestions}
                       destinataires={d.editionsDestinataires} documents={d.editionsDocuments}
                       affaire={{ numero: d.numero, objet: d.objet }} envois={d.editionsEnvois ?? 0}
                       reprise={d.editionsReprise} plan={plan} ajouts={ajouts}
                       choisie={editionChoisie} choisir={(ligne) => { if (!surElement || ligne !== editionChoisie) plan('editionChoisir', ligne) }} />
      {/* LES RACCOURCIS d'une lettre et leur aide « ? » (lot 5, AideClavier.tsx). */}
      <RaccourcisDossier verbes={d.actions} numero={d.numero} plan={plan} copier={copier} actif={clavier && !d.toutesActions} toutesActions={!d.sortie} />
      {scellement.afficherSceau && (
        <SceauCire phase={scellement.phase} cle={scellement.cle}
                   numero={d.numero} objet={d.objet}
                   greffe={d.scellement?.greffe ?? ''}
                   suivant={scellement.suivant} avecDocument={d.apercu !== null} />
      )}
    </div>
  )
}

// ============================================================ LA ZONE DOCUMENT, SEULE (SED-013, plan-78e3a1ea lot 12, 20/12/2026)
// Un document produit ouvert dans un ecran (Documents produits, EcranDocumentsProduits.tsx), sous les memes classes que la zone document de
// la visionneuse d'affaire (Apercu.tsx) : entete (type, pages, titre), actions en icones, pages dessous. RIG v2 : la visionneuse
// (Outils\AmiDLL\AmiDocumentViewer, DocumentViewer.Rotate : 90° a chaque clic, horaire ou anti-horaire, a l'ecran seulement) et l'ecriture
// des rotations dans le PDF (PROC_PDF_WRITER, OPE_ROTATION.cs : 90°, -90°, 180° sur les pages choisies). Ici : un PDF pivote PAGE PAR PAGE
// et la rotation est ENREGISTREE par le serveur (pivoter) -- le document relu la montre ; une image pivote a l'ecran seulement.

/** Le document que la zone montre : son type (« application/pdf », « image/png »...), son contenu en base64, ses pages. */
export interface DocumentVisionneuse {
  titre: string
  origine?: string | null
  type: string
  contenu: string
  pages: number
}

/** Les rotations d'OPE_ROTATION (degres, sens horaire), dans l'ordre de ses boutons. */
export const ROTATIONS: { angle: number; libelle: string; trace: string }[] = [
  { angle: 90, libelle: 'Pivoter la page de 90° (sens horaire)', trace: 'M20 12a8 8 0 1 1-2.34-5.66M20 4v5h-5' },
  { angle: -90, libelle: 'Pivoter la page de -90° (sens anti-horaire)', trace: 'M4 12a8 8 0 1 0 2.34-5.66M4 4v5h5' },
  { angle: 180, libelle: 'Pivoter la page de 180°', trace: 'M7 4h10M7 20h10M12 4v16M9 7l3-3 3 3M9 17l3 3 3-3' },
]

/** L'adresse locale (blob:) d'un contenu en base64 ; rendue au navigateur quand le contenu change ou que la zone se ferme. */
function useAdresse(contenu: string, type: string): string | null {
  const adresse = useMemo(() => {
    try {
      return URL.createObjectURL(new Blob([Uint8Array.from(atob(contenu), (c) => c.charCodeAt(0))], { type }))
    } catch {
      return null
    }
  }, [contenu, type])
  useEffect(() => () => { if (adresse) URL.revokeObjectURL(adresse) }, [adresse])
  return adresse
}

export function VisionneuseDocument({ document: d, pivoter, enCours = false, fermer }: {
  document: DocumentVisionneuse
  /** Enregistre la rotation d'une page d'un PDF (le serveur l'ecrit, puis le document relu la montre). Absent : un PDF que rien ne garde
   *  (la planche d'etiquettes des declarations, TRA-014, lot 37), sans rotation a enregistrer -- ses boutons ne sont pas montres. */
  pivoter?: ((page: number, angle: number) => void) | undefined
  /** Un geste est en cours : les rotations attendent. */
  enCours?: boolean
  fermer: () => void
}) {
  const pdf = d.type === 'application/pdf'
  const pages = Math.max(1, d.pages)
  const [page, setPage] = useState(1)
  // Une image pivote a l'ecran seulement (la visionneuse de RIG v2 ne l'ecrit pas).
  const [rotationImage, setRotationImage] = useState(0)
  const adresse = useAdresse(d.contenu, d.type)
  useEffect(() => { setPage((p) => Math.min(p, pages)) }, [pages])
  useEffect(() => { setRotationImage(0) }, [d.contenu])
  const tourner = (angle: number) => pdf ? pivoter?.(page, angle) : setRotationImage((r) => (r + angle + 360) % 360)
  return (
    <div className="rig-apercu" style={{ width: '100%', height: '100%', boxShadow: 'none' }} aria-label={`Document — ${d.titre}`}>
      <div className="rig-apercu__entete">
        <div>
          <div className="rig-kicker">{pdf ? 'PDF' : 'Image'}{' · '}{pages}{pages > 1 ? ' pages' : ' page'}</div>{' '}
          <div className="rig-apercu__titre" title={d.titre}>{d.titre}</div>
          {d.origine && <div className="rig-guide__source">{d.origine}</div>}
        </div>{' '}
        <div className="rig-apercu__actions">
          {pdf && pages > 1 && (
            <>
              <button type="button" className="rig-bouton rig-bouton--icone" title="Page précédente" aria-label="Page précédente"
                      disabled={page <= 1} onClick={() => setPage(page - 1)}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M15 6l-6 6 6 6"></path></svg>
              </button>
              <span className="rig-kicker" role="status" style={{ alignSelf: 'center' }}>{`Page ${page} / ${pages}`}</span>
              <button type="button" className="rig-bouton rig-bouton--icone" title="Page suivante" aria-label="Page suivante"
                      disabled={page >= pages} onClick={() => setPage(page + 1)}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 6l6 6-6 6"></path></svg>
              </button>
            </>
          )}
          {(!pdf || pivoter) && ROTATIONS.map((r) => (
            <button key={r.angle} type="button" className="rig-bouton rig-bouton--icone" title={r.libelle} aria-label={r.libelle}
                    disabled={enCours} onClick={() => tourner(r.angle)}>
              <svg viewBox="0 0 24 24" aria-hidden="true"><path d={r.trace}></path></svg>
            </button>
          ))}
          <button type="button" className="rig-bouton rig-bouton--icone rig-bouton--plat" title="Fermer le document" aria-label="Fermer le document" onClick={fermer}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12"></path><path d="M18 6L6 18"></path></svg>
          </button>
        </div>
      </div>
      {!pdf && <div className="rig-apercu__message">Une image pivote à l'écran seulement, comme dans la visionneuse de RIG v2.</div>}
      <div className={'rig-apercu__pages' + (pdf ? ' rig-apercu__pages--pdf' : '')}>
        {adresse === null
          ? <p className="rig-apercu__message" role="alert">Le document ne se lit pas.</p>
          : pdf
            // La cle force un nouveau chargement : le lecteur PDF ne suit pas un simple changement de #page (Apercu.tsx).
            ? <iframe key={adresse + '#' + page} className="rig-apercu__pdf" src={adresse + '#page=' + page + '&view=FitH'} title={d.titre}></iframe>
            : <img src={adresse} alt={d.titre} style={{ maxWidth: '100%', transform: `rotate(${rotationImage}deg)` }} />}
      </div>
    </div>
  )
}

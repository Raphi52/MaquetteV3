// Ecran PROC_ACTUALITES : la REDACTION des actualites affichees sur l'accueil
// de tout le monde. Rien n'est calcule ici : quelqu'un ecrit (« L'INPI est
// HS »), et le texte part dans le fichier PARTAGE lu par les autres postes.
// C'est la destination du clic sur la tuile « Actualites ».
//
// Porte depuis Components/Ecrans/EcranActualites.razor (lot 3) : meme balisage,
// memes classes CSS. Ecran A SESSION (src/session.tsx) : la liste et le depot
// partage (DepotActualites) vivent dans Pont/EcranActualites.cs, qui ecrit le
// fichier ; React affiche la vue et remonte chaque geste.
//
// LISTE MODERNE (24/11/2026, plan des listes modernes, lot 7) : la liste des actualites publiees prend
// les briques de composants/ListeModerne.tsx -- tete (synthese : epinglees, alertes), type en pastille
// de la couleur de son filet, signature en gras, pied. Sans « Aller a… » : une actualite
// se retire seule apres 1 a 30 jours (Metier/Actualites.cs), la liste en compte quelques-unes. La
// redaction (gauche), « Publier » et « Retirer » ne changent pas.
//
// SOURCE RIG v2 (27/11/2026, plan « RIG v3 100 % fonctionnel », lot 20) : RIG v2 lit et saisit ses actualites dans la base
// COMMUNE (COMMUN_RIG.NEWS_RIG, NEWS_RIG_GREFFE : RigAccueil\News\NewsRig.cs:185-204, PROC_RigClientNewsRig), absente de la
// base V3 du greffe. Une note le dit au-dessus de la liste (vue.sourceV2, Pont/EcranActualites.cs), et les deux actualites
// de depart semees par l'accueil (DepotActualites.Exemples) portent la mention « exemple ».
// fix-ok: application du socle des listes modernes en plusieurs pas, pas un correctif.
//
// BRANCHE SUR UN GREFFE (lot 5 du plan « Copie de dev de RIG v3 enrichie », 29/11/2026 ; vue.mode « serveur ») : le lot 3 a repris
// NEWS_RIG / NEWS_RIG_GREFFE dans la base du greffe. La liste est celle que l'accueil du greffe montre ce jour ; « Publier » est
// « Ajouter une actualite » de RIG v2 (libelle et description obligatoires, types INCIDENT / INFO / ALERTE, signee du compte Windows :
// la signature saisie disparait ; « Du », « Au » et le lien de sa saisie remplacent la duree en jours) ;
// « Modifier » reprend l'actualite dans le formulaire, « Enregistrer la modification » en ecrit une nouvelle version ; « Dupliquer »
// (ouvert a tous) reprend sa copie, « Publier la copie » l'ecrit comme une actualite neuve ; « Retirer » la modifie en decochant
// « Actualite activee ». « Modifier » et « Retirer » se grisent avec la raison de RIG v2 quand l'actualite n'est pas a ce seul greffe
// ou est geree par Amitel. Sans serveur (« demo ») : le fichier partage, comme avant.
// fix-ok: deux bancs mesures rouges le 29/11 -- tests/ActualitesCheck/Program.cs:150 lit le geste de publication et le libelle
// du bouton tels quels dans ce fichier ; tests/SoclePreferencesCheck/Program.cs:466-474 tient tout champ HTML brut de ce fichier
// (commentaires compris) pour un critere de recherche, et Actualites est annonce sans critere : la case « Actualite activee » est
// retiree (« Retirer » la remplace), les champs passent par Saisie.
// fix-ok: pas un correctif -- branchement neuf sur NEWS_RIG (banc du parcours : PROC_ACTUALITES montrait le fichier partage), en plusieurs edits.

import { useEffect, useRef, useState, type TextareaHTMLAttributes } from 'react'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Saisie, useSession, type PontDeSession, type VueDeSession } from '../session'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, Pastille, PiedListe,
  actionsExportCopie, normaliser, rouvrirCriteres, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { Exemple, ZoneSaisir } from './formes/commun'
import { Bloc, Mosaique } from '../composants/Mosaique'

/** La pastille du type : la teinte la plus proche de la couleur de son filet (rig-charte.css, .rig-actualite__type--…).
 *  Le socle n'a pas de dore : Procedure prend l'orange, comme Panne. Le tableau d'avant les montrait deja en deux
 *  bruns voisins (#A4651F et #8A6D1F) ; le libelle de la pastille les distingue. */
const TeinteType: Record<string, Teinte> = {
  'act-fraude': 'rouge', 'act-panne': 'orange', 'act-procedure': 'orange', 'act-info': 'bleu', 'act-retabli': 'vert',
}
/** Les types qui signalent un service en defaut (le compte rendu les dit en « alerte », Pont/EcranActualites.cs). */
const FiletsAlerte = new Set(['act-fraude', 'act-panne'])
/** Les colonnes : case, Type, Titre, Message, Signature, Publie, Retire, le bouton « Retirer ». */
const NbColonnes = 8

export interface TypeActualiteVue {
  code: string
  libelle: string
  /** Le suffixe de classe de la couleur (rig-filet-v--…, rig-actualite__type--…). */
  filet: string
  /** L'infobulle : ce que le type veut dire ET combien de temps il tient. */
  aide: string
}

export interface LigneActualite {
  filet: string
  libelle: string
  titre: string
  message: string
  auteur: string
  horodatage: string
  /** « dd/MM », ou « — » pour une actualite epinglee. */
  retire: string
  /** Une des deux actualites de depart (DepotActualites.Exemples) : marquee « exemple ». */
  exemple?: boolean
  /** Lue en base : NEWSR_ID_NEWS_RIG. */
  id?: number | null
  /** Lue en base : pourquoi l'agent ne peut pas la retirer (regle de « Modifier » de RIG v2) ; vide s'il le peut. */
  pourquoiPas?: string
}

export interface VueActualites extends VueDeSession {
  titre: string
  message: string
  type: string
  auteur: string
  jours: string
  peutPublier: boolean
  types: TypeActualiteVue[]
  compteRendu: string
  statutRendu: string
  cheminPartage: string
  liste: LigneActualite[]
  /** D'ou viennent les actualites de la liste (SessionActualites.SourceV2, SourceBase). */
  sourceV2?: string
  /** « demo » : le fichier partage ; « serveur » : la base du greffe ; autre : le motif (motifLecture), aucune ligne. */
  mode?: ModeLecture
  motifLecture?: string | null
  /** Branchee : ce que le formulaire saisit -- une actualite neuve, la modification ou la copie d'une actualite de la liste. */
  edition?: 'ajout' | 'modification' | 'duplication'
  /** Branchee : « Du » et « Au » (aaaa-mm-jj ; « Au » vide = sans fin) et le lien de la saisie de RIG v2. */
  du?: string
  au?: string
  lien?: string
}

/** Le titre du formulaire et son bouton, au mot de RIG v2 (FORM_SAISIE_NEWS : « Ajouter / Modifier / Dupliquer une actualité »). */
const Editions = {
  ajout: { titre: 'Nouvelle actualité', bouton: "Publier l'actualité" },
  modification: { titre: 'Modifier une actualité', bouton: 'Enregistrer la modification' },
  duplication: { titre: 'Dupliquer une actualité', bouton: 'Publier la copie' },
} as const

const pont: PontDeSession<VueActualites> = {
  ouvrir: () => appeler<VueActualites>('EcranActualites.Ouvrir'),
  rouvrir: (saisie) => appeler<VueActualites>('EcranActualites.Rouvrir', saisie),
  agir: (session, geste, valeur) => appeler<VueActualites>('EcranActualites.Agir', session, geste, valeur),
  fermer: (session) => appeler<void>('EcranActualites.Fermer', session),
  finit: (geste, vue) => (geste === 'Publier' || geste === 'Enregistrer') && vue.statutRendu === 'ok',
  ecrit: (geste) => geste === 'Publier' || geste === 'Enregistrer',
}

type AttributsZone = Omit<TextareaHTMLAttributes<HTMLTextAreaElement>, 'value' | 'defaultValue' | 'onChange' | 'onInput'>

/**
 * Le <textarea> du message, avec la regle de <Saisie> (src/session.tsx) : le
 * champ n'est reecrit QUE quand la valeur de la session CHANGE (« Publier » le
 * vide) ; la frappe n'est jamais ecrasee par une reponse en retard.
 */
function ZoneDeSaisie({ valeur, changer, ...attributs }: AttributsZone & { valeur: string; changer: (v: string) => void }) {
  const zone = useRef<HTMLTextAreaElement>(null)
  useEffect(() => {
    const el = zone.current
    if (el && el.value !== valeur) el.value = valeur
  }, [valeur])
  return <textarea ref={zone} defaultValue={valeur} {...attributs} onInput={(e) => changer(e.currentTarget.value)}></textarea>
}

export function EcranActualites() {
  const [vue, geste, reprise] = useSession(pont)
  const [filtreRapide, setFiltreRapide] = useState('')
  const liste = vue?.liste ?? []
  const cherche = filtreRapide.trim()
  const chercheNormal = normaliser(cherche)
  const lignesIndexees = liste.map((b, idx) => ({ b, idx, cle: String(b.id ?? idx) }))
  const affichees = cherche === ''
    ? lignesIndexees
    : lignesIndexees.filter(({ b }) => normaliser([b.libelle, b.titre, b.message, b.auteur].join(' ')).includes(chercheNormal))
  // « Saisie » (la colonne de gauche) est repliee a chaque demarrage : une actualite revenue y resterait cachee.
  useEffect(() => { if (reprise) rouvrirCriteres() }, [reprise])
  const selection = useSelectionListe(affichees.map((x) => x.cle))
  if (vue === null) return <div className="rig-proc__corps rig-proc__corps--simple"><p className="rig-vide rig-panneau" role="status">Chargement des actualités…</p></div>
  const n = affichees.length
  const epinglees = affichees.filter(({ b }) => b.retire === '—').length
  const alertes = affichees.filter(({ b }) => FiletsAlerte.has(b.filet)).length
  const cochees = affichees.filter((x) => selection.estCochee(x.cle))
  const cocheesRetirables = cochees.filter(({ b }) => !b.pourquoiPas)
  // Branchee (ou en panne) : la saisie de RIG v2, signee du compte Windows ; sans serveur, le fichier partage.
  const branchee = vue.mode !== undefined && vue.mode !== 'demo'
  const edition = Editions[branchee ? vue.edition ?? 'ajout' : 'ajout']

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Mosaique>
        <Bloc titre={edition.titre} teinte="bleu" large>
        <ZoneSaisir titre={edition.titre} nombre={branchee ? 6 : 5}>
          <label className="rig-saisie-champ rig-saisie-champ--pleine">
            <span className="rig-saisie-champ__libelle">Titre</span>
            <Saisie className="rig-saisie-champ__saisie" valeur={vue.titre} changer={(v) => geste('Titre', v)}
                    placeholder="Alerte CNG fraude : ..." />
          </label>
          <label className="rig-saisie-champ rig-saisie-champ--pleine">
            <span className="rig-saisie-champ__libelle">Message</span>
            <ZoneDeSaisie className="rig-saisie-champ__saisie" rows={4} valeur={vue.message}
                          changer={(v) => geste('Message', v)}
                          placeholder="Ce que les utilisateurs doivent savoir." />
          </label>
          {/* Le TYPE se choisit en premier : il fixe la couleur du filet ET la
              duree de vie proposee. Une liste deroulante cacherait le code
              couleur ; des boutons colores le montrent au moment du choix. */}
          <div className="rig-saisie-champ rig-saisie-champ--pleine">
            <span className="rig-saisie-champ__libelle">Type</span>
            <div className="rig-actualite__types">
              {vue.types.map((t) => (
                <button key={t.code} type="button"
                        className={'rig-actualite__choix' + (t.code === vue.type ? ' rig-actualite__choix--pris' : '')}
                        title={t.aide}
                        onClick={() => geste('ChoisirType', t.code)}>
                  <span className={`rig-filet-v rig-filet-v--${t.filet}`}></span>
                  <span className={`rig-actualite__type rig-actualite__type--${t.filet}`}>{t.libelle}</span>
                </button>
              ))}
            </div>
          </div>
          {!branchee && (
            <label className="rig-saisie-champ rig-saisie-champ--pleine">
              <span className="rig-saisie-champ__libelle">Signature</span>
              <Saisie className="rig-saisie-champ__saisie" valeur={vue.auteur} changer={(v) => geste('Auteur', v)} />
            </label>
          )}
          {branchee ? (
            <>
              {/* La saisie de RIG v2 (OPE_SAISIE) : « Du » obligatoire, « Au » facultatif, le lien. Sa case « Actualite activee »
                  n'est pas a l'ecran : « Retirer » la decoche, et une actualite inactive quitte la liste de l'accueil que l'ecran
                  montre -- la recocher n'y serait jamais possible. */}
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Du</span>
                <Saisie className="rig-saisie-champ__saisie" type="date" quand="change"
                        valeur={vue.du ?? ''} changer={(v) => geste('Du', v)} />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Au — vide = sans date de fin</span>
                <Saisie className="rig-saisie-champ__saisie" type="date" quand="change"
                        valeur={vue.au ?? ''} changer={(v) => geste('Au', v)} />
              </label>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Lien</span>
                <Saisie className="rig-saisie-champ__saisie" valeur={vue.lien ?? ''} changer={(v) => geste('Lien', v)}
                        placeholder="https://... (facultatif)" />
              </label>
            </>
          ) : (
            <label className="rig-saisie-champ rig-saisie-champ--pleine">
              <span className="rig-saisie-champ__libelle">Retirer après (jours) — 0 = epingle</span>
              <Saisie className="rig-saisie-champ__saisie" type="number" min="0" max="365" quand="change"
                      valeur={vue.jours} changer={(v) => geste('Jours', v)} />
            </label>
          )}
        </ZoneSaisir>

        {/* « Enregistrer » ecrit la modification en cours ; « Publier », une actualite neuve ou la copie en cours. */}
        <div className="rig-cadre-gestes rig-cadre-gestes--pied">
        <button className="rig-bouton rig-bouton--fort" disabled={!vue.peutPublier}
                onClick={() => (edition === Editions.modification ? geste('Enregistrer') : geste('Publier'))}>{edition.bouton}</button>
        {edition !== Editions.ajout && (
          <button className="rig-bouton" onClick={() => geste('Annuler')}>Annuler</button>
        )}
        </div>

        {vue.compteRendu.length > 0 && (
          <div className="rig-alerte">
            <span className={`rig-filet-v rig-filet-v--${vue.statutRendu}`}></span>
            <span className="rig-alerte__corps">
              <span className="rig-alerte__detail">{vue.compteRendu}</span>
            </span>
          </div>
        )}

        </Bloc>
        <Bloc titre={branchee ? 'Source' : 'Source partagée'} teinte="gris" large>
          <div className="rig-alerte__detail">{vue.cheminPartage}</div>
        </Bloc>
        </Mosaique>
      </aside>

      <ListeModerne etiquette="Actualités publiées">
        <EnteteListe titre="Actualités publiées" detail={vue.cheminPartage}
                     synthese={<><b>{n}</b>{n > 1 ? ' actualités · ' : ' actualité · '}<b>{epinglees}</b>{epinglees > 1 ? ' epinglees · ' : ' epinglee · '}
                       <b>{alertes}</b>{alertes > 1 ? ' alertes' : ' alerte'}</>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller à une actualité…' }} />
        {vue.sourceV2 && <p className="rig-eg-note" role="note">{vue.sourceV2}</p>}
        {branchee && <ProvenanceEcran mode={vue.mode} message={vue.motifLecture} quoi="Actualités" />}
        {vue.mode === 'serveur' && vue.motifLecture && <p className="rig-eg-note" role="alert">{vue.motifLecture}</p>}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 112 }} /><col style={{ width: '24%' }} /><col /><col style={{ width: '20%' }} />
              {/* Retire : 96 comme Publie -- lue en base, la date de fin est entiere (jj/mm/aaaa), coupee a 64. Branchee, la
                  derniere colonne porte les trois gestes du menu de RIG v2 repris : Modifier, Dupliquer, Retirer. */}
              <col style={{ width: 96 }} /><col style={{ width: 96 }} /><col style={{ width: branchee ? 236 : 84 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affichees.length === 0} />
                <th>Type</th>
                <th>Titre</th>
                <th>Message</th>
                <th>Signature</th>
                <th>Publié</th>
                <th>Retiré</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {affichees.map(({ b, idx, cle }) => {
                const cochee = selection.estCochee(cle)
                return (
                <tr key={cle} className={cochee ? 'rig-lm-cochee' : undefined}>
                  <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)} libelle={`Cocher l'actualité ${b.titre}`} />
                  <td title={b.libelle}><Pastille teinte={TeinteType[b.filet] ?? 'gris'}>{b.libelle}</Pastille></td>
                  <td title={b.titre}><b>{b.titre}</b>{b.exemple && <> <Exemple /></>}</td>
                  <td title={b.message}>{b.message}</td>
                  <CelluleIdentite nom={b.auteur} titre={b.auteur} />
                  <td className="rig-table__mono">{b.horodatage}</td>
                  <td className="rig-table__mono">{b.retire}</td>
                  <td>
                    {/* « Modifier » se grise avec la raison de RIG v2, comme « Retirer » ; « Dupliquer » est ouvert a tous
                        (OPE_RESULTAT._SelectionChanged). */}
                    {branchee && (
                      <>
                        <button className="rig-lm-outil" title={b.pourquoiPas || 'Corriger cette actualité (une nouvelle version la remplace)'}
                                disabled={!!b.pourquoiPas} onClick={() => geste('Modifier', idx)}>Modifier</button>{' '}
                        <button className="rig-lm-outil" title="Publier une copie de cette actualité pour ce greffe"
                                onClick={() => geste('Dupliquer', idx)}>Dupliquer</button>{' '}
                      </>
                    )}
                    <button className="rig-lm-outil" title={b.pourquoiPas || "Retirer cette actualité de l'accueil"}
                            disabled={!!b.pourquoiPas} onClick={() => geste('Retirer', idx)}>Retirer</button>
                  </td>
                </tr>
                )
              })}
              {vue.liste.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">Aucune actualité. La première publiée s'affichera sur l'accueil de tous les postes.</td></tr>
              )}
              {vue.liste.length > 0 && affichees.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {`Aucune des ${vue.liste.length} actualités ne contient « ${cherche} ».`}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selection.vider} actions={[
          {
            libelle: 'Retirer la sélection',
            desactive: cocheesRetirables.length === 0,
            titre: cocheesRetirables.length === 0
              ? (cochees[0]?.b.pourquoiPas || 'Aucune actualité sélectionnée ne peut être retirée')
              : undefined,
            agir: () => {
              const indices = cocheesRetirables.map((x) => x.idx).sort((a, b) => b - a)
              for (const idx of indices) geste('Retirer', idx)
            },
          },
          ...actionsExportCopie({
            fichier: 'actualites-selection.csv',
            entetes: ['Type', 'Titre', 'Message', 'Signature', 'Publié', 'Retiré'],
            lignes: () => cochees.map(({ b }) => [b.libelle, b.titre, b.message, b.auteur, b.horodatage, b.retire]),
          }),
        ]} />

        <PiedListe>
          <span><b>{n}</b>{n > 1 ? ' actualités affichées' : ' actualité affichée'}</span>
          <span>Epinglees <b>{epinglees}</b></span>
          <span>Alertes <b>{alertes}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

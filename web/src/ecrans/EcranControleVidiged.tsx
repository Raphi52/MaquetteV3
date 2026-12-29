// Ecran de la procedure PROC_CONTROLE_VIDIGED (RIG v2 : trois blocs OPE_CRITERES, OPE_PAGINATION et OPE_RESULTATS, dossier
// D:\RigApplication\Source\RIG\DLL\Processus\PROC_CONTROLE_VIDIGED\PROC).
//
// LU ET ECRIT DANS LA BASE DU GREFFE (lot 5 du plan « Copie de dev de RIG v3 enrichie », 29/11/2026) : RIG v2 tient ce controle dans
// la base commune (COMMUN_RIG.CONTROLE_VIDIGED et CONTROLE_VIDIGED_EN_COURS), que le lot 3 reprend dans le schema commun de la base du
// greffe. Le pont (Pont/EcranControleVidiged.cs) :
//   - « Actualiser » (OPE_RESULTATS.cs:58-112) : les controles des greffes et des bases coches, non obsoletes (info renseignee) ou
//     obsoletes seulement, par cle decroissante ; une page = « Top » lignes ; « Depuis » ne montre que les lignes archivees apres cette
//     date ; la somme des tailles et le badge « n / total resultats » ;
//   - « Traiter » → « Reprendre de zero » (OPE_CRITERES.cs:194-203, OPE_RESULTATS.Relancer :361-388) : les controles et traitements en
//     cours des greffes et bases coches sont effaces. « Poursuivre », le controle lui-meme, lit les bases VidiGED du greffe, absentes de
//     la V3 : le bouton le dit, grise.
// Colonnes de la grille de RIG v2 (OPE_RESULTATS.cs:40-48) : Count, Date, Date d'archivage, Type, GuidVidiged, CD, Info, Taille (Ko).
//
// LE STOCKAGE DES DOCUMENTS DE RIG v3 (lot 15 du plan-78e3a1ea, 21/12/2026 : SED-011). La V3 n'a pas VidiGED : sa GED est dans la base du
// greffe (Serveur/Socle/Ged). Le bloc « Stockage des documents de RIG v3 » la controle : chaque document range est-il present, intact
// (meme empreinte qu'au rangement) et lisible ? « Poursuivre » reprend apres le dernier document controle, « Reprendre de zéro » repart du
// premier, comme le traitement de RIG v2 ; « Reprendre la GED de RIG v2 » range d'abord ce que RIG v2 a laisse dans la base. Le dernier
// controle et ses anomalies (absent, illisible, altere, encore dans VidiGED) restent affiches (Pont/EcranControleVidiged.cs, Stockage).
//
// LISTE MODERNE : tete (badge et somme des tailles, « Aller a un controle… » filtre la page sur place par guid ou info), tableau a
// une ligne par controle (le chevron deplie Date, greffe et identifiant du CD), pied. Sans serveur : des controles de demonstration,
// marques « exemple » (ProvenanceEcran), filtres par la meme regle que le serveur.

import { Fragment, useEffect, useState } from 'react'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import type { ResultatGesteVue } from './formes/commun'
import { contientSansCasse, entierLisible, estBlanc } from '../criteres'
import { nombre } from '../format'
import {
  BarreSelection, CelluleCase, CelluleChevron, EnteteCase, EnteteListe, LigneDetail, ListeModerne, Pastille, PiedListe, PointEtat,
  actionsExportCopie, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { Intitule } from '../composants/Vignette'

/** Une ligne de la grille (Contrats/EcransMain/ControleVidiged.cs, ControleVidigedLu). */
export interface ControleVidigedLu {
  id: number
  rang: number
  guid: string
  greffe: string
  base: string
  cd: string
  idCd: number
  /** Date et heure ISO. */
  date: string
  dateArchivage: string | null
  tailleOctets: number
  info: string
}

/** Un traitement en cours (CONTROLE_VIDIGED_EN_COURS). */
export interface ControleEnCoursLu {
  id: number
  guidBase: string
  greffe: string
  base: string
  idDernierTraitement: number | null
  info: string
}

/** Ce que « Actualiser » rend (ControlesVidigedLus). */
export interface ControlesVidigedLus {
  greffeV2: string | null
  greffesChoisis: string[]
  basesChoisies: string[]
  lignes: ControleVidigedLu[]
  total: number
  pages: number
  sommeOctets: number
  enCours: ControleEnCoursLu[]
  greffesConnus: string[]
  bases: string[]
}

/** Ce que rend le pont (VueControleVidiged). */
export interface VueControleVidiged {
  mode: ModeLecture
  message: string | null
  controles: ControlesVidigedLus | null
}

/** Les criteres de RIG v2 (OPE_CRITERES.cs, GetCritere). */
export interface CriteresVidiged {
  greffes: string[]
  bases: string[]
  obsoleteUniquement: boolean
  plafond: number
  depuis: string | null
  page: number
}

/** Les quatre bases que RIG v2 propose (OPE_CRITERES.cs:51-56). */
export const BasesV2 = ['DEPOT', 'FORMALITE', 'INSCRIPTION', 'REQUISITION']

/** Les controles de demonstration, sans serveur : greffe 9999, au format de la base. */
const Exemples: ControleVidigedLu[] = [
  { id: 5, rang: 0, guid: 'a41f0091-2026-4000-8000-000000000005', greffe: '9999', base: 'DEPOT', cd: 'CD-2026-014', idCd: 318, date: '2026-08-03T09:12:00', dateArchivage: '2026-08-04T00:00:00', tailleOctets: 431_000_000, info: 'Actes RCS aout' },
  { id: 4, rang: 0, guid: 'a41f0092-2026-4000-8000-000000000004', greffe: '9999', base: 'DEPOT', cd: 'CD-2026-014', idCd: 291, date: '2026-08-10T10:40:00', dateArchivage: '2026-08-11T00:00:00', tailleOctets: 395_000_000, info: 'Actes RCS aout' },
  { id: 3, rang: 0, guid: 'b77c0103-2026-4000-8000-000000000003', greffe: '9999', base: 'FORMALITE', cd: '', idCd: 0, date: '2026-08-20T14:05:00', dateArchivage: null, tailleOctets: 1_288_000_000, info: 'Depots comptes 2025' },
  { id: 2, rang: 0, guid: 'b77c0104-2026-4000-8000-000000000002', greffe: '9999', base: 'INSCRIPTION', cd: 'CD-2026-015', idCd: 733, date: '2026-08-27T08:30:00', dateArchivage: '2026-08-28T00:00:00', tailleOctets: 1_027_000_000, info: '' },
  { id: 1, rang: 0, guid: 'c12d0110-2026-4000-8000-000000000001', greffe: '9999', base: 'REQUISITION', cd: '', idCd: 0, date: '2026-09-01T16:20:00', dateArchivage: '2026-09-02T00:00:00', tailleOctets: 213_000_000, info: 'GED judiciaire' },
]

/** Une anomalie du controle du stockage (Contrats/Socle/Ged.cs, AnomalieGed). */
export interface AnomalieGedVue { idDocument: number; numero: string; libelle: string; nature: string; detail: string }

/** Le dernier controle du stockage (ControleGedLu) ; id 0 : aucun encore. */
export interface ControleGedVue {
  id: number; le: string | null; par: string; documents: number; presents: number; lisibles: number; dernierDocument: number; reste: boolean
  documentsRanges: number; anomalies: AnomalieGedVue[]
}

/** Ce que rend le pont (VueStockageGed). */
export interface VueStockageGed { mode: ModeLecture; message: string | null; controle: ControleGedVue | null }

/** Le libelle et la teinte d'une nature d'anomalie (AnomaliesGed). */
const NaturesAnomalie: Record<string, { libelle: string; teinte: Teinte }> = {
  ABSENT: { libelle: 'Absent', teinte: 'rouge' },
  ILLISIBLE: { libelle: 'Illisible', teinte: 'rouge' },
  ALTERE: { libelle: 'Altéré', teinte: 'orange' },
  VIDIGED: { libelle: 'Dans VidiGED', teinte: 'gris' },
}

/**
 * « Stockage des documents de RIG v3 » (SED-011) : le dernier controle, « Poursuivre », « Reprendre de zéro », « Reprendre la GED de RIG v2 »,
 * et les anomalies du dernier controle. Sans serveur : rien a controler, le bloc le dit.
 */
export function StockageV3() {
  const [vue, setVue] = useState<VueStockageGed | null>(null)
  const [relecture, setRelecture] = useState(0)
  const [annonce, setAnnonce] = useState<{ texte: string; refus: boolean } | null>(null)
  const [envoi, setEnvoi] = useState(false)
  useEffect(() => {
    let perime = false
    void appeler<VueStockageGed>('EcranControleVidiged.Stockage').then((v) => { if (!perime) setVue(v) }).catch(() => { /* pas de pont */ })
    return () => { perime = true }
  }, [relecture])

  async function agir(nom: string, ...args: unknown[]) {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>(nom, ...args)
      setAnnonce({ texte: r.message, refus: !r.fait && !r.sansEcrivain })
      if (r.fait) setRelecture((n) => n + 1)
    } catch {
      setAnnonce({ texte: "Le pont n'a pas répondu : rien n'est contrôlé.", refus: true })
    } finally {
      setEnvoi(false)
    }
  }

  const c = vue?.controle ?? null
  const enBase = vue?.mode === 'serveur' && c !== null
  // Les anomalies se cochent pour etre copiees ou exportees (le suivi d'un controle se fait dans un tableur), comme toute liste en tableau.
  const anomalies = enBase ? c.anomalies : []
  const cleAnomalie = (a: AnomalieGedVue) => `${a.idDocument}-${a.nature}`
  const selection = useSelectionListe(anomalies.map(cleAnomalie))
  const cochees = anomalies.filter((a) => selection.estCochee(cleAnomalie(a)))
  return (
    <section className="rig-criteres__bloc" aria-label="Stockage des documents de RIG v3" style={{ padding: 'var(--rig-esp-3)' }}>
      <Intitule className="rig-kicker">Stockage des documents de RIG v3</Intitule>
      {vue !== null && vue.mode !== 'serveur' && (
        <p className="rig-nonmaq__texte">{vue.mode === 'demo' ? 'Sans serveur, aucun document rangé à contrôler.' : vue.message ?? 'Le contrôle ne se lit pas.'}</p>
      )}
      {enBase && (
        <p className="rig-nonmaq__texte">
          {c.id === 0
            ? <>{nombre(c.documentsRanges, 0)}{' document(s) rangé(s) dans la GED du greffe, jamais contrôlés.'}</>
            : <>{'Dernier contrôle le '}{dateHeure(c.le)}{' par '}{c.par}{' : '}<b>{nombre(c.documents, 0)}</b>{' document(s) lu(s), '}<b>{nombre(c.lisibles, 0)}</b>
                {' présent(s) et lisible(s), '}<b>{nombre(c.anomalies.length, 0)}</b>{' anomalie(s)'}{c.reste ? ' — d\'autres documents restent à contrôler.' : '.'}
                {' '}{nombre(c.documentsRanges, 0)}{' document(s) rangé(s) en tout.'}</>}
        </p>
      )}
      <div className="rig-criteres__actions">
        <button className="rig-bouton rig-bouton--fort" disabled={envoi || !enBase} onClick={() => void agir('EcranControleVidiged.Controler', false)}
                title="Contrôle les documents rangés après le dernier contrôlé (tous la première fois)">Poursuivre le contrôle</button>{' '}
        <button className="rig-bouton" disabled={envoi || !enBase} onClick={() => void agir('EcranControleVidiged.Controler', true)}
                title="Contrôle à nouveau toute la GED, depuis le premier document">Reprendre le contrôle de zéro</button>{' '}
        <button className="rig-bouton rig-bouton--plat" disabled={envoi || !enBase} onClick={() => void agir('EcranControleVidiged.ReprendreGed')}
                title="Range dans la GED de RIG v3 les documents que RIG v2 a laissés dans la base du greffe">Reprendre la GED de RIG v2</button>
      </div>
      {annonce !== null && (
        <div className="rig-alerte" role="status">
          <span className={`rig-filet-v rig-filet-v--${annonce.refus ? 'alerte' : 'ok'}`}></span>
          <span className="rig-alerte__corps"><span className="rig-alerte__detail">{annonce.texte}</span></span>
        </div>
      )}
      {anomalies.length > 0 && (
        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table" aria-label="Anomalies du stockage">
            <thead><tr>
              <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} />
              <th>Document</th><th>Anomalie</th><th>Détail</th>
            </tr></thead>
            <tbody>
              {anomalies.map((a) => (
                <tr key={cleAnomalie(a)}>
                  <CelluleCase cochee={selection.estCochee(cleAnomalie(a))} basculer={(plage) => selection.basculer(cleAnomalie(a), plage)}
                               libelle={`Cocher l'anomalie de ${a.libelle || a.numero}`} />
                  <td title={a.numero}>{a.libelle || a.numero}</td>
                  <td><PointEtat teinte={NaturesAnomalie[a.nature]?.teinte ?? 'gris'}>{NaturesAnomalie[a.nature]?.libelle ?? a.nature}</PointEtat></td>
                  <td title={a.detail}>{a.detail}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <BarreSelection nombre={cochees.length} vider={selection.vider} actions={actionsExportCopie({
        fichier: 'anomalies-stockage-selection.csv',
        entetes: ['Document', 'Numero', 'Anomalie', 'Detail'],
        lignes: () => cochees.map((a) => [a.libelle, a.numero, NaturesAnomalie[a.nature]?.libelle ?? a.nature, a.detail]),
      })} />
    </section>
  )
}

/** « Actualiser » sur les controles de demonstration : la regle du serveur (LectureControleVidiged.cs). */
export function actualiserDemo(c: CriteresVidiged): ControlesVidigedLus {
  const greffes = c.greffes.length > 0 ? c.greffes : ['9999']
  const bases = c.bases.length > 0 ? c.bases : BasesV2
  const filtres = Exemples
    .filter((l) => greffes.includes(l.greffe) && bases.includes(l.base) && (c.obsoleteUniquement ? l.info === '' : l.info !== ''))
    .sort((a, b) => b.id - a.id)
  const plafond = c.plafond > 0 ? c.plafond : 10000
  const pages = 1 + Math.floor(filtres.length / plafond)
  const page = Math.min(Math.max(c.page, 1), pages)
  const lignes = filtres
    .map((l, rang) => ({ ...l, rang: rang + 1 }))
    .filter((l) => l.rang > (page - 1) * plafond && l.rang <= page * plafond)
    .filter((l) => c.depuis === null || (l.dateArchivage !== null && l.dateArchivage.slice(0, 10) > c.depuis))
  return {
    greffeV2: '9999', greffesChoisis: greffes, basesChoisies: bases, lignes, total: filtres.length, pages,
    sommeOctets: filtres.reduce((s, l) => s + l.tailleOctets, 0), enCours: [], greffesConnus: ['9999'], bases: BasesV2,
  }
}

/** La somme des tailles en Ko, Mo ou Go, comme le resume de RIG v2 (OPE_RESULTATS.GetResume :115-131 : un Go y vaut 1024 x 1024 x 1000). */
export function resumeTaille(octets: number): string {
  const ko = octets / 1024
  const mo = octets / (1024 * 1024)
  if (ko < 1024) return `${nombre(ko, 3)} Ko`
  if (mo < 1024) return `${nombre(mo, 3)} Mo`
  return `${nombre(octets / (1024 * 1024 * 1000), 3)} Go`
}

/** « jj/mm/aaaa hh:mm » d'une date ISO ; vide pour une date absente. */
function dateHeure(iso: string | null): string {
  if (iso === null || iso === '') return ''
  const [jour, heure = ''] = iso.split('T')
  const [a, m, j] = jour!.split('-')
  return `${j}/${m}/${a}${heure.slice(0, 5) === '00:00' || heure === '' ? '' : ' ' + heure.slice(0, 5)}`
}

const TeintesBase: Record<string, Teinte> = { DEPOT: 'bleu', FORMALITE: 'violet', INSCRIPTION: 'vert', REQUISITION: 'orange' }

/** Les colonnes : case, chevron, Count, Date d'archivage, Type, GuidVidiged, CD, Info, Taille. */
const NbColonnes = 9

export function EcranControleVidiged() {
  const [vue, setVue] = useState<VueControleVidiged | null>(null)
  const [criteres, setCriteres] = useState<CriteresVidiged>({ greffes: [], bases: [], obsoleteUniquement: false, plafond: 10000, depuis: null, page: 1 })
  const [plafondTexte, setPlafondTexte] = useState('10000')
  const [demande, setDemande] = useState<CriteresVidiged | null>(null)
  const [recherche, setRecherche] = useState('')
  const [ouverte, setOuverte] = useState<number | null>(null)
  const [annonce, setAnnonce] = useState<{ texte: string; refus: boolean } | null>(null)
  const [envoi, setEnvoi] = useState(false)

  // A l'ouverture (demande null) : le greffe de la base et les quatre bases ; puis chaque « Actualiser » ou changement de page.
  useEffect(() => {
    let perime = false
    void appeler<VueControleVidiged>('EcranControleVidiged.Controles', demande).then((v) => {
      if (perime) return
      setVue(v)
      const lus = v.controles
      if (demande === null && lus !== null) setCriteres((c) => ({ ...c, greffes: lus.greffesChoisis, bases: lus.basesChoisies }))
      if (demande === null && v.mode === 'demo') setCriteres((c) => ({ ...c, greffes: ['9999'], bases: BasesV2 }))
    })
    return () => { perime = true }
  }, [demande])

  const enBase = vue?.mode === 'serveur'
  const lus: ControlesVidigedLus | null = vue === null ? null : enBase ? vue.controles : vue.mode === 'demo' ? actualiserDemo(demande ?? { ...criteres, greffes: ['9999'], bases: BasesV2 }) : null
  const greffesConnus = lus?.greffesConnus ?? []
  const bases = lus?.bases ?? BasesV2
  const visibles = (lus?.lignes ?? []).filter((l) => estBlanc(recherche) || contientSansCasse(l.guid, recherche.trim()) || contientSansCasse(l.info, recherche.trim()))
  const selection = useSelectionListe(visibles.map((l) => String(l.id)))
  const cochees = visibles.filter((l) => selection.estCochee(String(l.id)))
  const page = demande?.page ?? 1

  function basculer(liste: 'greffes' | 'bases', valeur: string) {
    setCriteres((c) => ({ ...c, [liste]: c[liste].includes(valeur) ? c[liste].filter((x) => x !== valeur) : [...c[liste], valeur] }))
  }
  function saisirPlafond(texte: string) {
    setPlafondTexte(texte)
    const n = entierLisible(texte)
    if (n !== null) setCriteres((c) => ({ ...c, plafond: n }))
  }
  const actualiser = (p = 1) => setDemande({ ...criteres, page: p })

  async function reprendreDeZero() {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranControleVidiged.ReprendreDeZero', criteres.greffes, criteres.bases, criteres.obsoleteUniquement)
      setAnnonce({ texte: r.message, refus: !r.fait && !r.sansEcrivain })
      if (r.fait) actualiser()
    } catch {
      setAnnonce({ texte: "Le pont n'a pas répondu : rien n'est effacé.", refus: true })
    } finally {
      setEnvoi(false)
    }
  }

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres</Intitule>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Greffes</Intitule>
          {greffesConnus.map((g) => (
            <button key={g} className={`rig-bascule${criteres.greffes.includes(g) ? ' rig-bascule--actif' : ''}`} onClick={() => basculer('greffes', g)}>
              <span className="rig-bascule__temoin"></span><span>{g}</span>
            </button>
          ))}
        </div>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Bases VidiGED</Intitule>
          {bases.map((b) => (
            <button key={b} className={`rig-bascule${criteres.bases.includes(b) ? ' rig-bascule--actif' : ''}`} onClick={() => basculer('bases', b)}>
              <span className="rig-bascule__temoin"></span><span>{b}</span>
            </button>
          ))}
        </div>

        <button className={`rig-bascule${criteres.obsoleteUniquement ? ' rig-bascule--actif' : ''}`}
                onClick={() => setCriteres((c) => ({ ...c, obsoleteUniquement: !c.obsoleteUniquement }))}>
          <span className="rig-bascule__temoin"></span>
          <span>Obsolète uniquement</span>
        </button>

        <div className="rig-criteres__paire">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Top</span>
            <input className="rig-saisie-champ__saisie" type="number" min="1" value={plafondTexte} onChange={(e) => saisirPlafond(e.target.value)} />
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Archivés depuis</span>
            <input className="rig-saisie-champ__saisie" type="date" value={criteres.depuis ?? ''}
                   onChange={(e) => { const d = e.target.value; setCriteres((c) => ({ ...c, depuis: d === '' ? null : d })) }} />
          </label>
        </div>

        <div className="rig-criteres__actions">
          <button className="rig-bouton rig-bouton--fort" onClick={() => actualiser()}>Actualiser</button>{' '}
          <button className="rig-bouton" disabled={envoi} onClick={() => void reprendreDeZero()}
                  title="Traiter → Reprendre de zéro : efface les contrôles et les traitements en cours des greffes et bases cochés">Reprendre de zéro</button>{' '}
          <button className="rig-bouton rig-bouton--plat" disabled
                  title="Poursuivre lit les bases VidiGED du greffe (documents, formats), absentes de la V3 : le contrôle ne se lance pas ici.">Poursuivre</button>
        </div>

        {annonce !== null && (
          <div className="rig-alerte" role="status">
            <span className={`rig-filet-v rig-filet-v--${annonce.refus ? 'alerte' : 'ok'}`}></span>
            <span className="rig-alerte__corps"><span className="rig-alerte__detail">{annonce.texte}</span></span>
          </div>
        )}

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Pagination</Intitule>
          <div className="rig-criteres__actions">
            <button className="rig-bouton rig-bouton--plat" onClick={() => actualiser(Math.max(1, page - 1))}>Precedent</button>{' '}
            <button className="rig-bouton rig-bouton--plat" onClick={() => actualiser(Math.min(lus?.pages ?? 1, page + 1))}>Suivant</button>
          </div>
          <span className="rig-resultats-proc__compte">Page {Math.min(page, lus?.pages ?? 1)} / {lus?.pages ?? 1}</span>
        </div>
      </aside>

      <ListeModerne etiquette="Controles">
        <StockageV3 />
        <EnteteListe titre="Resultats"
                     synthese={<><b>{lus?.lignes.length ?? 0}</b>{' / '}{lus?.total ?? 0}{' résultats · '}<b>{resumeTaille(lus?.sommeOctets ?? 0)}</b></>}
                     filtre={{ valeur: recherche, changer: setRecherche, indication: 'Aller a un controle…' }} />
        <ProvenanceEcran mode={vue?.mode} message={vue?.message} quoi="Contrôles" />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col style={{ width: 56 }} /><col style={{ width: 112 }} /><col style={{ width: 120 }} />
              <col style={{ width: '27%' }} /><col style={{ width: '14%' }} /><col /><col style={{ width: 96 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={visibles.length === 0} />
                <th aria-label="Deplier"></th>
                <th className="rig-lm-droite">Count</th>
                <th>Date d'archivage</th>
                <th>Type</th>
                <th>GuidVidiged</th>
                <th>CD</th>
                <th>Info</th>
                <th className="rig-lm-droite">Taille (Ko)</th>
              </tr>
            </thead>
            <tbody>
              {visibles.map((l) => {
                const estOuverte = ouverte === l.id
                const cle = String(l.id)
                const cochee = selection.estCochee(cle)
                // Un clic sur la ligne fait ce que fait son chevron (conv-3050) : la case et le chevron arretent le leur.
                const deplier = () => setOuverte(estOuverte ? null : l.id)
                return (
                  <Fragment key={l.id}>
                    <tr className={[l.cd === '' ? 'rig-table__ligne--alerte' : '', estOuverte ? 'rig-lm-ouverte' : '', cochee ? 'rig-lm-cochee' : ''].filter(Boolean).join(' ')}
                        onClick={deplier}>
                      <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)} libelle={`Cocher le contrôle ${l.guid}`} />
                      <CelluleChevron ouverte={estOuverte} basculer={deplier} />
                      <td className="rig-lm-droite">{l.rang}</td>
                      <td className="rig-table__mono">{dateHeure(l.dateArchivage)}</td>
                      <td><Pastille teinte={TeintesBase[l.base] ?? 'gris'}>{l.base}</Pastille></td>
                      <td className="rig-table__mono" title={l.guid}>{l.guid}</td>
                      <td>{l.cd === '' ? <PointEtat teinte="rouge">Sans CD</PointEtat> : <PointEtat teinte="vert">{l.cd}</PointEtat>}</td>
                      <td title={l.info}>{l.info}</td>
                      <td className="rig-lm-droite">{nombre(Math.round((l.tailleOctets / 1024) * 100) / 100, 2)}</td>
                    </tr>
                    {estOuverte && (
                      <LigneDetail nom={l.base} precisions={l.guid} fermer={() => setOuverte(null)}
                                   colonnes={NbColonnes} champs={[
                        { libelle: 'Date', valeur: dateHeure(l.date) },
                        { libelle: 'Greffe', valeur: l.greffe },
                        { libelle: 'Identifiant du CD', valeur: String(l.idCd) },
                      ]} />
                    )}
                  </Fragment>
                )
              })}
              {visibles.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">Aucun controle ne repond a ces filtres.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({
                          fichier: 'controle-vidiged-selection.csv',
                          entetes: ['Count', 'Date', 'Date d\'archivage', 'Greffe', 'Type', 'GuidVidiged', 'CD', 'Id CD', 'Info', 'Taille (Ko)'],
                          lignes: () => cochees.map((l) => [
                            String(l.rang), dateHeure(l.date), dateHeure(l.dateArchivage), l.greffe, l.base, l.guid,
                            l.cd || 'Sans CD', String(l.idCd), l.info, nombre(Math.round((l.tailleOctets / 1024) * 100) / 100, 2),
                          ]),
                        })} />

        {lus !== null && lus.enCours.length > 0 && (
          <p className="rig-eg-note" role="note">
            Traitements en cours :{' '}
            {lus.enCours.map((e) => `${e.greffe} / ${e.base} (dernier document ${e.idDernierTraitement ?? '—'})`).join(' · ')}
          </p>
        )}

        <PiedListe>
          <span><b>{visibles.length}</b>{visibles.length > 1 ? ' controles affiches' : ' controle affiche'}</span>
          <span>Sans CD <b>{visibles.filter((l) => l.cd === '').length}</b></span>
          <span>En cours <b>{lus?.enCours.length ?? 0}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

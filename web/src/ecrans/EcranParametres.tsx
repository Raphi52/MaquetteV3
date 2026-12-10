// Ecran PROC_PARAMETRES « Paramètres » : ecran NEUF de la V3 (demande du 09/12/2026 : « ajoute une vue settings » et y mettre le
// choix du scanner, ceux qui ne marcheront pas en rouge avec la raison). Sans ecran a lui dans RIG v2 : l'ancien RIG reglait le
// scanner par defaut dans la fiche de l'agent (UTILISATEUR.UTLST_SCANNER_DEFAUT).
//
// La liste vient du pont (Pont/EcranParametres.cs) : les scanners du greffe (table SCANNER de RIG v2), puis ceux que Windows connait
// sur ce poste et que le greffe ne declare pas. Un scanner qui ne marchera pas -- desactive pour le greffe, muet sur le reseau, en
// panne pour Windows, inconnu de RIG -- est en ROUGE, la raison en entier dessous, et un clic ne le choisit pas. Le scanner choisi
// est une preference de l'agent (AccueilEtat.Scanner) : il le retrouve sur un autre serveur RDS. Il est aussi ecrit dans sa fiche
// RIG v2 (UTLST_SCANNER_DEFAUT) pour la numerisation de RIG v2 ; si elle ne l'a pas pris, la raison s'affiche sous « Votre scanner ».
//
// LES QUATRE ETAPES ET LA RECHERCHE SUR LE RESEAU (demande du 10/12/2026 : « B plus bouton pour lancer un scan des scanners et
// imprimantes »). Chaque scanner porte ses etapes en pastilles -- Réseau, Pilote, Déclaré, Activé : vert franchie, rouge manquante,
// grise non verifiable --, le conseil pour la premiere qui manque, et le geste qui la franchit quand l'ecran le peut : « Tester »
// (relit, un appareil muet) et « Activer » (agent d'Amitel). Le bouton « Rechercher les scanners et imprimantes » parcourt les plages
// d'adresses (proposees par le pont : le reseau de ce poste et celui des scanners du greffe ; modifiables) ; l'ecran relit l'etat
// toutes les 400 ms et montre les appareils au fur et a mesure, avec les memes etapes. « Ajouter par adresse » teste une seule
// adresse et l'ajoute a la liste, meme si ce n'est ni un scanner ni une imprimante.

import { useCallback, useEffect, useRef, useState } from 'react'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { PointEtat } from '../composants/ListeModerne'

export type EtatEtape = 'ok' | 'ko' | 'inconnu'

/** Une etape d'un scanner ou d'une imprimante (Réseau, Pilote, Déclaré, Activé). */
export interface EtapeAppareil {
  nom: string
  etat: EtatEtape
  detail: string
}

export interface ScannerPropose {
  /** Le nom de pilote : celui que l'agent retient. */
  nom: string
  /** Ce qui s'affiche (le libelle du greffe, sinon le nom). */
  libelle: string
  groupe: string
  /** Pourquoi il ne marchera pas ; null s'il est utilisable. */
  motif: string | null
  etapes?: EtapeAppareil[] | null
  /** Le conseil pour la premiere etape qui manque. */
  suite?: string | null
  /** Les gestes proposes : 'tester', 'activer'. */
  gestes?: string[] | null
}

export interface VueParametres {
  scanners: ScannerPropose[]
  /** Le scanner de l'agent : son choix dans la V3, sinon celui que sa fiche RIG v2 tient deja ; vide s'il n'en a aucun. */
  choisi: string
  mode: ModeLecture
  message: string | null
  /** Pourquoi Windows n'a pas rendu les scanners du poste ; null s'il les a rendus. */
  echecPoste: string | null
  /** Les plages d'adresses que la recherche propose (« 172.20.4.0/22, 172.20.5.0/24 »). */
  plages?: string
  /** L'agent peut activer un scanner (agent d'Amitel). */
  peutActiver?: boolean
}

/** Le choix fait (Pont/EcranParametres.cs, ScannerChoisi). */
export interface ScannerChoisi {
  /** Le scanner retenu pour l'agent. */
  choisi: string
  /** Pourquoi sa fiche RIG v2 ne l'a pas pris (la numerisation de RIG v2 garde l'ancien) ; null s'il y est ecrit. */
  rigV2: string | null
}

/** L'activation d'un scanner (Contrats/EcransMain/LectureScanners.cs, ScannerActive). */
export interface ScannerActive {
  active: boolean
  motif: string | null
}

/** Un appareil trouve sur le reseau (Pont/EcranParametres.cs, AppareilPropose). */
export interface AppareilPropose {
  adresse: string
  nomReseau: string | null
  /** 'Scanner' | 'Imprimante' | 'Multifonction' | 'Autre'. */
  sorte: string
  libelle: string
  modele: string | null
  services: string[]
  etapes: EtapeAppareil[]
  suite: string | null
  gestes: string[]
  /** Son nom dans les scanners du greffe, s'il y est (celui qu'« Activer » vise). */
  nomGreffe: string | null
}

/** Ou en est la recherche (Pont/EcranParametres.cs, VueRecherche). */
export interface VueRecherche {
  plages: string
  total: number
  faites: number
  appareils: AppareilPropose[]
  /** Les autres appareils trouves, ni scanners ni imprimantes (postes, serveurs), ecartes de la liste. */
  autres: number
  finie: boolean
  echec: string | null
}

/** L'intervalle de relecture de la recherche en cours. */
export const RELECTURE_MS = 400

/** Les groupes, dans l'ordre ou le pont les rend. */
function parGroupe(scanners: ScannerPropose[]): [string, ScannerPropose[]][] {
  const groupes = new Map<string, ScannerPropose[]>()
  for (const s of scanners) groupes.set(s.groupe, [...(groupes.get(s.groupe) ?? []), s])
  return [...groupes]
}

const TEINTE: Record<EtatEtape, string> = { ok: 'vert', ko: 'rouge', inconnu: 'gris' }
const SIGNE: Record<EtatEtape, string> = { ok: '✓', ko: '✕', inconnu: '?' }

/** Les quatre etapes en pastilles (le detail au survol et pour les lecteurs d'ecran), le conseil, et les gestes. */
function Etapes({ etapes, suite, gestes, enCours, onGeste }: {
  etapes: EtapeAppareil[] | null | undefined
  suite: string | null | undefined
  gestes: string[] | null | undefined
  enCours: boolean
  onGeste: (geste: string) => void
}) {
  if (!etapes || etapes.length === 0) return null
  return (
    <div className="rig-parametres__etapes">
      <ol className="rig-parametres__pastilles" aria-label="Étapes">
        {etapes.map((e) => (
          <li key={e.nom} className={`rig-etape rig-etape--${e.etat} rig-lm-t-${TEINTE[e.etat]}`} title={e.detail}
              aria-label={`${e.nom} : ${e.detail}`}>
            <span aria-hidden="true">{SIGNE[e.etat]}</span>{e.nom}
          </li>
        ))}
      </ol>
      {suite && <span className="rig-parametres__suite">{suite}</span>}
      {(gestes ?? []).length > 0 && (
        <span className="rig-parametres__gestes">
          {(gestes ?? []).map((g) => (
            <button key={g} className="rig-bouton rig-bouton--plat" disabled={enCours} onClick={() => onGeste(g)}>
              {g === 'activer' ? 'Activer' : 'Tester'}
            </button>
          ))}
        </span>
      )}
    </div>
  )
}

export function EcranParametres() {
  // null pendant la lecture : les pings peuvent prendre une seconde et demie, on ne dit pas « aucun scanner » avant.
  const [vue, setVue] = useState<VueParametres | null>(null)
  const [choisi, setChoisi] = useState('')
  // Ce que RIG v2 n'a pas retenu du dernier choix ; null avant tout choix ou quand sa fiche l'a pris.
  const [rigV2, setRigV2] = useState<string | null>(null)
  const [recherche, setRecherche] = useState<VueRecherche | null>(null)
  const [plages, setPlages] = useState('')
  const [adresse, setAdresse] = useState('')
  const [geste, setGeste] = useState<string | null>(null)
  // Ce qu'un geste (Activer, Tester une adresse) n'a pas pu faire ; null sinon.
  const [refus, setRefus] = useState<string | null>(null)
  const plagesTouchees = useRef(false)

  const lire = useCallback(() => {
    setVue(null)
    let perime = false
    void appeler<VueParametres>('EcranParametres.Scanners').then((v) => {
      if (perime) return
      setVue(v)
      setChoisi(v.choisi)
      if (!plagesTouchees.current) setPlages(v.plages ?? '')
    })
    return () => { perime = true }
  }, [])

  useEffect(() => lire(), [lire])

  // La derniere recherche (elle survit a la fermeture de l'ecran), puis sa relecture tant qu'elle tourne.
  useEffect(() => {
    let perime = false
    void appeler<VueRecherche>('EcranParametres.EtatRecherche').then((r) => { if (!perime && r.plages) setRecherche(r) })
    return () => { perime = true }
  }, [])
  const tourne = recherche !== null && !recherche.finie
  useEffect(() => {
    if (!tourne) return
    const minuteur = setInterval(() => {
      void appeler<VueRecherche>('EcranParametres.EtatRecherche').then(setRecherche)
    }, RELECTURE_MS)
    return () => clearInterval(minuteur)
  }, [tourne])

  const choisir = (s: ScannerPropose) => {
    if (s.motif) return
    void appeler<ScannerChoisi>('EcranParametres.ChoisirScanner', s.nom).then((r) => {
      setChoisi(r.choisi)
      setRigV2(r.rigV2)
    })
  }

  const rechercher = () => {
    setRefus(null)
    void appeler<VueRecherche>('EcranParametres.LancerRecherche', plages).then(setRecherche)
  }

  const tester = (cible: string) => {
    if (!cible.trim()) return
    setRefus(null)
    setGeste(cible)
    void appeler<VueRecherche>('EcranParametres.TesterAdresse', cible).then((r) => {
      setGeste(null)
      // Une adresse illisible ne change pas la liste : la raison seule s'affiche.
      if (r.echec) { setRefus(r.echec); return }
      setRecherche(r)
      setAdresse('')
    })
  }

  const activer = (nom: string) => {
    setRefus(null)
    setGeste(nom)
    void appeler<ScannerActive>('EcranParametres.ActiverScanner', nom).then((r) => {
      setGeste(null)
      if (!r.active) { setRefus(r.motif); return }
      lire()
      void appeler<VueRecherche>('EcranParametres.EtatRecherche').then((v) => { if (v.plages || v.appareils.length) setRecherche(v) })
    })
  }

  const scanners = vue?.scanners ?? []
  const utilisables = scanners.filter((s) => !s.motif).length
  const actuel = scanners.find((s) => s.nom === choisi)
  const appareils = recherche?.appareils ?? []

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres">
        <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Paramètres</div>
        <div className="rig-parametres__actuel">
          <span className="rig-saisie-champ__libelle">Votre scanner</span>
          {choisi === ''
            ? <span className="rig-parametres__vide">Aucun scanner choisi</span>
            : (
              <>
                <b className={actuel?.motif ? 'rig-parametres__nom--alerte' : undefined}>{actuel?.libelle ?? choisi}</b>
                {actuel?.motif && <span className="rig-parametres__alerte">{actuel.motif}</span>}
                {vue && !actuel && <span className="rig-parametres__alerte">Introuvable : ni le greffe ni ce poste ne le connaissent plus.</span>}
              </>
            )}
          {rigV2 && <span className="rig-parametres__alerte" role="alert">{rigV2}</span>}
        </div>
        <div className="rig-criteres__bloc rig-parametres__recherche">
          <div className="rig-kicker">Sur le réseau</div>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Plages d'adresses</span>
            <input className="rig-saisie-champ__saisie" value={plages} placeholder="172.20.4.0/22, 172.20.5.10-60"
                   onChange={(e) => { plagesTouchees.current = true; setPlages(e.target.value) }}
                   onKeyDown={(e) => { if (e.key === 'Enter' && !tourne && plages.trim() !== '') rechercher() }} />
          </label>
          <button className="rig-bouton rig-bouton--fort" onClick={rechercher} disabled={tourne || plages.trim() === ''}>
            {tourne ? 'Recherche en cours…' : 'Rechercher les scanners et imprimantes'}
          </button>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Ajouter par adresse</span>
            <span className="rig-parametres__ajout">
              <input className="rig-saisie-champ__saisie" value={adresse} placeholder="172.20.5.27 ou nom"
                     onChange={(e) => setAdresse(e.target.value)}
                     onKeyDown={(e) => { if (e.key === 'Enter') tester(adresse) }} />
              <button className="rig-bouton" onClick={() => tester(adresse)} disabled={geste !== null || adresse.trim() === ''}>Tester</button>
            </span>
          </label>
          {refus && <span className="rig-parametres__alerte" role="alert">{refus}</span>}
          {recherche?.echec && recherche.echec !== refus && <span className="rig-parametres__alerte" role="alert">{recherche.echec}</span>}
        </div>

        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={lire} disabled={vue === null}>Relire la liste</button>
        </div>
      </aside>

      <section className="rig-resultats-proc">
        <div className="rig-resultats-proc__entete">
          <div className="rig-kicker">Scanner</div>
          {vue && <span className="rig-resultats-proc__compte">{scanners.length}{' scanner(s) · '}{utilisables}{' utilisable(s)'}</span>}
        </div>
        <ProvenanceEcran mode={vue?.mode} message={vue?.message} quoi="Scanners" />
        {vue?.echecPoste && (
          <p className="rig-eg-note" role="alert"><PointEtat teinte="rouge">Ce poste</PointEtat>{' '}{vue.echecPoste}</p>
        )}
        <div className="rig-parametres__liste">
          {vue === null
            ? <p className="rig-vide">Recherche des scanners…</p>
            : scanners.length === 0
              ? <p className="rig-vide">Aucun scanner : le greffe n'en déclare pas et Windows n'en connaît aucun sur ce poste.</p>
              : (
                <div role="radiogroup" aria-label="Scanners">
                  {parGroupe(scanners).map(([groupe, liste]) => (
                    <div key={groupe} className="rig-parametres__groupe">
                      <div className="rig-parametres__titre">{groupe}</div>
                      {liste.map((s) => (
                        <div key={`${s.groupe}|${s.nom}`} className="rig-parametres__ligne">
                          <button role="radio" aria-checked={s.nom === choisi}
                                  aria-disabled={s.motif ? true : undefined}
                                  className={'rig-parametres__scanner'
                                             + (s.nom === choisi ? ' rig-parametres__scanner--choisi' : '')
                                             + (s.motif ? ' rig-parametres__scanner--alerte' : '')}
                                  title={s.motif ?? `Choisir ${s.libelle}`}
                                  onClick={() => choisir(s)}>
                            <span className="rig-parametres__temoin" aria-hidden="true"></span>
                            <span className="rig-parametres__textes">
                              <span className="rig-parametres__nom">{s.libelle}</span>
                              {s.libelle !== s.nom && <span className="rig-parametres__detail">{s.nom}</span>}
                              {s.motif && <span className="rig-parametres__alerte">{s.motif}</span>}
                            </span>
                          </button>
                          <Etapes etapes={s.etapes} suite={s.suite} gestes={s.gestes} enCours={geste !== null || vue === null}
                                  onGeste={(g) => (g === 'activer' ? activer(s.nom) : lire())} />
                        </div>
                      ))}
                    </div>
                  ))}
                </div>
              )}

          {recherche && (
            <div className="rig-parametres__groupe rig-parametres__reseau">
              <div className="rig-parametres__titre">
                {'Trouvés sur le réseau'}
                {recherche.plages && <span className="rig-parametres__plages">{` · ${recherche.plages}`}</span>}
              </div>
              {recherche.total > 0 && (
                <div className="rig-parametres__progression">
                  <span className="rig-parametres__barre" role="progressbar" aria-valuemin={0} aria-valuemax={recherche.total}
                        aria-valuenow={recherche.faites} aria-label="Adresses parcourues">
                    <b style={{ width: `${Math.round((recherche.faites / recherche.total) * 100)}%` }} />
                  </span>
                  <span className="rig-parametres__detail">
                    {recherche.finie ? `${recherche.total} adresse(s) parcourue(s)` : `${recherche.faites} / ${recherche.total} adresses`}
                    {` · ${appareils.length} appareil(s)`}
                    {recherche.autres > 0 && ` · ${recherche.autres} autre(s) écarté(s) (postes, serveurs)`}
                  </span>
                </div>
              )}
              {appareils.length === 0
                ? <p className="rig-vide">{recherche.finie ? 'Aucun scanner ni imprimante trouvé sur ces plages.' : 'Recherche en cours…'}</p>
                : appareils.map((a) => (
                  <div key={a.adresse} className="rig-parametres__ligne rig-parametres__appareil">
                    <div className="rig-parametres__textes">
                      <span className="rig-parametres__entete">
                        <span className={`rig-parametres__sorte rig-parametres__sorte--${a.sorte.toLowerCase()}`}>{a.sorte}</span>
                        <span className="rig-parametres__nom">{a.libelle}</span>
                      </span>
                      <span className="rig-parametres__detail">
                        {[a.adresse, a.nomReseau, a.modele !== a.libelle ? a.modele : null, a.services.join(', ')].filter(Boolean).join(' · ')}
                      </span>
                    </div>
                    <Etapes etapes={a.etapes} suite={a.suite} gestes={a.gestes} enCours={geste !== null}
                            onGeste={(g) => (g === 'activer' && a.nomGreffe ? activer(a.nomGreffe) : tester(a.adresse))} />
                  </div>
                ))}
            </div>
          )}
        </div>
      </section>
    </div>
  )
}

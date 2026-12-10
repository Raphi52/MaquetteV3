// Ecran PROC_PARAMETRES « Paramètres » : ecran NEUF de la V3 (demande du 09/12/2026 : « ajoute une vue settings » et y mettre le
// choix du scanner, ceux qui ne marcheront pas en rouge avec la raison). Sans ecran a lui dans RIG v2 : l'ancien RIG reglait le
// scanner par defaut dans la fiche de l'agent (UTILISATEUR.UTLST_SCANNER_DEFAUT).
//
// La liste vient du pont (Pont/EcranParametres.cs) : les scanners du greffe (table SCANNER de RIG v2), puis ceux que Windows connait
// sur ce poste et que le greffe ne declare pas. Un scanner qui ne marchera pas -- desactive pour le greffe, muet sur le reseau, en
// panne pour Windows, inconnu de RIG -- est en ROUGE, la raison en entier dessous, et un clic ne le choisit pas. Le scanner choisi
// est une preference de l'agent (AccueilEtat.Scanner) : il le retrouve sur un autre serveur RDS. Il est aussi ecrit dans sa fiche
// RIG v2 (UTLST_SCANNER_DEFAUT) pour la numerisation de RIG v2 ; si elle ne l'a pas pris, la raison s'affiche sous « Votre scanner ».

import { useCallback, useEffect, useState } from 'react'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { PointEtat } from '../composants/ListeModerne'

export interface ScannerPropose {
  /** Le nom de pilote : celui que l'agent retient. */
  nom: string
  /** Ce qui s'affiche (le libelle du greffe, sinon le nom). */
  libelle: string
  groupe: string
  /** Pourquoi il ne marchera pas ; null s'il est utilisable. */
  motif: string | null
}

export interface VueParametres {
  scanners: ScannerPropose[]
  /** Le scanner de l'agent : son choix dans la V3, sinon celui que sa fiche RIG v2 tient deja ; vide s'il n'en a aucun. */
  choisi: string
  mode: ModeLecture
  message: string | null
  /** Pourquoi Windows n'a pas rendu les scanners du poste ; null s'il les a rendus. */
  echecPoste: string | null
}

/** Le choix fait (Pont/EcranParametres.cs, ScannerChoisi). */
export interface ScannerChoisi {
  /** Le scanner retenu pour l'agent. */
  choisi: string
  /** Pourquoi sa fiche RIG v2 ne l'a pas pris (la numerisation de RIG v2 garde l'ancien) ; null s'il y est ecrit. */
  rigV2: string | null
}

/** Les groupes, dans l'ordre ou le pont les rend. */
function parGroupe(scanners: ScannerPropose[]): [string, ScannerPropose[]][] {
  const groupes = new Map<string, ScannerPropose[]>()
  for (const s of scanners) groupes.set(s.groupe, [...(groupes.get(s.groupe) ?? []), s])
  return [...groupes]
}

export function EcranParametres() {
  // null pendant la lecture : les pings peuvent prendre une seconde et demie, on ne dit pas « aucun scanner » avant.
  const [vue, setVue] = useState<VueParametres | null>(null)
  const [choisi, setChoisi] = useState('')
  // Ce que RIG v2 n'a pas retenu du dernier choix ; null avant tout choix ou quand sa fiche l'a pris.
  const [rigV2, setRigV2] = useState<string | null>(null)

  const lire = useCallback(() => {
    setVue(null)
    let perime = false
    void appeler<VueParametres>('EcranParametres.Scanners').then((v) => {
      if (perime) return
      setVue(v)
      setChoisi(v.choisi)
    })
    return () => { perime = true }
  }, [])

  useEffect(() => lire(), [lire])

  const choisir = (s: ScannerPropose) => {
    if (s.motif) return
    void appeler<ScannerChoisi>('EcranParametres.ChoisirScanner', s.nom).then((r) => {
      setChoisi(r.choisi)
      setRigV2(r.rigV2)
    })
  }

  const scanners = vue?.scanners ?? []
  const utilisables = scanners.filter((s) => !s.motif).length
  const actuel = scanners.find((s) => s.nom === choisi)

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
        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={lire} disabled={vue === null}>Chercher à nouveau</button>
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
        {vue === null
          ? <p className="rig-vide">Recherche des scanners…</p>
          : scanners.length === 0
            ? <p className="rig-vide">Aucun scanner : le greffe n'en déclare pas et Windows n'en connaît aucun sur ce poste.</p>
            : (
              <div className="rig-parametres__liste" role="radiogroup" aria-label="Scanners">
                {parGroupe(scanners).map(([groupe, liste]) => (
                  <div key={groupe} className="rig-parametres__groupe">
                    <div className="rig-parametres__titre">{groupe}</div>
                    {liste.map((s) => (
                      <button key={`${s.groupe}|${s.nom}`} role="radio" aria-checked={s.nom === choisi}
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
                    ))}
                  </div>
                ))}
              </div>
            )}
      </section>
    </div>
  )
}

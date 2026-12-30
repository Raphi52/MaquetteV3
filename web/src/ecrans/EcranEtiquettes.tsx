// Ecran PROC_RETIQ1 « Étiquettes des déclarations » : ecran NEUF de la V3 (TRA-014, plan-78e3a1ea lot 37, 22/12/2026 ; mode d'emploi :
// docs/reconstruction/transverse-courriers.md). Le processus RETIQ1 de RIG v2 (« Edition des étiquettes des inscriptions du RCS », menu RCS,
// « Administration du RCS ») : un jour, puis une etiquette par inscription au RCS de ce jour.
//
// A GAUCHE, le jour des formalites et le bouton « Éditer les étiquettes » -- GRISE, le motif du serveur en infobulle, quand l'agent n'a pas
// la fonction RETIQ1 (le clic dit alors ce motif, sans rien demander). A DROITE, la planche PDF que le serveur produit, ouverte dans la zone
// document de la visionneuse (VisionneuseDocument, lot 12), ou le refus du serveur (« Aucun élément trouvé », droit). Rien n'est ecrit.
//
// Le jour TAPE survit a la fermeture du programme (useBrouillon, 22/12/2026) ; le jour propose n'en est pas un, la planche editee le finit.
//
// Le SERVEUR decide de tout (Pont/EcranEtiquettes.cs, route RoutesCourriers.Etiquettes) : aucune regle n'est recopiee ici.

import { useEffect, useState } from 'react'
import { useBrouillon, useFinDeSaisie } from '../brouillons'
import { appeler } from '../pont'
import { EnteteListe, ListeModerne } from '../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { VisionneuseDocument, type DocumentVisionneuse } from '../plan/Visionneuse'
import { Annonce, type CompteRendu } from './formes/commun'
import { avecChamp, useSaisieDepliee } from './guichet/saisie'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

/** L'ecran ouvert (Pont/EcranEtiquettes.cs, VueEtiquettes) : le jour propose et, sans la fonction RETIQ1, le refus du serveur. */
export interface VueEtiquettes { mode: ModeLecture; message: string | null; jour: string; refus: string | null }

/** La planche produite (Contrats/Socle/Courriers.cs, PlancheEtiquettes) : le PDF en base64. */
export interface PlancheEtiquettesVue { fichier: string; pdf: string; etiquettes: number; pages: number }

/** Une planche demandee (PlancheLue) : « serveur » (la planche est la), « refuse » (droit), « rejete » (refus de RIG v2), panne... */
export interface PlancheLueVue { mode: ModeLecture | 'rejete'; message: string | null; planche: PlancheEtiquettesVue | null }

const nombre = (n: number) => (n === 1 ? '1 étiquette' : `${n} étiquettes`)
const enClair = (jour: string) => jour.split('-').reverse().join('/')

export function EcranEtiquettes() {
  const [vue, setVue] = useState<VueEtiquettes | null>(null)
  const [saisie, setSaisie] = useBrouillon<{ jour?: string }>('jour des formalités', {}, { resteApresEcriture: true })
  const jour = saisie.jour ?? vue?.jour ?? ''
  useSaisieDepliee(Object.keys(saisie).length > 0)
  const finir = useFinDeSaisie()
  const [envoi, setEnvoi] = useState(false)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [planche, setPlanche] = useState<{ document: DocumentVisionneuse, etiquettes: number, jour: string } | null>(null)

  useEffect(() => {
    let perime = false
    void appeler<VueEtiquettes>('EcranEtiquettes.Lire').then((v) => {
      if (perime) return
      setVue(v)
    })
    return () => { perime = true }
  }, [])

  const refus = vue?.refus ?? null

  /** « Éditer les étiquettes » : la planche du jour, ou ce que le serveur en dit. Grise, le bouton dit son refus sans rien demander. */
  async function editer() {
    if (refus) { setAnnonce({ refus }); return }
    setEnvoi(true)
    setAnnonce(null)
    try {
      const r = await appeler<PlancheLueVue>('EcranEtiquettes.Editer', jour)
      if (r.planche) {
        const p = r.planche
        finir()
        setPlanche({ document: { titre: p.fichier, origine: `${nombre(p.etiquettes)} · RETIQ1`, type: 'application/pdf', contenu: p.pdf, pages: p.pages },
                     etiquettes: p.etiquettes, jour })
        setAnnonce(`${nombre(p.etiquettes)} sur ${p.pages} page(s) pour les déclarations du ${enClair(jour)} ; rien n'est écrit dans la base du greffe.`)
      } else {
        setPlanche(null)
        setAnnonce({ refus: r.message ?? 'Le serveur de RIG n\'a pas rendu la planche.' })
        // Refuse par le serveur (403) : le bouton se grise avec son motif.
        if (r.mode === 'refuse' && r.message) { const motif = r.message; setVue((v) => v && { ...v, refus: motif }) }
      }
    } catch {
      setAnnonce({ refus: 'Le pont n\'a pas répondu : aucune planche.' })
    } finally {
      setEnvoi(false)
    }
  }

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">
      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Étiquettes des déclarations</Intitule>
        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Jour des formalités</span>
          <input className="rig-saisie-champ__saisie" type="date" aria-label="Jour des formalités" value={jour}
                 onChange={(e) => setSaisie((avant) => avecChamp(avant, 'jour', e.target.value, vue?.jour ?? ''))} onKeyDown={(e) => { if (e.key === 'Enter' && jour) void editer() }} />
        </label>
      </aside>

      <ListeModerne etiquette="Étiquettes des déclarations">
        <EnteteListe titre="Planche d'étiquettes"
                     synthese={planche ? <>{nombre(planche.etiquettes)}{' · déclarations du '}{enClair(planche.jour)}</> : 'aucune planche éditée'} />
        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Étiquettes" />}
        {/* Le geste, dans la zone principale : la liste replie le panneau des criteres derriere « Filtres » (le jour y reste, en puce). */}
        <div className="rig-panneau rig-cadre-blocs"><Mosaique><Bloc titre="Éditer les étiquettes" teinte="orange" large>
          <div className="rig-cadre-gestes">
          <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi || jour === ''}
                  title={refus ?? 'Une étiquette par inscription au RCS de ce jour'}
                  {...(refus ? { 'aria-disabled': 'true' as const, style: { opacity: 0.5 } } : {})}
                  onClick={() => void editer()}>
            Éditer les étiquettes
          </button>
          <span>{jour ? <>{'Déclarations inscrites au RCS le '}<b>{enClair(jour)}</b></> : 'Choisissez le jour des formalités.'}</span>
          <span className="rig-eg-note" role="note">
            Une étiquette par inscription : chrono, date, type d'inscription, dénomination, gestion et SIREN.
          </span>
          </div>
        </Bloc></Mosaique></div>
        <Annonce texte={annonce} />
        {planche ? (
          <section aria-label="Visionneuse" style={{ height: 'min(70vh, 640px)', minHeight: 320, marginTop: 'var(--rig-esp-3)' }}>
            <VisionneuseDocument document={planche.document} fermer={() => setPlanche(null)} />
          </section>
        ) : (
          <p className="rig-eg-note" role="note">Choisissez le jour des formalités, puis « Éditer les étiquettes » : la planche s'ouvre ici.</p>
        )}
      </ListeModerne>
    </div>
  )
}

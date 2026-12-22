// La page de planche-fonds.mjs --page planche-courriers.html : le VRAI écran « Modèles de courriers », dans son cadre de procédure, sur les
// vraies lettres du greffe (conv-3082). ?theme=, &icones=, &panneaux= : l'apparence que ThemeRig pose dans l'application.
//
// Le C# (Pont/EcranModelesCourriers.cs) est remplacé par les mêmes routes du serveur, que Vite relaie (--serveur). RIEN NE S'ÉCRIT : un
// enregistrement est noté dans window.enregistres et répondu ici, sans partir ; l'aperçu PDF, que fabrique la fenêtre, est seulement noté.

import { createRoot } from 'react-dom/client'
import { ThemeRig } from '../src/composants/ThemeRig'
import { StyleDessinsBarre } from '../src/ecrans/commandesWeb/Illustrations'
import { Procedure } from '../src/plan/Procedure'
import type { MatierePanneaux } from '../src/accueil/types'
import { proc } from '../src/test/plan'

const demande = new URLSearchParams(location.search), enregistres: unknown[] = [], pdfs: unknown[] = []
Object.assign(window, { enregistres, pdfs, prete: false })

const routes = '/socle/greffes/3801/modeles-courriers'
const lire = async (chemin: string, envoi?: unknown) => {
  const r = await fetch(routes + chemin, envoi === undefined ? {} : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(envoi) })
  if (!r.ok) throw new Error(`${r.status} ${chemin}`)
  return r.json() as Promise<unknown>
}
const code = (c: unknown) => `code=${encodeURIComponent(String(c))}`
const reponses: Record<string, (...args: unknown[]) => unknown> = {
  'EcranModelesCourriers.Ouvrir': async () => ({ mode: 'serveur', message: null, modeles: await lire('') }),
  'EcranModelesCourriers.Modele': async (c, version) => ({ message: null, modele: await lire(`/modele?${code(c)}${version === null ? '' : `&version=${version}`}`) }),
  'EcranModelesCourriers.Passages': (c) => lire(`/passages?${code(c)}`),
  'EcranModelesCourriers.Remplir': async (c, corps, editions) => ({ message: null, lettres: await lire('/remplissage', { code: c, corps, editions }) }),
  'EcranModelesCourriers.Enregistrer': (saisie) => { enregistres.push(saisie); return { ok: false, message: 'Planche : rien n’est enregistré.', version: null } },
  'EcranModelesCourriers.Pdf': (nom) => { pdfs.push(nom); return null },
}
const ecouteurs = new Set<(e: { data: unknown }) => void>()
const repondre = (data: unknown) => { for (const e of ecouteurs) e({ data }) }
Object.assign(window, { chrome: { webview: {
  postMessage: ({ appel, nom, args }: { appel: number, nom: string, args: unknown[] }) => {
    void (async () => reponses[nom]?.(...args) ?? null)().then((valeur) => repondre({ reponse: appel, valeur }), (e: unknown) => repondre({ reponse: appel, erreur: String(e) }))
  },
  addEventListener: (_: string, e: (m: { data: unknown }) => void) => { ecouteurs.add(e) },
  removeEventListener: (_: string, e: (m: { data: unknown }) => void) => { ecouteurs.delete(e) },
} } })

// Prête : la lettre est remplie et chaque objet est peint aux couleurs du thème.
const veille = window.setInterval(() => {
  const images = [...document.querySelectorAll<HTMLImageElement>('.rig-proc img')]
  if (!document.querySelector('[data-testid=feuille]')?.shadowRoot?.querySelector('.rv-corps p') || !images.every((i) => i.complete && i.style.visibility !== 'hidden')) return
  window.clearInterval(veille)
  Object.assign(window, { prete: true })
}, 100)

createRoot(document.getElementById('app')!).render(<>
  <ThemeRig theme={demande.get('theme') ?? 'clair'} panneaux={(demande.get('panneaux') ?? 'theme') as MatierePanneaux} icones={demande.get('icones') ?? 'relief'} />
  <StyleDessinsBarre />
  {/* La place de la barre du haut (Jarvitel et les onglets) : 86 px, comme dans la fenêtre. */}
  <style>{'html{--rig-bandeau-h:86px!important}body{margin:0;background:var(--rig-fond);font-family:var(--rig-font)}'}</style>
  <Procedure proc={proc({ code: 'PROC_MODELES_COURRIERS' })} plan={() => undefined} />
</>)

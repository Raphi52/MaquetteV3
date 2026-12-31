// La page de planche-fonds.mjs : ?theme=<code>, et &accueil pour le vrai accueil par-dessus (&reglages : panneau ouvert).
// Chaque famille porte plusieurs états : c'est là que les couleurs d'un thème se jugent. &vue=<adresse> : la vue que
// l'application envoie (NouvelAccueilCheck.exe --vue, ou une session réelle) au lieu de l'exemple.
// Les gestes remontés au C# sont gardés dans window.gestes : planche-fonds.mjs --gestes les vérifie.

import { createRoot } from 'react-dom/client'
import { Accueil } from '../src/composants/Accueil'
import { FondTheme } from '../src/accueil/FondTheme'
import { LETTRE_MAX } from '../src/composants/ThemeRig'
import { FONDS } from '../src/accueil/fond/themes'
import { nouvelAccueil, panneauTuiles, vuePlan } from '../src/test/accueil'
import type { GesteIle, MatierePanneaux, VuePlanAccueil } from '../src/accueil/types'

const demande = new URLSearchParams(location.search), theme = demande.get('theme') ?? 'clair', gestes: GesteIle[] = []
Object.assign(window, { gestes })
const remonter = (g: GesteIle) => { gestes.push(g) }, adresse = demande.get('vue')
const reelle = adresse ? (await (await fetch(adresse)).json() as { accueil: VuePlanAccueil }).accueil : null
document.documentElement.setAttribute('data-rig-theme', theme)
// Le reste de l'apparence, que ThemeRig pose dans l'application : --panneaux et --icones, sinon la vue reelle, sinon ceux d'un agent neuf.
// Sans la matiere des panneaux, la popup restait blanche ici et sombre dans l'application (conv-3324).
const panneaux = (demande.get('panneaux') ?? reelle?.nouveau?.panneaux ?? 'theme') as MatierePanneaux, icones = demande.get('icones') ?? reelle?.nouveau?.icones ?? 'or'
Object.assign(document.documentElement.dataset, { rigPanneaux: panneaux, rigIcones: icones })
// --textes et --dessins : les deux tailles, en pour cent (ThemeRig pose celle des textes sur la page).
const tailles = { tailleTextes: Number(demande.get('textes') ?? 100), tailleIcones: Number(demande.get('dessins') ?? 100) }
if (tailles.tailleTextes !== 100) { document.documentElement.dataset.rigTextes = String(tailles.tailleTextes); document.documentElement.style.setProperty('--rig-textes', String(Math.min(LETTRE_MAX, tailles.tailleTextes / 100))) }

const attente = (nom: string, nombre: number, gravite: number) => ({ id: nom, nom, nombre, gravite })
const familles = [
  { code: 'arrivees', nom: 'Arrivées', attentes: [attente('IMR à numériser', 66, 1), attente('DAS à numériser', 22, 2)] },
  { code: 'dca', nom: 'DCA', attentes: [attente('Régularisations', 22, 2), attente('Comptes à déposer', 12, 1), attente('Relances hors délai', 4, 3)] },
  { code: 'corrections', nom: 'Corrections', attentes: [attente('Rejets Kbis', 6, 3), attente('Adresses', 9, 2)] },
  { code: 'actes', nom: 'Actes et statuts', attentes: [attente('Statuts à lire', 31, 1)] },
  { code: 'audiences', nom: 'Audiences', attentes: [attente('Renvois', 8, 2), attente('Rôles à éditer', 3, 1)] },
  { code: 'injonctions', nom: 'Injonctions de payer', attentes: [attente('Ordonnances', 17, 1), attente('Oppositions', 5, 3)] },
  { code: 'radiations', nom: 'Radiations', attentes: [attente('Radiations d\'office', 14, 2)] },
  { code: 'facturation', nom: 'Facturation', attentes: [attente('Avoirs', 2, 1), attente('Impayés', 11, 2)] },
]

function Page() {
  if (!demande.has('accueil')) return <div style={{ position: 'fixed', inset: 0, isolation: 'isolate' }}><FondTheme theme={theme} visible /></div>
  const vue = reelle ?? vuePlan({ nouveau: nouvelAccueil({ familles }) })
  if (vue.nouveau) Object.assign(vue.nouveau, { panneaux, icones, ...tailles })
  if (reelle) reelle.entete.panneauOuvert = demande.has('reglages')
  else if (demande.has('reglages')) {
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles({ theme, themes: Object.keys(FONDS).map((code) => ({ code, libelle: code })) })
  }
  return <div style={{ position: 'fixed', inset: 0, display: 'flex' }}><Accueil vue={vue} geste={remonter} theme={theme} ecranScanners="code-scanners" /></div>
}

createRoot(document.getElementById('app')!).render(<Page />)

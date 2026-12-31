// La page de planche-enveloppes.mjs : le vrai panneau des éditions (EditionsDossier) sous un faux entête de dossier. Les gestes s'y
// appliquent comme dans le C# (Pont/PlanTravailEditions.cs), Envoyer réussit, et window.gestes garde ce que le panneau a demandé.
// ?theme=<code>, ?icones= et ?panneaux= (l'apparence que ThemeRig pose dans l'application), ?foule pour vingt-quatre destinataires, ?plat pour un poste sans WebGL, ?tableau pour partir du tableau.

import { useState } from 'react'
import { createRoot } from 'react-dom/client'
import { ThemeRig } from '../src/composants/ThemeRig'
import { EditionsDossier } from '../src/plan/Editions'
import type { MatierePanneaux } from '../src/accueil/types'
import type { DetailEdition, EditionErreur, LigneEdition, ModeEnvoi } from '../src/plan/types'

const demande = new URLSearchParams(location.search), gestes: unknown[] = []
Object.assign(window, { gestes })
if (demande.has('plat')) Object.assign(window, { WebGL2RenderingContext: undefined })

sessionStorage.setItem('rig-editions-enveloppes', demande.has('tableau') ? 'non' : 'oui')

const SUITE = ' : 1 LIR - 10/09/2026 (EP n 16)', SANS_MODELE = "L'envoi par courriel nécessite le type de message à envoyer : choisissez son modèle."
const PRISE = 'Derniere Prise (LJI - LIQ - Coffre)', TRESOR = 'Publicite Tresorerie Generale (ouverture)', RCS = 'Publicite RCS (ouverture)', BODACC = 'Duplicata BODACC'
interface Choix { coffre?: string, courriel?: string, modele?: string, mode?: ModeEnvoi, papier?: boolean, fixe?: string }
function lignes(destinataire: string, adresse: string, documents: string[], { coffre = '', courriel = '', modele = '', mode = 'simple', papier = true, fixe }: Choix = {}): LigneEdition[] {
  const detail: DetailEdition = {
    designation: destinataire.replace(/ \([^)]*\)$/, ''), attentionDe: '', adressePostale: adresse, typePapier: 'NORMAL', telephone: '', siren: '', natureCoffreFort: '',
    coffreFort: coffre, natureTribunalDigital: '', tribunalDigital: 'Pas de tribunal', erreurTribunalDigital: '', courriel, conserverPjOrigine: false, observation: '', modeleCourriel: modele,
  }
  return documents.map((nomDocument) => ({
    destinataire, nomDocument, agrafage: false, coffreFort: coffre !== '', tribunalDigital: false, envoiParMail: courriel !== '', exemplaires: 1, imprimer: papier,
    imprimante: '\\\\srv-print\\GREFFE-01', fileImprimante: '', affAvantImpression: false, rectoVerso: false, fileDifferee: 'Production (PS)', impressionSupplementaire: false,
    niveau: 2, estGroupe: false, detail, nouvelle: false, retiree: false, nonSupprimable: fixe ?? null, modeEnvoi: mode,
  }))
}
const groupe = (libelle: string): LigneEdition => ({ ...lignes(libelle, '', [''])[0]!, estGroupe: true, imprimer: false, detail: null })
const depart: LigneEdition[] = demande.has('foule')
  ? Array.from({ length: 24 }, (_, i) => lignes(`Creancier numero ${i + 1} (Creancier)`, `${i + 1} rue des Lilas\n38000 GRENOBLE`, i % 5 ? [PRISE + SUITE] : Array.from({ length: 9 }, (_x, n) => `Avis numero ${n + 1}${SUITE}`))).flat()
  : [
      groupe('Processus : MPC'), groupe('004151 TRANSNORD SA'),
      ...lignes('Me SERRANO Philippe (Liquidateur judiciaire LSD)', 'Mandataire judiciaire\n12 rue de la Republique', [PRISE, RCS, TRESOR, BODACC].map((d) => d + SUITE), { coffre: '3801_MANDATAIRE', courriel: 'serrano@mandataire.fr', modele: 'Jugement', mode: 'lrar' }),
      ...lignes('Monsieur le Procureur Guillaume GEORGES (Procureur)', 'Parquet du tribunal judiciaire\nPlace Firmin Gautier', ['Publicite Procureur (LJI - Coffre)', PRISE, RCS].map((d) => d + SUITE), { coffre: '3801_PARQUET', courriel: 'parquet@justice.fr', modele: 'Jugement', mode: 'lr' }),
      ...lignes('Mme SIVERA Brigitte (Juge commissaire titulaire)', 'Tribunal de commerce', ['Information par mail du JC - Amiel' + SUITE], { courriel: 'b.sivera@greffe.fr', modele: 'Info JC ouverture PC', papier: false }),
      ...lignes('Monsieur le Directeur Departemental des Finances Publiques (Tresor public general)', 'Pole de la gestion fiscale\n9 Boulevard Joseph Vallier BP 1629', [TRESOR + SUITE], { coffre: '3801_GRENOBLE_DDFIP', fixe: "Déjà émise : RIG v2 ne la supprime plus." }),
      ...lignes('OFFICE SPECIAL DE PUBLICITE (Bodacc)', "Direction de l'information legale\n26 rue Desaix", [BODACC + SUITE]),
      groupe('Facture du dossier'), ...lignes('TRANSNORD SA', '12 rue des Lilas\n38000 GRENOBLE', ['Facture : TRANSNORD SA'], { courriel: 'compta@amitel.fr' }),
    ]

function Page() {
  const [editions, poser] = useState(depart), [envois, compter] = useState(0), [avis, dire] = useState<string | null>(null), [replie, plier] = useState(false)
  const erreurs: EditionErreur[] = editions.flatMap((e, ligne) => !e.estGroupe && !e.retiree && e.envoiParMail && !e.detail?.modeleCourriel ? [{ ligne, canal: 'mel', message: SANS_MODELE }] : [])
  const plan = (nom: string, valeur?: unknown) => {
    gestes.push([nom, valeur ?? null])
    const g = (valeur ?? {}) as { ligne?: number, mode?: ModeEnvoi, modele?: string }
    const changer = (x: (e: LigneEdition) => LigneEdition) => { dire(null); poser((l) => l.map((e, i) => i === g.ligne ? x(e) : e)) }
    if (nom === 'editionSupprimer') changer((e) => ({ ...e, retiree: true }))
    else if (nom === 'editionRetablir') changer((e) => ({ ...e, retiree: false }))
    else if (nom === 'editionModifier' && g.mode) changer((e) => ({ ...e, modeEnvoi: g.mode! }))
    else if (nom === 'editionModifier' && g.modele) changer((e) => ({ ...e, detail: { ...e.detail!, modeleCourriel: g.modele! } }))
    else if (nom === 'editionsValider') { dire('2 éditions modifiées, 1 édition retirée.'); compter((n) => n + 1) }
    else if (nom === 'editionsReplier' || nom === 'editionsDeplier') plier(nom === 'editionsReplier')
  }
  return (
    <div className="rig-vged" style={{ inset: 0 }}>
      <div className="rig-vged__entete" style={{ height: 64 }}><b>004151</b>&nbsp;TRANSNORD SA</div>
      <div className="rig-vged__corps">La vue du dossier</div>
      <EditionsDossier editions={editions} erreurs={erreurs} replie={replie} hauteur={420} avis={avis} envois={envois} affaire={{ numero: '004151', objet: 'TRANSNORD SA' }} plan={plan}
                       suggestions={{ imp: [], cof: [], mel: [], trib: [], catalogue: { imp: [], cof: [] }, modeles: [{ valeur: 'Jugement', detail: 'Notification de jugement' }, { valeur: 'Facture', detail: 'Facture' }] }} />
    </div>
  )
}
createRoot(document.getElementById('app')!).render(<>
  <ThemeRig theme={demande.get('theme') ?? 'clair'} panneaux={(demande.get('panneaux') ?? 'theme') as MatierePanneaux} icones={demande.get('icones') ?? 'or'} />
  <Page />
</>)

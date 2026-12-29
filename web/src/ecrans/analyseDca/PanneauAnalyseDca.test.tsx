// LE PANNEAU « ANALYSE DU DÉPÔT » (plan-d1e0a60a, lot 5) : ce que le greffier lit et fait sous l'etape « Pièces jointes » d'un DCA
// dematerialise. Le faux pont joue le C# (Pont/AnalyseDca.cs) ; les formes sont celles du serveur (Contrats/Socle/AnalyseDepots.cs).
// Exige : la synthese et « analysé le … par la version … » ou « périmée » ; les controles groupes par theme, « Non conforme » et « Je ne
// sais pas » d'abord ; verdict, valeur trouvee et attendue, source (champ de base, ou piece + page + phrase) ; l'avis par controle ;
// « Analyse impossible : raison » ; « Lancer l'analyse » / « Relancer » ; « Réclamer avec ces motifs » qui PREREMPLIT l'etape
// « Réclamation ou refus » sans rien enregistrer ; et, jumeau, aucun panneau hors du DCA dematerialise.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor, within } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { auRepos, lireDepot, lireRegles } from '../../test/feuille'
import {
  Dca, PanneauAnalyseDca, fluxVise, groupes, isoDe, quand, type AnalyseDuFlux, type AnalyseEnregistree, type FluxDcaDuDossier, type FluxDuDossier,
  type ResultatControle, type VueAnalyseDca,
} from './PanneauAnalyseDca'

afterEach(() => { cleanup(); retirerFauxPont() })

const champBase = (champ: string) => ({ champ, piece: null, page: null, phrase: null })
const piece = (p: string, page: number, phrase: string) => ({ champ: null, piece: p, page, phrase })

const resultats: ResultatControle[] = [
  { id: 'verification_siren', libelle: 'SIREN', theme: 'Contrôle dossier', verdict: 'Conforme', etage: 1, motifReclamation: null,
    raison: 'le SIREN est le même dans le flux, le JSON INPI et le dossier RCS',
    preuve: { trouve: '930538426', deTrouve: champBase('v2.DEMAT_DCA.DMTDCA_CODE_IDENTIFIANT (flux 89220)'), attendu: '930538426',
              dAttendu: champBase('rec.DossierRcs.Siren (dossier 2024B01668)') } },
  { id: 'presence_bilan_actif', libelle: 'Présence du bilan actif', theme: 'Cohérence des pièces', verdict: 'Conforme', etage: 1,
    motifReclamation: null, raison: 'bilan actif repéré',
    preuve: { trouve: 'bilan actif', deTrouve: { ...piece('1-Bilan Complet.pdf', 2, 'BILAN - ACTIF'), lecture: 'lue par reconnaissance de texte (confiance 91 %)' },
              attendu: 'le bilan actif',
              dAttendu: champBase('v2.DEMAT_DCA.DMTDCA_NOM_FICHIER (flux 89220)') } },
  { id: 'presence_annexes', libelle: 'Présence des annexes', theme: 'Cohérence des pièces', verdict: 'NonConforme', etage: 1,
    motifReclamation: 'les annexes des comptes annuels sont absentes', raison: 'aucune page d’annexe',
    preuve: { trouve: 'aucune annexe', deTrouve: piece('1-Bilan Complet.pdf', 1, 'Comptes annuels 2025'), attendu: 'les annexes',
              dAttendu: champBase('JSON INPI du flux 89220 : dispenseAnnexes') } },
  { id: 'signature_dirigeant', libelle: 'Signature du dirigeant', theme: 'Signature', verdict: 'JeNeSaisPas', etage: 2,
    motifReclamation: null, raison: 'lecture IA non branchée', preuve: null },
  { id: 'presence_declaration_confidentialite', libelle: 'Présence de la déclaration de confidentialité', theme: 'Confidentialité',
    verdict: 'SansObjet', etage: 1, motifReclamation: null, raison: 'aucune confidentialité demandée',
    preuve: { trouve: 'aucune confidentialité demandée', deTrouve: champBase('JSON INPI du flux 89220 : niveauConfidentialite'),
              attendu: 'non exigée', dAttendu: champBase('JSON INPI du flux 89220 : niveauConfidentialite') } },
  { id: 'bilan_lisible', libelle: 'Pièces lisibles', theme: 'Cohérence des pièces', verdict: 'JeNeSaisPas', etage: 1, motifReclamation: null,
    raison: 'page 3 illisible', preuve: null },
]

const analyse = (champs: Partial<AnalyseEnregistree> = {}): AnalyseEnregistree => ({
  id: 45, idFlux: 89220, versionMoteur: 'dca-1.0.0', etat: 'Finie', raison: null, synthese: 'AReclamer',
  texteReclamation: 'Madame, Monsieur,\n- les annexes des comptes annuels sont absentes', resultats, lanceePar: 'arthur.lepley',
  debutLe: '2026-12-18T01:26:58', finLe: '2026-12-18T01:27:05', perimee: false, raisonPerimee: null, avis: [], ...champs,
})
const serveur = <T,>(valeur: T): VueAnalyseDca<T> => ({ mode: 'serveur', message: null, valeur })
const fluxDuDossier: FluxDuDossier = {
  numeroGestion: '2024B01668',
  flux: [
    { idFlux: 91000, idDemande: 7100000, etatDemande: 'Q', origine: 'INPI_DCA', cloture: '2026-12-31', recuLe: '2027-03-02T10:00:00' },
    { idFlux: 89220, idDemande: 7080016, etatDemande: 'Q', origine: 'INPI_DCA', cloture: '2025-12-31', recuLe: '2026-12-02T09:12:00' },
  ],
}
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!

function panneau(pont: Record<string, (...a: unknown[]) => unknown>, cloture = '31/12/2025') {
  const p = installerFauxPont({ 'AnalyseDca.Flux': () => serveur(fluxDuDossier), ...pont })
  const reclamer = vi.fn()
  const r = render(<PanneauAnalyseDca dossier="2024B01668" cloture={cloture} reclamer={reclamer} />)
  return { ...r, pont: p, reclamer }
}

describe('les règles de lecture du panneau', () => {
  it('groupe par thème (pièces, signature, confidentialité, cohérence), « Non conforme » et « Je ne sais pas » d’abord', () => {
    const g = groupes(resultats)
    expect(g.map((x) => x.theme)).toEqual(['Cohérence des pièces', 'Signature', 'Confidentialité', 'Contrôle dossier'])
    expect(g[0]!.controles.map((r) => r.verdict)).toEqual(['NonConforme', 'JeNeSaisPas', 'Conforme'])
  })
  it('lit les dates du serveur sans changer de fuseau, et la clôture saisie dans les deux formats', () => {
    expect(quand('2026-12-18T01:27:05.123')).toBe('18/12/2026 à 01:27')
    expect(isoDe('31/12/2025')).toBe('2025-12-31')
    expect(isoDe('2025-12-31')).toBe('2025-12-31')
    expect(isoDe('clôture')).toBe('')
  })
})

describe('le panneau sur une analyse finie', () => {
  it('choisit le flux de la clôture saisie et montre la synthèse, la date, la version, les verdicts et les preuves avec la page', async () => {
    const { container, pont } = panneau({ 'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse() }) })
    await waitFor(() => expect(container.textContent).toContain('À réclamer'))
    expect(pont.appels.mock.calls.find((x) => x[0] === 'AnalyseDca.Flux')).toEqual(['AnalyseDca.Flux', '2024B01668'])
    expect(pont.appels.mock.calls.find((x) => x[0] === 'AnalyseDca.Lire')).toEqual(['AnalyseDca.Lire', 89220])
    expect(container.querySelector<HTMLSelectElement>('[aria-label="Flux analysé"]')!.value).toBe('89220')
    expect(container.textContent).toContain('analysé le 18/12/2026 à 01:27 par la version dca-1.0.0')
    expect(container.textContent).toContain('6 contrôles : 1 non conforme(s) · 2 je ne sais pas · 2 conforme(s) · 1 sans objet')

    const themes = [...container.querySelectorAll('.rig-adca__titre-theme')].map((h) => h.textContent)
    expect(themes).toEqual(['Cohérence des pièces', 'Signature', 'Confidentialité', 'Contrôle dossier'])
    const pieces = container.querySelector<HTMLElement>('[aria-label="Contrôles : Cohérence des pièces"]')!
    const verdicts = [...pieces.querySelectorAll('.rig-adca__controle')].map((li) => li.querySelector('.rig-lm-etat')!.textContent)
    expect(verdicts).toEqual(['Non conforme', 'Je ne sais pas', 'Conforme'])

    const annexes = [...pieces.querySelectorAll<HTMLElement>('.rig-adca__controle')][0]!
    expect(annexes.textContent).toContain('Trouvéaucune annexe — pièce « 1-Bilan Complet.pdf », page 1 : Comptes annuels 2025')
    expect(annexes.querySelector('q')!.textContent).toBe('Comptes annuels 2025')
    // Une page scannee lue par reconnaissance de texte (lot 7) : la preuve le dit, a cote de la page.
    const actif = [...pieces.querySelectorAll<HTMLElement>('.rig-adca__controle')][2]!
    expect(actif.textContent).toContain('pièce « 1-Bilan Complet.pdf », page 2, lue par reconnaissance de texte (confiance 91 %) : BILAN - ACTIF')
    expect(annexes.textContent).not.toContain('reconnaissance')
    expect(annexes.textContent).toContain('Attendules annexes — champ de base : JSON INPI du flux 89220 : dispenseAnnexes')
    expect(annexes.textContent).toContain('Motif de réclamation proposé : les annexes des comptes annuels sont absentes')
    expect(within(annexes).getByText('D’accord')).toBeTruthy()
    expect(within(annexes).getByText('Pas d’accord')).toBeTruthy()
    expect(container.textContent).toContain('lecture IA non branchée')
  })

  it('« D’accord » envoie l’avis et son commentaire, puis montre l’avis que le serveur rend', async () => {
    const avis = { controle: 'presence_annexes', dAccord: true, commentaire: 'vu sur la pièce', agent: 'arthur.lepley', nomAgent: 'A. LEPLEY',
                   donneLe: '2026-12-18T09:30:00', remplaces: 0 }
    const { container, pont } = panneau({
      'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse() }),
      'AnalyseDca.DonnerAvis': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse({ avis: [avis] }) }),
    })
    await waitFor(() => expect(container.querySelector('.rig-adca__controle')).not.toBeNull())
    const ligne = container.querySelector<HTMLElement>('.rig-adca__controle[data-verdict="NonConforme"]')!
    fireEvent.change(within(ligne).getByLabelText('Commentaire sur « Présence des annexes »'), { target: { value: 'vu sur la pièce' } })
    fireEvent.click(within(ligne).getByText('D’accord'))
    await waitFor(() => expect(container.textContent).toContain('D’accord — A. LEPLEY, le 18/12/2026 à 09:30'))
    expect(pont.appels.mock.calls.find((x) => x[0] === 'AnalyseDca.DonnerAvis')).toEqual(['AnalyseDca.DonnerAvis', 45, 'presence_annexes', true, 'vu sur la pièce'])
    expect(within(container.querySelector<HTMLElement>('.rig-adca__controle[data-verdict="NonConforme"]')!).getByText('D’accord').getAttribute('aria-pressed')).toBe('true')
    expect(container.textContent).toContain('Avis enregistré sur « Présence des annexes » : d’accord.')
  })

  it('une raison très longue (pièce scannée, chaque page citée) est coupée ; « Lire tout » la déplie', async () => {
    const longue = Array.from({ length: 40 }, (_, k) => `1-Bilan Complet.pdf, page ${k + 1} : sans texte (scan ?)`).join(' ; ')
    const { container } = panneau({
      'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse({ resultats: [{ ...resultats[5]!, raison: longue }] }) }),
    })
    await waitFor(() => expect(container.querySelector('.rig-adca__raison')).not.toBeNull())
    const raison = container.querySelector<HTMLElement>('.rig-adca__raison')!
    expect(raison.textContent!.length).toBeLessThan(300)
    expect(raison.textContent).toContain('…')
    fireEvent.click(within(raison).getByText('Lire tout'))
    expect(container.querySelector('.rig-adca__raison')!.textContent).toContain('page 40 : sans texte (scan ?)')
  })

  it('un avis refusé par le serveur garde l’analyse affichée et dit le motif', async () => {
    const { container } = panneau({
      'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse() }),
      'AnalyseDca.DonnerAvis': () => ({ mode: 'refus', message: 'commentaire trop long : 1200 caractères, 1000 au plus', valeur: null }),
    })
    await waitFor(() => expect(container.querySelector('.rig-adca__controle')).not.toBeNull())
    fireEvent.click(within(container.querySelector<HTMLElement>('.rig-adca__controle')!).getByText('Pas d’accord'))
    await waitFor(() => expect(container.textContent).toContain('commentaire trop long : 1200 caractères, 1000 au plus'))
    expect(container.textContent).toContain('À réclamer')
  })

  it('« Réclamer avec ces motifs » remet le texte proposé et le flux analysé, sans appeler le serveur', async () => {
    const { container, pont, reclamer } = panneau({ 'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse() }) })
    await waitFor(() => expect(bouton(container, 'Réclamer avec ces motifs').disabled).toBe(false))
    expect(container.querySelector('[aria-label="Texte de réclamation proposé"]')!.textContent).toContain('les annexes des comptes annuels sont absentes')
    const appelsAvant = pont.appels.mock.calls.length
    fireEvent.click(bouton(container, 'Réclamer avec ces motifs'))
    expect(reclamer).toHaveBeenCalledWith('Madame, Monsieur,\n- les annexes des comptes annuels sont absentes', 89220)
    expect(pont.appels.mock.calls.length).toBe(appelsAvant)
  })

  it('jumeau : « À revoir » sans motif proposé laisse « Réclamer avec ces motifs » visible mais fermé, et dit pourquoi', async () => {
    const { container } = panneau({
      'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse({ synthese: 'AReviser', texteReclamation: null }) }),
    })
    await waitFor(() => expect(container.textContent).toContain('À revoir'))
    const b = bouton(container, 'Réclamer avec ces motifs')
    expect(b.disabled).toBe(true)
    expect(b.title).toContain('Aucun motif de réclamation proposé')
  })

  it('une analyse périmée le dit, ferme les avis et la réclamation ; « Relancer » force une nouvelle analyse', async () => {
    const { container, pont } = panneau({
      'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse({ perimee: true, raisonPerimee: 'les pièces du flux ont changé' }) }),
      'AnalyseDca.Lancer': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse({ id: 46, etat: 'EnCours', synthese: null, resultats: null, finLe: null }) }),
    })
    await waitFor(() => expect(container.textContent).toContain('périmée : les pièces du flux ont changé'))
    expect(within(container.querySelector<HTMLElement>('.rig-adca__controle')!).getByText('D’accord').hasAttribute('disabled')).toBe(true)
    expect(bouton(container, 'Réclamer avec ces motifs').disabled).toBe(true)
    fireEvent.click(bouton(container, 'Relancer'))
    await waitFor(() => expect(container.textContent).toContain('Analyse en cours depuis le 18/12/2026 à 01:26'))
    expect(pont.appels.mock.calls.find((x) => x[0] === 'AnalyseDca.Lancer')).toEqual(['AnalyseDca.Lancer', 89220, true])
    expect(bouton(container, 'Analyse en cours…').disabled).toBe(true)
  })
})

// ------------------------------------------------------------------------------------------------------------------------------
// La reclamation porte le depot ANALYSE (relecture finale du plan, objection 1) : le geste « Créer » prend le flux de la date de cloture
// saisie (EcrivainComptesAnnuels.DematAsync) -- un autre flux choisi ne doit jamais preter ses motifs.
// ------------------------------------------------------------------------------------------------------------------------------

/** Les motifs propres a chaque flux : la reclamation de l'un ne doit jamais partir avec la date de l'autre. */
const motifsDe = (idFlux: number) => `Objet : flux ${idFlux}\n- motif du flux ${idFlux}`
const lirePar = (id: unknown) => serveur<AnalyseDuFlux>({ idFlux: Number(id), analyse: analyse({ id: Number(id), idFlux: Number(id), texteReclamation: motifsDe(Number(id)) }) })
const choisir = (c: HTMLElement, idFlux: number) =>
  fireEvent.change(c.querySelector<HTMLSelectElement>('[aria-label="Flux analysé"]')!, { target: { value: String(idFlux) } })

describe('« Réclamer avec ces motifs » vise le dépôt analysé, jamais un autre', () => {
  it('le geste prend le flux qui attend, de la clôture saisie, le plus récent (comme DematAsync)', () => {
    const f = (idFlux: number, idDemande: number, etatDemande: string, cloture: string | null): FluxDcaDuDossier =>
      ({ idFlux, idDemande, etatDemande, origine: 'INPI_DCA', cloture, recuLe: null })
    const liste = [f(1, 10, 'Q', '2025-12-31'), f(2, 30, 'V', '2025-12-31'), f(3, 20, 'N', '2025-12-31'), f(4, 40, 'Q', '2026-12-31'), f(5, 50, 'I', null)]
    expect(fluxVise(liste, '31/12/2025')?.idFlux).toBe(3)
    expect(fluxVise(liste, '2026-12-31')?.idFlux).toBe(4)
    expect(fluxVise(liste, '30/06/2025')).toBeNull()
    expect(fluxVise(liste, '')).toBeNull()
  })

  it('deux flux : le second choisi, d’un autre exercice que la clôture saisie, ferme la réclamation et dit pourquoi', async () => {
    const { container, pont, reclamer } = panneau({ 'AnalyseDca.Lire': lirePar })
    await waitFor(() => expect(bouton(container, 'Réclamer avec ces motifs').disabled).toBe(false))
    choisir(container, 91000)
    await waitFor(() => expect(container.querySelector('[aria-label="Texte de réclamation proposé"]')?.textContent).toContain('motif du flux 91000'))
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'AnalyseDca.Lire').map((x) => x[1])).toEqual([89220, 91000])
    const b = bouton(container, 'Réclamer avec ces motifs')
    expect(b.disabled).toBe(true)
    expect(b.title).toContain('le flux analysé (clôture 31/12/2026) n’est pas l’exercice saisi (clôture 31/12/2025)')
    expect(container.querySelector('[aria-label="Réclamation fermée"]')!.textContent).toContain('la réclamation partirait sur un autre dépôt')
    fireEvent.click(b)
    expect(reclamer).not.toHaveBeenCalled()
  })

  it('jumeau : le second flux choisi, sa clôture saisie, réclame avec SES motifs', async () => {
    const { container, reclamer } = panneau({ 'AnalyseDca.Lire': lirePar }, '31/12/2026')
    await waitFor(() => expect(container.querySelector('[aria-label="Texte de réclamation proposé"]')?.textContent).toContain('motif du flux 91000'))
    choisir(container, 89220)
    await waitFor(() => expect(container.querySelector('[aria-label="Texte de réclamation proposé"]')?.textContent).toContain('motif du flux 89220'))
    expect(bouton(container, 'Réclamer avec ces motifs').disabled).toBe(true)
    choisir(container, 91000)
    await waitFor(() => expect(bouton(container, 'Réclamer avec ces motifs').disabled).toBe(false))
    fireEvent.click(bouton(container, 'Réclamer avec ces motifs'))
    expect(reclamer).toHaveBeenCalledTimes(1)
    expect(reclamer).toHaveBeenCalledWith(motifsDe(91000), 91000)
  })

  it('sans date de clôture saisie, la réclamation reste fermée : le geste ne saurait quel dépôt prendre', async () => {
    const { container, reclamer } = panneau({ 'AnalyseDca.Lire': lirePar }, '')
    await waitFor(() => expect(container.querySelector('[aria-label="Texte de réclamation proposé"]')).not.toBeNull())
    const b = bouton(container, 'Réclamer avec ces motifs')
    expect(b.disabled).toBe(true)
    expect(b.title).toContain('n’est pas l’exercice saisi (aucune date de clôture saisie)')
    fireEvent.click(b)
    expect(reclamer).not.toHaveBeenCalled()
  })

  it('une demande validée ne se réclame pas ; un flux plus récent du même exercice prendrait les motifs : fermé', async () => {
    const valide: FluxDuDossier = { numeroGestion: '2024B01668', flux: [{ ...fluxDuDossier.flux[1]!, etatDemande: 'V' }] }
    let r = panneau({ 'AnalyseDca.Flux': () => serveur(valide), 'AnalyseDca.Lire': lirePar })
    await waitFor(() => expect(r.container.querySelector('[aria-label="Texte de réclamation proposé"]')).not.toBeNull())
    expect(bouton(r.container, 'Réclamer avec ces motifs').title).toContain('la demande du flux analysé est validée')
    expect(bouton(r.container, 'Réclamer avec ces motifs').disabled).toBe(true)
    cleanup()
    const deux: FluxDuDossier = {
      numeroGestion: '2024B01668',
      flux: [{ ...fluxDuDossier.flux[1]!, idFlux: 89300, idDemande: 7090000 }, fluxDuDossier.flux[1]!],
    }
    r = panneau({ 'AnalyseDca.Flux': () => serveur(deux), 'AnalyseDca.Lire': lirePar })
    await waitFor(() => expect(r.container.querySelector('[aria-label="Texte de réclamation proposé"]')?.textContent).toContain('motif du flux 89300'))
    expect(bouton(r.container, 'Réclamer avec ces motifs').disabled).toBe(false)
    choisir(r.container, 89220)
    await waitFor(() => expect(r.container.querySelector('[aria-label="Texte de réclamation proposé"]')?.textContent).toContain('motif du flux 89220'))
    expect(bouton(r.container, 'Réclamer avec ces motifs').title).toContain('un flux plus récent du même exercice (n° 89300) attend')
    fireEvent.click(bouton(r.container, 'Réclamer avec ces motifs'))
    expect(r.reclamer).not.toHaveBeenCalled()
  })
})

describe('le panneau avant et après une analyse', () => {
  it('jamais analysé : « Lancer l’analyse », puis relit le flux jusqu’à la fin de l’analyse', async () => {
    let lectures = 0
    const { container, pont } = panneau({
      'AnalyseDca.Lire': () => (++lectures === 1 ? serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: null })
                                                 : serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse() })),
      'AnalyseDca.Lancer': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse({ etat: 'EnCours', synthese: null, resultats: null, finLe: null }) }),
    })
    await waitFor(() => expect(container.textContent).toContain('Ce flux n’a jamais été analysé.'))
    fireEvent.click(bouton(container, 'Lancer l’analyse'))
    await waitFor(() => expect(container.textContent).toContain('Analyse en cours'))
    expect(pont.appels.mock.calls.find((x) => x[0] === 'AnalyseDca.Lancer')).toEqual(['AnalyseDca.Lancer', 89220, false])
    await waitFor(() => expect(container.textContent).toContain('À réclamer'), { timeout: 4000 })
    expect(lectures).toBe(2)
  })

  it('« Analyse impossible : raison » visible, et « Relancer »', async () => {
    const { container } = panneau({
      'AnalyseDca.Lire': () => serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse({ etat: 'Impossible', synthese: null, resultats: null,
        raison: 'pièces introuvables (\\\\ged2\\INTEGRATION_BILANS_DEMAT$\\3801\\0000089220) : dossier absent' }) }),
    })
    await waitFor(() => expect(container.querySelector('.rig-adca__impossible')).not.toBeNull())
    expect(container.querySelector('.rig-adca__impossible')!.textContent)
      .toBe('Analyse impossible : pièces introuvables (\\\\ged2\\INTEGRATION_BILANS_DEMAT$\\3801\\0000089220) : dossier absent')
    expect(bouton(container, 'Relancer')).toBeTruthy()
  })

  it('sans serveur : le motif du pont, aucune analyse inventée', async () => {
    installerFauxPont({
      'AnalyseDca.Flux': () => ({ mode: 'demo', message: 'RIG n’est pas branché sur la base d’un greffe : les flux du dossier se lisent sur le serveur de RIG, rien n’est analysé ici.', valeur: null }),
    })
    const r = render(<PanneauAnalyseDca dossier="2024B01668" cloture="" reclamer={() => {}} />)
    await waitFor(() => expect(r.container.textContent).toContain('rien n’est analysé ici'))
    expect(r.container.querySelector('.rig-adca__controle')).toBeNull()
    expect(bouton(r.container, 'Lancer l’analyse')).toBeUndefined()
  })

  it('un dossier sans flux dématérialisé le dit ; sans dossier saisi, aucun appel', async () => {
    const { container } = panneau({ 'AnalyseDca.Flux': () => serveur<FluxDuDossier>({ numeroGestion: '2024B01668', flux: [] }) })
    await waitFor(() => expect(container.textContent).toContain('Le dossier 2024B01668 n’a aucun dépôt dématérialisé'))
    cleanup()
    const p = installerFauxPont({})
    const r = render(<PanneauAnalyseDca dossier="  " cloture="" reclamer={() => {}} />)
    expect(r.container.textContent).toContain('Saisissez le numéro de gestion ou le SIREN du dossier')
    expect(p.appels).not.toHaveBeenCalled()
  })
})

// ------------------------------------------------------------------------------------------------------------------------------
// Dans l'ecran genere : le point d'accroche et le preremplissage de la reclamation
// ------------------------------------------------------------------------------------------------------------------------------

const champ = (libelle: string, type: TypeChampVue = 'Texte', obligatoire = false, options: string[] = []): ChampEcranVue =>
  ({ libelle, type, options, obligatoire })
const dca: DescripteurEcranVue = {
  code: 'PROC_DCA', titre: 'Comptes annuels', forme: 'Saisie', sujet: 'dépôts de comptes annuels', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider le dépôt', rang: 1, etats: [{ code: 'AFaire', libelle: 'À enregistrer', icone: 'a-traiter' }],
  groupes: ['Guichet', 'Dématérialisé (INPI, CREFO)'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  marches: [
    { titre: 'Dossier RCS', consigne: '', obligatoire: true,
      champs: [champ('Numéro de gestion'), champ('SIREN'), champ('Origine', 'Liste', false, ['Guichet', 'Dématérialisé (INPI, CREFO)'])] },
    { titre: 'Exercices', consigne: '', obligatoire: true, champs: [champ('Date de clôture', 'Texte', true), champ('Date d\'arrivée', 'Texte', true)] },
    { titre: 'Pièces jointes', consigne: 'Rien ne s’y saisit.', obligatoire: false, champs: [champ('Bilan')] },
    { titre: 'Réclamation ou refus', consigne: '', obligatoire: false,
      champs: [champ('Décision', 'Liste', false, ['Réclamer', 'Refuser']), champ('Code du motif'), champ('Motif', 'Zone'), champ('Date de réception'),
               champ('Flux analysé', 'Nombre')] },
  ],
}
const base = { mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }
const etapeFrise = (c: HTMLElement, titre: string) => [...c.querySelectorAll<HTMLButtonElement>('.rig-frise__bouton')].find((b) => b.textContent?.includes(titre))!
/** Un champ de la saisie ; le panneau de l'analyse a son propre « Flux analysé ». */
const saisieDe = (c: HTMLElement, libelle: string) =>
  [...c.querySelectorAll<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>(`[aria-label="${libelle}"]`)].find((e) => !e.closest('.rig-adca')) ?? null

async function ecranDca(descripteur = dca, plus: Record<string, (...a: unknown[]) => unknown> = {}) {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => base,
    'AnalyseDca.Flux': () => serveur(fluxDuDossier),
    'AnalyseDca.Lire': (id) => Number(id) === 89220 ? serveur<AnalyseDuFlux>({ idFlux: 89220, analyse: analyse() }) : lirePar(id),
    ...plus,
  })
  const r = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(r.container.querySelector('.rig-eg-note')).not.toBeNull())
  return { ...r, pont }
}

describe('dans l’écran des comptes annuels', () => {
  it('le panneau s’ouvre sous « Pièces jointes » d’un dépôt dématérialisé ; « Réclamer avec ces motifs » préremplit la réclamation sans rien créer', async () => {
    const { container, pont } = await ecranDca()
    fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2024B01668' } })
    fireEvent.change(saisieDe(container, 'Origine')!, { target: { value: 'Dématérialisé (INPI, CREFO)' } })
    fireEvent.click(etapeFrise(container, 'Exercices'))
    fireEvent.change(saisieDe(container, 'Date de clôture')!, { target: { value: '31/12/2025' } })
    fireEvent.click(etapeFrise(container, 'Pièces jointes'))
    await waitFor(() => expect(container.querySelector('[aria-label="Analyse du dépôt"]')?.textContent).toContain('À réclamer'))
    const analyse = container.querySelector('.rig-adca')!
    expect(analyse.closest('.rig-panneau')).toBe(container.querySelector('.rig-eg > .rig-lm'))
    expect(analyse.querySelector('.rig-panneau')).toBeNull()
    const regles = lireRegles(lireDepot('wwwroot/rig-analyse-dca.css'))
    const fond = auRepos(analyse, regles).map((r) => r.declarations).join(';')
    expect(fond).not.toMatch(/backdrop-filter:|background:\s*var\(--rig-surface\)/)
    expect(container.querySelector<HTMLButtonElement>('[aria-label="Analyse du dépôt"] [aria-expanded]')!.getAttribute('aria-expanded')).toBe('true')

    fireEvent.click(bouton(container, 'Réclamer avec ces motifs'))
    await waitFor(() => expect(saisieDe(container, 'Décision')).not.toBeNull())
    expect(container.querySelector('.rig-frise__pas--courant')!.textContent).toContain('Réclamation ou refus')
    expect(saisieDe(container, 'Décision')!.value).toBe('Réclamer')
    expect(saisieDe(container, 'Motif')!.value).toBe('Madame, Monsieur,\n- les annexes des comptes annuels sont absentes')
    expect(saisieDe(container, 'Code du motif')!.value).toBe('')
    // Le flux dont viennent les motifs part avec eux jusqu'au geste (lot 22) : le serveur refuse un autre depot.
    expect(saisieDe(container, 'Flux analysé')!.value).toBe('89220')
    expect(container.textContent).toContain('Rien n’est encore enregistré.')
    expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(false)
    // Le panneau n'est que dans le bloc « Pièces jointes ».
    expect([...container.querySelectorAll('[aria-label="Analyse du dépôt"]')].map((p) => p.closest('.rig-eg-bloc')?.getAttribute('aria-label'))).toEqual(['Pièces jointes'])
  })

  it('un autre flux choisi dans l’écran, puis « Réclamer avec ces motifs » : ni décision ni motif posés, la réclamation n’est pas préremplie', async () => {
    const { container } = await ecranDca()
    fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2024B01668' } })
    fireEvent.change(saisieDe(container, 'Origine')!, { target: { value: 'Dématérialisé (INPI, CREFO)' } })
    fireEvent.click(etapeFrise(container, 'Exercices'))
    fireEvent.change(saisieDe(container, 'Date de clôture')!, { target: { value: '31/12/2025' } })
    fireEvent.click(etapeFrise(container, 'Pièces jointes'))
    await waitFor(() => expect(container.querySelector('[aria-label="Analyse du dépôt"]')?.textContent).toContain('À réclamer'))
    choisir(container, 91000)
    await waitFor(() => expect(container.querySelector('[aria-label="Texte de réclamation proposé"]')?.textContent).toContain('motif du flux 91000'))
    fireEvent.click(bouton(container, 'Réclamer avec ces motifs'))
    expect(container.querySelector('.rig-frise__pas--courant')!.textContent).toContain('Pièces jointes')
    fireEvent.click(etapeFrise(container, 'Réclamation ou refus'))
    expect(saisieDe(container, 'Décision')!.value).toBe('')
    expect(saisieDe(container, 'Motif')!.value).toBe('')
    expect(saisieDe(container, 'Flux analysé')!.value).toBe('')
  })

  it('jumeau : au guichet, aucun panneau sous « Pièces jointes », aucun appel à l’analyse', async () => {
    const { container, pont } = await ecranDca()
    fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2024B01668' } })
    fireEvent.change(saisieDe(container, 'Origine')!, { target: { value: 'Guichet' } })
    fireEvent.click(etapeFrise(container, 'Pièces jointes'))
    expect(container.querySelector('[aria-label="Analyse du dépôt"]')).toBeNull()
    expect(pont.appels.mock.calls.some((x) => String(x[0]).startsWith('AnalyseDca.'))).toBe(false)
  })

  it('jumeau : une saisie générée sans l’étape « Réclamation ou refus » n’a pas le panneau', async () => {
    const { container } = await ecranDca({ ...dca, marches: dca.marches.filter((m) => m.titre !== 'Réclamation ou refus') })
    fireEvent.change(saisieDe(container, 'Origine')!, { target: { value: 'Dématérialisé (INPI, CREFO)' } })
    fireEvent.click(etapeFrise(container, 'Pièces jointes'))
    expect(container.querySelector('[aria-label="Analyse du dépôt"]')).toBeNull()
  })
})

// ------------------------------------------------------------------------------------------------------------------------------
// La date de cloture CHANGEE APRES le preremplissage (plan-d1e0a60a, lot 22 ; relecture finale) : le bouton du panneau ne voit plus rien
// -- la reclamation est deja dans la saisie --, et le geste retrouve le flux de la NOUVELLE date. La saisie porte donc le flux analyse
// jusqu'au geste, qui refuse un autre depot (EcrivainComptesAnnuels.FluxAnalyseAsync, jeu PROC_DCA de tests/EcransGeneresBaseCheck).
// Le faux pont joue la regle du serveur sur ce qu'il RECOIT : sans le flux analyse dans la saisie, il ne saurait rien refuser.
// ------------------------------------------------------------------------------------------------------------------------------

/** « Créer » au serveur : le flux de la cloture saisie (fluxVise, comme DematAsync) doit etre le flux analyse s'il y en a un. */
const refusFluxAnalyse = (analyse: string) =>
  `Les motifs préremplis viennent de l'analyse du flux ${analyse}, exercice clos le 31/12/2025 : ce n'est pas le dépôt saisi`
function gesteDca(...a: unknown[]) {
  const valeurs = a[5] as Record<string, string>
  const analyse = valeurs[Dca.fluxAnalyse]
  const vise = fluxVise(fluxDuDossier.flux, valeurs[Dca.cloture] ?? '')
  if (analyse !== undefined && String(vise?.idFlux) !== analyse) {
    const message = `${refusFluxAnalyse(analyse)} (l'exercice clos le 31/12/2026 est le flux ${vise?.idFlux}).`
    return { fait: false, message, sansEcrivain: false, ids: [], erreurs: [{ champ: Dca.fluxAnalyse, message }, { champ: Dca.cloture, message }] }
  }
  return { fait: true, message: `Réclamation enregistrée sur le flux ${vise?.idFlux}.`, sansEcrivain: false, ids: [] }
}
/** Le message rouge sous le champ (aria-describedby), ou null s'il n'est pas en rouge. */
function rougeDe(c: HTMLElement, libelle: string): string | null {
  const saisie = saisieDe(c, libelle)
  if (saisie?.getAttribute('aria-invalid') !== 'true') return null
  return c.querySelector(`#${CSS.escape(saisie.getAttribute('aria-describedby')!)}`)?.textContent ?? ''
}
const valeursEnvoyees = (pont: ReturnType<typeof installerFauxPont>) =>
  pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste').map((x) => x[6] as Record<string, string>)

async function prerempli() {
  const { container, pont } = await ecranDca(dca, { 'EcranGenere.Geste': gesteDca })
  fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2024B01668' } })
  fireEvent.change(saisieDe(container, 'Origine')!, { target: { value: 'Dématérialisé (INPI, CREFO)' } })
  fireEvent.click(etapeFrise(container, 'Exercices'))
  fireEvent.change(saisieDe(container, 'Date de clôture')!, { target: { value: '31/12/2025' } })
  fireEvent.change(saisieDe(container, 'Date d\'arrivée')!, { target: { value: '02/12/2026' } })
  fireEvent.click(etapeFrise(container, 'Pièces jointes'))
  await waitFor(() => expect(bouton(container, 'Réclamer avec ces motifs')?.disabled).toBe(false))
  fireEvent.click(bouton(container, 'Réclamer avec ces motifs'))
  await waitFor(() => expect(saisieDe(container, 'Code du motif')).not.toBeNull())
  fireEvent.change(saisieDe(container, 'Code du motif')!, { target: { value: '9LIB' } })
  return { container, pont }
}

describe('la date de clôture changée après le préremplissage : la réclamation est refusée, avec la raison', () => {
  it('préremplir (flux 89220, clos le 31/12/2025), changer la date pour le 31/12/2026, « Créer » : refusé, le flux analysé et la date en rouge', async () => {
    const { container, pont } = await prerempli()
    fireEvent.click(etapeFrise(container, 'Exercices'))
    fireEvent.change(saisieDe(container, 'Date de clôture')!, { target: { value: '31/12/2026' } })
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(rougeDe(container, 'Date de clôture')).toContain(refusFluxAnalyse('89220')))
    // Ce que le geste a recu : la NOUVELLE date, les motifs de l'ancien flux... et le flux dont ils viennent, qui le fait refuser.
    const envoyees = valeursEnvoyees(pont)
    expect(envoyees).toHaveLength(1)
    expect(envoyees[0]).toMatchObject({ [Dca.cloture]: '31/12/2026', [Dca.decision]: 'Réclamer', [Dca.fluxAnalyse]: '89220',
      [Dca.motif]: 'Madame, Monsieur,\n- les annexes des comptes annuels sont absentes' })
    expect(container.textContent).not.toContain('Réclamation enregistrée')
    expect(container.querySelector('.rig-frise__pas--courant')!.textContent).toContain('Exercices')
    fireEvent.click(etapeFrise(container, 'Réclamation ou refus'))
    expect(rougeDe(container, 'Flux analysé')).toContain('(l\'exercice clos le 31/12/2026 est le flux 91000)')
  })

  it('jumeau : sans changer la date, la réclamation préremplie part sur le flux analysé et passe', async () => {
    const { container, pont } = await prerempli()
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(container.textContent).toContain('Réclamation enregistrée sur le flux 89220.'))
    expect(valeursEnvoyees(pont)[0]).toMatchObject({ [Dca.cloture]: '31/12/2025', [Dca.fluxAnalyse]: '89220' })
  })

  it('jumeau : une réclamation saisie à la main, sans flux analysé, part comme avant, quelle que soit la date', async () => {
    const { container, pont } = await ecranDca(dca, { 'EcranGenere.Geste': gesteDca })
    fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2024B01668' } })
    fireEvent.click(etapeFrise(container, 'Exercices'))
    fireEvent.change(saisieDe(container, 'Date de clôture')!, { target: { value: '31/12/2026' } })
    fireEvent.click(etapeFrise(container, 'Réclamation ou refus'))
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Réclamer' } })
    fireEvent.change(saisieDe(container, 'Code du motif')!, { target: { value: '9LIB' } })
    fireEvent.change(saisieDe(container, 'Motif')!, { target: { value: 'Bilan illisible.' } })
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(container.textContent).toContain('Réclamation enregistrée sur le flux 91000.'))
    expect(valeursEnvoyees(pont)[0]).not.toHaveProperty([Dca.fluxAnalyse])
  })
})

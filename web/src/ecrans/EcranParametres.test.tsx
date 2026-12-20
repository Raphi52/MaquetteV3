import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import {
  EcranParametres, etatDe, gestePrincipal, lignesDe, roleDe,
  type AppareilPropose, type EtapeAppareil, type ScannerActive, type ScannerChoisi, type ScannerInstalle, type ScannerPropose, type VueParametres,
  type VueRecherche,
} from './EcranParametres'
import { lireDepot, lireRegles } from '../test/feuille'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// Les regles (desactive, muet, en panne, inconnu de RIG, les quatre etapes, la reconnaissance d'un appareil) sont calculees par
// Pont/EcranParametres.cs et Pont/RechercheReseau.cs, et jouees par tests/EcransMainBaseCheck (Scanners.cs). Ici : l'ecran (mise en
// page « 3+5 » du /draft de conv-2429) range ce que le pont rend par onglet et par etat -- prets, a regler, introuvables --, en
// tient les compteurs, ouvre une ligne sur la frise de ses etapes, joue les gestes (choisir, activer, tester), lance la recherche
// et la suit jusqu'a sa fin, et se conduit au clavier.
const ok = (nom: string, detail = 'Franchie.'): EtapeAppareil => ({ nom, etat: 'ok', detail })
const ko = (nom: string, detail: string): EtapeAppareil => ({ nom, etat: 'ko', detail })
const inconnu = (nom: string, detail = 'Non vérifiable.'): EtapeAppareil => ({ nom, etat: 'inconnu', detail })

const DESACTIVE = 'Désactivé dans les scanners du greffe : RIG ne numérise pas avec.'
const MUET = 'Ne répond pas sur le réseau (192.0.2.11) : scanner éteint, débranché ou hors du réseau du greffe.'
const INCONNU = 'Inconnu de RIG pour ce greffe : installé sur ce poste seulement, il n\'est pas déclaré dans les scanners du greffe.'

const accueil: ScannerPropose = {
  nom: 'DR-S150 ACCUEIL:192.0.2.10', libelle: 'Accueil — Canon DR-S150', groupe: 'Scanners du greffe', motif: null,
  etapes: [ok('Réseau'), ok('Pilote'), ok('Déclaré'), ok('Activé')], suite: null, gestes: [],
}
const judiciaire: ScannerPropose = {
  nom: 'DR-S150 JUDICIAIRE:192.0.2.12', libelle: 'Judiciaire — Canon DR-S150', groupe: 'Scanners du greffe', motif: DESACTIVE,
  etapes: [ok('Réseau'), inconnu('Pilote'), ok('Déclaré'), ko('Activé', DESACTIVE)],
  suite: 'Activez-le pour que les agents puissent le choisir.', gestes: ['activer'],
}
const rcs: ScannerPropose = {
  nom: 'DR-S350NW RCS:192.0.2.11', libelle: 'Service RCS — Canon DR-S350NW', groupe: 'Scanners du greffe', motif: MUET,
  etapes: [ko('Réseau', MUET), inconnu('Pilote'), ok('Déclaré'), ok('Activé')],
  suite: 'Allumez-le ou vérifiez son câble réseau, puis testez-le à nouveau.', gestes: ['tester'],
}
const poste: ScannerPropose = {
  nom: 'HP Scan', libelle: 'HP Scan', groupe: 'Installés sur ce poste', motif: INCONNU,
  etapes: [inconnu('Réseau'), ok('Pilote'), ko('Déclaré', 'Absent des scanners du greffe.'), ko('Activé', 'Pas encore déclaré.')],
  suite: 'Une fois son pilote installé, une première numérisation depuis ce serveur l\'ajoute aux scanners du greffe (désactivé).', gestes: [],
}
const etage: ScannerPropose = {
  nom: 'DR-C230 ETAGE:192.0.2.14', libelle: '2e étage — Canon DR-C230', groupe: 'Scanners du greffe', motif: null,
  etapes: [ok('Réseau'), ok('Pilote'), ok('Déclaré'), ok('Activé')], suite: null, gestes: [],
}

const vue: VueParametres = {
  choisi: accueil.nom, mode: 'serveur', message: null, echecPoste: null, plages: '172.20.4.0/22', peutActiver: true,
  scanners: [accueil, judiciaire, rcs, poste],
}

const aucuneRecherche: VueRecherche = { plages: '', total: 0, faites: 0, appareils: [], autres: 0, finie: true, echec: null }

const imprimante: AppareilPropose = {
  adresse: '172.20.4.89', nomReseau: 'rigedition2.amitel.local', sorte: 'Imprimante', libelle: 'RICOH IM C3000', modele: 'RICOH IM C3000',
  services: ['ping', 'impression RAW (9100)'], nomGreffe: null, gestes: [],
  etapes: [ok('Réseau'), ok('Pilote'), ko('Déclaré', 'Inconnue de RIG pour ce greffe.'), ko('Activé', 'Pas encore déclarée.')],
  suite: 'Déclarez-la dans les imprimantes du greffe (RIG v2) sous le nom de sa file : \\\\rigedition2\\Amitel Exploitation.',
}

/** Le faux pont : la vue des scanners, aucune recherche, et ce que le test ajoute. */
function pont(autres: Record<string, (...args: unknown[]) => unknown> = {}) {
  return installerFauxPont({
    'EcranParametres.Scanners': () => vue,
    'EcranParametres.EtatRecherche': () => aucuneRecherche,
    ...autres,
  })
}

const lignes = (c: HTMLElement) => [...c.querySelectorAll<HTMLElement>('.rig-parametres__ligne')]
const noms = (c: HTMLElement) => lignes(c).map((l) => l.querySelector('.rig-parametres__nom')!.textContent)
const tete = (l: HTMLElement) => l.querySelector<HTMLButtonElement>('.rig-parametres__tete')!
const ouverte = (c: HTMLElement) => c.querySelector<HTMLElement>('.rig-parametres__ligne--ouverte')
const onglet = (nom: RegExp) => screen.getAllByRole('tab').find((t) => nom.test(t.textContent ?? ''))!
const compteurs = (t: HTMLElement) => t.querySelector('.rig-parametres__compteurs')!.textContent

describe('etatDe, lignesDe, gestePrincipal', () => {
  it('muet sur le reseau = introuvable ; une etape manquante ou un motif = a regler ; sinon pret', () => {
    expect(etatDe(rcs.etapes!, rcs.motif)).toBe('introuvable')
    expect(etatDe(judiciaire.etapes!, null)).toBe('regler')
    expect(etatDe([], INCONNU)).toBe('regler')
    expect(etatDe(accueil.etapes!, null)).toBe('pret')
  })

  it('range par etat dans l\'ordre du pont ; un appareil deja scanner du greffe n\'est pas repete ; un multifonction va dans les deux onglets', () => {
    const multi: AppareilPropose = { ...imprimante, adresse: '172.20.4.90', sorte: 'Multifonction', libelle: 'HP MFP', etapes: [ok('Réseau'), ok('Pilote'), ok('Déclaré'), ok('Activé')] }
    const dejaConnu: AppareilPropose = { ...imprimante, adresse: '192.0.2.12', sorte: 'Scanner', libelle: 'Judiciaire', nomGreffe: judiciaire.nom }
    const sc = lignesDe('scanners', vue.scanners, [imprimante, multi, dejaConnu])
    // La multifonction, prete, vient APRES les autres, meme introuvables : en bas de chaque onglet.
    expect(sc.map((l) => l.libelle)).toEqual(['Accueil — Canon DR-S150', 'Judiciaire — Canon DR-S150', 'HP Scan', 'Service RCS — Canon DR-S350NW', 'HP MFP'])
    expect(lignesDe('imprimantes', vue.scanners, [imprimante, multi, dejaConnu]).map((l) => l.libelle)).toEqual(['RICOH IM C3000', 'HP MFP'])
    expect(sc[4]!.detail).toBe('172.20.4.90 · rigedition2.amitel.local · RICOH IM C3000')
    expect(sc.map((l) => l.multifonction)).toEqual([false, false, false, false, true])
  })

  it('apres une recherche : seuls les scanners qu\'elle a trouves restent ; un scanner du greffe teste muet garde sa ligne d\'appareil', () => {
    const trouve: AppareilPropose = { ...imprimante, adresse: '192.0.2.10', sorte: 'Scanner', libelle: 'Accueil', nomGreffe: accueil.nom,
      etapes: [ok('Réseau'), ok('Pilote'), ok('Déclaré'), ok('Activé')] }
    const testeMuet: AppareilPropose = { ...imprimante, adresse: '192.0.2.11', sorte: 'Scanner', libelle: 'RCS muet', nomGreffe: rcs.nom,
      etapes: [ko('Réseau', MUET), inconnu('Pilote'), ok('Déclaré'), ok('Activé')], gestes: ['tester'] }
    const detectes = lignesDe('scanners', vue.scanners, [trouve, testeMuet, imprimante], true)
    expect(detectes.map((l) => l.libelle)).toEqual(['Accueil — Canon DR-S150', 'RCS muet'])
    expect(detectes[0]!.scanner).toBe(accueil)
    expect(detectes[1]!.appareil).toBe(testeMuet)
    // Sans le filtre (avant toute recherche, ou « Montrer ») : tout le pont.
    expect(lignesDe('scanners', vue.scanners, [trouve], false)).toHaveLength(4)
    expect(lignesDe('imprimantes', vue.scanners, [trouve, imprimante], true).map((l) => l.libelle)).toEqual(['RICOH IM C3000'])
  })

  it('une multifonction montre dans chaque onglet les etapes de ce role ; un scanner du greffe reconnu multifonction va en bas', () => {
    const commeScanner = { etapes: [ok('Réseau'), ko('Pilote', 'Aucune source du pilote TWAIN pour 172.20.4.38 sur ce poste.'), ko('Déclaré', 'Absent des scanners du greffe.'), ko('Activé', 'Pas encore déclaré.')],
      suite: 'Installez le pilote du scanner sur ce serveur.', gestes: [] }
    const commeImprimante = { etapes: [ok('Réseau'), ok('Pilote'), ok('Déclaré'), ok('Activé')], suite: null, gestes: [] }
    const mfp: AppareilPropose = { ...imprimante, adresse: '172.20.4.38', sorte: 'Multifonction', libelle: 'HP Color Laser MFP 179fnw',
      etapes: commeImprimante.etapes, suite: null, gestes: [], commeScanner, commeImprimante }
    const [sc] = lignesDe('scanners', [], [mfp])
    expect(sc!.etapes).toBe(commeScanner.etapes)
    expect(sc!.suite).toBe('Installez le pilote du scanner sur ce serveur.')
    expect(sc!.etat).toBe('regler')
    const [im] = lignesDe('imprimantes', [], [mfp])
    expect(im!.etapes).toBe(commeImprimante.etapes)
    expect(im!.etat).toBe('pret')
    expect(roleDe('scanners', imprimante).etapes).toBe(imprimante.etapes)

    // Le scanner du greffe que la recherche a reconnu multifonction garde sa ligne du pont, en bas.
    const accueilMfp: AppareilPropose = { ...mfp, adresse: '192.0.2.10', nomGreffe: accueil.nom }
    expect(lignesDe('scanners', [accueil, judiciaire], [accueilMfp]).map((l) => `${l.libelle}:${l.multifonction}`))
      .toEqual(['Judiciaire — Canon DR-S150:false', 'Accueil — Canon DR-S150:true'])
  })

  it('Entree joue le geste de l\'etape qui bloque ; un scanner pret se choisit ; rien sinon', () => {
    const toutes = lignesDe('scanners', [accueil, judiciaire, rcs, poste, etage], [])
    const parNom = (n: string) => toutes.find((l) => l.libelle === n)!
    expect(gestePrincipal(parNom(accueil.libelle), accueil.nom)).toBeNull()
    expect(gestePrincipal(parNom(accueil.libelle), '')).toBe('choisir')
    expect(gestePrincipal(parNom(etage.libelle), accueil.nom)).toBe('choisir')
    expect(gestePrincipal(parNom(judiciaire.libelle), accueil.nom)).toBe('activer')
    expect(gestePrincipal(parNom('HP Scan'), accueil.nom)).toBeNull()
    expect(gestePrincipal(parNom(rcs.libelle), accueil.nom)).toBe('tester')
    const sansFile = { ...parNom(rcs.libelle), etapes: [ok('Réseau'), ko('Pilote', 'Pas installée.')], gestes: ['installer'] }
    expect(gestePrincipal(sansFile, accueil.nom)).toBe('installer')
  })
})

describe('EcranParametres', () => {
  it('laisse le panneau peindre le haut, les onglets et la liste des appareils', () => {
    const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css')).filter((r) => r.selecteur.includes('.rig-parametres__'))
    for (const zone of ['haut', 'bande', 'liste', 'ligne']) {
      const styles = regles.filter((r) => r.selecteur === `.rig-parametres__${zone}`)
      expect(styles.length).toBeGreaterThan(0)
      for (const r of styles) expect(r.declarations).not.toMatch(/\bbackground(?:-color|-image)?\s*:/)
    }
    for (const r of regles) expect(r.declarations, r.selecteur).not.toMatch(/#[\da-f]{3,8}\b|\brgba?\(/i)
  })

  it('range les scanners par etat, compte dans l\'onglet, et ouvre d\'office la premiere ligne a regler sur sa frise', async () => {
    pont()
    const { container } = render(<EcranParametres />)
    expect(screen.getByText('Recherche des scanners…').closest('.rig-panneau')).toBe(screen.getByRole('tabpanel'))
    await waitFor(() => expect(lignes(container)).toHaveLength(4))
    expect(container.querySelector('.rig-criteres')).toBeNull()
    const haut = screen.getByRole('tablist').closest('.rig-panneau')
    expect(haut?.querySelector('.rig-parametres__plages')).toBeTruthy()
    expect(ouverte(container)?.querySelector('.rig-parametres__frise')?.closest('.rig-panneau')).toBe(screen.getByRole('tabpanel'))
    expect(container.querySelector('.rig-panneau .rig-panneau')).toBeNull()

    expect(noms(container)).toEqual(['Accueil — Canon DR-S150', 'Judiciaire — Canon DR-S150', 'HP Scan', 'Service RCS — Canon DR-S350NW'])
    expect(lignes(container).map((l) => l.className.split(' ')[1])).toEqual([
      'rig-parametres__ligne--pret', 'rig-parametres__ligne--regler', 'rig-parametres__ligne--regler', 'rig-parametres__ligne--introuvable',
    ])
    expect(compteurs(onglet(/^Scanners/))).toBe('1 prêts2 à régler1 introuv.')
    expect(compteurs(onglet(/^Imprimantes/))).toBe('0 prêtes0 à régler0 introuv.')
    expect(onglet(/^Scanners/).getAttribute('aria-selected')).toBe('true')

    const [acc, jud, , muet] = lignes(container)
    expect(acc!.querySelector('.rig-parametres__mot')!.textContent).toBe('votre scanner')
    expect(acc!.querySelector('.rig-parametres__detail')!.textContent).toBe('DR-S150 ACCUEIL:192.0.2.10')
    // Introuvable : ce que dit l'etape Reseau, a la place du nom de pilote.
    expect(muet!.querySelector('.rig-parametres__detail')!.textContent).toBe(MUET)
    expect([...jud!.querySelectorAll('.rig-parametres__initiales i')].map((i) => `${i.textContent}:${i.className}`))
      .toEqual(['R:rig-lm-t-vert', 'P:rig-lm-t-gris', 'D:rig-lm-t-vert', 'A:rig-lm-t-rouge'])
    // Une carte par appareil (style des listes, /draft de conv-2427) : l'icone ronde et la pastille d'etat prennent sa teinte.
    expect(lignes(container).map((l) => l.querySelector('.rig-parametres__avatar')!.classList[1]))
      .toEqual(['rig-lm-t-vert', 'rig-lm-t-orange', 'rig-lm-t-orange', 'rig-lm-t-rouge'])
    expect(muet!.querySelector('.rig-parametres__mot')!.className).toBe('rig-parametres__mot rig-lm-t-rouge')

    // La premiere a regler s'ouvre : frise, ce qui bloque, le conseil, le geste.
    expect(ouverte(container)).toBe(jud)
    expect(tete(jud!).getAttribute('aria-expanded')).toBe('true')
    expect([...jud!.querySelectorAll('.rig-parametres__pas')].map((p) => p.className.split(' ')[1])).toEqual([
      'rig-parametres__pas--ok', 'rig-parametres__pas--inconnu', 'rig-parametres__pas--ok', 'rig-parametres__pas--bloque',
    ])
    expect(jud!.querySelectorAll('.rig-parametres__pas')[3]!.getAttribute('aria-label')).toBe(`Activé : ${DESACTIVE}`)
    expect(jud!.querySelector('.rig-parametres__bloque')!.textContent).toBe(`Bloque à Activé — ${DESACTIVE}`)
    expect(jud!.querySelector('.rig-parametres__suite')!.textContent).toBe('Activez-le pour que les agents puissent le choisir.')
    expect(screen.getByRole('button', { name: 'Activer' }).className).toBe('rig-bouton rig-bouton--fort')
    expect(container.querySelector('.rig-parametres__actuel b')!.textContent).toBe('Accueil — Canon DR-S150')
  })

  it('un clic ouvre une ligne ; « Choisir ce scanner » la retient ; un scanner a regler n\'offre pas le choix', async () => {
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, scanners: [accueil, etage, judiciaire] }),
      'EcranParametres.ChoisirScanner': (nom): ScannerChoisi => ({ choisi: nom as string, rigV2: null }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(3))
    expect(screen.queryByRole('button', { name: 'Choisir ce scanner' })).toBeNull()

    const deuxieme = lignes(container)[1]!
    fireEvent.click(tete(deuxieme))
    expect(ouverte(container)).toBe(deuxieme)
    expect(deuxieme.querySelector('.rig-parametres__pret')!.textContent).toBe('Les quatre étapes sont franchies.')
    fireEvent.click(screen.getByRole('button', { name: 'Choisir ce scanner' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__actuel b')!.textContent).toBe('2e étage — Canon DR-C230'))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.ChoisirScanner', etage.nom)
    expect(deuxieme.querySelector('.rig-parametres__choisi')!.textContent).toBe('Votre scanner')
    expect(screen.queryByRole('button', { name: 'Choisir ce scanner' })).toBeNull()
    // Ecrit dans la fiche RIG v2 : aucun avertissement.
    expect(container.querySelector('.rig-parametres__actuel [role="alert"]')).toBeNull()

    // Un second clic referme.
    fireEvent.click(tete(deuxieme))
    expect(ouverte(container)).toBeNull()
  })

  it('le choix que RIG v2 n\'a pas pris : retenu quand meme, la raison sous « Votre scanner »', async () => {
    const motif = 'Votre compte (banc) n\'existe pas dans RIG v2 pour ce greffe : la numérisation de RIG v2 ne connaîtra pas votre scanner.'
    pont({
      'EcranParametres.Scanners': () => ({ ...vue, choisi: '', scanners: [etage] }),
      'EcranParametres.ChoisirScanner': (nom): ScannerChoisi => ({ choisi: nom as string, rigV2: motif }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(1))
    fireEvent.click(tete(lignes(container)[0]!))
    fireEvent.click(screen.getByRole('button', { name: 'Choisir ce scanner' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__actuel [role="alert"]')!.textContent).toBe(motif))
    expect(container.querySelector('.rig-parametres__actuel b')!.textContent).toBe('2e étage — Canon DR-C230')
  })

  it('le scanner retenu qui ne marche plus : son nom en rouge et la raison, sous « Votre scanner »', async () => {
    pont({ 'EcranParametres.Scanners': () => ({ ...vue, choisi: rcs.nom }) })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(4))
    const actuel = container.querySelector('.rig-parametres__actuel')!
    expect(actuel.querySelector('b')!.className).toBe('rig-parametres__nom--alerte')
    expect(actuel.querySelector('.rig-parametres__alerte')!.textContent).toBe(MUET)
  })

  it('sans serveur : « exemple » ; Windows muet : la raison ; « Relire la liste » relit', async () => {
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, mode: 'demo', choisi: '', echecPoste: 'Windows n\'a pas rendu les scanners de ce poste en 5 secondes.' }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(4))
    expect(container.querySelector('.rig-eg-note[role="note"]')!.textContent).toMatch(/Scanners de démonstration/)
    expect(container.querySelector('.rig-eg-note[role="alert"]')!.textContent).toMatch(/en 5 secondes/)
    expect(container.querySelector('.rig-parametres__vide')!.textContent).toBe('Aucun scanner choisi')

    fireEvent.click(screen.getByRole('button', { name: 'Relire la liste' }))
    await waitFor(() => expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.Scanners')).toHaveLength(2))
  })

  it('« Activer » active puis relit la liste ; le scanner passe dans les prets', async () => {
    let actif = false
    const faux = pont({
      'EcranParametres.Scanners': () => (actif
        ? { ...vue, scanners: [{ ...judiciaire, motif: null, gestes: [], suite: null, etapes: [ok('Réseau'), inconnu('Pilote'), ok('Déclaré'), ok('Activé')] }] }
        : { ...vue, scanners: [judiciaire] }),
      'EcranParametres.ActiverScanner': (): ScannerActive => { actif = true; return { active: true, motif: null } },
    })
    const { container } = render(<EcranParametres />)
    fireEvent.click(await screen.findByRole('button', { name: 'Activer' }))
    // Elle reste ouverte : ses quatre etapes franchies, et le choix qu'elle offre maintenant.
    await waitFor(() => expect(lignes(container)[0]?.className).toContain('rig-parametres__ligne--pret'))
    expect(lignes(container)[0]!.querySelector('.rig-parametres__pret')!.textContent).toBe('Les quatre étapes sont franchies.')
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.ActiverScanner', judiciaire.nom)
    expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.Scanners')).toHaveLength(2)
    expect(screen.queryByRole('button', { name: 'Activer' })).toBeNull()
  })

  it('« Activer » refuse : la raison s\'affiche, rien ne change', async () => {
    const motif = 'Seul un agent d\'Amitel active un scanner du greffe, comme dans « Gestion des scanners » de RIG v2.'
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, scanners: [judiciaire] }),
      'EcranParametres.ActiverScanner': (): ScannerActive => ({ active: false, motif }),
    })
    const { container } = render(<EcranParametres />)
    fireEvent.click(await screen.findByRole('button', { name: 'Activer' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__refus')!.textContent).toBe(motif))
    expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.Scanners')).toHaveLength(1)
  })

  it('« Rechercher » parcourt les plages ; l\'imprimante trouvee entre dans l\'onglet Imprimantes, son anneau et ses compteurs', async () => {
    let lectures = 0
    const enCours: VueRecherche = { plages: '172.20.4.0/22', total: 1022, faites: 0, appareils: [], autres: 0, finie: false, echec: null }
    const faux = pont({
      'EcranParametres.LancerRecherche': (): VueRecherche => enCours,
      'EcranParametres.EtatRecherche': (): VueRecherche => {
        lectures++
        // La lecture au montage : aucune recherche. Puis la recherche avance, et finit.
        if (lectures === 1) return aucuneRecherche
        if (lectures === 2) return { ...enCours, faites: 400, appareils: [imprimante] }
        return { ...enCours, faites: 1022, appareils: [imprimante], autres: 12, finie: true }
      },
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(4))
    expect((screen.getByLabelText('Plages d\'adresses') as HTMLInputElement).value).toBe('172.20.4.0/22')
    fireEvent.click(onglet(/^Imprimantes/))
    expect(container.querySelector('.rig-parametres__liste .rig-vide')!.textContent).toBe('Lancez la recherche (F5) : les imprimantes se trouvent sur le réseau.')

    fireEvent.click(screen.getByRole('button', { name: 'Rechercher les scanners et imprimantes' }))
    await waitFor(() => expect((screen.getByRole('button', { name: 'Recherche en cours…' }) as HTMLButtonElement).disabled).toBe(true))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.LancerRecherche', '172.20.4.0/22')

    await waitFor(() => expect(container.querySelector('.rig-parametres__avancement')!.textContent)
      .toBe('Recherche en cours · 400 / 1022 adresses · 1 appareil(s)'))
    await waitFor(() => expect(container.querySelector('.rig-parametres__avancement')!.textContent)
      .toBe('Terminée · 1022 adresse(s) parcourue(s) · 1 appareil(s) · 12 autre(s) écarté(s) (postes, serveurs)'))
    expect(noms(container)).toEqual(['RICOH IM C3000'])
    expect(compteurs(onglet(/^Imprimantes/))).toBe('0 prêtes1 à régler0 introuv.')
    // L'anneau : tout l'arc orange (a regler), rien en vert ni en rouge.
    const arcs = [...onglet(/^Imprimantes/).querySelectorAll('.rig-parametres__arc')].map((a) => `${a.getAttribute('class')!.split('--')[1]}:${a.getAttribute('stroke-dasharray')}`)
    expect(arcs).toEqual(['pret:0.00 100.00', 'regler:100.00 0.00', 'introuvable:0.00 100.00'])
    const ricoh = lignes(container)[0]!
    expect(ricoh.querySelector('.rig-parametres__detail')!.textContent).toBe('172.20.4.89 · rigedition2.amitel.local')
    expect(ricoh.querySelector('.rig-parametres__bloque')!.textContent).toBe('Bloque à Déclaré — Inconnue de RIG pour ce greffe.')
    expect(ricoh.querySelector('.rig-parametres__suite')!.textContent).toMatch(/^Déclarez-la dans les imprimantes du greffe/)
    // L'imprimante ne s'ajoute pas aux scanners, et les quatre scanners du pont, que la recherche n'a pas trouves, sont masques.
    expect(compteurs(onglet(/^Scanners/))).toBe('0 prêts0 à régler0 introuv.')
    expect(screen.getByRole('button', { name: 'Montrer les 4 scanner(s) non détecté(s)' })).toBeTruthy()

    // Finie : la relecture s'arrete.
    const avant = lectures
    await new Promise((r) => setTimeout(r, 900))
    expect(lectures).toBe(avant)
  })

  it('apres la recherche, seuls les scanners trouves sur le reseau ; « Montrer » remontre les non detectes, et les remasque', async () => {
    const trouve: AppareilPropose = { ...imprimante, adresse: '192.0.2.12', sorte: 'Scanner', libelle: 'Judiciaire', nomGreffe: judiciaire.nom,
      etapes: judiciaire.etapes!, gestes: ['activer'] }
    pont({
      'EcranParametres.EtatRecherche': (): VueRecherche =>
        ({ plages: '172.20.4.0/22', total: 1022, faites: 1022, appareils: [trouve, imprimante], autres: 3, finie: true, echec: null }),
    })
    const { container } = render(<EcranParametres />)
    // La recherche deja faite (elle survit a la fermeture de l'ecran) : le scanner du greffe trouve a son adresse, rien d'autre.
    await waitFor(() => expect(noms(container)).toEqual(['Judiciaire — Canon DR-S150']))
    expect(compteurs(onglet(/^Scanners/))).toBe('0 prêts1 à régler0 introuv.')
    // Sa ligne reste celle du pont : « Activer » vise son nom de pilote.
    expect(screen.getByRole('button', { name: /^Activer/ })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Montrer les 3 scanner(s) non détecté(s)' }))
    expect(noms(container)).toEqual(['Accueil — Canon DR-S150', 'Judiciaire — Canon DR-S150', 'HP Scan', 'Service RCS — Canon DR-S350NW'])
    fireEvent.click(screen.getByRole('button', { name: 'Seulement ce qui est détecté' }))
    expect(noms(container)).toEqual(['Judiciaire — Canon DR-S150'])

    // Aucun scanner trouve : la liste le dit, au lieu de « le greffe n'en declare pas ».
    retirerFauxPont()
    cleanup()
    pont({ 'EcranParametres.EtatRecherche': (): VueRecherche =>
      ({ plages: '172.20.4.0/22', total: 1022, faites: 1022, appareils: [imprimante], autres: 0, finie: true, echec: null }) })
    const vide = render(<EcranParametres />)
    await waitFor(() => expect(vide.container.querySelector('.rig-parametres__liste .rig-vide')?.textContent).toBe('Aucun scanner trouvé sur ces plages.'))
  })

  it('cliquer un onglet change la liste : chacun commence par ce qui n\'est qu\'a lui, les multifonctions en bas sous leur intertitre', async () => {
    const scanSeul: AppareilPropose = { ...imprimante, adresse: '172.20.5.31', sorte: 'Scanner', libelle: 'CANON DR-S150', modele: 'CANON DR-S150',
      etapes: [ok('Réseau'), ko('Pilote', 'Aucune source du pilote TWAIN pour 172.20.5.31 sur ce poste.'), ko('Déclaré', 'Absent des scanners du greffe.'), ko('Activé', 'Pas encore déclaré.')] }
    const commeScanner = { etapes: [ok('Réseau'), ko('Pilote', 'Aucune source du pilote TWAIN pour 172.20.4.38 sur ce poste.'), ko('Déclaré', 'Absent.'), ko('Activé', 'Pas encore déclaré.')], suite: 'Installez le pilote du scanner.', gestes: [] }
    const commeImprimante = { etapes: [ok('Réseau'), ko('Pilote', 'Pas installée sur ce poste : Windows n\'a aucune file vers cette adresse.'), ko('Déclaré', 'Inconnue.'), ko('Activé', 'Pas encore déclarée.')], suite: 'Installez-la dans Windows.', gestes: [] }
    const mfp: AppareilPropose = { ...imprimante, adresse: '172.20.4.38', sorte: 'Multifonction', libelle: 'HP Color Laser MFP 179fnw', modele: 'HP Color Laser MFP 179fnw',
      etapes: commeImprimante.etapes, suite: commeImprimante.suite, gestes: [], commeScanner, commeImprimante }
    pont({
      'EcranParametres.Scanners': () => ({ ...vue, scanners: [] }),
      'EcranParametres.EtatRecherche': (): VueRecherche =>
        ({ plages: '172.20.4.0/22', total: 1022, faites: 1022, appareils: [scanSeul, mfp, imprimante], autres: 0, finie: true, echec: null }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(noms(container)).toEqual(['CANON DR-S150', 'HP Color Laser MFP 179fnw']))
    const intertitre = () => container.querySelector('.rig-parametres__groupe')?.textContent
    expect(intertitre()).toBe('Multifonctions · aussi dans l\'onglet Imprimantes')
    // L'intertitre est juste avant la premiere multifonction.
    expect(container.querySelector('.rig-parametres__groupe')!.nextElementSibling!.textContent).toContain('HP Color Laser MFP 179fnw')
    // Onglet Scanners : la multifonction bloque a son pilote de NUMERISATION.
    fireEvent.click(tete(lignes(container)[1]!))
    expect(ouverte(container)!.querySelector('.rig-parametres__bloque')!.textContent)
      .toBe('Bloque à Pilote — Aucune source du pilote TWAIN pour 172.20.4.38 sur ce poste.')

    fireEvent.click(onglet(/^Imprimantes/))
    expect(noms(container)).toEqual(['RICOH IM C3000', 'HP Color Laser MFP 179fnw'])
    expect(intertitre()).toBe('Multifonctions · aussi dans l\'onglet Scanners')
    // Onglet Imprimantes : la meme multifonction bloque a sa file d'IMPRESSION de Windows.
    fireEvent.click(tete(lignes(container)[1]!))
    expect(ouverte(container)!.querySelector('.rig-parametres__bloque')!.textContent)
      .toBe('Bloque à Pilote — Pas installée sur ce poste : Windows n\'a aucune file vers cette adresse.')
  })

  it('Entree dans « Plages d\'adresses » lance la recherche, F5 aussi depuis la liste (ClavierCheck) ; une lettre dans le champ reste au champ', async () => {
    const faux = pont({ 'EcranParametres.LancerRecherche': (p): VueRecherche => ({ ...aucuneRecherche, plages: p as string, total: 254 }) })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(4))
    const plages = screen.getByLabelText('Plages d\'adresses')
    fireEvent.change(plages, { target: { value: '10.0.0.0/24' } })
    fireEvent.keyDown(plages, { key: 'i' })
    expect(onglet(/^Scanners/).getAttribute('aria-selected')).toBe('true')
    fireEvent.keyDown(plages, { key: 'Enter' })
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranParametres.LancerRecherche', '10.0.0.0/24'))

    retirerFauxPont()
    cleanup()
    const autre = pont({ 'EcranParametres.LancerRecherche': (): VueRecherche => ({ ...aucuneRecherche, plages: '172.20.4.0/22', total: 1022 }) })
    const rendu = render(<EcranParametres />)
    await waitFor(() => expect(lignes(rendu.container)).toHaveLength(4))
    const evenement = fireEvent.keyDown(tete(lignes(rendu.container)[0]!), { key: 'F5' })
    expect(evenement).toBe(false) // F5 consommee : la fenetre ne recharge pas la V3.
    await waitFor(() => expect(autre.appels).toHaveBeenCalledWith('EcranParametres.LancerRecherche', '172.20.4.0/22'))
  })

  it('au clavier : fleches, Espace, N et Maj+N, Entree, S et I', async () => {
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, choisi: '', scanners: [accueil, judiciaire, rcs, poste] }),
      'EcranParametres.ChoisirScanner': (nom): ScannerChoisi => ({ choisi: nom as string, rigV2: null }),
      'EcranParametres.ActiverScanner': (): ScannerActive => ({ active: false, motif: 'Refusé.' }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(4))
    const [acc, jud, hp, muet] = lignes(container)
    expect(ouverte(container)).toBe(jud)

    // N : la suivante a regler, ouverte ; on fait le tour ; Maj+N revient.
    fireEvent.keyDown(tete(jud!), { key: 'n' })
    expect(ouverte(container)).toBe(hp)
    expect(document.activeElement).toBe(tete(hp!))
    fireEvent.keyDown(tete(hp!), { key: 'N', shiftKey: true })
    expect(ouverte(container)).toBe(jud)
    fireEvent.keyDown(tete(jud!), { key: 'n' })
    fireEvent.keyDown(tete(hp!), { key: 'n' })
    expect(ouverte(container)).toBe(muet)
    fireEvent.keyDown(tete(muet!), { key: 'n' })
    expect(ouverte(container)).toBe(jud)

    // Fleches : la selection bouge, Espace ouvre ou referme.
    fireEvent.keyDown(tete(jud!), { key: 'ArrowUp' })
    expect(document.activeElement).toBe(tete(acc!))
    expect(acc!.className).toContain('rig-parametres__ligne--selection')
    fireEvent.keyDown(tete(acc!), { key: ' ' })
    expect(ouverte(container)).toBe(acc)
    fireEvent.keyDown(tete(acc!), { key: ' ' })
    expect(ouverte(container)).toBeNull()

    // Entree : sur un scanner pret, le choisir ; sur un desactive, l'activer.
    fireEvent.keyDown(tete(acc!), { key: 'Enter' })
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranParametres.ChoisirScanner', accueil.nom))
    fireEvent.keyDown(tete(acc!), { key: 'ArrowDown' })
    fireEvent.keyDown(tete(jud!), { key: 'Enter' })
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranParametres.ActiverScanner', judiciaire.nom))

    // S et I : les onglets. Le focus suit l'onglet (la ligne qui l'avait est partie) : le clavier reste dans l'ecran.
    fireEvent.keyDown(tete(jud!), { key: 'i' })
    expect(onglet(/^Imprimantes/).getAttribute('aria-selected')).toBe('true')
    expect(document.activeElement).toBe(onglet(/^Imprimantes/))
    fireEvent.keyDown(document.activeElement!, { key: 's' })
    expect(onglet(/^Scanners/).getAttribute('aria-selected')).toBe('true')
    expect(document.activeElement).toBe(onglet(/^Scanners/))
  })

  it('T reteste un appareil muet trouve sur le reseau ; « Ajouter par adresse » l\'ajoute ou dit pourquoi', async () => {
    const muet: AppareilPropose = {
      ...imprimante, adresse: '172.20.4.91', libelle: 'Amitel Plieuse12', gestes: ['tester'],
      etapes: [ko('Réseau', 'Ne répond pas sur le réseau (172.20.4.91).'), ok('Pilote'), ok('Déclaré'), ok('Activé')],
    }
    const autreAppareil: AppareilPropose = {
      ...imprimante, adresse: '172.20.5.27', sorte: 'Autre', libelle: 'srv-fichiers', modele: null, gestes: [],
      etapes: [ok('Réseau')], suite: 'Ni scanner ni imprimante reconnus à cette adresse.',
    }
    const faux = pont({
      'EcranParametres.TesterAdresse': (adresse): VueRecherche => (adresse === 'inconnu.local'
        ? { ...aucuneRecherche, echec: '« inconnu.local » : ni une adresse IPv4, ni un nom que le DNS connaît.' }
        : { ...aucuneRecherche, appareils: adresse === '172.20.5.27' ? [muet, autreAppareil] : [muet] }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(lignes(container)).toHaveLength(4))
    // « Ajouter par adresse » est un bouton : il ouvre son champ sur place, le curseur dedans.
    expect(screen.queryByLabelText('Ajouter par adresse')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Ajouter par adresse' }))
    const champ = screen.getByLabelText('Ajouter par adresse') as HTMLInputElement
    expect(document.activeElement).toBe(champ)

    fireEvent.change(champ, { target: { value: 'inconnu.local' } })
    fireEvent.click(screen.getByRole('button', { name: 'Tester' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__refus')!.textContent).toMatch(/^« inconnu\.local »/))
    expect(champ.value).toBe('inconnu.local')

    fireEvent.change(champ, { target: { value: '172.20.4.91' } })
    fireEvent.keyDown(champ, { key: 'Enter' })
    await waitFor(() => expect(champ.value).toBe(''))
    expect(container.querySelector('.rig-parametres__refus')).toBeNull()
    fireEvent.click(onglet(/^Imprimantes/))
    const plieuse = lignes(container)[0]!
    expect(plieuse.className).toContain('rig-parametres__ligne--introuvable')
    fireEvent.keyDown(tete(plieuse), { key: 'ArrowDown' })
    fireEvent.keyDown(tete(plieuse), { key: 't' })
    await waitFor(() => expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.TesterAdresse' && c[1] === '172.20.4.91')).toHaveLength(2))

    // Un appareil ni scanner ni imprimante : dans les deux onglets, « non reconnu ».
    fireEvent.change(champ, { target: { value: '172.20.5.27' } })
    fireEvent.keyDown(champ, { key: 'Enter' })
    await waitFor(() => expect(noms(container)).toContain('srv-fichiers'))
    const srv = lignes(container).find((l) => l.textContent!.includes('srv-fichiers'))!
    expect(srv.querySelector('.rig-parametres__mot')!.textContent).toBe('non reconnu')
    fireEvent.click(onglet(/^Scanners/))
    expect(noms(container)).toContain('srv-fichiers')

    // Echap dans le champ le referme ; le focus revient au bouton qui l'a ouvert (le clavier reste dans l'ecran).
    fireEvent.keyDown(champ, { key: 'Escape' })
    expect(screen.queryByLabelText('Ajouter par adresse')).toBeNull()
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Ajouter par adresse' }))
  })

  it('« Installer le pilote » sur une imprimante sans file Windows : refuse, la raison ; reussi, l\'etape Pilote passe au vert', async () => {
    const SANS_FILE = 'Pas installée sur ce poste : Windows n\'a aucune file vers cette adresse.'
    const plieuse: AppareilPropose = {
      ...imprimante, adresse: '172.20.4.11', nomReseau: 'amitelplieuse11.intranet.com', libelle: 'amitelplieuse11',
      modele: 'HP ETHERNET MULTI-ENVIRONMENT', gestes: ['installer'],
      etapes: [ok('Réseau'), ko('Pilote', SANS_FILE), ko('Déclaré', 'Inconnue de RIG pour ce greffe.'), ko('Activé', 'Pas encore déclarée.')],
      suite: '« Installer le pilote » crée sa file dans Windows sur ce serveur, vers 172.20.4.11 : Windows demande un compte administrateur.',
    }
    const installee: AppareilPropose = {
      ...plieuse, gestes: [], etapes: [ok('Réseau'), ok('Pilote', 'Installée sur ce poste : amitelplieuse11.'), ko('Déclaré', 'Inconnue de RIG pour ce greffe.'), ko('Activé', 'Pas encore déclarée.')],
      suite: 'Déclarez-la dans les imprimantes du greffe (RIG v2) sous le nom de sa file : amitelplieuse11.',
    }
    const trouvee: VueRecherche = { plages: '172.20.4.0/22', total: 1022, faites: 1022, appareils: [plieuse], autres: 0, finie: true, echec: null }
    const REFUS = 'Installation annulée : Windows installe une imprimante avec un compte administrateur, et il n\'a pas eu son accord.'
    let installations = 0
    let rendre: (v: VueRecherche) => void = () => {}
    const faux = pont({
      'EcranParametres.EtatRecherche': () => trouvee,
      'EcranParametres.InstallerImprimante': (): VueRecherche | Promise<VueRecherche> => (++installations === 1
        ? { ...trouvee, echec: REFUS }
        : new Promise<VueRecherche>((r) => { rendre = r })),
    })
    const { container } = render(<EcranParametres />)
    // Apres une recherche, l'onglet Scanners ne garde que ce qu'elle a trouve : aucun scanner ici.
    await waitFor(() => expect(container.querySelector('.rig-parametres__avancement')).not.toBeNull())
    fireEvent.click(onglet(/^Imprimantes/))
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Pilote'))
    expect(ouverte(container)!.querySelector('.rig-parametres__suite')!.textContent).toBe(plieuse.suite)

    // Refuse : la raison s'affiche, le bouton reste.
    fireEvent.click(screen.getByRole('button', { name: 'Installer le pilote' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__refus')!.textContent).toBe(REFUS))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.InstallerImprimante', '172.20.4.11')
    expect(container.querySelectorAll('.rig-parametres__refus')).toHaveLength(1)

    // Entree le rejoue : pendant que Windows installe, le bouton le dit ; puis l'etape Pilote est franchie, le bouton part.
    fireEvent.focus(tete(ouverte(container)!))
    fireEvent.keyDown(tete(ouverte(container)!), { key: 'Enter' })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Installation en cours…' })).toBeTruthy())
    expect(container.querySelector('.rig-parametres__refus')).toBeNull()
    rendre({ ...trouvee, appareils: [installee] })
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Déclaré'))
    expect(screen.queryByRole('button', { name: /Installer le pilote|Installation en cours/ })).toBeNull()
    expect(installations).toBe(2)
  })

  it('« Déclarer à RIG » sur une imprimante installée que RIG ne connaît pas : refusé, la raison ; réussi, les quatre étapes franchies', async () => {
    const installee: AppareilPropose = {
      ...imprimante, adresse: '172.20.4.11', nomReseau: 'amitelplieuse11.intranet.com', libelle: 'amitelplieuse11',
      modele: 'HP ETHERNET MULTI-ENVIRONMENT', gestes: ['declarer'],
      etapes: [ok('Réseau'), ok('Pilote', 'Installée sur ce poste : amitelplieuse11.'), ko('Déclaré', 'Inconnue de RIG pour ce greffe.'), ko('Activé', 'Pas encore déclarée.')],
      suite: '« Déclarer à RIG » l\'ajoute aux imprimantes du greffe (RIG v2) sous le nom de sa file : amitelplieuse11.',
    }
    const declaree: AppareilPropose = {
      ...installee, gestes: [], suite: null,
      etapes: [ok('Réseau'), ok('Pilote', 'Installée sur ce poste : amitelplieuse11.'), ok('Déclaré', 'Connue de RIG sous « amitelplieuse11 ».'),
               ok('Activé', 'Proposée aux agents dans le panneau des éditions.')],
    }
    const trouvee: VueRecherche = { plages: '172.20.4.0/22', total: 1022, faites: 1022, appareils: [installee], autres: 0, finie: true, echec: null }
    const REFUS = 'Seul un agent d\'Amitel déclare une imprimante au greffe, comme dans « Gestion des imprimantes » de RIG v2.'
    let declarations = 0
    let rendre: (v: VueRecherche) => void = () => {}
    const faux = pont({
      'EcranParametres.EtatRecherche': () => trouvee,
      'EcranParametres.DeclarerImprimante': (): VueRecherche | Promise<VueRecherche> => (++declarations === 1
        ? { ...trouvee, echec: REFUS }
        : new Promise<VueRecherche>((r) => { rendre = r })),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(container.querySelector('.rig-parametres__avancement')).not.toBeNull())
    fireEvent.click(onglet(/^Imprimantes/))
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Déclaré'))
    expect(ouverte(container)!.querySelector('.rig-parametres__suite')!.textContent).toBe(installee.suite)

    // Refusé : la raison s'affiche, le bouton reste.
    fireEvent.click(screen.getByRole('button', { name: 'Déclarer à RIG' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__refus')!.textContent).toBe(REFUS))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.DeclarerImprimante', '172.20.4.11')
    expect(faux.appels).not.toHaveBeenCalledWith('EcranParametres.InstallerImprimante', expect.anything())

    // Entrée le rejoue : pendant la déclaration, le bouton le dit ; puis les quatre étapes sont franchies, le bouton part.
    fireEvent.focus(tete(ouverte(container)!))
    fireEvent.keyDown(tete(ouverte(container)!), { key: 'Enter' })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Déclaration en cours…' })).toBeTruthy())
    expect(container.querySelector('.rig-parametres__refus')).toBeNull()
    rendre({ ...trouvee, appareils: [declaree] })
    await waitFor(() => expect(container.textContent).toContain('Les quatre étapes sont franchies.'))
    expect(screen.queryByRole('button', { name: /Déclarer à RIG|Déclaration en cours/ })).toBeNull()
    expect(declarations).toBe(2)
  })

  it('« Installer le pilote » sur un scanner Canon du greffe : sans assistant ni presse-papiers ; refus en haut ; fait, la liste se relit et PILOTE passe au vert', async () => {
    // conv-2467 : « ça m'ouvre un wizard et tout c galere c mieu de passer par CLI sans faire chier le user » -- plus d'adresse a
    // coller : le pont installe le pilote en silencieux et enregistre le scanner, l'ecran attend, puis relit.
    const SANS_SOURCE = 'Aucune source du pilote TWAIN pour 172.20.6.218 sur ce poste.'
    const SUITE = '« Installer le pilote » installe le pilote Canon sans assistant et enregistre le scanner 172.20.6.218 sur ce poste : Windows demande seulement l\'accord d\'un compte administrateur.'
    const canon: ScannerPropose = {
      nom: 'DR-S150 JU410922:172.20.6.218', libelle: 'DR-S150 JU410922:172.20.6.218', groupe: 'Scanners du greffe', motif: DESACTIVE,
      etapes: [ok('Réseau'), ko('Pilote', SANS_SOURCE), ok('Déclaré'), ko('Activé', DESACTIVE)], adresse: '172.20.6.218',
      suite: SUITE, gestes: ['installer', 'activer'],
    }
    const pilote: ScannerPropose = { ...canon, etapes: [ok('Réseau'), ok('Pilote'), ok('Déclaré'), ko('Activé', DESACTIVE)], suite: null, gestes: ['activer'] }
    const REFUS = 'Installation annulée : Windows installe un pilote avec un compte administrateur, et il n\'a pas eu son accord.'
    const FAIT = 'Pilote Canon installé, sans assistant : le scanner 172.20.6.218 est enregistré sur ce poste.'
    const copies: string[] = []
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: (t: string) => { copies.push(t); return Promise.resolve() } }, configurable: true })
    let installations = 0
    let rendre: (v: ScannerInstalle) => void = () => {}
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, choisi: '', scanners: [installations >= 2 ? pilote : canon] }),
      'EcranParametres.EtatRecherche': () => ({ ...aucuneRecherche, plages: '172.20.4.0/22' }),
      'EcranParametres.RelireRecherche': () => ({ ...aucuneRecherche, plages: '172.20.4.0/22' }),
      'EcranParametres.InstallerScanner': (): ScannerInstalle | Promise<ScannerInstalle> => (++installations === 1
        ? { installe: false, motif: REFUS }
        : new Promise<ScannerInstalle>((r) => { rendre = r })),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Pilote'))
    expect(ouverte(container)!.querySelector('.rig-parametres__suite')!.textContent).toBe(SUITE)
    // L'etape qui bloque d'abord : « Installer le pilote » est le geste principal, « Activer » vient a cote.
    expect(screen.getByRole('button', { name: /^Installer le pilote/ }).className).toContain('rig-bouton--fort')

    // Refusé : la raison en haut, rien dans la fiche, rien copié (plus d'adresse à coller).
    fireEvent.click(screen.getByRole('button', { name: /^Installer le pilote/ }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__refus')!.textContent).toBe(REFUS))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.InstallerScanner', canon.nom, '172.20.6.218')
    expect(container.querySelector('.rig-parametres__avis')).toBeNull()

    // Entrée le rejoue : pendant l'installation, le bouton le dit ; faite, la liste se relit (scanners ET recherche), PILOTE est
    // franchie, le bouton part, ce qui a été fait s'affiche dans la fiche.
    fireEvent.focus(tete(ouverte(container)!))
    fireEvent.keyDown(tete(ouverte(container)!), { key: 'Enter' })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Installation en cours…' })).toBeTruthy())
    expect(container.querySelector('.rig-parametres__refus')).toBeNull()
    const lectures = faux.appels.mock.calls.filter((c: unknown[]) => c[0] === 'EcranParametres.Scanners').length
    rendre({ installe: true, motif: FAIT })
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Activé'))
    expect(faux.appels.mock.calls.filter((c: unknown[]) => c[0] === 'EcranParametres.Scanners').length).toBe(lectures + 1)
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.RelireRecherche')
    expect(ouverte(container)!.querySelector('.rig-parametres__avis[role="status"]')?.textContent).toBe(FAIT)
    expect(screen.queryByRole('button', { name: /^Installer le pilote|Installation en cours/ })).toBeNull()
    expect(copies).toEqual([])
  })

  it('un geste dont le pont échoue (méthode inconnue du C#) : la raison en haut, et la liste ne reste pas bloquée', async () => {
    // conv-2467, « le bouton marche pas ? » : une promesse rejetee laissait le geste en cours -- le bouton restait « Installation en
    // cours… » et plus aucun geste de la liste ne partait, sans un mot.
    const canon: ScannerPropose = {
      nom: 'DR-S350NW JU5:172.20.64.28', libelle: 'DR-S350NW JU5:172.20.64.28', groupe: 'Scanners du greffe', motif: DESACTIVE,
      etapes: [ok('Réseau'), ko('Pilote', 'Aucune source.'), ok('Déclaré'), ko('Activé', DESACTIVE)], adresse: '172.20.64.28',
      suite: 'Installez son pilote.', gestes: ['installer', 'activer'],
    }
    const INCONNUE = 'Aucune methode [JSInvokable("EcranParametres.InstallerScanner")] dans le pont.'
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, choisi: '', scanners: [canon] }),
      'EcranParametres.InstallerScanner': () => { throw new Error(INCONNUE) },
      'EcranParametres.ActiverScanner': (): ScannerActive => ({ active: false, motif: 'Refusé par le test.' }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Pilote'))

    fireEvent.click(screen.getByRole('button', { name: /^Installer le pilote/ }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__refus')?.textContent).toBe(`EcranParametres.InstallerScanner : ${INCONNUE}`))
    expect(screen.queryByRole('button', { name: 'Installation en cours…' })).toBeNull()

    // La liste repond encore : « Activer » part, et sa propre raison remplace la precedente.
    fireEvent.click(screen.getByRole('button', { name: /^Activer/ }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranParametres.ActiverScanner', canon.nom))
    await waitFor(() => expect(container.querySelector('.rig-parametres__refus')?.textContent).toBe('Refusé par le test.'))
  })

  it('« Déclarer à RIG » sur un scanner trouvé dont le pilote a la source : le pont du scanner, pas celui de l\'imprimante', async () => {
    const SOURCE = 'Une source du pilote TWAIN existe pour 172.20.5.40 sur ce poste.'
    const trouve: AppareilPropose = {
      adresse: '172.20.5.40', nomReseau: null, sorte: 'Scanner', libelle: 'Canon DR-S150', modele: 'Canon DR-S150', services: ['ping', 'page web'],
      nomGreffe: null, gestes: ['declarer'],
      etapes: [ok('Réseau'), ok('Pilote', SOURCE), ko('Déclaré', 'Absent des scanners du greffe.'), ko('Activé', 'Pas encore déclaré.')],
      suite: '« Déclarer à RIG » l\'ajoute aux scanners du greffe sous le nom que lui donne son pilote, désactivé, comme la numérisation de RIG v2.',
    }
    const declare: AppareilPropose = {
      ...trouve, nomGreffe: 'DR-S150 JU499999:172.20.5.40', gestes: ['activer'], suite: 'Activez-le pour que les agents puissent le choisir.',
      etapes: [ok('Réseau'), ok('Pilote', SOURCE), ok('Déclaré', 'Déclaré au greffe sous « DR-S150 JU499999:172.20.5.40 ».'), ko('Activé', DESACTIVE)],
    }
    const trouvee: VueRecherche = { plages: '172.20.4.0/22', total: 1022, faites: 1022, appareils: [trouve], autres: 0, finie: true, echec: null }
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, choisi: '', scanners: [] }),
      'EcranParametres.EtatRecherche': () => trouvee,
      'EcranParametres.DeclarerScanner': (): VueRecherche => ({ ...trouvee, appareils: [declare] }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Déclaré'))
    expect(ouverte(container)!.querySelector('.rig-parametres__suite')!.textContent).toBe(trouve.suite)

    fireEvent.click(screen.getByRole('button', { name: /^Déclarer à RIG/ }))
    await waitFor(() => expect(ouverte(container)?.textContent).toContain('Bloque à Activé'))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.DeclarerScanner', '172.20.5.40')
    expect(faux.appels).not.toHaveBeenCalledWith('EcranParametres.DeclarerImprimante', expect.anything())
    expect(screen.getByRole('button', { name: /^Activer/ })).toBeTruthy()
  })
})

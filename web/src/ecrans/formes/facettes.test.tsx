// Les filtres que les lignes d'un ecran genere offrent a la barre (facettes.ts), sur le scenario de la maquette choisie : « Diligences RCS ».
import { afterEach, describe, expect, it } from 'vitest'
import { act, cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { oublierRepliCriteres } from '../../composants/ListeModerne'

afterEach(() => { cleanup(); retirerFauxPont() })

const ligne = (id: string, nom: string, numero: string, suite: string, etat = 'AFaire'): LigneEcranVue =>
  ({ nom, precisions: `Dossier RCS ${numero} · ${suite}`, groupe: 'Diligences', etat, faites: [], id })
const listeDeTravail = [
  ligne('1', 'BANDE JAUNE', '2024 B 00408', 'en cours'), ligne('2', 'ATRIA GROUPE', '2024 B 00378', 'en cours', 'Modifiee'),
  ligne('3', 'NOVEA', '2023 D 00713', 'clôturée'),
]
const trouvee = ligne('9', 'GREEN CATCH', '2001 D 00594', 'clôturée')
const diligences: DescripteurEcranVue = {
  code: 'PROC_MDIL', titre: 'Diligences RCS', forme: 'Fiche', sujet: 'diligences', recherche: 'Rechercher une diligence…', criteres: [],
  valider: 'Enregistrer', rang: 1, groupes: ['Diligences'], marches: [], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  etats: [{ code: 'AFaire', libelle: 'À modifier', icone: 'a-traiter' }, { code: 'Modifiee', libelle: 'Modifiée', icone: 'validee' }],
}

async function ouvrir(travail = listeDeTravail) {
  const base = (lignes: LigneEcranVue[], cherchees: string[] = []) =>
    ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], recherche: true, cherchees })
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => base(travail),
    'EcranGenere.Chercher': (_code, texte) => base(
      texte === '2024' ? travail.filter((l) => l.precisions.includes('2024')) : texte === '' ? travail : [trouvee], ['Diligences']),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: null }),
  })
  const { container } = render(<EcranGenere descripteur={diligences} />)
  const noms = () => [...container.querySelectorAll('.rig-lm-identite__nom')].map((n) => n.textContent)
  await waitFor(() => expect(noms()).toHaveLength(travail.length))
  const champ = container.querySelector<HTMLInputElement>('.rig-lm-cherche__saisie')!
  return {
    pont, champ, noms,
    ecrire: (value: string) => fireEvent.change(champ, { target: { value } }),
    puces: () => [...container.querySelectorAll('.rig-lm-suggestions .rig-lm-vue')].map((p) => p.textContent),
    jetons: () => [...container.querySelectorAll('.rig-lm-jeton')].map((j) => j.textContent),
    suite: () => container.querySelector('.rig-lm-cherche__suite')?.textContent ?? null,
  }
}

describe('les filtres offerts par les lignes', () => {
  it('etats, annees et natures en puces, avec leur compte ; un clic filtre et pose un jeton', async () => {
    const e = await ouvrir()
    expect(e.puces()).toEqual(['à modifier 2', 'modifiée 1', '2024 2', '2023 1', 'en cours 2', 'clôturée 1'])
    fireEvent.click([...document.querySelectorAll('.rig-lm-vue')].find((p) => p.textContent === 'clôturée 1')!)
    expect([e.jetons(), e.noms()]).toEqual([['clôturée'], ['NOVEA']])
  })

  // Vu dans l'application le 17/12/2026 : « abrégé AACE 1 », « adminkebbabi 1 », « la SARL CM COMMUNICATION 1 » en puces. Ce qui est propre a
  // une ligne l'identifie, il ne la classe pas ; il se trouve toujours en l'ecrivant.
  it('ce qui est propre a une ligne n\'est pas une puce ; une nature qui revient en est une, meme seule', async () => {
    const clients = Array.from({ length: 24 }, (_, i) => ligne(`c${i}`, `CLIENT ${i}`, `2024 B ${10000 + i}`, `abrégé ${'ABCDEFGHIJKLMNOPQRSTUVWX'[i]}${i < 6 ? ' · retour de courrier' : ''}`))
    expect((await ouvrir(clients)).puces()).toEqual(['retour de courrier 6'])
    cleanup(); retirerFauxPont()
    expect((await ouvrir(clients.slice(6, 10))).puces()).toEqual([])
  })

  // Entree qui ferait echouer ce test (vue dans l'application le 17/12/2026) : « en c » part chercher dans la base, qui ne rend que
  // « GREEN CATCH » ; les filtres lus dans ces seules lignes ne savaient plus completer « en cours ».
  it('le critere qu\'on ecrit reste offert quand la base ne rend que d\'autres lignes', async () => {
    const e = await ouvrir()
    e.ecrire('en c')
    await waitFor(() => expect(e.noms()).toEqual(['GREEN CATCH']))
    expect(e.suite()).toBe('en coursTab')
    fireEvent.keyDown(e.champ, { key: 'Tab' })
    await waitFor(() => expect(e.noms()).toEqual(['BANDE JAUNE', 'ATRIA GROUPE']))
    expect([e.champ.value, e.jetons()]).toEqual(['', ['en cours']])
  })

  it('une annee part chercher dans la base, au-dela des lignes montrees ; les autres annees restent offertes', async () => {
    const e = await ouvrir()
    e.ecrire('2024')
    e.ecrire('2024 ')
    await waitFor(() => expect(e.pont.appels).toHaveBeenCalledWith('EcranGenere.Chercher', 'PROC_MDIL', '2024', {}))
    await waitFor(() => expect(e.noms()).toEqual(['BANDE JAUNE', 'ATRIA GROUPE']))
    expect(e.jetons()).toEqual(['2024'])
    expect(e.puces()).toContain('2023 1')
  })
})

// L'ECRAN « ORDONNANCES DU JUGE-COMMISSAIRE » (PROC_ORDOJC ; capture du lot 3 du plan-2e5c5f29, 21/12/2026) : ses filtres « Procédure
// collective » et « Juge-commissaire du cabinet » restaient VIDES, et « Nature » listait « ISERE DECOUPE », « juge-commissaire ROZAND »,
// « sans cabinet », « créance sans montant déclaré » -- tout morceau sans chiffre des precisions passait pour une nature. Le lecteur donne
// maintenant a chaque ligne sa valeur par filtre (LigneLue.Filtres, LecteurOrdonnancesJugeCommissaire.FiltresDe) : la colonne d'un critere
// les montre sous son champ, « Nature » ne garde que la nature de l'instance. Entree qui fait echouer ces tests si la correction est fausse :
// les lignes de la capture, PC, juge et montant dans leurs precisions.
describe('les filtres que la ligne donne par colonne (LigneLue.Filtres)', () => {
  // Le panneau ouvert l'est pour la session (ListeModerne.tsx) : chaque test repart replie.
  afterEach(() => act(() => oublierRepliCriteres()))

  const ordojc: DescripteurEcranVue = {
    code: 'PROC_ORDOJC', titre: 'Ordonnances du juge-commissaire', forme: 'File', sujet: 'contestations de créances',
    recherche: 'Rechercher un rôle, une PC, un créancier, un débiteur…', criteres: ['Procédure collective', 'Juge-commissaire du cabinet'],
    valider: 'Valider les ordonnances', rang: 2, groupes: ['Dernier ressort (5 000 € et moins)', 'Premier ressort (plus de 5 000 €)'],
    marches: [], sections: [], colonnes: [], parametres: [], gestes: ['Valider les ordonnances'], lignes: [],
    etats: [{ code: 'AFaire', libelle: 'À rendre', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'Cabinet à venir', icone: 'en-cours' }],
  }
  const CEC = 'JC : contestation sur état créances', NR = 'JC : Non réponse à contestation de créance'
  const contestation = (id: string, creancier: string, debiteur: string, montant: string | null, juge: string | null, nature = CEC): LigneEcranVue => ({
    id, nom: creancier, etat: 'AFaire', faites: [], groupe: montant === null ? 'Premier ressort (plus de 5 000 €)' : 'Dernier ressort (5 000 € et moins)',
    precisions: [`Rôle 2005JC00${id}`, `PC 2004RJ00${id}`, debiteur, montant === null ? 'créance sans montant déclaré' : `${montant} € déclarés`,
                 juge === null ? 'sans cabinet' : 'cabinet du 12/02/2026', ...(juge === null ? [] : [`juge-commissaire ${juge}`])].join(' · '),
    filtres: { 'Procédure collective': debiteur, 'Juge-commissaire du cabinet': juge ?? 'sans cabinet', Nature: nature },
  })
  const capture = [
    contestation('248', 'JM INDUSTRIE SARL', 'ISERE DECOUPE', '1 372,81', null), contestation('249', 'CREDIT COOPERATIF', 'ISERE DECOUPE', null, null),
    contestation('250', 'EUROFACTOR', 'ISERE DECOUPE', '2 629,43', null), contestation('251', 'LOCAM', 'LIONISA', '970,62', 'ROZAND'),
    contestation('252', 'TECNESS INDUSTRIE SARL', 'LIONISA', null, 'ROZAND'), contestation('253', 'ACERBIS ITALIA SPA', 'JBR', '1 525,34', 'NARDI'),
  ]

  async function ouvrirOrdojc(lignes: LigneEcranVue[]) {
    installerFauxPont({
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], recherche: true,
                                     criteresCherches: ['Procédure collective', 'Juge-commissaire du cabinet'] }),
    })
    const { container } = render(<EcranGenere descripteur={ordojc} />)
    const noms = () => [...container.querySelectorAll('.rig-lm-identite__nom')].map((n) => n.textContent)
    await waitFor(() => expect(noms()).toHaveLength(lignes.length))
    fireEvent.click([...container.querySelectorAll('button')].find((b) => /^Filtres/.test(b.textContent ?? ''))!, { detail: 1 })
    await waitFor(() => expect(container.querySelector('.rig-lm--filtres')).not.toBeNull())
    const champ = (libelle: string) => [...container.querySelectorAll('label.rig-saisie-champ')]
      .find((e) => e.querySelector('.rig-saisie-champ__libelle')?.textContent === libelle)
    return {
      container, noms,
      /** Les valeurs montrees SOUS le champ du critere, avec leur compte. */
      sous: (libelle: string) => [...(champ(libelle)?.querySelectorAll('.rig-filtre-valeur') ?? [])].map((b) => `${b.textContent} ${b.getAttribute('data-compte')}`),
      colonne: (titre: string) => container.querySelector(`[role="group"][aria-label="${titre}"]`),
      valeur: (nom: string) => [...container.querySelectorAll<HTMLButtonElement>('.rig-filtre-valeur')].find((b) => b.textContent === nom)!,
      saisie: (libelle: string) => champ(libelle)?.querySelector('input') ?? null,
    }
  }

  it('la PC et le juge du cabinet vont sous le critere qui les nomme ; « Nature » ne garde rien d\'autre et disparait sans nature qui trie', async () => {
    const e = await ouvrirOrdojc(capture)
    expect(e.sous('Procédure collective')).toEqual(['ISERE DECOUPE 3', 'LIONISA 2', 'JBR 1'])
    expect(e.sous('Juge-commissaire du cabinet')).toEqual(['sans cabinet 3', 'ROZAND 2', 'NARDI 1'])
    // Le champ reste : il cherche dans la base une PC ou un juge au-dela des lignes montrees.
    expect([e.saisie('Procédure collective'), e.saisie('Juge-commissaire du cabinet')].every((s) => s !== null)).toBe(true)
    // Ni une seconde colonne du meme titre, ni une « Nature » : toutes les lignes ont la meme.
    expect([e.colonne('Procédure collective'), e.colonne('Juge-commissaire du cabinet'), e.colonne('Nature')]).toEqual([null, null, null])
    fireEvent.click(e.valeur('LIONISA'))
    expect(e.noms()).toEqual(['LOCAM', 'TECNESS INDUSTRIE SARL'])
  })

  it('jumeau : deux natures d\'instance trient les lignes, leur colonne « Nature » les montre, elles seules', async () => {
    const e = await ouvrirOrdojc([...capture, contestation('254', 'GO SPORT', 'LIONISA', '800,00', 'NARDI', NR)])
    expect([...(e.colonne('Nature')?.querySelectorAll('.rig-filtre-valeur') ?? [])].map((b) => b.textContent)).toEqual([CEC, NR])
    fireEvent.click(e.valeur(NR))
    expect(e.noms()).toEqual(['GO SPORT'])
  })
})

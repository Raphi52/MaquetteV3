import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { FicheInformationsDossier, type VueFiche } from './FicheInformationsDossier'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { auRepos, horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../test/feuille'
import { morceaux } from '../test/morceaux'

afterEach(() => { cleanup(); retirerFauxPont() })

// Etat et regles de la fiche (etapes, vues, saisie guidee, verrou, tache)
// vivent dans la session de Pont/FicheInformationsDossier.cs,
// executee par tests/EtapesInfoCheck, GedCheck, SaisieCheck et SimuEdiCheck.
// Ici : la fiche lit la vue de la session ouverte par la coquille, rend le meme
// balisage, remonte chaque geste et les rappels que la session leve.
function vue(plus: Partial<VueFiche> = {}): VueFiche {
  return {
    session: 's1', domaine: 'Dossier RCS', champs: 523, etapes: 6, blocs: 31, titre: 'Informations du dossier',
    numero: '004176', sources: 'REPRIAC, REPRIPP', tache: null, verrou: null, filtre: '',
    frise: {
      page: 0, precedentInactif: true, suivantInactif: false,
      pas: [
        { index: 0, titre: 'Identite', blocs: 3, remplis: 1, total: 123, etat: 'encours', courant: true, bloquants: 3, jauge: 0 },
        { index: 1, titre: 'Personnes liees', blocs: 5, remplis: 0, total: 205, etat: 'vide', courant: false, bloquants: 0, jauge: 0 },
      ],
    },
    remplissage: { choix: 2, remplis: 1, aSaisir: 522, total: 523, aucunChamp: false, guide: false, guidePossible: true },
    guide: null, lectureSeule: false,
    sections: [{
      s: 0, titre: 'Dossier RCS', table: 'DOSSIER_RCS', champs: [
        { c: 0, libelle: 'État Dossier', processus: 'REPRIAC', cle: 'DOSSIER_RCS.ETAT', valeur: 'Actif', titreColonne: 'En base : DSSRC_ETAT' },
        { c: 3, libelle: 'N° SIREN', processus: 'REPRIAC', cle: 'DOSSIER_RCS.SIREN', valeur: '', titreColonne: 'DOSSIER_RCS.SIREN' },
      ], lignes: [], nbLignes: 0,
    }],
    rappels: [], duGreffe: false, lignes: 0, absents: [],
    ...plus,
  }
}

function monter(reponses: Record<string, (...a: unknown[]) => unknown>, version = 0) {
  const pont = installerFauxPont(reponses)
  const rappels = { fermer: vi.fn(), toutAffiche: vi.fn(), champModifie: vi.fn() }
  const r = render(<FicheInformationsDossier session="s1" version={version} {...rappels} />)
  return { ...r, pont, ...rappels }
}

describe('FicheInformationsDossier', () => {
  it('lit la vue de la session ouverte par la coquille ; l\'entete en morceaux Razor', async () => {
    const { container, pont } = monter({ 'FicheInformationsDossier.Vue': () => vue() })
    await screen.findByText('Informations du dossier')
    expect(pont.appels).toHaveBeenCalledWith('FicheInformationsDossier.Vue', 's1')
    expect(morceaux(container.querySelector('.rig-guide__entete .rig-kicker')))
      .toEqual(['<img>', 'Dossier RCS', ' · ', '523', ' champs · ', '6', ' étapes · ', '31', ' blocs'])
    expect(morceaux(container.querySelector('.rig-guide__source')))
      .toEqual(['004176', ' · source RIG v2 : ', 'REPRIAC, REPRIPP'])
    // Ni « Actions » ni « Historique » dans l'en-tete (04/12/2026) : le panneau
    // de droite les porte. Il ne reste que la croix.
    expect([...container.querySelectorAll('.rig-fiche__outils > *')].map((e) => e.getAttribute('title'))).toEqual(['Fermer'])
    expect(screen.queryByRole('button', { name: /Actions|Historique/ })).toBeNull()
  })

  it('la frise a jauges : etape courante, requis restants, compte en morceaux, fleches', async () => {
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => vue() })
    await screen.findByText('Identite')
    const ol = container.querySelector('ol.rig-frise.rig-frise--h.rig-infos__frise')!
    const pas = ol.querySelectorAll('li.rig-frise__pas')
    expect(pas[0]!.className).toBe('rig-frise__pas rig-frise__pas--encours rig-frise__pas--courant')
    expect(pas[1]!.className).toBe('rig-frise__pas rig-frise__pas--vide ')
    expect(pas[0]!.querySelector('button')!.getAttribute('title')).toBe('Identite - 3 bloc(s), 123 champs')
    expect(morceaux(pas[0]!.querySelector('.rig-frise__requis-restants'))).toEqual(['3', ' requis'])
    expect(morceaux(pas[1]!.querySelector('.rig-frise__compte'))).toEqual(['0', ' / ', '205'])
    expect(pas[1]!.querySelector('.rig-frise__jauge-part')!.getAttribute('style')).toBe('width: 0%;')
    const fleches = ol.querySelectorAll('.rig-frise__fleche-bouton')
    expect((fleches[0] as HTMLButtonElement).disabled).toBe(true)
    expect((fleches[1] as HTMLButtonElement).disabled).toBe(false)
  })

  it('les vues de remplissage et la liste des champs (cle de trace, colonne reelle en infobulle)', async () => {
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => vue() })
    await screen.findByText('État Dossier')
    const choix = [...container.querySelectorAll('.rig-infos__vue-choix')]
    // Le libelle, puis le nombre dans sa bulle (la pastille du bandeau de Commandes web, 19/12/2026).
    expect(choix.map((b) => morceaux(b))).toEqual([['Renseignés ', '<span>'], ['À saisir ', '<span>'], ['Tous ', '<span>']])
    expect(choix.map((b) => morceaux(b.querySelector('.rig-infos__vue-nombre')))).toEqual([['1'], ['522'], ['523']])
    expect(choix[2]!.className).toBe('rig-infos__vue-choix rig-infos__vue-choix--actif')
    const details = container.querySelector('details.rig-infos__section')!
    expect(details.hasAttribute('open')).toBe(true)
    // Un bloc teinte de la mosaïque, seul donc en pleine ligne ; replie, il ne garde que son bandeau.
    expect(details.parentElement!.className).toBe('rig-mosaique')
    expect([...details.classList]).toEqual(['rig-infos__section', 'rig-bloc', 'rig-lm-t-bleu', 'rig-bloc--large'])
    expect(morceaux(details.querySelector('summary.rig-infos__titre'))).toEqual(['<img>', 'Dossier RCS', '<span>', '<span>'])
    const label = details.querySelector('label.rig-saisie-champ.rig-saisie-champ--moitie')!
    expect(label.getAttribute('title')).toBe('REPRIAC')
    expect((label.querySelector('input.rig-saisie-champ__saisie') as HTMLInputElement).value).toBe('Actif')
    const colonne = label.querySelector('.rig-saisie-champ__colonne')!
    expect([colonne.textContent, colonne.getAttribute('title')]).toEqual(['DOSSIER_RCS.ETAT', 'En base : DSSRC_ETAT'])
  })

  it('une saisie part a la session au « change », et le rappel champModifie remonte a la coquille', async () => {
    const agir = vi.fn(() => vue({ rappels: ['champModifie'] }))
    const { container, champModifie } = monter({ 'FicheInformationsDossier.Vue': () => vue(), 'FicheInformationsDossier.Agir': agir })
    await screen.findByText('N° SIREN')
    const siren = container.querySelectorAll('.rig-champs input.rig-saisie-champ__saisie')[1] as HTMLInputElement
    siren.value = '812445901'
    fireEvent.input(siren)
    expect(agir).not.toHaveBeenCalled()
    fireEvent.change(siren)
    await waitFor(() => expect(champModifie).toHaveBeenCalledTimes(1))
    expect(agir).toHaveBeenCalledWith('s1', 'saisir', { s: 0, c: 3, valeur: '812445901' })
  })

  it('le filtre part a chaque frappe ; une etape de la frise et les vues sont des gestes de la session', async () => {
    const agir = vi.fn((_s: unknown, _geste: unknown, _valeur: unknown) => vue())
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => vue(), 'FicheInformationsDossier.Agir': agir })
    await screen.findByText('Identite')
    const filtre = container.querySelector('input.rig-saisie-champ__saisie.rig-infos__filtre') as HTMLInputElement
    expect(filtre.getAttribute('type')).toBe('search')
    expect(filtre.getAttribute('placeholder')).toBe('Filtrer un champ (libellé ou colonne)…')
    fireEvent.input(filtre, { target: { value: 'siren' } })
    fireEvent.click(screen.getByText('Personnes liees'))
    fireEvent.click(screen.getByText('À saisir', { exact: false }))
    fireEvent.click(container.querySelectorAll('.rig-frise__fleche-bouton')[1]!)
    await waitFor(() => expect(agir).toHaveBeenCalledTimes(4))
    expect(agir.mock.calls.map((c) => [c[1], c[2]])).toEqual([['filtre', 'siren'], ['etape', 1], ['remplissage', 1], ['page', 1]])
  })

  it('la VUE VIDE dit pourquoi et propose la vue qui montre des champs', async () => {
    // Un dossier sans aucun champ renseigne s'ouvre sur « Renseignes 0 » : la carte restait blanche.
    const rien = vue({ remplissage: { choix: 0, remplis: 0, aSaisir: 523, total: 523, aucunChamp: true, guide: false, guidePossible: true }, sections: [] })
    const agir = vi.fn((_s: unknown, _geste: unknown, _valeur: unknown) => rien)
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => rien, 'FicheInformationsDossier.Agir': agir })
    const vide = await waitFor(() => { const v = container.querySelector('.rig-infos__vide'); expect(v).not.toBeNull(); return v! })
    expect(vide.querySelector('b')!.textContent).toBe('Aucun champ renseigné pour ce dossier.')
    const boutons = [...vide.querySelectorAll('button')]
    expect(boutons.map((b) => b.textContent)).toEqual(['Voir les champs à saisir (523)'])
    fireEvent.click(boutons[0]!)
    await waitFor(() => expect(agir).toHaveBeenCalledWith('s1', 'remplissage', 1))
    // L'ancienne mention en petites capitales a disparu de la rangee des vues.
    expect(container.querySelector('.rig-infos__vue')!.textContent).not.toContain('aucun champ')
  })

  it('vue vide alors que d\'autres champs existent : elle propose les deux autres vues utiles', async () => {
    const tout = vue({ remplissage: { choix: 1, remplis: 4, aSaisir: 0, total: 4, aucunChamp: true, guide: false, guidePossible: true }, sections: [] })
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => tout })
    const vide = await waitFor(() => { const v = container.querySelector('.rig-infos__vide'); expect(v).not.toBeNull(); return v! })
    expect(vide.querySelector('b')!.textContent).toBe('Aucun champ dans cette vue.')
    expect([...vide.querySelectorAll('button')].map((b) => b.textContent)).toEqual(['Voir les champs renseignés (4)'])
  })

  it('des champs a l\'ecran : pas de vue vide', async () => {
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => vue() })
    await screen.findByText('État Dossier')
    expect(container.querySelector('.rig-infos__vide')).toBeNull()
  })

  it('le verrou KBIS : lecture seule, demande, brouillon, attente', async () => {
    const lecture = vue({ verrou: { enAttente: false, attente: 0, enEdition: false, brouillon: 0 }, lectureSeule: true })
    const r1 = monter({ 'FicheInformationsDossier.Vue': () => lecture })
    await screen.findByText('Demander une modification')
    expect(r1.container.querySelector('.rig-verrou')!.className).toBe('rig-verrou ')
    expect((r1.container.querySelector('.rig-champs input') as HTMLInputElement).readOnly).toBe(true)
    cleanup(); retirerFauxPont()

    const edition = vue({ verrou: { enAttente: false, attente: 0, enEdition: true, brouillon: 0 } })
    const r2 = monter({ 'FicheInformationsDossier.Vue': () => edition })
    await screen.findByText('Envoyer la demande')
    expect(r2.container.querySelector('.rig-verrou')!.className).toBe('rig-verrou rig-verrou--edition')
    expect((screen.getByText('Envoyer la demande') as HTMLButtonElement).disabled).toBe(true)
    expect(morceaux(r2.container.querySelector('.rig-verrou__texte')))
      .toEqual(['Modification en cours — ', '0', ' champ(s) modifié(s).'])
    cleanup(); retirerFauxPont()

    const attente = vue({ verrou: { enAttente: true, attente: 1, enEdition: false, brouillon: 0 } })
    const r3 = monter({ 'FicheInformationsDossier.Vue': () => attente })
    await screen.findByText('Modification en attente')
    expect(r3.container.querySelector('.rig-verrou')!.className).toBe('rig-verrou rig-verrou--attente')
    expect(morceaux(r3.container.querySelector('.rig-verrou__texte'))[0]).toBe('1')
  })

  // Plan-faba250a, lot 8 : la modification revient avec la fiche relue ; chaque frappe est retenue, meme si la case n'est pas quittee.
  it('une modification revenue le dit et propose de repartir à vide ; la frappe part sans attendre la sortie de la case', async () => {
    const texte = 'Votre modification du 22/12 à 14 h 05 est revenue.'
    const edition = vue({ verrou: { enAttente: false, attente: 0, enEdition: true, brouillon: 1, reprise: texte } })
    const { container, pont } = monter({
      'FicheInformationsDossier.Vue': () => edition, 'FicheInformationsDossier.Frapper': () => null,
      'FicheInformationsDossier.Agir': () => vue(),
    })
    const avis = await waitFor(() => { const e = [...container.querySelectorAll('[role=status]')].find((x) => x.textContent!.includes(texte)); expect(e).toBeTruthy(); return e! })
    fireEvent.input(container.querySelectorAll('.rig-champs input')[1]!, { target: { value: '908' } })
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('FicheInformationsDossier.Frapper', 's1', 'DOSSIER_RCS.SIREN', '908'))
    fireEvent.click(avis.querySelector('button')!)
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('FicheInformationsDossier.Agir', 's1', 'repartirAVide', null))
  })

  it('le mode tache : bandeau, bouton qui rouvre tout, et le rappel toutAffiche remonte', async () => {
    const tache = vue({ tache: { code: 'DENO', titre: 'Renommer la societe', tousChamps: false, caches: 520 }, frise: null, remplissage: null })
    const agir = vi.fn(() => vue({ tache: { ...tache.tache!, tousChamps: true }, rappels: ['toutAffiche'] }))
    const { container, toutAffiche } = monter({ 'FicheInformationsDossier.Vue': () => tache, 'FicheInformationsDossier.Agir': agir })
    const bouton = await screen.findByText('Afficher tous les champs (520 masqués)')
    expect(container.querySelector('.rig-tache__code')!.textContent).toBe('DENO')
    expect(container.querySelector('.rig-infos__vue')).toBeNull()
    fireEvent.click(bouton)
    await waitFor(() => expect(toutAffiche).toHaveBeenCalledTimes(1))
    await screen.findByText('Revenir aux champs de la tâche')
  })

  it('la saisie guidee : kicker en morceaux, jauge, focus rendu, Entree envoie le texte tape', async () => {
    const guide = (rang: number, focus: number) => vue({
      remplissage: { choix: 0, remplis: 0, aSaisir: 523, total: 523, aucunChamp: true, guide: true, guidePossible: true },
      sections: [],
      guide: { vide: false, rang, total: 116, nbRequis: 3, requis: true, partRequis: 2, avance: rang * 100 / 116 | 0,
               etape: 'Identite', section: 'Dossier RCS', libelle: rang === 1 ? "Date d'immatriculation" : 'Type de dossier RCS',
               cle: rang === 1 ? 'DOSSIER_RCS.DATE_IMMAT' : 'DOSSIER_RCS.TYPE_RCS', valeur: '', suivant: 'Motif',
               focus },
    })
    const agir = vi.fn(() => guide(2, 2))
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => guide(1, 1), 'FicheInformationsDossier.Agir': agir })
    await screen.findByText("Date d'immatriculation")
    const kicker = container.querySelector('.rig-guidee .rig-kicker')!
    expect(morceaux(kicker)).toEqual(['<img>', '<span>', ' · ', 'Identite', ' · ', 'Dossier RCS', ' · champ ', '1', ' / ', '116'])
    expect(morceaux(kicker.querySelector('.rig-guidee__requis'))).toEqual(['Requis ', '1', ' / ', '3'])
    // La portion obligatoire du parcours : sa longueur seule, sa couleur est l'alerte du panneau, dans la feuille.
    expect(container.querySelector('.rig-guidee__jauge')!.getAttribute('style')).toBe('--rig-guidee-requis: 2%;')
    expect(container.querySelector('.rig-infos__vue-guide')!.className).toBe('rig-infos__vue-guide rig-infos__vue-guide--actif')
    const champ = container.querySelector('input.rig-guidee__saisie') as HTMLInputElement
    expect(champ.className).toBe('rig-guidee__saisie rig-guidee__saisie--requis')
    expect(document.activeElement).toBe(champ)
    champ.value = '12/03/2014'
    fireEvent.input(champ)
    fireEvent.keyDown(champ, { key: 'a' })
    expect(agir).not.toHaveBeenCalled()
    fireEvent.keyDown(champ, { key: 'Enter' })
    await screen.findByText('Type de dossier RCS')
    expect(agir).toHaveBeenCalledWith('s1', 'clavierGuide', { key: 'Enter', shiftKey: false, saisie: '12/03/2014' })
    // Le champ suivant montre SA valeur (le .razor y laissait le texte tape).
    const suivant = container.querySelector('input.rig-guidee__saisie') as HTMLInputElement
    expect(suivant.value).toBe('')
    expect(document.activeElement).toBe(suivant)
    expect((screen.getByText('‹ Précédent') as HTMLButtonElement).disabled).toBe(false)
  })

  // ---- Un dossier DU GREFFE (plan-000b8029, lot 4) : les valeurs de sa base, et toutes les lignes de chaque bloc.
  const champ = (c: number, libelle: string, valeur: string, cle = 'X.Y') => ({ c, libelle, processus: 'XBCORRI', cle, valeur, titreColonne: cle })
  const dirigeants = (n: number) => Array.from({ length: n }, (_, i) => ({
    l: 900 + i, rang: i + 1, nom: i === 0 ? 'Président — ROSNOBLET Stéphane' : `Administrateur — N° ${i + 1}`,
    champs: [champ(5, 'Fonction du dirigeant', i === 0 ? 'Président' : 'administrateur'), champ(7, "Date d'entrée en fonction", '21/12/2015')],
  }))
  const duGreffe = (lignes: ReturnType<typeof dirigeants>, plus: Partial<VueFiche> = {}) => vue({
    numero: '2014B01417', duGreffe: true, lignes: 96, lectureSeule: true,
    verrou: { enAttente: false, attente: 0, enEdition: false, brouillon: 0 },
    remplissage: { choix: 0, remplis: 700, aSaisir: 900, total: 1600, aucunChamp: false, guide: false, guidePossible: false },
    sections: [
      { s: 0, titre: 'Dossier RCS', table: 'DOSSIER_RCS', champs: [champ(4, 'N° SIREN', '804 054 021')], lignes: [], nbLignes: 1 },
      { s: 24, titre: 'Dirigeants', table: 'DIRIGEANT', champs: [], lignes, nbLignes: 33 },
    ],
    ...plus,
  })

  it('dossier du greffe : les 33 dirigeants sont tous la, nommes et numerotes, a deplier ; ni table ni processus a l\'ecran', async () => {
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => duGreffe(dirigeants(33)) })
    await screen.findByText('Président — ROSNOBLET Stéphane')
    const lignes = [...container.querySelectorAll('details.rig-infos__ligne')]
    expect(lignes).toHaveLength(33)
    expect(lignes.map((l) => l.querySelector('.rig-infos__rang')!.textContent)).toEqual(Array.from({ length: 33 }, (_, i) => String(i + 1)))
    expect(lignes.every((l) => !l.hasAttribute('open'))).toBe(true)
    expect(container.querySelectorAll('.rig-infos__compte')[1]!.textContent).toBe('33 lignes')
    expect(container.querySelector('.rig-guide__entete .rig-kicker')!.textContent).toBe('Dossier RCS · 523 champs · 6 étapes · 31 blocs · 96 lignes')
    expect(container.querySelector('.rig-guide__source')!.textContent).toBe('2014B01417 · lu dans la base du greffe')
    expect(container.textContent).not.toMatch(/REPRIAC|DIRIGEANT/)
    // Rien a saisir en lecture seule : pas de saisie guidee.
    expect(screen.queryByText('Saisie guidée')).toBeNull()

    fireEvent.click(screen.getByText('Tout déplier'))
    expect([...container.querySelectorAll('details.rig-infos__ligne')].every((l) => l.hasAttribute('open'))).toBe(true)
    fireEvent.click(screen.getByText('Tout replier'))
    expect(container.querySelectorAll('details.rig-infos__ligne[open]')).toHaveLength(0)
  })

  it('dossier du greffe : une ligne seule est ouverte ; un filtre ouvre ce qu\'il a trouve et dit combien il en cache', async () => {
    const seule = duGreffe(dirigeants(1)); seule.sections[1]!.nbLignes = 1
    const r1 = monter({ 'FicheInformationsDossier.Vue': () => seule })
    await screen.findByText('Président — ROSNOBLET Stéphane')
    expect(r1.container.querySelectorAll('details.rig-infos__ligne[open]')).toHaveLength(1)
    expect(r1.container.querySelectorAll('.rig-infos__compte')[1]!.textContent).toBe('1 ligne')
    cleanup(); retirerFauxPont()

    const { container } = monter({ 'FicheInformationsDossier.Vue': () => duGreffe(dirigeants(2), { filtre: 'rosnoblet' }) })
    await screen.findByText('Président — ROSNOBLET Stéphane')
    expect(container.querySelectorAll('details.rig-infos__ligne[open]')).toHaveLength(2)
    expect(container.querySelectorAll('.rig-infos__compte')[1]!.textContent).toBe('2 sur 33 lignes')
    expect(screen.queryByText('Tout déplier')).toBeNull()
  })

  it('dossier du greffe : une autre etape se lit depuis le haut ; la demonstration garde son defilement', async () => {
    const defiler = async (avant: VueFiche, apres: VueFiche) => {
      const { container } = monter({ 'FicheInformationsDossier.Vue': () => avant, 'FicheInformationsDossier.Agir': () => apres })
      const corps = await waitFor(() => { const c = container.querySelector('.rig-infos'); expect(c).not.toBeNull(); return c! })
      corps.scrollTop = 300
      fireEvent.click(screen.getByText('Personnes liees'))
      await waitFor(() => expect(container.querySelectorAll('.rig-frise__pas')[1]!.className).toContain('--courant'))
      cleanup(); retirerFauxPont()
      return corps.scrollTop
    }
    const etape2 = (v: VueFiche): VueFiche => ({ ...v, frise: { ...v.frise!, page: 1, pas: v.frise!.pas.map((p, i) => ({ ...p, courant: i === 1 })) } })
    expect(await defiler(duGreffe(dirigeants(2)), etape2(duGreffe(dirigeants(2))))).toBe(0)
    expect(await defiler(vue(), etape2(vue()))).toBe(300)
  })

  it('colonne etroite : l\'etape courante est ramenee au milieu de la frise, pas laissee hors de vue', async () => {
    // jsdom ne met rien en page : une barre de 380 px, des etapes de 94 px tous les 102 px.
    const largeurs = [vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(380),
      vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockReturnValue(94),
      vi.spyOn(HTMLElement.prototype, 'offsetLeft', 'get').mockImplementation(function (this: HTMLElement) {
        return this.parentElement ? [...this.parentElement.children].indexOf(this) * 102 : 0
      })]
    try {
      const noms = ['Identite', 'Activite', 'Personnes liees', 'Capital', 'Mentions', 'Procedures']
      const { container } = monter({
        'FicheInformationsDossier.Vue': () => vue({
          frise: {
            page: 4, precedentInactif: false, suivantInactif: false,
            pas: noms.map((titre, index) => ({ index, titre, blocs: 1, remplis: 1, total: 2, etat: 'partiel', courant: index === 4, bloquants: 0, jauge: 50 })),
          },
        }),
      })
      await screen.findByText('Mentions')
      // « Mentions » commence a 510 px : sans defilement, elle est au-dela des 380 px visibles.
      expect(container.querySelector('.rig-infos__frise')!.scrollLeft).toBe(510 - (380 - 94) / 2)
    } finally { largeurs.forEach((l) => l.mockRestore()) }
  })

  it('dossier du greffe : lecture seule jusqu’au geste de demande, saisie par ligne, annulation et envoi', async () => {
    const verrou = { enAttente: false, attente: 0, enEdition: false, brouillon: 0, duGreffe: true, peutDemander: true }
    const lecture = duGreffe(dirigeants(2), { verrou })
    const edition = duGreffe(dirigeants(2), { verrou: { ...verrou, enEdition: true }, lectureSeule: false })
    edition.sections[0]!.champs[0]!.protege = true
    const brouillon = { ...edition, verrou: { ...edition.verrou!, brouillon: 1 } }
    const attente = duGreffe(dirigeants(2), { verrou: { ...verrou, enAttente: true, attente: 1, peutDemander: false,
      demande: { id: 8, auteur: 'agent.test', destinataire: 'chef.test', peutDecider: false,
        corrections: [{ cle: 'DIRIGEANT[901].DATE_ENTREE', avant: '21/12/2015', apres: '23/12/2015' }] } } })
    const agir = vi.fn().mockReturnValueOnce(edition).mockReturnValueOnce(lecture).mockReturnValueOnce(edition)
      .mockReturnValueOnce(brouillon).mockReturnValueOnce({ ...brouillon, verrou: { ...brouillon.verrou, erreur: 'Valeur incorrecte' } })
      .mockReturnValueOnce(attente)
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => lecture, 'FicheInformationsDossier.Agir': agir })
    fireEvent.click(await screen.findByText('Demander une modification'))
    expect((await screen.findByText('Envoyer la demande') as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(screen.getByText('Annuler'))
    fireEvent.click(await screen.findByText('Demander une modification'))
    await screen.findByText('Envoyer la demande')
    fireEvent.click(screen.getByText('Tout déplier'))
    expect((container.querySelector('.rig-champs input') as HTMLInputElement).readOnly).toBe(true)
    const date = screen.getAllByDisplayValue('21/12/2015')[1] as HTMLInputElement
    expect(date.readOnly).toBe(false)
    date.value = '23/12/2015'
    fireEvent.change(date)
    await waitFor(() => expect((screen.getByText('Envoyer la demande') as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(screen.getByText('Envoyer la demande'))
    expect((await screen.findByRole('alert')).textContent).toBe('Valeur incorrecte')
    expect(screen.queryByText('Modification en attente')).toBeNull()
    fireEvent.click(screen.getByText('Envoyer la demande'))
    await screen.findByText('Modification en attente')
    expect(agir.mock.calls.map(a => a[1])).toEqual(['demanderModification', 'annulerEdition', 'demanderModification', 'saisir', 'envoyerDemande', 'envoyerDemande'])
    expect(agir).toHaveBeenCalledWith('s1', 'saisir', { s: 24, l: 901, c: 7, valeur: '23/12/2015' })
    expect(screen.queryByText('Valider la demande')).toBeNull()
    expect(container.textContent).toContain('agent.test → chef.test')
    expect(screen.getAllByDisplayValue('21/12/2015')).toHaveLength(2)
  })

  it('protège la transmission contre le double clic et un changement de vue', async () => {
    const attente = duGreffe(dirigeants(1), { verrou: { enAttente: true, attente: 1, enEdition: false, brouillon: 0, duGreffe: true,
      demande: { id: 8, auteur: 'agent.test', destinataire: 'chef.test', peutDecider: true,
        corrections: [{ cle: 'DIRIGEANT[900].DATE_ENTREE', avant: '21/12/2015', apres: '23/12/2015' }] } } })
    let repondre!: (reponse: VueFiche) => void
    const agir = vi.fn(() => new Promise<VueFiche>(resoudre => { repondre = resoudre }))
    monter({ 'FicheInformationsDossier.Vue': () => attente, 'FicheInformationsDossier.Agir': agir })
    const valider = await screen.findByText('Valider la demande')
    fireEvent.click(valider)
    fireEvent.click(valider)
    fireEvent.click(screen.getByText('Refuser'))
    fireEvent.click(screen.getByTitle('Étape suivante'))
    await waitFor(() => expect(agir).toHaveBeenCalledTimes(1))
    expect((valider as HTMLButtonElement).disabled).toBe(true)
    repondre(duGreffe(dirigeants(1), { verrou: { ...attente.verrou!, erreur: 'Le dossier a changé.' } }))
    expect((await screen.findByRole('alert')).textContent).toBe('Le dossier a changé.')
    expect(screen.getByText('Modification en attente')).toBeTruthy()
    expect(agir).toHaveBeenCalledTimes(1)
  })

  it.each([['Valider la demande', 'validerDemande'], ['Refuser', 'refuserDemande']])('responsable du greffe : %s', async (bouton, geste) => {
    const attente = duGreffe(dirigeants(1), { verrou: { enAttente: true, attente: 1, enEdition: false, brouillon: 0, duGreffe: true,
      demande: { id: 9, auteur: 'agent.test', destinataire: 'chef.test', peutDecider: true,
        corrections: [{ cle: 'DIRIGEANT[900].DATE_ENTREE', avant: '21/12/2015', apres: '23/12/2015' }] } } })
    const agir = vi.fn(() => duGreffe(dirigeants(1), { verrou: { enAttente: false, attente: 0, enEdition: false, brouillon: 0,
      duGreffe: true, peutDemander: false, message: 'Aucun autre responsable habilité dans ce greffe.' } }))
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => attente, 'FicheInformationsDossier.Agir': agir })
    const decision = await screen.findByText(bouton)
    expect(container.textContent).toContain('DIRIGEANT[900].DATE_ENTREE · 21/12/2015 → 23/12/2015')
    fireEvent.click(decision)
    await screen.findByText('Aucun autre responsable habilité dans ce greffe.')
    expect(agir).toHaveBeenCalledWith('s1', geste, null)
    expect(screen.queryByText('Demander une modification')).toBeNull()
    expect(screen.queryByText('Modification en attente')).toBeNull()
  })

  it('dossier du greffe : une valeur longue se lit en entier, et ce que la base n\'a pas se dit', async () => {
    const texte = 'Modification relative aux dirigeants\nPUENTE RODRIGUEZ Cesar devient administrateur'
    const lecture = duGreffe([{ l: 1, rang: 1, nom: 'Mention F15/006134 du 31/03/2015', champs: [champ(0, 'Texte mention observation', texte)] }], { absents: ['Mentions spéciales'] })
    const agir = vi.fn(() => lecture)
    const { container } = monter({ 'FicheInformationsDossier.Vue': () => lecture, 'FicheInformationsDossier.Agir': agir })
    await screen.findByText('Mention F15/006134 du 31/03/2015')
    const long = container.querySelector('textarea.rig-infos__long') as HTMLTextAreaElement
    expect([long.value, long.readOnly]).toEqual([texte, true])
    fireEvent.blur(long)
    expect(agir).not.toHaveBeenCalled()
    expect(container.querySelector('.rig-infos__absents')!.textContent).toBe("La base de ce greffe n'a pas : Mentions spéciales.")
  })

  it('une nouvelle version relit la vue ; le bouton × ferme par la coquille', async () => {
    const lire = vi.fn(() => vue())
    const { rerender, fermer } = monter({ 'FicheInformationsDossier.Vue': lire })
    await screen.findByText('Informations du dossier')
    rerender(<FicheInformationsDossier session="s1" version={1} fermer={fermer} toutAffiche={vi.fn()} champModifie={vi.fn()} />)
    await waitFor(() => expect(lire).toHaveBeenCalledTimes(2))
    fireEvent.click(screen.getByTitle('Fermer'))
    expect(fermer).toHaveBeenCalledTimes(1)
  })
})

// L'HABIT DES REFERENCES (19/12/2026, plan-206476cf, lot 3) : la fiche est posee dans le panneau des donnees du dossier ouvert
// (.rig-vged__milieu.rig-panneau, lot 2), qui suit le reglage Panneaux -- selon le theme, Clair, Sombre, Verre. En Clair et en
// Sombre, la portee re-declare les jetons de la charte DANS le panneau : une couleur ecrite en dur, l'or du theme ou la couleur de
// la page ne suivraient pas. Les regles de rig-accueil.css sont lues et jouees sur le vrai DOM de chaque etat de la fiche.
describe('FicheInformationsDossier : l\'habit des references, dans les jetons du panneau', () => {
  const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css'))
  const permis = new Set([...jetonsDuPanneauCss(), '--rig-guidee-requis'])
  /** La fiche ou le dossier ouvert la pose : dans la colonne des donnees, un panneau. */
  const dansLeDossier = async (v: VueFiche) => {
    installerFauxPont({ 'FicheInformationsDossier.Vue': () => v })
    const { container } = render(
      <div className="rig-vged"><div className="rig-vged__milieu rig-panneau"><div className="rig-vged__guide rig-vged__donnees">
        <FicheInformationsDossier session="s1" version={0} fermer={vi.fn()} toutAffiche={vi.fn()} champModifie={vi.fn()} />
      </div></div></div>)
    await screen.findByText(v.titre)
    return container.querySelector('.rig-vged__donnees')!
  }
  const lignes = [{ l: 1, rang: 1, nom: 'Président — ROSNOBLET Stéphane', champs: [{ c: 5, libelle: 'Fonction', processus: 'X', cle: 'X.Y', valeur: 'Président', titreColonne: 'X.Y' }] }]
  const etats: [string, VueFiche][] = [
    ['la frise, les vues et les champs', vue()],
    ['en lecture seule (verrou KBIS)', vue({ verrou: { enAttente: false, attente: 0, enEdition: false, brouillon: 0 }, lectureSeule: true })],
    ['une modification en cours', vue({ verrou: { enAttente: false, attente: 0, enEdition: true, brouillon: 2 } })],
    ['une modification en attente', vue({ verrou: { enAttente: true, attente: 1, enEdition: false, brouillon: 0 } })],
    ['la saisie guidee', vue({
      remplissage: { choix: 0, remplis: 0, aSaisir: 523, total: 523, aucunChamp: true, guide: true, guidePossible: true }, sections: [],
      guide: { vide: false, rang: 1, total: 116, nbRequis: 3, requis: true, partRequis: 2, avance: 0, etape: 'Identite', section: 'Dossier RCS',
               libelle: "Date d'immatriculation", cle: 'DOSSIER_RCS.DATE_IMMAT', valeur: '', suivant: 'Motif', focus: 1 },
    })],
    ['le mode tache', vue({ tache: { code: 'DENO', titre: 'Renommer la societe', tousChamps: false, caches: 520 }, frise: null, remplissage: null })],
    ['un dossier du greffe, ses lignes', vue({
      duGreffe: true, lignes: 2, lectureSeule: true, verrou: { enAttente: false, attente: 0, enEdition: false, brouillon: 0, duGreffe: true },
      absents: ['Mentions spéciales'],
      sections: [{ s: 24, titre: 'Dirigeants', table: 'DIRIGEANT', champs: [], lignes: [...lignes, { ...lignes[0]!, l: 2, rang: 2 }], nbLignes: 2 }],
    })],
    ['la vue vide', vue({ remplissage: { choix: 0, remplis: 0, aSaisir: 523, total: 523, aucunChamp: true, guide: false, guidePossible: true }, sections: [] })],
  ]

  it.each(etats)('%s : chaque couleur est un jeton du panneau, aucune n\'est ecrite en dur', async (_nom, v) => {
    const colonne = await dansLeDossier(v)
    expect(horsDuPanneau(colonne, regles, permis)).toEqual([])
  })

  it('jumeau : un repli en dur, l\'or du theme ou la couleur de la page seraient vus ; le meme dessin dans les jetons passe', async () => {
    const colonne = await dansLeDossier(vue())
    const essai = (declarations: string) => horsDuPanneau(colonne, [{ selecteur: '.rig-infos__titre', declarations }], permis)
    expect(essai('color: var(--rig-accent, #E8A317)')).toHaveLength(1)
    expect(essai('color: var(--rig-or)')).toHaveLength(1)
    expect(essai('background: var(--rig-fond)')).toHaveLength(1)
    expect(essai('color: var(--rig-accent); background: color-mix(in srgb, var(--rig-surface) var(--rig-panneau-part), transparent)')).toEqual([])
  })

  it('la frise et les vues restent dans un seul bloc collé qui masque les champs sans second flou', async () => {
    const colonne = await dansLeDossier(vue())
    const tete = colonne.querySelector('.rig-infos > .rig-infos__tete')!
    expect([...tete.children].map((e) => e.classList[0])).toEqual(['rig-frise', 'rig-infos__vue'])
    const declarations = auRepos(tete, regles).map((r) => r.declarations).join(';')
    expect(declarations).toMatch(/position: sticky; top: 0/)
    expect(declarations).toContain('background: var(--rig-surface)')
    expect(declarations).not.toContain('backdrop-filter')
    // Les étapes défilent sous les deux flèches. Elles les cachent avec le fond du titre, sans flou supplémentaire.
    const fleches = tete.querySelectorAll('.rig-frise__fleche')
    expect(fleches).toHaveLength(2)
    for (const fleche of fleches) {
      const style = auRepos(fleche, regles).map((r) => r.declarations).join(';')
      expect(style).not.toContain('backdrop-filter')
      expect(style).toContain('background: var(--rig-surface)')
    }
    // Plus de bandes collees a part, chacune a sa hauteur supposee (« top: 46px ») : rien d'autre n'y est colle.
    for (const e of tete.querySelectorAll('.rig-infos__frise, .rig-infos__vue'))
      expect(auRepos(e, regles).filter((r) => /position: sticky/.test(r.declarations)).map((r) => r.selecteur), e.className).toEqual([])
    const choix = [...colonne.querySelectorAll('.rig-infos__vue-choix')]
    expect(choix.map((b) => [b.textContent, b.querySelector('.rig-infos__vue-nombre')?.textContent])).toEqual([
      ['Renseignés 1', '1'], ['À saisir 522', '522'], ['Tous 523', '523'],
    ])
  })

  it('le filtre est la recherche de Commandes web : une pilule, la loupe devant la saisie', async () => {
    const colonne = await dansLeDossier(vue())
    const cherche = colonne.querySelector('label.rig-infos__cherche')!
    expect([...cherche.children].map((e) => e.getAttribute('class')!.replace(/ rig-vue.*/, ''))).toEqual(['rig-infos__loupe', 'rig-saisie-champ__saisie rig-infos__filtre'])
    expect(auRepos(cherche, regles).map((r) => r.declarations).join(';')).toContain('border-radius: 999px')
  })
})

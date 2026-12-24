import { readdirSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { imageDe, JEUX } from '../accueil/nouveau/jeux'
import { horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../test/feuille'
import { actionsJud, actionsRcs, dossier, etapes, ruban } from '../test/plan'
import { grandsBoutons, groupesDuDossier, largeurGroupe, OBJETS_DOSSIER, partager, Ruban, titreElement } from './Ruban'
import { OBJETS_ELEMENT } from './rubanElement'
import type { DossierVue, GestePlan, LigneEdition, VerbeActionsVue } from './types'
import { Visionneuse } from './Visionneuse'

// LE RUBAN DU DOSSIER (/draft conv-3132, « Le ruban »). Le C# retient l'element que l'agent touche (tests/PlanTravailCheck le joue) ; ici :
// ce que chaque onglet propose, les gestes qu'il remonte, la place des boutons, et que RIEN de l'ancienne barre d'actions ne s'est perdu.

const pont = vi.hoisted(() => ({ appeler: vi.fn<(methode: string, ...args: unknown[]) => Promise<unknown>>() }))
vi.mock('../pont', async (original) => ({ ...await original<typeof import('../pont')>(), appeler: pont.appeler }))

let largeur = 0
beforeEach(() => {
  largeur = 0
  pont.appeler.mockReset().mockResolvedValue({ fait: true, message: 'Demande 2026D1181 interrompue.' })
  // jsdom ne met rien en page : la largeur du ruban est celle que le test donne.
  Object.defineProperty(HTMLElement.prototype, 'clientWidth', { configurable: true, get() { return largeur } })
})
afterEach(() => { cleanup(); delete (HTMLElement.prototype as { clientWidth?: number }).clientWidth })

function rendreDossier(partiel: Partial<DossierVue>) {
  const plan = vi.fn<GestePlan>()
  const r = render(<Visionneuse dossier={dossier(partiel)} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
  return { ...r, plan, gestes: () => plan.mock.calls.filter(([nom]) => nom !== 'etapeVisible').map(([nom, valeur]) => [nom, valeur ?? null]) }
}
const zone = () => screen.getByRole('tabpanel')
// Un <details> est aussi un « group » pour l'accessibilite : seuls ceux qui ont un nom sont des groupes du ruban.
const nomsDesGroupes = (dans: HTMLElement) => within(dans).getAllByRole('group').map((g) => g.getAttribute('aria-label')).filter(Boolean)
const groupes = () => nomsDesGroupes(zone())
const grands = () => [...zone().querySelectorAll('.rig-ruban__bouton')].map((b) => b.textContent)
const bouton = (nom: string) => within(zone()).getByRole('button', { name: nom })
const onglets = () => screen.getAllByRole('tab').filter((t) => t.hasAttribute('data-onglet'))

function rendreRuban(verbes: VerbeActionsVue[]) {
  const plan = vi.fn<GestePlan>(), copier = vi.fn<(texte: string, quoi: string) => void>()
  const r = render(<Ruban groupes={groupesDuDossier(verbes, plan, copier)} />)
  return { ...r, plan, copier }
}

describe('Onglet « Dossier » : les actions de l\'affaire', () => {
  it.each([['RCS', actionsRcs()], ['judiciaire', actionsJud()]])('affaire %s : aucune action de la barre ne disparait, a aucune largeur', (_, verbes) => {
    const attendu = verbes.flatMap((v) => v.actions.map((a) => a.libelle)).sort()
    for (largeur of [0, 500, 760, 980, 1240, 1900]) {
      const { container, unmount } = rendreRuban(verbes)
      const montres = [...container.querySelectorAll('.rig-ruban__bouton, [role="menuitem"]')].map((b) => b.getAttribute('aria-label') ?? b.querySelector('span')!.textContent!).sort()
      expect(montres, `${largeur} px`).toEqual(attendu)
      expect(nomsDesGroupes(container)).toEqual(verbes.map((v) => v.verbe))
      unmount()
    }
  })

  it('assez de place : tout est en grand, aucun menu ; sans place, chaque groupe garde son action frequente et range le reste sous son nom', () => {
    largeur = 1900
    const large = rendreRuban(actionsRcs())
    expect(large.container.querySelectorAll('details')).toHaveLength(0)
    large.unmount()
    largeur = 0
    const { container } = rendreRuban(actionsRcs())
    expect([...container.querySelectorAll('.rig-ruban__bouton')].map((b) => b.textContent)).toEqual(['Kbis à jour', 'Demandes', 'Factures', 'Envoyer le dossier', 'Copier le n°'])
    expect([...container.querySelectorAll('.rig-ruban__nom')].map((n) => n.textContent)).toEqual(['Délivrer +4', 'Enregistrer +3', 'Facturer +1', 'Écrire', 'Suivre +3'])
  })

  it('un bouton joue son action ; une copie se joue dans la page, sans geste ; l\'infobulle donne la lettre', () => {
    largeur = 1900
    const { plan, copier } = rendreRuban(actionsRcs())
    fireEvent.click(screen.getByRole('button', { name: 'Factures' }))
    expect(plan.mock.calls).toEqual([['actionDossier', 'factures']])
    fireEvent.click(screen.getByRole('button', { name: 'Copier le SIREN' }))
    expect(copier).toHaveBeenCalledWith('812 445 901', 'SIREN')
    expect(plan).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('button', { name: 'Factures' }).getAttribute('title')).toBe('Factures (infobulle) — touche F')
    expect(screen.getByRole('button', { name: 'Encaissements' }).getAttribute('title')).toBe('Encaissements (infobulle)')
  })

  it('un menu se referme par son action, par un clic ailleurs, et par Echap SEUL (l\'affaire dessous reste ouverte)', () => {
    const { container, plan } = rendreRuban(actionsRcs())
    const menu = container.querySelector('details')!
    const ouvrir = () => act(() => { menu.open = true; menu.dispatchEvent(new Event('toggle')) })
    ouvrir()
    fireEvent.click(within(menu).getByRole('menuitem', { name: 'Imprimer le Kbis I' }))
    expect(menu.open).toBe(false)
    expect(plan.mock.calls).toEqual([['actionDossier', 'imprimerKbis']])
    ouvrir()
    fireEvent.pointerDown(document.body)
    expect(menu.open).toBe(false)
    ouvrir()
    const page = vi.fn()
    document.addEventListener('keydown', page)
    fireEvent.keyDown(menu.querySelector('summary')!, { key: 'Escape' })
    document.removeEventListener('keydown', page)
    expect(menu.open).toBe(false)
    expect(page).not.toHaveBeenCalled()
  })

  // TRA-014 (plan-78e3a1ea, lot 37) : la session grise « Étiquettes des parties » sans la fonction JREG (tests/TransverseCourriersCheck, CA05, CA06).
  it.each([['Vous n\'êtes pas autorisé à exécuter le processus \'JREG\'.', 'true'], [null, null]])('TRA-014 : refus « %s » ; le clic remonte toujours, la session dit le refus', (refus, grise) => {
    for (largeur of [0, 1900]) {
      const { plan, unmount } = rendreRuban([{ verbe: 'Écrire', principale: 'courrier:FICHE_INST', actions: [
        { code: 'courrier:FICHE_INST', libelle: 'Fiche Instance', touche: 'C', detail: 'Écrit ce courrier', ecran: false, copie: null },
        { code: 'etiquettesInstance', libelle: 'Étiquettes des parties', touche: null, detail: 'Édite la planche', ecran: false, copie: null, refus },
      ] }])
      const etiquettes = screen.getByRole(largeur ? 'button' : 'menuitem', { name: 'Étiquettes des parties', hidden: true })
      expect([etiquettes.getAttribute('aria-disabled'), etiquettes.getAttribute('title')]).toEqual([grise, refus ?? 'Édite la planche'])
      expect(screen.getByRole('button', { name: 'Fiche Instance' }).getAttribute('aria-disabled')).toBeNull()
      fireEvent.click(etiquettes)
      expect(plan.mock.calls).toEqual([['actionDossier', 'etiquettesInstance']])
      unmount()
    }
  })
})

describe('La place des boutons', () => {
  const tailles = [5, 4, 2, 1, 4]
  const total = (n: number[]) => n.reduce((s, x) => s + largeurGroupe(x), 0)

  it('elargir le ruban n\'enleve jamais un grand bouton, et il ne deborde pas des que le plus compact tient', () => {
    let avant = grandsBoutons(tailles, 0)
    expect(avant).toEqual([1, 1, 1, 1, 1])
    for (let l = 0; l <= 2000; l += 3) {
      const ici = grandsBoutons(tailles, l)
      expect(ici.every((n, i) => n >= avant[i]!), `${l} px`).toBe(true)
      if (l >= total([1, 1, 1, 1, 1])) expect(total(ici), `${l} px`).toBeLessThanOrEqual(l)
      avant = ici
    }
    expect(avant).toEqual(tailles)
  })

  it('l\'action frequente passe devant les autres, a sa place dans le groupe', () => {
    const [g] = groupesDuDossier([{ verbe: 'V', principale: 'c', actions: ['a', 'b', 'c'].map((code) => ({ code, libelle: code, touche: null, detail: '', ecran: false, copie: null })) }], vi.fn(), vi.fn())
    expect([1, 2, 3].map((n) => partager(g!, n).grands.map((a) => a.code).join(''))).toEqual(['c', 'ac', 'abc'])
  })
})

describe('Les onglets : « Dossier », et l\'element que l\'agent vient de toucher', () => {
  it('rien de choisi : « Dossier » seul ; une piece choisie a le sien, a la couleur de sa rubrique', () => {
    rendreDossier({})
    expect(onglets().map((t) => t.textContent)).toEqual(['Dossier'])
    cleanup()
    const { gestes } = rendreDossier({ ruban: ruban({ genre: 'piece', titre: "PV d'assemblée générale", groupe: 2 }) })
    expect(onglets().map((t) => [t.textContent, t.getAttribute('aria-selected')])).toEqual([['Dossier', 'false'], ["PV d'assemblée générale", 'true']])
    expect(onglets()[1]!.style.getPropertyValue('--g')).toBe('var(--rig-groupe-2)')
    expect(zone().style.getPropertyValue('--g')).toBe('var(--rig-groupe-2)')
    fireEvent.click(onglets()[0]!)
    fireEvent.click(onglets()[1]!)
    expect(gestes()).toEqual([['rubanOnglet', 'dossier']])
  })

  it('revenir a « Dossier » garde l\'onglet de l\'element ; les fleches passent de l\'un a l\'autre', () => {
    const { gestes } = rendreDossier({ actions: actionsRcs(), ruban: ruban({ genre: 'piece', titre: 'Statuts', groupe: 2 }, false) })
    expect(onglets().map((t) => t.getAttribute('aria-selected'))).toEqual(['true', 'false'])
    expect(groupes()).toEqual(['Délivrer', 'Enregistrer', 'Facturer', 'Écrire', 'Suivre'])
    fireEvent.keyDown(onglets()[0]!, { key: 'ArrowRight' })
    expect(gestes()).toEqual([['rubanOnglet', 'element']])
    expect(document.activeElement).toBe(onglets()[1])
  })

  it('le titre dit ce qui est vise : les pieces d\'une rubrique, ce qui manque a une etape, le nom d\'un destinataire', () => {
    const titre = (r: ReturnType<typeof ruban>) => titreElement(r.element!, etapes())
    expect(titre(ruban({ genre: 'rubrique', titre: "Dépôts d'actes", pieces: 4 }))).toBe("Dépôts d'actes · 4")
    expect(titre(ruban({ genre: 'etape', titre: 'Siege et etablissements', etape: 3 }))).toBe('Siege et etablissements · 2 requis')
    expect(titre(ruban({ genre: 'etape', titre: 'Identite', etape: 1 }))).toBe('Identite · 1 refusée')
    expect(titre(ruban({ genre: 'etape', titre: 'Demande', etape: 0 }))).toBe('Demande')
    expect(titre(ruban({ genre: 'edition', titre: 'ZEIT (Société)', ligne: 1 }))).toBe('Édition · ZEIT')
  })
})

describe('Une piece, une rubrique', () => {
  it('une piece : les gestes de son menu et de son apercu, en grand', () => {
    largeur = 1200
    const { gestes } = rendreDossier({ ruban: ruban({ genre: 'piece', titre: 'Statuts', editable: true }) })
    expect(groupes()).toEqual(['Sortir', 'Lire', 'Modifier'])
    expect(grands()).toEqual(['Imprimer', 'Envoyer par mail', 'Sauvegarder', 'Ouvrir dans une fenêtre', 'Éditer', 'Renommer', 'Dupliquer'])
    for (const nom of grands()) fireEvent.click(bouton(nom!))
    expect(gestes()).toEqual(['imprimer', 'envoyer', 'sauvegarder', 'fenetre', 'editer', 'renommer', 'dupliquer'].map((c) => ['elementAgir', c]))
  })

  it('un refus du greffe grise le bouton, dit pourquoi, et le clic ne fait rien', () => {
    largeur = 1200
    const { gestes } = rendreDossier({ ruban: ruban({ genre: 'piece', titre: 'Statuts',
      refus: { imprimer: 'Imprimantes du greffe pas encore branchées.', envoiMail: null, sauvegarder: null, detacher: null } }) })
    expect([bouton('Imprimer').getAttribute('aria-disabled'), bouton('Imprimer').title]).toEqual(['true', 'Imprimantes du greffe pas encore branchées.'])
    // Sans formulaire, « Éditer » reste a sa place, grise.
    expect([bouton('Éditer').getAttribute('aria-disabled'), bouton('Éditer').title]).toEqual(['true', 'Cette pièce n’a pas de formulaire.'])
    fireEvent.click(bouton('Imprimer'))
    fireEvent.click(bouton('Éditer'))
    fireEvent.click(bouton('Envoyer par mail'))
    expect(gestes()).toEqual([['elementAgir', 'envoyer']])
  })

  it('une rubrique : ses pieces d\'un coup, et la ranger ; ouverte en entier, elle se replie ; vide, rien a sortir', () => {
    largeur = 1200
    const { gestes } = rendreDossier({ ruban: ruban({ genre: 'rubrique', titre: "Dépôts d'actes", pieces: 4 }) })
    expect(groupes()).toEqual(['Les 4 pièces', 'Ranger', 'Modifier'])
    fireEvent.click(bouton('Imprimer'))
    fireEvent.click(bouton('Nouvel élément ici…'))
    fireEvent.click(bouton('Tout déplier'))
    expect(gestes()).toEqual([['elementAgir', 'imprimer'], ['elementAgir', 'nouveau'], ['elementAgir', 'deplier']])
    cleanup()
    const ouverte = rendreDossier({ ruban: ruban({ genre: 'rubrique', titre: 'Pièces jointes', pieces: 0, toutOuvert: true }) })
    expect(bouton('Imprimer').title).toBe('Aucune pièce dans ce dossier.')
    fireEvent.click(bouton('Tout replier'))
    expect(ouverte.gestes()).toEqual([['elementAgir', 'replier']])
  })

  it('le classeur montre la rubrique visee', () => {
    const arbre = dossier().arbre
    const rubrique = { ...arbre.enfants[0]!, id: 'r1', texte: "Dépôts d'actes", icone: 'dossier', niveau: 2, groupe: 2, niveauGroupe: 2, compte: 4 }
    const domaine = { ...arbre.enfants[0]!, id: 'd1', texte: 'Dossier RCS', icone: 'dossier', enfants: [rubrique, { ...rubrique, id: 'r2', texte: 'Formalités' }] }
    const { container } = rendreDossier({ arbre: { ...arbre, enfants: [domaine] }, ruban: ruban({ genre: 'rubrique', titre: "Dépôts d'actes", id: 'r1', pieces: 4 }) })
    expect([...container.querySelectorAll('.rig-classeur__tete--choisie')].map((e) => e.closest('section')!.getAttribute('aria-label'))).toEqual(["Dépôts d'actes"])
  })
})

describe('Une etape de la saisie', () => {
  it('ce qui lui manque, l\'ajout d\'une fiche, « Valider » grise tant qu\'un point bloque', () => {
    largeur = 1200
    const { gestes } = rendreDossier({ ruban: ruban({ genre: 'etape', titre: 'Siege et etablissements', etape: 3, multiple: true }) })
    expect(groupes()).toEqual(['Compléter', 'Lire', 'Finir'])
    fireEvent.click(bouton('Champ manquant'))
    fireEvent.click(bouton('+ Ajouter'))
    expect(gestes()).toEqual([['elementAgir', 'champ'], ['elementAgir', 'ajouter']])
    expect(bouton('Valider le dossier').getAttribute('aria-disabled')).toBe('true')
    expect(bouton('Valider le dossier').title).toMatch(/^Il reste \d+ points? à corriger\.$/)
    // Le document est deja la : rien a rouvrir.
    expect(bouton('Afficher le document').title).toBe('Le document est déjà affiché.')
    cleanup()
    rendreDossier({ ruban: ruban({ genre: 'etape', titre: 'Demande', etape: 0 }) })
    expect(within(zone()).queryByRole('button', { name: '+ Ajouter' })).toBeNull()
    expect(bouton('Champ manquant').title).toBe('Rien ne manque à cette étape.')
  })

  it('« Champ manquant » pose le curseur dans le premier champ a corriger, une fois l\'etape deroulee par le C# ; les autres liens n\'y touchent pas', () => {
    largeur = 1200
    const e = etapes(), modele = e.pages[1]!.champs[0]!
    const champs = [{ ...modele, colonne: 'PLEIN', manque: false, refus: null }, { ...modele, colonne: 'VIDE', manque: true, refus: null }, { ...modele, colonne: 'VIDE2', manque: true, refus: null }]
    const d = dossier({ etapes: { ...e, pages: e.pages.map((p, i) => i === 1 ? { ...p, ouverte: true, champs } : p), pas: e.pas.map((p, i) => i === 1 ? { ...p, manquants: 2 } : p) },
      ruban: ruban({ genre: 'etape', titre: 'Identite', etape: 1 }) })
    HTMLElement.prototype.scrollTo = vi.fn<() => void>() // jsdom n'en a pas
    const plan = vi.fn<GestePlan>(), joue = { current: 0 }
    const page = (numero: number) => <Visionneuse dossier={d} pagination={0} defilement={{ numero, index: 1, doux: true }} defilementJoue={joue} plan={plan} />
    const { container, rerender } = render(page(1))
    const curseur = () => document.activeElement?.closest('.rig-saisie-champ')?.querySelector('.rig-saisie-champ__colonne')?.textContent ?? null
    expect(curseur()).toBeNull()
    fireEvent.click(bouton('Champ manquant'))
    rerender(page(2))
    expect(container.querySelectorAll('#rig-etape-1 .rig-saisie-champ')).toHaveLength(3)
    expect(curseur()).toBe('VIDE')
    ;(document.activeElement as HTMLElement).blur()
    rerender(page(3))
    expect(curseur()).toBeNull()
  })

  it('un dossier sans defaut se valide d\'ici ; valide, il se rouvre', () => {
    largeur = 1200
    const e = etapes()
    const pret = rendreDossier({ etapes: { ...e, recap: { ...e.recap, nombre: 0, groupes: [] } }, ruban: ruban({ genre: 'etape', titre: 'Demande', etape: 0 }) })
    fireEvent.click(bouton('Valider le dossier'))
    expect(pret.gestes()).toEqual([['valider', null]])
    cleanup()
    const valide = rendreDossier({ etapes: { ...e, recap: { ...e.recap, valide: true, nombre: 0, groupes: [] } }, ruban: ruban({ genre: 'etape', titre: 'Demande', etape: 0 }) })
    fireEvent.click(bouton('Rouvrir la saisie'))
    expect(valide.gestes()).toEqual([['rouvrir', null]])
  })

  it('« Interrompre » joue le geste du pied des etapes, qui en montre le compte rendu', async () => {
    largeur = 1200
    const e = etapes()
    const champ = { ...e.pages[1]!.champs[0]!, colonne: 'DMND_NUM_DEMANDE', libelle: 'N° de demande', valeur: '2026D1181', refus: null }
    const { container } = rendreDossier({ etapes: { ...e, pages: [{ ...e.pages[0]!, ouverte: true, champs: [champ] }, ...e.pages.slice(1)] },
      ruban: ruban({ genre: 'etape', titre: 'Demande', etape: 0 }) })
    fireEvent.click(bouton('Interrompre'))
    expect(pont.appeler).toHaveBeenCalledWith('EcranDemandes.Interrompre', '2026D1181', e.courante, expect.any(String))
    expect((await screen.findByText('Demande 2026D1181 interrompue.')).closest('.rig-guide__interrompre')).toBe(container.querySelector('.rig-guide__interrompre'))
  })

  it('le curseur dans un champ choisit son etape, une seule fois ; la zone des etapes la montre', () => {
    const { container, gestes, rerender, plan } = rendreDossier({})
    const champ = container.querySelector<HTMLElement>('#rig-etape-1 .rig-accordeon__corps input')!
    fireEvent.focus(champ)
    expect(gestes()).toEqual([['etapeChoisir', 1]])
    rerender(<Visionneuse dossier={dossier({ ruban: ruban({ genre: 'etape', titre: 'Identite', etape: 1 }) })} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    fireEvent.focus(container.querySelector('#rig-etape-1 .rig-accordeon__corps input')!)
    expect(gestes()).toHaveLength(1)
    expect([...container.querySelectorAll('.rig-accordeon__etape--choisie')].map((e) => e.id)).toEqual(['rig-etape-1'])
  })
})

describe('Un destinataire des editions', () => {
  const ligne = (partiel: Partial<LigneEdition>): LigneEdition => ({
    destinataire: 'SCI DU PARC', nomDocument: "lettre d'envoi", agrafage: false, coffreFort: false, tribunalDigital: false, envoiParMail: false,
    exemplaires: 1, imprimer: true, imprimante: 'Production', fileImprimante: '', affAvantImpression: false, rectoVerso: false, fileDifferee: '',
    impressionSupplementaire: false, niveau: 2, estGroupe: false, detail: null, nouvelle: false, retiree: false, nonSupprimable: null, ...partiel,
  })
  const editions = [ligne({ estGroupe: true, niveau: 1 }), ligne({}), ligne({ destinataire: 'GREFFE' })]
  const choisie = ruban({ genre: 'edition', titre: 'SCI DU PARC', ligne: 1 })
  const destinataires = [{ id: 'd1', nom: 'NOTAIRE', institutionnel: false, detail: { adressePostale: '', attentionDe: '' } as never }]

  it('envoyer, le mode de l\'impression, le courriel : les gestes du tableau, sur sa ligne', () => {
    largeur = 1200
    const { gestes } = rendreDossier({ editions, ruban: choisie, editionsDestinataires: destinataires })
    expect(groupes()).toEqual(['Partir', 'Impression', 'Canaux', 'Destinataires'])
    fireEvent.click(bouton('Envoyer'))
    const crans = within(zone()).getAllByRole('radio')
    expect(crans.map((c) => [c.textContent, c.getAttribute('aria-checked')])).toEqual([['Simple', 'true'], ['LR', 'false'], ['LRAR', 'false']])
    fireEvent.click(crans[0]!)
    fireEvent.click(crans[2]!)
    expect(bouton('Courriel').getAttribute('aria-pressed')).toBe('false')
    fireEvent.click(bouton('Courriel'))
    expect(gestes()).toEqual([['editionsValider', null], ['editionModifier', { ligne: 1, canal: 'imp', mode: 'lrar' }], ['editionModifier', { ligne: 1, canal: 'mel', coche: true }]])
  })

  it('une erreur bloque l\'envoi, une case figee son geste, avec leur raison', () => {
    largeur = 1200
    rendreDossier({ editions, ruban: choisie, editionsErreurs: [{ ligne: 2, canal: 'imp', message: 'Imprimante inconnue' }],
      editionsFigees: [{ ligne: 1, canal: 'mode', cibleSeule: false, motif: 'Mode posé par RIG v2.' }, { ligne: 1, canal: 'mel', cibleSeule: false, motif: 'Déjà groupée.' }] })
    expect(bouton('Envoyer').title).toBe("Corrigez les erreurs avant d'envoyer")
    expect(within(zone()).getAllByRole<HTMLButtonElement>('radio').map((c) => [c.disabled, c.title])).toEqual(Array(3).fill([true, 'Mode posé par RIG v2.']))
    expect(bouton('Courriel').title).toBe('Déjà groupée.')
    expect(bouton('Ajouter un destinataire').title).toBe('Aucun destinataire à proposer pour ce dossier.')
  })

  it('« Ajouter un destinataire » ouvre le menu du tableau, panneau replie compris', () => {
    largeur = 1200
    const { gestes, rerender, plan } = rendreDossier({ editions, ruban: choisie, editionsDestinataires: destinataires, editionsReplie: true })
    fireEvent.click(bouton('Ajouter un destinataire'))
    expect(gestes()).toEqual([['editionsDeplier', null]])
    expect(screen.queryByRole('dialog')).toBeNull()
    rerender(<Visionneuse dossier={dossier({ editions, ruban: choisie, editionsDestinataires: destinataires, editionsReplie: false })} pagination={0}
      defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(screen.getByRole('dialog', { name: 'Ajouter un destinataire' }).textContent).toContain('NOTAIRE')
  })

  it('toucher une ligne du tableau la choisit ; la ligne visee se voit', () => {
    const { container, gestes } = rendreDossier({ editions, ruban: choisie, editionsReplie: false })
    const rangs = [...container.querySelectorAll('.rig-editions__rang:not(.rig-editions__rang--tete)')]
    expect(rangs.map((r) => r.classList.contains('rig-editions__rang--choisi'))).toEqual([true, false])
    fireEvent.click(rangs[0]!.querySelector('.rig-editions__qui')!)
    fireEvent.click(rangs[1]!.querySelector('.rig-editions__qui')!)
    expect(gestes()).toEqual([['editionChoisir', 2]])
  })
})

describe('L\'habit du ruban', () => {
  const fichiers = new Map(JEUX.map((j) => [j.code, new Set(readdirSync(join(import.meta.dirname, '../../../wwwroot/objets', j.code)))]))

  it('chaque action du catalogue (Metier/ActionsDossier.cs) et chaque geste d\'un element a son image, dans chaque jeu d\'icones', () => {
    const cs = lireDepot('Metier/ActionsDossier.cs')
    const constantes = new Map([...cs.matchAll(/const string (\w+) = "([^"]+)"/g)].map((m) => [m[1]!, m[2]!]))
    const codes = [...cs.matchAll(/^ {8}new\((?:"(\w+)"|(\w+)), (?:Delivrer|Enregistrer|Facturer|Ecrire|Suivre),/gm)].map((m) => m[1] ?? constantes.get(m[2]!)!)
    expect(codes.length).toBeGreaterThan(20)
    // La famille des courriers cede sa place a ses modeles (« courrier:CD_NOTIF »).
    for (const code of codes.filter((c) => c !== 'courriers')) expect(OBJETS_DOSSIER, code).toHaveProperty(code)
    for (const nom of [...Object.values(OBJETS_DOSSIER), ...Object.values(OBJETS_ELEMENT)])
      for (const jeu of JEUX) {
        const [, dossierJeu, fichier] = imageDe(nom, jeu).split('/')
        expect(fichiers.get(dossierJeu as never)!.has(fichier!), imageDe(nom, jeu)).toBe(true)
      }
  })

  it('ses couleurs sont des jetons du panneau (ou la teinte de la rubrique) : il suit chaque theme et chaque matiere', () => {
    const regles = lireRegles(lireDepot('wwwroot/rig-ruban.css'))
    const permis = new Set([...jetonsDuPanneauCss(), '--g', '--t', '--e', '--rig-int-encre', '--rig-ruban-teinte'])
    for (const r of [ruban({ genre: 'piece', titre: 'Statuts', groupe: 2 }), ruban({ genre: 'etape', titre: 'Identite', etape: 1 }), ruban({ genre: 'piece', titre: 'Statuts' }, false)]) {
      const { container } = rendreDossier({ actions: actionsRcs(), ruban: r })
      expect(horsDuPanneau(container.querySelector('.rig-vged__entete')!, regles, permis)).toEqual([])
      cleanup()
    }
  })

  it('la largeur du ruban ne depend pas de ses boutons (sinon, la mesurer les ferait changer sans fin)', () => {
    const regle = lireRegles(lireDepot('wwwroot/rig-ruban.css')).find((r) => r.selecteur === '.rig-ruban__groupes')!.declarations
    expect(regle).toMatch(/flex: 1 1 0;\s*min-width: 0;/)
  })
})

// LES QUATRE ECRANS A SESSION SURVIVENT A LA FERMETURE (plan-faba250a, lot 7) : saisir, fermer le programme, le rouvrir. L'etat est dans
// Pont/ (joue par tests/ActualitesCheck, RequiCheck, CommandesWebCheck, GedCheck) ; ici : ce que la session dit rempli est garde, la session
// rouverte le recoit, un enregistrement l'efface, un refus le garde, et sans saisie l'ecran s'ouvre comme avant.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { proc, vueApplication } from '../test/plan'
import { Application } from '../composants/Application'
import { programme } from '../test/programme-rouvert'
import { contexteDossier } from '../test/dossier'
import type { SaisieDeSession } from '../session'
import { EcranActualites, type VueActualites } from './EcranActualites'
import { EcranCommandesWeb, type VueCommandesWeb } from './EcranCommandesWeb'
import { EcranRequisitions, type VueRequisitions } from './EcranRequisitions'
import { EcranTachesLot, type VueTachesLot } from './EcranTachesLot'

afterEach(() => { cleanup(); retirerFauxPont() })

function actualites(titre = '', saisie: SaisieDeSession | null = titre === '' ? null : { rempli: { champs: { titre } } }): VueActualites {
  return {
    session: 's', titre, message: '', type: 'info', auteur: 'Greffe', jours: '7', peutPublier: titre !== '', types: [], compteRendu: '',
    statutRendu: 'ok', cheminPartage: '', liste: [{ filet: 'act-info', libelle: 'Info', titre: 'Fermeture', message: '', auteur: 'Greffe', horodatage: '', retire: '—' }],
    saisie,
  }
}

function requisitions(nbPanier = 0): VueRequisitions {
  return {
    session: 's', nbATraiter: 0, masquerTraitees: false, cleTri: null, triAscendant: true, commandesWeb: [], commandeWebChoisie: false,
    criteres: { raisonSociale: '', siren: '', dirigeant: '', activite: '', numVoie: '', adresse: '', codePostal: '', ville: '', phonetique: false,
                etendre: false, tousEtb: false, supprCompris: false, guichet: false, limiteDossiers: 500 },
    raisonSocialeInvalide: false, volet: 'panier', nbPanier, compteur: '', message: '', trouvees: [], aRecherche: false, interrompue: false,
    limiteRetenue: 500, articles: null, zoneCommandesWeb: false,
    panier: Array.from({ length: nbPanier }, (_, i) => ({
      rang: i, enCours: true, numCommande: i + 1, siren: '', gestion: '', designation: `SOCIETE ${i + 1}`, adresse: '', resume: '1 KBIS' })),
    saisie: nbPanier === 0 ? null : { rempli: { panier: [{ id: '12', siren: '419000001' }] }, ou: { volet: 'panier' } },
  }
}

function commandesWeb(saisie: SaisieDeSession | null = null, message: VueCommandesWeb['message'] = null): VueCommandesWeb {
  return {
    session: 's', tuiles: [], rapide: '', rechercheOuverte: false, rechercheAffinee: false, resumeCriteres: '', criteresAppliques: '',
    recherche: { famille: '', familles: [], du: '', au: '', siren: '', reference: '', enAttenteEnvoi: false, dateTravail: '' },
    message, tableau: 'ATraiter', etiquettes: [], statistiques: null, lignes: [], panneau: null, coordonnees: null, saisie,
  }
}

const lot = (saisie: SaisieDeSession | null = null, valeur = ''): VueTachesLot => ({
  session: 's', lots: [], dernierMessage: '', saisie,
  recette: { code: 'DENO', titre: 'Changer la denomination', evenements: 'DENO', aRepetition: false, libelleLigne: 'ligne',
             champs: [{ libelle: 'Denomination', colonne: 'X' }], effets: 1 },
  dossiers: [{ dossier: '004151', nom: 'TRANSNORD SA', valeurs: [valeur], restants: 1, effetsRestants: 1, pret: false }],
})

describe('Actualites', () => {
  it('le titre commence revient ; publiee, il ne revient plus ; refusee, il reste', async () => {
    const poste = programme(<EcranActualites />)
    let publier = () => ({ ...actualites('INPI HS'), compteRendu: 'ECHEC', statutRendu: 'alerte' })
    const reponses = {
      'EcranActualites.Ouvrir': () => actualites(),
      'EcranActualites.Rouvrir': () => actualites('INPI HS'),
      'EcranActualites.Agir': (_s: unknown, geste: unknown) => (geste === 'Publier' ? publier() : actualites('INPI HS')),
      'EcranActualites.Fermer': () => undefined,
    }
    poste.ouvrir(reponses)
    fireEvent.input(await screen.findByPlaceholderText(/Alerte CNG/), { target: { value: 'INPI HS' } })
    await waitFor(() => expect(poste.garde()).toContain('INPI HS'))
    expect(poste.entiere()).toBe(true)

    const { pont } = poste.ouvrir(reponses)
    expect(await screen.findByDisplayValue('INPI HS')).toBeTruthy()
    expect(pont.appels).toHaveBeenCalledWith('EcranActualites.Rouvrir', { rempli: { champs: { titre: 'INPI HS' } } })
    expect(pont.appels).not.toHaveBeenCalledWith('EcranActualites.Ouvrir')

    fireEvent.click(screen.getByRole('button', { name: 'Publier l\'actualite' }))
    await screen.findByText('ECHEC')
    expect(poste.garde()).toContain('INPI HS')

    publier = () => ({ ...actualites(), compteRendu: 'publiee', statutRendu: 'ok' })
    fireEvent.click(screen.getByRole('button', { name: 'Publier l\'actualite' }))
    await screen.findByText('publiee')
    expect(poste.garde()).toBeNull()
  })
})

describe('Requisitions', () => {
  it('le panier revient ; ouvert depuis une affaire, sa recherche ne passe pas par-dessus', async () => {
    const poste = programme(<EcranRequisitions dossier={contexteDossier()} />)
    const reponses = {
      'EcranRequisitions.Ouvrir': () => requisitions(),
      'EcranRequisitions.Rouvrir': () => requisitions(1),
      'EcranRequisitions.Agir': () => requisitions(1),
      'EcranRequisitions.Fermer': () => undefined,
    }
    poste.ouvrir(reponses)
    await waitFor(() => expect(poste.garde()).toContain('419000001'))
    expect(poste.entiere()).toBe(true)

    const { pont } = poste.ouvrir(reponses)
    expect(await screen.findByText('SOCIETE 1')).toBeTruthy()
    expect(pont.appels).toHaveBeenCalledWith('EcranRequisitions.Rouvrir', { rempli: { panier: [{ id: '12', siren: '419000001' }] }, ou: { volet: 'panier' } })
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranRequisitions.Agir')).toEqual([])
  })
})

describe('Commandes web', () => {
  it('la decision preparee revient ; ouverte depuis une affaire, sa recherche ne la referme pas ; decidee, elle ne revient plus', async () => {
    const poste = programme(<EcranCommandesWeb dossier={contexteDossier()} />)
    const preparee: SaisieDeSession = { rempli: { commande: { id: 7, types: ['PV'] } }, ou: { commande: 7 } }
    const reponses = {
      'EcranCommandesWeb.Ouvrir': () => commandesWeb(),
      'EcranCommandesWeb.Rouvrir': () => commandesWeb(preparee, { texte: 'relue', severite: 'info' }),
      'EcranCommandesWeb.Agir': () => commandesWeb(preparee),
      'EcranCommandesWeb.Fermer': () => undefined,
    }
    poste.ouvrir(reponses)
    await waitFor(() => expect(poste.garde()).toContain('"id":7'))
    expect(poste.entiere()).toBe(true)

    const { pont } = poste.ouvrir(reponses)
    await screen.findByText('relue')
    expect(pont.appels).toHaveBeenCalledWith('EcranCommandesWeb.Rouvrir', preparee)
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranCommandesWeb.Agir')).toEqual([])
  })

  it('une commande traitee entre-temps : la session le dit, et rien ne reste a reprendre', async () => {
    const poste = programme(<EcranCommandesWeb />)
    let prete = true
    const reponses = {
      'EcranCommandesWeb.Ouvrir': () => commandesWeb(prete ? { rempli: { commande: { id: 7 } } } : null),
      'EcranCommandesWeb.Rouvrir': () => commandesWeb(null, { texte: 'validée entre-temps', severite: 'avertissement' }),
      'EcranCommandesWeb.Agir': () => commandesWeb(),
      'EcranCommandesWeb.Fermer': () => undefined,
    }
    poste.ouvrir(reponses)
    await waitFor(() => expect(poste.garde()).not.toBeNull())
    prete = false
    poste.ouvrir(reponses)
    await screen.findByText('validée entre-temps')
    await waitFor(() => expect(poste.garde()).toBeNull())
  })
})

describe('Traitement en lot', () => {
  const rempli = { recette: 'DENO', valeurs: [{ dossier: '004151', champ: 'X', valeur: 'NEUF' }] }
  const reponses = {
    'EcranTachesLot.Vue': () => lot(),
    'EcranTachesLot.Agir': () => lot({ rempli }, 'NEUF'),
    'EcranTachesLot.Reprendre': () => lot({ rempli }, 'NEUF'),
  }

  it('le lot prepare revient, ses dossiers coches aussi ; aucun geste ne repart seul', async () => {
    const poste = programme(<EcranTachesLot session="s" version={0} />)
    const { container } = poste.ouvrir(reponses)
    await screen.findByText('TRANSNORD SA')
    fireEvent.change(container.querySelector('td .rig-saisie-champ__saisie')!, { target: { value: 'NEUF' } })
    await waitFor(() => expect(poste.garde()).toContain('NEUF'))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher le dossier 004151' }))
    expect(poste.entiere()).toBe(true)

    const { pont } = poste.ouvrir(reponses)
    expect(await screen.findByDisplayValue('NEUF')).toBeTruthy()
    expect(screen.getByRole('checkbox', { name: 'Cocher le dossier 004151' }).getAttribute('aria-checked')).toBe('true')
    expect(pont.appels.mock.calls).toEqual([['EcranTachesLot.Reprendre', 's', { rempli }]])
  })

  // Vu a l'ecran le 22/12/2026 : la saisie etait en base, rangee sous le numero de la session, et chaque ouverture en a un neuf.
  it('dans l\'application, la session de la coquille change : le lot revient au programme rouvert et a l\'onglet repris', async () => {
    const base = new Map<string, { ecran: string; contexte: string; contenu: string; le: string }>()
    const demarrer = () => {
      cleanup()
      const pont = installerFauxPont({
        ...reponses, 'EcranAide.AOuvrirAuDemarrage': () => null, 'Saisies.Lire': () => [...base.values()],
        'Saisies.Deposer': (_page: unknown, ecran: unknown, contexte: unknown, contenu: unknown) => {
          const cle = `${String(ecran)}|${String(contexte)}`
          if (contenu === null) base.delete(cle)
          else base.set(cle, { ecran: String(ecran), contexte: String(contexte), contenu: String(contenu), le: '2026-12-22T14:05:00' })
        },
      })
      const onglets = (actif: boolean) => [{ code: 'PROC_TACHES_LOT', libelle: 'Taches en lot', actif, detache: false, glisse: false, verbe: null }]
      const page = (session: string | null) => <Application geste={() => undefined} plan={() => Promise.resolve(null)} saisies
        vue={vueApplication({ barre: true, onglets: onglets(session !== null), proc: session === null ? null
          : proc({ code: 'PROC_TACHES_LOT', libelle: 'Taches en lot', ecran: { ...proc().ecran, lot: { session, version: 0 } } }) })} />
      const r = render(page(null))
      return { pont, ...r, montrer: (session: string | null) => r.rerender(page(session)) }
    }
    const premier = demarrer()
    premier.montrer('s1')
    await screen.findByText('TRANSNORD SA')
    fireEvent.change(premier.container.querySelector('td .rig-saisie-champ__saisie')!, { target: { value: 'NEUF' } })
    await waitFor(() => expect(base.size).toBe(1))
    premier.montrer(null)
    premier.montrer('s2')
    await waitFor(() => expect(premier.pont.appels).toHaveBeenCalledWith('EcranTachesLot.Reprendre', 's2', { rempli }))

    const second = demarrer()
    second.montrer('s3')
    expect(await screen.findByDisplayValue('NEUF')).toBeTruthy()
    expect(second.pont.appels).toHaveBeenCalledWith('EcranTachesLot.Reprendre', 's3', { rempli })
    expect(second.pont.appels.mock.calls.filter(([m]) => m === 'EcranTachesLot.Agir')).toEqual([])
    expect(screen.getByText(/est revenue/)).toBeTruthy()
    expect(base.size).toBe(1)
  })
})

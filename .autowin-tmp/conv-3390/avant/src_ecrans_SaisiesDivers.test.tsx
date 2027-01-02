import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { BarreJarvitel } from '../composants/BarreJarvitel'
import { DepotSaisies, type SaisieDuPoste } from '../saisies'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { monterAvecSaisie } from '../test/programme-rouvert'
import { EcranArchivage } from './EcranArchivage'
import { EcranDocumentsProduits } from './EcranDocumentsProduits'
import { EcranImpressions } from './EcranImpressions'
import { EcranJarvitel } from './EcranJarvitel'
import { EcranVisibiliteRecherche } from './EcranVisibiliteRecherche'

// LES AUTRES ECRANS FAITS MAIN REVIENNENT REMPLIS (lot 9 du plan « les saisies commencees survivent a la fermeture », 22/12/2026) : saisir,
// fermer, rouvrir avec le seul contenu garde. A la reprise, rien d'autre que des lectures ne part au C#. Les ecrans du lot qui ne font que
// chercher, afficher ou ecrire au clic n'ont pas de saisie : ils ne sont pas ici.

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string) => screen.getByLabelText<HTMLInputElement>(libelle)
const valeur = (libelle: string) => champ(libelle).value
const saisir = (libelle: string, value: string) => fireEvent.change(champ(libelle), { target: { value } })
const cliquer = (nom: string | RegExp) => fireEvent.click(screen.getByRole('button', { name: nom }))
const fait = { fait: true, message: 'Enregistré.', ids: [], sansEcrivain: false }
const refuse = { fait: false, message: 'Refus du greffe.', ids: [], sansEcrivain: false }
/** Combien de fois cette methode du C# a ete appelee. */
const nombre = (pont: ReturnType<typeof installerFauxPont>, nom: string) => pont.appels.mock.calls.filter(([n]) => n === nom).length

describe('Archivage', () => {
  const ouvrir = () => {
    let reponse: unknown = refuse
    const pont = installerFauxPont({
      'EcranArchivage.Dossiers': () => ({ mode: 'serveur', message: null, lignes: [], total: 3, motif: null, types: ['A', 'B'], maxBordereau: 150 }),
      'EcranArchivage.Bordereau': () => reponse,
    })
    return { ...monterAvecSaisie(<EcranArchivage ouvrirDossier={() => {}} />), pont, repondre: (r: unknown) => { reponse = r } }
  }

  it('le bordereau commencé revient avec ses critères, visible sans rien déplier, sans être relancé ; refusé il reste, préparé il est fini', async () => {
    const { pont, garde, enCours, rouvrir, tenue, repondre } = ouvrir()
    await screen.findByRole('option', { name: 'B' })
    saisir('Type RCS', 'B')
    saisir('Date mini.', '2014-01-01')
    expect(enCours()).toBe(false)   // des criteres seuls ne sont pas une saisie
    saisir('Libellé de la liste', 'Radiations 2014')
    saisir('Imprimante', 'PDF (fichier)')

    rouvrir()
    expect([tenue(), screen.getByLabelText('Libellé de la liste').closest('.rig-criteres')]).toEqual([true, null])
    await screen.findByRole('option', { name: 'B' })
    expect(['Type RCS', 'Date mini.', 'Libellé de la liste', 'Imprimante'].map(valeur)).toEqual(['B', '2014-01-01', 'Radiations 2014', 'PDF (fichier)'])
    expect(nombre(pont, 'EcranArchivage.Bordereau')).toBe(0)

    cliquer('Préparer le bordereau')
    await screen.findByText(/Refus du greffe/)
    expect(garde()).toContain('Radiations 2014')
    repondre(fait)
    cliquer('Préparer le bordereau')   // le meme geste, sans nouvelle frappe
    await screen.findByText('Enregistré.')
    expect(garde()).toBeNull()
  })

  it('un choix remis à sa valeur proposée n’est plus une saisie', async () => {
    const { enCours } = ouvrir()
    await screen.findByRole('option', { name: 'B' })
    saisir('Imprimante', 'PDF (fichier)')
    expect(enCours()).toBe(true)
    saisir('Imprimante', 'Greffe - Étage 1')
    expect(enCours()).toBe(false)
  })
})

describe('Impressions', () => {
  const file = (groupe: string, lot: string) => ({ groupe, lot, imprimante: 'IMP_ACCUEIL', ouverte: '2026-12-21T09:00:00', documents: 0, nePasImprimer: 0, detail: [] })
  const partie = (valeur: unknown) => ({ mode: 'serveur', message: null, valeur })
  const ouvrir = () => {
    let reponse: unknown = refuse
    const base = { files: [file('G-1', 'FILE_BANC'), file('G-2', 'FILE_DEUX')], physique: 'ACCUEIL-ETAGE' }
    const pont = installerFauxPont({
      'EcranImpressions.Lire': () => ({
        mode: 'serveur', message: null,
        files: partie({ files: base.files, lotsDifferes: ['FILE_BANC', 'FILE_ERREUR'], imprimantes: ['IMP_ACCUEIL', 'IMP_FANTOME'] }),
        lots: partie({ lots: [], travaux: [], erreurs: 0 }),
        imprimantes: partie({ imprimantes: [{ nom: 'IMP_ACCUEIL', physique: base.physique, typesPapier: ['A3', 'NORMAL'], reserveeAmitel: false, appels: 2 }],
                              aDeclarer: [{ nom: 'IMP_FANTOME', editions: 0, groupes: 1, lots: 1 }] }),
        attente: partie({ actif: false, motif: null, imprimantes: [], impressions: [] }),
      }),
      'EcranImpressions.Agir': () => reponse,
    })
    return { ...monterAvecSaisie(<EcranImpressions />), pont, base, repondre: (r: unknown) => { reponse = r } }
  }

  it('la mise en file commencée revient ; refusée elle reste, faite elle est effacée', async () => {
    const { pont, garde, rouvrir, tenue, repondre } = ouvrir()
    await screen.findByText('File FILE_BANC')
    saisir('File', 'FILE_ERREUR')
    saisir("N° d'édition(s)", '11, 12')
    rouvrir()
    expect(tenue()).toBe(true)
    await screen.findByText('File FILE_BANC')
    expect([valeur('File'), valeur("N° d'édition(s)")]).toEqual(['FILE_ERREUR', '11, 12'])
    expect(nombre(pont, 'EcranImpressions.Agir')).toBe(0)
    cliquer('Mettre en file')
    await screen.findByText(/Refus du greffe/)
    expect(garde()).toContain('11, 12')
    repondre(fait)
    cliquer('Mettre en file')
    await screen.findByText('Enregistré.')
    expect([garde(), valeur('File'), valeur("N° d'édition(s)")]).toEqual([null, '', ''])
  })

  it('l’imprimante modifiée revient sur sa partie : les seuls champs changés, posés sur l’imprimante relue', async () => {
    const { pont, base, garde, enCours, rouvrir, repondre } = ouvrir()
    fireEvent.click(await screen.findByRole('tab', { name: /Imprimantes/ }))
    fireEvent.click(screen.getByText('ACCUEIL-ETAGE').closest('tr')!)
    cliquer('Modifier')
    expect(['Nom utilisé par les documents', 'Imprimante physique', 'Types de papier'].map(valeur)).toEqual(['IMP_ACCUEIL', 'ACCUEIL-ETAGE', 'A3, NORMAL'])
    expect(enCours()).toBe(false)
    saisir('Types de papier', 'A3')
    expect(garde()).not.toContain('ACCUEIL-ETAGE')
    base.physique = 'ACCUEIL-RDC'   // un collegue l'a deplacee entre-temps
    rouvrir()
    await waitFor(() => expect(valeur('Imprimante physique')).toBe('ACCUEIL-RDC'))
    expect([valeur('Nom utilisé par les documents'), valeur('Types de papier')]).toEqual(['IMP_ACCUEIL', 'A3'])
    repondre(fait)
    cliquer('Enregistrer')
    await waitFor(() => expect(garde()).toBeNull())
    expect(pont.appels).toHaveBeenCalledWith('EcranImpressions.Agir', { action: 'declarer', nom: 'IMP_ACCUEIL', physique: 'ACCUEIL-RDC', typesPapier: 'A3' })
    expect(valeur('Nom utilisé par les documents')).toBe('')
  })

  it('la file imprimée par l’agent avec les lignes cochées oublie son imprimante, sans avis', async () => {
    const { base, garde, repondre } = ouvrir()
    fireEvent.click(await screen.findByText('File FILE_BANC'))
    saisir('Imprimante', 'IMP_FANTOME')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher la file FILE_BANC' }))
    repondre(fait)
    base.files = base.files.slice(1)
    cliquer('Imprimer les 1 files')
    await waitFor(() => expect(screen.queryByText('File FILE_BANC')).toBeNull())
    expect([garde(), screen.queryByText(/n’est plus en attente/)]).toEqual([null, null])
  })

  it('l’imprimante choisie pour une file reste à cette file ; imprimée entre-temps, l’agent l’apprend', async () => {
    const { base, garde, rouvrir } = ouvrir()
    fireEvent.click(await screen.findByText('File FILE_BANC'))
    saisir('Imprimante', 'IMP_FANTOME')
    fireEvent.click(screen.getByText('File FILE_DEUX'))
    expect(valeur('Imprimante')).toBe('IMP_ACCUEIL')
    fireEvent.click(screen.getByText('File FILE_BANC'))
    rouvrir()
    await waitFor(() => expect(valeur('Imprimante')).toBe('IMP_FANTOME'))
    base.files = base.files.slice(1)
    rouvrir()
    await screen.findByText(/n’est plus en attente/)
    expect(garde()).toBeNull()
  })
})

describe('Documents produits', () => {
  const doc = (idEdition: number, libelle: string) => ({
    idEdition, demande: 'D1', libelle, destinataire: 'SARL', phase: 'E', etat: 'Emise', creee: '2026-12-20T10:00:00', emise: null, utilisateur: 'banc',
    reedition: 'Originale', idReeditee: null, idReeditrice: null, pages: 1, type: 'application/pdf', supprimee: false, auteurSuppression: null,
    dateSuppression: null, motifNonSupprimable: null,
    courriel: { etat: '', libelle: '', destinataires: 'ancien@amitel.fr', date: null, erreur: null, motifNonEnvoyable: null, motifNonRelancable: 'Pas en erreur', motifNonAnnulable: 'Rien à annuler' },
  })
  const ouvrir = () => {
    let reponse: unknown = refuse
    const base = { documents: [doc(11, 'Certificat'), doc(12, 'Lettre')] }
    const pont = installerFauxPont({
      'EcranDocumentsProduits.Lire': () => ({ mode: 'serveur', message: null, total: base.documents.length, documents: base.documents }),
      'EcranDocumentsProduits.Agir': () => reponse,
    })
    return { ...monterAvecSaisie(<EcranDocumentsProduits />), pont, base, repondre: (r: unknown) => { reponse = r } }
  }
  const choisir = async (nom: string) => fireEvent.click((await screen.findAllByText(nom)).at(-1)!.closest('tr')!)

  it('un document supprimé avec les lignes cochées oublie sa saisie ; celle d’un document refusé reste', async () => {
    const { garde, repondre } = ouvrir()
    for (const nom of ['Certificat', 'Lettre']) {
      await choisir(nom)
      saisir('Adresse du destinataire', `${nom}@amitel.fr`)
    }
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'édition 11' }))
    const supprimer = async () => {
      cliquer('Supprimer les 1 éditions')
      cliquer('Oui, supprimer')
      await screen.findByText(/édition\(s\) supprimée\(s\)/)
    }
    await supprimer()
    expect(garde()).toContain('Certificat@amitel.fr')
    repondre(fait)
    await supprimer()
    await waitFor(() => expect(garde()).not.toContain('Certificat@amitel.fr'))
    expect(garde()).toContain('Lettre@amitel.fr')
  })

  it('l’adresse et la réédition commencées reviennent sur leur document, avec les critères ; envoyée, l’adresse est effacée', async () => {
    const { pont, garde, enCours, rouvrir, tenue, repondre } = ouvrir()
    await choisir('Certificat')
    saisir('Libellé', 'Cert')
    cliquer('Rechercher')
    cliquer('Rééditer…')
    expect(enCours()).toBe(false)   // un document choisi, un volet ouvert : rien de saisi
    fireEvent.click(screen.getByRole('radio', { name: 'Régénération du document' }))
    fireEvent.click(champ("Supprimer l'ancienne édition"))
    saisir('Adresse du destinataire', 'neuf@amitel.fr')

    rouvrir()
    expect(tenue()).toBe(true)
    await screen.findByLabelText('Adresse du destinataire')
    expect([valeur('Adresse du destinataire'), valeur('Libellé')]).toEqual(['neuf@amitel.fr', 'Cert'])
    expect(pont.appels).toHaveBeenLastCalledWith('EcranDocumentsProduits.Lire', expect.objectContaining({ libelle: 'Cert' }))
    expect(screen.getByRole('radio', { name: 'Régénération du document' }).getAttribute('aria-checked')).toBe('true')
    expect(champ("Supprimer l'ancienne édition").checked).toBe(true)
    expect(nombre(pont, 'EcranDocumentsProduits.Agir')).toBe(0)

    await choisir('Lettre')   // l'autre document n'en herite pas
    expect(valeur('Adresse du destinataire')).toBe('ancien@amitel.fr')
    expect(screen.getByRole('radio', { name: 'Simple réémission' }).getAttribute('aria-checked')).toBe('true')
    await choisir('Certificat')

    cliquer('Envoyer par courriel')
    await screen.findByText(/Refus du greffe/)
    expect(garde()).toContain('neuf@amitel.fr')
    repondre(fait)
    cliquer('Envoyer par courriel')
    await screen.findByText('Enregistré.')
    expect(garde()).not.toContain('neuf@amitel.fr')
    expect(garde()).not.toBeNull()   // la reedition, elle, reste a faire
    cliquer('Rééditer')
    await waitFor(() => expect(garde()).toBeNull())
  })

  it('le document que l’agent supprime emporte sa saisie, sans avis', async () => {
    const { base, garde, repondre } = ouvrir()
    await choisir('Certificat')
    saisir('Adresse du destinataire', 'neuf@amitel.fr')
    repondre(fait)
    base.documents = base.documents.slice(1)
    cliquer('Supprimer')
    cliquer('Oui, supprimer')
    await screen.findByText('Choisissez un document dans la liste.')
    expect(garde()).toBeNull()
  })

  it('le document sorti de la liste entre-temps est dit', async () => {
    const { base, rouvrir } = ouvrir()
    await choisir('Certificat')
    saisir('Adresse du destinataire', 'neuf@amitel.fr')
    base.documents = base.documents.slice(1)
    rouvrir()
    expect(await screen.findByText(/n° 11 n’est pas dans cette liste/)).toBeTruthy()
  })
})

describe('Visibilité de la recherche', () => {
  const matrice = { greffes: ['DEV', 'RECETTE'], regles: [], familles: [{ nom: 'RCS', types: ['entreprise'] }, { nom: 'Procédures', types: ['partie'] }],
                    peutModifier: true, quiPeutModifier: 'Amitel' }
  const vue = (refus: string | null) => ({ mode: 'serveur', message: null, matrice, refus })

  it('les familles cochées pour toute une ligne reviennent sans être appliquées ; refusées elles restent, appliquées elles sont effacées', async () => {
    let refus: string | null = 'Refus du greffe.'
    const pont = installerFauxPont({ 'EcranVisibiliteRecherche.Lire': () => vue(null), 'EcranVisibiliteRecherche.Modifier': () => vue(refus) })
    const { garde, enCours, rouvrir, tenue } = monterAvecSaisie(<EcranVisibiliteRecherche />)
    const groupe = () => screen.getByRole('group', { name: 'Toute la ligne DEV' })
    const coche = (nom: string) => within(groupe()).getByRole<HTMLInputElement>('checkbox', { name: nom })
    fireEvent.click(await screen.findByRole('button', { name: 'Toute la ligne DEV' }))
    await screen.findByRole('group', { name: 'Toute la ligne DEV' })
    expect(enCours()).toBe(false)
    fireEvent.click(coche('Procédures'))

    rouvrir()
    expect(tenue()).toBe(true)
    await screen.findByRole('group', { name: 'Toute la ligne DEV' })
    expect([coche('RCS').checked, coche('Procédures').checked]).toEqual([false, true])
    expect(nombre(pont, 'EcranVisibiliteRecherche.Modifier')).toBe(0)

    cliquer('Appliquer')
    await screen.findByText('Refus du greffe.')
    expect(garde()).toContain('Procédures')
    refus = null
    cliquer('Appliquer')
    await waitFor(() => expect(garde()).toBeNull())
    expect(pont.appels).toHaveBeenLastCalledWith('EcranVisibiliteRecherche.Modifier', [{ quiCherche: 'DEV', vu: 'RECETTE', types: ['partie'] }])
    expect(screen.queryByRole('group', { name: 'Toute la ligne DEV' })).toBeNull()
  })
})

// ---- Hors d'un ecran de procedure : la barre et la fenetre du carnet deposent elles-memes leur saisie (src/saisieAPart.ts).

/** Le C# qui garde les saisies, d'un demarrage a l'autre. */
function base() {
  const lignes = new Map<string, SaisieDuPoste>()
  return {
    lignes,
    reponses: {
      'Saisies.Lire': () => [...lignes.values()],
      'Saisies.Deposer': (...args: unknown[]) => {
        const [, ecran, contexte, contenu] = args as [string, string, string, string | null]
        if (contenu === null) lignes.delete(ecran)
        else lignes.set(ecran, { ecran, contexte, contenu, le: '2026-12-22T14:05:00' })
      },
    },
  }
}

describe('Barre Jarvitel', () => {
  const barre = (depot: DepotSaisies | null) =>
    <BarreJarvitel ecran={{ nom: 'Accueil', code: null }} geste={() => {}} depot={depot} />
  const ouverture = { 'ChatJarvitel.Disponible': () => true, 'CarnetJarvitel.Disponible': () => false, 'PorteJarvitel.EnAttente': () => [] }

  it('la question commencée revient dans le champ, sans partir ; envoyée, elle est effacée', async () => {
    const { lignes, reponses } = base()
    const pont = installerFauxPont({
      ...reponses, ...ouverture, 'ChatJarvitel.Capturer': () => null,
      'ChatJarvitel.Envoyer': () => ({ fil: 'conv-1', texte: 'Oui.', enCours: false, erreur: null, numero: 1, echange: 1, message: 1, joignable: true }),
    })
    const premiere = render(barre(await DepotSaisies.ouvrir()))
    saisir('Écrire à Jarvitel', 'Où est le Kbis de')
    await waitFor(() => expect(lignes.size).toBe(1))
    premiere.unmount()

    const seconde = render(barre(null))   // la barre s'affiche avant que les saisies soient lues
    expect(valeur('Écrire à Jarvitel')).toBe('')
    seconde.rerender(barre(await DepotSaisies.ouvrir()))
    expect(valeur('Écrire à Jarvitel')).toBe('Où est le Kbis de')
    expect(nombre(pont, 'ChatJarvitel.Envoyer')).toBe(0)
    act(() => { fireEvent.submit(champ('Écrire à Jarvitel').form!) })
    await waitFor(() => expect(nombre(pont, 'ChatJarvitel.Envoyer')).toBe(1))
    expect(lignes.size).toBe(0)
  })

  it('une question qui n’est pas partie revient dans le champ', async () => {
    const { lignes, reponses } = base()
    installerFauxPont({ ...reponses, ...ouverture, 'ChatJarvitel.Capturer': () => null,
      'ChatJarvitel.Envoyer': () => { throw new Error('Le serveur ne répond pas.') } })
    render(barre(await DepotSaisies.ouvrir()))
    saisir('Écrire à Jarvitel', 'Où est le Kbis ?')
    fireEvent.submit(champ('Écrire à Jarvitel').form!)
    await waitFor(() => expect(valeur('Écrire à Jarvitel')).toBe('Où est le Kbis ?'))
    await screen.findByText(/Le serveur ne répond pas/)
    await waitFor(() => expect(lignes.size).toBe(1))
  })

  it('ce qui est tapé avant la lecture des saisies l’emporte', async () => {
    const { lignes, reponses } = base()
    installerFauxPont({ ...reponses, ...ouverture })
    const r = render(barre(null))
    saisir('Écrire à Jarvitel', 'Neuve')
    r.rerender(barre(await DepotSaisies.ouvrir()))
    expect(valeur('Écrire à Jarvitel')).toBe('Neuve')
    await waitFor(() => expect([...lignes.values()][0]?.contenu).toContain('Neuve'))
  })
})

describe('Carnet Jarvitel', () => {
  const instant = '2026-12-13T10:00:00Z'
  const suivi = (nom: string, revision: number) => {
    const trace = { instant, revision: 1, auteur: 'Jarvitel', etat: 'ADecider', motif: 'Format inconnu', action: null, conseil: null, livraison: null }
    return { suivi: nom, revision, greffe: '9901', origine: 'Signalement', etat: 'ADecider', carnet: [trace], messages: [{ instant, source: 'Declarant', texte: 'Texte ' + nom }] }
  }
  const demande = (fil: string, etat: string) => ({
    demande: { message: { fil, ecran: 'Factures', texte: 'Demande ' + fil, agent: 'A', greffe: null, instant, capture: null }, nature: 'Modification', etat, pourquoi: '', decisions: [] },
    commits: [], annulations: [],
  })
  const monter = (reponses: Record<string, (...args: unknown[]) => unknown>) => {
    const pont = installerFauxPont(reponses)
    const poser = () => render(<EcranJarvitel theme="sombre" panneaux="clair" limite={1000} fenetre={vi.fn()} />)
    let page = poser()
    return { pont, rouvrir: () => { page.unmount(); page = poser() } }
  }

  it('la décision commencée revient sur son suivi ; un suivi qui a changé se vérifie d’abord ; refusée elle reste, prise elle est effacée', async () => {
    const { lignes, reponses } = base()
    let revision = 1, accepte = false
    const { pont, rouvrir } = monter({
      ...reponses, 'EcranJarvitel.Demandes': () => ({ message: null, demandes: [] }),
      'EcranJarvitel.Lire': () => ({ mode: 'serveur', message: null, interventions: [suivi('S-1', 1), suivi('S-2', revision)] }),
      'EcranJarvitel.Decider': () => accepte ? { mode: 'serveur', message: null, interventions: [{ ...suivi('S-2', revision + 1), etat: 'Attente' }] }
        : { mode: 'erreur', message: 'Refus du greffe.', interventions: [] },
    })
    fireEvent.click(await screen.findByRole('button', { name: /Décisions en attente/ }))
    fireEvent.click(await screen.findByRole('button', { name: /S-2/ }))
    fireEvent.click(champ('Refuser'))
    fireEvent.change(document.querySelector('#jv-texte')!, { target: { value: 'Hors sujet' } })
    await waitFor(() => expect(lignes.size).toBe(1))

    revision = 2
    rouvrir()
    await screen.findByRole('button', { name: /vérifié/ })
    fireEvent.keyDown(window, { key: '1', ctrlKey: true })
    cliquer('Examiner la décision')
    await waitFor(() => expect(document.querySelector<HTMLTextAreaElement>('#jv-texte')?.value).toBe('Hors sujet'))
    expect(screen.getByRole('article').getAttribute('aria-label')).toContain('S-2')
    expect(champ('Refuser').checked).toBe(true)
    const valider = () => screen.getByRole<HTMLButtonElement>('button', { name: 'Confirmer le refus' })
    expect(valider().disabled).toBe(true)
    cliquer(/vérifié/)
    expect(valider().disabled).toBe(false)
    expect(nombre(pont, 'EcranJarvitel.Decider')).toBe(0)
    fireEvent.click(valider())
    await screen.findByText('Refus du greffe.')
    expect(lignes.size).toBe(1)
    accepte = true
    cliquer(/Actualiser/)
    await waitFor(() => expect(valider().disabled).toBe(false))
    fireEvent.click(valider())
    await waitFor(() => expect(lignes.size).toBe(0))
  })

  it('le suivi réglé entre-temps est dit, avec le texte qui n’est pas parti', async () => {
    const { lignes, reponses } = base()
    let etat = 'ADecider'
    const { rouvrir } = monter({
      ...reponses, 'EcranJarvitel.Demandes': () => ({ message: null, demandes: [] }),
      'EcranJarvitel.Lire': () => ({ mode: 'serveur', message: null, interventions: [{ ...suivi('S-1', 1), etat }] }),
    })
    fireEvent.click(await screen.findByRole('button', { name: /Décisions en attente/ }))
    await screen.findByRole('article')
    fireEvent.change(document.querySelector('#jv-texte')!, { target: { value: 'Format CSV' } })
    await waitFor(() => expect(lignes.size).toBe(1))
    etat = 'Refuse'
    rouvrir()
    expect((await screen.findByRole('alert')).textContent).toMatch(/S-1 n’attend plus de décision.*Format CSV/)
    cliquer('Oublier ce texte')
    await waitFor(() => expect(lignes.size).toBe(0))
  })

  it('le motif commencé revient sur sa demande ; la demande réglée entre-temps est dite', async () => {
    const { lignes, reponses } = base()
    let etat = 'AAccorder'
    const { pont, rouvrir } = monter({
      ...reponses, 'EcranJarvitel.Lire': () => ({ mode: 'absent', message: null, interventions: [] }), 'EcranJarvitel.Capture': () => null,
      'EcranJarvitel.Demandes': () => ({ message: null, demandes: [demande('conv-1', 'AAccorder'), demande('conv-2', etat)] }),
    })
    fireEvent.click((await screen.findAllByRole('button', { name: /Demande conv-2/ }))[0]!)
    saisir('Motif, facultatif', 'Déjà prévu')
    await waitFor(() => expect(lignes.size).toBe(1))
    rouvrir()
    await waitFor(() => expect(valeur('Motif, facultatif')).toBe('Déjà prévu'))
    expect(screen.getByRole('article').getAttribute('aria-label')).toBe('Demande conv-2')
    expect(nombre(pont, 'EcranJarvitel.Accepter') + nombre(pont, 'EcranJarvitel.Refuser')).toBe(0)
    etat = 'Refusee'
    rouvrir()
    await screen.findByText(/a changé depuis/)
    expect(screen.getByText(/Déjà prévu/)).toBeTruthy()
    cliquer('Oublier ce motif')
    await waitFor(() => expect(lignes.size).toBe(0))
  })
})

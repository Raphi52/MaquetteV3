// Ecran de la procedure PROC_FCLIENT.
//
// Sources RIG v2 (D:/RigApplication/Source/RIG/DLL/Processus/PROC_FCLIENT) :
//   - OPE_IDENTIFICATION : _ultAbrege, _ultNomClient, _ultNumeroCompte,
//     _ultNumeroSiren, _ultDateNaissance, _ultEmailClient, _ultPassword,
//     _ultComboBoxEtatDuCompte, _ultComboBoxGroupeClient,
//     _ultComboBoxTypeDeCompte, _ultTextNumPCouPrevention, et les boutons
//     _ultButtonCompleterNumeroCompte, _ultButtonUpdateFromSiren,
//     _ultButtonGeneratePassword
//   - OPE_ENTREPRISE     : _ultTextTelephonePrincipal, _ultTextTelephonePortable
//   - OPE_PARAMETRAGE    : _ultComboModePaiement, _ultMontantProvision,
//     _ultCheckBoxReleveFacture
//   - OPE_INFORMATIONS   : _ultDateDerniereModif, _ultDateFactuFirst /
//     _ultDateFactuLast, _ultDateEncaissFirst / _ultDateEncaissLast,
//     _ultTextNbFactures, _ultTextNbEncaissements, _ultTextSynchroInfogreffe,
//     _ultTextMultiLineNotesClient, et la grille _ultDataGridViewLatestBalance
//     (colonnes Date et Solde)
//
// NOTE : les colonnes Mouvement, Debit et Credit de la grille ci-dessous
// sont un ajout de la maquette ; la grille v2 n a que Date et Solde.
//
// Porte depuis Components/Ecrans/EcranFicheClient.razor (lot 4) : meme
// balisage, memes classes CSS. L'ecran ne lisait rien dans Metier/ : ses
// fiches, mouvements et contacts de demonstration l'ont suivi ici. Montants
// en centimes entiers (le C# calculait en decimal, exact).
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 4) : les deux listes de la fiche
// prennent les briques de composants/ListeModerne.tsx. Les onglets Compte / Contacts deviennent des puces
// comptees (decision du lot 7). Compte : tete (mouvements, solde actuel, « Aller a un mouvement… » Ctrl K),
// trois cartes (Solde actuel ; Debits et Credits, dont le clic filtre), debit, credit et solde avec leur
// mini-barre, pied de totaux. Contacts : nom et fonction, principal en point vert. La fiche de gauche
// ne change pas.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 14, 27/11/2026) : le choix vient de la liste des clients
// (EcranFicheClient.Clients) et la fiche du pont (Pont/EcranFicheClientBase.cs ; Serveur/Socle/EcransMain/LectureClients.cs, FicheAsync :
// identification, parametrage, informations, contacts CLIENT_CONTACT et les six derniers soldes CLIENT_SOLDE de PROC_FCLIENT). En base,
// le compte montre les SOLDES de RIG v2 (date et solde) : Debit et Credit, ajouts de la maquette, y restent a zero ; aucun contact
// n'est « principal » (RIG v2 n'a pas ce champ). Sans serveur, les fiches d'exemple, marquees.
// check: branchement neuf (lot 14), pas un correctif -- remplacements cibles, prouves par EcranFicheClient.test.tsx (vitest).
//
// LE GESTE (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 29/11/2026) : en base, le nom, le prénom, le
// courriel, les telephones et les notes se modifient, puis « Valider la fiche » (PROC_FCLIENT de RIG v2) envoie les champs CHANGES au
// pont (Pont/EcranFicheClientBase.cs, Enregistrer ; Serveur/Socle/EcransMain/EcritureClients.cs, regles citees) ; un refus de RIG v2
// s'affiche, rien n'est ecrit ; fait, la fiche et la liste sont relues. Rien de change : le bouton est eteint (RIG v2 ne sauve rien,
// PROC_FCLIENT.cs:61-75). fix-ok: cause constatee par le chef a la reception du lot 12 (29/11/2026) : aucun appel a
// « EcranFicheClient.Enregistrer » dans cet ecran, la fiche ne se modifiait que par le banc.
//
// LE PROGRAMME ROUVERT (lot 4 du plan « les saisies commencees survivent a la fermeture », 22/12/2026) : le client choisi revient, sa fiche est
// RELUE et ne s'y reposent que les champs changes. Un champ que la base porte deja (ecrit juste avant un plantage) n'est plus une saisie.

import { useCallback, useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { dateCourte } from '../criteres'
import { euros } from '../format'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, MontantBarre, PiedListe, PointEtat,
  VuesListe, actionsExportCopie, montant, normaliser, useSelectionListe,
} from '../composants/ListeModerne'
import { Annonce, RepliLireEcran, RienASaisir, TuileLue, ZoneLire, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { avecChamp, useSaisieDepliee } from './guichet/saisie'

/** Un client de la liste du choix (Pont/EcranClientsBase.cs, ClientRcs). */
interface ClientRcs {
  id: number
  compte: string
  abrege: string
  nom: string
  groupe: string
  statut: string
  type: string
}

/** La liste du choix que rend le pont (Pont/EcranClientsBase.cs, VueClients). */
export interface VueClients {
  mode: ModeLecture
  message: string | null
  clients: ClientRcs[]
  total: number
}

/** Les champs de la fiche modifiables en base, nommés comme la saisie du pont (ClientSaisi, Pont/EcranFicheClientBase.cs). */
type ChampModifiable = 'nom' | 'prenom' | 'mail' | 'telPrincipal' | 'telPortable' | 'notes'
type FicheModifiee = Partial<Record<ChampModifiable, string>>

interface FicheCli {
  abrege: string
  nom: string
  compte: string
  siren: string
  adresse: string
  type: string
  etatCompte: string
  groupe: string
  naissance: string
  numPc: string
  mail: string
  telPrincipal: string
  telPortable: string
  modePaiement: string
  /** centimes */
  provision: number
  releveFacture: boolean
  factuPremiere: string
  factuDerniere: string
  encaissPremier: string
  encaissDernier: string
  nbFactures: number
  nbEncaissements: number
  derniereModif: string
  synchroInfogreffe: string
  notes: string
}

interface Mouvement {
  abrege: string
  /** aaaa-mm-jj */
  date: string
  libelle: string
  /** centimes */
  debit: number
  /** centimes */
  credit: number
  /** centimes */
  solde: number
}

interface Contact {
  abrege: string
  nom: string
  fonction: string
  tel: string
  mail: string
  principal: boolean
}

/** Ce que rend le pont pour la fiche d'un client (Pont/EcranFicheClientBase.cs, VueFicheClient). */
export interface VueFicheClient {
  mode: ModeLecture
  message: string | null
  fiche: (FicheCli & { nomBrut: string; prenom: string }) | null
  mouvements: Mouvement[]
  contacts: Contact[]
}

const Fiches: FicheCli[] = [
  { abrege: 'LEROY', nom: 'SELARL LEROY & ASSOCIES', compte: 'C-000142', siren: '412 875 330', adresse: '12 rue du Palais\n51100 Reims', type: 'En compte', etatCompte: 'Ouvert', groupe: 'Mandataires', naissance: '', numPc: '', mail: 'contact@leroy-associes.fr', telPrincipal: '03 26 40 11 22', telPortable: '06 12 45 78 90', modePaiement: 'Prelevement', provision: 150000, releveFacture: true, factuPremiere: '04/01/2019', factuDerniere: '02/09/2026', encaissPremier: '11/01/2019', encaissDernier: '28/08/2026', nbFactures: 412, nbEncaissements: 388, derniereModif: '02/09/2026', synchroInfogreffe: '08/09/2026', notes: 'Releve mensuel, envoi par courriel.' },
  { abrege: 'BLANC', nom: 'CABINET BLANC', compte: 'C-000188', siren: '509 221 004', adresse: '3 place Drouet\n51100 Reims', type: 'En compte', etatCompte: 'Ouvert', groupe: 'Mandataires', naissance: '', numPc: 'PC2026-042', mail: 's.blanc@cabinet-blanc.fr', telPrincipal: '03 26 40 55 01', telPortable: '', modePaiement: 'Virement', provision: 80000, releveFacture: false, factuPremiere: '12/03/2020', factuDerniere: '19/08/2026', encaissPremier: '20/03/2020', encaissDernier: '19/08/2026', nbFactures: 226, nbEncaissements: 210, derniereModif: '19/08/2026', synchroInfogreffe: '08/09/2026', notes: '' },
  { abrege: 'DUPONT', nom: 'SCP DUPONT-MARTIN', compte: 'C-000231', siren: '788 410 226', adresse: '22 rue Chanzy\n51100 Reims', type: 'En compte', etatCompte: 'Bloque', groupe: 'Avocats', naissance: '14/05/1971', numPc: '', mail: 'greffe@dupont-martin.fr', telPrincipal: '03 26 77 43 09', telPortable: '06 88 21 04 55', modePaiement: 'Cheque', provision: 0, releveFacture: false, factuPremiere: '08/06/2021', factuDerniere: '14/07/2026', encaissPremier: '15/06/2021', encaissDernier: '14/07/2026', nbFactures: 97, nbEncaissements: 95, derniereModif: '14/07/2026', synchroInfogreffe: '07/09/2026', notes: 'Compte bloque : relance impayes en cours.' },
]

const Mouvements: Mouvement[] = [
  { abrege: 'LEROY', date: '2026-07-04', libelle: 'Facture FA-44120', debit: 19485, credit: 0, solde: 19485 },
  { abrege: 'LEROY', date: '2026-07-28', libelle: 'Encaissement CH-4471', debit: 0, credit: 19485, solde: 0 },
  { abrege: 'LEROY', date: '2026-08-19', libelle: 'Facture FA-45120', debit: 81240, credit: 0, solde: 81240 },
  { abrege: 'BLANC', date: '2026-08-14', libelle: 'Facture FA-45121', debit: 32010, credit: 0, solde: 32010 },
  { abrege: 'DUPONT', date: '2026-06-02', libelle: 'Facture FA-43980', debit: 14500, credit: 0, solde: 14500 },
]

const Contacts: Contact[] = [
  { abrege: 'LEROY', nom: 'Antoine LEROY', fonction: 'Mandataire', tel: '03 26 40 11 22', mail: 'a.leroy@exemple.fr', principal: true },
  { abrege: 'LEROY', nom: 'Sarah HUET', fonction: 'Assistante', tel: '03 26 40 11 25', mail: 's.huet@exemple.fr', principal: false },
  { abrege: 'BLANC', nom: 'Sophie BLANC', fonction: 'Administratrice', tel: '03 26 40 55 01', mail: 's.blanc@exemple.fr', principal: true },
  { abrege: 'DUPONT', nom: 'Marc DUPONT', fonction: 'Avocat', tel: '03 26 77 43 09', mail: 'm.dupont@exemple.fr', principal: true },
]

/** Le champ tel que la base le porte : `nom` y reunit nom et prenom pour l'affichage, la saisie se compare a la colonne brute. */
const valeurEnBase = (fiche: VueFicheClient['fiche'], champ: ChampModifiable): string => (champ === 'nom' ? fiche?.nomBrut : fiche?.[champ]) ?? ''

/** « Replier » (Alt+L) vaut pour toutes les zones « À lire » de l'ecran (RepliLireEcran, formes/commun.tsx). */
export function EcranFicheClient() {
  return <RepliLireEcran><FicheClient /></RepliLireEcran>
}

function FicheClient() {
  const [ongletCompte, setOngletCompte] = useRepere('onglet compte', true)
  // La liste du choix : celle de l'ecran Clients (EcranFicheClient.Clients, la meme lecture).
  const [liste, setListe] = useState<VueClients | null>(null)
  const enBase = liste?.mode === 'serveur'
  // Le client choisi : son abrege en demonstration, son numero (rec.Client.Id) en base ; sans choix, le premier de la liste.
  const [choisi, setChoisi] = useRepere<string | null>('client choisi', null)
  const premier = enBase ? liste.clients[0]?.id : 'LEROY'
  const abrege = choisi ?? (premier === undefined ? '' : String(premier))
  // « Valider la fiche » : les champs changés (absents = ceux de la base), le compte rendu, et la relecture qu'il déclenche. Chaque client
  // garde les siens quand l'agent passe à un autre.
  const [saisie, setSaisie] = useBrouillon<FicheModifiee>(`client ${abrege}`, {})
  useSaisieDepliee(Object.keys(saisie).length > 0)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [relecture, setRelecture] = useState(0)
  useEffect(() => {
    let perime = false
    void appeler<VueClients>('EcranFicheClient.Clients').then((v) => { if (!perime) setListe(v) })
    return () => { perime = true }
  }, [relecture])
  // La fiche lue en base (EcranFicheClient.Fiche), et de quel client : celle d'un autre ne se montre pas.
  const [lu, setLu] = useState<{ client: string; vue: VueFicheClient } | null>(null)
  const lue = lu?.client === abrege ? lu.vue : null
  /** Un champ que la base porte deja n'est plus a enregistrer. */
  const retirerEcrits = useCallback((fiche: VueFicheClient['fiche']) => setSaisie((avant) => {
    const restent = (Object.entries(avant) as [ChampModifiable, string][]).filter(([c, v]) => v !== valeurEnBase(fiche, c))
    return restent.length === Object.keys(avant).length ? avant : Object.fromEntries(restent)
  }), [setSaisie])
  useEffect(() => {
    if (!enBase || abrege === '') return
    let perime = false
    void appeler<VueFicheClient>('EcranFicheClient.Fiche', Number(abrege)).then((v) => {
      if (perime) return
      setLu({ client: abrege, vue: v })
      if (v.fiche) retirerEcrits(v.fiche)
    })
    return () => { perime = true }
  }, [enBase, abrege, relecture, retirerEcrits])
  const choix = enBase ? [
    // Le client dont la fiche commencee est revenue, sorti de la liste entre-temps : sa fiche se lit quand meme.
    ...(choisi !== null && !liste.clients.some((c) => String(c.id) === choisi) ? [{ valeur: choisi, libelle: lue?.fiche ? `${lue.fiche.abrege} — ${lue.fiche.nom}` : `Client ${choisi}` }] : []),
    ...liste.clients.map((c) => ({ valeur: String(c.id), libelle: `${c.abrege} — ${c.nom}` })),
  ]
    : liste?.mode === 'demo' ? Fiches.map((f) => ({ valeur: f.abrege, libelle: `${f.abrege} — ${f.nom}` })) : []
  const fiche = enBase ? lue?.fiche ?? undefined : liste?.mode === 'demo' ? Fiches.find((f) => f.abrege === abrege) : undefined
  const mouvementsClient = enBase ? lue?.mouvements ?? [] : Mouvements.filter((m) => m.abrege === abrege)
  const contactsClient = enBase ? lue?.contacts ?? [] : Contacts.filter((c) => c.abrege === abrege)
  const provenance = enBase && lue !== null ? lue : liste
  const solde = mouvementsClient.at(-1)?.solde ?? 0

  // En base, un champ modifiable montre la saisie, sinon la valeur lue ; seuls les champs CHANGÉS partent au pont.
  const modifiable = enBase && lue?.mode === 'serveur'
  // Le libellé de la liste contient déjà le prénom. Afficher et comparer la saisie aux mêmes colonnes brutes.
  const valeurLue = (champ: ChampModifiable) => {
    if (enBase) return valeurEnBase(lue?.fiche ?? null, champ)
    return champ === 'prenom' ? '' : fiche?.[champ] ?? ''
  }
  const valeurDe = (champ: ChampModifiable) => saisie[champ] ?? valeurLue(champ)
  const changes = (Object.keys(saisie) as ChampModifiable[]).filter((c) => saisie[c] !== valeurLue(c))
  const saisir = (champ: ChampModifiable) => (e: { target: { value: string } }) => 
    setSaisie((avant) => avecChamp(avant, champ, e.target.value, valeurLue(champ)))

  /** « Valider la fiche » : les champs changés écrits par le serveur ; faite, la fiche et la liste sont relues ; refusée, le motif de
   *  RIG v2 s'affiche et rien n'est écrit. */
  async function validerFiche() {
    if (!fiche || changes.length === 0) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranFicheClient.Enregistrer', Number(abrege),
        Object.fromEntries(changes.map((c) => [c, saisie[c]])))
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) {
        // La saisie est finie des maintenant ; jusqu'a la relecture, la fiche montre ce qui vient d'etre ecrit.
        setLu((avant) => avant?.client === abrege && avant.vue.fiche
          ? { ...avant, vue: { ...avant.vue, fiche: { ...avant.vue.fiche, ...saisie, nom: avant.vue.fiche.nom, nomBrut: saisie.nom ?? avant.vue.fiche.nomBrut } } } : avant)
        setSaisie({})
        setRelecture((n) => n + 1)
      }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  // Le filtre des cartes (debits ou credits) et « Aller a un mouvement… » (Ctrl K) : ils montrent, ils ne
  // changent ni le solde ni les totaux, qui restent ceux du compte.
  const [filtreSens, setFiltreSens] = useRepere<'debit' | 'credit' | null>('sens', null)
  const [filtreRapide, setFiltreRapide] = useRepere('filtre des mouvements', '')
  const cherche = normaliser(filtreRapide.trim())
  // Cle de ligne = rang dans le compte : stable quand un filtre change, la selection reste sur les memes mouvements.
  const mouvementsAvecCle = mouvementsClient.map((m, i) => ({ m, cle: String(i) }))
  const mouvementsAffichesAvecCle = mouvementsAvecCle.filter(({ m }) =>
    (filtreSens === null || m[filtreSens] > 0)
    && (cherche === '' || normaliser(`${m.libelle} ${dateCourte(m.date)}`).includes(cherche)))
  const mouvementsAffiches = mouvementsAffichesAvecCle.map((x) => x.m)
  const selectionMouvements = useSelectionListe(mouvementsAffichesAvecCle.map((x) => x.cle))
  const mouvementsCoches = mouvementsAffichesAvecCle.filter((x) => selectionMouvements.estCochee(x.cle)).map((x) => x.m)
  // « Aller a un contact… » (Ctrl K) sur l'onglet Contacts : nom, role, e-mail, telephone.
  const [filtreContacts, setFiltreContacts] = useRepere('filtre des contacts', '')
  const chercheContact = normaliser(filtreContacts.trim())
  const contactsAvecCle = contactsClient.map((c, i) => ({ c, cle: `${i}:${c.nom}` }))
  const contactsAffichesAvecCle = chercheContact === '' ? contactsAvecCle
    : contactsAvecCle.filter(({ c }) => normaliser(`${c.nom} ${c.fonction} ${c.mail} ${c.tel}`).includes(chercheContact))
  const contactsAffiches = contactsAffichesAvecCle.map((x) => x.c)
  const selectionContacts = useSelectionListe(contactsAffichesAvecCle.map((x) => x.cle))
  const contactsCoches = contactsAffichesAvecCle.filter((x) => selectionContacts.estCochee(x.cle)).map((x) => x.c)
  const totalDebit = mouvementsClient.reduce((s, m) => s + m.debit, 0)
  const totalCredit = mouvementsClient.reduce((s, m) => s + m.credit, 0)
  const mouvementMax = mouvementsAffiches.reduce((x, m) => Math.max(x, m.debit, m.credit), 0)
  const soldeMax = mouvementsAffiches.reduce((x, m) => Math.max(x, m.solde), 0)
  const principaux = contactsClient.filter((c) => c.principal).length
  const euro = (c: number) => montant(c / 100)
  const basculerSens = (sens: 'debit' | 'credit') => () => setFiltreSens(filtreSens === sens ? null : sens)

  const choisir = (
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">Choisir un client</span>
      <select className="rig-saisie-champ__saisie" value={abrege} onChange={(e) => { setChoisi(e.target.value); setAnnonce(null) }}>
        {choix.map((c) => <option key={c.valeur} value={c.valeur}>{c.libelle}</option>)}
      </select>
    </label>
  )

  // Avant la reponse du pont, en panne, ou sans client en base : le choix et le motif, aucune fiche.
  if (fiche === undefined) {
    return (
      <div className="rig-proc__corps rig-proc__corps--simple" data-saisie-tenue="">
        <aside className="rig-zone rig-panneau rig-zone--defile">
          <ProvenanceEcran mode={provenance?.mode} message={provenance?.message} quoi="Fiches" />
          <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Client</div>
          {choix.length > 0 && choisir}
          {(!liste || (enBase && liste.clients.length > 0 && !lue)) && <p className="rig-vide" role="status">Chargement de la fiche client…</p>}
          {enBase && liste.clients.length === 0 && <p className="rig-eg-note" role="note">Aucun client en compte dans la base du greffe.</p>}
        </aside>
      </div>
    )
  }

  // Un champ que RIG v2 laisse modifier : a saisir en base, une tuile « À lire » sinon (« À saisir / À lire » : formes/commun.tsx).
  const champ = (libelle: string, cle: ChampModifiable, pleine = false) => {
    if (!modifiable) return <TuileLue libelle={libelle} valeur={valeurDe(cle)} pleine={pleine} />
    const commun = { className: 'rig-saisie-champ__saisie', value: valeurDe(cle), onChange: saisir(cle) }
    return (
      <label className={`rig-saisie-champ${pleine ? ' rig-saisie-champ--pleine' : ''}`}>
        <span className="rig-saisie-champ__libelle">{libelle}</span>
        {cle === 'notes' ? <textarea {...commun} rows={2} /> : <input {...commun} />}
      </label>
    )
  }

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <ProvenanceEcran mode={provenance?.mode} message={provenance?.message} quoi="Fiches" />
        <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Client</div>

        {choisir}

        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Entreprise</div>
          {modifiable && (
            <ZoneSaisir titre="Entreprise" nombre={3}>
              {champ('Raison sociale', 'nom', true)}
              {champ('Prénom', 'prenom', true)}
              {champ('E-mail du client', 'mail', true)}
            </ZoneSaisir>
          )}
          <ZoneLire titre="Entreprise">
            {!modifiable && champ('Raison sociale', 'nom', true)}
            <TuileLue libelle="N de compte" valeur={fiche.compte} />
            <TuileLue libelle="Siren" valeur={fiche.siren} />
            <TuileLue libelle="Adresse" valeur={fiche.adresse} pleine />
            <TuileLue libelle="Abrege" valeur={fiche.abrege} />
            <TuileLue libelle="Type de compte" valeur={fiche.type} />
            <TuileLue libelle="Etat du compte" valeur={fiche.etatCompte} />
            <TuileLue libelle="Groupe client" valeur={fiche.groupe} />
            <TuileLue libelle="Date de naissance" valeur={fiche.naissance} />
            <TuileLue libelle="N PC ou prevention" valeur={fiche.numPc} />
            {!modifiable && champ('E-mail du client', 'mail', true)}
          </ZoneLire>
        </div>

        {/* v2 : OPE_ENTREPRISE. */}
        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Telephones</div>
          {modifiable
            ? <ZoneSaisir titre="Telephones" nombre={2}>{champ('Principal', 'telPrincipal')}{champ('Portable', 'telPortable')}</ZoneSaisir>
            : <ZoneLire titre="Telephones">{champ('Principal', 'telPrincipal')}{champ('Portable', 'telPortable')}</ZoneLire>}
        </div>

        {/* v2 : OPE_PARAMETRAGE. */}
        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Parametrage</div>
          {modifiable && <RienASaisir />}
          <ZoneLire titre="Parametrage">
            <TuileLue libelle="Mode de paiement" valeur={fiche.modePaiement} />
            <TuileLue libelle="Montant de provision" valeur={euros(fiche.provision)} />
          </ZoneLire>
          <span className={`rig-etat rig-etat--${fiche.releveFacture ? 'ok' : 'attente'}`} style={{ marginTop: 'var(--rig-esp-2)' }}>
            {fiche.releveFacture ? 'Releve de facture actif' : 'Pas de releve de facture'}
          </span>
        </div>

        {/* v2 : OPE_INFORMATIONS. */}
        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Informations</div>
          {modifiable && <ZoneSaisir titre="Informations" nombre={1}>{champ('Notes client', 'notes', true)}</ZoneSaisir>}
          <ZoneLire titre="Informations">
            <TuileLue libelle="Premiere facture" valeur={fiche.factuPremiere} />
            <TuileLue libelle="Derniere facture" valeur={fiche.factuDerniere} />
            <TuileLue libelle="Premier encaissement" valeur={fiche.encaissPremier} />
            <TuileLue libelle="Dernier encaissement" valeur={fiche.encaissDernier} />
            <TuileLue libelle="Nb factures" valeur={fiche.nbFactures} />
            <TuileLue libelle="Nb encaissements" valeur={fiche.nbEncaissements} />
            <TuileLue libelle="Derniere modification" valeur={fiche.derniereModif} />
            <TuileLue libelle="Synchro Infogreffe" valeur={fiche.synchroInfogreffe} />
            {!modifiable && champ('Notes client', 'notes', true)}
          </ZoneLire>
        </div>

        {modifiable && (
          <div className="rig-criteres__actions">
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi || changes.length === 0}
                    title={changes.length === 0 ? 'Rien n\'est modifié : RIG v2 ne sauve rien.' : undefined}
                    onClick={() => { void validerFiche() }}>
              Valider la fiche
            </button>
            {changes.length > 0 && (
              <button type="button" className="rig-bouton rig-bouton--plat" disabled={envoi} title="Remet les valeurs de la base ; rien n'est enregistré"
                      onClick={() => { setSaisie({}); setAnnonce(null) }}>
                Abandonner la saisie
              </button>
            )}
          </div>
        )}
        <Annonce texte={annonce} />
      </aside>

      <ListeModerne etiquette={ongletCompte ? 'Compte' : 'Contacts'}>
        {ongletCompte ? (
          <EnteteListe titreMontre titre="Compte"
                       synthese={<>{mouvementsClient.length}{mouvementsClient.length > 1 ? ' mouvements' : ' mouvement'}
                         {' · solde actuel '}<b>{euro(solde)}</b></>}
                       filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller a un mouvement…' }} />
        ) : (
          <EnteteListe titre="Contacts"
                       synthese={<>{contactsClient.length}{contactsClient.length > 1 ? ' contacts' : ' contact'}{' · '}
                         <b>{principaux}</b>{' principal'}</>}
                       filtre={{ valeur: filtreContacts, changer: setFiltreContacts, indication: 'Aller a un contact…' }} />
        )}

        {ongletCompte && (
          <CartesChiffrees cartes={[
            { cle: 'solde', titre: 'Solde actuel', valeur: euro(solde) },
            { cle: 'debit', titre: 'Debits', valeur: euro(totalDebit),
              complement: `${mouvementsClient.filter((m) => m.debit > 0).length} mouvement(s)`,
              actif: filtreSens === 'debit', choisir: basculerSens('debit'),
              indication: filtreSens === 'debit' ? 'Tous les mouvements' : 'Seulement les debits' },
            { cle: 'credit', titre: 'Credits', valeur: euro(totalCredit),
              complement: `${mouvementsClient.filter((m) => m.credit > 0).length} mouvement(s)`,
              actif: filtreSens === 'credit', choisir: basculerSens('credit'),
              indication: filtreSens === 'credit' ? 'Tous les mouvements' : 'Seulement les credits' },
          ]} />
        )}

        {/* Les deux onglets de la fiche, en puces comptees (decision du lot 7 : onglets de listes differentes). */}
        <VuesListe vues={[
          { cle: 'compte', libelle: 'Compte', compte: mouvementsClient.length },
          { cle: 'contacts', libelle: 'Contacts', compte: contactsClient.length },
        ]} active={ongletCompte ? 'compte' : 'contacts'} choisir={(cle) => setOngletCompte(cle === 'compte')} />

        {ongletCompte ? (
          <div className="rig-table-cadre">
            <table className="rig-table rig-lm-table">
              <colgroup>
                <col style={{ width: 34 }} /><col style={{ width: '14%' }} /><col /><col style={{ width: '19%' }} /><col style={{ width: '19%' }} />
                <col style={{ width: '19%' }} />
              </colgroup>
              <thead>
                <tr>
                  <EnteteCase etat={selectionMouvements.etat} basculer={selectionMouvements.basculerToutes} desactive={mouvementsAffiches.length === 0} />
                  <th>Date</th>
                  <th>Mouvement</th>
                  <th className="rig-lm-droite">Debit</th>
                  <th className="rig-lm-droite">Credit</th>
                  <th className="rig-lm-droite">Solde</th>
                </tr>
              </thead>
              <tbody>
                {mouvementsAffichesAvecCle.map(({ m, cle }) => (
                  <tr key={cle} className={selectionMouvements.estCochee(cle) ? 'rig-lm-cochee' : undefined}>
                    <CelluleCase cochee={selectionMouvements.estCochee(cle)} basculer={(plage) => selectionMouvements.basculer(cle, plage)}
                                 libelle={`Cocher le mouvement ${m.libelle} du ${dateCourte(m.date)}`} />
                    <td className="rig-table__mono">{dateCourte(m.date)}</td>
                    <td title={m.libelle}>{m.libelle}</td>
                    <td className="rig-lm-droite">{m.debit > 0 && <MontantBarre valeur={m.debit} max={mouvementMax} texte={euro(m.debit)} />}</td>
                    <td className="rig-lm-droite">{m.credit > 0 && <MontantBarre valeur={m.credit} max={mouvementMax} texte={euro(m.credit)} />}</td>
                    <td className="rig-lm-droite"><MontantBarre valeur={m.solde} max={soldeMax} texte={euro(m.solde)} /></td>
                  </tr>
                ))}
                {mouvementsClient.length === 0 && (
                  <tr><td colSpan={6} className="rig-table__vide">Aucun mouvement sur ce compte.</td></tr>
                )}
                {mouvementsClient.length > 0 && mouvementsAffiches.length === 0 && (
                  <tr><td colSpan={6} className="rig-table__vide">Aucun mouvement ne repond a ce filtre.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        ) : (
          <div className="rig-table-cadre">
            <table className="rig-table rig-lm-table">
              <colgroup>
                <col style={{ width: 34 }} /><col /><col style={{ width: '20%' }} /><col style={{ width: '30%' }} /><col style={{ width: '13%' }} />
              </colgroup>
              <thead>
                <tr>
                  <EnteteCase etat={selectionContacts.etat} basculer={selectionContacts.basculerToutes} desactive={contactsAffiches.length === 0} />
                  <th>Contact</th>
                  <th>Telephone</th>
                  <th>E-mail</th>
                  <th>Principal</th>
                </tr>
              </thead>
              <tbody>
                {contactsAffichesAvecCle.map(({ c, cle }) => (
                  <tr key={cle} className={selectionContacts.estCochee(cle) ? 'rig-lm-cochee' : undefined}>
                    <CelluleCase cochee={selectionContacts.estCochee(cle)} basculer={(plage) => selectionContacts.basculer(cle, plage)}
                                 libelle={`Cocher le contact ${c.nom}`} />
                    <CelluleIdentite nom={c.nom} objet={c.fonction} titre={`${c.nom} — ${c.fonction}`} />
                    <td className="rig-table__mono">{c.tel}</td>
                    <td className="rig-table__mono" title={c.mail}>{c.mail}</td>
                    <td>{c.principal && <PointEtat teinte="vert">oui</PointEtat>}</td>
                  </tr>
                ))}
                {contactsClient.length === 0 && (
                  <tr><td colSpan={5} className="rig-table__vide">Aucun contact enregistre.</td></tr>
                )}
                {contactsClient.length > 0 && contactsAffiches.length === 0 && (
                  <tr><td colSpan={5} className="rig-table__vide">{`Aucun des ${contactsClient.length} contacts ne contient « ${filtreContacts.trim()} ».`}</td></tr>
                )}
              </tbody>
            </table>
          </div>
        )}

        {ongletCompte ? (
          <BarreSelection nombre={mouvementsCoches.length} vider={selectionMouvements.vider}
                          actions={actionsExportCopie({
                            fichier: `compte-${abrege}-selection.csv`,
                            entetes: ['Date', 'Mouvement', 'Debit', 'Credit', 'Solde'],
                            lignes: () => mouvementsCoches.map((m) => [
                              dateCourte(m.date), m.libelle, m.debit > 0 ? euros(m.debit) : '', m.credit > 0 ? euros(m.credit) : '', euros(m.solde),
                            ]),
                          })} />
        ) : (
          <BarreSelection nombre={contactsCoches.length} vider={selectionContacts.vider}
                          actions={actionsExportCopie({
                            fichier: `contacts-${abrege}-selection.csv`,
                            entetes: ['Contact', 'Role', 'Telephone', 'E-mail', 'Principal'],
                            lignes: () => contactsCoches.map((c) => [c.nom, c.fonction, c.tel, c.mail, c.principal ? 'oui' : '']),
                          })} />
        )}

        {ongletCompte ? (
          <PiedListe>
            <span><b>{mouvementsAffiches.length}</b>{mouvementsAffiches.length > 1 ? ' mouvements affiches' : ' mouvement affiche'}</span>
            <span>Debit <b>{euro(totalDebit)}</b></span>
            <span>Credit <b>{euro(totalCredit)}</b></span>
            <span>Solde <b>{euro(solde)}</b></span>
          </PiedListe>
        ) : (
          <PiedListe>
            <span><b>{contactsAffiches.length}</b>{contactsAffiches.length > 1 ? ' contacts' : ' contact'}</span>
            <span>Principal <b>{principaux}</b></span>
          </PiedListe>
        )}
      </ListeModerne>
    </div>
  )
}

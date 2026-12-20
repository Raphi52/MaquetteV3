// Ecran de la procedure PROC_ENCAISS.
//
// Sources RIG v2 (D:\RigApplication\Source\RIG\DLL\Processus\PROC_ENCAISS) :
//   - Saisie/OPE_FORM_SAISIE : txtPayeur, rcbModePaiement, txtBanque,
//     txtNumTitre, rigMontant, _ultDateVirement, rigchkRecu, txtAdresseRecu,
//     txtCommentaire, lblEncaissRepris
//   - Saisie/OPE_VENTILATIONS + GridViewEncaissementVentilations : colonnes
//     « N° identifiant », « Affaire », « Client », « Abrégé client »,
//     « Montant », « Solde (affaire / client) »
//
// Porte depuis Components/Ecrans/EcranEncaissements.razor (lot 4) : meme
// balisage, memes classes CSS. La date de virement de depart
// (JeuDemo.Aujourdhui) vient de Pont/EcranEncaissements.cs ; les ventilations
// de demonstration etaient declarees dans l'ecran et l'ont suivi. Montants en
// centimes entiers (le C# calculait en decimal, exact).
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 12, 27/11/2026 ; marche du lot 17) : avec un serveur, l'ecran part de
// l'encaissement que RIG v2 prepare (Pont/EcranEncaissements.cs, Depart ; Serveur/Socle/EcransMain/LectureEncaissements.cs) --
// ouvert pour un dossier, une ventilation par couple affaire et client de ses factures, au solde du, cochee ; depuis l'accueil,
// un encaissement vide, sans ventilation (PROC_ENCAISS.cs:87). L'adresse de reçu proposée vient du premier client ventilé.
// Sans serveur, la demonstration ci-dessous, marquee « exemple » ; en panne, le motif et rien.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 4) : les ventilations prennent les
// briques de composants/ListeModerne.tsx. Tete (choisies, ventile sur encaisse, reste, « Aller a une ventilation… »
// Ctrl K, Entree coche ou decoche la ventilation restee seule), trois cartes : Ventile
// (anneau sur le montant encaisse ; le clic montre les seules ventilations choisies), Montants par client (le clic
// sur un client filtre), A ventiler. Une ligne par ventilation (client et abrege, montant avec sa
// mini-barre, ventile en point vert), pied de totaux. Le clic qui coche ou decoche une ventilation, la saisie et
// le compte rendu de ventilation ne changent pas ; les filtres montrent, ils ne cochent rien.

import { useEffect, useState } from 'react'
import { appeler } from '../pont'
import { euros } from '../format'
import { TableauEditionsGeste } from './formes/TableauEditionsGeste'
import { PourLeDossier } from '../composants/PourLeDossier'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, MontantBarre, PiedListe, PointEtat,
  actionsExportCopie, montant as texteMontant, normaliser, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import type { ContexteDossierVue } from '../plan/types'
import { Annonce, ZoneSaisir, type CompteRendu, type EditionGesteVue, type ResultatGesteVue } from './formes/commun'

interface Ventilation {
  identifiant: string
  affaire: string
  client: string
  abrege: string
  /** centimes */
  montant: number
  /** centimes */
  soldeAffaire: number
  /** centimes */
  soldeClient: number
  /** L'affaire et le client de la ventilation lue en base (Pont/EcranEncaissements.cs) : ce que « Valider » envoie. */
  idAffaire?: number
  idClient?: number
}

const modesDemo = [
  { code: 'CH', libelle: 'Cheque' }, { code: 'VI', libelle: 'Virement' },
  { code: 'CB', libelle: 'Carte bancaire' }, { code: 'ES', libelle: 'Especes' },
  { code: 'RBT', libelle: 'Remboursement' },
]

// Aucun arrondi ni préfixe numérique accepté. Le texte en cours est la seule source du montant.
function lireCentimes(texte: string): number | null {
  const m = /^(-?)([0-9]+)(?:[.,]([0-9]{1,2}))?$/.exec(texte.trim())
  if (!m) return null
  const n = Number(`${m[1]}${m[2]}${(m[3] ?? '').padEnd(2, '0')}`)
  return Number.isSafeInteger(n) && n !== 0 ? n : null
}

const texteEuros = (n: number) => `${n < 0 ? '-' : ''}${Math.floor(Math.abs(n) / 100)}.${String(Math.abs(n) % 100).padStart(2, '0')}`

const Lignes: Ventilation[] = [
  { identifiant: 'V-2026-8801', affaire: '2026B00811 — Immatriculation', client: 'SELARL LEROY & ASSOCIES', abrege: 'LEROY', montant: 19485, soldeAffaire: 19485, soldeClient: 81240 },
  { identifiant: 'V-2026-8802', affaire: '2019B00233 — Modification', client: 'SELARL LEROY & ASSOCIES', abrege: 'LEROY', montant: 16272, soldeAffaire: 16272, soldeClient: 81240 },
  { identifiant: 'V-2026-8803', affaire: '2011B00512 — Depot comptes', client: 'CABINET BLANC', abrege: 'BLANC', montant: 5352, soldeAffaire: 5352, soldeClient: 32010 },
  { identifiant: 'V-2026-8804', affaire: '2026B00790 — Procedure', client: 'SCP DUPONT-MARTIN', abrege: 'DUPONT', montant: 8891, soldeAffaire: 8891, soldeClient: 14500 },
]

// v2 : lblEncaissRepris, affiche quand la saisie reprend un encaissement deja
// enregistre.
const EncaissementRepris: string | null = 'E-2026-0447 du 02/09/2026'

/** Le numero de l'affaire d'une ventilation (« 2026B00811 — Immatriculation » -> « 2026B00811 »). */
const numeroAffaire = (l: Ventilation): string => l.affaire.split(' — ')[0] ?? ''

/** Les teintes de la carte « Montants par client », dans l'ordre d'apparition des clients. */
const TeintesClients: readonly Teinte[] = ['bleu', 'violet', 'orange', 'vert', 'ardoise', 'rouge']

/** Ce que rend le pont (Pont/EcranEncaissements.cs, VueEncaissement) : l'encaissement de depart lu dans la base. */
export interface VueEncaissement {
  payeur: string
  /** centimes */
  montant: number
  ventilations: Ventilation[]
  modes?: { code: string; libelle: string }[]
  adresseRecu?: string
  mode?: ModeLecture
  message?: string | null
}

export interface ProprietesEcranEncaissements {
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) : le reglement est pour elle
   *  (bloc « Pour le dossier », ses ventilations cochees). Absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

export function EcranEncaissements({ dossier = null }: ProprietesEcranEncaissements) {
  const [payeur, setPayeur] = useState('SELARL LEROY & ASSOCIES')
  const [modePaiement, setModePaiement] = useState('CH')
  // null tant que le pont n'a pas repondu (ou une fois la date effacee).
  const [dateVirement, setDateVirement] = useState<string | null>(null)
  const [recuDemande, setRecuDemande] = useState(true)
  const [banque, setBanque] = useState('CREDIT AGRICOLE')
  const [numTitre, setNumTitre] = useState('CH-4471902')
  const [commentaire, setCommentaire] = useState('')
  const [adresseRecu, setAdresseRecu] = useState('12 rue du Palais, 51100 Reims')
  const [montantTexte, setMontantTexte] = useState('357.57')
  const [saisies, setSaisies] = useState<Record<string, string>>({})
  // Ouvert depuis une affaire : les ventilations cochees au depart sont les SIENNES
  // (aucune si elle n'en a pas), jamais celles d'autres affaires.
  // null : la demonstration (pas encore de reponse du pont, ou mode « demo »).
  const [vue, setVue] = useState<VueEncaissement | null>(null)
  const modes = vue?.modes ?? modesDemo
  const source = vue ? vue.ventilations : Lignes
  const montant = lireCentimes(montantTexte)
  const lignes = source.map((l) => {
    const texte = source.length === 1 ? montantTexte : saisies[l.identifiant] ?? texteEuros(l.montant)
    const valeur = lireCentimes(texte)
    return { ...l, texte, montant: valeur ?? 0, invalide: valeur === null }
  })
  const repris = vue ? null : EncaissementRepris
  const [choisies, setChoisies] = useState<ReadonlySet<string>>(() => new Set(dossier
    ? Lignes.filter((l) => numeroAffaire(l) === dossier.numero).map((l) => l.identifiant)
    : ['V-2026-8801', 'V-2026-8802']))

  const numeroDossier = dossier?.numero ?? null
  // « Valider » (le geste de RIG v2, écrit par le serveur) : son compte rendu, et la relecture du départ qu'il déclenche.
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [editions, setEditions] = useState<EditionGesteVue[]>([])
  const [nonConfirme, setNonConfirme] = useState<'paiement' | 'recu' | null>(null)
  const [relecture, setRelecture] = useState(0)
  useEffect(() => {
    let perime = false
    void appeler<VueEncaissement>('EcranEncaissements.Depart', numeroDossier)
      .then((v) => {
        if (perime || v.mode === 'demo' || v.mode === undefined) return
        // La base remplace la demonstration : l'encaissement de depart de RIG v2, ses ventilations cochees.
        setVue(v)
        setPayeur(v.payeur)
        setSaisies({})
        setMontantTexte(texteEuros(v.montant))
        const disponibles = v.modes ?? modesDemo
        setModePaiement(disponibles.find(m => m.code === (v.montant < 0 ? 'RBT' : 'CH'))?.code ?? disponibles[0]?.code ?? '')
        setBanque('')
        setNumTitre('')
        setAdresseRecu(v.adresseRecu ?? '')
        setChoisies(new Set(v.ventilations.map((l) => l.identifiant)))
        setEnvoi(false)
      })
      .catch(() => {
        if (perime || !relecture) return
        setVue({ mode: 'erreur', message: 'Paiement enregistré. Impossible de relire le solde.', montant: 0, payeur: '', ventilations: [] })
        setMontantTexte('')
        setChoisies(new Set())
        setEnvoi(false)
      })
    return () => { perime = true }
  }, [numeroDossier, relecture])

  useEffect(() => {
    let perime = false
    void appeler<string>('EcranEncaissements.DateDuJour')
      .then((d) => { if (!perime) setDateVirement((avant) => avant ?? d) })
    return () => { perime = true }
  }, [])

  function basculer(id: string) {
    if (envoi) return
    setChoisies((avant) => {
      const s = new Set(avant)
      if (!s.delete(id)) s.add(id)
      return s
    })
  }

  const choix = lignes.filter((l) => choisies.has(l.identifiant))
  const initiale = source[0]?.idAffaire ?? null
  const somme = choix.reduce((s, l) => s + l.montant, 0)
  const invalide = choix.find(l => l.invalide)
  const ventile = invalide || !Number.isSafeInteger(somme) ? null : somme
  const nonVentile = montant === null || ventile === null || !Number.isSafeInteger(montant - ventile) ? null : montant - ventile
  function erreurSaisie() {
    if (!choix.length) return null
    if (montant === null) return 'Montant non nul attendu, avec deux décimales au maximum.'
    if (!modePaiement) return 'Aucun mode de paiement disponible.'
    if (montant < 0 && !['RBT', 'REG', 'PROFI'].includes(modePaiement)) return 'Montant négatif interdit pour ce mode de paiement.'
    if (montant > 0 && modePaiement === 'RBT') return 'Le montant du remboursement doit être négatif.'
    if (initiale !== null && !choix.some(l => l.idAffaire === initiale)) return 'Sélectionnez une ligne de l’affaire de départ.'
    if (invalide) return `Montant à corriger pour ${invalide.affaire} · montant non nul, deux décimales au maximum.`
    if (ventile === null) return 'Montant total trop élevé.'
    if (choix.some(l => Math.sign(l.montant) !== Math.sign(montant))) return 'Les montants des lignes doivent avoir le même signe que le paiement.'
    if (nonVentile !== 0) return 'La somme des lignes doit être égale au montant encaissé.'
    if (recuDemande && !adresseRecu.trim()) return 'Renseignez l’adresse du reçu ou décochez son émission.'
    return null
  }
  const erreur = erreurSaisie()
  const bloque = vue?.mode !== 'serveur' || envoi || nonConfirme === 'paiement' || !choix.length || erreur !== null

  /** « Valider » : l'encaissement et ses ventilations choisies, écrits par le serveur ; fait, le départ du dossier est relu (le reste dû). */
  async function valider() {
    if (bloque || montant === null) return
    setEnvoi(true)
    setNonConfirme(null)
    setAnnonce(null)
    setEditions([])
    try {
      const r = await appeler<ResultatGesteVue>('EcranEncaissements.Enregistrer', {
        payeur, mode: modePaiement, date: dateVirement, banque, numTitre, montant, commentaire,
        recuDemande, adresseRecu: recuDemande ? adresseRecu.trim() : '', affaireInitiale: initiale,
        ventilations: choix.map((l) => ({ idAffaire: l.idAffaire ?? 0, idClient: l.idClient ?? 0, montant: l.montant })),
      })
      if (r.fait) {
        const recu = r.editions?.[0]
        if (recuDemande && (r.editions?.length !== 1 || !recu?.produite || !recu.idEdition)) {
          setNonConfirme('recu')
        } else {
          setAnnonce(r.message)
          if (recuDemande && recu) setEditions([recu])
        }
        setRelecture((n) => n + 1)
      } else {
        setAnnonce(r.sansEcrivain ? r.message : { refus: r.message })
        setEnvoi(false)
      }
    } catch {
      setNonConfirme('paiement')
      setEnvoi(false)
    }
  }

  // Les filtres des cartes : les ventilations choisies seulement, un client. Ils montrent, ils ne cochent rien.
  const [seulementChoisies, setSeulementChoisies] = useState(false)
  const [filtreClient, setFiltreClient] = useState<string | null>(null)
  // « Aller a une ventilation… » (Ctrl K) : un payeur peut solder beaucoup d'affaires d'un coup.
  const [filtreRapide, setFiltreRapide] = useState('')
  const cherche = normaliser(filtreRapide.trim())
  const affichees = lignes.filter((l) => (!seulementChoisies || choisies.has(l.identifiant))
                                        && (filtreClient === null || l.abrege === filtreClient)
                                        && (cherche === '' || normaliser([l.identifiant, l.affaire, l.client, l.abrege].join(' ')).includes(cherche)))
  const montantMax = affichees.reduce((m, l) => Math.max(m, l.montant), 0)
  const repartition = vue ? choix : lignes
  const clients = [...new Set(repartition.map((l) => l.abrege))]
  const parClient = (abrege: string) => repartition.filter((l) => l.abrege === abrege).reduce((s, l) => s + l.montant, 0)
  const euro = (c: number | null) => c === null ? '—' : texteMontant(c / 100)
  // La case coche une ligne pour la copier ou l'exporter ; le clic sur la ligne, lui, la ventile (choisies).
  const selection = useSelectionListe(affichees.map((l) => l.identifiant))
  const cochees = affichees.filter((l) => selection.estCochee(l.identifiant))

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres rig-panneau">
        {dossier && <PourLeDossier dossier={dossier} />}

        <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Saisie d'encaissement</div>

        <ZoneSaisir titre="Saisie d'encaissement" nombre={recuDemande ? 9 : 8}>
          <label className="rig-saisie-champ rig-saisie-champ--pleine">
            <span className="rig-saisie-champ__libelle">Payeur</span>
            <input className="rig-saisie-champ__saisie" value={payeur} onChange={(e) => setPayeur(e.target.value)} />
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Mode</span>
            <select className="rig-saisie-champ__saisie" value={modePaiement} onChange={(e) => setModePaiement(e.target.value)}>
              {modes.map(m => <option key={m.code} value={m.code}>{m.libelle}</option>)}
            </select>
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Date de virement</span>
            <input className="rig-saisie-champ__saisie" type="date"
                   value={dateVirement ?? ''} onChange={(e) => setDateVirement(e.target.value || null)} />
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Banque</span>
            <input className="rig-saisie-champ__saisie" value={banque} onChange={(e) => setBanque(e.target.value)} />
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">N de titre</span>
            <input className="rig-saisie-champ__saisie" value={numTitre} onChange={(e) => setNumTitre(e.target.value)} />
          </label>
          <label className="rig-saisie-champ rig-saisie-champ--pleine">
            <span className="rig-saisie-champ__libelle">Montant encaisse</span>
            <input className="rig-saisie-champ__saisie" inputMode="decimal" aria-invalid={montant === null} disabled={envoi}
                   value={montantTexte} onChange={(e) => setMontantTexte(e.target.value)} />
          </label>
          <button className={`rig-bascule${recuDemande ? ' rig-bascule--actif' : ''}`}
                  aria-pressed={recuDemande} disabled={envoi} onClick={() => setRecuDemande(!recuDemande)}>
            <span className="rig-bascule__temoin"></span>
            <span>Emettre un recu</span>
          </button>
          {recuDemande && (
            <label className="rig-saisie-champ rig-saisie-champ--pleine">
              <span className="rig-saisie-champ__libelle">Adresse du recu</span>
              <textarea className="rig-saisie-champ__saisie" rows={2} maxLength={255} disabled={envoi}
                        value={adresseRecu} onChange={(e) => setAdresseRecu(e.target.value)}></textarea>
            </label>
          )}
          <label className="rig-saisie-champ rig-saisie-champ--pleine">
            <span className="rig-saisie-champ__libelle">Commentaire</span>
            <textarea className="rig-saisie-champ__saisie" rows={2}
                      value={commentaire} onChange={(e) => setCommentaire(e.target.value)}></textarea>
          </label>
        </ZoneSaisir>

        {repris !== null && (
          <span className="rig-etat rig-etat--attente">Encaissement repris : {repris}</span>
        )}

        {/* fix-ok: ajout du geste, pas un correctif -- mesure le 28/11/2026 au banc du parcours : PROC_ENCAISS « geste non prouve » ;
            l'ecran n'avait aucun bouton pour valider un encaissement (lot 12). */}
        {erreur && vue?.mode === 'serveur' && <p className="rig-eg-annonce" role="alert">{erreur}</p>}
        {vue && (
          <button type="button" className="rig-bouton rig-bouton--fort" disabled={bloque}
                  onClick={() => { void valider() }}>
            Valider l'encaissement
          </button>
        )}
        <Annonce texte={annonce} />
        {nonConfirme && <p className="rig-eg-annonce" role="alert">{nonConfirme === 'paiement'
          ? 'Enregistrement non confirmé. Vérifiez le solde avant toute nouvelle saisie.'
          : 'Paiement enregistré, reçu non confirmé. Ne ressaisissez pas le paiement.'}</p>}
      </aside>

      <ListeModerne etiquette="Ventilations">
        <EnteteListe titre="Ventilations"
                     synthese={<>{choisies.size}{` choisie(s) sur ${lignes.length} · `}<b>{euro(ventile)}</b>{' ventile(s) sur '}<b>{euro(montant)}</b>
                       {' · '}{nonVentile === null ? 'Montant à corriger' : nonVentile === 0 ? 'solde nul' : <><b>{euro(nonVentile)}</b>{' a ventiler'}</>}</>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller a une ventilation…',
                               valider: () => { if (affichees.length === 1) basculer(affichees[0]!.identifiant) } }} />
        {vue ? <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Ventilations" /> : <ProvenanceEcran mode="demo" quoi="Ventilations" />}

        <TableauEditionsGeste key={relecture} editions={editions} />
        <CartesChiffrees cartes={[
          { cle: 'ventile', titre: 'Ventile', valeur: euro(ventile), complement: `sur ${euro(montant)}`,
            teinte: 'vert',
            actif: seulementChoisies, choisir: () => setSeulementChoisies(!seulementChoisies),
            indication: seulementChoisies ? 'Toutes les ventilations' : 'Seulement les ventilations choisies' },
          { cle: 'clients', titre: 'Montants par client', valeur: euro(vue ? ventile : lignes.reduce((s, l) => s + l.montant, 0)),
            ...(filtreClient !== null ? { choisir: () => setFiltreClient(null), indication: 'Tous les clients' } : {}),
            segments: clients.map((abrege, i) => ({
              cle: abrege, libelle: abrege, valeur: parClient(abrege), texte: euro(parClient(abrege)),
              teinte: TeintesClients[i % TeintesClients.length]!, actif: filtreClient === abrege,
              choisir: () => setFiltreClient(filtreClient === abrege ? null : abrege),
            })) },
          { cle: 'reste', titre: 'A ventiler', valeur: nonVentile === 0 ? 'solde nul' : euro(nonVentile) },
        ]} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: '15%' }} /><col /><col style={{ width: '24%' }} /><col style={{ width: '16%' }} />
              <col style={{ width: '17%' }} /><col style={{ width: '10%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affichees.length === 0} />
                <th>N identifiant</th>
                <th>Client</th>
                <th>Affaire</th>
                <th className="rig-lm-droite">Montant</th>
                <th className="rig-lm-droite">Solde (affaire / client)</th>
                <th>Ventile</th>
              </tr>
            </thead>
            <tbody>
              {affichees.map((ligne) => {
                const choisi = choisies.has(ligne.identifiant)
                const cochee = selection.estCochee(ligne.identifiant)
                const classe = [choisi ? 'rig-ligne--valide' : '', cochee ? 'rig-lm-cochee' : ''].filter(Boolean).join(' ')
                return (
                  <tr key={ligne.identifiant} className={classe}
                      onClick={() => basculer(ligne.identifiant)}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(ligne.identifiant, plage)}
                                 libelle={`Cocher la ventilation ${ligne.identifiant}`} />
                    <td className="rig-table__mono">{ligne.identifiant}</td>
                    <CelluleIdentite nom={ligne.client} objet={ligne.abrege} titre={`${ligne.client} — ${ligne.abrege}`} />
                    <td title={ligne.affaire}>{ligne.affaire}</td>
                    <td className="rig-lm-droite">
                      {vue && choisi ? (
                        <input className="rig-saisie-champ__saisie" inputMode="decimal" disabled={envoi}
                               aria-label={`Montant pour ${ligne.affaire}`} aria-invalid={ligne.invalide}
                               value={ligne.texte} onClick={e => e.stopPropagation()}
                               onChange={e => {
                                 const texte = e.target.value
                                 if (source.length === 1) setMontantTexte(texte)
                                 else setSaisies(avant => ({ ...avant, [ligne.identifiant]: texte }))
                               }} />
                      ) : <MontantBarre valeur={ligne.montant} max={montantMax} texte={euro(ligne.montant)} />}
                    </td>
                    <td className="rig-lm-droite rig-table__mono">{euros(ligne.soldeAffaire)} / {euros(ligne.soldeClient)}</td>
                    <td>{choisi && <PointEtat teinte="vert">oui</PointEtat>}</td>
                  </tr>
                )
              })}
              {affichees.length === 0 && (
                <tr><td colSpan={7} className="rig-table__vide">Aucune ventilation ne repond a ce filtre.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({
                          fichier: 'encaissement-ventilations-selection.csv',
                          entetes: ['N identifiant', 'Client', 'Abrege', 'Affaire', 'Montant', 'Solde affaire', 'Solde client', 'Ventile'],
                          lignes: () => cochees.map((l) => [
                            l.identifiant, l.client, l.abrege, l.affaire, l.invalide ? '' : euros(l.montant), euros(l.soldeAffaire), euros(l.soldeClient),
                            choisies.has(l.identifiant) ? 'oui' : '',
                          ]),
                        })} />

        <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
          <span className={`rig-etat rig-etat--${nonVentile === 0 && choisies.size > 0 ? 'ok' : 'attente'}`}>
            {choisies.size === 0
              ? 'Choisissez les affaires a solder'
              : nonVentile === 0
                ? 'Encaissement entierement ventile'
                : 'Ventilation incomplete'}
          </span>
        </div>

        <PiedListe aide="Clic sur une ligne pour la ventiler ou la retirer.">
          <span><b>{affichees.length}</b>{affichees.length > 1 ? ' ventilations affichees' : ' ventilation affichee'}</span>
          <span>Ventile <b>{euro(ventile)}</b></span>
          <span>Encaisse <b>{euro(montant)}</b></span>
          <span>A ventiler <b>{euro(nonVentile)}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

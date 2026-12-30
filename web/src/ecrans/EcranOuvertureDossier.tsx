// Ouverture d'un dossier RCS pour une societe.
//
// Ecran qui manquait a la maquette : faire NAITRE l'affaire elle-meme, point
// d'entree d'une immatriculation arrivee du guichet unique. Sans origine RIG v2 :
// aucun ecran de l'ancienne application ne portait ce geste, il n'y a donc pas
// de procedure a citer.
//
// Les champs sont ceux des sections de Metier/InformationsDossier.cs (lecture
// du 15/09/2026 de RIG_DEV@SQL-DEV) : DOSSIER_RCS, INSCRIT_PM, CAPITAL,
// ACTIVITE, ETABLISSEMENT, DIRIGEANT.
//
// Porte depuis Components/Ecrans/EcranOuvertureDossier.razor (lot 3) : meme
// balisage, memes classes CSS. Les controles et l'ouverture elle-meme sont faits
// par Pont/EcranOuvertureDossier.cs, qui ecrit dans le registre partage
// (Metier/AffairesOuvertes.cs, conserve dans accueil.json). La coquille .razor
// passe sirenDemande, pose quand on arrive d'une recherche restee vide.
//
// BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 17, 26/11/2026) : branche au serveur, le tableau montre les
// derniers dossiers RCS de la base du greffe (Pont/EcranOuvertureDossierBase.cs, Serveur/Socle/EcransMain/
// LectureDossiersOuverts.cs) et « Ouvrir » n'ecrit pas (aucune ecriture RIG v2 a reproduire) : le pont le dit, la fiche
// reste. Le capital, la monnaie et l'origine ne sont pas des colonnes de ces fiches : leurs cellules restent vides, sans
// faux zero. Sans serveur, le registre de demonstration s'affiche marque « exemple » (ProvenanceEcran).
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 3) : la liste des dossiers ouverts
// prend les briques de composants/ListeModerne.tsx. Tete (synthese : nombre, capital ; « Aller a un dossier… »
// Ctrl K, le registre grandit a chaque ouverture), une ligne par dossier : la denomination en gras, le
// numero de gestion et le SIREN en gris, la forme et l'origine en pastilles, la date, le capital avec sa
// mini-barre (par monnaie), et un pied. Pas de vues ni de cartes : la colonne de gauche est une fiche a remplir,
// pas des criteres. La fiche, ses controles et l'ouverture ne changent pas.
//
// LE PROGRAMME ROUVERT (plan-faba250a, lot 6, 22/12/2026) : la fiche commencee pour un SIREN revient remplie (ficheModifiee.ts). Un dossier
// deja ouvert pour ce SIREN est dit sous les boutons, et ne s'ouvre pas une seconde fois.

import { useEffect, useState } from 'react'
import { useFinDeSaisie, useRepere } from '../brouillons'
import { useFicheModifiee } from './ficheModifiee'
import { MosaiqueDe } from './guichet/MosaiqueDe'
import { appeler } from '../pont'
import { dateSaisie, decimalLisible } from '../saisie'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, MontantBarre, Pastille, PiedListe,
  actionsExportCopie, montant, normaliser, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { ZoneSaisir } from './formes/commun'
import { Intitule } from '../composants/Vignette'

export interface LigneDossierOuvert {
  numero: string
  siren: string
  denomination: string
  forme: string
  immatriculation: string
  /** Le capital deja mis en forme (« 1 000 »), comme le ToString("N0") de Blazor. */
  capital: string
  monnaie: string
  origine: string
}

export interface VueOuverture {
  /** La date d'immatriculation proposee (aaaa-mm-jj). */
  aujourdhui: string
  ouverts: LigneDossierOuvert[]
  /** D'ou viennent les lignes (Pont/LectureEcranMain.cs) ; le motif d'une panne. */
  mode?: ModeLecture
  message?: string | null
}

export interface ResultatOuverture {
  message: string
  bloquant: boolean
  ouverts: LigneDossierOuvert[]
}

export interface ProprietesEcranOuvertureDossier {
  /**
   * SIREN pose a l'ouverture de l'ecran : l'agent arrive ici depuis une
   * recherche d'affaires restee vide, il ne doit pas retaper le numero.
   */
  sirenDemande?: string | null
}

/** Les trois portes reelles d'une immatriculation au greffe. */
const Origines = ['Guichet unique (INPI)', 'Demande recue au greffe', 'Depot au guichet']

const Formes = ['SAS', 'SASU', 'SARL', 'EURL', 'SA', 'SNC', 'SCI', 'Societe civile']

const Qualites = ['President', 'Directeur general', 'Gerant', 'Administrateur', 'Associe unique']

interface FicheOuverture {
  origine: string
  siren: string
  /** null tant que le pont n'a pas donne la date du jour. */
  dateImmat: string | null
  denomination: string
  formeJuridique: string
  /** Le texte tape, et le dernier montant lisible (src/saisie.ts, NombreSaisi). */
  capital: { texte: string; valeur: number }
  monnaie: string
  codeNaf: string
  activite: string
  adresseSiege: string
  dirigeant: string
  qualiteDirigeant: string
}

const FicheNeuve: FicheOuverture = {
  origine: Origines[0]!, siren: '', dateImmat: null, denomination: '', formeJuridique: Formes[0]!, capital: { texte: '1000', valeur: 1000 },
  monnaie: 'EUR', codeNaf: '', activite: '', adresseSiege: '', dirigeant: '', qualiteDirigeant: Qualites[0]!,
}

const chiffres = (siren: string) => siren.replace(/\D/g, '')

/** La teinte d'une forme juridique, par famille (actions, parts, civiles, personnes). */
const TeinteForme: Record<string, Teinte> = {
  SAS: 'bleu', SASU: 'bleu', SA: 'violet', SARL: 'vert', EURL: 'vert', SNC: 'orange', SCI: 'ardoise', 'Societe civile': 'ardoise',
}

/** La teinte de chaque porte d'entree (Origines). */
const TeinteOrigine: Record<string, Teinte> = {
  'Guichet unique (INPI)': 'violet', 'Demande recue au greffe': 'bleu', 'Depot au guichet': 'orange',
}

/** Le capital rendu par le pont en « N0 » (« 1 000 », separateur selon la culture) : ses seuls chiffres. */
export function valeurCapital(capital: string): number {
  const chiffres = capital.replace(/\D/g, '')
  return chiffres === '' ? 0 : Number(chiffres)
}

/** Les colonnes du tableau : case, Dossier, Forme, Origine, Immatriculation, Capital. */
const NbColonnes = 6

export function EcranOuvertureDossier({ sirenDemande }: ProprietesEcranOuvertureDossier) {
  const demande = (sirenDemande ?? '').trim()
  // Ce que l'ecran propose avant toute frappe ; seul ce que l'agent change est garde, sous le SIREN demande.
  const [depart, setDepart] = useState<FicheOuverture>(() => ({ ...FicheNeuve, siren: demande }))
  const { fiche: tenue, changer, oublier } = useFicheModifiee(`dossier ${demande === '' ? 'neuf' : demande}`, depart)
  const fiche = tenue ?? depart
  const poser = (champs: Partial<FicheOuverture>) => changer((f) => ({ ...f, ...champs }))

  const [message, setMessage] = useState('')
  const [bloquant, setBloquant] = useState(false)
  // null tant que le pont n'a pas repondu : ni ligne ni « aucun dossier ouvert ».
  const [ouverts, setOuverts] = useState<LigneDossierOuvert[] | null>(null)
  const [provenance, setProvenance] = useState<{ mode: ModeLecture | undefined; message: string | null | undefined } | null>(null)
  // « Aller a un dossier… » (Ctrl K) : filtre la liste AFFICHEE.
  const [filtreRapide, setFiltreRapide] = useRepere('filtre rapide', '')

  useEffect(() => {
    let perime = false
    void appeler<VueOuverture>('EcranOuvertureDossier.Vue').then((v) => {
      if (perime) return
      setDepart((d) => ({ ...d, dateImmat: d.dateImmat ?? v.aujourdhui }))
      setOuverts(v.ouverts)
      setProvenance({ mode: v.mode, message: v.message })
    })
    return () => { perime = true }
  }, [])

  // La fiche suivante reprend l'origine, la date, la forme, la monnaie et la qualite de celle-ci.
  function reinitialiserChamps() {
    const { origine, dateImmat, formeJuridique, monnaie, qualiteDirigeant } = fiche
    setDepart({ ...FicheNeuve, origine, dateImmat, formeJuridique, monnaie, qualiteDirigeant })
    oublier()
  }

  // Ouvert entre-temps (par un collegue, ou avant que le programme se ferme) : l'agent le lit, et rien ne part.
  const deja = chiffres(fiche.siren) === '' ? undefined : ouverts?.find((d) => chiffres(d.siren) === chiffres(fiche.siren))

  const finDeSaisie = useFinDeSaisie()
  async function ouvrir() {
    if (deja) return
    const r = await appeler<ResultatOuverture>('EcranOuvertureDossier.Ouvrir', {
      origine: fiche.origine, siren: fiche.siren, dateImmat: dateSaisie(fiche.dateImmat ?? ''), denomination: fiche.denomination,
      formeJuridique: fiche.formeJuridique, capital: fiche.capital.valeur, monnaie: fiche.monnaie,
    })
    setMessage(r.message)
    setBloquant(r.bloquant)
    // Base ou serveur muet : le refus revient sans liste, celle de l'écran reste (elle disait « aucun dossier ouvert »).
    if (!r.bloquant || r.ouverts.length > 0) setOuverts(r.ouverts)
    if (!r.bloquant) { reinitialiserChamps(); finDeSaisie() }
  }

  function viderLaFiche() {
    reinitialiserChamps()
    setMessage('')
    setBloquant(false)
  }

  const tous = ouverts ?? []
  const cherche = filtreRapide.trim()
  const chercheNormal = normaliser(cherche)
  const affiches = cherche === '' ? tous : tous.filter((d) => normaliser(
    [d.numero, d.siren, d.denomination, d.forme, d.origine].join(' ')).includes(chercheNormal))
  const selection = useSelectionListe(affiches.map((d) => d.numero),
    { tenues: useRepere<ReadonlySet<string>>('dossiers cochés', new Set()), etablie: ouverts !== null })
  const coches = affiches.filter((d) => selection.estCochee(d.numero))
  // Le capital se compare et s'additionne dans sa monnaie : une barre EUR ne se mesure pas a un capital CHF.
  // Un capital non lu (dossier de la base : cellule vide) ne compte ni dans les totaux ni dans les barres.
  const monnaies = [...new Set(affiches.filter((d) => d.capital !== '').map((d) => d.monnaie))]
  const capitalMax = (monnaie: string) => affiches.filter((d) => d.monnaie === monnaie).reduce((m, d) => Math.max(m, valeurCapital(d.capital)), 0)
  const capitalTotal = (monnaie: string) => affiches.filter((d) => d.monnaie === monnaie).reduce((s, d) => s + valeurCapital(d.capital), 0)
  // Un capital s'ecrit sans decimales, dans sa monnaie : « 50 000 CHF » (montant() du socle).
  const capitalEcrit = (m: string) => montant(capitalTotal(m), { devise: m, decimales: 0 })
  const totaux = monnaies.map(capitalEcrit).join(' · ')

  return (
    <div className="rig-proc__corps rig-fiche-et-liste" data-saisie-tenue="">

      <section className="rig-panneau rig-fiche-et-liste__fiche" aria-label="Ouverture d'un dossier">
        <Intitule className="rig-kicker">Ouverture d'un dossier</Intitule>

        <MosaiqueDe groupes={[
          { titre: 'La demande', champs: 3, contenu: (
            <ZoneSaisir titre="La demande" nombre={3}>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">D'ou vient la demande</span>
                <select className="rig-saisie-champ__saisie" value={fiche.origine} onChange={(e) => poser({ origine: e.target.value })}>
                  {Origines.map((o) => (
                    <option key={o} value={o}>{o}</option>
                  ))}
                </select>
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">N° SIREN</span>
                <input className="rig-saisie-champ__saisie" value={fiche.siren} onChange={(e) => poser({ siren: e.target.value })} placeholder="9 chiffres" />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Date d'immatriculation</span>
                <input className="rig-saisie-champ__saisie" type="date"
                       value={fiche.dateImmat ?? ''} onChange={(e) => poser({ dateImmat: e.target.value })} />
              </label>
            </ZoneSaisir>
          ) },
          { titre: 'La société', champs: 6, contenu: (
            <ZoneSaisir titre="La société" nombre={6}>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Denomination</span>
                <input className="rig-saisie-champ__saisie" value={fiche.denomination} onChange={(e) => poser({ denomination: e.target.value })} placeholder="raison sociale" />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Forme juridique utilisee</span>
                <select className="rig-saisie-champ__saisie" value={fiche.formeJuridique} onChange={(e) => poser({ formeJuridique: e.target.value })}>
                  {Formes.map((f) => (
                    <option key={f} value={f}>{f}</option>
                  ))}
                </select>
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Montant du capital</span>
                <input className="rig-saisie-champ__saisie" type="number"
                       value={fiche.capital.texte} onChange={(e) => {
                         const texte = e.target.value
                         changer((f) => ({ ...f, capital: { texte, valeur: decimalLisible(texte) ?? f.capital.valeur } }))
                       }} />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Code NAF</span>
                <input className="rig-saisie-champ__saisie" value={fiche.codeNaf} onChange={(e) => poser({ codeNaf: e.target.value })} placeholder="ex. 6201Z" />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Monnaie</span>
                <select className="rig-saisie-champ__saisie" value={fiche.monnaie} onChange={(e) => poser({ monnaie: e.target.value })}>
                  <option>EUR</option><option>CHF</option><option>USD</option>
                </select>
              </label>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Activites (indiquees sur le Kbis)</span>
                <input className="rig-saisie-champ__saisie" value={fiche.activite} onChange={(e) => poser({ activite: e.target.value })} />
              </label>
            </ZoneSaisir>
          ) },
          { titre: 'Le siège', champs: 1, contenu: (
            <ZoneSaisir titre="Le siège" nombre={1}>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Adresse du siege</span>
                <input className="rig-saisie-champ__saisie" value={fiche.adresseSiege} onChange={(e) => poser({ adresseSiege: e.target.value })} />
              </label>
            </ZoneSaisir>
          ) },
          { titre: 'Le dirigeant', champs: 2, contenu: (
            <ZoneSaisir titre="Le dirigeant" nombre={2}>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Dirigeant</span>
                <input className="rig-saisie-champ__saisie" value={fiche.dirigeant} onChange={(e) => poser({ dirigeant: e.target.value })} />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Qualite</span>
                <select className="rig-saisie-champ__saisie" value={fiche.qualiteDirigeant} onChange={(e) => poser({ qualiteDirigeant: e.target.value })}>
                  {Qualites.map((q) => (
                    <option key={q} value={q}>{q}</option>
                  ))}
                </select>
              </label>
            </ZoneSaisir>
          ) },
        ]} />

        <div className="rig-fiche-et-liste__gestes rig-gestes-hauts">
          <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={deja !== undefined} onClick={() => void ouvrir()}>Ouvrir le dossier</button>
          <button type="button" className="rig-lm-outil" onClick={viderLaFiche}>Vider</button>
        </div>

        {deja && (
          <div className="rig-etat rig-etat--attente rig-etat--phrase" role="alert">
            {`Ce SIREN a déjà un dossier ouvert : ${deja.numero}. Rien ne sera créé en double.`}
          </div>
        )}

        {/* Une PHRASE, pas une pastille : « rig-etat » interdit le retour a
            la ligne (voulu pour les etats de tableau), ce qui faisait
            deborder ce message hors de la colonne. */}
        {message !== '' && (
          <div className={`rig-etat rig-etat--${bloquant ? 'attente' : 'ok'} rig-etat--phrase`} role="status">
            {message}
          </div>
        )}
      </section>

      <ListeModerne etiquette="Dossiers ouverts">
        <EnteteListe titre="Dossiers ouverts"
                     synthese={ouverts ? <>{affiches.length}{' dossier(s)'}{monnaies.length > 0 ? ` · capital ${totaux}` : ''}</> : undefined}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller a un dossier…' }} />

        {provenance && <ProvenanceEcran mode={provenance.mode} message={provenance.message} quoi="Dossiers" />}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col /><col style={{ width: '13%' }} /><col style={{ width: '22%' }} /><col style={{ width: '15%' }} />
              <col style={{ width: '20%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affiches.length === 0} />
                <th>Dossier</th>
                <th>Forme</th>
                <th>Origine</th>
                <th>Immatriculation</th>
                <th className="rig-lm-droite">Capital</th>
              </tr>
            </thead>
            <tbody>
              {affiches.map((d) => (
                <tr key={d.numero} className={selection.estCochee(d.numero) ? 'rig-lm-cochee' : undefined}>
                  <CelluleCase cochee={selection.estCochee(d.numero)} basculer={(plage) => selection.basculer(d.numero, plage)}
                               libelle={`Cocher le dossier ${d.numero}`} />
                  <CelluleIdentite nom={d.denomination} titre={`${d.denomination} · ${d.numero} · SIREN ${d.siren}`}
                                   objet={<><span>{d.numero}</span>{' · SIREN '}{d.siren}</>} />
                  <td><Pastille teinte={TeinteForme[d.forme] ?? 'gris'}>{d.forme}</Pastille></td>
                  <td title={d.origine}>{d.origine !== '' && <Pastille teinte={TeinteOrigine[d.origine] ?? 'gris'}>{d.origine}</Pastille>}</td>
                  <td className="rig-table__mono">{d.immatriculation}</td>
                  {d.capital === '' ? <td className="rig-lm-droite" /> : (
                    <td className="rig-lm-droite" title={`${d.capital} ${d.monnaie}`}>
                      <MontantBarre valeur={valeurCapital(d.capital)} max={capitalMax(d.monnaie)} texte={`${d.capital} ${d.monnaie}`} />
                    </td>
                  )}
                </tr>
              ))}
              {ouverts && ouverts.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  Aucun dossier ouvert pour l'instant : remplissez la fiche.
                </td></tr>
              )}
              {tous.length > 0 && affiches.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {`Aucun des ${tous.length} dossiers ne contient « ${cherche} ».`}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={coches.length} vider={selection.vider}
                        actions={actionsExportCopie({
                          fichier: 'dossiers-ouverts-selection.csv',
                          entetes: ['Dossier', 'SIREN', 'Denomination', 'Forme', 'Origine', 'Immatriculation', 'Capital', 'Monnaie'],
                          lignes: () => coches.map((d) => [d.numero, d.siren, d.denomination, d.forme, d.origine, d.immatriculation, d.capital, d.monnaie]),
                        })} />

        {ouverts && (
          <PiedListe>
            <span><b>{affiches.length}</b>{affiches.length > 1 ? ' dossiers ouverts' : ' dossier ouvert'}</span>
            {monnaies.map((m) => <span key={m}>Capital <b>{capitalEcrit(m)}</b></span>)}
          </PiedListe>
        )}
      </ListeModerne>
    </div>
  )
}

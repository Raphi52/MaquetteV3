// Commandes web (PROC_COMMANDES_WEB) — LA SAISIE AU GUICHET lue en base : la carte « Client et envoi » d'une commande au guichet et sa
// fenêtre de choix du client. Lot 3 du plan « Commandes web : parité complète avec NéoRIG à jour » (03/12/2026), repris de NéoRIG à jour
// (origin/dev de D:\RIG-V3) : ClientRetenuNode (client facturé et destinataire, « Choisir… » / « Changer… », référence et « à l'attention
// de », toque ou boîte sans frais postaux), les cases « Autre destinataire », « Remise au guichet », « Non facturable », la liste
// « Commandes en cours » avec « Ajouter une commande », « Retirer » et « Annuler la commande » (confirmée), et ChoixClientDialogue (les personnes de la commande —
// l'intéressé, le dirigeant —, la recherche d'un client existant, le nouveau client divers). Libellés de Libelles.resx.
// Les règles et les écritures sont dans le pont (Pont/EcranCommandesWebGuichet.cs) et le serveur (GuichetCommandesWeb.cs) : ce composant
// affiche et remonte les gestes.

import { Saisie, type Geste } from '../../session'
import { Intitule } from '../../composants/Vignette'
import { MosaiqueDe } from '../guichet/MosaiqueDe'

export interface OptionGuichetCw { valeur: string; libelle: string }
export interface ClientRetenuCw {
  id: number
  nom: string
  abrege: string
  adresse: string | null
  toque: boolean
  enCompte: boolean
  reference: string
  attention: string
}
export interface ClientTrouveCw { id: number; nom: string; abrege: string; type: string; adresse: string; selectionne: boolean }
export interface PersonneCw { nom: string; adresse: string | null }
export interface NouveauClientCw {
  civilite: string
  nom: string
  prenom: string
  voie: string
  complement: string
  codePostal: string
  ville: string
}
export interface ChoixClientCw {
  role: string
  titre: string
  interesse: PersonneCw | null
  dirigeant: PersonneCw | null
  sansPersonne: string | null
  sansDirigeant: string | null
  recherche: string
  trouves: ClientTrouveCw[]
  messageRecherche: string | null
  civilites: OptionGuichetCw[]
  nouveau: NouveauClientCw
  erreur: string | null
}
export interface CommandeSaisieCw { id: number; dossier: string; produits: string; affichee: boolean }
export interface GuichetCw extends EnvoiCw {
  famille: string
  familles: OptionGuichetCw[]
  commandes: CommandeSaisieCw[]
  valider: string
  /** La question « Annuler la commande » ouverte (AnnulerSaisie_Question), null fermée. */
  annulation: string | null
}

/** Un client retenu (ClientRetenuNode) : son nom et son abrégé, son adresse, « Choisir… » ou « Changer… », puis sa référence et
 *  « à l'attention de », grisées tant qu'aucun client n'est retenu (leur invite tient lieu de libellé). */
function ClientRetenu({ libelle, role, c, geste }: { libelle: string; role: string; c: ClientRetenuCw | null; geste: Geste }) {
  const champ = (nom: string) => (valeur: string) => geste('GuichetTexte', { champ: nom, valeur })
  return (
    <div className="rig-tcw__client" aria-label={libelle}>
      <div className="rig-tcw__client-ligne">
        <Intitule balise="span" className="rig-tcw__section">{libelle}</Intitule>
        {c ? (
          <span className="rig-tcw__client-nom">
            <b>{c.nom}</b> <span className="rig-tcw__discret">{c.abrege} · {c.enCompte ? 'Client en compte' : 'Client divers'}</span>
          </span>
        ) : <span className="rig-tcw__discret">Aucun client choisi</span>}
        <button className="rig-bouton rig-tcw__bouton" onClick={() => geste('OuvrirChoixClient', role)}>{c ? 'Changer…' : 'Choisir…'}</button>
      </div>
      {c && (
        <div className="rig-tcw__discret">
          {c.adresse ?? 'adresse inconnue'}
          {c.toque && ' · toque ou boîte au greffe : sans frais postaux'}
        </div>
      )}
      <div className="rig-tcw__client-ligne">
        <Saisie className="rig-saisie-champ__saisie" aria-label={`Référence (${libelle})`} placeholder="Référence" disabled={!c}
                valeur={c?.reference ?? ''} changer={champ(role === 'Destinataire' ? 'ReferenceDestinataire' : 'ReferenceFacture')} />
        <Saisie className="rig-saisie-champ__saisie" aria-label={`À l'attention de (${libelle})`} placeholder="À l'attention de" disabled={!c}
                valeur={c?.attention ?? ''} changer={champ(role === 'Destinataire' ? 'AttentionDestinataire' : 'AttentionFacture')} />
      </div>
    </div>
  )
}

export interface EnvoiCw {
  facture: ClientRetenuCw | null
  destinataire: ClientRetenuCw | null
  destinataireDifferent: boolean
  remiseAuGuichet: boolean
  nonFacturable: boolean
  choix: ChoixClientCw | null
}

/** Les clients et les trois cases de l'envoi : la carte du guichet des commandes web et le panier de « Réquisitions ». */
export function ClientsEtEnvoi({ g, geste }: { g: EnvoiCw; geste: Geste }) {
  const caseEnvoi = (cle: string, coche: boolean, libelle: string) => (
    <label className="rig-tcw__case">
      <input type="checkbox" checked={coche} onChange={(e) => geste('GuichetCase', { cle, coche: e.currentTarget.checked })} /> {libelle}
    </label>
  )
  return (
    <>
      <ClientRetenu libelle="Client facturé" role="Facture" c={g.facture} geste={geste} />
      {g.destinataireDifferent && <ClientRetenu libelle="Client destinataire" role="Destinataire" c={g.destinataire} geste={geste} />}
      <div className="rig-tcw__client-ligne">
        {caseEnvoi('DestinataireDifferent', g.destinataireDifferent, 'Autre destinataire')}
        {caseEnvoi('RemiseAuGuichet', g.remiseAuGuichet, 'Remise au guichet')}
        {caseEnvoi('NonFacturable', g.nonFacturable, 'Non facturable')}
      </div>
    </>
  )
}

/** La carte « Client et envoi » d'une commande au guichet, et ses « Commandes en cours ». */
export function CarteGuichet({ g, geste }: { g: GuichetCw; geste: Geste }) {
  const plusieurs = g.commandes.length > 1
  return (
    <>
      <section className="rig-tcw__zone rig-tcw__guichet" aria-label="Client et envoi">
        <div className="rig-tcw__zone-tete">
          <Intitule balise="span" className="rig-tcw__section">Client et envoi</Intitule>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Type de commande</span>
            <select className="rig-saisie-champ__saisie" value={g.famille} onChange={(e) => geste('ChoisirTypeSaisi', e.currentTarget.value)}>
              {g.familles.map((f) => <option key={f.valeur} value={f.valeur}>{f.libelle}</option>)}
            </select>
          </label>
        </div>
        <ClientsEtEnvoi g={g} geste={geste} />
      </section>
      <section className="rig-tcw__zone" aria-label="Commandes en cours">
        <div className="rig-tcw__zone-tete"><Intitule balise="span" className="rig-tcw__section">Commandes en cours</Intitule></div>
        <table className="rig-table rig-tcw__table">
          <thead><tr><th>Dossier</th><th>Produits</th>{plusieurs && <th />}</tr></thead>
          <tbody>
            {g.commandes.map((c) => (
              <tr key={c.id} className={c.affichee ? 'rig-tcw__ligne-active' : undefined} onClick={() => geste('Choisir', c.id)}>
                <td>{c.affichee ? <b>{c.dossier}</b> : c.dossier}</td>
                <td>{c.produits}</td>
                {plusieurs && (
                  <td>
                    <button className="rig-bouton rig-tcw__bouton" title="Retire cette commande de la saisie : elle est supprimée, les autres restent."
                            onClick={(e) => { e.stopPropagation(); geste('RetirerCommande', c.id) }}>Retirer</button>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
        <div className="rig-tcw__actions-saisie">
          <button className="rig-bouton" title="Garde la commande affichée et en prépare une autre : la recherche se vide, le prochain dossier ajouté ouvre la commande suivante."
                  onClick={() => geste('AjouterCommande')}>Ajouter une commande</button>
          <button className="rig-bouton" onClick={() => geste('AnnulerSaisie')}>Annuler la commande</button>
        </div>
      </section>
      {/* La confirmation de NéoRIG (CommandesWebViewModel.cs:1412-1417, AnnulerSaisie_*) : rien n'est supprimé avant le premier bouton. */}
      {g.annulation && (
        <div className="rig-voile" onClick={() => geste('GarderSaisie')}>
          <div className="rig-tcw__dialogue" role="alertdialog" aria-label="Annuler la commande" onClick={(e) => e.stopPropagation()}>
            <Intitule className="rig-tcw__dialogue-titre">Annuler la commande</Intitule>
            <div>{g.annulation}</div>
            <div className="rig-tcw__dialogue-pied">
              <button className="rig-bouton rig-bouton--fort" onClick={() => geste('ConfirmerAnnulerSaisie')}>Annuler la commande</button>
              <button className="rig-bouton" onClick={() => geste('GarderSaisie')}>Garder la commande</button>
            </div>
          </div>
        </div>
      )}
    </>
  )
}

/** La fenêtre de choix du client (ChoixClientDialogue) : elle ne se ferme que sur un client retenu ; un refus y reste affiché. */
export function ChoixClient({ c, geste }: { c: ChoixClientCw; geste: Geste }) {
  const champ = (nom: string) => (valeur: string) => geste('GuichetTexte', { champ: nom, valeur })
  const choisi = c.trouves.some((t) => t.selectionne)
  const personne = (libelle: string, p: PersonneCw, retenir: string) => (
    <div className="rig-tcw__client-ligne">
      <span className="rig-tcw__libelle-fiche">{libelle}</span>
      <span><b>{p.nom}</b> <span className="rig-tcw__discret">{p.adresse ?? 'adresse inconnue : ne peut pas être retenu'}</span></span>
      <button className="rig-bouton rig-tcw__bouton" disabled={p.adresse === null} onClick={() => geste(retenir)}>Retenir</button>
    </div>
  )
  return (
    <div className="rig-voile" onClick={() => geste('FermerChoixClient')}>
      <div className="rig-tcw__dialogue" role="dialog" aria-label={c.titre} onClick={(e) => e.stopPropagation()}>
        <Intitule className="rig-tcw__dialogue-titre">{c.titre}</Intitule>
        <div className="rig-tcw__discret">
          Un client qui n'existe pas encore est enregistré comme client divers dès qu'il est retenu, comme en V2 ; un client identique est repris.
        </div>
        {c.erreur && <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente" role="alert">{c.erreur}</div>}

        <MosaiqueDe groupes={[
          { titre: 'Personnes de la commande', champs: 2, liste: true, contenu: <>
            {c.interesse && personne("L'intéressé", c.interesse, 'RetenirInteresse')}
            {c.dirigeant && personne('Le dirigeant', c.dirigeant, 'RetenirDirigeant')}
            {c.sansPersonne && <div className="rig-tcw__discret">{c.sansPersonne}</div>}
            {c.sansDirigeant && <div className="rig-tcw__discret">{c.sansDirigeant}</div>}
          </> },
          { titre: 'Client existant', champs: 1, liste: true, contenu: <>
            <div className="rig-tcw__client-ligne">
              <Saisie className="rig-saisie-champ__saisie" aria-label="Nom ou abrégé du client" placeholder="Nom ou abrégé du client"
                      valeur={c.recherche} changer={champ('Recherche')}
                      onKeyDown={(e) => { if (e.key === 'Enter') geste('ChercherClient') }} />
              <button className="rig-bouton rig-tcw__bouton" onClick={() => geste('ChercherClient')}>Chercher</button>
            </div>
            {c.messageRecherche && <div className="rig-tcw__discret">{c.messageRecherche}</div>}
            {c.trouves.length > 0 && (
              <table className="rig-table rig-tcw__table">
                <thead><tr><th>Nom</th><th>Abrégé</th><th>Type</th><th>Adresse par défaut</th></tr></thead>
                <tbody>
                  {c.trouves.map((t) => (
                    <tr key={t.id} className={t.selectionne ? 'rig-tcw__ligne-active' : undefined} aria-selected={t.selectionne}
                        onClick={() => geste('SelectionnerClient', t.id)}
                        onDoubleClick={() => geste('RetenirClientSelectionne', t.id)}>
                      <td>{t.nom}</td><td>{t.abrege}</td><td>{t.type}</td><td>{t.adresse}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
            <div className="rig-tcw__dialogue-pied">
              <button className="rig-bouton" disabled={!choisi} onClick={() => geste('RetenirClientSelectionne')}>Retenir le client sélectionné</button>
            </div>
          </> },
          { titre: 'Nouveau client divers', champs: 7, liste: true, contenu: (
            <div className="rig-tcw__adresse rig-bloc__champs">
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Civilité</span>
                <select className="rig-saisie-champ__saisie" value={c.nouveau.civilite} onChange={(e) => champ('Civilite')(e.currentTarget.value)}>
                  {c.civilites.map((o) => <option key={o.valeur} value={o.valeur}>{o.libelle}</option>)}
                </select>
              </label>
              {([['Nom', 'Nom ou dénomination', c.nouveau.nom], ['Prenom', 'Prénom', c.nouveau.prenom], ['Voie', 'Voie', c.nouveau.voie],
                 ['Complement', 'Complément', c.nouveau.complement], ['CodePostal', 'Code postal', c.nouveau.codePostal], ['Ville', 'Ville', c.nouveau.ville]] as const)
                .map(([cle, libelle, valeur]) => (
                  <label key={cle} className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">{libelle}</span>
                    <Saisie className="rig-saisie-champ__saisie" valeur={valeur} changer={champ(cle)} />
                  </label>
                ))}
            </div>
          ) },
        ]} />
        <div className="rig-tcw__dialogue-pied">
          <button className="rig-bouton rig-bouton--fort" onClick={() => geste('CreerClient')}>Créer et retenir</button>
          <button className="rig-bouton" onClick={() => geste('FermerChoixClient')}>Fermer</button>
        </div>
      </div>
    </div>
  )
}

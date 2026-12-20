// Commandes web (PROC_COMMANDES_WEB) — l'accueil de la maquette validée par l'utilisateur le 03/12/2026 (plan « Commandes web :
// automate de traitement + écrans réussies / ratées / manuelles », lot 2) : sous les tuiles chiffrées qui choisissent le tableau,
// les ÉTIQUETTES de famille qui le filtrent et l'action « Lancer l'automate » ; dans « À traiter », les STATISTIQUES de l'automate
// (réussies, ratées, taux, raisons classées par nombre) ; puis LE TABLEAU, ses colonnes selon la tuile :
//   À traiter            Reçue le · Référence · Débiteur · Famille · Raison (de l'automate, « pas encore passée », ou le rejet)
//   Mise en attente      Reçue le · Référence · Débiteur · Famille · Motif
//   Validée              Traitée le · Référence · Débiteur · Famille · Validée par (l'automate ou l'agent)
//   Commandes manuelles  Saisie le · Référence · Client · État
// Une commande ouverte resserre le tableau en colonne (le détail s'ouvre à côté) : une seule colonne, le nom, sa raison et le jour
// de réception, comme la liste de la maquette 6 « Commande ouverte » (/draft du 18/12/2026, conv-2786). Les familles se rangent en
// bas de l'écran, en pastilles rondes ; l'interrupteur et « Lancer » de l'automate, dans le bandeau des tuiles (composant Automate). Les chiffres, les raisons et l'ordre viennent du pont (Pont/EcranCommandesWeb.cs) : ce composant affiche et
// remonte les gestes « ChoisirFamille », « LancerAutomate » et « Choisir » (« SuivreAutomate », la relecture de la passe en cours, part
// de l'ecran : EcranCommandesWeb.tsx). Briques et couleurs de la charte des listes
// (wwwroot/rig-listes.css : rig-lm-*, rig-table) — aucune couleur en dur.

import { Fragment, useEffect, useRef, type CSSProperties, type ReactNode } from 'react'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleIdentite, EnteteCase, ListeModerne, Pastille, PiedListe, PointEtat, VuesListe,
  actionsExportCopie, useSelectionListe, type Teinte,
} from '../../composants/ListeModerne'
import { IconeMenu, type NomIcone } from '../../accueil/IconeMenu'
import type { Geste } from '../../session'

export interface EtiquetteCw { famille: string; libelle: string; nombre: number; active: boolean }
export interface RaisonCw { texte: string; nombre: number; part: number }
export interface StatistiquesCw { reussies: number; ratees: number; taux: number; raisons: RaisonCw[]; nonPassees: number }
export interface LigneCw {
  id: number
  rang: number
  active: boolean
  nom: string
  precisions: string
  type: string
  direct: boolean
  /** Les marches faites de son escalier (« 2/3 ») ; null pour une commande traitee ou en saisie. */
  avancement: string | null
  prete: boolean
  date: string
  reference: string
  raison: string | null
  sorteRaison: string | null
  valideePar: string | null
  etat: string
}

/** La teinte de la famille (le rang de son groupe, comme la couleur du detail) : endettement, non-faillite, non-opposition. */
const TeinteRang: Record<number, Teinte> = { 1: 'bleu', 4: 'orange', 5: 'violet' }

/** La teinte d'une raison : laissee par l'automate, pas encore examinee, rejetee, motif d'attente, adressee a un autre greffe. */
const TeinteRaison: Record<string, Teinte> = { automate: 'orange', attente: 'gris', rejet: 'rouge', motif: 'ardoise', greffe: 'violet' }

/** Couleur du point des commandes manuelles et du trait des commandes sans motif. */
const TeinteEtat: Record<string, Teinte> = {
  'À traiter': 'bleu', 'Mise en attente': 'orange', 'Validée': 'vert', 'Rejetée': 'rouge', 'Saisie manuelle': 'gris',
}

function teinteEtat(l: LigneCw): Teinte {
  return TeinteEtat[l.etat] ?? 'gris'
}

/** Chaque colonne rend sa cellule entière, y compris les cellules d'identité du socle. */
interface Colonne { titre: string; cellule: (l: LigneCw) => ReactNode; texte: (l: LigneCw) => string; largeur?: string }

const Recue: Colonne = { titre: 'Reçue le', cellule: (l) => <td className="rig-table__mono">{l.date}</td>, texte: (l) => l.date, largeur: 'rig-tcw__col-date' }
const Reference: Colonne = { titre: 'Référence', cellule: (l) => <td className="rig-table__mono" title={l.reference}>{l.reference}</td>, texte: (l) => l.reference, largeur: 'rig-tcw__col-ref' }
const Debiteur: Colonne = {
  titre: 'Débiteur',
  largeur: 'rig-tcw__col-nom',
  texte: (l) => l.nom,
  cellule: (l) => (
    <CelluleIdentite nom={l.nom} titre={l.nom}
                     objet={l.direct ? <Pastille teinte="vert" titre="Un seul dossier correspond à la commande.">Rapprochement direct</Pastille> : undefined} />
  ),
}
const Famille: Colonne = {
  titre: 'Famille', largeur: 'rig-tcw__col-famille', texte: (l) => l.type,
  cellule: (l) => <td><Pastille teinte={TeinteRang[l.rang] ?? 'gris'} titre={l.type}>{l.type}</Pastille></td>,
}
function raison(l: LigneCw) {
  return l.raison === null ? null : (
    <PointEtat teinte={TeinteRaison[l.sorteRaison ?? ''] ?? 'gris'}><span title={l.raison}>{l.raison}</span></PointEtat>
  )
}
const Raison = (titre: string): Colonne => ({
  titre,
  cellule: (l) => <td>{raison(l) ?? '—'}</td>,
  texte: (l) => l.raison ?? '',
})

/** « 24/09/2026 » -> « 24/09 » : le jour et le mois, comme la liste de la maquette ; une autre forme passe telle quelle. */
const jourMois = (date: string) => /^\d\d\/\d\d\/\d{4}$/.test(date) ? date.slice(0, 5) : date

/** La colonne resserree (maquette 6) : le nom, la raison dessous, le jour a droite dans la teinte de la raison (le trait de la ligne la
 *  lit dans son point d'etat, rig-listes.css). Les precisions (reference, SIREN) et les marches faites restent dans l'infobulle. */
const Compacte: Colonne = {
  titre: 'Commande',
  texte: (l) => l.nom,
  cellule: (l) => (
    <td title={[l.nom, l.precisions, l.avancement === null ? '' : `marches faites ${l.avancement}`].filter((t) => t !== '').join(' · ')}>
      <div className="rig-tcw__cmd">
        <span className="rig-tcw__cmd-textes">
          <b className="rig-tcw__cmd-nom">{l.nom}</b>
          {raison(l)}
        </span>
        <em className="rig-tcw__cmd-date">{jourMois(l.date)}</em>
      </div>
    </td>
  ),
}

/** Les colonnes de chaque tableau (le nom de la tuile, TableauCommandes du pont). */
const Colonnes: Record<string, Colonne[]> = {
  ATraiter: [Recue, Reference, Debiteur, Famille, Raison('Raison')],
  EnAttente: [Recue, Reference, Debiteur, Famille, Raison('Motif')],
  Validee: [
    { ...Recue, titre: 'Traitée le' }, Reference, Debiteur, Famille,
    {
      titre: 'Validée par',
      cellule: (l) => <td>{l.valideePar === 'Automate' ? <Pastille teinte="vert">Automate</Pastille> : l.valideePar}</td>,
      texte: (l) => l.valideePar ?? '',
    },
  ],
  Manuelles: [
    { ...Recue, titre: 'Saisie le' }, Reference, { ...Debiteur, titre: 'Client' },
    { titre: 'État', cellule: (l) => <td><PointEtat teinte={teinteEtat(l)}>{l.etat}</PointEtat></td>, texte: (l) => l.etat },
  ],
}

/** L'icone de chaque famille (FamilleCommande du pont), tiree des icones du dock de l'accueil ; une famille nouvelle prend la feuille. */
const IconeFamille: Readonly<Record<string, NomIcone>> = {
  '': 'calques',
  EtatEndettement: 'pieces',
  EtatEndettementNonInscrit: 'personne-loupe',
  EtatEndettementRequisition: 'marteau',
  Faillite: 'bouclier-coche',
  NonOpposition: 'feuille-signee',
}

/** Le verbe du menu dont chaque famille prend la teinte (rig-accueil.css, .rig-tcw__famille--<verbe>), comme chaque pastille du dock de
 *  l'accueil prend celle de son domaine : le verbe de son groupe (.rig-tcw__rang-N, TraitementCommandes.RangGroupe : or pour
 *  l'endettement, bleu pour la non-faillite, brique pour la non-opposition), une nuance voisine par famille d'endettement. Une famille
 *  nouvelle garde le violet de la vue. */
const TeinteFamille: Readonly<Record<string, 'ouvrir' | 'modifier' | 'facturer' | 'trouver' | 'surveiller'>> = {
  EtatEndettement: 'ouvrir',
  EtatEndettementNonInscrit: 'modifier',
  EtatEndettementRequisition: 'facturer',
  Faillite: 'trouver',
  NonOpposition: 'surveiller',
}

/** La classe de teinte de l'icone : « Toutes » (la famille vide) n'est aucune famille, sa pastille porte leurs cinq teintes en couronne
 *  (.rig-tcw__toutes) ; sans ce cas, la teinte de la vue (celle de son accent) se confondait avec l'or de l'endettement dans les themes
 *  a accent dore. */
function classeTeinte(famille: string): string {
  if (famille === '') return ' rig-tcw__toutes'
  const verbe = TeinteFamille[famille]
  return verbe ? ` rig-tcw__famille--${verbe}` : ''
}

/** Les etiquettes de famille, en bas de l'ecran (maquette 6), comme le dock de l'accueil (demande du 18/12/2026) : par famille, son
 *  icone dans une pastille ronde a sa teinte, son nombre en badge, son nom dessous ; un clic filtre le tableau (« Toutes » : la famille
 *  vide). */
export function Etiquettes({ etiquettes, geste }: { etiquettes: EtiquetteCw[]; geste: Geste }) {
  const active = etiquettes.find((e) => e.active)?.famille ?? ''
  return (
    <div className="rig-tcw__etiquettes rig-panneau">
      <VuesListe etiquette="Familles" active={active} choisir={(famille) => geste('ChoisirFamille', famille)}
                 vues={etiquettes.map((e) => ({
                   cle: e.famille, libelle: e.libelle, compte: e.nombre,
                   icone: <IconeMenu dessin={IconeFamille[e.famille] ?? 'feuille'} classe={'rig-tcw__famille-icone' + classeTeinte(e.famille)} />,
                 }))} />
    </div>
  )
}

/** L'automate, au bout du bandeau des tuiles : l'interrupteur « Automate » puis « Lancer » (maquette 6). <c>enCours</c> : la passe
 *  lancee tourne sur le serveur, le bouton le dit et n'en relance pas une ; <c>allume</c> : le reglage du greffe qui allume
 *  l'automate, que l'interrupteur ecrit (geste « BasculerAutomate », la valeur voulue) -- null sans base : pas d'interrupteur. Leur nom
 *  accessible garde l'etat et l'objet (« Automate : allumé », « Lancer l'automate ») que le libelle court ne dit pas. */
export function Automate({ enCours, allume = null, geste }: { enCours: boolean; allume?: boolean | null; geste: Geste }) {
  return (
    <div className="rig-tcw__automate">
      {allume !== null && (
        <button type="button" role="switch" aria-checked={allume} aria-label={`Automate : ${allume ? 'allumé' : 'éteint'}`}
                className={'rig-bascule rig-tcw__interrupteur' + (allume ? ' rig-bascule--actif' : '')}
                title={allume ? "Allumé : l'automate valide seul les commandes qui passent. Cliquez pour l'éteindre."
                  : "Éteint : l'automate ne traite aucune commande. Cliquez pour l'allumer."}
                onClick={() => geste('BasculerAutomate', !allume)}>
          <span className="rig-bascule__temoin"></span>
          <span>Automate</span>
        </button>
      )}
      <button type="button" className="rig-tcw__lancer" disabled={enCours} aria-busy={enCours}
              aria-label={enCours ? 'Passe en cours…' : "Lancer l'automate"}
              title={enCours ? "La passe de l'automate tourne sur le serveur : les tuiles et les statistiques seront relues à sa fin."
                : "Une passe de l'automate tout de suite : il valide seul les commandes à traiter qui passent, et note pourquoi il laisse les autres."}
              onClick={() => geste('LancerAutomate')}>
        <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M13 3L5 14h6l-1 7 8-11h-6z" /></svg>
        {enCours ? 'Passe en cours…' : 'Lancer'}
      </button>
    </div>
  )
}

/** Les statistiques de l'automate, en tete du tableau « À traiter » : trois cartes chiffrees, puis les raisons classees par nombre. */
export function Statistiques({ s }: { s: StatistiquesCw }) {
  const passees = s.reussies + s.ratees
  return (
    <section className="rig-tcw__statistiques" aria-label="Statistiques de l'automate">
      <CartesChiffrees cartes={[
        { cle: 'reussies', titre: 'Réussies', valeur: s.reussies, complement: 'validées par l\'automate',
          teinte: 'vert' },
        // Le verdict de son dernier passage, pas l'etat du jour : une ratee qu'un agent a validee depuis reste comptee ici.
        { cle: 'ratees', titre: 'Ratées', valeur: s.ratees, complement: 'non validées par l\'automate',
          teinte: 'rouge' },
        { cle: 'taux', titre: 'Taux de réussite', valeur: `${s.taux} %`, complement: `sur ${passees} passage(s)` },
        { cle: 'attente', titre: 'Pas encore passées', valeur: s.nonPassees, complement: 'par l\'automate' },
      ]} />
      {s.raisons.length > 0 && (
        <div className="rig-tcw__raisons">
          <div className="rig-lm-carte__titre">Pourquoi elles ratent</div>
          {s.raisons.map((r) => (
            <div key={r.texte} className="rig-lm-montant rig-tcw__raison">
              <span className="rig-lm-montant__barre"><b style={{ width: `${r.part}%` } as CSSProperties}></b></span>
              <b className="rig-lm-montant__texte">{r.nombre}</b>
              <span className="rig-tcw__raison-texte" title={r.texte}>{r.texte}</span>
            </div>
          ))}
        </div>
      )}
    </section>
  )
}

/** Le tableau de la tuile active ; <c>compact</c> (une commande ouverte a cote) : une seule colonne, nom, raison et jour, sans titre
 *  de colonne visible (il reste aux lecteurs d'ecran).
 *  Hors compact, une case ronde par ligne et « Tout cocher » : la barre noire copie ou exporte les commandes cochees (les colonnes
 *  du tableau, sans geste du pont) ; cocher n'ouvre pas la commande (le clic de la case ne remonte pas a la ligne). */
export function Tableau({ tableau, lignes, compact, geste }: { tableau: string; lignes: LigneCw[]; compact: boolean; geste: Geste }) {
  const colonnes = compact ? [Compacte] : Colonnes[tableau] ?? Colonnes.ATraiter!
  // La commande ouverte reste visible dans la liste : « Suivant », ou l'enchainement apres une decision, avance sans clic sur sa ligne.
  const ouverte = lignes.find((l) => l.active)?.id
  const ligneOuverte = useRef<HTMLTableRowElement>(null)
  useEffect(() => { ligneOuverte.current?.scrollIntoView?.({ block: 'nearest' }) }, [ouverte])
  const selection = useSelectionListe(compact ? [] : lignes.map((l) => String(l.id)))
  const cochees = lignes.filter((l) => selection.estCochee(String(l.id)))
  const colonnesExport = Colonnes[tableau] ?? Colonnes.ATraiter!
  return (
    <ListeModerne>
      <div className="rig-table-cadre rig-tcw__tableau">
        <table className={`rig-table rig-lm-table${compact ? ' rig-lm-table--sans-titres' : ''}`} aria-label="Commandes">
          {/* La case a sa largeur, comme dans les autres listes (34 px) : la table est en disposition fixe (rig-listes.css), une colonne
              sans largeur se partage la place libre avec « Raison ». fix-ok: mesure sur le bureau cache (lot 7 du plan-d19f5870,
              18/12/2026) -- la case occupait ~300 px avant « Reçue le ». */}
          {!compact && <colgroup><col style={{ width: 34 }} />{colonnes.map((c) => <col key={c.titre} />)}</colgroup>}
          <thead>
            <tr>
              {!compact && <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={lignes.length === 0} />}
              {colonnes.map((c) => <th key={c.titre} className={c.largeur}>{c.titre}</th>)}
            </tr>
          </thead>
          <tbody>
            {lignes.map((l) => {
              const cle = String(l.id)
              const cochee = selection.estCochee(cle)
              const classe = [l.active && 'rig-ligne--valide', cochee && 'rig-lm-cochee'].filter(Boolean).join(' ')
              // Sans motif ni colonne État, aucun PointEtat ne donne sa couleur au trait de rig-listes.css.
              const sansPoint = l.raison === null && (compact || tableau !== 'Manuelles')
              return (
                <tr key={l.id} className={classe || undefined} aria-current={l.active ? 'true' : undefined}
                    style={sansPoint ? { '--rig-lm-trait': `var(--rig-liste-${teinteEtat(l)})` } as CSSProperties : undefined}
                    ref={l.active ? ligneOuverte : undefined}
                    onClick={() => geste('Choisir', l.id)}>
                  {!compact && (
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)}
                                 libelle={`Cocher la commande ${l.reference}`} />
                  )}
                  {colonnes.map((c) => <Fragment key={c.titre}>{c.cellule(l)}</Fragment>)}
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      <PiedListe><span><b>{lignes.length}</b>{lignes.length === 1 ? ' commande affichée' : ' commandes affichées'}</span></PiedListe>
      {!compact && (
        <BarreSelection nombre={cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({ fichier: 'commandes-web-selection.csv', entetes: colonnesExport.map((c) => c.titre),
                                                      lignes: () => cochees.map((l) => colonnesExport.map((c) => c.texte(l))) })} />
      )}
    </ListeModerne>
  )
}

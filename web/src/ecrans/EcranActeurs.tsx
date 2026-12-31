// Ecran de la procedure PROC_ACTEUR_JUD.
//
// Sources RIG v2 (D:/RigApplication/Source/RIG/DLL/Processus/PROC_ACTEUR_JUD) :
//   - Recherche/OPE_RECHERCHE_ACTEUR : textRecherche, comboBoxChambre,
//     comboBoxStatut, _ultActiveOnly, dataListviewActeurs
//   - Edition/ : v2 n a PAS une fiche unique mais SIX formulaires, un par
//     type d acteur, chacun avec ses champs propres :
//       OPE_EDITION_GJUGE     juge      -> chambre, section, signature
//                                          dematerialisee et ONZE roles
//                                          (juge-commissaire et suppleant,
//                                          expertise, injonction, ordonnance,
//                                          prevention, rapporteur, RCS civil,
//                                          RCS commercial, president d audience,
//                                          de juridiction, de refere)
//       OPE_EDITION_GMANDPC   mandataire-> SIREN, coffre-fort, et cinq roles
//                                          (administrateur judiciaire,
//                                          commissaire a l execution du plan,
//                                          commissaire priseur, mandataire
//                                          conciliation, RDC liquidation MDJ)
//       OPE_EDITION_GGREFFIER greffier  -> statut et compte utilisateur lie
//       OPE_EDITION_GPARQU    parquet   -> identite seule
//       OPE_EDITION_GINTERV   intervenant -> coffre-fort et date de demarrage
//       OPE_EDITION_EXPERT    expert    -> qualification professionnelle
// La maquette rend ce choix visible : le type commande les champs affiches.
//
// LISTE MODERNE (17/12/2026, /draft de conv-2696, « La barre » partout) : le nom ou l'abrege se cherche dans la barre, les types
// d'acteur en sont les puces, la liste tient sur un etage, et la fiche d'un acteur s'ouvre a droite. La chambre, le statut et les
// inactifs restent dans le panneau « Criteres », et se posent aussi en les ecrivant dans la barre.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 14, 27/11/2026) : les acteurs viennent du pont
// (Pont/EcranActeursBase.cs) -- les six types de RIG v2 lus dans la base du greffe (Serveur/Socle/EcransMain/LectureActeurs.cs),
// filtres ici comme dans OPE_RECHERCHE_ACTEUR (nom ou abrege, chambre, statut, actifs). Sans serveur, les acteurs d'exemple ci-dessous,
// marques (en lecture) ; en panne, le motif et aucun acteur.
//
// « ENREGISTRER LES COORDONNEES » (plan « RIG v3 complet, mesure par le banc du parcours complet », lot 9, 28/11/2026) : en base, le
// telephone, le fax et le courriel de la fiche se saisissent (les autres champs restent en lecture) ; le serveur les ecrit avec les
// controles de RIG v2 de la fiche du type (Serveur/Socle/EcransMain/EcritureActeurs.cs) ; fait, l'ecran relit la base ; refuse, le motif.
// LES COORDONNEES COMMENCEES REVIENNENT APRES FERMETURE (22/12/2026, plan-faba250a, lot 5) : par acteur, les champs CHANGES seulement,
// poses sur sa fiche relue. Un acteur disparu se dit ; un champ qu'un collegue a corrige aussi se choisit avant d'enregistrer (lot 11).
//
// LES JUGES ONT LEUR FICHE ENTIERE (lot 25 du plan-9ec7f16d, 24/12/2026 ; FicheJuge.tsx) : tous les champs de RIG v2, la creation et la suppression.
// check: branchement neuf (lot 14), pas un correctif -- plusieurs remplacements cibles, prouves par EcranActeurs.test.tsx (vitest).

import { useEffect, useState } from 'react'
import { useRepere } from '../brouillons'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, FicheLaterale, ListeModerne, Pastille, PiedListe, PointEtat,
  actionsExportCopie, useSelectionListe, type Facette, type Teinte,
} from '../composants/ListeModerne'
import { appeler } from '../pont'
import { AvisCroises, ChampTenu, enErreurs } from './formes/entreTemps'
import { choixDe, useFicheModifiee } from './ficheModifiee'
import { Annonce, RepliLireEcran, TuileLue, ZoneLire, ZoneSaisir, useErreurs, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { FicheJuge } from './FicheJuge'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { contientSansCasse, dateCourte, distinctsTries, estBlanc } from '../criteres'
import { Intitule } from '../composants/Vignette'
import { MosaiqueDe } from './guichet/MosaiqueDe'

interface Acteur {
  abrege: string
  civilite: string
  nom: string
  prenom: string
  complementNom: string
  adresse: string
  tel: string
  fax: string
  mail: string
  qualif: string
  statut: string
  chambre: string
  section: string
  /** aaaa-mm-jj */
  debut: string
  /** aaaa-mm-jj, ou null */
  fin: string | null
  bureau: string
  nomCoffre: string
  actif: boolean
  type: string
  siren: string
  utilisateur: string
  /** Lu en base : « type-numero » (deux tables peuvent porter le meme abrege) ; absent en demonstration. */
  cle?: string
}

/** Ce que rend le pont (Pont/EcranActeursBase.cs, VueActeurs). */
export interface VueActeurs {
  mode: ModeLecture
  message: string | null
  /** Les acteurs de la base (mode « serveur ») ; vide sinon. */
  acteurs: Acteur[]
  total: number
}

/** Ce que RIG v2 laisse modifier d'un acteur ici. */
type Coordonnees = Pick<Acteur, 'tel' | 'fax' | 'mail'>
const LIBELLES: Record<keyof Coordonnees, string> = { tel: 'Telephone', fax: 'Fax', mail: 'E-mail' }

const cleDe = (a: Acteur) => a.cle ?? a.abrege
const qui = (a: Acteur) => [a.civilite, a.nom, a.prenom].filter((m) => m !== '').join(' ')

/** La teinte d'un type d'acteur (les six de RIG v2). */
const TeinteType: Record<string, Teinte> = {
  Juge: 'bleu', Mandataire: 'violet', Greffier: 'vert', Parquetier: 'rouge', Intervenant: 'ardoise', Expert: 'orange',
}

// Roles declares dans OPE_EDITION_GJUGE.Designer.cs (RIG v2).
const RolesJuge = [
  'Juge-commissaire', 'Juge-commissaire suppleant', 'Juge expertise',
  'Juge injonction', 'Juge ordonnance', 'Juge prevention', 'Juge rapporteur',
  'Juge RCS civil', 'Juge RCS commercial', 'President d\'audience',
  'President de juridiction', 'President de refere',
]

// Roles declares dans OPE_EDITION_GMANDPC.Designer.cs (RIG v2).
const RolesMandataire = [
  'Administrateur judiciaire', 'Commissaire a l\'execution du plan',
  'Commissaire priseur', 'Mandataire conciliation', 'RDC liquidation MDJ',
]

const Roles: Record<string, string[]> = { Juge: RolesJuge, Mandataire: RolesMandataire }

const Exemples: Acteur[] = [
  { abrege: 'LEROY', civilite: 'Maitre', nom: 'LEROY', prenom: 'Antoine', complementNom: 'Selarl LEROY & associes', adresse: '12 rue du Palais, 51100 Reims', tel: '03 26 40 11 22', fax: '03 26 40 11 23', mail: 'a.leroy@exemple.fr', qualif: 'Mandataire judiciaire', statut: 'En fonction', chambre: '1re', section: 'A', debut: '2018-01-08', fin: null, bureau: 'B-104', nomCoffre: 'COFFRE_LEROY', actif: true, type: 'Mandataire', siren: '402 118 553', utilisateur: '' },
  { abrege: 'BLANC', civilite: 'Maitre', nom: 'BLANC', prenom: 'Sophie', complementNom: '', adresse: '3 place Drouet, 51100 Reims', tel: '03 26 40 55 01', fax: '', mail: 's.blanc@exemple.fr', qualif: 'Administrateur judiciaire', statut: 'En fonction', chambre: '2e', section: 'B', debut: '2020-09-01', fin: null, bureau: 'B-210', nomCoffre: 'COFFRE_BLANC', actif: true, type: 'Mandataire', siren: '517 904 220', utilisateur: '' },
  { abrege: 'PETIT', civilite: 'M.', nom: 'PETIT', prenom: 'Jean', complementNom: '', adresse: '8 av. de Laon, 51100 Reims', tel: '03 26 88 90 12', fax: '', mail: 'j.petit@exemple.fr', qualif: 'Juge consulaire', statut: 'En fonction', chambre: '3e', section: 'A', debut: '2022-04-15', fin: null, bureau: 'A-011', nomCoffre: '', actif: true, type: 'Juge', siren: '', utilisateur: '' },
  { abrege: 'DUVAL', civilite: 'Mme', nom: 'DUVAL', prenom: 'Helene', complementNom: '', adresse: '1 rue du Greffe, 51100 Reims', tel: '03 26 12 00 40', fax: '', mail: 'h.duval@exemple.fr', qualif: 'Greffier', statut: 'En fonction', chambre: '1re', section: 'A', debut: '2019-03-04', fin: null, bureau: 'A-002', nomCoffre: '', actif: true, type: 'Greffier', siren: '', utilisateur: 'hduval' },
  { abrege: 'MOREAU', civilite: 'Mme', nom: 'MOREAU', prenom: 'Claire', complementNom: '', adresse: '22 rue Chanzy, 51100 Reims', tel: '03 26 77 43 09', fax: '', mail: 'c.moreau@exemple.fr', qualif: 'Expert-comptable', statut: 'Retiree', chambre: '', section: '', debut: '2012-02-01', fin: '2024-12-31', bureau: '', nomCoffre: '', actif: false, type: 'Expert', siren: '', utilisateur: '' },
]

/** « Replier » (Alt+L) vaut pour toutes les zones « À lire » de l'ecran (RepliLireEcran, formes/commun.tsx). */
export function EcranActeurs() {
  return <RepliLireEcran><Acteurs /></RepliLireEcran>
}

function Acteurs() {
  const [recherche, setRecherche] = useRepere('recherche', '')
  const [critChambre, setCritChambre] = useRepere('chambre', '')
  const [critStatut, setCritStatut] = useRepere('statut', '')
  const [actifsSeuls, setActifsSeuls] = useRepere('actifs seuls', true)
  const [critType, setCritType] = useRepere('type', '')
  const [cleChoisie, setCleChoisie] = useRepere<string | null>('acteur', null)

  // La vue du pont : null tant qu'il n'a pas repondu (aucun acteur).
  const [vue, setVue] = useState<VueActeurs | null>(null)
  useEffect(() => {
    let perime = false
    void appeler<VueActeurs>('EcranActeurs.Acteurs').then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [])
  const Acteurs: Acteur[] = vue === null ? [] : vue.mode === 'serveur' ? vue.acteurs : vue.mode === 'demo' ? Exemples : []
  const choisi = cleChoisie === null ? null : Acteurs.find((x) => cleDe(x) === cleChoisie) ?? null
  // En base seulement : les coordonnees lues de l'acteur choisi, et par-dessus celles que l'agent a changees. Son brouillon l'attend quand on
  // passe a un autre.
  const enBase = vue?.mode === 'serveur'
  const tenue = useFicheModifiee<Coordonnees>(`acteur ${cleChoisie ?? ''}`, enBase && choisi ? { tel: choisi.tel, fax: choisi.fax, mail: choisi.mail } : null)
  const { fiche: coordonnees, commencee: enSaisie, changer, oublier } = tenue
  const Statuts = distinctsTries(Acteurs.map((a) => a.statut).filter((s) => s !== ''))
  const Chambres = distinctsTries(Acteurs.map((a) => a.chambre).filter((c) => c !== ''))
  let trouves = Acteurs
  if (!estBlanc(recherche)) {
    const t = recherche.trim()
    trouves = trouves.filter((a) => contientSansCasse(a.nom, t) || contientSansCasse(a.abrege, t))
  }
  if (critChambre !== '') trouves = trouves.filter((a) => a.chambre === critChambre)
  if (critStatut !== '') trouves = trouves.filter((a) => a.statut === critStatut)
  if (actifsSeuls) trouves = trouves.filter((a) => a.actif)
  const sansType = trouves
  if (critType !== '') trouves = trouves.filter((a) => a.type === critType)
  // Un type sans acteur dans la recherche n'a pas de puce, mais s'ecrit encore : « juge » ne doit pas s'effacer en le tapant.
  const types: Facette[] = distinctsTries(Acteurs.map((a) => a.type)).map((t) => {
    const compte = sansType.filter((a) => a.type === t).length
    return { cle: t, libelle: t, compte, colonne: compte > 0 || critType === t ? 'Type' : undefined, teinte: TeinteType[t] ?? 'gris', actif: critType === t, discrete: compte === 0 && critType !== t,
             basculer: () => setCritType(critType === t ? '' : t) }
  })

  // La fiche d'un acteur sorti de la liste se ferme, sauf pendant qu'on y saisit.
  // Les cases de selection : sur la liste AFFICHEE (la recherche et les facettes resserrent la selection).
  const selection = useSelectionListe(trouves.map(cleDe))
  const cochees = trouves.filter((x) => selection.estCochee(cleDe(x)))

  const rang = trouves.findIndex((x) => cleDe(x) === cleChoisie)
  const a = trouves[rang] ?? (enSaisie ? choisi : null)
  const rouges = useErreurs()
  useEffect(() => { rouges.racine.current?.querySelector('tr[aria-current]')?.scrollIntoView?.({ block: 'nearest' }) }, [cleChoisie])
  const montrer = (x: Acteur | undefined) => { if (x) { setCleChoisie(cleDe(x)); setAnnonce(null); setNeuf(false) } }
  const parcourir = (sens: 1 | -1) => montrer(trouves[a ? Math.min(trouves.length - 1, Math.max(0, rang + sens)) : 0])

  const disparu = enBase && enSaisie && choisi === null
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  // « Nouveau juge » : sa fiche vierge a la place de celle de l'acteur choisi.
  const [neuf, setNeuf] = useRepere('nouveau juge', false)
  async function jugeEcrit(id: number | null, message: string) {
    setVue(await appeler<VueActeurs>('EcranActeurs.Acteurs'))
    if (id === null) setCleChoisie(null)
    else if (neuf) { setNeuf(false); setCleChoisie(`Juge-${id}`) }
    setAnnonce(id === null || neuf ? message : null)
  }
  const choix = choixDe(tenue, { libelles: LIBELLES, choisi: () => setAnnonce(null) })
  const enRouge = enErreurs(choix)

  /** Le geste : ecrit par le serveur (controles de RIG v2) ; fait, l'ecran relit la base. */
  async function enregistrer() {
    if (!a || !coordonnees) return
    if (rouges.retenir(choix, setAnnonce)) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranActeurs.EnregistrerCoordonnees', cleDe(a), coordonnees.tel, coordonnees.fax, coordonnees.mail)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) {
        setVue(await appeler<VueActeurs>('EcranActeurs.Acteurs'))
        oublier()
      }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  // Une coordonnee, seule chose que RIG v2 laisse modifier ici (« À saisir / À lire » : formes/commun.tsx).
  const champ = (cle: keyof Coordonnees, taille?: number) => (
    <ChampTenu libelle={LIBELLES[cle]} erreur={enRouge[cle]}>{(controle) => (
      <input {...controle} value={coordonnees?.[cle] ?? ''} maxLength={taille} onChange={(ev) => changer((c) => ({ ...c, [cle]: ev.target.value }))} />
    )}</ChampTenu>
  )

  return (
    <div className="rig-proc__corps" data-saisie-tenue="" ref={rouges.racine}>

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Recherche d'un acteur</Intitule>
        <div className="rig-criteres__paire">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Chambre</span>
            <select className="rig-saisie-champ__saisie" value={critChambre} onChange={(e) => setCritChambre(e.target.value)}>
              <option value="">Toutes</option>
              {Chambres.map((ch) => <option key={ch}>{ch}</option>)}
            </select>
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Statut</span>
            <select className="rig-saisie-champ__saisie" value={critStatut} onChange={(e) => setCritStatut(e.target.value)}>
              <option value="">Tous</option>
              {Statuts.map((st) => <option key={st} value={st}>{st}</option>)}
            </select>
          </label>
        </div>

        <button className={`rig-bascule${actifsSeuls ? ' rig-bascule--actif' : ''}`}
                onClick={() => setActifsSeuls(!actifsSeuls)}>
          <span className="rig-bascule__temoin"></span>
          <span>Acteurs actifs uniquement</span>
        </button>
      </aside>

      <ListeModerne etiquette="Acteurs judiciaires">
        <EnteteListe titre="Acteurs judiciaires" synthese={<><b>{trouves.length}</b>{trouves.length > 1 ? ' acteurs' : ' acteur'}</>}
                     filtre={{ valeur: recherche, changer: setRecherche, indication: 'Rechercher un nom, un abrégé…', parcourir,
                               valider: () => { if (!a) montrer(trouves[0]) } }}
                     facettes={types}
                     mode={enBase ? <button type="button" className="rig-lm-outil" onClick={() => { setCleChoisie(null); setAnnonce(null); setNeuf(true) }}>Nouveau juge</button> : undefined} />
        {annonce && (neuf || !a || a.type === 'Juge') && <Annonce texte={annonce} />}
        <ProvenanceEcran mode={vue?.mode} message={vue?.message} quoi="Acteurs" />
        {disparu && <p className="rig-eg-note" role="note">L’acteur que vous corrigiez n’est plus dans la liste. Votre saisie n’est reportée sur aucun autre : « Repartir à vide » l’efface.</p>}
        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table" aria-label="Acteurs">
            <colgroup><col style={{ width: 34 }} /><col style={{ width: '46%' }} /><col style={{ width: '18%' }} /><col style={{ width: '18%' }} /><col style={{ width: '18%' }} /></colgroup>
            <thead><tr><EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={trouves.length === 0} /><th>Acteur</th><th>Type</th><th>Chambre</th><th>Statut</th></tr></thead>
            <tbody>
              {trouves.map((x) => (
                <tr key={cleDe(x)} tabIndex={0} aria-current={x === a ? 'true' : undefined} className={x === a ? 'rig-table__ligne--choisie' : undefined}
                    onClick={() => (x === a ? setCleChoisie(null) : montrer(x))}
                    onKeyDown={(e) => { if (e.target === e.currentTarget && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); montrer(x) } }}>
                  <CelluleCase cochee={selection.estCochee(cleDe(x))} basculer={(plage) => selection.basculer(cleDe(x), plage)}
                               libelle={`Cocher l'acteur ${qui(x)} (${x.abrege})`} />
                  <CelluleIdentite nom={qui(x)} objet={[x.abrege, x.qualif].filter((t) => t !== '').join(' · ')} titre={`${qui(x)} (${x.abrege})`} />
                  <td><Pastille teinte={TeinteType[x.type] ?? 'gris'}>{x.type}</Pastille></td>
                  <td>{[x.chambre, x.section].filter((t) => t !== '').join(' · ') || '—'}</td>
                  <td><PointEtat teinte={x.actif ? 'vert' : 'gris'}>{x.statut || (x.actif ? 'Actif' : 'Inactif')}</PointEtat></td>
                </tr>
              ))}
              {vue !== null && trouves.length === 0 && (
                <tr><td colSpan={5} className="rig-table__vide">{Acteurs.length === 0 ? 'Aucun acteur.' : 'Aucun acteur ne correspond à cette recherche.'}</td></tr>
              )}
            </tbody>
          </table>
        </div>
        {enBase && neuf && <FicheJuge id={0} nom="Nouveau juge" precisions="à créer" fermer={() => setNeuf(false)} ecrit={jugeEcrit} />}
        {a && !neuf && enBase && a.type === 'Juge' && (
          <FicheJuge key={cleDe(a)} id={Number(cleDe(a).slice('Juge-'.length))} nom={qui(a)} precisions={[a.abrege, a.actif ? 'actif' : 'inactif'].filter((t) => t !== '').join(' · ')}
                     fermer={() => setCleChoisie(null)} ecrit={jugeEcrit} />
        )}
        {a && !neuf && !(enBase && a.type === 'Juge') && (
          <FicheLaterale nom={qui(a)} precisions={[a.abrege, a.qualif].filter((t) => t !== '').join(' · ')} fermer={() => setCleChoisie(null)}
                         actions={enBase ? [{ libelle: 'Enregistrer les coordonnees', fort: true, desactive: envoi, agir: () => void enregistrer() },
                           ...(enSaisie ? [{ libelle: 'Abandonner la saisie', desactive: envoi, agir: () => { oublier(); setAnnonce(null) } }] : [])] : []}>
            <p className="rig-lm-fiche__etat">
              <PointEtat teinte={a.actif ? 'vert' : 'gris'}>{a.actif ? 'Actif' : 'Inactif'}</PointEtat>
              <Pastille teinte={TeinteType[a.type] ?? 'gris'}>{a.type}</Pastille>
            </p>
            <AvisCroises choix={choix} />
            <Annonce texte={annonce} />
            <MosaiqueDe groupes={[
              enBase && { titre: 'Coordonnees', champs: 3, teinte: 'bleu', contenu: (
                <ZoneSaisir titre="Coordonnees" nombre={3}>
                  {champ('tel', 15)}
                  {champ('fax', 15)}
                  {champ('mail')}
                </ZoneSaisir>
              ) },
              { titre: 'Identite', champs: enBase ? 6 : 9, contenu: (
                <ZoneLire titre="Identite">
                  <TuileLue libelle="Civilite" valeur={a.civilite} />
                  <TuileLue libelle="Abrege" valeur={a.abrege} />
                  <TuileLue libelle="Nom" valeur={a.nom} />
                  <TuileLue libelle="Prenom" valeur={a.prenom} />
                  <TuileLue libelle="Complement de nom" valeur={a.complementNom} />
                  <TuileLue libelle="Adresse" valeur={a.adresse} />
                  {!enBase && (
                    <>
                      <TuileLue libelle="Telephone" valeur={a.tel} />
                      <TuileLue libelle="Fax" valeur={a.fax} />
                      <TuileLue libelle="E-mail" valeur={a.mail} />
                    </>
                  )}
                </ZoneLire>
              ) },
              { titre: 'Fonction', sujet: 'Acteur', champs: 10, teinte: 'vert', contenu: (
                <ZoneLire titre="Fonction">
                  <TuileLue libelle="Qualite / profession" valeur={a.qualif} />
                  <TuileLue libelle="Statut" valeur={a.statut} />
                  <TuileLue libelle="Chambre" valeur={a.chambre} />
                  <TuileLue libelle="Section" valeur={a.section} />
                  <TuileLue libelle="Debut de fonction" valeur={dateCourte(a.debut)} />
                  <TuileLue libelle="Fin de fonction" valeur={a.fin === null ? '' : dateCourte(a.fin)} />
                  <TuileLue libelle="Bureau" valeur={a.bureau} />
                  <TuileLue libelle="Nom du coffre" valeur={a.nomCoffre} />
                  <TuileLue libelle="Type d'acteur" valeur={a.type} />
                  {/* v2 : OPE_EDITION_GMANDPC, SIREN ; OPE_EDITION_GGREFFIER, compte utilisateur lie. */}
                  {a.type === 'Mandataire' && <TuileLue libelle="SIREN" valeur={a.siren} />}
                  {a.type === 'Greffier' && <TuileLue libelle="Compte utilisateur lie" valeur={a.utilisateur} />}
                </ZoneLire>
              ) },
              // v2 : OPE_EDITION_GJUGE, onze roles propres au juge ; OPE_EDITION_GMANDPC, cinq.
              Roles[a.type] !== undefined && { titre: a.type === 'Juge' ? 'Roles du juge' : 'Roles du mandataire', champs: 2, teinte: 'orange', contenu: (
                <div className="rig-registre-roles">{Roles[a.type]!.map((role) => <span key={role} className="rig-chip">{role}</span>)}</div>
              ) },
            ]} />
          </FicheLaterale>
        )}
        <PiedListe aide="Choisissez un acteur pour voir sa fiche." />
        <BarreSelection nombre={cochees.length} vider={selection.vider} actions={actionsExportCopie({
          fichier: 'acteurs-selection.csv',
          entetes: ['Abrege', 'Nom', 'Prenom', 'Type', 'Qualite', 'Chambre', 'Section', 'Statut', 'Telephone', 'E-mail'],
          lignes: () => cochees.map((x) => [x.abrege, x.nom, x.prenom, x.type, x.qualif, x.chambre, x.section,
                                            x.statut || (x.actif ? 'Actif' : 'Inactif'), x.tel, x.mail]),
        })} />
      </ListeModerne>
    </div>
  )
}

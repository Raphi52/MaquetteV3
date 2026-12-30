// Ecran de la procedure PROC_AUDIENCE (RIG v2 : « Creer une Audience »,
// etape ETP_CREATION_AUDIENCE). Les champs sont ceux d'OPE_CREATION_AUDIENCE :
// ULTDateAudience, UltHeureAudience, ULTCBTypeAudience, ULTCBChambre,
// ULTCBSection, ULTCheckBPublique, ULTCheckBChoixWeb, plus le bloc
// OPE_TYPE_CLASSEMENT_ADMIS et le temoin ult_LabelMailActive.
//
// Porte depuis Components/Ecrans/EcranAudiences.razor (lot 5) : meme balisage,
// memes classes CSS. La date proposee (JeuDemo.Aujourdhui + 7 jours) vient de
// Pont/EcranAudiences.cs ; le reste etait declare dans l'ecran et l'a suivi.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 2) : la liste des audiences
// programmees prend les briques de composants/ListeModerne.tsx. Tete (synthese, « Aller a une audience… »
// Ctrl K qui filtre la liste affichee), une ligne par audience (Date, Heure, Type en pastille, Chambre,
// Publique en point d'etat, Affaires) ; Section et « Publiee sur le web » sont dans la ligne depliee. Ni vues
// ni cartes : l'ecran n'a aucun critere sur cette liste. Ni menu ni action de ligne : la liste n'en avait pas.
// La creation d'une audience ne change pas.
//
// LA BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 7, 26/11/2026, marche du lot 17) : les listes de la creation (types
// d'audience, chambres, sections, types de classement) et les audiences a venir viennent du pont (Pont/EcranAudiencesBase.cs →
// Serveur/Socle/EcransMain/LectureAudiences.cs). Sans serveur, la demonstration du pont, marquee « exemple » (ProvenanceEcran) ;
// en panne, le motif et aucune ligne.
//
// « CREER L'AUDIENCE » (plan « RIG v3 complet, mesure par le banc du parcours complet », lot 9, 28/11/2026) : la saisie part au pont
// (EcranAudiences.Creer) et le serveur l'ecrit avec les controles de RIG v2 (Serveur/Socle/EcransMain/EcritureAudiences.cs) ; les
// listes envoient leur CODE (options du pont : deux sections de RIG_DEV portent le meme libelle), la section se choisit dans celles de
// la chambre (leur code contient celui de la chambre, OPE_CREATION_AUDIENCE.cs:84-98). Fait : la liste relit la base et montre
// l'audience creee ; refuse : le motif de RIG v2, rien d'ajoute. La case de RIG v2 est « Non disponible dans les choix d'Audience WEB »
// (decochee par defaut, AUDIENCE_CABINET.cs:271) : l'ecran la reprend telle quelle. Sans serveur, rien n'est enregistre et l'ecran le dit.
//
// LA CREATION COMMENCEE REVIENT APRES FERMETURE (22/12/2026, plan-faba250a, lot 5) : seuls les champs que l'agent a CHANGES sont tenus ; les
// valeurs proposees (la date, la premiere de chaque liste) se calculent a l'affichage. Un choix que la base ne propose plus se dit et reste
// a refaire : la premiere valeur de la liste ne prend jamais sa place.

import { Fragment, useEffect, useState } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { Annonce, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { dateCourte } from '../criteres'
import {
  BarreChoixMultiples, BarreSelection, CelluleCase, CelluleChevron, EnteteCase, EnteteListe, LigneDetail, ListeModerne, Pastille, PiedListe,
  PointEtat, actionsExportCopie, normaliser, rouvrirCriteres, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { Bloc, Mosaique } from '../composants/Mosaique'

export interface AudienceLigne {
  /** aaaa-mm-jj */
  date: string
  heure: string
  type: string
  chambre: string
  section: string
  publique: boolean
  web: boolean
  nbAffaires: number
  /** L'audience de la base et ses codes (absents de la demonstration) : ce que « Modifier » et « Supprimer » visent. */
  id?: number
  codeType?: string
  codeChambre?: string
  codeSection?: string
  classements?: string[]
}

/** Ce que le pont rend (Pont/EcranAudiences.cs, VueAudiences). */
interface VueAudiences {
  lignes: AudienceLigne[]
  types: string[]
  chambres: string[]
  sections: string[]
  classements: string[]
  /** Les valeurs des listes avec leur code (vide dans la demonstration) : ce que « Creer l'audience » envoie. */
  options?: OptionAudience[]
  mode?: ModeLecture
  message?: string | null
  total: number
}

/** Une valeur d'une liste de la creation (Pont/EcranAudiences.cs, OptionAudienceVue). */
interface OptionAudience { liste: 'type' | 'chambre' | 'section' | 'classement'; code: string; libelle: string }

/** Une valeur proposee par un choix : la valeur envoyee (le code, ou le libelle dans la demonstration) et son libelle. */
interface Choix { valeur: string; libelle: string }

/** Les choix d'une liste : les options du pont (codes) quand il en rend, sinon les libelles de la demonstration. */
function choixDe(vue: VueAudiences | null, liste: OptionAudience['liste'], libelles: string[]): Choix[] {
  const options = vue?.options ?? []
  return options.length > 0
    ? options.filter((o) => o.liste === liste).map((o) => ({ valeur: o.code, libelle: o.libelle }))
    : libelles.map((l) => ({ valeur: l, libelle: l }))
}

// Le @bind d'un TimeOnly ecrit « HH:mm:ss » dans <input type="time"> ; une
// heure illisible (champ efface) ne remet pas l'heure a zero.
const heureLisible = (texte: string): string | null =>
  /^\d{2}:\d{2}(:\d{2})?$/.test(texte) ? texte.slice(0, 5) : null

const TeinteType: Record<string, Teinte> = {
  'Audience de procedure collective': 'orange', 'Audience de reference': 'ardoise', 'Audience de plaidoirie': 'bleu',
  'Audience de conciliation': 'vert', 'Audience du juge-commissaire': 'violet',
}

/** Les colonnes du tableau a une ligne : case, chevron, Date, Heure, Type, Chambre, Publique, Affaires. */
const NbColonnes = 8

/** Ce que l'agent a change dans la creation ; absent : la valeur proposee. */
interface CreationSaisie {
  date: string
  /** Tel que tape, et la derniere heure LISIBLE. */
  heureTexte: string
  heure: string
  type: string
  chambre: string
  section: string
  publique: boolean
  nonWeb: boolean
  admis: ReadonlySet<string>
}

const memeValeur = (a: unknown, b: unknown): boolean =>
  a instanceof Set && b instanceof Set ? a.size === b.size && [...a].every((v) => b.has(v)) : a === b

export function EcranAudiences() {
  // null tant que le pont n'a pas repondu : aucune ligne ni liste, jamais la demonstration a la place de la base.
  const [vue, setVue] = useState<VueAudiences | null>(null)
  const programmees = vue?.lignes ?? []
  const avecCodes = (vue?.options ?? []).length > 0
  const TypesAudience = choixDe(vue, 'type', vue?.types ?? [])
  const Chambres = choixDe(vue, 'chambre', vue?.chambres ?? [])
  const Classements = choixDe(vue, 'classement', vue?.classements ?? [])
  // La date proposee par le pont ('' tant qu'il n'a pas repondu).
  const [dateProposee, setDateProposee] = useState('')
  // Creee, l'audience laisse ses champs remplis pour la suivante : ils ne sont alors plus une saisie a finir.
  const [saisie, setSaisie] = useBrouillon<Partial<CreationSaisie>>('création', {}, { resteApresEcriture: true })
  // Le panneau de saisie est replie a chaque demarrage : une creation qui revient s'y montre.
  useEffect(() => { if (Object.keys(saisie).length > 0) rouvrirCriteres() }, [])
  const [chambresLues, sectionsLues] = [Chambres, choixDe(vue, 'section', vue?.sections ?? [])]
  // Les choix partent sur la premiere valeur de chaque liste, une fois les listes arrivees ; en base, sans section.
  const proposee: CreationSaisie = {
    date: dateProposee, heureTexte: '09:00:00', heure: '09:00', type: TypesAudience[0]?.valeur ?? '', chambre: chambresLues[0]?.valeur ?? '',
    section: avecCodes ? '' : sectionsLues[0]?.valeur ?? '', publique: true,
    // « Non disponible dans les choix d'Audience WEB » (ULTCheckBChoixWeb de RIG v2) : decochee par defaut.
    nonWeb: false,
    admis: new Set(Classements.slice(0, 1).map((c) => c.valeur)),
  }
  const { date: dateAudience, heureTexte, heure, type: typeVoulu, chambre: chambreVoulue, section: sectionVoulue, publique, nonWeb, admis } = { ...proposee, ...saisie }
  /** Un champ remis a sa valeur proposee n'est plus une saisie ; sauf la date, qui change chaque jour : choisie, elle reste. */
  const changer = (champs: Partial<CreationSaisie>) => setSaisie((avant) => Object.fromEntries(Object.entries({ ...avant, ...champs })
    .filter(([c, v]) => c === 'date' || !memeValeur(v, proposee[c as keyof CreationSaisie]))))
  const mailActif = true
  // Le filtre des « Types de classement admis » : il ne resserre que les choix montres ; « Tout » / « Aucun » porte sur eux.
  const [filtreClassements, setFiltreClassements] = useRepere('filtre des classements', '')
  // Un refus puis le meme geste fait, sans rien changer : brouillons.tsx attend une frappe pour oublier le refus. L'ecran le dit lui-meme.
  const finirSaisie = useFinDeSaisie()
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)

  // Les sections de la chambre choisie : leur code contient celui de la chambre (RIG v2) ; dans la demonstration, toutes.
  const sectionsDe = (c: string) => sectionsLues.filter((s) => !avecCodes || c === '' || s.valeur.includes(c))
  const Sections = sectionsDe(chambreVoulue)
  // Un choix que la base ne propose plus : vide a l'ecran, a refaire, et dit.
  const propose = (choix: Choix[], valeur: string) => (choix.some((c) => c.valeur === valeur) ? valeur : '')
  const [typeAudience, chambre, section] = [propose(TypesAudience, typeVoulu), propose(chambresLues, chambreVoulue), propose(Sections, sectionVoulue)]
  const plusProposes = vue === null || vue.mode === 'erreur' ? [] : [
    typeAudience !== typeVoulu && 'type d’audience', chambre !== chambreVoulue && 'chambre', section !== sectionVoulue && 'section',
    [...admis].some((c) => propose(Classements, c) === '') && 'type de classement',
  ].filter((c) => c !== false)

  useEffect(() => {
    let perime = false
    void appeler<string>('EcranAudiences.DateProposee')
      .then((d) => { if (!perime) setDateProposee(d) })
    void appeler<VueAudiences>('EcranAudiences.Vue').then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [])

  // Une section qui n'est pas de la chambre choisie ne reste pas choisie.
  function choisirChambre(c: string) {
    changer({ chambre: c, ...(sectionsDe(c).some((s) => s.valeur === sectionVoulue) ? {} : { section: '' }) })
  }

  function saisirHeure(texte: string) {
    changer({ heureTexte: texte, heure: heureLisible(texte) ?? heure })
  }

  const classementsMontres = Classements.filter((c) => filtreClassements.trim() === ''
    || normaliser(c.libelle).includes(normaliser(filtreClassements.trim())))
  function basculerAdmisMontres(cocher: boolean) {
    const s = new Set(admis)
    for (const c of classementsMontres) { if (cocher) s.add(c.valeur); else s.delete(c.valeur) }
    changer({ admis: s })
  }

  function basculerAdmis(c: string) {
    const s = new Set(admis)
    if (!s.delete(c)) s.add(c)
    changer({ admis: s })
  }

  // L'audience en cours de modification : ses valeurs remplissent le panneau de saisie, « Enregistrer la modification » remplace « Creer ».
  const [modifiee, setModifiee] = useState<{ id: number; nom: string } | null>(null)
  const [aSupprimer, setASupprimer] = useState<number | null>(null)
  const nomDe = (a: AudienceLigne) => `${dateCourte(a.date)} ${a.heure}`

  function modifier(a: AudienceLigne) {
    setSaisie({ date: a.date, heureTexte: a.heure, heure: a.heure, type: a.codeType ?? '', chambre: a.codeChambre ?? '', section: a.codeSection ?? '',
      publique: a.publique, nonWeb: !a.web, admis: new Set(a.classements ?? []) })
    setModifiee({ id: a.id ?? 0, nom: nomDe(a) })
    setAnnonce(null)
    rouvrirCriteres()
  }

  function quitterModification() {
    setModifiee(null)
    setSaisie({})
  }

  async function supprimer(a: AudienceLigne) {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranAudiences.Supprimer', a.id ?? 0)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { setOuverte(null); setVue(await appeler<VueAudiences>('EcranAudiences.Vue')) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setASupprimer(null)
      setEnvoi(false)
    }
  }

  /** Le geste : ecrit par le serveur (controles de RIG v2) ; fait, la liste relit la base. Sans serveur : rien n'est enregistre. */
  async function creer() {
    if (vue?.mode !== 'serveur') {
      setAnnonce('Démonstration : rien n\'est enregistré.')
      return
    }
    setEnvoi(true)
    try {
      const envoyee = {
        date: dateAudience, heure, type: typeAudience, chambre, section,
        classements: Classements.filter((c) => admis.has(c.valeur)).map((c) => c.valeur), publique, nonDisponibleWeb: nonWeb,
      }
      const r = modifiee ? await appeler<ResultatGesteVue>('EcranAudiences.Modifier', modifiee.id, envoyee)
        : await appeler<ResultatGesteVue>('EcranAudiences.Creer', envoyee)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { if (modifiee) quitterModification(); setOuverte(null); finirSaisie(); setVue(await appeler<VueAudiences>('EcranAudiences.Vue')) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  // La ligne depliee par son chevron (une a la fois) : l'audience elle-meme, son rang change a chaque creation.
  const [ouverte, setOuverte] = useState<AudienceLigne | null>(null)

  // « Aller a une audience… » (Ctrl K) : filtre la liste AFFICHEE.
  const [filtreRapide, setFiltreRapide] = useRepere('recherche', '')
  const cherche = filtreRapide.trim()
  const affichees = cherche === '' ? programmees
    : programmees.filter((a) => normaliser([dateCourte(a.date), a.heure, a.type, a.chambre, a.section].join(' ')).includes(normaliser(cherche)))

  // Les audiences cochees parmi les affichees (cle : leur place dans la liste lue, et ce qui les nomme).
  const cleDe = (a: AudienceLigne) => `${programmees.indexOf(a)}|${a.date}|${a.heure}|${a.chambre}`
  const selection = useSelectionListe(affichees.map(cleDe))
  const cochees = affichees.filter((a) => selection.estCochee(cleDe(a)))

  // Les chiffres de la tete et du pied : sur la liste AFFICHEE.
  const publiques = affichees.filter((a) => a.publique).length
  const affaires = affichees.reduce((n, a) => n + a.nbAffaires, 0)

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Mosaique>
          <Bloc titre={modifiee ? `Modification de l'audience du ${modifiee.nom}` : "Creation d'une audience"} teinte="bleu" large>
            <ZoneSaisir titre="Creation d'une audience" nombre={7}>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Date d'audience</span>
                <input className="rig-saisie-champ__saisie" type="date" value={dateAudience}
                       onChange={(e) => changer({ date: e.target.value })} />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Heure de debut</span>
                <input className="rig-saisie-champ__saisie" type="time" value={heureTexte}
                       onChange={(e) => saisirHeure(e.target.value)} />
              </label>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Type d'audience</span>
                <select className="rig-saisie-champ__saisie" value={typeAudience}
                        onChange={(e) => changer({ type: e.target.value })}>
                  {typeAudience === '' && vue && <option value="">—</option>}
                  {TypesAudience.map((t) => <option key={t.valeur} value={t.valeur}>{t.libelle}</option>)}
                </select>
              </label>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Chambre</span>
                <select className="rig-saisie-champ__saisie" value={chambre} onChange={(e) => choisirChambre(e.target.value)}>
                  {chambre === '' && Chambres.length > 0 && <option value="">—</option>}
                  {Chambres.map((c) => <option key={c.valeur} value={c.valeur}>{c.libelle}</option>)}
                </select>
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Section</span>
                <select className="rig-saisie-champ__saisie" value={section} onChange={(e) => changer({ section: e.target.value })}>
                  {avecCodes && <option value="">—</option>}
                  {Sections.map((s) => <option key={s.valeur} value={s.valeur}>{s.libelle}</option>)}
                </select>
              </label>
              <div className="rig-eg-groupe">
                <button className={`rig-bascule${publique ? ' rig-bascule--actif' : ''}`}
                        onClick={() => changer({ publique: !publique })}>
                  <span className="rig-bascule__temoin"></span>
                  <span>Audience publique</span>
                </button>
                <button className={`rig-bascule${nonWeb ? ' rig-bascule--actif' : ''}`}
                        onClick={() => changer({ nonWeb: !nonWeb })}>
                  <span className="rig-bascule__temoin"></span>
                  <span>Non disponible dans les choix d'audience web</span>
                </button>
              </div>
            </ZoneSaisir>
          </Bloc>
          <Bloc titre="Types de classement admis" teinte="orange" large>
            <ZoneSaisir titre="Types de classement admis" nombre={Classements.length}>
              <div className="rig-eg-groupe">
                <BarreChoixMultiples etiquette="types de classement admis" total={Classements.length} visibles={classementsMontres.length}
                                     actifs={classementsMontres.filter((c) => admis.has(c.valeur)).length} basculerTout={basculerAdmisMontres}
                                     filtre={filtreClassements} changerFiltre={setFiltreClassements} />
                {classementsMontres.map((c) => (
                  <button key={c.valeur} className={`rig-bascule${admis.has(c.valeur) ? ' rig-bascule--actif' : ''}`}
                          onClick={() => basculerAdmis(c.valeur)}>
                    <span className="rig-bascule__temoin"></span>
                    <span>{c.libelle}</span>
                  </button>
                ))}
              </div>
            </ZoneSaisir>
          </Bloc>
        </Mosaique>
        {plusProposes.length > 0 && (
          <p className="rig-eg-note" role="note">Ce que vous aviez choisi n’est plus proposé par la base, choisissez de nouveau : {plusProposes.join(', ')}.</p>
        )}

        <div className="rig-criteres__actions">
          <button className="rig-bouton rig-bouton--fort" onClick={() => void creer()} disabled={envoi}>
            {modifiee ? 'Enregistrer la modification' : "Creer l'audience"}
          </button>
          {modifiee && <button className="rig-bouton" onClick={quitterModification} disabled={envoi}>Annuler</button>}
        </div>
        <Annonce texte={annonce} />
        <span className={`rig-etat rig-etat--${mailActif ? 'ok' : 'attente'}`}>
          {mailActif ? 'Envoi de mail actif' : 'Envoi de mail inactif'}
        </span>
      </aside>

      <ListeModerne etiquette="Audiences programmees">
        <EnteteListe titre="Audiences programmees"
                     synthese={<>{affichees.length}{affichees.length > 1 ? ' audiences · ' : ' audience · '}<b>{publiques}</b>
                       {publiques > 1 ? ' publiques · ' : ' publique · '}<b>{affaires}</b>{affaires > 1 ? ' affaires' : ' affaire'}</>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller a une audience…' }} />

        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Audiences" />}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col style={{ width: '15%' }} /><col style={{ width: '13%' }} /><col />
              {/* Chambre : « Audience de mise en etat » de RIG_DEV tient entiere, panneau de saisie ouvert (11 % la coupait, lot 10). */}
              <col style={{ width: '20%' }} /><col style={{ width: '9%' }} /><col style={{ width: '8%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affichees.length === 0} />
                <th aria-label="Deplier"></th>
                <th>Date d'audience</th>
                <th>Heure de debut</th>
                <th>Type d'audience</th>
                <th>Chambre</th>
                <th>Publique</th>
                <th className="rig-lm-droite">Affaires</th>
              </tr>
            </thead>
            <tbody>
              {affichees.map((a, i) => {
                const estOuverte = ouverte === a
                // Un clic sur la ligne fait ce que fait son chevron (conv-3050) : la case et le chevron arretent le leur.
                const deplier = () => setOuverte(estOuverte ? null : a)
                return (
                  <Fragment key={i}>
                  <tr className={estOuverte ? 'rig-lm-ouverte' : undefined} onClick={deplier}>
                    <CelluleCase cochee={selection.estCochee(cleDe(a))} basculer={(plage) => selection.basculer(cleDe(a), plage)}
                                 libelle={`Cocher l'audience du ${dateCourte(a.date)} ${a.heure}`} />
                    <CelluleChevron ouverte={estOuverte} basculer={deplier} />
                    <td className="rig-table__mono">{dateCourte(a.date)}</td>
                    <td className="rig-table__mono">{a.heure}</td>
                    <td title={a.type}><Pastille teinte={TeinteType[a.type] ?? 'gris'}>{a.type}</Pastille></td>
                    <td className="rig-table__mono">{a.chambre}</td>
                    <td><PointEtat teinte={a.publique ? 'vert' : 'gris'}>{a.publique ? 'oui' : 'non'}</PointEtat></td>
                    <td className="rig-lm-droite">{a.nbAffaires}</td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={`Audience du ${dateCourte(a.date)}`} precisions={`${a.heure} · ${a.type}`} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes} champs={[
                      { libelle: 'Section', valeur: a.section },
                      { libelle: 'Publiee sur le web', valeur: a.web ? 'oui' : '' },
                    ]}>
                      {vue?.mode === 'serveur' && a.id ? (
                        <div className="rig-criteres__actions">
                          <button className="rig-bouton" onClick={() => modifier(a)} disabled={envoi}>Modifier</button>{' '}
                          {aSupprimer === a.id
                            ? <>
                                <button className="rig-bouton rig-bouton--fort" onClick={() => void supprimer(a)} disabled={envoi}>Confirmer la suppression</button>{' '}
                                <button className="rig-bouton" onClick={() => setASupprimer(null)} disabled={envoi}>Garder l'audience</button>
                              </>
                            : <button className="rig-bouton" onClick={() => setASupprimer(a.id ?? null)} disabled={envoi}>Supprimer</button>}
                        </div>
                      ) : null}
                    </LigneDetail>
                  )}
                  </Fragment>
                )
              })}
              {programmees.length > 0 && affichees.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {`Aucune des ${programmees.length} audiences ne contient « ${cherche} ».`}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        <PiedListe>
          <span><b>{affichees.length}</b>{affichees.length > 1 ? ' audiences affichees' : ' audience affichee'}</span>
          <span>Publiques <b>{publiques}</b></span>
          <span>Affaires <b>{affaires}</b></span>
        </PiedListe>
        <BarreSelection nombre={cochees.length} vider={selection.vider} actions={actionsExportCopie({
          fichier: 'audiences-selection.csv',
          entetes: ["Date d'audience", 'Heure de debut', "Type d'audience", 'Chambre', 'Section', 'Publique', 'Publiee sur le web', 'Affaires'],
          lignes: () => cochees.map((a) => [dateCourte(a.date), a.heure, a.type, a.chambre, a.section, a.publique ? 'oui' : 'non',
                                            a.web ? 'oui' : '', String(a.nbAffaires)]),
        })} />
      </ListeModerne>
    </div>
  )
}

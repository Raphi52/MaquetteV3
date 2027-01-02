// Ecran de la procedure PROC_ARCHIRAD.
//
// Sources RIG v2 (D:/RigApplication/Source/RIG/DLL/Processus/PROC_ARCHIRAD) :
//   - Operations/OPE_ARCHRSEL : ult_DateMin, ult_DateMax (bornes de date de
//     radiation), ult_TypeRcs, ult_CBListe et ult_TextListe
//   - Operations/OPE_ARCHRTOT : ult_NbDossiers, ult_TypeBrd, ult_cboImprimante
//
// NOTE : v2 n a PAS de grille de resultat sur cet ecran, seulement ces
// criteres et une impression. Le tableau ci-dessous est un ajout de la
// maquette, pour que l ecran montre quelque chose en demonstration ; il ne
// correspond a aucune grille v2.
//
// Porte depuis Components/Ecrans/EcranArchivage.razor (lot 5) : meme balisage,
// memes classes CSS. L'ecran ne lisait rien dans Metier/ : ses formalites de
// demonstration sont ici, sans pont. La coquille .razor monte cet ecran et
// recoit ouvrirDossier.
//
// LISTE MODERNE (24/11/2026, plan des listes modernes, lot 5) : les formalites retenues prennent les briques de
// composants/ListeModerne.tsx -- tete (synthese, « Aller a une formalite… » Ctrl K qui filtre la liste affichee,
// Entree ouvre le dossier reste seul), vues = le critere Type RCS existant, denomination + numero de
// dossier, type en pastille, etat en point colore, pied. Les criteres, le clic sur une ligne et le bordereau ne
// changent pas. fix-ok: ajout du socle des listes en plusieurs pas (lot 5), pas un correctif.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026) : la liste vient du pont
// (Pont/EcranArchivageBase.cs). En base, les dossiers radies dans la periode, du type RCS choisi (les types de RIG v2 :
// A, B, C, D, AC, I -- obligatoire, comme les dates), ou des numeros de gestion de la liste, sans « Historique des
// FORMALITES » en GED : ceux que compte la recherche de RIG v2 (Serveur/Socle/EcransMain/LectureArchivage.cs) ; RIG v2
// n'admet le bordereau que pour 1 a 149 dossiers. Sans serveur, les formalites d'exemple ci-dessous, marquees ; en panne,
// le motif et aucune ligne.
//
// LE GESTE (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 11, 28/11/2026) : en base, « Preparer le
// bordereau » est ecrit par le serveur (Pont/EcranArchivageBase.cs, Serveur/Socle/EcransMain/EcritureArchivage.cs) : un bordereau
// par dossier, comme RIG v2 par defaut (PROC_ARCHIRAD.cs:155-217) -- l'annexe « Historique des FORMALITES » et le bordereau a
// imprimer ; le compte rendu du serveur s'affiche (son refus en alerte), et la liste est relue : un dossier dote de son annexe en
// sort. Sans serveur : « Demonstration : rien n'est enregistre » (il marquait avant les lignes « Sur bordereau » sans rien enregistrer).

// UNE SAISIE COMMENCEE NE SE PERD PAS (plan-faba250a, lot 9, 22/12/2026) : la zone « Bordereau » (libelle, nombre, imprimante) revient apres la
// fermeture du programme, avec ses criteres. Rien n'est prepare a la reprise : seule la liste est relue.

import { useEffect, useState } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { avecChamp } from './guichet/saisie'
import { Annonce, TuileLue, ZoneLire, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { contientSansCasse, dateCourte, entierLisible, estBlanc } from '../criteres'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, Pastille, PiedListe, PointEtat, VuesListe,
  actionsExportCopie, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { Intitule } from '../composants/Vignette'
import { MosaiqueDe } from './guichet/MosaiqueDe'

interface LigneArchi {
  dossier: string
  denomination: string
  type: string
  /** aaaa-mm-jj */
  radiation: string
  /** aaaa-mm-jj ; absent en base (colonne de la maquette, sans equivalent RIG v2). */
  dernierDepot?: string
  /** Absent en base (colonne de la maquette, sans equivalent RIG v2). */
  pieces?: number
}

/** Ce que rend le pont (Pont/EcranArchivageBase.cs, VueArchivage). */
export interface VueArchivage {
  mode: ModeLecture
  message: string | null
  /** Les dossiers de la base (mode « serveur ») ; vide sinon. */
  lignes: LigneArchi[]
  total: number
  /** Pourquoi rien n'est cherche (un critere obligatoire de RIG v2 manque). */
  motif: string | null
  /** Les types RCS de RIG v2. */
  types: string[]
  /** Le bordereau n'est permis que pour moins de dossiers (150, OPE_ARCHRSEL). */
  maxBordereau: number
}

/** Ce que dit « Preparer le bordereau » sans serveur. */
export const Demonstration = "Démonstration : rien n'est enregistré."


const Exemples: LigneArchi[] = [
  { dossier: '1998B00214', denomination: 'SARL MENUISERIE COLLIN', type: 'PM', radiation: '2014-03-12', dernierDepot: '2013-11-04', pieces: 18 },
  { dossier: '2001B00877', denomination: 'SAS ELEC DU NORD', type: 'PM', radiation: '2016-07-01', dernierDepot: '2016-02-20', pieces: 24 },
  { dossier: '1995A00120', denomination: 'DUPONT Jean', type: 'PP', radiation: '2012-10-09', dernierDepot: '2012-05-30', pieces: 7 },
  { dossier: '2004B01344', denomination: 'EURL LE PETIT CAFE', type: 'PM', radiation: '2018-01-25', dernierDepot: '2017-09-12', pieces: 11 },
  { dossier: '1999A00456', denomination: 'MARTIN Claire', type: 'PP', radiation: '2015-06-03', dernierDepot: '2015-01-15', pieces: 9 },
]

/** Les vues : le critere Type RCS de l'ecran, preregle. */
const VuesType: { cle: string; libelle: string }[] = [
  { cle: '', libelle: 'Toutes' },
  { cle: 'PM', libelle: 'Personnes morales' },
  { cle: 'PP', libelle: 'Personnes physiques' },
]
const TeinteType: Record<string, Teinte> = { PM: 'bleu', PP: 'orange' }
const NomType: Record<string, string> = { PM: 'Personne morale', PP: 'Personne physique' }
const NbColonnes = 7

/** Ce que l'agent remplit dans la zone « Bordereau » : les seuls champs changes. */
interface SaisieBordereau { libelle?: string; imprimante?: string; nombreTexte?: string; nombre?: number }
const IMPRIMANTE = 'Greffe - Étage 1', NOMBRE = 50

export interface ProprietesEcranArchivage {
  /** Remonte le NUMERO de dossier de la formalite cliquee : l'ecran ne connait pas la visionneuse. */
  ouvrirDossier: (numero: string) => void
}

export function EcranArchivage({ ouvrirDossier }: ProprietesEcranArchivage) {
  const [dateMin, setDateMin] = useRepere('date mini', '2012-01-01')
  const [dateMax, setDateMax] = useRepere('date maxi', '2016-12-31')
  const [typeRcs, setTypeRcs] = useRepere('type RCS', '')
  const [typeBrd, setTypeBrd] = useRepere('type de bordereau', 'ARCH')
  const [liste, setListe] = useRepere('liste', 'COMPLETE')

  // Le libelle filtre aussi la liste : il reste a l'ecran une fois le bordereau prepare.
  const [saisie, setSaisie] = useBrouillon<SaisieBordereau>('bordereau', {}, { resteApresEcriture: true })
  const finie = useFinDeSaisie()
  // v2 : ult_TextListe, le libelle associe a la case ult_CBListe.
  const libelleListe = saisie.libelle ?? ''
  const setLibelleListe = (v: string) => setSaisie((s) => avecChamp(s, 'libelle', v, ''))
  const imprimante = saisie.imprimante ?? IMPRIMANTE
  const setImprimante = (v: string) => setSaisie((s) => avecChamp(s, 'imprimante', v, IMPRIMANTE))
  // Le texte saisi et la derniere valeur LISIBLE (le @bind d'un int).
  const nbDossiersTexte = saisie.nombreTexte ?? String(NOMBRE)
  const nbDossiers = saisie.nombre ?? NOMBRE
  // Ce que « Preparer le bordereau » a repondu : il n'ecrit rien, il dit pourquoi.
  const [compteRendu, setCompteRendu] = useState<CompteRendu>(null)
  // Un bordereau prepare relit la liste ; pendant l'envoi, le bouton attend.
  const [relecture, setRelecture] = useState(0)
  const [envoi, setEnvoi] = useState(false)

  // La vue du pont, relue a chaque critere de RIG v2 (dates, type, liste) ; null tant qu'il n'a pas repondu.
  const [vue, setVue] = useState<VueArchivage | null>(null)
  useEffect(() => {
    let perime = false
    void appeler<VueArchivage>('EcranArchivage.Dossiers', dateMin, dateMax, typeRcs, libelleListe)
      .then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [dateMin, dateMax, typeRcs, libelleListe, relecture])
  // Un compte rendu parle des critères qui l'ont produit : les changer l'efface (capture 14 du lot 11, 28/11/2026 : le refus sur
  // 1960A00017 restait sous la liste d'autres dates). La relecture après un bordereau fait (relecture) le garde.
  useEffect(() => { setCompteRendu(null) }, [dateMin, dateMax, typeRcs, libelleListe])
  const enBase = vue?.mode === 'serveur'
  const Lignes: LigneArchi[] = vue === null ? [] : enBase ? vue.lignes : vue.mode === 'demo' ? Exemples : []
  const vuesType = vue !== null && enBase ? vue.types.map((t) => ({ cle: t, libelle: t })) : VuesType

  // fix-ok: pas un correctif -- lot 11 (28/11/2026) : le bordereau, mesuré « geste non prouvé » au banc du parcours, est écrit par le
  // serveur ; plusieurs retouches d'un même ajout (appel, compte rendu, relecture).
  async function preparer() {
    if (!enBase) { setCompteRendu(Demonstration); return }
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranArchivage.Bordereau', dateMin, dateMax, typeRcs, libelleListe)
      setCompteRendu(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      // Dit ici : apres un refus, le meme geste fait sans nouvelle frappe ne finirait pas la saisie de lui-meme.
      if (r.fait) { finie(); setRelecture((n) => n + 1) }
    } catch {
      setCompteRendu({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  function saisirNbDossiers(texte: string) {
    const n = entierLisible(texte)
    setSaisie((s) => avecChamp(avecChamp(s, 'nombreTexte', texte, String(NOMBRE)), 'nombre', n ?? s.nombre ?? NOMBRE, NOMBRE))
  }

  /** Les formalites retenues par les criteres, pour un type RCS donne (une vue compte les siennes). */
  function retenir(type: string): LigneArchi[] {
    // En base, le serveur a deja retenu les dossiers du type choisi ; un autre type n'est pas lu (pas de compte).
    if (enBase) return type === typeRcs ? Lignes : []
    let q = Lignes
    if (dateMin !== '') q = q.filter((l) => l.radiation >= dateMin)
    if (dateMax !== '') q = q.filter((l) => l.radiation <= dateMax)
    if (type !== '') q = q.filter((l) => l.type === type)
    return q.slice(0, Math.min(Math.max(nbDossiers, 1), 999))
  }
  const retenues = retenir(typeRcs)

  // « Aller a une formalite… » (Ctrl K) : filtre la liste AFFICHEE, sans toucher aux criteres.
  const [filtreRapide, setFiltreRapide] = useState('')
  const affichees = estBlanc(filtreRapide) ? retenues
    : retenues.filter((l) => contientSansCasse(`${l.dossier} ${l.denomination}`, filtreRapide.trim()))
  const pieces = affichees.reduce((s, l) => s + (l.pieces ?? 0), 0)
  const selection = useSelectionListe(affichees.map((l) => l.dossier))
  const cochees = affichees.filter((l) => selection.estCochee(l.dossier))

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Dates de radiation</Intitule>

        <div className="rig-criteres__paire">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Date mini.</span>
            <input className="rig-saisie-champ__saisie" type="date" value={dateMin} onChange={(e) => setDateMin(e.target.value)} />
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Date maxi.</span>
            <input className="rig-saisie-champ__saisie" type="date" value={dateMax} onChange={(e) => setDateMax(e.target.value)} />
          </label>
        </div>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Sélection</Intitule>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Type RCS</span>
            <select className="rig-saisie-champ__saisie" value={typeRcs} onChange={(e) => setTypeRcs(e.target.value)}>
              {vue !== null && enBase ? (
                <>
                  <option value="">Choisir…</option>
                  {vue.types.map((t) => <option key={t} value={t}>{t}</option>)}
                </>
              ) : (
                <>
                  <option value="">Tous</option>
                  <option value="PM">Personne morale</option>
                  <option value="PP">Personne physique</option>
                </>
              )}
            </select>
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Type de bordereau</span>
            <select className="rig-saisie-champ__saisie" value={typeBrd} onChange={(e) => setTypeBrd(e.target.value)}>
              <option value="ARCH">Archivage</option>
              <option value="RAD">Radiation</option>
            </select>
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Liste</span>
            <select className="rig-saisie-champ__saisie" value={liste} onChange={(e) => setListe(e.target.value)}>
              <option value="COMPLETE">Liste complete</option>
              <option value="CONTROLE">Liste de contrôle</option>
            </select>
          </label>
        </div>
      </aside>

      <ListeModerne etiquette="Formalités retenues">
        <EnteteListe titre="Formalités retenues"
                     synthese={<>{affichees.length}{affichees.length > 1 ? ' retenues' : ' retenue'}{' sur '}{vue !== null && enBase ? vue.total : Lignes.length}
                       {enBase ? '' : <>{' · '}<b>{pieces}</b>{pieces > 1 ? ' pièces' : ' pièce'}</>}{' · bordereau non prépare'}</>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller à une formalité…',
                               valider: () => { if (affichees.length === 1) ouvrirDossier(affichees[0]!.dossier) } }} />
        <ProvenanceEcran mode={vue?.mode} message={vue?.message} quoi="Formalités" />
        {vue !== null && enBase && vue.motif && <p className="rig-eg-note" role="note">{vue.motif}</p>}
        {vue !== null && enBase && vue.total >= vue.maxBordereau && (
          <p className="rig-eg-note" role="note">{`${vue.total} dossiers : RIG v2 n'admet le bordereau que pour moins de ${vue.maxBordereau} dossiers.`}</p>
        )}

        <div className="rig-registre-fiche">
          <MosaiqueDe groupes={[
            { titre: 'Bordereau', champs: 3, contenu: <>
              <ZoneSaisir titre="Bordereau" nombre={enBase ? 2 : 3}>
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Libellé de la liste</span>
                  <input className="rig-saisie-champ__saisie" value={libelleListe} onChange={(e) => setLibelleListe(e.target.value)} />
                </label>
                {!enBase && (
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Nombre de dossiers</span>
                    <input className="rig-saisie-champ__saisie" type="number" min="1" max="999" value={nbDossiersTexte}
                           onChange={(e) => saisirNbDossiers(e.target.value)} />
                  </label>
                )}
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Imprimante</span>
                  <select className="rig-saisie-champ__saisie" value={imprimante} onChange={(e) => setImprimante(e.target.value)}>
                    <option>Greffe - Étage 1</option>
                    <option>Greffe - Accueil</option>
                    <option>PDF (fichier)</option>
                  </select>
                </label>
              </ZoneSaisir>
              {vue !== null && enBase && (
                // En base, le compte de RIG v2 (ult_NbDossiers, « Nombre de dossiers (max 150) »), en lecture.
                <ZoneLire titre="Bordereau">
                  <TuileLue libelle="Nombre de dossiers" valeur={vue.total} titre="Le nombre de dossiers de la recherche de RIG v2 (max 150 pour un bordereau)" />
                </ZoneLire>
              )}
              <div className="rig-registre-gestes rig-gestes-hauts">
                <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={envoi} onClick={() => void preparer()}>Préparer le bordereau</button>
              </div>
            </> },
          ]} />
          <Annonce texte={compteRendu} />
        </div>

        <VuesListe vues={vuesType.map((v) => ({ cle: v.cle, libelle: v.libelle,
                                                ...(enBase && v.cle !== typeRcs ? {} : { compte: retenir(v.cle).length }) }))}
                   active={typeRcs} choisir={setTypeRcs} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col /><col style={{ width: '14%' }} /><col style={{ width: '15%' }} /><col style={{ width: '13%' }} />
              <col style={{ width: '8%' }} /><col style={{ width: '16%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affichees.length === 0} />
                <th>Dossier</th>
                <th>Type RCS</th>
                <th>Date de radiation</th>
                <th>Dernier dépôt</th>
                <th className="rig-table__centre">Pièces</th>
                <th>État</th>
              </tr>
            </thead>
            <tbody>
              {affichees.map((ligne) => {
                const cochee = selection.estCochee(ligne.dossier)
                return (
                  <tr key={ligne.dossier} className={cochee ? 'rig-lm-cochee' : undefined} onClick={() => ouvrirDossier(ligne.dossier)}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(ligne.dossier, plage)} libelle={`Cocher le dossier ${ligne.dossier}`} />
                    <CelluleIdentite nom={ligne.denomination} objet={ligne.dossier} titre={`${ligne.denomination} · ${ligne.dossier}`} />
                    <td><Pastille teinte={TeinteType[ligne.type] ?? 'gris'} titre={NomType[ligne.type]}>{ligne.type}</Pastille></td>
                    <td className="rig-table__mono">{dateCourte(ligne.radiation)}</td>
                    <td className="rig-table__mono">{ligne.dernierDepot ? dateCourte(ligne.dernierDepot) : ''}</td>
                    <td className="rig-table__centre">{ligne.pieces ?? ''}</td>
                    <td><PointEtat teinte="orange">À archiver</PointEtat></td>
                  </tr>
                )
              })}
              {retenues.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">Aucune formalité dans cette plage de radiation.</td></tr>
              )}
              {retenues.length > 0 && affichees.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {`Aucune des ${retenues.length} formalités ne contient « ${filtreRapide.trim()} ».`}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({
                          fichier: 'archivage-selection.csv',
                          entetes: ['Dossier', 'Dénomination', 'Type RCS', 'Date de radiation', 'Dernier dépôt', 'Pièces', 'État'],
                          lignes: () => cochees.map((l) => [
                            l.dossier, l.denomination, l.type, dateCourte(l.radiation),
                            l.dernierDepot ? dateCourte(l.dernierDepot) : '', l.pieces !== undefined ? String(l.pieces) : '', 'À archiver',
                          ]),
                        })} />

        <PiedListe>
          <span><b>{affichees.length}</b>{affichees.length > 1 ? ' formalités affichées' : ' formalité affichée'}</span>
          {!enBase && <span>Pièces <b>{pieces}</b></span>}
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

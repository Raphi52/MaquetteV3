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
// Porte depuis Components/Ecrans/EcranActeurs.razor (lot 4) : meme balisage,
// memes classes CSS. L'ecran ne lisait rien dans Metier/ : ses acteurs de
// demonstration l'ont suivi ici.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 14, 27/11/2026) : les acteurs viennent du pont
// (Pont/EcranActeursBase.cs) -- les six types de RIG v2 lus dans la base du greffe (Serveur/Socle/EcransMain/LectureActeurs.cs),
// filtres ici comme dans OPE_RECHERCHE_ACTEUR (nom ou abrege, chambre, statut, actifs). Sans serveur, les acteurs d'exemple ci-dessous,
// marques (en lecture) ; en panne, le motif et aucun acteur.
//
// « ENREGISTRER LES COORDONNEES » (plan « RIG v3 complet, mesure par le banc du parcours complet », lot 9, 28/11/2026) : en base, le
// telephone, le fax et le courriel de la fiche se saisissent (les autres champs restent en lecture) ; le serveur les ecrit avec les
// controles de RIG v2 de la fiche du type (Serveur/Socle/EcransMain/EcritureActeurs.cs) ; fait, l'ecran relit la base ; refuse, le motif.
// check: branchement neuf (lot 14), pas un correctif -- plusieurs remplacements cibles, prouves par EcranActeurs.test.tsx (vitest).

import { useEffect, useState } from 'react'
import { appeler } from '../pont'
import { Annonce, RepliLireEcran, RienASaisir, TuileLue, ZoneLire, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { contientSansCasse, dateCourte, distinctsTries, estBlanc } from '../criteres'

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

const cleDe = (a: Acteur) => a.cle ?? a.abrege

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
  const [recherche, setRecherche] = useState('')
  const [critChambre, setCritChambre] = useState('')
  const [critStatut, setCritStatut] = useState('')
  const [actifsSeuls, setActifsSeuls] = useState(true)
  const [cleChoisie, setCleChoisie] = useState<string | null>(null)

  // La vue du pont : null tant qu'il n'a pas repondu (aucun acteur).
  const [vue, setVue] = useState<VueActeurs | null>(null)
  useEffect(() => {
    let perime = false
    void appeler<VueActeurs>('EcranActeurs.Acteurs').then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [])
  const Acteurs: Acteur[] = vue === null ? [] : vue.mode === 'serveur' ? vue.acteurs : vue.mode === 'demo' ? Exemples : []
  const Statuts = distinctsTries(Acteurs.map((a) => a.statut).filter((s) => s !== ''))
  const Chambres = distinctsTries(Acteurs.map((a) => a.chambre).filter((c) => c !== ''))
  // Le premier acteur est choisi au depart, comme avant le branchement.
  const selection = Acteurs.find((x) => cleDe(x) === cleChoisie) ?? (cleChoisie === null ? Acteurs[0] ?? null : null)
  const setSelection = (x: Acteur) => setCleChoisie(cleDe(x))

  let trouves = Acteurs
  if (!estBlanc(recherche)) {
    const t = recherche.trim()
    trouves = trouves.filter((a) => contientSansCasse(a.nom, t) || contientSansCasse(a.abrege, t))
  }
  if (critChambre !== '') trouves = trouves.filter((a) => a.chambre === critChambre)
  if (critStatut !== '') trouves = trouves.filter((a) => a.statut === critStatut)
  if (actifsSeuls) trouves = trouves.filter((a) => a.actif)
  const a = selection

  // Les coordonnees saisies de l'acteur choisi (en base seulement) : son brouillon, sinon ses valeurs lues.
  const enBase = vue?.mode === 'serveur'
  const [brouillon, setBrouillon] = useState<{ cle: string; tel: string; fax: string; mail: string } | null>(null)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const coordonnees = a === null ? null : brouillon?.cle === cleDe(a) ? brouillon : { cle: cleDe(a), tel: a.tel, fax: a.fax, mail: a.mail }
  const saisir = (champ: 'tel' | 'fax' | 'mail', valeur: string) => { if (coordonnees) setBrouillon({ ...coordonnees, [champ]: valeur }) }

  /** Le geste : ecrit par le serveur (controles de RIG v2) ; fait, l'ecran relit la base. */
  async function enregistrer() {
    if (!coordonnees) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranActeurs.EnregistrerCoordonnees', coordonnees.cle, coordonnees.tel, coordonnees.fax, coordonnees.mail)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) {
        setVue(await appeler<VueActeurs>('EcranActeurs.Acteurs'))
        setBrouillon(null)
      }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  // Une coordonnee, seule chose que RIG v2 laisse modifier ici (« À saisir / À lire » : formes/commun.tsx).
  const champ = (libelle: string, cle: 'tel' | 'fax' | 'mail', taille?: number) => (
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      <input className="rig-saisie-champ__saisie" value={coordonnees?.[cle] ?? ''} maxLength={taille} onChange={(ev) => saisir(cle, ev.target.value)} />
    </label>
  )

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres">
        <ProvenanceEcran mode={vue?.mode} message={vue?.message} quoi="Acteurs" />
        <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Recherche d'un acteur</div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nom ou abrege</span>
          <input className="rig-saisie-champ__saisie" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
        </label>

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

        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Resultats ({trouves.length})</div>
          {trouves.map((acteur) => (
            <button key={cleDe(acteur)} className={`rig-bascule${selection !== null && cleDe(selection) === cleDe(acteur) ? ' rig-bascule--actif' : ''}`}
                    onClick={() => setSelection(acteur)}>
              <span className="rig-bascule__temoin"></span>
              <span>{acteur.abrege} — {acteur.nom}</span>
            </button>
          ))}
        </div>
      </aside>

      <section className="rig-resultats-proc">
        <div className="rig-resultats-proc__entete">
          <div className="rig-kicker">Edition d'un acteur</div>
          <span className="rig-resultats-proc__compte">{selection === null ? 'aucun acteur selectionne' : selection.abrege}</span>
        </div>

        {a ? (
          <>
            <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
              <div className="rig-kicker">Identite</div>
              {enBase && (
                <>
                  <ZoneSaisir titre="Identite" nombre={3}>
                    {champ('Telephone', 'tel', 15)}
                    {champ('Fax', 'fax', 15)}
                    {champ('E-mail', 'mail')}
                  </ZoneSaisir>
                  <div style={{ padding: 'var(--rig-esp-2) 0' }}>
                    <button className="rig-bouton rig-bouton--fort" onClick={() => void enregistrer()} disabled={envoi}>Enregistrer les coordonnees</button>
                  </div>
                </>
              )}
              <Annonce texte={annonce} />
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
            </div>

            <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
              <div className="rig-kicker">Fonction</div>
              {enBase && <RienASaisir />}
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

              {/* v2 : OPE_EDITION_GJUGE, onze roles propres au juge. */}
              {a.type === 'Juge' && (
                <div className="rig-criteres__bloc" style={{ marginTop: 'var(--rig-esp-3)' }}>
                  <div className="rig-kicker">Roles du juge</div>
                  {RolesJuge.map((role) => <span key={role} className="rig-chip">{role}</span>)}
                </div>
              )}

              {/* v2 : OPE_EDITION_GMANDPC, cinq roles. */}
              {a.type === 'Mandataire' && (
                <div className="rig-criteres__bloc" style={{ marginTop: 'var(--rig-esp-3)' }}>
                  <div className="rig-kicker">Roles du mandataire</div>
                  {RolesMandataire.map((role) => <span key={role} className="rig-chip">{role}</span>)}
                </div>
              )}

              <span className={`rig-etat rig-etat--${a.actif ? 'ok' : 'attente'}`} style={{ marginTop: 'var(--rig-esp-2)' }}>{a.actif ? 'Actif' : 'Inactif'}</span>
            </div>
          </>
        ) : (
          <div className="rig-table__vide" style={{ padding: 'var(--rig-esp-4)' }}>
            Choisissez un acteur dans la liste de gauche.
          </div>
        )}
      </section>
    </div>
  )
}

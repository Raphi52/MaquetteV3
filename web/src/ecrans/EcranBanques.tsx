// Ecran de la procedure PROC_GESTBANQ (RIG v2 : « Gestion des banques »,
// blocs OPE_BANQIDENTITE, OPE_BANQADRESSE, OPE_BANQCHEQUE (parametres des
// lettres cheques) et OPE_PARAMCOMPTABLE). Colonnes lues dans la grille v2 :
// Code (BANQU_CODE), Designation (BANQU_NOM), Compte (BANQU_COMPTE),
// Modes associes (GetListeModePaiementBanque).
//
// Porte depuis Components/Ecrans/EcranBanques.razor (lot 4) : meme balisage,
// memes classes CSS. L'ecran ne lisait rien dans Metier/ : ses banques de
// demonstration l'ont suivi ici.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 12, 27/11/2026 ; marche du lot 17) : les banques viennent de la base du
// greffe (Pont/EcranBanques.cs, Serveur/Socle/EcransMain/LectureBanques.cs : BANQUE et MODE_PAIEMENT_BANQUE). Sans serveur, la
// demonstration ci-dessous reste, marquee « exemple » ; en panne, le motif et aucune banque. Les modes de paiement d'une banque de
// la base sont ses CODES (Banque.GetListeModePaiementBanque de RIG v2), ceux de la demonstration des libelles.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 4) : la liste prend les briques de
// composants/ListeModerne.tsx -- tete, une ligne par banque (avatar, designation, code), modes de paiement en
// pastilles, pied. Ni montant, ni critere d'etat, ni plus de quelques banques par greffe : pas de carte, pas de
// vue, pas de « Aller a… ». Le clic qui montre la fiche ne change pas.
//
// LE GESTE (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 29/11/2026) : en base, comme OPE_BANQDETAIL de
// RIG v2 (detail en lecture, « Ajouter » ou modifier, puis « Valider », :150-172), « Modifier » ou « Ajouter une banque » ouvre la
// saisie du detail, « Valider » l'envoie au pont (Pont/EcranBanques.cs, Enregistrer ; Serveur/Socle/EcransMain/EcritureBanques.cs,
// regles citees). Un refus de RIG v2 s'affiche, la saisie reste ; fait, les banques sont relues et la banque validee choisie.
// fix-ok: cause constatee par le chef a la reception du lot 12 (29/11/2026) : aucun appel a « EcranBanques.Enregistrer » dans cet
// ecran, une banque ne se creait ou ne se modifiait que par le banc.

import { useEffect, useRef, useState } from 'react'
import { appeler } from '../pont'
import { contientSansCasse, estBlanc } from '../criteres'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { CelluleIdentite, EnteteListe, ListeModerne, Pastille, PiedListe, type Teinte } from '../composants/ListeModerne'
import { Annonce, type CompteRendu, type ResultatGesteVue } from './formes/commun'

// v2 : OPE_BANQIDENTITE (ult_BanqCode, ult_BanqNom), OPE_BANQADRESSE,
// OPE_PARAMCOMPTABLE, et OPE_BANQCHEQUE (ult_CBModel, ult_NumLettreCheque,
// ult_ChFournisseur, ult_ChNotification, ult_ChTropPercu).
interface Banque {
  code: string
  designation: string
  compte: string
  journal: string
  adresse: string
  maquetteCheque: string
  modes: string[]
  numLettreCheque: string
  chequeFournisseur: boolean
  chequeNotification: boolean
  chequeTropPercu: boolean
  /** Lus dans la base (Pont/EcranBanques.cs, BanqueVue) : l'id de la banque et son adresse en quatre champs, ce que « Valider » renvoie. */
  id?: number
  ligneAdresse?: string
  suiteAdresse?: string
  codePostal?: string
  localite?: string
}

/** Le detail saisi, tel que le pont l'attend (BanqueSaisie) ; id null : une banque a creer (« Ajouter »). */
interface SaisieBanque {
  id: number | null
  code: string
  designation: string
  ligneAdresse: string
  suiteAdresse: string
  codePostal: string
  localite: string
  compte: string
  maquetteCheque: string
  numLettreCheque: string
  chequeFournisseur: boolean
  chequeNotification: boolean
  chequeTropPercu: boolean
}

const saisieDe = (b: Banque | null): SaisieBanque => ({
  id: b?.id ?? null, code: b?.code ?? '', designation: b?.designation ?? '', ligneAdresse: b?.ligneAdresse ?? '',
  suiteAdresse: b?.suiteAdresse ?? '', codePostal: b?.codePostal ?? '', localite: b?.localite ?? '', compte: b?.compte ?? '',
  maquetteCheque: b?.maquetteCheque ?? '', numLettreCheque: b?.numLettreCheque ?? '', chequeFournisseur: b?.chequeFournisseur ?? false,
  chequeNotification: b?.chequeNotification ?? false, chequeTropPercu: b?.chequeTropPercu ?? false,
})

const Banques: Banque[] = [
  { code: 'CA', designation: 'CREDIT AGRICOLE', compte: '512100', journal: 'BQ1', adresse: '25 rue de Vesle\n51100 Reims', maquetteCheque: 'LC_STANDARD', modes: ['Cheque', 'Virement'], numLettreCheque: 'LC-2026-0450', chequeFournisseur: true, chequeNotification: true, chequeTropPercu: true },
  { code: 'BP', designation: 'BANQUE POPULAIRE', compte: '512200', journal: 'BQ2', adresse: '8 place d\'Erlon\n51100 Reims', maquetteCheque: 'LC_STANDARD', modes: ['Cheque'], numLettreCheque: 'LC-2026-0120', chequeFournisseur: true, chequeNotification: false, chequeTropPercu: false },
  { code: 'LBP', designation: 'LA BANQUE POSTALE', compte: '512300', journal: 'BQ3', adresse: '1 rue Cerf-Volant\n51100 Reims', maquetteCheque: 'LC_POSTALE', modes: ['Cheque', 'Virement', 'Carte bancaire'], numLettreCheque: 'LC-2026-0088', chequeFournisseur: false, chequeNotification: true, chequeTropPercu: true },
  { code: 'CAI', designation: 'CAISSE (especes)', compte: '531000', journal: 'CA1', adresse: '', maquetteCheque: '', modes: ['Especes'], numLettreCheque: '', chequeFournisseur: false, chequeNotification: false, chequeTropPercu: false },
]

const TeinteMode: Record<string, Teinte> = { Cheque: 'bleu', Virement: 'violet', 'Carte bancaire': 'orange', Especes: 'vert' }

/** Ce que rend le pont (Pont/EcranBanques.cs, VueBanques) : les banques de la base, et d'ou elles viennent. */
export interface VueBanques {
  banques: Banque[]
  total: number
  mode?: ModeLecture
  message?: string | null
}

export function EcranBanques() {
  const [recherche, setRecherche] = useState('')
  // null : la demonstration (pas encore de reponse du pont, ou mode « demo »).
  const [vue, setVue] = useState<VueBanques | null>(null)
  const [selection, setSelection] = useState<Banque | null>(Banques[0]!)
  // La saisie du detail (null : la fiche en lecture), le compte rendu de « Valider », la relecture qu'il declenche et le code de la
  // banque a choisir dans les banques relues.
  const [edition, setEdition] = useState<SaisieBanque | null>(null)
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [relecture, setRelecture] = useState(0)
  const aChoisir = useRef<string | null>(null)

  useEffect(() => {
    let perime = false
    void appeler<VueBanques>('EcranBanques.Banques')
      .then((v) => {
        if (perime || v.mode === 'demo' || v.mode === undefined) return
        // La base remplace la demonstration : sa premiere banque choisie (aucune en panne) ; relue apres « Valider », la banque validee.
        setVue(v)
        setSelection(v.banques.find((b) => b.code === aChoisir.current) ?? v.banques[0] ?? null)
        aChoisir.current = null
      })
      .catch(() => { /* pas de pont (tests, page hors WebView2) : la demonstration reste */ })
    return () => { perime = true }
  }, [relecture])

  const enBase = vue?.mode === 'serveur'

  /** Une autre banque choisie : la saisie en cours et le compte rendu de la precedente s'en vont. */
  function choisir(b: Banque) {
    setSelection(b)
    setEdition(null)
    setAnnonce(null)
  }

  /** « Valider » le detail : ecrit par le serveur ; fait, les banques sont relues et la banque validee choisie ; refuse, le motif de
   *  RIG v2 s'affiche et la saisie reste. */
  async function valider() {
    if (!edition) return
    setEnvoi(true)
    try {
      const { id, ...saisie } = edition
      const r = await appeler<ResultatGesteVue>('EcranBanques.Enregistrer', id, saisie)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) {
        aChoisir.current = edition.code.trim()
        setEdition(null)
        setRelecture((n) => n + 1)
      }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }
  const champ = (libelle: string, cle: 'code' | 'designation' | 'ligneAdresse' | 'suiteAdresse' | 'codePostal' | 'localite' | 'compte'
                 | 'maquetteCheque' | 'numLettreCheque') => (
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      <input className="rig-saisie-champ__saisie" value={edition?.[cle] ?? ''}
             onChange={(e) => { const v = e.target.value; setEdition((avant) => avant && { ...avant, [cle]: v }) }} />
    </label>
  )
  const caseACocher = (libelle: string, cle: 'chequeFournisseur' | 'chequeNotification' | 'chequeTropPercu') => (
    // Case et libelle sur une ligne : dans .rig-saisie-champ (colonne), la case tombait au milieu, au-dessus de son libelle
    // (capture du 29/11/2026, saisie d'une banque sur le bureau cache).
    <label style={{ display: 'flex', alignItems: 'center', gap: 'var(--rig-esp-2)' }}>
      <input type="checkbox" checked={edition?.[cle] ?? false}
             onChange={(e) => { const v = e.target.checked; setEdition((avant) => avant && { ...avant, [cle]: v }) }} />
      <span>{libelle}</span>
    </label>
  )

  const source = vue ? vue.banques : Banques
  let trouvees = source
  if (!estBlanc(recherche)) {
    const t = recherche.trim()
    trouvees = source.filter((b) => contientSansCasse(b.code, t) || contientSansCasse(b.designation, t))
  }
  const s = selection

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres">
        <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Banques</div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Code ou designation</span>
          <input className="rig-saisie-champ__saisie" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
        </label>

        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Liste ({trouvees.length})</div>
          {trouvees.map((b) => (
            <button key={b.code} className={`rig-bascule${selection?.code === b.code ? ' rig-bascule--actif' : ''}`}
                    onClick={() => choisir(b)}>
              <span className="rig-bascule__temoin"></span>
              <span>{b.code} — {b.designation}</span>
            </button>
          ))}
        </div>
      </aside>

      <ListeModerne etiquette="Banques declarees">
        <EnteteListe titre="Banques declarees" synthese={`${trouvees.length}${trouvees.length > 1 ? ' banques' : ' banque'}`} />
        {vue ? <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Banques" /> : <ProvenanceEcran mode="demo" quoi="Banques" />}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup><col /><col style={{ width: '16%' }} /><col style={{ width: '44%' }} /></colgroup>
            <thead>
              <tr>
                <th>Banque</th>
                <th>Compte</th>
                <th>Modes associes</th>
              </tr>
            </thead>
            <tbody>
              {trouvees.map((banque) => (
                <tr key={banque.code} onClick={() => choisir(banque)}>
                  <CelluleIdentite nom={banque.designation} objet={banque.code} titre={`${banque.designation} · ${banque.code}`} />
                  <td className="rig-table__mono">{banque.compte}</td>
                  <td title={banque.modes.join(', ')}>
                    {banque.modes.map((m, i) => (
                      <span key={m}>{i > 0 && ' '}<Pastille teinte={TeinteMode[m] ?? 'gris'}>{m}</Pastille></span>
                    ))}
                  </td>
                </tr>
              ))}
              {trouvees.length === 0 && (
                <tr><td colSpan={3} className="rig-table__vide">Aucune banque ne repond a cette recherche.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        {/* En base seulement : sans serveur, rien ne s'ecrirait. */}
        {enBase && edition === null && (
          <div className="rig-criteres__actions" style={{ padding: '0 var(--rig-esp-3)' }}>
            {s && <><button type="button" className="rig-bouton" onClick={() => { setEdition(saisieDe(s)); setAnnonce(null) }}>Modifier</button>{' '}</>}
            <button type="button" className="rig-bouton" onClick={() => { setEdition(saisieDe(null)); setAnnonce(null) }}>Ajouter une banque</button>
          </div>
        )}
        <Annonce texte={annonce} />

        {edition !== null && (
          <form className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}
                aria-label={edition.id === null ? 'Nouvelle banque' : `Modifier la banque ${s?.code ?? ''}`}
                onSubmit={(e) => { e.preventDefault(); void valider() }}>
            <div className="rig-kicker">{edition.id === null ? 'Nouvelle banque' : 'Identite'}</div>
            <div className="rig-criteres__paire">{champ('Code', 'code')}{champ('Designation', 'designation')}</div>
            <div className="rig-kicker">Adresse</div>
            {champ('Adresse', 'ligneAdresse')}
            {champ('Complement d\'adresse', 'suiteAdresse')}
            <div className="rig-criteres__paire">{champ('Code postal', 'codePostal')}{champ('Localite', 'localite')}</div>
            <div className="rig-kicker">Parametre comptable</div>
            {champ('Compte comptable', 'compte')}
            <div className="rig-kicker">Parametres des lettres cheques</div>
            <div className="rig-criteres__paire">{champ('Maquette de lettre cheque', 'maquetteCheque')}{champ('Num lettre cheque', 'numLettreCheque')}</div>
            <div className="rig-criteres__bloc">
              <div className="rig-kicker">Emissions autorisees</div>
              {caseACocher('Fournisseur', 'chequeFournisseur')}
              {caseACocher('Notification', 'chequeNotification')}
              {caseACocher('Trop-percu', 'chequeTropPercu')}
            </div>
            <div className="rig-criteres__actions">
              <button type="submit" className="rig-bouton rig-bouton--fort" disabled={envoi}>Valider</button>{' '}
              <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => { setEdition(null); setAnnonce(null) }}>Annuler</button>
            </div>
          </form>
        )}

        {s && edition === null && (
          <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
            <div className="rig-kicker">Identite</div>
            <div className="rig-criteres__paire">
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Code</span>
                <input className="rig-saisie-champ__saisie" value={s.code} readOnly />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Designation</span>
                <input className="rig-saisie-champ__saisie" value={s.designation} readOnly />
              </label>
            </div>
            <div className="rig-kicker">Adresse</div>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Adresse de l'agence</span>
              <textarea className="rig-saisie-champ__saisie" rows={2} readOnly value={s.adresse} />
            </label>
            <div className="rig-kicker">Parametre comptable</div>
            <div className="rig-criteres__paire">
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Compte comptable</span>
                <input className="rig-saisie-champ__saisie" value={s.compte} readOnly />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Journal</span>
                <input className="rig-saisie-champ__saisie" value={s.journal} readOnly />
              </label>
            </div>
            <div className="rig-kicker">Parametres des lettres cheques</div>
            <div className="rig-criteres__paire">
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Maquette de lettre cheque</span>
                <input className="rig-saisie-champ__saisie" value={s.maquetteCheque} readOnly />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Num lettre cheque</span>
                <input className="rig-saisie-champ__saisie" value={s.numLettreCheque} readOnly />
              </label>
            </div>

            {/* v2 (OPE_BANQCHEQUE) : ult_ChFournisseur, ult_ChNotification,
                ult_ChTropPercu. */}
            <div className="rig-criteres__bloc">
              <div className="rig-kicker">Emissions autorisees</div>
              <span className="rig-chip">{s.chequeFournisseur ? 'Fournisseur : oui' : 'Fournisseur : non'}</span>
              <span className="rig-chip">{s.chequeNotification ? 'Notification : oui' : 'Notification : non'}</span>
              <span className="rig-chip">{s.chequeTropPercu ? 'Trop-percu : oui' : 'Trop-percu : non'}</span>
            </div>

            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Modes de paiement</span>
              <input className="rig-saisie-champ__saisie" value={s.modes.join(', ')} readOnly />
            </label>
          </div>
        )}

        <PiedListe aide="Clic sur une ligne pour voir la fiche de la banque.">
          <span><b>{trouvees.length}</b>{trouvees.length > 1 ? ' banques affichees' : ' banque affichee'}</span>
          <span>Fichier <b>{vue ? vue.total : Banques.length}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

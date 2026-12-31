// « INSCRIPTIONS EN MASSE » (Procedure RIG v2 : INS_M ; lot 11 du plan-9ec7f16d, 23/12/2026) : les inscriptions que les creanciers envoient par fichier.
// LA MEME PRESENTATION QUE « SAISIR UNE INSCRIPTION » (demande du 31/12/2026, conv-3309 ; EcranInscriptionEndettement.tsx) : les blocs au milieu, deja remplis par ce que le fichier a
// apporte, le recapitulatif, la decision et ce qui manque a droite. En plus, a gauche, LA LISTE A TRAITER : le lot, et ses inscriptions qui attendent. L'ecran s'ouvre dessus, au premier lot a
// traiter ; « Tous les lots » mene a la File commune (formes/FormeFile.tsx : criteres, Valider, Facturer, Imprimer). Serveur : LecteurInscriptionsMasse.cs (fiches « L12 » et « I34 »)
// et EcrivainInscriptionsMasse.cs.
//
// LE DEBITEUR SE PROPOSE quand une seule entreprise du greffe, non radiee, porte le SIREN recu : l'agent la lit et enregistre, ou en choisit une autre. Ce qui est recu du creancier (montant,
// date, bien) se lit sans se corriger, comme dans RIG v2.
// AU CLAVIER : ↑ ↓ choisissent l'entreprise (des boutons radio), Alt+A accepte, Alt+R rejette, Ctrl+Entrée enregistre et passe a la suivante. La derniere
// decision prise, le lot se valide dans RIG (la question de RIG v2) ; valide, l'ecran enchaine sur le lot suivant si le greffe l'a regle (IM_AFFICHER_LOT_SUIVANT).
// LES SURVEILLANCES RECUES (INS_S, lot 6 du plan-30d57fd7) ont le meme controle et les memes rubriques (SurveillancesRecues.cs), sans bordereau, sans commentaire et sans bien : ce que le
// descripteur n'a pas ne se montre pas, et les mots changent (MOTS).
// LA SAISIE COMMENCEE est gardee par inscription (useBrouillon), l'endroit ou l'agent en etait aussi (useRepere).
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useBrouillon, useBrouillonCommence, useRepere } from '../brouillons'
import { EnCours, PointEtat, montant } from '../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue } from '../plan/types'
import { FormeFile } from './formes/FormeFile'
import {
  Annonce, ChampSaisie, SAISIES, champLu, cleChamp, enClair, erreursDeChamps, etatDe, teinteEtat, useAnnonce, useErreurs, useFiche, useGeste, useLignes, type FicheVue, type LigneTenue, type Saisies,
} from './formes/commun'
import { Intitule, Vignette } from '../composants/Vignette'
import { Bloc } from '../composants/Mosaique'
import { MosaiqueDe } from './guichet/MosaiqueDe'

const DEBITEUR = 'Débiteur', DECISION = 'Décision', LOT = 'Lot', RECUE = 'Inscription reçue'
const ACCEPTEE = 'Acceptée', REJETEE = 'Rejetée'
const DECIDER = 'Enregistrer la décision', VALIDER = 'Valider le lot', IMPRIMER = 'Imprimer les bordereaux'

/** Le mot de chaque ecran pour ce que le lot contient. */
const motDe = (d: DescripteurEcranVue) => d.contenuDuLot ?? 'inscription'
const aLeChamp = (d: DescripteurEcranVue, section: string, libelle: string) => d.sections.some((s) => s.titre === section && s.champs.some((c) => c.libelle === libelle))

const ligneDe = (id: string, groupe: string): LigneTenue => ({ i: -1, id, groupe, nom: '', precisions: '', etat: '', faites: [] })
const tableau = (fiche: FicheVue | null, section: string, libelle: string): string[][] => champLu(fiche, section, libelle)?.lignes ?? []

/** Le lot ouvert : null a la premiere venue (le premier lot a traiter), LES_LOTS quand l'agent a demande la liste des lots. */
const LES_LOTS = ''
const ATTENDENT = new Set(['AFaire', 'EnCours'])

/** `saisie` : dans « Saisir une inscription », ce mode « Par lot » porte en haut de sa liste le retour a la saisie d'un dossier. */
export function EcranInscriptionsMasse({ descripteur: d, saisie }: { descripteur: DescripteurEcranVue; saisie?: ReactNode }) {
  const [ouvert, ouvrir] = useRepere<string | null>('lot ouvert', null)
  if (ouvert === null) return <PremierLot d={d} ouvrir={ouvrir} saisie={saisie} />
  if (ouvert !== LES_LOTS) return <LotOuvert key={ouvert} d={d} id={ouvert} ouvrir={ouvrir} saisie={saisie} />
  return <LesLots d={d} ouvrir={ouvrir} saisie={saisie} />
}

function LesLots({ d, ouvrir, saisie }: { d: DescripteurEcranVue; ouvrir: (id: string | null) => void; saisie: ReactNode }) {
  const file = <FormeFile d={d} ouvrirLigne={(l) => { if (l.id) ouvrir(l.id) }} />
  return saisie === undefined ? file : (
    <div className="rig-insm__les-lots">
      <div className="rig-insc__barre rig-gestes-hauts">{saisie}<button type="button" className="rig-lm-outil" onClick={() => ouvrir(null)}>← Liste à traiter</button></div>
      {file}
    </div>
  )
}

/** Le premier lot a traiter s'ouvre. Aucun : rien ne se garde, le prochain lot recu s'ouvrira de meme. */
function PremierLot({ d, ouvrir, saisie }: { d: DescripteurEcranVue; ouvrir: (id: string) => void; saisie: ReactNode }) {
  const { vue, lignes } = useLignes(d), mot = motDe(d)
  const premier = lignes.find((l) => l.id && l.etat === 'AFaire')?.id
  useEffect(() => { if (premier) ouvrir(premier) }, [premier])
  if (vue && !premier && saisie === undefined) return <LesLots d={d} ouvrir={(id) => { if (id) ouvrir(id) }} saisie={saisie} />
  return (
    <div className="rig-proc__corps rig-eg rig-insm rig-insc rig-insm--masse rig-insm--vide">
      <aside className="rig-zone rig-panneau rig-insm__lot" aria-label="Liste à traiter">
        {saisie}
        {vue && !premier && <button type="button" className="rig-lm-outil" onClick={() => ouvrir(LES_LOTS)}>Tous les lots</button>}
      </aside>
      <section className="rig-zone rig-panneau rig-insc__saisie" aria-label={`L’${mot === 'inscription' ? 'inscription' : 'envoi'}`}>
        {vue === null || premier ? <EnCours>Lecture des {mot}s à traiter…</EnCours>
          : <p className="rig-eg-note" role="note">{vue.message ?? `Aucune ${mot} reçue à traiter. Celles que les créanciers envoient par fichier arrivent ici, déjà remplies.`}</p>}
      </section>
    </div>
  )
}

function LotOuvert({ d, id, ouvrir, saisie }: { d: DescripteurEcranVue; id: string; ouvrir: (id: string | null) => void; saisie: ReactNode }) {
  const groupe = d.groupes[0]!, mot = motDe(d)
  const { vue, lignes, relire: relireListe } = useLignes(d)
  const { fiche: vueFiche, relire } = useFiche(d, ligneDe(id, groupe), vue)
  // Pendant une relecture, le lot deja lu reste a l'ecran.
  const [lot, poserLot] = useState<FicheVue | null>(null)
  useEffect(() => { if (vueFiche?.fiche) poserLot(vueFiche.fiche) }, [vueFiche])
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  const [enCours, poserEnCours] = useState<string | null>(null)
  const [choisie, choisir] = useRepere<string | null>(`inscription du lot ${id}`, null)
  const recues = tableau(lot, 'Inscriptions du lot', 'Inscriptions')
  const fige = lot?.lectureSeule ?? false
  const attente = (l: string[]) => l[6] === 'En attente'
  const courante = recues.find((l) => l[0] === choisie) ?? recues.find(attente) ?? recues[0]
  const restantes = recues.filter(attente).length
  const [toutes, montrerToutes] = useRepere(`toutes les inscriptions du lot ${id}`, false)
  const montrees = fige || toutes ? recues : recues.filter(attente)
  const lots = lignes.filter((l) => l.id && (l.id === id || ATTENDENT.has(l.etat)))
  const valeur = (libelle: string) => champLu(lot, LOT, libelle)?.valeur ?? ''
  const champLot = (libelle: string) => {
    const c = d.sections.find((s) => s.titre === LOT)?.champs.find((x) => x.libelle === libelle)
    return c ? enClair(c, valeur(libelle)) : valeur(libelle)
  }
  const aValider = lot !== null && !fige && recues.length > 0 && restantes === 0
  const validation = useRef<HTMLButtonElement>(null)
  useEffect(() => { if (aValider) validation.current?.focus() }, [aValider])

  const surLeLot = async (geste: string, ids: string[], apres?: () => void) => {
    if (enCours !== null) return
    poserEnCours(geste)
    try { await jouer({ type: 'Agir', nom: geste, groupe, ids, valeurs: {} }, `Démonstration : rien n’est enregistré — « ${geste} ».`, () => { relire(); relireListe(); apres?.() }) } finally { poserEnCours(null) }
  }
  const valider = () => surLeLot(VALIDER, [id], () => {
    const suivant = valeur('Enchaîner sur le lot suivant') === 'oui' ? lignes.find((l) => l.id !== id && l.etat === 'AFaire') : undefined
    if (suivant?.id) ouvrir(suivant.id)
  })
  // La suivante a traiter : apres celle-ci, puis depuis le debut (Inscriptions.vb, InscriptionSuivante).
  const suivante = (apres: string) => {
    const i = recues.findIndex((l) => l[0] === apres)
    return [...recues.slice(i + 1), ...recues.slice(0, i)].find(attente)?.[0] ?? apres
  }
  const etat = lignes.find((l) => l.id === id)

  return (
    <div className="rig-proc__corps rig-eg rig-insm rig-insc rig-insm--masse" data-forme="Lot d’inscriptions" data-saisie-tenue>
      <aside className="rig-zone rig-panneau rig-insm__lot" aria-label="Liste à traiter">
        {saisie}
        <div className="rig-insm__choix-lot rig-gestes-hauts">
          <select className="rig-saisie-champ__saisie" aria-label="Lot" value={id} onChange={(e) => ouvrir(e.target.value)}>
            {!lots.some((l) => l.id === id) && <option value={id}>{valeur('N° lot') || 'Lot'}{valeur('Créancier') && ` · ${valeur('Créancier')}`}</option>}
            {lots.map((l) => <option key={l.id} value={l.id!}>{l.nom}</option>)}
          </select>
          <button type="button" className="rig-lm-outil" onClick={() => ouvrir(LES_LOTS)}>Tous les lots</button>
        </div>
        {lot === null ? <p className="rig-eg-note" role="note">{vueFiche?.message ?? 'Lecture du lot…'}</p> : (
          <>
            <p className="rig-insm__faits">
              Arrivé le {champLot("Date d'arrivée")}{valeur('Date de travail') && <> · date de travail {champLot('Date de travail')}</>}
              {valeur('N° facture') && <> · facture {valeur('N° facture')}</>}
            </p>
            <PointEtat teinte={etat ? teinteEtat(etatDe(d, etat)) : 'gris'}>{valeur('État')}</PointEtat>
            {fige ? <p className="rig-insm__reste">{recues.length} {mot}{recues.length > 1 ? 's' : ''}</p> : (
              <div className="rig-insm__filtre" role="group" aria-label={`Les ${mot}s du lot`}>
                <button type="button" aria-pressed={!toutes} onClick={() => montrerToutes(false)}>À traiter ({restantes})</button>
                <button type="button" aria-pressed={toutes} onClick={() => montrerToutes(true)}>Toutes ({recues.length})</button>
              </div>
            )}
            <ul className="rig-insm__recues">
              {montrees.map((l) => (
                <li key={l[0]}>
                  <button type="button" aria-current={l[0] === courante?.[0]} onClick={() => { choisir(l[0]!); annoncer(null) }}>
                    <span className="rig-insm__debiteur">{l[3] || 'Débiteur sans nom'}</span>
                    <span className="rig-insm__precisions">n° {l[1]} · {l[2]}{l[7] ? ` · ${l[7]}` : ''}</span>
                    {!attente(l) && <PointEtat teinte={l[6] === ACCEPTEE ? 'vert' : l[6] === REJETEE ? 'rouge' : 'orange'}>{l[6]}{l[9] ? ` : ${l[9]}` : ''}</PointEtat>}
                  </button>
                </li>
              ))}
              {montrees.length === 0 && recues.length > 0 && <li className="rig-insc__note">Tout est traité : validez le lot.</li>}
            </ul>
            <div className="rig-insm__gestes rig-gestes-hauts">
              {!fige && <button ref={validation} type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={!aValider || enCours !== null} onClick={() => void valider()}
                                title={aValider ? mot === 'inscription' ? 'Crée les inscriptions, leurs demandes et leurs bordereaux' : 'Enregistre la demande du lot' : `Décidez d’abord de toutes les ${mot}s du lot`}>{VALIDER}</button>}
              {mot === 'inscription' && <button type="button" className="rig-lm-outil" disabled={enCours !== null} onClick={() => void surLeLot(IMPRIMER, [id])}>Imprimer le lot</button>}
              {enCours && <EnCours>{enCours}…</EnCours>}
            </div>
          </>
        )}
      </aside>
      {courante ? (
        <Recue key={courante[0]} d={d} id={courante[0]!} fige={fige} occupe={enCours !== null} creancier={valeur('Créancier')} annonce={<Annonce texte={annonce} />}
               imprimer={() => void surLeLot(IMPRIMER, [courante[0]!])}
               decider={async (valeurs) => {
                 poserEnCours(DECIDER)
                 try {
                   return await jouer({ type: 'Agir', nom: DECIDER, groupe, ids: [courante[0]!], valeurs }, `Démonstration : rien n’est enregistré — « ${DECIDER} ».`,
                     () => { choisir(suivante(courante[0]!)); relire(); relireListe() })
                 } finally { poserEnCours(null) }
               }} />
      ) : <section className="rig-zone rig-panneau rig-insc__saisie" aria-label="L’inscription"><Annonce texte={annonce} /></section>}
    </div>
  )
}

/** Le montant envoye par le creancier, dans sa monnaie : « 25 135,23 € ». */
const montantRecu = (valeur: string, monnaie: string) => montant(Number(valeur), { devise: monnaie === '' || monnaie === 'EUR' ? '€' : monnaie })

/** Une entreprise proposee : les colonnes du tableau « Entreprises » (LecteurInscriptionsMasse.cs). */
const enEntreprise = (l: string[]) => ({
  cle: l[0]!, idAdresse: l[1]!, nom: l[2]!, adresse: l[3]!, siren: l[4]!, numero: l[5]!, inscriptions: l[6]!, procedure: l[7] === 'oui', radie: l[8] === 'oui', physique: l[9] === 'PP', nature: l[10]!,
})

function Recue({ d, id, fige, occupe, creancier, annonce, decider, imprimer }: {
  d: DescripteurEcranVue; id: string; fige: boolean; occupe: boolean; creancier: string; annonce: ReactNode; imprimer: () => void
  decider: (valeurs: Saisies) => Promise<Parameters<typeof erreursDeChamps>[0]>
}) {
  const groupe = d.groupes[0]!, mot = motDe(d)
  const { vue } = useLignes(d)
  // Les mots cherches a la place du nom recu (« I34|carrefour ») ; vides, le SIREN puis le nom du debiteur.
  const [mots, poserMots] = useRepere(`recherche ${id}`, '')
  const [tapes, poserTapes] = useState(mots)
  const { fiche: vueFiche, relire } = useFiche(d, ligneDe(mots === '' ? id : `${id}|${mots.replaceAll('/', ' ')}`, groupe), vue)
  const [fiche, poserFiche] = useState<FicheVue | null>(null)
  useEffect(() => { if (vueFiche?.fiche) poserFiche(vueFiche.fiche) }, [vueFiche])
  const [saisies, poserSaisies] = useBrouillon<Saisies>(`inscription ${id}`, {}, SAISIES)
  const commencee = useBrouillonCommence()(`inscription ${id}`)
  const rouges = useErreurs()
  const lu = (section: string, libelle: string) => champLu(fiche, section, libelle)?.valeur ?? ''
  const v = (section: string, libelle: string) => saisies[cleChamp(section, libelle)] ?? lu(section, libelle)
  const poser = (section: string, valeurs: Saisies) => {
    const cles = Object.fromEntries(Object.entries(valeurs).map(([l, x]) => [cleChamp(section, l), x]))
    poserSaisies((avant) => ({ ...avant, ...cles }))
    rouges.retirer(...Object.keys(cles))
  }
  const decision = v(DECISION, 'Décision') || ACCEPTEE
  const rejet = decision === REJETEE
  const pm = v(DEBITEUR, 'Civilité') === 'PM'
  const nouvelle = v(DEBITEUR, 'Nouvelle entreprise') === 'oui'
  const entreprises = tableau(fiche, 'Entreprises trouvées', 'Entreprises').map(enEntreprise)
  // Le debiteur propose : la seule entreprise non radiee au SIREN recu. Une surveillance choisit aussi l'adresse : plusieurs adresses, et l'agent choisit.
  const sirenRecu = lu(DEBITEUR, 'SIREN')
  const memes = fige || sirenRecu === '' ? [] : entreprises.filter((e) => e.siren === sirenRecu && !e.radie)
  const proposee = v(DEBITEUR, 'Entreprise retenue') === '' && !nouvelle && new Set(memes.map((e) => e.cle)).size === 1 && (mot === 'inscription' || memes.length === 1)
    ? memes.find((e) => e.idAdresse === lu(DEBITEUR, 'Adresse retenue')) ?? memes[0]! : null
  const retenue = nouvelle ? '' : proposee?.cle ?? v(DEBITEUR, 'Entreprise retenue')
  const adresseRetenue = proposee && mot === 'surveillance' && proposee.idAdresse !== '' ? proposee.idAdresse : v(DEBITEUR, 'Adresse retenue')
  // Une entreprise a plusieurs adresses (son siege, ses etablissements) : chacune sa ligne ; la ligne choisie est celle de l'entreprise ET de l'adresse.
  const [ligne, poserLigne] = useRepere<number | null>(`ligne ${id} ${mots}`, null)
  const choisie = ligne !== null && entreprises[ligne]?.cle === retenue ? ligne : proposee ? entreprises.indexOf(proposee) : entreprises.findIndex((e) => e.cle === retenue)
  const entreprise = entreprises[choisie]
  const nomRecu = pm ? v(DEBITEUR, 'Dénomination') : v(DEBITEUR, 'Désignation')
  const autreNom = entreprise !== undefined && entreprise.nom.trim().toUpperCase() !== nomRecu.trim().toUpperCase()
  const autreAdresse = entreprise !== undefined && entreprise.idAdresse !== '' && entreprise.idAdresse !== adresseRetenue
  const adresse = entreprises.find((e) => e.idAdresse === adresseRetenue)?.adresse ?? lu(RECUE, 'Adresse reçue')

  const enregistrer = async () => {
    if (fige || occupe || fiche === null) return
    const valeurs = Object.fromEntries(d.sections.filter((s) => s.titre === DECISION || (!rejet && s.titre === DEBITEUR)).flatMap((s) => s.champs.map((c) => [cleChamp(s.titre, c.libelle), v(s.titre, c.libelle)])))
    valeurs[cleChamp(DECISION, 'Décision')] = decision
    if (!rejet) { valeurs[cleChamp(DECISION, 'Motif de rejet')] = ''; valeurs[cleChamp(DEBITEUR, 'Entreprise retenue')] = retenue; valeurs[cleChamp(DEBITEUR, 'Adresse retenue')] = adresseRetenue }
    const r = await decider(valeurs)
    rouges.poser(erreursDeChamps(r))
    // La derniere du lot reste ouverte : relue, elle montre l'entreprise retenue ; sans relecture, elle disait « aucune » (capture du 23/12/2026).
    if (r?.fait) { poserSaisies({}); relire() }
  }
  const clavier = (e: React.KeyboardEvent) => {
    if (fige) return
    if (e.ctrlKey && e.key === 'Enter') { e.preventDefault(); void enregistrer() }
    if (e.altKey && e.key.toLowerCase() === 'a') { e.preventDefault(); poser(DECISION, { Décision: ACCEPTEE }) }
    if (e.altKey && e.key.toLowerCase() === 'r') { e.preventDefault(); poser(DECISION, { Décision: REJETEE }) }
  }
  // L'agent arrive sur le choix de l'entreprise : une fleche la choisit, Ctrl+Entree enregistre.
  const choix = useRef<HTMLDivElement>(null)
  useEffect(() => { if (fiche !== null && !fige) choix.current?.querySelector<HTMLElement>('input:checked, input[type="radio"]')?.focus({ preventScroll: true }) }, [fiche === null, fige])

  const [commente, commenter] = useState(false)

  if (fiche === null) return <section className="rig-zone rig-panneau rig-insc__saisie" aria-label="L’inscription">{annonce}<p className="rig-eg-note" role="note">{vueFiche?.message ?? 'Lecture de l’inscription…'}</p></section>
  const champ = (section: string, libelle: string): ChampEcranVue => d.sections.find((s) => s.titre === section)!.champs.find((c) => c.libelle === libelle)!
  const saisie = (section: string, libelle: string) => (
    <ChampSaisie key={libelle} champ={champ(section, libelle)} valeur={v(section, libelle)} lecture={fige} erreur={rouges.erreurs[cleChamp(section, libelle)]} changer={(x) => poser(section, { [libelle]: x })} />
  )
  const erreurEntreprise = rouges.erreurs[cleChamp(DEBITEUR, 'Entreprise retenue')]
  const nom = fiche.nom.split(' · ').slice(1).join(' · ')
  const recus = (libelles: readonly string[]) => (
    <dl className="rig-insm__recu">
      {libelles.filter((l) => lu(RECUE, l) !== '').map((l) => <div key={l}><dt>{l}</dt><dd>{l === 'Montant' ? montantRecu(lu(RECUE, l), lu(RECUE, 'Monnaie')) : enClair(champ(RECUE, l), lu(RECUE, l))}</dd></div>)}
    </dl>
  )
  const creance = ['Montant', "Date d'expiration", 'Référence du contrat', 'Date de la demande', 'Référence du client'].filter((l) => lu(RECUE, l) !== '')
  const debiteurRecu = [lu(RECUE, 'SIREN reçu') || sirenRecu, lu(RECUE, 'Adresse reçue'), lu(RECUE, 'Forme juridique reçue')].filter((x) => x !== '')
  const manque = fige ? null : rejet ? (v(DECISION, 'Motif de rejet') === '' ? 'Motif de rejet' : null) : retenue === '' && !nouvelle ? 'Débiteur : à choisir' : null
  const commentaire = v(DECISION, 'Commentaire'), avecCommentaire = aLeChamp(d, DECISION, 'Commentaire')
  return (
    <div className="rig-insm__recue rig-insm__recue--deux" ref={rouges.racine} onKeyDown={clavier}>
      <section className="rig-zone rig-panneau rig-insc__saisie" aria-label="L’inscription">
        <header className="rig-insc__barre rig-gestes-hauts">
          <h2>{nom}</h2>
          <span className="rig-insc__note">{mot === 'inscription' ? 'Inscription' : 'Surveillance'} n° {lu(RECUE, 'N° reçu')} · {lu(RECUE, 'Type')}{lu(RECUE, 'N° inscription') && ` · ${lu(RECUE, 'N° inscription')}`}</span>
          <span className="rig-eg-espace" />
          {commencee && !fige && <button type="button" className="rig-lm-outil" onClick={() => { poserSaisies({}); rouges.poser({}) }}>Reprendre ce qui a été reçu</button>}
          {mot === 'inscription' && <button type="button" className="rig-lm-outil" disabled={occupe} onClick={imprimer}>Imprimer son bordereau</button>}
        </header>
        <div className="rig-insc__defile">
          {annonce}
          <fieldset disabled={fige}>
            <MosaiqueDe groupes={[
              !rejet && { titre: DEBITEUR, champs: 7, liste: true, contenu: <>
                <p className="rig-insc__note">Reçu : <b>{nom || 'débiteur sans nom'}</b>{debiteurRecu.length > 0 && ` · ${debiteurRecu.join(' · ')}`}</p>
                {!fige && (
                  <form className="rig-insm__recherche rig-gestes-hauts" role="search" onSubmit={(e) => { e.preventDefault(); poserMots(tapes.trim()) }}>
                    <input className="rig-saisie-champ__saisie" type="search" aria-label="Chercher une entreprise" placeholder="Chercher par nom ou SIREN…" value={tapes} onChange={(e) => poserTapes(e.target.value)} />
                    <button type="submit" className="rig-lm-outil">Rechercher</button>
                  </form>
                )}
                <div ref={choix} role="radiogroup" aria-label="Entreprise retenue" className={`rig-insm__entreprises${erreurEntreprise ? ' rig-insm__entreprises--erreur' : ''}`} aria-invalid={!!erreurEntreprise || undefined}>
                  {entreprises.map((e, k) => (
                    <label key={`${e.cle} ${e.idAdresse}`} className={k === choisie ? 'rig-insm__choisi' : undefined}>
                      <input type="radio" name={`entreprise-${id}`} checked={k === choisie} onChange={() => { poserLigne(k); poser(DEBITEUR, { 'Entreprise retenue': e.cle, 'Nouvelle entreprise': '', ...(mot === 'surveillance' && e.idAdresse !== '' ? { 'Adresse retenue': e.idAdresse } : {}) }) }} />
                      <span><b>{e.nom}</b>{e.nature && <> · {e.nature}</>}<br />{e.adresse}</span>
                      <span className={e.siren !== '' && e.siren !== v(DEBITEUR, 'SIREN') ? 'rig-insm__alerte' : undefined}>{e.siren || 'sans SIREN'}<br />{e.numero}</span>
                      <span>{e.inscriptions !== '' && `${e.inscriptions} inscription${Number(e.inscriptions) > 1 ? 's' : ''}`}
                        {e.procedure && <><br /><span className="rig-insm__alerte">procédure collective</span></>}{e.radie && <><br /><span className="rig-insm__alerte">radié</span></>}</span>
                    </label>
                  ))}
                  {entreprises.length === 0 && !fige && <p className="rig-eg-note" role="note">Aucune entreprise du greffe ne ressemble à ce débiteur : cherchez-la, ou créez-la.</p>}
                  {!fige && (
                    <label className={nouvelle ? 'rig-insm__choisi' : undefined}>
                      <input type="radio" name={`entreprise-${id}`} checked={nouvelle} onChange={() => poser(DEBITEUR, { 'Nouvelle entreprise': 'oui', 'Entreprise retenue': '' })} />
                      <span><b>Nouvelle entreprise</b><br />Créée avec le nom et l’adresse ci-dessous, comme non-inscrit.</span>
                    </label>
                  )}
                </div>
                {erreurEntreprise && <span className="rig-saisie-champ__erreur" role="alert">{erreurEntreprise}</span>}
                {(autreNom || autreAdresse) && !fige && mot === 'inscription' && (
                  <div className="rig-insm__ecarts" role="note">
                    L’entreprise choisie n’a pas {autreNom && autreAdresse ? 'le même nom ni la même adresse' : autreNom ? 'le même nom' : 'la même adresse'} que l’inscription reçue.
                    {autreNom && <button type="button" className="rig-lm-outil" onClick={() => poser(DEBITEUR, entreprise!.physique ? { Désignation: entreprise!.nom } : { Dénomination: entreprise!.nom, Civilité: 'PM' })}>Reprendre son nom</button>}
                    {autreAdresse && <button type="button" className="rig-lm-outil" onClick={() => poser(DEBITEUR, { 'Adresse retenue': entreprise!.idAdresse })}>Reprendre son adresse</button>}
                  </div>
                )}
                <p className="rig-insm__adresse">{mot === 'inscription' ? 'Adresse écrite dans l’inscription' : 'Adresse surveillée'} : <b>{adresse || 'aucune'}</b></p>
                {rouges.erreurs[cleChamp(DEBITEUR, 'Adresse retenue')] && <span className="rig-saisie-champ__erreur" role="alert">{rouges.erreurs[cleChamp(DEBITEUR, 'Adresse retenue')]}</span>}
                {(mot === 'inscription' || nouvelle) && <div className="rig-insm__champs rig-bloc__champs">
                  <ChampSaisie champ={{ ...champ(DEBITEUR, 'Civilité'), type: 'Liste', options: tableau(fiche, 'Listes', 'Civilités').map((l) => l[0]!) }} valeur={v(DEBITEUR, 'Civilité')} lecture={fige}
                               erreur={rouges.erreurs[cleChamp(DEBITEUR, 'Civilité')]} changer={(x) => poser(DEBITEUR, { Civilité: x })} />
                  {(pm ? ['Dénomination', 'SIREN', 'Forme juridique', 'Activité'] : ['Désignation', 'Patronyme', 'Prénoms', "Nom d'usage", 'SIREN', 'Activité']).filter((l) => aLeChamp(d, DEBITEUR, l)).map((l) => saisie(DEBITEUR, l))}
                </div>}
              </> },
              creance.length > 0 && { titre: mot === 'inscription' ? 'Créance' : 'Surveillance reçue', champs: creance.length, contenu: recus(creance) },
              lu(RECUE, 'Description du bien') !== '' && { titre: 'Bien concerné', champs: 1, contenu: <p className="rig-insm__bien">{lu(RECUE, 'Description du bien')}</p> },
            ]} />
          </fieldset>
          {avecCommentaire && <div className="rig-insc__plis" role="group" aria-label="Étapes facultatives">
            <button type="button" className="rig-insc__pli rig-lm-t-cyan" aria-expanded={commente} onClick={() => commenter(!commente)}>
              <Vignette de="Commentaire" /><b>Commentaire</b><span>{commentaire === '' ? 'Aucun' : commentaire}</span>
            </button>
          </div>}
          {avecCommentaire && commente && <fieldset disabled={fige}><MosaiqueDe groupes={[{ titre: 'Commentaire', teinte: 'cyan', champs: 3, contenu:
            <div className="rig-insm__champs rig-bloc__champs">{['Commentaire', 'Date du commentaire', 'Publiable'].map((l) => saisie(DECISION, l))}</div> }]} /></fieldset>}
        </div>
      </section>

      <aside className="rig-zone rig-panneau rig-insc__recap" aria-label="Récapitulatif">
        <Intitule className="rig-kicker">Récapitulatif de l’{mot === 'inscription' ? 'inscription' : 'envoi'}</Intitule>
        <dl>
          <Ligne nom="Type">{lu(RECUE, 'Type')}</Ligne>
          <Ligne nom="Débiteur">{nouvelle ? `${nomRecu}, nouvelle entreprise` : entreprise?.nom}</Ligne>
          <Ligne nom="Créancier">{creancier}</Ligne>
          {lu(RECUE, 'Montant') !== '' && <Ligne nom="Montant">{montantRecu(lu(RECUE, 'Montant'), lu(RECUE, 'Monnaie'))}</Ligne>}
          {lu(RECUE, "Date d'expiration") !== '' && <Ligne nom="Expire le">{enClair(champ(RECUE, "Date d'expiration"), lu(RECUE, "Date d'expiration"))}</Ligne>}
        </dl>
        <fieldset disabled={fige} className="rig-insm__decision">
          <Bloc titre={DECISION} teinte="bleu">
            <div role="radiogroup" aria-label="Décision" className="rig-insm__choix">
              {[ACCEPTEE, REJETEE].map((x) => (
                <label key={x} className={decision === x ? 'rig-insm__choisi' : undefined}>
                  <input type="radio" name={`decision-${id}`} checked={decision === x} onChange={() => poser(DECISION, { Décision: x })} />
                  {x === ACCEPTEE ? 'Accepter (Alt+A)' : 'Rejeter (Alt+R)'}
                </label>
              ))}
            </div>
            {rouges.erreurs[cleChamp(DECISION, 'Décision')] && <span className="rig-saisie-champ__erreur" role="alert">{rouges.erreurs[cleChamp(DECISION, 'Décision')]}</span>}
            {rejet && (
              <ChampSaisie champ={{ ...champ(DECISION, 'Motif de rejet'), type: 'Liste', obligatoire: true, options: tableau(fiche, 'Listes', 'Motifs de rejet').map((l) => l[0]!) }} valeur={v(DECISION, 'Motif de rejet')}
                           lecture={fige} erreur={rouges.erreurs[cleChamp(DECISION, 'Motif de rejet')]} changer={(x) => poser(DECISION, { 'Motif de rejet': x })} />
            )}
          </Bloc>
        </fieldset>
        {!fige && <div className="rig-insc__etat" role="status">{manque ? <><b>Il manque</b><span>{manque}</span></> : <b className="rig-insc__faite">Tout est prêt.</b>}</div>}
        {!fige && (
          <footer className="rig-gestes-hauts">
            <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={occupe} onClick={() => void enregistrer()}>Enregistrer et passer à la suivante</button>
            <span>Ctrl+Entrée</span>
          </footer>
        )}
      </aside>
    </div>
  )
}

function Ligne({ nom, children }: { nom: string; children?: ReactNode }) {
  return <div><dt>{nom}</dt><dd>{children || <span className="rig-insc__vide">à choisir</span>}</dd></div>
}

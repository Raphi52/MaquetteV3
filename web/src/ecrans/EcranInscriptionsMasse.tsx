// « INSCRIPTIONS EN MASSE » (Procedure RIG v2 : INS_M ; lot 11 du plan-9ec7f16d, 23/12/2026) : les lots d'inscriptions recus par fichier. La liste des lots est la File commune
// (formes/FormeFile.tsx : tuiles, criteres, cases, Valider, Facturer, Imprimer) ; un lot ouvert se controle ICI, une inscription apres l'autre, comme l'ecran
// de RIG v2 (RCS\Exe\InscriptionsMasse) : a gauche les inscriptions du lot, a droite celle qu'on lit -- ce que le creancier a envoye, l'entreprise du
// greffe qui est le debiteur, la decision. Serveur : LecteurInscriptionsMasse.cs (fiches « L12 » et « I34 ») et EcrivainInscriptionsMasse.cs.
//
// AU CLAVIER : ↑ ↓ choisissent l'entreprise (des boutons radio), Alt+A accepte, Alt+R rejette, Ctrl+Entrée enregistre et passe a la suivante. La derniere
// decision prise, le lot se valide dans RIG (la question de RIG v2) ; valide, l'ecran enchaine sur le lot suivant si le greffe l'a regle (IM_AFFICHER_LOT_SUIVANT).
// LES SURVEILLANCES RECUES (INS_S, lot 6 du plan-30d57fd7) ont le meme controle et les memes rubriques (SurveillancesRecues.cs), sans bordereau, sans commentaire et sans bien : ce que le
// descripteur n'a pas ne se montre pas, et les mots changent (MOTS).
// LA SAISIE COMMENCEE est gardee par inscription (useBrouillon), l'endroit ou l'agent en etait aussi (useRepere).
import { useEffect, useRef, useState } from 'react'
import { useBrouillon, useBrouillonCommence, useRepere } from '../brouillons'
import { EnCours, PointEtat, montant } from '../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue } from '../plan/types'
import { FormeFile } from './formes/FormeFile'
import {
  Annonce, ChampSaisie, SAISIES, champLu, cleChamp, enClair, erreursDeChamps, etatDe, teinteEtat, useAnnonce, useErreurs, useFiche, useGeste, useLignes, type FicheVue, type LigneTenue, type Saisies,
} from './formes/commun'
import { Intitule } from '../composants/Vignette'
import { MosaiqueDe } from './guichet/MosaiqueDe'

const DEBITEUR = 'Débiteur', DECISION = 'Décision', LOT = 'Lot', RECUE = 'Inscription reçue'
const ACCEPTEE = 'Acceptée', REJETEE = 'Rejetée'
const DECIDER = 'Enregistrer la décision', VALIDER = 'Valider le lot dans RIG', IMPRIMER = 'Imprimer les bordereaux'

/** Le mot de chaque ecran pour ce que le lot contient. */
const motDe = (d: DescripteurEcranVue) => d.contenuDuLot ?? 'inscription'
const aLeChamp = (d: DescripteurEcranVue, section: string, libelle: string) => d.sections.some((s) => s.titre === section && s.champs.some((c) => c.libelle === libelle))

const ligneDe = (id: string, groupe: string): LigneTenue => ({ i: -1, id, groupe, nom: '', precisions: '', etat: '', faites: [] })
const tableau = (fiche: FicheVue | null, section: string, libelle: string): string[][] => champLu(fiche, section, libelle)?.lignes ?? []

export function EcranInscriptionsMasse({ descripteur: d }: { descripteur: DescripteurEcranVue }) {
  const [ouvert, ouvrir] = useRepere<string | null>('lot ouvert', null)
  return ouvert === null ? <FormeFile d={d} ouvrirLigne={(l) => { if (l.id) ouvrir(l.id) }} /> : <LotOuvert key={ouvert} d={d} id={ouvert} ouvrir={ouvrir} />
}

function LotOuvert({ d, id, ouvrir }: { d: DescripteurEcranVue; id: string; ouvrir: (id: string | null) => void }) {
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
  const attente = (l: string[]) => l[6] === 'En attente'
  const courante = recues.find((l) => l[0] === choisie) ?? recues.find(attente) ?? recues[0]
  const restantes = recues.filter(attente).length
  const valeur = (libelle: string) => champLu(lot, LOT, libelle)?.valeur ?? ''
  const champLot = (libelle: string) => {
    const c = d.sections.find((s) => s.titre === LOT)?.champs.find((x) => x.libelle === libelle)
    return c ? enClair(c, valeur(libelle)) : valeur(libelle)
  }
  const fige = lot?.lectureSeule ?? false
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
    <div className="rig-proc__corps rig-eg rig-insm" data-forme="Lot d’inscriptions" data-saisie-tenue>
      <aside className="rig-zone rig-panneau rig-insm__lot" aria-label="Le lot">
        <div className="rig-gestes-hauts"><button type="button" className="rig-lm-outil" onClick={() => ouvrir(null)}>← Les lots</button></div>
        {lot === null ? <p className="rig-eg-note" role="note">{vueFiche?.message ?? 'Lecture du lot…'}</p> : (
          <>
            <Intitule className="rig-kicker">Lot {valeur('N° lot')}</Intitule>
            <h2 className="rig-insm__creancier">{valeur('Créancier')}</h2>
            <p className="rig-insm__faits">
              Arrivé le {champLot("Date d'arrivée")}{valeur('Date de travail') && <> · date de travail {champLot('Date de travail')}</>}
              {valeur('N° facture') && <> · facture {valeur('N° facture')}</>}
            </p>
            <PointEtat teinte={etat ? teinteEtat(etatDe(d, etat)) : 'gris'}>{valeur('État')}</PointEtat>
            <p className="rig-insm__reste" aria-live="polite">
              {fige ? `${recues.length} ${mot}${recues.length > 1 ? 's' : ''}` : `Il reste ${restantes} ${mot}${restantes > 1 ? 's' : ''} à traiter sur ${recues.length}`}
            </p>
            <ul className="rig-insm__recues">
              {recues.map((l) => (
                <li key={l[0]}>
                  <button type="button" aria-current={l[0] === courante?.[0]} onClick={() => { choisir(l[0]!); annoncer(null) }}>
                    <span className="rig-insm__debiteur">{l[3] || 'Débiteur sans nom'}</span>
                    <span className="rig-insm__precisions">n° {l[1]} · {l[2]}{l[7] ? ` · ${l[7]}` : ''}</span>
                    <PointEtat teinte={l[6] === ACCEPTEE ? 'vert' : l[6] === REJETEE ? 'rouge' : 'orange'}>{l[6]}{l[9] ? ` : ${l[9]}` : ''}</PointEtat>
                  </button>
                </li>
              ))}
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
      <section className="rig-zone rig-panneau rig-insm__fiche" aria-label="L’inscription">
        <Annonce texte={annonce} />
        {courante && (
          <Recue key={courante[0]} d={d} id={courante[0]!} fige={fige} occupe={enCours !== null}
                 imprimer={() => void surLeLot(IMPRIMER, [courante[0]!])}
                 decider={async (valeurs) => {
                   poserEnCours(DECIDER)
                   try {
                     return await jouer({ type: 'Agir', nom: DECIDER, groupe, ids: [courante[0]!], valeurs }, `Démonstration : rien n’est enregistré — « ${DECIDER} ».`,
                       () => { choisir(suivante(courante[0]!)); relire(); relireListe() })
                   } finally { poserEnCours(null) }
                 }} />
        )}
      </section>
    </div>
  )
}

/** Le montant envoye par le creancier, dans sa monnaie : « 25 135,23 € ». */
const montantRecu = (valeur: string, monnaie: string) => montant(Number(valeur), { devise: monnaie === '' || monnaie === 'EUR' ? '€' : monnaie })

/** Une entreprise proposee : les colonnes du tableau « Entreprises » (LecteurInscriptionsMasse.cs). */
const enEntreprise = (l: string[]) => ({
  cle: l[0]!, idAdresse: l[1]!, nom: l[2]!, adresse: l[3]!, siren: l[4]!, numero: l[5]!, inscriptions: l[6]!, procedure: l[7] === 'oui', radie: l[8] === 'oui', physique: l[9] === 'PP', nature: l[10]!,
})

function Recue({ d, id, fige, occupe, decider, imprimer }: {
  d: DescripteurEcranVue; id: string; fige: boolean; occupe: boolean; imprimer: () => void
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
  const retenue = nouvelle ? '' : v(DEBITEUR, 'Entreprise retenue')
  const entreprises = tableau(fiche, 'Entreprises trouvées', 'Entreprises').map(enEntreprise)
  // Une entreprise a plusieurs adresses (son siege, ses etablissements) : chacune sa ligne ; la ligne choisie est celle de l'entreprise ET de l'adresse.
  const [ligne, poserLigne] = useRepere<number | null>(`ligne ${id} ${mots}`, null)
  const choisie = ligne !== null && entreprises[ligne]?.cle === retenue ? ligne : entreprises.findIndex((e) => e.cle === retenue)
  const entreprise = entreprises[choisie]
  const nomRecu = pm ? v(DEBITEUR, 'Dénomination') : v(DEBITEUR, 'Désignation')
  const autreNom = entreprise !== undefined && entreprise.nom.trim().toUpperCase() !== nomRecu.trim().toUpperCase()
  const autreAdresse = entreprise !== undefined && entreprise.idAdresse !== '' && entreprise.idAdresse !== v(DEBITEUR, 'Adresse retenue')
  const adresse = entreprises.find((e) => e.idAdresse === v(DEBITEUR, 'Adresse retenue'))?.adresse ?? lu(RECUE, 'Adresse reçue')

  const enregistrer = async () => {
    if (fige || occupe || fiche === null) return
    const valeurs = Object.fromEntries(d.sections.filter((s) => s.titre === DECISION || (!rejet && s.titre === DEBITEUR)).flatMap((s) => s.champs.map((c) => [cleChamp(s.titre, c.libelle), v(s.titre, c.libelle)])))
    valeurs[cleChamp(DECISION, 'Décision')] = decision
    if (!rejet) { valeurs[cleChamp(DECISION, 'Motif de rejet')] = ''; valeurs[cleChamp(DEBITEUR, 'Entreprise retenue')] = retenue }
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

  if (fiche === null) return <p className="rig-eg-note" role="note">{vueFiche?.message ?? 'Lecture de l’inscription…'}</p>
  const champ = (section: string, libelle: string): ChampEcranVue => d.sections.find((s) => s.titre === section)!.champs.find((c) => c.libelle === libelle)!
  const saisie = (section: string, libelle: string) => (
    <ChampSaisie key={libelle} champ={champ(section, libelle)} valeur={v(section, libelle)} lecture={fige} erreur={rouges.erreurs[cleChamp(section, libelle)]} changer={(x) => poser(section, { [libelle]: x })} />
  )
  const erreurEntreprise = rouges.erreurs[cleChamp(DEBITEUR, 'Entreprise retenue')]
  return (
    <div className="rig-insm__recue" ref={rouges.racine} onKeyDown={clavier}>
      <div className="rig-insm__defile">
      <header className="rig-insm__entete rig-gestes-hauts">
        <div>
          <Intitule className="rig-kicker">{mot === 'inscription' ? 'Inscription' : 'Surveillance'} n° {lu(RECUE, 'N° reçu')} · {lu(RECUE, 'Type')}{lu(RECUE, 'N° inscription') && ` · ${lu(RECUE, 'N° inscription')}`}</Intitule>
          <h2>{fiche.nom.split(' · ').slice(1).join(' · ')}</h2>
        </div>
        {mot === 'inscription' && <button type="button" className="rig-lm-outil" disabled={occupe} onClick={imprimer}>Imprimer son bordereau</button>}
      </header>
      <fieldset disabled={fige}>
        <MosaiqueDe groupes={[
          { titre: mot === 'inscription' ? RECUE : 'Surveillance reçue', champs: 9, contenu: (
            <dl className="rig-insm__recu">
              {['Montant', "Date d'expiration", 'Référence du contrat', 'SIREN reçu', 'Date de la demande', 'Référence du client', 'Adresse reçue', 'Forme juridique reçue', 'Description du bien'].filter((l) => lu(RECUE, l) !== '').map((l) => (
                <div key={l} className={l === 'Description du bien' ? 'rig-insm__pleine' : undefined}><dt>{l}</dt><dd>{l === 'Montant' ? montantRecu(lu(RECUE, l), lu(RECUE, 'Monnaie')) : enClair(champ(RECUE, l), lu(RECUE, l))}</dd></div>
              ))}
            </dl>
          ) },
          { titre: DECISION, champs: 2, contenu: <>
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
            {aLeChamp(d, DECISION, 'Commentaire') && <details open={v(DECISION, 'Commentaire') !== '' || undefined}>
              <summary>Commentaire</summary>
              <div className="rig-insm__champs rig-bloc__champs">{['Commentaire', 'Date du commentaire', 'Publiable'].map((l) => saisie(DECISION, l))}</div>
            </details>}
          </> },
          !rejet && { titre: 'Le débiteur au greffe', champs: 7, liste: true, contenu: <>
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
                  <span><b>{e.nom}</b>{e.nature && <> [{e.nature}]</>}<br />{e.adresse}</span>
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
        ]} />
      </fieldset>

      </div>
      {!fige && (
        <footer className="rig-insm__pied rig-gestes-hauts">
          <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={occupe} onClick={() => void enregistrer()}>Enregistrer et passer à la suivante</button>
          <span>Ctrl+Entrée</span>
          {commencee && <button type="button" className="rig-lm-outil" onClick={() => { poserSaisies({}); rouges.poser({}) }}>Reprendre ce qui a été reçu</button>}
        </footer>
      )}
    </div>
  )
}
